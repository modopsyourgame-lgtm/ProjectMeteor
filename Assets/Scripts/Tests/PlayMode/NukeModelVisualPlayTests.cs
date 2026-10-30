using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    public class NukeModelVisualPlayTests
    {
        RenderTexture target;
        Camera camera;
        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (camera != null) camera.targetTexture = null;
            if (target != null) { target.Release(); Object.Destroy(target); }
            yield return GameSceneDecor.UnloadGameScene();
        }

        [UnityTest]
        public IEnumerator CaptureClosed_Open_AndClearShaft_WithImportedMaterials()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            var gm = GameManager.Instance;
            GameSceneDecor.PrepareScene(gm);
            gm.CursorLockEnabled = false;
            gm.Waves.Running = false;
            gm.Planet.RotationSpeedDeg = 0;
            gm.Player.GetComponent<PlayerCameraRig>().enabled = false;
            var hud = Object.FindFirstObjectByType<HudView>();
            if (hud != null) hud.gameObject.SetActive(false);
            Vector3 up = gm.Player.transform.up;
            var go = Object.Instantiate(gm.Catalog.nukeSiloPrefab, gm.Planet.Center + up * gm.Planet.Radius,
                SphereMath.SurfaceRotation(up, gm.Player.transform.forward), gm.Planet.transform);
            var silo = go.GetComponent<NukeSilo>();
            silo.enabled = false;
            var round = silo.EnsureRound();
            camera = gm.MainCamera;
            camera.transform.SetPositionAndRotation(silo.transform.TransformPoint(new Vector3(13, 13, 18)),
                Quaternion.LookRotation(silo.transform.TransformPoint(new Vector3(0, 2, 0)) - silo.transform.TransformPoint(new Vector3(13, 13, 18)), up));
            // 모델 검사 조명. 실제 게임의 낮/밤 밝기와 구분해서 기록한다.
            var lightGo = new GameObject("Nuke model inspection light");
            lightGo.transform.SetParent(silo.transform, false);
            lightGo.transform.rotation = Quaternion.LookRotation(-up - silo.transform.forward, silo.transform.forward);
            var light = lightGo.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 2;
            target = new RenderTexture(1280, 720, 24);
            target.Create(); camera.targetTexture = target;
            string dir = Path.GetFullPath("TestResults/phase4/nuke-model"); Directory.CreateDirectory(dir);
            foreach (string state in new[] { "closed", "open", "clear" })
            {
                silo.SetHatchOpen(state == "closed" ? 0 : 1);
                if (state == "clear") round.transform.position = silo.transform.TransformPoint(Vector3.up * gm.Config.nuke.safeExitHeight);
                yield return null;
                yield return null;
                RenderTexture before = RenderTexture.active;
                RenderTexture.active = target;
                var tex = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); tex.Apply();
                RenderTexture.active = before;
                string path = Path.Combine(dir, state + ".png"); File.WriteAllBytes(path, tex.EncodeToPNG());
                int pink = 0; float peak = 0;
                foreach (Color32 c in tex.GetPixels32()) { if (c.r > 200 && c.b > 200 && c.g < 90) pink++; peak = Mathf.Max(peak, (c.r + c.g + c.b) / 765f); }
                Object.Destroy(tex);
                Assert.AreEqual(0, pink, "재질 누락 없음"); Assert.Greater(peak, .25f);
                Metric.Log("핵 모델 검사 조명 스크린샷: " + path);
            }
#else
            yield break;
#endif
        }
    }
}
