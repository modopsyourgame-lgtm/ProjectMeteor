using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>9차 6단계: 마이그레이션 44(우주선 중력 배율 · 고도 자동 유지 기본값 - 새 필드 둘)와 저장된 에셋의 새 필드.</summary>
    public sealed class Phase9FlightMigrationTests
    {
        [Test]
        public void Step44_ChangesNoValue_KeepsTheUsersShipSettings_AndIsIdempotent()
        {
            GameConfig c = GameConfig.CreateDefault();
            try
            {
                c.schemaVersion = 43;
                c.spaceship.gravityScale = .55f; c.spaceship.altitudeHoldDefaultOn = true;   // 사용자가 고친 값(새 필드 포함)은 그대로 남는다
                c.spaceship.maxHitPoints = 777f; c.spaceship.takeoffHeight = 9f;
                Assert.GreaterOrEqual(GameConfigMigrations.LatestVersion, 44);
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 43, GameConfigMigrations.Apply(c), "43 에서 최신까지");
                Assert.AreEqual(GameConfigMigrations.LatestVersion, c.schemaVersion);
                Assert.AreEqual(.55f, c.spaceship.gravityScale); Assert.IsTrue(c.spaceship.altitudeHoldDefaultOn);
                Assert.AreEqual(777f, c.spaceship.maxHitPoints); Assert.AreEqual(9f, c.spaceship.takeoffHeight);
                string once = JsonUtility.ToJson(c);
                Assert.AreEqual(0, GameConfigMigrations.Apply(c)); Assert.AreEqual(once, JsonUtility.ToJson(c), "두 번째 적용은 아무것도 바꾸지 않는다");
            }
            finally { Object.DestroyImmediate(c); }
        }

        [Test]
        public void Step44_CreatesTheShipGroupWithTheSpecifiedDefaults_WhenItIsMissing()
        {
            GameConfig c = GameConfig.CreateDefault();
            try
            {
                c.schemaVersion = 43; c.spaceship = null;
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 43, GameConfigMigrations.Apply(c));
                Assert.IsNotNull(c.spaceship);
                Assert.AreEqual(.7f, c.spaceship.gravityScale); Assert.IsFalse(c.spaceship.altitudeHoldDefaultOn);
                Assert.AreEqual(500f, c.spaceship.maxHitPoints, "나머지 필드는 코드 기본값");
            }
            finally { Object.DestroyImmediate(c); }
        }

        [Test]
        public void TheSavedAsset_CarriesTheNewFields_AtTheirDefaults()
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/Settings/GameConfig.asset");
            Assert.IsNotNull(asset);
            Assert.GreaterOrEqual(asset.schemaVersion, 44);
            Assert.AreEqual(.7f, asset.spaceship.gravityScale); Assert.IsFalse(asset.spaceship.altitudeHoldDefaultOn);
            string yaml = System.IO.File.ReadAllText("Assets/Settings/GameConfig.asset");
            StringAssert.Contains("gravityScale: 0.7", yaml, "새 키가 에셋 파일에 직렬화돼 있다 (-Mode build 가 저장한다)");
            StringAssert.Contains("altitudeHoldDefaultOn: 0", yaml);
        }
    }
}
