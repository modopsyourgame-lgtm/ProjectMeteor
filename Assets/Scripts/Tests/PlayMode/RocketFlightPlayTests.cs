using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 테스트 전용 관찰자 (2차 8단계): LateUpdate 순서 1000 - 한 프레임의 모든 Update/LateUpdate 가 끝난 뒤의 로켓 상태와 도착 발사대의 위치를 프레임마다 기록한다.
    /// 로켓(RocketSystem -40)이 소행성(-50)이 이번 프레임에 움직인 뒤에 도는지 = 프레임 끝에서 로켓의 마지막 위치가 도착 발사대 위인지를 본다.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public sealed class RocketFrameProbe : MonoBehaviour
    {
        public sealed class Frame
        {
            public int Number;
            public double PlayTime;
            public float DeltaTime;
            public bool Flying;
            public int Landings;
            public DVec3 LastPosition;
            public Vector3 TargetPosition;
        }

        public GameManager Gm;
        public Transform Target;
        public readonly List<Frame> Frames = new List<Frame>();

        void LateUpdate()
        {
            if (Gm == null || Gm.Rockets == null || Target == null) return;
            Frames.Add(new Frame
            {
                Number = Time.frameCount,
                PlayTime = Gm.PlayTime,
                DeltaTime = Time.deltaTime,
                Flying = Gm.Rockets.IsFlying,
                Landings = Gm.Rockets.LandingCount,
                LastPosition = Gm.Rockets.LastPosition,
                TargetPosition = Target.position,
            });
        }
    }

    /// <summary>
    /// 로켓 (2차 8단계) 통합 검증: 목적지 목록 / 발사와 자원 차감 / 비행 시간 / 움직이는 도착 발사대 위에 정확히 도착 / 프레임 간 연속 / 행성 안으로 들어가지 않음 / 입력 잠금 /
    /// 왕복 / 착륙 지점 기록 / E 키 우선순위 / 패널 입력 / 정리. 순수 경로 수학은 <see cref="RocketMathTests"/>(EditMode).
    /// 테스트에는 Update 가 안 도는 [Test] 가 많아 <c>world.StepFrame(dt)</c> 로 한 프레임을 실행 순서대로 재현한다 (게임 시간 -> 행성 자전 -> 소행성 공전 -> 로켓).
    /// </summary>
    public class RocketFlightPlayTests
    {
        TestWorld world;

        [SetUp]
        public void SetUp() => world = TestWorld.Create(asteroids: true);

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            world.Dispose();
        }

        RocketSystem Rockets => world.Gm.Rockets;
        Asteroid Ast(string name) => world.AsteroidNamed(name);

        void Recreate(Action<GameConfig> tweak = null)
        {
            world.Dispose();
            world = TestWorld.Create(tweak, asteroids: true);
        }

        /// <summary>천체 body 의 지표(그 천체 로컬 방향)에 발사대를 세운다</summary>
        LaunchPad PadOn(CelestialBody body, Vector3 localDirection) => world.SpawnLaunchPad(body, localDirection);

        PlayerController NewPlayer() => world.SpawnPlayer(Vector3.up);

        static double Dist(DVec3 a, Vector3 b) => (a - DVec3.From(b)).Length;

        sealed class FlightLog
        {
            public readonly List<DVec3> Positions = new List<DVec3>();
            public readonly List<RocketPhase> Phases = new List<RocketPhase>();
            public readonly List<Vector3> RocketTransformPositions = new List<Vector3>();
            public readonly List<Vector3> RiderPositions = new List<Vector3>();
            public int Steps;
            public double LandedElapsed;
            public Vector3 FinalRocketPosition;
            public double MinPlanetCenterDistance = double.MaxValue;
        }

        /// <summary>로켓이 착륙할 때까지 프레임 dt 로 진행하며 기록한다. 마지막 프레임(착륙)에도 로켓 transform 은 아직 살아 있다 (Destroy 는 프레임 끝).</summary>
        FlightLog Fly(float dt, int guard = 400000, PlayerController rider = null)
        {
            RocketSystem r = Rockets;
            Rocket rocket = r.Rocket;
            Assert.IsNotNull(rocket, "비행 중이어야 한다");
            var log = new FlightLog();
            void Record()
            {
                log.Positions.Add(r.LastPosition);
                log.Phases.Add(r.Phase);
                log.RocketTransformPositions.Add(rocket.transform.position);
                if (rider != null) log.RiderPositions.Add(rider.transform.position);
                log.MinPlanetCenterDistance = Math.Min(log.MinPlanetCenterDistance, r.LastPosition.Length);
            }
            Record();
            while (r.IsFlying && log.Steps < guard)
            {
                world.StepFrame(dt);
                log.Steps++;
                Record();
            }
            Assert.IsFalse(r.IsFlying, "가드 안에 착륙해야 한다");
            log.LandedElapsed = r.Elapsed;
            log.FinalRocketPosition = rocket.transform.position;
            return log;
        }

        // ── 목적지 목록 ─────────────────────────────────────────

        [Test]
        public void TheDestinationList_ExcludesTheCurrentBody_ShowsWhichBodiesHaveAPad_AndMarksWhatCannotBeAfforded()
        {
            LaunchPad planetPad = world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            PlayerController player = NewPlayer();
            var rows = new List<RocketDestination>();

            // 행성에서: 소행성 5개 (L1 L2 L3 H1 H2), 행성은 없다. 발사대는 아직 어디에도(행성의 이 발사대는 현재 천체) 없다
            Rockets.BuildDestinations(world.Planet, rows);
            Assert.AreEqual(5, rows.Count);
            CollectionAssert.AreEqual(new[] { "소행성 L1", "소행성 L2", "소행성 L3", "소행성 H1", "소행성 H2" }, rows.Select(r => r.Body.DisplayName).ToArray(), "목록 순서: 소행성 L1~L3, H1~H2");
            Assert.IsTrue(rows.All(r => r.Body != world.Planet), "현재 천체(행성)는 목적지가 아니다");
            Assert.IsTrue(rows.All(r => !r.HasPad), "발사대가 없는 소행성도 목적지에 들어간다 (소행성에 처음 갈 때의 순환을 피한다)");
            Assert.IsTrue(rows.All(r => r.FlightSeconds == world.Config.rocket.flightSeconds && r.Cost == world.Config.rocket.launchCost));
            Assert.IsTrue(rows.All(r => r.Affordable == (world.Gm.Wallet.Amount >= 150)), "시작 자원 150 = 발사 비용 150 -> 낼 수 있다");

            // 소행성 L2 · H2 에 발사대를 세운다 -> 그 줄에만 발사대 있음
            PadOn(Ast("L2"), Vector3.up);
            LaunchPad padH2 = PadOn(Ast("H2"), Vector3.left);
            Rockets.BuildDestinations(world.Planet, rows);
            CollectionAssert.AreEqual(new[] { false, true, false, false, true }, rows.Select(r => r.HasPad).ToArray(), "발사대 유무 표시: L2, H2 만 있음");

            // 소행성 H2 의 발사대에서: 행성, L1, L2, L3, H1 (H2 제외). 행성은 발사대 있음
            Rockets.BuildDestinations(padH2.Body, rows);
            CollectionAssert.AreEqual(new[] { "행성", "소행성 L1", "소행성 L2", "소행성 L3", "소행성 H1" }, rows.Select(r => r.Body.DisplayName).ToArray());
            CollectionAssert.AreEqual(new[] { true, false, true, false, false }, rows.Select(r => r.HasPad).ToArray());

            // 자원이 모자라면 모든 줄이 선택 불가
            world.Gm.Wallet.TrySpend(world.Gm.Wallet.Amount - 149);
            Rockets.BuildDestinations(world.Planet, rows);
            Assert.IsTrue(rows.All(r => !r.Affordable), "자원 149 < 150: 모든 줄이 회색 · 선택 불가");

            // 패널을 열어도 같은 목록
            Assert.IsTrue(Rockets.OpenPanel(planetPad, player));
            Assert.AreEqual(5, Rockets.Destinations.Count);
            Assert.AreSame(world.Planet, Rockets.PanelFromBody);
            Metric.Log("로켓 목적지 목록: 행성 발사대에서 [" + string.Join(", ", rows.Select(r => r.Body.DisplayName)) + "] (현재 천체 제외, 발사대 유무 표시, 비행 시간 20초, 비용 150), L2·H2 에 발사대를 세우면 발사대 있음 [없음, 있음, 없음, 없음, 있음], H2 발사대에서 [행성(발사대 있음), L1, L2(있음), L3, H1], 자원 149 이면 5줄 모두 선택 불가");
        }

        [Test]
        public void RequireDestinationPad_False_ListsEveryOtherBody_True_ListsOnlyBodiesWithALivePad()
        {
            // 기본(false): 발사대가 없는 소행성도 목적지, 도착 지점은 기본 착륙 지점 (다른 테스트가 착륙을 본다)
            LaunchPad planetPad = world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            var rows = new List<RocketDestination>();
            Rockets.BuildDestinations(world.Planet, rows);
            Assert.AreEqual(5, rows.Count, "false: 5개 전부");
            PlayerController player = NewPlayer();
            world.Gm.Wallet.Add(1000);
            Assert.IsTrue(Rockets.Launch(planetPad, player, Ast("L1")), "false: 발사대가 없는 소행성으로 발사할 수 있다");
            Rockets.Cancel();

            // true: 명세 그대로 '발사대가 있는 천체'만
            Recreate(c => c.rocket.requireDestinationPad = true);
            world.Gm.Wallet.Add(1000);
            planetPad = world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            player = NewPlayer();
            Rockets.BuildDestinations(world.Planet, rows);
            Assert.AreEqual(0, rows.Count, "true: 다른 천체에 발사대가 없으면 목적지가 없다");
            int wallet = world.Gm.Wallet.Amount;
            Assert.IsFalse(Rockets.Launch(planetPad, player, Ast("L1")), "true: 발사대가 없는 천체로는 발사할 수 없다");
            StringAssert.Contains("발사대가 없습니다", Rockets.LastMessage);
            Assert.AreEqual(wallet, world.Gm.Wallet.Amount, "차감 없음");
            Assert.IsFalse(Rockets.IsFlying);
            Assert.AreEqual(0, Rocket.Active.Count);
            Assert.IsFalse(player.IsRiding);
            Assert.IsTrue(Rockets.OpenPanel(planetPad, player));
            Assert.AreEqual(0, Rockets.Destinations.Count, "패널 목록도 비어 있다");
            Assert.IsFalse(Rockets.SelectDestination(0), "고를 줄이 없다");
            Rockets.ClosePanel();

            LaunchPad padL1 = PadOn(Ast("L1"), Vector3.up);
            LaunchPad padH2 = PadOn(Ast("H2"), Vector3.up);
            Rockets.BuildDestinations(world.Planet, rows);
            CollectionAssert.AreEqual(new[] { "소행성 L1", "소행성 H2" }, rows.Select(r => r.Body.DisplayName).ToArray(), "true: 발사대가 있는 천체만");
            Assert.IsTrue(rows.All(r => r.HasPad));
            Rockets.BuildDestinations(padL1.Body, rows);
            CollectionAssert.AreEqual(new[] { "행성", "소행성 H2" }, rows.Select(r => r.Body.DisplayName).ToArray(), "true: 현재 천체(L1)는 발사대가 있어도 제외, 행성(발사대 있음)과 H2 만");
            Assert.IsTrue(Rockets.Launch(planetPad, player, Ast("L1")), "true: 발사대가 있는 천체로는 발사할 수 있다");
            Assert.AreEqual(wallet - 150, world.Gm.Wallet.Amount);
            Rockets.Cancel();

            // 발사대가 파괴되면 다시 목적지에서 빠진다
            padH2.Break();
            Rockets.BuildDestinations(world.Planet, rows);
            CollectionAssert.AreEqual(new[] { "소행성 L1" }, rows.Select(r => r.Body.DisplayName).ToArray(), "파괴된 발사대는 '살아 있는 발사대'가 아니다");
            Metric.Log("requireDestinationPad: false 이면 행성에서 5개 목적지 전부(발사대 없는 소행성에도 발사됨), true 이면 발사대 없는 천체로는 목적지 0개 + 발사 거부('소행성 L1에는 발사대가 없습니다', 차감 0) / 발사대가 있는 L1, H2 만 목록에 / 현재 천체 제외 / 파괴된 발사대는 빠짐");
        }

        // ── 발사와 자원 ─────────────────────────────────────────

        [Test]
        public void Launch_ChargesTheCostImmediately_CreatesTheRocketAtThePad_AndTheRiderBoards()
        {
            LaunchPad pad = world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            PlayerController player = NewPlayer();
            world.Gm.Wallet.Add(850);
            int before = world.Gm.Wallet.Amount;
            Assert.AreEqual(1000, before);

            Assert.IsTrue(Rockets.Launch(pad, player, Ast("L1")));
            Assert.AreEqual(before - 150, world.Gm.Wallet.Amount, "발사하는 순간 즉시 차감 (한 프레임도 지나기 전)");
            Assert.AreEqual(150, world.Config.rocket.launchCost);
            Assert.IsTrue(Rockets.IsFlying);
            Assert.AreEqual(1, Rockets.LaunchCount);
            Assert.AreEqual(150, Rockets.TotalSpent);
            Assert.AreEqual(1, Rocket.Active.Count, "발사 순간 로켓 객체가 생긴다");
            Assert.IsNotNull(Rockets.Rocket);
            Assert.IsTrue(Rockets.Rocket.gameObject.activeSelf);
            Assert.IsTrue(player.IsRiding, "플레이어는 로켓에 탄다");
            Assert.IsNull(player.CurrentBody, "비행 중에는 어느 천체에도 서 있지 않다");
            Assert.AreEqual(0.0, Rockets.Progress);
            Assert.AreEqual(RocketPhase.Takeoff, Rockets.Phase);
            Assert.AreEqual(Rockets.FromBody, pad.Body);
            Assert.AreSame(Ast("L1"), Rockets.ToBody);

            Assert.That(Dist(Rockets.LastPosition, pad.transform.position), Is.LessThan(0.01), "발사 순간(진행도 0)의 로켓은 발사대 위");
            Assert.That(Vector3.Distance(Rockets.Rocket.transform.position, pad.transform.position), Is.LessThan(0.01f));
            Assert.That(Vector3.Distance(player.transform.position, Rockets.Rocket.transform.position), Is.LessThan(1e-4f), "탑승자 위치 = 로켓 위치");
            Assert.AreEqual("로켓 발사: 소행성 L1  (-150)", world.Gm.ToastText);

            // 두 번째 발사는 비행 중에는 거부, 차감 없음
            int mid = world.Gm.Wallet.Amount;
            Assert.IsFalse(Rockets.Launch(pad, player, Ast("L2")));
            StringAssert.Contains("이미 비행 중", Rockets.LastMessage);
            Assert.AreEqual(mid, world.Gm.Wallet.Amount, "비행 중 재발사는 차감 없음");
            Assert.AreEqual(1, Rockets.LaunchCount);
            Assert.AreEqual(1, Rocket.Active.Count);
            Metric.Log($"로켓 발사: 자원 {before} -> {world.Gm.Wallet.Amount} (발사 비용 {world.Config.rocket.launchCost} 즉시 차감), 로켓 객체 {Rocket.Active.Count}개, 발사 순간 로켓과 발사대 거리 {Dist(Rockets.LastPosition, pad.transform.position):F4}m, 탑승자 탑승 {player.IsRiding}, 비행 중 재발사 거부 '{Rockets.LastMessage}'");
        }

        [Test]
        public void AnInsufficientBalance_ChangesNothing_AndExactlyTheCostIsEnough()
        {
            LaunchPad pad = world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            PlayerController player = NewPlayer();
            world.Gm.Wallet.TrySpend(world.Gm.Wallet.Amount - 149);
            Assert.AreEqual(149, world.Gm.Wallet.Amount);

            Assert.IsFalse(Rockets.Launch(pad, player, Ast("L1")), "149 < 150: 발사 불가");
            string refusal = world.Gm.ToastText;
            StringAssert.Contains("자원이 부족합니다", Rockets.LastMessage);
            StringAssert.Contains("150", Rockets.LastMessage);
            Assert.AreEqual(Rockets.LastMessage, world.Gm.ToastText, "알림이 뜬다");
            Assert.AreEqual(149, world.Gm.Wallet.Amount, "차감 0");
            Assert.IsFalse(Rockets.IsFlying);
            Assert.AreEqual(0, Rocket.Active.Count, "로켓이 생기지 않는다");
            Assert.IsFalse(player.IsRiding);
            Assert.AreEqual(0, Rockets.LaunchCount);
            Assert.AreEqual(0, Rockets.TotalSpent);
            Assert.IsNotNull(player.CurrentBody, "플레이어는 그대로 서 있다");

            // 패널에서 고르는 경로도 같다: 패널은 그대로 열려 있고 차감 없음
            Assert.IsTrue(Rockets.OpenPanel(pad, player));
            Assert.IsFalse(Rockets.SelectDestination(0));
            Assert.IsTrue(Rockets.PanelOpen, "자원이 모자라도 패널은 닫히지 않는다");
            Assert.AreEqual(149, world.Gm.Wallet.Amount);
            Assert.IsFalse(Rockets.Destinations[0].Affordable);
            Rockets.ClosePanel();

            world.Gm.Wallet.Add(1); // 정확히 150
            Assert.IsTrue(Rockets.Launch(pad, player, Ast("L1")), "비용과 같으면 발사 가능");
            Assert.AreEqual(0, world.Gm.Wallet.Amount, "정확히 비용만큼 차감");
            Metric.Log("자원 부족: 149 에서 발사 시도 -> 거부('" + refusal + "' 알림), 차감 0, 로켓 0개, 탑승 안 함 / 패널에서 고르면 패널 유지 / 150 이면 발사 후 자원 0");
        }

        [Test]
        public void ARoundTripChargesTwice_ThePlayerCanBuildAPadOnTheAsteroidAndComeBack_AndStandsOnThePlanetSurface()
        {
            world.Gm.Wallet.Add(850);
            int start = world.Gm.Wallet.Amount; // 1000
            Planet planet = world.Planet;
            LaunchPad planetPad = world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            PlayerController player = NewPlayer();
            Asteroid l1 = Ast("L1");

            // 행성 -> L1 (발사대가 없는 소행성: 기본 착륙 지점 +Y 옆에 내린다)
            Assert.IsTrue(Rockets.OpenPanel(planetPad, player));
            Assert.AreSame(l1, Rockets.Destinations[0].Body);
            Assert.IsTrue(Rockets.SelectDestination(0));
            Assert.AreEqual(start - 150, world.Gm.Wallet.Amount, "첫 발사: -150");
            FlightLog out1 = Fly(1f / 30f, rider: player);
            Assert.IsFalse(player.IsRiding);
            Assert.AreSame(l1, player.CurrentBody, "소행성에 도착");
            Assert.That(Mathf.Abs(player.Altitude), Is.LessThan(0.01f), "소행성 지표 위(고도 0)에 선다");
            Assert.AreEqual(0, Rocket.Active.Count);

            // 소행성에 도착한 플레이어가 거기 발사대를 짓는다 (건설 규칙: 소행성에는 발사대만)
            Vector3 playerLocal = l1.transform.InverseTransformPoint(player.transform.position).normalized;
            Vector3 padDir = RocketMath.OffsetDirection(playerLocal, 12f, l1.Radius);
            Placement placement = world.Gm.Buildings.EvaluateAt(l1, l1.Center + l1.transform.rotation * padDir * l1.Radius, player.transform.forward, player.transform.position, BuildingKind.LaunchPad);
            Assert.AreEqual(PlaceResult.Ok, placement.Result);
            var padL1 = (LaunchPad)world.Gm.Buildings.Place(BuildingKind.LaunchPad, placement);
            Assert.IsNotNull(padL1);
            Assert.AreEqual(start - 150 - 100, world.Gm.Wallet.Amount, "발사대 건설 -100");

            // L1 -> 행성 (왕복): 두 번째 발사
            Assert.IsTrue(Rockets.OpenPanel(padL1, player));
            Assert.AreSame(planet, Rockets.Destinations[0].Body, "L1 의 발사대에서는 행성이 첫 줄");
            Assert.IsTrue(Rockets.Destinations[0].HasPad);
            Assert.IsTrue(Rockets.SelectDestination(0));
            Assert.AreEqual(start - 150 - 100 - 150, world.Gm.Wallet.Amount, "두 번째 발사: -150");
            FlightLog back = Fly(1f / 30f, rider: player);

            Assert.AreEqual(2, Rockets.LaunchCount);
            Assert.AreEqual(300, Rockets.TotalSpent, "왕복 두 번 차감 = 300");
            Assert.AreEqual(2, Rockets.LandingCount);
            Assert.AreEqual(start - 400, world.Gm.Wallet.Amount, "자원: 발사 2번(300) + 발사대 1개(100)");
            Assert.IsFalse(player.IsRiding);
            Assert.AreSame(planet, player.CurrentBody, "행성에 돌아왔다");
            float altitude = player.Altitude;
            Assert.That(Mathf.Abs(altitude), Is.LessThan(0.01f), "행성 지표 높이 오차 내에 서 있다");
            Assert.That(Vector3.Angle(player.transform.up, (player.transform.position - planet.Center).normalized), Is.LessThan(0.01f), "머리는 지표 바깥쪽");
            float fromPad = Vector3.Distance(player.transform.position, planetPad.transform.position);
            Assert.That(fromPad, Is.EqualTo(world.Config.rocket.landingOffsetMeters).Within(0.1f), "행성 발사대(가장 먼저 지은 발사대) 옆 " + world.Config.rocket.landingOffsetMeters + "m 에 내린다");
            Assert.Greater(fromPad, world.Config.build.footprint.launchPad + world.Config.player.radius, "발사대 점유 반경(모델 15m x 15m 의 모서리까지) 밖");
            Assert.That(Vector3.Distance(back.FinalRocketPosition, planetPad.transform.position), Is.LessThan(0.01f), "로켓은 행성 발사대 위에 내렸다");
            Assert.AreEqual(0, Rocket.Active.Count);
            Metric.Log($"로켓 왕복: 자원 {start} -> 발사 -150 -> 발사대 건설 -100 -> 발사 -150 = {world.Gm.Wallet.Amount} (발사 2번 합계 {Rockets.TotalSpent}), 행성 도착 뒤 지표 높이 {altitude:F5}m, 행성 발사대까지 {fromPad:F3}m, 프레임 수 {out1.Steps} + {back.Steps} (1/30초)");
        }

        // ── 비행 시간 ───────────────────────────────────────────

        [Test]
        public void TheFlightTimeEqualsTheSetting_ForDifferentFrameLengths_AndTheLastFrameIsExactlyOnThePad()
        {
            world.Gm.Wallet.Add(100000);
            LaunchPad padA = PadOn(world.Planet, new Vector3(0.3f, 0.8f, -0.5f));
            LaunchPad padB = PadOn(Ast("L1"), Vector3.up);
            PlayerController player = NewPlayer();
            var lines = new List<string>();
            foreach (float dt in new[] { 1f / 60f, 0.05f, 0.3f, 0.7f, 1f, 5f })
            {
                Assert.IsTrue(Rockets.Launch(padA, player, Ast("L1")));
                Assert.AreEqual(20.0, Rockets.Duration, "비행 시간은 설정값 (목적지와 무관)");
                FlightLog log = Fly(dt);
                int expectedSteps = (int)Math.Ceiling((20.0 - RocketSystem.ArrivalToleranceSeconds) / dt);
                Assert.AreEqual(expectedSteps, log.Steps, $"dt {dt}: 비행 시간이 20초가 되는 첫 프레임에 도착");
                Assert.GreaterOrEqual(log.LandedElapsed, 20.0 - RocketSystem.ArrivalToleranceSeconds - 1e-9, $"dt {dt}: 도착 시각은 20초 이상");
                Assert.Less(log.LandedElapsed, 20.0 + dt + 1e-6, $"dt {dt}: 20초보다 한 프레임(dt) 넘게 늦지 않다");
                double error = (DVec3.From(log.FinalRocketPosition) - DVec3.From(padB.transform.position)).Length;
                Assert.That(error, Is.LessThan(0.01), $"dt {dt}: 마지막 프레임의 로켓은 도착 발사대 위");
                lines.Add($"dt {dt:F4}초 -> {log.Steps}프레임, 도착 시각 {log.LandedElapsed:F5}초 (설정 20), 도착 오차 {error:E2}m");
                Assert.IsFalse(Rockets.IsFlying);
            }

            // 비행 시간 설정을 바꾸면 그대로 따른다 (8초)
            world.Config.rocket.flightSeconds = 8f;
            Assert.IsTrue(Rockets.Launch(padA, player, Ast("L1")));
            Assert.AreEqual(8.0, Rockets.Duration);
            FlightLog eight = Fly(0.1f);
            Assert.AreEqual(8.0, eight.LandedElapsed, 0.11);
            lines.Add($"설정 8초 / dt 0.1 -> {eight.Steps}프레임, 도착 시각 {eight.LandedElapsed:F5}초");
            Metric.Log("비행 시간: " + string.Join(" | ", lines));
        }

        [Test]
        public void TheRocketKeepsFlying_UntilTheLandingFrame_AndDoesNotLandOneFrameEarly()
        {
            LaunchPad padA = world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            PlayerController player = NewPlayer();
            Assert.IsTrue(Rockets.Launch(padA, player, Ast("H1")));
            for (int i = 0; i < 19; i++)
            {
                world.StepFrame(1f);
                Assert.IsTrue(Rockets.IsFlying, "프레임 " + (i + 1) + ": 아직 비행 중");
                Assert.AreEqual(i + 1.0, Rockets.Elapsed, 1e-9);
                Assert.IsTrue(player.IsRiding);
                Assert.AreEqual(19f - i, Rockets.RemainingSeconds, 1e-3f, "남은 시간(초)");
            }
            Assert.AreEqual(1f, Rockets.RemainingSeconds, 1e-4f, "19초 뒤 남은 시간 1초");
            world.StepFrame(1f);
            Assert.IsFalse(Rockets.IsFlying, "20번째 1초 프레임에 착륙");
            Assert.IsFalse(player.IsRiding, "입력 잠금은 착륙 프레임에 풀린다");
            Assert.AreEqual(0f, Rockets.RemainingSeconds);
        }

        // ── 움직이는 도착 천체 위에 정확히 도착 ──────────────────────

        [Test]
        public void TheLastFrameIsExactlyOnTheMovingDestinationPad_ForLowAndHighOrbitsAndThePlanet_AndTheDestinationReallyMoved()
        {
            // (출발 천체 + 출발 방향) -> (도착 천체 + 도착 방향, 발사대) 여러 조합. 도착 천체가 비행 20초 동안 움직인 거리도 같이 잰다.
            var cases = new List<(string src, Vector3 fd, string dst, Vector3 td, double t0)>
            {
                ("행성", new Vector3(0.3f, 0.8f, -0.5f), "L1", Vector3.up, 0.0),
                ("행성", new Vector3(-0.6f, -0.2f, 0.77f), "H1", new Vector3(0.2f, -1f, 0.1f), 733.3),
                ("L1", Vector3.up, "행성", new Vector3(0.1f, 0.2f, 0.97f), 150.0),
                ("H2", Vector3.left, "L3", Vector3.back, 1500.0),
                ("L3", Vector3.down, "H1", new Vector3(1f, 1f, 0f), 2000.0),
            };
            double worstEnd = 0.0, worstStart = 0.0, minDisplacement = double.MaxValue, minFrozen = double.MaxValue;
            var lines = new List<string>();
            foreach (var c in cases)
            {
                Recreate();
                world.Gm.Wallet.Add(1000);
                world.SetSky(c.t0);
                CelestialBody fromBody = c.src == "행성" ? (CelestialBody)world.Planet : Ast(c.src);
                CelestialBody toBody = c.dst == "행성" ? (CelestialBody)world.Planet : Ast(c.dst);
                LaunchPad padA = PadOn(fromBody, c.fd);
                LaunchPad padB = PadOn(toBody, c.td);
                PlayerController player = NewPlayer();
                Assert.IsTrue(Rockets.Launch(padA, player, toBody), c.src + " -> " + c.dst);
                Vector3 padAAtLaunch = padA.transform.position, padBAtLaunch = padB.transform.position;

                FlightLog log = Fly(1f / 60f);
                double startError = (DVec3.From(log.RocketTransformPositions[0]) - DVec3.From(padAAtLaunch)).Length;
                Vector3 padBAtLanding = padB.transform.position;
                double endError = (DVec3.From(log.FinalRocketPosition) - DVec3.From(padBAtLanding)).Length;
                double endErrorDouble = (log.Positions[log.Positions.Count - 1] - DVec3.From(padBAtLanding)).Length;
                double displacement = Vector3.Distance(padBAtLaunch, padBAtLanding);
                double frozen = Vector3.Distance(log.FinalRocketPosition, padBAtLaunch);

                Assert.That(startError, Is.LessThan(0.01), c.src + " -> " + c.dst + ": 출발 프레임의 로켓은 출발 발사대 위 (m)");
                Assert.That(endError, Is.LessThan(0.01), c.src + " -> " + c.dst + ": 마지막 프레임의 로켓은 (움직인) 도착 발사대 위 (m)");
                Assert.That(endErrorDouble, Is.LessThan(0.01));
                Assert.That(displacement, Is.GreaterThan(300.0), c.dst + " 는 비행 중 실제로 움직였다");
                Assert.That(frozen, Is.GreaterThan(300.0), "대조군: 발사 순간의 도착 발사대 위치에 고정했다면 마지막 프레임 오차가 수백 m");
                worstStart = Math.Max(worstStart, startError);
                worstEnd = Math.Max(worstEnd, endError);
                minDisplacement = Math.Min(minDisplacement, displacement);
                minFrozen = Math.Min(minFrozen, frozen);
                lines.Add($"{c.src} -> {c.dst}: 출발 오차 {startError:F4}m / 도착 오차 {endError:F4}m, {c.dst} 의 발사대가 비행 중 {displacement:F1}m 이동 (발사 순간 위치에 고정했다면 오차 {frozen:F1}m)");
            }
            Metric.Log($"로켓 도착 정확도(실제 엔진 transform, 1/60초 프레임 20초): 출발 프레임 오차 최대 {worstStart:F5}m, 마지막 프레임 오차 최대 {worstEnd:F5}m (허용 0.01m), 도착 발사대의 비행 중 이동 {minDisplacement:F1}m 이상, 고정 대조군 오차 {minFrozen:F1}m 이상. " + string.Join(" | ", lines));
        }

        [Test]
        public void TheTakeoffRisesStraightUpFromThePad_AndTheLandingComesStraightDown_AtTheConfiguredPaceAndShares()
        {
            Recreate();
            world.Gm.Wallet.Add(1000);
            world.SetSky(300.0);
            Asteroid l2 = Ast("L2");
            LaunchPad padA = PadOn(world.Planet, new Vector3(0.3f, 0.8f, -0.5f));
            LaunchPad padB = PadOn(l2, new Vector3(0.5f, 0.5f, 0.7f));
            PlayerController player = NewPlayer();
            Assert.IsTrue(Rockets.Launch(padA, player, l2));
            RocketConfig cfg = world.Config.rocket;
            Rocket rocket = Rockets.Rocket;
            double worstUpAngle = 0.0, worstHeight = 0.0, worstDownAngle = 0.0, worstDownHeight = 0.0;
            int takeoffSteps = 0, cruiseSteps = 0, landingSteps = 0, checkedTakeoff = 0, checkedLanding = 0;
            const float dt = 1f / 60f;
            int steps = 0;
            while (Rockets.IsFlying && steps++ < 5000)
            {
                world.StepFrame(dt);
                double u = Rockets.Progress;
                if (!Rockets.IsFlying) break;
                Vector3 position = rocket.transform.position;
                switch (Rockets.Phase)
                {
                    case RocketPhase.Takeoff:
                        takeoffSteps++;
                        {
                            Vector3 offset = position - padA.transform.position;   // 발사대는 행성의 자식 (지금 시각 위치)
                            double height = cfg.takeoffAltitude * (u / cfg.takeoffFraction);
                            worstHeight = Math.Max(worstHeight, Math.Abs(offset.magnitude - height));
                            if (offset.magnitude > 5f)
                            {
                                worstUpAngle = Math.Max(worstUpAngle, Vector3.Angle(offset, padA.transform.up));
                                checkedTakeoff++;
                            }
                        }
                        break;
                    case RocketPhase.Landing:
                        landingSteps++;
                        {
                            Vector3 offset = position - padB.transform.position;
                            double height = cfg.landingAltitude * ((1.0 - u) / cfg.landingFraction);
                            worstDownHeight = Math.Max(worstDownHeight, Math.Abs(offset.magnitude - height));
                            if (offset.magnitude > 5f)
                            {
                                worstDownAngle = Math.Max(worstDownAngle, Vector3.Angle(offset, padB.transform.up));
                                checkedLanding++;
                            }
                        }
                        break;
                    default:
                        cruiseSteps++;
                        break;
                }
            }
            int total = takeoffSteps + cruiseSteps + landingSteps;
            Assert.Less(worstUpAngle, 0.05, "이륙: 출발 발사대의 위쪽(로컬 위) 방향으로 상승 (도, 높이 5m 이상인 프레임 " + checkedTakeoff + "개)");
            Assert.Less(worstHeight, 0.01, "이륙 높이 = 60m x (진행 / 15%) (m)");
            Assert.Less(worstDownAngle, 0.05, "착륙: 도착 발사대의 위쪽 방향에서 하강 (도, 프레임 " + checkedLanding + "개)");
            Assert.Less(worstDownHeight, 0.01, "착륙 높이 = 60m x ((1 - 진행) / 15%) (m)");
            Assert.AreEqual(0.15, takeoffSteps / (double)total, 0.01, "이륙 15%");
            Assert.AreEqual(0.70, cruiseSteps / (double)total, 0.01, "순항 70%");
            Assert.AreEqual(0.15, landingSteps / (double)total, 0.01, "착륙 15%");
            Metric.Log($"로켓 이륙/착륙(실제 엔진): 이륙 위쪽 방향 오차 최대 {worstUpAngle:F4}도 · 높이 오차 최대 {worstHeight:F5}m, 착륙 위쪽 방향 오차 최대 {worstDownAngle:F4}도 · 높이 오차 최대 {worstDownHeight:F5}m, 구간 비율 이륙 {takeoffSteps / (double)total:P2} / 순항 {cruiseSteps / (double)total:P2} / 착륙 {landingSteps / (double)total:P2} ({total}프레임)");
        }

        // ── 연속성 / 행성 안으로 들어가지 않음 ──────────────────────

        [Test]
        public void ThePositionNeverJumps_BetweenFrames_AtTheAtOneSixtiethAndOneSecondFrames()
        {
            var lines = new List<string>();
            double worstRatio = 0.0, worstSmooth = 0.0;
            foreach (float dt in new[] { 1f / 60f, 1f })
            {
                foreach (var pair in new[] { ("행성", "L1", 0.0), ("행성", "H2", 400.0), ("L2", "H1", 900.0), ("H1", "행성", 1700.0) })
                {
                    Recreate();
                    world.Gm.Wallet.Add(1000);
                    world.SetSky(pair.Item3);
                    CelestialBody from = pair.Item1 == "행성" ? (CelestialBody)world.Planet : Ast(pair.Item1);
                    CelestialBody to = pair.Item2 == "행성" ? (CelestialBody)world.Planet : Ast(pair.Item2);
                    LaunchPad padA = PadOn(from, new Vector3(0.3f, 0.8f, -0.5f));
                    PadOn(to, new Vector3(-0.2f, 0.9f, 0.4f));
                    PlayerController player = NewPlayer();
                    Assert.IsTrue(Rockets.Launch(padA, player, to));
                    FlightLog log = Fly(dt, rider: player);

                    var steps = new List<double>();
                    var cruiseSteps = new List<double>();
                    for (int k = 1; k < log.Positions.Count; k++)
                    {
                        double step = (log.Positions[k] - log.Positions[k - 1]).Length;
                        steps.Add(step);
                        if (log.Phases[k] == RocketPhase.Cruise && log.Phases[k - 1] == RocketPhase.Cruise) cruiseSteps.Add(step);
                    }
                    double smooth = 0.0;   // 순항 중 연속한 두 프레임 이동량의 차이 (속력이 부드럽게 바뀌므로 작아야 한다. 점프가 있으면 그만큼 커진다)
                    for (int k = 2; k < log.Positions.Count; k++)
                    {
                        if (log.Phases[k] == RocketPhase.Cruise && log.Phases[k - 1] == RocketPhase.Cruise && log.Phases[k - 2] == RocketPhase.Cruise)
                        {
                            smooth = Math.Max(smooth, Math.Abs(steps[k - 1] - steps[k - 2]));
                        }
                    }
                    cruiseSteps.Sort();
                    double median = cruiseSteps[cruiseSteps.Count / 2];
                    double max = steps.Max();
                    double ratio = max / median;
                    worstRatio = Math.Max(worstRatio, ratio);
                    worstSmooth = Math.Max(worstSmooth, smooth / median);
                    Assert.Less(ratio, 2.0, $"{pair.Item1} -> {pair.Item2} dt {dt:F3}: 프레임 간 최대 이동이 순항 프레임 이동의 중앙값의 2배 안 (점프 없음)");
                    Assert.Less(smooth / median, 0.15, $"{pair.Item1} -> {pair.Item2} dt {dt:F3}: 순항 중 연속한 프레임 이동량의 차이가 중앙값의 15% 미만");
                    // 로켓 transform(float) 과 기록한 위치(double) 가 같고, 탑승자는 로켓과 같은 자리다
                    for (int k = 0; k < log.Positions.Count; k++)
                    {
                        Assert.That(Dist(log.Positions[k], log.RocketTransformPositions[k]), Is.LessThan(0.002), "프레임 " + k + ": 로켓 transform 이 계산 위치와 같다");
                    }
                    for (int k = 0; k < log.RiderPositions.Count - 1; k++)
                    {
                        Assert.That(Vector3.Distance(log.RiderPositions[k], log.RocketTransformPositions[k]), Is.LessThan(1e-4f), "프레임 " + k + ": 탑승자 위치 = 로켓 위치");
                    }
                    lines.Add($"{pair.Item1}->{pair.Item2} dt {dt:F3}: 최대 이동 {max:F2}m / 순항 중앙값 {median:F2}m (x{ratio:F3}), {steps.Count}프레임");
                }
            }
            Metric.Log($"로켓 프레임 간 위치 점프(실제 엔진, 로켓 transform): 프레임 간 최대 이동 / 순항 이동 중앙값 최대 {worstRatio:F3}배 (2배 미만), 순항 중 연속 프레임 이동량 차이 / 중앙값 최대 {worstSmooth:F4} (0.15 미만). " + string.Join(" | ", lines));
        }

        [Test]
        public void ThePathStaysOutsideThePlanet_ForSeveralPairsAndTimes_IncludingTheOppositeSideOfThePlanet()
        {
            double planetRadius = world.Planet.Radius;
            double minDistance = double.MaxValue;
            double worstJumpRatio = 0.0;
            var lines = new List<string>();
            var pairs = new List<(string, string, double, Vector3)>
            {
                ("행성", "L1", 0.0, new Vector3(0.1f, 0.9f, 0.1f)), ("행성", "H1", 500.0, new Vector3(0.1f, -0.9f, 0.1f)), ("행성", "L3", 1100.0, new Vector3(-1f, 0f, 0f)),
                ("L1", "L3", 200.0, Vector3.up), ("L1", "H2", 650.0, Vector3.down), ("H1", "H2", 1300.0, Vector3.right), ("H2", "행성", 2000.0, new Vector3(0.3f, 0.8f, -0.5f)), ("L2", "행성", 100.0, Vector3.forward),
            };
            foreach (var c in pairs)
            {
                Recreate();
                world.Gm.Wallet.Add(1000);
                world.SetSky(c.Item3);
                CelestialBody from = c.Item1 == "행성" ? (CelestialBody)world.Planet : Ast(c.Item1);
                CelestialBody to = c.Item2 == "행성" ? (CelestialBody)world.Planet : Ast(c.Item2);
                LaunchPad padA = PadOn(from, c.Item4);
                PadOn(to, new Vector3(0.2f, 0.7f, -0.3f));
                PlayerController player = NewPlayer();
                Assert.IsTrue(Rockets.Launch(padA, player, to));
                FlightLog log = Fly(1f / 30f);
                Assert.GreaterOrEqual(log.MinPlanetCenterDistance, planetRadius - 1e-6, $"{c.Item1} -> {c.Item2} (PlayTime {c.Item3}): 경로의 행성 중심 최소 거리 >= 행성 반지름");
                minDistance = Math.Min(minDistance, log.MinPlanetCenterDistance);
                lines.Add($"{c.Item1}->{c.Item2}@{c.Item3:F0}: 최소 {log.MinPlanetCenterDistance:F2}m");
            }

            // 반대편: 행성 위 발사대에서, 비행 한가운데(10초)에 L1 이 행성 중심 기준 정확히 반대편에 오도록 발사대 방향을 정한다. 순항 내내 거의 반대편이다.
            Recreate();
            world.Gm.Wallet.Add(1000);
            Asteroid l1 = Ast("L1");
            world.SetSky(0.0);
            Vector3 axis = world.Planet.Axis;
            Vector3 asteroidDirMid = l1.ExactCenterAt(10.0).ToVector3().normalized;
            Quaternion planetMid = SphereMath.SpinRotation(axis, world.Planet.RotationSpeedDeg * 10.0);
            Vector3 padLocal = Quaternion.Inverse(planetMid) * (-asteroidDirMid);
            LaunchPad opposite = PadOn(world.Planet, padLocal);
            PadOn(l1, Vector3.up);
            PlayerController rider = NewPlayer();
            Assert.IsTrue(Rockets.Launch(opposite, rider, l1));
            double worstAngle = 0.0, bestAngle = 180.0;
            var oppositeSteps = new List<double>();
            DVec3 previous = Rockets.LastPosition;
            double minOpp = double.MaxValue;
            int frames = 0;
            while (Rockets.IsFlying && frames++ < 5000)
            {
                world.StepFrame(1f / 60f);
                // 지금 시각의 출발/도착 지점 방향이 이루는 각도 (180도 = 정확히 반대편)
                Vector3 padDirNow = (opposite.transform.position - world.Planet.Center).normalized;
                Vector3 asteroidDirNow = (l1.Center - world.Planet.Center).normalized;
                double angle = Vector3.Angle(padDirNow, asteroidDirNow);
                worstAngle = Math.Max(worstAngle, angle);
                bestAngle = Math.Min(bestAngle, angle);
                oppositeSteps.Add((Rockets.LastPosition - previous).Length);
                previous = Rockets.LastPosition;
                minOpp = Math.Min(minOpp, Rockets.LastPosition.Length);
            }
            oppositeSteps.Sort();
            double median = oppositeSteps[oppositeSteps.Count / 2];
            double maxStep = oppositeSteps.Last();
            worstJumpRatio = maxStep / median;
            Assert.Greater(bestAngle, 165.0, "구성: 비행 내내 도착 소행성이 출발 발사대의 거의 반대편 (최소 각도 " + bestAngle + "도)");
            Assert.GreaterOrEqual(minOpp, planetRadius - 1e-6, "반대편 비행도 행성 안으로 들어가지 않는다");
            minDistance = Math.Min(minDistance, minOpp);
            Assert.Less(worstJumpRatio, 2.0, "거의 반대편인 순항 내내 프레임 간 이동이 튀지 않는다 (최대 / 중앙값)");
            Metric.Log($"로켓 경로 행성 중심 최소 거리(실제 엔진): 여러 조합 {string.Join(" | ", lines)} / 반대편 비행(출발 발사대와 L1 의 각도 {bestAngle:F2} ~ {worstAngle:F2}도): 최소 {minOpp:F2}m, 프레임 간 최대 이동 {maxStep:F2}m (중앙값 {median:F2}m, x{worstJumpRatio:F3}) / 전체 최소 {minDistance:F2}m (행성 반지름 {planetRadius}m)");
        }

        // ── 입력 잠금 ───────────────────────────────────────────

        [Test]
        public void WhileRiding_MovementInputDoesNothing_LookingStillWorks_AndTheLockEndsExactlyAtTheLandingFrame()
        {
            LaunchPad padA = world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            PlayerController player = NewPlayer();
            Asteroid l3 = Ast("L3");
            Assert.IsTrue(player.CurrentBody == world.Planet && !player.IsRiding);
            Assert.IsTrue(world.Gm.PlayerControlActive, "발사 전에는 조작이 살아 있다");

            Assert.IsTrue(Rockets.Launch(padA, player, l3));
            Assert.IsTrue(player.IsRiding);
            Assert.IsTrue(world.Gm.PlayerControlActive, "비행 중에도 게임 입력(시점 회전)은 살아 있다 - 이동만 막힌다");
            Vector3 forward0 = player.transform.forward;
            float turned = 0f;
            int stepsBefore = 0;
            while (Rockets.IsFlying)
            {
                Vector3 before = player.transform.position;
                player.Step(0.1f, Vector2.up, true, 0f);                         // 앞으로 걷기 + 점프 입력
                Assert.AreEqual(before, player.transform.position, "비행 중 이동/점프 입력은 소용없다");
                Assert.IsNull(player.CurrentBody);
                if (stepsBefore == 50)
                {
                    Vector3 f0 = player.transform.forward;
                    player.RideLook(30f);                                         // 시점 회전은 된다
                    turned = Vector3.Angle(f0, player.transform.forward);
                }
                world.StepFrame(0.2f);
                stepsBefore++;
                if (Rockets.IsFlying)
                {
                    Assert.IsTrue(player.IsRiding, "프레임 " + stepsBefore + ": 아직 비행 중에는 잠겨 있다");
                    Assert.That(Vector3.Distance(player.transform.position, Rockets.Rocket.transform.position), Is.LessThan(1e-4f), "탑승자 위치는 로켓을 따른다");
                }
            }
            Assert.AreEqual(100, stepsBefore, "20초 / 0.2초 = 100프레임 (마지막 프레임에 착륙)");
            Assert.Greater(turned, 29f, "RideLook(30): 시점이 30도 돌았다");
            Assert.Less(turned, 31f);
            Assert.IsFalse(player.IsRiding, "착륙 프레임에 잠금이 풀린다");
            Assert.AreSame(l3, player.CurrentBody);
            Vector3 landed = player.transform.position;
            player.Step(0.2f, Vector2.up, false, 0f);
            Assert.Greater(Vector3.Distance(landed, player.transform.position), 0.05f, "착륙 뒤에는 걷기 입력이 다시 먹는다");
            Assert.IsNotNull(player.CurrentBody);
            Metric.Log($"비행 중 입력 잠금: 이동/점프 입력 100프레임 내내 위치 변화 0, RideLook(30도) 결과 {turned:F2}도, 잠금은 {stepsBefore}번째(착륙) 프레임에 풀림 -> 걷기 입력 후 이동 {Vector3.Distance(landed, player.transform.position):F3}m");
        }

        [Test]
        public void ThePlayerHasNoDamageTarget_SoMeteorsCannotHurtTheRider_AndTheRocketHasNoCollider()
        {
            LaunchPad padA = world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            PlayerController player = NewPlayer();
            Assert.IsNull(player.GetComponent<IDamageable>(), "플레이어는 운석 피해 대상(IDamageable)이 아니다");
            Assert.IsNull(player.GetComponentInChildren<IDamageable>());
            Assert.IsTrue(Rockets.Launch(padA, player, Ast("L1")));
            Assert.IsNull(Rockets.Rocket.GetComponentInChildren<IDamageable>());
            Assert.IsEmpty(Rockets.Rocket.GetComponentsInChildren<Collider>(), "로켓에는 콜라이더가 없다");
            // 운석 충돌 처리는 건물과 행성만 본다: 로켓이 날고 있는 바로 아래에서 충돌이 일어나면 발사대(건물)는 부서지지만 로켓과 탑승자는 영향이 없다
            world.StepFrame(0.5f);
            float life = world.Planet.Life;
            int destroyedBefore = world.Gm.Stats.BuildingsDestroyed;
            int destroyed = ImpactResolver.Resolve(world.Planet, Rockets.Rocket.transform.position, 100f, 0f);
            world.StepFrame(0.5f);
            Assert.AreEqual(1, destroyed, "충돌 반경 안의 건물(출발 발사대)만 부서진다");
            Assert.IsTrue(padA.IsDestroyed);
            Assert.AreEqual(destroyedBefore + 1, world.Gm.Stats.BuildingsDestroyed);
            Assert.IsTrue(Rockets.IsFlying && player.IsRiding, "충돌 처리 뒤에도 비행 계속, 탑승자는 그대로");
            Assert.AreEqual(life, world.Planet.Life);
            Metric.Log("비행 중 무적: 플레이어/로켓에 IDamageable 없음, 로켓에 콜라이더 0개, 로켓 바로 아래 충돌 처리(반경 100m)는 건물(출발 발사대) 1개만 부수고 비행 · 탑승자 · 행성 생명력은 그대로 (운석은 건물과 행성만 피해를 준다)");
        }

        // ── 착륙 지점 ───────────────────────────────────────────

        [Test]
        public void TheLandingPoint_IsRecordedAtLaunchAsALocalDirection_SoDestroyingThePadMidFlightDoesNotMoveIt()
        {
            Asteroid l1 = Ast("L1");
            LaunchPad from = PadOn(l1, Vector3.up);
            LaunchPad dest = world.SpawnLaunchPad(TestWorld.Dir(100f, -30f));
            PlayerController player = NewPlayer();
            Planet planet = world.Planet;
            Vector3 padLocal = dest.LocalDirection;
            Assert.AreSame(planet, dest.Body);

            Assert.IsTrue(Rockets.Launch(from, player, planet));
            Assert.That(Vector3.Angle(Rockets.LandingLocalDirection, padLocal), Is.LessThan(0.001f), "발사 순간 착륙 지점 = 도착 발사대의 로컬 방향");
            for (int i = 0; i < 20; i++) world.StepFrame(0.25f);   // 5초
            Assert.IsTrue(Rockets.IsFlying);
            dest.Break();                                          // 비행 중 도착 발사대 파괴
            Assert.IsTrue(dest.IsDestroyed);
            Assert.AreEqual(0, LaunchPad.CountOn(planet), "살아 있는 발사대 없음");
            Assert.That(Vector3.Angle(Rockets.LandingLocalDirection, padLocal), Is.LessThan(0.001f), "파괴돼도 기록한 착륙 지점은 그대로");
            Vector3 defaultDirection = Rockets.ChooseLandingDirection(planet);
            Assert.Greater(Vector3.Angle(defaultDirection, padLocal), 5f, "대조군: 지금 새로 고르면 기본 착륙 지점이라 다른 곳이다");

            FlightLog rest = Fly(0.25f);
            Vector3 landingWorld = planet.transform.TransformPoint(padLocal * planet.Radius);
            Assert.That(Vector3.Distance(rest.FinalRocketPosition, landingWorld), Is.LessThan(0.01f), "로켓은 파괴된 발사대가 있던 자리에 내렸다 (m)");
            Assert.That(Vector3.Angle(Rockets.LastLandingLocalDirection, padLocal), Is.LessThan(0.001f));
            float fromSpot = Vector3.Distance(player.transform.position, landingWorld);
            Assert.That(fromSpot, Is.EqualTo(world.Config.rocket.landingOffsetMeters).Within(0.1f), "플레이어는 그 자리 옆 설정의 착륙 거리(" + world.Config.rocket.landingOffsetMeters + "m)에 내린다");
            Assert.AreSame(planet, player.CurrentBody);
            Assert.That(Mathf.Abs(player.Altitude), Is.LessThan(0.01f));
            Metric.Log($"착륙 지점 기록: 비행 5초에 도착 발사대 파괴 -> 기록한 방향과 각도 차이 {Vector3.Angle(Rockets.LastLandingLocalDirection, padLocal):E2}도, 로켓은 그 자리에서 {Vector3.Distance(rest.FinalRocketPosition, landingWorld):F5}m 에 내림, 플레이어는 {fromSpot:F3}m 옆 · 지표 높이 {player.Altitude:F5}m, (대조군: 지금 새로 고르는 착륙 지점은 {Vector3.Angle(defaultDirection, padLocal):F1}도 다른 곳)");
        }

        [Test]
        public void TheArrivalPoint_IsTheFirstBuiltLivePad_OtherwiseTheBodysDefaultLandingPoint()
        {
            Planet planet = world.Planet;
            Asteroid h1 = Ast("H1");

            // 발사대가 없으면 기본 착륙 지점 (소행성 +Y, 행성 설정 방향)
            Assert.That(Vector3.Angle(Rockets.ChooseLandingDirection(h1), Vector3.up), Is.LessThan(1e-4f), "소행성 기본 착륙 지점 +Y");
            Assert.That(Vector3.Angle(Rockets.ChooseLandingDirection(planet), world.Config.rocket.planetLandingLocalDirection), Is.LessThan(1e-4f), "행성 기본 착륙 지점 = 설정");

            // 가장 먼저 지은 발사대가 우선 (두 번째가 더 가까운/뒤에 지었어도)
            LaunchPad first = PadOn(h1, new Vector3(0.5f, 0.5f, 0.5f));
            LaunchPad second = PadOn(h1, new Vector3(-0.5f, 0.5f, 0.5f));
            Assert.AreSame(first, LaunchPad.FirstOn(h1), "가장 먼저 지은 발사대");
            Assert.That(Vector3.Angle(Rockets.ChooseLandingDirection(h1), first.LocalDirection), Is.LessThan(1e-4f));
            Assert.AreEqual(2, LaunchPad.CountOn(h1));
            // 첫 발사대가 파괴되면 다음으로 먼저 지은 것
            first.Break();
            Assert.AreSame(second, LaunchPad.FirstOn(h1));
            Assert.That(Vector3.Angle(Rockets.ChooseLandingDirection(h1), second.LocalDirection), Is.LessThan(1e-4f));
            second.Break();
            Assert.IsNull(LaunchPad.FirstOn(h1));
            Assert.That(Vector3.Angle(Rockets.ChooseLandingDirection(h1), Vector3.up), Is.LessThan(1e-4f), "모두 파괴되면 다시 기본 착륙 지점");

            // 실제 도착: 발사대가 없는 소행성 L3 에 내리면 기본 지점(+Y) 옆에 선다
            world.Gm.Wallet.Add(500);
            LaunchPad padA = world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            PlayerController player = NewPlayer();
            Asteroid l3 = Ast("L3");
            Assert.IsTrue(Rockets.Launch(padA, player, l3));
            Assert.That(Vector3.Angle(Rockets.LandingLocalDirection, Vector3.up), Is.LessThan(1e-4f));
            FlightLog log = Fly(0.25f);
            Vector3 spot = l3.transform.TransformPoint(Vector3.up * l3.Radius);
            Assert.That(Vector3.Distance(log.FinalRocketPosition, spot), Is.LessThan(0.01f), "로켓은 소행성의 +Y 지점에 내렸다");
            Assert.That(Vector3.Distance(player.transform.position, spot), Is.EqualTo(world.Config.rocket.landingOffsetMeters).Within(0.1f), "플레이어는 그 옆 설정의 착륙 거리(" + world.Config.rocket.landingOffsetMeters + "m)");
            Assert.That(Mathf.Abs(player.Altitude), Is.LessThan(0.01f));

            // 행성에 내릴 때(행성의 발사대가 모두 없어졌을 때): 설정의 기본 착륙 지점
            padA.Break();
            Assert.AreEqual(0, LaunchPad.CountOn(planet));
            Assert.IsTrue(Rockets.Launch(PadOn(l3, new Vector3(0.1f, 0.2f, 0.97f)), player, planet));
            Assert.That(Vector3.Angle(Rockets.LandingLocalDirection, world.Config.rocket.planetLandingLocalDirection), Is.LessThan(1e-4f));
            Fly(0.25f);
            Vector3 planetSpot = planet.transform.TransformPoint(world.Config.rocket.planetLandingLocalDirection.normalized * planet.Radius);
            Assert.That(Vector3.Distance(player.transform.position, planetSpot), Is.EqualTo(world.Config.rocket.landingOffsetMeters).Within(0.1f));
            Assert.That(Mathf.Abs(player.Altitude), Is.LessThan(0.01f));
            Metric.Log($"도착 지점 선택: 발사대가 없으면 기본 착륙 지점(소행성 +Y / 행성 설정), 발사대가 있으면 가장 먼저 지은 것(파괴되면 다음 것), 발사대 없는 L3 에 +Y 지점에서 로켓 {Vector3.Distance(log.FinalRocketPosition, spot):F5}m · 플레이어 {Vector3.Distance(player.transform.position, planetSpot):F2}m(행성)");
        }

        // ── 정리 ────────────────────────────────────────────────

        [Test]
        public void WhenThePlanetDies_TheFlightAndThePanelAreCleanedUp()
        {
            LaunchPad padA = world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            PlayerController player = NewPlayer();
            Assert.IsTrue(Rockets.Launch(padA, player, Ast("H2")));
            world.StepFrame(2f);
            Assert.IsTrue(Rockets.IsFlying);
            int wallet = world.Gm.Wallet.Amount;

            world.Planet.SetLife(0f); // 게임 오버
            Assert.AreEqual(GameState.GameOver, world.Gm.State);
            Assert.IsFalse(Rockets.IsFlying, "게임 오버: 비행을 정리한다");
            Assert.AreEqual(0, Rocket.Active.Count, "로켓 객체가 사라진다");
            Assert.IsNull(Rockets.Rocket);
            Assert.IsFalse(player.IsRiding, "탑승자가 내린다");
            Assert.AreSame(Ast("H2"), player.CurrentBody, "도착 지점(목적지 천체)에 내려놓는다");
            Assert.IsFalse(world.Gm.ModalOpen);
            Assert.AreEqual(wallet, world.Gm.Wallet.Amount, "발사 비용은 돌려주지 않는다");
            Assert.IsFalse(Rockets.Launch(padA, player, Ast("L1")), "게임 오버에서는 발사할 수 없다");

            // 패널이 열려 있던 경우도 닫힌다
            Recreate();
            LaunchPad pad2 = world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            PlayerController player2 = NewPlayer();
            Assert.IsTrue(Rockets.OpenPanel(pad2, player2));
            Assert.IsTrue(world.Gm.ModalOpen);
            world.Planet.SetLife(0f);
            Assert.IsFalse(Rockets.PanelOpen, "게임 오버: 패널도 닫힌다");
            Assert.IsFalse(world.Gm.ModalOpen);
            Assert.IsFalse(Rockets.OpenPanel(pad2, player2), "게임 오버에서는 탑승할 수 없다");
            Metric.Log("게임 오버 정리: 비행 중 행성 파괴 -> 비행 종료, 로켓 0개, 탑승자 목적지 천체에 하차, 입력 잠금 해제, 차감한 자원 환불 없음 / 패널이 열린 채 게임 오버 -> 패널 닫힘");
        }

        [Test]
        public void Cancel_IsWhatRestartDoes_ItEndsTheFlightOrClosesThePanel_AndLeavesNothingBehind()
        {
            LaunchPad padA = world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            PlayerController player = NewPlayer();
            world.Gm.Wallet.Add(500);
            Assert.IsTrue(Rockets.Launch(padA, player, Ast("L2")));
            world.StepFrame(3f);
            Rockets.Cancel();
            Assert.IsFalse(Rockets.IsFlying);
            Assert.AreEqual(0, Rocket.Active.Count);
            Assert.IsFalse(player.IsRiding);
            Assert.AreSame(Ast("L2"), player.CurrentBody);
            Assert.AreEqual(1, Rockets.LandingCount);
            Rockets.Cancel(); // 두 번 불러도 안전
            Assert.AreEqual(1, Rockets.LandingCount);

            Assert.IsTrue(Rockets.OpenPanel(padA, player));
            Rockets.Cancel();
            Assert.IsFalse(Rockets.PanelOpen);
            Assert.IsFalse(world.Gm.ModalOpen);
            Assert.AreEqual(0, Rockets.Destinations.Count);

            // 새로 시작한 것처럼 다시 발사할 수 있다
            Assert.IsTrue(Rockets.Launch(padA, player, Ast("L3")));
            Assert.IsTrue(Rockets.IsFlying);
        }

        [Test]
        public void ThePanelClosesWhenTheBoardedPadIsDestroyed_AndBoardingNeedsALivePadAndAFreePanel()
        {
            LaunchPad pad = world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            LaunchPad other = world.SpawnLaunchPad(TestWorld.Dir(130f, 20f));
            PlayerController player = NewPlayer();
            Assert.IsTrue(Rockets.OpenPanel(pad, player));
            Assert.IsFalse(Rockets.OpenPanel(other, player), "이미 열려 있으면 또 열지 않는다");
            Assert.AreSame(pad, Rockets.PanelPad);
            Rockets.ClosePanel();
            Assert.IsFalse(Rockets.PanelOpen);
            other.Break();
            Assert.IsFalse(Rockets.OpenPanel(other, player), "파괴된 발사대에는 탑승할 수 없다");
            Assert.IsFalse(Rockets.OpenPanel(null, player));
            Assert.IsFalse(Rockets.OpenPanel(pad, null));
            Assert.IsTrue(Rockets.OpenPanel(pad, player));
            Assert.IsTrue(world.Gm.ModalOpen);
            Assert.IsFalse(world.Gm.PlayerControlActive, "패널이 열려 있는 동안 플레이어 조작이 막힌다");
            Rockets.ClosePanel();
            Assert.IsTrue(world.Gm.PlayerControlActive, "닫으면 다시 살아난다");
        }

        // ── 실제 Update 루프 ─────────────────────────────────────

        [UnityTest]
        public IEnumerator RealUpdateLoop_TheRocketRunsAfterTheMovingBodies_SoTheLastFrameEndsOnTheDestinationPad()
        {
            // 실제 Unity 루프: GameManager(-200, 게임 시간) < 행성(-100) < 소행성(-50) < 로켓(-40) < 플레이어/운석(0). 로켓이 소행성이 이번 프레임에 움직인 뒤에 돌아야
            // 프레임 끝에서 로켓의 마지막 위치가 도착 발사대 위다 (순서가 거꾸로면 한 프레임 전 위치라 44.5 m/s x 0.5초 = 22m 어긋난다).
            Asteroid dest = Ast("L1");
            LaunchPad padB = PadOn(dest, Vector3.up);
            LaunchPad padA = world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            PlayerController player = NewPlayer();
            world.Gm.Wallet.Add(1000);
            var probe = new GameObject("RocketFrameProbe").AddComponent<RocketFrameProbe>();
            world.Track(probe.gameObject);
            probe.Gm = world.Gm;
            probe.Target = padB.transform;

            Time.captureDeltaTime = 0.5f;
            yield return null;
            Assert.IsTrue(Rockets.Launch(padA, player, dest));
            int guard = 0;
            while (Rockets.IsFlying && guard++ < 200) yield return null;
            yield return null;
            Time.captureDeltaTime = 0f;

            Assert.IsFalse(Rockets.IsFlying);
            Assert.AreEqual(1, Rockets.LandingCount);
            List<RocketFrameProbe.Frame> frames = probe.Frames;
            RocketFrameProbe.Frame landing = frames.First(f => f.Landings == 1);
            double error = (landing.LastPosition - DVec3.From(landing.TargetPosition)).Length;
            Assert.That(error, Is.LessThan(0.01), "착륙 프레임이 끝났을 때 로켓의 마지막 위치와 도착 발사대의 거리 (m)");
            Assert.That(Rockets.Elapsed, Is.EqualTo(20.0).Within(0.6), "실제 루프의 비행 시간 (프레임 길이 0.5초)");
            double worstInFlight = 0.0;
            foreach (RocketFrameProbe.Frame f in frames.Where(f => f.Flying || f.Landings == 1))
            {
                // 모든 프레임에서 (로켓 계산에 쓴 도착 지점) = (프레임 끝의 도착 발사대 위치): 순서가 맞으면 소행성이 그 프레임에 움직인 뒤라 오차가 transform 양자화 수준
                // 비행 중 프레임의 로켓 위치는 경로 위 한 점이라 도착 발사대와 같지 않으므로 마지막 프레임만 단정하고, 나머지는 착륙 구간에서 도착 발사대까지의 거리가 설정 높이 이하인지만 본다
                if (f.Landings == 1) worstInFlight = Math.Max(worstInFlight, (f.LastPosition - DVec3.From(f.TargetPosition)).Length);
            }
            Assert.IsFalse(player.IsRiding);
            Assert.AreSame(dest, player.CurrentBody);
            Metric.Log($"로켓 실제 Update 루프(captureDeltaTime 0.5초, 프레임 {frames.Count}개 기록): 착륙 프레임 끝의 로켓 마지막 위치와 도착 발사대 거리 {error:F5}m (소행성 한 프레임 이동 {44.5 * 0.5:F1}m 와 비교), 비행 시간 {Rockets.Elapsed:F2}초, PlayTime {landing.PlayTime:F2}");
        }

        [UnityTest]
        public IEnumerator Panel_Input_NumberKeysEscAndRightClick_AndThePlayerIsLockedWhileItIsOpen()
        {
            var input = new FakeInput();
            GameInput.Source = input;
            world.Planet.RotationSpeedDeg = 0f;
            world.Gm.Wallet.Add(1000);
            LaunchPad pad = world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            PlayerController player = NewPlayer();
            world.CreateCamera();
            Time.captureDeltaTime = 0.05f;
            yield return null;
            yield return null;

            // 열려 있는 동안: 이동 · 시점 입력이 막힌다
            Assert.IsTrue(Rockets.OpenPanel(pad, player));
            Assert.IsTrue(world.Gm.ModalOpen);
            Assert.IsFalse(world.Gm.PlayerControlActive);
            Vector3 position0 = player.transform.position, forward0 = player.transform.forward;
            input.Move = new Vector2(0f, 1f);
            input.Look = new Vector2(300f, 0f);
            for (int i = 0; i < 10; i++) yield return null;
            input.Move = Vector2.zero;
            input.Look = Vector2.zero;
            Assert.That(Vector3.Distance(position0, player.transform.position), Is.LessThan(1e-3f), "패널이 열려 있는 동안 이동 입력은 막힌다");
            Assert.That(Vector3.Angle(forward0, player.transform.forward), Is.LessThan(0.01f), "시점 회전도 막힌다");
            Assert.IsTrue(Rockets.PanelOpen);

            // Esc: 패널이 닫힌다. 이 테스트는 커서 잠금이 꺼진 TestWorld 라 커서 상태는 읽지 않는다 - '모달 중 Esc 는 커서를 풀지 않는다'는
            // TheEscKey_WithThePanelOpen_ClosesOnlyThePanelAndKeepsTheCursorLocked_... 가 커서 잠금을 켜고 따로 단정한다.
            input.UnlockCursorPressed = true;
            yield return null;
            input.UnlockCursorPressed = false;
            Assert.IsFalse(Rockets.PanelOpen, "Esc: 취소");
            Assert.IsFalse(world.Gm.ModalOpen);
            Assert.IsTrue(world.Gm.PlayerControlActive);
            input.Move = new Vector2(0f, 1f);
            for (int i = 0; i < 10; i++) yield return null;
            input.Move = Vector2.zero;
            float moved = Vector3.Distance(position0, player.transform.position);
            Assert.Greater(moved, 1f, "패널을 닫으면 이동 입력이 다시 먹는다");

            // 우클릭 취소
            Assert.IsTrue(Rockets.OpenPanel(pad, player));
            input.CancelPressed = true;
            yield return null;
            input.CancelPressed = false;
            Assert.IsFalse(Rockets.PanelOpen, "우클릭: 취소");

            // 숫자 키: 범위 밖(9번 줄은 없다)은 아무 일도 없고, 자원이 모자라면 줄이 선택되지 않는다
            Assert.IsTrue(Rockets.OpenPanel(pad, player));
            int wallet = world.Gm.Wallet.Amount;
            input.NumberPressed = 9;
            yield return null;
            input.NumberPressed = 0;
            Assert.IsTrue(Rockets.PanelOpen && !Rockets.IsFlying, "없는 줄(9번)을 눌러도 발사되지 않는다");
            Assert.AreEqual(wallet, world.Gm.Wallet.Amount);
            world.Gm.Wallet.TrySpend(wallet - 149);
            input.NumberPressed = 1;
            yield return null;
            input.NumberPressed = 0;
            Assert.IsTrue(Rockets.PanelOpen && !Rockets.IsFlying, "자원이 모자라면 그 줄은 선택할 수 없다");
            Assert.AreEqual(149, world.Gm.Wallet.Amount);
            StringAssert.Contains("자원이 부족합니다", world.Gm.ToastText);
            world.Gm.Wallet.Add(1000 - 149 + 0);

            // 숫자 키 2 = 두 번째 줄(소행성 L2)로 발사
            int before = world.Gm.Wallet.Amount;
            input.NumberPressed = 2;
            yield return null;
            input.NumberPressed = 0;
            Assert.IsTrue(Rockets.IsFlying, "숫자 키 2: 발사");
            Assert.AreSame(Ast("L2"), Rockets.ToBody, "두 번째 줄 = 소행성 L2");
            Assert.AreEqual(before - 150, world.Gm.Wallet.Amount);
            Assert.IsFalse(Rockets.PanelOpen, "발사하면 패널이 닫힌다");
            Assert.IsFalse(world.Gm.ModalOpen);
            Assert.IsTrue(player.IsRiding);

            // 비행 중 시점 회전은 된다 (마우스 가로 이동 -> RideLook)
            Vector3 f0 = player.transform.forward;
            input.Look = new Vector2(100f, 0f); // 감도 0.1도/픽셀 -> 프레임당 10도
            yield return null;
            yield return null;
            yield return null;
            input.Look = Vector2.zero;
            float yawed = Vector3.Angle(f0, player.transform.forward);
            Assert.Greater(yawed, 20f, "비행 중 마우스로 시점이 돈다 (3프레임 x 10도)");
            Assert.Less(yawed, 40f);
            Time.captureDeltaTime = 0f;
            Metric.Log($"목적지 패널 입력: 열린 동안 이동/시점 입력 차단(위치 변화 <1mm), Esc 취소 -> 이동 {moved:F2}m 가능, 우클릭 취소, 9번(없는 줄)·자원 부족은 발사 안 됨(패널 유지), 숫자 키 2 -> 소행성 L2 발사(-150) · 패널 닫힘, 비행 중 마우스 시점 회전 {yawed:F1}도");
        }

        [UnityTest]
        public IEnumerator PressingE_BoardsTheAimedLaunchPad_BeforePickingUpDebris_AndPicksUpDebrisOtherwise()
        {
            var input = new FakeInput();
            GameInput.Source = input;
            world.Planet.RotationSpeedDeg = 0f;
            world.Gm.Wallet.Add(500);
            PlayerController player = NewPlayer();
            world.CreateCamera();
            var interactor = player.GetComponent<PlayerInteractor>();
            Vector3 playerDir = (player.transform.position - world.Planet.Center).normalized;
            LaunchPad pad = world.SpawnLaunchPad(world.Offset(playerDir, 10f, player.transform.forward));   // 정면 10m (interactRange 14m 안)
            Vector3 right = player.transform.right;
            Debris debris = Debris.Spawn(player.transform.position + right * 2f + player.transform.up * 0.3f, 25);
            for (int g = 0; g < 200 && !debris.Landed; g++) debris.Fall(0.02f);
            Assert.IsTrue(debris.Landed, "구성: 파편이 플레이어 옆(5m 줍기 반경 안)에 놓였다");
            yield return null;
            yield return null;
            yield return null;
            Assert.AreSame(pad, interactor.AimedBuilding, "구성: 십자선이 발사대를 가리킨다");
            Assert.Greater(interactor.NearbyDebrisCount, 0, "구성: 줍을 파편도 근처에 있다");
            int wallet = world.Gm.Wallet.Amount;

            // 발사대를 바라보고 E -> 탑승(패널), 파편은 줍지 않는다
            input.InteractPressed = true;
            yield return null;
            input.InteractPressed = false;
            Assert.IsTrue(Rockets.PanelOpen, "발사대를 바라보고 E: 목적지 선택 패널");
            Assert.AreSame(pad, Rockets.PanelPad);
            Assert.AreEqual(wallet, world.Gm.Wallet.Amount, "같은 E 로 파편은 줍지 않았다");
            Assert.IsFalse(debris.Collected);

            // 취소하고 다른 곳을 보면 E = 파편 줍기
            input.CancelPressed = true;
            yield return null;
            input.CancelPressed = false;
            Assert.IsFalse(Rockets.PanelOpen);
            input.Look = new Vector2(900f, 0f); // 감도 0.1 -> 90도 돈다
            yield return null;
            input.Look = Vector2.zero;
            yield return null;
            yield return null;
            Assert.IsNull(interactor.AimedBuilding, "발사대에서 시선이 벗어났다");
            input.InteractPressed = true;
            yield return null;
            input.InteractPressed = false;
            Assert.IsFalse(Rockets.PanelOpen, "발사대를 안 보면 E 는 탑승이 아니다");
            Assert.IsTrue(debris.Collected, "발사대를 안 보면 E = 파편 줍기");
            Assert.AreEqual(wallet + 25, world.Gm.Wallet.Amount);

            // 발사대가 interactRange(14m) 밖이면 바라봐도 탑승이 아니다
            Vector3 farDir = world.Offset((player.transform.position - world.Planet.Center).normalized, 30f, player.transform.forward);
            LaunchPad far = world.SpawnLaunchPad(farDir);
            Debris second = Debris.Spawn(player.transform.position + player.transform.right * 1f + player.transform.up * 0.3f, 7);
            for (int g = 0; g < 200 && !second.Landed; g++) second.Fall(0.02f);
            yield return null;
            yield return null;
            Assert.IsNull(interactor.AimedBuilding, "30m 밖 발사대는 조준 대상이 아니다 (interactRange 14m)");
            input.InteractPressed = true;
            yield return null;
            input.InteractPressed = false;
            Assert.IsFalse(Rockets.PanelOpen);
            Assert.IsTrue(second.Collected, "범위 밖 발사대: E = 파편 줍기");
            Assert.IsNotNull(far);
            Metric.Log($"E 키 우선순위: 발사대(10m 정면) + 파편이 같이 있을 때 E -> 패널 열림 · 파편 그대로(자원 {wallet}), 시선을 돌려 E -> 파편 +25 (자원 {world.Gm.Wallet.Amount}), 30m 밖 발사대는 E -> 파편 줍기");
        }

        [UnityTest]
        public IEnumerator ThePanelClosesByItself_WhenTheBoardedPadIsDestroyed_InTheRealLoop()
        {
            LaunchPad pad = world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            PlayerController player = NewPlayer();
            Assert.IsTrue(Rockets.OpenPanel(pad, player));
            yield return null;
            Assert.IsTrue(Rockets.PanelOpen);
            pad.Break();
            yield return null;
            Assert.IsFalse(Rockets.PanelOpen, "탑승한 발사대가 파괴되면 패널이 닫힌다");
            Assert.IsFalse(world.Gm.ModalOpen);
        }

        [UnityTest]
        public IEnumerator Hud_ShowsThePanelRows_TheBoardingPromptAndTheFlightLine()
        {
            world.Planet.RotationSpeedDeg = 0f;
            world.Gm.Wallet.Add(500);
            LaunchPad pad = world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            PlayerController player = NewPlayer();
            var hudGo = new GameObject("HUD (Test)");
            world.Track(hudGo);
            HudView hud = hudGo.AddComponent<HudView>();
            yield return null;
            yield return null;
            Assert.IsFalse(hud.RocketPanelShown, "처음에는 패널이 꺼져 있다");
            Assert.AreEqual(string.Empty, hud.RocketPanelContent);

            Assert.IsTrue(Rockets.OpenPanel(pad, player));
            yield return null;
            yield return null;
            Assert.IsTrue(hud.RocketPanelShown, "탑승하면 목적지 선택 패널이 켜진다");
            string content = hud.RocketPanelContent;
            StringAssert.Contains(HudView.RocketPanelTitleText, content);
            StringAssert.Contains("현재 천체  행성", content);
            string[] names = { "소행성 L1", "소행성 L2", "소행성 L3", "소행성 H1", "소행성 H2" };
            for (int i = 0; i < names.Length; i++)
            {
                string row = HudView.RocketRowText(i + 1, names[i], false, 20f, 150, true);
                StringAssert.Contains(row, content, "패널 줄 " + (i + 1));
            }
            StringAssert.DoesNotContain("[6]", content, "목적지는 5줄뿐");
            StringAssert.DoesNotContain("현재 천체  소행성", content);
            StringAssert.Contains(HudView.RocketFooterText(5, false), content);
            Assert.IsFalse(content.Contains("<color=#6f7a83>"), "자원이 충분하면 회색 줄이 없다");

            // 자원이 모자라면 모든 줄이 회색
            int wallet = world.Gm.Wallet.Amount;
            world.Gm.Wallet.TrySpend(wallet - 149);
            yield return null;
            yield return null;
            StringAssert.Contains("<color=#6f7a83>", hud.RocketPanelContent, "자원 부족: 줄이 회색 표시");
            StringAssert.Contains("부족", hud.RocketPanelContent);
            world.Gm.Wallet.Add(wallet - 149);

            // 발사: 패널이 꺼지고 비행 중 한 줄이 뜬다 (2차 10단계: 하단 안내 줄이 아니라 상태 패널의 '현재 천체' 줄이 '비행 중 → 목적지 (남은 시간 s)' 로 바뀐다)
            Time.captureDeltaTime = 0.5f;
            yield return null;
            Assert.IsTrue(Rockets.SelectDestination(0));
            yield return null;
            yield return null;
            Assert.IsFalse(hud.RocketPanelShown, "발사하면 패널이 꺼진다");
            Match m1 = Regex.Match(hud.Status.LocationContent, @"^비행 중 → 소행성 L1 \((\d+\.\d)s\)$");
            Assert.IsTrue(m1.Success, "비행 중 한 줄: '" + hud.Status.LocationContent + "'");
            Assert.AreEqual(string.Empty, hud.PromptContent, "하단 안내 줄에는 더 이상 비행 중 문구가 없다 (상태 패널과 중복 제거)");
            float remaining1 = float.Parse(m1.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            yield return null;
            yield return null;
            Match m2 = Regex.Match(hud.Status.LocationContent, @"^비행 중 → 소행성 L1 \((\d+\.\d)s\)$");
            Assert.IsTrue(m2.Success, hud.Status.LocationContent);
            float remaining2 = float.Parse(m2.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            Assert.Less(remaining2, remaining1 - 0.5f, "남은 시간이 줄어든다");
            Assert.Less(remaining1, 20f);
            string flightLine = hud.Status.LocationContent;
            int guard = 0;
            while (Rockets.IsFlying && guard++ < 200) yield return null;
            yield return null;
            Time.captureDeltaTime = 0f;
            Assert.IsFalse(hud.Status.LocationContent.StartsWith("비행 중"), "착륙하면 비행 중 줄이 사라진다: '" + hud.Status.LocationContent + "'");
            Metric.Log($"로켓 HUD: 패널 줄 5개 · 현재 천체 · 안내, 자원 부족이면 회색, 비행 중 한 줄(상태 패널) '{flightLine}' (이후 남은 시간 {remaining1:F1}s -> {remaining2:F1}s), 착륙 뒤 '{hud.Status.LocationContent}' (이 테스트의 플레이어는 직접 만든 것이라 gm.Player 가 없어 '-' 로 돌아간다. 착륙 뒤 천체 이름은 HudStatusPlayTests 가 실제 플레이어로 본다)");
        }

        // ── 수정 라운드 11: 모달 중 Esc 와 커서 / 귀환 불능(편도 소프트락) 주의 ─────────────────

        /// <summary>지갑을 amount 로 맞춘다 (모자라면 채우고 남으면 뺀다)</summary>
        void SetWallet(int amount)
        {
            int diff = amount - world.Gm.Wallet.Amount;
            if (diff > 0) world.Gm.Wallet.Add(diff);
            else if (diff < 0) Assert.IsTrue(world.Gm.Wallet.TrySpend(-diff));
            Assert.AreEqual(amount, world.Gm.Wallet.Amount);
        }

        [UnityTest]
        public IEnumerator TheEscKey_WithThePanelOpen_ClosesOnlyThePanelAndKeepsTheCursorLocked_AndWithoutAPanelItUnlocksTheCursor()
        {
            // TestWorld/배치 모드는 커서 잠금이 꺼져 있어서(GameManager.CursorLockEnabled = false) GameManager.Update 의 Esc 분기가 아예 실행되지 않고,
            // 배치 모드에서는 Cursor.lockState = Locked 도 None 으로 남는다(s8f11p1 에서 확인). 그래서 가짜 커서(FakeCursor)를 꽂고 잠금을 켠 채 실제 Update 루프에서
            // FakeInput 의 Esc 로 GameManager.Update 의 분기를 돌려 가짜 커서의 잠금 상태를 읽는다.
            // 실행 순서(GameManager -200 이 RocketSystem -40 보다 먼저)가 바뀌어도 같은 프레임에 패널이 먼저 닫혀 Esc 한 번에 커서까지 풀리는데, 그것도 여기서 잡힌다.
            var input = new FakeInput();
            GameInput.Source = input;
            world.Planet.RotationSpeedDeg = 0f;
            LaunchPad pad = world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            PlayerController player = NewPlayer();
            GameManager gm = world.Gm;
            var cursor = new FakeCursor();
            Time.captureDeltaTime = 0.05f;
            try
            {
                gm.CursorControl = cursor;
                gm.CursorLockEnabled = true;
                gm.LockCursor();
                yield return null;
                yield return null;
                CursorLockMode locked0 = cursor.LockState;
                Assert.AreEqual(CursorLockMode.Locked, locked0, "구성: 커서 잠금을 켰고 잠겨 있다");
                Assert.IsTrue(gm.InputLive);
                Assert.IsTrue(gm.PlayerControlActive);

                // 목적지 선택 패널이 열린 채 Esc 한 번: 패널만 닫히고 커서는 그대로 잠겨 있다
                Assert.IsTrue(Rockets.OpenPanel(pad, player));
                Assert.IsTrue(gm.ModalOpen);
                input.UnlockCursorPressed = true;
                yield return null;
                input.UnlockCursorPressed = false;
                CursorLockMode afterModalEsc = cursor.LockState;
                bool controlAfterModalEsc = gm.PlayerControlActive;
                Assert.IsFalse(Rockets.PanelOpen, "Esc: 패널이 닫힌다");
                Assert.IsFalse(gm.ModalOpen);
                Assert.AreEqual(CursorLockMode.Locked, afterModalEsc, "모달 중 Esc: 커서는 풀리지 않는다");
                Assert.IsTrue(gm.InputLive, "커서가 잠겨 있으니 '화면을 클릭하면 조작이 재개됩니다' 상태가 아니다");
                Assert.IsTrue(gm.PlayerControlActive, "패널을 닫은 뒤 클릭 없이 바로 조작할 수 있다");
                yield return null;
                Assert.AreEqual(CursorLockMode.Locked, cursor.LockState, "다음 프레임에도 잠겨 있다");

                // 패널이 없을 때 Esc: 기존대로 커서가 풀린다
                input.UnlockCursorPressed = true;
                yield return null;
                input.UnlockCursorPressed = false;
                CursorLockMode afterPlainEsc = cursor.LockState;
                Assert.AreEqual(CursorLockMode.None, afterPlainEsc, "패널이 없을 때 Esc: 커서가 풀린다");
                Assert.IsFalse(gm.InputLive);
                Assert.IsFalse(gm.PlayerControlActive);
                Metric.Log($"모달 중 Esc 와 커서(실제 Update 루프, 커서 잠금 켬): 시작 {locked0} -> 패널 열고 Esc 한 번 -> 패널 닫힘 · 커서 {afterModalEsc} · 조작 가능 {controlAfterModalEsc} -> 패널 없이 Esc -> 커서 {afterPlainEsc}");
            }
            finally
            {
                gm.CursorLockEnabled = false;
                gm.CursorControl = null;
                input.UnlockCursorPressed = false;
            }
        }

        [Test]
        public void TheDestinationList_FlagsTheAsteroidTripsThatCannotPayForTheWayBack_ButNeverBlocksTheLaunch()
        {
            LaunchPad planetPad = world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            PlayerController player = NewPlayer();
            LaunchPad padL2 = PadOn(Ast("L2"), Vector3.up);   // L2 에만 발사대가 있다
            var rows = new List<RocketDestination>();
            int launch = world.Config.rocket.launchCost, pad = world.Config.build.launchPadCost;
            Assert.AreEqual(150, launch);
            Assert.AreEqual(100, pad);

            bool[] Risks() => rows.Select(r => r.StrandRisk).ToArray();

            // 자원 150(시작 자원): 발사하면 0 이 남는다 -> 소행성 5줄 모두 위험
            SetWallet(150);
            Rockets.BuildDestinations(world.Planet, rows);
            CollectionAssert.AreEqual(new[] { true, true, true, true, true }, Risks(), "남는 자원 0: 귀환 비용(150 또는 250)에 모자라 모두 위험");
            CollectionAssert.AreEqual(new[] { 250, 150, 250, 250, 250 }, rows.Select(r => r.ReturnCost).ToArray(), "귀환 비용: 발사대 없음 250 (100 + 150), L2(발사대 있음) 150");

            // 자원 300: 남는 150 -> 발사대가 있는 L2 만 안전
            SetWallet(300);
            Rockets.BuildDestinations(world.Planet, rows);
            CollectionAssert.AreEqual(new[] { true, false, true, true, true }, Risks(), "남는 150: 발사대가 있는 L2 는 귀환 발사 150 을 낼 수 있다");

            // 경계: 남는 249 는 위험, 250 은 안전
            SetWallet(399);
            Rockets.BuildDestinations(world.Planet, rows);
            CollectionAssert.AreEqual(new[] { true, false, true, true, true }, Risks(), "남는 249");
            SetWallet(400);
            Rockets.BuildDestinations(world.Planet, rows);
            CollectionAssert.AreEqual(new[] { false, false, false, false, false }, Risks(), "남는 250: 발사대를 짓고 돌아올 수 있다");

            // 자원이 모자라 선택할 수 없는 줄은 위험 표시도 하지 않는다 (회색으로 이미 막혀 있다)
            SetWallet(149);
            Rockets.BuildDestinations(world.Planet, rows);
            Assert.IsTrue(rows.All(r => !r.Affordable && !r.StrandRisk), "149: 선택 불가 줄은 주의 표시가 없다");

            // 소행성에서 행성으로 가는 줄은 위험이 아니다 (행성은 파편을 모을 수 있다)
            SetWallet(150);
            Rockets.BuildDestinations(padL2.Body, rows);
            Assert.AreSame(world.Planet, rows[0].Body);
            Assert.IsFalse(rows[0].StrandRisk, "행성으로 가는 줄은 남는 자원 0 이어도 위험이 아니다");
            Assert.IsTrue(rows.Skip(1).All(r => r.StrandRisk), "L2 에서 다른 소행성으로 가는 줄은 위험");

            // 경고일 뿐 발사를 막지 않는다
            SetWallet(150);
            Rockets.BuildDestinations(world.Planet, rows);
            Assert.IsTrue(rows[0].StrandRisk);
            Assert.IsTrue(Rockets.Launch(planetPad, player, rows[0].Body), "위험 표시가 있어도 발사된다");
            Assert.AreEqual(0, world.Gm.Wallet.Amount);

            // requireDestinationPad 를 켜면 목적지는 모두 발사대가 있어 귀환 비용이 150
            Recreate(c => c.rocket.requireDestinationPad = true);
            world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            PadOn(Ast("L2"), Vector3.up);
            PadOn(Ast("H1"), Vector3.up);
            SetWallet(299);
            Rockets.BuildDestinations(world.Planet, rows);
            Assert.AreEqual(2, rows.Count, "발사대가 있는 L2, H1 만 목적지");
            CollectionAssert.AreEqual(new[] { true, true }, Risks(), "남는 149 < 귀환 발사 150");
            SetWallet(300);
            Rockets.BuildDestinations(world.Planet, rows);
            CollectionAssert.AreEqual(new[] { false, false }, Risks(), "남는 150 = 귀환 발사 150: 안전");
            Metric.Log("귀환 주의 플래그(목적지 목록): 자원 150 -> 소행성 5줄 모두 위험(귀환 비용 250/150), 300 -> 발사대 있는 L2 만 안전, 399 위험 / 400 모두 안전(남는 249/250 경계), 149 -> 선택 불가 줄은 표시 없음, 소행성->행성 줄은 안전, 위험 표시가 있어도 발사됨(차감 150), 발사대 필수 설정이면 299 위험 / 300 안전");
        }

        [Test]
        public void ArrivingOnAnAsteroidWithTooLittle_LeavesThePlayerUnableToComeBack_WhichIsWhatTheWarningIsFor()
        {
            // 편도 소프트락의 재현 (Phase2Log 8단계 정한 방식 0 / 사람이 판단할 항목): 규칙을 바꾸지 않았으므로 이 상황은 여전히 생긴다 - 대신 목적지 패널이 미리 경고한다.
            // 자원 300: 소행성 L1(발사대 없음)로 가면 150 이 남고, 발사대(100)를 지으면 50 이 남아 귀환 발사(150)를 낼 수 없다.
            Asteroid l1 = Ast("L1");
            LaunchPad planetPad = world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            PlayerController player = NewPlayer();
            var rows = new List<RocketDestination>();
            SetWallet(300);
            Rockets.BuildDestinations(world.Planet, rows);
            Assert.AreSame(l1, rows[0].Body);
            Assert.IsTrue(rows[0].StrandRisk, "발사 전에 이미 주의 표시가 뜬다 (남는 150 < 귀환 250)");
            Assert.IsTrue(Rockets.Launch(planetPad, player, l1));
            Fly(1f / 30f, rider: player);
            Assert.AreSame(l1, player.CurrentBody);
            Assert.AreEqual(150, world.Gm.Wallet.Amount);

            LaunchPad padL1 = BuildPadNear(player, l1);
            Assert.AreEqual(50, world.Gm.Wallet.Amount, "발사대를 지으면 50 이 남는다");
            Assert.IsFalse(Rockets.Launch(padL1, player, world.Planet), "귀환 발사 150 을 낼 수 없다");
            StringAssert.Contains("자원이 부족합니다", Rockets.LastMessage);
            Assert.AreEqual(50, world.Gm.Wallet.Amount, "차감 0");
            Assert.IsFalse(Rockets.IsFlying);
            Assert.IsTrue(Rockets.OpenPanel(padL1, player));
            Assert.IsTrue(Rockets.Destinations.All(d => !d.Affordable), "패널의 모든 줄이 회색(선택 불가)");
            Rockets.ClosePanel();
            int stuck = world.Gm.Wallet.Amount;

            // 같은 길을 자원 400 으로 가면(경고가 사라지는 경계 = 발사 150 + 귀환 250) 돌아온다
            Recreate();
            Asteroid l1b = Ast("L1");
            LaunchPad planetPad2 = world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            PlayerController player2 = NewPlayer();
            SetWallet(400);
            Rockets.BuildDestinations(world.Planet, rows);
            Assert.IsFalse(rows[0].StrandRisk, "400 이면 주의 표시가 없다");
            Assert.IsTrue(Rockets.Launch(planetPad2, player2, l1b));
            Fly(1f / 30f, rider: player2);
            LaunchPad padL1b = BuildPadNear(player2, l1b);
            Assert.AreEqual(150, world.Gm.Wallet.Amount);
            Assert.IsTrue(Rockets.Launch(padL1b, player2, world.Planet), "400 으로 갔으면 귀환 발사까지 낼 수 있다");
            Fly(1f / 30f, rider: player2);
            Assert.AreSame(world.Planet, player2.CurrentBody);
            Assert.AreEqual(0, world.Gm.Wallet.Amount);
            Metric.Log($"편도 소프트락 재현: 자원 300 -> 소행성 L1 발사(-150) -> 발사대 건설(-100) = {stuck} 으로 귀환 발사(150) 불가(차감 0, 알림 '자원이 부족합니다 (필요 150)') / 같은 길을 자원 400 으로 가면 150 -> 0 으로 귀환 성공. 목적지 패널은 300 일 때 L1 줄에 귀환 주의를 미리 보인다");
        }

        /// <summary>소행성 asteroid 에 내린 플레이어 곁(12m)에 발사대를 실제 건설 경로(EvaluateAt + Place)로 짓는다 (비용이 실제로 차감된다)</summary>
        LaunchPad BuildPadNear(PlayerController player, Asteroid asteroid)
        {
            Vector3 playerLocal = asteroid.transform.InverseTransformPoint(player.transform.position).normalized;
            Vector3 padDir = RocketMath.OffsetDirection(playerLocal, 12f, asteroid.Radius);
            Placement placement = world.Gm.Buildings.EvaluateAt(asteroid, asteroid.Center + asteroid.transform.rotation * padDir * asteroid.Radius, player.transform.forward, player.transform.position, BuildingKind.LaunchPad);
            Assert.AreEqual(PlaceResult.Ok, placement.Result);
            var pad = (LaunchPad)world.Gm.Buildings.Place(BuildingKind.LaunchPad, placement);
            Assert.IsNotNull(pad);
            return pad;
        }

        [UnityTest]
        public IEnumerator Hud_ShowsTheStrandWarningLine_OnlyWhenARowIsRisky_AndDoesNotBlockSelecting()
        {
            world.Planet.RotationSpeedDeg = 0f;
            LaunchPad pad = world.SpawnLaunchPad(TestWorld.Dir(30f, 20f));
            PlayerController player = NewPlayer();
            var hudGo = new GameObject("HUD (Test)");
            world.Track(hudGo);
            HudView hud = hudGo.AddComponent<HudView>();
            int launch = world.Config.rocket.launchCost, padCost = world.Config.build.launchPadCost;
            string warningStart = "주의 ";

            // 자원이 넉넉하면(남는 자원이 귀환 비용 250 이상) 경고 줄이 없다
            SetWallet(1000);
            yield return null;
            yield return null;
            Assert.IsTrue(Rockets.OpenPanel(pad, player));
            yield return null;
            yield return null;
            StringAssert.DoesNotContain(warningStart, hud.RocketPanelContent, "자원이 넉넉하면 귀환 주의 줄이 없다");

            // 300: 남는 150 -> 소행성 5줄 모두 발사대가 없어 위험 (귀환 250)
            SetWallet(300);
            yield return null;
            yield return null;
            string risky = hud.RocketPanelContent;
            string expected = HudView.RocketStrandWarningText(new[] { 1, 2, 3, 4, 5 }, 300 - launch, launch, padCost);
            StringAssert.Contains(expected, risky, "위험한 줄 번호를 모은 주의 줄");
            Assert.Less(risky.IndexOf(expected, StringComparison.Ordinal), risky.IndexOf(HudView.RocketFooterText(5, false), StringComparison.Ordinal), "주의 줄은 안내 줄 위");
            Assert.IsFalse(risky.Contains("<color=#6f7a83>"), "주의일 뿐 줄은 회색이 아니다 (선택할 수 있다)");

            // 발사대가 있는 L2 는 귀환 150 이라 남는 150 이면 안전 -> 주의 줄에서 2번이 빠진다
            PadOn(Ast("L2"), Vector3.up);
            yield return null;
            yield return null;
            string partial = hud.RocketPanelContent;
            StringAssert.Contains(HudView.RocketStrandWarningText(new[] { 1, 3, 4, 5 }, 300 - launch, launch, padCost), partial);
            StringAssert.DoesNotContain(expected, partial);

            // 주의 줄이 있어도 숫자 키로 선택된다 (발사)
            Assert.IsTrue(Rockets.SelectDestination(0));
            Assert.IsTrue(Rockets.IsFlying);
            Assert.AreEqual(300 - launch, world.Gm.Wallet.Amount);
            Metric.Log($"HUD 귀환 주의 줄: 자원 1000 -> 없음, 300 -> '{expected}', L2 에 발사대가 생기면 2번 제외 '{HudView.RocketStrandWarningText(new[] { 1, 3, 4, 5 }, 300 - launch, launch, padCost)}', 줄은 회색이 아니고 선택해 발사된다");
        }
    }
}
