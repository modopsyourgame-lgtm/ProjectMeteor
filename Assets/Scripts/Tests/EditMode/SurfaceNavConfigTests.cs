using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using ProjectMeteor.EditorTools;

namespace ProjectMeteor.Tests
{
    public sealed class SurfaceNavConfigTests
    {
        [Test]
        public void Migration28_AddsMissingNavigation_AndPreservesCustomValues()
        {
            var c = GameConfig.CreateDefault();
            try
            {
                c.schemaVersion = 27; c.nav = null;
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 27, GameConfigMigrations.Apply(c));
                Assert.AreEqual(JsonUtility.ToJson(new SurfaceNavConfig()), JsonUtility.ToJson(c.nav));
                c.schemaVersion = 27;
                c.nav.groundSpeed = 13; c.nav.flightAltitude = 87; c.nav.queryRadius = 61;
                c.nav.goalStallSeconds = 12; c.nav.recoveryEnabled = false; c.nav.recoveryDelaySeconds = 42;
                c.nav.recoverySearchRadius = 17; c.nav.recoverySearchStep = 2; c.nav.recoveryDirectionSamples = 24;
                string custom = JsonUtility.ToJson(c.nav);
                GameConfigMigrations.Apply(c);
                Assert.AreEqual(custom, JsonUtility.ToJson(c.nav));
                Assert.AreEqual(0, GameConfigMigrations.Apply(c));
            }
            finally { Object.DestroyImmediate(c); }
        }

        [Test]
        public void Asset_StoresNavigationGroup_WithMatchingDefaults()
        {
            var c = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/Settings/GameConfig.asset");
            Assert.GreaterOrEqual(c.schemaVersion, 28);
            Assert.AreEqual(JsonUtility.ToJson(new SurfaceNavConfig()), JsonUtility.ToJson(c.nav));
            StringAssert.Contains("  nav:", System.IO.File.ReadAllText(Application.dataPath + "/Settings/GameConfig.asset"));
            string yaml = System.IO.File.ReadAllText(Application.dataPath + "/Settings/GameConfig.asset");
            foreach (string key in new[] { "goalStallSeconds", "recoveryEnabled", "recoveryDelaySeconds", "recoverySearchRadius", "recoverySearchStep", "recoveryDirectionSamples" })
                StringAssert.Contains("    " + key + ":", yaml, "코드 기본값만이 아니라 설정 에셋에 저장한다");
            Assert.AreEqual(4, c.nav.groundSpeed);
            Assert.AreEqual(60, c.nav.flightAltitude);
            Assert.AreEqual(10, c.nav.goalStallSeconds);
            Assert.IsTrue(c.nav.recoveryEnabled);
            Assert.AreEqual(30, c.nav.recoveryDelaySeconds);
            Assert.AreEqual(20, c.nav.recoverySearchRadius);
            Assert.AreEqual(1, c.nav.recoverySearchStep);
            Assert.AreEqual(32, c.nav.recoveryDirectionSamples);
        }
    }
}
