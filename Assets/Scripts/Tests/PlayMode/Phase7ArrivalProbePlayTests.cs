using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 7차 3단계: 둥지 고리 표를 정할 때 쓰는 짧은 도착 탐침. 무방어 진단(Phase6DifficultyDiagnosticPlayTests)과 같은 봇 · 같은 관측기로 처음 960게임초(본부가 먼저 무너지면 거기까지)만 돌려
    /// 코호트(생성 주기는 설정의 생성 간격: 8차까지 180초, 9차 7단계부터 150초)별 첫 교전 시각을 재고 난이도 기준을 본다: 첫 무리 180~300초, 코호트 사이 120~240초. 30분짜리 세 방식을 시드마다 돌리지 않고도 고리 거리를 고를 수 있다
    /// (한 번에 약 2분). 환경 변수 METEOR_SEEDS(시드 offset 목록)와 METEOR_RINGSETS(고리 표 후보를 '|' 로 구분, 각 후보는 '거리x개수' 를 ',' 로 이은 것 예: "900x7,1500x8,2400x10")로 조합을 바꾼다.
    /// 아무것도 안 주면 기본 고리 · 시드 0 한 번만 돌아 게이트에서도 같은 기준을 짧게 확인한다. 플레이어(봇)가 접근로 근처에서 채집하면 둥지 무리가 쫓아가 도착이 늦어지는 것도 그대로 반영된다.
    /// </summary>
    public sealed class Phase7ArrivalProbePlayTests
    {
        const double ProbeSeconds = 960;
        IInputSource oldInput;
        float oldCapture;
        bool saved;
        Phase6DifficultyTelemetry observer;
        Phase6HarvestBot harvest;

        public static IEnumerable<string> RingSets()
        {
            string text = Environment.GetEnvironmentVariable("METEOR_RINGSETS");
            if (string.IsNullOrEmpty(text)) { yield return "default"; yield break; }
            foreach (string part in text.Split('|')) if (!string.IsNullOrWhiteSpace(part)) yield return part.Trim();
        }

        static NestRingConfig[] Parse(string set)
        {
            var rings = new List<NestRingConfig>();
            foreach (string item in set.Split(','))
            {
                string[] pair = item.Trim().Split('x');
                rings.Add(new NestRingConfig(float.Parse(pair[0], CultureInfo.InvariantCulture), int.Parse(pair[1], CultureInfo.InvariantCulture)));
            }
            return rings.ToArray();
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            try
            {
                harvest?.Save(); harvest?.Dispose(); harvest = null;
            }
            finally
            {
                observer?.Dispose(); observer = null;
                if (saved) { GameInput.Source = oldInput; Time.captureDeltaTime = oldCapture; saved = false; }
            }
            yield return GameSceneDecor.UnloadGameScene();
        }

        [UnityTest, Timeout(1800000)]
        public IEnumerator FirstFourCohorts_ArriveInsideTheDifficultyWindows(
            [ValueSource(typeof(GameSceneDecor), nameof(GameSceneDecor.Seeds))] int seed,
            [ValueSource(typeof(Phase7ArrivalProbePlayTests), nameof(RingSets))] string ringSet)
        {
#if UNITY_EDITOR
            oldInput = GameInput.Source; oldCapture = Time.captureDeltaTime; saved = true;
            var input = new FakeInput(); GameInput.Source = input;
            Time.captureDeltaTime = 1f / 256f;
            GameSceneDecor.UseConfig(c =>
            {
                c.nest.seed += seed; c.resources.seed += seed; c.invasion.seed += seed;
                c.wave.randomSeed = seed == 0 ? c.wave.randomSeed : 20240131 + seed;
                string rings = ringSet;
                if (rings.StartsWith("r") && rings.Contains(":"))   // 'r<도>:' 접두사 = 고리 전체 회전 (예: r60:1050x7,1650x8)
                {
                    c.nest.ringRotationDegrees = float.Parse(rings.Substring(1, rings.IndexOf(':') - 1), CultureInfo.InvariantCulture);
                    rings = rings.Substring(rings.IndexOf(':') + 1);
                }
                if (rings != "default" && rings.Length > 0) c.nest.rings = Parse(rings);
            });
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            GameManager gm = GameManager.Instance;
            Assert.IsNotNull(gm); Assert.IsNotNull(gm.Player); Assert.IsTrue(gm.Headquarters.IsAlive);
            GameInput.Source = input;
            gm.Dev.LockForAutomation();
            gm.CursorLockEnabled = false;
            string directory = Environment.GetEnvironmentVariable("METEOR_SHOT_DIR");
            if (string.IsNullOrEmpty(directory)) directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "TestResults", "phase7probe"));
            string artifact = "p7_arrival_probe_seed" + seed;
            observer = new Phase6DifficultyTelemetry(gm);
            harvest = new Phase6HarvestBot(gm, input, ProbeSeconds, true, observer.ObserveFrame, artifact);
            observer.SetOutput(directory, artifact);
            yield return harvest.Run();
            observer.ObserveFrame();

            var first = new double[4];
            var text = new System.Text.StringBuilder();
            double cycle = gm.Config.nest.spawnIntervals[0];   // 9차 7단계: 무리 주기는 설정의 생성 간격이다 (180 고정이 아님)
            for (int i = 1; i < 4; i++) Assert.AreEqual(cycle, gm.Config.nest.spawnIntervals[i], "the first four cohort windows share one cycle length");
            for (int c = 0; c < 4; c++)
            {
                Phase6DifficultyTelemetry.NativeCohort cohort = observer.NativeCohortAtDue(gm.Config.nest.firstSpawnDelay + cycle * c, cycle);
                first[c] = cohort.Engaged > 0 ? cohort.FirstEngagement : double.NaN;
                text.Append(first[c].ToString("F1", CultureInfo.InvariantCulture)); if (c < 3) text.Append('/');
            }
            var spacing = new System.Text.StringBuilder();
            for (int c = 1; c < 4; c++) { spacing.Append((first[c] - first[c - 1]).ToString("F1", CultureInfo.InvariantCulture)); if (c < 3) spacing.Append('/'); }
            Metric.Log("[P7ARRIVAL] seed=" + seed + " rings=" + ringSet + " nests=" + Nest.Active.Count + " endedAt=" + gm.PlayTime.ToString("F1", CultureInfo.InvariantCulture)
                + " state=" + gm.State + " firstNativeHq50=" + observer.FirstNativeHq50Seconds.ToString("F1", CultureInfo.InvariantCulture)
                + " cohortFirstEngagement=" + text + " spacing=" + spacing + " stalledWindows=" + observer.StalledWindows);

            // 9차 7단계: 무방어 본부는 10~15분(600~900초)에 무너지는 것이 목표라서 탐침(최대 960초)이 끝나기 전에 게임이 끝날 수 있다.
            // 이 탐침이 재는 것은 네 무리의 첫 교전 시각이므로, 게임이 끝났다면 본부가 무너진 것이어야 하고 그것도 네 번째 무리가 교전한 뒤여야 한다
            // (교전하지 못한 무리는 NaN 이라 아래 범위 단언에서도 걸린다). 8차까지의 '탐침은 방어가 중요해지기 전에 끝난다(Playing)' 를 이 두 단언이 대신한다.
            if (gm.State != GameState.Playing)
            {
                Assert.AreEqual("HeadquartersDestroyed", gm.EndReason.ToString(), "the only acceptable early end is the undefended HQ falling");
                Assert.GreaterOrEqual(gm.PlayTime, first[3], "the HQ may fall (that is the 10..15 minute target) but only after the fourth cohort engaged");
            }
            Assert.That(first[0], Is.InRange(180d, 300d), "the first group arrives in 3..5 minutes");
            for (int c = 1; c < 4; c++) Assert.That(first[c] - first[c - 1], Is.InRange(120d, 240d), "cohort " + c + " follows the previous one in 2..4 minutes");
#else
            Assert.Fail("The arrival probe needs the Editor runner."); yield break;
#endif
        }
    }
}
