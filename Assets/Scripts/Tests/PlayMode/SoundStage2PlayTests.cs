using System;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 소리-2단계: 새 사건의 소리 8개(플레이어 피격 · 보호막 접촉 · 운석 격추 · 철거 · UI 거부 · 자원 획득 · 운석 경보 · 추출기 가동)가
    /// 실제 사건이 일어나는 곳에서 한 번씩만 나고, 같은 소리의 동시 재생 상한 · 최소 간격이 짧은 시간의 반복을 막는지 확인한다.
    /// 2D 소리(피격 · UI 거부 · 자원 획득 · 경보)는 리스너가 아무리 멀리 있어도 평면 소리로 나고, 3D 소리는 사건의 자리에서 난다.
    /// 오디오 장치가 없는 배치 모드에서도 같은 결과가 나오도록 재생기의 카운터와 보이스 필드로 판정한다.
    /// </summary>
    public sealed class SoundStage2PlayTests
    {
        TestWorld world;
        GatherTestRig rig;
        CombatAudio audio;
        Transform listener;
        double clock;

        [TearDown]
        public void Cleanup()
        {
            Time.timeScale = 1f;
            CombatAudio.SetUserVolume(1f);
            rig?.Dispose(); rig = null;
            world?.Dispose(); world = null; audio = null; listener = null;
        }

        void Setup(TestWorld created)
        {
            world = created;
            AttachAudio(world);
        }

        void AttachAudio(TestWorld w)
        {
            audio = CombatAudio.Instance;
            Assert.IsNotNull(audio);
            clock = 5000d; audio.SetClock(clock);
            var go = new GameObject("Test AudioListener"); AudioListener component = go.AddComponent<AudioListener>(); w.Track(go);
            go.transform.position = w.SurfacePoint(Vector3.up) + Vector3.up * 30f;
            listener = go.transform;
            audio.UseListener(component);
            Assert.IsTrue(audio.HasListener);
        }

        void Create(Action<GameConfig> tweak = null, bool withPlayer = false)
        {
            Setup(TestWorld.Create(c =>
            {
                c.planet.rotationSpeedDeg = 0;
                c.detection.baseAltitude = 5000; c.detection.maxAltitude = 7500;
                c.meteors[0].health = c.meteors[1].health = c.meteors[2].health = 10000;
                c.meteors[0].fallSpeed = c.meteors[1].fallSpeed = c.meteors[2].fallSpeed = 0;
                tweak?.Invoke(c);
            }, withPlayer: withPlayer));
        }

        void Advance(double seconds) { clock += seconds; audio.SetClock(clock); }

        // ── 2D 소리: 위치 없이 평면으로 ──────────────────────

        [Test]
        public void TheFlatSounds_PlayAsTwoDimensionalSounds_NoMatterHowFarTheRequestedPlaceIs_AndAPooledVoiceIsResetToThreeDimensionsWhenReused()
        {
            Create();
            foreach (CombatSound kind in new[] { CombatSound.PlayerHurt, CombatSound.UiDeny, CombatSound.Pickup, CombatSound.MeteorWarning })
            {
                Assert.IsTrue(CombatAudio.IsFlat(kind), kind + " 는 2D");
                Assert.IsTrue(audio.Play(kind, listener.position + Vector3.right * 90000f), kind + ": 아무리 먼 자리를 줘도 난다 (2D 는 자리가 없다)");
                AudioSource voice = audio.LastOneShot(kind);
                Assert.AreEqual(0f, voice.spatialBlend, kind + ": 평면 소리");
                Assert.AreEqual(0f, Vector3.Distance(voice.transform.position, listener.position), .01f);
                Assert.AreEqual(0, audio.CulledFar(kind));
                Advance(10);
            }
            foreach (CombatSound kind in new[] { CombatSound.ShieldHit, CombatSound.MeteorShotDown, CombatSound.Demolish, CombatSound.ExtractorHum })
                Assert.IsFalse(CombatAudio.IsFlat(kind), kind + " 는 3D");
            // 풀의 보이스는 종류가 바뀌며 재사용된다: 2D 로 쓰이던 보이스가 3D 소리를 낼 때 다시 3D 가 되어야 한다
            for (int round = 0; round < 3; round++)
            {
                for (int i = 0; i < 6; i++)
                {
                    audio.Play(CombatSound.MeteorShotDown, listener.position + Vector3.right * (20f + i * 5f));
                    audio.Play(CombatSound.UiDeny, Vector3.zero);
                    Advance(.5);
                }
                for (int v = 0; v < audio.OneShotVoiceCount; v++)
                    if (audio.OneShotBusy(v))
                        Assert.AreEqual(CombatAudio.IsFlat(audio.OneShotKind(v)) ? 0f : 1f, audio.OneShotSource(v).spatialBlend, "보이스 " + v + " (" + audio.OneShotKind(v) + ")");
                Advance(10);
            }
        }

        [Test]
        public void TheClipsAreConnected_AndTheUnchosenSlotsStayEmpty()
        {
            Create();
            var c = world.Catalog;
            Assert.AreSame(c.playerHurt, audio.ClipOf(CombatSound.PlayerHurt)); Assert.AreSame(c.shieldHit, audio.ClipOf(CombatSound.ShieldHit));
            Assert.AreSame(c.meteorShotDown, audio.ClipOf(CombatSound.MeteorShotDown)); Assert.AreSame(c.demolish, audio.ClipOf(CombatSound.Demolish));
            Assert.AreSame(c.uiDeny, audio.ClipOf(CombatSound.UiDeny)); Assert.AreSame(c.pickup, audio.ClipOf(CombatSound.Pickup));
            Assert.AreSame(c.meteorWarning, audio.ClipOf(CombatSound.MeteorWarning)); Assert.AreSame(c.extractorHumLoop, audio.ClipOf(CombatSound.ExtractorHum));
            for (int i = 13; i <= 20; i++) Assert.IsNotNull(audio.ClipOf((CombatSound)i), "클립: " + (CombatSound)i);
            Assert.IsNull(c.buildingHit); Assert.IsNull(c.buildDone); Assert.IsNull(c.uiClick, "고르지 않은 자리 셋은 비어 있다 (소리 없음)");
        }

        // ── 반복 상한 · 최소 간격 ────────────────────────────

        [Test]
        public void ARapidRepeat_IsCappedByTheMinimumInterval_AndTheVoiceLimit_ForEveryNewSound()
        {
            Create();
            Vector3 near = listener.position + Vector3.right * 20f;
            // UI 거부: 연타해도 .15초 간격, 동시 둘
            for (int i = 0; i < 10; i++) audio.Play(CombatSound.UiDeny, Vector3.zero);
            Assert.AreEqual(1, audio.Played(CombatSound.UiDeny)); Assert.AreEqual(9, audio.Cooldown(CombatSound.UiDeny));
            Advance(.2); Assert.IsTrue(audio.Play(CombatSound.UiDeny, Vector3.zero), "간격이 지나면 다시 난다 (앞 소리가 아직 울려도 둘까지 겹친다)");
            Assert.LessOrEqual(audio.ActiveOneShotsOf(CombatSound.UiDeny), 2, "동시에 둘까지");
            Advance(10);
            // 플레이어 피격: .3초 간격
            for (int i = 0; i < 6; i++) { audio.Play(CombatSound.PlayerHurt, Vector3.zero); Advance(.05); }
            Assert.AreEqual(1, audio.Played(CombatSound.PlayerHurt), ".3초 안의 연속 피해는 소리 한 번");
            Advance(.3); Assert.IsTrue(audio.Play(CombatSound.PlayerHurt, Vector3.zero));
            Advance(10);
            // 자원 획득: .08초 간격, 동시 둘
            Assert.IsTrue(audio.Play(CombatSound.Pickup, Vector3.zero)); Advance(.1);
            Assert.IsTrue(audio.Play(CombatSound.Pickup, Vector3.zero)); Advance(.1);
            Assert.IsFalse(audio.Play(CombatSound.Pickup, Vector3.zero), "0.27초 소리가 아직 울리는 동안 셋째는 상한에 걸린다");
            Assert.AreEqual(1, audio.Dropped(CombatSound.Pickup)); Assert.AreEqual(2, audio.ActiveOneShotsOf(CombatSound.Pickup));
            Advance(10);
            // 운석 격추: .08초 간격, 동시 셋 (웨이브가 한꺼번에 격추돼도 셋까지)
            for (int i = 0; i < 12; i++) { audio.Play(CombatSound.MeteorShotDown, near + Vector3.forward * i); Advance(.1); }
            Assert.LessOrEqual(audio.ActiveOneShotsOf(CombatSound.MeteorShotDown), 3, "같은 소리 동시 상한 3");
            Assert.Greater(audio.Dropped(CombatSound.MeteorShotDown) + audio.Stolen(CombatSound.MeteorShotDown), 0, "넘치는 요청은 버려지거나 가까운 것에 밀려난다");
            Advance(10);
            // 보호막 접촉 · 철거: 동시 둘
            for (int i = 0; i < 8; i++) audio.Play(CombatSound.ShieldHit, near + Vector3.forward * (30 + i));
            Assert.LessOrEqual(audio.ActiveOneShotsOf(CombatSound.ShieldHit), 2);
            for (int i = 0; i < 8; i++) { audio.Play(CombatSound.Demolish, near); Advance(.25); }
            Assert.LessOrEqual(audio.ActiveOneShotsOf(CombatSound.Demolish), 2);
        }

        [Test]
        public void TheNewSounds_FollowTheEffectsVolume_AndAreSilentAtZero()
        {
            Create();
            CombatAudio.SetUserVolume(.5f);
            Assert.IsTrue(audio.Play(CombatSound.UiDeny, Vector3.zero));
            Assert.AreEqual(world.Config.combatAudio.Get(CombatSound.UiDeny).volume * .5f, audio.LastOneShot(CombatSound.UiDeny).volume, 1e-5f);
            CombatAudio.SetUserVolume(0f);
            Advance(5);
            foreach (CombatSound kind in new[] { CombatSound.PlayerHurt, CombatSound.ShieldHit, CombatSound.MeteorShotDown, CombatSound.Demolish, CombatSound.UiDeny, CombatSound.Pickup })
            { Assert.IsFalse(audio.Play(kind, listener.position + Vector3.right * 5f), kind.ToString()); Assert.AreEqual(1, audio.Ignored(kind), kind + " 음량 0 은 무시"); }
        }

        // ── 플레이어 피격 ──────────────────────────────────

        [Test]
        public void ThePlayerHurtSound_PlaysOncePerRealHit_NotForZeroDamage_AndTheKillingBlowStillSounds()
        {
            Create(withPlayer: true);
            PlayerHealth health = world.Gm.PlayerHealth;
            float before = health.HitPoints;
            health.TakeHit(0f);
            Assert.AreEqual(0, audio.Requested(CombatSound.PlayerHurt), "피해 0 은 소리 없음");
            health.TakeHit(10f);
            Assert.AreEqual(before - 10f, health.HitPoints, 1e-4f);
            Assert.AreEqual(1, audio.Requested(CombatSound.PlayerHurt)); Assert.AreEqual(1, audio.Played(CombatSound.PlayerHurt));
            Assert.AreSame(world.Catalog.playerHurt, audio.LastOneShot(CombatSound.PlayerHurt).clip); Assert.AreEqual(0f, audio.LastOneShot(CombatSound.PlayerHurt).spatialBlend);
            health.TakeHit(10f);   // 같은 순간의 두 번째 피해: 요청은 하나 더 가지만 .3초 간격이 소리를 막는다
            Assert.AreEqual(2, audio.Requested(CombatSound.PlayerHurt)); Assert.AreEqual(1, audio.Played(CombatSound.PlayerHurt)); Assert.AreEqual(1, audio.Cooldown(CombatSound.PlayerHurt));
            Advance(1);
            health.TakeHit(100000f);   // 죽이는 한 방도 맞은 것이다
            Assert.IsTrue(health.IsDead);
            Assert.AreEqual(2, audio.Played(CombatSound.PlayerHurt));
            Advance(1);
            health.TakeHit(10f);       // 이미 죽은 플레이어는 맞지 않는다
            Assert.AreEqual(3, audio.Requested(CombatSound.PlayerHurt), "죽은 뒤에는 요청도 없다");
        }

        // ── 보호막 접촉 · 운석 격추 ─────────────────────────

        [Test]
        public void TheShieldHitSound_PlaysAtTheContactPoint_OncePerDomeContact()
        {
            Create();
            ShieldGenerator shield = world.SpawnShield(Vector3.up);
            world.PowerUp(shield);
            Vector3 center = shield.transform.position;
            Meteor meteor = world.SpawnMeteor(MeteorSize.Small, center + Vector3.up * 400f);
            meteor.SetHealthAfterShield(1f);   // 돔이 한 번에 막을 수 있게 체력을 낮춘다
            listener.position = center + Vector3.up * 60f;
            Assert.IsTrue(shield.IsActive, "시험의 전제: 돔이 켜져 있다");
            Assert.AreEqual(0, audio.Requested(CombatSound.ShieldHit));
            Assert.IsTrue(ShieldGenerator.Intercept(meteor, center + Vector3.up * 400f, center, Quaternion.identity), "돔이 운석을 처리했다");
            Assert.AreEqual(1, audio.Requested(CombatSound.ShieldHit), "접촉 한 번 = 소리 요청 한 번");
            Assert.AreEqual(1, audio.Played(CombatSound.ShieldHit));
            AudioSource voice = audio.LastOneShot(CombatSound.ShieldHit);
            Assert.AreSame(world.Catalog.shieldHit, voice.clip);
            Assert.AreEqual(0f, Vector3.Distance(shield.LastHitPoint, voice.transform.position), .05f, "막은 접촉점에서 난다");
            Assert.AreEqual(1f, voice.spatialBlend);
        }

        [Test]
        public void TheMeteorShotDownSound_PlaysWhereItBurst_OnlyForARealShotDown()
        {
            Create();
            Vector3 at = listener.position + Vector3.right * 40f;
            Meteor shot = world.SpawnMeteor(MeteorSize.Large, at);
            Vector3 place = shot.transform.position;
            ((IDamageable)shot).TakeDamage(1e9f);
            Assert.AreEqual(1, audio.Requested(CombatSound.MeteorShotDown)); Assert.AreEqual(1, audio.Played(CombatSound.MeteorShotDown));
            AudioSource voice = audio.LastOneShot(CombatSound.MeteorShotDown);
            Assert.AreSame(world.Catalog.meteorShotDown, voice.clip);
            Assert.AreEqual(0f, Vector3.Distance(place, voice.transform.position), .05f, "운석이 터진 자리에서 난다");
            Assert.AreEqual(1, world.Gm.Stats.MeteorsShotDown);
            ((IDamageable)shot).TakeDamage(10f);   // 이미 격추된 운석은 다시 소리를 내지 않는다
            Assert.AreEqual(1, audio.Requested(CombatSound.MeteorShotDown));

            Advance(5);
            world.SpawnMeteor(MeteorSize.Large, at + Vector3.forward * 20f).Vaporize();   // 조용한 증발: 이펙트도 소리도 없다
            Meteor absorbed = world.SpawnMeteor(MeteorSize.Large, at + Vector3.forward * 40f);
            absorbed.AbsorbedByShield(absorbed.transform.position);                        // 보호막 흡수는 격추가 아니다
            Assert.AreEqual(1, audio.Requested(CombatSound.MeteorShotDown), "증발 · 흡수는 격추 소리가 아니다");
        }

        // ── 철거 · UI 거부 ─────────────────────────────────

        [Test]
        public void TheDemolishSound_PlaysAtTheDemolishedBuilding_OnlyWhenTheDemolitionSucceeds()
        {
            Create(withPlayer: true);
            Building turret = world.SpawnTurret(Vector3.up);
            Vector3 place = turret.transform.position;
            Headquarters hq = world.Gm.Headquarters != null ? world.Gm.Headquarters : world.SpawnHeadquarters(Vector3.down);
            Assert.IsFalse(world.Gm.Buildings.TryDemolish(hq, out string refusal), "본부는 철거할 수 없다"); Assert.AreEqual(Headquarters.CannotDemolishMessage, refusal);
            Assert.AreEqual(0, audio.Requested(CombatSound.Demolish), "거절된 철거는 철거 소리가 없다");
            Assert.IsTrue(world.Gm.Buildings.TryDemolish(turret, out string message), message);
            Assert.AreEqual(1, audio.Requested(CombatSound.Demolish)); Assert.AreEqual(1, audio.Played(CombatSound.Demolish));
            AudioSource voice = audio.LastOneShot(CombatSound.Demolish);
            Assert.AreSame(world.Catalog.demolish, voice.clip);
            Assert.AreEqual(0f, Vector3.Distance(place, voice.transform.position), .05f, "철거한 건물이 있던 자리에서 난다");
        }

        [Test]
        public void TheDenySound_PlaysOnceWithTheToast_ForARefusedDemolition_AndForAnExplicitDenial()
        {
            Create(withPlayer: true);
            var interactor = world.Gm.Player.GetComponent<PlayerInteractor>();
            Assert.IsNotNull(interactor);
            Headquarters hq = world.Gm.Headquarters != null ? world.Gm.Headquarters : world.SpawnHeadquarters(Vector3.down);
            Assert.AreEqual(0, audio.Requested(CombatSound.UiDeny));
            interactor.StepDemolish(.1f, true, true, hq);   // 본부를 누르면 철거할 수 없다는 사유가 한 번 뜬다
            Assert.AreEqual(Headquarters.CannotDemolishMessage, world.Gm.ToastText);
            Assert.AreEqual(1, audio.Requested(CombatSound.UiDeny), "거절 안내마다 한 번");
            Assert.AreEqual(1, audio.Played(CombatSound.UiDeny));
            Assert.AreSame(world.Catalog.uiDeny, audio.LastOneShot(CombatSound.UiDeny).clip);
            interactor.StepDemolish(.1f, true, true, hq);   // 키를 계속 누르고 있어도 다시 알리지 않는다 (기존 규칙)
            Assert.AreEqual(1, audio.Requested(CombatSound.UiDeny));
            world.Gm.ToastDenied("자원이 부족합니다");
            Assert.AreEqual("자원이 부족합니다", world.Gm.ToastText); Assert.AreEqual(2, audio.Requested(CombatSound.UiDeny));
            world.Gm.Toast("건설 완료");
            Assert.AreEqual(2, audio.Requested(CombatSound.UiDeny), "그냥 알림(Toast)은 거부 소리가 없다");
        }

        // ── 자원 획득 ──────────────────────────────────────

        [Test]
        public void ThePickupSound_PlaysOncePerCompletedGather()
        {
            rig = new GatherTestRig(ResourceKind.Ore);
            AttachAudio(rig.World);
            ResourceConfig cfg = rig.Gm.Config.resources;
            rig.StartHold();
            rig.Gather.Step(cfg.oreGatherSeconds - .01f);
            Assert.AreEqual(0, audio.Requested(CombatSound.Pickup), "채집이 끝나기 전에는 소리가 없다");
            rig.Gather.Step(.01f);
            Assert.AreEqual(1, audio.Requested(CombatSound.Pickup)); Assert.AreEqual(1, audio.Played(CombatSound.Pickup));
            Assert.AreSame(rig.World.Catalog.pickup, audio.LastOneShot(CombatSound.Pickup).clip); Assert.AreEqual(0f, audio.LastOneShot(CombatSound.Pickup).spatialBlend);
            rig.Gather.Step(.2f);
            Assert.AreEqual(1, audio.Requested(CombatSound.Pickup), "다음 채집이 끝나기 전에는 더 나지 않는다");
        }

        // ── 운석 경보: 입구만 있다 ───────────────────────────

        [Test]
        public void TheMeteorWarningSound_HasAnEntryPointAndAClip_ButNothingCallsItYet()
        {
            Create();
            Assert.AreEqual(0, audio.Requested(CombatSound.MeteorWarning), "호출할 사건이 정해지지 않았다: 게임 규칙 어디서도 부르지 않는다");
            CombatAudio.MeteorWarning();
            Assert.AreEqual(1, audio.Played(CombatSound.MeteorWarning));
            Assert.AreSame(world.Catalog.meteorWarning, audio.LastOneShot(CombatSound.MeteorWarning).clip);
            Assert.AreEqual(0f, audio.LastOneShot(CombatSound.MeteorWarning).spatialBlend);
        }

        // ── 추출기 가동 루프 ───────────────────────────────

        [Test]
        public void TheExtractorHum_RunsOnlyWhileTheExtractorIsPowered_NearTheListener_AndAtMostTwoAtOnce()
        {
            Create();
            Extractor lone = world.SpawnExtractor(world.Offset(Vector3.up, 20f, Vector3.right));
            for (int i = 0; i < 6; i++) audio.Tick(.05f);
            Assert.AreEqual(lone.PowerSatisfaction > 0f ? 1 : 0, audio.ActiveLoops(CombatSound.ExtractorHum), "가동(전력 충족률 > 0) 여부를 그대로 따른다");

            // 전력을 받는 추출기 넷: 가까운 둘만 울린다
            var machines = new Building[4];
            for (int i = 0; i < machines.Length; i++) machines[i] = world.SpawnExtractor(world.Offset(Vector3.up, 10f + 8f * i, Vector3.forward));
            world.PowerUp(machines[0], machines[1]); world.PowerUp(machines[2], machines[3]);   // 전원은 둘씩 (전선 용량)
            foreach (Building m in machines) Assert.Greater(m.PowerSatisfaction, 0f, "시험의 전제: 전력을 받는다");
            for (int i = 0; i < 12; i++) audio.Tick(.05f);
            Assert.AreEqual(2, audio.ActiveLoops(CombatSound.ExtractorHum), "추출기 가동 루프는 가까운 둘까지");
            for (int v = 0; v < audio.LoopVoiceCount; v++)
                if (audio.LoopActive(v) && audio.LoopKind(v) == CombatSound.ExtractorHum)
                {
                    Assert.AreSame(world.Catalog.extractorHumLoop, audio.LoopSource(v).clip); Assert.IsTrue(audio.LoopSource(v).loop);
                    Assert.AreEqual(1f, audio.LoopSource(v).spatialBlend, "3D");
                    Assert.Greater(audio.LoopLevel(v), 0f, "페이드로 켜졌다");
                }

            // 리스너가 120m 밖으로 멀어지면 루프가 꺼진다
            listener.position += Vector3.right * 900f;
            for (int i = 0; i < 40; i++) audio.Tick(.05f);
            Assert.AreEqual(0, audio.ActiveLoops(CombatSound.ExtractorHum), "120m 밖의 추출기는 들리지 않는다");
            // 효과음 0% 에서는 루프가 켜지지 않는다
            listener.position -= Vector3.right * 900f;
            CombatAudio.SetUserVolume(0f);
            for (int i = 0; i < 20; i++) audio.Tick(.05f);
            Assert.AreEqual(0, audio.ActiveLoops(CombatSound.ExtractorHum));
        }
    }
}
