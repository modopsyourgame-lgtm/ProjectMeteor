using System;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public sealed class SurfaceNavEscapeBoundaryPlayTests
    {
        TestWorld world;
        [TearDown] public void Cleanup() => world?.Dispose();

        static Vector3 End(Vector3 heading, double meters, double radius)
        {
            double angle = meters / radius;
            return new Vector3((float)(heading.x * Math.Sin(angle)), (float)Math.Cos(angle), (float)(heading.z * Math.Sin(angle))).normalized;
        }

        [Test]
        public void TwoSymmetricNewObstacles_AllowAnIndependentlyProvenBoundaryEscape_EvenWhenAllSixteenGridDirectionsFail()
        {
            world = TestWorld.Create(c => { c.planet.rotationSpeedDeg = 0; c.build.footprint.wirePole = 1; });
            Planet body = world.Planet;
            SurfaceMover mover = NavTestTruth.CreateMover(world, body, Vector3.up);
            // 기본 heading +Z를 보존한 채 먼저 빈 장애물 캐시를 만든다.
            mover.SetDestination(Vector3.up, 0); mover.SimStep(.1f);
            long queries = world.Gm.Navigation.QueryCount;
            Assert.Greater(queries, 0);
            double radians = 13 * Math.PI / 180;
            Vector3 axis = new Vector3((float)Math.Sin(radians), 0, (float)Math.Cos(radians));
            Vector3 perpendicular = new Vector3(axis.z, 0, -axis.x);
            mover.SetDestination(End(perpendicular, 20, body.Radius), .1f);
            Building[] obstacles =
            {
                world.SpawnWirePole(End(axis, 1.5, body.Radius)),
                world.SpawnWirePole(End(-axis, 1.5, body.Radius))
            };
            var centers = new Vector3[2];
            double required = 1 + world.Config.nav.agentRadius + world.Config.nav.clearance;
            Vector3 provenEnd = End(perpendicular, .4, body.Radius);
            for (int i = 0; i < obstacles.Length; i++)
            {
                Assert.AreEqual(1, obstacles[i].FootprintRadius);
                centers[i] = body.transform.InverseTransformPoint(obstacles[i].transform.position).normalized;
                double before = NavTestTruth.Distance(Vector3.up, centers[i], body.Radius);
                Assert.That(before, Is.EqualTo(1.5).Within(.001));
                Assert.Greater(required - before, .09, "구성: 두 원 모두 실제로 초기 겹침이 있다");
                Assert.GreaterOrEqual(NavTestTruth.SweptDistance(Vector3.up, provenEnd, centers[i], body.Radius), before - .0001,
                    "독립 양성 대조: 정확한 공통 수직 호는 어느 초기 겹침도 깊게 하지 않는다");
                Assert.Greater(NavTestTruth.Distance(provenEnd, centers[i], body.Radius), before + .05,
                    "독립 양성 대조: 실제 겹침이 줄어드는 탈출 경로가 있다");
            }
            int safeGridDirections = 0;
            for (int i = 0; i < 16; i++)
            {
                Vector3 candidate = Quaternion.AngleAxis(i * 22.5f, Vector3.up) * Vector3.forward;
                Vector3 end = End(candidate, .4, body.Radius);
                bool safe = true;
                foreach (Vector3 center in centers)
                {
                    double before = NavTestTruth.Distance(Vector3.up, center, body.Radius);
                    if (NavTestTruth.SweptDistance(Vector3.up, end, center, body.Radius) + .001 < before
                        || NavTestTruth.Distance(end, center, body.Radius) + .001 < before) safe = false;
                }
                if (safe) safeGridDirections++;
            }
            Assert.AreEqual(0, safeGridDirections, "독립 음성 대조: 종전16방향만으로는 실행 가능한 탈출을 찾을 수 없는 구성이다");

            Vector3 previous = mover.LocalDirection;
            mover.SimStep(.1f);
            Assert.Greater(world.Gm.Navigation.QueryCount, queries, "외부 장애물 생성으로 빈 캐시가 무효화된다");
            Assert.AreEqual(1, mover.DepenetrationStepCount);
            Assert.That(NavTestTruth.Distance(previous, mover.LocalDirection, body.Radius), Is.InRange(.395, .405),
                "실제 이동기는 순간이동 없이 설정된 .4m 한 스텝으로 탈출을 시작한다");
            foreach (Vector3 center in centers)
                Assert.GreaterOrEqual(NavTestTruth.SweptDistance(previous, mover.LocalDirection, center, body.Radius),
                    NavTestTruth.Distance(previous, center, body.Radius) - .0015);
            bool escaped = false;
            for (int step = 0; step < 20; step++)
            {
                escaped = true;
                foreach (Vector3 center in centers)
                    if (NavTestTruth.Distance(mover.LocalDirection, center, body.Radius) < required - .002) escaped = false;
                if (escaped) break;
                previous = mover.LocalDirection; mover.SimStep(.1f);
                foreach (Vector3 center in centers)
                {
                    double before = NavTestTruth.Distance(previous, center, body.Radius);
                    Assert.GreaterOrEqual(NavTestTruth.SweptDistance(previous, mover.LocalDirection, center, body.Radius),
                        Math.Min(required, before) - .0015, "복구 중에도 겹침은 단조 감소한다");
                }
            }
            Assert.IsTrue(escaped, "가능한 공통 경계 방향을 따라 두 장애물 밖으로 복구해야 한다");
        }
    }
}
