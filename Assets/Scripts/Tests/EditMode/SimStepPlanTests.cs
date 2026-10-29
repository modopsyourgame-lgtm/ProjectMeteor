using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 시간 배속 스텝 계획 (5차 1단계, <see cref="SimStepPlans.Compute"/>)과 배속 사다리 규칙의 순수 계산 시험. 구동기가 이 계획대로 하위 스텝을 돌리므로
    /// 여기서 '60fps 64배 = 정확히 64번의 프레임 시간짜리 스텝', '긴 프레임은 상한에서 잘리고 남은 시간은 버려 밀리지 않는다', '0 이하 프레임은 스텝이 없다' 같은 규칙을 표로 고정한다.
    /// 구동기가 실제 월드에서 1배와 같은 결과를 내는지는 PlayMode (<c>TimeMultiplierPlayTests</c>).
    /// </summary>
    public class SimStepPlanTests
    {
        const float SixtyFps = 1f / 60f;
        const float Substep = 1f / 60f;   // 설정 기본값 devTools.maxSubstepSeconds
        const int Cap = 128;              // 설정 기본값 devTools.maxStepsPerFrame

        // ── 배율 1 ───────────────────────────────────────────────

        [TestCase(1f / 60f)]
        [TestCase(0.5f)]
        [TestCase(2f)]
        [TestCase(0.0001f)]
        public void X1_NotForced_PassesTheFrameThrough_WithoutDriving(float realDt)
        {
            SimStepPlan plan = SimStepPlans.Compute(realDt, 1, Substep, Cap, false);
            Assert.IsFalse(plan.Drives, "배율 1 이고 강제하지 않으면 구동하지 않는다 (기존 Update 가 그 프레임을 돌린다)");
            Assert.AreEqual(1, plan.Steps, "프레임 그대로 한 스텝으로 지나간다 (길이도 쪼개지 않는다)");
            Assert.AreEqual(realDt, plan.StepSeconds);
            Assert.AreEqual(realDt, plan.SimulatedSeconds);
            Assert.AreEqual(0f, plan.DroppedSeconds);
        }

        [Test]
        public void X1_Forced_IsOneStepAtSixtyFps_AndSplitsLongFramesIntoSubsteps()
        {
            SimStepPlan one = SimStepPlans.Compute(SixtyFps, 1, Substep, Cap, true);
            Assert.IsTrue(one.Drives, "강제하면 배율 1 이어도 구동한다 (구동기 경로를 기존 경로와 견주는 시험용)");
            Assert.AreEqual(1, one.Steps);
            Assert.AreEqual(SixtyFps, one.StepSeconds);
            Assert.AreEqual(SixtyFps, one.SimulatedSeconds);
            Assert.AreEqual(0f, one.DroppedSeconds);

            // 0.5 초 프레임(Time.captureDeltaTime 시험)은 1/60 초 조각 30 개로 나뉜다 - 기존 Update 의 한 걸음(0.5초)과 달리 스텝 하나가 최대 길이를 넘지 않는다
            SimStepPlan half = SimStepPlans.Compute(0.5f, 1, Substep, Cap, true);
            Assert.IsTrue(half.Drives);
            Assert.AreEqual(30, half.Steps);
            Assert.AreEqual(0.5f / 30f, half.StepSeconds, 1e-7f);
            Assert.AreEqual(0.5f, half.SimulatedSeconds, 1e-6f);
            Assert.AreEqual(0f, half.DroppedSeconds);

            SimStepPlan three = SimStepPlans.Compute(0.05f, 1, Substep, Cap, true);
            Assert.AreEqual(3, three.Steps, "0.05 / (1/60) = 3 조각");
            Assert.AreEqual(0.05f, three.SimulatedSeconds, 1e-6f);
        }

        // ── 배율 2의 거듭제곱 / 그 밖의 배율 ─────────────────────────

        [Test]
        public void X64_At60Fps_IsExactly64StepsOfTheFrameTime()
        {
            SimStepPlan plan = SimStepPlans.Compute(SixtyFps, 64, Substep, Cap, false);
            Assert.IsTrue(plan.Drives);
            Assert.AreEqual(64, plan.Steps);
            Assert.AreEqual(SixtyFps, plan.StepSeconds, "프레임 시간 그대로 (1배속 60fps 한 프레임과 같은 스텝 - 부동소수 오차 없음)");
            Assert.AreEqual(SixtyFps * 64f, plan.SimulatedSeconds, "한 프레임에 64 / 60 게임 초");
            Assert.AreEqual(0f, plan.DroppedSeconds, "기본 상한 128 은 60fps 의 64배를 자르지 않는다");
            Metric.Log($"스텝 계획: 60fps 64배 = {plan.Steps} 스텝 x {plan.StepSeconds * 1000f:F4}ms = 프레임당 {plan.SimulatedSeconds:F4} 게임 초");
        }

        [Test]
        public void PowerOfTwoMultipliers_RunExactlyMStepsOfExactlyTheFrameTime(
            [Values(2, 4, 8, 16, 32, 64)] int multiplier,
            [Values(1f / 60f, 1f / 120f, 1f / 144f, 0.005f)] float realDt)
        {
            SimStepPlan plan = SimStepPlans.Compute(realDt, multiplier, Substep, Cap, false);
            Assert.IsTrue(plan.Drives);
            Assert.AreEqual(multiplier, plan.Steps, "프레임이 최대 스텝 길이 이하이면 정확히 배율 개의 스텝");
            Assert.AreEqual(realDt, plan.StepSeconds, "스텝 길이는 프레임 시간 그대로 (부동소수 오차 없음)");
            Assert.AreEqual(realDt * multiplier, plan.SimulatedSeconds, "2의 거듭제곱 배율의 곱은 오차가 없다");
            Assert.AreEqual(0f, plan.DroppedSeconds);
        }

        [TestCase(3)]
        [TestCase(5)]
        [TestCase(6)]
        [TestCase(10)]
        [TestCase(48)]
        [TestCase(100)]
        public void OtherMultipliers_RunExactlyMSteps_WhenTheFrameFitsASubstep(int multiplier)
        {
            SimStepPlan plan = SimStepPlans.Compute(SixtyFps, multiplier, Substep, Cap, false);
            Assert.IsTrue(plan.Drives);
            Assert.AreEqual(multiplier, plan.Steps);
            Assert.AreEqual(SixtyFps, plan.StepSeconds);
            Assert.AreEqual(multiplier * (double)SixtyFps, plan.SimulatedSeconds, 1e-6);
            Assert.AreEqual(0f, plan.DroppedSeconds);
        }

        [Test]
        public void AMultiplierAboveTheCap_IsClipped_AndTheRestIsDropped()
        {
            SimStepPlan plan = SimStepPlans.Compute(SixtyFps, 200, Substep, Cap, false);
            Assert.AreEqual(Cap, plan.Steps);
            Assert.AreEqual(SixtyFps, plan.StepSeconds);
            Assert.AreEqual(Cap * (double)SixtyFps, plan.SimulatedSeconds, 1e-6);
            Assert.AreEqual((200 - Cap) * (double)SixtyFps, plan.DroppedSeconds, 1e-5, "버린 양 = 원래 돌릴 시간 - 돌린 시간");
        }

        // ── 상한: 긴 프레임은 잘리고 밀리지 않는다 ───────────────────

        [Test]
        public void ALongFrameAtX64_IsClippedToTheCap_AndTheRemainderIsDropped_NotQueued()
        {
            const float hitch = 0.1f; // 10fps 로 떨어진 프레임
            SimStepPlan plan = SimStepPlans.Compute(hitch, 64, Substep, Cap, false);
            Assert.IsTrue(plan.Drives);
            Assert.AreEqual(Cap, plan.Steps, "64 x 6 조각 = 384 스텝을 128 로 자른다");
            Assert.AreEqual(hitch / 6f, plan.StepSeconds, 1e-7f, "스텝은 여전히 최대 길이(1/60) 이하의 조각");
            Assert.LessOrEqual(plan.StepSeconds, Substep * 1.0501f);
            Assert.AreEqual(Cap * (double)plan.StepSeconds, plan.SimulatedSeconds, 1e-5);
            Assert.AreEqual(64.0 * hitch - plan.SimulatedSeconds, plan.DroppedSeconds, 1e-4, "버린 양 = 64 x 프레임 시간 - 돌린 시간");
            Assert.Greater(plan.DroppedSeconds, 0f);

            // 실제 배속 = 돌린 게임 시간 / 프레임 시간 (HUD 가 '실제 배속' 으로 보여 준다): 64 가 아니라 약 21.3
            double effective = plan.SimulatedSeconds / hitch;
            Assert.AreEqual(21.33, effective, 0.01);
            Metric.Log($"스텝 계획: 0.1초 프레임 64배 -> {plan.Steps} 스텝 x {plan.StepSeconds * 1000f:F3}ms 만 돌리고 {plan.DroppedSeconds:F2} 게임 초는 버림 (실제 배속 x{effective:F1})");

            // 밀리지 않는다: 계획은 무상태라서 버린 시간이 다음 프레임의 계획을 키우지 않는다
            SimStepPlan next = SimStepPlans.Compute(SixtyFps, 64, Substep, Cap, false);
            Assert.AreEqual(64, next.Steps);
            Assert.AreEqual(0f, next.DroppedSeconds);
            SimStepPlan again = SimStepPlans.Compute(hitch, 64, Substep, Cap, false);
            Assert.AreEqual(plan.Steps, again.Steps);
            Assert.AreEqual(plan.StepSeconds, again.StepSeconds);
            Assert.AreEqual(plan.DroppedSeconds, again.DroppedSeconds);
        }

        [Test]
        public void ACapOfOne_RunsASingleSubstep_AndDropsTheRest()
        {
            SimStepPlan plan = SimStepPlans.Compute(SixtyFps, 64, Substep, 1, false);
            Assert.AreEqual(1, plan.Steps);
            Assert.AreEqual(SixtyFps, plan.StepSeconds);
            Assert.AreEqual(SixtyFps, plan.SimulatedSeconds);
            Assert.AreEqual(63.0 / 60.0, plan.DroppedSeconds, 1e-5);

            SimStepPlan unclipped = SimStepPlans.Compute(SixtyFps, 1, Substep, 1, true);
            Assert.AreEqual(1, unclipped.Steps);
            Assert.AreEqual(0f, unclipped.DroppedSeconds, "한 스텝이면 되는 계획은 상한 1 에도 잘리지 않는다");
        }

        [TestCase(1000f)]
        [TestCase(1e6f)]
        [TestCase(float.MaxValue)]
        public void HugeFrames_AreClippedToTheCap_AndEverythingStaysFinite(float realDt)
        {
            SimStepPlan plan = SimStepPlans.Compute(realDt, 64, Substep, Cap, false);
            Assert.AreEqual(Cap, plan.Steps);
            Assert.Greater(plan.StepSeconds, 0f);
            Assert.LessOrEqual(plan.StepSeconds, Substep * 1.0501f, "프레임이 아무리 길어도 스텝 하나는 최대 길이를 넘지 않는다");
            Assert.IsFalse(float.IsNaN(plan.SimulatedSeconds) || float.IsInfinity(plan.SimulatedSeconds));
            Assert.IsFalse(float.IsNaN(plan.DroppedSeconds) || float.IsInfinity(plan.DroppedSeconds));
            Assert.Greater(plan.DroppedSeconds, 0f);
        }

        // ── 시간이 흐르지 않은 프레임 ────────────────────────────────

        [TestCase(0f)]
        [TestCase(-1f)]
        [TestCase(-0.0001f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void FramesWithoutTime_HaveNoSteps(float realDt)
        {
            foreach (int multiplier in new[] { 1, 2, 64 })
            {
                foreach (bool force in new[] { false, true })
                {
                    string label = "x" + multiplier + (force ? " 강제" : "") + ", 프레임 " + realDt;
                    SimStepPlan plan = SimStepPlans.Compute(realDt, multiplier, Substep, Cap, force);
                    Assert.AreEqual(0, plan.Steps, label);
                    Assert.AreEqual(0f, plan.StepSeconds, label);
                    Assert.AreEqual(0f, plan.SimulatedSeconds, label);
                    Assert.AreEqual(0f, plan.DroppedSeconds, label);
                    Assert.AreEqual(multiplier > 1 || force, plan.Drives, label + ": 구동 여부는 배율 · 강제만 반영한다");
                }
            }
        }

        // ── 최대 스텝 길이로 쪼개기 ──────────────────────────────────

        [TestCase(0.1f, 0.03f, 1, 4)]    // 0.1 / 0.03 = 3.33 -> 4 조각
        [TestCase(0.1f, 0.05f, 1, 2)]    // 정확히 2 -> 2 조각 (3 조각이 되지 않는다)
        [TestCase(0.1f, 0.05f, 2, 4)]    // 배율 2 -> 2 x 2
        [TestCase(0.1f, 0.2f, 1, 1)]     // 최대 스텝 길이가 프레임보다 길면 쪼개지 않는다
        [TestCase(0.25f, 0.1f, 8, 24)]   // 2.5 -> 3 조각 x 8
        public void ASubstepShorterThanTheFrame_SplitsTheFrameIntoEqualPieces(float realDt, float maxSubstep, int multiplier, int expectedSteps)
        {
            SimStepPlan plan = SimStepPlans.Compute(realDt, multiplier, maxSubstep, 1000, true);
            Assert.AreEqual(expectedSteps, plan.Steps);
            Assert.LessOrEqual(plan.StepSeconds, maxSubstep * 1.0501f, "스텝 하나는 최대 길이를 넘지 않는다 (5% 허용)");
            Assert.AreEqual(multiplier * (double)realDt, plan.SimulatedSeconds, 1e-5, "게임 시간 합 = 배율 x 프레임 시간");
            Assert.AreEqual(0f, plan.DroppedSeconds);
        }

        [Test]
        public void ASlightlyLongFrame_IsNotSplit_ButARealOverrunIs()
        {
            // Time.deltaTime 이 1/60 보다 조금 긴 정도로는 스텝 수가 두 배가 되지 않는다 (허용 5%: 60Hz 화면의 프레임 시간 흔들림 16.6~16.8ms 에서 64 <-> 128 스텝을 오가지 않게 한다 - 검토에서 발견).
            // 5% 를 넘는 프레임은 두 조각이 된다.
            foreach (float ratio in new[] { 1.0005f, 1.002f, 1.0125f, 1.04f })
            {
                SimStepPlan nearly = SimStepPlans.Compute(Substep * ratio, 64, Substep, Cap, false);
                Assert.AreEqual(64, nearly.Steps, "프레임이 최대 길이의 " + ratio + "배 -> 쪼개지 않는다");
                Assert.AreEqual(Substep * ratio, nearly.StepSeconds);
            }

            foreach (float ratio in new[] { 1.06f, 1.5f, 1.99f })
            {
                SimStepPlan over = SimStepPlans.Compute(Substep * ratio, 64, Substep, Cap, false);
                Assert.AreEqual(128, over.Steps, "프레임이 최대 길이의 " + ratio + "배 -> 두 조각");
                Assert.LessOrEqual(over.StepSeconds, Substep);
            }
        }

        // ── 잘못된 입력 ──────────────────────────────────────────────

        [Test]
        public void InvalidSettings_AreSanitized()
        {
            // 배율 0 · 음수는 1 배
            Assert.IsFalse(SimStepPlans.Compute(SixtyFps, 0, Substep, Cap, false).Drives);
            Assert.IsFalse(SimStepPlans.Compute(SixtyFps, -5, Substep, Cap, false).Drives);
            SimStepPlan forced = SimStepPlans.Compute(SixtyFps, 0, Substep, Cap, true);
            Assert.IsTrue(forced.Drives);
            Assert.AreEqual(1, forced.Steps);

            // 스텝 상한 0 · 음수는 1
            Assert.AreEqual(1, SimStepPlans.Compute(SixtyFps, 64, Substep, 0, false).Steps);
            Assert.AreEqual(1, SimStepPlans.Compute(SixtyFps, 64, Substep, -3, false).Steps);

            // 최대 스텝 길이가 0 · 음수 · NaN 이면(손상된 설정) 아주 작은 값으로 대신한다: 0 으로 나누지 않고 스텝 수는 상한이 막는다
            foreach (float bad in new[] { 0f, -1f, float.NaN })
            {
                SimStepPlan plan = SimStepPlans.Compute(SixtyFps, 4, bad, Cap, false);
                Assert.AreEqual(Cap, plan.Steps, "최대 스텝 길이 " + bad);
                Assert.Greater(plan.StepSeconds, 0f, "최대 스텝 길이 " + bad);
                Assert.LessOrEqual(plan.StepSeconds, 1e-4f * 1.0501f, "최대 스텝 길이 " + bad);
                Assert.IsFalse(float.IsNaN(plan.DroppedSeconds) || float.IsInfinity(plan.DroppedSeconds), "최대 스텝 길이 " + bad);
            }
        }

        // ── 불변식 ───────────────────────────────────────────────────

        [Test]
        public void TheInvariants_HoldAcrossAGrid()
        {
            float[] frames = { 0.0005f, 0.004f, 1f / 144f, 1f / 60f, 0.0175f, 1f / 30f, 0.05f, 0.1f, 0.333f, 1f, 30f };
            int[] multipliers = { 1, 2, 3, 4, 7, 8, 16, 32, 48, 64, 100 };
            float[] substeps = { 1f / 120f, 1f / 60f, 1f / 30f, 0.1f };
            int[] caps = { 1, 8, 64, 128, 1000 };
            int plans = 0, clippedPlans = 0;
            foreach (float realDt in frames)
            {
                foreach (int multiplier in multipliers)
                {
                    foreach (float maxSubstep in substeps)
                    {
                        foreach (int cap in caps)
                        {
                            foreach (bool force in new[] { false, true })
                            {
                                string label = $"프레임 {realDt}, x{multiplier}, 최대 스텝 {maxSubstep}, 상한 {cap}, 강제 {force}";
                                SimStepPlan plan = SimStepPlans.Compute(realDt, multiplier, maxSubstep, cap, force);
                                plans++;
                                Assert.AreEqual(multiplier > 1 || force, plan.Drives, label);
                                if (!plan.Drives)
                                {
                                    Assert.AreEqual(1, plan.Steps, label);
                                    Assert.AreEqual(realDt, plan.StepSeconds, label);
                                    continue;
                                }

                                Assert.GreaterOrEqual(plan.Steps, 1, label);
                                Assert.LessOrEqual(plan.Steps, cap, label);
                                Assert.Greater(plan.StepSeconds, 0f, label);
                                Assert.LessOrEqual(plan.StepSeconds, maxSubstep * 1.0501f, label + ": 스텝 하나는 최대 길이를 넘지 않는다");
                                double wanted = multiplier * (double)realDt;
                                Assert.AreEqual(plan.Steps * (double)plan.StepSeconds, plan.SimulatedSeconds, 1e-6 * Math.Max(1.0, plan.SimulatedSeconds), label + ": 돌린 시간 = 스텝 수 x 스텝 길이");
                                if (plan.DroppedSeconds == 0f)
                                {
                                    Assert.AreEqual(wanted, plan.SimulatedSeconds, 1e-5 * Math.Max(1.0, wanted), label + ": 상한에 안 걸리면 게임 시간 = 배율 x 프레임 시간");
                                }
                                else
                                {
                                    clippedPlans++;
                                    Assert.AreEqual(cap, plan.Steps, label + ": 시간을 버렸다면 상한까지 돌렸다");
                                    Assert.Less(plan.SimulatedSeconds, wanted, label);
                                    Assert.AreEqual(wanted, plan.SimulatedSeconds + (double)plan.DroppedSeconds, 1e-4 * Math.Max(1.0, wanted), label + ": 돌린 시간 + 버린 시간 = 원래 돌릴 시간");
                                }

                                SimStepPlan again = SimStepPlans.Compute(realDt, multiplier, maxSubstep, cap, force);
                                Assert.AreEqual(plan.Steps, again.Steps, label);
                                Assert.AreEqual(plan.StepSeconds, again.StepSeconds, label);
                                Assert.AreEqual(plan.DroppedSeconds, again.DroppedSeconds, label);
                            }
                        }
                    }
                }
            }
            Assert.Greater(clippedPlans, 0, "격자에 상한에 걸리는 경우도 들어 있다");
            Metric.Log($"스텝 계획 불변식 격자: {plans}개 계획 (그중 상한에 걸려 시간을 버린 것 {clippedPlans}개) 모두 통과");
        }

        [Test]
        public void TheDefaultConfig_GivesTheSpecifiedStepCounts_AndClipsOnlyBelowThirtyFps()
        {
            var cfg = new DevToolsConfig();
            foreach (int multiplier in cfg.timeMultipliers)
            {
                SimStepPlan plan = SimStepPlans.Compute(SixtyFps, multiplier, cfg.maxSubstepSeconds, cfg.maxStepsPerFrame, false);
                Assert.AreEqual(multiplier > 1, plan.Drives, "x" + multiplier);
                Assert.AreEqual(multiplier, plan.Steps, "x" + multiplier + ": 60fps 에서 배율 개의 스텝");
                Assert.AreEqual(0f, plan.DroppedSeconds, "x" + multiplier);
            }

            // 30fps: 프레임이 2 조각이라 64배는 128 스텝 - 상한과 같아서 아직 자르지 않는다
            SimStepPlan thirty = SimStepPlans.Compute(1f / 30f, 64, cfg.maxSubstepSeconds, cfg.maxStepsPerFrame, false);
            Assert.AreEqual(128, thirty.Steps);
            Assert.AreEqual(0f, thirty.DroppedSeconds);

            // 20fps: 3 조각 x 64 = 192 스텝을 128 로 자른다 -> 실제 배속 약 42.7
            SimStepPlan twenty = SimStepPlans.Compute(0.05f, 64, cfg.maxSubstepSeconds, cfg.maxStepsPerFrame, false);
            Assert.AreEqual(128, twenty.Steps);
            Assert.Greater(twenty.DroppedSeconds, 0f);
            Assert.AreEqual(42.67, twenty.SimulatedSeconds / 0.05, 0.01);
            Metric.Log($"스텝 계획(기본 설정): 60fps 1~64배 = 배율 개의 스텝, 30fps 64배 = 128 스텝(자르지 않음), 20fps 64배 = 128 스텝으로 잘려 실제 배속 x{twenty.SimulatedSeconds / 0.05:F1}");
        }

        // ── 배속 사다리 ──────────────────────────────────────────────

        [Test]
        public void TheLadder_ClampsIndexes_StaysAtTheEnds_AndSanitizesValues()
        {
            Assert.AreEqual(0, SimStepPlans.ClampIndex(-5, 7));
            Assert.AreEqual(3, SimStepPlans.ClampIndex(3, 7));
            Assert.AreEqual(6, SimStepPlans.ClampIndex(99, 7));
            Assert.AreEqual(0, SimStepPlans.ClampIndex(4, 0), "빈 사다리");
            Assert.AreEqual(0, SimStepPlans.ClampIndex(4, -1));

            Assert.AreEqual(1, SimStepPlans.StepIndex(0, +1, 7));
            Assert.AreEqual(0, SimStepPlans.StepIndex(0, -1, 7), "맨 아래에서 더 내려가지 않는다");
            Assert.AreEqual(6, SimStepPlans.StepIndex(6, +1, 7), "맨 위에서 더 올라가지 않는다");
            Assert.AreEqual(5, SimStepPlans.StepIndex(6, -1, 7));
            Assert.AreEqual(3, SimStepPlans.StepIndex(3, 0, 7), "방향 0 은 그대로");
            Assert.AreEqual(6, SimStepPlans.StepIndex(100, 5, 7), "범위 밖에서 시작해도 먼저 자른다 - 방향은 부호만 본다");
            Assert.AreEqual(0, SimStepPlans.StepIndex(0, +1, 1), "한 단계짜리 사다리");
            Assert.AreEqual(0, SimStepPlans.StepIndex(2, -1, 0), "빈 사다리");

            var ladder = new[] { 1, 2, 4, 8, 16, 32, 64 };
            for (int i = 0; i < ladder.Length; i++) Assert.AreEqual(ladder[i], SimStepPlans.MultiplierAt(ladder, i));
            Assert.AreEqual(1, SimStepPlans.MultiplierAt(ladder, -3), "범위 밖은 양 끝으로 자른다");
            Assert.AreEqual(64, SimStepPlans.MultiplierAt(ladder, 99));
            Assert.AreEqual(1, SimStepPlans.MultiplierAt(null, 3), "사다리가 없으면 1 배");
            Assert.AreEqual(1, SimStepPlans.MultiplierAt(new int[0], 0), "빈 사다리는 1 배");
            Assert.AreEqual(1, SimStepPlans.MultiplierAt(new[] { 0, -4 }, 0), "1 미만 값은 1 배");
            Assert.AreEqual(1, SimStepPlans.MultiplierAt(new[] { 0, -4 }, 1));

            // 기본 사다리를 ] 로 끝까지 올라가면 64 에서 멈춘다
            int index = 0;
            var seen = new List<int>();
            for (int press = 0; press < 10; press++)
            {
                seen.Add(SimStepPlans.MultiplierAt(ladder, index));
                index = SimStepPlans.StepIndex(index, +1, ladder.Length);
            }
            CollectionAssert.AreEqual(new[] { 1, 2, 4, 8, 16, 32, 64, 64, 64, 64 }, seen);
            for (int press = 0; press < 3; press++) index = SimStepPlans.StepIndex(index, -1, ladder.Length);
            Assert.AreEqual(8, SimStepPlans.MultiplierAt(ladder, index), "맨 위(64)에서 [ 를 세 번 누르면 32 -> 16 -> 8 (맨 위에서 더 눌러도 쌓이지 않는다)");
        }
    }
}
