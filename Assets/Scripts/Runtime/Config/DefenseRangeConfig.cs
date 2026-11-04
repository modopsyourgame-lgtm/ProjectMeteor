using System;
using UnityEngine;

namespace ProjectMeteor
{
    [Serializable]
    public sealed class DefenseRangeConfig
    {
        [Min(8)] public int segments = 128;
        [Min(0.01f)] public float width = 0.8f;
        [Min(0f)] public float surfaceOffset = 0.3f;
        [ColorUsage(true, true)] public Color color = new Color(0.1f, 1.6f, 1.8f, 1f);
        [ColorUsage(true, true)] public Color groundColor = new Color(1.6f, .65f, .1f, 1f);
    }
}
