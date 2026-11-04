using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 채집 봇의 목표 선택 정책 (7차 4단계, 6차 독립 검사 M5): RatioMatch = 6차까지의 정책(광석이 나무의 3배에 못 미치면 광석, 아니면 나무 중 가장 가까운 것),
    /// NearestAny = 종류를 가리지 않고 가장 가까운 자원. 가격 · '포탑 5분'의 근거를 봇 1종 · 시드 1개가 아니라 정책 2종 x 시드 5개의 분포로 확인하려고 둘을 둔다.
    /// </summary>
    public enum HarvestPolicy { RatioMatch, NearestAny }

    // Test automation only: plans directions, but every world action uses the ordinary input source.
    public sealed class Phase6HarvestBot : IDisposable
    {
        public const double EndTime = 600;
        const float MoveCapture = 1f / 256, GatherCapture = 1f / 1024, StandMeters = 3.5f;
        const int StandSamples = 32;
        readonly GameManager gm;
        readonly int firstEngineFrame = Time.frameCount;
        readonly FakeInput input;
        readonly PlayerController player;
        readonly PlayerCameraRig rig;
        readonly GatheringController gather;
        readonly CelestialBody body;
        readonly List<ChunkId> cells = new List<ChunkId>();
        readonly List<ResourceNode> nodes = new List<ResourceNode>();
        readonly List<NavObstacle> obstacles = new List<NavObstacle>();
        readonly List<Vector3> stands = new List<Vector3>();
        readonly List<Vector3> path = new List<Vector3>();
        readonly NavWorkspace workspace = new NavWorkspace();
        readonly StringBuilder summary = new StringBuilder(), events = new StringBuilder();
        // Defense automation policy only: brake before a new heading, and sample near obstacles more often.
        // These are input-control decisions, not changes to navigation clearance or acceptance thresholds.
        const float DefenseHeadingDegrees = 1f, DefenseNearMarginMeters = 3f;
        struct WalkInputEvidence
        {
            public int BeforeFrame, AfterFrame, BeforeRespawns;
            public Vector3 Before, After, Waypoint, LocalVelocityBefore, LocalVelocityAfter, LocalForwardBefore, LocalForwardAfter;
            public Quaternion BodyRotationBefore, BodyRotationAfter;
            public Vector2 Look, Move;
            public float Yaw, VelocityAngle, RequestedCapture, ActualCapture;
            public double BeforeTime, AfterTime, BeforeMargin, AfterMargin;
            public string Mode;
        }
        WalkInputEvidence lastWalkInput;
        bool hasWalkInput;
        string previousSteeringMode;
        readonly ResourceCost initial;
        readonly double deadline;
        readonly bool fastDefense;
        readonly HarvestPolicy policy;
        readonly Action frameObserver;
        readonly Action<int> writeMinute;
        readonly string artifact;
        ResourceCost wantedBalance, collectionStart;
        double collectionStarted;
        bool collecting, verifyPartialHold;
        public double FirstWalletAffordSeconds { get; private set; } = double.NaN;
        public double FirstPureAffordSeconds { get; private set; } = double.NaN;
        public int PartialHoldChecks { get; private set; }
        ResourceCost previous, credits, debits, otherCredits, deathLoss, otherDebits;
        ResourceNode selected;
        ResourceHandle handle;
        bool hasTarget, acceptingReceipt, disposed;
        int observedStats, reserve, serial, nextMinute = 60, frames, engineFrames, deaths, respawns, pathSearches;
        float capture = MoveCapture;
        double walked, deadSeconds, lastDelta, lastProgressAt, bestGoal;
        string phase = "start";
        public ResourceCost Harvested { get; private set; }
        public string Failure { get; private set; }
        public int Receipts => serial;
        public double WalkedMeters => walked;
        public string OutputDirectory { get; }
        public string PartialPhase { get; private set; }
        public bool Finished => gm == null || gm.State != GameState.Playing || gm.PlayTime >= deadline - .000001;
        bool Interrupted => Finished || gm.PlayerHealth.IsDead || Failure != null;
        float Agent => Mathf.Max(gm.Config.player.radius, gm.Config.nav.agentRadius);
        float Clearance => gm.Config.nav.clearance;

        public Phase6HarvestBot(GameManager manager, FakeInput source, double endTime = EndTime, bool defenseProfile = false, Action observeFrame = null, string artifactName = "baseline_600s", HarvestPolicy harvestPolicy = HarvestPolicy.RatioMatch)
        {
            gm = manager; input = source; player = gm.Player; body = gm.Planet;
            deadline = endTime; fastDefense = defenseProfile; frameObserver = observeFrame; artifact = artifactName; policy = harvestPolicy;
            writeMinute = WriteMinute;
            rig = player.GetComponent<PlayerCameraRig>(); gather = player.GetComponent<GatheringController>();
            initial = previous = gm.Wallet.Balance; observedStats = gm.Stats.ResourcesCollected;
            deaths = gm.Stats.PlayerDeaths; respawns = gm.Stats.PlayerRespawns;
            string configured = Environment.GetEnvironmentVariable("METEOR_SHOT_DIR");
            OutputDirectory = Path.GetFullPath(string.IsNullOrEmpty(configured)
                ? Path.Combine(Application.dataPath, "..", "TestResults", "phase6measure", "baseline_" + DateTime.UtcNow.ToString("yyyyMMddTHHmmss", CultureInfo.InvariantCulture)) : configured);
            summary.AppendLine("minute,game_seconds,phase,partial,frames,last_game_delta,multiplier,effective_multiplier,substeps,substep_seconds,walk_m,dead_seconds,harvest_wood,harvest_ore,receipts,wallet_wood,wallet_ore,credits_wood,credits_ore,debits_wood,debits_ore,other_credit_wood,other_credit_ore,death_loss_wood,death_loss_ore,other_debit_wood,other_debit_ore,empty_slots,stats_collected,deaths,respawns,player_hp,hq_hp,planet_hp,target,remaining,progress,path_searches,loaded_cells,tick_engine_frames,total_engine_frames,failure");
            events.AppendLine("game_seconds,event,phase,target,detail");
            gm.Wallet.Changed += OnWalletChanged;
            Note("policy", (policy == HarvestPolicy.NearestAny ? "wanted=any_kind;" : "wanted=ore_if_O_lt_3W;") + "nearest_cap64_double_arc_cell_slot;stand3.5_ring32;Nav41x1.5_to_actual_WASD;move_x8_capture1/256;gather_x64_capture1/1024;all_transition_and_wait_time_included");
            if (fastDefense) Note("defense_input_profile", "activity_x8;far_max1/32;near_max1/64;binary_capture_bounds_half_waypoint_and_obstacle_margin;fine_fallback1/256;brake_turn1/256;stopped_full_yaw;aim1/128_converged_lt0.2deg_zero_tick_max8;hold_initial_wood_partial_release1/16;repeat_ore_after_receipt_progress0_period1_capture1/8;actual_velocity_stop;batch_same_ore_until_empty_or_affordable;heading1deg;actual_segment_ClearArc;no_escape_or_radius_change");
            Record(0);
        }

        public IEnumerator Run()
        {
            while (!Finished)
            {
                if (gm.PlayerHealth.IsDead || Failure != null)
                {
                    phase = gm.PlayerHealth.IsDead ? "respawn_wait" : "blocked_wait"; ClearActions();
                    yield return Tick(); continue;
                }
                yield return HarvestCycle();
                if (Finished) break;
                acceptingReceipt = false; ClearActions(); hasTarget = false;
            }
            PartialPhase = phase; acceptingReceipt = false; ClearActions();
            if (gm != null && gm.State != GameState.Playing) Fail("gameover_" + gm.EndReason);
            Record(gm != null && gm.PlayTime >= deadline - .000001 ? (int)(deadline / 60) : -1);
            Save();
        }

        IEnumerator HarvestCycle(ResourceKind? forcedKind = null)
        {
                phase = "move_multiplier"; yield return SetMultiplier(8, MoveCapture);
                if (Interrupted) yield break;
                ResourceKind? wanted = forcedKind;
                if (wanted == null && policy == HarvestPolicy.RatioMatch) wanted = (long)Harvested.Ore < 3L * Harvested.Wood ? ResourceKind.Ore : ResourceKind.Wood;
                if (fastDefense && collecting && policy == HarvestPolicy.RatioMatch)
                {
                    if (gm.Wallet.Ore >= wantedBalance.Ore) wanted = ResourceKind.Wood;
                    else if (gm.Wallet.Wood >= wantedBalance.Wood) wanted = ResourceKind.Ore;
                }
                phase = "nearest_search";
                if (!FindNearest(wanted, out selected, out double distance, out double searchRadius))
                { Fail("no_available_" + (wanted.HasValue ? wanted.Value.ToString() : "any")); yield break; }
                handle = new ResourceHandle(body, selected.Id); hasTarget = true;
                Note("selected", (wanted.HasValue ? wanted.Value.ToString() : "any") + ";distance=" + F(distance) + ";cap=" + F(searchRadius));
                MakeStands();
                bool aimed = false;
                for (int stand = 0; stand < stands.Count && !Interrupted; stand++)
                {
                    if (!gm.Resources.IsAvailable(handle)) { Note("target_unavailable", "before_approach"); break; }
                    phase = "walking"; yield return WalkTo(stands[stand]);
                    if (Interrupted) break;
                    phase = "aiming"; yield return Aim();
                    if (Interrupted) break;
                    phase = "stream_and_pick";
                    for (int wait = 0; wait < (fastDefense ? 20 : 64) && !Interrupted && !PicksSelected(); wait++) yield return Tick();
                    if (PicksSelected()) { aimed = true; break; }
                    Note("ray_blocked", "stand=" + stand + ";loaded=" + gm.Resources.LoadedCellCount);
                }
                if (!Interrupted && !aimed && gm.Resources.IsAvailable(handle)) Fail("no_stand_with_actual_pick");
                if (!Interrupted && aimed) yield return HarvestSelected();
        }
        public IEnumerator CollectOne(ResourceKind kind, bool checkPartialProgress = false)
        {
            verifyPartialHold = checkPartialProgress;
            yield return HarvestCycle(kind);
            verifyPartialHold = false; acceptingReceipt = false; ClearActions(); hasTarget = false;
        }
        public IEnumerator CollectFor(ResourceCost price, bool requirePureIncome = false)
        {
            wantedBalance = price; collectionStart = Harvested; collectionStarted = gm.PlayTime;
            FirstWalletAffordSeconds = FirstPureAffordSeconds = double.NaN; collecting = true;
            ObserveAffordability();
            while (!Finished && Failure == null && (!gm.Wallet.CanAfford(price) || requirePureIncome && double.IsNaN(FirstPureAffordSeconds)))
            {
                if (gm.PlayerHealth.IsDead) { phase = "respawn_wait"; ClearActions(); yield return Tick(); continue; }
                yield return HarvestCycle();
                acceptingReceipt = false; ClearActions(); hasTarget = false;
            }
            ObserveAffordability(); collecting = false;
            Note("collection_finished", "required=" + price.Wood + "/" + price.Ore + ";wallet_first_seconds=" + F(FirstWalletAffordSeconds)
                + ";pure_first_seconds=" + F(FirstPureAffordSeconds) + ";elapsed=" + F(gm.PlayTime - collectionStarted));
            Save();
        }
        void ObserveAffordability()
        {
            if (!collecting) return;
            if (double.IsNaN(FirstWalletAffordSeconds) && gm.Wallet.CanAfford(wantedBalance)) FirstWalletAffordSeconds = gm.PlayTime - collectionStarted;
            ResourceCost pure = Harvested - collectionStart;
            if (double.IsNaN(FirstPureAffordSeconds) && pure.Wood >= wantedBalance.Wood && pure.Ore >= wantedBalance.Ore)
                FirstPureAffordSeconds = gm.PlayTime - collectionStarted;
        }
        public IEnumerator WalkToDirection(Vector3 goal)
        {
            hasTarget = false; phase = "manual_walk"; yield return SetMultiplier(8, MoveCapture);
            yield return WalkTo(goal);
        }
        public IEnumerator AimAt(Func<Vector3> point)
        {
            phase = "manual_aim"; capture = fastDefense ? 1f / 128 : MoveCapture;
            if (fastDefense) { yield return AimConverged(point); yield break; }
            for (int i = 0; i < 6 && !Interrupted; i++) { SetLook(point()); yield return Tick(); }
            input.Look = Vector2.zero;
            if (!Interrupted) yield return Tick(); if (!Interrupted) yield return Tick();
        }
        public IEnumerator InputTick(string action = "manual_input")
        { phase = action; capture = fastDefense ? 1f / 128 : MoveCapture; yield return Tick(); }
        public IEnumerator UseMultiplier(int wanted, float requestedCapture) => SetMultiplier(wanted, requestedCapture);
        public void LogAction(string action, string detail) => Note(action, detail);

        bool FindNearest(ResourceKind? wanted, out ResourceNode bestNode, out double best, out double searched)
        {
            bestNode = default; best = double.PositiveInfinity; searched = 64;
            Vector3 origin = LocalPlayer(); double maximum = Math.PI * body.Radius;
            while (true)
            {
                ResourceMath.CellsInCap(origin, Math.Min(Math.PI, searched / body.Radius), gm.Config.resources.cellDepth, cells);
                foreach (ChunkId cell in cells)
                {
                    gm.Resources.GetNodes(body, cell, nodes);
                    foreach (ResourceNode node in nodes)
                    {
                        if (wanted.HasValue && node.Kind != wanted.Value || !gm.Resources.IsAvailable(new ResourceHandle(body, node.Id))) continue;
                        double d = Arc(origin, node.LocalDirection);
                        if (d < best || d == best && Compare(node.Id, bestNode.Id) < 0) { best = d; bestNode = node; }
                    }
                }
                if (best <= searched) return true;
                if (searched >= maximum) return false;
                searched = Math.Min(maximum, searched * 2);
            }
        }
        static int Compare(ResourceNodeId a, ResourceNodeId b)
        {
            int c = a.Cell.Face.CompareTo(b.Cell.Face); if (c != 0) return c;
            c = a.Cell.Depth.CompareTo(b.Cell.Depth); if (c != 0) return c;
            c = a.Cell.X.CompareTo(b.Cell.X); if (c != 0) return c;
            c = a.Cell.Y.CompareTo(b.Cell.Y); return c != 0 ? c : a.Slot.CompareTo(b.Slot);
        }
        void MakeStands()
        {
            stands.Clear(); Vector3 origin = LocalPlayer();
            Vector3 toward = SurfaceNav.TangentToward(selected.LocalDirection, origin, Vector3.forward);
            gm.Navigation.QueryObstacles(body, selected.LocalDirection, StandMeters + Agent + Clearance, obstacles);
            for (int i = 0; i < StandSamples; i++)
            {
                Vector3 direction = Quaternion.AngleAxis(i * 360f / StandSamples, selected.LocalDirection) * toward;
                double angle = StandMeters / body.Radius;
                Vector3 at = (selected.LocalDirection * (float)Math.Cos(angle) + direction * (float)Math.Sin(angle)).normalized;
                if (SurfaceNav.ClearArc(at, at, body.Radius, Agent, Clearance, obstacles)) stands.Add(at);
            }
            stands.Sort((a, b) => Arc(origin, a).CompareTo(Arc(origin, b)));
            Note("stand_candidates", "legal=" + stands.Count);
        }
        IEnumerator WalkTo(Vector3 goal)
        {
            Vector3 queryOrigin = Vector3.zero; bool queried = false; int index = 0, walkingFrames = 0;
            path.Clear(); bestGoal = Arc(LocalPlayer(), goal); lastProgressAt = gm.PlayTime;
            hasWalkInput = false; previousSteeringMode = null;
            while (!Interrupted && Arc(LocalPlayer(), goal) > .1)
            {
                if (fastDefense && walkingFrames++ >= 4500) { Fail("walking_exceeded_original_4500_frame_limit"); yield break; }
                if (hasTarget && !gm.Resources.IsAvailable(handle)) yield break;
                Vector3 current = LocalPlayer();
                if (!queried || Arc(queryOrigin, current) >= gm.Config.nav.queryRefreshMeters)
                {
                    float extent = (gm.Config.nav.localGridSize / 2) * gm.Config.nav.localGridSpacing * Mathf.Sqrt(2);
                    gm.Navigation.QueryObstacles(body, current, Mathf.Max(gm.Config.nav.queryRadius, extent + gm.Config.nav.queryRefreshMeters + Agent + Clearance), obstacles);
                    queryOrigin = current; queried = true; path.Clear(); index = 0;
                }
                while (index < path.Count && Arc(current, path[index]) <= .1) index++;
                if (index >= path.Count || !SurfaceNav.ClearArc(current, path[index], body.Radius, Agent, Clearance, obstacles))
                {
                    int priorCount = path.Count, priorIndex = index;
                    Vector3 priorWaypoint = index < path.Count ? path[index] : Vector3.zero;
                    pathSearches++;
                    if (!SurfaceNav.FindPath(current, goal, body.Radius, Agent, Clearance, obstacles,
                        gm.Config.nav.localGridSize, gm.Config.nav.localGridSpacing, workspace, path))
                    {
                        NavDiagnostic("no_nav_path", current, goal, queryOrigin, priorCount, priorIndex, priorWaypoint);
                        Fail("no_nav_path"); yield break;
                    }
                    index = 0;
                    if (fastDefense) Note("defense_path_installed", "source=" + V(current) + ";goal=" + V(goal) + ";first=" + V(path[0])
                        + ";points=" + path.Count + ";min_margin=" + F(MinMargin(current)));
                }
                Vector3 waypoint = path[index];
                Vector3 delta = Vector3.ProjectOnPlane(World(waypoint, gm.Config.player.eyeHeight) - player.transform.position, player.Up).normalized;
                float yaw = Vector3.SignedAngle(player.transform.forward, delta, player.Up);
                input.Look = new Vector2(Mathf.Clamp(yaw, -12, 12) / gm.Config.player.mouseSensitivity, 0);
                // Express the approach controller in m/s before converting it to normalized WASD.
                // Multiplying distance by three directly as input made the effective gain 3*8/s,
                // which kept full speed inside the physical braking distance and overshot legal stands.
                float desiredSpeed = Mathf.Clamp((float)(Arc(current, waypoint) - .04) * 3, 0, gm.Config.player.moveSpeed);
                input.Move = Mathf.Abs(yaw) < 35 ? new Vector2(0, desiredSpeed / gm.Config.player.moveSpeed) : Vector2.zero;
                capture = fastDefense && Arc(current, waypoint) > 3 ? 1f / 32 : MoveCapture;
                WalkInputEvidence evidence = default;
                if (fastDefense)
                {
                    Vector3 planarVelocity = Vector3.ProjectOnPlane(player.Velocity, player.Up);
                    float speed = planarVelocity.magnitude;
                    float velocityAngle = speed > .001f ? Vector3.Angle(planarVelocity, delta) : 0;
                    bool needsHeading = Mathf.Abs(yaw) > DefenseHeadingDegrees || velocityAngle > DefenseHeadingDegrees;
                    string mode = "track";
                    if (needsHeading)
                    {
                        // Braking preserves the existing heading: do not curve a fast inertial velocity through a corner.
                        input.Move = Vector2.zero;
                        if (speed > .001f) { input.Look = Vector2.zero; mode = "brake"; }
                        else
                        {
                            // A stationary mouse turn needs no artificial twelve-degree-per-render limit.
                            // Move remains zero until the next actual heading/velocity observation passes.
                            input.Look = new Vector2(yaw / gm.Config.player.mouseSensitivity, 0);
                            mode = "turn_in_place";
                        }
                    }
                    double margin = MinMargin(current);
                    capture = needsHeading ? MoveCapture : DefenseStraightCapture(Arc(current, waypoint), margin, speed, desiredSpeed, gm.Sim.Multiplier);
                    mode += capture == MoveCapture ? "_fine" : margin <= DefenseNearMarginMeters ? "_near_coarse" : "_far";
                    evidence = new WalkInputEvidence
                    {
                        BeforeFrame=Time.frameCount, BeforeRespawns=gm.Stats.PlayerRespawns,
                        Before=current, Waypoint=waypoint, LocalVelocityBefore=body.transform.InverseTransformDirection(player.Velocity),
                        LocalForwardBefore=body.transform.InverseTransformDirection(player.transform.forward), BodyRotationBefore=body.transform.rotation,
                        Look=input.Look, Move=input.Move, Yaw=yaw, VelocityAngle=velocityAngle, RequestedCapture=capture,
                        BeforeTime=gm.PlayTime, BeforeMargin=margin, Mode=mode
                    };
                    if (mode != previousSteeringMode)
                    {
                        Note("defense_control_mode", "mode=" + mode + ";source=" + V(current) + ";goal=" + V(goal) + ";waypoint=" + V(waypoint)
                            + ";velocity=" + V(evidence.LocalVelocityBefore) + ";yaw=" + F(yaw) + ";velocity_angle=" + F(velocityAngle)
                            + ";input_look=" + input.Look + ";input_move=" + input.Move + ";requested_capture=" + F(capture) + ";min_margin=" + F(margin));
                        previousSteeringMode = mode;
                    }
                }
                yield return Tick();
                if (fastDefense)
                {
                    evidence.After=LocalPlayer(); evidence.AfterTime=gm.PlayTime; evidence.ActualCapture=Time.captureDeltaTime;
                    evidence.AfterFrame=Time.frameCount;
                    evidence.LocalVelocityAfter=body.transform.InverseTransformDirection(player.Velocity);
                    evidence.LocalForwardAfter=body.transform.InverseTransformDirection(player.transform.forward);
                    evidence.BodyRotationAfter=body.transform.rotation; evidence.AfterMargin=MinMargin(evidence.After);
                    lastWalkInput=evidence; hasWalkInput=true;
                    // Check the actual body-local segment, including any engine/coroutine capture delay.
                    // A real death/respawn is not ordinary locomotion and is accounted by the existing ledger.
                    if (!gm.PlayerHealth.IsDead && evidence.BeforeRespawns == gm.Stats.PlayerRespawns
                        && !SurfaceNav.ClearArc(evidence.Before, evidence.After, body.Radius, Agent, Clearance, obstacles))
                    {
                        NavDiagnostic("actual_walk_crossed_navigation_obstacle", evidence.After, goal, queryOrigin, path.Count, index, waypoint);
                        Fail("actual_walk_crossed_navigation_obstacle"); yield break;
                    }
                }
                double remaining = Arc(LocalPlayer(), goal);
                if (bestGoal - remaining >= .5) { bestGoal = remaining; lastProgressAt = gm.PlayTime; }
                if (gm.PlayTime - lastProgressAt >= 10)
                {
                    NavDiagnostic("walking_no_goal_progress_10s", LocalPlayer(), goal, queryOrigin, path.Count, index, index < path.Count ? path[index] : Vector3.zero);
                    Fail("walking_no_goal_progress_10s"); yield break;
                }
            }
            Vector3 releasedAt = LocalPlayer(), releasedVelocity = player.Velocity;
            if (!Interrupted) Note("walk_keys_released", "local=" + V(releasedAt) + ";goal=" + V(goal) + ";stand_error=" + F(Arc(releasedAt, goal))
                + ";node_range=" + F(Arc(releasedAt, selected.LocalDirection)) + ";velocity=" + V(releasedVelocity) + ";planar_speed=" + F(Vector3.ProjectOnPlane(releasedVelocity, player.Up).magnitude)
                + ";min_margin_in_snapshot=" + F(MinMargin(releasedAt)));
            input.Move = input.Look = Vector2.zero;
            capture = MoveCapture;
            if (fastDefense)
            {
                double stopStarted = gm.PlayTime;
                while (!Interrupted && Vector3.ProjectOnPlane(player.Velocity, player.Up).sqrMagnitude > .000001f && gm.PlayTime - stopStarted < 2) yield return Tick();
                if (!Interrupted && Vector3.ProjectOnPlane(player.Velocity, player.Up).sqrMagnitude > .000001f) Fail("actual_velocity_did_not_stop");
            }
            else for (int i = 0; i < 12 && !Interrupted; i++) yield return Tick();
            if (!Interrupted)
            {
                gm.Navigation.QueryObstacles(body, LocalPlayer(), gm.Config.nav.queryRadius, obstacles);
                Note("walk_arrival", "stand_error=" + F(Arc(LocalPlayer(), goal)) + ";node_range=" + F(Arc(LocalPlayer(), selected.LocalDirection))
                    + ";local=" + V(LocalPlayer()) + ";goal=" + V(goal) + ";coast_m=" + F(Arc(releasedAt, LocalPlayer()))
                    + ";velocity_before=" + V(releasedVelocity) + ";velocity_after=" + V(player.Velocity) + ";min_margin=" + F(MinMargin(LocalPlayer())));
            }
        }
        double MinMargin(Vector3 at)
        {
            double minimum = double.PositiveInfinity;
            foreach (NavObstacle obstacle in obstacles) minimum = Math.Min(minimum, Arc(at, obstacle.LocalDirection) - obstacle.Radius - Agent - Clearance);
            return minimum;
        }
        void NavDiagnostic(string reason, Vector3 current, Vector3 goal, Vector3 queryOrigin, int priorCount, int priorIndex, Vector3 priorWaypoint)
        {
            if (fastDefense && hasWalkInput)
            {
                WalkInputEvidence e = lastWalkInput;
                Note("defense_last_actual_input", "mode=" + e.Mode + ";before=" + V(e.Before) + ";after=" + V(e.After) + ";waypoint=" + V(e.Waypoint)
                    + ";local_velocity_before=" + V(e.LocalVelocityBefore) + ";local_velocity_after=" + V(e.LocalVelocityAfter)
                    + ";local_forward_before=" + V(e.LocalForwardBefore) + ";local_forward_after=" + V(e.LocalForwardAfter)
                    + ";body_rotation_before=" + e.BodyRotationBefore.ToString("G9") + ";body_rotation_after=" + e.BodyRotationAfter.ToString("G9")
                    + ";yaw=" + F(e.Yaw) + ";velocity_angle=" + F(e.VelocityAngle) + ";input_look=" + e.Look + ";input_move=" + e.Move
                    + ";requested_capture=" + F(e.RequestedCapture) + ";actual_capture=" + F(e.ActualCapture) + ";game_delta=" + F(e.AfterTime-e.BeforeTime)
                    + ";engine_frames=" + (e.AfterFrame-e.BeforeFrame)
                    + ";margin_before=" + F(e.BeforeMargin) + ";margin_after=" + F(e.AfterMargin));
            }
            Note("nav_diagnostic", "reason=" + reason + ";source=" + V(current) + ";goal=" + V(goal) + ";query_origin=" + V(queryOrigin)
                + ";source_clear=" + SurfaceNav.ClearArc(current, current, body.Radius, Agent, Clearance, obstacles)
                + ";goal_clear_in_snapshot=" + SurfaceNav.ClearArc(goal, goal, body.Radius, Agent, Clearance, obstacles)
                + ";agent=" + F(Agent) + ";clearance=" + F(Clearance) + ";min_margin=" + F(MinMargin(current))
                + ";velocity=" + V(player.Velocity) + ";prior_path=" + priorIndex + "/" + priorCount + ";prior_waypoint=" + V(priorWaypoint));
            for (int i = 0; i < obstacles.Count; i++)
            {
                NavObstacle obstacle = obstacles[i];
                double startMargin = Arc(current, obstacle.LocalDirection) - obstacle.Radius - Agent - Clearance;
                double goalMargin = Arc(goal, obstacle.LocalDirection) - obstacle.Radius - Agent - Clearance;
                if (startMargin <= 1 || goalMargin <= 1) Note("nav_near_obstacle", "index=" + i + ";local=" + V(obstacle.LocalDirection)
                    + ";radius=" + F(obstacle.Radius) + ";source_margin=" + F(startMargin) + ";goal_margin=" + F(goalMargin));
            }
        }
        IEnumerator Aim()
        {
            capture = fastDefense ? 1f / 128 : MoveCapture;
            if (fastDefense) yield return AimConverged(() => World(selected.LocalDirection, selected.Height * .5f));
            else
            {
                for (int i = 0; i < 6 && !Interrupted; i++) { SetLook(); yield return Tick(); }
                input.Look = Vector2.zero;
                if (!Interrupted) yield return Tick(); if (!Interrupted) yield return Tick();
            }
            if (!Interrupted)
            {
                Vector3 delta = World(selected.LocalDirection, selected.Height * .5f) - rig.AimRay.origin;
                double angle = Math.Atan2(Vector3.Cross(rig.AimRay.direction, delta.normalized).magnitude, Vector3.Dot(rig.AimRay.direction, delta.normalized)) * 180 / Math.PI;
                if (!(angle < .2)) Fail("aim_error_" + F(angle));
            }
        }
        IEnumerator AimConverged(Func<Vector3> point)
        {
            int ticks = 0;
            // Keep the original six command attempts and eight total ticks as upper bounds.
            for (int attempt = 0; attempt < 6 && ticks < 7 && !Interrupted; attempt++)
            {
                SetLook(point()); yield return Tick(); ticks++;
                if (Interrupted || !(AimError(point()) < .2)) continue;
                input.Look = Vector2.zero; yield return Tick(); ticks++;
                if (!Interrupted && AimError(point()) < .2)
                {
                    Note("defense_aim_converged", "ticks=" + ticks + ";stable_zero_input_tick=true;angle=" + F(AimError(point())));
                    yield break;
                }
            }
            input.Look = Vector2.zero;
            if (!Interrupted && ticks < 8) { yield return Tick(); ticks++; }
            if (!Interrupted && !(AimError(point()) < .2)) Fail("aim_error_" + F(AimError(point())));
        }
        double AimError(Vector3 point)
        {
            Ray ray = rig.AimRay;
            Vector3 delta = (point - ray.origin).normalized;
            return Math.Atan2(Vector3.Cross(ray.direction, delta).magnitude, Vector3.Dot(ray.direction, delta)) * 180 / Math.PI;
        }
        bool PicksSelected() => !Interrupted && gm.Resources.TryPick(rig.AimRay, gm.Config.resources.gatherRange, out ResourceHit hit) && hit.Handle == handle;
        void SetLook() => SetLook(World(selected.LocalDirection, selected.Height * .5f));
        void SetLook(Vector3 point)
        {
            Vector3 delta = point - (player.transform.position + player.Up * gm.Config.player.eyeHeight);
            Vector3 tangent = Vector3.ProjectOnPlane(delta, player.Up);
            float yaw = Vector3.SignedAngle(player.transform.forward, tangent, player.Up);
            float pitch = Mathf.Atan2(Vector3.Dot(delta, player.Up), tangent.magnitude) * Mathf.Rad2Deg;
            input.Look = new Vector2(yaw, pitch - rig.Pitch) / gm.Config.player.mouseSensitivity;
        }
        IEnumerator HarvestSelected()
        {
            phase = "gather_multiplier"; yield return SetMultiplier(fastDefense ? 8 : 64, fastDefense ? 1f / 16 : GatherCapture);
            if (Interrupted) yield break;
            phase = "select_tool"; input.NumberPressed = 2; yield return Tick(); input.NumberPressed = 0;
            if (Interrupted) yield break;
            if (gather.Tool != HeldTool.Gather) { Fail("actual_number2_did_not_select_gather"); yield break; }
            phase = "holding"; reserve = gm.Resources.Remaining(handle); observedStats = gm.Stats.ResourcesCollected;
            int beforeSerial = serial; double started = gm.PlayTime;
            double seconds = selected.Kind == ResourceKind.Wood ? gm.Config.resources.treeGatherSeconds : gm.Config.resources.oreGatherSeconds;
            acceptingReceipt = true; input.FireHeld = true;
            int lastSerial = serial, holdingFrames = 0; bool partialChecked = false;
            ResourceCost holdBalance = gm.Wallet.Balance;
            while (!Interrupted && (serial == beforeSerial || fastDefense && !verifyPartialHold && selected.Kind == ResourceKind.Ore && gm.Resources.IsAvailable(handle) && (!collecting || !gm.Wallet.CanAfford(wantedBalance))))
            {
                if (fastDefense && holdingFrames++ >= 180) { Fail("holding_exceeded_original_180_frame_limit"); yield break; }
                if (fastDefense)
                    capture = !verifyPartialHold && selected.Kind == ResourceKind.Ore && seconds == 1 && serial > beforeSerial
                        && gather.Holding && gather.Progress == 0 && PicksSelected() ? 1f / 8 : 1f / 16;
                SetLook(); yield return Tick();
                if (verifyPartialHold && !partialChecked && gather.Progress >= .25f && serial == beforeSerial)
                {
                    if (!gather.Holding || gm.Wallet.Balance != holdBalance) Fail("partial_hold_paid_early");
                    partialChecked = true; PartialHoldChecks++;
                }
                if (serial != lastSerial) { lastSerial = serial; started = gm.PlayTime; }
                if (!Interrupted && gm.PlayTime - started > seconds + .5)
                {
                    ResourceCost expected = Payout(reserve);
                    if (!gm.Wallet.CanAdd(expected)) Fail("inventory_full");
                    else Fail("hold_without_verified_receipt");
                }
            }
            if (verifyPartialHold && !Interrupted && !partialChecked) Fail("partial_progress_not_observed");
            if (Finished) yield break;
            if (fastDefense) capture = 1f / 16;
            acceptingReceipt = false; input.FireHeld = false; input.Look = Vector2.zero;
            phase = "release"; if (!Interrupted) yield return Tick();
        }
        IEnumerator SetMultiplier(int wanted, float requestedCapture)
        {
            capture = requestedCapture; ClearActions();
            while (!Interrupted && gm.Sim.Multiplier != wanted)
            {
                int before = gm.Sim.Multiplier;
                input.TimeScaleStepPressed = before < wanted ? 1 : -1;
                yield return Tick(); input.TimeScaleStepPressed = 0;
                if (Interrupted) yield break;
                if (gm.Sim.Multiplier == before) { Fail("actual_multiplier_key_not_applied"); yield break; }
                Note("multiplier_changed", "from=" + before + ";to=" + gm.Sim.Multiplier + ";capture=" + F(Time.captureDeltaTime) + ";actualGameDelta=" + F(lastDelta) + ";effective=" + F(gm.Sim.EffectiveMultiplier) + ";substep=" + F(gm.Sim.LastStepSeconds));
                yield return Tick();
            }
        }
        // Only coarsen already-aligned straight input. Reserve half the distance both to the waypoint
        // and to every inflated obstacle; braking/turning retains the original fine cadence.
        // Binary captures avoid the production planner's 5% splitting band. The fallback is unchanged.
        public static float DefenseStraightCapture(double waypointMeters, double obstacleMarginMeters, float speed, float desiredSpeed, int multiplier)
        {
            double travelBudget = Math.Min(Math.Max(0, waypointMeters - .04) * .5, Math.Max(0, obstacleMarginMeters) * .5);
            double speedBound = Math.Max(speed, desiredSpeed);
            float maximum = obstacleMarginMeters <= DefenseNearMarginMeters ? 1f / 64 : 1f / 32;
            for (float candidate = maximum; candidate > MoveCapture; candidate *= .5f)
                if (speedBound * Math.Max(1, multiplier) * candidate <= travelBudget) return candidate;
            return MoveCapture;
        }

        // Input timing only. Boundary fragments must stay within the already-used fine capture,
        // because the production planner intentionally tolerates 5% above its nominal substep length.
        // Keep the strict test h<=1/60 assertion and every normal activity capture unchanged.
        public static float CaptureWithinBoundary(float requestedCapture, double remainingGameSeconds, int budgetMultiplier)
        {
            double availableCapture = remainingGameSeconds / Math.Max(1, budgetMultiplier);
            double selectedCapture = Math.Min(requestedCapture, availableCapture);
            if (availableCapture < requestedCapture) selectedCapture = Math.Min(selectedCapture, MoveCapture);
            return (float)Math.Max(0, selectedCapture);
        }

        static void RecordReachedMinutes(double playTime, double endTime, ref int next, Action<int> record)
        {
            while (next < endTime && playTime + .000001 >= next)
            {
                int minute = next / 60;
                next += 60;
                record(minute);
            }
        }

        void WriteMinute(int minute) { Record(minute); Save(); }

        // Nested Unity coroutines can render a frame between two calls to Tick. Record a minute
        // already reached at the actual clock reading before budgeting the next input frame.
        internal static bool TryPlanInputFrame(double playTime, double endTime, ref int next, int multiplier,
            float requested, Action<int> record, out float frameCapture)
        {
            RecordReachedMinutes(playTime, endTime, ref next, record);
            if (playTime >= endTime - .000001)
            {
                frameCapture = 0;
                return false;
            }
            frameCapture = CaptureWithinBoundary(requested, Math.Min(endTime, next) - playTime, multiplier);
            return true;
        }

        IEnumerator Tick()
        {
            if (Finished) yield break;
            // BeginFrame consumes the key before simulation. Budget for the next selected multiplier,
            // not merely the currently observed one; this also preserves exact minute boundaries.
            int budgetMultiplier = gm.Sim.Multiplier;
            if (input.TimeScaleStepPressed != 0)
            {
                int[] ladder = gm.Config.devTools.timeMultipliers;
                int next = Mathf.Clamp(gm.Sim.MultiplierIndex + Math.Sign(input.TimeScaleStepPressed), 0, ladder.Length - 1);
                budgetMultiplier = Math.Max(budgetMultiplier, ladder[next]);
            }
            if (!TryPlanInputFrame(gm.PlayTime, deadline, ref nextMinute, budgetMultiplier, capture, writeMinute, out float selectedCapture))
                yield break;
            Time.captureDeltaTime = selectedCapture;
            float encodedCapture = Time.captureDeltaTime;
            if (!(encodedCapture > 0f))
                throw new InvalidOperationException(FormattableString.Invariant(
                    $"Capture clock disabled before tick: now={gm.PlayTime:R}, next={nextMinute}, deadline={deadline:R}, requested={selectedCapture:R}"));
            int beforeFrame = Time.frameCount; double beforeTime = gm.PlayTime; bool wasDead = gm.PlayerHealth.IsDead; Vector3 before = LocalPlayer();
            yield return null;
            frames++; engineFrames += Time.frameCount - beforeFrame; lastDelta = gm.PlayTime - beforeTime;
            if (wasDead || gm.PlayerHealth.IsDead) deadSeconds += lastDelta;
            else walked += Arc(before, LocalPlayer());
            if (gm.Stats.PlayerDeaths != deaths) { deaths = gm.Stats.PlayerDeaths; Note("death", "count=" + deaths); ClearActions(); acceptingReceipt = false; }
            if (gm.Stats.PlayerRespawns != respawns) { respawns = gm.Stats.PlayerRespawns; Note("respawn", "count=" + respawns); }
            if (gm.Sim.DrivesThisFrame && (Math.Abs(gm.Sim.EffectiveMultiplier - gm.Sim.Multiplier) > .0001 || gm.Sim.LastStepSeconds > 1f / 60 + 1e-7f))
            {
                Note("capture_frame_detail", FormattableString.Invariant(
                    $"before={beforeTime:R};after={gm.PlayTime:R};requested={selectedCapture:R};readback={encodedCapture:R};unscaled={Time.unscaledDeltaTime:R};h={gm.Sim.LastStepSeconds:R}"));
                Fail("simulation_time_was_capped");
            }
            if (gm.Dev.FlightEnabled || gm.Dev.InfiniteResourcesEnabled) Fail("developer_bypass_became_enabled");
            if (gm.Inventory.StorageCount != 30 || gm.Inventory.HotbarCount != 9) Fail("inventory_capacity_changed");
            if (initial + credits - debits != gm.Wallet.Balance) Fail("wallet_ledger_mismatch");
            if (acceptingReceipt && gm.Stats.ResourcesCollected != observedStats) Fail("stats_changed_without_matching_wallet_receipt");
            observedStats = gm.Stats.ResourcesCollected;
            RecordReachedMinutes(gm.PlayTime, deadline, ref nextMinute, writeMinute);
            if (gm.PlayTime > deadline + .0001) Fail("measurement_overshot_deadline");
            ObserveAffordability(); frameObserver?.Invoke();
        }
        ResourceCost Payout(int amount)
        {
            int count = Math.Min(amount, selected.Kind == ResourceKind.Wood ? gm.Config.resources.treeYield : gm.Config.resources.oreYield);
            return selected.Kind == ResourceKind.Wood ? new ResourceCost(count, 0) : new ResourceCost(0, count);
        }
        void OnWalletChanged(ResourceCost balance)
        {
            ResourceCost difference = balance - previous;
            ResourceCost incoming = new ResourceCost(Math.Max(0, difference.Wood), Math.Max(0, difference.Ore));
            ResourceCost outgoing = new ResourceCost(Math.Max(0, -difference.Wood), Math.Max(0, -difference.Ore));
            credits += incoming; debits += outgoing;
            int stats = gm.Stats.ResourcesCollected, increase = stats - observedStats;
            if (incoming.Total > 0 && increase > 0)
            {
                ResourceCost expected = acceptingReceipt && hasTarget ? Payout(reserve) : ResourceCost.Zero;
                int remaining = hasTarget ? gm.Resources.Remaining(handle) : -1;
                if (!acceptingReceipt || incoming != expected || !outgoing.IsZero || increase != expected.Total || reserve - remaining != expected.Total || gm.PlayTime > deadline + .000001)
                    Fail("unverified_credit_stats_or_node");
                else { Harvested += incoming; reserve = remaining; serial++; ObserveAffordability(); Note("harvest_receipt", "gained=" + incoming.Wood + "/" + incoming.Ore + ";remaining=" + remaining); }
            }
            else if (!incoming.IsZero) { otherCredits += incoming; Note("other_credit", incoming.Wood + "/" + incoming.Ore); }
            if (!outgoing.IsZero)
            {
                if (gm.PlayerHealth.IsDead) deathLoss += outgoing; else otherDebits += outgoing;
                Note(gm.PlayerHealth.IsDead ? "death_loss" : "other_debit", outgoing.Wood + "/" + outgoing.Ore);
            }
            previous = balance; observedStats = stats;
        }
        void ClearActions() { input.Move = input.Look = Vector2.zero; input.FireHeld = input.FirePressed = false; input.NumberPressed = input.TimeScaleStepPressed = 0; }
        void Fail(string message) { if (Failure == null) { Failure = message; Note("failure", message); } }
        void Note(string kind, string detail) => events.Append(F(gm.PlayTime)).Append(',').Append(kind).Append(',').Append(phase).Append(',').Append(hasTarget ? selected.Id.ToString().Replace(',', ';') : "-").Append(',').Append(detail.Replace(',', ';')).AppendLine();
        public void Record(int minute)
        {
            int empty = 0;
            for (int area = 0; area < 2; area++) for (int i = 0; i < (area == 0 ? gm.Inventory.StorageCount : gm.Inventory.HotbarCount); i++)
                if (gm.Inventory.GetSlot(new SlotRef((InventoryArea)area, i)).IsEmpty) empty++;
            summary.AppendLine(string.Join(",", minute, F(gm.PlayTime), phase, PartialPhase ?? "", frames, F(lastDelta), gm.Sim.Multiplier, F(gm.Sim.EffectiveMultiplier), gm.Sim.LastStepCount, F(gm.Sim.LastStepSeconds), F(walked), F(deadSeconds), Harvested.Wood, Harvested.Ore, serial,
                gm.Wallet.Wood, gm.Wallet.Ore, credits.Wood, credits.Ore, debits.Wood, debits.Ore, otherCredits.Wood, otherCredits.Ore, deathLoss.Wood, deathLoss.Ore, otherDebits.Wood, otherDebits.Ore, empty, gm.Stats.ResourcesCollected, gm.Stats.PlayerDeaths, gm.Stats.PlayerRespawns,
                F(gm.PlayerHealth.HitPoints), gm.Headquarters != null ? F(gm.Headquarters.HitPoints) : "0", F(gm.Planet.Life), hasTarget ? selected.Id.ToString().Replace(',', ';') : "-", hasTarget ? gm.Resources.Remaining(handle) : 0, F(gather.Progress), pathSearches, gm.Resources.LoadedCellCount, engineFrames, Time.frameCount - firstEngineFrame, Failure ?? ""));
        }
        public void Save()
        {
            Directory.CreateDirectory(OutputDirectory);
            File.WriteAllText(Path.Combine(OutputDirectory, "p6s5_" + artifact + "_summary.csv"), summary.ToString(), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(OutputDirectory, "p6s5_" + artifact + "_events.csv"), events.ToString(), new UTF8Encoding(false));
        }
        public void Dispose()
        {
            if (disposed) return; disposed = true;
            if (gm != null)
            {
                gm.Wallet.Changed -= OnWalletChanged;
                if (PartialPhase == null) { PartialPhase = phase; Note("external_stop", "teardown_or_timeout_before_measurement_end"); Record(-1); }
                ClearActions();
            }
            Save();
        }
        Vector3 LocalPlayer() => body.transform.InverseTransformPoint(player.transform.position).normalized;
        Vector3 World(Vector3 local, float height) => body.transform.TransformPoint(local * (body.Radius + height));
        double Arc(Vector3 a, Vector3 b)
        {
            double x = (double)a.y * b.z - (double)a.z * b.y, y = (double)a.z * b.x - (double)a.x * b.z, z = (double)a.x * b.y - (double)a.y * b.x;
            return body.Radius * Math.Atan2(Math.Sqrt(x * x + y * y + z * z), (double)a.x * b.x + (double)a.y * b.y + (double)a.z * b.z);
        }
        static string F(double value) => value.ToString("F6", CultureInfo.InvariantCulture);
        static string V(Vector3 value) => value.x.ToString("G9", CultureInfo.InvariantCulture) + "/" + value.y.ToString("G9", CultureInfo.InvariantCulture) + "/" + value.z.ToString("G9", CultureInfo.InvariantCulture);
    }
}
