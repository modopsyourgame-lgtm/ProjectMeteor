using System;
using UnityEngine;

namespace ProjectMeteor
{
    public enum EnemyKind { Spider, Insect, Robot, Drone }

    [Serializable]
    public sealed class EnemyArchetypeConfig
    {
        public float hitPoints = 40f, damage = 6f, attackInterval = 1f, attackRange = 1.5f;
        public int oreDrop = 3;
    }

    [Serializable]
    public sealed class EnemyConfig
    {
        public float detectionRadius = 180f, retargetSeconds = .25f, dropMergeRadius = 2f;
        public int maxActive = 200;
        [Tooltip("같은 건물을 계속 근접 공격한 뒤 옆 공격 지점으로 이동하기 시작하는 게임초 (0=끔)")][Min(0)] public float meleeRepositionDelay = 10f;
        [Tooltip("근접 타격 뒤 건물 둘레를 따라 옮기는 거리(m, 0=끔)")][Min(0)] public float meleeRepositionStep = 2f;
        public EnemyArchetypeConfig[] archetypes = CreateDefaults();
        static readonly EnemyArchetypeConfig[] Fallback = CreateDefaults();

        public EnemyArchetypeConfig Get(EnemyKind kind)
        {
            int i = Mathf.Clamp((int)kind, 0, 3);
            return archetypes != null && i < archetypes.Length && archetypes[i] != null ? archetypes[i] : Fallback[i];
        }
        static EnemyArchetypeConfig[] CreateDefaults() => new[]
        {
            new EnemyArchetypeConfig { hitPoints=750, damage=.3f, attackInterval=1, attackRange=1.5f, oreDrop=3 },   // 11차 2단계: 8차 300 / .1
            new EnemyArchetypeConfig { hitPoints=1125, damage=.36f, attackInterval=1.2f, attackRange=2, oreDrop=5 },   // 11차 2단계: 8차 450 / .12
            new EnemyArchetypeConfig { hitPoints=100, damage=.1f, attackInterval=1.2f, attackRange=35, oreDrop=8 },
            new EnemyArchetypeConfig { hitPoints=60, damage=.1f, attackInterval=1, attackRange=100, oreDrop=6 },
        };
    }
}
