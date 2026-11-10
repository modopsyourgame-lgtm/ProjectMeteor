using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace ProjectMeteor
{
    public enum GameState { Playing, GameOver }
    public enum GameOverReason { None, PlanetDestroyed, HeadquartersDestroyed }

    /// <summary>
    /// 커서 잠금을 읽고 쓰는 통로 (2차 8단계 수정 라운드 11). 실제 게임은 <see cref="UnityEngine.Cursor"/> 를 그대로 쓴다(<see cref="GameManager.CursorControl"/> 기본값).
    /// 배치 모드 PlayMode 에서는 <c>Cursor.lockState = Locked</c> 로 바꿔도 <c>None</c> 으로 남아(테스트로 확인) 커서 잠금 경로를 검증할 수 없어서,
    /// 테스트가 가짜 구현을 꽂아 <c>GameManager.Update</c> 의 Esc 분기를 실제 Update 루프로 돌린다.
    /// </summary>
    public interface ICursorControl
    {
        CursorLockMode LockState { get; set; }
        bool Visible { get; set; }
    }

    sealed class UnityCursorControl : ICursorControl
    {
        public CursorLockMode LockState { get => Cursor.lockState; set => Cursor.lockState = value; }
        public bool Visible { get => Cursor.visible; set => Cursor.visible = value; }
    }

    /// <summary>한 판 동안의 집계. HUD/테스트가 읽는다.</summary>
    public sealed class GameStats
    {
        public int WavesStarted;
        public int MeteorsSpawned;
        public int MeteorsShotDown;
        public int MeteorImpacts;
        /// <summary>보호막 돔에 닿아 흡수돼 사라진 운석 수 (2차 4단계). 격추도 지표 충돌도 아니다</summary>
        public int MeteorsAbsorbed;
        /// <summary>소행성에 부딪혀 사라진 운석 수 (2차 7단계). 행성 충돌(MeteorImpacts)과 따로 센다 - 행성 생명력은 줄지 않는다</summary>
        public int AsteroidImpacts;
        public int BuildingsDestroyed;
        /// <summary>플레이어가 철거한 건물 수 (5차 1단계). 운석에 파괴된 것(<see cref="BuildingsDestroyed"/>)과 따로 센다</summary>
        public int BuildingsDemolished;
        public int ResourcesCollected;
        public int PlayerDeaths, PlayerRespawns;
        /// <summary>실제 HP 손실의 누적 (6차 6단계부터 double). 0.1 같은 작은 피해 수천 번을 float로 더하면 1000이 999.86처럼 줄어 기록된다</summary>
        public double BuildingDamageTaken, HeadquartersDamageTaken, PlayerDamageTaken;
        public int NativeEnemiesSpawned, InvaderEnemiesSpawned, EnemiesKilled, NestsDestroyed;
        public int InvasionAttempts, InvasionsStarted, InvasionShipsShotDown, InvasionTroopsDeployed;
    }

    /// <summary>
    /// 게임 전체의 입구. 설정/카탈로그를 들고 있고 행성·지갑·전력망·웨이브를 만들어 연결한다.
    /// 다른 컴포넌트는 GameManager.Instance 로 설정과 공용 서비스를 가져다 쓴다.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public sealed class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        [SerializeField] GameConfig config;
        [SerializeField] PrefabCatalog catalog;
        [SerializeField] Planet planet;
        [SerializeField] Camera mainCamera;
        [SerializeField] bool spawnPlayer = true;
        [SerializeField] bool runWaves = true;
        [SerializeField, Tooltip("게임 시작 때 설정(asteroid 그룹)대로 소행성을 만든다 (2차 7단계)")] bool spawnAsteroids = true;
        [SerializeField] bool spawnResources = true;
        [SerializeField] bool spawnHeadquarters = true;
        [SerializeField] bool spawnEnemies = true;
        [SerializeField] bool spawnInvasions = true;
        [SerializeField] bool lockCursor = true;

        readonly List<Asteroid> asteroids = new List<Asteroid>();
        static readonly ICursorControl DefaultCursorControl = new UnityCursorControl();
        ICursorControl cursorControl = DefaultCursorControl;
        int cursorLockFrame = -1;
        int uiInputFrame = -1;
        float toastUntil;
        float gameOverAt;
        PlayerHealth playerHealth;

        public GameConfig Config => config;
        public PrefabCatalog Catalog => catalog;
        public Planet Planet => planet;
        /// <summary>게임 시작 때 만든 소행성 (2차 7단계: 설정의 <c>asteroid.asteroids</c> 순서. 낮은 궤도 3개 + 높은 궤도 2개). 만들지 않았으면 빈 목록</summary>
        public IReadOnlyList<Asteroid> Asteroids => asteroids;
        public Camera MainCamera => mainCamera != null ? mainCamera : Camera.main;
        public Wallet Wallet { get; private set; }
        public InventoryState Inventory => Wallet != null ? Wallet.Inventory : null;
        public InventoryController InventoryUi { get; private set; }
        public MapMarkers MapMarkers { get; private set; }
        public MapController MapUi { get; private set; }
        public bool ToolActionBlocked => InventoryUi != null && InventoryUi.BlocksToolAction
            || MapUi != null && MapUi.BlocksToolAction
            || SandboxUi != null && SandboxUi.BlocksToolAction;
        public PowerNetwork Power { get; private set; }
        public BuildingService Buildings { get; private set; }
        /// <summary>전선 규칙 서비스 (3차 3단계): 길이 · 연결 수 · 비용 판정, 지불 · 환불, 빈 땅 클릭 자동 기둥, 우클릭 철거 선택</summary>
        public WireService Wiring { get; private set; }
        public WaveManager Waves { get; private set; }
        /// <summary>시간 배속 구동기 (5차 1단계, 실행 순서 -150): 개발 도구. 배율이 1 보다 클 때만 각 시스템의 갱신을 잘게 나눈 스텝으로 대신 돌린다</summary>
        public SimulationLoop Sim { get; private set; }
        public ResourceField Resources { get; private set; }
        public RadiationSystem Radiation { get; private set; }
        public SurfaceNavigation Navigation { get; private set; }
        public EnemyDirector Enemies { get; private set; }
        public InvasionDirector Invasions { get; private set; }
        /// <summary>탐지 시스템 (2차 5단계): 레이더와 운석별 탐지 여부. <c>Meteor.IsTargetable</c> 이 이 결과를 쓴다.</summary>
        public DetectionSystem Detection { get; private set; }
        /// <summary>탐지된 운석의 예상 낙하 지점을 지표에 그리는 월드 표시 (2차 5단계)</summary>
        public ImpactMarkerView ImpactMarkers { get; private set; }
        /// <summary>운석 낙하 허용 구역 (중심 = 플레이어 최초 스폰 지점, 반경은 PlayTime 에 따라 커진다)</summary>
        public DropZone DropZone { get; private set; }
        public WireView Wires { get; private set; }
        public DefenseRangeView DefenseRanges { get; private set; }
        /// <summary>우주선 시스템 (3차 2단계, 실행 순서 -40): 건조소 E 로 건조 · 호출, 탑승 · 하차, 조종 입력, 카메라, 정리. 로켓 시스템(2차 8단계)을 대신한다</summary>
        public SpaceshipSystem Ships { get; private set; }
        /// <summary>9차 3단계: 위성 발사 · 관리 (건조소를 바라보고 G). 위성은 핵 목표 지정을 돕는 파괴되지 않는 관측 위성이다</summary>
        public SatelliteSystem Satellites { get; private set; }
        /// <summary>송전탑 근접 연결선 표시 (2차 6단계): 연결된 건물/송전탑 사이의 가는 발광 선. 간선 구성이 바뀔 때만 다시 놓는다</summary>
        public PylonLinkView PylonLinks { get; private set; }
        /// <summary>송신기-수신기 연결 평가와 짝짓기 (2차 9단계, 실행 순서 3): 짝지어진 쌍의 연결 상태를 매 프레임 두 안테나의 지금 월드 위치로 평가하고, 연결된 쌍이 바뀔 때만 전력망을 다시 푼다</summary>
        public TransmissionSystem Transmission { get; private set; }
        /// <summary>송신기-수신기 연결선 표시 (2차 9단계): 연결된 쌍 사이의 발광 선. 쌍이 바뀔 때 다시 배정하고 매 프레임 끝점을 다시 쓴다</summary>
        public TransmissionLinkView TransmissionLinks { get; private set; }
        public PlayerController Player { get; private set; }
        public DevToolState Dev { get; private set; }
        public PlayerHealth PlayerHealth => playerHealth != null ? playerHealth : Player != null ? (playerHealth = Player.GetComponent<PlayerHealth>()) : null;
        public Headquarters Headquarters { get; private set; }
        public GameOverReason EndReason { get; private set; }
        public bool CanRestart => State == GameState.GameOver && Time.unscaledTime - gameOverAt >= Mathf.Max(0, config.health.restartGraceSeconds);
        public GameStats Stats { get; private set; }
        public System.Random Rng { get; private set; }
        public GameState State { get; private set; } = GameState.Playing;

        /// <summary>
        /// 게임 진행 시간 (초). Playing 상태에서만 흐른다 (게임오버 뒤에는 멈춘다). 낙하 허용 구역의 반경이 이 값으로 정해진다.
        /// 실제 게임은 Update 에서 Time.deltaTime 만큼 올리고, 테스트는 AdvancePlayTime / SetPlayTime 으로 직접 조작한다.
        /// </summary>
        public double PlayTime { get; private set; }

        /// <summary>Playing 상태일 때만 게임 진행 시간을 dt(초) 만큼 올린다.</summary>
        public void AdvancePlayTime(float dt)
        {
            if (State == GameState.Playing && dt > 0f) PlayTime += dt;
        }

        /// <summary>게임 진행 시간을 직접 지정한다 (테스트/디버그용).</summary>
        public void SetPlayTime(double seconds)
        {
            PlayTime = Math.Max(0.0, seconds);
        }

        /// <summary>false 로 두면 커서 잠금 없이 항상 조작이 살아 있다. (테스트/스크린샷용)</summary>
        public bool CursorLockEnabled
        {
            get => lockCursor;
            set => lockCursor = value;
        }
        /// <summary>커서 잠금을 읽고 쓰는 통로. 기본은 <see cref="UnityEngine.Cursor"/>, 테스트가 가짜를 꽂을 수 있다 (null 이면 기본으로 되돌린다)</summary>
        public ICursorControl CursorControl
        {
            get => cursorControl;
            set => cursorControl = value ?? DefaultCursorControl;
        }
        public string ToastText { get; private set; } = string.Empty;
        public bool ToastVisible => Time.unscaledTime < toastUntil;

        public event Action<GameState> StateChanged;

        /// <summary>입력 장치가 살아 있는가: 플레이 중이고 커서가 잠겨 있으며, 잠금을 건 클릭 프레임이 아닐 때. 모달 패널은 자기 입력을 이 조건으로 읽는다.</summary>
        public bool InputLive =>
            State == GameState.Playing
            && (!lockCursor || cursorControl.LockState == CursorLockMode.Locked)
            && Time.frameCount != cursorLockFrame && Time.frameCount != uiInputFrame;

        /// <summary>
        /// 모달 패널이 열려 있는가 (2차 8단계에 로켓 목적지 선택 화면을 위해 생겼다). 열려 있는 동안 플레이어 이동 · 시점 · 사격 · 건설 · 상호작용 입력이 막힌다 (<see cref="PlayerControlActive"/>).
        /// 설정은 정지 모달, 인벤토리와 지도는 세계 시간이 계속되는 모달이다.
        /// </summary>
        public bool ModalOpen { get; set; }
        public SettingsMenu Settings { get; private set; }
        /// <summary>9차 2단계 샌드박스(F7)의 소환 로직. 모든 진입점이 <c>Dev.Available</c> 을 먼저 본다(출시 빌드 · 설정 끔 · 자동 측정 잠금이면 거부).</summary>
        public SandboxSpawner Sandbox { get; private set; }
        /// <summary>샌드박스 패널. 개발 도구가 컴파일된 빌드에서만 만든다(출시 빌드는 null).</summary>
        public SandboxPanel SandboxUi { get; private set; }
        string settingsPrefix = EffectPreferences.DefaultPrefix;

        /// <summary>플레이어 조작이 살아 있는가: 입력 장치가 살아 있고(<see cref="InputLive"/>) 모달 패널이 열려 있지 않을 때.</summary>
        public bool PlayerControlActive => InputLive && !ModalOpen && (PlayerHealth == null || !PlayerHealth.IsDead);

        /// <summary>테스트용 생성: 설정/카탈로그를 주입하고, 플레이어·웨이브·커서 잠금은 끈 채로 시작한다. withPlayer 면 실제 게임처럼 Awake 에서 플레이어를 스폰한다.</summary>
        public static GameManager CreateForTests(GameConfig testConfig, PrefabCatalog testCatalog, bool withWaves = false, bool withPlayer = false, bool withAsteroids = false, bool withResources = false, bool withHeadquarters = false, bool withEnemies = false, bool withInvasions = false)
        {
            var go = new GameObject("GameManager (Test)");
            go.SetActive(false);
            var gm = go.AddComponent<GameManager>();
            gm.config = testConfig;
            gm.catalog = testCatalog;
            gm.spawnPlayer = withPlayer;
            gm.runWaves = withWaves;
            gm.spawnAsteroids = withAsteroids; // 소행성은 운석 낙하 경로 · Nearest 천체 목록에 끼어들므로 기존 테스트는 기본으로 끈다 (소행성 테스트만 켠다)
            gm.spawnResources = withResources;
            gm.spawnHeadquarters = withHeadquarters;
            gm.spawnEnemies = withEnemies;
            gm.spawnInvasions = withInvasions;
            gm.lockCursor = false;
            gm.settingsPrefix = "ProjectMeteor.Tests." + Guid.NewGuid(); // 실제 사용자의 PlayerPrefs와 시험을 분리한다.
            go.SetActive(true);
            return gm;
        }

#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
        /// <summary>
        /// 시험 전용 (에디터 · 시험 빌드에만 컴파일된다): Game 씬을 불러오기 전에 지정하면 Awake 가 씬이 든 설정 에셋 대신 이 객체를 쓴다.
        /// 실제 GameConfig 에셋을 메모리에서 바꾸지 않고 씨앗을 바꿔 난이도 시험을 돌리기 위한 통로다 (7차 3단계). 시험이 끝나면 null 로 되돌린다.
        /// </summary>
        public static GameConfig ConfigOverrideForTests { get; set; }
#endif

        void Awake()
        {
            Instance = this;
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
            if (ConfigOverrideForTests != null) config = ConfigOverrideForTests;
#endif
            if (config == null)
            {
                Debug.LogWarning("GameManager.config 가 비어 있어 기본값 GameConfig를 임시로 만들어 씁니다. (Assets/Settings/GameConfig.asset 을 연결하세요)");
                config = GameConfig.CreateDefault();
            }
            // 플레이어 로그 전용 시작 줄 (Tools/unity-smoke.ps1 이 읽는다). 에디터 시험 중에는 예상 못 한 로그를 막아 둔 시험(LogAssert.NoUnexpectedReceived)이 있어 남기지 않는다.
            if (!Application.isEditor) Debug.Log(BuildInfo.BootLine(config));

            int seed = config.wave.randomSeed;
            Rng = new System.Random(seed != 0 ? seed : Environment.TickCount);
            Stats = new GameStats();
            State = GameState.Playing;
            PlayTime = 0.0;

            Dev = new DevToolState(this);
            ResourceCost startingItems = ResourceCost.FromTotal(config.economy.startingResources, config.economy.startingWood);
            Wallet = new Wallet(new InventoryState(config.inventory), () => Dev.InfiniteResourcesEnabled);
            // 송전탑 연결 반경은 설정 값을 재계산 때마다 읽는다 (2차 6단계). 지불한 전선이 철거 · 건물 파괴로 사라지면 그 자원을 지갑에 돌려주고 알린다 (3차 3단계)
            Power = new PowerNetwork(() => config.pylon.radius, null, () => config, (refund, body, point) =>
            {
                DeliveryResult delivered = GiveOrDrop(new ResourceCost(refund, 0), body, point);
                LastWireRefundDropped = delivered.Dropped;   // 철거 알림이 이 알림을 덮어쓰므로 BuildingService.TryDemolish 가 읽어 간다
                Toast("전선 환불 나무 +" + refund + (delivered.Dropped.IsZero ? string.Empty : " (가방이 가득 차 " + delivered.Dropped + " 는 바닥에 떨어졌습니다)"));
            });
            if (Building.All.Count > 0) Power.MarkLinksDirty();  // 게임보다 먼저 활성화된 건물(씬에 둔 건물)이 있으면 첫 질의 때 한 번 계산한다
            Buildings = new BuildingService(this);
            Wiring = new WireService(this);

            Material surfaceMaterial = catalog != null ? catalog.planetMaterial : null;
            if (planet == null) planet = Planet.Create(config.planet, config.planetSurface, surfaceMaterial);
            planet.Configure(config.planet, config.planetSurface, surfaceMaterial);
            planet.LifeChanged += OnPlanetLifeChanged;
            planet.Died += OnPlanetDied;
            DropZone = new DropZone(this);
            if (spawnAsteroids) SpawnConfiguredAsteroids();

            var fxGo = new GameObject("FX");
            fxGo.transform.SetParent(transform, false);
            fxGo.AddComponent<FxRunner>().Init(config, catalog);
            fxGo.AddComponent<NukeEffects>().Init(this);
            fxGo.AddComponent<CombatAudio>().Init(this);   // 9차 4단계: 보이스 풀을 여기서 한 번 만든다 (요청마다 만들지 않는다). 설정 메뉴가 사용자 음량을 밀어 넣으므로 그보다 먼저
            Settings = gameObject.AddComponent<SettingsMenu>();
            Settings.Init(this, settingsPrefix);
            InventoryUi = gameObject.AddComponent<InventoryController>();
            InventoryUi.Init(this);
            MapMarkers = new MapMarkers(config.map.maxUserMarkers);
            MapUi = gameObject.AddComponent<MapController>();
            MapUi.Init(this);
            Sandbox = new SandboxSpawner(this);
            if (DevTools.CompiledIn)
            {
                SandboxUi = gameObject.AddComponent<SandboxPanel>();
                SandboxUi.Init(this);
            }

            if (catalog != null && catalog.starMaterial != null && config.fx.starCount > 0)
            {
                StarField.Create(config.fx.starCount, config.fx.starRadius, catalog.starMaterial, 20240131)
                    .transform.SetParent(transform, false);
            }

            Waves = gameObject.AddComponent<WaveManager>();
            Waves.Init(this, Rng);
            Waves.Running = runWaves;

            // 탐지 시스템은 운석(Meteor)보다 늦게, 방어시설보다 먼저 갱신된다 (DefaultExecutionOrder 5). 운석은 Init 에서 이 참조를 받는다.
            Detection = gameObject.AddComponent<DetectionSystem>();
            Detection.Init(this);
            ImpactMarkers = gameObject.AddComponent<ImpactMarkerView>();
            ImpactMarkers.Init(this);

            Wires = gameObject.AddComponent<WireView>();
            Wires.Init(this);
            PylonLinks = gameObject.AddComponent<PylonLinkView>();
            PylonLinks.Init(this);
            Transmission = gameObject.AddComponent<TransmissionSystem>();
            Transmission.Init(this);
            TransmissionLinks = gameObject.AddComponent<TransmissionLinkView>();
            TransmissionLinks.Init(this);
            Ships = gameObject.AddComponent<SpaceshipSystem>();
            DefenseRanges = gameObject.AddComponent<DefenseRangeView>();
            DefenseRanges.Init(this);
            Ships.Init(this);
            Satellites = gameObject.AddComponent<SatelliteSystem>();
            Satellites.Init(this);
            Sim = gameObject.AddComponent<SimulationLoop>();
            Navigation = new SurfaceNavigation(this);
            Sim.Init(this);
            Radiation = gameObject.AddComponent<RadiationSystem>();
            Radiation.Configure(this);

            Camera cam = MainCamera;
            if (cam != null)
            {
                UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = true;
            }

            Vector3 startingDirection = ChooseSpawnDirection();
            if (spawnHeadquarters) SpawnStartingHeadquarters(startingDirection);
            if (spawnPlayer) SpawnPlayer(startingDirection);
            Vector3 initialDirection = Player != null ? planet.UpAt(Player.transform.position)
                : Headquarters != null ? HeadquartersExitDirection() : startingDirection.normalized;
            GiveOrDrop(startingItems, planet, planet.Center + initialDirection * (planet.Radius + config.fx.debrisRestHeight), ResourceDropSource.Starting);
            if (spawnResources)
            {
                Resources = gameObject.AddComponent<ResourceField>();
                Resources.Configure(this);
            }
            if (spawnEnemies)
            {
                Enemies = gameObject.AddComponent<EnemyDirector>();
                Enemies.Configure(this);
            }
            if (spawnInvasions)
            {
                Invasions = gameObject.AddComponent<InvasionDirector>();
                Invasions.Configure(this);
            }
            if (lockCursor && !Application.isBatchMode) LockCursor();
        }

        void OnDestroy()
        {
            MapMarkers?.Clear();
            if (Headquarters != null) Headquarters.Destroyed -= OnHeadquartersDestroyed;
            if (planet != null)
            {
                planet.LifeChanged -= OnPlanetLifeChanged;
                planet.Died -= OnPlanetDied;
            }
            if (Instance == this) Instance = null;
        }

        /// <summary>설정의 <c>asteroid.asteroids</c> 목록대로 소행성을 만든다. 이름은 '소행성 ' + 궤도 접두 + 그 궤도 안의 순번 (낮은 궤도 L1~L3, 높은 궤도 H1~H2).</summary>
        void SpawnConfiguredAsteroids()
        {
            AsteroidConfig cfg = config.asteroid;
            if (cfg == null || cfg.asteroids == null || cfg.asteroids.Length == 0) return;
            if (catalog == null || catalog.asteroidPrefab == null)
            {
                Debug.LogWarning("PrefabCatalog.asteroidPrefab 이 비어 있어 소행성을 만들지 못했습니다.");
                return;
            }
            var perOrbit = new int[cfg.orbits.Length];
            for (int i = 0; i < cfg.asteroids.Length; i++)
            {
                AsteroidSlotConfig slot = cfg.asteroids[i];
                if (slot.orbit < 0 || slot.orbit >= cfg.orbits.Length)
                {
                    Debug.LogWarning("asteroid.asteroids[" + i + "].orbit " + slot.orbit + " 이 궤도 목록(" + cfg.orbits.Length + "개) 밖이라 건너뜁니다.");
                    continue;
                }
                perOrbit[slot.orbit]++;
                SpawnAsteroid(slot.orbit, slot.phaseDeg, "소행성 " + cfg.orbits[slot.orbit].label + perOrbit[slot.orbit]);
            }
        }

        /// <summary>소행성 하나를 만든다 (궤도 번호 + 위상 + 이름). 이 GameManager 의 자식이 된다. 게임 시작 때 설정대로 부르고, 테스트가 따로 더 만들 수도 있다.</summary>
        public Asteroid SpawnAsteroid(int orbitIndex, float phaseDeg, string name)
        {
            if (catalog == null || catalog.asteroidPrefab == null) return null;
            GameObject go = Instantiate(catalog.asteroidPrefab, transform);
            var asteroid = go.GetComponent<Asteroid>();
            asteroid.Configure(this, orbitIndex, phaseDeg, name);
            asteroids.Add(asteroid);
            return asteroid;
        }

        void SpawnPlayer(Vector3 spawnDirection)
        {
            if (catalog == null || catalog.playerPrefab == null)
            {
                Debug.LogWarning("PrefabCatalog.playerPrefab 이 비어 있어 플레이어를 만들지 못했습니다.");
                return;
            }
            GameObject go = Instantiate(catalog.playerPrefab);
            go.name = "Player";
            Player = go.GetComponent<PlayerController>();
            Player.PlaceOnSurface(Headquarters != null ? HeadquartersExitDirection() : spawnDirection);
            DropZone.SetCenterFromWorldDirection(spawnDirection); // 낙하 허용 구역의 중심 = 최초 스폰 지점 (행성 로컬 방향으로 저장되어 행성과 함께 돈다)
        }

        /// <summary>시작 위치: 항성광이 바로 위에서 비치는 지점. 자전축의 극 근처이면 밀어낸다. (햇빛 아래에서 시작하고, 자전축 극점을 피한다)</summary>
        Vector3 ChooseSpawnDirection()
        {
            Vector3 dir = RenderSettings.sun != null ? -RenderSettings.sun.transform.forward : Vector3.up;
            return SphereMath.PushAwayFromPoles(dir, planet.Axis, config.planet.spawnPoleClearanceDeg);
        }

        void SpawnStartingHeadquarters(Vector3 direction)
        {
            DropZone.SetCenterFromWorldDirection(direction);
            if (Headquarters != null) return;
            Vector3 point = planet.Center + direction.normalized * planet.Radius;
            Placement placement = Buildings.EvaluateAt(planet, point, Vector3.forward, null, BuildingKind.Headquarters);
            if (!placement.IsValid || Buildings.Place(BuildingKind.Headquarters, placement) == null)
                Debug.LogWarning("시작 본부를 배치하지 못했습니다. 카탈로그와 시작 위치를 확인하세요.");
        }

        public void RegisterHeadquarters(Headquarters building)
        {
            if (building == null || building.IsDestroyed || Headquarters == building) return;
            if (Headquarters != null && !Headquarters.IsDestroyed) return;
            if (Headquarters != null) Headquarters.Destroyed -= OnHeadquartersDestroyed;
            Headquarters = building;
            building.Destroyed += OnHeadquartersDestroyed;
        }

        public void UnregisterHeadquarters(Headquarters building)
        {
            if (building == null || Headquarters != building) return;
            building.Destroyed -= OnHeadquartersDestroyed;
            Headquarters = null;
        }

        void OnHeadquartersDestroyed(Building building) => EndGame(GameOverReason.HeadquartersDestroyed);

        /// <summary>살아 있는 본부의 현재 천체에서 점유 밖으로 나가는 접선 방향. 시작과 부활이 함께 쓴다.</summary>
        public Vector3 HeadquartersExitDirection()
        {
            Headquarters hq = Headquarters;
            if (hq == null || hq.Body == null) return DropZone.CenterWorldDirection;
            CelestialBody body = hq.Body;
            Vector3 up = body.UpAt(hq.transform.position);
            Vector3 forward = SphereMath.SurfaceRotation(up, hq.transform.forward) * Vector3.forward;
            float distance = hq.FootprintRadius + Mathf.Max(0, config.health.respawnClearance);
            return Quaternion.AngleAxis(distance / body.Radius * Mathf.Rad2Deg, Vector3.Cross(up, forward).normalized) * up;
        }

        void OnPlanetLifeChanged(float life, float maxLife)
        {
            Power.MarkDirty();
        }

        void OnPlanetDied()
        {
            EndGame(GameOverReason.PlanetDestroyed);
        }

        public void EndGame(GameOverReason reason)
        {
            if (State == GameState.GameOver) return;
            EndReason = reason;
            gameOverAt = Time.unscaledTime;
            State = GameState.GameOver;
            Waves.Running = false;
            InventoryUi?.Close();
            if (MapUi != null) MapUi.Close();
            SandboxUi?.Close();
            if (Ships != null) Ships.Cancel(); // 조종 중이었다면 정리한다 (플레이어를 우주선에서 내려 둔다)
            UnlockCursor();
            StateChanged?.Invoke(State);
        }

        void Update()
        {
            // 5차 1단계: 시간 배속 키를 읽고 이 프레임을 구동기가 돌릴지 정한다. 구동기가 돌리면 PlayTime 도 그 하위 스텝에서 올린다.
            if (Dev != null) Dev.ToggleInput();
            if (Sim != null) Sim.BeginFrame();
            if (!SimulationLoop.IsDriving) AdvancePlayTime(Time.deltaTime);
            if (GameInput.SettingsPressed)
            {
                InventoryUi?.Close();
                if (MapUi != null) MapUi.Close();
                SandboxUi?.Close();
            }
            if (Settings != null && Settings.HandleInput()) return;
            if (SandboxUi != null && SandboxUi.HandleInput()) return; // 우선순위 F10 > F7 > M > I
            if (MapUi != null && MapUi.HandleInput()) return;
            if (InventoryUi != null && InventoryUi.HandleInput()) return;

            if (State == GameState.GameOver)
            {
                if (GameInput.RestartPressed && CanRestart) Restart();
                return;
            }

            if (!lockCursor) return;
            if (cursorControl.LockState == CursorLockMode.Locked)
            {
                if (ShouldUnlockCursor(GameInput.UnlockCursorPressed, ModalOpen)) UnlockCursor(); // 모달 패널이 열려 있으면 Esc 는 패널 취소에 쓴다 (커서는 그대로)
            }
            else if (!ModalOpen && GameInput.FirePressed && Application.isFocused)
            {
                LockCursor();
            }
        }

        /// <summary>
        /// Esc 로 커서를 풀어야 하는가 (순수 판정, 2차 8단계 수정 라운드 11): Esc 가 눌렸고 모달 패널이 열려 있지 않을 때만.
        /// 모달 중의 Esc 는 패널 취소에 쓰이므로 커서는 그대로 잠겨 있다. <see cref="Update"/> 가 이 판정을 쓴다.
        /// </summary>
        public static bool ShouldUnlockCursor(bool unlockPressed, bool modalOpen)
        {
            return unlockPressed && !modalOpen;
        }

        public void LockCursor()
        {
            cursorControl.LockState = CursorLockMode.Locked;
            cursorControl.Visible = false;
            cursorLockFrame = Time.frameCount;
        }

        public void UnlockCursor()
        {
            cursorControl.LockState = CursorLockMode.None;
            cursorControl.Visible = true;
        }

        /// <summary>UI 전환/클릭 프레임은 커서 잠금 OFF인 경우에도 월드 입력으로 재사용하지 않는다.</summary>
        public void ConsumeUiInput() => uiInputFrame = Time.frameCount;

        public EventSystem EnsureUiEventSystem()
        {
            EventSystem events = EventSystem.current;
            if (events == null)
            {
                var go = new GameObject("UI EventSystem");
                go.transform.SetParent(transform, false);
                events = go.AddComponent<EventSystem>();
            }
            if (events.GetComponent<BaseInputModule>() == null)
                events.gameObject.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
            return events;
        }

        /// <summary>가장 최근 전선 환불에서 가방에 들어가지 못해 바닥에 떨어진 몫 (7차 5단계: 철거 알림이 합쳐 적는다)</summary>
        public ResourceCost LastWireRefundDropped { get; set; }

        public DeliveryResult GiveOrDrop(ResourceCost amount, CelestialBody body, Vector3 point,
            ResourceDropSource source = ResourceDropSource.Refund)
            => ResourceDelivery.GiveOrDrop(this, amount, body, point, source);

        public bool TryGetMapObserver(out MapObserver observer)
        {
            observer = default;
            if (planet == null || State != GameState.Playing || PlayerHealth != null && PlayerHealth.IsDead) return false;
            Camera camera = MainCamera;
            if (Ships != null && Ships.IsPiloting && Ships.Ship != null)
            {
                Spaceship ship = Ships.Ship;
                CelestialBody surface = ship.IsLanded ? ship.LandedBody : null;
                CelestialBody frame = surface != null ? surface : ship.NearestBody;
                if (frame == null) frame = planet;
                observer = new MapObserver(ship.Position, surface, frame, camera != null ? camera.transform.forward : ship.transform.forward);
                return true;
            }
            if (Player == null || Player.CurrentBody == null) return false;
            observer = new MapObserver(DVec3.From(Player.transform.position), Player.CurrentBody, Player.CurrentBody,
                camera != null ? camera.transform.forward : Player.transform.forward);
            return true;
        }

        /// <summary>HUD 하단에 잠깐 보이는 안내 문구.</summary>
        public void Toast(string message)
        {
            ToastText = message;
            toastUntil = Time.unscaledTime + config.fx.toastSeconds;
        }

        /// <summary>거절 안내(자원 부족 · 불가): <see cref="Toast"/> 와 같은 문구 + UI 거부 소리 한 번 (소리-2단계)</summary>
        public void ToastDenied(string message)
        {
            Toast(message);
            CombatAudio.UiDeny();
        }

        public void Restart()
        {
            if (Ships != null) Ships.Cancel(); // 장면을 다시 불러오기 전에 조종 상태를 정리한다
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }
    }
}
