using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 송전탑 근접 간선의 순수 계산 (2차 6단계, EditMode): 반경 안/밖 경계 ±1m · 건물-건물은 간선 없음 · 송전탑-송전탑 · 체인으로 먼 두 건물이 한 망 ·
    /// 서로 다른 천체는 연결 안 됨 · 전선 간선과 함께 PowerGraph 에서 풀기(망 분리 전후의 생산/소비/충족률) · 독립 구현과의 교차 검증 · 부하(건물 200 x 송전탑 20) · 설정 기본값.
    /// 좌표는 실제 게임처럼 행성 지표(y = 6000m 부근)에 둔다.
    /// </summary>
    public class PylonLinkMathTests
    {
        const float R = 60f;
        const int Planet = 1, Rock = 2;
        const float Surface = 6000f;

        static PylonNode Bld(int id, float x, float z, int body = Planet, float y = Surface) => new PylonNode(id, new Vector3(x, y, z), body, false);

        static PylonNode Pyl(int id, float x, float z, int body = Planet, float y = Surface) => new PylonNode(id, new Vector3(x, y, z), body, true);

        static List<PylonEdge> Edges(IReadOnlyList<PylonNode> nodes, float radius = R)
        {
            var edges = new List<PylonEdge>();
            PylonLinkMath.Compute(nodes, radius, edges);
            return edges;
        }

        /// <summary>간선을 '작은id-큰id' 문자열 집합으로</summary>
        static HashSet<string> Ids(IReadOnlyList<PylonNode> nodes, IEnumerable<PylonEdge> edges)
        {
            var set = new HashSet<string>();
            foreach (PylonEdge e in edges)
            {
                int a = nodes[e.A].Id, b = nodes[e.B].Id;
                set.Add(System.Math.Min(a, b) + "-" + System.Math.Max(a, b));
            }
            return set;
        }

        /// <summary>PowerNetwork.Refresh 와 같은 방식: 노드를 채우고 전선 간선 + 송전탑 간선을 이어 푼다</summary>
        static List<PowerGrid> SolveGrids(IReadOnlyList<PylonNode> nodes, IReadOnlyDictionary<int, (float prod, float cons)> power, IEnumerable<(int, int)> wires, float radius = R)
        {
            var graph = new PowerGraph();
            foreach (PylonNode n in nodes)
            {
                (float prod, float cons) = power.TryGetValue(n.Id, out var pc) ? pc : (0f, 0f);
                graph.SetNode(n.Id, prod, cons);
            }
            foreach ((int a, int b) in wires) graph.Connect(a, b);
            PylonLinkMath.ConnectInto(graph, nodes, Edges(nodes, radius));
            return graph.Solve();
        }

        // ── 검증 1: 반경 안/밖 (경계 안팎 ±1m) ─────────────────

        [Test]
        public void ABuildingInsideTheRadius_IsLinked_AndOutsideItIsNot_PlusMinusOneMeter()
        {
            var lines = new List<string>();
            // 방향 세 가지(축 / 대각 / 위로 올린 3D)에서 반경 60m 의 59 · 59.999 · 60(경계 포함) · 60.001 · 61m
            foreach (float d in new[] { 59f, 59.999f, 60f, 60.001f, 61f })
            {
                bool expected = d <= R;
                var axis = new List<PylonNode> { Pyl(1, 0f, 0f), Bld(2, d, 0f) };
                var diagonal = new List<PylonNode> { Pyl(1, 0f, 0f), Bld(2, d / Mathf.Sqrt(2f), d / Mathf.Sqrt(2f)) };
                var lifted = new List<PylonNode> { Pyl(1, 0f, 0f), Bld(2, d * 0.6f, 0f, Planet, Surface + d * 0.8f) }; // 3-4-5: 거리 d
                Assert.AreEqual(expected ? 1 : 0, Edges(axis).Count, "축 방향 " + d + "m");
                if (d != R) // 정확히 60m 인 경계는 축 방향에서만 본다 (대각/3D 는 float 성분 반올림이 경계값을 흔든다)
                {
                    Assert.AreEqual(expected ? 1 : 0, Edges(diagonal).Count, "대각 방향 " + d + "m");
                    Assert.AreEqual(expected ? 1 : 0, Edges(lifted).Count, "위로 올린 방향 " + d + "m");
                }
                lines.Add($"{d}m {(expected ? "연결" : "비연결")}");
            }
            // 경계 ±1m 를 건물이 아니라 송전탑 쪽을 움직여서도 확인 (송전탑은 어느 쪽 인덱스든 같다)
            var swapped = new List<PylonNode> { Bld(2, 59f, 0f), Pyl(1, 0f, 0f) };
            Assert.AreEqual(1, Edges(swapped).Count, "송전탑이 목록 뒤쪽이어도 같다");
            Assert.AreEqual(0, Edges(new List<PylonNode> { Bld(2, 61f, 0f), Pyl(1, 0f, 0f) }).Count);
            Metric.Log($"송전탑 연결 반경 {R}m 경계(축 방향 · 대각 · 3D 방향 모두 같음, 정확히 60m 는 축 방향만): " + string.Join(" / ", lines));
        }

        [Test]
        public void TheBoundary_UsesTheWorldDistance_NotTheCoordinatesOfEitherEnd()
        {
            // 행성 지표 부근(수천 m 좌표)에서도 거리 판정은 정확하다: 같은 상대 배치를 원점 근처와 6000m 에서 놓았을 때 결과가 같다
            foreach (float baseY in new[] { 0f, 6000f, -6000f })
            {
                var inside = new List<PylonNode> { Pyl(1, 100f, 100f, Planet, baseY), Bld(2, 159f, 100f, Planet, baseY) };
                var outside = new List<PylonNode> { Pyl(1, 100f, 100f, Planet, baseY), Bld(2, 161f, 100f, Planet, baseY) };
                Assert.AreEqual(1, Edges(inside).Count, "y=" + baseY + " 59m");
                Assert.AreEqual(0, Edges(outside).Count, "y=" + baseY + " 61m");
            }
        }

        [Test]
        public void TwoBuildingsWithoutAPylon_AreNeverLinked_HoweverClose()
        {
            var nodes = new List<PylonNode> { Bld(1, 0f, 0f), Bld(2, 1f, 0f), Bld(3, 0.5f, 0.5f) };
            Assert.AreEqual(0, Edges(nodes).Count, "송전탑이 없으면 가까워도 간선이 없다 (전선으로만 잇는다)");
            Assert.AreEqual(0, Edges(new List<PylonNode>()).Count);
            Assert.AreEqual(0, Edges(new List<PylonNode> { Pyl(1, 0f, 0f) }).Count, "송전탑 하나뿐");
            Metric.Log("송전탑 없이는 간선 0개: 1m 안에 모여 있는 건물 3개 -> 간선 0, 빈 목록 -> 0, 송전탑 하나뿐 -> 0");
        }

        // ── 검증 2: 송전탑-송전탑, 체인 ─────────────────────────

        [Test]
        public void TwoPylons_AreLinkedWithinTheRadius_AndNotOutside_PlusMinusOneMeter()
        {
            Assert.AreEqual(1, Edges(new List<PylonNode> { Pyl(1, 0f, 0f), Pyl(2, 59f, 0f) }).Count);
            Assert.AreEqual(1, Edges(new List<PylonNode> { Pyl(1, 0f, 0f), Pyl(2, 60f, 0f) }).Count, "경계 포함");
            Assert.AreEqual(0, Edges(new List<PylonNode> { Pyl(1, 0f, 0f), Pyl(2, 61f, 0f) }).Count);
            // 송전탑 쌍은 한 번만 센다 (양쪽에서 세어 2개가 되지 않는다)
            var three = new List<PylonNode> { Pyl(1, 0f, 0f), Pyl(2, 30f, 0f), Pyl(3, 0f, 30f) };
            List<PylonEdge> edges = Edges(three);
            Assert.AreEqual(3, edges.Count, "송전탑 셋이 서로 반경 안: 쌍 3개");
            Assert.AreEqual(3, Ids(three, edges).Count, "중복 없음");
            Metric.Log("송전탑-송전탑 연결: 59m 연결 / 60m 연결(경계 포함) / 61m 비연결, 서로 반경 안인 송전탑 3개 -> 간선 3개(쌍마다 한 번)");
        }

        [Test]
        public void AChainOfPylons_JoinsTwoBuildingsFarBeyondTheRadius_IntoOneGrid()
        {
            // 생산 건물 E(0m) - 송전탑 P1(55m) - 송전탑 P2(110m) - 소비 건물 T(165m): 이웃 사이는 55m(반경 안), E 와 T 는 165m(반경의 2.75배)
            var nodes = new List<PylonNode> { Bld(1, 0f, 0f), Pyl(2, 55f, 0f), Pyl(3, 110f, 0f), Bld(4, 165f, 0f) };
            List<PylonEdge> edges = Edges(nodes);
            HashSet<string> ids = Ids(nodes, edges);
            CollectionAssert.AreEquivalent(new[] { "1-2", "2-3", "3-4" }, ids, "체인의 이웃끼리만 간선");
            Assert.IsFalse(ids.Contains("1-4"), "먼 두 건물은 직접 이어지지 않는다");

            var power = new Dictionary<int, (float, float)> { { 1, (90f, 0f) }, { 4, (0f, 36f) } };
            List<PowerGrid> grids = SolveGrids(nodes, power, new (int, int)[0]);
            Assert.AreEqual(1, grids.Count, "체인으로 한 망");
            Assert.AreEqual(90f, grids[0].Production);
            Assert.AreEqual(36f, grids[0].Consumption);
            Assert.AreEqual(1f, grids[0].Satisfaction);
            Metric.Log($"송전탑 체인: 건물(0m) - 송전탑(55m) - 송전탑(110m) - 건물(165m) -> 간선 {ids.Count}개 ({string.Join(", ", ids.OrderBy(s => s))}), 전력망 {grids.Count}개 (생산 {grids[0].Production} / 소비 {grids[0].Consumption} / 충족률 {grids[0].Satisfaction})");
        }

        [Test]
        public void ARangeOfPylons_ButOneGapBeyondTheRadius_SplitsTheChain()
        {
            // 두 번째 간격만 61m 로 벌리면 체인이 끊긴다 (경계 안쪽 59m 는 이어진다)
            foreach (float gap in new[] { 59f, 60f, 61f })
            {
                var nodes = new List<PylonNode> { Bld(1, 0f, 0f), Pyl(2, 50f, 0f), Pyl(3, 50f + gap, 0f), Bld(4, 50f + gap + 50f, 0f) };
                int grids = SolveGrids(nodes, new Dictionary<int, (float, float)>(), new (int, int)[0]).Count;
                Assert.AreEqual(gap <= R ? 1 : 2, grids, "송전탑 사이 간격 " + gap + "m");
            }
        }

        // ── 검증 3: 서로 다른 천체는 연결 안 됨 ─────────────────

        [Test]
        public void DifferentBodies_AreNeverLinked_EvenAtTheSamePosition_AndNoBodyIsNeverLinked()
        {
            var nodes = new List<PylonNode>
            {
                Pyl(1, 0f, 0f, Planet),
                Bld(2, 0f, 0f, Rock),      // 같은 위치지만 다른 천체
                Bld(3, 5f, 0f, Rock),
                Bld(4, 5f, 0f, Planet),    // 같은 천체
            };
            Assert.AreEqual("1-4", string.Join(",", Ids(nodes, Edges(nodes))), "행성 송전탑은 행성 건물에만");

            // 소행성 위 송전탑은 행성 위 건물과 이어지지 않고 소행성 위 건물에만 이어진다
            var rockPylon = new List<PylonNode> { Pyl(1, 0f, 0f, Rock), Bld(2, 0f, 0f, Planet), Bld(3, 10f, 0f, Rock), Pyl(4, 10f, 0f, Planet) };
            CollectionAssert.AreEquivalent(new[] { "1-3", "2-4" }, Ids(rockPylon, Edges(rockPylon)),
                "같은 천체끼리만: 소행성 송전탑 1 - 소행성 건물 3, 행성 송전탑 4 - 행성 건물 2 (소행성 송전탑 1 은 같은 위치의 행성 건물 2 에도, 행성 송전탑 4 는 같은 위치의 소행성 건물 3 에도 이어지지 않는다)");

            // 송전탑끼리도 천체가 다르면 안 이어진다
            Assert.AreEqual(0, Edges(new List<PylonNode> { Pyl(1, 0f, 0f, Planet), Pyl(2, 1f, 0f, Rock) }).Count);

            // 천체가 없는 노드(0)는 어느 쪽에서도 연결되지 않는다 (둘 다 0 이어도)
            Assert.AreEqual(0, Edges(new List<PylonNode> { Pyl(1, 0f, 0f, 0), Bld(2, 1f, 0f, 0) }).Count);
            Assert.AreEqual(0, Edges(new List<PylonNode> { Pyl(1, 0f, 0f, Planet), Bld(2, 1f, 0f, 0) }).Count);
            Metric.Log("천체가 다르면 연결 안 됨: 같은 위치(거리 0m)의 행성 송전탑 - 소행성 건물 간선 0, 소행성 송전탑 - 행성 건물 간선 0, 서로 다른 천체의 송전탑끼리 0, 천체 없음 0");
        }

        // ── 간선 목록의 성질 ────────────────────────────────────

        [Test]
        public void EveryPairIsCountedOnce_TheEdgesAreSorted_AndTheOrderIsDeterministic()
        {
            // 송전탑 3개와 건물 4개가 모두 반경 안: 송전탑-건물 12쌍 + 송전탑-송전탑 3쌍
            var nodes = new List<PylonNode>();
            int id = 1;
            for (int i = 0; i < 3; i++) nodes.Add(Pyl(id++, i * 5f, 0f));
            for (int i = 0; i < 4; i++) nodes.Add(Bld(id++, i * 5f, 10f));
            List<PylonEdge> a = Edges(nodes);
            List<PylonEdge> b = Edges(nodes);
            Assert.AreEqual(15, a.Count);
            Assert.AreEqual(15, Ids(nodes, a).Count, "쌍마다 한 번");
            foreach (PylonEdge e in a) Assert.Less(e.A, e.B, "항상 A < B");
            CollectionAssert.AreEqual(a.Select(e => (e.A, e.B)), b.Select(e => (e.A, e.B)), "같은 입력은 같은 순서");

            // 건물 쪽 인덱스가 더 작아도 같은 쌍을 한 번만 낸다
            var reversed = nodes.AsEnumerable().Reverse().ToList();
            Assert.AreEqual(15, Edges(reversed).Count);
            Assert.IsTrue(Ids(reversed, Edges(reversed)).SetEquals(Ids(nodes, a)), "목록 순서가 달라도 같은 쌍");
        }

        [Test]
        public void ARadiusOfZeroOrLess_GivesNoEdges_AndTheEdgesListIsClearedEachCall()
        {
            var nodes = new List<PylonNode> { Pyl(1, 0f, 0f), Bld(2, 0f, 0f) };
            Assert.AreEqual(0, Edges(nodes, 0f).Count, "반경 0 이면 같은 위치여도 연결 없음");
            Assert.AreEqual(0, Edges(nodes, -5f).Count);
            Assert.AreEqual(0, Edges(nodes, float.NaN).Count);
            Assert.AreEqual(1, Edges(nodes, 0.001f).Count);

            var edges = new List<PylonEdge> { new PylonEdge(7, 9), new PylonEdge(8, 9) };
            Assert.AreEqual(0, PylonLinkMath.Compute(nodes, 0f, edges));
            Assert.AreEqual(0, edges.Count, "넘겨받은 목록은 먼저 비운다");
            Assert.AreEqual(1, PylonLinkMath.Compute(nodes, R, edges));
            Assert.AreEqual(1, edges.Count);
            Assert.AreEqual(0, PylonLinkMath.Compute(null, R, edges));
            Assert.AreEqual(new PylonEdge(2, 5).A, new PylonEdge(5, 2).A, "생성 때 작은 쪽이 A");
            Assert.AreEqual(new PylonEdge(2, 5).B, new PylonEdge(5, 2).B);
        }

        [Test]
        public void MatchesAnIndependentBruteForce_OnRandomScenes()
        {
            // 독립 구현: 모든 쌍을 직접 보며 Vector3.Distance(float) 가 아닌 double 성분 제곱합으로 판정
            var rng = new System.Random(20240131);
            int totalEdges = 0, scenes = 0;
            foreach (float radius in new[] { 10f, 30f, 60f, 120f })
            {
                for (int s = 0; s < 5; s++)
                {
                    var nodes = new List<PylonNode>();
                    for (int i = 0; i < 300; i++)
                    {
                        int body = rng.Next(0, 4) == 0 ? (rng.Next(0, 2) == 0 ? Rock : 0) : Planet; // 대부분 행성, 일부 소행성, 일부 천체 없음
                        nodes.Add(new PylonNode(1000 + i, new Vector3((float)rng.NextDouble() * 200f, Surface + (float)rng.NextDouble() * 6f, (float)rng.NextDouble() * 200f), body, rng.Next(0, 12) == 0));
                    }
                    var expected = new HashSet<string>();
                    for (int i = 0; i < nodes.Count; i++)
                    {
                        for (int j = i + 1; j < nodes.Count; j++)
                        {
                            if (!nodes[i].IsPylon && !nodes[j].IsPylon) continue;
                            if (nodes[i].BodyId == 0 || nodes[i].BodyId != nodes[j].BodyId) continue;
                            double dx = (double)nodes[i].Position.x - nodes[j].Position.x;
                            double dy = (double)nodes[i].Position.y - nodes[j].Position.y;
                            double dz = (double)nodes[i].Position.z - nodes[j].Position.z;
                            if (dx * dx + dy * dy + dz * dz <= (double)radius * radius) expected.Add(nodes[i].Id + "-" + nodes[j].Id);
                        }
                    }
                    List<PylonEdge> edges = Edges(nodes, radius);
                    Assert.IsTrue(Ids(nodes, edges).SetEquals(expected), $"반경 {radius}m 장면 {s}: 간선 {edges.Count}개 vs 독립 구현 {expected.Count}개");
                    Assert.AreEqual(expected.Count, edges.Count, "중복 없음");
                    totalEdges += edges.Count;
                    scenes++;
                }
            }
            Assert.Greater(totalEdges, 1000, "장면이 간선을 충분히 만든다 (검증이 빈 껍데기가 아니다)");
            Metric.Log($"독립 구현과 교차 검증: 무작위 장면 {scenes}개(노드 300개 x 반경 10/30/60/120m), 간선 합계 {totalEdges}개가 모든 쌍을 직접 본 결과와 완전히 일치");
        }

        // ── 검증 4: PowerGraph 통합 (전선 + 송전탑 간선, 망 분리) ──

        [Test]
        public void PylonEdgesAndWiresAreSolvedTogether_AndRemovingAPylonSplitsTheGridWithPerGridNumbers()
        {
            // E(생산 10) - A(소비 12) - P1 - P2 - B(소비 10), 멀리 떨어진 C(생산 22)
            // 위치(m): E 0, A 10, P1 50, P2 100, B 150, C 400. 반경 60: E-P1 50, A-P1 40, P1-P2 50, P2-B 50 만 이어진다
            var nodes = new List<PylonNode> { Bld(1, 0f, 0f), Bld(2, 10f, 0f), Pyl(3, 50f, 0f), Pyl(4, 100f, 0f), Bld(5, 150f, 0f), Bld(6, 400f, 0f) };
            var power = new Dictionary<int, (float, float)> { { 1, (10f, 0f) }, { 2, (0f, 12f) }, { 5, (0f, 10f) }, { 6, (22f, 0f) } };

            List<PowerGrid> before = SolveGrids(nodes, power, new (int, int)[0]);
            Assert.AreEqual(2, before.Count);
            PowerGrid main = before.First(g => g.NodeIds.Contains(1));
            PowerGrid loner = before.First(g => g.NodeIds.Contains(6));
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 5 }, main.NodeIds);
            Assert.AreEqual(10f, main.Production);
            Assert.AreEqual(22f, main.Consumption);
            Assert.AreEqual(10f / 22f, main.Satisfaction, 1e-6f);
            Assert.AreEqual(22f, loner.Production);

            // P2 가 사라진 목록: 망이 {E,A,P1} / {B} / {C} 로 갈라진다
            var withoutP2 = nodes.Where(n => n.Id != 4).ToList();
            List<PowerGrid> afterP2 = SolveGrids(withoutP2, power, new (int, int)[0]);
            Assert.AreEqual(3, afterP2.Count);
            PowerGrid left = afterP2.First(g => g.NodeIds.Contains(1));
            PowerGrid right = afterP2.First(g => g.NodeIds.Contains(5));
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, left.NodeIds);
            Assert.AreEqual(10f, left.Production);
            Assert.AreEqual(12f, left.Consumption);
            Assert.AreEqual(10f / 12f, left.Satisfaction, 1e-6f);
            CollectionAssert.AreEqual(new[] { 5 }, right.NodeIds);
            Assert.AreEqual(0f, right.Production);
            Assert.AreEqual(10f, right.Consumption);
            Assert.AreEqual(0f, right.Satisfaction);

            // P1 이 사라진 목록: {E} / {A} / {P2,B} / {C}
            var withoutP1 = nodes.Where(n => n.Id != 3).ToList();
            List<PowerGrid> afterP1 = SolveGrids(withoutP1, power, new (int, int)[0]);
            Assert.AreEqual(4, afterP1.Count);
            Assert.AreEqual(1f, afterP1.First(g => g.NodeIds.Contains(1)).Satisfaction, "E 만 남은 망: 소비 없음 -> 1");
            Assert.AreEqual(0f, afterP1.First(g => g.NodeIds.Contains(2)).Satisfaction, "A 만 남은 망: 생산 0 소비 12 -> 0");

            // 전선 하나(A - B)가 갈라진 두 망을 다시 합친다. 전선은 송전탑 간선과 같은 그래프에서 풀린다
            List<PowerGrid> rewired = SolveGrids(withoutP2, power, new[] { (2, 5) });
            Assert.AreEqual(2, rewired.Count);
            PowerGrid joined = rewired.First(g => g.NodeIds.Contains(1));
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 5 }, joined.NodeIds);
            Assert.AreEqual(10f / 22f, joined.Satisfaction, 1e-6f);

            Metric.Log($"PowerGraph 통합(전선 간선 + 송전탑 간선): 송전탑 2개로 이은 망 생산 {main.Production} / 소비 {main.Consumption} / 충족률 {main.Satisfaction} + 외톨이 망 생산 {loner.Production} (망 {before.Count}개) "
                + $"-> 송전탑 P2 없음: 망 {afterP2.Count}개, 왼쪽 생산 {left.Production} / 소비 {left.Consumption} / 충족률 {left.Satisfaction}, 오른쪽 생산 {right.Production} / 소비 {right.Consumption} / 충족률 {right.Satisfaction} "
                + $"-> 송전탑 P1 없음: 망 {afterP1.Count}개 -> 전선 하나로 다시 합침: 망 {rewired.Count}개, 합친 망 충족률 {joined.Satisfaction}");
        }

        // ── 부하 ────────────────────────────────────────────────

        [Test]
        public void Recomputing_200Buildings_And_20Pylons_IsCheap()
        {
            // 건물 200개 + 송전탑 20개를 600m x 600m 안에 무작위로 (반경 60m)
            var rng = new System.Random(77);
            var nodes = new List<PylonNode>();
            for (int i = 0; i < 220; i++)
            {
                nodes.Add(new PylonNode(i + 1, new Vector3((float)rng.NextDouble() * 600f, Surface, (float)rng.NextDouble() * 600f), Planet, i < 20));
            }
            var edges = new List<PylonEdge>();
            PylonLinkMath.Compute(nodes, R, edges); // 예열 (JIT)

            const int reps = 200;
            double worst = 0.0;
            var total = Stopwatch.StartNew();
            for (int r = 0; r < reps; r++)
            {
                long t0 = Stopwatch.GetTimestamp();
                PylonLinkMath.Compute(nodes, R, edges);
                double ms = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
                if (ms > worst) worst = ms;
            }
            total.Stop();
            double avg = total.Elapsed.TotalMilliseconds / reps;

            // 결과가 맞는지도 함께 (빠르지만 틀린 계산이 아니다)
            int expected = 0;
            for (int i = 0; i < nodes.Count; i++)
            {
                for (int j = i + 1; j < nodes.Count; j++)
                {
                    if (!nodes[i].IsPylon && !nodes[j].IsPylon) continue;
                    double dx = (double)nodes[i].Position.x - nodes[j].Position.x, dz = (double)nodes[i].Position.z - nodes[j].Position.z;
                    if (dx * dx + dz * dz <= (double)R * R) expected++;
                }
            }
            Assert.AreEqual(expected, edges.Count, "독립 계산과 같은 간선 수");
            Assert.Less(avg, 5.0, "건설/파괴 이벤트마다 한 번 하는 계산이라 수 ms 안이면 충분하다");
            Metric.Log($"송전탑 간선 재계산 부하(순수 계산, EditMode): 건물 200개 x 송전탑 20개 = 노드 220개, 간선 {edges.Count}개, {reps}회 평균 {avg:F4}ms / 최악 {worst:F4}ms (이벤트 때만 계산하고 프레임마다 하지 않는다)");
        }

        // ── 설정 기본값 / 열거 번호 ─────────────────────────────

        [Test]
        public void TheDefaults_AreTheDocumentedValues_AndThePylonCostsMoreThanTheLongestWire()
        {
            var pylon = new PylonConfig();
            var build = new BuildConfig();
            var turret = new TurretConfig();
            var fx = new FxConfig();
            var wire = new WireConfig();

            Assert.AreEqual(60f, pylon.radius, "송전탑 연결 반경 60m");
            Assert.AreEqual(2f * build.buildRange, pylon.radius, "반경 = 플레이어 건설 가능 거리(30m)의 2배");
            Assert.AreEqual(300f, turret.range, "방어 사거리는 3차 4단계에서 확장");
            Assert.Less(pylon.radius, turret.range, "송전탑 자동연결 반경60m는 전투사거리300m와 독립");
            float widestPair = build.footprint.RadiusOf(BuildingKind.ExtractorTier3) * 2f + build.footprint.gap;   // 에셋 연결 3단계: 건물 최소 간격 8m -> 가장 큰 건물(추출기 Lv5) 둘이 맞닿은 중심 거리
            Assert.Greater(pylon.radius, widestPair, "가장 큰 건물 둘이 점유를 맞대고 있어도(" + widestPair + "m) 송전탑 연결 반경이 더 넓다");
            Assert.Less(pylon.linkWidth, fx.wireWidth, "연결선은 전선(0.12)보다 가늘다");

            Assert.AreEqual(760, build.pylonCost);
            Assert.Greater(build.pylonCost, build.extractorCost, "추출기(60)보다 비싸다");
            Assert.Less(build.pylonCost, build.turretCost, "포탑(80)보다 싸다");
            // 3차 3단계: 전선에 비용이 생겼다 (25m 당 1, 올림). 그래도 가장 긴 전선(송전탑끼리 300m = 12)보다 송전탑이 훨씬 비싸다 (PlayMode 에서 실제 지출로 확인)
            int longestWire = WireMath.Cost(wire.pylonMaxLength, wire.metersPerCost, wire.costScaleTwentieths);
            Assert.AreEqual(131, longestWire, "송전탑끼리 300m 전선 = 나무 131");
            Assert.AreEqual(44, WireMath.Cost(wire.maxLength, wire.metersPerCost, wire.costScaleTwentieths), "일반 전선 100m = 나무 44");
            Assert.Greater(build.pylonCost, longestWire, "가장 긴 전선보다 송전탑이 더 비싸다");

            Assert.AreEqual(6, (int)BuildingKind.Pylon, "BuildingKind: ... Radar 5, Pylon 6");
            Assert.AreEqual(8, (int)BuildTool.Pylon, "BuildTool: ... Radar 7, Pylon 8 (키 8)");
            Assert.IsTrue(BuildController.TryKindOf(BuildTool.Pylon, out BuildingKind kind));
            Assert.AreEqual(BuildingKind.Pylon, kind);
            Assert.AreEqual(5, (int)BuildingKind.Radar, "기존 번호는 그대로");
            Assert.AreEqual(7, (int)BuildTool.Radar);
            Assert.AreEqual(18, System.Enum.GetValues(typeof(BuildTool)).Length, "도구 14개 + 없음 = 휠 순환 15칸 (8단계에서 로켓 발사대 추가: 6단계의 9칸 -> 10칸, 9단계에서 송신기 · 수신기 추가: 12칸, 3차 3단계에서 전선 기둥 Mk1~Mk3 추가: 15칸. 숫자 키 1~9, 0, 마이너스, = [ ])");
            Metric.Log($"송전탑 설정 기본값: 연결 반경 {pylon.radius}m (건설 가능 거리 {build.buildRange}m x 2 = 포탑 사거리 {turret.range}m), 건설 비용 {build.pylonCost} (추출기 {build.extractorCost} < 송전탑 < 포탑 {build.turretCost}, 가장 긴 전선 비용 {longestWire}), 연결선 굵기 {pylon.linkWidth}m (전선 {fx.wireWidth}m), 건설 도구 {System.Enum.GetValues(typeof(BuildTool)).Length - 1}개 + 없음");
        }

        [Test]
        public void ThePylonLinkView_RunsAfterTheBuildingsAndTheDetection_LikeTheOtherReaders()
        {
            var attribute = (DefaultExecutionOrder)System.Attribute.GetCustomAttribute(typeof(PylonLinkView), typeof(DefaultExecutionOrder));
            Assert.IsNotNull(attribute, "실행 순서를 고정했다");
            Assert.AreEqual(30, attribute.order, "HudView / ImpactMarkerView 와 같은 30: 이번 프레임의 건설/파괴 뒤에 읽는다");
            var meteor = (DefaultExecutionOrder)System.Attribute.GetCustomAttribute(typeof(DetectionSystem), typeof(DefaultExecutionOrder));
            Assert.Greater(attribute.order, meteor.order, "탐지 시스템(5) 뒤");
        }

        // ── 정보 패널 문구 (순수 함수) ──────────────────────────

        [Test]
        public void ThePylonPanelTexts_ShowTheRadius_TheLinkedCounts_AndTheGridSatisfaction()
        {
            Assert.AreEqual("반경 60m   연결 건물 5개 · 송전탑 1개", HudView.PylonLinkText(60f, 5, 1));
            Assert.AreEqual("반경 60m   연결 건물 0개 · 송전탑 0개", HudView.PylonLinkText(60f, 0, 0));
            Assert.AreEqual("반경 72.5m   연결 건물 12개 · 송전탑 3개", HudView.PylonLinkText(72.5f, 12, 3));
            Assert.AreEqual("충족률 100%   망 안의 시설 6개", HudView.PylonGridText(1f, 6));
            Assert.AreEqual("충족률 45%   망 안의 시설 5개", HudView.PylonGridText(10f / 22f, 5));
            Assert.AreEqual("충족률 0%   망 안의 시설 1개", HudView.PylonGridText(0f, 1));
            Assert.AreEqual("충족률 100%   망 안의 시설 2개", HudView.PylonGridText(5f, 2), "충족률은 0~100% 로 자른다");
            Metric.Log($"송전탑 패널 문구: '{HudView.PylonLinkText(60f, 5, 1)}' / '{HudView.PylonGridText(10f / 22f, 5)}' / 연결 없음 '{HudView.PylonLinkText(60f, 0, 0)}'");
        }
    }
}
