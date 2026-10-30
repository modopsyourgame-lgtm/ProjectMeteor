using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 송전탑 전력망 통합 (2차 6단계, PlayMode): 반경 안/밖 자동 연결(경계 ±1m) · 송전탑 건설 이후에 지은 건물의 자동 연결 · 송전탑 체인 ·
    /// 송전탑 파괴/철거/운석 피해 시 망 분리(분리 전후 망 개수와 각 망의 생산 · 소비 · 충족률) · 전선과 송전탑 간선이 한 망으로 합쳐짐 · 다른 천체와는 연결 안 됨 ·
    /// 비용(전선보다 비쌈) · 간선 재계산이 건설/파괴 이벤트 때만 일어남(카운터) · 부하(건물 200개 x 송전탑 20개).
    /// 위치는 한 지점에서 지표를 따라 잰 호 길이(m)로 놓는다 (60m 부근에서 호와 직선의 차이는 0.00025m 라 경계 ±1m 판정에는 영향이 없다).
    /// </summary>
    public class PylonPowerPlayTests
    {
        TestWorld world;

        [SetUp]
        public void SetUp() => world = CreatePowerFixture();

        // 망 분리/합류에서 부족률과 정확한 합계를 비교하기 위한 시험 전용 공급표.
        static TestWorld CreatePowerFixture() => TestWorld.Create(c =>
        {
            c.energy.outputByTier[0] = 10f;
            c.energy.outputByTier[1] = 22f;
            c.energy.outputByTier[2] = 38f;
        });

        [TearDown]
        public void TearDown() => world.Dispose();

        static readonly Vector3 Origin = TestWorld.Dir(20f, 10f);

        PowerNetwork Power => world.Gm.Power;

        /// <summary>Origin 에서 오른쪽(+)/왼쪽(-)으로 지표를 따라 meters 만큼 간 방향</summary>
        Vector3 At(float meters) => world.Offset(Origin, meters, Vector3.right);

        PowerGrid GridOf(Building b) => Power.GetGrid(b);

        static float Dist(Building a, Building b) => Vector3.Distance(a.transform.position, b.transform.position);

        sealed class Chain
        {
            public Extractor E;   // 생산 10 (Lv1), 0m
            public Turret A;      // 소비 12, 10m
            public Pylon P1;      // 50m
            public Pylon P2;      // 100m
            public Radar B;       // 소비 10, 150m
            public Extractor C;   // 생산 22 (Lv2), 400m (멀리 떨어진 외톨이)
        }

        /// <summary>반경 60: E-P1 50m, A-P1 40m, P1-P2 50m, P2-B 50m 만 이어진다. E-P2 100m, B-P1 100m 등은 반경 밖.</summary>
        Chain BuildChain()
        {
            return new Chain
            {
                E = world.SpawnExtractor(At(0f), 1, 1),
                A = world.SpawnTurret(At(12f)),      // 점유 반경 5 + 포탑 2.5 + 여백 1.0보다 멀리 둔다 (업그레이드해도 반경 불변).
                P1 = world.SpawnPylon(At(50f)),
                P2 = world.SpawnPylon(At(100f)),
                B = world.SpawnRadar(At(150f)),
                C = world.SpawnExtractor(At(400f), 1, 2),
            };
        }

        static string GridText(PowerGrid g) => $"[생산 {g.Production} / 소비 {g.Consumption} / 충족률 {g.Satisfaction}, 시설 {g.NodeIds.Count}개]";

        // ── 검증 1: 반경 안/밖 연결 (경계 ±1m) ──────────────────

        [Test]
        public void ABuildingInsideThePylonRadius_IsLinkedAutomatically_AndOutsideIsNot_PlusMinusOneMeter()
        {
            float radius = world.Config.pylon.radius;
            Assert.AreEqual(60f, radius);

            Pylon pylon = world.SpawnPylon(At(0f));
            Extractor in59 = world.SpawnExtractor(At(59f), 2, 1);       // 생산 90, 반경 안 1m
            Extractor out61 = world.SpawnExtractor(At(61f), 1, 2);      // 생산 22, 반경 밖 1m
            Turret inLeft = world.SpawnTurret(At(-59f));             // 소비 12, 반대쪽 반경 안
            Radar outLeft = world.SpawnRadar(At(-61f));              // 소비 10, 반대쪽 반경 밖

            Assert.LessOrEqual(Dist(pylon, in59), radius, "59m 호 = 직선 " + Dist(pylon, in59));
            Assert.Greater(Dist(pylon, out61), radius);
            Assert.IsTrue(Power.IsPylonLinked(pylon, in59), "59m: 연결");
            Assert.IsFalse(Power.IsPylonLinked(pylon, out61), "61m: 비연결");
            Assert.IsTrue(Power.IsPylonLinked(pylon, inLeft), "반대쪽 59m: 연결");
            Assert.IsFalse(Power.IsPylonLinked(pylon, outLeft), "반대쪽 61m: 비연결");
            Assert.AreEqual(2, Power.PylonLinks.Count);
            Assert.AreEqual(2, pylon.LinkedBuildingCount);
            Assert.AreEqual(0, pylon.LinkedPylonCount);

            // 전력망: {송전탑, in59, inLeft} 생산 90 소비 12 / out61 따로 / outLeft 따로
            PowerGrid main = GridOf(pylon);
            Assert.AreSame(main, GridOf(in59));
            Assert.AreSame(main, GridOf(inLeft));
            Assert.AreEqual(3, main.NodeIds.Count);
            Assert.AreEqual(90f, main.Production);
            Assert.AreEqual(12f, main.Consumption);
            Assert.AreEqual(1f, main.Satisfaction);
            PowerGrid outer = GridOf(out61);
            Assert.AreNotSame(main, outer, "반경 밖 건물은 다른 망");
            Assert.AreEqual(1, outer.NodeIds.Count);
            Assert.AreEqual(22f, outer.Production);
            PowerGrid outerLeft = GridOf(outLeft);
            Assert.AreNotSame(main, outerLeft);
            Assert.AreEqual(0f, outerLeft.Satisfaction, "전력 없는 소비자");
            Assert.AreEqual(3, Power.Grids.Count);

            // 경계 바로 안팎(±0.01m)도 실제 직선거리 기준으로 갈린다
            var lines = new List<string>();
            foreach (float arc in new[] { 59f, 59.99f, 60.01f, 61f })
            {
                Extractor probe = world.SpawnExtractor(world.Offset(Origin, arc, Vector3.back), 1, 1); // 다른 방향(뒤쪽)으로 같은 거리
                float d = Dist(pylon, probe);
                bool linked = Power.IsPylonLinked(pylon, probe);
                Assert.AreEqual(d <= radius, linked, $"호 {arc}m (직선 {d:F5}m)");
                lines.Add($"{arc}m(직선 {d:F4}m) {(linked ? "연결" : "비연결")}");
                probe.Break();
            }
            Metric.Log($"송전탑 반경 안/밖 연결(실제 시설, 반경 {radius}m): 59m 건물 연결 / 61m 건물 비연결 (송전탑-59m 건물 직선 {Dist(pylon, in59):F4}m, 61m 건물 {Dist(pylon, out61):F4}m), "
                + $"송전탑이 속한 망 {GridText(main)}, 반경 밖 건물 망 {GridText(outer)}, 전력망 {Power.Grids.Count}개 / 경계 확인: " + string.Join(", ", lines));
        }

        [Test]
        public void ABuildingBuiltAfterThePylon_IsLinkedAutomatically_ThroughTheRealBuildPath()
        {
            BuildingService svc = world.Gm.Buildings;
            TestWorld.Fund(world.Gm.Wallet, 5000, 5000);
            Pylon pylon = world.SpawnPylon(At(0f));
            Assert.AreEqual(0, Power.PylonLinks.Count, "아직 연결할 건물이 없다");

            // 송전탑을 세운 뒤에 실제 건설 경로(Evaluate -> Place)로 지은 건물: 반경 안이면 자동 연결, 밖이면 아님
            Building turret = svc.Place(BuildingKind.Turret, svc.EvaluateAt(world.SurfacePoint(At(40f)), Vector3.forward, null, BuildingKind.Turret));
            Building laser = svc.Place(BuildingKind.Laser, svc.EvaluateAt(world.SurfacePoint(At(-45f)), Vector3.forward, null, BuildingKind.Laser));
            Building farExtractor = svc.Place(BuildingKind.Extractor, svc.EvaluateAt(world.SurfacePoint(At(80f)), Vector3.forward, null, BuildingKind.Extractor));
            Assert.IsNotNull(turret);
            Assert.IsNotNull(laser);
            Assert.IsNotNull(farExtractor);
            Assert.IsTrue(Power.IsPylonLinked(pylon, turret), "송전탑 건설 이후에 지은 포탑(40m): 자동 연결");
            Assert.IsTrue(Power.IsPylonLinked(pylon, laser), "레이저(45m): 자동 연결");
            Assert.IsFalse(Power.IsPylonLinked(pylon, farExtractor), "추출기(80m): 반경 밖");
            Assert.AreSame(GridOf(pylon), GridOf(turret));
            Assert.AreNotSame(GridOf(pylon), GridOf(farExtractor));

            // 반대 순서: 건물이 먼저, 송전탑이 나중 (송전탑이 지어질 때도 다시 계산한다)
            Pylon late = (Pylon)svc.Place(BuildingKind.Pylon, svc.EvaluateAt(world.SurfacePoint(At(120f)), Vector3.forward, null, BuildingKind.Pylon));
            Assert.IsNotNull(late);
            Assert.IsTrue(Power.IsPylonLinked(late, farExtractor), "나중에 지은 송전탑(120m)이 80m 추출기(40m 거리)에 연결");
            Assert.IsFalse(Power.IsPylonLinked(late, pylon), "두 송전탑은 120m 떨어져 있다");
            Assert.IsFalse(Power.IsPylonLinked(late, turret), "포탑(40m)까지 80m: 반경 밖");
            Assert.AreEqual(3, Power.PylonLinks.Count, "송전탑-포탑, 송전탑-레이저, 나중 송전탑-추출기");
            Metric.Log($"송전탑 건설 이후 지은 건물 자동 연결(Evaluate -> Place): 포탑 40m 연결 / 레이저 45m 연결 / 추출기 80m 비연결, 그 뒤 지은 두 번째 송전탑(120m)은 추출기(40m 거리)에 연결·첫 송전탑(120m)과 포탑(80m)에는 비연결, 근접 간선 {Power.PylonLinks.Count}개");
        }

        // ── 검증 2: 송전탑 체인 ─────────────────────────────────

        [Test]
        public void TwoPylonsInsideEachOthersRadius_ChainTwoFarBuildingsIntoOneGrid()
        {
            Chain c = BuildChain();
            Assert.Greater(Dist(c.E, c.B), 2f * world.Config.pylon.radius, "E 와 B 는 반경의 2.5배 떨어져 있다 (150m)");
            Assert.IsFalse(Power.IsPylonLinked(c.E, c.B));
            Assert.IsTrue(Power.IsPylonLinked(c.E, c.P1) && Power.IsPylonLinked(c.A, c.P1) && Power.IsPylonLinked(c.P1, c.P2) && Power.IsPylonLinked(c.P2, c.B));
            Assert.IsFalse(Power.IsPylonLinked(c.E, c.P2), "E-P2 100m");
            Assert.IsFalse(Power.IsPylonLinked(c.B, c.P1), "B-P1 100m");
            Assert.AreEqual(4, Power.PylonLinks.Count);
            Assert.AreEqual(1, c.P1.LinkedPylonCount);
            Assert.AreEqual(2, c.P1.LinkedBuildingCount);
            Assert.AreEqual(1, c.P2.LinkedPylonCount);
            Assert.AreEqual(1, c.P2.LinkedBuildingCount);

            PowerGrid main = GridOf(c.E);
            foreach (Building b in new Building[] { c.A, c.P1, c.P2, c.B }) Assert.AreSame(main, GridOf(b), b.DisplayName);
            Assert.AreEqual(5, main.NodeIds.Count);
            Assert.AreEqual(10f, main.Production);
            Assert.AreEqual(22f, main.Consumption, "포탑 12 + 레이더 10 (송전탑은 소비 0)");
            Assert.AreEqual(10f / 22f, main.Satisfaction, 1e-6f);
            Assert.AreEqual(2, Power.Grids.Count, "{E, A, P1, P2, B} 와 외톨이 {C}");
            Assert.AreEqual(10f / 22f, c.B.PowerSatisfaction, 1e-6f, "멀리 떨어진 레이더도 같은 망의 충족률");
            Metric.Log($"송전탑 체인: 건물 E(0m) - 송전탑(50m) - 송전탑(100m) - 레이더(150m) (E-레이더 직선 {Dist(c.E, c.B):F2}m = 반경 {world.Config.pylon.radius}m 의 {Dist(c.E, c.B) / world.Config.pylon.radius:F2}배), 근접 간선 {Power.PylonLinks.Count}개, 전력망 {Power.Grids.Count}개: 큰 망 {GridText(main)}, 외톨이 {GridText(GridOf(c.C))}");
        }

        // ── 검증 3: 송전탑 파괴 시 망 분리 ──────────────────────

        [TestCase("break")]
        [TestCase("dismantle")]
        public void DestroyingTheSecondPylon_SplitsTheGrid_AndEachGridHasItsOwnProductionConsumptionAndSatisfaction(string how)
        {
            Chain c = BuildChain();
            Assert.AreEqual(2, Power.Grids.Count, "분리 전");
            Assert.AreEqual(10f / 22f, GridOf(c.E).Satisfaction, 1e-6f);
            float radarEfficiencyBefore = c.B.Efficiency;
            Assert.AreEqual(10f / 22f, radarEfficiencyBefore, 1e-6f);

            if (how == "break") c.P2.Break();
            else c.P2.Dismantle();

            // 분리 직후 (프레임이 지나지 않아도 즉시): 망 3개
            Assert.AreEqual(3, Power.Grids.Count, "P2 가 사라지면 {E,A,P1} / {B} / {C}");
            PowerGrid left = GridOf(c.E);
            Assert.AreSame(left, GridOf(c.A));
            Assert.AreSame(left, GridOf(c.P1));
            Assert.AreEqual(3, left.NodeIds.Count);
            Assert.AreEqual(10f, left.Production);
            Assert.AreEqual(12f, left.Consumption);
            Assert.AreEqual(10f / 12f, left.Satisfaction, 1e-6f);
            PowerGrid right = GridOf(c.B);
            Assert.AreNotSame(left, right);
            Assert.AreEqual(1, right.NodeIds.Count);
            Assert.AreEqual(0f, right.Production);
            Assert.AreEqual(10f, right.Consumption);
            Assert.AreEqual(0f, right.Satisfaction);
            Assert.AreEqual(0f, c.B.Efficiency, "전력을 잃은 레이더의 효율 0");
            Assert.AreEqual(10f / 12f, c.A.PowerSatisfaction, 1e-6f, "포탑은 왼쪽 망의 충족률");
            Assert.AreEqual(22f, GridOf(c.C).Production, "외톨이 망은 그대로");
            Assert.IsFalse(Power.IsPylonLinked(c.P1, c.P2));
            Assert.AreEqual(2, Power.PylonLinks.Count, "남은 근접 간선: E-P1, A-P1");

            string afterP2 = $"왼쪽 {GridText(left)}, 오른쪽 {GridText(right)}, 외톨이 {GridText(GridOf(c.C))}, 망 {Power.Grids.Count}개";

            // 첫 번째 송전탑도 사라지면: {E} / {A} / {B} / {C}
            if (how == "break") c.P1.Break();
            else c.P1.Dismantle();
            Assert.AreEqual(4, Power.Grids.Count);
            Assert.AreEqual(1f, GridOf(c.E).Satisfaction, "E 만 남은 망: 소비 없음 -> 충족률 1");
            Assert.AreEqual(10f, GridOf(c.E).Production);
            Assert.AreEqual(0f, GridOf(c.A).Satisfaction, "A 만 남은 망: 생산 없음");
            Assert.AreEqual(12f, GridOf(c.A).Consumption);
            Assert.AreEqual(0, Power.PylonLinks.Count);
            Metric.Log($"송전탑 {(how == "break" ? "파괴(Break)" : "철거(Dismantle)")}로 망 분리: 분리 전 망 2개 (큰 망 생산 10 / 소비 22 / 충족률 {10f / 22f:F6}, 레이더 효율 {radarEfficiencyBefore:F6}) -> 두 번째 송전탑 없음: {afterP2}, 레이더 효율 {c.B.Efficiency} -> 첫 번째 송전탑도 없음: 망 {Power.Grids.Count}개 (E 충족률 {GridOf(c.E).Satisfaction}, A 충족률 {GridOf(c.A).Satisfaction})");
        }

        [Test]
        public void DestroyingTheFirstPylon_LeavesTheOtherSideConnected_AndIsolatesTheBuildingsOfTheDeadOne()
        {
            Chain c = BuildChain();
            c.P1.Break();
            Assert.AreEqual(4, Power.Grids.Count, "{E} / {A} / {P2, B} / {C}");
            Assert.AreSame(GridOf(c.P2), GridOf(c.B), "P2-B 는 그대로 이어져 있다");
            Assert.AreEqual(2, GridOf(c.B).NodeIds.Count);
            Assert.AreEqual(0f, GridOf(c.B).Production);
            Assert.AreEqual(10f, GridOf(c.B).Consumption);
            Assert.AreEqual(0f, GridOf(c.B).Satisfaction);
            Assert.AreNotSame(GridOf(c.E), GridOf(c.A));
            Assert.AreEqual(1, Power.PylonLinks.Count);
            Metric.Log($"첫 번째 송전탑 파괴: 망 {Power.Grids.Count}개 -> E {GridText(GridOf(c.E))}, A {GridText(GridOf(c.A))}, {{P2,B}} {GridText(GridOf(c.B))}, C {GridText(GridOf(c.C))}");
        }

        [Test]
        public void AMeteorImpact_OnAPylon_SplitsTheGrid_ThroughTheImpactResolverAndAFallingMeteor()
        {
            // (1) 충돌 해석기 직접: 피해 반경 3m 로 P2 만 부순다
            Chain c = BuildChain();
            Assert.AreEqual(2, Power.Grids.Count);
            int destroyed = ImpactResolver.Resolve(world.Planet, c.P2.transform.position, 3f, 0f);
            Assert.AreEqual(1, destroyed);
            Assert.IsTrue(c.P2.IsDestroyed);
            Assert.AreEqual(3, Power.Grids.Count, "운석 충돌로 송전탑이 부서지면 망이 갈라진다");
            Assert.AreEqual(0f, GridOf(c.B).Satisfaction);
            Assert.AreEqual(0f, c.B.Efficiency);
            float resolverSatisfaction = GridOf(c.E).Satisfaction;
            Assert.AreEqual(10f / 12f, resolverSatisfaction, 1e-6f);

            // (2) 실제로 떨어지는 소형 운석(피해 반경 8m): P2 위 60m 에서 떨어뜨린다
            world.Dispose();
            world = CreatePowerFixture();
            Chain d = BuildChain();
            Assert.AreEqual(2, Power.Grids.Count);
            Meteor meteor = world.SpawnMeteor(MeteorSize.Small, d.P2.transform.position + d.P2.transform.up * 60f);
            int steps = 0;
            while (meteor.IsAlive && steps < 5000)
            {
                meteor.Advance(0.02f);
                steps++;
            }
            Assert.IsFalse(meteor.IsAlive, "운석이 지표에 닿았다");
            Assert.IsTrue(d.P2.IsDestroyed, "충돌 지점의 송전탑 파괴");
            Assert.IsFalse(d.P1.IsDestroyed, "50m 떨어진 송전탑은 멀쩡");
            Assert.IsFalse(d.B.IsDestroyed);
            Assert.AreEqual(3, Power.Grids.Count);
            PowerGrid left = GridOf(d.E);
            PowerGrid right = GridOf(d.B);
            Assert.AreNotSame(left, right);
            // 운석 충돌은 행성 생명력도 깎으므로 추출기 출력이 줄어 있다 -> 기대값은 지금 출력으로 계산
            Assert.AreEqual(d.E.Production, left.Production, 1e-6f);
            Assert.AreEqual(12f, left.Consumption);
            Assert.AreEqual(Mathf.Min(1f, d.E.Production / 12f), left.Satisfaction, 1e-6f);
            Assert.AreEqual(0f, right.Production);
            Assert.AreEqual(0f, right.Satisfaction);
            Metric.Log($"운석 충돌로 송전탑 파괴: 충돌 해석기(반경 3m) 망 2개 -> 3개 (왼쪽 충족률 {resolverSatisfaction:F6}, 레이더 망 충족률 0); 실제 낙하 소형 운석 {steps}스텝 뒤 충돌 -> 송전탑 P2 파괴, 망 3개: 왼쪽 {GridText(left)}, 레이더 {GridText(right)} (행성 생명력 {world.Planet.Life}/{world.Planet.MaxLife} 로 추출기 출력 {d.E.Production})");
        }

        // ── 전선 + 송전탑 간선 ──────────────────────────────────

        [Test]
        public void WiresAndPylonLinks_MergeIntoOneGrid_AndWiresCanBeAttachedToPylonsWithoutSpecialCases()
        {
            Chain c = BuildChain();
            c.P2.Break();                                  // {E,A,P1} / {B} / {C}
            Assert.AreEqual(3, Power.Grids.Count);

            // 전선 A - B 는 송전탑 간선으로 이어진 {E,A,P1} 와 {B} 를 한 망으로 합친다
            Assert.IsTrue(Power.Connect(c.A, c.B));
            Assert.AreEqual(2, Power.Grids.Count);
            PowerGrid joined = GridOf(c.E);
            Assert.AreSame(joined, GridOf(c.B));
            Assert.AreEqual(4, joined.NodeIds.Count);
            Assert.AreEqual(10f / 22f, joined.Satisfaction, 1e-6f);
            Assert.IsTrue(Power.Disconnect(c.A, c.B));
            Assert.AreEqual(3, Power.Grids.Count, "전선을 끊으면 다시 갈라진다");

            // 송전탑 자체에 전선을 잇는다 (송전탑 P1 - 멀리 있는 C)
            Assert.IsTrue(Power.Connect(c.P1, c.C), "송전탑에도 전선을 잇는다 (예외 처리 없음)");
            PowerGrid withC = GridOf(c.E);
            Assert.AreSame(withC, GridOf(c.C));
            Assert.AreEqual(32f, withC.Production, "10 + 22");
            Assert.AreEqual(12f, withC.Consumption);
            Assert.AreEqual(1f, withC.Satisfaction);
            Assert.AreEqual(2, Power.Grids.Count);

            // 그 상태에서 송전탑을 부수면 전선도 함께 사라지고 C 는 다시 외톨이
            c.P1.Break();
            Assert.AreEqual(0, Power.Links.Count, "송전탑에 붙은 전선은 송전탑과 함께 사라진다");
            Assert.AreNotSame(GridOf(c.E), GridOf(c.C));
            Metric.Log($"전선 + 송전탑 간선: 전선 A-B 로 망 3개 -> 2개 (합친 망 충족률 {joined.Satisfaction:F6}), 전선을 끊으면 3개, 송전탑 P1 - C 전선으로 합친 망 {GridText(withC)}, 송전탑 파괴 뒤 전선 {Power.Links.Count}개 / 망 {Power.Grids.Count}개");
        }

        [Test]
        public void TheWireTool_CanAttachAWireToAPylon_LikeToAnyOtherBuilding()
        {
            // 3차 3단계: 송전탑 - 건물 전선은 일반 전선 규칙이다 (최대 100m, 비용 25m 당 1, 재클릭은 거부 - 끊는 것은 우클릭 철거).
            // 예전에는 송전탑 P2 와 300m 떨어진 추출기 C 를 무료로 잇고 다시 클릭해 끊었다. 300m 는 송전탑끼리만 된다.
            Chain c = BuildChain();
            PlayerController player = world.SpawnPlayer(Vector3.up);
            var build = player.GetComponent<BuildController>();
            Extractor far = world.SpawnExtractor(At(180f), 1, 2);   // 송전탑 P2(100m)에서 80m: 근접 자동 연결 반경(60m) 밖, 전선 한도(100m) 안
            Assert.IsFalse(Power.IsPylonLinked(c.P2, far), "구성: 근접 자동 연결 반경 밖이라 전선이 아니면 이어지지 않는다");
            Assert.AreEqual(4, c.P2.WireCapacity, "송전탑은 전선 4개");
            WireCheck expected = world.Gm.Wiring.Check(c.P2, far, out double length, out int cost);
            Assert.AreEqual(WireCheck.Ok, expected, "구성: 송전탑 - 추출기 80m 안팎은 이을 수 있다");
            Assert.That(length, Is.InRange(70.0, 100.0));
            Assert.AreEqual(Mathf.CeilToInt((float)length / 25f), cost, "비용 = 길이를 25m 마다 올림");

            int walletBefore = world.Gm.Wallet.Amount;
            build.OpenMenu();
            build.SelectTool(BuildTool.Wire);
            build.HandleWireClick(c.P2);   // 첫 번째 건물: 송전탑
            Assert.AreSame(c.P2, build.WireFirst);
            build.HandleWireClick(far);    // 두 번째 건물: 근접 반경 밖의 추출기
            Assert.IsTrue(Power.IsLinked(c.P2, far), "전선 도구로 송전탑과 추출기를 이었다");
            Assert.AreEqual(1, Power.Links.Count);
            Assert.AreEqual(walletBefore - cost, world.Gm.Wallet.Amount, "전선 비용을 냈다");
            Assert.AreSame(GridOf(c.B), GridOf(far), "송전탑 P2 의 망에 추출기가 합쳐졌다");
            Assert.AreEqual(32f, GridOf(far).Production, "10 + 22");
            Assert.AreEqual(1, Power.WireCountOf(c.P2), "송전탑의 연결 수는 전선만 센다 (근접 자동 연결은 세지 않는다)");

            build.HandleWireClick(c.P2);
            build.HandleWireClick(far);    // 다시 클릭하면 거부 (예전에는 끊겼다)
            Assert.IsTrue(Power.IsLinked(c.P2, far), "다시 클릭해도 끊기지 않는다");
            StringAssert.Contains("이미 전선으로 이어져 있습니다", world.Gm.ToastText);
            Assert.AreEqual(walletBefore - cost, world.Gm.Wallet.Amount);
            build.CloseMenu();

            Assert.IsTrue(world.Gm.Wiring.TryRemove(c.P2, far, out int refund), "끊는 것은 철거(우클릭)");
            Assert.AreEqual(cost, refund);
            Assert.AreEqual(walletBefore, world.Gm.Wallet.Amount, "전액 환불");
            Assert.IsFalse(Power.IsLinked(c.P2, far));
            Metric.Log($"전선 도구로 송전탑에 전선 연결/철거: 송전탑 -> 80m 추출기 (길이 {length:F1}m, 비용 {cost}), 합친 망 생산 32, 다시 클릭은 거부, 철거 환불 {refund} (전선 {Power.Links.Count}개)");
        }

        // ── 검증 4: 서로 다른 천체는 연결 안 됨 ─────────────────

        [Test]
        public void BuildingsOnDifferentBodies_AreNeverLinked_EvenWhenTheyAreCloseInWorldSpace()
        {
            // 반지름 80m 인 바위를 행성 지표 바로 위(지표에서 25m)에 두어 두 천체의 건물이 월드 좌표로 25m 에 놓이게 한다
            var go = new GameObject("TestBody");
            go.transform.position = world.Planet.Center + Vector3.forward * (world.Planet.Radius + 25f + 80f);
            var rock = go.AddComponent<TestBody>();
            rock.BodyRadius = 80f;
            world.Track(go);

            Building planetExtractor = world.SpawnExtractor(world.Planet, Vector3.forward, 1, 3);       // 행성 위 (0,0,6000)
            Building rockTurret = world.SpawnBuilding(rock, BuildingKind.Turret, Vector3.back);                              // 바위 아래쪽 점: 행성 지표에서 25m
            Building rockExtractor = world.SpawnExtractor(rock, Quaternion.AngleAxis(20f, Vector3.up) * Vector3.back, 2, 1); // 같은 바위 위 (직선 27.8m)
            Assert.AreEqual(25f, Dist(planetExtractor, rockTurret), 0.05f, "두 천체의 건물이 월드 좌표로 25m");
            Assert.AreNotSame(planetExtractor.Body, rockTurret.Body);

            // (a) 행성 송전탑: 행성 건물에는 연결되고 25m 거리의 바위 건물에는 연결되지 않는다
            Pylon planetPylon = world.SpawnBuilding(world.Planet, BuildingKind.Pylon, Quaternion.AngleAxis(0.2f, Vector3.right) * Vector3.forward) as Pylon;
            Assert.IsTrue(Power.IsPylonLinked(planetPylon, planetExtractor), "같은 천체(행성)의 건물에는 연결: 거리 " + Dist(planetPylon, planetExtractor));
            Assert.IsFalse(Power.IsPylonLinked(planetPylon, rockTurret), "다른 천체(바위) 건물에는 25m 안이어도 연결되지 않는다");
            Assert.IsFalse(Power.IsPylonLinked(planetPylon, rockExtractor));
            Assert.AreEqual(1, Power.PylonLinks.Count);
            Assert.AreNotSame(GridOf(planetPylon), GridOf(rockTurret));

            // (b) 바위 송전탑: 바위 건물에만 연결, 가까운 행성 건물에는 연결되지 않는다
            Pylon rockPylon = world.SpawnBuilding(rock, BuildingKind.Pylon, Quaternion.AngleAxis(10f, Vector3.up) * Vector3.back) as Pylon;
            Assert.IsTrue(Power.IsPylonLinked(rockPylon, rockTurret), "같은 바위 위 포탑에 연결");
            Assert.IsTrue(Power.IsPylonLinked(rockPylon, rockExtractor), "같은 바위 위 추출기에 연결");
            Assert.IsFalse(Power.IsPylonLinked(rockPylon, planetExtractor), "행성 위 건물은 월드 좌표로 가까워도 연결되지 않는다");
            Assert.IsFalse(Power.IsPylonLinked(rockPylon, planetPylon), "송전탑끼리도 천체가 다르면 연결되지 않는다");
            PowerGrid rockGrid = GridOf(rockPylon);
            Assert.AreSame(rockGrid, GridOf(rockExtractor));
            Assert.AreEqual(90f, rockGrid.Production, "바위 망: 추출기 2단 Lv.1");
            Assert.AreEqual(12f, rockGrid.Consumption, "바위 망: 포탑");
            PowerGrid planetGrid = GridOf(planetPylon);
            Assert.AreNotSame(rockGrid, planetGrid);
            Assert.AreEqual(38f, planetGrid.Production, "행성 망: 추출기 Lv3");
            Metric.Log($"서로 다른 천체: 행성 송전탑 - 행성 추출기 연결 / 행성 송전탑 - 25m 거리 바위 포탑 비연결, 바위 송전탑 - 바위 포탑·추출기 연결 / 바위 송전탑 - 행성 건물·송전탑 비연결, 바위 망 {GridText(rockGrid)}, 행성 망 {GridText(planetGrid)}");
        }

        // ── 비용 ────────────────────────────────────────────────

        [Test]
        public void ThePylonCostsMoreThanAnyWire_AndAWireCostsOnePerStartedTwentyFiveMeters_WithinTheLengthLimit()
        {
            // 3차 3단계: 예전에는 전선이 길이 제한도 비용도 없었다 (3000m 떨어진 건물도 무료로 이어졌다). 이제 일반 전선은 100m 까지, 25m 마다 자원 1 (올림).
            BuildingService svc = world.Gm.Buildings;
            WireService wiring = world.Gm.Wiring;
            TestWorld.Fund(world.Gm.Wallet, 500, 500);

            Extractor a = world.SpawnExtractor(At(0f), 1, 1);
            Turret b = world.SpawnTurret(At(90f));
            WireCheck check = wiring.Check(a, b, out double length, out int expectedCost);
            Assert.AreEqual(WireCheck.Ok, check, "구성: 90m 안팎은 이을 수 있다");
            Assert.That(length, Is.InRange(75.0, 100.0), "구성: 75m 초과 100m 이하 = 비용 4");
            Assert.AreEqual(4, expectedCost);
            int before = world.Gm.Wallet.Amount;
            Assert.IsTrue(wiring.TryConnect(a, b, out check), check.ToString());
            int wireCost = before - world.Gm.Wallet.Amount;
            Assert.AreEqual(expectedCost, wireCost, "전선 비용 = 25m 마다 1 (올림)");
            Assert.Greater(wireCost, 0, "더 이상 무료가 아니다");

            // 반경의 50배(3000m) 떨어진 건물은 이을 수 없다 (길이 제한 100m) - 거부하면 지출 0
            Turret farTurret = world.SpawnTurret(At(3000f));
            Assert.Greater(Dist(a, farTurret), 40f * world.Config.pylon.radius, "반경의 40배 넘게 떨어져 있다");
            before = world.Gm.Wallet.Amount;
            Assert.AreEqual(WireCheck.TooLong, wiring.Check(farTurret, a, out _, out _));
            Assert.IsFalse(wiring.TryConnect(farTurret, a, out check));
            Assert.AreEqual(WireCheck.TooLong, check);
            Assert.AreEqual(before, world.Gm.Wallet.Amount, "거부된 전선은 지출 0");

            // 가장 비싼 일반 전선(100m = 4)이든 송전탑끼리 300m 전선(= 12)이든 송전탑 건설 비용보다 싸다
            WireConfig wire = world.Config.wire;
            int longestWire = WireMath.Cost(wire.pylonMaxLength, wire.metersPerCost);
            Assert.AreEqual(12, longestWire);

            // 송전탑: 실제 건설로 지불하는 금액
            Placement p = svc.EvaluateAt(world.SurfacePoint(At(1500f)), Vector3.forward, null, BuildingKind.Pylon);
            Assert.AreEqual(PlaceResult.Ok, p.Result);
            int walletBefore = world.Gm.Wallet.Amount;
            Assert.IsNotNull(svc.Place(BuildingKind.Pylon, p));
            int pylonCost = walletBefore - world.Gm.Wallet.Amount;
            Assert.AreEqual(world.Config.build.pylonCost, pylonCost);
            Assert.AreEqual(70, pylonCost);
            Assert.Greater(pylonCost, longestWire, "송전탑 비용 > 가장 긴 전선 비용");
            Metric.Log($"송전탑 비용 대 전선 비용: 일반 전선 {length:F1}m = 자원 {wireCost} (25m 마다 1, 올림, 최대 100m = 4), 3000m 전선은 거부(지출 0), 송전탑끼리 300m 전선 = {longestWire}, 송전탑 건설 지출 {pylonCost} -> 가장 긴 전선보다 {pylonCost - longestWire} 더 비쌈 (추출기 {world.Config.build.extractorCost} / 포탑 {world.Config.build.turretCost} / 레이더 {world.Config.build.radarCost})");
        }

        [Test]
        public void APylonTakesFourWires_PylonsMayBeWiredThreeHundredMeters_ButAPylonAndABuildingOnlyOneHundred()
        {
            WireService wiring = world.Gm.Wiring;
            TestWorld.Fund(world.Gm.Wallet, 500, 500);
            Vector3 dir1 = At(-1000f);
            Pylon p1 = world.SpawnPylon(dir1);
            Pylon p2 = world.SpawnPylon(At(-1280f));   // 호 길이 280m
            Assert.AreEqual(WireCheck.Ok, wiring.Check(p1, p2, out double length, out int cost), "송전탑끼리 280m 는 된다");
            Assert.That(length, Is.InRange(279.0, 281.0));
            Assert.AreEqual(12, cost, "280m = 자원 12 (25m 마다 올림)");
            Assert.AreEqual(world.Config.wire.pylonMaxLength, wiring.MaxLengthOf(p1, p2), "송전탑끼리는 300m");
            int before = world.Gm.Wallet.Amount;
            Assert.IsTrue(wiring.TryConnect(p1, p2, out WireCheck result), result.ToString());
            Assert.AreEqual(before - 12, world.Gm.Wallet.Amount);
            Assert.IsFalse(Power.IsPylonLinked(p1, p2), "근접 자동 연결 반경(60m) 밖이라 이 전선이 유일한 연결");

            Pylon tooFar = world.SpawnPylon(At(-1700f));   // p2 에서 420m
            Assert.AreEqual(WireCheck.TooLong, wiring.Check(p2, tooFar, out _, out _), "송전탑끼리도 300m 를 넘으면 거부");

            // 송전탑 - 건물은 일반 전선 한도 100m
            Turret farBuilding = world.SpawnTurret(world.Offset(dir1, 130f, Vector3.back));
            Assert.AreEqual(100f, wiring.MaxLengthOf(p1, farBuilding), "송전탑 - 건물은 100m");
            Assert.AreEqual(WireCheck.TooLong, wiring.Check(p1, farBuilding, out _, out _), "송전탑 - 건물 130m 는 거부");

            // 송전탑은 전선 4개: p2 로 하나, 건물 3개로 셋 = 4개. 다섯 번째는 거부 (근접 자동 연결로 이어진 건물은 세지 않는다)
            var turrets = new List<Turret>();
            for (int i = 0; i < 4; i++) turrets.Add(world.SpawnTurret(world.Ring(dir1, 40f, 90f * i)));   // 40m 둘레 = 근접 자동 연결 반경 안
            Power.SyncPylonLinks();
            Assert.AreEqual(4, p1.LinkedBuildingCount, "구성: 둘레 포탑 4개는 근접 자동 연결로 이미 이어져 있다");
            for (int i = 0; i < 3; i++) Assert.IsTrue(wiring.TryConnect(p1, turrets[i], out result), (i + 1) + "번째 포탑: " + result);
            Assert.AreEqual(4, Power.WireCountOf(p1), "전선 4개 (p2 + 포탑 3)");
            before = world.Gm.Wallet.Amount;
            Assert.AreEqual(WireCheck.CapacityA, wiring.Check(p1, turrets[3], out _, out _), "다섯 번째 전선은 거부");
            Assert.IsFalse(wiring.TryConnect(p1, turrets[3], out result));
            Assert.AreEqual(WireCheck.CapacityA, result);
            Assert.AreEqual(before, world.Gm.Wallet.Amount, "거부는 지출 0");
            StringAssert.Contains("송전탑", wiring.Describe(WireCheck.CapacityA, p1, turrets[3], 40.0, 2));
            Metric.Log($"송전탑 전선: 송전탑끼리 {length:F1}m 연결 (비용 {cost}), 420m 는 거부, 송전탑 - 건물 130m 는 거부 (한도 100m), 연결 수 4개까지 (근접 자동 연결 {p1.LinkedBuildingCount}개는 세지 않는다) 다섯 번째는 거부");
        }

        // ── 송전탑은 순수 중계 노드 ─────────────────────────────

        [Test]
        public void APylonProducesAndConsumesNothing_AndAddsNothingToItsGrid()
        {
            Extractor e = world.SpawnExtractor(At(0f), 1, 3);
            Turret t = world.SpawnTurret(At(80f));
            Assert.AreEqual(38f, e.Production, "추출기 Lv3");
            PowerGrid before = GridOf(e);
            Assert.AreEqual(1, before.NodeIds.Count);

            Pylon p = world.SpawnPylon(At(40f));
            Assert.AreEqual(0f, p.Production);
            Assert.AreEqual(0f, p.Consumption);
            Assert.AreEqual(BuildingKind.Pylon, p.Kind);
            Assert.AreEqual("송전탑", p.DisplayName);
            PowerGrid joined = GridOf(e);
            Assert.AreSame(joined, GridOf(t));
            Assert.AreEqual(3, joined.NodeIds.Count);
            Assert.AreEqual(38f, joined.Production, "송전탑은 생산을 더하지 않는다");
            Assert.AreEqual(12f, joined.Consumption, "송전탑은 소비를 더하지 않는다");
            Assert.AreEqual(1f, joined.Satisfaction);

            // 송전탑만 따로 있으면 생산 0 소비 0 인 망 하나 (충족률 1: 소비가 없으면)
            Pylon alone = world.SpawnPylon(At(2000f));
            PowerGrid aloneGrid = GridOf(alone);
            Assert.AreEqual(1, aloneGrid.NodeIds.Count);
            Assert.AreEqual(0f, aloneGrid.Production);
            Assert.AreEqual(0f, aloneGrid.Consumption);
            Assert.AreEqual(1f, aloneGrid.Satisfaction);
            Assert.AreEqual(38f, Power.TotalProduction, "전체 생산 합계도 송전탑을 더하지 않는다");
            Assert.AreEqual(12f, Power.TotalConsumption);
            Metric.Log($"송전탑은 순수 중계 노드: 생산 {p.Production} / 소비 {p.Consumption}, 송전탑을 더한 망 {GridText(joined)} (송전탑 없이 추출기 Lv3 38 + 포탑 12 와 같은 합계), 송전탑 혼자인 망 {GridText(aloneGrid)}");
        }

        // ── 설정으로 바꾼 반경 ──────────────────────────────────

        [Test]
        public void TheRadiusComesFromTheConfig_AndAChangeTakesEffectAfterTheLinksAreMarkedDirty()
        {
            Pylon p = world.SpawnPylon(At(0f));
            Extractor e90 = world.SpawnExtractor(At(90f), 1, 1);
            Extractor e30 = world.SpawnExtractor(At(-30f), 1, 1);
            Assert.IsFalse(Power.IsPylonLinked(p, e90));
            Assert.IsTrue(Power.IsPylonLinked(p, e30));
            Assert.AreEqual(60f, p.Radius);

            world.Config.pylon.radius = 100f;
            Power.MarkLinksDirty();
            Assert.AreEqual(100f, p.Radius);
            Assert.IsTrue(Power.IsPylonLinked(p, e90), "반경 100m: 90m 건물이 연결");
            Assert.IsTrue(Power.IsPylonLinked(p, e30));

            world.Config.pylon.radius = 20f;
            Power.MarkLinksDirty();
            Assert.IsFalse(Power.IsPylonLinked(p, e30), "반경 20m: 30m 건물은 밖");
            Assert.IsFalse(Power.IsPylonLinked(p, e90));

            world.Config.pylon.radius = 0f;
            Power.MarkLinksDirty();
            Assert.AreEqual(0, Power.PylonLinks.Count, "반경 0 이면 연결 없음");
            Metric.Log("송전탑 반경은 설정 값: 60m -> 90m 건물 비연결 / 100m -> 연결 / 20m -> 30m 건물도 비연결 / 0m -> 간선 0개");
        }

        // ── 검증 5: 재계산은 건설/파괴 이벤트 때만 ──────────────

        [Test]
        public void TheLinksAreRecomputedOnlyWhenBuildingsAreBuiltOrDestroyed_NotEveryFrameOrEveryPowerChange()
        {
            Assert.AreEqual(0, Power.PylonRecomputeCount, "아직 아무것도 계산하지 않았다");
            Chain c = BuildChain();
            Assert.AreEqual(0, Power.PylonRecomputeCount, "건물 6개를 연달아 지어도 질의 전에는 계산하지 않는다 (예약만)");
            Assert.IsTrue(Power.PylonLinksDirty);
            Assert.AreEqual(2, Power.Grids.Count);
            Assert.AreEqual(1, Power.PylonRecomputeCount, "첫 질의에서 한 번 (건물 6개를 지은 이벤트들을 모아서)");
            Assert.IsFalse(Power.PylonLinksDirty);
            int baseline = Power.PylonRecomputeCount;

            // 프레임이 지나는 것에 해당하는 질의 600번: 전력망은 다시 풀지만 근접 간선은 다시 계산하지 않는다
            for (int i = 0; i < 600; i++)
            {
                Power.Refresh(true);
                Assert.AreEqual(2, Power.Grids.Count);
                Assert.AreEqual(10f / 22f, c.B.PowerSatisfaction, 1e-6f);
                Assert.AreEqual(4, Power.PylonLinks.Count);
                Assert.IsTrue(Power.IsPylonLinked(c.P1, c.P2));
            }
            Assert.AreEqual(baseline, Power.PylonRecomputeCount, "600번 질의/재풀이에도 재계산 0번");

            // 소비 전력이 바뀌는 알림(레이저가 교전을 시작/끝낼 때)은 구조가 아니다
            for (int i = 0; i < 100; i++) Power.MarkDirty();
            Assert.AreEqual(2, Power.Grids.Count);
            Assert.AreEqual(baseline, Power.PylonRecomputeCount, "MarkDirty 100번(소비 변화 알림)에도 재계산 0번");

            // 전선 잇기/끊기도 근접 간선과 무관하다
            Power.Connect(c.A, c.C);
            Power.Disconnect(c.A, c.C);
            Assert.AreEqual(2, Power.Grids.Count);
            Assert.AreEqual(baseline, Power.PylonRecomputeCount, "전선 연결/해제에는 재계산 0번");

            // 이벤트: 건물 하나가 생김 -> 다음 질의에서 정확히 한 번
            int linksVersion = Power.PylonLinkVersion;
            int events = 0;
            Power.PylonLinksChanged += () => events++;
            Building far = world.SpawnExtractor(At(900f), 1, 1);                       // 반경 밖에 지은 건물: 계산은 하지만 간선 구성은 그대로
            Assert.AreEqual(baseline, Power.PylonRecomputeCount, "예약만 한다");
            Assert.AreEqual(3, Power.Grids.Count);
            Assert.AreEqual(baseline + 1, Power.PylonRecomputeCount, "건물 하나 지음 -> 재계산 1번");
            Assert.AreEqual(0, events, "반경 밖 건물이라 간선 구성은 그대로: 변경 알림 없음");
            Assert.AreEqual(linksVersion, Power.PylonLinkVersion);

            Building near = world.SpawnTurret(At(20f));                            // 반경 안 건물: 간선이 늘어난다
            Building near2 = world.SpawnRadar(At(30f));                            // 같은 질의 전에 하나 더: 여전히 질의당 한 번
            Assert.AreEqual(6, Power.PylonLinks.Count, "E-P1, A-P1, P1-P2, P2-B 에 새 포탑-P1, 새 레이더-P1 이 더해져 6개");
            Assert.AreEqual(baseline + 2, Power.PylonRecomputeCount, "건물 둘을 연달아 지어도 질의 한 번에 재계산 1번");
            Assert.AreEqual(1, events, "간선이 늘었으니 변경 알림 1번");
            Assert.AreEqual(linksVersion + 1, Power.PylonLinkVersion);

            // 건물 파괴/철거: 각각 한 번
            near.Break();
            Assert.AreEqual(5, Power.PylonLinks.Count);
            Assert.AreEqual(baseline + 3, Power.PylonRecomputeCount, "파괴 -> 재계산 1번");
            Assert.AreEqual(2, events);
            near2.Dismantle();
            Assert.AreEqual(4, Power.PylonLinks.Count);
            Assert.AreEqual(baseline + 4, Power.PylonRecomputeCount, "철거 -> 재계산 1번");
            Assert.AreEqual(3, events);
            c.P2.Break();
            Assert.AreEqual(2, Power.PylonLinks.Count);
            Assert.AreEqual(baseline + 5, Power.PylonRecomputeCount, "송전탑 파괴 -> 재계산 1번");
            Assert.AreEqual(4, events);

            // 제자리 업그레이드는 생산만 바꾼다. 같은 객체/점유 반경이므로 근접 간선 재계산/변경 알림은 없다.
            TestWorld.Fund(world.Gm.Wallet, 50000, 50000);
            int versionBeforeUpgrade = Power.PylonLinkVersion;
            Assert.IsTrue(world.Gm.Buildings.TryUpgrade(c.E, out _));
            Assert.IsFalse(c.E.IsDestroyed);
            Assert.AreEqual(2, c.E.Level);
            Assert.AreEqual(22f, GridOf(c.E).Production, "새 레벨의 시험 공급량이 전력망에는 즉시 반영된다");
            Assert.AreEqual(2, Power.PylonLinks.Count);
            Assert.AreEqual(baseline + 5, Power.PylonRecomputeCount, "제자리 업그레이드는 근접 간선을 다시 계산하지 않는다");
            Assert.AreEqual(versionBeforeUpgrade, Power.PylonLinkVersion);
            Assert.AreEqual(4, events);
            Assert.IsNotNull(far);
            Metric.Log($"간선 재계산 횟수: 건물 6개 건설 뒤 첫 질의 {baseline}번(모아서 1번) -> 질의/재풀이 600번 · 소비 변화 알림 100번 · 전선 연결/해제 뒤에도 {baseline}번 그대로 -> 반경 밖 건물 건설 {baseline + 1}번(간선 구성 그대로라 변경 알림 0) -> 건물 둘 연달아 건설 {baseline + 2}번 -> 파괴 {baseline + 3}번 -> 철거 {baseline + 4}번 -> 송전탑 파괴 {baseline + 5}번 -> 제자리 업그레이드 뒤에도 {Power.PylonRecomputeCount}번, 변경 알림 {events}번");
        }

        [UnityTest]
        public IEnumerator InTheRealUpdateLoop_TheLinksAreRecomputedOnlyOnTheBuildAndDestroyEvents()
        {
            world.LimitFrameRate(60);
            Chain c = BuildChain();
            yield return null;                      // 첫 프레임: 표시(PylonLinkView.Update)가 예약된 재계산을 한 번 한다
            int baseline = Power.PylonRecomputeCount;
            Assert.AreEqual(1, baseline, "건물 6개를 지은 이벤트 -> 재계산 1번");
            Assert.AreEqual(4, world.Gm.PylonLinks.ActiveCount, "연결선 4개가 그려졌다");
            int rebuilds = world.Gm.PylonLinks.RebuildCount;

            for (int i = 0; i < 40; i++) yield return null;  // 실제 프레임 40개 (행성 자전 포함): 계산은 더 일어나지 않는다
            Assert.AreEqual(baseline, Power.PylonRecomputeCount, "프레임이 지나도 재계산 없음");
            Assert.AreEqual(rebuilds, world.Gm.PylonLinks.RebuildCount, "연결선도 다시 놓지 않는다");
            Assert.AreEqual(4, Power.PylonLinks.Count);

            c.P2.Break();
            yield return null;
            Assert.AreEqual(baseline + 1, Power.PylonRecomputeCount, "송전탑 파괴 -> 다음 프레임에 재계산 1번");
            Assert.AreEqual(2, world.Gm.PylonLinks.ActiveCount);
            Assert.AreEqual(rebuilds + 1, world.Gm.PylonLinks.RebuildCount);

            for (int i = 0; i < 20; i++) yield return null;
            Assert.AreEqual(baseline + 1, Power.PylonRecomputeCount);
            Metric.Log($"실제 Update 루프: 건물 6개 건설 뒤 재계산 {baseline}번, 프레임 40개 후에도 {baseline}번 (연결선 다시 놓기 {rebuilds}번 그대로), 송전탑 파괴 후 {baseline + 1}번 (연결선 4 -> {world.Gm.PylonLinks.ActiveCount}개), 프레임 20개 더 흘러도 {Power.PylonRecomputeCount}번");
        }

        // ── 부하: 건물 200개 x 송전탑 20개 ─────────────────────

        [Test]
        public void Recomputing_200Buildings_And_20Pylons_TakesAFewMillisecondsAtMost_AndMatchesAnIndependentCount()
        {
            var rng = new System.Random(4242);
            var all = new List<Building>();
            Vector3 forward = Vector3.forward;
            for (int i = 0; i < 220; i++)
            {
                Vector3 dir = world.Offset(world.Offset(Origin, (float)rng.NextDouble() * 400f, Vector3.right), (float)rng.NextDouble() * 400f, forward);
                all.Add(i < 20 ? (Building)world.SpawnPylon(dir) : world.SpawnExtractor(dir, 1 + i % 3, 1 + i % 3));
            }
            Assert.AreEqual(220, Building.All.Count);

            double Ms(long ticks) => ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            double firstMs;
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                Power.SyncPylonLinks();
                firstMs = Ms(System.Diagnostics.Stopwatch.GetTimestamp() - t0);
            }
            int edges = Power.PylonLinks.Count;

            // 독립 계산: 모든 쌍을 직접 본다
            double r2 = (double)world.Config.pylon.radius * world.Config.pylon.radius;
            int expected = 0;
            for (int i = 0; i < all.Count; i++)
            {
                for (int j = i + 1; j < all.Count; j++)
                {
                    if (all[i].Kind != BuildingKind.Pylon && all[j].Kind != BuildingKind.Pylon) continue;
                    Vector3 a = all[i].transform.position, b = all[j].transform.position;
                    double dx = (double)a.x - b.x, dy = (double)a.y - b.y, dz = (double)a.z - b.z;
                    if (dx * dx + dy * dy + dz * dz <= r2) expected++;
                }
            }
            Assert.AreEqual(expected, edges, "근접 간선 수 = 모든 쌍을 직접 센 값");
            Assert.Greater(edges, 100, "송전탑 20개가 건물을 충분히 연결한다 (검증이 빈 껍데기가 아니다)");

            const int reps = 100;
            double total = 0.0, worst = 0.0;
            int recomputesBefore = Power.PylonRecomputeCount;
            for (int r = 0; r < reps; r++)
            {
                Power.MarkLinksDirty();
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                Power.SyncPylonLinks();
                double ms = Ms(System.Diagnostics.Stopwatch.GetTimestamp() - t0);
                total += ms;
                if (ms > worst) worst = ms;
            }
            Assert.AreEqual(recomputesBefore + reps, Power.PylonRecomputeCount, "이벤트 한 번에 재계산 한 번");
            Assert.AreEqual(edges, Power.PylonLinks.Count, "다시 계산해도 같은 결과");

            // 전력망 전체 풀이(전선 + 근접 간선 -> 연결 요소)
            double solveTotal = 0.0;
            for (int r = 0; r < reps; r++)
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                Power.Refresh(true);
                solveTotal += Ms(System.Diagnostics.Stopwatch.GetTimestamp() - t0);
            }
            double avg = total / reps;
            Assert.Less(avg, 5.0, "건설/파괴 이벤트마다 한 번 하는 계산이라 수 ms 안이면 충분하다");
            Metric.Log($"송전탑 간선 재계산 부하(실제 시설 건물 200개 x 송전탑 20개, 400m x 400m): 간선 {edges}개 (독립 계산 {expected}개), 첫 계산 {firstMs:F4}ms, 이벤트마다 재계산 {reps}회 평균 {avg:F4}ms / 최악 {worst:F4}ms, 전력망 전체 풀이(Refresh) {reps}회 평균 {solveTotal / reps:F4}ms, 전력망 {Power.Grids.Count}개");
        }
    }
}
