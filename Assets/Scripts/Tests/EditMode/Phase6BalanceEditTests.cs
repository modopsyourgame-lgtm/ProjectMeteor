using System;
using System.Collections.Generic;
using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    public sealed class Phase6BalanceEditTests
    {
        sealed class Price
        {
            public readonly string Group, TotalField, WoodField;
            public readonly int OldTotal, OldWood, Wood, Ore;
            public Price(string group, string total, string wood, int oldTotal, int oldWood, int newWood, int newOre)
            { Group = group; TotalField = total; WoodField = wood; OldTotal = oldTotal; OldWood = oldWood; Wood = newWood; Ore = newOre; }
        }
        // Independent measured-price table: do not derive the expected values from production scaling code.
        static readonly Price[] Prices =
        {
            new Price("build","extractorCost","extractorWood",60,20,217,434),
            new Price("build","extractorTier2Cost","extractorTier2Wood",240,80,868,1736),
            new Price("build","extractorTier3Cost","extractorTier3Wood",720,240,2604,5208),
            new Price("build","turretCost","turretWood",80,20,217,651),
            new Price("build","missileLauncherCost","missileLauncherWood",120,20,217,1085),
            new Price("build","laserCost","laserWood",100,10,109,976),
            new Price("build","shieldGeneratorCost","shieldGeneratorWood",150,30,326,1302),
            new Price("build","radarCost","radarWood",90,30,326,651),
            new Price("build","pylonCost","pylonWood",70,50,543,217),
            new Price("build","launchPadCost","launchPadWood",100,60,651,434),
            new Price("build","transmitterCost","transmitterWood",200,40,434,1736),
            new Price("build","receiverCost","receiverWood",200,40,434,1736),
            new Price("build","wirePoleMk1Cost","wirePoleMk1Wood",20,15,163,54),
            new Price("build","wirePoleMk2Cost","wirePoleMk2Wood",40,30,326,108),
            new Price("build","wirePoleMk3Cost","wirePoleMk3Wood",70,50,543,217),
            new Price("nuke","buildCost","buildWood",600,100,1085,5425),
            new Price("spaceship","buildCost","buildWood",250,100,1085,1628),
            new Price("headquarters","repairReferenceCost","repairReferenceWood",200,100,1085,1085),
            new Price("economy","startingResources","startingWood",400,150,250,434)
        };
        public static IEnumerable<int> PriceIndices { get { for (int i = 0; i < Prices.Length; i++) yield return i; } }
        static object Group(GameConfig config, Price price) => typeof(GameConfig).GetField(price.Group).GetValue(config);
        static int Read(object group, string field) => (int)group.GetType().GetField(field).GetValue(group);
        static void Write(object group, string field, int value) => group.GetType().GetField(field).SetValue(group, value);

        [Test]
        public void DefaultPricesMatchTheIndependentMeasuredTable_AndTheStarterIsOneExtractorAndThreeIndividualWires()
        {
            GameConfig config = GameConfig.CreateDefault();
            try
            {
                foreach (Price price in Prices)
                {
                    object group = Group(config, price);
                    Assert.AreEqual(price.Wood + price.Ore, Read(group, price.TotalField), price.Group + "." + price.TotalField);
                    Assert.AreEqual(price.Wood, Read(group, price.WoodField), price.Group + "." + price.WoodField);
                }
                Assert.AreEqual(2170, config.nuke.warheadCost); Assert.AreEqual(217, config.wire.costScaleTwentieths);
                Assert.AreEqual(new ResourceCost(250, 434), ResourceCost.FromTotal(config.economy.startingResources, config.economy.startingWood));
                Assert.AreEqual(11, WireMath.Cost(25, 25, 217));
                Assert.AreEqual(217 + 3 * 11, config.economy.startingWood);
                Assert.AreEqual(976, config.build.laserCost - config.build.laserWood, "ceil total minus ceil wood is not a second independent ceil of old ore");
            }
            finally { Object.DestroyImmediate(config); }
        }

        [TestCaseSource(nameof(PriceIndices))]
        public void Migration34ChangesOnlyTheEntireOldPricePair_AndPreservesEitherCustomComponentAndExplicitZero(int index)
        {
            Price price = Prices[index];
            for (int mode = 0; mode < 5; mode++)
            {
                GameConfig config = GameConfig.CreateDefault();
                try
                {
                    config.schemaVersion = 33;
                    object group = Group(config, price);
                    int total = mode == 3 ? 0 : price.OldTotal + (mode == 1 ? 1 : 0);
                    int wood = mode == 3 || mode == 4 ? 0 : price.OldWood + (mode == 2 ? 1 : 0);
                    Write(group, price.TotalField, total); Write(group, price.WoodField, wood);
                    config.map.compassRearSeamDegrees = 0; config.inventory.storageSlots = 0;
                    Assert.AreEqual(GameConfigMigrations.LatestVersion - 33, GameConfigMigrations.Apply(config)); Assert.AreEqual(GameConfigMigrations.LatestVersion, config.schemaVersion);
                    Assert.AreSame(group, Group(config, price));
                    Assert.AreEqual(mode == 0 ? price.Wood + price.Ore : total, Read(group, price.TotalField), price.TotalField + " mode" + mode);
                    Assert.AreEqual(mode == 0 ? price.Wood : wood, Read(group, price.WoodField), price.WoodField + " mode" + mode);
                    Assert.AreEqual(0, config.map.compassRearSeamDegrees); Assert.AreEqual(0, config.inventory.storageSlots);
                    string once = JsonUtility.ToJson(config); Assert.AreEqual(0, GameConfigMigrations.Apply(config));
                    Assert.AreEqual(once, JsonUtility.ToJson(config));
                }
                finally { Object.DestroyImmediate(config); }
            }
        }

        [TestCase(0d, 0)] [TestCase(25d, 11)] [TestCase(25.0001d, 22)]
        [TestCase(50d, 22)] [TestCase(75d, 33)] [TestCase(100d, 44)] [TestCase(300d, 131)]
        public void WirePricesScaleTheAlreadyRoundedOriginalUnitsExactly(double length, int expected)
        {
            Assert.AreEqual(expected, WireMath.Cost(length, 25, 217));
            Assert.AreEqual(WireMath.Cost(length, 25), WireMath.Cost(length, 25, 20));
            Assert.AreEqual(0, WireMath.Cost(length, 25, 0)); Assert.AreEqual(0, WireMath.Cost(length, 25, -1));
        }
        [Test]
        public void WireScalingSaturatesWithoutOverflow_AndCustomMetersAndExplicitScaleAreNotRepriced()
        {
            Assert.AreEqual(int.MaxValue, WireMath.Cost(double.MaxValue, 25, int.MaxValue));
            Assert.AreEqual(0, WireMath.Cost(double.MaxValue, 25, int.MinValue));
            foreach (int scale in new[] { 217, 0, 31 })
            {
                GameConfig config = GameConfig.CreateDefault();
                try
                {
                    config.schemaVersion = 33; config.wire.metersPerCost = 17; config.wire.costScaleTwentieths = scale;
                    GameConfigMigrations.Apply(config);
                    Assert.AreEqual(17, config.wire.metersPerCost); Assert.AreEqual(scale == 217 ? 20 : scale, config.wire.costScaleTwentieths);
                }
                finally { Object.DestroyImmediate(config); }
            }
        }

        [Test]
        public void EverySingleDefaultPaymentFitsThirtySevenRealResourceSlots_AndTheQ500Q501BoundaryIsAtomic()
        {
            int maximum = 0;
            foreach (Price price in Prices)
            {
                int needed = (price.Wood + 499) / 500 + (price.Ore + 499) / 500;
                Assert.LessOrEqual(needed, 37, price.TotalField); maximum = Math.Max(maximum, needed);
                var state = new InventoryState(new InventoryConfig());
                Assert.IsTrue(state.TryAdd(new ResourceCost(price.Wood, price.Ore)), price.TotalField);
                Assert.IsTrue(state.TryTake(new ResourceCost(price.Wood, price.Ore))); Assert.AreEqual(ResourceCost.Zero, state.Balance);
                Assert.AreEqual(30, state.StorageCount); Assert.AreEqual(9, state.HotbarCount);
            }
            Assert.AreEqual(17, maximum);
            var accepted = new InventoryState(new InventoryConfig()); Assert.IsTrue(accepted.TryAdd(new ResourceCost(6000, 12000)));
            var refused = new InventoryState(new InventoryConfig()); int version = refused.Version;
            Assert.IsFalse(refused.TryAdd(new ResourceCost(6012, 12024)));
            Assert.AreEqual(ResourceCost.Zero, refused.Balance); Assert.AreEqual(version, refused.Version);
        }

        [Test]
        public void DefaultEventIntervalsAndCountsHaveTheSpecifiedUniformDistributionWithAFixedSeed()
        {
            var config = new WaveConfig(); var random = new System.Random(20261102);
            const int samples = 12000; double firstSum = 0, nextSum = 0; var firstBins = new int[6]; var nextBins = new int[6]; var counts = new int[3];
            for (int i = 0; i < samples; i++)
            {
                double first = config.PickDelay(random, true), next = config.PickDelay(random, false);
                Assert.That(first, Is.InRange(600d, 1200d)); Assert.That(next, Is.InRange(600d, 1200d));
                firstSum += first; nextSum += next; firstBins[Math.Min(5, (int)((first - 600) / 100))]++; nextBins[Math.Min(5, (int)((next - 600) / 100))]++;
                int count = config.CountForEvent(random, i + 1); Assert.That(count, Is.InRange(1, 3)); counts[count - 1]++;
            }
            Metric.Log("[P6EVENTDISTRIBUTION] seed=20261102 samples=" + samples
                + " firstMean=" + (firstSum / samples).ToString("F6",System.Globalization.CultureInfo.InvariantCulture)
                + " nextMean=" + (nextSum / samples).ToString("F6",System.Globalization.CultureInfo.InvariantCulture)
                + " firstBins=" + string.Join("/",firstBins) + " nextBins=" + string.Join("/",nextBins) + " counts=" + string.Join("/",counts));
            Assert.AreEqual(900, firstSum / samples, 6); Assert.AreEqual(900, nextSum / samples, 6);
            foreach (int bin in firstBins) Assert.That(bin, Is.InRange(1700, 2300));
            foreach (int bin in nextBins) Assert.That(bin, Is.InRange(1700, 2300));
            foreach (int count in counts) Assert.That(count, Is.InRange(3600, 4400));
        }
        [Test]
        public void EventRangesSortAndPreserveZeroFirstDelay_WhileInvalidRepeatsFallBackWithoutChangingTheSavedFields()
        {
            var random = new System.Random(42);
            var first = new WaveConfig { firstEventDelayMin = 0, firstEventDelayMax = 0 };
            Assert.AreEqual(0, first.PickDelay(random, true));
            first.firstEventDelayMin = 200; first.firstEventDelayMax = 100;
            for (int i = 0; i < 100; i++) Assert.That(first.PickDelay(random, true), Is.InRange(100d, 200d));
            foreach (float invalid in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
            {
                var repeat = new WaveConfig { eventIntervalMin = invalid, eventIntervalMax = invalid };
                string before = JsonUtility.ToJson(repeat);
                for (int i = 0; i < 100; i++) Assert.That(repeat.PickDelay(random, false), Is.InRange(600d, 1200d));
                Assert.AreEqual(before, JsonUtility.ToJson(repeat));
            }
            var growth = new WaveConfig { eventMeteorMin = 3, eventMeteorMax = 3, eventMeteorGrowth = 2, eventMeteorCap = 10 };
            int[] events = { 1, 2, 4, 5, 99 }, expected = { 3, 5, 9, 10, 10 };
            for (int i = 0; i < events.Length; i++) Assert.AreEqual(expected[i], growth.CountForEvent(random, events[i]));
            growth.eventMeteorGrowth = int.MaxValue; growth.eventMeteorCap = 3;
            Assert.AreEqual(3, growth.CountForEvent(random, int.MaxValue));
        }

        [Test]
        public void MeteorWeightsUseGameAgeAndRetainDisabledSpeciesWithoutFallingBackFromAnEligibleStationarySpecies()
        {
            MeteorConfig[] meteor = MeteorConfig.CreateDefaults();
            // 7차 5단계: 중형은 600초(10분), 대형은 1500초(25분)부터 후보다 - 시작 시점(0초)에는 소형만 가중치가 있다 (예전 기대값 {6, 3, 1}). 2700초 이후는 그대로.
            double[] first = { 6, 0, 0 }, middle = { 4.5, 3, 2 }, late = { 3, 3, 3 };
            for (int i = 0; i < meteor.Length; i++)
            {
                Assert.AreEqual(first[i], meteor[i].EventWeight(0, 5400));
                Assert.AreEqual(middle[i], meteor[i].EventWeight(2700, 5400));
                Assert.AreEqual(late[i], meteor[i].EventWeight(5400, 5400));
                Assert.AreEqual(late[i], meteor[i].EventWeight(10800, 5400));
            }
            meteor[1].minimumGameSeconds = 10; meteor[1].fallSpeed = 0;
            Assert.AreEqual(0, meteor[1].EventWeight(9.999, 5400)); Assert.AreEqual(3, meteor[1].EventWeight(10, 5400));
            meteor[0].spawnWeight = 0; meteor[2].spawnWeight = 0;
            Assert.AreEqual(0, meteor[0].EventWeight(10000, 5400)); Assert.AreEqual(0, meteor[2].EventWeight(10000, 5400));
            Assert.Greater(meteor[1].EventWeight(10000, 5400), 0, "zero fall speed must not erase an otherwise eligible species from selection or ETA");
        }

        [Test]
        public void Migration34PreservesCustomEventRulesWeightsAndShieldRadius_AndConvertsOnlyTheirLegacyDefaults()
        {
            GameConfig config = GameConfig.CreateDefault();
            try
            {
                config.schemaVersion = 33; config.shield.radius = 30; config.nuke.warheadCost = 200;
                config.wave.firstWaveDelay = 17; config.wave.waveInterval = 31;
                config.wave.baseMeteorCount = 4; config.wave.meteorCountGrowth = 2; config.wave.maxMeteorCount = 19;
                config.meteors[1].firstWave = 5; config.meteors[0].spawnWeight = 9;
                // This fixture represents a legacy asset without the new multiplier field.
                // 7차 5단계: 옛 에셋에는 크기별 첫 등장 시간도 없었다(0) - 새 기본값(600 · 1500)이 든 새 설정을 옛 에셋 모양으로 되돌린다.
                foreach (MeteorConfig meteor in config.meteors) { meteor.lateWeightMultiplier = -1f; meteor.minimumGameSeconds = 0; }
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 33, GameConfigMigrations.Apply(config));
                Assert.AreEqual(80, config.shield.radius); Assert.AreEqual(2170, config.nuke.warheadCost);
                Assert.AreEqual(17, config.wave.firstEventDelayMin); Assert.AreEqual(17, config.wave.firstEventDelayMax);
                Assert.AreEqual(31, config.wave.eventIntervalMin); Assert.AreEqual(31, config.wave.eventIntervalMax);
                Assert.AreEqual(4, config.wave.eventMeteorMin); Assert.AreEqual(4, config.wave.eventMeteorMax);
                Assert.AreEqual(2, config.wave.eventMeteorGrowth); Assert.AreEqual(19, config.wave.eventMeteorCap);
                Assert.AreEqual(141, config.meteors[1].minimumGameSeconds);
                Assert.AreEqual(1, config.meteors[0].lateWeightMultiplier); Assert.AreEqual(1, config.meteors[2].lateWeightMultiplier);
                config.schemaVersion = 33; config.shield.radius = 0; config.nuke.warheadCost = 0;
                config.wave.firstEventDelayMin = 0; config.wave.firstEventDelayMax = 0;
                config.wave.eventMeteorMin = 7; config.wave.eventMeteorMax = 9; config.wave.eventMeteorGrowth = 0; config.wave.eventMeteorCap = 10;
                config.meteors[1].minimumGameSeconds = 123; config.meteors[0].lateWeightMultiplier = 0;
                GameConfigMigrations.Apply(config);
                Assert.AreEqual(0, config.shield.radius); Assert.AreEqual(0, config.nuke.warheadCost);
                Assert.AreEqual(0, config.wave.firstEventDelayMin); Assert.AreEqual(0, config.wave.firstEventDelayMax);
                Assert.AreEqual(7, config.wave.eventMeteorMin); Assert.AreEqual(9, config.wave.eventMeteorMax);
                Assert.AreEqual(123, config.meteors[1].minimumGameSeconds); Assert.AreEqual(0, config.meteors[0].lateWeightMultiplier);
                string once = JsonUtility.ToJson(config); Assert.AreEqual(0, GameConfigMigrations.Apply(config)); Assert.AreEqual(once, JsonUtility.ToJson(config));
            }
            finally { Object.DestroyImmediate(config); }
        }
        [TestCase(12,24,131,260)] // T1 level2 old actual upgrade payment
        [TestCase(48,96,521,1042)] // T2 level2
        [TestCase(144,288,1563,3125)] // T3 level2
        [TestCase(20,40,217,434)]
        [TestCase(80,160,868,1736)]
        [TestCase(240,480,2604,5208)]
        [TestCase(1,1,11,11)] // HQ one-HP old repair payment, not new reference basis *.0005
        [TestCase(7,20,76,217)] // turret100/150 HP loss old actual repair
        public void DerivedPaymentsScaleTheOldActualPairOnce_WithIndependentRationalGoldens(int oldWood,int oldOre,int wood,int ore)
        {
            ResourceCost payment = PriceScaleMath.Scale(new ResourceCost(oldWood,oldOre),217);
            Assert.AreEqual(new ResourceCost(wood,ore),payment);
            Assert.AreEqual(wood+ore,payment.Total);
        }
    }
}
