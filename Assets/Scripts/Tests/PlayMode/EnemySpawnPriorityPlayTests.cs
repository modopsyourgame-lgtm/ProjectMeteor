using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    public sealed class EnemySpawnPriorityPlayTests
    {
        TestWorld world;
        Light previousSun;
        GameObject ownedSun;
        float previousTimeScale;

        [SetUp]
        public void Setup()
        {
            previousSun = RenderSettings.sun; previousTimeScale = Time.timeScale;
            ownedSun = new GameObject("Priority fixture sun");
            var sun = ownedSun.AddComponent<Light>(); sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.identity; RenderSettings.sun = sun;
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            world?.Dispose(); world = null;
            Time.timeScale = previousTimeScale;
            RenderSettings.sun = previousSun != null ? previousSun : null;
            if (ownedSun != null) Object.DestroyImmediate(ownedSun);
            yield return GameSceneDecor.UnloadGameScene();
        }

        static void SmallFixture(GameConfig c)
        {
            c.planet.rotationSpeedDeg = 0;
            c.nest.rings = new NestRingConfig[0];   // 7차 3단계: 옛 흩뿌림 배치(count 4) 고정
            c.nest.seed = 20261031; c.nest.count = 4; c.nest.placementAttempts = 128;
            c.nest.minHeadquartersDistance = 0; c.nest.minSpacing = 0;
            c.nest.footprintRadius = 3; c.nest.spawnRing = 6; c.nest.spawnAttempts = 8;
            c.nest.firstSpawnDelay = 2; c.nest.stageSeconds = 100;
            c.nest.spawnIntervals = new[] { 4f }; c.nest.groupSizes = new[] { 1 };
            c.nest.populationCaps = new[] { 2 }; c.enemy.maxActive = 64;
        }

        [Test]
        public void EqualDeadlinesSelectNearestHeadquartersNestsBeforeApplyingThePopulationCap()
        {
            world = TestWorld.Create(SmallFixture, withHeadquarters: true, withEnemies: true);
            List<Nest> ordered = OrderedFrom(HeadquartersDirection());
            Assert.AreEqual(3, ordered[0].StableId, "fixed geometry makes nearest order differ from generation order");
            Assert.AreEqual(0, ordered[1].StableId);
            var records = new List<NativeSpawnTrace>(); world.Gm.Enemies.Trace = records.Add;
            world.Gm.Enemies.SimStep(2);
            CollectionAssert.AreEqual(Ids(ordered), CompletedIds(records));
            CollectionAssert.AreEqual(new[] { 3, 0 }, BornIds(records));
            Assert.AreEqual(2, Enemy.Active.Count); Assert.AreEqual(2, world.Gm.Stats.NativeEnemiesSpawned);
            foreach (NativeSpawnTrace trace in records)
                if (trace.Stage == NativeSpawnTraceStage.DeadlineCompleted)
                {
                    Assert.AreEqual(2, trace.DueSeconds);
                    Assert.AreEqual(trace.Counts.Requested, trace.Counts.Spawned + trace.Counts.NativeDenied
                        + trace.Counts.GlobalDenied + trace.Counts.NoFree + trace.Counts.FactoryFailures);
                    Assert.AreEqual(trace.NestId == 3 || trace.NestId == 0 ? 1 : 0, trace.Counts.Spawned);
                }
        }

        [Test]
        public void EarlierDeadlineStillWinsAfterANearerNestHadAPhysicallyBlockedSpawn()
        {
            world = TestWorld.Create(c => { SmallFixture(c); c.nest.count = 2; c.nest.populationCaps = new[] { 1 }; },
                withHeadquarters: true, withEnemies: true);
            List<Nest> ordered = OrderedFrom(HeadquartersDirection());
            Nest near = ordered[0], far = ordered[1];
            LaunchPad blocker = world.SpawnLaunchPad(near.LocalDirection);
            Assert.Greater(blocker.FootprintRadius, world.Config.nest.spawnRing + world.Config.nav.agentRadius + world.Config.nav.clearance);
            var records = new List<NativeSpawnTrace>(); world.Gm.Enemies.Trace = records.Add;
            world.Gm.Enemies.SimStep(3);
            var completed = records.FindAll(r => r.Stage == NativeSpawnTraceStage.DeadlineCompleted);
            Assert.AreEqual(2, completed.Count);
            Assert.AreEqual(near.StableId, completed[0].NestId);
            Assert.AreEqual(NativeSpawnOutcomes.NoFree, completed[0].Outcomes); Assert.AreEqual(7, completed[0].NextDueSeconds);
            Assert.AreEqual(far.StableId, completed[1].NestId); Assert.AreEqual(6, completed[1].NextDueSeconds);
            Assert.AreEqual(1, completed[1].Counts.Spawned);
            Object.DestroyImmediate(blocker.gameObject); Enemy.Active[0].Despawn(); records.Clear();
            world.Gm.Enemies.SimStep(4); // elapsed7: far due6 precedes near due7 despite its greater HQ distance.
            completed = records.FindAll(r => r.Stage == NativeSpawnTraceStage.DeadlineCompleted);
            CollectionAssert.AreEqual(new[] { far.StableId, near.StableId }, CompletedIds(records));
            CollectionAssert.AreEqual(new[] { 6d, 7d }, completed.ConvertAll(r => r.DueSeconds));
            CollectionAssert.AreEqual(new[] { far.StableId }, BornIds(records));
            Assert.AreEqual(NativeSpawnOutcomes.NativeCap, completed[1].Outcomes);
        }

        [Test]
        public void ExactCachedDistanceTiesUseStableIdEvenWhenTheScheduleListIsReversed()
        {
            world = TestWorld.Create(SmallFixture, withHeadquarters: true, withEnemies: true);
            // A comparator fixture: set exact equal cached keys, without changing any Nest/seed/position.
            IList schedules = ScheduleList();
            foreach (object schedule in schedules) Field(schedule, "HeadquartersDistance").SetValue(schedule, 1000d);
            Reverse(schedules);
            var records = new List<NativeSpawnTrace>(); world.Gm.Enemies.Trace = records.Add;
            world.Gm.Enemies.SimStep(2);
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 }, CompletedIds(records));
            CollectionAssert.AreEqual(new[] { 0, 1 }, BornIds(records));
        }

        [Test]
        public void WithoutAHeadquartersTheCachedKeysAreZero_AndThePlayerDoesNotChangeStableIdPriority()
        {
            world = TestWorld.Create(SmallFixture, withPlayer: true, withEnemies: true);
            Assert.IsNull(world.Gm.Headquarters);
            Vector3 player = world.Planet.transform.InverseTransformPoint(world.Gm.Player.transform.position);
            Assert.AreEqual(3, OrderedFrom(player)[0].StableId, "player distance is a nontrivial alternative order");
            IList schedules = ScheduleList();
            foreach (object schedule in schedules) Assert.AreEqual(0d, Field(schedule, "HeadquartersDistance").GetValue(schedule));
            Reverse(schedules);
            var records = new List<NativeSpawnTrace>(); world.Gm.Enemies.Trace = records.Add;
            world.Gm.Enemies.SimStep(2);
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 }, CompletedIds(records));
            CollectionAssert.AreEqual(new[] { 0, 1 }, BornIds(records));
        }

        [Test]
        public void HeadquartersDistancePriorityIsCachedAtConfigureRatherThanRecomputedAtEveryDeadline()
        {
            world = TestWorld.Create(c => { SmallFixture(c); c.nest.populationCaps = new[] { 1 }; },
                withHeadquarters: true, withEnemies: true);
            Assert.AreEqual(3, OrderedFrom(HeadquartersDirection())[0].StableId);
            Vector3 moved = NavTestTruth.Around(Nest.Active[1].LocalDirection, 0, 20, world.Planet.Radius);
            world.Gm.Headquarters.transform.localPosition = moved * world.Planet.Radius;
            Assert.AreEqual(1, OrderedFrom(HeadquartersDirection())[0].StableId);
            var records = new List<NativeSpawnTrace>(); world.Gm.Enemies.Trace = records.Add;
            world.Gm.Enemies.SimStep(2);
            CollectionAssert.AreEqual(new[] { 3 }, BornIds(records), "only Configure chooses the HQ-distance key");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator ActualDefaultWorld_SplitsTheFirstBudgetBetweenTheFourClosestNests()
        {
#if UNITY_EDITOR
            // Pause before construction: this verifies the actual default geometry and first deadline,
            // not a natural travel-time/survival outcome. No config value or placement is injected.
            Time.timeScale = 0;
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            GameManager gm = GameManager.Instance;
            Assert.IsNotNull(gm); Assert.IsTrue(gm.Headquarters.IsAlive); gm.Dev.LockForAutomation();
            Assert.IsTrue(gm.Resources.isActiveAndEnabled); Assert.IsTrue(gm.Enemies.Running);
            // 7차 3단계: 기본 배치는 거리 고리다 (예전: 흩뿌린 317개 중 HQ 1215m 의 StableId 316이 가장 가까웠다). 둥지 수는 고리 개수의 합이고 가장 가까운 둥지는 첫 고리(StableId 0..첫 고리 개수-1)에서 나온다.
            int ringTotal = 0; foreach (NestRingConfig ring in gm.Config.nest.rings) ringTotal += ring.count;
            int firstRing = gm.Config.nest.rings[0].count;
            Assert.AreEqual(ringTotal, Nest.Active.Count);
            Assert.AreEqual(1, gm.Config.nest.firstSpawnDelay); Assert.AreEqual(150, gm.Config.nest.stageSeconds);   // 11차 2단계: 새 기본값 (8차 180)
            CollectionAssert.AreEqual(new[] { 150f, 150f, 150f, 150f }, gm.Config.nest.spawnIntervals);
            CollectionAssert.AreEqual(new[] { 1, 1, 1, 1, 2, 3, 3, 3, 4, 4, 4 }, gm.Config.nest.groupSizes);
            CollectionAssert.AreEqual(new[] { 4, 8, 12, 17, 18, 22, 26, 30, 34, 38, 42 }, gm.Config.nest.populationCaps);
            Assert.AreEqual(0, gm.Stats.NativeEnemiesSpawned, "no game time ran during scene construction");
            Vector3 hq = gm.Planet.transform.InverseTransformPoint(gm.Headquarters.transform.position);
            var ordered = new List<Nest>(Nest.Active);
            ordered.Sort((a, b) =>
            {
                int distance = Arc(hq, a.LocalDirection, gm.Planet.Radius).CompareTo(Arc(hq, b.LocalDirection, gm.Planet.Radius));
                return distance != 0 ? distance : a.StableId.CompareTo(b.StableId);
            });
            const int firstBudget = 4;
            List<int> expectedBorn = Ids(ordered.GetRange(0, firstBudget));
            CollectionAssert.AllItemsAreUnique(expectedBorn);
            foreach (int id in expectedBorn) Assert.Less(id, firstRing, "each selected nest belongs to the first ring");
            var records = new List<NativeSpawnTrace>(); gm.Enemies.Trace = records.Add;
            try { gm.Enemies.SimStep(gm.Config.nest.firstSpawnDelay); }
            finally { gm.Enemies.Trace -= records.Add; }
            CollectionAssert.AreEqual(expectedBorn, BornIds(records));
            CollectionAssert.AreEqual(Ids(ordered), CompletedIds(records));
            Assert.AreEqual(firstBudget, Enemy.Active.Count); Assert.AreEqual(firstBudget, gm.Stats.NativeEnemiesSpawned);
            var completed = records.FindAll(r => r.Stage == NativeSpawnTraceStage.DeadlineCompleted);
            Assert.AreEqual(ringTotal, completed.Count);
            for (int i = 0; i < completed.Count; i++)
            {
                bool selected = i < firstBudget;
                Assert.AreEqual(1, completed[i].Counts.Requested);
                Assert.AreEqual(selected ? 1 : 0, completed[i].Counts.Spawned);
                Assert.AreEqual(selected ? 0 : 1, completed[i].Counts.NativeDenied);
                Assert.AreEqual(selected ? NativeSpawnOutcomes.Spawned : NativeSpawnOutcomes.NativeCap, completed[i].Outcomes);
                Assert.AreEqual(151, completed[i].NextDueSeconds);   // 첫 지연 1 + 주기 150
            }
            Metric.Log("[P6NATIVEPRIORITY] actual defaults nests" + ringTotal + " closest=" + ordered[0].StableId
                + " hqArc=" + Arc(hq, ordered[0].LocalDirection, gm.Planet.Radius)
                + " firstDue1 births=" + string.Join("/", expectedBorn) + " globalCount=" + firstBudget + "; no travel-time claim");
#else
            Assert.Fail("This actual default-scene selection regression requires Editor scene loading.");
            yield break;
#endif
        }

        Vector3 HeadquartersDirection() => world.Planet.transform.InverseTransformPoint(world.Gm.Headquarters.transform.position);
        List<Nest> OrderedFrom(Vector3 origin)
        {
            var result = new List<Nest>(Nest.Active);
            result.Sort((a, b) =>
            {
                int distance = Arc(origin, a.LocalDirection, world.Planet.Radius).CompareTo(Arc(origin, b.LocalDirection, world.Planet.Radius));
                return distance != 0 ? distance : a.StableId.CompareTo(b.StableId);
            });
            return result;
        }
        static double Arc(Vector3 a, Vector3 b, double radius)
        {
            double cx = (double)a.y * b.z - (double)a.z * b.y, cy = (double)a.z * b.x - (double)a.x * b.z,
                cz = (double)a.x * b.y - (double)a.y * b.x;
            return Math.Atan2(Math.Sqrt(cx * cx + cy * cy + cz * cz), (double)a.x * b.x + (double)a.y * b.y + (double)a.z * b.z) * radius;
        }
        static List<int> Ids(List<Nest> nests) => nests.ConvertAll(n => n.StableId);
        static List<int> CompletedIds(List<NativeSpawnTrace> records) => records.FindAll(r => r.Stage == NativeSpawnTraceStage.DeadlineCompleted).ConvertAll(r => r.NestId);
        static List<int> BornIds(List<NativeSpawnTrace> records) => records.FindAll(r => r.Stage == NativeSpawnTraceStage.Spawned).ConvertAll(r => r.NestId);
        IList ScheduleList() => (IList)Field(world.Gm.Enemies, "schedules").GetValue(world.Gm.Enemies);
        static FieldInfo Field(object owner, string name)
        {
            FieldInfo field = owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Assert.IsNotNull(field, name); return field;
        }
        static void Reverse(IList list)
        {
            for (int i = 0; i < list.Count / 2; i++) { object value = list[i]; list[i] = list[list.Count - 1 - i]; list[list.Count - 1 - i] = value; }
        }
    }
}
