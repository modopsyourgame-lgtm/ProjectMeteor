using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    public sealed class InvasionDirector : MonoBehaviour, ISimStep
    {
        GameManager gm;
        System.Random random;
        double elapsed, nextAttempt;
        bool registered;
        readonly List<CelestialBody> bodies = new List<CelestialBody>();
        readonly List<int> weights = new List<int>();
        public bool Running { get; set; } = true;
        public double ElapsedSeconds => elapsed;
        public double NextAttemptSeconds => nextAttempt;
        public int AttemptCount { get; private set; }
        public int SpawnedCount { get; private set; }
        public Action<InvasionBirthTrace> BirthTrace { get; set; }

        public void Configure(GameManager manager)
        {
            Unregister(); gm = manager; random = new System.Random(gm.Config.invasion.seed);
            elapsed = gm.PlayTime; nextAttempt = Math.Max(elapsed, Math.Max(0, gm.Config.invasion.firstInvasionSeconds));
            AttemptCount = 0; SpawnedCount = 0; Register();
        }
        void OnEnable() => Register();
        void OnDisable() => Unregister();
        void Register()
        {
            if (registered || !isActiveAndEnabled || gm == null || gm.Sim == null) return;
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
            if (!Running || !isActiveAndEnabled || gm == null || gm.State != GameState.Playing || !(h > 0) || !SurfaceNav.Finite(h)) return;
            elapsed += h;
            InvasionConfig c = gm.Config.invasion;
            while (elapsed >= nextAttempt && gm.State == GameState.Playing)
            {
                double at = nextAttempt;
                nextAttempt += Math.Max(SurfaceNav.PositionEpsilon, c.checkInterval);
                AttemptCount++; gm.Stats.InvasionAttempts++;
                if (random.NextDouble() >= InvasionMath.ChanceAt(at, c)) continue;
                CelestialBody body = ChooseBody();
                if (body == null || !TryLandingPoint(body, out Vector3 direction)) continue;
                int total = InvasionMath.TroopsAt(at, c);
                int drones = c.droneEvery > 0 ? total / c.droneEvery : 0;
                SpawnShip(body, direction, total - drones, drones);
            }
        }

        public InvasionShip SpawnShip(CelestialBody body, Vector3 direction, int robots, int drones)
        {
            InvasionShip ship = InvasionShip.Spawn(gm, body, direction, robots, drones);
            if (ship != null)
            {
                SpawnedCount++;
                Action<InvasionBirthTrace> handler = BirthTrace;
                if (handler != null)
                    handler(new InvasionBirthTrace(gm, this, ship, gm.PlayTime, elapsed, AttemptCount, SpawnedCount, robots, drones));
            }
            return ship;
        }

        public CelestialBody ChooseBody()
        {
            bodies.Clear(); weights.Clear();
            for (int i = 0; i < Building.All.Count; i++)
            {
                Building building = Building.All[i];
                if (building == null || !building.IsAlive || !building.isActiveAndEnabled || building.Body == null) continue;
                int at = bodies.IndexOf(building.Body);
                if (at < 0) { bodies.Add(building.Body); weights.Add(1); }
                else weights[at]++;
            }
            int index = InvasionMath.WeightedIndex(weights, random.NextDouble());
            return index >= 0 ? bodies[index] : null;
        }

        public bool TryLandingPoint(CelestialBody body, out Vector3 direction)
        {
            direction = Vector3.up;
            int count = 0;
            for (int i = 0; i < Building.All.Count; i++) if (IsBuildingOn(Building.All[i], body)) count++;
            if (count == 0) return false;
            int chosen = random.Next(count);
            Building anchor = null;
            for (int i = 0; i < Building.All.Count; i++)
                if (IsBuildingOn(Building.All[i], body) && chosen-- == 0) { anchor = Building.All[i]; break; }
            if (anchor == null) return false;
            Vector3 center = body.transform.InverseTransformPoint(anchor.transform.position).normalized;
            InvasionConfig c = gm.Config.invasion;
            float min = Mathf.Max(0, c.landingOffsetMin), max = Mathf.Max(min, c.landingOffsetMax);
            for (int attempt = 0; attempt < Math.Max(1, c.placementAttempts); attempt++)
            {
                direction = center;
                Vector3 heading = Quaternion.AngleAxis((float)(random.NextDouble() * 360), center) * SurfaceNav.TangentToward(center, center, Vector3.forward);
                SurfaceNav.Advance(ref direction, ref heading, min + (max - min) * (float)random.NextDouble(), body.Radius);
                if (LandingIsClear(body, direction, c.footprintRadius)) return true;
            }
            return false;
        }

        public static bool LandingIsClear(CelestialBody body, Vector3 direction, float radius, InvasionShip ignoreShip = null)
        {
            if (body == null) return false;
            for (int i = 0; i < Building.All.Count; i++)
            {
                Building building = Building.All[i];
                if (!IsBuildingOn(building, body)) continue;
                Vector3 local = body.transform.InverseTransformPoint(building.transform.position).normalized;
                if (SurfaceNav.ArcDistance(direction, local, body.Radius) < radius + building.FootprintRadius) return false;
            }
            for (int i = 0; i < Nest.Active.Count; i++)
            {
                Nest nest = Nest.Active[i];
                if (nest != null && nest.IsAlive && nest.Body == body && SurfaceNav.ArcDistance(direction, nest.LocalDirection, body.Radius) < radius + nest.FootprintRadius) return false;
            }
            for (int i = 0; i < InvasionShip.Active.Count; i++)
            {
                InvasionShip ship = InvasionShip.Active[i];
                if (ship != null && ship != ignoreShip && ship.IsAlive && ship.isActiveAndEnabled && ship.Body == body && SurfaceNav.ArcDistance(direction, ship.LandingLocalDirection, body.Radius) < radius + ship.FootprintRadius) return false;
            }
            return true;
        }

        static bool IsBuildingOn(Building building, CelestialBody body) => building != null && building.IsAlive && building.isActiveAndEnabled && building.Body == body;
    }
}
