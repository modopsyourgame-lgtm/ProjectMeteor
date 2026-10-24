using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 표면 고도 오차(명세 검증 2)의 "청크 레벨별 최댓값". 깊이 2~8(= minDepth~maxDepth) 각각에서 CubeSphere.BuildMesh 가 만든 청크의
    /// 삼각형을 보간한 높이와 분석 구체 반지름 R 의 차를 double 로 잰다. 청크는 면 6개의 중심 / 코너 / 가장자리 중앙 / 무작위 칸이고,
    /// 표본은 청크 안의 무작위 (u, v) 면 좌표다(방향은 double 로 만든 단위 벡터라 float 방향 노이즈가 섞이지 않는다).
    ///
    /// 이론: 한 칸의 한 변 c 일 때 정사각 칸의 대각선 중점에서 평면 삼각형이 구보다 안쪽으로 c²/(4R) 처진다(= 대각선 길이 √2 c 의 현 처짐).
    /// 등각 큐브스피어에서 칸은 코너 근처에서 u, v 선이 120° 로 만나는 마름모가 되고 삼각형을 가르는 대각선(b-c)이 긴 쪽이 되는 코너가 있어,
    /// 면 중심선 간격 c 기준 최대 4/3 배(= (√3 x 0.943 c)² / 8R / (c² / 4R))까지 커진다. 그래서 상한은 (4/3 + 여유) x c²/(4R) 로 둔다.
    /// </summary>
    public class ChunkHeightErrorTests
    {
        const double R = ChunkTestUtil.R;
        const int N = 16;
        const int SamplesPerChunk = 300;
        /// <summary>코너 칸의 이론 최대 배율 4/3 에 표본/반올림 여유를 더한 상한 배율</summary>
        const double UpperFactor = 1.34;

        sealed class Level
        {
            public int Depth;
            public int Chunks, Samples;
            public double Max, Sum, MaxCorner, MaxCenter, Allowance;
            public ChunkId WorstChunk;
        }

        static IEnumerable<(ChunkId id, string kind)> ChunksOf(int depth, System.Random rng)
        {
            int c = 1 << depth;
            var seen = new HashSet<(int, int, int)>();
            for (int face = 0; face < CubeSphere.FaceCount; face++)
            {
                var list = new List<(int x, int y, string kind)>
                {
                    (0, 0, "corner"), (c - 1, 0, "corner"), (0, c - 1, "corner"), (c - 1, c - 1, "corner"),
                    (c / 2, c / 2, "center"), (c / 2 - 1, c / 2 - 1, "center"), (c / 2, c / 2 - 1, "center"), (c / 2 - 1, c / 2, "center"),
                    (c / 2, 0, "edge"), (0, c / 2, "edge"), (c - 1, c / 2, "edge"), (c / 2, c - 1, "edge"),
                };
                for (int k = 0; k < 4; k++) list.Add((rng.Next(c), rng.Next(c), "random"));
                foreach (var (x, y, kind) in list)
                {
                    if (x < 0 || y < 0 || x >= c || y >= c) continue;
                    if (!seen.Add((face, x, y))) continue;
                    yield return (new ChunkId(face, depth, x, y), kind);
                }
            }
        }

        static double Allowance(ChunkMeshData d)
        {
            // 정점은 청크 중심 기준 float 상대 좌표: 높이 오차 측정에는 가장 큰 상대 좌표의 float 한 칸(ULP) x 2 정도가 섞인다.
            float maxRel = Mathf.Max(d.Bounds.extents.x, d.Bounds.extents.y, d.Bounds.extents.z)
                           + Mathf.Max(Mathf.Abs(d.Bounds.center.x), Mathf.Abs(d.Bounds.center.y), Mathf.Abs(d.Bounds.center.z));
            return 2.0 * (BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(maxRel) + 1) - (double)maxRel) + 1e-6;
        }

        static V3d Position(ChunkMeshData d, int index)
        {
            CubeSphere.VertexPosition(d, index, out double x, out double y, out double z);
            return new V3d(x, y, z);
        }

        static Level Measure(int depth, System.Random rng)
        {
            var level = new Level { Depth = depth };
            var data = new ChunkMeshData(N);
            foreach (var (id, kind) in ChunksOf(depth, rng))
            {
                CubeSphere.BuildMesh(id, R, 0.0, data);
                level.Allowance = Math.Max(level.Allowance, Allowance(data));
                CubeSphere.UvRange(id, out double u0, out double v0, out double u1, out double v1);
                double chunkMax = 0;
                for (int s = 0; s < SamplesPerChunk; s++)
                {
                    double u = u0 + (u1 - u0) * rng.NextDouble(), v = v0 + (v1 - v0) * rng.NextDouble();
                    CubeSphere.Direction(id.Face, u, v, out double dx, out double dy, out double dz);
                    int i = Math.Min(N - 1, (int)((u - u0) / (u1 - u0) * N));
                    int j = Math.Min(N - 1, (int)((v - v0) / (v1 - v0) * N));
                    V3d a = Position(data, data.SurfaceIndex(i, j)), b = Position(data, data.SurfaceIndex(i + 1, j));
                    V3d c = Position(data, data.SurfaceIndex(i, j + 1)), d = Position(data, data.SurfaceIndex(i + 1, j + 1));
                    Assert.IsTrue(ChunkTestUtil.RayCell(new V3d(dx, dy, dz), a, b, c, d, out double t, out _, out _, out _),
                        $"{id}: 표본 (u {u:F6}, v {v:F6}) 이 칸 ({i}, {j}) 의 삼각형에 닿지 않는다");
                    double err = Math.Abs(R - t);
                    chunkMax = Math.Max(chunkMax, err);
                    level.Sum += err;
                    level.Samples++;
                }
                level.Chunks++;
                if (chunkMax > level.Max)
                {
                    level.Max = chunkMax;
                    level.WorstChunk = id;
                }
                if (kind == "corner") level.MaxCorner = Math.Max(level.MaxCorner, chunkMax);
                if (kind == "center") level.MaxCenter = Math.Max(level.MaxCenter, chunkMax);
            }
            return level;
        }

        [Test]
        public void EveryChunkDepth_TheMeshTriangleHeightErrorFollowsTheChordSagTheory()
        {
            var rng = new System.Random(2024);
            var lines = new List<string>();
            for (int depth = 2; depth <= 8; depth++)
            {
                Level l = Measure(depth, rng);
                double cell = ChunkLod.NominalSize(depth, R) / N;
                double theory = cell * cell / (4.0 * R);
                Assert.Greater(l.Samples, 20000, $"깊이 {depth}: 표본이 충분해야 한다");
                Assert.LessOrEqual(l.Max, theory * UpperFactor + l.Allowance, $"깊이 {depth}: 고도 오차가 코너 칸까지 감안한 이론 상한(4/3 배)을 넘었다 ({l.WorstChunk})");
                Assert.GreaterOrEqual(l.Max, theory * 0.8, $"깊이 {depth}: 표본이 이론 최댓값에 근접하지 못했다(측정이 헛돈다)");
                lines.Add($"깊이 {depth}(칸 {cell:F3}m, 청크 {l.Chunks}개, 표본 {l.Samples}점): 최대 {l.Max:E3}m (중심 청크 {l.MaxCenter:E3} / 코너 청크 {l.MaxCorner:E3}), 평균 {l.Sum / l.Samples:E3}m, 이론 c²/(4R) {theory:E3}m 의 {l.Max / theory:F3}배");
            }
            Metric.Log("청크 레벨별 표면 고도 오차(EditMode, 메시 삼각형 보간 높이와 R 의 차, double, 면 6개의 중심/코너/가장자리/무작위 청크): " + string.Join(" | ", lines));
        }

        [Test]
        public void TheHeightErrorOfAFloatNoisyDirection_ShowsWhyTheMeasurementMustNormalizeInDouble()
        {
            // 측정 방법 점검: 방향을 float 로 만든 벡터(길이 1 ± 6e-8)를 정규화하지 않고 광선 거리 t 를 반지름으로 쓰면
            // 6000m 에서 t·|d| 의 오차 6000 x 6e-8 = 3.6e-4m 가 섞여 깊이 8 의 신호(약 2e-4m)와 같은 크기가 된다. 그래서 측정은 double 단위 방향을 쓴다.
            var rng = new System.Random(5);
            double worstNoise = 0;
            for (int i = 0; i < 20000; i++)
            {
                Vector3 d = SphereMath.RandomUnitVector(rng);
                worstNoise = Math.Max(worstNoise, Math.Abs(R * (V3d.From(d).Length - 1.0)));
            }
            Assert.Greater(worstNoise, 1e-4, "float 방향의 길이 오차가 6000m 에서 0.1mm 이상으로 보인다 = 정규화 없이는 깊이 8 오차 측정이 오염된다");
            Metric.Log($"float 방향 벡터의 길이 오차가 6000m 에서 만드는 높이 오차(정규화 안 했을 때): 최대 {worstNoise:E2}m (깊이 8 고도 오차 신호는 약 2.2E-004m) -> 측정은 double 단위 방향 사용");
        }
    }
}
