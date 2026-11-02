using NUnit.Framework;
using UnityEngine;
using UnityEditor;
using ProjectMeteor.EditorTools;

namespace ProjectMeteor.Tests
{
    public sealed class InvasionMathTests
    {
        [TestCase(0, 0, 0)]
        [TestCase(899.999, 0, 0)]
        [TestCase(900, .2, 3)]
        [TestCase(1500, .333333333, 4)]
        [TestCase(1800, .4, 4)]
        [TestCase(2250, .5, 5)]
        [TestCase(3600, .8, 7)]
        [TestCase(6300, .8, 12)]
        [TestCase(10000, .8, 12)]
        public void LegacyNineHundredSecondProbabilityAndTroopCurves(double seconds, double chance, int count)
        {
            var c = new InvasionConfig { firstInvasionSeconds = 900 };
            Assert.AreEqual(chance, InvasionMath.ChanceAt(seconds, c), .000001);
            Assert.AreEqual(count, InvasionMath.TroopsAt(seconds, c));
            Metric.Log($"P5S7 legacy900_invasion_curve seconds={seconds:F3} chance={chance:F6} troops={count}");
        }

        [TestCase(0, 0, 0)]
        [TestCase(599.999, 0, 0)]
        [TestCase(600, .2, 3)]
        [TestCase(1200, .333333333, 4)]
        [TestCase(1500, .4, 4)]
        [TestCase(1800, .466666667, 5)]
        [TestCase(3300, .8, 7)]
        [TestCase(6000, .8, 12)]
        [TestCase(10000, .8, 12)]
        public void DefaultSixHundredSecondProbabilityAndTroopCurves(double seconds, double chance, int count)
        {
            var c = new InvasionConfig();
            Assert.AreEqual(600, c.firstInvasionSeconds);
            Assert.AreEqual(chance, InvasionMath.ChanceAt(seconds, c), .000001);
            Assert.AreEqual(count, InvasionMath.TroopsAt(seconds, c));
            Metric.Log($"P6S6 default600_invasion_curve seconds={seconds:F3} chance={chance:F6} troops={count}");
        }

        [Test]
        public void WeightedSelectionHasExactBoundariesAndSkipsZeroOrNegativeWeights()
        {
            int[] weights = { 0, 1, -10, 3 };
            Assert.AreEqual(1, InvasionMath.WeightedIndex(weights, 0));
            Assert.AreEqual(1, InvasionMath.WeightedIndex(weights, .249999));
            Assert.AreEqual(3, InvasionMath.WeightedIndex(weights, .25));
            Assert.AreEqual(3, InvasionMath.WeightedIndex(weights, 1));
            int first = 0, last = 0;
            for (int i = 0; i < 1000; i++)
            {
                int result = InvasionMath.WeightedIndex(weights, (i + .5) / 1000);
                if (result == 1) first++; else if (result == 3) last++; else Assert.Fail("zero-weight body selected");
            }
            Assert.AreEqual(250, first); Assert.AreEqual(750, last);
            Assert.AreEqual(-1, InvasionMath.WeightedIndex(new[] { 0, -1 }, .5));
            Assert.AreEqual(-1, InvasionMath.WeightedIndex(weights, double.NaN));
        }

        [Test]
        public void Migration29AddsMissingGroupsAndPreservesEveryCustomizedSerializedValue()
        {
            GameConfig c = GameConfig.CreateDefault();
            try
            {
                c.schemaVersion = 28; c.enemy = null; c.nest = null; c.invasion = null;
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 28, GameConfigMigrations.Apply(c));
                Assert.AreEqual(JsonUtility.ToJson(new EnemyConfig()), JsonUtility.ToJson(c.enemy));
                Assert.AreEqual(JsonUtility.ToJson(new NestConfig()), JsonUtility.ToJson(c.nest));
                Assert.AreEqual(JsonUtility.ToJson(new InvasionConfig()), JsonUtility.ToJson(c.invasion));
                c.enemy.detectionRadius = 287; c.enemy.archetypes[2].damage = 17;
                c.nest.count = 11; c.nest.spawnAttempts = 19; c.nest.populationCaps[0] = 31;
                c.invasion.initialChance = .47f; c.invasion.descentSpeed = 53; c.invasion.bodyHeight = 7;
                c.nuke.shipDamage = 419; c.laser.defaultTargetMode = TurretTargetMode.EnemyFirst;
                c.missileLauncher.defaultTargetMode = TurretTargetMode.EarliestImpact;
                c.schemaVersion = GameConfigMigrations.LatestVersion;
                string before = JsonUtility.ToJson(c);
                c.schemaVersion = 28; GameConfigMigrations.Apply(c);
                Assert.AreEqual(before, JsonUtility.ToJson(c));
                Assert.AreEqual(0, GameConfigMigrations.Apply(c));
            }
            finally { Object.DestroyImmediate(c); }
        }

        [Test]
        public void BuiltAssetsContainEveryActorAndExplicitStartupFlags()
        {
            GameConfig c = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/Settings/GameConfig.asset");
            PrefabCatalog catalog = AssetDatabase.LoadAssetAtPath<PrefabCatalog>("Assets/Settings/PrefabCatalog.asset");
            Assert.GreaterOrEqual(c.schemaVersion, 29);
            Assert.AreEqual(JsonUtility.ToJson(new EnemyConfig()), JsonUtility.ToJson(c.enemy));
            Assert.AreEqual(JsonUtility.ToJson(new NestConfig()), JsonUtility.ToJson(c.nest));
            Assert.AreEqual(JsonUtility.ToJson(new InvasionConfig()), JsonUtility.ToJson(c.invasion));
            for (int i = 0; i < 4; i++)
            {
                GameObject prefab = catalog.GetEnemyPrefab((EnemyKind)i);
                Assert.IsNotNull(prefab); Assert.IsNotNull(prefab.GetComponent<Enemy>());
                SphereCollider collider = prefab.GetComponent<SphereCollider>();
                Assert.AreEqual(c.nav.agentRadius, collider.radius);
                Assert.Greater(prefab.GetComponentsInChildren<MeshRenderer>().Length, 0);
                Assert.IsEmpty(prefab.GetComponentsInChildren<Animator>());
                for (int j = 0; j < i; j++) Assert.AreNotSame(catalog.GetEnemyPrefab((EnemyKind)j), prefab);
            }
            Assert.IsNotNull(catalog.nestPrefab.GetComponent<Nest>());
            Assert.IsNotNull(catalog.invasionShipPrefab.GetComponent<InvasionShip>());
            Assert.IsNotNull(catalog.invasionMarkerMaterial);
            string scene = System.IO.File.ReadAllText(Application.dataPath + "/Scenes/Game.unity");
            StringAssert.Contains("spawnEnemies: 1", scene);
            StringAssert.Contains("spawnInvasions: 1", scene);
        }
    }
}
