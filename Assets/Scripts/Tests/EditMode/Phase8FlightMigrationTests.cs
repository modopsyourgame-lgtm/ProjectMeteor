using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public sealed class Phase8FlightMigrationTests
    {
        [TestCase(true)]
        [TestCase(false)]
        public void NativeSchema38_PreservesFlightTuningAndGivesNewFieldsTheirDefaults(bool missing)
        {
            string path = "Assets/Settings/__P8Flight_" + Guid.NewGuid().ToString("N") + ".asset";
            var config = GameConfig.CreateDefault();
            try
            {
                config.schemaVersion = 38;
                config.spaceship.nearAltitude = 467.125f;
                config.spaceship.landingMaxTiltDeg = 21.5f;
                config.spaceship.landingMaxSpeed = 7.25f;
                config.spaceship.maxHitPoints = 877;
                config.spaceship.impactSafeSpeed = 0;
                config.spaceship.impactDamagePerSpeed = 1.25f;
                config.spaceship.rebuildRatio = 0;
                config.spaceship.repairReferenceTotal = 712;
                config.spaceship.repairReferenceWood = 0;
                config.spaceship.autoLandMaxAltitude = 88;
                config.spaceship.autoLandDescentSpeed = 2;
                config.spaceship.takeoffHeight = 6;
                config.spaceship.altitudeHoldAcceleration = 71;
                config.spaceship.altitudeHoldResponse = 2.7f;
                config.spaceship.hullRadius = 1.9f;
                config.spaceship.collisionSkin = .025f;
                AssetDatabase.CreateAsset(config, path);
                EditorUtility.SetDirty(config); AssetDatabase.SaveAssetIfDirty(config);
                Resources.UnloadAsset(config);
                if (missing)
                {
                    string yaml = File.ReadAllText(path);
                    string old = Regex.Replace(yaml, @"(?m)^    (maxHitPoints|impactSafeSpeed|impactDamagePerSpeed|rebuildRatio|repairReferenceTotal|repairReferenceWood|autoLandMaxAltitude|autoLandDescentSpeed|takeoffHeight|altitudeHoldAcceleration|altitudeHoldResponse|hullRadius|collisionSkin):[^\n]*\n", "");
                    Assert.AreNotEqual(yaml, old);
                    File.WriteAllText(path, old);
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                }
                config = AssetDatabase.LoadAssetAtPath<GameConfig>(path);
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 38, GameConfigMigrations.Apply(config));
                Assert.AreEqual(467.125f, config.spaceship.nearAltitude);
                Assert.AreEqual(21.5f, config.spaceship.landingMaxTiltDeg);
                Assert.AreEqual(7.25f, config.spaceship.landingMaxSpeed);
                Assert.AreEqual(missing ? 500f : 877f, config.spaceship.maxHitPoints);
                Assert.AreEqual(missing ? 10f : 0f, config.spaceship.impactSafeSpeed);
                Assert.AreEqual(missing ? 2f : 1.25f, config.spaceship.impactDamagePerSpeed);
                Assert.AreEqual(missing ? .5f : 0f, config.spaceship.rebuildRatio);
                Assert.AreEqual(missing ? 250 : 712, config.spaceship.repairReferenceTotal);
                Assert.AreEqual(missing ? 100 : 0, config.spaceship.repairReferenceWood);
                Assert.AreEqual(missing ? 100 : 88, config.spaceship.autoLandMaxAltitude);
                Assert.AreEqual(missing ? 4 : 2, config.spaceship.autoLandDescentSpeed);
                Assert.AreEqual(missing ? 5 : 6, config.spaceship.takeoffHeight);
                Assert.AreEqual(missing ? 80 : 71, config.spaceship.altitudeHoldAcceleration);
                Assert.AreEqual(missing ? 4f : 2.7f, config.spaceship.altitudeHoldResponse);
                Assert.AreEqual(missing ? 2f : 1.9f, config.spaceship.hullRadius);
                Assert.AreEqual(missing ? .05f : .025f, config.spaceship.collisionSkin);
                string migrated = JsonUtility.ToJson(config);
                EditorUtility.SetDirty(config); AssetDatabase.SaveAssetIfDirty(config); Resources.UnloadAsset(config);
                config = AssetDatabase.LoadAssetAtPath<GameConfig>(path);
                Assert.Zero(GameConfigMigrations.Apply(config)); Assert.AreEqual(migrated, JsonUtility.ToJson(config));
            }
            finally { AssetDatabase.DeleteAsset(path); }
        }
    }
}
