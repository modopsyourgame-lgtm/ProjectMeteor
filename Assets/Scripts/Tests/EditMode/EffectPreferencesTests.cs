using System;
using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public class EffectPreferencesTests
    {
        [Test]
        public void DefaultsAre100Percent_SavedZerosAndCustomValuesSurviveReload()
        {
            string prefix = "ProjectMeteor.Tests." + Guid.NewGuid();
            var defaults = new AccessibilityConfig();
            var p = new EffectPreferences(defaults, prefix);
            try
            {
                Assert.AreEqual(1, p.Flash); Assert.AreEqual(1, p.Shake);
                p.Set(0, .37f); p.Save();
                var reloaded = new EffectPreferences(defaults, prefix);
                Assert.AreEqual(0, reloaded.Flash); Assert.AreEqual(.37f, reloaded.Shake);
                defaults.defaultFlashStrength = .8f; defaults.defaultShakeStrength = .9f;
                reloaded = new EffectPreferences(defaults, prefix);
                Assert.AreEqual(0, reloaded.Flash); Assert.AreEqual(.37f, reloaded.Shake, "기본값 변경이 저장값을 덮지 않는다");
            }
            finally { PlayerPrefs.DeleteKey(p.FlashKey); PlayerPrefs.DeleteKey(p.ShakeKey); PlayerPrefs.Save(); }
        }
        [TestCase(-2, 0)]
        [TestCase(2, 1)]
        [TestCase(float.NaN, 1)]
        [TestCase(float.PositiveInfinity, 1)]
        public void InvalidPreferencesHaveBoundedFiniteValues(float input, float expected) => Assert.AreEqual(expected, EffectPreferences.Sanitize(input));
        [Test]
        public void Migration22_PreservesCustomDefaults()
        {
            var c = GameConfig.CreateDefault();
            try
            {
                c.schemaVersion = 21; c.accessibility.defaultFlashStrength = .3f; c.accessibility.defaultShakeStrength = 0;
                // 22단계 이후에 항목이 더 생겨도(5차 23단계 ...) 적용 수를 "최신 - 21"로 엄격히 단정한다 (예전에는 22단계가 마지막이라 1 로 박혀 있었다)
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 21, GameConfigMigrations.Apply(c));
                Assert.AreEqual(.3f, c.accessibility.defaultFlashStrength); Assert.AreEqual(0, c.accessibility.defaultShakeStrength);
                Assert.AreEqual(0, GameConfigMigrations.Apply(c));
            }
            finally { UnityEngine.Object.DestroyImmediate(c); }
        }
    }
}
