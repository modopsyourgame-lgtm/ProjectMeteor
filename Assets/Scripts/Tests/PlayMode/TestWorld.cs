using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>키보드/마우스 대신 테스트가 직접 값을 넣는 입력. "눌림"은 한 프레임만 유효해야 하므로 호출한 쪽이 직접 끈다.</summary>
    public sealed class FakeInput : IInputSource
    {
        public Vector2 Move { get; set; }
        public Vector2 Look { get; set; }
        public bool JumpPressed { get; set; }
        public bool FirePressed { get; set; }
        public bool FireHeld { get; set; }
        public bool CancelPressed { get; set; }
        public bool InteractPressed { get; set; }
        public bool CameraTogglePressed { get; set; }
        public bool BuildMenuPressed { get; set; }
        public bool UpgradePressed { get; set; }
        public bool TargetModePressed { get; set; }
        public bool RestartPressed { get; set; }
        public bool UnlockCursorPressed { get; set; }
        public bool SettingsPressed { get; set; }
        public bool MapPressed { get; set; }
        public int NumberPressed { get; set; }
        public float Scroll { get; set; }

        // 우주선 조종 (3차 2단계). 누르고 있는 동안(Held) 켜 두는 값과 한 프레임만 켜는 값(Pressed)이 있고, 끄는 것은 호출한 쪽이다 (위의 Pressed 들과 같다).
        public bool AscendHeld { get; set; }
        public bool DescendHeld { get; set; }
        public bool ShipAscendHeld { get; set; }
        public bool ShipDescendHeld { get; set; }
        public bool ShipLandingPressed { get; set; }
        public bool BoostHeld { get; set; }
        public bool RollLeftHeld { get; set; }
        public bool RollRightHeld { get; set; }
        public bool AssistTogglePressed { get; set; }
        public bool LevelTogglePressed { get; set; }
        public bool AltitudeHoldTogglePressed { get; set; }

        // 5차: 시간 배속 키(-1 / 0 / +1), X 길게 누르기(철거), R(수리)
        public int TimeScaleStepPressed { get; set; }
        public bool DemolishHeld { get; set; }
        public bool RepairPressed { get; set; }
        public bool FlightTogglePressed { get; set; }
        public bool InfiniteResourcesTogglePressed { get; set; }
        public bool InventoryPressed { get; set; }
        public bool ShiftHeld { get; set; }
        public bool SandboxTogglePressed { get; set; }
        public bool SatelliteLaunchPressed { get; set; }
    }

    /// <summary>
    /// 가짜 커서 (2차 8단계 수정 라운드 11): 배치 모드에서는 <c>Cursor.lockState = Locked</c> 가 먹지 않고 <c>None</c> 으로 남아서, GameManager 의 커서 잠금 경로를 검증하는 테스트가
    /// <see cref="GameManager.CursorControl"/> 에 이것을 꽂는다. 요청받은 상태를 그대로 기억한다.
    /// </summary>
    public sealed class FakeCursor : ICursorControl
    {
        public CursorLockMode LockState { get; set; } = CursorLockMode.None;
        public bool Visible { get; set; } = true;
    }

    /// <summary>
    /// PlayMode 테스트용 작은 세계. 실제 에셋(GameConfig, PrefabCatalog, 프리팹)을 그대로 쓰되
    /// 설정은 복사본이라 에셋을 건드리지 않는다. 플레이어/웨이브/커서 잠금은 필요할 때만 켠다.
    /// 행성 반지름은 에셋 값(6000m)을 그대로 쓴다. 행성 표면 청크(큐브스피어 LOD)는 느려지지 않도록 기본으로 끈다(충돌 구체는 그대로)
    /// -> 청크를 검증하는 테스트만 terrain: true 로 켠다.
    /// </summary>
    public sealed class TestWorld : IDisposable
    {
        public const string ConfigPath = "Assets/Settings/GameConfig.asset";
        public const string CatalogPath = "Assets/Settings/PrefabCatalog.asset";

        readonly List<GameObject> extras = new List<GameObject>();
        PrefabCatalog catalogCopy;   // tweakCatalog 로 만든 복사본 (있을 때만)
        bool frameRateSaved;
        int savedVSync;
        int savedTargetFrameRate;

        public GameConfig Config { get; private set; }
        public PrefabCatalog Catalog { get; private set; }
        public GameManager Gm { get; private set; }
        public Planet Planet => Gm.Planet;
        public Camera Camera { get; private set; }

        /// <param name="withPlayer">true 면 실제 게임처럼 GameManager 가 Awake 에서 플레이어를 스폰한다 (낙하 구역 중심이 그 스폰 지점으로 정해진다). 기본은 플레이어 없음.</param>
        /// <param name="asteroids">true 면 실제 게임처럼 GameManager 가 Awake 에서 설정(asteroid 그룹)대로 소행성 5개를 만든다 (2차 7단계). 기본은 없음: 소행성은 운석 낙하 경로와 Nearest 천체 목록에 끼어들기 때문에 소행성 테스트만 켠다.
        /// 테스트에는 Update 가 돌지 않으므로 소행성은 <see cref="StepSky"/> / <see cref="SetSky"/> 로 움직인다.</param>
        /// <param name="tweakCatalog">카탈로그를 바꿔야 하는 시험(슬롯을 비워 실패를 만드는 등)용. 진짜 에셋 대신 복사본을 바꾸고 Dispose 가 복사본을 지운다 (에셋은 건드리지 않는다)</param>
        public static TestWorld Create(Action<GameConfig> tweak = null, bool withWaves = false, bool terrain = false, bool withPlayer = false, bool asteroids = false, bool withResources = false, bool withHeadquarters = false, bool withEnemies = false, bool withInvasions = false, Action<PrefabCatalog> tweakCatalog = null)
        {
            ResetStatics();
            var world = new TestWorld();
            world.Config = Object.Instantiate(LoadAsset<GameConfig>(ConfigPath));
            world.Config.wave.randomSeed = 20240131;
            world.Config.planetSurface.enabled = terrain;
            tweak?.Invoke(world.Config);
            world.Catalog = LoadAsset<PrefabCatalog>(CatalogPath);
            if (tweakCatalog != null)
            {
                world.catalogCopy = Object.Instantiate(world.Catalog);
                tweakCatalog(world.catalogCopy);
                world.Catalog = world.catalogCopy;
            }
            world.Gm = GameManager.CreateForTests(world.Config, world.Catalog, withWaves, withPlayer, asteroids, withResources, withHeadquarters, withEnemies, withInvasions);
            return world;
        }

        static T LoadAsset<T>(string path) where T : Object
        {
#if UNITY_EDITOR
            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.IsNotNull(asset, path + " 가 없습니다. 먼저 'ProjectMeteor > Build Prototype (assets + scene)' 를 실행하세요.");
            return asset;
#else
            return null;
#endif
        }

        public static void ResetStatics()
        {
            GameSceneDecor.ReleaseSeed();   // 7차 3단계: 앞 시험이 걸어 둔 설정 복사본이 이 세계의 설정을 덮어쓰지 않게 한다
            Building.All.Clear();
            Meteor.Active.Clear();
            Enemy.Active.Clear();
            Nest.Active.Clear();
            InvasionShip.Active.Clear();
            Debris.All.Clear();
            DestroyMissiles();
            GameInput.ResetToDevice();
        }

        /// <summary>날고 있는 미사일을 모두 없앤다 (Missile.Active 는 OnDisable 에서 비워진다)</summary>
        static void DestroyMissiles()
        {
            foreach (Missile missile in Missile.Active.ToArray())
            {
                if (missile != null) Object.DestroyImmediate(missile.gameObject);
            }
            Missile.Active.Clear();
        }

        // ── 소행성 (2차 7단계) ──────────────────────────────────

        /// <summary>이름('소행성 L1' 등 또는 'L1')으로 찾은 소행성</summary>
        public Asteroid AsteroidNamed(string name)
        {
            foreach (Asteroid a in Gm.Asteroids)
            {
                if (a.DisplayName == name || a.DisplayName == "소행성 " + name) return a;
            }
            Assert.Fail("소행성이 없습니다: " + name);
            return null;
        }

        /// <summary>
        /// 게임의 한 프레임 중 하늘이 움직이는 부분을 같은 순서로 재현한다: GameManager.Update(게임 진행 시간 +dt, 실행 순서 -200) -> 소행성 Update(실행 순서 -50, 해석식 위치로 MoveTo).
        /// 이 뒤에 운석의 Advance(실행 순서 0)를 부르면 실제 프레임 순서와 같다. 게임 오버면 PlayTime 이 멈추므로 소행성도 멈춘다.
        /// </summary>
        public void StepSky(float dt)
        {
            Gm.AdvancePlayTime(dt);
            UpdateAsteroids();
        }

        /// <summary>게임 진행 시간을 직접 지정하고 모든 소행성을 그 시각의 위치로 옮긴다 (한 번의 UpdateOrbit 이므로 직전 위치 -> 지금 위치가 한 '프레임'이 된다)</summary>
        public void SetSky(double playTime)
        {
            Gm.SetPlayTime(playTime);
            UpdateAsteroids();
        }

        /// <summary>
        /// 게임의 한 프레임 중 하늘이 움직이는 부분을 실행 순서대로 재현한다 (2차 8단계): GameManager.Update(게임 진행 시간 +dt, -200) -> 행성 자전(-100) -> 소행성 공전(-50).
        /// 이 뒤에 도는 것(우주선 시스템 -40, 플레이어 · 운석 0)이 두 천체의 '이번 프레임' 위치를 보도록 하늘이 먼저 움직인다. 우주선 스텝은 여기 들어 있지 않다 (3차 2단계에서 로켓 비행이 없어졌다).
        /// </summary>
        public void StepFrame(float dt)
        {
            Gm.AdvancePlayTime(dt);
            if (Planet.RotationSpeedDeg != 0f) Planet.Rotate(Planet.RotationSpeedDeg * dt);
            UpdateAsteroids();
        }

        void UpdateAsteroids()
        {
            foreach (Asteroid a in Gm.Asteroids)
            {
                if (a != null) a.UpdateOrbit();
            }
        }

        // ── 방향 / 위치 도우미 ──────────────────────────────────

        /// <summary>경도/위도(도)로 만든 단위 방향. 위도 90 = 위(+Y)</summary>
        public static Vector3 Dir(float lonDeg, float latDeg)
        {
            float lo = lonDeg * Mathf.Deg2Rad;
            float la = latDeg * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(la) * Mathf.Sin(lo), Mathf.Sin(la), Mathf.Cos(la) * Mathf.Cos(lo));
        }

        /// <summary>from 방향에서 tangentHint 쪽으로 지표를 따라 meters 만큼 이동한 방향.</summary>
        public Vector3 Offset(Vector3 fromDir, float meters, Vector3 tangentHint)
        {
            Vector3 up = fromDir.normalized;
            Vector3 heading = Vector3.ProjectOnPlane(tangentHint, up);
            if (heading.sqrMagnitude < 1e-6f) heading = Vector3.ProjectOnPlane(Vector3.right, up);
            heading.Normalize();
            Vector3 axis = Vector3.Cross(up, heading).normalized;
            return Quaternion.AngleAxis(meters / Planet.Radius * Mathf.Rad2Deg, axis) * up;
        }

        /// <summary>from 방향 둘레에서 heading(도) 방향으로 meters 만큼 떨어진 방향.</summary>
        public Vector3 Ring(Vector3 fromDir, float meters, float headingDeg)
        {
            Vector3 up = fromDir.normalized;
            Vector3 baseTangent = Vector3.ProjectOnPlane(Vector3.forward, up);
            if (baseTangent.sqrMagnitude < 1e-6f) baseTangent = Vector3.ProjectOnPlane(Vector3.right, up);
            Vector3 tangent = Quaternion.AngleAxis(headingDeg, up) * baseTangent.normalized;
            return Offset(up, meters, tangent);
        }

        public Vector3 SurfacePoint(Vector3 direction) => Planet.Center + direction.normalized * Planet.Radius;

        // ── 오브젝트 생성 ───────────────────────────────────────

        /// <summary>배치 규칙(간격/자원)을 거치지 않고 프리팹을 지표에 바로 세운다.</summary>
        public Building SpawnBuilding(BuildingKind kind, Vector3 direction, int extractorLevel = 1)
        {
            return SpawnBuilding(Planet, kind, direction, extractorLevel);
        }

        /// <summary>
        /// 건물에 정점을 읽을 수 있는 작은 기본 도형 큐브를 붙여 그 MeshFilter 를 돌려준다. 렌더 경로 정점 위치 시험(정점을 localToWorld 행렬로 옮겨 정확한 값과 비교)용이다:
        /// 아트 모델(FBX) 메시는 Read/Write 가 꺼져 있어 `sharedMesh.vertices` 를 읽을 수 없고(켜면 모든 모델이 CPU 메모리 사본을 하나 더 든다), 시험에는 어떤 메시든 상관없다.
        /// </summary>
        public static MeshFilter AddProbeCube(Building building)
        {
            GameObject cube = Prims.Create("ProbeCube", Prims.Cube, null, building.transform, new Vector3(0f, 1f, 0f), Vector3.one);
            return cube.GetComponent<MeshFilter>();
        }

        /// <summary>지정한 천체의 지표(그 천체 중심에서 direction 방향)에 건물을 바로 세운다. 부모는 그 천체.</summary>
        public Building SpawnBuilding(CelestialBody body, BuildingKind kind, Vector3 direction, int extractorLevel = 1)
        {
            GameObject prefab = Catalog.GetBuildingPrefab(kind, extractorLevel);
            Assert.IsNotNull(prefab, kind + " 프리팹이 카탈로그에 없습니다. 먼저 'ProjectMeteor > Build Prototype (assets + scene)' (build 모드)를 실행하세요.");
            Vector3 up = direction.normalized;
            GameObject go = Object.Instantiate(prefab, body.Center + up * body.Radius, SphereMath.SurfaceRotation(up, Vector3.forward), body.transform);
            return go.GetComponent<Building>();
        }

        public Extractor SpawnExtractor(Vector3 direction, int tier = 1, int level = 1)
            => SpawnExtractor(Planet, direction, tier, level);

        public Extractor SpawnExtractor(CelestialBody body, Vector3 direction, int tier = 1, int level = 1)
        {
            BuildingKind kind = tier <= 1 ? BuildingKind.Extractor : tier == 2 ? BuildingKind.ExtractorTier2 : BuildingKind.ExtractorTier3;
            var extractor = (Extractor)SpawnBuilding(body, kind, direction);
            typeof(Extractor).GetField("level", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(extractor, Mathf.Clamp(level, 1, 3));
            extractor.SetHighlight(null);
            Gm.Power.MarkDirty();
            return extractor;
        }

        public Turret SpawnTurret(Vector3 direction) => (Turret)SpawnBuilding(BuildingKind.Turret, direction);
        public Headquarters SpawnHeadquarters(Vector3 direction) => (Headquarters)SpawnBuilding(BuildingKind.Headquarters, direction);

        public MissileLauncher SpawnMissileLauncher(Vector3 direction) => (MissileLauncher)SpawnBuilding(BuildingKind.MissileLauncher, direction);

        public Laser SpawnLaser(Vector3 direction) => (Laser)SpawnBuilding(BuildingKind.Laser, direction);

        public ShieldGenerator SpawnShield(Vector3 direction) => (ShieldGenerator)SpawnBuilding(BuildingKind.ShieldGenerator, direction);

        public Radar SpawnRadar(Vector3 direction) => (Radar)SpawnBuilding(BuildingKind.Radar, direction);

        public Pylon SpawnPylon(Vector3 direction) => (Pylon)SpawnBuilding(BuildingKind.Pylon, direction);

        /// <summary>전선 기둥(3차 3단계, 등급 tier = 1~3 -> Mk1~Mk3)을 행성 지표에 배치 규칙(간격/자원) 없이 바로 세운다</summary>
        public WirePole SpawnWirePole(Vector3 direction, int tier = 1) => (WirePole)SpawnBuilding(WirePole.KindOfTier(tier), direction);

        /// <summary>천체 body 의 지표(그 천체 중심에서 direction 월드 방향)에 전선 기둥을 바로 세운다. 부모는 그 천체</summary>
        public WirePole SpawnWirePole(CelestialBody body, Vector3 direction, int tier = 1) => (WirePole)SpawnBuilding(body, WirePole.KindOfTier(tier), direction);

        /// <summary>행성 지표(행성 로컬 방향 = 월드 방향, 행성이 아직 돌지 않았을 때)에 우주선 건조소(예전의 로켓 발사대, 2차 8단계)를 바로 세운다</summary>
        public LaunchPad SpawnLaunchPad(Vector3 direction) => (LaunchPad)SpawnBuilding(BuildingKind.LaunchPad, direction);

        /// <summary>천체 body 의 지표(그 천체 로컬 방향 localDirection)에 우주선 건조소를 바로 세운다. 부모는 그 천체 (천체가 돌고 있어도 로컬 방향 그대로)</summary>
        public LaunchPad SpawnLaunchPad(CelestialBody body, Vector3 localDirection)
        {
            GameObject prefab = Catalog.launchPadPrefab;
            Assert.IsNotNull(prefab, "우주선 건조소(발사대) 프리팹이 카탈로그에 없습니다. 먼저 build 모드를 실행하세요.");
            Vector3 up = localDirection.normalized;
            Vector3 worldUp = body.transform.rotation * up;
            GameObject go = Object.Instantiate(prefab, body.Center + worldUp * body.Radius, SphereMath.SurfaceRotation(worldUp, Vector3.forward), body.transform);
            return go.GetComponent<LaunchPad>();
        }

        /// <summary>송신기를 행성 지표(방향 = 행성이 아직 돌지 않았을 때 로컬 = 월드)에 바로 세운다 (2차 9단계)</summary>
        public Transmitter SpawnTransmitter(Vector3 direction) => (Transmitter)SpawnBuilding(BuildingKind.Transmitter, direction);

        /// <summary>수신기를 행성 지표에 바로 세운다 (2차 9단계)</summary>
        public Receiver SpawnReceiver(Vector3 direction) => (Receiver)SpawnBuilding(BuildingKind.Receiver, direction);

        /// <summary>
        /// 천체 body 의 지표(그 천체 로컬 방향 localDirection)에 건물을 바로 세운다 (2차 9단계). 부모는 그 천체이고, 천체가 이미 돌고 있어도 로컬 방향 그대로다
        /// (<see cref="SpawnBuilding(CelestialBody, BuildingKind, Vector3, int)"/> 는 월드 방향을 쓴다).
        /// </summary>
        public Building SpawnBuildingLocal(CelestialBody body, BuildingKind kind, Vector3 localDirection, int extractorLevel = 1)
        {
            GameObject prefab = Catalog.GetBuildingPrefab(kind, extractorLevel);
            Assert.IsNotNull(prefab, kind + " 프리팹이 카탈로그에 없습니다. 먼저 build 모드를 실행하세요.");
            Vector3 worldUp = body.transform.rotation * localDirection.normalized;
            GameObject go = Object.Instantiate(prefab, body.Center + worldUp * body.Radius, SphereMath.SurfaceRotation(worldUp, Vector3.forward), body.transform);
            return go.GetComponent<Building>();
        }

        public Meteor SpawnMeteor(MeteorSize size, Vector3 worldPosition) => Gm.Waves.SpawnMeteorAt(size, worldPosition);

        public PlayerController SpawnPlayer(Vector3 direction)
        {
            GameObject go = Object.Instantiate(Catalog.playerPrefab);
            extras.Add(go);
            var player = go.GetComponent<PlayerController>();
            player.PlaceOnSurface(direction);
            return player;
        }

        public Camera CreateCamera()
        {
            var go = new GameObject("Test Camera") { tag = "MainCamera" };
            Camera = go.AddComponent<Camera>();
            extras.Add(go);
            return Camera;
        }

        public void Track(GameObject go) => extras.Add(go);

        /// <summary>
        /// 실제 Update 루프를 도는 테스트([UnityTest])용: 프레임을 fps 로 맞춘다. 배치 모드의 프레임은 0.2ms 처럼 아주 짧을 수 있어 프레임 하나의 어긋남(실행 순서, 한 프레임 전 위치)이 묻힌다.
        /// 바꾼 전역 설정(vSync, targetFrameRate)은 <see cref="Dispose"/> 가 되돌린다.
        /// </summary>
        public void LimitFrameRate(int fps)
        {
            if (!frameRateSaved)
            {
                savedVSync = QualitySettings.vSyncCount;
                savedTargetFrameRate = Application.targetFrameRate;
                frameRateSaved = true;
            }
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = fps;
        }

        // ── 시간 배속 구동기 (5차 1단계) ────────────────────────

        /// <summary>
        /// 시뮬레이션 구동기(<see cref="SimulationLoop"/>)의 하위 스텝 하나: PlayTime -> 행성 자전 -> 소행성 -> 웨이브 · 운석 · 보호막 -> 전력 · 탐지 -> 포탑 · 레이저 · 발사대 · 사일로 -> 미사일 -> 파편을 dt 초 진행한다.
        /// 프레임이 없는 [Test] 가 손으로 쓰던 갱신 순서(<see cref="StepFrame"/> + Advance + Tick + Step ...)를 이 한 줄로 대신한다 (<see cref="StepFrame"/> 은 하늘만 움직인다).
        /// </summary>
        public void StepWorld(float dt) => Gm.Sim.Step(dt);

        /// <summary>배율 사다리(GameConfig.devTools.timeMultipliers)에서 multiplier 의 번호. 사다리에 없으면 테스트를 실패시킨다.</summary>
        public int MultiplierIndexOf(int multiplier)
        {
            int[] ladder = Config.devTools.timeMultipliers;
            int index = ladder == null ? -1 : Array.IndexOf(ladder, multiplier);
            Assert.GreaterOrEqual(index, 0, "배율 사다리에 x" + multiplier + " 가 없습니다");
            return index;
        }

        /// <summary>
        /// 시간 배속을 multiplier 로 맞추고 (forceDriver 면) 배율 1 이어도 구동기가 돌리게 한다. 프레임이 없는 [Test] 는 이 뒤에 <see cref="RunSimFrames"/> 로 프레임을 돌린다.
        /// 개발 도구가 꺼진 설정에서는 배율을 바꿀 수 없으므로 테스트를 실패시킨다.
        /// </summary>
        public void UseMultiplier(int multiplier, bool forceDriver = true)
        {
            SimulationLoop sim = Gm.Sim;
            Assert.IsTrue(sim.Available, "개발 도구가 꺼져 있어 배율을 바꿀 수 없습니다");
            Assert.IsTrue(sim.SetMultiplierIndex(MultiplierIndexOf(multiplier)));
            Assert.AreEqual(multiplier, sim.Multiplier);
            sim.ForceDriver = forceDriver;
        }

        /// <summary>실제 프레임 길이 realDt 인 프레임을 frames 번 구동기로 돌린다 (프레임마다 <see cref="SimulationLoop.RunFrame"/> = 배율 x 하위 스텝). 구동기를 돌리는 쪽은 먼저 <see cref="UseMultiplier"/> 를 부른다.</summary>
        public void RunSimFrames(int frames, float realDt)
        {
            for (int i = 0; i < frames; i++) Gm.Sim.RunFrame(realDt);
        }

        /// <summary>
        /// 소비 시설들에 전력을 댄다 (5차 1단계 검증 도구): 추출기 Lv5(생산 90)를 멀리(경도 40 · 위도 80, 지표를 따라 약 1km) 세우고 규칙 없는 <see cref="PowerNetwork.Connect"/> 로 모두 잇는다.
        /// 포탑 12 · 레이더 10 · 발사대 14 · 레이저 18 · 보호막 15 · 핵 30 은 이 생산 하나로 효율 100% 가 된다. 시설이 같은 천체(행성) 위에 있어야 한다.
        /// </summary>
        public void Fund(int wood, int ore) => Fund(Gm.Wallet, wood, ore);
        public static void Fund(Wallet wallet, int wood, int ore)
        {
            var amount = new ResourceCost(wood, ore);
            ResourceCost expected = wallet.Balance + amount;
            // Explicit fixture preparation only: normal Game/collection never expands its inventory.
            wallet.Inventory.EnsureStorageCapacityForFixture(amount);
            wallet.Add(amount);
            Assert.AreEqual(expected, wallet.Balance, "fixture funds must be stored in full, in ordinary stacks");
        }
        public void Drain() => Drain(Gm.Wallet);
        public static void Drain(Wallet wallet) => Assert.IsTrue(wallet.TrySpendNormally(wallet.Balance));
        public void SetFunds(int wood, int ore) => SetFunds(Gm.Wallet, wood, ore);
        public static void SetFunds(Wallet wallet, int wood, int ore) { Drain(wallet); Fund(wallet, wood, ore); }
        public ResourceCost LeaveShort(ResourceCost cost, ResourceKind lacking = ResourceKind.Ore, int shortage = 1)
            => LeaveShort(Gm.Wallet, cost, lacking, shortage);
        public static ResourceCost LeaveShort(Wallet wallet, ResourceCost cost, ResourceKind lacking = ResourceKind.Ore, int shortage = 1)
        {
            if (cost.IsZero || !cost.IsValid) throw new ArgumentException("A valid positive cost is required");
            if (lacking == ResourceKind.Ore && cost.Ore == 0) lacking = ResourceKind.Wood;
            else if (lacking == ResourceKind.Wood && cost.Wood == 0) lacking = ResourceKind.Ore;
            int wood = cost.Wood, ore = cost.Ore;
            if (lacking == ResourceKind.Wood) wood = Mathf.Max(0, wood - Mathf.Max(1, shortage));
            else ore = Mathf.Max(0, ore - Mathf.Max(1, shortage));
            SetFunds(wallet, wood, ore);
            return cost - new ResourceCost(wood, ore);
        }

        public Extractor PowerUp(params Building[] consumers)
        {
            Extractor source = SpawnExtractor(Dir(40f, 80f), 2, 1);
            for (int i = 0; i < consumers.Length; i++)
            {
                Assert.IsTrue(Gm.Power.Connect(source, consumers[i]), "전선을 잇지 못했다: " + consumers[i].DisplayName);
            }
            return source;
        }

        // ── 정리 ────────────────────────────────────────────────

        public void Dispose()
        {
            GameInput.ResetToDevice();
            if (frameRateSaved)
            {
                QualitySettings.vSyncCount = savedVSync;
                Application.targetFrameRate = savedTargetFrameRate;
                frameRateSaved = false;
            }

            foreach (Meteor m in Meteor.Active.ToArray())
            {
                if (m != null) Object.DestroyImmediate(m.gameObject);
            }
            foreach (Debris d in Debris.All.ToArray())
            {
                if (d != null) Object.DestroyImmediate(d.gameObject);
            }
            DestroyMissiles();
            foreach (GameObject go in extras)
            {
                if (go != null) Object.DestroyImmediate(go);
            }
            extras.Clear();

            if (Gm != null)
            {
                if (Gm.Ships != null && Gm.Ships.Ship != null) Object.DestroyImmediate(Gm.Ships.Ship.gameObject); // 날고 있는 우주선은 부모가 없어 천체와 함께 지워지지 않는다 (착륙해 있으면 천체의 자식이라 함께 지워진다)
                if (Gm.Player != null) Object.DestroyImmediate(Gm.Player.gameObject); // withPlayer 로 스폰된 플레이어
                GameObject planetGo = Gm.Planet != null ? Gm.Planet.gameObject : null;
                // 설정이 시험용 접두사(시험마다 GUID)로 저장한 PlayerPrefs 키를 지운다. 설정은 파괴될 때 바뀐 값을 저장하므로 파괴한 뒤에 지워야 남지 않는다.
                SettingsMenu settings = Gm.Settings;
                string[] settingsKeys = settings != null && settings.Preferences != null && settings.Flight != null
                    ? new[] { settings.Preferences.FlashKey, settings.Preferences.ShakeKey, settings.Preferences.MapRotationKey, settings.Preferences.EffectsKey, settings.Flight.AltitudeHoldKey }
                    : null;
                Object.DestroyImmediate(Gm.gameObject);
                if (settingsKeys != null) foreach (string key in settingsKeys) PlayerPrefs.DeleteKey(key);
                if (planetGo != null) Object.DestroyImmediate(planetGo);
            }
            if (Config != null) Object.DestroyImmediate(Config);
            if (catalogCopy != null) { Object.DestroyImmediate(catalogCopy); catalogCopy = null; }

            // Full-inventory refunds may have created pickups while fixture buildings were being removed.
            // Destroy those objects too; clearing the registry alone would leak them into the next world.
            foreach (Debris d in Debris.All.ToArray())
            {
                if (d != null) Object.DestroyImmediate(d.gameObject);
            }

            Building.All.Clear();
            Meteor.Active.Clear();
            Debris.All.Clear();
        }
    }
}
