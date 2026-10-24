using System;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>큐브스피어 청크 지오메트리: 반지름/법선/감김/UV/등각 간격/연속성</summary>
    public class CubeSphereTests
    {
        const double R = 6000.0;

        static ChunkMeshData Build(ChunkId id, int n = 16, double skirt = 1.0)
        {
            var data = new ChunkMeshData(n);
            CubeSphere.BuildMesh(id, R, skirt, data);
            return data;
        }

        static V3d Position(ChunkMeshData d, int index)
        {
            CubeSphere.VertexPosition(d, index, out double x, out double y, out double z);
            return new V3d(x, y, z);
        }

        static readonly ChunkId[] SampleChunks =
        {
            new ChunkId(0, 0, 0, 0), new ChunkId(1, 2, 1, 3), new ChunkId(2, 5, 7, 20), new ChunkId(3, 8, 255, 0),
            new ChunkId(4, 8, 128, 128), new ChunkId(5, 3, 7, 7), new ChunkId(4, 8, 0, 0), new ChunkId(0, 1, 1, 0),
        };

        [Test]
        public void SurfaceVertices_LieOnTheSphere_AndSkirtVerticesHangBelowTheEdge()
        {
            double worstSurface = 0, worstSkirt = 0;
            foreach (ChunkId id in SampleChunks)
            {
                ChunkMeshData d = Build(id, 16, 3.5);
                // 정점은 청크 중심 기준 float 상대 좌표라서, 오차는 그 청크에서 가장 큰 상대 좌표의 float 한 칸(ULP) 수준이다.
                float maxRel = Mathf.Max(d.Bounds.extents.x, d.Bounds.extents.y, d.Bounds.extents.z)
                               + Mathf.Max(Mathf.Abs(d.Bounds.center.x), Mathf.Abs(d.Bounds.center.y), Mathf.Abs(d.Bounds.center.z));
                double allowed = 2.0 * (BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(maxRel) + 1) - (double)maxRel) + 1e-6;
                for (int i = 0; i < d.SurfaceVertexCount; i++)
                    worstSurface = Math.Max(worstSurface, Math.Abs(Position(d, i).Length - R) / allowed);
                for (int k = 0; k < 4 * d.Resolution; k++)
                {
                    double r = Position(d, d.SkirtIndex(k)).Length;
                    worstSkirt = Math.Max(worstSkirt, Math.Abs(r - (R - 3.5)) / allowed);
                    // 스커트 정점은 같은 방향에서 반지름만 줄어든다
                    V3d top = Position(d, d.RingSurfaceIndex(k)), bottom = Position(d, d.SkirtIndex(k));
                    Assert.That(V3d.Dot(top.Normalized, bottom.Normalized), Is.EqualTo(1.0).Within(1e-9));
                }
            }
            Assert.Less(worstSurface, 1.0, "정점은 반지름 R 의 구 위 (편차가 청크별 float ULP x 2 이내)");
            Assert.Less(worstSkirt, 1.0);

            // 대표값: 잎 청크(깊이 8)의 절대 편차
            ChunkMeshData leaf = Build(new ChunkId(4, 8, 128, 128), 16, 0.7);
            double leafWorst = 0;
            for (int i = 0; i < leaf.SurfaceVertexCount; i++) leafWorst = Math.Max(leafWorst, Math.Abs(Position(leaf, i).Length - R));
            Assert.Less(leafWorst, 1e-5, "잎 청크 표면 정점의 반지름 편차는 마이크로미터 수준");
            Metric.Log($"큐브스피어 청크 정점 반지름(R={R}m): 표면/스커트 정점의 R(R-깊이) 편차는 청크별 float 허용치(ULP x 2) 대비 최대 {worstSurface:P1}/{worstSkirt:P1} (청크 {SampleChunks.Length}개, 6면, 깊이 0~8), 잎 청크(깊이 8)의 절대 편차 최대 {leafWorst:E2}m");
        }

        [Test]
        public void Normals_AreTheAnalyticRadialDirection()
        {
            double worst = 0;
            foreach (ChunkId id in SampleChunks)
            {
                ChunkMeshData d = Build(id);
                for (int i = 0; i < d.VertexCount; i++)
                {
                    Vector3 n = d.Normals[i];
                    Assert.That(n.magnitude, Is.EqualTo(1f).Within(1e-6f));
                    // float 법선의 길이는 1 ± 6e-8 이라 그대로 acos 하면 각도가 부풀려진다 -> double 로 정규화해서 잰다.
                    double angle = Math.Acos(Math.Min(1.0, V3d.Dot(V3d.From(n).Normalized, Position(d, i).Normalized))) * 180.0 / Math.PI;
                    worst = Math.Max(worst, angle);
                }
            }
            Assert.Less(worst, 1e-4, "법선은 정규화한 방향 그대로 (float 정밀도 수준)");
            Metric.Log($"큐브스피어 청크 법선: 법선과 반지름 방향의 차이 최대 {worst:E2}° (정점 {SampleChunks.Length * 353}개 검사)");
        }

        [Test]
        public void SurfaceTrianglesFaceOutward_AndSkirtTrianglesFaceTheNeighbor()
        {
            int surfaceTris = 0, skirtTris = 0;
            foreach (ChunkId id in SampleChunks)
            {
                ChunkMeshData d = Build(id, 16, 2.0);
                V3d origin = V3d.From(d.Origin);
                for (int t = 0; t < d.TriangleCount; t++)
                {
                    V3d a = Position(d, d.Triangles[t * 3]), b = Position(d, d.Triangles[t * 3 + 1]), c = Position(d, d.Triangles[t * 3 + 2]);
                    V3d n = V3d.Cross(b - a, c - a); // Unity 앞면 법선(cross(b-a, c-a))
                    V3d center = (a + b + c) * (1.0 / 3.0);
                    Assert.Greater(n.Length, 0.0, "퇴화 삼각형 없음");
                    if (t < d.SurfaceTriangleCount)
                    {
                        Assert.Greater(V3d.Dot(n, center), 0.0, id + " 표면 삼각형 " + t + ": 앞면이 바깥을 향해야 한다");
                        surfaceTris++;
                    }
                    else
                    {
                        // 스커트 벽의 앞면은 청크 중심에서 멀어지는 쪽(이웃 쪽)을 향한다.
                        Assert.Greater(V3d.Dot(n, center - origin), 0.0, id + " 스커트 삼각형 " + t + ": 앞면이 이웃 쪽을 향해야 한다");
                        skirtTris++;
                    }
                }
            }
            Metric.Log($"큐브스피어 청크 삼각형 감김: 표면 {surfaceTris}개 전부 바깥쪽, 스커트 {skirtTris}개 전부 이웃쪽 앞면 (면 6개/깊이 0~8 청크 {SampleChunks.Length}개)");
        }

        [Test]
        public void Topology_HasTheExpectedCounts_AndEveryIndexIsInRange()
        {
            ChunkMeshData d = new ChunkMeshData(16);
            Assert.AreEqual(17 * 17 + 64, d.VertexCount);
            Assert.AreEqual(2 * 16 * 16 + 8 * 16, d.TriangleCount);
            Assert.AreEqual(d.TriangleCount * 3, d.Triangles.Length);
            foreach (int i in d.Triangles) Assert.That(i, Is.InRange(0, d.VertexCount - 1));
            // 한 정점이 표면에 쓰이는 횟수 합 = 삼각형 수 x 3
            Metric.Log($"청크 격자 16x16: 정점 {d.VertexCount}개 (표면 {d.SurfaceVertexCount} + 스커트 {d.SkirtVertexCount}), 삼각형 {d.TriangleCount}개 (표면 {d.SurfaceTriangleCount} + 스커트 {d.SkirtTriangleCount})");
        }

        [Test]
        public void Uv_IsContinuousOverTheWholeFace_NotRestartedPerChunk()
        {
            // 면 전체 기준 UV: 청크 (depth 2, x 1, y 3)는 u 0.25~0.5, v 0.75~1.0 을 덮는다
            ChunkMeshData d = Build(new ChunkId(4, 2, 1, 3));
            float minU = 9, maxU = -9, minV = 9, maxV = -9;
            for (int i = 0; i < d.SurfaceVertexCount; i++)
            {
                minU = Mathf.Min(minU, d.Uvs[i].x); maxU = Mathf.Max(maxU, d.Uvs[i].x);
                minV = Mathf.Min(minV, d.Uvs[i].y); maxV = Mathf.Max(maxV, d.Uvs[i].y);
            }
            Assert.That(minU, Is.EqualTo(0.25f).Within(1e-6f));
            Assert.That(maxU, Is.EqualTo(0.5f).Within(1e-6f));
            Assert.That(minV, Is.EqualTo(0.75f).Within(1e-6f));
            Assert.That(maxV, Is.EqualTo(1f).Within(1e-6f));

            // 이웃 청크의 맞닿은 테두리 정점은 UV 가 같다 (같은 면, 오른쪽 이웃 (2,3))
            ChunkMeshData right = Build(new ChunkId(4, 2, 2, 3));
            for (int j = 0; j <= 16; j++)
            {
                Vector2 a = d.Uvs[d.SurfaceIndex(16, j)], b = right.Uvs[right.SurfaceIndex(0, j)];
                Assert.AreEqual(a.x, b.x, 0f);
                Assert.AreEqual(a.y, b.y, 0f);
            }

            // 스커트 정점은 짝이 되는 테두리 정점의 UV 를 그대로 쓴다
            for (int k = 0; k < 64; k++) Assert.AreEqual(d.Uvs[d.RingSurfaceIndex(k)], d.Uvs[d.SkirtIndex(k)]);
        }

        [Test]
        public void EquiangularMapping_SpacesVerticesUniformlyInAngleAlongTheFaceCenterLines()
        {
            // 깊이 0 청크 한 면, 16 칸: 중심선(v = 0.5 인 j = 8 줄)의 이웃 정점 사이 각도가 90°/16 = 5.625° 로 균일해야 한다.
            ChunkMeshData d = Build(new ChunkId(4, 0, 0, 0), 16);
            double worst = 0;
            for (int i = 0; i < 16; i++)
            {
                V3d a = Position(d, d.SurfaceIndex(i, 8)).Normalized, b = Position(d, d.SurfaceIndex(i + 1, 8)).Normalized;
                double deg = Math.Acos(Math.Min(1.0, V3d.Dot(a, b))) * 180.0 / Math.PI;
                worst = Math.Max(worst, Math.Abs(deg - 5.625));
            }
            Assert.Less(worst, 1e-4);
            Metric.Log($"등각 매핑: 면 중심선 위 이웃 정점 사이 각도가 5.625°(= 90°/16)에서 벗어난 최대 {worst:E2}°");
        }

        [Test]
        public void CellSizeVariationAcrossAFace_IsReportedAndBounded()
        {
            // 깊이 3 청크(한 변 8칸) 전체를 훑어 한 칸의 한 변 길이(m)의 최소/최대를 잰다. 텍스처 타일 크기가 면 안에서 얼마나 달라지는가.
            double min = double.MaxValue, max = 0;
            for (int x = 0; x < 8; x++)
            {
                for (int y = 0; y < 8; y++)
                {
                    ChunkMeshData d = Build(new ChunkId(4, 3, x, y), 8);
                    for (int j = 0; j < 8; j++)
                    {
                        for (int i = 0; i < 8; i++)
                        {
                            double e1 = (Position(d, d.SurfaceIndex(i + 1, j)) - Position(d, d.SurfaceIndex(i, j))).Length;
                            double e2 = (Position(d, d.SurfaceIndex(i, j + 1)) - Position(d, d.SurfaceIndex(i, j))).Length;
                            min = Math.Min(min, Math.Min(e1, e2));
                            max = Math.Max(max, Math.Max(e1, e2));
                        }
                    }
                }
            }
            double ratio = max / min;
            Assert.Less(ratio, 1.5, "등각 매핑의 칸 크기 차이(코너 대 중심)는 1.5배 이내");
            Metric.Log($"등각 매핑 칸 크기: 한 면(깊이 3, 칸 64x64)의 칸 한 변 최소 {min:F3}m / 최대 {max:F3}m (비 {ratio:F3}) -> 4m 디테일 타일이 면 안에서 약 {4.0 * min / max:F2}~4m 로 늘고 준다");
        }

        [Test]
        public void FaceCoordinates_RoundTripAnyDirection()
        {
            var rng = new System.Random(7);
            double worst = 0;
            for (int i = 0; i < 20000; i++)
            {
                Vector3 dir = SphereMath.RandomUnitVector(rng);
                CubeSphere.FaceCoordinates(dir.x, dir.y, dir.z, out int face, out double u, out double v);
                Assert.That(u, Is.InRange(-1e-9, 1 + 1e-9));
                Assert.That(v, Is.InRange(-1e-9, 1 + 1e-9));
                CubeSphere.Direction(face, u, v, out double x, out double y, out double z);
                worst = Math.Max(worst, (new V3d(x, y, z) - V3d.From(dir)).Length);
            }
            Assert.Less(worst, 1e-6);
        }

        [Test]
        public void FromDirection_ReturnsTheChunkWhoseUvRangeContainsTheDirection()
        {
            var rng = new System.Random(11);
            for (int i = 0; i < 5000; i++)
            {
                Vector3 dir = SphereMath.RandomUnitVector(rng);
                int depth = rng.Next(0, 9);
                ChunkId id = CubeSphere.FromDirection(dir, depth);
                Assert.AreEqual(depth, id.Depth);
                CubeSphere.FaceCoordinates(dir.x, dir.y, dir.z, out int face, out double u, out double v);
                CubeSphere.UvRange(id, out double u0, out double v0, out double u1, out double v1);
                Assert.AreEqual(face, id.Face);
                Assert.That(u, Is.InRange(u0 - 1e-9, u1 + 1e-9));
                Assert.That(v, Is.InRange(v0 - 1e-9, v1 + 1e-9));
                // 부모 청크도 같은 방향을 덮는다
                if (depth > 0) Assert.IsTrue(id.Parent.ContainsOrEquals(id));
            }
        }

        [Test]
        public void ChunkId_ParentChildAndContainment()
        {
            var id = new ChunkId(2, 5, 13, 6);
            for (int q = 0; q < 4; q++)
            {
                ChunkId c = id.Child(q);
                Assert.AreEqual(id, c.Parent);
                Assert.IsTrue(id.ContainsOrEquals(c));
                Assert.IsFalse(c.ContainsOrEquals(id));
            }
            Assert.IsFalse(id.ContainsOrEquals(new ChunkId(3, 6, 26, 12)), "다른 면");
            Assert.IsFalse(id.ContainsOrEquals(new ChunkId(2, 6, 28, 12)), "이웃 칸의 자식");
            Assert.IsTrue(id.ContainsOrEquals(id));
        }

        [Test]
        public void NeighborsOnTheSameFace_ShareBitIdenticalEdgeVerticesWithinFloatRounding()
        {
            // 같은 깊이의 오른쪽/위쪽 이웃: 공유하는 테두리 정점 위치가 (float 상대 좌표 반올림 범위에서) 같다.
            double worst = 0;
            foreach (ChunkId id in SampleChunks)
            {
                int cells = id.CellsPerSide;
                if (id.X + 1 < cells)
                {
                    ChunkMeshData a = Build(id), b = Build(new ChunkId(id.Face, id.Depth, id.X + 1, id.Y));
                    for (int j = 0; j <= 16; j++)
                        worst = Math.Max(worst, (Position(a, a.SurfaceIndex(16, j)) - Position(b, b.SurfaceIndex(0, j))).Length);
                }
                if (id.Y + 1 < cells)
                {
                    ChunkMeshData a = Build(id), b = Build(new ChunkId(id.Face, id.Depth, id.X, id.Y + 1));
                    for (int i = 0; i <= 16; i++)
                        worst = Math.Max(worst, (Position(a, a.SurfaceIndex(i, 16)) - Position(b, b.SurfaceIndex(i, 0))).Length);
                }
            }
            Assert.Less(worst, 1e-4);
            Metric.Log($"같은 면 같은 깊이 이웃 청크의 공유 테두리 정점 위치 차이 최대 {worst:E2}m");
        }
    }
}
