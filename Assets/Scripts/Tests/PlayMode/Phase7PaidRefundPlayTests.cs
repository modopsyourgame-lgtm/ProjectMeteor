using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 7차 2단계 (6차 독립 검사 M2): 철거 · 업그레이드 · 전선 환불은 가격표가 아니라 <b>실제로 낸 돈</b> 기준이다.
    /// 건물마다 설치 때 낸 비용을 적고(<see cref="Building.InstallPaid"/>), 업그레이드는 낸 비용을 누적하고(<see cref="Building.UpgradeSpent"/>), 전선 링크는 낸 나무를 든다(<see cref="PowerNetwork.Link.Cost"/>).
    /// F6 무료 건설은 낸 것이 0이라 철거해도 돌려받는 것이 없다 (예전에는 명목 가격만큼 실물 자원이 생겼다). 정상 지불은 그대로 100% / 업그레이드 50% 환불이다.
    /// </summary>
    public sealed class Phase7PaidRefundPlayTests
    {
        static readonly Vector3 Home = TestWorld.Dir(30, 20);
        TestWorld world;
        GameManager Gm => world.Gm;

        [SetUp]
        public void Create()
        {
            world = TestWorld.Create(c => { foreach (MeteorConfig meteor in c.meteors) meteor.fallSpeed = 0; });
            world.Planet.RotationSpeedDeg = 0;
            GameInput.Source = new FakeInput();
            world.Drain();
        }

        [TearDown]
        public void Cleanup()
        {
            world?.Dispose();
            world = null;
        }

        Placement Spot(BuildingKind kind, Vector3 direction) => Gm.Buildings.EvaluateAt(world.SurfacePoint(direction), Vector3.forward, null, kind);

        Building PlacePaid(BuildingKind kind, Vector3 direction, out ResourceCost paid)
        {
            ResourceCost price = Gm.Buildings.CostOf(kind);
            world.Fund(price.Wood, price.Ore);
            Placement spot = Spot(kind, direction);
            Assert.AreEqual(PlaceResult.Ok, spot.Result);
            Building built = Gm.Buildings.Place(kind, spot, out paid);
            Assert.IsNotNull(built);
            Assert.AreEqual(price, paid, "an ordinary placement pays the configured price");
            Assert.AreEqual(ResourceCost.Zero, Gm.Wallet.Balance);
            return built;
        }

        Building PlaceFree(BuildingKind kind, Vector3 direction)
        {
            Assert.IsTrue(Gm.Dev.TrySetInfiniteResources(true));
            Building built = Gm.Buildings.Place(kind, Spot(kind, direction), out ResourceCost paid);
            Assert.IsNotNull(built);
            Assert.AreEqual(ResourceCost.Zero, paid, "the F6 bypass pays nothing");
            return built;
        }

        [Test]
        public void OrdinaryPlacement_RecordsWhatWasPaid_AndDemolitionRefundsThatRoundedByTheConfiguredRatio()
        {
            Building turret = PlacePaid(BuildingKind.Turret, Home, out ResourceCost paid);
            Assert.AreEqual(paid, turret.InstallPaid);
            ResourceCost expected = paid.ScaleRounded(Mathf.Clamp01(Gm.Config.demolish.refundRatio));
            Assert.Greater(expected.Total, 0, "a paid turret has something to refund");
            Assert.AreEqual(expected, Gm.Buildings.RefundOf(turret));
            Assert.IsTrue(Gm.Buildings.TryDemolish(turret, out _));
            Assert.AreEqual(expected, Gm.Wallet.Balance, "demolition returns exactly the refund of what was paid");
        }

        [Test]
        public void FreePlacement_RecordsZero_AndDemolitionRefundsNothingEvenAfterTheCheatIsTurnedOff()
        {
            Building turret = PlaceFree(BuildingKind.Turret, Home);
            Assert.AreEqual(ResourceCost.Zero, turret.InstallPaid);
            Assert.AreEqual(ResourceCost.Zero, Gm.Buildings.RefundOf(turret));
            Assert.IsTrue(Gm.Dev.TrySetInfiniteResources(false), "turning the cheat off must not turn a free building into a paid one");
            Assert.AreEqual(ResourceCost.Zero, Gm.Buildings.RefundOf(turret));
            Assert.IsTrue(Gm.Buildings.TryDemolish(turret, out _));
            Assert.AreEqual(ResourceCost.Zero, Gm.Wallet.Balance, "a free building refunds nothing");
            Assert.AreEqual(ResourceCost.Zero, Gm.Wallet.Balance);
        }

        [Test]
        public void ABuildingPaidNormally_RefundsItsRealPaymentEvenIfTheCheatIsOnWhenItIsDemolished()
        {
            Building turret = PlacePaid(BuildingKind.Turret, Home, out ResourceCost paid);
            Assert.IsTrue(Gm.Dev.TrySetInfiniteResources(true));
            ResourceCost expected = paid.ScaleRounded(Mathf.Clamp01(Gm.Config.demolish.refundRatio));
            Assert.AreEqual(expected, Gm.Buildings.RefundOf(turret));
            Assert.IsTrue(Gm.Buildings.TryDemolish(turret, out _));
            Assert.AreEqual(expected, Gm.Wallet.Balance, "the refund follows the recorded payment, not the state of the cheat at demolition time");
        }

        [Test]
        public void Upgrades_AddOnlyWhatTheyActuallyCost_ToTheUpgradeRefundBasis()
        {
            Extractor extractor = (Extractor)PlacePaid(BuildingKind.Extractor, Home, out ResourceCost installPaid);

            // F6 upgrade: nothing paid, nothing added to the refund basis
            Assert.IsTrue(Gm.Dev.TrySetInfiniteResources(true));
            Assert.IsTrue(Gm.Buildings.TryUpgrade(extractor, out _));
            Assert.AreEqual(2, extractor.Level);
            Assert.AreEqual(ResourceCost.Zero, extractor.UpgradeSpent, "a free upgrade adds no refund basis");
            Assert.IsTrue(Gm.Dev.TrySetInfiniteResources(false));

            // ordinary upgrade: the real cost is added
            ResourceCost cost = extractor.NextUpgradeCost;
            world.Fund(cost.Wood, cost.Ore);
            Assert.IsTrue(Gm.Buildings.TryUpgrade(extractor, out _));
            Assert.AreEqual(3, extractor.Level);
            Assert.AreEqual(cost, extractor.UpgradeSpent);
            Assert.AreEqual(ResourceCost.Zero, Gm.Wallet.Balance);

            ResourceCost expected = installPaid.ScaleRounded(Mathf.Clamp01(Gm.Config.demolish.refundRatio))
                + cost.ScaleRounded(Mathf.Clamp01(Gm.Config.demolish.upgradeRefundRatio));
            Assert.AreEqual(expected, Gm.Buildings.RefundOf(extractor));
            Assert.IsTrue(Gm.Buildings.TryDemolish(extractor, out _));
            Assert.AreEqual(expected, Gm.Wallet.Balance);
        }

        [Test]
        public void AFreeWire_CarriesNoRefund_AndAPaidWireRefundsExactlyItsCost()
        {
            Building a = world.SpawnTurret(Home), b = world.SpawnTurret(world.Offset(Home, 60, Vector3.forward));
            Assert.IsTrue(Gm.Dev.TrySetInfiniteResources(true));
            Assert.IsTrue(Gm.Wiring.TryConnect(a, b, out WireCheck free), free.ToString());
            Assert.AreEqual(0, Gm.Power.LinkBetween(a, b).Cost, "a wire built for free carries no refund");
            Assert.IsTrue(Gm.Dev.TrySetInfiniteResources(false));
            Assert.IsTrue(Gm.Wiring.TryRemove(a, b, out int freeRefund));
            Assert.AreEqual(0, freeRefund);
            Assert.AreEqual(ResourceCost.Zero, Gm.Wallet.Balance, "removing a free wire mints nothing");

            Gm.Wiring.Check(a, b, out _, out int wireCost);
            Assert.Greater(wireCost, 0);
            world.Fund(wireCost, 0);
            Assert.IsTrue(Gm.Wiring.TryConnect(a, b, out WireCheck paidResult), paidResult.ToString());
            Assert.AreEqual(wireCost, Gm.Power.LinkBetween(a, b).Cost);
            Assert.AreEqual(ResourceCost.Zero, Gm.Wallet.Balance);
            Assert.IsTrue(Gm.Wiring.TryRemove(a, b, out int paidRefund));
            Assert.AreEqual(wireCost, paidRefund);
            Assert.AreEqual(new ResourceCost(wireCost, 0), Gm.Wallet.Balance, "a paid wire still refunds exactly what it cost");
        }

        [Test]
        public void ABuildingWithoutAPaymentRecord_FallsBackToTheListedPrice()
        {
            // Fixtures (and any scene-placed building) are made without the payment path. Real gameplay builds always go through Place and always have a record.
            Building turret = world.SpawnTurret(Home);
            Assert.IsNull(turret.InstallPaid);
            ResourceCost expected = Gm.Buildings.CostOf(BuildingKind.Turret).ScaleRounded(Mathf.Clamp01(Gm.Config.demolish.refundRatio));
            Assert.AreEqual(expected, Gm.Buildings.RefundOf(turret));
        }
    }
}
