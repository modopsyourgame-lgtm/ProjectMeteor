using System;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public sealed class SurfaceMovingTargetPlayTests
    {
        const float H = .0625f;
        TestWorld world;
        [TearDown] public void Cleanup() => world?.Dispose();
        Vector3 At(float x, float z) => NavTestTruth.Around(Vector3.up, x, z, world.Planet.Radius);

        [TestCase(false)]
        [TestCase(true)]
        public void ABlockedMoverKeepsItsGoalClockEvenWhileTheSameTargetApproachesOrRetreats(bool approaches)
        {
            world = TestWorld.Create(c => c.planet.rotationSpeedDeg = 0);
            for (int i = 0; i < 12; i++) world.SpawnWirePole(world.Ring(Vector3.up, 1.2f, i * 30));
            SurfaceMover mover = NavTestTruth.CreateMover(world, world.Planet, Vector3.up);
            mover.RecoveryAllowed = true;
            mover.SetDestination(At(0, approaches ? 120 : 50), 0, false);
            int searchesAtTen = 0;
            for (int i = 1; i <= 960; i++)
            {
                if (i % 4 == 0)
                {
                    float z = approaches ? 120 - i / 16f : 50 + i / 16f;
                    mover.SetDestination(At(0, z), 0, true);
                }
                mover.SimStep(H);
                if (i == 160)
                {
                    Assert.AreEqual(1, mover.GoalStuckCount);
                    Assert.AreEqual(10, mover.GoalStuckSeconds, .002);
                    Assert.Greater(mover.PathSearchCount, 0, "목표 갱신이3초 A* 시계를 지우지 않는다");
                    searchesAtTen = mover.PathSearchCount;
                }
                if (i == 480) Assert.AreEqual(1, mover.RecoveryRepathCount);
                if (i < 960) Assert.AreEqual(Vector3.up, mover.LocalDirection);
            }
            Assert.Greater(mover.PathSearchCount, searchesAtTen);
            Assert.AreEqual(1, mover.RecoveryRelocationCount);
            Assert.AreEqual(1, mover.GoalStuckCount);
            Assert.IsFalse(mover.Reached);
        }

        [Test]
        public void ActualChasingProgressResetsTheClockEvenWhenTargetDistanceStaysConstant()
        {
            world = TestWorld.Create(c => c.planet.rotationSpeedDeg = 0);
            SurfaceMover mover = NavTestTruth.CreateMover(world, world.Planet, Vector3.up);
            mover.RecoveryAllowed = true;
            mover.SetDestination(At(0, 50), 0, false);
            for (int i = 1; i <= 1120; i++)
            {
                if (i % 4 == 0) mover.SetDestination(At(0, 50 + i * H * 4), 0, true);
                mover.SimStep(H);
            }
            Assert.That(NavTestTruth.Distance(Vector3.up, mover.LocalDirection, world.Planet.Radius), Is.InRange(279.9, 280.1));
            Assert.That(mover.RemainingDistance, Is.InRange(49, 51));
            Assert.AreEqual(0, mover.GoalStuckCount);
            Assert.Less(mover.GoalStuckSeconds, 1);
            Assert.AreEqual(0, mover.RecoveryRepathCount);
            Assert.AreEqual(0, mover.RecoveryRelocationCount);
        }

        [Test]
        public void ANewTargetAtTheExactSamePositionStartsANewPursuitButTheOldTwoArgumentApiStillPreservesIdenticalGoals()
        {
            world = TestWorld.Create();
            for (int i = 0; i < 12; i++) world.SpawnWirePole(world.Ring(Vector3.up, 1.2f, i * 30));
            SurfaceMover mover = NavTestTruth.CreateMover(world, world.Planet, Vector3.up);
            Vector3 goal = At(0, 50);
            mover.SetDestination(goal, 0);
            for (int i = 0; i < 176; i++) { mover.SetDestination(goal, 0); mover.SimStep(H); }
            Assert.AreEqual(11, mover.GoalStuckSeconds, .002);
            Assert.AreEqual(1, mover.GoalStuckCount);
            mover.SetDestination(goal, 0, false);
            Assert.AreEqual(0, mover.GoalStuckSeconds);
            Assert.AreEqual(0, mover.PathStuckSeconds);
            Assert.AreEqual(0, mover.StuckSeconds);
            Assert.AreEqual(1, mover.GoalStuckCount, "새 의도도 누적 통계는 지우지 않는다");
        }

        [Test]
        public void MovingTheSameTargetBehindAUCupPreservesFreshPathsAndEventuallyReachesTheLatestGoal()
        {
            world = TestWorld.Create(c => { c.planet.rotationSpeedDeg = 0; c.build.footprint.wirePole = 2; });
            for (int z = -4; z <= 17; z += 3) { world.SpawnWirePole(At(-6, z)); world.SpawnWirePole(At(6, z)); }
            for (int x = -3; x <= 3; x += 3) world.SpawnWirePole(At(x, -4));
            SurfaceMover mover = NavTestTruth.CreateMover(world, world.Planet, At(0, 2));
            Vector3 goal = At(0, -18);
            mover.SetDestination(goal, 0, false);
            int installed = 0, immediateStuckCancels = 0;
            double lastInstallation = double.NegativeInfinity;
            mover.Trace = trace =>
            {
                if (trace.Stage == SurfaceMoverTraceStage.PathInstalled)
                {
                    if (installed > 0) Assert.GreaterOrEqual(trace.ElapsedSeconds - lastInstallation, .99, "같은 표적의 위치 갱신은 기존1초 재탐색 간격을 지킨다");
                    installed++; lastInstallation = trace.ElapsedSeconds;
                }
                if (trace.Stage == SurfaceMoverTraceStage.PathCancelled && trace.Reason == SurfaceMoverPathCancelReason.StuckGuard && trace.PathAge <= .1251) immediateStuckCancels++;
            };
            for (int i = 1; i <= 1920 && !mover.Reached; i++)
            {
                if (i % 4 == 0)
                {
                    goal = At(i <= 160 ? (float)Math.Sin(i * H) : 1, -18);
                    mover.SetDestination(goal, 0, true);
                }
                Vector3 before = mover.LocalDirection;
                mover.SimStep(H);
                foreach (Building building in Building.All)
                {
                    Vector3 center = world.Planet.transform.InverseTransformPoint(building.transform.position).normalized;
                    Assert.GreaterOrEqual(NavTestTruth.SweptDistance(before, mover.LocalDirection, center, world.Planet.Radius), building.FootprintRadius + .6 - .005);
                }
            }
            Assert.Greater(installed, 0, "직접 조향만의 쉬운 구성으로 바꾸지 않는다");
            Assert.AreEqual(0, immediateStuckCancels);
            Assert.IsTrue(mover.Reached);
            Assert.LessOrEqual(NavTestTruth.Distance(mover.LocalDirection, goal, world.Planet.Radius), .002);
            Assert.AreEqual(0, mover.RecoveryRelocationCount);
        }
    }
}
