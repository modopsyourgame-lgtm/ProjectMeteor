using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 기존40초간격으로고정한 Game 씬 첫5웨이브 회귀. 운석을 수동 배치하거나 속도/체력/낙하 구역/시각을 바꾸지 않는다.
    /// 스폰 30m 안에서 정상 건설/전선 API로 포탑 3 + 추출기 1단 Lv.1 4 + Mk2 기둥을 설치하고 부족한 건설 준비금만 지급한다.
    /// 시드 20261028은 실행 전에 정한 단일 재현 표본이며 좋은 결과가 나올 때까지 다시 뽑지 않는다.
    /// 게임오버 때는 그대로 멈추고 남은 운석을 미결로 기록한다. 캡처 카메라 이동은 관찰만 바꾼다.
    /// </summary>
    public sealed class DefenseScenarioPlayTests
    {
        const int Seed = 20261028;
        const float Step = 1f / 60f;
        const float MaximumSimulatedSeconds = 650f;
        const int Width = 1280, Height = 720;

        bool saved;
        float oldCaptureDeltaTime, oldTimeScale;
        int oldVSync, oldTargetFrameRate;
        IInputSource oldInput;
        Camera cam;
        RenderTexture target;
        DefenseScenarioObserver observer;
        GameConfig scenarioConfig;
        string originalWaveJson;
        double[] originalMinimumSeconds;
        float[] originalLateMultipliers;

        static string OutputDirectory
        {
            get
            {
                string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "TestResults", "phase4"));
                Directory.CreateDirectory(path);
                return path;
            }
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (observer != null) observer.StopObserving();
            if (cam != null) cam.targetTexture = null;
            if (target != null)
            {
                target.Release();
                Object.Destroy(target);
                target = null;
            }
            if (saved)
            {
                Time.captureDeltaTime = oldCaptureDeltaTime;
                Time.timeScale = oldTimeScale;
                QualitySettings.vSyncCount = oldVSync;
                Application.targetFrameRate = oldTargetFrameRate;
                GameInput.Source = oldInput;
                saved = false;
            }
            if (scenarioConfig != null)
            {
                if(!string.IsNullOrEmpty(originalWaveJson)) JsonUtility.FromJsonOverwrite(originalWaveJson,scenarioConfig.wave);
                if(originalMinimumSeconds!=null&&originalLateMultipliers!=null)
                    for(int i=0;i<scenarioConfig.meteors.Length;i++)
                    { scenarioConfig.meteors[i].minimumGameSeconds=originalMinimumSeconds[i]; scenarioConfig.meteors[i].lateWeightMultiplier=originalLateMultipliers[i]; }
                scenarioConfig=null;
            }
            yield return GameSceneDecor.UnloadGameScene();
        }

        [UnityTest, Timeout(1800000)]
        public IEnumerator Legacy40SecondInterval_FirstFiveWaves_ThreePoweredTurrets_ReportActualInterceptions()
        {
#if UNITY_EDITOR
            oldCaptureDeltaTime = Time.captureDeltaTime;
            oldTimeScale = Time.timeScale;
            oldVSync = QualitySettings.vSyncCount;
            oldTargetFrameRate = Application.targetFrameRate;
            oldInput = GameInput.Source;
            saved = true;
            Time.timeScale = 1f;
            Time.captureDeltaTime = Step;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            GameInput.Source = new FakeInput();

            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            GameManager gm = GameManager.Instance;
            GameSceneDecor.PrepareScene(gm);
            Assert.IsNotNull(gm);
            Assert.IsNotNull(gm.Player);
            scenarioConfig = gm.Config; originalWaveJson=JsonUtility.ToJson(scenarioConfig.wave);
            Assert.AreEqual(600,scenarioConfig.wave.eventIntervalMin); Assert.AreEqual(1200,scenarioConfig.wave.eventIntervalMax);
            originalMinimumSeconds=new double[scenarioConfig.meteors.Length]; originalLateMultipliers=new float[scenarioConfig.meteors.Length];
            for(int i=0;i<scenarioConfig.meteors.Length;i++)
            { originalMinimumSeconds[i]=scenarioConfig.meteors[i].minimumGameSeconds; originalLateMultipliers[i]=scenarioConfig.meteors[i].lateWeightMultiplier; }
            // Same five-event stress fixture, expressed through the actual new scheduler and restored in teardown.
            scenarioConfig.wave.firstEventDelayMin=scenarioConfig.wave.firstEventDelayMax=25;
            scenarioConfig.wave.eventIntervalMin=scenarioConfig.wave.eventIntervalMax=40;
            scenarioConfig.wave.eventMeteorMin=scenarioConfig.wave.eventMeteorMax=3;
            scenarioConfig.wave.eventMeteorGrowth=1; scenarioConfig.wave.eventMeteorCap=24;
            scenarioConfig.meteors[0].minimumGameSeconds=0; scenarioConfig.meteors[1].minimumGameSeconds=65; scenarioConfig.meteors[2].minimumGameSeconds=145;
            foreach(MeteorConfig meteor in scenarioConfig.meteors) meteor.lateWeightMultiplier=1;
            Assert.AreEqual(5, gm.Asteroids.Count, "기본 Game 씬의 소행성 5개를 그대로 유지한다");
            Assert.AreEqual(0, Building.All.Count, "건물이 없는 기본 시작 상태");
            Assert.AreEqual(0, gm.Stats.MeteorsSpawned, "첫 웨이브 전에 준비한다");
            Assert.AreEqual(300f, gm.Config.turret.range, "3차 4단계 기본 사거리");
            Assert.AreEqual(684, gm.Config.economy.startingResources);
            Assert.AreEqual(2f, gm.Config.dropZone.exponent);
            gm.CursorLockEnabled = false;

            // 에셋 randomSeed=0은 그대로 둔다. 최초 웨이브 전에 RNG 하나만 사전 고정한다.
            gm.Waves.Init(gm,new System.Random(Seed));
            Assert.AreEqual(25,gm.Waves.TimeToNextWave,.0001f,"the fixed first-event fixture is applied before any event");
            int configSeed = gm.Config.wave.randomSeed;

            observer = gm.gameObject.AddComponent<DefenseScenarioObserver>();
            observer.Initialize(gm, Step, Seed);
            ConstructBase(gm, observer);
            Assert.AreEqual(3, observer.Turrets.Count);
            Assert.AreEqual(120f, gm.Power.GetGrid(observer.Turrets[0]).Production, 0.001f);
            Assert.AreEqual(36f, gm.Power.GetGrid(observer.Turrets[0]).Consumption, 0.001f);

            cam = gm.MainCamera;
            Assert.IsNotNull(cam);
            bool canRender = SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
            if (canRender)
            {
                target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                target.Create();
                Assert.IsTrue(target.IsCreated());
                cam.targetTexture = target;
                HudView hud = Object.FindFirstObjectByType<HudView>();
                if (hud != null) hud.AttachToCamera(cam);
                observer.CaptureCamera = cam;
                observer.QueueBaseView();
            }
            observer.StartObserving();

            while (observer.ElapsedSeconds < MaximumSimulatedSeconds)
            {
                // 5번째 웨이브의 마지막 자연 생성까지 기다린 뒤 6번째 웨이브만 막는다.
                if (gm.Waves.WaveNumber >= 5 && gm.Waves.PendingCount == 0) gm.Waves.Running = false;
                if (canRender && observer.HasCapture)
                {
                    DefenseScenarioObserver.Capture shot = observer.BeginCapture();
                    yield return null;
                    yield return null;
                    SaveImage(shot.Name, observer.Report);
                    observer.EndCapture();
                }
                if (gm.State == GameState.GameOver) break;
                if (gm.Waves.WaveNumber == 5 && gm.Waves.PendingCount == 0 && Meteor.Active.Count == 0) break;
                yield return null;
            }

            observer.StopObserving();
            observer.FinishReport();
            observer.Report.GraphicsDevice = SystemInfo.graphicsDeviceType.ToString();
            observer.Report.CaptureNote = canRender
                ? "실제 첫 발사/첫 격추가 생긴 경우만 P3_actual_fire/kill을 관찰 카메라로 촬영. 운석 배치 변경 없음."
                : "그래픽 장치 Null: 실제 흐름 통계만 측정, 스크린샷 없음.";
            WriteReport(observer.Report);

            Assert.Less(observer.ElapsedSeconds, MaximumSimulatedSeconds, "650초 상한 전에 종결 또는 실제 게임오버");
            if (gm.State != GameState.GameOver)
            {
                Assert.AreEqual(5, gm.Waves.WaveNumber);
                Assert.AreEqual(25, gm.Stats.MeteorsSpawned);
            }
            Assert.AreEqual(gm.Stats.MeteorsSpawned, observer.Report.Meteors.Length, "자연 생성한 모든 운석을 추적했다");
            Assert.AreEqual(gm.Stats.MeteorsSpawned, observer.Report.ShotDown + observer.Report.PlanetImpacts + observer.Report.AsteroidImpacts
                + observer.Report.Absorbed + observer.Report.Unresolved, "생성 = 모든 종결 종류 + 미결");
            Assert.AreEqual(configSeed, gm.Config.wave.randomSeed, "설정 에셋의 시드는 바꾸지 않았다");
            Assert.AreEqual(gm.Stats.MeteorsShotDown, observer.Report.ShotDown);
            Assert.AreEqual(gm.Stats.MeteorImpacts, observer.Report.PlanetImpacts);
            Assert.AreEqual(gm.Stats.AsteroidImpacts, observer.Report.AsteroidImpacts);
            // 요격률은 밸런스 관찰값이다. 30% 미만이어도 수치를 바꾸거나 검증 실패로 숨기지 않는다.
#else
            yield break;
#endif
        }

        static void ConstructBase(GameManager gm, DefenseScenarioObserver probe)
        {
            BuildingKind[] kinds =
            {
                BuildingKind.Extractor, BuildingKind.Extractor, BuildingKind.Extractor, BuildingKind.Extractor,
                BuildingKind.Turret, BuildingKind.Turret, BuildingKind.Turret, BuildingKind.WirePoleMk2,
            };
            Vector2[] offsets =
            {
                new Vector2(-18f, -12f), new Vector2(18f, -12f), new Vector2(-18f, 12f), new Vector2(18f, 12f),
                new Vector2(-10f, 24f), new Vector2(0f, 24f), new Vector2(10f, 24f), new Vector2(0f, 12f),
            };
            var placements = new Placement[kinds.Length];
            var anchors = new Vector3[kinds.Length];
            var buildings = new Building[kinds.Length];
            Transform player = gm.Player.transform;
            ResourceCost constructionCost = ResourceCost.Zero; int wireCost = 0;
            for (int i = 0; i < kinds.Length; i++)
            {
                Vector3 dir = GameSceneDecor.Offset(gm.Planet,
                    GameSceneDecor.Offset(gm.Planet, player.up, offsets[i].y, player.forward), offsets[i].x, player.right);
                Vector3 point = gm.Planet.Center + dir * gm.Planet.Radius;
                placements[i] = gm.Buildings.EvaluateAt(gm.Planet, point, player.forward, player.position, kinds[i]);
                Assert.That(placements[i].Result, Is.EqualTo(PlaceResult.Ok).Or.EqualTo(PlaceResult.NotEnoughResources), "기본 스폰 30m 안 정상 건설 위치 " + i);
                GameObject prefab = gm.Buildings.PrefabOf(kinds[i]);
                Assert.IsNotNull(prefab);
                Vector3 localAnchor = prefab.transform.InverseTransformPoint(prefab.GetComponent<Building>().WireAnchorPosition);
                anchors[i] = placements[i].Point + placements[i].Rotation * localAnchor;
                constructionCost += gm.Buildings.CostOf(kinds[i]);
            }
            for (int i = 0; i < 7; i++) wireCost += gm.Wiring.CostOf(WireMath.Length(DVec3.From(anchors[i]), DVec3.From(anchors[7])));
            ResourceCost initial = gm.Wallet.Balance;
            ResourceCost totalCost = constructionCost + new ResourceCost(wireCost, 0);
            ResourceCost grant = (totalCost - initial).NonNegative();
            Assert.AreEqual(new ResourceCost(1944, 3797), totalCost);
            Assert.AreEqual(new ResourceCost(1694, 3363), grant);
            Assert.AreEqual(5741, totalCost.Total, "같은 배치에 실측 배수217/20을 각 비용마다 한 번 적용");
            Assert.AreEqual(5057, grant.Total, "시작684에서 정상 건설 준비금의 정확한 부족분만 지급");
            // 일반 건설 API로 자금 부족 거부를 실제 확인한 뒤 비교용 준비금만 지급한다.
            ResourceCost spentWithoutGrant = ResourceCost.Zero;
            for (int i = 0; i < kinds.Length; i++)
            {
                Placement unpaid = gm.Buildings.EvaluateAt(gm.Planet, placements[i].Point, player.forward, player.position, kinds[i]);
                if (unpaid.Result == PlaceResult.NotEnoughResources)
                {
                    int before = gm.Wallet.Amount;
                    Assert.IsNull(gm.Buildings.Place(kinds[i], unpaid));
                    Assert.AreEqual(before, gm.Wallet.Amount);
                    break;
                }
                Assert.AreEqual(PlaceResult.Ok, unpaid.Result);
                Building built = gm.Buildings.Place(kinds[i], unpaid);
                Assert.IsNotNull(built);
                buildings[i] = built;
                spentWithoutGrant += gm.Buildings.CostOf(kinds[i]);
            }
            Assert.AreEqual(initial - spentWithoutGrant, gm.Wallet.Balance);
            Assert.Less(spentWithoutGrant.Total, constructionCost.Total, "무보조로 전체 배치를 완성할 수 없음");
            for (int i = 0; i < buildings.Length; i++) if (buildings[i] != null) Object.DestroyImmediate(buildings[i].gameObject);
            TestWorld.Fund(gm.Wallet, spentWithoutGrant.Wood, spentWithoutGrant.Ore); // 비교 시작 상태 복원. 준비금 없는 시험 결과를 성공으로 표현하지 않는다.
            Metric.Log($"4차 동일배치 건설 가능 여부: 필요{totalCost}, 초기{initial}, 부족{grant}. 무보조 시 거부 확인. 아래 요격률 비교에만 +{grant} 사용.");
            TestWorld.Fund(gm.Wallet, grant.Wood, grant.Ore);
            for (int i = 0; i < kinds.Length; i++)
            {
                Placement current = gm.Buildings.EvaluateAt(gm.Planet, placements[i].Point, player.forward, player.position, kinds[i]);
                Assert.AreEqual(PlaceResult.Ok, current.Result, "실제 설치 시 점유/거리/자원 검사 " + i);
                buildings[i] = gm.Buildings.Place(kinds[i], current);
                Assert.IsNotNull(buildings[i]);
                if (buildings[i] is Turret turret) probe.AddTurret(turret);
            }
            int actualWireCost = 0;
            for (int i = 0; i < 7; i++)
            {
                int before = gm.Wallet.Amount;
                Assert.IsTrue(gm.Wiring.TryConnect(buildings[i], buildings[7], out WireCheck check), check.ToString());
                actualWireCost += before - gm.Wallet.Amount;
            }
            Assert.AreEqual(wireCost, actualWireCost, "소켓으로 미리 산정한 전선비와 실제 지출이 같다");
            Assert.AreEqual(initial + grant - constructionCost - new ResourceCost(actualWireCost, 0), gm.Wallet.Balance);
            probe.Report.InitialWood = initial.Wood; probe.Report.InitialOre = initial.Ore;
            probe.Report.BuildWood = constructionCost.Wood; probe.Report.BuildOre = constructionCost.Ore;
            probe.Report.GrantWood = grant.Wood; probe.Report.GrantOre = grant.Ore;
            probe.Report.InitialResources = initial.Total;
            probe.Report.BuildCost = constructionCost.Total;
            probe.Report.WireCost = actualWireCost;
            probe.Report.PreparationGrant = grant.Total;
            probe.Report.BaseDescription = "스폰30m 내 포탑3(앞24m/좌우-10,0,10m), 추출기1단Lv.1 4(좌우±18m/앞뒤±12m), Mk2기둥1(앞12m), 전선7. 초기생산120/소비36. 행성피해에 따른 출력감소 유지.";
        }

        void SaveImage(string name, DefenseScenarioReport report)
        {
            RenderTexture previous = RenderTexture.active;
            Texture2D pixels = null;
            try
            {
                RenderTexture.active = target;
                pixels = new Texture2D(Width, Height, TextureFormat.RGB24, false, false);
                pixels.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                pixels.Apply();
                string path = Path.Combine(OutputDirectory, name + ".png");
                File.WriteAllBytes(path, pixels.EncodeToPNG());
                report.ScreenshotPaths.Add(path);
                Metric.Log("기본5웨이브 실제 장면: " + path);
            }
            finally
            {
                RenderTexture.active = previous;
                if (pixels != null) Object.Destroy(pixels);
            }
        }

        static void WriteReport(DefenseScenarioReport report)
        {
            string jsonPath = Path.Combine(OutputDirectory, "default-five-waves.json");
            File.WriteAllText(jsonPath, JsonUtility.ToJson(report, true), Encoding.UTF8);
            var text = new StringBuilder();
            text.AppendLine("# 4차 기본 Game 씬 첫 5웨이브 — 동일 배치 비교(400자원만으로 건설 불가)");
            text.AppendLine("시드 20261028은 실행 전에 정한 단일 표본이다. 재추첨/운석 수동배치/웨이브·피해·낙하속도 변경 없음. 실제 Update 60Hz.");
            text.AppendLine(report.BaseDescription);
            text.AppendLine($"자원: 초기 나무{report.InitialWood}/광석{report.InitialOre}, 준비금 나무{report.GrantWood}/광석{report.GrantOre}, 건설 나무{report.BuildWood}/광석{report.BuildOre}, 전선 나무{report.WireCost}.");
            text.AppendLine($"게임시간 {F(report.GameSeconds)}초 / 관찰시간 {F(report.ObservedSeconds)}초, 게임오버 {report.GameOver}, 행성생명력 {F(report.PlanetLife)}, 파괴건물 {report.BuildingsDestroyed}.");
            text.AppendLine();
            text.AppendLine("| 웨이브 | 운석 | 실제300m진입 | 탐지된진입 | 요격 | 행성충돌 | 소행성충돌 | 미결 | 요격률 |");
            text.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|");
            foreach (DefenseWaveRecord w in report.Waves)
            {
                text.AppendLine($"| {w.Wave} | {w.Spawned} | {w.EnteredRange} | {w.DetectedInRange} | {w.ShotDown} | {w.PlanetImpacts} | {w.AsteroidImpacts} | {w.Unresolved} | {F(w.InterceptionPercent)}% |");
            }
            text.AppendLine();
            text.AppendLine($"전체 요격률 {F(report.InterceptionPercent)}%, 사거리 진입 운석 중 요격률 {F(report.InRangeInterceptionPercent)}%.");
            text.AppendLine($"낙하 예상지점 기준 지표반경60m 안 {report.LandingWithin60m} / 300m 안 {report.LandingWithin300m}; 실제300m 공중 사거리 진입 {report.EnteredRange}. 이 지표반경 수치는 옛60m 사거리 재실행 결과가 아니다.");
            text.AppendLine($"실제 발사 {report.ShotsFired}발, 사거리 안 미탐지 누적 {F(report.UndetectedInRangeSeconds)}초, 선택 후 조준오차 초과 누적 {F(report.AimBlockedSeconds)} 포탑·초, 전력0 누적 {F(report.NoPowerSeconds)} 포탑·초.");
            text.AppendLine($"생존 포탑 효율 최소 {F(report.MinimumPowerEfficiency * 100.0)}%, 사거리 진입 운석 체류시간 평균 {F(report.MeanInRangeSeconds)}초. 크기별 필요 명중수는 기본 소형5/중형24/대형80(피해5). 회전속도 {F(report.TurnSpeed)}°/s.");
            if (report.InterceptionPercent < 30.0)
            {
                text.AppendLine("요격률30% 미만: 개별 JSON의 낙하거리/최소총구거리/사거리 체류/탐지/선택/조준대기/피해를 근거로 분포와 교전기회를 우선 비교한다. 포탑 피해·속도·웨이브 수치는 유지하고 낙하구역 확대 지수를2로 변경했다.");
                text.AppendLine($"관찰값: 사거리 미진입 {report.Meteors.Length - report.EnteredRange}/{report.Meteors.Length}, 사거리 진입 후 미요격 {report.EnteredRange - report.ShotDown}/{report.EnteredRange}. 개선 후보는 기지 주변 낙하 분포 유지시간, 방어 배치 범위, 회전/피해 조정이며 이 실행에서는 적용하지 않았다.");
            }
            text.AppendLine(report.CaptureNote);
            foreach (string path in report.ScreenshotPaths) text.AppendLine("- " + path);
            string markdownPath = Path.Combine(OutputDirectory, "default-five-waves.md");
            File.WriteAllText(markdownPath, text.ToString(), Encoding.UTF8);
            Metric.Log(text.ToString());
            Metric.Log("기본5웨이브 개별 운석 기록: " + jsonPath);
        }

        static string F(double number) => number.ToString("F2", CultureInfo.InvariantCulture);
    }

    [Serializable]
    public sealed class DefenseScenarioReport
    {
        public int Seed, InitialResources, PreparationGrant, BuildCost, WireCost;
        public int InitialWood, InitialOre, BuildWood, BuildOre, GrantWood, GrantOre;
        public float TurretRange, TurnSpeed, FirstWaveDelay, WaveInterval, SpawnAltitude, BaseDetectionAltitude;
        public string BaseDescription, CaptureNote, GraphicsDevice;
        public bool GameOver;
        public double GameSeconds, ObservedSeconds;
        public float PlanetLife, MinimumPowerEfficiency = 1f;
        public int BuildingsDestroyed, EnteredRange, ShotDown, PlanetImpacts, AsteroidImpacts, Absorbed, Unresolved, ShotsFired;
        public int LandingWithin60m, LandingWithin300m;
        public double InterceptionPercent, InRangeInterceptionPercent, MeanInRangeSeconds;
        public double UndetectedInRangeSeconds, AimBlockedSeconds, NoPowerSeconds;
        public DefenseWaveRecord[] Waves;
        public DefenseMeteorRecord[] Meteors;
        public List<string> ScreenshotPaths = new List<string>();
    }

    [Serializable]
    public sealed class DefenseWaveRecord
    {
        public int Wave, Spawned, EnteredRange, DetectedInRange, ShotDown, PlanetImpacts, AsteroidImpacts, Absorbed, Unresolved;
        public double StartGameSeconds, DropRadius, InterceptionPercent;
    }

    [Serializable]
    public sealed class DefenseMeteorRecord
    {
        public int Id, Wave, ShotsReceived;
        public string Size, Outcome = "unresolved";
        public bool EnteredRange, DetectedInRange;
        public float InitialHealth, LastHealth, DamageTaken;
        public double BornGameSeconds, EndGameSeconds, LandingDistanceFromSpawn, LandingDistanceFromTurrets;
        public double MinimumTurretDistance = double.MaxValue, FirstEntryGameSeconds = -1, SecondsToImpactAtEntry = -1;
        public double InRangeSeconds, UndetectedInRangeSeconds, SelectedTurretSeconds, AimBlockedSeconds, EffectiveFiringSeconds;
        [NonSerialized] public Meteor Live;
    }

    /// <summary>운석/탐지 뒤·방어시설 앞(Update 순서6)에서 거리, LateUpdate에서 발사를 관찰한다. 캡처 중에도 매 프레임 기록한다.</summary>
    [DefaultExecutionOrder(6)]
    public sealed class DefenseScenarioObserver : MonoBehaviour
    {
        public sealed class Capture
        {
            public string Name;
            public Vector3 Point;
            public Turret Turret;
        }

        public readonly List<Turret> Turrets = new List<Turret>();
        public DefenseScenarioReport Report { get; private set; }
        public Camera CaptureCamera;
        readonly List<Vector3> turretLocalDirections = new List<Vector3>();
        readonly List<int> previousShots = new List<int>();
        readonly List<DefenseMeteorRecord> records = new List<DefenseMeteorRecord>();
        readonly Dictionary<int, DefenseMeteorRecord> byId = new Dictionary<int, DefenseMeteorRecord>();
        readonly Queue<Capture> captures = new Queue<Capture>();
        GameManager gm;
        float step;
        int startFrame, lastShotFrame = -1;
        bool observing, capturedFire, capturedKill;
        Capture currentCapture;

        public double ElapsedSeconds => (Time.frameCount - startFrame) * (double)step;
        public bool HasCapture => captures.Count > 0;

        public void Initialize(GameManager manager, float fixedStep, int seed)
        {
            gm = manager;
            step = fixedStep;
            startFrame = Time.frameCount;
            Report = new DefenseScenarioReport
            {
                Seed = seed, TurretRange = gm.Config.turret.range, TurnSpeed = gm.Config.turret.turnSpeedDeg,
                FirstWaveDelay = gm.Config.wave.firstEventDelayMin, WaveInterval = gm.Config.wave.eventIntervalMin,
                SpawnAltitude = gm.Config.wave.spawnAltitude, BaseDetectionAltitude = gm.Config.detection.baseAltitude,
                Waves = new DefenseWaveRecord[5],
            };
            for (int i = 0; i < Report.Waves.Length; i++) Report.Waves[i] = new DefenseWaveRecord { Wave = i + 1 };
        }

        public void AddTurret(Turret turret)
        {
            Turrets.Add(turret);
            previousShots.Add(turret.ShotsFired);
            turretLocalDirections.Add(gm.Planet.transform.InverseTransformDirection(turret.transform.position - gm.Planet.Center).normalized);
        }

        public void StartObserving()
        {
            observing = true;
            Meteor.Ended += OnMeteorEnded;
        }

        public void StopObserving()
        {
            observing = false;
            Meteor.Ended -= OnMeteorEnded;
        }

        void OnDestroy() => StopObserving();

        public void QueueBaseView()
        {
            captures.Enqueue(new Capture { Name = "P3_actual_base", Point = Turrets[1].transform.position, Turret = Turrets[1] });
        }

        public Capture BeginCapture() => currentCapture = captures.Dequeue();
        public void EndCapture() => currentCapture = null;

        DefenseMeteorRecord Register(Meteor meteor)
        {
            int id = meteor.GetInstanceID();
            if (byId.TryGetValue(id, out DefenseMeteorRecord record)) return record;
            int wave = Mathf.Clamp(gm.Waves.WaveNumber, 1, 5);
            record = new DefenseMeteorRecord
            {
                Id = id, Wave = wave, Size = meteor.Size.ToString(), Live = meteor,
                InitialHealth = meteor.Settings.health, LastHealth = meteor.Health, BornGameSeconds = gm.PlayTime,
                LandingDistanceFromSpawn = gm.DropZone.ArcFromCenter(meteor.ImpactLocalDirection),
                LandingDistanceFromTurrets = double.MaxValue,
            };
            for (int i = 0; i < turretLocalDirections.Count; i++)
            {
                double distance = DropZoneMath.AngleRad(turretLocalDirections[i], meteor.ImpactLocalDirection) * gm.Planet.Radius;
                record.LandingDistanceFromTurrets = Math.Min(record.LandingDistanceFromTurrets, distance);
            }
            byId.Add(id, record);
            records.Add(record);
            return record;
        }

        void Update()
        {
            if (!observing || gm == null) return;
            if (gm.Waves.WaveNumber >= 1 && gm.Waves.WaveNumber <= 5)
            {
                DefenseWaveRecord wave = Report.Waves[gm.Waves.WaveNumber - 1];
                if (wave.StartGameSeconds == 0.0)
                {
                    wave.StartGameSeconds = gm.PlayTime;
                    wave.DropRadius = gm.DropZone.Radius;
                }
            }
            for (int i = 0; i < Meteor.Active.Count; i++)
            {
                Meteor meteor = Meteor.Active[i];
                if (meteor != null && meteor.IsAlive) ObserveMeteor(Register(meteor), meteor, step);
            }
        }

        void ObserveShots()
        {
            if (lastShotFrame == Time.frameCount) return;
            lastShotFrame = Time.frameCount;
            for (int i = 0; i < Turrets.Count; i++)
            {
                Turret turret = Turrets[i];
                if (turret == null || turret.IsDestroyed) continue;
                Report.MinimumPowerEfficiency = Mathf.Min(Report.MinimumPowerEfficiency, turret.Efficiency);
                if (turret.Efficiency <= 0f) Report.NoPowerSeconds += step;
                int shots = turret.ShotsFired - previousShots[i];
                previousShots[i] = turret.ShotsFired;
                Report.ShotsFired += shots;
                if (turret.Target != null)
                {
                    DefenseMeteorRecord record = Register(turret.Target);
                    record.ShotsReceived += shots;
                    record.SelectedTurretSeconds += step;
                    record.LastHealth = turret.Target.Health;
                    record.DamageTaken = record.InitialHealth - record.LastHealth;
                    if (turret.AimError > gm.Config.turret.aimToleranceDeg)
                    {
                        record.AimBlockedSeconds += step;
                        Report.AimBlockedSeconds += step;
                    }
                    if (shots > 0 && !capturedFire)
                    {
                        capturedFire = true;
                        captures.Enqueue(new Capture { Name = "P3_actual_fire", Point = turret.Target.transform.position, Turret = turret });
                    }
                }
            }
        }

        void ObserveMeteor(DefenseMeteorRecord record, Meteor meteor, float dt)
        {
            bool inRange = false;
            for (int i = 0; i < Turrets.Count; i++)
            {
                Turret turret = Turrets[i];
                if (turret == null || turret.IsDestroyed) continue;
                double distance = Vector3.Distance(turret.MuzzleWorldPosition, meteor.transform.position);
                record.MinimumTurretDistance = Math.Min(record.MinimumTurretDistance, distance);
                bool near = distance <= gm.Config.turret.range;
                if (near)
                {
                    inRange = true;
                    record.EffectiveFiringSeconds += dt * turret.Efficiency;
                }
            }
            if (inRange && dt > 0f)
            {
                if (!record.EnteredRange)
                {
                    record.EnteredRange = true;
                    record.FirstEntryGameSeconds = gm.PlayTime;
                    record.SecondsToImpactAtEntry = meteor.IsAlive ? meteor.SecondsToImpact : 0f;
                }
                record.InRangeSeconds += dt;
                if (meteor.IsDetected) record.DetectedInRange = true;
                else record.UndetectedInRangeSeconds += dt;
            }
            record.LastHealth = meteor.Health;
            record.DamageTaken = record.InitialHealth - meteor.Health;
        }

        void OnMeteorEnded(MeteorEnd ending)
        {
            if (!observing) return;
            Meteor meteor = ending.Meteor;
            DefenseMeteorRecord record = Register(meteor);
            ObserveMeteor(record, meteor, 0f); // 종료 프레임의 거리/체력도 빠뜨리지 않는다.
            record.EndGameSeconds = gm.PlayTime;
            record.Outcome = ending.Impacted ? "planet-impact" : ending.AsteroidImpact ? "asteroid-impact" : ending.Absorbed ? "absorbed" : "shot-down";
            if (record.Outcome == "shot-down" && !capturedKill)
            {
                capturedKill = true;
                Turret nearest = null;
                float best = float.MaxValue;
                for (int i = 0; i < Turrets.Count; i++)
                {
                    Turret turret = Turrets[i];
                    if (turret == null || turret.IsDestroyed) continue;
                    float distance = (turret.transform.position - meteor.transform.position).sqrMagnitude;
                    if (distance < best) { nearest = turret; best = distance; }
                }
                captures.Enqueue(new Capture { Name = "P3_actual_kill", Point = meteor.transform.position, Turret = nearest });
            }
        }

        void LateUpdate()
        {
            if (observing && gm != null) ObserveShots();
            if (CaptureCamera == null || currentCapture == null || currentCapture.Turret == null) return;
            Vector3 origin = currentCapture.Turret.MuzzleWorldPosition;
            Vector3 point = currentCapture.Point;
            Vector3 up = currentCapture.Turret.transform.up;
            Vector3 along = point - origin;
            Vector3 side = Vector3.Cross(up, along).normalized;
            if (side.sqrMagnitude < 0.01f) side = currentCapture.Turret.transform.right;
            Vector3 center = (origin + point) * 0.5f;
            float distance = Mathf.Max(24f, along.magnitude * 0.85f);
            Vector3 view = (side + up * 0.35f).normalized;
            Vector3 position = center + view * distance;
            CaptureCamera.fieldOfView = 70f;
            CaptureCamera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(center - position, up));
        }

        public void FinishReport()
        {
            // 테스트 코루틴은 Update 뒤·LateUpdate 앞에서 끝날 수도 있으므로 마지막 프레임의 발사를 한 번 더 수집한다.
            ObserveShots();
            Report.GameOver = gm.State == GameState.GameOver;
            Report.GameSeconds = gm.PlayTime;
            Report.ObservedSeconds = ElapsedSeconds;
            Report.PlanetLife = gm.Planet.Life;
            Report.BuildingsDestroyed = gm.Stats.BuildingsDestroyed;
            Report.Meteors = records.ToArray();
            foreach (DefenseMeteorRecord record in records)
            {
                DefenseWaveRecord wave = Report.Waves[record.Wave - 1];
                wave.Spawned++;
                if (record.EnteredRange) { wave.EnteredRange++; Report.EnteredRange++; }
                if (record.DetectedInRange) wave.DetectedInRange++;
                if (record.LandingDistanceFromTurrets <= 60.0) Report.LandingWithin60m++;
                if (record.LandingDistanceFromTurrets <= 300.0) Report.LandingWithin300m++;
                Report.UndetectedInRangeSeconds += record.UndetectedInRangeSeconds;
                Report.MeanInRangeSeconds += record.InRangeSeconds;
                switch (record.Outcome)
                {
                    case "shot-down": wave.ShotDown++; Report.ShotDown++; break;
                    case "planet-impact": wave.PlanetImpacts++; Report.PlanetImpacts++; break;
                    case "asteroid-impact": wave.AsteroidImpacts++; Report.AsteroidImpacts++; break;
                    case "absorbed": wave.Absorbed++; Report.Absorbed++; break;
                    default: wave.Unresolved++; Report.Unresolved++; break;
                }
            }
            foreach (DefenseWaveRecord wave in Report.Waves) wave.InterceptionPercent = wave.Spawned > 0 ? 100.0 * wave.ShotDown / wave.Spawned : 0.0;
            Report.InterceptionPercent = records.Count > 0 ? 100.0 * Report.ShotDown / records.Count : 0.0;
            Report.InRangeInterceptionPercent = Report.EnteredRange > 0 ? 100.0 * Report.ShotDown / Report.EnteredRange : 0.0;
            Report.MeanInRangeSeconds = Report.EnteredRange > 0 ? Report.MeanInRangeSeconds / Report.EnteredRange : 0.0;
        }
    }
}
