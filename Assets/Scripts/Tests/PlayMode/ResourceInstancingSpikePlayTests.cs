using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using NUnit.Framework;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>자원 스트리밍 구현 전의 GPU 검증: 오브젝트 1만 개 없이 실제 URP 카메라에 기본 큐브 1만 개를 그린다.</summary>
    public class ResourceInstancingSpikePlayTests
    {
        const int InstanceCount = 10000;
        const int BatchSize = 500;
        const int WarmupFrames = 90;
        const int SampleFrames = 180;
        const int Width = 1280, Height = 720;
        const int SpikeLayer = 29;
        const string MaterialPath = "Assets/Settings/ResourceInstancingSpike.mat";

        GameObject root;
        Camera camera;
        RenderTexture target;
        Driver driver;
        PerfCounters counters;
        Camera[] previousCameras;
        bool[] previousCameraStates;
        Light[] previousLights;
        bool[] previousLightStates;
        int previousVsync, previousTargetFps;
        float previousCaptureDelta;
        bool settingsSaved;

        sealed class Run
        {
            public bool Instanced;
            public FrameStats Frame;
            public PerfCounters.Reading Gc, Draws, Batches, Triangles, Shadows;
            public double UnityDraws, UnityBatches, UnityTriangles, UnityShadows, SubmitMs;
            public long ScopeAllocations, ScopeValue;
            public int CapturedFrames, RenderedFrames, Calls;
        }

        // 범위 GC 카운터를 제출 루틴에만 켠다. Unity Mono에서 항상 0인 GetAllocatedBytesForCurrentThread는 쓰지 않는다.
        sealed class Driver : MonoBehaviour
        {
            Mesh mesh;
            Matrix4x4[] transforms;
            RenderParams parameters;
            Camera targetCamera;
            UniversalRenderPipeline.SingleCameraRequest renderRequest;
            ProfilerRecorder scopeGc;
            byte[] knownAllocation;
            public bool DrawInstances, Capture;
            public int Frames, RenderedFrames, Calls;
            public long Allocations, AllocationValue, SubmitTicks;
            public bool ScopeGcValid => scopeGc.Valid;

            public void Init(Camera cam, Material material, Mesh primitive)
            {
                mesh = primitive;
                targetCamera = cam;
                renderRequest = new UniversalRenderPipeline.SingleCameraRequest { destination = cam.targetTexture };
                RenderPipelineManager.endCameraRendering += OnCameraRendered;
                transforms = new Matrix4x4[InstanceCount];
                for (int z = 0; z < 100; z++)
                for (int x = 0; x < 100; x++)
                {
                    float height = 1.5f + ((x * 17 + z * 31) % 7) * .2f;
                    transforms[z * 100 + x] = Matrix4x4.TRS(new Vector3((x - 49.5f) * 1.2f, height * .5f, (z - 49.5f) * 1.2f), Quaternion.identity, new Vector3(.8f, height, .8f));
                }
                parameters = new RenderParams(material)
                {
                    camera = cam,
                    layer = SpikeLayer,
                    worldBounds = new Bounds(new Vector3(0, 1.5f, 0), new Vector3(122, 5, 122)),
                    shadowCastingMode = ShadowCastingMode.On,
                    receiveShadows = true,
                    lightProbeUsage = LightProbeUsage.Off,
                    reflectionProbeUsage = ReflectionProbeUsage.Off,
                };
                scopeGc = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "GC.Alloc", 1,
                    ProfilerRecorderOptions.CollectOnlyOnCurrentThread | ProfilerRecorderOptions.SumAllSamplesInFrame);
                scopeGc.Stop();
            }

            public long ValidateGcControl()
            {
                scopeGc.Reset();
                scopeGc.Start();
                knownAllocation = new byte[4096];
                scopeGc.Stop();
                GC.KeepAlive(knownAllocation);
                return scopeGc.Count == 0 ? 0 : scopeGc.GetSample(0).Count;
            }

            public void BeginCapture()
            {
                Frames = RenderedFrames = Calls = 0;
                Allocations = AllocationValue = SubmitTicks = 0;
                Capture = true;
            }

            void Update()
            {
                if (Capture) { scopeGc.Reset(); scopeGc.Start(); }
                long started = Stopwatch.GetTimestamp();
                int calls = Submit();
                long elapsed = Stopwatch.GetTimestamp() - started;
                if (Capture)
                {
                    scopeGc.Stop();
                    if (scopeGc.Count > 0)
                    {
                        ProfilerRecorderSample sample = scopeGc.GetSample(0);
                        Allocations += sample.Count;
                        AllocationValue += sample.Value;
                    }
                    SubmitTicks += elapsed;
                    Calls += calls;
                    Frames++;
                }
                // 배치 TestRunner의 빈 장면에는 자동 GameView 렌더가 없을 수 있다. 같은 실제 URP 카메라를 매 프레임 명시 렌더한다.
                RenderPipeline.SubmitRenderRequest(targetCamera, renderRequest);
            }

            void OnCameraRendered(ScriptableRenderContext context, Camera rendered)
            {
                if (Capture && rendered == targetCamera) RenderedFrames++;
            }

            public bool SupportsRequest => RenderPipeline.SupportsRenderRequest(targetCamera, renderRequest);

            int Submit()
            {
                if (!DrawInstances) return 0;
                int calls = 0;
                for (int start = 0; start < transforms.Length; start += BatchSize)
                {
                    int count = Math.Min(BatchSize, transforms.Length - start);
                    Graphics.RenderMeshInstanced(parameters, mesh, 0, transforms, count, start);
                    calls++;
                }
                return calls;
            }

            void OnDestroy()
            {
                RenderPipelineManager.endCameraRendering -= OnCameraRendered;
                if (scopeGc.Valid) scopeGc.Dispose();
            }
        }

        [TearDown]
        public void Cleanup()
        {
            counters?.Dispose();
            counters = null;
            if (root != null) Object.DestroyImmediate(root);
            if (target != null) { target.Release(); Object.DestroyImmediate(target); }
            if (previousCameras != null)
                for (int i = 0; i < previousCameras.Length; i++) if (previousCameras[i] != null) previousCameras[i].enabled = previousCameraStates[i];
            if (previousLights != null)
                for (int i = 0; i < previousLights.Length; i++) if (previousLights[i] != null) previousLights[i].enabled = previousLightStates[i];
            if (settingsSaved)
            {
                QualitySettings.vSyncCount = previousVsync;
                Application.targetFrameRate = previousTargetFps;
                Time.captureDeltaTime = previousCaptureDelta;
            }
        }

        static Material AssetMaterial()
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                Assert.IsNotNull(shader, "실제 URP Lit 셰이더가 필요하다");
                material = new Material(shader) { name = "ResourceInstancingSpike", enableInstancing = true };
                material.SetColor("_BaseColor", new Color(.12f, .75f, .22f));
                material.SetFloat("_Smoothness", .1f);
                material.SetFloat("_Metallic", 0f);
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", new Color(.015f, .07f, .02f));
                AssetDatabase.CreateAsset(material, MaterialPath);
            }
            else if (!material.enableInstancing)
            {
                material.enableInstancing = true;
                EditorUtility.SetDirty(material);
            }
            AssetDatabase.SaveAssetIfDirty(material);
            Assert.AreEqual("Universal Render Pipeline/Lit", material.shader.name);
            Assert.AreEqual(MaterialPath, AssetDatabase.GetAssetPath(material), "재질은 런타임 복사본이 아닌 인스턴싱 ON 에셋이다");
            Assert.IsTrue(material.enableInstancing);
            Assert.IsTrue(material.shader.isSupported);
            return material;
        }

        void Prepare()
        {
            Assert.AreNotEqual(GraphicsDeviceType.Null, SystemInfo.graphicsDeviceType, "GPU spike는 -NoGraphics로 실행할 수 없다");
            Assert.IsTrue(SystemInfo.supportsInstancing, "GPU 인스턴싱 지원 여부 자체가 spike의 게이트다");
            Assert.IsInstanceOf<UniversalRenderPipelineAsset>(GraphicsSettings.currentRenderPipeline);
            previousVsync = QualitySettings.vSyncCount;
            previousTargetFps = Application.targetFrameRate;
            previousCaptureDelta = Time.captureDeltaTime;
            settingsSaved = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Time.captureDeltaTime = 0f;

            previousCameras = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None);
            previousCameraStates = new bool[previousCameras.Length];
            for (int i = 0; i < previousCameras.Length; i++) { previousCameraStates[i] = previousCameras[i].enabled; previousCameras[i].enabled = false; }
            previousLights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            previousLightStates = new bool[previousLights.Length];
            for (int i = 0; i < previousLights.Length; i++) { previousLightStates[i] = previousLights[i].enabled; previousLights[i].enabled = false; }

            root = new GameObject("ResourceInstancingSpike");
            var cameraObject = new GameObject("SpikeCamera");
            cameraObject.transform.SetParent(root.transform);
            cameraObject.transform.SetPositionAndRotation(new Vector3(0, 90, -65), Quaternion.LookRotation(new Vector3(0, -90, 65), Vector3.up));
            camera = cameraObject.AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.enabled = false; // SingleCameraRequest 한 번만 실행하여 자동 경로와 중복 렌더하지 않는다.
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.cullingMask = 1 << SpikeLayer;
            camera.orthographic = true;
            camera.orthographicSize = 80f;
            camera.nearClipPlane = .1f;
            camera.farClipPlane = 300f;
            camera.allowHDR = false;
            camera.allowMSAA = false;
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = false;
            target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            target.Create();
            Assert.IsTrue(target.IsCreated());
            camera.targetTexture = target;

            var lightObject = new GameObject("SpikeDirectionalLight");
            lightObject.transform.SetParent(root.transform);
            lightObject.transform.rotation = Quaternion.Euler(55, -35, 0);
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.4f;
            light.cullingMask = 1 << SpikeLayer;
            light.shadows = LightShadows.Hard;
            light.shadowStrength = 1f;
            driver = root.AddComponent<Driver>();
            driver.Init(camera, AssetMaterial(), Prims.Cube);
            counters = new PerfCounters();
        }

        IEnumerator Measure(bool instanced, Run run)
        {
            driver.Capture = false;
            driver.DrawInstances = instanced;
            var times = new double[SampleFrames];
            GC.Collect();
            for (int i = 0; i < WarmupFrames; i++) yield return null;
            Assert.IsTrue(driver.SupportsRequest, "초기화된 URP가 실제 카메라 RenderRequest를 지원해야 한다");
            counters.Reset();
            driver.BeginCapture();
            long previous = Stopwatch.GetTimestamp();
            double draws = 0, batches = 0, triangles = 0, shadows = 0;
            for (int i = 0; i < SampleFrames; i++)
            {
                yield return null;
                long now = Stopwatch.GetTimestamp();
                times[i] = (now - previous) * 1000d / Stopwatch.Frequency;
                previous = now;
                counters.Sample();
                draws += UnityStats.drawCalls;
                batches += UnityStats.batches;
                triangles += UnityStats.triangles;
                shadows += UnityStats.shadowCasters;
            }
            driver.Capture = false;
            run.Instanced = instanced;
            run.Frame = FrameStats.From(times);
            run.Gc = counters.Read("GcBytes", SampleFrames);
            run.Draws = counters.Read("DrawCalls", SampleFrames);
            run.Batches = counters.Read("Batches", SampleFrames);
            run.Triangles = counters.Read("Triangles", SampleFrames);
            run.Shadows = counters.Read("ShadowCasters", SampleFrames);
            run.UnityDraws = draws / SampleFrames;
            run.UnityBatches = batches / SampleFrames;
            run.UnityTriangles = triangles / SampleFrames;
            run.UnityShadows = shadows / SampleFrames;
            run.ScopeAllocations = driver.Allocations;
            run.ScopeValue = driver.AllocationValue;
            run.CapturedFrames = driver.Frames;
            run.RenderedFrames = driver.RenderedFrames;
            run.Calls = driver.Calls;
            run.SubmitMs = driver.SubmitTicks * 1000d / Stopwatch.Frequency / SampleFrames;
        }

        static string ShotDirectory()
        {
            string path = Environment.GetEnvironmentVariable("METEOR_SHOT_DIR");
            if (string.IsNullOrEmpty(path)) path = Path.Combine(Application.dataPath, "..", "TestResults", "screenshots");
            Directory.CreateDirectory(path);
            return Path.GetFullPath(path);
        }

        Color32[] SaveShot(string name)
        {
            RenderTexture old = RenderTexture.active;
            var texture = new Texture2D(Width, Height, TextureFormat.RGB24, false, false);
            try
            {
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                texture.Apply();
                string path = Path.Combine(ShotDirectory(), name + ".png");
                File.WriteAllBytes(path, texture.EncodeToPNG());
                UnityEngine.Debug.Log("[SHOT] " + name + ": " + path);
                return texture.GetPixels32();
            }
            finally { RenderTexture.active = old; Object.DestroyImmediate(texture); }
        }

        static int ChangedPixels(Color32[] before, Color32[] after, int[] quadrants)
        {
            int changed = 0;
            for (int i = 0; i < before.Length; i++)
            {
                Color32 a = before[i], b = after[i];
                if (Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b) <= 24) continue;
                changed++;
                if (quadrants != null) quadrants[(i % Width < Width / 2 ? 0 : 1) + (i / Width < Height / 2 ? 0 : 2)]++;
            }
            return changed;
        }

        static void Report(Run run, int index)
        {
            Metric.Log($"GPU instancing spike {index + 1}/4 {(run.Instanced ? "ON 10000 cubes" : "OFF empty")}: {SampleFrames}frames / frame mean {run.Frame.Mean:F3}ms p95 {run.Frame.P95:F3}ms / submit {run.SubmitMs:F4}ms / GC {run.Gc.PerFrameMean:F1}B/frame / scoped GC.Alloc count {run.ScopeAllocations}, value {run.ScopeValue} / calls {run.Calls / (double)SampleFrames:F1}/frame / Profiler draw {run.Draws.PerFrameMean:F1}, batches {run.Batches.PerFrameMean:F1}, triangles {run.Triangles.PerFrameMean:F0}, shadowcasters {run.Shadows.PerFrameMean:F1} / UnityStats draw {run.UnityDraws:F1}, batches {run.UnityBatches:F1}, triangles {run.UnityTriangles:F0}, shadowcasters {run.UnityShadows:F1}");
        }

        [UnityTest]
        public IEnumerator TenThousandPrimitiveInstances_RenderPixels_WithBoundedBatchesAndNoSteadyAllocations()
        {
            Prepare();
            Assert.IsTrue(driver.ScopeGcValid, "범위 GC.Alloc recorder가 실제 존재해야 한다");
            long control = driver.ValidateGcControl();
            Assert.Greater(control, 0, "알려진4096B 할당이 잡혀야 이후 범위 할당0이 의미가 있다");
            Metric.Log($"GPU spike: {SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsDeviceType}, URP {GraphicsSettings.currentRenderPipeline.name}, material {MaterialPath}, instances {InstanceCount}, API batch {BatchSize}, known-GC-control {control} allocations; no 10000 GameObjects; explicit URP SingleCameraRequest once/frame; OFF/ON/ON/OFF, warmup {WarmupFrames}, RT {Width}x{Height}, Stopwatch wall frame time, global GC includes URP/editor/test runner.");

            bool[] modes = { false, true, true, false };
            var runs = new Run[modes.Length];
            Color32[] off = null, on = null;
            for (int i = 0; i < modes.Length; i++)
            {
                runs[i] = new Run();
                yield return Measure(modes[i], runs[i]);
                Report(runs[i], i);
                if (i == 0) off = SaveShot("p5s4_instancing_off");
                if (i == 1) on = SaveShot("p5s4_instancing_10000");
            }
            Color32[] returnedOff = SaveShot("p5s4_instancing_off_return");
            int[] quadrants = new int[4];
            int visible = ChangedPixels(off, on, quadrants);
            Assert.Greater(visible, 10000, "실제 카메라 RT에서 기본 도형의 픽셀이 보여야 한다");
            foreach (int count in quadrants) Assert.Greater(count, 1000, "소수의 첫 배치만이 아니라 화면 네 구역에 인스턴스가 보인다");
            Assert.AreEqual(0, ChangedPixels(off, returnedOff, null), "제출을 끄면 같은 RT가 원래 빈 화면으로 돌아온다");

            int expectedCalls = (InstanceCount + BatchSize - 1) / BatchSize;
            for (int i = 0; i < runs.Length; i++)
            {
                Run run = runs[i];
                Assert.AreEqual(SampleFrames, run.CapturedFrames);
                Assert.AreEqual(SampleFrames, run.RenderedFrames, "endCameraRendering으로 실제 카메라 실행을 프레임마다 확인한다");
                Assert.AreEqual(run.Instanced ? SampleFrames * expectedCalls : 0, run.Calls);
                Assert.AreEqual(0, run.ScopeAllocations, "warmup 후 실제 제출 루틴의 프레임별 관리 할당0");
                Assert.IsTrue(run.Gc.Valid);
                Assert.AreEqual(SampleFrames, run.Gc.Samples);
                Assert.IsTrue(run.Draws.Valid && run.Batches.Valid && run.Triangles.Valid && run.Shadows.Valid, "실제 렌더 카운터4종이 있어야 한다");
                if (!run.Instanced) continue;
                Assert.Greater(run.Draws.PerFrameMean, 0);
                Assert.LessOrEqual(run.Draws.PerFrameMean, 500, "패스/그림자를 포함한 실제 드로우콜 상한");
                Assert.Greater(run.Batches.PerFrameMean, 0);
                Assert.LessOrEqual(run.Batches.PerFrameMean, 500, "1만 번 개별 렌더가 아닌 GPU 배치");
                Assert.GreaterOrEqual(run.Triangles.PerFrameMean, InstanceCount * 12, "큐브1만 개의 실제 삼각형 카운터");
            }
            double offDraws = (runs[0].Draws.PerFrameMean + runs[3].Draws.PerFrameMean) * .5;
            double onDraws = (runs[1].Draws.PerFrameMean + runs[2].Draws.PerFrameMean) * .5;
            double offTriangles = (runs[0].Triangles.PerFrameMean + runs[3].Triangles.PerFrameMean) * .5;
            double onTriangles = (runs[1].Triangles.PerFrameMean + runs[2].Triangles.PerFrameMean) * .5;
            Assert.Greater(onDraws - offDraws, 0, "카운터가 ON/OFF 실제 렌더 차이를 잡는다");
            Assert.GreaterOrEqual(onTriangles - offTriangles, InstanceCount * 12);
            Metric.Log($"GPU spike PASS: visible pixels {visible}, quadrants {string.Join("/", quadrants)}, API {expectedCalls} calls/frame x <= {BatchSize} instances; renderer draw delta {onDraws - offDraws:F1}, triangle delta {onTriangles - offTriangles:F0}; scoped managed allocation0 with positive control, whole-frame editor GC OFF {(runs[0].Gc.PerFrameMean + runs[3].Gc.PerFrameMean) * .5:F1} / ON {(runs[1].Gc.PerFrameMean + runs[2].Gc.PerFrameMean) * .5:F1}B/frame.");
        }
    }
}
