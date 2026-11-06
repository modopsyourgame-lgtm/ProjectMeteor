using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    // Standing is an observational control; actual paid gathering also checks the tuned no-defense goal.
    public sealed class Phase6DifficultyDiagnosticPlayTests
    {
        GameManager gm;
        Phase6DifficultyTelemetry observer;
        Phase6HarvestBot harvest;
        IInputSource oldInput;
        FakeInput input;
        float oldCapture;
        bool saved;
        string directory;
        string artifact = "p6s6_standing_diagnostic";

        [SetUp]
        public void ResetFixture()
        {
            gm = null; observer = null; harvest = null; input = null;
            saved = false; directory = null; artifact = "p6s6_standing_diagnostic";
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            try
            {
                harvest?.Save(); harvest?.Dispose(); harvest = null;
                if (observer != null) observer.Save(directory, artifact);
            }
            finally
            {
                observer?.Dispose(); observer = null;
                if (saved) { GameInput.Source = oldInput; Time.captureDeltaTime = oldCapture; }
            }
            yield return GameSceneDecor.UnloadGameScene();
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator DiagnosticOnly_DefaultWorldStandingAtSpawn_RecordsEveryActorAndShip()
        {
#if UNITY_EDITOR
            oldInput = GameInput.Source; oldCapture = Time.captureDeltaTime; saved = true;
            input = new FakeInput(); GameInput.Source = input;
            Time.captureDeltaTime = 1f / 64f;
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            gm = GameManager.Instance;
            Assert.IsNotNull(gm); Assert.IsNotNull(gm.Player); Assert.IsTrue(gm.Headquarters.IsAlive);
            // Scene startup resets the device route. Rebind after the actual load.
            GameInput.Source = input;
            gm.Dev.LockForAutomation();
            Assert.IsFalse(gm.Dev.FlightEnabled); Assert.IsFalse(gm.Dev.InfiniteResourcesEnabled);
            Assert.IsFalse(gm.Dev.TrySetFlight(true)); Assert.IsFalse(gm.Dev.TrySetInfiniteResources(true));
            Assert.IsTrue(gm.Waves.Running); Assert.IsTrue(gm.Resources.isActiveAndEnabled);
            Assert.IsTrue(gm.Enemies.Running); Assert.IsTrue(gm.Invasions.Running);
            Assert.AreEqual(30, gm.Inventory.StorageCount); Assert.AreEqual(9, gm.Inventory.HotbarCount);
            gm.CursorLockEnabled = false;
            directory = Environment.GetEnvironmentVariable("METEOR_SHOT_DIR");
            if (string.IsNullOrEmpty(directory)) directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "TestResults", "phase6difficulty"));
            observer = new Phase6DifficultyTelemetry(gm);
            observer.SetOutput(directory, artifact);
            while (gm.State == GameState.Playing && gm.Sim.Multiplier < 64)
            {
                int before = gm.Sim.Multiplier;
                input.TimeScaleStepPressed = 1;
                yield return null;
                observer.ObserveFrame(); input.TimeScaleStepPressed = 0;
                Assert.Greater(gm.Sim.Multiplier, before, "actual ] input must change the selected multiplier");
                yield return null; observer.ObserveFrame();
            }
            // 1/64 real second *64 =1 game second; 64 substeps at1/64 <1/60.
            while (gm.State == GameState.Playing && gm.PlayTime < 1800)
            {
                Time.captureDeltaTime = Phase6HarvestBot.CaptureWithinBoundary(1f / 64f, 1800 - gm.PlayTime, gm.Sim.Multiplier);
                yield return null; observer.ObserveFrame();
                Assert.LessOrEqual(gm.Sim.LastStepSeconds, 1f / 60f + 1e-7f);
                Assert.AreEqual(64, gm.Sim.Multiplier);
                if (gm.State == GameState.Playing) Assert.AreEqual(64, gm.Sim.EffectiveMultiplier, 1e-5);
            }
            observer.Save(directory, artifact);
            AssertCoverage();
            Metric.Log("[P6S6DIAG] standing-only diagnostic ended at " + gm.PlayTime + " state=" + gm.State + " reason=" + gm.EndReason
                + ";not a paid gathering/survival balance pass; coverage.csv records missed birth/end attribution");
#else
            Assert.Fail("This diagnostic requires the actual Editor Game scene and development multiplier inputs.");
            yield break;
#endif
        }

        // Actual paid-gather input profile reused by all three Stage6 policies.
        [UnityTest, Timeout(1800000)]
        public IEnumerator DiagnosticOnly_DefaultWorldActualInputNearestHarvest_RecordsEveryActorAndShip([ValueSource(typeof(GameSceneDecor), nameof(GameSceneDecor.Seeds))] int seed)
        {
#if UNITY_EDITOR
            artifact = "p6s6_actual_gather_diagnostic" + (seed == 0 ? "" : "_seed" + seed);
            oldInput = GameInput.Source; oldCapture = Time.captureDeltaTime; saved = true;
            input = new FakeInput(); GameInput.Source = input;
            Time.captureDeltaTime = 1f / 256f;
            GameSceneDecor.UseSeed(seed);   // 7차 3단계: 씨앗 0 = 에셋 그대로, 그 밖은 설정 복사본
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            gm = GameManager.Instance;
            Assert.IsNotNull(gm); Assert.IsNotNull(gm.Player); Assert.IsTrue(gm.Headquarters.IsAlive);
            GameInput.Source = input;
            gm.Dev.LockForAutomation();
            Assert.IsFalse(gm.Dev.FlightEnabled); Assert.IsFalse(gm.Dev.InfiniteResourcesEnabled);
            Assert.IsFalse(gm.Dev.TrySetFlight(true)); Assert.IsFalse(gm.Dev.TrySetInfiniteResources(true));
            Assert.IsTrue(gm.Waves.Running); Assert.IsTrue(gm.Resources.isActiveAndEnabled);
            Assert.IsTrue(gm.Enemies.Running); Assert.IsTrue(gm.Invasions.Running);
            Assert.AreEqual(30, gm.Inventory.StorageCount); Assert.AreEqual(9, gm.Inventory.HotbarCount);
            gm.CursorLockEnabled = false;
            observer = new Phase6DifficultyTelemetry(gm);
            harvest = new Phase6HarvestBot(gm, input, 1800, true, observer.ObserveFrame, "no_defense_diagnostic");
            directory = harvest.OutputDirectory;
            observer.SetOutput(directory, artifact);
            yield return harvest.Run();
            observer.ObserveFrame(); observer.Save(directory, artifact); harvest.Save();
            Metric.Log("[P6S6DIAG] actual input nearest-resource gather, all setup/action/death/respawn time included; ended="
                + gm.PlayTime + ";state=" + gm.State + ";reason=" + gm.EndReason + ";botFailure=" + (harvest.Failure ?? "none")
                + ";harvest=" + harvest.Harvested + ";receipts=" + harvest.Receipts
                + ";no-defense balance policy; full actor and receipt evidence retained");
            {
                // 7차 3단계: 단언이 먼저 멈춰도 숫자가 남도록 무리별 첫 접촉을 단언 앞에 한 줄로 기록한다
                var firsts = new System.Text.StringBuilder();
                double cycleSeconds = CohortCycleSeconds();   // 9차 7단계: 무리 주기는 설정에서 읽는다 (예전에는 180 고정)
                for (int c = 0; c < 4; c++)
                {
                    Phase6DifficultyTelemetry.NativeCohort seen = observer.NativeCohortAtDue(gm.Config.nest.firstSpawnDelay + cycleSeconds * c, cycleSeconds);
                    firsts.Append(seen.FirstEngagement.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)); if (c < 3) firsts.Append('/');
                }
                Metric.Log("[P7DIFFICULTY] method=NoDefense seed=" + seed + " endedAt=" + gm.PlayTime.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)
                    + " state=" + gm.State + " reason=" + gm.EndReason + " firstNativeHq50=" + observer.FirstNativeHq50Seconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)
                    + " cohortFirstEngagements=" + firsts + " stalledWindows=" + observer.StalledWindows
                    + " deaths=" + gm.Stats.PlayerDeaths + " hqDamage=" + gm.Stats.HeadquartersDamageTaken.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)
                    + " landed=" + observer.LandedShips + " troops=" + gm.Stats.InvasionTroopsDeployed
                    + " invaderBuildingDamage=" + observer.InvaderBuildingDamage.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)
                    + " natives=" + gm.Stats.NativeEnemiesSpawned + " invaderUnits=" + gm.Stats.InvaderEnemiesSpawned + " ships=" + gm.Stats.InvasionsStarted);
            }
            // 9차 7단계: 새 난이도 목표(무방어는 10~15분 = 600~900초)와 견준 판정을 기록한다. 단언이 아니라 기록인 이유: 5시드 x 3방식을 한꺼번에 넣는 값을 찾지 못해
            // 적 수치의 기본값을 바꾸지 않았고(8차 값 그대로), 그 값에서는 목표 밖이다 (보고서 7단계 '중단 보고'). 목표가 확정되면 이 줄을 단언으로 바꾸면 된다.
            // 아래 8차 단언보다 앞에 둔다: 후보 값으로 돌려 8차 단언이 먼저 멈춰도 이 줄은 남는다.
            bool targetOk = DifficultyTargets.NoDefenseGame(gm.State, gm.EndReason, gm.PlayTime, out string targetWhy);
            Metric.Log("[P11TARGET] method=NoDefense seed=" + seed + " pass=" + targetOk + " why=" + targetWhy);
            AssertCoverage();
            bool recordedGameOver = gm.State == GameState.GameOver && harvest.Failure == "gameover_" + gm.EndReason;
            Assert.IsTrue(harvest.Failure == null || recordedGameOver,
                "Input/navigation failure remains a failed diagnostic; saved actual rows are not a balance pass: " + harvest.Failure);
            Assert.AreEqual(GameState.GameOver, gm.State);
            Assert.AreEqual("HeadquartersDestroyed", gm.EndReason.ToString());
            Assert.That(gm.PlayTime, Is.InRange(900d, 1500d), "paid gather only: HQ must fall in 15..25 game minutes");
            Assert.That(observer.FirstNativeHq50Seconds, Is.InRange(180d, 300d));
            // 2026-11-02 user correction: a group arrives when its first member enters HQ50 or
            // actually damages a building. Whole-group HQ50 arrival is not in the spec; chasing
            // the Player and returning is normal, while every complete 10s window must still progress.
            double previousArrival = double.NaN;
            double cycle = CohortCycleSeconds();   // 9차 7단계: 무리 주기 · 칸별 개체 수는 설정에서 읽는다 (예전에는 180초 · 2/4/6/8 고정)
            for (int cohort = 0; cohort < 4; cohort++)
            {
                double due = gm.Config.nest.firstSpawnDelay + cycle * cohort;
                Phase6DifficultyTelemetry.NativeCohort observed = observer.NativeCohortAtDue(due, cycle);
                Metric.Log("[P6S6COHORT] due=" + due + ";spawned=" + observed.Spawned + ";arrived=" + observed.Arrived
                    + ";first=" + observed.FirstArrival + ";last=" + observed.LastArrival
                    + ";engaged=" + observed.Engaged + ";firstEngagement=" + observed.FirstEngagement);
                Assert.AreEqual(ExpectedCohortSpawns(cohort), observed.Spawned, "increasing natural cohorts (the population-cap table's increments) across the unchanged actual nests");
                Assert.Greater(observed.Engaged, 0, "each undefended group actually reaches HQ50 or damages a building");
                if (cohort == 0) Assert.That(observed.FirstEngagement, Is.InRange(180d, 300d), "the first group arrives in 3..5 minutes");
                else Assert.That(observed.FirstEngagement - previousArrival, Is.InRange(120d, 240d), "actual later group arrivals, not only timer values");
                previousArrival = observed.FirstEngagement;
            }
            AssertWindows();
            Assert.Greater(observer.LandedShips, 0);
            Assert.Greater(observer.UnloadingShips, 0);
            Assert.Greater(gm.Stats.InvasionTroopsDeployed, 0);
            Assert.Greater(observer.InvaderBuildingDamage, 0);
#else
            Assert.Fail("This diagnostic requires the actual Editor Game scene and development multiplier inputs.");
            yield break;
#endif
        }

        // 9차 7단계: 첫 네 무리의 주기(초)는 설정의 생성 간격이다. 네 칸이 같아야 '주기마다 한 무리' 로 묶을 수 있다.
        double CohortCycleSeconds()
        {
            float[] intervals = gm.Config.nest.spawnIntervals;
            Assert.IsNotNull(intervals); Assert.GreaterOrEqual(intervals.Length, 4, "the first four cohorts need four interval cells");
            for (int i = 1; i < 4; i++) Assert.AreEqual(intervals[0], intervals[i], "the cohort windows assume one common cycle length for the first four cohorts");
            return intervals[0];
        }

        // 한 무리의 기대 개체 수 = 그 무리 칸의 개체 상한 - 앞 칸의 상한 (무방어는 아무도 죽지 않으므로 상한까지 채워진다). 기본 표 {2,6,12,20} 에서 2/4/6/8 이다.
        int ExpectedCohortSpawns(int cohort)
        {
            NestConfig nest = gm.Config.nest;
            int length = Math.Max(nest.spawnIntervals.Length, Math.Max(nest.groupSizes.Length, nest.populationCaps.Length));
            int CapOf(int c)
            {
                double due = nest.firstSpawnDelay + CohortCycleSeconds() * c;
                int stage = Math.Min(length - 1, (int)Math.Floor(due / nest.stageSeconds));
                return nest.populationCaps[Math.Min(stage, nest.populationCaps.Length - 1)];
            }
            return CapOf(cohort) - (cohort > 0 ? CapOf(cohort - 1) : 0);
        }

        void AssertCoverage()
        {
            Assert.Greater(observer.DeadlineEvents, 0, "actual default native deadlines were observed");
            Assert.Greater(observer.NativeBirthEvents, 0, "actual native births were observed");
            Assert.IsTrue(observer.PostSubscriptionBirthCoverageComplete, "all post-subscription native/ship births have callbacks");
            Assert.IsTrue(observer.ActiveListBirthCoverageComplete, "every cumulative spawned actor was seen; missing actors cannot masquerade as zero damage");
            Assert.AreEqual(0, observer.UntracedObservedAttacks, "all observed attack ordinals are accounted for");
            Assert.AreEqual(0, observer.UnknownHpAttackEvents, "built-in Player/Building targets expose actual HP loss");
        }

        void AssertWindows()
        {
            Metric.Log("[P6S6WINDOW] completed=" + observer.CompletedWindows + ";stalled=" + observer.StalledWindows
                + ";chase=" + observer.ChaseWindows + ";gaps=" + observer.WindowGapFrames + ";rows=" + artifact + "_windows.csv"
                + ";threshold=" + gm.Config.nav.windowMinProgress + "m;progressOnlyWindows=" + observer.ProgressOnlyWindows + ";minProgressOnly=" + observer.MinProgressOnlyMeters);
            if (observer.ProgressOnlyWindows > 0) Assert.GreaterOrEqual(observer.MinProgressOnlyMeters, gm.Config.nav.windowMinProgress, "a progress-only window passed with at least the configured progress");
            Assert.Greater(observer.CompletedWindows, 0);
            Assert.AreEqual(0, observer.WindowGapFrames, "no observation skips a whole 10s window");
            Assert.AreEqual(0, observer.StalledWindows, "every complete 10s window has HQ50, an actual attack, or net progress toward the current target");
        }
    }
}
