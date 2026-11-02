using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    public class ResourceFieldPlayTests
    {
        TestWorld world;
        ResourceField Field => world.Gm.Resources;
        ResourceConfig Config => world.Config.resources;

        [TearDown]
        public void TearDown() => world?.Dispose();

        void Make(Action<ResourceConfig> configure = null, bool asteroids = false)
        {
            world = TestWorld.Create(c =>
            {
                c.resources.spawnClearRadius = 0f;
                configure?.Invoke(c.resources);
                c.planet.rotationSpeedDeg = 0f;
            }, asteroids: asteroids, withResources: true);
            Assert.IsNotNull(Field);
        }

        // 원시 배치만 조회한다. 필드의 geometry/cache를 만들기 전에 건물 제거 훅을 시험할 수 있다.
        ResourceNode FindRawNode(ResourceKind kind)
        {
            var nodes = new List<ResourceNode>();
            for (int y = 62; y < 72; y++)
            for (int x = 62; x < 72; x++)
            {
                ResourceMath.GenerateCell(Config, world.Planet.Radius, new ChunkId(2, Config.cellDepth, x, y), nodes);
                foreach (ResourceNode node in nodes) if (node.Kind == kind) return node;
            }
            Assert.Fail("고정 seed의 +Y 표본에 " + kind + " 노드가 필요하다");
            return default;
        }

        ResourceHandle Handle(ResourceNode node) => new ResourceHandle(world.Planet, node.Id);
        static Vector3 Position(CelestialBody body, ResourceNode node) => body.transform.TransformPoint(node.LocalDirection * body.Radius);
        Vector3 Position(ResourceNode node) => Position(world.Planet, node);

        static bool Contains(List<ResourceNode> nodes, ResourceNodeId id)
        {
            foreach (ResourceNode node in nodes) if (node.Id == id) return true;
            return false;
        }

        void Settle(CelestialBody body, Vector3 position)
        {
            for (int i = 0; i < 1500; i++)
            {
                Field.UpdateStreaming(body, position);
                Assert.LessOrEqual(Field.BuiltLastFrame + Field.RetiredLastFrame, Config.cellsPerFrame);
                if (Field.BuiltLastFrame + Field.RetiredLastFrame == 0) return;
            }
            Assert.Fail("스트리밍이 1500번 이내에 안정되어야 한다");
        }

        [Test]
        public void Resources_AreOptInForLegacyFixtures_AndDoNotConsumeTheGameRng()
        {
            world = TestWorld.Create();
            Assert.IsNull(world.Gm.Resources);
            var expected = new int[32];
            for (int i = 0; i < expected.Length; i++) expected[i] = world.Gm.Rng.Next();
            world.Dispose();
            world = null;
            Make();
            ResourceNode node = FindRawNode(ResourceKind.Wood);
            Field.UpdateStreaming(world.Planet, Position(node));
            Assert.IsTrue(Field.TryGather(Handle(node), out _));
            var obstacles = new List<ResourceObstacle>();
            Field.QueryObstacles(world.Planet, Position(node), 80f, obstacles);
            for (int i = 0; i < expected.Length; i++) Assert.AreEqual(expected[i], world.Gm.Rng.Next(), "웨이브 RNG 순서 " + i);
        }

        [Test]
        public void Gather_PaysOnlyTheCorrectComponent_AndTheFinalOreHitPaysOnlyItsRemainder()
        {
            Make(c => c.oreReserve = 25);
            ResourceNode tree = FindRawNode(ResourceKind.Wood), ore = FindRawNode(ResourceKind.Ore);
            ResourceHandle treeHandle = Handle(tree), oreHandle = Handle(ore);
            world.SetFunds(7, 11);
            Assert.AreEqual(20, Field.Remaining(treeHandle));
            Assert.AreEqual(25, Field.Remaining(oreHandle));
            Assert.IsTrue(Field.TryGather(treeHandle, out ResourceCost gained));
            Assert.AreEqual(new ResourceCost(20, 0), gained);
            Assert.AreEqual(new ResourceCost(27, 11), world.Gm.Wallet.Balance);
            Assert.AreEqual(0, Field.Remaining(treeHandle));
            Assert.IsFalse(Field.TryGather(treeHandle, out gained));
            Assert.AreEqual(ResourceCost.Zero, gained);
            int[] paid = { 10, 10, 5 }, remaining = { 15, 5, 0 };
            for (int i = 0; i < paid.Length; i++)
            {
                Assert.IsTrue(Field.TryGather(oreHandle, out gained));
                Assert.AreEqual(new ResourceCost(0, paid[i]), gained);
                Assert.AreEqual(remaining[i], Field.Remaining(oreHandle));
                Assert.AreEqual(i < 2, Field.IsAvailable(oreHandle));
            }
            Assert.AreEqual(new ResourceCost(27, 36), world.Gm.Wallet.Balance);
            Assert.AreEqual(45, world.Gm.Stats.ResourcesCollected);
            var nodes = new List<ResourceNode>();
            Field.GetNodes(world.Planet, ore.Id.Cell, nodes);
            Assert.IsFalse(Contains(nodes, ore.Id), "완전히 소모한 노드는 가용 조회에서 빠진다");
            Assert.IsFalse(Field.TryGather(new ResourceHandle(world.Planet, new ResourceNodeId(ore.Id.Cell, int.MaxValue)), out gained));
            Assert.AreEqual(ResourceCost.Zero, gained);
            Assert.AreEqual(new ResourceCost(27, 36), world.Gm.Wallet.Balance);
        }

        [Test]
        public void Regrowth_UsesSeparateExactPlayTimeDeadlines_AndConfigurePreservesDepletion()
        {
            Make(c => { c.treeRegrowSeconds = 2; c.oreRegrowSeconds = 4; c.oreReserve = 25; });
            ResourceHandle tree = Handle(FindRawNode(ResourceKind.Wood)), ore = Handle(FindRawNode(ResourceKind.Ore));
            world.Gm.SetPlayTime(100);
            Assert.IsTrue(Field.TryGather(tree, out _));
            for (int i = 0; i < 3; i++) Assert.IsTrue(Field.TryGather(ore, out _));
            Field.Configure(world.Gm);
            Field.Configure(world.Gm);
            Assert.AreEqual(0, Field.Remaining(tree));
            Assert.AreEqual(0, Field.Remaining(ore));
            world.Gm.SetPlayTime(101.99999);
            Assert.IsFalse(Field.IsAvailable(tree));
            Assert.IsFalse(Field.IsAvailable(ore));
            world.Gm.SetPlayTime(102);
            Assert.IsTrue(Field.IsAvailable(tree));
            Assert.AreEqual(20, Field.Remaining(tree));
            Assert.IsFalse(Field.IsAvailable(ore));
            world.Gm.SetPlayTime(103.99999);
            Assert.IsFalse(Field.IsAvailable(ore));
            world.Gm.SetPlayTime(104);
            Assert.IsTrue(Field.IsAvailable(ore));
            Assert.AreEqual(25, Field.Remaining(ore));
        }

        [TestCase(1)]
        [TestCase(64)]
        public void Regrowth_FollowsSimulationGameSecondsAtBothTimeMultipliers(int multiplier)
        {
            Make(c => c.treeRegrowSeconds = 2f);
            ResourceHandle handle = Handle(FindRawNode(ResourceKind.Wood));
            Assert.IsTrue(Field.TryGather(handle, out _));
            world.UseMultiplier(multiplier);
            world.RunSimFrames(1, 1.25f / multiplier);
            Assert.That(world.Gm.PlayTime, Is.EqualTo(1.25).Within(1e-4));
            Assert.IsFalse(Field.IsAvailable(handle));
            world.RunSimFrames(1, 1.25f / multiplier);
            Assert.That(world.Gm.PlayTime, Is.EqualTo(2.5).Within(1e-4));
            Assert.IsTrue(Field.IsAvailable(handle));
            Assert.AreEqual(20, Field.Remaining(handle));
            Assert.AreEqual(20, world.Gm.Stats.ResourcesCollected, "재생 자체는 지급하지 않는다");
        }

        [Test]
        public void GameOver_StopsPlayTimeRegrowthAndGathering()
        {
            Make(c => c.treeRegrowSeconds = 2f);
            ResourceHandle handle = Handle(FindRawNode(ResourceKind.Wood));
            Assert.IsTrue(Field.TryGather(handle, out _));
            ResourceCost before = world.Gm.Wallet.Balance;
            world.Planet.SetLife(0);
            Assert.AreEqual(GameState.GameOver, world.Gm.State);
            double beforeTime = world.Gm.PlayTime;
            world.UseMultiplier(64);
            world.RunSimFrames(60, 1f / 60f);
            Assert.AreEqual(beforeTime, world.Gm.PlayTime);
            Assert.IsFalse(Field.IsAvailable(handle));
            world.Gm.SetPlayTime(1000);
            Field.SimStep(1f);
            Assert.IsFalse(Field.IsAvailable(handle), "시간을 시험에서 강제로 옮겨도 GameOver는 재생하지 않는다");
            Assert.IsFalse(Field.TryGather(handle, out ResourceCost gained));
            Assert.AreEqual(ResourceCost.Zero, gained);
            Assert.AreEqual(before, world.Gm.Wallet.Balance);
            Assert.AreEqual(20, world.Gm.Stats.ResourcesCollected);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ActualBuildingEnable_PermanentlyClearsItsFootprintWithoutHarvestReward_InNewOrLoadedCells(bool loadedBefore)
        {
            Make(c => c.viewRadius = 80f);
            ResourceNode node = FindRawNode(ResourceKind.Wood);
            if (loadedBefore) Settle(world.Planet, Position(node));
            else { Assert.AreEqual(0, Field.LoadedCellCount); Assert.AreEqual(0, Field.CachedCellCount); }
            world.SetFunds(1000, 1000);
            Placement placement = world.Gm.Buildings.EvaluateAt(world.Planet, Position(node), Vector3.forward, null, BuildingKind.Turret);
            Assert.IsTrue(placement.IsValid, placement.Result.ToString());
            Building building = world.Gm.Buildings.Place(BuildingKind.Turret, placement);
            Assert.IsNotNull(building);
            Assert.AreEqual(new ResourceCost(783, 349), world.Gm.Wallet.Balance, "새 기본 터렛217나무/651광석만 지불하고 노드 보상은 없다");
            Assert.AreEqual(0, world.Gm.Stats.ResourcesCollected);
            Assert.IsFalse(Field.IsAvailable(Handle(node)));
            Assert.AreEqual(0, Field.Remaining(Handle(node)));
            building.Break();
            Settle(world.Planet, world.SurfacePoint(Vector3.forward));
            world.Gm.SetPlayTime(1000000);
            Settle(world.Planet, Position(node));
            var nodes = new List<ResourceNode>();
            Field.GetNodes(world.Planet, node.Id.Cell, nodes);
            Assert.IsFalse(Contains(nodes, node.Id), "건물을 부수고 링을 다시 로드해도 영구 제거는 유지된다");
            Assert.IsFalse(Field.TryGather(Handle(node), out ResourceCost gained));
            Assert.AreEqual(ResourceCost.Zero, gained);
            Assert.AreEqual(new ResourceCost(783, 349), world.Gm.Wallet.Balance);
            Assert.AreEqual(0, world.Gm.Stats.ResourcesCollected);
        }

        [Test]
        public void OffRingObstacles_ApplyHarvestRegrowthAndPermanentRemoval_AfterGeometryCacheEviction()
        {
            Make(c => { c.viewRadius = 80f; c.obstacleCacheCells = 4; });
            Settle(world.Planet, world.SurfacePoint(Vector3.forward));
            int loaded = Field.LoadedCellCount;
            ResourceNode node = FindRawNode(ResourceKind.Wood);
            ResourceHandle handle = Handle(node);
            var obstacles = new List<ResourceObstacle>();
            Field.QueryObstacles(world.Planet, Position(node), .2f, obstacles);
            Assert.AreEqual(1, obstacles.Count, "링 밖의 한 노드를 해석적으로 조회한다");
            Assert.That(Vector3.Distance(node.LocalDirection, obstacles[0].LocalDirection), Is.LessThan(1e-6f));
            Assert.IsTrue(Field.TryGather(handle, out ResourceCost gained));
            Assert.AreEqual(new ResourceCost(20, 0), gained);
            var nodes = new List<ResourceNode>();
            for (int i = 0; i < 20; i++) Field.GetNodes(world.Planet, new ChunkId(0, 7, 10 + i, 10), nodes);
            Assert.LessOrEqual(Field.CachedCellCount, 4);
            Assert.AreEqual(loaded, Field.LoadedCellCount, "장애물 조회는 렌더 링을 바꾸지 않는다");
            Field.QueryObstacles(world.Planet, Position(node), .2f, obstacles);
            Assert.IsEmpty(obstacles, "불변 배치를 다시 생성해도 고갈 상태는 남아 있다");
            world.Gm.SetPlayTime(300);
            Field.QueryObstacles(world.Planet, Position(node), .2f, obstacles);
            Assert.AreEqual(1, obstacles.Count, "정확한 게임시간300초에 장애물도 돌아온다");
            Field.ClearDisc(world.Planet, Position(node), .1f);
            world.Gm.SetPlayTime(1000000);
            Field.QueryObstacles(world.Planet, Position(node), .2f, obstacles);
            Assert.IsEmpty(obstacles);
            Assert.AreEqual(20, world.Gm.Stats.ResourcesCollected, "영구 제거와 재생에는 보상이 없다");
        }

        [Test]
        public void Streaming_SharesTheExactTwoCellBudgetAcrossRetireAndBuild_OverA1200MeterWalk_WithoutNodeObjects()
        {
            Make(c => { c.viewRadius = 120; c.maxLoadedNodes = 2000; });
            int objectsBefore = Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            int collidersBefore = Object.FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            int managerChildrenBefore = Field.transform.childCount;
            Vector3 start = Vector3.up;
            Field.UpdateStreaming(world.Planet, world.SurfacePoint(start));
            Assert.AreEqual(2, Field.BuiltLastFrame);
            Assert.AreEqual(0, Field.RetiredLastFrame);
            Assert.AreEqual(2, Field.LoadedCellCount);
            Settle(world.Planet, world.SurfacePoint(start));
            var wanted = new List<ChunkId>();
            ResourceMath.CellsInCap(start, 120.0 / world.Planet.Radius, 7, wanted);
            Assert.AreEqual(wanted.Count, Field.LoadedCellCount, "저밀도 반경120m는 노드상한에 걸리지 않는다");
            Vector3 far = world.Offset(start, 1200, Vector3.forward);
            Field.UpdateStreaming(world.Planet, world.SurfacePoint(far));
            Assert.AreEqual(2, Field.RetiredLastFrame, "먼 새 링으로 바뀔 때 첫 프레임 예산은 제거2개에 쓰인다");
            Assert.AreEqual(0, Field.BuiltLastFrame, "제거2개 뒤에 별도의 생성2개 예산이 생기면 안 된다");
            Settle(world.Planet, world.SurfacePoint(far));
            var samples = new double[200];
            int violations = 0, maxWork = 0, maxNodes = 0, lastLoaded = Field.LoadedCellCount;
            int firstBuilt = Field.TotalBuilt, firstRetired = Field.TotalRetired, built = 0, retired = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                Vector3 direction = world.Offset(far, (i + 1) * 6f, Vector3.right);
                Field.UpdateStreaming(world.Planet, world.SurfacePoint(direction));
                samples[i] = Field.LastStreamingMs;
                int work = Field.BuiltLastFrame + Field.RetiredLastFrame;
                maxWork = Math.Max(maxWork, work);
                maxNodes = Math.Max(maxNodes, Field.LoadedNodeCount);
                if (work > 2 || work < 0 || Field.LoadedCellCount != lastLoaded + Field.BuiltLastFrame - Field.RetiredLastFrame) violations++;
                lastLoaded = Field.LoadedCellCount;
                built += Field.BuiltLastFrame; retired += Field.RetiredLastFrame;
            }
            Assert.AreEqual(0, violations);
            Assert.AreEqual(2, maxWork, "이동 중 실제 셀 갱신이 있어야 한다");
            Assert.Greater(built, 0); Assert.Greater(retired, 0);
            Assert.AreEqual(built, Field.TotalBuilt - firstBuilt);
            Assert.AreEqual(retired, Field.TotalRetired - firstRetired);
            Assert.That(maxNodes, Is.GreaterThan(0).And.LessThanOrEqualTo(2000));
            Assert.AreEqual(objectsBefore, Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length);
            Assert.AreEqual(collidersBefore, Object.FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length);
            Assert.AreEqual(managerChildrenBefore, Field.transform.childCount, "기존 FX/별 배경 외에 노드별 GameObject 자식을 추가하지 않는다");
            double sum = 0; foreach (double sample in samples) { Assert.GreaterOrEqual(sample, 0); sum += sample; }
            Array.Sort(samples);
            Metric.Log($"자원 스트리밍1200m/200호출: 생성{built}/제거{retired}, 합계예산 최대{maxWork}/2, 최대노드{maxNodes}/2000, UpdateStreaming 평균{sum / samples.Length:F4}ms p95{samples[189]:F4}ms, 추가GO0/Collider0");
        }

        [Test]
        public void ViewerAboveTheAltitudeLimit_RetiresTheRingWithTheSameBudget()
        {
            Make(c => c.viewRadius = 80);
            Settle(world.Planet, world.SurfacePoint(Vector3.up));
            Assert.Greater(Field.LoadedCellCount, 2);
            Vector3 high = world.Planet.Center + Vector3.up * (world.Planet.Radius + 601);
            Field.UpdateStreaming(world.Planet, high);
            Assert.AreEqual(2, Field.RetiredLastFrame);
            Assert.AreEqual(0, Field.BuiltLastFrame);
            Settle(world.Planet, high);
            Assert.AreEqual(0, Field.LoadedCellCount);
            Assert.AreEqual(0, Field.LoadedNodeCount);
        }

        [Test]
        public void Asteroids_HaveExactlyThirtyTwoOreNodes_AndAnalyticalPickingFollowsOrbitAndRotation()
        {
            Make(asteroids: true);
            Assert.GreaterOrEqual(world.Gm.Asteroids.Count, 2);
            Asteroid body = world.Gm.Asteroids[0];
            var nodes = new List<ResourceNode>();
            Field.GetNodes(body, ResourceField.AsteroidCellId, nodes);
            Assert.AreEqual(32, nodes.Count);
            var ids = new HashSet<ResourceNodeId>();
            foreach (ResourceNode node in nodes)
            {
                Assert.AreEqual(ResourceKind.Ore, node.Kind);
                Assert.IsTrue(ids.Add(node.Id));
                Assert.AreEqual(ResourceField.AsteroidCellId, node.Id.Cell);
                Assert.AreEqual(50, Field.Remaining(new ResourceHandle(body, node.Id)));
            }
            for (int i = 0; i < nodes.Count; i++)
            for (int j = i + 1; j < nodes.Count; j++)
                Assert.GreaterOrEqual(Vector3.Distance(nodes[i].LocalDirection, nodes[j].LocalDirection) * body.Radius, 2.995f);
            ResourceNode first = nodes[0];
            Vector3 oldPosition = Position(body, first);
            Field.UpdateStreaming(body, oldPosition);
            Assert.AreEqual(1, Field.LoadedCellCount);
            Assert.AreEqual(32, Field.LoadedNodeCount);
            Vector3 up = body.transform.TransformDirection(first.LocalDirection);
            Assert.IsTrue(Field.TryPick(new Ray(oldPosition + up * (first.Height + 2), -up), 5, out ResourceHit before));
            Assert.AreEqual(new ResourceHandle(body, first.Id), before.Handle);
            Assert.That(before.Distance, Is.EqualTo(2f).Within(.02f));
            world.SetSky(600);
            body.transform.rotation = Quaternion.Euler(25, 70, 15);
            Vector3 newPosition = Position(body, first);
            Assert.Greater(Vector3.Distance(oldPosition, newPosition), 1000f, "실제 공전 위치가 이동했다");
            up = body.transform.TransformDirection(first.LocalDirection);
            Assert.IsTrue(Field.TryPick(new Ray(newPosition + up * (first.Height + 2), -up), 5, out ResourceHit after));
            Assert.AreEqual(before.Handle, after.Handle);
            Assert.That(after.Distance, Is.EqualTo(before.Distance).Within(.02f));
            Assert.That(Vector3.Distance(after.WorldPosition, newPosition + up * first.Height), Is.LessThan(.03f));
            Field.GetNodes(body, ResourceField.AsteroidCellId, nodes);
            Assert.AreEqual(32, nodes.Count);
            Assert.AreEqual(first.LocalDirection, nodes[0].LocalDirection);
            Field.GetNodes(world.Gm.Asteroids[1], ResourceField.AsteroidCellId, nodes);
            Assert.AreEqual(32, nodes.Count);
            Assert.AreNotEqual(first.LocalDirection, nodes[0].LocalDirection, "천체 salt는 서로 다른 배치를 만든다");
        }
    }
}
