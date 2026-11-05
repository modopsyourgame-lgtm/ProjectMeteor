using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>9차 5단계: 마이그레이션 43(미사일 발사대의 새 필드 3개 - 연사 간격 · 직사 범위 · 얹은 미사일 위치)과 저장된 에셋의 새 필드.</summary>
    public sealed class Phase9LauncherMigrationTests
    {
        [Test]
        public void TheNewFields_HaveTheSpecifiedDefaults_AndTheDamageRateStaysAt120()
        {
            var c = new MissileLauncherConfig();
            Assert.AreEqual(.5f, c.salvoIntervalSeconds); Assert.AreEqual(300f, c.groundDirectRange); Assert.AreEqual(.25f, c.mountForwardOffset);
            Assert.AreEqual(2.5f, c.reloadSeconds); Assert.AreEqual(300f, c.damage); Assert.AreEqual(200f, c.groundLoftMinDistance);
            Assert.AreEqual(120f, c.damage / c.reloadSeconds, "연사 4발 뒤 2.5초마다 한 발 = 초당 피해 120 (8차와 같다)");
            Assert.Less(c.groundLoftMinDistance, c.groundDirectRange, "호 비행 하한(200m)은 직사 범위(300m) 안쪽이다 (200~300m 띠는 레이더가 있을 때만 호 비행)");
        }

        [Test]
        public void Step43_ChangesNoValue_KeepsTheUsersLauncherSettings_AndIsIdempotent()
        {
            GameConfig c = GameConfig.CreateDefault();
            try
            {
                c.schemaVersion = 42;
                MissileLauncherConfig m = c.missileLauncher;
                m.reloadSeconds = 4f; m.damage = 150f; m.range = 900f; m.groundLoftMinDistance = 120f;
                m.salvoIntervalSeconds = .1f; m.groundDirectRange = 90f; m.mountForwardOffset = 0f;   // 사용자가 고친 값(새 필드 포함)은 그대로 남는다
                Assert.GreaterOrEqual(GameConfigMigrations.LatestVersion, 43);
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 42, GameConfigMigrations.Apply(c), "42 에서 최신까지");
                Assert.AreEqual(GameConfigMigrations.LatestVersion, c.schemaVersion);
                Assert.AreEqual(4f, c.missileLauncher.reloadSeconds); Assert.AreEqual(150f, c.missileLauncher.damage); Assert.AreEqual(900f, c.missileLauncher.range);
                Assert.AreEqual(120f, c.missileLauncher.groundLoftMinDistance);
                Assert.AreEqual(.1f, c.missileLauncher.salvoIntervalSeconds); Assert.AreEqual(90f, c.missileLauncher.groundDirectRange); Assert.AreEqual(0f, c.missileLauncher.mountForwardOffset);
                string once = JsonUtility.ToJson(c);
                Assert.AreEqual(0, GameConfigMigrations.Apply(c)); Assert.AreEqual(once, JsonUtility.ToJson(c), "두 번째 적용은 아무것도 바꾸지 않는다");
            }
            finally { Object.DestroyImmediate(c); }
        }

        [Test]
        public void Step43_CreatesTheLauncherGroupWithTheDefaults_WhenItIsMissing()
        {
            GameConfig c = GameConfig.CreateDefault();
            try
            {
                c.schemaVersion = 42; c.missileLauncher = null;
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 42, GameConfigMigrations.Apply(c));
                Assert.IsNotNull(c.missileLauncher);
                Assert.AreEqual(.5f, c.missileLauncher.salvoIntervalSeconds); Assert.AreEqual(300f, c.missileLauncher.groundDirectRange); Assert.AreEqual(.25f, c.missileLauncher.mountForwardOffset);
                Assert.AreEqual(2.5f, c.missileLauncher.reloadSeconds);
            }
            finally { Object.DestroyImmediate(c); }
        }

        [Test]
        public void TheSavedAsset_CarriesTheNewFields_AtTheirDefaults()
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/Settings/GameConfig.asset");
            Assert.IsNotNull(asset);
            Assert.GreaterOrEqual(asset.schemaVersion, 43);
            Assert.AreEqual(.5f, asset.missileLauncher.salvoIntervalSeconds); Assert.AreEqual(300f, asset.missileLauncher.groundDirectRange); Assert.AreEqual(.25f, asset.missileLauncher.mountForwardOffset);
            string yaml = System.IO.File.ReadAllText("Assets/Settings/GameConfig.asset");
            StringAssert.Contains("salvoIntervalSeconds: 0.5", yaml, "새 키가 에셋 파일에 직렬화돼 있다 (-Mode build 가 저장한다)");
            StringAssert.Contains("groundDirectRange: 300", yaml); StringAssert.Contains("mountForwardOffset: 0.25", yaml);
        }
    }
}
