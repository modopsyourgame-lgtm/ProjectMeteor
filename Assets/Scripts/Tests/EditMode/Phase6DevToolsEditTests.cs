using System;
using System.IO;
using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    public sealed class Phase6DevToolsEditTests
    {
        [Test]
        public void FlightDefaultsAndMigration30_PreserveTheExistingUserGroup()
        {
            var config = GameConfig.CreateDefault();
            try
            {
                Assert.AreEqual(40, config.devTools.flightSpeed);
                Assert.AreEqual(10, config.devTools.flightBoostMultiplier);
                Assert.GreaterOrEqual(GameConfigMigrations.LatestVersion, 30);
                Assert.AreEqual(30, GameConfigMigrations.Steps[29].Version);
                config.devTools.flightSpeed = 73;
                config.devTools.flightBoostMultiplier = 6;
                config.devTools.enabled = false;
                config.devTools.timeMultipliers = new[] { 1, 3, 9 };
                string before = JsonUtility.ToJson(config.devTools);
                GameConfigMigrations.Steps[29].Apply(config);
                Assert.AreEqual(before, JsonUtility.ToJson(config.devTools));
                config.devTools = null;
                GameConfigMigrations.Steps[29].Apply(config);
                Assert.AreEqual(JsonUtility.ToJson(new DevToolsConfig()), JsonUtility.ToJson(config.devTools));
            }
            finally { Object.DestroyImmediate(config); }
        }

        [Test]
        public void BypassReportsZeroPaid_AndTurningItOffRestoresBothResourceChecks()
        {
            bool bypass = false;
            var wallet = new Wallet(new ResourceCost(17, 23), () => bypass);
            var expensive = new ResourceCost(100, 200);
            int events = 0; wallet.Changed += _ => events++;
            Assert.IsFalse(wallet.CanAfford(expensive));
            Assert.IsFalse(wallet.TrySpend(expensive, out ResourceCost refused));
            Assert.AreEqual(ResourceCost.Zero, refused);
            bypass = true;
            Assert.IsTrue(wallet.CanAfford(expensive));
            Assert.IsTrue(wallet.TrySpend(expensive, out ResourceCost free));
            Assert.AreEqual(ResourceCost.Zero, free);
            Assert.AreEqual(new ResourceCost(17, 23), wallet.Balance);
            Assert.AreEqual(0, events);
            wallet.Add(new ResourceCost(5, 7));
            Assert.AreEqual(new ResourceCost(22, 30), wallet.Balance);
            Assert.AreEqual(1, events, "income remains ordinary while payments are bypassed");
            bypass = false;
            Assert.IsFalse(wallet.CanAfford(expensive));
            Assert.IsFalse(wallet.TrySpend(expensive));
            Assert.IsTrue(wallet.TrySpend(new ResourceCost(22, 30), out ResourceCost paid));
            Assert.AreEqual(new ResourceCost(22, 30), paid);
            Assert.AreEqual(ResourceCost.Zero, wallet.Balance);
            Assert.AreEqual(2, events);
        }

        [TestCase(-1, 0)]
        [TestCase(0, -1)]
        [TestCase(-1, -1)]
        public void InvalidCostsRemainRejectedEvenWhenTheProviderAlwaysBypasses(int wood, int ore)
        {
            var wallet = new Wallet(new ResourceCost(17, 23), () => true);
            var invalid = new ResourceCost(wood, ore);
            int events = 0; wallet.Changed += _ => events++;
            Assert.IsFalse(wallet.CanAfford(invalid));
            Assert.IsFalse(wallet.TrySpend(invalid, out ResourceCost paid));
            Assert.IsFalse(wallet.TrySpendNormally(invalid));
            Assert.AreEqual(ResourceCost.Zero, paid);
            Assert.AreEqual(new ResourceCost(17, 23), wallet.Balance);
            Assert.AreEqual(0, events);
            Assert.Throws<ArgumentOutOfRangeException>(() => wallet.Add(invalid));
        }

        [Test]
        public void ForcedNormalPayment_IgnoresTheBypassAndStillRefusesAComponentDeficit()
        {
            var wallet = new Wallet(new ResourceCost(17, 23), () => true);
            int events = 0; wallet.Changed += _ => events++;
            Assert.IsFalse(wallet.TrySpendNormally(new ResourceCost(18, 0)));
            Assert.IsFalse(wallet.TrySpendNormally(new ResourceCost(0, 24)));
            Assert.AreEqual(0, events);
            Assert.IsTrue(wallet.TrySpendNormally(new ResourceCost(3, 4)));
            Assert.AreEqual(new ResourceCost(14, 19), wallet.Balance);
            Assert.AreEqual(1, events);
        }

        [Test]
        public void ReleaseAvailability_StillUsesTheExplicitNonDevelopmentFalseBranch()
        {
            string source = File.ReadAllText(Path.Combine(Application.dataPath, "Scripts/Runtime/Game/DevTools.cs"));
            int gate = source.IndexOf("#if UNITY_EDITOR || DEVELOPMENT_BUILD", StringComparison.Ordinal);
            int otherwise = source.IndexOf("#else", gate, StringComparison.Ordinal);
            int end = source.IndexOf("#endif", otherwise, StringComparison.Ordinal);
            Assert.GreaterOrEqual(gate, 0);
            StringAssert.Contains("return true;", source.Substring(gate, otherwise - gate));
            StringAssert.Contains("return false;", source.Substring(otherwise, end - otherwise));
            StringAssert.DoesNotContain("return true;", source.Substring(otherwise, end - otherwise));
            StringAssert.Contains("if (!CompiledIn) return false;", source);
            Assert.IsFalse(DevTools.IsAvailable(null));
            Assert.IsFalse(new DevToolState(null).Available);
            Assert.IsFalse(new DevToolState(null).TrySetFlight(true));
            Assert.IsFalse(new DevToolState(null).TrySetInfiniteResources(true));
            Metric.Log("Release gate source inspected; actual non-development compilation is a separate gate, not an Editor runtime pass claim.");
        }
    }
}
