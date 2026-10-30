using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>실제 지표/조명/카메라에서 1.65m 눈높이의 300m 사거리 선이 지형 깊이에 가려지지 않는지 픽셀로 검증한다.</summary>
    public sealed class DefenseRangeVisibilityPlayTests
    {
        const int Width = 1280, Height = 720;
        bool saved;
        float oldTimeScale;
        IInputSource oldInput;
        Camera cam;
        RenderTexture target, oldTarget;

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (cam != null) cam.targetTexture = oldTarget;
            if (target != null)
            {
                target.Release();
                Object.Destroy(target);
                target = null;
            }
            if (saved)
            {
                Time.timeScale = oldTimeScale;
                GameInput.Source = oldInput;
                saved = false;
            }
            yield return GameSceneDecor.UnloadGameScene();
        }

        [UnityTest]
        public IEnumerator FirstPersonEyeHeight_OverlayIsVisibleBeyondTheGeometricHorizon()
        {
#if UNITY_EDITOR
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("1인칭 사거리 픽셀 검증에는 그래픽 장치가 필요합니다.");
            oldTimeScale = Time.timeScale;
            oldInput = GameInput.Source;
            saved = true;
            GameInput.Source = new FakeInput();
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            GameManager gm = GameManager.Instance;
            GameSceneDecor.PrepareScene(gm);
            Assert.IsNotNull(gm);
            gm.Waves.Running = false;
            gm.Planet.RotationSpeedDeg = 0f;
            gm.CursorLockEnabled = false;
            // 두 화면에서 오직 선의 표시만 다르게 한다. 시간/천체/애니메이션은 고정한다.
            Time.timeScale = 0f;
            PlayerController player = gm.Player;
            Planet planet = gm.Planet;
            Vector3 up = planet.UpAt(player.transform.position);
            Vector3 turretDirection = GameSceneDecor.Offset(planet, up, 10f, player.transform.forward);
            Turret turret = GameSceneDecor.Spawn<Turret>(gm, gm.Catalog.turretPrefab, turretDirection);
            player.EnterBody(planet, planet.transform.InverseTransformDirection(up), 0f,
                turret.transform.position - player.transform.position);
            PlayerCameraRig rig = player.GetComponent<PlayerCameraRig>();
            rig.SetMode(CameraMode.FirstPerson);
            rig.SetPitch(0f);
            rig.Place(1f);
            cam = gm.MainCamera;
            Assert.AreEqual(1.65f, gm.Config.player.eyeHeight, 0.0001f);
            Assert.AreEqual(CameraMode.FirstPerson, rig.Mode);
            Assert.AreEqual(1.65f, Vector3.Dot(cam.transform.position - player.transform.position, player.transform.up), 0.002f);
            Assert.AreEqual(300f, gm.Config.turret.range);
            Assert.IsNotNull(gm.Catalog.defenseRangeMaterial);
            Assert.AreEqual("ProjectMeteor/DefenseRangeOverlay", gm.Catalog.defenseRangeMaterial.shader.name);

            DefenseRangeView view = gm.DefenseRanges;
            view.enabled = false; // 선택/미리보기 동작은 DefenseRangePlayTests; 여기서는 동일 자세의 표시 전후만 비교한다.
            view.Show(planet, turret.transform.position, gm.Config.turret.range);
            Assert.AreSame(gm.Catalog.defenseRangeMaterial, view.LineAt(0).sharedMaterial);
            float visibleGroundReach = Mathf.Sqrt(2f * planet.Radius * gm.Config.player.eyeHeight) +
                Mathf.Sqrt(2f * planet.Radius * gm.Config.defenseRange.surfaceOffset);
            Assert.Greater(gm.Config.turret.range - 10f, visibleGroundReach,
                "이 위치는 일반 깊이 검사 재질이면 사거리 원 전체가 지평선 너머에 놓이는 회귀 조건이다.");
            target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            target.Create();
            Assert.IsTrue(target.IsCreated());
            oldTarget = cam.targetTexture;
            cam.targetTexture = target;
            HudView hud = Object.FindFirstObjectByType<HudView>();
            if (hud != null) hud.AttachToCamera(cam);
            string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "TestResults", "phase3"));
            Directory.CreateDirectory(directory);

            // Off -> on -> off 한 쌍 더: 시간/배경 변화가 아니라 선이 만드는 차이임을 확인한다.
            view.Hide();
            yield return null;
            yield return null;
            Color32[] off = ReadPixels(Path.Combine(directory, "P3_range_first_person_off.png"));
            view.Show(planet, turret.transform.position, gm.Config.turret.range);
            yield return null;
            yield return null;
            Color32[] on = ReadPixels(Path.Combine(directory, "P3_range_first_person_on.png"));
            view.Hide();
            yield return null;
            yield return null;
            Color32[] offAgain = ReadPixels(null);

            int cyanChanges = 0, backgroundChanges = 0, pink = 0;
            // 중앙의 지평선 영역만 비교해 HUD 글자/화면 모서리를 제외한다.
            for (int y = Height / 3; y < Height * 2 / 3; y++)
            for (int x = Width / 16; x < Width * 15 / 16; x++)
            {
                int i = y * Width + x;
                Color32 a = off[i], b = on[i], c = offAgain[i];
                if (b.g - a.g > 20 && b.b - a.b > 20 && b.g > b.r + 20 && b.b > b.r + 20) cyanChanges++;
                if (Mathf.Abs(c.r - a.r) + Mathf.Abs(c.g - a.g) + Mathf.Abs(c.b - a.b) > 30) backgroundChanges++;
                if (b.r > 200 && b.b > 200 && b.g < 90) pink++;
            }
            string report = $"First-person eye height: {gm.Config.player.eyeHeight:F2}m\n" +
                $"Turret range: {gm.Config.turret.range:F1}m; geometric ground reach: {visibleGroundReach:F2}m\n" +
                $"Central cyan changed pixels (on/off): {cyanChanges}; background changed pixels (off/off): {backgroundChanges}; pink pixels: {pink}\n";
            File.WriteAllText(Path.Combine(directory, "range-first-person.txt"), report);
            TestContext.WriteLine(report);
            Assert.AreEqual(0, pink, "셰이더 오류/재질 누락 없음");
            Assert.Greater(cyanChanges, 100, "실제 1인칭에서 사거리 선이 청록색으로 보인다");
            Assert.Greater(cyanChanges, backgroundChanges * 5, "선의 차이가 배경 프레임 차이보다 충분히 크다");
#else
            Assert.Ignore("저장된 Game 씬을 사용하는 Editor PlayMode 테스트입니다.");
            yield break;
#endif
        }

        Color32[] ReadPixels(string path)
        {
            RenderTexture previous = RenderTexture.active;
            Texture2D pixels = null;
            try
            {
                RenderTexture.active = target;
                pixels = new Texture2D(Width, Height, TextureFormat.RGB24, false, false);
                pixels.ReadPixels(new Rect(0f, 0f, Width, Height), 0, 0);
                pixels.Apply();
                if (path != null) File.WriteAllBytes(path, pixels.EncodeToPNG());
                return pixels.GetPixels32();
            }
            finally
            {
                RenderTexture.active = previous;
                if (pixels != null) Object.Destroy(pixels);
            }
        }
    }
}
