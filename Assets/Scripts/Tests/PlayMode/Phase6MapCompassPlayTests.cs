using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    public sealed class Phase6MapCompassPlayTests
    {
        TestWorld world;
        FakeInput input;
        IInputSource oldInput;
        float oldCapture, oldScale;
        bool saved;
        Camera camera;
        HudView hud;
        GameObject audioContext;
        GameManager Gm => world.Gm;
        PlayerController Player => Gm.Player;
        PlayerCameraRig Rig => Player.GetComponent<PlayerCameraRig>();

        IEnumerator Create(bool headquarters = true)
        {
            if (!saved)
            {
                oldInput = GameInput.Source; oldCapture = Time.captureDeltaTime; oldScale = Time.timeScale; saved = true;
            }
            Time.timeScale = 1; Time.captureDeltaTime = 1f / 256;
            bool hasListener = false;
            foreach (AudioListener listener in Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                if (listener.isActiveAndEnabled) { hasListener = true; break; }
            if (!hasListener) { audioContext = new GameObject("Map independent audio context"); audioContext.AddComponent<AudioListener>(); }
            world = TestWorld.Create(withPlayer: true, asteroids: true, withHeadquarters: headquarters);
            world.Planet.RotationSpeedDeg = 0;
            input = new FakeInput(); GameInput.Source = input; Gm.CursorLockEnabled = false;
            camera = world.CreateCamera(); if (audioContext != null) audioContext.transform.SetParent(camera.transform, false);
            var root = new GameObject("Map independent test HUD"); world.Track(root); hud = root.AddComponent<HudView>();
            yield return null; yield return null;
            Assert.IsNotNull(hud.Compass); Assert.IsNotNull(Gm.MapMarkers); Assert.IsNotNull(Gm.MapUi);
            Assert.IsFalse(Gm.Dev.FlightEnabled); Assert.IsFalse(Gm.Dev.InfiniteResourcesEnabled);
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (input != null) { input.Move = input.Look = Vector2.zero; input.FireHeld = false; input.MapPressed = false; }
            world?.Dispose(); world = null;
            if (audioContext != null) Object.DestroyImmediate(audioContext);
            if (saved) { GameInput.Source = oldInput; Time.captureDeltaTime = oldCapture; Time.timeScale = oldScale; }
            yield return null;
        }

        [UnityTest]
        public IEnumerator MarkerStoreRejectsInvalidStateAtomically_AndNeverReusesSessionIds()
        {
            yield return Create();
            MapMarkers store = Gm.MapMarkers; int version = store.Version;
            Assert.AreEqual(0, store.Entries.Count);
            Assert.IsFalse(store.TryAdd(null, Vector3.up, out int id)); Assert.AreEqual(0, id);
            Assert.IsFalse(store.TryAdd(world.Planet, Vector3.zero, out id)); Assert.AreEqual(0, id);
            Assert.IsFalse(store.TryAdd(world.Planet, new Vector3(float.NaN, 1, 0), out id)); Assert.AreEqual(0, id);
            Asteroid asteroid = Gm.Asteroids[0]; asteroid.gameObject.SetActive(false);
            Assert.IsFalse(store.TryAdd(asteroid, Vector3.right, out id)); Assert.AreEqual(0, id);
            asteroid.gameObject.SetActive(true);
            Assert.AreEqual(version, store.Version); Assert.AreEqual(0, store.Entries.Count);
            Assert.IsTrue(store.TryAdd(world.Planet, new Vector3(2, 3, 4), out int first));
            Assert.IsTrue(store.TryAdd(asteroid, Vector3.left * 9, out int second));
            Assert.AreEqual(1, first); Assert.AreEqual(2, second); Assert.AreEqual(version + 2, store.Version);
            Assert.AreSame(world.Planet, store.Entries[0].Body);
            Assert.Less(Vector3.Distance(new Vector3(2, 3, 4).normalized, store.Entries[0].LocalDirection), 1e-6);
            Assert.AreEqual(Vector3.left, store.Entries[1].LocalDirection);
            if (store.Entries is IList<MapMarker> mutable)
                Assert.Throws<NotSupportedException>(() => mutable.Clear(), "callers cannot mutate the session list behind its Version");
            Assert.IsFalse(store.Remove(987654)); Assert.AreEqual(version + 2, store.Version);
            Assert.IsTrue(store.Remove(first)); Assert.AreEqual(version + 3, store.Version);
            store.Clear(); Assert.AreEqual(version + 4, store.Version); Assert.AreEqual(0, store.Entries.Count);
            store.Clear(); Assert.AreEqual(version + 4, store.Version);
            Assert.IsTrue(store.TryAdd(world.Planet, Vector3.forward, out int third)); Assert.Greater(third, second);
        }

        [UnityTest]
        public IEnumerator MarkersSurviveMapCloseAndBodyMotion_ButAreClearedWithTheirWorld()
        {
            yield return Create();
            MapMarkers store = Gm.MapMarkers;
            Vector3 planetDirection = new Vector3(.2f, .7f, -.4f).normalized, asteroidDirection = new Vector3(-.8f, .3f, .4f).normalized;
            Assert.IsTrue(store.TryAdd(world.Planet, planetDirection, out int planetId));
            Assert.IsTrue(store.TryAdd(Gm.Asteroids[0], asteroidDirection, out int asteroidId));
            Vector3 storedPlanet = store.Entries[0].LocalDirection, storedAsteroid = store.Entries[1].LocalDirection;
            Assert.Less(Vector3.Distance(planetDirection, storedPlanet), 1e-6);
            Assert.Less(Vector3.Distance(asteroidDirection, storedAsteroid), 1e-6);
            int version = store.Version;
            DVec3 beforePlanet = Surface(store.Entries[0]), beforeAsteroid = Surface(store.Entries[1]);
            Gm.MapUi.Open(); yield return null; Gm.MapUi.Close();
            world.Planet.Rotate(37); world.SetSky(123);
            Assert.AreEqual(version, store.Version); Assert.AreEqual(planetId, store.Entries[0].Id); Assert.AreEqual(asteroidId, store.Entries[1].Id);
            Assert.AreEqual(storedPlanet, store.Entries[0].LocalDirection);
            Assert.AreEqual(storedAsteroid, store.Entries[1].LocalDirection);
            Assert.Greater((Surface(store.Entries[0]) - beforePlanet).Length, 100);
            Assert.Greater((Surface(store.Entries[1]) - beforeAsteroid).Length, 100);
            Gm.MapUi.Open(); yield return null; Assert.AreEqual(2, store.Entries.Count);
            world.Dispose(); world = null;
            Assert.AreEqual(0, store.Entries.Count, "GM lifetime owns session markers; no static or PlayerPrefs persistence");
            yield return Create(); Assert.AreEqual(0, Gm.MapMarkers.Entries.Count);
            Assert.IsTrue(Gm.MapMarkers.TryAdd(world.Planet, Vector3.up, out int fresh)); Assert.AreEqual(1, fresh);
        }

        [UnityTest]
        public IEnumerator ObserverUsesCurrentPlayerCameraAndSurfaceBody_WhileFlightKeepsItsSurfaceDefinition()
        {
            yield return Create();
            Rig.SetMode(CameraMode.FirstPerson); Rig.SetPitch(23); Rig.Place(0);
            Assert.IsTrue(Gm.TryGetMapObserver(out MapObserver observer));
            Assert.AreSame(Player.CurrentBody, observer.SurfaceBody); Assert.AreSame(Player.CurrentBody, observer.FrameBody);
            Assert.Less((observer.Position - DVec3.From(Player.transform.position)).Length, .00001);
            Assert.Less(Vector3.Distance(camera.transform.forward, observer.Forward), 1e-6);
            Assert.Greater(Vector3.Angle(Player.transform.forward, observer.Forward), 20, "observer follows pitch, not only the player's tangent forward");
            input.FlightTogglePressed = true; yield return null; input.FlightTogglePressed = false;
            Assert.IsTrue(Gm.Dev.FlightEnabled);
            input.AscendHeld = true; for (int i = 0; i < 32; i++) yield return null; input.AscendHeld = false;
            Assert.Greater(Player.Altitude, 3);
            Assert.IsTrue(Gm.TryGetMapObserver(out observer));
            Assert.AreSame(world.Planet, observer.SurfaceBody); Assert.AreSame(world.Planet, observer.FrameBody);
            Player.EnterBody(Gm.Asteroids[0], Vector3.up, 0, Vector3.forward); Rig.Place(0);
            Assert.IsTrue(Gm.TryGetMapObserver(out observer));
            Assert.AreSame(Gm.Asteroids[0], observer.SurfaceBody); Assert.AreSame(Gm.Asteroids[0], observer.FrameBody);
            Assert.Less(Vector3.Distance(camera.transform.forward, observer.Forward), 1e-6);
            Gm.PlayerHealth.TakeHit(100000);
            Assert.IsFalse(Gm.TryGetMapObserver(out observer)); Assert.AreEqual(default(DVec3), observer.Position);
            Assert.IsNull(observer.SurfaceBody); Assert.IsNull(observer.FrameBody); Assert.AreEqual(Vector3.zero, observer.Forward);
        }

        [UnityTest]
        public IEnumerator LandedAndFlyingShipObserversSeparateSurfaceDistanceFromTheNearestFrame()
        {
            yield return Create();
            Spaceship ship = HudShipTestUtil.BuildAndBoard(world, out _);
            Assert.IsTrue(Player.IsRiding); Assert.IsNull(Player.CurrentBody);
            Gm.Ships.PlaceCamera(0);
            Assert.IsTrue(Gm.TryGetMapObserver(out MapObserver observer));
            Assert.AreSame(world.Planet, observer.SurfaceBody); Assert.AreSame(world.Planet, observer.FrameBody);
            Assert.Less((ship.Position - observer.Position).Length, .00001);
            Asteroid asteroid = Gm.Asteroids[0];
            DVec3 position = asteroid.CenterExact + new DVec3(asteroid.Radius + 100, 0, 0);
            ship.BeginFlight(position, Vector3.zero, Quaternion.identity); Gm.Ships.PlaceCamera(0);
            Assert.AreSame(asteroid, ship.NearestBody, "positive control: the nearby body actually changed");
            Assert.IsTrue(Gm.TryGetMapObserver(out observer)); Assert.IsNull(observer.SurfaceBody);
            Assert.AreSame(asteroid, observer.FrameBody); Assert.Less((position - observer.Position).Length, .00001);
            Assert.Less(Vector3.Distance(camera.transform.forward, observer.Forward), 1e-6);
            ship.BeginFlight(world.Planet.CenterExact + new DVec3(20 * world.Planet.Radius, 0, 0), Vector3.zero, Quaternion.identity);
            Gm.Ships.PlaceCamera(0); Gm.MapUi.Open(); Gm.MapUi.RefreshNow();
            Assert.IsTrue(Gm.MapUi.IsOpen);
            Vector3 viewport = Gm.MapUi.View.Camera.WorldToViewportPoint(new Vector3(20, 0, 0));
            Assert.That(viewport.x, Is.InRange(0f, 1f)); Assert.That(viewport.y, Is.InRange(0f, 1f)); Assert.Greater(viewport.z, 0);
            Assert.IsNotNull(Gm.MapUi.View.PlayerIcon); Assert.IsTrue(Gm.MapUi.View.PlayerIcon.gameObject.activeInHierarchy);
            Gm.EndGame(GameOverReason.PlanetDestroyed);
            Assert.IsFalse(Gm.TryGetMapObserver(out observer)); Assert.IsNull(observer.FrameBody);
        }

        [UnityTest]
        public IEnumerator DisplayedBodiesUseCurrentOrbitAndSpin_WithoutAdvancingTheWorldAgain()
        {
            yield return Create();
            input.MapPressed = true; yield return null; input.MapPressed = false;
            Assert.IsTrue(Gm.MapUi.IsOpen);
            foreach (double time in new[] { 0.0, 123.0, 987.0 })
            {
                world.SetSky(time); world.Planet.Rotate(13);
                double clock = Gm.PlayTime, spin = world.Planet.SpinDegrees;
                Gm.MapUi.RefreshNow(); Gm.MapUi.RefreshNow();
                Assert.AreEqual(clock, Gm.PlayTime); Assert.AreEqual(spin, world.Planet.SpinDegrees);
                Transform planet = Gm.MapUi.View.BodyVisual(world.Planet); Assert.IsNotNull(planet);
                Quaternion mapRotation = planet.rotation * Quaternion.Inverse(world.Planet.transform.rotation);
                foreach (Asteroid asteroid in Gm.Asteroids)
                {
                    Transform shown = Gm.MapUi.View.BodyVisual(asteroid); Assert.IsNotNull(shown);
                    DVec3 relative = asteroid.CenterExact - world.Planet.CenterExact;
                    Vector3 expected = planet.position + mapRotation * new Vector3((float)(relative.X / world.Planet.Radius), (float)(relative.Y / world.Planet.Radius), (float)(relative.Z / world.Planet.Radius));
                    Assert.Less(Vector3.Distance(expected, shown.position), .00002f, asteroid.BodyName + " independent current-centre projection");
                    Assert.AreEqual(asteroid.Radius / world.Planet.Radius, shown.lossyScale.x / planet.lossyScale.x, .000001);
                }
            }
        }

        [UnityTest]
        public IEnumerator ActualBuildingAndMarkerAnchorsFollowTheirOriginalBodyPose()
        {
            yield return Create();
            Building turret = world.SpawnTurret(TestWorld.Dir(140, 22));
            Assert.IsTrue(Gm.MapMarkers.TryAdd(world.Planet, new Vector3(.3f, -.5f, .7f), out int first));
            Assert.IsTrue(Gm.MapMarkers.TryAdd(Gm.Asteroids[0], new Vector3(.6f, .7f, -.2f), out int second));
            Gm.MapUi.Open(); yield return null; yield return null;
            foreach (double time in new[] { 7.0, 321.0, 777.0 })
            {
                world.SetSky(time); world.Planet.Rotate(19); Gm.MapUi.RefreshNow();
                Transform origin = Gm.MapUi.View.BodyVisual(world.Planet);
                Quaternion frame = origin.rotation * Quaternion.Inverse(world.Planet.transform.rotation);
                foreach (Building building in new[] { (Building)Gm.Headquarters, turret })
                {
                    Transform shown = Gm.MapUi.View.BuildingVisual(building); Assert.IsNotNull(shown);
                    AssertProjected(DVec3.From(building.transform.position), shown.position, origin.position, frame);
                    Assert.IsNull(shown.GetComponentInChildren<Building>(), "the map anchor is not a second gameplay building");
                }
                foreach (MapMarker marker in Gm.MapMarkers.Entries)
                {
                    Assert.That(marker.Id, Is.EqualTo(first).Or.EqualTo(second));
                    Transform shown = Gm.MapUi.View.MarkerVisual(marker.Id); Assert.IsNotNull(shown);
                    AssertProjected(Surface(marker), shown.position, origin.position, frame);
                }
                foreach (CelestialBody body in CelestialBody.All)
                {
                    Transform shown = Gm.MapUi.View.BodyVisual(body); Assert.IsNotNull(shown);
                    Assert.IsNull(shown.GetComponentInChildren<Collider>(), "map spheres do not enter gameplay collision queries");
                    Assert.IsNull(shown.GetComponentInChildren<CelestialBody>());
                }
            }
        }

        [UnityTest]
        public IEnumerator ActualCompassLabelsUseSurfaceArcsForTheSameBody_AndLinesForOtherBodies()
        {
            yield return Create();
            Vector3 start = Local(world.Planet, Player.transform.position);
            Vector3 tangent = Vector3.ProjectOnPlane(new Vector3(.4f, -.2f, .9f), start).normalized;
            Vector3 goal = (start * .5f + tangent * (float)(Math.Sqrt(3) * .5)).normalized;
            Player.EnterBody(world.Planet, start, 100, world.Planet.transform.rotation * tangent); Rig.Place(0);
            Assert.IsTrue(Gm.MapMarkers.TryAdd(world.Planet, goal, out int sameId));
            Assert.IsTrue(Gm.MapMarkers.TryAdd(Gm.Asteroids[0], new Vector3(.2f, .8f, -.5f), out int otherId));
            // Freeze only this displayed-geometry observation. The separate UI tests prove M does not pause the world.
            Time.timeScale = 0; yield return null; yield return null;
            Assert.IsTrue(Gm.TryGetMapObserver(out MapObserver observer));
            double surface = Arc(Local(world.Planet, Player.transform.position), goal, world.Planet.Radius);
            double chord = (Surface(Gm.MapMarkers.Entries[0]) - observer.Position).Length;
            Assert.Greater(Math.Abs(surface - chord), 200, "positive control distinguishes an arc from a world chord, even at altitude");
            Assert.AreEqual("#" + sameId + " " + Math.Round(surface) + " m", hud.Compass.MarkerLabel(sameId).text);
            double straight = (Surface(Gm.MapMarkers.Entries[1]) - observer.Position).Length;
            Assert.AreEqual("#" + otherId + " " + Math.Round(straight) + " m", hud.Compass.MarkerLabel(otherId).text);
            double hq = Arc(Local(world.Planet, Player.transform.position), Local(world.Planet, Gm.Headquarters.transform.position), world.Planet.Radius);
            Assert.AreEqual("HQ " + Math.Round(hq) + " m", hud.Compass.HeadquartersLabel.text);
            Assert.IsTrue(hud.Compass.HeadquartersIcon.gameObject.activeInHierarchy, "HQ remains present regardless of camera bearing");
        }

        [UnityTest]
        public IEnumerator RearSeamOnlyCanonicalizesOffscreenTargetIcons_WhileCustomZeroAndFullFovKeepTheirOriginalSides()
        {
            yield return Create();
            Assert.AreEqual(.001f, Gm.Config.map.compassRearSeamDegrees);
            Assert.AreEqual(1f, MapConfig.MaxCompassRearSeamDegrees);
            Vector3 worldUp = world.Planet.transform.TransformDirection(Vector3.up);
            Vector3 north = Vector3.ProjectOnPlane(world.Planet.Axis, worldUp).normalized;
            Assert.Greater(north.sqrMagnitude, .99f);
            Player.EnterBody(world.Planet, Vector3.up, 0, north);
            Rig.SetMode(CameraMode.FirstPerson); Rig.SetPitch(0); Rig.Place(0);
            Time.timeScale = 0;
            yield return null; yield return null;
            Assert.IsTrue(Gm.TryGetMapObserver(out MapObserver observer));
            worldUp = (observer.Position - world.Planet.CenterExact).ToVector3().normalized;
            north = Vector3.ProjectOnPlane(world.Planet.Axis, worldUp).normalized;
            Vector3 east = Vector3.Cross(worldUp, north).normalized;
            double heading = Math.Atan2(Dot(observer.Forward, east), Dot(observer.Forward, north));
            float[] rearAngles = { 179.9995f, -179.9995f, 179.998f, -179.998f, 179.5f, -179.5f, 178.5f, -178.5f };
            var ids = new int[rearAngles.Length]; var originalDirections = new Vector3[rearAngles.Length];
            var rawDeltas = new float[rearAngles.Length];
            Gm.MapMarkers.Clear();
            for (int i = 0; i < rearAngles.Length; i++)
            {
                double bearing = heading + rearAngles[i] * Math.PI / 180.0;
                Vector3 tangent = north * (float)Math.Cos(bearing) + east * (float)Math.Sin(bearing);
                double arc = 100.0 / world.Planet.Radius;
                Vector3 target = worldUp * (float)Math.Cos(arc) + tangent * (float)Math.Sin(arc);
                Vector3 local = world.Planet.transform.InverseTransformDirection(target);
                Assert.IsTrue(Gm.MapMarkers.TryAdd(world.Planet, local, out ids[i]));
                originalDirections[i] = Gm.MapMarkers.Entries[i].LocalDirection;
                Vector3 storedWorld = world.Planet.transform.TransformDirection(originalDirections[i]);
                double independentDelta = Signed(Math.Atan2(Dot(storedWorld, east), Dot(storedWorld, north)) * 180.0 / Math.PI - heading * 180.0 / Math.PI);
                Assert.AreEqual(rearAngles[i], independentDelta, .0001, "the actual stored target is strictly inside or outside the intended display band");
                Assert.IsTrue(CompassMath.TryHeading(worldUp, observer.Forward, world.Planet.Axis, out float rawHeading));
                Assert.IsTrue(CompassMath.TrySurfaceBearing(worldUp, storedWorld, world.Planet.Axis, out _, out float rawBearing));
                rawDeltas[i] = CompassMath.DeltaDegrees(rawHeading, rawBearing);
                Assert.AreEqual(rearAngles[i], rawDeltas[i], .0001, "pure math retains each signed rear bearing");
            }
            int version = Gm.MapMarkers.Version; long queries = Gm.Navigation.QueryCount;
            int[] originalSides = { 1, -1, 1, -1, 1, -1, 1, -1 };
            int[] defaultSides = { -1, -1, 1, -1, 1, -1, 1, -1 };
            void Check(float storedBand, float fov, int[] sides)
            {
                Gm.Config.map.compassRearSeamDegrees = storedBand; Gm.Config.map.compassFovDegrees = fov;
                hud.Compass.Refresh();
                if (float.IsNaN(storedBand)) Assert.IsTrue(float.IsNaN(Gm.Config.map.compassRearSeamDegrees));
                else Assert.AreEqual(storedBand, Gm.Config.map.compassRearSeamDegrees, "display normalization must not rewrite the saved setting");
                for (int i = 0; i < ids.Length; i++)
                {
                    RectTransform icon = hud.Compass.MarkerIcon(ids[i]); Assert.IsTrue(icon.gameObject.activeInHierarchy);
                    Assert.AreEqual(sides[i] * 314f, icon.anchoredPosition.x, .1f, "actual rear icon " + rearAngles[i] + " / band " + storedBand + " / FOV " + fov);
                    Assert.AreEqual(originalDirections[i], Gm.MapMarkers.Entries[i].LocalDirection);
                }
                Assert.AreEqual(version, Gm.MapMarkers.Version); Assert.AreEqual(queries, Gm.Navigation.QueryCount);
                Assert.IsTrue(Gm.TryGetMapObserver(out MapObserver current));
                Assert.AreEqual(observer.Position, current.Position); Assert.AreEqual(observer.Forward, current.Forward);
            }

            Check(.001f, 180, defaultSides);
            Check(0, 180, originalSides);
            Check(.01f, 180, new[] { -1, -1, -1, -1, 1, -1, 1, -1 });
            Check(42, 180, new[] { -1, -1, -1, -1, -1, -1, 1, -1 });
            Check(.001f, 360, originalSides); Check(42, 360, originalSides);
            foreach (float invalid in new[] { -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                Check(invalid, 180, defaultSides);

            float exactBoundary = 180f - Mathf.Abs(rawDeltas[0]);
            Assert.That(exactBoundary, Is.GreaterThan(0).And.LessThan(.001f));
            Gm.Config.map.compassFovDegrees = 180;
            Gm.Config.map.compassRearSeamDegrees = exactBoundary; hud.Compass.Refresh();
            Assert.AreEqual(-314, hud.Compass.MarkerIcon(ids[0]).anchoredPosition.x, .1f, "the observed representable rear-band boundary is inclusive");
            Gm.Config.map.compassRearSeamDegrees = exactBoundary * .5f; hud.Compass.Refresh();
            Assert.AreEqual(314, hud.Compass.MarkerIcon(ids[0]).anchoredPosition.x, .1f, "a smaller band keeps the same unchanged target on its original side");
            Assert.IsTrue(CompassMath.TryHeading(worldUp, observer.Forward, world.Planet.Axis, out float finalHeading));
            for (int i = 0; i < ids.Length; i++)
            {
                Vector3 target = world.Planet.transform.TransformDirection(originalDirections[i]);
                Assert.IsTrue(CompassMath.TrySurfaceBearing(worldUp, target, world.Planet.Axis, out _, out float bearing));
                Assert.AreEqual(rawDeltas[i], CompassMath.DeltaDegrees(finalHeading, bearing), "the display fix cannot alter pure bearings or navigation geometry");
                Assert.AreEqual(originalDirections[i], Gm.MapMarkers.Entries[i].LocalDirection);
            }
            Assert.AreEqual(version, Gm.MapMarkers.Version); Assert.AreEqual(queries, Gm.Navigation.QueryCount);
        }

        [UnityTest] public IEnumerator ACenteredMarkerIsReachedAlongItsGreatCircle_AtX1() => WalkARealGreatCircle(1, false);
        [UnityTest] public IEnumerator ACenteredMarkerIsReachedAlongItsGreatCircle_AtX8() => WalkARealGreatCircle(8, false);
        [UnityTest] public IEnumerator ACenteredMarkerIsReachedAlongItsGreatCircle_AtX64() => WalkARealGreatCircle(64, false);
        [UnityTest] public IEnumerator TheSameGuidanceWorksOnAnAsteroid_UsingThePlanetsWorldNorth() => WalkARealGreatCircle(8, true);

        IEnumerator WalkARealGreatCircle(int multiplier, bool asteroid)
        {
            yield return Create(headquarters: false);
            CelestialBody body = asteroid ? (CelestialBody)Gm.Asteroids[0] : world.Planet;
            Vector3 start = new Vector3(.37f, .71f, -.59f).normalized;
            Vector3 tangent = Vector3.ProjectOnPlane(new Vector3(.6f, -.3f, .7f), start).normalized;
            double angle = 80 / body.Radius;
            Vector3 goal = (start * (float)Math.Cos(angle) + tangent * (float)Math.Sin(angle)).normalized;
            Player.EnterBody(body, start, 0, body.transform.rotation * tangent);
            Rig.SetMode(CameraMode.FirstPerson); Rig.SetPitch(0); Rig.Place(0);
            Assert.IsTrue(Gm.MapMarkers.TryAdd(body, goal, out int id));
            yield return null;
            Assert.IsTrue(CompassMath.TryHeading(Player.Up, camera.transform.forward, world.Planet.Axis, out float heading));
            Vector3 targetWorld = body.transform.rotation * goal;
            Assert.IsTrue(CompassMath.TrySurfaceBearing(Player.Up, targetWorld, world.Planet.Axis, out _, out float bearing));
            Assert.Less(Math.Abs(Signed(heading - bearing)), .01);
            RectTransform icon = hud.Compass.MarkerIcon(id); Assert.IsNotNull(icon);
            Vector3 iconPoint = hud.Compass.Rect.InverseTransformPoint(icon.position);
            Assert.AreEqual(hud.Compass.Rect.rect.center.x, iconPoint.x, .4, "the actual displayed marker is centred before forward-only walking");
            world.UseMultiplier(multiplier);
            Vector3 normal = Vector3.Cross(start, goal).normalized, previous = Local(body, Player.transform.position);
            double distance = 0, maxPlane = 0, time = Gm.PlayTime;
            input.Move = Vector2.up; input.Look = Vector2.zero;
            int movingFrames = 2560 / multiplier, coastingFrames = 256 / multiplier;
            for (int frame = 0; frame < movingFrames + coastingFrames; frame++)
            {
                if (frame == movingFrames) input.Move = Vector2.zero;
                yield return null;
                Vector3 at = Local(body, Player.transform.position);
                distance += Arc(previous, at, body.Radius); previous = at;
                maxPlane = Math.Max(maxPlane, Math.Abs(Dot(at, normal)) * body.Radius);
                Assert.LessOrEqual(Gm.Sim.LastStepSeconds, 1f / 60 + 1e-7f);
            }
            input.Move = Vector2.zero;
            double remaining = Arc(Local(body, Player.transform.position), goal, body.Radius);
            Assert.AreEqual(11, Gm.PlayTime - time, .002);
            Assert.AreEqual(80, distance, .08, "fixed forward input plus acceleration/deceleration covers the declared arc");
            Assert.Less(remaining, .08); Assert.Less(maxPlane, .02, "the route stays on the independently defined great-circle plane");
            Assert.Less(Math.Abs(Player.Altitude), .02);
            Assert.IsFalse(Gm.Dev.FlightEnabled); Assert.IsFalse(Gm.Dev.InfiniteResourcesEnabled);
            Metric.Log("P6 map actual WASD great-circle: body=" + body.BodyName + " x" + multiplier + " arc=" + distance.ToString("F5")
                + " remaining=" + remaining.ToString("F5") + " maxPlane=" + maxPlane.ToString("F5") + " gameSeconds=" + (Gm.PlayTime - time).ToString("F5"));
        }

        static Vector3 Local(CelestialBody body, Vector3 point) => body.transform.InverseTransformPoint(point).normalized;
        static double Signed(double d) => (d % 360 + 540) % 360 - 180;
        static double Dot(Vector3 a, Vector3 b) => a.x * (double)b.x + a.y * (double)b.y + a.z * (double)b.z;
        static double Arc(Vector3 a, Vector3 b, double radius)
        {
            double x = a.y * (double)b.z - a.z * (double)b.y, y = a.z * (double)b.x - a.x * (double)b.z, z = a.x * (double)b.y - a.y * (double)b.x;
            return radius * Math.Atan2(Math.Sqrt(x * x + y * y + z * z), Dot(a, b));
        }
        static DVec3 Surface(MapMarker marker)
        {
            Vector3 radial = marker.Body.transform.rotation * marker.LocalDirection.normalized;
            return marker.Body.CenterExact + new DVec3(radial.x * (double)marker.Body.Radius, radial.y * (double)marker.Body.Radius, radial.z * (double)marker.Body.Radius);
        }
        void AssertProjected(DVec3 worldPoint, Vector3 actual, Vector3 origin, Quaternion frame)
        {
            DVec3 relative = worldPoint - world.Planet.CenterExact;
            Vector3 expected = origin + frame * new Vector3((float)(relative.X / world.Planet.Radius), (float)(relative.Y / world.Planet.Radius), (float)(relative.Z / world.Planet.Radius));
            Assert.Less(Vector3.Distance(expected, actual), .00002f);
        }
    }
}
