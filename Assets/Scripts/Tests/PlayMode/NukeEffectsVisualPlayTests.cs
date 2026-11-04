using System.Collections;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    public class NukeEffectsVisualPlayTests
    {
        Camera camera;
        RenderTexture target;
        GameManager gm;
        NukeEffects fx;
        float savedScale, savedCapture;
        int savedVsync, savedFps;
        bool saved;
        string dir;
        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (saved) { Time.timeScale = savedScale; Time.captureDeltaTime = savedCapture; QualitySettings.vSyncCount = savedVsync; Application.targetFrameRate = savedFps; }
            if (camera != null) camera.targetTexture = null;
            if (target != null) { target.Release(); Object.Destroy(target); }
            yield return GameSceneDecor.UnloadGameScene();
        }
        IEnumerator Load()
        {
#if UNITY_EDITOR
            savedScale = Time.timeScale; savedCapture = Time.captureDeltaTime; savedVsync = QualitySettings.vSyncCount; savedFps = Application.targetFrameRate; saved = true;
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            gm = GameManager.Instance;
            GameSceneDecor.PrepareScene(gm); gm.Waves.Running = false; gm.CursorLockEnabled = false; gm.Planet.RotationSpeedDeg = 0;
            gm.Player.GetComponent<PlayerCameraRig>().enabled = false;
            camera = gm.MainCamera; camera.fieldOfView = 60;
            target = new RenderTexture(1280, 720, 24); target.Create(); camera.targetTexture = target;
            fx = NukeEffects.Instance; fx.AttachToCamera(camera);
            dir = Path.GetFullPath("TestResults/phase4/nuke-effects"); Directory.CreateDirectory(dir);
            yield return null;
            Object.FindFirstObjectByType<HudView>().AttachToCamera(camera);
            Assert.AreEqual(RenderMode.ScreenSpaceCamera, Object.FindFirstObjectByType<HudView>().Canvas.renderMode);
#else
            yield break;
#endif
        }
        void View(Vector3 position, Vector3 look, Vector3 up) => camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(look - position, up));
        IEnumerator Capture(string name)
        {
            yield return null; yield return null;
            var old = RenderTexture.active; RenderTexture.active = target;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); image.Apply(); RenderTexture.active = old;
            int pink = 0;
            foreach (Color32 c in image.GetPixels32()) if (c.r > 200 && c.b > 200 && c.g < 90) pink++;
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), image.EncodeToPNG()); Object.Destroy(image);
            Assert.AreEqual(0, pink, "분홍 셰이더 오류 없음");
            Metric.Log("핵 연출 캡처: " + Path.Combine(dir, name + ".png"));
        }
        [UnityTest]
        public IEnumerator ActualWarning_Hatch_Launch_Flash_AndThreeCloudStages()
        {
            yield return Load();
            Time.timeScale = 0;
            Vector3 up = gm.Player.transform.up;
            var silo = GameSceneDecor.Spawn<NukeSilo>(gm, gm.Catalog.nukeSiloPrefab, up);
            var generator = GameSceneDecor.Spawn<Extractor>(gm, gm.Catalog.GetExtractorPrefab(5), GameSceneDecor.Offset(gm.Planet, up, 25, gm.Player.transform.right));
            Assert.IsTrue(gm.Wiring.TryConnect(generator, silo, out _));
            TestWorld.Fund(gm.Wallet, 0, 2170);
            for (int i = 0; i < 3; i++)
            {
                Vector3 position = silo.LaunchSocket.position + up * 450 + silo.transform.right * (180 + (i - 1) * 20);
                var meteor = Object.Instantiate(gm.Catalog.meteorPrefabs[0], position, Quaternion.identity).GetComponent<Meteor>();
                meteor.Init(MeteorSize.Small, gm);
            }
            Vector3 target = GameSceneDecor.Offset(gm.Planet, up, 600f, silo.transform.right);
            Vector3 local = gm.Planet.transform.InverseTransformDirection(target);
            double flight = silo.FlightSecondsTo(gm.Planet, local);
            Assert.IsTrue(silo.TryOrderStrike(gm.Planet, local, out string reason), reason);
            Assert.AreEqual(NukeState.Warning, silo.State); fx.Tick(0);
            View(silo.transform.TransformPoint(new Vector3(14, 14, 18)), silo.transform.position + up * 3, up);
            silo.Tick(1.5f);
            yield return Capture("01-warning");
            silo.Tick(1.5f); fx.Tick(0); Assert.AreEqual(NukeState.Launching, silo.State);
            yield return Capture("02-hatches-open");
            var missile = silo.FlyingMissile; missile.Step(.02f);
            missile.GetComponent<NukeExhaust>().Particles.Simulate(.1f, true, false);
            yield return Capture("03-launch");
            Vector3 ground = gm.Planet.transform.position + target * gm.Planet.Radius;
            View(ground - silo.transform.forward * 900 + up * 350, ground + up * 100, up);
            missile.Step((float)flight + 1f); Assert.IsTrue(silo.LastWarhead.HasExploded);
            Assert.Greater(fx.FlashAlpha, 0);
            yield return Capture("04-flash");
            fx.Tick(1); yield return Capture("05-cloud-1s");
            fx.Tick(5); yield return Capture("06-cloud-6s");
            fx.Tick(9); yield return Capture("07-cloud-15s");
            Assert.AreEqual(15, fx.LastCloud.Age, .001f);
            fx.Tick(5); Assert.AreEqual(0, fx.ActiveCloudCount);
        }
        [UnityTest]
        public IEnumerator CloudPerformance_SameRunSameCamera_BaseAndExplosion()
        {
            yield return Load();
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            Time.captureDeltaTime = 1f / 60f;
            Vector3 up = gm.Player.transform.up, forward = gm.Player.transform.forward;
            Vector3 center = gm.Player.transform.position + up * 300;
            View(center - forward * 900, center + up * 200, up);
            const int samples = 360;
            var rows = new StringBuilder("Editor PlayMode, Unity6000.3.14f1, 1280x720, 동일 실행/카메라, warmup60+360프레임, Stopwatch벽시계, GC는 에디터/시험러너 포함\n조건 | 평균ms | P95ms | GC B/frame | cloud age\n");
            using (var counters = new PerfCounters())
            {
                foreach (bool cloud in new[] { false, true })
                {
                    if (cloud) fx.Burst(center);
                    for (int i = 0; i < 60; i++) yield return null;
                    counters.Reset(); var times = new double[samples];
                    int missingCloudFrames = 0;
                    long previous = System.Diagnostics.Stopwatch.GetTimestamp();
                    for (int i = 0; i < samples; i++)
                    {
                        yield return null;
                        long now = System.Diagnostics.Stopwatch.GetTimestamp();
                        times[i] = (now - previous) * 1000d / System.Diagnostics.Stopwatch.Frequency; previous = now;
                        counters.Sample();
                        if (cloud && fx.ActiveCloudCount != 1) missingCloudFrames++;
                    }
                    var frame = FrameStats.From(times); var gc = counters.Read("GcBytes", samples);
                    Assert.AreEqual(0, missingCloudFrames);
                    Assert.IsTrue(gc.Valid); Assert.AreEqual(samples, gc.Samples);
                    rows.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, "{0} | {1:F3} | {2:F3} | {3:F1} | {4:F2}\n",
                        cloud ? "버섯구름" : "기본", frame.Mean, frame.P95, gc.PerFrameMean, cloud ? fx.LastCloud.Age : 0);
                }
            }
            File.WriteAllText(Path.Combine(dir, "performance.md"), rows.ToString());
            Metric.Log(rows.ToString());
        }
    }
}
