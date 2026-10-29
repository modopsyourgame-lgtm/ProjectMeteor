using NUnit.Framework;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 길게 누르기 상태기계 <see cref="HoldProgress"/> (5차 1단계: 건물 철거 X 1초). 순수 규칙이라 프레임 없이 틱을 직접 불러 본다 -
    /// 새로 누른 순간에 허용 + 대상이 있을 때만 시작 / 지속 시간에 정확히 끝남 / 짧게 눌렀다 떼면 취소 / 떼기 · 허용 해제 · 대상 바뀜 · 대상 없음은 취소하고 진행 0 /
    /// 허용되지 않을 때 누르기 시작한 것은 허용이 돌아와도 시작하지 않음 / 끝난 뒤에는 떼었다 눌러야 다시 시작 / dt 가 지속 시간보다 커도 끝은 한 번.
    /// 시작하는 틱은 시간을 세지 않는다 (규칙 4) - 그래서 "1초 누름" 은 누른 틱 하나 + 합이 1초인 틱들이다.
    /// </summary>
    public class HoldProgressTests
    {
        const float Duration = 1f;
        const int Target = 7;

        /// <summary>누른 틱 (상승 에지). 시작하는 틱이라 시간을 세지 않는다</summary>
        static void Press(HoldProgress hold, bool allowed = true, int target = Target) => hold.Tick(0.016f, true, allowed, target, Duration);

        /// <summary>계속 누르고 있는 틱</summary>
        static void Hold(HoldProgress hold, float dt, bool allowed = true, int target = Target) => hold.Tick(dt, true, allowed, target, Duration);

        /// <summary>뗀 틱</summary>
        static void Release(HoldProgress hold, int target = Target) => hold.Tick(0.016f, false, true, target, Duration);

        static void AssertIdle(HoldProgress hold, string why)
        {
            Assert.IsFalse(hold.Active, why + ": 진행 중이 아니다");
            Assert.IsFalse(hold.Completed, why + ": 끝나지 않았다");
            Assert.AreEqual(0f, hold.Progress, why + ": 진행 0");
        }

        [Test]
        public void ANewHold_IsIdle()
        {
            var hold = new HoldProgress();
            AssertIdle(hold, "처음");
        }

        [Test]
        public void AFreshPress_OnATarget_WhileAllowed_StartsTheHold_WithoutCountingTime()
        {
            var hold = new HoldProgress();
            Press(hold);
            Assert.IsTrue(hold.Active, "새로 눌렀고 허용 + 대상 있음: 시작");
            Assert.AreEqual(0f, hold.Progress);
            Assert.IsFalse(hold.Completed);

            // 시작하는 틱은 시간을 세지 않는다: 지속 시간보다 긴 프레임에 눌러도 곧바로 끝나지 않는다 (긴 프레임 한 번에 철거되지 않게)
            var longFrame = new HoldProgress();
            longFrame.Tick(5f, true, true, Target, Duration);
            Assert.IsTrue(longFrame.Active);
            Assert.IsFalse(longFrame.Completed, "시작하는 틱의 dt 는 세지 않는다");
            Assert.AreEqual(0f, longFrame.Progress);
        }

        [Test]
        public void TheProgressGrowsWithTheHeldTime_AndCompletesExactlyAtTheDuration()
        {
            var hold = new HoldProgress();
            Press(hold);

            Hold(hold, 0.25f);
            Assert.AreEqual(0.25f, hold.Progress, 1e-6f);
            Hold(hold, 0.25f);
            Assert.AreEqual(0.5f, hold.Progress, 1e-6f);
            Hold(hold, 0.25f);
            Assert.AreEqual(0.75f, hold.Progress, 1e-6f);
            Assert.IsTrue(hold.Active);
            Assert.IsFalse(hold.Completed, "지속 시간 전에는 끝나지 않는다");

            Hold(hold, 0.25f);   // 합계가 정확히 1초
            Assert.IsTrue(hold.Completed, "지속 시간에 닿는 틱에 끝난다");
            Assert.AreEqual(1f, hold.Progress, "끝난 틱의 진행은 1");
            Assert.IsFalse(hold.Active, "끝났으니 진행 중이 아니다");
            Metric.Log("길게 누르기: 누른 틱 + 0.25초 x 4 = 1초째 틱에 끝남 (진행 0.25 / 0.5 / 0.75 / 1)");
        }

        [Test]
        public void JustUnderTheDuration_IsNotCompleted_AndTheRemainderCompletesIt()
        {
            var hold = new HoldProgress();
            Press(hold);
            Hold(hold, 0.99f);
            Assert.IsTrue(hold.Active);
            Assert.IsFalse(hold.Completed, "0.99초는 아직이다");
            Assert.AreEqual(0.99f, hold.Progress, 1e-5f);

            Hold(hold, 0.01f);
            Assert.IsTrue(hold.Completed, "0.99 + 0.01 = 1초");
        }

        [Test]
        public void TenTicksOfTenthsOfASecond_CompleteOnTheTenth_NotTheNinthOrTheEleventh()
        {
            // 시간 누적이 double 이라 0.1f 를 열 번 더한 값이 지속 시간 1초 경계에서 흔들리지 않는다
            var hold = new HoldProgress();
            Press(hold);
            for (int i = 1; i <= 9; i++)
            {
                Hold(hold, 0.1f);
                Assert.IsFalse(hold.Completed, i + "번째 0.1초 틱: 아직");
            }
            Hold(hold, 0.1f);
            Assert.IsTrue(hold.Completed, "열 번째 0.1초 틱에 끝난다");
        }

        [Test]
        public void AShortPress_ThenReleasing_CancelsAndResetsTheProgress()
        {
            var hold = new HoldProgress();
            Press(hold);
            Hold(hold, 0.6f);
            Assert.AreEqual(0.6f, hold.Progress, 1e-5f);

            Release(hold);
            AssertIdle(hold, "0.6초 누르고 뗌");
        }

        [Test]
        public void ReleasingAtNinetyNineHundredths_NeverCompletes()
        {
            var hold = new HoldProgress();
            Press(hold);
            Hold(hold, 0.99f);
            Release(hold);
            AssertIdle(hold, "0.99초 누르고 뗌");

            // 뗀 채로 시간이 흘러도 그대로
            for (int i = 0; i < 5; i++)
            {
                hold.Tick(1f, false, true, Target, Duration);
                AssertIdle(hold, "뗀 채로 시간 경과");
            }
        }

        [Test]
        public void LosingPermission_Cancels_AndRegainingItWhileStillHoldingDoesNotResume()
        {
            var hold = new HoldProgress();
            Press(hold);
            Hold(hold, 0.5f);
            Assert.IsTrue(hold.Active);

            Hold(hold, 0.1f, allowed: false);   // 우주선에 탔다 / 모달이 열렸다 / 게임 오버
            AssertIdle(hold, "허용이 풀림");

            for (int i = 0; i < 5; i++) Hold(hold, 1f, allowed: true);
            AssertIdle(hold, "허용이 돌아와도 누른 채로는 다시 시작하지 않는다");
        }

        [Test]
        public void ChangingTheTarget_Cancels_AndTheNewTargetDoesNotResumeWhileStillHolding()
        {
            var hold = new HoldProgress();
            Press(hold, target: 7);
            Hold(hold, 0.5f, target: 7);
            Assert.AreEqual(0.5f, hold.Progress, 1e-5f);

            Hold(hold, 0.1f, target: 9);   // 다른 건물을 바라봤다
            AssertIdle(hold, "대상이 바뀜");

            for (int i = 0; i < 5; i++) Hold(hold, 1f, target: 9);
            AssertIdle(hold, "새 대상에서도 누른 채로는 시작하지 않는다");

            Release(hold, target: 9);
            Press(hold, target: 9);
            Assert.IsTrue(hold.Active, "떼었다 다시 누르면 새 대상에서 시작");
        }

        [Test]
        public void LosingTheTarget_Cancels_AndLookingBackWhileStillHoldingDoesNotResume()
        {
            var hold = new HoldProgress();
            Press(hold);
            Hold(hold, 0.5f);

            Hold(hold, 0.1f, target: 0);   // 시선이 건물을 벗어났다
            AssertIdle(hold, "대상 없음(0)");

            Hold(hold, 0.1f, target: Target);
            AssertIdle(hold, "다시 같은 건물을 봐도 누른 채로는 이어지지 않는다");
        }

        [Test]
        public void AHoldThatBeganWhileNotAllowed_NeverStarts_EvenWhenPermissionComesBack()
        {
            // 우주선에서 X(감속 보조)를 누른 채 내렸거나, 죽은 채 · 모달 중에 누른 경우
            var hold = new HoldProgress();
            Press(hold, allowed: false);
            AssertIdle(hold, "허용되지 않을 때 누름");

            Hold(hold, 0.5f, allowed: false);
            for (int i = 0; i < 10; i++) Hold(hold, 0.5f, allowed: true);
            AssertIdle(hold, "10틱 동안 허용이 돌아왔어도 시작하지 않는다");

            Release(hold);
            Press(hold);
            Assert.IsTrue(hold.Active, "떼었다 다시 누르면 시작한다");
        }

        [Test]
        public void AHoldThatBeganWithoutATarget_NeverStarts_UntilReleasedAndPressedAgain()
        {
            var hold = new HoldProgress();
            Press(hold, target: 0);
            AssertIdle(hold, "아무것도 안 보고 누름");

            for (int i = 0; i < 5; i++) Hold(hold, 1f, target: Target);
            AssertIdle(hold, "누른 채로 건물을 보게 돼도 시작하지 않는다");

            Release(hold);
            Press(hold);
            Assert.IsTrue(hold.Active);
        }

        [Test]
        public void AfterCompletion_TheKeyMustBeReleasedBeforeItRearms()
        {
            var hold = new HoldProgress();
            Press(hold);
            Hold(hold, 1f);
            Assert.IsTrue(hold.Completed);

            int completions = 0;
            for (int i = 0; i < 6; i++)
            {
                Hold(hold, 1f);   // 계속 누른다
                if (hold.Completed) completions++;
                Assert.IsFalse(hold.Active, "끝난 뒤 계속 눌러도 다시 시작하지 않는다");
                Assert.AreEqual(0f, hold.Progress);
            }
            Assert.AreEqual(0, completions, "계속 눌러도 또 끝나지 않는다");

            Release(hold);
            Press(hold);
            Assert.IsTrue(hold.Active, "떼었다 다시 누르면 새로 시작");
            Hold(hold, 1f);
            Assert.IsTrue(hold.Completed, "다시 끝까지 누르면 또 한 번 끝난다");
        }

        [Test]
        public void ADtLargerThanTheDuration_CompletesOnlyOnce()
        {
            var hold = new HoldProgress();
            Press(hold);
            Hold(hold, 10f);
            Assert.IsTrue(hold.Completed, "긴 프레임 하나로 끝난다");
            Assert.AreEqual(1f, hold.Progress);

            Hold(hold, 10f);
            Assert.IsFalse(hold.Completed, "다음 틱에는 다시 끝나지 않는다");
            Assert.IsFalse(hold.Active);
            Assert.AreEqual(0f, hold.Progress);
        }

        [Test]
        public void Completed_IsTrueOnlyOnTheCompletingTick()
        {
            var hold = new HoldProgress();
            Press(hold);
            Assert.IsFalse(hold.Completed, "누른 틱");
            Hold(hold, 0.5f);
            Assert.IsFalse(hold.Completed, "진행 중");
            Hold(hold, 0.5f);
            Assert.IsTrue(hold.Completed, "끝난 틱");

            Release(hold);
            Assert.IsFalse(hold.Completed, "뗀 틱");
            Press(hold);
            Assert.IsFalse(hold.Completed, "다시 누른 틱");
        }

        [Test]
        public void Cancel_ResetsTheProgress_AndAHeldKeyDoesNotRearm()
        {
            // 철거할 수 없는 건물을 새로 눌렀을 때 시작을 거두는 쓰임: 알림은 한 번만 나가야 하므로 계속 눌러도 다시 시작하면 안 된다
            var hold = new HoldProgress();
            Press(hold);
            Hold(hold, 0.4f);
            Assert.IsTrue(hold.Active);

            hold.Cancel();
            AssertIdle(hold, "Cancel");
            for (int i = 0; i < 5; i++) Hold(hold, 1f);
            AssertIdle(hold, "Cancel 뒤 계속 누름");

            Release(hold);
            Press(hold);
            Assert.IsTrue(hold.Active, "떼었다 다시 누르면 시작");
        }

        [Test]
        public void TappingTheKeyOnEveryOtherTick_NeverCompletes()
        {
            var hold = new HoldProgress();
            for (int i = 0; i < 200; i++)
            {
                hold.Tick(5f, i % 2 == 0, true, Target, Duration);   // 눌렀다 뗐다 (큰 dt 로도 끝나지 않는다)
                Assert.IsFalse(hold.Completed, i + "번째 틱");
            }
        }

        [Test]
        public void NonPositiveOrNaNDt_AddsNoTime()
        {
            var hold = new HoldProgress();
            Press(hold);
            Hold(hold, 0.5f);
            Assert.AreEqual(0.5f, hold.Progress, 1e-5f);

            Hold(hold, 0f);
            Assert.AreEqual(0.5f, hold.Progress, 1e-5f, "dt 0 (F10 일시정지)");
            Hold(hold, -3f);
            Assert.AreEqual(0.5f, hold.Progress, 1e-5f, "음수 dt");
            Hold(hold, float.NaN);
            Assert.AreEqual(0.5f, hold.Progress, 1e-5f, "NaN dt");
            Assert.IsTrue(hold.Active);
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        [TestCase(float.NaN)]
        public void ANonPositiveDuration_IsTreatedAsVeryShort_AndProgressStaysFinite(float duration)
        {
            var hold = new HoldProgress();
            hold.Tick(0.016f, true, true, Target, duration);
            Assert.IsTrue(hold.Active);
            Assert.AreEqual(0f, hold.Progress);

            hold.Tick(0.016f, true, true, Target, duration);
            Assert.IsTrue(hold.Completed, "아주 짧은 시간으로 본다 (0 으로 나누지 않는다)");
            Assert.AreEqual(1f, hold.Progress);
            Assert.IsFalse(float.IsNaN(hold.Progress) || float.IsInfinity(hold.Progress));
        }

        [Test]
        public void TheProgress_NeverDecreasesWhileHolding_AndStaysBetweenZeroAndOne()
        {
            var hold = new HoldProgress();
            Press(hold);
            float previous = 0f;
            int ticks = 0;
            while (!hold.Completed && ticks < 100)
            {
                Hold(hold, 0.07f);
                ticks++;
                Assert.GreaterOrEqual(hold.Progress, previous, ticks + "번째 틱: 진행은 줄지 않는다");
                Assert.LessOrEqual(hold.Progress, 1f);
                previous = hold.Progress;
            }
            Assert.IsTrue(hold.Completed, "0.07초 틱 15개(1.05초)면 끝난다");
            Assert.AreEqual(15, ticks, "ceil(1 / 0.07) = 15 틱째에 끝난다");
        }
    }
}
