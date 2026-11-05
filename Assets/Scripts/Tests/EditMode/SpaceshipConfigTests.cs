using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 우주선 설정과 순수 계산 (3차 2단계): 명세로 정해진 기본값 10개 / 구현이 정한 제안값이 지켜야 하는 관계 / SpaceshipMath 의 경계 값.
    /// 순수 함수라 Unity 장면 없이 값을 직접 넣어 본다 (경계는 float 로 정확히 표현되는 값과 바로 옆 값으로 가른다). 실제 비행 · 착륙은 PlayMode 시험이 본다.
    /// </summary>
    public class SpaceshipConfigTests
    {
        // ── 실행 순서 ───────────────────────────────────────────

        static int OrderOf(System.Type type)
        {
            var attribute = (DefaultExecutionOrder)System.Attribute.GetCustomAttribute(type, typeof(DefaultExecutionOrder));
            return attribute != null ? attribute.order : 0;
        }

        [Test]
        public void TheUpdateOrder_RunsTheSpaceshipSystemAfterThePlanetAndAsteroids_AndBeforeThePlayerAndMeteors()
        {
            // 우주선 시스템(-40)은 행성(-100) · 소행성(-50)이 이번 프레임 위치로 움직인 뒤에 풀어야 지표 속도 · 착륙 판정이 이번 프레임 위치를 보고 (주차한 우주선이 한 프레임 어긋나지 않는다),
            // 플레이어 · 운석(0) 앞이어야 하차 · 탑승한 프레임의 E 소비(consumedFrame)가 PlayerInteractor 보다 먼저 정해진다.
            int manager = OrderOf(typeof(GameManager)), planet = OrderOf(typeof(Planet)), asteroid = OrderOf(typeof(Asteroid)), ships = OrderOf(typeof(SpaceshipSystem));
            int player = OrderOf(typeof(PlayerController)), interactor = OrderOf(typeof(PlayerInteractor)), meteor = OrderOf(typeof(Meteor));
            Assert.AreEqual(-40, ships);
            Assert.Less(manager, ships, "게임 시계(PlayTime) 가 먼저 올라간다");
            Assert.Less(planet, ships, "행성 자전 다음");
            Assert.Less(asteroid, ships, "소행성 공전 다음");
            Assert.Less(ships, player, "플레이어 앞");
            Assert.Less(ships, interactor, "E 키를 읽는 PlayerInteractor 앞 (하차 · 탑승한 프레임의 E 소비)");
            Assert.Less(ships, meteor, "운석 이동 앞");
            Metric.Log($"Update 실행 순서(3차 2단계): GameManager {manager} < Planet {planet} < Asteroid {asteroid} < SpaceshipSystem {ships} < PlayerController {player} = PlayerInteractor {interactor} = Meteor {meteor}");
        }

        [Test]
        public void TheBounceText_NeverShowsNumbersInsideTheLimit_ForARefusal()
        {
            // 접지 판정은 실수로 한다: 경사 25.3도 · 속도 10.4 m/s 는 불가인데 반올림하면 한계와 같아 보이던 문구 (독립 검토에서 발견). HUD 와 같은 규칙(HudText.OverLimit / Limit)으로 보인다
            Assert.AreEqual("착륙 실패: 경사 26도 (최대 25도)", Spaceship.BounceText(LandingReadiness.TooTilted, 25.3f, 3f));
            Assert.AreEqual("착륙 실패: 속도 11 m/s (최대 10 m/s)", Spaceship.BounceText(LandingReadiness.TooFast, 5f, 10.4f));
            Assert.AreEqual("착륙 실패: 경사 26도 · 속도 11 m/s", Spaceship.BounceText(LandingReadiness.TiltedAndFast, 25.2f, 10.2f));
            Assert.AreEqual("착륙 실패: 경사 32도 (최대 25도)", Spaceship.BounceText(LandingReadiness.TooTilted, 32.4f, 3f), "한계보다 한참 넘으면 반올림한 값 그대로");
        }

        // ── 설정 기본값 ─────────────────────────────────────────

        [Test]
        public void TheSpecValues_AreTheDefaults()
        {
            var c = new SpaceshipConfig();
            Assert.AreEqual(2713, c.buildCost, "6차 실측 배수10.85를 옛총점250에 적용해 올림");
            Assert.AreEqual(5f, c.boardRange, "탑승 거리 5m");
            Assert.AreEqual(500f, c.nearAltitude, "천체 근처 = 지표에서 500m 이내");
            Assert.AreEqual(150f, c.nearMaxSpeed, "천체 근처 최고 속도 150m/s");
            Assert.AreEqual(600f, c.farMaxSpeed, "천체에서 먼 곳 최고 속도 600m/s");
            Assert.AreEqual(3f, c.boostSpeedMultiplier, "부스트 x3");
            Assert.AreEqual(25f, c.landingMaxTiltDeg, "착륙 성공 최대 경사 25도");
            Assert.AreEqual(10f, c.landingMaxSpeed, "착륙 성공 최대 속도 10m/s");
            Assert.IsTrue(c.assistDefaultOn, "감속 보조는 처음에 켜져 있다");
            Assert.IsTrue(c.levelDefaultOn, "수평 보정은 처음에 켜져 있다");

            // 건조소(예전의 로켓 발사대) 건설 비용은 그대로 100: 레이저(100)와 같은 수준이고 기존 시설 비용 범위(추출기 60 ~ 보호막 발생기 150) 안이다
            var build = new BuildConfig();
            Assert.AreEqual(1085, build.launchPadCost, "6차 건조소 비용: 100의10.85배");
            Assert.AreEqual(build.laserCost, build.launchPadCost, "같은 옛총점을 가진 레이저와 같은 비용");
            Assert.GreaterOrEqual(build.launchPadCost, build.extractorCost);
            Assert.LessOrEqual(build.launchPadCost, build.shieldGeneratorCost);
            Assert.Greater(c.buildCost, build.launchPadCost, "우주선은 건조소보다 비싸다");
            Metric.Log($"우주선 설정 기본값(명세): 건조 {c.buildCost} (건조소 건설 {build.launchPadCost}), 탑승 거리 {c.boardRange}m, 천체 근처 {c.nearAltitude}m 이내, 최고 속도 {c.nearMaxSpeed} / {c.farMaxSpeed}m/s (부스트 x{c.boostSpeedMultiplier}), 착륙 경사 {c.landingMaxTiltDeg}도 / 속도 {c.landingMaxSpeed}m/s 이하, 감속 보조 {c.assistDefaultOn} · 수평 보정 {c.levelDefaultOn} 기본");
        }

        [Test]
        public void ThePhase9FlightValues_AreSeventyPercentShipGravity_AndTheAltitudeHoldOff()
        {
            // 9차 6단계 (비행 조정): 우주선만 천체 중력의 70% 를 받고 (플레이어 · 파편은 천체 중력 그대로), 고도 자동 유지(C 키 · F10 설정)는 처음에 꺼져 있다.
            var c = new SpaceshipConfig();
            Assert.AreEqual(0.7f, c.gravityScale, "우주선 중력 배율 70%");
            Assert.IsFalse(c.altitudeHoldDefaultOn, "고도 자동 유지는 처음에 꺼져 있다 (켜려면 C 키나 F10 설정)");

            // 기본 천체 중력은 행성 · 소행성 모두 22 -> 우주선이 느끼는 낙하 가속도 22 x 0.7 = 15.4 m/s² (PlayMode 의 15.4 기대값이 이 전제를 쓴다)
            float planet = new PlanetConfig().gravity, asteroid = new AsteroidConfig().surfaceGravity;
            Assert.AreEqual(22f, planet, "전제: 행성 중력 22");
            Assert.AreEqual(22f, asteroid, "전제: 소행성 표면 중력 22");
            Assert.AreEqual(15.4f, SpaceshipMath.ShipGravity(planet, c), 1e-4f, "행성 위: 22 x 0.7 = 15.4");
            Assert.AreEqual(15.4f, SpaceshipMath.ShipGravity(asteroid, c), 1e-4f, "소행성 위: 22 x 0.7 = 15.4");
            Metric.Log($"우주선 비행 조정 기본값(9차 6단계): 중력 배율 {c.gravityScale} -> 낙하 가속도 {SpaceshipMath.ShipGravity(planet, c)} m/s² (천체 중력 {planet}), 고도 유지 기본 {(c.altitudeHoldDefaultOn ? "켜짐" : "꺼짐")}");
        }

        [Test]
        public void TheProposedValues_KeepTheRelationsTheControlsRelyOn()
        {
            var c = new SpaceshipConfig();
            float gravity = Mathf.Max(new PlanetConfig().gravity, new AsteroidConfig().surfaceGravity);   // 가장 센 천체 중력 (기본 22)

            // 추력과 감속은 중력(22)보다 커야 한다: 그래야 이륙하고, 입력이 없을 때 제자리에 뜬 채로 멈춘다 (SpaceshipMath.ApplyAssist 의 설명)
            Assert.Greater(c.verticalAccel, gravity, "위로 추력 > 중력: 이륙한다");
            Assert.Greater(c.assistAccel, gravity, "감속 보조 > 중력: 입력이 없으면 제자리에 뜬 채 멈춘다");
            Assert.Greater(c.forwardAccel, 0f);
            Assert.Greater(c.strafeAccel, 0f);
            Assert.GreaterOrEqual(c.boostAccelMultiplier, 1f, "부스트는 추력을 줄이지 않는다");
            Assert.Greater(c.overspeedDecel, 0f, "최고 속도를 넘으면 줄어든다");

            // 착륙 다리: 접는 고도 > 펼치는 고도 (사이에서는 현재 상태 유지 - 경계에서 깜박이지 않는다), 둘 다 천체 근처 안
            Assert.Greater(c.gearDeployAltitude, 0f);
            Assert.Greater(c.gearRetractAltitude, c.gearDeployAltitude, "접는 고도 > 펼치는 고도");
            Assert.Less(c.gearRetractAltitude, c.nearAltitude, "착륙 다리는 천체 근처 안에서 오르내린다");

            // 속도: 근처 < 먼 곳, 착륙 속도는 근처 최고 속도보다 한참 낮다
            Assert.Less(c.nearMaxSpeed, c.farMaxSpeed, "천체 근처 최고 속도 < 먼 곳 최고 속도");
            Assert.Less(c.landingMaxSpeed, c.nearMaxSpeed, "착륙 속도 기준 < 근처 최고 속도");
            Assert.GreaterOrEqual(c.boostSpeedMultiplier, 1f);

            // 세계 경계는 별 구(반지름 30000m) 바깥이어야 별 배경 안에서 날 수 있다
            float starRadius = new FxConfig().starRadius;
            Assert.Greater(c.worldLimit, starRadius, "세계 경계 > 별 구 반지름 (30000m)");

            // 착륙한 우주선의 점유 반경은 건조소 점유 반경보다 작다 (건조소 갑판 가운데에 앉으면 건조소 옆에서 새로 막는 것이 없다)
            Assert.Greater(c.footprintRadius, 0f);
            Assert.Less(c.footprintRadius, new FootprintConfig().launchPad, "우주선 점유 반경 < 건조소 점유 반경");
            Assert.Greater(c.shipyardDeckHeight, 0f);

            // 카메라: 추적 카메라는 기체 뒤 위에 있다
            Assert.Greater(c.chaseDistance, 0f);
            Assert.GreaterOrEqual(c.chaseHeight, 0f);
            Metric.Log($"우주선 제안값의 관계: 위 추력 {c.verticalAccel} > 감속 보조 기준 중력 {gravity} (감속 보조 {c.assistAccel}), 다리 {c.gearDeployAltitude}m 펼침 < {c.gearRetractAltitude}m 접음 < 천체 근처 {c.nearAltitude}m, 세계 경계 {c.worldLimit}m > 별 구 {starRadius}m, 우주선 점유 {c.footprintRadius}m < 건조소 점유 {new FootprintConfig().launchPad}m");
        }

        [Test]
        public void TheShipGravity_StaysBelowTheThrustAndTheAssist_SoTheTakeoffAndTheHoverStillWork()
        {
            // 9차 6단계: 우주선이 실제로 받는 중력은 천체 중력 x gravityScale (SpaceshipMath.ShipGravity, 기본 22 x 0.7 = 15.4).
            // 바로 위 관계 시험은 천체 중력 22 로 비교한다 - 22 를 이기는 추력 · 감속 보조는 15.4 도 이기므로 그 시험은 그대로 유효하다(더 엄격한 쪽).
            // 여기서는 우주선이 받는 값 자체로 같은 관계를 확인한다 (배율을 올리면 먼저 깨지는 쪽이 이 관계다).
            var c = new SpaceshipConfig();
            float body = Mathf.Max(new PlanetConfig().gravity, new AsteroidConfig().surfaceGravity);   // 가장 센 천체 중력 (기본 22)
            float ship = SpaceshipMath.ShipGravity(body, c);                                          // 우주선이 받는 값 (기본 15.4)
            Assert.LessOrEqual(ship, body, "기본 배율은 중력을 키우지 않는다 (15.4 <= 22)");
            Assert.Greater(c.verticalAccel, ship, "위로 추력 > 우주선 중력: 이륙한다 (55 > 15.4)");
            Assert.Greater(c.assistAccel, ship, "감속 보조 > 우주선 중력: 입력이 없으면 제자리에 뜬 채 멈춘다 (60 > 15.4)");

            foreach (float dt in new[] { 1f / 120f, 1f / 60f, 1f / 30f, 0.1f })
            {
                // 감속 보조 켬: 매 스텝 우주선 중력(15.4 x dt)을 더한 뒤 감속 보조(60 x dt)를 적용하면 한 스텝 안에 정확히 0 으로 돌아온다 -> 제자리에 뜬 채 멈춘다
                Vector3 hover = Vector3.zero;
                for (int i = 0; i < 600; i++)
                {
                    hover.y -= ship * dt;
                    hover = SpaceshipMath.ApplyAssist(hover, Vector3.zero, c.assistAccel, dt);
                }
                Assert.AreEqual(0f, hover.y, "dt " + dt + ": 감속 보조 켬은 우주선 중력을 매 스텝 지운다");

                // 감속 보조 끔: 지우는 것이 없으니 1초 동안 중력 x 1초 = 15.4 m/s 가 쌓인다 (천체 중력 22 였다면 22). 스텝 수 n = 1/dt 이므로 n x (15.4 x dt) = 15.4
                int steps = Mathf.RoundToInt(1f / dt);
                Vector3 fall = Vector3.zero;
                for (int i = 0; i < steps; i++) fall.y -= ship * dt;
                Assert.AreEqual(-15.4f, fall.y, 1e-3f, "dt " + dt + ": 1초 낙하 속도는 15.4 (22 가 아니다)");
                Assert.Greater(fall.y, -body, "dt " + dt + ": 천체 중력 그대로(22)보다 느리게 떨어진다");
            }
        }

        [Test]
        public void ADataWithOnlyOneField_KeepsTheCodeDefaultsForTheRest()
        {
            // 이후 단계가 우주선 설정에 필드를 더해도, 새 필드가 없는 구 에셋 데이터는 코드 기본값으로 읽힌다 (3차 2단계 이전 포탑 설정과 같은 방식)
            SpaceshipConfig partial = JsonUtility.FromJson<SpaceshipConfig>("{\"buildCost\":300}");
            Assert.AreEqual(300, partial.buildCost, "있는 필드는 읽는다");
            Assert.AreEqual(5f, partial.boardRange, "없는 필드는 코드 기본값");
            Assert.AreEqual(150f, partial.nearMaxSpeed);
            Assert.IsTrue(partial.assistDefaultOn);
            Assert.AreEqual(0.7f, partial.gravityScale, "9차 6단계 새 필드 gravityScale: 없는 구 데이터는 코드 기본값 0.7");
            Assert.IsFalse(partial.altitudeHoldDefaultOn, "9차 6단계 새 필드 altitudeHoldDefaultOn: 없는 구 데이터는 코드 기본값 꺼짐");

            // 직렬화 왕복: 모든 필드가 JsonUtility 로 저장 · 복원된다
            string json = JsonUtility.ToJson(new SpaceshipConfig());
            Assert.AreEqual(json, JsonUtility.ToJson(JsonUtility.FromJson<SpaceshipConfig>(json)), "저장했다 읽은 값이 그대로다");

            // 9차 6단계 새 필드도 값이 그대로 저장 · 복원된다. 명시한 값(0 · 켜짐)은 코드 기본값으로 되돌아가지 않는다
            var custom = new SpaceshipConfig { gravityScale = 0.55f, altitudeHoldDefaultOn = true };
            SpaceshipConfig restored = JsonUtility.FromJson<SpaceshipConfig>(JsonUtility.ToJson(custom));
            Assert.AreEqual(0.55f, restored.gravityScale, "저장했다 읽은 중력 배율");
            Assert.IsTrue(restored.altitudeHoldDefaultOn, "저장했다 읽은 고도 유지 기본 켜짐");
            SpaceshipConfig noGravity = JsonUtility.FromJson<SpaceshipConfig>("{\"gravityScale\":0,\"altitudeHoldDefaultOn\":true}");
            Assert.AreEqual(0f, noGravity.gravityScale, "명시한 0 은 코드 기본값 0.7 로 되돌아가지 않는다 (중력 없음)");
            Assert.IsTrue(noGravity.altitudeHoldDefaultOn);
            Assert.AreEqual(5f, noGravity.boardRange, "나머지 필드는 코드 기본값");
        }

        // ── 속도 상한 ───────────────────────────────────────────

        [Test]
        public void MaxSpeed_IsTheNearLimitBelowTheNearAltitude_TheFarLimitFromIt_AndBoostMultipliesBoth()
        {
            var c = new SpaceshipConfig();   // 근처 500m / 150 / 600 / 부스트 x3
            Assert.IsTrue(SpaceshipMath.IsNear(0f, c));
            Assert.IsTrue(SpaceshipMath.IsNear(499.99f, c), "499.99m 는 근처");
            Assert.IsFalse(SpaceshipMath.IsNear(500f, c), "정확히 500m 는 근처가 아니다 (고도가 nearAltitude 보다 낮을 때만 근처)");

            Assert.AreEqual(150f, SpaceshipMath.MaxSpeed(0f, c, false), "지표: 150");
            Assert.AreEqual(150f, SpaceshipMath.MaxSpeed(-3f, c, false), "지표 아래로 파고들어도 근처");
            Assert.AreEqual(150f, SpaceshipMath.MaxSpeed(499.99f, c, false), "경계 바로 아래(499.99m): 근처 150");
            Assert.AreEqual(600f, SpaceshipMath.MaxSpeed(500f, c, false), "정확히 500m: 먼 곳 600");
            Assert.AreEqual(600f, SpaceshipMath.MaxSpeed(500.01f, c, false));
            Assert.AreEqual(600f, SpaceshipMath.MaxSpeed(100000f, c, false), "아주 먼 곳도 600");

            Assert.AreEqual(450f, SpaceshipMath.MaxSpeed(100f, c, true), "근처 부스트: 150 x 3");
            Assert.AreEqual(450f, SpaceshipMath.MaxSpeed(499.99f, c, true));
            Assert.AreEqual(1800f, SpaceshipMath.MaxSpeed(500f, c, true), "먼 곳 부스트: 600 x 3");

            // 값은 설정에서 온다
            var custom = new SpaceshipConfig { nearAltitude = 1000f, nearMaxSpeed = 20f, farMaxSpeed = 70f, boostSpeedMultiplier = 2f };
            Assert.AreEqual(20f, SpaceshipMath.MaxSpeed(999.9f, custom, false));
            Assert.AreEqual(70f, SpaceshipMath.MaxSpeed(1000f, custom, false), "경계는 설정의 nearAltitude");
            Assert.AreEqual(40f, SpaceshipMath.MaxSpeed(0f, custom, true));
            Assert.AreEqual(140f, SpaceshipMath.MaxSpeed(1000f, custom, true));
            Metric.Log($"우주선 최고 속도: 499.99m {SpaceshipMath.MaxSpeed(499.99f, c, false)} / 500m {SpaceshipMath.MaxSpeed(500f, c, false)} (m/s), 부스트 {SpaceshipMath.MaxSpeed(499.99f, c, true)} / {SpaceshipMath.MaxSpeed(500f, c, true)}");
        }

        [Test]
        public void StepToward_MovesAtMostMaxDeltaAndNeverOvershoots()
        {
            Assert.AreEqual(3f, SpaceshipMath.StepToward(0f, 10f, 3f));
            Assert.AreEqual(10f, SpaceshipMath.StepToward(9f, 10f, 3f), "남은 거리가 한 걸음보다 짧으면 목표에 딱 선다");
            Assert.AreEqual(-3f, SpaceshipMath.StepToward(0f, -10f, 3f));
            Assert.AreEqual(10f, SpaceshipMath.StepToward(10f, 10f, 3f));
            Assert.AreEqual(0f, SpaceshipMath.StepToward(1f, 0f, 1f), "접힘(0) 쪽으로 정확히 도착");
        }

        [Test]
        public void TheThrustInput_CountsAsThrustOnlyAboveATinyThreshold()
        {
            var input = new ShipInput();
            Assert.IsFalse(input.HasThrust, "아무 입력도 없다");
            input.Thrust = new Vector3(0f, 0f, 1f);
            Assert.IsTrue(input.HasThrust, "W");
            input.Thrust = new Vector3(0f, -1f, 0f);
            Assert.IsTrue(input.HasThrust, "Ctrl");
            input.Thrust = new Vector3(0.0005f, 0f, 0f);
            Assert.IsFalse(input.HasThrust, "아주 작은 값은 입력이 아니다");
        }

        [Test]
        public void TheToggleInputs_AreIndependentOneShotSwitches_AndNeverCountAsThrust()
        {
            // 9차 6단계: ShipInput.ToggleAltitudeHold (C 키, 이번 스텝에 눌림) 는 ToggleAssist (X) · ToggleLevel (H) 와 같은 한 번짜리 스위치다
            var input = new ShipInput();
            Assert.IsFalse(input.ToggleAssist);
            Assert.IsFalse(input.ToggleLevel);
            Assert.IsFalse(input.ToggleAltitudeHold, "아무 입력도 없으면 고도 유지 토글도 눌리지 않았다");

            input.ToggleAltitudeHold = true;
            Assert.IsTrue(input.ToggleAltitudeHold);
            Assert.IsFalse(input.ToggleAssist, "감속 보조(X) 토글과 따로다");
            Assert.IsFalse(input.ToggleLevel, "수평 보정(H) 토글과 따로다");
            Assert.IsFalse(input.HasThrust, "토글은 추력이 아니다 (추력이 없는 축을 감속 보조가 멈추는 규칙에 끼어들지 않는다)");

            input = new ShipInput { ToggleAssist = true, ToggleLevel = true };
            Assert.IsFalse(input.ToggleAltitudeHold, "X · H 토글이 C 토글을 대신 켜지 않는다");
            input.ToggleAltitudeHold = true;
            Assert.IsTrue(input.ToggleAssist && input.ToggleLevel && input.ToggleAltitudeHold, "세 토글은 한 입력에 함께 있을 수 있다");
            Assert.IsFalse(input.HasThrust);
        }

        // ── 착륙 판정 ───────────────────────────────────────────

        [Test]
        public void Evaluate_PassesExactlyAtTheLimits_AndFailsJustBeyond()
        {
            var c = new SpaceshipConfig();   // 경사 25도 / 속도 10m/s
            Assert.AreEqual(LandingReadiness.Ready, SpaceshipMath.Evaluate(0f, 0f, c), "수평으로 정지");
            Assert.AreEqual(LandingReadiness.Ready, SpaceshipMath.Evaluate(25f, 0f, c), "경사 정확히 25도: 통과 (경계 포함)");
            Assert.AreEqual(LandingReadiness.TooTilted, SpaceshipMath.Evaluate(25.01f, 0f, c), "경사 25.01도: 튕긴다");
            Assert.AreEqual(LandingReadiness.Ready, SpaceshipMath.Evaluate(0f, 10f, c), "속도 정확히 10: 통과 (경계 포함)");
            Assert.AreEqual(LandingReadiness.TooFast, SpaceshipMath.Evaluate(0f, 10.01f, c), "속도 10.01: 튕긴다");
            Assert.AreEqual(LandingReadiness.Ready, SpaceshipMath.Evaluate(25f, 10f, c), "둘 다 정확히 경계: 통과");
            Assert.AreEqual(LandingReadiness.TiltedAndFast, SpaceshipMath.Evaluate(25.01f, 10.01f, c), "둘 다 경계 밖");
            Assert.AreEqual(LandingReadiness.TooTilted, SpaceshipMath.Evaluate(25.01f, 10f, c), "경사만 경계 밖 (속도는 경계)");
            Assert.AreEqual(LandingReadiness.TooFast, SpaceshipMath.Evaluate(25f, 10.01f, c), "속도만 경계 밖 (경사는 경계)");
            Assert.AreEqual(LandingReadiness.TooTilted, SpaceshipMath.Evaluate(90f, 5f, c), "옆으로 누운 채");
            Assert.AreEqual(LandingReadiness.TooFast, SpaceshipMath.Evaluate(10f, 300f, c), "빠르게 박는다");
            Assert.AreEqual(LandingReadiness.TiltedAndFast, SpaceshipMath.Evaluate(180f, 600f, c), "뒤집힌 채 빠르게");

            // 기준은 설정에서 온다
            var strict = new SpaceshipConfig { landingMaxTiltDeg = 10f, landingMaxSpeed = 3f };
            Assert.AreEqual(LandingReadiness.Ready, SpaceshipMath.Evaluate(10f, 3f, strict));
            Assert.AreEqual(LandingReadiness.TooTilted, SpaceshipMath.Evaluate(10.01f, 3f, strict));
            Assert.AreEqual(LandingReadiness.TooFast, SpaceshipMath.Evaluate(10f, 3.01f, strict));
            Assert.AreEqual(LandingReadiness.TooTilted, SpaceshipMath.Evaluate(20f, 0f, strict), "기본 설정이면 통과하던 20도가 엄격한 설정에서는 실패");
            Metric.Log("우주선 착륙 판정 경계: 경사 25 / 25.01도, 속도 10 / 10.01 m/s 에서 Ready -> TooTilted / TooFast (둘 다 넘으면 TiltedAndFast)");
        }

        [Test]
        public void Tilt_IsTheAngleBetweenTheShipUpAndTheSurfaceUp()
        {
            Assert.AreEqual(0f, SpaceshipMath.Tilt(Vector3.up, Vector3.up), 0.1f, "수평");
            Assert.AreEqual(90f, SpaceshipMath.Tilt(Vector3.forward, Vector3.up), 1e-3f, "옆으로 누움");
            Assert.AreEqual(180f, SpaceshipMath.Tilt(Vector3.down, Vector3.up), 1e-3f, "뒤집힘");

            // 어느 쪽으로 기울어도 같은 각도: 지표 위쪽에 수직인 축 둘레로 25도
            Vector3 surfaceUp = new Vector3(1f, 2f, -1f).normalized;
            Vector3 axis = Vector3.Cross(surfaceUp, Vector3.right).normalized;
            Assert.AreEqual(25f, SpaceshipMath.Tilt(Quaternion.AngleAxis(25f, axis) * surfaceUp, surfaceUp), 1e-3f, "기울어진 지표 위에서도 25도");
            Assert.AreEqual(25f, SpaceshipMath.Tilt(Quaternion.AngleAxis(-25f, axis) * surfaceUp, surfaceUp), 1e-3f, "반대로 기울어도 25도");

            // 벡터 길이와 무관 (acos 는 1 근처에서 float 한 칸이 0.02도 가량이라 0 근처는 0.1도 허용)
            Assert.AreEqual(0f, SpaceshipMath.Tilt(Vector3.up * 5f, Vector3.up * 0.2f), 0.1f);
        }

        // ── 착륙 다리 ───────────────────────────────────────────

        [Test]
        public void GearTarget_DeploysBelowTheDeployAltitude_RetractsAboveTheRetractAltitude_AndKeepsTheCurrentBetween()
        {
            var c = new SpaceshipConfig { gearDeployAltitude = 60f, gearRetractAltitude = 85f };

            // 펼치는 고도(60m) 아래: 어느 쪽이었든 펼친다
            Assert.AreEqual(1f, SpaceshipMath.GearTarget(0f, 0f, c));
            Assert.AreEqual(1f, SpaceshipMath.GearTarget(59.99f, 0f, c), "59.99m: 접혀 있어도 펼친다");
            Assert.AreEqual(1f, SpaceshipMath.GearTarget(59.99f, 1f, c));
            // 접는 고도(85m) 위: 어느 쪽이었든 접는다
            Assert.AreEqual(0f, SpaceshipMath.GearTarget(85.01f, 1f, c), "85.01m: 펼쳐져 있어도 접는다");
            Assert.AreEqual(0f, SpaceshipMath.GearTarget(85.01f, 0f, c));
            Assert.AreEqual(0f, SpaceshipMath.GearTarget(10000f, 1f, c));
            // 사이(경계 포함, 60 ~ 85m): 지금 쪽을 유지한다
            foreach (float altitude in new[] { 60f, 70f, 72.5f, 85f })
            {
                Assert.AreEqual(0f, SpaceshipMath.GearTarget(altitude, 0f, c), altitude + "m: 접혀 있으면 접힌 채");
                Assert.AreEqual(1f, SpaceshipMath.GearTarget(altitude, 1f, c), altitude + "m: 펼쳐져 있으면 펼친 채");
            }
            // 오가는 중이면 더 가까운 쪽 (절반 이상 펼쳐졌으면 펼침)
            Assert.AreEqual(1f, SpaceshipMath.GearTarget(70f, 0.5f, c));
            Assert.AreEqual(0f, SpaceshipMath.GearTarget(70f, 0.49f, c));

            // 하강 -> 상승을 0.5m 간격으로 훑는다: 상태가 바뀌는 곳은 내려갈 때 59.5m(펼침), 올라갈 때 85.5m(접음) 단 두 번
            float deploy = 0f;
            int flips = 0;
            float flipDown = float.NaN, flipUp = float.NaN;
            for (float altitude = 200f; altitude >= 0f; altitude -= 0.5f)
            {
                float next = SpaceshipMath.GearTarget(altitude, deploy, c);
                if (next != deploy)
                {
                    flips++;
                    flipDown = altitude;
                }
                deploy = next;
            }
            Assert.AreEqual(1, flips, "내려오는 동안 한 번만 펼친다");
            Assert.AreEqual(59.5f, flipDown);
            for (float altitude = 0f; altitude <= 200f; altitude += 0.5f)
            {
                float next = SpaceshipMath.GearTarget(altitude, deploy, c);
                if (next != deploy)
                {
                    flips++;
                    flipUp = altitude;
                }
                deploy = next;
            }
            Assert.AreEqual(2, flips, "올라가는 동안 한 번만 접는다");
            Assert.AreEqual(85.5f, flipUp);
            Assert.AreEqual(0f, deploy);

            // 사이 구간에서 위아래로 흔들려도 깜박이지 않는다 (펼친 채 / 접힌 채 각각)
            foreach (float start in new[] { 0f, 1f })
            {
                float state = start;
                for (int i = 0; i < 100; i++)
                {
                    float altitude = i % 2 == 0 ? 62f : 83f;
                    state = SpaceshipMath.GearTarget(altitude, state, c);
                    Assert.AreEqual(start, state, "62m <-> 83m 를 오가도 상태가 바뀌지 않는다");
                }
            }
            Metric.Log($"우주선 착륙 다리 히스테리시스: 0.5m 간격 하강 {flipDown}m 에서 펼침, 상승 {flipUp}m 에서 접음 (총 {flips}번), 62m <-> 83m 흔들기 200번 동안 변화 0");
        }

        // ── 감속 보조 ───────────────────────────────────────────

        [Test]
        public void ApplyAssist_DecaysTheAxesWithoutInput_NeverOvershootsZero_AndLeavesTheAxesWithInput()
        {
            const float accel = 60f, dt = 0.1f;   // 한 스텝에 6 씩
            var velocity = new Vector3(10f, -20f, 30f);

            // 입력이 없는 세 축 모두 0 쪽으로 6 만큼
            Vector3 v = SpaceshipMath.ApplyAssist(velocity, Vector3.zero, accel, dt);
            Assert.AreEqual(4f, v.x, 1e-4f);
            Assert.AreEqual(-14f, v.y, 1e-4f);
            Assert.AreEqual(24f, v.z, 1e-4f);

            // 0 을 넘어 반대로 가지 않는다 (남은 속도가 한 걸음보다 작으면 0 에 선다)
            v = SpaceshipMath.ApplyAssist(new Vector3(3f, -4f, 5.9f), Vector3.zero, accel, dt);
            Assert.AreEqual(0f, v.x);
            Assert.AreEqual(0f, v.y);
            Assert.AreEqual(0f, v.z);

            // 입력이 있는 축은 건드리지 않는다: 오른쪽(D) / 아래(Ctrl) / 뒤(S) 각각
            v = SpaceshipMath.ApplyAssist(velocity, new Vector3(1f, 0f, 0f), accel, dt);
            Assert.AreEqual(10f, v.x, "D: 좌우 축은 그대로");
            Assert.AreEqual(-14f, v.y, 1e-4f, "나머지 축은 줄어든다");
            Assert.AreEqual(24f, v.z, 1e-4f);
            v = SpaceshipMath.ApplyAssist(velocity, new Vector3(0f, -1f, 0f), accel, dt);
            Assert.AreEqual(-20f, v.y, "Ctrl: 상하 축은 그대로");
            Assert.AreEqual(4f, v.x, 1e-4f);
            Assert.AreEqual(24f, v.z, 1e-4f);
            v = SpaceshipMath.ApplyAssist(velocity, new Vector3(0f, 0f, -1f), accel, dt);
            Assert.AreEqual(30f, v.z, "S: 앞뒤 축은 그대로");
            Assert.AreEqual(4f, v.x, 1e-4f);
            Assert.AreEqual(-14f, v.y, 1e-4f);
            // 세 축 모두 입력(아날로그 값 포함)이면 아무것도 줄이지 않는다
            v = SpaceshipMath.ApplyAssist(velocity, new Vector3(-0.5f, 0.3f, 0.9f), accel, dt);
            Assert.AreEqual(velocity.x, v.x);
            Assert.AreEqual(velocity.y, v.y);
            Assert.AreEqual(velocity.z, v.z);

            // 시간이 0 이면 변화 없음
            v = SpaceshipMath.ApplyAssist(velocity, Vector3.zero, accel, 0f);
            Assert.AreEqual(velocity.x, v.x);
            Assert.AreEqual(velocity.y, v.y);
            Assert.AreEqual(velocity.z, v.z);

            // 반복 적용: 크기는 줄기만 하고 부호는 바뀌지 않으며 끝내 0 이 된다 (1/60초 스텝, 한 걸음 1.0)
            var w = new Vector3(37.5f, -12.25f, 0.4f);
            for (int i = 0; i < 100; i++)
            {
                Vector3 next = SpaceshipMath.ApplyAssist(w, Vector3.zero, accel, 1f / 60f);
                Assert.LessOrEqual(Mathf.Abs(next.x), Mathf.Abs(w.x));
                Assert.LessOrEqual(Mathf.Abs(next.y), Mathf.Abs(w.y));
                Assert.LessOrEqual(Mathf.Abs(next.z), Mathf.Abs(w.z));
                Assert.GreaterOrEqual(next.x * w.x, 0f, "x 부호가 바뀌지 않는다");
                Assert.GreaterOrEqual(next.y * w.y, 0f, "y 부호가 바뀌지 않는다");
                Assert.GreaterOrEqual(next.z * w.z, 0f, "z 부호가 바뀌지 않는다");
                w = next;
            }
            Assert.AreEqual(0f, w.x);
            Assert.AreEqual(0f, w.y);
            Assert.AreEqual(0f, w.z);
        }

        [Test]
        public void ApplyAssist_BeatsGravity_SoAShipWithoutInputHoversAtRest()
        {
            // 천체 근처에서는 매 스텝 중력이 속도를 22 x dt 만큼 아래로 더한다. 감속 보조(기본 60)가 그보다 크게 줄이므로, 정지한 우주선은 입력이 없으면 제자리에 뜬 채 그대로다.
            var c = new SpaceshipConfig();
            const float gravity = 22f;
            foreach (float dt in new[] { 1f / 120f, 1f / 60f, 1f / 30f, 0.1f })
            {
                Vector3 velocity = Vector3.zero;
                for (int i = 0; i < 600; i++)
                {
                    velocity.y -= gravity * dt;
                    velocity = SpaceshipMath.ApplyAssist(velocity, Vector3.zero, c.assistAccel, dt);
                }
                Assert.AreEqual(0f, velocity.y, "dt " + dt + ": 중력을 더한 뒤 감속 보조를 적용하면 매 스텝 정확히 0 으로 돌아온다");

                // 대조군: 감속 보조가 중력보다 약하면(절반) 버티지 못하고 점점 떨어진다
                Vector3 falling = Vector3.zero;
                for (int i = 0; i < 600; i++)
                {
                    falling.y -= gravity * dt;
                    falling = SpaceshipMath.ApplyAssist(falling, Vector3.zero, gravity * 0.5f, dt);
                }
                Assert.Less(falling.y, -1f, "dt " + dt + ": 중력의 절반만 상쇄하면 떨어진다 (대조군)");
            }
        }

        // ── 속도 상한 ───────────────────────────────────────────

        [Test]
        public void LimitSpeed_ReducesAnOverspeedByDecelTimesDt_NeverBelowTheMax_AndKeepsTheDirection()
        {
            // 최고 속도 이하면 그대로
            var slow = new Vector3(30f, 40f, 0f);   // 속도 50
            Assert.AreEqual(slow, SpaceshipMath.LimitSpeed(slow, 50f, 120f, 0.1f), "속도 = 최고 속도: 그대로");
            Assert.AreEqual(slow, SpaceshipMath.LimitSpeed(slow, 60f, 120f, 0.1f), "속도 < 최고 속도: 그대로");

            // 넘으면 decel x dt 만큼 줄이고 방향은 그대로: 50 -> 40 으로 가는 중 한 걸음 6 -> 44
            Vector3 r = SpaceshipMath.LimitSpeed(slow, 40f, 60f, 0.1f);
            Assert.AreEqual(44f, r.magnitude, 1e-4f);
            Assert.AreEqual(0.6f, r.x / r.magnitude, 1e-5f, "방향 그대로: x 성분");
            Assert.AreEqual(0.8f, r.y / r.magnitude, 1e-5f, "방향 그대로: y 성분");
            Assert.AreEqual(0f, r.z);

            // 한 스텝에 최고 속도 아래로는 내리지 않는다: 넘은 양(1)보다 한 걸음(1000)이 훨씬 커도 49 에 선다
            r = SpaceshipMath.LimitSpeed(slow, 49f, 1000f, 1f);
            Assert.AreEqual(49f, r.magnitude, 1e-4f, "최고 속도에 딱 맞춘다");

            // 속도가 0 이면 그대로 (0 으로 나누지 않는다)
            Vector3 zero = SpaceshipMath.LimitSpeed(Vector3.zero, 0f, 120f, 0.1f);
            Assert.AreEqual(0f, zero.magnitude);
            Assert.IsFalse(float.IsNaN(zero.x) || float.IsNaN(zero.y) || float.IsNaN(zero.z));

            // 반복 적용: 300 -> 150 (근처 최고 속도)까지 줄다가 150 에서 멈춘다. 그 아래로 내려가지 않는다 (1/60초, 한 걸음 2)
            var w = new Vector3(0f, 0f, 300f);
            float lowest = float.MaxValue;
            for (int i = 0; i < 200; i++)
            {
                w = SpaceshipMath.LimitSpeed(w, 150f, 120f, 1f / 60f);
                lowest = Mathf.Min(lowest, w.magnitude);
            }
            Assert.GreaterOrEqual(lowest, 150f - 1e-3f, "최고 속도 아래로 내려가지 않는다");
            Assert.AreEqual(150f, w.magnitude, 1e-3f, "최고 속도에서 멈춘다");
            Assert.AreEqual(0f, w.x);
            Assert.AreEqual(0f, w.y);
            Metric.Log($"우주선 속도 상한: 50 -> 한 걸음 6 감속 {SpaceshipMath.LimitSpeed(slow, 40f, 60f, 0.1f).magnitude:F4}, 넘은 양보다 큰 걸음은 최고 속도 49 에 딱 맞춤, 300 -> 200스텝 뒤 {w.magnitude:F4} (최저 {lowest:F4})");
        }

        [Test]
        public void LimitSpeed_WithTheSpeedBeforeTheStep_NeverLetsThrustPassTheCap_AndNeverSpeedsUpAnOverspeed()
        {
            // 3차 2단계에서 발견한 결함: 부스트 추력 가속(140) 이 초과 속도 감속(120) 보다 크면 감속만으로는 상한을 못 지켜 최고 속도가 계속 늘었다.
            // 이번 스텝을 시작할 때 상한 이하였으면 추력을 더해도 상한을 넘지 못해야 한다.
            const float cap = 450f;
            const float dt = 1f / 60f;
            var v = new Vector3(0f, 0f, 440f);
            float peak = 0f;
            for (int i = 0; i < 600; i++)
            {
                float before = v.magnitude;
                v += new Vector3(0f, 0f, 140f * dt);   // 부스트 추력 (감속 120 보다 크다)
                v = SpaceshipMath.LimitSpeed(v, before, cap, 120f, dt);
                peak = Mathf.Max(peak, v.magnitude);
            }
            Assert.AreEqual(cap, v.magnitude, 1e-3f, "상한에서 멈춘다 (10초 추력해도)");
            Assert.LessOrEqual(peak, cap + 1e-3f, "한 번도 상한을 넘지 않는다");

            // 이미 넘어 있으면(부스트를 껐다) 추력이 있어도 빨라지지 않고, 한 스텝에 decel x dt 만큼만 줄며, 상한 아래로 내려가지 않는다
            v = new Vector3(0f, 0f, 450f);
            Vector3 r = SpaceshipMath.LimitSpeed(v + new Vector3(0f, 0f, 70f * dt), 450f, 150f, 120f, dt);
            Assert.AreEqual(450f - 120f * dt, r.magnitude, 1e-3f, "추력 70 을 더해도 속도 450 에서 감속 120 만큼만 준다");
            r = SpaceshipMath.LimitSpeed(new Vector3(0f, 0f, 151f), 151f, 150f, 120f, dt);
            Assert.AreEqual(150f, r.magnitude, 1e-3f, "넘은 양(1)보다 한 걸음(2)이 크면 상한에 딱 맞춘다");

            // 뒤로 추력해 줄어드는 속도는 건드리지 않는다
            r = SpaceshipMath.LimitSpeed(new Vector3(0f, 0f, 400f), 450f, 150f, 120f, dt);
            Assert.AreEqual(400f, r.magnitude, 1e-4f, "이미 허용치(448) 아래: 그대로");

            // 4개 인자 버전은 '시작 속도 = 지금 속도' 인 같은 규칙이다
            var w = new Vector3(0f, 0f, 300f);
            Assert.AreEqual(SpaceshipMath.LimitSpeed(w, 300f, 150f, 120f, dt), SpaceshipMath.LimitSpeed(w, 150f, 120f, dt));
            Metric.Log($"우주선 속도 상한(시작 속도 기준): 부스트 추력 가속 140 > 초과 속도 감속 120 에서도 10초 동안 최고 {peak:F4} m/s 로 상한 {cap} 를 넘지 않는다");
        }

        // ── 수평 자동 보정 ──────────────────────────────────────

        [Test]
        public void LevelRollDelta_IsZeroWhenLevel_TheRollWhenRolled_AndClampedByMaxDegrees()
        {
            Vector3 forward = Vector3.forward, up = Vector3.up;
            Assert.AreEqual(0f, SpaceshipMath.LevelRollDelta(forward, up, Vector3.up, 90f), 1e-4f, "수평이면 돌릴 것이 없다");

            // 앞쪽 축 둘레로 30도 굴러 있다: 크기 30, 그 각도만큼 앞쪽 축 둘레로 돌리면 수평이 된다
            Vector3 rolledUp = Quaternion.AngleAxis(30f, forward) * up;
            float delta = SpaceshipMath.LevelRollDelta(forward, rolledUp, Vector3.up, 90f);
            Assert.AreEqual(30f, Mathf.Abs(delta), 1e-3f, "롤 30도");
            Assert.AreEqual(0f, Vector3.Angle(Quaternion.AngleAxis(delta, forward) * rolledUp, Vector3.up), 0.1f, "돌리고 나면 지표 위쪽을 향한다 (acos 는 1 근처에서 float 한 칸이 0.02도 가량이라 0 근처는 0.1도 허용)");

            // 반대쪽으로 굴러 있으면 부호가 반대다
            float opposite = SpaceshipMath.LevelRollDelta(forward, Quaternion.AngleAxis(-30f, forward) * up, Vector3.up, 90f);
            Assert.AreEqual(30f, Mathf.Abs(opposite), 1e-3f);
            Assert.Less(delta * opposite, 0f, "부호는 반대");

            // maxDegrees 로 자른다: 롤 30도를 한 스텝에 10도까지만 (방향은 그대로)
            float clamped = SpaceshipMath.LevelRollDelta(forward, rolledUp, Vector3.up, 10f);
            Assert.AreEqual(10f, Mathf.Abs(clamped), 1e-4f);
            Assert.AreEqual(Mathf.Sign(delta), Mathf.Sign(clamped), "자르기 전과 같은 방향");
            // 한도 안이면 자르지 않는다
            Assert.AreEqual(delta, SpaceshipMath.LevelRollDelta(forward, rolledUp, Vector3.up, 30.5f), 1e-4f);

            // 앞쪽 벡터의 길이는 상관없다
            Assert.AreEqual(delta, SpaceshipMath.LevelRollDelta(forward * 7f, rolledUp, Vector3.up, 90f), 1e-4f);
            Metric.Log($"수평 보정 롤: 굴러 있는 각도 30도 -> {delta:F4}도 (반대쪽 {opposite:F4}도), 한 스텝 한도 10도에서 {clamped:F4}도");
        }

        [Test]
        public void LevelRollDelta_OnlyLooksAtTheRollAroundTheForwardAxis()
        {
            // 기수를 40도 든 채: 롤이 없으면 0, 롤 25도면 25도
            Quaternion pitchUp = Quaternion.AngleAxis(-40f, Vector3.right);   // 기수가 +Y 쪽으로
            Vector3 forward = pitchUp * Vector3.forward, up = pitchUp * Vector3.up;
            Assert.Greater(Vector3.Dot(forward, Vector3.up), 0.6f, "구성: 기수가 위를 향한다");
            Assert.AreEqual(0f, SpaceshipMath.LevelRollDelta(forward, up, Vector3.up, 90f), 0.1f, "기수를 들었어도 롤이 없으면 0");
            Vector3 rolled = Quaternion.AngleAxis(25f, forward) * up;
            float delta = SpaceshipMath.LevelRollDelta(forward, rolled, Vector3.up, 90f);
            Assert.AreEqual(25f, Mathf.Abs(delta), 1e-3f, "기수를 든 채 롤 25도");
            Assert.AreEqual(0f, Vector3.Angle(Quaternion.AngleAxis(delta, forward) * rolled, up), 0.1f, "돌리고 나면 롤 없는 자세로 돌아온다");

            // 지표 위쪽이 기수 방향으로 기울어진 것(앞으로 이동해 지표가 휘어진 경우)은 롤이 아니다
            Vector3 tiltedSurfaceUp = Quaternion.AngleAxis(20f, Vector3.forward) * Vector3.up;   // 기수(+X)와 같은 평면(XY) 안에서 기수 반대쪽(-X)으로 20도 기운 지표 위쪽 (기수 방향 성분만 있어 롤이 아니라 피치다. 기수 쪽으로 기울여도 결과는 같다)
            Assert.AreEqual(0f, SpaceshipMath.LevelRollDelta(Vector3.right, Vector3.up, tiltedSurfaceUp, 90f), 0.1f, "기수 방향 기울기는 롤이 아니다");

            // 기수가 지표 위쪽(아래쪽)에 거의 나란하면 롤 기준이 없어 0: 정확히 위 / 정확히 아래 / 2도 안
            Assert.AreEqual(0f, SpaceshipMath.LevelRollDelta(Vector3.up, Vector3.back, Vector3.up, 90f), "기수 정확히 위");
            Assert.AreEqual(0f, SpaceshipMath.LevelRollDelta(Vector3.down, Vector3.forward, Vector3.up, 90f), "기수 정확히 아래");
            Vector3 almostUp = Quaternion.AngleAxis(2f, Vector3.right) * Vector3.up;
            Assert.AreEqual(0f, SpaceshipMath.LevelRollDelta(almostUp, Vector3.right, Vector3.up, 180f), "기수가 위에서 2도: 기준이 없다");
            // 5도 벗어나면 기준이 생긴다: 우주선 위쪽이 옆(오른쪽)을 향한 채이므로 지표 쪽으로 90도 굴러야 한다
            Vector3 nearlyUp = Quaternion.AngleAxis(5f, Vector3.right) * Vector3.up;
            Assert.AreEqual(90f, Mathf.Abs(SpaceshipMath.LevelRollDelta(nearlyUp, Vector3.right, Vector3.up, 180f)), 1e-2f, "기수가 위에서 5도: 기준이 있다");
        }
    }
}
