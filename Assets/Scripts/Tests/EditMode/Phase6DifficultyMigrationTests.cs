using System;
using System.IO;
using System.Text;
using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    public sealed class Phase6DifficultyMigrationTests
    {
        static void Legacy(GameConfig c)
        {
            c.schemaVersion = 34;
            c.nest.count = 24; c.nest.firstSpawnDelay = 30; c.nest.stageSeconds = 900;
            c.nest.spawnIntervals = new[] { 60f, 45f, 30f, 20f };
            c.nest.groupSizes = new[] { 1, 2, 3, 4 }; c.nest.populationCaps = new[] { 24, 40, 60, 80 };
            c.invasion.firstInvasionSeconds = 900;
            float[] hp = { 40, 70, 100, 60 }, damage = { 6, 10, 8, 6 };
            for (int i = 0; i < 4; i++) { c.enemy.archetypes[i].hitPoints = hp[i]; c.enemy.archetypes[i].damage = damage[i]; }
        }

        static void Golden(GameConfig c)
        {
            c.schemaVersion = 35;
            c.nest.count = 317; c.nest.firstSpawnDelay = 1; c.nest.stageSeconds = 180;
            c.nest.spawnIntervals = new[] { 180f, 180f, 180f, 180f };
            c.nest.groupSizes = new[] { 2, 2, 2, 2 }; c.nest.populationCaps = new[] { 2, 6, 12, 20 };
            c.invasion.firstInvasionSeconds = 600;
            float[] hp = { 300, 450, 100, 60 }, damage = { .1f, .12f, .1f, .1f };
            for (int i = 0; i < 4; i++) { c.enemy.archetypes[i].hitPoints = hp[i]; c.enemy.archetypes[i].damage = damage[i]; }
        }

        static void Custom(GameConfig c)
        {
            c.nest.count = 17; c.nest.firstSpawnDelay = 0; c.nest.stageSeconds = 899.9999f;
            c.nest.spawnIntervals[1] = 44; c.nest.groupSizes[2] = 8; c.nest.populationCaps[3] = 99;
            c.invasion.firstInvasionSeconds = 0;
            c.enemy.archetypes[0].hitPoints = 777;
            c.enemy.archetypes[1].damage = .123f;
            c.enemy.archetypes[2].damage = 0;
            // These unrelated user settings are copied through every check and native roundtrip.
            c.nest.seed = 19; c.nest.minSpacing = 777; c.nest.spawnRing = 7;
            c.nav.groundSpeed = 4.5f; c.enemy.maxActive = 203; c.invasion.seed = 71;
            c.build.turretCost = 999; c.inventory.storageSlots = 31;
        }

        static GameConfig Expected(GameConfig before, bool custom)
        {
            GameConfig expected = Object.Instantiate(before);
            expected.name = before.name;
            if (!custom) Golden(expected);
            else
            {
                expected.schemaVersion = 35;
                expected.enemy.archetypes[0].damage = .1f;
                expected.enemy.archetypes[1].hitPoints = 450;
                expected.enemy.archetypes[3].damage = .1f;
            }
            return expected;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Schema34ChangesOnlyExactOldDefaults_AndPreservesTheWholeRestOfConfiguration(bool custom)
        {
            GameConfig c = GameConfig.CreateDefault(), expected = null;
            try
            {
                Legacy(c); if (custom) Custom(c); expected = Expected(c, custom);
                Assert.AreEqual(35, GameConfigMigrations.LatestVersion);
                Assert.AreEqual(1, GameConfigMigrations.Apply(c));
                Assert.AreEqual(JsonUtility.ToJson(expected), JsonUtility.ToJson(c));
                string once = JsonUtility.ToJson(c);
                Assert.AreEqual(0, GameConfigMigrations.Apply(c)); Assert.AreEqual(once, JsonUtility.ToJson(c));
            }
            finally { Object.DestroyImmediate(c); if (expected != null) Object.DestroyImmediate(expected); }
        }

        [Test]
        public void NewConfigurationAlreadyHasTheApprovedGolden_AndFullMigrationIsValueNeutral()
        {
            GameConfig c = GameConfig.CreateDefault(), expected = GameConfig.CreateDefault();
            try
            {
                Golden(expected);
                Assert.AreEqual(35, GameConfigMigrations.Apply(c));
                Assert.AreEqual(JsonUtility.ToJson(expected), JsonUtility.ToJson(c));
            }
            finally { Object.DestroyImmediate(c); Object.DestroyImmediate(expected); }
        }

        [Test]
        public void CustomizedCurvePreservesEveryCellAndReference_EvenCellsEqualToLegacyDefaults()
        {
            GameConfig c = GameConfig.CreateDefault();
            try
            {
                Legacy(c); c.nest.spawnIntervals[1] = 0; c.nest.groupSizes[2] = 0; c.nest.populationCaps[3] = 0;
                float[] intervals = c.nest.spawnIntervals; int[] groups = c.nest.groupSizes, caps = c.nest.populationCaps;
                Assert.AreEqual(1, GameConfigMigrations.Apply(c));
                Assert.AreSame(intervals, c.nest.spawnIntervals); Assert.AreSame(groups, c.nest.groupSizes); Assert.AreSame(caps, c.nest.populationCaps);
                CollectionAssert.AreEqual(new[] { 60f, 0f, 30f, 20f }, intervals);
                CollectionAssert.AreEqual(new[] { 1, 2, 0, 4 }, groups);
                CollectionAssert.AreEqual(new[] { 24, 40, 60, 0 }, caps);
                Assert.AreEqual(317, c.nest.count, "independent untouched scalar still migrates");
            }
            finally { Object.DestroyImmediate(c); }
        }

        [TestCase(0)] [TestCase(1)] [TestCase(2)] [TestCase(3)]
        public void NullEmptyShortAndExtendedCustomTablesAreNotReplaced(int shape)
        {
            GameConfig c = GameConfig.CreateDefault();
            try
            {
                Legacy(c);
                c.nest.spawnIntervals = shape == 0 ? null : shape == 1 ? new float[0] : shape == 2 ? new[] { 60f } : new[] { 60f, 45f, 30f, 20f, 10f };
                c.nest.groupSizes = shape == 0 ? null : shape == 1 ? new int[0] : shape == 2 ? new[] { 1 } : new[] { 1, 2, 3, 4, 5 };
                c.nest.populationCaps = shape == 0 ? null : shape == 1 ? new int[0] : shape == 2 ? new[] { 24 } : new[] { 24, 40, 60, 80, 100 };
                float[] intervals = c.nest.spawnIntervals; int[] groups = c.nest.groupSizes, caps = c.nest.populationCaps;
                Assert.AreEqual(1, GameConfigMigrations.Apply(c));
                Assert.AreSame(intervals, c.nest.spawnIntervals); Assert.AreSame(groups, c.nest.groupSizes); Assert.AreSame(caps, c.nest.populationCaps);
            }
            finally { Object.DestroyImmediate(c); }
        }

        [Test]
        public void CustomEnemyShapeAndNullEntriesArePreserved_WithoutWritingSharedFallbacks()
        {
            GameConfig c = GameConfig.CreateDefault();
            try
            {
                Legacy(c); EnemyArchetypeConfig spider = c.enemy.archetypes[0];
                c.enemy.archetypes = new[] { spider, null };
                EnemyArchetypeConfig[] entries = c.enemy.archetypes;
                EnemyArchetypeConfig fallback = c.enemy.Get(EnemyKind.Insect);
                string fallbackBefore = JsonUtility.ToJson(fallback);
                Assert.AreEqual(1, GameConfigMigrations.Apply(c));
                Assert.AreSame(entries, c.enemy.archetypes); Assert.AreEqual(2, entries.Length); Assert.IsNull(entries[1]);
                Assert.AreSame(spider, entries[0]); Assert.AreEqual(300, spider.hitPoints); Assert.AreEqual(.1f, spider.damage);
                Assert.AreEqual(fallbackBefore, JsonUtility.ToJson(fallback));
                c.schemaVersion = 34; c.enemy.archetypes = null;
                Assert.AreEqual(1, GameConfigMigrations.Apply(c)); Assert.IsNull(c.enemy.archetypes);
                Assert.AreEqual(fallbackBefore, JsonUtility.ToJson(fallback));
            }
            finally { Object.DestroyImmediate(c); }
        }

        [Test]
        public void ReentryPreservesUsersWhoChooseLegacyNumbersAfterMigration()
        {
            GameConfig c = GameConfig.CreateDefault();
            try
            {
                Legacy(c); Assert.AreEqual(1, GameConfigMigrations.Apply(c));
                Legacy(c); c.schemaVersion = 35;
                string selected = JsonUtility.ToJson(c);
                Assert.AreEqual(0, GameConfigMigrations.Apply(c)); Assert.AreEqual(selected, JsonUtility.ToJson(c));
            }
            finally { Object.DestroyImmediate(c); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void NativeSchema34AssetImportsMigratesAndRoundTrips_WithoutLosingUserSettings(bool custom)
        {
            string id = Guid.NewGuid().ToString("N");
            string seedPath = "Assets/Settings/__P6DifficultySeed_" + id + ".asset";
            string probePath = "Assets/Settings/__P6DifficultyProbe_" + id + ".asset";
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            GameConfig seed = null, expected = null;
            try
            {
                seed = GameConfig.CreateDefault(); Legacy(seed); if (custom) Custom(seed);
                AssetDatabase.CreateAsset(seed, seedPath); EditorUtility.SetDirty(seed); AssetDatabase.SaveAssetIfDirty(seed);
                string yaml = File.ReadAllText(Path.Combine(root, seedPath)); StringAssert.StartsWith("%YAML", yaml);
                StringAssert.Contains("schemaVersion: 34", yaml);
                Assert.IsTrue(AssetDatabase.DeleteAsset(seedPath)); seed = null;
                File.WriteAllText(Path.Combine(root, probePath), yaml, new UTF8Encoding(false));
                AssetDatabase.ImportAsset(probePath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                GameConfig imported = AssetDatabase.LoadAssetAtPath<GameConfig>(probePath);
                Assert.IsNotNull(imported); Assert.IsTrue(EditorUtility.IsPersistent(imported)); Assert.AreEqual(34, imported.schemaVersion);
                expected = Expected(imported, custom);
                Assert.AreEqual(1, GameConfigMigrations.Apply(imported));
                Assert.AreEqual(JsonUtility.ToJson(expected), JsonUtility.ToJson(imported));
                string once = JsonUtility.ToJson(imported);
                EditorUtility.SetDirty(imported); AssetDatabase.SaveAssetIfDirty(imported); Resources.UnloadAsset(imported);
                AssetDatabase.ImportAsset(probePath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                imported = AssetDatabase.LoadAssetAtPath<GameConfig>(probePath);
                Assert.AreEqual(35, imported.schemaVersion); Assert.AreEqual(once, JsonUtility.ToJson(imported));
                Assert.AreEqual(0, GameConfigMigrations.Apply(imported)); Assert.AreEqual(once, JsonUtility.ToJson(imported));
            }
            finally
            {
                if (expected != null) Object.DestroyImmediate(expected);
                AssetDatabase.DeleteAsset(probePath); AssetDatabase.DeleteAsset(seedPath);
                if (seed != null && !EditorUtility.IsPersistent(seed)) Object.DestroyImmediate(seed);
            }
        }
    }
}
