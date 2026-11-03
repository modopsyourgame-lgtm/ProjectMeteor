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
        [Tooltip("난이도 시험(Phase6DifficultyTelemetry)의 10초 구간 정체 판정 (7차 4단계): 구간에 본부 50m 도착이나 공격이 없으면 목표 쪽 순진행이 이 값(m) 이상이어야 정체가 아니다. 6차는 > 0 이라 왕복 · 미세 이동을 거르지 못했다 (실측 통과 최소 순진행 14.45~26.09m)")]
        [Min(0f)] public float windowMinProgress = 0.5f;
        public bool recoveryEnabled = true;
        [Min(0.1f)] public float recoveryDelaySeconds = 30f;
        [Min(0.1f)] public float recoverySearchRadius = 20f;
        [Min(0.1f)] public float recoverySearchStep = 1f;
        [Range(4, 128)] public int recoveryDirectionSamples = 32;
    }
}
