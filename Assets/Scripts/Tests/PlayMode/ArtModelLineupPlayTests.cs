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
    /// 에셋 연결 1단계 시각 확인: 가져온 아트 모델을 실제 Game 씬(항성광 + 블룸, 톤맵 없음)에 줄 세워 스크린샷을 남긴다.
    /// 미리보기 PNG(Blender Cycles 스튜디오 조명)와 눈으로 견줘 공유 재질의 밝기/색이 어울리는지 본다. 분홍색(재질 누락) 픽셀이 없는지도 센다.
    /// 저장 위치: 환경변수 METEOR_SHOT_DIR (VisualSmokePlayTests 와 같은 폴더), 파일 이름은 A_ 로 시작한다.
    /// 3차 2단계: 컷 A7 · A7b 가 우주선(전용 PBR 재질 4종)을 앞 · 뒤에서 찍는다.
    /// </summary>
    public class ArtModelLineupPlayTests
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

        /// <summary>모델 에셋을 천체 표면에 세운다 (모델 앞 = 플레이어 앞 방향). 에셋 루트는 회전 0 이고 그 아래 루트 노드가 FBX 축 변환을 들고 있다.</summary>
        static GameObject Place(GameManager gm, string model, Vector3 surfaceDir, Vector3 forward, float lift = 0f)
        {
#if UNITY_EDITOR
            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Models/" + model + ".fbx");
            Assert.IsNotNull(asset, model);
            Planet planet = gm.Planet;
            Vector3 up = surfaceDir.normalized;
            GameObject go = Object.Instantiate(asset, planet.Center + up * (planet.Radius + lift), SphereMath.SurfaceRotation(up, forward), planet.transform);
            go.name = model;
            return go;
#else
            return null;
#endif
        }

        static Bounds BoundsOf(IEnumerable<GameObject> objects)
        {
            bool first = true;
            Bounds b = default;
            foreach (GameObject go in objects)
            {
                foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
                {
                    if (first) { b = r.bounds; first = false; }
                    else b.Encapsulate(r.bounds);
                }
            }
            return b;
        }

        /// <summary>대상 경계가 화면에 꽉 차도록 3/4 시점(앞쪽 옆 위)에서 찍는다.</summary>
        static IEnumerator FrameAndShot(Camera cam, Bounds bounds, Vector3 up, Vector3 forward, Vector3 right, string name, float margin = 1.15f, float yawDeg = 35f, float pitchDeg = 22f, float minPeakLuma = 0.25f)
        {
            float fov = 40f;
            cam.fieldOfView = fov;
            Vector3 dir = Quaternion.AngleAxis(yawDeg, up) * forward;                       // 앞쪽에서 옆으로 돌린 방향
            dir = Quaternion.AngleAxis(-pitchDeg, Vector3.Cross(up, dir).normalized) * dir; // 위로 든다
            float radius = bounds.extents.magnitude;
            float distance = radius * margin / Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
            cam.transform.SetPositionAndRotation(bounds.center + dir * distance, Quaternion.LookRotation(-dir, up));
            yield return Shot(cam, name, minPeakLuma);
        }

        static IEnumerator Shot(Camera cam, string name, float minPeakLuma = 0.25f)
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
            float sumLuma = 0f, maxLuma = 0f;
            int pink = 0, saturatedWhite = 0;
            foreach (Color32 c in pixels)
            {
                float luma = (0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b) / 255f;
                sumLuma += luma;
                if (luma > maxLuma) maxLuma = luma;
                if (c.r > 200 && c.b > 200 && c.g < 90) pink++;          // 셰이더 오류 / 재질 누락의 분홍색 (255, 0, 255)
                if (c.r > 250 && c.g > 250 && c.b > 250) saturatedWhite++; // 흰색으로 날아간 픽셀
            }
            float mean = sumLuma / pixels.Length;
            Object.Destroy(tex);
            Metric.Log($"{name}: {path} (평균 밝기 {mean:F3}, 최대 {maxLuma:F2}, 분홍색 픽셀 {pink}, 흰색으로 날아간 픽셀 {saturatedWhite} = {100f * saturatedWhite / pixels.Length:F2}%)");
            Assert.AreEqual(0, pink, name + ": 분홍색(재질 누락) 픽셀");
            Assert.Greater(maxLuma, minPeakLuma, name + ": 화면이 어둡다");
        }

        [UnityTest]
        public IEnumerator Capture_ArtModelLineups()
        {
#if UNITY_EDITOR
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
            player.gameObject.SetActive(false);                    // 기본 도형 플레이어는 모델 줄 세우기에 필요 없다
            var hud = Object.FindFirstObjectByType<HudView>();
            if (hud != null) hud.gameObject.SetActive(false);
            Camera cam = gm.MainCamera;
            var rig = player.GetComponent<PlayerCameraRig>();
            if (rig != null) rig.enabled = false;
            yield return null;

            Vector3 up = player.transform.up, forward = player.transform.forward, right = player.transform.right;
            Vector3 origin = GameSceneDecor.Offset(planet, up, 30f, forward);   // 플레이어 앞 30m 근처의 평평한 곳

            Vector3 At(float along, float side) => GameSceneDecor.Offset(planet, GameSceneDecor.Offset(planet, origin, along, forward), side, right);

            // 1) 방어시설 + 송수신기 + 전선 기둥 (작은 것들): 앞쪽을 향해 한 줄
            string[] smalls = { "Turret", "MissileLauncher", "Laser", "ShieldGenerator", "InterplanetaryTransmitter", "InterplanetaryReceiver", "WirePole" };
            var row1 = new List<GameObject>();
            for (int i = 0; i < smalls.Length; i++) row1.Add(Place(gm, smalls[i], At(0f, (i - 3) * 5.5f), forward));
            yield return FrameAndShot(cam, BoundsOf(row1), up, forward, right, "A1_defense_row");

            // 2) 추출기 Lv1~5 (키 10 ~ 35m) 한 줄: 폭 8/11/14/18/24m 가 겹치지 않게 사이를 띄운다
            float[] widths = { 8f, 11f, 14f, 18f, 24f };
            var row2 = new List<GameObject>();
            float x = -50f;
            for (int i = 0; i < 5; i++)
            {
                x += widths[i] * 0.5f;
                row2.Add(Place(gm, "Extractor_Lv" + (i + 1), At(60f, x), forward));
                x += widths[i] * 0.5f + 4f;
            }
            yield return FrameAndShot(cam, BoundsOf(row2), up, forward, right, "A2_extractor_row", 1.1f, 25f, 14f);

            // 3) 송전탑 + 레이더 + 발사대 (큰 것들)
            var row3 = new List<GameObject>
            {
                Place(gm, "PowerTower", At(120f, -24f), forward),
                Place(gm, "Radar", At(120f, -8f), forward),
                Place(gm, "LaunchPad", At(120f, 14f), forward),
            };
            yield return FrameAndShot(cam, BoundsOf(row3), up, forward, right, "A3_tower_radar_pad", 1.15f, 30f, 18f);

            // 4) 운석 9종 (소 2m / 중 5m / 대 10m): 지표에서 크기별 한 줄, 균열 발광
            var row4 = new List<GameObject>();
            string[] sizes = { "Small", "Medium", "Large" };
            float[] rowAlong = { 180f, 200f, 235f };
            float[] lift = { 1.2f, 2.8f, 5.2f };
            for (int s = 0; s < 3; s++)
            {
                for (int v = 1; v <= 3; v++)
                {
                    float gap = s == 0 ? 4f : s == 1 ? 8f : 14f;
                    row4.Add(Place(gm, "Meteor_" + sizes[s] + "_0" + v, At(rowAlong[s], (v - 2) * gap + (s - 1) * 0f), forward, lift[s]));
                }
            }
            yield return FrameAndShot(cam, BoundsOf(row4), up, forward, right, "A4_meteors_nine", 1.1f, 20f, 24f);

            // 5) 파편 3종 (0.5m) 가까이 + 권총
            var row5 = new List<GameObject>();
            for (int i = 0; i < 3; i++) row5.Add(Place(gm, "Fragment_0" + (i + 1), At(260f, (i - 1) * 0.9f), forward, 0.3f));
            row5.Add(Place(gm, "Pistol", At(260f, 2.3f), forward, 0.6f));
            yield return FrameAndShot(cam, BoundsOf(row5), up, forward, right, "A5_fragments_pistol", 1.05f, 30f, 25f);

            // 6) 플레이어 (T 자세) + 미사일
            var row6 = new List<GameObject> { Place(gm, "Player", At(300f, 0f), forward), Place(gm, "Missile", At(300f, 2.4f), forward, 0.8f) };
            yield return FrameAndShot(cam, BoundsOf(row6), up, forward, right, "A6_player_missile", 1.1f, 25f, 10f);

            // 7) 우주선 (3차 2단계): 전용 PBR 재질 4종(같은 UV 아틀라스 · 노멀 · 금속성+매끄러움 · Emissive 에만 발광 맵)을 입힌 모델, 착륙 다리를 펼친 채 바닥에 앉은 모습 (원점 = 다리 바닥).
            //    이 장면은 하늘이 검어 환경 반사가 없다 - 금속부가 어떻게 보이는지는 이 컷(A7 앞쪽 · A7b 뒤쪽)을 사람이 눈으로 확인한다. 분홍색 픽셀 0 은 다른 컷과 같이 단정하고,
            //    어두운 올리브 도장이라 화면 최대 밝기 기준만 낮췄다 (0.12: 새까만 화면은 여전히 잡는다).
            var row7 = new List<GameObject> { Place(gm, "Spaceship", At(340f, 0f), forward) };
            yield return FrameAndShot(cam, BoundsOf(row7), up, forward, right, "A7_spaceship", 1.1f, 35f, 18f, 0.12f);
            yield return FrameAndShot(cam, BoundsOf(row7), up, forward, right, "A7b_spaceship_rear", 1.1f, 160f, 15f, 0.12f);
#else
            yield break;
#endif
        }
    }
}
