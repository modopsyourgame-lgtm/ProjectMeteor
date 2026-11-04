using System;
using UnityEngine;

namespace ProjectMeteor
{
    public static class NukeTargeting
    {
        public static bool Inside(Vector3 point, Vector3 center, float radius)
        {
            Vector3 d = point - center;
            double squared = (double)d.x * d.x + (double)d.y * d.y + (double)d.z * d.z;
            return squared <= (double)radius * radius + Math.Max(1e-6, (double)radius * radius * 1e-6);
        }
    }
}
