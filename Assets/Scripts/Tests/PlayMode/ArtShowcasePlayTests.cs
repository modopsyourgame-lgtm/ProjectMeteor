using System;
using System.Collections;
using System.Collections.Generic;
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
    /// <summary>
    /// 에셋 연결 6단계: 사람이 눈으로 보는 스크린샷 일괄 촬영 (Game 씬의 항성광 · 그림자 · 블룸, 1280x720). 파일 이름은 S 로 시작한다.
    ///  - S1: 행성 표면 기지 전경 (건물 14종을 점유 반경 규칙대로 겹치지 않게 놓은 기지를 플레이어 뒤쪽 위에서)
    ///  - S2: 건물 14종 가까이 (건물마다 한 장, 앞쪽 옆 3/4 시점)
    ///  - S3: 추출기 Lv1~5 나란히 + 플레이어 (크기 비교)
    ///  - S4: 3인칭 플레이어 (앞 · 뒤 · 옆, 차렷 자세와 오른손의 권총) + 1인칭 권총
    ///  - S5: 전선 기둥 Mk1 · Mk2 · Mk3 나란히 (3차 3단계: 같은 WirePole 모델에 꼭대기 접점의 Accent 색만 다르다 - 기지 건물 14종과 별개)
    /// 모든 컷에서 분홍색(재질 누락 / 셰이더 오류) 화소가 0 이고 흰색으로 날아간 화소가 거의 없는지 센다. 그래픽 장치가 있어야 한다.
    /// 저장 위치: 환경변수 METEOR_SHOT_DIR (없으면 TestResults/screenshots).
    /// </summary>
    public class ArtShowcasePlayTests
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

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            yield return GameSceneDecor.UnloadGameScene();
        }

        readonly List<string> report = new List<string>();
        int totalPink;
        float worstWhite;

        IEnumerator Shot(Camera cam, string name)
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
            int pink = 0, white = 0;
            float sum = 0f;
            foreach (Color32 c in pixels)
            {
                sum += (0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b) / 255f;
                if (c.r > 200 && c.b > 200 && c.g < 90) pink++;             // 셰이더 오류 / 재질 누락의 분홍색 (255, 0, 255)
                if (c.r > 250 && c.g > 250 && c.b > 250) white++;           // 흰색으로 날아간 픽셀
            }
            Object.Destroy(tex);
            totalPink += pink;
            float whiteFraction = white / (float)pixels.Length;
            worstWhite = Mathf.Max(worstWhite, whiteFraction);
            report.Add($"{name} (평균 밝기 {sum / pixels.Length:F2}, 분홍 {pink}, 흰색 {100f * whiteFraction:F2}%)");
            Assert.AreEqual(0, pink, name + ": 분홍색(재질 누락 / 셰이더 오류) 화소");
        }

        static Bounds BoundsOf(GameObject go)
        {
            bool first = true;
            Bounds b = default;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r.name == BuildPreview.IgnoredPartName || r is LineRenderer || r is TrailRenderer) continue;
                if (first) { b = r.bounds; first = false; }
                else b.Encapsulate(r.bounds);
            }
            return b;
        }

        static void Freeze(GameObject go)
        {
            foreach (MonoBehaviour mb in go.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb is PlayerAvatar) continue;   // 아바타는 자세 · 보이기를 직접 부른다
                mb.enabled = false;
            }
        }

        /// <summary>3/4 시점(앞쪽 옆 위)에서 대상 경계가 화면에 알맞게 차도록 찍는다</summary>
        IEnumerator FrameAndShot(Camera cam, Bounds bounds, Vector3 up, Vector3 forward, string name, float margin = 1.2f, float yawDeg = 35f, float pitchDeg = 18f, float fov = 40f)
        {
            cam.fieldOfView = fov;
            Vector3 dir = Quaternion.AngleAxis(yawDeg, up) * forward;
            dir = Quaternion.AngleAxis(-pitchDeg, Vector3.Cross(up, dir).normalized) * dir;
            float distance = bounds.extents.magnitude * margin / Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
            cam.transform.SetPositionAndRotation(bounds.center + dir * distance, Quaternion.LookRotation(-dir, up));
            yield return Shot(cam, name);
        }

        [UnityTest]
        public IEnumerator Capture_ArtShowcase_BasePanorama_BuildingCloseups_ExtractorLineup_AndThePlayer()
        {
#if UNITY_EDITOR
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Metric.Log("스크린샷 일괄 촬영: 건너뜀 - 그래픽 장치가 Null(-NoGraphics)");
                Assert.Ignore("스크린샷은 실제 GPU 렌더(그래픽 모드)에서만 의미가 있다");
            }
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;

            GameManager gm = GameManager.Instance;

            GameSceneDecor.PrepareScene(gm);
            Assert.IsNotNull(gm);
            gm.CursorLockEnabled = false;
            gm.Waves.Running = false;
            Planet planet = gm.Planet;
            planet.RotationSpeedDeg = 0f;
            PlayerController player = gm.Player;
            var hud = Object.FindFirstObjectByType<HudView>();
            if (hud != null) hud.gameObject.SetActive(false);
            var rig = player.GetComponent<PlayerCameraRig>();
            if (rig != null) rig.enabled = false;
            player.gameObject.SetActive(false);   // 진짜 플레이어는 치우고, 보여 줄 모델은 따로 세운다
            Camera cam = gm.MainCamera;
            PrefabCatalog catalog = gm.Catalog;
            FootprintConfig f = gm.Config.build.footprint;
            yield return null;

            Vector3 forward = player.transform.forward;
            Vector3 up0 = player.transform.up;
            Vector3 Dir(float along, float side) => GameSceneDecor.Offset(planet, GameSceneDecor.Offset(planet, up0, along, forward), side, player.transform.right);
            GameObject Spawn(GameObject prefab, Vector3 dir)
            {
                GameObject go = Object.Instantiate(prefab, planet.Center + dir * planet.Radius, SphereMath.SurfaceRotation(dir, forward), planet.transform);
                go.name = prefab.name;
                Freeze(go);
                var shieldDome = go.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.name == BuildPreview.IgnoredPartName);
                if (shieldDome != null) shieldDome.enabled = false;   // 돔은 화면을 덮는다
                return go;
            }

            // ── 기지 배치: 점유 반경 규칙(두 반경의 합 + 여백)대로 겹치지 않게 ──
            // 앞줄(플레이어에서 35m): 방어시설 · 송수신기 · 송전탑 · 레이더 / 뒷줄(75m): 추출기 Lv1~5 / 오른쪽 끝: 발사대
            var front = new List<(string name, GameObject prefab, float radius)>
            {
                ("Turret", catalog.turretPrefab, f.turret), ("MissileLauncher", catalog.missileLauncherPrefab, f.missileLauncher), ("Laser", catalog.laserPrefab, f.laser),
                ("ShieldGenerator", catalog.shieldGeneratorPrefab, f.shieldGenerator), ("Pylon", catalog.pylonPrefab, f.pylon), ("Radar", catalog.radarPrefab, f.radar),
                ("Transmitter", catalog.transmitterPrefab, f.transmitter), ("Receiver", catalog.receiverPrefab, f.receiver),
            };
            var spawned = new Dictionary<string, GameObject>();
            float x = 0f;
            var frontX = new List<float>();
            for (int i = 0; i < front.Count; i++)
            {
                x += i == 0 ? 0f : front[i - 1].radius + front[i].radius + f.gap + 2.5f;
                frontX.Add(x);
            }
            float frontCenter = (frontX.First() + frontX.Last()) * 0.5f;
            for (int i = 0; i < front.Count; i++) spawned[front[i].name] = Spawn(front[i].prefab, Dir(35f, frontX[i] - frontCenter));

            float back = 0f;
            var backX = new List<float>();
            for (int level = 1; level <= 5; level++)
            {
                back += level == 1 ? 0f : f.RadiusOf(BuildingKind.Extractor, level - 1) + f.RadiusOf(BuildingKind.Extractor, level) + f.gap + 4f;
                backX.Add(back);
            }
            float backCenter = (backX.First() + backX.Last()) * 0.5f;
            for (int level = 1; level <= 5; level++) spawned["Extractor_L" + level] = Spawn(catalog.GetExtractorPrefab(level), Dir(80f, backX[level - 1] - backCenter));
            spawned["LaunchPad"] = Spawn(catalog.launchPadPrefab, Dir(45f, frontX.Last() - frontCenter + f.receiver + f.launchPad + f.gap + 8f));
            Assert.AreEqual(14, spawned.Count, "기지의 건물 14종 (추출기 Lv1~5 포함, 전선 기둥 3종은 S5 컷에서 따로)");

            // 서 있는 플레이어 (3인칭 모습): 앞줄 앞 14m, 가운데에서 약간 왼쪽
            GameObject MakePlayer(Vector3 dir, Quaternion rotation)
            {
                GameObject p = Object.Instantiate(catalog.playerPrefab, planet.Center + dir * planet.Radius, rotation, planet.transform);
                p.name = "ShowcasePlayer";
                Freeze(p);
                foreach (Collider c in p.GetComponents<Collider>()) c.enabled = false;
                PlayerAvatar avatar = p.GetComponentInChildren<PlayerAvatar>();
                avatar.Apply(true, cam.transform);   // 3인칭: 몸체 보임, 권총은 오른손
                return p;
            }
            GameObject playerModel = MakePlayer(Dir(21f, -3f), SphereMath.SurfaceRotation(Dir(21f, -3f), forward));
            yield return null;

            // ── S1: 기지 전경 ──
            Vector3 camBase = planet.Center + Dir(-6f, 0f) * (planet.Radius + 6f);   // 플레이어 뒤 6m, 위 6m
            Bounds baseBounds = BoundsOf(spawned["Turret"]);
            foreach (GameObject g in spawned.Values) baseBounds.Encapsulate(BoundsOf(g));
            cam.fieldOfView = 68f;
            cam.transform.position = camBase;
            cam.transform.rotation = Quaternion.LookRotation(baseBounds.center + up0 * 6f - camBase, up0);
            yield return Shot(cam, "S1_base_panorama");
            // 같은 기지를 더 멀리서 (높은 곳)
            Vector3 camHigh = planet.Center + Dir(-70f, 0f) * (planet.Radius + 28f);
            cam.fieldOfView = 55f;
            cam.transform.position = camHigh;
            cam.transform.rotation = Quaternion.LookRotation(baseBounds.center - camHigh, up0);
            yield return Shot(cam, "S1b_base_overview_high");

            // ── S2: 건물 14종 가까이 ──
            foreach (KeyValuePair<string, GameObject> kv in spawned)
            {
                Vector3 up = (kv.Value.transform.position - planet.Center).normalized;
                Vector3 look = Vector3.ProjectOnPlane(forward, up).normalized;
                playerModel.SetActive(false);
                yield return FrameAndShot(cam, BoundsOf(kv.Value), up, look, "S2_closeup_" + kv.Key, 1.15f, 38f, 16f);
                playerModel.SetActive(true);
            }

            // ── S3: 추출기 Lv1~5 나란히 + 플레이어 ──
            var ex = Enumerable.Range(1, 5).Select(l => spawned["Extractor_L" + l]).ToList();
            Bounds exBounds = BoundsOf(ex[0]);
            foreach (GameObject g in ex) exBounds.Encapsulate(BoundsOf(g));
            GameObject scaleModel = MakePlayer(Dir(80f, backX[0] - backCenter - f.RadiusOf(BuildingKind.Extractor, 1) - 3f), SphereMath.SurfaceRotation(Dir(80f, 0f), forward));
            exBounds.Encapsulate(BoundsOf(scaleModel));
            playerModel.SetActive(false);
            Vector3 upS3 = (ex[2].transform.position - planet.Center).normalized;
            yield return FrameAndShot(cam, exBounds, upS3, Vector3.ProjectOnPlane(forward, upS3).normalized, "S3_extractors_lv1_to_lv5_with_player", 1.05f, 18f, 8f, 50f);
            Object.Destroy(scaleModel);

            // ── S4: 3인칭 플레이어 (앞 · 뒤 · 옆) + 1인칭 권총 ──
            foreach (GameObject g in spawned.Values) g.SetActive(false);
            playerModel.SetActive(true);
            Vector3 upP = (playerModel.transform.position - planet.Center).normalized;
            Vector3 fwdP = Vector3.ProjectOnPlane(forward, upP).normalized;
            Bounds pb = BoundsOf(playerModel);
            yield return FrameAndShot(cam, pb, upP, fwdP, "S4a_player_front", 1.25f, 30f, 6f, 35f);
            yield return FrameAndShot(cam, pb, upP, -fwdP, "S4b_player_back", 1.25f, 30f, 6f, 35f);
            yield return FrameAndShot(cam, pb, upP, Quaternion.AngleAxis(90f, upP) * fwdP, "S4c_player_side_pistol", 1.25f, 0f, 4f, 35f);
            // 오른손과 권총 가까이
            var avatarP = playerModel.GetComponentInChildren<PlayerAvatar>();
            Bounds hand = new Bounds(avatarP.PistolGrip.position, Vector3.one * 0.6f);
            yield return FrameAndShot(cam, hand, upP, Quaternion.AngleAxis(60f, upP) * fwdP, "S4d_pistol_in_hand_closeup", 1.0f, 0f, 8f, 35f);

            // 1인칭: 몸체는 안 보이고 권총이 화면 오른쪽 아래에 (카메라 앞)
            avatarP.Apply(false, cam.transform);
            cam.fieldOfView = gm.Config.player.firstPersonFov;
            Vector3 eye = playerModel.transform.position + upP * gm.Config.player.eyeHeight;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(Quaternion.AngleAxis(-4f, Vector3.Cross(upP, fwdP)) * fwdP, upP));
            foreach (GameObject g in spawned.Values) g.SetActive(true);
            avatarP.Apply(false, cam.transform);
            yield return Shot(cam, "S4e_first_person_pistol");

            // ── S5: 전선 기둥 Mk1 · Mk2 · Mk3 나란히 (3차 3단계: 같은 WirePole 모델, 꼭대기 접점의 Accent 색만 다르다) ──
            foreach (GameObject g in spawned.Values) g.SetActive(false);   // 기지 건물은 배경에서 뺀다 (기둥 뒤가 지표와 하늘뿐이어야 접점 색이 읽힌다)
            playerModel.SetActive(false);
            GameObject[] poleTiers = { catalog.wirePoleMk1Prefab, catalog.wirePoleMk2Prefab, catalog.wirePoleMk3Prefab };
            var poles = new List<GameObject>();
            for (int tier = 0; tier < poleTiers.Length; tier++) poles.Add(Spawn(poleTiers[tier], Dir(30f, (tier - 1) * 1.6f)));
            var poleAccents = new List<string>();
            foreach (GameObject pole in poles)
            {
                MeshRenderer accentMesh = pole.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(r => r.enabled && r.sharedMaterial != null && r.sharedMaterial.name.StartsWith("Art_Accent"));
                Assert.IsNotNull(accentMesh, pole.name + ": 그려지는 Accent 합친 메시");
                poleAccents.Add(accentMesh.sharedMaterial.name);
            }
            Assert.AreEqual(3, poleAccents.Distinct().Count(), "전선 기둥 세 등급의 Accent 재질이 모두 다르다: " + string.Join(", ", poleAccents));
            Bounds poleBounds = BoundsOf(poles[0]);
            foreach (GameObject g in poles) poleBounds.Encapsulate(BoundsOf(g));
            Vector3 upPole = (poles[1].transform.position - planet.Center).normalized;
            yield return FrameAndShot(cam, poleBounds, upPole, Vector3.ProjectOnPlane(forward, upPole).normalized, "S5_wire_poles_mk1_mk2_mk3", 1.15f, 28f, 14f, 36f);
            foreach (GameObject g in poles) Object.Destroy(g);

            Metric.Log($"스크린샷 일괄 촬영: {report.Count}장 모두 분홍색 화소 0 (합계 {totalPink}), 흰색으로 날아간 화소 최대 {100f * worstWhite:F2}% - " + string.Join(" / ", report));
            Assert.AreEqual(0, totalPink, "분홍색(재질 누락) 화소 합계");
#else
            yield break;
#endif
        }
    }
}
