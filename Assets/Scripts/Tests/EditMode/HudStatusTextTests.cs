using NUnit.Framework;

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
            // 웨이브 패널의 '다음 웨이브까지' 줄이 쓰는 키 (3차 2단계: 비행 중 줄은 없어졌지만 10분의 1초 키는 그대로 쓰인다)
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

        // ── 전선 도구 안내 (송수신기 짝짓기) ───────────────────────

        [Test]
        public void TheWireToolHint_SwitchesToPairing_WhenARelayIsClickedFirst()
        {
            Assert.AreEqual("좌클릭: 첫 번째 건물 선택", HudText.WireHint(false, BuildingKind.Extractor));
            Assert.AreEqual("좌클릭: 첫 번째 건물 선택", HudText.WireHint(false, BuildingKind.Transmitter), "첫 클릭 전에는 종류와 무관");
            // 일반 건물을 첫 클릭: 기존 문구 그대로
            foreach (BuildingKind kind in new[] { BuildingKind.Extractor, BuildingKind.Turret, BuildingKind.MissileLauncher, BuildingKind.Laser, BuildingKind.ShieldGenerator, BuildingKind.Radar, BuildingKind.Pylon, BuildingKind.LaunchPad })
            {
                Assert.AreEqual("좌클릭: 두 번째 건물 선택 (이미 연결돼 있으면 끊김)", HudText.WireHint(true, kind), kind + " 를 첫 클릭");
            }
            // 송신기/수신기를 첫 클릭: 짝짓기 안내
            Assert.AreEqual("송수신기 짝짓기: 짝으로 지을 반대 종류(수신기)를 클릭", HudText.WireHint(true, BuildingKind.Transmitter));
            Assert.AreEqual("송수신기 짝짓기: 짝으로 지을 반대 종류(송신기)를 클릭", HudText.WireHint(true, BuildingKind.Receiver));
            Assert.AreEqual(string.Empty, RelayRules.PairingHint(BuildingKind.Turret), "송수신기가 아니면 짝짓기 문구 없음");
            // 건설 메뉴(글자 폭 450px)에 그대로 넣으면 한 줄이 약 540px 라 패널 밖으로 나간다 -> 화면에는 콜론 뒤에서 두 줄로 나눈 것을 쓴다
            Assert.AreEqual("송수신기 짝짓기:\n짝으로 지을 반대 종류(수신기)를 클릭", RelayRules.PairingHintWrapped(BuildingKind.Transmitter));
            Assert.AreEqual("송수신기 짝짓기:\n짝으로 지을 반대 종류(송신기)를 클릭", HudText.WireHint(true, BuildingKind.Receiver, true));
            Assert.AreEqual(RelayRules.PairingHint(BuildingKind.Transmitter).Replace(": ", ":\n"), HudText.WireHint(true, BuildingKind.Transmitter, true), "두 줄로 나눠도 글자는 같다");
            Assert.AreEqual("좌클릭: 두 번째 건물 선택 (이미 연결돼 있으면 끊김)", HudText.WireHint(true, BuildingKind.Turret, true), "일반 건물 문구는 나누지 않는다");
            Assert.AreEqual("좌클릭: 첫 번째 건물 선택", HudText.WireHint(false, BuildingKind.Transmitter, true));
            Assert.AreEqual(RelayRules.PairingHint(BuildingKind.Transmitter), HudText.WireHint(true, BuildingKind.Transmitter));
            Metric.Log($"전선 도구 안내: 첫 클릭 전 '{HudText.WireHint(false, BuildingKind.Extractor)}' / 일반 건물 '{HudText.WireHint(true, BuildingKind.Turret)}' / 송신기 '{HudText.WireHint(true, BuildingKind.Transmitter)}' / 수신기 '{HudText.WireHint(true, BuildingKind.Receiver)}'");
        }
    }
}
