using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>R1 전행성 표본64/72/79의 실제 최종 좌표에서 발생한 .4m 왕복 진동 회귀.</summary>
    public sealed class SurfaceNavOscillationPlayTests
    {
        TestWorld world;
        [TearDown] public void Cleanup() => world?.Dispose();

        [TestCase(64, .746002853f, .591678321f, -.305608422f)]
        [TestCase(72, .110045195f, .975816309f, .18887192f)]
        [TestCase(79, -.620698214f, .783472657f, -.0300723705f)]
        public void ActualForestAtTheFailedEndpoint_MakesNetHeadquartersProgress_InsteadOfMovingBackAndForth(int sample, float x, float y, float z)
        {
            world = TestWorld.Create(c => c.resources.spawnClearRadius = 0, withResources: true);
            Assert.AreEqual(20261029, world.Config.resources.seed);
            Assert.AreEqual(4f, world.Config.nav.groundSpeed);
            Assert.AreEqual(.5f, world.Config.nav.agentRadius);
            Assert.AreEqual(.1f, world.Config.nav.clearance);
            Vector3 initial = new Vector3(x, y, z);
            Vector3 goal = new Vector3(.0261769611f, .999657333f, 0);
            Headquarters hq = world.SpawnHeadquarters(goal);
            Assert.IsNotNull(hq);
            Assert.AreEqual(1, Building.All.Count);
            var nearby = new List<ResourceObstacle>();
            world.Gm.Resources.QueryObstacles(world.Planet, world.Planet.transform.TransformPoint(initial * world.Planet.Radius), 50, nearby);
            Assert.Greater(nearby.Count, 0, "빈 장애물 목록으로 회귀를 우회하지 않는다");
            int trees = 0, ores = 0;
            double closest = double.PositiveInfinity;
            foreach (ResourceObstacle obstacle in nearby)
            {
                if (obstacle.Radius == world.Config.resources.treeRadius) trees++;
                else if (obstacle.Radius == world.Config.resources.oreRadius) ores++;
                closest = Math.Min(closest, NavTestTruth.Distance(initial, obstacle.LocalDirection, world.Planet.Radius));
            }
            Assert.Greater(trees, 0);
            SurfaceMover mover = NavTestTruth.CreateMover(world, world.Planet, initial);
            mover.SetDestination(goal, 6.3f);
            var sweep = new NavIndependentSweep(world, world.Planet);
            var stopWindow = new NavMotionWindow(); stopWindow.Push(mover.LocalDirection, world.Planet.Radius);
            var history = new Vector3[101]; history[0] = mover.LocalDirection;
            double initialGoalDistance = NavTestTruth.Distance(mover.LocalDirection, goal, world.Planet.Radius);
            double totalPath = 0, minimumTenSecondDisplacement = double.PositiveInfinity;
            bool stopped = false;
            for (int step = 1; step <= 200; step++)
            {
                Vector3 before = mover.LocalDirection;
                world.Gm.SetPlayTime(step * .1);
                mover.SimStep(.1f);
                Vector3 after = mover.LocalDirection;
                totalPath += NavTestTruth.Distance(before, after, world.Planet.Radius);
                sweep.Check(before, after);
                stopped |= stopWindow.Push(after, world.Planet.Radius);
                if (step >= 100)
                    minimumTenSecondDisplacement = Math.Min(minimumTenSecondDisplacement, NavTestTruth.Distance(history[(step - 100) % history.Length], after, world.Planet.Radius));
                history[step % history.Length] = after;
            }
            double finalGoalDistance = NavTestTruth.Distance(mover.LocalDirection, goal, world.Planet.Radius);
            double goalProgress = initialGoalDistance - finalGoalDistance;
            Metric.Log(FormattableString.Invariant($"R1 forest oscillation sample{sample}: defaultseed20261029, fresh query{nearby.Count}/trees{trees}/ore{ores}/closest{closest:G17}m, initial({x:G9},{y:G9},{z:G9}), final({mover.LocalDirection.x:G9},{mover.LocalDirection.y:G9},{mover.LocalDirection.z:G9}), game20s/path{totalPath:G17}m/netHQprogress{goalProgress:G17}m/min10sDisplacement{minimumTenSecondDisplacement:G17}m, stopped10s{stopped}, searches{mover.PathSearchCount}, steps{mover.StepCount}, physicalDepenetration{mover.DepenetrationStepCount}, independentresourcechecks{sweep.ResourceChecks}/penetrations{sweep.ResourcePenetrations}, minGap{sweep.MinimumGap:G17}m."));
            Assert.AreEqual(200, mover.StepCount);
            Assert.Greater(totalPath, 75, "20초 동안 실제로 약80m 이동하여 단순 API 호출만으로 통과하지 않는다");
            Assert.Greater(goalProgress, 40, ".4m 왕복이면 경로80m라도 본부 쪽 순진행은0이다");
            Assert.Greater(minimumTenSecondDisplacement, 1, "모든10초 창에서 같은 .4m 구간을 왕복하지 않아야 한다");
            Assert.IsFalse(stopped);
            Assert.Greater(sweep.ResourceChecks, 0);
            Assert.AreEqual(0, sweep.ResourcePenetrations);
            Assert.AreEqual(0, sweep.BuildingPenetrations);
            Assert.AreEqual(0, mover.DepenetrationStepCount, "실제 고정 장애물의 침투를 복구한 결과로 통과하면 안 된다");
        }
    }
}
