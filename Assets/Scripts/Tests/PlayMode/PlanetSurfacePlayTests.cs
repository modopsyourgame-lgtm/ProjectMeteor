using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 행성 표면 청크(PlanetSurface) 통합 검증: 6000m 행성에서 청크가 만들어지고, 구멍 없이 덮고, 지표 고도/법선이 분석 구체와 맞고,
    /// 걷는 동안 예산 안에서 갱신/풀링되는지. (순수 로직은 EditMode ChunkLod/ChunkSeam/ChunkStreamer 테스트가 맡는다)
    /// </summary>
    public class PlanetSurfacePlayTests
    {
        const float R = 6000f;
        TestWorld world;

        [TearDown]
        public void TearDown() => world?.Dispose();

        static Vector3 StartDirection => new Vector3(0.329f, 0.819f, -0.470f).normalized; // 게임 시작점 부근 (항성광이 바로 위에서 비치는 곳)

        TestWorld CreateTerrainWorld()
        {
            world = TestWorld.Create(terrain: true);
            world.CreateCamera();
            return world;
        }

        static Vector3 Eye(PlayerController p) => p.transform.position + p.transform.up * 1.65f;

        /// <summary>메시 광선 추적 결과</summary>
        struct MeshHit
        {
            public ChunkId Id;
            /// <summary>행성 중심에서 그 방향으로 쏜 광선이 삼각형과 만나는 거리 = 그 방향의 메시 표면 반지름 (m)</summary>
            public double Radius;
            /// <summary>삼각형 세 정점의 (해석적) 법선을 무게중심 좌표로 보간해 정규화한 법선 - 셰이더가 쓰는 부드러운 법선</summary>
            public V3d VertexNormal;
            /// <summary>삼각형 평면 법선 - 평면 삼각형 자체가 기우는 정도</summary>
            public V3d FlatNormal;
        }

        /// <summary>
        /// 청크 메시의 표면 정점/법선/삼각형을 행성 로컬 좌표로 캐시하고, 방향별 메시 표면 높이/법선을 double 로 잰다. (고도 검증용)
        /// 방향은 항상 double 로 정규화해서 쓴다: float 방향 벡터의 길이 오차(1 ± 6e-8)가 6000m 에서 반지름 3.6e-4m 오차가 되어
        /// 깊이 8 의 신호(약 2e-4m)와 같은 크기이기 때문이다.
        /// </summary>
        sealed class MeshCache
        {
            readonly PlanetSurface surface;
            readonly int n;
            readonly Dictionary<ChunkId, (Vector3[] v, Vector3[] nrm, int[] t, Vector3 origin)> cache = new Dictionary<ChunkId, (Vector3[], Vector3[], int[], Vector3)>();

            public MeshCache(PlanetSurface s)
            {
                surface = s;
                n = s.Config.gridResolution;
            }

            (Vector3[] v, Vector3[] nrm, int[] t, Vector3 origin) Get(ChunkId id)
            {
                if (cache.TryGetValue(id, out var e)) return e;
                Assert.IsTrue(surface.TryGetChunk(id, out Mesh mesh, out Transform tr));
                e = (mesh.vertices, mesh.normals, mesh.triangles, tr.localPosition);
                cache[id] = e;
                return e;
            }

            /// <summary>행성 로컬 방향 d 를 덮는 활성 청크의 메시를 추적한다. 덮는 청크가 없거나 삼각형을 못 찾으면 false</summary>
            public bool Trace(Vector3 direction, out MeshHit hit)
            {
                hit = default;
                if (!surface.TryFindCovering(direction, out ChunkId id)) return false;
                V3d d = V3d.From(direction).Normalized;
                CubeSphere.FaceCoordinates(d.X, d.Y, d.Z, out _, out double u, out double w);
                return TraceIn(id, d, u, w, out hit);
            }

            /// <summary>청크 id 안의 면 좌표 (u, w) 와 그 방향 d(double 단위 벡터)를 추적한다.</summary>
            public bool TraceIn(ChunkId id, V3d d, double u, double w, out MeshHit hit)
            {
                hit = default;
                var (v, nrm, t, origin) = Get(id);
                CubeSphere.UvRange(id, out double u0, out double v0, out double u1, out double v1);
                int i = Mathf.Clamp((int)((u - u0) / (u1 - u0) * n), 0, n - 1);
                int j = Mathf.Clamp((int)((w - v0) / (v1 - v0) * n), 0, n - 1);
                int baseIndex = (j * n + i) * 6;
                for (int k = 0; k < 2; k++)
                {
                    int ia = t[baseIndex + k * 3], ib = t[baseIndex + k * 3 + 1], ic = t[baseIndex + k * 3 + 2];
                    V3d a = ChunkTestUtil.AbsolutePosition(origin, v[ia]), b = ChunkTestUtil.AbsolutePosition(origin, v[ib]), c = ChunkTestUtil.AbsolutePosition(origin, v[ic]);
                    if (!ChunkTestUtil.RayTriangle(d, a, b, c, out double distance, out double bu, out double bv)) continue;
                    hit.Id = id;
                    hit.Radius = distance;
                    hit.VertexNormal = (V3d.From(nrm[ia]) * (1.0 - bu - bv) + V3d.From(nrm[ib]) * bu + V3d.From(nrm[ic]) * bv).Normalized;
                    hit.FlatNormal = V3d.Cross(b - a, c - a).Normalized;
                    return true;
                }
                return false;
            }
        }

        /// <summary>두 단위 벡터 사이 각도(도): atan2 라서 0 근처에서도 정확하다</summary>
        static double AngleDeg(V3d a, V3d b) => Math.Atan2(V3d.Cross(a, b).Length, V3d.Dot(a, b)) * 180.0 / Math.PI;

        [Test]
        public void ChunksCoverTheViewWithoutHoles_AndEveryChunkIsAMeshOnTheSphere_AtEyeLevel()
        {
            CreateTerrainWorld();
            Planet planet = world.Planet;
            PlanetSurface surface = planet.Surface;
            PlayerController p = world.SpawnPlayer(StartDirection);
            Vector3 eye = Eye(p);

            surface.Rebuild(eye);

            Assert.Greater(surface.ActiveCount, 20);
            Assert.AreEqual(surface.Stats.DesiredChunks, surface.ActiveCount, "한 번에 전부 만든다");
            Assert.AreEqual(0, surface.Stats.MissingChunks);

            // 보이는 모든 방향이 청크로 덮여 있다
            Vector3 camLocal = planet.transform.InverseTransformPoint(eye);
            var rng = new System.Random(8);
            for (int i = 0; i < 3000; i++)
            {
                Vector3 d = ChunkTestUtil.RandomVisibleDirection(rng, camLocal);
                Assert.IsTrue(surface.TryFindCovering(d, out _), "구멍: " + d);
            }

            // 청크 오브젝트: 행성 표면의 자식, 콜라이더 없음, 재질 있음, 정점 수 353, 정점은 R 위
            int collidersOnChunks = 0, depth8 = 0;
            double worstRadius = 0, worstSkirt = 0, worstNormal = 0;
            int total = surface.Config.gridResolution;
            foreach (ChunkId id in surface.ActiveIds)
            {
                Assert.IsTrue(surface.TryGetChunk(id, out Mesh mesh, out Transform tr));
                Assert.AreSame(surface.transform, tr.parent);
                if (tr.GetComponent<Collider>() != null) collidersOnChunks++;
                Assert.IsNotNull(tr.GetComponent<MeshRenderer>().sharedMaterial);
                Assert.AreEqual((total + 1) * (total + 1) + 4 * total, mesh.vertexCount);
                if (id.Depth == surface.Config.maxDepth) depth8++;

                Vector3[] v = mesh.vertices, nrm = mesh.normals;
                double skirt = ChunkLod.NominalSize(id.Depth, R) * surface.Config.skirtDepthRatio;
                for (int i = 0; i < v.Length; i++)
                {
                    Vector3 pos = tr.localPosition + v[i];
                    if (i < (total + 1) * (total + 1)) worstRadius = Math.Max(worstRadius, Math.Abs(pos.magnitude - R));
                    else worstSkirt = Math.Max(worstSkirt, Math.Abs(pos.magnitude - (R - skirt)));
                    worstNormal = Math.Max(worstNormal, SphereMath.AngleBetween(nrm[i], pos));
                }
            }
            Assert.AreEqual(0, collidersOnChunks, "청크에는 콜라이더가 없다");
            Assert.Greater(depth8, 4);
            Assert.Less(worstRadius, 0.002, "표면 정점은 분석 구체 위");
            Assert.Less(worstSkirt, 0.002);
            Assert.Less(worstNormal, 0.001, "메시 법선 = 반지름 방향");

            SurfaceStats st = surface.Stats;
            Metric.Log($"청크 지표 눈높이 1.65m: 활성 청크 {surface.ActiveCount}개 ({string.Join(", ", DepthCounts(surface))}), 삼각형 {surface.ActiveTriangleCount}개, " +
                       $"한 번에 생성하는 데 {st.UpdateMs:F2}ms (선택 {st.SelectMs:F3}ms + 생성 {st.BuildMs:F2}ms, 청크당 평균 {st.BuildMs / Math.Max(1, st.BuiltThisUpdate):F3}ms), 구멍 표본 3000개 중 0개");
            Metric.Log($"청크 메시 형상: 표면 정점 반지름 편차 최대 {worstRadius:E2}m, 스커트 정점 깊이 편차 최대 {worstSkirt:E2}m, 법선과 반지름 방향 차이 최대 {worstNormal:E2}°, 청크의 콜라이더 {collidersOnChunks}개");
        }

        static IEnumerable<string> DepthCounts(PlanetSurface s)
        {
            int[] counts = s.CountPerDepth();
            for (int d = 0; d < counts.Length; d++)
            {
                if (counts[d] > 0) yield return "깊이 " + d + ": " + counts[d];
            }
        }

        [Test]
        public void TheVisibleMeshSurfaceStaysWithinMillimetersOfTheAnalyticGround_AroundThePlayer()
        {
            CreateTerrainWorld();
            Planet planet = world.Planet;
            PlanetSurface surface = planet.Surface;
            PlayerController p = world.SpawnPlayer(StartDirection);
            surface.Rebuild(Eye(p));
            var cache = new MeshCache(surface);

            // 플레이어 주변 반경 150m 안(지표를 따라 잰 거리) 무작위 점 12000개 (면적 균일)
            var rng = new System.Random(12);
            Vector3 up = (p.transform.position - planet.Center).normalized;
            Vector3 t0 = Vector3.ProjectOnPlane(Vector3.forward, up).normalized;
            const int samples = 12000;
            double worst = 0, sum = 0;
            int found = 0;
            var perDepthWorst = new SortedDictionary<int, double>();
            var perDepthCount = new SortedDictionary<int, int>();
            for (int i = 0; i < samples; i++)
            {
                float bearing = (float)(rng.NextDouble() * 360.0);
                float dist = 150f * Mathf.Sqrt((float)rng.NextDouble());
                Vector3 heading = Quaternion.AngleAxis(bearing, up) * t0;
                Vector3 axis = Vector3.Cross(up, heading).normalized;
                Vector3 dir = Quaternion.AngleAxis(dist / R * Mathf.Rad2Deg, axis) * up;

                Assert.IsTrue(cache.Trace(dir, out MeshHit hit), "표본 점 아래 청크 삼각형을 찾지 못했다: " + dir);
                double err = R - hit.Radius; // 양수 = 메시가 분석 구체보다 안쪽
                worst = Math.Max(worst, Math.Abs(err));
                sum += Math.Abs(err);
                found++;
                perDepthWorst.TryGetValue(hit.Id.Depth, out double w);
                perDepthWorst[hit.Id.Depth] = Math.Max(w, Math.Abs(err));
                perDepthCount.TryGetValue(hit.Id.Depth, out int c);
                perDepthCount[hit.Id.Depth] = c + 1;
            }

            Assert.AreEqual(samples, found);
            Assert.Less(worst, 0.005, "메시 표면과 분석 지면(플레이어가 서는 높이)의 차이는 5mm 미만 (수 cm 허용치보다 훨씬 작다)");
            // 방향을 double 로 정규화해 쟀으므로 float 노이즈(약 3.6e-4m)가 섞이지 않는다 -> 깊이 8 칸의 현 처짐 이론 상한(코너 칸 4/3 배 포함)에 들어와야 한다.
            double cell = ChunkLod.NominalSize(surface.Config.maxDepth, R) / surface.Config.gridResolution;
            double theoryBound = 1.34 * cell * cell / (4.0 * R) + 1e-5;
            Assert.LessOrEqual(worst, theoryBound, "깊이 8 고도 오차는 칸 현 처짐 이론 상한 이내");
            var parts = new List<string>();
            foreach (KeyValuePair<int, double> kv in perDepthWorst) parts.Add($"깊이 {kv.Key}(점 {perDepthCount[kv.Key]}개): {kv.Value:E2}m");
            Metric.Log($"표면 고도 오차(플레이어 주변 반경 150m, 표본 {samples}점, 방향 double 정규화): 메시 삼각형 보간 높이와 R 의 차 최대 {worst:E3}m, 평균 {sum / samples:E3}m (깊이 8 이론 c²/(4R) {cell * cell / (4.0 * R):E3}m). 청크 깊이별 최대 - {string.Join(" | ", parts)}");
        }

        /// <summary>
        /// 청크 레벨(깊이)마다의 표면 고도 오차를 실제 PlanetSurface 가 만든 Unity Mesh 로 잰다. 카메라를 고도 40/150/600/1500/3000/6000m 에 두고
        /// 활성 청크마다 무작위 면 좌표 표본의 메시 삼각형 보간 높이와 R 의 차를 깊이별로 모은다. (EditMode ChunkHeightErrorTests 는 CubeSphere.BuildMesh 의 출력을 잰다)
        /// </summary>
        [Test]
        public void EveryActiveChunkLevel_HasAMeasuredHeightErrorWithinTheChordSagTheory_OnTheRealMeshes()
        {
            CreateTerrainWorld();
            Planet planet = world.Planet;
            PlanetSurface surface = planet.Surface;
            int n = surface.Config.gridResolution;
            var rng = new System.Random(77);
            var worst = new SortedDictionary<int, double>();
            var sum = new SortedDictionary<int, double>();
            var count = new SortedDictionary<int, int>();
            var chunkCount = new SortedDictionary<int, int>();
            double[] altitudes = { 40, 150, 600, 1500, 3000, 6000 };
            foreach (double altitude in altitudes)
            {
                surface.Rebuild(planet.Center + StartDirection * (R + (float)altitude));
                var cache = new MeshCache(surface);
                foreach (ChunkId id in new List<ChunkId>(surface.ActiveIds))
                {
                    CubeSphere.UvRange(id, out double u0, out double v0, out double u1, out double v1);
                    chunkCount.TryGetValue(id.Depth, out int cc);
                    chunkCount[id.Depth] = cc + 1;
                    for (int s = 0; s < 150; s++)
                    {
                        double u = u0 + (u1 - u0) * rng.NextDouble(), w = v0 + (v1 - v0) * rng.NextDouble();
                        CubeSphere.Direction(id.Face, u, w, out double dx, out double dy, out double dz);
                        Assert.IsTrue(cache.TraceIn(id, new V3d(dx, dy, dz), u, w, out MeshHit hit), $"{id}: 표본 삼각형을 못 찾았다");
                        double err = Math.Abs(R - hit.Radius);
                        worst.TryGetValue(id.Depth, out double wd);
                        worst[id.Depth] = Math.Max(wd, err);
                        sum.TryGetValue(id.Depth, out double sd);
                        sum[id.Depth] = sd + err;
                        count.TryGetValue(id.Depth, out int c);
                        count[id.Depth] = c + 1;
                    }
                }
            }

            var parts = new List<string>();
            for (int depth = surface.Config.minDepth; depth <= surface.Config.maxDepth; depth++)
            {
                Assert.IsTrue(count.ContainsKey(depth) && count[depth] >= 500, $"깊이 {depth} 청크가 이 고도들에서 충분히 나타나야 한다 (표본 {(count.ContainsKey(depth) ? count[depth] : 0)}개)");
                double cell = ChunkLod.NominalSize(depth, R) / n;
                double theory = cell * cell / (4.0 * R);
                // 상한: 코너 칸까지 감안한 4/3 배 + 정점의 청크 상대 좌표 float 반올림(청크 한 변의 ULP 수준)
                double allowance = 4.0 * ChunkLod.NominalSize(depth, R) * 6e-8 + 1e-6;
                Assert.LessOrEqual(worst[depth], 1.34 * theory + allowance, $"깊이 {depth}: 고도 오차가 이론 상한을 넘었다");
                parts.Add($"깊이 {depth}(청크 {chunkCount[depth]}개 관측, 표본 {count[depth]}점): 최대 {worst[depth]:E3}m, 평균 {sum[depth] / count[depth]:E3}m, 이론 c²/(4R) {theory:E3}m 의 {worst[depth] / theory:F3}배");
            }
            Metric.Log("청크 레벨별 표면 고도 오차(실제 PlanetSurface 메시, 고도 " + string.Join("/", altitudes) + "m 에서 활성 청크마다 무작위 150점): " + string.Join(" | ", parts));
        }

        [Test]
        public void BuildingsStandStraightOnTheBigPlanet_AndTheirNormalsMatchTheMeshAndTheRadialDirection()
        {
            CreateTerrainWorld();
            Planet planet = world.Planet;
            PlanetSurface surface = planet.Surface;
            PlayerController p = world.SpawnPlayer(StartDirection);
            surface.Rebuild(Eye(p));
            TestWorld.Fund(world.Gm.Wallet, 50000, 50000);

            Vector3 up = p.transform.up;
            float worstBuilding = 0f, worstBase = 0f;
            double worstVsVertexNormal = 0, worstVsFlatNormal = 0;
            var cache = new MeshCache(surface);
            int placed = 0;
            for (int ring = 0; ring < 4; ring++)
            {
                for (int k = 0; k < 6; k++)
                {
                    Vector3 dir = world.Ring(up, 12f + ring * 14f, k * 60f + ring * 20f);
                    Placement pl = world.Gm.Buildings.EvaluateAt(planet.Center + dir * R, p.transform.forward, null, BuildingKind.Turret);
                    Assert.AreEqual(PlaceResult.Ok, pl.Result);
                    Building b = world.Gm.Buildings.Place(BuildingKind.Turret, pl);
                    Assert.IsNotNull(b);
                    placed++;
                    Vector3 radial = (b.transform.position - planet.Center).normalized;
                    worstBuilding = Mathf.Max(worstBuilding, SphereMath.AngleBetween(b.transform.up, radial));
                    worstBase = Mathf.Max(worstBase, Mathf.Abs((b.transform.position - planet.Center).magnitude - R));
                    Assert.AreSame(planet.transform, b.transform.parent);

                    // 그 지점 아래의 실제 청크 메시 법선과 비교: 셰이더가 쓰는 보간된 정점 법선, 평면 삼각형 자체의 법선
                    Vector3 localPos = planet.transform.InverseTransformPoint(b.transform.position);
                    Assert.IsTrue(cache.Trace(localPos.normalized, out MeshHit hit), "건물 아래 청크 삼각형을 못 찾았다");
                    V3d buildingUp = V3d.From(planet.transform.InverseTransformDirection(b.transform.up)).Normalized;
                    worstVsVertexNormal = Math.Max(worstVsVertexNormal, AngleDeg(buildingUp, hit.VertexNormal));
                    worstVsFlatNormal = Math.Max(worstVsFlatNormal, AngleDeg(buildingUp, hit.FlatNormal));
                }
            }
            Assert.Less(worstBuilding, 0.001f, "건물 위쪽이 반지름 방향과 맞는다");
            Assert.Less(worstBase, 0.002f, "건물 바닥이 분석 지면 위");
            Assert.Less(worstVsVertexNormal, 0.001, "건물 위쪽이 그 지점 메시의 (보간된) 법선과 맞는다");
            // 평면 삼각형 자체는 칸 한 변(깊이 8 약 2.3m)만큼 구에서 기운다: 외접원 반지름/R 라디안 이하(약 0.016°). 건물은 반지름 방향으로 서므로 이만큼 면 위에서 기울어 보일 수 있다.
            Assert.Less(worstVsFlatNormal, 0.03, "건물 위쪽과 평면 삼각형 법선의 차이는 칸 크기 / R 수준");
            Metric.Log($"건물 법선 정렬(6000m 행성, 건물 {placed}개): 건물 위쪽과 반지름 방향의 차이 최대 {worstBuilding:E2}°, 건물 위쪽과 그 지점 메시 보간 법선의 차이 최대 {worstVsVertexNormal:E2}°, 건물 위쪽과 평면 삼각형 법선의 차이 최대 {worstVsFlatNormal:E2}°, 건물 바닥 높이와 R 의 차이 최대 {worstBase:E2}m");
        }

        [Test]
        public void Altitude6000_TheWholeVisibleCapIsCovered_NoHolesOrTears()
        {
            CreateTerrainWorld();
            Planet planet = world.Planet;
            PlanetSurface surface = planet.Surface;
            Vector3 cam = planet.Center + StartDirection * (R + 6000f);

            surface.Rebuild(cam);

            Vector3 camLocal = planet.transform.InverseTransformPoint(cam);
            var rng = new System.Random(81);
            for (int i = 0; i < 6000; i++)
            {
                Vector3 d = ChunkTestUtil.RandomVisibleDirection(rng, camLocal);
                Assert.IsTrue(surface.TryFindCovering(d, out _), "고도 6000m 에서 구멍: " + d);
            }
            // 지평선(반각 60°) 가장자리까지 덮는다
            Vector3 camDir = camLocal.normalized;
            Vector3 side = Vector3.Cross(camDir, Vector3.up).normalized;
            for (int deg = 0; deg < 360; deg += 5)
            {
                Vector3 around = Quaternion.AngleAxis(deg, camDir) * side;
                Vector3 edge = Quaternion.AngleAxis(59.5f, Vector3.Cross(camDir, around)) * camDir; // 지평선 바로 안쪽
                Assert.IsTrue(surface.TryFindCovering(edge, out _), "지평선 가장자리 구멍: " + deg + "°");
            }

            SurfaceStats st = surface.Stats;
            Metric.Log($"청크 지표 고도 6000m: 활성 청크 {surface.ActiveCount}개 ({string.Join(", ", DepthCounts(surface))}), 삼각형 {surface.ActiveTriangleCount}개, 생성에 {st.UpdateMs:F2}ms (청크당 평균 {st.BuildMs / Math.Max(1, st.BuiltThisUpdate):F3}ms), 구멍 표본 6000개 + 지평선 72곳 중 0개");
        }

        [Test]
        public void WalkingAcrossTheSurface_StreamsWithinTheBudget_ReusesPooledChunks_AndNeverLeavesAHole()
        {
            CreateTerrainWorld();
            Planet planet = world.Planet;
            PlanetSurface surface = planet.Surface;
            PlayerController p = world.SpawnPlayer(StartDirection);
            surface.UpdateSurface(Eye(p), true);
            int budget = surface.Config.chunksPerFrame;
            int firstFill = surface.ActiveCount;

            const float dt = 1f / 60f;
            int maxNonUrgent = 0, maxUrgentAfterFirst = 0, holeSamples = 0, holes = 0, frames = 0, reselects = 0;
            double maxUpdateMs = 0, sumUpdateMs = 0;
            var rng = new System.Random(4);
            // 8m/s 로 150초 = 1200m 걷는다 (실제 걷기 속도)
            for (int f = 0; f < 9000; f++)
            {
                p.Step(dt, new Vector2(0f, 1f), false, 0f);
                surface.UpdateSurface(Eye(p), false);
                frames++;
                SurfaceStats st = surface.Stats;
                maxNonUrgent = Math.Max(maxNonUrgent, st.BuiltThisUpdate - st.UrgentThisUpdate);
                maxUrgentAfterFirst = Math.Max(maxUrgentAfterFirst, st.UrgentThisUpdate);
                maxUpdateMs = Math.Max(maxUpdateMs, st.UpdateMs);
                sumUpdateMs += st.UpdateMs;
                if (st.Reselected) reselects++;
                if (f % 30 == 0)
                {
                    Vector3 camLocal = planet.transform.InverseTransformPoint(Eye(p));
                    for (int i = 0; i < 12; i++)
                    {
                        holeSamples++;
                        if (!surface.TryFindCovering(ChunkTestUtil.RandomVisibleDirection(rng, camLocal), out _)) holes++;
                    }
                }
            }

            Assert.AreEqual(0, holes, "걷는 동안 구멍 없음");
            Assert.LessOrEqual(maxNonUrgent, budget, "구멍을 메우는 청크가 아닌 청크는 프레임당 예산 이하");
            Assert.AreEqual(0, maxUrgentAfterFirst, "걷는 동안에는 구멍이 새로 생기지 않는다");
            Assert.Greater(surface.Metrics.PoolReuses, 0, "내려간 청크의 GameObject/메시를 다시 쓴다(풀링)");
            Assert.Less(surface.ActiveCount, firstFill * 2, "활성 청크 수가 걷는 동안 불어나지 않는다");
            Metric.Log($"청크 걷기 스트리밍(8m/s, {frames}프레임 = 1200m): 첫 채움 {firstFill}개, 프레임당 최대 생성(구멍 아님) {maxNonUrgent}개(예산 {budget}), 총 생성 {surface.Metrics.ChunksBuilt}개 중 풀 재사용 {surface.Metrics.PoolReuses}개, " +
                       $"갱신 평균 {sumUpdateMs / frames:F4}ms / 최대 {maxUpdateMs:F3}ms, 쿼드트리 재선택 {reselects}회(선택 평균 {surface.Metrics.TotalSelectMs / Math.Max(1, surface.Metrics.Selections):F4}ms / 최대 {surface.Metrics.MaxSelectMs:F4}ms), 구멍 표본 {holeSamples}개 중 {holes}개");
        }

        /// <summary>프레임당 예산을 지키며 목표 청크가 전부 만들어질 때까지 갱신한다. 걸린 프레임 수</summary>
        static int SettleWithinBudget(PlanetSurface surface, PlayerController p, int maxFrames = 200)
        {
            for (int f = 1; f <= maxFrames; f++)
            {
                surface.UpdateSurface(Eye(p), false);
                if (surface.Stats.DesiredChunks == surface.ActiveCount && surface.Stats.MissingChunks == 0) return f;
            }
            return maxFrames;
        }

        /// <summary>
        /// 눈높이에서 선택한 청크는 재선택 거리(2m) 안에서 카메라가 위로 올라가도(점프 높이 2m, 약 1.9m 건물 위, 3인칭 카메라) 그 위치의 실제 지평선까지
        /// 덮어야 한다. 낮은 고도에서는 지평선이 높이에 가파르게 늘어(눈높이 1.65m 의 141m -> 2m 올라가면 209m) 옆으로 2m 움직이는 몫만 감안한
        /// 지평선 여유로는 지평선 바로 아래 띠가 빈다. 진짜 PlayerController 의 제자리 점프를 프레임마다 돌리며 PlanetSurface 의 2m 갱신 제한 그대로
        /// 현재 지평선 안쪽(여유 0) 표본의 구멍을 센다.
        /// </summary>
        [Test]
        public void Jumping_OnTheRealSurface_KeepsCoveringTheCurrentHorizon_WithTheTwoMeterReselectLimit()
        {
            CreateTerrainWorld();
            Planet planet = world.Planet;
            PlanetSurface surface = planet.Surface;
            PlayerController p = world.SpawnPlayer(StartDirection);
            surface.UpdateSurface(Eye(p), true);
            SettleWithinBudget(surface, p);
            Assert.AreEqual(surface.Stats.DesiredChunks, surface.ActiveCount);

            const float dt = 1f / 60f;
            var rng = new System.Random(19);
            int holeSamples = 0, holes = 0, frames = 0, reselects = 0, jumps = 0;
            float maxRise = 0f, groundEye = (Eye(p) - planet.Center).magnitude;
            double maxHorizonGain = 0;
            double eyeHorizon = ChunkLod.HorizonAngle(groundEye, R);
            for (int jump = 0; jump < 3; jump++)
            {
                p.Step(dt, Vector2.zero, true, 0f);
                jumps++;
                for (int f = 0; f < 240; f++)
                {
                    p.Step(dt, Vector2.zero, false, 0f);
                    surface.UpdateSurface(Eye(p), false);
                    frames++;
                    if (surface.Stats.Reselected) reselects++;
                    Vector3 camLocal = planet.transform.InverseTransformPoint(Eye(p));
                    maxRise = Mathf.Max(maxRise, camLocal.magnitude - groundEye);
                    maxHorizonGain = Math.Max(maxHorizonGain, ChunkLod.HorizonAngle(camLocal.magnitude, R) - eyeHorizon);
                    for (int i = 0; i < 80; i++)
                    {
                        holeSamples++;
                        // 여유 0: 지금 카메라의 실제 지평선 안쪽 어디든 활성 청크가 덮고 있어야 한다
                        if (!surface.TryFindCovering(ChunkTestUtil.RandomVisibleDirection(rng, camLocal, 0.0), out _)) holes++;
                    }
                    if (f > 10 && p.IsGrounded) break;
                }
            }

            Assert.Greater(maxRise, 1.5f, "점프로 카메라가 실제로 크게 올라갔어야 한다 (최대 " + maxRise + "m)");
            Assert.AreEqual(0, holes, "점프하는 동안 현재 지평선 안쪽에 구멍이 없다");
            Metric.Log($"점프 중 지표(제자리 점프 {jumps}번, {frames}프레임, 카메라 최대 상승 {maxRise:F3}m, 지평선 반각 증가 {maxHorizonGain:E3}rad = 지표 거리 {maxHorizonGain * R:F1}m, 재선택 {reselects}회, 2m 갱신 제한 그대로): " +
                       $"현재 지평선 안쪽(여유 0) 구멍 표본 {holeSamples}개 중 {holes}개, 활성 청크 {surface.ActiveCount}개");
        }

        [Test]
        public void TeleportingToTheOppositeSide_FillsImmediately_AndRetiresTheOldView()
        {
            CreateTerrainWorld();
            Planet planet = world.Planet;
            PlanetSurface surface = planet.Surface;
            PlayerController p = world.SpawnPlayer(StartDirection);
            surface.UpdateSurface(Eye(p), false); // 예산을 지켜도 첫 프레임은 보이는 영역의 구멍을 전부 메운다
            SettleWithinBudget(surface, p);
            Assert.AreEqual(surface.Stats.DesiredChunks, surface.ActiveCount);

            p.PlaceOnSurface(-StartDirection);
            surface.UpdateSurface(Eye(p), false);
            Assert.Greater(surface.Stats.UrgentThisUpdate, 0);
            Vector3 camLocal = planet.transform.InverseTransformPoint(Eye(p));
            var rng = new System.Random(3);
            for (int i = 0; i < 1500; i++) Assert.IsTrue(surface.TryFindCovering(ChunkTestUtil.RandomVisibleDirection(rng, camLocal), out _));
            Assert.IsFalse(surface.TryFindCovering(StartDirection, out _), "이전 시야(반대편)의 청크는 내려갔다");
            SurfaceStats teleport = surface.Stats;
            int settleFrames = SettleWithinBudget(surface, p);
            Assert.AreEqual(surface.Stats.DesiredChunks, surface.ActiveCount);
            Assert.Less(settleFrames, 60, "지평선 여유 구간의 청크도 예산(프레임당 4개) 안에서 곧 다 만들어진다");
            Metric.Log($"청크 순간이동(행성 반대편): 그 프레임에 {teleport.BuiltThisUpdate}개 즉시 생성 ({teleport.UpdateMs:F2}ms), 이전 시야 청크 {teleport.RetiredThisUpdate}개 내림, 활성 {surface.ActiveCount}개");
        }

        [UnityTest]
        public IEnumerator TheComponentFollowsTheMainCamera_ThroughLateUpdate()
        {
            CreateTerrainWorld();
            Planet planet = world.Planet;
            PlayerController p = world.SpawnPlayer(StartDirection);
            Camera cam = world.Camera;
            cam.transform.position = Eye(p);
            planet.Surface.ViewCamera = cam;

            yield return null;
            yield return null;
            Assert.Greater(planet.Surface.ActiveCount, 20, "메인 카메라 위치로 LateUpdate 에서 청크를 만든다");
            Vector3 camLocal = planet.transform.InverseTransformPoint(cam.transform.position);
            Assert.IsTrue(planet.Surface.TryFindCovering(camLocal.normalized, out ChunkId under));
            Assert.AreEqual(planet.Surface.Config.maxDepth, under.Depth, "카메라 바로 아래는 가장 잘게 쪼갠 청크");

            // 플레이어를 수 km(30°) 옮기면 카메라(PlayerCameraRig 가 플레이어를 따라간다)를 따라 청크가 새로 만들어지고, 이전 청크는 풀로 돌아간다
            Vector3 far = Quaternion.AngleAxis(30f, Vector3.Cross(p.transform.up, p.transform.forward)) * p.transform.up;
            p.PlaceOnSurface(far);
            for (int i = 0; i < 60; i++) yield return null;
            Vector3 farLocal = planet.transform.InverseTransformPoint(cam.transform.position).normalized;
            Assert.Greater(planet.Surface.Metrics.ChunksBuilt, 90, "새 자리의 청크를 새로 만들었다");
            Assert.IsTrue(planet.Surface.TryFindCovering(farLocal, out ChunkId there));
            Assert.AreEqual(planet.Surface.Config.maxDepth, there.Depth);
            Assert.Greater(planet.Surface.PooledCount + planet.Surface.Metrics.PoolReuses, 0,
                $"풀: {planet.Surface.PooledCount}, 재사용 {planet.Surface.Metrics.PoolReuses}, 활성 {planet.Surface.ActiveCount}, 생성 누계 {planet.Surface.Metrics.ChunksBuilt}, 마지막 갱신 내림 {planet.Surface.Stats.RetiredThisUpdate}, 목표 {planet.Surface.Stats.DesiredChunks}");
        }

        [Test]
        public void DisablingTheSurfaceInTheConfig_BuildsNothing_ButTheColliderStays()
        {
            world = TestWorld.Create(terrain: false);
            Planet planet = world.Planet;
            world.CreateCamera().transform.position = planet.Center + Vector3.up * (R + 1.65f);
            planet.Surface.UpdateSurface(world.Camera.transform.position, true);
            Assert.AreEqual(0, planet.Surface.ActiveCount);
            Assert.IsFalse(planet.Surface.Streaming);
            Physics.SyncTransforms();
            Assert.IsTrue(Physics.Raycast(new Ray(planet.Center + Vector3.up * (R + 10f), Vector3.down), out RaycastHit hit, 100f));
            Assert.That(hit.distance, Is.EqualTo(10f).Within(0.01f));
        }
    }
}
