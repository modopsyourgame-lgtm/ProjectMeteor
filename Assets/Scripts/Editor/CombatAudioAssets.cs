using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.EditorTools
{
    /// <summary>
    /// 전투 소리 합성 (9차 4단계). 외부 음원 없이 코드로 만든 16비트 모노 PCM WAV 10개를 <c>Assets/Audio</c> 에 쓰고 <see cref="PrefabCatalog"/> 의 슬롯에 잇는다.
    /// 같은 경로에 같은 이름의 WAV 가 이미 있으면 그대로 둔다(사용자가 교체한 파일 보존, 임포트 설정도 건드리지 않는다). 합성은 고정 시드라 결정적이다.
    /// 루프(포탑 연사 · 레이저 빔 · 미사일 비행)는 정수 사이클 정현 + 모듈로 감김 + 두 번 통과하는 필터로 처음과 끝이 이어진다.
    /// </summary>
    public static class CombatAudioAssets
    {
        public const string Folder = "Assets/Audio";

        /// <summary>종류의 WAV 경로 (합성하지 않는 NukeBlast 는 null: 기존 NukeExplosion 클립을 쓴다)</summary>
        public static string PathOf(CombatSound kind)
        {
            switch (kind)
            {
                case CombatSound.TurretBurst: return Folder + "/TurretBurstLoop.wav";
                case CombatSound.BulletHit: return Folder + "/BulletHit.wav";
                case CombatSound.LaserBeam: return Folder + "/LaserBeamLoop.wav";
                case CombatSound.LaserHit: return Folder + "/LaserHit.wav";
                case CombatSound.MissileLaunch: return Folder + "/MissileLaunch.wav";
                case CombatSound.MissileFlight: return Folder + "/MissileFlightLoop.wav";
                case CombatSound.MissileExplosion: return Folder + "/MissileExplosion.wav";
                case CombatSound.PistolShot: return Folder + "/PistolShot.wav";
                case CombatSound.EnemyShot: return Folder + "/EnemyShot.wav";
                case CombatSound.BulletWhiz: return Folder + "/BulletWhiz.wav";
                case CombatSound.NukeBlastLayer: return NukeBlastLayerPath;   // 소리-1단계: 합성하지 않는 외부 파일 (SoundImportPolicy.ChosenFiles)
                case CombatSound.LaserFireStart: return LaserFireStartPath;
                case CombatSound.PlayerHurt: return Folder + "/PlayerHurt.wav";   // 소리-2단계: 새 사건의 외부 소리
                case CombatSound.ShieldHit: return Folder + "/ShieldHit.wav";
                case CombatSound.MeteorShotDown: return Folder + "/MeteorShotDown.wav";
                case CombatSound.Demolish: return Folder + "/Demolish.wav";
                case CombatSound.UiDeny: return Folder + "/UiDeny.wav";
                case CombatSound.Pickup: return Folder + "/Pickup.wav";
                case CombatSound.MeteorWarning: return Folder + "/MeteorWarning.wav";
                case CombatSound.ExtractorHum: return Folder + "/ExtractorHumLoop.wav";
                default: return null;
            }
        }

        public const string LaserHitBPath = Folder + "/LaserHitB.wav", NukeBlastLayerPath = Folder + "/NukeBlastLayer.wav", LaserFireStartPath = Folder + "/LaserFireStart.wav";

        /// <summary>합성하지 않고 사용자가 고른 외부 파일(가공본)을 그대로 쓰는 새 슬롯의 클립을 불러 잇는다. 파일이 없으면 null (슬롯이 비면 그 소리는 나지 않는다).</summary>
        static AudioClip LoadExternal(string path)
        {
            if (!File.Exists(path)) { Debug.LogWarning("[CombatAudioAssets] 소리 파일이 없다: " + path); return null; }
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }

        /// <summary>루프 클립인가 (처음과 끝이 이어지도록 합성한다)</summary>
        public static bool IsLoop(CombatSound kind) => kind == CombatSound.TurretBurst || kind == CombatSound.LaserBeam || kind == CombatSound.MissileFlight;

        /// <summary>이 클래스가 합성하는 10종</summary>
        public static readonly CombatSound[] Synthesized =
        {
            CombatSound.TurretBurst, CombatSound.BulletHit, CombatSound.LaserBeam, CombatSound.LaserHit, CombatSound.MissileLaunch,
            CombatSound.MissileFlight, CombatSound.MissileExplosion, CombatSound.PistolShot, CombatSound.EnemyShot, CombatSound.BulletWhiz,
        };

        public static void Build(CombatAudioConfig config, PrefabCatalog catalog)
        {
            MaterialFactory.EnsureFolder(Folder);
            catalog.turretBurstLoop = BuildClip(CombatSound.TurretBurst, config);
            catalog.bulletHit = BuildClip(CombatSound.BulletHit, config);
            catalog.laserBeamLoop = BuildClip(CombatSound.LaserBeam, config);
            catalog.laserHit = BuildClip(CombatSound.LaserHit, config);
            catalog.missileLaunch = BuildClip(CombatSound.MissileLaunch, config);
            catalog.missileFlightLoop = BuildClip(CombatSound.MissileFlight, config);
            catalog.missileExplosion = BuildClip(CombatSound.MissileExplosion, config);
            catalog.pistolShot = BuildClip(CombatSound.PistolShot, config);
            catalog.enemyShot = BuildClip(CombatSound.EnemyShot, config);
            catalog.bulletWhiz = BuildClip(CombatSound.BulletWhiz, config);
            // 소리-1단계: 사용자가 고른 외부 소리로 바꾼 슬롯의 임포트 정책(모노 강제 · 짧은 소리 풀어서 / 긴 소리 압축)을 파일마다 한 번 적용하고,
            // 다시 가져오면서 바뀐 클립 참조를 새로 잇는다 (기존 자리 + 새 자리)
            SoundImportPolicy.ApplyAll();
            catalog.laserBeamLoop = AssetDatabase.LoadAssetAtPath<AudioClip>(PathOf(CombatSound.LaserBeam));
            catalog.laserHit = AssetDatabase.LoadAssetAtPath<AudioClip>(PathOf(CombatSound.LaserHit));
            catalog.missileFlightLoop = AssetDatabase.LoadAssetAtPath<AudioClip>(PathOf(CombatSound.MissileFlight));
            catalog.bulletWhiz = AssetDatabase.LoadAssetAtPath<AudioClip>(PathOf(CombatSound.BulletWhiz));
            catalog.nukeSiren = AssetDatabase.LoadAssetAtPath<AudioClip>(NukeAudioAssets.SirenPath);
            catalog.nukeExplosion = AssetDatabase.LoadAssetAtPath<AudioClip>(NukeAudioAssets.BoomPath);
            catalog.pistolKill = AssetDatabase.LoadAssetAtPath<AudioClip>(ShotAudioAssets.KillPath);
            catalog.laserHitB = LoadExternal(LaserHitBPath);
            catalog.nukeBlastLayer = LoadExternal(NukeBlastLayerPath);
            catalog.laserFireStart = LoadExternal(LaserFireStartPath);
            catalog.playerHurt = LoadExternal(PathOf(CombatSound.PlayerHurt)); catalog.shieldHit = LoadExternal(PathOf(CombatSound.ShieldHit));
            catalog.meteorShotDown = LoadExternal(PathOf(CombatSound.MeteorShotDown)); catalog.demolish = LoadExternal(PathOf(CombatSound.Demolish));
            catalog.uiDeny = LoadExternal(PathOf(CombatSound.UiDeny)); catalog.pickup = LoadExternal(PathOf(CombatSound.Pickup));
            catalog.meteorWarning = LoadExternal(PathOf(CombatSound.MeteorWarning)); catalog.extractorHumLoop = LoadExternal(PathOf(CombatSound.ExtractorHum));
            // 아직 고르지 않은 자리(buildingHit · buildDone · uiClick)는 건드리지 않는다: 비어 있으면 소리 없음, 사용자가 직접 연결한 것은 그대로
            EditorUtility.SetDirty(catalog);
        }

        static AudioClip BuildClip(CombatSound kind, CombatAudioConfig config)
        {
            string path = PathOf(kind);
            bool created = WriteIfMissing(path, config, kind);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            if (created) ApplyImportSettings(path);   // 새로 만든 파일에만: 사용자가 바꾼 파일의 임포트 선택을 건드리지 않는다
            return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }

        /// <summary>파일이 없으면 합성해 쓰고 true, 이미 있으면 아무것도 하지 않고 false (교체 보존)</summary>
        public static bool WriteIfMissing(string path, CombatAudioConfig config, CombatSound kind)
        {
            if (File.Exists(path)) return false;
            int rate = Mathf.Clamp(config != null ? config.sampleRate : 22050, 8000, 192000);
            short[] samples = Synthesize(kind, rate);
            using (var writer = new BinaryWriter(File.Create(path)))
            {
                PcmWave.WriteMonoHeader(writer, rate, samples.Length);
                for (int i = 0; i < samples.Length; i++) writer.Write(samples[i]);
            }
            return true;
        }

        /// <summary>새 WAV 의 임포트: 무압축 PCM + 로드 때 풀기 + 미리 읽기 (루프 이음 · 첫 재생 지연 방지). 파일 하나 최대 약 88KB.</summary>
        static void ApplyImportSettings(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as AudioImporter;
            if (importer == null) return;
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            settings.loadType = AudioClipLoadType.DecompressOnLoad;
            settings.compressionFormat = AudioCompressionFormat.PCM;
            settings.preloadAudioData = true;   // 6000.x 에서는 샘플 설정 안으로 옮겨졌다 (AudioImporter.preloadAudioData 는 사용 불가)
            importer.defaultSampleSettings = settings;
            importer.loadInBackground = false;
            importer.SaveAndReimport();
        }

        // ── 합성 (순수 함수: 파일 없이 시험한다) ───────────────────────────────

        /// <summary>종류의 표본(16비트). 같은 입력이면 항상 같은 값이다. 피크는 0.8 FS 로 맞춘다(헤드룸).</summary>
        public static short[] Synthesize(CombatSound kind, int rate)
        {
            var random = new System.Random(20261105 + (int)kind);
            float[] x;
            switch (kind)
            {
                case CombatSound.TurretBurst: x = TurretBurst(rate, random); break;
                case CombatSound.BulletHit: x = BulletHit(rate, random); break;
                case CombatSound.LaserBeam: x = LaserBeam(rate, random); break;
                case CombatSound.LaserHit: x = LaserHit(rate, random); break;
                case CombatSound.MissileLaunch: x = MissileLaunch(rate, random); break;
                case CombatSound.MissileFlight: x = MissileFlight(rate, random); break;
                case CombatSound.MissileExplosion: x = MissileExplosion(rate, random); break;
                case CombatSound.PistolShot: x = PistolShot(rate, random); break;
                case CombatSound.EnemyShot: x = EnemyShot(rate, random); break;
                case CombatSound.BulletWhiz: x = BulletWhiz(rate, random); break;
                default: throw new ArgumentException("합성하지 않는 종류: " + kind);
            }
            if (IsLoop(kind)) RemoveMean(x);   // 루프는 직류 성분을 뺀다 (감쇠 정현 펄스는 면적이 한쪽으로 쏠려 연사 루프에 5% 가까이 쌓였다). 상수를 빼는 것이라 이음매는 그대로 이어진다
            return ToPcm(x);
        }

        static void RemoveMean(float[] x)
        {
            double sum = 0;
            for (int i = 0; i < x.Length; i++) sum += x[i];
            float mean = (float)(sum / x.Length);
            for (int i = 0; i < x.Length; i++) x[i] -= mean;
        }

        /// <summary>종류의 길이 (초). 합성 함수의 버퍼 길이와 같아야 한다 - 시험이 이 값으로 파일 길이를 확인한다.</summary>
        public static float SecondsOf(CombatSound kind)
        {
            switch (kind)
            {
                case CombatSound.TurretBurst: return 1f;
                case CombatSound.BulletHit: return .10f;
                case CombatSound.LaserBeam: return 2f;
                case CombatSound.LaserHit: return .25f;
                case CombatSound.MissileLaunch: return .9f;
                case CombatSound.MissileFlight: return 1f;
                case CombatSound.MissileExplosion: return 1.2f;
                case CombatSound.PistolShot: return .18f;
                case CombatSound.EnemyShot: return .14f;
                case CombatSound.BulletWhiz: return .22f;
                default: return 0f;
            }
        }

        static short[] ToPcm(float[] x)
        {
            float peak = 1e-6f;
            for (int i = 0; i < x.Length; i++) peak = Mathf.Max(peak, Mathf.Abs(x[i]));
            float gain = 0.8f / peak;
            var pcm = new short[x.Length];
            for (int i = 0; i < x.Length; i++) pcm[i] = (short)Mathf.RoundToInt(Mathf.Clamp(x[i] * gain, -1f, 1f) * short.MaxValue);
            return pcm;
        }

        static float[] Buffer(CombatSound kind, int rate) => new float[Mathf.Max(1, Mathf.RoundToInt(SecondsOf(kind) * rate))];
        static float Noise(System.Random random) => (float)(random.NextDouble() * 2.0 - 1.0);

        /// <summary>1극 저역통과 한 번 (a = 1 - exp(-2 pi fc / R))</summary>
        static void LowPass(float[] x, float cutoff, int rate)
        {
            float a = 1f - Mathf.Exp(-2f * Mathf.PI * cutoff / rate), y = 0f;
            for (int i = 0; i < x.Length; i++) { y += a * (x[i] - y); x[i] = y; }
        }

        /// <summary>루프용 저역통과: 같은 버퍼를 두 번 이어 통과시키고 두 번째 결과만 쓴다 (끝 상태가 시작 상태를 이어 주므로 이음매가 없다)</summary>
        static void LowPassLoop(float[] x, float cutoff, int rate)
        {
            float a = 1f - Mathf.Exp(-2f * Mathf.PI * cutoff / rate), y = 0f;
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < x.Length; i++) { y += a * (x[i] - y); if (pass == 1) x[i] = y; }
        }

        static void HighPass(float[] x, float cutoff, int rate)
        {
            var low = (float[])x.Clone();
            LowPass(low, cutoff, rate);
            for (int i = 0; i < x.Length; i++) x[i] -= low[i];
        }

        /// <summary>시간에 따라 바뀌는 차단 주파수의 저역통과 (fromHz 에서 toHz 로 선형 이동)</summary>
        static void SweptLowPass(float[] x, float fromHz, float toHz, int rate)
        {
            float y = 0f;
            for (int i = 0; i < x.Length; i++)
            {
                float fc = Mathf.Lerp(fromHz, toHz, (float)i / Mathf.Max(1, x.Length - 1));
                float a = 1f - Mathf.Exp(-2f * Mathf.PI * fc / rate);
                y += a * (x[i] - y); x[i] = y;
            }
        }

        static void FadeOut(float[] x, float seconds, int rate)
        {
            int n = Mathf.Min(x.Length, Mathf.RoundToInt(seconds * rate));
            for (int i = 0; i < n; i++) x[x.Length - 1 - i] *= (float)i / n;
        }

        /// <summary>
        /// 포탑 연사 (루프 1.0초): 초당 75번의 짧은 타격 - 타격마다 잡음 한 번 + 140Hz 감쇠 정현("부르르"), 바닥에 120 · 240Hz 정현과 낮은 잡음.
        /// 타격의 꼬리는 모듈로로 처음에 감겨 이음매가 없다.
        /// </summary>
        static float[] TurretBurst(int rate, System.Random random)
        {
            float[] x = Buffer(CombatSound.TurretBurst, rate);
            int n = x.Length, strikes = 75, window = Mathf.RoundToInt(.03f * rate);
            float period = (float)n / strikes;
            for (int k = 0; k < strikes; k++)
            {
                int start = Mathf.RoundToInt(k * period);
                float f = 140f * (1f + .04f * Noise(random));
                for (int i = 0; i < window; i++)
                {
                    float t = (float)i / rate;
                    x[(start + i) % n] += Noise(random) * .5f * Mathf.Exp(-t / .0012f) + Mathf.Sin(2f * Mathf.PI * f * t) * .6f * Mathf.Exp(-t / .006f);
                }
            }
            LowPassLoop(x, 6000f, rate);
            var rumble = new float[n];
            for (int i = 0; i < n; i++) rumble[i] = Noise(random);
            LowPassLoop(rumble, 300f, rate);
            for (int i = 0; i < n; i++)
            {
                float w = 2f * Mathf.PI * i / rate;
                x[i] += Mathf.Sin(w * 120f) * .18f + Mathf.Sin(w * 240f) * .09f + rumble[i] * .9f;
            }
            return x;
        }

        /// <summary>총알 명중 (0.10초): 1800 -> 1100Hz 로 내려가는 짧은 "탕" 정현 + 첫 3ms 의 잡음</summary>
        static float[] BulletHit(int rate, System.Random random)
        {
            float[] x = Buffer(CombatSound.BulletHit, rate);
            double phase = 0;
            for (int i = 0; i < x.Length; i++)
            {
                float t = (float)i / rate, p = (float)i / Mathf.Max(1, x.Length - 1);
                float f = Mathf.Lerp(1800f, 1100f, p);
                x[i] = Mathf.Sin((float)phase) * .7f * Mathf.Exp(-t / .018f) + Noise(random) * .5f * Mathf.Exp(-t / .003f);
                phase += 2.0 * Math.PI * f / rate;
            }
            LowPass(x, 8000f, rate);
            FadeOut(x, .005f, rate);
            return x;
        }

        /// <summary>레이저 빔 (루프 2.0초): 110 · 112.5(맥놀이 2.5Hz) · 220 · 330Hz 정현 + 7Hz 진폭 변조 + 낮은 잡음. 모두 2초 안에 정수 사이클.</summary>
        static float[] LaserBeam(int rate, System.Random random)
        {
            float[] x = Buffer(CombatSound.LaserBeam, rate);
            for (int i = 0; i < x.Length; i++)
            {
                float w = 2f * Mathf.PI * i / rate;
                float tone = Mathf.Sin(w * 110f) * .45f + Mathf.Sin(w * 112.5f) * .45f + Mathf.Sin(w * 220f) * .22f + Mathf.Sin(w * 330f) * .12f;
                x[i] = tone * (1f + .15f * Mathf.Sin(w * 7f)) * .5f;
            }
            var hiss = new float[x.Length];
            for (int i = 0; i < hiss.Length; i++) hiss[i] = Noise(random);
            LowPassLoop(hiss, 2000f, rate);
            for (int i = 0; i < x.Length; i++) x[i] += hiss[i] * .16f;
            return x;
        }

        /// <summary>레이저 명중 (0.25초): 높은 대역 잡음을 38Hz 로 끊어 "지지직" + 900Hz 꼬리</summary>
        static float[] LaserHit(int rate, System.Random random)
        {
            float[] x = Buffer(CombatSound.LaserHit, rate);
            for (int i = 0; i < x.Length; i++) x[i] = Noise(random);
            HighPass(x, 2500f, rate);
            for (int i = 0; i < x.Length; i++)
            {
                float t = (float)i / rate;
                x[i] = x[i] * .3f * (1f + Mathf.Sin(2f * Mathf.PI * 38f * t)) * Mathf.Exp(-t / .10f) + Mathf.Sin(2f * Mathf.PI * 900f * t) * Mathf.Exp(-t / .05f) * .15f;
            }
            FadeOut(x, .01f, rate);
            return x;
        }

        /// <summary>미사일 발사 (0.9초): 중심이 올라가는 대역 잡음("쉬이익") + 70Hz 점화음</summary>
        static float[] MissileLaunch(int rate, System.Random random)
        {
            float[] x = Buffer(CombatSound.MissileLaunch, rate);
            var wide = new float[x.Length];
            var narrow = new float[x.Length];
            for (int i = 0; i < x.Length; i++) { float v = Noise(random); wide[i] = v; narrow[i] = v; }
            SweptLowPass(wide, 600f, 3500f, rate);     // 대역 = 넓은 저역 - 좁은 저역 (두 차단이 함께 올라가 중심이 오른다)
            SweptLowPass(narrow, 150f, 600f, rate);
            for (int i = 0; i < x.Length; i++)
            {
                float t = (float)i / rate;
                float envelope = t < .04f ? t / .04f : Mathf.Exp(-(t - .04f) / .35f);
                x[i] = (wide[i] - narrow[i]) * envelope * 2.4f + Mathf.Sin(2f * Mathf.PI * 70f * t) * Mathf.Exp(-t / .08f) * .5f;
            }
            FadeOut(x, .02f, rate);
            return x;
        }

        /// <summary>미사일 비행 (루프 1.0초): 900Hz 저역 잡음 + 85 · 170Hz 정현 + 17Hz 진폭 변조 (정수 사이클)</summary>
        static float[] MissileFlight(int rate, System.Random random)
        {
            float[] x = Buffer(CombatSound.MissileFlight, rate);
            var hiss = new float[x.Length];
            for (int i = 0; i < hiss.Length; i++) hiss[i] = Noise(random);
            LowPassLoop(hiss, 900f, rate);
            for (int i = 0; i < x.Length; i++)
            {
                float w = 2f * Mathf.PI * i / rate;
                x[i] = (hiss[i] * 2.1f + Mathf.Sin(w * 85f) * .2f + Mathf.Sin(w * 170f) * .1f) * (1f + .2f * Mathf.Sin(w * 17f));
            }
            return x;
        }

        /// <summary>미사일 폭발 (1.2초): 3000 -> 200Hz 로 가라앉는 잡음("쾅") + 90 -> 40Hz 로 내려가는 저음</summary>
        static float[] MissileExplosion(int rate, System.Random random)
        {
            float[] x = Buffer(CombatSound.MissileExplosion, rate);
            for (int i = 0; i < x.Length; i++) x[i] = Noise(random);
            SweptLowPass(x, 3000f, 200f, rate);
            double phase = 0;
            for (int i = 0; i < x.Length; i++)
            {
                float t = (float)i / rate, p = (float)i / Mathf.Max(1, x.Length - 1);
                float f = Mathf.Lerp(90f, 40f, Mathf.Min(1f, p * 2f));
                x[i] = x[i] * Mathf.Exp(-t / .25f) * 2.7f + Mathf.Sin((float)phase) * Mathf.Exp(-t / .20f) * .7f;
                phase += 2.0 * Math.PI * f / rate;
            }
            FadeOut(x, .03f, rate);
            return x;
        }

        /// <summary>권총 발사 (0.18초): 8ms 의 높은 대역 잡음("탁") + 200 -> 90Hz 의 짧은 저음</summary>
        static float[] PistolShot(int rate, System.Random random)
        {
            float[] x = Buffer(CombatSound.PistolShot, rate);
            for (int i = 0; i < x.Length; i++) x[i] = Noise(random);
            HighPass(x, 1500f, rate);
            double phase = 0;
            for (int i = 0; i < x.Length; i++)
            {
                float t = (float)i / rate, p = (float)i / Mathf.Max(1, x.Length - 1);
                float f = Mathf.Lerp(200f, 90f, p);
                x[i] = x[i] * Mathf.Exp(-t / .008f) * .8f + Mathf.Sin((float)phase) * Mathf.Exp(-t / .04f) * .6f;
                phase += 2.0 * Math.PI * f / rate;
            }
            FadeOut(x, .01f, rate);
            return x;
        }

        /// <summary>적 사격 (0.14초): 1100 -> 350Hz 로 떨어지는 톱니파 "퓨" - 권총과 다른 전기 소리</summary>
        static float[] EnemyShot(int rate, System.Random random)
        {
            float[] x = Buffer(CombatSound.EnemyShot, rate);
            double phase = 0;
            for (int i = 0; i < x.Length; i++)
            {
                float t = (float)i / rate, p = (float)i / Mathf.Max(1, x.Length - 1);
                float f = Mathf.Lerp(1100f, 350f, p);
                float saw = (float)(phase / Math.PI) - 1f;   // -1..1
                x[i] = saw * Mathf.Exp(-t / .05f) * .6f + Noise(random) * Mathf.Exp(-t / .004f) * .2f;
                phase += 2.0 * Math.PI * f / rate;
                if (phase > 2.0 * Math.PI) phase -= 2.0 * Math.PI;
            }
            LowPass(x, 7000f, rate);
            FadeOut(x, .01f, rate);
            return x;
        }

        /// <summary>스쳐 가는 탄 (0.22초): 대역 잡음에 sin^2 포락 - "휙"</summary>
        static float[] BulletWhiz(int rate, System.Random random)
        {
            float[] x = Buffer(CombatSound.BulletWhiz, rate);
            var wide = new float[x.Length];
            var narrow = new float[x.Length];
            for (int i = 0; i < x.Length; i++) { float v = Noise(random); wide[i] = v; narrow[i] = v; }
            SweptLowPass(wide, 4500f, 1800f, rate);
            SweptLowPass(narrow, 2500f, 600f, rate);
            for (int i = 0; i < x.Length; i++)
            {
                float p = (float)i / Mathf.Max(1, x.Length - 1), s = Mathf.Sin(Mathf.PI * p);
                x[i] = (wide[i] - narrow[i]) * s * s * 1.8f;
            }
            return x;
        }
    }
}
