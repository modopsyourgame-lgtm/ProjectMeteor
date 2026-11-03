using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 7차 6단계 (6차 독립 검사 M10): 지도 · 인벤토리를 연 상태의 프레임 비용. 6차 고정 부하 시험(적 100 + 건물 50 + 숲)은 월드 디렉터를 끄고 TryPick · 둥지 · 지도 · 가방 UI 를 포함하지 않았다.
    /// 실제 Game 씬(둥지와 숲이 모두 있는 상태, 적 · 침공 · 웨이브는 멈춤)에서 HUD 만 / 가방 열림 / 지도 열림 의 실제 프레임 시간과 프레임당 GC 할당을 같은 조건으로 잰다.
    /// 숫자는 기계마다 다르므로 실패 조건은 '측정이 끝났고 값이 유한하다'뿐이고, 전후 비교와 6차 값과의 비교는 보고서가 한다.
    /// </summary>
    public sealed class Phase7UiOpenPerfPlayTests
    {
        const int Frames = 300, Warmup = 120;
        IInputSource oldInput;
        float oldCapture;
        bool saved;

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (saved) { GameInput.Source = oldInput; Time.captureDeltaTime = oldCapture; }
            yield return GameSceneDecor.UnloadGameScene();
        }

        struct Sample
        {
            public List<float> Ms;
            public List<long> Gc;
        }

        static string Describe(Sample s)
        {
            var sorted = new List<float>(s.Ms); sorted.Sort();
            double mean = 0; foreach (float v in s.Ms) mean += v; mean /= s.Ms.Count;
            long gcSum = 0; foreach (long g in s.Gc) gcSum += g;
            return "frame mean=" + mean.ToString("F3") + "ms p95=" + sorted[(int)(sorted.Count * .95)].ToString("F3") + "ms max=" + sorted[sorted.Count - 1].ToString("F3")
                + "ms; gc=" + (gcSum / (double)s.Gc.Count).ToString("F0") + "B/frame";
        }

        IEnumerator Measure(Sample into, ProfilerRecorder gcRecorder)
        {
            for (int i = 0; i < Warmup; i++) yield return null;
            for (int i = 0; i < Frames; i++)
            {
                yield return null;
                into.Ms.Add(Time.unscaledDeltaTime * 1000f);
                into.Gc.Add(gcRecorder.LastValue);
            }
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator HudOnly_InventoryOpen_MapOpen_FrameTimeAndGc()
        {
#if UNITY_EDITOR
            oldInput = GameInput.Source; oldCapture = Time.captureDeltaTime; saved = true;
            var input = new FakeInput(); GameInput.Source = input; Time.captureDeltaTime = 0;
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            GameManager gm = GameManager.Instance;
            Assert.IsNotNull(gm); Assert.IsNotNull(gm.InventoryUi); Assert.IsNotNull(gm.MapUi);
            GameInput.Source = input; gm.Dev.LockForAutomation(); gm.CursorLockEnabled = false;
            gm.Waves.Running = false; gm.Enemies.Running = false; gm.Invasions.Running = false;
            for (int i = 0; i < 60; i++) yield return null;

            using (ProfilerRecorder gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame"))
            {
                var hud = new Sample { Ms = new List<float>(), Gc = new List<long>() };
                var inventory = new Sample { Ms = new List<float>(), Gc = new List<long>() };
                var map = new Sample { Ms = new List<float>(), Gc = new List<long>() };
                yield return Measure(hud, gc);

                gm.InventoryUi.Open();
                Assert.IsTrue(gm.InventoryUi.IsOpen);
                yield return Measure(inventory, gc);
                gm.InventoryUi.Close();
                yield return null;

                gm.MapUi.Open();
                Assert.IsTrue(gm.MapUi.IsOpen, "the map opens in the default scene");
                yield return Measure(map, gc);
                gm.MapUi.Close();

                Metric.Log("[P7UIPERF] nests=" + Nest.Active.Count + " | hudOnly " + Describe(hud) + " | inventoryOpen " + Describe(inventory) + " | mapOpen " + Describe(map));
                Assert.AreEqual(Frames, map.Ms.Count);
            }
#else
            Assert.Fail("The UI frame-cost measurement needs the Editor runner."); yield break;
#endif
        }
    }
}
