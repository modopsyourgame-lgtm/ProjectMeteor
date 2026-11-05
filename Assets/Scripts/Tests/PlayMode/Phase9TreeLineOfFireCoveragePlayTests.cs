using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 9차 1단계 보강: <see cref="Phase9TreeLineOfFirePlayTests"/> 의 무작위 선분은 면 가운데 한 곳에서만 만들어서 큐브 구의 면 이음새 · 모서리, 칸 교체(이웃이 64곳을 넘게 오갈 때),
    /// 다른 셀 깊이(셀 크기), 아주 긴 선분을 보지 못한다. 색인판이 이런 곳에서도 8차 구현(<c>TreeBlocksSegmentLegacy</c>)과 색인 없는 전수 검사(<c>TreeBlocksSegmentReference</c>)와
    /// 같은 답을 내는지, 캐시 칸이 셀을 필요 이상으로 붙잡지 않는지(검토 반영) 본다.
    /// </summary>
    public sealed class Phase9TreeLineOfFireCoveragePlayTests
    {
        TestWorld world;
        ResourceField field;
        Vector3 anchor;
        Vector3 t1;
        [TearDown] public void Cleanup() => world?.Dispose();

        void Create(Action<GameConfig> tweak = null)
        {
            world = TestWorld.Create(c => { c.resources.spawnClearRadius = 0; c.planet.rotationSpeedDeg = 0; tweak?.Invoke(c); }, withResources: true);
            field = world.Gm.Resources;
            int depth = world.Config.resources.cellDepth, mid = 1 << (depth - 1);
            var nodes = new List<ResourceNode>();
            bool found = false;
            for (int x = mid - 2; x < mid + 8 && !found; x++)
                for (int y = mid - 2; y < mid + 8 && !found; y++)
                {
                    field.GetNodes(world.Planet, new ChunkId(2, depth, x, y), nodes);
                    foreach (ResourceNode node in nodes) if (node.Kind == ResourceKind.Wood) { anchor = node.LocalDirection; found = true; break; }
                }
            Assert.IsTrue(found, "시험장에 쓸 나무 (셀 깊이 " + depth + ")");
            SetAnchor(anchor);
        }

        void SetAnchor(Vector3 direction)
        {
            anchor = direction.normalized;
            t1 = Vector3.Cross(anchor, Mathf.Abs(anchor.y) < .9f ? Vector3.up : Vector3.right).normalized;
        }

        Vector3 Spot(System.Random random, float spread)
        {
            Vector3 d = world.Offset(anchor, (float)(random.NextDouble() * 2 - 1) * spread, t1);
            Vector3 t2 = Vector3.Cross(d, t1).normalized;
            return world.Offset(d, (float)(random.NextDouble() * 2 - 1) * spread, t2);
        }

        void Segment(System.Random random, float spread, float minLength, float maxLength, out Vector3 from, out Vector3 to)
        {
            Vector3 origin = Spot(random, spread);
            float length = minLength + (float)random.NextDouble() * (maxLength - minLength);
            float angle = (float)random.NextDouble() * Mathf.PI * 2f;
            Vector3 tangent = Vector3.Cross(origin, Mathf.Abs(origin.y) < .9f ? Vector3.up : Vector3.right).normalized;
            Vector3 side = Vector3.Cross(origin, tangent).normalized;
            Vector3 target = world.Offset(origin, length, tangent * Mathf.Cos(angle) + side * Mathf.Sin(angle));
            from = world.SurfacePoint(origin) + origin.normalized * (1f + (float)random.NextDouble() * 2f);
            to = world.SurfacePoint(target) + target.normalized * (.5f + (float)random.NextDouble() * 2f);
        }

        void MakeSegments(System.Random random, int count, float spread, float shortMax, float longMax, out Vector3[] from, out Vector3[] to)
        {
            from = new Vector3[count]; to = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                if ((i & 1) == 0) Segment(random, spread, 2f, shortMax, out from[i], out to[i]);
                else Segment(random, spread, shortMax, longMax, out from[i], out to[i]);
            }
        }

        // 세 판(색인판 · 8차 구현 · 전수 검사)이 모든 선분에서 같은 답을 내는지 보고, 막힌 선분 수를 돌려준다.
        int CheckAll(Vector3[] from, Vector3[] to)
        {
            int blocked = 0;
            for (int i = 0; i < from.Length; i++)
            {
                bool fast = field.TreeBlocksSegment(world.Planet, from[i], to[i]);
                bool reference = field.TreeBlocksSegmentReference(world.Planet, from[i], to[i]);
                Assert.AreEqual(reference, fast, "indexed vs full scan, segment " + i + " from " + from[i] + " to " + to[i]);
                bool legacy = field.TreeBlocksSegmentLegacy(world.Planet, from[i], to[i]);
                Assert.AreEqual(legacy, fast, "indexed vs the 8th-phase code (9c343aa), segment " + i + " from " + from[i] + " to " + to[i]);
                if (fast) blocked++;
            }
            return blocked;
        }

        // 면은 방향의 절댓값이 가장 큰 성분으로 갈리므로 이음새 = 두 성분의 절댓값이 같은 곳, 모서리 = 세 성분이 모두 같은 곳이다.
        [Test]
        public void IndexedCheck_MatchesTheFullScan_NearCubeFaceSeamsAndCorners()
        {
            Create();
            var anchors = new List<Vector3>();
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                    for (int sz = -1; sz <= 1; sz += 2) anchors.Add(new Vector3(sx, sy, sz));                 // 모서리 8
            for (int sa = -1; sa <= 1; sa += 2)
                for (int sb = -1; sb <= 1; sb += 2)
                {
                    anchors.Add(new Vector3(sa, sb, 0f)); anchors.Add(new Vector3(sa, 0f, sb)); anchors.Add(new Vector3(0f, sa, sb));            // 이음새 가운데 12
                    anchors.Add(new Vector3(sa, sb, .3f)); anchors.Add(new Vector3(sa, .3f, sb)); anchors.Add(new Vector3(.3f, sa, sb));         // 이음새 위 다른 높이 12
                }
            var random = new System.Random(4242);
            int blocked = 0, total = 0;
            foreach (Vector3 seam in anchors)
            {
                SetAnchor(seam);
                MakeSegments(random, 150, 120f, 30f, 160f, out Vector3[] from, out Vector3[] to);
                blocked += CheckAll(from, to); total += from.Length;
            }
            Metric.Log("[P9TREE] seams and corners: anchors=" + anchors.Count + " segments=" + total + " blocked=" + blocked + " clear=" + (total - blocked));
            Assert.Greater(blocked, 300, "양성 대조: 이음새 근처에도 나무에 막히는 선분이 실제로 있다");
            Assert.Greater(total - blocked, 300, "음성 대조");
        }

        [Test]
        public void IndexedCheck_MatchesTheFullScan_WhenMoreThan64NeighbourhoodsChurnTheCache()
        {
            Create();
            MakeSegments(new System.Random(99), 4000, 3000f, 40f, 300f, out Vector3[] from, out Vector3[] to);
            int builds = field.TreeSlotBuilds;
            int blocked = CheckAll(from, to);
            int rebuilt = field.TreeSlotBuilds - builds;
            Metric.Log("[P9TREE] churn: segments=" + from.Length + " blocked=" + blocked + " slotBuilds=" + rebuilt);
            Assert.Greater(rebuilt, 200, "양성 대조: 칸이 실제로 여러 번 교체됐다");
            Assert.Greater(blocked, 300); Assert.Less(blocked, from.Length - 300);
            CheckAll(from, to); // 캐시가 가득 찬 상태에서 한 번 더
        }

        // 검토 반영: 캐시에 넣지 않는 긴 선분(필요 반경 0.04 rad 초과)은 세 판이 같은 답을 내고, 캐시 칸이 붙잡는 셀 수에 영향을 주지 않는다.
        [Test]
        public void VeryLongSegments_SkipTheCache_AndAllThreeImplementationsAgree()
        {
            Create();
            MakeSegments(new System.Random(8), 120, 150f, 30f, 120f, out Vector3[] warm, out Vector3[] warmTo);
            CheckAll(warm, warmTo);
            int builds = field.TreeSlotBuilds, held = field.TreeSlotCellsHeld;
            long uncached = field.TreeUncachedChecks;
            Assert.AreEqual(0, uncached, "짧은 선분은 모두 캐시를 거친다");
            var random = new System.Random(18);
            var longFrom = new Vector3[16]; var longTo = new Vector3[16];
            for (int i = 0; i < longFrom.Length; i++) Segment(random, 600f, 800f, 2500f, out longFrom[i], out longTo[i]); // 선분 800~2500m: 필요 반경 0.067 rad 이상
            int blocked = CheckAll(longFrom, longTo);
            Metric.Log("[P9TREE] long segments: count=" + longFrom.Length + " blocked=" + blocked);
            Assert.AreEqual(longFrom.Length, field.TreeUncachedChecks - uncached, "긴 선분은 색인판이 전수판으로 보낸다");
            Assert.AreEqual(builds, field.TreeSlotBuilds, "긴 선분이 이웃 목록을 만들지 않는다");
            Assert.AreEqual(held, field.TreeSlotCellsHeld, "긴 선분이 캐시 칸에 셀을 더하지 않는다");
            Assert.Greater(blocked, 2, "양성 대조: 긴 선분 중에도 나무에 막히는 것이 있다");
        }

        [Test]
        public void NotANumberAndZeroLengthSegments_ReturnFalseInEveryImplementation()
        {
            Create();
            Vector3 p = world.SurfacePoint(anchor) + anchor * 1.5f;
            foreach (Vector3 q in new[] { p, new Vector3(float.NaN, 1f, 2f) })
            {
                Assert.IsFalse(field.TreeBlocksSegment(world.Planet, p, q));
                Assert.IsFalse(field.TreeBlocksSegmentReference(world.Planet, p, q));
                Assert.IsFalse(field.TreeBlocksSegmentLegacy(world.Planet, p, q));
            }
        }

        Vector3 GridSpot(float east, float north)
        {
            Vector3 d = world.Offset(anchor, east, t1);
            Vector3 t2 = Vector3.Cross(d, t1).normalized;
            return world.Offset(d, north, t2);
        }

        // 지표 위 direction 에서 t1 쪽으로 meters 만큼 가는 선분
        void Line(Vector3 direction, float meters, out Vector3 from, out Vector3 to)
        {
            Vector3 end = world.Offset(direction, meters, t1);
            from = world.SurfacePoint(direction) + direction.normalized * 1.7f;
            to = world.SurfacePoint(end) + end.normalized * 1.2f;
        }

        // 검토 반영: 큰 이웃을 담았던 칸이 작은 이웃으로 다시 쓰일 때 꼬리의 옛 지오메트리를 붙잡지 않고, Configure 가 칸의 참조를 모두 놓는다.
        [Test]
        public void SlotTailsAreCleared_AndConfigureReleasesEveryHeldCell()
        {
            Create();
            // 800m 간격 격자 8 x 8 = 64곳. 작은 선분(5m)의 칸 반지름은 약 122m, 큰 선분(450m)은 약 360m라 서로 겹치지 않는다.
            var spots = new Vector3[64];
            for (int i = 0; i < 8; i++)
                for (int j = 0; j < 8; j++) spots[i * 8 + j] = GridSpot((i - 3.5f) * 800f, (j - 3.5f) * 800f);
            Line(spots[0], 450f, out Vector3 bigFrom, out Vector3 bigTo);
            field.TreeBlocksSegment(world.Planet, bigFrom, bigTo);               // 0번 칸: 큰 이웃
            int bigCells = field.TreeSlotCellsUsed;
            Assert.Greater(bigCells, 60, "큰 이웃은 셀이 많다 (양성 대조)");
            for (int k = 1; k < 64; k++)
            {
                Line(spots[k], 5f, out Vector3 f, out Vector3 t);
                field.TreeBlocksSegment(world.Planet, f, t);                       // 나머지 63칸: 작은 이웃
            }
            Assert.AreEqual(64, field.TreeSlotBuilds, "서로 겹치지 않는 64곳이라 칸 64개가 모두 새로 만들어졌다");
            for (int k = 1; k < 64; k++)
            {
                Line(spots[k], 5f, out Vector3 f, out Vector3 t);
                field.TreeBlocksSegment(world.Planet, f, t);                       // 작은 칸을 다시 써서 0번 칸이 가장 오래 안 쓴 칸이 되게 한다
            }
            Assert.AreEqual(64, field.TreeSlotBuilds, "다시 물어도 칸을 새로 만들지 않는다");
            Vector3 fresh = GridSpot(400f - 3.5f * 800f, 400f - 3.5f * 800f);     // 0번 칸에서 약 566m, 다른 칸에서도 멀어 어느 칸에도 안 들어가는 곳
            Line(fresh, 5f, out Vector3 freshFrom, out Vector3 freshTo);
            field.TreeBlocksSegment(world.Planet, freshFrom, freshTo);
            Assert.AreEqual(65, field.TreeSlotBuilds, "새 곳이라 칸 하나가 교체됐다 (가장 오래 안 쓴 0번 칸)");
            // 이 단언이 칸 꼬리 비우기를 잡는다 (큰 이웃을 담았던 칸이 작은 이웃으로 바뀌면 쓰는 셀 수와 붙잡은 셀 수가 같아야 한다).
            // 2차 검토 지적: 바로 아래 있던 'Used < bigCells + 63 * 40' 은 어떤 경우에도 실패하지 않는 단언이라 지웠다.
            Assert.AreEqual(field.TreeSlotCellsUsed, field.TreeSlotCellsHeld, "칸이 쓰는 셀 수만 붙잡는다 (큰 이웃이 남긴 꼬리를 비운다)");
            // Configure 는 새 설정 객체로 호출하면 칸의 참조를 모두 놓는다
            world.Gm.Config.resources = JsonUtility.FromJson<ResourceConfig>(JsonUtility.ToJson(world.Gm.Config.resources));
            field.Configure(world.Gm);
            Assert.AreEqual(0, field.TreeSlotCellsHeld);
            Assert.AreEqual(0, field.TreeSlotCellsUsed);
        }

        [TestCase(6)]
        [TestCase(8)]
        public void IndexedCheck_MatchesTheFullScan_AtOtherCellDepths(int depth)
        {
            Create(c => c.resources.cellDepth = depth);
            MakeSegments(new System.Random(depth), 1500, 250f, 40f, 300f, out Vector3[] from, out Vector3[] to);
            int blocked = CheckAll(from, to);
            Metric.Log("[P9TREE] cellDepth " + depth + ": segments=" + from.Length + " blocked=" + blocked);
            Assert.Greater(blocked, 150, "양성 대조 (깊이 " + depth + ")");
            Assert.Less(blocked, from.Length - 150, "음성 대조 (깊이 " + depth + ")");
        }
    }
}
