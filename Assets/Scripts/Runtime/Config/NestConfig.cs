using System;

namespace ProjectMeteor
{
    [Serializable]
    public sealed class NestConfig
    {
        public int seed = 20261031, count = 317, oreReward = 30, placementAttempts = 4096;
        public float minHeadquartersDistance = 1200f, minSpacing = 500f, hitPoints = 300f, footprintRadius = 3f;
        public float spawnRing = 6f, firstSpawnDelay = 1f, stageSeconds = 180f;
        public float[] spawnIntervals = { 180f, 180f, 180f, 180f };
        public int[] groupSizes = { 2, 2, 2, 2 };
        public int[] populationCaps = { 2, 6, 12, 20 };
        public int spawnAttempts = 32;
    }
}
