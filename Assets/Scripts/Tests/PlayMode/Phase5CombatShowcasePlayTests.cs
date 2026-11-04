using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>Controlled photographs of real Game-scene combat actors. This is not the thirty-minute default-flow test.</summary>
    public sealed class Phase5CombatShowcasePlayTests
    {
        const int Width = 1920, Height = 1080;
        static readonly FieldInfo ConfigField = typeof(GameManager).GetField("config", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly PropertyInfo AimedProperty = typeof(PlayerInteractor).GetProperty("AimedBuilding");
        GameManager gm;
        GameConfig originalConfig, captureConfig;
        HudView hud;
        Camera camera;
        PlayerController player;
        PlayerCameraRig rig;
        PlayerInteractor interactor;
        GameObject helpers;
        IndependentShowcaseRenderProbe probe;
        Light fill;
        RenderTexture captureTarget, automaticTarget, oldTarget, oldActive;
        IInputSource oldInput;
        int oldVsync, oldFps, oldMultiplier;
        float oldCapture, oldTimeScale, oldSpin, oldPlaneDistance;
        bool globalsSaved, viewSaved, cameraSaved, configChanged;
        bool oldPlayerEnabled, oldRigEnabled, oldInteractorEnabled, oldCameraEnabled, oldCanvasEnabled, oldCursorLock, oldForceDriver;
        RenderMode oldCanvasMode;
        Camera oldCanvasCamera;
        readonly List<Renderer> muted = new List<Renderer>();

        sealed class Subject
        {
            public readonly string Name;
            public readonly Renderer[] Renderers;
            public readonly int MinimumPixels;
            public Subject(string name, Component actor, int minimumPixels)
                : this(name, actor.GetComponentsInChildren<Renderer>(), minimumPixels) { }
            public Subject(string name, Renderer[] renderers, int minimumPixels)
            { Name = name; Renderers = renderers; MinimumPixels = minimumPixels; }
        }

        static string OutputDirectory
        {
            get
            {
                string path = Environment.GetEnvironmentVariable("METEOR_SHOT_DIR");
                if (string.IsNullOrEmpty(path)) path = Path.Combine(Application.dataPath, "..", "TestResults", "screenshots", "phase5_combat");
                Directory.CreateDirectory(path);
                return path;
            }
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            foreach (Renderer renderer in muted) if (renderer != null) renderer.enabled = true;
            muted.Clear();
            if (helpers != null) Object.DestroyImmediate(helpers);
            if (cameraSaved)
            {
                if (hud != null && hud.Canvas != null)
                {
                    hud.Canvas.enabled = oldCanvasEnabled; hud.Canvas.renderMode = oldCanvasMode;
                    hud.Canvas.worldCamera = oldCanvasCamera; hud.Canvas.planeDistance = oldPlaneDistance;
                }
                if (camera != null) { camera.targetTexture = oldTarget; camera.enabled = oldCameraEnabled; }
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
                    if (gm.Planet != null) gm.Planet.RotationSpeedDeg = oldSpin;
                    gm.CursorLockEnabled = oldCursorLock;
                    if (gm.Sim != null) { gm.Sim.ForceDriver = oldForceDriver; gm.Sim.SetMultiplierIndex(oldMultiplier); }
                }
            }
            if (configChanged && gm != null) ConfigField.SetValue(gm, originalConfig);
            if (captureConfig != null) Object.DestroyImmediate(captureConfig);
            if (globalsSaved)
            {
                GameInput.Source = oldInput; QualitySettings.vSyncCount = oldVsync;
                Application.targetFrameRate = oldFps; Time.captureDeltaTime = oldCapture; Time.timeScale = oldTimeScale;
            }
            yield return GameSceneDecor.UnloadGameScene();
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator CaptureActualNativeWarningLandingAndEnemyDefense_WithIndependentRasterControls()
        {
#if UNITY_EDITOR
            Assert.AreNotEqual(GraphicsDeviceType.Null, SystemInfo.graphicsDeviceType);
            oldInput = GameInput.Source; oldVsync = QualitySettings.vSyncCount; oldFps = Application.targetFrameRate;
            oldCapture = Time.captureDeltaTime; oldTimeScale = Time.timeScale; oldActive = RenderTexture.active; globalsSaved = true;
            GameInput.Source = new FakeInput(); QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            Time.captureDeltaTime = 0; Time.timeScale = 1;
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                GameSceneDecor.GameScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null; yield return null;
            gm = GameManager.Instance;
            Assert.IsNotNull(gm); Assert.AreEqual(GameState.Playing, gm.State);
            Assert.IsNotNull(gm.Headquarters); Assert.IsTrue(gm.Headquarters.IsAlive);
            Assert.IsTrue(gm.Resources.isActiveAndEnabled); Assert.IsTrue(gm.Config.resources.enabled);
            GameSceneDecor.StopCombat(gm); // retain the actual HQ, forest and wave clock; isolate four deliberately staged views
            originalConfig = gm.Config; captureConfig = Object.Instantiate(originalConfig);
            Assert.IsNotNull(ConfigField); Assert.AreNotSame(originalConfig.enemy, captureConfig.enemy);
            captureConfig.enemy.Get(EnemyKind.Spider).hitPoints = 500;
            captureConfig.invasion.startAltitude = 600;
            ConfigField.SetValue(gm, captureConfig); configChanged = true;
            player = gm.Player; camera = gm.MainCamera; hud = Object.FindFirstObjectByType<HudView>();
            Assert.IsNotNull(player); Assert.IsNotNull(camera); Assert.IsNotNull(hud);
            rig = player.GetComponent<PlayerCameraRig>(); interactor = player.GetComponent<PlayerInteractor>();
            Assert.IsNotNull(rig); Assert.IsNotNull(interactor);
            oldPlayerEnabled = player.enabled; oldRigEnabled = rig.enabled; oldInteractorEnabled = interactor.enabled;
            oldSpin = gm.Planet.RotationSpeedDeg; oldCursorLock = gm.CursorLockEnabled;
            oldMultiplier = gm.Sim.MultiplierIndex; oldForceDriver = gm.Sim.ForceDriver; viewSaved = true;
            gm.Planet.RotationSpeedDeg = 0; gm.CursorLockEnabled = false;
            player.enabled = false; rig.enabled = false; interactor.enabled = false;
            player.GetComponent<BuildController>().CloseMenu();
            // Supported pause plus the real simulation driver freezes actors, not their renderers or the real HUD.
            // Each phase below is reached through the actor's public SimStep/Tick API before photographing it.
            gm.Sim.ForceDriver = true; gm.Sim.SetMultiplierIndex(0); Time.timeScale = 0; gm.Sim.BeginFrame();
            Assert.IsTrue(SimulationLoop.IsDriving); Assert.IsTrue(gm.Waves.Running);
            oldTarget = camera.targetTexture; oldCameraEnabled = camera.enabled;
            oldCanvasMode = hud.Canvas.renderMode; oldCanvasCamera = hud.Canvas.worldCamera;
            oldPlaneDistance = hud.Canvas.planeDistance; oldCanvasEnabled = hud.Canvas.enabled; cameraSaved = true;
            captureTarget = MakeTarget(); automaticTarget = MakeTarget();
            camera.targetTexture = automaticTarget; camera.enabled = true; hud.AttachToCamera(camera);
            helpers = new GameObject("Controlled combat photograph helpers");
            probe = helpers.AddComponent<IndependentShowcaseRenderProbe>(); probe.Camera = camera; probe.Destination = captureTarget;
            fill = helpers.AddComponent<Light>(); fill.type = LightType.Directional; fill.intensity = 1.1f;
            fill.shadows = LightShadows.None; // explicit photographic fill, independent of the scene's day/night position
            ResourceCost startingWallet = gm.Wallet.Balance;
            int collected = gm.Stats.ResourcesCollected;
            Vector3 origin = gm.Planet.transform.InverseTransformPoint(gm.Headquarters.transform.position).normalized;
            Vector3 forward = Tangent(origin), right = Vector3.Cross(origin, forward).normalized;

            Vector3 nestDirection = Offset(origin, 100, right);
            Clear(nestDirection, 14);
            int nativeBefore = gm.Stats.NativeEnemiesSpawned;
            Nest nest = Nest.Spawn(gm, gm.Planet, nestDirection, 88001);
            Enemy native = Enemy.Spawn(gm, EnemyKind.Spider, gm.Planet, Offset(nestDirection, 7, right));
            Assert.IsNotNull(nest); Assert.IsNotNull(native); Assert.IsTrue(nest.IsPresent); Assert.IsTrue(native.IsPresent);
            Assert.AreSame(gm.Planet, nest.Body); Assert.AreSame(gm.Planet, native.Body);
            Assert.AreEqual(EnemyKind.Spider, native.Archetype); Assert.AreEqual(nativeBefore + 1, gm.Stats.NativeEnemiesSpawned);
            PlaceView(nestDirection, -forward * 29 + right * 3 + nestDirection * 17, right * 3 + nestDirection * 2, 55);
            yield return SettleForest();
            yield return VerifiedShot("p5s8_native_nest", false, false,
                new Subject("nest", nest, 100), new Subject("native", native, 15));
            Vector3 entranceDirection = gm.Planet.transform.InverseTransformDirection(nest.transform.forward);
            PlaceView(nestDirection, entranceDirection * 12f + nestDirection * 4.5f, nestDirection * 2f, 55);
            var entrance = nest.transform.Find("Entrance").GetComponent<Renderer>();
            yield return VerifiedShot("p8s2_nest_entrance", false, false,
                new Subject("entrance", new[] { entrance }, 100));
            Assert.IsTrue(native.IsPresent); Assert.IsTrue(nest.IsPresent);
            native.Despawn(); nest.Despawn();

            Vector3 landingDirection = Offset(origin, 220, forward);
            Clear(landingDirection, 22);
            InvasionShip ship = InvasionShip.Spawn(gm, gm.Planet, landingDirection, 2, 1);
            Assert.IsNotNull(ship); Assert.AreEqual(InvasionShipState.Descending, ship.State);
            Assert.AreEqual(600, ship.AltitudeMeters); Assert.IsFalse(gm.Detection.IsDetected(ship), "600m is above the unchanged 500m base threshold");
            Vector3 radarDirection = Offset(landingDirection, 60, right);
            Clear(radarDirection, 7);
            Radar radar = SpawnBuilding<Radar>(BuildingKind.Radar, radarDirection);
            Assert.IsTrue(gm.Power.Connect(gm.Headquarters, radar));
            Assert.AreEqual(1, radar.Efficiency, .0001f);
            Assert.IsTrue(InvasionDirector.LandingIsClear(gm.Planet, landingDirection, ship.FootprintRadius, ship));
            double radarDistance = NavTestTruth.Distance(landingDirection, radarDirection, gm.Planet.Radius);
            Assert.AreEqual(60, radarDistance, .02, "independent atan2 arc distance confirms the actual 60m radar offset");
            Assert.Greater(radarDistance, ship.FootprintRadius + 6);
            Assert.Less(radarDistance, gm.Config.radar.zoneRadius);
            Assert.AreEqual(1500, gm.Detection.DetectionAltitudeFor(ship), .01f);
            Assert.IsTrue(gm.Detection.IsDetected(ship)); Assert.IsTrue(ship.IsPresent); Assert.IsFalse(ship.LandingAborted);
            Assert.AreEqual(15, ship.SecondsToImpact, .0001f);
            PlaceView(landingDirection, forward * 450 + landingDirection * 900, landingDirection * 300, 60);
            yield return SettleForest();
            RefreshUi();
            Assert.AreEqual(1, hud.InvasionMarkerCount); Assert.AreEqual(1, hud.VisibleInvasionMarkerCount);
            Assert.AreSame(ship, hud.InvasionMarkerShip(0)); Assert.AreEqual(1, gm.ImpactMarkers.ShipActiveCount);
            ImpactMarker landingMarker = gm.ImpactMarkers.ActiveShipMarker(0);
            Assert.IsTrue(landingMarker.IsShown); Assert.AreEqual(12, landingMarker.RingRadius, .001f);
            StringAssert.Contains("침공", hud.WaveContent); StringAssert.Contains("<b>15</b>초", hud.WaveContent);
            Assert.AreEqual(2, hud.WaveContent.Split('\n').Length);
            yield return VerifiedShot("p5s8_invasion_warning", true, false,
                new Subject("descending_ship", ship, 15), new Subject("landing_ring", landingMarker, 15));
            Assert.AreEqual(InvasionShipState.Descending, ship.State); Assert.AreEqual(600, ship.AltitudeMeters);

            int deployedBefore = gm.Stats.InvasionTroopsDeployed;
            ship.SimStep(15);
            Assert.AreEqual(InvasionShipState.Landed, ship.State); Assert.AreEqual(0, ship.AltitudeMeters);
            ship.SimStep(gm.Config.invasion.landPause);
            Assert.AreEqual(InvasionShipState.Unloading, ship.State); Assert.AreEqual(0, ship.DeployedCount);
            ship.SimStep(gm.Config.invasion.unloadInterval);
            Assert.AreEqual(InvasionShipState.Unloading, ship.State); Assert.AreEqual(1, ship.DeployedCount);
            Assert.AreEqual(2, ship.RemainingTroops); Assert.AreEqual(deployedBefore + 1, gm.Stats.InvasionTroopsDeployed);
            Assert.AreEqual(1, Enemy.Active.Count);
            Enemy deployed = Enemy.Active[0]; Assert.AreEqual(EnemyKind.Robot, deployed.Archetype); Assert.IsTrue(deployed.IsPresent);
            Assert.AreSame(gm.Planet, deployed.Body); Assert.IsTrue(ship.IsGroundObstacle); Assert.IsFalse(ship.IsPresent);
            Vector3 deploymentHeading = Vector3.ProjectOnPlane(deployed.Mover.LocalDirection, landingDirection).normalized;
            Assert.Greater(deploymentHeading.sqrMagnitude, .99f);
            Vector3 deploymentSide = Vector3.Cross(landingDirection, deploymentHeading).normalized;
            // Photograph across the real deployment direction so the robot is beside, rather than behind, its ship.
            PlaceView(landingDirection, deploymentSide * 35 + landingDirection * 23, deploymentHeading * 6 + landingDirection * 2, 58);
            yield return SettleForest(); RefreshUi();
            Assert.AreEqual(0, hud.InvasionMarkerCount); Assert.AreEqual(0, gm.ImpactMarkers.ShipActiveCount);
            Rect shipPixels = RendererPixels(ship.GetComponentsInChildren<Renderer>());
            Rect robotPixels = RendererPixels(deployed.GetComponentsInChildren<Renderer>());
            Assert.IsFalse(shipPixels.Overlaps(robotPixels), "the actual deployed robot is visually separate from the landed ship");
            Metric.Log("Landing photograph separated renderer ROIs: ship=" + shipPixels + ", robot=" + robotPixels);
            yield return VerifiedShot("p5s8_invasion_landing", false, false,
                new Subject("landed_ship", ship, 100), new Subject("deployed_robot", deployed, 15));
            Assert.AreEqual(1, ship.DeployedCount); Assert.AreEqual(InvasionShipState.Unloading, ship.State);
            deployed.Despawn(); ship.Despawn();

            Vector3 defenseDirection = Offset(origin, -120, right);
            Clear(defenseDirection, 28);
            Extractor source = SpawnBuilding<Extractor>(BuildingKind.Extractor, Offset(defenseDirection, -18, right));
            Assert.GreaterOrEqual(source.Production + gm.Headquarters.Production, 40, "actual default extractor/HQ supply covers radar10 + turret12 + laser18");
            Assert.IsTrue(gm.Power.Connect(gm.Headquarters, source));
            Laser laser = SpawnBuilding<Laser>(BuildingKind.Laser, defenseDirection);
            Turret turret = SpawnBuilding<Turret>(BuildingKind.Turret, Offset(defenseDirection, 9, right));
            Assert.IsTrue(gm.Power.Connect(gm.Headquarters, laser)); Assert.IsTrue(gm.Power.Connect(gm.Headquarters, turret));
            Enemy target = Enemy.Spawn(gm, EnemyKind.Spider, gm.Planet, Offset(defenseDirection, 20, forward));
            Assert.IsNotNull(target); Assert.AreEqual(500, target.Health);
            // The real public interaction applies the priority change; only the photographed aimed-object selection is fixed.
            Assert.IsNotNull(AimedProperty); AimedProperty.SetValue(interactor, laser);
            laser.TargetMode = TurretTargetMode.Nearest;
            Assert.IsTrue(interactor.CycleAimedDefenseMode()); Assert.AreEqual(TurretTargetMode.EnemyFirst, laser.TargetMode);
            turret.TargetMode = TurretTargetMode.EnemyFirst;
            float healthBefore = target.Health;
            for (int tick = 0; tick < 100 && turret.ShotsFired == 0; tick++) turret.Tick(.1f);
            Assert.Greater(turret.ShotsFired, 0, "actual aimed, line-of-fire checked turret shot");
            laser.Tick(.1f);
            Assert.AreSame(target, turret.CurrentTarget); Assert.AreSame(target, laser.CurrentTarget);
            Assert.IsTrue(laser.BeamActive); Assert.IsTrue(laser.Beam.enabled); Assert.Greater(laser.TotalDamageDealt, 0);
            Assert.Less(target.Health, healthBefore); Assert.IsTrue(target.IsPresent);
            Assert.AreEqual(1, laser.Efficiency, .0001f); Assert.AreEqual(1, turret.Efficiency, .0001f);
            PlaceView(defenseDirection, -forward * 27 + right * 27 + defenseDirection * 20, forward * 14 + right * 9 + defenseDirection * 2, 56);
            yield return SettleForest(); RefreshUi();
            Text targetLabel = hud.Canvas.transform.Find("Target/TargetText").GetComponent<Text>();
            StringAssert.Contains("적 우선", targetLabel.text); StringAssert.Contains("지상 적 조준 중", targetLabel.text);
            Assert.AreEqual(6, targetLabel.text.Split('\n').Length);
            Assert.LessOrEqual(targetLabel.preferredHeight, targetLabel.rectTransform.rect.height + 1);
            Assert.LessOrEqual(targetLabel.preferredWidth, targetLabel.rectTransform.rect.width + 1);
            Rect enemyPixels = RendererPixels(target.GetComponentsInChildren<Renderer>());
            Rect targetPanelPixels = RectPixels(hud.Canvas.transform.Find("Target").GetComponent<RectTransform>());
            Assert.IsFalse(enemyPixels.Overlaps(targetPanelPixels), "the actual beam target remains visible outside the real defense HUD panel");
            Metric.Log("Defense photograph separated enemy/HUD ROIs: enemy=" + enemyPixels + ", target panel=" + targetPanelPixels);
            yield return VerifiedShot("p5s8_defense_enemy", false, true,
                new Subject("laser", MeshRenderers(laser), 100), new Subject("turret", turret, 100),
                new Subject("target_enemy", target, 15), new Subject("actual_beam", new Renderer[] { laser.Beam }, 10));
            Assert.AreSame(target, laser.CurrentTarget); Assert.AreSame(target, turret.CurrentTarget);
            Assert.IsTrue(laser.BeamActive); Assert.Less(target.Health, healthBefore);
            Assert.AreEqual(startingWallet, gm.Wallet.Balance, "controlled direct prefab setup neither funds nor rewards the wallet");
            Assert.AreEqual(collected, gm.Stats.ResourcesCollected, "fixture clearing is not harvesting");
            Assert.IsTrue(gm.Headquarters.IsAlive); Assert.IsTrue(gm.Resources.isActiveAndEnabled);
            Assert.Greater(probe.RenderCount, 0);
            Metric.Log("Combat showcase: four controlled actual-Game views, 1920x1080; paused public actor steps, cloned spider HP500/startAltitude600, direct prefab placement and free raw power links, cleared photography discs and directional fill. Not natural thirty-minute gameplay. TurretShots="
                + turret.ShotsFired + ", LaserDamage=" + laser.TotalDamageDealt + ", enemyHP=" + target.Health + ", deployed=" + (gm.Stats.InvasionTroopsDeployed - deployedBefore));
#else
            Assert.Fail("This actual-scene capture requires the Editor PlayMode runner.");
            yield break;
#endif
        }

        static RenderTexture MakeTarget()
        {
            var result = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            result.Create(); return result;
        }
        static void Release(RenderTexture texture)
        { if (texture != null) { texture.Release(); Object.DestroyImmediate(texture); } }
        static Vector3 Tangent(Vector3 up)
        {
            Vector3 tangent = Vector3.ProjectOnPlane(Vector3.forward, up);
            return tangent.sqrMagnitude > .01f ? tangent.normalized : Vector3.ProjectOnPlane(Vector3.right, up).normalized;
        }
        Vector3 Offset(Vector3 from, float meters, Vector3 tangent) => GameSceneDecor.Offset(gm.Planet, from, meters, tangent);
        Vector3 Surface(Vector3 direction) => gm.Planet.transform.TransformPoint(direction * gm.Planet.Radius);
        void Clear(Vector3 direction, float radius) => gm.Resources.ClearDisc(gm.Planet, Surface(direction), radius);
        T SpawnBuilding<T>(BuildingKind kind, Vector3 direction) where T : Building
        {
            GameObject prefab = gm.Catalog.GetBuildingPrefab(kind); Assert.IsNotNull(prefab);
            Vector3 up = gm.Planet.transform.TransformDirection(direction);
            GameObject actor = Object.Instantiate(prefab, Surface(direction),
                SphereMath.SurfaceRotation(up, gm.Planet.transform.TransformDirection(Tangent(direction))), gm.Planet.transform);
            T building = actor.GetComponent<T>(); Assert.IsNotNull(building); Assert.IsTrue(building.IsAlive);
            return building;
        }
        void PlaceView(Vector3 localDirection, Vector3 localOffset, Vector3 localFocusOffset, float fov)
        {
            player.EnterBody(gm.Planet, localDirection);
            Vector3 centre = Surface(localDirection), up = gm.Planet.transform.TransformDirection(localDirection);
            camera.transform.position = centre + gm.Planet.transform.TransformDirection(localOffset);
            Vector3 focus = centre + gm.Planet.transform.TransformDirection(localFocusOffset);
            camera.transform.rotation = Quaternion.LookRotation(focus - camera.transform.position, up);
            camera.fieldOfView = fov; camera.farClipPlane = Mathf.Max(camera.farClipPlane, 12000);
            fill.transform.rotation = Quaternion.LookRotation(-up + gm.Planet.transform.TransformDirection(Tangent(localDirection)) * .3f);
        }
        IEnumerator SettleForest()
        {
            for (int frame = 0; frame < 220; frame++) yield return null;
            Assert.AreEqual(GameState.Playing, gm.State); Assert.IsTrue(SimulationLoop.IsDriving);
        }
        void RefreshUi()
        { gm.Detection.Refresh(); gm.ImpactMarkers.Refresh(); hud.RefreshNow(); hud.RefreshMarkersNow(); Canvas.ForceUpdateCanvases(); }

        IEnumerator VerifiedShot(string name, bool warning, bool defense, params Subject[] subjects)
        {
            RefreshUi(); hud.Canvas.enabled = true;
            yield return null; yield return null;
            Color32[] shown = SaveAndRead(name);
            hud.Canvas.enabled = false;
            yield return null; yield return null;
            Color32[] hidden = SaveAndRead(name + "_canvas_off_control");
            int resourcePixels = Different(shown, hidden, new Rect(24, Height - 148, 460, 124));
            int wavePixels = Different(shown, hidden, new Rect(Width - 454, Height - 116, 430, 92));
            Assert.Greater(resourcePixels, 150, "the PNG includes the real resource Canvas");
            Assert.Greater(wavePixels, 100, "the PNG includes the real two-line wave HUD");
            if (warning) Assert.Greater(Different(shown, hidden, new Rect(Width - 454, Height - 70, 430, 46)), 50, "the invasion alert first row is rendered");
            if (defense)
            {
                Rect targetRect = RectPixels(hud.Canvas.transform.Find("Target").GetComponent<RectTransform>());
                Assert.Greater(Different(shown, hidden, targetRect), 100, "the real aimed defense/priority panel is rendered");
            }
            Metric.Log(name + " actual Canvas ON/OFF: resource=" + resourcePixels + ", wave=" + wavePixels);
            foreach (Subject subject in subjects)
            {
                Rect bounds = RendererPixels(subject.Renderers);
                muted.Clear();
                foreach (Renderer renderer in subject.Renderers)
                    if (renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy) { renderer.enabled = false; muted.Add(renderer); }
                Assert.Greater(muted.Count, 0, subject.Name + " has actual visible renderers");
                yield return null; yield return null;
                Color32[] actorOff = SaveAndRead(name + "_" + subject.Name + "_off_control");
                int changed = Different(hidden, actorOff, bounds);
                foreach (Renderer renderer in muted) if (renderer != null) renderer.enabled = true;
                muted.Clear();
                Metric.Log(name + " actor=" + subject.Name + ", full renderer ROI=" + bounds + ", ON/OFF pixels=" + changed);
                Assert.Greater(changed, subject.MinimumPixels, "the saved Canvas-free PNG contains the actual " + subject.Name + " geometry");
                yield return null; yield return null;
            }
            hud.Canvas.enabled = true; yield return null; yield return null;
        }
        static Renderer[] MeshRenderers(Component actor)
        {
            var result = new List<Renderer>();
            foreach (Renderer renderer in actor.GetComponentsInChildren<Renderer>()) if (!(renderer is LineRenderer)) result.Add(renderer);
            return result.ToArray();
        }
        Rect RendererPixels(Renderer[] renderers)
        {
            bool found = false; Bounds bounds = default;
            foreach (Renderer renderer in renderers)
            {
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                if (!found) { bounds = renderer.bounds; found = true; } else bounds.Encapsulate(renderer.bounds);
            }
            Assert.IsTrue(found);
            Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 point = bounds.center + Vector3.Scale(bounds.extents, new Vector3(
                    (corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1));
                Vector3 viewport = camera.WorldToViewportPoint(point);
                Assert.Greater(viewport.z, 0, "the complete photographed renderer is in front of the camera");
                Vector2 pixel = new Vector2(viewport.x * Width, viewport.y * Height);
                min = Vector2.Min(min, pixel); max = Vector2.Max(max, pixel);
            }
            Rect rect = Rect.MinMaxRect(Mathf.Floor(min.x), Mathf.Floor(min.y), Mathf.Ceil(max.x), Mathf.Ceil(max.y));
            Assert.GreaterOrEqual(rect.xMin, 0); Assert.LessOrEqual(rect.xMax, Width);
            Assert.GreaterOrEqual(rect.yMin, 0); Assert.LessOrEqual(rect.yMax, Height);
            return rect;
        }
        Rect RectPixels(RectTransform rect)
        {
            var corners = new Vector3[4]; rect.GetWorldCorners(corners);
            Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
            foreach (Vector3 corner in corners)
            {
                Vector3 viewport = camera.WorldToViewportPoint(corner);
                Vector2 pixel = new Vector2(viewport.x * Width, viewport.y * Height);
                min = Vector2.Min(min, pixel); max = Vector2.Max(max, pixel);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }
        Color32[] SaveAndRead(string name)
        {
            string path = Path.Combine(OutputDirectory, name + ".png");
            RenderTexture previous = RenderTexture.active;
            var texture = new Texture2D(Width, Height, TextureFormat.RGB24, false, false);
            try
            {
                RenderTexture.active = captureTarget;
                texture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0); texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG());
                Assert.IsTrue(texture.LoadImage(File.ReadAllBytes(path)), "saved PNG decodes");
                Assert.AreEqual(Width, texture.width); Assert.AreEqual(Height, texture.height);
                Color32[] pixels = texture.GetPixels32(); int visible = 0; long brightness = 0;
                foreach (Color32 pixel in pixels)
                { if (Math.Max(pixel.r, Math.Max(pixel.g, pixel.b)) > 60) visible++; brightness += pixel.r + pixel.g + pixel.b; }
                Assert.Greater(visible, 1000, "PNG is not blank");
                Assert.Less(brightness / (double)(pixels.Length * 3), 245, "PNG is not a white rendering failure");
                Debug.Log("[SHOT] " + name + ": " + path + " (actual 1920x1080, visible pixels " + visible + ")");
                return pixels;
            }
            finally { RenderTexture.active = previous; Object.DestroyImmediate(texture); }
        }
        static int Different(Color32[] a, Color32[] b, Rect rect)
        {
            int changed = 0;
            for (int y = Mathf.Max(0, (int)rect.yMin); y < Mathf.Min(Height, (int)rect.yMax); y++)
            for (int x = Mathf.Max(0, (int)rect.xMin); x < Mathf.Min(Width, (int)rect.xMax); x++)
            {
                int i = y * Width + x;
                if (Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b) > 35) changed++;
            }
            return changed;
        }
    }
}
