using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public sealed class HostileNavigationPlayTests
    {
        TestWorld world;
        [TearDown] public void Cleanup() => world?.Dispose();
        Vector3 At(float z) => NavTestTruth.Around(Vector3.up, 0, z, world.Planet.Radius);

        [Test]
        public void NestRemovalInvalidatesAWarmMoverCacheWithoutChangingBuildingVersionOrMovingSixMeters()
        {
            world = TestWorld.Create(c => c.planet.rotationSpeedDeg = 0);
            Nest nest = Nest.Spawn(world.Gm, world.Planet, Vector3.up, 7);
            SurfaceMover mover = NavTestTruth.CreateMover(world, world.Planet, At(-5));
            mover.SetDestination(At(20), 0);
            mover.SimStep(.0625f);
            Assert.AreEqual(1, mover.ObstacleCount);
            long queries = world.Gm.Navigation.QueryCount;
            int structure = Building.StructureVersion;
            nest.Despawn();
            mover.SimStep(.0625f);
            Assert.AreEqual(structure, Building.StructureVersion);
            Assert.Greater(world.Gm.Navigation.QueryCount, queries);
            Assert.AreEqual(0, mover.ObstacleCount);
            Assert.AreEqual(0, world.Gm.Stats.NestsDestroyed);
        }

        [Test]
        public void ShipLandingAndTakingOffInvalidateAWarmCache_AndTheOtherBodyRemainsUnblocked()
        {
            world = TestWorld.Create(c => { c.planet.rotationSpeedDeg = 0; c.invasion.startAltitude = 1; c.invasion.descentSpeed = 1; c.invasion.landPause = 2; }, asteroids: true);
            InvasionShip ship = InvasionShip.Spawn(world.Gm, world.Planet, Vector3.up, 0, 0);
            SurfaceMover mover = NavTestTruth.CreateMover(world, world.Planet, At(-12));
            mover.SetDestination(At(-30), 0);
            mover.SimStep(.0625f);
            Assert.AreEqual(0, mover.ObstacleCount);
            long before = world.Gm.Navigation.QueryCount;
            int version = InvasionShip.ObstacleVersion;
            ship.SimStep(1);
            Assert.AreEqual(InvasionShipState.Landed, ship.State);
            Assert.Greater(InvasionShip.ObstacleVersion, version);
            mover.SimStep(.0625f);
            Assert.Greater(world.Gm.Navigation.QueryCount, before);
            Assert.AreEqual(1, mover.ObstacleCount);
            var otherBody = new List<NavObstacle>();
            world.Gm.Navigation.QueryObstacles(world.Gm.Asteroids[0], Vector3.up, 50, otherBody);
            Assert.AreEqual(0, otherBody.Count);
            before = world.Gm.Navigation.QueryCount;
            ship.SimStep(2);
            Assert.AreEqual(InvasionShipState.Ascending, ship.State);
            mover.SimStep(.0625f);
            Assert.Greater(world.Gm.Navigation.QueryCount, before);
            Assert.AreEqual(0, mover.ObstacleCount);
        }
    }
}
