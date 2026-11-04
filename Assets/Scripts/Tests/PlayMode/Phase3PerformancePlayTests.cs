using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 3차5단계: 같은 Unity 실행/세계에서 기존 갱신 경로를 복원한 baseline과 개선 경로를 AB/BA/AB로 비교한다.
    /// baseline은 이전 커밋의 독립 실행이 아니다: PowerNetwork의 기존 프레임 gate와 HUD 조준 문자열 캐시 우회를 사용한다.
    /// 게임 규칙/설정은 그대로 두고, 시험의 시뮬레이션 dt만1/120초로 고정한다. 프레임 시간은 Stopwatch 벽시계(캡처 dt가 아님),
    /// GC는 ProfilerRecorder의 GC Allocated In Frame. 기본/부하/비행의 모든 회차를 이 한 UnityTest에서 실행한다.
    /// </summary>
    public class Phase3PerformancePlayTests
    {
        const int Width = 1280, Height = 720, Warmup = 90, Samples = 360, Pairs = 3, Seed = 20240131;
        const float SimulationDt = 1f / 120f;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        [Serializable]
        public sealed class Run
        {
            public string World, Mode;
            public int Pair, Order, Frames, Buildings, Meteors, MinBuildings, MaxBuildings, MinMeteors, MaxMeteors, MinDetected, MaxDetected;
            public double FrameMeanMs, FrameP95Ms, GcBytesPerFrame, MainThreadMs, ScriptUpdateMs, ScriptLateUpdateMs;
            public int PowerSolves, TargetRebuilds, TargetMissFrames, FlightLostFrames, GcCollections;
            public Vector3 CameraStart, CameraEnd, ShipStart, ShipEnd, MeteorStart, MeteorEnd;
            public Quaternion CameraRotationStart, CameraRotationEnd;
            public float ShipSpeedEnd;
        }

        [Serializable]
        public sealed class Report
        {
            public string UnityVersion, Device, Processor, GeneratedUtc;
            public string Baseline = "재현 baseline: 수정 후 코드에서 LegacyRefreshPerFrame/LegacyTargetRefresh로 기존 프레임 gate/문자열 생성 경로를 복원. 이전 커밋 독립 실행 수치가 아님.";
            public string Method = "동일 Unity 실행, 각 세계 AB/BA/AB 3쌍, 90 warmup+360 samples, 1280x720 RT, vSync0, targetFPS-1, simulation dt1/120, 프레임=Stopwatch 벽시계, GC=ProfilerRecorder GC Allocated In Frame(에디터/테스트러너 포함)";
            public string Fixture = "기본: Game씬 건물0/운석0. 부하: PerfCluster.Rows50 9m 격자(직접 배치), 전방3단Lv.1추출기를실제Raycast조준하여정보패널표시, 운석70개 고도2000~2200m+30개3800~5300m, seed20240131; 탐지는 유지하되 사거리 밖에서100개를 보존. 비행: 건조소1/우주선1 실제 탑승, W+R 입력, 기본 보조/3인칭. 웨이브 타이머는 세 조건 모두 정지.";
            public double GcControlOff, GcControlOn, GcControlDelta;
            public List<Run> Runs = new List<Run>();
        }

        sealed class Context
        {
            public int Kind;
            public GameManager Gm;
            public Camera Cam;
            public HudView Hud;
            public PlayerController Player;
            public PlayerCameraRig Rig;
            public PlayerInteractor Interactor;
            public RenderTexture Rt;
            public PerfCounters Counters;
            public PerfCluster Cluster;
            public PerfMeteors Meteors;
            public Building Aimed;
            public Spaceship Ship;
            public FakeInput Input;
            public Vector3 SpawnUp, SpawnForward, SpawnRight, SpawnLocal, MeteorCenter;
            public Quaternion[] MeteorRotations;
            public double Spin;
            public int ExpectedBuildings, ExpectedMeteors;
        }

        Context ctx;
        bool settingsSaved;
        int savedVSync, savedTargetFps;
        float savedCaptureDelta, savedTimeScale;
        IInputSource savedInput;
        UnityEngine.Random.State savedRandom;
        Report report;

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            ReleaseContext();
            if (settingsSaved)
            {
                QualitySettings.vSyncCount = savedVSync;
                Application.targetFrameRate = savedTargetFps;
                Time.captureDeltaTime = savedCaptureDelta;
                Time.timeScale = savedTimeScale;
                GameInput.Source = savedInput;
                UnityEngine.Random.state = savedRandom;
                settingsSaved = false;
            }
            yield return GameSceneDecor.UnloadGameScene();
        }

        void ReleaseContext()
        {
            if (ctx == null) return;
            if (ctx.Gm != null) ctx.Gm.Power.LegacyRefreshPerFrame = false;
            if (ctx.Hud != null) ctx.Hud.LegacyTargetRefresh = false;
            if (ctx.Cam != null) ctx.Cam.targetTexture = null;
            if (ctx.Rt != null) { ctx.Rt.Release(); Object.Destroy(ctx.Rt); }
            ctx.Counters?.Dispose();
            ctx = null;
        }

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator SameExecution_Base_Load50And100_AndPilotedFlight_LegacyVersusCached()
        {
#if UNITY_EDITOR
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("실제 그래픽 프레임/GC 비교는 그래픽 모드에서 실행");
            savedVSync = QualitySettings.vSyncCount;
            savedTargetFps = Application.targetFrameRate;
            savedCaptureDelta = Time.captureDeltaTime;
            savedTimeScale = Time.timeScale;
            savedInput = GameInput.Source;
            savedRandom = UnityEngine.Random.state;
            settingsSaved = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Time.captureDeltaTime = SimulationDt;
            Time.timeScale = 1f;
            report = new Report
            {
                UnityVersion = Application.unityVersion,
                Device = SystemInfo.graphicsDeviceName,
                Processor = SystemInfo.processorType,
                GeneratedUtc = DateTime.UtcNow.ToString("O", Inv),
            };
            for (int world = 0; world < 3; world++)
            {
                ReleaseContext();
                yield return Setup(world);
                if (world == 0) yield return ValidateGcRecorder();
                for (int pair = 0; pair < Pairs; pair++)
                {
                    Run first = null, second = null;
                    for (int order = 0; order < 2; order++)
                    {
                        bool legacy = pair % 2 == 0 ? order == 0 : order == 1;
                        var result = new Run { World = WorldName(world), Mode = legacy ? "legacy_reconstructed" : "cached", Pair = pair + 1, Order = order + 1 };
                        yield return Measure(legacy, result);
                        report.Runs.Add(result);
                        if (order == 0) first = result; else second = result;
                    }
                    AssertSameTrajectory(first, second, world);
                    SaveReport(); // 측정이 끝난 회차만 저장한다. 다음 회차의 warmup이 파일/로그 비용을 버린다.
                }
            }
            Assert.AreEqual(3 * Pairs * 2, report.Runs.Count);
            LogSummary();
            SaveReport();
#else
            yield break;
#endif
        }

#if UNITY_EDITOR
        IEnumerator Setup(int kind)
        {
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;
            var c = new Context { Kind = kind };
            ctx = c;
            c.Gm = GameManager.Instance;
            GameSceneDecor.PrepareScene(c.Gm);
            Assert.IsNotNull(c.Gm);
            Assert.AreEqual(5, c.Gm.Asteroids.Count);
            c.Gm.CursorLockEnabled = false;
            c.Gm.Waves.Running = false;
            c.Cam = c.Gm.MainCamera;
            c.Player = c.Gm.Player;
            c.Rig = c.Player.GetComponent<PlayerCameraRig>();
            c.Interactor = c.Player.GetComponent<PlayerInteractor>();
            c.Hud = Object.FindFirstObjectByType<HudView>();
            Assert.IsNotNull(c.Hud);
            c.Hud.AttachToCamera(c.Cam);
            c.Input = new FakeInput();
            GameInput.Source = c.Input;
            c.SpawnUp = c.Player.transform.up;
            c.SpawnForward = c.Player.transform.forward;
            c.SpawnRight = c.Player.transform.right;
            c.SpawnLocal = c.Gm.Planet.transform.InverseTransformDirection(c.SpawnUp);
            c.Spin = c.Gm.Planet.SpinDegrees;
            c.MeteorCenter = c.Gm.Planet.transform.InverseTransformDirection(PerfGeometry.Offset(c.Gm.Planet, c.SpawnUp, 900f, c.SpawnForward));
            c.Rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            c.Rt.Create();
            c.Cam.targetTexture = c.Rt;
            Assert.IsTrue(c.Gm.Planet.Surface.Streaming);
            UnityEngine.Random.InitState(Seed);
            if (kind == 1)
            {
                c.Cluster = PerfCluster.Build(c.Gm, c.Gm.Planet, c.SpawnUp, c.SpawnForward, c.SpawnRight, 9f, 30f, PerfCluster.Rows50);
                c.Meteors = PerfMeteors.Spawn(c.Gm, 70, 30);
                c.MeteorRotations = new Quaternion[c.Meteors.Items.Count];
                for (int i = 0; i < c.MeteorRotations.Length; i++) c.MeteorRotations[i] = c.Meteors.Items[i].transform.rotation;
                // 9m격자의 3단 Lv.1 추출기는 폭24m라 이웃 레이저를 가린다. 가리는 바로 그 전방 추출기(첫 줄col5)를 실제로 조준한다.
                c.Aimed = c.Cluster.Buildings[5];
                Assert.IsInstanceOf<Extractor>(c.Aimed);
                Assert.AreEqual(3, ((Extractor)c.Aimed).Tier);
                Assert.AreEqual(1, ((Extractor)c.Aimed).Level);
                c.ExpectedBuildings = 50;
                c.ExpectedMeteors = 100;
            }
            else if (kind == 2)
            {
                Vector3 padDir = PerfGeometry.Offset(c.Gm.Planet, c.SpawnUp, 40f, c.SpawnForward);
                LaunchPad pad = GameSceneDecor.Spawn<LaunchPad>(c.Gm, c.Gm.Catalog.launchPadPrefab, padDir);
                if (!c.Gm.Wallet.CanAfford(c.Gm.Ships.BuildCost)) TestWorld.Fund(c.Gm.Wallet, c.Gm.Ships.BuildCost.Wood, c.Gm.Ships.BuildCost.Ore);
                Assert.IsTrue(c.Gm.Ships.UseShipyard(pad, c.Player));
                c.Ship = c.Gm.Ships.Ship;
                Assert.IsNotNull(c.Ship);
                c.Player.PlaceOnSurface(c.Gm.Planet, c.Ship.BoardSocket.position - c.Gm.Planet.Center);
                Assert.IsTrue(c.Gm.Ships.Board(c.Player));
                c.ExpectedBuildings = 1;
            }
            c.Counters = new PerfCounters();
            ResetState();
            yield return null;
            yield return null;
            if (c.Ship != null)
            {
                // 건조 직후만 펼쳐져 있던 다리를 측정 밖에서 완전히 접는다.
                // 이후 BeginFlight는 접힌 상태를 유지하므로 첫 legacy와 나머지 회차의 렌더/애니메이션 부하가 같다.
                int settleFrames = Mathf.CeilToInt(c.Gm.Config.spaceship.gearFoldSeconds / SimulationDt) + 2;
                for (int i = 0; i < settleFrames; i++) yield return null;
                Assert.LessOrEqual(c.Ship.GearDeploy, 0.001f);
            }
        }

        void ResetState()
        {
            Context c = ctx;
            Planet planet = c.Gm.Planet;
            c.Gm.SetPlayTime(0d);
            planet.Rotate((float)(c.Spin - planet.SpinDegrees));
            foreach (Asteroid asteroid in c.Gm.Asteroids) { asteroid.UpdateOrbit(); asteroid.UpdateOrbit(); }
            c.Gm.Toast(string.Empty);
            if (c.Meteors != null)
            {
                c.Meteors.Reseed(c.Gm, c.MeteorCenter, 500f, Seed);
                for (int i = 0; i < c.Meteors.Items.Count; i++)
                {
                    Meteor meteor = c.Meteors.Items[i];
                    if (i < 70)
                    {
                        float original = Vector3.Distance(meteor.transform.position, planet.Center) - planet.Radius;
                        float altitude = Mathf.Lerp(2000f, 2200f, Mathf.InverseLerp(PerfMeteors.DetectedAltitudeMin, PerfMeteors.DetectedAltitudeMax, original));
                        float fall = DropZoneMath.FallSeconds(altitude, meteor.Settings.visualRadius, meteor.Settings.fallSpeed);
                        Vector3 direction = DropZoneMath.SpawnDirection(meteor.PredictedImpactLocal, planet.Axis, planet.SpinDegrees, planet.RotationSpeedDeg, fall);
                        meteor.transform.position = planet.Center + direction.normalized * (planet.Radius + altitude);
                        meteor.SetPredictedImpact(meteor.PredictedImpactLocal);
                    }
                    meteor.transform.rotation = c.MeteorRotations[i];
                }
                c.Gm.Detection.Invalidate();
            }
            if (c.Ship != null)
            {
                Vector3 position = planet.Center + c.SpawnUp * (planet.Radius + 1000f);
                Quaternion rotation = Quaternion.LookRotation(c.SpawnForward, c.SpawnUp);
                c.Ship.BeginFlight(DVec3.From(position), c.SpawnForward * 150f, rotation);
                c.Input.Move = Vector2.up;
                c.Input.ShipAscendHeld = true;
                // 실제3인칭 카메라의 보간 상태도 같은 시작점으로 되돌린다.
                c.Gm.Ships.CockpitView = true;
                c.Gm.Ships.PlaceCamera(0f);
                c.Gm.Ships.CockpitView = false;
                c.Gm.Ships.PlaceCamera(0f);
            }
            else
            {
                Vector3 facing = c.SpawnForward;
                Vector3 aim = Vector3.zero;
                if (c.Aimed != null)
                {
                    Physics.SyncTransforms();
                    aim = c.Aimed.GetComponent<Collider>().bounds.center;
                    facing = aim - (planet.Center + c.SpawnUp * planet.Radius);
                }
                c.Player.EnterBody(planet, c.SpawnLocal, 0f, facing);
                c.Rig.SetMode(CameraMode.FirstPerson);
                if (c.Aimed != null)
                {
                    Vector3 eye = c.Player.transform.position + c.Player.transform.up * c.Gm.Config.player.eyeHeight;
                    Vector3 direction = (aim - eye).normalized;
                    c.Rig.SetPitch(Mathf.Asin(Vector3.Dot(direction, c.Player.transform.up)) * Mathf.Rad2Deg);
                }
                else c.Rig.SetPitch(3f);
                c.Rig.Place(1f);
            }
            Physics.SyncTransforms();
        }

        IEnumerator ValidateGcRecorder()
        {
            Context c = ctx;
            Assert.IsTrue(c.Counters.IsValid("GcBytes"), "GC Allocated In Frame recorder가 실제로 있어야 한다");
            Phase3GcControl control = c.Gm.gameObject.AddComponent<Phase3GcControl>();
            var off = new double[3];
            var on = new double[3];
            for (int pair = 0; pair < 3; pair++)
            {
                for (int order = 0; order < 2; order++)
                {
                    bool allocate = pair % 2 == 0 ? order == 1 : order == 0;
                    control.Allocate = allocate;
                    for (int i = 0; i < 24; i++) yield return null;
                    c.Counters.Reset();
                    for (int i = 0; i < 60; i++) { yield return null; c.Counters.Sample(); }
                    PerfCounters.Reading reading = c.Counters.Read("GcBytes", 60);
                    Assert.IsTrue(reading.Valid);
                    Assert.AreEqual(60, reading.Samples);
                    (allocate ? on : off)[pair] = reading.PerFrameMean;
                }
            }
            control.Allocate = false;
            Assert.AreEqual(Phase3GcControl.PayloadBytes, control.RetainedBytes);
            Object.Destroy(control);
            Array.Sort(off);
            Array.Sort(on);
            report.GcControlOff = off[1];
            report.GcControlOn = on[1];
            report.GcControlDelta = on[1] - off[1];
            Assert.That(report.GcControlDelta, Is.InRange(Phase3GcControl.PayloadBytes * 0.9, Phase3GcControl.PayloadBytes * 1.25), "알려진64KiB/프레임 할당이 카운터에 잡혀야 한다(3쌍 중앙값)");
            Metric.Log($"3차5 GC recorder 대조군: 할당OFF {off[1]:F1}B/frame, ON {on[1]:F1}B/frame, 차이 {report.GcControlDelta:F1}B/frame, 알려진 payload65536B. GC.GetAllocatedBytesForCurrentThread 사용 안 함.");
            yield return null;
        }

        IEnumerator Measure(bool legacy, Run run)
        {
            Context c = ctx;
            c.Gm.Power.LegacyRefreshPerFrame = legacy;
            c.Hud.LegacyTargetRefresh = legacy;
            ResetState();
            var times = new double[Samples]; // 측정 전에 한 번만 할당
            GC.Collect();
            for (int i = 0; i < Warmup; i++) yield return null;
            Assert.AreEqual(c.ExpectedBuildings, Building.All.Count);
            Assert.AreEqual(c.ExpectedMeteors, Meteor.Active.Count);
            if (c.Aimed != null) Assert.AreSame(c.Aimed, c.Interactor.AimedBuilding, "실제 조준 정보 패널을 켠 부하");
            if (c.Ship != null) Assert.IsTrue(c.Gm.Ships.IsPiloting && !c.Ship.IsLanded);
            c.Counters.Reset();
            int solves = c.Gm.Power.SolveCount, rebuilds = c.Hud.TargetRebuildCount, collections = GC.CollectionCount(0);
            run.Frames = Samples;
            run.Buildings = c.ExpectedBuildings;
            run.Meteors = c.ExpectedMeteors;
            run.MinBuildings = run.MaxBuildings = Building.All.Count;
            run.MinMeteors = run.MaxMeteors = Meteor.Active.Count;
            run.MinDetected = run.MaxDetected = c.Gm.Detection.DetectedCount;
            run.CameraStart = c.Cam.transform.position;
            run.CameraRotationStart = c.Cam.transform.rotation;
            if (c.Ship != null) run.ShipStart = c.Ship.transform.position;
            if (c.Meteors != null) run.MeteorStart = c.Meteors.Items[0].transform.position;
            long previous = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int i = 0; i < Samples; i++)
            {
                yield return null;
                long now = System.Diagnostics.Stopwatch.GetTimestamp();
                times[i] = (now - previous) * 1000d / System.Diagnostics.Stopwatch.Frequency;
                previous = now;
                c.Counters.Sample();
                run.MinBuildings = Mathf.Min(run.MinBuildings, Building.All.Count);
                run.MaxBuildings = Mathf.Max(run.MaxBuildings, Building.All.Count);
                run.MinMeteors = Mathf.Min(run.MinMeteors, Meteor.Active.Count);
                run.MaxMeteors = Mathf.Max(run.MaxMeteors, Meteor.Active.Count);
                run.MinDetected = Mathf.Min(run.MinDetected, c.Gm.Detection.DetectedCount);
                run.MaxDetected = Mathf.Max(run.MaxDetected, c.Gm.Detection.DetectedCount);
                if (c.Aimed != null && c.Interactor.AimedBuilding != c.Aimed) run.TargetMissFrames++;
                if (c.Ship != null && (!c.Gm.Ships.IsPiloting || c.Ship.IsLanded)) run.FlightLostFrames++;
            }
            run.PowerSolves = c.Gm.Power.SolveCount - solves;
            run.TargetRebuilds = c.Hud.TargetRebuildCount - rebuilds;
            run.GcCollections = GC.CollectionCount(0) - collections;
            run.CameraEnd = c.Cam.transform.position;
            run.CameraRotationEnd = c.Cam.transform.rotation;
            if (c.Ship != null) { run.ShipEnd = c.Ship.transform.position; run.ShipSpeedEnd = c.Ship.RelativeSpeed; }
            if (c.Meteors != null) run.MeteorEnd = c.Meteors.Items[0].transform.position;
            FrameStats stats = FrameStats.From(times);
            run.FrameMeanMs = stats.Mean;
            run.FrameP95Ms = stats.P95;
            PerfCounters.Reading gc = c.Counters.Read("GcBytes", Samples);
            Assert.IsTrue(gc.Valid);
            Assert.AreEqual(Samples, gc.Samples);
            run.GcBytesPerFrame = gc.PerFrameMean;
            run.MainThreadMs = c.Counters.Read("MainThread", Samples).PerFrameMean;
            run.ScriptUpdateMs = c.Counters.Read("ScriptUpdate", Samples).PerFrameMean;
            run.ScriptLateUpdateMs = c.Counters.Read("ScriptLateUpdate", Samples).PerFrameMean;
            Assert.AreEqual(c.ExpectedBuildings, run.MinBuildings);
            Assert.AreEqual(c.ExpectedBuildings, run.MaxBuildings);
            Assert.AreEqual(c.ExpectedMeteors, run.MinMeteors);
            Assert.AreEqual(c.ExpectedMeteors, run.MaxMeteors);
            Assert.AreEqual(0, run.TargetMissFrames);
            Assert.AreEqual(0, run.FlightLostFrames);
            Assert.AreEqual(GameState.Playing, c.Gm.State);
            Assert.IsTrue(stats.Mean > 0d && !double.IsInfinity(stats.Mean) && !double.IsNaN(stats.Mean));
            if (c.Ship != null) Assert.Greater(Vector3.Distance(run.ShipStart, run.ShipEnd), 100f, "실제 비행 경로를 진행했다");
            if (c.Kind == 1)
            {
                Assert.Greater(run.MinDetected, 0, "운석을 단순히 숨긴 세계가 아니라 탐지/HUD 마커가 활성인 부하");
                if (legacy)
                {
                    Assert.GreaterOrEqual(run.PowerSolves, Samples, "기존 gate: 매 프레임 재풀이");
                    Assert.GreaterOrEqual(run.TargetRebuilds, Samples, "기존 조준 패널: 매 프레임 문자열 재생성");
                }
                else
                {
                    Assert.LessOrEqual(run.PowerSolves, 1, "정적 부하 세계: 전력 상태 변경 없이 재풀이하지 않는다");
                    Assert.AreEqual(0, run.TargetRebuilds, "같은 조준 표시: 측정 중 문자열을 다시 만들지 않는다");
                }
            }
            Metric.Log($"3차5 성능 [{run.World}] [{run.Mode}] pair{run.Pair}/order{run.Order}: 평균{run.FrameMeanMs:F3}ms p95{run.FrameP95Ms:F3}ms GC{run.GcBytesPerFrame:F1}B/frame; powerSolve{run.PowerSolves}, targetText{run.TargetRebuilds}, 건물{run.MinBuildings}~{run.MaxBuildings}/운석{run.MinMeteors}~{run.MaxMeteors}/탐지{run.MinDetected}~{run.MaxDetected}, {Samples}frames");
        }
#endif

        static string WorldName(int world) => world == 0 ? "기본 Game씬" : world == 1 ? "건물50+운석100" : "우주선 조종 비행";

        static void AssertSameTrajectory(Run a, Run b, int kind)
        {
            Assert.Less(Vector3.Distance(a.CameraStart, b.CameraStart), 0.03f, "전후 측정 시작 카메라 위치");
            Assert.Less(Vector3.Distance(a.CameraEnd, b.CameraEnd), 0.03f, "전후 측정 종료 카메라 위치");
            Assert.Less(Quaternion.Angle(a.CameraRotationStart, b.CameraRotationStart), 0.05f);
            Assert.Less(Quaternion.Angle(a.CameraRotationEnd, b.CameraRotationEnd), 0.05f);
            if (kind == 1)
            {
                Assert.AreEqual(a.MinDetected, b.MinDetected);
                Assert.AreEqual(a.MaxDetected, b.MaxDetected);
                Assert.Less(Vector3.Distance(a.MeteorStart, b.MeteorStart), 0.03f);
                Assert.Less(Vector3.Distance(a.MeteorEnd, b.MeteorEnd), 0.03f);
            }
            if (kind == 2)
            {
                Assert.Less(Vector3.Distance(a.ShipStart, b.ShipStart), 0.03f);
                Assert.Less(Vector3.Distance(a.ShipEnd, b.ShipEnd), 0.03f);
            }
        }

        void LogSummary()
        {
            for (int world = 0; world < 3; world++)
            {
                double[] mean = new double[2], p95 = new double[2], gc = new double[2];
                foreach (Run run in report.Runs)
                {
                    if (run.World != WorldName(world)) continue;
                    int mode = run.Mode == "cached" ? 1 : 0;
                    mean[mode] += run.FrameMeanMs / Pairs;
                    p95[mode] += run.FrameP95Ms / Pairs;
                    gc[mode] += run.GcBytesPerFrame / Pairs;
                }
                Metric.Log($"3차5 요약 [{WorldName(world)}] 재현baseline→개선, 3회 평균: 프레임 {mean[0]:F3}→{mean[1]:F3}ms, p95 {p95[0]:F3}→{p95[1]:F3}ms, GC {gc[0]:F1}→{gc[1]:F1}B/frame (차이{gc[1] - gc[0]:F1}B/frame). p95는 회차별p95의3회평균. 에디터/테스트러너 포함.");
            }
        }

        void SaveReport()
        {
            string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "TestResults"));
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "phase3_performance_comparison.json"), JsonUtility.ToJson(report, true));
            var text = new StringBuilder();
            text.AppendLine(report.Baseline);
            text.AppendLine(report.Method);
            text.AppendLine(report.Fixture);
            text.AppendLine("world\tmode\tpair\torder\tmean_ms\tp95_ms\tgc_bytes_per_frame\tpower_solves\ttarget_rebuilds\tbuildings_min_max\tmeteors_min_max");
            foreach (Run run in report.Runs)
                text.AppendLine(string.Format(Inv, "{0}\t{1}\t{2}\t{3}\t{4:F3}\t{5:F3}\t{6:F1}\t{7}\t{8}\t{9}-{10}\t{11}-{12}", run.World, run.Mode, run.Pair, run.Order, run.FrameMeanMs, run.FrameP95Ms, run.GcBytesPerFrame, run.PowerSolves, run.TargetRebuilds, run.MinBuildings, run.MaxBuildings, run.MinMeteors, run.MaxMeteors));
            File.WriteAllText(Path.Combine(directory, "phase3_performance_comparison.tsv"), text.ToString());
        }
    }
}
