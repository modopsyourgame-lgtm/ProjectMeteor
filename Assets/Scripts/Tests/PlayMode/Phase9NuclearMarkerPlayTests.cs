using System;
using System.Collections;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 9차 3단계: 지도의 핵 목표 마커가 어느 각도에서도 보이는가. 마커는 3D 원판이 아니라 지도 위 UI 핀이라 가시성은 '핀이 켜져 있는가'와 '다른 핀에 가려지지 않는가'다 -
    /// 그래서 켜진 화면과 마커를 끈 화면의 화소를 비교해 마커가 실제 화소를 그리는지 잰다 (켜져 있다는 속성만 보지 않는다).
    /// </summary>
    public sealed partial class Phase6MapUiPlayTests
    {
        const int MarkerPixelFloor = 40;

        /// <summary>핵 목표 핀의 UI 묶음(아이콘 사각형과 자식 글자 · 그림). 이 이름은 MapView.CreatePin 이 정한다.</summary>
        RectTransform TargetIconNow() => (RectTransform)gm.MapUi.View.ViewportRect.Find("Nuclear target");

        /// <summary>마커를 그리는 모든 그림(자기 + 자식)을 끄거나 켠다. 핀 켜짐/꺼짐은 매 프레임 MapView 가 다시 정하므로 그림 컴포넌트만 끈다.</summary>
        static void ShowMarkerGraphics(RectTransform icon, bool visible)
        {
            foreach (Graphic graphic in icon.GetComponentsInChildren<Graphic>(true)) graphic.enabled = visible;
        }

        NukeSilo ArmedSilo(Vector3 worldDirection)
        {
            var silo = PoweredSilo(worldDirection, out _);
            TestWorld.Fund(gm.Wallet, 0, 3 * gm.Config.nuke.warheadCost);
            return silo;
        }

        /// <summary>핀 아이콘 사각형 안에서, 마커를 켠 화면과 마커를 끈 화면이 얼마나 다른가 (화소 수)</summary>
        IEnumerator MarkerPixels(Vector2Int resolution, string shot, Action<int> result)
        {
            RectTransform icon = TargetIconNow();
            Assert.IsNotNull(icon, "핵 목표 핀이 있다");
            gm.MapUi.RefreshNow(); hud.RefreshNow();
            yield return null; yield return null;
            Color32[] shown = ReadAndSave(shot);   // 마커가 켜진 프레임을 저장한다 (끈 프레임이 마지막으로 남아 저장되지 않게 먼저 저장)
            ShowMarkerGraphics(icon, false);
            yield return null; yield return null;
            Color32[] hidden = ReadPixels();
            ShowMarkerGraphics(icon, true);
            // 아이콘 사각형만 본다(옆 글자는 다른 핀의 글자와 겹쳐도 되는 보조 요소)
            Rect rect = PixelRect(icon, resolution);
            result(Different(shown, hidden, rect, resolution.x, resolution.y));
        }

        [UnityTest]
        public IEnumerator P9Marker_DrawsRealPixels_AtEveryAngleOnTheNearSide_AwayFromTheBase()
        {
            yield return Setup();
            var resolution = new Vector2Int(1920, 1080);
            SetTargets(resolution.x, resolution.y); yield return null; yield return null;
            MapController map = gm.MapUi; MapView view = map.View;
            Vector3 front = -view.Camera.transform.forward;
            // 지도를 처음 열면 시야 가운데가 기지(플레이어 · 본부 핀이 모인 곳)다. 목표는 거기서 벗어난 곳에 둔다.
            NukeSilo silo = ArmedSilo(-front);
            Assert.IsNotNull(silo);
            foreach (float angle in new[] { 20f, 45f, 70f, 85f })
            {
                map.ToggleStrike();
                Vector3 local = Quaternion.AngleAxis(angle, view.Camera.transform.up) * front;
                Assert.IsTrue(map.AddAt(ScreenOnPlanet(local)), "목표 선택 " + angle);
                Assert.AreEqual(MapStrikeMode.Preview, map.StrikeMode);
                int pixels = -1;
                yield return MarkerPixels(resolution, "p9s3_marker_angle" + angle.ToString("F0", CultureInfo.InvariantCulture) + "_1920x1080", p => pixels = p);
                Metric.Log($"[P9Marker] angle={angle} iconPixels={pixels}");
                Assert.GreaterOrEqual(pixels, MarkerPixelFloor, "각도 " + angle + " 에서 핵 목표 마커가 실제 화소를 그린다");
                map.ToggleStrike();
            }
        }

        [UnityTest]
        public IEnumerator P9Marker_StaysVisibleWhenTheTargetIsRightOnTheBase_WhereThePlayerAndHeadquartersPinsSit()
        {
            yield return Setup();
            var resolution = new Vector2Int(1920, 1080);
            SetTargets(resolution.x, resolution.y); yield return null; yield return null;
            MapController map = gm.MapUi; MapView view = map.View;
            Vector3 front = -view.Camera.transform.forward;
            ArmedSilo(-front);
            Vector3 hq = gm.Planet.transform.InverseTransformPoint(gm.Headquarters.transform.position).normalized;
            map.ToggleStrike();
            Assert.IsTrue(map.AddAt(ScreenOnPlanet(hq)), "본부 자리를 목표로 선택");
            Assert.AreEqual(MapStrikeMode.Preview, map.StrikeMode);
            int pixels = -1;
            yield return MarkerPixels(resolution, "p9s3_marker_onbase_1920x1080", p => pixels = p);
            Metric.Log($"[P9Marker] onBase iconPixels={pixels}");
            Assert.GreaterOrEqual(pixels, MarkerPixelFloor, "플레이어 · 본부 · 건물 핀이 모인 곳에서도 핵 목표 마커가 가려지지 않는다");
        }
        [UnityTest]
        public IEnumerator P9Marker_OnTheFarSide_IsDrawnAsAFadedGhostLabelledBehind_AndBecomesSolidWhenTurnedToward()
        {
            yield return Setup();
            var resolution = new Vector2Int(1920, 1080);
            SetTargets(resolution.x, resolution.y); yield return null; yield return null;
            MapController map = gm.MapUi; MapView view = map.View;
            Vector3 front = -view.Camera.transform.forward;
            ArmedSilo(-front);
            map.ToggleStrike();
            // 지구 뒷면(정면의 반대)에서 약간 비낀 점을 목표로: 지도를 클릭할 수 없는 곳이라 합류점을 직접 부른다 (좌표 입력 · 위성 시점도 같은 길이다)
            Vector3 behind = Quaternion.AngleAxis(25f, view.Camera.transform.up) * (-front);
            Assert.IsTrue(map.TrySelectStrikeTarget(gm.Planet, behind, StrikeSource.Coordinates));
            yield return null; yield return null;
            Assert.IsFalse(view.TargetOnNearSide, "뒷면이라고 안다");
            Assert.IsTrue(view.TargetIcon.gameObject.activeInHierarchy, "뒷면이어도 숨기지 않는다 (모든 각도에서 보인다)");
            StringAssert.Contains("(뒷면)", view.TargetLabelText);
            Image icon = view.TargetIcon.GetComponent<Image>();
            Assert.AreEqual(gm.Config.map.targetGhostAlpha, icon.color.a, 1e-4f, "옅게");
            Assert.Greater(icon.color.b, icon.color.r, "뒷면은 푸른색으로 표시한다");
            int ghost = -1; yield return MarkerPixels(resolution, "p9s3_marker_behind_1920x1080", p => ghost = p);
            Metric.Log($"[P9Marker] behind iconPixels={ghost} alpha={icon.color.a:F2}");
            Assert.GreaterOrEqual(ghost, MarkerPixelFloor, "옅어도 실제 화소를 그린다");
            // 지도를 돌려 목표가 앞면에 오면 또렷해지고 글자가 '핵 목표'로 돌아온다
            view.CenterOn(gm.Planet, behind); yield return null; yield return null;
            Assert.IsTrue(view.TargetOnNearSide); Assert.AreEqual(1f, icon.color.a, 1e-4f); Assert.AreEqual("핵 목표", view.TargetLabelText);
            Assert.AreEqual(UiKit.Warn, icon.color, "앞면으로 돌리면 원래 경고색으로 돌아온다");
            // 정면으로 돌렸으니 마커는 지구본 한가운데에 온다
            Vector3 viewport = view.Camera.WorldToViewportPoint(view.TargetAnchor.position);
            Assert.AreEqual(.5f, viewport.x, .003f); Assert.AreEqual(.5f, viewport.y, .003f);
        }
        [UnityTest]
        public IEnumerator P9Marker_StaysOnTopOfPinsCreatedAfterIt_AndCenterOnPutsAnyPointInTheMiddle()
        {
            yield return Setup();
            var resolution = new Vector2Int(1920, 1080);
            SetTargets(resolution.x, resolution.y); yield return null; yield return null;
            MapController map = gm.MapUi; MapView view = map.View;
            Vector3 front = -view.Camera.transform.forward;
            ArmedSilo(-front);
            map.ToggleStrike();
            Vector3 hq = gm.Planet.transform.InverseTransformPoint(gm.Headquarters.transform.position).normalized;
            Assert.IsTrue(map.AddAt(ScreenOnPlanet(hq)));
            // 같은 자리에 사용자 표식을 여러 개 늦게 놓아 핀이 새로 생겨도 목표 핀이 계속 맨 위다
            map.ToggleStrike();
            for (int i = 0; i < 5; i++) Assert.IsTrue(gm.MapMarkers.TryAdd(gm.Planet, hq, out _, out _));
            map.ToggleStrike(); Assert.IsTrue(map.AddAt(ScreenOnPlanet(hq)));
            map.RefreshNow(); yield return null; yield return null;
            Transform parent = view.TargetIcon.parent;
            Assert.AreEqual(parent.childCount - 1, view.TargetIcon.GetSiblingIndex(), "목표 핀이 마지막 형제 = 가장 위");
            int pixels = -1; yield return MarkerPixels(resolution, "p9s3_marker_covered_by_pins_1920x1080", p => pixels = p);
            Assert.GreaterOrEqual(pixels, MarkerPixelFloor, "핀 여러 개가 같은 자리에 겹쳐도 목표 마커가 가려지지 않는다: " + pixels);
            // CenterOn: 임의의 지점이 지구본 한가운데로 온다 (앞 · 뒤 어느 쪽에서든)
            foreach (Vector3 local in new[] { Vector3.up, Vector3.down, new Vector3(.3f, -.5f, .8f).normalized, -hq })
            {
                view.CenterOn(gm.Planet, local); yield return null;
                Vector3 toward = -view.Camera.transform.forward;
                Assert.Less(Vector3.Angle(toward, gm.Planet.transform.rotation * local), .01f, "정면에 온다: " + local);
            }
        }
    }
}
