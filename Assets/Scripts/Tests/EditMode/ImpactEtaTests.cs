using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// "운석 착탄까지" (5차 1단계, 순수 계산): 우상단 웨이브 패널 2줄이 무엇을 얼마나 보여 주는가.
    /// 떨어지는 운석의 최솟값(<see cref="ImpactEta.LiveMin{T}"/>: 죽은 것 · 무한대 · NaN 은 건너뛴다) · 생성 대기 중인 운석 · 다음 웨이브 예상 중 무엇을 고르는지(<see cref="ImpactEta.Compute"/>),
    /// 화면에 보이는 정수와 10초 경계(<see cref="ImpactEta.DisplayValue"/>: 10초 미만은 10분의 1초, 이상은 정수 초), 그 정수가 키로서 몇 번 바뀌는지.
    /// 운석 · 월드 없이 값만으로 본다 (Meteor 는 게임 세계가 있어야 만들 수 있으므로 같은 인터페이스를 가진 대역을 쓴다). 실제 HUD 에 놓인 글자와 할당은 PlayMode <c>HudTimerPlayTests</c>.
    /// </summary>
    public class ImpactEtaTests
    {
        /// <summary>떨어지는 운석 대역: 살아 있는지와 남은 시간을 시험이 직접 정한다 (<see cref="Meteor"/> 와 같은 두 인터페이스)</summary>
        sealed class FallingStub : IDamageable, ITargetCandidate
        {
            public bool Alive = true;
            public float Seconds;

            public bool IsAlive => Alive;
            public void TakeDamage(float amount) { }
            public bool IsTargetable => Alive;
            public Vector3 TargetPosition => Vector3.zero;
            public float SecondsToImpact => Seconds;
        }

        static List<FallingStub> Falling(params float[] seconds)
        {
            var list = new List<FallingStub>();
            foreach (float s in seconds) list.Add(new FallingStub { Seconds = s });
            return list;
        }

        static bool IsNone(float liveMin) => float.IsPositiveInfinity(liveMin);

        // ── 떨어지는 운석 중 최솟값 ──────────────────────────────

        [Test]
        public void LiveMin_IsTheSmallestSecondsToImpact_OfTheMeteorsStillFalling()
        {
            Assert.AreEqual(12.5f, ImpactEta.LiveMin(Falling(30f, 12.5f, 90f)), 1e-6f);
            Assert.AreEqual(7f, ImpactEta.LiveMin(Falling(7f)), 1e-6f, "하나뿐이면 그 값");
            Assert.AreEqual(0.25f, ImpactEta.LiveMin(Falling(50f, 0.25f, 0.5f)), 1e-6f, "순서와 상관없다");
        }

        [Test]
        public void LiveMin_SkipsMeteorsThatAreNotAlive()
        {
            List<FallingStub> list = Falling(1f, 40f, 20f);
            list[0].Alive = false;
            Assert.AreEqual(20f, ImpactEta.LiveMin(list), 1e-6f, "죽은 운석(1초)은 건너뛴다");
            list[1].Alive = false;
            list[2].Alive = false;
            Assert.IsTrue(IsNone(ImpactEta.LiveMin(list)), "모두 죽었으면 없음(+무한대)");
        }

        [Test]
        public void LiveMin_SkipsInfiniteAndNaNTimes_SoAFloatingMeteorNeverHidesTheOthers()
        {
            // 낙하 속도 0 인 운석은 남은 시간이 +무한대다 (Meteor.SecondsToImpact). NaN 은 정수로 바꾸면 정의되지 않으니 여기서 걸러야 한다.
            List<FallingStub> list = Falling(float.PositiveInfinity, float.NaN, float.NegativeInfinity, 25f);
            Assert.AreEqual(25f, ImpactEta.LiveMin(list), 1e-6f);
            Assert.IsTrue(IsNone(ImpactEta.LiveMin(Falling(float.PositiveInfinity, float.NaN))), "쓸 수 있는 값이 하나도 없으면 없음");
            Assert.IsTrue(IsNone(ImpactEta.LiveMin(Falling(float.NegativeInfinity))));
        }

        [Test]
        public void LiveMin_CountsAnAlreadyArrivedMeteorAsZero()
        {
            Assert.AreEqual(0f, ImpactEta.LiveMin(Falling(-3f, 10f)), 0f, "이미 닿은 운석(음수)은 0 초");
            Assert.AreEqual(0f, ImpactEta.LiveMin(Falling(0f, 10f)), 0f);
        }

        [Test]
        public void LiveMin_OfNothing_IsPositiveInfinity()
        {
            Assert.IsTrue(IsNone(ImpactEta.LiveMin<FallingStub>(null)), "목록이 없다");
            Assert.IsTrue(IsNone(ImpactEta.LiveMin(new List<FallingStub>())), "빈 목록");
            var withNull = new List<FallingStub> { null, new FallingStub { Seconds = 9f } };
            Assert.AreEqual(9f, ImpactEta.LiveMin(withNull), 1e-6f, "null 항목은 건너뛴다");
        }

        // ── 무엇을 보여 주는가 ──────────────────────────────────

        static EtaKind Eta(float live, float pending, float estimate, out float seconds) => ImpactEta.Compute(live, pending, estimate, out seconds);

        [Test]
        public void Compute_PicksTheSmallerOfTheFallingAndThePendingTime_AsAnExactValue()
        {
            Assert.AreEqual(EtaKind.Exact, Eta(50f, 30f, 10f, out float seconds));
            Assert.AreEqual(30f, seconds, 1e-6f, "대기 중인 운석이 떨어지는 운석보다 먼저 닿는다 (생성이 흩어지는 12초 동안)");

            Assert.AreEqual(EtaKind.Exact, Eta(20f, 30f, 10f, out seconds));
            Assert.AreEqual(20f, seconds, 1e-6f, "떨어지는 운석이 더 먼저 닿는다");

            Assert.AreEqual(EtaKind.Exact, Eta(float.PositiveInfinity, 30f, float.PositiveInfinity, out seconds));
            Assert.AreEqual(30f, seconds, 1e-6f, "떨어지는 운석이 없고 대기 중인 운석만 있다");

            Assert.AreEqual(EtaKind.Exact, Eta(20f, float.PositiveInfinity, float.PositiveInfinity, out seconds));
            Assert.AreEqual(20f, seconds, 1e-6f, "대기 중인 운석이 없고 떨어지는 운석만 있다");

            Assert.AreEqual(EtaKind.Exact, Eta(20f, 20f, float.PositiveInfinity, out seconds));
            Assert.AreEqual(20f, seconds, 1e-6f, "동률");
        }

        [Test]
        public void Compute_PrefersTheExactTime_EvenWhenTheEstimateIsSmaller()
        {
            // 예상은 '다음 웨이브의 첫 운석' 이라 이미 떨어지는 운석이 있으면 쓰지 않는다 - 예상이 더 작아도 정확한 값이 이긴다
            Assert.AreEqual(EtaKind.Exact, Eta(500f, float.PositiveInfinity, 203f, out float seconds));
            Assert.AreEqual(500f, seconds, 1e-6f);
            Assert.AreEqual(EtaKind.Exact, Eta(float.PositiveInfinity, 400f, 203f, out seconds));
            Assert.AreEqual(400f, seconds, 1e-6f);
        }

        [Test]
        public void Compute_FallsBackToTheEstimate_WhenNothingFallsOrWaits()
        {
            Assert.AreEqual(EtaKind.Estimate, Eta(float.PositiveInfinity, float.PositiveInfinity, 203f, out float seconds));
            Assert.AreEqual(203f, seconds, 1e-6f, "첫 웨이브 전: 다음 웨이브까지 + 가장 빠른 낙하 시간");
            Assert.AreEqual(EtaKind.Estimate, Eta(float.NaN, float.NaN, 12.5f, out seconds), "NaN 도 후보가 아니다");
            Assert.AreEqual(12.5f, seconds, 1e-6f);
        }

        [Test]
        public void Compute_IsNone_WhenNothingIsKnown_AndTheTimeIsZero()
        {
            float inf = float.PositiveInfinity;
            Assert.AreEqual(EtaKind.None, Eta(inf, inf, inf, out float seconds), "웨이브가 멈춰 있고 운석도 없다");
            Assert.AreEqual(0f, seconds, 0f);
            Assert.AreEqual(EtaKind.None, Eta(float.NaN, float.NaN, float.NaN, out seconds));
            Assert.AreEqual(0f, seconds, 0f);
            Assert.AreEqual(EtaKind.None, Eta(float.NegativeInfinity, inf, float.NegativeInfinity, out seconds), "-무한대도 후보가 아니다");
            Assert.AreEqual(EtaKind.None, default(EtaKind), "기본값은 없음");
        }

        [Test]
        public void Compute_NeverReturnsANegativeOrNonFiniteTime()
        {
            Assert.AreEqual(EtaKind.Exact, Eta(-4f, float.PositiveInfinity, float.PositiveInfinity, out float seconds));
            Assert.AreEqual(0f, seconds, 0f, "이미 닿은 운석은 0 초");
            Assert.AreEqual(EtaKind.Estimate, Eta(float.PositiveInfinity, float.PositiveInfinity, -1f, out seconds));
            Assert.AreEqual(0f, seconds, 0f);

            var values = new[] { float.NegativeInfinity, -5f, 0f, 0.5f, 9.95f, 10f, 1e9f, float.PositiveInfinity, float.NaN };
            foreach (float live in values)
            {
                foreach (float pending in values)
                {
                    foreach (float estimate in values)
                    {
                        EtaKind kind = Eta(live, pending, estimate, out seconds);
                        string who = "live=" + live + " pending=" + pending + " estimate=" + estimate;
                        Assert.IsFalse(float.IsNaN(seconds) || float.IsInfinity(seconds), who + ": 결과 시간은 항상 유한하다");
                        Assert.GreaterOrEqual(seconds, 0f, who);
                        if (kind == EtaKind.None) Assert.AreEqual(0f, seconds, 0f, who + ": 없음이면 0");
                    }
                }
            }
        }

        // ── 화면에 보이는 정수와 10초 경계 ────────────────────────

        [Test]
        public void DisplayValue_ShowsATenthBelowTenSeconds_AndWholeSecondsFromTen()
        {
            // 모드는 반올림한 10분의 1초로 정한다: 9.96초는 "10.0" 이 아니라 정수 모드의 "10" 이다
            var table = new (float seconds, bool tenths, int value)[]
            {
                (0f, true, 0), (0.04f, true, 0), (0.06f, true, 1), (4.5f, true, 45), (9.94f, true, 99),
                (9.96f, false, 10), (10f, false, 10), (10.44f, false, 10), (10.5f, false, 11), (11f, false, 11),
                (203f, false, 203), (202.75f, false, 203), (202.4f, false, 202), (99999f, false, 99999),
            };
            var report = new StringBuilder();
            foreach (var row in table)
            {
                int value = ImpactEta.DisplayValue(row.seconds, out bool tenths);
                Assert.AreEqual(row.tenths, tenths, row.seconds + "초: 모드");
                Assert.AreEqual(row.value, value, row.seconds + "초: 값");
                report.Append(row.seconds).Append("초 -> ").Append(HudText.ImpactNumber(value, tenths)).Append(" / ");
            }
            Metric.Log("착탄 시간 표시 (10초 경계): " + report);
        }

        [Test]
        public void DisplayValue_ClampsNaNNegativeAndInfiniteInputs_SoTheIntegerCastIsAlwaysDefined()
        {
            Assert.AreEqual(0, ImpactEta.DisplayValue(float.NaN, out bool tenths));
            Assert.IsTrue(tenths, "NaN 은 0 초");
            Assert.AreEqual(0, ImpactEta.DisplayValue(-5f, out tenths));
            Assert.IsTrue(tenths);
            Assert.AreEqual((int)ImpactEta.MaxDisplaySeconds, ImpactEta.DisplayValue(float.PositiveInfinity, out tenths), "무한대는 상한으로 자른다");
            Assert.IsFalse(tenths);
            Assert.AreEqual((int)ImpactEta.MaxDisplaySeconds, ImpactEta.DisplayValue(float.MaxValue, out tenths), "아주 큰 값도 상한");
            Assert.AreEqual((int)ImpactEta.MaxDisplaySeconds, ImpactEta.DisplayValue(1e9f, out tenths));
            Assert.AreEqual(0, ImpactEta.DisplayValue(float.NegativeInfinity, out tenths));
            Assert.IsTrue(tenths);
        }

        /// <summary>화면에 보이는 값을 한 숫자로 (소수 모드는 10분의 1 단위, 정수 모드는 초): 카운트다운의 단조 확인용</summary>
        static double Shown(float seconds)
        {
            int value = ImpactEta.DisplayValue(seconds, out bool tenths);
            return tenths ? value / 10.0 : value;
        }

        [Test]
        public void TheShownNumber_NeverGoesUpWhileTheCountdownRuns_AcrossTheTenSecondBoundary()
        {
            double previous = double.MaxValue;
            for (int i = 3000; i >= 0; i--)
            {
                float seconds = i / 100f;   // 30.00 초부터 0.01 초씩 내려간다
                double shown = Shown(seconds);
                Assert.LessOrEqual(shown, previous + 1e-9, seconds + "초에서 보이는 숫자가 거꾸로 올라갔다");
                previous = shown;
            }
            Assert.AreEqual(0.0, previous, 0.0, "마지막은 0.0");
        }

        [Test]
        public void TheKey_ChangesOncePerWholeSecondAboveTen_AndOncePerTenthBelow()
        {
            // 203 초에서 0 초까지 0.01 초씩 내리며 서로 다른 (모드, 값) 키를 센다: 정수 초 10~203 = 194 개 + 10분의 1초 0.0~9.9 = 100 개 = 294 번만 문자열을 새로 만든다 (0.01초마다가 아니다)
            var keys = new HashSet<long>();
            for (int i = 20300; i >= 0; i--)
            {
                int value = ImpactEta.DisplayValue(i / 100f, out bool tenths);
                keys.Add((tenths ? 0L : 1000000L) + value);
            }
            Assert.AreEqual(294, keys.Count, "203 초 카운트다운 전체의 서로 다른 키 수");
            Metric.Log("착탄 시간 키: 203초 -> 0초 카운트다운 동안 문자열을 새로 만드는 횟수 " + keys.Count + " (정수 초 194 + 10분의 1초 100)");
        }

        [Test]
        public void ThePipeline_FromTheThreeCandidatesToTheText_MatchesTheDesignExamples()
        {
            // 명세 예: 떨어지는 운석 203 초 -> "운석 착탄까지 203초", 운석이 없으면 첫 웨이브 예상 "약 203초", 4.5 초 -> "4.5초"
            Assert.AreEqual("운석 착탄까지 <b>203</b>초", Line(203.2f, float.PositiveInfinity, 50f));
            Assert.AreEqual("운석 착탄까지 <b>4.5</b>초", Line(float.PositiveInfinity, 4.46f, 50f));
            Assert.AreEqual("운석 착탄까지 약 <b>203</b>초", Line(float.PositiveInfinity, float.PositiveInfinity, 202.75f));
            Assert.AreEqual("운석 착탄까지 -", Line(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity));
            Assert.AreEqual("운석 착탄까지 <b>0.0</b>초", Line(0f, float.PositiveInfinity, float.PositiveInfinity), "닿는 순간");
            Assert.AreEqual("운석 착탄까지 <b>99999</b>초", Line(float.MaxValue, float.PositiveInfinity, float.PositiveInfinity), "아주 느린 운석은 상한");
        }

        /// <summary>HUD 가 하는 일을 그대로 이은 것: 세 후보 -> 종류와 시간 -> 보이는 정수 -> 두 번째 줄 글자</summary>
        static string Line(float live, float pending, float estimate)
        {
            EtaKind kind = ImpactEta.Compute(live, pending, estimate, out float seconds);
            int value = 0;
            bool tenths = false;
            if (kind != EtaKind.None) value = ImpactEta.DisplayValue(seconds, out tenths);
            return HudText.ImpactLine(kind, value, tenths);
        }
    }

    /// <summary>
    /// 웨이브 패널 · 길게 누르기 진행 막대의 순수 부분 (5차 1단계): 문구(<see cref="HudText.WaveTitle"/> · <see cref="HudText.ImpactLine"/> · <see cref="HudText.WavePanel"/> · <see cref="HudText.HoldLabel"/>),
    /// 진행 비율 -> 정수 퍼센트(<see cref="HudHoldBar.PercentOf"/>), 막대의 화면 배치(<see cref="HudHoldBar.Box"/>)가 어느 해상도에서도 화면 안이고 다른 패널과 겹치지 않는가.
    /// </summary>
    public class WavePanelAndHoldBarTests
    {
        static readonly Vector2Int[] Resolutions =
        {
            new Vector2Int(1280, 720), new Vector2Int(1920, 1080), new Vector2Int(2560, 1440), new Vector2Int(1024, 768),
            new Vector2Int(2560, 1080), new Vector2Int(3440, 1440),
        };

        const string Hex = "FF7340";

        // ── 문구 ────────────────────────────────────────────────

        [Test]
        public void ImpactNumber_WritesATenthWithADot_OrWholeSeconds()
        {
            Assert.AreEqual("0.0", HudText.ImpactNumber(0, true));
            Assert.AreEqual("0.5", HudText.ImpactNumber(5, true));
            Assert.AreEqual("4.5", HudText.ImpactNumber(45, true));
            Assert.AreEqual("9.9", HudText.ImpactNumber(99, true));
            Assert.AreEqual("10", HudText.ImpactNumber(10, false));
            Assert.AreEqual("203", HudText.ImpactNumber(203, false));
            Assert.AreEqual("99999", HudText.ImpactNumber(99999, false));
            Assert.AreEqual("0.0", HudText.ImpactNumber(-3, true), "음수는 0");
            Assert.AreEqual("0", HudText.ImpactNumber(-3, false));
        }

        [Test]
        public void ImpactLine_HasThreeForms_AndOnlyTheNumberIsBold()
        {
            Assert.AreEqual("운석 착탄까지 <b>203</b>초", HudText.ImpactLine(EtaKind.Exact, 203, false));
            Assert.AreEqual("운석 착탄까지 <b>4.5</b>초", HudText.ImpactLine(EtaKind.Exact, 45, true));
            Assert.AreEqual("운석 착탄까지 약 <b>203</b>초", HudText.ImpactLine(EtaKind.Estimate, 203, false), "'약' 이 맨 앞 글자 (굵은 숫자 밖)");
            Assert.AreEqual("운석 착탄까지 약 <b>9.9</b>초", HudText.ImpactLine(EtaKind.Estimate, 99, true));
            Assert.AreEqual("운석 착탄까지 -", HudText.ImpactLine(EtaKind.None, 0, false));
            Assert.AreEqual("운석 착탄까지 -", HudText.ImpactLine(EtaKind.None, 203, true), "없음이면 값은 쓰지 않는다");
            StringAssert.StartsWith("운석 착탄까지 약", HudText.ImpactLine(EtaKind.Estimate, 12, false), "예상은 '운석 착탄까지 약' 으로 시작한다");
        }

        [Test]
        public void WaveTitle_HasNoTagAtX1_AndABoldTagOtherwise_WithTheEffectiveMultiplierInsideIt()
        {
            Assert.AreEqual("운석 이벤트 3", HudText.WaveTitle(3, 1, 0, Hex), "x1 에는 태그가 없다");
            Assert.AreEqual("운석 이벤트 3", HudText.WaveTitle(3, 1, 98, Hex), "x1 이면 실제 배속 값이 있어도 쓰지 않는다");
            Assert.AreEqual("운석 이벤트 3  <color=#" + Hex + "><b>x16</b></color>", HudText.WaveTitle(3, 16, 0, Hex));
            Assert.AreEqual("운석 이벤트 3  <color=#" + Hex + "><b>x16 (실제 x9.8)</b></color>", HudText.WaveTitle(3, 16, 98, Hex), "구동이 잘리면 괄호까지 한 덩어리 굵은 태그");
            Assert.AreEqual("운석 이벤트 12  <b>x64 (실제 x32.0)</b>", HudText.WaveTitle(12, 64, 320, string.Empty), "색 없이 굵게만");
            Assert.AreEqual("운석 이벤트 0  <b>x2 (실제 x0.5)</b>", HudText.WaveTitle(0, 2, 5, null));
            StringAssert.Contains("x16 (실제 x9.8)", HudText.WaveTitle(3, 16, 98, Hex), "태그 글자는 서식 코드에 끊기지 않는다");
        }

        [Test]
        public void WavePanel_IsTheTitleThenTheImpactLine_AndTheEndedWordOnGameOver()
        {
            Assert.AreEqual("운석 이벤트 3\n운석 착탄까지 <b>203</b>초", HudText.WavePanel(3, 1, 0, Hex, false, EtaKind.Exact, 203, false));
            Assert.AreEqual("운석 이벤트 3  <color=#" + Hex + "><b>x16</b></color>\n운석 착탄까지 약 <b>4.5</b>초", HudText.WavePanel(3, 16, 0, Hex, false, EtaKind.Estimate, 45, true));
            Assert.AreEqual("운석 이벤트 3\n운석 착탄까지 -", HudText.WavePanel(3, 1, 0, Hex, false, EtaKind.None, 0, false));
            Assert.AreEqual("운석 이벤트 3\n종료", HudText.WavePanel(3, 1, 0, Hex, true, EtaKind.Exact, 203, false), "게임오버면 착탄 줄 입력은 쓰지 않는다");
            Assert.AreEqual("운석 이벤트 3  <color=#" + Hex + "><b>x16</b></color>\n종료", HudText.WavePanel(3, 16, 0, Hex, true, EtaKind.None, 0, false), "배속 태그는 게임오버에도 1줄에 남는다");

            // 어느 조합이든 서식 코드가 짝이 맞고 줄은 정확히 둘이다
            foreach (int multiplier in new[] { 1, 2, 64 })
            {
                foreach (int effective in new[] { 0, 5, 98, 640 })
                {
                    foreach (EtaKind kind in new[] { EtaKind.None, EtaKind.Exact, EtaKind.Estimate })
                    {
                        foreach (bool over in new[] { false, true })
                        {
                            string text = HudText.WavePanel(7, multiplier, effective, Hex, over, kind, 45, true);
                            string who = "x" + multiplier + " 실제 " + effective + " " + kind + " 종료 " + over + " -> " + text;
                            Assert.AreEqual(2, text.Split('\n').Length, who);
                            Assert.AreEqual(Count(text, "<b>"), Count(text, "</b>"), who + ": 굵게 짝");
                            Assert.AreEqual(Count(text, "<color"), Count(text, "</color>"), who + ": 색 짝");
                        }
                    }
                }
            }
        }

        static int Count(string text, string token)
        {
            int count = 0;
            for (int at = text.IndexOf(token, StringComparison.Ordinal); at >= 0; at = text.IndexOf(token, at + token.Length, StringComparison.Ordinal)) count++;
            return count;
        }

        [Test]
        public void HoldLabel_IsTheVerbThePercentAndTheTargetName()
        {
            Assert.AreEqual("철거 62%  기관총 포탑", HudText.HoldLabel("철거", 62, "기관총 포탑"));
            Assert.AreEqual("철거 0%", HudText.HoldLabel("철거", 0, null), "대상 이름이 없으면 퍼센트까지만");
            Assert.AreEqual("철거 100%", HudText.HoldLabel("철거", 100, string.Empty));
            Assert.AreEqual("철거 100%  송전탑", HudText.HoldLabel("철거", 150, "송전탑"), "100 으로 자른다");
            Assert.AreEqual("철거 0%", HudText.HoldLabel("철거", -5, null), "0 으로 자른다");
            Assert.AreEqual("채집 5%  나무", HudText.HoldLabel("채집", 5, "나무"), "4단계 채집이 같은 라벨을 쓴다");
        }

        // ── 진행 비율 -> 정수 퍼센트 ──────────────────────────────

        [Test]
        public void PercentOf_RoundsDown_ReachesOneHundredOnlyWhenFull_AndSurvivesBadInput()
        {
            var table = new (float progress, int percent)[]
            {
                (0f, 0), (-0.2f, 0), (float.NaN, 0), (float.NegativeInfinity, 0), (0.004f, 0), (0.01f, 1), (0.07f, 7), (0.29f, 29), (0.5f, 50),
                (0.57f, 57), (0.58f, 58), (0.62f, 62), (0.999f, 99), (0.9999f, 99), (0.9999999f, 99), (1f, 100), (1.7f, 100), (float.PositiveInfinity, 100),
            };
            foreach (var row in table)
            {
                Assert.AreEqual(row.percent, HudHoldBar.PercentOf(row.progress), "진행 " + row.progress);
            }
        }

        [Test]
        public void PercentOf_IsNeverDecreasing_AsTheProgressGrows()
        {
            int previous = 0;
            for (int i = 0; i <= 1000; i++)
            {
                int percent = HudHoldBar.PercentOf(i / 1000f);
                Assert.GreaterOrEqual(percent, previous, "진행 " + i / 1000f);
                Assert.LessOrEqual(percent, 100);
                previous = percent;
            }
            Assert.AreEqual(100, previous);
        }

        // ── 막대 배치 ───────────────────────────────────────────

        [Test]
        public void TheHoldBar_SitsBelowTheCrosshair_InsideTheScreen_AndClearOfEveryPanel_AtTheSixResolutions()
        {
            var hud = new HudConfig();
            var report = new StringBuilder();
            foreach (Vector2Int res in Resolutions)
            {
                Vector2 canvas = HudLayout.CanvasSize(res.x, res.y);
                Rect bar = HudHoldBar.Box.ToRect(canvas);
                Rect crosshair = HudLayout.Crosshair.ToRect(canvas);

                Assert.AreEqual(80f, bar.width, 1e-3f, res + " 가로");
                Assert.AreEqual(8f, bar.height, 1e-3f, res + " 세로");
                Assert.AreEqual(canvas.x * 0.5f, bar.center.x, 1e-3f, res + " 가로 가운데");
                Assert.Greater(bar.yMin, crosshair.yMax, res + " 십자선 아래 (화면 좌표는 아래로 늘어난다)");
                Assert.IsTrue(HudLayout.Inside(bar, canvas), res + " 막대 " + bar + " 이(가) 캔버스 " + canvas + " 밖");
                foreach (NamedRect panel in HudLayout.Panels(canvas, hud))
                {
                    Assert.IsFalse(HudLayout.Overlaps(bar, panel.Rect), res + " 막대 " + bar + " 와(과) " + panel.Name + " " + panel.Rect + " 가 겹친다");
                }
                report.Append(res.x).Append('x').Append(res.y).Append(' ').Append(bar).Append("; ");
            }
            Metric.Log("철거 진행 막대 배치(캔버스 좌표): " + report);
        }

        [Test]
        public void TheHoldBar_IsNotAPanel_WhileVitalsHotbarAndCompassBringThePanelCountToFourteen()
        {
            // 막대는 길게 누르는 동안에만 뜨는 십자선 아래 작은 막대라 패널 목록(겹침 검사 대상)에 넣지 않는다 (위 시험이 따로 겹침을 본다)
            var panels = HudLayout.Panels(new Vector2(1920f, 1080f), new HudConfig());
            Assert.AreEqual(14, panels.Count, "체력·실제 아홉 칸 핫바·나침반 패널을 모두 포함한다");
            bool vitals = false, hotbar = false, compass = false;
            foreach (NamedRect panel in panels)
            {
                Assert.AreNotEqual("HoldBar", panel.Name, "길게 누르기 막대는 별도 겹침 검사이며 패널이 아니다");
                if (panel.Name == "Vitals") vitals = true;
                if (panel.Name == "Hotbar") hotbar = true;
                if (panel.Name == "Compass") compass = true;
            }
            Assert.IsTrue(vitals);
            Assert.IsTrue(hotbar);
            Assert.IsTrue(compass);
            Assert.AreEqual(new Vector2(430f, 92f), HudLayout.TopRight.Size, "운석 이벤트 패널 크기는 그대로 (두 줄이 들어간다)");
        }
    }
}
