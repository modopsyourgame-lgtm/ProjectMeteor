using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    // Diagnostic-only observer. It never changes gameplay state and is absent from performance runs.
    public sealed class Phase6DifficultyTelemetry : IDisposable
    {
        sealed class Actor
        {
            public int Id;
            public Enemy Enemy;
            public SurfaceMover Mover;
            public Action<SurfaceMoverTrace> Handler;
            public Action<EnemyAttackTrace> AttackHandler;
            public double FirstSeen, BirthAfter, LastSeen;
            public double ExactBirth = double.NaN, BirthHqDistance;
            public double NativeDue = double.NaN, Hq50At = double.NaN;
            public Vector3 BirthDirection;
            public int NestId = -1, AttackEvents, AttacksBeforeAttachment;
            public int LargestObservedAttackCount;
            public bool EndObserved, Hq50;
            public IHealthTarget PreviousTarget;
            public int PreviousAttacks;
            public double FirstBuildingDamageAt = double.NaN;
            // 10 game-second windows from FirstSeen. A frame belongs to the window holding its end time;
            // an attack belongs to the window holding its own pipeline time.
            public double WindowStart = double.NaN, WindowProgress;
            public int WindowIndex, WindowAttacks, NextWindowAttacks;
            public bool WindowHq50, WindowChase, HasPrevious;
            public Vector3 PreviousDirection;
        }
        sealed class ShipRecord
        {
            public int Id;
            public InvasionShip Ship;
            public Action<InvasionShipState> Handler;
            public double FirstSeen, BirthAfter;
            public bool EndObserved, DestroyedObserved;
            public bool BirthExact;
            public WorldWatcher Watcher;
        }

        sealed class WorldWatcher : ISimStep
        {
            readonly Phase6DifficultyTelemetry owner;
            public WorldWatcher(Phase6DifficultyTelemetry owner) { this.owner = owner; }
            // Registered after its Ship and before that Ship can create any Enemy.
            // This binds damage observers before a newly deployed Enemy's first World step.
            public void SimStep(float h) { if (!owner.disposed) owner.DiscoverActors(); }
        }

        readonly GameManager gm;
        readonly Dictionary<Enemy, Actor> actors = new Dictionary<Enemy, Actor>();
        readonly Dictionary<InvasionShip, ShipRecord> ships = new Dictionary<InvasionShip, ShipRecord>();
        readonly StringBuilder actorRows = new StringBuilder(), shipRows = new StringBuilder();
        readonly StringBuilder summaryRows = new StringBuilder(), eventRows = new StringBuilder(), nestRows = new StringBuilder();
        readonly StringBuilder spawnRows = new StringBuilder(), attackRows = new StringBuilder(), shipBirthRows = new StringBuilder();
        readonly StringBuilder windowRows = new StringBuilder();
        public const double WindowSeconds = 10;
        int completedWindows, stalledWindows, chaseWindows, windowGapFrames, progressOnlyWindows;
        double minProgressOnlyMeters = double.PositiveInfinity;
        readonly double began;
        readonly string baselineConfig;
        readonly StringBuilder baselineRows = new StringBuilder();
        static readonly double[] ProgressSeconds = { 180, 300, 600, 900, 1200, 1500, 1800 };
        string outputDirectory, artifactName;
        int progressIndex;
        double previousFrame, nextSample, maximumSampleGap, previousSample;
        int seenNative, seenInvaders, seenDestroyedShips;
        int nativeBirthEvents, deadlineEvents, invasionBirthEvents, attackEvents, knownAttackEvents;
        int landedShips, unloadingShips;
        int incompleteNativeAtStart, incompleteInvadersAtStart, incompleteShipsAtStart;
        double nativeBuildingDamage, invaderBuildingDamage, nativeHqDamage, invaderHqDamage;
        double firstNativeHq50 = double.NaN, firstNativeBuildingHit = double.NaN;
        int buildingsKilledByEnemies;
        bool disposed;

        public int NativeBirthEvents => nativeBirthEvents;
        public int InvasionBirthEvents => invasionBirthEvents;
        public int DeadlineEvents => deadlineEvents;
        public int AttackEvents => attackEvents;
        public int UnknownHpAttackEvents => attackEvents - knownAttackEvents;
        public bool ActiveListBirthCoverageComplete => gm != null
            && seenNative == gm.Stats.NativeEnemiesSpawned && seenInvaders == gm.Stats.InvaderEnemiesSpawned
            && ships.Count == gm.Stats.InvasionsStarted;
        public double FirstNativeHq50Seconds => firstNativeHq50;
        public double FirstNativeBuildingHitSeconds => firstNativeBuildingHit;
        public int LandedShips => landedShips;
        public int UnloadingShips => unloadingShips;
        public double InvaderBuildingDamage => invaderBuildingDamage;
        /// <summary>적의 공격이 건물의 HP 를 0 으로 만든 횟수 (9차 7단계: '기본 방어에서 건물 1개 이상 파괴'를 운석 · 핵이 아니라 적이 한 일로 센다). 파괴마다 events.csv 에 building_killed 행이 남는다.</summary>
        public int BuildingsKilledByEnemies => buildingsKilledByEnemies;
        /// <summary>11차 1단계: 지금까지 본부 체력의 최저 비율 (0~1). 시뮬레이션 스텝마다 잰다 - 본부 수리로 되돌아간 값이 아니라 가장 낮았던 값이다. 아직 못 쟀으면 1</summary>
        public float MinHeadquartersRatio => minHqRatio;
        // Every complete window must contain HQ50, an actual attack, or net progress toward the current target.
        public int CompletedWindows => completedWindows;
        public int StalledWindows => stalledWindows;
        /// <summary>HQ50 도 공격도 없이 오직 목표 쪽 진행만으로 통과한 10초 구간 수와, 그 중 가장 작은 순진행(m) - 정체 문턱(nav.windowMinProgress)의 근거 (7차 4단계). 없으면 +무한대</summary>
        public int ProgressOnlyWindows => progressOnlyWindows;
        public double MinProgressOnlyMeters => minProgressOnlyMeters;
        public int ChaseWindows => chaseWindows;
        public int WindowGapFrames => windowGapFrames;
        public readonly struct NativeCohort
        {
            public readonly int Spawned, Arrived, Engaged;
            public readonly double FirstArrival, LastArrival, FirstEngagement;
            public NativeCohort(int spawned, int arrived, double first, double last, int engaged, double firstEngagement)
            {
                Spawned = spawned; Arrived = arrived; FirstArrival = first; LastArrival = last;
                Engaged = engaged; FirstEngagement = firstEngagement;
            }
        }
        // Blocked nests keep the original elapsed+interval policy, so their exact deadlines
        // can differ by a simulation step within the same generation cycle. Keep every
        // exact deadline in the CSV and group births by this explicit half-open cycle.
        public NativeCohort NativeCohortAtDue(double due, double cycleSeconds)
        {
            int spawned = 0, arrived = 0, engaged = 0;
            double first = double.PositiveInfinity, last = double.NegativeInfinity, firstEngagement = double.PositiveInfinity;
            foreach (Actor record in actors.Values)
            {
                if (double.IsNaN(record.NativeDue) || record.NativeDue < due || record.NativeDue >= due + cycleSeconds) continue;
                spawned++;
                // Arrival is HQ50 entry or the first actual building HP loss, whichever came first.
                double engagement = Math.Min(record.Hq50 ? record.Hq50At : double.PositiveInfinity,
                    double.IsNaN(record.FirstBuildingDamageAt) ? double.PositiveInfinity : record.FirstBuildingDamageAt);
                if (!double.IsInfinity(engagement)) { engaged++; firstEngagement = Math.Min(firstEngagement, engagement); }
                if (!record.Hq50) continue;
                arrived++; first = Math.Min(first, record.Hq50At); last = Math.Max(last, record.Hq50At);
            }
            return new NativeCohort(spawned, arrived, arrived == 0 ? double.NaN : first, arrived == 0 ? double.NaN : last,
                engaged, engaged == 0 ? double.NaN : firstEngagement);
        }
        public bool PostSubscriptionBirthCoverageComplete => gm != null
            && nativeBirthEvents == gm.Stats.NativeEnemiesSpawned - incompleteNativeAtStart
            && invasionBirthEvents == gm.Stats.InvasionsStarted - incompleteShipsAtStart;
        public int UntracedObservedAttacks
        {
            get
            {
                int count = 0;
                foreach (Actor record in actors.Values)
                    count += Math.Max(0, record.LargestObservedAttackCount - record.AttackEvents - record.AttacksBeforeAttachment);
                return count;
            }
        }

        public Phase6DifficultyTelemetry(GameManager manager)
        {
            gm = manager ?? throw new ArgumentNullException(nameof(manager));
            began = previousFrame = previousSample = manager.PlayTime;
            baselineConfig = JsonUtility.ToJson(gm.Config, true);
            Vector3 initialHq = gm.Headquarters != null
                ? gm.Planet.transform.InverseTransformPoint(gm.Headquarters.transform.position) : Vector3.zero;
            baselineRows.AppendLine("began,engine_frame,planet_radius,hq_local_x,hq_local_y,hq_local_z,nest_seed,invasion_seed,wave_config_seed,storage,hotbar,nest_count");
            Row(baselineRows, began, Time.frameCount, gm.Planet.Radius, initialHq.x, initialHq.y, initialHq.z,
                gm.Config.nest.seed, gm.Config.invasion.seed, gm.Config.wave.randomSeed, gm.Inventory.StorageCount,
                gm.Inventory.HotbarCount, Nest.Active.Count);
            nextSample = manager.PlayTime;
            actorRows.AppendLine("observed_game_seconds,id,kind,birth_after,birth_by,exact_birth,nest_id,birth_hq_m,local_x,local_y,local_z,hq_arc_m,target,target_arc_m,hp,attacks,traced_attacks,attacks_before_attachment,normal_walk_m,steps,path_searches,obstacles,goal_stuck_seconds,goal_stuck_count,recovery_repaths,recovery_relocations,recovery_m,active");
            shipRows.AppendLine("observed_game_seconds,id,birth_after,birth_by,state,altitude,hp,remaining,deployed,suppressed,landing_aborted,active");
            summaryRows.AppendLine("observed_game_seconds,requested_sample_seconds,state,reason,alive_enemy,native_alive,native_stage,native_cap,global_cap,director_spawned,native_spawned,invader_spawned,killed,attempts,ships_started,ships_shot_down,troops,hq_hp,building_damage,hq_damage,player_damage,deaths,respawns,wood,ore,loaded_cells,enemy_director_running,invasion_director_running");
            eventRows.AppendLine("observed_game_seconds,event,id,detail");
            nestRows.AppendLine("observed_game_seconds,stable_id,local_x,local_y,local_z,hq_arc_m,hp,alive");
            spawnRows.AppendLine("pipeline_seconds,director_elapsed,stage,outcomes,nest_id,actor_id,due,next_due,stage_index,sequence_before,sequence_after,native_before,native_cap,global_before,global_cap,attempt_index,local_x,local_y,local_z,requested,processed,spawned,native_denied,global_denied,no_free,factory_failures,original_blocked");
            attackRows.AppendLine("pipeline_seconds,actor_id,kind,target,hp_known,hp_before,hp_after,requested_damage,actual_loss,attack_ordinal,actor_step_seconds,state_before,state_after,local_x,local_y,local_z");
            shipBirthRows.AppendLine("pipeline_seconds,director_elapsed,ship_id,attempt_count_at_birth,director_spawned_count,robots,drones,local_x,local_y,local_z,hp,altitude");
            windowRows.AppendLine("actor_id,kind,window,start,end,hq50,attacks,progress_m,chased_player,target_at_end,hq_arc_at_end,ok");
            incompleteNativeAtStart = gm.Stats.NativeEnemiesSpawned;
            incompleteInvadersAtStart = gm.Stats.InvaderEnemiesSpawned;
            incompleteShipsAtStart = gm.Stats.InvasionsStarted;
            gm.Enemies.Trace += OnNative;
            gm.Invasions.BirthTrace += OnInvasionBirth;
            foreach (Nest nest in Nest.Active)
            {
                if (nest == null) continue;
                Vector3 d = nest.LocalDirection;
                Row(nestRows, gm.PlayTime, nest.StableId, d.x, d.y, d.z, HqDistance(nest.Body, d), nest.Health, nest.IsAlive);
            }
            ObserveFrame();
            Event("observer_started", 0, "already_spawned_native=" + incompleteNativeAtStart + ";invaders=" + incompleteInvadersAtStart
                + ";ships=" + incompleteShipsAtStart + ";prior_birth_time_or_attack_coverage_is_not_exact");
        }

        Actor EnsureActor(Enemy enemy)
        {
            if (enemy == null) return null;
            if (actors.TryGetValue(enemy, out Actor found)) return found;
            double now = gm.PlayTime;
            var record = new Actor { Id = actors.Count + 1, Enemy = enemy, Mover = enemy.Mover,
                FirstSeen = now, WindowStart = now, BirthAfter = previousFrame, LastSeen = now, PreviousTarget = enemy.Target,
                PreviousAttacks = enemy.AttackCount, AttacksBeforeAttachment = enemy.AttackCount,
                LargestObservedAttackCount = enemy.AttackCount,
                BirthDirection = enemy.Mover.LocalDirection, BirthHqDistance = HqDistance(enemy.Body, enemy.Mover.LocalDirection) };
            actors.Add(enemy, record);
            if (enemy.Archetype == EnemyKind.Spider || enemy.Archetype == EnemyKind.Insect) seenNative++; else seenInvaders++;
            record.Handler = trace => OnMover(record, trace);
            record.AttackHandler = trace => OnAttack(record, trace);
            if (record.Mover != null) record.Mover.Trace += record.Handler;
            enemy.AttackTrace += record.AttackHandler;
            Event("enemy_first_seen", record.Id, "kind=" + enemy.Archetype + ";prior_attacks=" + record.AttacksBeforeAttachment);
            CheckHq50(record);
            return record;
        }
        float minHqRatio = 1f;
        void DiscoverActors()
        {
            if (disposed || gm == null) return;
            Headquarters hq = gm.Headquarters;
            if (hq != null) minHqRatio = Mathf.Min(minHqRatio, hq.IsDestroyed ? 0f : hq.HitPointRatio);
            for (int i = 0; i < Enemy.Active.Count; i++)
                EnsureActor(Enemy.Active[i]);
        }
        ShipRecord EnsureShip(InvasionShip ship, bool exact)
        {
            if (ships.TryGetValue(ship, out ShipRecord existing)) { existing.BirthExact |= exact; return existing; }
            var record = new ShipRecord { Id = ships.Count + 1, Ship = ship, FirstSeen = gm.PlayTime, BirthAfter = previousFrame, BirthExact = exact };
            ships.Add(ship, record);
            record.Handler = state => OnShip(record, state);
            ship.StateChanged += record.Handler;
            record.Watcher = new WorldWatcher(this);
            gm.Sim.Register(record.Watcher, SimPhase.World);
            Event("ship_first_seen", record.Id, "exact_birth=" + exact + ";state=" + ship.State + ";hp=" + F(ship.Health));
            return record;
        }

        public void ObserveFrame()
        {
            if (disposed || gm == null) return;
            double now = gm.PlayTime;
            DiscoverActors();
            for (int i = 0; i < InvasionShip.Active.Count; i++)
            {
                InvasionShip ship = InvasionShip.Active[i];
                if (ship == null || ships.ContainsKey(ship)) continue;
                EnsureShip(ship, false);
            }
            foreach (Actor record in actors.Values)
            {
                Enemy enemy = record.Enemy;
                if (enemy == null || !enemy.IsPresent)
                {
                    if (!record.EndObserved) { record.EndObserved = true; Event("enemy_absent_reason_unknown", record.Id, "last_seen=" + F(record.LastSeen)); }
                    continue;
                }
                record.LastSeen = now;
                record.LargestObservedAttackCount = Math.Max(record.LargestObservedAttackCount, enemy.AttackCount);
                if (!ReferenceEquals(record.PreviousTarget, enemy.Target))
                { Event("target_observed_changed", record.Id, TargetName(enemy.Target)); record.PreviousTarget = enemy.Target; }
                if (enemy.AttackCount != record.PreviousAttacks)
                { Event("attack_count_observed", record.Id, "count=" + enemy.AttackCount + ";target=" + TargetName(enemy.Target) + ";not attacker-attributed HP proof"); record.PreviousAttacks = enemy.AttackCount; }
                CheckHq50(record);
                TrackWindow(record, enemy, now);
            }
            foreach (ShipRecord record in ships.Values)
                if (!record.EndObserved && (record.Ship == null || !record.Ship.isActiveAndEnabled))
                { record.EndObserved = true; Event("ship_absent", record.Id, record.DestroyedObserved ? "Destroyed was observed" : "no Destroyed event observed; reason unknown"); }
            if (now >= nextSample)
            {
                Sample(nextSample);
                maximumSampleGap = Math.Max(maximumSampleGap, now - previousSample);
                previousSample = now;
                nextSample = Math.Floor(now) + 1;
            }
            previousFrame = now;
            if (progressIndex < ProgressSeconds.Length && now >= ProgressSeconds[progressIndex])
            {
                double requested = ProgressSeconds[progressIndex++];
                Metric.Log("[P6S6DIAG] progress requested=" + F(requested) + " actual=" + F(now) + " state=" + gm.State
                    + " native=" + gm.Stats.NativeEnemiesSpawned + " alive=" + Enemy.Active.Count + " ships=" + gm.Stats.InvasionsStarted
                    + " troops=" + gm.Stats.InvasionTroopsDeployed + " shotDown=" + gm.Stats.InvasionShipsShotDown
                    + " HQdamage=" + F(gm.Stats.HeadquartersDamageTaken) + " firstNativeHQ50=" + F(firstNativeHq50)
                    + " nativeHQdamage=" + F(nativeHqDamage) + " invaderHQdamage=" + F(invaderHqDamage));
                if (!string.IsNullOrEmpty(outputDirectory)) Save(outputDirectory, artifactName);
            }
        }

        void OnNative(NativeSpawnTrace trace)
        {
            if (disposed || trace.Manager != gm) return;
            int actorId = 0;
            if (trace.Stage == NativeSpawnTraceStage.Spawned)
            {
                nativeBirthEvents++;
                Actor record = EnsureActor(trace.Enemy);
                actorId = record.Id; record.ExactBirth = trace.PipelineGameSeconds;
                record.BirthAfter = trace.PipelineGameSeconds; record.NestId = trace.NestId;
                record.NativeDue = trace.DueSeconds;
                record.BirthDirection = trace.LocalDirection;
                record.BirthHqDistance = HqDistance(trace.Enemy.Body, trace.LocalDirection);
            }
            else
            {
                deadlineEvents++;
                NativeSpawnCounts c = trace.Counts;
                if ((long)c.Requested != (long)c.Spawned + c.NativeDenied + c.GlobalDenied + c.NoFree + c.FactoryFailures)
                    throw new InvalidOperationException("Native spawn trace failed requested-count conservation.");
            }
            NativeSpawnCounts counts = trace.Counts;
            Row(spawnRows, trace.PipelineGameSeconds, trace.DirectorElapsedSeconds, trace.Stage, trace.Outcomes,
                trace.NestId, actorId, trace.DueSeconds, trace.NextDueSeconds, trace.StageIndex,
                trace.SequenceBefore, trace.SequenceAfter, trace.NativeBefore, trace.NativeCap, trace.GlobalBefore,
                trace.GlobalCap, trace.AttemptIndex, trace.LocalDirection.x, trace.LocalDirection.y, trace.LocalDirection.z,
                counts.Requested, counts.Processed, counts.Spawned, counts.NativeDenied, counts.GlobalDenied,
                counts.NoFree, counts.FactoryFailures, trace.OriginalBlocked);
        }
        void OnAttack(Actor record, EnemyAttackTrace trace)
        {
            if (disposed || trace.Manager != gm) return;
            attackEvents++; record.AttackEvents++;
            // ObserveFrame closes windows after the simulation steps, so a later-window attack waits one roll.
            if (trace.PipelineGameSeconds >= record.WindowStart + WindowSeconds) record.NextWindowAttacks++; else record.WindowAttacks++;
            record.LargestObservedAttackCount = Math.Max(record.LargestObservedAttackCount, trace.AttackOrdinal);
            bool native = trace.Archetype == EnemyKind.Spider || trace.Archetype == EnemyKind.Insect;
            if (trace.HpKnown)
            {
                knownAttackEvents++;
                if (trace.Target is Building)
                {
                    if (native) nativeBuildingDamage += trace.ActualHpLoss; else invaderBuildingDamage += trace.ActualHpLoss;
                    if (native && trace.ActualHpLoss > 0 && double.IsNaN(firstNativeBuildingHit)) firstNativeBuildingHit = trace.PipelineGameSeconds;
                    if (trace.ActualHpLoss > 0 && double.IsNaN(record.FirstBuildingDamageAt)) record.FirstBuildingDamageAt = trace.PipelineGameSeconds;
                    if (trace.HpBefore > 0 && trace.HpAfter <= 0)
                    {
                        buildingsKilledByEnemies++;
                        Event("building_killed", record.Id, "kind=" + trace.Archetype + ";target=" + TargetName(trace.Target) + ";t=" + F(trace.PipelineGameSeconds));
                    }
                }
                if (trace.Target is Headquarters)
                { if (native) nativeHqDamage += trace.ActualHpLoss; else invaderHqDamage += trace.ActualHpLoss; }
            }
            Row(attackRows, trace.PipelineGameSeconds, record.Id, trace.Archetype, TargetName(trace.Target), trace.HpKnown,
                trace.HpBefore, trace.HpAfter, trace.RequestedDamage, trace.ActualHpLoss, trace.AttackOrdinal,
                trace.ActorStepSeconds, trace.StateBefore, trace.StateAfter,
                trace.AttackerLocalDirection.x, trace.AttackerLocalDirection.y, trace.AttackerLocalDirection.z);
        }
        void OnInvasionBirth(InvasionBirthTrace trace)
        {
            if (disposed || trace.Manager != gm) return;
            invasionBirthEvents++;
            ShipRecord record = EnsureShip(trace.Ship, true);
            record.BirthAfter = trace.PipelineGameSeconds;
            Row(shipBirthRows, trace.PipelineGameSeconds, trace.DirectorElapsedSeconds, record.Id,
                trace.AttemptCountAtBirth, trace.DirectorSpawnedCount, trace.Robots, trace.Drones,
                trace.LandingLocalDirection.x, trace.LandingLocalDirection.y, trace.LandingLocalDirection.z,
                trace.Ship.Health, trace.Ship.AltitudeMeters);
        }

        void OnMover(Actor record, SurfaceMoverTrace trace)
        {
            if (trace.Stage == SurfaceMoverTraceStage.StepEnd) { CheckHq50(record); return; }
            if (trace.Stage != SurfaceMoverTraceStage.PathInstalled && trace.Stage != SurfaceMoverTraceStage.PathSearchFailed
                && trace.Stage != SurfaceMoverTraceStage.PathCancelled && trace.Stage != SurfaceMoverTraceStage.GoalStalled
                && trace.Stage != SurfaceMoverTraceStage.RecoveryRepath && trace.Stage != SurfaceMoverTraceStage.RecoveryRelocated
                && trace.Stage != SurfaceMoverTraceStage.RecoveryFailed) return;
            Event("nav_" + trace.Stage, record.Id, "reason=" + trace.Reason + ";tick=" + trace.Tick + ";goal_stuck=" + F(trace.GoalStuckSeconds)
                + ";remaining=" + F(trace.RemainingDistance) + ";recovery_m=" + F(trace.RecoveryRelocationDistance));
        }
        void CheckHq50(Actor record)
        {
            if (record.Hq50 || record.Enemy == null || record.Mover == null) return;
            double distance = HqDistance(record.Enemy.Body, record.Mover.LocalDirection);
            if (distance > 50 || double.IsNaN(distance)) return;
            record.Hq50 = true;
            record.Hq50At = gm.PlayTime;
            if ((record.Enemy.Archetype == EnemyKind.Spider || record.Enemy.Archetype == EnemyKind.Insect)
                && double.IsNaN(firstNativeHq50)) firstNativeHq50 = gm.PlayTime;
            Event("hq50_observed", record.Id, "arc=" + F(distance) + ";normal_walk=" + F(record.Mover.TotalDistance)
                + ";recovery_count=" + record.Mover.RecoveryRelocationCount + ";recovery_m=" + F(record.Mover.RecoveryRelocationDistance));
        }
        void TrackWindow(Actor record, Enemy enemy, double now)
        {
            if (gm.State != GameState.Playing || record.Mover == null) return;
            // Attacks are split only into the current/next window, so one observation may close at most one window.
            if (now >= record.WindowStart + 2 * WindowSeconds)
            {
                windowGapFrames++;
                Event("window_observation_gap", record.Id, "window_start=" + F(record.WindowStart) + ";now=" + F(now));
            }
            while (now >= record.WindowStart + WindowSeconds)
            {
                FinishWindow(record, enemy);
                record.WindowStart += WindowSeconds; record.WindowIndex++;
                record.WindowAttacks = record.NextWindowAttacks; record.NextWindowAttacks = 0;
                record.WindowProgress = 0; record.WindowHq50 = false; record.WindowChase = false;
            }
            Vector3 direction = record.Mover.LocalDirection;
            IHealthTarget target = enemy.Target;
            bool valid = target != null && !(target is UnityEngine.Object obj && obj == null) && target.Body == enemy.Body;
            if (valid && record.HasPrevious)
            {
                // Both distances use this frame's target point, so a moving Player does not count as enemy motion.
                Vector3 goal = enemy.Body.transform.InverseTransformPoint(target.HitPosition);
                record.WindowProgress += Arc(record.PreviousDirection, goal, enemy.Body.Radius) - Arc(direction, goal, enemy.Body.Radius);
            }
            if (valid && target is PlayerHealth) record.WindowChase = true;
            if (HqDistance(enemy.Body, direction) <= 50) record.WindowHq50 = true;
            record.PreviousDirection = direction; record.HasPrevious = true;
        }
        /// <summary>10게임초 구간의 순진행(목표 쪽 거리 감소, m)이 문턱을 넘었는가 (7차 4단계). 문턱이 0 이하면 예전 6차 규칙 '> 0'.</summary>
        public static bool Progressed(double windowProgress, double minimumProgress)
            => minimumProgress > 0 ? windowProgress >= minimumProgress : windowProgress > 0;

        /// <summary>구간이 정체가 아닌가: HQ50 에 들어왔거나, 실제로 공격했거나, 목표 쪽으로 문턱 이상 나아갔다.</summary>
        public static bool WindowPasses(bool enteredHq50, int attacks, double windowProgress, double minimumProgress)
            => enteredHq50 || attacks > 0 || Progressed(windowProgress, minimumProgress);

        void FinishWindow(Actor record, Enemy enemy)
        {
            // 7차 4단계: 순진행 문턱은 설정값(nav.windowMinProgress, 기본 0.5m)이다. 6차의 '> 0' 은 왕복 · 미세 이동도 통과시켰다. 문턱이 0 이면 예전처럼 > 0.
            double minimum = Math.Max(0.0, gm.Config.nav.windowMinProgress);
            bool progressed = Progressed(record.WindowProgress, minimum);
            bool ok = WindowPasses(record.WindowHq50, record.WindowAttacks, record.WindowProgress, minimum);
            if (!record.WindowHq50 && record.WindowAttacks == 0 && progressed)
            {
                progressOnlyWindows++;
                if (record.WindowProgress < minProgressOnlyMeters) minProgressOnlyMeters = record.WindowProgress;
            }
            completedWindows++;
            if (!ok) stalledWindows++;
            if (record.WindowChase) chaseWindows++;
            double hq = HqDistance(enemy.Body, record.Mover.LocalDirection);
            Row(windowRows, record.Id, enemy.Archetype, record.WindowIndex, record.WindowStart, record.WindowStart + WindowSeconds,
                record.WindowHq50, record.WindowAttacks, record.WindowProgress, record.WindowChase, TargetName(enemy.Target), hq, ok);
            if (!ok) Event("window_stalled", record.Id, "window=" + record.WindowIndex + ";progress=" + F(record.WindowProgress)
                + ";target=" + TargetName(enemy.Target) + ";hq_arc=" + F(hq));
        }
        void OnShip(ShipRecord record, InvasionShipState state)
        {
            InvasionShip ship = record.Ship;
            if (state == InvasionShipState.Landed) landedShips++;
            if (state == InvasionShipState.Unloading) unloadingShips++;
            if (state == InvasionShipState.Destroyed) { record.DestroyedObserved = true; seenDestroyedShips++; }
            Event("ship_state_" + state, record.Id, "hp=" + F(ship.Health) + ";altitude=" + F(ship.AltitudeMeters)
                + ";deployed=" + ship.DeployedCount + ";suppressed=" + ship.SuppressedCount + ";remaining=" + ship.RemainingTroops
                + ";aborted=" + ship.LandingAborted);
            // Ascending can be emitted by the same Ship step that creates its last troop.
            // Discover immediately before removing that Ship's post-step observer.
            if (state == InvasionShipState.Ascending || state == InvasionShipState.Departed || state == InvasionShipState.Destroyed)
            {
                DiscoverActors();
                if (record.Watcher != null) { gm.Sim.Unregister(record.Watcher); record.Watcher = null; }
            }
        }

        void Sample(double requested)
        {
            GameStats stats = gm.Stats;
            int nativeAlive = 0;
            foreach (Enemy enemy in Enemy.Active)
                if (enemy != null && (enemy.Archetype == EnemyKind.Spider || enemy.Archetype == EnemyKind.Insect)) nativeAlive++;
            int stage = gm.Enemies != null ? gm.Enemies.Stage : 0;
            int[] caps = gm.Config.nest.populationCaps;
            int cap = caps != null && caps.Length > 0 ? Math.Max(0, caps[Math.Min(stage, caps.Length - 1)]) : 0;
            Row(summaryRows, gm.PlayTime, requested, gm.State, gm.EndReason, Enemy.Active.Count, nativeAlive, stage, cap,
                gm.Config.enemy.maxActive, gm.Enemies != null ? gm.Enemies.SpawnedCount : 0, stats.NativeEnemiesSpawned,
                stats.InvaderEnemiesSpawned, stats.EnemiesKilled, stats.InvasionAttempts, stats.InvasionsStarted,
                stats.InvasionShipsShotDown, stats.InvasionTroopsDeployed, gm.Headquarters != null ? gm.Headquarters.HitPoints : 0,
                stats.BuildingDamageTaken, stats.HeadquartersDamageTaken, stats.PlayerDamageTaken, stats.PlayerDeaths, stats.PlayerRespawns,
                gm.Wallet.Balance.Wood, gm.Wallet.Balance.Ore, gm.Resources != null ? gm.Resources.LoadedCellCount : 0,
                gm.Enemies != null && gm.Enemies.Running, gm.Invasions != null && gm.Invasions.Running);
            foreach (Actor record in actors.Values)
            {
                Enemy e = record.Enemy; SurfaceMover m = record.Mover;
                if (e == null || m == null) continue;
                Vector3 direction = m.LocalDirection;
                Row(actorRows, gm.PlayTime, record.Id, e.Archetype, record.BirthAfter, record.FirstSeen, record.ExactBirth, record.NestId,
                    record.BirthHqDistance, direction.x, direction.y, direction.z, HqDistance(e.Body, direction),
                    TargetName(e.Target), TargetDistance(e), e.Health, e.AttackCount, record.AttackEvents, record.AttacksBeforeAttachment, m.TotalDistance, m.StepCount, m.PathSearchCount,
                    m.ObstacleCount, m.GoalStuckSeconds, m.GoalStuckCount, m.RecoveryRepathCount, m.RecoveryRelocationCount,
                    m.RecoveryRelocationDistance, e.IsPresent);
            }
            foreach (ShipRecord record in ships.Values)
            {
                InvasionShip ship = record.Ship; if (ship == null) continue;
                Row(shipRows, gm.PlayTime, record.Id, record.BirthAfter, record.FirstSeen, ship.State, ship.AltitudeMeters, ship.Health,
                    ship.RemainingTroops, ship.DeployedCount, ship.SuppressedCount, ship.LandingAborted, ship.isActiveAndEnabled);
            }
        }
        double HqDistance(CelestialBody body, Vector3 direction)
        {
            if (gm.Headquarters == null || body == null || gm.Headquarters.Body != body) return double.NaN;
            Vector3 hq = body.transform.InverseTransformPoint(gm.Headquarters.transform.position);
            return Arc(direction, hq, body.Radius);
        }
        static double TargetDistance(Enemy enemy)
        {
            IHealthTarget target = enemy.Target;
            if (target == null || target is UnityEngine.Object obj && obj == null || target.Body != enemy.Body) return double.NaN;
            Vector3 direction = enemy.Body.transform.InverseTransformPoint(target.HitPosition);
            return Arc(enemy.Mover.LocalDirection, direction, enemy.Body.Radius);
        }
        static string TargetName(IHealthTarget target)
        {
            if (target == null || target is UnityEngine.Object obj && obj == null) return "none";
            if (target is Building b) return b.Kind + ":" + b.GetInstanceID();
            return target.GetType().Name;
        }
        // Independent double cross/dot atan2; no SurfaceNav/SphereMath distance reuse.
        static double Arc(Vector3 a, Vector3 b, double radius)
        {
            double ax = a.x, ay = a.y, az = a.z, bx = b.x, by = b.y, bz = b.z;
            double cx = ay * bz - az * by, cy = az * bx - ax * bz, cz = ax * by - ay * bx;
            if (ax * ax + ay * ay + az * az == 0 || bx * bx + by * by + bz * bz == 0) return double.NaN;
            return Math.Atan2(Math.Sqrt(cx * cx + cy * cy + cz * cz), ax * bx + ay * by + az * bz) * radius;
        }
        void Event(string name, int id, string detail) => Row(eventRows, gm.PlayTime, name, id, detail);
        static string F(double value) => value.ToString("R", CultureInfo.InvariantCulture);
        static void Row(StringBuilder output, params object[] values)
        {
            for (int i = 0; i < values.Length; i++)
            {
                if (i > 0) output.Append(',');
                string text = values[i] is IFormattable formattable ? formattable.ToString(null, CultureInfo.InvariantCulture) : values[i]?.ToString() ?? "";
                output.Append('"').Append(text.Replace("\"", "\"\"")).Append('"');
            }
            output.AppendLine();
        }
        public void Save(string directory, string tag)
        {
            if (gm == null) return;
            ObserveFrame(); Sample(gm.PlayTime);
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, tag + "_config.json"), baselineConfig);
            File.WriteAllText(Path.Combine(directory, tag + "_baseline.csv"), baselineRows.ToString());
            File.WriteAllText(Path.Combine(directory, tag + "_nests.csv"), nestRows.ToString());
            File.WriteAllText(Path.Combine(directory, tag + "_actors.csv"), actorRows.ToString());
            File.WriteAllText(Path.Combine(directory, tag + "_ships.csv"), shipRows.ToString());
            File.WriteAllText(Path.Combine(directory, tag + "_summary.csv"), summaryRows.ToString());
            File.WriteAllText(Path.Combine(directory, tag + "_events.csv"), eventRows.ToString());
            File.WriteAllText(Path.Combine(directory, tag + "_native_spawn.csv"), spawnRows.ToString());
            File.WriteAllText(Path.Combine(directory, tag + "_attacks.csv"), attackRows.ToString());
            File.WriteAllText(Path.Combine(directory, tag + "_ship_births.csv"), shipBirthRows.ToString());
            File.WriteAllText(Path.Combine(directory, tag + "_windows.csv"), windowRows.ToString());
            int priorAttacks = 0;
            foreach (Actor record in actors.Values)
            {
                priorAttacks += record.AttacksBeforeAttachment;
            }
            var coverage = new StringBuilder("began,ended,seen_native,stats_native,seen_invaders,stats_invaders,seen_ships,stats_ships,observed_destroyed,stats_shot_down,max_sample_gap_seconds,native_birth_callbacks,ship_birth_callbacks,deadline_callbacks,attack_callbacks,known_hp_callbacks,prior_native,prior_invaders,prior_ships,attacks_before_attachment,untraced_observed_attacks,native_building_damage,invader_building_damage,native_hq_damage,invader_hq_damage,first_native_hq50,first_native_building_hit,completed_windows,stalled_windows,chase_windows,window_gap_frames\n");
            Row(coverage, began, gm.PlayTime, seenNative, gm.Stats.NativeEnemiesSpawned, seenInvaders, gm.Stats.InvaderEnemiesSpawned,
                ships.Count, gm.Stats.InvasionsStarted, seenDestroyedShips, gm.Stats.InvasionShipsShotDown, maximumSampleGap,
                nativeBirthEvents, invasionBirthEvents, deadlineEvents, attackEvents, knownAttackEvents,
                incompleteNativeAtStart, incompleteInvadersAtStart, incompleteShipsAtStart, priorAttacks, UntracedObservedAttacks,
                nativeBuildingDamage, invaderBuildingDamage, nativeHqDamage, invaderHqDamage, firstNativeHq50, firstNativeBuildingHit,
                completedWindows, stalledWindows, chaseWindows, windowGapFrames);
            File.WriteAllText(Path.Combine(directory, tag + "_coverage.csv"), coverage.ToString());
        }
        public void SetOutput(string directory, string tag)
        {
            outputDirectory = directory; artifactName = tag;
            Metric.Log("[P6S6DIAG] baseline began=" + F(began) + " nests=" + Nest.Active.Count
                + " priorNative=" + incompleteNativeAtStart + " priorInvaders=" + incompleteInvadersAtStart
                + " priorShips=" + incompleteShipsAtStart + ";config/HQ/nest-distance CSV=" + directory);
            Save(directory, tag);
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (gm != null)
            {
                gm.Enemies.Trace -= OnNative;
                gm.Invasions.BirthTrace -= OnInvasionBirth;
            }
            foreach (Actor record in actors.Values)
            {
                if (record.Mover != null) record.Mover.Trace -= record.Handler;
                if (record.Enemy != null) record.Enemy.AttackTrace -= record.AttackHandler;
            }
            foreach (ShipRecord record in ships.Values)
            {
                if (record.Ship != null) record.Ship.StateChanged -= record.Handler;
                if (record.Watcher != null && gm != null) gm.Sim.Unregister(record.Watcher);
            }
        }
    }
}
