using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 소리-1단계: 사용자가 고른 외부 소리를 쓰는 재생 규칙 -
    /// 레이저 명중 두 소리의 무작위 번갈아 재생, 핵 폭발 두 소리(본 소리 + 낮은 울림 층)의 겹침, 레이저 발사 시작음(빔이 새로 켜질 때 한 번 · 효과음 음량 반영), 권총 처치음의 음높이 흔들림이 게임 난수를 건드리지 않음.
    /// 오디오 장치가 없는 배치 모드에서도 같은 결과가 나오도록 재생기의 카운터와 보이스 필드로 판정한다 (Phase9 시험과 같은 방식).
    /// </summary>
    public sealed class SoundStage1PlayTests
    {
        TestWorld world;
        CombatAudio audio;
        Transform listener;
        double clock;

        [TearDown]
        public void Cleanup()
        {
            Time.timeScale = 1f;
            CombatAudio.SetUserVolume(1f);
            world?.Dispose(); world = null; audio = null; listener = null;
        }

        void Create(Action<GameConfig> tweak = null, Action<PrefabCatalog> tweakCatalog = null)
        {
            world = TestWorld.Create(c =>
            {
                c.planet.rotationSpeedDeg = 0;
                c.detection.baseAltitude = 5000; c.detection.maxAltitude = 7500;
                c.meteors[0].health = c.meteors[1].health = c.meteors[2].health = 10000;
                c.meteors[0].fallSpeed = c.meteors[1].fallSpeed = c.meteors[2].fallSpeed = 0;
                tweak?.Invoke(c);
            }, tweakCatalog: tweakCatalog);
            audio = CombatAudio.Instance;
            Assert.IsNotNull(audio);
            clock = 5000d; audio.SetClock(clock);
            var go = new GameObject("Test AudioListener"); AudioListener component = go.AddComponent<AudioListener>(); world.Track(go);
            go.transform.position = world.SurfacePoint(Vector3.up) + Vector3.up * 30f;
            listener = go.transform;
            audio.UseListener(component);
            Assert.IsTrue(audio.HasListener);
        }

        void Advance(double seconds) { clock += seconds; audio.SetClock(clock); }

        Vector3 At(float meters) => listener.position + Vector3.right * meters;

        // ── 레이저 명중: 두 소리를 무작위로 번갈아 ───────────

        [Test]
        public void ALaserHit_PlaysOneOfTwoClipsAtRandom_BothAppear_EachWithinFivePercentPitch_AndTheGameRandomIsUntouched()
        {
            Create(c => foreach0(c));
            Assert.IsNotNull(world.Catalog.laserHit); Assert.IsNotNull(world.Catalog.laserHitB);
            Assert.AreNotSame(world.Catalog.laserHit, world.Catalog.laserHitB);
            Assert.AreSame(world.Catalog.laserHitB, audio.AltClipOf(CombatSound.LaserHit), "둘째 소리는 재생기의 대체 슬롯");
            Assert.AreSame(world.Catalog.laserHit, audio.ClipOf(CombatSound.LaserHit));
            UnityEngine.Random.State state = UnityEngine.Random.state;
            var seen = new HashSet<AudioClip>(); int a = 0, b = 0;
            for (int i = 0; i < 80; i++)
            {
                Assert.IsTrue(audio.Play(CombatSound.LaserHit, At(10f)), "요청 " + i);
                AudioSource voice = audio.LastOneShot(CombatSound.LaserHit);
                seen.Add(voice.clip);
                if (voice.clip == world.Catalog.laserHit) a++; else { Assert.AreSame(world.Catalog.laserHitB, voice.clip); b++; }
                Assert.That(voice.pitch, Is.InRange(.95f - 1e-4f, 1.05f + 1e-4f), "음높이 +-5% 안");
                Advance(5);   // 앞 소리(최대 3.5초)가 끝난 뒤 다음 요청
            }
            Assert.AreEqual(2, seen.Count, "두 소리가 모두 나왔다");
            Assert.Greater(a, 15); Assert.Greater(b, 15, "대략 반반 (80번 중 각각 15번 이상)");
            Assert.AreEqual(state, UnityEngine.Random.state, "소리용 난수는 게임 난수(UnityEngine.Random)를 당기지 않는다");
        }

        static void foreach0(GameConfig c) { foreach (CombatSoundConfig s in c.combatAudio.sounds) s.minIntervalSeconds = 0f; }

        [Test]
        public void ALaserHit_WithoutTheSecondClip_StillPlaysTheFirst()
        {
            Create(c => foreach0(c), tweakCatalog: c => c.laserHitB = null);
            Assert.IsNull(audio.AltClipOf(CombatSound.LaserHit));
            for (int i = 0; i < 20; i++)
            {
                Assert.IsTrue(audio.Play(CombatSound.LaserHit, At(10f)));
                Assert.AreSame(world.Catalog.laserHit, audio.LastOneShot(CombatSound.LaserHit).clip, "둘째 소리가 비면 첫 소리만");
                Advance(5);
            }
        }

        // ── 핵 폭발: 본 소리 + 낮은 울림 층 ─────────────────

        [Test]
        public void TheNuclearBlast_LayersTwoSoundsAtTheSameInstantAndPlace_AndTheOldCountersCountOneExplosion()
        {
            Create();
            NukeEffects fx = NukeEffects.Instance;
            Camera cam = world.CreateCamera(); cam.transform.position = listener.position;
            Vector3 center = listener.position + Vector3.forward * 1020f;
            fx.Burst(center);
            Assert.AreEqual(0, audio.Requested(CombatSound.NukeBlastLayer), "소리가 닿기 전에는 층도 없다");
            fx.Tick(3.1f);
            Assert.AreEqual(1, fx.ExplosionSounds, "폭발 한 번 = 기존 카운터 1 (층은 따로 세지 않는다)");
            Assert.AreEqual(1, audio.Played(CombatSound.NukeBlast)); Assert.AreEqual(1, audio.Played(CombatSound.NukeBlastLayer));
            AudioSource main = audio.LastOneShot(CombatSound.NukeBlast), layer = audio.LastOneShot(CombatSound.NukeBlastLayer);
            Assert.AreNotSame(main, layer, "서로 다른 보이스에서 겹쳐 울린다");
            Assert.AreSame(world.Catalog.nukeExplosion, main.clip); Assert.AreSame(world.Catalog.nukeBlastLayer, layer.clip);
            Assert.AreEqual(0f, Vector3.Distance(main.transform.position, layer.transform.position), .01f, "같은 자리(폭심)");
            Assert.AreEqual(0f, Vector3.Distance(center, layer.transform.position), .01f);
            Assert.AreEqual(world.Config.nukeFx.explosionVolume, layer.volume, 1e-5f, "층의 음량 = 설정 음량 x 기존 explosionVolume x 사용자 음량");
            Assert.AreEqual(1f, layer.spatialBlend); Assert.AreEqual(300f, layer.minDistance); Assert.AreEqual(3200f, layer.maxDistance);
            Assert.IsTrue(main.isPlaying && layer.isPlaying, "둘 다 울린다");
            Assert.AreEqual(2, audio.ActiveOneShots);
        }

        [Test]
        public void TheNuclearBlastLayer_FollowsTheSameRules_FarCulledAndStillSoundsAfterTheGameEnds()
        {
            Create();
            NukeEffects fx = NukeEffects.Instance;
            Camera cam = world.CreateCamera(); cam.transform.position = listener.position;
            fx.Burst(listener.position + Vector3.forward * 300f);
            world.Gm.EndGame(GameOverReason.HeadquartersDestroyed);
            fx.Tick(1f);
            Assert.AreEqual(1, audio.Played(CombatSound.NukeBlast)); Assert.AreEqual(1, audio.Played(CombatSound.NukeBlastLayer), "게임이 끝나도 층 소리가 닿는다 (본 소리와 같은 규칙)");
            Assert.AreEqual(0, audio.Ignored(CombatSound.NukeBlastLayer));
            fx.Burst(listener.position + Vector3.forward * 3300f);   // 3200m 밖
            fx.Tick(9f);
            Assert.AreEqual(1, audio.CulledFar(CombatSound.NukeBlast)); Assert.AreEqual(1, audio.CulledFar(CombatSound.NukeBlastLayer), "먼 폭발은 층도 만들지 않는다");
        }

        [Test]
        public void TheEffectsVolume_ScalesTheLayerLikeTheMainBlast_AndZeroMakesNeither()
        {
            Create();
            NukeEffects fx = NukeEffects.Instance;
            Camera cam = world.CreateCamera(); cam.transform.position = listener.position;
            CombatAudio.SetUserVolume(.5f);
            fx.Burst(listener.position + Vector3.forward * 340f); fx.Tick(1.1f);
            Assert.AreEqual(world.Config.nukeFx.explosionVolume * .5f, audio.LastOneShot(CombatSound.NukeBlastLayer).volume, 1e-5f);
            Assert.AreEqual(world.Config.nukeFx.explosionVolume * .5f, audio.LastOneShot(CombatSound.NukeBlast).volume, 1e-5f);
            CombatAudio.SetUserVolume(0f);
            fx.Burst(listener.position + Vector3.forward * 340f); fx.Tick(1.1f);
            Assert.AreEqual(1, audio.Played(CombatSound.NukeBlastLayer), "음량 0 에서는 새 층이 없다");
            Assert.AreEqual(1, audio.Ignored(CombatSound.NukeBlastLayer));
        }

        // ── 레이저 발사 시작음 ─────────────────────────────

        Laser SetUpFiringLaser(out ICombatTarget target)
        {
            Laser laser = (Laser)world.SpawnBuilding(BuildingKind.Laser, Vector3.up);
            world.PowerUp(laser);
            Vector3 origin = laser.EmitterWorldPosition;
            target = world.SpawnMeteor(MeteorSize.Large, origin + Vector3.forward * 10 + Vector3.up * 40);
            Physics.SyncTransforms();
            ((Component)target).transform.position += origin + Vector3.forward * 10 + Vector3.up * 40 - target.TargetPosition;
            Physics.SyncTransforms();
            listener.position = target.TargetPosition + Vector3.right * 15f;
            return laser;
        }

        [Test]
        public void TheLaserFireStartSound_PlaysOnceWhenTheBeamStarts_NotWhileItKeepsBurning_AndAgainForANewBeam()
        {
            Create(c => { c.laser.range = 2000; foreach0(c); });
            Laser laser = SetUpFiringLaser(out ICombatTarget target);
            Assert.AreEqual(0, audio.Requested(CombatSound.LaserFireStart));
            laser.Tick(.01f);
            Assert.IsTrue(laser.BeamActive, "시험의 전제: 빔이 켜졌다");
            for (int i = 0; i < 10; i++) { audio.Tick(.016f); laser.Tick(.016f); }
            Assert.AreEqual(1, audio.ActiveLoops(CombatSound.LaserBeam));
            Assert.AreEqual(1, audio.Played(CombatSound.LaserFireStart), "빔 루프가 시작될 때 한 번");
            Assert.AreEqual(1, audio.Requested(CombatSound.LaserFireStart), "루프가 이어지는 동안 더 요청하지 않는다");
            AudioSource voice = audio.LastOneShot(CombatSound.LaserFireStart);
            Assert.AreSame(world.Catalog.laserFireStart, voice.clip);
            Assert.AreEqual(world.Config.combatAudio.Get(CombatSound.LaserFireStart).volume, voice.volume, 1e-5f);
            Assert.That(voice.pitch, Is.InRange(1f - .03f - 1e-4f, 1f + .03f + 1e-4f));
            for (int i = 0; i < 60; i++) { audio.Tick(.016f); laser.Tick(.016f); }
            Assert.AreEqual(1, audio.Requested(CombatSound.LaserFireStart), "계속 켜져 있어도 한 번뿐");

            // 빔이 꺼졌다가 새로 켜지면 다시 한 번
            Vector3 home = target.TargetPosition;
            ((IDamageable)target).TakeDamage(1e9f);   // 표적이 격추돼 사라진다: 빔이 꺼진다
            for (int i = 0; i < 40; i++) { laser.Tick(.05f); audio.Tick(.05f); }
            Assert.IsFalse(laser.BeamActive); Assert.AreEqual(0, audio.ActiveLoops(CombatSound.LaserBeam), "표적이 없으면 빔도 루프도 꺼진다");
            Advance(10);
            ICombatTarget second = world.SpawnMeteor(MeteorSize.Large, home);
            Physics.SyncTransforms();
            ((Component)second).transform.position += home - second.TargetPosition; Physics.SyncTransforms();
            for (int i = 0; i < 80 && audio.ActiveLoops(CombatSound.LaserBeam) == 0; i++) { laser.Tick(.05f); audio.Tick(.05f); }   // 레이저가 표적을 다시 찾을 때까지 (찾는 간격은 레이저 설정)
            Assert.IsTrue(laser.BeamActive, "시험의 전제: 빔이 다시 켜졌다");
            for (int i = 0; i < 10; i++) { audio.Tick(.016f); laser.Tick(.016f); }
            Assert.AreEqual(2, audio.Played(CombatSound.LaserFireStart), "새 빔이 켜질 때 한 번 더");
        }

        [Test]
        public void TheLaserFireStartSound_FollowsTheEffectsVolume_AndIsSilentAtZero()
        {
            Create(c => { c.laser.range = 2000; foreach0(c); });
            Laser laser = SetUpFiringLaser(out ICombatTarget target);
            CombatAudio.SetUserVolume(.5f);
            laser.Tick(.01f);
            for (int i = 0; i < 6; i++) { audio.Tick(.016f); laser.Tick(.016f); }
            Assert.AreEqual(1, audio.Played(CombatSound.LaserFireStart));
            Assert.AreEqual(world.Config.combatAudio.Get(CombatSound.LaserFireStart).volume * .5f, audio.LastOneShot(CombatSound.LaserFireStart).volume, 1e-5f, "F10 효과음 음량이 곱해진다");
        }

        [Test]
        public void TheLaserFireStartSound_IsNotMadeWhenTheEffectsVolumeIsZero()
        {
            Create(c => { c.laser.range = 2000; foreach0(c); });
            Laser laser = SetUpFiringLaser(out ICombatTarget target);
            CombatAudio.SetUserVolume(0f);
            laser.Tick(.01f);
            for (int i = 0; i < 6; i++) { audio.Tick(.016f); laser.Tick(.016f); }
            Assert.AreEqual(0, audio.Played(CombatSound.LaserFireStart));
            Assert.AreEqual(0, audio.ActiveLoops(), "음량 0 에서는 루프도 켜지지 않는다");
        }

        // ── 권총 처치음 음높이 ──────────────────────────────

        [Test]
        public void TheJitteredPitch_StaysWithinFivePercent_VariesBetweenCalls_AndNeverTouchesTheGameRandom()
        {
            UnityEngine.Random.InitState(12345);
            UnityEngine.Random.State state = UnityEngine.Random.state;
            float min = 2f, max = 0f; var distinct = new HashSet<float>();
            for (int i = 0; i < 400; i++)
            {
                float pitch = CombatAudio.JitteredPitch(.05f);
                Assert.That(pitch, Is.InRange(.95f - 1e-5f, 1.05f + 1e-5f));
                min = Mathf.Min(min, pitch); max = Mathf.Max(max, pitch); distinct.Add(pitch);
            }
            Assert.Less(min, .97f); Assert.Greater(max, 1.03f, "흔들림이 실제로 범위를 넓게 쓴다");
            Assert.Greater(distinct.Count, 300);
            Assert.AreEqual(state, UnityEngine.Random.state, "게임 난수 수열은 그대로");
            Assert.AreEqual(1f, CombatAudio.JitteredPitch(0f), "0 이면 흔들림 없음");
        }
    }
}
