using UnityEngine;

namespace ProjectMeteor
{
    public enum NukeState { Idle, Warning, Launching, Reloading }
    /// <summary>기존 건물/전선 노드를 쓰는 핵 사일로. 모델의 초기 회전과 소켓을 보존한다.</summary>
    [DefaultExecutionOrder(10)]
    public sealed class NukeSilo : Building
    {
        [SerializeField] Transform leftHatch;
        [SerializeField] Transform rightHatch;
        [SerializeField] Transform launchSocket;
        Quaternion leftRest, rightRest;
        bool restCaptured;
        GameObject round;
        CelestialBody targetBody;
        Vector3 targetDirection;
        double reload, warning;
        float notice;
        static readonly NukeConfig Defaults = new NukeConfig();

        public override BuildingKind Kind => BuildingKind.NukeSilo;
        public override string DisplayName => "핵 사일로";
        public override float Consumption => Settings.energyConsumption;

        /// <summary>경보 · 발사 중일 때 철거를 막는 사유 문장 (5차 1단계). 상수라 프레임마다 읽어도 할당이 없다</summary>
        public const string DemolishBlockedMessage = "경보 · 발사 진행 중인 핵 사일로는 철거할 수 없습니다";

        /// <summary>
        /// 경보(<see cref="NukeState.Warning"/>)나 발사(<see cref="NukeState.Launching"/>)가 진행 중이면 플레이어가 철거할 수 없다 (5차 1단계): 발사관을 열고 탄이 나가는 도중에 사라지면 안 된다.
        /// 대기(Idle)와 재장전(Reloading) 중에는 철거할 수 있다 (재장전 중에는 탄이 이미 안전하게 나가 천체 위를 독립해서 날아간다).
        /// </summary>
        public override string DemolishBlockReason => State == NukeState.Warning || State == NukeState.Launching ? DemolishBlockedMessage : null;

        public NukeConfig Settings => GameManager.Instance != null ? GameManager.Instance.Config.nuke : Defaults;
        public Transform LeftHatch => leftHatch;
        public Transform RightHatch => rightHatch;
        public Transform LaunchSocket => launchSocket;
        public GameObject Round => round;
        public float HatchOpen01 { get; private set; }
        public NukeState State { get; private set; }
        public float ReloadRemaining => (float)System.Math.Max(0, reload);
        public float WarningRemaining => (float)System.Math.Max(0, warning);
        public int LaunchCount { get; private set; }
        public NukeWarhead LastWarhead { get; private set; }
        public Missile FlyingMissile => round != null ? round.GetComponent<Missile>() : null;

        void Start() => EnsureRound();
        void Update()
        {
            if (SimulationLoop.IsDriving) return; // 5차 1단계: 시간 배속 중에는 SimulationLoop 가 하위 스텝마다 Tick 을 부른다
            Tick(Time.deltaTime);
        }

        static bool ValidDirection(Vector3 local) => CompassMath.Finite(local) && local.sqrMagnitude > 1e-10f &&
            SurfaceNav.Finite(local.sqrMagnitude);

        public double FlightSecondsTo(CelestialBody body, Vector3 localDirection)
        {
            if (body == null || launchSocket == null || !(Settings.missileSpeed > 0f) || !ValidDirection(localDirection))
                return double.PositiveInfinity;
            Vector3 stowed = launchSocket.position - launchSocket.forward * Settings.stowDepth;
            Vector3 exit = transform.position + transform.up * Settings.safeExitHeight;
            double travel = Vector3.Distance(stowed, exit) + SurfaceFlightPath.Distance(body.transform.InverseTransformPoint(exit),
                localDirection.normalized * body.Radius, body.Radius + Mathf.Max(0f, Settings.cruiseHeight));
            return travel / Settings.missileSpeed;
        }

        public bool CanOrderStrike(CelestialBody body, Vector3 localDirection, out string reason)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.State != GameState.Playing || IsDestroyed || !isActiveAndEnabled) reason = "사일로 사용 불가";
            else if (body == null || body != gm.Planet || !ValidDirection(localDirection)) reason = "행성 표면 좌표를 선택하세요";
            else if (State != NukeState.Idle || reload > 0) reason = "경보·발사·재장전 중";
            else if (!(PowerSatisfaction > 0)) reason = "사일로 전력 부족";
            else if (launchSocket == null || gm.Catalog == null || gm.Catalog.nukeMissilePrefab == null) reason = "발사할 탄두가 없습니다";
            else if (!gm.Wallet.CanAfford(new ResourceCost(0, Settings.warheadCost))) reason = "핵탄두 광석 부족";
            else if (!(FlightSecondsTo(body, localDirection) <= Settings.missileLifetime)) reason = "설정된 탄두 수명 안에 도달할 수 없습니다";
            else { reason = null; return true; }
            return false;
        }

        public bool TryOrderStrike(CelestialBody body, Vector3 localDirection, out string reason)
        {
            if (!CanOrderStrike(body, localDirection, out reason)) return false;
            if (EnsureRound() == null || FlyingMissile == null) { reason = "발사할 탄두가 없습니다"; return false; }
            targetBody = body;
            targetDirection = localDirection.normalized;
            warning = Mathf.Max(0f, Settings.warningSeconds);
            State = NukeState.Warning;
            return true;
        }

        public void Tick(float dt)
        {
            var gm = GameManager.Instance;
            if (gm == null || gm.State != GameState.Playing || IsDestroyed) return;
            dt = Mathf.Max(0, dt);
            notice = Mathf.Max(0, notice - dt);
            reload = System.Math.Max(0, reload - dt * PowerSatisfaction);
            if (State == NukeState.Launching)
            {
                if (round == null || (FlyingMissile != null && FlyingMissile.Outcome != MissileOutcome.Flying)) OnSafeExit();
                return;
            }
            if (State == NukeState.Reloading)
            {
                CloseHatches(dt);
                if (reload > 0 || round != null) return;
                State = NukeState.Idle;
            }
            if (State == NukeState.Warning)
            {
                if (PowerSatisfaction <= 0 || targetBody == null)
                {
                    CancelWarning(); CloseHatches(dt); return;
                }
                warning = System.Math.Max(0, warning - dt);
                SetHatchOpen(Settings.warningSeconds > 0 ? 1 - WarningRemaining / Settings.warningSeconds : 1);
                if (warning > 0) return;
                // 경보 동안 사라지거나 자원이 다른 곳에 쓰였을 수 있다. 발사 직전에 다시 검증하고 한 번만 결제한다.
                if (!(FlightSecondsTo(targetBody, targetDirection) <= Settings.missileLifetime)) { CancelWarning(); return; }
                if (EnsureRound() == null || FlyingMissile == null) { CancelWarning(); return; }
                if (!gm.Wallet.TrySpend(new ResourceCost(0, Settings.warheadCost))) { NotifyInsufficient(gm); CancelWarning(); return; }
                Launch();
                return;
            }
            CloseHatches(dt);
            EnsureRound();
        }

        void Launch()
        {
            GameObject prepared = EnsureRound();
            if (prepared == null) return;
            State = NukeState.Launching;
            SetHatchOpen(1);
            LaunchCount++;
            reload = Mathf.Max(0, Settings.reloadSeconds);
            LastWarhead = new NukeWarhead(this, targetBody, targetDirection);
            // 이탈 중에도 천체의 움직임을 따라 발사관과 나란히 이동한다. 안전 이탈 뒤 부모를 뗀다.
            prepared.transform.SetParent(Body != null ? Body.transform : null, true);
            var missile = prepared.GetComponent<Missile>();
            missile.InitPointFlight(Settings.missileSpeed, Settings.missileLifetime, LastWarhead.Guidance, LastWarhead.Arrived);
            var exhaust = prepared.GetComponent<NukeExhaust>();
            if (exhaust != null) exhaust.Ignite(Settings);
            CombatAudio.SiloLaunch(prepared.transform.position);   // 9차 4단계: 같은 발사 소리를 낮은 음높이로 (핵 폭발은 NukeEffects 가 폭심에서 낸다)
        }

        public void OnSafeExit() => State = NukeState.Reloading;

        void CancelWarning()
        {
            State = NukeState.Idle; warning = 0; targetBody = null;
        }

        void CloseHatches(float dt) => SetHatchOpen(Mathf.MoveTowards(HatchOpen01, 0, Settings.hatchCloseSeconds > 0 ? dt / Settings.hatchCloseSeconds : 1));

        void NotifyInsufficient(GameManager gm)
        {
            if (notice > 0) return;
            gm.ToastDenied("핵탄두 광석 부족 (필요 광석 " + Settings.warheadCost + ")");
            notice = Settings.resourceNoticeInterval;
        }

        public void SetHatchOpen(float open01)
        {
            if (leftHatch == null || rightHatch == null) return;
            if (!restCaptured)
            {
                leftRest = leftHatch.localRotation;
                rightRest = rightHatch.localRotation;
                restCaptured = true;
            }
            HatchOpen01 = Mathf.Clamp01(open01);
            leftHatch.localRotation = leftRest * Quaternion.AngleAxis(Settings.hatchOpenDegrees * HatchOpen01, Vector3.up);
            rightHatch.localRotation = rightRest * Quaternion.AngleAxis(-Settings.hatchOpenDegrees * HatchOpen01, Vector3.up);
        }

        /// <summary>장전된 탄은 한 개만. 회전 0 부모 아래 FBX의 초기 회전은 바꾸지 않는다.</summary>
        public GameObject EnsureRound()
        {
            if (round != null || IsDestroyed || launchSocket == null || reload > 0 || State == NukeState.Launching) return round;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.Catalog.nukeMissilePrefab == null) return null;
            round = Instantiate(gm.Catalog.nukeMissilePrefab, transform);
            round.name = "NukeRound";
            round.transform.SetPositionAndRotation(launchSocket.position - launchSocket.forward * Settings.stowDepth,
                Quaternion.LookRotation(launchSocket.forward, transform.forward));
            var missile = round.GetComponent<Missile>();
            if (missile != null) missile.enabled = false;
            return round;
        }
    }
}
