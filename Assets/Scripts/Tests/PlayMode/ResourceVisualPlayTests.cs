using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    // A batch runner does not guarantee an automatic Game-view repaint. Render the actual
    // scene once, after ResourceField submitted its instances, through the supported URP API.
    [DefaultExecutionOrder(120)]
    public sealed class ResourceSceneRenderProbe : MonoBehaviour
    {
        public Camera Camera;
        UniversalRenderPipeline.SingleCameraRequest request;
        void LateUpdate()
        {
            if (Camera == null || Camera.targetTexture == null) return;
            if (request == null) request = new UniversalRenderPipeline.SingleCameraRequest();
            request.destination = Camera.targetTexture;
            RenderPipeline.SubmitRenderRequest(Camera, request);
        }
    }

    public sealed class ResourceVisualPlayTests
    {
        const int Frames = 180;
        GameManager gm;
        Camera camera;
        RenderTexture target;
        GameObject probe;
        PerfCounters counters;
        int oldVsync, oldFps;
        bool saved;

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            counters?.Dispose(); counters = null;
            if (probe != null) Object.DestroyImmediate(probe);
            if (camera != null) camera.targetTexture = null;
            if (target != null) { target.Release(); Object.DestroyImmediate(target); }
            if (saved) { QualitySettings.vSyncCount = oldVsync; Application.targetFrameRate = oldFps; }
            yield return GameSceneDecor.UnloadGameScene();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator DefaultScene_ForestAndOre_RenderWithNoPerNodeObjects_AndReportPairedFrameCosts()
        {
            Assert.AreNotEqual(GraphicsDeviceType.Null, SystemInfo.graphicsDeviceType);
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            gm = GameManager.Instance;
            GameSceneDecor.StopCombat(gm);
            Assert.IsNotNull(gm);
            Assert.IsNotNull(gm.Resources, "actual scene enables resources; no legacy PrepareScene opt-out");
            Assert.IsTrue(gm.Resources.enabled);
            gm.CursorLockEnabled = false;
            gm.Waves.Running = false;
            gm.Planet.RotationSpeedDeg = 0;
            var player = gm.Player;
            Assert.IsNotNull(player);
            var rig = player.GetComponent<PlayerCameraRig>();
            rig.enabled = false;
            camera = gm.MainCamera;
            camera.enabled = false;
            Vector3 up = player.transform.up, forward = player.transform.forward;
            Vector3 forestDir = PerfGeometry.Offset(gm.Planet, up, 110, forward);
            Vector3 lookAt = gm.Planet.Center + forestDir * (gm.Planet.Radius + 2);
            camera.transform.SetPositionAndRotation(gm.Planet.Center + up * (gm.Planet.Radius + 70), Quaternion.LookRotation(lookAt - (gm.Planet.Center + up * (gm.Planet.Radius + 70)), up));
            camera.fieldOfView = 65;
            target = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            target.Create(); camera.targetTexture = target;
            probe = new GameObject("ResourceSceneRenderProbe");
            probe.AddComponent<ResourceSceneRenderProbe>().Camera = camera;
            var hud = Object.FindFirstObjectByType<HudView>();
            Assert.IsNotNull(hud); hud.AttachToCamera(camera);
            oldVsync = QualitySettings.vSyncCount; oldFps = Application.targetFrameRate; saved = true;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            counters = new PerfCounters();
            int originalManagerChildren = gm.transform.childCount;
            int originalManagerColliders = gm.GetComponentsInChildren<Collider>(true).Length;
            // Strict two-cell startup budget remains active; settle through real frames.
            for (int i = 0; i < 220; i++) yield return null;
            Assert.Greater(gm.Resources.LoadedCellCount, 100);
            Assert.Greater(gm.Resources.LoadedNodeCount, 1000);
            Assert.Greater(gm.Resources.VisibleInstanceCount, 100);
            Assert.Greater(gm.Resources.DrawCallsLastFrame, 0);
            Assert.Less(gm.Resources.DrawCallsLastFrame, 100);
            // ResourceField is a component of GM, whose existing children include FX and asteroids.
            Assert.AreEqual(originalManagerColliders, gm.GetComponentsInChildren<Collider>(true).Length, "resource streaming adds no colliders to the existing manager hierarchy");
            Assert.AreEqual(originalManagerChildren, gm.transform.childCount, "resource streaming adds no per-node objects to the manager hierarchy");
            Assert.AreEqual(0, gm.Catalog.treePrefab.GetComponentsInChildren<Collider>(true).Length);
            Assert.AreEqual(0, gm.Catalog.orePrefab.GetComponentsInChildren<Collider>(true).Length);
            Color32[] forest = SaveShot("p5s4_forest_and_ore");
            gm.Resources.enabled = false;
            for (int i = 0; i < 3; i++) yield return null;
            Color32[] empty = SaveShot("p5s4_same_scene_without_resources");
            int green = 0, changed = 0;
            for (int i = 0; i < forest.Length; i++)
            {
                Color32 a = forest[i], b = empty[i];
                bool aGreen = a.g > a.r * 1.15f && a.g > a.b * 1.08f && a.g > 30;
                bool bGreen = b.g > b.r * 1.15f && b.g > b.b * 1.08f && b.g > 30;
                if (aGreen && !bGreen) green++;
                if (Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b) > 25) changed++;
            }
            Assert.Greater(green, 500, "new green crown pixels compared with identical HUD/terrain without resources");
            Assert.Greater(changed, 1000, "actual resource rasterization, not CPU submission counters alone");
            gm.Resources.enabled = true;
            for (int i = 0; i < 3; i++) yield return null;
            Metric.Log($"Resource actual scene: loaded {gm.Resources.LoadedCellCount} cells/{gm.Resources.LoadedNodeCount} nodes; visible {gm.Resources.VisibleInstanceCount}, submit {gm.Resources.DrawCallsLastFrame} calls, added green pixels {green}, changed pixels {changed}, no resource GameObjects/Colliders; {SystemInfo.graphicsDeviceName}, RT1280x720, explicit URP once/frame after resource submission.");

            bool[] modes = { false, true, true, false };
            double[] meanGc = new double[4], meanFrames = new double[4];
            for (int run = 0; run < modes.Length; run++)
            {
                gm.Resources.enabled = modes[run];
                for (int w = 0; w < 60; w++) yield return null;
                counters.Reset();
                var times = new double[Frames];
                double streamMs = 0, maxStream = 0;
                for (int f = 0; f < Frames; f++)
                {
                    yield return null;
                    times[f] = Time.unscaledDeltaTime * 1000;
                    counters.Sample();
                    if (modes[run]) { streamMs += gm.Resources.LastStreamingMs; maxStream = Math.Max(maxStream, gm.Resources.LastStreamingMs); }
                }
                FrameStats frame = FrameStats.From(times);
                PerfCounters.Reading gc = counters.Read("GcBytes", Frames);
                PerfCounters.Reading draws = counters.Read("DrawCalls", Frames);
                PerfCounters.Reading batches = counters.Read("Batches", Frames);
                PerfCounters.Reading tris = counters.Read("Triangles", Frames);
                PerfCounters.Reading shadows = counters.Read("ShadowCasters", Frames);
                Assert.IsTrue(gc.Valid && draws.Valid && batches.Valid && tris.Valid && shadows.Valid);
                meanGc[run] = gc.PerFrameMean; meanFrames[run] = frame.Mean;
                Metric.Log($"Resource ABBA run{run + 1} field{modes[run]}: frame mean {frame.Mean:F3}ms p95 {frame.P95:F3}ms, GC {gc.PerFrameMean:F1}B/frame, draw {draws.PerFrameMean:F1}, batches {batches.PerFrameMean:F1}, tris {tris.PerFrameMean:F0}, shadows {shadows.PerFrameMean:F1}, stream mean {streamMs / Frames:F4}ms max {maxStream:F3}ms; fixed player/camera, planet spin0, asteroid orbits running.");
            }
            double offGc = (meanGc[0] + meanGc[3]) * .5, onGc = (meanGc[1] + meanGc[2]) * .5;
            Metric.Log($"Resource paired frame delta {(meanFrames[1] + meanFrames[2] - meanFrames[0] - meanFrames[3]) * .5:F3}ms; whole-frame GC OFF {offGc:F1}, ON {onGc:F1}B/frame. Whole-frame includes URP, editor and test runner, not a claim of resource-only allocation.");
            gm.Resources.enabled = true;
#else
            yield break;
#endif
        }

        Color32[] SaveShot(string name)
        {
            string directory = Environment.GetEnvironmentVariable("METEOR_SHOT_DIR");
            if (string.IsNullOrEmpty(directory)) directory = Path.Combine(Application.dataPath, "..", "TestResults", "screenshots");
            Directory.CreateDirectory(directory);
            string path = Path.GetFullPath(Path.Combine(directory, name + ".png"));
            RenderTexture previous = RenderTexture.active;
            var texture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG());
                Metric.Log("[SHOT] " + path);
                return texture.GetPixels32();
            }
            finally { RenderTexture.active = previous; Object.DestroyImmediate(texture); }
        }
    }
}
