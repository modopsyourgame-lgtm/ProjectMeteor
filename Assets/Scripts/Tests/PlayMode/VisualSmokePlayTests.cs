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

            // 건설 메뉴 (2차 4단계: 도구 3개 -> 6개, 5단계: 레이더 추가로 7개, 6단계: 송전탑 추가로 8개): 새 항목이 모두 보이고 패널 안에 들어간다
            Transform menuPanel = hud.Canvas.transform.Find("BuildMenu");
            Assert.IsNotNull(menuPanel, "건설 메뉴 패널");
            Assert.IsTrue(menuPanel.gameObject.activeInHierarchy, "메뉴가 열려 있다");
            var menuLabel = menuPanel.Find("MenuText").GetComponent<UnityEngine.UI.Text>();
            foreach (string piece in new[] { "[1]", "[2]", "[3]", "[4]", "[5]", "[6]", "[7]", "[8]", "추출기", "기관총 포탑", "전선", "미사일 발사대", "레이저", "보호막 발생기", "레이더", "송전탑" })
            {
                StringAssert.Contains(piece, menuLabel.text, "건설 메뉴 문구");
            }
            float menuWidth = ((RectTransform)menuPanel).rect.width, menuHeight = ((RectTransform)menuPanel).rect.height;
            Assert.LessOrEqual(18f + menuLabel.preferredWidth, menuWidth, "건설 메뉴: 가장 긴 줄이 패널 가로 안에 들어간다");
            Assert.LessOrEqual(14f + menuLabel.preferredHeight, menuHeight, "건설 메뉴: 모든 줄이 패널 세로 안에 들어간다");
            Metric.Log($"건설 메뉴(도구 8개): 텍스트 '{menuLabel.text.Replace("\n", " | ")}' / 가로 {18f + menuLabel.preferredWidth:F1} <= 패널 {menuWidth:F1}, 세로 {14f + menuLabel.preferredHeight:F1} <= 패널 {menuHeight:F1} (참조 해상도 1920x1080 기준 픽셀)");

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
