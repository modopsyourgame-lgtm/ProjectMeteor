using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 전역 HUD 문구 (2차 10단계, 순수 함수): 낙하 허용 구역 반경 / 탐지 운석 수 / 보호막 요약 · 재가동 목록 / 현재 있는 천체 / 10분의 1초 키 / 전선 도구 안내(송수신기 짝짓기).
    /// 경계: 0초/59초/60초/599초/600초, 반경 0/300/최대, 0기 ~ N 초과.
    /// (3차 2단계: 로켓 목적지 선택 화면과 비행 중 줄이 없어져 그 문구 시험은 없어졌다. 우주선 계기 패널의 문구는 <c>HudShipTextTests</c>.)
    /// </summary>
    public class HudStatusTextTests
    {
        // ── 분:초 ───────────────────────────────────────────────

        [Test]
        public void MinutesSeconds_AtTheBoundaries()
        {
            Assert.AreEqual("0:00", HudText.MinutesSeconds(0));
            Assert.AreEqual("0:01", HudText.MinutesSeconds(1));
            Assert.AreEqual("0:59", HudText.MinutesSeconds(59));
            Assert.AreEqual("1:00", HudText.MinutesSeconds(60));
            Assert.AreEqual("1:01", HudText.MinutesSeconds(61));
            Assert.AreEqual("9:59", HudText.MinutesSeconds(599));
            Assert.AreEqual("10:00", HudText.MinutesSeconds(600));
            Assert.AreEqual("0:00", HudText.MinutesSeconds(-5), "음수는 0:00");
            Assert.AreEqual("60:00", HudText.MinutesSeconds(3600));
            Metric.Log($"분:초 표기(경계): 0초 {HudText.MinutesSeconds(0)} / 59초 {HudText.MinutesSeconds(59)} / 60초 {HudText.MinutesSeconds(60)} / 599초 {HudText.MinutesSeconds(599)} / 600초 {HudText.MinutesSeconds(600)}");
        }

        [Test]
        public void TheHudSeconds_AgreeWithTheExistingPanelTimeFormat()
        {
            // 조준 패널의 기존 함수(HudView.MinutesSeconds, 올림)와 정수 초 입력에서 같은 표기여야 한다 - 두 곳에서 같은 보호막 시간이 달라 보이면 안 된다
            for (int seconds = 0; seconds <= 600; seconds++)
            {
                Assert.AreEqual(HudView.MinutesSeconds(seconds), HudText.MinutesSeconds(seconds), seconds + "초");
            }
            Assert.AreEqual("9:42", HudText.MinutesSeconds(582));
        }

        // ── 현재 있는 천체 / 10분의 1초 키 ────────────────────────

        [Test]
        public void TheLocationLine_NamesTheBodyThePlayerStandsOn()
        {
            Assert.AreEqual("현재 천체  행성", HudText.Location("행성"));
            foreach (string name in new[] { "소행성 L1", "소행성 L2", "소행성 L3", "소행성 H1", "소행성 H2" })
            {
                Assert.AreEqual("현재 천체  " + name, HudText.Location(name));
            }
            Assert.AreEqual("현재 천체  -", HudText.Location(null), "서 있는 천체가 없으면 -");
            Assert.AreEqual("현재 천체  -", HudText.Location(string.Empty));
        }

        [Test]
        public void TheTenths_RoundToTheNearestTenthOfASecond()
        {
            // 10분의 1 단위 키 (5차 1단계: 웨이브 패널의 '다음 웨이브까지' 줄은 '운석 착탄까지' 로 바뀌어 ImpactEta.DisplayValue 의 키를 쓰고, 이 함수는 '실제 배속' 꼬리표의 10분의 1 키에 쓰인다)
            Assert.AreEqual(123, HudText.Tenths(12.34f));
            Assert.AreEqual(124, HudText.Tenths(12.36f), "반올림");
            Assert.AreEqual(0, HudText.Tenths(-1f), "음수는 0");
            Assert.AreEqual(0, HudText.Tenths(0.04f));
            Assert.AreEqual(1, HudText.Tenths(0.06f));
            Assert.AreEqual(200, HudText.Tenths(20f));
            Metric.Log($"위치 줄: '{HudText.Location("행성")}' / '{HudText.Location("소행성 H2")}' / 10분의 1초 키: 12.34초 -> {HudText.Tenths(12.34f)}, 20초 -> {HudText.Tenths(20f)}");
        }

        // ── 낙하 허용 구역 ──────────────────────────────────────

        [Test]
        public void TheDropZoneLine_ShowsTheRadiusAgainstTheWholePlanet_WithThousandsSeparators()
        {
            Assert.AreEqual("낙하 구역 반경 1,250 m / 행성 전체 18,850 m (6.6%)", HudText.DropZone(1250, 18850, false), "명세 예시 그대로");
            Assert.AreEqual("낙하 구역 반경 0 m / 행성 전체 18,850 m (0.0%)", HudText.DropZone(0, 18850, false), "반경 0");
            Assert.AreEqual("낙하 구역 반경 300 m / 행성 전체 18,850 m (1.6%)", HudText.DropZone(300, 18850, false), "시작 반경 300");
            Assert.AreEqual("낙하 구역 반경 999 m / 행성 전체 18,850 m (5.3%)", HudText.DropZone(999, 18850, false), "천 단위 구분 직전");
            Assert.AreEqual("낙하 구역 반경 1,000 m / 행성 전체 18,850 m (5.3%)", HudText.DropZone(1000, 18850, false));
            Assert.AreEqual("낙하 구역 반경 18,849 m / 행성 전체 18,850 m (100.0%)", HudText.DropZone(18849, 18850, false), "최대 직전은 아직 행성 전체가 아니다");
            Assert.AreEqual("낙하 구역 반경 행성 전체 (18,850 m)", HudText.DropZone(18850, 18850, true), "최대에 이르면 '행성 전체'");
            Assert.AreEqual("낙하 구역 반경 행성 전체 (18,850 m)", HudText.DropZone(12345, 18850, true), "전체 표시는 정수 반경과 무관하게 플래그로 정한다");
            Metric.Log($"낙하 구역 줄: 0 '{HudText.DropZone(0, 18850, false)}' / 300 '{HudText.DropZone(300, 18850, false)}' / 1250 '{HudText.DropZone(1250, 18850, false)}' / 최대 '{HudText.DropZone(18850, 18850, true)}'");
        }

        [Test]
        public void TheMetersKey_RoundsToTheNearestWholeMeter()
        {
            Assert.AreEqual(0, HudText.Meters(0.0));
            Assert.AreEqual(0, HudText.Meters(0.49));
            Assert.AreEqual(1, HudText.Meters(0.5));
            Assert.AreEqual(300, HudText.Meters(300.0));
            Assert.AreEqual(6483, HudText.Meters(6483.185));
            Assert.AreEqual(18850, HudText.Meters(18849.556), "π x 6000 = 18849.556 -> 18,850");
            Assert.AreEqual(0, HudText.Meters(-3.0));
        }

        // ── 탐지 운석 ───────────────────────────────────────────

        [Test]
        public void TheDetectionLine_ShowsDetectedAndTotal()
        {
            Assert.AreEqual("탐지 운석 12 / 전체 15", HudText.Detection(12, 15), "명세 예시 그대로");
            Assert.AreEqual("탐지 운석 0 / 전체 0", HudText.Detection(0, 0), "비행 중 운석이 없을 때");
            Assert.AreEqual("탐지 운석 0 / 전체 7", HudText.Detection(0, 7), "탐지 0");
            Assert.AreEqual("탐지 운석 240 / 전체 240", HudText.Detection(240, 240), "전부 탐지");
            Metric.Log($"탐지 운석 줄: '{HudText.Detection(12, 15)}' / 없음 '{HudText.Detection(0, 0)}'");
        }

        // ── 보호막 ──────────────────────────────────────────────

        [Test]
        public void TheShieldSummary_IsEmpty_WhenNoShieldIsBuilt()
        {
            Assert.AreEqual(string.Empty, HudText.ShieldSummary(0, 0, 0, 0, 0), "보호막 0기: 줄 숨김(빈 문자열)");
        }

        [Test]
        public void TheShieldSummary_CountsActiveRestartingAndPowerlessShields()
        {
            // 가동만
            Assert.AreEqual("보호막 1기: 가동 1 · 가장 낮은 체력 100%", HudText.ShieldSummary(1, 0, 0, 100, 0));
            Assert.AreEqual("보호막 3기: 가동 3 · 가장 낮은 체력 35%", HudText.ShieldSummary(3, 0, 0, 35, 0));
            // 재가동만
            Assert.AreEqual("보호막 1기: 재가동 1 (가장 빠른 10:00)", HudText.ShieldSummary(0, 1, 0, 0, 600), "방금 꺼진 보호막은 10:00");
            Assert.AreEqual("보호막 2기: 재가동 2 (가장 빠른 0:59)", HudText.ShieldSummary(0, 2, 0, 0, 59));
            // 혼합: 명세 예시 '보호막 3기: 가동 2 · 재가동 1 (가장 빠른 9:42)' 에 가장 낮은 체력이 이어 붙는다
            Assert.AreEqual("보호막 3기: 가동 2 · 재가동 1 (가장 빠른 9:42) · 가장 낮은 체력 35%", HudText.ShieldSummary(2, 1, 0, 35, 582));
            // 무전력
            Assert.AreEqual("보호막 1기: 무전력 1", HudText.ShieldSummary(0, 0, 1, 0, 0), "무전력만: 체력/재가동 문구 없음");
            Assert.AreEqual("보호막 2기: 가동 1 · 무전력 1 · 가장 낮은 체력 80%", HudText.ShieldSummary(1, 0, 1, 80, 0));
            Assert.AreEqual("보호막 3기: 재가동 1 (가장 빠른 5:00) · 무전력 2", HudText.ShieldSummary(0, 1, 2, 0, 300));
            Assert.AreEqual("보호막 6기: 가동 2 · 재가동 3 (가장 빠른 0:01) · 무전력 1 · 가장 낮은 체력 0%", HudText.ShieldSummary(2, 3, 1, 0, 1), "세 가지가 다 있을 때, 체력 0%");
            Assert.AreEqual("보호막 1기: 가동 1 · 가장 낮은 체력 100%", HudText.ShieldSummary(1, 0, 0, 250, 0), "체력 비율은 0~100 으로 자른다");
            Metric.Log($"보호막 요약: 가동만 '{HudText.ShieldSummary(3, 0, 0, 35, 0)}' / 재가동만 '{HudText.ShieldSummary(0, 1, 0, 0, 600)}' / 혼합 '{HudText.ShieldSummary(2, 1, 0, 35, 582)}' / 무전력 '{HudText.ShieldSummary(0, 0, 1, 0, 0)}'");
        }

        [Test]
        public void TheRestartLines_NameTheShieldByBodyAndNumber_AndShowTheRemainingTime()
        {
            Assert.AreEqual("행성 #1", HudText.ShieldName("행성", 1));
            Assert.AreEqual("소행성 L2 #3", HudText.ShieldName("소행성 L2", 3));
            Assert.AreEqual("- #1", HudText.ShieldName(null, 1), "천체를 모르면 -");
            Assert.AreEqual("  · 행성 #1  재가동 9:42", HudText.ShieldRestartLine("행성 #1", 582));
            Assert.AreEqual("  · 소행성 H1 #2  재가동 0:00", HudText.ShieldRestartLine("소행성 H1 #2", 0));
            Assert.AreEqual("  · 소행성 L1 #1  재가동 10:00", HudText.ShieldRestartLine("소행성 L1 #1", 600));
            Assert.AreEqual("  · 외 2기", HudText.ShieldOverflowLine(2));
            Assert.AreEqual("  · 외 1기", HudText.ShieldOverflowLine(1));
            Metric.Log($"보호막 재가동 줄: '{HudText.ShieldRestartLine("행성 #1", 582)}' / '{HudText.ShieldRestartLine("소행성 L2 #3", 600)}' / 초과 '{HudText.ShieldOverflowLine(2)}'");
        }

        [Test]
        public void TheStatusPanelRowCount_IsFixedRowsPlusSummaryPlusListPlusOverflow()
        {
            var hud = new HudConfig();
            Assert.AreEqual(4, hud.shieldListMaxLines, "재가동 목록 기본 4줄");
            Assert.AreEqual(3, HudLayout.StatusFixedRows);
            Assert.AreEqual(3 + 1 + 4 + 1, HudLayout.StatusMaxRows(hud), "고정 3 + 요약 1 + 목록 4 + 외 k기 1");
            hud.shieldListMaxLines = 0;
            Assert.AreEqual(5, HudLayout.StatusMaxRows(hud));
            hud.shieldListMaxLines = HudConfig.ShieldListLimit;
            Assert.AreEqual(3 + 1 + 5 + 1, HudLayout.StatusMaxRows(hud), "허용 한계(5)의 목록");
            // 수정 라운드 11: 허용 범위가 0~12 에서 0~5 로 줄었다 (6줄부터 조준 패널과 겹침). 에셋을 손으로 12 로 고쳐도 한계로 자른다 (이전 기대값 17 은 12줄 목록이었다).
            hud.shieldListMaxLines = 12;
            Assert.AreEqual(3 + 1 + HudConfig.ShieldListLimit + 1, HudLayout.StatusMaxRows(hud), "한계를 넘으면 한계로 잘린다");
        }

        // ── 전선 도구 안내 (3차 3단계: 새 전선 규칙 + 송수신기 짝짓기) ───────────────────────

        /// <summary>
        /// 글자 줄의 대략적인 너비 (px, 글자 22 맑은 고딕): 한글 22 · 공백 6.6 · 숫자 12.4 · 영문 11.5 · 그 밖의 기호 7.5. 건설 메뉴 글자 폭(450px)에 들어가는지 가늠하는 용도다
        /// (실제 글자 너비는 PlayMode <c>HudStatusPlayTests</c> 가 <c>Text.preferredWidth</c> 로 잰다. 측정값과 5% 안팎으로 맞는다: 'HUD 컷 58' 짝짓기 안내 둘째 줄 추정 370 / 실측 353).
        /// </summary>
        static float EstimatedWidth(string line)
        {
            float width = 0f;
            foreach (char c in line)
            {
                if (c >= '가' && c <= '힣') width += 22f;
                else if (c == ' ') width += 6.6f;
                else if (c >= '0' && c <= '9') width += 12.4f;
                else if (char.IsLetter(c)) width += 11.5f;
                else width += 7.5f;
            }
            return width;
        }

        const float MenuTextWidth = 450f;

        [Test]
        public void TheWireToolHint_FollowsTheNewRules_BeforeAndAfterTheFirstClick()
        {
            // 첫 건물을 고르기 전: 좌클릭 = 시작 건물 선택, 우클릭 = 전선 철거 (종류와 무관)
            Assert.AreEqual("좌클릭: 시작 건물 선택 · 우클릭: 전선 철거", HudText.WireHint(false, BuildingKind.Extractor));
            Assert.AreEqual("좌클릭: 시작 건물 선택 · 우클릭: 전선 철거", HudText.WireHint(false, BuildingKind.Transmitter), "첫 클릭 전에는 종류와 무관");
            Assert.AreEqual(HudText.WireHintStart, HudText.WireHint(false, BuildingKind.Pylon));
            // 첫 건물을 고른 뒤: 다른 건물 또는 빈 땅 (기둥 자동 설치), 우클릭 = 선택 취소. 일반 건물 · 송전탑 · 전선 기둥이 모두 같다
            foreach (BuildingKind kind in new[] { BuildingKind.Extractor, BuildingKind.ExtractorTier2, BuildingKind.ExtractorTier3, BuildingKind.Turret, BuildingKind.MissileLauncher, BuildingKind.Laser, BuildingKind.ShieldGenerator, BuildingKind.Radar, BuildingKind.Pylon, BuildingKind.LaunchPad,
                BuildingKind.WirePoleMk1, BuildingKind.WirePoleMk2, BuildingKind.WirePoleMk3 })
            {
                Assert.AreEqual("좌클릭: 다른 건물 또는 빈 땅(기둥 자동 설치) · 우클릭: 선택 취소", HudText.WireHint(true, kind), kind + " 를 첫 클릭");
            }
            Assert.AreEqual(HudText.WireHintNext, HudText.WireHint(true, BuildingKind.Turret));
            // 예전 문구('이미 연결돼 있으면 끊김')는 없어졌다: 같은 쌍을 다시 클릭해도 끊기지 않고 거부되며, 끊는 것은 우클릭 철거뿐이다
            foreach (string text in new[] { HudText.WireHintStart, HudText.WireHintNext, HudText.WireHintStartWrapped, HudText.WireHintNextWrapped })
            {
                StringAssert.DoesNotContain("끊김", text);
                StringAssert.DoesNotContain("첫 번째 건물", text);
                StringAssert.DoesNotContain("두 번째 건물", text);
            }
            // 건설 메뉴(글자 폭 450px)에 맞게 나눈 문구: 글자는 같고 줄바꿈만 다르다
            Assert.AreEqual("좌클릭: 시작 건물 선택\n우클릭: 전선 철거", HudText.WireHint(false, BuildingKind.Extractor, true));
            Assert.AreEqual("좌클릭: 다른 건물 또는 빈 땅\n(기둥 자동 설치) · 우클릭: 선택 취소", HudText.WireHint(true, BuildingKind.Turret, true));
            Assert.AreEqual(HudText.WireHintStart.Replace(" · ", "\n"), HudText.WireHintStartWrapped, "' · ' 에서 나눈다");
            Assert.AreEqual(HudText.WireHintNext.Replace("(", "\n("), HudText.WireHintNextWrapped, "'(' 앞에서 나눈다");
            Assert.AreEqual(HudText.WireHintNext, HudText.WireHintNextWrapped.Replace("\n(", "("), "나눈 것을 되돌리면 한 줄 문구");
            Assert.AreEqual(HudText.WireHintStartWrapped, HudText.WireHint(false, BuildingKind.Transmitter, true));
            // 나눈 줄은 모두 메뉴 글자 폭 안이고, 한 줄로는 안 들어가는 문구(다음 건물 선택)도 있다
            float widest = 0f;
            foreach (string wrapped in new[] { HudText.WireHintStartWrapped, HudText.WireHintNextWrapped, RelayRules.PairingHintWrapped(BuildingKind.Transmitter), RelayRules.PairingHintWrapped(BuildingKind.Receiver) })
            {
                foreach (string line in wrapped.Split('\n'))
                {
                    float w = EstimatedWidth(line);
                    widest = Mathf.Max(widest, w);
                    Assert.LessOrEqual(w, MenuTextWidth * 0.85f, "나눈 줄 '" + line + "' 은 메뉴 글자 폭 450px 안에 여유 있게 들어간다 (추정 " + w.ToString("F0") + "px)");
                }
            }
            Assert.Greater(EstimatedWidth(HudText.WireHintNext), MenuTextWidth, "한 줄로는 메뉴 폭을 넘는 문구라 나눠서 쓴다 (추정 " + EstimatedWidth(HudText.WireHintNext).ToString("F0") + "px)");
            Metric.Log($"전선 도구 안내(3차 3단계): 첫 클릭 전 '{HudText.WireHintStart}' / 첫 건물 선택 뒤 '{HudText.WireHintNext}' / 화면에는 나눈 줄 {HudText.WireHintStartWrapped.Replace("\n", " | ")} · {HudText.WireHintNextWrapped.Replace("\n", " | ")} (추정 폭 가장 긴 줄 {widest:F0}px <= 메뉴 글자 {MenuTextWidth}px)");
        }

        [Test]
        public void TheWireToolHint_SwitchesToPairing_OnlyWhenShiftAndTheOtherRelayKindAreSelected()
        {
            // 송신기/수신기를 첫 클릭하고 Shift 를 누른 채 반대 종류를 조준할 때만 짝짓기 안내다.
            Assert.AreEqual("송수신기 짝짓기: Shift+클릭으로 수신기 선택", HudText.WireHint(true, BuildingKind.Transmitter, false, true));
            Assert.AreEqual("송수신기 짝짓기: Shift+클릭으로 송신기 선택", HudText.WireHint(true, BuildingKind.Receiver, false, true));
            Assert.AreEqual(string.Empty, RelayRules.PairingHint(BuildingKind.Turret), "송수신기가 아니면 짝짓기 문구 없음");
            // 건설 메뉴(글자 폭 450px)에 그대로 넣으면 한 줄이 약 540px 라 패널 밖으로 나간다 -> 화면에는 콜론 뒤에서 두 줄로 나눈 것을 쓴다
            Assert.AreEqual("송수신기 짝짓기:\nShift+클릭으로 수신기 선택", RelayRules.PairingHintWrapped(BuildingKind.Transmitter));
            Assert.AreEqual("송수신기 짝짓기:\nShift+클릭으로 송신기 선택", HudText.WireHint(true, BuildingKind.Receiver, true, true));
            Assert.AreEqual(RelayRules.PairingHint(BuildingKind.Transmitter).Replace(": ", ":\n"), HudText.WireHint(true, BuildingKind.Transmitter, true, true), "두 줄로 나눠도 글자는 같다");
            Assert.AreEqual(RelayRules.PairingHint(BuildingKind.Transmitter), HudText.WireHint(true, BuildingKind.Transmitter, false, true));

            // Shift 를 누르지 않거나 반대 종류를 조준하지 않으면 일반 전선 안내다. 같은 천체의 송수신기끼리도 전선으로 이을 수 있다.
            Assert.AreEqual(HudText.WireHintNext, HudText.WireHint(true, BuildingKind.Transmitter, false, false));
            Assert.AreEqual(HudText.WireHintNext, HudText.WireHint(true, BuildingKind.Receiver, false, false));
            Assert.AreEqual(HudText.WireHintNextWrapped, HudText.WireHint(true, BuildingKind.Receiver, true, false));
            StringAssert.DoesNotContain("짝짓기", HudText.WireHint(true, BuildingKind.Transmitter, true, false));

            // 일반 건물을 첫 클릭했을 때는 조준 여부가 안내를 바꾸지 않는다
            Assert.AreEqual(HudText.WireHintNext, HudText.WireHint(true, BuildingKind.Turret, false, true));
            Assert.AreEqual(HudText.WireHintNext, HudText.WireHint(true, BuildingKind.Turret, false, false));
            // 첫 클릭 전에는 조준 여부와 무관
            Assert.AreEqual(HudText.WireHintStart, HudText.WireHint(false, BuildingKind.Transmitter, false, true));
            Assert.AreEqual(HudText.WireHintStart, HudText.WireHint(false, BuildingKind.Transmitter, false, false));
            Metric.Log($"전선 도구 안내: 송신기 첫 클릭 + Shift + 수신기 조준 '{HudText.WireHint(true, BuildingKind.Transmitter, false, true)}' / 수신기 첫 클릭 + Shift + 송신기 조준 '{HudText.WireHint(true, BuildingKind.Receiver, false, true)}' / Shift 없음 또는 그 밖을 조준 '{HudText.WireHint(true, BuildingKind.Transmitter, false, false)}'");
        }

        // ── 전선 미리보기 정보 줄 / 조준 건물의 전선 줄 (3차 3단계) ───────────────────────

        [Test]
        public void TheWirePreviewLine_ShowsLengthMaxAndCost_WhenTheWireCanBeMade()
        {
            Assert.AreEqual("길이 63m / 최대 100m\n비용 나무 3 · 광석 0", HudText.WirePreviewLine(WireCheck.Ok, 63, 100, new ResourceCost(3, 0), false), "건물까지: 명세 예시 그대로");
            Assert.AreEqual("길이 63m / 최대 100m\n기둥 포함 비용 나무 18 · 광석 5", HudText.WirePreviewLine(WireCheck.Ok, 63, 100, new ResourceCost(18, 5), true), "빈 땅까지: 자동으로 세울 기둥 값이 비용에 들어 있다");
            Assert.AreEqual("길이 250m / 최대 300m\n비용 나무 10 · 광석 0", HudText.WirePreviewLine(WireCheck.Ok, 250, 300, new ResourceCost(10, 0), false), "송전탑끼리는 최대 300m");
            Assert.AreEqual("길이 0m / 최대 100m\n비용 나무 0 · 광석 0", HudText.WirePreviewLine(WireCheck.Ok, 0, 100, new ResourceCost(0, 0), false));
            Assert.AreEqual("길이 100m / 최대 100m\n비용 나무 4 · 광석 0", HudText.WirePreviewLine(WireCheck.Ok, 100, 100, new ResourceCost(4, 0), false), "경계 100m 는 이을 수 있다");
            // 가장 긴 문구도 메뉴 글자 폭 안: 화면에서는 글자 20 (메뉴 글자 22 의 약 91%) 으로 그린다
            string longest = HudText.WirePreviewLine(WireCheck.Ok, 100, 100, new ResourceCost(19, 5), true);
            Assert.AreEqual("길이 100m / 최대 100m\n기둥 포함 비용 나무 19 · 광석 5", longest);
            foreach (string row in longest.Split('\n')) Assert.LessOrEqual(EstimatedWidth(row) * 20f / 22f, MenuTextWidth * 0.95f, "글자 20 으로 그리면 메뉴 글자 폭 450px 안에 들어간다 (추정 " + (EstimatedWidth(row) * 20f / 22f).ToString("F0") + "px)");
        }

        [Test]
        public void TheWirePreviewLine_NamesTheReason_WhenTheWireCannotBeMade()
        {
            Assert.AreEqual("너무 김 (123m / 최대 100m)", HudText.WirePreviewLine(WireCheck.TooLong, 123, 100, new ResourceCost(5, 0), false), "명세 예시 그대로");
            Assert.AreEqual("너무 김 (320m / 최대 300m)", HudText.WirePreviewLine(WireCheck.TooLong, 320, 300, new ResourceCost(13, 0), false));
            Assert.AreEqual("시작 건물 연결 가득", HudText.WirePreviewLine(WireCheck.CapacityA, 40, 100, new ResourceCost(2, 0), false), "첫 번째로 고른 건물의 연결 수가 찼다");
            Assert.AreEqual("대상 건물 연결 가득", HudText.WirePreviewLine(WireCheck.CapacityB, 40, 100, new ResourceCost(2, 0), false), "조준한 건물의 연결 수가 찼다");
            Assert.AreEqual("자원 부족 (필요 나무 3 · 광석 0)", HudText.WirePreviewLine(WireCheck.Funds, 63, 100, new ResourceCost(3, 0), false));
            Assert.AreEqual("자원 부족 (필요 나무 18 · 광석 5)", HudText.WirePreviewLine(WireCheck.Funds, 63, 100, new ResourceCost(18, 5), true), "빈 땅까지: 필요한 값은 기둥 + 전선 합계");
            Assert.AreEqual("다른 천체", HudText.WirePreviewLine(WireCheck.DifferentBody, 0, 100, new ResourceCost(0, 0), false));
            Assert.AreEqual("이미 이어짐", HudText.WirePreviewLine(WireCheck.Duplicate, 0, 100, new ResourceCost(0, 0), false));
            Assert.AreEqual("자리 없음", HudText.WirePreviewLine(WireCheck.NoPlacement, 20, 100, new ResourceCost(0, 0), true));
            Assert.AreEqual("송수신기끼리는 전선 불가", HudText.WirePreviewLine(WireCheck.RelayPair, 0, 100, new ResourceCost(0, 0), false));
            Assert.AreEqual(string.Empty, HudText.WirePreviewLine(WireCheck.Self, 0, 100, new ResourceCost(0, 0), false), "첫 건물을 가리키는 중: 보여 줄 정보가 없다");
            foreach (WireCheck check in System.Enum.GetValues(typeof(WireCheck)))
            {
                string line = HudText.WirePreviewLine(check, 50, 100, new ResourceCost(2, 0), false);
                if (check == WireCheck.Self) Assert.IsEmpty(line);
                else Assert.IsNotEmpty(line, check + " 은 보여 줄 문구가 있다");
                if (check != WireCheck.Ok) StringAssert.DoesNotContain("길이", line, check + ": 못 이을 때는 길이/최대 요약이 아니라 이유");
            }
            Assert.AreEqual(10, System.Enum.GetValues(typeof(WireCheck)).Length, "판정 10가지(Ok 포함)가 모두 문구를 가진다 - 새 판정을 더하면 문구도 정한다");
            Metric.Log($"전선 미리보기 정보 줄: 이을 수 있음 '{HudText.WirePreviewLine(WireCheck.Ok, 63, 100, new ResourceCost(3, 0), false)}' / 빈 땅 '{HudText.WirePreviewLine(WireCheck.Ok, 63, 100, new ResourceCost(18, 5), true)}' / 너무 김 '{HudText.WirePreviewLine(WireCheck.TooLong, 123, 100, new ResourceCost(5, 0), false)}' / 연결 가득 '{HudText.WirePreviewLine(WireCheck.CapacityB, 0, 100, new ResourceCost(0, 0), false)}' / 자원 부족 '{HudText.WirePreviewLine(WireCheck.Funds, 63, 100, new ResourceCost(18, 5), true)}'");
        }

        [Test]
        public void TheWireMeters_RoundTheLength_AndNeverContradictTheVerdict()
        {
            int length, max;
            HudText.WireMeters(63.4, 100f, false, out length, out max);
            Assert.AreEqual(63, length);
            Assert.AreEqual(100, max);
            HudText.WireMeters(63.5, 100f, false, out length, out max);
            Assert.AreEqual(64, length, "반올림");
            HudText.WireMeters(0.0, 100f, false, out length, out max);
            Assert.AreEqual(0, length);
            HudText.WireMeters(-3.0, 100f, false, out length, out _);
            Assert.AreEqual(0, length, "음수는 0");
            HudText.WireMeters(250.2, 300f, false, out length, out max);
            Assert.AreEqual(250, length);
            Assert.AreEqual(300, max, "송전탑끼리는 300");

            // 이을 수 있는 길이(경계 포함)는 '최대' 를 넘어 보이지 않고, 너무 긴 길이는 '최대' 보다 크게 보인다: 100.4m 는 반올림하면 100 이지만 '100m / 최대 100m' 로 보이면 안 된다
            HudText.WireMeters(99.6, 100f, false, out length, out max);
            Assert.AreEqual(100, length, "99.6m 는 이을 수 있고 100m 로 보인다");
            HudText.WireMeters(100.0, 100f, false, out length, out max);
            Assert.AreEqual(100, length, "경계 100m 는 이을 수 있다");
            HudText.WireMeters(100.4, 100f, true, out length, out max);
            Assert.AreEqual(101, length, "100.4m 는 너무 길다: 반올림한 100 이 아니라 최대보다 큰 101 로 보인다");
            Assert.AreEqual(100, max);
            HudText.WireMeters(123.0, 100f, true, out length, out max);
            Assert.AreEqual(123, length);
            HudText.WireMeters(300.4, 300f, true, out length, out max);
            Assert.AreEqual(301, length);
            // 최대가 정수가 아닌 설정: 최대는 내리고, 이을 수 있는 길이는 그 값을 넘어 보이지 않는다
            HudText.WireMeters(100.7, 100.9f, false, out length, out max);
            Assert.AreEqual(100, max, "최대 100.9 -> 100");
            Assert.AreEqual(100, length, "이을 수 있는 100.7m 가 '101m / 최대 100m' 로 보이지 않는다");
            HudText.WireMeters(100.95, 100.9f, true, out length, out max);
            Assert.AreEqual(101, length, "너무 긴 100.95m 는 101");

            // 0 ~ 400m 를 0.1m 씩: 판정(길이 <= 최대)과 화면 정수가 항상 맞는다
            for (int tenth = 0; tenth <= 4000; tenth++)
            {
                double meters = tenth / 10.0;
                bool tooLong = meters > 100.0;
                HudText.WireMeters(meters, 100f, tooLong, out length, out max);
                if (tooLong) Assert.Greater(length, max, meters + "m 는 너무 길다 -> 길이가 최대보다 크게 보인다");
                else Assert.LessOrEqual(length, max, meters + "m 는 이을 수 있다 -> 길이가 최대를 넘어 보이지 않는다");
            }
        }

        [Test]
        public void TheWireUsageLine_ShowsTheWiresInUseAgainstTheCapacity()
        {
            Assert.AreEqual("전선 연결 0/1", HudText.WireUsage(0, 1), "일반 건물 (송수신기 포함) 은 전선 1개");
            Assert.AreEqual("전선 연결 1/1", HudText.WireUsage(1, 1));
            Assert.AreEqual("전선 연결 3/4", HudText.WireUsage(3, 4), "송전탑 · 전선 기둥 Mk1 은 4개");
            Assert.AreEqual("전선 연결 3/7", HudText.WireUsage(3, 7), "전선 기둥 Mk2 는 7개");
            Assert.AreEqual("전선 연결 10/10", HudText.WireUsage(10, 10), "전선 기둥 Mk3 는 10개");
            Assert.AreEqual("전선 연결 0/0", HudText.WireUsage(-2, -1), "음수는 0");
        }
    }
}
