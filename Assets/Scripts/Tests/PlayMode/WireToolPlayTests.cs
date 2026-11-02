using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 전선 도구 (3차 3단계, <see cref="BuildController"/> + <see cref="WireService"/>): 건물 둘을 차례로 클릭해 잇는 흐름의 규칙 - 길이 100m (99.9 / 100.1m) · 비용 25m 마다 1 (올림) ·
    /// 연결 수 (일반 건물 1 / 기둥 Mk1 4 · Mk2 7 · Mk3 10 / 송전탑 4) · 자원이 모자라면 지출 0 · 다른 천체 거부 · 거부되면 선택이 남는다 · 송전탑끼리 300m · 송수신기도 전선 하나 ·
    /// 빈 땅 클릭 = Mk1 기둥 자동 설치 + 연결(기둥 + 전선 합계 비용, 선택이 새 기둥으로 이동, 실패하면 기둥도 지출도 없다) · 우클릭 순서(선택 취소 -> 가리킨 전선 철거 + 환불 -> 도구 취소) ·
    /// 기둥이 파괴되면 붙은 전선도 사라지고 지불액을 돌려준다 · 기둥 도구 키(= [ ])와 실제 프레임의 클릭 · 미리보기 판정(청록 / 빨강, HUD 가 읽는 값).
    /// 건물의 전선 고정점은 float transform 이라 길이 경계는 +-0.1m 여유로 보고, 정확한 경계(99.9 / 100 / 100.1)는 EditMode <c>WireMathTests</c> 가 double 로 본다.
    /// 전선은 규칙 없는 <c>Power.Connect</c> 가 아니라 도구(<c>HandleWireClick</c> 등)나 <c>gm.Wiring</c> 으로만 잇는다.
    /// </summary>
    public class WireToolPlayTests
    {
        TestWorld world;

        GameManager Gm => world.Gm;
        WireService Wiring => world.Gm.Wiring;
        PowerNetwork Power => world.Gm.Power;
        WireConfig Cfg => world.Config.wire;

        static readonly Vector3 Origin = TestWorld.Dir(30f, 20f);

        [SetUp]
        public void SetUp()
        {
            world = TestWorld.Create(asteroids: true);
            world.Planet.RotationSpeedDeg = 0f;   // 실제 프레임 시험에서 건물이 플레이어 앞에서 밀려나지 않게
            SetWallet(1000);
        }

        [TearDown]
        public void TearDown() => world.Dispose();

        void SetWallet(int amount)
        {
            // 작은 금액은 전선 경계 시험용 나무만, 큰 준비금은 총점을 보존해 두 성분을 마련한다.
            world.SetFunds(amount <= 33 ? amount : amount / 2, amount <= 33 ? 0 : amount - amount / 2);
        }

        /// <summary>플레이어를 세우고 전선 도구를 든 건설 컨트롤러 (프레임 없이 HandleWireClick 등을 직접 부르는 시험용)</summary>
        BuildController WireTool()
        {
            world.CreateCamera();
            PlayerController player = world.SpawnPlayer(Vector3.up);
            var build = player.GetComponent<BuildController>();
            build.SelectTool(BuildTool.Wire);
            return build;
        }

        /// <summary>from 방향에서 지표를 따라 meters 만큼 앞(월드 +Z 쪽)으로 간 곳에 건물을 세운다 (점유 검사 없이 바로)</summary>
        Building SpawnAt(BuildingKind kind, Vector3 from, float meters)
        {
            return world.SpawnBuilding(kind, world.Offset(from, meters, Vector3.forward));
        }

        /// <summary>b 를 a 와의 직선 방향으로 움직여 두 전선 고정점 사이 거리를 target(m) 에 맞춘다 (실제로 맞춰진 거리를 돌려준다)</summary>
        static float SetAnchorDistance(Building a, Building b, float target)
        {
            for (int i = 0; i < 6; i++)
            {
                Vector3 delta = b.WireAnchorPosition - a.WireAnchorPosition;
                float length = delta.magnitude;
                if (Mathf.Abs(length - target) < 0.005f) break;
                b.transform.position += delta.normalized * (target - length);
            }
            return Vector3.Distance(a.WireAnchorPosition, b.WireAnchorPosition);
        }

        /// <summary>전선 도구로 a 를 클릭하고 b 를 클릭한다</summary>
        static void Click(BuildController build, Building a, Building b)
        {
            build.HandleWireClick(a);
            build.HandleWireClick(b);
        }

        /// <summary>fromDir 에서 meters 앞의 빈 땅에 Mk1 기둥을 세울 수 있는지의 배치 판정 (플레이어 거리 검사 없이)</summary>
        Placement PoleSpot(Vector3 fromDir, float meters)
        {
            Vector3 point = world.SurfacePoint(world.Offset(fromDir, meters, Vector3.forward));
            return Gm.Buildings.EvaluateAt(Gm.Planet, point, Vector3.forward, null, BuildingKind.WirePoleMk1);
        }

        /// <summary>두 건물을 잇는 전선의 가운데 근처를 똑바로 바라보는 시선 광선 (우클릭 철거용)</summary>
        Ray RayAtTheMiddleOf(Building a, Building b)
        {
            var curve = new WireCurve(world.Planet, a.WireAnchorPosition, b.WireAnchorPosition, false, Cfg, world.Config.fx.wireSegmentLength);
            Vector3 mid = curve.Point(curve.Segments / 2);
            Vector3 along = (b.WireAnchorPosition - a.WireAnchorPosition).normalized;
            Vector3 up = world.Planet.UpAt(mid);
            Vector3 side = Vector3.Cross(up, along).normalized;
            Vector3 eye = mid + up * 1.6f - along * 6f + side * 5f;
            return new Ray(eye, (mid - eye).normalized);
        }

        /// <summary>시선 광선이 전선 도구의 조준 규칙(Hitscan, wire.aimRange)으로 expected 건물을 맞히는지 확인한다 (실제 프레임 시험의 전제)</summary>
        void AssertAimsAt(PlayerController player, Building expected, string label)
        {
            var rig = player.GetComponent<PlayerCameraRig>();
            Assert.IsTrue(Hitscan.Cast(rig.AimRay, Cfg.aimRange, player.transform, out RaycastHit hit), label + ": 시선 광선이 아무것도 맞히지 못한다");
            Assert.AreSame(expected, hit.collider.GetComponentInParent<Building>(), label + ": 시선이 가리키는 건물");
        }

        // ── 비용 · 길이 ─────────────────────────────────────────

        [TestCase(24.9f, 11)]
        [TestCase(25.1f, 22)]
        [TestCase(26f, 22)]
        [TestCase(50.1f, 33)]
        [TestCase(99.9f, 44)]
        public void TheWireCost_ScalesEachRoundedTwentyFiveMeterLengthCost_AndRoundsUp(float meters, int expectedCost)
        {
            BuildController build = WireTool();
            Building a = world.SpawnBuilding(BuildingKind.Turret, Origin);
            Building b = SpawnAt(BuildingKind.Turret, Origin, Mathf.Max(20f, meters - 5f));
            float actual = SetAnchorDistance(a, b, meters);
            Assert.AreEqual(meters, actual, 0.02f, "구성: 두 전선 고정점 사이 " + meters + "m");

            int before = Gm.Wallet.Amount;
            Click(build, a, b);
            Assert.IsTrue(Power.IsLinked(a, b), Gm.ToastText);
            Assert.AreEqual(before - expectedCost, Gm.Wallet.Amount, meters + "m 의 비용");
            Assert.AreEqual(expectedCost, Power.LinkBetween(a, b).Cost, "지불액은 전선에 저장된다");
            StringAssert.StartsWith("전선을 연결했습니다", Gm.ToastText);
            StringAssert.Contains("-나무 " + expectedCost, Gm.ToastText, "알림에 비용이 보인다");
            Assert.IsNull(build.WireFirst, "연결하면 선택이 풀린다");
        }

        [Test]
        public void TheLengthLimit_IsOneHundredMeters_NinetyNinePointNineConnects_AHundredPointOneIsRefused_AndSpendsNothing()
        {
            BuildController build = WireTool();
            Building a = world.SpawnBuilding(BuildingKind.Turret, Origin);
            Building b = SpawnAt(BuildingKind.Turret, Origin, 90f);
            Assert.AreEqual(99.9f, SetAnchorDistance(a, b, 99.9f), 0.02f, "구성: 99.9m");
            Click(build, a, b);
            Assert.IsTrue(Power.IsLinked(a, b), "99.9m 는 이어진다: " + Gm.ToastText);

            Vector3 other = world.Offset(Origin, 300f, Vector3.right);
            Building c = world.SpawnBuilding(BuildingKind.Turret, other);
            Building d = SpawnAt(BuildingKind.Turret, other, 90f);
            Assert.AreEqual(100.1f, SetAnchorDistance(c, d, 100.1f), 0.02f, "구성: 100.1m");
            int wallet = Gm.Wallet.Amount;
            Click(build, c, d);
            Assert.IsFalse(Power.IsLinked(c, d), "100.1m 는 거부");
            StringAssert.Contains("너무 깁니다", Gm.ToastText);
            StringAssert.Contains("최대 100m", Gm.ToastText, "한도를 알려 준다");
            Assert.AreEqual(wallet, Gm.Wallet.Amount, "거부는 지출 0");
            Assert.AreSame(c, build.WireFirst, "거부되면 선택이 남는다 (다른 건물을 다시 조준해 시도)");

            // 선택이 남아 있으니 더 가까운 건물을 클릭하면 바로 이어진다
            Building near = SpawnAt(BuildingKind.Turret, other, 50f);
            build.HandleWireClick(near);
            Assert.IsTrue(Power.IsLinked(c, near), "같은 첫 건물에서 다시 시도: " + Gm.ToastText);
            Assert.IsNull(build.WireFirst);
            Metric.Log("전선 길이 한도: 99.9m 연결 (비용 4) / 100.1m 거부 '" + "전선이 너무 깁니다 (최대 100m)" + "' 지출 0, 선택 유지 후 더 가까운 건물로 재시도 성공");
        }

        // ── 연결 수 ─────────────────────────────────────────────

        [TestCase(BuildingKind.Turret, 1)]
        [TestCase(BuildingKind.Extractor, 3)]
        [TestCase(BuildingKind.ExtractorTier2, 3)]
        [TestCase(BuildingKind.ExtractorTier3, 3)]
        [TestCase(BuildingKind.Pylon, 4)]
        [TestCase(BuildingKind.WirePoleMk1, 4)]
        [TestCase(BuildingKind.WirePoleMk2, 7)]
        [TestCase(BuildingKind.WirePoleMk3, 10)]
        public void EveryBuilding_TakesAsManyWiresAsItsCapacity_AndTheNextClickIsRefused(BuildingKind hubKind, int capacity)
        {
            BuildController build = WireTool();
            Building hub = world.SpawnBuilding(hubKind, Origin);
            Assert.AreEqual(capacity, hub.WireCapacity, hubKind + " 의 연결 수");
            var ring = new List<Building>();
            for (int i = 0; i < capacity + 1; i++) ring.Add(world.SpawnBuilding(BuildingKind.Turret, world.Ring(Origin, 30f, 360f * i / (capacity + 1))));

            for (int i = 0; i < capacity; i++)
            {
                Click(build, hub, ring[i]);
                Assert.IsTrue(Power.IsLinked(hub, ring[i]), (i + 1) + "번째 전선: " + Gm.ToastText);
                Assert.IsNull(build.WireFirst);
            }
            Assert.AreEqual(capacity, Power.WireCountOf(hub));

            int wallet = Gm.Wallet.Amount;
            Click(build, hub, ring[capacity]);
            Assert.IsFalse(Power.IsLinked(hub, ring[capacity]), "한도 + 1 번째는 거부");
            Assert.AreEqual(capacity, Power.WireCountOf(hub));
            StringAssert.Contains("가득 찼습니다", Gm.ToastText);
            StringAssert.Contains(hub.DisplayName, Gm.ToastText, "가득 찬 건물의 이름을 알려 준다");
            Assert.AreEqual(wallet, Gm.Wallet.Amount, "거부는 지출 0");
            Assert.AreSame(hub, build.WireFirst, "거부되면 선택이 남는다");

            // 하나를 철거하면 자리가 생겨 같은 선택으로 바로 이어진다
            Assert.IsTrue(Wiring.TryRemove(hub, ring[0], out int refund));
            Assert.Greater(refund, 0);
            build.HandleWireClick(ring[capacity]);
            Assert.IsTrue(Power.IsLinked(hub, ring[capacity]), "자리가 생기면 이어진다: " + Gm.ToastText);
            Assert.AreEqual(capacity, Power.WireCountOf(hub));
            Metric.Log($"연결 수 한도: {hub.DisplayName} {capacity}개까지 연결, {capacity + 1}번째는 거부 '가득 찼습니다' (지출 0, 선택 유지), 하나 철거하면 이어진다");
        }

        [Test]
        public void ARefusedClick_KeepsTheSelection_AndAClickOnTheSamePairAgainIsRefusedAsAlreadyWired()
        {
            BuildController build = WireTool();
            Building a = world.SpawnBuilding(BuildingKind.Turret, Origin);
            Building b = SpawnAt(BuildingKind.Turret, Origin, 40f);
            Click(build, a, b);
            Assert.IsTrue(Power.IsLinked(a, b));
            int wallet = Gm.Wallet.Amount;

            Click(build, a, b);
            Assert.IsTrue(Power.IsLinked(a, b), "다시 클릭해도 끊기지 않는다 (끊는 것은 우클릭 철거뿐)");
            Assert.AreEqual(1, Power.Links.Count);
            StringAssert.Contains("이미 전선으로 이어져 있습니다", Gm.ToastText);
            Assert.AreEqual(wallet, Gm.Wallet.Amount);
            Assert.AreSame(a, build.WireFirst, "거부되면 선택이 남는다");

            build.HandleWireClick(a);
            Assert.IsNull(build.WireFirst, "선택한 건물을 다시 클릭하면 선택 취소");
        }

        // ── 자원 ────────────────────────────────────────────────

        [Test]
        public void NotEnoughResources_RefusesTheWire_SpendsNothing_AndExactlyTheCostIsEnough()
        {
            BuildController build = WireTool();
            Building a = world.SpawnBuilding(BuildingKind.Turret, Origin);
            Building b = SpawnAt(BuildingKind.Turret, Origin, 40f);
            SetAnchorDistance(a, b, 60f);   // ceil(3 * 10.85) = 33
            SetWallet(32);

            Click(build, a, b);
            Assert.IsFalse(Power.IsLinked(a, b));
            Assert.AreEqual(32, Gm.Wallet.Amount, "모자라면 차감 0");
            StringAssert.Contains("자원이 부족합니다", Gm.ToastText);
            StringAssert.Contains("필요 나무 33", Gm.ToastText, "필요한 양을 알려 준다");
            Assert.AreSame(a, build.WireFirst, "거부되면 선택이 남는다");

            SetWallet(33);
            build.HandleWireClick(b);   // 선택이 남아 있으니 두 번째 건물만 다시 클릭한다
            Assert.IsTrue(Power.IsLinked(a, b), "정확히 비용만큼이면 이어진다: " + Gm.ToastText);
            Assert.AreEqual(0, Gm.Wallet.Amount);
        }

        // ── 다른 천체 ───────────────────────────────────────────

        [Test]
        public void AWireToAnotherBody_IsRefused_SpendsNothing_AndTheSelectionStaysForANewTry()
        {
            BuildController build = WireTool();
            Asteroid l1 = world.AsteroidNamed("L1");
            Building onPlanet = world.SpawnBuilding(BuildingKind.Turret, Origin);
            Building onAsteroid = world.SpawnBuildingLocal(l1, BuildingKind.Turret, Vector3.up);
            int wallet = Gm.Wallet.Amount;

            Click(build, onPlanet, onAsteroid);
            Assert.IsFalse(Power.IsLinked(onPlanet, onAsteroid));
            Assert.AreEqual(PowerNetwork.DifferentBodyMessage, Gm.ToastText, "다른 천체: 거부 + 알림");
            Assert.AreEqual(wallet, Gm.Wallet.Amount, "거부는 지출 0");
            Assert.AreSame(onPlanet, build.WireFirst, "거부되면 선택이 남는다");

            Building near = SpawnAt(BuildingKind.Turret, Origin, 40f);
            build.HandleWireClick(near);
            Assert.IsTrue(Power.IsLinked(onPlanet, near), "같은 천체의 건물을 다시 고르면 이어진다: " + Gm.ToastText);
        }

        // ── 송전탑 ──────────────────────────────────────────────

        [Test]
        public void PylonsMayBeWiredThreeHundredMeters_ButAPylonAndABuildingOnlyOneHundred()
        {
            BuildController build = WireTool();
            Building p1 = world.SpawnBuilding(BuildingKind.Pylon, Origin);
            Building p2 = SpawnAt(BuildingKind.Pylon, Origin, 240f);   // 호 길이 240m: 12m 높이 고정점 사이 직선은 약 240.5m (9.6 -> 비용 10, 올림 경계에서 멀다)
            int wallet = Gm.Wallet.Amount;
            Click(build, p1, p2);
            Assert.IsTrue(Power.IsLinked(p1, p2), "송전탑끼리 240m 는 이어진다: " + Gm.ToastText);
            Assert.AreEqual(109, Power.LinkBetween(p1, p2).Cost, "240m 안팎 = ceil(10 * 10.85) = 나무 109");
            Assert.AreEqual(wallet - 109, Gm.Wallet.Amount);

            Building turret = SpawnAt(BuildingKind.Turret, Origin, -120f);
            wallet = Gm.Wallet.Amount;
            Click(build, p1, turret);
            Assert.IsFalse(Power.IsLinked(p1, turret), "송전탑 - 건물은 100m 한도: 120m 는 거부");
            StringAssert.Contains("최대 100m", Gm.ToastText);
            Assert.AreEqual(wallet, Gm.Wallet.Amount);
            Metric.Log("송전탑 전선: 송전탑끼리 240m 연결 (비용 10), 송전탑 - 포탑 120m 는 거부 (한도 100m)");
        }

        // ── 송수신기 ────────────────────────────────────────────

        [Test]
        public void OrdinaryClicksBetweenRelays_UsePaidWiresAndTheOneWireLimit()
        {
            BuildController build = WireTool();
            Building transmitter = world.SpawnBuilding(BuildingKind.Transmitter, Origin);
            Building receiver = SpawnAt(BuildingKind.Receiver, Origin, 20f);
            Building pole1 = world.SpawnWirePole(world.Offset(Origin, -40f, Vector3.forward), 1);
            Building pole2 = world.SpawnWirePole(world.Offset(Origin, -60f, Vector3.forward), 1);

            Click(build, transmitter, pole1);
            Assert.IsTrue(Power.IsLinked(transmitter, pole1), "송신기 + 전선 기둥 = 일반 전선: " + Gm.ToastText);
            Click(build, transmitter, pole2);
            Assert.IsFalse(Power.IsLinked(transmitter, pole2), "송신기도 전선은 하나뿐");
            StringAssert.Contains("가득 찼습니다", Gm.ToastText);
            Assert.AreSame(transmitter, build.WireFirst);
            build.HandleWireClick(transmitter);
            Assert.IsNull(build.WireFirst);

            Click(build, transmitter, receiver);
            Assert.IsFalse(Power.IsLinked(transmitter, receiver), "송수신기 사이도 연결 수 한도를 지킨다");
            Assert.IsNull(((Transmitter)transmitter).Partner, "일반 클릭은 무선 짝을 만들지 않는다");
            Assert.AreSame(transmitter, build.WireFirst);
            build.HandleWireClick(transmitter);
            Assert.IsNull(build.WireFirst);

            Assert.IsTrue(Wiring.TryRemove(transmitter, pole1, out _));
            int wallet = Gm.Wallet.Amount;
            Click(build, transmitter, receiver);
            Assert.IsTrue(Power.IsLinked(transmitter, receiver), Gm.ToastText);
            Assert.Less(Gm.Wallet.Amount, wallet, "송수신기 전선도 길이당 비용을 낸다");
            Assert.IsNull(((Transmitter)transmitter).Partner);
            Assert.AreEqual(1, Power.Links.Count);

            Click(build, receiver, pole2);
            Assert.IsFalse(Power.IsLinked(receiver, pole2), "수신기도 전선 하나: " + Gm.ToastText);
            StringAssert.Contains("가득 찼습니다", Gm.ToastText);
            Assert.AreEqual(1, Power.Links.Count);
        }

        [Test]
        public void ShiftClick_PairsRelaysWithoutSpendingResourcesOrTakingAWireSlot()
        {
            BuildController build = WireTool();
            Building transmitter = world.SpawnBuilding(BuildingKind.Transmitter, Origin);
            Building receiver = SpawnAt(BuildingKind.Receiver, Origin, 20f);
            Building pole1 = world.SpawnWirePole(world.Offset(Origin, -40f, Vector3.forward), 1);
            Building pole2 = world.SpawnWirePole(world.Offset(Origin, 60f, Vector3.forward), 1);
            Click(build, transmitter, pole1);
            Click(build, receiver, pole2);
            Assert.AreEqual(1, Power.WireCountOf(transmitter));
            Assert.AreEqual(1, Power.WireCountOf(receiver));
            int wallet = Gm.Wallet.Amount;

            build.HandleWireClick(transmitter);
            build.HandleWireClick(receiver, pairRelays: true);
            Assert.AreSame(receiver, ((Transmitter)transmitter).Partner, "Shift 클릭은 무선 짝짓기");
            Assert.AreEqual(wallet, Gm.Wallet.Amount);
            Assert.AreEqual(2, Power.Links.Count, "무선 짝짓기는 이미 찬 전선 단자에 영향을 주지 않는다");
            Assert.IsNull(build.WireFirst);

            build.HandleWireClick(receiver);
            build.HandleWireClick(transmitter, pairRelays: true);
            Assert.IsNull(((Transmitter)transmitter).Partner, "같은 상대를 Shift 클릭하면 무선 짝만 해제");
            Assert.AreEqual(wallet, Gm.Wallet.Amount);
            Assert.IsTrue(Power.IsLinked(transmitter, pole1));
            Assert.IsTrue(Power.IsLinked(receiver, pole2));
        }

        // ── 빈 땅 클릭: Mk1 기둥 자동 설치 ───────────────────────

        [Test]
        public void ClickingEmptyGround_BuildsAMk1PoleAndWiresIt_ForTheCombinedCost_AndTheSelectionMovesToThePole()
        {
            BuildController build = WireTool();
            Building first = world.SpawnBuilding(BuildingKind.Turret, Origin);
            Assert.IsFalse(build.HandleWireGroundClick(PoleSpot(Origin, 40f)), "선택이 없으면 아무 일도 없다 (안내 문구만)");
            Assert.AreEqual(1, Building.All.Count);

            build.HandleWireClick(first);
            Placement spot1 = PoleSpot(Origin, 40f);
            Assert.IsTrue(spot1.IsValid, "구성: 40m 앞 빈 땅은 기둥을 세울 수 있다 (" + spot1.Result + ")");
            int poleCost = Gm.Buildings.CostOf(BuildingKind.WirePoleMk1).Total;
            int wallet = Gm.Wallet.Amount;
            int buildings = Building.All.Count;

            Assert.IsTrue(build.HandleWireGroundClick(spot1), Gm.ToastText);
            var pole1 = build.WireFirst as WirePole;
            Assert.IsNotNull(pole1, "선택이 새 기둥으로 옮겨 간다");
            Assert.AreEqual(1, pole1.Tier, "자동으로 세우는 것은 Mk1");
            Assert.AreEqual(buildings + 1, Building.All.Count);
            Assert.IsTrue(Power.IsLinked(first, pole1));
            int wireCost1 = Power.LinkBetween(first, pole1).Cost;
            Assert.Greater(wireCost1, 0);
            Assert.AreEqual(wallet - poleCost - wireCost1, Gm.Wallet.Amount, "기둥 비용 + 전선 비용을 차감");
            StringAssert.Contains("전선 기둥을 세우고 연결했습니다", Gm.ToastText);
            StringAssert.Contains("-" + (Gm.Buildings.CostOf(BuildingKind.WirePoleMk1) + new ResourceCost(wireCost1, 0)), Gm.ToastText, "알림의 두 성분 비용은 기둥 + 전선 합계");

            // 이어서 땅을 클릭하면 새 기둥에서 전선이 뻗어 나간다 (체인)
            wallet = Gm.Wallet.Amount;
            Placement spot2 = PoleSpot(Origin, 80f);
            Assert.IsTrue(build.HandleWireGroundClick(spot2), Gm.ToastText);
            var pole2 = build.WireFirst as WirePole;
            Assert.IsNotNull(pole2);
            Assert.AreNotSame(pole1, pole2);
            Assert.IsTrue(Power.IsLinked(pole1, pole2), "기둥에서 다음 기둥으로");
            Assert.AreEqual(2, Power.Links.Count);
            Assert.AreEqual(wallet - poleCost - Power.LinkBetween(pole1, pole2).Cost, Gm.Wallet.Amount);
            Assert.AreEqual(1, Power.WireCountOf(first), "첫 건물의 전선은 그대로 하나");
            Assert.AreSame(first.Grid, pole2.Grid, "세 시설이 한 망");
            Metric.Log($"빈 땅 클릭: 포탑 -> 40m 앞 Mk1 기둥 (전선 {wireCost1} + 기둥 {poleCost} = {poleCost + wireCost1}), 선택이 기둥으로 이동해 80m 지점에 두 번째 기둥까지 체인 (전선 2개, 기둥 {Building.All.Count(b => b is WirePole)}개)");
        }

        [Test]
        public void AFailedGroundClick_BuildsNoPole_SpendsNothing_AndKeepsTheSelection()
        {
            BuildController build = WireTool();
            Building first = world.SpawnBuilding(BuildingKind.Turret, Origin);
            build.HandleWireClick(first);
            Placement near = PoleSpot(Origin, 40f);
            Wiring.CheckNewPole(first, near, out _, out _, out ResourceCost total);

            void AssertNothingHappened(string label, string toastPart)
            {
                Assert.IsFalse(build.HandleWireGroundClick(near), label);
                StringAssert.Contains(toastPart, Gm.ToastText, label + ": 알림");
                Assert.AreSame(first, build.WireFirst, label + ": 선택 유지");
            }

            int buildings = Building.All.Count;
            int wallet = Gm.Wallet.Amount;

            // 너무 멀다 (150m)
            Placement far = PoleSpot(Origin, 150f);
            Assert.IsFalse(build.HandleWireGroundClick(far));
            StringAssert.Contains("너무 깁니다", Gm.ToastText);
            Assert.AreSame(first, build.WireFirst);

            // 자원이 기둥 + 전선 합계보다 1 모자란다
            world.LeaveShort(total);
            AssertNothingHappened("자원 부족", "자원이 부족합니다");
            Assert.AreEqual(total.Total - 1, Gm.Wallet.Amount);
            SetWallet(wallet);

            // 자리가 막혔다 (다른 건물과 너무 가깝다)
            Building blocker = SpawnAt(BuildingKind.Turret, Origin, 40f);
            buildings++;
            Placement blocked = PoleSpot(Origin, 40f);
            Assert.AreNotEqual(PlaceResult.Ok, blocked.Result, "구성: 포탑 바로 위라 자리가 막혔다");
            Assert.IsFalse(build.HandleWireGroundClick(blocked));
            StringAssert.Contains("너무 가깝습니다", Gm.ToastText, "막힌 이유는 건설 도구와 같은 문구");
            Assert.AreSame(first, build.WireFirst);
            Assert.IsNotNull(blocker);

            // 첫 건물의 전선이 가득 찼다 (일반 건물은 1개)
            Building other = SpawnAt(BuildingKind.Turret, Origin, -40f);
            buildings++;
            Assert.IsTrue(Wiring.TryConnect(first, other, out WireCheck connected), connected.ToString());
            wallet = Gm.Wallet.Amount;
            Placement free = PoleSpot(Origin, 60f);   // 포탑(40m)과 떨어진 빈 자리, 첫 건물에서 60m
            Assert.IsFalse(build.HandleWireGroundClick(free));
            StringAssert.Contains("가득 찼습니다", Gm.ToastText);
            Assert.AreSame(first, build.WireFirst);

            Assert.AreEqual(wallet, Gm.Wallet.Amount, "실패한 시도는 모두 지출 0");
            Assert.AreEqual(buildings, Building.All.Count, "기둥은 하나도 세워지지 않았다 (구성용 건물만 늘었다)");
            Assert.AreEqual(1, Power.Links.Count, "구성용 전선 하나뿐");
        }

        // ── 우클릭 ──────────────────────────────────────────────

        [Test]
        public void TheRightClick_RemovesOnlyTheWireTheLookRayPointsAt_AndRefundsItsCost()
        {
            BuildController build = WireTool();
            Building a = world.SpawnBuilding(BuildingKind.Turret, Origin);
            Building b = SpawnAt(BuildingKind.Turret, Origin, 40f);
            Vector3 elsewhere = world.Offset(Origin, 200f, Vector3.right);
            Building c = world.SpawnBuilding(BuildingKind.Turret, elsewhere);
            Building d = SpawnAt(BuildingKind.Turret, elsewhere, 70f);
            int start = Gm.Wallet.Amount;
            Assert.IsTrue(Wiring.TryConnect(a, b, out _));
            Assert.IsTrue(Wiring.TryConnect(c, d, out _));
            int costAb = Power.LinkBetween(a, b).Cost, costCd = Power.LinkBetween(c, d).Cost;
            Assert.AreEqual(start - costAb - costCd, Gm.Wallet.Amount);

            Assert.IsTrue(build.HandleWireCancel(RayAtTheMiddleOf(c, d)));
            Assert.IsFalse(Power.IsLinked(c, d), "가리킨 전선만 철거");
            Assert.IsTrue(Power.IsLinked(a, b), "다른 전선은 그대로");
            Assert.AreEqual(start - costAb, Gm.Wallet.Amount, "가리킨 전선의 지불액만 돌려받는다");
            StringAssert.Contains("전선 환불 나무 +" + costCd, Gm.ToastText);
            Assert.AreEqual(1, Gm.Wires.LineCount, "선도 하나 줄었다");

            var empty = new Ray(a.transform.position + a.transform.up * 50f, a.transform.up);   // 하늘을 향한 광선: 가리키는 전선이 없다
            Assert.IsFalse(build.HandleWireCancel(empty), "가리키는 전선이 없으면 아무 일도 없다 (호출한 쪽이 도구를 취소한다)");
            Assert.IsTrue(Power.IsLinked(a, b));
        }

        // ── 기둥 파괴 ───────────────────────────────────────────

        [TestCase("break")]
        [TestCase("dismantle")]
        public void WhenAPoleIsDestroyedOrDismantled_ItsWiresGoAndTheirCostIsRefundedOnce_ButNotThePole(string how)
        {
            BuildController build = WireTool();
            Building first = world.SpawnBuilding(BuildingKind.Turret, Origin);
            Building t2 = SpawnAt(BuildingKind.Turret, Origin, 80f);
            Vector3 poleDir = world.Offset(Origin, 40f, Vector3.forward);
            Building t3 = world.SpawnBuilding(BuildingKind.Turret, world.Offset(poleDir, 40f, Vector3.right));
            int start = Gm.Wallet.Amount;

            build.HandleWireClick(first);
            Assert.IsTrue(build.HandleWireGroundClick(PoleSpot(Origin, 40f)), Gm.ToastText);
            Building pole = build.WireFirst;                 // 선택이 새 기둥으로 옮겨 갔다
            Assert.IsInstanceOf<WirePole>(pole);
            build.HandleWireClick(t2);                       // 기둥 - 포탑
            Click(build, pole, t3);
            Assert.AreEqual(3, Power.WireCountOf(pole), "기둥에 전선 셋");
            int poleCost = Gm.Buildings.CostOf(BuildingKind.WirePoleMk1).Total;
            int wires = Power.Links.Sum(l => l.Cost);
            Assert.AreEqual(start - poleCost - wires, Gm.Wallet.Amount, "기둥 비용 + 전선 셋의 비용");

            if (how == "break") pole.Break();
            else pole.Dismantle();

            Assert.AreEqual(0, Power.Links.Count, "기둥에 붙은 전선이 모두 사라진다");
            Assert.AreEqual(start - poleCost, Gm.Wallet.Amount, "전선 지불액은 전부 환불, 기둥 자체의 건설 비용은 돌려주지 않는다");
            StringAssert.Contains("전선 환불 나무 +" + wires, Gm.ToastText);
            Assert.AreEqual(0, Power.WireCountOf(first), "첫 건물의 연결 자리가 다시 비었다");
            Assert.AreEqual(0, Gm.Wires.LineCount);
            Metric.Log($"기둥 {how}: 붙은 전선 3개의 지불액 {wires} 를 한 번에 환불 (자원 {start - poleCost - wires} -> {Gm.Wallet.Amount}), 기둥 비용 {poleCost} 은 환불 없음");
        }

        // ── 송전탑 근접 간선 재계산 ──────────────────────────────

        [Test]
        public void WiringWithTheTool_NeverRecomputesThePylonProximityLinks_OnlyBuildingEventsDo()
        {
            // 전선을 잇고 철거하는 일은 PowerNetwork.MarkDirty + Changed 뿐이다 (MarkLinksDirty 금지). 근접 간선은 건물이 생기거나 사라질 때만 다시 계산한다.
            BuildController build = WireTool();
            Building pylon = world.SpawnBuilding(BuildingKind.Pylon, world.Offset(Origin, 500f, Vector3.right));
            Building a = world.SpawnBuilding(BuildingKind.Turret, Origin);
            Building b = SpawnAt(BuildingKind.Turret, Origin, 30f);
            Power.SyncPylonLinks();
            int recomputes = Power.PylonRecomputeCount;
            Assert.IsNotNull(pylon);

            Click(build, a, b);
            Assert.IsTrue(Power.IsLinked(a, b));
            Power.SyncPylonLinks();
            Assert.AreEqual(recomputes, Power.PylonRecomputeCount, "전선을 이어도 근접 간선을 다시 계산하지 않는다");

            Assert.IsTrue(build.HandleWireCancel(RayAtTheMiddleOf(a, b)), "우클릭 철거");
            Assert.IsFalse(Power.IsLinked(a, b));
            Power.SyncPylonLinks();
            Assert.AreEqual(recomputes, Power.PylonRecomputeCount, "전선을 철거해도 다시 계산하지 않는다");

            // 빈 땅 클릭은 기둥이라는 건물을 세우므로 건물 생성 이벤트로 한 번 다시 계산한다 (전선 자체는 계산에 관여하지 않는다)
            build.HandleWireClick(a);
            Assert.IsTrue(build.HandleWireGroundClick(PoleSpot(Origin, -40f)), Gm.ToastText);
            Power.SyncPylonLinks();
            Assert.AreEqual(recomputes + 1, Power.PylonRecomputeCount, "기둥 한 채를 세운 한 번만 다시 계산한다");
            Metric.Log($"전선 도구와 근접 간선 재계산: 전선 연결 · 철거는 재계산 0회, 빈 땅 클릭의 기둥 설치(건물 생성 이벤트)는 {Power.PylonRecomputeCount - recomputes}회");
        }

        // ── 실제 프레임 + 입력 ──────────────────────────────────

        [UnityTest]
        public IEnumerator TheWireTool_WithRealClicks_ConnectsTwoBuildings_BuildsAPoleOnEmptyGround_AndRightClicksCancelStepByStep()
        {
            var input = new FakeInput();
            GameInput.Source = input;
            world.CreateCamera();
            PlayerController player = world.SpawnPlayer(Vector3.up);
            var rig = player.GetComponent<PlayerCameraRig>();
            var build = player.GetComponent<BuildController>();

            // 서 있는 자리 셋: 북극점 / 동쪽 60m / 동쪽 120m. 자리마다 정면 12m 앞에 추출기 Lv1 (박스 콜라이더가 커서 정면 시선이 확실히 맞는다)
            Vector3 stand1 = Vector3.up;
            Vector3 stand2 = world.Offset(stand1, 60f, Vector3.right);
            Vector3 stand3 = world.Offset(stand1, 120f, Vector3.right);
            Building a = world.SpawnExtractor(world.Offset(stand1, 12f, Vector3.forward), 1, 1);
            Building b = world.SpawnExtractor(world.Offset(stand2, 12f, Vector3.forward), 1, 1);
            Building c = world.SpawnExtractor(world.Offset(stand3, 12f, Vector3.forward), 1, 1);
            yield return null;
            yield return null;

            input.BuildMenuPressed = true;
            yield return null;
            input.BuildMenuPressed = false;
            Assert.IsTrue(build.MenuOpen, "B: 건설 메뉴 열기");
            input.NumberPressed = 3;
            yield return null;
            input.NumberPressed = 0;
            Assert.AreEqual(BuildTool.Wire, build.Tool, "숫자 키 3: 전선 도구");
            yield return null;

            // 1) 첫 건물을 조준해 클릭: 선택
            AssertAimsAt(player, a, "서 있는 자리 1");
            input.FirePressed = true;
            yield return null;
            input.FirePressed = false;
            Assert.AreSame(a, build.WireFirst, "좌클릭: 첫 건물 선택");
            Assert.AreEqual(0, player.GetComponent<PistolWeapon>().ShotsFired, "전선 도구의 클릭으로 총이 나가면 안 된다");

            // 2) 다른 자리로 가서 두 번째 건물을 조준: 미리보기(청록, 판정 Ok) -> 클릭: 연결
            player.PlaceOnSurface(stand2);
            yield return null;
            yield return null;
            yield return null;
            AssertAimsAt(player, b, "서 있는 자리 2");
            Assert.IsTrue(build.WirePreviewActive, "첫 건물을 고른 뒤 다른 건물을 조준하면 판정이 켜진다");
            Assert.AreEqual(WireCheck.Ok, build.WirePreviewCheck);
            Assert.IsFalse(build.WirePreviewToGround, "건물 조준");
            Assert.That(build.WirePreviewLength, Is.InRange(55.0, 65.0), "두 전선 고정점 사이 약 60m");
            Assert.AreEqual(new ResourceCost(33, 0), build.WirePreviewCost, "60m = 나무 33");
            Assert.IsNotNull(Gm.Wires.PreviewLine);
            Assert.IsTrue(Gm.Wires.PreviewLine.gameObject.activeSelf);
            Assert.AreSame(Gm.Catalog.wireMaterial, Gm.Wires.PreviewLine.sharedMaterial, "이을 수 있으면 청록 미리보기");
            int wallet = Gm.Wallet.Amount;
            input.FirePressed = true;
            yield return null;
            input.FirePressed = false;
            Assert.IsNull(build.WireFirst, "연결하면 선택이 풀린다");
            Assert.IsTrue(Power.IsLinked(a, b));
            Assert.AreEqual(wallet - 33, Gm.Wallet.Amount, "전선 비용 33");
            StringAssert.StartsWith("전선을 연결했습니다", Gm.ToastText);
            Assert.AreEqual(1, Gm.Wires.LineCount);

            // 3) 세 번째 자리: 건물을 클릭해 선택하고 아래를 보고 빈 땅을 클릭: Mk1 기둥이 서고 선택이 기둥으로 옮겨 간다
            player.PlaceOnSurface(stand3);
            yield return null;
            yield return null;
            yield return null;
            AssertAimsAt(player, c, "서 있는 자리 3");
            input.FirePressed = true;
            yield return null;
            input.FirePressed = false;
            Assert.AreSame(c, build.WireFirst);

            input.Look = new Vector2(0f, -450f);   // 마우스를 아래로 -> 시점 45도 아래 (발 앞 지표를 조준)
            yield return null;
            input.Look = Vector2.zero;
            yield return null;
            yield return null;
            Assert.IsTrue(build.WirePreviewActive);
            Assert.IsTrue(build.WirePreviewToGround, "빈 땅 조준");
            Assert.AreEqual(WireCheck.Ok, build.WirePreviewCheck, "발 앞 지표에는 기둥 + 전선을 낼 수 있다");
            Assert.IsTrue(build.Preview.IsVisible, "Mk1 기둥 유령");
            Assert.AreSame(Gm.Catalog.previewValidMaterial, build.Preview.CurrentMaterial, "유령: 초록");
            Assert.AreSame(Gm.Catalog.wireMaterial, Gm.Wires.PreviewLine.sharedMaterial);
            int poleCost = Gm.Buildings.CostOf(BuildingKind.WirePoleMk1).Total;
            Assert.Greater(build.WirePreviewCost.Total, poleCost, "빈 땅의 비용 = 기둥 + 전선");

            int count = Building.All.Count;
            wallet = Gm.Wallet.Amount;
            ResourceCost previewedTotal = build.WirePreviewCost;
            ResourceCost beforePreviewedCharge = Gm.Wallet.Balance;
            input.FirePressed = true;
            yield return null;
            input.FirePressed = false;
            Assert.AreEqual(count + 1, Building.All.Count, "빈 땅 좌클릭: 기둥이 섰다");
            var pole = build.WireFirst as WirePole;
            Assert.IsNotNull(pole, "선택이 새 기둥으로 옮겨 갔다");
            Assert.AreEqual(1, pole.Tier);
            Assert.AreSame(world.Planet, pole.Body);
            Assert.IsTrue(Power.IsLinked(c, pole));
            Assert.AreEqual(wallet - previewedTotal.Total, Gm.Wallet.Amount, "미리본 합계(기둥 + 전선)를 차감");
            Assert.AreEqual(beforePreviewedCharge - previewedTotal, Gm.Wallet.Balance, "미리본 두 성분이 각각 차감된다");
            Assert.AreEqual(2, Gm.Wires.LineCount);

            // 4) 우클릭: 선택 중이면 선택만 취소 (도구 · 전선은 그대로) -> 하늘을 보고 우클릭: 철거할 전선이 없으니 도구 취소 -> 우클릭: 메뉴 닫기
            input.CancelPressed = true;
            yield return null;
            input.CancelPressed = false;
            Assert.IsNull(build.WireFirst, "우클릭 1: 선택 취소");
            Assert.AreEqual(BuildTool.Wire, build.Tool, "도구는 그대로");
            Assert.IsTrue(build.MenuOpen);
            Assert.AreEqual(2, Power.Links.Count, "전선은 그대로");

            rig.SetPitch(60f);
            yield return null;
            yield return null;
            input.CancelPressed = true;
            yield return null;
            input.CancelPressed = false;
            Assert.AreEqual(BuildTool.None, build.Tool, "우클릭 2: 가리키는 전선이 없으면 도구 취소");
            Assert.IsTrue(build.MenuOpen);
            Assert.AreEqual(2, Power.Links.Count);
            input.CancelPressed = true;
            yield return null;
            input.CancelPressed = false;
            Assert.IsFalse(build.MenuOpen, "우클릭 3: 메뉴 닫기");
            Metric.Log($"실제 입력: 전선 도구(키 3)로 추출기 둘을 조준 클릭해 60m 전선 연결 (-3), 세 번째 추출기를 선택하고 45도 아래 빈 땅을 클릭해 Mk1 기둥 + 전선 (-{previewedTotal}), 선택은 기둥으로 이동, 우클릭 3번 = 선택 취소 -> 도구 취소 -> 메뉴 닫기");
        }

        [UnityTest]
        public IEnumerator RightClickOnAWire_RemovesIt_RefundsItsCost_AndKeepsTheTool_ThenAnotherRightClickCancelsTheTool()
        {
            var input = new FakeInput();
            GameInput.Source = input;
            world.CreateCamera();
            PlayerController player = world.SpawnPlayer(Vector3.up);
            var rig = player.GetComponent<PlayerCameraRig>();
            var build = player.GetComponent<BuildController>();

            // 정면 10m 앞에서 좌우로 15m 떨어진 포탑 둘 사이의 전선.
            // 새 Socket_Power는 건물 중심 옆에 있으므로 실제 곡선 중앙을 바라보도록 조준한다.
            Vector3 ahead = world.Offset(Vector3.up, 10f, Vector3.forward);
            Building a = world.SpawnTurret(world.Offset(ahead, 15f, Vector3.right));
            Building b = world.SpawnTurret(world.Offset(ahead, 15f, Vector3.left));
            int start = Gm.Wallet.Amount;
            Assert.IsTrue(Wiring.TryConnect(a, b, out WireCheck result), result.ToString());
            int cost = Power.LinkBetween(a, b).Cost;
            Assert.Greater(cost, 0);
            Assert.AreEqual(start - cost, Gm.Wallet.Amount);
            yield return null;
            yield return null;

            var curve = new WireCurve(world.Planet, a.WireAnchorPosition, b.WireAnchorPosition, false, Cfg, world.Config.fx.wireSegmentLength);
            Vector3 mid = curve.Point(curve.Segments / 2);
            Vector3 head = player.transform.position + player.transform.up * Gm.Config.player.eyeHeight;
            Vector3 toMid = mid - head;
            player.EnterBody(world.Planet, Vector3.up, 0f, toMid);
            Assert.Less(Mathf.Abs(Vector3.Dot(toMid, player.transform.right)), 0.5f, "구성: 전선 가운데가 정면에 있다");
            float pitch = Mathf.Atan2(Vector3.Dot(toMid, player.transform.up), Vector3.Dot(toMid, player.transform.forward)) * Mathf.Rad2Deg;
            rig.SetPitch(pitch);

            input.BuildMenuPressed = true;
            yield return null;
            input.BuildMenuPressed = false;
            input.NumberPressed = 3;
            yield return null;
            input.NumberPressed = 0;
            yield return null;
            yield return null;
            Assert.AreEqual(BuildTool.Wire, build.Tool);
            Assert.IsTrue(Wiring.PickWire(rig.AimRay, Cfg.aimRange, Cfg.pickRadius, out PowerNetwork.Link picked), "구성: 시선이 전선 가운데를 가리킨다");
            Assert.AreSame(Power.LinkBetween(a, b), picked);

            input.CancelPressed = true;
            yield return null;
            input.CancelPressed = false;
            Assert.IsFalse(Power.IsLinked(a, b), "우클릭: 가리킨 전선 철거");
            Assert.AreEqual(start, Gm.Wallet.Amount, "지불액 전액 환불");
            StringAssert.Contains("전선 환불 나무 +" + cost, Gm.ToastText);
            Assert.AreEqual(BuildTool.Wire, build.Tool, "전선을 철거해도 도구는 그대로");
            Assert.IsTrue(build.MenuOpen);
            Assert.AreEqual(0, Gm.Wires.LineCount, "선도 사라졌다");

            input.CancelPressed = true;
            yield return null;
            input.CancelPressed = false;
            Assert.AreEqual(BuildTool.None, build.Tool, "가리키는 전선이 없으면 도구 취소");
            Metric.Log($"우클릭 철거: 시선이 가리킨 전선 하나 철거 + 환불 {cost} (자원 {start - cost} -> {Gm.Wallet.Amount}), 도구 유지, 다음 우클릭은 도구 취소");
        }

        [UnityTest]
        public IEnumerator TheKeysEqualsAndBrackets_SelectThePoleTools_AndALeftClickBuildsThem()
        {
            world.SetFunds(1032, 379); // exact current Mk1+Mk2+Mk3 budget; all three paid clicks remain required
            var input = new FakeInput();
            GameInput.Source = input;
            world.CreateCamera();
            PlayerController player = world.SpawnPlayer(Vector3.up);
            var build = player.GetComponent<BuildController>();

            input.Look = new Vector2(0f, -450f);   // 시점 45도 아래
            yield return null;
            input.Look = Vector2.zero;
            yield return null;
            input.BuildMenuPressed = true;
            yield return null;
            input.BuildMenuPressed = false;
            Assert.IsTrue(build.MenuOpen);

            int[] keys = { 12, 13, 14 };   // = [ ]
            BuildTool[] tools = { BuildTool.WirePoleMk1, BuildTool.WirePoleMk2, BuildTool.WirePoleMk3 };
            int[] capacities = { 4, 7, 10 };
            var lines = new List<string>();
            for (int i = 0; i < 3; i++)
            {
                // 기둥마다 멀리 떨어진 지표로 옮겨 서서 아래를 본다
                player.PlaceOnSurface(TestWorld.Dir(60f * (i + 1), 70f));
                yield return null;

                input.NumberPressed = keys[i];
                yield return null;
                input.NumberPressed = 0;
                Assert.AreEqual(tools[i], build.Tool, "키 번호 " + keys[i]);
                Assert.IsTrue(build.BlocksFire, "도구를 든 동안 좌클릭은 사격이 아니다");
                Assert.IsTrue(build.LastPlacement.IsValid, build.LastPlacement.Result.ToString());
                Assert.IsTrue(build.Preview.IsVisible, "유령이 보인다");
                Assert.AreSame(Gm.Catalog.previewValidMaterial, build.Preview.CurrentMaterial, "미리보기: 초록");

                BuildingKind kind = WirePole.KindOfTier(i + 1);
                int wallet = Gm.Wallet.Amount;
                int count = Building.All.Count;
                input.FirePressed = true;
                yield return null;
                input.FirePressed = false;
                Assert.AreEqual(count + 1, Building.All.Count, "좌클릭: 설치");
                var placed = Building.All[Building.All.Count - 1] as WirePole;
                Assert.IsNotNull(placed, "전선 기둥이 섰다");
                Assert.AreEqual(i + 1, placed.Tier);
                Assert.AreEqual(kind, placed.Kind);
                Assert.AreEqual(capacities[i], placed.WireCapacity, "Mk" + (i + 1) + " 연결 수");
                Assert.AreEqual(wallet - Gm.Buildings.CostOf(kind).Total, Gm.Wallet.Amount, "비용 지불");
                Assert.AreSame(world.Planet, placed.Body, "행성의 자식으로 세워진다");
                Assert.AreEqual(0, player.GetComponent<PistolWeapon>().ShotsFired, "설치 클릭으로 총이 나가면 안 된다");
                lines.Add($"{placed.DisplayName} 비용 {wallet - Gm.Wallet.Amount} 연결 {placed.WireCapacity}");

                input.CancelPressed = true;   // 우클릭: 도구 취소
                yield return null;
                input.CancelPressed = false;
                Assert.AreEqual(BuildTool.None, build.Tool);
            }
            Metric.Log("전선 기둥 도구 = [ ] 키: " + string.Join(" / ", lines) + " (번호 키로 도구 선택 -> 유령 초록 -> 좌클릭 설치 -> 우클릭 취소)");
        }

        [UnityTest]
        public IEnumerator ThePreview_IsTealWhenTheWireCanBeMade_RedWhenItCannot_AndTheHudValuesFollow()
        {
            var input = new FakeInput();
            GameInput.Source = input;
            world.CreateCamera();
            PlayerController player = world.SpawnPlayer(Vector3.up);
            var build = player.GetComponent<BuildController>();

            // 정면 12m 의 추출기가 조준 대상, 첫 건물은 그 옆 30m, 대조용 포탑은 반대쪽 20m
            Vector3 ahead = world.Offset(Vector3.up, 12f, Vector3.forward);
            Building target = world.SpawnExtractor(ahead, 1, 1);
            Building first = world.SpawnExtractor(world.Offset(ahead, 30f, Vector3.right), 1, 1);
            Building other = world.SpawnTurret(world.Offset(ahead, 20f, Vector3.left));
            yield return null;
            yield return null;
            build.OpenMenu();
            build.SelectTool(BuildTool.Wire);
            build.HandleWireClick(first);
            yield return null;
            yield return null;
            yield return null;
            AssertAimsAt(player, target, "정면의 목표 건물");
            LineRenderer line = Gm.Wires.PreviewLine;

            // (1) 이을 수 있다: 청록
            Assert.IsNotNull(line);
            Assert.IsTrue(build.WirePreviewActive);
            Assert.AreEqual(WireCheck.Ok, build.WirePreviewCheck);
            Assert.IsFalse(build.WirePreviewToGround);
            Assert.That(build.WirePreviewLength, Is.InRange(25.0, 35.0), "두 추출기 사이 약 30m");
            Assert.AreEqual(new ResourceCost(22, 0), build.WirePreviewCost, "30m = 나무 22");
            Assert.IsTrue(line.gameObject.activeSelf);
            Assert.AreSame(Gm.Catalog.wireMaterial, line.sharedMaterial, "청록");
            Assert.IsTrue(Gm.Wires.PreviewIsValid);
            Assert.IsFalse(build.Preview.IsVisible, "건물을 가리키면 기둥 유령은 없다");

            // (2) 목표 추출기의 전선 3칸을 모두 채운다: 빨강 + 연결 수 초과, 지출 0/선택 유지.
            Building extra1 = world.SpawnTurret(world.Offset(ahead, 40f, Vector3.left));
            Building extra2 = world.SpawnTurret(world.Offset(ahead, 40f, Vector3.right));
            Assert.IsTrue(Wiring.TryConnect(target, extra1, out WireCheck result), result.ToString());
            Assert.IsTrue(Wiring.TryConnect(target, extra2, out result), result.ToString());
            Assert.IsTrue(Wiring.TryConnect(target, other, out result), result.ToString());
            Assert.AreEqual(3, Power.WireCountOf(target));
            yield return null;
            yield return null;
            Assert.AreEqual(WireCheck.CapacityB, build.WirePreviewCheck, "조준한 건물이 가득 찼다");
            Assert.AreSame(Gm.Catalog.wireInvalidMaterial, line.sharedMaterial, "빨강");
            Assert.IsFalse(Gm.Wires.PreviewIsValid);
            Assert.IsTrue(build.WirePreviewActive);
            int wallet = Gm.Wallet.Amount;
            input.FirePressed = true;
            yield return null;
            input.FirePressed = false;
            Assert.IsFalse(Power.IsLinked(first, target), "빨간 미리보기를 클릭해도 거부");
            Assert.AreEqual(wallet, Gm.Wallet.Amount);
            StringAssert.Contains("가득 찼습니다", Gm.ToastText);
            Assert.AreSame(first, build.WireFirst, "선택 유지");

            // (3) 전선을 철거하면 다시 청록
            Assert.IsTrue(Wiring.TryRemove(target, other, out _));
            yield return null;
            yield return null;
            Assert.AreEqual(WireCheck.Ok, build.WirePreviewCheck);
            Assert.AreSame(Gm.Catalog.wireMaterial, line.sharedMaterial);
            Assert.IsTrue(Gm.Wires.PreviewIsValid);

            // (4) 자원이 모자라면 빨강 + 자원 부족 판정 (필요 비용은 그대로 보인다)
            SetWallet(0);
            yield return null;
            yield return null;
            Assert.AreEqual(WireCheck.Funds, build.WirePreviewCheck);
            Assert.AreEqual(new ResourceCost(22, 0), build.WirePreviewCost, "필요한 비용은 그대로 보인다");
            Assert.AreSame(Gm.Catalog.wireInvalidMaterial, line.sharedMaterial);
            SetWallet(1000);
            yield return null;
            yield return null;
            Assert.AreEqual(WireCheck.Ok, build.WirePreviewCheck, "자원이 생기면 다시 유효");
            Assert.AreSame(Gm.Catalog.wireMaterial, line.sharedMaterial);

            // 선택 취소 -> 미리보기 판정이 꺼진다
            build.HandleWireClick(first);
            yield return null;
            Assert.IsNull(build.WireFirst);
            Assert.IsFalse(build.WirePreviewActive, "선택이 없으면 판정도 없다");
            Assert.IsFalse(line.gameObject.activeSelf, "미리보기 선도 꺼진다");
            Metric.Log("전선 미리보기 판정: 이을 수 있음(청록, 30m 비용 22) -> 대상이 가득 참(CapacityB 빨강, 클릭 거부 지출 0) -> 철거 후 청록 -> 자원 0(Funds 빨강) -> 자원 복구 청록 -> 선택 취소로 판정 해제");
        }
    }
}
