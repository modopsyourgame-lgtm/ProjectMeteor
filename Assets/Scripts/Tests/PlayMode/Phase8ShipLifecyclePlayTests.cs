using System;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public sealed class Phase8ShipLifecyclePlayTests
    {
        TestWorld world;
        LaunchPad yard;
        SpaceshipSystem System => world.Gm.Ships;
        PlayerController Player => world.Gm.Player;
        [TearDown] public void Cleanup() => world?.Dispose();

        void Create(Action<GameConfig> settings = null)
        {
            world = TestWorld.Create(settings, withPlayer: true, withHeadquarters: true);
            yard = (LaunchPad)world.SpawnBuilding(BuildingKind.LaunchPad, Vector3.right);
        }
        Spaceship Buy()
        {
            ResourceCost price = System.BuildPrice;
            world.SetFunds(price.Wood, price.Ore);
            Assert.IsTrue(System.UseShipyard(yard, Player));
            Assert.IsTrue(System.Exists); Assert.AreEqual(ResourceCost.Zero, world.Gm.Wallet.Balance);
            return System.Ship;
        }
        void Board(Spaceship ship)
        {
            Player.transform.position = ship.BoardSocket.position + ship.transform.right;
            Assert.IsTrue(System.Board(Player)); Assert.IsTrue(Player.IsRiding);
        }

        [TestCase(0f, 500f)]
        [TestCase(9.999f, 500f)]
        [TestCase(10f, 500f)]
        [TestCase(10.001f, 499.998f)]
        [TestCase(60f, 400f)]
        [TestCase(259f, 2f)]
        [TestCase(260f, 0f)]
        public void ImpactUsesOnlyClosingSpeedAboveThreshold(float speed, float remaining)
        {
            Create(); Spaceship ship = Buy();
            Assert.AreEqual(500, ship.MaxHitPoints);
            ship.ApplyImpact(speed);
            Assert.AreEqual(remaining, ship.HitPoints, .0001);
            Assert.AreEqual(remaining == 0, ship.IsDestroyed);
            Assert.AreEqual(remaining > 0, System.Exists);
            Assert.AreEqual(0, world.Gm.Stats.PlayerDeaths, "an empty craft has no pilot to kill");
        }

        [Test]
        public void RepairUsesOriginalBuildingPricingOrderAndRequiresBothInventoryAmounts()
        {
            Create(); Spaceship ship = Buy();
            Assert.IsFalse(System.TryRepair(ship), "undamaged craft");
            ship.ApplyImpact(60);
            Assert.AreEqual(400, ship.HitPoints);
            Assert.AreEqual(new ResourceCost(109, 163), System.RepairCost,
                "100W/150O base *20% missing *50% repair =10W/15O; 217/20 total and wood round up");
            var shortFunds = new ResourceCost(109, 162);
            world.SetFunds(shortFunds.Wood, shortFunds.Ore);
            Assert.IsFalse(System.TryRepair(ship)); Assert.AreEqual(400, ship.HitPoints);
            Assert.AreEqual(shortFunds, world.Gm.Wallet.Balance, "one short component cannot debit the other");
            world.SetFunds(109, 163);
            Board(ship);
            Assert.IsFalse(System.TryRepair(ship)); Assert.AreEqual(400, ship.HitPoints);
            Assert.IsTrue(System.Disembark());
            Assert.IsTrue(System.TryRepair(ship)); Assert.AreEqual(500, ship.HitPoints);
            Assert.AreEqual(ResourceCost.Zero, world.Gm.Wallet.Balance);
            Assert.IsFalse(System.TryRepair(ship)); Assert.AreEqual(ResourceCost.Zero, System.RepairCost);
        }

        [Test]
        public void DiscountAlwaysUsesTheFirstFullQuoteAndRoundsEachCustomComponentUp()
        {
            // 11W + 13O is a customized price; componentwise halves give 6W + 7O.
            Create(c => { c.spaceship.buildCost = 24; c.spaceship.buildWood = 11; });
            Spaceship ship = Buy(); ship.ApplyImpact(60);
            Assert.AreEqual(new ResourceCost(2, 2), System.RepairCost, "custom price uses the existing direct repair ratio");
            for (int cycle = 1; cycle <= 2; cycle++)
            {
                ship.ApplyImpact(300); Assert.IsFalse(System.Exists);
                Assert.IsTrue(ship.IsDestroyed); Assert.IsFalse(System.TryRepair(ship));
                Assert.AreEqual(new ResourceCost(6, 7), System.BuildPrice);
                world.SetFunds(5, 7);
                Assert.IsTrue(System.UseShipyard(yard, Player), "E consumed; insufficient funds");
                Assert.IsFalse(System.Exists); Assert.AreEqual(new ResourceCost(5, 7), world.Gm.Wallet.Balance);
                ship = Buy();
                Assert.AreEqual(500, ship.HitPoints);
                Assert.AreEqual(cycle + 1, System.BuildCount);
                Assert.IsTrue(System.UseShipyard(yard, Player)); Assert.AreEqual(cycle + 1, System.BuildCount);
            }
            Assert.AreEqual(0, world.Gm.Stats.PlayerDeaths);
        }

        [Test]
        public void FreeDevelopmentBuildDoesNotMakeTheNextPaidRebuildFree()
        {
            Create(); world.SetFunds(0, 0);
            Assert.IsTrue(world.Gm.Dev.TrySetInfiniteResources(true));
            Assert.IsTrue(System.UseShipyard(yard, Player)); Assert.IsTrue(System.Exists);
            System.Ship.ApplyImpact(60);
            Assert.IsTrue(System.TryRepair(System.Ship)); Assert.AreEqual(500, System.Ship.HitPoints);
            Assert.AreEqual(ResourceCost.Zero, world.Gm.Wallet.Balance);
            System.Ship.ApplyImpact(300);
            Assert.IsTrue(world.Gm.Dev.TrySetInfiniteResources(false));
            Assert.AreEqual(new ResourceCost(543, 814), System.BuildPrice);
            Assert.IsTrue(System.UseShipyard(yard, Player)); Assert.IsFalse(System.Exists);
            Assert.AreEqual(1, System.BuildCount);
        }

        [TestCase(2713, 1085, 0f, 0, 0)]
        [TestCase(3, 0, 1e-30f, 0, 1)]
        [TestCase(3, 0, .5f, 0, 2)]
        public void ConfiguredRebuildFractionHonoursZeroAndRoundsOnlyPresentComponents(int total, int originalWood,
            float ratio, int wood, int ore)
        {
            Create(c => { c.spaceship.buildCost = total; c.spaceship.buildWood = originalWood; c.spaceship.rebuildRatio = ratio; });
            Spaceship first = Buy(); first.ApplyImpact(300);
            Assert.IsFalse(System.Exists); Assert.AreEqual(new ResourceCost(wood, ore), System.BuildPrice);
            Assert.IsFalse(world.Gm.Dev.InfiniteResourcesEnabled);
            Assert.AreEqual(500, Buy().HitPoints); Assert.AreEqual(2, System.BuildCount);
        }

        [Test]
        public void ActualFatalSurfaceCollisionKillsOnePilotOnceAndRestoresThePaidRebuildAtTheYard()
        {
            Create(); Spaceship ship = Buy(); Board(ship);
            ship.ApplyImpact(250); Assert.AreEqual(20, ship.HitPoints); Assert.IsTrue(Player.IsRiding);
            world.SetFunds(101, 211);
            Planet planet = world.Planet;
            Vector3 up = Vector3.forward;
            DVec3 start = planet.CenterExact + DVec3.From(up) * (planet.Radius + 1.0);
            ship.BeginFlight(start, planet.VelocityAt(start) - up * 80, SphereMath.SurfaceRotation(up, Vector3.right));
            var dive = new ShipInput { Thrust = Vector3.down };
            // A full accelerated input frame can continue to dispatch substeps after the lethal contact.
            for (int sub = 0; sub < 64; sub++) System.Tick(1f / 60, dive);
            Assert.IsTrue(ship.IsDestroyed); Assert.IsFalse(System.Exists); Assert.IsNull(System.Ship);
            Assert.IsFalse(System.IsPiloting); Assert.IsFalse(Player.IsRiding);
            Assert.IsTrue(world.Gm.PlayerHealth.IsDead); Assert.AreEqual(1, world.Gm.Stats.PlayerDeaths);
            Assert.AreEqual(new ResourceCost(81, 169), world.Gm.Wallet.Balance, "existing 20% componentwise death loss, once");
            ship.ApplyImpact(500); Assert.AreEqual(1, world.Gm.Stats.PlayerDeaths);
            Assert.IsFalse(System.UseShipyard(yard, Player), "dead players cannot buy a replacement");
            double deathTime = world.Gm.PlayTime;
            float delay = world.Config.health.respawnSeconds;
            world.Gm.SetPlayTime(deathTime + delay - .01); world.Gm.PlayerHealth.SimStep(0);
            Assert.IsTrue(world.Gm.PlayerHealth.IsDead);
            world.Gm.SetPlayTime(deathTime + delay); world.Gm.PlayerHealth.SimStep(0);
            Assert.IsFalse(world.Gm.PlayerHealth.IsDead); Assert.AreEqual(1, world.Gm.Stats.PlayerRespawns);
            Assert.Less(SphereMath.AngleBetween(world.Gm.HeadquartersExitDirection(), Player.transform.position - planet.Center), .01);
            Assert.AreEqual(new ResourceCost(543, 814), System.BuildPrice);
            Spaceship successor = Buy();
            Assert.AreNotSame(ship, successor); Assert.AreEqual(500, successor.HitPoints);
            Assert.AreEqual(2, System.BuildCount);
            Metric.Log($"[P8SHIP_CRASH] threshold={world.Config.spaceship.impactSafeSpeed} damagePerSpeed={world.Config.spaceship.impactDamagePerSpeed} " +
                       $"deaths={world.Gm.Stats.PlayerDeaths} respawns={world.Gm.Stats.PlayerRespawns} loss=20W/42O rebuild=543W/814O");
        }
    }
}
