using NUnit.Framework;

namespace ProjectMeteor.Tests
{
    /// <summary>새 추출기의 3종 × 3레벨 표와 설치·업그레이드 비용의 독립 명세 확인.</summary>
    public class ExtractorTierMathTests
    {
        [TestCase(1, 1, 30f)]
        [TestCase(1, 2, 45f)]
        [TestCase(1, 3, 60f)]
        [TestCase(2, 1, 90f)]
        [TestCase(2, 2, 120f)]
        [TestCase(2, 3, 150f)]
        [TestCase(3, 1, 220f)]
        [TestCase(3, 2, 290f)]
        [TestCase(3, 3, 360f)]
        public void EveryTierAndLevel_HasTheSpecifiedOutput(int tier, int level, float expected)
        {
            var energy = new EnergyConfig();
            Assert.AreEqual(expected, energy.GetBaseOutput(tier, level));
            Assert.AreEqual(expected, energy.outputByTier[(tier - 1) * 3 + level - 1]);
        }

        [TestCase(-20, -5, 30f)]
        [TestCase(0, 8, 60f)]
        [TestCase(8, 0, 220f)]
        [TestCase(20, 20, 360f)]
        public void TierAndLevel_AreClampedIndependently(int tier, int level, float expected)
        {
            Assert.AreEqual(expected, new EnergyConfig().GetBaseOutput(tier, level));
        }

        [Test]
        public void TheNewTable_CanBeEdited_WithoutChangingLegacyOutputs()
        {
            var energy = new EnergyConfig();
            CollectionAssert.AreEqual(new[] { 10f, 22f, 38f, 60f, 90f }, energy.outputByLevel);
            energy.outputByTier = new[] { 1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f, 9f };
            Assert.AreEqual(5f, energy.GetBaseOutput(2, 2));
            Assert.AreEqual(38f, energy.GetBaseOutput(3));
            energy.outputByTier = new[] { 7f };
            Assert.AreEqual(7f, energy.GetBaseOutput(3, 3), "짧은 사용자 표는 마지막 값으로 자른다");
            energy.outputByTier = null;
            Assert.AreEqual(0f, energy.GetBaseOutput(1, 1));
            energy.outputByTier = new float[0];
            Assert.AreEqual(0f, energy.GetBaseOutput(3, 3));
        }

        [TestCase(60, 36, 60)]
        [TestCase(240, 144, 240)]
        [TestCase(720, 432, 720)]
        [TestCase(61, 37, 61)]
        public void UpgradeCost_IsTheRoundedInstallCostTimesSixtyOrOneHundredPercent(int install, int toLevel2, int toLevel3)
        {
            float[] ratios = new EnergyConfig().upgradeCostRatios;
            Assert.AreEqual(toLevel2, EnergyMath.TierUpgradeCostInt(install, ratios, 1));
            Assert.AreEqual(toLevel3, EnergyMath.TierUpgradeCostInt(install, ratios, 2));
            Assert.AreEqual(2, EnergyMath.TierUpgradeCostInt(5, new[] { .5f }, 1), "정확한 .5 는 Mathf.RoundToInt 의 짝수 쪽 반올림");
        }

        [Test]
        public void TierDefaults_PreserveTheCostRatioFootprintAndThreeWireCapacity()
        {
            var build = new BuildConfig();
            Assert.AreEqual(build.extractorCost * 4, build.extractorTier2Cost);
            Assert.AreEqual(build.extractorCost * 12, build.extractorTier3Cost);
            Assert.AreEqual(5f, build.footprint.RadiusOf(BuildingKind.Extractor));
            Assert.AreEqual(8.8f, build.footprint.RadiusOf(BuildingKind.ExtractorTier2));
            Assert.AreEqual(15f, build.footprint.RadiusOf(BuildingKind.ExtractorTier3));
            Assert.AreEqual(3, new EnergyConfig().tierMaxLevel);
            Assert.AreEqual(3, new WireConfig().extractorCapacity);
            CollectionAssert.AreEqual(new[] { .55f, .8f, 1f }, new EnergyConfig().levelGlow);
            for (int tier = 1; tier <= 3; tier++)
            {
                var energy = new EnergyConfig();
                Assert.Less(energy.GetBaseOutput(tier, 1), energy.GetBaseOutput(tier, 2));
                Assert.Less(energy.GetBaseOutput(tier, 2), energy.GetBaseOutput(tier, 3));
                if (tier < 3) Assert.Less(energy.GetBaseOutput(tier, 3), energy.GetBaseOutput(tier + 1, 1));
            }
        }
    }
}
