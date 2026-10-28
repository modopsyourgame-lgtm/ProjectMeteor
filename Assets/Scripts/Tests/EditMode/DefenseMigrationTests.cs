using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public class DefenseMigrationTests
    {
        [Test]
        public void GameScene_ExplicitlyStoresAsteroidSpawning()
        {
            string yaml = System.IO.File.ReadAllText(System.IO.Path.Combine(Application.dataPath, "Scenes/Game.unity"));
            StringAssert.Contains("spawnAsteroids: 1", yaml);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RangeMigration_ChangesOnlyOldDefaults_AndDoesNotReapply(bool customized)
        {
            GameConfig c = ScriptableObject.CreateInstance<GameConfig>();
            try
            {
                c.schemaVersion = 16;
                c.turret.range = customized ? 61f : 60f;
                c.laser.range = customized ? 71f : 70f;
                c.missileLauncher.range = customized ? 91f : 90f;
                c.transmission.maxDistance = customized ? 9001f : 9000f;
                c.turret.damage = 7f;
                c.defenseRange.width = 2.3f;
                GameConfigMigrations.Apply(c);
                Assert.AreEqual(customized ? 61f : 300f, c.turret.range);
                Assert.AreEqual(customized ? 71f : 600f, c.laser.range);
                Assert.AreEqual(customized ? 91f : 1500f, c.missileLauncher.range);
                Assert.AreEqual(customized ? 9001f : 15000f, c.transmission.maxDistance);
                Assert.AreEqual(7f, c.turret.damage);
                Assert.AreEqual(2.3f, c.defenseRange.width);
                c.turret.range = 60f;
                GameConfigMigrations.Apply(c);
                Assert.AreEqual(60f, c.turret.range, "적용 후 사용자 편집 보존");
            }
            finally { Object.DestroyImmediate(c); }
        }
    }
}
