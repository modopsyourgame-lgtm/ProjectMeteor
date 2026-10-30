using NUnit.Framework;

namespace ProjectMeteor.Tests
{
    public class HealthMathTests
    {
        [TestCase(20, 60, .5f, .5f, 5, 15)]
        [TestCase(7, 13, .25f, .5f, 1, 2)]
        [TestCase(11, 17, 1f, .5f, 6, 9)]
        [TestCase(100, 100, .3f, .5f, 15, 15)]
        [TestCase(100, 300, .1f, .5f, 5, 15)]
        [TestCase(1, 0, .001f, .5f, 1, 0)]
        [TestCase(0, 1, .001f, .5f, 0, 1)]
        [TestCase(20, 60, 0f, .5f, 0, 0)]
        [TestCase(20, 60, 1f, 0f, 0, 0)]
        [TestCase(20, 60, 2f, 2f, 20, 60)]
        [TestCase(-5, 60, .5f, .5f, 0, 15)]
        public void RepairCost_CeilsEachPositiveComponent_WithoutDecimalBoundaryOvercharge(int wood, int ore, float missing, float ratio, int expectedWood, int expectedOre)
        {
            Assert.AreEqual(new ResourceCost(expectedWood, expectedOre), HealthMath.RepairCost(new ResourceCost(wood, ore), missing, ratio));
        }

        [TestCase(150, 250, .2f, 30, 50)]
        [TestCase(151, 251, .2f, 30, 50)]
        [TestCase(149, 249, .2f, 29, 49)]
        [TestCase(4, 9, .2f, 0, 1)]
        [TestCase(10, 30, .1f, 1, 3)]
        [TestCase(150, 250, 0f, 0, 0)]
        [TestCase(150, 250, -1f, 0, 0)]
        [TestCase(150, 250, 2f, 150, 250)]
        [TestCase(-5, 9, .2f, 0, 1)]
        public void DeathLoss_FloorsEachComponent_AndNeverSpendsMoreThanTheBalance(int wood, int ore, float ratio, int expectedWood, int expectedOre)
        {
            Assert.AreEqual(new ResourceCost(expectedWood, expectedOre), HealthMath.DeathLoss(new ResourceCost(wood, ore), ratio));
        }

        [TestCase(50f, 150f, .5f, 7, 20)]
        [TestCase(100f, 150f, .5f, 4, 10)]
        [TestCase(1f, 150f, .5f, 10, 30)]
        [TestCase(142.5f, 150f, .5f, 1, 2)]
        [TestCase(0f, 150f, .5f, 10, 30)]
        [TestCase(-10f, 150f, .5f, 10, 30)]
        [TestCase(150f, 150f, .5f, 0, 0)]
        [TestCase(200f, 150f, .5f, 0, 0)]
        [TestCase(50f, 150f, 2f, 14, 40)]
        public void RepairFromHealth_KeepsTheHitPointNumeratorUntilAfterMultiplication(float current, float maximum, float ratio, int wood, int ore)
        {
            Assert.AreEqual(new ResourceCost(wood, ore), HealthMath.RepairCostForHealth(new ResourceCost(20, 60), current, maximum, ratio));
        }

        [TestCase(float.NaN, 150f)]
        [TestCase(float.PositiveInfinity, 150f)]
        [TestCase(float.NegativeInfinity, 150f)]
        [TestCase(50f, 0f)]
        [TestCase(50f, -1f)]
        [TestCase(50f, float.NaN)]
        [TestCase(50f, float.PositiveInfinity)]
        public void InvalidHitPointInputs_HaveNoRepairCharge(float current, float maximum)
        {
            Assert.AreEqual(ResourceCost.Zero, HealthMath.RepairCostForHealth(new ResourceCost(20, 60), current, maximum, .5f));
        }

        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void NonFiniteRatios_AreZero(float invalid)
        {
            var pair = new ResourceCost(100, 100);
            Assert.AreEqual(ResourceCost.Zero, HealthMath.RepairCost(pair, invalid, .5f));
            Assert.AreEqual(ResourceCost.Zero, HealthMath.RepairCost(pair, .5f, invalid));
            Assert.AreEqual(ResourceCost.Zero, HealthMath.DeathLoss(pair, invalid));
        }

        [Test]
        public void FullRatios_KeepTheIntMaximumExact_AndZeroComponentsRemainZero()
        {
            var pair = new ResourceCost(int.MaxValue, 0);
            Assert.AreEqual(pair, HealthMath.RepairCost(pair, 1, 1));
            Assert.AreEqual(pair, HealthMath.DeathLoss(pair, 1));
            Assert.AreEqual(ResourceCost.Zero, HealthMath.RepairCost(ResourceCost.Zero, 1, 1));
            Assert.AreEqual(ResourceCost.Zero, HealthMath.DeathLoss(ResourceCost.Zero, 1));
        }
    }
}
