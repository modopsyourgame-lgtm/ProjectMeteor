using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public class NukeConfigTests
    {
        [Test]
        public void Migration20_PreservesCustomWeaponValues_AndKeepsDefaults()
        {
            var c = GameConfig.CreateDefault();
            try
            {
                Assert.AreEqual(250, c.nuke.cruiseHeight);
                Assert.AreEqual(400, c.nuke.blastRadius);
                Assert.AreEqual(180, c.nuke.reloadSeconds);
                Assert.AreEqual(300, c.nuke.missileSpeed);
                Assert.AreEqual(180, c.nuke.missileLifetime);
                c.schemaVersion = 19;
                c.nuke.warheadCost = 247;
                c.nuke.reloadSeconds = 123;
                c.nuke.cruiseHeight = 431;
                GameConfigMigrations.Apply(c);
                Assert.AreEqual(247, c.nuke.warheadCost);
                Assert.AreEqual(123, c.nuke.reloadSeconds);
                Assert.AreEqual(431, c.nuke.cruiseHeight);
                string once = JsonUtility.ToJson(c);
                Assert.AreEqual(0, GameConfigMigrations.Apply(c));
                Assert.AreEqual(once, JsonUtility.ToJson(c));
            }
            finally { Object.DestroyImmediate(c); }
        }

        [Test]
        public void Migration19_PreservesCustomNukeAndFootprintValues_AndSerializesNewDefaults()
        {
            var c = GameConfig.CreateDefault();
            try
            {
                c.schemaVersion = 18;
                Assert.AreEqual(110, c.nuke.hatchOpenDegrees);
                Assert.AreEqual(3.77f, c.nuke.stowDepth);
                Assert.AreEqual(7.1f, c.build.footprint.nukeSilo);
                c.nuke.hatchOpenDegrees = 105;
                c.nuke.buildCost = 777;
                c.build.footprint.nukeSilo = 8;
                GameConfigMigrations.Apply(c);
                Assert.AreEqual(105, c.nuke.hatchOpenDegrees);
                Assert.AreEqual(777, c.nuke.buildCost);
                Assert.AreEqual(8, c.build.footprint.nukeSilo);
                string once = JsonUtility.ToJson(c);
                Assert.AreEqual(0, GameConfigMigrations.Apply(c));
                Assert.AreEqual(once, JsonUtility.ToJson(c));
            }
            finally { Object.DestroyImmediate(c); }
        }
    }
}
