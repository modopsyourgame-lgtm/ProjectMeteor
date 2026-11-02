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
        public EnemyArchetypeConfig[] archetypes = CreateDefaults();
        static readonly EnemyArchetypeConfig[] Fallback = CreateDefaults();

        public EnemyArchetypeConfig Get(EnemyKind kind)
        {
            int i = Mathf.Clamp((int)kind, 0, 3);
            return archetypes != null && i < archetypes.Length && archetypes[i] != null ? archetypes[i] : Fallback[i];
        }
        static EnemyArchetypeConfig[] CreateDefaults() => new[]
        {
            new EnemyArchetypeConfig { hitPoints=300, damage=.1f, attackInterval=1, attackRange=1.5f, oreDrop=3 },
            new EnemyArchetypeConfig { hitPoints=450, damage=.12f, attackInterval=1.2f, attackRange=2, oreDrop=5 },
            new EnemyArchetypeConfig { hitPoints=100, damage=.1f, attackInterval=1.2f, attackRange=35, oreDrop=8 },
            new EnemyArchetypeConfig { hitPoints=60, damage=.1f, attackInterval=1, attackRange=100, oreDrop=6 },
        };
    }
}
