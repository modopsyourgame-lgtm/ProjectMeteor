using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public class SphereMathTests
    {
        static readonly Vector3 Origin = Vector3.zero;

        [Test]
        public void SurfaceDistance_QuarterCircle_IsRadiusTimesHalfPi()
        {
            float d = SphereMath.SurfaceDistance(new Vector3(0, 150, 0), new Vector3(150, 0, 0), Origin, 150f);
            Assert.That(d, Is.EqualTo(150f * Mathf.PI / 2f).Within(1e-3f));
        }

        [TestCase(0.5f)]
        [TestCase(8f)]
        [TestCase(15.99f)]
        [TestCase(30f)]
        public void SurfaceDistance_IsAccurate_ForSmallArcs(float meters)
        {
            const float radius = 150f;
            Vector3 a = new Vector3(0, radius, 0);
            Vector3 b = Quaternion.AngleAxis(meters / radius * Mathf.Rad2Deg, Vector3.forward) * a;
            Assert.That(SphereMath.SurfaceDistance(a, b, Origin, radius), Is.EqualTo(meters).Within(2e-3f));
        }

        [Test]
        public void SurfaceDistance_IgnoresAltitude()
        {
            float onGround = SphereMath.SurfaceDistance(new Vector3(0, 150, 0), new Vector3(30, 148, 0), Origin, 150f);
            float flying = SphereMath.SurfaceDistance(new Vector3(0, 150, 0), new Vector3(30, 148, 0) * 2f, Origin, 150f);
            Assert.That(flying, Is.EqualTo(onGround).Within(1e-3f));
        }

        [Test]
        public void RaySphere_HitsNearSide()
        {
            var ray = new Ray(new Vector3(0, 0, -500), Vector3.forward);
            Assert.IsTrue(SphereMath.RaySphere(ray, Origin, 150f, out float t));
            Assert.That(t, Is.EqualTo(350f).Within(1e-3f));
        }

        [Test]
        public void RaySphere_MissesWhenAimedAway()
        {
            var ray = new Ray(new Vector3(0, 0, -500), Vector3.back);
            Assert.IsFalse(SphereMath.RaySphere(ray, Origin, 150f, out _));
        }

        [Test]
        public void SurfaceRotation_UpMatchesNormal_AndForwardIsTangent()
        {
            Vector3 normal = new Vector3(1, 2, -1).normalized;
            Quaternion q = SphereMath.SurfaceRotation(normal, new Vector3(0, 0, 1));
            Assert.That(Vector3.Angle(q * Vector3.up, normal), Is.LessThan(0.01f));
            Assert.That(Vector3.Dot(q * Vector3.forward, normal), Is.EqualTo(0f).Within(1e-5f));
        }

        [Test]
        public void SurfaceRotation_FallsBackWhenHintIsParallelToNormal()
        {
            Quaternion q = SphereMath.SurfaceRotation(Vector3.up, Vector3.up);
            Assert.That(Vector3.Angle(q * Vector3.up, Vector3.up), Is.LessThan(0.01f));
        }
    }

    public class BuildRulesTests
    {
        [TestCase(7.9f, false)]
        [TestCase(7.999f, false)]
        [TestCase(8.0f, true)]    // 정확히 최소 간격이면 허용
        [TestCase(8.001f, true)]
        [TestCase(20f, true)]
        public void MinimumSpacing_BlocksOnlyBelowTheLimit(float distance, bool expected)
        {
            Vector3 other = new Vector3(0, 150, 0);
            Vector3 point = other + new Vector3(distance, 0, 0);
            Assert.AreEqual(expected, BuildRules.IsFarEnough(point, other, 8f));
        }

        [Test]
        public void HasClearance_ChecksEveryExistingBuilding()
        {
            var others = new[] { new Vector3(0, 0, 0), new Vector3(100, 0, 0), new Vector3(50, 0, 50) };
            Assert.IsTrue(BuildRules.HasClearance(new Vector3(50, 0, 0), others, 8f));
            Assert.IsFalse(BuildRules.HasClearance(new Vector3(95, 0, 0), others, 8f), "두 번째 건물과 5m");
            Assert.IsTrue(BuildRules.HasClearance(new Vector3(0, 0, 0), new Vector3[0], 8f), "건물이 없으면 항상 가능");
        }
    }

    public class GameConfigTests
    {
        [Test]
        public void Defaults_DefineThreeMeteorSizes_WithGrowingStats()
        {
            GameConfig cfg = GameConfig.CreateDefault();
            try
            {
                Assert.AreEqual(3, cfg.meteors.Length);
                MeteorConfig s = cfg.GetMeteor(MeteorSize.Small);
                MeteorConfig m = cfg.GetMeteor(MeteorSize.Medium);
                MeteorConfig l = cfg.GetMeteor(MeteorSize.Large);

                Assert.Less(s.health, m.health);
                Assert.Less(m.health, l.health);
                Assert.Less(s.damageRadius, m.damageRadius);
                Assert.Less(m.damageRadius, l.damageRadius);
                Assert.Greater(s.fallSpeed, m.fallSpeed, "클수록 느리게 떨어진다");
                Assert.Greater(m.fallSpeed, l.fallSpeed);
                Assert.Less(s.planetDamage, m.planetDamage);
                Assert.Less(m.planetDamage, l.planetDamage);
                Metric.Log($"기본 설정 운석: 소(HP {s.health}, 반경 {s.damageRadius}, 속도 {s.fallSpeed}) 중(HP {m.health}, 반경 {m.damageRadius}, 속도 {m.fallSpeed}) 대(HP {l.health}, 반경 {l.damageRadius}, 속도 {l.fallSpeed})");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(cfg);
            }
        }

        [Test]
        public void MeteorCountPerEvent_GrowsAndIsCapped()
        {
            var wave = new WaveConfig { eventMeteorMin = 3, eventMeteorMax = 3, eventMeteorGrowth = 2, eventMeteorCap = 10 };
            var rng = new System.Random(20261102);
            Assert.AreEqual(3, wave.CountForEvent(rng, 1));
            Assert.AreEqual(5, wave.CountForEvent(rng, 2));
            Assert.AreEqual(9, wave.CountForEvent(rng, 4));
            Assert.AreEqual(10, wave.CountForEvent(rng, 5));
            Assert.AreEqual(10, wave.CountForEvent(rng, 99));
        }

        [Test]
        public void OutputTable_HasOneEntryPerLevel_AndIncreases()
        {
            GameConfig cfg = GameConfig.CreateDefault();
            try
            {
                Assert.AreEqual(cfg.energy.maxLevel, cfg.energy.outputByLevel.Length);
                for (int level = 2; level <= cfg.energy.maxLevel; level++)
                {
                    Assert.Greater(cfg.energy.GetBaseOutput(level), cfg.energy.GetBaseOutput(level - 1));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(cfg);
            }
        }
    }
}
