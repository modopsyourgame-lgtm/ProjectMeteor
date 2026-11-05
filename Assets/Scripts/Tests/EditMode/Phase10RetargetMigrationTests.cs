using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>10차 1단계: 마이그레이션 45(미사일 발사대 표적 재탐색 간격 - 새 필드 둘)와 저장된 에셋의 새 필드.</summary>
    public sealed class Phase10RetargetMigrationTests
    {
        [Test]
        public void Step45_ChangesNoValue_KeepsTheUsersLauncherSettings_AndIsIdempotent()
        {
            GameConfig c = GameConfig.CreateDefault();
            try
            {
                c.schemaVersion = 44;
                c.missileLauncher.retargetMinCandidates = 12; c.missileLauncher.retargetIntervalSeconds = .35f;   // 사용자가 고친 값은 그대로 남는다
                c.missileLauncher.range = 1234f; c.missileLauncher.groundDirectRange = 280f;
                Assert.GreaterOrEqual(GameConfigMigrations.LatestVersion, 45);
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 44, GameConfigMigrations.Apply(c), "44 에서 최신까지");
                Assert.AreEqual(GameConfigMigrations.LatestVersion, c.schemaVersion);
                Assert.AreEqual(12, c.missileLauncher.retargetMinCandidates); Assert.AreEqual(.35f, c.missileLauncher.retargetIntervalSeconds);
                Assert.AreEqual(1234f, c.missileLauncher.range); Assert.AreEqual(280f, c.missileLauncher.groundDirectRange);
                string once = JsonUtility.ToJson(c);
                Assert.AreEqual(0, GameConfigMigrations.Apply(c)); Assert.AreEqual(once, JsonUtility.ToJson(c), "두 번째 적용은 아무것도 바꾸지 않는다");
            }
            finally { Object.DestroyImmediate(c); }
        }

        [Test]
        public void Step45_CreatesTheLauncherGroupWithTheSpecifiedDefaults_WhenItIsMissing()
        {
            GameConfig c = GameConfig.CreateDefault();
            try
            {
                c.schemaVersion = 44; c.missileLauncher = null;
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 44, GameConfigMigrations.Apply(c));
                Assert.IsNotNull(c.missileLauncher);
                Assert.AreEqual(64, c.missileLauncher.retargetMinCandidates); Assert.AreEqual(.2f, c.missileLauncher.retargetIntervalSeconds);
                Assert.AreEqual(1500f, c.missileLauncher.range, "나머지 필드는 코드 기본값");
            }
            finally { Object.DestroyImmediate(c); }
        }

        [Test]
        public void TheSavedAsset_CarriesTheNewFields_AtTheirDefaults()
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/Settings/GameConfig.asset");
            Assert.IsNotNull(asset);
            Assert.GreaterOrEqual(asset.schemaVersion, 45);
            Assert.AreEqual(64, asset.missileLauncher.retargetMinCandidates); Assert.AreEqual(.2f, asset.missileLauncher.retargetIntervalSeconds);
            string yaml = System.IO.File.ReadAllText("Assets/Settings/GameConfig.asset");
            StringAssert.Contains("retargetMinCandidates: 64", yaml, "새 키가 에셋 파일에 직렬화돼 있다 (-Mode build 가 저장한다)");
            StringAssert.Contains("retargetIntervalSeconds: 0.2", yaml);
        }
    }
}
