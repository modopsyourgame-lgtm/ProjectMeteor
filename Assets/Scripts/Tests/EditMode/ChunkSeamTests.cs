using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 청크 경계 틈(크랙) 검증. 인접한 잎 청크 쌍의 공유 경계에서 서로의 경계선(테두리 정점을 이은 꺾은선) 사이 최대 거리(갭)를 재서
    ///  - 같은 LOD(같은 면 / 큐브 면 경계 건너)는 사실상 0 이고
    ///  - LOD 차이 1 은 거친 쪽 현(chord)의 처짐(sagitta)만큼이며 그 값이 스커트 깊이(더 잘게 쪼갠 청크의 치마)보다 훨씬 얕아 틈이 가려진다
    /// 는 것을 확인한다.
    ///
    /// 이웃은 거리가 아니라 위상(topology)으로 정한다: 각 잎 청크의 네 변 바로 바깥(면 좌표를 [0,1] 밖으로 연장해 큐브 면 경계를 건너는 것 포함)의
    /// 점을 덮는 잎 청크가 그 변의 이웃이다. 이웃으로 확정된 쌍은 거리로 거르지 않고 맞닿은 변 위의 모든 표본의 갭을 허용치와 비교한다
    /// (이전 방식은 허용 거리 안의 표본만 세어서, 크게 어긋난 쌍이 실패가 아니라 검사 제외가 됐다).
    /// 선택은 컬링 없이 구 전체(HorizonCull = false)로 해서 모든 변에 이웃이 있어야 한다.
    /// </summary>
    public class ChunkSeamTests
    {
        const double R = ChunkTestUtil.R;
        const int N = 16;
        /// <summary>변마다 이웃을 조회하는 표본 수: 칸 하나에 2개. LOD 차이 1 인 이웃 둘(변의 절반씩)도 가려낸다</summary>
        const int OwnerSamples = 2 * N;
        /// <summary>갭을 재는 변 위의 점: 칸 하나에 4개 (정점과 1/4, 1/2, 3/4 지점)</summary>
        const int GapSamplesPerCell = 4;

        sealed class Leaf
        {
            public ChunkId Id;
            public V3d[] Ring;              // 테두리 정점 4n 개 (반시계), 구 위의 절대 위치
            public double Skirt;            // 이 청크의 스커트 깊이 (m)
            public ChunkId?[][] SideOwners; // [변][표본] = 그 변 바깥 점을 덮는 잎 청크 (못 찾으면 null)
        }

        static Leaf MakeLeaf(ChunkId id, ChunkMeshData scratch, PlanetSurfaceConfig cfg)
        {
            double skirt = ChunkLod.NominalSize(id.Depth, R) * cfg.skirtDepthRatio;
            CubeSphere.BuildMesh(id, R, skirt, scratch);
            var leaf = new Leaf { Id = id, Ring = new V3d[4 * N], Skirt = skirt };
            for (int k = 0; k < 4 * N; k++)
            {
                CubeSphere.VertexPosition(scratch, scratch.RingSurfaceIndex(k), out double x, out double y, out double z);
                leaf.Ring[k] = new V3d(x, y, z);
            }
            return leaf;
        }

        static double DistanceToSegment(V3d p, V3d a, V3d b)
        {
            V3d ab = b - a;
            double len2 = V3d.Dot(ab, ab);
            double t = len2 > 0 ? Math.Max(0, Math.Min(1, V3d.Dot(p - a, ab) / len2)) : 0;
            return (p - (a + ab * t)).Length;
        }

        /// <summary>청크의 변 side(0=아래 v=v0, 1=오른쪽 u=u1, 2=위 v=v1, 3=왼쪽 u=u0) 꺾은선까지의 거리. 링(반시계) 순서의 N 개 선분.</summary>
        static double DistanceToSide(V3d p, Leaf leaf, int side)
        {
            double best = double.MaxValue;
            for (int k = 0; k < N; k++)
            {
                best = Math.Min(best, DistanceToSegment(p, leaf.Ring[(side * N + k) % leaf.Ring.Length], leaf.Ring[(side * N + k + 1) % leaf.Ring.Length]));
            }
            return best;
        }

        /// <summary>변 side 위 매개변수 t(0~1, 링 진행 방향)에 해당하는 점 (정점 사이는 직선 보간 = 실제 메시 모서리)</summary>
        static V3d PointOnSide(Leaf leaf, int side, double t)
        {
            double x = Math.Min(t, 1.0) * N;
            int k = Math.Min(N - 1, (int)Math.Floor(x));
            double f = x - k;
            V3d a = leaf.Ring[(side * N + k) % leaf.Ring.Length], b = leaf.Ring[(side * N + k + 1) % leaf.Ring.Length];
            return a + (b - a) * f;
        }

        /// <summary>
        /// a 의 변 ea 위에서 매개변수가 [t0, t1] 인 모든 표본(칸당 4개 + 끝점)이 b 의 변 eb 꺾은선까지 떨어진 거리의 최댓값(한쪽 방향 갭).
        /// 거리로 걸러내는 표본이 없다. 표본이 하나도 없으면 NaN.
        /// </summary>
        static double SideGap(Leaf a, int ea, double t0, double t1, Leaf b, int eb)
        {
            double worst = double.NaN;
            int total = N * GapSamplesPerCell;
            for (int q = 0; q <= total; q++)
            {
                double t = (double)q / total;
                if (t < t0 - 1e-12 || t > t1 + 1e-12) continue;
                double d = DistanceToSide(PointOnSide(a, ea, t), b, eb);
                worst = double.IsNaN(worst) ? d : Math.Max(worst, d);
            }
            return worst;
        }

        /// <summary>변 side 의 바깥쪽 바로 옆(변에서 청크 폭의 1e-4 만큼 떨어진) 매개변수 t 지점을 가리키는 단위 방향</summary>
        static void OutsideDirection(ChunkId id, int side, double t, out double x, out double y, out double z)
        {
            CubeSphere.UvRange(id, out double u0, out double v0, out double u1, out double v1);
            double eps = (u1 - u0) * 1e-4;
            double u, v;
            if (side == 0) { u = u0 + (u1 - u0) * t; v = v0 - eps; }
            else if (side == 1) { u = u1 + eps; v = v0 + (v1 - v0) * t; }
            else if (side == 2) { u = u1 - (u1 - u0) * t; v = v1 + eps; }
            else { u = u0 - eps; v = v1 - (v1 - v0) * t; }
            CubeSphere.Direction(id.Face, u, v, out x, out y, out z);
        }

        /// <summary>잎 청크 집합에서 단위 방향을 덮는 잎 청크. 정확히 하나가 아니면 false (구멍 또는 겹침)</summary>
        static bool FindLeaf(HashSet<ChunkId> set, double x, double y, double z, int maxDepth, out ChunkId found)
        {
            CubeSphere.FaceCoordinates(x, y, z, out int face, out double u, out double v);
            int count = 0;
            found = default;
            for (int depth = 0; depth <= maxDepth; depth++)
            {
                int cells = 1 << depth;
                var id = new ChunkId(face, depth, Math.Min(cells - 1, Math.Max(0, (int)Math.Floor(u * cells))), Math.Min(cells - 1, Math.Max(0, (int)Math.Floor(v * cells))));
                if (!set.Contains(id)) continue;
                count++;
                found = id;
            }
            return count == 1;
        }

        struct Category
        {
            public string Name;
            public int Pairs;
            public double MaxGap;
            public double MaxGapOverSkirt;
        }

        sealed class Totals
        {
            public readonly Dictionary<string, Category> Categories = new Dictionary<string, Category>();
            public int Leaves, Sides, SidesWithoutNeighbor, Incidences, Asymmetric, MoreThanTwoNeighbors, LevelDiffMax, Samples;
        }

        static (ChunkId, ChunkId) PairKey(ChunkId a, ChunkId b)
        {
            int c = a.Face != b.Face ? a.Face.CompareTo(b.Face) : a.Depth != b.Depth ? a.Depth.CompareTo(b.Depth) : a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y);
            return c <= 0 ? (a, b) : (b, a);
        }

        static void Evaluate(List<ChunkId> ids, PlanetSurfaceConfig cfg, Totals totals)
        {
            var scratch = new ChunkMeshData(N);
            var set = new HashSet<ChunkId>(ids);
            var leaves = new Dictionary<ChunkId, Leaf>();
            foreach (ChunkId id in ids) leaves[id] = MakeLeaf(id, scratch, cfg);

            // 1) 위상으로 이웃 정하기: 각 변 바깥 표본이 어느 잎 청크에 속하는가
            foreach (Leaf a in leaves.Values)
            {
                a.SideOwners = new ChunkId?[4][];
                for (int e = 0; e < 4; e++)
                {
                    a.SideOwners[e] = new ChunkId?[OwnerSamples];
                    totals.Sides++;
                    bool any = false;
                    for (int m = 0; m < OwnerSamples; m++)
                    {
                        OutsideDirection(a.Id, e, (m + 0.5) / OwnerSamples, out double x, out double y, out double z);
                        if (FindLeaf(set, x, y, z, cfg.maxDepth, out ChunkId owner))
                        {
                            a.SideOwners[e][m] = owner;
                            any = true;
                        }
                    }
                    if (!any) totals.SidesWithoutNeighbor++;
                }
            }
            totals.Leaves += leaves.Count;

            // 2) 이웃으로 확정된 모든 (잎, 변, 이웃)에서 맞닿은 변 위 모든 표본의 갭을 잰다
            var pairs = new Dictionary<(ChunkId, ChunkId), double>();
            foreach (Leaf a in leaves.Values)
            {
                for (int ea = 0; ea < 4; ea++)
                {
                    var neighbors = new List<ChunkId>();
                    foreach (ChunkId? o in a.SideOwners[ea])
                    {
                        if (o.HasValue && !neighbors.Contains(o.Value)) neighbors.Add(o.Value);
                    }
                    if (neighbors.Count > 2) totals.MoreThanTwoNeighbors++;
                    foreach (ChunkId bId in neighbors)
                    {
                        totals.Incidences++;
                        Leaf b = leaves[bId];
                        int diff = Math.Abs(a.Id.Depth - b.Id.Depth);
                        totals.LevelDiffMax = Math.Max(totals.LevelDiffMax, diff);

                        // b 쪽에서 a 를 이웃으로 보는 변: 정확히 하나여야 한다 (대칭)
                        int eb = -1, found = 0;
                        for (int e = 0; e < 4; e++)
                        {
                            if (Array.IndexOf<ChunkId?>(b.SideOwners[e], a.Id) >= 0)
                            {
                                eb = e;
                                found++;
                            }
                        }
                        if (found != 1)
                        {
                            totals.Asymmetric++;
                            continue;
                        }

                        // a 의 변 ea 에서 이웃이 b 인 구간 [t0, t1]
                        int first = -1, last = -1;
                        for (int m = 0; m < OwnerSamples; m++)
                        {
                            if (!(a.SideOwners[ea][m].HasValue && a.SideOwners[ea][m].Value.Equals(bId))) continue;
                            if (first < 0) first = m;
                            last = m;
                        }
                        double t0 = (double)first / OwnerSamples, t1 = (double)(last + 1) / OwnerSamples;
                        double gap = SideGap(a, ea, t0, t1, b, eb);
                        Assert.IsFalse(double.IsNaN(gap), $"{a.Id} -> {b.Id}: 갭을 잴 표본이 없다");
                        totals.Samples += N * GapSamplesPerCell;

                        var key = PairKey(a.Id, b.Id);
                        pairs.TryGetValue(key, out double previous);
                        pairs[key] = Math.Max(previous, gap);
                    }
                }
            }

            // 3) 쌍(방향 합침)을 카테고리로 모은다
            foreach (KeyValuePair<(ChunkId, ChunkId), double> kv in pairs)
            {
                ChunkId a = kv.Key.Item1, b = kv.Key.Item2;
                int diff = Math.Abs(a.Depth - b.Depth);
                double fineSkirt = a.Depth >= b.Depth ? leaves[a].Skirt : leaves[b].Skirt; // 더 깊은(잘게 쪼갠) 청크의 치마가 틈을 가린다
                string key = (a.Face == b.Face ? "같은 면" : "큐브 면 경계") + (diff == 0 ? " / 같은 LOD" : " / LOD 차이 " + diff);
                totals.Categories.TryGetValue(key, out Category c);
                c.Name = key;
                c.Pairs++;
                c.MaxGap = Math.Max(c.MaxGap, kv.Value);
                c.MaxGapOverSkirt = Math.Max(c.MaxGapOverSkirt, kv.Value / fineSkirt);
                totals.Categories[key] = c;
            }
        }

        static int PairsOf(Totals totals, string category) => totals.Categories.TryGetValue(category, out Category c) ? c.Pairs : 0;

        static List<Vector3> Cameras() => new List<Vector3>
        {
            // 큐브 코너/면 경계/면 중심 위 눈높이와 고도 600m, 고도 6000m (세 면이 만나는 곳과 LOD 가 바뀌는 곳을 두루 지난다)
            ChunkTestUtil.CameraAt(new Vector3(1, 1, 1), 1.65),
            ChunkTestUtil.CameraAt(new Vector3(1, 0, 1), 1.65),
            ChunkTestUtil.CameraAt(new Vector3(1, 0.3f, 0.001f), 1.65),
            ChunkTestUtil.CameraAt(new Vector3(1, 1, 1), 600),
            ChunkTestUtil.CameraAt(new Vector3(1, 0, 1), 600),
            ChunkTestUtil.CameraAt(new Vector3(1, 1, 1), 6000),
            ChunkTestUtil.CameraAt(ChunkTestUtil.InterestingDirections[0], 6000),
        };

        [Test]
        public void NoGapsBetweenAdjacentLeafChunks_SameLod_LodDifferenceOne_AndAcrossCubeFaceEdges()
        {
            var cfg = new PlanetSurfaceConfig();
            LodSettings s = LodSettings.From(R, cfg, false);
            var totals = new Totals();
            List<Vector3> cameras = Cameras();
            foreach (Vector3 cam in cameras)
            {
                var leaves = new List<ChunkId>();
                ChunkLod.Select(cam, s, leaves);
                Evaluate(leaves, cfg, totals);
            }

            double sameLodGap = 0, diffLodGap = 0, worstRatio = 0;
            int pairs = 0;
            var lines = new List<string>();
            var names = new List<string>(totals.Categories.Keys);
            names.Sort(StringComparer.Ordinal);
            foreach (string name in names)
            {
                Category c = totals.Categories[name];
                pairs += c.Pairs;
                lines.Add($"{c.Name}: 쌍 {c.Pairs}개, 갭 최대 {c.MaxGap:E2}m (스커트 깊이 대비 {c.MaxGapOverSkirt:P3})");
                if (c.Name.EndsWith("같은 LOD")) sameLodGap = Math.Max(sameLodGap, c.MaxGap);
                else diffLodGap = Math.Max(diffLodGap, c.MaxGap);
                worstRatio = Math.Max(worstRatio, c.MaxGapOverSkirt);
            }

            // 위상 점검: 구 전체를 고르면 모든 변에 이웃이 있고, 이웃 관계가 대칭이며, 한 변의 이웃은 최대 둘(LOD 차이 1)
            Assert.AreEqual(0, totals.SidesWithoutNeighbor, "구 전체 선택에서는 모든 잎 청크의 모든 변에 이웃이 있어야 한다");
            Assert.AreEqual(0, totals.Asymmetric, "a 가 b 를 이웃으로 보면 b 도 정확히 한 변에서 a 를 이웃으로 본다");
            Assert.AreEqual(0, totals.MoreThanTwoNeighbors, "한 변의 이웃은 최대 둘 (LOD 차이 1)");
            Assert.LessOrEqual(totals.LevelDiffMax, 1, "이웃 깊이 차는 1 을 넘지 않는다");
            Assert.Greater(totals.Incidences, 4 * totals.Leaves, "변마다 이웃이 하나 이상(LOD 차이 1 인 쪽은 둘)");
            // 카테고리별 쌍 수 하한: 카메라 7곳 고정 구성의 실측(5051 / 508 / 1232 / 76)의 약 75%. 위상 점검이 빠지거나 선택이 크게 바뀌면 걸린다.
            Assert.GreaterOrEqual(PairsOf(totals, "같은 면 / 같은 LOD"), 3800, "같은 면 / 같은 LOD 쌍");
            Assert.GreaterOrEqual(PairsOf(totals, "큐브 면 경계 / 같은 LOD"), 380, "큐브 면 경계를 건너는 같은 LOD 쌍");
            Assert.GreaterOrEqual(PairsOf(totals, "같은 면 / LOD 차이 1"), 900, "LOD 차이 1 쌍");
            Assert.GreaterOrEqual(PairsOf(totals, "큐브 면 경계 / LOD 차이 1"), 55, "큐브 면 경계를 건너는 LOD 차이 1 쌍");
            Assert.Less(sameLodGap, 1e-4, "같은 LOD 이웃은 경계 정점이 같아서 갭이 float 반올림 수준이다 (면 경계 포함)");
            Assert.Less(worstRatio, 0.1, "LOD 차이 1 의 갭은 스커트 깊이의 10% 미만 -> 치마가 틈을 충분히 가린다");
            Metric.Log($"청크 경계 틈(크랙): 인접 쌍 {pairs}개 검사 (위상으로 정한 이웃, 거리 필터 없음, 카메라 {cameras.Count}곳, 구 전체 선택 잎 청크 {totals.Leaves}개의 변 {totals.Sides}개 중 이웃 없는 변 {totals.SidesWithoutNeighbor}개, 비대칭 {totals.Asymmetric}개), " +
                       $"최대 LOD 차이 {totals.LevelDiffMax}, 스커트 깊이 = 청크 한 변의 {cfg.skirtDepthRatio:P1}, 같은 LOD 갭 최대 {sameLodGap:E2}m, LOD 차이 1 갭 최대 {diffLodGap:E2}m");
            foreach (string line in lines) Metric.Log("청크 경계 틈 - " + line);
        }

        [Test]
        public void TheGapMeasurement_ReportsALargeMismatch_InsteadOfSilentlyDroppingThePair()
        {
            // 측정기 점검: 정상 이웃은 갭이 0 에 가깝고, 한쪽을 3m 어긋나게 하면 그만큼의 갭을 보고한다 (이전 방식은 허용 거리 밖이라 쌍을 조용히 제외했다)
            var cfg = new PlanetSurfaceConfig();
            var scratch = new ChunkMeshData(N);
            Leaf a = MakeLeaf(new ChunkId(4, 5, 14, 15), scratch, cfg);
            Leaf b = MakeLeaf(new ChunkId(4, 5, 15, 15), scratch, cfg); // a 의 오른쪽(+u) 이웃
            double normal = Math.Max(SideGap(a, 1, 0, 1, b, 3), SideGap(b, 3, 0, 1, a, 1));
            Assert.Less(normal, 1e-4);

            Leaf shifted = MakeLeaf(b.Id, scratch, cfg);
            for (int k = 0; k < shifted.Ring.Length; k++) shifted.Ring[k] = shifted.Ring[k] + new V3d(0, 0, 3.0);
            double broken = Math.Max(SideGap(a, 1, 0, 1, shifted, 3), SideGap(shifted, 3, 0, 1, a, 1));
            Assert.Greater(broken, 2.9, "3m 어긋난 이웃은 갭 약 3m 로 보고돼야 한다");
            Assert.Less(broken, 3.1);
            Metric.Log($"크랙 측정기 점검: 정상 이웃 갭 {normal:E2}m, 3m 어긋나게 한 이웃 갭 {broken:F3}m");
        }

        [Test]
        public void TheGapOfALodDifferenceOnePair_IsTheChordSagOfTheCoarseEdge_AndTheSkirtCoversIt()
        {
            // 이론: 거친 쪽 칸 한 변 c 의 현 처짐 = R (1 - cos(c / 2R)) ≈ c² / 8R. 깊이 d 와 d+1 쌍에서 거친 쪽(깊이 d)의 c = 청크 한 변 / 16.
            // 이웃 관계는 id 로 정한다: 거친 청크의 오른쪽(+u) 이웃(같은 깊이)의 자식 중 왼쪽 열(Child 0, 2)이 거친 청크의 오른쪽 변을 절반씩 맞댄다.
            var cfg = new PlanetSurfaceConfig();
            var scratch = new ChunkMeshData(N);
            var lines = new List<string>();
            for (int depth = 2; depth <= 7; depth++)
            {
                var coarse = new ChunkId(4, depth, (1 << depth) / 2 - 1, (1 << depth) / 2 - 1);
                var rightNeighbor = new ChunkId(4, depth, coarse.X + 1, coarse.Y);

                Leaf c = MakeLeaf(coarse, scratch, cfg);
                double worstGap = 0;
                for (int half = 0; half < 2; half++)
                {
                    ChunkId fineId = rightNeighbor.Child(half * 2); // half 0 = 아래쪽 절반 (v 가 작은 쪽), 1 = 위쪽 절반
                    Assert.AreEqual(coarse.X + 1, fineId.X >> 1);
                    Assert.AreEqual(coarse.Y, fineId.Y >> 1);
                    Leaf f = MakeLeaf(fineId, scratch, cfg);
                    // 거친 청크의 오른쪽 변(1)에서 이 청크가 맞댄 구간은 [0, 0.5] 또는 [0.5, 1] (링 진행 방향 = +v), 잘게 쪼갠 쪽의 왼쪽 변(3)은 전부 맞닿는다.
                    double g1 = SideGap(c, 1, half * 0.5, half * 0.5 + 0.5, f, 3), g2 = SideGap(f, 3, 0, 1, c, 1);
                    Assert.IsFalse(double.IsNaN(g1) || double.IsNaN(g2));
                    worstGap = Math.Max(worstGap, Math.Max(g1, g2));
                }
                double cell = ChunkLod.NominalSize(depth, R) / N;
                double sag = R * (1 - Math.Cos(cell / (2 * R)));
                double fineSkirt = ChunkLod.NominalSize(depth + 1, R) * cfg.skirtDepthRatio;
                Assert.That(worstGap, Is.EqualTo(sag).Within(sag * 0.15 + 1e-6), $"깊이 {depth}/{depth + 1} 쌍의 갭은 거친 변의 현 처짐");
                Assert.Less(worstGap, fineSkirt, "갭이 더 잘게 쪼갠 청크의 스커트 깊이 안에 든다");
                lines.Add($"깊이 {depth}/{depth + 1}: 갭 {worstGap:E3}m (이론 처짐 {sag:E3}m), 스커트 {fineSkirt:F3}m");
            }
            Metric.Log("LOD 차이 1 쌍의 갭과 스커트 (R=6000m, 16칸): " + string.Join(" | ", lines));
        }
    }
}
