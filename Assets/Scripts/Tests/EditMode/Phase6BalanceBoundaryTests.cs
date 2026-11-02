using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    public sealed class Phase6BalanceBoundaryTests
    {
        [Test]
        public void ReducedWireScale_DoesNotSaturateTheUnscaledUnitsBeforeApplyingTheScale()
        {
            Assert.AreEqual(107374188, WireMath.Cost(53687093675d, 25d, 1));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(19)]
        [TestCase(20)]
        [TestCase(217)]
        [TestCase(int.MaxValue)]
        public void WireScaling_PreservesIntegerBoundaries_AndSaturatesOnlyTheFinalPrice(int scale)
        {
            long[] originalUnits = { 0, 1, int.MaxValue - 1L, int.MaxValue, int.MaxValue + 100L,
                int.MaxValue * 20L, int.MaxValue * 20L + 1 };
            foreach (long units in originalUnits)
            {
                // Decimal is independent of the production double/long path, and all lengths here
                // are exactly representable integers. Clamp after scaling, never before it.
                decimal exact = decimal.Ceiling((decimal)units * scale / 20m);
                int expected = exact >= int.MaxValue ? int.MaxValue : (int)exact;
                Assert.AreEqual(expected, WireMath.Cost(units * 25d, 25d, scale), "units=" + units + ", scale=" + scale);
            }
            Assert.AreEqual(scale == 0 ? 0 : int.MaxValue, WireMath.Cost(double.MaxValue, 25d, scale));
            Assert.AreEqual(scale == 0 ? 0 : int.MaxValue, WireMath.Cost(double.PositiveInfinity, 25d, scale));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LegacyNativeAsset_WithMissingMeteorMultiplier_IsMigratedAndSurvivesASecondNativeImport(bool customOldWeights)
        {
            WithNativeAsset(true, customOldWeights, imported =>
            {
                float[] expected = customOldWeights ? new[] { 1f, 1f, 1f } : new[] { .5f, 1f, 3f };
                Assert.AreEqual(33, imported.schemaVersion);
                Assert.AreEqual(customOldWeights ? 9f : 6f, imported.meteors[0].spawnWeight);
                AssertMultipliers(new[] { -1f, -1f, -1f }, imported);
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 33, GameConfigMigrations.Apply(imported));
                Assert.AreEqual(GameConfigMigrations.LatestVersion, imported.schemaVersion);
                AssertMultipliers(expected, imported);
                Assert.AreEqual(customOldWeights ? 9d : 3d, imported.meteors[0].EventWeight(5400, 5400));
                Assert.AreEqual(customOldWeights ? 1d : 3d, imported.meteors[2].EventWeight(5400, 5400));
                return expected;
            });
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ExplicitZeroOneAndPositiveMeteorMultipliers_ArePreservedThroughMigrationAndNativeRoundtrip(bool customOldWeights)
        {
            WithNativeAsset(false, customOldWeights, imported =>
            {
                float[] expected = { 0f, 1f, 2.75f };
                AssertMultipliers(expected, imported);
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 33, GameConfigMigrations.Apply(imported));
                AssertMultipliers(expected, imported);
                Assert.AreEqual(0d, imported.meteors[0].EventWeight(5400, 5400));
                Assert.AreEqual(2.75d, imported.meteors[2].EventWeight(5400, 5400));
                return expected;
            });
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ExplicitMeteorMultipliersEqualToNewDefaults_ArePreservedThroughMigrationAndNativeRoundtrip(bool customOldWeights)
        {
            WithNativeAsset(false, customOldWeights, imported =>
            {
                float[] expected = { .5f, 1f, 3f };
                Assert.AreEqual(33, imported.schemaVersion);
                Assert.AreEqual(customOldWeights ? 9f : 6f, imported.meteors[0].spawnWeight);
                AssertMultipliers(expected, imported);
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 33, GameConfigMigrations.Apply(imported));
                Assert.AreEqual(GameConfigMigrations.LatestVersion, imported.schemaVersion);
                AssertMultipliers(expected, imported);
                Assert.AreEqual(customOldWeights ? 4.5d : 3d, imported.meteors[0].EventWeight(5400, 5400));
                Assert.AreEqual(3d, imported.meteors[2].EventWeight(5400, 5400));
                return expected;
            }, new[] { .5f, 1f, 3f });
        }

        [Test]
        public void FreshConfigurationsKeepAllThreeFinalMeteorDefaults()
        {
            GameConfig direct = ScriptableObject.CreateInstance<GameConfig>();
            GameConfig factory = GameConfig.CreateDefault();
            try
            {
                AssertMultipliers(new[] { .5f, 1f, 3f }, direct);
                AssertMultipliers(new[] { .5f, 1f, 3f }, factory);
            }
            finally { Object.DestroyImmediate(direct); Object.DestroyImmediate(factory); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void NativeSchemaZeroWithMissingMultiplier_RetainsTheSentinelUntilMigration(bool customOldWeights)
        {
            WithNativeAsset(true, customOldWeights, imported =>
            {
                Assert.AreEqual(0, imported.schemaVersion);
                AssertMultipliers(new[] { -1f, -1f, -1f }, imported);
                Assert.AreEqual(GameConfigMigrations.LatestVersion, GameConfigMigrations.Apply(imported));
                float[] expected = customOldWeights ? new[] { 1f, 1f, 1f } : new[] { .5f, 1f, 3f };
                AssertMultipliers(expected, imported);
                return expected;
            }, sourceSchema: 0);
        }

        [Test]
        public void RuntimeMissingMultiplierIsNeutral_WhileExplicitZeroAndOtherNegativeValuesStayDisabled()
        {
            var config = new MeteorConfig { spawnWeight = 6f };
            Assert.AreEqual(-1f, config.lateWeightMultiplier);
            Assert.AreEqual(6d, config.EventWeight(5400, 5400));
            config.lateWeightMultiplier = 0;
            Assert.AreEqual(0d, config.EventWeight(5400, 5400));
            config.lateWeightMultiplier = -2;
            Assert.AreEqual(0d, config.EventWeight(5400, 5400));
        }

        static void AssertMultipliers(float[] expected, GameConfig config)
        {
            Assert.AreEqual(3, config.meteors.Length);
            for (int i = 0; i < expected.Length; i++)
                Assert.AreEqual(expected[i], config.meteors[i].lateWeightMultiplier, "meteor index " + i);
        }

        static void WithNativeAsset(bool omitMultiplier, bool customOldWeights, Func<GameConfig, float[]> migrateAndCheck, float[] explicitMultipliers = null, int sourceSchema = 33)
        {
            string unique = Guid.NewGuid().ToString("N");
            string seedPath = "Assets/Settings/__P6BalanceSeed_" + unique + ".asset";
            string probePath = "Assets/Settings/__P6BalanceProbe_" + unique + ".asset";
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            GameConfig seed = null;
            GameConfig imported = null;
            try
            {
                seed = GameConfig.CreateDefault();
                seed.schemaVersion = sourceSchema;
                if (customOldWeights) seed.meteors[0].spawnWeight = 9f;
                float[] initial = explicitMultipliers ?? new[] { 0f, 1f, 2.75f };
                for (int i = 0; i < seed.meteors.Length; i++) seed.meteors[i].lateWeightMultiplier = initial[i];
                AssetDatabase.CreateAsset(seed, seedPath);
                EditorUtility.SetDirty(seed);
                AssetDatabase.SaveAssetIfDirty(seed);
                string yaml = File.ReadAllText(Path.Combine(projectRoot, seedPath));
                StringAssert.StartsWith("%YAML", yaml, "fixture is Unity native text serialization, not JsonUtility");
                Assert.AreEqual(3, Regex.Matches(yaml, @"(?m)^\s*lateWeightMultiplier:").Count);
                yaml = Regex.Replace(yaml, @"(?m)^(\s*schemaVersion:) [^\r\n]*", "$1 " + sourceSchema);
                if (omitMultiplier)
                {
                    yaml = Regex.Replace(yaml, @"(?m)^[ \t]*lateWeightMultiplier:[^\r\n]*(?:\r?\n|$)", string.Empty);
                    StringAssert.DoesNotContain("lateWeightMultiplier:", yaml);
                }
                // A distinct path and deleted seed prevent an already-loaded object from supplying
                // the missing values. The native importer must construct the legacy asset itself.
                Assert.IsTrue(AssetDatabase.DeleteAsset(seedPath));
                seed = null;
                File.WriteAllText(Path.Combine(projectRoot, probePath), yaml, new UTF8Encoding(false));
                AssetDatabase.ImportAsset(probePath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                imported = AssetDatabase.LoadAssetAtPath<GameConfig>(probePath);
                Assert.IsNotNull(imported);
                Assert.AreEqual(sourceSchema, imported.schemaVersion);
                float[] expected = migrateAndCheck(imported);
                string once = JsonUtility.ToJson(imported);
                Assert.AreEqual(0, GameConfigMigrations.Apply(imported));
                Assert.AreEqual(once, JsonUtility.ToJson(imported), "reapplying migration changes no user field");
                EditorUtility.SetDirty(imported);
                AssetDatabase.SaveAssetIfDirty(imported);
                Resources.UnloadAsset(imported);
                imported = null;
                AssetDatabase.ImportAsset(probePath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                imported = AssetDatabase.LoadAssetAtPath<GameConfig>(probePath);
                Assert.IsNotNull(imported);
                Assert.AreEqual(GameConfigMigrations.LatestVersion, imported.schemaVersion);
                AssertMultipliers(expected, imported);
                Assert.AreEqual(once, JsonUtility.ToJson(imported), "native save/import preserves all migrated fields");
                Assert.AreEqual(0, GameConfigMigrations.Apply(imported));
                Assert.AreEqual(once, JsonUtility.ToJson(imported));
            }
            finally
            {
                AssetDatabase.DeleteAsset(probePath);
                AssetDatabase.DeleteAsset(seedPath);
                if (seed != null) Object.DestroyImmediate(seed);
            }
        }
    }
}
