using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;


namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 7차 3단계 (6차 독립 검사 H2): 채집을 누르고 있는 동안의 비용. 실제 Game 씬에서 둥지가 전부 있는 상태(영구 원판 포함)로 숲 스트리밍을 포함해
    /// (1) TryPick 한 번의 시간, (2) 안 누를 때 · 누를 때 · 걸으면서 누를 때의 실제 프레임 시간을 잰다.
    /// 수정 전(둥지 317개, 원판 전수 검사)과 수정 후(고리 40개 + 셀 색인)에 같은 시험을 돌려 [P7GATHER] 줄을 견준다. 이 시험은 두 코드 모두에서 컴파일되도록 새 API 를 쓰지 않는다.
    /// 실패 조건은 '측정이 끝났고 값이 유한하다'뿐이다: 프레임 시간은 기계에 따라 달라서 숫자가 아니라 전후 비교가 목적이다.
    /// </summary>
    public sealed class Phase7GatherPerfPlayTests
    {
        IInputSource oldInput;
        float oldCapture;
        bool saved;

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (saved) { GameInput.Source = oldInput; Time.captureDeltaTime = oldCapture; }
            yield return GameSceneDecor.UnloadGameScene();
        }

        static string Stats(List<float> ms)
        {
            if (ms.Count == 0) return "n=0";
            var sorted = new List<float>(ms); sorted.Sort();
            double mean = 0; foreach (float v in ms) mean += v; mean /= ms.Count;
            return "n=" + ms.Count + " mean=" + mean.ToString("F3") + "ms p95=" + sorted[(int)(sorted.Count * .95)].ToString("F3") + "ms max=" + sorted[sorted.Count - 1].ToString("F3") + "ms";
        }

        IEnumerator Measure(List<float> into, int frames, Action each = null)
        {
            yield return null; yield return null;   // let the new input state settle
            for (int i = 0; i < frames; i++)
            {
                yield return null;
                into.Add(Time.unscaledDeltaTime * 1000f);
                each?.Invoke();
            }
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator HoldingGather_CostsTheSameWhateverTheNestCount_FrameTimeAndTryPickCall()
        {
            yield return RunMeasurement("default");
        }

        IEnumerator RunMeasurement(string label)
        {
#if UNITY_EDITOR
            oldInput = GameInput.Source; oldCapture = Time.captureDeltaTime; saved = true;
            var input = new FakeInput(); GameInput.Source = input; Time.captureDeltaTime = 0;
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            GameManager gm = GameManager.Instance;
            Assert.IsNotNull(gm); Assert.IsNotNull(gm.Player); Assert.IsNotNull(gm.Resources);
            GameInput.Source = input; gm.Dev.LockForAutomation(); gm.CursorLockEnabled = false;
            // Only the gather loop is measured: nothing spawns or attacks, but every nest (and its permanent cleared disc) stays.
            gm.Waves.Running = false; gm.Enemies.Running = false; gm.Invasions.Running = false;
            var gather = gm.Player.GetComponent<GatheringController>();
            Assert.IsNotNull(gather); gather.SelectTool(HeldTool.Gather);
            var rig = gm.Player.GetComponent<PlayerCameraRig>();
            Assert.IsNotNull(rig);
            for (int i = 0; i < 120; i++) yield return null;   // forest streaming and JIT settle
            int nests = Nest.Active.Count;

            // (1) one TryPick call, sweeping the aim around so it does not always hit the same node
            Ray baseRay = rig.AimRay;
            float range = gm.Config.resources.gatherRange;
            int hits = 0;
            for (int i = 0; i < 100; i++) if (gm.Resources.TryPick(baseRay, range, out _)) hits++;   // warm up
            const int Calls = 600;
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < Calls; i++)
            {
                Ray ray = new Ray(baseRay.origin, Quaternion.AngleAxis(i * 7.3f, gm.Player.transform.up) * baseRay.direction);
                if (gm.Resources.TryPick(ray, range, out _)) hits++;
            }
            sw.Stop();
            double microsPerCall = sw.Elapsed.TotalMilliseconds * 1000.0 / Calls;

            // (2) frame times with the loop idle, with the gather button held, and held while walking through the forest
            var idle = new List<float>(); var held = new List<float>(); var walking = new List<float>();
            yield return Measure(idle, 300);
            input.FireHeld = true;
            yield return Measure(held, 300);
            input.Move = new Vector2(0f, 1f);
            yield return Measure(walking, 300);
            input.Move = Vector2.zero; input.FireHeld = false;

            Metric.Log("[P7GATHER] layout=" + label + " nests=" + nests + " loadedCells=" + gm.Resources.LoadedCellCount + " loadedNodes=" + gm.Resources.LoadedNodeCount
                + " tryPickCall=" + microsPerCall.ToString("F1") + "us (calls=" + Calls + " hits=" + hits + ")"
                + " | idle " + Stats(idle) + " | held " + Stats(held) + " | heldWalking " + Stats(walking));
            Assert.Greater(nests, 0);
            Assert.IsFalse(double.IsNaN(microsPerCall) || double.IsInfinity(microsPerCall));
            Assert.AreEqual(300, held.Count);
#else
            Assert.Fail("The gather frame-time measurement needs the Editor runner."); yield break;
#endif
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator HoldingGather_WithTheOldScatteredLayoutOf317Nests_CostsTheSame()
        {
            // 같은 코드, 옛 배치(흩뿌림 317개): 원판 색인 덕분에 채집 홀드 비용이 둥지 수(40 ↔ 317)와 무관한지 견준다. 설정 복사본이라 에셋은 그대로다.
            GameSceneDecor.UseConfig(c => { c.nest.rings = new NestRingConfig[0]; c.nest.count = 317; });
            yield return RunMeasurement("scattered317");
        }
    }
}
