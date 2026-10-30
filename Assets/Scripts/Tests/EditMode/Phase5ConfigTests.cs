using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 5차 작업이 GameConfig 에 더한 그룹과 마이그레이션 (단계마다 한 항목: 1단계 = 23). 새 그룹은 "비어 있으면 코드 기본값을 넣는" 항목이라
    /// 사용자가 고친 값은 건드리지 않고, 이미 모두 있는 설정에서는 아무것도 바꾸지 않는다.
    /// </summary>
    public class Phase5ConfigTests
    {
        [Test]
        public void Migration24_PreservesLegacyAndCustomTierFields_AndIsIdempotent()
        {
            var c = GameConfig.CreateDefault();
            try
            {
                c.schemaVersion = 23;
                c.energy.outputByLevel[0] = 17;
                c.energy.outputByTier[0] = 31;
                c.energy.upgradeCostRatios[0] = .7f;
                c.energy.levelGlow[0] = .4f;
                c.energy.tierMaxLevel = 2;
                c.build.extractorTier2Cost = 249;
                c.wire.extractorCapacity = 4;
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 23, GameConfigMigrations.Apply(c));
                Assert.AreEqual(17, c.energy.outputByLevel[0]);
                Assert.AreEqual(31, c.energy.outputByTier[0]);
                Assert.AreEqual(.7f, c.energy.upgradeCostRatios[0]);
                Assert.AreEqual(.4f, c.energy.levelGlow[0]);
                Assert.AreEqual(2, c.energy.tierMaxLevel);
                Assert.AreEqual(249, c.build.extractorTier2Cost);
                Assert.AreEqual(4, c.wire.extractorCapacity);
                string once = JsonUtility.ToJson(c);
                Assert.AreEqual(0, GameConfigMigrations.Apply(c));
                Assert.AreEqual(once, JsonUtility.ToJson(c));
            }
            finally { Object.DestroyImmediate(c); }
        }
        const string AssetPath = "Assets/Settings/GameConfig.asset";

        [Test]
        public void Migration23_AddsDevToolsAndDemolish_WhenMissing()
        {
            GameConfig c = ScriptableObject.CreateInstance<GameConfig>();
            try
            {
                c.schemaVersion = 22;
                c.devTools = null;
                c.demolish = null;
                int applied = GameConfigMigrations.Apply(c);
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 22, applied, "22 -> 최신: 23단계부터 마지막 단계까지");
                Assert.IsNotNull(c.devTools);
                Assert.IsNotNull(c.demolish);
                Assert.AreEqual(JsonUtility.ToJson(new DevToolsConfig()), JsonUtility.ToJson(c.devTools));
                Assert.AreEqual(JsonUtility.ToJson(new DemolishConfig()), JsonUtility.ToJson(c.demolish));
                Assert.AreEqual(0, GameConfigMigrations.Apply(c), "다시 적용하지 않는다");
            }
            finally { Object.DestroyImmediate(c); }
        }

        [Test]
        public void Migration23_KeepsCustomValues()
        {
            GameConfig c = ScriptableObject.CreateInstance<GameConfig>();
            try
            {
                c.schemaVersion = 22;
                c.devTools.enabled = false;
                c.devTools.timeMultipliers = new[] { 1, 3 };
                c.devTools.maxStepsPerFrame = 7;
                c.demolish.holdSeconds = 2.5f;
                c.demolish.refundRatio = 0.8f;
                c.demolish.upgradeRefundRatio = 0.25f;
                GameConfigMigrations.Apply(c);
                Assert.IsFalse(c.devTools.enabled);
                CollectionAssert.AreEqual(new[] { 1, 3 }, c.devTools.timeMultipliers);
                Assert.AreEqual(7, c.devTools.maxStepsPerFrame);
                Assert.AreEqual(2.5f, c.demolish.holdSeconds);
                Assert.AreEqual(0.8f, c.demolish.refundRatio);
                Assert.AreEqual(0.25f, c.demolish.upgradeRefundRatio);
            }
            finally { Object.DestroyImmediate(c); }
        }

        [Test]
        public void TheAssetFile_StoresDevToolsAndDemolish_WithDefaults()
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameConfig>(AssetPath);
            Assert.IsNotNull(asset);
            Assert.GreaterOrEqual(asset.schemaVersion, 23, "5차 1단계 이후의 에셋 (-Mode build 로 다시 저장)");
            Assert.IsNotNull(asset.devTools);
            Assert.IsNotNull(asset.demolish);
            Assert.AreEqual(JsonUtility.ToJson(new DevToolsConfig()), JsonUtility.ToJson(asset.devTools), "에셋의 개발 도구 설정 = 코드 기본값");
            Assert.AreEqual(JsonUtility.ToJson(new DemolishConfig()), JsonUtility.ToJson(asset.demolish), "에셋의 철거 설정 = 코드 기본값");

            string yaml = System.IO.File.ReadAllText(System.IO.Path.Combine(Application.dataPath, "Settings/GameConfig.asset")).Replace("\r\n", "\n");
            StringAssert.Contains("\n  devTools:\n", yaml, "에셋 파일에 개발 도구 그룹이 직렬화돼 있다");
            StringAssert.Contains("\n  demolish:\n", yaml, "에셋 파일에 철거 그룹이 직렬화돼 있다");
            StringAssert.Contains("holdSeconds: 1\n", yaml);
        }

        [Test]
        public void CodeDefaults_MatchTheSpec()
        {
            var dev = new DevToolsConfig();
            CollectionAssert.AreEqual(new[] { 1, 2, 4, 8, 16, 32, 64 }, dev.timeMultipliers, "명세: 1 -> 2 -> 4 -> 8 -> 16 -> 32 -> 64배");
            Assert.IsTrue(dev.enabled);
            Assert.AreEqual(1f / 60f, dev.maxSubstepSeconds, 1e-7f);
            Assert.AreEqual(128, dev.maxStepsPerFrame);

            var demolish = new DemolishConfig();
            Assert.AreEqual(1f, demolish.holdSeconds, "명세: X 를 1초 길게 누르면 철거");
            Assert.AreEqual(1f, demolish.refundRatio, "명세: 설치비 100% 회수");
            Assert.AreEqual(0.5f, demolish.upgradeRefundRatio, "명세: 업그레이드에 쓴 비용 50% 회수");
        }
    }
}
