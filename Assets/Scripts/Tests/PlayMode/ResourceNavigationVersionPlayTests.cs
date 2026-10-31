using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public sealed class ResourceNavigationVersionPlayTests
    {
        TestWorld world;
        [TearDown] public void Cleanup() => world?.Dispose();
        ResourceField Field => world.Gm.Resources;

        ResourceNode Find(ResourceKind kind)
        {
            var nodes = new List<ResourceNode>();
            for (int y=62; y<72; y++)
            for (int x=62; x<72; x++)
            {
                ResourceMath.GenerateCell(world.Config.resources, world.Planet.Radius,
                    new ChunkId(2, world.Config.resources.cellDepth, x, y), nodes);
                foreach (var node in nodes) if (node.Kind==kind) return node;
            }
            Assert.Fail("Seed must supply both wood and ore for availability invalidation.");
            return default;
        }

        void Make()
        {
            world=TestWorld.Create(c =>
            {
                c.resources.spawnClearRadius=0;
                c.resources.oreReserve=25;
                c.resources.treeRegrowSeconds=2;
                c.resources.oreRegrowSeconds=4;
                c.resources.obstacleCacheCells=2;
            }, withResources:true);
        }

        [Test]
        public void OrePartialGather_DoesNotInvalidate_AndDepletionInvalidatesOnlyItsCell()
        {
            Make(); var node=Find(ResourceKind.Ore);
            var handle=new ResourceHandle(world.Planet,node.Id);
            var far=new ChunkId(0,world.Config.resources.cellDepth,1,1);
            var before=Field.GetObstacleVersion(world.Planet,node.Id.Cell);
            var unrelated=Field.GetObstacleVersion(world.Planet,far);
            Assert.IsTrue(Field.TryGather(handle,out _));
            Assert.AreEqual(15,Field.Remaining(handle));
            Assert.AreEqual(before,Field.GetObstacleVersion(world.Planet,node.Id.Cell));
            Assert.IsTrue(Field.TryGather(handle,out _));
            Assert.AreEqual(before,Field.GetObstacleVersion(world.Planet,node.Id.Cell));
            Assert.IsTrue(Field.TryGather(handle,out _));
            Assert.AreEqual(0,Field.Remaining(handle));
            Assert.AreNotEqual(before,Field.GetObstacleVersion(world.Planet,node.Id.Cell));
            Assert.AreEqual(unrelated,Field.GetObstacleVersion(world.Planet,far));
        }

        [Test]
        public void DeadlinePoll_ObservesRegrowthWithoutAnEarlierNodeQueryOrWorldUpdate()
        {
            Make(); var node=Find(ResourceKind.Wood);
            var handle=new ResourceHandle(world.Planet,node.Id);
            world.Gm.SetPlayTime(100);
            Assert.IsTrue(Field.TryGather(handle,out _));
            var depleted=Field.GetObstacleVersion(world.Planet,node.Id.Cell);
            world.Gm.SetPlayTime(101.999);
            Assert.AreEqual(depleted,Field.GetObstacleVersion(world.Planet,node.Id.Cell));
            world.Gm.SetPlayTime(102);
            Assert.AreNotEqual(depleted,Field.GetObstacleVersion(world.Planet,node.Id.Cell),
                "Mover cache must notice regrowth even when it executes before the field Update.");
            Assert.IsTrue(Field.IsAvailable(handle));
        }

        [Test]
        public void VersionsAndPermanentClearance_SurviveGeometryEviction()
        {
            Make(); var node=Find(ResourceKind.Wood);
            var before=Field.GetObstacleVersion(world.Planet,node.Id.Cell);
            Vector3 point=world.Planet.transform.TransformPoint(node.LocalDirection*world.Planet.Radius);
            Field.ClearDisc(world.Planet,point,.1f);
            var cleared=Field.GetObstacleVersion(world.Planet,node.Id.Cell);
            Assert.AreNotEqual(before,cleared);
            var nodes=new List<ResourceNode>();
            for(int x=1;x<12;x++) Field.GetNodes(world.Planet,new ChunkId(0,world.Config.resources.cellDepth,x,1),nodes);
            Assert.LessOrEqual(Field.CachedCellCount,2);
            world.Gm.SetPlayTime(10000);
            Assert.AreEqual(cleared,Field.GetObstacleVersion(world.Planet,node.Id.Cell));
            Assert.IsFalse(Field.IsAvailable(new ResourceHandle(world.Planet,node.Id)));
            Assert.AreEqual(cleared,Field.GetObstacleVersion(world.Planet,node.Id.Cell));
        }

        [Test]
        public void BuildingStructureVersion_ChangesOnceForEachImmediateRegistrationRemoval()
        {
            world=TestWorld.Create();
            int before=Building.StructureVersion;
            var building=world.SpawnExtractor(Vector3.up,1,1);
            Assert.AreEqual(unchecked(before+1),Building.StructureVersion);
            building.Dismantle();
            Assert.AreEqual(unchecked(before+2),Building.StructureVersion);
            building.Dismantle();
            Assert.AreEqual(unchecked(before+2),Building.StructureVersion);
        }
    }
}
