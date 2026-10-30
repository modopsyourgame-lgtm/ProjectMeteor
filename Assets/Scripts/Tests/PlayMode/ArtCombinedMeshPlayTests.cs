using System;
using System.Collections;
using System.Collections.Generic;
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
    /// 에셋 연결 6단계: 건물 프리팹의 부품(렌더러 수백 개)을 재질별 메시로 합친 것이 원래 부품과 똑같이 그려지는지 화소로 비교한다.
    /// 같은 건물을 같은 카메라 · 같은 조명(Game 씬의 항성광 + 그림자)에서 (가) 원래 부품만 켜고 (나) 합친 메시만 켜서 찍어 화소 차이를 센다.
    /// 움직이는 노드(Yaw / Pitch / 드릴 / 기어 / 피스톤 / 접시)를 돌려 둔 자세로도 비교해서, 합친 메시가 그 노드와 함께 움직이는지도 본다.
    /// 그래픽 장치가 있어야 한다 (-NoGraphics 에서는 건너뛴다).
    /// </summary>
    public class ArtCombinedMeshPlayTests
    {
        const int Width = 640;
        const int Height = 480;
        const string ScenePath = "Assets/Scenes/Game.unity";

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            yield return GameSceneDecor.UnloadGameScene();
        }

        static void SetCombined(GameObject instance, bool combined)
        {
            foreach (MeshRenderer r in instance.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.name == BuildPreview.IgnoredPartName || r.GetComponent<MeshFilter>() == null) continue;
                bool isCombined = r.name.StartsWith("Combined_");
                r.enabled = isCombined == combined;
            }
        }

        static IEnumerator Grab(Camera cam, List<Color32[]> output)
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
            output.Add(tex.GetPixels32());
            Object.Destroy(tex);
        }

        static Bounds BoundsOf(GameObject go)
        {
            bool first = true;
            Bounds b = default;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r.name == BuildPreview.IgnoredPartName) continue;
                if (first) { b = r.bounds; first = false; }
                else b.Encapsulate(r.bounds);
            }
            return b;
        }

        [UnityTest]
        public IEnumerator TheCombinedMeshes_RenderLikeTheOriginalParts_AtRestAndInAMovedPose()
        {
#if UNITY_EDITOR
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Metric.Log("합친 메시 화소 비교: 건너뜀 - 그래픽 장치가 Null(-NoGraphics)");
                Assert.Ignore("화소 비교는 실제 GPU 렌더(그래픽 모드)에서만 의미가 있다");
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
            player.gameObject.SetActive(false);
            var hud = Object.FindFirstObjectByType<HudView>();
            if (hud != null) hud.gameObject.SetActive(false);
            var rig = player.GetComponent<PlayerCameraRig>();
            if (rig != null) rig.enabled = false;
            Camera cam = gm.MainCamera;
            yield return null;

            Vector3 forward = player.transform.forward;
            Vector3 up = GameSceneDecor.Offset(planet, player.transform.up, 40f, forward);   // 플레이어 앞 40m 지표 점의 위쪽 (행성 중심에서 바깥쪽 방향)
            Vector3 spot = planet.Center + up * planet.Radius;
            PrefabCatalog catalog = gm.Catalog;

            var cases = new List<(string name, GameObject prefab, Action<GameObject> pose)>
            {
                ("Turret", catalog.turretPrefab, g =>
                {
                    var t = g.GetComponent<Turret>();
                    t.YawNode.Rotate(t.YawNode.TransformDirection(Vector3.forward), 70f, Space.World);
                    t.PitchNode.Rotate(t.PitchNode.TransformDirection(Vector3.right), 25f, Space.World);
                }),
                ("MissileLauncher", catalog.missileLauncherPrefab, g =>
                {
                    var l = g.GetComponent<MissileLauncher>();
                    l.YawNode.Rotate(l.YawNode.TransformDirection(Vector3.forward), -50f, Space.World);
                    l.PitchNode.Rotate(l.PitchNode.TransformDirection(Vector3.right), 30f, Space.World);
                }),
                ("Laser", catalog.laserPrefab, g =>
                {
                    var l = g.GetComponent<Laser>();
                    l.YawNode.Rotate(l.YawNode.TransformDirection(Vector3.forward), 110f, Space.World);
                    l.PitchNode.Rotate(l.PitchNode.TransformDirection(Vector3.right), 20f, Space.World);
                }),
                ("Radar", catalog.radarPrefab, g => g.GetComponent<Radar>().Dish.Rotate(0f, 0f, 77f, Space.Self)),
                ("Transmitter", catalog.transmitterPrefab, g =>
                {
                    var t = g.GetComponent<Transmitter>();
                    t.YawNode.Rotate(t.YawNode.TransformDirection(Vector3.forward), 60f, Space.World);
                    t.Dish.Rotate(t.Dish.TransformDirection(Vector3.right), -20f, Space.World);
                }),
                ("Extractor_L2", catalog.GetExtractorPrefab(2), g => g.GetComponent<ExtractorMotion>().Tick(1.3f, 1f)),
                ("Extractor_L5", catalog.GetExtractorPrefab(5), g => g.GetComponent<ExtractorMotion>().Tick(0.9f, 1f)),
                ("LaunchPad", catalog.launchPadPrefab, null),
                // 우주선 (3차 2단계): 움직이는 노드는 착륙 다리 3개 (로컬 X 둘레로 접는다). Spaceship 컴포넌트는 아래 루프가 꺼 둔다
                ("Spaceship", catalog.spaceshipPrefab, g =>
                {
                    foreach (Transform n in g.GetComponent<Spaceship>().GearNodes) n.Rotate(n.TransformDirection(Vector3.right), 82f, Space.World);
                }),
                ("ShieldGenerator", catalog.shieldGeneratorPrefab, null),
                ("Pylon", catalog.pylonPrefab, null),
                ("Receiver", catalog.receiverPrefab, g =>
                {
                    var r = g.GetComponent<Receiver>();
                    r.YawNode.Rotate(r.YawNode.TransformDirection(Vector3.forward), -80f, Space.World);
                    r.Dish.Rotate(r.Dish.TransformDirection(Vector3.right), 25f, Space.World);
                }),
                // 전선 기둥 (3차 3단계): 움직이는 노드가 없다. 등급마다 Accent 재질이 달라서, 꺼 둔 원래 부품과 합친 메시가 같은 등급 색으로 그려지는지도 이 비교가 본다
                ("WirePole_Mk1", catalog.wirePoleMk1Prefab, null),
                ("WirePole_Mk2", catalog.wirePoleMk2Prefab, null),
                ("WirePole_Mk3", catalog.wirePoleMk3Prefab, null),
            };

            var lines = new List<string>();
            var failures = new List<string>();
            float worstFraction = 0f;
            foreach ((string name, GameObject prefab, Action<GameObject> pose) in cases)
            {
                GameObject go = Object.Instantiate(prefab, spot, SphereMath.SurfaceRotation(up, forward), planet.transform);   // 건물 앞 = 플레이어 앞 방향
                go.name = name;
                // 방어시설 스크립트는 켜 두면 목표를 찾아 돌 수 있다: 이 비교에서는 자세를 우리가 정한다
                foreach (MonoBehaviour mb in go.GetComponents<MonoBehaviour>()) mb.enabled = false;
                var shield = go.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.name == BuildPreview.IgnoredPartName);
                if (shield != null) shield.enabled = false;   // 돔은 화면을 덮는다
                // 움직이는 자세 (비교는 이 자세와 정지 자세 둘 다)
                for (int pass = 0; pass < (pose != null ? 2 : 1); pass++)
                {
                    if (pass == 1) pose(go);
                    yield return null;
                    Physics.SyncTransforms();

                    SetCombined(go, false);
                    Bounds bounds = BoundsOf(go);
                    float fov = 40f;
                    cam.fieldOfView = fov;
                    Vector3 dir = Quaternion.AngleAxis(35f, up) * forward;   // 건물 앞쪽 옆에서 본다
                    dir = Quaternion.AngleAxis(-22f, Vector3.Cross(up, dir).normalized) * dir;
                    float distance = bounds.extents.magnitude * 1.2f / Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
                    cam.transform.SetPositionAndRotation(bounds.center + dir * distance, Quaternion.LookRotation(-dir, up));

                    var shots = new List<Color32[]>();
                    SetCombined(go, false);
                    yield return Grab(cam, shots);          // (가) 원래 부품
                    SetCombined(go, true);
                    yield return Grab(cam, shots);          // (나) 합친 메시
                    go.SetActive(false);
                    yield return Grab(cam, shots);          // (다) 건물 없음 (배경)
                    go.SetActive(true);

                    int total = Width * Height, differing = 0, visible = 0, pink = 0;
                    long sumDiff = 0;
                    for (int i = 0; i < total; i++)
                    {
                        Color32 a = shots[0][i], b = shots[1][i], bg = shots[2][i];
                        int d = Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Max(Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b)));
                        sumDiff += d;
                        if (d > 12) differing++;
                        int dbg = Mathf.Max(Mathf.Abs(a.r - bg.r), Mathf.Max(Mathf.Abs(a.g - bg.g), Mathf.Abs(a.b - bg.b)));
                        if (dbg > 12) visible++;
                        if (b.r > 200 && b.b > 200 && b.g < 90) pink++;
                    }
                    float meanDiff = sumDiff / (float)total;
                    string pose01 = pass == 0 ? "정지 자세" : "돌려 둔 자세";
                    Assert.Greater(visible, total * 0.02f, $"{name} ({pose01}): 건물이 화면에 보인다 ({visible} 화소)");
                    Assert.AreEqual(0, pink, $"{name} ({pose01}): 분홍색 화소");
                    // 같은 면이 겹친 부품은 합치면 깊이 순서가 조금 달라질 수 있어 가장자리 화소가 몇 개 다르다 (송전탑처럼 가는 격자는 가장자리 비율이 높다): 건물 화소의 2% 안쪽이면 같다고 본다
                    float fraction = differing / (float)Mathf.Max(1, visible);
                    worstFraction = Mathf.Max(worstFraction, fraction);
                    if (fraction >= 0.02f) failures.Add($"{name} ({pose01}): 다르게 그려진 화소 {differing} / 건물 화소 {visible} ({100f * fraction:F2}%)");
                    if (meanDiff >= 0.6f) failures.Add($"{name} ({pose01}): 평균 화소 차이 {meanDiff:F3}");
                    lines.Add($"{name} {pose01} 건물 화소 {visible} 중 다른 화소 {differing} ({100f * fraction:F2}%, 평균 차이 {meanDiff:F3}/255)");
                }
                Object.Destroy(go);
                yield return null;
            }
            Metric.Log($"합친 메시 화소 비교 (Game 씬 항성광 · 그림자, 640x480, 같은 카메라에서 원래 부품 대 합친 메시, 다른 화소는 건물 화소의 최대 {100f * worstFraction:F2}%): " + string.Join(" / ", lines));
            Assert.IsEmpty(failures, string.Join("\n", failures));
#else
            yield break;
#endif
        }
    }
}
