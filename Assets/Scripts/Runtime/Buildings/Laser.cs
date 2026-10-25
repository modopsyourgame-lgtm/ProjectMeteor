using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 레이저 (2차 4단계). 사거리 안에서 표적(공용 TargetSelector, 가장 가까운 운석 고정)을 잡으면 지속 빔으로 초당 피해를 준다:
    /// 틱마다 damagePerSecond x dt x 전력 효율 만큼 표적 체력을 깎는다 (Meteor.TakeDamage 가 float 누적 피해를 그대로 받는다).
    /// 소비전력은 '교전 중'(사거리 안 표적이 있는 동안)에만 낸다 - 표적이 없으면 0. 교전 여부는 전력 효율과 무관하게 정한다:
    /// 효율로 정하면 전력이 없을 때 (소비 0 -> 충족률 1 -> 빔 켜짐 -> 소비 발생 -> 충족률 0 -> 빔 꺼짐 ...) 매 프레임 깜박이기 때문이다.
    /// 교전 중인데 효율이 0 이면 빔은 꺼진 채 전력만 요구한다. 교전 상태가 바뀔 때는 전력망을 다시 계산하도록 알린다(<see cref="Building.NotifyPowerChanged"/>).
    /// 실행 순서 10 (2차 5단계): 운석(<see cref="Meteor"/> 0)이 움직이고 탐지 시스템(<see cref="DetectionSystem"/> 5)이 이번 프레임의 탐지 여부를 계산한 뒤에 표적을 고른다.
    /// 알려진 한계 (2차 5단계, 막지 않았다): 전력이 연결된 <see cref="Radar"/> 와 같은 전력망이면 교전 중 소비가 충족률을 내려 레이더 기여(= 탐지 고도)가 줄고,
    /// 표적 고도가 '교전 중 탐지 고도 &lt; 고도 &lt;= 유휴 탐지 고도' 이면 표적이 미탐지가 되어 다음 틱에 교전이 풀리고, 소비가 0 이 되어 충족률이 돌아오면 다시 탐지되는 되먹임이 생긴다(빔이 한 틱씩 번갈아 켜지고 꺼짐).
    /// 시설 사거리가 탐지 고도보다 길어야 닿으므로 기본 설정(레이저 사거리 70m &lt; 기본 탐지 고도 500m)에서는 나타나지 않는다. 레이더를 다른 전력망에 두거나 교전 중 소비를 감당하는 생산을 두면 안정적이다
    /// (<c>DetectionTargetingPlayTests.ALaserAndAPoweredRadarOnOneGrid_...</c> 이 현재 동작과 대조군을 고정한다).
    /// </summary>
    [DefaultExecutionOrder(10)]
    public sealed class Laser : Building
    {
        [SerializeField] Transform emitter;
        [SerializeField] LineRenderer beam;

        Meteor target;
        bool engaging;
        bool beamActive;
        float sparkTimer;

        public override BuildingKind Kind => BuildingKind.Laser;

        public override string DisplayName => "레이저";

        /// <summary>빔을 유지하는 동안(교전 중)만 설정된 전력을 쓰고, 표적이 없으면 0.</summary>
        public override float Consumption
        {
            get
            {
                if (!engaging) return 0f;
                GameManager gm = GameManager.Instance;
                return gm != null ? gm.Config.laser.energyConsumption : 0f;
            }
        }

        /// <summary>전력 효율 0~1 (전력망 충족률)</summary>
        public float Efficiency => PowerSatisfaction;

        public Meteor Target => target;

        /// <summary>사거리 안에 표적이 있어 빔을 유지하려는 중인가 (전력을 요구한다)</summary>
        public bool IsEngaging => engaging;

        /// <summary>지금 빔이 실제로 나가고 있는가 (교전 중이고 효율이 0 보다 크다)</summary>
        public bool BeamActive => beamActive;

        /// <summary>지금까지 표적에 준 피해 합계 (측정용)</summary>
        public double TotalDamageDealt { get; private set; }

        /// <summary>빔 시작점이자 표적 선정의 기준점 (월드 좌표)</summary>
        public Vector3 EmitterWorldPosition => emitter != null ? emitter.position : transform.position + transform.up * 3f;

        public LineRenderer Beam => beam;

        void Awake()
        {
            if (beam != null) beam.enabled = false;
        }

        void Update()
        {
            Tick(Time.deltaTime);
        }

        /// <summary>한 틱 진행. Update 가 매 프레임 부르고, 테스트는 고정 dt 로 직접 부른다.</summary>
        public void Tick(float dt)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || IsDestroyed) return;
            LaserConfig cfg = gm.Config.laser;
            Vector3 origin = EmitterWorldPosition;

            target = TargetSelector.Select(Meteor.Active, origin, cfg.range, TurretTargetMode.Nearest);

            // 교전 상태가 바뀌면 소비전력이 바뀐다 -> 효율을 읽기 전에 전력망을 다시 계산하게 한다
            bool wantsPower = target != null;
            if (wantsPower != engaging)
            {
                engaging = wantsPower;
                NotifyPowerChanged();
            }

            float efficiency = engaging ? Efficiency : 0f;
            beamActive = engaging && efficiency > 0f;

            if (beamActive)
            {
                Vector3 end = target.TargetPosition;
                if (beam != null)
                {
                    beam.enabled = true;
                    beam.widthMultiplier = cfg.beamWidth;
                    beam.SetPosition(0, origin);
                    beam.SetPosition(1, end);
                }

                sparkTimer -= dt;
                if (sparkTimer <= 0f)
                {
                    Fx.Spark(end);
                    sparkTimer = cfg.sparkIntervalSeconds;
                }

                float damage = cfg.damagePerSecond * dt * efficiency;
                TotalDamageDealt += damage;
                target.TakeDamage(damage); // 표적이 이 피해로 죽으면 다음 틱에 표적이 없어져 빔이 꺼진다
            }
            else
            {
                if (beam != null) beam.enabled = false;
                sparkTimer = 0f;
            }
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            beamActive = false;
            if (beam != null) beam.enabled = false;
        }
    }
}
