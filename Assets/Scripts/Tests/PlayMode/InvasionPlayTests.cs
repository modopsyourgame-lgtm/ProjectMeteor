using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public sealed class InvasionPlayTests
    {
        TestWorld world;
        [TearDown] public void Cleanup() => world?.Dispose();
        InvasionShip Spawn(int robots = 2, int drones = 1) => InvasionShip.Spawn(world.Gm, world.Planet, Vector3.up, robots, drones);

        [Test]
        public void DescentLandingUnloadAndDepartureKeepBoundaryTimeAndDeployExactlyOnce()
        {
            world = TestWorld.Create(c => c.planet.rotationSpeedDeg = 0);
            InvasionShip ship = Spawn();
            var transitions = new List<InvasionShipState>(); ship.StateChanged += transitions.Add;
            ship.SimStep(49.5f);
            Assert.AreEqual(20, ship.AltitudeMeters, .001); Assert.AreEqual(0, ship.DeployedCount);
            Assert.IsTrue(ship.IsPresent); Assert.AreEqual(.5, ship.SecondsToImpact, .0001);
            int version = InvasionShip.ObstacleVersion;
            ship.SimStep(.5f);
            Assert.AreEqual(InvasionShipState.Landed, ship.State); Assert.AreEqual(0, ship.AltitudeMeters);
            Assert.AreEqual(version + 1, InvasionShip.ObstacleVersion); Assert.IsTrue(ship.IsGroundObstacle); Assert.IsFalse(ship.IsPresent);
            ship.SimStep(2); Assert.AreEqual(InvasionShipState.Unloading, ship.State); Assert.AreEqual(0, ship.DeployedCount);
            ship.SimStep(1); Assert.AreEqual(1, ship.DeployedCount);
            ship.SimStep(2); Assert.AreEqual(3, ship.DeployedCount); Assert.AreEqual(0, ship.SuppressedCount);
            Assert.AreEqual(InvasionShipState.Ascending, ship.State); Assert.IsFalse(ship.IsGroundObstacle);
            Assert.AreEqual(version + 2, InvasionShip.ObstacleVersion);
            Assert.AreEqual(2, Enemy.Active.FindAll(e => e.Archetype == EnemyKind.Robot).Count);
            Assert.AreEqual(1, Enemy.Active.FindAll(e => e.Archetype == EnemyKind.Drone).Count);
            Assert.AreEqual(3, world.Gm.Stats.InvasionTroopsDeployed);
            ship.SimStep(42); ship.SimStep(1000);
            Assert.AreEqual(InvasionShipState.Departed, ship.State);
            Assert.IsFalse(ship.gameObject.activeSelf); Assert.IsFalse(InvasionShip.Active.Contains(ship));
            Assert.AreEqual(3, world.Gm.Stats.InvasionTroopsDeployed);
            CollectionAssert.AreEqual(new[] { InvasionShipState.Landed, InvasionShipState.Unloading, InvasionShipState.Ascending, InvasionShipState.Departed }, transitions);
            Metric.Log("P5S7 ship lifecycle: touchdown=50s unload=53/54/55s troops=2Robot+1Drone depart=96.6667s");
        }

        [Test]
        public void LargeAndSmallStepsHaveTheSamePhaseAltitudeAndTroopCount()
        {
            world = TestWorld.Create(c => c.planet.rotationSpeedDeg = 0);
            InvasionShip first = Spawn();
            for (int i = 0; i < 112; i++) first.SimStep(.5f);
            Assert.AreEqual(InvasionShipState.Ascending, first.State); Assert.AreEqual(60, first.AltitudeMeters, .001);
            first.Despawn();
            InvasionShip second = Spawn(); second.SimStep(56);
            Assert.AreEqual(InvasionShipState.Ascending, second.State); Assert.AreEqual(60, second.AltitudeMeters, .001);
            Assert.AreEqual(3, second.DeployedCount); Assert.AreEqual(6, world.Gm.Stats.InvasionTroopsDeployed);
        }

        [Test]
        public void OnlyDescendingShipsTakeDamageAndDestructionDropsOnceWithoutTroops()
        {
            world = TestWorld.Create(); ResourceCost before = world.Gm.Wallet.Balance;
            InvasionShip ship = Spawn(); ship.TakeDamage(1200); ship.TakeDamage(1200); ship.SimStep(100);
            Assert.AreEqual(InvasionShipState.Destroyed, ship.State); Assert.AreEqual(1, world.Gm.Stats.InvasionShipsShotDown);
            Assert.AreEqual(0, Enemy.Active.Count); Assert.AreEqual(1, Debris.All.Count); Assert.AreEqual(30, Debris.All[0].Amount);
            Assert.AreEqual(before, world.Gm.Wallet.Balance);
            InvasionShip landed = Spawn(); landed.SimStep(50); landed.TakeDamage(10000);
            Assert.AreEqual(1200, landed.Health); Assert.IsTrue(landed.IsAlive);
        }

        [Test]
        public void PopulationCapConsumesSuppressedTroopsWithoutADeferredBurst()
        {
            world = TestWorld.Create(c => c.enemy.maxActive = 1);
            InvasionShip ship = Spawn(); ship.SimStep(55);
            Assert.AreEqual(1, ship.DeployedCount); Assert.AreEqual(2, ship.SuppressedCount);
            Assert.AreEqual(0, ship.RemainingTroops); Assert.AreEqual(InvasionShipState.Ascending, ship.State);
            Enemy.Active[0].Despawn(); ship.SimStep(5); Assert.AreEqual(0, Enemy.Active.Count);
        }

        [Test]
        public void LandedShipKeepsItsAsteroidLocalPositionWhileTheBodyOrbits()
        {
            world = TestWorld.Create(asteroids: true);
            Asteroid body = world.Gm.Asteroids[0];
            InvasionShip ship = InvasionShip.Spawn(world.Gm, body, Vector3.right, 1, 1);
            ship.SimStep(50); Vector3 local = ship.transform.localPosition, before = ship.TargetPosition;
            world.StepSky(1); ship.SimStep(1);
            Assert.AreEqual(InvasionShipState.Landed, ship.State);
            Assert.AreEqual(local, ship.transform.localPosition);
            Assert.Less(Vector3.Distance(body.transform.TransformPoint(local), ship.transform.position), .001);
            Assert.Greater(Vector3.Distance(before, ship.TargetPosition), 1);
            Assert.Less(Vector3.Distance(ship.TargetPosition - before, ship.Velocity), .001);
            Assert.AreSame(body.transform, ship.transform.parent);
        }

        [Test]
        public void LegacyFifteenMinuteGraceAndConfiguredAttemptDeadlinesAreExact()
        {
            world = TestWorld.Create(c => { c.invasion.firstInvasionSeconds = 900; c.invasion.initialChance = 1; c.invasion.maxChance = 1; }, withHeadquarters: true, withInvasions: true);
            world.Gm.Invasions.SimStep(899); Assert.AreEqual(0, world.Gm.Invasions.AttemptCount); Assert.AreEqual(0, InvasionShip.Active.Count);
            world.Gm.Invasions.SimStep(1); Assert.AreEqual(1, world.Gm.Invasions.AttemptCount); Assert.AreEqual(1, InvasionShip.Active.Count);
            Assert.AreEqual(3, InvasionShip.Active[0].RemainingTroops);
            world.Gm.Invasions.SimStep(119); Assert.AreEqual(1, world.Gm.Invasions.AttemptCount);
            world.Gm.Invasions.SimStep(1); Assert.AreEqual(2, world.Gm.Invasions.AttemptCount); Assert.AreEqual(2, InvasionShip.Active.Count);
            world.Gm.Invasions.Running = false; world.Gm.Invasions.SimStep(1000);
            Assert.AreEqual(2, world.Gm.Invasions.AttemptCount);
        }

        [Test]
        public void DefaultTenMinuteGraceAndConfiguredAttemptDeadlinesAreExact()
        {
            world = TestWorld.Create(c => { c.invasion.initialChance = 1; c.invasion.maxChance = 1; }, withHeadquarters: true, withInvasions: true);
            Assert.AreEqual(600, world.Config.invasion.firstInvasionSeconds);
            world.Gm.Invasions.SimStep(599); Assert.AreEqual(0, world.Gm.Invasions.AttemptCount); Assert.AreEqual(0, InvasionShip.Active.Count);
            world.Gm.Invasions.SimStep(1); Assert.AreEqual(1, world.Gm.Invasions.AttemptCount); Assert.AreEqual(1, InvasionShip.Active.Count);
            Assert.AreEqual(3, InvasionShip.Active[0].RemainingTroops);
            world.Gm.Invasions.SimStep(119); Assert.AreEqual(1, world.Gm.Invasions.AttemptCount);
            world.Gm.Invasions.SimStep(1); Assert.AreEqual(2, world.Gm.Invasions.AttemptCount); Assert.AreEqual(2, InvasionShip.Active.Count);
            world.Gm.Invasions.Running = false; world.Gm.Invasions.SimStep(1000);
            Assert.AreEqual(2, world.Gm.Invasions.AttemptCount);
        }

        [Test]
        public void BodyChoiceUsesAllLivingBuildingsAndIncludesAsteroidOutposts()
        {
            world = TestWorld.Create(asteroids: true, withInvasions: true);
            Assert.IsNull(world.Gm.Invasions.ChooseBody());
            world.SpawnWirePole(Vector3.up);
            Asteroid asteroid = world.Gm.Asteroids[0];
            world.SpawnWirePole(asteroid, Vector3.up); world.SpawnWirePole(asteroid, Vector3.right); world.SpawnWirePole(asteroid, Vector3.forward);
            var rng = new System.Random(world.Config.invasion.seed);
            rng.NextDouble(); // empty-world ChooseBody consumes one sample
            int planet = 0, outpost = 0;
            for (int i = 0; i < 1000; i++)
            {
                bool expectPlanet = rng.NextDouble() < .25;
                CelestialBody selected = world.Gm.Invasions.ChooseBody();
                Assert.AreSame(expectPlanet ? world.Planet : asteroid, selected);
                if (selected == world.Planet) planet++; else outpost++;
            }
            Assert.Greater(planet, 0); Assert.Greater(outpost, planet);
            Assert.IsTrue(world.Gm.Invasions.TryLandingPoint(asteroid, out Vector3 landing));
            Assert.IsTrue(InvasionDirector.LandingIsClear(asteroid, landing, world.Config.invasion.footprintRadius));
            Metric.Log($"P5S7 weighted_bodies seed={world.Config.invasion.seed} planetBuildings=1 asteroidBuildings=3 samples=1000 planet={planet} asteroid={outpost}");
        }

        [Test]
        public void LandingSelectionRejectsBuildingNestAndAlreadyReservedShipFootprints()
        {
            world = TestWorld.Create();
            world.SpawnWirePole(Vector3.up);
            Assert.IsFalse(InvasionDirector.LandingIsClear(world.Planet, Vector3.up, 7.5f));
            Nest.Spawn(world.Gm, world.Planet, Vector3.right, 0);
            Assert.IsFalse(InvasionDirector.LandingIsClear(world.Planet, Vector3.right, 7.5f));
            InvasionShip.Spawn(world.Gm, world.Planet, Vector3.forward, 1, 0);
            Assert.IsFalse(InvasionDirector.LandingIsClear(world.Planet, Vector3.forward, 7.5f));
            Assert.IsTrue(InvasionDirector.LandingIsClear(world.Planet, Vector3.down, 7.5f));
        }

        [Test]
        public void DescentReservesConstructionAndObstructedTouchdownAbortsWithoutOverlapOrTroops()
        {
            world = TestWorld.Create(c => c.planet.rotationSpeedDeg = 0);
            InvasionShip ship = Spawn();
            Vector3 point = world.Planet.transform.TransformPoint(Vector3.up * world.Planet.Radius);
            Placement p = world.Gm.Buildings.EvaluateAt(world.Planet, point, Vector3.forward, null, BuildingKind.WirePoleMk1);
            Assert.AreEqual(PlaceResult.TooClose, p.Result);
            Assert.IsNull(world.Gm.Buildings.Place(BuildingKind.WirePoleMk1, p));
            // 별도 이동/관리 API로 접지 직전 장애물이 들어온 경우도 최종 경계가 막아야 한다.
            world.SpawnWirePole(Vector3.up);
            ship.SimStep(50);
            Assert.IsTrue(ship.LandingAborted); Assert.AreEqual(3, ship.SuppressedCount);
            Assert.AreEqual(0, ship.DeployedCount); Assert.AreEqual(0, Enemy.Active.Count);
            Assert.IsFalse(ship.IsGroundObstacle); Assert.AreNotEqual(InvasionShipState.Landed, ship.State);
            Assert.AreEqual(0, Debris.All.Count);
            InvasionShip smallSteps = Spawn();
            for (int i = 0; i < 100; i++) smallSteps.SimStep(.5f);
            Assert.IsTrue(smallSteps.LandingAborted);
            Assert.AreEqual(ship.State, smallSteps.State, "동일한 막힌 착륙점과 총50초는 스텝 분할에 무관하다");
            Assert.AreEqual(ship.AltitudeMeters, smallSteps.AltitudeMeters, .001);
            Assert.AreEqual(ship.SuppressedCount, smallSteps.SuppressedCount);
        }

        [Test]
        public void ReenabledLandedShipInvalidatesTheMoverCacheBeforeAnotherStep()
        {
            world = TestWorld.Create(c => c.planet.rotationSpeedDeg = 0);
            InvasionShip ship = Spawn(); ship.SimStep(50); ship.enabled = false;
            Vector3 start = NavTestTruth.Around(Vector3.up, 0, -8.4f, world.Planet.Radius);
            SurfaceMover mover = NavTestTruth.CreateMover(world, world.Planet, start);
            mover.SetDestination(NavTestTruth.Around(Vector3.up, 0, -30, world.Planet.Radius), 0);
            mover.SimStep(.0625f); Assert.AreEqual(0, mover.ObstacleCount);
            int version = InvasionShip.ObstacleVersion;
            ship.enabled = true; Assert.AreEqual(version + 1, InvasionShip.ObstacleVersion);
            mover.SetDestination(Vector3.up, 0); mover.SimStep(.1f);
            Assert.AreEqual(1, mover.ObstacleCount);
            double distance = NavTestTruth.Distance(mover.LocalDirection, Vector3.up, world.Planet.Radius);
            Assert.GreaterOrEqual(distance, ship.FootprintRadius + world.Config.nav.agentRadius + world.Config.nav.clearance - .0001, "기존 독립 충돌 허용 0.1mm 유지");
        }

        [Test]
        public void RegisteredActorsRunThroughTheSharedSimulationLoopAndStopOnGameOver()
        {
            world = TestWorld.Create(c => { c.planet.rotationSpeedDeg = 0; c.invasion.firstInvasionSeconds = 1; c.invasion.initialChance = 1; c.invasion.maxChance = 1; }, withHeadquarters: true, withInvasions: true);
            for (int i = 0; i < 4; i++) world.Gm.Sim.Step(.25f);
            Assert.AreEqual(1, InvasionShip.Active.Count);
            InvasionShip ship = InvasionShip.Active[0]; float altitude = ship.AltitudeMeters;
            for (int i = 0; i < 4; i++) world.Gm.Sim.Step(.25f);
            Assert.AreEqual(altitude - 40, ship.AltitudeMeters, .001);
            world.Gm.Headquarters.Break(); altitude = ship.AltitudeMeters;
            world.Gm.Sim.Step(1); ship.SimStep(1);
            Assert.AreEqual(altitude, ship.AltitudeMeters); Assert.AreEqual(1, world.Gm.Invasions.AttemptCount);
        }
    }
}
