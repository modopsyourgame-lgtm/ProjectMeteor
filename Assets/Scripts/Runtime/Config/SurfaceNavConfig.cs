using System;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>구면 지상/비행 이동과 국소 장애물 회피. 거리=m, 시간=게임 초.</summary>
    [Serializable]
    public sealed class SurfaceNavConfig
    {
        [Min(0.01f)] public float groundSpeed = 4f;
        [Min(0.01f)] public float flightSpeed = 8f;
        [Min(0.01f)] public float agentRadius = 0.5f;
        [Min(0f)] public float clearance = 0.1f;
        [Min(0f)] public float flightAltitude = 60f;
        [Min(0.001f)] public float maxSubstepSeconds = 0.1f;
        [Min(0.01f)] public float maxSubstepDistance = 0.5f;
        [Min(0.1f)] public float lookahead = 8f;
        [Min(1f)] public float queryRadius = 50f;
        [Min(0.1f)] public float queryRefreshMeters = 6f;
        [Min(0.1f)] public float stuckSeconds = 3f;
        [Min(0.01f)] public float progressDistance = 0.5f;
        [Min(0.01f)] public float repathSeconds = 1f;
        [Range(5, 101)] public int localGridSize = 41;
        [Min(0.1f)] public float localGridSpacing = 1.5f;
        [Min(0.1f)] public float goalStallSeconds = 10f;
        public bool recoveryEnabled = true;
        [Min(0.1f)] public float recoveryDelaySeconds = 30f;
        [Min(0.1f)] public float recoverySearchRadius = 20f;
        [Min(0.1f)] public float recoverySearchStep = 1f;
        [Range(4, 128)] public int recoveryDirectionSamples = 32;
    }
}
