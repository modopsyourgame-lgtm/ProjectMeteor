using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    public enum SurfaceMoveMode { Ground, Flying }

    public enum SurfaceMoverTraceStage { Snapshot, StepStart, PathInstalled, PathSearchFailed, PathCancelled, StepEnd, ProgressReset, PathProgressReset, GoalProgressReset, GoalStalled, RecoveryRepath, RecoveryRelocated, RecoveryFailed }
    public enum SurfaceMoverPathCancelReason { None, Configure, DestinationChanged, ActualOverlapEscape, PlanningBandEscape, InvalidPlannedArc, StuckGuard, ActualStepRejected, RecoveryRepath, RecoveryRelocation }

    /// <summary>진단 전용 값 스냅샷. 콜백이 없으면 생성하지 않으며 이동 판단이나 타이머를 바꾸지 않는다.</summary>
    public readonly struct SurfaceMoverTrace
    {
        public readonly SurfaceMoverTraceStage Stage;
        public readonly SurfaceMoverPathCancelReason Reason;
        public readonly long Tick;
        public readonly int PathGeneration, PathIndex, PathCount, PathSearchCount;
        public readonly Vector3 Before, After, Heading, Desired, ProgressOrigin, Destination, Waypoint;
        public readonly float StuckSeconds, NoGoalProgress, RepathRemaining, BestRemaining, RemainingDistance, StepSeconds, WaypointDistance;
        public readonly double ElapsedSeconds, PathAge;
        public readonly float PathStuckSeconds, PathProgressDistance, GoalStuckSeconds, GoalBestRemaining;
        public readonly int GoalStuckCount, RecoveryRepathCount, RecoveryRelocationCount, RecoveryAttemptCount;
        public readonly double RecoveryRelocationDistance;

        internal SurfaceMoverTrace(SurfaceMoverTraceStage stage, SurfaceMoverPathCancelReason reason, long tick,
            int generation, int pathIndex, int pathCount, int pathSearchCount, Vector3 before, Vector3 after, Vector3 heading,
            Vector3 desired, Vector3 progressOrigin, Vector3 destination, Vector3 waypoint, float stuckSeconds,
            float noGoalProgress, float repathRemaining, float bestRemaining, float remainingDistance, float stepSeconds,
            float waypointDistance, double elapsedSeconds, double pathAge, float pathStuckSeconds, float pathProgressDistance,
            float goalStuckSeconds, float goalBestRemaining, int goalStuckCount, int recoveryRepathCount, int recoveryRelocationCount,
            int recoveryAttemptCount, double recoveryRelocationDistance)
        {
            Stage=stage; Reason=reason; Tick=tick; PathGeneration=generation; PathIndex=pathIndex; PathCount=pathCount; PathSearchCount=pathSearchCount;
            Before=before; After=after; Heading=heading; Desired=desired; ProgressOrigin=progressOrigin; Destination=destination; Waypoint=waypoint;
            StuckSeconds=stuckSeconds; NoGoalProgress=noGoalProgress; RepathRemaining=repathRemaining; BestRemaining=bestRemaining;
            RemainingDistance=remainingDistance; StepSeconds=stepSeconds; WaypointDistance=waypointDistance; ElapsedSeconds=elapsedSeconds; PathAge=pathAge;
            PathStuckSeconds=pathStuckSeconds; PathProgressDistance=pathProgressDistance; GoalStuckSeconds=goalStuckSeconds; GoalBestRemaining=goalBestRemaining;
            GoalStuckCount=goalStuckCount; RecoveryRepathCount=recoveryRepathCount; RecoveryRelocationCount=recoveryRelocationCount;
            RecoveryAttemptCount=recoveryAttemptCount; RecoveryRelocationDistance=recoveryRelocationDistance;
        }
    }

    /// <summary>천체 로컬 지표 이동기. 전투 객체가 외부 구동할 때는 자동 Update/시뮬레이션 등록을 끈다.</summary>
    public sealed class SurfaceMover : MonoBehaviour, ISimStep
    {
        GameManager gm;
        CelestialBody body;
        SurfaceNavigation navigation;
        Vector3 up = Vector3.up, heading = Vector3.forward, destination, queryOrigin, progressOrigin;
        bool hasDestination, registered, externallyDriven, cacheValid;
        int structureVersion, nestVersion, shipVersion, side, pathIndex;
        ResourceField cachedResources;
        float stoppingDistance, cachedRadius, noGoalProgress, bestRemaining, repathRemaining, stuckSeconds;
        readonly List<NavObstacle> obstacles = new List<NavObstacle>();
        readonly List<NavObstacle> planningObstacles = new List<NavObstacle>();
        readonly List<NavObstacle> recoveryObstacles = new List<NavObstacle>();
        readonly List<ChunkId> cells = new List<ChunkId>();
        readonly List<int> versions = new List<int>();
        readonly List<Vector3> path = new List<Vector3>();
        readonly NavWorkspace workspace = new NavWorkspace();
        int tracePathGeneration;
        double traceElapsedSeconds, tracePathInstalledAt;
        Vector3 traceBefore, traceDesired;
        float traceStepSeconds;
        double pathStuckTime, goalStuckTime, recoveryLastAttempt;
        float pathProgressDistance, pathBestRemaining, goalBestRemaining;
        int pathClockIndex = -1, recoveryStage;
        bool goalStallReported;
        Vector3 pathDestination;
        float pathStoppingDistance;
        bool trackedGoalDirty;
        double targetMotionOffset;

        /// <summary>선택적인 읽기 전용 관찰 콜백. 문자열이나 스냅샷 저장은 호출자가 맡는다.</summary>
        public Action<SurfaceMoverTrace> Trace { get; set; }
        public SurfaceMoverTrace TraceSnapshot => CaptureTrace(SurfaceMoverTraceStage.Snapshot, SurfaceMoverPathCancelReason.None, traceBefore);

        SurfaceMoverTrace CaptureTrace(SurfaceMoverTraceStage stage, SurfaceMoverPathCancelReason reason, Vector3 before)
        {
            bool activePath = pathIndex < path.Count;
            Vector3 waypoint = activePath ? path[pathIndex] : Vector3.zero;
            return new SurfaceMoverTrace(stage, reason, StepCount, tracePathGeneration, pathIndex, path.Count, PathSearchCount,
                before, up, heading, traceDesired, progressOrigin, destination, waypoint, stuckSeconds, noGoalProgress,
                repathRemaining, bestRemaining, RemainingDistance, traceStepSeconds,
                activePath && body != null ? SurfaceNav.ArcDistance(up, waypoint, body.Radius) : 0f,
                traceElapsedSeconds, tracePathGeneration > 0 ? Math.Max(0, traceElapsedSeconds - tracePathInstalledAt) : 0,
                PathStuckSeconds, PathProgressDistance, GoalStuckSeconds, goalBestRemaining, GoalStuckCount,
                RecoveryRepathCount, RecoveryRelocationCount, RecoveryAttemptCount, RecoveryRelocationDistance);
        }
        void EmitTrace(SurfaceMoverTraceStage stage, SurfaceMoverPathCancelReason reason, Vector3 before)
        {
            Action<SurfaceMoverTrace> callback = Trace;
            if (callback != null) callback(CaptureTrace(stage, reason, before));
        }
        void TraceCancellation(SurfaceMoverPathCancelReason reason, Vector3 before)
        {
            if (pathIndex < path.Count) EmitTrace(SurfaceMoverTraceStage.PathCancelled, reason, before);
        }

        public CelestialBody Body => body;
        public Vector3 LocalDirection => up;
        public SurfaceMoveMode Mode { get; private set; }
        public float Altitude => Mode == SurfaceMoveMode.Flying && gm != null ? NonNegative(gm.Config.nav.flightAltitude) : 0f;
        public float RemainingDistance => hasDestination && body != null ? Mathf.Max(0f, SurfaceNav.ArcDistance(up, destination, body.Radius) - stoppingDistance) : 0f;
        public float ArrivalTolerance => body != null ? Mathf.Max(SurfaceNav.PositionEpsilon, body.Radius * 2e-7f) : SurfaceNav.PositionEpsilon;
        public bool Reached => hasDestination && RemainingDistance <= ArrivalTolerance;
        public float StuckSeconds => stuckSeconds;
        public float PathStuckSeconds => (float)pathStuckTime;
        public float PathProgressDistance => pathProgressDistance;
        public float GoalStuckSeconds => (float)goalStuckTime;
        public int GoalStuckCount { get; private set; }
        public bool RecoveryAllowed { get; set; } = true;
        public int RecoveryRepathCount { get; private set; }
        public int RecoveryRelocationCount { get; private set; }
        public int RecoveryAttemptCount { get; private set; }
        public double RecoveryRelocationDistance { get; private set; }
        public double TotalDistance { get; private set; }
        public long StepCount { get; private set; }
        public int PathSearchCount { get; private set; }
        public int ObstacleCount => obstacles.Count;
        public long DepenetrationStepCount { get; private set; }
        public long PlanningEgressStepCount { get; private set; }
        public bool ExternallyDriven
        {
            get => externallyDriven;
            set { if (externallyDriven == value) return; externallyDriven = value; Unregister(); Register(); }
        }

        public void Configure(GameManager gm, CelestialBody body, Vector3 localDirection, SurfaceMoveMode mode)
        {
            TraceCancellation(SurfaceMoverPathCancelReason.Configure, up);
            Unregister();
            this.gm = gm; this.body = body;
            navigation = gm != null ? gm.Navigation : null;
            Mode = mode == SurfaceMoveMode.Flying ? SurfaceMoveMode.Flying : SurfaceMoveMode.Ground;
            up = SurfaceNav.Unit(localDirection); heading = SurfaceNav.TangentToward(up, up, Vector3.forward);
            hasDestination = false; cacheValid = false; path.Clear(); pathIndex = 0; side = 0;
            stuckSeconds = 0; noGoalProgress = 0; repathRemaining = 0; progressOrigin = up;
            TotalDistance = 0; StepCount = 0; PathSearchCount = 0; DepenetrationStepCount = 0; PlanningEgressStepCount = 0;
            tracePathGeneration = 0; traceElapsedSeconds = 0; tracePathInstalledAt = 0;
            traceBefore = up; traceDesired = heading; traceStepSeconds = 0;
            targetMotionOffset = 0; trackedGoalDirty = false;
            ResetPathClock(); ResetGoalClock();
            GoalStuckCount = 0; RecoveryRepathCount = 0; RecoveryRelocationCount = 0; RecoveryAttemptCount = 0; RecoveryRelocationDistance = 0;
            if (body != null) { transform.SetParent(body.transform, false); WriteTransform(); }
            Register();
        }

        public void SetDestination(Vector3 localDirection, float stoppingDistance)
        {
            Vector3 normalized = SurfaceNav.Unit(localDirection);
            float stop = NonNegative(stoppingDistance);
            if (hasDestination && destination.Equals(normalized) && this.stoppingDistance.Equals(stop)) return;
            TraceCancellation(SurfaceMoverPathCancelReason.DestinationChanged, up);
            destination = normalized; this.stoppingDistance = stop;
            hasDestination = true; path.Clear(); pathIndex = 0; side = 0;
            targetMotionOffset = 0; trackedGoalDirty = false;
            bestRemaining = RemainingDistance; noGoalProgress = 0; repathRemaining = 0;
            progressOrigin = up; stuckSeconds = 0;
            ResetPathClock(); ResetGoalClock();
        }

        /// <summary>같은 배우의 움직임은 경로/정체 시계를 보존한다. 새 배우는 좌표가 같아도 새 추적으로 시작한다.</summary>
        public void SetDestination(Vector3 localDirection, float stoppingDistance, bool sameTarget)
        {
            if (!sameTarget || !hasDestination)
            {
                hasDestination = false; // 기존 두 인자 API의 동일 좌표 최적화를 새 표적에는 적용하지 않는다.
                SetDestination(localDirection, stoppingDistance);
                return;
            }
            Vector3 normalized = SurfaceNav.Unit(localDirection);
            float stop = NonNegative(stoppingDistance);
            if (destination.Equals(normalized) && this.stoppingDistance.Equals(stop)) return;
            float oldDistance = RemainingDistance;
            destination = normalized; this.stoppingDistance = stop;
            targetMotionOffset += (double)RemainingDistance - oldDistance;
            trackedGoalDirty = pathIndex < path.Count && (SurfaceNav.ArcDistance(pathDestination, destination, body.Radius) >= Positive(gm.Config.nav.progressDistance)
                || !pathStoppingDistance.Equals(stop));
            if (Reached) ResetGoalClock();
        }

        // A short combat sidestep must fit the existing building/resource clearance along the
        // entire arc. Normal SimStep still validates each physical step if an obstacle changes.
        internal bool TrySetClearWaypoint(Vector3 localDirection)
        {
            if (gm == null || body == null || Mode != SurfaceMoveMode.Ground) return false;
            SurfaceNavConfig config = gm.Config.nav;
            RefreshObstacles(config);
            if (!SurfaceNav.ClearArc(up,localDirection,body.Radius,NonNegative(config.agentRadius),NonNegative(config.clearance)+ArrivalTolerance,obstacles)) return false;
            SetDestination(localDirection,0);
            return true;
        }

        void OnEnable() => Register();
        void OnDisable() => Unregister();
        void Register()
        {
            if (registered || externallyDriven || !isActiveAndEnabled || gm == null || gm.Sim == null) return;
            gm.Sim.Register(this, SimPhase.World); registered = true;
        }
        void Unregister()
        {
            if (registered && gm != null && gm.Sim != null) gm.Sim.Unregister(this);
            registered = false;
        }
        void Update()
        {
            if (SimulationLoop.IsDriving) return;
            if (!externallyDriven) SimStep(Time.deltaTime);
        }

        public void SimStep(float h)
        {
            if (!isActiveAndEnabled || gm == null || body == null || gm.State != GameState.Playing || !hasDestination || !(h > 0f) || !SurfaceNav.Finite(h)) return;
            SurfaceNavConfig config = gm.Config.nav;
            float speed = NonNegative(Mode == SurfaceMoveMode.Flying ? config.flightSpeed : config.groundSpeed);
            if (!(speed > 0f)) return;
            float stepSeconds = Positive(config.maxSubstepSeconds);
            stepSeconds = Math.Min(stepSeconds, Positive(config.maxSubstepDistance) / speed);
            double remaining = h;
            while (remaining > 0)
            {
                if (Reached)
                {
                    if (Mode == SurfaceMoveMode.Flying) break;
                    RefreshObstacles(config);
                    if (!SurfaceNav.IsOverlapping(up, body.Radius, NonNegative(config.agentRadius), NonNegative(config.clearance), obstacles)) break;
                }
                float dt = (float)Math.Min(remaining, stepSeconds);
                MoveOne(dt, speed, config);
                remaining -= dt;
                if (remaining < h * 1e-12) break;
            }
            WriteTransform();
        }

        float QueryRadius(SurfaceNavConfig config)
        {
            int size = Math.Max(3, Math.Min(129, config.localGridSize));
            float gridExtent = (size / 2) * Positive(config.localGridSpacing) * Mathf.Sqrt(2f);
            return Mathf.Max(NonNegative(config.queryRadius), Mathf.Max(gridExtent + NonNegative(config.queryRefreshMeters) + NonNegative(config.agentRadius) + NonNegative(config.clearance), NonNegative(config.lookahead)));
        }
        void RefreshObstacles(SurfaceNavConfig config)
        {
            if (navigation == null) navigation = gm.Navigation;
            float radius = QueryRadius(config);
            if (cacheValid && structureVersion == Building.StructureVersion && nestVersion == Nest.Version && shipVersion == InvasionShip.ObstacleVersion && cachedRadius.Equals(radius)
                && SurfaceNav.ArcDistance(queryOrigin, up, body.Radius) < Positive(config.queryRefreshMeters)
                && navigation.VersionsMatch(body, cachedResources, cells, versions)) return;
            navigation.QueryObstacles(body, up, radius, obstacles);
            navigation.CaptureVersions(body, up, radius, cells, versions);
            cachedResources = navigation.ActiveResources; structureVersion = Building.StructureVersion;
            nestVersion = Nest.Version; shipVersion = InvasionShip.ObstacleVersion;
            cachedRadius = radius; queryOrigin = up; cacheValid = true;
        }

        Vector3 ApproachGoal() => ApproachGoal(up);
        Vector3 ApproachGoal(Vector3 from)
        {
            Vector3 goal = destination;
            if (stoppingDistance <= 0f) return goal;
            Vector3 towardUs = SurfaceNav.TangentToward(goal, from, -heading);
            SurfaceNav.Advance(ref goal, ref towardUs, stoppingDistance + ArrivalTolerance * .5f, body.Radius);
            return goal;
        }

        void BuildPlanningObstacles(float agent, float clearance)
        {
            planningObstacles.Clear();
            float margin = ArrivalTolerance;
            for (int i = 0; i < obstacles.Count; i++)
            {
                NavObstacle obstacle = obstacles[i];
                bool destinationBoundary = SurfaceNav.ArcDistance(destination, obstacle.LocalDirection, body.Radius) <= margin
                    && Math.Abs((double)obstacle.Radius + agent + clearance - stoppingDistance) <= margin;
                planningObstacles.Add(new NavObstacle(obstacle, obstacle.Radius + (destinationBoundary ? 0f : margin)));
            }
        }

        void MoveOne(float dt, float speed, SurfaceNavConfig config)
        {
            StepCount++;
            float altitude = Altitude, movementRadius = body.Radius + altitude;
            float distance = Mathf.Min(speed * dt, RemainingDistance * movementRadius / body.Radius);
            float agent = NonNegative(config.agentRadius), clearance = NonNegative(config.clearance);
            Vector3 before = up;
            Vector3 desired = SurfaceNav.TangentToward(up, destination, heading);
            traceBefore = before; traceDesired = desired; traceStepSeconds = dt;
            EmitTrace(SurfaceMoverTraceStage.StepStart, SurfaceMoverPathCancelReason.None, before);
            if (Mode == SurfaceMoveMode.Ground)
            {
                RefreshObstacles(config);
                if (SurfaceNav.IsOverlapping(up, body.Radius, agent, clearance, obstacles))
                {
                    if (SurfaceNav.TryEscape(up, heading, speed * dt, body.Radius, agent, clearance, obstacles, out Vector3 escaped, out Vector3 escapedHeading))
                    {
                        up = escaped; heading = escapedHeading; DepenetrationStepCount++;
                        if (Trace != null) traceDesired = SurfaceNav.TangentToward(before, up, heading);
                        TraceCancellation(SurfaceMoverPathCancelReason.ActualOverlapEscape, before);
                        path.Clear(); pathIndex = 0; noGoalProgress = 0f;
                    }
                    TrackProgress(before, movementRadius, dt, config);
                    return;
                }
                BuildPlanningObstacles(agent, clearance);
                if (SurfaceNav.IsOverlapping(up, body.Radius, agent, clearance, planningObstacles))
                {
                    bool moved = false;
                    if (SurfaceNav.TryEscape(up, heading, speed * dt, body.Radius, agent, clearance, planningObstacles, out Vector3 escaped, out Vector3 escapedHeading)
                        && SurfaceNav.ClearArc(up, escaped, body.Radius, agent, clearance, obstacles))
                    { up = escaped; heading = escapedHeading; moved = true; }
                    else
                    {
                        // 수치 여유만 겹치는 합법적인 시작점은 실제 짧은 호로도 이탈을 시도한다. 실제 원을 통과하는 이동은 허용하지 않는다.
                        Vector3 fallback = SurfaceNav.ChooseHeading(up, desired, body.Radius, agent, clearance, speed * dt, obstacles, ref side);
                        if (fallback.sqrMagnitude > 1e-12f)
                        {
                            Vector3 next = up, nextHeading = fallback;
                            SurfaceNav.Advance(ref next, ref nextHeading, speed * dt, body.Radius);
                            if (SurfaceNav.ClearArc(up, next, body.Radius, agent, clearance, obstacles)) { up = next; heading = nextHeading; moved = true; }
                        }
                    }
                    if (moved)
                    {
                        PlanningEgressStepCount++;
                        if (Trace != null) traceDesired = SurfaceNav.TangentToward(before, up, heading);
                        TraceCancellation(SurfaceMoverPathCancelReason.PlanningBandEscape, before);
                        path.Clear(); pathIndex = 0;
                    }
                    TrackProgress(before, movementRadius, dt, config);
                    return;
                }
                int previousIndex = pathIndex;
                while (pathIndex < path.Count && SurfaceNav.ArcDistance(up, path[pathIndex], body.Radius) <= ArrivalTolerance) pathIndex++;
                if (pathIndex != previousIndex) ResetPathClock();
                if (pathIndex < path.Count && !SurfaceNav.ClearArc(up, path[pathIndex], body.Radius, agent, clearance, planningObstacles))
                {
                    TraceCancellation(SurfaceMoverPathCancelReason.InvalidPlannedArc, before);
                    path.Clear(); pathIndex = 0;
                }
                if (pathIndex < path.Count && pathStuckTime >= NonNegative(config.stuckSeconds))
                {
                    TraceCancellation(SurfaceMoverPathCancelReason.StuckGuard, before);
                    path.Clear(); pathIndex = 0;
                }
                repathRemaining = Mathf.Max(0f, repathRemaining - dt);
                if (trackedGoalDirty && pathIndex < path.Count && repathRemaining <= 0f)
                {
                    // 매 표적 갱신마다 경로를 버리지 않고 기존 재탐색 간격에 맞춰 최신 끝점으로 갱신한다.
                    PathSearchCount++;
                    pathIndex = 0;
                    bool found = SurfaceNav.FindPath(up, ApproachGoal(), body.Radius, agent, clearance, planningObstacles, config.localGridSize, Positive(config.localGridSpacing), workspace, path);
                    repathRemaining = NonNegative(config.repathSeconds); trackedGoalDirty = false;
                    ResetPathClock();
                    if (found) RecordPathInstallation(before);
                    else EmitTrace(SurfaceMoverTraceStage.PathSearchFailed, SurfaceMoverPathCancelReason.None, before);
                }
                if (pathIndex >= path.Count && noGoalProgress >= NonNegative(config.stuckSeconds) && repathRemaining <= 0f)
                {
                    PathSearchCount++; pathIndex = 0;
                    bool found = SurfaceNav.FindPath(up, ApproachGoal(), body.Radius, agent, clearance, planningObstacles, config.localGridSize, Positive(config.localGridSpacing), workspace, path);
                    repathRemaining = NonNegative(config.repathSeconds);
                    noGoalProgress = 0f;
                    if (found)
                    {
                        ResetPathClock();
                        RecordPathInstallation(before);
                    }
                    else EmitTrace(SurfaceMoverTraceStage.PathSearchFailed, SurfaceMoverPathCancelReason.None, before);
                }
                if (pathIndex < path.Count)
                {
                    desired = SurfaceNav.TangentToward(up, path[pathIndex], heading);
                    distance = Mathf.Min(distance, SurfaceNav.ArcDistance(up, path[pathIndex], body.Radius));
                }
                else
                {
                    float goalDistance = SurfaceNav.ArcDistance(up, ApproachGoal(), body.Radius);
                    distance = Mathf.Min(distance, goalDistance);
                    desired = SurfaceNav.ChooseHeading(up, desired, body.Radius, agent, clearance, Mathf.Min(Positive(config.lookahead), goalDistance), planningObstacles, ref side);
                }
            }
            traceDesired = desired;
            if (desired.sqrMagnitude > 1e-12f)
            {
                Vector3 next = up, nextHeading = desired;
                SurfaceNav.Advance(ref next, ref nextHeading, distance, movementRadius);
                if (Mode == SurfaceMoveMode.Flying || SurfaceNav.ClearArc(up, next, body.Radius, agent, clearance, obstacles))
                { up = next; heading = nextHeading; }
                else
                {
                    // 긴 캐시 호가 허용돼도 float로 만든 실제 짧은 호는 달라질 수 있다. 거부된 경로를 붙든 채 정지하지 않는다.
                    TraceCancellation(SurfaceMoverPathCancelReason.ActualStepRejected, before);
                    path.Clear(); pathIndex = 0; side = 0;
                    Vector3 fallback = SurfaceNav.ChooseHeading(up, SurfaceNav.TangentToward(up, destination, heading), body.Radius,
                        agent, clearance, distance, planningObstacles, ref side);
                    if (fallback.sqrMagnitude > 1e-12f)
                    {
                        traceDesired = fallback;
                        next = up; nextHeading = fallback;
                        SurfaceNav.Advance(ref next, ref nextHeading, distance, body.Radius);
                        if (SurfaceNav.ClearArc(up, next, body.Radius, agent, clearance, obstacles)) { up = next; heading = nextHeading; }
                    }
                }
            }
            TrackProgress(before, movementRadius, dt, config);
        }

        void TrackProgress(Vector3 before, float movementRadius, float dt, SurfaceNavConfig config)
        {
            traceElapsedSeconds += dt;
            TotalDistance += SurfaceNav.ArcDistance(before, up, movementRadius);
            if (SurfaceNav.ArcDistance(progressOrigin, up, body.Radius) >= Positive(config.progressDistance))
            {
                progressOrigin = up; stuckSeconds = 0f;
                EmitTrace(SurfaceMoverTraceStage.ProgressReset, SurfaceMoverPathCancelReason.None, before);
            }
            else stuckSeconds += dt;
            float left = ProgressRemaining;
            if (left <= bestRemaining - Positive(config.progressDistance)) { bestRemaining = left; noGoalProgress = 0f; }
            else noGoalProgress += dt;
            if (Reached) { stuckSeconds = 0f; noGoalProgress = 0f; }
            UpdatePathProgress(dt, config);
            UpdateGoalProgress(dt, config, before);
            ApplySafetyRecovery(config);
            EmitTrace(SurfaceMoverTraceStage.StepEnd, SurfaceMoverPathCancelReason.None, before);
        }

        void ResetPathClock()
        {
            pathStuckTime = 0; pathProgressDistance = 0;
            pathClockIndex = pathIndex < path.Count ? pathIndex : -1;
            pathBestRemaining = pathClockIndex >= 0 && body != null ? SurfaceNav.ArcDistance(up, path[pathIndex], body.Radius) : 0f;
        }

        void UpdatePathProgress(float dt, SurfaceNavConfig config)
        {
            if (pathIndex >= path.Count) { ResetPathClock(); return; }
            if (pathClockIndex != pathIndex) ResetPathClock();
            float remaining = SurfaceNav.ArcDistance(up, path[pathIndex], body.Radius);
            if (remaining < pathBestRemaining)
            {
                pathProgressDistance += pathBestRemaining - remaining;
                pathBestRemaining = remaining;
            }
            if (pathProgressDistance >= Positive(config.progressDistance))
            {
                pathStuckTime = 0; pathProgressDistance = 0;
                EmitTrace(SurfaceMoverTraceStage.PathProgressReset, SurfaceMoverPathCancelReason.None, traceBefore);
            }
            else pathStuckTime += dt;
        }

        void ResetGoalClock()
        {
            goalStuckTime = 0; goalBestRemaining = ProgressRemaining; goalStallReported = false;
            recoveryStage = 0; recoveryLastAttempt = 0;
        }

        void UpdateGoalProgress(float dt, SurfaceNavConfig config, Vector3 before)
        {
            float remaining = ProgressRemaining;
            if (Reached || remaining <= goalBestRemaining - Positive(config.progressDistance))
            {
                ResetGoalClock();
                EmitTrace(SurfaceMoverTraceStage.GoalProgressReset, SurfaceMoverPathCancelReason.None, before);
                return;
            }
            goalStuckTime += dt;
            if (!goalStallReported && goalStuckTime >= Positive(config.goalStallSeconds))
            {
                GoalStuckCount++; goalStallReported = true;
                EmitTrace(SurfaceMoverTraceStage.GoalStalled, SurfaceMoverPathCancelReason.None, before);
            }
        }

        void ApplySafetyRecovery(SurfaceNavConfig config)
        {
            if (!RecoveryAllowed || !config.recoveryEnabled || Mode != SurfaceMoveMode.Ground || Reached) return;
            double delay = Positive(config.recoveryDelaySeconds);
            if (goalStuckTime < delay) return;
            if (recoveryStage == 0)
            {
                RecoveryRepathCount++; recoveryStage = 1; recoveryLastAttempt = goalStuckTime;
                TraceCancellation(SurfaceMoverPathCancelReason.RecoveryRepath, up);
                path.Clear(); pathIndex = 0;
                RefreshObstacles(config); BuildPlanningObstacles(NonNegative(config.agentRadius), NonNegative(config.clearance));
                PathSearchCount++;
                bool found = SurfaceNav.FindPath(up, ApproachGoal(), body.Radius, NonNegative(config.agentRadius), NonNegative(config.clearance),
                    planningObstacles, config.localGridSize, Positive(config.localGridSpacing), workspace, path);
                repathRemaining = NonNegative(config.repathSeconds); noGoalProgress = 0;
                ResetPathClock();
                if (found)
                {
                    RecordPathInstallation(up);
                }
                else EmitTrace(SurfaceMoverTraceStage.PathSearchFailed, SurfaceMoverPathCancelReason.None, up);
                EmitTrace(SurfaceMoverTraceStage.RecoveryRepath, SurfaceMoverPathCancelReason.None, up);
                return;
            }
            if (goalStuckTime - recoveryLastAttempt < delay) return;
            recoveryLastAttempt = goalStuckTime; RecoveryAttemptCount++;
            if (!TryFindRecoveryPoint(config, out Vector3 candidate))
            {
                EmitTrace(SurfaceMoverTraceStage.RecoveryFailed, SurfaceMoverPathCancelReason.None, up);
                return;
            }
            Vector3 before = up;
            double distance = ExactArcDistance(before, candidate);
            TraceCancellation(SurfaceMoverPathCancelReason.RecoveryRelocation, before);
            up = candidate; heading = SurfaceNav.TangentToward(up, destination, heading);
            RecoveryRelocationCount++; RecoveryRelocationDistance += distance;
            path.Clear(); pathIndex = 0; ResetPathClock();
            cacheValid = false; progressOrigin = up; stuckSeconds = 0;
            noGoalProgress = 0; bestRemaining = ProgressRemaining;
            // 이동과 점프를 분리한다. 목표 쪽으로 실제 .5m 이상 가까워졌을 때만 전역 정체 시계를 초기화한다.
            UpdateGoalProgress(0, config, before);
            EmitTrace(SurfaceMoverTraceStage.RecoveryRelocated, SurfaceMoverPathCancelReason.None, before);
        }

        bool TryFindRecoveryPoint(SurfaceNavConfig config, out Vector3 result)
        {
            result = up;
            float radius = NonNegative(config.recoverySearchRadius), spacing = Positive(config.recoverySearchStep);
            if (radius <= ArrivalTolerance) return false;
            int samples = Math.Max(1, config.recoveryDirectionSamples);
            int rings = (int)Math.Ceiling(radius / spacing);
            Vector3 toward = SurfaceNav.TangentToward(up, destination, heading);
            for (int ring = 1; ring <= rings; ring++)
            {
                float meters = Mathf.Min(radius, ring * spacing);
                double bestDistance = double.PositiveInfinity;
                float bestRemaining = float.PositiveInfinity;
                bool found = false;
                for (int sample = 0; sample < samples; sample++)
                {
                    Vector3 candidate = up, bearing = Quaternion.AngleAxis(sample * (360f / samples), up) * toward;
                    SurfaceNav.Advance(ref candidate, ref bearing, meters, body.Radius);
                    double distance = ExactArcDistance(up, candidate);
                    if (distance <= ArrivalTolerance || distance > radius + SurfaceNav.PositionEpsilon) continue;
                    if (!RecoveryPointIsClear(candidate, config)) continue;
                    float remaining = Mathf.Max(0, SurfaceNav.ArcDistance(candidate, destination, body.Radius) - stoppingDistance);
                    if (!found || distance < bestDistance - SurfaceNav.PositionEpsilon
                        || (Math.Abs(distance - bestDistance) <= SurfaceNav.PositionEpsilon && remaining < bestRemaining))
                    { result = candidate; bestDistance = distance; bestRemaining = remaining; found = true; }
                }
                if (found) return RecoveryPointIsClear(result, config); // 채택 직전에도 실제 장애물을 다시 조회한다.
            }
            return false;
        }

        bool RecoveryPointIsClear(Vector3 candidate, SurfaceNavConfig config)
        {
            float agent = NonNegative(config.agentRadius), clearance = NonNegative(config.clearance);
            Vector3 goal = ApproachGoal(candidate);
            float remaining = Mathf.Max(0, SurfaceNav.ArcDistance(candidate, destination, body.Radius) - stoppingDistance);
            float exitDistance = remaining <= ArrivalTolerance ? 0f : Mathf.Min(Positive(config.lookahead), SurfaceNav.ArcDistance(candidate, goal, body.Radius));
            navigation.QueryObstacles(body, candidate, exitDistance + agent + clearance, recoveryObstacles);
            if (!SurfaceNav.ClearArc(candidate, candidate, body.Radius, agent, clearance, recoveryObstacles)) return false;
            Vector3 end = candidate, direction = SurfaceNav.TangentToward(candidate, goal, heading);
            SurfaceNav.Advance(ref end, ref direction, exitDistance, body.Radius);
            return SurfaceNav.ClearArc(candidate, end, body.Radius, agent, clearance, recoveryObstacles);
        }

        double ExactArcDistance(Vector3 a, Vector3 b)
        {
            DVec3 first = DVec3.From(a).Normalized, last = DVec3.From(b).Normalized;
            return Math.Atan2(DVec3.Cross(first, last).Length, DVec3.Dot(first, last)) * body.Radius;
        }

        float ProgressRemaining => (float)((double)RemainingDistance - targetMotionOffset);
        void RecordPathInstallation(Vector3 before)
        {
            unchecked { tracePathGeneration++; }
            tracePathInstalledAt = traceElapsedSeconds;
            pathDestination = destination; pathStoppingDistance = stoppingDistance; trackedGoalDirty = false;
            EmitTrace(SurfaceMoverTraceStage.PathInstalled, SurfaceMoverPathCancelReason.None, before);
        }

        void WriteTransform()
        {
            transform.localPosition = up * (body.Radius + Altitude);
            transform.localRotation = SphereMath.SurfaceRotation(up, heading);
        }
        static float NonNegative(float value) => SurfaceNav.Finite(value) ? Mathf.Max(0f, value) : 0f;
        static float Positive(float value) => Mathf.Max(SurfaceNav.PositionEpsilon, NonNegative(value));
    }
}
