using System;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>9차 7단계: 난이도 후보를 에셋 없이 거는 시험 전용 덮어쓰기(METEOR_TWEAK)의 파서. 틀린 입력이 조용히 무시되면 측정이 기본값으로 돌아 후보가 거짓으로 통과/실패하므로 모두 예외여야 한다.</summary>
    public sealed class Phase9ConfigTweaksTests
    {
        GameConfig config;
        [TearDown] public void Cleanup() { if (config != null) UnityEngine.Object.DestroyImmediate(config); config = null; }
        GameConfig Make() { config = ScriptableObject.CreateInstance<GameConfig>(); return config; }

        [Test]
        public void ScalarsArrayCellsAndWholeArrays_AreApplied()
        {
            var c = Make();
            ConfigTweaks.Apply(c, "enemy.archetypes[0].hitPoints=600; enemy.archetypes[1].damage=.3 ;nest.stageSeconds=150;"
                + "nest.populationCaps=2,6,12,20,26,32;nest.spawnIntervals=150,150,150,150;invasion.initialChance=.9;invasion.droneEvery=4;nest.rings[0].count=9");
            Assert.AreEqual(600f, c.enemy.archetypes[0].hitPoints);
            Assert.AreEqual(.3f, c.enemy.archetypes[1].damage, 1e-6f);
            Assert.AreEqual(150f, c.nest.stageSeconds);
            CollectionAssert.AreEqual(new[] { 2, 6, 12, 20, 26, 32 }, c.nest.populationCaps);
            CollectionAssert.AreEqual(new[] { 150f, 150f, 150f, 150f }, c.nest.spawnIntervals);
            Assert.AreEqual(.9f, c.invasion.initialChance, 1e-6f);
            Assert.AreEqual(4, c.invasion.droneEvery);
            Assert.AreEqual(9, c.nest.rings[0].count);
            Assert.AreEqual(1125f, c.enemy.archetypes[1].hitPoints, "건드리지 않은 값은 그대로 (11차 2단계의 새 기본값)");
        }

        [Test]
        public void UnknownPathsBadNumbersAndOutOfRangeIndices_Throw_InsteadOfSilentlyMeasuringTheDefaults()
        {
            var c = Make();
            Assert.Throws<ArgumentException>(() => ConfigTweaks.Apply(c, "enemy.nope=1"));
            Assert.Throws<ArgumentException>(() => ConfigTweaks.Apply(c, "nest.rings.count=1"), "배열을 번호 없이 지나갈 수 없다");
            Assert.Throws<ArgumentOutOfRangeException>(() => ConfigTweaks.Apply(c, "enemy.archetypes[9].hitPoints=1"));
            Assert.Throws<FormatException>(() => ConfigTweaks.Apply(c, "enemy.archetypes[x].hitPoints=1"));
            Assert.Throws<FormatException>(() => ConfigTweaks.Apply(c, "invasion.initialChance=abc"));
            Assert.Throws<FormatException>(() => ConfigTweaks.Apply(c, "nest.populationCaps=2,x"));
            Assert.Throws<FormatException>(() => ConfigTweaks.Apply(c, "invasion.initialChance"), "'=' 이 없다");
            Assert.Throws<FormatException>(() => ConfigTweaks.Apply(c, "=1"));
            Assert.Throws<NotSupportedException>(() => ConfigTweaks.Apply(c, "nest.appearance.moundColor=1"));
        }

        [Test]
        public void EmptyText_ChangesNothing()
        {
            var c = Make();
            string before = JsonUtility.ToJson(c);
            ConfigTweaks.Apply(c, null); ConfigTweaks.Apply(c, ""); ConfigTweaks.Apply(c, "  ;  ; ");
            Assert.AreEqual(before, JsonUtility.ToJson(c));
        }

        [Test]
        public void InvariantCulture_IsUsedForNumbers()
        {
            var old = System.Threading.Thread.CurrentThread.CurrentCulture;
            try
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
                var c = Make();
                ConfigTweaks.Apply(c, "invasion.initialChance=.85;nest.spawnIntervals=1.5,2.5");
                Assert.AreEqual(.85f, c.invasion.initialChance, 1e-6f);
                CollectionAssert.AreEqual(new[] { 1.5f, 2.5f }, c.nest.spawnIntervals);
            }
            finally { System.Threading.Thread.CurrentThread.CurrentCulture = old; }
        }
    }
}
