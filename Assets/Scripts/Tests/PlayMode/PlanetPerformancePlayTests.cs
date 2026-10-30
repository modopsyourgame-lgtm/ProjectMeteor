using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 성능 기준값 (2차 1B단계). 실제 Game 씬(그림자/블룸/HUD 포함)을 그래픽 모드 배치 실행으로 불러, 지표 시점(눈높이)과 고도 6000m 시점에서
    /// 워밍업 뒤 300프레임의 프레임 시간(Time.unscaledDeltaTime, ms)을 시점마다 3회 잰다. 이후 단계(소행성 궤도 시점 등)가 이 값과 비교한다.
    /// 측정 조건: 카메라 -> 1280x720 RenderTexture (실제 GPU 렌더), vSync 끔, targetFrameRate 제한 없음, 건물 줄 + 파편이 있는 같은 장면.
    /// 값의 신뢰성을 위해 (1) 그래픽 장치가 Null 이면(-NoGraphics) 실패하고 (2) 장면 상태(활성 청크 수/깊이 구성)와 실제 렌더 결과(RT 밝기)를 단정하며
    /// (3) 그래픽 장치/해상도/품질/렌더 파이프라인을 Metric 에 함께 남기고 (4) 같은 장면을 3회 재서 범위를 같이 기록한다.
    /// </summary>
    public class PlanetPerformancePlayTests
    {
        const int Width = 1280;
        const int Height = 720;
        const int Warmup = 90;
        const int RepeatWarmup = 30;
        const int Frames = 300;
        const int Runs = 3;
        const string ScenePath = "Assets/Scenes/Game.unity";

        sealed class Sample
        {
            public string Label;
            public double Mean, Max, Min, P95, P99;
            public double CpuMean = -1, GpuMean = -1;
            public int ActiveChunks, ActiveTriangles;
            public string Depths;
            public double SurfaceUpdateMeanMs, SurfaceUpdateMaxMs;
            public float RenderedMeanLuma;
        }

        readonly List<Sample> results = new List<Sample>();

        // 테스트가 바꾼 전역 상태: 중간에 실패해도 [UnityTearDown] 에서 되돌린다 (남기면 뒤 테스트가 vSync 꺼진 채/Game 씬이 남은 채로 돈다)
        Camera cam;
        RenderTexture rt;
        bool settingsSaved;
        int savedVSync, savedTargetFrameRate;

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (cam != null) cam.targetTexture = null;
            if (rt != null)
            {
                rt.Release();
                Object.Destroy(rt);
                rt = null;
            }
            if (settingsSaved)
            {
                QualitySettings.vSyncCount = savedVSync;
                Application.targetFrameRate = savedTargetFrameRate;
                settingsSaved = false;
            }
            yield return GameSceneDecor.UnloadGameScene();
        }

        static float MeanLuma(RenderTexture target)
        {
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            var tex = new Texture2D(target.width, target.height, TextureFormat.RGB24, false, false);
            tex.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            tex.Apply();
            RenderTexture.active = previous;
            Color32[] pixels = tex.GetPixels32();
            double sum = 0;
            int count = 0;
            for (int i = 0; i < pixels.Length; i += 7)
            {
                Color32 c = pixels[i];
                sum += (0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b) / 255.0;
                count++;
            }
            Object.Destroy(tex);
            return (float)(sum / Math.Max(1, count));
        }

        IEnumerator Measure(string label, PlanetSurface surface, int warmup)
        {
            for (int i = 0; i < warmup; i++) yield return null;

            var times = new double[Frames];
            double cpu = 0, gpu = 0;
            int timingSamples = 0;
            var timings = new FrameTiming[1];
            double metricsUpdateMs0 = surface.Metrics.TotalUpdateMs;
            int updates0 = surface.Metrics.Updates;
            surface.Metrics.MaxUpdateMs = 0;
            for (int i = 0; i < Frames; i++)
            {
                yield return null;
                times[i] = Time.unscaledDeltaTime * 1000.0;
                if (FrameTimingManager.IsFeatureEnabled())
                {
                    FrameTimingManager.CaptureFrameTimings();
                    if (FrameTimingManager.GetLatestTimings(1, timings) > 0 && timings[0].cpuFrameTime > 0 && timings[0].gpuFrameTime > 0)
                    {
                        cpu += timings[0].cpuFrameTime;
                        gpu += timings[0].gpuFrameTime;
                        timingSamples++;
                    }
                }
            }

            double sum = 0, max = 0, min = double.MaxValue;
            foreach (double t in times)
            {
                sum += t;
                max = Math.Max(max, t);
                min = Math.Min(min, t);
            }
            var sorted = (double[])times.Clone();
            Array.Sort(sorted);
            var s = new Sample
            {
                Label = label,
                Mean = sum / Frames,
                Max = max,
                Min = min,
                P95 = sorted[(int)(Frames * 0.95)],
                P99 = sorted[(int)(Frames * 0.99)],
                ActiveChunks = surface.ActiveCount,
                ActiveTriangles = surface.ActiveTriangleCount,
                Depths = string.Join("/", surface.CountPerDepth()),
                SurfaceUpdateMeanMs = (surface.Metrics.TotalUpdateMs - metricsUpdateMs0) / Math.Max(1, surface.Metrics.Updates - updates0),
                SurfaceUpdateMaxMs = surface.Metrics.MaxUpdateMs,
                RenderedMeanLuma = MeanLuma(rt),
            };
            if (timingSamples > 0)
            {
                s.CpuMean = cpu / timingSamples;
                s.GpuMean = gpu / timingSamples;
            }
            Assert.Greater(s.Mean, 0.0, label + ": 프레임 시간이 0 이다");
            Assert.Greater(s.RenderedMeanLuma, 0.01f, label + ": 렌더 결과가 거의 검다 (실제로 그려지지 않았다면 프레임 시간이 무의미하다)");
            results.Add(s);
        }

        IEnumerator MeasureRuns(string label, PlanetSurface surface, int runs = Runs)
        {
            for (int r = 0; r < runs; r++) yield return Measure(label, surface, r == 0 ? Warmup : RepeatWarmup);
        }

        [UnityTest]
        [Timeout(300000)]
        public IEnumerator FrameTimes_AtEyeLevel_AndAtAltitude6000()
        {
#if UNITY_EDITOR
            Assert.AreNotEqual(GraphicsDeviceType.Null, SystemInfo.graphicsDeviceType,
                "성능 기준값은 실제 GPU 렌더에서만 의미가 있다: -NoGraphics 로 돌리면 렌더가 생략돼 그럴듯하지만 무의미한 값이 나온다");

            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;

            GameManager gm = GameManager.Instance;

            GameSceneDecor.PrepareScene(gm);
            Assert.IsNotNull(gm);
            gm.CursorLockEnabled = false;
            gm.Waves.Running = false;
            cam = gm.MainCamera;
            Planet planet = gm.Planet;
            PlayerController player = gm.Player;
            var rig = player.GetComponent<PlayerCameraRig>();
            var hud = Object.FindFirstObjectByType<HudView>();
            yield return null;
            hud.AttachToCamera(cam);

            savedVSync = QualitySettings.vSyncCount;
            savedTargetFrameRate = Application.targetFrameRate;
            settingsSaved = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;

            GameSceneDecor.Result decor = GameSceneDecor.Decorate(gm);
            Vector3 up = player.transform.up;
            Vector3 forward = player.transform.forward;
            PlanetSurface surface = planet.Surface;
            Assert.IsTrue(surface.Streaming, "Game 씬의 행성 표면 청크 스트리밍이 켜져 있어야 한다");
            int maxDepth = surface.Config.maxDepth;

            rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.Create();
            Assert.IsTrue(rt.IsCreated());
            cam.targetTexture = rt;

            // A) 지표 시점: 1인칭 눈높이, 건물 줄을 바라본다 (행성은 자전 중, 그림자 켜짐)
            rig.SetMode(CameraMode.FirstPerson);
            rig.SetPitch(4f);
            yield return MeasureRuns("지표 시점(눈높이 1.65m, 1인칭)", surface);
            {
                int[] depths = surface.CountPerDepth();
                Assert.GreaterOrEqual(depths[maxDepth], 20, "눈높이 시점은 가장 잘게 쪼갠 청크(깊이 " + maxDepth + ")가 주변을 채운다: " + string.Join("/", depths));
                Assert.GreaterOrEqual(surface.ActiveCount, 20);
            }

            // B) 고도 6000m: 플레이어 바로 위 중심까지 12000m 에서 행성을 내려다본다
            rig.enabled = false;
            Vector3 high = planet.Center + up * (planet.Radius + 6000f);
            cam.transform.position = high;
            cam.transform.rotation = Quaternion.LookRotation(planet.Center - high, forward);
            cam.fieldOfView = 70f;
            yield return MeasureRuns("고도 6000m(중심에서 12000m, 행성 전체를 내려다봄, FOV 70)", surface);
            {
                int[] depths = surface.CountPerDepth();
                int coarse = 0;
                for (int d = 0; d < depths.Length; d++)
                {
                    if (d < 2 || d > 3) Assert.AreEqual(0, depths[d], $"고도 6000m 에서는 깊이 2~3 청크만 있어야 한다 (깊이 {d}: {depths[d]}개, 전체 {string.Join("/", depths)})");
                    else coarse += depths[d];
                }
                Assert.AreEqual(surface.ActiveCount, coarse);
                Assert.GreaterOrEqual(surface.ActiveCount, 30, "행성의 보이는 쪽 전체(지평선 반각 60°)를 덮는 청크 수");
            }

            // C) 3인칭 지표 시점 (참고)
            rig.enabled = true;
            rig.SetMode(CameraMode.ThirdPerson);
            rig.SetPitch(-15f);
            yield return MeasureRuns("지표 시점(3인칭, 참고)", surface, 1); // 기준값이 아닌 참고 시점은 한 번만 (테스트 시간)
            Assert.GreaterOrEqual(surface.CountPerDepth()[maxDepth], 20, "3인칭 지표 시점도 가장 잘게 쪼갠 청크가 주변을 채운다");

            string quality = QualitySettings.names.Length > 0 ? QualitySettings.names[QualitySettings.GetQualityLevel()] : "?";
            string pipeline = GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.name : "내장";
            Metric.Log($"성능 측정 환경: 그래픽 장치 {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}, {SystemInfo.graphicsMemorySize}MB), Unity {Application.unityVersion}, 렌더 파이프라인 {pipeline}, " +
                       $"품질 레벨 {quality}(그림자 {QualitySettings.shadows}, 그림자 거리 {QualitySettings.shadowDistance:F0}m), RT {Width}x{Height}, vSync {QualitySettings.vSyncCount}, targetFrameRate {Application.targetFrameRate}, " +
                       $"워밍업 {Warmup}프레임(반복 {RepeatWarmup}) 뒤 {Frames}프레임 x 기준 시점 {Runs}회(3인칭 참고 1회), 건물 {decor.Extractors.Length + 1}개 + 파편 장면");

            var byLabel = new List<string>();
            var groups = new Dictionary<string, List<Sample>>();
            foreach (Sample s in results)
            {
                if (!groups.ContainsKey(s.Label))
                {
                    groups[s.Label] = new List<Sample>();
                    byLabel.Add(s.Label);
                }
                groups[s.Label].Add(s);
            }
            foreach (string label in byLabel)
            {
                List<Sample> runs = groups[label];
                Assert.AreEqual(label.Contains("참고") ? 1 : Runs, runs.Count);
                var ordered = new List<Sample>(runs);
                ordered.Sort((a, b) => a.Mean.CompareTo(b.Mean));
                Sample s = ordered[ordered.Count / 2]; // 평균이 중간인 회차를 대표로
                string means = string.Join(" / ", runs.ConvertAll(x => x.Mean.ToString("F3")));
                string repeat = runs.Count > 1 ? $"{runs.Count}회 평균 {means} ms (범위 {ordered[0].Mean:F3}~{ordered[ordered.Count - 1].Mean:F3}ms); " : "1회 측정; ";
                string timing = s.CpuMean >= 0 ? $", FrameTimingManager CPU 평균 {s.CpuMean:F3}ms / GPU 평균 {s.GpuMean:F3}ms" : ", FrameTimingManager 사용 불가(CPU/GPU 분리 측정 못 함)";
                Metric.Log($"성능(배치 렌더, 그래픽 모드, {Width}x{Height} RT, 워밍업 {Warmup}프레임 뒤 {Frames}프레임) [{s.Label}]: 프레임 시간 평균 {s.Mean:F3}ms ({1000.0 / s.Mean:F1} fps) / 최대 {s.Max:F3}ms / 최소 {s.Min:F3}ms / 95% {s.P95:F3}ms / 99% {s.P99:F3}ms{timing}; " +
                           repeat +
                           $"활성 청크 {s.ActiveChunks}개(깊이별 {s.Depths}), 청크 삼각형 {s.ActiveTriangles}개, 표면 갱신(PlanetSurface.UpdateSurface) 평균 {s.SurfaceUpdateMeanMs:F4}ms / 최대 {s.SurfaceUpdateMaxMs:F3}ms, 렌더 결과 평균 밝기 {s.RenderedMeanLuma:F3}");
            }
#else
            yield break;
#endif
        }

        /// <summary>
        /// 소행성 시점 성능 (2차 7단계): 같은 방법(그래픽 모드 배치 실행, 1280x720 RT, 워밍업 뒤 300프레임)으로 소행성 위 / 소행성 가까이 / 우주 전경을 잰다.
        /// 시점마다 소행성의 시각 메시(65536 삼각형 x 5개)를 끈 대조군을 같이 재서 메시를 그리는 비용을 가른다 (기준값 비교는 위 테스트의 '지표 시점(눈높이)' 값).
        /// </summary>
        [UnityTest]
        [Timeout(300000)]
        public IEnumerator FrameTimes_OnAndAroundTheAsteroids()
        {
#if UNITY_EDITOR
            Assert.AreNotEqual(GraphicsDeviceType.Null, SystemInfo.graphicsDeviceType, "성능 값은 실제 GPU 렌더에서만 의미가 있다 (-NoGraphics 금지)");
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;

            GameManager gm = GameManager.Instance;

            GameSceneDecor.PrepareScene(gm);
            Assert.IsNotNull(gm);
            Assert.AreEqual(5, gm.Asteroids.Count);
            gm.CursorLockEnabled = false;
            gm.Waves.Running = false;
            cam = gm.MainCamera;
            Planet planet = gm.Planet;
            PlayerController player = gm.Player;
            var rig = player.GetComponent<PlayerCameraRig>();
            var hud = Object.FindFirstObjectByType<HudView>();
            yield return null;
            hud.AttachToCamera(cam);

            savedVSync = QualitySettings.vSyncCount;
            savedTargetFrameRate = Application.targetFrameRate;
            settingsSaved = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;

            rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.Create();
            cam.targetTexture = rt;
            PlanetSurface surface = planet.Surface;

            Asteroid rock = gm.Asteroids[0];
            var asteroidRenderers = new List<MeshRenderer>();
            foreach (Asteroid a in gm.Asteroids) asteroidRenderers.Add(a.GetComponentInChildren<MeshRenderer>());
            long triangles = 0;
            foreach (MeshRenderer r in asteroidRenderers) triangles += r.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3;

            // 1) 소행성 위 1인칭: 행성 방향에 수직인 점에 서서 행성을 바라본다 + 건물 4개
            Vector3 planetDir = (planet.Center - rock.Center).normalized;
            Vector3 limb = Vector3.Cross(planetDir, planet.Axis).normalized;
            player.EnterBody(rock, limb);
            player.Step(0.001f, Vector2.zero, false, Vector3.SignedAngle(player.transform.forward, planetDir, player.transform.up));
            Vector3 front = Quaternion.AngleAxis(9f / rock.Radius * Mathf.Rad2Deg, Vector3.Cross(limb, planetDir).normalized) * limb;
            Object.Instantiate(gm.Catalog.turretPrefab, rock.Center + front * rock.Radius, SphereMath.SurfaceRotation(front, Vector3.forward), rock.transform);
            Object.Instantiate(gm.Catalog.GetExtractorPrefab(3), rock.Center + (Quaternion.AngleAxis(7f / rock.Radius * Mathf.Rad2Deg, planetDir) * front) * rock.Radius, SphereMath.SurfaceRotation(front, Vector3.forward), rock.transform);
            rig.SetMode(CameraMode.FirstPerson);
            rig.SetPitch(14f);
            yield return MeasureAsteroidView("소행성 위 1인칭(행성이 지평선 위)", surface, asteroidRenderers);

            // 2) 소행성 가까이: 소행성의 햇빛 받는 쪽 지표 위 40m 에서 소행성을 내려다본다 (소행성이 화면을 채운다). 카메라는 소행성의 자식이라 소행성과 함께 움직인다.
            rig.enabled = false;
            Vector3 sunToward = -RenderSettings.sun.transform.forward;
            Transform camTransform = cam.transform;
            camTransform.SetParent(rock.transform, false);
            camTransform.localPosition = sunToward * (rock.Radius + 40f);
            camTransform.localRotation = Quaternion.LookRotation(-sunToward, Vector3.Cross(sunToward, Vector3.up).sqrMagnitude > 1e-4f ? Vector3.Cross(Vector3.Cross(sunToward, Vector3.up), sunToward) : Vector3.forward);
            cam.fieldOfView = 70f;
            yield return MeasureAsteroidView("소행성 가까이(지표 위 40m 에서 내려다봄, 소행성이 화면을 채움)", surface, asteroidRenderers);

            // 3) 우주 전경: 행성 중심에서 30000m 떨어져 행성과 소행성 궤도 2개를 한 화면에 담는다 (FOV 60)
            camTransform.SetParent(null, false);
            camTransform.position = planet.Center + new Vector3(0f, 9000f, -28500f);
            camTransform.rotation = Quaternion.LookRotation(planet.Center - camTransform.position, Vector3.up);
            cam.fieldOfView = 60f;
            yield return MeasureAsteroidView("우주 전경(행성 중심에서 약 30000m, 소행성 5개 + 행성, FOV 60)", surface, asteroidRenderers);

            Metric.Log($"소행성 시점 성능 환경: 그래픽 장치 {SystemInfo.graphicsDeviceName}, 소행성 5개의 시각 메시 합계 삼각형 {triangles}개 (소행성 하나 {triangles / 5}), RT {Width}x{Height}, 워밍업 {Warmup}프레임 뒤 {Frames}프레임 x 1회, 그림자 {QualitySettings.shadows} 거리 {QualitySettings.shadowDistance:F0}m");
#else
            yield break;
#endif
        }

        /// <summary>한 시점의 프레임 시간을 소행성 메시를 켠 채 / 끈 채 한 번씩 재서 차이를 기록한다</summary>
        IEnumerator MeasureAsteroidView(string label, PlanetSurface surface, List<MeshRenderer> asteroidRenderers)
        {
            foreach (MeshRenderer r in asteroidRenderers) r.enabled = true;
            yield return Measure(label + " [소행성 메시 켬]", surface, Warmup);
            Sample on = results[results.Count - 1];
            foreach (MeshRenderer r in asteroidRenderers) r.enabled = false;
            yield return Measure(label + " [소행성 메시 끔]", surface, RepeatWarmup);
            Sample off = results[results.Count - 1];
            foreach (MeshRenderer r in asteroidRenderers) r.enabled = true;
            Assert.Less(on.Mean, 50.0, label + ": 프레임 시간 평균 50ms 미만 (20fps 이상)");
            Metric.Log($"성능(소행성 시점, {Width}x{Height} RT, 워밍업 뒤 {Frames}프레임) [{label}]: 소행성 메시 켠 평균 {on.Mean:F3}ms ({1000.0 / on.Mean:F1} fps, 최대 {on.Max:F3}ms, 95% {on.P95:F3}ms, 렌더 밝기 {on.RenderedMeanLuma:F3}) / 끈 평균 {off.Mean:F3}ms ({1000.0 / off.Mean:F1} fps, 최대 {off.Max:F3}ms, 95% {off.P95:F3}ms) -> 소행성 메시를 그리는 비용 {on.Mean - off.Mean:F3}ms/프레임, 활성 청크 {on.ActiveChunks}개");
        }
    }
}
