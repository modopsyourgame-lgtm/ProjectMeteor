using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 7차 5단계 (6차 독립 검사 M6 · M7): 지도 사용자 표식은 상한(기본 50)이 있고 넘으면 가장 오래된 것부터 지우며 지도 안내 줄로 알린다.
    /// 지도 위 글자(표식 거리 · 소행성 이름)는 검은 외곽선으로 연한 청회색 배경에서도 읽힌다.
    /// </summary>
    public sealed class Phase7MapNoticePlayTests
    {
        TestWorld world;
        GameManager gm;
        HudView hud;
        FakeInput input;

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            GameInput.ResetToDevice();
            world?.Dispose(); world = null;
            yield break;
        }

        IEnumerator Setup(int cap = 0)
        {
            world = TestWorld.Create(c => { if (cap > 0) c.map.maxUserMarkers = cap; }, withPlayer: true, asteroids: true, withHeadquarters: true);
            gm = world.Gm; gm.Planet.RotationSpeedDeg = 0;
            input = new FakeInput(); GameInput.Source = input; gm.CursorLockEnabled = false; gm.CursorControl = new FakeCursor();
            world.CreateCamera();
            var go = new GameObject("Marker cap HUD"); world.Track(go); hud = go.AddComponent<HudView>();
            yield return null; yield return null;
            Assert.IsNotNull(gm.MapUi.View);
            gm.MapUi.Open();
            yield return null; yield return null;
            Assert.IsTrue(gm.MapUi.IsOpen);
        }

        Vector2 ViewCenter
        {
            get
            {
                RectTransform rect = gm.MapUi.View.ViewportRect;
                return RectTransformUtility.WorldToScreenPoint(hud.Canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : hud.Canvas.worldCamera, rect.TransformPoint(rect.rect.center));
            }
        }

        [UnityTest]
        public IEnumerator TheFiftyFirstMarker_DeletesTheOldest_AndTheMapSaysSo_ThenTheHelpLineReturns()
        {
            yield return Setup();
            Assert.AreEqual(50, gm.MapMarkers.Capacity, "default cap");
            for (int i = 0; i < 50; i++) Assert.IsTrue(gm.MapUi.AddAt(ViewCenter));
            Assert.AreEqual(50, gm.MapMarkers.Entries.Count);
            Assert.AreEqual(1, gm.MapMarkers.Entries[0].Id);
            Assert.IsNull(gm.MapUi.View.NoticeContent, "no notice while there is room");
            string help = gm.MapUi.View.HeaderContent;

            Assert.IsTrue(gm.MapUi.AddAt(ViewCenter));
            Assert.AreEqual(50, gm.MapMarkers.Entries.Count, "still 50");
            Assert.AreEqual(2, gm.MapMarkers.Entries[0].Id, "marker #1, the oldest, was deleted");
            Assert.AreEqual(51, gm.MapMarkers.Entries[49].Id);
            yield return null; yield return null;
            StringAssert.Contains("#1", gm.MapUi.View.NoticeContent);
            StringAssert.Contains("50", gm.MapUi.View.NoticeContent);
            Assert.AreEqual(gm.MapUi.View.NoticeContent, gm.MapUi.View.HeaderContent, "the help line shows the notice");

            yield return new WaitForSecondsRealtime(4.3f);
            yield return null; yield return null;
            Assert.IsNull(gm.MapUi.View.NoticeContent, "the notice expires");
            Assert.AreEqual(help, gm.MapUi.View.HeaderContent, "the normal help line returns");
        }

        [UnityTest]
        public IEnumerator TheCapFollowsTheConfiguration_AndDeletingByHandStillWorks()
        {
            yield return Setup(3);
            for (int i = 0; i < 5; i++) Assert.IsTrue(gm.MapUi.AddAt(ViewCenter));
            Assert.AreEqual(3, gm.MapMarkers.Entries.Count);
            Assert.AreEqual(3, gm.MapMarkers.Entries[0].Id); Assert.AreEqual(5, gm.MapMarkers.Entries[2].Id);
            Assert.IsTrue(gm.MapUi.DeleteAt(ViewCenter), "a manual delete still removes a marker");
            Assert.AreEqual(2, gm.MapMarkers.Entries.Count);
            Assert.IsTrue(gm.MapUi.AddAt(ViewCenter));
            Assert.AreEqual(3, gm.MapMarkers.Entries.Count, "room again, nothing evicted");
        }

        [UnityTest]
        public IEnumerator MapLabelsOnTheModelsCarryABlackOutline()
        {
            yield return Setup();
            Assert.IsTrue(gm.MapUi.AddAt(ViewCenter));
            yield return null; yield return null;
            RectTransform icon = gm.MapUi.View.MarkerIcon(gm.MapMarkers.Entries[0].Id);
            Assert.IsNotNull(icon);
            Text label = icon.Find("Distance").GetComponent<Text>();
            Outline outline = label.GetComponent<Outline>();
            Assert.IsNotNull(outline, "the marker distance label is outlined");
            Assert.Greater(outline.effectColor.a, .5f); Assert.Less(outline.effectColor.r + outline.effectColor.g + outline.effectColor.b, .1f, "black outline");
            Assert.Greater(Mathf.Abs(outline.effectDistance.x), 0f);
            // the player's own pin and the HQ pin use the same label path
            Transform playerLabel = gm.MapUi.View.PlayerIcon.Find("Distance");
            Assert.IsNotNull(playerLabel); Assert.IsNotNull(playerLabel.GetComponent<Outline>());
        }
    }
}
