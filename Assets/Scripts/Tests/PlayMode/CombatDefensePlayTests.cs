using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    public sealed class CombatDefensePlayTests
    {
        TestWorld world;
        [TearDown] public void Cleanup() => world?.Dispose();

        void Create(Action<GameConfig> tweak = null)
        {
            world = TestWorld.Create(c =>
            {
                c.planet.rotationSpeedDeg = 0;
                c.detection.baseAltitude = 5000; c.detection.maxAltitude = 7500;
                foreach (EnemyKind kind in Enum.GetValues(typeof(EnemyKind))) c.enemy.Get(kind).hitPoints = 10000;
                c.meteors[0].health = c.meteors[1].health = c.meteors[2].health = 10000;
                c.meteors[0].fallSpeed = c.meteors[1].fallSpeed = c.meteors[2].fallSpeed = 0;
                c.invasion.startAltitude = 800; c.invasion.descentSpeed = 1;
                tweak?.Invoke(c);
            });
        }

        Building Defense(BuildingKind kind)
        {
            Building building = world.SpawnBuilding(kind, Vector3.up);
            world.PowerUp(building);
            if (kind == BuildingKind.MissileLauncher)
                world.PowerUp(world.SpawnRadar(world.Offset(Vector3.up,100,Vector3.left)));
            return building;
        }
        static Vector3 Origin(Building building) => building is Turret turret ? turret.MuzzleWorldPosition :
            building is Laser laser ? laser.EmitterWorldPosition : ((MissileLauncher)building).MuzzleWorldPosition;
        static ICombatTarget Current(Building building) => building is Turret turret ? turret.CurrentTarget :
            building is Laser laser ? laser.CurrentTarget : ((MissileLauncher)building).CurrentTarget;
        static Meteor Legacy(Building building) => building is Turret turret ? turret.Target :
            building is Laser laser ? laser.Target : ((MissileLauncher)building).Target;
        static void Mode(Building building, TurretTargetMode mode)
        {
            if (building is Turret turret) turret.TargetMode = mode;
            else if (building is Laser laser) laser.TargetMode = mode;
            else ((MissileLauncher)building).TargetMode = mode;
        }
        static void Tick(Building building, float dt = 1)
        {
            if (building is Turret turret) turret.Tick(dt);
            else if (building is Laser laser) laser.Tick(dt);
            else ((MissileLauncher)building).Tick(dt);
        }
        void Center(ICombatTarget target, Vector3 point)
        {
            Physics.SyncTransforms();
            ((Component)target).transform.position += point - target.TargetPosition;
            Physics.SyncTransforms();
            Assert.Less(Vector3.Distance(point, target.TargetPosition), .002f);
        }
        Enemy EnemyAt(EnemyKind kind, Vector3 point)
        {
            Enemy enemy = Enemy.Spawn(world.Gm, kind, world.Planet, Vector3.up);
            Assert.IsNotNull(enemy); world.Track(enemy.gameObject); Center(enemy, point); return enemy;
        }
        InvasionShip Ship()
        {
            Vector3 landing = world.Offset(Vector3.up, 200, Vector3.right);
            InvasionShip ship = InvasionShip.Spawn(world.Gm, world.Planet, landing, 0, 0);
            Assert.IsNotNull(ship); world.Track(ship.gameObject); return ship;
        }
        Nest NestAt(Vector3 point)
        {
            Nest nest = Nest.Spawn(world.Gm, world.Planet, Vector3.up, 7);
            Assert.IsNotNull(nest); world.Track(nest.gameObject); Center(nest, point); return nest;
        }
        Missile MissileAt(ICombatTarget target, Vector3 point, Transform owner = null)
        {
            var go = new GameObject("Actual combat missile fixture"); world.Track(go); go.transform.position = point;
            Missile missile = go.AddComponent<Missile>();
            missile.InitCombat(target, (target.TargetPosition - point).normalized, world.Config.missileLauncher, owner);
            return missile;
        }
        BoxCollider Box(Transform parent, Vector3 center, Vector3 size)
        {
            var go = new GameObject("Physical combat occluder"); world.Track(go);
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.position = center;
            BoxCollider box = go.AddComponent<BoxCollider>(); box.size = size; return box;
        }

        [TestCase(BuildingKind.Turret)]
        [TestCase(BuildingKind.Laser)]
        [TestCase(BuildingKind.MissileLauncher)]
        public void AllThreeDefenses_SelectActualMixedActors_KeepMeteorCompatibility_AndReadTheOriginalListsImmediately(BuildingKind kind)
        {
            Create(c => { c.turret.damage = 0; c.laser.damagePerSecond = 0; c.missileLauncher.damage = 0; });
            Building defense = Defense(kind);
            Vector3 origin = Origin(defense);
            Enemy enemy = EnemyAt(EnemyKind.Spider, origin + Vector3.forward * 30 + Vector3.up * 20);
            Meteor meteor = world.SpawnMeteor(MeteorSize.Large, origin + Vector3.forward * 10 + Vector3.up * 40);
            Nest nest = NestAt(origin + Vector3.forward * 100 + Vector3.up * 10);
            InvasionShip ship = Ship(); Center(ship, origin + Vector3.forward * 50 + Vector3.up * 100);
            Assert.IsTrue(ship.SecondsToImpact < meteor.SecondsToImpact, "유한 침공 ETA가 무한 운석 ETA보다 작아도 운석 우선 규칙은 종류를 먼저 본다");
            Mode(defense, TurretTargetMode.Nearest); Tick(defense);
            Assert.AreSame(enemy, Current(defense)); Assert.IsNull(Legacy(defense));
            Mode(defense, TurretTargetMode.EnemyFirst); Tick(defense);
            Assert.AreSame(enemy, Current(defense));
            Mode(defense, TurretTargetMode.EarliestImpact); Tick(defense);
            Assert.AreSame(meteor, Current(defense)); Assert.AreSame(meteor, Legacy(defense));
            Enemy.Active.Clear(); // 복제 registry나 프레임 캐시를 쓰면 아래 선택이 낡는다.
            Mode(defense, TurretTargetMode.Nearest); Tick(defense);
            Assert.AreSame(meteor, Current(defense));
            Mode(defense, TurretTargetMode.EnemyFirst); Tick(defense);
            Assert.AreSame(nest, Current(defense));
        }

        [TestCase(BuildingKind.Turret)]
        [TestCase(BuildingKind.Laser)]
        [TestCase(BuildingKind.MissileLauncher)]
        public void EachDefenseHasItsOwnConfiguredPriorityAndThreeStepCycle(BuildingKind kind)
        {
            Create(c =>
            {
                c.turret.defaultTargetMode = TurretTargetMode.EnemyFirst;
                c.laser.defaultTargetMode = TurretTargetMode.EnemyFirst;
                c.missileLauncher.defaultTargetMode = TurretTargetMode.EnemyFirst;
            });
            Building first = world.SpawnBuilding(kind, Vector3.up);
            Building other = world.SpawnBuilding(kind, TestWorld.Dir(0, 89));
            var priority = (IPrioritizedDefense)first;
            Assert.AreEqual(TurretTargetMode.EnemyFirst, priority.TargetMode);
            priority.CycleTargetMode(); Assert.AreEqual(TurretTargetMode.EarliestImpact, priority.TargetMode);
            priority.CycleTargetMode(); Assert.AreEqual(TurretTargetMode.Nearest, priority.TargetMode);
            priority.CycleTargetMode(); Assert.AreEqual(TurretTargetMode.EnemyFirst, priority.TargetMode);
            Assert.AreEqual(TurretTargetMode.EnemyFirst, ((IPrioritizedDefense)other).TargetMode);
        }

        [UnityTest]
        public IEnumerator ActualTInputCyclesTheAimedLaserAndLauncher_WithoutChangingTheOtherDefense()
        {
            Create();
            var input = new FakeInput(); GameInput.Source = input;
            world.CreateCamera();
            PlayerController player = world.SpawnPlayer(Vector3.up);
            PlayerInteractor interactor = player.GetComponent<PlayerInteractor>();
            Vector3 direction = world.Offset(Vector3.up, 6, player.transform.forward);
            MissileLauncher other = world.SpawnMissileLauncher(world.Offset(Vector3.up, 12, -player.transform.forward));
            foreach (BuildingKind kind in new[] { BuildingKind.Laser, BuildingKind.MissileLauncher })
            {
                Building aimed = world.SpawnBuilding(kind, direction);
                yield return null; yield return null;
                Assert.AreSame(aimed, interactor.AimedBuilding);
                var priority = (IPrioritizedDefense)aimed;
                foreach (TurretTargetMode expected in new[] { TurretTargetMode.EnemyFirst, TurretTargetMode.EarliestImpact, TurretTargetMode.Nearest })
                {
                    input.TargetModePressed = true; yield return null; input.TargetModePressed = false;
                    Assert.AreEqual(expected, priority.TargetMode);
                    Assert.AreEqual(TurretTargetMode.Nearest, other.TargetMode);
                    Assert.AreEqual(aimed.DisplayName + " 조준 기준: " + TargetSelector.Label(expected), world.Gm.ToastText);
                }
                aimed.Dismantle(); yield return null; yield return null;
            }
        }

        [TestCase(BuildingKind.Turret)]
        [TestCase(BuildingKind.Laser)]
        [TestCase(BuildingKind.MissileLauncher)]
        public void ActualEnemiesReceiveDamageThroughAllThreeExistingWeaponPaths(BuildingKind kind)
        {
            Create(); Building defense = Defense(kind);
            Enemy enemy = EnemyAt(EnemyKind.Robot, Origin(defense) + Vector3.forward * 35 + Vector3.up * 20);
            float before = enemy.Health;
            Tick(defense);
            Assert.AreSame(enemy, Current(defense)); Assert.IsNull(Legacy(defense));
            if (defense is MissileLauncher)
            {
                Assert.AreEqual(1, Missile.Active.Count);
                Missile shot = Missile.Active[0];
                Assert.AreSame(enemy, shot.CurrentTarget); Assert.IsNull(shot.Target);
                for (int i = 0; i < 200 && shot.Outcome == MissileOutcome.Flying; i++) shot.Step(.02f);
                Assert.AreEqual(MissileOutcome.Hit, shot.Outcome);
            }
            Assert.Less(enemy.Health, before);
        }

        [TestCase(BuildingKind.Turret)]
        [TestCase(BuildingKind.Laser)]
        [TestCase(BuildingKind.MissileLauncher)]
        public void ARealBuildingColliderBlocksNewTargets_AndRemovingItRestoresTheSameWeaponPath(BuildingKind kind)
        {
            Create(); Building defense = Defense(kind);
            Vector3 origin = Origin(defense);
            Enemy enemy = EnemyAt(EnemyKind.Spider, origin + Vector3.forward * 50 + Vector3.up * 10);
            Building wall = world.SpawnWirePole(world.Offset(Vector3.up, 25, Vector3.forward));
            Box(wall.transform, origin + Vector3.forward * 25, new Vector3(8, 60, 4));
            float before = enemy.Health;
            Assert.IsFalse(TargetSelector.HasLineOfFire(enemy, origin, defense.transform));
            Tick(defense);
            Assert.IsNull(Current(defense)); Assert.AreEqual(before, enemy.Health);
            Assert.AreEqual(0, Missile.Active.Count);
            wall.gameObject.SetActive(false);
            Assert.IsTrue(TargetSelector.HasLineOfFire(enemy, origin, defense.transform), "같은 실제 표적의 차폐 제거 양성 대조");
            Tick(defense);
            Assert.AreSame(enemy, Current(defense));
            if (defense is MissileLauncher launcher) Assert.Greater(launcher.MissilesLaunched, 0);
            else Assert.Less(enemy.Health, before);
        }

        [Test]
        public void MissileMotionHitsANewWallBeforeItsTarget_AndOwnerColliderExclusionHasAnIndependentPositiveControl()
        {
            Create(c => { c.missileLauncher.missileSpeed = 1000; c.missileLauncher.damage = 5; });
            Turret owner = world.SpawnTurret(Vector3.up);
            Vector3 origin = owner.transform.position + Vector3.up * 30;
            Enemy target = EnemyAt(EnemyKind.Robot, origin + Vector3.forward * 50);
            Box(owner.transform, origin + Vector3.forward * 5, Vector3.one * 3);
            Assert.IsFalse(TargetSelector.HasLineOfFire(target, origin, null), "물리 광선에 자기 부품이 실제로 걸리는 대조");
            Assert.IsTrue(TargetSelector.HasLineOfFire(target, origin, owner.transform));
            float before = target.Health;
            Missile blocked = MissileAt(target, origin);
            blocked.Step(.1f);
            Assert.AreEqual(MissileOutcome.Blocked, blocked.Outcome);
            Assert.AreEqual(before, target.Health);
            Missile clear = MissileAt(target, origin, owner.transform);
            clear.Step(.1f);
            Assert.AreEqual(MissileOutcome.Hit, clear.Outcome);
            Assert.AreEqual(before - 5, target.Health);

            // 실제 표적 구(.5m) 앞이지만 명중 여유 구(1m) 안의 얇은 벽도 뚫으면 안 된다.
            Box(null, origin + Vector3.forward * 49.3f, new Vector3(4, 4, .1f));
            before = target.Health;
            Missile lateWall = MissileAt(target, origin, owner.transform);
            lateWall.Step(.1f);
            Assert.AreEqual(MissileOutcome.Blocked, lateWall.Outcome);
            Assert.AreEqual(before, target.Health);
            Assert.Less(lateWall.HitPoint.z, target.TargetPosition.z - .5f);
        }

        [TestCase(14f, MissileOutcome.Hit)]
        [TestCase(9f, MissileOutcome.Blocked)]
        [TestCase(9.47f, MissileOutcome.Blocked)]
        public void DirectMissileChecksTheFlownSegmentAndHitMarginButNotTheWallBeyondContact(float wallZ, MissileOutcome outcome)
        {
            Create(c => { c.missileLauncher.missileSpeed = 150f; c.missileLauncher.turnSpeedDeg = 0;
                c.missileLauncher.damage = 5; c.missileLauncher.hitMargin = .5f; });
            Vector3 origin = world.SurfacePoint(Vector3.up) + Vector3.up * 30;
            Enemy target = EnemyAt(EnemyKind.Robot, origin + Vector3.forward * 10 + Vector3.right * .75f);
            Assert.AreEqual(.5f, target.HitRadius, .001f);
            BoxCollider wall = Box(null, origin + Vector3.forward * wallZ, new Vector3(4, 4, .1f));
            Assert.IsTrue(Hitscan.Cast(new Ray(origin, Vector3.forward), 15f, null, out RaycastHit physical));
            Assert.AreSame(wall, physical.collider, "the ray grazes the target collider and reaches the wall");
            var go = new GameObject("Grazing direct missile"); world.Track(go);
            go.transform.position = origin; Missile missile = go.AddComponent<Missile>();
            missile.InitCombat(target, Vector3.forward, world.Config.missileLauncher);
            float before = target.Health;
            missile.Step(.1f);
            Assert.AreEqual(outcome, missile.Outcome);
            Assert.AreEqual(before - (outcome == MissileOutcome.Hit ? 5 : 0), target.Health);
            float contactZ = 10f - Mathf.Sqrt(1f - .75f * .75f);
            float expectedZ = outcome == MissileOutcome.Hit ? contactZ : wallZ - .05f;
            Assert.AreEqual(expectedZ, (missile.HitPoint - origin).z, .002f);
        }

        [Test]
        public void TheActualPlanetBlocksTheChordToADistantGroundEnemy_IncludingAnAlreadyForcedMissileFlight()
        {
            Create(c => c.missileLauncher.missileSpeed = 5000);
            Vector3 origin = world.SurfacePoint(Vector3.up) + Vector3.up * 20;
            Vector3 direction = world.Offset(Vector3.up, 1000, Vector3.forward);
            Enemy enemy = Enemy.Spawn(world.Gm, EnemyKind.Spider, world.Planet, direction);
            Assert.IsNotNull(enemy); world.Track(enemy.gameObject); Physics.SyncTransforms();
            Vector3 delta = enemy.TargetPosition - origin;
            Assert.IsTrue(Hitscan.Cast(new Ray(origin, delta.normalized), delta.magnitude, null, out RaycastHit hit));
            Assert.AreSame(world.Planet.SurfaceCollider, hit.collider);
            Assert.IsFalse(TargetSelector.HasLineOfFire(enemy, origin, null));
            float before = enemy.Health;
            Missile shot = MissileAt(enemy, origin);
            shot.Step(.25f);
            Assert.AreEqual(MissileOutcome.Blocked, shot.Outcome);
            Assert.AreEqual(before, enemy.Health);
            Assert.Less(Vector3.Distance(origin, shot.HitPoint), delta.magnitude);
        }

        [Test]
        public void ADescendingShipKeepsLaserReservationAndMissileTrackingWhenHidden_ButLandingReleasesBoth()
        {
            Create(c => { c.laser.range = 2000; c.invasion.descentSpeed = 100; });
            Laser laser = (Laser)Defense(BuildingKind.Laser);
            InvasionShip ship = Ship();
            laser.Tick(.01f);
            Assert.AreSame(ship, laser.CurrentTarget); Assert.IsTrue(laser.IsEngaging);
            Missile shot = MissileAt(ship, world.SurfacePoint(Vector3.up) + Vector3.up * 20);
            world.Config.detection.baseAltitude = world.Config.detection.maxAltitude = 0;
            world.Gm.Detection.Refresh();
            Assert.IsTrue(ship.IsPresent); Assert.IsFalse(ship.IsTargetable);
            laser.Tick(.01f);
            Assert.IsNull(laser.CurrentTarget); Assert.IsTrue(laser.IsEngaging); Assert.IsFalse(laser.BeamActive);
            Assert.IsTrue(shot.IsTracking);
            ship.SimStep(8);
            Assert.AreEqual(InvasionShipState.Landed, ship.State);
            Assert.IsTrue(ship.IsAlive); Assert.IsFalse(ship.IsPresent);
            float before = ship.Health;
            laser.Tick(.01f); shot.Step(.01f);
            Assert.IsFalse(laser.IsEngaging); Assert.AreEqual(0, laser.Consumption);
            Assert.IsFalse(shot.IsTracking); Assert.AreEqual(before, ship.Health);
        }

        [Test]
        public void OneDetectedDescendingShip_NeverStartsAWarningUntilTheOperatorOrdersIt()
        {
            Create(); InvasionShip ship = Ship();
            world.SetFunds(0, 2170); // One current-price warhead; the test is about target scoring.
            Assert.IsTrue(ship.IsPresent);
            Assert.AreEqual(1, InvasionShip.Active.Count);
            NukeSilo silo = (NukeSilo)world.SpawnBuilding(BuildingKind.NukeSilo, Vector3.up);
            world.PowerUp(silo); silo.Tick(world.Config.nuke.warningSeconds + 1);
            Assert.AreEqual(NukeState.Idle, silo.State, "a detected ship never authorizes a strike");
            Assert.Zero(silo.LaunchCount); Assert.AreEqual(2170, world.Gm.Wallet.Ore);
            Assert.IsTrue(silo.TryOrderStrike(world.Planet, Vector3.forward, out string reason), reason);
            Assert.AreEqual(NukeState.Warning, silo.State);
        }

        [Test]
        public void CoordinateBlastDestroysTroopsNestAndShip_ButLargeMeteorRetainsItsHealthFloor()
        {
            Create(c => { c.nuke.blastRadius = 2000; c.meteors[2].health = 1000; });
            Vector3 ground = world.SurfacePoint(Vector3.up);
            Vector3 local = world.Planet.transform.InverseTransformDirection(Vector3.up);
            Enemy enemy = EnemyAt(EnemyKind.Spider, ground + Vector3.up * .5f);
            Enemy drone = EnemyAt(EnemyKind.Drone, ground + Vector3.up * 60);
            Nest nest = NestAt(ground + Vector3.forward * 20 + Vector3.up * 2);
            InvasionShip ship = Ship();
            Meteor small = world.SpawnMeteor(MeteorSize.Small, ship.TargetPosition + Vector3.right * 20);
            Meteor large = world.SpawnMeteor(MeteorSize.Large, ship.TargetPosition + Vector3.right * 30);
            var result = NuclearImpact.Detonate(world.Gm, world.Planet, local, world.Config.nuke);
            Assert.AreEqual(1, result.Vaporized); Assert.AreEqual(1, result.Damaged);
            Assert.IsFalse(small.IsAlive); Assert.IsFalse(ship.IsAlive);
            Assert.AreEqual(700, large.Health);
            Assert.IsFalse(enemy.IsAlive); Assert.IsFalse(drone.IsAlive); Assert.IsFalse(nest.IsAlive);
            for (int i = 0; i < 4; i++) NuclearImpact.Detonate(world.Gm, world.Planet, local, world.Config.nuke);
            Assert.AreEqual(1, large.Health); Assert.IsTrue(large.IsAlive);
            Assert.AreEqual(2, world.Gm.Stats.EnemiesKilled); Assert.AreEqual(1, world.Gm.Stats.NestsDestroyed);
            Assert.AreEqual(1, world.Gm.Stats.InvasionShipsShotDown);
        }

        [Test]
        public void LandingEndsAirDefenseEligibility_ButTheLandedShipIsStillInTheCoordinateBlast()
        {
            Create(c => { c.invasion.startAltitude = 10; c.invasion.descentSpeed = 1000; });
            InvasionShip ship = Ship(); Assert.IsTrue(ship.IsPresent);
            ship.SimStep(.02f);
            Assert.AreEqual(InvasionShipState.Landed, ship.State);
            Assert.IsFalse(ship.IsPresent); Assert.IsTrue(ship.IsAlive);
            Vector3 local = world.Planet.transform.InverseTransformPoint(ship.TargetPosition).normalized;
            NuclearImpact.Detonate(world.Gm, world.Planet, local, world.Config.nuke);
            Assert.IsFalse(ship.IsAlive);
            Assert.Zero(world.Gm.Stats.InvasionShipsShotDown, "destroying a landed ship is not an airborne interception");
        }

        [Test]
        public void DestroyedUnityInterfaceTargets_AreRejectedBeforeAnyPropertyAccess()
        {
            Create(); Enemy enemy = EnemyAt(EnemyKind.Robot, world.SurfacePoint(Vector3.up) + Vector3.up * 20);
            ICombatTarget target = enemy;
            UnityEngine.Object.DestroyImmediate(enemy.gameObject);
            Assert.IsFalse(CombatTargets.Alive(target)); Assert.IsFalse(CombatTargets.Present(target));
            Assert.DoesNotThrow(() => TargetSelector.SelectCombat(new[] { target }, Vector3.zero, float.PositiveInfinity, TurretTargetMode.Nearest));
        }

        [Test]
        public void HeadquartersDestructionImmediatelyStopsAllDefenseDamagePaymentMeteorMotionAndBothMissileModes()
        {
            Create(c => c.meteors[0].fallSpeed = 45);
            world.SetFunds(0, 2170); // One warhead keeps the real warning affordability gate active.
            Turret turret = world.SpawnTurret(Vector3.up);
            Laser laser = world.SpawnLaser(world.Offset(Vector3.up, 30, Vector3.right));
            MissileLauncher launcher = world.SpawnMissileLauncher(world.Offset(Vector3.up, 30, Vector3.left));
            NukeSilo silo = (NukeSilo)world.SpawnBuilding(BuildingKind.NukeSilo, world.Offset(Vector3.up, 30, Vector3.forward));
            world.PowerUp(turret, laser, launcher); world.PowerUp(silo);
            Enemy enemy = EnemyAt(EnemyKind.Robot, world.SurfacePoint(Vector3.up) + Vector3.forward * 50 + Vector3.up * 100);
            InvasionShip ship = Ship();
            Meteor meteor = world.SpawnMeteor(MeteorSize.Small, world.SurfacePoint(Vector3.up) + Vector3.up * 1000);
            world.PowerUp((Radar)world.SpawnBuilding(BuildingKind.Radar, world.Offset(Vector3.up, 65, Vector3.left)));
            Assert.IsTrue(silo.TryOrderStrike(world.Planet, Vector3.forward, out string reason), reason);
            turret.Tick(1); laser.Tick(.01f); launcher.Tick(.01f); silo.Tick(.01f);
            Assert.Greater(turret.ShotsFired, 0); Assert.Greater(laser.TotalDamageDealt, 0);
            Assert.Greater(launcher.MissilesLaunched, 0); Assert.AreEqual(NukeState.Warning, silo.State);
            Missile ordinary = Missile.Active[0];
            var pointObject = new GameObject("Game-over point-flight control"); world.Track(pointObject);
            pointObject.transform.position = world.SurfacePoint(Vector3.up) + Vector3.up * 200;
            Missile point = pointObject.AddComponent<Missile>();
            int guidanceCalls = 0, arrivalCalls = 0;
            point.InitPointFlight(300, 30, m => { guidanceCalls++; return m.transform.position + Vector3.up * 100; },
                m => { arrivalCalls++; return true; });
            Headquarters headquarters = world.SpawnHeadquarters(Vector3.down);
            float enemyHealth = enemy.Health, shipHealth = ship.Health, meteorHealth = meteor.Health;
            int shots = turret.ShotsFired, launches = launcher.MissilesLaunched;
            double laserDamage = laser.TotalDamageDealt;
            ResourceCost balance = world.Gm.Wallet.Balance;
            float warning = silo.WarningRemaining, age = ordinary.Age;
            Vector3 meteorPosition = meteor.transform.position, missilePosition = ordinary.transform.position;
            headquarters.TakeHit(headquarters.MaxHitPoints);
            Assert.AreEqual(GameState.GameOver, world.Gm.State);
            turret.Tick(10); laser.Tick(10); launcher.Tick(10); silo.Tick(10);
            ordinary.Step(10); point.Step(10); meteor.Advance(10);
            var (vaporized, damaged) = NuclearImpact.Detonate(world.Gm, world.Planet, world.Planet.transform.InverseTransformPoint(ship.TargetPosition), world.Config.nuke);
            Assert.AreEqual(enemyHealth, enemy.Health); Assert.AreEqual(shipHealth, ship.Health); Assert.AreEqual(meteorHealth, meteor.Health);
            Assert.AreEqual(shots, turret.ShotsFired); Assert.AreEqual(launches, launcher.MissilesLaunched);
            Assert.AreEqual(laserDamage, laser.TotalDamageDealt); Assert.AreEqual(balance, world.Gm.Wallet.Balance);
            Assert.AreEqual(0, silo.LaunchCount); Assert.AreEqual(warning, silo.WarningRemaining);
            Assert.AreEqual(meteorPosition, meteor.transform.position); Assert.AreEqual(missilePosition, ordinary.transform.position);
            Assert.AreEqual(age, ordinary.Age); Assert.AreEqual(0, point.Age);
            Assert.AreEqual(0, guidanceCalls); Assert.AreEqual(0, arrivalCalls);
            Assert.AreEqual(0, vaporized); Assert.AreEqual(0, damaged);
        }
    }
}
