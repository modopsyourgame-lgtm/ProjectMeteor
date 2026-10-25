using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>목적지 선택 패널의 한 줄 (2차 8단계): 천체, 그 천체에 살아 있는 발사대가 있는가, 비행 시간, 발사 비용, 지금 자원으로 낼 수 있는가</summary>
    public readonly struct RocketDestination
    {
        public readonly CelestialBody Body;
        public readonly bool HasPad;
        public readonly float FlightSeconds;
        public readonly int Cost;
        public readonly bool Affordable;
        /// <summary>발사하고 내리면 돌아올 자원이 모자랄 위험이 있는가 (<see cref="RocketRules.IsStrandRisk"/>). 경고일 뿐 발사를 막지 않는다. 자원이 모자라 선택할 수 없는 줄은 false</summary>
        public readonly bool StrandRisk;
        /// <summary>그 천체에서 돌아오는 데 드는 자원 (<see cref="RocketRules.ReturnCost"/>: 발사대가 있으면 발사 비용, 없으면 발사대 건설 + 발사)</summary>
        public readonly int ReturnCost;

        public RocketDestination(CelestialBody body, bool hasPad, float flightSeconds, int cost, bool affordable, bool strandRisk = false, int returnCost = 0)
        {
            Body = body;
            HasPad = hasPad;
            FlightSeconds = flightSeconds;
            Cost = cost;
            Affordable = affordable;
            StrandRisk = strandRisk;
            ReturnCost = returnCost;
        }
    }

    /// <summary>
    /// 로켓 (2차 8단계): 목적지 선택 패널(모달) -> 발사(자원 즉시 차감) -> 자동 비행 -> 착륙. 순수 경로 계산은 <see cref="RocketMath"/>, 규칙은 <see cref="RocketRules"/>.
    ///
    /// 흐름: 발사대를 바라보고 E -> <see cref="OpenPanel"/> (<c>gm.ModalOpen</c> = true: 플레이어 입력이 막힌다) -> 숫자 키 1~9 로 목적지 선택 (Esc / 우클릭 취소) -> <see cref="Launch"/>:
    /// 발사 비용 차감(모자라면 아무것도 안 바뀌고 알림), 로켓 프리팹 생성, 플레이어 탑승(<see cref="PlayerController.BeginRide"/>) -> 매 프레임 <see cref="Step"/> -> 비행 시간이 다 되면 착륙:
    /// 로켓이 사라지고 플레이어가 목적지 천체의 착륙 지점 옆에 내린다(<see cref="PlayerController.EndRide"/>).
    ///
    /// <b>목적지는 현재 천체를 뺀 모든 천체</b>다 (명세는 '발사대가 있는 천체'만 말하지만, 소행성에는 처음에 발사대가 없고 소행성에 가려면 발사대가 필요한데 발사대를 지으려면 소행성에 있어야 해서 순환이 생긴다 -
    /// 그래서 기본은 발사대가 없는 천체도 목적지로 하고, <c>rocket.requireDestinationPad</c> 를 켜면 명세 그대로가 된다). 도착 지점은 그 천체에 살아 있는 발사대가 있으면 <b>가장 먼저 지은</b> 발사대의 위치,
    /// 없으면 그 천체의 기본 착륙 지점(<c>rocket.planetLandingLocalDirection</c> / <c>asteroidLandingLocalDirection</c>)이다. 착륙 지점은 <b>발사하는 순간</b> 천체 로컬 방향으로 기록한다
    /// (비행 중에 발사대가 파괴돼도 그 지점에 내린다).
    ///
    /// 경로 끝점(출발 지점 · 도착 지점)은 매 프레임 '지금 시각'의 두 천체 위 지점으로 다시 계산한다 (도착 천체가 궤도를 따라 움직여도 마지막 프레임에 정확히 도착 지점 위에 있다).
    /// 소행성 사이의 장애물 회피는 하지 않는다. 플레이어는 비행 중 운석 피해 대상이 아니다 (원래 운석은 건물과 행성만 피해를 준다).
    /// 실행 순서 -40: 행성(-100) · 소행성(-50)이 이번 프레임 위치로 움직인 뒤, 플레이어(0) 앞.
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public sealed class RocketSystem : MonoBehaviour
    {
        /// <summary>도착 판정 허용 오차 (초): 경과 시간이 비행 시간보다 이만큼 모자라도 이번 프레임에 도착한 것으로 본다 (float dt 를 1200번 더하는 오차를 흡수한다)</summary>
        public const double ArrivalToleranceSeconds = 1e-4;

        GameManager gm;
        readonly List<RocketDestination> destinations = new List<RocketDestination>();
        readonly List<CelestialBody> bodyScratch = new List<CelestialBody>();
        readonly List<bool> padScratch = new List<bool>();
        readonly List<int> indexScratch = new List<int>();   // 목적지 인덱스 (패널이 열린 동안 프레임마다 다시 만들므로 재사용한다: 2차 10단계)

        LaunchPad panelPad;
        PlayerController panelRider;
        bool panelActive;   // 패널이 열려 있다 (탑승한 발사대가 Destroy 로 사라져 panelPad 가 null 처럼 보여도 true 로 남아 입력 잠금(ModalOpen)을 풀 기회를 준다)

        PlayerController rider;
        Rocket rocket;
        CelestialBody fromBody, toBody;
        Vector3 fromLocal, toLocal;
        double elapsed, duration;

        // ── 상태 (UI · 테스트가 읽는다) ────────────────────────────

        /// <summary>목적지 선택 패널이 열려 있는가</summary>
        public bool PanelOpen => panelPad != null;

        /// <summary>패널을 연 발사대 (탑승한 발사대)</summary>
        public LaunchPad PanelPad => panelPad;

        /// <summary>패널의 '현재 천체' = 탑승한 발사대가 있는 천체</summary>
        public CelestialBody PanelFromBody => panelPad != null ? panelPad.Body : null;

        /// <summary>패널의 목적지 목록 (<see cref="RefreshDestinations"/> 가 마지막에 만든 것)</summary>
        public IReadOnlyList<RocketDestination> Destinations => destinations;

        /// <summary>지금 로켓이 날고 있는가</summary>
        public bool IsFlying { get; private set; }

        /// <summary>비행 중인 로켓 객체. 날고 있지 않으면 null</summary>
        public Rocket Rocket => rocket;

        /// <summary>출발 천체 (비행 중에만 의미가 있다)</summary>
        public CelestialBody FromBody => fromBody;

        /// <summary>도착 천체 (비행 중에만 의미가 있다)</summary>
        public CelestialBody ToBody => toBody;

        /// <summary>발사하는 순간 기록한 출발 지점 (출발 천체 로컬 방향)</summary>
        public Vector3 FromLocalDirection => fromLocal;

        /// <summary>발사하는 순간 기록한 착륙 지점 (도착 천체 로컬 방향). 발사대가 도중에 파괴돼도 그대로다.</summary>
        public Vector3 LandingLocalDirection => toLocal;

        /// <summary>이번 비행의 경과 시간(초)과 비행 시간(발사 때의 설정값)</summary>
        public double Elapsed => elapsed;
        public double Duration => duration;

        /// <summary>비행 진행도 0 ~ 1</summary>
        public double Progress => RocketMath.Progress(elapsed, duration);

        /// <summary>남은 비행 시간(초). 날고 있지 않으면 0</summary>
        public float RemainingSeconds => IsFlying ? (float)Math.Max(0.0, duration - elapsed) : 0f;

        public RocketPhase Phase { get; private set; }

        /// <summary>마지막 <see cref="Step"/>(또는 발사)에서 정한 로켓 위치 (월드, double)와, 그때 계산한 도착 지점 (월드, double)</summary>
        public DVec3 LastPosition { get; private set; }
        public DVec3 LastTarget { get; private set; }

        /// <summary>마지막 비행이 내린 천체와, 그때 기록돼 있던 착륙 지점 / 플레이어를 내려놓은 지점 (모두 그 천체 로컬 방향)</summary>
        public CelestialBody LastDestination { get; private set; }
        public Vector3 LastLandingLocalDirection { get; private set; }
        public Vector3 LastStandLocalDirection { get; private set; }

        /// <summary>발사 횟수 · 착륙 횟수 · 지금까지 낸 발사 비용 합계</summary>
        public int LaunchCount { get; private set; }
        public int LandingCount { get; private set; }
        public int TotalSpent { get; private set; }

        /// <summary>마지막으로 발사에 실패한 이유 (알림 문구와 같다). 성공하면 빈 문자열</summary>
        public string LastMessage { get; private set; } = string.Empty;

        public event Action<CelestialBody> Launched;
        public event Action<CelestialBody> Landed;

        public void Init(GameManager manager)
        {
            gm = manager;
        }

        void OnDestroy()
        {
            if (gm != null) gm.ModalOpen = false;
        }

        void Update()
        {
            if (gm == null) return;
            if (panelActive) UpdatePanelInput();
            if (IsFlying) Step(Time.deltaTime);
        }

        // ── 목적지 목록 ─────────────────────────────────────────

        /// <summary>목적지 후보 순서: 행성, 소행성 (L1 ~ L3, H1 ~ H2). 지금 게임에 있는 모든 천체</summary>
        void CollectBodies()
        {
            bodyScratch.Clear();
            if (gm.Planet != null) bodyScratch.Add(gm.Planet);
            for (int i = 0; i < gm.Asteroids.Count; i++)
            {
                if (gm.Asteroids[i] != null) bodyScratch.Add(gm.Asteroids[i]);
            }
        }

        /// <summary>
        /// from 천체에서 갈 수 있는 목적지 줄을 만든다: 현재 천체를 뺀 모든 천체 (<c>rocket.requireDestinationPad</c> 가 true 면 살아 있는 발사대가 있는 천체만), 최대 9줄.
        /// 줄마다 발사대 유무 · 비행 시간 · 비용 · 지금 자원으로 낼 수 있는가를 담는다.
        /// </summary>
        public void BuildDestinations(CelestialBody from, List<RocketDestination> into)
        {
            into.Clear();
            RocketConfig cfg = gm.Config.rocket;
            CollectBodies();
            padScratch.Clear();
            for (int i = 0; i < bodyScratch.Count; i++) padScratch.Add(LaunchPad.CountOn(bodyScratch[i]) > 0);
            int currentIndex = from != null ? bodyScratch.IndexOf(from) : -1;
            List<int> indices = indexScratch;
            RocketRules.FillDestinationIndices(indices, bodyScratch.Count, currentIndex, padScratch, cfg.requireDestinationPad);
            bool affordable = gm.Wallet.CanAfford(cfg.launchCost);
            int walletAfterLaunch = gm.Wallet.Amount - cfg.launchCost;
            int padCost = gm.Config.build.launchPadCost;
            for (int k = 0; k < indices.Count; k++)
            {
                int i = indices[k];
                // 귀환 주의 (경고만): 자원이 모자라 선택할 수 없는 줄은 어차피 막혀 있으니 표시하지 않는다
                bool risk = affordable && RocketRules.IsStrandRisk(bodyScratch[i] is Planet, padScratch[i], walletAfterLaunch, padCost, cfg.launchCost);
                into.Add(new RocketDestination(bodyScratch[i], padScratch[i], cfg.flightSeconds, cfg.launchCost, affordable,
                    risk, RocketRules.ReturnCost(padScratch[i], padCost, cfg.launchCost)));
            }
        }

        /// <summary>패널의 목적지 목록을 지금 상태로 다시 만든다 (자원이 바뀌면 줄의 선택 가능 여부도 바뀐다)</summary>
        public IReadOnlyList<RocketDestination> RefreshDestinations()
        {
            BuildDestinations(panelPad != null ? panelPad.Body : null, destinations);
            return destinations;
        }

        // ── 착륙 지점 ───────────────────────────────────────────

        /// <summary>그 천체의 기본 착륙 지점 (천체 로컬 단위 방향, 설정): 행성은 <c>planetLandingLocalDirection</c>, 그 밖의 천체(소행성)는 <c>asteroidLandingLocalDirection</c> (+Y)</summary>
        public Vector3 DefaultLandingDirection(CelestialBody body)
        {
            RocketConfig cfg = gm.Config.rocket;
            Vector3 d = body is Planet ? cfg.planetLandingLocalDirection : cfg.asteroidLandingLocalDirection;
            return d.sqrMagnitude > 1e-8f ? d.normalized : Vector3.up;
        }

        /// <summary>그 천체에 내릴 때의 착륙 지점 (천체 로컬 단위 방향): 살아 있는 발사대가 있으면 가장 먼저 지은 발사대의 위치, 없으면 기본 착륙 지점</summary>
        public Vector3 ChooseLandingDirection(CelestialBody body)
        {
            LaunchPad pad = LaunchPad.FirstOn(body);
            return pad != null ? pad.LocalDirection : DefaultLandingDirection(body);
        }

        // ── 패널 ────────────────────────────────────────────────

        /// <summary>발사대에 탑승한다 = 목적지 선택 패널을 연다. 입력이 막힌다(<c>gm.ModalOpen</c>). 열었으면 true</summary>
        public bool OpenPanel(LaunchPad pad, PlayerController player)
        {
            if (gm == null || IsFlying || panelPad != null) return false;
            if (pad == null || pad.IsDestroyed || pad.Body == null || player == null || player.IsRiding) return false;
            if (gm.State != GameState.Playing) return false;
            panelPad = pad;
            panelRider = player;
            panelActive = true;
            gm.ModalOpen = true;
            var build = player.GetComponent<BuildController>();
            if (build != null) build.CloseMenu(); // 열려 있던 건설 메뉴는 닫는다
            RefreshDestinations();
            return true;
        }

        /// <summary>패널을 닫는다 (취소). 입력이 다시 살아난다</summary>
        public void ClosePanel()
        {
            panelActive = false;
            panelPad = null;
            panelRider = null;
            destinations.Clear();
            if (gm != null) gm.ModalOpen = false;
        }

        /// <summary>패널 입력: Esc / 우클릭 = 취소, 숫자 키 1~9 = 그 줄의 목적지로 발사. 게임 오버가 되거나 탑승한 발사대가 사라지면 패널을 닫는다.</summary>
        void UpdatePanelInput()
        {
            if (gm.State != GameState.Playing || panelPad == null || panelPad.IsDestroyed)
            {
                ClosePanel();
                return;
            }
            if (GameInput.CancelPressed || GameInput.UnlockCursorPressed)
            {
                ClosePanel();
                return;
            }
            if (!gm.InputLive) return;
            int number = GameInput.NumberPressed;
            if (number >= 1 && number <= 9) SelectDestination(number - 1); // 10(0 키) · 11(- 키)은 건설 메뉴 전용이다 - 목적지는 숫자 키 1~9
        }

        /// <summary>패널의 index 번째 줄(0 부터)의 목적지로 발사한다. 줄이 없거나 자원이 모자라면 발사하지 않는다(패널은 그대로 열려 있다)</summary>
        public bool SelectDestination(int index)
        {
            if (panelPad == null) return false;
            RefreshDestinations();
            if (index < 0 || index >= destinations.Count) return false;
            return Launch(panelPad, panelRider, destinations[index].Body);
        }

        // ── 발사 ────────────────────────────────────────────────

        bool Fail(string message)
        {
            LastMessage = message;
            if (gm != null) gm.Toast(message);
            return false;
        }

        /// <summary>
        /// pad 에서 player 가 타고 destination 으로 발사한다. 발사 비용을 <b>즉시</b> 차감하고(자원이 모자라면 아무것도 바꾸지 않고 알림만), 착륙 지점을 이 순간 천체 로컬 방향으로 기록한다.
        /// 이미 날고 있거나 목적지가 현재 천체이면(<c>requireDestinationPad</c> 가 켜져 있으면 발사대가 없는 천체도) 발사하지 않는다.
        /// </summary>
        public bool Launch(LaunchPad pad, PlayerController player, CelestialBody destination)
        {
            LastMessage = string.Empty;
            if (gm == null) return false;
            RocketConfig cfg = gm.Config.rocket;
            if (IsFlying) return Fail("이미 비행 중입니다");
            if (gm.State != GameState.Playing) return Fail("지금은 발사할 수 없습니다");
            if (pad == null || pad.IsDestroyed || pad.Body == null) return Fail("발사대가 없습니다");
            if (player == null) return Fail("탑승자가 없습니다");
            if (destination == null) return Fail("목적지가 없습니다");
            if (destination == pad.Body) return Fail("현재 천체로는 갈 수 없습니다");
            if (cfg.requireDestinationPad && LaunchPad.CountOn(destination) == 0) return Fail(destination.DisplayName + "에는 발사대가 없습니다");
            GameObject prefab = gm.Catalog != null ? gm.Catalog.rocketPrefab : null;
            if (prefab == null) return Fail("로켓 프리팹이 없습니다");
            if (!gm.Wallet.TrySpend(cfg.launchCost)) return Fail("자원이 부족합니다 (필요 " + cfg.launchCost + ")");

            fromBody = pad.Body;
            fromLocal = pad.LocalDirection;
            toBody = destination;
            toLocal = ChooseLandingDirection(destination); // 착륙 지점은 발사하는 순간 기록한다: 비행 중 발사대가 파괴돼도 그 지점에 내린다
            duration = Math.Max(cfg.flightSeconds, 0.1f);
            elapsed = 0.0;
            rider = player;

            GameObject go = Instantiate(prefab, transform);
            go.name = "Rocket";
            rocket = go.GetComponent<Rocket>();
            if (rocket == null) rocket = go.AddComponent<Rocket>();

            ClosePanel();
            var build = player.GetComponent<BuildController>();
            if (build != null) build.CloseMenu();
            player.BeginRide();
            IsFlying = true;
            LaunchCount++;
            TotalSpent += cfg.launchCost;
            Evaluate(false);
            gm.Toast("로켓 발사: " + destination.DisplayName + "  (-" + cfg.launchCost + ")");
            Launched?.Invoke(destination);
            return true;
        }

        // ── 비행 ────────────────────────────────────────────────

        /// <summary>한 프레임 진행: 경과 시간을 올리고 로켓과 탑승자를 '지금 시각'의 경로 위치로 옮긴다. 비행 시간이 다 되면 착륙한다. 프레임이 없는 테스트는 직접 부른다.</summary>
        public void Step(float dt)
        {
            if (!IsFlying) return;
            if (dt > 0f) elapsed += dt;
            bool arriving = elapsed >= duration - ArrivalToleranceSeconds;
            Evaluate(arriving);
            if (arriving) Land();
        }

        static DVec3 CenterOf(CelestialBody body) => body is Asteroid asteroid ? asteroid.CenterD : DVec3.From(body.Center);

        /// <summary>천체 로컬 방향의 지금 월드 방향 (천체의 현재 회전)</summary>
        static DVec3 WorldDirection(CelestialBody body, Vector3 localDirection)
        {
            Vector3 w = body.transform.rotation * localDirection.normalized;
            return new DVec3(w.x, w.y, w.z).Normalized;
        }

        /// <summary>지금 시각의 경로 입력: 출발 지점과 도착 지점은 두 천체의 현재 위치 · 회전에서 매번 다시 계산한다 (천체 로컬 방향은 발사할 때 기록한 그대로)</summary>
        RocketRoute BuildRoute()
        {
            RocketConfig cfg = gm.Config.rocket;
            DVec3 startUp = WorldDirection(fromBody, fromLocal);
            DVec3 startPoint = CenterOf(fromBody) + startUp * fromBody.Radius;
            DVec3 endUp = WorldDirection(toBody, toLocal);
            DVec3 endPoint = CenterOf(toBody) + endUp * toBody.Radius;
            Planet planet = gm.Planet;
            return new RocketRoute(DVec3.From(planet.Center), DVec3.From(planet.Axis), startPoint, startUp, endPoint, endUp,
                cfg.takeoffFraction, cfg.landingFraction, cfg.takeoffAltitude, cfg.landingAltitude, cfg.antipodalDetourStartDeg);
        }

        /// <summary>로켓과 탑승자를 지금 시각의 경로 위치로 옮긴다. arriving 이면 진행도를 정확히 1 로 둔다 (마지막 프레임은 도착 지점 위)</summary>
        void Evaluate(bool arriving)
        {
            RocketConfig cfg = gm.Config.rocket;
            RocketRoute route = BuildRoute();
            double u = arriving ? 1.0 : RocketMath.Progress(elapsed, duration);
            DVec3 position = RocketMath.PositionAt(route, u);
            DVec3 up = RocketMath.UpAt(route, u);
            Vector3 worldPosition = position.ToVector3();
            Vector3 worldUp = up.ToVector3();
            LastPosition = position;
            LastTarget = route.EndPoint;
            Phase = RocketMath.PhaseAt(u, cfg.takeoffFraction, cfg.landingFraction);
            if (rocket != null) rocket.transform.SetPositionAndRotation(worldPosition, SphereMath.SurfaceRotation(worldUp, Vector3.forward));
            if (rider != null) rider.RideTo(worldPosition, worldUp);
        }

        /// <summary>착륙: 로켓이 사라지고 탑승자가 도착 천체의 착륙 지점 옆(발사대 반경 밖)에 내린다. 입력이 다시 살아난다</summary>
        void Land()
        {
            RocketConfig cfg = gm.Config.rocket;
            CelestialBody destination = toBody;
            Vector3 stand = RocketMath.OffsetDirection(toLocal, cfg.landingOffsetMeters, destination.Radius);
            PlayerController passenger = rider;
            Rocket landing = rocket;

            IsFlying = false;
            rider = null;
            rocket = null;
            LastDestination = destination;
            LastLandingLocalDirection = toLocal;
            LastStandLocalDirection = stand;
            LandingCount++;

            if (landing != null) landing.Release();
            if (passenger != null) passenger.EndRide(destination, stand);
            gm.Toast("도착: " + destination.DisplayName);
            Landed?.Invoke(destination);
        }

        /// <summary>
        /// 정리 (게임 오버 · 재시작): 패널을 닫고, 날고 있었다면 비행을 끝낸다 - 로켓을 없애고 탑승자를 도착 지점에 내려놓는다(발사 비용은 돌려주지 않는다).
        /// 장면을 다시 불러오면 로켓 객체도 함께 사라지지만 그 전에 상태를 깨끗이 한다.
        /// </summary>
        public void Cancel()
        {
            ClosePanel();
            if (IsFlying) Land();
        }
    }
}
