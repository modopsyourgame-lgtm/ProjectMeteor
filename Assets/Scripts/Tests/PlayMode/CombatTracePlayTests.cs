using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>Optional observers must describe the original gameplay, not change it.</summary>
    public sealed class CombatTracePlayTests
    {
        TestWorld world;
        PrefabCatalog catalogCopy;

        [TearDown]
        public void Cleanup()
        {
            world?.Dispose(); world = null;
            if (catalogCopy != null) Object.DestroyImmediate(catalogCopy);
            catalogCopy = null;
        }

        static void NativeFixture(GameConfig c)
        {
            c.planet.rotationSpeedDeg = 0;
            c.nest.rings = new NestRingConfig[0];   // 7차 3단계: 옛 흩뿌림 배치(count 1) 고정
            c.nest.seed = 20261031; c.nest.count = 1;
            c.nest.minHeadquartersDistance = c.nest.minSpacing = 0;
            c.nest.placementAttempts = 128; c.nest.footprintRadius = 3;
            c.nest.spawnRing = 6; c.nest.spawnAttempts = 8;
            c.nest.firstSpawnDelay = 2; c.nest.stageSeconds = 100;
            c.nest.spawnIntervals = new[] { 2f };
            c.nest.groupSizes = new[] { 3 }; c.nest.populationCaps = new[] { 99 };
            c.enemy.maxActive = 99;
        }

        static void AssertConserved(NativeSpawnCounts c)
        {
            Assert.AreEqual(c.Requested, c.Spawned + c.NativeDenied + c.GlobalDenied + c.NoFree + c.FactoryFailures);
            Assert.AreEqual(c.Processed, c.Spawned + c.NoFree + c.FactoryFailures);
        }

        [Test]
        public void NativeObserverPreservesBirthOrderDirectionsAndDeadlines_AndCanBeRemoved()
        {
            var kinds = new List<EnemyKind>(); var directions = new List<Vector3>();
            for (int observed = 0; observed < 2; observed++)
            {
                world = TestWorld.Create(c =>
                {
                    NativeFixture(c); c.nest.stageSeconds = 4;
                    c.nest.spawnIntervals = new[] { 2f, 1f };
                    c.nest.groupSizes = new[] { 1, 2 }; c.nest.populationCaps = new[] { 99, 99 };
                }, withEnemies: true);
                EnemyDirector director = world.Gm.Enemies;
                Assert.IsNull(director.Trace);
                var records = new List<NativeSpawnTrace>();
                if (observed != 0) director.Trace = records.Add;
                director.SimStep(5);
                Assert.AreEqual(5, director.SpawnedCount); Assert.AreEqual(5, Enemy.Active.Count);
                Assert.AreEqual(5, world.Gm.Stats.NativeEnemiesSpawned);
                for (int i = 0; i < Enemy.Active.Count; i++)
                    if (observed == 0) { kinds.Add(Enemy.Active[i].Archetype); directions.Add(Enemy.Active[i].Mover.LocalDirection); }
                    else { Assert.AreEqual(kinds[i], Enemy.Active[i].Archetype); Assert.AreEqual(directions[i], Enemy.Active[i].Mover.LocalDirection); }
                if (observed != 0)
                {
                    CollectionAssert.AreEqual(new[] {
                        NativeSpawnTraceStage.Spawned, NativeSpawnTraceStage.DeadlineCompleted,
                        NativeSpawnTraceStage.Spawned, NativeSpawnTraceStage.Spawned, NativeSpawnTraceStage.DeadlineCompleted,
                        NativeSpawnTraceStage.Spawned, NativeSpawnTraceStage.Spawned, NativeSpawnTraceStage.DeadlineCompleted
                    }, records.ConvertAll(r => r.Stage));
                    var completed = records.FindAll(r => r.Stage == NativeSpawnTraceStage.DeadlineCompleted);
                    for (int i = 0; i < completed.Count; i++)
                    {
                        AssertConserved(completed[i].Counts);
                        Assert.AreEqual(new[] { 2d, 4d, 5d }[i], completed[i].DueSeconds);
                        Assert.AreEqual(new[] { 4d, 5d, 6d }[i], completed[i].NextDueSeconds);
                        Assert.AreEqual(new[] { 0, 1, 3 }[i], completed[i].SequenceBefore);
                        Assert.AreEqual(new[] { 1, 3, 5 }[i], completed[i].SequenceAfter);
                        Assert.AreEqual(new[] { 1, 2, 2 }[i], completed[i].Counts.Requested);
                        Assert.IsFalse(completed[i].OriginalBlocked); Assert.IsNull(completed[i].Enemy);
                        Assert.AreEqual(5, completed[i].DirectorElapsedSeconds);
                        Assert.AreEqual(0, completed[i].PipelineGameSeconds, "direct director stepping does not invent pipeline time");
                    }
                    int birth = 0;
                    foreach (NativeSpawnTrace r in records)
                    {
                        Assert.AreSame(world.Gm, r.Manager); Assert.AreSame(director, r.Director);
                        Assert.AreSame(Nest.Active[0], r.Nest); Assert.AreEqual(0, r.NestId);
                        if (r.Stage != NativeSpawnTraceStage.Spawned) continue;
                        Assert.AreSame(Enemy.Active[birth++], r.Enemy);
                        Assert.AreEqual(DVec3.From(r.LocalDirection).Normalized.ToVector3(), r.Enemy.Mover.LocalDirection,
                            "the recorded spawn direction is the exact input subsequently normalized by the actor");
                        Assert.AreEqual(NativeSpawnOutcomes.Spawned, r.Outcomes);
                        Assert.AreEqual(1, r.Counts.Requested); Assert.AreEqual(1, r.Counts.Spawned);
                        AssertConserved(r.Counts); Assert.IsTrue(double.IsNaN(r.NextDueSeconds));
                    }
                    director.Trace = null; director.SimStep(1);
                    Assert.AreEqual(7, director.SpawnedCount); Assert.AreEqual(8, records.Count);
                }
                Cleanup();
            }
        }

        [TestCase(0, 0, 5, 0, 0, true, 5)]
        [TestCase(5, 0, 0, 5, 0, true, 5)]
        [TestCase(2, 1, 3, 1, 1, false, 4)]
        [TestCase(2, 10, 3, 0, 2, false, 4)]
        [TestCase(5, 2, 0, 3, 2, false, 4)]
        public void NativeCapIsAppliedBeforeGlobalCap_WithoutChangingOriginalBlockedDeadline(
            int nativeCap, int globalCap, int nativeDenied, int globalDenied, int spawned, bool blocked, double next)
        {
            world = TestWorld.Create(c =>
            {
                NativeFixture(c); c.nest.groupSizes = new[] { 5 };
                c.nest.populationCaps = new[] { nativeCap }; c.enemy.maxActive = globalCap;
            }, withEnemies: true);
            var records = new List<NativeSpawnTrace>(); world.Gm.Enemies.Trace = records.Add;
            world.Gm.Enemies.SimStep(3);
            NativeSpawnTrace r = records[records.Count - 1];
            Assert.AreEqual(NativeSpawnTraceStage.DeadlineCompleted, r.Stage);
            Assert.AreEqual(5, r.Counts.Requested); Assert.AreEqual(spawned, r.Counts.Processed);
            Assert.AreEqual(spawned, r.Counts.Spawned); Assert.AreEqual(nativeDenied, r.Counts.NativeDenied);
            Assert.AreEqual(globalDenied, r.Counts.GlobalDenied); Assert.AreEqual(0, r.Counts.NoFree);
            Assert.AreEqual(0, r.Counts.FactoryFailures); AssertConserved(r.Counts);
            Assert.AreEqual(blocked, r.OriginalBlocked); Assert.AreEqual(next, r.NextDueSeconds);
            Assert.AreEqual(0, r.SequenceBefore); Assert.AreEqual(spawned, r.SequenceAfter);
            Assert.AreEqual(0, r.NativeBefore); Assert.AreEqual(0, r.GlobalBefore);
            Assert.AreEqual(nativeCap, r.NativeCap); Assert.AreEqual(globalCap, r.GlobalCap);
            Assert.AreEqual(spawned, Enemy.Active.Count); Assert.AreEqual(spawned + 1, records.Count);
            NativeSpawnOutcomes expected = NativeSpawnOutcomes.None;
            if (spawned > 0) expected |= NativeSpawnOutcomes.Spawned;
            if (nativeDenied > 0) expected |= NativeSpawnOutcomes.NativeCap;
            if (globalDenied > 0) expected |= NativeSpawnOutcomes.GlobalCap;
            Assert.AreEqual(expected, r.Outcomes);
        }

        [Test]
        public void NoFreePointConsumesEachRequestedAttempt_AndSkipsMissedDeadlines()
        {
            world = TestWorld.Create(c => { NativeFixture(c); c.nest.spawnRing = 0; }, withEnemies: true);
            Assert.AreEqual(1, Nest.Active.Count, "the nest itself blocks every zero-ring candidate");
            var records = new List<NativeSpawnTrace>(); world.Gm.Enemies.Trace = records.Add;
            world.Gm.Enemies.SimStep(5);
            Assert.AreEqual(1, records.Count);
            NativeSpawnTrace first = records[0]; AssertConserved(first.Counts);
            Assert.AreEqual(3, first.Counts.Requested); Assert.AreEqual(3, first.Counts.Processed);
            Assert.AreEqual(3, first.Counts.NoFree); Assert.AreEqual(0, first.Counts.Spawned);
            Assert.AreEqual(0, first.SequenceBefore); Assert.AreEqual(3, first.SequenceAfter);
            Assert.AreEqual(NativeSpawnOutcomes.NoFree, first.Outcomes);
            Assert.IsTrue(first.OriginalBlocked); Assert.AreEqual(2, first.DueSeconds); Assert.AreEqual(7, first.NextDueSeconds);
            world.Gm.Enemies.SimStep(1); Assert.AreEqual(1, records.Count);
            world.Gm.Enemies.SimStep(1); Assert.AreEqual(2, records.Count);
            Assert.AreEqual(3, records[1].SequenceBefore); Assert.AreEqual(6, records[1].SequenceAfter);
            Assert.AreEqual(7, records[1].DueSeconds); Assert.AreEqual(9, records[1].NextDueSeconds);
            AssertConserved(records[1].Counts); Assert.AreEqual(0, world.Gm.Stats.NativeEnemiesSpawned);
        }

        [Test]
        public void MissingEnemyFactoryPreservesExistingSequenceAndUnblockedCatchupPolicy()
        {
            world = TestWorld.Create(NativeFixture, withEnemies: true);
            catalogCopy = Object.Instantiate(world.Catalog);
            catalogCopy.enemyPrefabs = new GameObject[4];
            SetPrivate(world.Gm, "catalog", catalogCopy);
            var records = new List<NativeSpawnTrace>(); world.Gm.Enemies.Trace = records.Add;
            world.Gm.Enemies.SimStep(5);
            Assert.AreEqual(2, records.Count, "factory failure retains original t2/t4 catchup instead of becoming blocked");
            for (int i = 0; i < records.Count; i++)
            {
                NativeSpawnTrace r = records[i]; AssertConserved(r.Counts);
                Assert.AreEqual(3, r.Counts.Requested); Assert.AreEqual(3, r.Counts.Processed);
                Assert.AreEqual(3, r.Counts.FactoryFailures); Assert.AreEqual(0, r.Counts.Spawned);
                Assert.AreEqual(NativeSpawnOutcomes.FactoryFailure, r.Outcomes); Assert.IsFalse(r.OriginalBlocked);
                Assert.AreEqual(2 + 2 * i, r.DueSeconds); Assert.AreEqual(4 + 2 * i, r.NextDueSeconds);
                Assert.AreEqual(3 * i, r.SequenceBefore); Assert.AreEqual(3 * (i + 1), r.SequenceAfter);
            }
            Assert.AreEqual(0, Enemy.Active.Count); Assert.AreEqual(0, world.Gm.Enemies.SpawnedCount);
            SetPrivate(world.Gm, "catalog", world.Catalog);
            world.Gm.Enemies.SimStep(1);
            NativeSpawnTrace recovered = records[records.Count - 1];
            Assert.AreEqual(6, recovered.SequenceBefore); Assert.AreEqual(9, recovered.SequenceAfter);
            Assert.AreEqual(3, recovered.Counts.Spawned); Assert.AreEqual(3, Enemy.Active.Count);
            Assert.AreEqual(6, recovered.DueSeconds); Assert.AreEqual(8, recovered.NextDueSeconds);
            AssertConserved(recovered.Counts);
        }

        static void AttackFixture(GameConfig c)
        {
            c.planet.rotationSpeedDeg = 0;
            c.enemy.Get(EnemyKind.Spider).damage = 6; c.enemy.Get(EnemyKind.Spider).attackInterval = 1;
            c.enemy.Get(EnemyKind.Spider).attackRange = 1.5f;
            c.enemy.Get(EnemyKind.Insect).damage = 10; c.enemy.Get(EnemyKind.Insect).attackInterval = 1.2f;
            c.enemy.Get(EnemyKind.Insect).attackRange = 2;
            c.health.hitPointsByKind[(int)BuildingKind.WirePoleMk1] = 40;
        }

        [Test]
        public void AttackObserverPreservesRepeatedDamageCadenceAndActorPosition()
        {
            Vector3 unobservedDirection = default;
            for (int observed = 0; observed < 2; observed++)
            {
                world = TestWorld.Create(AttackFixture);
                WirePole target = world.SpawnWirePole(Vector3.up);
                Enemy enemy = Enemy.Spawn(world.Gm, EnemyKind.Spider, world.Planet, world.Offset(Vector3.up, 2, Vector3.forward));
                Assert.IsNull(enemy.AttackTrace);
                var records = new List<EnemyAttackTrace>(); if (observed != 0) enemy.AttackTrace = records.Add;
                for (int i = 0; i < 36; i++) enemy.SimStep(.0625f);
                Assert.AreEqual(3, enemy.AttackCount); Assert.AreEqual(22, target.HitPoints);
                Assert.AreEqual(18, world.Gm.Stats.BuildingDamageTaken);
                if (observed == 0) unobservedDirection = enemy.Mover.LocalDirection;
                else
                {
                    Assert.AreEqual(unobservedDirection, enemy.Mover.LocalDirection);
                    Assert.AreEqual(3, records.Count);
                    for (int i = 0; i < records.Count; i++)
                    {
                        Assert.AreEqual(i + 1, records[i].AttackOrdinal);
                        Assert.AreEqual(40 - 6 * i, records[i].HpBefore); Assert.AreEqual(34 - 6 * i, records[i].HpAfter);
                        Assert.AreEqual(6, records[i].ActualHpLoss);
                    }
                }
                Cleanup();
            }
        }

        [Test]
        public void EveryHitNamesItsActualAttackerAndOriginalTarget_NotTheFramesAggregateDamage()
        {
            world = TestWorld.Create(AttackFixture);
            WirePole target = world.SpawnWirePole(Vector3.up);
            Enemy spider = Enemy.Spawn(world.Gm, EnemyKind.Spider, world.Planet, world.Offset(Vector3.up, 2, Vector3.forward));
            Enemy insect = Enemy.Spawn(world.Gm, EnemyKind.Insect, world.Planet, world.Offset(Vector3.up, 2, Vector3.right));
            var records = new List<EnemyAttackTrace>(); spider.AttackTrace = insect.AttackTrace = records.Add;
            world.Gm.AdvancePlayTime(12.5f);
            spider.SimStep(.0625f); insect.SimStep(.0625f);
            Assert.AreEqual(2, records.Count); Assert.AreEqual(16, world.Gm.Stats.BuildingDamageTaken);
            Assert.AreSame(spider, records[0].Attacker); Assert.AreSame(insect, records[1].Attacker);
            Assert.AreEqual(40, records[0].HpBefore); Assert.AreEqual(34, records[0].HpAfter);
            Assert.AreEqual(34, records[1].HpBefore); Assert.AreEqual(24, records[1].HpAfter);
            for (int i = 0; i < records.Count; i++)
            {
                EnemyAttackTrace r = records[i]; Assert.AreSame(target, r.Target); Assert.AreSame(world.Gm, r.Manager);
                Assert.AreSame(world.Planet, r.Body); Assert.IsTrue(r.HpKnown); Assert.AreEqual(1, r.AttackOrdinal);
                Assert.AreEqual(i == 0 ? 6 : 10, r.RequestedDamage); Assert.AreEqual(r.RequestedDamage, r.ActualHpLoss);
                Assert.AreEqual(12.5, r.PipelineGameSeconds); Assert.AreEqual(.0625f, r.ActorStepSeconds);
                Assert.AreEqual(r.Attacker.Mover.LocalDirection, r.AttackerLocalDirection);
                Assert.AreEqual(r.Attacker.Archetype, r.Archetype);
                Assert.AreEqual(GameState.Playing, r.StateBefore); Assert.AreEqual(GameState.Playing, r.StateAfter);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FatalBuildingHitReportsOnlyRemainingHp_AndHeadquartersGameOver(bool headquarters)
        {
            world = TestWorld.Create(c =>
            {
                AttackFixture(c);
                c.health.hitPointsByKind[(int)(headquarters ? BuildingKind.Headquarters : BuildingKind.WirePoleMk1)] = 5;
            }, withHeadquarters: headquarters);
            Building target = headquarters ? (Building)world.Gm.Headquarters : world.SpawnWirePole(Vector3.up);
            Vector3 direction = world.Planet.transform.InverseTransformPoint(target.transform.position).normalized;
            Enemy enemy = Enemy.Spawn(world.Gm, EnemyKind.Spider, world.Planet,
                world.Offset(direction, target.FootprintRadius + world.Config.nav.agentRadius + .5f, Vector3.forward));
            var records = new List<EnemyAttackTrace>(); enemy.AttackTrace = records.Add;
            enemy.SimStep(.0625f); enemy.SimStep(1);
            Assert.AreEqual(1, records.Count); Assert.AreEqual(1, enemy.AttackCount);
            EnemyAttackTrace r = records[0]; Assert.AreSame(target, r.Target); Assert.AreSame(enemy, r.Attacker);
            Assert.IsTrue(r.HpKnown); Assert.AreEqual(5, r.HpBefore); Assert.AreEqual(0, r.HpAfter);
            Assert.AreEqual(6, r.RequestedDamage); Assert.AreEqual(5, r.ActualHpLoss);
            Assert.AreEqual(5, world.Gm.Stats.BuildingDamageTaken);
            Assert.AreEqual(headquarters ? 5 : 0, world.Gm.Stats.HeadquartersDamageTaken);
            Assert.AreEqual(GameState.Playing, r.StateBefore);
            Assert.AreEqual(headquarters ? GameState.GameOver : GameState.Playing, r.StateAfter);
            if (headquarters) Assert.AreEqual(GameOverReason.HeadquartersDestroyed, world.Gm.EndReason);
        }

        [Test]
        public void FatalPlayerHitReportsActualHpLossAndSingleDeath()
        {
            world = TestWorld.Create(c => { AttackFixture(c); c.health.playerHitPoints = 5; }, withPlayer: true);
            world.Gm.Player.PlaceOnSurface(world.Planet, Vector3.up);
            Enemy enemy = Enemy.Spawn(world.Gm, EnemyKind.Spider, world.Planet, world.Offset(Vector3.up, 1, Vector3.forward));
            var records = new List<EnemyAttackTrace>(); enemy.AttackTrace = records.Add;
            enemy.SimStep(.0625f); enemy.SimStep(1);
            Assert.AreEqual(1, records.Count); Assert.AreEqual(1, world.Gm.Stats.PlayerDeaths);
            Assert.AreEqual(5, world.Gm.Stats.PlayerDamageTaken);
            EnemyAttackTrace r = records[0]; Assert.AreSame(world.Gm.PlayerHealth, r.Target);
            Assert.IsTrue(r.HpKnown); Assert.AreEqual(5, r.HpBefore); Assert.AreEqual(0, r.HpAfter);
            Assert.AreEqual(6, r.RequestedDamage); Assert.AreEqual(5, r.ActualHpLoss);
            Assert.AreEqual(GameState.Playing, r.StateBefore); Assert.AreEqual(GameState.Playing, r.StateAfter);
        }

        sealed class UnknownHealthTarget : IHealthTarget
        {
            public bool IsAlive => true;
            public float HitPoints => throw new InvalidOperationException("Optional trace must not query an unknown target's health getter.");
            public float MaxHitPoints => throw new InvalidOperationException("Unknown maximum is not a trace dependency.");
            public Vector3 HitPosition { get; set; }
            public CelestialBody Body { get; set; }
            public int Hits;
            public float Damage;
            public void TakeHit(float amount) { Hits++; Damage += amount; }
        }

        [Test]
        public void FutureTargetWithoutKnownHpIsReportedAsUnknown_AndIsHitExactlyOnce()
        {
            world = TestWorld.Create(AttackFixture);
            Enemy enemy = Enemy.Spawn(world.Gm, EnemyKind.Spider, world.Planet, Vector3.up);
            var target = new UnknownHealthTarget { Body = world.Planet, HitPosition = world.SurfacePoint(Vector3.up) };
            // Exercise the already-selected target path; no production target registry is added for this future type.
            SetPrivate(enemy, "target", target); SetPrivate(enemy, "retargetRemaining", 1f);
            var records = new List<EnemyAttackTrace>(); enemy.AttackTrace = records.Add;
            enemy.SimStep(.0625f);
            Assert.AreEqual(1, target.Hits); Assert.AreEqual(6, target.Damage); Assert.AreEqual(1, records.Count);
            Assert.AreSame(target, records[0].Target); Assert.IsFalse(records[0].HpKnown);
            Assert.IsTrue(float.IsNaN(records[0].HpBefore)); Assert.IsTrue(float.IsNaN(records[0].HpAfter));
            Assert.IsTrue(float.IsNaN(records[0].ActualHpLoss));
        }

        static void InvasionFixture(GameConfig c)
        {
            c.planet.rotationSpeedDeg = 0; c.invasion.seed = 20261101;
            c.invasion.firstInvasionSeconds = 1; c.invasion.checkInterval = 2;
            c.invasion.initialChance = c.invasion.maxChance = 1;
            c.invasion.initialTroops = c.invasion.maxTroops = 3; c.invasion.droneEvery = 3;
        }

        [Test]
        public void BirthObserverDoesNotChangeScheduledLandingChoicesOrTroopCounts()
        {
            var positions = new List<Vector3>();
            for (int observed = 0; observed < 2; observed++)
            {
                world = TestWorld.Create(InvasionFixture, withHeadquarters: true, withInvasions: true);
                Assert.IsNull(world.Gm.Invasions.BirthTrace);
                var records = new List<InvasionBirthTrace>();
                if (observed != 0) world.Gm.Invasions.BirthTrace = records.Add;
                world.Gm.Invasions.SimStep(5);
                Assert.AreEqual(3, world.Gm.Invasions.AttemptCount); Assert.AreEqual(3, world.Gm.Invasions.SpawnedCount);
                Assert.AreEqual(3, world.Gm.Stats.InvasionsStarted); Assert.AreEqual(3, InvasionShip.Active.Count);
                Assert.AreEqual(7, world.Gm.Invasions.NextAttemptSeconds);
                for (int i = 0; i < InvasionShip.Active.Count; i++)
                {
                    InvasionShip ship = InvasionShip.Active[i]; Assert.AreEqual(3, ship.RemainingTroops);
                    if (observed == 0) positions.Add(ship.LandingLocalDirection);
                    else
                    {
                        Assert.AreEqual(positions[i], ship.LandingLocalDirection);
                        Assert.AreSame(ship, records[i].Ship); Assert.AreSame(world.Gm, records[i].Manager);
                        Assert.AreEqual(i + 1, records[i].AttemptCountAtBirth); Assert.AreEqual(i + 1, records[i].DirectorSpawnedCount);
                        Assert.AreEqual(2, records[i].Robots); Assert.AreEqual(1, records[i].Drones);
                    }
                }
                Assert.AreEqual(observed == 0 ? 0 : 3, records.Count); Cleanup();
            }
        }

        [Test]
        public void BirthObserverCanSubscribeToExistingStateCallbackBeforeSameStepDefenseKillsTheShip()
        {
            world = TestWorld.Create(InvasionFixture, withHeadquarters: true, withInvasions: true);
            var states = new List<InvasionShipState>(); InvasionBirthTrace birth = default;
            bool observed = false, defenseCalled = false;
            world.Gm.Invasions.BirthTrace = r =>
            {
                Assert.IsFalse(defenseCalled); observed = true; birth = r;
                Assert.IsTrue(InvasionShip.Active.Contains(r.Ship)); Assert.AreEqual(InvasionShipState.Descending, r.Ship.State);
                Assert.AreEqual(1, r.DirectorSpawnedCount); Assert.AreEqual(1, world.Gm.Stats.InvasionsStarted);
                r.Ship.StateChanged += states.Add;
            };
            var defense = new SimProbe(() =>
            {
                defenseCalled = true; Assert.IsTrue(observed, "birth is observable in World before this same Defense phase");
                birth.Ship.TakeDamage(birth.Ship.Health + 1);
            });
            world.Gm.Sim.Register(defense, SimPhase.Defense);
            world.Gm.Sim.Step(1);
            Assert.IsTrue(defenseCalled); Assert.AreEqual(1, birth.PipelineGameSeconds);
            Assert.AreEqual(1, birth.DirectorElapsedSeconds); Assert.AreEqual(1, birth.AttemptCountAtBirth);
            CollectionAssert.AreEqual(new[] { InvasionShipState.Destroyed }, states);
            Assert.AreEqual(1, world.Gm.Stats.InvasionShipsShotDown); Assert.AreEqual(0, world.Gm.Stats.InvasionTroopsDeployed);
            Assert.AreEqual(0, Enemy.Active.Count);
        }

        [Test]
        public void DirectBirthIsNotMistakenForScheduledAttempt_AndExistingLifecycleEventsAreAllObserved()
        {
            world = TestWorld.Create(InvasionFixture, withInvasions: true);
            var records = new List<InvasionBirthTrace>(); var states = new List<InvasionShipState>();
            world.Gm.Invasions.BirthTrace = r => { records.Add(r); r.Ship.StateChanged += states.Add; };
            InvasionShip ship = world.Gm.Invasions.SpawnShip(world.Planet, Vector3.up, 2, 1);
            Assert.AreEqual(1, records.Count); Assert.AreSame(ship, records[0].Ship);
            Assert.AreSame(world.Gm.Invasions, records[0].Director); Assert.AreSame(world.Planet, records[0].Body);
            Assert.AreEqual(Vector3.up, records[0].LandingLocalDirection);
            Assert.AreEqual(0, records[0].AttemptCountAtBirth); Assert.AreEqual(1, records[0].DirectorSpawnedCount);
            ship.SimStep(50); ship.SimStep(2); ship.SimStep(3); ship.SimStep(42);
            CollectionAssert.AreEqual(new[] { InvasionShipState.Landed, InvasionShipState.Unloading,
                InvasionShipState.Ascending, InvasionShipState.Departed }, states);
            Assert.AreEqual(3, ship.DeployedCount); Assert.AreEqual(3, world.Gm.Stats.InvasionTroopsDeployed);
            Assert.AreEqual(0, world.Gm.Invasions.AttemptCount); Assert.AreEqual(1, records.Count);
        }

        static void SetPrivate(object owner, string name, object value)
        {
            FieldInfo field = owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, owner.GetType().Name + "." + name); field.SetValue(owner, value);
        }
    }
}
