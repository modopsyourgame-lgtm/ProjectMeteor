using System;
using UnityEngine;

namespace ProjectMeteor
{
    [Serializable]
    public class NukeFxConfig
    {
        public float effectDistance = 3000, flashSeconds = .65f, flashPeak = 1, behindFlashScale = .1f;
        public float shakeSeconds = 2.5f, shakeMeters = .5f, shakeDegrees = 1.5f, shakeFrequency = 24;
        public float soundSpeed = 340, soundMaxDelay = 8, explosionVolume = .8f, sirenVolume = .45f;
        public int audioSampleRate = 22050;
        public float sirenClipSeconds = 3, sirenLowHz = 420, sirenHighHz = 980, audioFadeSeconds = .04f;
        public float explosionClipSeconds = 5, explosionRumbleHz = 55;
        public float cloudSeconds = 20, fireSeconds = 2.5f, riseSeconds = 9, fadeStartSeconds = 12;
        public float cloudHeight = 420, capRadius = 240, stemRadius = 40, puffSize = 100, fireSize = 140;
        public int capParticles = 96, stemParticles = 48, fireParticles = 20;
        public Color fireColor = new Color(6, 1.4f, .08f, 1), smokeColor = new Color(.42f, .36f, .31f, .6f);
        public float shockSeconds = 3, shockRadius = 650, shockWidth = 6;
        public int shockSegments = 96;
        public Color shockColor = new Color(3, 1.1f, .3f, .8f);
    }
}
