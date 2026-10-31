using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    // 런타임 SurfaceNav/Navigation을 쓰지 않는 구면 거리와 연속 관통 판정.
    internal static class NavTestTruth
    {
        struct D
        {
            public double X, Y, Z;
            public D(double x, double y, double z) { X = x; Y = y; Z = z; }
            public D(Vector3 v) : this(v.x, v.y, v.z) { }
            public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
            public D Unit { get { double n = Length; return n > 0 ? new D(X / n, Y / n, Z / n) : default; } }
            public static D Cross(D a, D b) => new D(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
            public static double Dot(D a, D b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
            public static D operator -(D a, D b) => new D(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
            public static D operator *(D a, double s) => new D(a.X * s, a.Y * s, a.Z * s);
        }
        static double Angle(D a, D b) => Math.Atan2(D.Cross(a, b).Length, D.Dot(a, b));
        public static double Distance(Vector3 a, Vector3 b, double radius) => Angle(new D(a), new D(b)) * radius;
        public static double SweptDistance(Vector3 a, Vector3 b, Vector3 point, double radius)
        {
            D first = new D(a).Unit, last = new D(b).Unit, center = new D(point).Unit;
            double minimum = Math.Min(Angle(first, center), Angle(last, center));
            D normal = D.Cross(first, last);
            if (normal.Length < 1e-12) return minimum * radius;
            normal = normal.Unit;
            D nearest = (center - normal * D.Dot(center, normal)).Unit;
            if (nearest.Length > 0 && Angle(first, nearest) + Angle(nearest, last) <= Angle(first, last) + 1e-10)
                minimum = Math.Min(minimum, Angle(center, nearest));
            return minimum * radius;
        }
        public static Vector3 Around(Vector3 up, float x, float z, float radius)
        {
            Vector3 forward = Vector3.ProjectOnPlane(Vector3.forward, up).normalized;
            if (forward.sqrMagnitude < .5f) forward = Vector3.ProjectOnPlane(Vector3.right, up).normalized;
            Vector3 right = Vector3.Cross(up, forward).normalized;
            Vector3 tangent = right * x + forward * z;
            float meters = tangent.magnitude;
            return meters == 0 ? up.normalized : Quaternion.AngleAxis(meters / radius * Mathf.Rad2Deg, Vector3.Cross(up, tangent).normalized) * up;
        }
        public static SurfaceMover CreateMover(TestWorld world, CelestialBody body, Vector3 direction, SurfaceMoveMode mode = SurfaceMoveMode.Ground)
        {
            var go = new GameObject("Navigation test mover");
            world.Track(go);
            SurfaceMover mover = go.AddComponent<SurfaceMover>();
            mover.ExternallyDriven = true;
            mover.RecoveryAllowed = false; // 도달·관통 회귀는 안전 순간이동 없이 실제 이동만 검증한다.
            mover.Configure(world.Gm, body, direction, mode);
            return mover;
        }
    }

    // 10초 창을 매 스텝 비교한다. 목표 거리의 일시적인 악화는 정지로 세지 않는다.
    internal sealed class NavMotionWindow
    {
        const int Capacity = 101; // .1초 간격의10게임초, 양 끝 포함
        readonly Vector3[] positions = new Vector3[Capacity];
        readonly int[][] minima = { new int[Capacity], new int[Capacity], new int[Capacity] };
        readonly int[][] maxima = { new int[Capacity], new int[Capacity], new int[Capacity] };
        readonly int[] minHead = new int[3], minTail = new int[3], maxHead = new int[3], maxTail = new int[3];
        int index;
        public void Reset() { index = 0; Array.Clear(minHead, 0, 3); Array.Clear(minTail, 0, 3); Array.Clear(maxHead, 0, 3); Array.Clear(maxTail, 0, 3); }
        public bool Push(Vector3 position, float radius)
        {
            positions[index % Capacity] = position;
            double spanSquared = 0;
            for (int axis = 0; axis < 3; axis++)
            {
                int[] low = minima[axis], high = maxima[axis];
                while (minHead[axis] < minTail[axis] && low[minHead[axis] % Capacity] <= index - Capacity) minHead[axis]++;
                while (maxHead[axis] < maxTail[axis] && high[maxHead[axis] % Capacity] <= index - Capacity) maxHead[axis]++;
                while (minHead[axis] < minTail[axis] && positions[low[(minTail[axis] - 1) % Capacity] % Capacity][axis] >= position[axis]) minTail[axis]--;
                while (maxHead[axis] < maxTail[axis] && positions[high[(maxTail[axis] - 1) % Capacity] % Capacity][axis] <= position[axis]) maxTail[axis]--;
                low[minTail[axis]++ % Capacity] = index;
                high[maxTail[axis]++ % Capacity] = index;
                double span = (positions[high[maxHead[axis] % Capacity] % Capacity][axis] - positions[low[minHead[axis] % Capacity] % Capacity][axis]) * radius;
                spanSquared += span * span;
            }
            return index++ >= 100 && spanSquared <= .25 * .25;
        }
    }

    // 위치 이동폭과 독립인 목표 방향 순진행 검사. 같은 두 지점을 왕복해도 검출한다.
    internal sealed class NavGoalMotionWindow
    {
        readonly double[] distances;
        int index;
        public NavGoalMotionWindow(float seconds, float step) { distances = new double[(int)Math.Ceiling(seconds / step) + 1]; }
        public void Reset() => index = 0;
        public bool Push(Vector3 position, Vector3 goal, float radius)
        {
            double current = NavTestTruth.Distance(position, goal, radius);
            int window = distances.Length - 1;
            bool stuck = index >= window && distances[(index - window) % distances.Length] - current <= .0001;
            distances[index++ % distances.Length] = current;
            return stuck;
        }
    }

    internal sealed class NavIndependentSweep
    {
        readonly TestWorld world;
        readonly CelestialBody body;
        readonly List<NavObstacle> buildings = new List<NavObstacle>();
        readonly List<ResourceObstacle> resources = new List<ResourceObstacle>();
        readonly List<ChunkId> cells = new List<ChunkId>();
        readonly List<ResourceNode> nodes = new List<ResourceNode>();
        Vector3 resourceCenter;
        bool hasResources;
        public long BuildingChecks, ResourceChecks, TreeObservations, OreObservations;
        public int BuildingPenetrations, ResourcePenetrations;
        public double MinimumGap = double.PositiveInfinity;
        public NavIndependentSweep(TestWorld world, CelestialBody body)
        {
            this.world = world; this.body = body;
            foreach (Building building in Building.All)
                if (building.Body == body && !building.IsDestroyed)
                    buildings.Add(new NavObstacle(body.transform.InverseTransformPoint(building.transform.position).normalized, building.FootprintRadius));
        }
        public void ResetResourceWindow() => hasResources = false;
        public void Check(Vector3 from, Vector3 to)
        {
            float distance = (float)NavTestTruth.Distance(from, to, body.Radius);
            float agent = world.Config.nav.agentRadius + world.Config.nav.clearance;
            foreach (NavObstacle obstacle in buildings)
            {
                float reach = obstacle.Radius + agent + distance + .01f;
                if ((obstacle.LocalDirection - from).sqrMagnitude * body.Radius * body.Radius > reach * reach) continue;
                BuildingChecks++;
                double gap = NavTestTruth.SweptDistance(from, to, obstacle.LocalDirection, body.Radius) - obstacle.Radius - agent;
                MinimumGap = Math.Min(MinimumGap, gap);
                if (gap < -.005) BuildingPenetrations++;
            }
            if (world.Gm.Resources == null || !world.Config.resources.enabled) return;
            if (!hasResources || NavTestTruth.Distance(resourceCenter, from, body.Radius) >= 5)
            {
                resources.Clear();
                if (body is Asteroid) { cells.Clear(); cells.Add(ResourceField.AsteroidCellId); }
                else ResourceMath.CellsInCap(from, (12.0 + Math.Max(world.Config.resources.treeRadius, world.Config.resources.oreRadius)) / body.Radius, world.Config.resources.cellDepth, cells);
                foreach (ChunkId cell in cells)
                {
                    world.Gm.Resources.GetNodes(body, cell, nodes);
                    foreach (ResourceNode node in nodes)
                    {
                        if (NavTestTruth.Distance(from, node.LocalDirection, body.Radius) > 12 + node.Radius) continue;
                        resources.Add(new ResourceObstacle(node.LocalDirection, node.Radius));
                        if (node.Kind == ResourceKind.Wood) TreeObservations++;
                        else OreObservations++;
                    }
                }
                resourceCenter = from; hasResources = true;
            }
            foreach (ResourceObstacle obstacle in resources)
            {
                float reach = obstacle.Radius + agent + distance + .01f;
                if ((obstacle.LocalDirection - from).sqrMagnitude * body.Radius * body.Radius > reach * reach) continue;
                ResourceChecks++;
                double gap = NavTestTruth.SweptDistance(from, to, obstacle.LocalDirection, body.Radius) - obstacle.Radius - agent;
                MinimumGap = Math.Min(MinimumGap, gap);
                if (gap < -.005) ResourcePenetrations++;
            }
        }
    }

    public class SurfaceMoverPlayTests
    {
        TestWorld world;
        const float H = .1f;
        [TearDown] public void Cleanup() => world?.Dispose();

        static Vector3 RandomDirection(System.Random random)
        {
            double y = 2 * random.NextDouble() - 1, phi = random.NextDouble() * Math.PI * 2, horizontal = Math.Sqrt(1 - y * y);
            return new Vector3((float)(horizontal * Math.Cos(phi)), (float)y, (float)(horizontal * Math.Sin(phi))).normalized;
        }

        static string DiagnosticVector(Vector3 value) => FormattableString.Invariant($"({value.x:G9},{value.y:G9},{value.z:G9})");

        [Test]
        public void IndependentTenSecondWindow_DetectsAnActuallyStoppedPositiveControl_ButNotAMovingLoop()
        {
            var window = new NavMotionWindow();
            for (int i = 0; i < 100; i++) Assert.IsFalse(window.Push(Vector3.up, 6000));
            Assert.IsTrue(window.Push(Vector3.up, 6000), "양성대조: 실제위치가10초동안같으면정지다");
            window.Reset();
            for (int i = 0; i <= 100; i++)
            {
                float phase = i * Mathf.PI * 2 / 100;
                Vector3 position = NavTestTruth.Around(Vector3.up, Mathf.Cos(phase) * 5, Mathf.Sin(phase) * 5, 6000);
                Assert.IsFalse(window.Push(position, 6000), "10초후출발점에돌아왔어도그동안움직인경로는정지가아니다");
            }
        }

        [Test]
        public void IndependentContinuousOracle_ActuallyDetectsAThroughBuildingPositiveControl()
        {
            world = TestWorld.Create();
            world.SpawnTurret(Vector3.up);
            var sweep = new NavIndependentSweep(world, world.Planet);
            sweep.Check(NavTestTruth.Around(Vector3.up, 0, -10, world.Planet.Radius), NavTestTruth.Around(Vector3.up, 0, 10, world.Planet.Radius));
            Assert.AreEqual(1, sweep.BuildingChecks);
            Assert.AreEqual(1, sweep.BuildingPenetrations, "검사기가항상0을반환하는거짓통과를방지한다");
            Assert.Less(sweep.MinimumGap, -3);
        }

        [Test]
        public void IndependentGoalWindow_DetectsPointFourMeterOscillation_AndAcceptsActualApproach()
        {
            var stalled = new NavGoalMotionWindow(10, H);
            var moving = new NavGoalMotionWindow(10, H);
            Vector3 goal = Vector3.up;
            for (int i = 0; i <= 300; i++)
            {
                bool detected = stalled.Push(NavTestTruth.Around(goal, 0, 100 + (i % 2) * .4f, 6000), goal, 6000);
                Assert.AreEqual(i >= 100, detected, ".4m 왕복은 위치폭.25m 정지검사와 달리 순진행0으로 검출한다");
                Assert.IsFalse(moving.Push(NavTestTruth.Around(goal, 0, 1000 - i * .4f, 6000), goal, 6000));
            }
            stalled.Reset();
            for (int i = 0; i < 100; i++) Assert.IsFalse(stalled.Push(Vector3.forward, goal, 6000));
            Assert.IsTrue(stalled.Push(Vector3.forward, goal, 6000));
        }

        [Test, Timeout(900000)]
        public void OneHundredUniformWholePlanetStarts_ReachTheActualHeadquartersThroughRealUnloadedForest_WithZeroContinuousPenetration()
        {
            const int count = 100, seed = 20261031;
            world = TestWorld.Create(c => { c.planet.rotationSpeedDeg = 0; c.resources.spawnClearRadius = 0; }, withResources: true, withHeadquarters: true);
            Headquarters hq = world.Gm.Headquarters;
            Assert.IsNotNull(hq);
            Planet body = world.Planet;
            Vector3 goal = body.transform.InverseTransformPoint(hq.transform.position).normalized;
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
            Assert.AreEqual(17, Building.All.Count, "본부 외 모든 종류를220m 고리에 두어 본부 접근환을 막지 않는다");
            Assert.IsTrue(world.Config.resources.enabled);
            Assert.AreEqual(0, world.Gm.Resources.LoadedCellCount, "모든 경로는 렌더 링 밖 동기 장애물 조회를 사용한다");
            var starts = new Vector3[count];
            var random = new System.Random(seed);
            var nearby = new List<ResourceObstacle>();
            int attempts = 0, rejected = 0, north = 0, farHemisphere = 0;
            double initialTotal = 0, farthest = 0;
            for (int i = 0; i < count;)
            {
                Assert.Less(++attempts, 10000, "불법 시작점만 사전 재추출한다");
                Vector3 start = RandomDirection(random);
                bool occupied = false;
                foreach (Building building in Building.All)
                {
                    Vector3 center = body.transform.InverseTransformPoint(building.transform.position).normalized;
                    if (NavTestTruth.Distance(start, center, body.Radius) < building.FootprintRadius + world.Config.nav.agentRadius + world.Config.nav.clearance) { occupied = true; break; }
                }
                world.Gm.Resources.QueryObstacles(body, body.transform.TransformPoint(start * body.Radius), world.Config.nav.agentRadius + world.Config.nav.clearance, nearby);
                if (occupied || nearby.Count > 0) { rejected++; continue; }
                starts[i++] = start;
                double distance = NavTestTruth.Distance(start, goal, body.Radius);
                initialTotal += distance; farthest = Math.Max(farthest, distance);
                if (start.y > 0) north++;
                if (distance > Math.PI * body.Radius * .5) farHemisphere++;
            }
            Assert.That(north, Is.InRange(25, 75));
            Assert.That(farHemisphere, Is.InRange(25, 75));
            Assert.Greater(farthest, body.Radius * 2.7, "가까운100곳으로 바뀐 시험을 검출한다");
            Assert.That(initialTotal / count, Is.InRange(body.Radius * 1.2, body.Radius * 1.95));
            SurfaceMover mover = NavTestTruth.CreateMover(world, body, starts[0]);
            var sweep = new NavIndependentSweep(world, body);
            var stopped = new NavMotionWindow();
            var goalStopped = new NavGoalMotionWindow(world.Config.nav.goalStallSeconds, H);
            var times = new double[count];
            int reached = 0, stoppedRoutes = 0, invalidArrival = 0, zeroStepRoutes = 0;
            int goalStoppedRoutes = 0, runtimeGoalStalls = 0, safetyRepaths = 0, safetyRelocations = 0;
            double totalTime = 0, totalPath = 0, maximumLimit = 0;
            float stop = hq.FootprintRadius + world.Config.nav.agentRadius + world.Config.nav.clearance;
            string sunForward = RenderSettings.sun != null ? DiagnosticVector(RenderSettings.sun.transform.forward) : "<null>";
            Metric.Log(FormattableString.Invariant($"Nav global diagnostic setup: seed{seed}, SunForward={sunForward}, HQgoal{DiagnosticVector(goal)}, HQworld{DiagnosticVector(hq.transform.position)}, stop{stop:G9}, R{body.Radius:G9}, h{H:G9}"));
            for (int route = 0; route < count; route++)
            {
                mover.Configure(world.Gm, body, starts[route], SurfaceMoveMode.Ground);
                Assert.IsFalse(mover.RecoveryAllowed, "100개 도달 시험은 안전 복구를 꺼야 한다");
                mover.SetDestination(goal, stop);
                double direct = NavTestTruth.Distance(starts[route], goal, body.Radius);
                double limit = 2.5 * (direct - stop) / world.Config.nav.groundSpeed + 60;
                maximumLimit = Math.Max(maximumLimit, limit);
                int steps = (int)Math.Ceiling(limit / H);
                long firstStep = mover.StepCount;
                double elapsed = 0;
                bool hadStop = false;
                bool hadGoalStop = false;
                stopped.Reset(); stopped.Push(mover.LocalDirection, body.Radius); sweep.ResetResourceWindow();
                goalStopped.Reset(); goalStopped.Push(mover.LocalDirection, goal, body.Radius);
                for (int step = 0; step < steps && !mover.Reached; step++)
                {
                    Vector3 previous = mover.LocalDirection;
                    elapsed += H; world.Gm.SetPlayTime(elapsed);
                    mover.SimStep(H);
                    sweep.Check(previous, mover.LocalDirection);
                    totalPath += NavTestTruth.Distance(previous, mover.LocalDirection, body.Radius);
                    hadStop |= stopped.Push(mover.LocalDirection, body.Radius);
                    hadGoalStop |= goalStopped.Push(mover.LocalDirection, goal, body.Radius);
                }
                double final = NavTestTruth.Distance(mover.LocalDirection, goal, body.Radius);
                if (mover.Reached && final <= stop + .05 && final >= stop - .005) reached++;
                else invalidArrival++;
                if (mover.StepCount == firstStep) zeroStepRoutes++;
                if (hadStop) stoppedRoutes++;
                if (hadGoalStop) goalStoppedRoutes++;
                runtimeGoalStalls += mover.GoalStuckCount;
                safetyRepaths += mover.RecoveryRepathCount;
                safetyRelocations += mover.RecoveryRelocationCount;
                times[route] = elapsed; totalTime += elapsed;
                if (!mover.Reached || final > stop + .05 || final < stop - .005 || hadStop)
                {
                    Metric.Log(FormattableString.Invariant($"Nav failed route diagnostic: index0={route}, case1={route + 1}/100, start={DiagnosticVector(starts[route])}, final={DiagnosticVector(mover.LocalDirection)}, HQgoal={DiagnosticVector(goal)}, elapsed={elapsed:G17}, limit={limit:G17}, centerDistance={final:G17}, RemainingDistance={mover.RemainingDistance:G9}, Reached={mover.Reached}, stopped10s={hadStop}, PathSearchCount={mover.PathSearchCount}, StepCount={mover.StepCount}, StuckSeconds={mover.StuckSeconds:G9}, DepenetrationStepCount={mover.DepenetrationStepCount}, ObstacleCount={mover.ObstacleCount}, TotalDistance={mover.TotalDistance:G17}"));
                    var diagnosticObstacles = new List<NavObstacle>();
                    world.Gm.Navigation.QueryObstacles(body, mover.LocalDirection, world.Config.nav.queryRadius, diagnosticObstacles);
                    Metric.Log(FormattableString.Invariant($"Nav failed route end query: index0={route}, radius={world.Config.nav.queryRadius:G9}, count={diagnosticObstacles.Count}"));
                    for (int obstacleIndex = 0; obstacleIndex < diagnosticObstacles.Count; obstacleIndex++)
                    {
                        NavObstacle obstacle = diagnosticObstacles[obstacleIndex];
                        double centerDistance = NavTestTruth.Distance(mover.LocalDirection, obstacle.LocalDirection, body.Radius);
                        double goalDistance = NavTestTruth.Distance(goal, obstacle.LocalDirection, body.Radius);
                        Metric.Log(FormattableString.Invariant($"Nav failed route obstacle: index0={route}, obstacle={obstacleIndex}, local={DiagnosticVector(obstacle.LocalDirection)}, radius={obstacle.Radius:G9}, centerDistance={centerDistance:G17}, goalDistance={goalDistance:G17}"));
                    }
                    var debugFlags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                    object DebugField(string name) => typeof(SurfaceMover).GetField(name, debugFlags)?.GetValue(mover);
                    float DebugFloat(string name) => DebugField(name) is float value ? value : float.NaN;
                    var debugPath = DebugField("path") as List<Vector3>;
                    object debugPathIndex = DebugField("pathIndex");
                    Vector3 debugHeading = DebugField("heading") is Vector3 heading ? heading : default;
                    Metric.Log(FormattableString.Invariant($"Nav debug private state: index0={route}, pathCount={(debugPath != null ? debugPath.Count : -1)}, pathIndex={debugPathIndex}, heading={DiagnosticVector(debugHeading)}, noGoalProgress={DebugFloat("noGoalProgress"):G9}, repathRemaining={DebugFloat("repathRemaining"):G9}, bestRemaining={DebugFloat("bestRemaining"):G9}"));
                    if (debugPath != null)
                        for (int pathIndex = 0; pathIndex < debugPath.Count; pathIndex++)
                            Metric.Log(FormattableString.Invariant($"Nav debug private waypoint: index0={route}, pathIndex={pathIndex}, local={DiagnosticVector(debugPath[pathIndex])}, distanceFromEnd={NavTestTruth.Distance(mover.LocalDirection, debugPath[pathIndex], body.Radius):G17}"));
                    var debugApproachMethod = typeof(SurfaceMover).GetMethod("ApproachGoal", debugFlags);
                    if (debugApproachMethod != null && debugApproachMethod.Invoke(mover, null) is Vector3 debugApproach)
                    {
                        var approachObstacles = new List<NavObstacle>();
                        world.Gm.Navigation.QueryObstacles(body, debugApproach, world.Config.nav.queryRadius, approachObstacles);
                        bool debugClear = SurfaceNav.ClearArc(debugApproach, debugApproach, body.Radius, world.Config.nav.agentRadius, world.Config.nav.clearance, approachObstacles);
                        Metric.Log(FormattableString.Invariant($"Nav debug ApproachGoal: index0={route}, local={DiagnosticVector(debugApproach)}, centerDistanceToHQ={NavTestTruth.Distance(debugApproach, goal, body.Radius):G17}, distanceFromEnd={NavTestTruth.Distance(mover.LocalDirection, debugApproach, body.Radius):G17}, queryCount={approachObstacles.Count}, debugRuntimeClearArcAtPoint={debugClear}"));
                        for (int obstacleIndex = 0; obstacleIndex < approachObstacles.Count; obstacleIndex++)
                        {
                            NavObstacle obstacle = approachObstacles[obstacleIndex];
                            double distance = NavTestTruth.Distance(debugApproach, obstacle.LocalDirection, body.Radius);
                            if (distance <= obstacle.Radius + world.Config.nav.agentRadius + world.Config.nav.clearance + .01)
                                Metric.Log(FormattableString.Invariant($"Nav debug ApproachGoal nearby blocker: index0={route}, obstacle={obstacleIndex}, local={DiagnosticVector(obstacle.LocalDirection)}, radius={obstacle.Radius:G9}, centerDistance={distance:G17}"));
                        }
                    }
                }
                if ((route + 1) % 10 == 0) Metric.Log($"전행성 길찾기 {route + 1}/100: 도달{reached}, 정지10초{stoppedRoutes}, 누적게임시간{totalTime:F1}s, 건물/자원관통{sweep.BuildingPenetrations}/{sweep.ResourcePenetrations}");
            }
            Array.Sort(times);
            Metric.Log($"전행성 seed{seed} 균일y/방위100: 시도{attempts}/불법시작거부{rejected}, 북반구{north}/HQ반대반구{farHemisphere}, 초기대원거리 평균{initialTotal / count:F1}m 최대{farthest:F1}m, 속도{world.Config.nav.groundSpeed}m/s, 한도2.5*(초기거리-stop)/속도+60s 최대{maximumLimit:F1}s; 도달{reached}/100, 게임시간 평균{totalTime / count:F2}s p95{times[94]:F2}s, 총실제경로{totalPath:F1}m, 정지10초{stoppedRoutes}/100, 건물17/나무조회{sweep.TreeObservations}/광석조회{sweep.OreObservations}, 연속판정 건물{sweep.BuildingChecks}/자원{sweep.ResourceChecks}, 관통{sweep.BuildingPenetrations}/{sweep.ResourcePenetrations}, 최소여유{sweep.MinimumGap:F4}m, 로드셀{world.Gm.Resources.LoadedCellCount}.");
            Metric.Log($"Nav independent goal window{world.Config.nav.goalStallSeconds}s: netProgress<=0.0001m routes{goalStoppedRoutes}/100; runtimeGoalStalls{runtimeGoalStalls}; recovery disabled, repaths{safetyRepaths}/relocations{safetyRelocations}.");
            Assert.AreEqual(100, reached, "실패 표본도 버리지 않고100개 전부 분모에 남긴다");
            Assert.AreEqual(0, goalStoppedRoutes, "위치가 움직여도10초간 목표 순진행0인 왕복은 끼임이다");
            Assert.AreEqual(0, runtimeGoalStalls);
            Assert.AreEqual(0, safetyRepaths); Assert.AreEqual(0, safetyRelocations);
            Assert.AreEqual(0, invalidArrival); Assert.AreEqual(0, zeroStepRoutes);
            Assert.AreEqual(0, stoppedRoutes, "실제 위치의10초 창 이동폭이.25m 이하인 경로");
            Assert.Greater(sweep.BuildingChecks, 0); Assert.Greater(sweep.ResourceChecks, 0);
            Assert.Greater(sweep.TreeObservations, 0); Assert.Greater(sweep.OreObservations, 0);
            Assert.AreEqual(0, sweep.BuildingPenetrations); Assert.AreEqual(0, sweep.ResourcePenetrations);
            Assert.AreEqual(0, world.Gm.Resources.LoadedCellCount);
        }

        [Test]
        public void BlockedGoal_IsNotFalselyReportedReached_AndThinBuildingCannotBeSkipped()
        {
            world = TestWorld.Create(c => c.planet.rotationSpeedDeg = 0);
            Vector3 center = TestWorld.Dir(30, 20);
            Building obstacle = world.SpawnWirePole(center);
            Vector3 start = NavTestTruth.Around(center, 0, -20, world.Planet.Radius);
            SurfaceMover mover = NavTestTruth.CreateMover(world, world.Planet, start);
            mover.SetDestination(NavTestTruth.Around(center, 0, 20, world.Planet.Radius), .1f);
            var sweep = new NavIndependentSweep(world, world.Planet);
            for (int i = 0; i < 200 && !mover.Reached; i++)
            {
                Vector3 before = mover.LocalDirection;
                mover.SimStep(H); sweep.Check(before, mover.LocalDirection);
            }
            Assert.IsTrue(mover.Reached);
            Assert.Greater(sweep.BuildingChecks, 0);
            Assert.AreEqual(0, sweep.BuildingPenetrations);
            mover.Configure(world.Gm, world.Planet, start, SurfaceMoveMode.Ground);
            mover.SetDestination(center, 0);
            for (int i = 0; i < 300; i++) mover.SimStep(H);
            Assert.IsFalse(mover.Reached, "장애물 중심은 도착 가능한 종점이 아니다");
            Assert.GreaterOrEqual(NavTestTruth.Distance(mover.LocalDirection, center, world.Planet.Radius), obstacle.FootprintRadius + world.Config.nav.agentRadius - .005);
        }

        [Test]
        public void ARealNarrowCorridor_RemainsPassableWithoutEnteringEitherWall()
        {
            world = TestWorld.Create(c => c.planet.rotationSpeedDeg = 0);
            Vector3 center = TestWorld.Dir(30, 20);
            for (int z = 0; z <= 21; z += 7)
            foreach (float x in new[] { -3.4f, 3.4f }) world.SpawnTurret(NavTestTruth.Around(center, x, z, world.Planet.Radius));
            SurfaceMover mover = NavTestTruth.CreateMover(world, world.Planet, NavTestTruth.Around(center, 0, -15, world.Planet.Radius));
            Vector3 goal = NavTestTruth.Around(center, 0, 36, world.Planet.Radius);
            mover.SetDestination(goal, .1f);
            var sweep = new NavIndependentSweep(world, world.Planet);
            for (int i = 0; i < 300 && !mover.Reached; i++)
            {
                Vector3 before = mover.LocalDirection; mover.SimStep(H); sweep.Check(before, mover.LocalDirection);
            }
            Assert.IsTrue(mover.Reached);
            Assert.That(NavTestTruth.Distance(mover.LocalDirection, goal, world.Planet.Radius), Is.LessThan(.15));
            Assert.AreEqual(0, sweep.BuildingPenetrations); Assert.Greater(sweep.BuildingChecks, 0);
        }

        [Test]
        public void ActualMover_ExitsAConcaveBuildingCup_WithoutCrossingTheClosedBottom()
        {
            world = TestWorld.Create(c => c.planet.rotationSpeedDeg = 0);
            Vector3 center = TestWorld.Dir(30, 20);
            for (int i = 0; i < 5; i++)
            foreach (float x in new[] { -8f, 8f }) world.SpawnTurret(NavTestTruth.Around(center, x, -8 + i * 6.4f, world.Planet.Radius));
            world.SpawnTurret(NavTestTruth.Around(center, -1.6f, -8, world.Planet.Radius));
            world.SpawnTurret(NavTestTruth.Around(center, 1.6f, -8, world.Planet.Radius));
            SurfaceMover mover = NavTestTruth.CreateMover(world, world.Planet, NavTestTruth.Around(center, 0, 3, world.Planet.Radius));
            Vector3 goal = NavTestTruth.Around(center, 0, -20, world.Planet.Radius);
            mover.SetDestination(goal, .1f);
            var sweep = new NavIndependentSweep(world, world.Planet);
            var stopped = new NavMotionWindow(); stopped.Push(mover.LocalDirection, world.Planet.Radius);
            bool stoppedTenSeconds = false;
            for (int i = 0; i < 800 && !mover.Reached; i++)
            {
                Vector3 before = mover.LocalDirection; mover.SimStep(H); sweep.Check(before, mover.LocalDirection);
                stoppedTenSeconds |= stopped.Push(mover.LocalDirection, world.Planet.Radius);
            }
            Assert.IsTrue(mover.Reached);
            Assert.IsFalse(stoppedTenSeconds);
            Assert.AreEqual(0, sweep.BuildingPenetrations);
            Assert.Greater(mover.TotalDistance, 50);
            Metric.Log($"실제U컵: 길이{mover.TotalDistance:F2}m, A*{mover.PathSearchCount}회, 연속건물관통{sweep.BuildingPenetrations}, 정지10초{stoppedTenSeconds}");
        }

        [Test]
        public void ExactAntipode_HasAStableFiniteRoute_AndGameOverStopsMovement()
        {
            world = TestWorld.Create(c => c.planet.rotationSpeedDeg = 0);
            SurfaceMover mover = NavTestTruth.CreateMover(world, world.Planet, Vector3.up);
            mover.SetDestination(Vector3.down, .2f);
            for (int i = 0; i < 500; i++) mover.SimStep(H);
            Assert.That(mover.LocalDirection.magnitude, Is.EqualTo(1f).Within(1e-6));
            Assert.That(NavTestTruth.Distance(Vector3.up, mover.LocalDirection, world.Planet.Radius), Is.EqualTo(200).Within(.05));
            Vector3 before = mover.LocalDirection;
            world.Planet.SetLife(0); mover.SimStep(1);
            Assert.AreEqual(before, mover.LocalDirection);
        }

        [Test]
        public void AsteroidMovement_UsesLocalDirections_AndFollowsOrbitWithoutWorldDrift()
        {
            world = TestWorld.Create(asteroids: true);
            Asteroid body = world.Gm.Asteroids[0];
            SurfaceMover mover = NavTestTruth.CreateMover(world, body, Vector3.up);
            mover.SetDestination(Vector3.forward, .2f);
            for (int i = 0; i < 100; i++) mover.SimStep(H);
            Vector3 local = mover.LocalDirection, position = mover.transform.position;
            world.SetSky(600);
            Assert.AreEqual(local, mover.LocalDirection);
            Assert.That(Vector3.Distance(mover.transform.position, body.transform.TransformPoint(local * body.Radius)), Is.LessThan(.005f));
            Assert.Greater(Vector3.Distance(position, mover.transform.position), 1000);
            for (int i = 0; i < 600 && !mover.Reached; i++) mover.SimStep(H);
            Assert.IsTrue(mover.Reached);
            Assert.That(NavTestTruth.Distance(mover.LocalDirection, Vector3.forward, body.Radius), Is.LessThan(.25));
        }

        [TestCase(1)]
        [TestCase(64)]
        public void SimulationMultiplier_DrivesExactlyTheSameFourMeterPerGameSecondMovement(int multiplier)
        {
            world = TestWorld.Create(c => c.planet.rotationSpeedDeg = 0);
            SurfaceMover mover = NavTestTruth.CreateMover(world, world.Planet, Vector3.up);
            mover.ExternallyDriven = false;
            mover.SetDestination(Vector3.forward, .1f);
            world.UseMultiplier(multiplier);
            world.RunSimFrames(120, (1f / 60f) / multiplier);
            Assert.That(world.Gm.PlayTime, Is.EqualTo(2).Within(1e-4));
            Assert.That(NavTestTruth.Distance(Vector3.up, mover.LocalDirection, world.Planet.Radius), Is.EqualTo(8).Within(.01));
            Assert.Greater(mover.StepCount, 0);
        }

        [Test]
        public void ResourceAndBuildingChanges_InvalidateOnlyTheRelevantObstacleState_EvenOutsideTheRenderRing()
        {
            world = TestWorld.Create(c => { c.resources.spawnClearRadius = 0; c.resources.treeRegrowSeconds = 2; c.resources.oreRegrowSeconds = 4; c.resources.obstacleCacheCells = 4; }, withResources: true);
            ResourceField field = world.Gm.Resources;
            var nodes = new List<ResourceNode>();
            ResourceNode tree = default, ore = default;
            bool hasTree = false, hasOre = false;
            for (int y = 62; y < 72 && (!hasTree || !hasOre); y++)
            for (int x = 62; x < 72 && (!hasTree || !hasOre); x++)
            {
                field.GetNodes(world.Planet, new ChunkId(2, 7, x, y), nodes);
                foreach (ResourceNode node in nodes)
                {
                    if (!hasTree && node.Kind == ResourceKind.Wood) { tree = node; hasTree = true; }
                    if (!hasOre && node.Kind == ResourceKind.Ore) { ore = node; hasOre = true; }
                }
            }
            Assert.IsTrue(hasTree && hasOre);
            var obstacles = new List<NavObstacle>();
            world.Gm.Navigation.QueryObstacles(world.Planet, tree.LocalDirection, .2f, obstacles);
            Assert.AreEqual(1, obstacles.Count);
            int treeVersion = field.GetObstacleVersion(world.Planet, tree.Id.Cell);
            Assert.IsTrue(field.TryGather(new ResourceHandle(world.Planet, tree.Id), out _));
            Assert.Greater(field.GetObstacleVersion(world.Planet, tree.Id.Cell), treeVersion);
            world.Gm.Navigation.QueryObstacles(world.Planet, tree.LocalDirection, .2f, obstacles);
            Assert.IsEmpty(obstacles);
            int oreVersion = field.GetObstacleVersion(world.Planet, ore.Id.Cell);
            Assert.IsTrue(field.TryGather(new ResourceHandle(world.Planet, ore.Id), out _));
            Assert.AreEqual(oreVersion, field.GetObstacleVersion(world.Planet, ore.Id.Cell), "부분광석채집은장애물을제거하지않는다");
            for (int i = 0; i < 4; i++) Assert.IsTrue(field.TryGather(new ResourceHandle(world.Planet, ore.Id), out _));
            Assert.Greater(field.GetObstacleVersion(world.Planet, ore.Id.Cell), oreVersion);
            int emptyTreeVersion = field.GetObstacleVersion(world.Planet, tree.Id.Cell);
            for (int i = 0; i < 20; i++) field.GetNodes(world.Planet, new ChunkId(0, 7, i + 10, 10), nodes);
            Assert.LessOrEqual(field.CachedCellCount, 4);
            Assert.AreEqual(emptyTreeVersion, field.GetObstacleVersion(world.Planet, tree.Id.Cell));
            world.Gm.SetPlayTime(2); field.SimStep(H);
            Assert.Greater(field.GetObstacleVersion(world.Planet, tree.Id.Cell), emptyTreeVersion);
            world.Gm.Navigation.QueryObstacles(world.Planet, tree.LocalDirection, .2f, obstacles);
            Assert.AreEqual(1, obstacles.Count);
            field.ClearDisc(world.Planet, world.Planet.transform.TransformPoint(tree.LocalDirection * world.Planet.Radius), .1f);
            world.Gm.Navigation.QueryObstacles(world.Planet, tree.LocalDirection, .2f, obstacles);
            Assert.IsEmpty(obstacles);
            int structure = Building.StructureVersion;
            Building building = world.SpawnTurret(tree.LocalDirection);
            Assert.Greater(Building.StructureVersion, structure);
            world.Gm.Navigation.QueryObstacles(world.Planet, tree.LocalDirection, .2f, obstacles);
            Assert.AreEqual(1, obstacles.Count); Assert.AreEqual(2.6f, obstacles[0].Radius);
            structure = Building.StructureVersion; building.Dismantle();
            Assert.Greater(Building.StructureVersion, structure);
            world.Gm.Navigation.QueryObstacles(world.Planet, tree.LocalDirection, .2f, obstacles);
            Assert.IsEmpty(obstacles);
            Assert.AreEqual(0, field.LoadedCellCount);
        }

        [Test]
        public void FlightAtSixtyMeters_CrossesAllSeventeenRealBuildingCollidersWithoutPenetration()
        {
            world = TestWorld.Create(c => c.planet.rotationSpeedDeg = 0);
            Vector3 origin = TestWorld.Dir(30, 20);
            SurfaceMover mover = NavTestTruth.CreateMover(world, world.Planet, origin, SurfaceMoveMode.Flying);
            var capsule = mover.gameObject.AddComponent<CapsuleCollider>();
            capsule.radius = .5f; capsule.height = 1.8f; capsule.center = Vector3.up * .9f;
            int crossings = 0, penetrations = 0;
            foreach (BuildingKind kind in Enum.GetValues(typeof(BuildingKind)))
            {
                Building building = world.SpawnBuilding(kind, origin);
                Collider obstacle = building.GetComponent<Collider>();
                Assert.IsNotNull(obstacle);
                mover.Configure(world.Gm, world.Planet, NavTestTruth.Around(origin, 0, -20, world.Planet.Radius), SurfaceMoveMode.Flying);
                mover.SetDestination(NavTestTruth.Around(origin, 0, 20, world.Planet.Radius), .1f);
                long queries = world.Gm.Navigation.QueryCount;
                double closest = double.PositiveInfinity;
                for (int i = 0; i < 100 && !mover.Reached; i++)
                {
                    mover.SimStep(H);
                    closest = Math.Min(closest, NavTestTruth.Distance(mover.LocalDirection, origin, world.Planet.Radius));
                    if (Physics.ComputePenetration(capsule, capsule.transform.position, capsule.transform.rotation, obstacle, obstacle.transform.position, obstacle.transform.rotation, out _, out _)) penetrations++;
                    Assert.That((mover.transform.position - world.Planet.Center).magnitude - world.Planet.Radius, Is.EqualTo(60).Within(.005));
                }
                Assert.IsTrue(mover.Reached, kind.ToString());
                Assert.Less(closest, .5, kind + ": 실제로건물상공을가로질렀다");
                Assert.AreEqual(queries, world.Gm.Navigation.QueryCount, "비행은지상장애물조회를생략한다");
                crossings++;
                UnityEngine.Object.DestroyImmediate(building.gameObject);
            }
            Assert.AreEqual(17, crossings);
            Assert.AreEqual(0, penetrations);
        }
    }
}
