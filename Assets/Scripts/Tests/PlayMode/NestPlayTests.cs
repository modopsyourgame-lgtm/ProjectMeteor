using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public sealed class NestPlayTests
    {
        TestWorld world;
        [TearDown] public void Cleanup() => world?.Dispose();

        static void LegacyNestFixture(GameConfig c)
        {
            // Keep the original layout sample and all four population-cap boundaries as a rules regression.
            // New schema35 defaults are independently checked by migration/priority/actual-flow tests.
            // 7차 3단계: 기본 배치는 거리 고리다. 이 fixture 는 옛 흩뿌림 배치(count · minHeadquartersDistance)를 고정한 회귀이므로 고리를 비운다.
            c.nest.rings = new NestRingConfig[0];
            c.planet.rotationSpeedDeg = 0; c.nest.count = 24;
            c.nest.firstSpawnDelay = 30; c.nest.stageSeconds = 900;
            c.nest.spawnIntervals = new[] { 60f, 45f, 30f, 20f };
            c.nest.groupSizes = new[] { 1, 2, 3, 4 }; c.nest.populationCaps = new[] { 24, 40, 60, 80 };
        }

        [Test]
        public void LegacyTwentyFourNestLayoutIsDeterministicWholePlanetSpacedAndFarFromTheHeadquarters()
        {
            world = TestWorld.Create(LegacyNestFixture, withHeadquarters: true, withEnemies: true);
            Assert.AreEqual(24, Nest.Active.Count);
            Assert.AreEqual(24, world.Gm.Enemies.NestCount);
            Vector3 hq = world.Planet.transform.InverseTransformPoint(world.Gm.Headquarters.transform.position).normalized;
            var positions = new List<Vector3>();
            for (int i = 0; i < Nest.Active.Count; i++)
            {
                Nest nest = Nest.Active[i]; positions.Add(nest.LocalDirection);
                Assert.AreSame(world.Planet, nest.Body);
                Assert.AreEqual(i, nest.StableId);
                Assert.GreaterOrEqual(NavTestTruth.Distance(hq, nest.LocalDirection, world.Planet.Radius), 1200);
                for (int j = 0; j < i; j++) Assert.GreaterOrEqual(NavTestTruth.Distance(positions[j], nest.LocalDirection, world.Planet.Radius), 500);
            }
            world.Dispose(); world = null;
            world = TestWorld.Create(LegacyNestFixture, withHeadquarters: true, withEnemies: true);
            for (int i = 0; i < positions.Count; i++) Assert.AreEqual(positions[i], Nest.Active[i].LocalDirection);
        }

        [Test]
        public void GenerationUsesDeadlineOrderAndConfiguredStageGroupsForBothLargeAndSmallSteps()
        {
            CreateSmall();
            for (int i = 0; i < 31; i++) world.Gm.Enemies.SimStep(.0625f);
            Assert.AreEqual(0, Enemy.Active.Count);
            world.Gm.Enemies.SimStep(.0625f);
            Assert.AreEqual(1, Enemy.Active.Count);
            for (int i = 32; i < 80; i++) world.Gm.Enemies.SimStep(.0625f);
            Assert.AreEqual(5, Enemy.Active.Count, "t2:1, t4:2, t5:2");
            Assert.AreEqual(5, world.Gm.Stats.NativeEnemiesSpawned);
            var kinds = new List<EnemyKind>(); foreach (Enemy enemy in Enemy.Active) kinds.Add(enemy.Archetype);
            world.Dispose(); world = null;
            CreateSmall(); world.Gm.Enemies.SimStep(5);
            Assert.AreEqual(5, world.Gm.Enemies.SpawnedCount);
            for (int i = 0; i < kinds.Count; i++) Assert.AreEqual(kinds[i], Enemy.Active[i].Archetype);
        }

        void CreateSmall() => world = TestWorld.Create(c =>
        {
            c.nest.rings = new NestRingConfig[0];   // 7차 3단계: 옛 흩뿌림 배치(count 1) 고정
            c.nest.count = 1; c.nest.minHeadquartersDistance = 0; c.nest.minSpacing = 0;
            c.nest.firstSpawnDelay = 2; c.nest.stageSeconds = 4;
            c.nest.spawnIntervals = new[] { 2f, 1f }; c.nest.groupSizes = new[] { 1, 2 }; c.nest.populationCaps = new[] { 99, 99 };
        }, withEnemies: true);

        [Test]
        public void LegacyPopulationCapsLeaveRoomForInvadersAndRunningFalseFreezesDeadlines()
        {
            world = TestWorld.Create(LegacyNestFixture, withEnemies: true);
            for (int i = 0; i < 900; i++) world.Gm.Enemies.SimStep(1);
            Assert.AreEqual(24, Enemy.Active.Count);
            for (int i = 900; i < 1800; i++) world.Gm.Enemies.SimStep(1);
            Assert.AreEqual(40, Enemy.Active.Count);
            for (int i = 1800; i < 2699; i++) world.Gm.Enemies.SimStep(1);
            Assert.AreEqual(60, Enemy.Active.Count);
            for (int i = 2699; i < 2800; i++) world.Gm.Enemies.SimStep(1);
            Assert.AreEqual(80, Enemy.Active.Count);
            Assert.Less(Enemy.Active.Count, world.Config.enemy.maxActive);
            world.Gm.Enemies.Running = false;
            double before = world.Gm.Enemies.ElapsedSeconds;
            world.Gm.Enemies.SimStep(1000);
            Assert.AreEqual(before, world.Gm.Enemies.ElapsedSeconds);
            Assert.AreEqual(80, Enemy.Active.Count);
        }

        [Test]
        public void DestroyedNestDropsOneRewardAndImmediatelyReleasesItsNavigationFootprint()
        {
            world = TestWorld.Create(asteroids: true);
            Assert.IsNull(Nest.Spawn(world.Gm, world.Gm.Asteroids[0], Vector3.up, 1));
            int version = Nest.Version;
            Nest nest = Nest.Spawn(world.Gm, world.Planet, Vector3.up, 1);
            Assert.AreEqual(version + 1, Nest.Version);
            var obstacles = new List<NavObstacle>();
            world.Gm.Navigation.QueryObstacles(world.Planet, Vector3.up, 10, obstacles);
            Assert.AreEqual(1, obstacles.Count);
            Assert.AreEqual(3, obstacles[0].Radius);
            ResourceCost before = world.Gm.Wallet.Balance;
            nest.TakeDamage(10000); nest.TakeDamage(10000);
            Assert.AreEqual(version + 2, Nest.Version);
            Assert.AreEqual(0, Nest.Active.Count);
            Assert.IsFalse(nest.gameObject.activeSelf);
            world.Gm.Navigation.QueryObstacles(world.Planet, Vector3.up, 10, obstacles);
            Assert.AreEqual(0, obstacles.Count);
            Assert.AreEqual(1, world.Gm.Stats.NestsDestroyed);
            Assert.AreEqual(30, Debris.All[0].Amount);
            Assert.AreEqual(before, world.Gm.Wallet.Balance);
            Nest silent = Nest.Spawn(world.Gm, world.Planet, Vector3.right, 2);
            silent.Despawn();
            Assert.AreEqual(1, Debris.All.Count);
            Assert.AreEqual(1, world.Gm.Stats.NestsDestroyed);
        }
    }
}
