using System;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 9차 6단계 우주선 비행 조정: 고도 자동 유지 옵션(기본 꺼짐)과 우주선 중력 70%.
    /// 이 클래스는 설정의 처음 상태 그대로(꺼짐) 시작한다. 켜진 비행의 수치(고도 유지 · 접지 · 충돌)는 SpaceshipPlayTests 가 옵션을 켜고 확인한다.
    /// 수치는 해석식에서 낸다: 우주선 중력 = 천체 중력 22 x gravityScale 0.7 = 15.4 m/s^2, 한 스텝 dt 마다 속도에 15.4 x dt 가 더해진다.
    /// </summary>
    public class Phase9ShipFlightPlayTests
    {
        const float Dt = 1f / 60f;
        TestWorld world;

        [SetUp]
        public void SetUp() => NewWorld(null);

        [TearDown]
        public void TearDown() => world?.Dispose();

        void NewWorld(Action<GameConfig> configure)
        {
            world?.Dispose();
            world = configure == null ? TestWorld.Create(asteroids: true) : TestWorld.Create(configure, asteroids: true);
            world.Planet.RotationSpeedDeg = 0f;   // 자전 없음: 속도 · 고도 수치를 해석식과 직접 견준다
        }

        SpaceshipSystem Ships => world.Gm.Ships;
        SpaceshipConfig Cfg => world.Config.spaceship;

        Spaceship BuildShip(out LaunchPad pad, out PlayerController player, float lon = 30f, float lat = 20f)
        {
            pad = world.SpawnLaunchPad(TestWorld.Dir(lon, lat));
            player = world.SpawnPlayer(TestWorld.Dir(lon + 0.4f, lat));
            TestWorld.Fund(world.Gm.Wallet, 1085, 1628);
            Assert.IsTrue(Ships.UseShipyard(pad, player), "건조소에서 E");
            return Ships.Ship;
        }

        void Run(Spaceship ship, float seconds, ShipInput input)
        {
            int steps = Mathf.RoundToInt(seconds / Dt);
            for (int i = 0; i < steps; i++)
            {
                world.StepFrame(Dt);
                ship.Step(Dt, input);
            }
        }

        static DVec3 Above(CelestialBody body, Vector3 direction, float altitude) => body.CenterExact + DVec3.From(direction.normalized) * (double)(body.Radius + altitude);
        static Quaternion Upright(Vector3 up) => SphereMath.SurfaceRotation(up, Vector3.forward);

        static void AssistOff(Spaceship ship)
        {
            if (ship.AssistOn) ship.Step(1e-4f, new ShipInput { ToggleAssist = true });
            Assert.IsFalse(ship.AssistOn);
        }

        static void HoldOn(Spaceship ship)
        {
            if (!ship.AltitudeHoldOn) ship.Step(1e-4f, new ShipInput { ToggleAltitudeHold = true });
            Assert.IsTrue(ship.AltitudeHoldOn);
        }

        // ── 중력 70% ───────────────────────────────────────────

        [Test]
        public void AFreeFall_AcceleratesAtSeventyPercentOfTheBodyGravity_NotAtTheFullOne()
        {
            Spaceship ship = BuildShip(out _, out _);
            Assert.IsFalse(ship.AltitudeHoldOn, "시험의 전제: 고도 자동 유지는 기본이 꺼짐");
            ship.BeginFlight(Above(world.Planet, Vector3.up, 400f), Vector3.zero, Upright(Vector3.up));
            AssistOff(ship);
            float body = world.Planet.Gravity, g = SpaceshipMath.ShipGravity(body, Cfg);
            Assert.AreEqual(22f, body, "시험의 전제: 행성 중력 22"); Assert.AreEqual(15.4f, g, 1e-4f);

            Run(ship, 1f, default);
            Assert.AreEqual(15.4f, ship.RelativeSpeed, .05f, "1초 뒤 낙하 속도 = 15.4 (22 가 아니다)");
            float v1 = ship.RelativeSpeed;
            Run(ship, 1f, default);
            Assert.AreEqual(15.4f, ship.RelativeSpeed - v1, .05f, "다음 1초에도 같은 가속 (중력은 고도와 무관한 상수)");
            Assert.AreEqual(400f - 31.06f, ship.Altitude, .6f, "2초 낙하 거리: 연속식 g t^2 / 2 = 30.8m, 스텝 합(g dt^2 n(n+1)/2, n = 120)은 31.06m");
            Assert.Less(ship.RelativeSpeed, body * 2f * .8f, "천체 중력 그대로(22)였다면 2초에 44 m/s");
            Metric.Log($"[P9S6GRAVITY] 감속 보조 끔 자유 낙하: 1초 {v1:F3} m/s, 2초 {ship.RelativeSpeed:F3} m/s, 고도 {ship.Altitude:F2}m (기대 15.4 / 30.8)");
        }

        [Test]
        public void TheGravityScaleIsTheConfigValue_OneRestoresTheFullGravity_ZeroMeansNoFall()
        {
            foreach ((float scale, float expected) in new[] { (1f, 22f), (0f, 0f), (.5f, 11f) })
            {
                NewWorld(c => c.spaceship.gravityScale = scale);
                Spaceship ship = BuildShip(out _, out _);
                ship.BeginFlight(Above(world.Planet, Vector3.up, 400f), Vector3.zero, Upright(Vector3.up));
                AssistOff(ship);
                Run(ship, 1f, default);
                Assert.AreEqual(expected, ship.RelativeSpeed, .05f, "gravityScale " + scale + ": 1초 낙하 속도");
                Assert.AreEqual(22f, world.Planet.Gravity, "천체의 중력 값은 배율과 무관하게 그대로다 (플레이어 · 파편은 이 값을 그대로 읽는다)");
            }
        }

        [Test]
        public void AFreeFallToTheGround_HitsAtTheScaledGravitySpeed_AndTheImpactDamageFormulaIsUnchanged()
        {
            // 옵션이 꺼진(새 기본) 비행의 접지: 40m 에서 가만히 떨어지면 닿는 속도 = sqrt(2 g h) = sqrt(2 x 15.4 x 40) = 35.1 m/s (천체 중력 22 였다면 41.9).
            // 충돌 피해 식(접근 속도 10m/s 초과분 x 2)은 중력과 무관하게 그대로다. 착륙을 요청하지 않았으니 튕긴다.
            Spaceship ship = BuildShip(out _, out _);
            ship.BeginFlight(Above(world.Planet, Vector3.up, 40f), Vector3.zero, Upright(Vector3.up));
            if (ship.AssistOn || ship.LevelOn) ship.Step(1e-4f, new ShipInput { ToggleAssist = ship.AssistOn, ToggleLevel = ship.LevelOn });
            Assert.IsFalse(ship.AltitudeHoldOn);
            for (int i = 0; i < 60 * 6 && ship.BounceCount == 0; i++) { world.StepFrame(Dt); ship.Step(Dt, default); }
            Assert.AreEqual(1, ship.BounceCount, "닿으면 튕긴다");
            Assert.AreEqual(Mathf.Sqrt(2f * 15.4f * 40f), ship.LastImpactSpeed, 2f, "닿는 속도: 스케일된 중력 (35.1), 천체 중력 그대로면 41.9");
            Assert.Less(ship.LastImpactSpeed, Mathf.Sqrt(2f * 22f * 40f) - 3f);
            float expected = Mathf.Max(0f, ship.LastImpactSpeed - Cfg.impactSafeSpeed) * Cfg.impactDamagePerSpeed;
            Assert.AreEqual(expected, Cfg.maxHitPoints - ship.HitPoints, .05f, "피해 = (접근 속도 - 10) x 2: 식은 그대로");
            Assert.Greater(expected, 40f, "시험의 전제: 의미 있는 피해");
        }

        // ── 고도 자동 유지 옵션 (기본 꺼짐) ─────────────────────

        [Test]
        public void TurningTheOptionOnInFlight_HoldsTheAltitudeItHadAtThatMoment_AndTurningItOffLetsTheShipFall()
        {
            // 가장 흔한 사용 흐름: 날다가 C. 켜는 순간의 고도가 목표가 된다 (제어기가 일하지 않는 동안 heldAltitude 가 현재 고도를 따라간다).
            // 감속 보조가 중력을 지워 주면 켜졌는지 알 수 없으니 감속 보조를 같은 스텝에 끈다 - 붙들고 있으면 가만히 있고, 놓으면 15.4m/s^2 로 떨어진다.
            Spaceship ship = BuildShip(out _, out _);
            ship.BeginFlight(Above(world.Planet, Vector3.up, 300f), Vector3.zero, Upright(Vector3.up));
            Run(ship, 1f, new ShipInput { Thrust = new Vector3(0f, 1f, 0f) });   // R: 올라간다 (옵션 꺼짐)
            Run(ship, 2f, default);                                               // 놓으면 감속 보조가 멈춰 세운다
            Assert.Less(ship.RelativeSpeed, .5f, "시험의 전제: 멈췄다");
            float at = ship.Altitude;
            Assert.Greater(at, 320f, "시험의 전제: 올라갔다");
            Assert.IsFalse(ship.AltitudeHoldOn);

            ship.Step(1e-4f, new ShipInput { ToggleAssist = true, ToggleAltitudeHold = true });   // 같은 스텝에 감속 보조 끔 + 고도 유지 켬
            Assert.IsFalse(ship.AssistOn); Assert.IsTrue(ship.AltitudeHoldOn);
            Run(ship, 3f, default);
            Assert.IsTrue(ship.IsAltitudeHolding, "제어기가 일한다");
            Assert.AreEqual(at, ship.Altitude, .5f, "켠 순간의 고도를 3초 동안 붙든다 (중력을 더하지 않는다)");

            ship.Step(1e-4f, new ShipInput { ToggleAltitudeHold = true });
            Assert.IsFalse(ship.AltitudeHoldOn);
            Run(ship, 1f, default);
            Assert.IsFalse(ship.IsAltitudeHolding);
            Assert.Less(ship.Altitude, at - 5f, "끄면 감속 보조도 꺼져 있어 중력(15.4)으로 떨어진다: 1초에 약 7.7m");
        }

        [Test]
        public void WithTheOptionOff_TheAssistHoversTheShipAtRest_AndTheHoldControllerIsNotWorking()
        {
            Spaceship ship = BuildShip(out _, out _);
            ship.BeginFlight(Above(world.Planet, Vector3.up, 300f), Vector3.zero, Upright(Vector3.up));
            Assert.IsFalse(ship.AltitudeHoldOn); Assert.IsTrue(ship.AssistOn, "시험의 전제: 감속 보조는 기본 켬");
            Run(ship, 3f, default);
            Assert.IsFalse(ship.IsAltitudeHolding, "옵션이 꺼져 있으면 고도 유지 제어기는 일하지 않는다");
            Assert.AreEqual(300f, ship.Altitude, 1f, "감속 보조(60)가 중력(15.4)을 매 스텝 지워 제자리에 뜬다 (7차와 같다)");
            Assert.Less(ship.RelativeSpeed, .5f);
        }

        [Test]
        public void WithTheOptionOff_ANoseUpForwardThrustClimbsAlongTheNose_WithItOnTheShipDoesNotClimb()
        {
            // 7차의 비행 감각: 기수를 들고 W 를 누르면 기수 방향으로 올라간다. 고도 유지 중에는 추력의 반경 성분이 버려져 구면을 따라 간다.
            float Climb(bool hold)
            {
                NewWorld(null);
                Spaceship ship = BuildShip(out _, out _);
                Vector3 up = Vector3.up;
                Quaternion noseUp = Upright(up) * Quaternion.AngleAxis(-30f, Vector3.right);   // 로컬 X 의 + 회전은 기수를 내린다
                ship.BeginFlight(Above(world.Planet, up, 300f), Vector3.zero, noseUp);
                if (hold) HoldOn(ship);
                float start = ship.Altitude;
                Run(ship, 1f, new ShipInput { Thrust = new Vector3(0f, 0f, 1f) });
                return ship.Altitude - start;
            }
            float off = Climb(false), on = Climb(true);
            Metric.Log($"[P9S6FEEL] 기수 30도 위 + W 1초 고도 변화: 꺼짐 {off:F2}m / 켬 {on:F2}m");
            Assert.Greater(off, 8f, "꺼짐: 기수를 따라 올라간다");
            Assert.Less(Mathf.Abs(on), 1f, "켬: 추력의 반경 성분이 버려져 고도가 거의 그대로다");
        }

        [Test]
        public void TheToggleInput_FlipsTheOption_OncePerPress_AndLandingAndAutoLandingNeverChangeIt()
        {
            Spaceship ship = BuildShip(out _, out _);
            Assert.IsFalse(ship.AltitudeHoldOn);
            ship.Step(Dt, new ShipInput { ToggleAltitudeHold = true });
            Assert.IsTrue(ship.AltitudeHoldOn, "착륙해 있어도 토글이 먹는다 (감속 보조 · 수평 보정 토글과 같은 자리)");
            ship.Step(Dt, default);
            Assert.IsTrue(ship.AltitudeHoldOn, "눌린 스텝에만 바뀐다");
            ship.Step(Dt, new ShipInput { ToggleAltitudeHold = true });
            Assert.IsFalse(ship.AltitudeHoldOn);

            // 켠 채로 이륙 · 자동 착륙 · 접지를 겪어도 옵션은 그대로다
            ship.SetAltitudeHold(true);
            ship.BeginFlight(Above(world.Planet, Vector3.up, 40f), Vector3.zero, Upright(Vector3.up));
            ship.Step(Dt, new ShipInput { LandingPressed = true });
            for (int i = 0; i < 60 * 30 && !ship.IsLanded; i++) { world.StepFrame(Dt); ship.Step(Dt, default); }
            Assert.IsTrue(ship.IsLanded, "자동 착륙으로 앉았다");
            Assert.IsTrue(ship.AltitudeHoldOn, "착륙해도 옵션은 켜진 채");
            ship.SetAltitudeHold(false);
            ship.BeginFlight(Above(world.Planet, Vector3.up, 40f), Vector3.zero, Upright(Vector3.up));
            ship.Step(Dt, new ShipInput { LandingPressed = true });
            for (int i = 0; i < 60 * 30 && !ship.IsLanded; i++) { world.StepFrame(Dt); ship.Step(Dt, default); }
            Assert.IsTrue(ship.IsLanded, "옵션이 꺼져 있어도 자동 착륙은 그대로 된다");
            Assert.IsFalse(ship.AltitudeHoldOn);
        }

        [Test]
        public void TheOption_IsTheSameValueTheSettingsMenuAndTheKeyChange()
        {
            Spaceship ship = BuildShip(out _, out _);
            FlightPreferences flight = world.Gm.Settings.Flight;
            Assert.IsNotNull(flight); Assert.IsFalse(flight.AltitudeHold); Assert.IsFalse(ship.AltitudeHoldOn);
            flight.SetAltitudeHold(true);
            Assert.IsTrue(ship.AltitudeHoldOn, "설정에서 켜면 우주선이 바로 본다");
            ship.Step(Dt, new ShipInput { ToggleAltitudeHold = true });
            Assert.IsFalse(flight.AltitudeHold, "키로 끄면 설정의 값도 꺼진다 (한 값이다)");
        }

        // ── 이륙 (Space) ───────────────────────────────────────

        [Test]
        public void SpaceTakeoff_WithTheOptionOff_StillLiftsToTheTakeoffHeight_ThenHoversWithTheAssist_WithoutBouncing()
        {
            Spaceship ship = BuildShip(out _, out _);
            Assert.IsFalse(ship.AltitudeHoldOn);
            float deck = Cfg.shipyardDeckHeight;
            ship.Step(Dt, new ShipInput { LandingPressed = true });
            Assert.IsFalse(ship.IsLanded, "이륙했다");
            Run(ship, 4f, default);
            Assert.AreEqual(deck + Cfg.takeoffHeight, ship.Altitude, .2f, "이륙 높이(5m)까지 올라간다 - 옵션이 꺼져 있어도 Space 이륙은 그대로");
            Assert.IsFalse(ship.IsAltitudeHolding, "상승이 끝나면 일반 비행으로 돌아간다 (옵션이 꺼져 있다)");
            Assert.AreEqual(0, ship.BounceCount, "갑판으로 되밀려 튕기지 않는다");
            Assert.Less(ship.RelativeSpeed, .5f, "감속 보조가 그 높이에서 멈춰 세운다");
        }

        [Test]
        public void SpaceTakeoff_WithTheAssistAlsoOff_ReachesTheTakeoffHeightBeforeAnyFall()
        {
            Spaceship ship = BuildShip(out _, out _);
            AssistOff(ship);
            float deck = Cfg.shipyardDeckHeight;
            ship.Step(Dt, new ShipInput { LandingPressed = true });
            int steps = 0;
            for (; steps < 60 * 6; steps++)
            {
                world.StepFrame(Dt); ship.Step(Dt, default);
                if (!ship.IsAltitudeHolding) break;   // 이륙 상승이 끝난 첫 스텝
            }
            Assert.Less(steps, 60 * 6, "이륙 상승이 끝났다");
            Assert.AreEqual(deck + Cfg.takeoffHeight, ship.Altitude, .2f, "상승이 끝난 순간의 고도 = 이륙 높이");
            Assert.AreEqual(0, ship.BounceCount, "상승 도중 튕기지 않는다");
            Metric.Log($"[P9S6TAKEOFF] 감속 보조 끔 이륙: {steps} 스텝({steps * Dt:F2}초) 만에 고도 {ship.Altitude:F2}m (이륙 높이 {deck + Cfg.takeoffHeight:F2}m)");
        }

        [Test]
        public void SpaceTakeoff_FromAnOrbitingAsteroid_EndsTheClimbOnTheControllersOwnAltitude_WhicheverWayThePadFaces()
        {
            // 소행성은 공전해서 프레임마다 중심이 움직인다(낮은 궤도 44.5m/s = 프레임당 0.74m). 이륙 상승의 종료 판정을 이번 프레임의 천체 이동을 반영하지 않은 낡은 고도로 하면,
            // 패드 위쪽이 공전 방향과 이루는 각에 따라 상승이 끝나지 않아(옵션이 꺼져 있는데 계속 붙든다) 감속 보조를 꺼도 떨어지지 않거나, 반대쪽에서는 일찍 끝난다 (독립 검토가 찾은 결함).
            foreach (Vector3 up in new[] { Vector3.up, Vector3.down, Vector3.forward, Vector3.back, Vector3.right, Vector3.left })
            {
                NewWorld(null);
                Spaceship ship = BuildShip(out _, out PlayerController player);
                Asteroid l1 = world.AsteroidNamed("L1");
                LaunchPad pad = world.SpawnLaunchPad(l1, up);
                Assert.IsTrue(Ships.UseShipyard(pad, player), "소행성 건조소로 호출: 패드 위쪽 " + up);
                Assert.IsTrue(ship.IsLanded); Assert.AreSame(l1, ship.LandedBody);
                Assert.IsFalse(ship.AltitudeHoldOn);
                AssistOff(ship);
                ship.Step(Dt, new ShipInput { LandingPressed = true });
                int steps = 0;
                for (; steps < 60 * 6; steps++)
                {
                    world.StepFrame(Dt); ship.Step(Dt, default);
                    if (!ship.IsAltitudeHolding) break;
                }
                Assert.Less(steps, 60 * 6, "이륙 상승이 끝났다 (패드 위쪽 " + up + ")");
                Assert.AreEqual(Cfg.shipyardDeckHeight + Cfg.takeoffHeight, ship.Altitude, .4f, "끝난 고도 = 이륙 높이 (패드 위쪽 " + up + ")");
                Assert.AreEqual(0, ship.BounceCount);
                float altitude = ship.Altitude;
                Run(ship, 1f, default);   // 옵션이 꺼져 있고 감속 보조도 껐으니 이제 중력으로 떨어진다 (붙들고 있으면 고도가 그대로다)
                Assert.Less(ship.Altitude, altitude - 3f, "끝난 뒤에는 정말 일반 비행이다: 패드 위쪽 " + up + " 에서 1초에 약 7.7m 떨어진다");
            }
        }

        [Test]
        public void SpaceTakeoff_WithTheOptionOn_IsUnchanged_TheShipKeepsHoldingTheTakeoffHeight()
        {
            Spaceship ship = BuildShip(out _, out _);
            HoldOn(ship);
            ship.Step(Dt, new ShipInput { LandingPressed = true });
            Run(ship, 4f, default);
            Assert.AreEqual(Cfg.shipyardDeckHeight + Cfg.takeoffHeight, ship.Altitude, .2f);
            Assert.IsTrue(ship.IsAltitudeHolding, "옵션이 켜져 있으면 그 높이를 계속 붙든다 (8차와 같다)");
            Assert.AreEqual(0, ship.BounceCount);
        }

        [Test]
        public void PressingTheVerticalThrustKeys_EndsTheTakeoffClimb_AndTheShipFliesByHand()
        {
            Spaceship ship = BuildShip(out _, out _);
            ship.Step(Dt, new ShipInput { LandingPressed = true });
            Run(ship, .3f, default);
            Assert.IsTrue(ship.IsAltitudeHolding, "시험의 전제: 이륙 상승 중");
            Run(ship, 1f, new ShipInput { Thrust = new Vector3(0f, 1f, 0f) });   // R
            Assert.IsFalse(ship.IsAltitudeHolding, "R/F 를 누르면 제어기가 손을 뗀다");
            Assert.Greater(ship.Altitude, Cfg.shipyardDeckHeight + Cfg.takeoffHeight + 3f, "손으로 올리면 이륙 높이를 넘어 올라간다");
            Run(ship, 1f, default);
            Assert.IsFalse(ship.IsAltitudeHolding, "놓은 뒤에도 이륙 상승은 다시 시작되지 않는다 (옵션이 꺼져 있다)");
        }
    }
}
