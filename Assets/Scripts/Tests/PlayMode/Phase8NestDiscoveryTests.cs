using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public class Phase8NestDiscoveryTests
    {
        TestWorld world;
        [TearDown] public void Cleanup() => world?.Dispose();

        [TestCase(199.9f, true)]
        [TestCase(200f, true)]
        [TestCase(200.1f, false)]
        public void ActualSpatialDistanceIncludesAltitudeAndBoundary(float meters, bool expected)
        {
            world = TestWorld.Create(withPlayer: true);
            GameManager gm = world.Gm;
            Nest nest = Nest.Spawn(gm, gm.Planet, Vector3.up, 81);
            gm.Player.transform.position = nest.transform.position + gm.Planet.transform.up * meters;
            Assert.IsFalse(nest.IsDiscovered);
            gm.Detection.Refresh();
            Assert.AreEqual(expected, nest.IsDiscovered);
            if (!expected) return;
            gm.Player.transform.position += gm.Planet.transform.up * 2000;
            gm.Detection.Refresh();
            Assert.IsTrue(nest.IsDiscovered);
            CollectionAssert.Contains(Nest.Discovered, nest);
            nest.TakeDamage(nest.Health);
            CollectionAssert.DoesNotContain(Nest.Discovered, nest);
            Assert.AreEqual(0, gm.MapMarkers.Entries.Count);
        }

        [Test]
        public void PoweredSurfaceCoverageIsLocalToBodyAndDoesNotUseBaseDetectionAltitude()
        {
            world = TestWorld.Create(asteroids: true);
            GameManager gm = world.Gm;
            Vector3 inside = world.Offset(Vector3.up, 1499.9f, Vector3.forward);
            Vector3 outside = world.Offset(Vector3.up, 1500.1f, Vector3.forward);
            Nest near = Nest.Spawn(gm, gm.Planet, inside, 71);
            Nest far = Nest.Spawn(gm, gm.Planet, outside, 72);
            Radar radar = world.SpawnRadar(Vector3.up);
            Assert.AreEqual(0, radar.Efficiency);
            gm.Detection.Refresh();
            Assert.IsFalse(near.IsDiscovered);
            Assert.AreEqual(1, gm.Detection.RadarsCovering(inside));
            Assert.IsFalse(gm.Detection.HasPoweredRadarCoverage(gm.Planet, inside));
            world.PowerUp(radar);
            Assert.IsTrue(gm.Detection.HasPoweredRadarCoverage(gm.Planet, inside));
            Assert.IsFalse(gm.Detection.HasPoweredRadarCoverage(gm.Planet, outside));
            Assert.Greater(gm.Asteroids.Count, 0);
            Assert.IsFalse(gm.Detection.HasPoweredRadarCoverage(gm.Asteroids[0], inside));
            gm.Detection.Refresh();
            Assert.IsTrue(near.IsDiscovered); Assert.IsFalse(far.IsDiscovered);
            radar.Break();
            Assert.IsFalse(gm.Detection.HasPoweredRadarCoverage(gm.Planet, inside));
            gm.Detection.Refresh();
            Assert.IsTrue(near.IsDiscovered); Assert.IsFalse(far.IsDiscovered);
        }

        [Test]
        public void PilotingUsesActualShipPositionEvenIfPlayerRootIsCloseToNest()
        {
            world = TestWorld.Create(withPlayer: true);
            GameManager gm = world.Gm;
            Spaceship ship = HudShipTestUtil.BuildAndBoard(world, out _);
            Nest nest = Nest.Spawn(gm, gm.Planet, Vector3.up, 91);
            DVec3 position = DVec3.From(nest.transform.position);
            gm.Player.transform.position = nest.transform.position;
            ship.BeginFlight(position + new DVec3(0, 1000, 0), Vector3.zero, Quaternion.identity);
            gm.Detection.Refresh(); Assert.IsFalse(nest.IsDiscovered);
            ship.BeginFlight(position + new DVec3(0, 199, 0), Vector3.zero, Quaternion.identity);
            gm.Detection.Refresh(); Assert.IsTrue(nest.IsDiscovered);
        }
    }
}
