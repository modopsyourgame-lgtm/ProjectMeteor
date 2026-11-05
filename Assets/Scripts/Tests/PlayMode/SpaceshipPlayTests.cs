using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 우주선 (3차 2단계) 검증: 건조 · 호출 · 탑승 · 하차 / 조종 부호 · 중력 · 감속 보조 · 속도 상한 / 착륙 판정 경계(경사 25도 · 속도 10m/s) · 튕김 / 착륙 다리 / 공전하는 소행성 위 주차 / 세계 경계 / 건물 점유 / 카메라.
    /// 테스트에는 Update 가 안 도는 [Test] 가 많아 <c>world.StepFrame(dt)</c> 로 하늘(행성 자전 · 소행성 공전)을 움직이고 <c>ship.Step(dt, 입력)</c> 으로 우주선을 한 스텝씩 푼다 (입력은 GameInput 을 거치지 않고 ShipInput 을 직접 만든다).
    /// </summary>
    public class SpaceshipPlayTests
    {
        const float Dt = 1f / 60f;
        TestWorld world;

        [SetUp]
        public void SetUp()
        {
            // 9차 6단계: 고도 자동 유지의 기본이 '꺼짐'으로 바뀌었다. 이 클래스의 시험은 8차에 '켜진' 비행을 전제로 쓰여 그 물리(고도 유지 · 접지 · 수치)를 확인하므로
            // 설정의 처음 상태를 켬으로 두고 시작한다 - 같은 물리를 같은 기준으로 계속 본다. 꺼짐(새 기본) · 토글 · 이륙 상승 · 중력 70% 는 Phase9ShipFlightPlayTests 가 본다.
            world = TestWorld.Create(c => c.spaceship.altitudeHoldDefaultOn = true, asteroids: true);
            world.Planet.RotationSpeedDeg = 0f;   // 기본은 자전 없음 (자전이 필요한 시험이 따로 켠다)
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        SpaceshipSystem Ships => world.Gm.Ships;
        SpaceshipConfig Cfg => world.Config.spaceship;

        static ShipInput Thrust(float x, float y, float z, bool boost = false) => new ShipInput { Thrust = new Vector3(x, y, z), Boost = boost };

        /// <summary>건조소 + 플레이어 + 충분한 자원으로 우주선을 건조해 갑판에 앉힌다</summary>
        Spaceship BuildShip(out LaunchPad pad, out PlayerController player, float lon = 30f, float lat = 20f)
        {
            pad = world.SpawnLaunchPad(TestWorld.Dir(lon, lat));
            player = world.SpawnPlayer(TestWorld.Dir(lon + 0.4f, lat));
            TestWorld.Fund(world.Gm.Wallet, 1085, 1628); // one current-price ship for this flight fixture
            Assert.IsTrue(Ships.UseShipyard(pad, player), "건조소에서 E");
            Assert.IsTrue(Ships.Exists);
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

        /// <summary>천체 중심에서 direction 방향의 지표 위 altitude(m) 지점</summary>
        static DVec3 Above(CelestialBody body, Vector3 direction, float altitude)
        {
            return body.CenterExact + DVec3.From(direction.normalized) * (double)(body.Radius + altitude);
        }

        static Quaternion Upright(Vector3 up) => SphereMath.SurfaceRotation(up, Vector3.forward);

        /// <summary>도우미: 감속 보조를 끈다 (기본은 켜짐). 아주 짧은 스텝으로 토글만 보낸다.</summary>
        static void AssistOff(Spaceship ship)
        {
            if (ship.AssistOn) ship.Step(1e-4f, new ShipInput { ToggleAssist = true });
            Assert.IsFalse(ship.AssistOn);
        }

        /// <summary>도우미: 감속 보조와 수평 보정을 모두 끈다 (순수한 중력 · 관성 비행). 접지 시험이 쓴다.</summary>
        static void FreeFlight(Spaceship ship)
        {
            if (ship.AssistOn || ship.LevelOn) ship.Step(1e-4f, new ShipInput { ToggleAssist = ship.AssistOn, ToggleLevel = ship.LevelOn });
            Assert.IsFalse(ship.AssistOn);
            Assert.IsFalse(ship.LevelOn);
        }

        // ── 건조 · 호출 ────────────────────────────────────────

        [Test]
        public void TheShipyard_BuildsTheSingleShipOnItsDeck_ChargesTheCost_AndDoesNothingWithoutResources()
        {
            LaunchPad pad = world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            PlayerController player = world.SpawnPlayer(TestWorld.Dir(30.4f, 20f));
            Assert.IsTrue(world.Gm.Wallet.TrySpend(world.Gm.Wallet.Balance), "자원을 모두 쓴다");
            world.LeaveShort(Ships.BuildCost);
            int start = world.Gm.Wallet.Amount;
            Assert.AreEqual(Cfg.buildCost - 1, start, "건조 비용보다 딱 1 모자란다");

            Assert.IsTrue(Ships.UseShipyard(pad, player), "자원이 모자라도 E 는 쓰인다 (알림만)");
            Assert.IsFalse(Ships.Exists, "자원이 모자라면 건조하지 않는다");
            Assert.AreEqual(start, world.Gm.Wallet.Amount, "차감 0");
            StringAssert.Contains("자원이 부족", Ships.LastMessage);

            TestWorld.Fund(world.Gm.Wallet, 0, 1);
            Assert.AreEqual(Cfg.buildCost, world.Gm.Wallet.Amount, "정확히 건조 비용만큼");
            Assert.IsTrue(Ships.UseShipyard(pad, player));
            Assert.IsTrue(Ships.Exists);
            Assert.AreEqual(0, world.Gm.Wallet.Amount, "2713 차감");
            Assert.AreEqual(1, Ships.BuildCount);

            Spaceship ship = Ships.Ship;
            Assert.IsTrue(ship.IsLanded);
            Assert.AreSame(world.Planet, ship.LandedBody);
            Assert.AreSame(world.Planet.transform, ship.transform.parent, "행성의 자식 (자전을 따라간다)");
            Vector3 deck = pad.transform.position + pad.transform.up * Cfg.shipyardDeckHeight;
            Assert.Less(Vector3.Distance(ship.transform.position, deck), 0.01f, "건조소 갑판 가운데 (원점 + 갑판 높이 " + Cfg.shipyardDeckHeight + "m)");
            Assert.Less(Quaternion.Angle(ship.transform.rotation, pad.transform.rotation), 0.01f, "자세는 건조소와 같다");
            Assert.AreEqual(1f, ship.GearDeploy, "착륙 다리는 펼친 채");
            Assert.IsTrue(Ships.IsShipOn(pad));
            Assert.AreEqual(1, Object.FindObjectsByType<Spaceship>(FindObjectsSortMode.None).Length, "우주선은 1대");

            // 이미 건조소 위에 있으면 알림만: 한 번 더 E 를 눌러도 새로 짓지 않고 비용도 없다
            TestWorld.Fund(world.Gm.Wallet, 250, 250);
            Assert.IsTrue(Ships.UseShipyard(pad, player));
            Assert.AreEqual(500, world.Gm.Wallet.Amount, "이미 있으면 비용 0");
            Assert.AreEqual(1, Object.FindObjectsByType<Spaceship>(FindObjectsSortMode.None).Length);
            Assert.AreEqual(1, Ships.BuildCount);
            Metric.Log($"우주선 건조: 비용 {Cfg.buildCost} 차감 후 건조소 갑판 위(원점 + {Cfg.shipyardDeckHeight:F1}m)에 착륙한 상태로 1대, 모자라면 차감 0, 이미 있으면 새로 짓지 않음");
        }

        [Test]
        public void CallingTheShip_FromAnotherShipyard_TeleportsTheSameShipWithoutCost_IncludingOntoAnOrbitingAsteroid()
        {
            Spaceship ship = BuildShip(out LaunchPad first, out PlayerController player);
            TestWorld.Fund(world.Gm.Wallet, 50, 50);
            int wallet = world.Gm.Wallet.Amount;

            LaunchPad second = world.SpawnLaunchPad(TestWorld.Dir(100f, -10f));
            Assert.IsFalse(Ships.IsShipOn(second));
            Assert.IsTrue(Ships.UseShipyard(second, player), "호출");
            Assert.AreSame(ship, Ships.Ship, "같은 우주선");
            Assert.AreEqual(wallet, world.Gm.Wallet.Amount, "호출은 비용이 없다");
            Assert.IsTrue(Ships.IsShipOn(second));
            Assert.IsFalse(Ships.IsShipOn(first));
            Assert.AreEqual(1, Ships.CallCount);
            Assert.Less(Vector3.Distance(ship.transform.position, second.transform.position + second.transform.up * Cfg.shipyardDeckHeight), 0.01f);

            // 다른 천체(소행성)의 건조소로도 호출된다: 소행성의 자식이 되어 공전을 따라간다
            Asteroid l1 = world.AsteroidNamed("L1");
            LaunchPad onAsteroid = world.SpawnLaunchPad(l1, Vector3.up);
            Assert.IsTrue(Ships.UseShipyard(onAsteroid, player));
            Assert.AreSame(l1, ship.LandedBody);
            Assert.AreSame(l1.transform, ship.transform.parent);
            Vector3 localBefore = l1.transform.InverseTransformPoint(ship.transform.position);
            Vector3 worldBefore = ship.transform.position;
            for (int i = 0; i < 600; i++) world.StepFrame(Dt);   // 10초
            Vector3 localAfter = l1.transform.InverseTransformPoint(ship.transform.position);
            Assert.Less(Vector3.Distance(localBefore, localAfter), 1e-3f, "소행성 로컬 위치 유지");
            Assert.Greater(Vector3.Distance(worldBefore, ship.transform.position), 200f, "소행성이 공전해서 월드 위치는 수백 m 움직였다 (낮은 궤도 44.5 m/s x 10초, 높은 궤도 31.4 m/s)");
            Metric.Log($"우주선 호출: 다른 건조소 / 소행성 위 건조소로 비용 0 순간 이동, 소행성 위에서 10초 뒤 로컬 위치 변화 {Vector3.Distance(localBefore, localAfter):F5}m (월드 위치는 {Vector3.Distance(worldBefore, ship.transform.position):F0}m 이동)");
        }

        // ── 탑승 · 하차 ────────────────────────────────────────

        [Test]
        public void Boarding_NeedsTheBoardSocketWithinFiveMeters_HidesThePlayer_AndDisembarkingNeedsALandedShip()
        {
            Spaceship ship = BuildShip(out _, out PlayerController player);
            Transform socket = ship.BoardSocket;
            Assert.IsNotNull(socket, "탑승 소켓");
            var collider = player.GetComponentInChildren<CapsuleCollider>(true);
            Assert.IsNotNull(collider, "플레이어 충돌체");
            Vector3 away = ship.transform.right;   // 소켓에서 우주선 오른쪽(수평)으로 떨어진다

            player.transform.position = socket.position + away * 4.9f;
            Assert.IsTrue(Ships.CanBoard(player, out float near), "4.9m 안");
            Assert.AreEqual(4.9f, near, 0.01f);
            player.transform.position = socket.position + away * 5.1f;
            Assert.IsFalse(Ships.CanBoard(player, out float far), "5.1m 밖");
            Assert.AreEqual(5.1f, far, 0.01f);
            Assert.IsFalse(Ships.Board(player), "거리 밖에서는 탑승할 수 없다");
            Assert.IsFalse(Ships.IsPiloting);

            player.transform.position = socket.position + away * 3f;
            Assert.IsTrue(Ships.TryInteract(player, null), "E: 탑승");
            Assert.IsTrue(Ships.IsPiloting);
            Assert.IsTrue(player.IsRiding);
            Assert.IsFalse(collider.enabled, "탑승 중 플레이어 충돌체는 꺼진다");
            var rig = player.GetComponent<PlayerCameraRig>();
            if (rig != null) Assert.IsFalse(rig.enabled, "카메라는 우주선 시스템이 맡는다");
            var avatar = player.GetComponentInChildren<PlayerAvatar>(true);
            if (avatar != null) Assert.IsFalse(avatar.gameObject.activeSelf, "몸체 · 권총이 숨는다");
            Assert.Less(Vector3.Distance(player.transform.position, ship.CockpitSocket.position), 0.01f, "플레이어는 조종석 소켓에 붙는다");

            // 하차는 착륙 상태에서만
            ship.BeginFlight(Above(world.Planet, Vector3.up, 200f), Vector3.zero, Upright(Vector3.up));
            Assert.IsFalse(Ships.Disembark(), "날고 있을 때는 내릴 수 없다");
            Assert.IsTrue(Ships.IsPiloting);
            ship.PlaceLanded(world.Planet, world.SurfacePoint(TestWorld.Dir(30f, 20f)), Upright(TestWorld.Dir(30f, 20f)));
            Assert.IsTrue(Ships.Disembark(), "착륙했으니 하차");
            Assert.IsFalse(Ships.IsPiloting);
            Assert.IsFalse(player.IsRiding);
            Assert.IsTrue(collider.enabled);
            Assert.AreSame(world.Planet, player.CurrentBody, "다시 천체 위에 선다");
            Assert.Less(Vector3.Distance(player.transform.position, socket.position), 0.5f, "탑승 소켓 바로 아래 지표(소켓은 지면 0.2m 위)");
            if (rig != null) Assert.IsTrue(rig.enabled);
            if (avatar != null) Assert.IsTrue(avatar.gameObject.activeSelf);

            // 같은 프레임에 E 가 다시 쓰이지 않는다 (하차한 프레임의 PlayerInteractor 가 곧바로 다시 탑승시키지 않는다)
            Assert.IsTrue(Ships.InteractConsumedThisFrame);
            Assert.IsTrue(Ships.TryInteract(player, null), "그 프레임의 E 는 이미 쓰였다 -> true (소비)");
            Assert.IsFalse(Ships.IsPiloting, "다시 탑승하지 않았다");
            Metric.Log("탑승 / 하차: 탑승 소켓 4.9m 탑승 가능 / 5.1m 불가, 탑승하면 플레이어 충돌체 · 몸체 · 카메라 장치가 꺼지고 조종석에 붙음, 날고 있으면 하차 불가, 착륙 뒤 하차하면 소켓 아래에 서고 같은 프레임 E 는 소비됨");
        }

        [Test]
        public void TheEKey_BoardsBeforeTheShipyardPrompt_AndTheShipyardBeforeDebris_AndNothingFarFromBoth()
        {
            Spaceship ship = BuildShip(out LaunchPad pad, out PlayerController player);
            // 소켓에서 멀고 건조소를 조준하지 않았으면 아무것도 쓰지 않는다 (-> 파편 줍기)
            player.transform.position = ship.BoardSocket.position + ship.transform.right * 20f;
            Assert.IsFalse(Ships.TryInteract(player, null), "아무것도 없으면 false (E 는 파편 줍기로 넘어간다)");

            // 건조소를 조준하고 있으면(우주선이 이미 그 위에) 알림만: E 는 쓰인다
            Assert.IsTrue(Ships.TryInteract(player, pad), "건조소 조준: 이미 위에 있다는 알림");
            Assert.IsFalse(Ships.IsPiloting);

            // 탑승 거리 안이면 건조소를 조준하고 있어도 탑승이 먼저다
            player.transform.position = ship.BoardSocket.position + ship.transform.right * 2f;
            Assert.IsTrue(Ships.TryInteract(player, pad));
            Assert.IsTrue(Ships.IsPiloting, "탑승 > 건조소");
            Assert.IsFalse(Ships.TryInteract(player, pad), "탑승 중에는 이 경로가 쓰이지 않는다");
        }

        // ── 비행: 조종 부호 · 중력 · 감속 보조 · 속도 상한 ───────────

        [Test]
        public void TheControls_HaveTheRightSigns_MouseUpRaisesTheNose_MouseRightTurnsRight_EKeyRollsTheRightWingDown()
        {
            Spaceship ship = BuildShip(out _, out _);
            var far = new DVec3(30000.0, 0.0, 0.0);   // 어느 천체에서도 먼 곳: 중력 없음
            ship.BeginFlight(far, Vector3.zero, Quaternion.identity);

            for (int i = 0; i < 30; i++) ship.Step(Dt, new ShipInput { LookDegrees = new Vector2(0f, 1f) });
            Assert.Greater((ship.transform.rotation * Vector3.forward).y, 0.1f, "마우스를 위로: 기수가 위로 든다");

            ship.BeginFlight(far, Vector3.zero, Quaternion.identity);
            for (int i = 0; i < 30; i++) ship.Step(Dt, new ShipInput { LookDegrees = new Vector2(1f, 0f) });
            Assert.Greater((ship.transform.rotation * Vector3.forward).x, 0.1f, "마우스를 오른쪽으로: 오른쪽으로 돈다");
            Assert.AreEqual(0f, (ship.transform.rotation * Vector3.forward).y, 0.02f, "요는 수평으로만 돈다");

            ship.BeginFlight(far, Vector3.zero, Quaternion.identity);
            for (int i = 0; i < 30; i++) ship.Step(Dt, new ShipInput { Roll = 1f });
            Assert.Less((ship.transform.rotation * Vector3.right).y, -0.1f, "E: 오른쪽 날개가 내려간다 (오른쪽으로 기운다)");
            Assert.Less(Vector3.Angle(ship.transform.rotation * Vector3.forward, Vector3.forward), 1f, "롤은 기수 방향을 바꾸지 않는다");

            ship.BeginFlight(far, Vector3.zero, Quaternion.identity);
            for (int i = 0; i < 30; i++) ship.Step(Dt, new ShipInput { Roll = -1f });
            Assert.Greater((ship.transform.rotation * Vector3.right).y, 0.1f, "Q: 왼쪽으로 기운다");
            Metric.Log("조종 부호: 마우스 위 = 기수 위, 마우스 오른쪽 = 오른쪽 요, E = 오른쪽 롤, Q = 왼쪽 롤");
        }

        [Test]
        public void Thrust_PushesAlongTheShipAxes_WithoutGravityFarFromBodies()
        {
            world.Dispose();
            world = TestWorld.Create(asteroids: false);
            world.Planet.RotationSpeedDeg = 0f;
            Spaceship ship = BuildShip(out _, out _);
            var far = Above(world.Planet, Vector3.up, 20000f);
            var cases = new (string name, ShipInput input, Vector3 axis)[]
            {
                ("W 앞", Thrust(0f, 0f, 1f), Vector3.forward), ("S 뒤", Thrust(0f, 0f, -1f), Vector3.back),
                ("D 오른쪽", Thrust(1f, 0f, 0f), Vector3.right), ("A 왼쪽", Thrust(-1f, 0f, 0f), Vector3.left),
                ("R 위", Thrust(0f, 1f, 0f), Vector3.up), ("F 아래", Thrust(0f, -1f, 0f), Vector3.down),
            };
            foreach ((string name, ShipInput input, Vector3 axis) in cases)
            {
                ship.BeginFlight(far, Vector3.zero, Quaternion.identity);
                for (int i = 0; i < 30; i++) ship.Step(Dt, input);
                Assert.Greater(Vector3.Dot(ship.Velocity.normalized, axis), 0.999f, name + ": 그 축으로 가속한다 (속도 " + ship.Velocity + ")");
                Assert.Greater(ship.Velocity.magnitude, 5f, name);
            }
            Metric.Log("추력: W/S/A/D/Space/Ctrl 가 기체 앞/뒤/오른/왼/위/아래 축으로 가속한다 (중력 없는 먼 곳)");
        }

        [Test]
        public void NearABody_AltitudeHoldingIsIndependentOfTheDecelAssist_AndManualVerticalThrustStillFeelsGravity()
        {
            Spaceship ship = BuildShip(out _, out _);
            float g = SpaceshipMath.ShipGravity(world.Planet.Gravity, Cfg);   // 9차 6단계: 우주선은 천체 중력의 gravityScale(70%)만 받는다 (22 x 0.7 = 15.4)
            Assert.AreEqual(world.Planet.Gravity * Cfg.gravityScale, g, 1e-4f);

            // With only radial thrust active, gravity still contributes exactly g (the ship's gravity).
            ship.BeginFlight(Above(world.Planet, Vector3.up, 300f), Vector3.zero, Upright(Vector3.up));
            AssistOff(ship);
            Run(ship, 2f, Thrust(0f, -1f, 0f));
            float fallSpeed = ship.RelativeSpeed;
            float accel = g + Cfg.verticalAccel;
            Assert.AreEqual(Mathf.Min(Cfg.nearMaxSpeed, accel * 2f), fallSpeed, g * 2f * 0.03f, "F + 중력 가속");
            Assert.AreEqual(300f - 0.5f * accel * 4f, ship.Altitude, 1.5f, "하강 거리 = (추력 + 중력) t² / 2");
            Assert.IsTrue(ship.NearestBody == world.Planet);

            // 감속 보조 켬: 입력이 없으면 제자리에 뜬다
            ship.BeginFlight(Above(world.Planet, Vector3.up, 300f), Vector3.zero, Upright(Vector3.up));
            ship.Step(1e-4f, new ShipInput { ToggleAssist = true });
            Assert.IsTrue(ship.AssistOn, "다시 켠다");
            Run(ship, 3f, default);
            Assert.AreEqual(300f, ship.Altitude, 1f, "3초 뒤에도 같은 고도");
            Assert.Less(ship.RelativeSpeed, 0.5f);
            float hoverDrift = Mathf.Abs(ship.Altitude - 300f);
            float hoverSpeed = ship.RelativeSpeed;

            // 감속 보조는 입력이 있는 축은 건드리지 않는다: 위로 추력하면 올라간다
            Run(ship, 2f, Thrust(0f, 1f, 0f));
            Assert.Greater(ship.Altitude, 300f + 20f, "Space: 올라간다");
            Assert.Greater(Cfg.assistAccel, g, "감속 보조 가속도가 중력보다 커야 뜬다");
            Metric.Log($"F 하강 2초 {fallSpeed:F1} m/s, 보조 켬 3초 고도 변화 {hoverDrift:F3}m / 속도 {hoverSpeed:F3} m/s, R 상승 2초 고도 {ship.Altitude:F0}m");
        }

        /// <summary>앞으로 가속해 seconds 동안 날며 본 가장 빠른 지표 기준 속도 (상한을 한 번도 넘지 않았는지 보려고 매 스텝 잰다)</summary>
        float PeakSpeed(Spaceship ship, float seconds, ShipInput input)
        {
            float peak = 0f;
            int steps = Mathf.RoundToInt(seconds / Dt);
            for (int i = 0; i < steps; i++)
            {
                world.StepFrame(Dt);
                ship.Step(Dt, input);
                peak = Mathf.Max(peak, ship.RelativeSpeed);
            }
            return peak;
        }

        [Test]
        public void TheSpeedLimit_Is150NearASurfaceAnd600Far_TimesThreeWithBoost()
        {
            Spaceship ship = BuildShip(out _, out _);
            float nearCap = Cfg.nearMaxSpeed;
            float farCap = Cfg.farMaxSpeed;
            float boost = Cfg.boostSpeedMultiplier;

            // 천체 근처(고도 100m, 지표를 따라 수평 이동): 150 m/s. 지표가 휘어 멀어지므로 짧게 (2.1초 가속 + 2초 유지 = 약 500m, 고도 약 20m 상승)
            ship.BeginFlight(Above(world.Planet, Vector3.up, 100f), Vector3.zero, Upright(Vector3.up));
            float peak = PeakSpeed(ship, 4f, Thrust(0f, 0f, 1f));
            Assert.AreEqual(nearCap, ship.RelativeSpeed, 0.5f, "근처 최고 속도 150");
            Assert.LessOrEqual(peak, nearCap + 0.01f, "한 번도 상한을 넘지 않는다");
            Assert.Less(ship.Altitude, world.Config.spaceship.nearAltitude, "시험이 천체 근처 범위 안에서 끝났다");

            // 근처 부스트: 140 m/s 로 시작해 부스트 추력 -> 450 m/s (3배)
            ship.BeginFlight(Above(world.Planet, Vector3.up, 100f), Upright(Vector3.up) * new Vector3(0f, 0f, nearCap - 10f), Upright(Vector3.up));
            float boostPeak = PeakSpeed(ship, 3f, Thrust(0f, 0f, 1f, boost: true));
            Assert.AreEqual(nearCap * boost, ship.RelativeSpeed, 1f, "근처 부스트 450");
            Assert.LessOrEqual(boostPeak, nearCap * boost + 0.01f);
            Assert.Less(ship.Altitude, world.Config.spaceship.nearAltitude, "시험이 천체 근처 범위 안에서 끝났다");

            // 상한을 넘은 채 들어오면 한 스텝에 깎이지 않고 overspeedDecel 로 서서히 줄어든다 (감속 보조 · 수평 보정 끔, 입력 없음, 고도 300m 에서 낙하하며)
            ship.BeginFlight(Above(world.Planet, Vector3.up, 300f), Upright(Vector3.up) * new Vector3(0f, 0f, 300f), Upright(Vector3.up));
            FreeFlight(ship);
            ship.Step(Dt, default);
            Assert.Greater(ship.RelativeSpeed, 300f - 2f * Cfg.overspeedDecel * Dt - 1f, "한 스텝에는 overspeedDecel x dt 만큼만 준다");
            Assert.Less(ship.RelativeSpeed, 300f);
            Run(ship, 0.5f, default);
            Assert.AreEqual(300f - Cfg.overspeedDecel * (0.5f + Dt), ship.RelativeSpeed, 12f, "0.5초 뒤: 120 m/s^2 로 줄어든 속도 (중력으로 약간 달라진다)");
            Run(ship, 1.0f, default);   // 상한(150) 아래로 내려가면 더는 깎지 않는다 (이 구간에서 중력만 받아 천천히 변한다)
            Assert.Less(ship.RelativeSpeed, 160f);
            Assert.Greater(ship.RelativeSpeed, 140f, "상한 아래로 더 깎이지는 않는다");

            // 먼 곳: 600 m/s, 부스트 1800 m/s (세계 중심에서 3만 m, 아무 천체와도 멀다)
            ship.BeginFlight(new DVec3(30000.0, 0.0, 0.0), Vector3.zero, Quaternion.identity);
            float farPeak = PeakSpeed(ship, 12f, Thrust(0f, 0f, 1f));
            Assert.AreEqual(farCap, ship.RelativeSpeed, 1f, "먼 곳 최고 속도 600");
            Assert.LessOrEqual(farPeak, farCap + 0.01f);
            ship.BeginFlight(new DVec3(30000.0, 0.0, 0.0), new Vector3(0f, 0f, farCap - 10f), Quaternion.identity);
            float farBoostPeak = PeakSpeed(ship, 12f, Thrust(0f, 0f, 1f, boost: true));
            Assert.AreEqual(farCap * boost, ship.RelativeSpeed, 2f, "먼 곳 부스트 1800");
            Assert.LessOrEqual(farBoostPeak, farCap * boost + 0.01f);
            Assert.LessOrEqual(ship.Position.Length, Cfg.worldLimit, "세계 경계 안에서 끝났다");
            Metric.Log($"속도 상한: 근처 {nearCap} (부스트 {nearCap * boost}) m/s, 먼 곳 {farCap} (부스트 {farCap * boost}) m/s - 시험에서 잰 최고 속도 {peak:F2} / {boostPeak:F2} / {farPeak:F2} / {farBoostPeak:F2} m/s (지표 기준 상대 속도)");
        }

        [Test]
        public void TheSpeedIsMeasuredAgainstTheSurface_SoAShipHoveringAboveTheSpinningPlanetCountsAsStill()
        {
            world.Planet.RotationSpeedDeg = 0.8f;   // 실제 게임의 자전 (적도 지표 약 84 m/s)
            Spaceship ship = BuildShip(out _, out _);
            Vector3 equator = Vector3.Cross(world.Planet.Axis, Vector3.forward).normalized;   // 자전축에 수직인 방향 = 적도 위
            ship.BeginFlight(Above(world.Planet, equator, 100f), world.Planet.VelocityAt(Above(world.Planet, equator, 100f)), Upright(equator));
            Assert.Greater(ship.Velocity.magnitude, 70f, "행성이 돌아서 월드 속도로는 빠르다");
            Run(ship, 3f, default);
            Assert.Less(ship.RelativeSpeed, 1f, "지표 기준 상대 속도는 0 에 가깝다");
            Assert.AreEqual(100f, ship.Altitude, 1.5f, "제자리에 뜬 채 (지표와 함께 돈다)");
            Metric.Log($"자전하는 행성 위: 적도 위 100m 에서 월드 속도 {ship.Velocity.magnitude:F0} m/s, 지표 기준 상대 속도 {ship.RelativeSpeed:F2} m/s, 3초 뒤 고도 {ship.Altitude:F1}m");
        }

        // ── 착륙 판정 · 튕김 ────────────────────────────────────

        /// <summary>행성 위 지점에서 높이 0.4m, 지표 방향 속도 speed(내려가는 중), 위쪽에서 tiltDeg 만큼 기운 자세로 날아 접지시킨다. 감속 보조는 끈다. 결과가 정해질 때까지 스텝한다.</summary>
        Spaceship Touch(float speed, float tiltDeg, bool requestLanding = true)
        {
            Spaceship ship = BuildShip(out _, out _, 80f, -30f);
            Vector3 dir = TestWorld.Dir(200f, 10f).normalized;
            Quaternion upright = Upright(dir);
            Quaternion tilted = upright * Quaternion.AngleAxis(tiltDeg, Vector3.right);   // 기체 오른쪽 축 둘레로 기수를 기운다 (피치: 수평 자동 보정은 롤만 되돌리므로 접지 경사가 그대로다)
            ship.BeginFlight(Above(world.Planet, dir, .01f), -dir * speed, tilted);
            FreeFlight(ship);
            for (int i = 0; i < 40 && ship.LandingCount + ship.BounceCount == 0; i++)
                ship.Step(Dt, new ShipInput { LandingPressed = requestLanding && i == 0 });
            return ship;
        }

        [Test]
        public void ALanding_WithinTheLimits_Succeeds_AndTheShipSettlesUprightAndIsParkedOnTheBody()
        {
            Spaceship ship = Touch(6f, 20f);
            Assert.AreEqual(1, ship.LandingCount, "경사 20도 · 속도 6 m/s: 착륙");
            Assert.AreEqual(0, ship.BounceCount);
            Assert.IsTrue(ship.IsLanded);
            Assert.AreSame(world.Planet, ship.LandedBody);
            Assert.AreSame(world.Planet.transform, ship.transform.parent, "착륙하면 천체의 자식 (주차)");
            Assert.AreEqual(world.Planet.Radius, (ship.transform.position - world.Planet.Center).magnitude, 0.02f, "원점이 지표 위에 정확히 놓인다");
            StringAssert.Contains("착륙", ship.LastMessage);
            for (int i = 0; i < 90; i++) ship.Step(Dt, default);
            Vector3 up = (ship.transform.position - world.Planet.Center).normalized;
            Assert.Less(Vector3.Angle(ship.transform.up, up), 1f, "착륙 뒤 기체가 지표에 수평으로 선다 (경사 20도 -> 거의 0)");
            Metric.Log($"착륙 성공: 경사 20도 · 속도 6 m/s -> 착륙 (접지 경사 {ship.LastTouchTilt:F1}도 · 속도 {ship.LastTouchSpeed:F1} m/s), 1.5초 뒤 기울기 {Vector3.Angle(ship.transform.up, up):F2}도");
        }

        [Test]
        public void DisembarkingRightAfterTouchdown_FinishesTheSettle_SoTheParkedShipStandsLevelWithItsGearOut()
        {
            // 접지한 프레임에 곧바로 내리면(하차 뒤에는 우주선을 더는 스텝하지 않는다) 20도 기운 채로 남던 결함 (독립 검토에서 발견)
            Spaceship ship = BuildShip(out _, out PlayerController player, 80f, -30f);
            player.transform.position = ship.BoardSocket.position + ship.transform.right * 2f;
            Assert.IsTrue(Ships.Board(player));
            Vector3 dir = TestWorld.Dir(200f, 10f);
            ship.BeginFlight(Above(world.Planet, dir, .01f), -dir * 6f, Upright(dir) * Quaternion.AngleAxis(20f, Vector3.right));
            FreeFlight(ship);
            for (int i = 0; i < 40 && !ship.IsLanded; i++) Ships.Tick(Dt, new ShipInput { LandingPressed = i == 0 });
            Assert.IsTrue(ship.IsLanded, "착륙했다");
            Vector3 up = (ship.transform.position - world.Planet.Center).normalized;
            float tiltAtTouch = Vector3.Angle(ship.transform.up, up);
            Assert.Greater(tiltAtTouch, 15f, "구성: 접지한 순간에는 아직 20도쯤 기울어 있다 (" + tiltAtTouch.ToString("F1") + "도)");

            Assert.IsTrue(Ships.Disembark(), "접지한 프레임에 하차");
            float tiltAfter = Vector3.Angle(ship.transform.up, up);
            Assert.Less(tiltAfter, 0.5f, "내리는 순간 기체를 지표에 수평으로 세운다");
            Assert.AreEqual(1f, ship.GearDeploy, 1e-4f, "착륙 다리도 펼친 채");
            Assert.AreSame(world.Planet, player.CurrentBody);
            Metric.Log($"접지 직후 하차: 접지 때 기울기 {tiltAtTouch:F1}도 -> 내린 뒤 {tiltAfter:F2}도, 다리 펼침 {ship.GearDeploy:F1}");
        }

        [Test]
        public void ALanding_TooFast_Bounces_WithImpactDamage_AndTheInputIsLockedBrieflyThenTheShipCanFlyAgain()
        {
            Spaceship ship = Touch(14f, 5f);
            Assert.AreEqual(0, ship.LandingCount, "속도 14 m/s (최대 10): 착륙하지 못한다");
            Assert.AreEqual(1, ship.BounceCount);
            Assert.Less(ship.HitPoints, ship.MaxHitPoints);
            Assert.AreEqual(ship.MaxHitPoints - (ship.LastImpactSpeed - Cfg.impactSafeSpeed) * Cfg.impactDamagePerSpeed, ship.HitPoints, .01f);
            Assert.IsFalse(ship.IsLanded);
            Assert.IsNull(ship.LandedBody);
            StringAssert.Contains("속도", ship.LastMessage);
            string bounceMessage = ship.LastMessage;   // 튕김 직후의 문구 (뒤에서 다시 접지하면 착륙 문구로 바뀐다)
            Vector3 up = (ship.transform.position - world.Planet.Center).normalized;
            Assert.Greater(Vector3.Dot(ship.Velocity, up), Cfg.bounceSpeed * 0.9f, "지표 위쪽으로 튕겨 오른다");
            Assert.Greater(ship.LockRemaining, 0f, "입력이 잠깐 잠긴다");
            ship.Step(Dt, Thrust(0f, -1f, 0f));
            // 잠긴 동안에는 감속 보조 (끄고 있었어도)가 속도를 지표 기준 0 으로 줄인다 (튕기고 멈춘다): 한 스텝에 assistAccel x dt + 중력 만큼만 줄고, 아래로 추력 (55 m/s^2 -> 0.92 m/s)은 먹지 않는다
            float expectedFloor = Cfg.bounceSpeed - (Cfg.assistAccel + world.Planet.Gravity) * Dt - 0.2f;
            Assert.Greater(Vector3.Dot(ship.Velocity, up), expectedFloor, "잠긴 동안 아래로 추력해도 먹지 않는다 (감속 보조와 중력만 먹은 값 " + expectedFloor.ToString("F2") + " 보다 크다)");

            // 잠금이 풀리면 다시 조종된다
            Run(ship, Cfg.bounceLockSeconds + 0.2f, default);
            Assert.AreEqual(0f, ship.LockRemaining);
            Run(ship, 1f, Thrust(0f, 1f, 0f));
            Assert.Greater(ship.Altitude, 2f, "다시 올라간다");
            Metric.Log($"착륙 실패(속도): 14 m/s -> 튕김 {ship.BounceCount}회, 충돌 {ship.LastImpactSpeed:F2} m/s, HP {ship.HitPoints:F1}, '{bounceMessage}'");
        }

        [Test]
        public void ABounceWithTheAssistOff_StillEndsTheInputLock_SoTheShipDoesNotBounceForeverAndThePilotCanClimbAway()
        {
            // 감속 보조를 끄고 수평 보정이 못 고치는 피치 경사로 낮게 튕기면, 체공(2 x 5 / 22 = 0.45초)이 잠금(0.6초)보다 짧아 잠금이 매번 되감겨 영영 풀리지 않던 결함 (독립 검토에서 발견)
            Spaceship ship = Touch(3f, 40f, false);
            Assert.IsFalse(ship.AssistOn, "구성: 감속 보조 끔");
            Assert.AreEqual(1, ship.BounceCount, "경사 40도: 튕겼다");
            Assert.Greater(ship.LockRemaining, 0f, "입력이 잠겼다");

            bool unlocked = false;
            for (int i = 0; i < 120 && !unlocked; i++)   // 2초
            {
                ship.Step(Dt, default);
                if (!ship.IsLanded && ship.LockRemaining <= 0f) unlocked = true;
            }
            Assert.IsTrue(unlocked, "2초 안에 입력 잠금이 풀리는 프레임이 있다 (튕김 " + ship.BounceCount + "회, 남은 잠금 " + ship.LockRemaining.ToString("F2") + "초)");
            Assert.LessOrEqual(ship.BounceCount, 2, "잠금이 풀릴 때까지 다시 튕긴 횟수는 많아야 한 번");
            Run(ship, 1f, Thrust(0f, 1f, 0f));
            Assert.Greater(ship.Altitude, 5f, "다시 조종된다: 위로 추력하면 올라간다 (경사가 있어 중력을 이기는 수직 가속은 약 20 m/s^2)");
            Metric.Log($"감속 보조를 끈 튕김: 경사 40도 3 m/s 접지 -> 입력 잠금이 풀림 (튕김 {ship.BounceCount}회), 이어서 위로 추력 1초 -> 고도 {ship.Altitude:F1}m");
        }

        [Test]
        public void TheDeckCoversOnlyTheShipyardSide_NotTheOppositeSideOfTheBody()
        {
            // 건조소의 위쪽 축은 천체 중심을 지난다: 높이를 안 보면 천체 반대편(대척점)의 15m x 15m 도 갑판 높이(1.1m)로 취급하던 결함 (독립 검토에서 발견)
            LaunchPad pad = world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            Vector3 up = pad.transform.up;
            Assert.IsTrue(pad.Covers(pad.transform.position + up * 30f), "갑판 위 30m: 갑판 위 (어느 높이든)");
            Assert.IsTrue(pad.Covers(pad.transform.position + pad.transform.right * 5f + up * 1.1f), "갑판 안쪽");
            Assert.IsFalse(pad.Covers(pad.transform.position + pad.transform.right * 9f + up * 1.1f), "갑판 가장자리(7.5m) 밖");
            Vector3 antipode = world.Planet.Center - up * (world.Planet.Radius + 30f);
            Assert.IsFalse(pad.Covers(antipode), "천체 반대편(대척점)은 갑판이 아니다");
        }

        [TestCase(false, 80f)]
        [TestCase(false, 800f)]
        [TestCase(true, 60f)]
        public void AltitudeHold_SixtySecondsOfCoastingAndHorizontalFlight_WithTheAssistOff(bool moon, float altitude)
        {
            Spaceship ship = BuildShip(out _, out _);
            world.Planet.RotationSpeedDeg = .8f;
            CelestialBody body = moon ? (CelestialBody)world.AsteroidNamed("L1") : world.Planet;
            Vector3 up = moon ? Vector3.up : Vector3.Cross(world.Planet.Axis, Vector3.forward).normalized;
            DVec3 start = Above(body, up, altitude);
            Vector3 initial = altitude < Cfg.nearAltitude ? body.VelocityAt(start) : Vector3.zero;
            ship.BeginFlight(start, initial, Upright(up));
            AssistOff(ship);
            float maxError = 0f, distance = 0f;
            for (int i = 0; i < 3600; i++)
            {
                world.StepFrame(Dt);
                ship.Step(Dt, i < 1800 ? default : Thrust(0f, 0f, .3f));
                Assert.AreSame(body, ship.NearestBody);
                Assert.IsTrue(ship.IsAltitudeHolding);
                Assert.IsFalse(ship.IsLanded);
                maxError = Mathf.Max(maxError, Mathf.Abs(ship.Altitude - altitude));
                if (i >= 1800) distance += ship.RelativeSpeed * Dt;
            }
            Assert.Less(maxError, .1f, "60초 중 최대 고도 오차");
            Assert.Greater(distance, 50f, "제자리 시험 외에 수평 이동도 실제 수행");
            Metric.Log($"[P8SHIP] altitudeHold body={body.DisplayName} nominal={altitude:F1} duration=60 maxError={maxError:F5} horizontalDistance={distance:F1} assist=off");
        }

        [Test]
        public void ReleasingRF_ReacquiresTheNewAltitude_AndSpaceLiftsOffWithoutContinuedThrust()
        {
            Spaceship ship = BuildShip(out _, out _);
            Run(ship, .5f, Thrust(0, 1, 0));
            Assert.IsTrue(ship.IsLanded);
            ship.Step(.1f, new ShipInput { LandingPressed = true });
            Run(ship, 2f, default);
            Assert.IsFalse(ship.IsLanded);
            Assert.AreEqual(Cfg.shipyardDeckHeight + Cfg.takeoffHeight, ship.Altitude, .1f);
            Run(ship, 1.2f, Thrust(0, 1, 0));
            float raised = ship.Altitude;
            Assert.Greater(raised, 20f);
            Run(ship, 5f, default);
            Assert.AreEqual(raised, ship.Altitude, .1f);
            Run(ship, .4f, Thrust(0, -1, 0));
            float lowered = ship.Altitude;
            Assert.Less(lowered, raised - 3f);
            Run(ship, 5f, default);
            Assert.AreEqual(lowered, ship.Altitude, .1f);
        }

        [TestCase(24.99f, true)]
        [TestCase(25f, true)]
        [TestCase(25.01f, false)]
        public void ARealDeckSlope_IsIndependentFromPilotTilt_AndControlsTheSpaceRequest(float slope, bool permitted)
        {
            Spaceship ship = BuildShip(out LaunchPad pad, out _, 0, 90);
            Vector3 up = world.Planet.UpAt(pad.transform.position);
            pad.transform.rotation *= Quaternion.AngleAxis(slope, Vector3.right);
            Quaternion tilted = Upright(up) * Quaternion.AngleAxis(55f, Vector3.right);
            ship.BeginFlight(Above(world.Planet, up, 12f), Vector3.zero, tilted);
            Assert.AreEqual(permitted, ship.CanStartAutoLanding);
            ship.Step(Dt, new ShipInput { LandingPressed = true });
            Assert.AreEqual(permitted, ship.IsAutoLanding, $"deck slope {slope}°, ship tilt 55°");
            if (permitted)
            {
                Run(ship, 7f, default);
                Assert.IsTrue(ship.IsLanded);
                Assert.AreEqual(0, ship.BounceCount);
                Assert.Less(ship.LastTouchTilt, 1f);
            }
            else
            {
                StringAssert.Contains("경사", ship.LastMessage);
                Assert.IsFalse(ship.IsLanded);
                Run(ship, 2f, default);
                Assert.AreEqual(12f, ship.Altitude, .1f);
            }
        }

        [Test]
        public void SpaceChecksTheInclusiveHundredMetreLimit_AndRefusesABuildingBelow()
        {
            Spaceship ship = BuildShip(out _, out _, 90, 0);
            foreach (float height in new[] { 99.99f, 100f, 100.01f })
            {
                ship.BeginFlight(Above(world.Planet, Vector3.up, height), Vector3.zero, Upright(Vector3.up));
                ship.Step(Dt, new ShipInput { LandingPressed = true });
                Assert.AreEqual(height <= 100f, ship.IsAutoLanding);
                if (height > 100f) StringAssert.Contains("고도", ship.LastMessage);
            }
            world.SpawnTurret(Vector3.up);
            ship.BeginFlight(Above(world.Planet, Vector3.up, 50f), Vector3.zero, Upright(Vector3.up));
            ship.Step(Dt, new ShipInput { LandingPressed = true });
            Assert.IsFalse(ship.IsAutoLanding);
            StringAssert.Contains("공간 부족", ship.LastMessage);
        }

        [TestCase(false, 6f)]
        [TestCase(false, 80f)]
        [TestCase(true, 6f)]
        [TestCase(true, 80f)]
        public void TouchWithoutSpace_BouncesOnceAndChargesOnlyTheClosingSpeed(bool moon, float speed)
        {
            Spaceship ship = BuildShip(out _, out _);
            CelestialBody body = moon ? (CelestialBody)world.AsteroidNamed("L1") : world.Planet;
            DVec3 start = Above(body, Vector3.up, .01f);
            ship.BeginFlight(start, body.VelocityAt(start) - Vector3.up * speed, Upright(Vector3.up));
            world.StepFrame(Dt);
            ship.Step(Dt, default);
            Assert.IsFalse(ship.IsLanded);
            Assert.AreEqual(1, ship.BounceCount);
            Assert.AreSame(body, ship.NearestBody);
            Assert.AreEqual(speed - Cfg.altitudeHoldAcceleration * Dt, ship.LastImpactSpeed, .1f);
            float hp = ship.MaxHitPoints - Mathf.Max(0, ship.LastImpactSpeed - Cfg.impactSafeSpeed) * Cfg.impactDamagePerSpeed;
            Assert.AreEqual(hp, ship.HitPoints, .01f);
            Run(ship, .25f, default);
            Assert.AreEqual(hp, ship.HitPoints, .01f);
            Assert.AreEqual(1, ship.BounceCount);
            Metric.Log($"[P8SHIP] manualImpact body={body.DisplayName} approach={speed:F1} closing={ship.LastImpactSpeed:F3} HP={hp:F2} contacts={ship.BounceCount}");
        }

        [TestCase(3.2f, false)]
        [TestCase(2.2f, true)]
        public void GlancingAcrossGroundAndABuilding_ChargesOnlyTheFirstContact(float wallFace, bool wallFirst)
        {
            Spaceship ship = BuildShip(out _, out _, 100, 0);
            Turret wall = world.SpawnTurret(Vector3.up);
            foreach (Collider c in wall.GetComponentsInChildren<Collider>()) c.enabled = false;
            BoxCollider slab = wall.gameObject.AddComponent<BoxCollider>();
            slab.center = Vector3.up * 3f;
            slab.size = new Vector3(1f, 6f, 8f);
            Vector3 right = wall.transform.right;
            DVec3 start = DVec3.From(wall.transform.position - right * (wallFace + .5f) + Vector3.up * .2f);
            ship.BeginFlight(start, right * 100f - Vector3.up * 40f, Upright(Vector3.up));
            ship.Step(Dt, default);
            Assert.AreEqual(1, ship.BounceCount);
            Assert.AreSame(wallFirst ? wall : null, ship.LastImpactBuilding);
            float expected = wallFirst ? 100f : 40f - Cfg.altitudeHoldAcceleration * Dt;
            Assert.AreEqual(expected, ship.LastImpactSpeed, 1.1f, "접촉 법선의 접근 속도");
            float hp = ship.MaxHitPoints - Mathf.Max(0f, ship.LastImpactSpeed - Cfg.impactSafeSpeed) * Cfg.impactDamagePerSpeed;
            Assert.AreEqual(hp, ship.HitPoints, .01f);
        }

        [Test]
        public void ALanding_TooTilted_Bounces_WithTheTiltInTheMessage()
        {
            Spaceship ship = Touch(3f, 32f, false);
            Assert.AreEqual(0, ship.LandingCount, "경사 32도 (최대 25): 착륙하지 못한다");
            Assert.AreEqual(1, ship.BounceCount);
            StringAssert.Contains("경사", ship.LastMessage);
            Assert.AreEqual(32f, ship.LastTouchTilt, 1.5f, "접지 경사 기록");
            Metric.Log($"착륙 실패(경사): 32도 -> 튕김, '{ship.LastMessage}'");
        }

        [Test]
        public void TheLandingBoundaries_AreInclusive_25DegreesAnd10MetersPerSecond_InTheRealFlightStep()
        {
            // 경계 바로 안쪽 / 바깥쪽을 실제 스텝으로 (순수 경계는 SpaceshipMath 시험이 정확히 본다): 접지 순간의 값은 LastTouchTilt / LastTouchSpeed 로 읽는다
            foreach ((float speed, float tilt, bool expectLanding) in new[] { (8.5f, 24f, true), (8.5f, 27f, false), (11.5f, 10f, false), (8.0f, 10f, true) })
            {
                world.Dispose();
                world = TestWorld.Create(asteroids: true);
                world.Planet.RotationSpeedDeg = 0f;
                Spaceship ship = Touch(speed, tilt);
                Assert.AreEqual(expectLanding ? 1 : 0, ship.LandingCount, $"속도 {speed} / 경사 {tilt}: 접지 순간 경사 {ship.LastTouchTilt:F2}도 · 속도 {ship.LastTouchSpeed:F2} m/s");
                Assert.AreEqual(expectLanding ? 0 : 1, ship.BounceCount);
                bool within = ship.LastTouchTilt <= Cfg.landingMaxTiltDeg && ship.LastTouchSpeed <= Cfg.landingMaxSpeed;
                Assert.AreEqual(expectLanding, within, "판정은 기록한 접지 값과 같다");
            }
        }

        [Test]
        public void ALandingOnTheShipyardDeck_UsesTheDeckHeightAsTheGround_AndTakingOffLeavesIt()
        {
            Spaceship ship = BuildShip(out LaunchPad pad, out _);
            float deck = Cfg.shipyardDeckHeight;
            // 갑판 위 30m 에서 천천히 내려온다 (기울기 0, 하강 4 m/s)
            Vector3 up = pad.transform.up;
            ship.BeginFlight(DVec3.From(pad.transform.position + up * 30f), Vector3.zero, pad.transform.rotation);
            AssistOff(ship);
            Run(ship, 0.02f, default);
            ship.BeginFlight(DVec3.From(pad.transform.position + up * (deck + 0.3f)), -up * 4f, pad.transform.rotation);
            for (int i = 0; i < 20 && ship.LandingCount == 0; i++) ship.Step(Dt, new ShipInput { LandingPressed = i == 0 });
            Assert.AreEqual(1, ship.LandingCount, "갑판 위에서 착륙한다");
            Assert.AreEqual(deck, (ship.transform.position - pad.transform.position).magnitude, 0.02f, "원점이 갑판 높이(" + deck + "m)에 놓인다 (지표 0m 가 아니다)");

            // R alone cannot take off. Space releases the deck.
            ship.Step(Dt, Thrust(0f, 1f, 0f));
            Assert.IsTrue(ship.IsLanded);
            ship.Step(Dt, new ShipInput { LandingPressed = true });
            Assert.IsFalse(ship.IsLanded);
            Assert.IsNull(ship.transform.parent, "이륙하면 부모를 푼다");
            Run(ship, 1f, Thrust(0f, 1f, 0f));
            Assert.Greater(ship.Altitude, deck + 5f);
            Metric.Log($"건조소 갑판: 착륙하면 갑판 높이 {deck}m 에 놓이고, 위로 추력하면 이륙한다 (부모를 푼다)");
        }

        // ── 착륙 다리 ───────────────────────────────────────────

        static float LowestY(Spaceship ship)
        {
            float lowest = float.MaxValue;
            foreach (Transform node in ship.GearNodes)
            {
                foreach (Renderer r in node.GetComponentsInChildren<Renderer>())
                {
                    if (r.enabled) lowest = Mathf.Min(lowest, r.bounds.min.y);
                }
            }
            return lowest;
        }

        [Test]
        public void TheLandingGear_DeploysBelowSixtyMeters_RetractsAboveEightyFive_AndFoldingLiftsTheFeet()
        {
            Spaceship ship = BuildShip(out _, out _);
            Assert.AreEqual(3, ship.GearNodes.Length, "다리 3개");
            var far = new DVec3(30000.0, 0.0, 0.0);
            ship.BeginFlight(far, Vector3.zero, Quaternion.identity);
            float deployed = LowestY(ship);
            Run(ship, Cfg.gearFoldSeconds + 0.2f, default);
            Assert.AreEqual(0f, ship.GearDeploy, 1e-3f, "천체에서 멀면 접힌다");
            float folded = LowestY(ship);
            Assert.Greater(folded, deployed + 0.5f, "접으면 발이 올라간다 (펼친 최저점 " + deployed.ToString("F2") + " -> 접은 최저점 " + folded.ToString("F2") + ")");

            // 천체 가까이(고도 40m)에서 펼친다
            ship.BeginFlight(Above(world.Planet, Vector3.up, 40f), Vector3.zero, Upright(Vector3.up));
            Run(ship, Cfg.gearFoldSeconds + 0.2f, default);
            Assert.AreEqual(1f, ship.GearDeploy, 1e-3f, "고도 40m: 펼친다");

            // 경계 사이(60 ~ 85m): 지금 상태를 유지한다 (펼친 채 70m 에서 가만히)
            ship.BeginFlight(Above(world.Planet, Vector3.up, 70f), Vector3.zero, Upright(Vector3.up));
            Run(ship, 1f, default);
            Assert.AreEqual(1f, ship.GearDeploy, 1e-3f, "60~85m 사이에서는 펼친 채 유지");
            ship.BeginFlight(Above(world.Planet, Vector3.up, 95f), Vector3.zero, Upright(Vector3.up));
            Run(ship, Cfg.gearFoldSeconds + 0.2f, default);
            Assert.AreEqual(0f, ship.GearDeploy, 1e-3f, "85m 위: 접는다");
            Metric.Log($"착륙 다리: 천체 가까이(60m 아래)에서 펼치고 85m 위에서 접는다 (60~85m 는 유지), 접으면 발 최저점이 {deployed:F2} -> {folded:F2}m");
        }

        // ── 주차 · 세계 경계 · 건물 · 카메라 ─────────────────────

        [Test]
        public void AShipParkedOnAnOrbitingAsteroid_KeepsItsPlaceForTwentySeconds_WhileTheAsteroidMoves()
        {
            Spaceship ship = BuildShip(out _, out _);
            Asteroid l1 = world.AsteroidNamed("L1");
            Vector3 up = (l1.transform.rotation * Vector3.up).normalized;   // 소행성 로컬 위쪽 = 지금 월드에서 이 방향
            ship.PlaceLanded(l1, l1.Center + up * l1.Radius, Upright(up));
            Vector3 localBefore = l1.transform.InverseTransformPoint(ship.transform.position);
            Vector3 worldBefore = ship.transform.position;
            for (int i = 0; i < 1200; i++) world.StepFrame(Dt);   // 20초
            Vector3 localAfter = l1.transform.InverseTransformPoint(ship.transform.position);
            Assert.Less(Vector3.Distance(localBefore, localAfter), 1e-3f, "소행성 로컬 위치 유지");
            Assert.Greater(Vector3.Distance(worldBefore, ship.transform.position), 600f, "소행성이 약 890m(44.5 m/s x 20초) 움직였다");
            Assert.IsTrue(ship.IsLanded);
            // 이륙하면 그 지점의 소행성 속도를 이어받는다 (지표 기준 정지에서 시작)
            ship.Step(Dt, new ShipInput { LandingPressed = true });
            Assert.IsFalse(ship.IsLanded);
            Assert.Less(Vector3.Distance(ship.Velocity, l1.VelocityAt(ship.Position)), 0.01f, "이륙 직후 월드 속도 = 그 지점의 소행성 속도");
            Assert.Greater(ship.Velocity.magnitude, 30f, "소행성은 초속 수십 m 로 공전한다 (낮은 궤도 44.5 m/s)");
            Run(ship, 0.5f, Thrust(0f, 1f, 0f));   // 계속 위로 추력한다 (추력이 없으면 감속 보조가 제자리에 세워 다시 접지한다)
            Assert.AreSame(l1, ship.NearestBody, "소행성 근처");
            Assert.Greater(ship.Altitude, 1f, "떠올랐다");
            Assert.Less(ship.RelativeSpeed, 25f, "이륙 직후 지표 기준 속도는 작다 (소행성 공전 속도 44.5 m/s 를 이어받았다)");
            Metric.Log($"소행성 위 주차: 20초 동안 소행성이 {Vector3.Distance(worldBefore, ship.transform.position):F0}m 움직이는 동안 로컬 위치 변화 {Vector3.Distance(localBefore, localAfter):F5}m, 이륙 직후 지표 기준 속도 {ship.RelativeSpeed:F1} m/s");
        }

        [Test]
        public void TheWorldLimit_StopsTheShipFromLeavingTheFloatPrecisionRange()
        {
            Spaceship ship = BuildShip(out _, out _);
            ship.BeginFlight(new DVec3(Cfg.worldLimit - 10.0, 0.0, 0.0), new Vector3(300f, 0f, 0f), Quaternion.identity);
            Run(ship, 2f, Thrust(0f, 0f, 1f));
            double distance = ship.Position.Length;
            Assert.LessOrEqual(distance, Cfg.worldLimit + 0.01, "세계 경계 안");
            Assert.LessOrEqual(ship.Velocity.x, 0.5f, "밖으로 나가는 속도 성분은 없어진다");
        }

        [Test]
        public void ALandedShipBlocksNewBuildingsNearIt_FlyingReleasesPlacement_ButTheTurretHullStopsFlight()
        {
            Spaceship ship = BuildShip(out _, out _, 150f, 40f);   // 건조소 위의 우주선은 건조소 점유 안에 있다
            Vector3 dir = TestWorld.Dir(250f, -20f);
            Vector3 point = world.SurfacePoint(dir);
            ship.PlaceLanded(world.Planet, point, Upright(dir));
            float turretRadius = world.Gm.Buildings.FootprintOf(BuildingKind.Turret);
            float gap = world.Config.build.footprint.gap;
            float required = Cfg.footprintRadius + turretRadius + gap;
            Vector3 side = Vector3.Cross(dir, Vector3.up).normalized;
            Vector3 tooClose = world.SurfacePoint((dir + side * ((required - 0.5f) / world.Planet.Radius)).normalized);
            Vector3 farEnough = world.SurfacePoint((dir + side * ((required + 0.5f) / world.Planet.Radius)).normalized);
            Assert.IsTrue(world.Gm.Buildings.ShipBlocks(world.Planet, tooClose, turretRadius), "착륙한 우주선 점유 안");
            Assert.IsFalse(world.Gm.Buildings.ShipBlocks(world.Planet, farEnough, turretRadius), "점유 밖");
            Assert.IsFalse(world.Gm.Buildings.HasClearance(world.Planet, tooClose, turretRadius));
            Assert.IsTrue(world.Gm.Buildings.HasClearance(world.Planet, farEnough, turretRadius));

            // 날고 있으면 막지 않는다
            ship.BeginFlight(Above(world.Planet, dir, 100f), Vector3.zero, Upright(dir));
            Assert.IsFalse(world.Gm.Buildings.ShipBlocks(world.Planet, tooClose, turretRadius), "날고 있는 우주선은 자리를 막지 않는다");

            // Same approach to the turret's collider, now a solid obstacle.
            Turret turret = world.SpawnTurret(dir);
            Quaternion level = Upright(dir);
            Vector3 forward = level * Vector3.forward;
            DVec3 start = DVec3.From(turret.transform.position - forward * 12f + dir * 2f);
            ship.BeginFlight(start, Vector3.zero, level);
            for (int i = 0; i < 72 && ship.BounceCount == 0; i++) ship.Step(Dt, Thrust(0f, 0f, 1f));
            float passed = Vector3.Dot(ship.transform.position - turret.transform.position, forward);
            Assert.Less(passed, 0f, "포탑 중앙으로 뚫고 가지 않는다");
            Assert.AreEqual(1, ship.BounceCount);
            Assert.AreSame(turret, ship.LastImpactBuilding);
            Assert.Greater(ship.LastImpactSpeed, Cfg.impactSafeSpeed);
            Assert.AreEqual(ship.MaxHitPoints - (ship.LastImpactSpeed - Cfg.impactSafeSpeed) * Cfg.impactDamagePerSpeed, ship.HitPoints, .01f);
            Assert.AreEqual(0, ship.GetComponentsInChildren<Collider>(true).Length, "우주선에는 충돌체가 없다 (조준 · 사격 · 건설 광선을 막지 않는다)");
        }

        [Test]
        public void TheCameras_ChaseBehindAndAboveTheShip_AndTheCockpitViewSitsAtTheCockpitSocket()
        {
            Camera cam = world.CreateCamera();
            Spaceship ship = BuildShip(out _, out PlayerController player);
            player.transform.position = ship.BoardSocket.position + ship.transform.right * 2f;
            Assert.IsTrue(Ships.Board(player));
            ship.BeginFlight(Above(world.Planet, Vector3.up, 300f), Vector3.zero, Upright(Vector3.up));

            Ships.CockpitView = false;
            Ships.PlaceCamera(0.1f);
            Vector3 offset = cam.transform.position - ship.transform.position;
            Assert.Less(Vector3.Dot(offset, ship.transform.forward), -Cfg.chaseDistance * 0.9f, "기체 뒤");
            Assert.Greater(Vector3.Dot(offset, ship.transform.up), Cfg.chaseHeight * 0.9f, "기체 위");
            Assert.AreEqual(Cfg.chaseFov, cam.fieldOfView, 1e-3f);
            Assert.Greater(Vector3.Dot(cam.transform.forward, ship.transform.forward), 0.9f, "앞쪽을 본다");

            Ships.CockpitView = true;
            Ships.PlaceCamera(0.1f);
            Assert.Less(Vector3.Distance(cam.transform.position, ship.CockpitSocket.position), 0.01f, "조종석 소켓 위치");
            Assert.AreEqual(Cfg.cockpitFov, cam.fieldOfView, 1e-3f);
            Assert.Less(Quaternion.Angle(cam.transform.rotation, ship.transform.rotation), 0.01f, "기체 자세");

            // 지표 가까이에서 기수를 60도 들면 추적 카메라(기체 뒤 아래)가 지표 아래로 들어가려 한다: 지표 위 2m 로 올린다
            ship.BeginFlight(Above(world.Planet, Vector3.up, 3f), Vector3.zero, Upright(Vector3.up) * Quaternion.AngleAxis(-60f, Vector3.right));
            Assert.Greater((ship.transform.rotation * Vector3.forward).y, 0.8f, "기수가 위를 향한다");
            Ships.CockpitView = false;
            Ships.PlaceCamera(1f);
            Assert.GreaterOrEqual((cam.transform.position - world.Planet.Center).magnitude, world.Planet.Radius + 1.9f, "카메라는 지표 위 2m 보다 아래로 내려가지 않는다");
            Assert.Less((cam.transform.position - world.Planet.Center).magnitude, world.Planet.Radius + 2.5f, "정확히 지표 위 2m 로 올렸다 (기체 뒤 아래 19m 라면 지표 아래였다)");
        }

        [Test]
        public void Cancel_PutsAPilotedShipBack_WhenTheGameEndsOrRestarts()
        {
            Spaceship ship = BuildShip(out _, out PlayerController player);
            player.transform.position = ship.BoardSocket.position + ship.transform.right * 2f;
            Assert.IsTrue(Ships.Board(player));
            Ships.Cancel();
            Assert.IsFalse(Ships.IsPiloting, "착륙해 있으면 정상 하차");
            Assert.IsFalse(player.IsRiding);

            // 날고 있을 때: 우주선 바로 아래 지표에 내려놓는다
            player.transform.position = ship.BoardSocket.position + ship.transform.right * 2f;
            Assert.IsTrue(Ships.Board(player));
            ship.BeginFlight(Above(world.Planet, Vector3.up, 200f), Vector3.zero, Upright(Vector3.up));
            ship.Step(Dt, default);
            Ships.Cancel();
            Assert.IsFalse(Ships.IsPiloting);
            Assert.IsFalse(player.IsRiding);
            Assert.AreSame(world.Planet, player.CurrentBody);
            Assert.AreEqual(world.Planet.Radius, (player.transform.position - world.Planet.Center).magnitude, 3f, "지표에 내려선다 (우주선 바로 아래)");
        }
    }
}
