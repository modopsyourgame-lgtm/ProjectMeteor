using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    public readonly struct RadiationZone
    {
        public readonly CelestialBody Body;
        public readonly Vector3 LocalDirection;
        public readonly float Radius;
        public readonly double StartedAt, ExpiresAt;
        readonly float centerDps, edgeDps;

        internal RadiationZone(CelestialBody body, Vector3 direction, double now, RadiationConfig config)
        {
            Body = body;
            LocalDirection = direction.normalized;
            Radius = config.radius;
            StartedAt = now;
            ExpiresAt = now + config.durationSeconds;
            centerDps = Mathf.Max(0f, config.centerDps);
            edgeDps = Mathf.Clamp(config.edgeDps, 0f, centerDps);
        }

        internal bool Contains(Vector3 worldPosition, out float distance)
        {
            distance = (float)NuclearImpact.DistanceFromSurface(Body, LocalDirection, worldPosition);
            return distance <= Radius;
        }

        internal float Dose(Vector3 position, double seconds)
        {
            if (!Contains(position, out float distance)) return 0f;
            return (float)(seconds * (centerDps + (edgeDps - centerDps) * (distance / Radius)));
        }
    }

    // PlayTime is advanced before the World phase, so intersect the elapsed interval with
    // each zone's lifetime. A blast created in Projectiles starts affecting actors next step.
    [DefaultExecutionOrder(2)]
    public sealed class RadiationSystem : MonoBehaviour, ISimStep
    {
        readonly List<RadiationZone> zones = new List<RadiationZone>();
        public IReadOnlyList<RadiationZone> Zones => zones;
        GameManager gm;
        Vector3 PlayerExposurePosition => gm.Ships.IsPiloting && gm.Ships.Ship != null
            ? gm.Ships.Ship.Position.ToVector3() : gm.Player.transform.position;
        public double PlayerRemaining => gm != null && gm.Player != null && zones.Count > 0
            ? RemainingAt(PlayerExposurePosition) : 0;
        bool registered;
        double processedUntil;

        internal void Configure(GameManager manager) { gm = manager; processedUntil = gm.PlayTime; }

        public void Add(CelestialBody body, Vector3 localDirection)
        {
            RadiationConfig cfg = gm?.Config.radiation;
            if (body == null || cfg == null || gm.State != GameState.Playing ||
                !(cfg.radius > 0) || !(cfg.durationSeconds > 0) || !CompassMath.TryUnit(localDirection, out _)) return;
            zones.Add(new RadiationZone(body, localDirection, gm.PlayTime, cfg));
            Register();
        }

        void Register()
        {
            if (registered || gm == null || gm.Sim == null || zones.Count == 0 || !isActiveAndEnabled) return;
            gm.Sim.Register(this, SimPhase.World);
            registered = true;
        }
        void OnEnable() => Register();
        void OnDisable()
        {
            if (registered && gm != null && gm.Sim != null) gm.Sim.Unregister(this);
            registered = false;
        }

        public double RemainingAt(Vector3 worldPosition)
        {
            double remaining = 0;
            for (int i = 0; i < zones.Count; i++)
            {
                var z = zones[i];
                if (z.Body != null && z.ExpiresAt > gm.PlayTime && z.Contains(worldPosition, out _))
                    remaining = Math.Max(remaining, z.ExpiresAt - gm.PlayTime);
            }
            return remaining;
        }

        internal double BlockedUntil(CelestialBody body, Vector3 localDirection)
        {
            double until = 0;
            for (int i = 0; i < zones.Count; i++)
            {
                var z = zones[i];
                if (z.Body == body && z.ExpiresAt > gm.PlayTime &&
                    NuclearImpact.InSurfaceCap(body, z.LocalDirection, localDirection, z.Radius))
                    until = Math.Max(until, z.ExpiresAt);
            }
            return until;
        }

        void Update()
        {
            if (SimulationLoop.IsDriving) return;
            SimStep(Time.deltaTime);
        }

        public void SimStep(float h)
        {
            if (zones.Count == 0 || gm.State != GameState.Playing || !(h > 0)) return;
            double now = gm.PlayTime, before = Math.Max(processedUntil, now - h);
            processedUntil = now;
            for (int i = zones.Count - 1; i >= 0; i--)
            {
                var z = zones[i];
                double seconds = Math.Min(now, z.ExpiresAt) - Math.Max(before, z.StartedAt);
                if (z.Body != null && seconds > 0)
                {
                    if (gm.PlayerHealth != null && gm.PlayerHealth.IsAlive)
                    {
                        float damage = z.Dose(PlayerExposurePosition, seconds);
                        if (damage > 0) gm.PlayerHealth.TakeEnvironmentalDamage(damage);
                    }
                    for (int a = Enemy.Active.Count - 1; a >= 0; a--)
                    {
                        Enemy enemy = Enemy.Active[a];
                        if (enemy.Body == z.Body) enemy.TakeDamage(z.Dose(enemy.transform.position, seconds));
                    }
                    for (int a = InvasionShip.Active.Count - 1; a >= 0; a--)
                    {
                        InvasionShip ship = InvasionShip.Active[a];
                        if (ship.Body == z.Body) ship.TakeAreaDamage(z.Dose(ship.transform.position, seconds));
                    }
                }
                if (z.Body == null || now >= z.ExpiresAt) zones.RemoveAt(i);
            }
            if (zones.Count == 0 && registered)
            {
                gm.Sim.Unregister(this);
                registered = false;
            }
        }
    }
}
