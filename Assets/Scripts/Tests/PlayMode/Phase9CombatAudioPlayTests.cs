using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 9차 4단계: 전투 소리 재생기(<see cref="CombatAudio"/>)의 규칙 - 보이스 풀, 3D 설정, 거리 컷, 최소 간격, 종류별 상한, 중요도(가까운 것 우선) 교체, 교체 클립, 클립 · 리스너 없음, 효과음 음량, 루프(연사 · 빔 · 비행)의 켬 · 끔.
    /// 오디오 장치가 없는 배치 모드에서도 같은 결과가 나오도록 '재생 중' 여부는 isPlaying 이 아니라 재생기가 센 카운터와 보이스 필드로 본다.
    /// 시계는 <see cref="CombatAudio.SetClock"/> 으로 고정해 간격 · 유지 시간을 실제로 기다리지 않는다.
    /// </summary>
    public sealed class Phase9CombatAudioPlayTests
    {
        TestWorld world;
        CombatAudio audio;
        Transform listener;
        double clock;
        readonly List<AudioListener> disabledListeners = new List<AudioListener>();

        [TearDown]
        public void Cleanup()
        {
            Time.timeScale = 1f;
            world?.Dispose(); world = null; audio = null; listener = null;
            foreach (AudioListener stray in disabledListeners) if (stray != null) stray.enabled = true;
            disabledListeners.Clear();
        }

        /// <summary>앞선 시험이 남긴 리스너(실제 Game 씬을 불러온 시험 등)가 '리스너 없음' 시험에 섞이지 않게 잠시 끈다 (끝나면 되돌린다)</summary>
        void DisableStrayListeners()
        {
            foreach (AudioListener stray in UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                if (stray.enabled) { stray.enabled = false; disabledListeners.Add(stray); }
        }

        void Create(Action<GameConfig> tweak = null, Action<PrefabCatalog> tweakCatalog = null, bool withListener = true)
        {
            world = TestWorld.Create(c => { c.planet.rotationSpeedDeg = 0; tweak?.Invoke(c); }, tweakCatalog: tweakCatalog);
            audio = CombatAudio.Instance;
            Assert.IsNotNull(audio, "FX 오브젝트에 전투 소리 재생기가 붙는다");
            clock = 1000d; audio.SetClock(clock);
            if (withListener)
            {
                var go = new GameObject("Test AudioListener"); AudioListener component = go.AddComponent<AudioListener>(); world.Track(go);
                go.transform.position = world.SurfacePoint(Vector3.up) + Vector3.up * 40f;
                listener = go.transform;
                audio.UseListener(component);   // 다른 시험이 남긴 리스너가 섞여 있어도 이 리스너가 기준이다
                Assert.IsTrue(audio.HasListener);
            }
            else
            {
                DisableStrayListeners();
                audio.UseListener(null); audio.RefreshListener(true);
            }
        }

        void Advance(double seconds) { clock += seconds; audio.SetClock(clock); }

        Vector3 At(float meters) => listener.position + Vector3.right * meters;

        // ── 풀 ───────────────────────────────────────────

        [Test]
        public void ThePool_IsBuiltOnceAtStart_AndEveryVoiceIsA3DSourceWithoutDoppler()
        {
            Create();
            CombatAudioConfig cfg = world.Config.combatAudio;
            Transform root = audio.transform.Find("Combat Audio");
            Assert.IsNotNull(root, "FX 오브젝트 아래 'Combat Audio'");
            Assert.AreEqual(cfg.oneShotVoices + cfg.loopVoices, root.childCount, "보이스 = 순간음 + 루프");
            Assert.AreEqual(cfg.oneShotVoices, audio.OneShotVoiceCount); Assert.AreEqual(cfg.loopVoices, audio.LoopVoiceCount);
            Assert.AreEqual(1, audio.GetComponents<CombatAudio>().Length);
            for (int i = 0; i < root.childCount; i++)
            {
                AudioSource source = root.GetChild(i).GetComponent<AudioSource>();
                Assert.IsNotNull(source, root.GetChild(i).name);
                Assert.AreEqual(1f, source.spatialBlend, "3D: " + source.name); Assert.AreEqual(0f, source.dopplerLevel, "도플러 끔: " + source.name);
                Assert.AreEqual(0f, source.spread); Assert.IsFalse(source.playOnAwake); Assert.AreEqual(AudioRolloffMode.Logarithmic, source.rolloffMode);
                Assert.AreEqual(source.name.StartsWith("Loop"), source.loop, "루프 보이스만 loop");
                Assert.IsFalse(source.isPlaying, "시작할 때는 아무것도 울리지 않는다: " + source.name + " clip=" + (source.clip != null ? source.clip.name : "none") + " enabled=" + source.enabled + " active=" + source.gameObject.activeInHierarchy);
            }
            int before = audio.transform.Find("Combat Audio").childCount;
            for (int i = 0; i < 40; i++) audio.Play(CombatSound.BulletHit, At(10), 1f);
            audio.Tick(.016f);
            Assert.AreEqual(before, audio.transform.Find("Combat Audio").childCount, "요청이 오브젝트를 더 만들지 않는다 (풀은 처음 한 번)");
            for (int i = 0; i < 11; i++) Assert.IsNotNull(i == (int)CombatSound.NukeBlast ? world.Catalog.nukeExplosion : audio.ClipOf((CombatSound)i), "클립 " + (CombatSound)i);
        }

        [Test]
        public void APlayedSound_UsesTheCatalogClip_TheRequestedPlace_AndTheConfiguredSettings()
        {
            Create();
            CombatSoundConfig cfg = world.Config.combatAudio.Get(CombatSound.MissileExplosion);
            Vector3 place = At(30f) + Vector3.up * 7f;
            Assert.IsTrue(audio.Play(CombatSound.MissileExplosion, place));
            Assert.AreEqual(1, audio.Requested(CombatSound.MissileExplosion)); Assert.AreEqual(1, audio.Played(CombatSound.MissileExplosion));
            AudioSource voice = audio.LastOneShot(CombatSound.MissileExplosion);
            Assert.IsNotNull(voice);
            Assert.AreSame(world.Catalog.missileExplosion, voice.clip);
            Assert.AreEqual(0f, Vector3.Distance(place, voice.transform.position), 1e-4f, "맞은 자리에서 난다");
            Assert.AreEqual(cfg.volume, voice.volume, 1e-5f); Assert.AreEqual(cfg.minDistance, voice.minDistance); Assert.AreEqual(cfg.maxDistance, voice.maxDistance);
            Assert.That(voice.pitch, Is.InRange(1f - cfg.pitchJitter - 1e-4f, 1f + cfg.pitchJitter + 1e-4f), "음높이는 지터 안");
            Assert.AreEqual(1f, voice.spatialBlend); Assert.AreEqual(0f, voice.dopplerLevel);
            Assert.IsTrue(voice.isPlaying, "Play() 가 실제로 불렸다 (1.2초짜리 소리라 같은 프레임에는 아직 울린다)");
            Assert.AreEqual(1, audio.ActiveOneShots); Assert.AreEqual(1, audio.ActiveOneShotsOf(CombatSound.MissileExplosion));
            Advance(5); Assert.AreEqual(0, audio.ActiveOneShots, "클립 길이가 지나면 끝난 것으로 센다 (장치와 무관하게 종료 시각으로)");
        }

        [Test]
        public void TheDistanceCut_IncludesTheMaximumItself_AndCountsTheCulledRequest()
        {
            Create();
            CombatSoundConfig cfg = world.Config.combatAudio.Get(CombatSound.MissileExplosion);   // 최대 900m
            Assert.IsFalse(audio.Play(CombatSound.MissileExplosion, At(cfg.maxDistance)), "정확히 최대 거리 = 버림");
            Assert.AreEqual(1, audio.CulledFar(CombatSound.MissileExplosion)); Assert.AreEqual(0, audio.Played(CombatSound.MissileExplosion));
            Advance(1);
            Assert.IsTrue(audio.Play(CombatSound.MissileExplosion, At(cfg.maxDistance - .5f)), "최대 거리 바로 안쪽 = 소리가 난다");
            Advance(1);
            Assert.IsFalse(audio.Play(CombatSound.MissileExplosion, At(cfg.maxDistance * 20f)));
            Assert.AreEqual(2, audio.CulledFar(CombatSound.MissileExplosion)); Assert.AreEqual(1, audio.Played(CombatSound.MissileExplosion));
            Assert.AreEqual(3, audio.Requested(CombatSound.MissileExplosion));
            Assert.IsTrue(audio.Play(CombatSound.MissileExplosion, listener.position), "리스너와 같은 자리도 소리가 난다");
        }

        [Test]
        public void TheMinimumInterval_DropsARequestThatComesTooSoon_AndAllowsOneAfterIt()
        {
            Create();   // 총알 명중: 최소 간격 0.05초
            Assert.IsTrue(audio.Play(CombatSound.BulletHit, At(10)));
            Advance(.04); Assert.IsFalse(audio.Play(CombatSound.BulletHit, At(10)), "0.04초 뒤는 아직");
            Assert.AreEqual(1, audio.Cooldown(CombatSound.BulletHit));
            Advance(.02); Assert.IsTrue(audio.Play(CombatSound.BulletHit, At(10)), "처음부터 0.06초 뒤는 된다");
            Assert.AreEqual(2, audio.Played(CombatSound.BulletHit)); Assert.AreEqual(3, audio.Requested(CombatSound.BulletHit));
            Assert.IsTrue(audio.Play(CombatSound.EnemyShot, At(10)), "다른 종류의 간격과 무관하다");
        }

        [Test]
        public void TheSameKindCap_KeepsTheClosest_AndANearerRequestReplacesTheFarthest()
        {
            Create(c => c.combatAudio.sounds[(int)CombatSound.BulletHit].minIntervalSeconds = 0f);   // 간격 제한을 꺼서 상한만 본다 (총알 명중 상한 4)
            Assert.AreEqual(4, audio.Config.Get(CombatSound.BulletHit).maxVoices);
            float[] distances = { 40f, 30f, 20f, 10f };
            foreach (float d in distances) Assert.IsTrue(audio.Play(CombatSound.BulletHit, At(d)), "처음 네 개는 모두 시작: " + d);
            Assert.AreEqual(4, audio.ActiveOneShotsOf(CombatSound.BulletHit));
            Assert.IsFalse(audio.Play(CombatSound.BulletHit, At(60f)), "다섯 번째가 가장 약한 것(40m)보다 멀면 버려진다");
            Assert.AreEqual(1, audio.Dropped(CombatSound.BulletHit)); Assert.AreEqual(0, audio.Stolen(CombatSound.BulletHit));
            Assert.IsFalse(audio.Play(CombatSound.BulletHit, At(40f)), "같은 중요도는 밀어내지 못한다 (먼저 온 소리를 지킨다)");
            Assert.IsTrue(audio.Play(CombatSound.BulletHit, At(5f)), "더 가까우면 가장 약한 것(40m)을 밀어낸다");
            Assert.AreEqual(1, audio.Stolen(CombatSound.BulletHit)); Assert.AreEqual(5, audio.Played(CombatSound.BulletHit));
            Assert.AreEqual(4, audio.ActiveOneShotsOf(CombatSound.BulletHit), "상한은 그대로 4");
            float farthest = 0f;
            for (int i = 0; i < audio.OneShotVoiceCount; i++)
                if (audio.OneShotBusy(i) && audio.OneShotKind(i) == CombatSound.BulletHit) farthest = Mathf.Max(farthest, Vector3.Distance(audio.OneShotSource(i).transform.position, listener.position));
            Assert.AreEqual(30f, farthest, 1e-3f, "살아남은 가장 먼 소리는 30m (40m 가 밀려났다)");
        }

        [Test]
        public void AFullPool_ReplacesTheWeakestSound_ButNeverALouderOne()
        {
            Create(c =>
            {
                c.combatAudio.oneShotVoices = 3;
                foreach (CombatSoundConfig s in c.combatAudio.sounds) { s.minIntervalSeconds = 0f; s.maxVoices = 3; }
            });
            Assert.AreEqual(3, audio.OneShotVoiceCount);
            Assert.IsTrue(audio.Play(CombatSound.MissileExplosion, At(100)));      // 큰 소리, 멀리
            Assert.IsTrue(audio.Play(CombatSound.BulletHit, At(60)));              // 작은 소리, 멀리 (가장 약하다)
            Assert.IsTrue(audio.Play(CombatSound.LaserHit, At(20)));
            Assert.AreEqual(3, audio.ActiveOneShots);
            Assert.IsFalse(audio.Play(CombatSound.EnemyShot, At(150)), "풀이 가득하고 새 소리가 가장 약한 것보다 약하면 버려진다");
            Assert.AreEqual(1, audio.Dropped(CombatSound.EnemyShot));
            Assert.IsTrue(audio.Play(CombatSound.PistolShot, At(3)), "가까운 새 소리는 가장 약한 것을 밀어낸다");
            Assert.AreEqual(1, audio.Stolen(CombatSound.BulletHit), "밀려난 것은 가장 약했던 총알 명중");
            Assert.AreEqual(3, audio.ActiveOneShots, "풀 크기를 넘지 않는다");
            Assert.AreEqual(1, audio.ActiveOneShotsOf(CombatSound.MissileExplosion), "큰 소리는 그대로 남았다");
            Assert.AreEqual(0, audio.ActiveOneShotsOf(CombatSound.BulletHit));
        }

        [Test]
        public void EveryRequestEndsInExactlyOneOutcome_AndTheCapsHoldUnderARandomStorm()
        {
            Create();
            var random = new System.Random(20261105);
            Array kinds = Enum.GetValues(typeof(CombatSound));
            for (int i = 0; i < 600; i++)
            {
                var kind = (CombatSound)kinds.GetValue(random.Next(kinds.Length));
                float distance = (float)(random.NextDouble() * random.NextDouble() * 1200.0);
                Vector3 place = i % 97 == 0 ? new Vector3(float.NaN, 0, 0) : At(distance) + Vector3.up * (float)(random.NextDouble() * 20 - 10);
                audio.Play(kind, place, (float)(.5 + random.NextDouble()));
                if (i % 3 == 0) Advance(random.NextDouble() * .06);
                Assert.LessOrEqual(audio.ActiveOneShots, audio.OneShotVoiceCount, "동시 재생은 풀 크기 이하 (요청 " + i + ")");
                foreach (CombatSound k in kinds) Assert.LessOrEqual(audio.ActiveOneShotsOf(k), audio.Config.Get(k).maxVoices, k + " 의 같은 종류 상한 (요청 " + i + ")");
            }
            int total = 0;
            foreach (CombatSound kind in kinds)
            {
                int outcomes = audio.Played(kind) + audio.CulledFar(kind) + audio.Cooldown(kind) + audio.Dropped(kind) + audio.MissingClip(kind) + audio.NoListener(kind) + audio.Ignored(kind);
                Assert.AreEqual(audio.Requested(kind), outcomes, kind + ": 요청 = 시작 + 너무 멂 + 간격 + 상한 + 클립 없음 + 리스너 없음 + 무시");
                total += audio.Requested(kind);
            }
            Assert.AreEqual(600, total);
            Assert.Greater(audio.Played(CombatSound.BulletHit), 0); Assert.Greater(audio.CulledFar(CombatSound.NukeBlast) + audio.Played(CombatSound.NukeBlast), 0);
            Assert.Greater(audio.Ignored(CombatSound.BulletHit) + audio.Ignored(CombatSound.EnemyShot) + audio.Ignored(CombatSound.PistolShot), 0, "NaN 좌표 요청이 섞여 있었다");
        }

        // ── 교체 · 빈 슬롯 · 리스너 없음 ──────────────────────

        [Test]
        public void AReplacementClip_InTheCatalog_IsWhatPlays()
        {
            AudioClip replacement = AudioClip.Create("replacement", 2205, 1, 22050, false);
            try
            {
                Create(tweakCatalog: c => c.bulletHit = replacement);
                Assert.IsTrue(audio.Play(CombatSound.BulletHit, At(10)));
                Assert.AreSame(replacement, audio.LastOneShot(CombatSound.BulletHit).clip, "사용자가 슬롯에 넣은 소리가 쓰인다");
                Assert.AreSame(replacement, audio.ClipOf(CombatSound.BulletHit));
                Assert.AreSame(world.Catalog.laserHit, audio.ClipOf(CombatSound.LaserHit), "다른 슬롯은 그대로");
            }
            finally { UnityEngine.Object.DestroyImmediate(replacement); }
        }

        [Test]
        public void AnEmptyClipSlot_IsCountedButNeverThrowsOrLogs()
        {
            Create(tweakCatalog: c => { c.laserHit = null; c.turretBurstLoop = null; });
            Assert.IsFalse(audio.Play(CombatSound.LaserHit, At(10)));
            Assert.AreEqual(1, audio.MissingClip(CombatSound.LaserHit)); Assert.AreEqual(0, audio.Played(CombatSound.LaserHit));
            Assert.IsTrue(audio.Play(CombatSound.BulletHit, At(10)), "다른 소리는 영향 없다");
            Turret turret = world.SpawnTurret(Vector3.up);
            turret.AudioBurstUntil = clock + 5;
            Assert.DoesNotThrow(() => { for (int i = 0; i < 10; i++) audio.Tick(.016f); });
            Assert.AreEqual(0, audio.ActiveLoops(CombatSound.TurretBurst), "클립이 없으면 루프도 켜지 않는다");
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void WithoutAnAudioListener_NothingPlays_NothingIsLogged_AndTheRequestIsCounted()
        {
            Create(withListener: false);
            AudioListener stray = UnityEngine.Object.FindAnyObjectByType<AudioListener>();
            Assert.IsFalse(audio.HasListener, "시험의 전제: 리스너가 없다. 찾은 것: " + (stray != null ? stray.name + " @ " + stray.transform.root.name : "없음"));
            Assert.IsFalse(audio.Play(CombatSound.BulletHit, Vector3.zero));
            Assert.IsFalse(audio.Play(CombatSound.MissileExplosion, Vector3.one));
            Assert.AreEqual(1, audio.NoListener(CombatSound.BulletHit)); Assert.AreEqual(1, audio.NoListener(CombatSound.MissileExplosion));
            Assert.AreEqual(0, audio.ActiveOneShots);
            for (int i = 0; i < audio.OneShotVoiceCount; i++) Assert.IsFalse(audio.OneShotSource(i).isPlaying);
            Turret turret = world.SpawnTurret(Vector3.up); turret.AudioBurstUntil = clock + 5;
            audio.Tick(.016f);
            Assert.AreEqual(0, audio.ActiveLoops(), "리스너가 없으면 루프도 켜지 않는다");
            LogAssert.NoUnexpectedReceived();
            // 리스너가 생기면 다음 확인(1초 간격) 때 소리가 난다
            var go = new GameObject("Late Listener"); go.AddComponent<AudioListener>(); world.Track(go); go.transform.position = Vector3.zero;
            Advance(1.5); audio.Tick(.016f);
            Assert.IsTrue(audio.HasListener, "1초마다 다시 찾는다");
            Assert.IsTrue(audio.Play(CombatSound.BulletHit, Vector3.one * 5f));
        }

        [Test]
        public void AGameThatIsNotPlaying_AndANonFinitePlace_AreIgnoredWithoutASound()
        {
            Create();
            Assert.IsFalse(audio.Play(CombatSound.BulletHit, new Vector3(0, float.NaN, 0))); Advance(1);
            Assert.IsFalse(audio.Play(CombatSound.BulletHit, new Vector3(float.PositiveInfinity, 0, 0))); Advance(1);
            Assert.AreEqual(2, audio.Ignored(CombatSound.BulletHit)); Assert.AreEqual(0, audio.ActiveOneShots);
            world.Gm.EndGame(GameOverReason.PlanetDestroyed);
            Assert.AreNotEqual(GameState.Playing, world.Gm.State);
            Assert.IsFalse(audio.Play(CombatSound.MissileExplosion, At(10)), "끝난 게임에서는 새 소리가 없다");
            Assert.AreEqual(1, audio.Ignored(CombatSound.MissileExplosion));
        }

        [Test]
        public void AnEffectsVolume_ScalesNewSounds_ZeroSilencesThem_BadValuesBecomeOne_AndTheWorldResetsIt()
        {
            Create();
            CombatSoundConfig cfg = audio.Config.Get(CombatSound.MissileExplosion);
            CombatAudio.SetUserVolume(.5f);
            Assert.AreEqual(.5f, CombatAudio.UserVolume);
            Assert.IsTrue(audio.Play(CombatSound.MissileExplosion, At(20)));
            Assert.AreEqual(cfg.volume * .5f, audio.LastOneShot(CombatSound.MissileExplosion).volume, 1e-5f, "음량 x 사용자 음량");
            Advance(2);
            CombatAudio.SetUserVolume(0f);
            Assert.IsFalse(audio.Play(CombatSound.MissileExplosion, At(20)), "0% 이면 소리를 만들지 않는다");
            Assert.AreEqual(1, audio.Ignored(CombatSound.MissileExplosion));
            CombatAudio.SetUserVolume(float.NaN); Assert.AreEqual(1f, CombatAudio.UserVolume);
            CombatAudio.SetUserVolume(float.PositiveInfinity); Assert.AreEqual(1f, CombatAudio.UserVolume);
            CombatAudio.SetUserVolume(5f); Assert.AreEqual(1f, CombatAudio.UserVolume); CombatAudio.SetUserVolume(-2f); Assert.AreEqual(0f, CombatAudio.UserVolume);
            CombatAudio.SetUserVolume(.25f);
            world.Dispose(); world = null;
            Assert.AreEqual(1f, CombatAudio.UserVolume, "세계가 끝나면 1 로 돌아간다 (시험 사이로 새지 않는다)");
            Assert.IsNull(CombatAudio.Instance);
        }

        [Test]
        public void TheStaticEntryPoints_AreHarmlessWithoutAWorld()
        {
            Assert.IsNull(CombatAudio.Instance);
            Assert.DoesNotThrow(() =>
            {
                CombatAudio.Hit(HitWeapon.Turret, Vector3.zero); CombatAudio.Hit(HitWeapon.Laser, Vector3.zero); CombatAudio.Hit(HitWeapon.Missile, Vector3.zero);
                CombatAudio.MissileLaunch(Vector3.zero); CombatAudio.PistolShot(Vector3.zero); CombatAudio.EnemyShot(Vector3.zero);
                CombatAudio.Whiz(Vector3.zero, Vector3.right * 100, ShotOwner.Enemy);
            });
        }

        // ── 루프 ──────────────────────────────────────────

        [Test]
        public void TheTurretLoop_FadesInWhileTheTurretIsFiring_FollowsItsMuzzle_AndFadesOutAfterTheHold()
        {
            Create();
            Turret turret = world.SpawnTurret(Vector3.up);
            CombatSoundConfig cfg = audio.Config.Get(CombatSound.TurretBurst);
            Assert.AreEqual(0, audio.ActiveLoops(), "쏘기 전에는 없다");
            CombatAudio.NoteTurretShot(turret);
            Assert.AreEqual(clock + audio.Config.turretLoopHoldSeconds, turret.AudioBurstUntil, 1e-9, "마지막 발 + 유지 시간");
            audio.Tick(.016f);
            Assert.AreEqual(1, audio.ActiveLoops(CombatSound.TurretBurst));
            int index = -1; for (int i = 0; i < audio.LoopVoiceCount; i++) if (audio.LoopActive(i)) index = i;
            AudioSource voice = audio.LoopSource(index);
            Assert.AreEqual(turret.GetInstanceID(), audio.LoopOwner(index)); Assert.AreSame(world.Catalog.turretBurstLoop, voice.clip); Assert.IsTrue(voice.loop);
            Assert.AreEqual(0f, Vector3.Distance(turret.MuzzleWorldPosition, voice.transform.position), 1e-3f, "포구에서 난다");
            Assert.AreEqual(.016f / audio.Config.loopFadeSeconds, audio.LoopLevel(index), 1e-4f, "켜질 때는 0 에서 한 걸음(dt / 페이드 시간)만 올라 딱 소리가 나지 않는다");
            Assert.AreEqual(0f, voice.volume, cfg.volume * .21f, "첫 프레임의 실제 음량도 최대의 20% 이하");
            float previous = 0f;
            for (int i = 0; i < 6; i++)
            {
                CombatAudio.NoteTurretShot(turret); audio.Tick(.016f);
                Assert.GreaterOrEqual(audio.LoopLevel(index), previous); previous = audio.LoopLevel(index);
            }
            Assert.AreEqual(1f, audio.LoopLevel(index), 1e-5f, "0.08초 안에 다 켜진다"); Assert.AreEqual(cfg.volume, voice.volume, 1e-5f);
            Assert.IsTrue(voice.isPlaying);
            // 쏘기를 멈추면 유지 시간(0.25초) 뒤에 줄어들어 꺼진다
            Advance(.2); audio.Tick(.016f); Assert.AreEqual(1f, audio.LoopLevel(index), 1e-5f, "유지 시간 안에는 그대로");
            Advance(.2);
            for (int i = 0; i < 3; i++) { audio.Tick(.016f); Assert.Less(audio.LoopLevel(index), previous); previous = audio.LoopLevel(index); }
            for (int i = 0; i < 6; i++) audio.Tick(.016f);
            Assert.AreEqual(0, audio.ActiveLoops(), "다 줄어든 보이스는 비워진다");
            Assert.IsFalse(audio.LoopActive(index)); Assert.IsFalse(voice.isPlaying);
        }

        [Test]
        public void OnlyTheClosestThreeTurretsLoop_EachAtOneOverSqrtThree_AndTheOthersJoinWhenACloserOneStops()
        {
            Create();
            var turrets = new Turret[5];
            for (int i = 0; i < 5; i++) { turrets[i] = world.SpawnTurret(world.Offset(Vector3.up, 20f * i, Vector3.forward)); turrets[i].AudioBurstUntil = clock + 100; }   // 20m 간격 (연사 루프 버림 반경 350m 안)
            // 리스너를 마지막 포탑 곁으로: 거리 순서가 목록 순서(건물 생성 순서)와 반대라야 '앞에서 3개' 같은 잘못된 선택이 걸린다
            listener.position = turrets[4].MuzzleWorldPosition + Vector3.up * 3f;
            for (int i = 0; i < 10; i++) audio.Tick(.016f);
            Assert.AreEqual(3, audio.ActiveLoops(CombatSound.TurretBurst), "연사 루프는 가까운 3개만 (설정 상한)");
            for (int i = 0; i < audio.LoopVoiceCount; i++)
                if (audio.LoopActive(i)) Assert.AreEqual(1f / Mathf.Sqrt(3f), audio.LoopLevel(i), 1e-4f, "셋이 같이 울리면 하나당 1/sqrt(3)");
            AssertLoopOwners(CombatSound.TurretBurst, turrets[4], turrets[3], turrets[2]);
            // 가까운 하나가 멈추면(유지 시간 만료) 남은 후보 중 다음으로 가까운 것이 이어받는다
            turrets[4].AudioBurstUntil = 0;
            for (int i = 0; i < 20; i++) audio.Tick(.016f);
            Assert.AreEqual(3, audio.ActiveLoops(CombatSound.TurretBurst), "멈춘 자리를 다른 포탑이 채운다");
            AssertLoopOwners(CombatSound.TurretBurst, turrets[3], turrets[2], turrets[1]);
            // 연사 중에 더 가까운 포탑이 생기면 그 포탑이 루프를 얻고 가장 먼 포탑이 빠진다
            Turret closer = world.SpawnTurret(world.Offset(Vector3.up, 75f, Vector3.forward)); closer.AudioBurstUntil = clock + 100;
            for (int i = 0; i < 20; i++) audio.Tick(.016f);
            AssertLoopOwners(CombatSound.TurretBurst, closer, turrets[3], turrets[2]);
        }

        bool OwnsALoop(int owner)
        {
            for (int i = 0; i < audio.LoopVoiceCount; i++) if (audio.LoopActive(i) && audio.LoopOwner(i) == owner) return true;
            return false;
        }

        /// <summary>이 종류의 루프를 가진 소유자가 정확히 이 집합인가 (줄어드는 중인 보이스는 Owner 가 남아 있으므로 다 줄어든 뒤에 부른다)</summary>
        void AssertLoopOwners(CombatSound kind, params UnityEngine.Object[] expected)
        {
            var owners = new List<int>();
            for (int i = 0; i < audio.LoopVoiceCount; i++) if (audio.LoopActive(i) && audio.LoopKind(i) == kind) owners.Add(audio.LoopOwner(i));
            var ids = new List<int>();
            foreach (UnityEngine.Object o in expected) ids.Add(o.GetInstanceID());
            CollectionAssert.AreEquivalent(ids, owners, kind + ": 가까운 것들이 루프를 가진다");
        }

        [Test]
        public void ManyFiringTurrets_CannotPushALaserLoopOutOfTheCandidates_AndTheClosestTurretsStillWin()
        {
            Create(c => { c.laser.damagePerSecond = 0f; c.meteors[0].health = c.meteors[1].health = c.meteors[2].health = 100000; c.meteors[0].fallSpeed = c.meteors[1].fallSpeed = c.meteors[2].fallSpeed = 0; });
            // 포탑 70대가 레이저보다 모두 가깝다 (후보 칸 64 를 넘는다). 예전에는 전체에서 가장 약한 후보를 밀어내 레이저가 후보에서 사라졌고 루프 보이스 7개가 비어 있어도 빔 소리가 나지 않았다.
            const int count = 70;
            var turrets = new Turret[count];
            for (int i = 0; i < count; i++) { turrets[i] = world.SpawnTurret(world.Offset(Vector3.up, 1f * i, Vector3.forward)); turrets[i].AudioBurstUntil = clock + 100; }
            listener.position = turrets[count - 1].MuzzleWorldPosition + Vector3.up * 8f;   // 최대 음량 반경(5m) 밖이라야 중요도가 거리로 갈린다 (반경 안은 모두 같다)
            Laser laser = world.SpawnLaser(world.Offset(Vector3.up, 69f + 120f, Vector3.forward)); world.PowerUp(laser);
            Meteor meteor = world.SpawnMeteor(MeteorSize.Medium, laser.EmitterWorldPosition + laser.transform.up * 120f);
            laser.Tick(.1f);
            Assert.IsTrue(laser.BeamActive, "시험의 전제: 빔이 켜졌다"); Assert.IsNotNull(meteor);
            Vector3 beamPoint = laser.EmitterWorldPosition;
            float turretScore = audio.Config.Get(CombatSound.TurretBurst).volume * audio.Config.Get(CombatSound.TurretBurst).minDistance / Vector3.Distance(turrets[0].MuzzleWorldPosition, listener.position);
            float laserScore = audio.Config.Get(CombatSound.LaserBeam).volume * audio.Config.Get(CombatSound.LaserBeam).minDistance / Vector3.Distance(beamPoint, listener.position);
            Assert.Greater(turretScore, laserScore, "시험의 전제: 가장 먼 포탑도 레이저보다 중요하다 (그래서 예전 규칙이면 레이저가 밀려난다)");
            for (int i = 0; i < 10; i++) audio.Tick(.016f);
            Assert.AreEqual(1, audio.ActiveLoops(CombatSound.LaserBeam), "빔 소리는 남는다");
            AssertLoopOwners(CombatSound.TurretBurst, turrets[count - 1], turrets[count - 2], turrets[count - 3]);
        }

        [Test]
        public void ATurretBeyondTheLoopsMaximumDistance_GetsNoLoop_AndALoopHasTheConfiguredDistances()
        {
            Create();
            Turret turret = world.SpawnTurret(Vector3.up); turret.AudioBurstUntil = clock + 100;
            CombatSoundConfig cfg = audio.Config.Get(CombatSound.TurretBurst);
            listener.position = turret.MuzzleWorldPosition + Vector3.up * (cfg.maxDistance + 1f);
            audio.Tick(.016f);
            Assert.AreEqual(0, audio.ActiveLoops(CombatSound.TurretBurst), "버림 반경 밖에서는 루프를 만들지 않는다");
            listener.position = turret.MuzzleWorldPosition + Vector3.up * (cfg.maxDistance - 1f);
            audio.Tick(.016f);
            Assert.AreEqual(1, audio.ActiveLoops(CombatSound.TurretBurst), "버림 반경 안");
            int index = -1; for (int i = 0; i < audio.LoopVoiceCount; i++) if (audio.LoopActive(i)) index = i;
            Assert.AreEqual(cfg.minDistance, audio.LoopSource(index).minDistance, "거리 감쇠 설정이 루프 보이스에도 들어간다"); Assert.AreEqual(cfg.maxDistance, audio.LoopSource(index).maxDistance);
            Assert.AreEqual(AudioRolloffMode.Logarithmic, audio.LoopSource(index).rolloffMode); Assert.AreEqual(1f, audio.LoopSource(index).spatialBlend);
            listener.position = turret.MuzzleWorldPosition + Vector3.up * (cfg.maxDistance + 1f);
            for (int i = 0; i < 10; i++) audio.Tick(.016f);
            Assert.AreEqual(0, audio.ActiveLoops(CombatSound.TurretBurst), "리스너가 멀어지면 줄어 꺼진다");
        }

        // ── 천체의 움직임 · 간격과 중요도 ─────────────────────────────

        [Test]
        public void AOneShot_StaysOnThePlaceItStarted_WhileThePlanetTurns()
        {
            Create(c => c.planet.rotationSpeedDeg = .8f);
            Vector3 place = world.SurfacePoint(Vector3.forward);
            listener.position = place + Vector3.right * 10f;
            Vector3 local = world.Planet.transform.InverseTransformPoint(place);
            Assert.IsTrue(audio.Play(CombatSound.MissileExplosion, place));
            AudioSource voice = audio.LastOneShot(CombatSound.MissileExplosion);
            Assert.AreEqual(0f, Vector3.Distance(place, voice.transform.position), 1e-3f);
            world.Planet.Step(1f);
            Vector3 turned = world.Planet.transform.TransformPoint(local);
            Assert.Greater(Vector3.Distance(place, turned), 10f, "시험의 전제: 표면이 움직였다 (자전 0.8도/초면 1초에 수십 m)");
            audio.Tick(.016f);
            Assert.AreEqual(0f, Vector3.Distance(turned, voice.transform.position), .01f, "월드 좌표에 남지 않고 맞은 자리를 따라간다");
            // 끝난 보이스는 더 옮기지 않는다
            Advance(10);
            audio.Tick(.016f);
            Vector3 ended = voice.transform.position;
            world.Planet.Step(1f);
            audio.Tick(.016f);
            Assert.AreEqual(0f, Vector3.Distance(ended, voice.transform.position), 1e-4f);
            Assert.AreEqual(0, audio.ActiveOneShots);
        }

        [Test]
        public void ACloserSound_PassesTheIntervalThatAFartherOneClaimed_ButNotTheOtherWayAround()
        {
            Create();
            Assert.Greater(audio.Config.Get(CombatSound.LaserHit).minIntervalSeconds, 0f, "시험의 전제: 이 소리에 최소 간격이 있다");
            Assert.AreEqual(2, audio.Config.Get(CombatSound.LaserHit).maxVoices, "시험의 전제: 상한이 먼저 걸리지 않는다");
            Assert.IsTrue(audio.Play(CombatSound.LaserHit, At(240f)), "먼 소리가 먼저 온다");
            Assert.IsTrue(audio.Play(CombatSound.LaserHit, At(5f)), "가까운 소리는 먼 소리가 차지한 간격에 막히지 않는다");
            Assert.AreEqual(0, audio.Cooldown(CombatSound.LaserHit));
            Assert.IsFalse(audio.Play(CombatSound.LaserHit, At(5f)), "같은 세기는 간격에 막힌다");
            Assert.IsFalse(audio.Play(CombatSound.LaserHit, At(240f)), "약한 소리도 간격에 막힌다");
            Assert.AreEqual(2, audio.Cooldown(CombatSound.LaserHit));
            Assert.IsFalse(audio.Play(CombatSound.LaserHit, At(4000f)), "버림 반경 밖은 간격과 상관없이 '너무 멂'이다");
            Assert.AreEqual(1, audio.CulledFar(CombatSound.LaserHit)); Assert.AreEqual(2, audio.Cooldown(CombatSound.LaserHit));
        }

        [Test]
        public void ADestroyedTurret_StopsItsLoop_AndAPausedGameSilencesEveryLoop()
        {
            Create();
            Turret turret = world.SpawnTurret(Vector3.up); turret.AudioBurstUntil = clock + 100;
            for (int i = 0; i < 8; i++) audio.Tick(.016f);
            Assert.AreEqual(1, audio.ActiveLoops(CombatSound.TurretBurst));
            Time.timeScale = 0f;
            for (int i = 0; i < 8; i++) audio.Tick(.016f);
            Assert.AreEqual(0, audio.ActiveLoops(), "설정 메뉴가 열려 시간이 멎으면 루프는 줄어 꺼진다 (연사 시계가 멈춰도 영원히 울리지 않는다)");
            Time.timeScale = 1f;
            for (int i = 0; i < 8; i++) audio.Tick(.016f);
            Assert.AreEqual(1, audio.ActiveLoops(CombatSound.TurretBurst), "다시 흐르면 연사 중이면 다시 켜진다");
            turret.Break();
            for (int i = 0; i < 8; i++) audio.Tick(.016f);
            Assert.AreEqual(0, audio.ActiveLoops(), "부서진 포탑은 더 울리지 않는다");
        }

        [Test]
        public void TheLaserLoop_FollowsTheBeamState_AndSitsOnTheBeamPointClosestToTheListener()
        {
            Create(c => { c.laser.damagePerSecond = 0f; c.meteors[0].health = c.meteors[1].health = c.meteors[2].health = 100000; c.meteors[0].fallSpeed = c.meteors[1].fallSpeed = c.meteors[2].fallSpeed = 0; });
            Laser laser = world.SpawnLaser(Vector3.up); world.PowerUp(laser);
            Vector3 start = laser.EmitterWorldPosition;
            Meteor meteor = world.SpawnMeteor(MeteorSize.Medium, start + Vector3.forward * 120f + Vector3.up * 30f);
            listener.position = start + Vector3.forward * 60f + Vector3.up * 15f + Vector3.right * 4f;   // 빔 한가운데 곁
            laser.Tick(.1f);
            Assert.IsTrue(laser.BeamActive, "시험의 전제: 빔이 켜졌다");
            Vector3 emitter = laser.EmitterWorldPosition;   // 조준 장치가 돌아간 뒤의 발사구 (재생기도 이 값을 읽는다)
            for (int i = 0; i < 8; i++) audio.Tick(.016f);
            Assert.AreEqual(1, audio.ActiveLoops(CombatSound.LaserBeam));
            int index = -1; for (int i = 0; i < audio.LoopVoiceCount; i++) if (audio.LoopActive(i) && audio.LoopKind(i) == CombatSound.LaserBeam) index = i;
            Vector3 voicePlace = audio.LoopSource(index).transform.position;
            Vector3 expected = CombatAudioMath.ClosestPointOnSegment(emitter, meteor.TargetPosition, listener.position, out _);
            Assert.AreEqual(0f, Vector3.Distance(expected, voicePlace), 1e-2f, "빔 선분에서 리스너에 가장 가까운 점");
            Assert.Less(Vector3.Distance(voicePlace, listener.position), Vector3.Distance(emitter, listener.position), "발사구보다 가까운 점");
            // 표적이 사라지면 빔이 꺼지고 루프도 줄어 꺼진다
            UnityEngine.Object.DestroyImmediate(meteor.gameObject);
            laser.Tick(.1f);
            Assert.IsFalse(laser.BeamActive);
            for (int i = 0; i < 10; i++) audio.Tick(.016f);
            Assert.AreEqual(0, audio.ActiveLoops(CombatSound.LaserBeam));
        }

        /// <summary>
        /// 전체 PlayMode 에서 잡힌 결함(FinalPerformancePlayTests 6건): 표적이 파괴된 프레임의 LateUpdate 에서는 레이저가 아직 다음 틱을 돌지 않아 빔이 켜져 있고 표적 참조도 남아 있다.
        /// 인터페이스 참조의 != null 은 파괴된 Unity 객체를 걸러 내지 못하므로 그 위치를 읽으면 MissingReferenceException 이 난다.
        /// </summary>
        [Test]
        public void TheLaserLoop_SurvivesATargetDestroyedBeforeTheLaserTicksAgain_AndFallsBackToTheEmitter()
        {
            Create(c => { c.laser.damagePerSecond = 0f; c.meteors[0].health = c.meteors[1].health = c.meteors[2].health = 100000; c.meteors[0].fallSpeed = c.meteors[1].fallSpeed = c.meteors[2].fallSpeed = 0; });
            Laser laser = world.SpawnLaser(Vector3.up); world.PowerUp(laser);
            Vector3 start = laser.EmitterWorldPosition;
            Meteor meteor = world.SpawnMeteor(MeteorSize.Medium, start + Vector3.forward * 120f + Vector3.up * 30f);
            listener.position = start + Vector3.forward * 60f + Vector3.up * 15f + Vector3.right * 4f;
            laser.Tick(.1f);
            Assert.IsTrue(laser.BeamActive, "시험의 전제: 빔이 켜졌다");
            Vector3 emitter = laser.EmitterWorldPosition;

            UnityEngine.Object.DestroyImmediate(meteor.gameObject);
            Assert.IsTrue(laser.BeamActive, "시험의 전제: 레이저가 아직 다음 틱을 돌지 않아 빔 상태가 남아 있다");
            Assert.IsNotNull(laser.CurrentTarget as object, "시험의 전제: 파괴된 표적의 참조가 남아 있다 (Unity 의 가짜 null 이 아닌 C# 참조)");

            audio.Tick(.016f);   // 예외 없이 지나가야 한다

            Assert.AreEqual(1, audio.ActiveLoops(CombatSound.LaserBeam), "빔이 켜져 있는 동안 루프는 유지된다");
            int index = -1; for (int i = 0; i < audio.LoopVoiceCount; i++) if (audio.LoopActive(i) && audio.LoopKind(i) == CombatSound.LaserBeam) index = i;
            Assert.AreEqual(0f, Vector3.Distance(emitter, audio.LoopSource(index).transform.position), 1e-2f, "표적이 없으면 빔의 끝은 발사구다");
        }

        [Test]
        public void TheMissileFlightLoop_FollowsFlyingMissiles_ClosestThree_AndStopsWhenTheyAreGone()
        {
            Create(c => c.meteors[0].fallSpeed = c.meteors[1].fallSpeed = c.meteors[2].fallSpeed = 0);
            Meteor target = world.SpawnMeteor(MeteorSize.Large, listener.position + Vector3.up * 400f);
            var missiles = new Missile[5];
            for (int i = 0; i < 5; i++)
            {
                var go = new GameObject("Test missile " + i); world.Track(go); go.transform.position = listener.position + Vector3.forward * (30f + 40f * (4 - i));   // 거리 순서가 목록 순서와 반대라야 '앞에서 3개'가 걸린다
                missiles[i] = go.AddComponent<Missile>();
                missiles[i].InitCombat(target, Vector3.up, world.Config.missileLauncher);
            }
            for (int i = 0; i < 10; i++) audio.Tick(.016f);
            Assert.AreEqual(3, audio.ActiveLoops(CombatSound.MissileFlight), "비행 루프는 가까운 3기만");
            AssertLoopOwners(CombatSound.MissileFlight, missiles[4], missiles[3], missiles[2]);   // 30 · 70 · 110m
            CombatSoundConfig flight = audio.Config.Get(CombatSound.MissileFlight);
            for (int i = 0; i < audio.LoopVoiceCount; i++)
                if (audio.LoopActive(i))
                {
                    Assert.AreSame(world.Catalog.missileFlightLoop, audio.LoopSource(i).clip);
                    Assert.AreEqual(flight.minDistance, audio.LoopSource(i).minDistance); Assert.AreEqual(flight.maxDistance, audio.LoopSource(i).maxDistance);
                }
            foreach (Missile missile in missiles) UnityEngine.Object.DestroyImmediate(missile.gameObject);
            for (int i = 0; i < 10; i++) audio.Tick(.016f);
            Assert.AreEqual(0, audio.ActiveLoops(), "미사일이 없어지면 루프도 끝난다");
        }

        [Test]
        public void TheWhizSound_NeedsAPassWithinSixMeters_NeverFromThePlayer_AndPlaysAtThePassingPoint()
        {
            Create();
            Vector3 from = listener.position + Vector3.forward * -50f + Vector3.right * 5.9f, to = listener.position + Vector3.forward * 50f + Vector3.right * 5.9f;
            CombatAudio.Whiz(from, to, ShotOwner.Enemy);
            Assert.AreEqual(1, audio.Played(CombatSound.BulletWhiz), "5.9m 로 지나가면 울린다");
            AudioSource voice = audio.LastOneShot(CombatSound.BulletWhiz);
            Assert.AreEqual(0f, Vector3.Distance(listener.position + Vector3.right * 5.9f, voice.transform.position), 1e-3f, "리스너 곁이 아니라 탄이 지나간 점");
            Advance(1);
            CombatAudio.Whiz(from + Vector3.right * .3f, to + Vector3.right * .3f, ShotOwner.Enemy);
            Assert.AreEqual(1, audio.Requested(CombatSound.BulletWhiz), "6.2m 로 지나가면 요청조차 없다");
            CombatAudio.Whiz(from, to, ShotOwner.Player);
            Assert.AreEqual(1, audio.Requested(CombatSound.BulletWhiz), "내 총알은 거른다");
            CombatAudio.Whiz(from, to, ShotOwner.Turret);
            Assert.AreEqual(2, audio.Requested(CombatSound.BulletWhiz), "포탑 탄은 울린다");
            Advance(1);
            CombatAudio.Whiz(listener.position + Vector3.forward * 2f, listener.position + Vector3.forward * 100f, ShotOwner.Enemy);
            Assert.AreEqual(2, audio.Requested(CombatSound.BulletWhiz), "쏜 자리 곁(8m 미만)에서는 울리지 않는다");
        }
    }
}
