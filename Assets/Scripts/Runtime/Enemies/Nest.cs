using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>고정 토착 생물 둥지. 생성 시계는 EnemyDirector만 소유한다.</summary>
    public sealed class Nest : MonoBehaviour, ICombatTarget
    {
        public static readonly List<Nest> Active = new List<Nest>();
        static readonly List<Nest> discovered = new List<Nest>();
        public static IReadOnlyList<Nest> Discovered => discovered;
        public bool IsDiscovered { get; private set; }
        public static int Version { get; private set; }
        GameManager gm;
        CelestialBody body;
        float health;
        float? hitPointsOverride;   // 9차 2단계 샌드박스 소환분의 체력 (null = 설정 값). Configure 가 비운다.
        bool configured, ended;
        Collider hitCollider;
        /// <summary>샌드박스(F7)가 만든 둥지(번식 스케줄에 등록되지 않는 표적 둥지). '소환물 모두 지우기'가 이 표식으로 자연 둥지와 가른다.</summary>
        public bool SandboxSpawned { get; internal set; }
        public int StableId { get; private set; }
        public CelestialBody Body => body;
        public Vector3 LocalDirection { get; private set; }
        public float FootprintRadius => gm != null ? NonNegative(gm.Config.nest.footprintRadius) : 0;
        public float MaxHealth => gm != null ? Mathf.Max(SurfaceNav.PositionEpsilon, NonNegative(hitPointsOverride ?? gm.Config.nest.hitPoints)) : 0;
        public float Health => ended ? 0 : Mathf.Min(health, MaxHealth);
        public bool IsAlive => configured && !ended && Health > 0;
        public bool IsPresent => IsAlive && isActiveAndEnabled;
        public bool IsTargetable => IsPresent;
        public CombatTargetKind Kind => CombatTargetKind.Nest;
        public Vector3 TargetPosition => hitCollider != null && hitCollider.enabled ? Enemy.ColliderCenter(hitCollider) : transform.position;
        public float HitRadius
        {
            get
            {
                if (hitCollider is SphereCollider sphere)
                {
                    Vector3 scale = sphere.transform.lossyScale;
                    return sphere.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
                }
                return hitCollider != null ? hitCollider.bounds.extents.magnitude : FootprintRadius;
            }
        }
        public Vector3 Velocity => body != null ? body.VelocityAt(DVec3.From(TargetPosition)) : Vector3.zero;
        public float SecondsToImpact => float.PositiveInfinity;
        internal GameManager Manager => gm;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Active.Clear(); discovered.Clear(); Version = 0; }

        public static Nest Spawn(GameManager gm, CelestialBody body, Vector3 localDirection, int stableId)
        {
            if (gm == null || !(body is Planet) || gm.State != GameState.Playing || gm.Catalog == null || gm.Catalog.nestPrefab == null) return null;
            GameObject go = Instantiate(gm.Catalog.nestPrefab, body.transform, false);
            Nest nest = go.GetComponent<Nest>();
            if (nest == null) { Destroy(go); return null; }
            nest.Configure(gm, body, localDirection, stableId);
            return nest;
        }
        public void Configure(GameManager manager, CelestialBody celestialBody, Vector3 localDirection, int stableId)
        {
            Remove(); IsDiscovered = false; gm = manager; body = celestialBody; StableId = stableId;
            hitPointsOverride = null; SandboxSpawned = false;
            configured = gm != null && body is Planet; ended = !configured;
            if (!configured) return;
            LocalDirection = SurfaceNav.Unit(localDirection);
            transform.SetParent(body.transform, false);
            transform.localPosition = LocalDirection * body.Radius;
            transform.localRotation = SphereMath.SurfaceRotation(LocalDirection, Vector3.forward);
            hitCollider = GetComponent<Collider>(); health = MaxHealth;
            if (isActiveAndEnabled) Add();
            if (gm.Resources != null) gm.Resources.ClearDisc(body, transform.position, FootprintRadius);
        }
        /// <summary>이 둥지 하나만의 체력을 정한다(샌드박스 소환분, null = 설정 값). 새 최대치로 가득 채운다.</summary>
        internal void ApplyOverrides(float? hitPoints)
        {
            hitPointsOverride = hitPoints;
            health = MaxHealth;
        }
        void OnEnable() { if (configured && !ended) Add(); }
        void OnDisable() => Remove();
        void Add()
        {
            if (Active.Contains(this)) return;
            Active.Add(this);
            if (IsDiscovered) discovered.Add(this);
            unchecked { Version++; }
        }
        void Remove()
        {
            if (IsDiscovered) discovered.Remove(this);
            if (Active.Remove(this)) unchecked { Version++; }
        }
        internal void Discover()
        {
            if (IsDiscovered || !IsPresent) return;
            IsDiscovered = true;
            discovered.Add(this);
        }
        public void TakeDamage(float amount)
        {
            if (!IsAlive || !(amount > 0) || !SurfaceNav.Finite(amount)) return;
            health = Mathf.Max(0, Health - amount);
            if (health > 0) return;
            Vector3 position = TargetPosition;
            int reward = Math.Max(0, gm.Config.nest.oreReward);
            gm.Stats.NestsDestroyed++;
            EndActor(); Debris.SpawnMerged(gm, body, position, reward);
        }
        public void Despawn() { if (ended) return; EndActor(); }
        void EndActor() { ended = true; health = 0; Remove(); gameObject.SetActive(false); Destroy(gameObject); }
        static float NonNegative(float value) => SurfaceNav.Finite(value) ? Mathf.Max(0, value) : 0;
    }
}
