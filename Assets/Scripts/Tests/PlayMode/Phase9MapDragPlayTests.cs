using System.Collections;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectMeteor.Tests
{
    /// <summary>9차 3단계: 지도 끌기 회전 방향 (기본 = 잡고 끄는 느낌, F10 설정으로 반전) + 설정 저장.</summary>
    public sealed partial class Phase6MapUiPlayTests
    {
        /// <summary>지구본 가운데 근처의 한 고정 점이 뷰포트(0~1)에서 어디에 보이는가</summary>
        Vector2 GlobePointViewport(Vector3 mapPoint)
        {
            Vector3 v = gm.MapUi.View.Camera.WorldToViewportPoint(mapPoint);
            return new Vector2(v.x, v.y);
        }

        static void DropMapRotationKeys(EffectPreferences preferences)
        {
            PlayerPrefs.DeleteKey(preferences.FlashKey); PlayerPrefs.DeleteKey(preferences.ShakeKey); PlayerPrefs.DeleteKey(preferences.MapRotationKey); PlayerPrefs.Save();
        }

        [UnityTest]
        public IEnumerator P9Drag_TheSurfaceFollowsTheCursor_OnBothAxes_ByDefault()
        {
            yield return Setup();
            MapView view = gm.MapUi.View;
            gm.Settings.Preferences.SetMapRotationInverted(false);
            Assert.IsFalse(gm.Settings.Preferences.MapRotationInverted, "기본은 반전 꺼짐(= 새 방향)");
            foreach (var (delta, name) in new[] { (new Vector2(40f, 0f), "오른쪽"), (new Vector2(-40f, 0f), "왼쪽"), (new Vector2(0f, 40f), "위"), (new Vector2(0f, -40f), "아래") })
            {
                // 가운데 앞면의 한 점(지구본 위, 시야 중심)이 끌기 전후로 어디에 있는가: 표면이 커서를 따라가야 한다.
                Vector3 point = view.BodyVisual(gm.Planet).position - view.Camera.transform.forward;
                Vector2 before = GlobePointViewport(point);
                view.Rotate(delta);
                Vector2 after = GlobePointViewport(point);
                Vector2 moved = after - before;
                Assert.Greater(Vector2.Dot(moved.normalized, delta.normalized), .99f, name + " 으로 끌면 표면이 같은 쪽으로 움직인다 (이동 " + moved + ")");
                Assert.Greater(moved.magnitude, .01f, name + ": 눈에 띄게 움직인다");
                view.Rotate(-delta);   // 원위치
            }
        }

        [UnityTest]
        public IEnumerator GlobeKeepsThePlayersPlanetSteadyWhileOtherBodiesOrbit()
        {
            yield return Setup();
            MapView view = gm.MapUi.View;
            view.Rotate(new Vector2(42f, 18f));
            Transform globe = view.BodyVisual(gm.Planet);
            Vector3 localPoint = globe.InverseTransformDirection(-view.Camera.transform.forward) * .5f;
            Vector2 surfaceBefore = GlobePointViewport(globe.TransformPoint(localPoint));
            Assert.IsNotEmpty(gm.Asteroids);
            var asteroidBefore = new Vector2[gm.Asteroids.Count];
            for (int i = 0; i < asteroidBefore.Length; i++)
                asteroidBefore[i] = GlobePointViewport(view.BodyVisual(gm.Asteroids[i]).position);

            gm.Planet.RotationSpeedDeg = .8f;
            world.StepFrame(60f);
            gm.MapUi.RefreshNow();

            Assert.Less(Vector2.Distance(surfaceBefore, GlobePointViewport(globe.TransformPoint(localPoint))), .0001f,
                "a surface point stays in place while time advances, even after dragging the globe");
            float largestMotion = 0f;
            for (int i = 0; i < asteroidBefore.Length; i++)
            {
                Vector2 after = GlobePointViewport(view.BodyVisual(gm.Asteroids[i]).position);
                largestMotion = Mathf.Max(largestMotion, Vector2.Distance(asteroidBefore[i], after));
            }
            Assert.Greater(largestMotion, .05f, "other bodies still move relative to the player's planet");
        }

        [UnityTest]
        public IEnumerator GlobeZoomShowsMagnificationAndKeepsDragTravelSteadyAtMaximumZoom()
        {
            yield return Setup();
            MapView view = gm.MapUi.View;
            var label = view.Rect.Find("MapZoom").GetComponent<Text>();
            Assert.IsTrue(label.isActiveAndEnabled);
            Assert.AreEqual("확대 1.00×", label.text);

            gm.MapUi.ToggleStrike();
            float initialZoom = view.ZoomFactor;
            Vector2 drag = new Vector2(40f, 0f);
            float ProjectedTravel()
            {
                Vector3 point = view.BodyVisual(gm.Planet).position - view.Camera.transform.forward;
                Vector2 before = GlobePointViewport(point);
                view.Rotate(drag);
                return Vector2.Distance(before, GlobePointViewport(point));
            }

            float normalTravel = ProjectedTravel();
            Assert.Greater(normalTravel, .01f);
            view.Rotate(-drag);
            view.Zoom(100f);
            float magnification = initialZoom / view.ZoomFactor;
            Assert.Greater(magnification, 10f, "the test reaches a magnification where a fixed angle would overshoot");
            Assert.AreEqual("확대 " + magnification.ToString("F2", CultureInfo.InvariantCulture) + "×", label.text);
            Assert.LessOrEqual(label.preferredWidth, label.rectTransform.rect.width);
            Assert.AreEqual(normalTravel, ProjectedTravel(), normalTravel * .03f,
                "the same drag moves the map by nearly the same screen distance when zoomed far in");

            view.Zoom(-100f);
            StringAssert.StartsWith("확대 0.", label.text, "zooming out updates the label too");
        }

        [UnityTest]
        public IEnumerator P9Drag_TheSettingFlipsBothAxes_SurvivesCloseAndIsSavedForTheNextRun()
        {
            yield return Setup();
            MapView view = gm.MapUi.View;
            EffectPreferences preferences = gm.Settings.Preferences;
            try
            {
                preferences.SetMapRotationInverted(true);
                Assert.IsTrue(preferences.MapRotationInverted);
                foreach (Vector2 delta in new[] { new Vector2(40f, 0f), new Vector2(0f, 40f) })
                {
                    Vector3 point = view.BodyVisual(gm.Planet).position - view.Camera.transform.forward;
                    Vector2 before = GlobePointViewport(point);
                    view.Rotate(delta);
                    Vector2 moved = GlobePointViewport(point) - before;
                    Assert.Less(Vector2.Dot(moved.normalized, delta.normalized), -.99f, "반전 켜짐: 표면이 커서 반대로 (" + delta + " -> " + moved + ")");
                    view.Rotate(-delta);
                }
                // 저장: Close() 가 Save 하고, 같은 접두의 새 설정이 읽는다
                gm.Settings.Open(); gm.Settings.Close();
                string prefix = preferences.FlashKey.Substring(0, preferences.FlashKey.Length - ".Flash".Length);
                var reread = new EffectPreferences(gm.Config.accessibility, prefix);
                Assert.IsTrue(reread.MapRotationInverted, "반전 설정이 저장되었다");
                preferences.SetMapRotationInverted(false);
                gm.Settings.Open(); gm.Settings.Close();
                Assert.IsFalse(new EffectPreferences(gm.Config.accessibility, prefix).MapRotationInverted, "다시 끄면 저장도 꺼진다");
            }
            finally { DropMapRotationKeys(preferences); }
        }

        [UnityTest]
        public IEnumerator P9Drag_TheF10ButtonTogglesTheSetting_AndItsLabelSaysWhichState()
        {
            yield return Setup();
            EffectPreferences preferences = gm.Settings.Preferences;
            try
            {
                preferences.SetMapRotationInverted(false);
                gm.MapUi.Close();
                gm.Settings.Open();
                Button button = gm.Settings.MapRotationButton;
                Assert.IsNotNull(button, "F10 설정에 지도 회전 반전 버튼이 있다");
                Text label = button.GetComponentInChildren<Text>();
                StringAssert.Contains("지도 회전 반전", label.text); StringAssert.Contains("꺼짐", label.text);
                button.onClick.Invoke();
                Assert.IsTrue(preferences.MapRotationInverted); StringAssert.Contains("켜짐", label.text);
                button.onClick.Invoke();
                Assert.IsFalse(preferences.MapRotationInverted); StringAssert.Contains("꺼짐", label.text);
                gm.Settings.Close();
            }
            finally { DropMapRotationKeys(preferences); }
        }

        [UnityTest]
        public IEnumerator P9Drag_TheRealPointerPath_RotatesBelowAndAboveTheThreshold_AndNeverAddsAMarker()
        {
            yield return Setup(true);
            MapView view = gm.MapUi.View;
            gm.Settings.Preferences.SetMapRotationInverted(false);
            Vector2 point = ViewCenter; GameObject surface = view.Surface.gameObject;
            Vector3 mapPoint = view.BodyVisual(gm.Planet).position - view.Camera.transform.forward;
            Vector2 before = GlobePointViewport(mapPoint);
            int markers = gm.MapMarkers.Entries.Count;
            // 문턱(기본 5px)보다 작게 끌면 회전하지 않는다
            var data = Pointer(point);
            ExecuteEvents.Execute(surface, data, ExecuteEvents.pointerDownHandler); ExecuteEvents.Execute(surface, data, ExecuteEvents.beginDragHandler);
            data.position += new Vector2(gm.Config.map.dragThresholdPixels - 2f, 0); data.delta = data.position - point;
            ExecuteEvents.Execute(surface, data, ExecuteEvents.dragHandler); ExecuteEvents.Execute(surface, data, ExecuteEvents.endDragHandler);
            Assert.AreEqual(0f, (GlobePointViewport(mapPoint) - before).magnitude, 1e-6f, "문턱 안의 움직임은 회전이 아니다");
            // 넘게 끌면 오른쪽으로 끈 만큼 표면이 오른쪽으로 간다
            data = Pointer(point);
            ExecuteEvents.Execute(surface, data, ExecuteEvents.pointerDownHandler); ExecuteEvents.Execute(surface, data, ExecuteEvents.beginDragHandler);
            data.position += new Vector2(gm.Config.map.dragThresholdPixels + 20f, 0); data.delta = data.position - point;
            ExecuteEvents.Execute(surface, data, ExecuteEvents.dragHandler); ExecuteEvents.Execute(surface, data, ExecuteEvents.endDragHandler); ExecuteEvents.Execute(surface, data, ExecuteEvents.pointerClickHandler);
            Vector2 moved = GlobePointViewport(mapPoint) - before;
            Assert.Greater(moved.x, .01f, "오른쪽으로 끌면 표면이 오른쪽으로 간다"); Assert.AreEqual(markers, gm.MapMarkers.Entries.Count, "끌기는 표식을 놓지 않는다");
        }
    }
}
