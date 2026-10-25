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
    /// 2차 1B단계(행성 반지름 6000m): 지표 / 고도 6000m / 지평선 / LOD 경계(깊이별 색 입힌 것과 그대로) / 건물 대비 행성 크기 컷을 추가했다.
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

        static Vector3 Offset(Planet planet, Vector3 fromDir, float meters, Vector3 tangentHint) => GameSceneDecor.Offset(planet, fromDir, meters, tangentHint);

        /// <summary>
        /// 테스트 본문 어디서 단정이 실패하거나 예외가 나도 Game 씬을 내린다. 안 내리면 씬의 행성/카메라/GameManager 가 남아
        /// 이후 모든 PlayMode 테스트(CelestialBody.All, Camera.main, GameManager.Instance)를 연쇄 실패시킨다.
        /// </summary>
        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            yield return GameSceneDecor.UnloadGameScene();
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
            Assert.AreEqual(6000f, gm.Planet.Radius, "씬의 행성 반지름");
            Assert.AreEqual(PrototypeBuilderFar, gm.MainCamera.farClipPlane, "카메라 far clip");

            gm.CursorLockEnabled = false;
            gm.Waves.Running = false;
            Camera cam = gm.MainCamera;
            Planet planet = gm.Planet;
            planet.RotationSpeedDeg = 0f; // 카메라를 월드 좌표로 놓는 컷이 많아서 자전을 멈춘다 (야간 컷은 planet.Rotate 로 직접 돌린다)
            PlayerController player = gm.Player;
            var rig = player.GetComponent<PlayerCameraRig>();
            var build = player.GetComponent<BuildController>();
            var hud = Object.FindFirstObjectByType<HudView>();
            Assert.IsNotNull(hud, "HUD");
            yield return null;
            hud.AttachToCamera(cam);
            float defaultFov = cam.fieldOfView;

            // 시작점은 항성광이 바로 위에서 비치는 지점(극점 회피)이라 월드 +Y가 아니다. 플레이어 기준 좌표를 쓴다.
            Vector3 up = player.transform.up;
            Vector3 forward = player.transform.forward;
            Vector3 right = player.transform.right;

            // ── 0) 아무것도 놓기 전, 1인칭 지면 (그레이징 각도 글레어 확인용) ──
            rig.SetMode(CameraMode.FirstPerson);
            rig.SetPitch(0f);
            yield return new WaitForSeconds(0.5f);
            yield return Shot(cam, "00_first_person_empty_ground");

            // ── 장면 꾸미기 ─────────────────────────────────────
            GameSceneDecor.Result decor = GameSceneDecor.Decorate(gm);
            Extractor[] extractors = decor.Extractors;
            Vector3 rowCenter = decor.RowCenter;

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

            // ── 6) 우주에서 본 행성 (중심에서 반지름의 3.5배) ───
            rig.enabled = false;
            Vector3 spaceCam = planet.Center + (up * 0.75f - forward * 0.45f + right * 0.30f).normalized * (planet.Radius * 3.5f);
            cam.transform.position = spaceCam;
            cam.transform.rotation = Quaternion.LookRotation(planet.Center + up * (planet.Radius * 0.27f) - spaceCam, Vector3.up);
            cam.fieldOfView = 40f;
            yield return Frames(20);
            yield return Shot(cam, "06_space_overview");

            // ── 9) 고도 6000m 에서 본 행성 (플레이어 바로 위, 중심까지 12000m) ──
            Vector3 high = planet.Center + up * (planet.Radius + 6000f);
            cam.transform.position = high;
            cam.transform.rotation = Quaternion.LookRotation(planet.Center - high, forward);
            cam.fieldOfView = 70f;
            yield return Frames(30);
            yield return Shot(cam, "09_altitude_6000_planet");
            PlanetSurface surface = planet.Surface;
            Debug.Log($"[SURFACE] 고도 6000m: 활성 청크 {surface.ActiveCount}개, 삼각형 {surface.ActiveTriangleCount}개, 마지막 갱신 {surface.Stats.UpdateMs:F3}ms");

            // ── 10) 고도 6000m, 행성 가장자리(지평선)를 비스듬히 ──
            cam.transform.rotation = Quaternion.LookRotation(planet.Center + forward * 5200f - high, up);
            cam.fieldOfView = 60f;
            yield return Frames(10);
            yield return Shot(cam, "10_altitude_6000_limb");

            // ── 11) 눈높이에서 지평선 (건물을 등지고 바라본다) ──
            rig.enabled = true;
            cam.fieldOfView = defaultFov;
            player.transform.rotation = Quaternion.AngleAxis(180f, up) * player.transform.rotation;
            rig.SetMode(CameraMode.FirstPerson);
            rig.SetPitch(2f);
            yield return new WaitForSeconds(0.6f); // 3인칭 -> 1인칭 전환(시간 기반)이 끝나도록
            yield return Shot(cam, "11_horizon_eye_level");

            // ── 12/13) LOD 경계: 지표 위 60m 에서 지평선 쪽을 본다 (깊이별 색으로 / 그대로) ──
            rig.enabled = false;
            Vector3 eyeHigh = player.transform.position + up * 60f;
            Vector3 away = -forward;
            cam.transform.position = eyeHigh;
            cam.transform.rotation = Quaternion.LookRotation(Vector3.Slerp(away, -up, 0.08f), up);
            cam.fieldOfView = 75f;
            surface.DebugTintByDepth = true;
            yield return Frames(40);
            yield return Shot(cam, "12_lod_boundaries_tinted_by_depth");
            surface.DebugTintByDepth = false;
            yield return Frames(5);
            yield return Shot(cam, "13_lod_boundaries_natural");
            Debug.Log($"[SURFACE] 지표 위 60m: 깊이별 청크 수 {string.Join("/", surface.CountPerDepth())}, 활성 {surface.ActiveCount}개");

            // ── 14) 건물 대비 크기: 건물 줄 뒤 70m, 고도 40m 에서 건물 쪽을 내려다본다 ──
            Vector3 back = planet.Center + Offset(planet, rowCenter, -70f, forward) * (planet.Radius + 40f);
            cam.transform.position = back;
            cam.transform.rotation = Quaternion.LookRotation(extractors[2].transform.position - back, forward);
            cam.fieldOfView = 60f;
            yield return Frames(30);
            yield return Shot(cam, "14_scale_buildings_altitude_40");

            // ── 15) 건물 대비 행성: 건물 줄 위 고도 2500m (소행성 낮은 궤도 높이) 에서 비스듬히 내려다본다 ──
            Vector3 orbitLow = planet.Center + Offset(planet, rowCenter, -1500f, forward) * (planet.Radius + 2500f);
            cam.transform.position = orbitLow;
            cam.transform.rotation = Quaternion.LookRotation(extractors[2].transform.position - orbitLow, forward);
            cam.fieldOfView = 60f;
            yield return Frames(30);
            yield return Shot(cam, "15_scale_buildings_altitude_2500");

            // ── 16) 생성 고도(8000m)에서 내려오는 운석: 지상에서 올려다본 모습 (2차 2단계) ──
            // 웨이브와 같은 경로(SpawnMeteorToTarget)로 만들고 낙하를 한 번에 감아 지상에서 보이는 고도(180~350m)에 세운다. 이 컷은 자전을 멈춘 상태라 보정은 0 이다.
            // 카메라가 바라보는 방향(지표에 투영) 앞쪽 300~600m 지점의 상공에 두어 화면 가운데에 걸리게 한다.
            rig.enabled = true;
            cam.fieldOfView = defaultFov;
            rig.SetMode(CameraMode.FirstPerson);
            rig.SetPitch(28f);
            yield return new WaitForSeconds(0.4f);
            Vector3 groundUp = player.transform.up;
            Vector3 look = Vector3.ProjectOnPlane(cam.transform.forward, groundUp).normalized;
            Vector3 lookRight = Vector3.Cross(groundUp, look);
            MeteorSize[] skySizes = { MeteorSize.Small, MeteorSize.Medium, MeteorSize.Large };
            float[] skyAltitudes = { 180f, 250f, 350f };
            float[] skyAhead = { 300f, 450f, 600f };
            float[] skySide = { 60f, -150f, 120f };
            for (int i = 0; i < skySizes.Length; i++)
            {
                Vector3 target = Offset(planet, Offset(planet, groundUp, skyAhead[i], look), skySide[i], lookRight);
                Meteor falling = gm.Waves.SpawnMeteorToTarget(skySizes[i], target);
                falling.Advance((gm.Config.wave.spawnAltitude - skyAltitudes[i]) / falling.Settings.fallSpeed);
                Assert.IsTrue(falling.IsAlive);
                falling.enabled = false; // 그림을 위해 허공에 고정
            }
            yield return null;
            yield return Shot(cam, "16_meteors_falling_from_8000m");

            // ── 17) 포탑을 조준한 모습: 조준 건물 정보 패널의 '조준 기준' 줄 (2차 3단계) ──
            // 바라보는 방향 7m 앞에 전력 없는 포탑을 세우고 정면으로 본다. 문구가 가장 긴 EarliestImpact 로 두어 패널 안에 들어가는지 함께 본다.
            Vector3 aimUp = player.transform.up;
            Vector3 aimLook = Vector3.ProjectOnPlane(cam.transform.forward, aimUp).normalized;
            Turret aimedTurret = GameSceneDecor.Spawn<Turret>(gm, gm.Catalog.turretPrefab, Offset(planet, aimUp, 7f, aimLook));
            aimedTurret.TargetMode = TurretTargetMode.EarliestImpact;
            rig.SetMode(CameraMode.FirstPerson);
            rig.SetPitch(0f);
            yield return new WaitForSeconds(0.4f);
            var aimer = player.GetComponent<PlayerInteractor>();
            Assert.AreSame(aimedTurret, aimer.AimedBuilding, "정면 7m 앞의 포탑을 바라보고 있다");
            Transform targetPanel = hud.Canvas.transform.Find("Target");
            Assert.IsNotNull(targetPanel, "조준 건물 정보 패널");
            Assert.IsTrue(targetPanel.gameObject.activeInHierarchy, "포탑을 바라보면 패널이 보인다");
            var targetLabel = targetPanel.Find("TargetText").GetComponent<UnityEngine.UI.Text>();
            StringAssert.Contains(HudView.TurretTargetModeText(TurretTargetMode.EarliestImpact), targetLabel.text, "패널에 현재 조준 기준이 표시된다");
            float panelWidth = ((RectTransform)targetPanel).rect.width;
            float textWidth = targetLabel.preferredWidth;
            float textHeight = targetLabel.preferredHeight;
            float panelHeight = ((RectTransform)targetPanel).rect.height;
            Assert.LessOrEqual(16f + textWidth, panelWidth, "가장 긴 줄이 패널 가로 안에 들어간다");
            Assert.LessOrEqual(10f + textHeight, panelHeight, "모든 줄이 패널 세로 안에 들어간다");
            Metric.Log($"조준 건물 정보 패널(포탑): 텍스트 '{targetLabel.text.Replace("\n", " | ")}' / 가로 {16f + textWidth:F1} <= 패널 {panelWidth:F1}, 세로 {10f + textHeight:F1} <= 패널 {panelHeight:F1} (참조 해상도 1920x1080 기준 픽셀)");
            yield return Shot(cam, "17_turret_aimed_target_mode");

            // ── 7) 야간(행성이 많이 돈 뒤) 1인칭 ───────────────
            rig.enabled = true;
            cam.fieldOfView = defaultFov;
            planet.Rotate(150f);
            rig.SetMode(CameraMode.FirstPerson);
            rig.SetPitch(-5f);
            yield return new WaitForSeconds(0.3f);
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

        const float PrototypeBuilderFar = 60000f;

        static IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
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
