using System;
using System.IO;
using System.Text;
using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public sealed class Phase8ShotAudioTests
    {
        [Test]
        public void BothReplaceableClipsAreReachableFromTheGameScene()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<PrefabCatalog>("Assets/Settings/PrefabCatalog.asset");
            Assert.IsNotNull(catalog.pistolHit);
            Assert.IsNotNull(catalog.pistolKill);
            Assert.AreEqual(ShotAudioAssets.HitPath, AssetDatabase.GetAssetPath(catalog.pistolHit));
            Assert.AreEqual(ShotAudioAssets.KillPath, AssetDatabase.GetAssetPath(catalog.pistolKill));
            var dependencies = AssetDatabase.GetDependencies("Assets/Scenes/Game.unity", true);
            CollectionAssert.Contains(dependencies, ShotAudioAssets.HitPath);
            CollectionAssert.Contains(dependencies, ShotAudioAssets.KillPath);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SynthesizedPcmHasRequestedPitchChangeAndPreservesAReplacement(bool kill)
        {
            var c = new ShotFeedbackConfig();
            float length = kill ? c.killSeconds : c.hitSeconds;
            float f0 = kill ? c.killStartHz : c.hitStartHz, f1 = kill ? c.killEndHz : c.hitEndHz;
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".wav");
            try
            {
                ShotAudioAssets.WriteToneIfMissing(path, c.sampleRate, length, f0, f1);
                byte[] wav = File.ReadAllBytes(path);
                Assert.AreEqual("RIFF", Encoding.ASCII.GetString(wav, 0, 4));
                Assert.AreEqual("WAVE", Encoding.ASCII.GetString(wav, 8, 4));
                Assert.AreEqual(c.sampleRate, BitConverter.ToInt32(wav, 24));
                int count = Mathf.CeilToInt(length * c.sampleRate);
                Assert.AreEqual(44 + count * 2, wav.Length);
                int first = 0, second = 0;
                for (int i = 1; i < count; i++)
                {
                    if (BitConverter.ToInt16(wav, 44 + 2 * i) <= 0 || BitConverter.ToInt16(wav, 42 + 2 * i) > 0) continue;
                    if (i < count / 2) first++; else second++;
                }
                Assert.Greater(Math.Min(first, second), 10);
                Assert.Greater(kill ? second - first : first - second, 2);
                byte[] replacement = { 17, 3, 9, 41 };
                File.WriteAllBytes(path, replacement);
                ShotAudioAssets.WriteToneIfMissing(path, c.sampleRate, length, f0, f1);
                CollectionAssert.AreEqual(replacement, File.ReadAllBytes(path));
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        }
    }
}
