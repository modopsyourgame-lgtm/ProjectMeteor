using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public class Phase4MissilePlayTests
    {
        TestWorld world;
        [TearDown] public void Cleanup() => world?.Dispose();

        [TestCase(MeteorSize.Small, false)]
        [TestCase(MeteorSize.Medium, false)]
        [TestCase(MeteorSize.Large, false)]
        [TestCase(MeteorSize.Small, true)]
        [TestCase(MeteorSize.Medium, true)]
        [TestCase(MeteorSize.Large, true)]
        public void DefaultMissile_ActuallyHitsAt1500m_UsingPoweredRadarDetection(MeteorSize size, bool falling)
        {
            world = TestWorld.Create(c => { if (!falling) foreach (var meteor in c.meteors) meteor.fallSpeed = 0f; });
            // 사거리·유도 비행을 분리 검사한다. 자전 시 예상 낙하지점의 레이더 구역 이동은 기존 통합 시험이 지킨다.
            world.Planet.RotationSpeedDeg = 0f;
            var launcher = world.SpawnMissileLauncher(Vector3.up);
            var source = world.SpawnExtractor(world.Offset(Vector3.up, 20f, Vector3.right), 2, 1);
            world.Gm.Power.Connect(source, launcher);
            world.Gm.Power.Connect(source, world.SpawnRadar(world.Offset(Vector3.up, 20f, Vector3.forward)));
            world.Gm.Power.Connect(source, world.SpawnRadar(world.Offset(Vector3.up, 20f, Vector3.back)));
            Assert.AreEqual(250, world.Config.missileLauncher.missileSpeed);
            Assert.AreEqual(8, world.Config.missileLauncher.missileLifetime);
            Vector3 start = launcher.MuzzleWorldPosition + Vector3.up * 1500f;
            var target = world.SpawnMeteor(size, start);
            float initialHealth = target.Health;
            Assert.AreEqual(1500, Vector3.Distance(launcher.MuzzleWorldPosition, start), 0.001f);
            world.Gm.Detection.Refresh();
            Assert.IsTrue(target.IsDetected, "실제 레이더 규칙으로 탐지");
            launcher.Tick(0f);
            Assert.AreEqual(1, Missile.Active.Count);
            var missile = Missile.Active[0];
            for (int i = 0; i < 600 && missile.Outcome == MissileOutcome.Flying; i++)
            {
                target.Advance(1f / 60);
                missile.Step(1f / 60);
            }
            Assert.AreEqual(MissileOutcome.Hit, missile.Outcome);
            Assert.Less(missile.Age, 8f);
            Assert.AreEqual(initialHealth > world.Config.missileLauncher.damage, target.IsAlive);
            Assert.AreEqual(initialHealth - world.Config.missileLauncher.damage, target.Health);
            Assert.AreEqual(0, world.Gm.Stats.MeteorImpacts);
            Metric.Log($"4차 미사일1500m: {size} 낙하{falling}, {missile.Age:F4}초 명중, 피해{world.Config.missileLauncher.damage}, 최근접{missile.ClosestApproach:F4}m");
        }

        [Test]
        public void DefaultMissile_Flies2000mBeforeExpiry_WhenTargetIsLost()
        {
            world = TestWorld.Create();
            var go = UnityEngine.Object.Instantiate(world.Gm.Catalog.missilePrefab);
            var missile = go.GetComponent<Missile>();
            missile.Init(null, Vector3.forward, world.Config.missileLauncher);
            Vector3 start = go.transform.position;
            for (int i = 0; i < 31; i++) missile.Step(0.25f);
            Assert.AreEqual(MissileOutcome.Flying, missile.Outcome);
            missile.Step(0.25f);
            Assert.AreEqual(MissileOutcome.Expired, missile.Outcome);
            Assert.AreEqual(8f, missile.Age);
            Assert.AreEqual(2000f, Vector3.Distance(start, go.transform.position), 0.001f);
        }
    }
}
