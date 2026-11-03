using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 7차 3단계 (6차 독립 검사 H2): 지워진 원판(둥지 · 건물 · 낙하 구역)을 겹치는 셀마다 색인한다. 노드가 지워졌는지는 자기 셀의 원판만 보면 되므로,
    /// 둥지가 317개든 40개든 채집 홀드 중 TryPick 과 숲 스트리밍의 비용이 원판 수에 비례하지 않는다.
    /// (1) 색인한 결과가 전수 검사(옛 방식)와 정확히 같은가, (2) 멀리 있는 원판이 이 셀들의 검사 횟수를 늘리지 않는가를 본다.
    /// </summary>
    public sealed class Phase7ClearedDiscIndexPlayTests
    {
        TestWorld world;

        [TearDown]
        public void Cleanup()
        {
            world?.Dispose();
            world = null;
        }

        Dictionary<ResourceNodeId, ResourceNode> Snapshot(List<ChunkId> cells)
        {
            var result = new Dictionary<ResourceNodeId, ResourceNode>();
            var nodes = new List<ResourceNode>();
            foreach (ChunkId cell in cells)
            {
                world.Gm.Resources.GetNodes(world.Planet, cell, nodes);
                foreach (ResourceNode node in nodes) result[node.Id] = node;
            }
            return result;
        }

        static bool Within(Vector3 discDirection, float discRadius, ResourceNode node, float bodyRadius)
        {
            // The pre-index rule, written out again: every disc, no cells.
            double chord = 2.0 * Math.Sin(Math.Min(Math.PI, (discRadius + node.Radius) / bodyRadius) * .5);
            return (discDirection - node.LocalDirection).sqrMagnitude <= chord * chord;
        }

        [Test]
        public void IndexedClearing_RemovesExactlyTheNodesTheFullScanWould()
        {
            world = TestWorld.Create(c => c.planet.rotationSpeedDeg = 0, withResources: true);
            ResourceField field = world.Gm.Resources;
            CelestialBody body = world.Planet;
            float radius = body.Radius;
            Vector3 center = TestWorld.Dir(30, 20);
            var cells = new List<ChunkId>();
            ResourceMath.CellsInCap(center, 260f / radius, world.Config.resources.cellDepth, cells);
            Dictionary<ResourceNodeId, ResourceNode> before = Snapshot(cells);
            Assert.Greater(before.Count, 50, "the sample area has a forest to clear");

            var rng = new System.Random(11);
            var discs = new List<KeyValuePair<Vector3, float>>();
            for (int i = 0; i < 40; i++)
            {
                Vector3 hint = new Vector3((float)rng.NextDouble() - .5f, (float)rng.NextDouble() - .5f, (float)rng.NextDouble() - .5f);
                Vector3 direction = world.Offset(center, (float)(rng.NextDouble() * 240), hint);
                float discRadius = 2f + (float)rng.NextDouble() * 28f;
                Vector3 point = world.SurfacePoint(direction);
                field.ClearDisc(body, point, discRadius);
                Vector3 stored = body.transform.InverseTransformPoint(point).normalized;
                stored.Normalize();   // ResourceField.AddDisc normalizes once more: use the very same float operations as the field
                discs.Add(new KeyValuePair<Vector3, float>(stored, discRadius));
            }

            Dictionary<ResourceNodeId, ResourceNode> after = Snapshot(cells);
            int removed = 0;
            foreach (KeyValuePair<ResourceNodeId, ResourceNode> item in before)
            {
                bool cleared = false;
                foreach (KeyValuePair<Vector3, float> disc in discs)
                    if (Within(disc.Key, disc.Value, item.Value, radius)) { cleared = true; break; }
                Assert.AreEqual(!cleared, after.ContainsKey(item.Key), "node " + item.Key.Cell + "/" + item.Key.Slot + " is cleared exactly when a disc covers it");
                if (cleared) removed++;
            }
            foreach (ResourceNodeId id in after.Keys) Assert.IsTrue(before.ContainsKey(id), "clearing never adds a node");
            Assert.Greater(removed, 5, "the discs removed a meaningful number of nodes");
            Metric.Log("[P7DISCINDEX] cells=" + cells.Count + " nodesBefore=" + before.Count + " removedByForty=" + removed + " allMatchTheFullScan");
        }

        [Test]
        public void DiscsFarAway_DoNotAddChecksForTheseCells()
        {
            world = TestWorld.Create(c => c.planet.rotationSpeedDeg = 0, withResources: true);
            ResourceField field = world.Gm.Resources;
            CelestialBody body = world.Planet;
            Vector3 center = TestWorld.Dir(30, 20);
            var cells = new List<ChunkId>();
            ResourceMath.CellsInCap(center, 260f / body.Radius, world.Config.resources.cellDepth, cells);
            Snapshot(cells);   // warm the geometry cache so the passes below are comparable

            // A few discs inside the sample first: with no disc in these cells the check count would be 0 either way and 'unchanged' would prove nothing.
            for (int i = 0; i < 6; i++) field.ClearDisc(body, world.SurfacePoint(world.Offset(center, 20f + i * 25f, Vector3.forward)), 6f);
            long start = field.ClearedDiscChecks;
            Dictionary<ResourceNodeId, ResourceNode> pass = Snapshot(cells);
            long perPass = field.ClearedDiscChecks - start;
            Assert.Greater(perPass, 0, "the sample really consults the discs near it");
            int discsBefore = field.ClearedDiscCount(body);

            Vector3 axis = Vector3.Cross(center, Vector3.up).normalized;
            for (int i = 0; i < 300; i++)
            {
                Vector3 direction = Quaternion.AngleAxis(25f + i * 0.4f, axis) * center;   // 2.6 km and farther: nowhere near the 260 m sample
                field.ClearDisc(body, world.SurfacePoint(direction), 3f);
            }
            Assert.AreEqual(discsBefore + 300, field.ClearedDiscCount(body), "the far discs are registered");

            start = field.ClearedDiscChecks;
            Dictionary<ResourceNodeId, ResourceNode> again = Snapshot(cells);
            long perPassAfter = field.ClearedDiscChecks - start;
            Assert.AreEqual(pass.Count, again.Count, "far discs change nothing here");
            Assert.AreEqual(perPass, perPassAfter, "300 discs elsewhere add no checks for the nodes of these cells");
            Metric.Log("[P7DISCINDEX] checksPerPass=" + perPass + " with " + discsBefore + " discs, " + perPassAfter + " with " + (discsBefore + 300) + " discs; nodes=" + pass.Count);
        }
    }
}
