using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 9차 4단계: 효과음 음량 설정(F10 메뉴의 슬라이더 · 저장 · 기존 소리에도 곱해짐 · 배치), 프레임당 할당 0(재생기의 정상 상태 경로 전부), 실제 Game 씬에서의 연결(리스너 · 클립 로드 · 실제 프레임의 루프).
    /// 다른 시험은 재생기의 Tick 을 직접 부르지만 여기서는 실제 프레임의 LateUpdate 가 부르는지도 본다.
    /// </summary>
    public sealed class Phase9CombatAudioUiPlayTests
    {
        TestWorld world;
        CombatAudio audio;
        Transform listener;
        float savedScale;
        readonly List<string> keysToDelete = new List<string>();

        [SetUp] public void Setup() { savedScale = Time.timeScale; }

        [TearDown]
        public void Cleanup()
        {
            var prefs = world?.Gm?.Settings?.Preferences;
            if (prefs != null) { PlayerPrefs.DeleteKey(prefs.FlashKey); PlayerPrefs.DeleteKey(prefs.ShakeKey); PlayerPrefs.DeleteKey(prefs.MapRotationKey); PlayerPrefs.DeleteKey(prefs.EffectsKey); PlayerPrefs.Save(); }
            foreach (string key in keysToDelete) PlayerPrefs.DeleteKey(key);
            keysToDelete.Clear();
            world?.Dispose(); world = null; audio = null; listener = null;
            Time.timeScale = savedScale;
        }

        void Create(Action<GameConfig> tweak = null, bool withPlayer = false)
        {
            world = TestWorld.Create(c => { c.planet.rotationSpeedDeg = 0; tweak?.Invoke(c); }, withPlayer: withPlayer);
            audio = CombatAudio.Instance;
            Assert.IsNotNull(audio);
            audio.SetClock(3000d);
            var go = new GameObject("Test AudioListener"); AudioListener component = go.AddComponent<AudioListener>(); world.Track(go);
            go.transform.position = world.SurfacePoint(Vector3.up) + Vector3.up * 30f;
            listener = go.transform;
            audio.UseListener(component);   // 플레이어가 딸린 세계나 앞선 시험이 남긴 리스너가 있어도 이 리스너가 기준이다
        }

        // ── 설정 슬라이더 ───────────────────────────────

        [Test]
        public void TheEffectsSlider_StartsAtOneHundredPercent_ShowsItsPercent_AndDrivesTheLiveVolume()
        {
            Create(withPlayer: true); world.CreateCamera();
            var menu = world.Gm.Settings;
            menu.Open();
            Assert.IsNotNull(menu.EffectsSlider, "효과음 음량 슬라이더가 설정 메뉴에 있다");
            Assert.AreEqual(0f, menu.EffectsSlider.minValue); Assert.AreEqual(100f, menu.EffectsSlider.maxValue); Assert.IsTrue(menu.EffectsSlider.wholeNumbers);
            Assert.AreEqual(100f, menu.EffectsSlider.value); Assert.AreEqual(1f, CombatAudio.UserVolume);
            Text label = menu.Canvas.transform.Find("Settings/EffectsLabel").GetComponent<Text>();
            Assert.AreEqual("효과음 음량  100%", label.text);

            menu.EffectsSlider.value = 40;
            Assert.AreEqual(.4f, CombatAudio.UserVolume, 1e-6f); Assert.AreEqual(.4f, menu.Preferences.Effects, 1e-6f);
            Assert.AreEqual("효과음 음량  40%", label.text);
            Assert.IsTrue(audio.Play(CombatSound.MissileExplosion, listener.position + Vector3.right * 20f), Why(CombatSound.MissileExplosion));
            Assert.AreEqual(audio.Config.Get(CombatSound.MissileExplosion).volume * .4f, audio.LastOneShot(CombatSound.MissileExplosion).volume, 1e-5f, "새 소리의 음량에 곱해진다");

            // 울리는 중인 사이렌도 슬라이더를 움직이면 바로 따라간다 (기존 소리)
            NukeEffects fx = NukeEffects.Instance;
            Assert.AreEqual(world.Config.nukeFx.sirenVolume * .4f, fx.Siren.volume, 1e-5f);
            menu.EffectsSlider.value = 0;
            Assert.AreEqual(0f, CombatAudio.UserVolume); Assert.AreEqual(0f, fx.Siren.volume, 1e-6f, "0% 이면 사이렌도 0");
            audio.SetClock(3100d);
            Assert.IsFalse(audio.Play(CombatSound.MissileExplosion, listener.position + Vector3.right * 20f), "0% 이면 새 전투 소리를 만들지 않는다");
            menu.EffectsSlider.value = 100;
            Assert.AreEqual(1f, CombatAudio.UserVolume); Assert.AreEqual(world.Config.nukeFx.sirenVolume, fx.Siren.volume, 1e-5f);
            menu.Close();
        }

        [Test]
        public void TheEffectsVolume_IsSavedOnClose_RestoredNextTime_AndTheOtherSlidersKeepTheirOwnValues()
        {
            Create(withPlayer: true); world.CreateCamera();
            var menu = world.Gm.Settings;
            string prefix = menu.Preferences.EffectsKey.Substring(0, menu.Preferences.EffectsKey.Length - ".Effects".Length);
            menu.Open();
            menu.FlashSlider.value = 55; menu.EffectsSlider.value = 23;
            Assert.AreEqual(.55f, menu.Preferences.Flash, 1e-6f); Assert.AreEqual(.23f, menu.Preferences.Effects, 1e-6f);
            menu.Close();
            var reloaded = new EffectPreferences(world.Config.accessibility, prefix);
            Assert.AreEqual(.23f, reloaded.Effects, 1e-5f, "닫으면 저장돼 다음 실행에서도 그대로"); Assert.AreEqual(.55f, reloaded.Flash, 1e-5f);
            // 같은 접두사로 새로 시작한 설정 메뉴가 저장값을 쓴다 (다음 실행 흉내)
            var next = world.Gm.gameObject.AddComponent<SettingsMenu>();
            next.Init(world.Gm, prefix);
            Assert.AreEqual(.23f, next.Preferences.Effects, 1e-5f); Assert.AreEqual(.23f, CombatAudio.UserVolume, 1e-5f, "시작할 때 사용자 음량이 재생기에 밀려 들어간다");
            Object.DestroyImmediate(next);
        }

        [Test]
        public void TheSettingsPanel_HasNoOverlappingRows_StaysInsideItself_AndItsTextFits()
        {
            Create(withPlayer: true); world.CreateCamera();
            var menu = world.Gm.Settings; menu.Open();
            Canvas.ForceUpdateCanvases();
            var panel = (RectTransform)menu.Canvas.transform.Find("Settings");
            var names = new List<string> { "Title", "FlashLabel", "Flash", "ShakeLabel", "Shake", "EffectsLabel", "Effects", "Hint", "MapRotationInverted", "AltitudeHold", "Close" };   // 9차 6단계: 우주선 고도 유지 버튼도 패널 안 · 겹침 없음 검사에 넣는다
            if (DevTools.CompiledIn) names.Add("DevelopmentPlanetGrid");
            var rects = new List<(string name, Rect rect)>();
            Rect inside = WorldRect(panel);
            foreach (string name in names)
            {
                Transform t = panel.Find(name);
                Assert.IsNotNull(t, name + " 가 설정 패널에 있다");
                if (name == "DevelopmentPlanetGrid") Assert.IsTrue(t.gameObject.activeInHierarchy || menu.PlanetGridButton != null);
                Rect r = WorldRect((RectTransform)t);
                Assert.GreaterOrEqual(r.xMin, inside.xMin - .5f, name); Assert.LessOrEqual(r.xMax, inside.xMax + .5f, name);
                Assert.GreaterOrEqual(r.yMin, inside.yMin - .5f, name + " 아래"); Assert.LessOrEqual(r.yMax, inside.yMax + .5f, name + " 위");
                rects.Add((name, r));
            }
            for (int i = 0; i < rects.Count; i++)
                for (int k = i + 1; k < rects.Count; k++)
                {
                    // 슬라이더의 손잡이 영역은 자기 줄 안이라 서로 겹칠 수 있는 것은 제목 칸과 같은 줄의 글자 · 슬라이더 쌍뿐이다 (가로로 나란히)
                    Rect a = rects[i].rect, b = rects[k].rect;
                    bool overlap = a.xMin < b.xMax - .5f && b.xMin < a.xMax - .5f && a.yMin < b.yMax - .5f && b.yMin < a.yMax - .5f;
                    Assert.IsFalse(overlap, rects[i].name + " 와 " + rects[k].name + " 가 겹친다 (" + a + " / " + b + ")");
                }
            foreach (string label in new[] { "FlashLabel", "ShakeLabel", "EffectsLabel", "Hint" })
            {
                var text = panel.Find(label).GetComponent<Text>();
                Assert.LessOrEqual(text.preferredWidth, ((RectTransform)text.transform).rect.width + .5f, label + " 글자가 자기 상자 안에 들어간다: " + text.text);
            }
            menu.Close();
        }

        string Why(CombatSound kind) =>
            "state=" + world.Gm.State + " timeScale=" + Time.timeScale + " userVolume=" + CombatAudio.UserVolume + " hasListener=" + audio.HasListener + " listenerAt=" + audio.ListenerPosition + " testListenerAt=" + listener.position
            + " requested=" + audio.Requested(kind) + " played=" + audio.Played(kind) + " ignored=" + audio.Ignored(kind) + " noListener=" + audio.NoListener(kind) + " culled=" + audio.CulledFar(kind)
            + " cooldown=" + audio.Cooldown(kind) + " dropped=" + audio.Dropped(kind) + " missing=" + audio.MissingClip(kind);

        static Rect WorldRect(RectTransform rt)
        {
            var corners = new Vector3[4]; rt.GetWorldCorners(corners);
            return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
        }

        // ── 할당 0 ──────────────────────────────────────

        [Test]
        public void TheSteadyStatePaths_AllocateNothing_AndTheMeterSeesARealAllocation()
        {
            Create(c => { c.meteors[2].health = 1e6f; c.meteors[2].fallSpeed = 0f; });
            // 루프 후보 세 종류가 모두 있는 상태: 연사 중인 포탑 둘, 켜진 레이저, 날고 있는 미사일 둘
            Turret a = world.SpawnTurret(Vector3.up), b = world.SpawnTurret(world.Offset(Vector3.up, 15, Vector3.right));
            Laser laser = world.SpawnLaser(world.Offset(Vector3.up, 30, Vector3.left));
            world.PowerUp(a, b, laser);
            Meteor target = world.SpawnMeteor(MeteorSize.Large, a.transform.position + a.transform.up * 70f + a.transform.right * 40f);
            listener.position = a.transform.position + a.transform.up * 15f;
            for (int i = 0; i < 4; i++)
            {
                var go = new GameObject("Alloc test missile " + i); world.Track(go); go.transform.position = listener.position + Vector3.forward * (20f + 15f * i);
                go.AddComponent<Missile>().InitCombat(target, Vector3.up, world.Config.missileLauncher);
            }
            double clock = 3000d;
            for (int i = 0; i < 30; i++) { a.Tick(1f / 60f); b.Tick(1f / 60f); laser.Tick(1f / 60f); clock += 1f / 60f; audio.SetClock(clock); audio.Tick(1f / 60f); }
            Assert.Greater(a.ShotsFired, 0); Assert.IsTrue(laser.BeamActive);
            string loops = "state=" + world.Gm.State + " timeScale=" + Time.timeScale + " hasListener=" + audio.HasListener + " turretLoops=" + audio.ActiveLoops(CombatSound.TurretBurst)
                + " laserLoops=" + audio.ActiveLoops(CombatSound.LaserBeam) + " missileLoops=" + audio.ActiveLoops(CombatSound.MissileFlight) + " flying=" + Missile.Active.Count + " burstUntil=" + a.AudioBurstUntil + " clock=" + clock;
            Assert.AreEqual(1, audio.ActiveLoops(CombatSound.LaserBeam), loops); Assert.GreaterOrEqual(audio.ActiveLoops(CombatSound.TurretBurst), 1, loops); Assert.AreEqual(3, audio.ActiveLoops(CombatSound.MissileFlight), "시험의 전제: 세 종류의 루프가 모두 돈다: " + loops);

            // 루프 중재 + 보이스 위치 갱신 + 페이드 (매 프레임)
            Assert.AreEqual(0L, HudAllocationPlayTests.MeasureMinBytes(1000, () => { a.AudioBurstUntil = clock + 5; audio.Tick(1f / 60f); }), "Tick: 연사 · 빔 · 비행 루프 후보를 모으고 고르고 따라가는 정상 상태 할당 0");

            // 순간음: 시작 경로 (시계를 앞으로 보내 매번 빈 보이스에서 시작) · 거리 컷 · 간격 · 상한 · 밀어내기
            Vector3 near = listener.position + Vector3.right * 10f, far = listener.position + Vector3.right * 4000f;
            Assert.AreEqual(0L, HudAllocationPlayTests.MeasureMinBytes(1000, () => { clock += .5; audio.SetClock(clock); audio.Play(CombatSound.MissileExplosion, near); }), "순간음 시작 경로 할당 0");
            int culledBefore = audio.CulledFar(CombatSound.MissileExplosion), cooldownBefore = audio.Cooldown(CombatSound.LaserHit);
            Assert.AreEqual(0L, HudAllocationPlayTests.MeasureMinBytes(1000, () =>
            {
                clock += .5; audio.SetClock(clock);
                audio.Play(CombatSound.MissileExplosion, far); audio.Play(CombatSound.LaserHit, near); audio.Play(CombatSound.LaserHit, near);   // 둘째 레이저 명중은 같은 세기라 간격에 막힌다
            }), "거리 컷 · 최소 간격 경로 할당 0");
            Assert.Greater(audio.CulledFar(CombatSound.MissileExplosion), culledBefore, "시험의 전제: 거리 컷 경로를 지났다");
            Assert.Greater(audio.Cooldown(CombatSound.LaserHit), cooldownBefore, "시험의 전제: 최소 간격 경로를 지났다");

            int droppedBefore = audio.Dropped(CombatSound.PistolShot);
            Vector3 pistolAt = listener.position + Vector3.right * 2f;
            Assert.AreEqual(0L, HudAllocationPlayTests.MeasureMinBytes(1000, () =>
            {
                for (int k = 0; k < 3; k++) audio.Play(CombatSound.PistolShot, pistolAt);   // 간격이 없는 소리: 상한(2)에 걸려 같은 세기는 버린다
            }), "상한 경로 할당 0");
            Assert.Greater(audio.Dropped(CombatSound.PistolShot), droppedBefore, "시험의 전제: 상한 경로를 지났다");

            int stolenBefore = audio.Stolen(CombatSound.PistolShot);
            Vector3 pistolFar = listener.position + Vector3.right * 200f, pistolNear = listener.position + Vector3.right * 2f;
            Assert.AreEqual(0L, HudAllocationPlayTests.MeasureMinBytes(1000, () =>
            {
                clock += 1; audio.SetClock(clock);   // 앞선 권총 소리가 모두 끝난 뒤 먼 소리 둘로 상한을 채우고 가까운 소리가 밀어낸다
                audio.Play(CombatSound.PistolShot, pistolFar); audio.Play(CombatSound.PistolShot, pistolFar); audio.Play(CombatSound.PistolShot, pistolNear);
            }), "밀어내기 경로 할당 0");
            Assert.Greater(audio.Stolen(CombatSound.PistolShot), stolenBefore, "시험의 전제: 밀어내기 경로를 지났다");

            // 무기 쪽 입구 (스침 판정 · 명중 · 발사)
            Vector3 from = listener.position + Vector3.forward * -50f + Vector3.right * 3f, to = listener.position + Vector3.forward * 50f + Vector3.right * 3f;
            Assert.AreEqual(0L, HudAllocationPlayTests.MeasureMinBytes(1000, () =>
            {
                clock += .3; audio.SetClock(clock);
                CombatAudio.Whiz(from, to, ShotOwner.Enemy); CombatAudio.Hit(HitWeapon.Turret, near); CombatAudio.Hit(HitWeapon.Laser, near); CombatAudio.Hit(HitWeapon.Missile, near);
                CombatAudio.MissileLaunch(near); CombatAudio.PistolShot(near); CombatAudio.EnemyShot(near); CombatAudio.NoteTurretShot(a);
            }), "스침 · 명중 · 발사 입구 할당 0");

            // 설정 음량 바꾸기
            Assert.AreEqual(0L, HudAllocationPlayTests.MeasureMinBytes(1000, () => { CombatAudio.SetUserVolume(.5f); CombatAudio.SetUserVolume(1f); }), "음량 설정 할당 0");

            // 양성 대조: 측정 도구가 실제 할당은 잡는다 (0 이 아무것도 증명하지 못하는 상태가 아니다)
            object sink = null;
            Assert.Greater(HudAllocationPlayTests.MeasureMinBytes(1000, () => { sink = new object[32]; }), 0L, "알려진 할당은 잡힌다");
            Assert.IsNotNull(sink);
        }

        // ── 실제 Game 씬 ────────────────────────────────

        [UnityTest, Timeout(300000)]
        public IEnumerator InTheRealGameScene_TheListenerIsFound_TheClipsAreLoaded_AndTheFiringLoopRunsOnRealFrames()
        {
#if UNITY_EDITOR
            var input = new FakeInput(); GameInput.Source = input;
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            Scene gameScene = SceneManager.GetActiveScene();
            yield return null;
            GameManager gm = GameManager.Instance;
            Assert.IsNotNull(gm);
            GameInput.Source = input; gm.Dev.LockForAutomation(); gm.CursorLockEnabled = false;
            gm.Waves.Running = false; gm.Enemies.Running = false; gm.Invasions.Running = false;
            CombatAudio ca = CombatAudio.Instance;
            Assert.IsNotNull(ca, "실제 씬에서도 재생기가 만들어진다"); Assert.IsTrue(ca.Ready);
            Assert.IsTrue(ca.HasListener, "씬의 Main Camera 의 AudioListener 를 찾았다");
            Assert.AreEqual(gm.Config.combatAudio.oneShotVoices, ca.OneShotVoiceCount); Assert.AreEqual(gm.Config.combatAudio.loopVoices, ca.LoopVoiceCount);
            for (int i = 0; i < CombatAudioConfig.SoundCount; i++) Assert.IsNotNull(ca.ClipOf((CombatSound)i), "씬에 실린 클립: " + (CombatSound)i);
            // 클립 데이터가 미리 올라와 첫 재생에서 멈칫하지 않는다
            for (int frame = 0; frame < 120; frame++)
            {
                bool all = true;
                for (int i = 0; i < CombatAudioConfig.SoundCount; i++) if (ca.ClipOf((CombatSound)i).loadState != AudioDataLoadState.Loaded) all = false;
                if (all) break;
                yield return null;
            }
            for (int i = 0; i < CombatAudioConfig.SoundCount; i++) Assert.AreEqual(AudioDataLoadState.Loaded, ca.ClipOf((CombatSound)i).loadState, "클립 로드: " + (CombatSound)i);

            // 실제 프레임(LateUpdate)이 루프를 켜고, 쏘기를 멈추면(실시간 0.25초 + 페이드) 끈다
            GameObject prefab = gm.Catalog.GetBuildingPrefab(BuildingKind.Turret, 1);
            Assert.IsNotNull(prefab);
            Vector3 place = gm.Player != null ? gm.Player.transform.position + gm.Player.transform.forward * 8f : ca.ListenerPosition + Vector3.forward * 8f;
            GameObject turretGo = Object.Instantiate(prefab, place, Quaternion.identity);
            Turret turret = turretGo.GetComponent<Turret>();
            try
            {
                CombatAudio.NoteTurretShot(turret);
                for (int frame = 0; frame < 30 && ca.ActiveLoops(CombatSound.TurretBurst) == 0; frame++) yield return null;
                Assert.AreEqual(1, ca.ActiveLoops(CombatSound.TurretBurst), "실제 프레임에서 연사 루프가 켜졌다 (LateUpdate -> Tick)");
                double deadline = Time.realtimeSinceStartupAsDouble + 3.0;
                while (ca.ActiveLoops() > 0 && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                Assert.AreEqual(0, ca.ActiveLoops(), "쏘기를 멈추면 실시간 0.25초 뒤 줄어 꺼진다");
            }
            finally
            {
                if (turretGo != null) Object.DestroyImmediate(turretGo);
            }
            // 뒤따르는 시험이 이 씬의 리스너 · 게임 관리자를 만나지 않게 빈 씬으로 바꾸고 불러온 씬을 내린다 (실제 씬을 '단일'로 불러오면 남는다)
            Scene empty = SceneManager.CreateScene("Phase9CombatAudioEmpty");
            SceneManager.SetActiveScene(empty);
            yield return SceneManager.UnloadSceneAsync(gameScene);
            yield return null;
            Assert.IsNull(UnityEngine.Object.FindAnyObjectByType<AudioListener>(), "실제 씬을 내린 뒤에는 리스너가 남지 않는다");
            GameInput.ResetToDevice();
#else
            Assert.Fail("이 시험은 에디터 실행이 필요하다."); yield break;
#endif
        }
    }
}
