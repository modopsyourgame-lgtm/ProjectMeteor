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
    /// 9차 2단계 샌드박스 패널 스크린샷: 실제 HUD 위에 패널을 세 탭 모두 렌더 대상(RenderTexture)에 그려 PNG 로 남기고(TestResults/shots_p9s2 또는 METEOR_SHOT_DIR),
    /// 화소와 글자 상자로 확인한다 - (1) 패널 영역에 밝은 화소(글자 · 버튼)가 있고 닫으면 크게 줄어든다(양성 · 음성 대조),
    /// (2) 화면에 보이는 모든 글자가 자기 상자(가로 넘침 없음 · 줄바꿈 글자는 세로 넘침 없음)와 패널 창 안에 들어간다, (3) 창이 화면 밖으로 나가지 않는다(여러 해상도).
    /// </summary>
    public sealed class Phase9SandboxShotPlayTests
    {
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

        IEnumerator Setup(int width, int height)
        {
            world = TestWorld.Create(c => c.planet.rotationSpeedDeg = 0, withPlayer: true, withHeadquarters: true);
            gm = world.Gm;
            if (listenerObject != null) listenerObject.transform.SetParent(gm.transform, false);
            input = new FakeInput(); GameInput.Source = input; gm.CursorLockEnabled = false; gm.CursorControl = new FakeCursor();
            camera = world.CreateCamera();
            var go = new GameObject("Shot HUD"); world.Track(go); hud = go.AddComponent<HudView>();
            yield return null; yield return null;
            SetTargets(width, height);
            Assert.IsTrue(gm.SandboxUi.Open());
            gm.SandboxUi.AttachToCamera(camera);
            yield return null; yield return null;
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

        Texture2D Capture()
        {
            RenderTexture prior = RenderTexture.active;
            var texture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false, false);
            try { RenderTexture.active = target; texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); texture.Apply(); return texture; }
            finally { RenderTexture.active = prior; }
        }

        static void Save(Texture2D texture, string name)
        {
            string directory = Environment.GetEnvironmentVariable("METEOR_SHOT_DIR");
            if (string.IsNullOrEmpty(directory)) directory = Path.Combine(Application.dataPath, "../TestResults/shots_p9s2");
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, name + ".png");
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Metric.Log("[SHOT] " + name + ": " + Path.GetFullPath(path));
        }

        // 창의 화소 영역(왼쪽 아래 기준). 카메라 공간 캔버스라 카메라로 화면 좌표를 얻는다.
        Rect WindowPixels()
        {
            var corners = new Vector3[4]; gm.SandboxUi.WindowRect.GetWorldCorners(corners);
            Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity), max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            for (int i = 0; i < 4; i++) { Vector3 p = camera.WorldToScreenPoint(corners[i]); min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
            return new Rect(min.x, min.y, max.x - min.x, max.y - min.y);
        }

        static int BrightPixels(Texture2D texture, Rect region)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt(region.xMin)), y0 = Mathf.Max(0, Mathf.FloorToInt(region.yMin));
            int w = Mathf.Min(texture.width - x0, Mathf.CeilToInt(region.width)), h = Mathf.Min(texture.height - y0, Mathf.CeilToInt(region.height));
            if (w <= 0 || h <= 0) return 0;
            int bright = 0;
            foreach (Color32 p in Sub(texture, x0, y0, w, h)) if (0.299f * p.r + 0.587f * p.g + 0.114f * p.b > 150f) bright++;
            return bright;
        }

        // 패널 창 바탕색(거의 검은 남색)에 가까운 화소의 비율. 열려 있으면 창 영역 대부분이고 닫히면 하늘 · 땅 색이라 거의 없다 (밝은 화소는 하늘도 많아 구분이 안 된다)
        static float NavyFraction(Texture2D texture, Rect region)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt(region.xMin)), y0 = Mathf.Max(0, Mathf.FloorToInt(region.yMin));
            int w = Mathf.Min(texture.width - x0, Mathf.CeilToInt(region.width)), h = Mathf.Min(texture.height - y0, Mathf.CeilToInt(region.height));
            if (w <= 0 || h <= 0) return 0f;
            int navy = 0, total = 0;
            foreach (Color32 p in Sub(texture, x0, y0, w, h)) { total++; if (p.r < 30 && p.g < 40 && p.b < 55) navy++; }
            return navy / (float)total;
        }

        static Color32[] Sub(Texture2D texture, int x, int y, int w, int h)
        {
            Color[] block = texture.GetPixels(x, y, w, h);
            var result = new Color32[block.Length];
            for (int i = 0; i < block.Length; i++) result[i] = block[i];
            return result;
        }

        // 보이는 모든 글자가 자기 상자 안에 들어가는가
        void AssertTextFits(string context)
        {
            foreach (Text text in gm.SandboxUi.Canvas.GetComponentsInChildren<Text>(false))
            {
                RectTransform rect = text.rectTransform;
                string label = context + " / '" + text.text.Replace('\n', ' ') + "' (" + text.gameObject.name + ")";
                if (text.horizontalOverflow == HorizontalWrapMode.Overflow)
                    Assert.LessOrEqual(text.preferredWidth, rect.rect.width + 1f, "글자가 상자 가로를 넘는다: " + label);
                else
                    Assert.LessOrEqual(text.preferredHeight, rect.rect.height + 1f, "줄바꿈 글자가 상자 세로를 넘는다: " + label);
                // 상자가 창 밖으로 나가지 않는다
                var corners = new Vector3[4]; rect.GetWorldCorners(corners);
                var window = new Vector3[4]; gm.SandboxUi.WindowRect.GetWorldCorners(window);
                Assert.GreaterOrEqual(corners[0].x, window[0].x - .01f, "상자가 창 왼쪽 밖: " + label);
                Assert.LessOrEqual(corners[2].x, window[2].x + .01f, "상자가 창 오른쪽 밖: " + label);
                Assert.GreaterOrEqual(corners[0].y, window[0].y - .01f, "상자가 창 아래 밖: " + label);
                Assert.LessOrEqual(corners[2].y, window[2].y + .01f, "상자가 창 위 밖: " + label);
            }
        }

        // 겹침 검사: 버튼 · 입력 칸 · (버튼이나 칸 안이 아닌) 글자 상자끼리 서로 2 캔버스 단위보다 많이 겹치지 않는다. 글자가 각자 상자 안에 있어도 상자끼리 겹치면 화면에서 글자가 포개진다.
        void AssertNoOverlap(string context)
        {
            var items = new List<KeyValuePair<string, Rect>>();
            var canvasRect = (RectTransform)gm.SandboxUi.Canvas.transform;
            void Add(RectTransform rt, string name)
            {
                var c = new Vector3[4]; rt.GetWorldCorners(c);
                Vector3 a = canvasRect.InverseTransformPoint(c[0]), b = canvasRect.InverseTransformPoint(c[2]);
                items.Add(new KeyValuePair<string, Rect>(name, Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y))));
            }
            foreach (Button button in gm.SandboxUi.Canvas.GetComponentsInChildren<Button>(false)) Add((RectTransform)button.transform, "버튼 " + button.name);
            foreach (SandboxField field in gm.SandboxUi.Canvas.GetComponentsInChildren<SandboxField>(false)) Add((RectTransform)field.transform, "입력칸 " + field.name);
            foreach (Text text in gm.SandboxUi.Canvas.GetComponentsInChildren<Text>(false))
                if (text.GetComponentInParent<Button>() == null && text.GetComponentInParent<SandboxField>() == null) Add(text.rectTransform, "글자 '" + text.text.Replace('\n', ' ') + "'");
            for (int i = 0; i < items.Count; i++)
                for (int j = i + 1; j < items.Count; j++)
                {
                    Rect a = items[i].Value, b = items[j].Value;
                    float w = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin), h = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
                    Assert.IsFalse(w > 2f && h > 2f, context + ": 겹친다 " + items[i].Key + " 와 " + items[j].Key + " (" + w.ToString("F1") + " x " + h.ToString("F1") + ")");
                }
        }

        [UnityTest]
        public IEnumerator EveryTab_DrawsInsideTheWindow_AndTheTextFitsItsBoxes_At1920x1080()
        {
            yield return Setup(1920, 1080);
            SandboxPanel panel = gm.SandboxUi;
            string[] names = { "general", "enemy", "meteor" };
            for (int tab = 0; tab < 3; tab++)
            {
                panel.ShowTab(tab);
                if (tab == 1) panel.CountField.SetValue("3");
                yield return null; yield return null;
                Texture2D shot = Capture();
                Save(shot, "sandbox_" + names[tab] + "_1920x1080");
                Rect window = WindowPixels();
                Assert.GreaterOrEqual(window.xMin, 0f); Assert.LessOrEqual(window.xMax, 1920.5f); Assert.GreaterOrEqual(window.yMin, 0f); Assert.LessOrEqual(window.yMax, 1080.5f);
                int bright = BrightPixels(shot, window);
                Assert.Greater(bright, 4000, names[tab] + " 탭의 창 영역에 글자 · 버튼 화소가 있다 (양성 대조): " + bright);
                AssertTextFits(names[tab]);
                AssertNoOverlap(names[tab]);
                Object.DestroyImmediate(shot);
            }
            // 음성 대조: 닫으면 같은 영역의 밝은 화소가 크게 줄어든다
            panel.Close();
            yield return null; yield return null;
            Texture2D closed = Capture();
            Save(closed, "sandbox_closed_1920x1080");
            float after = NavyFraction(closed, WindowPixels());
            Object.DestroyImmediate(closed);
            panel.Open(); panel.AttachToCamera(camera); panel.ShowTab(0);
            yield return null; yield return null;
            Texture2D reopened = Capture();
            float before = NavyFraction(reopened, WindowPixels());
            Object.DestroyImmediate(reopened);
            Assert.Greater(before, .5f, "열려 있으면 창 영역의 절반 넘게 창 바탕색이다 (양성 대조): " + before);
            // 닫혀도 창 자리에는 HUD 패널(웨이브 · 상태 패널의 같은 남색 바탕)이 걸쳐 있어 바탕색 화소가 0 이 아니다: 전체 실행에서 0.157, 단독 실행에서는 그보다 작았다.
            // 그래서 절대 문턱(0.1)이 아니라 같은 영역의 열린 화면과 견준다: 창이 만드는 몫(열림 - 닫힘)이 0.4 이상이어야 한다.
            // 9차 3단계에서 HUD 상태 패널에 위도 · 경도 글자가 생겨(밝은 화소가 바탕색 화소를 대신한다) 열림 0.6531 - 닫힘 0.1545 = 0.4985 가 됐다:
            // 처음의 문턱 0.5 는 0.5 바로 위에서 맞춘 값이라 이 변화에 걸렸다. 창이 만드는 몫은 여전히 닫힌 값의 3배이고, 창이 없으면 몫은 0 이다(음성 대조의 뜻은 그대로).
            Assert.Greater(before - after, .4f, "닫으면 창 바탕색 화소가 크게 줄어든다 (음성 대조, 열림 " + before + " - 닫힘 " + after + ")");
        }

        [UnityTest]
        public IEnumerator TheWindowStaysOnScreenAndReadable_AtOtherResolutions([ValueSource(nameof(Sizes))] Vector2Int size)
        {
            int width = size.x, height = size.y;
            yield return AtResolution(width, height);
        }

        static readonly Vector2Int[] Sizes = { new Vector2Int(1280, 720), new Vector2Int(2560, 1440), new Vector2Int(1600, 1200), new Vector2Int(3440, 1440) };

        IEnumerator AtResolution(int width, int height)
        {
            yield return Setup(width, height);
            SandboxPanel panel = gm.SandboxUi;
            panel.ShowTab(1);
            yield return null; yield return null;
            Texture2D shot = Capture();
            Save(shot, "sandbox_enemy_" + width + "x" + height);
            Rect window = WindowPixels();
            Assert.GreaterOrEqual(window.xMin, -.5f, width + "x" + height + ": 창이 왼쪽 밖"); Assert.LessOrEqual(window.xMax, width + .5f, width + "x" + height + ": 창이 오른쪽 밖");
            Assert.GreaterOrEqual(window.yMin, -.5f, width + "x" + height + ": 창이 아래 밖"); Assert.LessOrEqual(window.yMax, height + .5f, width + "x" + height + ": 창이 위 밖");
            Assert.Greater(BrightPixels(shot, window), 1500);
            AssertTextFits(width + "x" + height);
            AssertNoOverlap(width + "x" + height);
            Object.DestroyImmediate(shot);
        }
    }
}
