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
    /// 9차 3단계: HUD(상태 패널 현재 천체 줄 오른쪽)에 플레이어의 위도 · 경도가 늘 보인다. 기준은 핵 목표 미리보기와 같다
    /// (<see cref="MapMath.LatitudeLongitude"/>: 본초자오선 = 천체 로컬 forward 를 북축에 투영한 방향, +경도 = 북 x 본초자오선 쪽). 행성이 아니면 천체 이름.
    /// </summary>
    public sealed class Phase9CoordinateHudPlayTests
    {
        TestWorld world;
        HudView hud;
        GameManager Gm => world.Gm;

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            GameInput.ResetToDevice();
            HudShipTestUtil.DestroyShip(world);
            world?.Dispose();
        }

        IEnumerator Setup(float spin = 0f, bool asteroids = true)
        {
            world = TestWorld.Create(null, withPlayer: true, asteroids: asteroids);
            world.Planet.RotationSpeedDeg = spin;
            GameInput.Source = new FakeInput();
            world.CreateCamera();
            var go = new GameObject("HUD (Test)");
            world.Track(go);
            hud = go.AddComponent<HudView>();
            yield return null; yield return null;
            Assert.IsNotNull(hud.Status);
        }

        /// <summary>독립 오라클: (위도, 경도)에서 천체 로컬 방향을 Unity 회전으로 만든다. 본초자오선 m 을 북축 n 둘레로 경도만큼 돌리고(+경도 = n x m 쪽), 그 점에서 북쪽으로 위도만큼 들어 올린다.</summary>
        static Vector3 OracleDirection(Vector3 north, float latitude, float longitude)
        {
            Vector3 n = north.normalized;
            Vector3 meridian = Vector3.ProjectOnPlane(Vector3.forward, n);
            if (meridian.sqrMagnitude < 1e-8f) meridian = Vector3.ProjectOnPlane(Vector3.right, n);
            meridian.Normalize();
            Vector3 rotated = Quaternion.AngleAxis(longitude, n) * meridian;
            Vector3 lift = Vector3.Cross(rotated, n);
            return (Quaternion.AngleAxis(latitude, lift) * rotated).normalized;
        }

        static void Parse(string content, out float latitude, out float longitude)
        {
            // "위도 12.34°  경도 -56.78°"
            Assert.IsTrue(content.StartsWith("위도 ") && content.Contains("°  경도 ") && content.EndsWith("°"), "형식: " + content);
            int split = content.IndexOf("°  경도 ", StringComparison.Ordinal);
            latitude = float.Parse(content.Substring(3, split - 3), CultureInfo.InvariantCulture);
            longitude = float.Parse(content.Substring(split + "°  경도 ".Length, content.Length - split - "°  경도 ".Length - 1), CultureInfo.InvariantCulture);
        }

        [UnityTest]
        public IEnumerator TheBox_ShowsTheLatitudeAndLongitudeOfEveryPointOnATiltedPlanet_WithinHalfAHundredthOfADegree()
        {
            yield return Setup();
            Vector3 north = Gm.Planet.transform.InverseTransformDirection(Gm.Planet.Axis);
            var samples = new (float lat, float lon)[] { (0f, 0f), (10f, 20f), (-35.5f, 120.25f), (60f, -170f), (-80f, 45f), (89f, 10f), (-89f, -10f), (0f, 179f), (0f, -179f), (45f, 90f), (-45f, -90f), (23.5f, 0f) };
            foreach ((float lat, float lon) in samples)
            {
                Vector3 local = OracleDirection(north, lat, lon);
                Gm.Player.EnterBody(Gm.Planet, local);
                hud.RefreshNow();
                Assert.IsTrue(hud.Status.CoordinatesShown, lat + "," + lon);
                Parse(hud.Status.CoordinatesContent, out float shownLat, out float shownLon);
                Assert.AreEqual(lat, shownLat, .0051f, "위도 " + lat + "," + lon);
                Assert.AreEqual(0f, Mathf.Abs(Mathf.DeltaAngle(lon, shownLon)), .0051f, "경도 " + lat + "," + lon);
            }
        }

        [UnityTest]
        public IEnumerator TheBox_UsesTheSameReferenceAsTheNuclearPreview()
        {
            yield return Setup();
            Vector3 north = Gm.Planet.transform.InverseTransformDirection(Gm.Planet.Axis);
            Vector3 local = OracleDirection(north, -12.34f, 56.78f);
            Gm.Player.EnterBody(Gm.Planet, local);
            hud.RefreshNow();
            Vector2 preview = MapMath.LatitudeLongitude(local, north);
            Parse(hud.Status.CoordinatesContent, out float lat, out float lon);
            Assert.AreEqual(preview.x, lat, .0051f); Assert.AreEqual(preview.y, lon, .0051f);
        }

        [UnityTest]
        public IEnumerator ASpinningPlanet_DoesNotChangeWhatAStandingPlayerSees_AndWritesNothing()
        {
            yield return Setup(spin: 0.8f);
            Vector3 north = Gm.Planet.transform.InverseTransformDirection(Gm.Planet.Axis);
            Gm.Player.EnterBody(Gm.Planet, OracleDirection(north, 30f, 40f));
            hud.RefreshNow();
            string first = hud.Status.CoordinatesContent;
            int writes = hud.Status.CoordinateWriteCount;
            Time.captureDeltaTime = 1f / 60f;
            for (int i = 0; i < 180; i++) { yield return null; hud.RefreshNow(); }
            Assert.Greater(Quaternion.Angle(Quaternion.identity, Gm.Planet.transform.rotation), 1f, "행성이 실제로 돌았다");
            Assert.AreEqual(first, hud.Status.CoordinatesContent, "서 있으면 표시는 그대로");
            Assert.AreEqual(writes, hud.Status.CoordinateWriteCount, "문자열을 다시 만들지 않았다");
        }

        [UnityTest]
        public IEnumerator TheSteadyState_AllocatesNothing_AndAWobbleOnARoundingEdgeWritesAtMostOnce()
        {
            yield return Setup();
            Vector3 north = Gm.Planet.transform.InverseTransformDirection(Gm.Planet.Axis);
            Gm.Player.EnterBody(Gm.Planet, OracleDirection(north, 12.345f, 20.005f));
            hud.RefreshNow(); hud.RefreshNow();
            Assert.AreEqual(0L, HudAllocationPlayTests.MeasureMinBytes(1000, hud.RefreshNow), "정지한 플레이어의 좌표 표시는 정상 상태 할당 0");
            // 반올림 경계(12.345) 위에서 ±0.0004도(약 4cm)씩 흔들려도 글자는 거의 다시 쓰이지 않는다
            int writes = hud.Status.CoordinateWriteCount;
            for (int i = 0; i < 400; i++)
            {
                float wobble = (i % 2 == 0 ? 1f : -1f) * .0004f;
                Gm.Player.EnterBody(Gm.Planet, OracleDirection(north, 12.345f + wobble, 20.005f - wobble));
                hud.RefreshNow();
            }
            Assert.LessOrEqual(hud.Status.CoordinateWriteCount - writes, 1, "경계에서 깜박이지 않는다 (히스테리시스)");
        }

        [UnityTest]
        public IEnumerator Walking_RewritesTheTextOnlyWhenTheShownHundredthChanges()
        {
            yield return Setup();
            Vector3 north = Gm.Planet.transform.InverseTransformDirection(Gm.Planet.Axis);
            Gm.Player.EnterBody(Gm.Planet, OracleDirection(north, 20f, 20f));
            hud.RefreshNow();
            int writes = hud.Status.CoordinateWriteCount;
            // 0.001도(약 10cm)씩 40번 = 0.04도 이동: 표시 단위(0.01도)가 4~5번 바뀐다. 단계마다 한 번만 쓴다.
            for (int i = 1; i <= 40; i++)
            {
                Gm.Player.EnterBody(Gm.Planet, OracleDirection(north, 20f + .001f * i, 20f));
                hud.RefreshNow();
            }
            int changes = hud.Status.CoordinateWriteCount - writes;
            Assert.GreaterOrEqual(changes, 3); Assert.LessOrEqual(changes, 6, "0.04도 이동에 쓰기 " + changes + "번");
        }

        [UnityTest]
        public IEnumerator OffThePlanet_TheBoxNamesTheBody_AndNothingShowsWithoutAPlayer()
        {
            yield return Setup();
            Asteroid asteroid = null;
            foreach (Asteroid a in Gm.Asteroids) { asteroid = a; break; }
            Assert.IsNotNull(asteroid);
            Gm.Player.EnterBody(asteroid, Vector3.up);
            hud.RefreshNow();
            Assert.IsTrue(hud.Status.CoordinatesShown);
            Assert.AreEqual(asteroid.DisplayName, hud.Status.CoordinatesContent, "행성이 아니면 천체 이름");
            Gm.Player.EnterBody(Gm.Planet, Vector3.up);
            hud.RefreshNow();
            StringAssert.StartsWith("위도 ", hud.Status.CoordinatesContent);
            Gm.PlayerHealth.TakeHit(Gm.PlayerHealth.MaxHitPoints + 1f);
            hud.RefreshNow();
            Assert.IsFalse(hud.Status.CoordinatesShown, "플레이어가 없으면 숨는다");
        }

        [UnityTest]
        public IEnumerator ThePoleAndTheDateLine_AreWellFormed_AndNeverShowANegativeZero()
        {
            yield return Setup();
            Vector3 north = Gm.Planet.transform.InverseTransformDirection(Gm.Planet.Axis);
            Gm.Player.EnterBody(Gm.Planet, north);
            hud.RefreshNow();
            StringAssert.Contains("위도 90.00°", hud.Status.CoordinatesContent);
            StringAssert.Contains("경도 0.00°", hud.Status.CoordinatesContent);
            StringAssert.DoesNotContain("-0.00", hud.Status.CoordinatesContent);
            Gm.Player.EnterBody(Gm.Planet, OracleDirection(north, 0f, 0f));
            hud.RefreshNow();
            StringAssert.DoesNotContain("-0.00", hud.Status.CoordinatesContent);
        }

        [UnityTest]
        public IEnumerator TheBox_FitsInsideTheStatusPanel_NextToTheBodyName_AtTheWorstCaseWidth()
        {
            yield return Setup();
            Vector3 north = Gm.Planet.transform.InverseTransformDirection(Gm.Planet.Axis);
            Gm.Player.EnterBody(Gm.Planet, OracleDirection(north, -88.88f, -178.88f));
            hud.RefreshNow(); hud.RefreshNow();
            Text location = hud.Status.RowLabel(0); Text box = hud.Status.CoordinatesLabel;
            float needed = location.preferredWidth + box.preferredWidth + 8f;
            RectTransform rect = hud.Status.Rect;
            Assert.LessOrEqual(needed, rect.rect.width - Gm.Config.hud.statusSidePadding + .5f, "두 글자가 서로 겹치지 않고 패널 안에 들어간다: 필요 " + needed + " / 패널 " + rect.rect.width);
            Assert.LessOrEqual(box.preferredWidth, box.rectTransform.rect.width + .5f);
            Assert.AreEqual(location.rectTransform.anchoredPosition.y, box.rectTransform.anchoredPosition.y, .01f, "같은 줄");
        }
    }
}
