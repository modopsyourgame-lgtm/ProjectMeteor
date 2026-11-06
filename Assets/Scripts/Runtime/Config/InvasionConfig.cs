using System;

namespace ProjectMeteor
{
    [Serializable]
    public sealed class InvasionConfig
    {
        public int seed = 20261101;
        public float firstInvasionSeconds = 600f, checkInterval = 120f;
        public float initialChance = .9f, maxChance = .9f, chanceRampSeconds = 2700f;   // 11차 2단계: 8차 .2 / .8
        public int initialTroops = 3, maxTroops = 12, droneEvery = 3;
        public float troopGrowthSeconds = 600f;
        public float hitPoints = 1200f, startAltitude = 2000f, descentSpeed = 40f;
        public float landPause = 2f, unloadInterval = 1f, takeoffSpeed = 60f, exitAltitude = 2500f;
        public float footprintRadius = 7.5f, hitRadius = 8f, troopSpawnRing = 12f;
        public float landingOffsetMin = 80f, landingOffsetMax = 160f;
        public int placementAttempts = 32, shotDownOre = 30, markerLimit = 4;
        public float markerRadius = 12f;
        public float bodyHeight = 4f;
    }
}
