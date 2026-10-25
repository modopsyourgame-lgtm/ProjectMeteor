using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>이펙트 호출용 정적 입구. FxRunner(GameManager가 만든다)가 없으면 아무것도 하지 않는다.</summary>
    public static class Fx
    {
        public static void Tracer(Vector3 from, Vector3 to)
        {
            if (FxRunner.Instance != null) FxRunner.Instance.Tracer(from, to);
        }

        public static void Spark(Vector3 point)
        {
            if (FxRunner.Instance != null) FxRunner.Instance.Spark(point);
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
        enum Kind { Tracer, Spark, Impact }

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

        public void Init(GameConfig config, PrefabCatalog prefabCatalog)
        {
            cfg = config;
            catalog = prefabCatalog;
            block = new MaterialPropertyBlock();
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void Tracer(Vector3 from, Vector3 to)
        {
            if (catalog == null || catalog.tracerMaterial == null) return;
            Item it = tracerPool.Count > 0 ? tracerPool.Pop() : CreateTracer();
            it.Life = it.Total = Mathf.Max(0.01f, cfg.fx.tracerSeconds);
            it.Line.widthMultiplier = cfg.fx.tracerWidth;
            it.Line.SetPosition(0, from);
            it.Line.SetPosition(1, to);
            it.Go.SetActive(true);
            active.Add(it);
        }

        public void Spark(Vector3 point)
        {
            if (catalog == null || catalog.sparkMaterial == null) return;
            Item it = sparkPool.Count > 0 ? sparkPool.Pop() : CreateSpark();
            it.Life = it.Total = Mathf.Max(0.01f, cfg.fx.sparkSeconds);
            it.Size = cfg.fx.sparkSize;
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

        void Update()
        {
            float dt = Time.deltaTime;
            for (int i = active.Count - 1; i >= 0; i--)
            {
                Item it = active[i];
                if (it.Go == null)
                {
                    // 따라가던 부모(소행성)가 먼저 사라져 이펙트도 함께 사라졌다
                    active.RemoveAt(i);
                    continue;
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
                default:
                    Destroy(it.Go);
                    break;
            }
        }
    }
}
