using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>보호막 발생기의 표시용 상태 (정보 패널)</summary>
    public enum ShieldState
    {
        /// <summary>가동 중, 체력이 가득 참</summary>
        Ready,
        /// <summary>마지막 충돌 뒤 회복이 시작되기를 기다리는 중 (체력이 모자람)</summary>
        Holding,
        /// <summary>회복 중</summary>
        Regenerating,
        /// <summary>전력이 없어 돔이 꺼져 있음 (효율 0)</summary>
        NoPower,
        /// <summary>체력 0 으로 꺼져 재가동을 기다리는 중</summary>
        Offline,
    }

    /// <summary>
    /// 보호막 발생기 (2차 4단계). 건물 위치를 중심으로 한 반경 radius 의 돔이 운석을 막는다.
    /// 돔은 콜라이더가 없고 거리 수식으로만 판정한다 (플레이어의 레이캐스트/히트스캔을 막지 않는다).
    /// 운석이 돔에 닿는 순간은 <c>Meteor.Advance</c> 가 운석이 이번 프레임에 움직인 선분과 돔 구의 교차로 정한다 (<see cref="Intercept"/>, 저프레임에서도 뚫고 지나가지 않는다).
    /// 체력 규칙(막기 · 관통 · 회복 · 재가동)은 순수 클래스 <see cref="ShieldModel"/>, 선분-구 판정은 <see cref="ShieldMath"/>.
    /// 전력 효율 e: 회복 속도와 재가동 카운트다운 속도에 곱해지고, e = 0 (전력 없음)이면 돔이 꺼진다(아무것도 막지 않는다).
    /// </summary>
    // Match the simulation pipeline: meteor contact (0), shield timers (1), transmission (3).
    [DefaultExecutionOrder(1)]
    public sealed class ShieldGenerator : Building
    {
        static readonly List<ShieldGenerator> Domes = new List<ShieldGenerator>();
        static int interceptStamp;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [SerializeField] Transform dome;

        ShieldModel model;
        ShieldConfig visual = new ShieldConfig();   // 돔 연출 값(충돌 순간 밝아짐, 체력에 따른 옅어짐): Awake 에서 GameConfig 의 값으로 바꾼다
        float radius = 30f;
        int handledStamp;       // Intercept 가 이 돔을 이미 처리했는지 표시하는 호출 번호
        Planet ownerPlanet;
        bool ownerPlanetResolved;
        float flash;
        Renderer domeRenderer;
        MaterialPropertyBlock domeBlock;
        Color domeBaseColor = new Color(0.2f, 0.45f, 1f, 0.06f);
        Color domeEmission = new Color(0.012f, 0.028f, 0.08f, 1f);

        /// <summary>살아 있는 모든 보호막 발생기 (읽기 전용)</summary>
        public static IReadOnlyList<ShieldGenerator> Generators => Domes;

        public override BuildingKind Kind => BuildingKind.ShieldGenerator;

        public override string DisplayName => "보호막 발생기";

        public override float Consumption
        {
            get
            {
                GameManager gm = GameManager.Instance;
                return gm != null ? gm.Config.shield.energyConsumption : 0f;
            }
        }

        /// <summary>전력 효율 0~1 (전력망 충족률)</summary>
        public float Efficiency => PowerSatisfaction;

        /// <summary>돔 중심 (월드 좌표) = 건물 위치</summary>
        public Vector3 Center => transform.position;

        /// <summary>돔 반지름 (m)</summary>
        public float Radius => radius;

        public float Health => (float)model.Health;
        public float MaxHealth => (float)model.MaxHealth;
        public float HealthRatio => model.MaxHealth > 0.0 ? (float)(model.Health / model.MaxHealth) : 0f;

        /// <summary>체력 0 으로 꺼져 재가동을 기다리는 중인가</summary>
        public bool IsOffline => model.Offline;

        /// <summary>재가동까지 남은 시간 (전력 효율 100% 기준 초). 오프라인이 아니면 0</summary>
        public float RestartRemaining => (float)model.RestartRemaining;

        /// <summary>마지막 충돌 뒤 흐른 시간 (초)</summary>
        public float SecondsSinceLastHit => (float)model.SecondsSinceLastHit;

        /// <summary>지금 돔이 운석을 막는가: 오프라인이 아니고 전력 효율이 0 보다 크다</summary>
        public bool IsActive => !IsDestroyed && model != null && !model.Offline && Efficiency > 0f;

        /// <summary>막아 소멸시킨 운석 수 / 뚫린 횟수 (통계)</summary>
        public int AbsorbedCount => model.Absorbed;
        public int PiercedCount => model.Pierced;

        public ShieldState State
        {
            get
            {
                if (model.Offline) return ShieldState.Offline;
                if (Efficiency <= 0f) return ShieldState.NoPower;
                if (model.IsFull) return ShieldState.Ready;
                return model.RegenWindowOpen ? ShieldState.Regenerating : ShieldState.Holding;
            }
        }

        /// <summary>가장 최근에 운석이 돔에 닿은 지점 (월드 좌표, 운석 중심). 닿은 적이 없으면 원점</summary>
        public Vector3 LastHitPoint { get; private set; }

        public Transform Dome => dome;

        /// <summary>이 돔이 얹힌 행성 (행성의 자식일 때만; 다른 천체 위의 돔은 null). 매 프레임 불리는 Intercept 가 쓰므로 한 번만 찾아 둔다.</summary>
        Planet OwnerPlanet
        {
            get
            {
                if (!ownerPlanetResolved)
                {
                    ownerPlanet = Body as Planet;
                    ownerPlanetResolved = ownerPlanet != null || Body != null; // 천체를 찾았을 때만 확정 (아직 부모가 없으면 다음에 다시 찾는다)
                }
                return ownerPlanet;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetDomes()
        {
            Domes.Clear();
            interceptStamp = 0;
        }

        void Awake()
        {
            GameManager gm = GameManager.Instance;
            ShieldConfig cfg = gm != null ? gm.Config.shield : new ShieldConfig();
            model = new ShieldModel(cfg.maxHp, cfg.regenDelaySeconds, cfg.regenPerSecond, cfg.restartSeconds);
            visual = cfg;
            radius = cfg.radius;

            if (dome != null)
            {
                dome.localScale = Vector3.one * (radius * 2f); // 프리팹의 돔 지름을 설정 반지름에 맞춘다
                domeRenderer = dome.GetComponent<Renderer>();
                if (domeRenderer != null && domeRenderer.sharedMaterial != null)
                {
                    domeBlock = new MaterialPropertyBlock();
                    domeBaseColor = domeRenderer.sharedMaterial.GetColor(BaseColorId);
                    domeEmission = domeRenderer.sharedMaterial.GetColor(EmissionColorId);
                }
            }
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            if (!Domes.Contains(this)) Domes.Add(this);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            Domes.Remove(this);
        }

        void Update()
        {
            if (SimulationLoop.IsDriving) return; // 5차 1단계: 시간 배속 중에는 SimulationLoop 가 하위 스텝마다 Tick 을 부른다
            Tick(Time.deltaTime);
        }

        /// <summary>한 틱 진행 (회복 / 재가동 카운트다운 / 돔 표시). Update 가 매 프레임 부르고, 테스트는 dt 를 정해 직접 부른다.</summary>
        public void Tick(float dt)
        {
            if (IsDestroyed || model == null) return;
            model.Tick(dt, Efficiency);
            flash = Mathf.Max(0f, flash - dt / Mathf.Max(0.01f, visual.hitFlashSeconds));
            RefreshDomeVisual();
        }

        /// <summary>디버그/테스트용: 보호막 체력을 직접 지정한다 (0 이하면 오프라인 상태로).</summary>
        public void SetHealth(float health)
        {
            model.SetHealth(health);
            RefreshDomeVisual();
        }

        ShieldHit Absorb(Meteor meteor, Vector3 contactPoint)
        {
            ShieldHit hit = model.Hit(meteor.Health);
            LastHitPoint = contactPoint;
            flash = 1f;
            Fx.Spark(contactPoint);
            CombatAudio.ShieldHit(contactPoint);   // 소리-2단계: 돔이 운석을 막은 접촉마다 한 번 (운석이 돔 둘을 지나면 접촉이 둘이라 소리도 둘)
            RefreshDomeVisual();
            return hit;
        }

        void RefreshDomeVisual()
        {
            if (domeRenderer == null) return;
            bool active = IsActive;
            domeRenderer.enabled = active;
            if (!active || domeBlock == null) return;

            // 체력이 줄수록 옅어지고, 막은 순간에는 잠깐 밝아진다 (값은 GameConfig.shield 의 돔 연출 필드; 기본값은 재질 발광 피크 0.08 x 최대 4배 = 0.32 <= 1.8)
            float ratio = HealthRatio;
            Color baseColor = domeBaseColor;
            baseColor.a = Mathf.Clamp01(domeBaseColor.a * Mathf.Lerp(visual.lowHealthAlphaScale, 1f, ratio) + flash * visual.hitFlashAlphaBoost);
            Color emission = domeEmission * (Mathf.Lerp(visual.lowHealthEmissionScale, 1f, ratio) + flash * visual.hitFlashEmissionBoost);
            domeBlock.SetColor(BaseColorId, baseColor);
            domeBlock.SetColor(EmissionColorId, emission);
            domeRenderer.SetPropertyBlock(domeBlock);
        }

        /// <summary>
        /// 운석이 이번 프레임에 from 에서 to 로 움직였다 (월드 좌표, 운석 중심의 선분). 이 선분이 닿는 켜진 돔을 닿는 순서대로 처리한다:
        /// 돔마다 운석 체력만큼 보호막 체력이 줄고, 운석 체력이 보호막 체력 이하면 운석은 거기서 사라지고(true), 더 크면 보호막이 꺼지고 운석은 남은 체력으로 계속 낙하해
        /// 다음 돔을 같은 규칙으로 처리한다. 모든 돔을 지나면 false (운석은 살아 있고 체력만 줄었을 수 있다).
        /// 돔은 행성의 자식이라 행성과 함께 돈다: 돔 중심을 이 프레임 시작 시점의 자세(undoSpin = 행성이 이 프레임에 돈 만큼의 역회전)와 지금 자세 사이에서 직선으로 움직인 것으로 보고,
        /// 운석 선분을 돔에 대한 상대 선분으로 바꿔 판정한다. 접촉 반경 = 돔 반지름 + 운석 시각 반지름 (운석 구가 돔 구에 닿는 순간).
        /// 시작점이 이미 돔 안이면(꺼져 있던 돔이 켜진 경우 등) 그 프레임 시작에 닿은 것으로 본다.
        /// frameFraction (2차 7단계): 운석 선분이 프레임 전체가 아니라 앞쪽 일부(소행성에 먼저 닿는 프레임에서 소행성 접촉 지점까지)일 때 그 비율.
        /// 돔 중심의 프레임 끝 위치를 같은 비율 지점으로 당겨 운석 선분의 끝 시각과 맞춘다. 기본 1 = 프레임 전체(기존 동작).
        /// </summary>
        public static bool Intercept(Meteor meteor, Vector3 from, Vector3 to, Quaternion undoSpin, float frameFraction = 1f)
        {
            if (Domes.Count == 0 || meteor == null || !meteor.IsAlive) return false;
            float meteorRadius = meteor.Settings.visualRadius;
            int stamp = ++interceptStamp; // 이 호출에서 이미 처리한 돔을 표시한다 (Unity 객체 비교 없이)

            while (meteor.IsAlive)
            {
                ShieldGenerator best = null;
                float bestT = float.MaxValue;
                for (int i = 0; i < Domes.Count; i++)
                {
                    ShieldGenerator d = Domes[i];
                    if (d.handledStamp == stamp) continue;

                    Vector3 end = d.transform.position;
                    Vector3 start = end;
                    Planet planet = d.OwnerPlanet;
                    if (planet != null)
                    {
                        Vector3 center = planet.transform.position;
                        start = center + undoSpin * (end - center);
                    }
                    else if (d.Body is Asteroid asteroid)
                    {
                        // 소행성 위 돔 (2차 7단계): 소행성은 자전하지 않고 평행 이동만 하므로 돔 중심도 이 프레임에 소행성이 움직인 만큼 움직였다
                        start = end - asteroid.FrameDelta;
                    }
                    if (frameFraction < 1f) end = start + (end - start) * frameFraction;
                    if (!ShieldMath.SegmentSphereEntry(from - start, to - end, d.radius + meteorRadius, out float t)) continue;
                    // 닿는 돔에 대해서만 켜져 있는지(전력 효율)를 본다: 운석 수백 개 x 돔 여러 개 중 대부분은 기하 판정에서 걸러진다
                    if (t < bestT && d.IsActive)
                    {
                        best = d;
                        bestT = t;
                    }
                }
                if (best == null) return false;

                best.handledStamp = stamp;
                Vector3 contact = from + (to - from) * bestT;
                ShieldHit hit = best.Absorb(meteor, contact);
                if (hit.MeteorDestroyed)
                {
                    meteor.AbsorbedByShield(contact);
                    return true;
                }
                meteor.SetHealthAfterShield((float)hit.MeteorHealthAfter);
            }
            return true;
        }
    }
}
