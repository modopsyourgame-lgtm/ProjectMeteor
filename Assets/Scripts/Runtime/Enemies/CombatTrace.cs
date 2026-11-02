using System;
using UnityEngine;

namespace ProjectMeteor
{
    // Optional value-only diagnostics. Null listeners leave gameplay and RNG untouched.
    // Every record is a value type. No strings, arrays, iterator creation, new queries or RNG.
    public enum NativeSpawnTraceStage { Spawned, DeadlineCompleted }
    [Flags]
    public enum NativeSpawnOutcomes { None = 0, Spawned = 1, NativeCap = 2, GlobalCap = 4, NoFree = 8, FactoryFailure = 16 }

    public readonly struct NativeSpawnCounts
    {
        public readonly int Requested, Processed, Spawned, NativeDenied, GlobalDenied, NoFree, FactoryFailures;
        public NativeSpawnCounts(int requested, int processed, int spawned, int nativeDenied, int globalDenied, int noFree, int factoryFailures)
        { Requested = requested; Processed = processed; Spawned = spawned; NativeDenied = nativeDenied;
          GlobalDenied = globalDenied; NoFree = noFree; FactoryFailures = factoryFailures; }
    }

    public readonly struct NativeSpawnTrace
    {
        public readonly NativeSpawnTraceStage Stage;
        public readonly NativeSpawnOutcomes Outcomes;
        public readonly GameManager Manager;
        public readonly EnemyDirector Director;
        public readonly Nest Nest;
        public readonly Enemy Enemy; // non-null only for Spawned; null for one completed-deadline summary
        public readonly double PipelineGameSeconds, DirectorElapsedSeconds, DueSeconds, NextDueSeconds;
        public readonly int StageIndex, NestId, SequenceBefore, SequenceAfter, NativeBefore, NativeCap, GlobalBefore, GlobalCap, AttemptIndex;
        public readonly Vector3 LocalDirection;
        public readonly NativeSpawnCounts Counts;
        public readonly bool OriginalBlocked;
        public NativeSpawnTrace(NativeSpawnTraceStage stage, NativeSpawnOutcomes outcomes, GameManager manager,
            EnemyDirector director, Nest nest, Enemy enemy, double pipelineGameSeconds, double directorElapsedSeconds,
            double dueSeconds, double nextDueSeconds, int stageIndex, int sequenceBefore, int sequenceAfter,
            int nativeBefore, int nativeCap, int globalBefore, int globalCap, int attemptIndex, Vector3 localDirection,
            NativeSpawnCounts counts, bool originalBlocked)
        {
            Stage = stage; Outcomes = outcomes; Manager = manager; Director = director; Nest = nest; Enemy = enemy;
            PipelineGameSeconds = pipelineGameSeconds; DirectorElapsedSeconds = directorElapsedSeconds; DueSeconds = dueSeconds;
            NextDueSeconds = nextDueSeconds; StageIndex = stageIndex; NestId = nest.StableId;
            SequenceBefore = sequenceBefore; SequenceAfter = sequenceAfter; NativeBefore = nativeBefore; NativeCap = nativeCap;
            GlobalBefore = globalBefore; GlobalCap = globalCap; AttemptIndex = attemptIndex; LocalDirection = localDirection;
            Counts = counts; OriginalBlocked = originalBlocked;
        }
    }

    public readonly struct EnemyAttackTrace
    {
        public readonly GameManager Manager;
        public readonly Enemy Attacker;
        public readonly EnemyKind Archetype;
        public readonly IHealthTarget Target; // retain original reference if TakeHit destroys it or ends the game
        public readonly CelestialBody Body;
        public readonly Vector3 AttackerLocalDirection;
        public readonly double PipelineGameSeconds;
        public readonly float ActorStepSeconds, RequestedDamage, HpBefore, HpAfter, ActualHpLoss;
        public readonly int AttackOrdinal;
        public readonly bool HpKnown;
        public readonly GameState StateBefore, StateAfter;
        public EnemyAttackTrace(GameManager manager, Enemy attacker, IHealthTarget target, CelestialBody body,
            Vector3 attackerLocalDirection, double pipelineGameSeconds, float actorStepSeconds, float requestedDamage,
            int attackOrdinal, bool hpKnown, float hpBefore, float hpAfter, GameState stateBefore, GameState stateAfter)
        {
            Manager = manager; Attacker = attacker; Archetype = attacker.Archetype; Target = target; Body = body;
            AttackerLocalDirection = attackerLocalDirection; PipelineGameSeconds = pipelineGameSeconds;
            ActorStepSeconds = actorStepSeconds; RequestedDamage = requestedDamage; AttackOrdinal = attackOrdinal;
            HpKnown = hpKnown; HpBefore = hpBefore; HpAfter = hpAfter;
            ActualHpLoss = hpKnown ? Mathf.Max(0, hpBefore - hpAfter) : float.NaN;
            StateBefore = stateBefore; StateAfter = stateAfter;
        }
    }

    public readonly struct InvasionBirthTrace
    {
        public readonly GameManager Manager;
        public readonly InvasionDirector Director;
        public readonly InvasionShip Ship;
        public readonly CelestialBody Body;
        public readonly Vector3 LandingLocalDirection;
        public readonly double PipelineGameSeconds, DirectorElapsedSeconds;
        public readonly int AttemptCountAtBirth, DirectorSpawnedCount, Robots, Drones;
        // This is emitted by Director.SpawnShip, including its public direct-call route.
        // AttemptCountAtBirth is contextual state, not proof that a direct-call birth was scheduled.
        public InvasionBirthTrace(GameManager manager, InvasionDirector director, InvasionShip ship,
            double pipelineGameSeconds, double directorElapsedSeconds, int attemptCountAtBirth,
            int directorSpawnedCount, int robots, int drones)
        {
            Manager = manager; Director = director; Ship = ship; Body = ship.Body;
            LandingLocalDirection = ship.LandingLocalDirection; PipelineGameSeconds = pipelineGameSeconds;
            DirectorElapsedSeconds = directorElapsedSeconds; AttemptCountAtBirth = attemptCountAtBirth;
            DirectorSpawnedCount = directorSpawnedCount; Robots = robots; Drones = drones;
        }
    }
}
