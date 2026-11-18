using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public sealed class Phase12NativeTierTests
    {
        [Test]
        public void DefaultsUnlockFourTiersAtTheExpectedGameTimes_AndKeepTheEarlierTiers()
        {
            var enemy = new EnemyConfig();
            Assert.AreEqual(120, enemy.GetNative(NativeEnemyTier.Hatchling).hitPoints);
            Assert.AreEqual(750, enemy.GetNative(NativeEnemyTier.Spider).hitPoints);
            Assert.AreEqual(1125, enemy.GetNative(NativeEnemyTier.Insect).hitPoints);
            Assert.AreEqual(2500, enemy.GetNative(NativeEnemyTier.GiantSpider).hitPoints);
            Assert.AreEqual(NativeEnemyTier.Hatchling, enemy.ChooseNative(479.999, .999f));
            Assert.AreEqual(NativeEnemyTier.Spider, enemy.ChooseNative(480, .999f));
            Assert.AreEqual(NativeEnemyTier.Spider, enemy.ChooseNative(839.999, .999f));
            Assert.AreEqual(NativeEnemyTier.Insect, enemy.ChooseNative(840, .999f));
            Assert.AreEqual(NativeEnemyTier.Insect, enemy.ChooseNative(1319.999, .999f));
            Assert.AreEqual(NativeEnemyTier.GiantSpider, enemy.ChooseNative(1320, .999f));

            int[] previous = { 10000, 0, 0, 0 };
            int[] unlock = { 480, 840, 1320 };
            for (int stage = 0; stage < unlock.Length; stage++)
            {
                int[] counts = new int[4];
                for (int roll = 0; roll < 10000; roll++)
                    counts[(int)enemy.ChooseNative(unlock[stage], (roll + .5f) / 10000f)]++;
                for (int older = 0; older <= stage; older++)
                {
                    Assert.Greater(counts[older], 0);
                    Assert.Less(counts[older], previous[older]);
                }
                Assert.Greater(counts[stage + 1], 0);
                for (int locked = stage + 2; locked < counts.Length; locked++) Assert.Zero(counts[locked]);
                previous = counts;
            }
        }

        [Test]
        public void MigrationPreservesEditedTierAndExistingArchetypeValues()
        {
            GameConfig config = GameConfig.CreateDefault();
            try
            {
                config.schemaVersion = 50;
                config.enemy.Get(EnemyKind.Spider).hitPoints = 799f;
                config.enemy.Get(EnemyKind.Insect).damage = .47f;
                config.enemy.Get(EnemyKind.Robot).damage = .29f;
                config.enemy.nativeTiers.hatchling.damage = .32f;
                config.enemy.nativeTiers.unlockSeconds[3] = 1431f;
                config.enemy.nativeTiers.afterInsect[0] = .08f;
                config.nest.groupSizes = new[] { 1, 2, 3, 2, 2, 3, 3, 3, 4, 4, 4 };
                config.nest.populationCaps = new[] { 2, 5, 9, 14, 18, 22, 26, 30, 34, 38, 42 };
                string edited = JsonUtility.ToJson(config.enemy);
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 50, GameConfigMigrations.Apply(config));
                Assert.AreEqual(edited, JsonUtility.ToJson(config.enemy));
                CollectionAssert.AreEqual(new[] { 1, 2, 3, 2, 2, 3, 3, 3, 4, 4, 4 }, config.nest.groupSizes);
                CollectionAssert.AreEqual(new[] { 4, 8, 12, 17, 18, 22, 26, 30, 34, 38, 42 }, config.nest.populationCaps);
                Assert.Zero(GameConfigMigrations.Apply(config));

                config.schemaVersion = 50;
                config.enemy.nativeTiers = null;
                GameConfigMigrations.Apply(config);
                Assert.IsNotNull(config.enemy.nativeTiers);
                Assert.AreEqual(799f, config.enemy.GetNative(NativeEnemyTier.Spider).hitPoints);
                Assert.AreEqual(.29f, config.enemy.Get(EnemyKind.Robot).damage);
                Assert.AreEqual(120f, config.enemy.GetNative(NativeEnemyTier.Hatchling).hitPoints);
                Assert.AreEqual(.21f, config.enemy.GetNative(NativeEnemyTier.Hatchling).damage);
                Assert.AreEqual(.55f, config.enemy.GetNative(NativeEnemyTier.GiantSpider).damage);
            }
            finally { Object.DestroyImmediate(config); }
        }
    }
}
