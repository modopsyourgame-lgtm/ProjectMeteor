using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 7차 5단계 스크린샷 (6차 독립 검사 M6 · M7 · L2): 실제 HUD 와 지도를 렌더 대상(RenderTexture)에 그려 PNG 로 남기고, 화소로도 확인한다.
    /// (1) 지도 글자(표식 거리)의 검은 외곽선 - 외곽선을 켠 그림과 끈 그림의 어두운 화소 수를 견준다 (양성 · 음성 대조).
    /// (2) 표식이 상한(50)에 닿은 뒤 51번째를 놓으면 지도 안내 줄에 알림이 뜬다.
    /// (3) 가방이 가득 찬 채 건물을 철거하면 HUD 알림에 '바닥에 떨어졌습니다' 가 뜬다.
    /// 그림은 TestResults/shots_p7s5 (또는 METEOR_SHOT_DIR) 에 저장된다.
    /// </summary>
    public sealed class Phase7MapShotPlayTests
    {
        static readonly Vector3 Home = TestWorld.Dir(30, 20);
        TestWorld world;
        GameManager gm;
        HudView hud;
        Camera camera;
        FakeInput input;
        RenderTexture automaticTarget, target;
        IndependentShowcaseRenderProbe probe;
        GameObject probeObject, listenerObject;
        float oldScale, oldCapture;
        int oldVsync, oldFps;
        IInputSource oldInput;
        RenderTexture oldActive;

        [SetUp]
        public void SaveGlobals()
        {
            oldScale = Time.timeScale; oldCapture = Time.captureDeltaTime; oldVsync = QualitySettings.vSyncCount;
            oldFps = Application.targetFrameRate; oldInput = GameInput.Source; oldActive = RenderTexture.active;
            Time.timeScale = 0; Time.captureDeltaTime = 1f / 60; QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            bool found = false;
            foreach (AudioListener listener in Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None)) if (listener.isActiveAndEnabled) found = true;
            if (!found) listenerObject = new GameObject("Shot fixture audio listener", typeof(AudioListener));
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            ReleaseTargets();
            if (probeObject != null) Object.DestroyImmediate(probeObject);
            world?.Dispose(); world = null;
            if (listenerObject != null) Object.DestroyImmediate(listenerObject);
            RenderTexture.active = oldActive; Time.timeScale = oldScale; Time.captureDeltaTime = oldCapture;
            QualitySettings.vSyncCount = oldVsync; Application.targetFrameRate = oldFps; GameInput.Source = oldInput;
            yield break;
        }

        IEnumerator Setup(int width, int height, bool openMap)
        {
            world = TestWorld.Create(c => { foreach (MeteorConfig meteor in c.meteors) meteor.fallSpeed = 0; }, withPlayer: true, asteroids: true, withHeadquarters: true);
            gm = world.Gm; gm.Planet.RotationSpeedDeg = 0;
            if (listenerObject != null) listenerObject.transform.SetParent(gm.transform, false);
            input = new FakeInput(); GameInput.Source = input; gm.CursorLockEnabled = false; gm.CursorControl = new FakeCursor();
            camera = world.CreateCamera();
            var go = new GameObject("Shot HUD"); world.Track(go); hud = go.AddComponent<HudView>();
            yield return null; yield return null;
            Assert.IsNotNull(gm.MapUi.View);
            SetTargets(width, height);
            if (openMap) gm.MapUi.Open();
            yield return null; yield return null;
            if (openMap) Assert.IsTrue(gm.MapUi.IsOpen);
        }

        void SetTargets(int width, int height)
        {
            ReleaseTargets();
            automaticTarget = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            automaticTarget.Create(); target.Create(); camera.targetTexture = automaticTarget; camera.enabled = true; hud.AttachToCamera(camera);
            if (probeObject == null) { probeObject = new GameObject("Shot capture probe"); probe = probeObject.AddComponent<IndependentShowcaseRenderProbe>(); }
            probe.Camera = camera; probe.Destination = target;
        }

        void ReleaseTargets()
        {
            if (probe != null) { probe.Destination = null; probe.Camera = null; }
            if (camera != null) camera.targetTexture = null;
            if (RenderTexture.active == target || RenderTexture.active == automaticTarget) RenderTexture.active = null;
            if (target != null) { target.Release(); Object.DestroyImmediate(target); target = null; }
            if (automaticTarget != null) { automaticTarget.Release(); Object.DestroyImmediate(automaticTarget); automaticTarget = null; }
        }

        Vector2 ViewPoint(float dx, float dy)
        {
            RectTransform rect = gm.MapUi.View.ViewportRect;
            Vector2 center = RectTransformUtility.WorldToScreenPoint(hud.Canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : hud.Canvas.worldCamera, rect.TransformPoint(rect.rect.center));
            return center + new Vector2(dx, dy);
        }

        /// <summary>The map shows a small light sphere: only points with a body under the pointer can take a marker. Scan a coarse grid (step 30 px) over the sphere and keep the points that pick, leftmost first, so the labels (they extend to the right of the icon) stay over the light sphere.</summary>
        List<Vector2> PickablePoints(int wanted)
        {
            var result = new List<Vector2>();
            for (int dx = -90; dx <= 90 && result.Count < wanted; dx += 30)
                for (int dy = -90; dy <= 90 && result.Count < wanted; dy += 30)
                {
                    Vector2 point = ViewPoint(dx, dy);
                    if (gm.MapUi.View.TryPick(point, out _, out _)) result.Add(point);
                }
            return result;
        }

        Rect PixelRect(RectTransform rect)
        {
            var corners = new Vector3[4]; rect.GetWorldCorners(corners);
            RectTransform canvas = (RectTransform)hud.Canvas.transform;
            Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity), max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = canvas.InverseTransformPoint(corners[i]);
                Vector2 q = new Vector2(p.x - canvas.rect.xMin, p.y - canvas.rect.yMin);   // canvas units from the bottom-left
                min = Vector2.Min(min, q); max = Vector2.Max(max, q);
            }
            float sx = target.width / canvas.rect.width, sy = target.height / canvas.rect.height;
            return new Rect(min.x * sx, min.y * sy, (max.x - min.x) * sx, (max.y - min.y) * sy);
        }

        Texture2D Capture()
        {
            RenderTexture prior = RenderTexture.active;
            var texture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false, false);
            try { RenderTexture.active = target; texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); texture.Apply(); return texture; }
            finally { RenderTexture.active = prior; }
        }

        void Save(Texture2D texture, string name)
        {
            string directory = Environment.GetEnvironmentVariable("METEOR_SHOT_DIR");
            if (string.IsNullOrEmpty(directory)) directory = Path.Combine(Application.dataPath, "../TestResults/shots_p7s5");
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, name + ".png");
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Metric.Log("[SHOT] " + name + ": " + Path.GetFullPath(path));
        }

        static int DarkPixels(Texture2D texture, Rect region)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt(region.xMin)), y0 = Mathf.Max(0, Mathf.FloorToInt(region.yMin));
            int w = Mathf.Min(texture.width - x0, Mathf.CeilToInt(region.width)), h = Mathf.Min(texture.height - y0, Mathf.CeilToInt(region.height));
            if (w <= 0 || h <= 0) return 0;
            int dark = 0;
            // The outline is a 1 px black ring at 90% alpha, softened by the glyph's anti-aliasing: it shows up as pixels clearly darker than both the light sphere and the cyan glyph
            // (Rec.601 luminance < 110), not as pure black. Without the outline almost no pixel in the glyph area is that dark.
            foreach (Color32 p in SubPixels(texture, x0, y0, w, h)) if (0.299f * p.r + 0.587f * p.g + 0.114f * p.b < 110f) dark++;
            return dark;
        }

        static Color32[] SubPixels(Texture2D texture, int x, int y, int w, int h)
        {
            Color[] block = texture.GetPixels(x, y, w, h);
            var result = new Color32[block.Length];
            for (int i = 0; i < block.Length; i++) result[i] = block[i];
            return result;
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator MapDistanceLabels_HaveABlackOutline_InTheRenderedPixels_AtTwoResolutions()
        {
            foreach (Vector2Int resolution in new[] { new Vector2Int(1280, 720), new Vector2Int(1920, 1080) })
            {
                if (world != null) { ReleaseTargets(); world.Dispose(); world = null; }
                yield return Setup(resolution.x, resolution.y, true);
                List<Vector2> spots = PickablePoints(5);
                Assert.GreaterOrEqual(spots.Count, 5, "the map sphere has room for five markers");
                foreach (Vector2 spot in spots) Assert.IsTrue(gm.MapUi.AddAt(spot));
                yield return null; yield return null;

                // the label of the first marker: an outlined text over the light model background
                RectTransform icon = gm.MapUi.View.MarkerIcon(gm.MapMarkers.Entries[0].Id);
                Assert.IsNotNull(icon);
                RectTransform label = (RectTransform)icon.Find("Distance");
                Text text = label.GetComponent<Text>(); Outline outline = label.GetComponent<Outline>();
                Assert.IsNotNull(outline);
                Rect rect = PixelRect(label);
                // only the glyph area (the label rect is much wider than its text): left-aligned text of preferredWidth x preferredHeight, 3 px of room for the outline
                float scale = target.width / ((RectTransform)hud.Canvas.transform).rect.width;
                rect = new Rect(rect.xMin - 3, rect.center.y - text.preferredHeight * scale * .5f - 3, text.preferredWidth * scale + 6, text.preferredHeight * scale + 6);

                Texture2D withOutline = Capture();
                int darkWith = DarkPixels(withOutline, rect);
                Save(withOutline, "p7s5_map_labels_" + resolution.x + "x" + resolution.y);

                outline.enabled = false;
                yield return null; yield return null;
                Texture2D without = Capture();
                int darkWithout = DarkPixels(without, rect);
                Save(without, "p7s5_map_labels_no_outline_negative_control_" + resolution.x + "x" + resolution.y);
                outline.enabled = true;

                Metric.Log("[P7LABEL] " + resolution.x + "x" + resolution.y + " text='" + text.text + "' labelRect=" + rect + " darkPixelsWithOutline=" + darkWith + " withoutOutline=" + darkWithout);
                Assert.Greater(darkWith, darkWithout + 15, "the outline adds clearly dark pixels around the label (negative control: outline disabled)");
                Object.DestroyImmediate(withOutline); Object.DestroyImmediate(without);
            }
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator TheFiftyFirstMarker_ShowsTheDeletionNoticeOnTheMapHelpLine_Screenshot()
        {
            yield return Setup(1920, 1080, true);
            List<Vector2> spots = PickablePoints(25);
            Assert.GreaterOrEqual(spots.Count, 10, "the map sphere has room for scattered markers");
            for (int i = 0; i < 50; i++) Assert.IsTrue(gm.MapUi.AddAt(spots[i % spots.Count]));
            yield return null; yield return null;
            Texture2D before = Capture(); Save(before, "p7s5_map_50_markers_help_line"); Object.DestroyImmediate(before);
            Assert.IsTrue(gm.MapUi.AddAt(spots[0]));
            yield return null; yield return null;
            StringAssert.Contains("#1", gm.MapUi.View.NoticeContent);
            Texture2D after = Capture(); Save(after, "p7s5_map_51st_marker_notice"); Object.DestroyImmediate(after);
            Metric.Log("[P7NOTICE] map notice: " + gm.MapUi.View.NoticeContent);
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator ADemolitionRefundThatFellOnTheGround_ShowsTheHudNotice_Screenshot()
        {
            yield return Setup(1920, 1080, false);
            Building turret = world.SpawnTurret(Home);
            while (gm.Inventory.TryAdd(ItemId.Wood, 500)) { }
            while (gm.Inventory.TryAdd(ItemId.Wood, 1)) { }
            Assert.IsTrue(gm.Buildings.TryDemolish(turret, out string message));
            StringAssert.Contains("바닥에 떨어졌습니다", message);
            yield return null; yield return null;
            Texture2D shot = Capture(); Save(shot, "p7s5_refund_floor_notice"); Object.DestroyImmediate(shot);
            Metric.Log("[P7NOTICE] demolish notice: " + message);
        }
    }
}
