using NUnit.Framework;

namespace ProjectMeteor.Tests
{
    /// <summary>9차 3단계: HUD 위도 · 경도 문구와 표시 정수 규칙 (순수 함수).</summary>
    public sealed class Phase9CoordinateHudTextTests
    {
        [TestCase(0, 0, "위도 0.00°  경도 0.00°")]
        [TestCase(1234, -5678, "위도 12.34°  경도 -56.78°")]
        [TestCase(-5, 5, "위도 -0.05°  경도 0.05°")]
        [TestCase(9000, 18000, "위도 90.00°  경도 180.00°")]
        [TestCase(-9000, -18000, "위도 -90.00°  경도 -180.00°")]
        [TestCase(100, -100, "위도 1.00°  경도 -1.00°")]
        [TestCase(7, -70, "위도 0.07°  경도 -0.70°")]
        public void Coordinates_AreWrittenWithTwoDecimals_AndNeverANegativeZero(int latitude, int longitude, string expected)
        {
            Assert.AreEqual(expected, HudText.Coordinates(latitude, longitude));
            StringAssert.DoesNotContain("-0.00", HudText.Coordinates(latitude, longitude));
        }

        [TestCase(0.0, 0)]
        [TestCase(12.3451, 1235)]
        [TestCase(12.3449, 1234)]
        [TestCase(-12.3449, -1234)]
        [TestCase(-12.3451, -1235)]
        [TestCase(-0.0049, 0)]
        [TestCase(-0.0051, -1)]
        [TestCase(0.0049, 0)]
        [TestCase(179.999, 18000)]
        [TestCase(-90.0, -9000)]
        public void CentiDegrees_RoundsToTheNearestHundredth_HalfUp(double degrees, int expected)
        {
            Assert.AreEqual(expected, HudText.CentiDegrees(degrees));
        }

        [Test]
        public void TheStableValue_OnlyMovesAfterTheTrueValueLeavesPointSixOfTheShownUnit()
        {
            // 처음 값은 그냥 반올림
            Assert.AreEqual(1234, HudText.StableCentiDegrees(12.344, false, 0, false));
            // 1234 를 보이는 동안 12.3450 ~ 12.3459(1234.5 ~ 1234.59)에서는 바뀌지 않는다 (순수 반올림이면 1235 로 넘어간다)
            Assert.AreEqual(1234, HudText.StableCentiDegrees(12.3450, true, 1234, false));
            Assert.AreEqual(1234, HudText.StableCentiDegrees(12.34559, true, 1234, false));
            // 0.6 단위 이상 벗어나면 새 값
            Assert.AreEqual(1235, HudText.StableCentiDegrees(12.3461, true, 1234, false));
            Assert.AreEqual(1235, HudText.StableCentiDegrees(12.3470, true, 1234, false));
            // 반대쪽도 같다
            Assert.AreEqual(1234, HudText.StableCentiDegrees(12.3395, true, 1234, false));
            Assert.AreEqual(1233, HudText.StableCentiDegrees(12.3339, true, 1234, false));
            // 경계에서 ±0.0004도(0.04 단위) 흔들려도 한 값에 머문다
            int shown = HudText.StableCentiDegrees(12.345, false, 0, false);
            for (int i = 0; i < 100; i++)
            {
                int next = HudText.StableCentiDegrees(12.345 + (i % 2 == 0 ? 1 : -1) * 0.0004, true, shown, false);
                Assert.AreEqual(shown, next, "흔들림 " + i);
            }
        }

        [Test]
        public void TheStableValue_TreatsTheDateLineAsOneSpot_ForLongitude()
        {
            // 179.99도(17999)를 보이는 동안: 0.0004도 차이는 그대로, 180.0도는 새 값
            Assert.AreEqual(17999, HudText.StableCentiDegrees(179.9904, true, 17999, true));
            Assert.AreEqual(18000, HudText.StableCentiDegrees(180.0, true, 17999, true));
            // -179.999도는 날짜변경선 너머 180.001도다: 0.011도 이동이라 새 값 (-180.00)
            Assert.AreEqual(-18000, HudText.StableCentiDegrees(-179.999, true, 17999, true));
            Assert.AreEqual(-17999, HudText.StableCentiDegrees(-179.9904, true, 17999, true), "180.0096도 = -179.9904도: 0.0196도 이동");
            // 반대로 -179.99도(-17999)를 보이는 동안 참값이 180.0095도(= -179.9905도)면 0.0005도 차이라 그대로
            Assert.AreEqual(-17999, HudText.StableCentiDegrees(180.0095, true, -17999, true));
            // 주기 없이(위도처럼) 재면 같은 입력이 거의 360도 차이라 새 값이다
            Assert.AreEqual(-17999, HudText.StableCentiDegrees(-179.9904, true, 17999, false));
        }
    }
}
