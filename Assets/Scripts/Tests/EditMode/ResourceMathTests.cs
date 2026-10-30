using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public class ResourceMathTests
    {
        const float Radius = 6000f;

        [TestCase(0UL, 0UL)]
        [TestCase(1UL, 0x5692161d100b05e5UL)]
        [TestCase(0x9e3779b97f4a7c15UL, 0xe220a8397b1dcdafUL)]
        public void HashMixer_MatchesFixedSplitMix64Vectors(ulong input, ulong expected)
            => Assert.AreEqual(expected, WorldHash.Mix(input));

        [Test]
        public void HashFractions_HaveFixedEndpoints_AndEveryIdentityCoordinateMatters()
        {
            Assert.AreEqual(0f, WorldHash.To01(0));
            Assert.AreEqual(.5f, WorldHash.To01(1UL << 63));
            Assert.AreEqual(1f - 1f / 16777216f, WorldHash.To01(ulong.MaxValue));
            var seen = new HashSet<ulong>();
            for (int seed = 0; seed < 4; seed++)
            for (int face = 0; face < 6; face++)
            for (int slot = 0; slot < 64; slot++)
            {
                ulong value = WorldHash.Hash(seed, face, 7, 17, 29, slot);
                Assert.IsTrue(seen.Add(value), "구별되는 작은 입력 집합의 충돌");
                Assert.That(WorldHash.To01(value), Is.GreaterThanOrEqualTo(0f).And.LessThan(1f));
            }
        }

        static void AssertSameNodes(List<ResourceNode> expected, List<ResourceNode> actual)
        {
            Assert.AreEqual(expected.Count, actual.Count);
            for (int i = 0; i < expected.Count; i++)
            {
                ResourceNode a = expected[i], b = actual[i];
                Assert.IsTrue(a.Id == b.Id && a.Kind == b.Kind && a.LocalDirection == b.LocalDirection && a.Radius == b.Radius && a.Height == b.Height && a.Yaw == b.Yaw && a.Scale == b.Scale, "같은 입력의 노드 전체 값: " + i);
            }
        }

        [Test]
        public void CellGeneration_IsRepeatable_OrderIndependent_AndDoesNotConsumeUnityRandom()
        {
            var config = new ResourceConfig();
            var cell = new ChunkId(2, 7, 63, 70);
            var first = new List<ResourceNode>();
            var again = new List<ResourceNode>();
            ResourceMath.GenerateCell(config, Radius, cell, first);
            Assert.Greater(first.Count, 5);
            UnityEngine.Random.State saved = UnityEngine.Random.state;
            try
            {
                UnityEngine.Random.InitState(4567);
                var expectedRandom = new float[16];
                for (int i = 0; i < expectedRandom.Length; i++) expectedRandom[i] = UnityEngine.Random.value;
                UnityEngine.Random.InitState(4567);
                for (int i = 20; i >= 0; i--) ResourceMath.GenerateCell(config, Radius, new ChunkId(i % 6, 7, i * 5, i * 3), again);
                ResourceMath.GenerateCell(config, Radius, cell, again);
                AssertSameNodes(first, again);
                for (int i = 0; i < expectedRandom.Length; i++) Assert.AreEqual(expectedRandom[i], UnityEngine.Random.value, "생성은 전역 RNG 상태를 바꾸지 않는다");
            }
            finally { UnityEngine.Random.state = saved; }
            var ids = new HashSet<ResourceNodeId>();
            foreach (ResourceNode node in first)
            {
                Assert.IsTrue(ids.Add(node.Id));
                Assert.AreEqual(cell, node.Id.Cell);
                Assert.AreEqual(cell, CubeSphere.FromDirection(node.LocalDirection, 7));
                Assert.That(node.LocalDirection.magnitude, Is.EqualTo(1f).Within(1e-6f));
                Assert.AreEqual(node.Kind == ResourceKind.Wood ? 1f : 1.1f, node.Radius);
                Assert.AreEqual(node.Kind == ResourceKind.Wood ? 6f : 1.8f, node.Height);
            }
            config.seed++;
            ResourceMath.GenerateCell(config, Radius, cell, again);
            bool differs = first.Count != again.Count;
            for (int i = 0; i < Math.Min(first.Count, again.Count); i++) differs |= first[i].LocalDirection != again[i].LocalDirection;
            Assert.IsTrue(differs, "seed 변경은 같은 셀의 배치를 바꾼다");
        }

        [TestCase(0f)]
        [TestCase(5f)]
        [TestCase(25f)]
        [TestCase(180f)]
        public void CapSelection_MatchesAnExhaustiveLeafScan_AtFacesEdgesAndCorners(float degrees)
        {
            const int depth = 4;
            var selected = new List<ChunkId>();
            foreach (Vector3 raw in new[] { Vector3.up, new Vector3(1, 0, 1), Vector3.one })
            {
                Vector3 direction = raw.normalized;
                double angle = degrees * Math.PI / 180.0;
                var brute = new HashSet<ChunkId>();
                for (int face = 0; face < 6; face++)
                for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++)
                {
                    var cell = new ChunkId(face, depth, x, y);
                    ChunkLod.NodeBounds(cell, out double cx, out double cy, out double cz, out double cone);
                    double distance = Math.Acos(Math.Max(-1, Math.Min(1, cx * direction.x + cy * direction.y + cz * direction.z)));
                    if (distance <= angle + cone + LodSettings.FloatSafetyRad) brute.Add(cell);
                }
                ResourceMath.CellsInCap(direction, angle, depth, selected);
                Assert.AreEqual(selected.Count, new HashSet<ChunkId>(selected).Count, "중복 셀이 없어야 한다");
                CollectionAssert.AreEquivalent(brute, selected, "재귀 가지치기는 독립 전체 스캔과 같아야 한다");
                CollectionAssert.Contains(selected, CubeSphere.FromDirection(direction, depth));
                if (degrees == 180f) Assert.AreEqual(1536, selected.Count, "6면 x 16 x 16");
            }
        }

        // 노드 생성의 구면 삼각형 면적 공식을 재사용하지 않고 등각 큐브스피어 야코비안을 수치 적분한다.
        static double IntegratedArea(ChunkId cell)
        {
            const int samples = 8;
            double sum = 0, side = 1 << cell.Depth, halfPi = Math.PI * .5;
            for (int y = 0; y < samples; y++)
            for (int x = 0; x < samples; x++)
            {
                double u = (cell.X + (x + .5) / samples) / side;
                double v = (cell.Y + (y + .5) / samples) / side;
                double a = Math.Tan((u - .5) * halfPi), b = Math.Tan((v - .5) * halfPi);
                sum += halfPi * halfPi * (1 + a * a) * (1 + b * b) / Math.Pow(1 + a * a + b * b, 1.5);
            }
            return sum * Radius * Radius / (samples * samples * side * side);
        }

        [Test]
        public void DensityAcrossSeventyTwoCells_FollowsAreaAndTheSixtyToFourSpeciesRatio()
        {
            var config = new ResourceConfig();
            int[] positions = { 0, 1, 15, 31, 47, 63, 64, 79, 95, 111, 126, 127 };
            var nodes = new List<ResourceNode>();
            int wood = 0, ore = 0;
            double area = 0;
            for (int face = 0; face < 6; face++)
            for (int i = 0; i < positions.Length; i++)
            {
                var cell = new ChunkId(face, 7, positions[i], positions[(i * 5 + 3) % positions.Length]);
                area += IntegratedArea(cell);
                ResourceMath.GenerateCell(config, Radius, cell, nodes);
                foreach (ResourceNode node in nodes) { if (node.Kind == ResourceKind.Wood) wood++; else ore++; }
            }
            double expected = area / 10000.0 * 64;
            Assert.That(wood + ore, Is.InRange(expected * .8, expected * 1.2), "고정 표본72셀의 실제 면적과 최소간격을 감안한 밀도 허용20%");
            Assert.That(ore / (double)(wood + ore), Is.EqualTo(4.0 / 64).Within(.02), "광석 비율6.25%, 고정 표본의 허용2%p");
            Metric.Log($"자원 밀도72셀: 면적 {area / 10000:F3}ha, 기대64/ha {expected:F1}, 실제 나무 {wood}/광석 {ore}, 총밀도 {(wood + ore) / area * 10000:F2}/ha");
        }

        [Test]
        public void MinimumSpacing_HoldsWithinCells_AcrossCells_AndAcrossCubeFaceSeams()
        {
            var config = new ResourceConfig();
            var cells = new List<ChunkId>();
            var nodes = new List<ResourceNode>();
            var all = new List<ResourceNode>();
            double within = double.PositiveInfinity, between = double.PositiveInfinity, faceSeam = double.PositiveInfinity;
            int tested = 0;
            foreach (Vector3 raw in new[] { Vector3.up, new Vector3(1, 0, 1), Vector3.one })
            {
                all.Clear();
                ResourceMath.CellsInCap(raw.normalized, 180.0 / Radius, 7, cells);
                foreach (ChunkId cell in cells) { ResourceMath.GenerateCell(config, Radius, cell, nodes); all.AddRange(nodes); }
                for (int i = 0; i < all.Count; i++)
                for (int j = i + 1; j < all.Count; j++)
                {
                    ResourceNode a = all[i], b = all[j];
                    double distance = (a.LocalDirection - b.LocalDirection).magnitude * Radius;
                    if (a.Id.Cell.Equals(b.Id.Cell)) within = Math.Min(within, distance);
                    else between = Math.Min(between, distance);
                    if (a.Id.Cell.Face != b.Id.Cell.Face) faceSeam = Math.Min(faceSeam, distance);
                    tested++;
                }
            }
            Assert.Greater(tested, 10000);
            Assert.IsFalse(double.IsInfinity(faceSeam), "면 이음새를 가로지르는 실제 노드 쌍도 검사해야 한다");
            Assert.GreaterOrEqual(within, 2.995);
            Assert.GreaterOrEqual(between, 2.995);
            Assert.GreaterOrEqual(faceSeam, 2.995);
            Metric.Log($"자원 간격: {tested}쌍, 셀내 최소 {within:F4}m / 셀간 {between:F4}m / 면이음새 {faceSeam:F4}m (설정3m, float허용5mm)");
        }

        [Test]
        public void ZeroDensitiesAndInvalidCells_ReturnAnEmptyReusedBuffer()
        {
            var config = new ResourceConfig { treesPerHectare = 0, orePerHectare = 0 };
            var output = new List<ResourceNode> { default };
            ResourceMath.GenerateCell(config, Radius, new ChunkId(2, 7, 64, 64), output);
            Assert.IsEmpty(output);
            config.treesPerHectare = 60;
            foreach (ChunkId cell in new[] { new ChunkId(-1, 7, 0, 0), new ChunkId(6, 7, 0, 0), new ChunkId(0, 7, -1, 0), new ChunkId(0, 7, 128, 0) })
            {
                output.Add(default);
                ResourceMath.GenerateCell(config, Radius, cell, output);
                Assert.IsEmpty(output);
            }
        }
    }
}
