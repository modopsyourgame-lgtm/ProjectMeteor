using System;
using UnityEngine;

namespace ProjectMeteor
{
    [Serializable]
    public sealed class BuildingHealthConfig
    {
        [Tooltip("BuildingKind 순서: 추출기1/포탑/미사일/레이저/보호막/레이더/송전탑/건조소/송신기/수신기/기둥1/2/3/핵/추출기2/3/본부")]
        public float[] hitPointsByKind = { 150, 150, 150, 150, 200, 120, 100, 400, 100, 100, 40, 60, 80, 500, 300, 600, 1000 };
        [Range(0f, 1f)] public float repairRatio = .5f;
        [Min(1f)] public float playerHitPoints = 100f;
        [Min(0f)] public float respawnSeconds = 5f;
        [Range(0f, 1f)] public float deathResourceLossRatio = .2f;
        [Min(0f)] public float respawnClearance = 3f;
        [Min(0f)] public float restartGraceSeconds = 1f;

        public float MaximumFor(BuildingKind kind)
        {
            int index = (int)kind;
            float value = hitPointsByKind != null && index >= 0 && index < hitPointsByKind.Length ? hitPointsByKind[index] : 150f;
            return value > 0 && !float.IsInfinity(value) ? value : 1f;
        }
    }
}
