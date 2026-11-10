using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.EditorTools
{
    /// <summary>WAV 한 개의 머리말 정보 (표본 데이터는 읽지 않는다). 소리 연결 시험과 임포트 정책이 쓴다.</summary>
    public readonly struct WavInfo
    {
        public readonly int Channels, SampleRate, Bits, Frames;
        public float Seconds => SampleRate > 0 ? (float)Frames / SampleRate : 0f;

        WavInfo(int channels, int rate, int bits, int frames) { Channels = channels; SampleRate = rate; Bits = bits; Frames = frames; }

        /// <summary>PCM WAV 의 fmt · data 덩어리를 찾아 읽는다. 형식이 맞지 않으면 예외.</summary>
        public static WavInfo Read(string path)
        {
            byte[] b = File.ReadAllBytes(path);
            if (b.Length < 44 || Encoding.ASCII.GetString(b, 0, 4) != "RIFF" || Encoding.ASCII.GetString(b, 8, 4) != "WAVE") throw new InvalidDataException("WAV 가 아니다: " + path);
            int channels = 0, rate = 0, bits = 0, dataBytes = -1;
            for (int pos = 12; pos + 8 <= b.Length;)
            {
                string id = Encoding.ASCII.GetString(b, pos, 4);
                int size = BitConverter.ToInt32(b, pos + 4);
                if (id == "fmt ")
                {
                    if (BitConverter.ToInt16(b, pos + 8) != 1) throw new InvalidDataException("PCM 이 아니다: " + path);
                    channels = BitConverter.ToInt16(b, pos + 10); rate = BitConverter.ToInt32(b, pos + 12); bits = BitConverter.ToInt16(b, pos + 22);
                }
                else if (id == "data") { dataBytes = Math.Min(size, b.Length - pos - 8); break; }
                pos += 8 + size + (size & 1);
            }
            if (channels <= 0 || bits <= 0 || dataBytes < 0) throw new InvalidDataException("fmt/data 덩어리가 없다: " + path);
            return new WavInfo(channels, rate, bits, dataBytes / (channels * (bits / 8)));
        }

        /// <summary>16비트 표본 전부 (채널이 섞인 순서 그대로)</summary>
        public static short[] ReadSamples16(string path)
        {
            byte[] b = File.ReadAllBytes(path);
            int pos = 12;
            while (pos + 8 <= b.Length)
            {
                string id = Encoding.ASCII.GetString(b, pos, 4);
                int size = BitConverter.ToInt32(b, pos + 4);
                if (id == "data")
                {
                    int count = Math.Min(size, b.Length - pos - 8) / 2;
                    var s = new short[count];
                    Buffer.BlockCopy(b, pos + 8, s, 0, count * 2);
                    return s;
                }
                pos += 8 + size + (size & 1);
            }
            throw new InvalidDataException("data 덩어리가 없다: " + path);
        }
    }

    /// <summary>
    /// 사용자가 고른 외부 효과음(Sonniss 번들을 가공한 WAV)의 임포트 정책 (소리-1단계).
    /// 위치가 있는 소리는 모노 강제, 짧은 소리는 메모리에 풀어서(무압축 PCM) 읽고 긴 소리(<see cref="LongSeconds"/> 이상)는 압축 상태로 읽는다.
    /// 이미 가공 단계에서 소리마다 음량을 맞춘 파일이라 임포트의 '정규화'는 끈다 (모노 강제를 켜면 Unity 가 기본으로 최대치까지 키운다).
    /// 한 파일에 한 번만 적용한다(<see cref="Marker"/> 가 userData 에 남는다) - 이후 사용자가 임포트 설정을 바꾸면 그대로 둔다.
    /// </summary>
    public static class SoundImportPolicy
    {
        /// <summary>이 길이(초) 이상이면 긴 소리: 압축 상태로 로드</summary>
        public const float LongSeconds = 2f;
        public const string Marker = "meteor-sound-import-v1";
        public const float VorbisQuality = .7f;

        /// <summary>외부 효과음 파일 (소리 자리 연결). 새 자리가 늘면 여기에 더한다.</summary>
        public static readonly string[] ChosenFiles =
        {
            "Assets/Audio/LaserBeamLoop.wav", "Assets/Audio/LaserHit.wav", "Assets/Audio/LaserHitB.wav", "Assets/Audio/MissileFlightLoop.wav",
            "Assets/Audio/BulletWhiz.wav", "Assets/Audio/NukeExplosion.wav", "Assets/Audio/NukeBlastLayer.wav", "Assets/Audio/NukeSiren.wav",
            "Assets/Audio/PistolKill.wav", "Assets/Audio/LaserFireStart.wav",
            // 소리-2단계: 새 사건의 소리
            "Assets/Audio/PlayerHurt.wav", "Assets/Audio/ShieldHit.wav", "Assets/Audio/MeteorShotDown.wav", "Assets/Audio/Demolish.wav",
            "Assets/Audio/UiDeny.wav", "Assets/Audio/Pickup.wav", "Assets/Audio/MeteorWarning.wav", "Assets/Audio/ExtractorHumLoop.wav",
        };

        public static bool IsLong(float seconds) => seconds >= LongSeconds;

        /// <summary>정책을 적용한다. 이미 적용했거나 파일이 없으면 false.</summary>
        public static bool Apply(string path)
        {
            if (!File.Exists(path)) return false;
            var importer = AssetImporter.GetAtPath(path) as AudioImporter;
            if (importer == null || importer.userData == Marker) return false;
            bool isLong = IsLong(WavInfo.Read(path).Seconds);
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            settings.loadType = isLong ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
            settings.compressionFormat = isLong ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.PCM;
            settings.quality = VorbisQuality;
            settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            settings.preloadAudioData = true;   // 6000.x 에서는 샘플 설정 안으로 옮겨졌다 (AudioImporter.preloadAudioData 는 사용 불가)
            importer.defaultSampleSettings = settings;
            importer.forceToMono = true;
            importer.loadInBackground = false;
            importer.userData = Marker;
            importer.SaveAndReimport();
            DisableNormalize(path);
            return true;
        }

        /// <summary>정규화를 끈다. API 에 속성이 없어 .meta 의 <c>normalize</c> 줄을 직접 고친다 (모노 강제를 켠 파일의 음량이 최대치로 바뀌는 것을 막는다).</summary>
        static void DisableNormalize(string path)
        {
            string meta = AssetDatabase.GetTextMetaFilePathFromAssetPath(path);
            if (!File.Exists(meta)) return;
            string text = File.ReadAllText(meta);
            if (!text.Contains("  normalize: 1")) return;
            File.WriteAllText(meta, text.Replace("  normalize: 1", "  normalize: 0"));
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        }

        /// <summary>목록의 모든 파일에 정책을 적용하고 적용한 수를 돌려준다</summary>
        public static int ApplyAll()
        {
            int applied = 0;
            for (int i = 0; i < ChosenFiles.Length; i++) if (Apply(ChosenFiles[i])) applied++;
            return applied;
        }
    }
}
