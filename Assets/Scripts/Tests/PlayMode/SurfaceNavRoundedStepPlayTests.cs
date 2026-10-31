using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>전행성 표본에서 발견한 실제 나무 옆의 f32 짧은 호 거부/영구 정지 회귀.</summary>
    public sealed class SurfaceNavRoundedStepPlayTests
    {
        TestWorld world;
        [TearDown] public void Cleanup() => world?.Dispose();

        [Test]
        public void ALongClearCachedArc_WithARoundedBlockedShortStep_RecoversImmediatelyInTheActualDefaultForest()
        {
            world = TestWorld.Create(c => c.resources.spawnClearRadius = 0, withResources: true);
            Assert.AreEqual(20261029, world.Config.resources.seed);
            Assert.AreEqual(4f, world.Config.nav.groundSpeed);
            Assert.AreEqual(.5f, world.Config.nav.agentRadius);
            Assert.AreEqual(.1f, world.Config.nav.clearance);
            Assert.AreEqual(.1f, world.Config.nav.maxSubstepSeconds);
            Vector3 initial = new Vector3(-.764333129f, -.293414235f, -.57419765f);
            Vector3 destination = new Vector3(.0253409129f, .999678671f, -.000634875207f);
            Vector3 expectedTree = new Vector3(-.764185488f, -.293360651f, -.574421465f);
            Vector3 expectedShortEnd = new Vector3(-.76434809f, -.293350518f, -.574210286f);
            var actualResources = new List<ResourceObstacle>();
            world.Gm.Resources.QueryObstacles(world.Planet, world.Planet.transform.TransformPoint(initial * world.Planet.Radius), 50, actualResources);
            Assert.AreEqual(47, actualResources.Count, "기존 캐시48개와 달리 이 시작점에서 새로 조회한 실제47개가 fixture다");
            int treeIndex = actualResources.FindIndex(obstacle => obstacle.Radius == 1f && obstacle.LocalDirection.Equals(expectedTree));
            Assert.GreaterOrEqual(treeIndex, 0, "배열순서가 아닌 정확한 좌표와 반경으로 실제 나무를 찾는다");
            ResourceObstacle tree = actualResources[treeIndex];
            Assert.AreEqual(expectedTree, tree.LocalDirection);
            Assert.AreEqual(1f, tree.Radius);

            var oneTree = new List<NavObstacle> { new NavObstacle(tree.LocalDirection, tree.Radius) };
            Vector3 shortEnd = initial;
            Vector3 desired = SurfaceNav.TangentToward(initial, destination, Vector3.forward);
            SurfaceNav.Advance(ref shortEnd, ref desired, .4f, world.Planet.Radius);
            Assert.AreEqual(expectedShortEnd, shortEnd, "기존과 같은 f32 실제 이동 끝점");
            double longMinimum = NavTestTruth.SweptDistance(initial, destination, tree.LocalDirection, world.Planet.Radius);
            double shortMinimum = NavTestTruth.SweptDistance(initial, shortEnd, tree.LocalDirection, world.Planet.Radius);
            Assert.That(longMinimum, Is.EqualTo(1.599956704).Within(.000002));
            Assert.That(shortMinimum, Is.EqualTo(1.599884023).Within(.000002));
            Assert.Greater(longMinimum, 1.5999, "긴 호는 기존 물리 수치 허용량1e-4를 적용하면 통과한다");
            Assert.Less(shortMinimum, 1.5999, "반올림된 .4m 호는 같은 물리 기준을 약16마이크로미터 초과한다");
            Assert.IsTrue(SurfaceNav.ClearArc(initial, destination, world.Planet.Radius, .5f, .1f, oneTree));
            Assert.IsFalse(SurfaceNav.ClearArc(initial, shortEnd, world.Planet.Radius, .5f, .1f, oneTree), "허용량을 완화해서 통과시키면 안 된다");
            Metric.Log(FormattableString.Invariant($"Rounded-step positive setup: actual seed20261029 fresh obstacles47/treeIndex{treeIndex}, independent long minimum{longMinimum:G17}m CLEAR vs f32 .4m minimum{shortMinimum:G17}m BLOCKED; existing required1.6m/physical epsilon.0001m unchanged."));

            SurfaceMover mover = NavTestTruth.CreateMover(world, world.Planet, initial);
            mover.SetDestination(destination, 0);
            var sweep = new NavIndependentSweep(world, world.Planet);
            var stopWindow = new NavMotionWindow(); stopWindow.Push(mover.LocalDirection, world.Planet.Radius);
            Vector3 before = mover.LocalDirection;
            mover.SimStep(.1f);
            double firstMovement = NavTestTruth.Distance(before, mover.LocalDirection, world.Planet.Radius);
            Assert.That(firstMovement, Is.InRange(.395, .405), "첫 실제 Step이 약 .4m 움직여야 한다. 기존 코드는 거부된 경로를 붙들고 정지했다");
            Assert.IsTrue(SurfaceNav.ClearArc(before, mover.LocalDirection, world.Planet.Radius, .5f, .1f, oneTree));
            sweep.Check(before, mover.LocalDirection);
            bool stalled = stopWindow.Push(mover.LocalDirection, world.Planet.Radius);
            double pathLength = firstMovement;
            for (int step = 1; step < 200; step++)
            {
                before = mover.LocalDirection;
                world.Gm.SetPlayTime((step + 1) * .1);
                mover.SimStep(.1f);
                pathLength += NavTestTruth.Distance(before, mover.LocalDirection, world.Planet.Radius);
                sweep.Check(before, mover.LocalDirection);
                stalled |= stopWindow.Push(mover.LocalDirection, world.Planet.Radius);
            }
            Assert.IsFalse(stalled, "20게임초 동안 실제 위치10초 정지가 없어야 한다");
            Assert.Greater(pathLength, 75, "검사 호출만 하고 움직이지 않는 거짓 통과를 방지한다");
            Assert.AreEqual(200, mover.StepCount);
            Assert.Greater(sweep.ResourceChecks, 0);
            Assert.AreEqual(0, sweep.ResourcePenetrations);
            Assert.AreEqual(0, sweep.BuildingPenetrations);
            Assert.AreEqual(0, mover.DepenetrationStepCount, "고정된 합법 시작점이므로 외부 겹침 탈출을 사용할 이유가 없다");
            Metric.Log(FormattableString.Invariant($"Rounded-step recovery actual forest20s: first{firstMovement:G17}m, path{pathLength:G17}m, steps{mover.StepCount}, searches{mover.PathSearchCount}, stopped10s{stalled}, independent resource checks{sweep.ResourceChecks}/penetrations{sweep.ResourcePenetrations}, minimum gap{sweep.MinimumGap:G17}m."));
        }
    }
}
