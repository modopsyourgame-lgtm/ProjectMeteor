using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 9차 1단계: 나무 가림 검사의 색인판(셀별 경계구 + 노드 경계 + 여러 칸 이웃 캐시)이 색인 없는 전수 검사와 같은 답을 내는지,
    /// 방어 시설 여럿이 번갈아 물어도 이웃 목록을 다시 쓰는지, 정상 상태에서 관리 힙을 늘리지 않는지 본다.
    /// 성능 한도는 두지 않는다(프레임 시간 비교는 Phase5CombatPerfPlayTests 의 몫이고 호출당 시간은 [METRIC] 으로만 남긴다).
    /// </summary>
    public sealed class Phase9TreeLineOfFirePlayTests
    {
        TestWorld world;
        ResourceField field;
        Vector3 anchor;
        Vector3 t1;
        [TearDown] public void Cleanup() => world?.Dispose();

        void Create()
        {
            world = TestWorld.Create(c => { c.resources.spawnClearRadius = 0; c.planet.rotationSpeedDeg = 0; }, withResources: true);
            field = world.Gm.Resources;
            // 나무가 있는 셀 하나를 찾아 그 둘레를 시험장으로 쓴다(8차 시험과 같은 방법).
            var nodes = new List<ResourceNode>();
            bool found = false;
            for (int x = 62; x < 72 && !found; x++)
                for (int y = 62; y < 72 && !found; y++)
                {
                    field.GetNodes(world.Planet, new ChunkId(2, world.Config.resources.cellDepth, x, y), nodes);
                    foreach (ResourceNode node in nodes) if (node.Kind == ResourceKind.Wood) { anchor = node.LocalDirection; found = true; break; }
                }
            Assert.IsTrue(found, "시험장에 쓸 나무");
            t1 = Vector3.Cross(anchor, Mathf.Abs(anchor.y) < .9f ? Vector3.up : Vector3.right).normalized;
        }

        // 시험장 안의 한 점(천체 로컬 방향). 시험장 한 변은 2*spread 미터다.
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

        // 짧은 선분(2~shortMax m)과 긴 선분(shortMax~longMax m)을 번갈아 만든다. 한 목록을 여러 번 쓰려고 한 번에 만들어 둔다.
        void MakeSegments(System.Random random, int count, float spread, float shortMax, float longMax, out Vector3[] from, out Vector3[] to)
        {
            from = new Vector3[count]; to = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                if ((i & 1) == 0) Segment(random, spread, 2f, shortMax, out from[i], out to[i]);
                else Segment(random, spread, shortMax, longMax, out from[i], out to[i]);
            }
        }

        // 색인판과 전수 검사가 모든 선분에서 같은 답을 내는지 보고, 막힌 선분 수를 돌려준다. result 가 있으면 선분별 답을 담는다.
        int CheckAll(Vector3[] from, Vector3[] to, bool[] result)
        {
            int blocked = 0;
            for (int i = 0; i < from.Length; i++)
            {
                bool fast = field.TreeBlocksSegment(world.Planet, from[i], to[i]);
                bool reference = field.TreeBlocksSegmentReference(world.Planet, from[i], to[i]);
                Assert.AreEqual(reference, fast, "indexed vs full scan, segment " + i + " from " + from[i] + " to " + to[i]);
                bool legacy = field.TreeBlocksSegmentLegacy(world.Planet, from[i], to[i]);
                Assert.AreEqual(legacy, fast, "indexed vs the 8th-phase code (9c343aa), segment " + i + " from " + from[i] + " to " + to[i]);
                if (result != null) result[i] = fast;
                if (fast) blocked++;
            }
            return blocked;
        }

        [Test]
        public void IndexedCheck_MatchesTheFullScan_OnRandomSegmentsOfEveryLength_AndAfterTreesAreCleared()
        {
            Create();
            MakeSegments(new System.Random(20261105), 3000, 250f, 40f, 300f, out Vector3[] from, out Vector3[] to);
            var before = new bool[from.Length];
            int blocked = CheckAll(from, to, before);
            int clear = from.Length - blocked;
            Assert.Greater(blocked, 300, "양성 대조: 나무에 막히는 선분이 실제로 많이 들어 있다");
            Assert.Greater(clear, 300, "음성 대조: 막히지 않는 선분도 실제로 많이 들어 있다");
            Metric.Log("[P9TREE] segments=" + from.Length + " blocked=" + blocked + " clear=" + clear + " slotBuilds=" + field.TreeSlotBuilds);

            // 나무가 지워지면(핵 · 건물 · 낙하 구역의 원판) 같은 선분의 답이 바뀐다. 색인은 노드 상태를 저장하지 않으므로 전수 검사와 계속 같아야 한다.
            var random = new System.Random(31);
            for (int i = 0; i < 30; i++) field.ClearDisc(world.Planet, world.SurfacePoint(Spot(random, 220f)), 25f);
            var after = new bool[from.Length];
            int blockedAfter = CheckAll(from, to, after);
            for (int i = 0; i < from.Length; i++)
                if (after[i]) Assert.IsTrue(before[i], "나무를 지웠는데 막히지 않던 선분 " + i + " 가 새로 막혔다");
            Assert.Less(blockedAfter, blocked, "지운 뒤에는 막히는 선분이 줄었다");
            Metric.Log("[P9TREE] after clearing 30 discs: blocked " + blocked + " -> " + blockedAfter);
        }

        [Test]
        public void IndexedCheck_FollowsAConfigureWithADifferentForest()
        {
            Create();
            MakeSegments(new System.Random(77), 1000, 200f, 60f, 200f, out Vector3[] from, out Vector3[] to);
            var before = new bool[from.Length];
            CheckAll(from, to, before);
            // 같은 설정 객체로는 Configure 가 아무것도 하지 않으므로 새 객체로 바꿔 지오메트리 캐시와 이웃 목록을 비운다(씨앗이 다르면 나무 위치가 모두 다르다).
            world.Gm.Config.resources = JsonUtility.FromJson<ResourceConfig>(JsonUtility.ToJson(world.Gm.Config.resources));
            world.Gm.Config.resources.seed += 1234;
            field.Configure(world.Gm);
            var after = new bool[from.Length];
            CheckAll(from, to, after);
            int differences = 0;
            for (int i = 0; i < from.Length; i++) if (before[i] != after[i]) differences++;
            Assert.Greater(differences, from.Length / 20, "양성 대조: 숲이 바뀌었으니 같은 선분의 답도 상당수 달라진다");
        }

        [Test]
        public void DefenseBuildingsAskingInTurn_ReuseTheirNeighbourhoods()
        {
            Create();
            var random = new System.Random(5);
            const int Origins = 12, Targets = 8;
            var origins = new Vector3[Origins];
            for (int i = 0; i < Origins; i++) origins[i] = Spot(random, 250f);
            var targets = new Vector3[Origins, Targets];
            for (int i = 0; i < Origins; i++)
                for (int j = 0; j < Targets; j++)
                {
                    float angle = (float)(random.NextDouble() * Math.PI * 2);
                    Vector3 side = Vector3.Cross(origins[i], t1).normalized;
                    targets[i, j] = world.Offset(origins[i], 20f + (float)random.NextDouble() * 130f, t1 * Mathf.Cos(angle) + side * Mathf.Sin(angle));
                }
            void Round()
            {
                // 방어 시설마다 자기 후보 표적을 차례로 묻고 시설이 바뀌는 순서로 돈다(게임의 틱 순서와 같은 모양).
                for (int i = 0; i < Origins; i++)
                    for (int j = 0; j < Targets; j++)
                        field.TreeBlocksSegment(world.Planet, world.SurfacePoint(origins[i]) + origins[i].normalized * 1.7f, world.SurfacePoint(targets[i, j]) + targets[i, j].normalized);
            }
            Round(); Round();
            int builds = field.TreeSlotBuilds; long checks = field.TreeSegmentChecks;
            for (int r = 0; r < 20; r++) Round();
            Metric.Log("[P9TREE] slot builds after 2 warm-up rounds of " + (Origins * Targets) + " segments: " + builds);
            Assert.AreEqual(builds, field.TreeSlotBuilds, "워밍업 뒤에는 이웃 목록을 새로 만들지 않는다 (12개 시설 x 8개 표적, 20번 더 돎)");
            Assert.AreEqual(checks + 20L * Origins * Targets, field.TreeSegmentChecks);
            Assert.Less(builds, Origins * Targets, "칸 하나를 여러 표적이 나눠 쓴다");
        }

        [Test]
        public void SteadyStateChecks_DoNotGrowTheManagedHeap_AndTheCostPerCheckIsLogged()
        {
            Create();
            var random = new System.Random(9);
            const int Count = 64;
            var froms = new Vector3[Count]; var tos = new Vector3[Count];
            for (int i = 0; i < Count; i++) Segment(random, 200f, 10f, 150f, out froms[i], out tos[i]);
            for (int pass = 0; pass < 3; pass++) for (int i = 0; i < Count; i++) field.TreeBlocksSegment(world.Planet, froms[i], tos[i]);
            // 대조군: 알려진 할당(1KB 배열 200개)은 잡혀야 한다.
            long control = 0;
            for (int attempt = 0; attempt < 5 && control < 150 * 1024; attempt++)
            {
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                long before = GC.GetTotalMemory(false);
                var keep = new byte[200][];
                for (int i = 0; i < keep.Length; i++) keep[i] = new byte[1024];
                control = GC.GetTotalMemory(false) - before; GC.KeepAlive(keep);
            }
            Assert.GreaterOrEqual(control, 150 * 1024, "측정 도구 대조군");
            long growth = long.MaxValue;
            for (int attempt = 0; attempt < 5 && growth > 4096; attempt++)
            {
                int collections = GC.CollectionCount(0);
                long before = GC.GetTotalMemory(false);
                for (int pass = 0; pass < 100; pass++) for (int i = 0; i < Count; i++) field.TreeBlocksSegment(world.Planet, froms[i], tos[i]);
                growth = GC.GetTotalMemory(false) - before;
                if (GC.CollectionCount(0) != collections) growth = long.MaxValue; // 측정 도중 수집이 있었으면 버린다
            }
            Assert.LessOrEqual(growth, 4096, "6400번 검사 동안 관리 힙 증가 바이트");
            var watch = Stopwatch.StartNew();
            for (int pass = 0; pass < 200; pass++) for (int i = 0; i < Count; i++) field.TreeBlocksSegment(world.Planet, froms[i], tos[i]);
            double micro = watch.Elapsed.TotalMilliseconds * 1000.0 / (200 * Count);
            watch.Restart();
            for (int pass = 0; pass < 20; pass++) for (int i = 0; i < Count; i++) field.TreeBlocksSegmentReference(world.Planet, froms[i], tos[i]);
            double referenceMicro = watch.Elapsed.TotalMilliseconds * 1000.0 / (20 * Count);
            watch.Restart();
            for (int pass = 0; pass < 20; pass++) for (int i = 0; i < Count; i++) field.TreeBlocksSegmentLegacy(world.Planet, froms[i], tos[i]);
            double legacyMicro = watch.Elapsed.TotalMilliseconds * 1000.0 / (20 * Count);
            Metric.Log("[P9TREE] cost per check: indexed " + micro.ToString("F2", CultureInfo.InvariantCulture) + "us, 8th-phase code "
                + legacyMicro.ToString("F2", CultureInfo.InvariantCulture) + "us, full scan "
                + referenceMicro.ToString("F2", CultureInfo.InvariantCulture) + "us; heap growth " + growth + "B over 6400 checks");
        }
    }
}
