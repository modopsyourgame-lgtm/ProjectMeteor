using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>동작을 바꾸지 않고 기존 R2의 세 실패 경로와 새 출발 대조군을 관찰한다.</summary>
    public sealed class SurfaceNavTracePlayTests
    {
        const float H = .1f;
        static readonly Vector3 RecordedGoal = new Vector3(.0261769611f, .999657333f, 0);
        TestWorld world;

        [TearDown] public void Cleanup() => world?.Dispose();

        [TestCase(64, .746002853f, .591678321f, -.305608422f)]
        [TestCase(72, .110045195f, .975816309f, .18887192f)]
        [TestCase(79, -.620698214f, .783472657f, -.0300723705f)]
        public void TraceFreshEndpoint_ControlDoesNotClaimToReplayTheHistoricalMoverState(int sample, float x, float y, float z)
        {
            world = TestWorld.Create(c => c.resources.spawnClearRadius = 0, withResources: true);
            Assert.IsNotNull(world.SpawnHeadquarters(RecordedGoal));
            Assert.AreEqual(1, Building.All.Count);
            AssertDefaults();
            Vector3 start = new Vector3(x, y, z);
            LogActualResources("fresh", sample, start);
            Replay("fresh", sample, start, RecordedGoal, 6.3f, 200);
        }

        [TestCase(64, .908537686f, -.182170585f, -.375996232f)]
        [TestCase(72, .380116493f, -.317513347f, .86873281f)]
        [TestCase(79, -.986882925f, -.15339151f, -.0503304601f)]
        [Timeout(600000)]
        public void TraceHistoricalGlobalRoute_ReplaysTheOriginalSelectionAndTravelInsteadOfInjectingPrivateHistory(int sample, float x, float y, float z)
        {
            world = TestWorld.Create(c => { c.planet.rotationSpeedDeg = 0; c.resources.spawnClearRadius = 0; },
                withResources: true, withHeadquarters: true);
            AssertDefaults();
            Headquarters hq = world.Gm.Headquarters;
            Assert.IsNotNull(hq);
            Planet body = world.Planet;
            Vector3 goal = body.transform.InverseTransformPoint(hq.transform.position).normalized;
            Assert.Less(NavTestTruth.Distance(goal, RecordedGoal, body.Radius), .001,
                "원래 실패 로그와 다른 본부 방향이면 같은 경로 재현이라고 주장하지 않는다");
            world.Fund(50000, 50000);
            int ordinal = 0;
            foreach (BuildingKind kind in Enum.GetValues(typeof(BuildingKind)))
            {
                if (kind == BuildingKind.Headquarters) continue;
                float angle = ordinal++ * Mathf.PI * 2 / 16;
                Vector3 direction = NavTestTruth.Around(goal, Mathf.Cos(angle) * 220, Mathf.Sin(angle) * 220, body.Radius);
                Placement placement = world.Gm.Buildings.EvaluateAt(body, body.transform.TransformPoint(direction * body.Radius), Vector3.forward, null, kind);
                Assert.IsTrue(placement.IsValid, kind + ": " + placement.Result);
                Assert.IsNotNull(world.Gm.Buildings.Place(kind, placement));
            }
            Assert.AreEqual(17, Building.All.Count);
            Assert.AreEqual(0, world.Gm.Resources.LoadedCellCount);

            // 원래 100개 전체를 같은 순서로 선정한다. 요청한 경로만 이후 이동하며 실패 표본을 재추출하지 않는다.
            var starts = new Vector3[100];
            var random = new System.Random(20261031);
            var nearby = new List<ResourceObstacle>();
            int attempts = 0, rejected = 0, north = 0, farHemisphere = 0;
            double totalInitial = 0, farthest = 0;
            for (int i = 0; i < starts.Length;)
            {
                Assert.Less(++attempts, 10000);
                Vector3 start = RandomDirection(random);
                bool occupied = false;
                foreach (Building building in Building.All)
                {
                    Vector3 center = body.transform.InverseTransformPoint(building.transform.position).normalized;
                    if (NavTestTruth.Distance(start, center, body.Radius) < building.FootprintRadius + world.Config.nav.agentRadius + world.Config.nav.clearance)
                    { occupied = true; break; }
                }
                world.Gm.Resources.QueryObstacles(body, body.transform.TransformPoint(start * body.Radius),
                    world.Config.nav.agentRadius + world.Config.nav.clearance, nearby);
                if (occupied || nearby.Count > 0) { rejected++; continue; }
                starts[i++] = start;
                double distance = NavTestTruth.Distance(start, goal, body.Radius);
                totalInitial += distance; farthest = Math.Max(farthest, distance);
                if (start.y > 0) north++;
                if (distance > Math.PI * body.Radius * .5) farHemisphere++;
            }
            Assert.AreEqual(110, attempts); Assert.AreEqual(10, rejected);
            Assert.AreEqual(47, north); Assert.AreEqual(53, farHemisphere);
            Vector3 selected = starts[sample - 1];
            Assert.AreEqual(new Vector3(x, y, z), selected, "원래 로그의 출발 방향과 float 성분까지 일치한다");
            Metric.Log(FormattableString.Invariant($"Nav trace historical selection case{sample}: seed20261031/count100/attempts{attempts}/rejected{rejected}/north{north}/far{farHemisphere}, meanInitial{totalInitial / 100:G17}m/max{farthest:G17}m, selected{V(selected)}, HQ{V(goal)}, buildings{Building.All.Count}, SunForward{(RenderSettings.sun != null ? V(RenderSettings.sun.transform.forward) : "<null>")}; selected-route travel only, no fabricated private history, not a 100-route gate."));
            LogActualResources("historical", sample, selected);
            float stop = hq.FootprintRadius + world.Config.nav.agentRadius + world.Config.nav.clearance;
            double direct = NavTestTruth.Distance(selected, goal, body.Radius);
            double limit = 2.5 * (direct - stop) / world.Config.nav.groundSpeed + 60;
            Replay("historical", sample, selected, goal, stop, (int)Math.Ceiling(limit / H));
        }

        void AssertDefaults()
        {
            Assert.AreEqual(20261029, world.Config.resources.seed);
            Assert.IsTrue(world.Config.resources.enabled);
            Assert.AreEqual(4f, world.Config.nav.groundSpeed);
            Assert.AreEqual(.5f, world.Config.nav.agentRadius);
            Assert.AreEqual(.1f, world.Config.nav.clearance);
            Assert.AreEqual(3f, world.Config.nav.stuckSeconds);
            Assert.AreEqual(.5f, world.Config.nav.progressDistance);
            Assert.AreEqual(1f, world.Config.nav.repathSeconds);
            Assert.AreEqual(.1f, world.Config.nav.maxSubstepSeconds);
        }

        void LogActualResources(string arm, int sample, Vector3 start)
        {
            var nearby = new List<ResourceObstacle>();
            world.Gm.Resources.QueryObstacles(world.Planet, world.Planet.transform.TransformPoint(start * world.Planet.Radius), 50, nearby);
            int trees = 0, ores = 0; double closest = double.PositiveInfinity;
            foreach (ResourceObstacle obstacle in nearby)
            {
                if (obstacle.Radius == world.Config.resources.treeRadius) trees++;
                else if (obstacle.Radius == world.Config.resources.oreRadius) ores++;
                closest = Math.Min(closest, NavTestTruth.Distance(start, obstacle.LocalDirection, world.Planet.Radius));
            }
            Assert.Greater(trees, 0);
            Metric.Log(FormattableString.Invariant($"Nav trace actual field {arm}/case{sample}: query{nearby.Count}/trees{trees}/ore{ores}/closest{closest:G17}m, source ResourceField/default seed, loaded{world.Gm.Resources.LoadedCellCount}."));
        }

        void Replay(string arm, int sample, Vector3 start, Vector3 goal, float stop, int maximumSteps)
        {
            SurfaceMover mover = NavTestTruth.CreateMover(world, world.Planet, start);
            mover.SetDestination(goal, stop);
            var capture = new TraceCapture(world.Planet.Radius, world.Config.nav.stuckSeconds);
            var sweep = new NavIndependentSweep(world, world.Planet);
            var stopped = new NavMotionWindow(); stopped.Push(mover.LocalDirection, world.Planet.Radius);
            mover.Trace = capture.Observe;
            double elapsed = 0, actualPath = 0;
            bool hadStop = false;
            int executed = 0;
            try
            {
                for (; executed < maximumSteps && !mover.Reached; executed++)
                {
                    Vector3 before = mover.LocalDirection;
                    elapsed += H; world.Gm.SetPlayTime(elapsed);
                    mover.SimStep(H);
                    actualPath += NavTestTruth.Distance(before, mover.LocalDirection, world.Planet.Radius);
                    sweep.Check(before, mover.LocalDirection);
                    hadStop |= stopped.Push(mover.LocalDirection, world.Planet.Radius);
                }
            }
            finally { mover.Trace = null; }
            capture.Dump(arm, sample);
            SurfaceMoverTrace final = mover.TraceSnapshot;
            double net = NavTestTruth.Distance(start, goal, world.Planet.Radius) - NavTestTruth.Distance(mover.LocalDirection, goal, world.Planet.Radius);
            Metric.Log(FormattableString.Invariant($"Nav trace diagnostic result {arm}/case{sample}: executed{executed}/{maximumSteps}, elapsed{elapsed:G17}s, actualPath{actualPath:G17}m/netHQ{net:G17}m, final{V(mover.LocalDirection)}, reached{mover.Reached}/remaining{mover.RemainingDistance:G9}m/stopped10s{hadStop}, searches{mover.PathSearchCount}/stuck{mover.StuckSeconds:G9}/physicalEgress{mover.DepenetrationStepCount}/planningEgress{mover.PlanningEgressStepCount}, independentChecks building{sweep.BuildingChecks}/resource{sweep.ResourceChecks}, penetrations{sweep.BuildingPenetrations}/{sweep.ResourcePenetrations}, minGap{sweep.MinimumGap:G17}m; diagnostic observations, no arrival assertion removed from existing correctness tests."));
            Metric.Log("Nav trace final " + arm + "/case" + sample + ": " + Format(final, world.Planet.Radius));
            Assert.Greater(executed, 0);
            Assert.AreEqual(executed, mover.StepCount);
            Assert.AreEqual(executed, capture.Count(SurfaceMoverTraceStage.StepStart));
            Assert.AreEqual(executed, capture.Count(SurfaceMoverTraceStage.StepEnd));
            Assert.Greater(capture.Count(SurfaceMoverTraceStage.PathInstalled), 0, "관찰할 실제 경로가 적어도 한 번 설치됐다");
            Assert.AreEqual(0, capture.ImmediateStuckCancels,
                "새 경로의 첫 실제 걸음 뒤에 이전 정체 시계로 같은 경로를 바로 취소하면 안 된다");
            Assert.Greater(sweep.ResourceChecks, 0);
            Assert.AreEqual(0, sweep.ResourcePenetrations); Assert.AreEqual(0, sweep.BuildingPenetrations);
            Assert.AreEqual(0, world.Gm.Resources.LoadedCellCount);
        }

        sealed class TraceCapture
        {
            sealed class Window
            {
                public string Label;
                public long Trigger, Last;
                public readonly List<SurfaceMoverTrace> Events = new List<SurfaceMoverTrace>();
            }
            readonly double radius;
            readonly float threshold;
            readonly SurfaceMoverTrace[] recent = new SurfaceMoverTrace[128];
            readonly List<Window> windows = new List<Window>();
            readonly int[] stages = new int[Enum.GetValues(typeof(SurfaceMoverTraceStage)).Length];
            readonly int[] reasons = new int[Enum.GetValues(typeof(SurfaceMoverPathCancelReason)).Length];
            int recentCount, recentNext, staleInstalls, immediateStuckCancels;
            bool firstInstall, firstStaleInstall, firstStuckCancel;
            long lastInstallTick = -100;
            int lastInstallGeneration;
            Vector3 lastInstallPosition;
            double minimumImmediateTravel = double.PositiveInfinity;

            public TraceCapture(double radius, float threshold) { this.radius = radius; this.threshold = threshold; }
            public int Count(SurfaceMoverTraceStage stage) => stages[(int)stage];
            public int ImmediateStuckCancels => immediateStuckCancels;

            public void Observe(SurfaceMoverTrace value)
            {
                stages[(int)value.Stage]++;
                recent[recentNext] = value; recentNext = (recentNext + 1) % recent.Length;
                recentCount = Math.Min(recent.Length, recentCount + 1);
                foreach (Window window in windows)
                    if (value.Tick <= window.Last) window.Events.Add(value);
                if (value.Stage == SurfaceMoverTraceStage.PathInstalled)
                {
                    lastInstallTick = value.Tick; lastInstallGeneration = value.PathGeneration; lastInstallPosition = value.After;
                    if (!firstInstall) { firstInstall = true; StartWindow("first-path-install", value.Tick); }
                    if (value.StuckSeconds >= threshold)
                    {
                        staleInstalls++;
                        if (!firstStaleInstall) { firstStaleInstall = true; StartWindow("first-install-with-old-stuck-clock", value.Tick); }
                    }
                }
                if (value.Stage != SurfaceMoverTraceStage.PathCancelled) return;
                reasons[(int)value.Reason]++;
                if (value.Reason != SurfaceMoverPathCancelReason.StuckGuard) return;
                if (!firstStuckCancel) { firstStuckCancel = true; StartWindow("first-stuck-guard-cancel", value.Tick); }
                if (value.PathGeneration == lastInstallGeneration && value.Tick == lastInstallTick + 1)
                {
                    immediateStuckCancels++;
                    minimumImmediateTravel = Math.Min(minimumImmediateTravel, NavTestTruth.Distance(lastInstallPosition, value.After, radius));
                }
            }

            void StartWindow(string label, long trigger)
            {
                foreach (Window old in windows)
                    if (old.Trigger == trigger) { old.Label += "+" + label; return; }
                var window = new Window { Label = label, Trigger = trigger, Last = trigger + 4 };
                for (int i = 0; i < recentCount; i++)
                {
                    SurfaceMoverTrace value = recent[(recentNext - recentCount + i + recent.Length) % recent.Length];
                    if (value.Tick >= trigger - 2) window.Events.Add(value);
                }
                windows.Add(window);
            }

            public void Dump(string arm, int sample)
            {
                string prefix = arm + "/case" + sample;
                Metric.Log(FormattableString.Invariant($"Nav trace counts {prefix}: starts{Count(SurfaceMoverTraceStage.StepStart)}/ends{Count(SurfaceMoverTraceStage.StepEnd)}/installs{Count(SurfaceMoverTraceStage.PathInstalled)}/failedSearches{Count(SurfaceMoverTraceStage.PathSearchFailed)}/progressResets{Count(SurfaceMoverTraceStage.ProgressReset)}, installsWithStuckAtLeast{threshold:G9}={staleInstalls}, sameGenerationNextTickStuckCancels{immediateStuckCancels}, minimumInstallToCancelTravel{minimumImmediateTravel:G17}m."));
                foreach (SurfaceMoverPathCancelReason reason in Enum.GetValues(typeof(SurfaceMoverPathCancelReason)))
                    if (reasons[(int)reason] > 0) Metric.Log("Nav trace cancellation count " + prefix + ": " + reason + "=" + reasons[(int)reason]);
                foreach (Window window in windows)
                {
                    Metric.Log("Nav trace window " + prefix + ": " + window.Label + ", trigger" + window.Trigger + ", pre2/post4 ticks; no private-state injection.");
                    foreach (SurfaceMoverTrace value in window.Events) Metric.Log("Nav trace tick " + prefix + ": " + Format(value, radius));
                }
            }
        }

        static string Format(SurfaceMoverTrace value, double radius)
            => FormattableString.Invariant($"tick{value.Tick}/elapsed{value.ElapsedSeconds:G17}s/{value.Stage}/{value.Reason}, gen{value.PathGeneration}/age{value.PathAge:G17}s/path{value.PathIndex}/{value.PathCount}/search{value.PathSearchCount}, dt{value.StepSeconds:G9}, before{V(value.Before)}/after{V(value.After)}/motion{NavTestTruth.Distance(value.Before, value.After, radius):G17}m, heading{V(value.Heading)}/desired{V(value.Desired)}, progressOrigin{V(value.ProgressOrigin)}/originDistance{NavTestTruth.Distance(value.ProgressOrigin, value.After, radius):G17}m, stuck{value.StuckSeconds:G9}/noGoal{value.NoGoalProgress:G9}/repath{value.RepathRemaining:G9}/best{value.BestRemaining:G9}/remaining{value.RemainingDistance:G9}, destination{V(value.Destination)}/waypoint{V(value.Waypoint)}, pathStuck{value.PathStuckSeconds:G9}/pathProgress{value.PathProgressDistance:G9}/goalStuck{value.GoalStuckSeconds:G9}/goalEpisodes{value.GoalStuckCount}/recoveryRepaths{value.RecoveryRepathCount}/relocations{value.RecoveryRelocationCount}/relocationDistance{value.RecoveryRelocationDistance:G17}m");

        static string V(Vector3 value) => FormattableString.Invariant($"({value.x:G9},{value.y:G9},{value.z:G9})");
        static Vector3 RandomDirection(System.Random random)
        {
            double y = 2 * random.NextDouble() - 1, phi = random.NextDouble() * Math.PI * 2, horizontal = Math.Sqrt(1 - y * y);
            return new Vector3((float)(horizontal * Math.Cos(phi)), (float)y, (float)(horizontal * Math.Sin(phi))).normalized;
        }
    }
}
