using System;
using NUnit.Framework;
using UnityEngine;
using ProjectMeteor.EditorTools;

namespace ProjectMeteor.Tests
{
    public class Phase4BalanceTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void Migration18_ChangesOnlyOldDefaults_AndPreservesCustomValues(bool custom)
        {
            var c = ScriptableObject.CreateInstance<GameConfig>();
            try
            {
                c.schemaVersion = 17;
                c.missileLauncher.missileSpeed = custom ? 321f : 80f;
                c.missileLauncher.missileLifetime = custom ? 9f : 4f;
                c.economy.startingResources = custom ? 1234 : 150;
                c.dropZone.exponent = custom ? 1.5f : 2f;
                c.dropZone.startRadius = 432f;
                c.dropZone.maxReachSeconds = 6789f;
                GameConfigMigrations.Apply(c);
                Assert.AreEqual(custom ? 321f : 250f, c.missileLauncher.missileSpeed);
                Assert.AreEqual(custom ? 9f : 8f, c.missileLauncher.missileLifetime);
                Assert.AreEqual(custom ? 1234 : 400, c.economy.startingResources);
                Assert.AreEqual(custom ? 1.5f : 2f, c.dropZone.exponent);
                Assert.AreEqual(432f, c.dropZone.startRadius);
                Assert.AreEqual(6789f, c.dropZone.maxReachSeconds);
                string once = JsonUtility.ToJson(c);
                Assert.AreEqual(0, GameConfigMigrations.Apply(c));
                Assert.AreEqual(once, JsonUtility.ToJson(c));
            }
            finally { UnityEngine.Object.DestroyImmediate(c); }
        }

        [Test]
        public void QuadraticRadius_TableAndLinearCompatibility_WithUnchangedEndpoints()
        {
            var c = new DropZoneConfig();
            Assert.AreEqual(2f, c.exponent);
            double full = Math.PI * 6000;
            foreach (int minute in new[] { 0, 5, 10, 20, 45, 60, 90 })
            {
                double fraction = minute / 90.0;
                double expected = 300 + (full - 300) * fraction * fraction;
                double actual = DropZoneMath.RadiusDouble(c, 6000, minute * 60);
                Assert.AreEqual(expected, actual, 1e-7);
                c.exponent = 1;
                double linear = DropZoneMath.RadiusDouble(c, 6000, minute * 60);
                Assert.AreEqual(300 + (full - 300) * fraction, linear, 1e-7);
                c.exponent = 2;
                Assert.LessOrEqual(actual, linear + 1e-7);
                Metric.Log($"4차 낙하구역 반경: {minute}분 선형 {linear:F4}m -> 지수2 {actual:F4}m");
            }
            Assert.AreEqual(full, DropZoneMath.RadiusDouble(c, 6000, 999999), 1e-7);
            Assert.AreEqual(300, DropZoneMath.RadiusDouble(c, 6000, -10));
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void InvalidExponent_FallsBackToLinear(float exponent)
        {
            var c = new DropZoneConfig { exponent = exponent };
            Assert.AreEqual(300 + (Math.PI * 6000 - 300) * 0.5,
                DropZoneMath.RadiusDouble(c, 6000, 2700), 1e-7);
        }
    }
}
