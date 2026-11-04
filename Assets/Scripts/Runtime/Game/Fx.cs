using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 이펙트 호출용 정적 입구. FxRunner(GameManager가 만든다)가 없으면 아무것도 하지 않는다.
    /// 5차 1단계: 시간 배속 구동기가 한 프레임에 하위 스텝을 여러 번 돌리는 동안 마지막 스텝을 뺀 스텝에서는 순수 연출(예광 · 섬광 · 스파크 · 격추 폭발)을 만들지 않는다
    /// (<see cref="SimulationLoop.CosmeticFxMuted"/>) - 64배에서 포탑 하나가 렌더 프레임마다 수십 발의 예광 · 섬광을 만들어 풀이 끝없이 커지는 것을 막는다.
    /// 게임 규칙(피해 · 파편 · 통계)은 이 입구 밖에서 이미 처리되므로 영향이 없고, 지표 충돌 표시(<see cref="Impact"/>)와 핵 연출(<see cref="NukeBurst"/>)은 정보 · 핵심 연출이라 억제하지 않는다.
    /// </summary>
    public static class Fx
    {
        public static void NukeBurst(Vector3 center)
        {
            if (NukeEffects.Instance != null) NukeEffects.Instance.Burst(center);
        }
        public static void Tracer(Vector3 from, Vector3 to, Transform body = null)
        {
            if (SimulationLoop.CosmeticFxMuted) return; // 5차 1단계: 시간 배속 중 마지막이 아닌 하위 스텝
            if (FxRunner.Instance != null) FxRunner.Instance.Tracer(from, to, body);
        }

        public static void Spark(Vector3 point, Transform body = null)
        {
            if (SimulationLoop.CosmeticFxMuted) return; // 5차 1단계: 시간 배속 중 마지막이 아닌 하위 스텝
            if (FxRunner.Instance != null) FxRunner.Instance.Spark(point, body);
        }

        /// <summary>방어 포탑의 더 굵고 오래 남는 예광과 총구 소켓을 따라가는 섬광. 권총 예광과 분리된 연출 설정을 쓴다.</summary>
        public static void DefenseShot(Vector3 from, Vector3 to, Transform muzzle = null, Transform body = null)
        {
            if (SimulationLoop.CosmeticFxMuted) return; // 5차 1단계: 시간 배속 중 마지막이 아닌 하위 스텝
            if (FxRunner.Instance != null) FxRunner.Instance.DefenseShot(from, to, muzzle, body);
        }

        /// <summary>운석이 공중에서 격추된 위치에 퍼지는 불꽃. 피해와 파편 생성은 Meteor 의 기존 규칙 그대로다.</summary>
        public static void MeteorBurst(Vector3 point, float meteorRadius)
        {
            if (SimulationLoop.CosmeticFxMuted) return; // 5차 1단계: 시간 배속 중 마지막이 아닌 하위 스텝
            if (FxRunner.Instance != null) FxRunner.Instance.MeteorBurst(point, meteorRadius);
        }

        /// <param name="follow">이 천체/오브젝트를 따라 움직이게 할 부모 (2차 7단계: 움직이는 소행성에 부딪힌 충돌 이펙트는 소행성과 함께 간다). 비우면 월드에 고정</param>
        public static void Impact(Vector3 center, float radius, Transform follow = null)
        {
            if (FxRunner.Instance != null) FxRunner.Instance.Impact(center, radius, follow);
        }
    }

    /// <summary>총알 궤적 / 피격 스파크 / 지표 충돌 범위 표시. 궤적·스파크는 풀링한다.</summary>
    public sealed class FxRunner : MonoBehaviour
    {
        enum Kind { Tracer, Spark, Impact, MuzzleFlash, MeteorBurst }

        sealed class Item
        {
            public Kind Kind;
            public GameObject Go;
            public LineRenderer Line;
            public Renderer Rend;
            public float Life;
            public float Total;
            public float Size;
            public Color BaseColor;
            public Color EmissionColor;
            public ParticleSystem Particles;
            public Transform Follow;
            public Vector3 LocalFrom, LocalTo;
        }

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public static FxRunner Instance { get; private set; }

        GameConfig cfg;
        PrefabCatalog catalog;
        MaterialPropertyBlock block;
        readonly List<Item> active = new List<Item>();
        readonly Stack<Item> tracerPool = new Stack<Item>();
        readonly Stack<Item> sparkPool = new Stack<Item>();
        readonly Stack<Item> flashPool = new Stack<Item>();
        readonly Stack<Item> burstPool = new Stack<Item>();
        Material particleMaterial;

        public int MuzzleFlashesEmitted { get; private set; }
        public int MeteorBurstsEmitted { get; private set; }

        public void Init(GameConfig config, PrefabCatalog prefabCatalog)
        {
            cfg = config;
            catalog = prefabCatalog;
            block = new MaterialPropertyBlock();
            // 이미 연결된 우주선 배기의 소프트 점/더하기 재질을 재사용한다. 장면마다 한 번만 프리팹을 조회한다.
            ParticleSystemRenderer exhaust = catalog != null && catalog.spaceshipPrefab != null
                ? catalog.spaceshipPrefab.GetComponentInChildren<ParticleSystemRenderer>(true) : null;
            particleMaterial = exhaust != null ? exhaust.sharedMaterial : catalog != null ? catalog.sparkMaterial : null;
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void Tracer(Vector3 from, Vector3 to, Transform body = null)
        {
            EmitTracer(from, to, cfg.fx.tracerSeconds, cfg.fx.tracerWidth, body);
        }

        void EmitTracer(Vector3 from, Vector3 to, float seconds, float width, Transform body)
        {
            if (catalog == null || catalog.tracerMaterial == null) return;
            Item it = tracerPool.Count > 0 ? tracerPool.Pop() : CreateTracer();
            it.Life = it.Total = Mathf.Max(0.01f, seconds);
            it.Line.widthMultiplier = width;
            it.Follow = body;
            if (body != null)
            {
                it.LocalFrom = body.InverseTransformPoint(from);
                it.LocalTo = body.InverseTransformPoint(to);
            }
            it.Line.SetPosition(0, from);
            it.Line.SetPosition(1, to);
            it.Go.SetActive(true);
            active.Add(it);
        }

        public void DefenseShot(Vector3 from, Vector3 to, Transform muzzle = null, Transform body = null)
        {
            FxConfig f = cfg.fx;
            EmitTracer(from, to, f.defenseTracerSeconds, f.defenseTracerWidth, body);
            if (particleMaterial == null) return;
            Item it = flashPool.Count > 0 ? flashPool.Pop() : CreateParticles(Kind.MuzzleFlash, "MuzzleFlash", true);
            Vector3 direction = to - from;
            Quaternion rotation = muzzle != null ? muzzle.rotation : Quaternion.LookRotation(direction.sqrMagnitude > 1e-8f ? direction : Vector3.forward);
            it.Go.transform.SetPositionAndRotation(from, rotation);
            it.Follow = muzzle;
            BeginBurst(it, f.muzzleFlashSeconds, f.muzzleFlashSize, f.muzzleFlashColor, f.muzzleFlashParticles);
            for (int i = 0; i < f.muzzleFlashParticles; i++)
            {
                Vector2 spread = Random.insideUnitCircle * f.muzzleFlashSpread;
                var emit = new ParticleSystem.EmitParams { velocity = new Vector3(spread.x, spread.y, 1f).normalized * f.muzzleFlashSpeed };
                it.Particles.Emit(emit, 1);
            }
            MuzzleFlashesEmitted++;
        }

        public void MeteorBurst(Vector3 point, float meteorRadius)
        {
            if (particleMaterial == null) return;
            FxConfig f = cfg.fx;
            Item it = burstPool.Count > 0 ? burstPool.Pop() : CreateParticles(Kind.MeteorBurst, "MeteorBurst", false);
            it.Go.transform.SetPositionAndRotation(point, Quaternion.identity);
            BeginBurst(it, f.meteorBurstSeconds, f.meteorBurstSize, f.meteorBurstColor, f.meteorBurstParticles);
            for (int i = 0; i < f.meteorBurstParticles; i++)
            {
                Vector3 direction = Random.onUnitSphere;
                var emit = new ParticleSystem.EmitParams
                {
                    position = point + direction * Mathf.Max(0f, meteorRadius) * f.meteorBurstRadiusMultiplier,
                    velocity = direction * f.meteorBurstSpeed,
                };
                it.Particles.Emit(emit, 1);
            }
            MeteorBurstsEmitted++;
        }

        void BeginBurst(Item it, float seconds, float size, Color color, int count)
        {
            it.Life = it.Total = Mathf.Max(0.01f, seconds);
            it.Go.SetActive(true);
            it.Particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = it.Particles.main;
            main.startLifetime = it.Total;
            main.startSize = Mathf.Max(0.01f, size);
            main.startColor = color;
            main.maxParticles = Mathf.Max(1, count);
            it.Particles.Play();
            active.Add(it);
        }

        Item CreateParticles(Kind kind, string name, bool local)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startSpeed = 0f;
            main.simulationSpace = local ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            var color = ps.colorOverLifetime;
            color.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            color.color = new ParticleSystem.MinMaxGradient(fade);
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = particleMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            go.SetActive(false);
            return new Item { Kind = kind, Go = go, Particles = ps };
        }

        public void Spark(Vector3 point, Transform body = null)
        {
            if (catalog == null || catalog.sparkMaterial == null) return;
            Item it = sparkPool.Count > 0 ? sparkPool.Pop() : CreateSpark();
            it.Life = it.Total = Mathf.Max(0.01f, cfg.fx.sparkSeconds);
            it.Size = cfg.fx.sparkSize;
            it.Follow = body;
            if (body != null) it.LocalTo = body.InverseTransformPoint(point);
            it.Go.transform.position = point;
            it.Go.transform.localScale = Vector3.one * it.Size;
            it.Go.SetActive(true);
            active.Add(it);
        }

        /// <summary>지표 충돌 지점에 피해 반경만큼 퍼지는 반투명 구체를 잠깐 보여 준다.</summary>
        public void Impact(Vector3 center, float radius, Transform follow = null)
        {
            if (catalog == null || catalog.impactMaterial == null) return;
            Material m = catalog.impactMaterial;
            GameObject go = Prims.Create("ImpactFx", Prims.Sphere, m, transform, Vector3.zero, Vector3.zero);
            go.transform.position = center;
            if (follow != null) go.transform.SetParent(follow, true);   // 월드 위치는 그대로 두고 부모만 바꾼다 (소행성은 스케일 1 이라 지름 스케일이 그대로 먹는다)
            active.Add(new Item
            {
                Kind = Kind.Impact,
                Go = go,
                Rend = go.GetComponent<MeshRenderer>(),
                Life = Mathf.Max(0.05f, cfg.fx.impactSeconds),
                Total = Mathf.Max(0.05f, cfg.fx.impactSeconds),
                Size = radius,
                BaseColor = m.GetColor(BaseColorId),
                EmissionColor = m.GetColor(EmissionColorId),
            });
        }

        Item CreateTracer()
        {
            var go = new GameObject("Tracer");
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.useWorldSpace = true;
            lr.sharedMaterial = catalog.tracerMaterial;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.alignment = LineAlignment.View;
            go.SetActive(false);
            return new Item { Kind = Kind.Tracer, Go = go, Line = lr };
        }

        Item CreateSpark()
        {
            GameObject go = Prims.Create("Spark", Prims.Sphere, catalog.sparkMaterial, transform, Vector3.zero, Vector3.one);
            go.SetActive(false);
            return new Item { Kind = Kind.Spark, Go = go };
        }

        void Update() => Tick(Time.deltaTime);

        /// <summary>풀에 있는 연출의 수명을 진행한다. 실제 Update와 고정 시간 검증이 같은 경로를 쓴다.</summary>
        public void Tick(float dt)
        {
            for (int i = active.Count - 1; i >= 0; i--)
            {
                Item it = active[i];
                if (it.Go == null)
                {
                    // 따라가던 부모(소행성)가 먼저 사라져 이펙트도 함께 사라졌다
                    active.RemoveAt(i);
                    continue;
                }
                if (it.Follow != null)
                {
                    if (it.Kind == Kind.Tracer)
                    {
                        it.Line.SetPosition(0, it.Follow.TransformPoint(it.LocalFrom));
                        it.Line.SetPosition(1, it.Follow.TransformPoint(it.LocalTo));
                    }
                    else if (it.Kind == Kind.Spark)
                        it.Go.transform.position = it.Follow.TransformPoint(it.LocalTo);
                    else
                        it.Go.transform.SetPositionAndRotation(it.Follow.position, it.Follow.rotation);
                }
                it.Life -= dt;
                if (it.Life <= 0f)
                {
                    Recycle(it);
                    active.RemoveAt(i);
                    continue;
                }

                float k = 1f - it.Life / it.Total; // 0 -> 1
                switch (it.Kind)
                {
                    case Kind.Spark:
                        it.Go.transform.localScale = Vector3.one * (it.Size * (1f - k));
                        break;
                    case Kind.Impact:
                        float ease = 1f - (1f - k) * (1f - k);
                        it.Go.transform.localScale = Vector3.one * (it.Size * 2f * ease);
                        Color c = it.BaseColor;
                        c.a *= 1f - k;
                        block.SetColor(BaseColorId, c);
                        block.SetColor(EmissionColorId, it.EmissionColor * (1f - k));
                        it.Rend.SetPropertyBlock(block);
                        break;
                }
            }
        }

        void Recycle(Item it)
        {
            it.Follow = null;
            switch (it.Kind)
            {
                case Kind.Tracer:
                    it.Go.SetActive(false);
                    tracerPool.Push(it);
                    break;
                case Kind.Spark:
                    it.Go.SetActive(false);
                    sparkPool.Push(it);
                    break;
                case Kind.MuzzleFlash:
                case Kind.MeteorBurst:
                    it.Particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    it.Go.SetActive(false);
                    (it.Kind == Kind.MuzzleFlash ? flashPool : burstPool).Push(it);
                    break;
                default:
                    Destroy(it.Go);
                    break;
            }
        }
    }
}
