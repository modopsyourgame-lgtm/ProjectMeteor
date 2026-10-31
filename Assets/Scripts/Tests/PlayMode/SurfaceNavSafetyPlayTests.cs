using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>안전 복구의 불연속 이동은 정상 길찾기/연속 관통 통계와 별도로 검증한다.</summary>
    public sealed class SurfaceNavSafetyPlayTests
    {
        const float H = .0625f; // 이진수로 정확한 간격: 10/30/60/90초 경계를 누적 오차 없이 검사한다.
        TestWorld world;
        SurfaceMover mover;
        Vector3 start, goal;
        int ticks, jumpSweepsThroughObstacles, failedRecoveryEvents;
        double ordinaryDistance, observedJumpDistance;
        readonly List<double> repathTimes = new List<double>();
        readonly List<double> relocationTimes = new List<double>();
        readonly List<double> failedTimes = new List<double>();

        [SetUp]
        public void ResetObservations()
        {
            ticks = 0; jumpSweepsThroughObstacles = 0; failedRecoveryEvents = 0;
            ordinaryDistance = 0; observedJumpDistance = 0;
            repathTimes.Clear(); relocationTimes.Clear(); failedTimes.Clear();
        }

        [TearDown] public void Cleanup() => world?.Dispose();

        [TestCase(false)]
        [TestCase(true)]
        public void AStationaryLegalCage_CountsTenSeconds_RepathsAtThirty_AndRelocatesOnlyAtSixty(bool repeatSameDestination)
        {
            CreateCage(false);
            Assert.IsTrue(mover.RecoveryAllowed);
            Assert.AreEqual(10, world.Config.nav.goalStallSeconds);
            Assert.AreEqual(30, world.Config.nav.recoveryDelaySeconds);
            Assert.AreEqual(20, world.Config.nav.recoverySearchRadius);
            Assert.AreEqual(1, world.Config.nav.recoverySearchStep);
            Assert.AreEqual(32, world.Config.nav.recoveryDirectionSamples);
            ProveSmallCageGeometry();

            DriveTo(159, repeatSameDestination);
            Assert.AreEqual(0, mover.GoalStuckCount);
            AssertClock(9.9375);
            DriveTo(160, repeatSameDestination);
            Assert.AreEqual(1, mover.GoalStuckCount);
            AssertClock(10);
            Assert.AreEqual(0, mover.RecoveryRepathCount);
            Assert.AreEqual(0, mover.RecoveryRelocationCount);

            DriveTo(479, repeatSameDestination);
            AssertClock(29.9375);
            Assert.AreEqual(0, mover.RecoveryRepathCount);
            int ordinarySearches = mover.PathSearchCount;
            Assert.Greater(ordinarySearches, 0, "실제 실패한 국소 탐색이 있어도 전역 목적지 정체 시계는 보존된다");
            DriveTo(480, repeatSameDestination);
            AssertClock(30);
            Assert.AreEqual(1, mover.RecoveryRepathCount);
            Assert.Greater(mover.PathSearchCount, ordinarySearches);
            Assert.AreEqual(0, mover.RecoveryRelocationCount);
            CollectionAssert.AreEqual(new[] { 30d }, repathTimes);

            DriveTo(959, repeatSameDestination);
            AssertClock(59.9375);
            Assert.AreEqual(1, mover.RecoveryRepathCount);
            Assert.AreEqual(0, mover.RecoveryRelocationCount);
            Assert.AreEqual(0, mover.RecoveryAttemptCount);
            Assert.AreEqual(start, mover.LocalDirection, "탈출할 수 없는 동안 재탐색만으로 위치가 바뀌면 안 된다");
            Assert.AreEqual(0, ordinaryDistance, 1e-6);
            DriveTo(960, repeatSameDestination);

            Assert.AreEqual(1, mover.GoalStuckCount);
            Assert.AreEqual(1, mover.RecoveryRepathCount);
            Assert.AreEqual(1, mover.RecoveryRelocationCount);
            Assert.AreEqual(1, mover.RecoveryAttemptCount);
            CollectionAssert.AreEqual(new[] { 60d }, relocationTimes);
            Assert.AreEqual(0, failedRecoveryEvents);
            Assert.That(observedJumpDistance, Is.InRange(2.99, 3.01),
                "검색 반경1·2m는 막히고3m가 처음 합법인 독립 기하 대조다");
            Assert.LessOrEqual(observedJumpDistance, world.Config.nav.recoverySearchRadius + .002);
            Assert.AreEqual(observedJumpDistance, mover.RecoveryRelocationDistance, .002);
            Assert.AreEqual(ordinaryDistance, mover.TotalDistance, .002, "점프 거리를 정상 보행 거리로 합치지 않는다");
            Assert.Greater(jumpSweepsThroughObstacles, 0,
                "점프가 실제 벽을 가로지르는 양성 대조이며 이를 연속 관통0으로 보고하지 않는다");
            AssertLegal(mover.LocalDirection);
            Assert.IsFalse(mover.Reached);
            Assert.Greater(mover.RemainingDistance, 40);
            Metric.Log(FormattableString.Invariant($"Nav safety cage repeatGoal{repeatSameDestination}: goalStall10s/forcedRepath30s/relocation60s, ordinary{ordinaryDistance:G17}m/jump{observedJumpDistance:G17}m/jumpSweeps{jumpSweepsThroughObstacles}, endpointLegal/ReachedFalse, count{mover.RecoveryRelocationCount}, separateRecorded{mover.RecoveryRelocationDistance:G17}m."));
        }

        [Test]
        public void NoFreeCandidate_PreservesPositionAndCounters_AndRetriesThirtySecondsAfterTheFailedAttempt()
        {
            CreateCage(true);
            AssertLegal(start);
            for (int ring = 1; ring <= 20; ring++)
                for (int direction = 0; direction < 32; direction++)
                {
                    double angle = direction * Math.PI * 2 / 32;
                    Assert.IsFalse(IsLegal(Offset(start, Math.Cos(angle) * ring, Math.Sin(angle) * ring)),
                        "원래 합법 포켓 밖의 모든 제한 검색 후보가 실제 건물 점유 원에 막힌 구성");
                }
            Vector3 outsideBoundedSearch = Offset(start, 250, 0);
            Assert.IsTrue(IsLegal(outsideBoundedSearch), "세계 어디에도 합법점이 없다는 잘못된 대조가 아니다");
            Assert.Greater(NavTestTruth.Distance(start, outsideBoundedSearch, world.Planet.Radius), world.Config.nav.recoverySearchRadius);

            DriveTo(959);
            AssertClock(59.9375);
            Assert.AreEqual(0, failedRecoveryEvents);
            DriveTo(960);
            AssertClock(60);
            Assert.AreEqual(1, failedRecoveryEvents);
            Assert.AreEqual(1, mover.RecoveryAttemptCount);
            Assert.AreEqual(start, mover.LocalDirection);
            Assert.AreEqual(0, mover.RecoveryRelocationCount);
            Assert.AreEqual(0, mover.RecoveryRelocationDistance);
            DriveTo(1439);
            Assert.AreEqual(1, failedRecoveryEvents, "후보 없음도 매틱 재검색하지 않고30초 마감 시각을 지킨다");
            AssertClock(89.9375);
            DriveTo(1440);
            AssertClock(90);
            CollectionAssert.AreEqual(new[] { 60d, 90d }, failedTimes);
            Assert.AreEqual(2, failedRecoveryEvents);
            Assert.AreEqual(2, mover.RecoveryAttemptCount);
            Assert.AreEqual(1, mover.RecoveryRepathCount);
            Assert.AreEqual(1, mover.GoalStuckCount);
            Assert.AreEqual(start, mover.LocalDirection);
            Assert.AreEqual(0, mover.RecoveryRelocationCount);
            Assert.AreEqual(0, mover.RecoveryRelocationDistance);
            Assert.AreEqual(0, ordinaryDistance, 1e-6);
            Assert.AreEqual(0, observedJumpDistance);
            Assert.IsFalse(mover.Reached);
            Metric.Log("Nav safety bounded no-candidate: legal origin, search1..20m entirely blocked, free point250m; recovery failures exactly60/90s, relocation0/distance0, unchanged position, goalclock90s.");
        }

        [TestCase(false, true)]
        [TestCase(true, false)]
        public void EitherConfigurationOrInstanceOptOut_DisablesRecoveryButKeepsGoalStallTelemetry(bool configuration, bool instance)
        {
            CreateCage(false);
            world.Config.nav.recoveryEnabled = configuration;
            mover.RecoveryAllowed = instance;
            DriveTo(1120, true); // 70게임초: 활성화된 경로라면 이미60초 복구를 했어야 한다.
            AssertClock(70);
            Assert.AreEqual(1, mover.GoalStuckCount);
            Assert.AreEqual(0, mover.RecoveryRepathCount);
            Assert.AreEqual(0, mover.RecoveryRelocationCount);
            Assert.AreEqual(0, mover.RecoveryRelocationDistance);
            Assert.AreEqual(0, failedRecoveryEvents);
            Assert.AreEqual(0, mover.RecoveryAttemptCount);
            Assert.AreEqual(start, mover.LocalDirection);
            Assert.AreEqual(0, ordinaryDistance, 1e-6);
            Assert.Greater(mover.PathSearchCount, 0, "안전 복구 OFF는 기존 국소 경로 탐색까지 끄는 옵션이 아니다");
        }

        [Test]
        public void OnlyRealNetGoalProgressResetsTheGoalClock_WhileSearchesAndTheSameDestinationDoNot()
        {
            CreateCage(false);
            DriveTo(176, true); // 11초 동안 실제 이동/순진행0, 국소 탐색은 여러 번 실패한다.
            AssertClock(11);
            Assert.AreEqual(1, mover.GoalStuckCount);
            Assert.Greater(mover.PathSearchCount, 0);
            int searches = mover.PathSearchCount;
            var enclosing = new List<Building>(Building.All);
            foreach (Building building in enclosing) building.Dismantle();
            Assert.AreEqual(0, Building.All.Count);
            DriveTo(180, true);
            Assert.Greater(ordinaryDistance, .74, "장애물이 실제로 제거되어 최소.75m 이상 목적지로 전진한 양성 대조");
            Assert.LessOrEqual(mover.GoalStuckSeconds, H * 2);
            Assert.AreEqual(1, mover.GoalStuckCount, "누적 사건 수는 실제 진행으로 지우지 않는다");
            Assert.AreEqual(searches, mover.PathSearchCount, "이 구간의 시계 감소는 새 탐색 설치가 아닌 실제 이동 때문이다");
            Assert.AreEqual(0, mover.RecoveryRepathCount);
            Assert.AreEqual(0, mover.RecoveryRelocationCount);
            Assert.AreEqual(0, observedJumpDistance);
        }

        void CreateCage(bool boundedNoCandidate)
        {
            world = TestWorld.Create(c =>
            {
                c.planet.rotationSpeedDeg = 0;
                if (boundedNoCandidate) c.build.footprint.wirePole = 100;
            });
            start = Vector3.up;
            goal = Offset(start, 0, 50);
            int count = boundedNoCandidate ? 4 : 12;
            double radius = boundedNoCandidate ? 100.7 : 1.2;
            for (int i = 0; i < count; i++)
            {
                double angle = i * Math.PI * 2 / count;
                Assert.IsNotNull(world.SpawnWirePole(Offset(start, Math.Cos(angle) * radius, Math.Sin(angle) * radius)));
            }
            Assert.AreEqual(count, Building.All.Count);
            var queried = new List<NavObstacle>();
            world.Gm.Navigation.QueryObstacles(world.Planet, start, 50, queried);
            Assert.AreEqual(count, queried.Count, "실제 건물 전부가 동기 장애물 조회에 포함된다");
            AssertLegal(start);
            var go = new GameObject("Independent safety recovery mover"); world.Track(go);
            mover = go.AddComponent<SurfaceMover>();
            Assert.IsTrue(mover.RecoveryAllowed, "새 실제 이동기의 기본 안전 복구는 켜져 있다");
            mover.ExternallyDriven = true;
            mover.Configure(world.Gm, world.Planet, start, SurfaceMoveMode.Ground);
            mover.RecoveryAllowed = true;
            mover.SetDestination(goal, 0);
            mover.Trace = value =>
            {
                double time = mover.StepCount * (double)H;
                if (value.Stage == SurfaceMoverTraceStage.RecoveryRepath) repathTimes.Add(time);
                else if (value.Stage == SurfaceMoverTraceStage.RecoveryRelocated) relocationTimes.Add(time);
                else if (value.Stage == SurfaceMoverTraceStage.RecoveryFailed) { failedRecoveryEvents++; failedTimes.Add(time); }
            };
            Metric.Log("Nav safety setup: actual Pole" + count + ", intentionally enclosing test fixture, "
                + (boundedNoCandidate ? "test-only footprint100/centers100.7m" : "default footprint.5/centers1.2m")
                + "; direct spawned buildings, not a normal placement-spacing or production balance claim.");
        }

        void ProveSmallCageGeometry()
        {
            for (int i = 0; i < 32; i++)
            {
                double angle = i * Math.PI * 2 / 32, x = Math.Cos(angle), z = Math.Sin(angle);
                Assert.IsFalse(IsLegal(Offset(start, x * .25, z * .25)), "어떤 첫.25m 직선 스텝도 실제 원 안에서 끝난다");
                Assert.IsFalse(IsLegal(Offset(start, x, z)));
                Assert.IsFalse(IsLegal(Offset(start, x * 2, z * 2)));
                Assert.IsTrue(IsLegal(Offset(start, x * 3, z * 3)), "3m 검색 고리는 실제 점유 원 바깥인 양성 대조");
            }
        }

        void DriveTo(int targetTick, bool repeatDestination = false)
        {
            while (ticks < targetTick)
            {
                Vector3 before = mover.LocalDirection;
                int relocations = mover.RecoveryRelocationCount;
                if (repeatDestination) mover.SetDestination(goal, 0);
                world.Gm.SetPlayTime(++ticks * (double)H);
                mover.SimStep(H);
                Vector3 after = mover.LocalDirection;
                double distance = NavTestTruth.Distance(before, after, world.Planet.Radius);
                if (mover.RecoveryRelocationCount != relocations)
                {
                    Assert.AreEqual(relocations + 1, mover.RecoveryRelocationCount);
                    observedJumpDistance += distance;
                    AssertLegal(after);
                    if (MinimumSweptGap(before, after) < -.005) jumpSweepsThroughObstacles++;
                }
                else
                {
                    ordinaryDistance += distance;
                    Assert.GreaterOrEqual(MinimumSweptGap(before, after), -.0001,
                        "재배치가 아닌 실제 보행은 독립 연속 호 판정을 통과해야 한다");
                }
            }
        }

        void AssertClock(double expected) => Assert.AreEqual(expected, mover.GoalStuckSeconds, .002,
            "목적지 정체 시계는 실제 순진행 이후의 게임 시간이며 탐색·같은 목적지 재설정으로 초기화되지 않는다");
        void AssertLegal(Vector3 point) => Assert.IsTrue(IsLegal(point), "모든 실제 건물 점유 원 바깥인 독립 끝점 검사");
        bool IsLegal(Vector3 point)
        {
            foreach (Building building in Building.All)
            {
                if (building.IsDestroyed || building.Body != world.Planet) continue;
                Vector3 center = world.Planet.transform.InverseTransformPoint(building.transform.position).normalized;
                double required = building.FootprintRadius + (double)world.Config.nav.agentRadius + world.Config.nav.clearance;
                if (NavTestTruth.Distance(point, center, world.Planet.Radius) < required - .0001) return false;
            }
            return true;
        }
        double MinimumSweptGap(Vector3 from, Vector3 to)
        {
            double minimum = double.PositiveInfinity;
            foreach (Building building in Building.All)
            {
                if (building.IsDestroyed || building.Body != world.Planet) continue;
                Vector3 center = world.Planet.transform.InverseTransformPoint(building.transform.position).normalized;
                double required = building.FootprintRadius + (double)world.Config.nav.agentRadius + world.Config.nav.clearance;
                minimum = Math.Min(minimum, NavTestTruth.SweptDistance(from, to, center, world.Planet.Radius) - required);
            }
            return minimum;
        }
        Vector3 Offset(Vector3 center, double x, double z) => NavTestTruth.Around(center, (float)x, (float)z, world.Planet.Radius);
    }
}
