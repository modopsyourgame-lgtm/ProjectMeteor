using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public sealed class EnemyPlayTests
    {
        TestWorld world;
        [TearDown] public void Cleanup() => world?.Dispose();

        static void LegacyDamageFixture(GameConfig c)
        {
            // Preserve the original exact attack/LOS damage oracle independently of difficulty tuning.
            c.planet.rotationSpeedDeg = 0;
            c.enemy.Get(EnemyKind.Spider).damage = 6; c.enemy.Get(EnemyKind.Insect).damage = 10;
            c.enemy.Get(EnemyKind.Robot).damage = 8; c.enemy.Get(EnemyKind.Drone).damage = 6;
        }

        [TestCase(EnemyKind.Spider, 3, 6)]
        [TestCase(EnemyKind.Insect, 4, 10)]
        [TestCase(EnemyKind.Robot, 20, 8)]
        [TestCase(EnemyKind.Drone, 90, 6)]
        public void ActualActorApproachesAndDamagesTheNearestBuilding(EnemyKind kind, float startMeters, float damage)
        {
            world = TestWorld.Create(LegacyDamageFixture);
            WirePole target = world.SpawnWirePole(Vector3.up);
            Enemy enemy = Enemy.Spawn(world.Gm, kind, world.Planet, world.Offset(Vector3.up, startMeters, Vector3.forward));
            Assert.IsNotNull(enemy);
            Assert.IsTrue(enemy.Mover.ExternallyDriven);
            Assert.AreEqual(kind == EnemyKind.Drone ? SurfaceMoveMode.Flying : SurfaceMoveMode.Ground, enemy.Mover.Mode);
            Vector3 before = enemy.Mover.LocalDirection;
            float hitPoints = target.HitPoints;
            if (kind == EnemyKind.Drone)
                Assert.Greater((enemy.TargetPosition - target.HitPosition).magnitude, 100, "고도60+지표90m는100m 실제 사거리 밖인 양성 대조");
            for (int i = 0; i < 200 && enemy.AttackCount == 0; i++) enemy.SimStep(.0625f);
            Assert.AreSame(target, enemy.Target);
            Assert.AreEqual(1, enemy.AttackCount);
            Assert.AreEqual(hitPoints - damage, target.HitPoints, .0001);
            Assert.AreEqual(damage, world.Gm.Stats.BuildingDamageTaken, .0001);
            if (kind == EnemyKind.Drone)
            {
                Assert.Greater(NavTestTruth.Distance(before, enemy.Mover.LocalDirection, world.Planet.Radius), 1);
                Assert.LessOrEqual((enemy.TargetPosition - target.HitPosition).magnitude, 100.001);
            }
        }

        [Test]
        public void SelectsTheLivingPlayer_ThenExcludesDeathAndRiding_AndUsesOnlyTheSameBody()
        {
            world = TestWorld.Create(c => c.planet.rotationSpeedDeg = 0, withPlayer: true, asteroids: true);
            world.Gm.Player.PlaceOnSurface(world.Planet, Vector3.up);
            WirePole building = world.SpawnWirePole(world.Offset(Vector3.up, 20, Vector3.forward));
            Enemy enemy = Enemy.Spawn(world.Gm, EnemyKind.Robot, world.Planet, world.Offset(Vector3.up, 5, Vector3.right));
            enemy.SimStep(.0625f);
            Assert.AreSame(world.Gm.PlayerHealth, enemy.Target);
            world.Gm.Player.BeginRide();
            enemy.SimStep(.25f);
            Assert.AreSame(building, enemy.Target);
            world.Gm.Player.EndRide(world.Planet, Vector3.up);
            enemy.SimStep(.25f);
            Assert.AreSame(world.Gm.PlayerHealth, enemy.Target);
            world.Gm.PlayerHealth.TakeHit(10000);
            enemy.SimStep(.25f);
            Assert.AreSame(building, enemy.Target);
            Asteroid asteroid = world.Gm.Asteroids[0];
            Enemy remote = Enemy.Spawn(world.Gm, EnemyKind.Robot, asteroid, Vector3.up);
            remote.SimStep(.25f);
            Assert.IsNull(remote.Target, "다른 천체의 플레이어/건물로 공간을 건너가지 않는다");
        }

        [Test]
        public void ALocalAsteroidOutpostIsTheStrategicFallbackWhenHeadquartersIsOnThePlanet()
        {
            world = TestWorld.Create(c => c.enemy.detectionRadius = 0, asteroids: true, withHeadquarters: true);
            Asteroid asteroid = world.Gm.Asteroids[0];
            WirePole outpost = world.SpawnWirePole(asteroid, Vector3.up);
            Enemy enemy = Enemy.Spawn(world.Gm, EnemyKind.Robot, asteroid, Vector3.right);
            float before = SurfaceNav.ArcDistance(enemy.Mover.LocalDirection, Vector3.up, asteroid.Radius);
            enemy.SimStep(.25f);
            Assert.AreSame(outpost, enemy.Target);
            Assert.Less(SurfaceNav.ArcDistance(enemy.Mover.LocalDirection, Vector3.up, asteroid.Radius), before);
        }

        [Test]
        public void DeathDropsOreOnce_AndMergedOreIsPaidOnlyByCollect()
        {
            world = TestWorld.Create();
            ResourceCost balance = world.Gm.Wallet.Balance;
            Enemy first = Enemy.Spawn(world.Gm, EnemyKind.Spider, world.Planet, Vector3.up);
            first.TakeDamage(10000); first.TakeDamage(10000);
            Assert.AreEqual(1, world.Gm.Stats.EnemiesKilled);
            Assert.IsFalse(first.gameObject.activeSelf);
            Assert.IsFalse(Enemy.Active.Contains(first));
            Assert.AreEqual(balance, world.Gm.Wallet.Balance);
            Assert.AreEqual(1, Debris.All.Count);
            Debris drop = Debris.All[0];
            Assert.AreEqual(3, drop.Amount);
            drop.Fall(1);
            Assert.IsTrue(drop.Landed);
            Enemy second = Enemy.Spawn(world.Gm, EnemyKind.Insect, world.Planet, world.Offset(Vector3.up, .5f, Vector3.right));
            second.TakeDamage(10000);
            Assert.AreEqual(1, Debris.All.Count);
            Assert.AreEqual(8, drop.Amount);
            Assert.AreEqual(8, drop.Collect(world.Gm.Wallet));
            Assert.AreEqual(0, drop.Collect(world.Gm.Wallet));
            Assert.AreEqual(balance + new ResourceCost(0, 8), world.Gm.Wallet.Balance);
        }

        [Test]
        public void DespawnIsSilentAndImmediate_AndThePopulationSlotCanBeReused()
        {
            world = TestWorld.Create(c => c.enemy.maxActive = 1);
            Enemy first = Enemy.Spawn(world.Gm, EnemyKind.Spider, world.Planet, Vector3.up);
            Assert.IsNull(Enemy.Spawn(world.Gm, EnemyKind.Spider, world.Planet, Vector3.right));
            first.Despawn();
            Assert.AreEqual(0, Enemy.Active.Count);
            Assert.IsFalse(first.gameObject.activeSelf);
            Assert.AreEqual(0, world.Gm.Stats.EnemiesKilled);
            Assert.AreEqual(0, Debris.All.Count);
            Assert.IsNotNull(Enemy.Spawn(world.Gm, EnemyKind.Spider, world.Planet, Vector3.right));
        }

        [Test]
        public void DisabledAndGameOverActorsDoNotMoveOrAttack()
        {
            world = TestWorld.Create(withHeadquarters: true);
            WirePole target = world.SpawnWirePole(Vector3.up);
            Enemy enemy = Enemy.Spawn(world.Gm, EnemyKind.Robot, world.Planet, world.Offset(Vector3.up, 20, Vector3.forward));
            enemy.enabled = false;
            enemy.SimStep(10);
            Assert.AreEqual(0, enemy.AttackCount);
            enemy.enabled = true;
            world.Gm.Headquarters.Break();
            Vector3 before = enemy.transform.position;
            enemy.SimStep(10);
            Assert.AreEqual(0, enemy.AttackCount);
            Assert.AreEqual(before, enemy.transform.position);
            Assert.AreEqual(target.MaxHitPoints, target.HitPoints);
        }

        [Test]
        public void ExplicitBodyDropDoesNotReassignToTheNearestOtherBody()
        {
            world = TestWorld.Create(asteroids: true);
            Asteroid body = world.Gm.Asteroids[0];
            Vector3 position = world.Planet.transform.TransformPoint(Vector3.up * (world.Planet.Radius + 1));
            Assert.AreSame(world.Planet, CelestialBody.Nearest(position));
            Debris drop = Debris.SpawnMerged(world.Gm, body, position, 7);
            Assert.AreSame(body, drop.Body);
            Assert.AreEqual(7, drop.Amount);
        }

        [Test]
        public void ABlockedRangedActorKeepsApproachingAndAttacksOnlyAfterTheWallIsRemoved()
        {
            world = TestWorld.Create(LegacyDamageFixture);
            WirePole target = world.SpawnWirePole(Vector3.up);
            Enemy enemy = Enemy.Spawn(world.Gm, EnemyKind.Robot, world.Planet, world.Offset(Vector3.up, 20, Vector3.forward));
            Vector3 wallDirection = world.Offset(Vector3.up, 10, Vector3.forward);
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube); world.Track(wall);
            wall.transform.SetPositionAndRotation(world.Planet.transform.TransformPoint(wallDirection * (world.Planet.Radius + 3)), SphereMath.SurfaceRotation(wallDirection, Vector3.forward));
            wall.transform.localScale = new Vector3(6, 6, 2);
            Vector3 delta = target.HitPosition - enemy.TargetPosition;
            Assert.Less(delta.magnitude, 35, "실제 사거리 내지만 벽 뒤인 양성 대조");
            Assert.IsTrue(Hitscan.Cast(new Ray(enemy.TargetPosition, delta.normalized), delta.magnitude, enemy.transform, out RaycastHit hit));
            Assert.AreSame(wall.GetComponent<Collider>(), hit.collider);
            Vector3 before = enemy.Mover.LocalDirection;
            enemy.SimStep(.5f);
            Assert.AreEqual(0, enemy.AttackCount);
            Assert.AreEqual(target.MaxHitPoints, target.HitPoints);
            Assert.Greater(NavTestTruth.Distance(before, enemy.Mover.LocalDirection, world.Planet.Radius), 1.9, "사거리만 보고 벽 앞에서 멈추지 않는다");
            Object.DestroyImmediate(wall);
            enemy.SimStep(.0625f);
            Assert.AreEqual(1, enemy.AttackCount);
            Assert.AreEqual(target.MaxHitPoints - 8, target.HitPoints);
        }

        [Test]
        public void ThePlanetSurfaceBlocksARangedAttackAcrossTheHorizon()
        {
            world = TestWorld.Create(c =>
            {
                c.planet.rotationSpeedDeg = 0;
                c.enemy.detectionRadius = 2000;
                c.enemy.Get(EnemyKind.Robot).attackRange = 2000;
            });
            WirePole target = world.SpawnWirePole(Vector3.up);
            Enemy enemy = Enemy.Spawn(world.Gm, EnemyKind.Robot, world.Planet, world.Offset(Vector3.up, 1000, Vector3.forward));
            Vector3 delta = target.HitPosition - enemy.TargetPosition;
            Assert.Less(delta.magnitude, 2000);
            Assert.IsTrue(Hitscan.Cast(new Ray(enemy.TargetPosition, delta.normalized), delta.magnitude, enemy.transform, out RaycastHit hit));
            Assert.AreSame(world.Planet.SurfaceCollider, hit.collider);
            Vector3 before = enemy.Mover.LocalDirection;
            enemy.SimStep(.0625f);
            Assert.AreSame(target, enemy.Target);
            Assert.AreEqual(0, enemy.AttackCount);
            Assert.AreEqual(target.MaxHitPoints, target.HitPoints);
            Assert.Greater(NavTestTruth.Distance(before, enemy.Mover.LocalDirection, world.Planet.Radius), .24);
        }
    }
}
