using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 9차 8단계: 9차가 더한 기능의 프레임 비용을 끈 상태와 켠 상태로 같은 조건에서 잰다 (실제 Game 씬, 1280x720 렌더 텍스처, 수직 동기화 끔, 고정 1/60초 시뮬레이션).
    /// 전투 소리(효과음 음량 0 대 1) · 위성(궤도에 3기, 위성 시점) · 샌드박스 창(F7) · 미사일 발사대(0 · 8 · 50기의 그리기 비용).
    /// 소리 · 위성 · 샌드박스는 끔-켬-켬-끔(ABBA)을 두 번(8회) 돌려 시간에 따른 흐름(열 · 캐시)을 상쇄하고 두 주기의 차이로 이 기계의 잡음을 보여 준다.
    /// 발사대는 0 · 8 · 50 · 50 · 8 · 0 을 두 번 돈다.
    /// 숫자는 기계마다 다르므로 실패 조건은 '측정이 끝났고 값이 유한하며 부하가 실제로 있었다'뿐이다. 전후 비교와 7 · 8차 공식 값과의 비교는 보고서가 한다.
    /// 7 · 8차 공식 고정 부하(적 100 + 건물 50 + 숲)는 <see cref="Phase5CombatPerfPlayTests"/> 가 그대로 잰다.
    /// </summary>
    public sealed class Phase9FeatureCostPlayTests
    {
        const int Warmup = 90, Samples = 300;
        const float Dt = 1f / 60f, FixtureHitPoints = 100000f;
        const int FightEnemies = 30;

        GameManager gm;
        IInputSource oldInput;
        int oldVsync, oldFps;
        float oldCapture;
        bool saved;
        RenderTexture target;
        PerfCounters counters;
        GameConfig fixture;
        Camera camera;

        sealed class Run
        {
            public string Cond, Label;
            public bool On;
            public double Mean, Median, P95, Max, Draws, Batches, Triangles, Shadows, ScriptMs, MainMs, GcBytes;
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (saved) { GameInput.Source = oldInput; Time.captureDeltaTime = oldCapture; QualitySettings.vSyncCount = oldVsync; Application.targetFrameRate = oldFps; saved = false; }
            if (camera != null) camera.targetTexture = null;
            if (target != null) { target.Release(); Object.Destroy(target); target = null; }
            counters?.Dispose(); counters = null;
            if (fixture != null) { Object.Destroy(fixture); fixture = null; }
            CombatAudio.SetUserVolume(1f);
            yield return GameSceneDecor.UnloadGameScene();
        }

        static string F(double v) => v.ToString("F3", CultureInfo.InvariantCulture);

        // ── 공통 ──────────────────────────────────────────

        IEnumerator Boot(bool fixtureHitPoints, bool lockDev = true, bool devTools = false)
        {
#if UNITY_EDITOR
            Assert.AreNotEqual(GraphicsDeviceType.Null, SystemInfo.graphicsDeviceType, "실제 그래픽 장치가 필요한 성능 측정");
            oldVsync = QualitySettings.vSyncCount; oldFps = Application.targetFrameRate; oldCapture = Time.captureDeltaTime; oldInput = GameInput.Source; saved = true;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; Time.captureDeltaTime = Dt;
            var input = new FakeInput(); GameInput.Source = input;
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            gm = GameManager.Instance;
            Assert.IsNotNull(gm); Assert.IsNotNull(gm.Headquarters);
            GameInput.Source = input;
            if (lockDev) gm.Dev.LockForAutomation();   // 샌드박스 창 시험만 잠그지 않는다: 창은 개발 도구라 잠그면 열리지 않는다
            gm.CursorLockEnabled = false;
            GameSceneDecor.StopCombat(gm); gm.Waves.Running = false;
            gm.Planet.RotationSpeedDeg = 0;
            gm.PlayerHealth.enabled = false;   // 측정 중 플레이어를 공격 표적으로 만들지 않는다
            if (fixtureHitPoints || devTools)
            {
                // 설정 복사본 (에셋은 그대로). 체력 고정: 7 · 8차 고정 부하와 같은 방식으로 판 도중 아무것도 죽지 않게 한다. 개발 도구: 샌드박스 창이 열리려면 설정에서 켜져 있어야 한다
                fixture = Object.Instantiate(gm.Config);
                if (fixtureHitPoints)
                {
                    for (int i = 0; i < fixture.health.hitPointsByKind.Length; i++) fixture.health.hitPointsByKind[i] = FixtureHitPoints;
                    for (int i = 0; i < fixture.enemy.archetypes.Length; i++) fixture.enemy.archetypes[i].hitPoints = FixtureHitPoints;
                }
                if (devTools) fixture.devTools.enabled = true;
                typeof(GameManager).GetField("config", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(gm, fixture);
            }
            counters = new PerfCounters();
            for (int i = 0; i < 60; i++) yield return null;
#else
            Assert.Fail("The feature-cost measurement needs the Editor runner."); yield break;
#endif
        }

        /// <summary>플레이어 서 있는 곳의 지표 기준 (위, 앞, 오른쪽)</summary>
        void Frame(out Vector3 up, out Vector3 forward, out Vector3 right)
        {
            up = (gm.Player.transform.position - gm.Planet.Center).normalized;
            forward = Vector3.ProjectOnPlane(gm.Player.transform.forward, up);
            if (forward.sqrMagnitude < 1e-6f) forward = Vector3.ProjectOnPlane(Vector3.forward, up);
            forward.Normalize();
            right = Vector3.Cross(up, forward).normalized;
        }

        /// <summary>눈 위치(지표를 따라 eyeAhead 만큼 앞, 지표 위 eyeHeight)에서 지표를 따라 lookAhead 만큼 앞 지표 점을 바라본다. 1280x720 렌더 텍스처</summary>
        void SetupCamera(Vector3 up, Vector3 forward, float eyeAhead, float eyeHeight, float lookAhead)
        {
            camera = gm.MainCamera; Assert.IsNotNull(camera);
            var rig = gm.Player.GetComponent<PlayerCameraRig>(); if (rig != null) rig.enabled = false;
            gm.Player.enabled = false;
            Vector3 eyeDir = PerfGeometry.Offset(gm.Planet, up, eyeAhead, forward);
            Vector3 lookDir = PerfGeometry.Offset(gm.Planet, up, lookAhead, forward);
            Vector3 eye = gm.Planet.Center + eyeDir * (gm.Planet.Radius + eyeHeight);
            Vector3 look = gm.Planet.Center + lookDir * gm.Planet.Radius;
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye, eyeDir));
            camera.fieldOfView = 70;
            target = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32); target.Create(); camera.targetTexture = target;
        }

        IEnumerator MeasureRun(string cond, string label, bool on, Action<Run> done, Action frameHook = null)
        {
            for (int i = 0; i < Warmup; i++) { frameHook?.Invoke(); yield return null; }
            counters.Reset();
            var times = new double[Samples];
            yield return null;
            long previous = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int i = 0; i < Samples; i++)
            {
                frameHook?.Invoke();
                yield return null;
                long now = System.Diagnostics.Stopwatch.GetTimestamp();
                times[i] = (now - previous) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; previous = now;
                counters.Sample();
            }
            FrameStats frame = FrameStats.From(times);
            var run = new Run
            {
                Cond = cond, Label = label, On = on, Mean = frame.Mean, Median = frame.Median, P95 = frame.P95, Max = frame.Max,
                Draws = counters.Read("DrawCalls", Samples).PerFrameMean, Batches = counters.Read("Batches", Samples).PerFrameMean,
                Triangles = counters.Read("Triangles", Samples).PerFrameMean, Shadows = counters.Read("ShadowCasters", Samples).PerFrameMean,
                ScriptMs = counters.Read("ScriptUpdate", Samples).PerFrameMean, MainMs = counters.Read("MainThread", Samples).PerFrameMean,
                GcBytes = counters.Read("GcBytes", Samples).PerFrameMean,
            };
            Assert.That(run.Mean, Is.GreaterThan(0).And.LessThan(double.PositiveInfinity));
            Metric.Log("[P9S8FEATURE] cond=" + cond + " run=" + label + " on=" + on + " meanMs=" + F(run.Mean) + " medianMs=" + F(run.Median) + " p95Ms=" + F(run.P95) + " maxMs=" + F(run.Max)
                + " scriptMs=" + F(run.ScriptMs) + " mainThreadMs=" + F(run.MainMs) + " draws=" + F(run.Draws) + " batches=" + F(run.Batches)
                + " triangles=" + F(run.Triangles) + " shadowCasters=" + F(run.Shadows) + " gcBytesPerFrame=" + F(run.GcBytes));
            done(run);
        }

        /// <summary>끔-켬-켬-끔 을 두 번(8회). set(false/true) 가 상태를 바꾼다. 첫 주기와 둘째 주기의 차이가 이 기계의 측정 잡음을 보여 준다</summary>
        IEnumerator Abba(string cond, Action<bool> set, Action<List<Run>> result)
        {
            bool[] modes = { false, true, true, false, false, true, true, false };
            var runs = new List<Run>();
            for (int i = 0; i < modes.Length; i++)
            {
                set(modes[i]);
                Run r = null;
                yield return MeasureRun(cond, (i + 1) + (modes[i] ? ":ON" : ":OFF"), modes[i], x => r = x);
                runs.Add(r);
            }
            set(false);
            Summarize(cond, runs);
            result?.Invoke(runs);
        }

        static double Avg(List<Run> runs, bool on, Func<Run, double> f)
        {
            double sum = 0; int n = 0;
            foreach (Run r in runs) if (r.On == on) { sum += f(r); n++; }
            return n == 0 ? 0 : sum / n;
        }

        static void Summarize(string cond, List<Run> runs)
        {
            double offMean = Avg(runs, false, r => r.Mean), onMean = Avg(runs, true, r => r.Mean);
            // 주기마다의 차이: 앞 4회(끔 켬 켬 끔)와 뒤 4회
            double c1 = (runs[1].Mean + runs[2].Mean) * .5 - (runs[0].Mean + runs[3].Mean) * .5;
            double c2 = (runs[5].Mean + runs[6].Mean) * .5 - (runs[4].Mean + runs[7].Mean) * .5;
            double offMin = double.MaxValue, offMax = double.MinValue;
            foreach (Run r in runs) if (!r.On) { offMin = Math.Min(offMin, r.Mean); offMax = Math.Max(offMax, r.Mean); }
            Metric.Log("[P9S8FEATURE_SUM] cond=" + cond + " offMeanMs=" + F(offMean) + " onMeanMs=" + F(onMean) + " deltaMs=" + F(onMean - offMean)
                + " cycle1DeltaMs=" + F(c1) + " cycle2DeltaMs=" + F(c2) + " offRunRangeMs=" + F(offMax - offMin)
                + " offMedianMs=" + F(Avg(runs, false, r => r.Median)) + " onMedianMs=" + F(Avg(runs, true, r => r.Median))
                + " offP95Ms=" + F(Avg(runs, false, r => r.P95)) + " onP95Ms=" + F(Avg(runs, true, r => r.P95))
                + " offScriptMs=" + F(Avg(runs, false, r => r.ScriptMs)) + " onScriptMs=" + F(Avg(runs, true, r => r.ScriptMs))
                + " offMainThreadMs=" + F(Avg(runs, false, r => r.MainMs)) + " onMainThreadMs=" + F(Avg(runs, true, r => r.MainMs))
                + " offDraws=" + F(Avg(runs, false, r => r.Draws)) + " onDraws=" + F(Avg(runs, true, r => r.Draws))
                + " offTriangles=" + F(Avg(runs, false, r => r.Triangles)) + " onTriangles=" + F(Avg(runs, true, r => r.Triangles))
                + " offShadowCasters=" + F(Avg(runs, false, r => r.Shadows)) + " onShadowCasters=" + F(Avg(runs, true, r => r.Shadows))
                + " offGcBytes=" + F(Avg(runs, false, r => r.GcBytes)) + " onGcBytes=" + F(Avg(runs, true, r => r.GcBytes)));
        }

        // ── 1. 전투 소리 ───────────────────────────────────

        [UnityTest, Timeout(600000)]
        public IEnumerator CombatSounds_VolumeZeroVersusOne_DuringAFightWithPoweredDefenses()
        {
#if UNITY_EDITOR
            yield return Boot(true);
            Frame(out Vector3 up, out Vector3 forward, out Vector3 right);
            // 방어 시설 40기 (포탑 · 레이저 · 미사일 발사대 …)와 송전탑 전력망. 플레이어 앞 60m 에서 시작한다
            PerfCluster cluster = PerfCluster.Build(gm, gm.Planet, up, forward, right, 9f, 60f);
            Metric.Log("[P9S8FEATURE] cond=Sound setup " + cluster.Describe() + "; transmitter pairs connected=" + cluster.PairsConnected);
            // 클러스터 앞 80~120m 에 높은 체력의 적 30마리 (거미 · 곤충 번갈아). 카메라는 방어 시설 뒤쪽에서 지켜본다
            for (int i = 0; i < FightEnemies; i++)
            {
                float ahead = 60f + 80f + (i / 10) * 20f, side = (i % 10 - 4.5f) * 12f;
                Vector3 dir = PerfGeometry.Offset(gm.Planet, PerfGeometry.Offset(gm.Planet, up, ahead, forward), side, right);
                Enemy e = Enemy.Spawn(gm, (EnemyKind)(i % 2), gm.Planet, gm.Planet.transform.InverseTransformDirection(dir));
                Assert.IsNotNull(e);
            }
            Assert.AreEqual(FightEnemies, Enemy.Active.Count);
            SetupCamera(up, forward, 0f, 25f, 75f);
            CombatAudio audio = CombatAudio.Instance;
            Assert.IsNotNull(audio, "전투 소리 재생기가 Game 씬에 있다");
            CombatAudio.SetUserVolume(1f);
            for (int i = 0; i < 240; i++) yield return null;   // 교전이 자리 잡을 때까지
            int requestedBefore = 0; foreach (CombatSound k in Enum.GetValues(typeof(CombatSound))) requestedBefore += audio.Requested(k);
            Metric.Log("[P9S8FEATURE] cond=Sound setup audio listener=" + audio.HasListener + " oneShotVoices=" + audio.OneShotVoiceCount + " loopVoices=" + audio.LoopVoiceCount
                + " requestedSoFar=" + requestedBefore + " activeLoops=" + audio.ActiveLoops() + " enemiesAlive=" + Enemy.Active.Count
                + " audioSampleRate=" + AudioSettings.GetConfiguration().sampleRate + "Hz");
            yield return Abba("Sound", on => CombatAudio.SetUserVolume(on ? 1f : 0f), null);
            CombatAudio.SetUserVolume(1f);
            int requested = 0, played = 0, culled = 0, noListener = 0;
            foreach (CombatSound k in Enum.GetValues(typeof(CombatSound))) { requested += audio.Requested(k); played += audio.Played(k); culled += audio.CulledFar(k); noListener += audio.NoListener(k); }
            Metric.Log("[P9S8FEATURE] cond=Sound after requested=" + requested + " played=" + played + " culledFar=" + culled + " noListener=" + noListener + " activeLoops=" + audio.ActiveLoops());
            Assert.Greater(requested - requestedBefore, 0, "켠 판 동안 방어 시설이 실제로 소리를 요청했다 (부하가 있었다)");
            Assert.Greater(played, 0, "소리가 실제로 재생됐다");
#else
            yield break;
#endif
        }

        // ── 2. 위성 ───────────────────────────────────────

        [UnityTest, Timeout(600000)]
        public IEnumerator Satellites_ThreeInOrbit_AndTheSatelliteViewVersusTheGlobe()
        {
#if UNITY_EDITOR
            yield return Boot(false);
            Frame(out Vector3 up, out Vector3 forward, out Vector3 right);
            SetupCamera(up, forward, -10f, 6f, 40f);
            // 궤도 위성: 3기를 쏜 뒤 위성 오브젝트를 끄고(끔) 켜는(켬) 것을 번갈아 잰다. 위성이 하는 일은 LateUpdate 한 번과 작은 모델 그리기뿐이다. 지도는 닫혀 있다
            Vector3 padDir = PerfGeometry.Offset(gm.Planet, up, 14f, forward);
            LaunchPad pad = GameSceneDecor.Spawn<LaunchPad>(gm, gm.Catalog.launchPadPrefab, padDir);
            Assert.IsNotNull(pad);
            ResourceCost cost = gm.Satellites.LaunchCost;
            TestWorld.Fund(gm.Wallet, cost.Wood * 3, cost.Ore * 3);
            for (int i = 0; i < 3; i++) Assert.IsTrue(gm.Satellites.TryLaunch(pad, gm.Player, out string reason), reason);
            Assert.IsNotNull(gm.Satellites.Get(2), "위성 3기");
            yield return Abba("SatelliteOrbit", on => { for (int i = 0; i < 3; i++) gm.Satellites.Get(i).gameObject.SetActive(on); }, null);
            for (int i = 0; i < 3; i++) gm.Satellites.Get(i).gameObject.SetActive(true);
            // 위성 시점: 지도를 열고 목표 지정 중 지구본(꺼짐) 대 위성 1 시점(켜짐)
            MapController map = gm.MapUi;
            map.Open(); yield return null; yield return null;
            map.ToggleStrike(); yield return null;
            Assert.IsTrue(map.IsOpen);
            yield return Abba("SatelliteView", on =>
            {
                if (on) Assert.IsTrue(map.EnterSatelliteView(0)); else map.ExitSatelliteView();
            }, null);
            map.ExitSatelliteView(); map.Close();
#else
            yield break;
#endif
        }

        // ── 3. 샌드박스 창 ─────────────────────────────────

        [UnityTest, Timeout(600000)]
        public IEnumerator SandboxPanel_ClosedVersusOpen_F7()
        {
#if UNITY_EDITOR
            yield return Boot(false, false, true);   // 샌드박스 창은 개발 도구라 자동 측정 잠금을 걸지 않고 설정의 개발 도구를 켜 둔다 (창 자체의 비용만 잰다)
            Frame(out Vector3 up, out Vector3 forward, out Vector3 right);
            SetupCamera(up, forward, -10f, 6f, 40f);
            Assert.IsNotNull(gm.SandboxUi, "에디터 플레이에는 샌드박스 창이 있다");
            yield return Abba("Sandbox", on => { if (on) { if (!gm.SandboxUi.IsOpen) Assert.IsTrue(gm.SandboxUi.Open()); } else gm.SandboxUi.Close(); }, null);
            gm.SandboxUi.Close();
#else
            yield break;
#endif
        }

        // ── 4. 미사일 발사대 그리기 비용 ────────────────────

        [UnityTest, Timeout(600000)]
        public IEnumerator MissileLaunchers_ZeroEightAndFifty_DrawCost()
        {
#if UNITY_EDITOR
            yield return Boot(false);
            Frame(out Vector3 up, out Vector3 forward, out Vector3 right);
            GameObject prefab = gm.Catalog.GetBuildingPrefab(BuildingKind.MissileLauncher, 1);
            Assert.IsNotNull(prefab);
            const int Count = 50;
            var launchers = new MissileLauncher[Count];
            for (int i = 0; i < Count; i++)
            {
                float ahead = 40f + (i / 10) * 9f, side = (i % 10 - 4.5f) * 9f;
                Vector3 dir = PerfGeometry.Offset(gm.Planet, PerfGeometry.Offset(gm.Planet, up, ahead, forward), side, right);
                launchers[i] = GameSceneDecor.Spawn<MissileLauncher>(gm, prefab, dir);
                Assert.IsNotNull(launchers[i]);
            }
            int renderers = launchers[0].GetComponentsInChildren<Renderer>(false).Length;
            int tris = 0; foreach (MeshFilter mf in launchers[0].GetComponentsInChildren<MeshFilter>(false)) if (mf.sharedMesh != null) tris += mf.sharedMesh.triangles.Length / 3;
            Metric.Log("[P9S8FEATURE] cond=Launchers setup launchers=" + Count + " renderersPerLauncher=" + renderers + " trianglesPerLauncher=" + tris + " tubes=" + launchers[0].TubeCount);
            SetupCamera(up, forward, 0f, 22f, 62f);
            // 0 · 8 · 50 · 50 · 8 · 0 을 두 번 (앞뒤 대칭이라 흐름이 상쇄된다)
            int[] counts = { 0, 8, 50, 50, 8, 0, 0, 8, 50, 50, 8, 0 };
            var runs = new List<Run>();
            for (int step = 0; step < counts.Length; step++)
            {
                for (int i = 0; i < Count; i++) launchers[i].gameObject.SetActive(i < counts[step]);
                Run r = null;
                yield return MeasureRun("Launchers" + counts[step], (step + 1) + ":" + counts[step], counts[step] > 0, x => r = x);
                runs.Add(r);
            }
            Run zero = AverageOf(runs, 0), eight = AverageOf(runs, 8), fifty = AverageOf(runs, 50);
            Metric.Log("[P9S8FEATURE_SUM] cond=Launchers zeroMeanMs=" + F(zero.Mean) + " eightMeanMs=" + F(eight.Mean) + " fiftyMeanMs=" + F(fifty.Mean)
                + " eightDeltaMs=" + F(eight.Mean - zero.Mean) + " fiftyDeltaMs=" + F(fifty.Mean - zero.Mean)
                + " cycle1FiftyDeltaMs=" + F((runs[2].Mean + runs[3].Mean) * .5 - (runs[0].Mean + runs[5].Mean) * .5)
                + " cycle2FiftyDeltaMs=" + F((runs[8].Mean + runs[9].Mean) * .5 - (runs[6].Mean + runs[11].Mean) * .5)
                + " zeroRunRangeMs=" + F(Math.Max(Math.Max(runs[0].Mean, runs[5].Mean), Math.Max(runs[6].Mean, runs[11].Mean)) - Math.Min(Math.Min(runs[0].Mean, runs[5].Mean), Math.Min(runs[6].Mean, runs[11].Mean)))
                + " zeroMedianMs=" + F(zero.Median) + " eightMedianMs=" + F(eight.Median) + " fiftyMedianMs=" + F(fifty.Median)
                + " zeroP95Ms=" + F(zero.P95) + " eightP95Ms=" + F(eight.P95) + " fiftyP95Ms=" + F(fifty.P95)
                + " zeroDraws=" + F(zero.Draws) + " eightDraws=" + F(eight.Draws) + " fiftyDraws=" + F(fifty.Draws)
                + " zeroTriangles=" + F(zero.Triangles) + " eightTriangles=" + F(eight.Triangles) + " fiftyTriangles=" + F(fifty.Triangles)
                + " zeroShadowCasters=" + F(zero.Shadows) + " eightShadowCasters=" + F(eight.Shadows) + " fiftyShadowCasters=" + F(fifty.Shadows)
                + " zeroScriptMs=" + F(zero.ScriptMs) + " eightScriptMs=" + F(eight.ScriptMs) + " fiftyScriptMs=" + F(fifty.ScriptMs));
            Assert.Greater(fifty.Triangles, zero.Triangles, "발사대 50기가 실제로 그려졌다");
#else
            yield break;
#endif
        }

        // ── 4b. 발사대 수십 기 + 지상 적 수백 마리 (스크립트 비용: 표적 고르기 · 직사 가림 · 발사) ─────────

        /// <summary>
        /// 5단계가 8단계로 미룬 조건: 전력이 들어온 미사일 발사대 0 · 8 · 50기가 높은 체력의 지상 적 300마리(발사대 120~240m 앞, 숲 가림 검사 포함)를 계속 쏜다.
        /// 발사대 오브젝트를 끄고 켜서 같은 장면의 프레임 · 스크립트 갱신 시간 차이를 잰다 (0 · 8 · 50 · 50 · 8 · 0). 적은 계속 시뮬레이션하고 발사대가 쏜 미사일 수도 남긴다.
        /// </summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator Launchers_FiftyPoweredLaunchersAndThreeHundredGroundEnemies_FrameAndScriptCost()
        {
#if UNITY_EDITOR
            yield return Boot(true);
            Frame(out Vector3 up, out Vector3 forward, out Vector3 right);
            GameObject launcherPrefab = gm.Catalog.GetBuildingPrefab(BuildingKind.MissileLauncher, 1);
            GameObject pylonPrefab = gm.Catalog.GetBuildingPrefab(BuildingKind.Pylon, 1);
            GameObject extractorPrefab = gm.Catalog.GetBuildingPrefab(BuildingKind.ExtractorTier3, 1);
            Assert.IsNotNull(launcherPrefab); Assert.IsNotNull(pylonPrefab); Assert.IsNotNull(extractorPrefab);
            const int Count = 50, Enemies = 300;
            fixture.enemy.maxActive = Enemies + 100;   // 기본 동시 개체 상한(200)을 넘겨 300마리를 세운다 (설정 복사본, 에셋은 그대로)
            var launchers = new MissileLauncher[Count];
            for (int i = 0; i < Count; i++)
            {
                float ahead = 40f + (i / 10) * 9f, side = (i % 10 - 4.5f) * 9f;
                launchers[i] = GameSceneDecor.Spawn<MissileLauncher>(gm, launcherPrefab, PerfGeometry.Offset(gm.Planet, PerfGeometry.Offset(gm.Planet, up, ahead, forward), side, right));
                Assert.IsNotNull(launchers[i]);
            }
            // 송전탑 3개가 반경 60m 안을 하나의 전력망으로 잇고, 추출기 14기가 전력을 낸다 (발사대 50기의 상시 전력 700)
            for (int i = 0; i < 3; i++)
                Assert.IsNotNull(GameSceneDecor.Spawn<Building>(gm, pylonPrefab, PerfGeometry.Offset(gm.Planet, PerfGeometry.Offset(gm.Planet, up, 58f, forward), (i - 1) * 25f, right)));
            for (int i = 0; i < 14; i++)
                Assert.IsNotNull(GameSceneDecor.Spawn<Building>(gm, extractorPrefab, PerfGeometry.Offset(gm.Planet, PerfGeometry.Offset(gm.Planet, up, 22f, forward), (i - 6.5f) * 8f, right)));
            gm.Power.MarkLinksDirty(); gm.Power.Refresh();
            // 지상 적 300마리: 발사대 격자 앞 120~240m (20열 x 15줄, 8m 간격)
            int skipped = 0;
            for (int i = 0; i < Enemies; i++)
            {
                float ahead = 40f + 120f + (i / 20) * 8f, side = (i % 20 - 9.5f) * 8f;
                Enemy spawned = null;
                // 나무 · 건물에 막힌 자리는 Spawn 이 null 을 돌려준다: 옆으로 조금씩 옮겨 다시 시도한다
                for (int attempt = 0; attempt < 10 && spawned == null; attempt++)
                {
                    float shiftAhead = attempt == 0 ? 0f : ((attempt % 2 == 0 ? 1 : -1) * (1 + attempt / 2) * 1.3f), shiftSide = attempt == 0 ? 0f : ((attempt % 3 - 1) * (1 + attempt / 3) * 1.3f);
                    Vector3 dir = PerfGeometry.Offset(gm.Planet, PerfGeometry.Offset(gm.Planet, up, ahead + shiftAhead, forward), side + shiftSide, right);
                    spawned = Enemy.Spawn(gm, (EnemyKind)(i % 2), gm.Planet, gm.Planet.transform.InverseTransformDirection(dir));
                }
                if (spawned == null) skipped++;
            }
            Metric.Log("[P9S8FEATURE] cond=LauncherLoad setup enemiesSpawned=" + Enemy.Active.Count + " skippedBlockedSpots=" + skipped);
            Assert.GreaterOrEqual(Enemy.Active.Count, Enemies * 9 / 10, "지상 적이 거의 다 놓였다");
            SetupCamera(up, forward, 0f, 22f, 62f);
            for (int i = 0; i < Count; i++) launchers[i].gameObject.SetActive(true);
            for (int i = 0; i < 120; i++) yield return null;
            float satisfaction = launchers[0].PowerSatisfaction;
            Metric.Log("[P9S8FEATURE] cond=LauncherLoad setup launchers=" + Count + " enemies=" + Enemy.Active.Count + " powerSatisfaction=" + F(satisfaction) + " missilesInFlight=" + Missile.Active.Count);
            int[] counts = { 0, 8, 50, 50, 8, 0 };
            var runs = new List<Run>();
            var inFlight = new List<int>();
            // 진단용(선택): METEOR_PROFILE_RAW=<경로 앞부분> 이면 0기 회차와 50기 첫 회차를 프로파일러 이진 기록(<앞부분>_0.raw · <앞부분>_50.raw)으로 남긴다.
            // Tools 의 Phase9ProfileReport 가 읽는다. 변수가 없으면 아무것도 하지 않는다.
            string rawPrefix = Environment.GetEnvironmentVariable("METEOR_PROFILE_RAW");
            for (int step = 0; step < counts.Length; step++)
            {
                for (int i = 0; i < Count; i++) launchers[i].gameObject.SetActive(i < counts[step]);
                bool profile = !string.IsNullOrEmpty(rawPrefix) && (step == 0 || step == 2);
                if (profile)
                {
                    UnityEngine.Profiling.Profiler.logFile = rawPrefix + "_" + counts[step] + ".raw"; UnityEngine.Profiling.Profiler.enableBinaryLog = true;
                    UnityEngine.Profiling.Profiler.maxUsedMemory = 1 << 29; UnityEngine.Profiling.Profiler.enabled = true;
                }
                Run r = null;
                yield return MeasureRun("LauncherLoad" + counts[step], (step + 1) + ":" + counts[step], counts[step] > 0, x => r = x);
                if (profile) { UnityEngine.Profiling.Profiler.enabled = false; UnityEngine.Profiling.Profiler.enableBinaryLog = false; UnityEngine.Profiling.Profiler.logFile = ""; }
                runs.Add(r);
                inFlight.Add(Missile.Active.Count);
                Metric.Log("[P9S8FEATURE] cond=LauncherLoad run=" + (step + 1) + ":" + counts[step] + " missilesInFlightAtEnd=" + Missile.Active.Count + " enemiesAlive=" + Enemy.Active.Count);
            }
            Run zero = AverageOf(runs, "LauncherLoad0"), eight = AverageOf(runs, "LauncherLoad8"), fifty = AverageOf(runs, "LauncherLoad50");
            Metric.Log("[P9S8FEATURE_SUM] cond=LauncherLoad zeroMeanMs=" + F(zero.Mean) + " eightMeanMs=" + F(eight.Mean) + " fiftyMeanMs=" + F(fifty.Mean)
                + " eightDeltaMs=" + F(eight.Mean - zero.Mean) + " fiftyDeltaMs=" + F(fifty.Mean - zero.Mean)
                + " zeroP95Ms=" + F(zero.P95) + " eightP95Ms=" + F(eight.P95) + " fiftyP95Ms=" + F(fifty.P95)
                + " zeroMaxMs=" + F(zero.Max) + " eightMaxMs=" + F(eight.Max) + " fiftyMaxMs=" + F(fifty.Max)
                + " zeroScriptMs=" + F(zero.ScriptMs) + " eightScriptMs=" + F(eight.ScriptMs) + " fiftyScriptMs=" + F(fifty.ScriptMs)
                + " zeroDraws=" + F(zero.Draws) + " eightDraws=" + F(eight.Draws) + " fiftyDraws=" + F(fifty.Draws)
                + " zeroGcBytes=" + F(zero.GcBytes) + " eightGcBytes=" + F(eight.GcBytes) + " fiftyGcBytes=" + F(fifty.GcBytes)
                + " powerSatisfaction=" + F(satisfaction) + " missilesInFlightAtRunEnds=" + string.Join("/", inFlight));
            Assert.Greater(fifty.Draws, zero.Draws, "발사대 50기가 실제로 그려졌다");
#else
            yield break;
#endif
        }

        // ── 5. HUD 위도 · 경도 글자 (고정 부하의 프레임당 GC 증가 원인 후보 확인) ─────────

        /// <summary>
        /// 9차 3단계의 HUD 위도 · 경도 글자는 표시 단위 0.01도가 바뀔 때만 문자열을 다시 만든다. 7 · 8차 공식 고정 부하의 시점은 프레임마다 4m 움직여 매 프레임 단위가 바뀐다 -
        /// 그래서 서 있을 때(0m) · 걸을 때(프레임당 0.1m, 약 6m/s) · 고정 부하 속도(프레임당 4m)의 프레임당 GC 를 같은 장면에서 잰다.
        /// </summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator HudCoordinates_StandingWalkingAndTheFixedLoadViewerSpeed_GcPerFrame()
        {
#if UNITY_EDITOR
            yield return Boot(false);
            Frame(out Vector3 up, out Vector3 forward, out Vector3 right);
            SetupCamera(up, forward, -10f, 6f, 40f);
            float[] stepMeters = { 0f, .1f, 4f, 4f, .1f, 0f, 0f, .1f, 4f, 4f, .1f, 0f };
            float travelled = 0f, step = 0f; int direction = 1;
            Action move = () =>
            {
                if (step <= 0f) return;
                travelled += step * direction;
                if (travelled > 360f) { travelled = 360f; direction = -1; } else if (travelled < -360f) { travelled = -360f; direction = 1; }
                gm.Player.PlaceOnSurface(gm.Planet, PerfGeometry.Offset(gm.Planet, up, travelled, forward));
            };
            var runs = new List<Run>();
            for (int i = 0; i < stepMeters.Length; i++)
            {
                step = stepMeters[i];
                Run r = null;
                yield return MeasureRun("HudMove" + stepMeters[i].ToString("0.0", CultureInfo.InvariantCulture), (i + 1) + ":" + stepMeters[i], step > 0f, x => r = x, move);
                runs.Add(r);
            }
            Run stand = AverageOf(runs, "HudMove0.0"), walk = AverageOf(runs, "HudMove0.1"), fast = AverageOf(runs, "HudMove4.0");
            Metric.Log("[P9S8FEATURE_SUM] cond=HudCoordinates standMeanMs=" + F(stand.Mean) + " walkMeanMs=" + F(walk.Mean) + " fastMeanMs=" + F(fast.Mean)
                + " standGcBytes=" + F(stand.GcBytes) + " walkGcBytes=" + F(walk.GcBytes) + " fastGcBytes=" + F(fast.GcBytes)
                + " walkGcDelta=" + F(walk.GcBytes - stand.GcBytes) + " fastGcDelta=" + F(fast.GcBytes - stand.GcBytes)
                + " standScriptMs=" + F(stand.ScriptMs) + " walkScriptMs=" + F(walk.ScriptMs) + " fastScriptMs=" + F(fast.ScriptMs));
            Assert.Greater(runs.Count, 0);
#else
            yield break;
#endif
        }

        /// <summary>발사대 수가 같은 회차들의 평균 (Cond = "Launchers" + 수)</summary>
        static Run AverageOf(List<Run> runs, int launcherCount) => AverageOf(runs, "Launchers" + launcherCount);

        static Run AverageOf(List<Run> runs, string cond)
        {
            var picked = new List<Run>();
            foreach (Run r in runs) if (r.Cond == cond) picked.Add(r);
            Assert.Greater(picked.Count, 0);
            double n = picked.Count;
            var sum = new Run { Cond = cond };
            foreach (Run r in picked)
            {
                sum.Mean += r.Mean / n; sum.Median += r.Median / n; sum.P95 += r.P95 / n; sum.Max = Math.Max(sum.Max, r.Max);
                sum.Draws += r.Draws / n; sum.Batches += r.Batches / n; sum.Triangles += r.Triangles / n; sum.Shadows += r.Shadows / n;
                sum.ScriptMs += r.ScriptMs / n; sum.MainMs += r.MainMs / n; sum.GcBytes += r.GcBytes / n;
            }
            return sum;
        }
    }
}
