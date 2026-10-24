using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace ProjectMeteor
{
    public enum GameState { Playing, GameOver }

    /// <summary>한 판 동안의 집계. HUD/테스트가 읽는다.</summary>
    public sealed class GameStats
    {
        public int WavesStarted;
        public int MeteorsSpawned;
        public int MeteorsShotDown;
        public int MeteorImpacts;
        public int BuildingsDestroyed;
        public int ResourcesCollected;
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
        [SerializeField] bool lockCursor = true;

        int cursorLockFrame = -1;
        float toastUntil;

        public GameConfig Config => config;
        public PrefabCatalog Catalog => catalog;
        public Planet Planet => planet;
        public Camera MainCamera => mainCamera != null ? mainCamera : Camera.main;
        public Wallet Wallet { get; private set; }
        public PowerNetwork Power { get; private set; }
        public BuildingService Buildings { get; private set; }
        public WaveManager Waves { get; private set; }
        public WireView Wires { get; private set; }
        public PlayerController Player { get; private set; }
        public GameStats Stats { get; private set; }
        public System.Random Rng { get; private set; }
        public GameState State { get; private set; } = GameState.Playing;

        /// <summary>false 로 두면 커서 잠금 없이 항상 조작이 살아 있다. (테스트/스크린샷용)</summary>
        public bool CursorLockEnabled
        {
            get => lockCursor;
            set => lockCursor = value;
        }
        public string ToastText { get; private set; } = string.Empty;
        public bool ToastVisible => Time.unscaledTime < toastUntil;

        public event Action<GameState> StateChanged;

        /// <summary>플레이어 조작이 살아 있는가: 플레이 중이고 커서가 잠겨 있으며, 잠금을 건 클릭 프레임이 아닐 때.</summary>
        public bool PlayerControlActive =>
            State == GameState.Playing
            && (!lockCursor || Cursor.lockState == CursorLockMode.Locked)
            && Time.frameCount != cursorLockFrame;

        /// <summary>테스트용 생성: 설정/카탈로그를 주입하고, 플레이어·웨이브·커서 잠금은 끈 채로 시작한다.</summary>
        public static GameManager CreateForTests(GameConfig testConfig, PrefabCatalog testCatalog, bool withWaves = false)
        {
            var go = new GameObject("GameManager (Test)");
            go.SetActive(false);
            var gm = go.AddComponent<GameManager>();
            gm.config = testConfig;
            gm.catalog = testCatalog;
            gm.spawnPlayer = false;
            gm.runWaves = withWaves;
            gm.lockCursor = false;
            go.SetActive(true);
            return gm;
        }

        void Awake()
        {
            Instance = this;
            if (config == null)
            {
                Debug.LogWarning("GameManager.config 가 비어 있어 기본값 GameConfig를 임시로 만들어 씁니다. (Assets/Settings/GameConfig.asset 을 연결하세요)");
                config = GameConfig.CreateDefault();
            }

            int seed = config.wave.randomSeed;
            Rng = new System.Random(seed != 0 ? seed : Environment.TickCount);
            Stats = new GameStats();
            State = GameState.Playing;

            Wallet = new Wallet(config.economy.startingResources);
            Power = new PowerNetwork();
            Buildings = new BuildingService(this);

            if (planet == null)
            {
                planet = Planet.Create(config.planet,
                    catalog != null ? catalog.planetMaterial : null,
                    catalog != null ? catalog.planetMesh : null);
            }
            planet.Configure(config.planet);
            planet.LifeChanged += OnPlanetLifeChanged;
            planet.Died += OnPlanetDied;

            var fxGo = new GameObject("FX");
            fxGo.transform.SetParent(transform, false);
            fxGo.AddComponent<FxRunner>().Init(config, catalog);

            if (catalog != null && catalog.starMaterial != null && config.fx.starCount > 0)
            {
                StarField.Create(config.fx.starCount, config.fx.starRadius, catalog.starMaterial, 20240131)
                    .transform.SetParent(transform, false);
            }

            Waves = gameObject.AddComponent<WaveManager>();
            Waves.Init(this, Rng);
            Waves.Running = runWaves;

            Wires = gameObject.AddComponent<WireView>();
            Wires.Init(this);

            Camera cam = MainCamera;
            if (cam != null)
            {
                UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = true;
            }

            if (spawnPlayer) SpawnPlayer();
            if (lockCursor && !Application.isBatchMode) LockCursor();
        }

        void OnDestroy()
        {
            if (planet != null)
            {
                planet.LifeChanged -= OnPlanetLifeChanged;
                planet.Died -= OnPlanetDied;
            }
            if (Instance == this) Instance = null;
        }

        void SpawnPlayer()
        {
            if (catalog == null || catalog.playerPrefab == null)
            {
                Debug.LogWarning("PrefabCatalog.playerPrefab 이 비어 있어 플레이어를 만들지 못했습니다.");
                return;
            }
            GameObject go = Instantiate(catalog.playerPrefab);
            go.name = "Player";
            Player = go.GetComponent<PlayerController>();
            Player.PlaceOnSurface(ChooseSpawnDirection());
        }

        /// <summary>시작 위치: 항성광이 바로 위에서 비치는 지점. 극 근처이면 밀어낸다. (햇빛 아래에서 시작하고, 격자선이 모이는 극점을 피한다)</summary>
        Vector3 ChooseSpawnDirection()
        {
            Vector3 dir = RenderSettings.sun != null ? -RenderSettings.sun.transform.forward : Vector3.up;
            return SphereMath.PushAwayFromPoles(dir, planet.Axis, config.planet.spawnPoleClearanceDeg);
        }

        void OnPlanetLifeChanged(float life, float maxLife)
        {
            Power.MarkDirty();
        }

        void OnPlanetDied()
        {
            if (State == GameState.GameOver) return;
            State = GameState.GameOver;
            Waves.Running = false;
            UnlockCursor();
            StateChanged?.Invoke(State);
        }

        void Update()
        {
            if (State == GameState.GameOver)
            {
                if (GameInput.RestartPressed) Restart();
                return;
            }

            if (!lockCursor) return;
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                if (GameInput.UnlockCursorPressed) UnlockCursor();
            }
            else if (GameInput.FirePressed && Application.isFocused)
            {
                LockCursor();
            }
        }

        public void LockCursor()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            cursorLockFrame = Time.frameCount;
        }

        public void UnlockCursor()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        /// <summary>HUD 하단에 잠깐 보이는 안내 문구.</summary>
        public void Toast(string message)
        {
            ToastText = message;
            toastUntil = Time.unscaledTime + config.fx.toastSeconds;
        }

        public void Restart()
        {
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }
    }
}
