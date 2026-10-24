using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>쿼드트리 분할 판정(순수 함수): 선택 결과, 지평선 컬링, 이웃 깊이 차, 갱신 비용</summary>
    public class ChunkLodTests
    {
        static readonly Vector3 Down = Vector3.up;

        static List<ChunkId> Select(Vector3 camera, LodSettings s)
        {
            var leaves = new List<ChunkId>();
            ChunkLod.Select(camera, s, leaves);
            return leaves;
        }

        [Test]
        public void NominalSize_HalvesPerDepth()
        {
            Assert.That(ChunkLod.NominalSize(0, 6000), Is.EqualTo(Math.PI * 0.5 * 6000).Within(1e-9));
            for (int d = 0; d < 10; d++) Assert.That(ChunkLod.NominalSize(d + 1, 6000), Is.EqualTo(ChunkLod.NominalSize(d, 6000) / 2).Within(1e-9));
            Metric.Log($"청크 크기(반지름 6000m, 면 중심선 호 길이): 깊이 0 {ChunkLod.NominalSize(0, 6000):F2}m, 깊이 2 {ChunkLod.NominalSize(2, 6000):F2}m, 깊이 8 {ChunkLod.NominalSize(8, 6000):F3}m (16칸 -> 잎 정점 간격 {ChunkLod.NominalSize(8, 6000) / 16:F3}m)");
        }

        [Test]
        public void HorizonAngle_MatchesTheGeometry()
        {
            // 눈높이 1.65m: 지평선 거리 sqrt(2 R h) ≈ 141m -> 각도 ≈ 141/6000
            double a = ChunkLod.HorizonAngle(6001.65, 6000);
            double distance = Math.Sqrt(2 * 6000 * 1.65 + 1.65 * 1.65);
            Assert.That(a * 6000, Is.EqualTo(distance).Within(0.5));
            Assert.That(ChunkLod.HorizonAngle(12000, 6000) * 180 / Math.PI, Is.EqualTo(60.0).Within(1e-9));
            Assert.That(ChunkLod.HorizonAngle(5000, 6000), Is.EqualTo(Math.PI));
            Metric.Log($"지평선: 눈높이 1.65m 에서 {a * 6000:F2}m (기대 sqrt(2Rh) ≈ {Math.Sqrt(2 * 6000 * 1.65):F2}m), 고도 6000m 에서 반각 {ChunkLod.HorizonAngle(12000, 6000) * 180 / Math.PI:F2}°");
        }

        [Test]
        public void SurfaceCamera_SelectsFineChunksAroundItAndNothingBeyondTheHorizon()
        {
            LodSettings s = ChunkTestUtil.DefaultLod();
            Vector3 cam = ChunkTestUtil.CameraAt(ChunkTestUtil.InterestingDirections[0], 1.65);
            List<ChunkId> leaves = Select(cam, s);
            var set = new HashSet<ChunkId>(leaves);

            Assert.IsTrue(set.Contains(CubeSphere.FromDirection(cam, s.MaxDepth)), "카메라 바로 아래 청크는 가장 잘게 쪼갠 깊이");
            int maxDepth = 0;
            double farthestAngle = 0, horizon = ChunkLod.HorizonAngle(cam.magnitude, s.Radius), cullHorizon = ChunkLod.CullHorizon(cam.magnitude, s);
            foreach (ChunkId id in leaves)
            {
                maxDepth = Math.Max(maxDepth, id.Depth);
                ChunkLod.NodeBounds(id, out double cx, out double cy, out double cz, out double cone);
                double angle = Math.Acos(Math.Min(1.0, cx * cam.normalized.x + cy * cam.normalized.y + cz * cam.normalized.z));
                Assert.LessOrEqual(angle - cone, cullHorizon + 1e-12, id + ": 컬링 지평선 너머 청크가 선택됐다");
                farthestAngle = Math.Max(farthestAngle, angle);
            }
            Assert.AreEqual(s.MaxDepth, maxDepth);
            Assert.Less(leaves.Count, 400, "지표 시점에서 잎 청크가 수백 개 이하");
            int triangles = leaves.Count * new ChunkMeshData(16).TriangleCount;
            Metric.Log($"쿼드트리 선택(눈높이 1.65m): 잎 청크 {leaves.Count}개 ({ChunkTestUtil.DepthHistogram(leaves)}), 삼각형 {triangles}개, 가장 먼 청크 중심 {farthestAngle * s.Radius:F0}m (지평선 {horizon * s.Radius:F0}m, 갱신 거리 {s.RefreshMeters}m 만큼 올라간 최악 위치까지 감안한 컬링 지평선 {cullHorizon * s.Radius:F0}m)");
        }

        [Test]
        public void Altitude6000_SelectsTheWholeVisibleCapWithoutHoles()
        {
            LodSettings s = ChunkTestUtil.DefaultLod();
            Vector3 cam = ChunkTestUtil.CameraAt(ChunkTestUtil.InterestingDirections[0], 6000);
            List<ChunkId> leaves = Select(cam, s);
            var set = new HashSet<ChunkId>(leaves);

            var rng = new System.Random(5);
            for (int i = 0; i < 20000; i++)
            {
                Vector3 d = ChunkTestUtil.RandomVisibleDirection(rng, cam);
                Assert.AreEqual(1, ChunkTestUtil.CountCovering(set, d, s.MaxDepth, out _), "보이는 모든 방향은 잎 청크 정확히 하나가 덮는다: " + d);
            }
            int triangles = leaves.Count * new ChunkMeshData(16).TriangleCount;
            Metric.Log($"쿼드트리 선택(고도 6000m, 지평선 반각 60°): 잎 청크 {leaves.Count}개 ({ChunkTestUtil.DepthHistogram(leaves)}), 삼각형 {triangles}개, 보이는 영역 무작위 방향 20000개 전부 정확히 한 청크가 덮음");
        }

        [Test]
        public void TheSelectionPartitionsTheVisibleSphere_AtManyCameraPositions()
        {
            LodSettings s = ChunkTestUtil.DefaultLod();
            var rng = new System.Random(21);
            double[] altitudes = { 1.65, 3.65, 40, 300, 2500, 6000, 8000, 14000, 54000 };
            int checkedSamples = 0;
            foreach (Vector3 dir in ChunkTestUtil.InterestingDirections)
            {
                foreach (double alt in altitudes)
                {
                    Vector3 cam = ChunkTestUtil.CameraAt(dir, alt);
                    var set = new HashSet<ChunkId>(Select(cam, s));
                    for (int i = 0; i < 400; i++)
                    {
                        Vector3 d = ChunkTestUtil.RandomVisibleDirection(rng, cam);
                        Assert.AreEqual(1, ChunkTestUtil.CountCovering(set, d, s.MaxDepth, out _), $"고도 {alt}m 방향 {dir}: 덮는 청크 수");
                        checkedSamples++;
                    }
                }
            }
            Metric.Log($"쿼드트리 분할 완전성: 카메라 {ChunkTestUtil.InterestingDirections.Length} 방향 x 고도 {altitudes.Length}개에서 보이는 영역 무작위 방향 {checkedSamples}개 전부 정확히 한 잎 청크가 덮음 (구멍/겹침 없음)");
        }

        [Test]
        public void CullHorizon_CoversTheVisibleAreaOfAnyCameraWithinTheRefreshDistance_AtEveryAltitude()
        {
            // 한 번 선택한 뒤 카메라가 재선택 거리(2m) 안에서 어디로 움직여도(위/아래/옆/대각선, 거리 정확히 2m 포함) 그 위치의 실제 지평선(여유 0) 안쪽 방향을
            // 선택된 잎 청크가 정확히 하나씩 덮어야 한다. 낮은 고도일수록 지평선이 높이에 가파르게 늘어나므로 눈높이~점프 높이에서 특히 중요하다.
            LodSettings s = ChunkTestUtil.DefaultLod();
            var rng = new System.Random(31);
            double[] altitudes = { 1.65, 3.65, 40, 300, 2500, 6000, 14000 };
            var offsets = new List<Vector3>();
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                    for (int z = -1; z <= 1; z++)
                        if (x != 0 || y != 0 || z != 0) offsets.Add(new Vector3(x, y, z).normalized * (float)s.RefreshMeters);
            int checkedSamples = 0;
            foreach (Vector3 dir in ChunkTestUtil.InterestingDirections)
            {
                foreach (double alt in altitudes)
                {
                    Vector3 cam = ChunkTestUtil.CameraAt(dir, alt);
                    Vector3 up = cam.normalized;
                    Vector3 east = Vector3.Cross(up, Vector3.up).normalized, north = Vector3.Cross(east, up);
                    var set = new HashSet<ChunkId>(Select(cam, s));
                    foreach (Vector3 o in offsets)
                    {
                        Vector3 moved = cam + east * o.x + up * o.y + north * o.z;
                        if (moved.magnitude <= s.Radius + 0.01) continue; // 지면 아래로 내려간 카메라는 존재할 수 없다 (눈높이 1.65m 에서 2m 아래)
                        for (int i = 0; i < 40; i++)
                        {
                            Vector3 d = ChunkTestUtil.RandomVisibleDirection(rng, moved, 0.0);
                            Assert.AreEqual(1, ChunkTestUtil.CountCovering(set, d, s.MaxDepth, out _), $"고도 {alt}m 방향 {dir} 에서 선택 뒤 {o} 만큼 움직인 카메라: 지평선 안쪽 방향이 덮이지 않았다");
                            checkedSamples++;
                        }
                    }
                }
            }
            Metric.Log($"컬링 지평선(수직 이동 감안): 고도 {altitudes.Length}개 x 방향 {ChunkTestUtil.InterestingDirections.Length}개에서 선택 뒤 카메라가 {s.RefreshMeters}m 거리 안의 26방향으로 움직인 위치의 지평선 안쪽(여유 0) 방향 {checkedSamples}개 전부 정확히 한 잎 청크가 덮음. 눈높이 1.65m: 지평선 {ChunkLod.HorizonAngle(6001.65, s.Radius) * s.Radius:F1}m -> 컬링 지평선 {ChunkLod.CullHorizon(6001.65, s) * s.Radius:F1}m");
        }

        [Test]
        public void HorizonCulling_OnlyRemovesChunks_AndTheFarSideIsGone()
        {
            LodSettings culled = ChunkTestUtil.DefaultLod(true);
            LodSettings full = ChunkTestUtil.DefaultLod(false);
            Vector3 cam = ChunkTestUtil.CameraAt(ChunkTestUtil.InterestingDirections[0], 1.65);
            var withCull = Select(cam, culled);
            var without = Select(cam, full);
            var withoutSet = new HashSet<ChunkId>(without);

            foreach (ChunkId id in withCull) Assert.IsTrue(withoutSet.Contains(id), "컬링은 분할 결정을 바꾸지 않고 청크만 덜어 낸다: " + id);
            Assert.Less(withCull.Count, without.Count);

            int farSide = 0;
            Vector3 camDir = cam.normalized;
            foreach (ChunkId id in withCull)
            {
                ChunkLod.NodeBounds(id, out double cx, out double cy, out double cz, out _);
                if (cx * camDir.x + cy * camDir.y + cz * camDir.z < 0) farSide++;
            }
            Assert.AreEqual(0, farSide);
            Metric.Log($"지평선 컬링(눈높이 1.65m): 컬링 없음 {without.Count}개 -> 있음 {withCull.Count}개 (반대편 반구 청크 {farSide}개)");
        }

        [Test]
        public void AdjacentLeaves_NeverDifferByMoreThanOneLevel_WithTheDefaultSplitFactor()
        {
            LodSettings s = ChunkTestUtil.DefaultLod(false); // 컬링 없이 전부 본다
            int worstDiff = 0, pairs = 0;
            var rng = new System.Random(3);
            var cameras = new List<Vector3>();
            foreach (Vector3 dir in ChunkTestUtil.InterestingDirections)
            {
                foreach (double alt in new[] { 1.65, 60, 700, 6000, 20000 }) cameras.Add(ChunkTestUtil.CameraAt(dir, alt));
            }
            for (int i = 0; i < 20; i++) cameras.Add(ChunkTestUtil.CameraAt(SphereMath.RandomUnitVector(rng), rng.NextDouble() * 9000));

            foreach (Vector3 cam in cameras)
            {
                List<ChunkId> leaves = Select(cam, s);
                var set = new HashSet<ChunkId>(leaves);
                int diff = MaxNeighborDepthDifference(leaves, set, s.MaxDepth, ref pairs);
                worstDiff = Math.Max(worstDiff, diff);
                Assert.LessOrEqual(diff, 1, $"카메라 {cam}: 이웃 잎 청크의 깊이 차가 1 을 넘는다");
            }
            Metric.Log($"이웃 청크 깊이 차(분할 계수 {s.SplitFactor}, 카메라 {cameras.Count}곳, 변을 맞댄 쌍 {pairs}개 검사): 최대 {worstDiff} 단계");
        }

        /// <summary>
        /// 각 잎 청크의 네 테두리 바로 바깥(면 경계를 넘는 것 포함)에 있는 점을 덮는 잎 청크를 찾아 깊이 차의 최댓값을 돌려준다.
        /// 면 좌표를 [0,1] 밖으로 연장해도 큐브 면 평면의 연장선이라 이웃 면의 같은 지점을 가리킨다.
        /// </summary>
        public static int MaxNeighborDepthDifference(List<ChunkId> leaves, HashSet<ChunkId> set, int maxDepth, ref int pairs)
        {
            int worst = 0;
            const int samples = 5;
            foreach (ChunkId id in leaves)
            {
                CubeSphere.UvRange(id, out double u0, out double v0, out double u1, out double v1);
                double eps = (u1 - u0) * 1e-4;
                for (int side = 0; side < 4; side++)
                {
                    for (int s = 0; s < samples; s++)
                    {
                        double f = (s + 0.5) / samples;
                        double u, v;
                        if (side == 0) { u = u0 - eps; v = v0 + (v1 - v0) * f; }
                        else if (side == 1) { u = u1 + eps; v = v0 + (v1 - v0) * f; }
                        else if (side == 2) { u = u0 + (u1 - u0) * f; v = v0 - eps; }
                        else { u = u0 + (u1 - u0) * f; v = v1 + eps; }
                        CubeSphere.Direction(id.Face, u, v, out double x, out double y, out double z);
                        int n = ChunkTestUtil.CountCovering(set, new Vector3((float)x, (float)y, (float)z), maxDepth, out ChunkId neighbor);
                        if (n != 1) continue; // 카메라 지평선/컬링 가장자리
                        pairs++;
                        worst = Math.Max(worst, Math.Abs(neighbor.Depth - id.Depth));
                    }
                }
            }
            return worst;
        }

        [Test]
        public void MinDepth_KeepsTheFarViewFromDegeneratingToHugeChunks()
        {
            LodSettings s = ChunkTestUtil.DefaultLod(false);
            List<ChunkId> leaves = Select(ChunkTestUtil.CameraAt(Vector3.up, 54000), s);
            int minDepth = 99;
            foreach (ChunkId id in leaves) minDepth = Math.Min(minDepth, id.Depth);
            Assert.AreEqual(s.MinDepth, minDepth);
            Assert.AreEqual(6 * 16, leaves.Count, "아주 멀면 깊이 2 청크(면당 16개) 전부");
        }

        [Test]
        public void SelectionDoesNotDependOnTheCameraOrientation_AndIsDeterministic()
        {
            LodSettings s = ChunkTestUtil.DefaultLod();
            Vector3 cam = ChunkTestUtil.CameraAt(ChunkTestUtil.InterestingDirections[1], 12.5);
            List<ChunkId> a = Select(cam, s), b = Select(cam, s);
            CollectionAssert.AreEqual(a, b);
            // 방향 정보를 받는 매개변수가 아예 없다 (위치만): 시점을 돌려도 청크가 바뀌지 않는다.
        }

        [Test]
        public void Selection_Cost_IsSmallEnoughToDoEveryFrame()
        {
            LodSettings s = ChunkTestUtil.DefaultLod();
            var leaves = new List<ChunkId>();
            string[] names = { "눈높이", "고도 6000m", "고도 14000m" };
            double[] altitudes = { 1.65, 6000, 14000 };
            for (int k = 0; k < altitudes.Length; k++)
            {
                Vector3 cam = ChunkTestUtil.CameraAt(ChunkTestUtil.InterestingDirections[0], altitudes[k]);
                ChunkLod.Select(cam, s, leaves); // 워밍업
                const int runs = 200;
                var sw = Stopwatch.StartNew();
                for (int i = 0; i < runs; i++) ChunkLod.Select(cam, s, leaves);
                sw.Stop();
                double ms = sw.Elapsed.TotalMilliseconds / runs;
                Metric.Log($"쿼드트리 갱신 비용({names[k]}): 선택 1회 평균 {ms:F4}ms (잎 청크 {leaves.Count}개, {runs}회 평균)");
                Assert.Less(ms, 5.0, "선택 1회가 5ms 를 넘으면 안 된다");
            }
        }
    }
}
