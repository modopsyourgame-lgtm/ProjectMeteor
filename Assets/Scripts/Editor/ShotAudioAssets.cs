using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.EditorTools
{
    internal static class PcmWave
    {
        public static void WriteMonoHeader(BinaryWriter writer, int rate, int count)
        {
            writer.Write(Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + count * 2);
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16);
            writer.Write((short)1); writer.Write((short)1); writer.Write(rate); writer.Write(rate * 2);
            writer.Write((short)2); writer.Write((short)16);
            writer.Write(Encoding.ASCII.GetBytes("data")); writer.Write(count * 2);
        }
    }

    public static class ShotAudioAssets
    {
        public const string HitPath = "Assets/Audio/PistolHit.wav";
        public const string KillPath = "Assets/Audio/PistolKill.wav";

        public static void Build(ShotFeedbackConfig config, PrefabCatalog catalog)
        {
            MaterialFactory.EnsureFolder("Assets/Audio");
            catalog.pistolHit = BuildTone(HitPath, config.sampleRate, config.hitSeconds, config.hitStartHz, config.hitEndHz);
            catalog.pistolKill = BuildTone(KillPath, config.sampleRate, config.killSeconds, config.killStartHz, config.killEndHz);
            EditorUtility.SetDirty(catalog);
        }

        static AudioClip BuildTone(string path, int rate, float seconds, float fromHz, float toHz)
        {
            WriteToneIfMissing(path, rate, seconds, fromHz, toHz);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }

        public static void WriteToneIfMissing(string path, int rate, float seconds, float fromHz, float toHz)
        {
            if (File.Exists(path)) return;
            rate = Mathf.Clamp(rate, 8000, 192000);
            int count = Mathf.Max(1, Mathf.CeilToInt(Mathf.Clamp(seconds, 0, 10) * rate));
            using (var writer = new BinaryWriter(File.Create(path)))
            {
                PcmWave.WriteMonoHeader(writer, rate, count);
                double phase = 0;
                for (int i = 0; i < count; i++)
                {
                    double progress = (double)i / Math.Max(1, count - 1);
                    double envelope = Math.Sin(Math.PI * progress);
                    double frequency = fromHz + (toHz - fromHz) * progress;
                    writer.Write((short)(Math.Sin(phase) * envelope * envelope * short.MaxValue));
                    phase += 2 * Math.PI * frequency / rate;
                }
            }
        }
    }
}
