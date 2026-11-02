using System;
using NUnit.Framework;

namespace ProjectMeteor.Tests
{
    public class ResourceCostTests
    {
        [TestCase(60, 20, 20, 40)]
        [TestCase(240, 80, 80, 160)]
        [TestCase(720, 240, 240, 480)]
        [TestCase(10, 30, 10, 0)]
        [TestCase(10, -5, 0, 10)]
        [TestCase(-10, 5, 0, 0)]
        public void SplittingAConfiguredTotal_PreservesIt_AndClampsTheWoodShare(int total, int wood, int expectedWood, int expectedOre)
        {
            ResourceCost cost = ResourceCost.FromTotal(total, wood);
            Assert.AreEqual(expectedWood, cost.Wood);
            Assert.AreEqual(expectedOre, cost.Ore);
            Assert.AreEqual(Math.Max(0, total), cost.Total);
            Assert.IsTrue(cost.IsValid);
        }

        [Test]
        public void EqualTotalsWithDifferentComponents_AreDifferentCosts()
        {
            var wood = new ResourceCost(200, 0);
            var ore = new ResourceCost(0, 200);
            Assert.AreEqual(wood.Total, ore.Total);
            Assert.AreNotEqual(wood, ore);
            Assert.IsTrue(wood != ore);
            Assert.IsTrue(wood == new ResourceCost(200, 0));
            Assert.AreEqual(wood.GetHashCode(), new ResourceCost(200, 0).GetHashCode());
        }

        [Test]
        public void AddingAndSubtractingCosts_PreserveEachResource_AndExposeDeficits()
        {
            ResourceCost combined = new ResourceCost(15, 5) + new ResourceCost(3, 0);
            Assert.AreEqual(new ResourceCost(18, 5), combined, "기둥 + 나무 전선");
            Assert.AreEqual(new ResourceCost(-2, 5), combined - new ResourceCost(20, 0));
            Assert.IsFalse((combined - new ResourceCost(20, 0)).IsValid);
            Assert.AreEqual(new ResourceCost(0, 5), (combined - new ResourceCost(20, 0)).NonNegative());
            Assert.IsTrue(ResourceCost.Zero.IsZero);
            Assert.IsFalse(new ResourceCost(-1, 1).IsZero, "합계 0이어도 두 성분이 0인 것은 아니다");
        }

        [TestCase(20, 40, .6f, 12, 24)]
        [TestCase(80, 160, .6f, 48, 96)]
        [TestCase(240, 480, 1f, 240, 480)]
        [TestCase(1, 3, .5f, 0, 2)]
        [TestCase(233, 235, .5f, 116, 118)]
        [TestCase(1, 1, .5f, 0, 0)]
        public void Scaling_RoundsEachComponentToTheEvenNeighbour(int wood, int ore, float ratio, int expectedWood, int expectedOre)
        {
            ResourceCost result = new ResourceCost(wood, ore).ScaleRounded(ratio);
            Assert.AreEqual(expectedWood, result.Wood);
            Assert.AreEqual(expectedOre, result.Ore);
        }

        [Test]
        public void ExactlyDivisibleExtractorCostFixture_PreservesTheOneFourTwelveRatioInBothResources()
        {
            var config = new BuildConfig { extractorCost = 60, extractorWood = 20, extractorTier2Cost = 240, extractorTier2Wood = 80, extractorTier3Cost = 720, extractorTier3Wood = 240 }; // Original exactly-divisible rounding fixture; current odd-price rounding has separate golden coverage.
            ResourceCost tier1 = ResourceCost.FromTotal(config.extractorCost, config.extractorWood);
            ResourceCost tier2 = ResourceCost.FromTotal(config.extractorTier2Cost, config.extractorTier2Wood);
            ResourceCost tier3 = ResourceCost.FromTotal(config.extractorTier3Cost, config.extractorTier3Wood);
            Assert.AreEqual(new ResourceCost(20, 40), tier1);
            Assert.AreEqual(new ResourceCost(80, 160), tier2);
            Assert.AreEqual(new ResourceCost(240, 480), tier3);
            foreach (float ratio in new[] { 1f, .6f })
            {
                ResourceCost one = tier1.ScaleRounded(ratio);
                ResourceCost four = tier2.ScaleRounded(ratio);
                ResourceCost twelve = tier3.ScaleRounded(ratio);
                Assert.AreEqual(one.Wood * 4, four.Wood);
                Assert.AreEqual(one.Ore * 4, four.Ore);
                Assert.AreEqual(one.Wood * 12, twelve.Wood);
                Assert.AreEqual(one.Ore * 12, twelve.Ore);
            }
        }
    }

    public class WalletPairTests
    {
        [TestCase(10, 20, 3, 7, 7, 13)]
        [TestCase(10, 20, 3, 0, 7, 20)]
        [TestCase(10, 20, 0, 7, 10, 13)]
        [TestCase(10, 20, 0, 0, 10, 20)]
        public void AnAffordablePayment_ConsumesExactlyTheRequestedResources(int wood, int ore, int payWood, int payOre, int remainingWood, int remainingOre)
        {
            var wallet = new Wallet(new ResourceCost(wood, ore));
            var cost = new ResourceCost(payWood, payOre);
            Assert.IsTrue(wallet.CanAfford(cost));
            Assert.IsTrue(wallet.TrySpend(cost));
            Assert.AreEqual(remainingWood, wallet.Wood);
            Assert.AreEqual(remainingOre, wallet.Ore);
            Assert.AreEqual(remainingWood + remainingOre, wallet.Amount);
        }

        [TestCase(99, 1000, 100, 500)]
        [TestCase(1000, 499, 100, 500)]
        [TestCase(1000, 199, 0, 200)]
        [TestCase(2, 1000, 3, 0)]
        public void AShortComponent_RefusesTheWholeTransaction_EvenWithEnoughTotal(int wood, int ore, int needWood, int needOre)
        {
            var wallet = new Wallet(new ResourceCost(wood, ore));
            ResourceCost before = wallet.Balance;
            int changes = 0;
            wallet.Changed += _ => changes++;
            var cost = new ResourceCost(needWood, needOre);
            Assert.GreaterOrEqual(wallet.Amount, cost.Total, "합계는 충분하지만 필요한 성분 하나가 부족한 구성");
            Assert.IsFalse(wallet.CanAfford(cost));
            Assert.IsFalse(wallet.TrySpend(cost));
            Assert.AreEqual(before, wallet.Balance);
            Assert.AreEqual(0, changes, "거부 시 알림도 없다");
        }

        [Test]
        public void AnExactPayment_ChangesBothComponentsAtomically_AndNotifiesTheFinalBalanceOnce()
        {
            var wallet = new Wallet(new ResourceCost(100, 150));
            int changes = 0;
            wallet.Changed += balance =>
            {
                changes++;
                Assert.AreEqual(ResourceCost.Zero, balance);
                Assert.AreEqual(balance, wallet.Balance, "알림 시점에 두 성분의 차감이 모두 완료되어 있다");
            };
            Assert.IsTrue(wallet.TrySpend(new ResourceCost(100, 150)));
            Assert.AreEqual(0, wallet.Wood);
            Assert.AreEqual(0, wallet.Ore);
            Assert.AreEqual(0, wallet.Amount);
            Assert.AreEqual(1, changes);
        }

        [Test]
        public void OreIncomeAndWoodRefunds_DoNotChangeTheOtherComponent()
        {
            var wallet = new Wallet(new ResourceCost(150, 250));
            int changes = 0;
            wallet.Changed += _ => changes++;
            wallet.Add(new ResourceCost(0, 25));
            Assert.AreEqual(new ResourceCost(150, 275), wallet.Balance, "파편은 광석");
            wallet.Add(new ResourceCost(3, 0));
            Assert.AreEqual(new ResourceCost(153, 275), wallet.Balance, "전선 환불은 나무");
            Assert.AreEqual(428, wallet.Amount);
            Assert.AreEqual(2, changes);
            wallet.Add(ResourceCost.Zero);
            Assert.AreEqual(2, changes, "소득 0은 지갑 변경이 아니다");
        }

        [TestCase(-1, 2)]
        [TestCase(2, -1)]
        public void NegativeTransactions_AreRejected_WithoutChangingEitherResource(int wood, int ore)
        {
            var negative = new ResourceCost(wood, ore);
            Assert.Throws<ArgumentOutOfRangeException>(() => new Wallet(negative));
            var wallet = new Wallet(new ResourceCost(10, 20));
            int changes = 0;
            wallet.Changed += _ => changes++;
            Assert.IsFalse(wallet.CanAfford(negative));
            Assert.IsFalse(wallet.TrySpend(negative));
            Assert.Throws<ArgumentOutOfRangeException>(() => wallet.Add(negative));
            Assert.AreEqual(new ResourceCost(10, 20), wallet.Balance);
            Assert.AreEqual(0, changes);
        }
    }
}
