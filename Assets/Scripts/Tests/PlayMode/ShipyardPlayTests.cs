using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 우주선 건조소 · 조종 통합 시험 (3차 2단계). 2차 8단계의 로켓 시험 RocketFlightPlayTests 가 가지고 있던 다섯 시나리오가 우주선에도 그대로 이어지는 성질이라 여기서 다시 만들었다:
    /// (1) E 키 우선순위 (탑승 &gt; 건조소 건조 / 호출 &gt; 파편 줍기), (2) 행성이 죽으면 정리된다, (3) Cancel 이 Restart 가 하는 일이다, (4) 조종 중 입력 잠금, (5) 무적 (+ 새 규칙: 건조소가 부서지면 갑판 위 우주선은 지표로 내려앉는다).
    /// 우주선 자체의 비행 · 착륙 시험은 <see cref="SpaceshipPlayTests"/> 와 <see cref="SpaceshipScenarioPlayTests"/>.
    /// </summary>
    [TestFixture]
    public class ShipyardPlayTests
    {
        const float Dt = 1f / 60f;
        TestWorld world;

        [SetUp]
        public void SetUp()
        {
            world = TestWorld.Create(asteroids: true);
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            world.Dispose();
        }

        SpaceshipSystem Ships => world.Gm.Ships;
        SpaceshipConfig Cfg => world.Config.spaceship;

        /// <summary>건조소 + 플레이어를 놓고 우주선을 건조해 탑승시킨다 (프레임이 없는 시험용: 플레이어를 소켓 옆으로 옮긴다)</summary>
        Spaceship BuildAndBoard(out LaunchPad pad, out PlayerController player)
        {
            world.Planet.RotationSpeedDeg = 0f;
            pad = world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            player = world.SpawnPlayer(TestWorld.Dir(30.4f, 20f));
            TestWorld.Fund(world.Gm.Wallet, 1085, 1628); // one current-price ship for this interaction fixture
            Assert.IsTrue(Ships.UseShipyard(pad, player), "건조");
            Spaceship ship = Ships.Ship;
            player.transform.position = ship.BoardSocket.position + ship.transform.right * 2f;
            Assert.IsTrue(Ships.Board(player), "탑승");
            return ship;
        }

        // ── (1) E 키 우선순위 ──────────────────────────────────

        [UnityTest]
        public IEnumerator PressingE_BoardsFirst_ThenUsesTheAimedShipyard_ThenPicksUpDebris_AndEachOnlyOnce()
        {
            var input = new FakeInput();
            GameInput.Source = input;
            world.Planet.RotationSpeedDeg = 0f;
            TestWorld.Fund(world.Gm.Wallet, 1085, 1628); // E priority fixture must afford the actual ship
            PlayerController player = world.SpawnPlayer(Vector3.up);
            world.CreateCamera();
            // 건조소 충돌체는 갑판 높이(1.1m)까지만이라 눈높이 수평 시선은 갑판 위로 지나간다: 8도 내려다보면 정면 10m 의 갑판 윗면(앞 가장자리 약 2.5m 앞)에 맞는다
            player.GetComponent<PlayerCameraRig>().SetPitch(-8f);
            var interactor = player.GetComponent<PlayerInteractor>();
            Vector3 playerDir = (player.transform.position - world.Planet.Center).normalized;

            // 1) 건조소도 우주선도 없으면 E = 파편 줍기
            Vector3 right = player.transform.right;
            Debris first = Debris.Spawn(player.transform.position + right * 2f + player.transform.up * 0.3f, 25);
            for (int g = 0; g < 200 && !first.Landed; g++) first.Fall(0.02f);
            Assert.IsTrue(first.Landed, "구성: 파편이 플레이어 옆(5m 줍기 반경 안)에 놓였다");
            yield return null;
            yield return null;
            yield return null;
            Assert.Greater(interactor.NearbyDebrisCount, 0, "구성: 줍을 파편이 근처에 있다");
            int wallet = world.Gm.Wallet.Amount;
            input.InteractPressed = true;
            yield return null;
            input.InteractPressed = false;
            Assert.IsTrue(first.Collected, "건조소가 없으면 E = 파편 줍기");
            Assert.AreEqual(wallet + 25, world.Gm.Wallet.Amount);
            Assert.IsFalse(Ships.Exists);

            // 2) 건조소(정면 10m)를 바라보고 E = 우주선 건조 (옆의 파편은 줍지 않는다)
            LaunchPad pad = world.SpawnLaunchPad(world.Offset(playerDir, 10f, player.transform.forward));
            Debris second = Debris.Spawn(player.transform.position + right * 2f + player.transform.up * 0.3f, 25);
            for (int g = 0; g < 200 && !second.Landed; g++) second.Fall(0.02f);
            yield return null;
            yield return null;
            yield return null;
            Assert.AreSame(pad, interactor.AimedBuilding, "구성: 십자선이 건조소를 가리킨다");
            Assert.Greater(interactor.NearbyDebrisCount, 0, "구성: 줍을 파편도 근처에 있다");
            wallet = world.Gm.Wallet.Amount;
            input.InteractPressed = true;
            yield return null;
            input.InteractPressed = false;
            Assert.IsTrue(Ships.Exists, "건조소를 바라보고 E = 건조");
            Assert.AreEqual(wallet - Cfg.buildCost, world.Gm.Wallet.Amount, "자원 변화는 건조 비용뿐 (파편 +25 가 섞이지 않았다)");
            Assert.IsFalse(second.Collected, "같은 E 로 파편을 줍지 않는다");
            Assert.IsFalse(Ships.IsPiloting);

            // 2b) 우주선이 있어도 건조소를 바라보지 않고 탑승 소켓에서 5m 밖이면 E = 파편 줍기 (탑승이 E 를 가로채지 않는다)
            Spaceship ship = Ships.Ship;
            Assert.IsFalse(Ships.CanBoard(player, out float farDistance), "구성: 탑승 소켓에서 5m 밖 (" + farDistance.ToString("F1") + "m)");
            input.Look = new Vector2(90f / world.Config.player.mouseSensitivity, 0f);   // 한 프레임에 90도 돌아 건조소를 등진다
            yield return null;
            input.Look = Vector2.zero;
            yield return null;
            yield return null;
            Assert.IsNull(interactor.AimedBuilding, "구성: 이제 건조소를 바라보지 않는다");
            Assert.Greater(interactor.NearbyDebrisCount, 0, "구성: 줍을 파편이 근처에 있다");
            wallet = world.Gm.Wallet.Amount;
            input.InteractPressed = true;
            yield return null;
            input.InteractPressed = false;
            Assert.IsTrue(second.Collected, "건조소를 바라보지 않으면 우주선이 있어도 E = 파편 줍기");
            Assert.AreEqual(wallet + 25, world.Gm.Wallet.Amount);
            Assert.IsFalse(Ships.IsPiloting, "탑승하지 않았다");

            // 3) 우주선 탑승 소켓 5m 안이면 건조소를 바라보든 말든 E = 탑승이 먼저 (파편도 줍지 않는다)
            Vector3 beside = ship.BoardSocket.position + ship.transform.right * 2f;
            // 우주선은 갑판 위에 앉아 있다: 갑판 높이(1.1m)에 서야 한다 (지표 높이에 놓으면 갑판 콜라이더 안이라 밖으로 밀려난다)
            player.EnterBody(world.Planet, (beside - world.Planet.Center).normalized, Cfg.shipyardDeckHeight + 0.05f, Vector3.forward);
            Debris third = Debris.Spawn(player.transform.position + player.transform.right * 1.5f + player.transform.up * 0.3f, 25);
            for (int g = 0; g < 200 && !third.Landed; g++) third.Fall(0.02f);
            yield return null;
            yield return null;
            yield return null;
            Assert.IsTrue(Ships.CanBoard(player, out float distance), "구성: 탑승 소켓 5m 안 (" + distance.ToString("F1") + "m)");
            wallet = world.Gm.Wallet.Amount;
            input.InteractPressed = true;
            yield return null;
            input.InteractPressed = false;
            Assert.IsTrue(Ships.IsPiloting, "탑승 거리 안의 E = 탑승");
            Assert.IsTrue(player.IsRiding);
            Assert.IsFalse(third.Collected, "탑승한 E 로 파편을 줍지 않는다");
            Assert.AreEqual(wallet, world.Gm.Wallet.Amount);

            // 4) 착륙한 채로 E = 하차 (같은 프레임에 다시 탑승하지 않는다)
            input.InteractPressed = true;
            yield return null;
            input.InteractPressed = false;
            Assert.IsFalse(Ships.IsPiloting, "착륙해 있을 때 E = 하차");
            Assert.IsFalse(player.IsRiding);
            yield return null;
            Assert.IsFalse(Ships.IsPiloting, "그 E 가 다시 탑승으로 이어지지 않았다");
            Metric.Log("E 키 우선순위(실제 루프): 건조소 없음 = 파편 줍기 / 건조소 조준 = 건조(파편 그대로) / 소켓 5m 안 = 탑승(파편 그대로) / 착륙 중 E = 하차(다시 탑승하지 않음)");
        }

        // ── (2) 행성이 죽으면 정리된다 ──────────────────────────

        [Test]
        public void WhenThePlanetDies_ARiderIsSetDown_NothingIsRefunded_AndBuildingCallingAndBoardingAreRefused()
        {
            Spaceship ship = BuildAndBoard(out LaunchPad pad, out PlayerController player);
            Assert.IsTrue(Ships.IsPiloting);
            int wallet = world.Gm.Wallet.Amount;

            world.Planet.SetLife(0f);
            Assert.AreEqual(GameState.GameOver, world.Gm.State);
            Assert.IsFalse(Ships.IsPiloting, "게임 오버: 조종이 정리된다");
            Assert.IsFalse(player.IsRiding, "플레이어는 우주선에서 내려 있다 (입력 잠금이 풀린다)");
            Assert.IsFalse(world.Gm.ModalOpen);
            Assert.AreEqual(wallet, world.Gm.Wallet.Amount, "건조 비용은 돌려주지 않는다");
            Assert.AreSame(world.Planet, player.CurrentBody, "착륙해 있던 우주선에서 정상 하차");

            // 게임 오버에서는 건조 · 호출 · 탑승이 거부된다
            Assert.IsFalse(Ships.UseShipyard(pad, player), "건조 / 호출 거부");
            player.transform.position = ship.BoardSocket.position + ship.transform.right * 2f;
            Assert.IsFalse(Ships.CanBoard(player, out _), "탑승 거리 안이라도 게임 오버에서는 탑승할 수 없다");
            Assert.IsFalse(Ships.Board(player));
            Assert.AreEqual(wallet, world.Gm.Wallet.Amount);
        }

        [Test]
        public void WhenThePlanetDiesWhileFlying_TheRiderIsSetDownOnTheGroundBelowTheShip()
        {
            Spaceship ship = BuildAndBoard(out _, out PlayerController player);
            var up = TestWorld.Dir(30f, 20f);
            ship.BeginFlight(world.Planet.CenterExact + DVec3.From(up) * (double)(world.Planet.Radius + 200f), Vector3.zero, SphereMath.SurfaceRotation(up, Vector3.forward));
            ship.Step(Dt, default);

            world.Planet.SetLife(0f);
            Assert.IsFalse(Ships.IsPiloting);
            Assert.IsFalse(player.IsRiding);
            Assert.AreSame(world.Planet, player.CurrentBody);
            Assert.Less(player.Altitude, 3f, "우주선 바로 아래 지표에 내려선다 (고도 200m 에서 떨어뜨리지 않는다)");
        }

        // ── (3) Cancel 이 Restart 가 하는 일이다 ───────────────

        [Test]
        public void Cancel_IsWhatRestartDoes_ItEndsPilotingAndLeavesNothingBehind_ItIsSafeTwice_AndTheShipCanBeBoardedAgain()
        {
            Spaceship ship = BuildAndBoard(out _, out PlayerController player);
            Assert.IsTrue(Ships.IsPiloting);

            Ships.Cancel();
            Assert.IsFalse(Ships.IsPiloting, "조종이 끝났다");
            Assert.IsFalse(player.IsRiding);
            Assert.IsFalse(world.Gm.ModalOpen);
            int wallet = world.Gm.Wallet.Amount;

            Ships.Cancel();   // 두 번째는 아무것도 바꾸지 않는다
            Assert.IsFalse(Ships.IsPiloting);
            Assert.IsFalse(player.IsRiding);
            Assert.AreEqual(wallet, world.Gm.Wallet.Amount);

            // 새로 시작한 것처럼 다시 탑승할 수 있다
            player.transform.position = ship.BoardSocket.position + ship.transform.right * 2f;
            Assert.IsTrue(Ships.Board(player), "다시 탑승");
            Assert.IsTrue(Ships.IsPiloting);
            Assert.IsTrue(player.IsRiding);
            Assert.AreEqual(1, Ships.BuildCount, "다시 짓지 않았다");
        }

        // ── (4) 조종 중 입력 잠금 ──────────────────────────────

        [Test]
        public void WhileRiding_WalkingDoesNothing_TheMouseTurnsTheShipNotThePlayer_AndStepOutGivesTheControlsBack()
        {
            Spaceship ship = BuildAndBoard(out LaunchPad pad, out PlayerController player);
            Assert.IsTrue(player.IsRiding);
            Assert.IsNull(player.CurrentBody, "탑승 중에는 어느 천체에도 서 있지 않다");

            // 걷기 + 점프 입력은 위치를 바꾸지 않는다
            Vector3 position = player.transform.position;
            for (int i = 0; i < 100; i++) player.Step(0.1f, Vector2.up, true, 0f);
            Assert.Less(Vector3.Distance(player.transform.position, position), 1e-4f, "탑승 중 걷기 · 점프 입력은 먹지 않는다");
            Assert.IsNull(player.CurrentBody);

            // 마우스(시점 입력)는 우주선 자세를 돌린다. 플레이어는 조종석에 붙어 기체 자세를 그대로 따른다
            var up = TestWorld.Dir(30f, 20f);
            ship.BeginFlight(world.Planet.CenterExact + DVec3.From(up) * (double)(world.Planet.Radius + 300f), Vector3.zero, SphereMath.SurfaceRotation(up, Vector3.forward));
            Quaternion before = ship.transform.rotation;
            for (int i = 0; i < 60; i++) Ships.Tick(Dt, new ShipInput { LookDegrees = new Vector2(1f, 0f) });
            Assert.Greater(Quaternion.Angle(before, ship.transform.rotation), 10f, "마우스 입력 -> 기체가 돌았다");
            Assert.Less(Vector3.Distance(player.transform.position, ship.CockpitSocket.position), 1e-3f, "탑승자는 조종석을 따라간다");
            Assert.Less(Quaternion.Angle(player.transform.rotation, ship.transform.rotation), 0.01f, "탑승자 자세 = 기체 자세");

            // 착륙해서 하차하면 그 순간 컨트롤이 돌아온다
            // (건조소 갑판 위에 내린다: 갑판 콜라이더(0~1.1m) 안에 지표 높이로 내리면 플레이어가 침투 해소로 밀려나 이동 단정이 우연히 맞는다)
            ship.PlaceLanded(world.Planet, pad.transform.position + pad.transform.up * Cfg.shipyardDeckHeight, pad.transform.rotation);
            Assert.IsTrue(player.IsRiding, "착륙만으로는 풀리지 않는다 (하차해야 한다)");
            Assert.IsTrue(Ships.Disembark());
            Assert.IsFalse(player.IsRiding);
            Assert.AreSame(world.Planet, player.CurrentBody);
            Assert.Less(player.Altitude, Cfg.shipyardDeckHeight + 0.5f, "내린 곳은 갑판 위 (소켓 높이)");
            Vector3 standing = player.transform.position;
            for (int i = 0; i < 20; i++) player.Step(0.1f, Vector2.up, false, 0f);
            Assert.Greater(Vector3.Distance(player.transform.position, standing), 1f, "하차한 뒤에는 걷기 입력이 먹는다");
        }

        // ── 긴 프레임 ────────────────────────────────────────

        [UnityTest]
        public IEnumerator ALongFrame_IsSolvedWithTheRealTime_SoAHoveringShipKeepsItsPlaceOverTheSpinningSurface()
        {
            // 천체(행성 자전 · 소행성 공전)는 실제 Time.deltaTime 만큼 움직인다. 우주선이 0.05초로 잘린 시간만 풀면 20fps 아래에서 지표를 따라가지 못하고 프레임마다 뒤처진다 (독립 검토에서 발견).
            Spaceship ship = BuildAndBoard(out _, out _);
            world.Planet.RotationSpeedDeg = 0.8f;   // 실제 게임의 자전 (적도 지표 약 84 m/s)
            GameInput.Source = new FakeInput();      // 입력 없음: 감속 보조로 지표 위에 제자리에 뜬다
            Vector3 equator = Vector3.Cross(world.Planet.Axis, Vector3.forward).normalized;
            DVec3 start = world.Planet.CenterExact + DVec3.From(equator) * (double)(world.Planet.Radius + 100f);
            ship.BeginFlight(start, world.Planet.VelocityAt(start), SphereMath.SurfaceRotation(equator, Vector3.forward));
            Vector3 localBefore = world.Planet.transform.InverseTransformPoint(ship.transform.position);

            Time.captureDeltaTime = 0.2f;   // 프레임마다 0.2초 (5fps): 예전에는 프레임마다 지표보다 12.6m 씩 뒤처졌다
            for (int i = 0; i < 15; i++) yield return null;
            Time.captureDeltaTime = 0f;

            Vector3 localAfter = world.Planet.transform.InverseTransformPoint(ship.transform.position);
            float drift = Vector3.Distance(localBefore, localAfter);
            Assert.Less(drift, 1.5f, "3초(15프레임) 뒤에도 지표 위 같은 자리 (지표 기준 이동 " + drift.ToString("F2") + "m)");
            Assert.Less(ship.RelativeSpeed, 1f, "지표 기준 속도는 0 에 가깝다");
            Assert.AreEqual(100f, ship.Altitude, 2f, "높이도 그대로");
            Metric.Log($"긴 프레임(0.2초 x 15): 자전하는 행성 위 100m 에 뜬 우주선이 지표 기준 {drift:F3}m 만 움직임 (지표 속도 {world.Planet.VelocityAt(start).magnitude:F0} m/s), 상대 속도 {ship.RelativeSpeed:F2} m/s, 고도 {ship.Altitude:F1}m");
        }

        // ── (5) 무적 · 건조소가 부서지면 ────────────────────────

        [Test]
        public void NothingCanDamageTheRiderOrTheShip_MeteorsOnlyBreakBuildingsAndThePlanet()
        {
            Spaceship ship = BuildAndBoard(out LaunchPad pad, out PlayerController player);
            Assert.IsNull(player.GetComponent<IDamageable>(), "플레이어에게는 피해 대상이 없다");
            Assert.IsNull(player.GetComponentInChildren<IDamageable>(true));
            Assert.IsNull(ship.GetComponentInChildren<IDamageable>(true), "우주선은 건물이 아니고 피해 대상도 아니다");
            Assert.IsEmpty(ship.GetComponentsInChildren<Collider>(true), "우주선에는 콜라이더가 없다");

            // 날고 있는 우주선 바로 아래의 건조소 위로 운석이 떨어진다: 건조소만 부서지고 우주선 · 조종 · 행성 생명력은 그대로다
            var up = TestWorld.Dir(30f, 20f);
            ship.BeginFlight(world.Planet.CenterExact + DVec3.From(up) * (double)(world.Planet.Radius + 30f), Vector3.zero, SphereMath.SurfaceRotation(up, Vector3.forward));
            float life = world.Planet.Life;
            int destroyedBefore = world.Gm.Stats.BuildingsDestroyed;
            int resolved = ImpactResolver.Resolve(world.Planet, ship.transform.position, 100f, 0f);
            Assert.AreEqual(1, resolved, "반경 100m 안의 건물은 건조소 하나");
            Assert.IsTrue(pad.IsDestroyed);
            Assert.AreEqual(destroyedBefore + 1, world.Gm.Stats.BuildingsDestroyed);
            Assert.IsTrue(Ships.Exists, "우주선은 건조소 소유가 아니라 남는다");
            Assert.IsTrue(Ships.IsPiloting, "조종 상태는 그대로");
            Assert.AreEqual(life, world.Planet.Life, 1e-4f, "행성 생명력도 그대로");
            Assert.AreEqual(GameState.Playing, world.Gm.State);
        }

        [Test]
        public void WhenTheShipyardUnderALandedShipIsDestroyed_TheShipSettlesOntoTheGround_AndStaysUsable()
        {
            world.Planet.RotationSpeedDeg = 0f;
            LaunchPad pad = world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            PlayerController player = world.SpawnPlayer(TestWorld.Dir(30.4f, 20f));
            TestWorld.Fund(world.Gm.Wallet, 1085, 1628); // one current-price ship for this interaction fixture
            Assert.IsTrue(Ships.UseShipyard(pad, player));
            Spaceship ship = Ships.Ship;
            float onDeck = (ship.transform.position - world.Planet.Center).magnitude - world.Planet.Radius;
            Assert.AreEqual(Cfg.shipyardDeckHeight, onDeck, 0.02f, "구성: 갑판 높이에 앉아 있다");

            pad.Break();
            float onGround = (ship.transform.position - world.Planet.Center).magnitude - world.Planet.Radius;
            Assert.AreEqual(0f, onGround, 0.02f, "갑판이 사라지면 지표로 내려앉는다");
            Assert.IsTrue(ship.IsLanded);
            Assert.AreSame(world.Planet, ship.LandedBody);
            Assert.IsTrue(Ships.Exists);

            // 지표에서 계속 쓸 수 있다: 탑승해서 이륙한다
            player.transform.position = ship.BoardSocket.position + ship.transform.right * 2f;
            Assert.IsTrue(Ships.Board(player));
            for (int i = 0; i < 60; i++) Ships.Tick(Dt, new ShipInput { LandingPressed = i == 0, Thrust = new Vector3(0f, 1f, 0f) });
            Assert.IsFalse(ship.IsLanded, "이륙했다");
            Assert.Greater(ship.Altitude, 5f);
        }
    }
}
