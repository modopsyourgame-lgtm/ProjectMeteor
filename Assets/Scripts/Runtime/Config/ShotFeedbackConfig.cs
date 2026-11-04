using System;
using UnityEngine;

namespace ProjectMeteor
{
    [Serializable]
    public sealed class ShotFeedbackConfig
    {
        [Min(0)] public float hitSeconds = .14f, killSeconds = .24f, flashSeconds = .09f;
        public Color hitMarkerColor = Color.white, killMarkerColor = new Color(1f, .42f, .14f);
        public Color flashColor = Color.white;
        [Min(0)] public float markerGap = 5f, markerArmLength = 9f, markerWidth = 2f, killDiamondSize = 5f;
        public Color markerOutlineColor = new Color(0f, 0f, 0f, .85f);
        [Min(0)] public float markerOutlineWidth = 1f;
        [Range(0, 1)] public float soundVolume = .4f;
        [Min(8000)] public int sampleRate = 22050;
        [Min(1)] public float hitStartHz = 980f, hitEndHz = 660f, killStartHz = 980f, killEndHz = 1560f;
    }
}
