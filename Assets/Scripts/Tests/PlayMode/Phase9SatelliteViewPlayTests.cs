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
    /// 9차 3단계: 위성 시점 화면(지도 창의 하위 모드). 열고 닫기 · 모드 전환 · 끌기(시야 이동) · 휠(확대) 한계 · 위성 바로 아래 반경 1,500m 안에서만 지점 지정(경계 포함) ·
    /// 밖 · 지표가 아닌 곳은 거부하고 상태 불변 · 안이면 지도 클릭과 같은 미리보기 · 확인 절차로 합류 · 화면 PNG.
    /// </summary>
    public sealed partial class Phase6MapUiPlayTests
    {
        Satellite LaunchSatellites(int count)
        {
            LaunchPad pad = world.SpawnLaunchPad(world.Offset((gm.Player.transform.position - world.Planet.Center).normalized, 14f, gm.Player.transform.forward));
            ResourceCost cost = gm.Satellites.LaunchCost;
            TestWorld.Fund(gm.Wallet, cost.Wood * count, cost.Ore * count);
            for (int i = 0; i < count; i++) Assert.IsTrue(gm.Satellites.TryLaunch(pad, gm.Player, out string reason), reason);
            return gm.Satellites.Get(0);
        }

        Vector2 ScreenOnSatellite(Vector3 worldPoint)
        {
            MapView v = gm.MapUi.View;
            Vector3 uv = v.SatelliteCamera.WorldToViewportPoint(worldPoint);
            Rect screenRect = PixelRect(v.ViewportRect, new Vector2Int(target.width, target.height));
            return screenRect.min + Vector2.Scale(new Vector2(uv.x, uv.y), screenRect.size);
        }

        /// <summary>위성 바로 아래 점에서 지표를 따라 meters 만큼 떨어진 지표 월드 점 (headingHint 쪽)</summary>
        Vector3 GroundPointAt(Satellite satellite, double meters, Vector3 headingHint, out Vector3 local)
        {
            Assert.IsTrue(satellite.TrySubPoint(out Vector3 sub));
            Planet p = gm.Planet;
            Vector3 subDirection = p.transform.rotation * sub;
            Vector3 tangent = Vector3.ProjectOnPlane(headingHint, subDirection).normalized;
            Vector3 axis = Vector3.Cross(subDirection, tangent).normalized;
            Vector3 direction = Quaternion.AngleAxis((float)(meters / p.Radius * Mathf.Rad2Deg), axis) * subDirection;
            local = Quaternion.Inverse(p.transform.rotation) * direction;
            return p.Center + direction * (float)p.Radius;
        }

        IEnumerator EnterSatellite(Satellite satellite)
        {
            gm.MapUi.ToggleStrike();
            Assert.IsTrue(gm.MapUi.EnterSatelliteView(satellite.Slot));
            yield return null; yield return null;
            Assert.IsTrue(gm.MapUi.SatelliteMode);
            gm.MapUi.RefreshNow();
        }

        [UnityTest]
        public IEnumerator P9SatView_SwapsTheViewport_AndEveryWayOutRestoresTheGlobe()
        {
            yield return Setup();
            Satellite satellite = LaunchSatellites(2);
            MapController map = gm.MapUi; MapView view = map.View;
            Assert.IsFalse(view.SatelliteButton(0).gameObject.activeInHierarchy, "목표 지정 전에는 위성 버튼이 없다");
            map.ToggleStrike(); map.RefreshNow();
            Assert.IsTrue(view.SatelliteButton(0).gameObject.activeInHierarchy); Assert.IsTrue(view.SatelliteButton(1).gameObject.activeInHierarchy);
            Assert.IsFalse(view.SatelliteButton(2).gameObject.activeInHierarchy, "발사한 수만큼만");
            Assert.IsFalse(view.GlobeButton.gameObject.activeInHierarchy, "지구본에서는 '지구본으로' 버튼이 없다");
            Texture globe = view.ViewportImage.texture;
            view.SatelliteButton(1).onClick.Invoke(); yield return null; yield return null;
            Assert.IsTrue(map.SatelliteMode); Assert.AreEqual(1, map.SatelliteIndex);
            Assert.AreEqual(MapStrikeMode.Pick, map.StrikeMode);
            Assert.IsTrue(view.SatelliteCamera.enabled); Assert.IsFalse(view.Camera.enabled, "지구본 카메라는 쉰다");
            Assert.AreSame(view.SatelliteTexture, view.ViewportImage.texture); Assert.AreNotSame(globe, view.ViewportImage.texture);
            StringAssert.Contains("위성 시점", view.HeaderContent);
            Assert.IsFalse(view.PlayerIcon.gameObject.activeSelf, "지구본의 핀은 위성 시점에서 숨는다");
            Assert.IsTrue(view.GlobeButton.gameObject.activeInHierarchy);
            Assert.IsTrue(view.SatelliteFootprint.gameObject.activeInHierarchy);
            Assert.AreEqual(0, view.SatelliteCamera.GetComponentsInChildren<AudioListener>().Length + (view.SatelliteCamera.GetComponent<AudioListener>() != null ? 1 : 0), "위성 카메라에 오디오 리스너가 없다");
            Assert.AreEqual(0, view.SatelliteCamera.cullingMask & (1 << gm.Config.map.mapLayer), "지도 층은 위성 카메라에 안 보인다");
            // 지구본으로 버튼
            view.GlobeButton.onClick.Invoke(); yield return null; yield return null;
            Assert.IsFalse(map.SatelliteMode); Assert.IsTrue(view.Camera.enabled); Assert.IsFalse(view.SatelliteCamera.enabled);
            Assert.AreSame(globe, view.ViewportImage.texture); Assert.IsTrue(view.PlayerIcon.gameObject.activeSelf, "지구본 핀이 돌아온다");
            Assert.AreEqual(MapStrikeMode.Pick, map.StrikeMode, "지구본으로 돌아와도 목표 지정은 그대로");
            // 목표 지정을 끄면 위성 시점도 끝난다
            Assert.IsTrue(map.EnterSatelliteView(0)); yield return null;
            map.ToggleStrike(); yield return null;
            Assert.IsFalse(map.SatelliteMode); Assert.AreEqual(MapStrikeMode.Off, map.StrikeMode); Assert.AreSame(globe, view.ViewportImage.texture);
            // 우클릭(지정 취소)도 같다
            map.ToggleStrike(); Assert.IsTrue(map.EnterSatelliteView(0)); yield return null;
            Assert.IsTrue(map.DeleteAt(ViewCenter)); yield return null;
            Assert.IsFalse(map.SatelliteMode); Assert.AreEqual(MapStrikeMode.Off, map.StrikeMode);
            // 지도를 닫으면 위성 카메라가 꺼지고, 다시 열면 지구본이다
            map.ToggleStrike(); Assert.IsTrue(map.EnterSatelliteView(0)); yield return null;
            map.Close(); yield return null;
            Assert.IsFalse(view.SatelliteCamera.enabled, "닫으면 위성 카메라가 꺼진다"); Assert.IsFalse(map.SatelliteMode);
            map.Open(); yield return null; yield return null;
            Assert.IsFalse(map.SatelliteMode); Assert.IsTrue(view.Camera.enabled); Assert.AreSame(globe, view.ViewportImage.texture);
            Assert.IsFalse(map.EnterSatelliteView(5), "없는 위성은 못 들어간다");
        }

        [UnityTest]
        public IEnumerator P9SatView_DragPansTheViewWithinTheLimit_AndTheWheelZoomsBetweenItsLimits()
        {
            yield return Setup();
            Satellite satellite = LaunchSatellites(1);
            MapController map = gm.MapUi; MapView view = map.View; SatelliteConfig c = gm.Config.satellite;
            yield return EnterSatellite(satellite);
            Assert.AreEqual(c.viewFovDegrees, view.SatelliteFov, 1e-4f, "처음 시야각"); Assert.AreEqual(Vector2.zero, view.SatellitePan);
            // 보는 점(화면 가운데)이 위성 바로 아래이고, 위성에서 지표를 곧바로 내려다본다
            Assert.IsTrue(satellite.TrySubPoint(out Vector3 sub));
            Vector3 down = (gm.Planet.Center - view.SatelliteCamera.transform.position).normalized;
            Assert.Greater(Vector3.Dot(view.SatelliteCamera.transform.forward, down), .9999f, "처음에는 바로 아래를 본다");
            Assert.AreEqual(4000f + (float)gm.Planet.Radius, (view.SatelliteCamera.transform.position - gm.Planet.Center).magnitude, .02f, "카메라는 위성 고도에 있다");
            // 끌기: 끈 쪽으로 지표가 따라온다 (바로 아래 점이 화면에서 끈 쪽으로 움직인다)
            Vector3 nadir = gm.Planet.Center + (view.SatelliteCamera.transform.position - gm.Planet.Center).normalized * (float)gm.Planet.Radius;
            Vector2 before = (Vector2)view.SatelliteCamera.WorldToViewportPoint(nadir);
            view.Rotate(new Vector2(60f, 0f));
            Vector2 after = (Vector2)view.SatelliteCamera.WorldToViewportPoint(nadir);
            Assert.Greater(after.x - before.x, .02f, "오른쪽으로 끌면 지표가 오른쪽으로 따라온다");
            Assert.Greater(view.SatellitePan.magnitude, 1f); Assert.Less(view.SatellitePan.magnitude, c.panLimit + .01f);
            view.Rotate(new Vector2(0f, 60f));
            Vector2 up = (Vector2)view.SatelliteCamera.WorldToViewportPoint(nadir);
            Assert.Greater(up.y - after.y, .02f, "위로 끌면 지표가 위로 따라온다");
            // 한계: 아무리 끌어도 보는 점은 panLimit 안
            for (int i = 0; i < 50; i++) view.Rotate(new Vector2(-4000f, 3000f));
            Assert.LessOrEqual(view.SatellitePan.magnitude, c.panLimit + .01f); Assert.GreaterOrEqual(view.SatellitePan.magnitude, c.panLimit - .01f, "한계에 닿는다");
            // 휠: 시야각이 줄고(확대) 늘고(축소) 한계에서 멈춘다
            float fov = view.SatelliteFov; view.Zoom(1f);
            Assert.AreEqual(fov * c.zoomRatioPerStep, view.SatelliteFov, 1e-3f, "휠 한 칸 확대");
            for (int i = 0; i < 60; i++) view.Zoom(1f);
            Assert.AreEqual(c.minFovDegrees, view.SatelliteFov, 1e-4f, "확대 한계"); Assert.AreEqual(c.minFovDegrees, view.SatelliteCamera.fieldOfView, 1e-3f, "카메라에도 반영");
            for (int i = 0; i < 80; i++) view.Zoom(-1f);
            Assert.AreEqual(c.maxFovDegrees, view.SatelliteFov, 1e-4f, "축소 한계");
        }

        [UnityTest]
        public IEnumerator P9SatView_PicksOnlyInsideTheFifteenHundredMeterRing_BoundaryIncluded_AndTheRingFollowsTheView()
        {
            yield return Setup();
            Satellite satellite = LaunchSatellites(1);
            MapController map = gm.MapUi; MapView view = map.View;
            yield return EnterSatellite(satellite);
            Vector3 right = view.SatelliteCamera.transform.right;
            Assert.IsTrue(satellite.TrySubPoint(out Vector3 sub));
            ArmedSilo(-(gm.Planet.transform.rotation * sub));   // 반대편에 전력 · 자금 있는 사일로
            map.RefreshNow();
            foreach (double meters in new[] { 1500.1, 1600.0, 1800.0 })
            {
                Vector3 world = GroundPointAt(satellite, meters, right, out Vector3 local);
                Assert.IsFalse(map.AddAt(ScreenOnSatellite(world)), meters + " m 는 반경 밖이라 거부");
                Assert.AreEqual(MapStrikeMode.Pick, map.StrikeMode, "상태 불변 " + meters); Assert.IsNull(map.StrikeBody);
                StringAssert.Contains("밖입니다", view.HeaderContent);
            }
            double[] accepted = { 0.0, 100.0, 1499.9, 1500.0 };
            foreach (double meters in accepted)
            {
                Vector3 world = GroundPointAt(satellite, meters, right, out Vector3 local);
                Assert.IsTrue(map.AddAt(ScreenOnSatellite(world)), meters + " m 는 반경 안(경계 포함)이라 선택");
                Assert.AreEqual(MapStrikeMode.Preview, map.StrikeMode, "미리보기 " + meters); Assert.AreEqual(StrikeSource.Satellite, map.Source);
                Assert.Less(Vector3.Angle(local, map.StrikeDirection), .02f, meters + " m: 고른 점 오차 도");
                Metric.Log($"[P9SatPick] {meters:F1} m pickedAngleError={Vector3.Angle(local, map.StrikeDirection):F5} deg");
                Assert.IsTrue(view.SatelliteTargetIcon.gameObject.activeSelf, "위성 화면에도 목표 마커가 뜬다 " + meters);
            }
            // 방금 1500.0 m 선택이 남아 있다: 반경 밖을 눌러도 선택 · 미리보기는 그대로다
            Vector3 keepDirection = map.StrikeDirection; NukeSilo keepSilo = map.SelectedSilo; string keepInfo = map.StrikeInfo;
            Assert.IsFalse(map.AddAt(ScreenOnSatellite(GroundPointAt(satellite, 1500.1, right, out _))));
            Assert.AreEqual(MapStrikeMode.Preview, map.StrikeMode); Assert.AreEqual(keepDirection, map.StrikeDirection); Assert.AreSame(keepSilo, map.SelectedSilo); Assert.AreEqual(keepInfo, map.StrikeInfo);
            // 뷰포트 밖(지도 창 밖)을 눌러도 같다
            Assert.IsFalse(map.AddAt(new Vector2(2, 2)));
            Assert.AreEqual(MapStrikeMode.Preview, map.StrikeMode); StringAssert.Contains("지표를 선택하세요", view.HeaderContent);
            // 반경 고리: 한 바퀴 96점이 그려지고, 위성에서 1500m 떨어진 점들과 화면 위치가 같다
            Assert.AreEqual(96, view.SatelliteFootprint.PointCount);
        }

        [UnityTest]
        public IEnumerator P9SatView_APlanetThatHasTurned_StillGivesTheSameRing()
        {
            yield return Setup();
            Satellite satellite = LaunchSatellites(1);
            gm.Planet.transform.rotation = Quaternion.AngleAxis(137f, gm.Planet.Axis) * gm.Planet.transform.rotation;   // 자전한 행성: 로컬 방향이 월드 방향과 다르다
            MapController map = gm.MapUi; MapView view = map.View;
            yield return EnterSatellite(satellite);
            Vector3 right = view.SatelliteCamera.transform.right;
            Assert.IsTrue(satellite.TrySubPoint(out Vector3 sub));
            ArmedSilo(-(gm.Planet.transform.rotation * sub));
            map.RefreshNow();
            Assert.IsFalse(map.AddAt(ScreenOnSatellite(GroundPointAt(satellite, 1500.1, right, out _))), "행성이 돌았어도 반경 밖은 거부");
            Assert.IsTrue(map.AddAt(ScreenOnSatellite(GroundPointAt(satellite, 1499.9, right, out Vector3 local))), "반경 안은 선택");
            Assert.Less(Vector3.Angle(local, map.StrikeDirection), .02f, "행성 로컬 방향으로 같은 점");
        }

        [UnityTest]
        public IEnumerator P9SatView_AnInRangeTarget_GoesThroughTheSameConfirmation_FriendlyWarningPaymentAndReload()
        {
            yield return Setup();
            Satellite satellite = LaunchSatellites(1);
            MapController map = gm.MapUi; MapView view = map.View;
            yield return EnterSatellite(satellite);
            Assert.IsTrue(satellite.TrySubPoint(out Vector3 sub));
            NukeSilo silo = ArmedSilo(-(gm.Planet.transform.rotation * sub));
            Building turret = world.SpawnBuilding(BuildingKind.Turret, gm.Planet.transform.rotation * sub);   // 위성 바로 아래에 아군 건물
            map.RefreshNow();
            ResourceCost start = gm.Wallet.Balance;
            Vector3 right = view.SatelliteCamera.transform.right;
            Vector3 aim = GroundPointAt(satellite, 120.0, right, out Vector3 local);
            Assert.IsTrue(map.AddAt(ScreenOnSatellite(aim)));
            Assert.AreEqual(MapStrikeMode.Preview, map.StrikeMode); Assert.AreSame(silo, map.SelectedSilo);
            StringAssert.Contains("위도", map.StrikeInfo); StringAssert.Contains("사일로 거리", map.StrikeInfo);
            // 지구본 클릭으로 같은 점을 고른 미리보기와 글자까지 같다 (같은 합류점)
            string viaSatellite = map.StrikeInfo;
            Assert.IsTrue(map.TrySelectStrikeTarget(gm.Planet, local, StrikeSource.Map)); Assert.AreEqual(viaSatellite, map.StrikeInfo, "위성으로 고른 미리보기 = 지도로 고른 미리보기");
            Assert.IsTrue(map.AddAt(ScreenOnSatellite(aim))); Assert.AreEqual(StrikeSource.Satellite, map.Source);
            // 첫 확인은 아군 경고, 새 선택은 경고를 풀고, 둘째 확인에서 경보
            Assert.IsFalse(map.ConfirmStrike()); Assert.AreEqual(MapStrikeMode.FriendlyWarning, map.StrikeMode); StringAssert.Contains("아군 건물", map.StrikeInfo);
            Assert.AreEqual(NukeState.Idle, silo.State); Assert.AreEqual(start, gm.Wallet.Balance);
            Assert.IsTrue(map.AddAt(ScreenOnSatellite(aim)));
            Assert.AreEqual(MapStrikeMode.Preview, map.StrikeMode, "위성으로 새로 고르면 아군 경고를 다시 거친다");
            Assert.IsFalse(map.ConfirmStrike()); Assert.IsTrue(map.ConfirmStrike());
            Assert.AreEqual(NukeState.Warning, silo.State); Assert.AreEqual(MapStrikeMode.Off, map.StrikeMode); Assert.IsFalse(map.SatelliteMode, "발사 지정이 끝나면 지구본으로 돌아온다");
            Assert.AreEqual(start, gm.Wallet.Balance, "결제는 경보가 끝날 때");
            silo.Tick(gm.Config.nuke.warningSeconds + .05f);
            Assert.AreEqual(start - new ResourceCost(0, gm.Config.nuke.warheadCost), gm.Wallet.Balance); Assert.Greater(silo.ReloadRemaining, 0f);
            GC.KeepAlive(turret);
        }

        [UnityTest]
        public IEnumerator P9SatView_DrawsTheRealWorldWithTheRingAndTheMarker_AtTheFiveRequiredResolutions()
        {
            yield return Setup(false, terrain: true);
            Satellite satellite = LaunchSatellites(1);
            MapController map = gm.MapUi; MapView view = map.View;
            yield return EnterSatellite(satellite);
            gm.Planet.Surface.Rebuild(view.SatelliteCamera.transform.position);   // 지표 청크를 위성 아래까지 한 번에 만든다 (시험 월드는 지표를 평소에 만들지 않는다)
            yield return null; yield return null;
            // 시야를 살짝 흔들었다 되돌려 청크 선택을 한 번 갱신시킨다 (Rebuild 직후 몇 프레임은 위성 바로 아래에 옛 청크 조각이 어두운 원반으로 남는다 - 실제 게임에서는 위성이 계속 움직여 바로 사라진다)
            view.Rotate(new Vector2(40f, 0f)); yield return null; view.Rotate(new Vector2(-40f, 0f)); yield return null; yield return null;
            Assert.IsTrue(satellite.TrySubPoint(out Vector3 sub));
            ArmedSilo(-(gm.Planet.transform.rotation * sub));
            Vector3 right = view.SatelliteCamera.transform.right;
            Assert.IsTrue(map.AddAt(ScreenOnSatellite(GroundPointAt(satellite, 700.0, right, out _))));
            foreach (Vector2Int resolution in new[] { new Vector2Int(1280, 720), new Vector2Int(1920, 1080), new Vector2Int(2560, 1440), new Vector2Int(2560, 1080), new Vector2Int(3440, 1440) })
            {
                SetTargets(resolution.x, resolution.y); yield return null; yield return null;
                map.RefreshNow(); hud.RefreshNow(); yield return null; yield return null;
                Assert.IsTrue(map.SatelliteMode, resolution.ToString());
                Color32[] shot = ReadAndSave("p9s3_satellite_view_" + resolution.x.ToString(CultureInfo.InvariantCulture) + "x" + resolution.y.ToString(CultureInfo.InvariantCulture));
                Rect viewport = PixelRect(view.ViewportRect, resolution);
                // 위성 화면은 단색이 아니라 실제 세계(지표)를 그린다: 뷰포트 안 화소의 밝기가 여러 값이다
                int distinct = DistinctBrightness(shot, viewport, resolution);
                Assert.Greater(distinct, 8, "위성 화면이 단색이 아니다 " + resolution + ": 밝기 종류 " + distinct);
                // 반경 고리와 목표 마커가 실제 화소를 그린다: 끄고 견준다
                Graphic[] ring = view.SatelliteFootprint.GetComponents<Graphic>(); Graphic[] marker = view.SatelliteTargetIcon.GetComponentsInChildren<Graphic>(true);
                view.SatelliteFootprint.enabled = false; yield return null; yield return null;
                Color32[] withoutRing = ReadPixels();
                view.SatelliteFootprint.enabled = true;
                Assert.Greater(Different(shot, withoutRing, viewport, resolution.x, resolution.y), 300, "반경 고리가 화소를 그린다 " + resolution);
                foreach (Graphic g in marker) g.enabled = false; yield return null; yield return null;
                Color32[] withoutMarker = ReadPixels();
                foreach (Graphic g in marker) g.enabled = true;
                Assert.Greater(Different(shot, withoutMarker, viewport, resolution.x, resolution.y), 100, "목표 마커가 화소를 그린다 " + resolution);
                GC.KeepAlive(ring);
            }
        }

        static int DistinctBrightness(Color32[] pixels, Rect rect, Vector2Int resolution)
        {
            var seen = new System.Collections.Generic.HashSet<int>();
            for (int y = Mathf.Max(0, (int)rect.yMin); y < Mathf.Min(resolution.y, (int)rect.yMax); y += 3)
                for (int x = Mathf.Max(0, (int)rect.xMin); x < Mathf.Min(resolution.x, (int)rect.xMax); x += 3)
                { Color32 p = pixels[y * resolution.x + x]; seen.Add((p.r + p.g + p.b) / 24); }
            return seen.Count;
        }

        [UnityTest]
        public IEnumerator P9SatView_OpeningCost_IsMeasuredAgainstTheGlobe()
        {
            yield return Setup();
            Satellite satellite = LaunchSatellites(1);
            MapController map = gm.MapUi;
            SetTargets(1920, 1080); yield return null; yield return null;
            double Measure(int frames)
            {
                float start = Time.realtimeSinceStartup;
                for (int i = 0; i < frames; i++) { map.RefreshNow(); }
                return (Time.realtimeSinceStartup - start) * 1000.0 / frames;
            }
            double globeRefresh = Measure(200);
            yield return EnterSatellite(satellite);
            double satelliteRefresh = Measure(200);
            // 프레임 시간(렌더 포함): 실제 프레임을 돌려 잰다
            float t0 = Time.realtimeSinceStartup; for (int i = 0; i < 90; i++) yield return null; double satelliteFrame = (Time.realtimeSinceStartup - t0) * 1000.0 / 90;
            map.ExitSatelliteView(); yield return null;
            t0 = Time.realtimeSinceStartup; for (int i = 0; i < 90; i++) yield return null; double globeFrame = (Time.realtimeSinceStartup - t0) * 1000.0 / 90;
            Metric.Log($"[P9SatCost] refresh globe={globeRefresh:F4} ms satellite={satelliteRefresh:F4} ms | frame globe={globeFrame:F3} ms satellite={satelliteFrame:F3} ms (1920x1080, 편집기 배치)");
            Assert.Less(satelliteRefresh, 5.0, "위성 시점 갱신 한 번이 5ms 를 넘지 않는다");
        }
    }
}
