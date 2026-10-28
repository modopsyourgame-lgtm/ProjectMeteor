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
        readonly NukeTargeting targeting = new NukeTargeting();
        NukeAim aim;
        double reload, warning;
        float refresh, notice;
        bool initialized, automatic;
        static readonly NukeConfig Defaults = new NukeConfig();

        public override BuildingKind Kind => BuildingKind.NukeSilo;
        public override string DisplayName => "핵 사일로";
        public override float Consumption => Settings.energyConsumption;
        public NukeConfig Settings => GameManager.Instance != null ? GameManager.Instance.Config.nuke : Defaults;
        public Transform LeftHatch => leftHatch;
        public Transform RightHatch => rightHatch;
        public Transform LaunchSocket => launchSocket;
        public GameObject Round => round;
        public float HatchOpen01 { get; private set; }
        public NukeState State { get; private set; }
        public float ReloadRemaining => (float)System.Math.Max(0, reload);
        public float WarningRemaining => (float)System.Math.Max(0, warning);
        public bool Automatic { get { Initialize(); return automatic; } }
        public int LaunchCount { get; private set; }
        public int CandidateCount => aim.Count;
        public NukeWarhead LastWarhead { get; private set; }
        public Missile FlyingMissile => round != null ? round.GetComponent<Missile>() : null;

        void Start() { Initialize(); EnsureRound(); }
        void Update() => Tick(Time.deltaTime);

        void Initialize()
        {
            if (initialized) return;
            initialized = true;
            automatic = Settings.automaticByDefault;
        }

        public void ToggleAutomatic()
        {
            Initialize();
            automatic = !automatic;
            if (!automatic && State == NukeState.Warning) CancelWarning();
        }

        public void Tick(float dt)
        {
            var gm = GameManager.Instance;
            if (gm == null || IsDestroyed) return;
            Initialize();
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
                if (!automatic || PowerSatisfaction <= 0 ||
                    !targeting.TrySelect(LaunchSocket.position, Settings, WarningRemaining, out aim))
                {
                    CancelWarning(); CloseHatches(dt); return;
                }
                warning = System.Math.Max(0, warning - dt);
                SetHatchOpen(Settings.warningSeconds > 0 ? 1 - WarningRemaining / Settings.warningSeconds : 1);
                if (warning > 0) return;
                // 경보 동안 사라지거나 자원이 다른 곳에 쓰였을 수 있다. 발사 직전에 다시 검증하고 한 번만 결제한다.
                if (!targeting.TrySelect(LaunchSocket.position, Settings, 0, out aim)) { CancelWarning(); return; }
                if (EnsureRound() == null || FlyingMissile == null) { CancelWarning(); return; }
                if (!gm.Wallet.TrySpend(Settings.warheadCost)) { NotifyInsufficient(gm); CancelWarning(); return; }
                Launch();
                return;
            }
            CloseHatches(dt);
            EnsureRound();
            if (!automatic || round == null || PowerSatisfaction <= 0) return;
            refresh -= dt;
            if (refresh > 0) return;
            refresh = Mathf.Max(.01f, Settings.targetRefreshSeconds);
            if (!targeting.TrySelect(LaunchSocket.position, Settings, Settings.warningSeconds, out aim)) return;
            if (!gm.Wallet.CanAfford(Settings.warheadCost)) { NotifyInsufficient(gm); return; }
            State = NukeState.Warning;
            warning = Mathf.Max(0, Settings.warningSeconds);
        }

        void Launch()
        {
            GameObject prepared = EnsureRound();
            if (prepared == null) return;
            State = NukeState.Launching;
            SetHatchOpen(1);
            LaunchCount++;
            reload = Mathf.Max(0, Settings.reloadSeconds);
            LastWarhead = new NukeWarhead(this, aim);
            // 이탈 중에도 천체의 움직임을 따라 발사관과 나란히 이동한다. 안전 이탈 뒤 부모를 뗀다.
            prepared.transform.SetParent(Body != null ? Body.transform : null, true);
            var missile = prepared.GetComponent<Missile>();
            missile.InitPointFlight(Settings.missileSpeed, Settings.missileLifetime, LastWarhead.Guidance, LastWarhead.Arrived);
            var exhaust = prepared.GetComponent<NukeExhaust>();
            if (exhaust != null) exhaust.Ignite(Settings);
        }

        public void OnSafeExit() => State = NukeState.Reloading;

        void CancelWarning()
        {
            State = NukeState.Idle; warning = 0; aim = default; refresh = 0;
        }

        void CloseHatches(float dt) => SetHatchOpen(Mathf.MoveTowards(HatchOpen01, 0, Settings.hatchCloseSeconds > 0 ? dt / Settings.hatchCloseSeconds : 1));

        void NotifyInsufficient(GameManager gm)
        {
            if (notice > 0) return;
            gm.Toast("핵탄두 자원 부족 (필요 " + Settings.warheadCost + ")");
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
