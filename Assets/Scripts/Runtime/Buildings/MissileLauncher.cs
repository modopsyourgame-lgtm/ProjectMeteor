using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 미사일 발사대 (2차 4단계). 표적(공용 TargetSelector)을 잡으면 유도 미사일(<see cref="Missile"/>)을 쏜다.
    /// 9차 5단계 발사관 탄창: 발사관(소켓 Socket_Missile_01~04)마다 미사일 모델이 한 발씩 실제로 얹혀 있고, 쏠 때 그 객체가 떨어져 나가 그대로 날아가며 발사관은 빈다.
    /// 다시 채우는 시계는 하나다(<see cref="TubeMagazine"/>): 재장전 시간(2.5초)마다 빈 발사관 하나에 한 발이 차므로 연사(0.5초 간격으로 발사관 수만큼) 뒤의 평균 발사 속도(초당 피해 120)는 탄창이 없던 때와 같다.
    /// 전력 효율 e 에서 재장전 · 연사 간격은 dt x e 만큼 줄어든다 (효율 0 이면 멈추고, 장전돼 있어도 효율 0 이면 쏘지 않는다).
    /// 동시에 날 수 있는 미사일 수에는 제한이 없다. 표적 선정은 매 틱 다시 하고 표적을 붙들지 않는다. 한 틱에 최대 한 발.
    /// 지상 표적은 발사대 바닥에서 지표를 따라 300m 안이면 사선이 트일 때 레이더 없이 쏘고, 밖은 전력이 들어간 레이더 구역 안일 때만 쏜다(<see cref="TargetSelector"/>). 쏘지 않는 이유는 <see cref="FireBlock"/> 에 남는다.
    /// 실행 순서 10: 운석(<see cref="Meteor"/>, 기본 순서 0)이 이번 프레임 위치로 옮겨 간 뒤에 미사일을 내보내야 미사일이 첫 Step 에서 쓰는 '지난 표적 위치'가 같은 시점의 값이다.
    /// 에셋 연결 4단계: 모델의 MissileLauncher_Yaw / MissileLauncher_Pitch 노드를 <see cref="AimRig"/> 로 표적 쪽에 바로 맞추고(회전 시간 없음), 미사일은 발사관 소켓에서 소켓의 transform.forward 방향으로 나간다.
    /// </summary>
    [DefaultExecutionOrder(10)]
    public sealed class MissileLauncher : Building, IPrioritizedDefense
    {
        [SerializeField, Tooltip("좌우로 도는 모델 노드 (MissileLauncher_Yaw, 로컬 Z 둘레)")] Transform yawNode;
        [SerializeField, Tooltip("상하로 도는 모델 노드 (MissileLauncher_Pitch, 로컬 X 둘레)")] Transform pitchNode;
        [SerializeField, Tooltip("발사관 소켓 (Socket_Missile_01~04): 미사일이 여기에 얹혀 있다가 번호 순서로 나간다")] Transform[] sockets;

        ICombatTarget target;
        TurretTargetMode targetMode;
        AimRig rig;
        TubeMagazine magazine;
        Missile[] mounted;
        readonly DefenseScan scan = new DefenseScan();
        float sinceScan;      // 10차 1단계: 마지막 표적 탐색 뒤 게임 초 (후보가 많을 때만 쓴다)
        bool hasScanned;
        int scanCount;        // 지금까지 표적을 새로 고른 횟수 (시험 · 관찰용)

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

        /// <summary>표적을 처음부터 새로 고른 횟수 (잡고 있는 표적을 그대로 쓴 틱은 세지 않는다)</summary>
        public int ScanCount => scanCount;

        /// <summary>지금까지 쏜 미사일 수</summary>
        public int MissilesLaunched { get; private set; }

        TubeMagazine Magazine => magazine ?? (magazine = new TubeMagazine(sockets != null ? sockets.Length : 1));

        /// <summary>발사관 수 (소켓 수)</summary>
        public int TubeCount => Magazine.TubeCount;

        /// <summary>장전된 발사관 수</summary>
        public int LoadedTubes => Magazine.LoadedCount;

        /// <summary>다음에 쏠 발사관 번호 (0 부터, 순환)</summary>
        public int NextTube => Magazine.NextTube;

        public bool IsTubeLoaded(int tube) => Magazine.IsLoaded(tube);

        /// <summary>이 발사관에 얹혀 있는 미사일 (빈 발사관 · 아직 얹기 전이면 null)</summary>
        public Missile MountedMissile(int tube) => mounted != null && tube >= 0 && tube < mounted.Length ? mounted[tube] : null;

        /// <summary>다음 발사관이 찰 때까지 남은 시간 (효율 100% 기준 초, 모두 차 있으면 0)</summary>
        public float ReloadRemaining => Magazine.RefillRemaining;

        /// <summary>장전된 발사관이 하나라도 있는가</summary>
        public bool IsLoaded => Magazine.LoadedCount > 0;

        /// <summary>지금 쏘지 못하는 이유 (마지막 틱이 남긴다, HUD 는 읽기만 한다)</summary>
        public FireBlock FireBlock { get; private set; } = FireBlock.NoTarget;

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

        /// <summary>한 틱 진행. Update 가 매 프레임 부르고, 테스트는 고정 dt 로 직접 부른다. 한 틱에 최대 한 발.</summary>
        public void Tick(float dt)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.State != GameState.Playing || IsDestroyed) return;
            MissileLauncherConfig cfg = gm.Config.missileLauncher;

            float efficiency = Efficiency;
            TubeMagazine tubes = Magazine;
            tubes.Advance(dt * efficiency, cfg.reloadSeconds);   // 표적이 없는 동안에도 재장전은 진행한다
            MountLoadedTubes(gm, cfg);

            if (!KeepTarget(cfg, dt))
            {
                sinceScan = 0f; hasScanned = true; scanCount++;
                scan.Reset();
                target = TargetSelector.SelectForDefense(this, MuzzleWorldPosition, targetMode, scan);
            }
            if (target == null)
            {
                tubes.EndTick(false);
                FireBlock = efficiency <= 0f ? FireBlock.NoPower : scan.Reason;
                return;
            }

            bool loft = TargetSelector.UsesLoft(this, target);
            PointHeadAt(loft ? AimPivotPosition + transform.up : target.TargetPosition);

            bool fired = false;
            if (efficiency <= 0f) FireBlock = FireBlock.NoPower;
            else if (tubes.LoadedCount <= 0) FireBlock = FireBlock.Reloading;
            else
            {
                FireBlock = FireBlock.None;   // 연사 간격을 기다리는 중이어도 교전 중이다
                // 순서대로 다음 발사관부터 쏘되, 그 소켓에서 다시 본 사선이 막혔으면 같은 틱에 다음 장전된 발사관을 시도한다 (한 틱에 한 발은 그대로).
                // 표적은 소켓 네 개의 평균 위치에서 골랐고 소켓 높이는 1.85~2.55m 로 달라서, 평균에서는 보이는데 한 소켓에서만 막힌 구도(지평선 대역 · 나무 줄기 · 건물 모서리)가 있다.
                // 이때 한 발사관에 매여 발사대 전체가 멈추면 안 된다. 쏜 발사관만 탄창에 기록한다.
                FireBlock failure = FireBlock.None;
                for (int skip = 0; skip < tubes.LoadedCount; skip++)
                {
                    int tube = tubes.PeekTube(skip);
                    if (tube < 0) break;   // 연사 간격이 아직 안 지났다
                    if (Launch(gm, cfg, tube, out FireBlock why))
                    {
                        fired = true;
                        tubes.Commit(tube, cfg.reloadSeconds, cfg.salvoIntervalSeconds);
                        break;
                    }
                    failure = why;
                }
                if (!fired && failure != FireBlock.None) { FireBlock = failure; sinceScan = float.MaxValue; }   // 잡고 있던 표적을 못 쐈다: 다음 틱에 처음부터 다시 고른다
            }
            tubes.EndTick(fired);
        }

        /// <summary>
        /// 10차 1단계: 지상 후보(적 + 둥지)가 retargetMinCandidates 보다 많으면 표적을 매 틱 처음부터 고르지 않고 retargetIntervalSeconds 마다 고른다.
        /// 발사대 50기 x 적 300마리에서 매 틱 전수 탐색이 프레임을 +20ms 늘렸다 (8단계 측정). 그 사이에는 잡고 있는 표적이 아직 있으면(살아 있고 표적이 될 수 있다) 그대로 쓰고,
        /// 표적이 사라지면 그 틱에, 발사 직전 검사(CanEngage: 사거리 · 레이더 · 사선)가 거부하면 다음 틱에 바로 다시 고른다. 표적이 없던 틱은 이유(scan)까지 그대로 이어 받는다. 후보가 적으면 항상 false 라 예전과 같다.
        /// </summary>
        bool KeepTarget(MissileLauncherConfig cfg, float dt)
        {
            float interval = cfg.retargetIntervalSeconds;
            if (!hasScanned || !(interval > 0f) || Enemy.Active.Count + Nest.Active.Count <= cfg.retargetMinCandidates) return false;
            sinceScan += dt;
            // 발사대마다 간격이 0.75~1.25배로 달라 처음에 같은 틱에 고른 발사대들도 점점 다른 프레임에 다시 고른다
            float period = interval * (0.75f + .5f * ((GetInstanceID() & 7) / 7f));
            if (sinceScan >= period) return false;
            // 사거리 · 사선은 여기서 다시 보지 않는다: 발사 직전 검사(Launch 의 CanEngage)가 소켓 위치에서 어차피 본다. 거기서 거부되면 다음 틱에 바로 다시 고른다(아래 failure).
            return target == null || CombatTargets.Present(target) && target.IsTargetable;
        }

        /// <summary>
        /// 장전된 발사관마다 미사일을 얹는다 (처음과 재장전 때). 얹은 미사일은 스스로 날지 않고(컴포넌트가 꺼져 있다) 소켓의 자식이라 발사 장치를 따라 돈다.
        /// 월드 자세로 만든 뒤 월드 값을 유지한 채 붙인다: 모델 노드의 회전 · 스케일이 미사일의 크기와 방향을 바꾸지 않는다. 앞쪽은 소켓의 transform.forward 다.
        /// </summary>
        void MountLoadedTubes(GameManager gm, MissileLauncherConfig cfg)
        {
            if (sockets == null || sockets.Length == 0) return;
            GameObject prefab = gm.Catalog != null ? gm.Catalog.missilePrefab : null;
            if (prefab == null) return;
            if (mounted == null) mounted = new Missile[sockets.Length];
            for (int i = 0; i < mounted.Length; i++)
            {
                if (mounted[i] != null || !Magazine.IsLoaded(i) || sockets[i] == null) continue;
                Transform socket = sockets[i];
                GameObject go = Instantiate(prefab, socket.position + socket.forward * cfg.mountForwardOffset, Quaternion.LookRotation(socket.forward, transform.up));
                go.name = prefab.name;
                go.transform.SetParent(socket, true);
                var missile = go.GetComponent<Missile>();
                if (missile == null) { Destroy(go); continue; }
                missile.SetMounted();   // 얹혀 있는 동안은 그림자를 그리지 않는다 (InitCombat 가 되돌린다)
                mounted[i] = missile;
            }
        }

        /// <summary>
        /// tube 번 발사관에서 쏜다: 사선을 그 소켓 위치에서 다시 보고(막히면 아무것도 바뀌지 않는다), 얹혀 있던 미사일을 떼어 소켓 위치에서 소켓의 transform.forward 방향으로 날린다.
        /// 얹힌 미사일이 없으면(소켓 없는 건물 · 얹기 전 · 시험) 새로 만들어 같은 자리에서 쏜다.
        /// 못 쐈으면 why 가 이유다: 사거리 안인데 사선만 막혔으면 <see cref="FireBlock.LineBlocked"/>, 소켓에서 본 사거리 · 레이더 밖이거나 표적이 사라졌거나 미사일을 만들 수 없으면 <see cref="FireBlock.NoTarget"/> (HUD 는 '시야 가림'으로 오해하지 않는다).
        /// </summary>
        bool Launch(GameManager gm, MissileLauncherConfig cfg, int tube, out FireBlock why)
        {
            why = FireBlock.None;
            Vector3 origin, direction;
            if (Rig.IsValid)
            {
                Transform socket = sockets[tube];
                origin = socket.position;
                direction = socket.forward;
            }
            else
            {
                origin = MuzzleWorldPosition;
                direction = target.TargetPosition - origin;
                direction = direction.sqrMagnitude > 1e-6f ? direction.normalized : transform.up;
            }

            if (!TargetSelector.CanEngage(this, target, origin))
            {
                why = CombatTargets.Present(target) && TargetSelector.InDefenseRange(this, target, origin) && target.IsTargetable ? FireBlock.LineBlocked : FireBlock.NoTarget;
                return false;
            }
            Missile missile = MountedMissile(tube);
            if (missile != null)
            {
                mounted[tube] = null;
                missile.transform.SetParent(null, true);
                missile.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(direction, transform.up));   // InitCombat 가 궤적을 비우기 전에 옮긴다
            }
            else
            {
                GameObject prefab = gm.Catalog != null ? gm.Catalog.missilePrefab : null;
                if (prefab == null) { why = FireBlock.NoTarget; return false; }
                GameObject go = Instantiate(prefab, origin, Quaternion.LookRotation(direction, transform.up));
                go.name = prefab.name;
                missile = go.GetComponent<Missile>();
                if (missile == null)
                {
                    Destroy(go);
                    why = FireBlock.NoTarget;
                    return false;
                }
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
