using System;
using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    public sealed class DerivedPriceBoundaryTests
    {
        [Test]
        public void ScaleCeilsTheTotalAndWoodOnce_ThenUsesTheExactOreRemainder()
        {
            Assert.AreEqual(new ResourceCost(131, 260), PriceScaleMath.Scale(new ResourceCost(12, 24), 217));
            Assert.AreEqual(new ResourceCost(1563, 3125), PriceScaleMath.Scale(new ResourceCost(144, 288), 217));
            Assert.AreEqual(new ResourceCost(11, 11), PriceScaleMath.Scale(new ResourceCost(1, 1), 217));
            Assert.AreEqual(new ResourceCost(44, 108), PriceScaleMath.Scale(new ResourceCost(4, 10), 217));
            Assert.AreEqual(new ResourceCost(109, 976), PriceScaleMath.Scale(new ResourceCost(10, 90), 217));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(19)]
        [TestCase(20)]
        [TestCase(217)]
        [TestCase(int.MaxValue)]
        public void ScaleUsesWideIntermediatesAndOnlySaturatesItsFinalResult(int scale)
        {
            ResourceCost[] samples = { ResourceCost.Zero, new ResourceCost(1, 1),
                new ResourceCost(int.MaxValue, 0), new ResourceCost(0, int.MaxValue),
                new ResourceCost(int.MaxValue, int.MaxValue), new ResourceCost(int.MaxValue - 1, 1) };
            foreach (ResourceCost cost in samples)
            {
                decimal total = decimal.Ceiling(((decimal)cost.Wood + cost.Ore) * scale / 20m);
                decimal wood = decimal.Ceiling((decimal)cost.Wood * scale / 20m);
                int totalExpected = (int)Math.Min(int.MaxValue, total);
                int woodExpected = (int)Math.Min(totalExpected, wood);
                ResourceCost actual = PriceScaleMath.Scale(cost, scale);
                Assert.AreEqual(new ResourceCost(woodExpected, totalExpected - woodExpected), actual);
                Assert.AreEqual(totalExpected, actual.Total);
                Assert.IsTrue(actual.IsValid);
            }
        }

        [Test]
        public void ScaleTreatsNonpositiveScaleAsFreeAndNormalizesOnlyNegativeComponents()
        {
            Assert.AreEqual(ResourceCost.Zero, PriceScaleMath.Scale(new ResourceCost(12, 24), int.MinValue));
            Assert.AreEqual(ResourceCost.Zero, PriceScaleMath.Scale(new ResourceCost(12, 24), 0));
            Assert.AreEqual(new ResourceCost(0, 11), PriceScaleMath.Scale(new ResourceCost(-7, 1), 217));
            Assert.AreEqual(new ResourceCost(11, 0), PriceScaleMath.Scale(new ResourceCost(1, -7), 217));
        }

        [Test]
        public void EveryDefaultKindMatchesAnIndependentLegacyBasisAndCurrentPricePair()
        {
            var config = new DerivedPriceConfig();
            ResourceCost[] old = { new ResourceCost(20,40), new ResourceCost(20,60), new ResourceCost(20,100),
                new ResourceCost(10,90), new ResourceCost(30,120), new ResourceCost(30,60), new ResourceCost(50,20),
                new ResourceCost(60,40), new ResourceCost(40,160), new ResourceCost(40,160), new ResourceCost(15,5),
                new ResourceCost(30,10), new ResourceCost(50,20), new ResourceCost(100,500), new ResourceCost(80,160),
                new ResourceCost(240,480), new ResourceCost(100,100) };
            ResourceCost[] current = { new ResourceCost(217,434), new ResourceCost(217,651), new ResourceCost(217,1085),
                new ResourceCost(109,976), new ResourceCost(326,1302), new ResourceCost(326,651), new ResourceCost(543,217),
                new ResourceCost(651,434), new ResourceCost(434,1736), new ResourceCost(434,1736), new ResourceCost(163,54),
                new ResourceCost(326,108), new ResourceCost(543,217), new ResourceCost(1085,5425), new ResourceCost(868,1736),
                new ResourceCost(2604,5208), new ResourceCost(1085,1085) };
            Assert.AreEqual(17, config.bases.Length);
            Assert.AreEqual(17, Enum.GetValues(typeof(BuildingKind)).Length);
            for (int i = 0; i < old.Length; i++)
            {
                config.Resolve((BuildingKind)i, current[i], out ResourceCost basis, out int scale);
                Assert.AreEqual(old[i], basis, ((BuildingKind)i).ToString());
                Assert.AreEqual(217, scale);
                foreach (ResourceCost custom in new[] { new ResourceCost(current[i].Wood + 1, current[i].Ore),
                    new ResourceCost(current[i].Wood, current[i].Ore + 1), old[i], ResourceCost.Zero })
                {
                    config.Resolve((BuildingKind)i, custom, out basis, out scale);
                    Assert.AreEqual(custom, basis, "whole-pair mismatch preserves custom price");
                    Assert.AreEqual(20, scale);
                }
            }
        }

        [Test]
        public void ExplicitReferenceAndScaleChangesAreUsedOnlyWhenTheWholeCurrentPairMatches()
        {
            var config = new DerivedPriceConfig { scaleTwentieths = 31 };
            config.bases[0].total = 100; config.bases[0].wood = 25;
            config.Resolve(BuildingKind.Extractor, new ResourceCost(39, 116), out ResourceCost basis, out int scale);
            Assert.AreEqual(new ResourceCost(25, 75), basis); Assert.AreEqual(31, scale);
            Assert.AreEqual(new ResourceCost(24, 69), PriceScaleMath.Scale(EnergyMath.TierUpgradeCost(basis, new[] { .6f, 1f }, 1), scale));
            config.Resolve(BuildingKind.Extractor, new ResourceCost(38, 117), out basis, out scale);
            Assert.AreEqual(new ResourceCost(38, 117), basis); Assert.AreEqual(20, scale);
            config.bases = null;
            config.Resolve(BuildingKind.Extractor, new ResourceCost(7, 9), out basis, out scale);
            Assert.AreEqual(new ResourceCost(7, 9), basis); Assert.AreEqual(20, scale);
        }

        [Test]
        public void Migration34CreatesOnlyAMissingGroupAndPreservesItsExplicitUserReferences()
        {
            GameConfig config = GameConfig.CreateDefault();
            try
            {
                config.schemaVersion = 33; config.derivedPrices = null;
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 33, GameConfigMigrations.Apply(config));
                Assert.IsNotNull(config.derivedPrices); Assert.AreEqual(17, config.derivedPrices.bases.Length);
                config.schemaVersion = 33;
                config.derivedPrices.scaleTwentieths = 0;
                config.derivedPrices.bases[0].total = 123; config.derivedPrices.bases[0].wood = 0;
                string custom = JsonUtility.ToJson(config.derivedPrices);
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 33, GameConfigMigrations.Apply(config));
                Assert.AreEqual(custom, JsonUtility.ToJson(config.derivedPrices));
                string once = JsonUtility.ToJson(config);
                Assert.AreEqual(0, GameConfigMigrations.Apply(config));
                Assert.AreEqual(once, JsonUtility.ToJson(config));
            }
            finally { Object.DestroyImmediate(config); }
        }
    }
}
