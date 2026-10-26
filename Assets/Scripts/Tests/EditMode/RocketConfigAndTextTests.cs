using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 로켓 설정 기본값 / 열거 번호 / HUD 문구 (2차 8단계). 신규 수치는 전부 GameConfig 에 있고 기본값이 명세 값이다.
    /// 문구는 HudView 의 순수 정적 함수(EditMode 에서 바로 확인)이고 화면 배치는 PlayMode / 스크린샷이 본다.
    /// </summary>
    public class RocketConfigAndTextTests
    {
        // ── 설정 ────────────────────────────────────────────────

        [Test]
        public void TheRocketSettings_DefaultToTheAgreedValues_AndLiveOnlyInTheGameConfig()
        {
            var rocket = new RocketConfig();
            var build = new BuildConfig();
            var economy = new EconomyConfig();
            Assert.AreEqual(150, rocket.launchCost, "발사 비용 150");
            Assert.AreEqual(20f, rocket.flightSeconds, "비행 시간 20초 (목적지와 무관한 고정값)");
            Assert.AreEqual(0.15f, rocket.takeoffFraction, "이륙 구간 15%");
            Assert.AreEqual(0.15f, rocket.landingFraction, "착륙 구간 15%");
            Assert.AreEqual(0.70f, 1f - rocket.takeoffFraction - rocket.landingFraction, 1e-6f, "순항 70%");
            Assert.AreEqual(60f, rocket.takeoffAltitude);
            Assert.AreEqual(60f, rocket.landingAltitude);
            Assert.AreEqual(13f, rocket.landingOffsetMeters, "착륙 뒤 발사대 점유 반경(모델 15m x 15m, 10.7m) 밖 13m 옆에 내려놓는다 (에셋 연결 3단계: 8 -> 13)");
            Assert.IsFalse(rocket.requireDestinationPad, "기본은 현재 천체를 뺀 모든 천체가 목적지 (명세 그대로로 바꾸는 스위치)");
            Assert.AreEqual(new Vector3(0f, 1f, 0f), rocket.asteroidLandingLocalDirection, "소행성 기본 착륙 지점은 +Y");
            Assert.AreEqual(160f, rocket.antipodalDetourStartDeg);

            Assert.AreEqual(100, build.launchPadCost, "발사대 건설 비용 100");
            Assert.Greater(build.launchPadCost, 0);
            Assert.GreaterOrEqual(build.launchPadCost, build.extractorCost, "기존 시설 비용 범위(추출기 60 ~ 보호막 발생기 150) 안");
            Assert.LessOrEqual(build.launchPadCost, build.shieldGeneratorCost);
            Assert.AreEqual(build.laserCost, build.launchPadCost, "레이저(100)와 같은 수준");
            Assert.Greater(rocket.launchCost, build.launchPadCost, "한 번 쏘는 비용(150)이 짓는 비용(100)보다 비싸다");
            Assert.AreEqual(economy.startingResources, rocket.launchCost, "시작 자원(150)으로 딱 한 번 쏠 수 있다");
            Assert.Greater(rocket.landingOffsetMeters, new FootprintConfig().launchPad, "내려놓는 위치는 발사대 점유 반경(10.7m) 밖 (에셋 연결 3단계: 임시 도형 시절 받침 반지름 3m 기준에서)");
            Metric.Log($"로켓 설정 기본값: 발사 비용 {rocket.launchCost} (발사대 건설 {build.launchPadCost}, 시작 자원 {economy.startingResources}), 비행 {rocket.flightSeconds}초, 이륙 {rocket.takeoffFraction:P0} / 순항 {1f - rocket.takeoffFraction - rocket.landingFraction:P0} / 착륙 {rocket.landingFraction:P0}, 이륙/착륙 높이 {rocket.takeoffAltitude}/{rocket.landingAltitude}m, 내려놓는 거리 {rocket.landingOffsetMeters}m, 발사대 필수 {rocket.requireDestinationPad}, 반대편 휨 시작 {rocket.antipodalDetourStartDeg}도");
        }

        [Test]
        public void ThePlanetDefaultLandingPoint_IsThePlayersStartPoint_OfTheGameScene()
        {
            // 행성의 기본 착륙 지점(행성 로컬 방향)은 플레이어가 처음 서는 지점(항성광이 머리 위에서 비치는 곳)으로 정했다. 장면의 태양 회전(PrototypeBuilder: Euler(55, -35, 0))과 자전축에서 같은 식으로 구한 값과 비교한다.
            Vector3 axis = (Quaternion.AngleAxis(new PlanetConfig().axisTiltDeg, Vector3.forward) * Vector3.up).normalized;
            Vector3 sunToward = -(Quaternion.Euler(55f, -35f, 0f) * Vector3.forward);
            Vector3 start = SphereMath.PushAwayFromPoles(sunToward, axis, new PlanetConfig().spawnPoleClearanceDeg);
            Vector3 configured = new RocketConfig().planetLandingLocalDirection.normalized;
            float angle = Vector3.Angle(start, configured);
            Assert.Less(angle, 0.1f, "기본 착륙 지점 대 플레이어 시작 방향 (도)");
            float fromPole = Mathf.Min(Vector3.Angle(configured, axis), 180f - Vector3.Angle(configured, axis));
            Assert.Greater(fromPole, new PlanetConfig().spawnPoleClearanceDeg, "자전축 극에서 충분히 떨어져 있다");
            Metric.Log($"행성 기본 착륙 지점 {new RocketConfig().planetLandingLocalDirection} 와 플레이어 시작 방향 {start} 의 각도 차이 {angle:F4}도, 자전축 극에서 {fromPole:F1}도");
        }

        [Test]
        public void TheNewEnumValues_AreAppendedAfterTheOldOnes_AndTheLaunchPadToolIsKeyNine()
        {
            Assert.AreEqual(7, (int)BuildingKind.LaunchPad, "8단계: BuildingKind 7 = 로켓 발사대 (송전탑 6 뒤)");
            Assert.AreEqual(9, (int)BuildTool.LaunchPad, "8단계: BuildTool 9 = 로켓 발사대 (키 9)");
            Assert.AreEqual(6, (int)BuildingKind.Pylon, "기존 번호는 그대로");
            Assert.AreEqual(8, (int)BuildTool.Pylon);
            Assert.IsTrue(BuildController.TryKindOf(BuildTool.LaunchPad, out BuildingKind kind));
            Assert.AreEqual(BuildingKind.LaunchPad, kind);
            Assert.IsFalse(BuildController.TryKindOf(BuildTool.Wire, out _));
            // 9단계 갱신: 송신기 · 수신기가 더해져 도구 11개 + 없음 = 휠 순환 12칸, 건물 종류 10개 (기존 번호는 그대로, 새 번호는 뒤에: BuildingKind.Transmitter 8 / Receiver 9, BuildTool.Transmitter 10 / Receiver 11)
            Assert.AreEqual(12, System.Enum.GetValues(typeof(BuildTool)).Length, "도구 11개 + 없음 = 휠 순환 12칸 (숫자 키 1~9, 0, 마이너스)");
            Assert.AreEqual(10, System.Enum.GetValues(typeof(BuildingKind)).Length);
            Assert.AreEqual(BuildingRules.NotAllowedMessage, BuildController.Describe(PlaceResult.NotAllowedOnBody), "규칙으로 막히면 사유 문구 (9단계부터 모든 천체에 모든 건물을 허용해 지금 규칙으로는 막히는 경우가 없다. 8단계 문구는 '소행성에는 발사대만 지을 수 있습니다')");
            Assert.AreEqual(string.Empty, BuildController.Describe(PlaceResult.Ok));
            Assert.AreEqual(string.Empty, BuildingRules.DenyReason(BuildingKind.Turret, null), "천체가 없으면(행성 아닌 일반 천체와 같다) 허용");
            Assert.IsTrue(BuildingRules.AllowedOn(BuildingKind.Turret, null));
            Assert.IsTrue(BuildingRules.AllowedOn(BuildingKind.LaunchPad, null));
            Metric.Log($"열거 번호: BuildingKind.LaunchPad = {(int)BuildingKind.LaunchPad}, BuildTool.LaunchPad = {(int)BuildTool.LaunchPad} (키 9), 건설 도구 {System.Enum.GetValues(typeof(BuildTool)).Length - 1}개 + 없음");
        }

        // ── 문구 ────────────────────────────────────────────────

        [Test]
        public void TheDestinationRowText_ShowsNumberNamePadFlightTimeAndCost_AndGraysOutWhatCannotBeAfforded()
        {
            Assert.AreEqual("[1]  행성   발사대 있음   20초   비용 150", HudView.RocketRowText(1, "행성", true, 20f, 150, true));
            Assert.AreEqual("[3]  소행성 L2   발사대 없음   20초   비용 150", HudView.RocketRowText(3, "소행성 L2", false, 20f, 150, true));
            Assert.AreEqual("[2]  소행성 L1   발사대 없음   12.5초   비용 150", HudView.RocketRowText(2, "소행성 L1", false, 12.5f, 150, true), "비행 시간 소수");

            string[] ok = HudView.RocketRowCells(1, "행성", true, 20f, 150, true);
            Assert.AreEqual(4, ok.Length);
            foreach (string cell in ok) StringAssert.DoesNotContain("<color", cell, "살 수 있으면 회색 표시 없음");
            string[] poor = HudView.RocketRowCells(4, "소행성 H1", false, 20f, 150, false);
            Assert.AreEqual(4, poor.Length);
            foreach (string cell in poor)
            {
                StringAssert.StartsWith("<color=#6f7a83>", cell, "자원이 모자라면 줄 전체가 회색");
                StringAssert.EndsWith("</color>", cell);
            }
            StringAssert.Contains("부족", poor[3], "비용 칸에 자원 부족 표시");
            StringAssert.Contains("[4]  소행성 H1", poor[0]);
            Metric.Log($"목적지 줄 문구: '{HudView.RocketRowText(1, "행성", true, 20f, 150, true)}' / 발사대 없음 '{HudView.RocketRowText(3, "소행성 L2", false, 20f, 150, true)}' / 자원 부족 '{HudView.RocketRowText(4, "소행성 H1", false, 20f, 150, false)}'");
        }

        [Test]
        public void TheOtherRocketTexts_AreFormattedAsAgreed()
        {
            Assert.AreEqual("로켓 목적지 선택", HudView.RocketPanelTitleText);
            Assert.AreEqual("현재 천체  행성", HudView.RocketCurrentText("행성"));
            // 2차 10단계: 비행 중 한 줄을 상태 패널의 '현재 천체' 줄과 합치며 형식을 바꿨다 ('비행 중: 소행성 L1  12.3s' -> '비행 중 → 소행성 L1 (12.3s)')
            Assert.AreEqual("비행 중 → 소행성 L1 (12.3s)", HudView.RocketFlightText("소행성 L1", 12.34f), "비행 중 → 목적지 이름 (남은 시간 s)");
            Assert.AreEqual("비행 중 → 행성 (0.0s)", HudView.RocketFlightText("행성", -0.5f), "음수는 0 으로");
            Assert.AreEqual("비행 중 → 소행성 H2 (20.0s)", HudView.RocketFlightText("소행성 H2", 20f));
            Assert.AreEqual("숫자 키 1~5: 목적지 선택   Esc / 우클릭: 취소", HudView.RocketFooterText(5, false));
            StringAssert.Contains("갈 수 있는 천체가 없습니다", HudView.RocketFooterText(0, false));
            StringAssert.Contains("발사대가 있는 다른 천체가 없습니다", HudView.RocketFooterText(0, true), "발사대 필수 설정이면 이유가 다르다");
            Assert.AreEqual("[E] 로켓 탑승 (목적지 선택)", HudView.LaunchPadBoardText(false));
            StringAssert.Contains("비행 중", HudView.LaunchPadBoardText(true));
            Assert.AreEqual("발사 비용  150   비행 시간  20초", HudView.LaunchPadCostText(150, 20f));
            Metric.Log($"로켓 문구: 제목 '{HudView.RocketPanelTitleText}' / '{HudView.RocketCurrentText("행성")}' / '{HudView.RocketFlightText("소행성 L1", 12.34f)}' / '{HudView.RocketFooterText(5, false)}' / '{HudView.LaunchPadBoardText(false)}' / '{HudView.LaunchPadCostText(150, 20f)}'");
        }

        // ── 모달 중 Esc / 귀환 불능 주의 (2차 8단계 수정 라운드 11) ──────────────

        [Test]
        public void TheEscKey_UnlocksTheCursor_OnlyWhenNoModalPanelIsOpen()
        {
            // GameManager.Update 가 쓰는 판정이다. 배치 모드는 커서 잠금이 꺼져 있어 Update 의 분기를 실제 키로 못 돌리므로 판정을 순수 함수로 빼서 네 조합을 모두 단정한다
            // (실제 Update 경로는 PlayMode RocketFlightPlayTests.TheEscKey_... 가 가짜 커서(FakeCursor)의 잠금 상태로 본다).
            Assert.IsTrue(GameManager.ShouldUnlockCursor(true, false), "Esc + 패널 없음: 커서를 푼다");
            Assert.IsFalse(GameManager.ShouldUnlockCursor(true, true), "Esc + 목적지 선택 패널이 열려 있음: 패널 취소에 쓰고 커서는 그대로");
            Assert.IsFalse(GameManager.ShouldUnlockCursor(false, false), "Esc 를 안 눌렀으면 풀지 않는다");
            Assert.IsFalse(GameManager.ShouldUnlockCursor(false, true));
            Metric.Log("Esc 커서 해제 판정(순수): Esc+패널없음 -> 해제 True, Esc+패널열림 -> 해제 False, Esc 안 누름(패널 없음/열림) -> False/False");
        }

        [Test]
        public void TheReturnCost_IsTheLaunchPlusThePadWhenTheDestinationHasNoPad()
        {
            var rocket = new RocketConfig();
            var build = new BuildConfig();
            Assert.AreEqual(150, RocketRules.ReturnCost(true, build.launchPadCost, rocket.launchCost), "도착 천체에 발사대가 있으면 귀환 발사 비용만");
            Assert.AreEqual(250, RocketRules.ReturnCost(false, build.launchPadCost, rocket.launchCost), "없으면 발사대 건설 100 + 귀환 발사 150");
            Assert.AreEqual(7, RocketRules.ReturnCost(true, 3, 7));
            Assert.AreEqual(10, RocketRules.ReturnCost(false, 3, 7));
        }

        [Test]
        public void TheStrandRisk_IsAWarningForAsteroidsWhenWhatIsLeftCannotPayForTheWayBack()
        {
            const int pad = 100, launch = 150;
            // 소행성(발사대 없음): 귀환 250
            Assert.IsTrue(RocketRules.IsStrandRisk(false, false, 0, pad, launch), "남는 자원 0");
            Assert.IsTrue(RocketRules.IsStrandRisk(false, false, 249, pad, launch), "경계 249: 위험");
            Assert.IsFalse(RocketRules.IsStrandRisk(false, false, 250, pad, launch), "경계 250: 안전 (발사대 100 + 발사 150)");
            Assert.IsFalse(RocketRules.IsStrandRisk(false, false, 1000, pad, launch));
            // 소행성(발사대 있음): 귀환 150
            Assert.IsTrue(RocketRules.IsStrandRisk(false, true, 149, pad, launch), "경계 149: 위험");
            Assert.IsFalse(RocketRules.IsStrandRisk(false, true, 150, pad, launch), "경계 150: 안전");
            // 행성은 파편을 모을 수 있어 위험이 아니다
            Assert.IsFalse(RocketRules.IsStrandRisk(true, false, 0, pad, launch));
            Assert.IsFalse(RocketRules.IsStrandRisk(true, true, 0, pad, launch));
            // 시작 자원(150)으로 소행성에 가면 남는 자원이 0 이라 언제나 위험하다
            var rocket = new RocketConfig();
            int startAfterLaunch = new EconomyConfig().startingResources - rocket.launchCost;
            Assert.AreEqual(0, startAfterLaunch);
            Assert.IsTrue(RocketRules.IsStrandRisk(false, false, startAfterLaunch, new BuildConfig().launchPadCost, rocket.launchCost));
            Metric.Log($"귀환 불능 판정(순수): 소행성 발사대 없음 249 위험 / 250 안전, 발사대 있음 149 위험 / 150 안전, 행성은 항상 안전, 시작 자원 {new EconomyConfig().startingResources} 으로 소행성에 가면 남는 자원 {startAfterLaunch} -> 위험");
        }

        [Test]
        public void TheStrandWarningText_ListsTheRiskyRows_AndIsEmptyWhenThereAreNone()
        {
            Assert.AreEqual(string.Empty, HudView.RocketStrandWarningText(null, 0, 150, 100));
            Assert.AreEqual(string.Empty, HudView.RocketStrandWarningText(new int[0], 0, 150, 100), "위험한 줄이 없으면 줄 자체가 없다");
            Assert.AreEqual("주의 [2][3]: 남는 자원 50 으로는 귀환 불가 (귀환 발사 150, 발사대 없으면 +100)",
                HudView.RocketStrandWarningText(new[] { 2, 3 }, 50, 150, 100));
            Assert.AreEqual("주의 [1][2][3][4][5]: 남는 자원 0 으로는 귀환 불가 (귀환 발사 150, 발사대 없으면 +100)",
                HudView.RocketStrandWarningText(new[] { 1, 2, 3, 4, 5 }, -3, 150, 100), "남는 자원이 음수여도 0 으로");
            Metric.Log($"귀환 주의 문구: '{HudView.RocketStrandWarningText(new[] { 2, 3 }, 50, 150, 100)}'");
        }
    }
}
