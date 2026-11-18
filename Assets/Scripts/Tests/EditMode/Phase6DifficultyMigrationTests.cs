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
        // 7차 5단계: 중형 · 대형 운석의 첫 등장 시간 (소형은 항상 0). 스키마 34 이하에는 이 값이 모두 0 이었고, 36번 항목이 정확한 0 만 600 · 1500 으로 바꾼다.
        static void MeteorGates(GameConfig c, double medium, double large)
        {
            c.meteors[1].minimumGameSeconds = medium; c.meteors[2].minimumGameSeconds = large;
        }

        static void Legacy(GameConfig c)
        {
            c.schemaVersion = 34;
            // 표를 새로 만들어 옛 모양(첫 등장 시간 0)으로 되돌린다 - 새 기본값(600 · 1500)이 들어간 새 설정을 옛 에셋으로 쓰기 위해서다.
            c.meteors = MeteorConfig.CreateDefaults(); MeteorGates(c, 0, 0);
            c.nest.count = 24; c.nest.firstSpawnDelay = 30; c.nest.stageSeconds = 900;
            c.nest.spawnIntervals = new[] { 60f, 45f, 30f, 20f };
            c.nest.groupSizes = new[] { 1, 2, 3, 4 }; c.nest.populationCaps = new[] { 24, 40, 60, 80 };
            c.invasion.firstInvasionSeconds = 900;
            float[] hp = { 40, 70, 100, 60 }, damage = { 6, 10, 8, 6 };
            for (int i = 0; i < 4; i++) { c.enemy.archetypes[i].hitPoints = hp[i]; c.enemy.archetypes[i].damage = damage[i]; }
        }

        static void Golden(GameConfig c)
        {
            c.schemaVersion = GameConfigMigrations.LatestVersion;
            // 11차 2단계: 승인된 골든이 후보 3 + 무리 증가 값으로 바뀌었다 (사양 변경; 8차 값은 180초 · {1,2,2,2} · {2,6,12,20} · 300/.1 · 450/.12 · 침공 .2/.8)
            c.nest.count = 317; c.nest.firstSpawnDelay = 1; c.nest.stageSeconds = 150;
            c.nest.spawnIntervals = new[] { 150f, 150f, 150f, 150f };
            // 12차 4단계: 초기 네 번의 생성에 더 많은 둥지가 참여하고, 이후 수치는 유지한다.
            c.nest.groupSizes = new[] { 1, 1, 1, 1, 2, 3, 3, 3, 4, 4, 4 }; c.nest.populationCaps = new[] { 4, 8, 12, 17, 18, 22, 26, 30, 34, 38, 42 };
            c.invasion.initialChance = .9f; c.invasion.maxChance = .9f;
            c.invasion.firstInvasionSeconds = 600;
            MeteorGates(c, 600, 1500);
            float[] hp = { 750, 1125, 100, 60 }, damage = { .3f, .28f, .1f, .1f };
            for (int i = 0; i < 4; i++) { c.enemy.archetypes[i].hitPoints = hp[i]; c.enemy.archetypes[i].damage = damage[i]; }
        }

        static void Custom(GameConfig c)
        {
            c.nest.count = 17; c.nest.firstSpawnDelay = 0; c.nest.stageSeconds = 899.9999f;
            c.nest.spawnIntervals[1] = 44; c.nest.groupSizes[2] = 8; c.nest.populationCaps[3] = 99;
            c.invasion.firstInvasionSeconds = 0;
            MeteorGates(c, 321, 1234);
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
                expected.schemaVersion = GameConfigMigrations.LatestVersion;
                expected.enemy.archetypes[0].damage = .3f;
                expected.enemy.archetypes[1].hitPoints = 1125;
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
                Assert.GreaterOrEqual(GameConfigMigrations.LatestVersion, 42, "phase 9 stage 4 added migration 42");
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 34, GameConfigMigrations.Apply(c));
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
                Assert.AreEqual(GameConfigMigrations.LatestVersion, GameConfigMigrations.Apply(c));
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
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 34, GameConfigMigrations.Apply(c));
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
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 34, GameConfigMigrations.Apply(c));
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
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 34, GameConfigMigrations.Apply(c));
                Assert.AreSame(entries, c.enemy.archetypes); Assert.AreEqual(2, entries.Length); Assert.IsNull(entries[1]);
                Assert.AreSame(spider, entries[0]); Assert.AreEqual(750, spider.hitPoints); Assert.AreEqual(.3f, spider.damage);   // 11차 2단계: 새 기본값 (8차 300 / .1)
                Assert.AreEqual(fallbackBefore, JsonUtility.ToJson(fallback));
                c.schemaVersion = 34; c.enemy.archetypes = null;
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 34, GameConfigMigrations.Apply(c)); Assert.IsNull(c.enemy.archetypes);
                Assert.AreEqual(fallbackBefore, JsonUtility.ToJson(fallback));
            }
            finally { Object.DestroyImmediate(c); }
        }

        [Test]
        public void Schema35MeteorSizeGates_ReplaceOnlyTheExactOldZeroDefaults_AndKeepEveryOtherValueAndShape()
        {
            // 7차 5단계 (36번 항목): 중형 600초 · 대형 1500초. 소형(0번 칸), 사용자가 정한 값, 모양이 다른 표는 건드리지 않는다.
            GameConfig c = GameConfig.CreateDefault();
            try
            {
                Legacy(c); c.schemaVersion = 35;
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 35, GameConfigMigrations.Apply(c));
                Assert.AreEqual(GameConfigMigrations.LatestVersion, c.schemaVersion);
                Assert.AreEqual(0d, c.meteors[0].minimumGameSeconds, "small meteors have no gate");
                Assert.AreEqual(600d, c.meteors[1].minimumGameSeconds); Assert.AreEqual(1500d, c.meteors[2].minimumGameSeconds);
                string once = JsonUtility.ToJson(c);
                Assert.AreEqual(0, GameConfigMigrations.Apply(c)); Assert.AreEqual(once, JsonUtility.ToJson(c));

                // values the user chose survive, also one that happens to equal the new default, and slot 0 is never touched
                Legacy(c); c.schemaVersion = 35;
                c.meteors[0].minimumGameSeconds = 45; c.meteors[1].minimumGameSeconds = 90; c.meteors[2].minimumGameSeconds = 1500;
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 35, GameConfigMigrations.Apply(c));
                Assert.AreEqual(45d, c.meteors[0].minimumGameSeconds); Assert.AreEqual(90d, c.meteors[1].minimumGameSeconds); Assert.AreEqual(1500d, c.meteors[2].minimumGameSeconds);

                // already past the meteor migration: a user who set the old "from the start" 0 again keeps it
                Legacy(c); c.schemaVersion = 36;
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 36, GameConfigMigrations.Apply(c));
                Assert.AreEqual(0d, c.meteors[1].minimumGameSeconds); Assert.AreEqual(0d, c.meteors[2].minimumGameSeconds);

                // odd table shapes never throw: a missing table stays missing, null entries and slots past the three sizes are the user's
                Legacy(c); c.schemaVersion = 35; c.meteors = null;
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 35, GameConfigMigrations.Apply(c)); Assert.IsNull(c.meteors);
                Legacy(c); c.schemaVersion = 35;
                c.meteors = new[] { new MeteorConfig(), null, new MeteorConfig { minimumGameSeconds = 0 }, new MeteorConfig { minimumGameSeconds = 0 } };
                MeteorConfig extra = c.meteors[3];
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 35, GameConfigMigrations.Apply(c));
                Assert.IsNull(c.meteors[1]); Assert.AreEqual(1500d, c.meteors[2].minimumGameSeconds);
                Assert.AreSame(extra, c.meteors[3]); Assert.AreEqual(0d, extra.minimumGameSeconds, "slots past the three known sizes are the user's");
                Legacy(c); c.schemaVersion = 35; c.meteors = new[] { new MeteorConfig() };
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 35, GameConfigMigrations.Apply(c)); Assert.AreEqual(1, c.meteors.Length);
            }
            finally { Object.DestroyImmediate(c); }
        }

        [Test]
        public void ReentryPreservesUsersWhoChooseLegacyNumbersAfterMigration()
        {
            GameConfig c = GameConfig.CreateDefault();
            try
            {
                Legacy(c); Assert.AreEqual(GameConfigMigrations.LatestVersion - 34, GameConfigMigrations.Apply(c));
                Legacy(c); c.schemaVersion = GameConfigMigrations.LatestVersion;
                string selected = JsonUtility.ToJson(c);
                Assert.AreEqual(0, GameConfigMigrations.Apply(c)); Assert.AreEqual(selected, JsonUtility.ToJson(c));
            }
            finally { Object.DestroyImmediate(c); }
        }

        [TestCase(2, 2, 2, 2, 1)] // Exact previous default.
        [TestCase(2, 2, 0, 2, 2)] // An explicit zero in another stage keeps the entire table.
        [TestCase(5, 2, 2, 2, 5)] // Custom first stage.
        [TestCase(1, 2, 2, 2, 1)] // Already the new default.
        public void NativeSchema39_ChangesOnlyTheExactFourStageGroupTable(int first, int second, int third, int fourth, int expectedFirst)
        {
            string path = "Assets/Settings/__P8NativeBudget_" + Guid.NewGuid().ToString("N") + ".asset";
            GameConfig config = GameConfig.CreateDefault(), expected = null;
            try
            {
                config.schemaVersion = 39;
                config.nest.groupSizes = new[] { first, second, third, fourth };
                config.nest.populationCaps = new[] { 3, 7, 13, 21 };
                config.nest.spawnIntervals[2] = 203f;
                config.enemy.archetypes[0].hitPoints = 351;
                AssetDatabase.CreateAsset(config, path);
                EditorUtility.SetDirty(config); AssetDatabase.SaveAssetIfDirty(config);
                Resources.UnloadAsset(config);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                config = AssetDatabase.LoadAssetAtPath<GameConfig>(path);
                Assert.AreEqual(39, config.schemaVersion);
                CollectionAssert.AreEqual(new[] { first, second, third, fourth }, config.nest.groupSizes);
                expected = Object.Instantiate(config);
                expected.name = config.name;
                expected.schemaVersion = GameConfigMigrations.LatestVersion;
                // 11차 2단계: 40번이 {2,2,2,2} 를 {1,2,2,2} 로 바꾸면 46번이 그 정확한 8차 표를 무리 증가 표로 바꾼다 (상한 · 간격 · 체력은 사용자 값이라 그대로)
                expected.nest.groupSizes[0] = expectedFirst;
                if (expected.nest.groupSizes.Length == 4 && expected.nest.groupSizes[0] == 1 && expected.nest.groupSizes[1] == 2 && expected.nest.groupSizes[2] == 2 && expected.nest.groupSizes[3] == 2)
                    expected.nest.groupSizes = new NestConfig().groupSizes;
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 39, GameConfigMigrations.Apply(config));
                string golden = JsonUtility.ToJson(expected);
                Assert.AreEqual(golden, JsonUtility.ToJson(config));
                EditorUtility.SetDirty(config); AssetDatabase.SaveAssetIfDirty(config);
                Resources.UnloadAsset(config);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                config = AssetDatabase.LoadAssetAtPath<GameConfig>(path);
                Assert.AreEqual(golden, JsonUtility.ToJson(config));
                Assert.Zero(GameConfigMigrations.Apply(config));
                Assert.AreEqual(golden, JsonUtility.ToJson(config));
            }
            finally
            {
                if (expected != null) Object.DestroyImmediate(expected);
                AssetDatabase.DeleteAsset(path);
            }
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
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 34, GameConfigMigrations.Apply(imported));
                Assert.AreEqual(JsonUtility.ToJson(expected), JsonUtility.ToJson(imported));
                string once = JsonUtility.ToJson(imported);
                EditorUtility.SetDirty(imported); AssetDatabase.SaveAssetIfDirty(imported); Resources.UnloadAsset(imported);
                AssetDatabase.ImportAsset(probePath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                imported = AssetDatabase.LoadAssetAtPath<GameConfig>(probePath);
                Assert.AreEqual(GameConfigMigrations.LatestVersion, imported.schemaVersion); Assert.AreEqual(once, JsonUtility.ToJson(imported));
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
