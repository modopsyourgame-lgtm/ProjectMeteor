using System;
using System.Collections;
using System.Diagnostics;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    public class Phase5NavPerfPlayTests
    {
        const int Count = 100, Warmup = 120, Samples = 360;
        const float Dt = 1f / 60f;
        GameManager gm;
        Camera camera;
        RenderTexture target;
        GameObject probes;
        PerfCounters counters;
        Driver driver;
        SurfaceMover[] movers;
        Vector3[] starts, goals;
        int oldVsync, oldFps;
        float oldCapture;
        bool settingsSaved;

        sealed class Driver : MonoBehaviour
        {
            public SurfaceMover[] Movers;
            public bool Move, Capture;
            public int Frames, Calls, EarlyArrivals, MinObstacles;
            public long ActualSteps, Allocations, AllocationBytes, Ticks;
            ProfilerRecorder gc;
            byte[] known;
            public bool RecorderValid => gc.Valid;
            public void Init(SurfaceMover[] movers)
            {
                Movers = movers;
                gc = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "GC.Alloc", 1, ProfilerRecorderOptions.CollectOnlyOnCurrentThread | ProfilerRecorderOptions.SumAllSamplesInFrame);
                gc.Stop();
            }
            public long ValidateAllocation()
            {
                gc.Reset(); gc.Start(); known = new byte[65536]; gc.Stop(); GC.KeepAlive(known);
                return gc.Count > 0 ? gc.GetSample(0).Count : 0;
            }
            public void Begin()
            {
                Frames = Calls = EarlyArrivals = 0; ActualSteps = Allocations = AllocationBytes = Ticks = 0;
                MinObstacles = int.MaxValue; Capture = true;
            }
            void Update()
            {
                if (Capture) { gc.Reset(); gc.Start(); }
                long ticks = Stopwatch.GetTimestamp();
                if (Move)
                {
                    for (int i = 0; i < Movers.Length; i++)
                    {
                        SurfaceMover mover = Movers[i];
                        long before = mover.StepCount;
                        mover.SimStep(Dt);
                        if (Capture)
                        {
                            Calls++; ActualSteps += mover.StepCount - before;
                            if (mover.Reached) EarlyArrivals++;
                            if (mover.ObstacleCount < MinObstacles) MinObstacles = mover.ObstacleCount;
                        }
                    }
                }
                ticks = Stopwatch.GetTimestamp() - ticks;
                if (!Capture) return;
                gc.Stop();
                if (gc.Count > 0) { ProfilerRecorderSample sample = gc.GetSample(0); Allocations += sample.Count; AllocationBytes += sample.Value; }
                Ticks += ticks; Frames++;
            }
            void OnDestroy() { if (gc.Valid) gc.Dispose(); }
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            counters?.Dispose(); counters = null;
            if (probes != null) Object.DestroyImmediate(probes);
            if (camera != null) camera.targetTexture = null;
            if (target != null) { target.Release(); Object.DestroyImmediate(target); }
            if (settingsSaved) { QualitySettings.vSyncCount = oldVsync; Application.targetFrameRate = oldFps; Time.captureDeltaTime = oldCapture; }
            GameInput.ResetToDevice();
            yield return GameSceneDecor.UnloadGameScene();
        }

        void ResetMovers()
        {
            driver.Capture = false;
            for (int i = 0; i < movers.Length; i++)
            {
                movers[i].Configure(gm, gm.Planet, starts[i], SurfaceMoveMode.Ground);
                movers[i].RecoveryAllowed = false;
                movers[i].SetDestination(goals[i], .1f);
            }
        }

        static int ProcessCount(string name)
        {
            Process[] processes = Process.GetProcessesByName(name);
            int count = processes.Length;
            foreach (Process process in processes) process.Dispose();
            return count;
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator OneHundredRealMovingComponents_ReportPairedFrameCosts_AndAllocateNothingInTheWarmedStepScope()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            gm = GameManager.Instance;
            GameSceneDecor.StopCombat(gm);
            Assert.IsNotNull(gm); Assert.IsNotNull(gm.Navigation); Assert.IsNotNull(gm.Resources); Assert.IsNotNull(gm.Headquarters);
            Assert.AreEqual(1, Building.All.Count);
            gm.CursorLockEnabled = false; gm.Waves.Running = false; gm.Planet.RotationSpeedDeg = 0;
            GameInput.Source = new FakeInput();
            gm.Player.GetComponent<PlayerCameraRig>().enabled = false;
            Vector3 origin = gm.Planet.transform.InverseTransformPoint(gm.Headquarters.transform.position).normalized;
            int ordinal = 0;
            foreach (BuildingKind kind in Enum.GetValues(typeof(BuildingKind)))
            {
                if (kind == BuildingKind.Headquarters) continue;
                float phase = ordinal++ * Mathf.PI * 2 / 16;
                Vector3 direction = NavTestTruth.Around(origin, Mathf.Cos(phase) * 250, Mathf.Sin(phase) * 250, gm.Planet.Radius);
                GameSceneDecor.Spawn<Building>(gm, gm.Catalog.GetBuildingPrefab(kind), gm.Planet.transform.TransformDirection(direction));
            }
            movers = new SurfaceMover[Count]; starts = new Vector3[Count]; goals = new Vector3[Count];
            probes = new GameObject("One hundred navigation probes");
            Material material = gm.Catalog.orePrefab.GetComponentInChildren<Renderer>(true).sharedMaterial;
            var available = new System.Collections.Generic.List<ResourceObstacle>();
            int rejectedStarts = 0;
            for (int i = 0; i < Count; i++)
            {
                float x = (i % 10 - 4.5f) * 8, z = 90 + i / 10 * 8;
                Vector3 start = default;
                bool valid = false;
                for (int attempt = 0; attempt < 200; attempt++)
                {
                    start = NavTestTruth.Around(origin, x + attempt * .35f, z, gm.Planet.Radius);
                    gm.Resources.QueryObstacles(gm.Planet, gm.Planet.transform.TransformPoint(start * gm.Planet.Radius), gm.Config.nav.agentRadius + gm.Config.nav.clearance, available);
                    if (available.Count == 0) { valid = true; break; }
                    rejectedStarts++;
                }
                Assert.IsTrue(valid, "고정배치의 합법 시작점 " + i);
                starts[i] = start;
                goals[i] = NavTestTruth.Around(start, 0, 400, gm.Planet.Radius);
                var go = new GameObject("Actual SurfaceMover " + i);
                go.transform.SetParent(probes.transform);
                SurfaceMover mover = go.AddComponent<SurfaceMover>(); mover.ExternallyDriven = true;
                mover.RecoveryAllowed = false;
                mover.Configure(gm, gm.Planet, start, SurfaceMoveMode.Ground); mover.SetDestination(goals[i], .1f);
                Prims.Create("Moving probe visual", Prims.Cube, material, go.transform, new Vector3(0, .9f, 0), new Vector3(1, 1.8f, 1));
                movers[i] = mover;
            }
            driver = probes.AddComponent<Driver>(); driver.Init(movers); driver.Move = false;
            Assert.IsTrue(driver.RecorderValid);
            long control = driver.ValidateAllocation();
            Assert.Greater(control, 0, "알려진64KiB 할당이 잡혀야 Step범위0이 의미가 있다");
            // 성능만의 prewarm. 기능 검증 global100의 냉시작/정지 시간에서는 이 단계를 쓰지 않는다.
            for (int step = 0; step < 600; step++) for (int i = 0; i < Count; i++) movers[i].SimStep(.1f);
            ResetMovers();
            camera = gm.MainCamera; camera.enabled = false;
            Vector3 cameraPosition = gm.Planet.transform.TransformPoint(origin * (gm.Planet.Radius + 110));
            Vector3 look = gm.Planet.transform.TransformPoint(NavTestTruth.Around(origin, 0, 145, gm.Planet.Radius) * (gm.Planet.Radius + 1));
            camera.transform.SetPositionAndRotation(cameraPosition, Quaternion.LookRotation(look - cameraPosition, gm.Planet.transform.TransformDirection(origin)));
            camera.fieldOfView = 75;
            target = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32); target.Create(); camera.targetTexture = target;
            probes.AddComponent<ResourceSceneRenderProbe>().Camera = camera;
            oldVsync = QualitySettings.vSyncCount; oldFps = Application.targetFrameRate; oldCapture = Time.captureDeltaTime; settingsSaved = true;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; Time.captureDeltaTime = Dt;
            counters = new PerfCounters();
            for (int i = 0; i < 220; i++) yield return null;
            Assert.AreEqual(Count, Object.FindObjectsByType<SurfaceMover>(FindObjectsSortMode.None).Length);
            Assert.AreEqual(17, Building.All.Count);
            Assert.Greater(gm.Resources.LoadedNodeCount, 1000);
            Assert.Greater(gm.Resources.DrawCallsLastFrame, 0);
            Metric.Log($"Nav perf actual scene: SurfaceMover100/buildings17/forest{gm.Resources.LoadedNodeCount}, RT1280x720 explicitURP, ground{gm.Config.nav.groundSpeed}m/s, fixed game dt{Dt:F6}, illegal-start retries{rejectedStarts}, scopedGC positive-control{control}, CPUs{SystemInfo.processorCount}, Unity processes{ProcessCount("Unity")}, Roblox processes{ProcessCount("RobloxPlayerBeta")}; existing apps unchanged.");
            bool[] modes = { false, true, true, false };
            var meanFrames = new double[4]; var meanGc = new double[4];
            var begins = new Vector3[Count];
            for (int run = 0; run < modes.Length; run++)
            {
                ResetMovers(); driver.Move = modes[run];
                GC.Collect();
                for (int i = 0; i < Warmup; i++) yield return null;
                for (int i = 0; i < Count; i++) begins[i] = movers[i].LocalDirection;
                Assert.AreEqual(Count, Object.FindObjectsByType<SurfaceMover>(FindObjectsSortMode.None).Length);
                Assert.AreEqual(17, Building.All.Count);
                var times = new double[Samples];
                int collections = GC.CollectionCount(0), minBuildings = 17, maxBuildings = 17;
                counters.Reset(); driver.Begin();
                long previous = Stopwatch.GetTimestamp();
                for (int f = 0; f < Samples; f++)
                {
                    yield return null;
                    long now = Stopwatch.GetTimestamp(); times[f] = (now - previous) * 1000d / Stopwatch.Frequency; previous = now;
                    counters.Sample();
                    minBuildings = Math.Min(minBuildings, Building.All.Count); maxBuildings = Math.Max(maxBuildings, Building.All.Count);
                }
                driver.Capture = false;
                FrameStats frame = FrameStats.From(times);
                PerfCounters.Reading gc = counters.Read("GcBytes", Samples), draws = counters.Read("DrawCalls", Samples), batches = counters.Read("Batches", Samples), triangles = counters.Read("Triangles", Samples), shadows = counters.Read("ShadowCasters", Samples);
                Assert.IsTrue(gc.Valid && draws.Valid && batches.Valid && triangles.Valid && shadows.Valid);
                Assert.AreEqual(Samples, gc.Samples); Assert.AreEqual(Samples, draws.Samples); Assert.AreEqual(Samples, driver.Frames);
                Assert.That(frame.Mean, Is.GreaterThan(0).And.LessThan(double.PositiveInfinity));
                Assert.Greater(draws.PerFrameMean, 0); Assert.Greater(triangles.PerFrameMean, 0);
                Assert.AreEqual(17, minBuildings); Assert.AreEqual(17, maxBuildings);
                Assert.AreEqual(Count, Object.FindObjectsByType<SurfaceMover>(FindObjectsSortMode.None).Length);
                Assert.AreEqual(modes[run] ? Count * Samples : 0, driver.Calls);
                Assert.AreEqual(modes[run] ? Count * Samples : 0, driver.ActualSteps, "실제 Step수로도100개 부하를 확인한다");
                Assert.AreEqual(0, driver.EarlyArrivals, "도착해서 부하가 줄어든 측정은 무효다");
                Assert.AreEqual(0, driver.Allocations, "warmup 뒤100개 이동체 Step범위 관리 할당0");
                int actuallyMoved = 0; double minimumMovement = double.PositiveInfinity;
                for (int i = 0; i < Count; i++)
                {
                    Assert.IsFalse(movers[i].RecoveryAllowed);
                    Assert.AreEqual(0, movers[i].RecoveryRepathCount);
                    Assert.AreEqual(0, movers[i].RecoveryRelocationCount);
                    double moved = NavTestTruth.Distance(begins[i], movers[i].LocalDirection, gm.Planet.Radius);
                    if (moved > 1) actuallyMoved++;
                    minimumMovement = Math.Min(minimumMovement, moved);
                }
                Assert.AreEqual(modes[run] ? Count : 0, actuallyMoved);
                if (modes[run]) Assert.Greater(driver.MinObstacles, 0, "빈 장애물 배열로100개를 움직인 측정이 아니다");
                meanFrames[run] = frame.Mean; meanGc[run] = gc.PerFrameMean;
                Metric.Log($"Nav ABBA{run + 1} moving{modes[run]}: actualmoved{actuallyMoved}/100 minmovement{minimumMovement:F3}m calls{driver.Calls}/steps{driver.ActualSteps}/arrived{driver.EarlyArrivals}/minobstacles{driver.MinObstacles}, frame mean{frame.Mean:F3}ms p95{frame.P95:F3}ms; scoped100Step {driver.Ticks * 1000d / Stopwatch.Frequency / Samples:F4}ms allocations{driver.Allocations}/{driver.AllocationBytes}B; whole-frameGC{gc.PerFrameMean:F1}B pMax{gc.Max:F0}, GC0collections{GC.CollectionCount(0) - collections}, draw{draws.PerFrameMean:F1}/batch{batches.PerFrameMean:F1}/tris{triangles.PerFrameMean:F0}/shadow{shadows.PerFrameMean:F1}, buildings{minBuildings}..{maxBuildings}, forest{gm.Resources.LoadedNodeCount}; mean>33.3ms={frame.Mean > 33.3}.");
            }
            Metric.Log($"Nav100 paired delta frame{(meanFrames[1] + meanFrames[2] - meanFrames[0] - meanFrames[3]) * .5:F3}ms; whole-frameGC OFF{(meanGc[0] + meanGc[3]) * .5:F1}/ON{(meanGc[1] + meanGc[2]) * .5:F1}B. GlobalGC는URP/editor/test runner포함, source Step0은양성대조를통과한범위계측.");
#else
            yield break;
#endif
        }
    }
}
