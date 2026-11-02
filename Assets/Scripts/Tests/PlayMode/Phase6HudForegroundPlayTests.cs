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
    // 6차 7단계: in a Camera Space HUD capture the actual first-person pistol (0.6m in front of the camera)
    // must never cover the hotbar's nine slots or the bottom prompt. Thresholds are fixed before the first run:
    // gun pixel = B/D RGB abs-sum > 30, opaque HUD pixel = HUD-only black/white renders identical in its 3x3
    // neighborhood, mismatch = A/C RGB abs-sum > 6. Translucent glyph/panel pixels with alpha >= .5 over the gun use the
    // linear composite K + (W - K) * B with a 6 sRGB-unit channel tolerance. The default runtime HUD stays Screen Space Overlay.
    public sealed class Phase6HudForegroundPlayTests
    {
        static readonly Vector2Int[] Resolutions = { new Vector2Int(1280, 720), new Vector2Int(1920, 1080),
            new Vector2Int(2560, 1440), new Vector2Int(2560, 1080), new Vector2Int(3440, 1440) };
        const int GunThreshold = 30, MismatchThreshold = 6, IsolatedLayer = 31;
        const double CompositeTolerance = 6;
        GameManager gm;
        HudView hud;
        Camera camera;
        FakeInput input;
        IInputSource oldInput;
        RenderTexture automaticTarget, target, oldActive;
        GameObject probeObject;
        IndependentShowcaseRenderProbe probe;
        MapShowcaseModelControl pistolControl;
        float oldScale, oldCapture;
        int oldVsync, oldFps;

        [SetUp]
        public void SaveGlobals()
        {
            oldScale = Time.timeScale; oldCapture = Time.captureDeltaTime; oldVsync = QualitySettings.vSyncCount;
            oldFps = Application.targetFrameRate; oldInput = GameInput.Source; oldActive = RenderTexture.active;
            Time.timeScale = 0; Time.captureDeltaTime = 1f / 60; QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            try
            {
                ReleaseTargets();
                if (probeObject != null) Object.DestroyImmediate(probeObject);
                yield return GameSceneDecor.UnloadGameScene();
            }
            finally
            {
                RenderTexture.active = oldActive; Time.timeScale = oldScale; Time.captureDeltaTime = oldCapture;
                QualitySettings.vSyncCount = oldVsync; Application.targetFrameRate = oldFps; GameInput.Source = oldInput;
            }
        }

        [Test]
        public void SharedForegroundMaterial_IsTheDefaultUiShaderWithAlwaysDepthTest()
        {
            Material material = UiKit.Foreground;
            Assert.IsNotNull(material);
            Assert.AreSame(material, UiKit.Foreground, "one shared material, created once");
            Assert.AreSame(Canvas.GetDefaultCanvasMaterial().shader, material.shader, "the original UI shader keeps blend, stencil, clip and font support");
            Assert.AreEqual((int)CompareFunction.Always, material.GetInt("unity_GUIZTestMode"));
            Assert.AreEqual(Canvas.GetDefaultCanvasMaterial().renderQueue, material.renderQueue, "the Transparent queue is unchanged");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator ActualPistol_NeverCoversTheHotbarOrPrompt_AtFiveResolutions_WithOldMaterialNegativeControl()
        {
#if UNITY_EDITOR
            Assert.AreNotEqual(GraphicsDeviceType.Null, SystemInfo.graphicsDeviceType);
            input = new FakeInput(); GameInput.Source = input;
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null; yield return null;
            gm = GameManager.Instance; Assert.IsNotNull(gm.Headquarters); GameSceneDecor.StopCombat(gm);
            GameInput.Source = input; gm.CursorLockEnabled = false; gm.Planet.RotationSpeedDeg = 0;
            camera = gm.MainCamera; hud = Object.FindFirstObjectByType<HudView>();
            PlayerCameraRig rig = gm.Player.GetComponent<PlayerCameraRig>();
            gm.Player.enabled = false; rig.enabled = false;
            Assert.IsFalse(gm.Dev.FlightEnabled); Assert.IsFalse(gm.Dev.InfiniteResourcesEnabled);
            for (int i = 0; i < 100; i++) yield return null;
            Assert.AreEqual(RenderMode.ScreenSpaceOverlay, hud.Canvas.renderMode, "the normal game HUD is drawn after every camera");
            Assert.AreEqual(10, hud.Canvas.sortingOrder);

            // Normal inventory moves put the actual opaque pistol/tool icons into slots 8 and 9, under the held pistol.
            Assert.IsTrue(gm.Inventory.TryMoveOrMergeOrSwap(new SlotRef(InventoryArea.Hotbar, 0), new SlotRef(InventoryArea.Hotbar, 7)));
            Assert.IsTrue(gm.Inventory.TryMoveOrMergeOrSwap(new SlotRef(InventoryArea.Hotbar, 1), new SlotRef(InventoryArea.Hotbar, 8)));
            Assert.IsTrue(gm.InventoryUi.SelectHotbar(7));
            for (int i = 0; i < 4; i++) yield return null;
            GatheringController gathering = gm.Player.GetComponent<GatheringController>();
            Assert.AreEqual(HeldTool.Pistol, gathering.Tool);
            Assert.AreEqual(GatheringController.PistolHint, hud.PromptContent);
            Transform pistol = rig.Avatar.Pistol;
            Renderer[] pistolRenderers = pistol.GetComponentsInChildren<Renderer>(true);
            Assert.Greater(pistolRenderers.Length, 0);
            foreach (Renderer renderer in pistolRenderers) Assert.IsTrue(renderer.enabled, "positive control: the held pistol renders");
            Matrix4x4 pistolPose = camera.transform.worldToLocalMatrix * pistol.localToWorldMatrix;
            Text prompt = FindPrompt();
            var slots = new RectTransform[9];
            for (int i = 0; i < slots.Length; i++) slots[i] = gm.InventoryUi.View.SlotAt(new SlotRef(InventoryArea.Hotbar, i)).Rect;

            UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
            bool oldPost = data.renderPostProcessing;
            int oldMask = camera.cullingMask; CameraClearFlags oldClear = camera.clearFlags; Color oldBackground = camera.backgroundColor;
            foreach (Renderer renderer in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                Assert.AreNotEqual(IsolatedLayer, renderer.gameObject.layer, "the HUD-only control layer is otherwise unused");
            List<KeyValuePair<GameObject, int>> hudLayers = null;
            Graphic[] graphics = hud.Canvas.GetComponentsInChildren<Graphic>(true);
            int foregroundGraphics = 0;
            foreach (Graphic graphic in graphics) if (graphic.material == UiKit.Foreground) foregroundGraphics++;
            Assert.AreEqual(graphics.Length, foregroundGraphics, "every HUD Graphic uses the shared foreground material");
            try
            {
                foreach (Vector2Int resolution in Resolutions)
                {
                    int w = resolution.x, h = resolution.y;
                    SetTargets(w, h);
                    // GatheringController re-enables the held pistol every frame (LateUpdate order 10). This control
                    // hides only its renderers after that and before the explicit capture (order 130).
                    if (pistolControl == null) pistolControl = probeObject.AddComponent<MapShowcaseModelControl>();
                    pistolControl.Models = pistolRenderers;
                    yield return null; yield return null;
                    Assert.Greater(probe.RenderCount, 0);
                    ReadAndSave("p6s7_hud_" + w + "x" + h);
                    data.renderPostProcessing = false; yield return null; yield return null;
                    Color32[] a = ReadPixels();
                    HidePistol(pistolRenderers, true); yield return null; yield return null;
                    foreach (Renderer renderer in pistolRenderers) Assert.IsFalse(renderer.enabled, "the gun-off control really hides the pistol");
                    Color32[] c = ReadPixels();
                    hud.Canvas.enabled = false; yield return null; yield return null;
                    Color32[] d = ReadPixels();
                    HidePistol(pistolRenderers, false); yield return null; yield return null;
                    Color32[] b = ReadPixels();
                    hud.Canvas.enabled = true;
                    // HUD-only renders over black and white: identical pixels are fully opaque HUD.
                    hudLayers = SetLayers(hud.Canvas.transform, IsolatedLayer);
                    camera.cullingMask = 1 << IsolatedLayer; camera.clearFlags = CameraClearFlags.SolidColor;
                    camera.backgroundColor = Color.black; yield return null; yield return null;
                    Color32[] black = ReadPixels();
                    camera.backgroundColor = Color.white; yield return null; yield return null;
                    Color32[] white = ReadPixels();
                    camera.cullingMask = oldMask; camera.clearFlags = oldClear; camera.backgroundColor = oldBackground;
                    RestoreLayers(hudLayers); hudLayers = null;

                    bool[] region = new bool[w * h];
                    foreach (RectTransform slot in slots) Mark(region, slot, w, h);
                    Mark(region, prompt.rectTransform, w, h);
                    bool[] opaque = Opaque(black, white, w, h);
                    int gunInHud = 0, opaqueOverGun = 0, opaquePixels = 0, mismatches = 0;
                    for (int i = 0; i < region.Length; i++)
                    {
                        if (!region[i]) continue;
                        bool gun = Sum(b[i], d[i]) > GunThreshold;
                        if (gun) gunInHud++;
                        if (!opaque[i]) continue;
                        opaquePixels++;
                        if (gun) opaqueOverGun++;
                        if (Sum(a[i], c[i]) > MismatchThreshold) mismatches++;
                    }
                    Debug.Log("[METRIC] P6S7 HUD masks " + w + "x" + h + ": gunInHud=" + gunInHud + ", opaqueHud=" + opaquePixels
                        + ", opaqueOverGun=" + opaqueOverGun + ", mismatches=" + mismatches);
                    // Fixture guard from geometry: both moved item icons are opaque sprites, so their fully covered
                    // pixels minus the 3x3 erosion (floor(size)-3 per axis) must be in the mask.
                    int iconOpaque = 0, iconBound = 0;
                    foreach (int slotIndex in new[] { 7, 8 })
                    {
                        RectTransform icon = gm.InventoryUi.View.SlotAt(new SlotRef(InventoryArea.Hotbar, slotIndex)).Icon.rectTransform;
                        bool[] iconRegion = new bool[w * h]; Mark(iconRegion, icon, w, h);
                        Vector2 size = ScreenSize(icon);
                        iconBound += Mathf.Max(0, Mathf.FloorToInt(size.x) - 3) * Mathf.Max(0, Mathf.FloorToInt(size.y) - 3);
                        for (int i = 0; i < iconRegion.Length; i++) if (iconRegion[i] && opaque[i]) iconOpaque++;
                    }
                    Assert.Greater(iconBound, 0);
                    Assert.GreaterOrEqual(iconOpaque, iconBound, "the actual opaque item icons in slots 8/9 are found by the HUD-only black/white mask");
                    Assert.Greater(opaqueOverGun, 0, "positive control: the held pistol lies behind opaque hotbar/prompt pixels at " + resolution);
                    Assert.AreEqual(0, mismatches, "opaque hotbar/prompt pixels are unchanged by the pistol at " + resolution);

                    // Translucent/anti-aliased prompt glyphs: in linear color the HUD over black (K) and white (W) gives
                    // premultiplied color K and (1-alpha) W-K, so a HUD drawn over the gun frame B must equal K+(W-K)B.
                    bool[] promptRegion = new bool[w * h]; Mark(promptRegion, prompt.rectTransform, w, h);
                    var compositePixels = new List<int>();
                    int promptOverGun = 0, compositeMismatches = 0;
                    for (int i = 0; i < region.Length; i++)
                    {
                        if (!region[i] || Sum(b[i], d[i]) <= GunThreshold || Alpha(black[i], white[i]) < .5) continue;
                        compositePixels.Add(i);
                        if (promptRegion[i]) promptOverGun++;
                        if (CompositeError(a[i], black[i], white[i], b[i]) > CompositeTolerance) compositeMismatches++;
                    }
                    Debug.Log("[METRIC] P6S7 HUD composite " + w + "x" + h + ": hudOverGun(alpha>=.5)=" + compositePixels.Count
                        + ", promptOverGun=" + promptOverGun + ", compositeMismatches=" + compositeMismatches);
                    Assert.Greater(promptOverGun, 0, "positive control: the held pistol lies behind the actual prompt glyphs at " + resolution);
                    Assert.AreEqual(0, compositeMismatches, "the hotbar and prompt are composited over the pistol at " + resolution);

                    // Negative control: the same Graphics with the original default material reproduce the depth occlusion.
                    var saved = new Material[graphics.Length];
                    for (int i = 0; i < graphics.Length; i++) { saved[i] = graphics[i].material; graphics[i].material = null; }
                    yield return null; yield return null;
                    Color32[] old = ReadPixels();
                    int oldCovered = 0;
                    for (int i = 0; i < region.Length; i++)
                        if (region[i] && opaque[i] && Sum(b[i], d[i]) > GunThreshold && Sum(old[i], c[i]) > MismatchThreshold) oldCovered++;
                    int oldPromptCovered = 0;
                    foreach (int i in compositePixels)
                        if (promptRegion[i] && CompositeError(old[i], black[i], white[i], b[i]) > CompositeTolerance) oldPromptCovered++;
                    data.renderPostProcessing = oldPost; yield return null; yield return null;
                    ReadAndSave("p6s7_hud_" + w + "x" + h + "_old_material");
                    for (int i = 0; i < graphics.Length; i++) graphics[i].material = saved[i];
                    data.renderPostProcessing = false; yield return null; yield return null;
                    int restored = Different(a, ReadPixels());
                    data.renderPostProcessing = oldPost;
                    Debug.Log("[METRIC] P6S7 HUD foreground " + w + "x" + h + ": gunInHud=" + gunInHud + ", opaqueHud=" + opaquePixels
                        + ", opaqueOverGun=" + opaqueOverGun + ", mismatches=" + mismatches + ", oldMaterialCovered=" + oldCovered
                        + ", promptOverGun=" + promptOverGun + ", compositeMismatches=" + compositeMismatches + ", oldPromptCovered=" + oldPromptCovered
                        + ", restoreDiff=" + restored + ", renders=" + probe.RenderCount);
                    Assert.Greater(oldCovered, 0, "the old material really let the pistol cover the hotbar/prompt at " + resolution);
                    Assert.Greater(oldPromptCovered, 0, "the old material really let the pistol cover the prompt glyphs at " + resolution);
                    Assert.AreEqual(0, restored, "restoring the foreground material returns the identical frame");
                }
            }
            finally
            {
                data.renderPostProcessing = oldPost;
                camera.cullingMask = oldMask; camera.clearFlags = oldClear; camera.backgroundColor = oldBackground;
                if (hudLayers != null) RestoreLayers(hudLayers);
                hud.Canvas.enabled = true; HidePistol(pistolRenderers, false);
            }
            Matrix4x4 after = camera.transform.worldToLocalMatrix * pistol.localToWorldMatrix;
            for (int i = 0; i < 16; i++) Assert.AreEqual(pistolPose[i], after[i], 1e-6f, "the pistol pose and scale are unchanged");
#else
            Assert.Fail("Actual scene capture requires the Unity Editor test runner."); yield break;
#endif
        }

        Text FindPrompt()
        {
            foreach (Text text in hud.Canvas.GetComponentsInChildren<Text>(true))
                if (text.transform.parent != null && text.transform.parent.name == "Prompt") return text;
            Assert.Fail("actual prompt Text not found"); return null;
        }
        static List<KeyValuePair<GameObject, int>> SetLayers(Transform root, int layer)
        {
            var saved = new List<KeyValuePair<GameObject, int>>();
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) { saved.Add(new KeyValuePair<GameObject, int>(t.gameObject, t.gameObject.layer)); t.gameObject.layer = layer; }
            return saved;
        }
        static void RestoreLayers(List<KeyValuePair<GameObject, int>> saved)
        {
            foreach (KeyValuePair<GameObject, int> pair in saved) if (pair.Key != null) pair.Key.layer = pair.Value;
        }
        void HidePistol(Renderer[] renderers, bool hidden)
        {
            if (pistolControl != null) pistolControl.Hidden = hidden;
            // Showing again is left to the actual GatheringController refresh of the selected pistol.
            if (hidden) foreach (Renderer renderer in renderers) if (renderer != null) renderer.enabled = false;
        }
        void SetTargets(int width, int height)
        {
            ReleaseTargets();
            automaticTarget = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            automaticTarget.Create(); target.Create(); camera.targetTexture = automaticTarget; camera.enabled = true; hud.AttachToCamera(camera);
            if (probeObject == null) { probeObject = new GameObject("HUD foreground capture probe"); probe = probeObject.AddComponent<IndependentShowcaseRenderProbe>(); }
            probe.Camera = camera; probe.Destination = target;
            Canvas.ForceUpdateCanvases();
        }
        void ReleaseTargets()
        {
            if (probe != null) { probe.Destination = null; probe.Camera = null; }
            if (camera != null && camera.targetTexture != null) camera.targetTexture = null;
            if (automaticTarget != null) { automaticTarget.Release(); Object.DestroyImmediate(automaticTarget); automaticTarget = null; }
            if (target != null) { target.Release(); Object.DestroyImmediate(target); target = null; }
        }
        // Screen pixels with y=0 at the bottom row, matching ReadPixels/GetPixels32.
        void Mark(bool[] region, RectTransform rect, int width, int height)
        {
            var corners = new Vector3[4]; rect.GetWorldCorners(corners);
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
            foreach (Vector3 corner in corners)
            {
                Vector2 p = RectTransformUtility.WorldToScreenPoint(camera, corner);
                min = Vector2.Min(min, p); max = Vector2.Max(max, p);
            }
            for (int y = Mathf.Max(0, Mathf.FloorToInt(min.y)); y < Mathf.Min(height, Mathf.CeilToInt(max.y)); y++)
                for (int x = Mathf.Max(0, Mathf.FloorToInt(min.x)); x < Mathf.Min(width, Mathf.CeilToInt(max.x)); x++)
                    region[y * width + x] = true;
        }
        Vector2 ScreenSize(RectTransform rect)
        {
            var corners = new Vector3[4]; rect.GetWorldCorners(corners);
            Vector2 a = RectTransformUtility.WorldToScreenPoint(camera, corners[0]), c = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
            return new Vector2(Mathf.Abs(c.x - a.x), Mathf.Abs(c.y - a.y));
        }
        static bool[] Opaque(Color32[] black, Color32[] white, int width, int height)
        {
            var same = new bool[black.Length];
            for (int i = 0; i < same.Length; i++) same[i] = Sum(black[i], white[i]) == 0;
            var result = new bool[black.Length];
            for (int y = 1; y < height - 1; y++)
                for (int x = 1; x < width - 1; x++)
                {
                    bool all = true;
                    for (int dy = -1; dy <= 1 && all; dy++) for (int dx = -1; dx <= 1 && all; dx++) all = same[(y + dy) * width + x + dx];
                    result[y * width + x] = all;
                }
            return result;
        }
        static int Sum(Color32 a, Color32 b) => Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b);
        static double Linear(byte value)
        {
            double c = value / 255.0;
            return c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);
        }
        static double Encoded(double linear)
        {
            linear = Math.Max(0, Math.Min(1, linear));
            return 255 * (linear <= .0031308 ? linear * 12.92 : 1.055 * Math.Pow(linear, 1 / 2.4) - .055);
        }
        static double Alpha(Color32 black, Color32 white) =>
            1 - ((Linear(white.r) - Linear(black.r)) + (Linear(white.g) - Linear(black.g)) + (Linear(white.b) - Linear(black.b))) / 3;
        // Largest channel difference in 8-bit sRGB units between the shown pixel and K + (W - K) * B.
        static double CompositeError(Color32 shown, Color32 black, Color32 white, Color32 behind)
        {
            double Channel(byte s, byte k, byte wv, byte bv) =>
                Math.Abs(s - Encoded(Linear(k) + (Linear(wv) - Linear(k)) * Linear(bv)));
            return Math.Max(Channel(shown.r, black.r, white.r, behind.r),
                Math.Max(Channel(shown.g, black.g, white.g, behind.g), Channel(shown.b, black.b, white.b, behind.b)));
        }
        static int Different(Color32[] a, Color32[] b)
        {
            int count = 0; for (int i = 0; i < a.Length; i++) if (Sum(a[i], b[i]) > 0) count++; return count;
        }
        Color32[] ReadPixels()
        {
            RenderTexture prior = RenderTexture.active; var texture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false, false);
            try { RenderTexture.active = target; texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); texture.Apply(); return texture.GetPixels32(); }
            finally { RenderTexture.active = prior; Object.DestroyImmediate(texture); }
        }
        void ReadAndSave(string name)
        {
            string directory = Environment.GetEnvironmentVariable("METEOR_SHOT_DIR");
            if (string.IsNullOrEmpty(directory)) directory = Path.Combine(Application.dataPath, "../TestResults/shots_p6s7");
            Directory.CreateDirectory(directory); string path = Path.Combine(directory, name + ".png");
            RenderTexture prior = RenderTexture.active; var texture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false, false);
            try
            {
                RenderTexture.active = target; texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG());
                Assert.IsTrue(texture.LoadImage(File.ReadAllBytes(path))); Assert.AreEqual(target.width, texture.width); Assert.AreEqual(target.height, texture.height);
                int visible = 0; foreach (Color32 p in texture.GetPixels32()) if (Math.Max(p.r, Math.Max(p.g, p.b)) > 60) visible++;
                Assert.Greater(visible, 1000, "saved PNG is not blank");
                Debug.Log("[SHOT] " + name + ": " + path);
            }
            finally { RenderTexture.active = prior; Object.DestroyImmediate(texture); }
        }
    }
}
