using System;
using System.Collections;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    public sealed partial class Phase6MapUiPlayTests
    {
        void PrepareNativeInput()
        {
            previousNativeSettings = InputSystem.settings;
            previousNativeMouse = Mouse.current;
            nativeFixtureSettings = Object.Instantiate(previousNativeSettings);
            nativeFixtureSettings.updateMode = InputSettings.UpdateMode.ProcessEventsInDynamicUpdate;
            nativeFixtureSettings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            nativeFixtureSettings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings = nativeFixtureSettings;
        }
        IEnumerator ClickOrderUi(GameObject expected, Vector2 screen)
        {
            var module = EventSystem.current.GetComponent<InputSystemUIInputModule>();
            InputSystem.QueueStateEvent(ownedMouse, new MouseState { position = screen });
            yield return null; yield return null;
            Assert.AreSame(expected, module.GetLastRaycastResult(ownedMouse.deviceId).gameObject, "actual UI module points at the requested control");
            Assert.Less(Vector2.Distance(screen, module.point.action.ReadValue<Vector2>()), .01f, "real input preserved the requested pixel coordinate");
            InputSystem.QueueStateEvent(ownedMouse, new MouseState { position = screen }.WithButton(MouseButton.Left));
            yield return null; yield return null;
            InputSystem.QueueStateEvent(ownedMouse, new MouseState { position = screen });
            yield return null; yield return null;
        }
        IEnumerator ClickOrderButton(Button button)
        {
            RectTransform rect = (RectTransform)button.transform;
            yield return ClickOrderUi(button.gameObject, ScreenPoint(rect, hud.Canvas, rect.rect.center));
        }
        Vector2 ScreenOnPlanet(Vector3 local)
        {
            var v = gm.MapUi.View;
            Vector3 worldPoint = gm.Planet.transform.TransformDirection(local) + v.BodyVisual(gm.Planet).position;
            Vector3 uv = v.Camera.WorldToViewportPoint(worldPoint);
            Rect screenRect = PixelRect(v.ViewportRect, new Vector2Int(target.width, target.height));
            return screenRect.min + Vector2.Scale(new Vector2(uv.x, uv.y), screenRect.size);
        }
        void AssertStrikeInfoFits()
        {
            Text info = gm.MapUi.View.Rect.Find("StrikeOrders/Coordinates").GetComponent<Text>();
            Assert.AreEqual(HorizontalWrapMode.Wrap, info.horizontalOverflow);
            Assert.LessOrEqual(info.preferredHeight, info.rectTransform.rect.height + .01f, "all wrapped lines fit the orders panel");
        }
        NukeSilo PoweredSilo(Vector3 worldDirection, out Extractor generator)
        {
            var silo = (NukeSilo)world.SpawnBuilding(BuildingKind.NukeSilo, worldDirection);
            generator = world.SpawnExtractor(world.Offset(worldDirection, 25, Vector3.right), 2, 1);
            Assert.IsTrue(gm.Power.Connect(generator, silo));
            return silo;
        }

        [UnityTest]
        public IEnumerator P8Map_RealMouseSelectsAntipodeAndRequiresFreshConfirmationForFriendlyAssets()
        {
            PrepareNativeInput();
            yield return Setup(true);
            ownedMouse = InputSystem.AddDevice<Mouse>();
            MapController map = gm.MapUi; MapView view = map.View;
            Vector3 front = -view.Camera.transform.forward;
            Vector3 safe = Quaternion.AngleAxis(25f, view.Camera.transform.up) * front;
            Assert.IsFalse(NuclearImpact.HasFriendlyBuilding(gm.Planet, safe, gm.Config.nuke.blastRadius));
            var far = PoweredSilo(-safe, out var farGenerator);
            TestWorld.Fund(gm.Wallet, 0, 3 * gm.Config.nuke.warheadCost);
            var startingBalance = gm.Wallet.Balance;
            yield return ClickOrderButton(view.StrikeModeButton);
            Assert.AreEqual(MapStrikeMode.Pick, map.StrikeMode);
            Vector2 firstPoint = ScreenOnPlanet(safe);
            var viewport = view.ViewportRect;
            Vector3 projection = view.Camera.WorldToViewportPoint(view.BodyVisual(gm.Planet).position + gm.Planet.transform.TransformDirection(safe));
            Vector2 oldScreen = ScreenPoint(viewport, hud.Canvas, viewport.rect.min + Vector2.Scale(projection, viewport.rect.size));
            Assert.IsTrue(RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, oldScreen, hud.Canvas.worldCamera, out Vector2 oldLocal));
            Ray oldRay = view.Camera.ViewportPointToRay(new Vector2((oldLocal.x - viewport.rect.xMin) / viewport.rect.width,
                (oldLocal.y - viewport.rect.yMin) / viewport.rect.height));
            Assert.IsTrue(MapMath.TryPickSurface(oldRay, view.BodyVisual(gm.Planet).position, 1, gm.Planet.transform.rotation, out _, out Vector3 oldPicked));
            Metric.Log($"[P8MapPick] legacyWorldRoundTrip={Vector3.Angle(oldPicked, safe):F6}deg nativePixel={firstPoint:F4} oldPixel={oldScreen:F4}");
            yield return ClickOrderUi(view.Surface.gameObject, firstPoint);
            Assert.AreEqual(MapStrikeMode.Preview, map.StrikeMode);
            Assert.AreSame(far, map.SelectedSilo); Assert.AreSame(gm.Planet, map.StrikeBody);
            Assert.Less(Vector3.Angle(safe, map.StrikeDirection), .1f);
            Metric.Log($"[P8MapPick] actualNativeClickError={Vector3.Angle(safe,map.StrikeDirection):F6}deg");
            double distance = MapMath.SurfaceDistance(-safe, map.StrikeDirection, gm.Planet.Radius);
            Assert.Greater(distance, Math.PI * gm.Planet.Radius - 10);
            StringAssert.Contains(distance.ToString("F0", CultureInfo.InvariantCulture) + " m", map.StrikeInfo);
            StringAssert.Contains(far.FlightSecondsTo(gm.Planet, map.StrikeDirection).ToString("F1", CultureInfo.InvariantCulture) + "초", map.StrikeInfo);
            StringAssert.Contains("위도", map.StrikeInfo); StringAssert.Contains("경도", map.StrikeInfo);
            Assert.AreEqual(0, gm.MapMarkers.Entries.Count);
            Assert.AreEqual(NukeState.Idle, far.State);
            ReadAndSave("p8s3_nuke_coordinate_preview");
            yield return ClickOrderButton(view.StrikeConfirmButton);
            Assert.AreEqual(NukeState.Warning, far.State, "one explicit confirmation for a safe target");
            Assert.AreEqual(MapStrikeMode.Off, map.StrikeMode); Assert.AreEqual(startingBalance, gm.Wallet.Balance);
            Assert.IsTrue(gm.Power.Disconnect(farGenerator, far)); far.Tick(.01f);
            Assert.AreEqual(NukeState.Idle, far.State);

            Vector3 close = Quaternion.AngleAxis(18f, view.Camera.transform.up)*front;
            var near = PoweredSilo(close, out var nearGenerator);
            Assert.IsTrue(gm.Power.Connect(farGenerator, far));
            Vector3 protectedTarget = gm.Planet.transform.InverseTransformPoint(gm.Headquarters.transform.position).normalized;
            Vector2 hqPoint = ScreenOnPlanet(protectedTarget);
            yield return ClickOrderButton(view.StrikeModeButton);
            yield return ClickOrderUi(view.Surface.gameObject, hqPoint);
            Assert.AreSame(near, map.SelectedSilo, "closer eligible silo is preferred");
            yield return ClickOrderButton(view.StrikeConfirmButton);
            Assert.AreEqual(MapStrikeMode.FriendlyWarning, map.StrikeMode);
            Assert.AreEqual(NukeState.Idle, near.State); Assert.AreEqual(NukeState.Idle, far.State);
            StringAssert.Contains("아군 건물", map.StrikeInfo);
            AssertStrikeInfoFits();
            ReadAndSave("p8s3_nuke_friendly_warning");
            // Revalidation must not silently issue through a different silo.
            Assert.IsTrue(gm.Power.Disconnect(nearGenerator, near));
            yield return ClickOrderButton(view.StrikeConfirmButton);
            Assert.AreEqual(MapStrikeMode.Pick, map.StrikeMode); Assert.AreEqual(NukeState.Idle, far.State);
            Assert.AreEqual(startingBalance, gm.Wallet.Balance);
            yield return ClickOrderUi(view.Surface.gameObject, hqPoint);
            Assert.AreSame(far, map.SelectedSilo);
            yield return ClickOrderButton(view.StrikeConfirmButton);
            Assert.AreEqual(MapStrikeMode.FriendlyWarning, map.StrikeMode);
            yield return ClickOrderButton(view.StrikeConfirmButton);
            Assert.AreEqual(NukeState.Warning, far.State); Assert.AreEqual(MapStrikeMode.Off, map.StrikeMode);
            Assert.AreEqual(0, gm.MapMarkers.Entries.Count); Assert.AreEqual(startingBalance, gm.Wallet.Balance);
        }
        [Test]
        public void P8Map_TiltedNorthUsesBodyFixedPrimeMeridianAndPoles()
        {
            Vector3 axis = Quaternion.AngleAxis(23.5f, Vector3.forward)*Vector3.up;
            Assert.AreEqual(Vector2.zero, MapMath.LatitudeLongitude(Vector3.forward, axis));
            Vector3 east = Vector3.Cross(axis, Vector3.forward).normalized;
            Assert.That(MapMath.LatitudeLongitude(east, axis).y, Is.EqualTo(90f).Within(.0001));
            Assert.That(MapMath.LatitudeLongitude(-east, axis).y, Is.EqualTo(-90f).Within(.0001));
            Assert.That(MapMath.LatitudeLongitude(axis, axis).x, Is.EqualTo(90f).Within(.0001));
            Assert.That(MapMath.LatitudeLongitude(-axis, axis).x, Is.EqualTo(-90f).Within(.0001));
            Assert.That(Math.Abs(MapMath.LatitudeLongitude(Vector3.back, axis).y), Is.EqualTo(180f).Within(.0001));
        }
        [UnityTest]
        public IEnumerator P8Map_RadiationBoundaryUsesSurfaceDistanceAndThePlayerSeesExposureTime()
        {
            yield return Setup();
            var map = gm.MapUi; MapView view = map.View;
            SetTargets(2560, 1080);
            map.ToggleStrike();
            Vector3 local = gm.Planet.transform.InverseTransformPoint(gm.Player.transform.position).normalized;
            gm.Radiation.Add(gm.Planet, local);
            gm.MapUi.RefreshNow(); hud.RefreshNow();
            var line = view.Camera.transform.parent.Find("Radiation boundary").GetComponent<LineRenderer>();
            Assert.IsTrue(line.gameObject.activeInHierarchy); Assert.IsTrue(line.loop);
            for (int i = 0; i < line.positionCount; i++)
            {
                Vector3 direction = line.GetPosition(i);
                Assert.That(direction.magnitude, Is.EqualTo(1).Within(.000001f));
                Assert.That(MapMath.SurfaceDistance(local, direction, gm.Planet.Radius),
                    Is.EqualTo(gm.Config.radiation.radius).Within(.005));
            }
            var ttl = view.Rect.Find("MarkerList/Content/Radiation time").GetComponent<Text>();
            StringAssert.Contains("120분", ttl.text);
            yield return null; yield return null;
            var canvas = (RectTransform)hud.Canvas.transform;
            AssertStrikeInfoFits();
            Rect orderPanel = CanvasRect((RectTransform)view.Rect.Find("StrikeOrders"), canvas);
            Assert.IsFalse(orderPanel.Overlaps(CanvasRect(view.ViewportRect, canvas)), "orders and the 21:9 globe are separate");
            Assert.IsFalse(orderPanel.Overlaps(CanvasRect((RectTransform)view.Rect.Find("MarkerList"), canvas)), "orders do not cover the contamination/user rows");
            Color32[] shown = ReadAndSave("p8s3_radiation_map_2560x1080");
            line.enabled = false; yield return null; yield return null;
            Color32[] hidden = ReadPixels();
            Rect viewport = PixelRect(view.ViewportRect, new Vector2Int(2560,1080));
            Assert.Greater(Different(shown, hidden, viewport, 2560, 1080), 0, "the radiation ring itself contributes actual globe pixels");
            line.enabled = true;
            map.Close(); hud.RefreshNow();
            StringAssert.Contains("방사능 경고", hud.Vitals.Content);
            yield return null; yield return null;
            ReadAndSave("p8s3_radiation_hud");
            gm.SetPlayTime(gm.Radiation.Zones[0].ExpiresAt);
            hud.RefreshNow(); StringAssert.DoesNotContain("방사능", hud.Vitals.Content);
            map.Open(); map.RefreshNow();
            Assert.AreEqual(MapStrikeMode.Off, map.StrikeMode, "closing the map cancels coordinate selection");
            Assert.IsFalse(line.gameObject.activeInHierarchy); Assert.IsFalse(ttl.gameObject.activeInHierarchy);
        }
    }
}
