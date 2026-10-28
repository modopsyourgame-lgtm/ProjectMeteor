using System;
using System.IO;
using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public class NukeEffectsMathTests
    {
        [TestCase(0, 1, 0)]
        [TestCase(340, .8866667f, 1)]
        [TestCase(1500, .5f, 4.411765f)]
        [TestCase(2720, .0933333f, 8)]
        [TestCase(3400, 0, 8)]
        public void DistanceAndView_ControlFlashShakeAndSound(float meters, float attenuation, float delay)
        {
            var c = new NukeFxConfig();
            Assert.AreEqual(attenuation, NukeEffectMath.Attenuation(meters, c), .00001);
            Assert.AreEqual(attenuation, NukeEffectMath.Flash(meters, true, c), .00001);
            Assert.AreEqual(attenuation * .1f, NukeEffectMath.Flash(meters, false, c), .00001);
            Assert.AreEqual(delay, NukeEffectMath.SoundDelay(meters, c), .00001);
            Assert.AreEqual(Vector3.zero, NukeEffectMath.Shake(c.shakeSeconds, meters, c));
            Assert.AreEqual(Vector3.zero, NukeEffectMath.Shake(.1f, meters, c, 0));
            Metric.Log($"핵 연출 거리 {meters}m: 섬광 앞{attenuation:F4}/뒤{attenuation * .1f:F4}, 진동 최대{c.shakeMeters * attenuation:F4}m·{c.shakeSeconds * attenuation:F4}s, 폭발음{delay:F4}s");
        }

        [Test]
        public void AudioSynthesis_WritesPcmWave_AndNeverOverwritesReplacement()
        {
            string path = Path.Combine(Path.GetTempPath(), "MeteorSiren-" + Guid.NewGuid() + ".wav");
            try
            {
                NukeAudioAssets.WriteIfMissing(path, new NukeFxConfig(), true);
                byte[] bytes = File.ReadAllBytes(path);
                Assert.AreEqual("RIFF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
                Assert.AreEqual(22050, BitConverter.ToInt32(bytes, 24));
                Assert.AreEqual(16, BitConverter.ToInt16(bytes, 34));
                Assert.AreEqual(44 + 22050 * 3 * 2, bytes.Length);
                int low = Crossings(bytes, .05f, .25f), high = Crossings(bytes, 1.4f, 1.6f), end = Crossings(bytes, 2.75f, 2.95f);
                Assert.Greater(high, low * 1.8f); Assert.Less(Math.Abs(low - end), 10);
                byte[] replacement = { 1, 2, 3, 4 };
                File.WriteAllBytes(path, replacement);
                NukeAudioAssets.WriteIfMissing(path, new NukeFxConfig(), true);
                CollectionAssert.AreEqual(replacement, File.ReadAllBytes(path));
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        }
        static int Crossings(byte[] b, float start, float end)
        {
            int count = 0, first = (int)(start * 22050), last = (int)(end * 22050);
            for (int i = first + 1; i < last; i++)
                if (BitConverter.ToInt16(b, 44 + (i - 1) * 2) < 0 && BitConverter.ToInt16(b, 44 + i * 2) >= 0) count++;
            return count;
        }
        [Test]
        public void Migration21_PreservesCustomEffects()
        {
            var c = GameConfig.CreateDefault();
            try
            {
                c.schemaVersion = 20; c.nukeFx.cloudHeight = 321; c.nukeFx.sirenVolume = .23f;
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 20, GameConfigMigrations.Apply(c));
                Assert.AreEqual(321, c.nukeFx.cloudHeight); Assert.AreEqual(.23f, c.nukeFx.sirenVolume);
                Assert.AreEqual(0, GameConfigMigrations.Apply(c));
            }
            finally { UnityEngine.Object.DestroyImmediate(c); }
        }
    }
}
