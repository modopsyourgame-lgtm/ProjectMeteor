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
    /// 실제 Game 씬을 불러 와서 장면을 꾸미고 스크린샷을 저장한다. (사람이 눈으로 확인하는 용도)
    /// 판정은 "씬 연결이 끊기지 않았는가 / 화면이 비어 있지 않은가" 정도만 한다.
    /// 저장 위치: 환경변수 METEOR_SHOT_DIR, 없으면 프로젝트의 TestResults/screenshots
    /// </summary>
    public class VisualSmokePlayTests
    {
        const int Width = 1280;
        const int Height = 720;
        const string ScenePath = "Assets/Scenes/Game.unity";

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

        static Vector3 Offset(Planet planet, Vector3 fromDir, float meters, Vector3 tangentHint)
        {
            Vector3 up = fromDir.normalized;
            Vector3 heading = Vector3.ProjectOnPlane(tangentHint, up).normalized;
            Vector3 axis = Vector3.Cross(up, heading).normalized;
            return Quaternion.AngleAxis(meters / planet.Radius * Mathf.Rad2Deg, axis) * up;
        }

        static T Spawn<T>(GameManager gm, GameObject prefab, Vector3 dir) where T : Component
        {
            Vector3 up = dir.normalized;
            GameObject go = Object.Instantiate(prefab, gm.Planet.Center + up * gm.Planet.Radius,
                SphereMath.SurfaceRotation(up, Vector3.forward), gm.Planet.transform);
            return go.GetComponent<T>();
        }

        [UnityTest]
        public IEnumerator Capture_GameScene_Screenshots()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;

            GameManager gm = GameManager.Instance;
            Assert.IsNotNull(gm, "Game 씬에 GameManager가 있어야 한다");
            Assert.IsNotNull(gm.Config, "GameManager.config 가 씬에 연결돼 있어야 한다");
            Assert.IsNotNull(gm.Catalog, "GameManager.catalog 가 씬에 연결돼 있어야 한다");
            Assert.IsNotNull(gm.Planet, "행성");
            Assert.IsNotNull(gm.Player, "플레이어가 생성돼야 한다");
            Assert.IsNotNull(gm.MainCamera, "메인 카메라");

            gm.CursorLockEnabled = false;
            gm.Waves.Running = false;
            Camera cam = gm.MainCamera;
            Planet planet = gm.Planet;
            PlayerController player = gm.Player;
            var rig = player.GetComponent<PlayerCameraRig>();
            var build = player.GetComponent<BuildController>();
            var hud = Object.FindFirstObjectByType<HudView>();
            Assert.IsNotNull(hud, "HUD");
            yield return null;
            hud.AttachToCamera(cam);

            // 시작점은 항성광이 바로 위에서 비치는 지점(극점 회피)이라 월드 +Y가 아니다. 플레이어 기준 좌표를 쓴다.
            Vector3 up = player.transform.up;
            Vector3 forward = player.transform.forward;
            Vector3 right = player.transform.right;

            // ── 0) 아무것도 놓기 전, 1인칭 지면 (그레이징 각도 글레어 확인용) ──
            rig.SetMode(CameraMode.FirstPerson);
            rig.SetPitch(0f);
            yield return Shot(cam, "00_first_person_empty_ground");

            // ── 장면 꾸미기 ─────────────────────────────────────
            Vector3 rowCenter = Offset(planet, up, 16f, forward);
            var extractors = new Extractor[5];
            for (int i = 0; i < 5; i++)
            {
                Vector3 dir = Offset(planet, rowCenter, (i - 2) * 8.5f, right);
                extractors[i] = Spawn<Extractor>(gm, gm.Catalog.GetExtractorPrefab(i + 1), dir);
            }
            Turret turret = Spawn<Turret>(gm, gm.Catalog.turretPrefab, Offset(planet, Offset(planet, rowCenter, 11f, forward), -4f, right));
            gm.Power.Connect(extractors[0], extractors[1]);
            gm.Power.Connect(extractors[1], extractors[2]);
            gm.Power.Connect(extractors[2], turret);
            gm.Wallet.Add(150);

            for (int i = 0; i < 3; i++)
            {
                Vector3 dir = Offset(planet, up, 3.5f + i * 0.8f, right * (i - 1) + forward * 0.4f);
                Debris d = Debris.Spawn(planet.Center + dir * (planet.Radius + 0.3f), 15 + i * 10);
                for (int g = 0; g < 100 && !d.Landed; g++) d.Fall(0.02f);
            }

            void Sky(MeteorSize size, float alongMeters, float sideMeters, float altitude)
            {
                Vector3 dir = Offset(planet, Offset(planet, up, alongMeters, forward), sideMeters, right);
                Meteor m = gm.Waves.SpawnMeteorAt(size, planet.Center + dir * (planet.Radius + altitude));
                m.enabled = false; // 그림을 위해 허공에 고정
            }
            Sky(MeteorSize.Small, 70f, -25f, 35f);
            Sky(MeteorSize.Medium, 95f, 20f, 60f);
            Sky(MeteorSize.Large, 150f, -10f, 100f);

            // ── 1) 1인칭 ───────────────────────────────────────
            rig.SetPitch(6f);
            yield return Shot(cam, "01_first_person");

            // ── 2) 3인칭 + 건설 미리보기 (초록) ────────────────
            rig.SetMode(CameraMode.ThirdPerson);
            rig.SetPitch(-30f);
            build.SelectTool(BuildTool.Extractor);
            yield return new WaitForSeconds(0.6f);
            yield return Shot(cam, "02_third_person_build_valid");

            // ── 3) 미리보기 (빨강: 기존 건물과 너무 가까움) ────
            rig.SetPitch(-8f);
            yield return Shot(cam, "03_build_preview_invalid");
            build.SelectTool(BuildTool.None);
            build.CloseMenu();

            // ── 4) 줄 선 추출기 Lv1~5 + 포탑 + 전선 근접 ───────
            rig.SetMode(CameraMode.FirstPerson);
            yield return null;
            rig.enabled = false; // 카메라를 직접 놓기 위해 잠시 멈춘다
            Vector3 camPos = planet.Center + Offset(planet, rowCenter, -26f, forward) * (planet.Radius + 11f);
            cam.transform.position = camPos;
            cam.transform.rotation = Quaternion.LookRotation((extractors[2].transform.position + up * 2f) - camPos, up);
            yield return Shot(cam, "04_closeup_row");
            rig.enabled = true;

            // ── 5) 지표 충돌 범위 표시 ─────────────────────────
            Vector3 impactPoint = planet.Center + Offset(planet, up, 24f, forward) * planet.Radius;
            Fx.Impact(impactPoint, 16f);
            rig.SetMode(CameraMode.ThirdPerson);
            rig.SetPitch(-10f);
            yield return new WaitForSeconds(0.2f);
            yield return Shot(cam, "05_impact_range_fx");

            // ── 6) 우주에서 본 행성 ────────────────────────────
            for (int i = 0; i < 10; i++)
            {
                Sky(i % 3 == 0 ? MeteorSize.Medium : MeteorSize.Small, 40f + i * 20f, (i - 5) * 18f, 40f + i * 12f);
            }
            rig.enabled = false;
            Vector3 spaceCam = planet.Center + (up * 0.75f - forward * 0.45f + right * 0.30f).normalized * 520f;
            cam.transform.position = spaceCam;
            cam.transform.rotation = Quaternion.LookRotation(planet.Center + up * 40f - spaceCam, Vector3.up);
            cam.fieldOfView = 40f;
            yield return Shot(cam, "06_space_overview");
            rig.enabled = true;

            // ── 7) 야간(행성이 많이 돈 뒤) 1인칭 ───────────────
            planet.Rotate(150f);
            rig.SetMode(CameraMode.FirstPerson);
            rig.SetPitch(-5f);
            yield return Shot(cam, "07_night_side_first_person");

            // ── 8) 게임오버 ────────────────────────────────────
            planet.SetLife(0f);
            rig.SetMode(CameraMode.FirstPerson);
            yield return Shot(cam, "08_game_over");
            Assert.AreEqual(GameState.GameOver, gm.State);
#else
            yield break;
#endif
        }

        // ── 촬영 ────────────────────────────────────────────────

        /// <summary>
        /// 카메라를 RT에 연결한 채 두 프레임을 흘려보낸 뒤 RT를 읽는다.
        /// (한 프레임 지나야 HUD 캔버스가 RT 크기로 다시 배치되고, 카메라 비율도 16:9로 맞는다.)
        /// </summary>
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
            int bright = 0;
            foreach (Color32 c in pixels)
            {
                float luma = (0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b) / 255f;
                sumLuma += luma;
                if (luma > maxLuma) maxLuma = luma;
                if (luma > 0.85f) bright++;
            }
            float mean = sumLuma / pixels.Length;
            Object.Destroy(tex);

            Debug.Log($"[SHOT] {name}: {path} (평균 밝기 {mean:F3}, 최대 {maxLuma:F2}, 밝은 픽셀 {bright})");
            Assert.Greater(maxLuma, 0.25f, name + ": 화면이 완전히 어둡다 (렌더 실패?)");
            Assert.Less(mean, 0.9f, name + ": 화면이 하얗다");
        }
    }
}
