using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>9차 3단계: 위도 · 경도 입력 해석과 역변환 (순수 함수).</summary>
    public sealed class Phase9CoordinateMathTests
    {
        [TestCase("0", 0.0)]
        [TestCase("-0", 0.0)]
        [TestCase("12.3456", 12.3456)]
        [TestCase("  45 ", 45.0)]
        [TestCase("90", 90.0)]
        [TestCase("-90", -90.0)]
        [TestCase("+30.5", 30.5)]
        [TestCase("30,5", 30.5)]
        [TestCase(".5", 0.5)]
        [TestCase("5.", 5.0)]
        public void Latitude_AcceptsPlainNumbersIncludingTheBounds(string text, double expected)
        {
            Assert.IsTrue(CoordinateMath.TryParseAngle(text, -90, 90, out double value), text);
            Assert.AreEqual(expected, value, 1e-9);
        }

        [TestCase("")]
        [TestCase("   ")]
        [TestCase(null)]
        [TestCase("abc")]
        [TestCase("91")]
        [TestCase("-91")]
        [TestCase("90.0000001")]
        [TestCase("-90.0000001")]
        [TestCase("1e1")]
        [TestCase("1.2.3")]
        [TestCase("--5")]
        [TestCase("5-")]
        [TestCase("-")]
        [TestCase(".")]
        [TestCase("NaN")]
        [TestCase("Infinity")]
        [TestCase("∞")]
        [TestCase("1 2")]
        [TestCase("1,000.5")]
        [TestCase("12345678901234567")]
        public void Latitude_RejectsEverythingElse(string text)
        {
            Assert.IsFalse(CoordinateMath.TryParseAngle(text, -90, 90, out double value), "'" + text + "' 는 거부");
            Assert.AreEqual(0.0, value);
        }

        [Test]
        public void Longitude_RangeIsPlusMinus180_AndTheTwoFieldsReportTheRightReason()
        {
            Assert.IsTrue(CoordinateMath.TryParseLatitudeLongitude("90", "180", out float lat, out float lon, out string error)); Assert.AreEqual(90f, lat); Assert.AreEqual(180f, lon); Assert.AreEqual(string.Empty, error);
            Assert.IsTrue(CoordinateMath.TryParseLatitudeLongitude("-90", "-180", out lat, out lon, out error)); Assert.AreEqual(-180f, lon);
            Assert.IsFalse(CoordinateMath.TryParseLatitudeLongitude("0", "181", out _, out _, out error)); Assert.AreEqual(CoordinateMath.LongitudeRangeMessage, error);
            Assert.IsFalse(CoordinateMath.TryParseLatitudeLongitude("91", "0", out _, out _, out error)); Assert.AreEqual(CoordinateMath.LatitudeRangeMessage, error);
            Assert.IsFalse(CoordinateMath.TryParseLatitudeLongitude("", "0", out _, out _, out error)); Assert.AreEqual(CoordinateMath.MissingMessage, error);
            Assert.IsFalse(CoordinateMath.TryParseLatitudeLongitude("0", " ", out _, out _, out error)); Assert.AreEqual(CoordinateMath.MissingMessage, error);
            Assert.IsFalse(CoordinateMath.TryParseLatitudeLongitude("x", "y", out _, out _, out error)); Assert.AreEqual(CoordinateMath.LatitudeNumberMessage, error, "위도부터 본다");
        }

        [Test]
        public void BodyCoordinates_FollowThePointNotTheSpin_OnATiltedAxis_AndRejectTheCenter()
        {
            Vector3 axis = (Quaternion.AngleAxis(23.5f, Vector3.forward) * Vector3.up).normalized;
            var center = new DVec3(100.0, -200.0, 300.0);
            var samples = new (float lat, float lon)[] { (0f, 0f), (10f, 20f), (-35.5f, 120.25f), (60f, -170f), (-80f, 45f), (23.5f, 179f), (-23.5f, -179f) };
            foreach (float spin in new[] { 0f, 33f, 170f, -80f, 359f })
            {
                Quaternion rotation = Quaternion.AngleAxis(spin, axis);
                Vector3 north = Quaternion.Inverse(rotation) * axis;
                foreach ((float lat, float lon) in samples)
                {
                    Vector3 local = CoordinateMath.DirectionFromLatitudeLongitude(lat, lon, north);
                    DVec3 world = center + DVec3.From(rotation * local) * 6000.0;     // 지표 위의 점 (천체가 spin 도 돌아 있다)
                    Assert.IsTrue(CoordinateMath.TryBodyCoordinates(world, center, rotation, axis, out float shownLat, out float shownLon), spin + " " + lat + "," + lon);
                    Assert.AreEqual(lat, shownLat, 2e-3f, "위도 spin " + spin);
                    Assert.AreEqual(0f, Mathf.Abs(Mathf.DeltaAngle(lon, shownLon)), 2e-3f, "경도 spin " + spin);
                    // 고도가 있어도(우주선 · 점프) 같은 방향이면 같은 위도 · 경도다
                    DVec3 high = center + DVec3.From(rotation * local) * 6050.0;
                    Assert.IsTrue(CoordinateMath.TryBodyCoordinates(high, center, rotation, axis, out float highLat, out float highLon));
                    Assert.AreEqual(shownLat, highLat, 1e-4f); Assert.AreEqual(shownLon, highLon, 1e-3f);
                }
            }
            Assert.IsFalse(CoordinateMath.TryBodyCoordinates(center, center, Quaternion.identity, axis, out _, out _), "중심과 겹치면 방향이 없다");
            Assert.IsFalse(CoordinateMath.TryBodyCoordinates(center + new DVec3(1, 0, 0), center, Quaternion.identity, Vector3.zero, out _, out _), "북축이 없다");
        }

        [Test]
        public void TheInverse_RoundTripsWithLatitudeLongitude_OnTiltedAxes_AndAtThePolesAndTheDateLine()
        {
            var random = new System.Random(5);
            Vector3[] axes = { Vector3.up, new Vector3(0f, Mathf.Cos(23.5f * Mathf.Deg2Rad), Mathf.Sin(23.5f * Mathf.Deg2Rad)), new Vector3(.3f, .8f, -.5f).normalized, Vector3.forward, Vector3.right };
            foreach (Vector3 axis in axes)
                for (int i = 0; i < 400; i++)
                {
                    float lat = (float)(random.NextDouble() * 178 - 89), lon = (float)(random.NextDouble() * 358 - 179);
                    Vector3 direction = CoordinateMath.DirectionFromLatitudeLongitude(lat, lon, axis);
                    Assert.AreEqual(1f, direction.magnitude, 1e-5f);
                    Vector2 back = MapMath.LatitudeLongitude(direction, axis);
                    Assert.AreEqual(lat, back.x, 2e-4f, "위도 axis " + axis + " (" + lat + ", " + lon + ")");
                    Assert.AreEqual(lon, back.y, 2e-3f, "경도 axis " + axis + " (" + lat + ", " + lon + ")");
                }
            // 극: 경도는 의미가 없고 0 이다
            Vector3 pole = CoordinateMath.DirectionFromLatitudeLongitude(90f, 123f, Vector3.up);
            Assert.AreEqual(0f, (pole - Vector3.up).magnitude, 1e-5f);
            Assert.AreEqual(0f, MapMath.LatitudeLongitude(pole, Vector3.up).y);
            // 날짜변경선: 180 과 -180 은 같은 점이다
            Assert.AreEqual(0f, (CoordinateMath.DirectionFromLatitudeLongitude(10f, 180f, Vector3.up) - CoordinateMath.DirectionFromLatitudeLongitude(10f, -180f, Vector3.up)).magnitude, 1e-5f);
            // 본초자오선 = forward, +경도 = cross(북, 본초자오선) 쪽 (MapMath.LatitudeLongitude 와 같은 정의)
            Assert.AreEqual(0f, (CoordinateMath.DirectionFromLatitudeLongitude(0f, 0f, Vector3.up) - Vector3.forward).magnitude, 1e-5f);
            Assert.AreEqual(0f, (CoordinateMath.DirectionFromLatitudeLongitude(0f, 90f, Vector3.up) - Vector3.Cross(Vector3.up, Vector3.forward)).magnitude, 1e-5f);
        }
    }
}
