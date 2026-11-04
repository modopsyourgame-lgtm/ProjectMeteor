using System;
using UnityEngine;

namespace ProjectMeteor
{
    public static class NuclearImpact
    {
        // A surface footprint uses great-circle distance. Height above the footprint also counts
        // for airborne actors, so a flyer high over ground zero is outside a small blast.
        internal static double DistanceFromSurface(CelestialBody body, Vector3 direction, Vector3 worldPoint)
        {
            Vector3 local = body.transform.InverseTransformPoint(worldPoint);
            if (!CompassMath.TryUnit(local, out DVec3 unit)) return double.PositiveInfinity;
            double surface = MapMath.SurfaceDistance(direction, unit.ToVector3(), body.Radius);
            double altitude = DVec3.From(local).Length - body.Radius;
            return Math.Sqrt(surface * surface + altitude * altitude);
        }

        internal static bool InSurfaceCap(CelestialBody body, Vector3 center, Vector3 localPoint, float radius)
            => body != null && radius >= 0 && CompassMath.TryUnit(localPoint, out _) &&
               (float)MapMath.SurfaceDistance(center, localPoint, body.Radius) <= radius;

        static bool HitsBuilding(Building building, CelestialBody body, Vector3 direction, float radius)
            => building != null && building.IsAlive && building.Body == body &&
                InSurfaceCap(body, direction, body.transform.InverseTransformPoint(building.transform.position), radius);

        public static bool HasFriendlyBuilding(CelestialBody body, Vector3 localDirection, float radius)
        {
            if (body == null || !CompassMath.TryUnit(localDirection, out _)) return false;
            for (int i = 0; i < Building.All.Count; i++)
                if (HitsBuilding(Building.All[i], body, localDirection, radius)) return true;
            return false;
        }

        public static (int Vaporized, int Damaged) Detonate(GameManager gm, CelestialBody body, Vector3 localDirection, NukeConfig config)
        {
            if (gm == null || gm.State != GameState.Playing || body == null || config == null ||
                !CompassMath.TryUnit(localDirection, out DVec3 unit)) return default;
            Vector3 direction = unit.ToVector3();
            float radius = Mathf.Max(0f, config.blastRadius);
            Vector3 center = MapMath.SurfacePoint(body.CenterExact, body.transform.rotation, body.Radius, direction).ToVector3();
            NukeWarhead.ApplyMeteorBlast(center, config, out int vaporized, out int damaged);
            gm.Radiation.Add(body, direction);
            gm.Resources?.DepleteInBlast(body, direction, radius);
            for (int i = Enemy.Active.Count - 1; i >= 0; i--)
            {
                Enemy e = Enemy.Active[i];
                if (e.Body == body && (float)DistanceFromSurface(body, direction, e.transform.position) <= radius)
                    e.TakeDamage(e.Health);
            }
            for (int i = Nest.Active.Count - 1; i >= 0; i--)
            {
                Nest nest = Nest.Active[i];
                if (nest.Body == body && InSurfaceCap(body, direction, nest.LocalDirection, radius))
                    nest.TakeDamage(nest.Health);
            }
            for (int i = InvasionShip.Active.Count - 1; i >= 0; i--)
            {
                InvasionShip s = InvasionShip.Active[i];
                if (s.Body == body && (float)DistanceFromSurface(body, direction, s.transform.position) <= radius)
                    s.TakeAreaDamage(s.Health);
            }
            // A destroyed HQ ends the game. Resolve the entire footprint first.
            Headquarters headquarters = null;
            for (int i = Building.All.Count - 1; i >= 0; i--)
            {
                Building b = Building.All[i];
                if (!HitsBuilding(b, body, direction, radius)) continue;
                if (b == gm.Headquarters) headquarters = gm.Headquarters;
                else b.TakeHit(b.HitPoints);
            }
            Fx.NukeBurst(center);
            if (headquarters != null) headquarters.TakeHit(headquarters.HitPoints);
            return (vaporized, damaged);
        }
    }
}
