using System;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>실제 거래 경로가 총점 대신 나무·광석 두 성분을 함께 지키는지 확인한다.</summary>
    public sealed class ResourceTransactionsPlayTests
    {
        TestWorld world;
        Wallet Wallet => world.Gm.Wallet;
        BuildingService Service => world.Gm.Buildings;
        static readonly Vector3 Home = TestWorld.Dir(30f, 20f);

        [TearDown] public void Cleanup() => world?.Dispose();

        void Make()
        {
            world = TestWorld.Create(c => { foreach (MeteorConfig meteor in c.meteors) meteor.fallSpeed = 0f; });
            world.Planet.RotationSpeedDeg = 0f;
            world.SetFunds(10000, 10000);
        }

        static int ConfiguredTotal(GameConfig c, BuildingKind kind)
        {
            switch (kind)
            {
                case BuildingKind.Extractor: return c.build.extractorCost;
                case BuildingKind.ExtractorTier2: return c.build.extractorTier2Cost;
                case BuildingKind.ExtractorTier3: return c.build.extractorTier3Cost;
                case BuildingKind.Turret: return c.build.turretCost;
                case BuildingKind.MissileLauncher: return c.build.missileLauncherCost;
                case BuildingKind.Laser: return c.build.laserCost;
                case BuildingKind.ShieldGenerator: return c.build.shieldGeneratorCost;
                case BuildingKind.Radar: return c.build.radarCost;
                case BuildingKind.Pylon: return c.build.pylonCost;
                case BuildingKind.LaunchPad: return c.build.launchPadCost;
                case BuildingKind.Transmitter: return c.build.transmitterCost;
                case BuildingKind.Receiver: return c.build.receiverCost;
                case BuildingKind.WirePoleMk1: return c.build.wirePoleMk1Cost;
                case BuildingKind.WirePoleMk2: return c.build.wirePoleMk2Cost;
                case BuildingKind.WirePoleMk3: return c.build.wirePoleMk3Cost;
                case BuildingKind.NukeSilo: return c.nuke.buildCost;
                case BuildingKind.Headquarters: return 0;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        [Test]
        public void AllSeventeenBuildingPrices_MatchTheIndependentWoodOreTable_AndPreserveConfiguredTotals()
        {
            Make();
            ResourceCost[] expected =
            {
                new ResourceCost(217,434), new ResourceCost(217,651), new ResourceCost(217,1085), new ResourceCost(109,976),
                new ResourceCost(326,1302), new ResourceCost(326,651), new ResourceCost(543,217), new ResourceCost(651,434),
                new ResourceCost(434,1736), new ResourceCost(434,1736), new ResourceCost(163,54), new ResourceCost(326,108),
                new ResourceCost(543,217), new ResourceCost(1085,5425), new ResourceCost(868,1736), new ResourceCost(2604,5208),
                ResourceCost.Zero,
            };
            Array kinds = Enum.GetValues(typeof(BuildingKind));
            Assert.AreEqual(17, kinds.Length);
            foreach (BuildingKind kind in kinds)
            {
                ResourceCost actual = Service.CostOf(kind);
                Assert.AreEqual(expected[(int)kind], actual, kind + ": 두 성분의 독립 명세");
                Assert.AreEqual(ConfiguredTotal(world.Config, kind), actual.Total, kind + ": 기존 총점 설정 유지");
            }
            Assert.AreEqual(new ResourceCost(1085,1628), world.Gm.Ships.BuildCost);
            Assert.AreEqual(world.Config.spaceship.buildCost, world.Gm.Ships.BuildCost.Total);
        }

        [TestCase(ResourceKind.Wood)]
        [TestCase(ResourceKind.Ore)]
        public void Building_WithEitherComponentShort_RefusesWithoutPayment_AndExactPairBuilds(ResourceKind lacking)
        {
            Make();
            ResourceCost price = Service.CostOf(BuildingKind.ExtractorTier3);
            world.SetFunds(lacking == ResourceKind.Wood ? price.Wood - 1 : price.Wood + 999, lacking == ResourceKind.Ore ? price.Ore - 1 : price.Ore + 999);
            ResourceCost before = Wallet.Balance;
            int events = 0;
            Wallet.Changed += _ => events++;
            Placement refused = Service.EvaluateAt(world.SurfacePoint(Home), Vector3.forward, null, BuildingKind.ExtractorTier3);
            Assert.AreEqual(PlaceResult.NotEnoughResources, refused.Result);
            Assert.IsNull(Service.Place(BuildingKind.ExtractorTier3, refused));
            Assert.AreEqual(before, Wallet.Balance);
            Assert.AreEqual(0, events);
            Assert.AreEqual(0, Building.All.Count);
            world.SetFunds(price.Wood, price.Ore);
            Placement valid = Service.EvaluateAt(world.SurfacePoint(Home), Vector3.forward, null, BuildingKind.ExtractorTier3);
            Assert.IsNotNull(Service.Place(BuildingKind.ExtractorTier3, valid));
            Assert.AreEqual(ResourceCost.Zero, Wallet.Balance);
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void UpgradesAndDemolition_PreserveEachComponent_AndRoundComponentsBeforeSumming(int tier)
        {
            Make();
            Extractor extractor = world.SpawnExtractor(Home, tier);
            ResourceCost install = Service.CostOf(extractor.Kind);
            ResourceCost spent = ResourceCost.Zero;
            for (int level = 1; level < 3; level++)
            {
                // Independent old-actual-pair -> measured-scale table (not new install *.6).
                ResourceCost price = level == 1
                    ? (tier == 1 ? new ResourceCost(131,260) : tier == 2 ? new ResourceCost(521,1042) : new ResourceCost(1563,3125))
                    : (tier == 1 ? new ResourceCost(217,434) : tier == 2 ? new ResourceCost(868,1736) : new ResourceCost(2604,5208));
                Assert.AreEqual(price, extractor.NextUpgradeCost);
                foreach (ResourceKind lacking in new[] { ResourceKind.Wood, ResourceKind.Ore })
                {
                    world.LeaveShort(price, lacking);
                    ResourceCost shortBalance = Wallet.Balance;
                    Assert.IsFalse(Service.TryUpgrade(extractor, out _));
                    Assert.AreEqual(shortBalance, Wallet.Balance);
                    Assert.AreEqual(level, extractor.Level);
                    Assert.AreEqual(spent, extractor.UpgradeSpent);
                }
                world.SetFunds(price.Wood, price.Ore);
                Assert.IsTrue(Service.TryUpgrade(extractor, out string message), message);
                Assert.AreEqual(ResourceCost.Zero, Wallet.Balance);
                spent += price;
                Assert.AreEqual(spent, extractor.UpgradeSpent);
            }
            Assert.AreEqual(tier == 1 ? new ResourceCost(348,694) : tier == 2 ? new ResourceCost(1389,2778) : new ResourceCost(4167,8333), spent);
            ResourceCost refund = install + spent.ScaleRounded(.5f);
            Assert.AreEqual(tier == 1 ? new ResourceCost(391,781) : tier == 2 ? new ResourceCost(1562,3125) : new ResourceCost(4688,9374), refund,
                "refund still rounds the actual accumulated upgrade payments per component; no second 217/20 scaling");
            Assert.AreEqual(refund, Service.RefundOf(extractor));
            Assert.IsTrue(Service.TryDemolish(extractor, out string demolished), demolished);
            Assert.AreEqual(refund, Wallet.Balance);
            StringAssert.Contains("나무 " + refund.Wood, demolished);
            StringAssert.Contains("광석 " + refund.Ore, demolished);
            Assert.AreEqual(new ResourceCost(2,4), EnergyMath.TierUpgradeCost(new ResourceCost(5,7), new[] { .5f }, 1));
        }

        [Test]
        public void Wires_RequireOnlyWood_AndRefundThePaidWoodWithoutChangingOre()
        {
            Make();
            Building first = world.SpawnTurret(Home);
            Building second = world.SpawnTurret(world.Offset(Home, 60f, Vector3.forward));
            world.SetFunds(32, 9999);
            ResourceCost before = Wallet.Balance;
            Assert.AreEqual(WireCheck.Funds, world.Gm.Wiring.Check(first, second, out _, out int price));
            Assert.AreEqual(33, price);
            Assert.IsFalse(world.Gm.Wiring.TryConnect(first, second, out _));
            Assert.AreEqual(before, Wallet.Balance);
            world.Fund(1,0);
            Assert.IsTrue(world.Gm.Wiring.TryConnect(first, second, out _));
            Assert.AreEqual(new ResourceCost(0,9999), Wallet.Balance);
            Assert.AreEqual(33, world.Gm.Power.LinkBetween(first, second).Cost);
            world.Config.wire.metersPerCost = 1f;
            Assert.IsTrue(world.Gm.Wiring.TryRemove(first, second, out int refund));
            Assert.AreEqual(33, refund, "설정이 바뀌어도 실제 지불한 나무를 돌려준다");
            Assert.AreEqual(new ResourceCost(33,9999), Wallet.Balance);
        }

        [Test]
        public void AutomaticPole_ChecksPolePairAndWireWoodTogether_BeforeCreatingAnything()
        {
            Make();
            Building first = world.SpawnTurret(Home);
            Placement spot = Service.EvaluateAt(world.SurfacePoint(world.Offset(Home,40f,Vector3.forward)), Vector3.forward, null, BuildingKind.WirePoleMk1);
            Assert.AreEqual(WireCheck.Ok, world.Gm.Wiring.CheckNewPole(first,spot,out _,out int wire,out ResourceCost price));
            Assert.AreEqual(new ResourceCost(163 + wire,54), price);
            foreach (ResourceKind lacking in new[] { ResourceKind.Wood, ResourceKind.Ore })
            {
                world.SetFunds(lacking == ResourceKind.Wood ? price.Wood - 1 : price.Wood + 999, lacking == ResourceKind.Ore ? price.Ore - 1 : price.Ore + 999);
                ResourceCost before = Wallet.Balance;
                int count = Building.All.Count;
                Assert.IsFalse(world.Gm.Wiring.TryConnectNewPole(first,spot,out WireCheck result,out Building pole));
                Assert.AreEqual(WireCheck.Funds,result);
                Assert.IsNull(pole);
                Assert.AreEqual(count,Building.All.Count);
                Assert.AreEqual(before,Wallet.Balance);
            }
            world.SetFunds(price.Wood,price.Ore);
            Assert.IsTrue(world.Gm.Wiring.TryConnectNewPole(first,spot,out _,out Building built));
            Assert.AreEqual(ResourceCost.Zero,Wallet.Balance);
            Assert.AreEqual(wire,world.Gm.Power.LinkBetween(first,built).Cost);
            Assert.IsTrue(Service.TryDemolish(built,out _));
            Assert.AreEqual(price,Wallet.Balance,"기둥 두 성분과 전선 나무가 각각 전액 회수된다");
        }

        [Test]
        public void NuclearWarheads_CannotSubstituteWoodForOre_AndChargeOreOnlyAtLaunch()
        {
            Make();
            var silo = (NukeSilo)world.SpawnBuilding(BuildingKind.NukeSilo,Vector3.up);
            Extractor source = world.SpawnExtractor(world.Offset(Vector3.up,25f,Vector3.right),2);
            Assert.IsTrue(world.Gm.Wiring.TryConnect(source,silo,out _));
            silo.EnsureRound();
            for (int i=0;i<3;i++) world.SpawnMeteor(MeteorSize.Small,silo.LaunchSocket.position + Vector3.up * 300f + Vector3.right * ((i-1)*20f));
            world.SetFunds(999,2169);
            Assert.IsFalse(silo.TryOrderStrike(world.Planet, Vector3.forward, out _));
            silo.Tick(10f);
            Assert.AreEqual(NukeState.Idle,silo.State);
            Assert.AreEqual(0,silo.LaunchCount);
            Assert.AreEqual(new ResourceCost(999,2169),Wallet.Balance);
            world.Fund(0,1);
            Assert.IsTrue(silo.TryOrderStrike(world.Planet, Vector3.forward, out string reason), reason);
            Assert.AreEqual(NukeState.Warning,silo.State);
            Assert.AreEqual(new ResourceCost(999,2170),Wallet.Balance,"경보 시작에는 지불하지 않는다");
            silo.Tick(world.Config.nuke.warningSeconds);
            Assert.AreEqual(1,silo.LaunchCount);
            Assert.AreEqual(new ResourceCost(999,0),Wallet.Balance);
        }

        [Test]
        public void Debris_GrantsOnlyOre_AndCannotBeCollectedTwice()
        {
            Make();
            world.SetFunds(17,23);
            Debris debris = Debris.Spawn(world.SurfacePoint(Home),25);
            Assert.IsNotNull(debris);
            Assert.AreEqual(25,debris.Collect(Wallet));
            Assert.AreEqual(new ResourceCost(17,48),Wallet.Balance);
            Assert.AreEqual(0,debris.Collect(Wallet));
            Assert.AreEqual(new ResourceCost(17,48),Wallet.Balance);
        }

        [TestCase(ResourceKind.Wood)]
        [TestCase(ResourceKind.Ore)]
        public void ShipConstruction_RequiresBothComponents_AndChargesTheExactPairOnce(ResourceKind lacking)
        {
            Make();
            LaunchPad pad = world.SpawnLaunchPad(Home);
            PlayerController player = world.SpawnPlayer(world.Offset(Home,20f,Vector3.forward));
            ResourceCost price = world.Gm.Ships.BuildCost;
            world.SetFunds(lacking == ResourceKind.Wood ? price.Wood - 1 : price.Wood + 999, lacking == ResourceKind.Ore ? price.Ore - 1 : price.Ore + 999);
            ResourceCost before = Wallet.Balance;
            Assert.IsTrue(world.Gm.Ships.UseShipyard(pad,player));
            Assert.IsFalse(world.Gm.Ships.Exists);
            Assert.AreEqual(before,Wallet.Balance);
            world.SetFunds(price.Wood,price.Ore);
            Assert.IsTrue(world.Gm.Ships.UseShipyard(pad,player));
            Assert.IsTrue(world.Gm.Ships.Exists);
            Assert.AreEqual(ResourceCost.Zero,Wallet.Balance);
            Assert.IsTrue(world.Gm.Ships.UseShipyard(pad,player));
            Assert.AreEqual(1,world.Gm.Ships.BuildCount);
            Assert.AreEqual(ResourceCost.Zero,Wallet.Balance,"같은 건조소에서 다시 호출해도 이중 결제하지 않는다");
        }
    }
}
