using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 9차 5단계 발사 장면: 실제 Game 씬에서 기존 미사일 발사대(모델 그대로)의 발사관에 얹힌 미사일 4발 -> 연사 도중 -> 모두 빈 발사관 -> 재장전 중인 모습을 PNG 로 저장한다 (사람이 눈으로 확인하는 용도).
    /// 판정은 장면이 비어 있지 않은가, 얹힌 미사일 수가 장전된 발사관 수와 같은가, 날아간 미사일이 발사대에서 떨어져 나갔는가 정도다.
    /// 저장 위치: 환경변수 METEOR_SHOT_DIR, 없으면 프로젝트의 TestResults/screenshots.
    /// </summary>
    public sealed class Phase9MissileShotPlayTests
    {
        const int Width = 1280, Height = 720;

        static string OutputDir
        {
            get
            {
                string dir = Environment.GetEnvironmentVariable("METEOR_SHOT_DIR");
                if (string.IsNullOrEmpty(dir)) dir = Path.Combine(Application.dataPath, "..", "TestResults", "screenshots");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        [UnityTearDown]
        public IEnumerator Cleanup() => GameSceneDecor.UnloadGameScene();

        static int MountedCount(MissileLauncher launcher)
        {
            int count = 0;
            for (int i = 0; i < launcher.TubeCount; i++) if (launcher.MountedMissile(i) != null) count++;
            return count;
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator Capture_LoadedTubes_Salvo_EmptyTubes_AndRefill()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;

            GameManager gm = GameManager.Instance;
            GameSceneDecor.PrepareScene(gm);
            Assert.IsNotNull(gm);
            gm.CursorLockEnabled = false;
            gm.Waves.Running = false;
            Camera cam = gm.MainCamera;
            Planet planet = gm.Planet;
            planet.RotationSpeedDeg = 0f;
            PlayerController player = gm.Player;
            var rig = player.GetComponent<PlayerCameraRig>();
            var hud = Object.FindFirstObjectByType<HudView>();
            yield return null;
            hud.AttachToCamera(cam);

            MeteorConfig large = gm.Config.GetMeteor(MeteorSize.Large);
            float savedSpeed = large.fallSpeed, savedHealth = large.health;
            try
            {
                large.fallSpeed = 0f;
                large.health = 1e6f;
                Vector3 up = player.transform.up, forward = player.transform.forward, right = player.transform.right;
                Vector3 center = GameSceneDecor.Offset(planet, up, 26f, forward);
                var launcher = GameSceneDecor.Spawn<MissileLauncher>(gm, gm.Catalog.missileLauncherPrefab, center);
                var extractor = GameSceneDecor.Spawn<Extractor>(gm, gm.Catalog.GetExtractorPrefab(5), GameSceneDecor.Offset(planet, center, 24f, forward));
                gm.Power.Connect(extractor, launcher);
                Vector3 At(Vector3 dir, float altitude) => planet.Center + dir.normalized * (planet.Radius + altitude);

                // 카메라: 발사 장치가 향한 쪽의 비스듬한 앞(정면 4.5m · 옆 3.5m · 위 1.2m)에서 발사관 입구를 본다. 매번 머리가 향한 쪽을 다시 따라가므로
                // 표적이 없는 첫 장면에서도 입구가 보이고, 날아가는 미사일은 카메라 옆 3.5m 로 지나간다
                rig.enabled = false;
                cam.fieldOfView = 55f;
                void Aim()
                {
                    Vector3 pivot = launcher.AimPivotPosition, headForward = launcher.AimForward, launcherUp = launcher.transform.up;
                    Vector3 side = Vector3.Cross(launcherUp, headForward).normalized;
                    cam.transform.position = pivot + headForward * 4.5f + side * 3.5f + launcherUp * 1.2f;
                    cam.transform.rotation = Quaternion.LookRotation(pivot + headForward * .6f - cam.transform.position, launcherUp);
                }
                Aim();

                // 1) 가득 찬 발사관: 표적이 없다
                for (int i = 0; i < 12; i++) yield return null;
                Assert.AreEqual(4, launcher.LoadedTubes); Assert.AreEqual(4, MountedCount(launcher), "발사관마다 미사일이 얹혀 있다");
                Aim();
                yield return Shot(cam, "p9s5_1_loaded_tubes");

                // 2) 연사 도중: 정지 표적을 주면 0.5초 간격으로 나간다
                Meteor target = gm.Waves.SpawnMeteorAt(MeteorSize.Large, At(GameSceneDecor.Offset(planet, center, 30f, right), 80f));
                Assert.IsNotNull(target);
                yield return WaitGameSeconds(() => launcher.MissilesLaunched >= 2, 10f);
                Assert.GreaterOrEqual(launcher.MissilesLaunched, 2, "연사 중");
                Aim();
                yield return Shot(cam, "p9s5_2_salvo_two_gone");
                Assert.LessOrEqual(MountedCount(launcher), launcher.TubeCount - 2, "떠난 발사관은 비었다");

                // 3) 네 발을 다 쏜 직후: 빈 발사관
                yield return WaitGameSeconds(() => launcher.MissilesLaunched >= 4, 10f);
                Assert.GreaterOrEqual(launcher.MissilesLaunched, 4, "네 발 연사 (0.5초 간격이라 첫 발 뒤 1.5초)");
                Aim();
                yield return Shot(cam, "p9s5_3_all_fired");

                // 4) 표적을 없애 재장전만 보이게 한다: 한 발이 찬 모습
                Object.Destroy(target.gameObject);
                yield return WaitGameSeconds(() => launcher.LoadedTubes >= 2, 12f);   // 첫 발사 + 2.5초에 하나, 다시 2.5초 뒤에 둘째
                Assert.GreaterOrEqual(launcher.LoadedTubes, 2, "빈 발사관이 하나씩 찬다");
                Assert.AreEqual(launcher.LoadedTubes, MountedCount(launcher), "채워진 발사관마다 새 미사일이 얹힌다");
                Aim();
                yield return Shot(cam, "p9s5_4_refilling");
                Metric.Log($"[P9S5SHOT] 쏜 미사일 {launcher.MissilesLaunched}발, 장전 {launcher.LoadedTubes}/{launcher.TubeCount}, 얹힌 미사일 {MountedCount(launcher)}개");
            }
            finally
            {
                large.fallSpeed = savedSpeed;
                large.health = savedHealth;
            }
#else
            yield break;
#endif
        }

        /// <summary>조건이 참이 되거나 게임 시간으로 seconds 가 흐를 때까지 기다린다. 프레임 수로 세면 프레임이 빠른 컴퓨터에서 게임 시간이 모자라 시험이 실패한다 (4발째 연사 0.5초 x 3 = 1.5초).</summary>
        static IEnumerator WaitGameSeconds(Func<bool> condition, float seconds)
        {
            float end = Time.time + seconds;
            while (!condition() && Time.time < end) yield return null;
        }

        static IEnumerator Shot(Camera cam, string name)
        {
            var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.Create();
            RenderTexture previousTarget = cam.targetTexture;
            cam.targetTexture = rt;
            yield return null;
            yield return null;

            RenderTexture previousActive = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(Width, Height, TextureFormat.RGB24, false, false);
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            tex.Apply();
            RenderTexture.active = previousActive;
            cam.targetTexture = previousTarget;
            rt.Release();
            Object.Destroy(rt);

            string path = Path.Combine(OutputDir, name + ".png");
            File.WriteAllBytes(path, tex.EncodeToPNG());

            Color32[] pixels = tex.GetPixels32();
            float maxLuma = 0f, sumLuma = 0f;
            foreach (Color32 c in pixels)
            {
                float luma = (0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b) / 255f;
                sumLuma += luma;
                if (luma > maxLuma) maxLuma = luma;
            }
            float mean = sumLuma / pixels.Length;
            Object.Destroy(tex);
            Debug.Log($"[SHOT] {name}: {path} (평균 밝기 {mean:F3}, 최대 {maxLuma:F2})");
            Assert.Greater(maxLuma, 0.25f, name + ": 화면이 완전히 어둡다 (렌더 실패?)");
            Assert.Less(mean, 0.9f, name + ": 화면이 하얗다");
        }
    }
}
