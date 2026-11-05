using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>9차 2단계: 샌드박스(F7)의 순수 계산 - 운석 발사 계획(N초 뒤 착탄), 해바라기 배치, 숫자 입력 해석.</summary>
    public sealed class Phase9SandboxMathTests
    {
        // 소 / 중 / 대 기본값(GameConfig 의 운석 표): 반지름, 낙하 속도
        static readonly float[][] Sizes = { new[] { 1.2f, 45f }, new[] { 2.5f, 30f }, new[] { 5f, 20f } };
        const float Cap = 8000f;

        [Test]
        public void PlanMeteorLaunch_HitsTheRequestedSeconds_WithTheGameFormula_ForEverySizeAndTime()
        {
            float[] seconds = { 0.5f, 1f, 5f, 10f, 30f, 60f, 100f, 177f, 178f, 266f, 267f, 300f, 399f, 400f, 1000f, 3600f };
            foreach (float[] size in Sizes)
                foreach (float t in seconds)
                {
                    SandboxMath.MeteorLaunch plan = SandboxMath.PlanMeteorLaunch(t, size[0], size[1], Cap);
                    Assert.AreEqual(t, plan.Seconds, 1e-6f);
                    // 낙하 시간 식: DropZoneMath.FallSeconds 와 TargetSelector.SecondsToImpact 둘 다 같은 값을 줘야 한다.
                    Assert.AreEqual(t, DropZoneMath.FallSeconds(plan.Altitude, size[0], plan.Speed), 1e-3f * Mathf.Max(1f, t), "FallSeconds size " + size[0] + " t " + t);
                    const float R = 6000f;
                    Assert.AreEqual(t, TargetSelector.SecondsToImpact(R + plan.Altitude, R, size[0], plan.Speed), 2e-3f * Mathf.Max(1f, t), "SecondsToImpact size " + size[0] + " t " + t);
                    Assert.LessOrEqual(plan.Altitude, Cap + 1e-3f);
                    Assert.Greater(plan.Altitude, size[0], "생성 고도는 반지름보다 높아야 한다");
                }
        }

        [Test]
        public void PlanMeteorLaunch_KeepsTheDefaultSpeedUntilTheAltitudeCap_ThenSlowsDown()
        {
            foreach (float[] size in Sizes)
            {
                float boundary = (Cap - size[0]) / size[1]; // 소 177.75 · 중 266.58 · 대 399.75초 (생성 고도 8000m에서 한 번 낙하하는 시간)
                SandboxMath.MeteorLaunch below = SandboxMath.PlanMeteorLaunch(boundary - 0.5f, size[0], size[1], Cap);
                Assert.IsFalse(below.Slowed); Assert.AreEqual(size[1], below.Speed, 1e-4f); Assert.Less(below.Altitude, Cap);
                SandboxMath.MeteorLaunch above = SandboxMath.PlanMeteorLaunch(boundary + 50f, size[0], size[1], Cap);
                Assert.IsTrue(above.Slowed); Assert.Less(above.Speed, size[1]); Assert.AreEqual(Cap, above.Altitude, 1e-3f);
                // 경계에서 속도가 이어진다(끊김 없음)
                SandboxMath.MeteorLaunch edge = SandboxMath.PlanMeteorLaunch(boundary + 0.001f, size[0], size[1], Cap);
                Assert.AreEqual(size[1], edge.Speed, 0.01f);
            }
            Assert.AreEqual(177.7511f, (Cap - 1.2f) / 45f, 1e-3f);
            Assert.AreEqual(266.5833f, (Cap - 2.5f) / 30f, 1e-3f);
            Assert.AreEqual(399.75f, (Cap - 5f) / 20f, 1e-3f);
        }

        [Test]
        public void PlanMeteorLaunch_ClampsOutOfRangeAndBrokenInput()
        {
            Assert.AreEqual(SandboxMath.MinMeteorSeconds, SandboxMath.PlanMeteorLaunch(0f, 1.2f, 45f, Cap).Seconds);
            Assert.AreEqual(SandboxMath.MinMeteorSeconds, SandboxMath.PlanMeteorLaunch(-5f, 1.2f, 45f, Cap).Seconds);
            Assert.AreEqual(SandboxMath.MinMeteorSeconds, SandboxMath.PlanMeteorLaunch(float.NaN, 1.2f, 45f, Cap).Seconds);
            Assert.AreEqual(SandboxMath.MaxMeteorSeconds, SandboxMath.PlanMeteorLaunch(1e9f, 1.2f, 45f, Cap).Seconds);
            SandboxMath.MeteorLaunch zeroSpeed = SandboxMath.PlanMeteorLaunch(10f, 1.2f, 0f, Cap);
            Assert.Greater(zeroSpeed.Speed, 0f); Assert.IsFalse(float.IsNaN(zeroSpeed.Altitude) || float.IsInfinity(zeroSpeed.Altitude));
        }

        [Test]
        public void SpreadOffset_StartsAtTheCenter_AndNoTwoPointsCloserThanTheSpacing()
        {
            Assert.AreEqual(Vector2.zero, SandboxMath.SpreadOffset(0, 1.5f));
            Assert.AreEqual(Vector2.zero, SandboxMath.SpreadOffset(5, 0f));
            const int N = SandboxMath.MaxSpawnCount;
            float spacing = SandboxMath.SpawnSpacingMeters;
            var points = new Vector2[N];
            for (int i = 0; i < N; i++) points[i] = SandboxMath.SpreadOffset(i, spacing);
            float min = float.MaxValue;
            for (int i = 0; i < N; i++)
                for (int j = i + 1; j < N; j++) min = Mathf.Min(min, Vector2.Distance(points[i], points[j]));
            Assert.GreaterOrEqual(min, spacing * 0.999f, "100마리를 놓아도 이웃이 간격 안으로 들어오지 않는다");
            Assert.GreaterOrEqual(spacing, 1.1f, "이동기 몸 지름(2 * agentRadius + clearance = 1.1m) 이상");
            // 반지름은 sqrt 로 늘어난다(면적 균일)
            Assert.AreEqual(spacing * Mathf.Sqrt(99), points[99].magnitude, 1e-3f);
        }

        [Test]
        public void TryParseOptional_BlankMeansDefault_AndOnlyPlainNumbersInRangePass()
        {
            Assert.IsTrue(SandboxMath.TryParseOptional("", 1f, 100f, out float? blank)); Assert.IsFalse(blank.HasValue);
            Assert.IsTrue(SandboxMath.TryParseOptional("   ", 1f, 100f, out blank)); Assert.IsFalse(blank.HasValue);
            Assert.IsTrue(SandboxMath.TryParseOptional(null, 1f, 100f, out blank)); Assert.IsFalse(blank.HasValue);
            Assert.IsTrue(SandboxMath.TryParseOptional("12.5", 1f, 100f, out float? v)); Assert.AreEqual(12.5f, v.Value, 1e-6f);
            Assert.IsTrue(SandboxMath.TryParseOptional(" 7 ", 1f, 100f, out v)); Assert.AreEqual(7f, v.Value);
            Assert.IsTrue(SandboxMath.TryParseOptional(".5", 0.1f, 100f, out v)); Assert.AreEqual(.5f, v.Value, 1e-6f);
            string[] bad = { "abc", "1,5", "-3", "+3", "1e3", "1.2.3", ".", "NaN", "Infinity", "0x10", "١٢", "1 2", "0", "101", "12345678901234" };
            foreach (string text in bad)
            {
                Assert.IsFalse(SandboxMath.TryParseOptional(text, 1f, 100f, out v), "거부해야 함: '" + text + "'");
                Assert.IsFalse(v.HasValue);
            }
        }

        [Test]
        public void TryParseRequired_RejectsBlankAndOutOfRange()
        {
            Assert.IsFalse(SandboxMath.TryParseRequired("", 1f, 100f, out _));
            Assert.IsFalse(SandboxMath.TryParseRequired(null, 1f, 100f, out _));
            Assert.IsFalse(SandboxMath.TryParseRequired("0.99", 1f, 100f, out _));
            Assert.IsTrue(SandboxMath.TryParseRequired("1", 1f, 100f, out float one)); Assert.AreEqual(1f, one);
            Assert.IsTrue(SandboxMath.TryParseRequired("100", 1f, 100f, out float hundred)); Assert.AreEqual(100f, hundred);
            Assert.IsFalse(SandboxMath.TryParseRequired("100.01", 1f, 100f, out _));
        }
    }
}
