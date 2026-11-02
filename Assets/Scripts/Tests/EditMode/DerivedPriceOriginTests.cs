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
    public sealed class DerivedPriceOriginTests
    {
        static readonly ResourceCost[] CurrentDefaults =
        {
            new ResourceCost(217,434), new ResourceCost(217,651), new ResourceCost(217,1085),
            new ResourceCost(109,976), new ResourceCost(326,1302), new ResourceCost(326,651),
            new ResourceCost(543,217), new ResourceCost(651,434), new ResourceCost(434,1736),
            new ResourceCost(434,1736), new ResourceCost(163,54), new ResourceCost(326,108),
            new ResourceCost(543,217), new ResourceCost(1085,5425), new ResourceCost(868,1736),
            new ResourceCost(2604,5208), new ResourceCost(1085,1085)
        };

        [Test]
        public void FreshCreateInstanceMarksItsOriginBeforeAnyMigration_AndKeepsTheWholeDefaultConfiguration()
        {
            GameConfig first = ScriptableObject.CreateInstance<GameConfig>();
            GameConfig second = ScriptableObject.CreateInstance<GameConfig>();
            try
            {
                Assert.IsFalse(EditorUtility.IsPersistent(first));
                Assert.AreEqual(0, first.schemaVersion);
                Assert.IsTrue(first.derivedPrices.initialized, "OnEnable must mark a newly created nonpersistent instance");
                Assert.IsTrue(second.derivedPrices.initialized);
                foreach (DerivedPriceBasis entry in first.derivedPrices.bases) Assert.IsTrue(entry.enabled);
                Assert.AreEqual(GameConfigMigrations.LatestVersion, GameConfigMigrations.Apply(second));
                first.schemaVersion = GameConfigMigrations.LatestVersion;
                Assert.AreEqual(JsonUtility.ToJson(first), JsonUtility.ToJson(second), "full existing fresh-migration no-op contract");
                Assert.AreEqual(new ResourceCost(131, 260), Upgrade(first, 1));
            }
            finally { Object.DestroyImmediate(first); Object.DestroyImmediate(second); }
        }

        [TestCase(0, false)]
        [TestCase(33, false)]
        [TestCase(0, true)]
        [TestCase(33, true)]
        public void NativeLegacyAssetWithMissingGroupCapturesItsOriginBeforeOlderStepsChangePrices(int sourceSchema, bool customEqualsNewDefault)
        {
            WithNativeAsset(sourceSchema, true, seed =>
            {
                SetOldPriceFields(seed, sourceSchema);
                if (customEqualsNewDefault) { seed.build.extractorCost = 651; seed.build.extractorWood = 217; }
            }, imported =>
            {
                Assert.IsTrue(EditorUtility.IsPersistent(imported));
                Assert.AreEqual(sourceSchema, imported.schemaVersion);
                Assert.IsNotNull(imported.derivedPrices);
                Assert.IsFalse(imported.derivedPrices.initialized, "native old schema0/33 must not be mistaken for fresh CreateInstance");
                Assert.AreEqual(GameConfigMigrations.LatestVersion - sourceSchema, GameConfigMigrations.Apply(imported));
                Assert.IsTrue(imported.derivedPrices.initialized);
                Assert.AreEqual(17, imported.derivedPrices.bases.Length);
                ResourceCost[] actualPrices = CurrentPairs(imported);
                for (int i = 0; i < 17; i++)
                {
                    DerivedPriceBasis entry = imported.derivedPrices.bases[i];
                    Assert.AreEqual((BuildingKind)i, entry.kind);
                    bool enabled = !(customEqualsNewDefault && i == 0);
                    Assert.AreEqual(enabled, entry.enabled, entry.kind + ": record source eligibility before old steps write current defaults");
                    Assert.AreEqual(CurrentDefaults[i], actualPrices[i], entry.kind + ": actual migrated config pair");
                    imported.derivedPrices.Resolve(entry.kind, actualPrices[i], out ResourceCost basis, out int scale);
                    Assert.AreEqual(enabled ? 217 : 20, scale, entry.kind.ToString());
                    Assert.AreEqual(enabled ? ResourceCost.FromTotal(entry.total, entry.wood) : CurrentDefaults[i], basis);
                }
                Assert.AreEqual(customEqualsNewDefault ? new ResourceCost(130, 260) : new ResourceCost(131, 260), Upgrade(imported, 1),
                    "same final installation price, different proven old-default versus old-custom origin");
            });
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        [TestCase(6)]
        [TestCase(7)]
        [TestCase(8)]
        [TestCase(9)]
        [TestCase(10)]
        [TestCase(11)]
        [TestCase(12)]
        [TestCase(13)]
        [TestCase(14)]
        [TestCase(15)]
        [TestCase(16)]
        public void NativeSchema33_PreservesEachLegacyCustomPriceEvenWhenItEqualsItsNewDefaultStamp(int customizedKind)
        {
            ResourceCost[] customHalfRepair =
            {
                new ResourceCost(55,109), new ResourceCost(55,163), new ResourceCost(55,272), new ResourceCost(28,244),
                new ResourceCost(82,326), new ResourceCost(82,163), new ResourceCost(136,55), new ResourceCost(163,109),
                new ResourceCost(109,434), new ResourceCost(109,434), new ResourceCost(41,14), new ResourceCost(82,27),
                new ResourceCost(136,55), new ResourceCost(272,1357), new ResourceCost(217,434), new ResourceCost(651,1302),
                new ResourceCost(272,272)
            };
            WithNativeAsset(33, true, seed =>
            {
                SetOldPriceFields(seed, 33);
                SetCurrentPair(seed, customizedKind, CurrentDefaults[customizedKind]);
            }, imported =>
            {
                Assert.IsFalse(imported.derivedPrices.initialized);
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 33, GameConfigMigrations.Apply(imported));
                ResourceCost[] actual = CurrentPairs(imported);
                for (int i = 0; i < 17; i++)
                {
                    Assert.AreEqual(CurrentDefaults[i], actual[i]);
                    Assert.AreEqual(i != customizedKind, imported.derivedPrices.bases[i].enabled, "only the proven legacy custom entry is disabled");
                }
                imported.derivedPrices.Resolve((BuildingKind)customizedKind, actual[customizedKind], out ResourceCost basis, out int scale);
                Assert.AreEqual(actual[customizedKind], basis); Assert.AreEqual(20, scale);
                ResourceCost unchangedRepair = PriceScaleMath.Scale(HealthMath.RepairCost(basis, .5f, .5f), scale);
                Assert.AreEqual(customHalfRepair[customizedKind], unchangedRepair, "legacy custom repair keeps its exact pre-migration whole-pair calculation");
            });
        }

        [TestCase(0, 0)]
        [TestCase(0, 31)]
        [TestCase(33, 0)]
        [TestCase(33, 31)]
        public void NativeExplicitInitializedReferencesScalesAndDisabledFlagsSurviveMigrationAndReload(int sourceSchema, int customScale)
        {
            WithNativeAsset(sourceSchema, false, seed =>
            {
                seed.derivedPrices.initialized = true;
                seed.derivedPrices.scaleTwentieths = customScale;
                seed.derivedPrices.bases[0].total = 123;
                seed.derivedPrices.bases[0].wood = 0;
                seed.derivedPrices.bases[0].enabled = false;
            }, imported =>
            {
                Assert.IsTrue(imported.derivedPrices.initialized);
                string custom = JsonUtility.ToJson(imported.derivedPrices);
                Assert.AreEqual(GameConfigMigrations.LatestVersion - sourceSchema, GameConfigMigrations.Apply(imported));
                Assert.AreEqual(custom, JsonUtility.ToJson(imported.derivedPrices));
                Assert.AreEqual(customScale, imported.derivedPrices.scaleTwentieths);
                Assert.AreEqual(123, imported.derivedPrices.bases[0].total);
                Assert.AreEqual(0, imported.derivedPrices.bases[0].wood);
                Assert.IsFalse(imported.derivedPrices.bases[0].enabled);
            });
        }

        [Test]
        public void APreIntroductionNullGroupIsNotReadDuringEligibilityCapture()
        {
            GameConfig config = GameConfig.CreateDefault();
            try
            {
                config.schemaVersion = 0;
                config.derivedPrices.initialized = false;
                config.nuke = null; config.headquarters = null;
                Assert.DoesNotThrow(() => GameConfigMigrations.Apply(config));
                Assert.IsNotNull(config.nuke); Assert.IsNotNull(config.headquarters);
                Assert.IsTrue(config.derivedPrices.bases[(int)BuildingKind.NukeSilo].enabled);
                Assert.IsTrue(config.derivedPrices.bases[(int)BuildingKind.Headquarters].enabled);
            }
            finally { Object.DestroyImmediate(config); }
        }

        static ResourceCost Upgrade(GameConfig config, int level)
        {
            ResourceCost current = ResourceCost.FromTotal(config.build.extractorCost, config.build.extractorWood);
            config.derivedPrices.Resolve(BuildingKind.Extractor, current, out ResourceCost basis, out int scale);
            return PriceScaleMath.Scale(EnergyMath.TierUpgradeCost(basis, config.energy.upgradeCostRatios, level), scale);
        }

        static void SetOldPriceFields(GameConfig c, int sourceSchema)
        {
            c.build.extractorCost = 60; c.build.extractorWood = 20;
            c.build.turretCost = 80; c.build.turretWood = 20;
            // Schema0 predates every other kind. Do not fabricate historical user values for
            // future fields: they enter through their new-field defaults and historical steps.
            if (sourceSchema == 0) return;
            c.build.missileLauncherCost = 120; c.build.missileLauncherWood = 20;
            c.build.laserCost = 100; c.build.laserWood = 10;
            c.build.shieldGeneratorCost = 150; c.build.shieldGeneratorWood = 30;
            c.build.radarCost = 90; c.build.radarWood = 30;
            c.build.pylonCost = 70; c.build.pylonWood = 50;
            c.build.launchPadCost = 100; c.build.launchPadWood = 60;
            c.build.transmitterCost = 200; c.build.transmitterWood = 40;
            c.build.receiverCost = 200; c.build.receiverWood = 40;
            c.build.wirePoleMk1Cost = 20; c.build.wirePoleMk1Wood = 15;
            c.build.wirePoleMk2Cost = 40; c.build.wirePoleMk2Wood = 30;
            c.build.wirePoleMk3Cost = 70; c.build.wirePoleMk3Wood = 50;
            c.nuke.buildCost = 600; c.nuke.buildWood = 100;
            c.build.extractorTier2Cost = 240; c.build.extractorTier2Wood = 80;
            c.build.extractorTier3Cost = 720; c.build.extractorTier3Wood = 240;
            c.headquarters.repairReferenceCost = 200; c.headquarters.repairReferenceWood = 100;
        }

        static void SetCurrentPair(GameConfig c, int index, ResourceCost pair)
        {
            object target; string totalName, woodName;
            string[] totals = { "extractorCost", "turretCost", "missileLauncherCost", "laserCost", "shieldGeneratorCost", "radarCost",
                "pylonCost", "launchPadCost", "transmitterCost", "receiverCost", "wirePoleMk1Cost", "wirePoleMk2Cost", "wirePoleMk3Cost",
                "buildCost", "extractorTier2Cost", "extractorTier3Cost", "repairReferenceCost" };
            string[] woods = { "extractorWood", "turretWood", "missileLauncherWood", "laserWood", "shieldGeneratorWood", "radarWood",
                "pylonWood", "launchPadWood", "transmitterWood", "receiverWood", "wirePoleMk1Wood", "wirePoleMk2Wood", "wirePoleMk3Wood",
                "buildWood", "extractorTier2Wood", "extractorTier3Wood", "repairReferenceWood" };
            target = index == 13 ? (object)c.nuke : index == 16 ? (object)c.headquarters : c.build;
            totalName = totals[index]; woodName = woods[index];
            target.GetType().GetField(totalName).SetValue(target, pair.Total);
            target.GetType().GetField(woodName).SetValue(target, pair.Wood);
        }

        static ResourceCost[] CurrentPairs(GameConfig c)
        {
            BuildConfig b = c.build;
            return new[]
            {
                ResourceCost.FromTotal(b.extractorCost,b.extractorWood), ResourceCost.FromTotal(b.turretCost,b.turretWood),
                ResourceCost.FromTotal(b.missileLauncherCost,b.missileLauncherWood), ResourceCost.FromTotal(b.laserCost,b.laserWood),
                ResourceCost.FromTotal(b.shieldGeneratorCost,b.shieldGeneratorWood), ResourceCost.FromTotal(b.radarCost,b.radarWood),
                ResourceCost.FromTotal(b.pylonCost,b.pylonWood), ResourceCost.FromTotal(b.launchPadCost,b.launchPadWood),
                ResourceCost.FromTotal(b.transmitterCost,b.transmitterWood), ResourceCost.FromTotal(b.receiverCost,b.receiverWood),
                ResourceCost.FromTotal(b.wirePoleMk1Cost,b.wirePoleMk1Wood), ResourceCost.FromTotal(b.wirePoleMk2Cost,b.wirePoleMk2Wood),
                ResourceCost.FromTotal(b.wirePoleMk3Cost,b.wirePoleMk3Wood), ResourceCost.FromTotal(c.nuke.buildCost,c.nuke.buildWood),
                ResourceCost.FromTotal(b.extractorTier2Cost,b.extractorTier2Wood), ResourceCost.FromTotal(b.extractorTier3Cost,b.extractorTier3Wood),
                ResourceCost.FromTotal(c.headquarters.repairReferenceCost,c.headquarters.repairReferenceWood)
            };
        }

        static void WithNativeAsset(int sourceSchema, bool omitGroup, Action<GameConfig> prepare, Action<GameConfig> verify)
        {
            string unique = Guid.NewGuid().ToString("N");
            string seedPath = "Assets/Settings/__P6DerivedSeed_" + unique + ".asset";
            string probePath = "Assets/Settings/__P6DerivedProbe_" + unique + ".asset";
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            GameConfig seed = null;
            try
            {
                seed = GameConfig.CreateDefault(); seed.schemaVersion = sourceSchema; prepare(seed);
                AssetDatabase.CreateAsset(seed, seedPath); EditorUtility.SetDirty(seed); AssetDatabase.SaveAssetIfDirty(seed);
                string yaml = File.ReadAllText(Path.Combine(projectRoot, seedPath));
                StringAssert.StartsWith("%YAML", yaml);
                StringAssert.Contains("  derivedPrices:", yaml);
                if (omitGroup)
                {
                    var output = new StringBuilder(); bool skipping = false;
                    foreach (string line in yaml.Replace("\r\n", "\n").Split('\n'))
                    {
                        if (line.StartsWith("  derivedPrices:", StringComparison.Ordinal)) { skipping = true; continue; }
                        if (skipping && line.StartsWith("  ", StringComparison.Ordinal) && !line.StartsWith("    ", StringComparison.Ordinal)
                            && !string.IsNullOrWhiteSpace(line)) skipping = false;
                        if (!skipping) output.AppendLine(line);
                    }
                    yaml = output.ToString(); StringAssert.DoesNotContain("derivedPrices:", yaml);
                }
                Assert.IsTrue(AssetDatabase.DeleteAsset(seedPath)); seed = null;
                File.WriteAllText(Path.Combine(projectRoot, probePath), yaml, new UTF8Encoding(false));
                AssetDatabase.ImportAsset(probePath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                GameConfig imported = AssetDatabase.LoadAssetAtPath<GameConfig>(probePath); Assert.IsNotNull(imported);
                verify(imported);
                string once = JsonUtility.ToJson(imported);
                Assert.AreEqual(0, GameConfigMigrations.Apply(imported)); Assert.AreEqual(once, JsonUtility.ToJson(imported));
                EditorUtility.SetDirty(imported); AssetDatabase.SaveAssetIfDirty(imported); Resources.UnloadAsset(imported);
                AssetDatabase.ImportAsset(probePath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                imported = AssetDatabase.LoadAssetAtPath<GameConfig>(probePath); Assert.IsNotNull(imported);
                Assert.AreEqual(GameConfigMigrations.LatestVersion, imported.schemaVersion); Assert.AreEqual(once, JsonUtility.ToJson(imported));
                Assert.AreEqual(0, GameConfigMigrations.Apply(imported)); Assert.AreEqual(once, JsonUtility.ToJson(imported));
            }
            finally
            {
                AssetDatabase.DeleteAsset(probePath); AssetDatabase.DeleteAsset(seedPath);
                if (seed != null) Object.DestroyImmediate(seed);
            }
        }
    }
}
