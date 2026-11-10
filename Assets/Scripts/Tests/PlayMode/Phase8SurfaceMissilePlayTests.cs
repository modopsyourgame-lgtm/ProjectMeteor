using System;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public sealed class Phase8SurfaceMissilePlayTests
    {
        TestWorld world;
        [TearDown] public void Cleanup() => world?.Dispose();

        [TestCase(EnemyKind.Spider, 1f / 60)]
        [TestCase(EnemyKind.Drone, 1f / 60)]
        [TestCase(EnemyKind.Spider, 64f / 60)]
        public void ActualLauncherFiresOnlyWithRemoteRadar_AndHitsAcrossTheRotatingPlanet(EnemyKind kind, float dt)
        {
            world = TestWorld.Create(c => c.enemy.Get(kind).hitPoints = 1000);
            Planet body = world.Planet;
            MissileLauncher launcher = world.SpawnMissileLauncher(Vector3.up);
            var supply = world.SpawnExtractor(world.Offset(Vector3.up, 30, Vector3.forward), 2, 1);
            world.Gm.Power.Connect(supply, launcher);
            Enemy target = Enemy.Spawn(world.Gm, kind, body, body.transform.InverseTransformDirection(Vector3.down));
            Assert.IsNotNull(target);
            launcher.Tick(0);
            Assert.AreEqual(0, launcher.MissilesLaunched, "a distant enemy outside radar coverage is not a launch order");
            Radar radar = world.SpawnRadar(world.Offset(Vector3.down, 45, Vector3.right));
            var remoteSupply = world.SpawnExtractor(world.Offset(Vector3.down, 75, Vector3.right), 2, 1);
            world.Gm.Power.Connect(remoteSupply, radar);
            world.Gm.Detection.Refresh();
            launcher.Tick(0);
            Assert.AreEqual(1, launcher.MissilesLaunched); Assert.AreSame(target, launcher.CurrentTarget);
            var missile = Missile.Active[0];
            Assert.IsTrue(missile.IsSurfaceFlight); Assert.AreEqual(600, missile.Speed);
            Vector3 destination = body.transform.InverseTransformDirection(world.Offset(Vector3.down, 220, Vector3.forward));
            target.Mover.SetDestination(destination, 0);
            Vector3 targetStart = target.Mover.LocalDirection;
            double radians = Math.PI;
            float maxAltitude = float.NegativeInfinity;
            bool crossedQuarter = false, crossedThreeQuarters = false;
            int frames = 0;
            while (missile.Outcome == MissileOutcome.Flying && frames++ < Mathf.CeilToInt(90 / dt) + 2)
            {
                body.Step(dt); target.Mover.SimStep(dt); Physics.SyncTransforms();
                missile.Step(dt);
                Vector3 local = body.transform.InverseTransformPoint(missile.transform.position);
                float altitude = local.magnitude - body.Radius;
                maxAltitude = Mathf.Max(maxAltitude, altitude);
                Assert.GreaterOrEqual(altitude, -.01f, "the path must remain outside the surface");
                float angle = Vector3.Angle(local, Vector3.up);
                if (angle >= 45 && angle <= 60) crossedQuarter = true;
                if (angle >= 135 && angle <= 150) crossedThreeQuarters = true;
            }
            Assert.AreEqual(MissileOutcome.Hit, missile.Outcome); Assert.AreEqual(700f, target.Health);
            Assert.AreEqual(0, Missile.Active.Count); Assert.IsTrue(crossedQuarter && crossedThreeQuarters);
            double surfaceDistance = radians * body.Radius;
            double nominalPeak = world.Config.missileLauncher.groundArcPeakRatio * surfaceDistance;
            Assert.That(maxAltitude, Is.EqualTo(nominalPeak).Within(.15 * nominalPeak));
            Assert.Less(Vector3.Distance(missile.HitPoint, target.TargetPosition), .005f);
            Assert.Greater(Vector3.Angle(targetStart, target.Mover.LocalDirection), .05f, "actual moving target, not a frozen coordinate");
            // Independently integrate the ideal spherical parabola. The real path starts with
            // a launch bend and follows a moving target, so allow 5% for those differences.
            double nominalFlightTime = IdealArcLength(body.Radius, surfaceDistance, nominalPeak) / 600.0;
            Assert.That(missile.Age, Is.EqualTo(nominalFlightTime).Within(.05 * nominalFlightTime));
            Metric.Log($"[P8GROUND_MISSILE] kind={kind} surface={radians * body.Radius:F3}m dt={dt:R} " +
                       $"flight={missile.Age:F3}s peak={maxAltitude:F3}m error={Vector3.Distance(missile.HitPoint, target.TargetPosition):F6}m HP={target.Health}");
        }

        static double IdealArcLength(double radius, double surfaceDistance, double peak)
        {
            const int samples = 1000;
            double sum = 0;
            for (int i = 0; i < samples; i++)
            {
                double u = (i + .5) / samples;
                double h = 4 * peak * u * (1 - u);
                double horizontal = surfaceDistance * (1 + h / radius);
                double vertical = 4 * peak * (1 - 2 * u);
                sum += Math.Sqrt(horizontal * horizontal + vertical * vertical);
            }
            return sum / samples;
        }

        [TestCase(1f / 60)]
        [TestCase(64f / 60)]
        [TestCase(120f)]
        public void AntipodalPathConsumesOnlyItsAnalyticLength_RegardlessOfFrameBudget(float dt)
        {
            const double radius = 6000, height = 250, speed = 600;
            Vector3 from = Vector3.up * 6002f, to = Vector3.down * 6060f;
            var route = new SurfaceFlightPath(from, radius + height);
            double length = 0, expected = 248 + 6250 * Math.PI + 190;
            bool reached = false;
            for (int i = 0; i < 6000 && !reached; i++)
            {
                reached = route.Advance(to, speed * dt, out double used);
                Assert.GreaterOrEqual(used, 0); Assert.LessOrEqual(used, speed * dt);
                length += used;
                Assert.GreaterOrEqual(route.LocalPosition.magnitude, 6000);
            }
            Assert.IsTrue(reached); Assert.AreEqual(to, route.LocalPosition);
            Assert.AreEqual(expected, length, .0001);
            Assert.AreEqual(expected, SurfaceFlightPath.Distance(from, to, radius + height), .000001);
        }

        [TestCase(false, 1f / 60)]
        [TestCase(false, 64f / 60)]
        [TestCase(true, 64f / 60)]
        public void ActualWarheadDetonatesOnceAtLockedPlanetCoordinate_FromPlanetOrOrbitingOutpost(bool orbital, float dt)
        {
            world = TestWorld.Create();
            Planet planet = world.Planet;
            CelestialBody source = planet;
            if (orbital)
            {
                var go = new GameObject("Orbiting outpost"); world.Track(go);
                var asteroid = go.AddComponent<TestBody>();
                asteroid.StartOrbit(Vector3.zero, 9300f, .6f, 1f);
                source = asteroid;
            }
            var silo = (NukeSilo)world.SpawnBuilding(source, BuildingKind.NukeSilo, Vector3.up);
            Extractor extractor = world.SpawnExtractor(source, Quaternion.AngleAxis(15, Vector3.forward) * Vector3.up, 2, 1);
            world.Gm.Power.Connect(extractor, silo);
            world.SetFunds(0, world.Config.nuke.warheadCost);
            Vector3 localTarget = -planet.transform.InverseTransformPoint(silo.transform.position).normalized;
            Assert.IsTrue(silo.CanOrderStrike(planet, localTarget, out string reason), reason);
            Assert.IsTrue(silo.TryOrderStrike(planet, localTarget, out reason), reason);
            Assert.IsFalse(silo.TryOrderStrike(planet, -localTarget, out _));
            silo.Tick(world.Config.nuke.warningSeconds);
            Missile shot = silo.FlyingMissile;
            Assert.AreEqual(NukeState.Launching, silo.State); Assert.AreEqual(1, silo.LaunchCount);
            double estimate = silo.FlightSecondsTo(planet, localTarget);
            Vector3 worldAtLaunch = planet.transform.TransformPoint(localTarget * planet.Radius);
            // Escape the launch tube through the public flight path before advancing the moving bodies.
            shot.Step(.1f); Assert.IsTrue(silo.LastWarhead.IsClear);
            Assert.AreEqual(NukeState.Reloading, silo.State);
            while (shot.Outcome == MissileOutcome.Flying && shot.Age < world.Config.nuke.missileLifetime)
            {
                planet.Step(dt);
                if (source is TestBody asteroid) asteroid.StepViaMoveTo(dt);
                shot.Step(dt);
            }
            Vector3 current = planet.transform.TransformPoint(localTarget * planet.Radius);
            Assert.AreEqual(MissileOutcome.Hit, shot.Outcome); Assert.IsTrue(silo.LastWarhead.HasExploded);
            Assert.AreEqual(estimate, shot.Age, .015);
            Assert.Greater(Vector3.Distance(worldAtLaunch, current), 200);
            Assert.Less(Vector3.Distance(current, shot.HitPoint), .003f);
            Assert.AreEqual(1, silo.LaunchCount); Assert.AreEqual(0, world.Gm.Wallet.Ore);
            Assert.AreEqual(0, Missile.Active.Count);
            Metric.Log($"[P8COORDINATE] orbital={orbital} dt={dt:R} estimated={estimate:F5}s actual={shot.Age:F5}s " +
                       $"surfaceError={Vector3.Distance(current, shot.HitPoint):F6}m");
        }
    }
}
