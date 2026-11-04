using System;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>Distance-budgeted radial ascent, great-circle cruise and terminal descent in body-local metres.</summary>
    public sealed class SurfaceFlightPath
    {
        DVec3 up;
        double radius;
        readonly double cruise;
        bool atCruise, descending;

        public SurfaceFlightPath(Vector3 localStart, double cruiseRadius)
        {
            DVec3 start = DVec3.From(localStart);
            radius = start.Length;
            up = start.Normalized;
            cruise = Math.Max(1, cruiseRadius);
        }

        public Vector3 LocalPosition => (up * radius).ToVector3();

        static double Angle(DVec3 a, DVec3 b) =>
            Math.Atan2(DVec3.Cross(a, b).Length, DVec3.Dot(a, b));

        public static double Distance(Vector3 start, Vector3 end, double cruiseRadius)
        {
            DVec3 a = DVec3.From(start), b = DVec3.From(end);
            return Math.Abs(a.Length - cruiseRadius) + Angle(a.Normalized, b.Normalized) * cruiseRadius +
                Math.Abs(cruiseRadius - b.Length);
        }

        bool MoveRadially(double toward, ref double budget)
        {
            double distance = Math.Abs(toward - radius);
            if (distance <= budget) { radius = toward; budget -= distance; return true; }
            radius += Math.Sign(toward - radius) * budget; budget = 0; return false;
        }

        bool MoveAlongArc(DVec3 toward, ref double budget)
        {
            double distance = Angle(up, toward) * radius;
            if (distance <= budget) { up = toward; budget -= distance; return true; }
            DVec3 tangent = toward - up * DVec3.Dot(up, toward);
            if (tangent.Length < 1e-12)
            {
                // Antipodes have no unique shortest arc. Choose a repeatable perpendicular in body space.
                DVec3 axis = Math.Abs(up.Y) < .9 ? new DVec3(0, 1, 0) : new DVec3(1, 0, 0);
                tangent = DVec3.Cross(up, axis);
            }
            double step = budget / radius;
            up = (up * Math.Cos(step) + tangent.Normalized * Math.Sin(step)).Normalized;
            budget = 0;
            return false;
        }

        public bool Advance(Vector3 currentTargetLocal, double distance, out double consumed)
        {
            double remaining = distance;
            DVec3 target = DVec3.From(currentTargetLocal);
            if (!atCruise) atCruise = MoveRadially(cruise, ref remaining);
            if (atCruise && !descending) descending = MoveAlongArc(target.Normalized, ref remaining);
            // A moving enemy can shift laterally during descent. Turn along the current shell, then
            // spend only the unused distance descending; even a long step never cuts through the planet.
            bool reached = descending && MoveAlongArc(target.Normalized, ref remaining) && MoveRadially(target.Length, ref remaining);
            consumed = distance - remaining;
            return reached;
        }
    }
}
