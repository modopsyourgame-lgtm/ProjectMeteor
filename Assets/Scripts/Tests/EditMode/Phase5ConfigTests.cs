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
        public void AssetStoresCurrentResourcePricesAndEventIntervals_WithLegacyFiveMinuteFieldPreserved()
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameConfig>(AssetPath);
            Assert.AreEqual(300, asset.wave.waveInterval);
            Assert.AreEqual(684, asset.economy.startingResources);
            Assert.AreEqual(600, asset.wave.firstEventDelayMin); Assert.AreEqual(1200, asset.wave.firstEventDelayMax);
            Assert.AreEqual(600, asset.wave.eventIntervalMin); Assert.AreEqual(1200, asset.wave.eventIntervalMax);
            Assert.AreEqual(250, asset.economy.startingWood);
            string yaml = System.IO.File.ReadAllText(AssetPath).Replace("\r\n", "\n");
            StringAssert.Contains("startingWood: 250\n", yaml);
            StringAssert.Contains("buildWood: 1085\n", yaml);
            StringAssert.Contains("extractorTier3Wood: 2604\n", yaml);
            Assert.AreEqual(JsonUtility.ToJson(new EconomyConfig()), JsonUtility.ToJson(asset.economy));
        }
        [TestCase(false)]
        [TestCase(true)]
        public void Migration25_ChangesOnlyOldWaveInterval_AndPreservesResourceSplit(bool custom)
        {
            var c = GameConfig.CreateDefault();
            try
            {
                c.schemaVersion = 24;
                c.wave.waveInterval = custom ? 177 : 40;
                c.economy.startingResources = 400; // Explicit pre-inventory legacy balance, independent of current constructor.
                c.economy.startingWood = 123;
                c.build.extractorWood = 17;
                c.build.extractorTier2Wood = 68;
                c.build.extractorTier3Wood = 204;
                c.nuke.buildWood = 91;
                c.spaceship.buildWood = 81;
                GameConfigMigrations.Apply(c);
                Assert.AreEqual(custom ? 177 : 300, c.wave.waveInterval);
                Assert.AreEqual(123, c.economy.startingWood);
                Assert.AreEqual(17, c.build.extractorWood);
                Assert.AreEqual(68, c.build.extractorTier2Wood);
                Assert.AreEqual(204, c.build.extractorTier3Wood);
                Assert.AreEqual(91, c.nuke.buildWood);
                Assert.AreEqual(81, c.spaceship.buildWood);
                Assert.AreEqual(400, c.economy.startingResources);
                Assert.AreEqual(0, GameConfigMigrations.Apply(c));
            }
            finally { Object.DestroyImmediate(c); }
        }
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
        public void Migration27_AddsHealthAndHeadquarters_AndPreservesCustomizedValues()
        {
            GameConfig c = ScriptableObject.CreateInstance<GameConfig>();
            try
            {
                c.schemaVersion = 26; c.health = null; c.headquarters = null;
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 26, GameConfigMigrations.Apply(c));
                Assert.AreEqual(JsonUtility.ToJson(new BuildingHealthConfig()), JsonUtility.ToJson(c.health));
                Assert.AreEqual(JsonUtility.ToJson(new HeadquartersConfig()), JsonUtility.ToJson(c.headquarters));
                c.schemaVersion = 26;
                c.health.hitPointsByKind = new[] { 19f, 27f };
                c.health.playerHitPoints = 77; c.health.repairRatio = .7f;
                c.health.respawnSeconds = 12; c.health.deathResourceLossRatio = .1f;
                c.headquarters.production = 33; c.headquarters.repairReferenceCost = 500; c.headquarters.repairReferenceWood = 120;
                c.wire.hqCapacity = 4; c.build.footprint.headquarters = 6;
                string health = JsonUtility.ToJson(c.health), hq = JsonUtility.ToJson(c.headquarters);
                GameConfigMigrations.Apply(c);
                Assert.AreEqual(health, JsonUtility.ToJson(c.health));
                Assert.AreEqual(hq, JsonUtility.ToJson(c.headquarters));
                Assert.AreEqual(4, c.wire.hqCapacity); Assert.AreEqual(6, c.build.footprint.headquarters);
                Assert.AreEqual(0, GameConfigMigrations.Apply(c));
            }
            finally { Object.DestroyImmediate(c); }
        }

        [Test]
        public void HealthAsset_StoresTheNewGroupsAndSpecifiedHeadquartersDefaults()
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameConfig>(AssetPath);
            Assert.IsNotNull(asset); Assert.GreaterOrEqual(asset.schemaVersion, 27);
            Assert.AreEqual(JsonUtility.ToJson(new BuildingHealthConfig()), JsonUtility.ToJson(asset.health));
            Assert.AreEqual(JsonUtility.ToJson(new HeadquartersConfig()), JsonUtility.ToJson(asset.headquarters));
            Assert.AreEqual(17, asset.health.hitPointsByKind.Length);
            Assert.AreEqual(1000, asset.health.MaximumFor(BuildingKind.Headquarters));
            Assert.AreEqual(100, asset.health.playerHitPoints);
            Assert.AreEqual(5, asset.health.respawnSeconds);
            Assert.AreEqual(.2f, asset.health.deathResourceLossRatio);
            Assert.AreEqual(20, asset.headquarters.production);
            Assert.AreEqual(3, asset.wire.hqCapacity);
            Assert.AreEqual(5.7f, asset.build.footprint.headquarters);
        }

        [Test]
        public void Migration26_AddsResources_AndPreservesEveryCustomizedField()
        {
            GameConfig c = ScriptableObject.CreateInstance<GameConfig>();
            try
            {
                c.schemaVersion = 25;
                c.resources = null;
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 25, GameConfigMigrations.Apply(c));
                Assert.AreEqual(JsonUtility.ToJson(new ResourceConfig()), JsonUtility.ToJson(c.resources));
                c.schemaVersion = 25;
                c.resources.seed = 123;
                c.resources.viewRadius = 275;
                c.resources.treesPerHectare = 32;
                c.resources.orePerHectare = 12;
                c.resources.treeYield = 7;
                c.resources.treeRegrowSeconds = 19;
                string before = JsonUtility.ToJson(c.resources);
                GameConfigMigrations.Apply(c);
                Assert.AreEqual(before, JsonUtility.ToJson(c.resources));
                Assert.AreEqual(0, GameConfigMigrations.Apply(c));
            }
            finally { Object.DestroyImmediate(c); }
        }

        [Test]
        public void ResourceAsset_StoresTheGroupAndMatchesCodeDefaults()
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameConfig>(AssetPath);
            Assert.IsNotNull(asset);
            Assert.GreaterOrEqual(asset.schemaVersion, 26);
            Assert.AreEqual(JsonUtility.ToJson(new ResourceConfig()), JsonUtility.ToJson(asset.resources));
            string yaml = System.IO.File.ReadAllText(System.IO.Path.Combine(Application.dataPath, "Settings/GameConfig.asset"));
            StringAssert.Contains("  resources:", yaml);
            Assert.AreEqual(7, asset.resources.cellDepth);
            Assert.AreEqual(450, asset.resources.viewRadius);
            Assert.AreEqual(2, asset.resources.cellsPerFrame);
        }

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
