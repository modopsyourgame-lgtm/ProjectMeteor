using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>Same-view legacy/configured-grid photographs in an actual Game scene staged to match the reported HUD values.</summary>
    public sealed class Phase6GroundStripePlayTests
    {
        const int Width = 1920, Height = 1080;
        const double CaptureSeconds = 345.6478003593871;
        const string LegacyPath = "Assets/Scripts/Tests/Fixtures/P6PlanetFaceGridLegacy.png";
        const string LegacySha = "38C6825E8233FDF02F7CA3A1B04A5CD94BB9C73B04E42AB0FD0B4FB482829253";
        static readonly Color LegacyEmission = new Color(.4f, 1.36f, 1.6f, 1f);
        // Coordinates are bottom-left PNG coordinates. Keep this identical for every variant.
        static readonly RectInt GroundRoi = new RectInt(80, 180, 1760, 360);
        GameManager gm;
        HudView hud;
        Camera camera;
        PlayerController player;
        PlayerCameraRig rig;
        PlayerInteractor interactor;
        Material ground;
        Color originalEmission;
        Texture originalMap;
        GameObject helpers;
        IndependentShowcaseRenderProbe probe;
        RenderTexture captureTarget, automaticTarget, oldTarget, oldActive;
        IInputSource oldInput;
        int oldVsync, oldFps, oldMultiplier;
        float oldCapture, oldTimeScale, oldSpin, oldFov, oldFar, oldPlaneDistance;
        bool globalsSaved, viewSaved, cameraSaved, materialSaved;
        bool oldPlayerEnabled, oldRigEnabled, oldInteractorEnabled, oldGmEnabled, oldSurfaceEnabled;
        bool oldCameraEnabled, oldCanvasEnabled, oldCursorLock, oldForceDriver, oldWavesRunning;
        RenderMode oldCanvasMode;
        Camera oldCanvasCamera;
        readonly List<Renderer> muted = new List<Renderer>();
        Light[] lights;
        LightState[] lightStates;
        CaptureState fixedState;
        bool[] groundMask;
        Color32[] before, emissionOff, restored, after, afterOff;

        [Serializable] sealed class LightState
        {
            public string name;
            public int instance;
            public Vector3 position;
            public Quaternion rotation;
            public Color color;
            public float intensity;
            public bool enabled;
            public int shadows;
        }
        [Serializable] sealed class CaptureState
        {
            public string limitation = "Controlled actual-Game diagnostic view; not the user's original camera/save and not natural game-flow evidence.";
            public string baselineMode = "Immutable legacy texture plus legacy HDR color. The earlier actual-production diagnostic and its PNG/JSON/XML evidence are archived separately.";
            public string unity, graphics, legacySha256, actualMapPath, actualMapSha256;
            public string configuredMapName;
            public int width, height, face, wave, chunks, loadedCells, loadedNodes, visibleInstances, resourceDraws, treesInView;
            public double playTime, dropZoneRadius, u, v;
            public float powerProduction, powerConsumption, fov, farClip, eyeHeight, spin, configuredWidthMeters, configuredEmissionMultiplier;
            public bool flight, infiniteResources, wavesRunning, surfaceUpdatesEnabled;
            public Vector3 cameraPosition, playerPosition, localDirection;
            public Quaternion cameraRotation, planetRotation;
            public Color emission, configuredEmission, baseColor;
            public Vector2 gridScale, detailScale;
            public RectInt roi;
            public LightState[] lights;
        }
        [Serializable] sealed class Measurement
        {
            public string name, status;
            public int groundPixels, brightCyan, darkCyan, changedFromBefore, visibleCandidateRenderers;
            public long summedGroundRgb, summedAbsoluteRgbDifference;
        }
        [Serializable] sealed class DiagnosticMetrics
        {
            public string status = "Cause confirmed by the earlier actual-production diagnostic; same-view legacy/configured comparison with fixed criteria.";
            public string afterCriterion = "brightCyan <= legacyBrightCyan*0.10; nonzero configured ON-OFF residual; positive mask support <= requested full width plus two texel pitches and < half the legacy support.";
            public string roiLimitation = "Fixed ground-region ROI with analytic planet-hit mask; tree-occluded pixels remain. Forest pixels/draws are positive controls; actual shadows require visual review.";
            public string brightCriterion = "G>=100 && B>=110 && G>=1.4*R && B>=1.5*R";
            public string darkCriterion = "G>=45 && B>=50 && G>=1.3*R && B>=1.4*R";
            public RectInt groundRoi;
            public int maskedGroundPixels, canvasPowerPixels, canvasWavePixels, canvasStatusPixels, greenForestPixels;
            public int afterCanvasPowerPixels, afterCanvasWavePixels, afterCanvasStatusPixels, residualChangedPixels, configuredMaskSupportColumns;
            public long residualAbsoluteRgbDifference;
            public double configuredMaskSupportMeters, configuredMaskTexelPitchMeters;
            public Measurement[] variants;
        }

        static string OutputDirectory
        {
            get
            {
                string path = Environment.GetEnvironmentVariable("METEOR_SHOT_DIR");
                if (string.IsNullOrEmpty(path)) path = Path.Combine(Application.dataPath, "..", "TestResults", "shots_p6s2_comparison");
                Directory.CreateDirectory(path); return path;
            }
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            foreach (Renderer renderer in muted) if (renderer != null) renderer.enabled = true;
            muted.Clear();
            if (ground != null && materialSaved)
            { ground.SetColor("_EmissionColor", originalEmission); ground.SetTexture("_EmissionMap", originalMap); }
            if (helpers != null) Object.DestroyImmediate(helpers);
            if (cameraSaved)
            {
                if (hud != null && hud.Canvas != null)
                {
                    hud.Canvas.enabled = oldCanvasEnabled; hud.Canvas.renderMode = oldCanvasMode;
                    hud.Canvas.worldCamera = oldCanvasCamera; hud.Canvas.planeDistance = oldPlaneDistance;
                }
                if (camera != null)
                {
                    camera.targetTexture = oldTarget; camera.enabled = oldCameraEnabled;
                    camera.fieldOfView = oldFov; camera.farClipPlane = oldFar;
                }
            }
            RenderTexture.active = oldActive;
            Release(captureTarget); Release(automaticTarget);
            if (viewSaved)
            {
                if (player != null) player.enabled = oldPlayerEnabled;
                if (rig != null) rig.enabled = oldRigEnabled;
                if (interactor != null) interactor.enabled = oldInteractorEnabled;
                if (gm != null)
                {
                    gm.enabled = oldGmEnabled; gm.CursorLockEnabled = oldCursorLock;
                    if (gm.Planet != null) gm.Planet.RotationSpeedDeg = oldSpin;
                    if (gm.Planet != null && gm.Planet.Surface != null) gm.Planet.Surface.enabled = oldSurfaceEnabled;
                    if (gm.Waves != null) gm.Waves.Running = oldWavesRunning;
                    if (gm.Sim != null) { gm.Sim.ForceDriver = oldForceDriver; gm.Sim.SetMultiplierIndex(oldMultiplier); }
                }
            }
            if (globalsSaved)
            {
                GameInput.Source = oldInput; QualitySettings.vSyncCount = oldVsync;
                Application.targetFrameRate = oldFps; Time.captureDeltaTime = oldCapture; Time.timeScale = oldTimeScale;
            }
            yield return GameSceneDecor.UnloadGameScene();
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator CaptureActualGroundStripe_LegacyAndConfiguredAtTheSameView_KeepAThinReferenceLine()
        {
#if UNITY_EDITOR
            Assert.AreNotEqual(GraphicsDeviceType.Null, SystemInfo.graphicsDeviceType);
            Assert.AreEqual(LegacySha, Sha256(LegacyPath), "the immutable legacy fixture must match the original PNG exactly");
            oldInput = GameInput.Source; oldVsync = QualitySettings.vSyncCount; oldFps = Application.targetFrameRate;
            oldCapture = Time.captureDeltaTime; oldTimeScale = Time.timeScale; oldActive = RenderTexture.active; globalsSaved = true;
            GameInput.Source = new FakeInput(); QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            Time.captureDeltaTime = 0; Time.timeScale = 1;
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null; yield return null;
            gm = GameManager.Instance;
            Assert.IsNotNull(gm); Assert.IsNotNull(gm.Headquarters); Assert.IsTrue(gm.Headquarters.IsAlive);
            Assert.AreEqual(GameState.Playing, gm.State);
            Assert.IsTrue(gm.Resources.isActiveAndEnabled); Assert.IsTrue(gm.Config.resources.enabled);
            GameSceneDecor.StopCombat(gm); // preserve the actual HQ/forest; these are deliberately frozen diagnostic views
            gm.Dev.LockForAutomation(); Assert.IsFalse(gm.Dev.FlightEnabled); Assert.IsFalse(gm.Dev.InfiniteResourcesEnabled);
            gm.Dev.SetPlanetGrid(true); // retain the original legacy-versus-configured grid measurements
            Assert.IsTrue(gm.Dev.PlanetGridEnabled);
            player = gm.Player; camera = gm.MainCamera; hud = Object.FindFirstObjectByType<HudView>();
            Assert.IsNotNull(player); Assert.IsNotNull(camera); Assert.IsNotNull(hud);
            oldFov = camera.fieldOfView; oldFar = camera.farClipPlane;
            rig = player.GetComponent<PlayerCameraRig>(); interactor = player.GetComponent<PlayerInteractor>();
            Assert.IsNotNull(rig); Assert.IsNotNull(interactor);
            oldPlayerEnabled = player.enabled; oldRigEnabled = rig.enabled; oldInteractorEnabled = interactor.enabled;
            oldGmEnabled = gm.enabled; oldSpin = gm.Planet.RotationSpeedDeg; oldCursorLock = gm.CursorLockEnabled;
            oldSurfaceEnabled = gm.Planet.Surface.enabled;
            oldMultiplier = gm.Sim.MultiplierIndex; oldForceDriver = gm.Sim.ForceDriver; oldWavesRunning = gm.Waves.Running; viewSaved = true;
            gm.Planet.RotationSpeedDeg = 0; gm.CursorLockEnabled = false;
            player.GetComponent<BuildController>().CloseMenu();
            player.enabled = false; rig.enabled = false; interactor.enabled = false;
            gm.Sim.ForceDriver = true; gm.Sim.SetMultiplierIndex(0); Time.timeScale = 0; gm.Sim.BeginFrame();
            Assert.IsTrue(SimulationLoop.IsDriving);
            gm.SetPlayTime(CaptureSeconds);
            Assert.AreEqual(6000f, gm.Planet.Radius);
            Assert.That(DropZoneMath.RadiusDouble(gm.Config.dropZone, gm.Planet.Radius, gm.PlayTime), Is.EqualTo(376).Within(.0001));
            while (gm.Waves.WaveNumber < 2) gm.Waves.StartWave();
            Assert.AreEqual(2, gm.Waves.WaveNumber); gm.Waves.Running = false;
            gm.enabled = false;

            ResourceCost startingBalance = gm.Wallet.Balance;
            int startingCollected = gm.Stats.ResourcesCollected;
            Vector3 hqDirection = gm.Planet.transform.InverseTransformPoint(gm.Headquarters.transform.position).normalized;
            Vector3 tangent = Vector3.ProjectOnPlane(Vector3.forward, hqDirection).normalized;
            if (tangent.sqrMagnitude < .1f) tangent = Vector3.ProjectOnPlane(Vector3.right, hqDirection).normalized;
            Extractor extractor = SpawnBuilding<Extractor>(BuildingKind.ExtractorTier2, Offset(hqDirection, 45, tangent));
            MissileLauncher launcher = SpawnBuilding<MissileLauncher>(BuildingKind.MissileLauncher, Offset(hqDirection, 75, tangent));
            Assert.AreEqual(2, extractor.Tier); Assert.AreEqual(1, extractor.Level); Assert.AreEqual(90f, extractor.BaseOutput);
            Assert.IsTrue(gm.Power.Connect(gm.Headquarters, extractor)); Assert.IsTrue(gm.Power.Connect(extractor, launcher));
            gm.Power.Refresh(); Assert.AreEqual(110f, gm.Power.TotalProduction); Assert.AreEqual(14f, gm.Power.TotalConsumption);

            lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.InstanceID);
            Light sun = null;
            foreach (Light light in lights)
                if (light.enabled && light.type == LightType.Directional && (sun == null || light.intensity > sun.intensity)) sun = light;
            Assert.IsNotNull(sun, "use the real scene sunlight without adding photographic lights");
            Vector3 localSun = gm.Planet.transform.InverseTransformDirection(-sun.transform.forward);
            int face = 0; float bestLight = -1;
            for (int f = 0; f < CubeSphere.FaceCount; f++)
            {
                float dot = Vector3.Dot(CubeSphere.Direction(f, 4.0 / 9, .5), localSun);
                if (dot > bestLight) { bestLight = dot; face = f; }
            }
            Assert.Greater(bestLight, .5f, "the fixed grid view is on the actual illuminated hemisphere");
            double faceMeters = Math.PI * .5 * gm.Planet.Radius;
            double u = 4.0 / 9 + 12.0 / faceMeters, v = .5;
            Vector3 direction = CubeSphere.Direction(face, u, v);
            Vector3 vForward = Vector3.ProjectOnPlane(CubeSphere.Direction(face, u, v + .001) - direction, direction).normalized;
            if (Vector3.Dot(vForward, localSun) > 0) vForward = -vForward;
            player.EnterBody(gm.Planet, direction, 0, gm.Planet.transform.TransformDirection(vForward));
            rig.SetMode(CameraMode.FirstPerson); rig.SetPitch(-5); rig.Place(1);
            oldTarget = camera.targetTexture; oldCameraEnabled = camera.enabled;
            oldCanvasMode = hud.Canvas.renderMode; oldCanvasCamera = hud.Canvas.worldCamera;
            oldPlaneDistance = hud.Canvas.planeDistance; oldCanvasEnabled = hud.Canvas.enabled; cameraSaved = true;
            camera.farClipPlane = Mathf.Max(camera.farClipPlane, 12000);
            captureTarget = MakeTarget(); automaticTarget = MakeTarget();
            camera.targetTexture = automaticTarget; camera.enabled = true; hud.AttachToCamera(camera);
            helpers = new GameObject("Phase6 ground stripe diagnostic renderer");
            probe = helpers.AddComponent<IndependentShowcaseRenderProbe>(); probe.Camera = camera; probe.Destination = captureTarget;
            gm.Planet.Surface.Rebuild(camera.transform.position);
            for (int frame = 0; frame < 240; frame++) yield return null;
            Assert.Greater(gm.Resources.LoadedNodeCount, 0); Assert.Greater(gm.Resources.VisibleInstanceCount, 0);
            Assert.Greater(gm.Resources.DrawCallsLastFrame, 0);
            ground = FindGroundMaterial();
            Assert.AreNotSame(gm.Planet.Surface.SourceMaterial, ground, "diagnostics affect the runtime copy only");
            originalEmission = ground.GetColor("_EmissionColor"); originalMap = ground.GetTexture("_EmissionMap"); materialSaved = true;
            Assert.IsNotNull(originalMap);
            Material sourceMaterial = gm.Planet.Surface.SourceMaterial;
            Assert.AreEqual(LegacySha, Sha256(UnityEditor.AssetDatabase.GetAssetPath(sourceMaterial.GetTexture("_EmissionMap"))),
                "the original source texture asset is preserved; the configured mask belongs to the runtime copy");
            Color sourceEmission = sourceMaterial.GetColor("_EmissionColor");
            Assert.That(sourceEmission.r, Is.EqualTo(LegacyEmission.r).Within(.00001));
            Assert.That(sourceEmission.g, Is.EqualTo(LegacyEmission.g).Within(.00001));
            Assert.That(sourceEmission.b, Is.EqualTo(LegacyEmission.b).Within(.00001));
            Assert.AreEqual(4f, gm.Config.planetSurface.gridLineWidthMeters);
            Assert.AreEqual(.10f, gm.Config.planetSurface.gridEmissionMultiplier);
            Texture2D legacy = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(LegacyPath);
            Assert.IsNotNull(legacy); Assert.AreEqual(512, legacy.width); Assert.AreEqual(512, legacy.height);
            // Freeze streaming/config reapplication after warm-up. The actual chunk renderers remain active in every variant.
            gm.Planet.Surface.enabled = false;
            ground.SetTexture("_EmissionMap", legacy); ground.SetColor("_EmissionColor", LegacyEmission);
            lightStates = ReadLights();
            fixedState = ReadState(face, u, v, direction, LegacyPath);
            Assert.Greater(fixedState.treesInView, 0, "real available forest nodes project into the diagnostic view");
            groundMask = BuildGroundMask();
            RefreshUi();
            StringAssert.Contains("376 m", hud.Status.ZoneContent); StringAssert.Contains("2", hud.WaveContent);
            Text powerLabel = hud.Canvas.transform.Find("TopLeft/Power").GetComponent<Text>();
            StringAssert.Contains("생산 110 / 소비 14", powerLabel.text);
            File.WriteAllText(Path.Combine(OutputDirectory, "capture_state.json"), JsonUtility.ToJson(fixedState, true));

            var metrics = new DiagnosticMetrics { groundRoi = GroundRoi };
            var measurements = new List<Measurement>();
            hud.Canvas.enabled = true; yield return Settle();
            Color32[] shown = SaveAndRead("p6s2_grid_before");
            hud.Canvas.enabled = false; yield return Settle();
            before = SaveAndRead("p6s2_grid_before_canvas_off");
            metrics.canvasPowerPixels = Different(shown, before, new RectInt(24, Height - 148, 460, 124));
            metrics.canvasWavePixels = Different(shown, before, new RectInt(Width - 454, Height - 116, 430, 92));
            metrics.canvasStatusPixels = Different(shown, before, PixelRect(hud.Status.Rect));
            Assert.Greater(metrics.canvasPowerPixels, 150); Assert.Greater(metrics.canvasWavePixels, 100);
            Assert.Greater(metrics.canvasStatusPixels, 100, "the actual 376m status panel is present in the PNG");
            measurements.Add(Measure("fixture_legacy_emission_on", before));
            Assert.Greater(measurements[0].brightCyan, 100, "positive setup: the legacy image actually contains the reported bright-cyan color in the fixed ground region");
            ground.SetColor("_EmissionColor", Color.black); yield return Settle();
            emissionOff = SaveAndRead("p6s2_emission_off_canvas_off");
            measurements.Add(Measure("emission_off", emissionOff));
            hud.Canvas.enabled = true; yield return Settle(); SaveAndRead("p6s2_emission_off");
            ground.SetColor("_EmissionColor", LegacyEmission); hud.Canvas.enabled = false; yield return Settle();
            restored = SaveAndRead("p6s2_emission_restored_canvas_off");
            measurements.Add(Measure("emission_restored", restored));
            hud.Canvas.enabled = true; yield return Settle(); SaveAndRead("p6s2_emission_restored");
            Assert.Greater(measurements[1].changedFromBefore, 100, "the actual emission switch has a visible effect in the fixed ground ROI");
            Assert.AreEqual(measurements[0].brightCyan, measurements[2].brightCyan, "restoring the material restores the same bright-cyan population");
            Assert.AreEqual(measurements[0].darkCyan, measurements[2].darkCyan, "restoring the material restores the same dark-cyan population");
            Assert.AreEqual(0, measurements[2].changedFromBefore, "the unchanged world/camera/light must reproduce the same image");

            yield return CandidateControl("defense_range", RangeRenderers(), measurements);
            yield return CandidateControl("shield", ShieldRenderers(), measurements);
            yield return CandidateControl("wire", WireRenderers(), measurements);

            gm.Planet.Surface.RefreshGridVisuals();
            Assert.IsFalse(gm.Planet.Surface.enabled, "public refresh works without advancing frozen chunk geometry");
            Assert.AreSame(originalMap, ground.GetTexture("_EmissionMap"), "the cached configured mask is rebound without recreating it");
            Assert.AreEqual(originalEmission, ground.GetColor("_EmissionColor"), "refresh applies the source HDR color times its multiplier exactly once");
            MeasureConfiguredSupport(metrics);
            hud.Canvas.enabled = true; yield return Settle();
            Color32[] afterShown = SaveAndRead("p6s2_grid_after");
            hud.Canvas.enabled = false; yield return Settle();
            after = SaveAndRead("p6s2_grid_after_canvas_off");
            Measurement configured = Measure("configured_emission_on", after); measurements.Add(configured);
            Assert.LessOrEqual(configured.brightCyan, measurements[0].brightCyan * .10,
                "the unchanged bright-cyan threshold and ROI must show at least a 90 percent reduction");
            metrics.afterCanvasPowerPixels = Different(afterShown, after, new RectInt(24, Height - 148, 460, 124));
            metrics.afterCanvasWavePixels = Different(afterShown, after, new RectInt(Width - 454, Height - 116, 430, 92));
            metrics.afterCanvasStatusPixels = Different(afterShown, after, PixelRect(hud.Status.Rect));
            Assert.Greater(metrics.afterCanvasPowerPixels, 150); Assert.Greater(metrics.afterCanvasWavePixels, 100);
            Assert.Greater(metrics.afterCanvasStatusPixels, 100);
            ground.SetColor("_EmissionColor", Color.black); yield return Settle();
            afterOff = SaveAndRead("p6s2_grid_after_emission_off_canvas_off");
            measurements.Add(Measure("configured_emission_off", afterOff));
            Assert.AreEqual(0, GroundDifference(emissionOff, afterOff, out int nonEmissionChanged),
                "both OFF controls must have identical ground-region pixels: only grid emission changed");
            Assert.AreEqual(0, nonEmissionChanged);
            metrics.residualAbsoluteRgbDifference = GroundDifference(after, afterOff, out metrics.residualChangedPixels);
            Assert.Greater(metrics.residualAbsoluteRgbDifference, 0, "the thin configured reference has an actual visible emission contribution");
            Assert.Greater(metrics.residualChangedPixels, 0, "turning the configured grid off still changes actual ground-region pixels");
            gm.Planet.Surface.RefreshGridVisuals(); yield return Settle();
            Color32[] afterRestored = SaveAndRead("p6s2_grid_after_restored_canvas_off");
            measurements.Add(Measure("configured_emission_restored", afterRestored));
            Assert.AreEqual(0, GroundDifference(after, afterRestored, out int afterRestoreChanged),
                "restoring configured emission reproduces the identical after image and rules out moving-scene noise");
            Assert.AreEqual(0, afterRestoreChanged);
            gm.Dev.SetPlanetGrid(false); yield return Settle();
            Color32[] cleanGround = SaveAndRead("p8s2_ground_default_canvas_off");
            Assert.IsFalse(ground.IsKeywordEnabled("_DETAIL_MULX2"));
            Assert.AreEqual(Color.black, ground.GetColor("_EmissionColor"));
            Assert.Greater(GroundDifference(afterOff, cleanGround, out int detailPixels), 0,
                "the small dark detail tiles are a second visible grid even with emission already black");
            Assert.Greater(detailPixels, 0);
            gm.Dev.SetPlanetGrid(true); yield return Settle();
            Color32[] developerGround = SaveAndRead("p8s2_ground_development_canvas_off");
            Assert.AreEqual(0, GroundDifference(after, developerGround, out int restorePixels));
            Assert.AreEqual(0, restorePixels);
            Metric.Log($"P8 controlled grid: detail-only changed ground pixels={detailPixels}, emission-only={metrics.residualChangedPixels}, restored={restorePixels}");
            metrics.maskedGroundPixels = measurements[0].groundPixels;
            metrics.greenForestPixels = CountGreen(before);
            Assert.Greater(metrics.greenForestPixels, 100, "the saved image contains real illuminated forest colors, beyond only draw counters");
            metrics.variants = measurements.ToArray();
            File.WriteAllText(Path.Combine(OutputDirectory, "cyan_metrics.json"), JsonUtility.ToJson(metrics, true));
            hud.Canvas.enabled = true;
            AssertFrozen(); Assert.AreEqual(LegacySha, Sha256(LegacyPath));
            Assert.AreEqual(startingBalance, gm.Wallet.Balance, "controlled raw prefab/power setup neither funds nor harvests resources");
            Assert.AreEqual(startingCollected, gm.Stats.ResourcesCollected);
            Metric.Log("P6 stripe comparison: fixture legacy ON/OFF/restored bright=" + measurements[0].brightCyan + "/" + measurements[1].brightCyan + "/" + measurements[2].brightCyan
                + ", dark=" + measurements[0].darkCyan + "/" + measurements[1].darkCyan + "/" + measurements[2].darkCyan
                + ", ground pixels=" + metrics.maskedGroundPixels + ", forest green=" + metrics.greenForestPixels
                + ", Canvas power/wave/status=" + metrics.canvasPowerPixels + "/" + metrics.canvasWavePixels + "/" + metrics.canvasStatusPixels
                + ", configured bright/dark=" + configured.brightCyan + "/" + configured.darkCyan
                + ", residual changed/RGB=" + metrics.residualChangedPixels + "/" + metrics.residualAbsoluteRgbDifference
                + ", configured mask support=" + metrics.configuredMaskSupportMeters + "m"
                + ". Actual Game scene, controlled 376m/Wave2/110-14; original user pose and natural-flow proof are unavailable. Initial production diagnosis archived separately.");
#else
            Assert.Fail("This diagnostic requires the Editor PlayMode runner and actual Game assets.");
            yield break;
#endif
        }

        IEnumerator Settle()
        { RefreshUi(); yield return null; yield return null; AssertFrozen(); }
        void RefreshUi() { hud.RefreshNow(); hud.RefreshMarkersNow(); Canvas.ForceUpdateCanvases(); }
        static RenderTexture MakeTarget()
        { var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); rt.Create(); return rt; }
        static void Release(RenderTexture texture)
        { if (texture != null) { texture.Release(); Object.DestroyImmediate(texture); } }
        static string Sha256(string path)
        { using (SHA256 hash = SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", ""); }
        Vector3 Offset(Vector3 direction, float meters, Vector3 tangent) => GameSceneDecor.Offset(gm.Planet, direction, meters, tangent);
        T SpawnBuilding<T>(BuildingKind kind, Vector3 direction) where T : Building
        {
            GameObject prefab = gm.Catalog.GetBuildingPrefab(kind); Assert.IsNotNull(prefab);
            Vector3 up = gm.Planet.transform.TransformDirection(direction);
            GameObject go = Object.Instantiate(prefab, gm.Planet.transform.TransformPoint(direction * gm.Planet.Radius),
                SphereMath.SurfaceRotation(up, Vector3.ProjectOnPlane(Vector3.forward, up)), gm.Planet.transform);
            T building = go.GetComponent<T>(); Assert.IsNotNull(building); return building;
        }
        Material FindGroundMaterial()
        {
            Material result = null;
            foreach (MeshRenderer renderer in gm.Planet.Surface.GetComponentsInChildren<MeshRenderer>())
            {
                if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                if (result == null) result = renderer.sharedMaterial;
                else Assert.AreSame(result, renderer.sharedMaterial, "all actual chunks share one runtime material");
            }
            Assert.IsNotNull(result); return result;
        }
        LightState[] ReadLights()
        {
            var result = new LightState[lights.Length];
            for (int i = 0; i < lights.Length; i++)
            {
                Light light = lights[i];
                result[i] = new LightState { name = light.name, instance = light.GetInstanceID(), position = light.transform.position,
                    rotation = light.transform.rotation, color = light.color, intensity = light.intensity, enabled = light.enabled, shadows = (int)light.shadows };
            }
            return result;
        }
        CaptureState ReadState(int face, double u, double v, Vector3 direction, string mapPath)
        {
            return new CaptureState { unity = Application.unityVersion, graphics = SystemInfo.graphicsDeviceName,
                legacySha256 = Sha256(LegacyPath), actualMapPath = mapPath, actualMapSha256 = Sha256(mapPath),
                width = Width, height = Height, face = face, u = u, v = v, localDirection = direction,
                wave = gm.Waves.WaveNumber, playTime = gm.PlayTime,
                dropZoneRadius = DropZoneMath.RadiusDouble(gm.Config.dropZone, gm.Planet.Radius, gm.PlayTime),
                powerProduction = gm.Power.TotalProduction, powerConsumption = gm.Power.TotalConsumption,
                fov = camera.fieldOfView, farClip = camera.farClipPlane, eyeHeight = gm.Config.player.eyeHeight,
                spin = gm.Planet.RotationSpeedDeg, flight = gm.Dev.FlightEnabled, infiniteResources = gm.Dev.InfiniteResourcesEnabled,
                wavesRunning = gm.Waves.Running, surfaceUpdatesEnabled = gm.Planet.Surface.enabled,
                configuredWidthMeters = gm.Config.planetSurface.gridLineWidthMeters,
                configuredEmissionMultiplier = gm.Config.planetSurface.gridEmissionMultiplier,
                configuredEmission = originalEmission, configuredMapName = originalMap.name,
                cameraPosition = camera.transform.position, cameraRotation = camera.transform.rotation,
                playerPosition = player.transform.position, planetRotation = gm.Planet.transform.rotation,
                chunks = gm.Planet.Surface.ActiveCount, loadedCells = gm.Resources.LoadedCellCount,
                loadedNodes = gm.Resources.LoadedNodeCount, visibleInstances = gm.Resources.VisibleInstanceCount,
                resourceDraws = gm.Resources.DrawCallsLastFrame, treesInView = TreesInView(direction),
                emission = ground.GetColor("_EmissionColor"), baseColor = ground.GetColor("_BaseColor"), gridScale = ground.GetTextureScale("_BaseMap"),
                detailScale = ground.GetTextureScale("_DetailAlbedoMap"), roi = GroundRoi, lights = lightStates };
        }
        void AssertFrozen()
        {
            if (fixedState == null) return;
            Assert.AreEqual(GameState.Playing, gm.State); Assert.AreEqual(fixedState.playTime, gm.PlayTime);
            Assert.AreEqual(fixedState.wave, gm.Waves.WaveNumber); Assert.IsFalse(gm.Waves.Running);
            Assert.IsFalse(gm.Dev.FlightEnabled); Assert.IsFalse(gm.Dev.InfiniteResourcesEnabled);
            Assert.AreEqual(fixedState.cameraPosition, camera.transform.position); Assert.AreEqual(fixedState.cameraRotation, camera.transform.rotation);
            Assert.AreEqual(fixedState.playerPosition, player.transform.position); Assert.AreEqual(fixedState.planetRotation, gm.Planet.transform.rotation);
            Assert.AreEqual(fixedState.fov, camera.fieldOfView); Assert.AreEqual(fixedState.farClip, camera.farClipPlane);
            Assert.AreEqual(fixedState.surfaceUpdatesEnabled, gm.Planet.Surface.enabled);
            Assert.AreEqual(fixedState.chunks, gm.Planet.Surface.ActiveCount);
            Assert.AreEqual(fixedState.loadedCells, gm.Resources.LoadedCellCount); Assert.AreEqual(fixedState.loadedNodes, gm.Resources.LoadedNodeCount);
            Assert.AreEqual(fixedState.visibleInstances, gm.Resources.VisibleInstanceCount); Assert.AreEqual(fixedState.resourceDraws, gm.Resources.DrawCallsLastFrame);
            Assert.AreEqual(fixedState.baseColor, ground.GetColor("_BaseColor")); Assert.AreEqual(fixedState.gridScale, ground.GetTextureScale("_BaseMap"));
            Assert.AreEqual(fixedState.detailScale, ground.GetTextureScale("_DetailAlbedoMap"));
            LightState[] currentLights = ReadLights();
            for (int i = 0; i < lightStates.Length; i++)
            {
                Assert.AreEqual(lightStates[i].instance, currentLights[i].instance);
                Assert.AreEqual(lightStates[i].position, currentLights[i].position); Assert.AreEqual(lightStates[i].rotation, currentLights[i].rotation);
                Assert.AreEqual(lightStates[i].color, currentLights[i].color); Assert.AreEqual(lightStates[i].intensity, currentLights[i].intensity);
                Assert.AreEqual(lightStates[i].enabled, currentLights[i].enabled); Assert.AreEqual(lightStates[i].shadows, currentLights[i].shadows);
            }
            gm.Power.Refresh(); Assert.AreEqual(110f, gm.Power.TotalProduction); Assert.AreEqual(14f, gm.Power.TotalConsumption);
        }
        int TreesInView(Vector3 direction)
        {
            var cells = new List<ChunkId>(); var nodes = new List<ResourceNode>(); int result = 0;
            ResourceMath.CellsInCap(direction, 200.0 / gm.Planet.Radius, gm.Config.resources.cellDepth, cells);
            foreach (ChunkId cell in cells)
            {
                gm.Resources.GetNodes(gm.Planet, cell, nodes);
                foreach (ResourceNode node in nodes)
                {
                    if (node.Kind != ResourceKind.Wood || !gm.Resources.IsAvailable(new ResourceHandle(gm.Planet, node.Id))) continue;
                    Vector3 crown = gm.Planet.transform.TransformPoint(node.LocalDirection * (gm.Planet.Radius + 5 * node.Scale));
                    Vector3 viewport = camera.WorldToViewportPoint(crown);
                    if (viewport.z > 0 && viewport.x > .05f && viewport.x < .95f && viewport.y > .1f && viewport.y < .9f) result++;
                }
            }
            return result;
        }
        bool[] BuildGroundMask()
        {
            var mask = new bool[Width * Height]; int count = 0;
            // Fixed analytic ground intersection excludes the horizon/sky; keep the held weapon corner out of the ROI.
            for (int y = GroundRoi.yMin; y < GroundRoi.yMax; y++)
            for (int x = GroundRoi.xMin; x < GroundRoi.xMax; x++)
            {
                if (x >= 1050 && y < 380) continue;
                Ray ray = camera.ViewportPointToRay(new Vector3((x + .5f) / Width, (y + .5f) / Height));
                Vector3 delta = ray.origin - gm.Planet.Center;
                double b = Vector3.Dot(delta, ray.direction);
                double c = (double)delta.x * delta.x + (double)delta.y * delta.y + (double)delta.z * delta.z - (double)gm.Planet.Radius * gm.Planet.Radius;
                double disc = b * b - c;
                if (disc < 0 || -b - Math.Sqrt(disc) <= 0) continue;
                mask[y * Width + x] = true; count++;
            }
            Assert.Greater(count, 100000, "the fixed ROI covers actual ground rather than the sky"); return mask;
        }
        Measurement Measure(string name, Color32[] pixels)
        {
            var m = new Measurement { name = name, status = "captured" };
            for (int i = 0; i < pixels.Length; i++)
            {
                if (!groundMask[i]) continue;
                Color32 p = pixels[i]; m.groundPixels++; m.summedGroundRgb += p.r + p.g + p.b;
                if (p.g >= 100 && p.b >= 110 && p.g >= 1.4f * p.r && p.b >= 1.5f * p.r) m.brightCyan++;
                if (p.g >= 45 && p.b >= 50 && p.g >= 1.3f * p.r && p.b >= 1.4f * p.r) m.darkCyan++;
                int diff = Math.Abs(p.r - before[i].r) + Math.Abs(p.g - before[i].g) + Math.Abs(p.b - before[i].b);
                m.summedAbsoluteRgbDifference += diff; if (diff > 35) m.changedFromBefore++;
            }
            Metric.Log("P6 ground variant " + name + ": bright=" + m.brightCyan + ", dark=" + m.darkCyan + ", ground=" + m.groundPixels
                + ", changed=" + m.changedFromBefore + ", absoluteRGBdiff=" + m.summedAbsoluteRgbDifference);
            return m;
        }
        long GroundDifference(Color32[] a, Color32[] b, out int changedPixels)
        {
            long sum = 0; changedPixels = 0;
            for (int i = 0; i < a.Length; i++)
            {
                if (!groundMask[i]) continue;
                int difference = Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b);
                sum += difference; if (difference > 0) changedPixels++;
            }
            return sum;
        }
        void MeasureConfiguredSupport(DiagnosticMetrics metrics)
        {
            Texture mask = ground.GetTexture("_EmissionMap");
            Assert.IsNotNull(mask); Assert.AreNotSame(gm.Planet.Surface.SourceMaterial.GetTexture("_EmissionMap"), mask);
            Assert.AreEqual(512, mask.width); Assert.AreEqual(512, mask.height);
            Color32[] pixels = ReadTexturePixels(mask);
            int columns = 0;
            for (int x = 0; x < mask.width; x++)
            {
                Color32 pixel = pixels[(mask.height / 2) * mask.width + x];
                if (pixel.r != 0 || pixel.g != 0 || pixel.b != 0) columns++;
            }
            // Independent nominal face-centre calculation; this does not call production grid math.
            double faceMeters = Math.PI * .5 * gm.Planet.Radius;
            double tileCount = Math.Max(1, Math.Floor(faceMeters / gm.Config.planetSurface.gridSpacingMeters + .5));
            double pitch = faceMeters / tileCount / mask.width;
            metrics.configuredMaskSupportColumns = columns;
            metrics.configuredMaskTexelPitchMeters = pitch;
            metrics.configuredMaskSupportMeters = columns * pitch;
            Assert.Greater(columns, 0, "the configured mask keeps a nonzero thin reference line");
            Assert.LessOrEqual(metrics.configuredMaskSupportMeters, gm.Config.planetSurface.gridLineWidthMeters + 2 * pitch,
                "full support is the sum of both tile edges, with at most one quantization texel per edge");
            Assert.Less(metrics.configuredMaskSupportMeters, 18 * pitch * .5,
                "the generated mask must be physically narrower than half of the old eighteen-column stripe");
            Metric.Log("P6 configured mask: both-edge support=" + columns + " columns / " + metrics.configuredMaskSupportMeters
                + "m, nominal texel pitch=" + pitch + "m, requested full width=" + gm.Config.planetSurface.gridLineWidthMeters + "m");
        }
        static Color32[] ReadTexturePixels(Texture source)
        {
            if (source is Texture2D readable && readable.isReadable) return readable.GetPixels32();
            // Runtime masks may discard their CPU copy. Read their real GPU contents without requiring production test hooks.
            RenderTexture previous = RenderTexture.active;
            RenderTexture copy = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var image = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false, false);
            try
            {
                Graphics.Blit(source, copy); RenderTexture.active = copy;
                image.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0); image.Apply();
                return image.GetPixels32();
            }
            finally { RenderTexture.active = previous; Object.DestroyImmediate(image); RenderTexture.ReleaseTemporary(copy); }
        }
        IEnumerator CandidateControl(string name, List<Renderer> candidates, List<Measurement> measurements)
        {
            Plane[] planes = GeometryUtility.CalculateFrustumPlanes(camera);
            foreach (Renderer renderer in candidates)
                if (renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy && GeometryUtility.TestPlanesAABB(planes, renderer.bounds)) muted.Add(renderer);
            if (muted.Count == 0)
            {
                measurements.Add(new Measurement { name = name + "_off", status = "not present in this view; no numerical cause exclusion claimed", visibleCandidateRenderers = 0 });
                Metric.Log("P6 candidate " + name + ": no enabled renderer intersects the fixed view; no fake zero-difference control.");
                yield break;
            }
            int visible = muted.Count; hud.Canvas.enabled = false;
            foreach (Renderer renderer in muted) renderer.enabled = false;
            yield return Settle();
            Color32[] pixels = SaveAndRead("p6s2_" + name + "_off_canvas_off");
            Measurement measured = Measure(name + "_off", pixels); measured.visibleCandidateRenderers = visible; measurements.Add(measured);
            foreach (Renderer renderer in muted) renderer.enabled = true;
            muted.Clear(); yield return Settle();
            Color32[] control = SaveAndRead("p6s2_" + name + "_restored_canvas_off");
            Assert.AreEqual(0, Different(before, control, GroundRoi), "the individual candidate control is fully restored");
        }
        List<Renderer> RangeRenderers()
        {
            var list = new List<Renderer>();
            if (gm.DefenseRanges != null) for (int i = 0; i < 3; i++) if (gm.DefenseRanges.LineAt(i) != null) list.Add(gm.DefenseRanges.LineAt(i));
            return list;
        }
        static List<Renderer> ShieldRenderers()
        {
            var list = new List<Renderer>();
            foreach (ShieldGenerator shield in ShieldGenerator.Generators)
                if (shield != null && shield.Dome != null) list.AddRange(shield.Dome.GetComponentsInChildren<Renderer>());
            return list;
        }
        List<Renderer> WireRenderers()
        {
            var list = new List<Renderer>();
            if (gm.Wires != null) for (int i = 0; i < gm.Wires.LineCount; i++) list.Add(gm.Wires.LineAt(i));
            return list;
        }
        RectInt PixelRect(RectTransform rect)
        {
            var corners = new Vector3[4]; rect.GetWorldCorners(corners);
            Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
            foreach (Vector3 corner in corners)
            { Vector3 p = camera.WorldToViewportPoint(corner); min = Vector2.Min(min, new Vector2(p.x * Width, p.y * Height)); max = Vector2.Max(max, new Vector2(p.x * Width, p.y * Height)); }
            return new RectInt(Mathf.Max(0, (int)min.x), Mathf.Max(0, (int)min.y), Mathf.Min(Width, (int)Math.Ceiling(max.x)) - Mathf.Max(0, (int)min.x), Mathf.Min(Height, (int)Math.Ceiling(max.y)) - Mathf.Max(0, (int)min.y));
        }
        Color32[] SaveAndRead(string name)
        {
            string path = Path.Combine(OutputDirectory, name + ".png");
            RenderTexture previous = RenderTexture.active;
            var texture = new Texture2D(Width, Height, TextureFormat.RGB24, false, false);
            try
            {
                Assert.Greater(probe.RenderCount, 0); Assert.IsTrue(camera.enabled);
                RenderTexture.active = captureTarget; texture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0); texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG()); Assert.IsTrue(texture.LoadImage(File.ReadAllBytes(path)));
                Assert.AreEqual(Width, texture.width); Assert.AreEqual(Height, texture.height);
                Color32[] pixels = texture.GetPixels32(); int visible = 0; long brightness = 0;
                foreach (Color32 p in pixels) { if (Math.Max(p.r, Math.Max(p.g, p.b)) > 60) visible++; brightness += p.r + p.g + p.b; }
                Assert.Greater(visible, 1000); Assert.Less(brightness / (double)(pixels.Length * 3), 245);
                Debug.Log("[SHOT] " + name + ": " + path + " (actual Game camera, 1920x1080, nonblank=" + visible + ")");
                return pixels;
            }
            finally { RenderTexture.active = previous; Object.DestroyImmediate(texture); }
        }
        static int Different(Color32[] a, Color32[] b, RectInt roi)
        {
            int count = 0;
            for (int y = roi.yMin; y < roi.yMax; y++) for (int x = roi.xMin; x < roi.xMax; x++)
            { int i = y * Width + x; if (Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b) > 35) count++; }
            return count;
        }
        static int CountGreen(Color32[] pixels)
        {
            int count = 0;
            for (int y = 100; y < Height - 140; y++) for (int x = 80; x < Width - 80; x++)
            { Color32 p = pixels[y * Width + x]; if (p.g > 35 && p.g > p.r * 1.3f && p.g > p.b * 1.1f) count++; }
            return count;
        }
    }
}
