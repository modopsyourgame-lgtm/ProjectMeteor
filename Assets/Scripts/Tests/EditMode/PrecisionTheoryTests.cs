using System;
using NUnit.Framework;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 좌표 정밀도 이론 표 (2차 1B단계 (a)). float(24비트 유효숫자)는 |p| 가 클수록 표현 가능한 위치 간격(ULP)이 커진다.
    /// 판정 기준은 0.01m: 이 표의 값이 기준보다 작아도, 프레임마다 델타를 곱해 가면 오차가 쌓이므로 실측은 PrecisionPlayTests 가 한다.
    /// </summary>
    public class PrecisionTheoryTests
    {
        const double ThresholdMeters = 0.01;

        static double Ulp(float x)
        {
            int bits = BitConverter.SingleToInt32Bits(x);
            return BitConverter.Int32BitsToSingle(bits + 1) - (double)x;
        }

        [TestCase(6000f, 4.8828125e-4)]
        [TestCase(12000f, 9.765625e-4)]
        [TestCase(14000f, 9.765625e-4)]
        [TestCase(20000f, 1.953125e-3)]
        public void FloatUlp_AtThePlanetAndOrbitDistances(float distance, double expectedUlp)
        {
            Assert.That(Ulp(distance), Is.EqualTo(expectedUlp).Within(1e-12));
        }

        [Test]
        public void TheoryTable_UlpHalfUlpAndHowManyFramesOfAccumulationItTakesToReachTheThreshold()
        {
            const int frames = 216000; // 3600초 x 60fps
            foreach (float d in new[] { 6000f, 12000f, 14000f, 20000f })
            {
                double ulp = Ulp(d);
                double half = ulp * 0.5;                          // 한 번 반올림의 최대 오차
                double randomWalk = half * Math.Sqrt(frames);      // 부호가 무작위일 때 216000번 쌓인 오차의 크기 (표준편차 수준의 상한)
                double biased = half * frames;                     // 부호가 한쪽으로 치우친 최악(상한)
                double framesToThreshold = Math.Pow(ThresholdMeters / half, 2); // 무작위 누적이 0.01m 에 닿는 프레임 수
                Metric.Log($"float ULP |p|={d}m: 간격 {ulp:E3}m (반올림 최대 오차 {half:E3}m, 0.01m = {ThresholdMeters / ulp:F1}칸), 델타를 매 프레임 곱해 누적하면 216000프레임 무작위 누적 약 {randomWalk:F4}m / 한쪽 치우침 최악 {biased:F1}m, 무작위 누적이 0.01m 에 닿는 데 약 {framesToThreshold:F0}프레임({framesToThreshold / 60.0:F0}초)");
                Assert.Less(ulp, ThresholdMeters, "한 번의 양자화 자체는 기준(0.01m)보다 작다");
            }
        }
    }
}
