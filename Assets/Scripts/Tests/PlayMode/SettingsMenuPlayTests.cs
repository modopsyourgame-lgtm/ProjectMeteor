using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    public class SettingsMenuPlayTests
    {
        TestWorld world;
        float savedScale;
        [SetUp] public void Setup() => savedScale = Time.timeScale;
        [TearDown]
        public void Cleanup()
        {
            var prefs = world?.Gm?.Settings?.Preferences;
            string flightKey = world?.Gm?.Settings?.Flight?.AltitudeHoldKey;
            world?.Dispose(); Time.timeScale = savedScale;
            if (prefs != null) { PlayerPrefs.DeleteKey(prefs.FlashKey); PlayerPrefs.DeleteKey(prefs.ShakeKey); PlayerPrefs.DeleteKey(prefs.MapRotationKey); PlayerPrefs.DeleteKey(prefs.EffectsKey); PlayerPrefs.Save(); }
            if (flightKey != null) { PlayerPrefs.DeleteKey(flightKey); PlayerPrefs.Save(); }
        }
        [Test]
        public void TheAltitudeHoldButton_FlipsTheSharedOption_ShowsItsState_SavesOnClose_AndDoesNotOverlapTheOtherButtons()
        {
            // 9차 6단계: 설정(F10)의 '우주선 고도 자동 유지' 버튼은 우주선을 몰 때의 [C] 키와 같은 값을 바꾼다 (한 값 FlightPreferences).
            world = TestWorld.Create(withPlayer: true);
            var gm = world.Gm; var menu = gm.Settings;
            menu.Open();
            Assert.IsNotNull(menu.AltitudeHoldButton, "버튼이 있다 (출시 빌드에도)");
            Text label = menu.AltitudeHoldButton.GetComponentInChildren<Text>();
            Assert.AreEqual(SettingsMenu.AltitudeHoldOffText, label.text, "기본은 꺼짐");
            Assert.IsFalse(menu.Flight.AltitudeHold);
            menu.AltitudeHoldButton.onClick.Invoke();
            Assert.IsTrue(menu.Flight.AltitudeHold); Assert.AreEqual(SettingsMenu.AltitudeHoldOnText, label.text);
            menu.AltitudeHoldButton.onClick.Invoke();
            Assert.IsFalse(menu.Flight.AltitudeHold); Assert.AreEqual(SettingsMenu.AltitudeHoldOffText, label.text);
            menu.AltitudeHoldButton.onClick.Invoke();
            menu.CloseButton.onClick.Invoke();
            Assert.IsFalse(menu.IsOpen);
            string key = menu.Flight.AltitudeHoldKey, prefix = key.Substring(0, key.Length - ".AltitudeHold".Length);
            Assert.IsTrue(new FlightPreferences(gm.Config.spaceship, prefix).AltitudeHold, "닫을 때 저장돼 다음 실행에서도 켜져 있다");

            // 버튼끼리 겹치지 않는다: 지도 회전 버튼 아래, 개발 격자 버튼(개발 도구가 컴파일된 빌드) 위, 닫기 버튼 위
            menu.Open();
            Canvas.ForceUpdateCanvases();
            var altitude = (RectTransform)menu.AltitudeHoldButton.transform;
            var rotation = (RectTransform)menu.MapRotationButton.transform;
            var close = (RectTransform)menu.CloseButton.transform;
            float Bottom(RectTransform r) { var c = new Vector3[4]; r.GetWorldCorners(c); return Mathf.Min(c[0].y, c[1].y, c[2].y, c[3].y); }
            float Top(RectTransform r) { var c = new Vector3[4]; r.GetWorldCorners(c); return Mathf.Max(c[0].y, c[1].y, c[2].y, c[3].y); }
            Assert.LessOrEqual(Top(altitude), Bottom(rotation) + .01f, "고도 유지 버튼은 지도 회전 버튼 아래");
            Assert.GreaterOrEqual(Bottom(altitude), Top(close) - .01f, "고도 유지 버튼은 닫기 버튼 위 (닫기 버튼과 겹치지 않는다)");
            if (menu.PlanetGridButton != null)
            {
                var grid = (RectTransform)menu.PlanetGridButton.transform;
                Assert.LessOrEqual(Top(grid), Bottom(altitude) + .01f, "개발 격자 버튼은 고도 유지 버튼 아래");
                Assert.GreaterOrEqual(Bottom(grid), Top(close) - .01f, "개발 격자 버튼도 닫기 버튼 위");
            }
            menu.Close();
        }
        [UnityTest]
        public IEnumerator F10Opens_EscapeCloses_ClicksDoNotRelockCursor_AndSlidersSave()
        {
            world = TestWorld.Create(withPlayer: true); world.CreateCamera();
            var gm = world.Gm; var menu = gm.Settings; var input = new FakeInput(); GameInput.Source = input;
            var cursor = new FakeCursor { LockState = CursorLockMode.Locked, Visible = false };
            gm.CursorControl = cursor; gm.CursorLockEnabled = true;
            yield return null;
            input.SettingsPressed = true; yield return null; input.SettingsPressed = false;
            Assert.IsTrue(menu.IsOpen); Assert.IsTrue(gm.ModalOpen); Assert.IsFalse(gm.PlayerControlActive);
            Assert.AreEqual(0, Time.timeScale); Assert.AreEqual(CursorLockMode.None, cursor.LockState); Assert.IsTrue(cursor.Visible);
            input.FirePressed = true; yield return null; input.FirePressed = false;
            Assert.AreEqual(CursorLockMode.None, cursor.LockState, "설정 클릭이 게임 커서 잠금으로 새지 않는다");
            menu.FlashSlider.value = 37; menu.ShakeSlider.value = 0;
            Assert.AreEqual(.37f, NukeEffects.Instance.FlashStrength, .0001); Assert.AreEqual(0, NukeEffects.Instance.ShakeStrength);
            var axis = new AxisEventData(EventSystem.current) { moveDir = MoveDirection.Right };
            ExecuteEvents.Execute(menu.FlashSlider.gameObject, axis, ExecuteEvents.moveHandler);
            Assert.AreEqual(38, menu.FlashSlider.value, "키보드 방향키 슬라이더 조작");
            input.UnlockCursorPressed = true; yield return null; input.UnlockCursorPressed = false;
            Assert.IsFalse(menu.IsOpen); Assert.IsFalse(gm.ModalOpen);
            Assert.AreEqual(savedScale, Time.timeScale); Assert.AreEqual(CursorLockMode.Locked, cursor.LockState);
            var reloaded = new EffectPreferences(gm.Config.accessibility, menu.Preferences.FlashKey.Substring(0, menu.Preferences.FlashKey.Length - ".Flash".Length));
            Assert.AreEqual(.38f, reloaded.Flash, .00001); Assert.AreEqual(0, reloaded.Shake);
            menu.Open(); menu.CloseButton.onClick.Invoke(); Assert.IsFalse(menu.IsOpen);
        }
        [Test]
        public void ZeroPercentImmediatelyRemovesFlashAndCameraMotion_ButKeepsCloudAndAudio()
        {
            world = TestWorld.Create(withPlayer: true); world.Planet.RotationSpeedDeg = 0; world.CreateCamera();
            var rig = world.Gm.Player.GetComponent<PlayerCameraRig>(); rig.Place(1);
            var fx = NukeEffects.Instance;
            fx.Burst(world.Camera.transform.position + world.Camera.transform.forward * 340); fx.Tick(.1f);
            Assert.Greater(fx.FlashAlpha, 0); Assert.Greater(fx.ShakeVector.magnitude, 0);
            world.Gm.Settings.SetStrengths(0, 0);
            Assert.AreEqual(0, fx.FlashAlpha); Assert.AreEqual(Vector3.zero, fx.ShakeVector);
            foreach (Image image in fx.GetComponentsInChildren<Image>()) Assert.AreEqual(0, image.color.a);
            rig.Place(0); Vector3 position = world.Camera.transform.position; Quaternion rotation = world.Camera.transform.rotation;
            NukeEffects.ApplyCamera(world.Camera);
            Assert.AreEqual(position, world.Camera.transform.position); Assert.AreEqual(rotation, world.Camera.transform.rotation);
            fx.Tick(.9f); Assert.AreEqual(1, fx.ExplosionSounds); Assert.AreEqual(1, fx.ActiveCloudCount);
            world.Gm.Settings.SetStrengths(1, 1); fx.Burst(world.Camera.transform.position + world.Camera.transform.forward * 340); fx.Tick(.1f);
            Assert.Greater(fx.FlashAlpha, 0); Assert.Greater(fx.ShakeVector.magnitude, 0, "100% 복원");
        }
        [Test]
        public void DestroyingOpenMenuRestoresTime_AndUnlockedCursorStaysUnlocked()
        {
            world = TestWorld.Create();
            var gm = world.Gm; var cursor = new FakeCursor(); gm.CursorControl = cursor;
            gm.Settings.Open(); gm.Settings.Close();
            Assert.AreEqual(CursorLockMode.None, cursor.LockState);
            gm.Settings.Open(); Object.DestroyImmediate(gm.Settings);
            Assert.AreEqual(savedScale, Time.timeScale); Assert.IsFalse(gm.ModalOpen);
        }
        [UnityTest]
        public IEnumerator ActualSlidersRenderInsideTheScreen_At1080pAndUltraWide()
        {
            world = TestWorld.Create(); var cam = world.CreateCamera();
            cam.backgroundColor = new Color(.03f, .06f, .1f); cam.clearFlags = CameraClearFlags.SolidColor;
            var menu = world.Gm.Settings; menu.Open(); menu.SetStrengths(65, .4f); // 이상 입력은100%로 제한
            Assert.AreEqual(100, menu.FlashSlider.value); Assert.AreEqual(40, menu.ShakeSlider.value);
            menu.AttachToCamera(cam);
            string dir = Path.GetFullPath("TestResults/phase4/settings"); Directory.CreateDirectory(dir);
            foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(2560, 1080), new Vector2Int(3440, 1440) })
            {
                var target = new RenderTexture(size.x, size.y, 24); target.Create(); cam.targetTexture = target;
                try
                {
                    yield return null; yield return null;
                    Canvas.ForceUpdateCanvases();
                    var panel = (RectTransform)menu.Canvas.transform.Find("Settings");
                    var corners = new Vector3[4]; panel.GetWorldCorners(corners);
                    foreach (var corner in corners)
                    {
                        Vector3 p = cam.WorldToViewportPoint(corner);
                        Assert.That(p.x, Is.InRange(0, 1)); Assert.That(p.y, Is.InRange(0, 1));
                    }
                    Assert.Less(((RectTransform)menu.FlashSlider.transform).rect.yMin, ((RectTransform)menu.FlashSlider.transform).rect.yMax);
                    var old = RenderTexture.active; RenderTexture.active = target;
                    var tex = new Texture2D(size.x, size.y, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0); tex.Apply(); RenderTexture.active = old;
                    File.WriteAllBytes(Path.Combine(dir, "settings-" + size.x + "x" + size.y + ".png"), tex.EncodeToPNG()); Object.Destroy(tex);
                }
                finally { cam.targetTexture = null; target.Release(); Object.Destroy(target); }
            }
            menu.Close();
        }
    }
}
