using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public sealed class Phase8DisplayMigrationTests
    {
        [TestCase(2f, 12f)]
        [TestCase(0f, 0f)]
        [TestCase(2.01f, 2.01f)]
        [TestCase(28f, 28f)]
        public void Schema36_OnlyMovesTheOldCompassMargin(float before, float expected)
        {
            var config = GameConfig.CreateDefault();
            try
            {
                config.schemaVersion = 36;
                config.map.compassTop = before;
                config.nest.discoveryRange = 77;
                config.nest.appearance.crownHeight = .73f;
                config.devTools.showPlanetGrid = true;
                var feedback = config.shotFeedback;
                feedback.hitSeconds = .317f;
                feedback.soundVolume = 0;

                Assert.AreEqual(GameConfigMigrations.LatestVersion - 36, GameConfigMigrations.Apply(config));
                Assert.AreEqual(expected, config.map.compassTop);
                Assert.AreEqual(77, config.nest.discoveryRange);
                Assert.AreEqual(.73f, config.nest.appearance.crownHeight);
                Assert.IsTrue(config.devTools.showPlanetGrid);
                Assert.AreSame(feedback, config.shotFeedback);
                Assert.AreEqual(.317f, config.shotFeedback.hitSeconds);
                Assert.Zero(config.shotFeedback.soundVolume);

                config.map.compassTop = 2;
                string userSettings = JsonUtility.ToJson(config);
                Assert.Zero(GameConfigMigrations.Apply(config));
                Assert.AreEqual(userSettings, JsonUtility.ToJson(config));
            }
            finally { UnityEngine.Object.DestroyImmediate(config); }
        }

        [Test]
        public void NativeAssetWithoutDisplayFields_GetsDefaultsAndRoundTrips()
        {
            string path = "Assets/Settings/__P8Display_" + Guid.NewGuid().ToString("N") + ".asset";
            string source = File.ReadAllText("Assets/Settings/GameConfig.asset");
            string legacy = Regex.Replace(source, @"(?m)^  schemaVersion: \d+", "  schemaVersion: 36");
            legacy = Regex.Replace(legacy, @"(?m)^    compassTop: [^\r\n]*", "    compassTop: 2");
            legacy = Regex.Replace(legacy, @"(?m)^    (showPlanetGrid|discoveryRange):[^\n]*\n", "");
            legacy = Regex.Replace(legacy, @"(?m)^    appearance:[^\n]*\n(?:      [^\n]*\n)*", "");
            legacy = Regex.Replace(legacy, @"(?m)^  shotFeedback:[^\n]*\n(?:(?:    |  -)[^\n]*\n)*", "");
            StringAssert.DoesNotContain("  shotFeedback:", legacy);
            try
            {
                File.WriteAllText(path, legacy, new UTF8Encoding(false));
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                var config = AssetDatabase.LoadAssetAtPath<GameConfig>(path);
                Assert.AreEqual(36, config.schemaVersion);
                Assert.AreEqual(2f, config.map.compassTop);
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 36, GameConfigMigrations.Apply(config));
                Assert.AreEqual(12f, config.map.compassTop);
                Assert.AreEqual(200f, config.nest.discoveryRange);
                Assert.AreEqual(JsonUtility.ToJson(new NestAppearanceConfig()), JsonUtility.ToJson(config.nest.appearance));
                Assert.IsFalse(config.devTools.showPlanetGrid);
                Assert.AreEqual(JsonUtility.ToJson(new ShotFeedbackConfig()), JsonUtility.ToJson(config.shotFeedback));

                string migrated = JsonUtility.ToJson(config);
                EditorUtility.SetDirty(config);
                AssetDatabase.SaveAssetIfDirty(config);
                Resources.UnloadAsset(config);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                var reloaded = AssetDatabase.LoadAssetAtPath<GameConfig>(path);
                Assert.Zero(GameConfigMigrations.Apply(reloaded));
                Assert.AreEqual(migrated, JsonUtility.ToJson(reloaded));
            }
            finally { AssetDatabase.DeleteAsset(path); }
        }
    }
}
