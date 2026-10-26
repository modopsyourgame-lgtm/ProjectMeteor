using System;
using System.Collections;
using System.Collections.Generic;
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

            // 건설 메뉴 (2차 4단계: 도구 3개 -> 6개, 5단계: 레이더 추가로 7개, 6단계: 송전탑 추가로 8개, 8단계: 발사대 9개, 9단계: 송신기 · 수신기로 11개): 새 항목이 모두 보이고 패널 안에 들어간다
            Transform menuPanel = hud.Canvas.transform.Find("BuildMenu");
            Assert.IsNotNull(menuPanel, "건설 메뉴 패널");
            Assert.IsTrue(menuPanel.gameObject.activeInHierarchy, "메뉴가 열려 있다");
            var menuLabel = menuPanel.Find("MenuText").GetComponent<UnityEngine.UI.Text>();
            foreach (string piece in new[] { "[1]", "[2]", "[3]", "[4]", "[5]", "[6]", "[7]", "[8]", "[9]", "[0]", "[-]", "추출기", "기관총 포탑", "전선", "미사일 발사대", "레이저", "보호막 발생기", "레이더", "송전탑", "로켓 발사대", "송신기", "수신기" })
            {
                StringAssert.Contains(piece, menuLabel.text, "건설 메뉴 문구");
            }
            float menuWidth = ((RectTransform)menuPanel).rect.width, menuHeight = ((RectTransform)menuPanel).rect.height;
            Assert.LessOrEqual(18f + menuLabel.preferredWidth, menuWidth, "건설 메뉴: 가장 긴 줄이 패널 가로 안에 들어간다");
            Assert.LessOrEqual(14f + menuLabel.preferredHeight, menuHeight, "건설 메뉴: 모든 줄이 패널 세로 안에 들어간다");
            Metric.Log($"건설 메뉴(도구 11개): 텍스트 '{menuLabel.text.Replace("\n", " | ")}' / 가로 {18f + menuLabel.preferredWidth:F1} <= 패널 {menuWidth:F1}, 세로 {14f + menuLabel.preferredHeight:F1} <= 패널 {menuHeight:F1} (참조 해상도 1920x1080 기준 픽셀)");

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

        /// <summary>
        /// 신규 방어시설 3종(2차 4단계)이 눈으로 구분되는지 확인하는 컷 (기존 컷과 장면을 섞지 않으려고 Game 씬을 따로 불러 쓴다).
        /// 한 줄로 미사일 발사대(주황) · 레이저(청록) · 보호막 발생기(파랑)를 세우고 추출기 Lv5 로 전력을 댄 뒤, 허공에 떠 있는 대형 운석을 두 시설이 공격하게 한다.
        /// 18: 돔 바깥 멀리서 본 전경(돔 + 빔 + 날아가는 미사일) / 19: 돔 안 가까이서 본 세 건물 / 20: 운석이 돔에 닿아 흡수되는 순간 /
        /// 21~23: 각 시설을 조준했을 때의 정보 패널 (재장전 · 빔 · 보호막 체력). 운석을 허공에 세우려고 대형 운석 설정(낙하 속도 0, 체력 1e5)을 잠시 바꾸고 끝나면 되돌린다.
        /// </summary>
        [UnityTest]
        public IEnumerator Capture_DefenseFacilities_Screenshots()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;

            GameManager gm = GameManager.Instance;
            Assert.IsNotNull(gm, "Game 씬에 GameManager가 있어야 한다");
            Assert.IsNotNull(gm.Catalog.missileLauncherPrefab, "카탈로그에 미사일 발사대 프리팹");
            Assert.IsNotNull(gm.Catalog.laserPrefab, "카탈로그에 레이저 프리팹");
            Assert.IsNotNull(gm.Catalog.shieldGeneratorPrefab, "카탈로그에 보호막 발생기 프리팹");
            Assert.IsNotNull(gm.Catalog.missilePrefab, "카탈로그에 미사일 프리팹");

            gm.CursorLockEnabled = false;
            gm.Waves.Running = false;
            Camera cam = gm.MainCamera;
            Planet planet = gm.Planet;
            planet.RotationSpeedDeg = 0f;
            PlayerController player = gm.Player;
            var rig = player.GetComponent<PlayerCameraRig>();
            var hud = Object.FindFirstObjectByType<HudView>();
            Assert.IsNotNull(hud, "HUD");
            yield return null;
            hud.AttachToCamera(cam);

            MeteorConfig large = gm.Config.GetMeteor(MeteorSize.Large);
            float savedSpeed = large.fallSpeed, savedHealth = large.health;
            try
            {
                large.fallSpeed = 0f;
                large.health = 1e5f;

                Vector3 up = player.transform.up;
                Vector3 forward = player.transform.forward;
                Vector3 right = player.transform.right;
                Vector3 At(Vector3 dir, float altitude) => planet.Center + dir.normalized * (planet.Radius + altitude);

                // 세 건물: 플레이어 앞 36m 를 중심으로 11m 간격의 가로 한 줄 (왼쪽부터 미사일 발사대 · 레이저 · 보호막 발생기)
                Vector3 center = Offset(planet, up, 36f, forward);
                Vector3 missileDir = Offset(planet, center, -11f, right);
                Vector3 shieldDir = Offset(planet, center, 11f, right);
                var launcher = GameSceneDecor.Spawn<MissileLauncher>(gm, gm.Catalog.missileLauncherPrefab, missileDir);
                var laser = GameSceneDecor.Spawn<Laser>(gm, gm.Catalog.laserPrefab, center);
                var shield = GameSceneDecor.Spawn<ShieldGenerator>(gm, gm.Catalog.shieldGeneratorPrefab, shieldDir);
                var extractor = GameSceneDecor.Spawn<Extractor>(gm, gm.Catalog.GetExtractorPrefab(5), Offset(planet, center, 16f, forward)); // 건물 줄 뒤쪽 (카메라에 가리지 않게)
                gm.Power.Connect(extractor, launcher);
                gm.Power.Connect(extractor, laser);
                gm.Power.Connect(extractor, shield);

                // 허공에 떠 있는 대형 운석: 레이저(약 42m)와 미사일 발사대(약 45m) 사거리 안, 돔 바깥 쪽(왼쪽)
                Meteor target = gm.Waves.SpawnMeteorAt(MeteorSize.Large, At(Offset(planet, center, -4f, right), 45f));

                // ── 18) 돔 바깥 멀리서 본 전경 ──────────────────────
                rig.enabled = false;
                cam.fieldOfView = 60f;
                Vector3 overviewPos = At(Offset(planet, center, -75f, forward), 24f);
                cam.transform.position = overviewPos;
                cam.transform.rotation = Quaternion.LookRotation(At(center, 6f) - overviewPos, up);
                Assert.Greater(Vector3.Distance(overviewPos, shield.Center), shield.Radius + 20f, "구성: 전경 카메라는 돔 바깥");

                // 미사일이 날고 있는 순간(발사 뒤 0.12~0.3초)까지 기다린다
                Missile flying = null;
                for (int i = 0; i < 600 && flying == null; i++)
                {
                    yield return null;
                    foreach (Missile m in Missile.Active)
                    {
                        if (m != null && m.Age > 0.12f && m.Age < 0.3f) flying = m;
                    }
                }
                Assert.IsNotNull(flying, "미사일이 날고 있는 순간을 잡아야 한다");
                Assert.IsTrue(laser.BeamActive, "레이저 빔이 나가고 있다");
                Assert.IsTrue(laser.Beam.enabled);
                Assert.IsTrue(shield.IsActive, "돔이 켜져 있다");
                yield return Shot(cam, "18_defense_overview");

                // ── 19) 돔 안, 건물 줄 앞 15m 에서 가까이 ──────────
                Vector3 closePos = At(Offset(planet, center, -15f, forward), 4.5f);
                cam.transform.position = closePos;
                cam.transform.rotation = Quaternion.LookRotation(At(center, 2.5f) - closePos, up);
                cam.fieldOfView = 70f;
                yield return Shot(cam, "19_defense_closeup_three_buildings");

                // ── 20) 운석이 돔에 닿아 흡수되는 순간 (돔 바깥 오른쪽에서) ──
                Vector3 sidePos = At(Offset(planet, Offset(planet, shieldDir, 55f, right), -10f, forward), 12f);
                cam.transform.position = sidePos;
                cam.transform.rotation = Quaternion.LookRotation(At(shieldDir, 10f) - sidePos, up);
                cam.fieldOfView = 55f;
                Meteor absorbed = gm.Waves.SpawnMeteorAt(MeteorSize.Small, At(Offset(planet, shieldDir, 14f, right), 19f));
                absorbed.enabled = false; // 직접 Advance 로 한 번만 진행해서 돔에 닿게 한다 (자기 Update 가 떨어뜨리지 않게)
                absorbed.Advance(0.001f);
                Assert.IsFalse(absorbed.IsAlive, "돔에 닿아 흡수됐다");
                Assert.AreEqual(1, gm.Stats.MeteorsAbsorbed);
                Assert.AreEqual(375f, shield.Health, 1e-3f, "400 - 소형 25");
                yield return Shot(cam, "20_defense_shield_absorbing");
                Metric.Log($"신규 방어시설 컷: 돔 바깥 전경 카메라와 보호막 거리 {Vector3.Distance(overviewPos, shield.Center):F1}m (돔 반지름 {shield.Radius}m), 비행 중 미사일 나이 {flying.Age:F3}초, 레이저 빔 활성 {laser.BeamActive}, 흡수 후 보호막 {shield.Health}");

                // ── 21~23) 각 시설을 조준했을 때의 정보 패널 ──────────
                rig.enabled = true;
                cam.fieldOfView = gm.Config.player.firstPersonFov;
                rig.SetMode(CameraMode.FirstPerson);
                rig.SetPitch(0f);
                yield return new WaitForSeconds(0.4f);
                Vector3 aimUp = player.transform.up;
                Vector3 aimLook = Vector3.ProjectOnPlane(cam.transform.forward, aimUp).normalized;
                var aimer = player.GetComponent<PlayerInteractor>();
                Transform panel = hud.Canvas.transform.Find("Target");
                Assert.IsNotNull(panel, "조준 건물 정보 패널");
                var label = panel.Find("TargetText").GetComponent<UnityEngine.UI.Text>();

                IEnumerator AimAtNew<T>(GameObject prefab, string cutName, System.Action<T> setup, string[] expected) where T : Building
                {
                    T b = GameSceneDecor.Spawn<T>(gm, prefab, Offset(planet, aimUp, 7f, aimLook));
                    gm.Power.Connect(extractor, b);
                    setup?.Invoke(b);
                    yield return new WaitForSeconds(0.4f);
                    Assert.AreSame(b, aimer.AimedBuilding, cutName + ": 정면 7m 앞의 시설을 바라보고 있다");
                    Assert.IsTrue(panel.gameObject.activeInHierarchy, cutName + ": 패널이 보인다");
                    foreach (string piece in expected) StringAssert.Contains(piece, label.text, cutName + ": 패널 문구");
                    float panelWidth = ((RectTransform)panel).rect.width, panelHeight = ((RectTransform)panel).rect.height;
                    Assert.LessOrEqual(16f + label.preferredWidth, panelWidth, cutName + ": 가장 긴 줄이 패널 가로 안에 들어간다");
                    Assert.LessOrEqual(10f + label.preferredHeight, panelHeight, cutName + ": 모든 줄이 패널 세로 안에 들어간다");
                    Metric.Log($"조준 건물 정보 패널({b.DisplayName}): 텍스트 '{label.text.Replace("\n", " | ")}' / 가로 {16f + label.preferredWidth:F1} <= 패널 {panelWidth:F1}, 세로 {10f + label.preferredHeight:F1} <= 패널 {panelHeight:F1} (참조 해상도 1920x1080 기준 픽셀)");
                    yield return Shot(cam, cutName);
                    b.Dismantle();
                    yield return null;
                }

                yield return AimAtNew<MissileLauncher>(gm.Catalog.missileLauncherPrefab, "21_panel_missile_launcher", null,
                    new[] { "미사일 발사대", "재장전", "표적" });
                yield return AimAtNew<Laser>(gm.Catalog.laserPrefab, "22_panel_laser", null,
                    new[] { "레이저", "빔", "초당 피해", "표적" });
                yield return AimAtNew<ShieldGenerator>(gm.Catalog.shieldGeneratorPrefab, "23_panel_shield_generator",
                    s => s.SetHealth(0f), // 오프라인으로 두어 재가동 남은 시간(분:초) 표시를 함께 본다
                    new[] { "보호막 발생기", "꺼짐", "재가동까지", "상태", "오프라인" });
                Assert.IsNotNull(target);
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

        /// <summary>
        /// 탐지 시스템 + 레이더 (2차 5단계)가 눈으로 알아볼 만한지 확인하는 컷 (Game 씬을 따로 불러 쓴다). 추출기 Lv5 로 전력을 댄 레이더 둘을 세우고, 지표 앞쪽 200~340m 에
        /// 떨어질 운석 셋을 고도 150~310m 에 세운다 (웨이브와 같은 경로로 만들어 예상 낙하 지점이 있다). 운석을 허공에 세워 두려고 낙하 속도를 1m/s 로 바꿨다가 끝나면 되돌린다.
        /// 24: 레이더 가까이 / 25: 지상에서 올려다본 HUD 마커(마름모 + 고도 · 남은 시간) / 26: 위에서 내려다본 낙하 지점 표시(링 + 기둥) /
        /// 27: 레이더를 조준했을 때의 정보 패널 / 28: 레이더 둘이 올린 탐지 고도(2500m) 안의 고도 2000m 운석에는 마커가 있고 2800m 운석에는 없다.
        /// </summary>
        [UnityTest]
        public IEnumerator Capture_DetectionAndRadar_Screenshots()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;

            GameManager gm = GameManager.Instance;
            Assert.IsNotNull(gm, "Game 씬에 GameManager가 있어야 한다");
            Assert.IsNotNull(gm.Catalog.radarPrefab, "카탈로그에 레이더 프리팹");
            Assert.IsNotNull(gm.Catalog.impactMarkerPrefab, "카탈로그에 낙하 지점 표시 프리팹");
            Assert.IsNotNull(gm.Detection, "탐지 시스템");

            gm.CursorLockEnabled = false;
            gm.Waves.Running = false;
            Camera cam = gm.MainCamera;
            Planet planet = gm.Planet;
            planet.RotationSpeedDeg = 0f;
            PlayerController player = gm.Player;
            var rig = player.GetComponent<PlayerCameraRig>();
            var hud = Object.FindFirstObjectByType<HudView>();
            Assert.IsNotNull(hud, "HUD");
            yield return null;
            hud.AttachToCamera(cam);

            var saved = new float[3];
            for (int i = 0; i < 3; i++) saved[i] = gm.Config.meteors[i].fallSpeed;
            var meteors = new System.Collections.Generic.List<Meteor>();
            try
            {
                Vector3 up = player.transform.up;
                Vector3 forward = player.transform.forward;
                Vector3 right = player.transform.right;
                Vector3 At(Vector3 dir, float altitude) => planet.Center + dir.normalized * (planet.Radius + altitude);

                // 레이더 둘 + 추출기 Lv5 (전력)
                Vector3 radarADir = Offset(planet, Offset(planet, up, 24f, forward), -7f, right);
                Vector3 radarBDir = Offset(planet, Offset(planet, up, 34f, forward), 9f, right);
                var radarA = GameSceneDecor.Spawn<Radar>(gm, gm.Catalog.radarPrefab, radarADir);
                var radarB = GameSceneDecor.Spawn<Radar>(gm, gm.Catalog.radarPrefab, radarBDir);
                var extractor = GameSceneDecor.Spawn<Extractor>(gm, gm.Catalog.GetExtractorPrefab(5), Offset(planet, Offset(planet, up, 29f, forward), 22f, right));
                gm.Power.Connect(extractor, radarA);
                gm.Power.Connect(extractor, radarB);
                Assert.AreEqual(1f, radarA.Efficiency, 1e-4f);
                Assert.AreEqual(2500.0, gm.Detection.DetectionAltitudeAt(Offset(planet, up, 29f, forward)), 1e-3, "레이더 둘이 같은 구역: 500 + 2 x 1000");

                // 운석 셋: 지표 앞쪽 200~340m 에 떨어질 운석 (고도 150 / 230 / 310m)
                MeteorSize[] sizes = { MeteorSize.Small, MeteorSize.Medium, MeteorSize.Large };
                float[] ahead = { 210f, 280f, 340f };
                float[] side = { 40f, -50f, 10f };
                float[] altitudes = { 150f, 230f, 310f };
                for (int i = 0; i < 3; i++)
                {
                    Vector3 target = Offset(planet, Offset(planet, up, ahead[i], forward), side[i], right);
                    Meteor falling = gm.Waves.SpawnMeteorToTarget(sizes[i], target);
                    falling.Advance((gm.Config.wave.spawnAltitude - altitudes[i]) / falling.Settings.fallSpeed);
                    Assert.IsTrue(falling.IsAlive);
                    meteors.Add(falling);
                }
                for (int i = 0; i < 3; i++) gm.Config.meteors[i].fallSpeed = 1f; // 컷을 찍는 동안 허공에 세워 둔다 (끝나면 되돌린다)

                // ── 24) 레이더 가까이 ────────────────────────────
                // 접시가 향한 쪽(레이더의 앞)에서 조금 높이 서서 접시 윗면과 안테나가 보이게, 조준선이 레이더를 비켜 가게(정보 패널은 27번 컷에서 본다) 약간 비스듬히 본다
                rig.enabled = false;
                Vector3 closePos = radarA.transform.position + radarA.transform.forward * 12f + radarA.transform.up * 6f;
                cam.transform.position = closePos;
                cam.transform.rotation = Quaternion.LookRotation(radarA.transform.position + radarA.transform.up * 2.6f + radarA.transform.right * 2.4f - closePos, radarA.transform.up);
                cam.fieldOfView = 60f;
                yield return Shot(cam, "24_radar_closeup");

                // ── 25) 지상에서 올려다본 HUD 마커 ───────────────
                rig.enabled = true;
                cam.fieldOfView = gm.Config.player.firstPersonFov;
                rig.SetMode(CameraMode.FirstPerson);
                rig.SetPitch(24f);
                yield return new WaitForSeconds(0.5f);
                Assert.AreEqual(3, hud.DetectionMarkerCount, "HUD 마커 수 = 탐지 운석 수");
                var labels = new System.Collections.Generic.List<string>();
                for (int k = 0; k < hud.DetectionMarkerCount; k++) labels.Add(hud.DetectionMarkerShown(k) ? hud.DetectionMarkerLabel(k) : "(화면 밖)");
                Metric.Log($"HUD 탐지 마커 컷: 탐지 운석 {gm.Detection.DetectedCount}개, 마커 {hud.DetectionMarkerCount}개 중 화면에 보이는 것 {hud.VisibleDetectionMarkerCount}개, 라벨 {string.Join(" / ", labels)}");
                yield return Shot(cam, "25_detection_hud_markers");

                // ── 26) 위에서 내려다본 낙하 지점 표시 ───────────
                rig.enabled = false;
                Vector3 overviewPos = At(Offset(planet, up, -30f, forward), 80f);
                cam.transform.position = overviewPos;
                cam.transform.rotation = Quaternion.LookRotation(At(Offset(planet, up, 260f, forward), 30f) - overviewPos, up);
                cam.fieldOfView = 70f;
                yield return null;
                Assert.AreEqual(3, gm.ImpactMarkers.ActiveCount, "낙하 지점 표시 3개");
                var radii = new System.Collections.Generic.List<string>();
                for (int k = 0; k < gm.ImpactMarkers.ActiveCount; k++) radii.Add(gm.ImpactMarkers.ActiveMarker(k).RingRadius.ToString("F0") + "m");
                Metric.Log($"낙하 지점 표시 컷: 표시 {gm.ImpactMarkers.ActiveCount}개 (풀 {gm.ImpactMarkers.PoolSize}개), 링 반지름 {string.Join(" / ", radii)}");
                yield return Shot(cam, "26_impact_markers_from_above");

                // ── 27) 레이더를 조준했을 때의 정보 패널 ─────────
                rig.enabled = true;
                cam.fieldOfView = gm.Config.player.firstPersonFov;
                rig.SetMode(CameraMode.FirstPerson);
                rig.SetPitch(0f);
                yield return new WaitForSeconds(0.4f);
                Vector3 aimUp = player.transform.up;
                Vector3 aimLook = Vector3.ProjectOnPlane(cam.transform.forward, aimUp).normalized;
                var aimer = player.GetComponent<PlayerInteractor>();
                Transform panel = hud.Canvas.transform.Find("Target");
                Assert.IsNotNull(panel, "조준 건물 정보 패널");
                var label = panel.Find("TargetText").GetComponent<UnityEngine.UI.Text>();
                var aimed = GameSceneDecor.Spawn<Radar>(gm, gm.Catalog.radarPrefab, Offset(planet, aimUp, 7f, aimLook));
                gm.Power.Connect(extractor, aimed);
                yield return new WaitForSeconds(0.4f);
                Assert.AreSame(aimed, aimer.AimedBuilding, "정면 7m 앞의 레이더를 바라보고 있다");
                Assert.IsTrue(panel.gameObject.activeInHierarchy, "패널이 보인다");
                foreach (string piece in new[] { "레이더", "소비", "효율", "담당 반경", "1500m", "기여", "탐지 고도", "최대 7500m" }) StringAssert.Contains(piece, label.text, "패널 문구");
                float panelWidth = ((RectTransform)panel).rect.width, panelHeight = ((RectTransform)panel).rect.height;
                Assert.LessOrEqual(16f + label.preferredWidth, panelWidth, "가장 긴 줄이 패널 가로 안에 들어간다");
                Assert.LessOrEqual(10f + label.preferredHeight, panelHeight, "모든 줄이 패널 세로 안에 들어간다");
                Metric.Log($"조준 건물 정보 패널(레이더): 텍스트 '{label.text.Replace("\n", " | ")}' / 가로 {16f + label.preferredWidth:F1} <= 패널 {panelWidth:F1}, 세로 {10f + label.preferredHeight:F1} <= 패널 {panelHeight:F1} (참조 해상도 1920x1080 기준 픽셀)");
                yield return Shot(cam, "27_panel_radar");
                aimed.Dismantle();
                yield return null;

                // ── 28) 레이더가 올린 탐지 고도: 고도 2000m 운석에는 마커, 2800m 운석에는 마커 없음 ──
                foreach (Meteor m in meteors) Object.DestroyImmediate(m.gameObject);
                meteors.Clear();
                for (int i = 0; i < 3; i++) gm.Config.meteors[i].fallSpeed = saved[i]; // 이 컷은 실제 낙하 속도로 (2000m 운석이 컷을 찍는 동안 움직이는 거리는 20m 안팎)
                Vector3 highDir = Offset(planet, up, 900f, forward);
                Meteor detectedHigh = gm.Waves.SpawnMeteorToTarget(MeteorSize.Large, Offset(planet, highDir, 60f, right));
                detectedHigh.Advance((gm.Config.wave.spawnAltitude - 2000f) / detectedHigh.Settings.fallSpeed);
                Meteor hiddenHigh = gm.Waves.SpawnMeteorToTarget(MeteorSize.Large, Offset(planet, highDir, -60f, right));
                hiddenHigh.Advance((gm.Config.wave.spawnAltitude - 2800f) / hiddenHigh.Settings.fallSpeed);
                meteors.Add(detectedHigh);
                meteors.Add(hiddenHigh);
                rig.SetMode(CameraMode.FirstPerson);
                rig.SetPitch(58f);
                yield return new WaitForSeconds(0.5f);
                Assert.IsTrue(detectedHigh.IsTargetable, "고도 2000m <= 탐지 고도 2500m");
                Assert.IsFalse(hiddenHigh.IsTargetable, "고도 2800m > 탐지 고도 2500m");
                Assert.AreEqual(1, hud.DetectionMarkerCount, "마커는 탐지된 운석 하나에만");
                Metric.Log($"레이더 탐지 고도 컷: 레이더 2대(전력 100%) 구역의 탐지 고도 {gm.Detection.DetectionAltitudeFor(detectedHigh):F0}m, 고도 {detectedHigh.AltitudeMeters:F0}m 운석 탐지(마커 라벨 '{(hud.DetectionMarkerShown(0) ? hud.DetectionMarkerLabel(0) : "화면 밖")}'), 고도 {hiddenHigh.AltitudeMeters:F0}m 운석 미탐지(마커 없음)");
                yield return Shot(cam, "28_radar_detection_altitude");
            }
            finally
            {
                for (int i = 0; i < 3; i++) gm.Config.meteors[i].fallSpeed = saved[i];
            }
#else
            yield break;
#endif
        }

        /// <summary>
        /// 송전탑 (2차 6단계)이 눈으로 알아볼 만한지 확인하는 컷 (Game 씬을 따로 불러 쓴다). 송전탑 한 기를 세우고 반경 60m 안에 추출기 Lv5(전력) · 포탑 · 레이더 · 미사일 발사대를 둔 뒤
        /// 포탑과 추출기를 전선(청록)으로 이어 연결선(마젠타)과 구분이 되는지 본다.
        /// 29: 송전탑 가까이 / 30: 위에서 내려다본 연결선 / 31: 송전탑을 조준했을 때의 정보 패널 / 32: 두 번째 송전탑이 이은 체인(먼 레이저가 같은 망) / 33: 두 번째 송전탑 파괴 뒤(레이저로 가던 연결선이 사라짐).
        /// </summary>
        [UnityTest]
        public IEnumerator Capture_PylonNetwork_Screenshots()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;

            GameManager gm = GameManager.Instance;
            Assert.IsNotNull(gm, "Game 씬에 GameManager가 있어야 한다");
            Assert.IsNotNull(gm.Catalog.pylonPrefab, "카탈로그에 송전탑 프리팹");
            Assert.IsNotNull(gm.Catalog.pylonLinkMaterial, "카탈로그에 연결선 재질");
            Assert.IsNotNull(gm.PylonLinks, "송전탑 연결선 표시");

            gm.CursorLockEnabled = false;
            gm.Waves.Running = false;
            Camera cam = gm.MainCamera;
            Planet planet = gm.Planet;
            planet.RotationSpeedDeg = 0f;
            PlayerController player = gm.Player;
            var rig = player.GetComponent<PlayerCameraRig>();
            var hud = Object.FindFirstObjectByType<HudView>();
            Assert.IsNotNull(hud, "HUD");
            yield return null;
            hud.AttachToCamera(cam);

            Vector3 up = player.transform.up;
            Vector3 forward = player.transform.forward;
            Vector3 right = player.transform.right;
            Vector3 At(Vector3 dir, float altitude) => planet.Center + dir.normalized * (planet.Radius + altitude);

            // 송전탑 한 기(플레이어 앞 14m)와 반경 60m 안의 시설들: 추출기 Lv5(앞 30m 왼쪽 20m) · 포탑(앞 22m 오른쪽 22m) · 레이더(앞 50m 오른쪽 4m) · 미사일 발사대(앞 12m 왼쪽 34m)
            Vector3 pylonDir = Offset(planet, up, 14f, forward);
            var pylon = GameSceneDecor.Spawn<Pylon>(gm, gm.Catalog.pylonPrefab, pylonDir);
            var extractor = GameSceneDecor.Spawn<Extractor>(gm, gm.Catalog.GetExtractorPrefab(5), Offset(planet, Offset(planet, pylonDir, 16f, forward), -20f, right));
            var turret = GameSceneDecor.Spawn<Turret>(gm, gm.Catalog.turretPrefab, Offset(planet, Offset(planet, pylonDir, 8f, forward), 22f, right));
            var radar = GameSceneDecor.Spawn<Radar>(gm, gm.Catalog.radarPrefab, Offset(planet, Offset(planet, pylonDir, 36f, forward), 4f, right));
            var launcher = GameSceneDecor.Spawn<MissileLauncher>(gm, gm.Catalog.missileLauncherPrefab, Offset(planet, Offset(planet, pylonDir, -2f, forward), -34f, right));
            var lonely = GameSceneDecor.Spawn<Extractor>(gm, gm.Catalog.GetExtractorPrefab(2), Offset(planet, pylonDir, 70f, right)); // 반경 밖: 연결선이 없다
            gm.Power.Connect(extractor, turret); // 청록 전선: 연결선(마젠타)과 구분이 되는지 보려고 하나 둔다
            gm.Power.SyncPylonLinks();
            Assert.AreEqual(4, gm.Power.PylonLinks.Count, "송전탑 - 추출기 · 포탑 · 레이더 · 미사일 발사대 (70m 추출기는 반경 밖)");
            Assert.AreEqual(4, gm.PylonLinks.ActiveCount);
            Assert.AreEqual(1, gm.Wires.LineCount);
            Assert.IsFalse(gm.Power.IsPylonLinked(pylon, lonely));
            PowerGrid grid = pylon.Grid;
            Assert.AreEqual(90f, grid.Production);
            Assert.AreEqual(12f + 10f + new MissileLauncherConfig().energyConsumption, grid.Consumption, 1e-4f, "포탑 12 + 레이더 10 + 미사일 발사대 14");
            Assert.AreEqual(1f, grid.Satisfaction);

            // ── 29) 송전탑 가까이 ────────────────────────────
            rig.enabled = false;
            Vector3 closePos = pylon.transform.position - forward * 9f + up * 3.4f + right * 3.2f;
            cam.transform.position = closePos;
            cam.transform.rotation = Quaternion.LookRotation(pylon.transform.position + up * 4.6f - closePos, up);
            cam.fieldOfView = 62f;
            yield return Shot(cam, "29_pylon_closeup");

            // ── 30) 위에서 내려다본 연결선 ───────────────────
            Vector3 overviewPos = At(Offset(planet, up, -28f, forward), 42f);
            cam.transform.position = overviewPos;
            cam.transform.rotation = Quaternion.LookRotation(At(Offset(planet, up, 24f, forward), 3f) - overviewPos, up);
            cam.fieldOfView = 70f;
            yield return Shot(cam, "30_pylon_links_overview");
            Metric.Log($"송전탑 연결선 컷: 근접 간선 {gm.Power.PylonLinks.Count}개 = 마젠타 선 {gm.PylonLinks.ActiveCount}개, 청록 전선 {gm.Wires.LineCount}개, 반경 밖 추출기에는 선 없음, 송전탑 망 {grid.NodeIds.Count}개 시설 생산 {grid.Production} / 소비 {grid.Consumption} / 충족률 {grid.Satisfaction}");

            // ── 31) 송전탑을 조준했을 때의 정보 패널 ─────────
            rig.enabled = true;
            cam.fieldOfView = gm.Config.player.firstPersonFov;
            rig.SetMode(CameraMode.FirstPerson);
            rig.SetPitch(0f);
            yield return new WaitForSeconds(0.4f);
            Vector3 aimUp = player.transform.up;
            Vector3 aimLook = Vector3.ProjectOnPlane(cam.transform.forward, aimUp).normalized;
            var aimer = player.GetComponent<PlayerInteractor>();
            Transform panel = hud.Canvas.transform.Find("Target");
            Assert.IsNotNull(panel, "조준 건물 정보 패널");
            var label = panel.Find("TargetText").GetComponent<UnityEngine.UI.Text>();
            var aimed = GameSceneDecor.Spawn<Pylon>(gm, gm.Catalog.pylonPrefab, Offset(planet, aimUp, 7f, aimLook));
            yield return new WaitForSeconds(0.4f);
            Assert.AreSame(aimed, aimer.AimedBuilding, "정면 7m 앞의 송전탑을 바라보고 있다");
            Assert.IsTrue(panel.gameObject.activeInHierarchy, "패널이 보인다");
            foreach (string piece in new[] { "송전탑", "중계 전용", "반경 60m", "연결 건물", "송전탑 1개", "전력망", "생산 90", "충족률 100%", "망 안의 시설" }) StringAssert.Contains(piece, label.text, "패널 문구");
            Assert.Greater(aimed.LinkedBuildingCount, 0);
            float panelWidth = ((RectTransform)panel).rect.width, panelHeight = ((RectTransform)panel).rect.height;
            Assert.LessOrEqual(16f + label.preferredWidth, panelWidth, "가장 긴 줄이 패널 가로 안에 들어간다");
            Assert.LessOrEqual(10f + label.preferredHeight, panelHeight, "모든 줄이 패널 세로 안에 들어간다");
            Metric.Log($"조준 건물 정보 패널(송전탑): 텍스트 '{label.text.Replace("\n", " | ")}' / 가로 {16f + label.preferredWidth:F1} <= 패널 {panelWidth:F1}, 세로 {10f + label.preferredHeight:F1} <= 패널 {panelHeight:F1} (참조 해상도 1920x1080 기준 픽셀)");
            yield return Shot(cam, "31_panel_pylon");
            aimed.Dismantle();
            yield return null;

            // ── 32) 체인: 두 번째 송전탑(첫 송전탑에서 58m)이 먼 레이저(첫 송전탑에서 100m)를 같은 망으로 잇는다 ──
            var second = GameSceneDecor.Spawn<Pylon>(gm, gm.Catalog.pylonPrefab, Offset(planet, pylonDir, 58f, forward));
            var laser = GameSceneDecor.Spawn<Laser>(gm, gm.Catalog.laserPrefab, Offset(planet, Offset(planet, pylonDir, 100f, forward), 8f, right));
            gm.Power.SyncPylonLinks();
            Assert.IsTrue(gm.Power.IsPylonLinked(pylon, second));
            Assert.IsTrue(gm.Power.IsPylonLinked(second, laser));
            Assert.IsFalse(gm.Power.IsPylonLinked(pylon, laser), "첫 송전탑에서 레이저까지는 반경 밖");
            Assert.AreSame(pylon.Grid, laser.Grid, "체인으로 한 망");
            int linesWithChain = gm.PylonLinks.ActiveCount;
            rig.enabled = false;
            Vector3 chainPos = At(Offset(planet, up, -22f, forward), 58f);
            cam.transform.position = chainPos;
            cam.transform.rotation = Quaternion.LookRotation(At(Offset(planet, up, 62f, forward), 3f) - chainPos, up);
            cam.fieldOfView = 70f;
            yield return Shot(cam, "32_pylon_chain");

            // ── 33) 두 번째 송전탑이 부서진 뒤 ───────────────
            int chainGridNodes = laser.Grid.NodeIds.Count;
            second.Break();
            yield return null;
            Assert.IsFalse(gm.Power.IsPylonLinked(pylon, laser));
            Assert.AreNotSame(pylon.Grid, laser.Grid, "레이저는 송전탑의 망에서 떨어져 나갔다");
            Assert.AreEqual(1, laser.Grid.NodeIds.Count, "레이저 혼자인 망 (교전하지 않는 레이저는 소비 0 이라 충족률은 1 로 보인다)");
            Assert.Less(gm.PylonLinks.ActiveCount, linesWithChain, "레이저로 가던 연결선이 사라졌다");
            Metric.Log($"송전탑 체인 컷: 체인 연결선 {linesWithChain}개 -> 두 번째 송전탑 파괴 뒤 {gm.PylonLinks.ActiveCount}개, 레이저가 속한 망 시설 수 {chainGridNodes}개(체인) -> {laser.Grid.NodeIds.Count}개(혼자)");
            yield return Shot(cam, "33_pylon_destroyed_split");
            Assert.IsNotNull(radar);
            Assert.IsNotNull(launcher);
#else
            yield break;
#endif
        }

        /// <summary>
        /// 소행성 (2차 7단계) 컷 (Game 씬을 따로 불러 쓴다). 게임이 시작 때 만든 소행성 5개 중 지표에서 잘 보이는 것을 골라 찍는다.
        /// 34: 행성 지표에서 올려다본 소행성 / 35: 소행성 위 플레이어 1인칭 시점(소행성 가장자리라 행성이 지평선 위로 크게 보인다) / 36: 같은 자리의 3인칭 + 건물 /
        /// 37: 소행성으로 다가오는 대형 운석(충돌 1.8초 전) / 38: 충돌 직후(피해 범위 이펙트, 부서진 건물).
        /// </summary>
        [UnityTest]
        public IEnumerator Capture_Asteroids_Screenshots()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;

            GameManager gm = GameManager.Instance;
            Assert.IsNotNull(gm, "Game 씬에 GameManager가 있어야 한다");
            Assert.AreEqual(5, gm.Asteroids.Count, "게임 시작 때 소행성 5개가 만들어진다 (낮은 궤도 3 + 높은 궤도 2)");
            Assert.IsNotNull(gm.Catalog.asteroidPrefab, "카탈로그에 소행성 프리팹");
            Assert.AreEqual(6, CelestialBody.All.Count, "행성 + 소행성 5개");

            gm.CursorLockEnabled = false;
            gm.Waves.Running = false;
            Camera cam = gm.MainCamera;
            Planet planet = gm.Planet;
            planet.RotationSpeedDeg = 0f;
            PlayerController player = gm.Player;
            var rig = player.GetComponent<PlayerCameraRig>();
            var hud = Object.FindFirstObjectByType<HudView>();
            Assert.IsNotNull(hud, "HUD");
            yield return null;
            hud.AttachToCamera(cam);

            Vector3 sunToward = -RenderSettings.sun.transform.forward;
            // 플레이어의 시작점은 해가 머리 위에 있는 곳이라 하늘의 소행성은 어두운 면만 보인다 (해를 등지고 올려다봐야 밝은 면이 보인다).
            // 그래서 이 컷의 카메라는 해가 지평선 위 12도에 있는 지표 점(저녁 무렵)에 따로 둔다 - 해를 등지고 반대편 하늘의 소행성을 올려다본다.
            Vector3 sideways = Vector3.Cross(sunToward, planet.Axis);
            if (sideways.sqrMagnitude < 1e-6f) sideways = Vector3.Cross(sunToward, Vector3.right);
            Vector3 up = (sunToward * Mathf.Sin(12f * Mathf.Deg2Rad) + sideways.normalized * Mathf.Cos(12f * Mathf.Deg2Rad)).normalized;
            Vector3 eye = planet.Center + up * (planet.Radius + gm.Config.player.eyeHeight);

            // ── 34) 행성 지표에서 올려다본 소행성: 고도 20~70도, 7500m 안, 햇빛을 가장 많이 받는 (소행성, PlayTime) ──
            Asteroid best = null;
            double bestTime = 0.0, bestScore = -1.0;
            float bestElevation = 0f, bestDistance = 0f;
            foreach (Asteroid a in gm.Asteroids)
            {
                for (double t = 30.0; t < a.Orbit.periodSeconds; t += 5.0)
                {
                    Vector3 center = a.ExactCenterAt(t).ToVector3();
                    Vector3 toAsteroid = center - eye;
                    float distance = toAsteroid.magnitude;
                    float elevation = Mathf.Asin(Vector3.Dot(toAsteroid / distance, up)) * Mathf.Rad2Deg;
                    if (elevation < 20f || elevation > 70f || distance > 7500f) continue;
                    float lit = 0.5f * (1f + Vector3.Dot((eye - center).normalized, sunToward));   // 보이는 면 중 햇빛 받는 비율
                    if (lit > bestScore)
                    {
                        bestScore = lit;
                        best = a;
                        bestTime = t;
                        bestElevation = elevation;
                        bestDistance = distance;
                    }
                }
            }
            Assert.IsNotNull(best, "지표에서 올려다보이는 소행성이 있어야 한다");
            Assert.Greater(bestScore, 0.6, "햇빛을 받은 면이 보인다");
            gm.SetPlayTime(bestTime);
            foreach (Asteroid a in gm.Asteroids) a.UpdateOrbit();
            rig.enabled = false;
            cam.transform.position = eye;
            cam.transform.rotation = Quaternion.LookRotation(best.transform.position - eye, up);
            cam.fieldOfView = 28f;
            yield return null;
            cam.transform.rotation = Quaternion.LookRotation(best.transform.position - eye, up);
            var bodyRenderer = best.GetComponentInChildren<MeshRenderer>();
            Assert.IsTrue(GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(cam), bodyRenderer.bounds), "소행성이 화면 안에 있다");
            Metric.Log($"깊이 버퍼: 반전 Z {SystemInfo.usesReversedZBuffer}, 깊이/스텐실 포맷 {SystemInfo.GetGraphicsFormat(UnityEngine.Experimental.Rendering.DefaultFormat.DepthStencil)}, 카메라 near {cam.nearClipPlane} / far {cam.farClipPlane}");
            Metric.Log($"소행성 컷 34: {best.DisplayName} (PlayTime {bestTime:F0}초), 지표에서 고도 {bestElevation:F1}도 · 거리 {bestDistance:F0}m, 햇빛 받는 면 {bestScore:P0}, 카메라 FOV 28도, 지름 300m 의 시각 크기 {2f * Mathf.Atan(150f / bestDistance) * Mathf.Rad2Deg:F1}도");
            yield return Shot(cam, "34_asteroid_seen_from_the_planet_surface");

            // ── 35) 소행성 위 플레이어 시점: 행성 방향에 수직인 가장자리 점에 서서 행성을 바라본다 ──
            rig.enabled = true;
            cam.fieldOfView = gm.Config.player.firstPersonFov;
            Vector3 planetDir = (planet.Center - best.Center).normalized;
            Vector3 limb = Vector3.Cross(planetDir, planet.Axis).normalized;
            if (Vector3.Dot(limb, sunToward) < 0f) limb = -limb;
            player.EnterBody(best, limb);
            Assert.AreSame(best, player.CurrentBody);
            player.Step(0.001f, Vector2.zero, false, Vector3.SignedAngle(player.transform.forward, planetDir, player.transform.up));   // 행성 쪽을 본다
            Vector3 rowUp = limb;
            Vector3 rowForward = planetDir;
            Vector3 rowRight = Vector3.Cross(rowUp, rowForward).normalized;
            Vector3 front = Around(rowUp, 9f, rowForward, best.Radius);
            var limbSite = new List<Building>
            {
                SpawnOn<Turret>(best, gm.Catalog.turretPrefab, front),
                SpawnOn<Extractor>(best, gm.Catalog.GetExtractorPrefab(3), Around(front, 7f, rowRight, best.Radius)),
                SpawnOn<Pylon>(best, gm.Catalog.pylonPrefab, Around(front, -7f, rowRight, best.Radius)),
                SpawnOn<Radar>(best, gm.Catalog.radarPrefab, Around(rowUp, 17f, rowForward, best.Radius)),
            };
            rig.SetMode(CameraMode.FirstPerson);
            rig.SetPitch(14f);
            yield return new WaitForSeconds(0.5f);
            Assert.That(player.Altitude, Is.EqualTo(0f).Within(0.01f), "소행성 지표 위에 서 있다");
            Assert.That(Vector3.Distance(player.transform.position, best.Center), Is.EqualTo(best.Radius).Within(0.02f));
            Metric.Log($"소행성 컷 35: 플레이어가 {best.DisplayName} 의 행성 방향에 수직인 점에 서 있다 (CurrentBody {player.CurrentBody.DisplayName}, 고도 {player.Altitude:F4}m), 지평선까지 {Mathf.Sqrt(2f * best.Radius * gm.Config.player.eyeHeight):F1}m, 행성 시각 반지름 {Mathf.Asin(planet.Radius / (planet.Center - best.Center).magnitude) * Mathf.Rad2Deg:F1}도");
            yield return Shot(cam, "35_player_on_asteroid_first_person");

            // ── 36) 같은 자리의 3인칭 ──
            rig.SetMode(CameraMode.ThirdPerson);
            rig.SetPitch(-8f);
            yield return new WaitForSeconds(0.6f);
            yield return Shot(cam, "36_player_on_asteroid_third_person");
            foreach (Building b in limbSite) b.Dismantle();   // 충돌 컷에는 이 자리의 건물이 보이지 않게 치운다 (송전탑 연결선이 소행성 반대편 건물까지 이어져 화면을 어지럽힌다)

            // ── 37) 소행성으로 다가오는 대형 운석 (충돌 1.8초 전), 38) 충돌 직후 ──
            // 소행성의 '위쪽'(행성 반대 방향) 꼭대기에 서서 진행 방향을 본다. 소행성은 44~31 m/s 로 움직이므로 소행성 기준으로는 운석이 진행 방향 앞에서 비스듬히(낙하 20 m/s 와 소행성 속도의 합성) 다가온다.
            rig.SetMode(CameraMode.FirstPerson);
            MeteorConfig big = gm.Config.GetMeteor(MeteorSize.Large);
            // 충돌 시각: 소행성의 '위쪽' 꼭대기가 햇빛을 잘 받는 때 (소행성은 자전하지 않아 꼭대기의 밝기는 공전 위치로만 정해진다)
            double tc = gm.PlayTime + 40.0;
            float bestLight = -2f;
            for (double t = gm.PlayTime + 40.0; t < gm.PlayTime + 40.0 + best.Orbit.periodSeconds; t += 2.0)
            {
                float light = Vector3.Dot((best.ExactCenterAt(t).ToVector3() - planet.Center).normalized, sunToward);
                if (light > bestLight)
                {
                    bestLight = light;
                    tc = t;
                }
            }
            Assert.Greater(bestLight, 0.6f, "꼭대기에 햇빛이 비치는 시각이 있다");
            const double lead = 8.0;
            Vector3 radial = (best.ExactCenterAt(tc).ToVector3() - planet.Center).normalized;
            Vector3 velocity = (best.ExactCenterAt(tc + 0.5).ToVector3() - best.ExactCenterAt(tc - 0.5).ToVector3()).normalized;
            Vector3 ahead = Vector3.ProjectOnPlane(velocity, radial).normalized;
            Vector3 aheadRight = Vector3.Cross(radial, ahead).normalized;
            Vector3 impactDir = Around(radial, 14f, ahead, best.Radius);
            player.EnterBody(best, radial);
            player.Step(0.001f, Vector2.zero, false, Vector3.SignedAngle(player.transform.forward, ahead, player.transform.up));
            var doomed = new List<Building>
            {
                SpawnOn<Turret>(best, gm.Catalog.turretPrefab, Around(radial, 7f, ahead, best.Radius)),
                SpawnOn<Extractor>(best, gm.Catalog.GetExtractorPrefab(5), Around(impactDir, 4f, aheadRight, best.Radius)),
                SpawnOn<Pylon>(best, gm.Catalog.pylonPrefab, Around(impactDir, -4f, aheadRight, best.Radius)),
                SpawnOn<Radar>(best, gm.Catalog.radarPrefab, Around(impactDir, 10f, ahead, best.Radius)),
            };
            gm.Power.Connect(doomed[1], doomed[0]);
            Vector3 spawn = AsteroidCourse.ContactSpawn(planet.Center, best, big.fallSpeed, big.visualRadius, impactDir, tc, lead);
            CourseTruth truth = AsteroidCourse.Scan(best, planet.Center, V3d.From(spawn), big.fallSpeed, big.visualRadius, tc - lead, 2.0 * lead + 4.0);
            Assert.IsTrue(truth.Hit, "대형 운석 코스는 소행성에 닿는다");
            double contactError = OrbitTestUtil.AngleDeg(truth.ContactDirection, V3d.From(impactDir)) * System.Math.PI / 180.0 * best.Radius;
            Assert.Less(contactError, 2.0, "정답 접촉 지점이 계획한 충돌 지점(플레이어 앞 14m)에서 2m 이내");

            gm.SetPlayTime(tc - lead);
            foreach (Asteroid a in gm.Asteroids) a.UpdateOrbit();   // 점프한 시각의 위치로 직전 위치도 맞춘다 (첫 프레임의 소행성 이동 구간이 시각 점프가 되지 않게)
            Meteor meteor = gm.Waves.SpawnMeteorAt(MeteorSize.Large, spawn);
            Assert.IsNotNull(meteor);
            rig.SetPitch(12f);
            int guard = 0;
            while (gm.PlayTime < tc - 1.8 && meteor != null && meteor.IsAlive && guard++ < 200000) yield return null;
            Assert.IsTrue(meteor != null && meteor.IsAlive, "충돌 1.8초 전까지 운석이 날아온다");
            float untilContact = (float)(tc - gm.PlayTime);
            Metric.Log($"소행성 컷 37: 대형 운석(반지름 {big.visualRadius}m, 낙하 {big.fallSpeed} m/s)이 {best.DisplayName} 의 플레이어 앞 14m 로 다가온다 (꼭대기 햇빛 {bestLight:F2}). 계획한 충돌 지점과 정답 접촉 지점 차이 {contactError:F3}m, 충돌까지 {untilContact:F2}초 (PlayTime {gm.PlayTime:F2} / 충돌 {tc:F2}), 운석-소행성 상대 거리 {Vector3.Distance(meteor.transform.position, best.transform.position):F1}m");
            yield return Shot(cam, "37_meteor_approaching_the_asteroid");

            guard = 0;
            while (gm.Stats.AsteroidImpacts == 0 && guard++ < 200000) yield return null;
            Assert.AreEqual(1, gm.Stats.AsteroidImpacts, "운석이 소행성에 부딪혔다");
            double impactTime = gm.PlayTime;
            guard = 0;
            while (gm.PlayTime < impactTime + 0.15 && guard++ < 200000) yield return null;   // 충돌 이펙트(0.7초 동안 피해 반경까지 퍼진다)가 보일 만큼 흐른 뒤
            Assert.AreEqual(0, gm.Stats.MeteorImpacts);
            Assert.AreEqual(planet.MaxLife, planet.Life, "행성 생명력은 줄지 않는다");
            int destroyed = 0;
            foreach (Building b in doomed)
            {
                if (b == null || b.IsDestroyed) destroyed++;
            }
            Assert.AreEqual(doomed.Count, destroyed, "충돌 지점 30m 안의 건물이 모두 부서졌다");
            // 충돌 이펙트(피해 반경까지 퍼지는 반투명 구)가 지금 살아 있고 카메라 앞에 있는가
            int fxCount = 0;
            float fxScale = 0f, fxDistance = 0f;
            bool fxInView = false;
            foreach (Transform child in best.transform)   // 소행성에 부딪힌 충돌 이펙트는 소행성의 자식이라 소행성과 함께 움직인다 (월드에 고정하면 0.15초 만에 7m 뒤처졌다: s7v2 스크린샷에서 발견)
            {
                if (child.name != "ImpactFx" || !child.gameObject.activeInHierarchy) continue;
                fxCount++;
                fxScale = child.localScale.x;
                fxDistance = Vector3.Distance(cam.transform.position, child.position);
                fxInView = GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(cam), child.GetComponent<MeshRenderer>().bounds);
            }
            Assert.AreEqual(1, fxCount, "충돌 이펙트 구가 소행성을 따라 살아 있다");
            Assert.That(fxDistance, Is.EqualTo(14f).Within(1.5f), "이펙트 중심은 플레이어 앞 14m 의 충돌 지점");
            Assert.IsTrue(fxInView, "이펙트가 카메라 시야 안에 있다");
            Metric.Log($"소행성 컷 38 이펙트: 충돌 이펙트 구 {fxCount}개, 지름 {fxScale:F1}m, 카메라까지 {fxDistance:F1}m, 화면 안 {fxInView}");
            Metric.Log($"소행성 컷 38: 충돌 직후 - 소행성 충돌 카운터 {gm.Stats.AsteroidImpacts}, 행성 충돌 {gm.Stats.MeteorImpacts}, 행성 생명력 {planet.Life}/{planet.MaxLife}, 부서진 건물 {destroyed}/{doomed.Count}, 파편 {Debris.All.Count}개");
            yield return Shot(cam, "38_meteor_hit_the_asteroid");
#else
            yield break;
#endif
        }

        /// <summary>
        /// 로켓 (2차 8단계) 컷 (Game 씬을 따로 불러 쓴다). 39: 발사대 외형(가까이, 옆에 추출기 Lv2 청록 · 레이저를 놓아 색 비교) / 40: 목적지 선택 패널(소행성 H1 에 발사대를 지어 둔 상태) /
        /// 41: 이륙 직후의 로켓(3인칭) / 42: 순항 중 로켓(3인칭, HUD 비행 중 한 줄) / 43: 소행성 H1 도착(발사대 옆, 행성이 하늘에 보인다) /
        /// 44: 귀환 주의 줄이 뜬 목적지 패널(수정 라운드 11, 자원 300).
        /// </summary>
        [UnityTest]
        public IEnumerator Capture_Rocket_Screenshots()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;

            GameManager gm = GameManager.Instance;
            Assert.IsNotNull(gm, "Game 씬에 GameManager가 있어야 한다");
            Assert.IsNotNull(gm.Rockets, "로켓 시스템");
            Assert.AreEqual(5, gm.Asteroids.Count);
            Assert.IsNotNull(gm.Catalog.launchPadPrefab, "카탈로그에 발사대 프리팹");
            Assert.IsNotNull(gm.Catalog.rocketPrefab, "카탈로그에 로켓 프리팹");

            gm.CursorLockEnabled = false;
            gm.Waves.Running = false;
            Camera cam = gm.MainCamera;
            Planet planet = gm.Planet;
            planet.RotationSpeedDeg = 0f;
            PlayerController player = gm.Player;
            var rig = player.GetComponent<PlayerCameraRig>();
            var hud = Object.FindFirstObjectByType<HudView>();
            Assert.IsNotNull(hud, "HUD");
            yield return null;
            hud.AttachToCamera(cam);
            gm.Wallet.Add(1000);

            // ── 39) 발사대 외형 ──
            Vector3 up = player.transform.up, forward = player.transform.forward, right = player.transform.right;
            Vector3 padDir = Offset(planet, up, 14f, forward);
            LaunchPad pad = GameSceneDecor.Spawn<LaunchPad>(gm, gm.Catalog.launchPadPrefab, padDir);
            // 발사대 모델은 15m x 15m x 3m (임시 도형 시절 받침 지름 6m 보다 훨씬 크다): 옆의 추출기 · 레이저는 17m 떨어뜨리고 카메라도 멀리 둔다
            Extractor cyan = GameSceneDecor.Spawn<Extractor>(gm, gm.Catalog.GetExtractorPrefab(2), Offset(planet, padDir, 17f, right));
            Laser laser = GameSceneDecor.Spawn<Laser>(gm, gm.Catalog.laserPrefab, Offset(planet, padDir, -17f, right));
            Assert.AreSame(pad, LaunchPad.FirstOn(planet));
            rig.enabled = false;
            Vector3 padPos = pad.transform.position, padUp = pad.transform.up;
            Vector3 camPos = padPos - forward * 26f + right * 6f + padUp * 8f;
            cam.transform.position = camPos;
            cam.transform.rotation = Quaternion.LookRotation((padPos + padUp * 1.5f) - camPos, padUp);
            cam.fieldOfView = 55f;
            yield return null;
            Metric.Log($"로켓 컷 39: 발사대 {pad.DisplayName} (아트 모델 15m x 15m x 3m, 렌더러 {pad.GetComponentsInChildren<Renderer>().Length}개) 를 26m 뒤에서, 옆에 추출기 Lv2 / 레이저를 17m 간격으로 두어 크기 비교");
            yield return Shot(cam, "39_launch_pad_closeup");

            // ── 40) 목적지 선택 패널 (소행성 H1 에 발사대를 지어 두어 '발사대 있음' 줄이 보이게) ──
            Asteroid h1 = null;
            foreach (Asteroid a in gm.Asteroids) if (a.DisplayName == "소행성 H1") h1 = a;
            Assert.IsNotNull(h1);
            LaunchPad padH1 = SpawnOn<LaunchPad>(h1, gm.Catalog.launchPadPrefab, Vector3.up);
            Assert.AreSame(padH1, LaunchPad.FirstOn(h1));
            rig.enabled = true;
            rig.SetMode(CameraMode.FirstPerson);
            rig.SetPitch(6f);
            cam.fieldOfView = gm.Config.player.firstPersonFov;
            yield return null;
            yield return null;
            Assert.IsTrue(gm.Rockets.OpenPanel(pad, player));
            yield return null;
            yield return null;
            Assert.IsTrue(hud.RocketPanelShown, "목적지 선택 패널");
            string content = hud.RocketPanelContent;
            StringAssert.Contains("로켓 목적지 선택", content);
            StringAssert.Contains("현재 천체  행성", content);
            StringAssert.Contains("소행성 H1   발사대 있음", content, "H1 줄은 발사대 있음");
            StringAssert.Contains("소행성 L1   발사대 없음", content);
            Assert.IsFalse(gm.PlayerControlActive, "패널이 열려 있는 동안 조작이 막힌다");
            var panelRect = (RectTransform)hud.Canvas.transform.Find("RocketPanel");
            Assert.IsNotNull(panelRect);
            Metric.Log($"로켓 컷 40: 목적지 선택 패널 - 내용 '{content.Replace("\n", " | ")}' / 패널 크기 {panelRect.rect.width:F0}x{panelRect.rect.height:F0} (참조 해상도 1920x1080 기준 픽셀)");
            yield return Shot(cam, "40_rocket_destination_panel");

            // ── 44) 귀환 주의 줄 (수정 라운드 11): 자원 300 이면 발사 뒤 150 이 남아 발사대 없는 소행성(귀환 250)은 위험, H1(발사대 있음, 귀환 150)은 안전 ──
            int richWallet = gm.Wallet.Amount;
            Assert.IsTrue(gm.Wallet.TrySpend(richWallet - 300));
            yield return null;
            yield return null;
            string warnContent = hud.RocketPanelContent;
            string expectedWarning = HudView.RocketStrandWarningText(new[] { 1, 2, 3, 5 }, 300 - gm.Config.rocket.launchCost, gm.Config.rocket.launchCost, gm.Config.build.launchPadCost);
            StringAssert.Contains(expectedWarning, warnContent, "귀환 주의 줄 (H1 은 발사대가 있어 4번 제외)");
            Metric.Log($"로켓 컷 44: 귀환 주의 줄 - 자원 300 일 때 패널 내용 '{warnContent.Replace("\n", " | ")}' / 패널 크기 {panelRect.rect.width:F0}x{panelRect.rect.height:F0}");
            yield return Shot(cam, "44_rocket_strand_warning");
            gm.Wallet.Add(richWallet - 300);
            yield return null;
            yield return null;
            StringAssert.DoesNotContain("주의 [", hud.RocketPanelContent, "자원이 다시 넉넉하면 주의 줄이 사라진다");

            // ── 41) 이륙 / 42) 순항 / 43) 도착 ──
            int h1Index = -1;
            for (int i = 0; i < gm.Rockets.Destinations.Count; i++) if (gm.Rockets.Destinations[i].Body == h1) h1Index = i;
            Assert.GreaterOrEqual(h1Index, 0);
            int wallet = gm.Wallet.Amount;
            rig.enabled = false;   // 비행 컷은 카메라를 직접 놓는다 (3인칭 카메라는 5.5m 뒤라 로켓이 화면을 가득 채운다)
            Time.captureDeltaTime = 0.25f;
            yield return null;
            Assert.IsTrue(gm.Rockets.SelectDestination(h1Index), "소행성 H1 로 발사");
            Assert.AreEqual(wallet - gm.Config.rocket.launchCost, gm.Wallet.Amount);
            Assert.IsTrue(player.IsRiding);
            int guard = 0;
            while (gm.Rockets.IsFlying && gm.Rockets.Progress < 0.04 && guard++ < 400) yield return null;
            Assert.IsTrue(gm.Rockets.IsFlying);
            Assert.AreEqual(RocketPhase.Takeoff, gm.Rockets.Phase);
            float takeoffHeight = Vector3.Distance(gm.Rockets.Rocket.transform.position, pad.transform.position);
            // 41: 행성이 멈춰 있으니 발사대는 제자리다 - 땅 가까이의 고정 카메라가 발사대 위로 올라가는 로켓을 올려다본다
            Vector3 groundCam = padPos - forward * 36f + right * 8f + padUp * 2f;
            cam.transform.position = groundCam;
            cam.transform.rotation = Quaternion.LookRotation(padPos + padUp * 14f - groundCam, padUp);
            cam.fieldOfView = 66f;
            Metric.Log($"로켓 컷 41: 이륙 중 진행도 {gm.Rockets.Progress:F3}, 발사대 위 높이 {takeoffHeight:F1}m (이륙 높이 {gm.Config.rocket.takeoffAltitude}m), HUD 현재 천체 줄 '{hud.Status.LocationContent}'");
            yield return Shot(cam, "41_rocket_takeoff");

            // 42: 순항 중 - 카메라를 로켓에 붙여 옆에서 본다
            guard = 0;
            while (gm.Rockets.IsFlying && gm.Rockets.Progress < 0.45 && guard++ < 400) yield return null;
            Assert.AreEqual(RocketPhase.Cruise, gm.Rockets.Phase);
            StringAssert.StartsWith("비행 중 → 소행성 H1", hud.Status.LocationContent, "HUD 비행 중 한 줄 (2차 10단계: 상태 패널의 현재 천체 줄)");
            Transform rocketT = gm.Rockets.Rocket.transform;
            cam.transform.SetParent(rocketT, false);
            cam.transform.localPosition = new Vector3(13f, 3.5f, -10f);
            cam.transform.localRotation = Quaternion.LookRotation(new Vector3(0f, 2.5f, 0f) - new Vector3(13f, 3.5f, -10f), Vector3.up);
            cam.fieldOfView = 60f;
            Metric.Log($"로켓 컷 42: 순항 중 진행도 {gm.Rockets.Progress:F3}, 행성 중심 거리 {gm.Rockets.LastPosition.Length:F0}m, HUD '{hud.Status.LocationContent}'");
            yield return Shot(cam, "42_rocket_cruise");
            cam.transform.SetParent(null, true);   // 로켓이 사라질 때 카메라가 같이 없어지지 않게

            guard = 0;
            while (gm.Rockets.IsFlying && guard++ < 400) yield return null;
            Time.captureDeltaTime = 0f;
            Assert.IsFalse(gm.Rockets.IsFlying);
            Assert.AreEqual(0, Rocket.Active.Count);
            Assert.IsFalse(player.IsRiding);
            Assert.AreSame(h1, player.CurrentBody, "소행성 H1 에 도착");
            Assert.That(Mathf.Abs(player.Altitude), Is.LessThan(0.01f));
            float toPad = Vector3.Distance(player.transform.position, padH1.transform.position);
            Assert.That(toPad, Is.EqualTo(gm.Config.rocket.landingOffsetMeters).Within(0.1f), "발사대 옆 8m");

            // 43: 도착 - 소행성에 붙인 카메라가 발사대와 플레이어 뒤쪽(행성 반대쪽)에서 행성 쪽을 본다
            rig.enabled = true;   // 플레이어 모델이 3인칭에서 보이도록 카메라 장치를 잠깐 돌린다 (모델은 3인칭 전환 보간이 끝나야 켜진다)
            rig.SetMode(CameraMode.ThirdPerson);
            yield return new WaitForSeconds(0.5f);
            rig.enabled = false;
            Vector3 upA = player.transform.up;
            Vector3 toPlanetTangent = Vector3.ProjectOnPlane(planet.Center - player.transform.position, upA).normalized;
            Vector3 mid = 0.5f * (player.transform.position + padH1.transform.position);
            Vector3 toPlanet3D = (planet.Center - mid).normalized;
            float planetElevation = Mathf.Asin(Mathf.Clamp(Vector3.Dot(toPlanet3D, upA), -1f, 1f)) * Mathf.Rad2Deg;
            float lookPitch = Mathf.Clamp(planetElevation * 0.6f, 5f, 25f);
            Vector3 side = Vector3.Cross(upA, toPlanetTangent).normalized;
            Vector3 camWorld = mid - toPlanetTangent * 15f + side * 7f + upA * 3.0f;   // 옆으로 비껴 서야 발사대 뒤에 가려지지 않고 플레이어가 보인다
            Vector3 lookDirection = Vector3.RotateTowards((mid + toPlanetTangent * 8f - camWorld).normalized, upA, lookPitch * Mathf.Deg2Rad, 0f);
            cam.transform.SetParent(h1.transform, true);
            cam.transform.position = camWorld;
            cam.transform.rotation = Quaternion.LookRotation(lookDirection, upA);
            cam.fieldOfView = 66f;
            Metric.Log($"로켓 컷 43: 소행성 H1 도착 - 고도 {player.Altitude:F5}m, 발사대까지 {toPad:F2}m, 행성 방향 고도각 {planetElevation:F1}도 (카메라 피치 {lookPitch:F1}도), 자원 {gm.Wallet.Amount}, HUD '{hud.Status.LocationContent}'");
            yield return Shot(cam, "43_arrived_on_the_asteroid");
            cam.transform.SetParent(null, true);
#else
            yield break;
#endif
        }

        /// <summary>
        /// 소행성 위 건설 + 송전 3단계 (2차 9단계) 컷 (Game 씬을 따로 불러 쓴다). 45: 소행성 위 시설(포탑 · 추출기 · 송전탑 · 레이더 · 미사일 발사대 · 레이저, 전선) 3인칭 /
        /// 46: 소행성 추출기 조준 패널('소행성 ×0.5') / 47: 행성 위 송신기 · 수신기와 연결선(옆에 추출기 Lv5 금색 · 레이더 연두 · 송전탑 마젠타를 두어 색 비교) /
        /// 48: 행성 지표의 송신기에서 하늘의 소행성 L1 수신기로 뻗는 연결선 / 49: 송신기를 조준했을 때의 패널(연결됨) / 50: 같은 송신기를 소행성이 지평선 너머로 넘어간 시각에 조준했을 때의 패널(끊김, 선 없음).
        /// </summary>
        [UnityTest]
        public IEnumerator Capture_AsteroidFacilitiesAndRelays_Screenshots()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;

            GameManager gm = GameManager.Instance;
            Assert.IsNotNull(gm, "Game 씬에 GameManager가 있어야 한다");
            Assert.IsNotNull(gm.Transmission, "송신기-수신기 평가");
            Assert.IsNotNull(gm.TransmissionLinks, "연결선 표시");
            Assert.IsNotNull(gm.Catalog.transmitterPrefab);
            Assert.IsNotNull(gm.Catalog.receiverPrefab);
            Assert.AreEqual(5, gm.Asteroids.Count);

            gm.CursorLockEnabled = false;
            gm.Waves.Running = false;
            Camera cam = gm.MainCamera;
            Planet planet = gm.Planet;
            planet.RotationSpeedDeg = 0f;
            PlayerController player = gm.Player;
            var rig = player.GetComponent<PlayerCameraRig>();
            var aimer = player.GetComponent<PlayerInteractor>();
            var hud = Object.FindFirstObjectByType<HudView>();
            Assert.IsNotNull(hud, "HUD");
            yield return null;
            hud.AttachToCamera(cam);
            gm.Wallet.Add(5000);
            Vector3 sunToward = -RenderSettings.sun.transform.forward;
            Transform panel = hud.Canvas.transform.Find("Target");
            Assert.IsNotNull(panel, "조준 건물 정보 패널");
            var label = panel.Find("TargetText").GetComponent<UnityEngine.UI.Text>();

            // ── 45) 소행성 위 시설 (3인칭) ──
            Asteroid l1 = null;
            foreach (Asteroid a in gm.Asteroids) if (a.DisplayName == "소행성 L1") l1 = a;
            Assert.IsNotNull(l1);
            gm.SetPlayTime(0.0);
            foreach (Asteroid a in gm.Asteroids) a.UpdateOrbit();
            Vector3 planetDir = (planet.Center - l1.Center).normalized;
            Vector3 limb = Vector3.Cross(planetDir, planet.Axis).normalized;
            if (Vector3.Dot(limb, sunToward) < 0f) limb = -limb;
            player.EnterBody(l1, limb);
            player.Step(0.001f, Vector2.zero, false, Vector3.SignedAngle(player.transform.forward, planetDir, player.transform.up));   // 행성 쪽을 본다
            Vector3 rowUp = limb, rowForward = planetDir, rowRight = Vector3.Cross(rowUp, rowForward).normalized;
            Vector3 front = Around(rowUp, 10f, rowForward, l1.Radius);
            var onAsteroid = new List<Building>
            {
                SpawnOn<Turret>(l1, gm.Catalog.turretPrefab, front),
                SpawnOn<Extractor>(l1, gm.Catalog.GetExtractorPrefab(3), Around(front, 9f, rowRight, l1.Radius)),
                SpawnOn<Pylon>(l1, gm.Catalog.pylonPrefab, Around(front, -9f, rowRight, l1.Radius)),
                SpawnOn<Radar>(l1, gm.Catalog.radarPrefab, Around(Around(front, 8f, rowForward, l1.Radius), -3f, rowRight, l1.Radius)),
                SpawnOn<MissileLauncher>(l1, gm.Catalog.missileLauncherPrefab, Around(Around(front, 2f, rowForward, l1.Radius), 20f, rowRight, l1.Radius)),
                SpawnOn<Laser>(l1, gm.Catalog.laserPrefab, Around(Around(front, 2f, rowForward, l1.Radius), -20f, rowRight, l1.Radius)),
            };
            gm.Power.Connect(onAsteroid[1], onAsteroid[0]);   // 소행성 추출기 Lv3 -> 포탑: 소행성의 자식 전선 (청록)
            Assert.AreEqual(1, gm.Wires.LineCount);
            foreach (Building b in onAsteroid) Assert.AreSame(l1, b.Body, b.DisplayName + " 는 소행성 위");
            PowerGrid asteroidGrid = onAsteroid[1].Grid;
            Assert.AreEqual(19f, asteroidGrid.Production, 1e-4f, "소행성 추출기 Lv3 = 38 x 0.5");
            rig.SetMode(CameraMode.ThirdPerson);
            rig.SetPitch(-10f);
            yield return new WaitForSeconds(0.6f);
            Metric.Log($"소행성 컷 45: {l1.DisplayName} 위 시설 {onAsteroid.Count}개({string.Join(", ", onAsteroid.ConvertAll(b => b.DisplayName))}) + 전선 1개, 추출기 Lv3 출력 {onAsteroid[1].Production} (행성이라면 38), 망 [생산 {asteroidGrid.Production} / 소비 {asteroidGrid.Consumption} / 충족률 {asteroidGrid.Satisfaction}]");
            yield return Shot(cam, "45_asteroid_facilities");

            // ── 46) 소행성 추출기를 조준한 패널 ──
            rig.SetMode(CameraMode.FirstPerson);
            rig.SetPitch(0f);
            yield return new WaitForSeconds(0.4f);
            Vector3 aimUp = player.transform.up;
            Vector3 aimLook = Vector3.ProjectOnPlane(cam.transform.forward, aimUp).normalized;
            Extractor aimedExtractor = SpawnOn<Extractor>(l1, gm.Catalog.GetExtractorPrefab(5), Around(aimUp, 6f, aimLook, l1.Radius));
            yield return new WaitForSeconds(0.4f);
            Assert.AreSame(aimedExtractor, aimer.AimedBuilding, "정면 6m 앞의 소행성 추출기를 바라보고 있다");
            Assert.IsTrue(panel.gameObject.activeInHierarchy);
            foreach (string piece in new[] { "추출기 Lv.5", "출력  45", "기본 90", "소행성 ×0.5" }) StringAssert.Contains(piece, label.text, "패널 문구");
            StringAssert.DoesNotContain("생명력", label.text);
            float panelWidth = ((RectTransform)panel).rect.width, panelHeight = ((RectTransform)panel).rect.height;
            Assert.LessOrEqual(16f + label.preferredWidth, panelWidth, "가장 긴 줄이 패널 가로 안에 들어간다");
            Assert.LessOrEqual(10f + label.preferredHeight, panelHeight, "모든 줄이 패널 세로 안에 들어간다");
            Metric.Log($"조준 건물 정보 패널(소행성 추출기): 텍스트 '{label.text.Replace("\n", " | ")}' / 가로 {16f + label.preferredWidth:F1} <= 패널 {panelWidth:F1}, 세로 {10f + label.preferredHeight:F1} <= 패널 {panelHeight:F1} (참조 해상도 1920x1080 기준 픽셀)");
            yield return Shot(cam, "46_panel_asteroid_extractor");
            foreach (Building b in onAsteroid) b.Dismantle();
            aimedExtractor.Dismantle();

            // ── 47) 행성 위 송신기/수신기와 연결선 (옆에 추출기 Lv5 금색 · 레이더 연두 · 송전탑 마젠타) ──
            player.EnterBody(planet, planet.transform.InverseTransformDirection(aimUp));
            rig.enabled = true;
            rig.SetMode(CameraMode.FirstPerson);
            rig.SetPitch(0f);
            yield return new WaitForSeconds(0.4f);
            Vector3 up = player.transform.up, forward = player.transform.forward, right = player.transform.right;
            Vector3 siteCenter = Offset(planet, up, 22f, forward);
            Transmitter tx = GameSceneDecor.Spawn<Transmitter>(gm, gm.Catalog.transmitterPrefab, Offset(planet, siteCenter, -9f, right));
            Receiver rx = GameSceneDecor.Spawn<Receiver>(gm, gm.Catalog.receiverPrefab, Offset(planet, siteCenter, 9f, right));
            GameSceneDecor.Spawn<Extractor>(gm, gm.Catalog.GetExtractorPrefab(5), Offset(planet, Offset(planet, siteCenter, -5f, forward), -22f, right));
            GameSceneDecor.Spawn<Radar>(gm, gm.Catalog.radarPrefab, Offset(planet, Offset(planet, siteCenter, -5f, forward), 22f, right));
            Pylon sitePylon = GameSceneDecor.Spawn<Pylon>(gm, gm.Catalog.pylonPrefab, Offset(planet, Offset(planet, siteCenter, 12f, forward), 0f, right));
            Assert.AreEqual(PairResult.Paired, gm.Transmission.ClickPair(tx, rx, out string pairedText));
            Assert.AreEqual(TransmissionState.Connected, tx.State, "같은 행성 위 18m: 연결됨");
            Assert.AreEqual(1, gm.TransmissionLinks.ActiveCount, "연결선 1개");
            gm.TransmissionLinks.RefreshEndpoints();
            rig.enabled = false;
            Vector3 mid = 0.5f * (tx.transform.position + rx.transform.position);
            Vector3 relayCam = mid - forward * 16f + up * 3.2f + right * 5f;
            cam.transform.position = relayCam;
            cam.transform.rotation = Quaternion.LookRotation(mid + up * 3.4f - relayCam, up);
            cam.fieldOfView = 58f;
            Metric.Log($"송수신기 컷 47: 송신기-수신기 {Vector3.Distance(tx.transform.position, rx.transform.position):F1}m 간격, 상태 '{TransmissionMath.Label(tx.State)}', 알림 '{pairedText}', 연결선 {gm.TransmissionLinks.ActiveCount}개 굵기 {gm.TransmissionLinks.LineAt(0).widthMultiplier}m, 곁의 추출기 Lv5(금색) · 레이더(연두) · 송전탑(마젠타)과 색 비교, 송신기 [레몬] 수신기 [장밋빛]");
            yield return Shot(cam, "47_relays_closeup_with_link");
            sitePylon.Dismantle();   // 48 컷에는 송전탑 연결선(마젠타)이 섞이지 않게 치운다 (49 컷에서 다시 세운다)

            // ── 48) 지표의 송신기에서 하늘의 소행성 L1 수신기로 뻗는 연결선 ──
            gm.Transmission.Unpair(tx);
            Receiver sky = SpawnOn<Receiver>(l1, gm.Catalog.receiverPrefab, Vector3.up);   // 소행성의 위쪽 극 (PlayTime 0 의 로컬 방향 +Y)
            Assert.AreEqual(PairResult.Paired, gm.Transmission.ClickPair(tx, sky, out _));
            // 소행성이 송신기에 가장 가까운(= 연결된) 시각을 찾는다 (행성은 멈춰 있다)
            double bestTime = 0.0, bestDistance = double.MaxValue;
            double blockedTime = -1.0, outOfRangeTime = -1.0;
            for (double t = 0.0; t < l1.Orbit.periodSeconds; t += 2.0)
            {
                gm.SetPlayTime(t);
                foreach (Asteroid a in gm.Asteroids) a.UpdateOrbit();
                gm.Transmission.Evaluate();
                if (tx.State == TransmissionState.Connected && tx.PartnerDistance < bestDistance) { bestDistance = tx.PartnerDistance; bestTime = t; }
                if (tx.State == TransmissionState.Blocked && blockedTime < 0.0 && t > 100.0) blockedTime = t;
                if (tx.State == TransmissionState.OutOfRange && outOfRangeTime < 0.0 && t > 100.0) outOfRangeTime = t;
            }
            Assert.Less(bestDistance, 9000.0, "한 궤도 안에 연결되는 때가 있다");
            Assert.GreaterOrEqual(blockedTime, 0.0, "소행성이 지평선 너머로 넘어가 행성에 가려지는 때가 있다");
            gm.SetPlayTime(bestTime);
            foreach (Asteroid a in gm.Asteroids) a.UpdateOrbit();
            gm.Transmission.Evaluate();
            Assert.AreEqual(TransmissionState.Connected, tx.State);
            Assert.AreEqual(1, gm.TransmissionLinks.ActiveCount);
            gm.TransmissionLinks.RefreshEndpoints();
            Vector3 toSky = (sky.AntennaPosition - tx.AntennaPosition).normalized;
            Vector3 groundCam = tx.transform.position - Vector3.ProjectOnPlane(toSky, up).normalized * 11f + up * 1.7f + right * 1.5f;
            cam.transform.position = groundCam;
            cam.transform.rotation = Quaternion.LookRotation((tx.AntennaPosition + toSky * 420f) - groundCam, up);
            cam.fieldOfView = 64f;
            Metric.Log($"송수신기 컷 48: 행성 송신기 - {l1.DisplayName} 수신기 (PlayTime {bestTime:F0}초, 안테나 거리 {bestDistance:F0}m, 상태 '{TransmissionMath.Label(tx.State)}'), 연결선 굵기 {gm.TransmissionLinks.LineAt(0).widthMultiplier}m (먼 거리에서는 가늘게 보인다)");
            yield return Shot(cam, "48_relay_link_to_the_asteroid");

            // ── 49) 송신기를 조준한 패널 (연결됨) ──
            Vector3 stand = Offset(planet, siteCenter, -40f, forward);
            player.EnterBody(planet, planet.transform.InverseTransformDirection(stand));
            rig.enabled = true;
            rig.SetMode(CameraMode.FirstPerson);
            rig.SetPitch(0f);
            yield return new WaitForSeconds(0.4f);
            Vector3 lookDir = Vector3.ProjectOnPlane(cam.transform.forward, player.transform.up).normalized;
            tx.Dismantle();
            rx.Dismantle();
            Transmitter aimedTx = GameSceneDecor.Spawn<Transmitter>(gm, gm.Catalog.transmitterPrefab, Offset(planet, player.transform.up, 8f, lookDir));
            Vector3 lookRight = Vector3.Cross(player.transform.up, lookDir).normalized;
            GameSceneDecor.Spawn<Pylon>(gm, gm.Catalog.pylonPrefab, Offset(planet, Offset(planet, player.transform.up, 8f, lookDir), 9f, lookRight));   // 송신기 곁의 송전탑이 곁의 추출기 Lv5 · 레이더와 한 망으로 잇는다
            Assert.AreEqual(PairResult.Paired, gm.Transmission.ClickPair(aimedTx, sky, out _));
            gm.SetPlayTime(bestTime);
            foreach (Asteroid a in gm.Asteroids) a.UpdateOrbit();
            gm.Transmission.Evaluate();
            Assert.AreEqual(TransmissionState.Connected, aimedTx.State);
            yield return new WaitForSeconds(0.4f);
            Assert.AreSame(aimedTx, aimer.AimedBuilding, "정면 8m 앞의 송신기를 바라보고 있다");
            Assert.IsTrue(panel.gameObject.activeInHierarchy);
            foreach (string piece in new[] { "송신기", "중계 전용", "짝  수신기 · 소행성 L1", "거리", "최대 9000m", "상태  연결됨", "전력망", "충족률", "망 안의 시설" }) StringAssert.Contains(piece, label.text, "패널 문구");
            panelWidth = ((RectTransform)panel).rect.width;
            panelHeight = ((RectTransform)panel).rect.height;
            Assert.LessOrEqual(16f + label.preferredWidth, panelWidth, "가장 긴 줄이 패널 가로 안에 들어간다");
            Assert.LessOrEqual(10f + label.preferredHeight, panelHeight, "모든 줄이 패널 세로 안에 들어간다");
            Metric.Log($"조준 건물 정보 패널(송신기, 연결됨): 텍스트 '{label.text.Replace("\n", " | ")}' / 가로 {16f + label.preferredWidth:F1} <= 패널 {panelWidth:F1}, 세로 {10f + label.preferredHeight:F1} <= 패널 {panelHeight:F1} (참조 해상도 1920x1080 기준 픽셀)");
            yield return Shot(cam, "49_panel_transmitter_connected");

            // ── 50) 같은 송신기, 소행성이 지평선 너머로 넘어간 시각 (끊김: 행성에 가림), 연결선 없음 ──
            gm.SetPlayTime(blockedTime);
            foreach (Asteroid a in gm.Asteroids) a.UpdateOrbit();
            gm.Transmission.Evaluate();
            Assert.AreEqual(TransmissionState.Blocked, aimedTx.State);
            Assert.AreEqual(0, gm.TransmissionLinks.ActiveCount, "끊기면 선이 없다");
            yield return new WaitForSeconds(0.4f);
            Assert.AreSame(aimedTx, aimer.AimedBuilding);
            foreach (string piece in new[] { "송신기", "짝  수신기 · 소행성 L1", "상태  끊김: 행성에 가림" }) StringAssert.Contains(piece, label.text, "패널 문구");
            Assert.LessOrEqual(16f + label.preferredWidth, ((RectTransform)panel).rect.width);
            Assert.LessOrEqual(10f + label.preferredHeight, ((RectTransform)panel).rect.height);
            Metric.Log($"조준 건물 정보 패널(송신기, 끊김): 텍스트 '{label.text.Replace("\n", " | ")}' (PlayTime {blockedTime:F0}초), 연결선 {gm.TransmissionLinks.ActiveCount}개; 거리 초과로 끊기는 시각 예: {outOfRangeTime:F0}초");
            yield return Shot(cam, "50_panel_transmitter_blocked");
#else
            yield break;
#endif
        }

        /// <summary>
        /// 전역 HUD 정리 (2차 10단계) 컷 (Game 씬을 따로 불러 쓴다). 51: 보호막 없음(상태 패널 3줄: 현재 천체 · 낙하 구역 · 탐지 운석, 탐지 마커) / 52: 보호막 3기 가동(가장 낮은 체력) /
        /// 53: 재가동 중 + 무전력(목록 4줄 + 외 k기) / 54: 소행성 L1 위(현재 천체 이름) / 55: 로켓 비행 중('비행 중 → 목적지 (남은 시간)') /
        /// 56: 목적지 선택 화면(자원 충분: 보유 자원 · 선택 가능 번호) / 57: 목적지 선택 화면(자원 부족: 부족분 · 선택 가능 없음) / 58: 송신기를 첫 클릭한 전선 도구(짝짓기 안내 + 금빛 미리보기).
        /// 각 컷에서 HUD 글자를 단정하고, 상태 패널 글자가 패널 안에 들어가는지 잰다.
        /// </summary>
        [UnityTest]
        public IEnumerator Capture_Hud_Screenshots()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;

            GameManager gm = GameManager.Instance;
            Assert.IsNotNull(gm, "Game 씬에 GameManager가 있어야 한다");
            Assert.AreEqual(5, gm.Asteroids.Count);
            gm.CursorLockEnabled = false;
            gm.Waves.Running = false;
            Camera cam = gm.MainCamera;
            Planet planet = gm.Planet;
            planet.RotationSpeedDeg = 0f;
            PlayerController player = gm.Player;
            var rig = player.GetComponent<PlayerCameraRig>();
            var build = player.GetComponent<BuildController>();
            var aimer = player.GetComponent<PlayerInteractor>();
            var hud = Object.FindFirstObjectByType<HudView>();
            Assert.IsNotNull(hud, "HUD");
            yield return null;
            hud.AttachToCamera(cam);
            gm.Wallet.Add(600);
            float[] saved = new float[3];
            for (int i = 0; i < 3; i++) saved[i] = gm.Config.meteors[i].fallSpeed;
            float savedRegen = gm.Config.shield.regenPerSecond;
            try
            {
                gm.Config.shield.regenPerSecond = 0f;   // 컷을 찍는 동안 보호막 체력이 회복되지 않게 (끝나면 되돌린다)
                // 컷을 찍는 동안 운석이 움직이지 않게 낙하 속도를 1m/s 로 (끝나면 되돌린다)
                for (int i = 0; i < 3; i++) gm.Config.meteors[i].fallSpeed = 1f;
                Vector3 up = player.transform.up, forward = player.transform.forward, right = player.transform.right;
                Vector3 At(Vector3 dir, float altitude) => planet.Center + dir.normalized * (planet.Radius + altitude);
                HudConfig hudCfg = gm.Config.hud;

                string StatusReport(string cut)
                {
                    var sb = new System.Text.StringBuilder();
                    float widest = 0f;
                    for (int i = 0; i < hud.Status.VisibleRowCount; i++)
                    {
                        Assert.LessOrEqual(hud.Status.RowLabel(i).preferredWidth + 32f, hud.Status.PanelWidth, cut + ": 상태 패널 줄 " + i + " 글자가 패널 가로 안에 들어간다");
                        widest = Mathf.Max(widest, hud.Status.RowLabel(i).preferredWidth);
                        sb.Append(hud.Status.RowText(i)).Append(" | ");
                    }
                    return sb + "(가장 긴 줄 " + widest.ToString("F0") + " / 패널 안쪽 " + (hud.Status.PanelWidth - 32f).ToString("F0") + ", 패널 가로 " + hud.Status.PanelWidth.ToString("F0") + ")";
                }

                // ── 51) 보호막 없음: 탐지 운석 4개(고도 120m, 화면 안) + 미탐지 2개(고도 900m) ──
                gm.SetPlayTime(20 * 60.0);
                rig.SetMode(CameraMode.FirstPerson);
                rig.SetPitch(12f);
                for (int i = 0; i < 4; i++)
                {
                    Vector3 dir = Offset(planet, Offset(planet, up, 220f + i * 20f, forward), (i - 1.5f) * 50f, right);
                    gm.Waves.SpawnMeteorAt(i % 2 == 0 ? MeteorSize.Small : MeteorSize.Medium, At(dir, 120f + i * 25f));
                }
                for (int i = 0; i < 2; i++) gm.Waves.SpawnMeteorAt(MeteorSize.Small, At(Offset(planet, up, 600f, forward + right * (i * 2 - 1)), 900f));
                yield return new WaitForSeconds(0.5f);
                Assert.AreEqual(0, ShieldGenerator.Generators.Count);
                Assert.AreEqual("현재 천체  행성", hud.Status.LocationContent);
                StringAssert.StartsWith("낙하 구역 반경 ", hud.Status.ZoneContent);
                Assert.AreEqual("탐지 운석 4 / 전체 6", hud.Status.DetectionContent);
                Assert.AreEqual(string.Empty, hud.Status.ShieldContent, "보호막이 없으면 줄이 없다");
                Assert.AreEqual(HudLayout.StatusFixedRows, hud.Status.VisibleRowCount);
                Metric.Log($"HUD 컷 51: 보호막 없음 - 상태 패널 {StatusReport("51")} / 탐지 마커 {hud.DetectionMarkerCount}개(화면 안 {hud.VisibleDetectionMarkerCount}개)");
                yield return Shot(cam, "51_hud_without_shields");

                // ── 52) 보호막 3기 가동 (체력 35% · 70% · 100%) ──
                Extractor plant = GameSceneDecor.Spawn<Extractor>(gm, gm.Catalog.GetExtractorPrefab(5), Offset(planet, up, 520f, -forward));
                var shields = new List<ShieldGenerator>();
                for (int i = 0; i < 8; i++)
                {
                    Vector3 dir = Offset(planet, Offset(planet, up, 420f + (i % 4) * 90f, i < 4 ? -right : right), -300f - (i / 2) * 40f, forward);
                    ShieldGenerator s = GameSceneDecor.Spawn<ShieldGenerator>(gm, gm.Catalog.shieldGeneratorPrefab, dir);
                    shields.Add(s);
                    if (i < 6) gm.Power.Connect(plant, s);   // 소비 15 x 6 = 90 = 추출기 Lv5 생산 -> 충족률 100%
                }
                shields[0].SetHealth(140f);
                shields[1].SetHealth(280f);
                // 아직은 3기만 보이게 나머지 5기는 치워 둔다 (53 컷에서 다시 켠다)
                for (int i = 3; i < 8; i++) shields[i].gameObject.SetActive(false);
                yield return new WaitForSeconds(0.5f);
                Assert.AreEqual("보호막 3기: 가동 3 · 가장 낮은 체력 35%", hud.Status.RowText(3));
                Assert.AreEqual(1, hud.Status.ShieldRowCount, "재가동이 없으면 요약 한 줄");
                Metric.Log($"HUD 컷 52: 보호막 3기 가동 - 상태 패널 {StatusReport("52")}");
                yield return Shot(cam, "52_hud_shields_active");

                // ── 53) 재가동 중 6기 (목록 4줄 + 외 2기) + 무전력 1기 + 가동 1기 ──
                for (int i = 3; i < 8; i++) shields[i].gameObject.SetActive(true);
                // 전력은 인덱스 0..5 에만 이어져 있다 (6, 7 은 무전력). 1..5 를 재가동으로 만든다.
                for (int i = 1; i <= 5; i++)
                {
                    shields[i].SetHealth(0f);
                    shields[i].Tick(40f + i * 90f);
                }
                shields[6].SetHealth(0f);   // 전력이 없는 채로 꺼진 보호막: 무전력으로 센다 (카운트다운 멈춤)
                yield return new WaitForSeconds(0.5f);
                string shieldText = hud.Status.ShieldContent;
                StringAssert.StartsWith("보호막 8기: ", shieldText);
                StringAssert.Contains("재가동 5 (가장 빠른 ", shieldText);
                StringAssert.Contains("무전력 2", shieldText);
                StringAssert.Contains("외 1기", shieldText, "재가동 5기 중 4기는 목록, 나머지 1기는 '외 1기'");
                Assert.AreEqual(HudLayout.StatusMaxRows(hudCfg), hud.Status.VisibleRowCount, "보호막 줄이 가장 많은 상태");
                Metric.Log($"HUD 컷 53: 재가동 중 - 상태 패널 {StatusReport("53")}");
                yield return Shot(cam, "53_hud_shields_restarting");
                foreach (ShieldGenerator s in shields) s.gameObject.SetActive(false);
                plant.gameObject.SetActive(false);
                yield return null;

                // ── 54) 소행성 L1 위 ──
                Asteroid l1 = null;
                foreach (Asteroid a in gm.Asteroids) if (a.DisplayName == "소행성 L1") l1 = a;
                Assert.IsNotNull(l1);
                player.EnterBody(l1, Vector3.up);
                rig.SetPitch(8f);
                yield return new WaitForSeconds(0.5f);
                Assert.AreEqual("현재 천체  소행성 L1", hud.Status.LocationContent);
                Metric.Log($"HUD 컷 54: 소행성 L1 위 - 상태 패널 {StatusReport("54")}");
                yield return Shot(cam, "54_hud_on_asteroid");

                // ── 55) 로켓 비행 중 (소행성 L1 -> 행성) ──
                LaunchPad padL1 = SpawnOn<LaunchPad>(l1, gm.Catalog.launchPadPrefab, new Vector3(0.3f, 1f, 0f));
                Assert.IsTrue(gm.Rockets.Launch(padL1, player, planet), "소행성 L1 에서 행성으로 발사");
                Time.captureDeltaTime = 0.25f;
                yield return null;
                int guard = 0;
                while (gm.Rockets.IsFlying && gm.Rockets.Progress < 0.4 && guard++ < 400) yield return null;
                Assert.IsTrue(gm.Rockets.IsFlying);
                StringAssert.StartsWith("비행 중 → 행성 (", hud.Status.LocationContent);
                Assert.AreEqual(string.Empty, hud.PromptContent, "하단 안내 줄에는 비행 중 문구가 없다");
                Metric.Log($"HUD 컷 55: 비행 중(진행도 {gm.Rockets.Progress:F3}) - 상태 패널 {StatusReport("55")}");
                yield return Shot(cam, "55_hud_in_flight");
                guard = 0;
                while (gm.Rockets.IsFlying && guard++ < 400) yield return null;
                Time.captureDeltaTime = 0f;
                Assert.IsFalse(gm.Rockets.IsFlying);
                yield return null;
                Assert.AreEqual("현재 천체  행성", hud.Status.LocationContent, "행성에 착륙하면 현재 천체가 행성");

                // ── 56) 목적지 선택 화면 (자원 충분) / 57) (자원 부족) ──
                up = player.transform.up; forward = player.transform.forward; right = player.transform.right;
                LaunchPad padPlanet = GameSceneDecor.Spawn<LaunchPad>(gm, gm.Catalog.launchPadPrefab, Offset(planet, up, 14f, forward));
                Asteroid h1 = null;
                foreach (Asteroid a in gm.Asteroids) if (a.DisplayName == "소행성 H1") h1 = a;
                SpawnOn<LaunchPad>(h1, gm.Catalog.launchPadPrefab, Vector3.up);
                rig.enabled = true;
                rig.SetMode(CameraMode.FirstPerson);
                rig.SetPitch(6f);
                int wallet = gm.Wallet.Amount;
                if (wallet < 600) gm.Wallet.Add(600 - wallet);
                yield return new WaitForSeconds(0.3f);
                Assert.IsTrue(gm.Rockets.OpenPanel(padPlanet, player));
                yield return new WaitForSeconds(0.4f);
                Assert.IsTrue(hud.RocketPanelShown);
                HudRocketPanel panel = hud.RocketPanelView;
                StringAssert.Contains("현재 천체  행성   보유 자원 " + gm.Wallet.Amount, panel.HeaderLabel.text);
                Assert.AreEqual("지금 선택 가능  [1]~[5]", panel.SelectableLabel.text);
                var panelRect = (RectTransform)hud.Canvas.transform.Find("RocketPanel");
                Metric.Log($"HUD 컷 56: 목적지 선택(자원 {gm.Wallet.Amount}) - '{hud.RocketPanelContent.Replace("\n", " | ")}' / 패널 {panelRect.rect.width:F0}x{panelRect.rect.height:F0} 열 너비 {panel.ColumnWidth(0):F0}/{panel.ColumnWidth(1):F0}/{panel.ColumnWidth(2):F0}/{panel.ColumnWidth(3):F0}");
                yield return Shot(cam, "56_hud_rocket_panel");

                Assert.IsTrue(gm.Wallet.TrySpend(gm.Wallet.Amount - 120));
                yield return new WaitForSeconds(0.4f);
                Assert.AreEqual("지금 선택 가능  없음 (자원 부족)", panel.SelectableLabel.text);
                StringAssert.Contains("부족 30", panel.Cell(0, 3).text);
                Metric.Log($"HUD 컷 57: 목적지 선택(자원 120) - '{hud.RocketPanelContent.Replace("\n", " | ")}' / 패널 {panelRect.rect.width:F0}x{panelRect.rect.height:F0}");
                yield return Shot(cam, "57_hud_rocket_panel_short");
                gm.Rockets.ClosePanel();
                gm.Wallet.Add(600);
                // 행성 발사대는 모델이 15m 지름 3m 높이라(임시 도형 시절보다 훨씬 크다) 14m 앞에 둔 채로는 58번 컷의 '정면 9m 수신기' 조준선을 가린다: 치운다.
                Object.Destroy(padPlanet.gameObject);
                yield return null;

                // ── 58) 송신기를 첫 클릭한 전선 도구: 짝짓기 안내 + 금빛 미리보기 (정면 수신기를 가리키는 중) ──
                Vector3 aimUp = player.transform.up;
                Vector3 aimLook = Vector3.ProjectOnPlane(cam.transform.forward, aimUp).normalized;
                Receiver receiver = GameSceneDecor.Spawn<Receiver>(gm, gm.Catalog.receiverPrefab, Offset(planet, aimUp, 9f, aimLook));
                Transmitter transmitter = GameSceneDecor.Spawn<Transmitter>(gm, gm.Catalog.transmitterPrefab, Offset(planet, aimUp, 11f, -aimLook + player.transform.right));
                rig.SetPitch(8f);
                build.OpenMenu();
                build.SelectTool(BuildTool.Wire);
                build.HandleWireClick(transmitter);
                yield return new WaitForSeconds(0.5f);
                Assert.AreSame(receiver, aimer.AimedBuilding, "정면 9m 앞의 수신기를 바라보고 있다");
                StringAssert.Contains("송수신기 짝짓기:\n짝으로 지을 반대 종류(수신기)를 클릭", hud.MenuContent);
                Assert.IsNotNull(gm.Wires.PairingPreviewLine);
                Assert.IsTrue(gm.Wires.PairingPreviewLine.gameObject.activeSelf, "금빛 짝짓기 미리보기");
                Assert.IsFalse(gm.Wires.PreviewLine != null && gm.Wires.PreviewLine.gameObject.activeSelf, "청록 전선 미리보기는 꺼짐");
                var menuLabel = hud.Canvas.transform.Find("BuildMenu").Find("MenuText").GetComponent<UnityEngine.UI.Text>();
                Assert.LessOrEqual(18f + menuLabel.preferredWidth, ((RectTransform)hud.Canvas.transform.Find("BuildMenu")).rect.width, "안내 문구가 건설 메뉴 가로 안에 들어간다");
                Assert.LessOrEqual(14f + menuLabel.preferredHeight, ((RectTransform)hud.Canvas.transform.Find("BuildMenu")).rect.height, "건설 메뉴 세로 안");
                Metric.Log($"HUD 컷 58: 송신기를 첫 클릭 - 건설 메뉴 아래 안내 '{hud.MenuContent.Substring(hud.MenuContent.LastIndexOf("송수신기 짝짓기", System.StringComparison.Ordinal)).Replace("\n", " / ")}' / 글자 가로 {18f + menuLabel.preferredWidth:F1} <= 메뉴 {((RectTransform)hud.Canvas.transform.Find("BuildMenu")).rect.width:F0}");
                yield return Shot(cam, "58_hud_relay_pairing_hint");
                build.CloseMenu();
            }
            finally
            {
                Time.captureDeltaTime = 0f;
                for (int i = 0; i < 3; i++) gm.Config.meteors[i].fallSpeed = saved[i];
                gm.Config.shield.regenPerSecond = savedRegen;
            }
#else
            yield break;
#endif
        }

#if UNITY_EDITOR
        /// <summary>from 방향에서 heading(from 에 수직으로 투영한 접선 방향) 쪽으로 구(반지름 radius) 표면을 따라 meters 만큼 간 방향</summary>
        static Vector3 Around(Vector3 from, float meters, Vector3 heading, float radius)
        {
            Vector3 up = from.normalized;
            Vector3 tangent = Vector3.ProjectOnPlane(heading, up).normalized;
            Vector3 axis = Vector3.Cross(up, tangent).normalized;
            return Quaternion.AngleAxis(meters / radius * Mathf.Rad2Deg, axis) * up;
        }

        static T SpawnOn<T>(Asteroid body, GameObject prefab, Vector3 localDirection) where T : Building
        {
            Vector3 up = localDirection.normalized;
            GameObject go = Object.Instantiate(prefab, body.Center + up * body.Radius, SphereMath.SurfaceRotation(up, Vector3.forward), body.transform);
            return go.GetComponent<T>();
        }
#endif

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
