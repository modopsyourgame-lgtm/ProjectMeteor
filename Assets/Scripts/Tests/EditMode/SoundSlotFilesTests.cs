using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEditor;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 소리-1단계: 사용자가 고른 외부 효과음(C:\Unity\SoundPick -> 가공본)이 소리 자리에 이어져 있는지 파일 · 길이 범위 · 클리핑 없음 · 반복음 이음매 · 임포트 정책 · 카탈로그 연결 · 설정 칸으로 확인한다.
    /// 어떻게 들리는지(크기 균형 · 이음매의 박자 · 겹침)는 사람이 듣고 판단한다 (Docs/AudioReport.md 의 체크리스트).
    /// </summary>
    public sealed class SoundSlotFilesTests
    {
        public sealed class Slot
        {
            public string Name, Path; public float MinSeconds, MaxSeconds; public bool Loop; public Func<PrefabCatalog, AudioClip> Clip;
            public override string ToString() => Name;
        }

        /// <summary>소리 자리 표: 파일 경로 · 허용 길이(초) · 반복 여부 · 카탈로그 슬롯. 새 자리가 늘면 여기에 한 줄 더한다.</summary>
        public static readonly Slot[] Slots =
        {
            new Slot { Name = "LaserBeamLoop", Path = "Assets/Audio/LaserBeamLoop.wav", MinSeconds = 10f, MaxSeconds = 12f, Loop = true, Clip = c => c.laserBeamLoop },
            new Slot { Name = "LaserHit", Path = "Assets/Audio/LaserHit.wav", MinSeconds = 3f, MaxSeconds = 4f, Clip = c => c.laserHit },
            new Slot { Name = "LaserHitB", Path = "Assets/Audio/LaserHitB.wav", MinSeconds = .4f, MaxSeconds = .8f, Clip = c => c.laserHitB },
            new Slot { Name = "MissileFlightLoop", Path = "Assets/Audio/MissileFlightLoop.wav", MinSeconds = 10f, MaxSeconds = 12f, Loop = true, Clip = c => c.missileFlightLoop },
            new Slot { Name = "BulletWhiz", Path = "Assets/Audio/BulletWhiz.wav", MinSeconds = .8f, MaxSeconds = 1.3f, Clip = c => c.bulletWhiz },
            new Slot { Name = "NukeExplosion", Path = "Assets/Audio/NukeExplosion.wav", MinSeconds = 6.5f, MaxSeconds = 8f, Clip = c => c.nukeExplosion },
            new Slot { Name = "NukeBlastLayer", Path = "Assets/Audio/NukeBlastLayer.wav", MinSeconds = 3f, MaxSeconds = 4f, Clip = c => c.nukeBlastLayer },
            new Slot { Name = "NukeSiren", Path = "Assets/Audio/NukeSiren.wav", MinSeconds = 7f, MaxSeconds = 8.5f, Loop = true, Clip = c => c.nukeSiren },
            new Slot { Name = "PistolKill", Path = "Assets/Audio/PistolKill.wav", MinSeconds = 1.3f, MaxSeconds = 1.8f, Clip = c => c.pistolKill },
            new Slot { Name = "LaserFireStart", Path = "Assets/Audio/LaserFireStart.wav", MinSeconds = 3.5f, MaxSeconds = 4.5f, Clip = c => c.laserFireStart },
            // 소리-2단계: 새 사건의 소리
            new Slot { Name = "PlayerHurt", Path = "Assets/Audio/PlayerHurt.wav", MinSeconds = .2f, MaxSeconds = .5f, Clip = c => c.playerHurt },
            new Slot { Name = "ShieldHit", Path = "Assets/Audio/ShieldHit.wav", MinSeconds = 3f, MaxSeconds = 4f, Clip = c => c.shieldHit },
            new Slot { Name = "MeteorShotDown", Path = "Assets/Audio/MeteorShotDown.wav", MinSeconds = 3f, MaxSeconds = 4f, Clip = c => c.meteorShotDown },
            new Slot { Name = "Demolish", Path = "Assets/Audio/Demolish.wav", MinSeconds = 2f, MaxSeconds = 3f, Clip = c => c.demolish },
            new Slot { Name = "UiDeny", Path = "Assets/Audio/UiDeny.wav", MinSeconds = .4f, MaxSeconds = .8f, Clip = c => c.uiDeny },
            new Slot { Name = "Pickup", Path = "Assets/Audio/Pickup.wav", MinSeconds = .2f, MaxSeconds = .4f, Clip = c => c.pickup },
            new Slot { Name = "MeteorWarning", Path = "Assets/Audio/MeteorWarning.wav", MinSeconds = 5.5f, MaxSeconds = 6.5f, Clip = c => c.meteorWarning },
            new Slot { Name = "ExtractorHumLoop", Path = "Assets/Audio/ExtractorHumLoop.wav", MinSeconds = 10f, MaxSeconds = 12f, Loop = true, Clip = c => c.extractorHumLoop },
        };

        static IEnumerable<Slot> AllSlots => Slots;
        static IEnumerable<Slot> LoopSlots { get { foreach (Slot s in Slots) if (s.Loop) yield return s; } }

        const float PeakLimit = .9f;    // 가공본의 최대치는 -1 dBFS(0.891) 이하
        const int FullScale = short.MaxValue;

        static short[] Samples(Slot slot) => WavInfo.ReadSamples16(slot.Path);

        /// <summary>끝 표본에서 처음 표본으로 이어지는 도약이 안쪽 표본 사이 도약의 99.9% 분위값의 몇 배인가 (1 이하면 이음매가 안쪽 어느 곳만큼도 튀지 않는다)</summary>
        public static double SeamJumpOverReference(short[] s)
        {
            var steps = new int[s.Length - 1];
            for (int i = 1; i < s.Length; i++) steps[i - 1] = Math.Abs(s[i] - s[i - 1]);
            Array.Sort(steps);
            double reference = Math.Max(1, steps[(int)((steps.Length - 1) * .999)]);
            return Math.Abs(s[0] - s[s.Length - 1]) / reference;
        }

        // ── 파일 ─────────────────────────────────────────

        [TestCaseSource(nameof(AllSlots))]
        public void EachSlotFile_Exists_IsMono44100Pcm16_AndHasTheExpectedLength(Slot slot)
        {
            Assert.IsTrue(File.Exists(slot.Path), slot.Path + " 가 프로젝트 소리 폴더에 있다");
            WavInfo info = WavInfo.Read(slot.Path);
            Assert.AreEqual(1, info.Channels, "모노"); Assert.AreEqual(44100, info.SampleRate, "44.1kHz"); Assert.AreEqual(16, info.Bits, "16비트");
            Assert.That(info.Seconds, Is.InRange(slot.MinSeconds, slot.MaxSeconds), slot.Name + " 길이(초)");
        }

        [TestCaseSource(nameof(AllSlots))]
        public void EachSlotFile_NeverClips_HasHeadroom_AndIsNotSilent(Slot slot)
        {
            short[] s = Samples(slot);
            int peak = 0, atFullScale = 0; double energy = 0;
            foreach (short v in s)
            {
                int a = Math.Abs((int)v); peak = Math.Max(peak, a);
                if (a >= FullScale) atFullScale++;
                energy += (double)v * v;
            }
            Assert.AreEqual(0, atFullScale, "한계에 닿은 표본(클리핑) 없음");
            Assert.LessOrEqual(peak, PeakLimit * 32768f, slot.Name + " 최대치가 -0.9 dBFS 이하 (" + peak + ")");
            double rmsDb = 20.0 * Math.Log10(Math.Sqrt(energy / s.Length) / 32768.0);
            Assert.Greater(rmsDb, -40.0, slot.Name + " 무음이 아니다 (평균 " + rmsDb.ToString("F1") + " dBFS)");
        }

        [TestCaseSource(nameof(LoopSlots))]
        public void ALoopFile_JoinsAtItsSeam_NoLargerThanItsOwnInternalSteps(Slot slot)
        {
            short[] s = Samples(slot);
            double ratio = SeamJumpOverReference(s);
            Assert.LessOrEqual(ratio, 1.0, slot.Name + ": 끝에서 처음으로 이어지는 도약이 안쪽 도약의 99.9% 분위값 이하 (" + ratio.ToString("F3") + "배)");
        }

        [Test]
        public void TheSeamCheck_CatchesARealClick_NegativeControl()
        {
            // 음성 대조: 정현파를 사이클 중간에서 잘라 이으면 이음매가 튀는 것으로 잡힌다 (검사가 실제로 깨질 수 있다는 증거)
            var s = new short[44100];
            for (int i = 0; i < s.Length; i++) s[i] = (short)(Math.Sin(2 * Math.PI * 440 * i / 44100.0) * 20000);
            Assert.Less(SeamJumpOverReference(s), 1.0, "440Hz x 1초 = 정수 사이클이라 이음매가 없다");
            var cut = new short[s.Length - 37]; Array.Copy(s, cut, cut.Length);
            Assert.Greater(SeamJumpOverReference(cut), 1.0, "중간에서 자르면 걸린다");
        }

        // ── 카탈로그 · 씬 ─────────────────────────────────

        [TestCaseSource(nameof(AllSlots))]
        public void EachSlot_IsConnectedInThePrefabCatalogToItsFile_AndReachableFromTheGameScene(Slot slot)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<PrefabCatalog>("Assets/Settings/PrefabCatalog.asset");
            Assert.IsNotNull(catalog);
            AudioClip clip = slot.Clip(catalog);
            Assert.IsNotNull(clip, slot.Name + " 슬롯이 비어 있다");
            Assert.AreEqual(slot.Path, AssetDatabase.GetAssetPath(clip));
            CollectionAssert.Contains(AssetDatabase.GetDependencies("Assets/Scenes/Game.unity", true), slot.Path, slot.Name + " 가 출시 빌드에 실린다");
            Assert.AreEqual(WavInfo.Read(slot.Path).Seconds, clip.length, .01f, "가져온 클립의 길이 = 파일 길이");
        }

        // ── 임포트 정책 ──────────────────────────────────

        [TestCaseSource(nameof(AllSlots))]
        public void EachSlotFile_FollowsTheImportPolicy_MonoForced_ShortDecompressed_LongCompressed_NotNormalized(Slot slot)
        {
            var importer = AssetImporter.GetAtPath(slot.Path) as AudioImporter;
            Assert.IsNotNull(importer, slot.Path);
            Assert.AreEqual(SoundImportPolicy.Marker, importer.userData, "정책을 한 번 적용했다 (표시)");
            Assert.IsTrue(importer.forceToMono, "위치가 있는 소리는 모노 강제");
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            bool isLong = SoundImportPolicy.IsLong(WavInfo.Read(slot.Path).Seconds);
            Assert.AreEqual(isLong ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad, settings.loadType, isLong ? "긴 소리는 압축 상태로 로드" : "짧은 소리는 메모리에 풀어서 로드");
            Assert.AreEqual(isLong ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.PCM, settings.compressionFormat);
            Assert.IsTrue(settings.preloadAudioData, "첫 재생 때 동기 로드가 걸리지 않게 미리 읽는다"); Assert.IsFalse(importer.loadInBackground);
            Assert.AreEqual(AudioSampleRateSetting.PreserveSampleRate, settings.sampleRateSetting);
            StringAssert.Contains("  normalize: 0", File.ReadAllText(AssetDatabase.GetTextMetaFilePathFromAssetPath(slot.Path)), "정규화 끔: 가공 단계에서 맞춘 음량 균형을 임포트가 최대치로 키우지 않는다");
        }

        [Test]
        public void TheImportedShortClips_KeepTheirProcessedLoudness_NotNormalizedToFullScale()
        {
            // 풀어서 로드하는(짧은) 클립만 에디터에서 표본을 읽을 수 있다. 압축 상태로 읽는 긴 소리는 표본을 읽을 수 없어 위 임포트 정책 시험의 'normalize: 0' 으로 확인한다.
            int checkedClips = 0;
            foreach (Slot slot in Slots)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(slot.Path);
                Assert.IsNotNull(clip, slot.Path);
                if (SoundImportPolicy.IsLong(WavInfo.Read(slot.Path).Seconds)) continue;
                checkedClips++;
                clip.LoadAudioData();
                var data = new float[Mathf.Min(clip.samples, 44100 * 2) * clip.channels];
                Assert.IsTrue(clip.GetData(data, 0), slot.Name + " 표본을 읽을 수 있다");
                float decoded = 0f; foreach (float v in data) decoded = Mathf.Max(decoded, Mathf.Abs(v));
                short[] file = Samples(slot);
                int n = Mathf.Min(file.Length, data.Length); float expected = 0f;
                for (int i = 0; i < n; i++) expected = Mathf.Max(expected, Mathf.Abs(file[i] / 32768f));
                Assert.AreEqual(expected, decoded, .08f, slot.Name + ": 처음 2초의 최대 진폭이 파일과 같다 (정규화되면 1.0 근처로 커진다)");
            }
            Assert.GreaterOrEqual(checkedClips, 3, "짧은 소리 자리 셋 이상을 실제로 확인했다");
        }

        [Test]
        public void ApplyingThePolicyTwice_ChangesNothingTheSecondTime()
        {
            Assert.AreEqual(0, SoundImportPolicy.ApplyAll(), "이미 적용한 파일에는 다시 적용하지 않는다 (사용자가 바꾼 임포트 선택을 보존)");
            Assert.IsFalse(SoundImportPolicy.Apply("Assets/Audio/DoesNotExist.wav"), "없는 파일은 건너뛴다");
        }

        [Test]
        public void ThePolicyList_CoversEverySlotFile_AndOnlyThose()
        {
            var listed = new HashSet<string>(SoundImportPolicy.ChosenFiles);
            var slots = new HashSet<string>(); foreach (Slot s in Slots) slots.Add(s.Path);
            Assert.IsTrue(listed.SetEquals(slots), "정책 목록 = 소리 자리 표");
        }

        // ── 설정 칸 (마이그레이션 48) ─────────────────────

        [Test]
        public void TheTwoNewSounds_HaveDefaults_AndMigration48FillsOnlyTheMissingRows_KeepingTheUsersValues()
        {
            var fresh = new CombatAudioConfig();
            Assert.AreEqual(Enum.GetValues(typeof(CombatSound)).Length, CombatAudioConfig.SoundCount, "칸 수 = 소리 종류 수 (소리-2단계에서 21)");
            CombatSoundConfig layer = fresh.Get(CombatSound.NukeBlastLayer), start = fresh.Get(CombatSound.LaserFireStart);
            Assert.AreEqual(1f, layer.volume); Assert.AreEqual(300f, layer.minDistance); Assert.AreEqual(3200f, layer.maxDistance); Assert.AreEqual(2, layer.maxVoices);
            Assert.AreEqual(.35f, start.volume); Assert.AreEqual(2, start.maxVoices); Assert.AreEqual(.3f, start.minIntervalSeconds); Assert.AreEqual(.03f, start.pitchJitter, 1e-6f);

            GameConfig c = GameConfig.CreateDefault();
            try
            {
                c.schemaVersion = 47;
                var old = new CombatSoundConfig[11];
                CombatSoundConfig[] defaults = CombatAudioConfig.CreateDefaultSounds();
                for (int i = 0; i < 11; i++) old[i] = defaults[i];
                old[(int)CombatSound.BulletHit] = new CombatSoundConfig("사용자 값", .12f, 3f, 99f, 7, .2f);
                c.combatAudio.sounds = old;
                GameConfigMigrations.Apply(c);
                Assert.AreEqual(GameConfigMigrations.LatestVersion, c.schemaVersion);
                Assert.GreaterOrEqual(c.schemaVersion, 48);
                Assert.AreEqual(CombatAudioConfig.SoundCount, c.combatAudio.sounds.Length);
                Assert.AreEqual(.12f, c.combatAudio.Get(CombatSound.BulletHit).volume, "사용자가 고친 칸은 그대로");
                Assert.AreEqual(7, c.combatAudio.Get(CombatSound.BulletHit).maxVoices);
                Assert.AreEqual("핵 폭심 낮은 울림 층", c.combatAudio.Get(CombatSound.NukeBlastLayer).label, "모자란 칸은 코드 기본값");
                Assert.AreEqual("레이저 발사 시작", c.combatAudio.Get(CombatSound.LaserFireStart).label);
                string before = JsonUtility.ToJson(c.combatAudio);
                Assert.AreEqual(0, GameConfigMigrations.Apply(c)); Assert.AreEqual(before, JsonUtility.ToJson(c.combatAudio), "두 번째 적용은 아무것도 바꾸지 않는다");
            }
            finally { UnityEngine.Object.DestroyImmediate(c); }
        }
        [Test]
        public void Migration49_FillsTheEightNewSounds_RaisesTheOldDefaultLoopPoolOnly_AndKeepsTheUsersValues()
        {
            GameConfig c = GameConfig.CreateDefault();
            try
            {
                CombatSoundConfig[] defaults = CombatAudioConfig.CreateDefaultSounds();
                var old = new CombatSoundConfig[13];
                for (int i = 0; i < 13; i++) old[i] = defaults[i];
                old[(int)CombatSound.LaserHit] = new CombatSoundConfig("사용자 값", .11f, 3f, 77f, 5, .5f);
                c.schemaVersion = 48; c.combatAudio.sounds = old; c.combatAudio.loopVoices = 10;   // 48 까지 적용된 옛 기본 설정
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 48, GameConfigMigrations.Apply(c));
                Assert.AreEqual(GameConfigMigrations.LatestVersion, c.schemaVersion);
                Assert.AreEqual(CombatAudioConfig.SoundCount, c.combatAudio.sounds.Length); Assert.AreEqual(21, c.combatAudio.sounds.Length);
                Assert.AreEqual(12, c.combatAudio.loopVoices, "옛 기본값 10 은 추출기 가동 루프 둘 몫으로 12");
                Assert.AreEqual(.11f, c.combatAudio.Get(CombatSound.LaserHit).volume, "사용자가 고친 칸은 그대로"); Assert.AreEqual(5, c.combatAudio.Get(CombatSound.LaserHit).maxVoices);
                for (int i = 13; i <= 20; i++) Assert.AreEqual(defaults[i].label, c.combatAudio.Get((CombatSound)i).label, "새 칸은 코드 기본값: " + (CombatSound)i);
                Assert.AreEqual(2, c.combatAudio.Get(CombatSound.ExtractorHum).maxVoices); Assert.AreEqual(2, c.combatAudio.Get(CombatSound.UiDeny).maxVoices);
                Assert.AreEqual(0, GameConfigMigrations.Apply(c), "두 번째 적용은 아무것도 바꾸지 않는다");

                // 사용자가 루프 보이스 수를 따로 정했다면 그대로 둔다
                c.schemaVersion = 48; c.combatAudio.loopVoices = 7;
                GameConfigMigrations.Apply(c);
                Assert.AreEqual(7, c.combatAudio.loopVoices, "10 이 아닌 값은 사용자가 정한 값");
            }
            finally { UnityEngine.Object.DestroyImmediate(c); }
        }

        [Test]
        public void EveryNewSound_HasTheRightKindOfConfig_TwoDimensionalOnesAreMarked_AndLoopsFitThePool()
        {
            var c = new CombatAudioConfig();
            foreach (CombatSound kind in new[] { CombatSound.PlayerHurt, CombatSound.UiDeny, CombatSound.Pickup, CombatSound.MeteorWarning })
                StringAssert.Contains("2D", c.Get(kind).label, kind + " 의 이름에 2D 표시");
            for (int i = 13; i <= 20; i++)
            {
                CombatSoundConfig s = c.Get((CombatSound)i);
                Assert.GreaterOrEqual(s.maxVoices, 1); Assert.LessOrEqual(s.maxVoices, 3, (CombatSound)i + ": 같은 소리 동시 상한이 있다");
                if ((CombatSound)i != CombatSound.ExtractorHum) Assert.Greater(s.minIntervalSeconds, 0f, (CombatSound)i + ": 짧은 시간의 반복을 막는 최소 간격이 있다");
            }
            Assert.GreaterOrEqual(c.loopVoices, c.Get(CombatSound.TurretBurst).maxVoices + c.Get(CombatSound.LaserBeam).maxVoices + c.Get(CombatSound.MissileFlight).maxVoices + c.Get(CombatSound.ExtractorHum).maxVoices);
        }
    }
}
