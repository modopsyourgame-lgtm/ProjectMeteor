using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public sealed class Phase8CombatMigrationTests
    {
        [TestCase(40f, 100f, 3f, 30f, 90f, 300f, 2.5f, 180f)]
        [TestCase(40.1f, 99.9f, 3.01f, 29f, 40.1f, 99.9f, 3.01f, 29f)]
        [TestCase(0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f)]
        public void NativeSchema37_OnlyExactDefaultsChange_AndUserSettingsSurviveReload(
            float laser, float missile, float reload, float life, float afterLaser, float afterMissile, float afterReload, float afterLife)
        {
            string path = "Assets/Settings/__P8Combat_" + Guid.NewGuid().ToString("N") + ".asset";
            var config = GameConfig.CreateDefault();
            try
            {
                config.schemaVersion = 37;
                config.laser.damagePerSecond = laser; config.missileLauncher.damage = missile;
                config.missileLauncher.reloadSeconds = reload; config.nuke.missileLifetime = life;
                config.laser.range = 734; config.nuke.warheadCost = 1234; config.missileLauncher.missileLifetime = 4f;
                config.radiation.edgeDps = 0; config.turret.groundRange = 0;
                AssetDatabase.CreateAsset(config, path);
                EditorUtility.SetDirty(config);
                AssetDatabase.SaveAssetIfDirty(config);
                Resources.UnloadAsset(config);
                config = AssetDatabase.LoadAssetAtPath<GameConfig>(path);
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 37, GameConfigMigrations.Apply(config));
                Assert.AreEqual(afterLaser, config.laser.damagePerSecond); Assert.AreEqual(afterMissile, config.missileLauncher.damage);
                Assert.AreEqual(afterReload, config.missileLauncher.reloadSeconds); Assert.AreEqual(afterLife, config.nuke.missileLifetime);
                Assert.AreEqual(734, config.laser.range); Assert.AreEqual(1234, config.nuke.warheadCost);
                Assert.AreEqual(4f, config.missileLauncher.missileLifetime);
                Assert.Zero(config.radiation.edgeDps); Assert.Zero(config.turret.groundRange);
                string migrated = JsonUtility.ToJson(config);
                EditorUtility.SetDirty(config); AssetDatabase.SaveAssetIfDirty(config); Resources.UnloadAsset(config);
                config = AssetDatabase.LoadAssetAtPath<GameConfig>(path);
                Assert.Zero(GameConfigMigrations.Apply(config)); Assert.AreEqual(migrated, JsonUtility.ToJson(config));
            }
            finally { AssetDatabase.DeleteAsset(path); }
        }

        [Test]
        public void OldYamlWithoutNewFields_ReceivesBothRangeGroupsAndRadiation()
        {
            string path = "Assets/Settings/__P8CombatMissing_" + Guid.NewGuid().ToString("N") + ".asset";
            string old = File.ReadAllText("Assets/Settings/GameConfig.asset");
            old = Regex.Replace(old, @"(?m)^  schemaVersion: \d+", "  schemaVersion: 37");
            old = Regex.Replace(old, @"(?m)^    (groundRange|groundLoftMinDistance|groundCruiseHeight|groundFlightSpeed|groundLifetime):[^\n]*\n", "");
            old = Regex.Replace(old, @"(?m)^  radiation:[^\n]*\n(?:    [^\n]*\n)*", "");
            StringAssert.DoesNotContain("  radiation:", old); StringAssert.DoesNotContain("    groundRange:", old);
            try
            {
                File.WriteAllText(path, old);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var asset = AssetDatabase.LoadAssetAtPath<GameConfig>(path);
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 37, GameConfigMigrations.Apply(asset));
                Assert.AreEqual(150f, asset.turret.groundRange); Assert.AreEqual(200f, asset.laser.groundRange);
                Assert.AreEqual(250f, asset.missileLauncher.groundCruiseHeight); Assert.AreEqual(600f, asset.missileLauncher.groundFlightSpeed);
                Assert.AreEqual(90f, asset.missileLauncher.groundLifetime);
                Assert.AreEqual(600f, asset.radiation.radius); Assert.AreEqual(7200f, asset.radiation.durationSeconds);
                Assert.AreEqual(5f, asset.radiation.centerDps); Assert.AreEqual(1f, asset.radiation.edgeDps);
            }
            finally { AssetDatabase.DeleteAsset(path); }
        }
    }
}
