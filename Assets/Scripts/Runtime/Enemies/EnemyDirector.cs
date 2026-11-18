using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>행성 둥지 배치와 토착 생물 생성 마감 시각의 단일 소유자.</summary>
    public sealed class EnemyDirector : MonoBehaviour, ISimStep
    {
        sealed class Schedule { public Nest Nest; public double Deadline, HeadquartersDistance; public int Sequence; }
        readonly List<Schedule> schedules = new List<Schedule>();
        readonly List<NavObstacle> obstacles = new List<NavObstacle>();
        GameManager gm;
        bool registered;
        double elapsed;
        public bool Running { get; set; } = true;
        public int SpawnedCount { get; private set; }
        public int NestCount => schedules.Count;
        public double ElapsedSeconds => elapsed;
        public int Stage => gm != null ? StageAt(elapsed) : 0;
        public Action<NativeSpawnTrace> Trace { get; set; }

        public void Configure(GameManager manager)
        {
            Unregister(); gm = manager; schedules.Clear(); elapsed = 0; SpawnedCount = 0; Running = true;
            if (gm == null || gm.Planet == null) return;
            NestConfig config = gm.Config.nest;
            bool hasHeadquarters = gm.Headquarters != null && gm.Headquarters.Body == gm.Planet;
            Vector3 origin = hasHeadquarters
                ? gm.Planet.transform.InverseTransformPoint(gm.Headquarters.transform.position).normalized
                : gm.Player != null && gm.Player.CurrentBody == gm.Planet
                    ? gm.Planet.transform.InverseTransformPoint(gm.Player.transform.position).normalized : Vector3.up;
            if (config.rings != null && config.rings.Length > 0) PlaceRings(config, origin, hasHeadquarters);
            else PlaceScattered(config, origin, hasHeadquarters);
            Register();
        }

        /// <summary>예전의 흩뿌림 배치 (rings 가 비어 있을 때): 구 전체에서 해시로 방향을 뽑아 minHeadquartersDistance · minSpacing · 장애물 검사를 통과하는 것을 count 개까지 놓는다.</summary>
        void PlaceScattered(NestConfig config, Vector3 origin, bool hasHeadquarters)
        {
            int wanted = Math.Max(0, config.count), attempts = Math.Max(0, config.placementAttempts);
            for (int attempt = 0; attempt < attempts && schedules.Count < wanted; attempt++)
            {
                float y = WorldHash.To01(WorldHash.Hash(config.seed, attempt, 0)) * 2 - 1;
                double angle = WorldHash.To01(WorldHash.Hash(config.seed, attempt, 1)) * Math.PI * 2;
                double radial = Math.Sqrt(Math.Max(0, 1 - y * (double)y));
                Vector3 direction = SurfaceNav.Unit(new Vector3((float)(radial * Math.Cos(angle)), y, (float)(radial * Math.Sin(angle))));
                float originDistance = SurfaceNav.ArcDistance(origin, direction, gm.Planet.Radius);
                if (originDistance < NonNegative(config.minHeadquartersDistance)) continue;
                bool spaced = true;
                for (int i = 0; i < Nest.Active.Count; i++)
                    if (Nest.Active[i].Body == gm.Planet && SurfaceNav.ArcDistance(direction, Nest.Active[i].LocalDirection, gm.Planet.Radius) < NonNegative(config.minSpacing)) { spaced = false; break; }
                if (!spaced || !Free(direction, gm.Planet, NonNegative(config.footprintRadius))) continue;
                Nest nest = Nest.Spawn(gm, gm.Planet, direction, schedules.Count);
                if (nest == null) break;
                schedules.Add(new Schedule { Nest = nest, Deadline = NonNegative(config.firstSpawnDelay),
                    HeadquartersDistance = hasHeadquarters ? originDistance : 0 });
            }
        }

        /// <summary>
        /// 고리 배치 (7차 3단계). 고리마다 본부에서 distance 만큼 떨어진 원 위에 count 개를 고르게 놓는다: 방위 = 고리의 해시 시작각 + 360/count x 순번 + 해시 흔들림(±ringBearingJitterDegrees),
        /// 거리 = distance + 해시 흔들림(±ringDistanceJitter, 늘 이 범위 안). 자리가 minSpacing · 장애물 검사를 통과하지 못하면 같은 순번에서 시도마다 방위 흔들림 폭만 키워 다시 뽑고(placementAttempts 번까지) 그래도 없으면 그 둥지는 건너뛴다.
        /// StableId 는 놓인 순서(가까운 고리 먼저)다. 같은 seed 와 같은 월드면 언제나 같은 배치다.
        /// </summary>
        void PlaceRings(NestConfig config, Vector3 origin, bool hasHeadquarters)
        {
            float radius = gm.Planet.Radius;
            Vector3 forward = SurfaceNav.TangentToward(origin, origin, Vector3.forward);
            float spacing = NonNegative(config.minSpacing), footprint = NonNegative(config.footprintRadius);
            float distanceJitter = NonNegative(config.ringDistanceJitter), bearingJitter = NonNegative(config.ringBearingJitterDegrees);
            int attempts = Math.Max(1, config.placementAttempts);
            for (int ring = 0; ring < config.rings.Length; ring++)
            {
                NestRingConfig spec = config.rings[ring];
                if (spec == null) continue;
                float ringDistance = NonNegative(spec.distance);
                int count = Math.Max(0, spec.count);
                float phase = WorldHash.To01(WorldHash.Hash(config.seed, ring, -1)) * 360f + (SurfaceNav.Finite(config.ringRotationDegrees) ? config.ringRotationDegrees : 0f);
                for (int slot = 0; slot < count; slot++)
                {
                    for (int attempt = 0; attempt < attempts; attempt++)
                    {
                        float widen = 1f + Math.Min(attempt, 8) * .5f;   // 자리가 막혔으면 방위 흔들림 폭만 최대 5배까지 키워 다시 뽑는다 (거리는 늘 고리 안: 도착 시각을 설정으로 정하려는 것이므로)
                        float bearingNoise = WorldHash.To01(WorldHash.Hash(config.seed, ring * 4096 + slot, attempt, 1)) * 2 - 1;
                        float distanceNoise = WorldHash.To01(WorldHash.Hash(config.seed, ring * 4096 + slot, attempt, 2)) * 2 - 1;
                        float bearing = phase + 360f * slot / count + bearingNoise * bearingJitter * widen;
                        float meters = Math.Max(1f, ringDistance + distanceNoise * distanceJitter);
                        Vector3 direction = origin, heading = Quaternion.AngleAxis(bearing, origin) * forward;
                        SurfaceNav.Advance(ref direction, ref heading, meters, radius);
                        bool spaced = true;
                        for (int i = 0; i < Nest.Active.Count; i++)
                            if (Nest.Active[i].Body == gm.Planet && SurfaceNav.ArcDistance(direction, Nest.Active[i].LocalDirection, radius) < spacing) { spaced = false; break; }
                        if (!spaced || !Free(direction, gm.Planet, footprint)) continue;
                        Nest nest = Nest.Spawn(gm, gm.Planet, direction, schedules.Count);
                        if (nest == null) return;
                        schedules.Add(new Schedule { Nest = nest, Deadline = NonNegative(config.firstSpawnDelay),
                            HeadquartersDistance = hasHeadquarters ? SurfaceNav.ArcDistance(origin, direction, radius) : 0 });
                        break;
                    }
                }
            }
        }
        void OnEnable() => Register();
        void OnDisable() => Unregister();
        void Register() { if (registered || gm == null || !isActiveAndEnabled || gm.Sim == null) return; gm.Sim.Register(this, SimPhase.World); registered = true; }
        void Unregister() { if (registered && gm != null && gm.Sim != null) gm.Sim.Unregister(this); registered = false; }
        void Update()
        {
            if (SimulationLoop.IsDriving) return;
            SimStep(Time.deltaTime);
        }
        public void SimStep(float h)
        {
            if (!isActiveAndEnabled || !Running || gm == null || gm.State != GameState.Playing || !(h > 0) || !SurfaceNav.Finite(h)) return;
            elapsed += h;
            while (gm.State == GameState.Playing)
            {
                // 큰 h도 작은 스텝과 같은 기한순으로 처리한다. 막힘/상한은 밀린 물량을 버리고 다음 기한으로 넘긴다.
                Schedule schedule = null;
                for (int i = 0; i < schedules.Count; i++)
                {
                    Schedule next = schedules[i];
                    if (next.Nest == null || !next.Nest.IsPresent || elapsed < next.Deadline) continue;
                    if (schedule == null || next.Deadline < schedule.Deadline
                        || next.Deadline == schedule.Deadline && (next.HeadquartersDistance < schedule.HeadquartersDistance
                            || next.HeadquartersDistance == schedule.HeadquartersDistance && next.Nest.StableId < schedule.Nest.StableId))
                        schedule = next;
                }
                if (schedule == null) break;
                Action<NativeSpawnTrace> trace = Trace;
                double due = schedule.Deadline;
                int sequenceBefore = schedule.Sequence;
                int stage = StageAt(schedule.Deadline);
                int cap = At(gm.Config.nest.populationCaps, stage);
                int nativeCount = 0;
                for (int a = 0; a < Enemy.Active.Count; a++)
                    if (Enemy.Active[a].Manager == gm && (Enemy.Active[a].Archetype == EnemyKind.Spider || Enemy.Active[a].Archetype == EnemyKind.Insect)) nativeCount++;
                int requested = At(gm.Config.nest.groupSizes, stage);
                int count = Math.Min(requested, Math.Max(0, cap - nativeCount));
                int globalBefore = Enemy.Active.Count, globalCap = Math.Max(0, gm.Config.enemy.maxActive);
                int processed = 0, spawned = 0, noFree = 0, factoryFailures = 0;
                bool blocked = count <= 0 || Enemy.Active.Count >= Math.Max(0, gm.Config.enemy.maxActive);
                for (int n = 0; n < count && Enemy.Active.Count < Math.Max(0, gm.Config.enemy.maxActive); n++)
                {
                    processed++;
                    if (!TrySpawnDirection(schedule, out Vector3 direction)) { noFree++; blocked = true; continue; }
                    ulong roll = WorldHash.Hash(gm.Config.nest.seed, schedule.Nest.StableId, schedule.Sequence++, n);
                    NativeEnemyTier tier = gm.Config.enemy.ChooseNative(due, WorldHash.To01(roll));
                    Enemy enemy = Enemy.SpawnNative(gm, tier, gm.Planet, direction);
                    if (enemy != null)
                    {
                        SpawnedCount++; spawned++;
                        if (trace != null)
                            trace(new NativeSpawnTrace(NativeSpawnTraceStage.Spawned, NativeSpawnOutcomes.Spawned,
                                gm, this, schedule.Nest, enemy, gm.PlayTime, elapsed, due, double.NaN, stage,
                                sequenceBefore, schedule.Sequence, nativeCount, cap, globalBefore, globalCap, n, direction,
                                new NativeSpawnCounts(1, 1, 1, 0, 0, 0, 0), blocked));
                    }
                    else factoryFailures++;
                }
                schedule.Deadline = blocked ? elapsed + Positive(At(gm.Config.nest.spawnIntervals, StageAt(elapsed)))
                    : schedule.Deadline + Positive(At(gm.Config.nest.spawnIntervals, stage));
                if (trace != null)
                {
                    int nativeDenied = requested - count, globalDenied = count - processed;
                    NativeSpawnOutcomes outcomes = NativeSpawnOutcomes.None;
                    if (spawned > 0) outcomes |= NativeSpawnOutcomes.Spawned;
                    if (nativeDenied > 0) outcomes |= NativeSpawnOutcomes.NativeCap;
                    if (globalDenied > 0) outcomes |= NativeSpawnOutcomes.GlobalCap;
                    if (noFree > 0) outcomes |= NativeSpawnOutcomes.NoFree;
                    if (factoryFailures > 0) outcomes |= NativeSpawnOutcomes.FactoryFailure;
                    trace(new NativeSpawnTrace(NativeSpawnTraceStage.DeadlineCompleted, outcomes, gm, this,
                        schedule.Nest, null, gm.PlayTime, elapsed, due, schedule.Deadline, stage, sequenceBefore,
                        schedule.Sequence, nativeCount, cap, globalBefore, globalCap, -1, schedule.Nest.LocalDirection,
                        new NativeSpawnCounts(requested, processed, spawned, nativeDenied, globalDenied, noFree, factoryFailures), blocked));
                }
            }
        }
        int StageAt(double time)
        {
            int length = Math.Max(gm.Config.nest.spawnIntervals?.Length ?? 0, Math.Max(gm.Config.nest.groupSizes?.Length ?? 0, gm.Config.nest.populationCaps?.Length ?? 0));
            return Math.Min(Math.Max(0, length - 1), (int)Math.Min(int.MaxValue, Math.Floor(Math.Max(0, time) / Positive(gm.Config.nest.stageSeconds))));
        }
        bool TrySpawnDirection(Schedule schedule, out Vector3 result)
        {
            Vector3 center = schedule.Nest.LocalDirection;
            Vector3 forward = SurfaceNav.TangentToward(center, center, Vector3.forward);
            int attempts = Math.Max(0, gm.Config.nest.spawnAttempts);
            for (int i = 0; i < attempts; i++)
            {
                float angle = WorldHash.To01(WorldHash.Hash(gm.Config.nest.seed, schedule.Nest.StableId, schedule.Sequence, i)) * 360;
                Vector3 candidate = center, heading = Quaternion.AngleAxis(angle, center) * forward;
                SurfaceNav.Advance(ref candidate, ref heading, NonNegative(gm.Config.nest.spawnRing), gm.Planet.Radius);
                if (Free(candidate, gm.Planet, NonNegative(gm.Config.nav.agentRadius) + NonNegative(gm.Config.nav.clearance))) { result = candidate; return true; }
            }
            schedule.Sequence++;
            result = center; return false;
        }
        bool Free(Vector3 direction, CelestialBody body, float radius)
        {
            gm.Navigation.QueryObstacles(body, direction, radius, obstacles);
            return SurfaceNav.ClearArc(direction, direction, body.Radius, radius, 0, obstacles);
        }
        static int At(int[] values, int index) => values != null && values.Length > 0 ? Math.Max(0, values[Math.Min(index, values.Length - 1)]) : 0;
        static float At(float[] values, int index) => values != null && values.Length > 0 ? values[Math.Min(index, values.Length - 1)] : 0;
        static float NonNegative(float value) => SurfaceNav.Finite(value) ? Mathf.Max(0, value) : 0;
        static float Positive(float value) => Mathf.Max(SurfaceNav.PositionEpsilon, NonNegative(value));
    }
}
