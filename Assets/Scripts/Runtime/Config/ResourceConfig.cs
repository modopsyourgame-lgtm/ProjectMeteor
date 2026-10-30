using System;
using UnityEngine;

namespace ProjectMeteor
{
    [Serializable]
    public sealed class ResourceConfig
    {
        public bool enabled = true;
        public int seed = 20261029;
        [Range(1, 10)] public int cellDepth = 7;
        [Min(1f)] public float viewRadius = 450f;
        [Min(1f)] public float refreshMeters = 12f;
        [Min(1)] public int cellsPerFrame = 2;
        [Min(1)] public int maxLoadedNodes = 20000;
        [Min(1)] public int obstacleCacheCells = 512;
        [Min(0f)] public float maxViewerAltitude = 600f;
        [Min(0f)] public float treesPerHectare = 60f;
        [Min(0f)] public float orePerHectare = 4f;
        [Min(0.1f)] public float minSpacing = 3f;
        [Min(0f)] public float spawnClearRadius = 60f;
        [Min(0.1f)] public float treeRadius = 1f;
        [Min(0.1f)] public float treeHeight = 6f;
        [Min(0.1f)] public float oreRadius = 1.1f;
        [Min(0.1f)] public float oreHeight = 1.8f;
        [Min(0.1f)] public float gatherRange = 5f;
        [Min(0.01f)] public float treeGatherSeconds = 1.5f;
        [Min(0.01f)] public float oreGatherSeconds = 1f;
        [Min(1)] public int treeYield = 20;
        [Min(1)] public int oreYield = 10;
        [Min(1)] public int oreReserve = 50;
        [Min(0f)] public float treeRegrowSeconds = 300f;
        [Min(0f)] public float oreRegrowSeconds = 600f;
        [Min(0)] public int asteroidOreCount = 32;
        [Min(0f)] public float shadowDistance = 100f;
    }
}
