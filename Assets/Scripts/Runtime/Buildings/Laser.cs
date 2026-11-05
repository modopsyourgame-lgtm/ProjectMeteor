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
    /// 3차 4단계: 최초 탐지한 표적이 살아 있고 사거리 안인 동안 교전 전력을 예약한다. 같은 망의 레이더가 소비 증가 때문에 탐지를 놓쳐도 예약은 유지하므로
    /// 소비 감소 -> 레이더 탐지 회복 -> 소비 증가의 되먹임이 없다. 탐지 상실 동안에는 실제 표적/조준/빔/피해가 없으며, 예약한 운석이 죽거나 사거리를 벗어나면 전력을 해제한다.
    /// 전력 예약 직후에도 탐지를 다시 확인해, 이전(유휴) 전력 상태의 탐지 결과로 한 발을 쏘는 일이 없게 한다.
    /// 에셋 연결 4단계: 모델의 Laser_Yaw / Laser_Pitch 노드를 <see cref="AimRig"/> 로 표적 쪽에 바로 맞추고(회전 시간 없음), 빔은 빔 소켓(Socket_Beam)에서 나간다.
    /// </summary>
    [DefaultExecutionOrder(10)]
    public sealed class Laser : Building, IPrioritizedDefense
    {
        [SerializeField, Tooltip("좌우로 도는 모델 노드 (Laser_Yaw, 로컬 Z 둘레)")] Transform yawNode;
        [SerializeField, Tooltip("상하로 도는 모델 노드 (Laser_Pitch, 로컬 X 둘레)")] Transform pitchNode;
        [SerializeField, Tooltip("빔이 나가는 소켓 (Socket_Beam): 빔의 시작점이자 방향(transform.forward)")] Transform beamSocket;
        [SerializeField] LineRenderer beam;

        ICombatTarget target;
        ICombatTarget reservedTarget;
        TurretTargetMode targetMode;
        bool engaging;
        bool beamActive;
        float sparkTimer;
        AimRig rig;

        public override BuildingKind Kind => BuildingKind.Laser;

        public override string DisplayName => "레이저";

        /// <summary>탐지 표적을 확보한 교전 동안 설정된 전력을 예약한다. 탐지가 끊겨도 해당 운석의 사망/사거리 이탈까지 예약을 유지한다.</summary>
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

        public Meteor Target => target as Meteor;
        public ICombatTarget CurrentTarget => target;
        public TurretTargetMode TargetMode { get => targetMode; set => targetMode = value; }
        public void CycleTargetMode() => TargetMode = TargetSelector.Next(TargetMode);

        /// <summary>최초 탐지한 표적에 대한 교전 전력을 예약 중인가. 현재 탐지가 끊기면 이 값이 true 여도 빔은 꺼진다.</summary>
        public bool IsEngaging => engaging;

        /// <summary>지금 빔이 실제로 나가고 있는가 (교전 중이고 효율이 0 보다 크다)</summary>
        public bool BeamActive => beamActive;

        /// <summary>지금까지 표적에 준 피해 합계 (측정용)</summary>
        public double TotalDamageDealt { get; private set; }

        AimRig Rig => rig ?? (rig = new AimRig(yawNode, pitchNode, new[] { beamSocket }));

        /// <summary>빔 시작점이자 표적 선정의 기준점 (월드 좌표): 빔 소켓의 위치</summary>
        public Vector3 EmitterWorldPosition => beamSocket != null ? beamSocket.position : transform.position + transform.up * 3f;

        /// <summary>빔이 나가는 방향 (월드, 빔 소켓의 transform.forward)</summary>
        public Vector3 AimForward => Rig.IsValid ? Rig.Forward : transform.up;

        /// <summary>발사부를 돌리는 pitch 노드의 위치 (월드). 목표 방향은 여기서 잰다.</summary>
        public Vector3 AimPivotPosition => Rig.IsValid ? Rig.PivotPosition : transform.position + transform.up * 3f;

        public Transform YawNode => yawNode;

        public Transform PitchNode => pitchNode;

        public Transform BeamSocket => beamSocket;

        public LineRenderer Beam => beam;

        void Awake()
        {
            if (beam != null) beam.enabled = false;
            GameManager gm = GameManager.Instance;
            if (gm != null) targetMode = gm.Config.laser.defaultTargetMode;
        }

        void Update()
        {
            if (SimulationLoop.IsDriving) return; // 5차 1단계: 시간 배속 중에는 SimulationLoop 가 하위 스텝마다 Tick 을 부른다
            Tick(Time.deltaTime);
        }

        /// <summary>한 틱 진행. Update 가 매 프레임 부르고, 테스트는 고정 dt 로 직접 부른다.</summary>
        public void Tick(float dt)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.State != GameState.Playing || IsDestroyed) return;
            LaserConfig cfg = gm.Config.laser;
            Vector3 origin = EmitterWorldPosition;

            target = TargetSelector.SelectForDefense(this, origin, targetMode);
            if (target != null) reservedTarget = target;
            else if (reservedTarget != null && (!TargetSelector.InDefenseRange(this, reservedTarget, origin) || reservedTarget.IsTargetable))
                reservedTarget = null; // A still-detectable target rejected by the selector is obstructed.

            // 교전 상태가 바뀌면 소비전력이 바뀐다 -> 효율을 읽기 전에 전력망을 다시 계산하게 한다
            SetEngaging(reservedTarget != null);

            float efficiency = engaging ? Efficiency : 0f;
            // Efficiency 가 새 소비를 반영해 전력망을 푼 뒤 탐지를 확인한다. 레이더와 같은 망이면 여기서 탐지를 잃을 수 있다.
            if (target != null && (!CombatTargets.Present(target) || !target.IsTargetable)) target = null;
            if (target != null && Rig.IsValid) Rig.Aim(target.TargetPosition - Rig.PivotPosition, 360f);
            origin = EmitterWorldPosition;
            if (target != null && !TargetSelector.CanEngage(this, target, origin))
            {
                // The emitter moved with the aiming rig. Only loss of detection needs the power
                // reservation that prevents a shared radar/laser circuit oscillating every frame.
                if (target.IsTargetable) { reservedTarget = null; SetEngaging(false); }
                target = null;
            }
            beamActive = target != null && engaging && efficiency > 0f;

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

                bool sparked = false;
                sparkTimer -= dt;
                if (sparkTimer <= 0f)
                {
                    Fx.Spark(end);
                    sparkTimer = cfg.sparkIntervalSeconds;
                    sparked = true;
                }

                float damage = cfg.damagePerSecond * dt * efficiency;
                TotalDamageDealt += damage;
                // 9차 4단계: 지직 소리는 지지직 간격(sparkIntervalSeconds)에 맞춰 실제로 체력이 줄었을 때만 맞은 자리(end)에서. 빔 웅웅은 BeamActive 를 읽는 루프가 맡는다.
                float healthBefore = sparked ? target.Health : 0f;
                target.TakeDamage(damage); // 표적이 이 피해로 죽으면 다음 틱에 표적이 없어져 빔이 꺼진다
                if (sparked && target.Health < healthBefore) CombatAudio.Hit(HitWeapon.Laser, end);
            }
            else
            {
                if (beam != null) beam.enabled = false;
                sparkTimer = 0f;
            }
        }

        void SetEngaging(bool value)
        {
            if (engaging == value) return;
            engaging = value;
            NotifyPowerChanged();
        }

        protected override void OnDisable()
        {
            reservedTarget = null;
            target = null;
            engaging = false;
            base.OnDisable();
            beamActive = false;
            if (beam != null) beam.enabled = false;
        }
    }
}
