using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 전선 규칙 서비스 (3차 3단계, <see cref="WireService"/>) 검증: 길이 경계 (99.9 / 100.1m) · 비용 올림 · 연결 수 한도 (건물 1 / 기둥 4 · 7 · 10 / 송전탑 4) · 송전탑끼리 300m ·
    /// 다른 천체 · 송수신기 · 자원 부족(지출 0) · 철거 환불 · 건물 파괴 환불 · 빈 땅 자동 기둥 · 우클릭 철거 선택 · 곡선이 지표 위에 남는지.
    /// 건물의 전선 고정점은 float transform 이라 길이 경계는 +-0.1m 여유로 보고, 정확한 경계(99.9 / 100 / 100.1)는 EditMode <c>WireMathTests</c> 가 double 로 본다.
    /// 전선은 <see cref="PowerNetwork.Connect"/> 를 직접 부르지 않고 규칙을 지키는 <c>gm.Wiring</c> 으로만 잇는다.
    /// </summary>
    public class WireServicePlayTests
    {
        TestWorld world;

        GameManager Gm => world.Gm;
        WireService Wiring => world.Gm.Wiring;
        WireConfig Cfg => world.Config.wire;

        [SetUp]
        public void SetUp()
        {
            world = TestWorld.Create(asteroids: true);
            world.Planet.RotationSpeedDeg = 0f;
            SetWallet(1000);
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        void SetWallet(int amount)
        {
            // 작은 금액은 전선 경계 시험용 나무만, 큰 준비금은 총점을 보존해 두 성분을 마련한다.
            world.SetFunds(amount <= 33 ? amount : amount / 2, amount <= 33 ? 0 : amount - amount / 2);
        }

        /// <summary>from 방향에서 지표를 따라 meters 만큼 앞(월드 +Z 쪽)으로 간 곳에 건물을 세운다 (점유 검사 없이 바로)</summary>
        Building SpawnAt(BuildingKind kind, Vector3 from, float meters)
        {
            return world.SpawnBuilding(kind, world.Offset(from, meters, Vector3.forward));
        }

        /// <summary>b 를 a 와의 직선 방향으로 움직여 두 전선 고정점 사이 거리를 target(m) 에 맞춘다</summary>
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

        // ── 길이 · 비용 ─────────────────────────────────────────

        [Test]
        public void AWire_UpToOneHundredMeters_IsAllowed_BeyondIsRefused_AndARefusalSpendsNothing()
        {
            Vector3 origin = TestWorld.Dir(30f, 20f);
            Building a = world.SpawnBuilding(BuildingKind.Turret, origin);
            Building b = SpawnAt(BuildingKind.Turret, origin, 90f);
            float length = SetAnchorDistance(a, b, 99.9f);
            Assert.AreEqual(99.9f, length, 0.02f, "구성: 고정점 사이 99.9m");

            WireCheck ok = Wiring.Check(a, b, out double measured, out int cost);
            Assert.AreEqual(WireCheck.Ok, ok, "99.9m 는 이을 수 있다");
            Assert.AreEqual(44, cost, "99.9m = ceil(4 * 10.85) = 나무 44");
            int wallet = Gm.Wallet.Amount;
            Assert.IsTrue(Wiring.TryConnect(a, b, out WireCheck connected), connected.ToString());
            Assert.AreEqual(wallet - 44, Gm.Wallet.Amount, "비용 44 를 차감했다");
            Assert.IsTrue(Gm.Power.IsLinked(a, b));
            Assert.AreEqual(44, Gm.Power.LinkBetween(a, b).Cost, "지불액은 전선에 저장된다");

            Building c = world.SpawnBuilding(BuildingKind.Turret, world.Offset(origin, 300f, Vector3.right));
            Building d = world.SpawnBuilding(BuildingKind.Turret, world.Offset(origin, 380f, Vector3.right));
            float longLength = SetAnchorDistance(c, d, 100.1f);
            Assert.AreEqual(100.1f, longLength, 0.02f, "구성: 고정점 사이 100.1m");
            wallet = Gm.Wallet.Amount;
            Assert.AreEqual(WireCheck.TooLong, Wiring.Check(c, d, out double tooLong, out int tooLongCost), "100.1m 는 너무 길다");
            Assert.Greater(tooLong, 100.0);
            Assert.IsFalse(Wiring.TryConnect(c, d, out WireCheck refused));
            Assert.AreEqual(WireCheck.TooLong, refused);
            Assert.AreEqual(wallet, Gm.Wallet.Amount, "거부하면 아무것도 차감하지 않는다");
            Assert.IsFalse(Gm.Power.IsLinked(c, d));
            StringAssert.Contains("너무 깁니다", Wiring.Describe(WireCheck.TooLong, c, d, tooLong, tooLongCost));
            Metric.Log($"전선 길이 경계: 99.9m(실측 {measured:F2}m) 연결 / 100.1m(실측 {tooLong:F2}m) 거부, 지출 0 확인");
        }

        [Test]
        public void TheCost_ScalesEachRoundedTwentyFiveMeterLengthCost_AndRoundsUp()
        {
            Vector3 origin = TestWorld.Dir(30f, 20f);
            float[] lengths = { 20f, 30f, 60f, 99.9f };
            int[] expected = { 11, 22, 33, 44 };
            var parts = new List<string>();
            for (int i = 0; i < lengths.Length; i++)
            {
                Vector3 row = world.Offset(origin, 150f * i, Vector3.right);
                Building a = world.SpawnBuilding(BuildingKind.Turret, row);
                Building b = SpawnAt(BuildingKind.Turret, row, 10f);
                float length = SetAnchorDistance(a, b, lengths[i]);
                int wallet = Gm.Wallet.Amount;
                Assert.IsTrue(Wiring.TryConnect(a, b, out WireCheck check), lengths[i] + "m: " + check);
                Assert.AreEqual(expected[i], wallet - Gm.Wallet.Amount, lengths[i] + "m (실측 " + length.ToString("F2") + "m) 의 비용");
                parts.Add(lengths[i].ToString("F1") + "m -> " + expected[i]);
            }
            Metric.Log("전선 비용 (25m 단위 올림 후 10.85배 올림): " + string.Join(" / ", parts));
        }

        // ── 연결 수 한도 ────────────────────────────────────────

        [Test]
        public void AnOrdinaryBuilding_TakesOneWire_TheSecondIsRefusedWithTheBuildingNamed()
        {
            Vector3 origin = TestWorld.Dir(30f, 20f);
            Building a = world.SpawnBuilding(BuildingKind.Turret, origin);
            Building b = SpawnAt(BuildingKind.Turret, origin, 40f);
            Building c = SpawnAt(BuildingKind.Turret, origin, -40f);
            Assert.AreEqual(1, a.WireCapacity, "일반 건물은 전선 1개");
            Assert.IsTrue(Wiring.TryConnect(a, b, out WireCheck first), first.ToString());

            int wallet = Gm.Wallet.Amount;
            Assert.IsFalse(Wiring.TryConnect(a, c, out WireCheck second));
            Assert.AreEqual(WireCheck.CapacityA, second, "첫 번째 건물이 가득 찼다");
            Assert.IsFalse(Wiring.TryConnect(c, a, out WireCheck reversed));
            Assert.AreEqual(WireCheck.CapacityB, reversed, "두 번째 건물이 가득 찼다");
            Assert.AreEqual(wallet, Gm.Wallet.Amount, "거부하면 지출 0");
            StringAssert.Contains(a.DisplayName, Wiring.Describe(WireCheck.CapacityA, a, c, 40.0, 2));
            StringAssert.Contains("가득", Wiring.Describe(WireCheck.CapacityA, a, c, 40.0, 2));
            Assert.AreEqual(1, Gm.Power.WireCountOf(a));
        }

        [Test]
        public void AWirePole_TakesAsManyWiresAsItsTier_FourSevenTen()
        {
            Vector3 origin = TestWorld.Dir(30f, 20f);
            int[] capacities = { 4, 7, 10 };
            for (int tier = 1; tier <= 3; tier++)
            {
                BuildingKind kind = WirePole.KindOfTier(tier);
                Vector3 row = world.Offset(origin, 200f * tier, Vector3.right);
                Building pole = world.SpawnBuilding(kind, row);
                Assert.AreEqual(capacities[tier - 1], pole.WireCapacity, "Mk" + tier + " 연결 수");
                var turrets = new List<Building>();
                for (int i = 0; i < capacities[tier - 1] + 1; i++)
                {
                    float angle = i * 360f / (capacities[tier - 1] + 1) * Mathf.Deg2Rad;
                    Vector3 around = row + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 0.0015f;   // 기둥에서 9m 쯤 둘레에 (지표 방향 오프셋 0.0015 라디안)
                    turrets.Add(world.SpawnBuilding(BuildingKind.Turret, around.normalized));
                }
                for (int i = 0; i < capacities[tier - 1]; i++)
                {
                    Assert.IsTrue(Wiring.TryConnect(pole, turrets[i], out WireCheck check), "Mk" + tier + " " + (i + 1) + "번째 전선: " + check);
                }
                Assert.AreEqual(capacities[tier - 1], Gm.Power.WireCountOf(pole));
                int wallet = Gm.Wallet.Amount;
                Assert.IsFalse(Wiring.TryConnect(pole, turrets[capacities[tier - 1]], out WireCheck over), "한도 + 1");
                Assert.AreEqual(WireCheck.CapacityA, over, "Mk" + tier + " 가득");
                Assert.AreEqual(wallet, Gm.Wallet.Amount);
            }
            Metric.Log("전선 기둥 연결 수: Mk1 4 / Mk2 7 / Mk3 10 개까지 연결, 하나 더는 거부(지출 0)");
        }

        [Test]
        public void APylon_TakesFourWires_AndItsProximityLinksDoNotCount()
        {
            Vector3 origin = TestWorld.Dir(30f, 20f);
            Building pylon = world.SpawnBuilding(BuildingKind.Pylon, origin);
            Building near = SpawnAt(BuildingKind.Turret, origin, 30f);   // 반경 60m 안: 근접 자동 연결 (전선이 아니다)
            Assert.IsTrue(Gm.Power.IsPylonLinked(pylon, near), "구성: 근접 자동 연결");
            Assert.AreEqual(4, pylon.WireCapacity);
            var turrets = new List<Building>();
            for (int i = 0; i < 5; i++)
            {
                float angle = i * 72f * Mathf.Deg2Rad;
                Vector3 around = origin + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 0.0125f;   // 약 75m 둘레 (근접 반경 60m 밖)
                turrets.Add(world.SpawnBuilding(BuildingKind.Turret, around.normalized));
            }
            for (int i = 0; i < 4; i++)
            {
                Assert.IsTrue(Wiring.TryConnect(pylon, turrets[i], out WireCheck check), (i + 1) + "번째 전선: " + check);
            }
            Assert.AreEqual(4, Gm.Power.WireCountOf(pylon), "전선 4개 (근접 연결은 세지 않는다)");
            Assert.IsFalse(Wiring.TryConnect(pylon, turrets[4], out WireCheck fifth));
            Assert.AreEqual(WireCheck.CapacityA, fifth, "다섯 번째 전선은 거부");
        }

        // ── 송전탑끼리 300m ─────────────────────────────────────

        [Test]
        public void TwoPylons_MayBeWiredUpToThreeHundredMeters_ButAPylonAndABuildingOnlyOneHundred()
        {
            Vector3 origin = TestWorld.Dir(30f, 20f);
            Building p1 = world.SpawnBuilding(BuildingKind.Pylon, origin);
            Building p2 = SpawnAt(BuildingKind.Pylon, origin, 250f);
            Assert.AreEqual(299.9f, SetAnchorDistance(p1, p2, 299.9f), 0.03f);
            Assert.AreEqual(WireCheck.Ok, Wiring.Check(p1, p2, out double ok, out int cost), "송전탑끼리 299.9m 는 된다");
            Assert.AreEqual(131, cost, "299.9m: ceil(12 x 217/20) = 나무 131");
            Assert.AreEqual(300f, Wiring.MaxLengthOf(p1, p2));

            SetAnchorDistance(p1, p2, 300.1f);
            Assert.AreEqual(WireCheck.TooLong, Wiring.Check(p1, p2, out double tooLong, out _), "송전탑끼리 300.1m 는 안 된다");

            Building turretFar = SpawnAt(BuildingKind.Turret, origin, -150f);
            Assert.AreEqual(100f, Wiring.MaxLengthOf(p1, turretFar), "송전탑 - 건물은 100m");
            Assert.AreEqual(WireCheck.TooLong, Wiring.Check(p1, turretFar, out double mixed, out _), "송전탑 - 건물 150m 는 거부 (100m 한도)");
            Metric.Log($"송전탑 전선: 송전탑끼리 299.9m(실측 {ok:F2}) 연결 · 300.1m(실측 {tooLong:F2}) 거부, 송전탑-건물 {mixed:F0}m 는 100m 한도로 거부");
        }

        // ── 다른 천체 · 송수신기 ─────────────────────────────────

        [Test]
        public void AWireBetweenTwoBodies_IsRefused()
        {
            Asteroid l1 = world.AsteroidNamed("L1");
            Building onPlanet = world.SpawnBuilding(BuildingKind.Turret, TestWorld.Dir(30f, 20f));
            Building onAsteroid = world.SpawnBuildingLocal(l1, BuildingKind.Turret, Vector3.up);
            int wallet = Gm.Wallet.Amount;
            Assert.AreEqual(WireCheck.DifferentBody, Wiring.Check(onPlanet, onAsteroid, out _, out _));
            Assert.IsFalse(Wiring.TryConnect(onPlanet, onAsteroid, out WireCheck result));
            Assert.AreEqual(WireCheck.DifferentBody, result);
            Assert.AreEqual(wallet, Gm.Wallet.Amount);
            StringAssert.Contains("다른 천체", Wiring.Describe(WireCheck.DifferentBody, onPlanet, onAsteroid, 0.0, 0));
        }

        [TestCase(BuildingKind.Transmitter, BuildingKind.Receiver)]
        [TestCase(BuildingKind.Transmitter, BuildingKind.Transmitter)]
        [TestCase(BuildingKind.Receiver, BuildingKind.Receiver)]
        public void Relays_CanWireDirectlyToEachOther_WithTheSameOneWireLimit(BuildingKind firstKind, BuildingKind secondKind)
        {
            Vector3 origin = TestWorld.Dir(30f, 20f);
            Building first = world.SpawnBuilding(firstKind, origin);
            Building second = SpawnAt(secondKind, origin, 30f);
            Building turret = SpawnAt(BuildingKind.Turret, origin, -30f);
            Assert.IsTrue(PowerNetwork.CanWire(first, second));
            Assert.AreEqual(1, first.WireCapacity, "송수신기도 전선 1개");
            Assert.AreEqual(1, second.WireCapacity);
            Assert.IsTrue(Wiring.TryConnect(first, second, out WireCheck check), "송수신기끼리도 직접 전선을 잇는다: " + check);
            Assert.AreEqual(WireCheck.CapacityA, Wiring.Check(first, turret, out _, out _), "첫 송수신기의 둘째 전선은 거부");
            Assert.AreEqual(WireCheck.CapacityB, Wiring.Check(turret, second, out _, out _), "상대 송수신기의 둘째 전선도 거부");

            Assert.IsTrue(Wiring.TryRemove(first, second, out _));
            Assert.IsTrue(Wiring.TryConnect(first, turret, out check), "송수신기와 일반 건물도 같은 전선 규칙: " + check);
        }

        // ── 자원 ────────────────────────────────────────────────

        [Test]
        public void NotEnoughResources_RefusesTheWire_AndSpendsNothing_AndExactlyTheCostIsEnough()
        {
            Vector3 origin = TestWorld.Dir(30f, 20f);
            Building a = world.SpawnBuilding(BuildingKind.Turret, origin);
            Building b = SpawnAt(BuildingKind.Turret, origin, 40f);
            SetAnchorDistance(a, b, 60f);   // ceil(3 * 10.85) = 33
            SetWallet(32);
            Assert.AreEqual(WireCheck.Funds, Wiring.Check(a, b, out _, out int cost));
            Assert.AreEqual(33, cost);
            Assert.IsFalse(Wiring.TryConnect(a, b, out WireCheck result));
            Assert.AreEqual(WireCheck.Funds, result);
            Assert.AreEqual(32, Gm.Wallet.Amount, "모자라면 차감 0");
            Assert.IsFalse(Gm.Power.IsLinked(a, b));
            StringAssert.Contains("자원이 부족", Wiring.Describe(WireCheck.Funds, a, b, 60.0, cost));

            SetWallet(33);
            Assert.IsTrue(Wiring.TryConnect(a, b, out result), "정확히 비용만큼이면 이어진다: " + result);
            Assert.AreEqual(0, Gm.Wallet.Amount);
        }

        // ── 환불 ────────────────────────────────────────────────

        [Test]
        public void RemovingAWire_RefundsWhatWasPaid_EvenAfterTheCostSettingChanged()
        {
            Vector3 origin = TestWorld.Dir(30f, 20f);
            Building a = world.SpawnBuilding(BuildingKind.Turret, origin);
            Building b = SpawnAt(BuildingKind.Turret, origin, 40f);
            SetAnchorDistance(a, b, 60f);
            int before = Gm.Wallet.Amount;
            Assert.IsTrue(Wiring.TryConnect(a, b, out _));
            Assert.AreEqual(before - 33, Gm.Wallet.Amount);

            Cfg.metersPerCost = 10f;   // 설정이 바뀌어도 지불한 값을 그대로 돌려준다
            Assert.IsTrue(Wiring.TryRemove(a, b, out int refund));
            Assert.AreEqual(33, refund);
            Assert.AreEqual(before, Gm.Wallet.Amount, "전액 환불");
            Assert.IsFalse(Gm.Power.IsLinked(a, b));
            StringAssert.Contains("환불", Gm.ToastText);
            Assert.IsFalse(Wiring.TryRemove(a, b, out refund), "이미 없는 전선");
            Assert.AreEqual(0, refund);
            Assert.AreEqual(before, Gm.Wallet.Amount);
        }

        [Test]
        public void WhenABuildingIsDestroyedOrDismantled_ItsWiresGoAndTheirCostIsRefundedOnce()
        {
            Vector3 origin = TestWorld.Dir(30f, 20f);
            Building pole = world.SpawnBuilding(BuildingKind.WirePoleMk2, origin);
            Building t1 = SpawnAt(BuildingKind.Turret, origin, 40f);
            Building t2 = SpawnAt(BuildingKind.Turret, origin, -60f);
            Building t3 = SpawnAt(BuildingKind.Turret, origin, 80f);
            SetAnchorDistance(pole, t1, 30f);   // 2
            SetAnchorDistance(pole, t2, 60f);   // 3
            SetAnchorDistance(pole, t3, 90f);   // 4
            int start = Gm.Wallet.Amount;
            Assert.IsTrue(Wiring.TryConnect(pole, t1, out _));
            Assert.IsTrue(Wiring.TryConnect(pole, t2, out _));
            Assert.IsTrue(Wiring.TryConnect(pole, t3, out _));
            Assert.AreEqual(start - 99, Gm.Wallet.Amount, "전선 비용 22 + 33 + 44");

            // 터렛 하나가 파괴되면 그 전선(33)만 돌려받는다
            t2.Break();
            Assert.AreEqual(start - 66, Gm.Wallet.Amount, "t2 의 전선 33 환불");
            Assert.AreEqual(2, Gm.Power.WireCountOf(pole));

            // 기둥이 파괴되면 남은 전선 둘의 지불액(22 + 44)이 한 번에 돌아온다
            pole.Break();
            Assert.AreEqual(start, Gm.Wallet.Amount, "기둥 파괴: 붙은 전선 전부 환불 (전선 비용 합계가 정확히 원래대로)");
            Assert.AreEqual(0, Gm.Power.Links.Count);
            Assert.AreEqual(start, Gm.Wallet.Amount, "한 번만 환불했다");

            // 철거(Dismantle)도 같다
            Building pole2 = SpawnAt(BuildingKind.WirePoleMk1, origin, 200f);
            Building t4 = SpawnAt(BuildingKind.Turret, origin, 230f);
            SetAnchorDistance(pole2, t4, 49.9f);   // 22 (환불 시험은 float 경계를 피한다. 정확히 50m 비용은 WireMathTests에서 검증)
            Assert.IsTrue(Wiring.TryConnect(pole2, t4, out _));
            Assert.AreEqual(start - 22, Gm.Wallet.Amount);
            pole2.Dismantle();
            Assert.AreEqual(start, Gm.Wallet.Amount, "철거한 기둥의 전선도 환불");
            Assert.AreEqual(0, Gm.Power.Links.Count);
            Metric.Log("건물 파괴 · 철거 환불: 터렛 파괴 시 그 전선만 (33), 기둥 파괴 · 철거 시 붙은 전선 전부 (22 + 44 / 22) 를 정확히 한 번 환불, 기둥 자체 비용은 환불 없음");
        }

        // ── 빈 땅 클릭: 기둥 자동 설치 ───────────────────────────

        Placement PoleSpot(Vector3 fromDir, float meters)
        {
            Vector3 point = world.SurfacePoint(world.Offset(fromDir, meters, Vector3.forward));
            return Gm.Buildings.EvaluateAt(Gm.Planet, point, Vector3.forward, null, BuildingKind.WirePoleMk1);
        }

        [Test]
        public void ClickingEmptyGround_PlacesAMk1PoleAndWiresIt_ForThePoleCostPlusTheWireCost()
        {
            Vector3 origin = TestWorld.Dir(30f, 20f);
            Building first = world.SpawnBuilding(BuildingKind.Turret, origin);
            Placement spot = PoleSpot(origin, 40f);
            Assert.IsTrue(spot.IsValid, "구성: 40m 앞 빈 땅은 기둥을 세울 수 있다 (" + spot.Result + ")");

            WireCheck check = Wiring.CheckNewPole(first, spot, out double length, out int wireCost, out ResourceCost total);
            Assert.AreEqual(WireCheck.Ok, check);
            int poleCost = Gm.Buildings.CostOf(BuildingKind.WirePoleMk1).Total;
            Assert.AreEqual(poleCost + wireCost, total.Total, "합계 = 기둥 + 전선");
            Assert.AreEqual(Gm.Buildings.CostOf(BuildingKind.WirePoleMk1) + new ResourceCost(wireCost,0), total, "합계의 두 성분 = 기둥 두 성분 + 전선 나무");
            Assert.AreEqual((int)(((long)System.Math.Ceiling(length / 25.0) * 217 + 19) / 20), wireCost);

            int wallet = Gm.Wallet.Amount;
            ResourceCost balanceBeforeBuild = Gm.Wallet.Balance;
            int buildings = Building.All.Count;
            Assert.IsTrue(Wiring.TryConnectNewPole(first, spot, out WireCheck result, out Building pole), result.ToString());
            Assert.IsNotNull(pole);
            var wirePole = pole as WirePole;
            Assert.IsNotNull(wirePole, "자동으로 세운 것은 전선 기둥");
            Assert.AreEqual(1, wirePole.Tier, "Mk1");
            Assert.AreEqual(buildings + 1, Building.All.Count);
            Assert.AreEqual(wallet - total.Total, Gm.Wallet.Amount, "기둥 비용 + 전선 비용을 차감");
            Assert.AreEqual(balanceBeforeBuild - total, Gm.Wallet.Balance, "나무·광석 각각 차감");
            Assert.IsTrue(Gm.Power.IsLinked(first, pole));
            Assert.AreEqual(wireCost, Gm.Power.LinkBetween(first, pole).Cost, "전선 지불액만 전선에 저장된다 (기둥 자체는 환불 없음)");
            Assert.AreEqual(Gm.Planet, pole.Body);
            Metric.Log($"자동 기둥: 40m 앞 빈 땅 -> Mk1 설치 + 연결, 길이 {length:F1}m, 전선 비용 {wireCost} + 기둥 비용 {poleCost} = {total} 차감");
        }

        [Test]
        public void AFailedGroundClick_BuildsNoPole_AndSpendsNothing()
        {
            Vector3 origin = TestWorld.Dir(30f, 20f);
            Building first = world.SpawnBuilding(BuildingKind.Turret, origin);
            int wallet = Gm.Wallet.Amount;
            int buildings = Building.All.Count;

            // 너무 멀다 (150m)
            Placement far = PoleSpot(origin, 150f);
            Assert.AreEqual(WireCheck.TooLong, Wiring.CheckNewPole(first, far, out _, out _, out _));
            Assert.IsFalse(Wiring.TryConnectNewPole(first, far, out WireCheck result, out Building pole));
            Assert.AreEqual(WireCheck.TooLong, result);
            Assert.IsNull(pole);

            // 자원이 기둥 + 전선 합계보다 1 모자라다
            Placement near = PoleSpot(origin, 40f);
            Wiring.CheckNewPole(first, near, out _, out _, out ResourceCost total);
            world.LeaveShort(total);
            Assert.AreEqual(WireCheck.Funds, Wiring.CheckNewPole(first, near, out _, out _, out _));
            Assert.IsFalse(Wiring.TryConnectNewPole(first, near, out result, out pole));
            Assert.AreEqual(WireCheck.Funds, result);
            Assert.AreEqual(total.Total - 1, Gm.Wallet.Amount);

            // 첫 건물이 가득 찼다
            SetWallet(1000);
            Building other = SpawnAt(BuildingKind.Turret, origin, -40f);
            Assert.IsTrue(Wiring.TryConnect(first, other, out _));
            wallet = Gm.Wallet.Amount;
            Assert.AreEqual(WireCheck.CapacityA, Wiring.CheckNewPole(first, near, out _, out _, out _));
            Assert.IsFalse(Wiring.TryConnectNewPole(first, near, out result, out pole));
            Assert.AreEqual(WireCheck.CapacityA, result);

            // 자리가 막혔다 (다른 건물과 너무 가깝다)
            Building blocker = SpawnAt(BuildingKind.Turret, origin, 40f);
            Placement blocked = PoleSpot(origin, 40f);
            Assert.AreNotEqual(PlaceResult.Ok, blocked.Result, "구성: 터렛 바로 위라 자리가 막혔다");
            Assert.AreEqual(WireCheck.NoPlacement, Wiring.CheckNewPole(first, blocked, out _, out _, out _));

            Assert.AreEqual(wallet, Gm.Wallet.Amount, "실패한 시도는 모두 지출 0");
            Assert.AreEqual(buildings + 2, Building.All.Count, "기둥은 하나도 세워지지 않았다 (구성용 건물 둘만 늘었다)");
        }

        // ── 우클릭 철거 선택 ─────────────────────────────────────

        [Test]
        public void PickWire_ReturnsTheWireUnderTheLookRay_AndNothingWhenTheRayPassesFarFromIt()
        {
            Vector3 origin = TestWorld.Dir(30f, 20f);
            Building a = world.SpawnBuilding(BuildingKind.Turret, origin);
            Building b = SpawnAt(BuildingKind.Turret, origin, 60f);
            SetAnchorDistance(a, b, 60f);
            Assert.IsTrue(Wiring.TryConnect(a, b, out _));

            CelestialBody body = Gm.Planet;
            var curve = new WireCurve(body, a.WireAnchorPosition, b.WireAnchorPosition, false, Cfg, world.Config.fx.wireSegmentLength);
            Vector3 mid = curve.Point(curve.Segments / 2);
            Vector3 up = body.UpAt(mid);
            Vector3 eye = mid + up * 1.6f - (b.WireAnchorPosition - a.WireAnchorPosition).normalized * 6f + Vector3.Cross(up, b.WireAnchorPosition - a.WireAnchorPosition).normalized * 5f;

            var onWire = new Ray(eye, (mid - eye).normalized);
            Assert.IsTrue(Wiring.PickWire(onWire, Cfg.aimRange, Cfg.pickRadius, out PowerNetwork.Link picked), "전선을 똑바로 바라보면 고른다");
            Assert.AreSame(Gm.Power.LinkBetween(a, b), picked);

            Vector3 away = mid + Vector3.Cross(up, b.WireAnchorPosition - a.WireAnchorPosition).normalized * 3f + up * 4f;
            var offWire = new Ray(eye, (away - eye).normalized);
            Assert.IsFalse(Wiring.PickWire(offWire, Cfg.aimRange, Cfg.pickRadius, out picked), "전선에서 멀리 빗나가면 고르지 않는다");
            Assert.IsNull(picked);

            var tooFarAway = new Ray(eye - (mid - eye).normalized * 100f, (mid - eye).normalized);
            Assert.IsFalse(Wiring.PickWire(tooFarAway, Cfg.aimRange, Cfg.pickRadius, out _), "광선을 따라 조준 거리(30m)보다 멀리서는 고르지 않는다");
        }

        // ── 곡선 ────────────────────────────────────────────────

        [Test]
        public void TheSaggingCurve_EndsAtTheAnchors_HangsLowerInTheMiddle_AndStaysAboveTheGroundOnThePlanetAndAnAsteroid()
        {
            Vector3 origin = TestWorld.Dir(30f, 20f);
            Building a = world.SpawnBuilding(BuildingKind.Turret, origin);
            Building b = SpawnAt(BuildingKind.Turret, origin, 90f);
            SetAnchorDistance(a, b, 99.9f);
            CheckCurve(Gm.Planet, a, b, "행성");

            Asteroid l1 = world.AsteroidNamed("L1");
            Building c = world.SpawnBuildingLocal(l1, BuildingKind.Turret, Vector3.up);
            Building d =world.SpawnBuildingLocal(l1, BuildingKind.Turret, (Vector3.up + Vector3.right * 0.55f).normalized);
            CheckCurve(l1, c, d, "소행성 L1");
        }

        void CheckCurve(CelestialBody body, Building a, Building b, string label)
        {
            var curve = new WireCurve(body, a.WireAnchorPosition, b.WireAnchorPosition, false, Cfg, world.Config.fx.wireSegmentLength);
            Assert.Less(Vector3.Distance(curve.Point(0), a.WireAnchorPosition), 0.01f, label + ": 시작점 = 고정점");
            Assert.Less(Vector3.Distance(curve.Point(curve.Segments), b.WireAnchorPosition), 0.01f, label + ": 끝점 = 고정점");
            float lowest = float.MaxValue;
            for (int i = 0; i <= curve.Segments; i++)
            {
                lowest = Mathf.Min(lowest, (curve.Point(i) - body.Center).magnitude - body.Radius);
            }
            Assert.GreaterOrEqual(lowest, Cfg.groundClearance - 0.01f, label + ": 곡선은 지표 위 " + Cfg.groundClearance + "m 이상 (최저 " + lowest.ToString("F2") + "m)");
            float anchorHeight = Mathf.Min((a.WireAnchorPosition - body.Center).magnitude, (b.WireAnchorPosition - body.Center).magnitude) - body.Radius;
            Assert.Greater(curve.Sag, 0f, label + ": 처진다");
            Assert.LessOrEqual(curve.Sag, anchorHeight - Cfg.groundClearance + 0.01f, label + ": 처짐은 낮은 고정점 높이 - 지상 여유 이하");
            Metric.Log($"처진 전선 곡선 ({label}): 길이 {Vector3.Distance(a.WireAnchorPosition, b.WireAnchorPosition):F1}m, 분할 {curve.Segments}, 처짐 {curve.Sag:F2}m, 낮은 고정점 높이 {anchorHeight:F2}m, 곡선 최저 지표 위 {lowest:F2}m (지상 여유 {Cfg.groundClearance}m)");
        }
    }
}
