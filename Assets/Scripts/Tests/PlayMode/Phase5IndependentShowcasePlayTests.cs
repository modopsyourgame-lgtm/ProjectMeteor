using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    // Test-only explicit URP rendering after ResourceField's LateUpdate submissions.
    // The camera remains enabled so the real ScreenSpaceCamera Canvas participates.
    [DefaultExecutionOrder(130)]
    public sealed class IndependentShowcaseRenderProbe : MonoBehaviour
    {
        public Camera Camera;
        public RenderTexture Destination;
        public int RenderCount { get; private set; }
        UniversalRenderPipeline.SingleCameraRequest request;
        void LateUpdate()
        {
            if (Camera == null || !Camera.enabled || Destination == null) return;
            Canvas.ForceUpdateCanvases();
            if (request == null) request = new UniversalRenderPipeline.SingleCameraRequest();
            request.destination = Destination;
            RenderPipeline.SubmitRenderRequest(Camera, request);
            RenderCount++;
        }
    }

    /// <summary>Controlled actual-scene harvest/HUD screenshots, independent of navigation and combat. Not a thirty-minute game-flow test.</summary>
    public sealed class Phase5IndependentShowcasePlayTests
    {
        const int Width = 1920, Height = 1080;
        GameManager gm;
        HudView hud;
        Camera camera;
        PlayerCameraRig rig;
        PlayerController player;
        GatheringController gathering;
        FakeInput input;
        ResourceNode tree;
        ResourceHandle handle;
        GameObject probeObject;
        IndependentShowcaseRenderProbe probe;
        RenderTexture target, automaticTarget, oldTarget, oldActive;
        IInputSource oldInput;
        int oldVsync, oldFps, oldMultiplier;
        float oldCapture, oldSpin, oldPlaneDistance;
        bool settingsSaved, cameraSaved, viewSaved, inputSaved;
        bool oldCameraEnabled, oldPlayerEnabled, oldRigEnabled, oldCursorLock, oldCanvasEnabled;
        RenderMode oldCanvasMode;
        Camera oldCanvasCamera;
        Color32[] lastShot, lastControlShot;

        static string OutputDirectory
        {
            get
            {
                string path = Environment.GetEnvironmentVariable("METEOR_SHOT_DIR");
                if (string.IsNullOrEmpty(path)) path = Path.Combine(Application.dataPath, "..", "TestResults", "screenshots", "phase5_independent");
                Directory.CreateDirectory(path);
                return path;
            }
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (input != null) { input.FireHeld = false; input.NumberPressed = 0; }
            if (probeObject != null) Object.DestroyImmediate(probeObject);
            if (hud != null && hud.Canvas != null && cameraSaved)
            {
                hud.Canvas.enabled = oldCanvasEnabled;
                hud.Canvas.renderMode = oldCanvasMode;
                hud.Canvas.worldCamera = oldCanvasCamera;
                hud.Canvas.planeDistance = oldPlaneDistance;
            }
            if (camera != null && cameraSaved) { camera.targetTexture = oldTarget; camera.enabled = oldCameraEnabled; }
            RenderTexture.active = oldActive;
            if (target != null) { target.Release(); Object.DestroyImmediate(target); }
            if (automaticTarget != null) { automaticTarget.Release(); Object.DestroyImmediate(automaticTarget); }
            if (viewSaved)
            {
                if (player != null) player.enabled = oldPlayerEnabled;
                if (rig != null) rig.enabled = oldRigEnabled;
                if (gm != null)
                {
                    if (gm.Planet != null) gm.Planet.RotationSpeedDeg = oldSpin;
                    gm.CursorLockEnabled = oldCursorLock;
                    if (gm.Sim != null) gm.Sim.SetMultiplierIndex(oldMultiplier);
                }
            }
            if (settingsSaved)
            {
                QualitySettings.vSyncCount = oldVsync;
                Application.targetFrameRate = oldFps;
                Time.captureDeltaTime = oldCapture;
            }
            if (inputSaved) GameInput.Source = oldInput;
            yield return GameSceneDecor.UnloadGameScene();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator CaptureActualGatherHoldRewardAndImpactSpeedHud_WithoutNavigationOrFreeFunds()
        {
#if UNITY_EDITOR
            Assert.AreNotEqual(GraphicsDeviceType.Null, SystemInfo.graphicsDeviceType);
            oldVsync = QualitySettings.vSyncCount; oldFps = Application.targetFrameRate; oldCapture = Time.captureDeltaTime;
            oldActive = RenderTexture.active; settingsSaved = true;
            oldInput = GameInput.Source; inputSaved = true;
            input = new FakeInput(); GameInput.Source = input;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; Time.captureDeltaTime = 1f / 60;
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null; yield return null;
            gm = GameManager.Instance;
            GameSceneDecor.StopCombat(gm);
            Assert.IsNotNull(gm); Assert.IsNotNull(gm.Headquarters); Assert.IsTrue(gm.Headquarters.IsAlive);
            Assert.IsNotNull(gm.Resources); Assert.IsTrue(gm.Resources.isActiveAndEnabled);
            Assert.IsTrue(gm.Config.resources.enabled);
            Assert.IsTrue(gm.Waves.Running, "the actual default wave clock remains running");
            Assert.AreEqual(1, Building.All.Count, "keep the actual HQ; do not decorate a funded base");
            Assert.AreEqual(0, Object.FindObjectsByType<SurfaceMover>(FindObjectsSortMode.None).Length);
            player = gm.Player; camera = gm.MainCamera;
            Assert.IsNotNull(player); Assert.IsNotNull(camera);
            rig = player.GetComponent<PlayerCameraRig>(); gathering = player.GetComponent<GatheringController>();
            Assert.IsNotNull(gathering); Assert.IsTrue(gathering.enabled);
            hud = Object.FindFirstObjectByType<HudView>(); Assert.IsNotNull(hud);
            oldSpin = gm.Planet.RotationSpeedDeg; oldCursorLock = gm.CursorLockEnabled;
            oldPlayerEnabled = player.enabled; oldRigEnabled = rig.enabled; oldMultiplier = gm.Sim.MultiplierIndex; viewSaved = true;
            gm.Planet.RotationSpeedDeg = 0; gm.CursorLockEnabled = false;
            player.enabled = false; rig.enabled = false; // fixed composition, not an automated walk to the resource
            player.GetComponent<BuildController>().CloseMenu();
            oldTarget = camera.targetTexture; oldCameraEnabled = camera.enabled;
            oldCanvasMode = hud.Canvas.renderMode; oldCanvasCamera = hud.Canvas.worldCamera;
            oldPlaneDistance = hud.Canvas.planeDistance; oldCanvasEnabled = hud.Canvas.enabled; cameraSaved = true;
            target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            automaticTarget = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            target.Create(); automaticTarget.Create();
            // Automatic rendering must not overwrite the explicit instanced frame we read back.
            camera.targetTexture = automaticTarget; camera.enabled = true;
            hud.AttachToCamera(camera);
            probeObject = new GameObject("Independent actual-scene screenshot renderer");
            probe = probeObject.AddComponent<IndependentShowcaseRenderProbe>(); probe.Camera = camera;
            probe.Destination = target;

            var cells = new List<ChunkId>(); var nodes = new List<ResourceNode>(); var candidates = new List<ResourceNode>();
            Vector3 origin = gm.Planet.transform.InverseTransformPoint(gm.Headquarters.transform.position).normalized;
            ResourceMath.CellsInCap(origin, 200.0 / gm.Planet.Radius, gm.Config.resources.cellDepth, cells);
            foreach (ChunkId cell in cells)
            {
                gm.Resources.GetNodes(gm.Planet, cell, nodes);
                foreach (ResourceNode node in nodes)
                    if (node.Kind == ResourceKind.Wood) candidates.Add(node);
            }
            Assert.Greater(candidates.Count, 0, "the real seed must supply an uncleared tree outside the default start clearing");
            Aim(candidates[0], 0);
            for (int frame = 0; frame < 220; frame++) yield return null;
            Assert.Greater(gm.Resources.LoadedNodeCount, 0);
            Assert.Greater(gm.Resources.VisibleInstanceCount, 0);
            Assert.Greater(gm.Resources.DrawCallsLastFrame, 0);
            bool found = false;
            for (int i = 0; i < candidates.Count && i < 32 && !found; i++)
            for (int heading = 0; heading < 4 && !found; heading++)
            {
                Aim(candidates[i], heading * 90);
                if (gm.Resources.TryPick(rig.AimRay, gm.Config.resources.gatherRange, out ResourceHit pick)
                    && pick.Handle.Id == candidates[i].Id && pick.Node.Kind == ResourceKind.Wood)
                { tree = candidates[i]; handle = pick.Handle; found = true; }
            }
            Assert.IsTrue(found, "positive setup: the actual picking ray must hit the actual tree");
            yield return null; yield return null;
            Assert.IsTrue(gm.Resources.TryPick(rig.AimRay, gm.Config.resources.gatherRange, out ResourceHit aimed));
            Assert.AreEqual(handle, aimed.Handle);
            Assert.IsTrue(gm.Resources.IsAvailable(handle));
            Assert.AreEqual(1920, target.width); Assert.AreEqual(1080, target.height);
            Assert.IsTrue(camera.enabled); Assert.AreEqual(RenderMode.ScreenSpaceCamera, hud.Canvas.renderMode);

            ResourceCost before = gm.Wallet.Balance;
            int collected = gm.Stats.ResourcesCollected;
            input.NumberPressed = 2;
            yield return null;
            input.NumberPressed = 0;
            Assert.AreEqual(HeldTool.Gather, gathering.Tool, "the actual digit input selected the tool");
            input.FireHeld = true;
            for (int frame = 0; frame < 120 && gathering.Progress < .4f; frame++) yield return null;
            Assert.IsTrue(gathering.Holding); Assert.That(gathering.Progress, Is.GreaterThan(0).And.LessThan(1));
            Assert.AreEqual("나무", gathering.TargetName);
            hud.RefreshNow();
            Assert.IsTrue(hud.HoldBar.Visible);
            StringAssert.Contains("채집", hud.HoldBar.Label); StringAssert.Contains("나무", hud.HoldBar.Label);
            Assert.AreEqual(before, gm.Wallet.Balance);
            Assert.IsNotNull(gathering.ToolVisual); Assert.IsTrue(gathering.ToolVisual.activeInHierarchy);
            yield return VerifiedShot("p5s8_gather_in_progress", true, false);
            Assert.IsTrue(gathering.Holding); Assert.Less(gathering.Progress, 1, "the hold screenshot must precede completion");
            Color32[] holdPixels = lastShot;
            Rect crown = CrownPixels();
            int crownBefore = CountGreen(lastControlShot, crown);
            Rect toolPixels = ToolPixels();
            int toolWarm = CountWarm(holdPixels, toolPixels);
            Metric.Log("Independent crown before harvest: CanvasOFF green=" + crownBefore + ", ROI=" + crown
                + "; actual HUD-on tool warm=" + toolWarm + ", tool ROI=" + toolPixels);
            Assert.Greater(crownBefore, 100, "the actual selected tree crown is visible in the saved image");
            Assert.IsTrue(gathering.ToolVisual.GetComponentInChildren<Renderer>(true).isVisible);
            Assert.Greater(toolWarm, 5, "the actual held primitive has visible pixels");

            for (int frame = 0; frame < 120 && gm.Wallet.Balance == before; frame++) yield return null;
            Assert.AreEqual(20, gm.Config.resources.treeYield, "default scene yield, no modified economy settings");
            Assert.AreEqual(before + new ResourceCost(20, 0), gm.Wallet.Balance);
            Assert.AreEqual(collected + 20, gm.Stats.ResourcesCollected);
            Assert.IsFalse(gm.Resources.IsAvailable(handle)); Assert.IsFalse(gathering.Holding);
            Assert.IsTrue(gm.ToastVisible); StringAssert.Contains("채집 +나무 20", gm.ToastText);
            input.FireHeld = false;
            yield return VerifiedShot("p5s8_gather_completed", false, true);
            Assert.AreEqual(before + new ResourceCost(20, 0), gm.Wallet.Balance, "one real harvest, without free funds");
            int crownAfter = CountGreen(lastControlShot, crown);
            Metric.Log("Independent crown after harvest: CanvasOFF green=" + crownAfter + ", before=" + crownBefore + ", same ROI=" + crown);
            Assert.Less(crownAfter, crownBefore - 100, "the harvested tree is also removed from the actual rendered crown region");

            int x4 = Array.IndexOf(gm.Config.devTools.timeMultipliers, 4);
            Assert.GreaterOrEqual(x4, 0); Assert.IsTrue(gm.Sim.SetMultiplierIndex(x4));
            yield return null; yield return null;
            hud.RefreshNow();
            Assert.AreEqual(4, gm.Sim.Multiplier);
            StringAssert.Contains("<b>x4", hud.WaveContent);
            StringAssert.Contains("운석 착탄까지", hud.WaveContent);
            StringAssert.DoesNotContain("착탄까지 -", hud.WaveContent);
            Assert.AreEqual(2, hud.WaveContent.Split('\n').Length);
            Assert.IsTrue(gm.Waves.Running);
            yield return VerifiedShot("p5s8_impact_eta_x4", false, false);
            Assert.AreEqual(0, gm.Waves.WaveNumber, "default first wave is still pending; no combat fixture was staged");
            Assert.IsTrue(gm.Headquarters.IsAlive); Assert.IsTrue(gm.Resources.isActiveAndEnabled);
            Assert.AreEqual(0, Object.FindObjectsByType<SurfaceMover>(FindObjectsSortMode.None).Length);
            Metric.Log("Independent screenshot fixture: actual Game scene/HQ/resources retained, controlled player/camera and spin0, 1920x1080; FakeInput2+FireHeld selected a real tree and paid20W once. Actual wave ETA+x4, Canvas ON/OFF pixel controls; no funded base, enemy, navigation or thirty-minute-flow claim.");
#else
            yield break;
#endif
        }

        void Aim(ResourceNode node, float degrees)
        {
            Planet planet = gm.Planet;
            Vector3 up = node.LocalDirection;
            Vector3 tangent = Vector3.ProjectOnPlane(Vector3.forward, up).normalized;
            if (tangent.sqrMagnitude < .5f) tangent = Vector3.ProjectOnPlane(Vector3.right, up).normalized;
            tangent = Quaternion.AngleAxis(degrees, up) * tangent;
            Vector3 near = Quaternion.AngleAxis(3.5f / planet.Radius * Mathf.Rad2Deg, Vector3.Cross(up, tangent).normalized) * up;
            CrownGeometry(node, out Bounds crownBounds, out Matrix4x4 crownMatrix);
            // Frame the real crown below the upper HUD instead of cropping its shaded centre.
            Vector3 point = crownMatrix.MultiplyPoint3x4(crownBounds.center);
            player.EnterBody(planet, near, 0, point - planet.transform.TransformPoint(near * planet.Radius));
            Vector3 head = player.transform.position + player.Up * gm.Config.player.eyeHeight;
            Vector3 delta = point - head;
            float pitch = Mathf.Atan2(Vector3.Dot(delta, player.Up), Vector3.ProjectOnPlane(delta, player.Up).magnitude) * Mathf.Rad2Deg;
            rig.SetMode(CameraMode.FirstPerson); rig.SetPitch(pitch); rig.Place(1);
        }

        IEnumerator VerifiedShot(string name, bool hold, bool reward)
        {
            hud.Canvas.enabled = true;
            yield return null; yield return null; // verified VisualSmoke timing; no WaitForEndOfFrame in batch mode
            Assert.IsTrue(camera.enabled); Assert.Greater(probe.RenderCount, 0);
            if (hold) { Assert.IsTrue(hud.HoldBar.Visible); Assert.That(gathering.Progress, Is.GreaterThan(0).And.LessThan(1)); }
            if (reward) StringAssert.Contains("채집 +나무 20", hud.Canvas.transform.Find("Toast/ToastText").GetComponent<Text>().text);
            Color32[] shown = SaveAndRead(name);
            hud.Canvas.enabled = false;
            yield return null; yield return null;
            Color32[] hidden = SaveAndRead(name + "_canvas_off_control");
            hud.Canvas.enabled = true;
            yield return null; yield return null;
            Rect resources = new Rect(24, Height - 148, 460, 124);
            Rect waves = new Rect(Width - 454, Height - 116, 430, 92);
            int resourceChanges = Different(shown, hidden, resources), waveChanges = Different(shown, hidden, waves);
            Assert.Greater(resourceChanges, 150, "saved PNG includes actual resource Canvas pixels");
            Assert.Greater(waveChanges, 100, "saved PNG includes actual wave/ETA Canvas pixels");
            if (hold)
            {
                Rect bar = new Rect(Width * .5f - 40, Height * .5f - 44, 80, 8);
                Assert.Greater(Different(shown, hidden, bar), 20, "actual middle-progress hold bar is rendered, not only a text/property assertion");
            }
            if (reward) Assert.Greater(Different(shown, hidden, new Rect(Width * .5f - 450, 200, 900, 44)), 100, "actual harvest toast is rendered");
            lastShot = shown;
            lastControlShot = hidden;
            Metric.Log("Independent Canvas pixel proof " + name + ": resources=" + resourceChanges + ", wave=" + waveChanges + ", explicit renders=" + probe.RenderCount);
        }

        Color32[] SaveAndRead(string name)
        {
            string path = Path.Combine(OutputDirectory, name + ".png");
            RenderTexture previous = RenderTexture.active;
            var texture = new Texture2D(Width, Height, TextureFormat.RGB24, false, false);
            try
            {
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0); texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG());
                Assert.IsTrue(texture.LoadImage(File.ReadAllBytes(path)), "the saved artifact decodes as a PNG");
                Assert.AreEqual(Width, texture.width); Assert.AreEqual(Height, texture.height);
                Color32[] pixels = texture.GetPixels32();
                int visible = 0; long brightness = 0;
                foreach (Color32 pixel in pixels) { if (Math.Max(pixel.r, Math.Max(pixel.g, pixel.b)) > 60) visible++; brightness += pixel.r + pixel.g + pixel.b; }
                Assert.Greater(visible, 1000, "saved image is not blank");
                Assert.Less(brightness / (double)(pixels.Length * 3), 245, "saved image is not a white render failure");
                Debug.Log("[SHOT] " + name + ": " + path + " (actual1920x1080, visiblepixels " + visible + ")");
                return pixels;
            }
            finally { RenderTexture.active = previous; Object.DestroyImmediate(texture); }
        }

        Rect CrownPixels()
        {
            CrownGeometry(tree, out Bounds bounds, out Matrix4x4 matrix);
            Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 local = bounds.center + Vector3.Scale(bounds.extents, new Vector3(
                    (corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1));
                Vector3 viewport = camera.WorldToViewportPoint(matrix.MultiplyPoint3x4(local));
                Assert.Greater(viewport.z, 0, "the complete actual crown bounds are in front of the camera");
                Vector2 pixel = new Vector2(viewport.x * Width, viewport.y * Height);
                min = Vector2.Min(min, pixel); max = Vector2.Max(max, pixel);
            }
            Rect rect = Rect.MinMaxRect(Mathf.Floor(min.x), Mathf.Floor(min.y), Mathf.Ceil(max.x), Mathf.Ceil(max.y));
            Assert.GreaterOrEqual(rect.xMin, 0); Assert.LessOrEqual(rect.xMax, Width);
            Assert.GreaterOrEqual(rect.yMin, 0); Assert.LessOrEqual(rect.yMax, Height);
            Vector3 centre = matrix.MultiplyPoint3x4(bounds.center);
            Metric.Log("Independent full crown projection: node Scale=" + tree.Scale + ", mesh bounds=" + bounds
                + ", world centre=" + centre + ", viewport centre=" + camera.WorldToViewportPoint(centre) + ", full ROI=" + rect);
            return rect;
        }

        void CrownGeometry(ResourceNode node, out Bounds bounds, out Matrix4x4 matrix)
        {
            GameObject prefab = gm.Catalog.treePrefab;
            Assert.IsNotNull(prefab);
            Transform crown = prefab.transform.Find("Crown");
            Assert.IsNotNull(crown);
            MeshFilter filter = crown.GetComponent<MeshFilter>();
            Assert.IsNotNull(filter); Assert.IsNotNull(filter.sharedMesh);
            bounds = filter.sharedMesh.bounds;
            var defaults = new ResourceConfig();
            Quaternion rotation = SphereMath.SurfaceRotation(node.LocalDirection, Vector3.forward) * Quaternion.Euler(0, node.Yaw, 0);
            Matrix4x4 nodeMatrix = gm.Planet.transform.localToWorldMatrix * Matrix4x4.TRS(
                node.LocalDirection * gm.Planet.Radius, rotation,
                new Vector3(node.Radius / defaults.treeRadius, node.Height / defaults.treeHeight, node.Radius / defaults.treeRadius) * node.Scale);
            matrix = nodeMatrix * prefab.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
        }

        Rect ToolPixels()
        {
            Renderer renderer = gathering.ToolVisual.GetComponentInChildren<Renderer>(true);
            Vector3 viewport = camera.WorldToViewportPoint(renderer.bounds.center);
            Assert.Greater(viewport.z, 0);
            return new Rect(viewport.x * Width - 80, viewport.y * Height - 80, 160, 160);
        }

        static int Different(Color32[] a, Color32[] b, Rect rect)
        {
            int count = 0;
            for (int y = Mathf.Max(0, (int)rect.yMin); y < Mathf.Min(Height, (int)rect.yMax); y++)
            for (int x = Mathf.Max(0, (int)rect.xMin); x < Mathf.Min(Width, (int)rect.xMax); x++)
            { int i = y * Width + x; if (Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b) > 35) count++; }
            return count;
        }
        static int CountGreen(Color32[] pixels, Rect rect) => CountColor(pixels, rect, false);
        static int CountWarm(Color32[] pixels, Rect rect) => CountColor(pixels, rect, true);
        static int CountColor(Color32[] pixels, Rect rect, bool warm)
        {
            int count = 0;
            for (int y = Mathf.Max(0, (int)rect.yMin); y < Mathf.Min(Height, (int)rect.yMax); y++)
            for (int x = Mathf.Max(0, (int)rect.xMin); x < Mathf.Min(Width, (int)rect.xMax); x++)
            {
                Color32 c = pixels[y * Width + x];
                if (warm ? c.r > 55 && c.r > c.b * 1.2f && c.g > c.b * 1.15f : c.g > 35 && c.g > c.r * 1.12f && c.g > c.b * 1.12f) count++;
            }
            return count;
        }
    }
}
