using System;
using System.Collections.Generic;
using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>9차 4단계: 전투 소리 설정(GameConfig.combatAudio)의 기본값 · 빈칸 채우기 · 마이그레이션 42 · 효과음 음량 설정의 저장.</summary>
    public sealed class Phase9CombatAudioConfigTests
    {
        [Test]
        public void TheDefaults_AreConsistent_OneEntryPerSound_WithSensibleRanges()
        {
            var c = new CombatAudioConfig();
            Assert.AreEqual(Enum.GetValues(typeof(CombatSound)).Length, CombatAudioConfig.SoundCount, "칸 수 = 소리 종류 수");
            Assert.AreEqual(CombatAudioConfig.SoundCount, c.sounds.Length);
            var labels = new HashSet<string>();
            for (int i = 0; i < c.sounds.Length; i++)
            {
                CombatSoundConfig s = c.sounds[i];
                Assert.IsNotNull(s, "칸 " + i); Assert.IsFalse(string.IsNullOrEmpty(s.label)); Assert.IsTrue(labels.Add(s.label), "이름이 겹치지 않는다: " + s.label);
                Assert.That(s.volume, Is.GreaterThan(0f).And.LessThanOrEqualTo(1f), s.label);
                Assert.GreaterOrEqual(s.minDistance, .1f, s.label); Assert.Greater(s.maxDistance, s.minDistance, s.label + ": 버림 반경이 최대 음량 반경보다 크다");
                Assert.GreaterOrEqual(s.maxVoices, 1, s.label); Assert.GreaterOrEqual(s.minIntervalSeconds, 0f, s.label);
                Assert.That(s.pitchJitter, Is.InRange(0f, .2f), s.label);
                Assert.AreSame(s, c.Get((CombatSound)i), "Get 은 같은 칸을 돌려준다");
            }
            Assert.GreaterOrEqual(c.oneShotVoices, 1);
            Assert.GreaterOrEqual(c.oneShotVoices + c.loopVoices, 1);
            Assert.LessOrEqual(c.oneShotVoices + c.loopVoices, 28, "Unity 실제 보이스 한도 32 안에서 기존 소리(사이렌 · 권총 · 핵)의 몫을 남긴다");
            Assert.GreaterOrEqual(c.loopVoices, c.sounds[(int)CombatSound.TurretBurst].maxVoices + c.sounds[(int)CombatSound.LaserBeam].maxVoices + c.sounds[(int)CombatSound.MissileFlight].maxVoices
                + c.sounds[(int)CombatSound.ExtractorHum].maxVoices,
                "루프 풀이 네 루프의 상한 합(포탑 연사 + 레이저 + 미사일 비행 + 추출기 가동)을 담는다");
        }

        [Test]
        public void TheSpecifiedDefaultValues_AreExactlyTheDocumentedTable()
        {
            var c = new CombatAudioConfig();
            Assert.IsTrue(c.enabled); Assert.AreEqual(14, c.oneShotVoices); Assert.AreEqual(12, c.loopVoices, "소리-2단계: 추출기 가동 루프 2개가 더해져 10 -> 12");
            Assert.AreEqual(.25f, c.turretLoopHoldSeconds); Assert.AreEqual(.08f, c.loopFadeSeconds);
            Assert.AreEqual(6f, c.whizDistance); Assert.AreEqual(8f, c.whizMinTravel); Assert.AreEqual(1f, c.listenerRefreshSeconds); Assert.AreEqual(22050, c.sampleRate);
            Assert.AreEqual(.6f, c.siloLaunchPitch, "핵 사일로 발사음 음높이");
            void Row(CombatSound kind, float volume, float min, float max, int voices, float interval)
            {
                CombatSoundConfig s = c.Get(kind);
                Assert.AreEqual(volume, s.volume, 1e-6f, kind + " 음량"); Assert.AreEqual(min, s.minDistance, 1e-6f, kind + " 최대 음량 반경");
                Assert.AreEqual(max, s.maxDistance, 1e-6f, kind + " 버림 반경"); Assert.AreEqual(voices, s.maxVoices, kind + " 동시 상한"); Assert.AreEqual(interval, s.minIntervalSeconds, 1e-6f, kind + " 최소 간격");
            }
            Row(CombatSound.TurretBurst, .35f, 5f, 350f, 3, 0f);
            Row(CombatSound.BulletHit, .45f, 4f, 250f, 4, .05f);
            Row(CombatSound.LaserBeam, .30f, 5f, 350f, 2, 0f);
            Row(CombatSound.LaserHit, .30f, 4f, 250f, 2, .25f);
            Row(CombatSound.MissileLaunch, .60f, 6f, 700f, 3, .10f);
            Row(CombatSound.MissileFlight, .35f, 8f, 700f, 3, 0f);
            Row(CombatSound.MissileExplosion, .80f, 8f, 900f, 3, .04f);
            Row(CombatSound.PistolShot, .50f, 2f, 400f, 2, 0f);
            Row(CombatSound.EnemyShot, .40f, 4f, 160f, 3, .08f);
            Row(CombatSound.BulletWhiz, .55f, 2f, 12f, 2, .12f);
            Row(CombatSound.NukeBlast, 1f, 300f, 3200f, 2, 0f);
            Assert.AreEqual(.8f, new NukeFxConfig().explosionVolume, "핵 폭심의 실제 음량은 기존 explosionVolume(.8)이 곱해져 예전과 같다");
        }

        [Test]
        public void Get_FallsBackToTheCodeDefault_ForMissingNullOrShortTables()
        {
            var c = new CombatAudioConfig { sounds = null };
            Assert.AreEqual(.45f, c.Get(CombatSound.BulletHit).volume, "표가 없으면 코드 기본값");
            c.sounds = new CombatSoundConfig[] { new CombatSoundConfig("a", .1f, 1f, 2f, 1, 0f) };
            Assert.AreEqual(.1f, c.Get(CombatSound.TurretBurst).volume, "있는 칸은 그 칸");
            Assert.AreEqual(.8f, c.Get(CombatSound.MissileExplosion).volume, "모자란 칸은 코드 기본값");
            c.sounds = new CombatSoundConfig[CombatAudioConfig.SoundCount];
            Assert.AreEqual(.45f, c.Get(CombatSound.BulletHit).volume, "null 칸도 코드 기본값");
            Assert.DoesNotThrow(() => c.Get((CombatSound)99), "범위 밖 종류도 예외 없이 (가장 가까운 칸)");
            Assert.DoesNotThrow(() => c.Get((CombatSound)(-1)));
        }

        [Test]
        public void FillMissingSounds_FillsOnlyTheGaps_KeepsUserValues_AndIsIdempotent()
        {
            var c = new CombatAudioConfig();
            Assert.IsFalse(c.FillMissingSounds(), "이미 다 차 있으면 바뀐 것이 없다");
            c.sounds[(int)CombatSound.BulletHit].volume = .11f;
            c.sounds[(int)CombatSound.LaserHit] = null;
            Assert.IsTrue(c.FillMissingSounds());
            Assert.AreEqual(.11f, c.sounds[(int)CombatSound.BulletHit].volume, "사용자가 바꾼 칸은 그대로");
            Assert.IsNotNull(c.sounds[(int)CombatSound.LaserHit]); Assert.AreEqual(.30f, c.sounds[(int)CombatSound.LaserHit].volume, "빈 칸은 코드 기본값");
            Assert.IsFalse(c.FillMissingSounds(), "두 번째는 바꾸지 않는다");

            c.sounds = new[] { new CombatSoundConfig("user", .2f, 3f, 30f, 1, 0f), null };
            Assert.IsTrue(c.FillMissingSounds());
            Assert.AreEqual(CombatAudioConfig.SoundCount, c.sounds.Length);
            Assert.AreEqual("user", c.sounds[0].label, "앞 칸의 사용자 값은 그대로"); Assert.AreEqual(.2f, c.sounds[0].volume);
            Assert.AreEqual(.45f, c.sounds[1].volume, "null 칸은 그 번호의 기본값(총알 명중)");
            Assert.AreEqual(1f, c.sounds[(int)CombatSound.NukeBlast].volume, "늘어난 끝 칸도 기본값");

            c.sounds = null;
            Assert.IsTrue(c.FillMissingSounds()); Assert.AreEqual(CombatAudioConfig.SoundCount, c.sounds.Length);
        }

        [Test]
        public void TheTable_SurvivesAJsonRoundTrip_WithUserValues()
        {
            var original = new CombatAudioConfig { oneShotVoices = 9, loopVoices = 4, whizDistance = 3.5f };
            original.sounds[(int)CombatSound.MissileLaunch].volume = .33f; original.sounds[(int)CombatSound.MissileLaunch].maxVoices = 7;
            var copy = JsonUtility.FromJson<CombatAudioConfig>(JsonUtility.ToJson(original));
            Assert.AreEqual(9, copy.oneShotVoices); Assert.AreEqual(4, copy.loopVoices); Assert.AreEqual(3.5f, copy.whizDistance);
            Assert.AreEqual(CombatAudioConfig.SoundCount, copy.sounds.Length);
            Assert.AreEqual(.33f, copy.Get(CombatSound.MissileLaunch).volume); Assert.AreEqual(7, copy.Get(CombatSound.MissileLaunch).maxVoices);
            Assert.AreEqual(original.Get(CombatSound.NukeBlast).label, copy.Get(CombatSound.NukeBlast).label);
        }

        // ── GameConfig · 마이그레이션 42 ───────────────────────

        [Test]
        public void Step42_CreatesTheCombatAudioGroupWhenAbsent_AndIsIdempotent()
        {
            GameConfig c = GameConfig.CreateDefault();
            try
            {
                c.schemaVersion = 41; c.combatAudio = null;
                Assert.GreaterOrEqual(GameConfigMigrations.LatestVersion, 42);
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 41, GameConfigMigrations.Apply(c), "41 에서 최신까지의 단계 수");
                Assert.AreEqual(GameConfigMigrations.LatestVersion, c.schemaVersion);
                Assert.IsNotNull(c.combatAudio);
                Assert.AreEqual(CombatAudioConfig.SoundCount, c.combatAudio.sounds.Length);
                Assert.AreEqual(.45f, c.combatAudio.Get(CombatSound.BulletHit).volume);
                string once = JsonUtility.ToJson(c);
                Assert.AreEqual(0, GameConfigMigrations.Apply(c)); Assert.AreEqual(once, JsonUtility.ToJson(c), "두 번째 적용은 아무것도 바꾸지 않는다");
            }
            finally { Object.DestroyImmediate(c); }
        }

        [Test]
        public void Step42_KeepsAnExistingGroup_ButFillsTheMissingEntries()
        {
            GameConfig c = GameConfig.CreateDefault();
            try
            {
                c.schemaVersion = 41;
                c.combatAudio = new CombatAudioConfig { oneShotVoices = 5, whizDistance = 9f };
                c.combatAudio.sounds = new[] { new CombatSoundConfig("user", .9f, 2f, 20f, 1, 0f), null, null };
                GameConfigMigrations.Apply(c);
                Assert.AreEqual(5, c.combatAudio.oneShotVoices); Assert.AreEqual(9f, c.combatAudio.whizDistance, "사용자 값 보존");
                Assert.AreEqual(CombatAudioConfig.SoundCount, c.combatAudio.sounds.Length);
                Assert.AreEqual("user", c.combatAudio.sounds[0].label); Assert.AreEqual(.9f, c.combatAudio.sounds[0].volume);
                Assert.AreEqual(.45f, c.combatAudio.sounds[1].volume, "빈 칸은 그 칸의 기본값");
                Assert.AreEqual(.30f, c.combatAudio.sounds[(int)CombatSound.LaserBeam].volume);
            }
            finally { Object.DestroyImmediate(c); }
        }

        [Test]
        public void TheDefaultGameConfig_AndTheSavedAsset_BothCarryTheGroup()
        {
            GameConfig fresh = GameConfig.CreateDefault();
            try
            {
                Assert.IsNotNull(fresh.combatAudio); Assert.AreEqual(CombatAudioConfig.SoundCount, fresh.combatAudio.sounds.Length);
                string before = JsonUtility.ToJson(fresh.combatAudio);
                GameConfigMigrations.Apply(fresh);
                Assert.AreEqual(GameConfigMigrations.LatestVersion, fresh.schemaVersion, "새 설정은 0 에서 시작해 마이그레이션으로 최신이 된다");
                Assert.AreEqual(before, JsonUtility.ToJson(fresh.combatAudio), "새 설정의 그룹은 이미 코드 기본값이라 마이그레이션이 값을 바꾸지 않는다");
            }
            finally { Object.DestroyImmediate(fresh); }
            var asset = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/Settings/GameConfig.asset");
            Assert.IsNotNull(asset);
            Assert.AreEqual(GameConfigMigrations.LatestVersion, asset.schemaVersion, "빌드가 저장한 설정이 최신 단계");
            Assert.IsNotNull(asset.combatAudio); Assert.AreEqual(CombatAudioConfig.SoundCount, asset.combatAudio.sounds.Length);
            for (int i = 0; i < asset.combatAudio.sounds.Length; i++) Assert.IsNotNull(asset.combatAudio.sounds[i], "저장된 칸 " + i);
        }

        // ── 효과음 음량 설정 (사용자 설정, PlayerPrefs) ────────

        [Test]
        public void EffectsVolume_DefaultsToTheAccessibilityDefault_SavesUnderItsOwnKey_AndDoesNotTouchTheOtherSettings()
        {
            string prefix = "ProjectMeteor.Tests." + Guid.NewGuid().ToString("N");
            var defaults = new AccessibilityConfig { defaultFlashStrength = .6f, defaultShakeStrength = .4f, defaultEffectsVolume = .7f };
            var p = new EffectPreferences(defaults, prefix);
            try
            {
                Assert.AreEqual(.7f, p.Effects, 1e-6f, "저장값이 없으면 설정의 기본값");
                Assert.AreEqual(prefix + ".Effects", p.EffectsKey);
                Assert.AreNotEqual(p.FlashKey, p.EffectsKey); Assert.AreNotEqual(p.ShakeKey, p.EffectsKey); Assert.AreNotEqual(p.MapRotationKey, p.EffectsKey);
                p.SetEffects(.25f); p.Save();
                var again = new EffectPreferences(defaults, prefix);
                Assert.AreEqual(.25f, again.Effects, 1e-6f, "저장돼 다음 실행에서도 그대로 (기본값이 저장값을 덮지 않는다)");
                Assert.AreEqual(.6f, again.Flash, 1e-6f); Assert.AreEqual(.4f, again.Shake, 1e-6f);
                again.Set(.1f, .2f); again.Save();
                var third = new EffectPreferences(defaults, prefix);
                Assert.AreEqual(.25f, third.Effects, 1e-6f, "섬광 · 진동을 바꾸는 저장이 효과음 음량을 지우지 않는다");
                Assert.AreEqual(.1f, third.Flash, 1e-6f);
            }
            finally { PlayerPrefs.DeleteKey(p.FlashKey); PlayerPrefs.DeleteKey(p.ShakeKey); PlayerPrefs.DeleteKey(p.MapRotationKey); PlayerPrefs.DeleteKey(p.EffectsKey); PlayerPrefs.Save(); }
        }

        [TestCase(float.NaN, 1f)]
        [TestCase(float.PositiveInfinity, 1f)]
        [TestCase(float.NegativeInfinity, 1f)]
        [TestCase(-3f, 0f)]
        [TestCase(7f, 1f)]
        [TestCase(0f, 0f)]
        [TestCase(.5f, .5f)]
        public void EffectsVolume_SanitizesWhatItIsGiven(float input, float expected)
        {
            string prefix = "ProjectMeteor.Tests." + Guid.NewGuid().ToString("N");
            var p = new EffectPreferences(new AccessibilityConfig(), prefix);
            try
            {
                p.SetEffects(input);
                Assert.AreEqual(expected, p.Effects, 1e-6f);
                p.Save();
                Assert.AreEqual(expected, new EffectPreferences(new AccessibilityConfig(), prefix).Effects, 1e-6f, "저장 · 읽기를 거쳐도 같다");
            }
            finally { PlayerPrefs.DeleteKey(p.FlashKey); PlayerPrefs.DeleteKey(p.ShakeKey); PlayerPrefs.DeleteKey(p.MapRotationKey); PlayerPrefs.DeleteKey(p.EffectsKey); PlayerPrefs.Save(); }
        }

        [Test]
        public void ACorruptStoredEffectsVolume_FallsBackToAUsableValue()
        {
            string prefix = "ProjectMeteor.Tests." + Guid.NewGuid().ToString("N");
            var probe = new EffectPreferences(new AccessibilityConfig(), prefix);
            try
            {
                PlayerPrefs.SetFloat(probe.EffectsKey, float.NaN); PlayerPrefs.Save();
                Assert.AreEqual(1f, new EffectPreferences(new AccessibilityConfig(), prefix).Effects, "NaN 이 저장돼 있어도 1");
                PlayerPrefs.SetFloat(probe.EffectsKey, 12f); PlayerPrefs.Save();
                Assert.AreEqual(1f, new EffectPreferences(new AccessibilityConfig(), prefix).Effects, "범위 밖 값은 1 로 자른다");
            }
            finally { PlayerPrefs.DeleteKey(probe.FlashKey); PlayerPrefs.DeleteKey(probe.ShakeKey); PlayerPrefs.DeleteKey(probe.MapRotationKey); PlayerPrefs.DeleteKey(probe.EffectsKey); PlayerPrefs.Save(); }
        }
    }
}
