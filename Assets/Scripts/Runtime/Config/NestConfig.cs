using System;

namespace ProjectMeteor
{
    [Serializable]
    public sealed class NestConfig
    {
        public int seed = 20261031, count = 24, oreReward = 30, placementAttempts = 4096;
        public float minHeadquartersDistance = 1200f, minSpacing = 500f, hitPoints = 300f, footprintRadius = 3f;
        public float spawnRing = 6f, firstSpawnDelay = 30f, stageSeconds = 900f;
        public float[] spawnIntervals = { 60f, 45f, 30f, 20f };
        public int[] groupSizes = { 1, 2, 3, 4 };
        public int[] populationCaps = { 24, 40, 60, 80 };
        public int spawnAttempts = 32;
    }
}
