using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 9차 4단계: 코드로 합성한 전투 소리 파일 10개. 파일 형식 · 길이 · 결정성 · 소리의 모양(포락선 · 주파수) · 루프의 이음매 · 교체 보존을 값으로 확인하고,
    /// 빌드가 만든 실제 파일이 PrefabCatalog 에 이어져 있고 출시 빌드에 실리는지(씬에서 닿는지)와 임포트 설정(PCM · 미리 읽기)을 확인한다.
    /// 음질 자체는 사람이 듣고 판단한다 (보고서의 체크리스트).
    /// </summary>
    public sealed class Phase9CombatAudioAssetsTests
    {
        const int Rate = 22050;

        static IEnumerable<CombatSound> AllKinds => CombatAudioAssets.Synthesized;
        static IEnumerable<CombatSound> LoopKinds { get { foreach (CombatSound k in CombatAudioAssets.Synthesized) if (CombatAudioAssets.IsLoop(k)) yield return k; } }

        static short[] Samples(CombatSound kind) => CombatAudioAssets.Synthesize(kind, Rate);

        static double Energy(short[] s, int from, int to)
        {
            double sum = 0;
            for (int i = Math.Max(0, from); i < Math.Min(s.Length, to); i++) sum += (double)s[i] * s[i];
            return sum;
        }

        static double Rms(short[] s) => Math.Sqrt(Energy(s, 0, s.Length) / s.Length);

        /// <summary>Goertzel: 주파수 hz 한 성분의 진폭 제곱 (표본 수로 나눠 길이와 무관하게 비교)</summary>
        static double Power(short[] s, double hz)
        {
            double w = 2 * Math.PI * hz / Rate, coeff = 2 * Math.Cos(w), s1 = 0, s2 = 0;
            for (int i = 0; i < s.Length; i++) { double s0 = s[i] + coeff * s1 - s2; s2 = s1; s1 = s0; }
            return (s1 * s1 + s2 * s2 - coeff * s1 * s2) / ((double)s.Length * s.Length);
        }

        static int MaxStep(short[] s)
        {
            int max = 0;
            for (int i = 1; i < s.Length; i++) max = Math.Max(max, Math.Abs(s[i] - s[i - 1]));
            return max;
        }

        static int SeamStep(short[] s) => Math.Abs(s[0] - s[s.Length - 1]);

        // ── 목록 · 경로 ──────────────────────────────────────

        [Test]
        public void TenSoundsAreSynthesized_EachWithItsOwnWavPath_AndNukeBlastReusesTheExistingClip()
        {
            Assert.AreEqual(10, CombatAudioAssets.Synthesized.Length);
            CollectionAssert.AllItemsAreUnique(CombatAudioAssets.Synthesized);
            var paths = new HashSet<string>();
            foreach (CombatSound kind in AllKinds)
            {
                string path = CombatAudioAssets.PathOf(kind);
                Assert.IsNotNull(path, kind.ToString());
                StringAssert.StartsWith("Assets/Audio/", path); StringAssert.EndsWith(".wav", path);
                Assert.IsTrue(paths.Add(path), "경로가 겹치지 않는다: " + path);
                Assert.Greater(CombatAudioAssets.SecondsOf(kind), 0f);
            }
            Assert.IsNull(CombatAudioAssets.PathOf(CombatSound.NukeBlast), "핵 폭심은 기존 NukeExplosion 클립을 쓴다");
            Assert.AreEqual(0f, CombatAudioAssets.SecondsOf(CombatSound.NukeBlast));
            Assert.Throws<ArgumentException>(() => CombatAudioAssets.Synthesize(CombatSound.NukeBlast, Rate));
            CollectionAssert.AreEquivalent(new[] { CombatSound.TurretBurst, CombatSound.LaserBeam, CombatSound.MissileFlight }, new List<CombatSound>(LoopKinds), "루프는 연사 · 빔 · 비행 셋");
        }

        // ── 형식 · 길이 · 결정성 ─────────────────────────────

        [TestCaseSource(nameof(AllKinds))]
        public void EachSound_HasTheDeclaredLength_PeaksAtEightyPercent_IsNotSilent_AndNeverClips(CombatSound kind)
        {
            short[] s = Samples(kind);
            Assert.AreEqual(Mathf.RoundToInt(CombatAudioAssets.SecondsOf(kind) * Rate), s.Length, "길이");
            int peak = 0; foreach (short v in s) peak = Math.Max(peak, Math.Abs((int)v));
            Assert.AreEqual(Mathf.RoundToInt(.8f * short.MaxValue), peak, 2, "피크는 0.8 FS (헤드룸)");
            Assert.Greater(Rms(s), 600d, "무음이 아니다 (-35 dBFS 이상)");
        }

        [TestCaseSource(nameof(AllKinds))]
        public void EachSound_IsDeterministic_AndTheSampleRateChangesOnlyTheLength(CombatSound kind)
        {
            CollectionAssert.AreEqual(Samples(kind), Samples(kind), "같은 입력이면 같은 표본 (고정 시드)");
            short[] fast = CombatAudioAssets.Synthesize(kind, 44100);
            Assert.AreEqual(Mathf.RoundToInt(CombatAudioAssets.SecondsOf(kind) * 44100), fast.Length, "표본율이 바뀌어도 길이(초)는 같다");
        }

        [Test]
        public void TheTenSounds_AreAllDifferentFromEachOther()
        {
            var seen = new Dictionary<long, CombatSound>();
            foreach (CombatSound kind in AllKinds)
            {
                short[] s = Samples(kind);
                long hash = 17; for (int i = 0; i < s.Length; i++) hash = hash * 31 + s[i];
                Assert.IsFalse(seen.ContainsKey(hash), kind + " 가 " + (seen.ContainsKey(hash) ? seen[hash].ToString() : "") + " 와 같다");
                seen[hash] = kind;
            }
        }

        // ── 소리의 모양 ─────────────────────────────────────

        [TestCaseSource(nameof(LoopKinds))]
        public void LoopSounds_AreSteady_NotOneShots(CombatSound kind)
        {
            short[] s = Samples(kind);
            double mean = Energy(s, 0, s.Length) / 10d;
            for (int slice = 0; slice < 10; slice++)
            {
                double e = Energy(s, slice * s.Length / 10, (slice + 1) * s.Length / 10);
                Assert.That(e, Is.InRange(mean * .5, mean * 1.6), kind + " 열 조각 중 " + slice + " 번째의 에너지가 고르다 (연속음)");
            }
        }

        [TestCaseSource(nameof(LoopKinds))]
        public void LoopSounds_JoinSeamlessly_WhereAnOrdinaryCutWouldClick(CombatSound kind)
        {
            short[] s = Samples(kind);
            int seam = SeamStep(s), internalMax = MaxStep(s);
            Assert.LessOrEqual(seam, internalMax, kind + ": 끝에서 처음으로 이어지는 도약(" + seam + ")이 안쪽 어느 도약(" + internalMax + ")보다도 크지 않다");
            // 음성 대조: 같은 소리를 박자에 맞지 않는 곳(137 표본 모자라게)에서 자르면 이음매가 안쪽 최대 도약보다 커진다 - 이 검사가 실제로 깨질 수 있다는 증거
            if (kind == CombatSound.LaserBeam)
            {
                var cut = new short[s.Length - 137]; Array.Copy(s, cut, cut.Length);
                Assert.Greater(SeamStep(cut), MaxStep(cut), "잘못 자른 루프는 이 검사에 걸린다 (음성 대조)");
            }
        }

        [TestCaseSource(nameof(LoopKinds))]
        public void LoopSounds_StartAndEndAtTheSameLevel_SoLoopingAddsNoDcStep(CombatSound kind)
        {
            short[] s = Samples(kind);
            double mean = 0; foreach (short v in s) mean += v; mean /= s.Length;
            Assert.Less(Math.Abs(mean), Rms(s) * .1, kind + " 평균(직류) 성분이 작다: " + mean);
        }

        [Test]
        public void ShortSounds_FadeToSilenceAtTheEnd_SoTheyDoNotClick()
        {
            foreach (CombatSound kind in AllKinds)
            {
                if (CombatAudioAssets.IsLoop(kind)) continue;
                short[] s = Samples(kind);
                Assert.Less(Math.Abs((int)s[s.Length - 1]), short.MaxValue * .02, kind + " 의 마지막 표본이 거의 0");
            }
        }

        [Test]
        public void TheShortSounds_HaveTheEnvelopeTheyAreDescribedWith()
        {
            // 명중 · 폭발 · 발사: 앞에 에너지가 몰렸다가 사라진다
            foreach (CombatSound kind in new[] { CombatSound.BulletHit, CombatSound.LaserHit, CombatSound.MissileExplosion, CombatSound.PistolShot, CombatSound.EnemyShot })
            {
                short[] s = Samples(kind);
                double first = Energy(s, 0, s.Length / 4), last = Energy(s, s.Length * 3 / 4, s.Length);
                Assert.Greater(first, last * 10, kind + ": 처음 1/4 의 에너지가 마지막 1/4 의 10배 이상");
            }
            // 미사일 발사: 점화 직후 가장 크고 뒤로 갈수록 줄어든다 (앞 절반 > 뒤 절반)
            short[] launch = Samples(CombatSound.MissileLaunch);
            Assert.Greater(Energy(launch, 0, launch.Length / 2), Energy(launch, launch.Length / 2, launch.Length) * 2);
            // 스쳐 가는 탄: 가운데가 가장 크다 (휙)
            short[] whiz = Samples(CombatSound.BulletWhiz);
            double middle = Energy(whiz, whiz.Length / 4, whiz.Length * 3 / 4), total = Energy(whiz, 0, whiz.Length);
            Assert.Greater(middle / total, .7, "가운데 절반이 에너지의 70% 이상");
        }

        [Test]
        public void TheTonalLoops_ConcentrateEnergyAtTheirDesignedFrequencies()
        {
            short[] beam = Samples(CombatSound.LaserBeam);
            double off = Power(beam, 777);
            Assert.Greater(Power(beam, 110), off * 50, "레이저 빔: 110Hz");
            Assert.Greater(Power(beam, 220), off * 20, "레이저 빔: 220Hz");
            Assert.Greater(Power(beam, 330), off * 8, "레이저 빔: 330Hz");
            short[] flight = Samples(CombatSound.MissileFlight);
            double flightOff = Power(flight, 131);
            Assert.Greater(Power(flight, 85), flightOff * 8, "미사일 비행: 85Hz");
            Assert.Greater(Power(flight, 170), flightOff * 3, "미사일 비행: 170Hz");
            short[] burst = Samples(CombatSound.TurretBurst);
            Assert.Greater(Power(burst, 120), Power(burst, 96) * 3, "포탑 연사: 바닥의 120Hz");
        }

        // ── 파일 쓰기 · 교체 보존 ────────────────────────────

        [TestCaseSource(nameof(AllKinds))]
        public void WriteIfMissing_WritesAnExactMonoPcm16Wav_AndNeverOverwritesAReplacement(CombatSound kind)
        {
            string path = Path.Combine(Path.GetTempPath(), "p9_" + Guid.NewGuid().ToString("N") + ".wav");
            try
            {
                var config = new CombatAudioConfig();
                Assert.IsTrue(CombatAudioAssets.WriteIfMissing(path, config, kind), "파일이 없으면 쓴다");
                byte[] wav = File.ReadAllBytes(path);
                short[] expected = Samples(kind);
                Assert.AreEqual(44 + expected.Length * 2, wav.Length);
                Assert.AreEqual("RIFF", Encoding.ASCII.GetString(wav, 0, 4)); Assert.AreEqual(wav.Length - 8, BitConverter.ToInt32(wav, 4));
                Assert.AreEqual("WAVE", Encoding.ASCII.GetString(wav, 8, 4)); Assert.AreEqual("fmt ", Encoding.ASCII.GetString(wav, 12, 4));
                Assert.AreEqual(16, BitConverter.ToInt32(wav, 16)); Assert.AreEqual(1, BitConverter.ToInt16(wav, 20), "PCM");
                Assert.AreEqual(1, BitConverter.ToInt16(wav, 22), "모노"); Assert.AreEqual(config.sampleRate, BitConverter.ToInt32(wav, 24));
                Assert.AreEqual(config.sampleRate * 2, BitConverter.ToInt32(wav, 28)); Assert.AreEqual(2, BitConverter.ToInt16(wav, 32));
                Assert.AreEqual(16, BitConverter.ToInt16(wav, 34)); Assert.AreEqual("data", Encoding.ASCII.GetString(wav, 36, 4));
                Assert.AreEqual(expected.Length * 2, BitConverter.ToInt32(wav, 40));
                for (int i = 0; i < expected.Length; i += 37) Assert.AreEqual(expected[i], BitConverter.ToInt16(wav, 44 + 2 * i), "표본 " + i);

                byte[] before = File.ReadAllBytes(path);
                Assert.IsFalse(CombatAudioAssets.WriteIfMissing(path, config, kind), "있으면 쓰지 않는다");
                CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
                byte[] replacement = { 17, 3, 9, 41 };
                File.WriteAllBytes(path, replacement);
                Assert.IsFalse(CombatAudioAssets.WriteIfMissing(path, config, kind));
                CollectionAssert.AreEqual(replacement, File.ReadAllBytes(path), "사용자가 바꾼 파일은 그대로 남는다");
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        }

        [Test]
        public void TheRealProjectFiles_AreNeverRewrittenByTheBuildStep()
        {
            foreach (CombatSound kind in AllKinds)
            {
                string path = CombatAudioAssets.PathOf(kind);
                Assert.IsTrue(File.Exists(path), path + " 가 빌드로 만들어져 있다");
                byte[] before = File.ReadAllBytes(path);
                Assert.IsFalse(CombatAudioAssets.WriteIfMissing(path, new CombatAudioConfig(), kind));
                CollectionAssert.AreEqual(before, File.ReadAllBytes(path), path);
            }
        }

        [Test]
        public void ASampleRateOutsideTheSupportedRange_IsClampedWhenWriting()
        {
            string path = Path.Combine(Path.GetTempPath(), "p9_" + Guid.NewGuid().ToString("N") + ".wav");
            try
            {
                CombatAudioAssets.WriteIfMissing(path, new CombatAudioConfig { sampleRate = 100 }, CombatSound.PistolShot);
                Assert.AreEqual(8000, BitConverter.ToInt32(File.ReadAllBytes(path), 24), "너무 낮은 표본율은 8000 으로");
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        }

        // ── 빌드 결과 (카탈로그 · 씬 · 임포트) ────────────────

        static AudioClip CatalogClip(PrefabCatalog c, CombatSound kind)
        {
            switch (kind)
            {
                case CombatSound.TurretBurst: return c.turretBurstLoop;
                case CombatSound.BulletHit: return c.bulletHit;
                case CombatSound.LaserBeam: return c.laserBeamLoop;
                case CombatSound.LaserHit: return c.laserHit;
                case CombatSound.MissileLaunch: return c.missileLaunch;
                case CombatSound.MissileFlight: return c.missileFlightLoop;
                case CombatSound.MissileExplosion: return c.missileExplosion;
                case CombatSound.PistolShot: return c.pistolShot;
                case CombatSound.EnemyShot: return c.enemyShot;
                case CombatSound.BulletWhiz: return c.bulletWhiz;
                default: return c.nukeExplosion;
            }
        }

        [Test]
        public void EveryClip_IsInThePrefabCatalogAtItsPath_AndReachableFromTheGameScene_SoTheReleaseBuildCarriesIt()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<PrefabCatalog>("Assets/Settings/PrefabCatalog.asset");
            Assert.IsNotNull(catalog);
            string[] dependencies = AssetDatabase.GetDependencies("Assets/Scenes/Game.unity", true);
            foreach (CombatSound kind in AllKinds)
            {
                AudioClip clip = CatalogClip(catalog, kind);
                Assert.IsNotNull(clip, kind + " 슬롯이 비어 있다");
                Assert.AreEqual(CombatAudioAssets.PathOf(kind), AssetDatabase.GetAssetPath(clip), kind.ToString());
                CollectionAssert.Contains(dependencies, CombatAudioAssets.PathOf(kind), kind + " 가 출시 빌드에 실린다");
            }
            Assert.IsNotNull(catalog.nukeExplosion, "핵 폭심 소리는 기존 클립");
            CollectionAssert.Contains(dependencies, AssetDatabase.GetAssetPath(catalog.nukeExplosion));
        }

        /// <summary>합성한 파일 그대로인 종류 (소리-1단계에서 사용자가 고른 외부 소리로 바꾼 자리는 제외: 그 파일은 <see cref="SoundImportPolicy"/> 를 따르고 SoundSlotFilesTests 가 확인한다)</summary>
        static IEnumerable<CombatSound> SynthesizedFileKinds { get { foreach (CombatSound k in AllKinds) if (System.Array.IndexOf(SoundImportPolicy.ChosenFiles, CombatAudioAssets.PathOf(k)) < 0) yield return k; } }

        [TestCaseSource(nameof(SynthesizedFileKinds))]
        public void TheBuiltFiles_AreImportedAsUncompressedPcm_DecompressedOnLoad_AndPreloaded(CombatSound kind)
        {
            string path = CombatAudioAssets.PathOf(kind);
            var importer = AssetImporter.GetAtPath(path) as AudioImporter;
            Assert.IsNotNull(importer, path);
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            Assert.AreEqual(AudioCompressionFormat.PCM, settings.compressionFormat, "루프 이음매 · 짧은 소리의 즉시 재생을 위해 무압축");
            Assert.AreEqual(AudioClipLoadType.DecompressOnLoad, settings.loadType);
            Assert.IsTrue(settings.preloadAudioData, "첫 재생 때 동기 로드가 걸리지 않게 미리 읽는다");
            Assert.IsFalse(importer.loadInBackground);
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            Assert.IsNotNull(clip); Assert.Greater(clip.length, 0f);
        }
    }
}
