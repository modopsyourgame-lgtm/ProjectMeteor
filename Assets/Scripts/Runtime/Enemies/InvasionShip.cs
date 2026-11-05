using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    public enum InvasionShipState { Descending, Landed, Unloading, Ascending, Departed, Destroyed }

    [DefaultExecutionOrder(-1)]
    public sealed class InvasionShip : MonoBehaviour, ISimStep, ICombatTarget
    {
        public static readonly List<InvasionShip> Active = new List<InvasionShip>();
        public static int ObstacleVersion { get; private set; }
        GameManager gm;
        CelestialBody body;
        InvasionConfig cfg;
        Vector3 localDirection, velocity, previousPosition;
        float altitude, health;
        double phaseRemaining;
        int robots, drones;
        bool registered, configured;
        // 9차 2단계 샌드박스 소환분: 선체 체력, 내려놓는 병력의 공격력 (null = 설정 값). Configure 가 비운다.
        float? hullOverride, troopDamageOverride;
        readonly List<NavObstacle> obstacles = new List<NavObstacle>();

        /// <summary>샌드박스(F7)가 만든 우주선. 이 우주선이 내려놓은 병력도 같은 표식을 이어받는다.</summary>
        public bool SandboxSpawned { get; internal set; }
        public CelestialBody Body => body;
        public Vector3 LandingLocalDirection => localDirection;
        public float AltitudeMeters => altitude;
        public float Health => health;
        public float MaxHealth => cfg != null ? Mathf.Max(1, hullOverride ?? cfg.hitPoints) : 1;
        public float FootprintRadius => cfg != null ? Mathf.Max(0, cfg.footprintRadius) : 0;
        public float HitRadius => cfg != null ? Mathf.Max(0, cfg.hitRadius) : 0;
        public Vector3 TargetPosition => transform.TransformPoint(Vector3.up * (cfg != null ? cfg.bodyHeight * .5f : 0));
        public Vector3 Velocity => velocity;
        public CombatTargetKind Kind => CombatTargetKind.InvasionShip;
        public InvasionShipState State { get; private set; }
        public bool IsAlive => configured && health > 0 && State != InvasionShipState.Destroyed && State != InvasionShipState.Departed;
        public bool IsPresent => IsAlive && isActiveAndEnabled && State == InvasionShipState.Descending;
        public bool IsDetected => IsPresent && (gm.Detection == null || gm.Detection.IsDetected(this));
        public bool IsTargetable => IsDetected;
        public bool IsGroundObstacle => IsAlive && isActiveAndEnabled && (State == InvasionShipState.Landed || State == InvasionShipState.Unloading);
        public float SecondsToImpact => State == InvasionShipState.Descending && cfg != null && cfg.descentSpeed > 0 ? Mathf.Max(0, altitude) / cfg.descentSpeed : float.PositiveInfinity;
        public int DeployedCount { get; private set; }
        public int SuppressedCount { get; private set; }
        public bool LandingAborted { get; private set; }
        public int RemainingTroops => robots + drones;
        public event Action<InvasionShipState> StateChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Active.Clear(); ObstacleVersion = 0; }

        public static InvasionShip Spawn(GameManager gm, CelestialBody body, Vector3 localDirection, int robotCount, int droneCount)
        {
            if (gm == null || body == null || gm.Catalog == null || gm.Catalog.invasionShipPrefab == null) return null;
            GameObject go = Instantiate(gm.Catalog.invasionShipPrefab, body.transform);
            InvasionShip ship = go.GetComponent<InvasionShip>();
            if (ship == null) { Destroy(go); return null; }
            ship.Configure(gm, body, localDirection, robotCount, droneCount);
            gm.Stats.InvasionsStarted++;
            return ship;
        }

        public void Configure(GameManager manager, CelestialBody targetBody, Vector3 direction, int robotCount, int droneCount)
        {
            Unregister();
            if (IsGroundObstacle) unchecked { ObstacleVersion++; }
            gm = manager; body = targetBody; cfg = manager.Config.invasion;
            localDirection = SurfaceNav.Unit(direction); altitude = Mathf.Max(0, cfg.startAltitude);
            robots = Math.Max(0, robotCount); drones = Math.Max(0, droneCount);
            hullOverride = troopDamageOverride = null; SandboxSpawned = false;
            health = MaxHealth; State = InvasionShipState.Descending; phaseRemaining = 0;
            DeployedCount = 0; SuppressedCount = 0; LandingAborted = false; configured = true;
            transform.SetParent(body.transform, false);
            WriteTransform();
            previousPosition = TargetPosition;
            velocity = body.VelocityAt(DVec3.From(previousPosition)) - transform.up * Mathf.Max(0, cfg.descentSpeed);
            var collider = GetComponent<SphereCollider>();
            if (collider != null) { collider.radius = HitRadius; collider.center = Vector3.up * cfg.bodyHeight * .5f; }
            if (!Active.Contains(this)) Active.Add(this);
            Register();
        }

        void OnEnable()
        {
            if (!Active.Contains(this))
            {
                Active.Add(this);
                if (IsGroundObstacle) unchecked { ObstacleVersion++; }
            }
            Register();
        }
        void OnDisable()
        {
            if (State == InvasionShipState.Landed || State == InvasionShipState.Unloading) unchecked { ObstacleVersion++; }
            Active.Remove(this); Unregister();
        }
        void Register()
        {
            if (registered || !configured || !isActiveAndEnabled || gm == null || gm.Sim == null) return;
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
            SimStep(Time.deltaTime);
        }

        public void SimStep(float h)
        {
            if (!isActiveAndEnabled || !IsAlive || gm == null || body == null || gm.State != GameState.Playing || !(h > 0) || !SurfaceNav.Finite(h)) return;
            double remaining = h;
            while (remaining > 0 && IsAlive && gm.State == GameState.Playing)
            {
                if (State == InvasionShipState.Descending)
                {
                    if (!(cfg.descentSpeed > 0)) break;
                    double until = altitude / (double)cfg.descentSpeed;
                    if (!InvasionDirector.LandingIsClear(body, localDirection, FootprintRadius, this)
                        || gm.Buildings.ShipBlocks(body, body.transform.TransformPoint(localDirection * body.Radius), FootprintRadius))
                    {
                        // 착륙 예정지는 건설을 막지만 비행 중인 플레이어 우주선은 들어올 수 있다.
                        // 매 하강 스텝 시작에 재검사해, 자리가 바뀌었으면 현재 고도에서 즉시 이탈한다.
                        LandingAborted = true; SuppressedCount += RemainingTroops; robots = 0; drones = 0;
                        ChangeState(InvasionShipState.Ascending);
                        continue;
                    }
                    double dt = Math.Min(remaining, until);
                    altitude = (float)Math.Max(0, altitude - cfg.descentSpeed * dt); remaining -= dt;
                    if (dt >= until)
                    {
                        altitude = 0; WriteTransform();
                        gm.Resources?.ClearDisc(body, transform.position, FootprintRadius);
                        ChangeState(InvasionShipState.Landed);
                        phaseRemaining = Math.Max(0, cfg.landPause);
                    }
                }
                else if (State == InvasionShipState.Landed || State == InvasionShipState.Unloading)
                {
                    double dt = Math.Min(remaining, phaseRemaining);
                    phaseRemaining -= dt; remaining -= dt;
                    if (phaseRemaining > 0) break;
                    if (State == InvasionShipState.Landed)
                    {
                        ChangeState(InvasionShipState.Unloading);
                        phaseRemaining = Math.Max(SurfaceNav.PositionEpsilon, cfg.unloadInterval);
                    }
                    else
                    {
                        if (RemainingTroops > 0) DeployOne();
                        phaseRemaining = Math.Max(SurfaceNav.PositionEpsilon, cfg.unloadInterval);
                    }
                    if (RemainingTroops == 0) ChangeState(InvasionShipState.Ascending);
                }
                else if (State == InvasionShipState.Ascending)
                {
                    if (!(cfg.takeoffSpeed > 0)) break;
                    double until = Math.Max(0, cfg.exitAltitude - altitude) / cfg.takeoffSpeed;
                    double dt = Math.Min(remaining, until);
                    altitude += (float)(cfg.takeoffSpeed * dt); remaining -= dt;
                    if (dt >= until) { ChangeState(InvasionShipState.Departed); Despawn(); }
                }
                else break;
            }
            if (body != null) WriteTransform();
            Vector3 currentPosition = TargetPosition;
            velocity = (currentPosition - previousPosition) / h;
            previousPosition = currentPosition;
        }

        /// <summary>이 우주선 하나만의 선체 체력과 내려놓는 병력의 공격력을 정한다(샌드박스 소환분, null = 설정 값).</summary>
        internal void ApplyOverrides(float? hullPoints, float? troopDamage)
        {
            hullOverride = hullPoints; troopDamageOverride = troopDamage;
            health = MaxHealth;
        }

        void DeployOne()
        {
            EnemyKind kind = robots > 0 ? EnemyKind.Robot : EnemyKind.Drone;
            if (robots > 0) robots--; else drones--;
            int attempts = Math.Max(1, cfg.placementAttempts);
            bool spawned = false;
            for (int i = 0; i < attempts; i++)
            {
                float angle = (DeployedCount + SuppressedCount + i) * (360f / attempts);
                Vector3 direction = localDirection;
                Vector3 tangent = Quaternion.AngleAxis(angle, localDirection) * SurfaceNav.TangentToward(localDirection, localDirection, Vector3.forward);
                SurfaceNav.Advance(ref direction, ref tangent, Mathf.Max(0, cfg.troopSpawnRing), body.Radius);
                gm.Navigation.QueryObstacles(body, direction, gm.Config.nav.agentRadius + gm.Config.nav.clearance, obstacles);
                if (!SurfaceNav.ClearArc(direction, direction, body.Radius, gm.Config.nav.agentRadius, gm.Config.nav.clearance, obstacles)) continue;
                Enemy enemy = Enemy.Spawn(gm, kind, body, direction);
                if (enemy != null)
                {
                    spawned = true; DeployedCount++; gm.Stats.InvasionTroopsDeployed++;
                    if (SandboxSpawned) { enemy.ApplyOverrides(null, troopDamageOverride); enemy.SandboxSpawned = true; }
                }
                break;
            }
            if (!spawned) SuppressedCount++;
        }

        void ChangeState(InvasionShipState state)
        {
            bool wasObstacle = IsGroundObstacle;
            State = state;
            if (wasObstacle != IsGroundObstacle) unchecked { ObstacleVersion++; }
            StateChanged?.Invoke(state);
        }
        void WriteTransform()
        {
            transform.localPosition = localDirection * (body.Radius + altitude);
            transform.localRotation = SphereMath.SurfaceRotation(localDirection, Vector3.forward);
        }
        public void TakeDamage(float amount)
        {
            if (IsPresent) TakeAreaDamage(amount);
        }
        internal void TakeAreaDamage(float amount)
        {
            if (!IsAlive || !(amount > 0) || !SurfaceNav.Finite(amount)) return;
            health = Mathf.Max(0, health - amount);
            if (health > 0) return;
            bool airborneApproach = State == InvasionShipState.Descending;
            ChangeState(InvasionShipState.Destroyed);
            if (airborneApproach) gm.Stats.InvasionShipsShotDown++;
            Debris.SpawnMerged(gm, body, TargetPosition, Math.Max(0, cfg.shotDownOre));
            Fx.Impact(TargetPosition, HitRadius);
            Despawn();
        }
        public void Despawn()
        {
            Active.Remove(this);
            configured = false;
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
    }
}
