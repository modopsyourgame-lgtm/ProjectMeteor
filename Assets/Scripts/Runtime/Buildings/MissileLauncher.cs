using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 미사일 발사대 (2차 4단계). 사거리 안에서 표적(공용 TargetSelector, 가장 가까운 운석 고정)을 잡으면 유도 미사일(<see cref="Missile"/>)을 쏜다.
    /// 재장전 시간이 있다: 전력 효율 e 에서 재장전 타이머는 dt x e 만큼 줄어든다 (효율 0 이면 멈추고, 장전이 끝나 있어도 효율 0 이면 쏘지 않는다).
    /// 동시에 날 수 있는 미사일 수에는 제한이 없다. 표적 선정은 매 틱 다시 하고 표적을 붙들지 않는다.
    /// 실행 순서 10: 운석(<see cref="Meteor"/>, 기본 순서 0)이 이번 프레임 위치로 옮겨 간 뒤에 미사일을 만들어야 미사일이 첫 Step 에서 쓰는 '지난 표적 위치'가 같은 시점의 값이다.
    /// 에셋 연결 4단계: 모델의 MissileLauncher_Yaw / MissileLauncher_Pitch 노드를 <see cref="AimRig"/> 로 표적 쪽에 바로 맞추고(회전 시간 없음),
    /// 미사일은 미사일 소켓(Socket_Missile_01~04)에서 번갈아 소켓의 transform.forward 방향으로 나간다.
    /// </summary>
    [DefaultExecutionOrder(10)]
    public sealed class MissileLauncher : Building, IPrioritizedDefense
    {
        [SerializeField, Tooltip("좌우로 도는 모델 노드 (MissileLauncher_Yaw, 로컬 Z 둘레)")] Transform yawNode;
        [SerializeField, Tooltip("상하로 도는 모델 노드 (MissileLauncher_Pitch, 로컬 X 둘레)")] Transform pitchNode;
        [SerializeField, Tooltip("미사일 소켓 (Socket_Missile_01~04): 미사일은 번갈아 여기서 나간다")] Transform[] sockets;

        ICombatTarget target;
        TurretTargetMode targetMode;
        float reloadRemaining;
        AimRig rig;

        public override BuildingKind Kind => BuildingKind.MissileLauncher;

        public override string DisplayName => "미사일 발사대";

        public override float Consumption
        {
            get
            {
                GameManager gm = GameManager.Instance;
                return gm != null ? gm.Config.missileLauncher.energyConsumption : 0f;
            }
        }

        /// <summary>전력 효율 0~1 (전력망 충족률)</summary>
        public float Efficiency => PowerSatisfaction;

        public Meteor Target => target as Meteor;
        public ICombatTarget CurrentTarget => target;
        public TurretTargetMode TargetMode { get => targetMode; set => targetMode = value; }
        public void CycleTargetMode() => TargetMode = TargetSelector.Next(TargetMode);

        void Awake()
        {
            GameManager gm = GameManager.Instance;
            if (gm != null) targetMode = gm.Config.missileLauncher.defaultTargetMode;
        }

        /// <summary>지금까지 쏜 미사일 수</summary>
        public int MissilesLaunched { get; private set; }

        /// <summary>재장전이 끝나기까지 남은 시간 (효율 100% 기준 초, 0 이면 장전 완료)</summary>
        public float ReloadRemaining => Mathf.Max(0f, reloadRemaining);

        public bool IsLoaded => reloadRemaining <= 0f;

        AimRig Rig => rig ?? (rig = new AimRig(yawNode, pitchNode, sockets));

        /// <summary>발사 장치가 지금 가리키는 방향 (월드, 미사일 소켓 앞쪽의 평균)</summary>
        public Vector3 AimForward => Rig.IsValid ? Rig.Forward : transform.up;

        /// <summary>발사 장치를 돌리는 pitch 노드의 위치 (월드). 목표 방향은 여기서 잰다.</summary>
        public Vector3 AimPivotPosition => Rig.IsValid ? Rig.PivotPosition : transform.position + transform.up * 1.5f;

        public Transform YawNode => yawNode;

        public Transform PitchNode => pitchNode;

        public IReadOnlyList<Transform> Sockets => sockets;

        /// <summary>표적 선정의 기준점 (월드 좌표): 미사일 소켓 네 개의 가운데</summary>
        public Vector3 MuzzleWorldPosition => Rig.IsValid ? Rig.Origin : transform.position + transform.up * 1.5f;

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
            MissileLauncherConfig cfg = gm.Config.missileLauncher;

            float efficiency = Efficiency;
            if (reloadRemaining > 0f) reloadRemaining -= dt * efficiency;

            target = TargetSelector.SelectForDefense(this, MuzzleWorldPosition, targetMode);
            if (target == null)
            {
                if (reloadRemaining < 0f) reloadRemaining = 0f; // 쏠 곳이 없는 동안 타이머가 음수로 쌓이지 않게
                return;
            }

            bool loft = TargetSelector.UsesLoft(this, target);
            PointHeadAt(loft ? AimPivotPosition + transform.up : target.TargetPosition);
            if (efficiency > 0f && reloadRemaining <= 0f && Launch(gm, cfg))
            {
                // 대입이 아니라 누적: 프레임 간격에 걸린 초과분(음수)을 다음 장전에 이월해야 저프레임에서도 평균 발사 간격이 유지된다.
                reloadRemaining += Mathf.Max(0.05f, cfg.reloadSeconds);
            }
            else if (reloadRemaining < 0f)
            {
                reloadRemaining = 0f;
            }
        }

        /// <summary>미사일 소켓(번갈아)의 위치에서 소켓의 transform.forward 방향으로 미사일을 만든다 (발사 장치는 이미 표적 쪽을 향해 있다).</summary>
        bool Launch(GameManager gm, MissileLauncherConfig cfg)
        {
            GameObject prefab = gm.Catalog != null ? gm.Catalog.missilePrefab : null;
            if (prefab == null) return false;

            Vector3 origin, direction;
            if (Rig.IsValid)
            {
                Transform socket = sockets[MissilesLaunched % sockets.Length];
                origin = socket.position;
                direction = socket.forward;
            }
            else
            {
                origin = MuzzleWorldPosition;
                direction = target.TargetPosition - origin;
                direction = direction.sqrMagnitude > 1e-6f ? direction.normalized : transform.up;
            }

            if (!TargetSelector.CanEngage(this, target, origin)) return false;
            GameObject go = Instantiate(prefab, origin, Quaternion.LookRotation(direction, transform.up));
            go.name = prefab.name;
            var missile = go.GetComponent<Missile>();
            if (missile == null)
            {
                Destroy(go);
                return false;
            }
            missile.InitCombat(target, direction, cfg, transform);
            if (TargetSelector.UsesLoft(this, target)) missile.BeginGroundApproach(Body, cfg);
            MissilesLaunched++;
            Fx.Spark(origin);
            CombatAudio.MissileLaunch(origin);   // 9차 4단계: 발사음은 소켓 위치에서 (연출과 같은 억제 규칙)
            return true;
        }

        /// <summary>
        /// 발사 장치를 표적 쪽으로 즉시 돌린다 (회전 시간 없음 - 미사일이 유도되므로 정밀 조준이 필요 없다).
        /// 포탑과 같은 Yaw/Pitch 분해라서 표적이 바로 위에 있어도 안정적이다.
        /// </summary>
        void PointHeadAt(Vector3 worldPoint)
        {
            if (!Rig.IsValid) return;
            Rig.Aim(worldPoint - Rig.PivotPosition, 360f);
        }
    }
}
