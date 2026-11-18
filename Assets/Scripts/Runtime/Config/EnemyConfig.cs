using System;
using UnityEngine;

namespace ProjectMeteor
{
    public enum EnemyKind { Spider, Insect, Robot, Drone }
    public enum NativeEnemyTier { Hatchling, Spider, Insect, GiantSpider }

    [Serializable]
    public sealed class EnemyArchetypeConfig
    {
        public float hitPoints = 40f, damage = 6f, attackInterval = 1f, attackRange = 1.5f;
        public int oreDrop = 3;
    }

    [Serializable]
    public sealed class NativeTierConfig
    {
        public float[] unlockSeconds = { 0f, 480f, 840f, 1320f };
        public float[] afterSpider = { .22f, .78f, 0f, 0f };
        public float[] afterInsect = { .06f, .30f, .64f, 0f };
        public float[] afterGiant = { .03f, .17f, .42f, .38f };
        public EnemyArchetypeConfig hatchling = new EnemyArchetypeConfig
            { hitPoints = 120f, damage = .21f, attackInterval = 1f, attackRange = 1.5f, oreDrop = 3 };
        public EnemyArchetypeConfig giant = new EnemyArchetypeConfig
            { hitPoints = 2500f, damage = .55f, attackInterval = 1f, attackRange = 1.5f, oreDrop = 3 };
        [Min(.01f)] public float hatchlingScale = .65f, giantScale = 1.7f;
        public Color hatchlingColor = new Color(.82f, .63f, .41f), giantColor = new Color(.37f, .11f, .38f);

        bool Unlocked(int tier, double gameSeconds) => unlockSeconds != null && tier < unlockSeconds.Length
            && gameSeconds >= Mathf.Max(0f, unlockSeconds[tier]);

        public NativeEnemyTier Choose(double gameSeconds, float roll)
        {
            float[] weights = Unlocked(3, gameSeconds) ? afterGiant : Unlocked(2, gameSeconds) ? afterInsect
                : Unlocked(1, gameSeconds) ? afterSpider : null;
            if (weights == null) return NativeEnemyTier.Hatchling;

            float a = Weight(weights, 0, gameSeconds), b = Weight(weights, 1, gameSeconds);
            float c = Weight(weights, 2, gameSeconds), d = Weight(weights, 3, gameSeconds);
            float sample = Mathf.Clamp01(roll) * (a + b + c + d);
            if (sample < a) return NativeEnemyTier.Hatchling;
            if (sample < a + b) return NativeEnemyTier.Spider;
            if (sample < a + b + c) return NativeEnemyTier.Insect;
            if (d > 0f) return NativeEnemyTier.GiantSpider;
            if (c > 0f) return NativeEnemyTier.Insect;
            return b > 0f ? NativeEnemyTier.Spider : NativeEnemyTier.Hatchling;
        }

        float Weight(float[] weights, int tier, double gameSeconds)
            => tier < weights.Length && Unlocked(tier, gameSeconds) && SurfaceNav.Finite(weights[tier])
                ? Mathf.Max(0f, weights[tier]) : 0f;
    }

    [Serializable]
    public sealed class EnemyConfig
    {
        public float detectionRadius = 180f, retargetSeconds = .25f, dropMergeRadius = 2f;
        public int maxActive = 200;
        [Tooltip("같은 건물을 계속 근접 공격한 뒤 옆 공격 지점으로 이동하기 시작하는 게임초 (0=끔)")][Min(0)] public float meleeRepositionDelay = 10f;
        [Tooltip("근접 타격 뒤 건물 둘레를 따라 옮기는 거리(m, 0=끔)")][Min(0)] public float meleeRepositionStep = 2f;
        public EnemyArchetypeConfig[] archetypes = CreateDefaults();
        public NativeTierConfig nativeTiers = new NativeTierConfig();
        static readonly EnemyArchetypeConfig[] Fallback = CreateDefaults();
        static readonly NativeTierConfig NativeDefaults = new NativeTierConfig();

        public EnemyArchetypeConfig Get(EnemyKind kind)
        {
            int i = Mathf.Clamp((int)kind, 0, 3);
            return archetypes != null && i < archetypes.Length && archetypes[i] != null ? archetypes[i] : Fallback[i];
        }

        public NativeEnemyTier ChooseNative(double gameSeconds, float roll)
            => (nativeTiers ?? NativeDefaults).Choose(gameSeconds, roll);

        public EnemyArchetypeConfig GetNative(NativeEnemyTier tier)
        {
            switch (tier)
            {
                case NativeEnemyTier.Hatchling: return nativeTiers?.hatchling ?? NativeDefaults.hatchling;
                case NativeEnemyTier.Insect: return Get(EnemyKind.Insect);
                case NativeEnemyTier.GiantSpider: return nativeTiers?.giant ?? NativeDefaults.giant;
                default: return Get(EnemyKind.Spider);
            }
        }
        static EnemyArchetypeConfig[] CreateDefaults() => new[]
        {
            new EnemyArchetypeConfig { hitPoints=750, damage=.3f, attackInterval=1, attackRange=1.5f, oreDrop=3 },   // 11차 2단계: 8차 300 / .1
            new EnemyArchetypeConfig { hitPoints=1125, damage=.28f, attackInterval=1.2f, attackRange=2, oreDrop=5 },
            new EnemyArchetypeConfig { hitPoints=100, damage=.1f, attackInterval=1.2f, attackRange=35, oreDrop=8 },
            new EnemyArchetypeConfig { hitPoints=60, damage=.1f, attackInterval=1, attackRange=100, oreDrop=6 },
        };
    }
}
