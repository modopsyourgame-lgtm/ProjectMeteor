using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 송신기/수신기 짝짓기 규칙 · 설정 기본값 · 열거 번호 · HUD 문구 · 소행성 추출기 출력 수식 (2차 9단계). 모두 순수 함수/값이라 EditMode 에서 바로 확인한다.
    /// 실제 건물을 쓰는 짝짓기/연결/전력망 합류는 PlayMode (<c>TransmissionPairingPlayTests</c> / <c>TransmissionGridPlayTests</c> / <c>TransmissionOrbitPlayTests</c>).
    /// </summary>
    public class RelayRulesAndTextTests
    {
        // ── 짝짓기 규칙 (건물 종류만 본다) ──────────────────────

        [Test]
        public void TheClickRule_CoversEveryPairOfKinds()
        {
            // 3차 3단계: 송신기-수신기 사이만 짝짓기이고, 송수신기 + 일반 건물 · 전선 기둥 · 송전탑은 거부(RejectOrdinary)가 아니라 일반 전선 규칙(NotRelay)으로 넘어간다
            int pair = 0, sameKind = 0, relayWithOrdinary = 0, ordinaryOnly = 0, total = 0;
            foreach (BuildingKind first in Enum.GetValues(typeof(BuildingKind)))
            {
                foreach (BuildingKind second in Enum.GetValues(typeof(BuildingKind)))
                {
                    total++;
                    RelayClick click = RelayRules.Classify(first, second);
                    bool a = first == BuildingKind.Transmitter || first == BuildingKind.Receiver;
                    bool b = second == BuildingKind.Transmitter || second == BuildingKind.Receiver;
                    RelayClick expected;
                    if (a && b) expected = first == second ? RelayClick.RejectSameKind : RelayClick.Pair;
                    else expected = RelayClick.NotRelay;
                    Assert.AreEqual(expected, click, first + " -> " + second);
                    switch (click)
                    {
                        case RelayClick.Pair: pair++; break;
                        case RelayClick.RejectSameKind: sameKind++; break;
                        default:
                            if (a || b) relayWithOrdinary++;
                            else ordinaryOnly++;
                            break;
                    }
                }
            }
            // 4차 사일로 추가: 종류 14개. 총196, 짝2, 동일종2, 송수신+일반48, 일반끼리144. 이전 종류 13개: 송신기-수신기 2가지 순서 = 짝짓기 2, 송신기-송신기 · 수신기-수신기 = 같은 종류 거부 2, 송수신기 2종 x 나머지 11종 x 2가지 순서 = 일반 전선 44, 나머지 11종끼리 121 = 일반 전선
            Assert.AreEqual(196, total);
            Assert.AreEqual(2, pair);
            Assert.AreEqual(2, sameKind);
            Assert.AreEqual(48, relayWithOrdinary);
            Assert.AreEqual(144, ordinaryOnly);
            Assert.AreEqual(RelayClick.Pair, RelayRules.Classify(BuildingKind.Transmitter, BuildingKind.Receiver));
            Assert.AreEqual(RelayClick.Pair, RelayRules.Classify(BuildingKind.Receiver, BuildingKind.Transmitter), "클릭 순서 무관");
            Assert.AreEqual(RelayClick.RejectSameKind, RelayRules.Classify(BuildingKind.Transmitter, BuildingKind.Transmitter));
            Assert.AreEqual(RelayClick.RejectSameKind, RelayRules.Classify(BuildingKind.Receiver, BuildingKind.Receiver));
            Assert.AreEqual(RelayClick.NotRelay, RelayRules.Classify(BuildingKind.Transmitter, BuildingKind.Extractor), "송신기 + 일반 건물 = 일반 전선 (연결 수 1)");
            Assert.AreEqual(RelayClick.NotRelay, RelayRules.Classify(BuildingKind.Extractor, BuildingKind.Transmitter), "순서 무관");
            Assert.AreEqual(RelayClick.NotRelay, RelayRules.Classify(BuildingKind.Pylon, BuildingKind.Receiver), "수신기 + 송전탑 = 일반 전선");
            Assert.AreEqual(RelayClick.NotRelay, RelayRules.Classify(BuildingKind.WirePoleMk2, BuildingKind.Transmitter), "송신기 + 전선 기둥 = 일반 전선");
            Assert.AreEqual(RelayClick.NotRelay, RelayRules.Classify(BuildingKind.Receiver, BuildingKind.WirePoleMk1));
            Assert.AreEqual(RelayClick.NotRelay, RelayRules.Classify(BuildingKind.Extractor, BuildingKind.Turret));
            Assert.AreEqual(RelayClick.NotRelay, RelayRules.Classify(BuildingKind.WirePoleMk1, BuildingKind.WirePoleMk3), "기둥끼리도 일반 전선");
            Metric.Log($"짝짓기 클릭 규칙: 종류 쌍 {total}개 = 짝짓기 {pair} / 같은 종류 거부 {sameKind} / 송수신기 + 일반 건물(3차 3단계부터 일반 전선) {relayWithOrdinary} / 일반 건물끼리(일반 전선) {ordinaryOnly}");
        }

        [Test]
        public void TheRelayMessages_TellWhyAClickWasRefused_AndHowThePairingWent()
        {
            Assert.AreEqual("송신기끼리 / 수신기끼리는 짝지을 수 없습니다", RelayRules.RejectSameKindMessage);
            StringAssert.Contains("전선이 아니라", RelayRules.RejectOrdinaryMessage);   // 이전 거부 코드의 호환 문구: 일반 전선 경로에서는 더 이상 쓰지 않는다.
            StringAssert.Contains("짝지어", RelayRules.RejectOrdinaryMessage);
            Assert.AreEqual("짝을 풀었습니다", RelayRules.UnpairedMessage);
            Assert.AreEqual("연결할 건물 클릭 / Shift+클릭: 수신기와 짝짓기", RelayRules.FirstClickHint(BuildingKind.Transmitter));
            Assert.AreEqual("연결할 건물 클릭 / Shift+클릭: 송신기와 짝짓기", RelayRules.FirstClickHint(BuildingKind.Receiver));
            Assert.AreEqual("짝지었습니다: 연결됨", RelayRules.PairedMessage(TransmissionState.Connected, false));
            Assert.AreEqual("짝지었습니다: 끊김: 거리 초과 (기존 짝은 풀림)", RelayRules.PairedMessage(TransmissionState.OutOfRange, true));
            Assert.AreEqual("짝지었습니다: 끊김: 행성에 가림", RelayRules.PairedMessage(TransmissionState.Blocked, false));
            Assert.IsTrue(RelayRules.IsRelay(BuildingKind.Transmitter));
            Assert.IsTrue(RelayRules.IsRelay(BuildingKind.Receiver));
            Assert.IsFalse(RelayRules.IsRelay(BuildingKind.Pylon));
        }

        // ── 설정 / 열거 번호 ────────────────────────────────────

        [Test]
        public void TheTransmissionSettings_DefaultToTheAgreedValues_AndLiveOnlyInTheGameConfig()
        {
            var t = new TransmissionConfig();
            var asteroid = new AsteroidConfig();
            var build = new BuildConfig();
            var pylon = new PylonConfig();
            Assert.AreEqual(15000f, t.maxDistance, "연결 최대 거리 15000m");
            Assert.AreEqual(6f, t.antennaHeight, "안테나 높이 6m (프리팹 꼭대기 높이)");
            Assert.AreEqual(0.12f, t.linkWidth, "연결선 굵기 0.12m");
            Assert.LessOrEqual(t.linkWidth, new FxConfig().wireWidth, "명세의 '가는 발광 선': 전선(0.12m)보다 굵지 않다 (처음 0.4m 는 굵은 막대로 보여 리뷰에서 지적됨)");
            Assert.LessOrEqual(t.linkWidth, 0.15f, "가는 선의 상한 0.15m (송전탑 연결선 0.1m ~ 0.15m 범위)");
            Assert.GreaterOrEqual(t.linkWidth, pylon.linkWidth, "송전탑 연결선(0.1m)보다 가늘지 않다");
            Assert.AreEqual(0.5f, asteroid.extractorOutputMultiplier, "소행성 위 추출기 출력 = 행성 추출기 x 0.5");
            Assert.AreEqual(200, build.transmitterCost, "송신기 200");
            Assert.AreEqual(200, build.receiverCost, "수신기 200");
            Assert.Greater(build.transmitterCost, build.pylonCost, "송전탑(70)보다 비싸다");
            Assert.Greater(build.receiverCost, build.pylonCost);
            Assert.Greater(build.transmitterCost, build.shieldGeneratorCost, "기존 시설 중 가장 비싼 보호막 발생기(150)보다도 비싸다");
            Assert.Greater(t.maxDistance, new RadarConfig().zoneRadius, "연결 거리는 레이더 구역보다 훨씬 멀다");
            var cfg = ScriptableObject.CreateInstance<GameConfig>();
            Assert.IsNotNull(cfg.transmission, "GameConfig 에 transmission 그룹이 있다");
            Assert.AreEqual(JsonUtility.ToJson(t), JsonUtility.ToJson(cfg.transmission));
            UnityEngine.Object.DestroyImmediate(cfg);
            Metric.Log($"송신기/수신기 설정 기본값: 연결 최대 거리 {t.maxDistance}m, 안테나 높이 {t.antennaHeight}m, 연결선 굵기 {t.linkWidth}m (전선 {new FxConfig().wireWidth}m / 송전탑 연결선 {pylon.linkWidth}m), 건설 비용 송신기 {build.transmitterCost} / 수신기 {build.receiverCost} (송전탑 {build.pylonCost}), 소행성 추출기 출력 배율 {asteroid.extractorOutputMultiplier}");
        }

        [Test]
        public void TheNewEnumValues_AreAppendedAfterTheOldOnes_AndTheNewToolsAreKeysZeroAndMinus()
        {
            Assert.AreEqual(8, (int)BuildingKind.Transmitter, "9단계: BuildingKind 8 = 송신기 (로켓 발사대 7 뒤)");
            Assert.AreEqual(9, (int)BuildingKind.Receiver, "BuildingKind 9 = 수신기");
            Assert.AreEqual(10, (int)BuildTool.Transmitter, "BuildTool 10 = 송신기 (숫자 키 0 = 10번째 도구)");
            Assert.AreEqual(11, (int)BuildTool.Receiver, "BuildTool 11 = 수신기 (마이너스 키 = 11번째 도구)");
            Assert.AreEqual(7, (int)BuildingKind.LaunchPad, "기존 번호는 그대로");
            Assert.AreEqual(9, (int)BuildTool.LaunchPad);
            Assert.AreEqual(0, (int)BuildTool.None);
            // 3차 3단계: 전선 기둥 Mk1 / Mk2 / Mk3 가 더해져 도구 14개 + 없음 = 휠 순환 15칸, 건물 종류 13개 (기존 번호는 그대로, 새 번호는 뒤에: BuildingKind 10~12, BuildTool 12~14)
            Assert.AreEqual(15, Enum.GetValues(typeof(BuildTool)).Length, "도구 14개 + 없음");
            Assert.AreEqual(14, Enum.GetValues(typeof(BuildingKind)).Length);
            Assert.AreEqual(10, (int)BuildingKind.WirePoleMk1, "3차 3단계: BuildingKind 10~12 = 전선 기둥 Mk1~Mk3 (수신기 9 뒤)");
            Assert.AreEqual(12, (int)BuildingKind.WirePoleMk3);
            Assert.AreEqual(12, (int)BuildTool.WirePoleMk1, "BuildTool 12~14 = 전선 기둥 Mk1~Mk3 (= [ ] 키)");
            Assert.AreEqual(14, (int)BuildTool.WirePoleMk3);
            Assert.IsTrue(BuildController.TryKindOf(BuildTool.WirePoleMk1, out BuildingKind m1));
            Assert.AreEqual(BuildingKind.WirePoleMk1, m1);
            Assert.IsTrue(BuildController.TryKindOf(BuildTool.WirePoleMk2, out BuildingKind m2));
            Assert.AreEqual(BuildingKind.WirePoleMk2, m2);
            Assert.IsTrue(BuildController.TryKindOf(BuildTool.WirePoleMk3, out BuildingKind m3));
            Assert.AreEqual(BuildingKind.WirePoleMk3, m3);
            Assert.IsTrue(BuildController.TryKindOf(BuildTool.Transmitter, out BuildingKind t));
            Assert.AreEqual(BuildingKind.Transmitter, t);
            Assert.IsTrue(BuildController.TryKindOf(BuildTool.Receiver, out BuildingKind r));
            Assert.AreEqual(BuildingKind.Receiver, r);
            Assert.IsFalse(BuildController.TryKindOf(BuildTool.Wire, out _), "전선 도구는 설치 도구가 아니다 (짝짓기도 전선 도구로)");
            StringAssert.Contains("1 ~ 9", HudView.MenuSelectHint);   // 3차 3단계: 기둥 도구 키(= [ ])가 더해질 수 있어 앞쪽 키 안내만 본다
            Assert.AreEqual(BuildingRules.NotAllowedMessage, BuildController.Describe(PlaceResult.NotAllowedOnBody));
            foreach (BuildingKind kind in Enum.GetValues(typeof(BuildingKind)))
            {
                Assert.IsTrue(BuildingRules.AllowedOn(kind, null), kind + ": 9단계 모든 건물 허용");
            }
            Metric.Log($"9단계 열거 번호: BuildingKind.Transmitter = {(int)BuildingKind.Transmitter}, Receiver = {(int)BuildingKind.Receiver}; BuildTool.Transmitter = {(int)BuildTool.Transmitter} (키 0), Receiver = {(int)BuildTool.Receiver} (키 -); 3차 3단계 BuildTool.WirePoleMk1~3 = {(int)BuildTool.WirePoleMk1}~{(int)BuildTool.WirePoleMk3} (키 = [ ]), 건설 도구 {Enum.GetValues(typeof(BuildTool)).Length - 1}개 + 없음");
        }

        [Test]
        public void TheNumberKeys_MapOneToNine_ZeroToTen_MinusToEleven()
        {
            // 실제 장치(DeviceInputSource)가 쓰는 매핑 함수: 눌린 키 판정 함수만 바꿔 끼워 시험한다
            UnityEngine.InputSystem.Key[] digits =
            {
                UnityEngine.InputSystem.Key.Digit1, UnityEngine.InputSystem.Key.Digit2, UnityEngine.InputSystem.Key.Digit3, UnityEngine.InputSystem.Key.Digit4, UnityEngine.InputSystem.Key.Digit5,
                UnityEngine.InputSystem.Key.Digit6, UnityEngine.InputSystem.Key.Digit7, UnityEngine.InputSystem.Key.Digit8, UnityEngine.InputSystem.Key.Digit9,
            };
            for (int i = 0; i < digits.Length; i++)
            {
                UnityEngine.InputSystem.Key pressed = digits[i];
                Assert.AreEqual(i + 1, GameInput.NumberFromKeys(k => k == pressed), "키 " + (i + 1) + " 는 기존 그대로");
            }
            Assert.AreEqual(10, GameInput.NumberFromKeys(k => k == UnityEngine.InputSystem.Key.Digit0), "0 키 = 10번째 도구 (송신기)");
            Assert.AreEqual(11, GameInput.NumberFromKeys(k => k == UnityEngine.InputSystem.Key.Minus), "마이너스 키 = 11번째 도구 (수신기)");
            Assert.AreEqual(0, GameInput.NumberFromKeys(k => false), "아무 키도 없으면 0");
            Assert.AreEqual(0, GameInput.NumberFromKeys(k => k == UnityEngine.InputSystem.Key.A), "숫자가 아닌 키는 0");
            // 3차 3단계: 숫자 키 11개가 다 차서 전선 기둥 도구는 마이너스 옆의 = 와 그 옆의 [ ] 키다
            Assert.AreEqual(12, GameInput.NumberFromKeys(k => k == UnityEngine.InputSystem.Key.Equals), "= 키 = 12번째 도구 (전선 기둥 Mk1)");
            Assert.AreEqual(13, GameInput.NumberFromKeys(k => k == UnityEngine.InputSystem.Key.LeftBracket), "[ 키 = 13번째 도구 (전선 기둥 Mk2)");
            Assert.AreEqual(14, GameInput.NumberFromKeys(k => k == UnityEngine.InputSystem.Key.RightBracket), "] 키 = 14번째 도구 (전선 기둥 Mk3)");
            Assert.AreEqual(0, GameInput.NumberFromKeys(k => k == UnityEngine.InputSystem.Key.Backslash), "] 옆의 다른 키는 쓰지 않는다");
            Assert.AreEqual(3, GameInput.NumberFromKeys(k => k == UnityEngine.InputSystem.Key.Digit3 || k == UnityEngine.InputSystem.Key.Digit0), "동시에 눌리면 작은 숫자 먼저");
            Assert.AreEqual(10, GameInput.NumberFromKeys(k => k == UnityEngine.InputSystem.Key.Digit0 || k == UnityEngine.InputSystem.Key.Minus), "0 이 마이너스보다 먼저");
            Assert.AreEqual(11, GameInput.NumberFromKeys(k => k == UnityEngine.InputSystem.Key.Minus || k == UnityEngine.InputSystem.Key.Equals), "마이너스가 = 보다 먼저");
            Assert.AreEqual(12, GameInput.NumberFromKeys(k => k == UnityEngine.InputSystem.Key.Equals || k == UnityEngine.InputSystem.Key.LeftBracket), "= 가 [ 보다 먼저");
            Assert.AreEqual(13, GameInput.NumberFromKeys(k => k == UnityEngine.InputSystem.Key.LeftBracket || k == UnityEngine.InputSystem.Key.RightBracket), "[ 가 ] 보다 먼저");
            Assert.AreEqual(1, GameInput.NumberFromKeys(k => k == UnityEngine.InputSystem.Key.RightBracket || k == UnityEngine.InputSystem.Key.Digit1), "숫자 키가 기둥 키보다 먼저");
            Metric.Log("숫자 키 매핑(순수 함수): 1~9 -> 1~9 (기존 그대로), 0 -> 10, 마이너스 -> 11, = -> 12, [ -> 13, ] -> 14, 없음 -> 0, 동시에 눌리면 작은 쪽 먼저");
        }

        // ── 실행 순서 ───────────────────────────────────────────

        static int OrderOf(Type type)
        {
            var attribute = (DefaultExecutionOrder)Attribute.GetCustomAttribute(type, typeof(DefaultExecutionOrder));
            return attribute != null ? attribute.order : 0;
        }

        [Test]
        public void TheUpdateOrder_RunsTheTransmissionEvaluationAfterTheMovingBodiesAndTheMeteors_AndBeforeTheDetectionAndTheDefenses()
        {
            // 행성 -100 < 소행성 -50 < 운석 0 < 송전 연결 평가 3 < 탐지 5 < 방어시설 10: 두 천체가 이번 프레임 위치로 간 뒤에 안테나 위치를 읽고,
            // 연결 상태가 바뀌어 전력망이 달라지면 같은 프레임의 탐지/방어시설이 새 충족률을 본다.
            int manager = OrderOf(typeof(GameManager)), planet = OrderOf(typeof(Planet)), asteroid = OrderOf(typeof(Asteroid)), meteor = OrderOf(typeof(Meteor));
            int transmission = OrderOf(typeof(TransmissionSystem)), detection = OrderOf(typeof(DetectionSystem));
            int turret = OrderOf(typeof(Turret)), laser = OrderOf(typeof(Laser)), launcher = OrderOf(typeof(MissileLauncher)), missile = OrderOf(typeof(Missile));
            int hud = OrderOf(typeof(HudView));
            Assert.AreEqual(-100, planet);
            Assert.AreEqual(-50, asteroid);
            Assert.AreEqual(0, meteor);
            Assert.AreEqual(3, transmission, "송전 연결 평가는 순서 3");
            Assert.AreEqual(5, detection);
            Assert.AreEqual(10, turret);
            Assert.Less(manager, planet);
            Assert.Less(planet, asteroid, "행성 자전 -> 소행성 공전");
            Assert.Less(asteroid, meteor);
            Assert.Less(meteor, transmission, "운석이 움직인 뒤");
            Assert.Less(transmission, detection, "탐지보다 먼저: 전력망이 바뀌면 탐지(레이더 효율)가 같은 프레임에 본다");
            Assert.Less(transmission, turret);
            Assert.Less(transmission, laser);
            Assert.Less(transmission, launcher);
            Assert.Less(launcher, missile);
            Assert.Less(transmission, hud, "HUD 는 모두 끝난 뒤");
            Metric.Log($"Update 실행 순서(9단계): GameManager {manager} < Planet {planet} < Asteroid {asteroid} < Meteor {meteor} < TransmissionSystem {transmission} < DetectionSystem {detection} < Turret {turret} = Laser {laser} = MissileLauncher {launcher} < Missile {missile} < HudView {hud} / 연결선 표시(TransmissionLinkView)는 LateUpdate 기본 순서 {OrderOf(typeof(TransmissionLinkView))}");
        }

        // ── 소행성 추출기 출력 (수식) ───────────────────────────

        [Test]
        public void AnAsteroidExtractor_OutputsTheBaseOutputTimesTheMultiplier_WhateverThePlanetLife()
        {
            var energy = new EnergyConfig();
            float multiplier = new AsteroidConfig().extractorOutputMultiplier;
            float[] lifeRatios = { 1f, 0.5f, 0f };
            var lines = new List<string>();
            for (int level = 1; level <= energy.maxLevel; level++)
            {
                float baseOutput = energy.GetBaseOutput(level);
                foreach (float ratio in lifeRatios)
                {
                    float life = 1000f * ratio;
                    float planet = EnergyMath.ExtractorOutput(baseOutput, life, 1000f);
                    float asteroid = EnergyMath.AsteroidExtractorOutput(baseOutput, multiplier);
                    Assert.AreEqual(baseOutput * ratio, planet, 1e-5f, "행성 추출기 Lv" + level + " 생명력 " + ratio);
                    Assert.AreEqual(baseOutput * 0.5f, asteroid, 1e-5f, "소행성 추출기 Lv" + level + " (생명력 " + ratio + " 와 무관)");
                    if (level == 3) lines.Add($"생명력 {ratio * 100f:0}%: 행성 {planet} / 소행성 {asteroid}");
                }
            }
            Assert.AreEqual(5f, EnergyMath.AsteroidExtractorOutput(10f, 0.5f), "Lv1 10 -> 5");
            Assert.AreEqual(11f, EnergyMath.AsteroidExtractorOutput(22f, 0.5f), "Lv2 22 -> 11");
            Assert.AreEqual(19f, EnergyMath.AsteroidExtractorOutput(38f, 0.5f), "Lv3 38 -> 19");
            Assert.AreEqual(30f, EnergyMath.AsteroidExtractorOutput(60f, 0.5f), "Lv4 60 -> 30");
            Assert.AreEqual(45f, EnergyMath.AsteroidExtractorOutput(90f, 0.5f), "Lv5 90 -> 45");
            Assert.AreEqual(0f, EnergyMath.AsteroidExtractorOutput(90f, -1f), "음수 배율은 0");
            Assert.AreEqual(90f, EnergyMath.AsteroidExtractorOutput(90f, 1f), "배율 1 = 행성 추출기 생명력 100% 와 같다");
            int[] levels = { 1, 2, 3, 4, 5 };
            string asteroidOutputs = string.Join("/", Array.ConvertAll(levels, l => EnergyMath.AsteroidExtractorOutput(energy.GetBaseOutput(l), multiplier).ToString()));
            string planetOutputs = string.Join("/", Array.ConvertAll(levels, l => energy.GetBaseOutput(l).ToString()));
            Metric.Log("소행성 추출기 출력(순수 수식, 배율 " + multiplier + "): Lv1~5 = " + asteroidOutputs + " (행성 추출기 생명력 100%: " + planetOutputs + "), Lv3 " + string.Join(" · ", lines));
        }

        // ── HUD 문구 ────────────────────────────────────────────

        [Test]
        public void TheExtractorPanelLine_ShowsTheAsteroidMultiplier_AndTheLifeRatioOnThePlanet()
        {
            Assert.AreEqual("출력  8.5  (기본 10 × 생명력 85%)", HudView.ExtractorOutputText(false, 8.5f, 10f, 0.85f, 0.5f), "행성 위: 기존 문구 그대로");
            Assert.AreEqual("출력  5  (기본 10 × 소행성 ×0.5)", HudView.ExtractorOutputText(true, 5f, 10f, 0.85f, 0.5f), "소행성 위: 생명력 대신 '소행성 ×0.5'");
            Assert.AreEqual("출력  5  (기본 10 × 소행성 ×0.5)", HudView.ExtractorOutputText(true, 5f, 10f, 0f, 0.5f), "행성 생명력이 0 이어도 같다");
            StringAssert.DoesNotContain("생명력", HudView.ExtractorOutputText(true, 5f, 10f, 0.2f, 0.5f));
            Assert.AreEqual("출력  22.5  (기본 45 × 소행성 ×0.5)", HudView.ExtractorOutputText(true, 22.5f, 45f, 1f, 0.5f));
        }

        [Test]
        public void TheRelayPanelLines_ShowThePartnerDistanceAndTheState()
        {
            Assert.AreEqual("짝  수신기 · 소행성 L1   거리 8421m (최대 9000m)", HudView.RelayPartnerText("수신기", "소행성 L1", 8421.4, 9000f));
            Assert.AreEqual("짝  송신기 · 행성   거리 312m (최대 9000m)", HudView.RelayPartnerText("송신기", "행성", 311.6, 9000f));
            Assert.AreEqual("짝  수신기   거리 0m (최대 9000m)", HudView.RelayPartnerText("수신기", null, 0.0, 9000f), "천체 이름이 없으면 생략");
            Assert.AreEqual("짝  없음", HudView.RelayPartnerText(null, null, 123.0, 9000f));
            Assert.AreEqual("짝  없음", HudView.RelayPartnerText(string.Empty, "행성", 5.0, 9000f));
            Assert.AreEqual("상태  연결됨", HudView.RelayStateText(TransmissionState.Connected));
            Assert.AreEqual("상태  끊김: 거리 초과", HudView.RelayStateText(TransmissionState.OutOfRange));
            Assert.AreEqual("상태  끊김: 행성에 가림", HudView.RelayStateText(TransmissionState.Blocked));
            Assert.AreEqual("상태  짝 없음", HudView.RelayStateText(TransmissionState.NoPartner));
            Metric.Log($"송수신기 패널 문구: '{HudView.RelayPartnerText("수신기", "소행성 L1", 8421.4, 9000f)}' / '{HudView.RelayStateText(TransmissionState.OutOfRange)}' / '{HudView.RelayStateText(TransmissionState.Blocked)}' / '{HudView.RelayStateText(TransmissionState.NoPartner)}' (순수 함수)");
        }

        [Test]
        public void TheBuildMenuAdvertisesTheNewKeys_InTheHintLine()
        {
            StringAssert.Contains("0", HudView.MenuSelectHint);
            StringAssert.Contains("-", HudView.MenuSelectHint);
            StringAssert.Contains("1 ~ 9", HudView.MenuSelectHint);
        }
    }
}
