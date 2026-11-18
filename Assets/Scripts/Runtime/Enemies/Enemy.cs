using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>단순 지상/비행 전투 배우. 이동기는 이 배우만 외부 구동한다.</summary>
    public sealed class Enemy : MonoBehaviour, ICombatTarget, ISimStep
    {
        public static readonly List<Enemy> Active = new List<Enemy>();
        static readonly EnemyConfig FallbackSettings = new EnemyConfig();
        GameManager gm;
        CelestialBody body;
        Collider hitCollider;
        float health, retargetRemaining, attackRemaining;
        bool configured, ended, registered;
        Vector3 previousPosition, velocity;
        IHealthTarget target;
        bool holdingContact, repositioning;
        double contactSeconds;
        int perimeterSign;
        // 9차 2단계 샌드박스: 소환분 하나만의 체력 · 공격력 값 (null = 종류별 설정 값). Configure 가 비운다.
        float? hitPointsOverride, damageOverride;
        Transform nativeVisual;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        /// <summary>샌드박스(F7)가 만든 개체. '소환물 모두 지우기'가 이 표식으로 자연 생성분과 가른다 (인스턴스 필드: 정적 목록은 시험 사이에 샌다).</summary>
        public bool SandboxSpawned { get; internal set; }
        public EnemyKind Archetype { get; private set; }
        public NativeEnemyTier? NativeTier { get; private set; }
        public CelestialBody Body => body;
        public SurfaceMover Mover { get; private set; }
        public IHealthTarget Target => target;
        public float Health => ended ? 0 : Mathf.Min(health, MaxHealth);
        public float MaxHealth => Positive(hitPointsOverride ?? Settings.hitPoints);
        float AttackDamage => damageOverride ?? Settings.damage;
        public int AttackCount { get; private set; }
        public Action<EnemyAttackTrace> AttackTrace { get; set; }
        public bool IsAlive => configured && !ended && Health > 0;
        public bool IsPresent => IsAlive && isActiveAndEnabled;
        public bool IsTargetable => IsPresent;
        public CombatTargetKind Kind => Archetype == EnemyKind.Drone ? CombatTargetKind.AirEnemy : CombatTargetKind.GroundEnemy;
        public Vector3 TargetPosition => hitCollider != null && hitCollider.enabled ? ColliderCenter(hitCollider) : transform.position + transform.up * AgentRadius;
        public float HitRadius
        {
            get
            {
                if (hitCollider is SphereCollider sphere)
                {
                    Vector3 scale = sphere.transform.lossyScale;
                    return sphere.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
                }
                return hitCollider != null ? hitCollider.bounds.extents.magnitude : AgentRadius;
            }
        }
        public Vector3 Velocity => velocity;
        public float SecondsToImpact => float.PositiveInfinity;
        internal GameManager Manager => gm;
        EnemyArchetypeConfig Settings
        {
            get
            {
                EnemyConfig config = gm != null ? gm.Config.enemy : FallbackSettings;
                return NativeTier.HasValue ? config.GetNative(NativeTier.Value) : config.Get(Archetype);
            }
        }
        float AgentRadius => gm != null ? NonNegative(gm.Config.nav.agentRadius) : 0;
        bool Melee => Archetype == EnemyKind.Spider || Archetype == EnemyKind.Insect;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Active.Clear();

        public static Enemy Spawn(GameManager gm, EnemyKind kind, CelestialBody body, Vector3 localDirection)
            => Spawn(gm, kind, body, localDirection, kind == EnemyKind.Spider ? NativeEnemyTier.Spider
                : kind == EnemyKind.Insect ? NativeEnemyTier.Insect : (NativeEnemyTier?)null);

        public static Enemy SpawnNative(GameManager gm, NativeEnemyTier tier, CelestialBody body, Vector3 localDirection)
            => Spawn(gm, tier == NativeEnemyTier.Insect ? EnemyKind.Insect : EnemyKind.Spider, body, localDirection, tier);

        static Enemy Spawn(GameManager gm, EnemyKind kind, CelestialBody body, Vector3 localDirection, NativeEnemyTier? tier)
        {
            if (gm == null || body == null || gm.State != GameState.Playing || Active.Count >= Math.Max(0, gm.Config.enemy.maxActive)) return null;
            GameObject prefab = gm.Catalog != null ? gm.Catalog.GetEnemyPrefab(kind) : null;
            if (prefab == null) return null;
            GameObject go = Instantiate(prefab, body.transform, false);
            Enemy enemy = go.GetComponent<Enemy>();
            if (enemy == null) { Destroy(go); return null; }
            enemy.Configure(gm, kind, body, localDirection, tier);
            return enemy;
        }

        public void Configure(GameManager manager, EnemyKind kind, CelestialBody celestialBody, Vector3 localDirection)
            => Configure(manager, kind, celestialBody, localDirection, kind == EnemyKind.Spider ? NativeEnemyTier.Spider
                : kind == EnemyKind.Insect ? NativeEnemyTier.Insect : (NativeEnemyTier?)null);

        void Configure(GameManager manager, EnemyKind kind, CelestialBody celestialBody, Vector3 localDirection, NativeEnemyTier? tier)
        {
            Unregister(); Active.Remove(this);
            gm = manager; body = celestialBody; Archetype = (EnemyKind)Mathf.Clamp((int)kind, 0, 3);
            NativeTier = tier;
            configured = gm != null && body != null; ended = !configured;
            if (!configured) return;
            ConfigureNativeVisual();
            hitPointsOverride = damageOverride = null; SandboxSpawned = false;
            health = MaxHealth; AttackCount = 0; target = null; retargetRemaining = 0; attackRemaining = 0; velocity = Vector3.zero;
            ResetContact();
            hitCollider = GetComponent<Collider>();
            Mover = GetComponent<SurfaceMover>();
            if (Mover == null) Mover = gameObject.AddComponent<SurfaceMover>();
            Mover.ExternallyDriven = true;
            Mover.Configure(gm, body, localDirection, Archetype == EnemyKind.Drone ? SurfaceMoveMode.Flying : SurfaceMoveMode.Ground);
            previousPosition = TargetPosition;
            if (isActiveAndEnabled) { Active.Add(this); Register(); }
            if (Melee) gm.Stats.NativeEnemiesSpawned++; else gm.Stats.InvaderEnemiesSpawned++;
        }

        void ConfigureNativeVisual()
        {
            NativeTierConfig config = gm.Config.enemy.nativeTiers;
            bool hatchling = NativeTier == NativeEnemyTier.Hatchling;
            bool variant = config != null && (hatchling || NativeTier == NativeEnemyTier.GiantSpider);
            if (nativeVisual == null && !variant) return;
            if (nativeVisual == null)
            {
                nativeVisual = new GameObject("Native visual").transform;
                nativeVisual.SetParent(transform, false);
                for (int i = transform.childCount - 2; i >= 0; i--)
                {
                    Transform child = transform.GetChild(i);
                    if (child.TryGetComponent<Renderer>(out _)) child.SetParent(nativeVisual, false);
                }
            }
            nativeVisual.localScale = Vector3.one * (variant ? Mathf.Max(.01f, hatchling ? config.hatchlingScale : config.giantScale) : 1f);
            MaterialPropertyBlock color = null;
            if (variant)
            {
                color = new MaterialPropertyBlock();
                color.SetColor(BaseColor, hatchling ? config.hatchlingColor : config.giantColor);
            }
            for (int i = 0; i < nativeVisual.childCount; i++)
                nativeVisual.GetChild(i).GetComponent<Renderer>().SetPropertyBlock(color);
        }

        /// <summary>
        /// 이 개체 하나만의 체력 · 공격력을 정한다(샌드박스 소환분, null = 설정 값). 체력은 새 최대치로 가득 채운다.
        /// Spawn 직후 같은 프레임에 부르면 스텝이 끼지 않는다.
        /// </summary>
        internal void ApplyOverrides(float? hitPoints, float? damage)
        {
            hitPointsOverride = hitPoints; damageOverride = damage;
            health = MaxHealth;
        }

        void OnEnable() { if (configured && !ended && !Active.Contains(this)) Active.Add(this); Register(); }
        void OnDisable() { Active.Remove(this); Unregister(); velocity = Vector3.zero; }
        void Register()
        {
            if (registered || !configured || ended || !isActiveAndEnabled || gm.Sim == null) return;
            gm.Sim.Register(this, SimPhase.World); registered = true;
        }
        void Unregister() { if (registered && gm != null && gm.Sim != null) gm.Sim.Unregister(this); registered = false; }
        void Update()
        {
            if (SimulationLoop.IsDriving) return;
            SimStep(Time.deltaTime);
        }

        public void SimStep(float h)
        {
            if (!IsPresent || gm.State != GameState.Playing || !(h > 0) || !SurfaceNav.Finite(h)) return;
            double remaining = h;
            float maxStep = Positive(gm.Config.nav.maxSubstepSeconds);
            while (remaining > 0 && IsPresent && gm.State == GameState.Playing)
            {
                float dt = (float)Math.Min(remaining, maxStep);
                StepActor(dt);
                remaining -= dt;
                if (remaining < h * 1e-12) break;
            }
            Vector3 current = TargetPosition;
            velocity = (current - previousPosition) / h;
            previousPosition = current;
        }

        void StepActor(float h)
        {
            retargetRemaining -= h;
            if (retargetRemaining <= 0 || !Valid(target))
            {
                IHealthTarget previous = target;
                target = ChooseTarget();
                if (!ReferenceEquals(previous,target)) ResetContact();
                if (target != null && !repositioning)
                {
                    Vector3 direction = body.transform.InverseTransformPoint(HealthPosition(target)).normalized;
                    float stop = Archetype == EnemyKind.Drone ? 0 : Footprint(target) + AgentRadius + NonNegative(gm.Config.nav.clearance);
                    Mover.SetDestination(direction, stop, ReferenceEquals(previous, target));
                }
                float retargetInterval = Positive(gm.Config.enemy.retargetSeconds);
                retargetRemaining = retargetRemaining <= 0 ? retargetInterval + retargetRemaining % retargetInterval : retargetInterval;
            }
            if (!Valid(target)) { attackRemaining = Mathf.Max(0, attackRemaining - h); return; }
            if (!WithinAttackRange(target) || repositioning) Mover.SimStep(h);
            if (repositioning && Mover.Reached) repositioning = false;
            attackRemaining -= h;
            if (!Valid(target) || !WithinAttackRange(target))
            {
                holdingContact = false; contactSeconds = 0; attackRemaining = Mathf.Max(0, attackRemaining); return;
            }
            if (holdingContact) contactSeconds += h;
            float interval = Positive(Settings.attackInterval);
            while (attackRemaining <= 0 && gm.State == GameState.Playing && IsPresent && Valid(target) && WithinAttackRange(target))
            {
                AttackCount++;
                if (!Melee)
                {
                    Vector3 shotFrom = TargetPosition, shotTo = HealthPosition(target);
                    Fx.Tracer(shotFrom, shotTo, body.transform);
                    CombatAudio.EnemyShot(shotFrom);                                   // 9차 4단계: 로봇 · 드론의 사격음 (거미 · 곤충 같은 근접은 소리 없음)
                    CombatAudio.Whiz(shotFrom, shotTo, ShotOwner.Enemy);               // 탄이 내 곁을 스칠 때
                }
                Action<EnemyAttackTrace> handler = AttackTrace;
                if (handler == null)
                {
                    target.TakeHit(NonNegative(AttackDamage));
                    attackRemaining += interval;
                }
                else
                {
                    IHealthTarget attacked = target;
                    GameState stateBefore = gm.State;
                    bool beforeKnown = TryTraceHitPoints(attacked, out float before);
                    float requested = NonNegative(AttackDamage);
                    attacked.TakeHit(requested);
                    bool afterKnown = TryTraceHitPoints(attacked, out float after);
                    attackRemaining += interval;
                    handler(new EnemyAttackTrace(gm, this, attacked, body, Mover.LocalDirection, gm.PlayTime,
                        h, requested, AttackCount, beforeKnown && afterKnown, before, after, stateBefore, gm.State));
                }
                if (Melee && target is Building building && building.IsAlive && gm.State == GameState.Playing)
                {
                    holdingContact = true;
                    float delay = gm.Config.enemy.meleeRepositionDelay;
                    if (!repositioning && delay > 0 && contactSeconds >= delay) StepAround(building);
                }
            }
        }

        void ResetContact()
        {
            holdingContact = repositioning = false;
            contactSeconds = 0; perimeterSign = 1;
        }

        void StepAround(Building building)
        {
            float range = NonNegative(Settings.attackRange), clearance = NonNegative(gm.Config.nav.clearance);
            float step = NonNegative(gm.Config.enemy.meleeRepositionStep);
            if (step <= 0 || range <= clearance + 2 * Mover.ArrivalTolerance) return;
            float radius = building.FootprintRadius + AgentRadius + (range + clearance) * .5f;
            if (!(radius > 0 && radius < Mathf.PI * body.Radius)) return;
            Vector3 center = body.transform.InverseTransformPoint(HealthPosition(building)).normalized;
            Vector3 outward = SurfaceNav.TangentToward(center,Mover.LocalDirection,Vector3.forward);
            float angle = Mathf.Min(step / radius,Mathf.PI) * Mathf.Rad2Deg;
            for (int attempt=0; attempt<2; attempt++)
            {
                int sign = attempt == 0 ? perimeterSign : -perimeterSign;
                Vector3 next = center, heading = Quaternion.AngleAxis(sign * angle,center) * outward;
                SurfaceNav.Advance(ref next,ref heading,radius,body.Radius);
                if (!Mover.TrySetClearWaypoint(next)) continue;
                perimeterSign = sign; repositioning = true;
                return;
            }
        }

        static bool TryTraceHitPoints(IHealthTarget value, out float hitPoints)
        {
            // Valid/IsAlive has already initialized these built-in targets before the attack loop.
            if (value is Building building && building != null) { hitPoints = building.HitPoints; return true; }
            if (value is PlayerHealth player && player != null) { hitPoints = player.HitPoints; return true; }
            hitPoints = float.NaN; return false;
        }

        IHealthTarget ChooseTarget()
        {
            IHealthTarget nearest = null, fallback = null;
            float nearestSqr = NonNegative(gm.Config.enemy.detectionRadius); nearestSqr *= nearestSqr;
            float fallbackSqr = float.PositiveInfinity;
            IHealthTarget player = gm.PlayerHealth;
            if (Valid(player))
            {
                float sqr = (HealthPosition(player) - TargetPosition).sqrMagnitude;
                if (sqr <= nearestSqr) { nearest = player; nearestSqr = sqr; }
            }
            for (int i = 0; i < Building.All.Count; i++)
            {
                Building building = Building.All[i];
                if (!Valid(building)) continue;
                float sqr = (HealthPosition(building) - TargetPosition).sqrMagnitude;
                if (sqr < fallbackSqr) { fallback = building; fallbackSqr = sqr; }
                if (sqr < nearestSqr || nearest == null && sqr <= nearestSqr) { nearest = building; nearestSqr = sqr; }
            }
            if (nearest != null) return nearest;
            if (Valid(gm.Headquarters)) return gm.Headquarters;
            return fallback;
        }
        bool Valid(IHealthTarget value)
        {
            if (value == null || value is UnityEngine.Object obj && obj == null) return false;
            if (value is Behaviour behaviour && !behaviour.isActiveAndEnabled) return false;
            if (value is PlayerHealth && (gm.Player == null || gm.Player.IsRiding)) return false;
            return value.IsAlive && value.Body == body;
        }
        static float Footprint(IHealthTarget value) => value is Building building ? building.FootprintRadius : 0;
        bool WithinAttackRange(IHealthTarget value)
        {
            float range = NonNegative(Settings.attackRange);
            Vector3 targetPosition = HealthPosition(value);
            if (!Melee)
            {
                Vector3 delta = targetPosition - TargetPosition;
                float distance = delta.magnitude;
                if (distance > range) return false;
                // Cast가 물리 transform을 동기화한다. 지표/건물 뒤의 사거리 내 표적은 계속 접근한다.
                if (!(distance > 0)) return true;
                if (!Hitscan.Cast(new Ray(TargetPosition, delta / distance), distance, transform, out RaycastHit hit)) return true;
                return value is Component component && component != null && hit.collider.transform.IsChildOf(component.transform);
            }
            Vector3 direction = body.transform.InverseTransformPoint(targetPosition).normalized;
            float gap = SurfaceNav.ArcDistance(Mover.LocalDirection, direction, body.Radius) - Footprint(value) - AgentRadius;
            return gap <= range;
        }

        public void TakeDamage(float amount)
        {
            if (!IsAlive || !(amount > 0) || !SurfaceNav.Finite(amount)) return;
            health = Mathf.Max(0, Health - amount);
            if (health > 0) return;
            Vector3 position = TargetPosition;
            int ore = Math.Max(0, Settings.oreDrop);
            gm.Stats.EnemiesKilled++;
            EndActor();
            Debris.SpawnMerged(gm, body, position, ore);
        }
        public void Despawn() { if (ended) return; EndActor(); }
        void EndActor()
        {
            ended = true; health = 0; target = null; velocity = Vector3.zero;
            Active.Remove(this); Unregister();
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
        static float NonNegative(float value) => SurfaceNav.Finite(value) ? Mathf.Max(0, value) : 0;
        static float Positive(float value) => Mathf.Max(SurfaceNav.PositionEpsilon, NonNegative(value));
        internal static Vector3 ColliderCenter(Collider collider)
        {
            if (collider is SphereCollider sphere) return sphere.transform.TransformPoint(sphere.center);
            if (collider is BoxCollider box) return box.transform.TransformPoint(box.center);
            if (collider is CapsuleCollider capsule) return capsule.transform.TransformPoint(capsule.center);
            return collider.bounds.center;
        }
        static Vector3 HealthPosition(IHealthTarget value)
        {
            if (value is Building building)
            {
                Collider collider = building.GetComponent<Collider>();
                if (collider != null && collider.enabled) return ColliderCenter(collider);
            }
            return value.HitPosition;
        }
    }
}
