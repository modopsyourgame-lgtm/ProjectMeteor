using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace ProjectMeteor.Tests
{
    public class PowerGraphTests
    {
        [Test]
        public void ConnectedNodes_FormOneGrid_WithSummedProductionAndConsumption()
        {
            var g = new PowerGraph();
            g.SetNode(1, 10f, 0f);   // 추출기 Lv1
            g.SetNode(2, 22f, 0f);   // 추출기 Lv2
            g.SetNode(3, 0f, 12f);   // 포탑
            g.SetNode(4, 0f, 12f);   // 포탑
            g.Connect(1, 3);
            g.Connect(2, 3);
            g.Connect(3, 4);

            List<PowerGrid> grids = g.Solve();

            Assert.AreEqual(1, grids.Count);
            Assert.AreEqual(32f, grids[0].Production, 1e-4f);
            Assert.AreEqual(24f, grids[0].Consumption, 1e-4f);
            Assert.AreEqual(1f, grids[0].Satisfaction, 1e-6f);
            Assert.IsFalse(grids[0].InShortage);
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, grids[0].NodeIds);
            Metric.Log($"PowerGrid 1망: 생산 {grids[0].Production} / 소비 {grids[0].Consumption} / 충족률 {grids[0].Satisfaction:P0}");
        }

        [Test]
        public void Shortage_GivesSatisfactionAsProductionOverConsumption()
        {
            var g = new PowerGraph();
            g.SetNode(1, 10f, 0f);
            g.SetNode(2, 0f, 12f);
            g.SetNode(3, 0f, 12f);
            g.Connect(1, 2);
            g.Connect(2, 3);

            PowerGrid grid = g.Solve().Single();

            Assert.IsTrue(grid.InShortage);
            Assert.AreEqual(10f / 24f, grid.Satisfaction, 1e-6f);
            Metric.Log($"PowerGrid 부족: 생산 {grid.Production} / 소비 {grid.Consumption} / 충족률 {grid.Satisfaction:P1}");
        }

        [Test]
        public void GridWithNoConsumption_IsFullySatisfied()
        {
            var g = new PowerGraph();
            g.SetNode(1, 10f, 0f);
            Assert.AreEqual(1f, g.Solve().Single().Satisfaction);
        }

        [Test]
        public void GridWithConsumptionButNoProduction_HasZeroSatisfaction()
        {
            var g = new PowerGraph();
            g.SetNode(1, 0f, 12f);
            Assert.AreEqual(0f, g.Solve().Single().Satisfaction);
        }

        [Test]
        public void Disconnect_SplitsOneGridIntoTwo_WithCorrectSums()
        {
            // 1(생산 30) - 2 - 3 - 4(소비 20)  한 줄로 연결
            var g = new PowerGraph();
            g.SetNode(1, 30f, 0f);
            g.SetNode(2, 0f, 0f);
            g.SetNode(3, 0f, 0f);
            g.SetNode(4, 0f, 20f);
            g.Connect(1, 2);
            g.Connect(2, 3);
            g.Connect(3, 4);
            Assert.AreEqual(1, g.Solve().Count);

            Assert.IsTrue(g.Disconnect(2, 3));
            List<PowerGrid> split = g.Solve();

            Assert.AreEqual(2, split.Count);
            PowerGrid left = split.Single(x => x.NodeIds.Contains(1));
            PowerGrid right = split.Single(x => x.NodeIds.Contains(4));
            Assert.AreNotSame(left, right);
            Assert.AreEqual(30f, left.Production, 1e-4f);
            Assert.AreEqual(0f, left.Consumption, 1e-4f);
            Assert.AreEqual(0f, right.Production, 1e-4f);
            Assert.AreEqual(20f, right.Consumption, 1e-4f);
            Assert.AreEqual(0f, right.Satisfaction, 1e-6f);
            Metric.Log($"전선 끊기: 1망(30/20) -> {split.Count}망 [{left.Production}/{left.Consumption}] [{right.Production}/{right.Consumption}]");

            // 다시 이으면 합쳐진다
            Assert.IsTrue(g.Connect(2, 3));
            Assert.AreEqual(1, g.Solve().Count);
        }

        [Test]
        public void RemovingMiddleNode_SplitsGrid()
        {
            var g = new PowerGraph();
            for (int i = 1; i <= 3; i++) g.SetNode(i, i == 1 ? 10f : 0f, i == 3 ? 5f : 0f);
            g.Connect(1, 2);
            g.Connect(2, 3);

            g.RemoveNode(2);

            List<PowerGrid> grids = g.Solve();
            Assert.AreEqual(2, grids.Count);
            Assert.AreEqual(15f, grids.Sum(x => x.Production + x.Consumption), 1e-4f);
        }

        [Test]
        public void Isolated_Nodes_AreTheirOwnGrids()
        {
            var g = new PowerGraph();
            g.SetNode(1, 10f, 0f);
            g.SetNode(2, 0f, 12f);
            Assert.AreEqual(2, g.Solve().Count);
        }

        [Test]
        public void Connect_RejectsSelfLoopDuplicateAndUnknownNode()
        {
            var g = new PowerGraph();
            g.SetNode(1, 1f, 0f);
            g.SetNode(2, 0f, 1f);

            Assert.IsFalse(g.Connect(1, 1), "자기 자신");
            Assert.IsFalse(g.Connect(1, 99), "없는 노드");
            Assert.IsTrue(g.Connect(1, 2));
            Assert.IsFalse(g.Connect(2, 1), "중복(반대 방향)");
            Assert.IsFalse(g.Disconnect(1, 99));
            Assert.IsTrue(g.Disconnect(2, 1));
            Assert.IsFalse(g.Disconnect(1, 2), "이미 끊김");
        }

        [Test]
        public void RandomGraph_MatchesUnionFindReference()
        {
            // 독립 구현(union-find)과 비교해 연결 요소 수/합계가 같은지 확인한다.
            var rng = new Random(77);
            const int n = 200;
            var g = new PowerGraph();
            var parent = Enumerable.Range(0, n).ToArray();
            int Find(int x) { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; }

            var prod = new float[n];
            var cons = new float[n];
            for (int i = 0; i < n; i++)
            {
                prod[i] = rng.Next(0, 3) == 0 ? rng.Next(1, 50) : 0;
                cons[i] = rng.Next(0, 3) == 0 ? rng.Next(1, 20) : 0;
                g.SetNode(i, prod[i], cons[i]);
            }
            for (int e = 0; e < 150; e++)
            {
                int a = rng.Next(n), b = rng.Next(n);
                g.Connect(a, b);
                if (a != b) parent[Find(a)] = Find(b);
            }

            List<PowerGrid> grids = g.Solve();

            var refProd = new Dictionary<int, float>();
            var refCons = new Dictionary<int, float>();
            for (int i = 0; i < n; i++)
            {
                int r = Find(i);
                refProd[r] = refProd.GetValueOrDefault(r) + prod[i];
                refCons[r] = refCons.GetValueOrDefault(r) + cons[i];
            }

            Assert.AreEqual(refProd.Count, grids.Count, "연결 요소 개수");
            Assert.AreEqual(n, grids.Sum(x => x.NodeIds.Count), "모든 노드가 정확히 한 망에 속함");
            foreach (PowerGrid grid in grids)
            {
                int r = Find(grid.NodeIds[0]);
                Assert.AreEqual(refProd[r], grid.Production, 1e-3f);
                Assert.AreEqual(refCons[r], grid.Consumption, 1e-3f);
            }
            Metric.Log($"PowerGraph 무작위 {n}노드/150선: 망 {grids.Count}개, 독립 구현(union-find)과 합계 일치");
        }
    }
}
