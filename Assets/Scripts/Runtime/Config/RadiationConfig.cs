using System;
using UnityEngine;

namespace ProjectMeteor
{
    [Serializable]
    public sealed class RadiationConfig
    {
        [Min(0)] public float radius = 600f;
        [Min(0)] public float durationSeconds = 7200f;
        [Min(0)] public float centerDps = 5f, edgeDps = 1f;
    }
}
