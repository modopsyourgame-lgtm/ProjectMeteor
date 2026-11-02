using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>높은 체력의 고정 부하. 기본30분 게임의 난이도/생존 증거와 분리한다.</summary>
    public sealed class Phase5CombatPerfPlayTests
    {
        const int Actors = 100, Buildings = 50, Warmup = 120, Samples = 360;
        const float Dt = 1f / 60f, FixtureHitPoints = 100000f;
        GameManager gm;
        GameConfig originalConfig, fixture;
        Camera camera;
        RenderTexture target;
        GameObject probes;
        PerfCounters counters;
        EnemyScope scope;
        Enemy[] enemies;
        Building[] buildings;
        Vector3[] starts, sampleStarts;
        bool[] attackers;
        int[] sampleAttacks, victimIndices;
        float[] sampleHealth;
        Vector3 origin, viewerOrigin;
        string resourceJson;
        FieldInfo configField;
        IInputSource oldInput;
        int oldVsync, oldFps, runFrame, actorMeshes;
        float oldCapture;
        bool settingsSaved, inputSaved, running, done, mode;
        long previousLate;
        RunReport current;
        double[] times;
        double startDamage;
        int collectionStart;
        readonly RunReport[] runs = new RunReport[4];

        [DefaultExecutionOrder(-210)]
        sealed class EarlyProbe : MonoBehaviour
        {
            public Phase5CombatPerfPlayTests Owner;
            void Update() => Owner.EarlyFrame();
        }
        [DefaultExecutionOrder(130)]
        sealed class LateProbe : MonoBehaviour
        {
            public Phase5CombatPerfPlayTests Owner;
            void LateUpdate() => Owner.LateFrame();
        }
        sealed class BeginProbe : MonoBehaviour, ISimStep
        {
            public EnemyScope Scope;
            public void SimStep(float h) => Scope.Begin(h);
        }
        sealed class EndProbe : MonoBehaviour, ISimStep
        {
            public EnemyScope Scope;
            public void SimStep(float h) => Scope.End(h);
        }
        sealed class EnemyScope : IDisposable
        {
            ProfilerRecorder gc;
            ProfilerRecorder allocatedBytes;
            long began, bytesBefore;
            byte[] known;
            public bool Capture;
            public int Frames;
            public long Ticks, Allocations, AllThreadsBytes, MarkerNanoseconds;
            public long PositiveMarkerNanoseconds, ThreadApiControlBytes, EmptyControlBytes, EmptyControlAllocations;
            public int ByteCounterResets;
            public float MinDt, MaxDt;
            public bool Valid => gc.Valid && allocatedBytes.Valid;
            public ProfilerMarkerDataUnit MarkerUnit => gc.UnitType;
            public ProfilerMarkerDataUnit ByteUnit => allocatedBytes.UnitType;
            public EnemyScope()
            {
                gc = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "GC.Alloc", 1,
                    ProfilerRecorderOptions.CollectOnlyOnCurrentThread | ProfilerRecorderOptions.SumAllSamplesInFrame);
                gc.Stop();
                allocatedBytes = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 4);
            }
            public void PositiveControl(out long allocations, out long bytes)
            {
                gc.Reset(); gc.Start();
                long emptyBefore = allocatedBytes.CurrentValue;
                long emptyAfter = allocatedBytes.CurrentValue;
                gc.Stop();
                EmptyControlBytes = emptyAfter - emptyBefore;
                EmptyControlAllocations = gc.Count > 0 ? gc.GetSample(0).Count : 0;
                long threadBefore = GC.GetAllocatedBytesForCurrentThread();
                long immediateBefore = allocatedBytes.CurrentValue, lastBefore = allocatedBytes.LastValue;
                int countBefore = allocatedBytes.Count;
                gc.Reset(); gc.Start(); known = new byte[65536]; gc.Stop(); GC.KeepAlive(known);
                allocations = gc.Count > 0 ? gc.GetSample(0).Count : 0;
                PositiveMarkerNanoseconds = gc.Count > 0 ? gc.GetSample(0).Value : 0;
                long immediateAfter = allocatedBytes.CurrentValue, lastAfter = allocatedBytes.LastValue;
                int countAfter = allocatedBytes.Count;
                bytes = immediateAfter - immediateBefore;
                ThreadApiControlBytes = GC.GetAllocatedBytesForCurrentThread() - threadBefore;
                Metric.Log("[P5S8PERF_DIAG] GC.Alloc unit=" + gc.UnitType + " valid=" + gc.Valid
                    + " sampleCount=" + gc.Count + " events=" + allocations + " rawNanoseconds=" + PositiveMarkerNanoseconds
                    + "; GC Allocated In Frame unit=" + allocatedBytes.UnitType + " valid=" + allocatedBytes.Valid
                    + " Current=" + immediateBefore + "->" + immediateAfter + " delta=" + (immediateAfter - immediateBefore)
                    + " Last=" + lastBefore + "->" + lastAfter + " Count=" + countBefore + "->" + countAfter
                    + "; GC.GetAllocatedBytesForCurrentThread known64KiB delta=" + ThreadApiControlBytes
                    + "; empty scope all-thread bytes=" + EmptyControlBytes + " current-thread events=" + EmptyControlAllocations
                    + "; actual byte counter includes all threads between these synchronous boundaries; marker Value is time, not bytes");
            }
            public void Reset()
            {
                Capture = false; Frames = 0; Ticks = Allocations = AllThreadsBytes = MarkerNanoseconds = 0; ByteCounterResets = 0;
                MinDt = float.PositiveInfinity; MaxDt = 0;
            }
            public void Begin(float h)
            {
                if (!Capture) return;
                gc.Reset(); gc.Start(); bytesBefore = allocatedBytes.CurrentValue; began = Stopwatch.GetTimestamp();
            }
            public void End(float h)
            {
                if (!Capture) return;
                Ticks += Stopwatch.GetTimestamp() - began;
                long bytesAfter = allocatedBytes.CurrentValue;
                gc.Stop();
                long delta = bytesAfter - bytesBefore;
                if (delta < 0) ByteCounterResets++;
                AllThreadsBytes += delta;
                if (gc.Count > 0) { ProfilerRecorderSample value = gc.GetSample(0); Allocations += value.Count; MarkerNanoseconds += value.Value; }
                Frames++; MinDt = Mathf.Min(MinDt, h); MaxDt = Mathf.Max(MaxDt, h);
            }
            public void Dispose() { if (gc.Valid) gc.Dispose(); if (allocatedBytes.Valid) allocatedBytes.Dispose(); }
        }

        [Serializable]
        sealed class RunReport
        {
            public string type = "run", order, fixtureNote;
            public bool enemySimulation, meanOver33_3ms;
            public int warmup, samples, minActors = Actors, maxActors = Actors, minBuildings = Buildings, maxBuildings = Buildings;
            public int targetedActors, movingActors, attackingActors, reachedMovers, minGroundMoverObstacles = int.MaxValue;
            public int registeredEnemyActors, scopeFrames, attackCount, gc0Collections, enabledActorMeshes;
            public long moverSteps, scopedCurrentThreadAllocations, scopeBoundaryAllThreadsBytes, gcAllocMarkerNanoseconds;
            public int byteCounterResets;
            public double meanMs, p95Ms, p99Ms, maxMs, scopedEnemyMs, wholeGcBytes, wholeGcMax, wholeGcAllocs;
            public double mainThreadMs, scriptUpdateMs, physicsSyncMs, draws, batches, triangles, shadows;
            public double damageFromAttackCounts, damageFromRoundedHp, expectedStatsBuildingDamage;
            public double statsBuildingDamage, actualBuildingHpLost, minimumMoverArc;
            public double streamMsMean, streamMsMax;
            public int built, retired, maxCellWork, minLoadedNodes = int.MaxValue, minVisibleResources = int.MaxValue, minResourceDraws = int.MaxValue;
            public int recoveryRepaths, recoveryRelocations, recoveryAttempts;
            public float minStepDt, maxStepDt;
            public ulong traceHash;
        }
        [Serializable]
        sealed class EnvironmentReport
        {
            public string type = "environment", phase, cpu, gpu, graphicsApi, scope, criterion, allocationMarkerUnit, allocationByteUnit;
            public int cpuThreads, unityProcesses, robloxProcesses, actors, buildings, width, height;
            public long positiveControlAllocations, positiveControlBytes;
            public long positiveControlMarkerNanoseconds, threadByteApiControl, emptyScopeAllThreadsBytes, emptyScopeCurrentThreadAllocations;
            public float dt, hpFixture, treesPerHectare, orePerHectare;
        }
        [Serializable]
        sealed class PairedReport
        {
            public string type = "paired", order = "OFF/ON/ON/OFF", limitations;
            public double wholeFrameDeltaMs, enemyScopedDeltaMs, wholeGcOffBytes, wholeGcOnBytes;
            public long scopedOnCurrentThreadAllocations, scopeBoundaryOnAllThreadsBytes;
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            running = false;
            if (scope != null) { scope.Capture = false; scope.Dispose(); scope = null; }
            counters?.Dispose(); counters = null;
            if (probes != null) Object.DestroyImmediate(probes);
            if (camera != null) camera.targetTexture = null;
            if (target != null) { target.Release(); Object.DestroyImmediate(target); }
            if (inputSaved) GameInput.Source = oldInput;
            if (settingsSaved) { QualitySettings.vSyncCount = oldVsync; Application.targetFrameRate = oldFps; Time.captureDeltaTime = oldCapture; }
            if (gm != null && originalConfig != null && configField != null) configField.SetValue(gm, originalConfig);
            yield return GameSceneDecor.UnloadGameScene();
            if (fixture != null) Object.DestroyImmediate(fixture);
        }

        [UnityTest, Timeout(420000)]
        public IEnumerator ActualHundredEnemiesFiftyBuildingsAndForestStreaming_ReportAbbaCpuGcAndVerifiedCombatWork()
        {
#if UNITY_EDITOR
            Assert.AreNotEqual(GraphicsDeviceType.Null, SystemInfo.graphicsDeviceType, "실제 그래픽 장치가 필요한 성능 측정");
            oldVsync = QualitySettings.vSyncCount; oldFps = Application.targetFrameRate; oldCapture = Time.captureDeltaTime; settingsSaved = true;
            oldInput = GameInput.Source; inputSaved = true; GameInput.Source = new FakeInput();
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; Time.captureDeltaTime = Dt;
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            gm = GameManager.Instance;
            Assert.IsNotNull(gm); Assert.IsNotNull(gm.Resources); Assert.IsNotNull(gm.Headquarters);
            gm.Dev.LockForAutomation();
            Assert.IsFalse(gm.Dev.FlightEnabled); Assert.IsFalse(gm.Dev.InfiniteResourcesEnabled);
            Assert.IsFalse(gm.Dev.TrySetFlight(true)); Assert.IsFalse(gm.Dev.TrySetInfiniteResources(true));
            GameSceneDecor.StopCombat(gm); gm.Waves.Running = false;
            Assert.AreEqual(0, Meteor.Active.Count);
            Assert.AreEqual(1, Building.All.Count);
            originalConfig = gm.Config;
            fixture = Object.Instantiate(originalConfig);
            for (int i = 0; i < fixture.health.hitPointsByKind.Length; i++) fixture.health.hitPointsByKind[i] = FixtureHitPoints;
            for (int i = 0; i < fixture.enemy.archetypes.Length; i++) fixture.enemy.archetypes[i].hitPoints = FixtureHitPoints;
            configField = typeof(GameManager).GetField("config", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(configField); configField.SetValue(gm, fixture);
            resourceJson = JsonUtility.ToJson(fixture.resources);
            Assert.AreEqual(60, fixture.resources.treesPerHectare);
            Assert.AreEqual(4, fixture.resources.orePerHectare);
            Assert.AreEqual(2, fixture.resources.cellsPerFrame);
            gm.Headquarters.RestoreHitPoints(); gm.Planet.RotationSpeedDeg = 0;
            gm.CursorLockEnabled = false;
            gm.Player.enabled = false;
            gm.PlayerHealth.enabled = false; // 측정 viewer를 공격 표적으로 만들지 않는다.
            gm.Player.GetComponent<PlayerCameraRig>().enabled = false;
            gm.Player.GetComponent<BuildController>().enabled = false;
            gm.Player.GetComponent<PlayerInteractor>().enabled = false;
            gm.Player.GetComponent<GatheringController>().enabled = false;
            gm.Player.GetComponent<PistolWeapon>().enabled = false;
            origin = gm.Planet.transform.InverseTransformPoint(gm.Headquarters.transform.position).normalized;
            viewerOrigin = Around(0, 400);
            CreateBuildings(); CreateEnemies();
            probes = new GameObject("P5S8 real combat ABBA instrumentation");
            scope = new EnemyScope(); Assert.IsTrue(scope.Valid);
            scope.PositiveControl(out long allocations, out long bytes);
            Assert.AreEqual(ProfilerMarkerDataUnit.TimeNanoseconds, scope.MarkerUnit, "GC.Alloc sample.Value를바이트로읽지않는다");
            Assert.AreEqual(ProfilerMarkerDataUnit.Bytes, scope.ByteUnit, "실제바이트카운터의단위를확인한다");
            Assert.Greater(allocations, 0, "실제64KiB 할당을 계측하는 양성 대조");
            Assert.GreaterOrEqual(bytes, 65536);
            // 실제 Enemy World 호출을 두 등록 객체로 감싼다. OFF에서도 이 빈 범위와 렌더 경로는 유지한다.
            for (int i = 0; i < Actors; i++) gm.Sim.Unregister(enemies[i]);
            BeginProbe begin = probes.AddComponent<BeginProbe>(); begin.Scope = scope;
            EndProbe end = probes.AddComponent<EndProbe>(); end.Scope = scope;
            gm.Sim.Register(begin, SimPhase.World); gm.Sim.Register(end, SimPhase.World);
            probes.AddComponent<EarlyProbe>().Owner = this;
            probes.AddComponent<LateProbe>().Owner = this;
            SetupCamera(); probes.AddComponent<ResourceSceneRenderProbe>().Camera = camera;
            counters = new PerfCounters();
            Assert.IsTrue(gm.Sim.Available);
            Assert.IsTrue(gm.Sim.SetMultiplierIndex(0)); gm.Sim.ForceDriver = true;
            LogEnvironment("before", allocations, bytes);

            bool[] modes = { false, true, true, false };
            for (int run = 0; run < modes.Length; run++)
            {
                ResetRun(modes[run], run, begin, end);
                while (!done) yield return null;
                ValidateRun();
                runs[run] = current;
                Metric.Log("[P5S8PERF] " + JsonUtility.ToJson(current));
            }
            for (int i = 1; i < 4; i++) Assert.AreEqual(runs[0].traceHash, runs[i].traceHash, "ABBA는 같은360개 viewer 위치를 사용한다");
            var paired = new PairedReport
            {
                wholeFrameDeltaMs = (runs[1].meanMs + runs[2].meanMs - runs[0].meanMs - runs[3].meanMs) * .5,
                enemyScopedDeltaMs = (runs[1].scopedEnemyMs + runs[2].scopedEnemyMs - runs[0].scopedEnemyMs - runs[3].scopedEnemyMs) * .5,
                wholeGcOffBytes = (runs[0].wholeGcBytes + runs[3].wholeGcBytes) * .5,
                wholeGcOnBytes = (runs[1].wholeGcBytes + runs[2].wholeGcBytes) * .5,
                scopedOnCurrentThreadAllocations = runs[1].scopedCurrentThreadAllocations + runs[2].scopedCurrentThreadAllocations,
                scopeBoundaryOnAllThreadsBytes = runs[1].scopeBoundaryAllThreadsBytes + runs[2].scopeBoundaryAllThreadsBytes,
                limitations = "Editor actual-scene fixed-load HP100000 fixture; no balance/survival claim. Enemy scope includes target selection, movement, attacks, Hitscan and emitted FX. GC.Alloc Count counts current-thread events; its Value is nanoseconds. Byte counter CurrentValue delta spans all threads during these boundaries, so background allocations can contribute and it is not an exact Enemy-only byte attribution. Whole-frame GC is separate; its completed-frame counters lag one frame. Existing NavPerf GC0 remains separate; no invented new combat zero threshold."
            };
            Metric.Log("[P5S8PERF] " + JsonUtility.ToJson(paired));
            LogEnvironment("after", allocations, bytes);
#else
            yield break;
#endif
        }

        Vector3 Around(float x, float z) => NavTestTruth.Around(origin, x, z, gm.Planet.Radius);
        void CreateBuildings()
        {
            buildings = new Building[Buildings]; buildings[0] = gm.Headquarters;
            for (int i = 1; i < Buildings; i++)
            {
                int cell = i - 1;
                BuildingKind kind = (BuildingKind)(cell % (int)BuildingKind.Headquarters);
                Vector3 direction = Around((cell % 7 - 3) * 60, 200 + cell / 7 * 60);
                buildings[i] = GameSceneDecor.Spawn<Building>(gm, gm.Catalog.GetBuildingPrefab(kind), gm.Planet.transform.TransformDirection(direction));
                Assert.IsNotNull(buildings[i]); buildings[i].RestoreHitPoints();
            }
            Assert.AreEqual(Buildings, Building.All.Count);
        }
        void CreateEnemies()
        {
            enemies = new Enemy[Actors]; starts = new Vector3[Actors]; attackers = new bool[Actors];
            sampleStarts = new Vector3[Actors]; sampleAttacks = new int[Actors]; sampleHealth = new float[Buildings];
            victimIndices = new int[Actors];
            var obstacles = new List<NavObstacle>();
            int attackIndex = 0, moveIndex = 0;
            for (int i = 0; i < Actors; i++)
            {
                EnemyKind kind = (EnemyKind)(i / 25);
                attackers[i] = i % 25 < ((int)kind < 2 ? 13 : 12);
                Vector3 start;
                if (attackers[i])
                {
                    victimIndices[i] = attackIndex;
                    Building victim = buildings[attackIndex++];
                    Vector3 center = gm.Planet.transform.InverseTransformPoint(victim.transform.position).normalized;
                    float offset = victim.FootprintRadius + fixture.nav.agentRadius + fixture.nav.clearance + .25f;
                    start = NavTestTruth.Around(center, 0, offset, gm.Planet.Radius);
                }
                else
                {
                    victimIndices[i] = -1;
                    int ordinal = moveIndex++;
                    bool found = false; start = default;
                    for (int attempt = 0; attempt < 240; attempt++)
                    {
                        start = Around((ordinal % 10 - 4.5f) * 16 + attempt * .35f, 900 + ordinal / 10 * 16);
                        gm.Navigation.QueryObstacles(gm.Planet, start, fixture.nav.agentRadius + fixture.nav.clearance, obstacles);
                        if (!SurfaceNav.ClearArc(start, start, gm.Planet.Radius, fixture.nav.agentRadius, fixture.nav.clearance, obstacles)) continue;
                        found = true; break;
                    }
                    Assert.IsTrue(found, "실제 숲의 합법적인 이동 시작점 " + ordinal);
                }
                starts[i] = start;
                enemies[i] = Enemy.Spawn(gm, kind, gm.Planet, start);
                Assert.IsNotNull(enemies[i]); enemies[i].Mover.RecoveryAllowed = false;
                MeshRenderer[] renderers = enemies[i].GetComponentsInChildren<MeshRenderer>();
                int visible = 0;
                for (int r = 0; r < renderers.Length; r++) if (renderers[r].enabled && renderers[r].gameObject.activeInHierarchy) visible++;
                Assert.Greater(visible, 0, "각 실제 적의 활성 몸체 메시"); actorMeshes += visible;
            }
            Assert.AreEqual(50, attackIndex); Assert.AreEqual(50, moveIndex); Assert.AreEqual(Actors, Enemy.Active.Count);
        }
        void SetupCamera()
        {
            camera = gm.MainCamera; Assert.IsNotNull(camera); camera.enabled = false;
            Vector3 center = Around(0, 430);
            Vector3 position = gm.Planet.transform.TransformPoint(center * (gm.Planet.Radius + 700));
            Vector3 point = gm.Planet.transform.TransformPoint(center * gm.Planet.Radius);
            Vector3 tangent = gm.Planet.transform.TransformDirection(SurfaceNav.TangentToward(center, center, Vector3.forward));
            camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(point - position, tangent));
            camera.fieldOfView = 75;
            target = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32); target.Create(); camera.targetTexture = target;
        }

        void ResetRun(bool on, int index, BeginProbe begin, EndProbe end)
        {
            running = false; scope.Capture = false; scope.Reset();
            gm.Sim.Unregister(begin); gm.Sim.Unregister(end);
            for (int i = 0; i < Actors; i++)
            {
                gm.Sim.Unregister(enemies[i]);
                enemies[i].Configure(gm, (EnemyKind)(i / 25), gm.Planet, starts[i]);
                enemies[i].Mover.RecoveryAllowed = false;
                gm.Sim.Unregister(enemies[i]);
            }
            for (int i = 0; i < Buildings; i++) buildings[i].RestoreHitPoints();
            gm.SetPlayTime(0);
            gm.Player.PlaceOnSurface(gm.Planet, gm.Planet.transform.TransformDirection(viewerOrigin));
            // Configure는같은설정참조면보존하므로동일숫자의새그룹으로매회stream/LRU상태도같게시작한다.
            fixture.resources = JsonUtility.FromJson<ResourceConfig>(resourceJson); gm.Resources.Configure(gm);
            gm.Sim.Register(begin, SimPhase.World);
            if (on) for (int i = 0; i < Actors; i++) gm.Sim.Register(enemies[i], SimPhase.World);
            gm.Sim.Register(end, SimPhase.World);
            mode = on; runFrame = -1; done = false; previousLate = 0;
            current = new RunReport { order = (index + 1) + (on ? ":ON" : ":OFF"), enemySimulation = on,
                warmup = Warmup, samples = Samples, registeredEnemyActors = on ? Actors : 0,
                fixtureNote = "Actual Game scene; 25 of each EnemyKind, 50 moving/50 attacking; buildings are HQ+49 mixed real prefabs; HP clone100000; world directors/waves stopped; player is a noncombat streaming viewer; planet spin fixed0; no model/renderer opt-out." };
            times = new double[Samples];
            GC.Collect(); running = true;
        }

        void EarlyFrame()
        {
            if (!running) return;
            runFrame++;
            int sample = runFrame - Warmup;
            float x = sample < 0 ? 0 : 720f * (1f - Mathf.Abs(sample / (Samples - 1f) * 2f - 1f));
            Vector3 viewer = NavTestTruth.Around(viewerOrigin, x, 0, gm.Planet.Radius);
            gm.Player.PlaceOnSurface(gm.Planet, gm.Planet.transform.TransformDirection(viewer));
            if (sample == 0)
            {
                for (int i = 0; i < Actors; i++) { sampleStarts[i] = enemies[i].Mover.LocalDirection; sampleAttacks[i] = enemies[i].AttackCount; current.moverSteps -= enemies[i].Mover.StepCount; }
                for (int i = 0; i < Buildings; i++) sampleHealth[i] = buildings[i].HitPoints;
                startDamage = gm.Stats.BuildingDamageTaken;
                collectionStart = GC.CollectionCount(0); counters.Reset(); scope.Reset(); scope.Capture = true;
            }
        }
        void LateFrame()
        {
            if (!running) return;
            long now = Stopwatch.GetTimestamp();
            int sample = runFrame - Warmup;
            if (sample < 0) { previousLate = now; return; }
            times[sample] = (now - previousLate) * 1000d / Stopwatch.Frequency; previousLate = now;
            counters.Sample();
            int active = Enemy.Active.Count, count = Building.All.Count;
            current.minActors = Math.Min(current.minActors, active); current.maxActors = Math.Max(current.maxActors, active);
            current.minBuildings = Math.Min(current.minBuildings, count); current.maxBuildings = Math.Max(current.maxBuildings, count);
            ResourceField field = gm.Resources;
            current.built += field.BuiltLastFrame; current.retired += field.RetiredLastFrame;
            current.maxCellWork = Math.Max(current.maxCellWork, field.BuiltLastFrame + field.RetiredLastFrame);
            current.minLoadedNodes = Math.Min(current.minLoadedNodes, field.LoadedNodeCount);
            current.minVisibleResources = Math.Min(current.minVisibleResources, field.VisibleInstanceCount);
            current.minResourceDraws = Math.Min(current.minResourceDraws, field.DrawCallsLastFrame);
            current.streamMsMean += field.LastStreamingMs; current.streamMsMax = Math.Max(current.streamMsMax, field.LastStreamingMs);
            unchecked { current.traceHash = current.traceHash * 1099511628211UL ^ WorldHash.Hash(sample, BitConverter.SingleToInt32Bits(gm.Player.transform.localPosition.x), BitConverter.SingleToInt32Bits(gm.Player.transform.localPosition.y), BitConverter.SingleToInt32Bits(gm.Player.transform.localPosition.z)); }
            if (sample + 1 != Samples) return;
            scope.Capture = false;
            current.scopeFrames = scope.Frames; current.scopedCurrentThreadAllocations = scope.Allocations;
            current.scopeBoundaryAllThreadsBytes = scope.AllThreadsBytes; current.gcAllocMarkerNanoseconds = scope.MarkerNanoseconds;
            current.byteCounterResets = scope.ByteCounterResets;
            current.scopedEnemyMs = scope.Ticks * 1000d / Stopwatch.Frequency / Samples;
            current.minStepDt = scope.MinDt; current.maxStepDt = scope.MaxDt;
            current.gc0Collections = GC.CollectionCount(0) - collectionStart;
            current.statsBuildingDamage = gm.Stats.BuildingDamageTaken - startDamage;
            current.minimumMoverArc = double.PositiveInfinity;
            double expectedStats = startDamage;
            for (int i = 0; i < Actors; i++)
            {
                Enemy enemy = enemies[i];
                current.moverSteps += enemy.Mover.StepCount;
                if (enemy.Target != null && enemy.Target.IsAlive) current.targetedActors++;
                int attacks = enemy.AttackCount - sampleAttacks[i]; current.attackCount += attacks;
                if (attacks > 0) current.attackingActors++;
                current.damageFromAttackCounts += attacks * (double)fixture.enemy.Get(enemy.Archetype).damage;
                if (attackers[i])
                {
                    int victim = victimIndices[i];
                    if (mode) Assert.AreSame(buildings[victim], enemy.Target, "the fixed-load actor must still hit its assigned victim");
                    float damage = fixture.enemy.Get(enemy.Archetype).damage;
                    float before = ReplayHitPoints(FixtureHitPoints, damage, sampleAttacks[i]);
                    Assert.AreEqual(before, sampleHealth[victim], "independent warmup HP replay, actor " + i);
                    float remaining = before;
                    for (int hit = 0; hit < attacks; hit++)
                    {
                        float next = ReplayHitPoints(remaining, damage, 1);
                        float loss = remaining - next;
                        double sum = expectedStats + loss;
                        // At HP100000 these increments are binary fractions of1/128, and the
                        // bounded cumulative statistic is exactly representable. Prove each add
                        // is exact so this actor-order replay cannot hide an interleaving error.
                        Assert.AreEqual(loss, sum - expectedStats, "the independent statistics replay must be order-independent here");
                        Assert.AreEqual(expectedStats, sum - loss, "the independent statistics replay must be order-independent here");
                        expectedStats = sum; remaining = next;
                    }
                    current.damageFromRoundedHp += before - remaining;
                    Assert.AreEqual(remaining, buildings[victim].HitPoints, "per-victim sample HP replay, actor " + i);
                }
                else Assert.AreEqual(0, attacks, "the moving half of the original workload must not begin attacking");
                double moved = NavTestTruth.Distance(sampleStarts[i], enemy.Mover.LocalDirection, gm.Planet.Radius);
                if (moved > 1) current.movingActors++;
                if (!attackers[i])
                {
                    current.minimumMoverArc = Math.Min(current.minimumMoverArc, moved);
                    if (enemy.Mover.Mode == SurfaceMoveMode.Ground) current.minGroundMoverObstacles = Math.Min(current.minGroundMoverObstacles, enemy.Mover.ObstacleCount);
                    if (enemy.Mover.Reached) current.reachedMovers++;
                }
                current.recoveryRepaths += enemy.Mover.RecoveryRepathCount; current.recoveryRelocations += enemy.Mover.RecoveryRelocationCount;
                current.recoveryAttempts += enemy.Mover.RecoveryAttemptCount;
                gm.Sim.Unregister(enemy); // 표본이 끝난 뒤다. 코루틴 재개전의추가1프레임이피해/이동을더하지않게한다.
            }
            for (int i = 0; i < Buildings; i++) current.actualBuildingHpLost += sampleHealth[i] - buildings[i].HitPoints;
            current.expectedStatsBuildingDamage = expectedStats - startDamage;
            current.streamMsMean /= Samples;
            running = false; done = true;
        }

        void ValidateRun()
        {
            FrameStats frame = FrameStats.From(times);
            current.meanMs = frame.Mean; current.p95Ms = frame.P95; current.p99Ms = frame.P99; current.maxMs = frame.Max;
            current.meanOver33_3ms = frame.Mean > 1000d / 30;
            PerfCounters.Reading gc = counters.Read("GcBytes", Samples), allocs = counters.Read("GcAllocs", Samples), draws = counters.Read("DrawCalls", Samples);
            PerfCounters.Reading batches = counters.Read("Batches", Samples), triangles = counters.Read("Triangles", Samples), shadows = counters.Read("ShadowCasters", Samples);
            Assert.IsTrue(gc.Valid && draws.Valid && batches.Valid && triangles.Valid && shadows.Valid);
            Assert.AreEqual(Samples, gc.Samples); Assert.AreEqual(Samples, draws.Samples); Assert.AreEqual(Samples, scope.Frames);
            Assert.AreEqual(0, current.byteCounterResets, "동기scope안에서바이트카운터가frame경계를넘어reset되면측정이무효다");
            current.wholeGcBytes = gc.PerFrameMean; current.wholeGcMax = gc.Max; current.wholeGcAllocs = allocs.PerFrameMean;
            current.draws = draws.PerFrameMean; current.batches = batches.PerFrameMean; current.triangles = triangles.PerFrameMean; current.shadows = shadows.PerFrameMean;
            current.mainThreadMs = counters.Read("MainThread", Samples).PerFrameMean;
            current.scriptUpdateMs = counters.Read("ScriptUpdate", Samples).PerFrameMean;
            current.physicsSyncMs = counters.Read("PhysicsSync", Samples).PerFrameMean;
            Assert.That(frame.Mean, Is.GreaterThan(0).And.LessThan(double.PositiveInfinity));
            Assert.Greater(current.draws, 0); Assert.Greater(current.triangles, 0);
            Assert.AreEqual(Actors, current.minActors); Assert.AreEqual(Actors, current.maxActors);
            Assert.AreEqual(Buildings, current.minBuildings); Assert.AreEqual(Buildings, current.maxBuildings);
            Assert.AreEqual(GameState.Playing, gm.State);
            Assert.AreEqual(mode ? Actors : 0, current.targetedActors);
            Assert.AreEqual(mode ? 50 : 0, current.movingActors);
            Assert.AreEqual(mode ? 50 : 0, current.attackingActors);
            Assert.AreEqual(mode ? 50L * Samples : 0L, current.moverSteps, "실제 이동기 스텝수로50개 이동 부하를 증명한다");
            Assert.AreEqual(0, current.reachedMovers);
            Assert.AreEqual(0, current.recoveryRepaths); Assert.AreEqual(0, current.recoveryRelocations); Assert.AreEqual(0, current.recoveryAttempts);
            Assert.AreEqual(Dt, current.minStepDt); Assert.AreEqual(Dt, current.maxStepDt);
            Assert.Greater(current.minLoadedNodes, 1000, "기존 NavPerf의 실제 숲 부하 수준을 유지한다");
            Assert.Greater(current.minVisibleResources, 0); Assert.Greater(current.minResourceDraws, 0);
            Assert.Greater(current.built, 0); Assert.Greater(current.retired, 0);
            Assert.LessOrEqual(current.maxCellWork, 2, "기존 ResourceField 생성+제거 프레임 예산");
            Assert.AreEqual(current.expectedStatsBuildingDamage, current.statsBuildingDamage, .01);
            Assert.AreEqual(current.damageFromRoundedHp, current.actualBuildingHpLost, .01);
            Assert.AreEqual(current.damageFromRoundedHp, current.expectedStatsBuildingDamage, .01);
            if (mode) { Assert.Greater(current.attackCount, 0); Assert.Greater(current.actualBuildingHpLost, 0); Assert.Greater(current.minGroundMoverObstacles, 0); }
            else { Assert.AreEqual(0, current.attackCount); Assert.AreEqual(0, current.actualBuildingHpLost); }
            for (int i = 0; i < Actors; i++)
            {
                Assert.IsFalse(enemies[i].Mover.RecoveryAllowed);
                Assert.IsTrue(enemies[i].IsPresent); Assert.IsTrue(enemies[i].enabled); Assert.IsTrue(enemies[i].gameObject.activeInHierarchy);
                MeshRenderer[] renderers = enemies[i].GetComponentsInChildren<MeshRenderer>();
                for (int r = 0; r < renderers.Length; r++) if (renderers[r].enabled && renderers[r].gameObject.activeInHierarchy) current.enabledActorMeshes++;
            }
            Assert.AreEqual(actorMeshes, current.enabledActorMeshes, "OFF도동일한100개적의몸체메시를유지한다");
            // 새 전투 범위의 할당값은 그대로 보고한다. 기존 warmed navigation GC0 판정은 별도 원본 시험이 유지한다.
        }

        static float ReplayHitPoints(float initial, float damage, int attacks)
        {
            float hp = initial;
            for (int i = 0; i < attacks; i++)
            {
                // Independent IEEE single rounding, without calling Building.TakeHit/HealthMath.
                double next = (double)hp - damage;
                hp = next <= 0 ? 0 : (float)next;
            }
            return hp;
        }

        [TestCase(.1f, 6, .609375f)]
        [TestCase(.12f, 5, .5859375f)]
        [TestCase(.18f, 6, 1.078125f)]
        [TestCase(.216f, 5, 1.09375f)]
        [TestCase(.2f, 6, 1.21875f)]
        [TestCase(.24f, 5, 1.2109375f)]
        [TestCase(.5f, 6, 3f)]
        [TestCase(6f, 6, 36f)]
        [TestCase(10f, 5, 50f)]
        public void HighHpFixtureDamageReplayPreservesPerHitFloatRounding(float damage, int attacks, float actualLoss)
        {
            Assert.AreEqual(actualLoss, FixtureHitPoints - ReplayHitPoints(FixtureHitPoints, damage, attacks));
        }
        void LogEnvironment(string phase, long allocations, long bytes)
        {
            Metric.Log("[P5S8PERF] " + JsonUtility.ToJson(new EnvironmentReport
            {
                phase = phase, cpu = SystemInfo.processorType, gpu = SystemInfo.graphicsDeviceName, graphicsApi = SystemInfo.graphicsDeviceType.ToString(),
                cpuThreads = SystemInfo.processorCount, unityProcesses = ProcessCount("Unity"), robloxProcesses = ProcessCount("RobloxPlayerBeta"),
                actors = Actors, buildings = Buildings, width = 1280, height = 720, dt = Dt, hpFixture = FixtureHitPoints,
                treesPerHectare = fixture.resources.treesPerHectare, orePerHectare = fixture.resources.orePerHectare,
                positiveControlAllocations = allocations, positiveControlBytes = bytes,
                positiveControlMarkerNanoseconds = scope.PositiveMarkerNanoseconds, threadByteApiControl = scope.ThreadApiControlBytes,
                emptyScopeAllThreadsBytes = scope.EmptyControlBytes, emptyScopeCurrentThreadAllocations = scope.EmptyControlAllocations,
                allocationMarkerUnit = scope.MarkerUnit.ToString(), allocationByteUnit = scope.ByteUnit.ToString(),
                scope = "World BeginProbe -> registered actual Enemy100 -> EndProbe, including registry dispatch; OFF removes only Enemy registrations, actor components/renderers remain enabled.",
                criterion = "Existing 33.3ms warning only; no new CPU/GC performance threshold. Count is current-thread allocation events; bytes are all-thread immediate counter delta, not marker timing or Enemy-only bytes. Actual workload/render/streaming/64KiB byte-and-event positive-control assertions required; existing NavPerf retains its GC0 requirement."
            }));
        }
        static int ProcessCount(string name)
        {
            Process[] processes = Process.GetProcessesByName(name); int count = processes.Length;
            foreach (Process process in processes) process.Dispose();
            return count;
        }
    }
}
