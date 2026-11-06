using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    public sealed class Phase6BalancePlayTests
    {
        IInputSource previousInput;
        float previousCapture, previousScale;
        int previousVsync, previousFps;
        bool saved;
        Phase6HarvestBot bot;
        GameManager gm;

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            bot?.Dispose(); bot = null;
            if (saved)
            {
                GameInput.Source = previousInput; Time.captureDeltaTime = previousCapture; Time.timeScale = previousScale;
                QualitySettings.vSyncCount = previousVsync; Application.targetFrameRate = previousFps;
            }
            yield return GameSceneDecor.UnloadGameScene();
        }

        [UnityTest, Timeout(1200000)]
        public IEnumerator DefaultGame_ActualNearestWantedResourceInputs_MeasureTheFirstSixHundredGameSeconds([ValueSource(typeof(GameSceneDecor), nameof(GameSceneDecor.Seeds))] int seed, [ValueSource(typeof(GameSceneDecor), nameof(GameSceneDecor.HarvestPolicies))] HarvestPolicy policy)
        {
#if UNITY_EDITOR
            previousInput = GameInput.Source; previousCapture = Time.captureDeltaTime; previousScale = Time.timeScale;
            previousVsync = QualitySettings.vSyncCount; previousFps = Application.targetFrameRate; saved = true;
            Time.timeScale = 1; Time.captureDeltaTime = 1f / 256;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            var input = new FakeInput(); GameInput.Source = input;
            GameSceneDecor.UseSeed(seed);   // 7차 4단계: 씨앗 0 = 에셋 그대로, 그 밖은 설정 복사본
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            gm = GameManager.Instance; Assert.IsNotNull(gm); GameInput.Source = input;
            gm.Dev.LockForAutomation();
            Assert.IsFalse(gm.Dev.Available); Assert.IsFalse(gm.Dev.FlightEnabled); Assert.IsFalse(gm.Dev.InfiniteResourcesEnabled);
            Assert.IsFalse(gm.Dev.TrySetFlight(true)); Assert.IsFalse(gm.Dev.TrySetInfiniteResources(true));
            Assert.AreEqual(46, gm.Config.schemaVersion, "new default remeasurement; historical pre-price R2 CSV and source remain archived");
            Assert.AreEqual(new ResourceCost(250, 434), gm.Wallet.Balance);
            Assert.AreEqual(new ResourceCost(217, 651), gm.Buildings.CostOf(BuildingKind.Turret));
            Assert.AreEqual(30, gm.Inventory.StorageCount); Assert.AreEqual(9, gm.Inventory.HotbarCount);
            Assert.AreEqual(500, gm.Inventory.GetDefinition(ItemId.Wood).maxStack); Assert.AreEqual(500, gm.Inventory.GetDefinition(ItemId.Ore).maxStack);
            Assert.AreEqual(new ItemStack(ItemId.Pistol, 1), gm.Inventory.GetSlot(new SlotRef(InventoryArea.Hotbar, 0)));
            Assert.AreEqual(new ItemStack(ItemId.GatherTool, 1), gm.Inventory.GetSlot(new SlotRef(InventoryArea.Hotbar, 1)));
            Assert.IsTrue(gm.Headquarters.IsAlive); Assert.AreEqual(1, Building.All.Count);
            Assert.IsTrue(gm.Waves.Running); Assert.IsTrue(gm.Enemies.Running); Assert.IsTrue(gm.Invasions.Running);
            Assert.IsTrue(gm.Resources.isActiveAndEnabled); Assert.IsTrue(gm.Config.resources.enabled);
            Assert.AreEqual(20261029 + seed, gm.Config.resources.seed); Assert.AreEqual(seed == 0 ? 0 : 20240131 + seed, gm.Config.wave.randomSeed);
            Assert.IsTrue(gm.Player.enabled); Assert.IsTrue(gm.Player.GetComponent<PlayerCameraRig>().enabled);
            Assert.IsFalse(gm.InventoryUi.IsOpen); Assert.IsFalse(gm.MapUi.IsOpen); Assert.IsFalse(gm.Settings.IsOpen);
            gm.CursorLockEnabled = false;
            string configBefore = JsonUtility.ToJson(gm.Config);
            bot = new Phase6HarvestBot(gm, input, artifactName: "default34_600s" + (seed == 0 && policy == HarvestPolicy.RatioMatch ? "" : "_seed" + seed + "_" + policy), harvestPolicy: policy);
            yield return bot.Run();
            bot.Save();
            Metric.Log("[P7HARVEST] seed=" + seed + " policy=" + policy + " perMinute=" + bot.Harvested.Wood / 10.0 + "W/" + bot.Harvested.Ore / 10.0 + "O harvested=" + bot.Harvested + " receipts=" + bot.Receipts + " failure=" + (bot.Failure ?? "none"));
            Metric.Log("[P6HARVEST] new-default34 gameTime=" + gm.PlayTime.ToString("F6", System.Globalization.CultureInfo.InvariantCulture)
                + " harvested=" + bot.Harvested.Wood + "W/" + bot.Harvested.Ore + "O; perMinute=" + bot.Harvested.Wood / 10.0 + "W/" + bot.Harvested.Ore / 10.0
                + "O; receipts=" + bot.Receipts + "; walked=" + bot.WalkedMeters + "m; partial=" + bot.PartialPhase + "; failure=" + (bot.Failure ?? "none") + "; CSV=" + bot.OutputDirectory);
            Assert.IsNull(bot.Failure, "actual failed/partial records are preserved in " + bot.OutputDirectory);
            Assert.AreEqual(GameState.Playing, gm.State);
            Assert.AreEqual(600, gm.PlayTime, .0001);
            Assert.Greater(bot.Receipts, 0); Assert.Greater(bot.Harvested.Wood, 0); Assert.Greater(bot.Harvested.Ore, 0);
            Assert.AreEqual(30, gm.Inventory.StorageCount); Assert.AreEqual(9, gm.Inventory.HotbarCount);
            Assert.IsFalse(gm.Dev.FlightEnabled); Assert.IsFalse(gm.Dev.InfiniteResourcesEnabled);
            Assert.AreEqual(configBefore, JsonUtility.ToJson(gm.Config), "measurement never changes prices, natural directors, resource seed or rates");
#else
            Assert.Fail("Actual default-scene input measurement requires the Unity Editor runner."); yield break;
#endif
        }

        [UnityTest, Timeout(1200000)]
        public IEnumerator ActualStarterPurchaseAndReturn_ThenTheUnchangedHarvestPolicyAffordsAndBuysATurretInFourToSixMinutes([ValueSource(typeof(GameSceneDecor), nameof(GameSceneDecor.Seeds))] int seed, [ValueSource(typeof(GameSceneDecor), nameof(GameSceneDecor.HarvestPolicies))] HarvestPolicy policy)
        {
#if UNITY_EDITOR
            previousInput = GameInput.Source; previousCapture = Time.captureDeltaTime; previousScale = Time.timeScale;
            previousVsync = QualitySettings.vSyncCount; previousFps = Application.targetFrameRate; saved = true;
            Time.timeScale = 1; Time.captureDeltaTime = 1f / 256; QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            var input = new FakeInput(); GameInput.Source = input;
            GameSceneDecor.UseSeed(seed);   // 7차 4단계
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            gm = GameManager.Instance; GameInput.Source = input; gm.Dev.LockForAutomation(); gm.CursorLockEnabled = false;
            Assert.AreEqual(46, gm.Config.schemaVersion); Assert.AreEqual(new ResourceCost(250, 434), gm.Wallet.Balance);
            Assert.AreEqual(30, gm.Inventory.StorageCount); Assert.AreEqual(9, gm.Inventory.HotbarCount);
            Assert.IsTrue(gm.Waves.Running && gm.Enemies.Running && gm.Invasions.Running && gm.Resources.isActiveAndEnabled);
            string configBefore = JsonUtility.ToJson(gm.Config);
            Vector3 start = gm.Planet.transform.InverseTransformPoint(gm.Player.transform.position).normalized;
            Vector3 home = gm.Planet.transform.InverseTransformPoint(gm.Headquarters.transform.position).normalized;
            Vector3 forward = Vector3.ProjectOnPlane(start, home).normalized, right = Vector3.Cross(home, forward).normalized;
            Vector3 view = Offset(home, right * -8 + forward * 10);
            Vector3 extractorAt = Offset(home, right * -14 + forward * 18), turretAt = Offset(home, forward * 25);
            BuildController build = gm.Player.GetComponent<BuildController>();
            bot = new Phase6HarvestBot(gm, input, 1800, artifactName: "purchase34" + (seed == 0 && policy == HarvestPolicy.RatioMatch ? "" : "_seed" + seed + "_" + policy), harvestPolicy: policy);
            double preparationStart = gm.PlayTime;
            yield return bot.WalkToDirection(view); Assert.IsNull(bot.Failure);
            input.BuildMenuPressed = true; yield return bot.InputTick("open_build"); input.BuildMenuPressed = false;
            Assert.IsTrue(build.MenuOpen);
            yield return BuildAt(extractorAt, BuildingKind.Extractor, 1, input, build);
            Building extractor = Building.All[Building.All.Count - 1];
            input.NumberPressed = 3; yield return bot.InputTick("select_wire"); input.NumberPressed = 0;
            Assert.AreEqual(WireCheck.Ok, gm.Wiring.Check(gm.Headquarters, extractor, out double length, out int wire));
            Assert.LessOrEqual(wire, 33, "starter reserves three separately rounded short-wire units");
            ResourceCost beforeWire = gm.Wallet.Balance;
            yield return bot.AimAt(() => gm.Headquarters.HitPosition);
            input.FirePressed = true; yield return bot.InputTick("wire_first"); input.FirePressed = false;
            Assert.AreSame(gm.Headquarters, build.WireFirst);
            yield return bot.AimAt(() => extractor.HitPosition); Assert.AreEqual(WireCheck.Ok, build.WirePreviewCheck);
            input.FirePressed = true; yield return bot.InputTick("wire_second"); input.FirePressed = false;
            Assert.AreEqual(beforeWire - new ResourceCost(wire, 0), gm.Wallet.Balance); Assert.AreEqual(1, gm.Power.Links.Count);
            input.BuildMenuPressed = true; yield return bot.InputTick("close_build"); input.BuildMenuPressed = false;
            yield return bot.WalkToDirection(start); Assert.IsNull(bot.Failure);
            ResourceCost afterPreparation = gm.Wallet.Balance;
            Assert.AreEqual(new ResourceCost(33 - wire, 0), afterPreparation);
            Assert.AreEqual(0, bot.Receipts); Assert.AreEqual(0, gm.Stats.ResourcesCollected);
            double preparationSeconds = gm.PlayTime - preparationStart;
            ResourceCost price = gm.Buildings.CostOf(BuildingKind.Turret); Assert.AreEqual(new ResourceCost(217, 651), price);
            yield return bot.CollectFor(price, requirePureIncome: true); Assert.IsNull(bot.Failure);
            // 7차 4단계 (6차 검사 M5): 가격 근거를 봇 1종 · 씨앗 1개가 아니라 정책 2종 x 씨앗 5개의 분포로 본다. 기본 실행(씨앗 0 · RatioMatch)만 4~6분 구간을 단언하고, 나머지 조합은 기록한다(평균을 보고서가 판단).
            Metric.Log("[P7PURCHASE] seed=" + seed + " policy=" + policy + " walletFirst=" + bot.FirstWalletAffordSeconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)
                + " pureFirst=" + bot.FirstPureAffordSeconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + " harvested=" + bot.Harvested + " prep=" + preparationSeconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture));
            if (seed == 0 && policy == HarvestPolicy.RatioMatch)
                Assert.That(bot.FirstWalletAffordSeconds, Is.InRange(240d, 360d), "starts after actual paid starter preparation and actual return; remaining wire wood is reported separately");
            Assert.IsFalse(double.IsNaN(bot.FirstPureAffordSeconds));
            Assert.GreaterOrEqual(bot.FirstPureAffordSeconds, bot.FirstWalletAffordSeconds);
            Assert.GreaterOrEqual(bot.Harvested.Wood, 217); Assert.GreaterOrEqual(bot.Harvested.Ore, 651);
            Metric.Log("[P6PURCHASE] prepSeconds=" + preparationSeconds.ToString("F6") + ";remaining=" + afterPreparation + ";wireLength=" + length
                + ";wireWood=" + wire + ";walletFirst=" + bot.FirstWalletAffordSeconds + ";pureFirst=" + bot.FirstPureAffordSeconds + ";harvest=" + bot.Harvested);
            yield return bot.WalkToDirection(view); Assert.IsNull(bot.Failure);
            input.BuildMenuPressed = true; yield return bot.InputTick("open_build"); input.BuildMenuPressed = false;
            yield return BuildAt(turretAt, BuildingKind.Turret, 2, input, build);
            Assert.AreEqual(3, Building.All.Count); Assert.AreEqual(GameState.Playing, gm.State);
            Assert.AreEqual(configBefore, JsonUtility.ToJson(gm.Config));
            Assert.IsFalse(gm.Dev.FlightEnabled || gm.Dev.InfiniteResourcesEnabled); bot.Save();
#else
            Assert.Fail("Actual default-scene input purchase requires the Unity Editor runner."); yield break;
#endif
        }
        [Test]
        public void DefenseStraightCapture_CoarsensOnlyInsideBothDistanceBudgets_AndPreservesTheFineFallback()
        {
            Assert.AreEqual(1f / 64, Phase6HarvestBot.DefenseStraightCapture(153.054, 2.473, 8, 8, 8), "observed aligned straight segment has room for one metre");
            Assert.AreEqual(1f / 256, Phase6HarvestBot.DefenseStraightCapture(153, .1, 8, 8, 8), "a tight obstacle keeps the original fine cadence");
            Assert.AreEqual(1f / 256, Phase6HarvestBot.DefenseStraightCapture(.11, 10, 8, .21f, 8), "inertia near the waypoint prevents coarsening");
            int coarsened = 0, fallback = 0;
            foreach (double waypoint in new[] { .11, .2, .5, 1, 2, 3, 30, 153.054 })
            foreach (double margin in new[] { 0, .01, .1, .2, .5, 1, 2.473, 3, 3.001, 10, double.PositiveInfinity })
            foreach (float speed in new[] { 0f, .01f, .2f, 1f, 4f, 8f })
            foreach (float desired in new[] { 0f, .2f, 4f, 8f })
            {
                float capture = Phase6HarvestBot.DefenseStraightCapture(waypoint, margin, speed, desired, 8);
                Assert.That(capture, Is.InRange(1f / 256, margin <= 3 ? 1f / 64 : 1f / 32));
                SimStepPlan plan = SimStepPlans.Compute(capture, 8, 1f / 60, 128, false);
                Assert.AreEqual(0, plan.DroppedSeconds); Assert.LessOrEqual(plan.StepSeconds, 1f / 60 + 1e-7f);
                if (capture > 1f / 256)
                {
                    double travel = Math.Max(speed, desired) * plan.SimulatedSeconds;
                    Assert.LessOrEqual(travel, (waypoint - .04) * .5);
                    Assert.LessOrEqual(travel, margin * .5);
                    coarsened++;
                }
                else { Assert.AreEqual(1f / 256, capture); fallback++; }
            }
            Assert.Greater(coarsened, 0); Assert.Greater(fallback, 0);
            Metric.Log("[P6STRAIGHTCAPTURE] cases=" + (coarsened + fallback) + " coarsened=" + coarsened + " fineFallback=" + fallback + "; unchanged strict step and two distance budgets");
        }

        [Test]
        public void BoundaryCaptureFragments_PreserveStrictSubstepsNoDroppedTimeAndTheExactRemainingDuration()
        {
            const float strictStep = 1f / 60f;
            SimStepPlan oldBoundary = SimStepPlans.Compute(13f / 256, 8, strictStep, 128, false);
            Assert.AreEqual(24, oldBoundary.Steps); Assert.AreEqual(0, oldBoundary.DroppedSeconds);
            Assert.Greater(oldBoundary.StepSeconds, strictStep + 1e-7f, "positive control: the real .40625-game-second remainder enters the existing 5% split band");
            Assert.AreEqual(.40625, oldBoundary.SimulatedSeconds);
            Assert.AreEqual(1f / 256, Phase6HarvestBot.CaptureWithinBoundary(1f / 16, .40625, 8));
            Assert.AreEqual(13, CheckBoundaryDuration(.40625, 1f / 16, 8));
            int samples = 0, maximumFrames = 0;
            foreach (int multiplier in new[] { 1, 8, 64 })
            {
                float normalCapture = multiplier == 1 ? 1f / 256 : multiplier == 8 ? 1f / 16 : 1f / 30;
                for (int numerator = 1; numerator <= 4096; numerator++)
                {
                    double remainder = numerator / 65536d;
                    // Cover both interpretations of a boundary budget: remaining game time,
                    // and remaining real capture before multiplication by the selected ladder value.
                    maximumFrames = Math.Max(maximumFrames, CheckBoundaryDuration(remainder, normalCapture, multiplier));
                    maximumFrames = Math.Max(maximumFrames, CheckBoundaryDuration(remainder * multiplier, normalCapture, multiplier));
                    samples += 2;
                }
            }
            Metric.Log("[P6BOUNDARY] remainderNumerators=1..4096 denominator=65536 multipliers=1/8/64 domains=game/real samples=" + samples
                + " strictStep<=1/60+1e-7 dropped=0 exactTotal=true maxFrames=" + maximumFrames + "; actual420Case=.40625 splitInto13FineFrames");
        }
        static int CheckBoundaryDuration(double totalGameSeconds, float normalCapture, int multiplier)
        {
            double elapsed = 0; int frames = 0;
            while (elapsed < totalGameSeconds && frames < 10000)
            {
                double remaining = totalGameSeconds - elapsed;
                float capture = Phase6HarvestBot.CaptureWithinBoundary(normalCapture, remaining, multiplier);
                Assert.Greater(capture, 0); Assert.LessOrEqual(capture, normalCapture);
                if (remaining / multiplier < normalCapture) Assert.LessOrEqual(capture, 1f / 256, "only clipped boundary fragments use the existing fine capture");
                SimStepPlan plan = SimStepPlans.Compute(capture, multiplier, 1f / 60, 128, false);
                Assert.That(plan.Steps, Is.InRange(1, 128)); Assert.LessOrEqual(plan.StepSeconds, 1f / 60 + 1e-7f);
                Assert.AreEqual(0, plan.DroppedSeconds);
                double actual = plan.Steps * (double)plan.StepSeconds;
                Assert.Greater(actual, 0); Assert.LessOrEqual(actual, remaining, "no boundary overshoot");
                Assert.AreEqual(actual, (double)plan.SimulatedSeconds, "planned frame time equals the sum of actual substeps");
                elapsed += actual; frames++;
            }
            Assert.Less(frames, 10000); Assert.AreEqual(totalGameSeconds, elapsed, "binary boundary budgets are consumed exactly, without a permissive time tolerance");
            return frames;
        }

        [TestCase(1739.99999998976, 1740, 1800, 1, 1800, .0625f)]
        [TestCase(1740d, 1740, 1800, 1, 1800, .0625f)]
        [TestCase(1740.46875, 1740, 1800, 1, 1800, .0625f)]
        [TestCase(359.9999999451, 360, 1800, 1, 420, .0625f)]
        [TestCase(1739.96875, 1740, 1800, 0, 1740, .00390625f)]
        [TestCase(1799.96875, 1800, 1800, 0, 1800, .00390625f)]
        [TestCase(1799.99999995, 1800, 1800, 0, 1800, 0f)]
        public void DueMinuteAtTickEntryIsRecordedOnceBeforePlanningTheNextActualFrame(double now,
            int previousMinuteBoundary, int deadline, int expectedRows, int expectedNext, float expectedCapture)
        {
            int next = previousMinuteBoundary, rows = 0;
            void Record(int minute)
            {
                Assert.AreEqual(previousMinuteBoundary / 60, minute);
                rows++;
            }
            bool needsFrame = Phase6HarvestBot.TryPlanInputFrame(now, deadline, ref next, 8, 1f / 16, Record, out float capture);
            Assert.AreEqual(expectedRows, rows); Assert.AreEqual(expectedNext, next);
            Assert.AreEqual(expectedCapture, capture); Assert.AreEqual(expectedCapture > 0f, needsFrame);
            if (!needsFrame) return; // The 1800-second deadline uses the pre-existing one-microsecond finish test.
            Assert.AreEqual(true, Phase6HarvestBot.TryPlanInputFrame(now, deadline, ref next, 8, 1f / 16, Record, out float again));
            Assert.AreEqual(expectedRows, rows); Assert.AreEqual(capture, again);
            SimStepPlan plan = SimStepPlans.Compute(capture, 8, 1f / 60, 128, false);
            Assert.AreEqual(0f, plan.DroppedSeconds);
            Assert.AreEqual(capture * 8, plan.SimulatedSeconds);
            Assert.LessOrEqual(plan.StepSeconds, 1f / 60 + 1e-7f);
            Assert.LessOrEqual(now + plan.SimulatedSeconds, deadline);
        }

        [UnityTest]
        public IEnumerator CaptureClock_MinuteRemainderProbeAndCorrectedBinaryFrame_ReadBackTheUnityClock()
        {
            // This probe creates no GameManager or simulated world. Preserve the exact native capture clock.
            var previous = Time.captureDeltaTimeRational;
            float oldScale = Time.timeScale;
            try
            {
                Time.timeScale = 1;
                const double before = 1739.99999998976;
                float oldRequest = Phase6HarvestBot.CaptureWithinBoundary(1f / 16, 1740 - before, 8);
                Assert.That(oldRequest, Is.GreaterThan(0f).And.LessThan(2e-9f));
                Time.captureDeltaTime = oldRequest;
                float oldReadback = Time.captureDeltaTime;
                var oldNative = Time.captureDeltaTimeRational;
                long oldTicks = oldNative.Count;
                yield return null;
                float oldFrame = Time.deltaTime;
                Time.captureDeltaTime = 0;
                float zeroReadback = Time.captureDeltaTime;
                long zeroTicks = Time.captureDeltaTimeRational.Count;
                Assert.AreEqual(0f, zeroReadback); Assert.AreEqual(0L, zeroTicks);
                yield return null;
                float freeFrame = Time.deltaTime;
                int next = 1740, writtenMinute = -1;
                Assert.IsTrue(Phase6HarvestBot.TryPlanInputFrame(before, 1800, ref next, 8,
                    1f / 16, minute => writtenMinute = minute, out float selected));
                Assert.AreEqual(29, writtenMinute); Assert.AreEqual(1800, next);
                Time.captureDeltaTime = selected;
                float fixedReadback = Time.captureDeltaTime;
                long fixedTicks = Time.captureDeltaTimeRational.Count;
                yield return null;
                float fixedFrame = Time.deltaTime;
                Metric.Log(FormattableString.Invariant($"[P8CAPTURE] source=R3_reconstructed before={before:R} oldRequest={oldRequest:R} oldReadback={oldReadback:R} oldTicks={oldTicks} rate={oldNative.Ticks.Numerator}/{oldNative.Ticks.Denominator} oldFrame={oldFrame:R} zeroReadback={zeroReadback:R} zeroTicks={zeroTicks} freeFrame={freeFrame:R} corrected={selected:R} correctedReadback={fixedReadback:R} correctedTicks={fixedTicks} correctedFrame={fixedFrame:R}"));
                Assert.Greater(freeFrame, 0f); Assert.Greater(fixedTicks, 0L);
                Assert.AreEqual(1f / 16, selected); Assert.AreEqual(selected, fixedReadback);
                Assert.AreEqual(selected, fixedFrame);
                SimStepPlan plan = SimStepPlans.Compute(fixedFrame, 8, 1f / 60, 128, false);
                Assert.AreEqual(.5f, plan.SimulatedSeconds); Assert.AreEqual(0f, plan.DroppedSeconds);
                Assert.LessOrEqual(plan.StepSeconds, 1f / 60 + 1e-7f);
            }
            finally { Time.captureDeltaTimeRational = previous; Time.timeScale = oldScale; }
        }

        [Test]
        public void ActualEventSelectionAndEtaUseTheSameEligibility_AndEtaQueriesNeverConsumeRandomness()
        {
            using (TestWorld world = TestWorld.Create(c => c.wave.randomSeed = 55))
            {
                WaveManager waves = world.Gm.Waves; waves.Running = true;
                foreach (MeteorConfig meteor in world.Config.meteors) { meteor.spawnWeight = 0; meteor.minimumGameSeconds = 0; }
                Assert.AreEqual(MeteorSize.Small, waves.PickSize(0));
                Assert.IsFalse(float.IsInfinity(waves.NextWaveImpactEstimateSeconds), "all zero weights use the original Small fallback in both paths");
                foreach (MeteorConfig meteor in world.Config.meteors) { meteor.spawnWeight = 1; meteor.minimumGameSeconds = 1e9; }
                for (int i = 0; i < 100; i++) Assert.AreEqual(MeteorSize.Small, waves.PickSize(0));
                Assert.IsFalse(float.IsInfinity(waves.NextWaveImpactEstimateSeconds), "all species locked is the same all-zero effective-weight fallback");
                foreach (MeteorConfig meteor in world.Config.meteors) { meteor.spawnWeight = 0; meteor.minimumGameSeconds = 0; }
                world.Config.meteors[1].spawnWeight = 1; world.Config.meteors[1].fallSpeed = 0;
                for (int i = 0; i < 100; i++) Assert.AreEqual(MeteorSize.Medium, waves.PickSize(5400));
                Assert.AreEqual(float.PositiveInfinity, waves.NextWaveImpactEstimateSeconds, "an eligible stationary Medium cannot be replaced by a faster disabled Small");
                MeteorConfig[] defaults = MeteorConfig.CreateDefaults();
                for (int i = 0; i < 3; i++) { world.Config.meteors[i].spawnWeight = defaults[i].spawnWeight; world.Config.meteors[i].lateWeightMultiplier = defaults[i].lateWeightMultiplier; }
                const int seed = 9217; waves.Init(world.Gm, new System.Random(seed)); waves.Running = true;
                var oracle = new System.Random(seed); oracle.NextDouble(); // exactly one first-event interval draw
                for (int i = 0; i < 4000; i++)
                {
                    float next = waves.TimeToNextWave;
                    for (int query = 0; query < 4; query++) { _ = waves.NextWaveImpactEstimateSeconds; _ = waves.EarliestPendingImpactSeconds; }
                    Assert.AreEqual(next, waves.TimeToNextWave);
                    Assert.AreEqual((MeteorSize)(int)(oracle.NextDouble() * 3), waves.PickSize(5400), "late defaults are exactly 3:3:3; ETA must not advance the RNG");
                }
            }
        }
        Vector3 Offset(Vector3 up, Vector3 tangent) => Quaternion.AngleAxis(tangent.magnitude / gm.Planet.Radius * Mathf.Rad2Deg, Vector3.Cross(up, tangent).normalized) * up;
        Vector3 Ground(Vector3 local) => gm.Planet.transform.TransformPoint(local * gm.Planet.Radius);
        IEnumerator BuildAt(Vector3 local, BuildingKind kind, int key, FakeInput input, BuildController build)
        {
            yield return bot.AimAt(() => Ground(local));
            input.NumberPressed = key; yield return bot.InputTick("select_build_kind"); input.NumberPressed = 0;
            yield return bot.InputTick("placement_preview");
            Assert.AreEqual(PlaceResult.Ok, build.LastPlacement.Result, kind.ToString());
            Assert.Less(Vector3.Distance(build.LastPlacement.Point, Ground(local)), .05f);
            ResourceCost before = gm.Wallet.Balance, price = gm.Buildings.CostOf(kind); int count = Building.All.Count;
            input.FirePressed = true; yield return bot.InputTick("paid_build"); input.FirePressed = false;
            Assert.AreEqual(count + 1, Building.All.Count); Assert.AreEqual(kind, Building.All[Building.All.Count - 1].Kind);
            Assert.AreEqual(before - price, gm.Wallet.Balance); yield return bot.InputTick("release_build_click");
        }
    }
}
