using System;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public sealed class SurfaceNavPlanningMarginPlayTests
    {
        TestWorld world;
        Building pole;
        SurfaceMover mover;
        float Radius => world.Planet.Radius;
        double Required => pole.FootprintRadius + (double)world.Config.nav.agentRadius + world.Config.nav.clearance;

        [TearDown] public void Cleanup() => world?.Dispose();

        Vector3 At(double meters) => new Vector3(0, (float)Math.Cos(meters / Radius), (float)Math.Sin(meters / Radius)).normalized;

        void Create(double distance)
        {
            world = TestWorld.Create(c => { c.planet.rotationSpeedDeg = 0; c.build.footprint.wirePole = 1; });
            pole = world.SpawnWirePole(Vector3.up);
            mover = NavTestTruth.CreateMover(world, world.Planet, At(distance));
            Assert.AreEqual(1, pole.FootprintRadius);
        }

        double CenterDistance => NavTestTruth.Distance(mover.LocalDirection, Vector3.up, Radius);

        void AssertActualSweepClear(Vector3 previous)
        {
            double minimum = NavTestTruth.SweptDistance(previous, mover.LocalDirection, Vector3.up, Radius);
            Assert.GreaterOrEqual(minimum, Required - .0001,
                "계획 여유를 벗어나도 실제 원의 연속 호 안전 판정은 유지한다");
        }

        [TestCase(.1f)]
        [TestCase(.001f)]
        public void AnActualLegalPointBetweenTwoOpposingObstacles_LeavesThePlanningBandAtBothFrameSizes(float dt)
        {
            world = TestWorld.Create(c => { c.planet.rotationSpeedDeg = 0; c.build.footprint.wirePole = 1; });
            double angle = 1.6003 / Radius;
            Vector3 axis = new Vector3((float)Math.Sin(angle), (float)Math.Cos(angle), 0).normalized;
            pole = world.SpawnWirePole(axis);
            Building other = world.SpawnWirePole(new Vector3(-axis.x, axis.y, 0));
            mover = NavTestTruth.CreateMover(world, world.Planet, Vector3.up);
            Vector3[] centers =
            {
                world.Planet.transform.InverseTransformPoint(pole.transform.position).normalized,
                world.Planet.transform.InverseTransformPoint(other.transform.position).normalized
            };
            double expectedStep = world.Config.nav.groundSpeed * (double)dt;
            Vector3 provenEnd = At(expectedStep);
            double planningGain = 0;
            foreach (Vector3 center in centers)
            {
                double before = NavTestTruth.Distance(Vector3.up, center, Radius);
                Assert.Greater(before, Required, "구성: 초기 위치는 두 실제 점유 원 바깥이다");
                Assert.Less(before, Required + mover.ArrivalTolerance - .0001,
                    "구성: 같은 위치는 두 계획 여유 원 안에 있다");
                Assert.GreaterOrEqual(NavTestTruth.SweptDistance(Vector3.up, provenEnd, center, Radius), before - .000001,
                    "독립 양성 대조: 공통 수직의 실제 짧은 호는 안전하다");
                planningGain += NavTestTruth.Distance(provenEnd, center, Radius) - before;
            }
            if (dt < .01f)
                Assert.That(planningGain, Is.GreaterThan(0).And.LessThan(.0001),
                    ".004m 고주사율 스텝은 총 개선량이 최소100µm보다 작아 실제 짧은 호 fallback이 필요한 구성이다");
            mover.SetDestination(At(20), .1f);
            Vector3 previous = mover.LocalDirection;
            mover.SimStep(dt);
            Assert.Greater(mover.PlanningEgressStepCount, 0, "합법적인 여유 영역에서 그대로 정지하지 않는다");
            Assert.AreEqual(0, mover.DepenetrationStepCount, "실제 장애물 겹침으로 분류하지 않는다");
            Assert.That(NavTestTruth.Distance(previous, mover.LocalDirection, Radius), Is.InRange(expectedStep * .99, expectedStep * 1.01),
                "탈출도 순간이동 없이 설정된 속도의 실제 프레임 한 스텝이다");
            bool outsidePlanning = false;
            int limit = (int)Math.Ceiling(.1 / dt) + 2;
            for (int step = 0; step < limit; step++)
            {
                outsidePlanning = true;
                foreach (Vector3 center in centers)
                {
                    Assert.GreaterOrEqual(NavTestTruth.SweptDistance(previous, mover.LocalDirection, center, Radius), Required - .0001,
                        "계획 여유 이탈 중에도 실제 원의 연속 호 판정은 유지한다");
                    if (NavTestTruth.Distance(mover.LocalDirection, center, Radius) < Required + mover.ArrivalTolerance) outsidePlanning = false;
                }
                if (outsidePlanning) break;
                previous = mover.LocalDirection; mover.SimStep(dt);
            }
            Assert.IsTrue(outsidePlanning, "큰 스텝뿐 아니라 .004m 스텝도 계획 여유 영역 밖으로 빠져나와야 한다");
            Assert.AreEqual(0, mover.DepenetrationStepCount);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DestinationExemptionIsRecomputedOnCenterOrStopRadiusChange_EvenWhenTheActualObstacleCacheHits(bool changeOnlyStop)
        {
            Create(1.602);
            float stop = (float)Required;
            mover.SetDestination(Vector3.up, stop);
            Vector3 previous = mover.LocalDirection;
            mover.SimStep(.1f);
            Assert.IsTrue(mover.Reached, "정확한 목적지 점유 원은 계획 팽창을 면제해 정상 도착한다");
            AssertActualSweepClear(previous);
            Assert.That(CenterDistance, Is.InRange(Required + .0002, Required + .001),
                "구성: 실제로는 합법이지만 목적지가 바뀌면 계획 팽창 영역 안이 되는 지점에 도착한다");
            long queries = world.Gm.Navigation.QueryCount;
            long egress = mover.PlanningEgressStepCount;
            mover.SetDestination(changeOnlyStop ? Vector3.up : At(20), changeOnlyStop ? .1f : stop);
            previous = mover.LocalDirection;
            mover.SimStep(.1f);
            Assert.AreEqual(queries, world.Gm.Navigation.QueryCount, "실제 장애물 목록은 그대로 재사용하는 구성이다");
            Assert.Greater(mover.PlanningEgressStepCount, egress,
                "목적지 중심 또는 정지 반경이 바뀌면 이전 면제가 남지 않는다");
            AssertActualSweepClear(previous);
            Assert.AreEqual(0, mover.DepenetrationStepCount);

            egress = mover.PlanningEgressStepCount;
            mover.SetDestination(Vector3.up, stop);
            for (int step = 0; step < 10 && !mover.Reached; step++)
            {
                previous = mover.LocalDirection; mover.SimStep(.1f); AssertActualSweepClear(previous);
            }
            Assert.IsTrue(mover.Reached, "목적지 원으로 다시 지정하면 면제도 다시 적용된다");
            Assert.AreEqual(queries, world.Gm.Navigation.QueryCount);
            Assert.AreEqual(egress, mover.PlanningEgressStepCount);
            Assert.AreEqual(0, mover.DepenetrationStepCount);
            Assert.That(CenterDistance, Is.InRange(Required - .0001, Required + .002));
        }
    }
}
