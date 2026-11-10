using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 최종 성능 측정 (2차 P단계): 게임 규칙/수치를 바꾸지 않고 시점 5곳 x 세계 구성 2개의 프레임 시간을 잰다.
    /// 시점: (A) 행성 표면 플레이어 시점(수평선) (B) 행성 표면에서 낮은 궤도 소행성을 올려다봄 (C) 낮은 궤도 소행성 L1 위에 서 있음 (D) 낮은 궤도(반지름 8500m) 궤도 시점 (E) 높은 궤도(반지름 12000m) 궤도 시점.
    /// 구성: (1) 기본 세계 = 건물 없음 + 소행성 5개 + HUD (2) 부하 세계 = 기본 + 플레이어 근처 건물 40개 + 비행 중 웨이브 운석 60개(레이더 3개가 탐지/낙하 지점 표시를 띄움).
    /// 방법은 1B/7단계(PlanetPerformancePlayTests)와 같다: Game 씬을 그래픽 모드 배치 실행으로 불러 카메라를 1280x720 RenderTexture 에 연결하고 vSync 를 끄고,
    /// 회차마다 워밍업 120프레임을 버린 뒤 600프레임의 Time.unscaledDeltaTime 을 잰다. 시점/구성마다 3회. 월드 시간은 흐른다(소행성 공전 · 운석 낙하 · 행성 자전).
    /// 회차의 독립성: 회차를 시작할 때마다 게임 진행 시간 · 행성 자전 각도 · 운석 고도/목표를 같은 값으로 되돌린다(같은 시드).
    /// 소행성 영향: 시점 (A)(D)(E)는 소행성 5개를 켠 세계와 끈 세계(SetActive(false))를 회차마다 번갈아 잰다.
    /// 판정은 '측정이 실행되었고 프레임 수가 맞고 값이 유한하다' 수준뿐이다(성능 합격선을 만들지 않는다). 평균 33.3ms(30fps)를 넘으면 실패 대신 METRIC 에 경고를 남긴다.
    /// 그래픽 장치가 Null(-NoGraphics)이면 의미가 없으므로 Ignore 하고 METRIC 으로 건너뛴 사실을 남긴다.
    /// </summary>
    public class FinalPerformancePlayTests
    {
        const int Width = 1280;
        const int Height = 720;
        const int Warmup = 120;
        const int Frames = 600;
        const int Runs = 3;
        const double WarnMeanMs = 1000.0 / 30.0;
        const string ScenePath = "Assets/Scenes/Game.unity";
        const int MeteorSeed = 20240131;
        
        enum View { A, B, C, D, E, R }

        sealed class Ctx
        {
            public View View;
            public string Label;
            public GameManager Gm;
            public Camera Cam;
            public Planet Planet;
            public PlayerController Player;
            public PlayerCameraRig PlayerRig;
            public HudView Hud;
            public PlanetSurface Surface;
            public RenderTexture Rt;
            public PerfCounters Counters;
            public PerfViewRig FreeRig;
            public PerfCluster Cluster;
            public PerfMeteors Meteors;
            public double Spin0;
            public double PlayTime0;
            public Vector3 SpawnUp, SpawnUpLocal, SpawnForward, SpawnRight;
            public bool AsteroidControl;
            public CelestialBody ClusterBody;
            public Func<Vector3> MeteorCenterLocal;
            public float MeteorRadius = 500f;
            public string Geometry = "";
            public bool OnlyBase;
            public bool MeshControl;
            public readonly List<MeshRenderer> AsteroidRenderers = new List<MeshRenderer>();
            public string BaseName = "기본 세계";
        }

        sealed class RunData
        {
            public string Config;
            public int WorldKind; // 0 = 소행성 5개 켬, 1 = 끔(SetActive false), 2 = 켠 채 시각 메시만 끔 (참고 시점 R 만)
            public int Index;
            public FrameStats Stats;
            public readonly Dictionary<string, PerfCounters.Reading> Counters = new Dictionary<string, PerfCounters.Reading>();
            public double UsSetPass, UsDrawCalls, UsBatches, UsTriangles, UsVertices, UsShadowCasters; // UnityEditor.UnityStats 의 프레임당 평균
            public int GcCollections;
            public int Chunks, ChunkTriangles;
            public double SurfaceUpdateMeanMs, SurfaceUpdateMaxMs, SurfaceSelectMeanMs;
            public int Selections;
            public int Detected, ImpactMarkers, HudMarkers, HudMarkersVisible, MeteorsAlive;
            public float Luma = -1f;
            public double TimingCpuMean = -1.0, TimingGpuMean = -1.0; // FrameTimingManager 의 CPU/GPU 프레임 시간 평균 (표본이 없으면 -1)
            public int TimingSamples;
        }

        Ctx ctx;
        bool settingsSaved;
        int savedVSync, savedTargetFrameRate;

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (ctx != null)
            {
                if (ctx.Cam != null) ctx.Cam.targetTexture = null;
                if (ctx.Rt != null)
                {
                    ctx.Rt.Release();
                    Object.Destroy(ctx.Rt);
                    ctx.Rt = null;
                }
                if (ctx.Counters != null)
                {
                    ctx.Counters.Dispose();
                    ctx.Counters = null;
                }
                ctx = null;
            }
            if (settingsSaved)
            {
                QualitySettings.vSyncCount = savedVSync;
                Application.targetFrameRate = savedTargetFrameRate;
                settingsSaved = false;
            }
            yield return GameSceneDecor.UnloadGameScene();
        }

        // ── 시점 5곳 ────────────────────────────────────────────

        [UnityTest]
        [Timeout(1500000)]
        public IEnumerator ViewA_PlanetSurface_PlayerLookingAtTheHorizon()
        {
            yield return MeasureView(View.A);
        }

        [UnityTest]
        [Timeout(1500000)]
        public IEnumerator ViewB_PlanetSurface_LookingUpAtALowOrbitAsteroid()
        {
            yield return MeasureView(View.B);
        }

        [UnityTest]
        [Timeout(1500000)]
        public IEnumerator ViewC_StandingOnTheLowOrbitAsteroidL1_PlanetBigInTheSky()
        {
            yield return MeasureView(View.C);
        }

        [UnityTest]
        [Timeout(1500000)]
        public IEnumerator ViewD_LowOrbit8500m_BesideAnAsteroidLookingAtThePlanet()
        {
            yield return MeasureView(View.D);
        }

        [UnityTest]
        [Timeout(1500000)]
        public IEnumerator ViewE_HighOrbit12000m_BesideAnAsteroidLookingAtThePlanet()
        {
            yield return MeasureView(View.E);
        }

        /// <summary>
        /// 에셋 연결 6단계: 건물 50개 + 운석 100개의 프레임 시간을 2차 P단계의 부하 세계(건물 40 + 운석 60)와 같은 조건(시점 A, 같은 배치 방법, 같은 회차 방법)에서 번갈아 3회씩 잰다.
        /// 기본 세계(건물 · 운석 없음) -> P단계 부하(40 / 60) -> 이번 부하(50 / 100) 순서로 회차마다 월드를 다시 만든다 (건물은 9m 격자, 규칙을 거치지 않고 직접 세운다 - P단계와 같다).
        /// 건물 모델은 부품을 재질별로 합친 프리팹이다 (ModelCombiner).
        /// </summary>
        [UnityTest]
        [Timeout(1500000)]
        public IEnumerator ViewA_FiftyBuildingsAndHundredMeteors_ComparedWithThePStageLoad()
        {
#if UNITY_EDITOR
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Metric.Log("건물 50 + 운석 100 측정: 건너뜀 - 그래픽 장치가 Null(-NoGraphics)이라 렌더 프레임 시간이 무의미하다");
                Assert.Ignore("렌더 프레임 시간은 실제 GPU 렌더(그래픽 모드)에서만 의미가 있다");
            }

            ctx = new Ctx { View = View.A };
            Ctx c = ctx;
            yield return Setup(c, View.A);
            LogEnvironment(c);

            string[] names = { "기본 세계(건물 0 · 운석 0)", "P단계 부하(건물 40 · 운석 60)", "이번 부하(건물 50 · 운석 100)" };
            var results = new List<RunData>[names.Length];
            var alive = new List<int>[names.Length];
            for (int i = 0; i < names.Length; i++) { results[i] = new List<RunData>(); alive[i] = new List<int>(); }
            for (int rep = 0; rep < Runs; rep++)
            {
                for (int cond = 0; cond < names.Length; cond++)
                {
                    // 월드를 다시 만든다: 앞 조건의 건물 · 운석을 치우고 이 조건 것을 세운다
                    if (c.Cluster != null)
                    {
                        foreach (Building b in c.Cluster.Buildings) if (b != null) Object.DestroyImmediate(b.gameObject);
                    }
                    if (c.Meteors != null)
                    {
                        foreach (Meteor m in c.Meteors.Items) if (m != null) Object.DestroyImmediate(m.gameObject);
                    }
                    c.Cluster = null;
                    c.Meteors = null;
                    if (cond == 1)
                    {
                        c.Cluster = PerfCluster.Build(c.Gm, c.ClusterBody, c.SpawnUp, c.SpawnForward, c.SpawnRight, 9f, 30f);
                        c.Meteors = PerfMeteors.Spawn(c.Gm);
                    }
                    else if (cond == 2)
                    {
                        c.Cluster = PerfCluster.Build(c.Gm, c.ClusterBody, c.SpawnUp, c.SpawnForward, c.SpawnRight, 9f, 30f, PerfCluster.Rows50);
                        c.Meteors = PerfMeteors.Spawn(c.Gm, 70, 30);
                    }
                    ResetState(c);
                    for (int i = 0; i < 3; i++) yield return null;
                    var run = new RunData { Config = names[cond], WorldKind = 0, Index = rep + 1 };
                    yield return MeasureRun(c, run, rep == 0 ? "P6_A_" + cond : null);
                    results[cond].Add(run);
                    alive[cond].Add(c.Meteors != null ? c.Meteors.AliveCount : 0);
                    Metric.Log($"건물 50 + 운석 100 측정 회차 [{names[cond]}] {rep + 1}/{Runs}회: 프레임 시간 평균 {run.Stats.Mean:F3}ms ({FrameStats.Fps(run.Stats.Mean):F1} fps) / 중앙값 {run.Stats.Median:F3}ms / 95% {run.Stats.P95:F3}ms / 최대 {run.Stats.Max:F3}ms, 드로우콜 {run.UsDrawCalls:F0} · 그림자 캐스터 {run.UsShadowCasters:F0} · 삼각형 {run.UsTriangles:F0}, 회차 끝 살아 있는 운석 {alive[cond][rep]}개");
                }
            }

            double[] mean = new double[names.Length], median = new double[names.Length], draws = new double[names.Length];
            for (int cond = 0; cond < names.Length; cond++)
            {
                foreach (RunData r in results[cond])
                {
                    mean[cond] += r.Stats.Mean / Runs;
                    median[cond] += r.Stats.Median / Runs;
                    draws[cond] += r.UsDrawCalls / Runs;
                }
                Assert.AreEqual(Runs, results[cond].Count);
                AssertFinitePositive(mean[cond], names[cond] + " 평균");
                Metric.Log($"건물 50 + 운석 100 측정 요약 [{names[cond]}]: 프레임 시간 3회 평균 {mean[cond]:F3}ms ({FrameStats.Fps(mean[cond]):F1} fps), 중앙값 평균 {median[cond]:F3}ms ({FrameStats.Fps(median[cond]):F1} fps), 드로우콜 평균 {draws[cond]:F0}개");
            }
            Metric.Log($"건물 50 + 운석 100 비교 (시점 A, 이 PC 의 에디터 PlayMode): 부하가 더하는 프레임 시간(중앙값 기준) P단계 부하 +{median[1] - median[0]:F2}ms / 이번 부하 +{median[2] - median[0]:F2}ms. 2차 P단계 기록(Docs/Phase2Log.md): 기본 1.194ms / 부하 2.726ms (이 PC 가 그때와 같은 상태가 아니라 기본 세계의 값부터 다르다 - 기본 세계를 같이 잰 이유)");
#else
            yield break;
#endif
        }

        /// <summary>
        /// 참고 시점 R: 1B 의 '고도 6000m' 기준 시점(행성 중심에서 12000m, 스폰 지점 바로 위에서 행성 전체를 내려다봄, FOV 70)과 같은 시점/같은 장면(건물 6개 + 파편)을
        /// 소행성 5개를 켠 세계와 끈 세계로 번갈아 3회씩 잰다. 7단계에서 이 시점의 프레임 시간이 1B 기준보다 높았으나 실행 편차인지 소행성 영향인지 가르지 못했던 것을 가르려는 대조다.
        /// </summary>
        [UnityTest]
        [Timeout(1500000)]
        public IEnumerator ViewR_Reference_Altitude6000LikeThe1BBaseline_AsteroidsOnAndOffAlternating()
        {
            yield return MeasureView(View.R);
        }

        /// <summary>
        /// 부수 측정 (d): 소행성 5개 + 건물 40개 + 운석 60개 부하 세계에서 시스템별 Update 스크립트 CPU 시간. 실제 Unity 루프의 Update/LateUpdate 스크립트 합계는 ProfilerRecorder 로 재고,
        /// 시스템별 분해는 각 시스템의 Update 진입 메서드(Meteor.Advance, DetectionSystem.Refresh, 방어시설 Tick, PowerNetwork.Refresh, 소행성 UpdateOrbit, HUD 갱신 등)를 실행 순서대로 직접 불러 Stopwatch 로 잰다
        /// (프레임 안에서 개별 스크립트의 Update 를 프로파일러 마커로 읽을 수 없어서다 - 이 Unity 에서는 'Meteor.Update()' 같은 마커가 ProfilerRecorder 로 잡히지 않았다).
        /// </summary>
        [UnityTest]
        [Timeout(1500000)]
        public IEnumerator SystemCpuCosts_FiveAsteroids_FortyBuildings_SixtyMeteors()
        {
#if UNITY_EDITOR
            yield return MeasureSystems();
#else
            yield break;
#endif
        }

        /// <summary>
        /// 부수 측정 (a) 보강: 부하 세계의 프레임당 GC 할당이 어디서 나오는지 가른다. 시스템(컴포넌트 묶음)을 하나씩 enabled = false 로 끄고 같은 방법(ProfilerRecorder "GC Allocated In Frame")으로 다시 잰다.
        /// 끄면 줄어드는 만큼이 그 묶음의 몫이라는 짐작이다(묶음끼리 겹치는 호출은 따로 가르지 못한다). 맨 끝에 전부 끈 상태의 바닥값(에디터/테스트 러너/끄지 않은 오브젝트의 몫)도 잰다. 게임 코드는 바꾸지 않는다.
        /// 한계: 건물 묶음(포탑 · 레이저 · 미사일 발사대 · 보호막)은 enabled = false 로 끄면 Building.OnDisable 이 건물을 Building.All 에서 빼고 Power.MarkLinksDirty() 를 걸어
        /// 전력망 그래프 노드 · 송전탑 근접 간선(· 충돌 피해 대상 · 건설 간격 검사 목록)에서도 같이 빠진다. 그래서 줄어든 양에는 '건물 자기 Update 의 할당'과 '전력망 재풀이(PowerNetwork.Refresh)의 할당 감소'가
        /// 섞여 있고 둘을 가르지 못한다(건물 묶음의 감소량은 'Update 몫'이라고 읽으면 안 된다). 운석 · 소행성 · HUD 등 건물이 아닌 묶음에는 이 부작용이 없다.
        /// </summary>
        [UnityTest]
        [Timeout(1500000)]
        public IEnumerator GcAllocationSources_LoadWorld_ByDisablingOneSystemAtATime()
        {
#if UNITY_EDITOR
            yield return MeasureGcSources();
#else
            yield break;
#endif
        }

        /// <summary>
        /// 부하 세계의 운석 60개 생존은 단정이 아니라 경고다 (지침: 33.3ms 를 넘어도 테스트를 실패시키지 않는다). 이 테스트는 그래픽 장치와 무관한 순수 판정 함수만 본다:
        /// 60개가 그대로면 경고 없음, 하나라도 모자라면 '부하가 달라져 측정 무효' 문구(살아 있는 수 포함)가 나오고 예외는 던지지 않는다.
        /// </summary>
        [Test]
        public void LoadValidity_FewerSurvivingMeteorsThanTheLoad_GivesAWarningInsteadOfFailing()
        {
            int expected = PerfMeteors.DetectedGroup + PerfMeteors.HiddenGroup;
            Assert.AreEqual(60, expected, "부하 세계 운석 수");
            Assert.IsNull(FinalPerformancePlayTests.LoadValidityWarning(expected, expected), "60개 모두 살아 있으면 경고가 없어야 한다");
            Assert.IsNull(FinalPerformancePlayTests.LoadValidityWarning(expected + 3, expected), "더 많아도 경고가 없다 (부하가 줄지 않았다)");
            foreach (int alive in new[] { expected - 1, 59, 30, 1, 0 })
            {
                string warning = null;
                Assert.DoesNotThrow(() => warning = FinalPerformancePlayTests.LoadValidityWarning(alive, expected), "모자란 경우에도 예외를 던지면 안 된다 (경고만 남긴다)");
                Assert.IsNotNull(warning, alive + "개 생존이면 경고가 있어야 한다");
                StringAssert.Contains("측정 무효", warning);
                StringAssert.Contains("부하가 달라져", warning);
                StringAssert.Contains(alive + "개", warning);
            }
        }

        // ── 좌표 정밀도 재확인 (명세 보강: 짧게) ──────────────────

        static string First(List<string> lines, string key, string pattern)
        {
            foreach (string line in lines)
            {
                if (!line.Contains(key)) continue;
                Match m = Regex.Match(line, pattern);
                Assert.IsTrue(m.Success, "정밀도 재확인: 로그 줄에서 값을 찾지 못했다 (" + pattern + "): " + line);
                return m.Groups[1].Value;
            }
            Assert.Fail("정밀도 재확인: 기존 테스트가 [METRIC] 줄을 남기지 않았다: " + key);
            return null;
        }

        /// <summary>
        /// 1단계 명세 보강 '좌표 정밀도 측정'의 재확인: 새 측정이 아니라 7단계/1B 의 기존 테스트 3개를 이 단계에서 다시 실행해 그 [METRIC] 값을 한 줄로 모은다.
        /// (1) 높은 궤도 소행성 H1 위(중심 원점에서 12000m, 소행성 지표 최대 약 12150m, float 양자화가 가장 큰 구간)에 서 있는 플레이어의 프레임 간 떨림
        /// (2) 같은 자리의 1인칭 카메라 위치/렌더 경로 정점 떨림 (3) 행성 반대편까지 걷는 동안의 고도 오차. 각 테스트의 단정(0.01m 미만)이 그대로 적용된다.
        /// </summary>
        [Test]
        public void PrecisionRecheck_HighOrbitFarSideAndTheOppositeSideOfThePlanet_RerunsTheExistingTestsAndSummarizesTheirValues()
        {
            var lines = new List<string>();
            Application.LogCallback handler = (message, stack, type) =>
            {
                if (message.StartsWith("[METRIC]")) lines.Add(message);
            };
            Application.logMessageReceived += handler;
            try
            {
                var walk = new AsteroidWalkPlayTests();
                walk.SetUp();
                try { walk.StandingStill_OnAnOrbitingAsteroid_TheRelativePositionJitterIsMillimeters("H1", true); }
                finally { walk.TearDown(); }

                var camera = new AsteroidWalkPlayTests();
                camera.SetUp();
                try { camera.TheCameraAndTheRenderedVertices_OnTheHighOrbitFarSide_DoNotJitterBeyondTheThreshold("H1", CameraMode.FirstPerson); }
                finally { camera.TearDown(); }

                var scale = new PlanetScalePlayTests();
                try { scale.WalkingFromTheStartToTheOppositePoint_TakesAboutThirtyNineMinutes_AlongAGreatCircle(); }
                finally { scale.TearDown(); }
            }
            finally
            {
                Application.logMessageReceived -= handler;
            }

            string standRelative = First(lines, "소행성 H1 위 정지 떨림", @"흔들림 최대 (\S+)m");
            string standAnalytic = First(lines, "소행성 H1 위 정지 떨림", @"해석 중심\(double\) 대비 최대 (\S+)m");
            string standStep = First(lines, "소행성 H1 위 정지 떨림", @"프레임 간 변화 최대 (\S+)m");
            string cameraStep = First(lines, "소행성 H1 카메라 떨림(FirstPerson", @"카메라 위치\(해석 중심 대비\) 첫 프레임에서의 이탈 최대 \S+m, 프레임 간 변화 최대 (\S+)m");
            string cameraSpace = First(lines, "소행성 H1 카메라 떨림(FirstPerson", @"카메라 공간 위치 오차 최대 (\S+)m");
            string vertexStep = First(lines, "소행성 H1 카메라 떨림(FirstPerson", @"카메라 공간 정점의 프레임 간 흔들림 최대 (\S+)m");
            string walkAltitude = First(lines, "정반대 걷기 오차", @"최대 고도 오차 (\S+)m");

            // 7단계 / 1B 문서(Phase2Log)에 적힌 값
            const string docStandRelative = "4.849E-004", docStandAnalytic = "1.028E-003", docStandStep = "0.000E+000", docCameraStep = "9.907E-004", docCameraSpace = "1.865E-003", docVertexStep = "1.845E-003", docWalkAltitude = "4.883E-004";
            bool same = standRelative == docStandRelative && standAnalytic == docStandAnalytic && standStep == docStandStep && cameraStep == docCameraStep && cameraSpace == docCameraSpace && vertexStep == docVertexStep && walkAltitude == docWalkAltitude;
            Metric.Log($"정밀도 재확인(기존 테스트 3개를 이 단계에서 다시 실행한 값, 기준 0.01m): 높은 궤도 먼 쪽 소행성 H1 위(중심이 원점에서 12000m, 소행성 지표 최대 약 12150m, float 양자화가 가장 큰 구간) 서 있는 플레이어: 소행성 transform 대비 상대 위치 흔들림 최대 {standRelative}m (문서값 {docStandRelative}m), 해석 중심 대비 최대 {standAnalytic}m (문서값 {docStandAnalytic}m), 프레임 간 변화 최대 {standStep}m (문서값 {docStandStep}m) / " +
                       $"같은 자리 1인칭 카메라: 위치 프레임 간 변화 최대 {cameraStep}m (문서값 {docCameraStep}m), 카메라 공간 위치 오차 최대 {cameraSpace}m (문서값 {docCameraSpace}m), 렌더 경로 정점의 프레임 간 흔들림 최대 {vertexStep}m (문서값 {docVertexStep}m) / " +
                       $"행성 반대편까지 걷기(시작점 -> 정반대 지점, 39분 걷기)의 최대 고도 오차 {walkAltitude}m (문서값 {docWalkAltitude}m) -> 이전에 문서에 적은 값과 문자열이 모두 같다: {same} (같지 않으면 이 단계에서 값이 달라진 것이다)");
        }

        // ── 시점 하나: 기본 세계 -> 부하 세계, 각 구성에서 (소행성 있음/없음) x 3회 ──

        IEnumerator MeasureView(View view)
        {
#if UNITY_EDITOR
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Metric.Log($"최종 성능 시점 {view}: 건너뜀 - 그래픽 장치가 Null(-NoGraphics)이라 렌더 프레임 시간이 무의미하다 (그래픽 모드 play 에서만 측정한다)");
                Assert.Ignore("최종 성능 측정은 실제 GPU 렌더(그래픽 모드)에서만 의미가 있다: -NoGraphics 에서는 건너뛴다");
            }

            ctx = new Ctx { View = view };
            Ctx c = ctx;
            yield return Setup(c, view);
            LogEnvironment(c);
            Metric.Log($"성능 시점 {c.Label}: {c.Geometry}");

            var summaries = new List<List<RunData>>(); // 조건(구성 x 소행성)마다 회차 목록
            for (int config = 0; config < (c.OnlyBase ? 1 : 2); config++)
            {
                bool load = config == 1;
                string configName = load ? "부하 세계" : c.BaseName;
                if (load)
                {
                    float previousTimeScale = Time.timeScale;
                    try
                    {
                        // Match the allocation benchmark setup. Settle rendering and detection
                        // before live combat can consume any of the 60 seeded meteors.
                        Time.timeScale = 0;
                        yield return null;
                        ResetState(c);
                        BuildLoadWorld(c);
                        ResetState(c);
                        double setupTime = c.Gm.PlayTime;
                        for (int i = 0; i < 3; i++)
                        {
                            yield return null;
                            Assert.Zero(Time.deltaTime);
                            Assert.AreEqual(setupTime, c.Gm.PlayTime);
                        }
                    }
                    finally { Time.timeScale = previousTimeScale; }
                    ValidateLoadWorld(c);
                }

                int[] worlds = c.MeshControl ? new[] { 0, 2, 1 } : (c.AsteroidControl ? new[] { 0, 1 } : new[] { 0 });
                var perWorld = new Dictionary<int, List<RunData>>();
                foreach (int w in worlds) perWorld[w] = new List<RunData>();
                for (int rep = 0; rep < Runs; rep++)
                {
                    foreach (int w in worlds)
                    {
                        SetWorld(c, w);
                        var run = new RunData { Config = configName, WorldKind = w, Index = rep + 1 };
                        string shotName = rep == 0 ? $"P_{view}_{(load ? "load" : "base")}_{WorldFile(w)}" : null;
                        yield return MeasureRun(c, run, shotName);
                        perWorld[w].Add(run);
                        LogRun(c, run);
                    }
                }
                SetWorld(c, 0);

                foreach (int w in worlds)
                {
                    LogCondition(c, configName, w, perWorld[w]);
                    summaries.Add(perWorld[w]);
                }
                if (c.AsteroidControl) LogAsteroidEffect(c, configName, perWorld[0], perWorld[1]);
                if (c.MeshControl) LogMeshEffect(c, configName, perWorld[0], perWorld[2], perWorld[1]);
            }

            // 단정: 측정이 실행되었고 프레임 수가 맞고 값이 유한하다 (성능 합격선은 만들지 않는다)
            foreach (List<RunData> runs in summaries)
            {
                Assert.AreEqual(Runs, runs.Count, "회차 수");
                foreach (RunData r in runs)
                {
                    Assert.AreEqual(Frames, r.Stats.Count, "측정 프레임 수");
                    AssertFinitePositive(r.Stats.Mean, "평균");
                    AssertFinitePositive(r.Stats.Median, "중앙값");
                    AssertFinitePositive(r.Stats.P95, "95%");
                    AssertFinitePositive(r.Stats.P99, "99%");
                    AssertFinitePositive(r.Stats.Max, "최대");
                    // 부하 세계의 운석 60개 생존은 단정하지 않는다: 느린 PC 에서는 회차(워밍업 120 + 측정 600프레임)가 길어져 운석이 지표에 닿을 수 있고,
                    // 그때 테스트를 실패시키면 '33.3ms 를 넘어도 실패시키지 않고 경고만 남긴다'는 지침과 어긋난다. 대신 LogRun 이 회차마다 '부하가 달라져 측정 무효' 경고를 METRIC 으로 남긴다.
                }
            }
#else
            yield break;
#endif
        }

        static void AssertFinitePositive(double v, string what)
        {
            Assert.IsFalse(double.IsNaN(v) || double.IsInfinity(v), what + " 가 유한하지 않다: " + v);
            Assert.Greater(v, 0.0, what + " 가 0 이하다");
        }

#if UNITY_EDITOR
        // ── 준비 ────────────────────────────────────────────────

        IEnumerator Setup(Ctx c, View view)
        {
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;

            c.Gm = GameManager.Instance;
            GameSceneDecor.PrepareScene(c.Gm);
            Assert.IsNotNull(c.Gm, "Game 씬에 GameManager 가 있어야 한다");
            Assert.AreEqual(5, c.Gm.Asteroids.Count, "게임 시작 때 소행성 5개 (낮은 궤도 3 + 높은 궤도 2)");
            c.Gm.CursorLockEnabled = false;
            c.Gm.Waves.Running = false;
            c.Cam = c.Gm.MainCamera;
            c.Planet = c.Gm.Planet;
            c.Player = c.Gm.Player;
            Assert.IsNotNull(c.Player, "플레이어");
            c.PlayerRig = c.Player.GetComponent<PlayerCameraRig>();
            c.Hud = Object.FindFirstObjectByType<HudView>();
            Assert.IsNotNull(c.Hud, "HUD");
            c.Surface = c.Planet.Surface;
            Assert.IsTrue(c.Surface.Streaming, "Game 씬의 행성 표면 청크 스트리밍이 켜져 있어야 한다");
            yield return null;
            c.Hud.AttachToCamera(c.Cam);

            savedVSync = QualitySettings.vSyncCount;
            savedTargetFrameRate = Application.targetFrameRate;
            settingsSaved = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;

            c.Rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            c.Rt.Create();
            Assert.IsTrue(c.Rt.IsCreated());
            c.Cam.targetTexture = c.Rt;
            c.Counters = new PerfCounters();
            yield return null;
            yield return null;

            c.Spin0 = c.Planet.SpinDegrees;
            Transform pt = c.Player.transform;
            c.SpawnUp = pt.up;
            c.SpawnForward = pt.forward;
            c.SpawnRight = pt.right;
            c.SpawnUpLocal = c.Planet.transform.InverseTransformDirection(c.SpawnUp);
            c.ClusterBody = c.Planet;
            c.AsteroidControl = false;
            Asteroid l1 = c.Gm.Asteroids[0];
            Asteroid h1 = c.Gm.Asteroids[3];
            foreach (Asteroid a0 in c.Gm.Asteroids)
            {
                MeshRenderer mr = a0.GetComponentInChildren<MeshRenderer>();
                Assert.IsNotNull(mr, "소행성 시각 메시");
                c.AsteroidRenderers.Add(mr);
            }
            Assert.AreEqual("소행성 L1", l1.DisplayName);
            Assert.AreEqual("소행성 H1", h1.DisplayName);
            // 운석 목표의 중심: 플레이어(스폰 지점) 앞 900m (행성 로컬 방향). 반경 500m 안에 흩어지므로 플레이어에서 400~1400m, 레이더(반경 1500m 담당)의 구역 안이고, 수평선 쪽 시야(앞쪽 낮은 하늘)에 운석이 들어온다
            // (시점 B 는 눈이 스폰 지점이 아니라서 아래 case B 에서 SpawnUp/Forward/Right · MeteorCenterLocal 을 눈 기준으로 덮어쓴다)
            Vector3 aheadLocal = c.Planet.transform.InverseTransformDirection(PerfGeometry.Offset(c.Planet, c.SpawnUp, 900f, c.SpawnForward));
            c.MeteorCenterLocal = () => aheadLocal;

            switch (view)
            {
                case View.A:
                {
                    c.Label = "(A) 행성 표면 - 플레이어 시점(지표에 서서 수평선 방향)";
                    c.PlayTime0 = 0.0;
                    c.AsteroidControl = true;
                    c.PlayerRig.enabled = true;
                    c.PlayerRig.SetMode(CameraMode.FirstPerson);
                    c.PlayerRig.SetPitch(3f);
                    c.Geometry = $"1인칭 눈높이 {c.Gm.Config.player.eyeHeight}m, 피치 +3도(수평선 근처), FOV {c.Gm.Config.player.firstPersonFov}도, 플레이어 최초 스폰 지점(햇빛이 머리 위), 게임 진행 시간 0초부터, 행성 자전 {c.Planet.RotationSpeedDeg}도/초로 도는 채 측정";
                    break;
                }
                case View.B:
                {
                    c.Label = "(B) 행성 표면에서 하늘의 낮은 궤도 소행성을 올려다봄";
                    Vector3 sunToward = -RenderSettings.sun.transform.forward;
                    Vector3 sideways = Vector3.Cross(sunToward, c.Planet.Axis);
                    if (sideways.sqrMagnitude < 1e-6f) sideways = Vector3.Cross(sunToward, Vector3.right);
                    // 해가 지평선 위 12도인 지표 점(저녁 무렵)에서 해를 등지고 반대편 하늘의 소행성을 올려다본다 (스폰 지점에서는 해가 머리 위라 소행성의 어두운 면만 보인다: 7단계 컷 34 와 같은 방법)
                    Vector3 up = (sunToward * Mathf.Sin(12f * Mathf.Deg2Rad) + sideways.normalized * Mathf.Cos(12f * Mathf.Deg2Rad)).normalized;
                    Vector3 eye = c.Planet.Center + up * (c.Planet.Radius + c.Gm.Config.player.eyeHeight);
                    Asteroid best = null;
                    double bestTime = 0.0, bestScore = -1.0;
                    float bestElevation = 0f, bestDistance = 0f;
                    // 먼저 고도 30~50도 · 6500m 안을 찾고, 없으면 7단계 컷 34 와 같은 범위(고도 20~70도 · 7500m 안)로 넓힌다
                    float[][] ranges = { new[] { 30f, 50f, 6500f }, new[] { 20f, 70f, 7500f } };
                    string usedRange = "";
                    foreach (float[] range in ranges)
                    {
                        foreach (Asteroid a in c.Gm.Asteroids)
                        {
                            if (a.Orbit.altitude > 4000f) continue; // 낮은 궤도(L1~L3)만
                            for (double t = 30.0; t < a.Orbit.periodSeconds; t += 5.0)
                            {
                                Vector3 center = a.ExactCenterAt(t).ToVector3();
                                Vector3 toAsteroid = center - eye;
                                float distance = toAsteroid.magnitude;
                                float elevation = Mathf.Asin(Vector3.Dot(toAsteroid / distance, up)) * Mathf.Rad2Deg;
                                if (elevation < range[0] || elevation > range[1] || distance > range[2]) continue;
                                float lit = 0.5f * (1f + Vector3.Dot((eye - center).normalized, sunToward)); // 보이는 면 중 햇빛 받는 비율
                                if (lit > bestScore)
                                {
                                    bestScore = lit;
                                    best = a;
                                    bestTime = t;
                                    bestElevation = elevation;
                                    bestDistance = distance;
                                }
                            }
                        }
                        if (best != null)
                        {
                            usedRange = $"고도 {range[0]:F0}~{range[1]:F0}도 · 거리 {range[2]:F0}m 안";
                            break;
                        }
                    }
                    Assert.IsNotNull(best, "지표에서 올려다보이는 낮은 궤도 소행성이 있어야 한다");
                    // 부하 세계(건물 격자 · 운석 목표 · 낙하 지점 표시)는 플레이어 스폰 지점이 아니라 이 눈 위치를 기준으로 둔다.
                    // 이 눈은 스폰 지점에서 구면으로 약 78도(행성 반지름 6000m 에서 약 8km) 떨어져 있어 스폰 지점 기준으로 두면 건물 · 운석 · 마커가 모두 카메라 뒤 지평선 아래라 렌더 부하가 전혀 걸리지 않는다.
                    // 격자는 눈 앞(소행성 쪽 수평 방향)에 세워 올려다보는 화면의 아래쪽에 보이게 하고, 운석 목표 중심도 같은 방향 900m 앞에 둔다.
                    Vector3 heading = Vector3.ProjectOnPlane(best.ExactCenterAt(bestTime).ToVector3() - eye, up);
                    if (heading.sqrMagnitude < 1e-6f) heading = sideways;
                    c.SpawnUp = up;
                    c.SpawnForward = heading.normalized;
                    c.SpawnRight = Vector3.Cross(up, c.SpawnForward).normalized;
                    c.SpawnUpLocal = c.Planet.transform.InverseTransformDirection(up);
                    Vector3 aheadLocalB = c.Planet.transform.InverseTransformDirection(PerfGeometry.Offset(c.Planet, c.SpawnUp, 900f, c.SpawnForward));
                    c.MeteorCenterLocal = () => aheadLocalB;
                    c.PlayTime0 = bestTime;
                    c.PlayerRig.enabled = false;
                    c.FreeRig = new GameObject("PerfViewRig").AddComponent<PerfViewRig>();
                    c.FreeRig.Mode = PerfViewRig.Kind.SurfaceLooksAtAsteroid;
                    c.FreeRig.Gm = c.Gm;
                    c.FreeRig.Cam = c.Cam;
                    c.FreeRig.Target = best;
                    c.FreeRig.EyeLocal = c.Planet.transform.InverseTransformPoint(eye);
                    c.FreeRig.Fov = c.Gm.Config.player.firstPersonFov;
                    c.Geometry = $"눈 위치: 해가 지평선 위 12도인 지표 점(눈높이 {c.Gm.Config.player.eyeHeight}m, 행성과 함께 돎), 추적 소행성 {best.DisplayName} (탐색 범위 {usedRange}, 게임 진행 시간 {bestTime:F0}초 출발, 시작 때 고도 {bestElevation:F1}도 · 거리 {bestDistance:F0}m, 햇빛 받는 면 {bestScore:P0}), 카메라가 매 프레임 소행성을 향함, FOV {c.FreeRig.Fov}도, 부하 세계의 건물 격자와 운석 목표 중심은 이 눈 아래 지표를 기준으로 소행성 쪽 수평 방향 앞(격자 중심 30m, 운석 목표 중심 900m)에 둔다 (스폰 지점 기준이 아니다)";
                    break;
                }
                case View.C:
                {
                    c.Label = "(C) 소행성 위 - 낮은 궤도 소행성 L1 지표에 서 있음(행성이 하늘에 크게 보임)";
                    c.PlayTime0 = 0.0;
                    c.Gm.SetPlayTime(0.0);
                    foreach (Asteroid a in c.Gm.Asteroids) a.UpdateOrbit();
                    Vector3 planetDir = (c.Planet.Center - l1.Center).normalized;
                    Vector3 sunToward = -RenderSettings.sun.transform.forward;
                    Vector3 limb = Vector3.Cross(planetDir, c.Planet.Axis).normalized;
                    if (Vector3.Dot(limb, sunToward) < 0f) limb = -limb;
                    c.Player.EnterBody(l1, limb);
                    Assert.AreSame(l1, c.Player.CurrentBody);
                    c.Player.Step(0.001f, Vector2.zero, false, Vector3.SignedAngle(c.Player.transform.forward, planetDir, c.Player.transform.up)); // 행성 쪽을 본다
                    c.PlayerRig.enabled = true;
                    c.PlayerRig.SetMode(CameraMode.FirstPerson);
                    c.PlayerRig.SetPitch(14f);
                    yield return null;
                    pt = c.Player.transform;
                    c.SpawnUp = pt.up;
                    c.SpawnForward = pt.forward;
                    c.SpawnRight = pt.right;
                    c.ClusterBody = l1;
                    c.MeteorCenterLocal = () => c.Planet.transform.InverseTransformDirection((l1.Center - c.Planet.Center).normalized);
                    c.MeteorRadius = 700f; // 소행성이 공전하는 동안(회차당 수 초, 최대 약 450m) 레이더 구역(1500m) 안에 머물도록 반경을 줄인다
                    float planetVisualRadius = Mathf.Asin(c.Planet.Radius / (c.Planet.Center - l1.Center).magnitude) * Mathf.Rad2Deg;
                    c.Geometry = $"플레이어가 {l1.DisplayName} 의 행성 방향에 수직인 가장자리(햇빛 쪽)에 서서 행성을 바라봄(1인칭, 피치 +14도, 소행성 고도 {c.Player.Altitude:F3}m), 행성 시각 반지름 {planetVisualRadius:F1}도, 소행성 지평선 {Mathf.Sqrt(2f * l1.Radius * c.Gm.Config.player.eyeHeight):F1}m, 게임 진행 시간 0초부터 (소행성은 켠 채만 잰다: 플레이어가 그 위에 있다)";
                    break;
                }
                case View.R:
                {
                    c.Label = "(참고 R) 1B 기준 시점 재현 - 고도 6000m(행성 중심에서 12000m)에서 스폰 지점 바로 위에서 행성 전체를 내려다봄";
                    c.BaseName = "1B 기준 장면(건물 6개 + 파편)";
                    c.MeshControl = true;
                    c.OnlyBase = true;
                    c.AsteroidControl = true;
                    c.PlayTime0 = 0.0;
                    GameSceneDecor.Result decor = GameSceneDecor.Decorate(c.Gm);
                    c.PlayerRig.enabled = false;
                    Vector3 high = c.Planet.Center + c.SpawnUp * (c.Planet.Radius + 6000f);
                    c.Cam.transform.position = high;
                    c.Cam.transform.rotation = Quaternion.LookRotation(c.Planet.Center - high, c.SpawnForward);
                    c.Cam.fieldOfView = 70f;
                    c.Geometry = $"카메라를 월드 좌표 한 점(스폰 지점 위 고도 6000m = 행성 중심에서 {(high - c.Planet.Center).magnitude:F0}m)에 고정하고 행성 중심을 바라봄, FOV 70도 (1B PlanetPerformancePlayTests 와 같은 값), 장면 = GameSceneDecor.Decorate(추출기 아트 슬롯 L1~L5 + 포탑 + 전선 + 파편 3개, 건물 {decor.Extractors.Length + 1}개), 게임 진행 시간 0초부터, 행성은 자전 중, 이 구성에는 부하 세계(건물 40개 + 운석 60개)를 더하지 않는다";
                    break;
                }
                case View.D:
                case View.E:
                {
                    bool low = view == View.D;
                    Asteroid target = low ? l1 : h1;
                    c.Label = low
                        ? "(D) 소행성 궤도 시점 - 낮은 궤도(궤도 반지름 8500m)에서 행성 쪽을 바라봄, 카메라는 소행성 곁"
                        : "(E) 소행성 궤도 시점 - 높은 궤도(궤도 반지름 12000m)에서 행성 쪽을 바라봄, 카메라는 소행성 곁";
                    c.AsteroidControl = true;
                    // 소행성의 바로 아래 지표가 플레이어 스폰 지점과 가장 가까워지는 게임 진행 시간에서 시작한다 (부하 세계의 건물/낙하 지점 표시가 시야 아래에 오도록)
                    double bestAngle = 1e9, bestTime = 0.0;
                    for (double t = 0.0; t < target.Orbit.periodSeconds; t += 1.0)
                    {
                        Vector3 d = (target.ExactCenterAt(t).ToVector3() - c.Planet.Center).normalized;
                        double angle = Vector3.Angle(d, c.SpawnUp);
                        if (angle < bestAngle)
                        {
                            bestAngle = angle;
                            bestTime = t;
                        }
                    }
                    c.PlayTime0 = bestTime;
                    c.PlayerRig.enabled = false;
                    c.FreeRig = new GameObject("PerfViewRig").AddComponent<PerfViewRig>();
                    c.FreeRig.Mode = PerfViewRig.Kind.OrbitBeside;
                    c.FreeRig.Gm = c.Gm;
                    c.FreeRig.Cam = c.Cam;
                    c.FreeRig.Target = target;
                    c.FreeRig.LeadMeters = low ? 600f : 800f;
                    c.FreeRig.AimBlend = 0.6f;
                    c.FreeRig.Fov = c.Gm.Config.player.firstPersonFov;
                    c.Gm.SetPlayTime(bestTime);
                    foreach (Asteroid a in c.Gm.Asteroids) a.UpdateOrbit();
                    c.FreeRig.Apply();
                    var planes = GeometryUtility.CalculateFrustumPlanes(c.Cam);
                    bool asteroidInView = GeometryUtility.TestPlanesAABB(planes, new Bounds(target.ExactCenterAt(bestTime).ToVector3(), Vector3.one * (target.Radius * 2f)));
                    c.Geometry = $"카메라가 {target.DisplayName} 의 궤도 원 위(궤도 반지름 {c.FreeRig.LastCameraRadius:F1}m = 행성 반지름 {c.Planet.Radius}m + 고도 {target.Orbit.altitude}m)에서 소행성보다 {c.FreeRig.LeadMeters}m 뒤(소행성까지 {c.FreeRig.LastDistanceToAsteroid:F0}m)에 있고, 시선은 행성 중심 방향에서 소행성 쪽으로 {c.FreeRig.AimBlend:P0} 기울인 방향(행성 중심과 {c.FreeRig.LastPlanetCenterAngleDeg:F1}도, 소행성과 {c.FreeRig.LastAsteroidAngleDeg:F1}도), FOV {c.FreeRig.Fov}도, 시작 때 소행성 시야 안 {asteroidInView}, 게임 진행 시간 {bestTime:F0}초에 소행성 바로 아래 지표가 스폰 지점에서 {bestAngle:F1}도 (그때 카메라-행성 중심 거리 {c.FreeRig.LastCameraRadius:F0}m)";
                    break;
                }
            }
        }

        void LogEnvironment(Ctx c)
        {
            string quality = QualitySettings.names.Length > 0 ? QualitySettings.names[QualitySettings.GetQualityLevel()] : "?";
            string pipeline = GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.name : "내장";
            Metric.Log($"최종 성능 측정 환경: 그래픽 장치 {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}, {SystemInfo.graphicsMemorySize}MB), CPU {SystemInfo.processorType} ({SystemInfo.processorCount}스레드), 시스템 메모리 {SystemInfo.systemMemorySize}MB, " +
                       $"Unity {Application.unityVersion}, 에디터 PlayMode(Application.isEditor {Application.isEditor}, 개발 빌드 {Debug.isDebugBuild}, 배치 모드 {Application.isBatchMode}) - 빌드된 플레이어가 아니라 에디터 안에서 잰 값이다(에디터 오버헤드 · Mono JIT · 프로파일러 표본 수집 포함), " +
                       $"렌더 파이프라인 {pipeline}, 품질 레벨 {quality}(그림자 {QualitySettings.shadows}, 그림자 거리 {QualitySettings.shadowDistance:F0}m), RT {Width}x{Height}, vSync {QualitySettings.vSyncCount}, targetFrameRate {Application.targetFrameRate}, " +
                       $"회차당 워밍업 {Warmup}프레임 버림 + 측정 {Frames}프레임 x {Runs}회, 프레임 시간 = Time.unscaledDeltaTime, " +
                       $"GC 할당 · 렌더 카운터 · 스레드 시간 = ProfilerRecorder(에디터 PlayMode), CPU/GPU 프레임 시간 = FrameTimingManager(기능 켜짐 {FrameTimingManager.IsFeatureEnabled()}, 유효 표본이 잡히는지는 조건별 부수 측정 줄에 기록)");
        }

        // ── 세계 상태 ───────────────────────────────────────────

        /// <summary>소행성 5개를 켜거나 끈다(SetActive). 끈 세계에서는 소행성이 Update 도, 운석 충돌 판정(Asteroid.Active)도, 렌더도 하지 않는다.</summary>
        /// <summary>세계 종류: 0 = 소행성 5개 켬, 1 = 끔, 2 = 켠 채 소행성의 시각 메시(MeshRenderer)만 끔</summary>
        static void SetWorld(Ctx c, int world)
        {
            SetAsteroids(c, world != 1);
            foreach (MeshRenderer r in c.AsteroidRenderers)
            {
                if (r != null) r.enabled = world != 2;
            }
        }

        static string WorldFile(int world) => world == 0 ? "asteroids_on" : (world == 1 ? "asteroids_off" : "asteroids_meshoff");

        static void SetAsteroids(Ctx c, bool on)
        {
            foreach (Asteroid a in c.Gm.Asteroids)
            {
                if (a.gameObject.activeSelf != on) a.gameObject.SetActive(on);
            }
        }

        /// <summary>회차를 시작하기 전에 월드를 시점의 출발 상태로 되돌린다: 게임 진행 시간 · 소행성 위치 · 행성 자전 각도 · 운석 고도/목표 · 자유 카메라</summary>
        static void ResetState(Ctx c)
        {
            c.Gm.SetPlayTime(c.PlayTime0);
            foreach (Asteroid a in c.Gm.Asteroids)
            {
                a.UpdateOrbit(); // 직전 위치와 지금 위치를 같은 시각으로 맞춘다 (꺼진 소행성도 해석식 위치로 둔다)
                a.UpdateOrbit();
            }
            c.Planet.Rotate((float)(c.Spin0 - c.Planet.SpinDegrees));
            if (c.Meteors != null) c.Meteors.Reseed(c.Gm, c.MeteorCenterLocal(), c.MeteorRadius, MeteorSeed);
            if (c.FreeRig != null) c.FreeRig.Apply();
        }

        static void BuildLoadWorld(Ctx c)
        {
            bool onAsteroid = c.ClusterBody is Asteroid;
            float spacing = onAsteroid ? 8f : 9f;     // 건설 최소 간격(8m) 이상
            float ahead = onAsteroid ? 14f : 30f;     // 격자 중심이 플레이어 앞 몇 m
            c.Cluster = PerfCluster.Build(c.Gm, c.ClusterBody, c.SpawnUp, c.SpawnForward, c.SpawnRight, spacing, ahead);
            c.Meteors = PerfMeteors.Spawn(c.Gm);
        }

        static void ValidateLoadWorld(Ctx c)
        {
            Assert.AreEqual(PerfCluster.ExpectedCount, Building.All.Count, "부하 세계 건물 수");
            Assert.AreEqual(PerfMeteors.DetectedGroup + PerfMeteors.HiddenGroup, c.Meteors.AliveCount, "부하 세계 운석 수");
            Assert.AreEqual(PerfMeteors.DetectedGroup + PerfMeteors.HiddenGroup, Meteor.Active.Count, "활성 운석 목록");
            Assert.AreEqual(2, c.Cluster.PairsConnected, "송신기-수신기 연결된 쌍");
            foreach (Radar radar in c.Cluster.Radars) Assert.Greater(radar.PowerSatisfaction, 0.99f, "레이더 전력 충족률");
            Assert.GreaterOrEqual(c.Gm.Detection.DetectedCount, PerfMeteors.DetectedGroup - 5, "탐지된 운석 수 (레이더 3개의 탐지 고도 안 40개 중)");
            Assert.Greater(c.Gm.ImpactMarkers.ActiveCount, 0, "예상 낙하 지점 표시");
        }

        // ── 한 회차 ─────────────────────────────────────────────

        IEnumerator MeasureRun(Ctx c, RunData r, string shotName)
        {
            ResetState(c);
            GC.Collect();
            for (int i = 0; i < Warmup; i++) yield return null;

            c.Counters.Reset();
            int gc0 = GC.CollectionCount(0);
            SurfaceMetrics sm = c.Surface.Metrics;
            double updateMs0 = sm.TotalUpdateMs, selectMs0 = sm.TotalSelectMs;
            int updates0 = sm.Updates, selections0 = sm.Selections;
            sm.MaxUpdateMs = 0.0;

            var times = new double[Frames];
            double usSet = 0, usDraw = 0, usBatch = 0, usTri = 0, usVert = 0, usShadow = 0;
            bool timingEnabled = FrameTimingManager.IsFeatureEnabled();
            var timings = new FrameTiming[1];
            double timingCpu = 0, timingGpu = 0;
            int timingSamples = 0;
            for (int i = 0; i < Frames; i++)
            {
                yield return null;
                times[i] = Time.unscaledDeltaTime * 1000.0;
                c.Counters.Sample();
                if (timingEnabled)
                {
                    FrameTimingManager.CaptureFrameTimings();
                    if (FrameTimingManager.GetLatestTimings(1, timings) > 0 && timings[0].cpuFrameTime > 0.0 && timings[0].gpuFrameTime > 0.0)
                    {
                        timingCpu += timings[0].cpuFrameTime;
                        timingGpu += timings[0].gpuFrameTime;
                        timingSamples++;
                    }
                }
                usSet += UnityEditor.UnityStats.setPassCalls;
                usDraw += UnityEditor.UnityStats.drawCalls;
                usBatch += UnityEditor.UnityStats.batches;
                usTri += UnityEditor.UnityStats.triangles;
                usVert += UnityEditor.UnityStats.vertices;
                usShadow += UnityEditor.UnityStats.shadowCasters;
            }

            r.Stats = FrameStats.From(times);
            r.GcCollections = GC.CollectionCount(0) - gc0;
            foreach (string key in new[] { "MainThread", "ScriptUpdate", "ScriptLateUpdate", "PhysicsSync", "Culling", "UpdateAllRenderers", "UpdateCanvases", "PresentFrame", "WaitLastPresentation", "WaitForPresent", "WaitForRenderThread", "GcBytes", "GcAllocs", "SetPass", "DrawCalls", "Batches", "Triangles", "Vertices", "ShadowCasters" })
            {
                r.Counters[key] = c.Counters.Read(key, Frames);
            }
            r.UsSetPass = usSet / Frames;
            r.UsDrawCalls = usDraw / Frames;
            r.UsBatches = usBatch / Frames;
            r.UsTriangles = usTri / Frames;
            r.UsVertices = usVert / Frames;
            r.UsShadowCasters = usShadow / Frames;
            r.Chunks = c.Surface.ActiveCount;
            r.ChunkTriangles = c.Surface.ActiveTriangleCount;
            int updates = sm.Updates - updates0;
            r.SurfaceUpdateMeanMs = (sm.TotalUpdateMs - updateMs0) / Math.Max(1, updates);
            r.SurfaceUpdateMaxMs = sm.MaxUpdateMs;
            r.Selections = sm.Selections - selections0;
            r.SurfaceSelectMeanMs = r.Selections > 0 ? (sm.TotalSelectMs - selectMs0) / r.Selections : 0.0;
            r.Detected = c.Gm.Detection.DetectedCount;
            r.ImpactMarkers = c.Gm.ImpactMarkers.ActiveCount;
            r.HudMarkers = c.Hud.DetectionMarkerCount;
            r.HudMarkersVisible = c.Hud.VisibleDetectionMarkerCount;
            r.MeteorsAlive = Meteor.Active.Count;
            r.TimingSamples = timingSamples;
            if (timingSamples > 0)
            {
                r.TimingCpuMean = timingCpu / timingSamples;
                r.TimingGpuMean = timingGpu / timingSamples;
            }

            if (shotName != null) r.Luma = SaveShot(c, shotName);
        }

        static string ShotDir
        {
            get
            {
                string dir = Environment.GetEnvironmentVariable("METEOR_SHOT_DIR");
                if (string.IsNullOrEmpty(dir)) dir = Path.Combine(Application.dataPath, "..", "TestResults", "screenshots");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        /// <summary>카메라가 마지막으로 그린 RT 를 PNG 로 저장한다 (측정 구간 밖). 평균 밝기를 돌려준다.</summary>
        static float SaveShot(Ctx c, string name)
        {
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = c.Rt;
            var tex = new Texture2D(Width, Height, TextureFormat.RGB24, false, false);
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            tex.Apply();
            RenderTexture.active = previous;
            string path = Path.Combine(ShotDir, name + ".png");
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Color32[] pixels = tex.GetPixels32();
            double sum = 0.0;
            for (int i = 0; i < pixels.Length; i += 7)
            {
                Color32 p = pixels[i];
                sum += (0.2126 * p.r + 0.7152 * p.g + 0.0722 * p.b) / 255.0;
            }
            float mean = (float)(sum / Math.Max(1, (pixels.Length + 6) / 7));
            Object.Destroy(tex);
            Debug.Log($"[SHOT] {name}: {path} (평균 밝기 {mean:F3})");
            Assert.Greater(mean, 0.0005f, name + ": 화면이 완전히 검다 (실제로 그려지지 않았다면 프레임 시간이 무의미하다)");
            return mean;
        }

        // ── 로그 ────────────────────────────────────────────────

        static string World(int world) => world == 0 ? "소행성 5개 있음" : (world == 1 ? "소행성 5개 끔" : "소행성 5개 켬 + 시각 메시만 끔");

        /// <summary>
        /// 부하 세계 회차 끝의 살아 있는 운석 수가 부하(60개)와 같은지 본다. 모자라면(측정 중 운석이 지표/소행성에 닿거나 사라져 부하가 달라졌다) 경고 문구를 돌려주고, 같으면 null.
        /// 단정이 아니라 경고다: 느린 PC 에서는 회차가 길어져 운석이 닿을 수 있고, 그래도 테스트를 실패시키지 않고 METRIC 에 측정 무효 표시를 남긴다.
        /// </summary>
        public static string LoadValidityWarning(int alive, int expected)
        {
            if (alive >= expected) return null;
            return $"경고: 부하가 달라져 측정 무효 - 회차 끝에 살아 있는 운석이 {alive}개다(부하 {expected}개). 측정 중 운석이 지표/소행성에 닿거나 사라졌으므로 이 회차의 값은 운석 {expected}개 부하의 측정으로 읽지 말 것 (테스트는 실패시키지 않는다)";
        }

        static void LogRun(Ctx c, RunData r)
        {
            FrameStats s = r.Stats;
            Metric.Log($"성능 회차 [{c.Label}] [{r.Config}] [{World(r.WorldKind)}] {r.Index}/{Runs}회: 프레임 시간 평균 {s.Mean:F3}ms ({FrameStats.Fps(s.Mean):F1} fps) / 중앙값 {s.Median:F3}ms / 95% {s.P95:F3}ms / 99% {s.P99:F3}ms / 최대 {s.Max:F3}ms / 최소 {s.Min:F3}ms " +
                       $"(워밍업 {Warmup}프레임 버리고 {s.Count}프레임)" + (r.Luma >= 0f ? $", 렌더 결과 평균 밝기 {r.Luma:F3}" : ""));
            string warning = r.Config == "부하 세계" ? LoadValidityWarning(r.MeteorsAlive, PerfMeteors.DetectedGroup + PerfMeteors.HiddenGroup) : null;
            if (warning != null) Metric.Log($"성능 회차 {warning} [{c.Label}] [{r.Config}] [{World(r.WorldKind)}] {r.Index}/{Runs}회");
        }

        static double Avg(List<RunData> runs, Func<RunData, double> f)
        {
            double sum = 0.0;
            foreach (RunData r in runs) sum += f(r);
            return sum / runs.Count;
        }

        static double Min(List<RunData> runs, Func<RunData, double> f)
        {
            double v = double.MaxValue;
            foreach (RunData r in runs) v = Math.Min(v, f(r));
            return v;
        }

        static double Max(List<RunData> runs, Func<RunData, double> f)
        {
            double v = double.MinValue;
            foreach (RunData r in runs) v = Math.Max(v, f(r));
            return v;
        }

        static string Join(List<RunData> runs, Func<RunData, double> f, string format = "F3")
        {
            var parts = new List<string>();
            foreach (RunData r in runs) parts.Add(f(r).ToString(format));
            return string.Join(" / ", parts);
        }

        static double Mean(List<RunData> runs, string key) => Avg(runs, r => r.Counters[key].PerFrameMean);

        /// <summary>마커/카운터를 읽을 수 있고 모든 회차에서 표본이 하나 이상 잡혔는가</summary>
        static bool Usable(List<RunData> runs, string key)
        {
            foreach (RunData r in runs)
            {
                if (!r.Counters[key].Valid || r.Counters[key].Samples <= 0) return false;
            }
            return true;
        }

        static string Counter(List<RunData> runs, string key, string unit, string format = "F3")
        {
            if (!Usable(runs, key)) return "표본 없음/사용 불가";
            return Mean(runs, key).ToString(format) + unit;
        }

        /// <summary>(구성, 소행성) 조건 하나의 3회 요약: 프레임 시간 + 부수 측정 + 병목 후보</summary>
        static void LogCondition(Ctx c, string config, int on, List<RunData> runs)
        {
            double mean = Avg(runs, r => r.Stats.Mean);
            string warn = mean > WarnMeanMs ? $" 경고: 3회 평균 {mean:F3}ms 가 33.3ms(30fps)를 넘는다." : "";
            int invalidRuns = 0;
            if (config == "부하 세계")
            {
                foreach (RunData r in runs)
                {
                    if (LoadValidityWarning(r.MeteorsAlive, PerfMeteors.DetectedGroup + PerfMeteors.HiddenGroup) != null) invalidRuns++;
                }
            }
            if (invalidRuns > 0) warn += $" 경고: 부하가 달라져 측정 무효인 회차 {invalidRuns}개 (회차 경고 줄 참조) - 이 조건의 3회 평균은 운석 60개 부하의 값이 아니다.";
            Metric.Log($"성능 요약 [{c.Label}] [{config}] [{World(on)}]: 3회 평균 {mean:F3}ms ({FrameStats.Fps(mean):F1} fps) (회차 평균 {Join(runs, r => r.Stats.Mean)} ms, 범위 {Min(runs, r => r.Stats.Mean):F3}~{Max(runs, r => r.Stats.Mean):F3}ms), " +
                       $"중앙값 {Join(runs, r => r.Stats.Median)} ms (평균 {Avg(runs, r => r.Stats.Median):F3}), 95% {Join(runs, r => r.Stats.P95)} ms (평균 {Avg(runs, r => r.Stats.P95):F3}), 99% {Join(runs, r => r.Stats.P99)} ms (평균 {Avg(runs, r => r.Stats.P99):F3}), " +
                       $"최대 {Join(runs, r => r.Stats.Max)} ms (최댓값 {Max(runs, r => r.Stats.Max):F3}), 회차당 {Frames}프레임 x {runs.Count}회.{warn}");

            RunData last = runs[runs.Count - 1];
            string gc = Usable(runs, "GcBytes")
                ? $"GC 할당 프레임당 평균 {Mean(runs, "GcBytes"):F1}바이트 (회차 최대 {Max(runs, r => r.Counters["GcBytes"].Max):F0}바이트/프레임, 할당 {Mean(runs, "GcAllocs"):F2}회/프레임), 회차 안 GC 수집(0세대) {Join(runs, r => r.GcCollections, "F0")}회"
                : "GC 할당 사용 불가";
            string render = RenderStats(runs);
            string cpu = Usable(runs, "MainThread")
                ? $"스레드 시간(프레임당 평균): 메인 스레드 {Mean(runs, "MainThread"):F3}ms, 스크립트 Update 합계 {Counter(runs, "ScriptUpdate", "ms")}, LateUpdate 합계 {Counter(runs, "ScriptLateUpdate", "ms")}, Physics.SyncTransforms {Counter(runs, "PhysicsSync", "ms")}, 컬링(Culling) {Counter(runs, "Culling", "ms")}, UpdateAllRenderers {Counter(runs, "UpdateAllRenderers", "ms")}, 캔버스 갱신 {Counter(runs, "UpdateCanvases", "ms")}, Gfx.PresentFrame {Counter(runs, "PresentFrame", "ms")}, 직전 프레젠트 대기 {Counter(runs, "WaitLastPresentation", "ms")}, 렌더 스레드 대기 {Counter(runs, "WaitForRenderThread", "ms")}"
                : "스레드 시간 사용 불가";
            string timingText;
            if (runs.TrueForAll(r => r.TimingSamples > 0))
            {
                timingText = $"FrameTimingManager CPU 프레임 시간 평균 {Avg(runs, r => r.TimingCpuMean):F3}ms / GPU 프레임 시간 평균 {Avg(runs, r => r.TimingGpuMean):F3}ms (표본 {Join(runs, r => r.TimingSamples, "F0")}개/회차)";
            }
            else
            {
                timingText = $"FrameTimingManager CPU/GPU 시간: 표본을 얻지 못함(기능 켜짐 {FrameTimingManager.IsFeatureEnabled()}, 유효 표본 {Join(runs, r => r.TimingSamples, "F0")}개/회차) - CPU/GPU 를 가르지 못함";
            }
            Metric.Log($"성능 부수 측정 [{c.Label}] [{config}] [{World(on)}]: {gc}; {render}; {timingText}; 지표 청크: 활성 청크 {last.Chunks}개 · 삼각형 {last.ChunkTriangles}개, 표면 갱신(PlanetSurface.UpdateSurface) 평균 {Avg(runs, r => r.SurfaceUpdateMeanMs):F4}ms / 최대 {Max(runs, r => r.SurfaceUpdateMaxMs):F3}ms, 쿼드트리 재선택 {Join(runs, r => r.Selections, "F0")}회/회차 (선택 1회 평균 {Avg(runs, r => r.SurfaceSelectMeanMs):F4}ms); " +
                       $"{cpu}; 마지막 회차 끝 상태: 살아 있는 운석 {last.MeteorsAlive}개 · 탐지 {last.Detected}개 · 낙하 지점 표시 {last.ImpactMarkers}개 · HUD 탐지 마커 {last.HudMarkers}개(화면 안 {last.HudMarkersVisible}개)");
            Metric.Log($"성능 병목 후보 [{c.Label}] [{config}] [{World(on)}]: {Bottleneck(runs, mean)}");
        }

        static string RenderStats(List<RunData> runs)
        {
            bool profilerUsable = Usable(runs, "DrawCalls") && Mean(runs, "DrawCalls") > 0.0;
            bool statsUsable = Avg(runs, r => r.UsDrawCalls) > 0.0;
            string profiler = profilerUsable
                ? $"ProfilerRecorder: SetPass {Mean(runs, "SetPass"):F1} · 드로우콜 {Mean(runs, "DrawCalls"):F1} · 배치 {Mean(runs, "Batches"):F1} · 삼각형 {Mean(runs, "Triangles"):F0} · 정점 {Mean(runs, "Vertices"):F0} · 그림자 캐스터 {Mean(runs, "ShadowCasters"):F1}"
                : "ProfilerRecorder 렌더 카운터는 0 이거나 사용 불가";
            string stats = statsUsable
                ? $"UnityStats: SetPass {Avg(runs, r => r.UsSetPass):F1} · 드로우콜 {Avg(runs, r => r.UsDrawCalls):F1} · 배치 {Avg(runs, r => r.UsBatches):F1} · 삼각형 {Avg(runs, r => r.UsTriangles):F0} · 정점 {Avg(runs, r => r.UsVertices):F0} · 그림자 캐스터 {Avg(runs, r => r.UsShadowCasters):F1}"
                : "UnityStats 렌더 카운터는 0 이거나 사용 불가";
            return $"렌더 통계(프레임당 평균): {profiler}; {stats}";
        }

        /// <summary>
        /// 병목 후보(미확인). 에디터 PlayMode 의 '메인 스레드' 마커는 프레임 시간 전체(대기 포함)라 CPU/GPU 를 가르지 못한다. 그래서 짐작할 수 있는 것만 적는다:
        /// 스크립트(Update+LateUpdate)가 프레임 시간에서 차지하는 비중, 스크립트 밖 메인 스레드 시간(렌더 제출 · 컬링 · 그림자 · 캔버스 · Present 등 합), 드로우콜/그림자 캐스터 수.
        /// </summary>
        static string Bottleneck(List<RunData> runs, double mean)
        {
            if (!Usable(runs, "ScriptUpdate")) return "원인 미확인 (스레드 시간을 읽지 못했다).";
            double scripts = Mean(runs, "ScriptUpdate") + (Usable(runs, "ScriptLateUpdate") ? Mean(runs, "ScriptLateUpdate") : 0.0);
            double outside = Math.Max(0.0, mean - scripts);
            double share = scripts / mean;
            string draws = Usable(runs, "DrawCalls") ? $"드로우콜 {Mean(runs, "DrawCalls"):F0}개 · SetPass {Mean(runs, "SetPass"):F0}개 · 그림자 캐스터 {Mean(runs, "ShadowCasters"):F0}개 · 삼각형 {Mean(runs, "Triangles"):F0}개" : "렌더 카운터 사용 불가";
            string where = share >= 0.4
                ? "스크립트(게임 코드 Update/LateUpdate)가 프레임 시간의 40% 이상이라 게임 스크립트가 후보다"
                : "스크립트는 프레임 시간의 40% 미만이고 나머지가 스크립트 밖(렌더 제출 · 컬링 · 그림자 패스 · 캔버스 · Present 대기 · GPU 대기)이라 렌더링 쪽이 후보다";
            return $"프레임 시간 {mean:F3}ms 중 스크립트 Update+LateUpdate {scripts:F3}ms ({share:P0}), 스크립트 밖 {outside:F3}ms ({1.0 - share:P0}); 렌더 부하 {draws}. {where}. " +
                   "다만 이 분해는 프로파일러 마커 합으로 짐작한 것이고 CPU 렌더 스레드와 GPU 시간을 가르지 못했다(에디터 배치 모드, 이 환경의 FrameTimingManager 로는 CPU/GPU 값을 얻지 못했다) - 원인 미확인.";
        }

        static void LogAsteroidEffect(Ctx c, string config, List<RunData> on, List<RunData> off)
        {
            double meanOn = Avg(on, r => r.Stats.Mean), meanOff = Avg(off, r => r.Stats.Mean);
            double diff = meanOn - meanOff;
            double rangeOn = Max(on, r => r.Stats.Mean) - Min(on, r => r.Stats.Mean);
            double rangeOff = Max(off, r => r.Stats.Mean) - Min(off, r => r.Stats.Mean);
            var pairs = new List<string>();
            for (int i = 0; i < on.Count && i < off.Count; i++) pairs.Add((on[i].Stats.Mean - off[i].Stats.Mean).ToString("+0.000;-0.000"));
            double medDiff = Avg(on, r => r.Stats.Median) - Avg(off, r => r.Stats.Median);
            double p95Diff = Avg(on, r => r.Stats.P95) - Avg(off, r => r.Stats.P95);
            string verdict = Math.Abs(diff) > Math.Max(rangeOn, rangeOff)
                ? "차이가 같은 조건의 회차 편차 범위보다 크다 (소행성 영향 후보, 인과는 이 측정만으로 확정하지 못함)"
                : "차이가 같은 조건의 회차 편차 범위 이내다 (소행성 영향을 실행 편차와 가려내지 못함)";
            double scriptDiff = Mean(on, "ScriptUpdate") + Mean(on, "ScriptLateUpdate") - Mean(off, "ScriptUpdate") - Mean(off, "ScriptLateUpdate");
            Metric.Log($"소행성 영향 [{c.Label}] [{config}]: 소행성 5개 있음 3회 평균 {meanOn:F3}ms (회차 {Join(on, r => r.Stats.Mean)}) / 끔 {meanOff:F3}ms (회차 {Join(off, r => r.Stats.Mean)}) -> 있음-끔 평균 차이 {diff:+0.000;-0.000}ms/프레임 " +
                       $"(번갈아 잰 쌍별 차이 {string.Join(" / ", pairs)} ms, 중앙값 차이 {medDiff:+0.000;-0.000}ms, 95% 차이 {p95Diff:+0.000;-0.000}ms, 스크립트 Update+LateUpdate 합계 차이 {scriptDiff:+0.000;-0.000}ms), " +
                       $"같은 조건 안 회차 편차(최대-최소) 있음 {rangeOn:F3}ms / 끔 {rangeOff:F3}ms -> {verdict}");
        }

        /// <summary>참고 시점 R: 소행성 5개의 비용을 시각 메시를 그리는 몫과 그 밖의 몫(Update · 궤도 이동 · 운석 충돌 검사 등)으로 가른다</summary>
        static void LogMeshEffect(Ctx c, string config, List<RunData> on, List<RunData> meshOff, List<RunData> off)
        {
            double mOn = Avg(on, r => r.Stats.Mean), mMesh = Avg(meshOff, r => r.Stats.Mean), mOff = Avg(off, r => r.Stats.Mean);
            double render = mOn - mMesh, other = mMesh - mOff;
            double range = Math.Max(Max(on, r => r.Stats.Mean) - Min(on, r => r.Stats.Mean), Math.Max(Max(meshOff, r => r.Stats.Mean) - Min(meshOff, r => r.Stats.Mean), Max(off, r => r.Stats.Mean) - Min(off, r => r.Stats.Mean)));
            double scriptOther = Mean(meshOff, "ScriptUpdate") + Mean(meshOff, "ScriptLateUpdate") - Mean(off, "ScriptUpdate") - Mean(off, "ScriptLateUpdate");
            string verdictRender = Math.Abs(render) > range ? "편차보다 크다" : "편차 이내";
            string verdictOther = Math.Abs(other) > range ? "편차보다 크다" : "편차 이내";
            Metric.Log($"소행성 영향 분해 [{c.Label}] [{config}]: 소행성 켬 {mOn:F3}ms (회차 {Join(on, r => r.Stats.Mean)}) / 켠 채 시각 메시만 끔 {mMesh:F3}ms (회차 {Join(meshOff, r => r.Stats.Mean)}) / 끔 {mOff:F3}ms (회차 {Join(off, r => r.Stats.Mean)}) -> " +
                       $"시각 메시를 그리는 몫(켬-메시 끔) {render:+0.000;-0.000}ms ({verdictRender}), 그 밖의 몫(메시 끔-끔: 소행성 Update · 궤도 이동 · 충돌 판정 · 물리 동기화 등) {other:+0.000;-0.000}ms ({verdictOther}, 스크립트 Update+LateUpdate 합계 차이 {scriptOther:+0.000;-0.000}ms), 세 조건의 회차 편차 최대 {range:F3}ms");
        }

        // ── 시스템별 CPU 시간 (부수 측정 d) ──────────────────────

        const int SysPlanet = 0, SysOrbit = 1, SysMeteor = 2, SysTransmission = 3, SysDetection = 4, SysTurret = 5, SysLaser = 6, SysMissile = 7, SysShield = 8, SysPower = 9, SysHud = 10, SysMarkers = 11, SysSurface = 12, SysPlayer = 13, SysCount = 14;

        static long Now() => System.Diagnostics.Stopwatch.GetTimestamp();

        static double Micros(long ticks, int frames) => ticks * 1e6 / System.Diagnostics.Stopwatch.Frequency / frames;

        IEnumerator MeasureSystems()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Metric.Log("최종 성능 시스템별 CPU: 건너뜀 - 그래픽 장치가 Null(-NoGraphics)이라 실제 루프 프레임이 렌더를 하지 않는다 (그래픽 모드 play 에서만 측정한다)");
                Assert.Ignore("최종 성능 측정은 실제 GPU 렌더(그래픽 모드)에서만 의미가 있다: -NoGraphics 에서는 건너뛴다");
            }

            ctx = new Ctx { View = View.A };
            Ctx c = ctx;
            yield return Setup(c, View.A);
            LogEnvironment(c);
            ResetState(c);
            BuildLoadWorld(c);
            ResetState(c);
            for (int i = 0; i < 3; i++) yield return null;
            ValidateLoadWorld(c);
            SetAsteroids(c, true);

            // 1) 실제 Unity 루프: 스크립트 Update/LateUpdate 합계 (ProfilerRecorder)
            ResetState(c);
            for (int i = 0; i < Warmup; i++) yield return null;
            c.Counters.Reset();
            int livePowerSolveStart = c.Gm.Power.SolveCount;
            var times = new double[Frames];
            for (int i = 0; i < Frames; i++)
            {
                yield return null;
                times[i] = Time.unscaledDeltaTime * 1000.0;
                c.Counters.Sample();
            }
            int livePowerSolves = c.Gm.Power.SolveCount - livePowerSolveStart;
            FrameStats frame = FrameStats.From(times);
            PerfCounters.Reading update = c.Counters.Read("ScriptUpdate", Frames);
            PerfCounters.Reading late = c.Counters.Read("ScriptLateUpdate", Frames);
            PerfCounters.Reading main = c.Counters.Read("MainThread", Frames);
            Assert.AreEqual(Frames, frame.Count);
            Assert.IsTrue(update.Valid && late.Valid, "스크립트 Update/LateUpdate 마커를 읽을 수 있어야 한다");

            // 2) 수동 구동: 시스템마다 Stopwatch (한 프레임 = 1/60초, 실제 실행 순서)
            const int n = 300;
            const float dt = 1f / 60f;
            GameManager gm = c.Gm;
            Planet planet = c.Planet;
            var asteroids = new Asteroid[gm.Asteroids.Count];
            for (int i = 0; i < asteroids.Length; i++) asteroids[i] = gm.Asteroids[i];
            // 앞의 실제 루프에서 프레임이 길어지면(에셋 연결 이후 모델이 무겁다) 같은 프레임 수 동안 월드 시간이 더 흘러 낮은 고도의 운석이 지표에 닿을 수 있다:
            // 회차 시작 상태(사라진 운석을 다시 채운 60개 부하)로 되돌린 다음 센다.
            ResetSystemMeasurementState(c);
            Meteor[] meteors = Meteor.Active.ToArray();
            Turret[] turrets = c.Cluster.Turrets.ToArray();
            Laser[] lasers = c.Cluster.Lasers.ToArray();
            MissileLauncher[] launchers = c.Cluster.Launchers.ToArray();
            ShieldGenerator[] shields = c.Cluster.Shields.ToArray();
            Assert.AreEqual(60, meteors.Length);

            ResetSystemMeasurementState(c);
            var ticks = new long[SysCount];
            int manualPowerSolveStart = gm.Power.SolveCount;
            for (int it = 0; it < n; it++)
            {
                long t = Now();
                gm.AdvancePlayTime(dt);
                planet.Rotate(planet.RotationSpeedDeg * dt);
                ticks[SysPlanet] += Now() - t;

                t = Now();
                for (int i = 0; i < asteroids.Length; i++) asteroids[i].UpdateOrbit();
                ticks[SysOrbit] += Now() - t;

                t = Now();
                for (int i = 0; i < meteors.Length; i++) meteors[i].Advance(dt);
                ticks[SysMeteor] += Now() - t;

                t = Now();
                gm.Transmission.Evaluate();
                ticks[SysTransmission] += Now() - t;

                t = Now();
                gm.Detection.Refresh();
                ticks[SysDetection] += Now() - t;

                t = Now();
                for (int i = 0; i < turrets.Length; i++) turrets[i].Tick(dt);
                ticks[SysTurret] += Now() - t;

                t = Now();
                for (int i = 0; i < lasers.Length; i++) lasers[i].Tick(dt);
                ticks[SysLaser] += Now() - t;

                t = Now();
                for (int i = 0; i < launchers.Length; i++) launchers[i].Tick(dt);
                ticks[SysMissile] += Now() - t;

                t = Now();
                for (int i = 0; i < shields.Length; i++) shields[i].Tick(dt);
                ticks[SysShield] += Now() - t;

                t = Now();
                gm.Power.Refresh();
                ticks[SysPower] += Now() - t;

                t = Now();
                c.Hud.RefreshNow();
                ticks[SysHud] += Now() - t;

                t = Now();
                c.Hud.RefreshMarkersNow();
                gm.ImpactMarkers.Refresh();
                ticks[SysMarkers] += Now() - t;

                t = Now();
                c.Surface.UpdateSurface(c.Cam.transform.position, false);
                ticks[SysSurface] += Now() - t;

                t = Now();
                c.Player.Step(dt, Vector2.zero, false, 0f);
                c.PlayerRig.Place(dt);
                ticks[SysPlayer] += Now() - t;
                Assert.AreEqual(60, Meteor.Active.Count, "수동 시스템 측정의 모든 틱에 운석60개 부하 유지");
            }
            int manualPowerSolves = gm.Power.SolveCount - manualPowerSolveStart;
            double sum = 0.0;
            var us = new double[SysCount];
            for (int i = 0; i < SysCount; i++)
            {
                us[i] = Micros(ticks[i], n);
                sum += us[i];
            }
            Assert.AreEqual(60, Meteor.Active.Count, "수동 구동: 탐지 그룹2000~2200m에서 시작, 5초 뒤에도 최소1775m로 모든 방어 사거리 밖");

            // 3) 세부: 전력망 강제 재계산, 운석 충돌 검사(소행성 + 보호막 돔) 직접 측정, 소행성 켠/끈 세계의 운석 낙하 비교
            long powerTicks = 0;
            for (int it = 0; it < n; it++)
            {
                long t = Now();
                gm.Power.Refresh(true);
                powerTicks += Now() - t;
            }
            double powerForced = Micros(powerTicks, n);
            // 강제 재계산 한 번의 힙 증가(근사). 3차5단계의 실제 루프는 상태가 바뀔 때만 풀므로 이 값을 매 프레임 비용으로 간주하지 않는다.
            double powerAllocBytes = -1.0;
            for (int attempt = 0; attempt < 5 && powerAllocBytes < 0.0; attempt++)
            {
                GC.Collect();
                int collections0 = GC.CollectionCount(0);
                long heap0 = GC.GetTotalMemory(false);
                const int solves = 100;
                for (int it = 0; it < solves; it++) gm.Power.Refresh(true);
                long heap1 = GC.GetTotalMemory(false);
                if (GC.CollectionCount(0) == collections0) powerAllocBytes = (heap1 - heap0) / (double)solves;
            }

            ResetSystemMeasurementState(c);
            long collisionTicks = 0;
            DVec3 center = DVec3.From(planet.Center);
            for (int it = 0; it < n; it++)
            {
                long t = Now();
                for (int i = 0; i < meteors.Length; i++)
                {
                    Meteor m = meteors[i];
                    Vector3 p = m.transform.position;
                    Vector3 offset = p - planet.Center;
                    double distance = offset.magnitude;
                    DVec3 along = DVec3.From(offset / (float)distance);
                    double step = m.Settings.fallSpeed * dt;
                    Asteroid.TryIntercept(center + along * distance, center + along * (distance - step), m.Settings.visualRadius, out Asteroid hit, out double hitT, out DVec3 hitDirection);
                    ShieldGenerator.Intercept(m, p, p - offset.normalized * (float)step, Quaternion.identity, 1f);
                }
                collisionTicks += Now() - t;
            }
            double collision = Micros(collisionTicks, n);
            Assert.AreEqual(60, Meteor.Active.Count, "충돌 검사 측정 중 운석이 끝나면 안 된다");

            double advanceOn = TimeAdvance(c, meteors, n, dt, true);
            double advanceOff = TimeAdvance(c, meteors, n, dt, false);
            SetAsteroids(c, true);
            ResetState(c);

            Metric.Log($"시스템별 CPU 시간 [부하 세계: 소행성 5개 + 건물 {c.Cluster.Buildings.Count}개 + 운석 {meteors.Length}개, 탐지 그룹 고도2000~2200m(5초 내 격추/충돌 없이60개 유지), 에디터 PlayMode, 시스템마다 Update 진입 메서드를 실행 순서대로 직접 불러 Stopwatch 로 잰 {n}프레임 평균, 프레임당 µs]: " +
                       $"행성 자전+게임 시계 {us[SysPlanet]:F1} / 소행성 궤도 갱신(5개) {us[SysOrbit]:F1} / 운석 낙하 Advance(60개, 소행성·보호막 충돌 검사 포함) {us[SysMeteor]:F1} / 송전 평가 {us[SysTransmission]:F1} / 탐지 Refresh {us[SysDetection]:F1} / " +
                       $"방어시설 틱: 포탑 {turrets.Length}개 {us[SysTurret]:F1} · 레이저 {lasers.Length}개 {us[SysLaser]:F1} · 미사일 발사대 {launchers.Length}개 {us[SysMissile]:F1} · 보호막 {shields.Length}개 {us[SysShield]:F1} / 전력망 Refresh {us[SysPower]:F1}(수동 {n}틱 중 실제SolveCount 증가 {manualPowerSolves}회) / " +
                       $"HUD 갱신 {us[SysHud]:F1} / HUD 탐지 마커 투영+낙하 지점 표시 {us[SysMarkers]:F1} / 지표 청크 갱신 {us[SysSurface]:F1} / 플레이어+카메라 {us[SysPlayer]:F1} => 합계 {sum:F1}µs ({sum / 1000.0:F3}ms). 강제 재계산은 아래 별도 측정이며 실제 루프 비용에 매 프레임 합산하지 않는다.");
            Metric.Log($"시스템별 CPU 세부: 운석 충돌 검사 직접 측정(운석 {meteors.Length}개 x [소행성 {asteroids.Length}개 TryIntercept + 보호막 돔 {shields.Length}개 Intercept]) {collision:F1}µs/프레임 (운석 한 개당 {collision / meteors.Length:F3}µs); " +
                       $"운석 Advance 60개만 따로: 소행성 켠 세계 {advanceOn:F1}µs / 끈 세계 {advanceOff:F1}µs -> 소행성이 늘린 비용 {advanceOn - advanceOff:F1}µs/프레임; 전력망 강제 재계산(Refresh(true), 건물 {c.Cluster.Buildings.Count}개) {powerForced:F1}µs/호출, 호출당 힙 증가 {(powerAllocBytes >= 0.0 ? powerAllocBytes.ToString("F0") + "바이트(근사)" : "측정 실패(GC 수집이 끼어듦)")}");
            double scripts = update.PerFrameMean + late.PerFrameMean;
            Metric.Log($"실제 Unity 루프의 스크립트 합계 [같은 부하 세계(플레이어 시점 A, 소행성 5개 켬), ProfilerRecorder {Frames}프레임 평균, 실제Power.SolveCount 증가 {livePowerSolves}회]: 프레임 시간 평균 {frame.Mean:F3}ms ({FrameStats.Fps(frame.Mean):F1} fps), 메인 스레드 {(main.Valid ? main.PerFrameMean.ToString("F3") + "ms" : "사용 불가")}, " +
                       $"Update 스크립트 합계 {update.PerFrameMean:F3}ms + LateUpdate 스크립트 합계 {late.PerFrameMean:F3}ms = {scripts:F3}ms; 수동 구동 합계 {sum / 1000.0:F3}ms 와의 차이 {scripts - sum / 1000.0:+0.000;-0.000}ms " +
                       "(차이에는 Unity 의 컴포넌트 호출 오버헤드 · 위 목록에 없는 Update(Fx · 전선/송전탑/송수신기 연결선 표시 · 별 · 플레이어 입력/상호작용 · 권총 · 건설 컨트롤러 · 웨이브 · 우주선 · 파편)가 섞여 있어 정확히 가르지 못한다. 3차4단계: 실제 루프는 기존 고도450~1100m, 수동 구동은 고도2000~2200m이므로 이 차이를 최적화 전후 수치로 쓰지 않는다)");

            for (int i = 0; i < SysCount; i++) AssertFinitePositive(us[i] + 1e-9, "시스템 " + i + " 시간");
            AssertFinitePositive(collision, "충돌 검사 시간");
            AssertFinitePositive(scripts, "스크립트 합계");
        }

        /// <summary>
        /// 수동 시스템 비용 시험만의 배치: 새 레이저600m가 기존450~1100m의 일부 운석을 격추하므로 탐지 그룹을2000~2200m로 올린다.
        /// 가장 빠른 소형45m/s도300틱(5초)에225m만 내려가며, 최저1775m는 미사일1500m 밖이고 최고2200m는 저궤도 소행성 껍질 아래다.
        /// 게임 설정/낙하속도/체력은 바꾸지 않는다. 기존 렌더 회차의 배치도 건드리지 않는다.
        /// </summary>
        static void ResetSystemMeasurementState(Ctx c)
        {
            ResetState(c);
            Planet planet = c.Planet;
            for (int i = 0; i < PerfMeteors.DetectedGroup; i++)
            {
                Meteor meteor = c.Meteors.Items[i];
                float originalAltitude = Vector3.Distance(meteor.transform.position, planet.Center) - planet.Radius;
                float u = Mathf.InverseLerp(PerfMeteors.DetectedAltitudeMin, PerfMeteors.DetectedAltitudeMax, originalAltitude);
                float altitude = Mathf.Lerp(2000f, 2200f, u);
                float fallSeconds = DropZoneMath.FallSeconds(altitude, meteor.Settings.visualRadius, meteor.Settings.fallSpeed);
                Vector3 direction = DropZoneMath.SpawnDirection(meteor.PredictedImpactLocal, planet.Axis, planet.SpinDegrees, planet.RotationSpeedDeg, fallSeconds);
                meteor.transform.position = planet.Center + direction.normalized * (planet.Radius + altitude);
                meteor.SetPredictedImpact(meteor.PredictedImpactLocal);
            }
            c.Gm.Detection.Invalidate();
        }

        /// <summary>운석 Advance 60개의 프레임당 µs (소행성을 켠/끈 세계). 측정마다 운석 고도를 처음 값으로 되돌린다.</summary>
        static double TimeAdvance(Ctx c, Meteor[] meteors, int n, float dt, bool asteroidsOn)
        {
            SetAsteroids(c, asteroidsOn);
            ResetSystemMeasurementState(c);
            long ticks = 0;
            for (int it = 0; it < n; it++)
            {
                long t = Now();
                for (int i = 0; i < meteors.Length; i++) meteors[i].Advance(dt);
                ticks += Now() - t;
                Assert.AreEqual(60, Meteor.Active.Count, "운석 Advance 비용 측정의 모든 틱에60개 유지");
            }
            return Micros(ticks, n);
        }

        // ── GC 할당 출처 (부수 측정 a 보강) ──────────────────────

        sealed class Group
        {
            public string Name;
            public readonly List<Behaviour> Members = new List<Behaviour>();
        }

        static Group MakeGroup(string name, params Behaviour[] members)
        {
            var g = new Group { Name = name };
            foreach (Behaviour b in members)
            {
                if (b != null) g.Members.Add(b);
            }
            return g;
        }

        static void Enable(Group g, bool on)
        {
            foreach (Behaviour b in g.Members)
            {
                if (b != null) b.enabled = on;
            }
        }

        IEnumerator MeasureGcFrames(Ctx c, int warmupFrames, int frames, double[] bytesAndAllocs)
        {
            for (int i = 0; i < warmupFrames; i++) yield return null;
            c.Counters.Reset();
            for (int i = 0; i < frames; i++)
            {
                yield return null;
                c.Counters.Sample();
            }
            bytesAndAllocs[0] = c.Counters.Read("GcBytes", frames).PerFrameMean;
            bytesAndAllocs[1] = c.Counters.Read("GcAllocs", frames).PerFrameMean;
        }

        IEnumerator MeasureGcSources()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Metric.Log("최종 성능 GC 할당 출처: 건너뜀 - 그래픽 장치가 Null(-NoGraphics)이다 (그래픽 모드 play 에서만 측정한다)");
                Assert.Ignore("그래픽 모드에서만 측정한다");
            }

            ctx = new Ctx { View = View.A };
            Ctx c = ctx;
            yield return Setup(c, View.A);
            LogEnvironment(c);
            float gcSetupPreviousTimeScale = Time.timeScale;
            double gcSetupCanonicalization = 0;
            try
            {
                Time.timeScale = 0;
                yield return null; // Ordinary zero-delta barrier before constructing the controlled load.
                Assert.AreEqual(0f, Time.deltaTime);
                ResetState(c);
                BuildLoadWorld(c);
                ResetState(c);
                int expected = PerfMeteors.DetectedGroup + PerfMeteors.HiddenGroup;
                Meteor[] actors = c.Meteors.Items.ToArray();
                var health = new float[expected];
                var originalPositions = new Vector3[expected];
                var canonicalPositions = new Vector3[expected];
                Assert.AreEqual(expected, actors.Length);
                for (int i = 0; i < expected; i++) { health[i] = actors[i].Health; originalPositions[i] = actors[i].transform.position; }
                double pausedClock = c.Gm.PlayTime;
                for (int frame = 0; frame < 3; frame++)
                {
                    yield return null; // The same three original settle frames, with no game-time damage.
                    Assert.AreEqual(0f, Time.deltaTime); Assert.AreEqual(pausedClock, c.Gm.PlayTime);
                    Assert.AreEqual(expected, c.Meteors.Items.Count); Assert.AreEqual(expected, Meteor.Active.Count);
                    for (int i = 0; i < expected; i++)
                    {
                        Meteor actor = actors[i];
                        Assert.AreSame(actor, c.Meteors.Items[i]); Assert.IsTrue(actor != null && actor.IsAlive && actor.isActiveAndEnabled);
                        Assert.AreEqual(health[i], actor.Health); Assert.Contains(actor, Meteor.Active);
                        // Advance(0) captures a newly reseeded float position once. Its float reprojection
                        // can canonicalize that first pose by an ULP; subsequent zero-time poses are exact.
                        if (frame == 0)
                        {
                            canonicalPositions[i] = actor.transform.position;
                            gcSetupCanonicalization = Math.Max(gcSetupCanonicalization, Vector3.Distance(originalPositions[i], canonicalPositions[i]));
                        }
                        else Assert.AreEqual(canonicalPositions[i], actor.transform.position);
                    }
                }
            }
            finally { Time.timeScale = gcSetupPreviousTimeScale; }
            Metric.Log($"[P6GC_PREP] original60 actors/HP preserved, three dt0 frames, first-zero max float reprojection={gcSetupCanonicalization:R}m; restoredTimeScale={Time.timeScale:R}");
            ValidateLoadWorld(c);
            SetAsteroids(c, true);

            GameManager gm = c.Gm;
            var turrets = new List<Behaviour>();
            foreach (Turret t in c.Cluster.Turrets) turrets.Add(t);
            var lasers = new List<Behaviour>();
            foreach (Laser l in c.Cluster.Lasers) lasers.Add(l);
            var launchers = new List<Behaviour>();
            foreach (MissileLauncher m in c.Cluster.Launchers) launchers.Add(m);
            var shields = new List<Behaviour>();
            foreach (ShieldGenerator sg in c.Cluster.Shields) shields.Add(sg);
            var meteors = new List<Behaviour>();
            foreach (Meteor mt in c.Meteors.Items) meteors.Add(mt);
            var asteroids = new List<Behaviour>();
            foreach (Asteroid a in gm.Asteroids) asteroids.Add(a);

            var groups = new List<Group>
            {
                MakeGroup("HUD(HudView)", c.Hud),
                MakeGroup("탐지(DetectionSystem)", gm.Detection),
                MakeGroup("낙하 지점 표시(ImpactMarkerView)", gm.ImpactMarkers),
                MakeGroup("송전탑 연결선(PylonLinkView)", gm.PylonLinks),
                MakeGroup("송수신기 평가+연결선(TransmissionSystem, TransmissionLinkView)", gm.Transmission, gm.TransmissionLinks),
                MakeGroup("포탑 " + turrets.Count + "개", turrets.ToArray()),
                MakeGroup("레이저 " + lasers.Count + "개", lasers.ToArray()),
                MakeGroup("미사일 발사대 " + launchers.Count + "개", launchers.ToArray()),
                MakeGroup("보호막 발생기 " + shields.Count + "개", shields.ToArray()),
                MakeGroup("운석 " + meteors.Count + "개 (끄면 낙하 · 탐지 목록에서 빠진다)", meteors.ToArray()),
                MakeGroup("소행성 " + asteroids.Count + "개 (끄면 Active 목록에서 빠진다)", asteroids.ToArray()),
                MakeGroup("플레이어/카메라 컴포넌트(PlayerController · PlayerCameraRig · 상호작용 · 권총 · 건설)", c.Player.GetComponents<Behaviour>()),
                MakeGroup("행성 + 지표 청크(Planet, PlanetSurface)", c.Planet, c.Surface),
                MakeGroup("GameManager 오브젝트의 모든 컴포넌트(GameManager · WaveManager · WireView · SpaceshipSystem 포함)", gm.GetComponents<Behaviour>()),
            };

            const int shortWarmup = 30;
            const int frames = 240;
            var result = new double[2];
            int version0 = gm.Power.Version, pylon0 = gm.Power.PylonRecomputeCount, transmission0 = gm.Power.TransmissionRecomputeCount, solves0 = gm.Power.SolveCount;
            double gcMeasurementClock = gm.PlayTime, gcMeasurementLaser = 0;
            for (int i = 0; i < c.Cluster.Lasers.Count; i++) gcMeasurementLaser += c.Cluster.Lasers[i].TotalDamageDealt;
            yield return MeasureGcFrames(c, Warmup, frames, result);
            double gcMeasurementDamage = -gcMeasurementLaser;
            for (int i = 0; i < c.Cluster.Lasers.Count; i++) gcMeasurementDamage += c.Cluster.Lasers[i].TotalDamageDealt;
            Assert.Greater(gm.PlayTime, gcMeasurementClock, "the original baseline window runs under restored game time");
            Assert.Greater(gcMeasurementDamage, 0, "actual weapon damage resumes; the setup pause does not disable combat");
            Metric.Log($"[P6GC_MEASURE] gameSeconds={gm.PlayTime - gcMeasurementClock:R} laserDamage={gcMeasurementDamage:R} aliveAfterBaseline={c.Meteors.AliveCount}; original warmup={Warmup}/sample={frames}, natural combat remains active");
            double baseBytes = result[0], baseAllocs = result[1];
            Metric.Log($"전력망 상태 변화 [부하 세계, 같은 {Warmup + frames}프레임 동안]: 실제PowerNetwork.SolveCount 증가 {gm.Power.SolveCount - solves0}회, Version 증가 {gm.Power.Version - version0}, 송전탑 근접 간선 재계산 {gm.Power.PylonRecomputeCount - pylon0}회, 송수신기 재계산 {gm.Power.TransmissionRecomputeCount - transmission0}회 (3차5단계: 구조/생산/소비/설정 변화 때만 풀이. Version은 변경 알림 횟수이고 실제 풀이 횟수는 SolveCount)");
            var lines = new List<string>();
            var offBytes = new Dictionary<string, double>();
            double largestShare = 0.0;
            string largestName = "";
            foreach (Group g in groups)
            {
                Enable(g, false);
                yield return MeasureGcFrames(c, shortWarmup, frames, result);
                Enable(g, true);
                offBytes[g.Name] = result[0];
                double delta = baseBytes - result[0];
                if (delta > largestShare)
                {
                    largestShare = delta;
                    largestName = g.Name;
                }
                lines.Add($"{g.Name} 끔 -> {result[0]:F0}B/프레임 ({result[1]:F1}회) = 줄어든 양 {delta:F0}B ({(baseBytes > 0 ? delta / baseBytes : 0):P0})");
            }
            // 바닥값: 전부 끈다 (끄지 않은 것 = 에디터 · 테스트 러너 · FxRunner · 별 · 파편 등)
            foreach (Group g in groups) Enable(g, false);
            yield return MeasureGcFrames(c, shortWarmup, frames, result);
            double floorBytes = result[0], floorAllocs = result[1];
            foreach (Group g in groups) Enable(g, true);
            yield return MeasureGcFrames(c, shortWarmup, frames, result);

            // 같은 종류의 일부만 끄기: 방어시설 할당이 종류(클래스)마다 한 번 생기는지(1개만 남겨도 그대로), 인스턴스마다 생기는지(끈 만큼 준다) 가른다
            var kindGroups = new List<Group> { groups[5], groups[6], groups[7], groups[8] };
            var partialLines = new List<string>();
            foreach (Group g in kindGroups)
            {
                for (int i = 1; i < g.Members.Count; i++) g.Members[i].enabled = false; // 1개만 남긴다
                yield return MeasureGcFrames(c, shortWarmup, frames, result);
                double oneLeft = result[0], oneLeftAllocs = result[1];
                for (int i = 1; i < g.Members.Count; i++) g.Members[i].enabled = true;
                partialLines.Add($"{g.Name}: 전부 켬 {baseBytes:F0}B -> 1개만 켬 {oneLeft:F0}B ({oneLeftAllocs:F1}회) -> 전부 끔 {offBytes[g.Name]:F0}B");
            }
            Metric.Log($"GC 할당 출처 보강 [같은 종류의 일부만 끄기, 부하 세계, 각 {frames}프레임 평균]: {string.Join(" | ", partialLines)} (1개만 켜도 거의 그대로면 종류마다 한 번 생기는 할당, 켠 개수에 비례해 줄면 인스턴스마다 생기는 할당이라는 짐작이나, 건물은 끄면 전력망 노드도 같이 줄어 Update 몫과 전력망 몫이 섞이므로 이 짐작도 확정이 아니다)");
            yield return MeasureGcFrames(c, shortWarmup, frames, result);

            Metric.Log($"GC 할당 출처 [{c.Label}, 부하 세계(소행성 5개 + 건물 40개 + 운석 60개), 시스템 하나씩 enabled=false, 각 {frames}프레임 평균, ProfilerRecorder GC Allocated In Frame, 에디터 PlayMode]: 전부 켠 기준 {baseBytes:F0}B/프레임 ({baseAllocs:F1}회/프레임) (다시 켠 뒤 {result[0]:F0}B) | {string.Join(" | ", lines)} | 전부 끈 바닥값 {floorBytes:F0}B/프레임 ({floorAllocs:F1}회/프레임) = 끄지 않은 오브젝트(에디터 · 테스트 러너 · 이펙트 러너 · 별 등)의 몫. " +
                       $"가장 많이 줄어든 묶음: {(largestShare > 0 ? largestName + " " + largestShare.ToString("F0") + "B" : "없음")} (하나씩 끈 차이이므로 묶음끼리 겹치는 할당은 가르지 못하고, 할당 호출 위치는 이 측정만으로 확정하지 못한다 - 미확인). " +
                       "※ 한계: 건물 묶음(포탑 · 레이저 · 미사일 발사대 · 보호막)을 enabled=false 로 끄면 Building.OnDisable 이 그 건물을 Building.All 에서 빼고 Power.MarkLinksDirty() 를 걸어 전력망 그래프 노드 · 송전탑 근접 간선에서도 같이 빠진다. " +
                       "그래서 건물 묶음의 줄어든 양은 '건물 자기 Update 의 할당'과 '전력망 재풀이(PowerNetwork.Refresh)의 할당 감소'가 섞인 값이고 둘을 가르지 못했다 - 건물 묶음의 감소량을 Update 몫이라고 읽지 말 것(운석 · 소행성 · HUD 묶음에는 이 부작용이 없다)");
            AssertFinitePositive(baseBytes + 1.0, "GC 기준");
        }
#endif
    }
}
