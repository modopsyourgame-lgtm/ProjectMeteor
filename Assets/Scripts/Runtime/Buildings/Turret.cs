using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 자동 기관총 포탑. 에너지를 소비하고, 사거리 안 운석을 자동으로 조준·사격한다.
    /// 전력 부족 시: 전력망 충족률(생산÷소비)만큼 발사 간격이 길어지고, 0이면 완전히 멈춘다.
    /// 실행 순서 10 (2차 5단계): 운석(<see cref="Meteor"/> 0)이 움직이고 탐지 시스템(<see cref="DetectionSystem"/> 5)이 이번 프레임의 탐지 여부를 계산한 뒤에 표적을 고른다.
    /// 에셋 연결 4단계: 모델의 Turret_Yaw / Turret_Pitch 노드를 <see cref="AimRig"/> 로 돌려 조준하고, 총알은 포구 소켓(Socket_Muzzle_01/02)에서
    /// 소켓의 transform.forward 방향으로 번갈아 나간다.
    /// </summary>
    [DefaultExecutionOrder(10)]
    public sealed class Turret : Building, IPrioritizedDefense
    {
        [SerializeField, Tooltip("좌우로 도는 모델 노드 (Turret_Yaw, 로컬 Z 둘레)")] Transform yawNode;
        [SerializeField, Tooltip("상하로 도는 모델 노드 (Turret_Pitch, 로컬 X 둘레)")] Transform pitchNode;
        [SerializeField, Tooltip("포구 소켓 (Socket_Muzzle_01, 02): 총알은 번갈아 여기서 나간다")] Transform[] muzzles;

        ICombatTarget target;
        float fireTimer;
        float aimError = 180f;
        int nextMuzzle;
        AimRig rig;
        TurretTargetMode targetMode = TurretTargetMode.Nearest;

        public override BuildingKind Kind => BuildingKind.Turret;

        /// <summary>
        /// 이 포탑의 조준 기준 (포탑마다 따로). 새로 지은 포탑은 GameConfig.turret.defaultTargetMode 로 시작하고,
        /// 플레이어가 바라보고 T키로 바꾼다 (PlayerInteractor). 표적은 매 틱 이 기준으로 다시 고르므로 바꾸면 다음 틱부터 적용된다.
        /// </summary>
        public TurretTargetMode TargetMode
        {
            get => targetMode;
            set => targetMode = value;
        }
        public void CycleTargetMode() => TargetMode = TargetSelector.Next(TargetMode);

        AimRig Rig => rig ?? (rig = new AimRig(yawNode, pitchNode, muzzles));

        /// <summary>표적 선정의 기준점인 총구 (월드 좌표): 포구 소켓 둘의 가운데. 포신이 돌면 따라 움직인다.</summary>
        public Vector3 MuzzleWorldPosition => Rig.IsValid ? Rig.Origin : transform.position + transform.up * 1.2f;

        /// <summary>포신이 지금 가리키는 방향 (월드, 포구 소켓 앞쪽의 평균)</summary>
        public Vector3 AimForward => Rig.IsValid ? Rig.Forward : transform.forward;

        /// <summary>포신을 돌리는 pitch 노드의 위치 (월드). 목표 방향은 여기서 잰다.</summary>
        public Vector3 AimPivotPosition => Rig.IsValid ? Rig.PivotPosition : transform.position + transform.up * 1.2f;

        public Transform YawNode => yawNode;

        public Transform PitchNode => pitchNode;

        public IReadOnlyList<Transform> Muzzles => muzzles;

        /// <summary>마지막 틱의 조준 오차 (도). 표적이 없으면 마지막 값 그대로</summary>
        public float AimError => aimError;

        void Awake()
        {
            // 건설 경로(BuildingService.Place)도 테스트의 직접 Instantiate 도 같은 곳을 지난다. 게임이 없으면(에디터 도구 등) 코드 기본값 Nearest.
            GameManager gm = GameManager.Instance;
            if (gm != null) targetMode = gm.Config.turret.defaultTargetMode;
        }

        public override string DisplayName => "기관총 포탑";

        public override float Consumption
        {
            get
            {
                GameManager gm = GameManager.Instance;
                return gm != null ? gm.Config.turret.energyConsumption : 0f;
            }
        }

        /// <summary>전력 효율 0~1 (전력망 충족률)</summary>
        public float Efficiency => PowerSatisfaction;

        public Meteor Target => target as Meteor;
        public ICombatTarget CurrentTarget => target;

        public int ShotsFired { get; private set; }

        /// <summary>9차 4단계: 연사 루프를 이 시각(<see cref="CombatAudio.Now"/> 기준 실시간 초)까지 유지한다. 마지막 발사 + turretLoopHoldSeconds. <see cref="CombatAudio"/> 가 매 프레임 읽는다.</summary>
        public double AudioBurstUntil { get; set; }

        void Update()
        {
            if (SimulationLoop.IsDriving) return; // 5차 1단계: 시간 배속 중에는 SimulationLoop 가 하위 스텝마다 Tick 을 부른다
            Tick(Time.deltaTime);
        }

        /// <summary>한 틱 진행. Update가 매 프레임 부르고, 테스트는 고정 dt로 직접 부른다.</summary>
        public void Tick(float dt)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.State != GameState.Playing || IsDestroyed) return;
            TurretConfig cfg = gm.Config.turret;
            Vector3 origin = MuzzleWorldPosition;

            // 표적은 매 틱 고른 기준으로 다시 고른다. 이전에는 한 번 고른 표적을 살아 있고 사거리 안인 동안 붙들었지만,
            // 그러면 더 가까운/더 급한 운석이 나타나도 기준이 지켜지지 않는다. (공용 선택기: TargetSelector)
            target = TargetSelector.SelectForDefense(this, origin, targetMode);

            if (target == null)
            {
                fireTimer = Mathf.Max(0f, fireTimer - dt);
                return;
            }

            Vector3 aimPoint = target.TargetPosition;
            aimError = Rig.IsValid ? Rig.Aim(aimPoint - Rig.PivotPosition, cfg.turnSpeedDeg * dt) : 0f;

            float efficiency = Efficiency;
            // 전력이 모자라면 재장전이 그만큼 느려진다. 조준을 기다리는 동안엔 쿨다운이 음수로 쌓이지 않게 한다(정렬 직후 연발 방지).
            if (fireTimer > 0f) fireTimer -= dt * efficiency;
            if (efficiency > 0f && fireTimer <= 0f && aimError <= cfg.aimToleranceDeg)
            {
                if (!Fire(cfg, aimPoint)) { fireTimer = Mathf.Max(0, fireTimer); return; }
                // 대입이 아니라 누적: 프레임 간격에 걸린 초과분을 다음 발에 이월해야 저프레임에서도 평균 발사율이 유지된다.
                fireTimer += 1f / Mathf.Max(0.01f, cfg.fireRate);
            }
        }

        /// <summary>
        /// 포구 소켓(번갈아)에서 소켓의 앞쪽 방향으로 쏜다: 예광은 소켓 위치에서 transform.forward 로 표적까지의 거리만큼 뻗는다.
        /// 피해는 조준 오차가 허용 범위 안일 때 표적에 바로 준다 (히트스캔).
        /// </summary>
        bool Fire(TurretConfig cfg, Vector3 aimPoint)
        {
            Vector3 origin, end;
            Transform muzzle = null;
            if (Rig.IsValid)
            {
                Transform socket = muzzles[nextMuzzle++ % muzzles.Length];
                muzzle = socket;
                origin = socket.position;
                end = origin + socket.forward * Vector3.Distance(origin, aimPoint);
            }
            else
            {
                origin = MuzzleWorldPosition;
                end = aimPoint;
            }
            if (!TargetSelector.CanEngage(this, target, origin)) return false;
            ShotsFired++;
            Transform bodyFrame = Body != null ? Body.transform : null;
            Fx.DefenseShot(origin, end, muzzle, bodyFrame);
            Fx.Spark(aimPoint, bodyFrame);
            // 9차 4단계 전투 소리: 규칙(피해 호출의 순서 · 인자)은 그대로이고 읽기만 더한다. 연사 루프는 상태(마지막 발사 시각)를 읽어 켜므로 배속과 무관하게 매 발 기록하고,
            // 스침 · 명중음은 연출과 같은 규칙으로 막는다. 명중음은 실제로 체력이 줄었을 때만 맞은 자리(aimPoint)에서 난다 (죽은 표적 · 피해 0 · 하강 전 침공선은 소리 없음).
            CombatAudio.NoteTurretShot(this);
            CombatAudio.Whiz(origin, end, ShotOwner.Turret);
            float healthBefore = target.Health;
            target.TakeDamage(cfg.damage);
            if (target.Health < healthBefore) CombatAudio.Hit(HitWeapon.Turret, aimPoint);
            return true;
        }
    }
}
