using System;
using System.Globalization;
using NUnit.Framework;

namespace ProjectMeteor.Tests
{
    public class HudTargetKeyTests
    {
        [TestCase("0.#")]
        [TestCase("0")]
        [TestCase("0.0")]
        public void FloatKeysChangeExactlyWhenTheExistingDisplayFormatChanges(string format)
        {
            var key = new HudTargetKey();
            string previous = null;
            float[] values = { 0f, 0f, 0.001f, 0.04999f, 0.05f, 0.05001f, 0.15f, 1.25f, 2.05f, 2.050001f,
                12.01f, 12.04f, 12.05f, 12.06f, 99.49f, 99.5f, 99.51f, -0.001f, -0.05f, -1.25f,
                float.NaN, float.NaN, float.PositiveInfinity, float.PositiveInfinity, float.NegativeInfinity, float.MaxValue, float.MaxValue };
            foreach (float value in values)
            {
                string display = value.ToString(format, CultureInfo.InvariantCulture);
                key.Begin();
                key.Add(value, format);
                Assert.AreEqual(previous != display, key.Changed(), "값 " + value + ", 표시 " + display);
                previous = display;
            }
        }

        [Test]
        public void DoubleDistanceKeysFollowTheIntegerDisplayIncludingLargeValues()
        {
            var key = new HudTargetKey();
            string previous = null;
            foreach (double value in new[] { 9000.01, 9000.49, 9000.5, 9000.51, 15000.0, 15000.01, double.MaxValue, double.MaxValue })
            {
                string display = value.ToString("0", CultureInfo.InvariantCulture);
                key.Begin();
                key.Add(value, "0");
                Assert.AreEqual(previous != display, key.Changed());
                previous = display;
            }
        }

        [Test]
        public void TextTokensCannotCollideWithSeparatorsAndLongNamesRemainCached()
        {
            var key = new HudTargetKey();
            key.Begin(); key.Add("a|T"); Assert.IsTrue(key.Changed());
            key.Begin(); key.Add("a"); key.Add(true); Assert.IsTrue(key.Changed());
            string name = new string('가', 2048);
            for (int i = 0; i < 5; i++)
            {
                key.Begin(); key.Add(name); key.Add(int.MinValue); key.Add(false);
                Assert.AreEqual(i == 0, key.Changed());
            }
            key.Invalidate();
            key.Begin(); key.Add(name); key.Add(int.MinValue); key.Add(false);
            Assert.IsTrue(key.Changed(), "모드 전환 시 기존 텍스트와 다시 동기화");
        }
    }
}
