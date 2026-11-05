using System;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 우주선 HUD 문구 (3차 2단계, 순수 함수): 계기 패널의 속도 · 천체와 고도 · 고도 유지 옵션(9차 6단계) · 착륙 가능 여부(<see cref="LandingReadiness"/> 5가지) · 보조 장치 · 하차 줄과
    /// 하단 안내 줄(탑승 · 건조 · 호출). 경계: 반올림 0.49/0.5, 음수 · NaN, 착륙 한계(경사 25도 · 속도 10m/s) 바로 위, 자원이 모자랄 때의 경고색.
    /// 실제 패널이 이 문구를 쓰고 값이 바뀔 때만 다시 만드는지는 PlayMode <c>HudShipPanelPlayTests</c> / <c>HudAllocationPlayTests</c>.
    /// </summary>
    public class HudShipTextTests
    {
        // ── 화면에 보이는 정수 ──────────────────────────────────

        [Test]
        public void Whole_RoundsToTheNearestInteger_AndTurnsNegativeAndNaNIntoZero()
        {
            Assert.AreEqual(0, HudText.Whole(0f));
            Assert.AreEqual(0, HudText.Whole(0.49f), "0.5 미만은 내린다");
            Assert.AreEqual(1, HudText.Whole(0.5f), "0.5 는 올린다");
            Assert.AreEqual(123, HudText.Whole(123.4f));
            Assert.AreEqual(124, HudText.Whole(123.5f));
            Assert.AreEqual(432, HudText.Whole(432.2f));
            Assert.AreEqual(1800, HudText.Whole(1800f), "부스트 최고 속도 600 x 3");
            Assert.AreEqual(0, HudText.Whole(-3f), "음수는 0");
            Assert.AreEqual(0, HudText.Whole(-0.4f));
            Assert.AreEqual(0, HudText.Whole(float.NaN), "NaN 은 0");
            Assert.AreEqual(int.MaxValue, HudText.Whole(float.PositiveInfinity), "무한대는 int 상한으로 막는다");
            Assert.AreEqual(int.MaxValue, HudText.Whole(1e12f));
        }

        [Test]
        public void Limit_RoundsDown_AndOverLimit_NeverLooksLikeItIsWithinTheLimit()
        {
            Assert.AreEqual(25, HudText.Limit(25f));
            Assert.AreEqual(25, HudText.Limit(25.9f), "한계의 소수는 내린다");
            Assert.AreEqual(10, HudText.Limit(10f));
            Assert.AreEqual(0, HudText.Limit(0f));
            Assert.AreEqual(0, HudText.Limit(-4f));
            Assert.AreEqual(0, HudText.Limit(float.NaN));

            // 한계를 넘은 값: 반올림하면 한계 이하로 보이는 값(경사 25.4도 -> 25)은 한계 + 1 로 올린다 ('경사 25도 / 최대 25도 - 불가' 는 어긋난다)
            Assert.AreEqual(26, HudText.OverLimit(25.01f, 25f));
            Assert.AreEqual(26, HudText.OverLimit(25.4f, 25f));
            Assert.AreEqual(26, HudText.OverLimit(25.6f, 25f), "반올림하면 이미 한계 + 1");
            Assert.AreEqual(31, HudText.OverLimit(31.2f, 25f));
            Assert.AreEqual(11, HudText.OverLimit(10.3f, 10f));
            Assert.AreEqual(14, HudText.OverLimit(14.4f, 10f));
            Assert.AreEqual(13, HudText.OverLimit(12.6f, 12.5f), "소수 한계 12.5 의 표시 한계는 12 -> 12.6 은 13");
        }

        // ── 속도 · 고도 줄 ──────────────────────────────────────

        [Test]
        public void TheSpeedLine_ShowsTheWholeMetersPerSecond()
        {
            Assert.AreEqual("속도  123 m/s", HudText.ShipSpeed(123), "명세 예시 그대로");
            Assert.AreEqual("속도  0 m/s", HudText.ShipSpeed(0));
            Assert.AreEqual("속도  10 m/s", HudText.ShipSpeed(10));
            Assert.AreEqual("속도  1800 m/s", HudText.ShipSpeed(1800));
            Assert.AreEqual("속도  0 m/s", HudText.ShipSpeed(-5), "음수는 0");
            Metric.Log($"우주선 속도 줄: '{HudText.ShipSpeed(123)}' / 정지 '{HudText.ShipSpeed(0)}' / 부스트 '{HudText.ShipSpeed(1800)}'");
        }

        [Test]
        public void TheAltitudeLine_NamesTheNearestBody_AndShowsADashWhenThereIsNone()
        {
            Assert.AreEqual("행성  고도 432 m", HudText.ShipAltitude("행성", 432), "명세 예시 그대로");
            Assert.AreEqual("소행성 L1  고도 0 m", HudText.ShipAltitude("소행성 L1", 0));
            Assert.AreEqual("소행성 H2  고도 12345 m", HudText.ShipAltitude("소행성 H2", 12345));
            Assert.AreEqual("행성  고도 0 m", HudText.ShipAltitude("행성", -2), "음수는 0");
            Assert.AreEqual("-", HudText.ShipAltitude(null, 432), "가까운 천체를 모르면 줄 전체가 -");
            Assert.AreEqual("-", HudText.ShipAltitude(string.Empty, 0));
            Assert.AreEqual(HudText.NoBodyName, HudText.ShipAltitude(null, 5), "현재 천체 줄과 같은 표시");
            Metric.Log($"우주선 고도 줄: '{HudText.ShipAltitude("행성", 432)}' / '{HudText.ShipAltitude("소행성 L1", 85)}' / 천체 없음 '{HudText.ShipAltitude(null, 0)}'");
        }

        [Test]
        public void TheAltitudeHoldText_SaysTheOptionState_AndAlwaysShowsItsToggleKey()
        {
            // 9차 6단계: 고도 줄의 '유지 켬/끔 [C]' - 고도 자동 유지 옵션의 지금 상태와 그것을 켜고 끄는 키 (실제 패널 글자는 PlayMode HudShipPanelPlayTests 가 단정한다)
            Assert.AreEqual("유지 켬 [C]", HudText.ShipAltitudeHold(true), "옵션 켬: 앞뒤 공백 없이, 키 C 를 함께");
            Assert.AreEqual("유지 끔 [C]", HudText.ShipAltitudeHold(false), "옵션 끔");
            Assert.AreNotEqual(HudText.ShipAltitudeHold(true), HudText.ShipAltitudeHold(false), "켬과 끔은 다른 문구");

            // 둘 다 [C] 로 끝나고, 다른 줄에 있는 키(감속 보조 X · 수평 보정 H · 수직 추력 R/F · 하차 E · 이륙 Space)는 섞이지 않는다
            foreach (bool on in new[] { true, false })
            {
                string text = HudText.ShipAltitudeHold(on);
                StringAssert.StartsWith("유지 ", text);
                StringAssert.EndsWith("[C]", text, (on ? "켬" : "끔") + ": 키가 맨 끝");
                foreach (string other in new[] { "[X]", "[H]", "[R/F]", "[E]", "[Space]" }) StringAssert.DoesNotContain(other, text, (on ? "켬" : "끔") + ": 다른 줄의 키 " + other + " 가 섞이지 않는다");
            }

            // 보조 장치 줄은 그대로다: C 키는 고도 줄에만 있다 (X · H 는 보조 장치 줄)
            foreach (bool assist in new[] { true, false })
            {
                foreach (bool level in new[] { true, false }) StringAssert.DoesNotContain("[C]", HudText.ShipAssist(assist, level), "C 키는 보조 장치 줄에 없다");
            }
            Metric.Log($"우주선 고도 유지 문구: 켬 '{HudText.ShipAltitudeHold(true)}' / 끔 '{HudText.ShipAltitudeHold(false)}'");
        }

        // ── 착륙 줄 ─────────────────────────────────────────────

        [Test]
        public void TheLandingLine_HasAFormForEveryReadiness()
        {
            Assert.AreEqual("접지: -", HudText.ShipLanding(LandingReadiness.Away, 0, 0, 0, 0), "착륙할 만큼 가깝지 않다");
            Assert.AreEqual("접지: 가능", HudText.ShipLanding(LandingReadiness.Ready, 0, 0, 0, 0));
            Assert.AreEqual("접지: 불가 (경사 31도 / 최대 25도)", HudText.ShipLanding(LandingReadiness.TooTilted, 31, 0, 25, 0), "명세 예시 그대로");
            Assert.AreEqual("접지: 불가 (속도 14 m/s / 최대 10)", HudText.ShipLanding(LandingReadiness.TooFast, 0, 14, 0, 10), "명세 예시 그대로");
            Assert.AreEqual("접지: 불가 (경사 31도 · 속도 14 m/s)", HudText.ShipLanding(LandingReadiness.TiltedAndFast, 31, 14, 0, 0), "명세 예시 그대로");

            // 문구에 쓰이지 않는 숫자는 무시한다
            Assert.AreEqual("접지: -", HudText.ShipLanding(LandingReadiness.Away, 90, 500, 25, 10));
            Assert.AreEqual("접지: 가능", HudText.ShipLanding(LandingReadiness.Ready, 12, 3, 25, 10));
            Assert.AreEqual("접지: 불가 (경사 31도 / 최대 25도)", HudText.ShipLanding(LandingReadiness.TooTilted, 31, 99, 25, 99), "경사 불가는 속도를 보여 주지 않는다");
            Assert.AreEqual("접지: 불가 (속도 14 m/s / 최대 10)", HudText.ShipLanding(LandingReadiness.TooFast, 99, 14, 99, 10), "속도 불가는 경사를 보여 주지 않는다");
            Assert.AreEqual("접지: -", HudText.ShipLanding((LandingReadiness)99, 1, 2, 3, 4), "알 수 없는 값은 멀다와 같다");

            // 5가지가 서로 다른 문구고 모두 '접지: ' 로 시작한다
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (LandingReadiness readiness in Enum.GetValues(typeof(LandingReadiness)))
            {
                string text = HudText.ShipLanding(readiness, 31, 14, 25, 10);
                StringAssert.StartsWith("접지: ", text, readiness.ToString());
                Assert.IsTrue(seen.Add(text), readiness + " 의 문구가 다른 값과 같다: " + text);
            }
            Assert.AreEqual(5, seen.Count);
            Metric.Log($"우주선 착륙 줄: 멀다 '{HudText.ShipLanding(LandingReadiness.Away, 0, 0, 0, 0)}' / 가능 '{HudText.ShipLanding(LandingReadiness.Ready, 0, 0, 0, 0)}' / 경사 '{HudText.ShipLanding(LandingReadiness.TooTilted, 31, 0, 25, 0)}' / 속도 '{HudText.ShipLanding(LandingReadiness.TooFast, 0, 14, 0, 10)}' / 둘 다 '{HudText.ShipLanding(LandingReadiness.TiltedAndFast, 31, 14, 0, 0)}'");
        }

        [Test]
        public void TheLandingNumbers_ZeroWhatTheTextDoesNotShow_SoTheKeyOnlyChangesWhenTheTextDoes()
        {
            int t, s, lt, ls;
            // 멀다 · 가능: 경사 · 속도가 달라도 넷 모두 0 (그래서 키가 그대로 -> 문자열을 다시 만들지 않는다)
            foreach (LandingReadiness quiet in new[] { LandingReadiness.Away, LandingReadiness.Ready })
            {
                HudText.ShipLandingNumbers(quiet, 3.2f, 7.7f, 25f, 10f, out t, out s, out lt, out ls);
                Assert.AreEqual((0, 0, 0, 0), (t, s, lt, ls), quiet + " 은 숫자를 쓰지 않는다");
                HudText.ShipLandingNumbers(quiet, 24.9f, 0.1f, 25f, 10f, out t, out s, out lt, out ls);
                Assert.AreEqual((0, 0, 0, 0), (t, s, lt, ls), quiet + " 은 경사 · 속도가 달라도 같다");
            }
            // 경사 불가: 경사(넘은 값) + 한계
            HudText.ShipLandingNumbers(LandingReadiness.TooTilted, 31.2f, 99f, 25f, 10f, out t, out s, out lt, out ls);
            Assert.AreEqual((31, 0, 25, 0), (t, s, lt, ls));
            // 속도 불가: 속도(넘은 값) + 한계
            HudText.ShipLandingNumbers(LandingReadiness.TooFast, 99f, 14.2f, 25f, 10f, out t, out s, out lt, out ls);
            Assert.AreEqual((0, 14, 0, 10), (t, s, lt, ls));
            // 둘 다: 경사 + 속도 (한계는 문구에 없다)
            HudText.ShipLandingNumbers(LandingReadiness.TiltedAndFast, 31.2f, 14.2f, 25f, 10f, out t, out s, out lt, out ls);
            Assert.AreEqual((31, 14, 0, 0), (t, s, lt, ls));
            // 한계 바로 위: 반올림하면 한계와 같아 보이는 값은 한계 + 1 로 올린다
            HudText.ShipLandingNumbers(LandingReadiness.TooTilted, 25.4f, 0f, 25f, 10f, out t, out s, out lt, out ls);
            Assert.AreEqual((26, 0, 25, 0), (t, s, lt, ls), "경사 25.4도는 불가인데 반올림하면 25 -> 26 으로 올려 '25도 / 최대 25도' 가 되지 않게");
            HudText.ShipLandingNumbers(LandingReadiness.TooFast, 0f, 10.3f, 25f, 10f, out t, out s, out lt, out ls);
            Assert.AreEqual((0, 11, 0, 10), (t, s, lt, ls), "속도 10.3 m/s 는 불가인데 반올림하면 10 -> 11");
        }

        [Test]
        public void TheLandingLine_AgreesWithTheRealLandingRule_AtAndJustAboveTheLimits()
        {
            var c = new SpaceshipConfig();
            Assert.AreEqual(25f, c.landingMaxTiltDeg, "기본 한계 25도");
            Assert.AreEqual(10f, c.landingMaxSpeed, "기본 한계 10 m/s");

            // 경계 값은 가능 (이하), 바로 위부터 불가
            Assert.AreEqual("접지: 가능", LandingLine(25f, 10f, c));
            Assert.AreEqual("접지: 불가 (경사 26도 / 최대 25도)", LandingLine(25.0001f, 10f, c), "경사 한계 바로 위");
            Assert.AreEqual("접지: 불가 (속도 11 m/s / 최대 10)", LandingLine(25f, 10.0001f, c), "속도 한계 바로 위");
            Assert.AreEqual("접지: 불가 (경사 31도 · 속도 14 m/s)", LandingLine(31f, 14f, c), "둘 다 넘음 - 명세 예시");
            Assert.AreEqual("접지: 불가 (경사 31도 / 최대 25도)", LandingLine(31f, 3f, c));
            Assert.AreEqual("접지: 불가 (속도 14 m/s / 최대 10)", LandingLine(5f, 14f, c));
            Assert.AreEqual("접지: 가능", LandingLine(0f, 0f, c), "수평으로 멈춰 있다");

            // 설정을 바꾸면 한계가 따라간다
            var strict = new SpaceshipConfig { landingMaxTiltDeg = 10f, landingMaxSpeed = 4f };
            Assert.AreEqual("접지: 불가 (경사 12도 / 최대 10도)", LandingLine(12f, 2f, strict));
            Assert.AreEqual("접지: 불가 (속도 6 m/s / 최대 4)", LandingLine(3f, 6f, strict));

            // 격자로 쓸어 본다: 불가일 때 보이는 넘은 숫자는 언제나 보이는 한계보다 크고 실제 값과 1 미만 차이이며, 가능일 때는 숫자가 없다
            int cells = 0;
            for (float tilt = 0f; tilt <= 90f; tilt += 0.25f)
            {
                for (float speed = 0f; speed <= 30f; speed += 0.25f)
                {
                    LandingReadiness r = SpaceshipMath.Evaluate(tilt, speed, c);
                    HudText.ShipLandingNumbers(r, tilt, speed, c.landingMaxTiltDeg, c.landingMaxSpeed, out int t, out int s, out int lt, out int ls);
                    bool consistent;
                    switch (r)
                    {
                        case LandingReadiness.Ready:
                            consistent = t == 0 && s == 0 && lt == 0 && ls == 0;
                            break;
                        case LandingReadiness.TooTilted:
                            consistent = t > lt && Math.Abs(t - tilt) < 1f && s == 0 && ls == 0;
                            break;
                        case LandingReadiness.TooFast:
                            consistent = s > ls && Math.Abs(s - speed) < 1f && t == 0 && lt == 0;
                            break;
                        case LandingReadiness.TiltedAndFast:
                            consistent = t > HudText.Limit(c.landingMaxTiltDeg) && s > HudText.Limit(c.landingMaxSpeed) && lt == 0 && ls == 0;
                            break;
                        default:
                            consistent = false;   // Evaluate 는 멀다(Away)를 돌려주지 않는다
                            break;
                    }
                    if (!consistent) Assert.Fail("보이는 숫자가 불가 이유와 어긋난다: 경사 " + tilt + " 속도 " + speed + " -> " + r + " 숫자 (" + t + ", " + s + ", " + lt + ", " + ls + ")");
                    cells++;
                }
            }
            Metric.Log($"우주선 착륙 줄 격자 점검: 경사 0~90도 x 속도 0~30m/s ({cells}칸, 0.25 간격) 모두 보이는 숫자가 불가 이유와 어긋나지 않는다. 경계: 25도/10m/s '{LandingLine(25f, 10f, c)}', 바로 위 '{LandingLine(25.0001f, 10f, c)}' / '{LandingLine(25f, 10.0001f, c)}'");
        }

        /// <summary>경사 · 속도에서 실제 착륙 판정을 거쳐 패널이 보여 주는 착륙 줄</summary>
        static string LandingLine(float tilt, float speed, SpaceshipConfig c)
        {
            LandingReadiness r = SpaceshipMath.Evaluate(tilt, speed, c);
            HudText.ShipLandingNumbers(r, tilt, speed, c.landingMaxTiltDeg, c.landingMaxSpeed, out int t, out int s, out int lt, out int ls);
            return HudText.ShipLanding(r, t, s, lt, ls);
        }

        // ── 보조 장치 · 하차 줄 ─────────────────────────────────

        [Test]
        public void TheAssistLine_ShowsBothSwitchesWithTheirKeys()
        {
            Assert.AreEqual("감속 보조 켜짐 [X]   수평 보정 꺼짐 [H]", HudText.ShipAssist(true, false), "명세 예시 그대로 (세 칸 공백)");
            Assert.AreEqual("감속 보조 켜짐 [X]   수평 보정 켜짐 [H]", HudText.ShipAssist(true, true));
            Assert.AreEqual("감속 보조 꺼짐 [X]   수평 보정 켜짐 [H]", HudText.ShipAssist(false, true));
            Assert.AreEqual("감속 보조 꺼짐 [X]   수평 보정 꺼짐 [H]", HudText.ShipAssist(false, false));
            Metric.Log($"우주선 보조 장치 줄: '{HudText.ShipAssist(true, false)}' / '{HudText.ShipAssist(false, false)}'");
        }

        [Test]
        public void TheDisembarkLine_IsAFixedHint()
        {
            Assert.AreEqual("[E] 하차", HudText.ShipDisembark);
        }

        // ── 하단 안내 줄 (탑승 · 건조 · 호출) ─────────────────────

        [Test]
        public void TheShipPrompts_AreAsAgreed_AndNeverMentionTheRocket()
        {
            Assert.AreEqual("[E] 우주선 탑승", HudView.ShipBoardPromptText);
            Assert.AreEqual("[E] 우주선 건조 (비용 나무 100 · 광석 150)", HudView.ShipBuildPromptText(new ResourceCost(100, 150), true), "명세 예시 그대로");
            Assert.AreEqual("우주선이 이미 이 건조소 위에 있습니다", HudView.ShipHerePromptText);
            Assert.AreEqual("[E] 우주선 호출", HudView.ShipCallPromptText);

            foreach (string text in new[] { HudView.ShipBoardPromptText, HudView.ShipBuildPromptText(new ResourceCost(100, 150), true), HudView.ShipBuildPromptText(new ResourceCost(100, 150), false), HudView.ShipHerePromptText, HudView.ShipCallPromptText })
            {
                StringAssert.DoesNotContain("로켓", text);
                StringAssert.DoesNotContain("목적지", text);
                StringAssert.DoesNotContain("발사", text);
            }
            Metric.Log($"우주선 안내 줄: '{HudView.ShipBoardPromptText}' / '{HudView.ShipBuildPromptText(new ResourceCost(100, 150), true)}' / '{HudView.ShipHerePromptText}' / '{HudView.ShipCallPromptText}'");
        }

        [Test]
        public void TheBuildPrompt_ShowsTheCostInTheWarningColor_OnlyWhenTheWalletIsShort()
        {
            string ok = HudView.ShipBuildPromptText(new ResourceCost(100, 150), true);
            string poor = HudView.ShipBuildPromptText(new ResourceCost(100, 150), false);
            StringAssert.DoesNotContain("<color", ok, "살 수 있으면 색 표시가 없다");
            Assert.AreEqual("[E] 우주선 건조 (비용 <color=#" + UiKit.Hex(UiKit.Warn) + ">나무 100 · 광석 150</color>)", poor, "모자라면 비용 숫자만 건설 메뉴와 같은 경고색");
            Assert.AreEqual(ok, Regex.Replace(poor, "<.*?>", string.Empty), "색 표시를 빼면 두 문구는 같다");
            Assert.AreEqual("[E] 우주선 건조 (비용 나무 0 · 광석 0)", HudView.ShipBuildPromptText(ResourceCost.Zero, true), "비용 설정이 0 이어도 같은 형식");
            Assert.AreEqual("[E] 우주선 건조 (비용 나무 1000 · 광석 1500)", HudView.ShipBuildPromptText(new ResourceCost(1000, 1500), true), "천 단위 구분 없음 (건설 메뉴의 비용과 같은 표기)");
        }
    }
}
