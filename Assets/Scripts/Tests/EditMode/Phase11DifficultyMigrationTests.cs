using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>11차 2단계: 마이그레이션 46(적 수치 상향 = 후보 3 + 무리 증가) - 정확히 8차 값인 칸만 새 값으로, 사용자가 고친 칸은 그대로.</summary>
    public sealed class Phase11DifficultyMigrationTests
    {
        static void EighthPhaseValues(GameConfig c)
        {
            c.schemaVersion = 45;
            c.enemy.archetypes[0].hitPoints = 300; c.enemy.archetypes[0].damage = .1f;
            c.enemy.archetypes[1].hitPoints = 450; c.enemy.archetypes[1].damage = .12f;
            c.nest.stageSeconds = 180f; c.nest.spawnIntervals = new[] { 180f, 180f, 180f, 180f };
            c.nest.groupSizes = new[] { 1, 2, 2, 2 }; c.nest.populationCaps = new[] { 2, 6, 12, 20 };
            c.invasion.initialChance = .2f; c.invasion.maxChance = .8f;
        }

        [Test]
        public void Step46_ChangesEveryExactEighthPhaseValue_ToTheNewDefaults_AndIsIdempotent()
        {
            GameConfig c = GameConfig.CreateDefault();
            try
            {
                EighthPhaseValues(c);
                Assert.GreaterOrEqual(GameConfigMigrations.LatestVersion, 46);
                var phase11 = GameConfigMigrations.Steps[45];
                Assert.AreEqual(46, phase11.Version);
                phase11.Apply(c);
                c.schemaVersion = phase11.Version;
                Assert.AreEqual(750f, c.enemy.archetypes[0].hitPoints); Assert.AreEqual(.3f, c.enemy.archetypes[0].damage);
                Assert.AreEqual(1125f, c.enemy.archetypes[1].hitPoints); Assert.AreEqual(.36f, c.enemy.archetypes[1].damage);
                Assert.AreEqual(150f, c.nest.stageSeconds);
                CollectionAssert.AreEqual(new[] { 150f, 150f, 150f, 150f }, c.nest.spawnIntervals);
                CollectionAssert.AreEqual(new[] { 1, 2, 2, 2, 2, 3, 3, 3, 4, 4, 4 }, c.nest.groupSizes);
                CollectionAssert.AreEqual(new[] { 2, 5, 9, 14, 18, 22, 26, 30, 34, 38, 42 }, c.nest.populationCaps);
                Assert.AreEqual(.9f, c.invasion.initialChance); Assert.AreEqual(.9f, c.invasion.maxChance);
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 46, GameConfigMigrations.Apply(c));
                Assert.AreEqual(1125f, c.enemy.Get(EnemyKind.Insect).hitPoints);
                Assert.AreEqual(.28f, c.enemy.Get(EnemyKind.Insect).damage);
                CollectionAssert.AreEqual(new[] { 1, 1, 1, 1, 2, 3, 3, 3, 4, 4, 4 }, c.nest.groupSizes);
                CollectionAssert.AreEqual(new[] { 4, 8, 12, 17, 18, 22, 26, 30, 34, 38, 42 }, c.nest.populationCaps);
                string once = JsonUtility.ToJson(c);
                Assert.AreEqual(0, GameConfigMigrations.Apply(c)); Assert.AreEqual(once, JsonUtility.ToJson(c), "두 번째 적용은 아무것도 바꾸지 않는다");
            }
            finally { Object.DestroyImmediate(c); }
        }

        [Test]
        public void Step46_KeepsEveryValueTheUserChanged_CellByCell()
        {
            GameConfig c = GameConfig.CreateDefault();
            try
            {
                EighthPhaseValues(c);
                c.enemy.archetypes[0].hitPoints = 999f;                       // 체력은 사용자 값, 공격력은 8차 값 -> 공격력만 바뀐다
                c.enemy.archetypes[1].damage = .5f;                           // 곤충 공격력은 사용자 값, 체력은 8차 값 -> 체력만 바뀐다
                c.nest.stageSeconds = 200f;                                   // 사용자 값
                c.nest.spawnIntervals = new[] { 180f, 180f, 180f, 200f };     // 한 칸이 달라 표 전체가 사용자 값
                c.nest.populationCaps = new[] { 2, 6, 12, 21 };               // 사용자 값
                c.nest.groupSizes = new[] { 3, 3, 3, 3 };                     // 사용자 값
                c.invasion.initialChance = .5f;                               // 사용자 값, 최대는 8차 값 -> 최대만 바뀐다
                GameConfigMigrations.Apply(c);
                Assert.AreEqual(999f, c.enemy.archetypes[0].hitPoints); Assert.AreEqual(.3f, c.enemy.archetypes[0].damage);
                Assert.AreEqual(1125f, c.enemy.archetypes[1].hitPoints); Assert.AreEqual(.5f, c.enemy.archetypes[1].damage);
                Assert.AreEqual(200f, c.nest.stageSeconds);
                CollectionAssert.AreEqual(new[] { 180f, 180f, 180f, 200f }, c.nest.spawnIntervals);
                CollectionAssert.AreEqual(new[] { 2, 6, 12, 21 }, c.nest.populationCaps);
                CollectionAssert.AreEqual(new[] { 3, 3, 3, 3 }, c.nest.groupSizes);
                Assert.AreEqual(.5f, c.invasion.initialChance); Assert.AreEqual(.9f, c.invasion.maxChance);
                Assert.AreEqual(100f, c.enemy.archetypes[2].hitPoints, "다른 종류는 건드리지 않는다");
            }
            finally { Object.DestroyImmediate(c); }
        }

        [Test]
        public void TheSavedAsset_CarriesTheNewDefaults()
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/Settings/GameConfig.asset");
            Assert.IsNotNull(asset);
            Assert.GreaterOrEqual(asset.schemaVersion, 46);
            GameConfig defaults = GameConfig.CreateDefault();
            try
            {
                Assert.AreEqual(defaults.enemy.archetypes[0].hitPoints, asset.enemy.archetypes[0].hitPoints);
                Assert.AreEqual(750f, asset.enemy.archetypes[0].hitPoints); Assert.AreEqual(1125f, asset.enemy.archetypes[1].hitPoints);
                Assert.AreEqual(.28f, asset.enemy.Get(EnemyKind.Insect).damage);
                Assert.AreEqual(defaults.enemy.Get(EnemyKind.Insect).damage, asset.enemy.Get(EnemyKind.Insect).damage);
                CollectionAssert.AreEqual(defaults.nest.groupSizes, asset.nest.groupSizes);
                CollectionAssert.AreEqual(defaults.nest.populationCaps, asset.nest.populationCaps);
                Assert.AreEqual(150f, asset.nest.stageSeconds); Assert.AreEqual(.9f, asset.invasion.initialChance);
            }
            finally { Object.DestroyImmediate(defaults); }
        }
    }
}
