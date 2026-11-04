using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 9차 1단계 보강: <see cref="Phase9TreeLineOfFirePlayTests"/> 의 무작위 선분은 면 가운데 한 곳에서만 만들어서 큐브 구의 면 이음새 · 모서리, 칸 교체(이웃이 64곳을 넘게 오갈 때),
    /// 다른 셀 깊이(셀 크기)를 보지 못한다. 색인판이 이런 곳에서도 색인 없는 전수 검사(<c>TreeBlocksSegmentReference</c>)와 같은 답을 내는지 본다.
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

        int CheckAll(Vector3[] from, Vector3[] to)
        {
            int blocked = 0;
            for (int i = 0; i < from.Length; i++)
            {
                bool fast = field.TreeBlocksSegment(world.Planet, from[i], to[i]);
                bool reference = field.TreeBlocksSegmentReference(world.Planet, from[i], to[i]);
                Assert.AreEqual(reference, fast, "indexed vs full scan, segment " + i + " from " + from[i] + " to " + to[i]);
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
