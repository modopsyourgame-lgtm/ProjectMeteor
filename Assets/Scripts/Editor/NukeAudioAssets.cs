using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.EditorTools
{
    public static class NukeAudioAssets
    {
        public const string SirenPath = "Assets/Audio/NukeSiren.wav";
        public const string BoomPath = "Assets/Audio/NukeExplosion.wav";
        public static void Build(GameConfig config, PrefabCatalog catalog)
        {
            MaterialFactory.EnsureFolder("Assets/Audio");
            WriteIfMissing(SirenPath, config.nukeFx, true);
            WriteIfMissing(BoomPath, config.nukeFx, false);
            AssetDatabase.ImportAsset(SirenPath, ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(BoomPath, ImportAssetOptions.ForceSynchronousImport);
            catalog.nukeSiren = AssetDatabase.LoadAssetAtPath<AudioClip>(SirenPath);
            catalog.nukeExplosion = AssetDatabase.LoadAssetAtPath<AudioClip>(BoomPath);
            const string materialPath = "Assets/Materials/NukeCloud.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                material = new Material(Shader.Find("ProjectMeteor/NukeCloud")) { name = "NukeCloud" };
                AssetDatabase.CreateAsset(material, materialPath);
            }
            catalog.nukeCloudMaterial = material;
            EditorUtility.SetDirty(catalog);
        }

        // 사용자 교체 파일은 길이/소리가 달라도 덮어쓰지 않는다.
        public static void WriteIfMissing(string path, NukeFxConfig c, bool siren)
        {
            if (File.Exists(path)) return;
            int rate = Mathf.Max(8000, c.audioSampleRate);
            float seconds = Mathf.Max(.1f, siren ? c.sirenClipSeconds : c.explosionClipSeconds);
            int count = Mathf.CeilToInt(seconds * rate);
            using (var writer = new BinaryWriter(File.Create(path)))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + count * 2);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16);
                writer.Write((short)1); writer.Write((short)1); writer.Write(rate); writer.Write(rate * 2);
                writer.Write((short)2); writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data")); writer.Write(count * 2);
                var random = new System.Random(20261028);
                double phase = 0, lowNoise = 0;
                for (int i = 0; i < count; i++)
                {
                    double t = (double)i / rate;
                    double fade = Math.Min(1, Math.Min(t, seconds - t) / Math.Max(.001, c.audioFadeSeconds));
                    double value;
                    if (siren)
                    {
                        double hz = c.sirenLowHz + (c.sirenHighHz - c.sirenLowHz) * (.5 - .5 * Math.Cos(2 * Math.PI * t / seconds));
                        phase += 2 * Math.PI * hz / rate;
                        value = .65 * Math.Sin(phase) + .25 * Math.Sin(2 * phase) + .1 * Math.Sin(3 * phase);
                    }
                    else
                    {
                        double noise = random.NextDouble() * 2 - 1;
                        lowNoise = lowNoise * .94 + noise * .06;
                        value = Math.Exp(-t * 1.1) * (.45 * Math.Sin(2 * Math.PI * c.explosionRumbleHz * t) + 2 * lowNoise + .3 * noise * Math.Exp(-t * 8));
                    }
                    writer.Write((short)(Math.Max(-1, Math.Min(1, value * fade)) * short.MaxValue));
                }
            }
        }
    }
}
