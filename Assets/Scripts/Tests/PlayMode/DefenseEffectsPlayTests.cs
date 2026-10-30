using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>3차 4단계: 전투 수치와 분리된 포탑 섬광/예광, 공중 격추 파티클과 기존 빔/미사일 궤적의 검증.</summary>
    public class DefenseEffectsPlayTests
    {
        TestWorld world;
        float savedCaptureDelta;
        bool captureChanged;

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            world?.Dispose();
            world = null;
            if (captureChanged) Time.captureDeltaTime = savedCaptureDelta;
            captureChanged = false;
            yield return GameSceneDecor.UnloadGameScene();
        }

        [Test]
        public void DefenseFlash_FollowsTheMuzzle_AndRecycles_WhilePistolTracerKeepsItsSettings()
        {
            world = TestWorld.Create();
            FxRunner fx = FxRunner.Instance;
            FxConfig cfg = world.Config.fx;
            Turret turret = world.SpawnTurret(Vector3.up);
            Transform muzzle = turret.Muzzles[0];
            Vector3 to = muzzle.position + muzzle.forward * 100f;
            fx.Tracer(muzzle.position, to);
            fx.DefenseShot(muzzle.position, to, muzzle);
            LineRenderer[] lines = fx.GetComponentsInChildren<LineRenderer>();
            Assert.AreEqual(2, lines.Length);
            Assert.That(lines.Select(l => l.widthMultiplier), Is.EquivalentTo(new[] { cfg.tracerWidth, cfg.defenseTracerWidth }));
            ParticleSystem flash = fx.GetComponentsInChildren<ParticleSystem>().Single(p => p.name == "MuzzleFlash");
            Assert.AreEqual(cfg.muzzleFlashParticles, flash.particleCount);
            Assert.AreEqual(ParticleSystemSimulationSpace.Local, flash.main.simulationSpace);
            Material shared = world.Catalog.spaceshipPrefab.GetComponentInChildren<ParticleSystemRenderer>(true).sharedMaterial;
            Assert.AreSame(shared, flash.GetComponent<ParticleSystemRenderer>().sharedMaterial, "이미 있는 우주선 소프트 파티클 재질 재사용");
            turret.transform.position += Vector3.right * 2f;
            fx.Tick(0f);
            Assert.Less(Vector3.Distance(muzzle.position, flash.transform.position), 1e-4f, "지표가 움직여도 섬광은 포구에 붙는다");
            fx.Tick(Mathf.Max(cfg.defenseTracerSeconds, Mathf.Max(cfg.tracerSeconds, cfg.muzzleFlashSeconds)) + 0.01f);
            Assert.IsFalse(flash.gameObject.activeSelf);
            fx.DefenseShot(muzzle.position, to, muzzle);
            Assert.AreEqual(1, fx.GetComponentsInChildren<ParticleSystem>(true).Count(p => p.name == "MuzzleFlash"), "두 번째 발사는 기존 파티클 재사용");
            Assert.AreEqual(2, fx.MuzzleFlashesEmitted);
            Metric.Log($"방어 예광 폭 {cfg.defenseTracerWidth}m/시간 {cfg.defenseTracerSeconds}s, 권총 {cfg.tracerWidth}m/{cfg.tracerSeconds}s 유지, 총구 섬광 {cfg.muzzleFlashParticles}개·{cfg.muzzleFlashSeconds}s·포구 추적/풀 재사용 확인");
        }

        [TestCase(MeteorSize.Small)]
        [TestCase(MeteorSize.Medium)]
        [TestCase(MeteorSize.Large)]
        public void MeteorAirburst_IsAtTheShotDownPosition_AndPreservesDebrisAndStatistics(MeteorSize size)
        {
            world = TestWorld.Create();
            FxRunner fx = FxRunner.Instance;
            FxConfig cfg = world.Config.fx;
            Vector3 point = world.Planet.Center + Vector3.up * (world.Planet.Radius + 120f);
            Meteor meteor = world.SpawnMeteor(size, point);
            float radius = meteor.Settings.visualRadius;
            meteor.TakeDamage(meteor.Health);
            Assert.AreEqual(1, world.Gm.Stats.MeteorsShotDown);
            Assert.AreEqual(0, world.Gm.Stats.MeteorImpacts);
            Assert.AreEqual(1, Debris.All.Count, "기존 파편 생성 유지");
            Assert.AreEqual(1, fx.MeteorBurstsEmitted);
            ParticleSystem burst = fx.GetComponentsInChildren<ParticleSystem>().Single(p => p.name == "MeteorBurst");
            Assert.AreEqual(ParticleSystemSimulationSpace.World, burst.main.simulationSpace);
            var particles = new ParticleSystem.Particle[cfg.meteorBurstParticles];
            int count = burst.GetParticles(particles);
            Assert.AreEqual(cfg.meteorBurstParticles, count);
            for (int i = 0; i < count; i++)
            {
                Assert.That(Vector3.Distance(particles[i].position, point), Is.EqualTo(radius * cfg.meteorBurstRadiusMultiplier).Within(0.002f), "폭발은 월드 격추 지점에 생긴다");
                Assert.That(particles[i].velocity.magnitude, Is.EqualTo(cfg.meteorBurstSpeed).Within(0.002f));
            }
            fx.Tick(cfg.meteorBurstSeconds + 0.01f);
            Assert.IsFalse(burst.gameObject.activeSelf);
            fx.MeteorBurst(point, radius);
            Assert.AreSame(burst, fx.GetComponentsInChildren<ParticleSystem>().Single(p => p.name == "MeteorBurst"));
        }

        [Test]
        public void ATurretShot_EmitsOneMuzzleFlash_AndKeepsTheConfiguredDamage()
        {
            world = TestWorld.Create();
            Turret turret = world.SpawnTurret(Vector3.up);
            world.Gm.Power.Connect(world.SpawnExtractor(world.Offset(Vector3.up, 40f, Vector3.right), 2, 1), turret);
            Meteor meteor = world.SpawnMeteor(MeteorSize.Large, turret.transform.position + turret.transform.up * 150f);
            float before = meteor.Health;
            for (int i = 0; i < 200 && turret.ShotsFired == 0; i++) turret.Tick(1f / 60f);
            Assert.AreEqual(1, turret.ShotsFired);
            Assert.AreEqual(1, FxRunner.Instance.MuzzleFlashesEmitted);
            Assert.That(before - meteor.Health, Is.EqualTo(world.Config.turret.damage).Within(1e-5f));
            ParticleSystem flash = FxRunner.Instance.GetComponentsInChildren<ParticleSystem>().Single(p => p.name == "MuzzleFlash");
            Assert.Less(Vector3.Distance(flash.transform.position, turret.Muzzles[0].position), 1e-4f);
        }

        /// <summary>시각 확인용 별도 배치. 실제 기본 세계 5웨이브 요격률 시험과 섞지 않는다.</summary>
        [UnityTest]
        public IEnumerator Capture_DefenseEffectsFixture_TracerMuzzleBeamMissile_AndAirburst()
        {
#if UNITY_EDITOR
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("시각 검증은 그래픽 장치가 있는 실행에서 촬영");
            savedCaptureDelta = Time.captureDeltaTime;
            captureChanged = true;
            Time.captureDeltaTime = 1f / 60f;
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;
            GameManager gm = GameManager.Instance;
            GameSceneDecor.PrepareScene(gm);
            gm.CursorLockEnabled = false;
            gm.Waves.Running = false;
            gm.Planet.RotationSpeedDeg = 0f;
            Camera cam = gm.MainCamera;
            PlayerController player = gm.Player;
            Vector3 up = player.transform.up, forward = player.transform.forward, right = player.transform.right;
            player.GetComponent<PlayerCameraRig>().enabled = false;
            HudView hud = Object.FindFirstObjectByType<HudView>();
            if (hud != null) hud.gameObject.SetActive(false);
            Vector3 center = GameSceneDecor.Offset(gm.Planet, up, 45f, forward);
            Vector3 Offset(float meters, Vector3 direction) => GameSceneDecor.Offset(gm.Planet, center, meters, direction);
            Vector3 At(Vector3 direction, float height) => gm.Planet.Center + direction.normalized * (gm.Planet.Radius + height);
            Turret turret = GameSceneDecor.Spawn<Turret>(gm, gm.Catalog.turretPrefab, Offset(-18f, right));
            Laser laser = GameSceneDecor.Spawn<Laser>(gm, gm.Catalog.laserPrefab, center);
            MissileLauncher launcher = GameSceneDecor.Spawn<MissileLauncher>(gm, gm.Catalog.missileLauncherPrefab, Offset(18f, right));
            Extractor power = GameSceneDecor.Spawn<Extractor>(gm, gm.Catalog.GetExtractorPrefab(5), Offset(25f, forward));
            gm.Power.Connect(power, turret);
            gm.Power.Connect(power, laser);
            gm.Power.Connect(power, launcher);
            Meteor target = gm.Waves.SpawnMeteorAt(MeteorSize.Large, At(center, 75f));
            cam.fieldOfView = 70f;
            Vector3 cameraDir = GameSceneDecor.Offset(gm.Planet, Offset(-72f, forward), 32f, right);
            cam.transform.SetPositionAndRotation(At(cameraDir, 16f), Quaternion.LookRotation(At(center, 30f) - At(cameraDir, 16f), up));
            Missile flying = null;
            for (int i = 0; i < 120 && flying == null; i++)
            {
                yield return null;
                if (FxRunner.Instance.MuzzleFlashesEmitted > 0)
                    foreach (Missile missile in Missile.Active) if (missile.Age >= 0.18f) flying = missile;
            }
            Assert.IsNotNull(flying);
            Assert.IsTrue(laser.BeamActive);
            Assert.Greater(FxRunner.Instance.MuzzleFlashesEmitted, 0);
            TrailRenderer trail = flying.GetComponentInChildren<TrailRenderer>();
            Assert.IsNotNull(trail);
            Assert.Greater(trail.positionCount, 1, "기존 미사일 궤적이 실제 프레임에서 쌓인다");
            yield return Shot(cam, "T3_4_defense_fixture_tracer_beam_missile");
            target.TakeDamage(target.Health);
            Assert.Greater(FxRunner.Instance.MeteorBurstsEmitted, 0);
            yield return Shot(cam, "T3_4_defense_fixture_meteor_airburst");
            Metric.Log($"방어 연출 별도 배치 촬영: 포탑 섬광 {FxRunner.Instance.MuzzleFlashesEmitted}회, 예광폭 {gm.Config.fx.defenseTracerWidth}m, 레이저폭 {gm.Config.laser.beamWidth}m, 미사일 궤적폭 {trail.widthMultiplier}m, 격추폭발 {FxRunner.Instance.MeteorBurstsEmitted}회. T3_4_defense_fixture_*.png (실제5웨이브 시나리오와 별개)");
#else
            yield break;
#endif
        }

        static IEnumerator Shot(Camera cam, string name)
        {
            const int width = 1280, height = 720;
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.Create();
            RenderTexture previousTarget = cam.targetTexture;
            cam.targetTexture = rt;
            yield return null;
            yield return null;
            RenderTexture previousActive = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            RenderTexture.active = previousActive;
            cam.targetTexture = previousTarget;
            rt.Release();
            Object.Destroy(rt);
            string directory = Environment.GetEnvironmentVariable("METEOR_SHOT_DIR");
            if (string.IsNullOrEmpty(directory)) directory = Path.Combine(Application.dataPath, "..", "TestResults", "screenshots");
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(Path.Combine(directory, name + ".png"), tex.EncodeToPNG());
            Color32[] pixels = tex.GetPixels32();
            int pink = pixels.Count(c => c.r > 200 && c.b > 200 && c.g < 90);
            double meanLuma = pixels.Average(c => (0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b) / 255.0);
            Object.Destroy(tex);
            Assert.AreEqual(0, pink, name + ": 셰이더 누락 분홍 화소");
            Assert.Greater(meanLuma, 0.01, name + ": 검은 화면이 아닌 실제 렌더");
        }
    }
}
