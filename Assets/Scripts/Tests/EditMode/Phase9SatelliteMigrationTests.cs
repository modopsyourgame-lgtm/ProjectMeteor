using System;
using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>9차 3단계: 마이그레이션 41(위성 그룹 · 지도 입력 칸 · 마커 크기)과 지도 회전 반전 설정의 저장.</summary>
    public sealed class Phase9SatelliteMigrationTests
    {
        [Test]
        public void Step41_CreatesTheSatelliteGroupWhenAbsent_WithTheSpecifiedDefaults_AndIsIdempotent()
        {
            GameConfig c = GameConfig.CreateDefault();
            try
            {
                c.schemaVersion = 40; c.satellite = null;
                Assert.GreaterOrEqual(GameConfigMigrations.LatestVersion, 41);
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 40, GameConfigMigrations.Apply(c), "40 에서 최신까지(41 이 위성 그룹을 만든다)");
                Assert.AreEqual(GameConfigMigrations.LatestVersion, c.schemaVersion);
                Assert.IsNotNull(c.satellite);
                Assert.AreEqual(3, c.satellite.maxCount); Assert.AreEqual(2713, c.satellite.buildCost); Assert.AreEqual(1085, c.satellite.buildWood);
                Assert.AreEqual(c.spaceship.buildCost, c.satellite.buildCost, "비용 = 우주선 건조 비용 (최종 단위)"); Assert.AreEqual(c.spaceship.buildWood, c.satellite.buildWood);
                Assert.AreEqual(1500f, c.satellite.footprintRadius);
                Assert.AreEqual(3, c.satellite.orbits.Length);
                string once = JsonUtility.ToJson(c);
                Assert.AreEqual(0, GameConfigMigrations.Apply(c)); Assert.AreEqual(once, JsonUtility.ToJson(c), "두 번째 적용은 아무것도 바꾸지 않는다");
            }
            finally { Object.DestroyImmediate(c); }
        }

        [Test]
        public void Step41_KeepsAnExistingSatelliteGroupAndTheMapValuesTheUserSet()
        {
            GameConfig c = GameConfig.CreateDefault();
            try
            {
                c.schemaVersion = 40;
                c.satellite = new SatelliteConfig { maxCount = 1, buildCost = 1000, buildWood = 100, footprintRadius = 999f, viewFovDegrees = 33f };
                c.satellite.orbits = new[] { new SatelliteOrbitConfig { altitude = 5000f, periodSeconds = 777f, inclinationDeg = 12f } };
                c.map.targetMarkerSize = 31f; c.map.targetGhostAlpha = .2f; c.map.strikeInputHeight = 40f; c.map.strikeSmallButtonHeight = 50f; c.map.compassWidth = 700f;
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 40, GameConfigMigrations.Apply(c));
                Assert.AreEqual(1, c.satellite.maxCount); Assert.AreEqual(1000, c.satellite.buildCost); Assert.AreEqual(999f, c.satellite.footprintRadius); Assert.AreEqual(33f, c.satellite.viewFovDegrees);
                Assert.AreEqual(1, c.satellite.orbits.Length); Assert.AreEqual(5000f, c.satellite.orbits[0].altitude); Assert.AreEqual(777f, c.satellite.orbits[0].periodSeconds);
                Assert.AreEqual(31f, c.map.targetMarkerSize); Assert.AreEqual(.2f, c.map.targetGhostAlpha); Assert.AreEqual(40f, c.map.strikeInputHeight); Assert.AreEqual(50f, c.map.strikeSmallButtonHeight); Assert.AreEqual(700f, c.map.compassWidth);
            }
            finally { Object.DestroyImmediate(c); }
        }

        [Test]
        public void TheNewMapDefaults_AreTheSpecifiedOnes()
        {
            var map = new MapConfig();
            Assert.AreEqual(22f, map.targetMarkerSize); Assert.AreEqual(.45f, map.targetGhostAlpha); Assert.AreEqual(28f, map.strikeInputHeight); Assert.AreEqual(32f, map.strikeSmallButtonHeight);
            Assert.Greater(map.targetMarkerSize, map.iconSize, "목표 마커는 다른 핀(12px)보다 크다");
        }

        [Test]
        public void MapRotationInversion_DefaultsOff_IsSavedUnderItsOwnKey_AndDoesNotTouchTheEffectStrengths()
        {
            string prefix = "ProjectMeteor.Tests." + Guid.NewGuid().ToString("N");
            var defaults = new AccessibilityConfig { defaultFlashStrength = .6f, defaultShakeStrength = .4f };
            EffectPreferences p = new EffectPreferences(defaults, prefix);
            try
            {
                Assert.IsFalse(p.MapRotationInverted, "기본은 꺼짐(= 잡고 끄는 방향)");
                Assert.AreEqual(prefix + ".MapRotationInverted", p.MapRotationKey);
                Assert.AreNotEqual(p.FlashKey, p.MapRotationKey); Assert.AreNotEqual(p.ShakeKey, p.MapRotationKey);
                p.SetMapRotationInverted(true); p.Save();
                var again = new EffectPreferences(defaults, prefix);
                Assert.IsTrue(again.MapRotationInverted, "저장돼 다음 실행에서도 켜져 있다");
                Assert.AreEqual(.6f, again.Flash, 1e-6f); Assert.AreEqual(.4f, again.Shake, 1e-6f);
                again.SetMapRotationInverted(false); again.Save();
                Assert.IsFalse(new EffectPreferences(defaults, prefix).MapRotationInverted);
                // 세기를 바꾸는 저장이 회전 설정을 지우지 않는다
                p.SetMapRotationInverted(true); p.Set(.1f, .2f); p.Save();
                var third = new EffectPreferences(defaults, prefix);
                Assert.IsTrue(third.MapRotationInverted); Assert.AreEqual(.1f, third.Flash, 1e-6f); Assert.AreEqual(.2f, third.Shake, 1e-6f);
            }
            finally { PlayerPrefs.DeleteKey(p.FlashKey); PlayerPrefs.DeleteKey(p.ShakeKey); PlayerPrefs.DeleteKey(p.MapRotationKey); PlayerPrefs.Save(); }
        }
    }
}
