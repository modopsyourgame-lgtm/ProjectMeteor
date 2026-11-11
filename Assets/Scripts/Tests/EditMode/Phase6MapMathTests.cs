using System;
using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    public sealed class Phase6MapMathTests
    {
        [TestCase(0)] [TestCase(90)] [TestCase(180)] [TestCase(270)] [TestCase(359)]
        public void CompassCardinalsAndWrap_UseTheSpecifiedWorldNorth(int degrees)
        {
            Vector3 up = Vector3.up, axis = Vector3.forward;
            double a = degrees * Math.PI / 180;
            var forward = new Vector3((float)Math.Sin(a), 7, (float)Math.Cos(a));
            Assert.IsTrue(CompassMath.TryFrame(up, axis, out Vector3 north, out Vector3 east));
            AssertVector(Vector3.forward, north, 1e-6); AssertVector(Vector3.right, east, 1e-6);
            Assert.IsTrue(CompassMath.TryHeading(up * 3, forward, axis * 5, out float heading));
            Assert.That(Math.Abs(Wrap(heading - degrees)), Is.LessThan(.0001));
        }

        [Test]
        public void ArbitraryTiltedFrames_MatchAnIndependentDoubleCrossProductOracle()
        {
            var random = new System.Random(14649);
            for (int i = 0; i < 192; i++)
            {
                Vector3 up = RandomDirection(random), axis = RandomDirection(random), forward = RandomDirection(random);
                D u = new D(up).Unit, a = new D(axis).Unit;
                D n = (a - u * D.Dot(a, u)).Unit, e = D.Cross(u, n).Unit;
                D f = new D(forward) - u * D.Dot(new D(forward), u);
                if (f.Length < .05 || D.Cross(u, a).Length < .05) { i--; continue; }
                double expected = Positive(Math.Atan2(D.Dot(f, e), D.Dot(f, n)) * 180 / Math.PI);
                Assert.IsTrue(CompassMath.TryFrame(up, axis, out Vector3 actualNorth, out Vector3 actualEast));
                AssertVector(n.Vector, actualNorth, 2e-6); AssertVector(e.Vector, actualEast, 2e-6);
                Assert.IsTrue(CompassMath.TryHeading(up, forward, axis, out float actual));
                Assert.Less(Math.Abs(Wrap(actual - expected)), .0001, "independent frame " + i);
            }
        }

        [Test]
        public void PolesHaveADeterministicFrame_AndVerticalLookIsNotARealHeading()
        {
            Assert.IsTrue(CompassMath.TryFrame(Vector3.up, Vector3.up, out Vector3 north, out Vector3 east));
            AssertVector(Vector3.right, north, 1e-6); AssertVector(Vector3.back, east, 1e-6);
            Assert.IsTrue(CompassMath.TryFrame(Vector3.down, Vector3.up, out north, out east));
            AssertVector(Vector3.right, north, 1e-6); AssertVector(Vector3.forward, east, 1e-6);
            Assert.IsFalse(CompassMath.TryHeading(Vector3.up, Vector3.up * 2, Vector3.forward, out float heading));
            Assert.AreEqual(0, heading);
        }

        [Test]
        public void SurfaceBearingUsesTheInitialGreatCircleTangent_NotAWorldXZHeading()
        {
            Vector3 up = new Vector3(.3f, .8f, -.45f).normalized;
            Vector3 target = new Vector3(-.6f, .2f, .7f).normalized, axis = new Vector3(.2f, .9f, .3f).normalized;
            D u = new D(up).Unit, t = new D(target).Unit, a = new D(axis).Unit;
            D tangent = (t - u * D.Dot(u, t)).Unit;
            D north = (a - u * D.Dot(a, u)).Unit, east = D.Cross(u, north);
            double bearing = Positive(Math.Atan2(D.Dot(tangent, east), D.Dot(tangent, north)) * 180 / Math.PI);
            Assert.IsTrue(CompassMath.TrySurfaceBearing(up, target, axis, out Vector3 actual, out float angle));
            AssertVector(tangent.Vector, actual, 2e-6); Assert.Less(Math.Abs(Wrap(angle - bearing)), .0001);
            Assert.IsFalse(CompassMath.TrySurfaceBearing(up, up, axis, out actual, out angle));
            Assert.AreEqual(Vector3.zero, actual); Assert.AreEqual(0, angle);
            Assert.IsTrue(CompassMath.TrySurfaceBearing(Vector3.up, Vector3.down, Vector3.forward, out actual, out angle));
            AssertVector(Vector3.forward, actual, 1e-6); Assert.AreEqual(0, angle);
        }

        [TestCase(359, 1, 2)] [TestCase(1, 359, -2)] [TestCase(0, 180, -180)]
        [TestCase(180, 0, -180)] [TestCase(720, -719, 1)]
        public void RelativeAnglesUseTheShortestSignedHalfOpenInterval(float heading, float bearing, float expected)
            => Assert.AreEqual(expected, CompassMath.DeltaDegrees(heading, bearing), .00001);

        [Test]
        public void InvalidCompassInputsAreExplicitlyRejected_WithoutPlausibleOutputs()
        {
            Vector3[] invalid = { Vector3.zero, new Vector3(float.NaN, 0, 1), new Vector3(0, float.PositiveInfinity, 0) };
            foreach (Vector3 v in invalid)
            {
                Assert.IsFalse(CompassMath.TryFrame(v, Vector3.up, out Vector3 north, out Vector3 east));
                Assert.AreEqual(Vector3.zero, north); Assert.AreEqual(Vector3.zero, east);
                Assert.IsFalse(CompassMath.TryFrame(Vector3.up, v, out north, out east));
                Assert.AreEqual(Vector3.zero, north); Assert.AreEqual(Vector3.zero, east);
                Assert.IsFalse(CompassMath.TryHeading(Vector3.up, v, Vector3.forward, out float angle)); Assert.AreEqual(0, angle);
                Assert.IsFalse(CompassMath.TrySurfaceBearing(Vector3.up, v, Vector3.forward, out Vector3 tangent, out angle));
                Assert.AreEqual(Vector3.zero, tangent); Assert.AreEqual(0, angle);
            }
            Assert.Catch<ArgumentException>(() => CompassMath.DeltaDegrees(float.NaN, 1));
            Assert.Catch<ArgumentException>(() => CompassMath.DeltaDegrees(1, float.PositiveInfinity));
        }

        [Test]
        public void ArcDistancesKeepSubMetrePrecisionAndIgnoreRadialHeight()
        {
            Assert.AreEqual(6000 * Math.PI / 2, MapMath.SurfaceDistance(Vector3.right * 3, Vector3.forward * 9, 6000), 1e-8);
            Assert.AreEqual(150 * Math.PI, MapMath.SurfaceDistance(Vector3.up, Vector3.down, 150), 1e-8);
            Vector3 a = new Vector3(.764333129f, .293414235f, .57419765f);
            Vector3 b = new Vector3(.76434809f, .293350518f, .574210286f);
            double expected = Distance(a, b, 6000);
            Assert.Greater(expected, .39); Assert.Less(expected, .41);
            Assert.AreEqual(expected, MapMath.SurfaceDistance(a, b, 6000), 1e-7);
            Assert.AreEqual(0, MapMath.SurfaceDistance(Vector3.right, Vector3.up, 0));
        }

        [Test]
        public void LargeOriginTransformsSubtractDoublesBeforeProducingMapFloats()
        {
            DVec3 origin = new DVec3(1e12, -2e12, 3e12), world = origin + new DVec3(12.5, -34.25, 56.75);
            Vector3 map = MapMath.ToMap(world, origin, Quaternion.identity, 2);
            AssertVector(new Vector3(6.25f, -17.125f, 28.375f), map, 1e-6);
            Assert.Less((world.ToVector3() - origin.ToVector3()).magnitude, 1, "a float-first implementation would erase this positive displacement");
            DVec3 restored = MapMath.ToWorld(map, origin, Quaternion.identity, 2);
            AssertD(world, restored, .0001);
            Quaternion rotation = Quaternion.Euler(0, 90, 0);
            Vector3 turned = MapMath.ToMap(new DVec3(2, 4, 6), default, rotation, 2);
            AssertVector(new Vector3(3, 2, -1), turned, 2e-6);
            AssertD(new DVec3(2, 4, 6), MapMath.ToWorld(turned, default, rotation, 2), .00002);
        }

        [Test]
        public void SurfacePointsNormalizeDirectionsAndQuaternion_AndSupportZeroRadius()
        {
            var center = new DVec3(100, 200, 300);
            Quaternion quarter = Quaternion.Euler(0, 90, 0);
            var scaled = new Quaternion(quarter.x * 4, quarter.y * 4, quarter.z * 4, quarter.w * 4);
            AssertD(new DVec3(100, 200, 290), MapMath.SurfacePoint(center, scaled, 10, Vector3.right * 7), .00002);
            AssertD(center, MapMath.SurfacePoint(center, quarter, 0, Vector3.up), 0);
        }

        [Test]
        public void SpherePickingChoosesTheNearSurface_AndInvertsTheRenderedBodyRotation()
        {
            var ray = new Ray(new Vector3(2, 3, -6), Vector3.forward);
            Assert.IsTrue(MapMath.TryPickSurface(ray, new Vector3(2, 3, 4), 2, Quaternion.Euler(0, 90, 0), out float t, out Vector3 local));
            Assert.AreEqual(8, t, .00001); AssertVector(Vector3.right, local, .00001);
            Assert.IsTrue(MapMath.TryPickSurface(new Ray(Vector3.zero, Vector3.right), Vector3.zero, 2, Quaternion.identity, out t, out local));
            Assert.AreEqual(2, t, .00001); AssertVector(Vector3.right, local, .00001);
            Assert.IsTrue(MapMath.TryPickSurface(new Ray(new Vector3(-5, 2, 0), Vector3.right), Vector3.zero, 2, Quaternion.identity, out t, out local));
            Assert.AreEqual(5, t, .00001); AssertVector(Vector3.up, local, .00001);
            Assert.IsFalse(MapMath.TryPickSurface(new Ray(new Vector3(-5, 2.001f, 0), Vector3.right), Vector3.zero, 2, Quaternion.identity, out t, out local));
            Assert.AreEqual(0, t); Assert.AreEqual(Vector3.zero, local);
            Assert.IsFalse(MapMath.TryPickSurface(new Ray(new Vector3(0, 0, 5), Vector3.forward), Vector3.zero, 2, Quaternion.identity, out t, out local));
            Assert.AreEqual(0, t); Assert.AreEqual(Vector3.zero, local);
        }

        [Test]
        public void InvalidMapGeometryNeverSilentlyReturnsAValidLookingPosition()
        {
            Assert.Catch<ArgumentException>(() => MapMath.SurfaceDistance(Vector3.zero, Vector3.up, 1));
            Assert.Catch<ArgumentException>(() => MapMath.SurfaceDistance(Vector3.up, Vector3.right, -1));
            Assert.Catch<ArgumentException>(() => MapMath.SurfaceDistance(Vector3.up, Vector3.right, double.NaN));
            Assert.Catch<ArgumentException>(() => MapMath.SurfacePoint(default, default, 1, Vector3.up));
            Assert.Catch<ArgumentException>(() => MapMath.SurfacePoint(new DVec3(double.NaN, 0, 0), Quaternion.identity, 1, Vector3.up));
            Assert.Catch<ArgumentException>(() => MapMath.ToMap(default, default, Quaternion.identity, 0));
            Assert.Catch<ArgumentException>(() => MapMath.ToWorld(Vector3.zero, default, Quaternion.identity, double.PositiveInfinity));
            Assert.IsFalse(MapMath.TryPickSurface(new Ray(Vector3.zero, Vector3.forward), Vector3.zero, 0, Quaternion.identity, out float t, out Vector3 local));
            Assert.AreEqual(0, t); Assert.AreEqual(Vector3.zero, local);
            Assert.IsFalse(MapMath.TryPickSurface(new Ray(Vector3.zero, Vector3.forward), Vector3.zero, 1, default, out t, out local));
            Assert.AreEqual(0, t); Assert.AreEqual(Vector3.zero, local);
        }

        [Test]
        public void Map33DefaultsAndMigration_PreserveCustomAndExplicitZeroValuesIdempotently()
        {
            var config = GameConfig.CreateDefault();
            try
            {
                Assert.AreEqual(32, GameConfigMigrations.Steps[31].Version, "inventory keeps its released migration");
                Assert.AreEqual(33, GameConfigMigrations.Steps[32].Version);
                Assert.GreaterOrEqual(GameConfigMigrations.LatestVersion, 42);
                var m = config.map;
                Assert.AreEqual(1100, m.panelWidth); Assert.AreEqual(760, m.panelHeight); Assert.AreEqual(200, m.listWidth);
                Assert.AreEqual(16, m.padding); Assert.AreEqual(1024, m.renderTextureSize); Assert.AreEqual(30, m.mapLayer);
                Assert.AreEqual(1.1f, m.initialZoom); Assert.AreEqual(0f, m.minZoom); Assert.AreEqual(4, m.maxZoom); Assert.AreEqual(.15f, m.zoomStep);
                Assert.AreEqual(.9f, m.coordinatePanelFraction); Assert.AreEqual(200f, m.closestGlobeWidth);
                Assert.AreEqual(16f, m.mapIconSize); Assert.AreEqual(16, m.mapMarkerFontSize);
                Assert.AreEqual(.25f, m.dragDegreesPerPixel); Assert.AreEqual(5, m.dragThresholdPixels); Assert.AreEqual(12, m.markerPickPixels);
                Assert.AreEqual(12, m.iconSize); Assert.AreEqual(96, m.orbitSegments); Assert.AreEqual(640, m.compassWidth);
                Assert.AreEqual(20, m.mapLabelHeight);
                Assert.AreEqual(20, m.compassHeight); Assert.AreEqual(12, m.compassTop); Assert.AreEqual(16, m.compassFontSize);
                Assert.AreEqual(13, m.compassMarkerFontSize); Assert.AreEqual(180, m.compassFovDegrees); Assert.AreEqual(30, m.compassTickDegrees);
                Assert.AreEqual(.001f, m.compassRearSeamDegrees); Assert.AreEqual(1f, MapConfig.MaxCompassRearSeamDegrees);
                Assert.AreEqual(20, m.compassTickRowHeight); Assert.AreEqual(12, m.compassIconRowHeight);
                Assert.AreEqual(16, m.compassDistanceRowHeight); Assert.AreEqual(2, m.compassRowGap);
                Assert.AreEqual(56, m.compassHeadingWidth); Assert.AreEqual(2, m.compassHqBorderPixels);
                Assert.AreEqual(8, m.compassHealthGap); Assert.AreEqual(4, m.planetHealthPadding);
                Assert.AreEqual(30, m.planetHealthTextHeight); Assert.AreEqual(20, m.planetHealthBarHeight);
                Assert.AreEqual(2, m.planetHealthRowGap);
                m.initialZoom = 0; m.zoomStep = 0; m.dragDegreesPerPixel = 0; m.padding = 0;
                m.compassRearSeamDegrees = .125f;
                m.panelWidth = 977; m.renderTextureSize = 512; m.mapLayer = 29; m.compassTop = 0;
                string before = JsonUtility.ToJson(m);
                m.compassHeight = 0; m.compassRowGap = 0; m.compassDistanceRowHeight = 0;
                before = JsonUtility.ToJson(m);
                config.schemaVersion = 32;
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 32, GameConfigMigrations.Apply(config)); Assert.AreEqual(GameConfigMigrations.LatestVersion, config.schemaVersion);
                Assert.AreEqual(before, JsonUtility.ToJson(config.map));
                Assert.AreEqual(0, GameConfigMigrations.Apply(config)); Assert.AreEqual(before, JsonUtility.ToJson(config.map));
                m.compassRearSeamDegrees = 0; string seamDisabled = JsonUtility.ToJson(m);
                config.schemaVersion = 32;
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 32, GameConfigMigrations.Apply(config));
                Assert.AreEqual(0, config.map.compassRearSeamDegrees);
                Assert.AreEqual(seamDisabled, JsonUtility.ToJson(config.map), "an explicit zero keeps the display seam disabled");
                Assert.AreEqual(0, GameConfigMigrations.Apply(config));
                Assert.AreEqual(seamDisabled, JsonUtility.ToJson(config.map));
                config.map = null; config.schemaVersion = 32;
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 32, GameConfigMigrations.Apply(config));
                Assert.AreEqual(JsonUtility.ToJson(new MapConfig()), JsonUtility.ToJson(config.map));
            }
            finally { Object.DestroyImmediate(config); }
        }

        [TestCase(.25f, 0f)]
        [TestCase(.42f, .42f)]
        public void Map50_OnlyReplacesTheFormerZoomDefault(float previousMinimum, float expected)
        {
            var config = GameConfig.CreateDefault();
            try
            {
                config.schemaVersion = 49;
                config.map.minZoom = previousMinimum;
                config.map.coordinatePanelFraction = .8f;
                config.map.closestGlobeWidth = 350f;
                config.map.mapMarkerFontSize = 19;
                config.map.mapIconSize = 21f;
                GameConfigMigrations.Apply(config);
                Assert.AreEqual(GameConfigMigrations.LatestVersion, config.schemaVersion);
                Assert.AreEqual(expected, config.map.minZoom);
                Assert.AreEqual(.8f, config.map.coordinatePanelFraction);
                Assert.AreEqual(350f, config.map.closestGlobeWidth);
                Assert.AreEqual(19, config.map.mapMarkerFontSize);
                Assert.AreEqual(21f, config.map.mapIconSize);
                Assert.Zero(GameConfigMigrations.Apply(config));
            }
            finally { Object.DestroyImmediate(config); }
        }

        [Test]
        public void TheRealKeyboardMIsAPressedEdge_AndDoesNotConsumeExistingBindings()
        {
            IInputSource oldSource = GameInput.Source; Keyboard oldKeyboard = Keyboard.current;
            InputSettings oldSettings = InputSystem.settings, fixture = null; Keyboard keyboard = null;
            try
            {
                fixture = Object.Instantiate(oldSettings); fixture.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
                fixture.SetInternalFeatureFlag("RUN_PLAYER_UPDATES_IN_EDIT_MODE", true); InputSystem.settings = fixture;
                keyboard = InputSystem.AddDevice<Keyboard>(); keyboard.MakeCurrent(); GameInput.ResetToDevice();
                void State(params Key[] keys) { InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys)); InputSystem.Update(); }
                State(); Assert.IsFalse(GameInput.MapPressed);
                State(Key.M); Assert.IsTrue(keyboard.wasUpdatedThisFrame); Assert.IsTrue(GameInput.MapPressed);
                Assert.AreEqual(0, GameInput.NumberPressed); Assert.AreEqual(0, GameInput.TimeScaleStepPressed);
                State(Key.M); Assert.IsFalse(GameInput.MapPressed, "holding M cannot repeatedly toggle the map");
                State(); State(Key.M, Key.I, Key.F10, Key.B, Key.Digit2, Key.RightBracket);
                Assert.IsTrue(GameInput.MapPressed); Assert.IsTrue(GameInput.SettingsPressed); Assert.IsTrue(GameInput.BuildMenuPressed);
                Assert.IsTrue(GameInput.InventoryPressed, "adding M must retain the actual I key binding");
                Assert.AreEqual(2, GameInput.NumberPressed); Assert.AreEqual(1, GameInput.TimeScaleStepPressed);
                State(); Assert.IsFalse(GameInput.MapPressed);
            }
            finally
            {
                try
                {
                    if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
                    if (fixture != null) fixture.SetInternalFeatureFlag("RUN_PLAYER_UPDATES_IN_EDIT_MODE", false);
                }
                finally
                {
                    InputSystem.settings = oldSettings; if (fixture != null) Object.DestroyImmediate(fixture);
                    if (oldKeyboard != null && oldKeyboard.added) oldKeyboard.MakeCurrent(); GameInput.Source = oldSource;
                }
            }
            Assert.AreSame(oldSettings, InputSystem.settings); Assert.AreSame(oldSource, GameInput.Source);
            if (oldKeyboard != null && oldKeyboard.added) Assert.AreSame(oldKeyboard, Keyboard.current);
        }

        static Vector3 RandomDirection(System.Random r) => new Vector3((float)(r.NextDouble() * 2 - 1), (float)(r.NextDouble() * 2 - 1), (float)(r.NextDouble() * 2 - 1)).normalized;
        static double Positive(double d) => (d % 360 + 360) % 360;
        static double Wrap(double d) => (d % 360 + 540) % 360 - 180;
        static double Distance(Vector3 a, Vector3 b, double radius)
        { D x = new D(a).Unit, y = new D(b).Unit; return radius * Math.Atan2(D.Cross(x, y).Length, D.Dot(x, y)); }
        static void AssertVector(Vector3 expected, Vector3 actual, double tolerance)
        { Assert.AreEqual(expected.x, actual.x, tolerance); Assert.AreEqual(expected.y, actual.y, tolerance); Assert.AreEqual(expected.z, actual.z, tolerance); }
        static void AssertD(DVec3 expected, DVec3 actual, double tolerance)
        { Assert.AreEqual(expected.X, actual.X, tolerance); Assert.AreEqual(expected.Y, actual.Y, tolerance); Assert.AreEqual(expected.Z, actual.Z, tolerance); }
        readonly struct D
        {
            public readonly double X, Y, Z;
            public D(Vector3 v) { X = v.x; Y = v.y; Z = v.z; }
            D(double x, double y, double z) { X = x; Y = y; Z = z; }
            public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
            public D Unit => this * (1 / Length);
            public Vector3 Vector => new Vector3((float)X, (float)Y, (float)Z);
            public static D operator -(D a, D b) => new D(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
            public static D operator *(D a, double b) => new D(a.X * b, a.Y * b, a.Z * b);
            public static double Dot(D a, D b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
            public static D Cross(D a, D b) => new D(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        }
    }
}
