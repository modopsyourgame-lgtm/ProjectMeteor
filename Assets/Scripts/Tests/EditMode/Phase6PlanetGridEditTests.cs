using System;
using System.IO;
using System.Security.Cryptography;
using NUnit.Framework;
using ProjectMeteor.EditorTools;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    public sealed class Phase6PlanetGridEditTests
    {
        const string LegacyPath = "Assets/Scripts/Tests/Fixtures/P6PlanetFaceGridLegacy.png";
        const string LegacySha = "38C6825E8233FDF02F7CA3A1B04A5CD94BB9C73B04E42AB0FD0B4FB482829253";

        [Test]
        public void LegacyPixelsRemainTheOriginalEighteenColumnStripe_WithSixPeakColumns()
        {
            byte[] bytes = File.ReadAllBytes(LegacyPath);
            using (SHA256 hash = SHA256.Create())
                Assert.AreEqual(LegacySha, BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", ""));
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
            try
            {
                Assert.IsTrue(texture.LoadImage(bytes));
                Assert.AreEqual(512, texture.width); Assert.AreEqual(512, texture.height);
                Color32[] pixels = texture.GetPixels32();
                int nonzero = 0, peak = 0;
                for (int x = 0; x < 512; x++)
                {
                    Color32 pixel = pixels[256 * 512 + x];
                    bool lit = pixel.r != 0 || pixel.g != 0 || pixel.b != 0;
                    Assert.AreEqual(x <= 8 || x >= 503, lit, "both tile edges are part of the full support");
                    if (lit) nonzero++;
                    if (pixel.r == 57 && pixel.g == 195 && pixel.b == 230) peak++;
                }
                Assert.AreEqual(18, nonzero); Assert.AreEqual(6, peak);
            }
            finally { Object.DestroyImmediate(texture); }
        }

        [TestCase(6000f, 1000f, 9, 1047.1975511965977)]
        [TestCase(2000f, 600f, 5, 628.3185307179587)]
        [TestCase(150f, 1000f, 1, 235.61944901923448)]
        [TestCase(6000f, 2000f, 5, 1884.9555921538758)]
        public void RoundedFaceRepeatUsesTheActualPeriod_NotTheRequestedSpacing(float radius, float spacing, int repeats, double period)
        {
            Assert.AreEqual(repeats, PlanetGridMath.RepeatCount(radius, spacing));
            Assert.AreEqual(period, PlanetGridMath.PeriodMeters(radius, spacing), 1e-8);
            Assert.AreEqual(512, PlanetGridMath.TextureSize);
        }

        [TestCase(0d, 1f)]
        [TestCase(1.5d, 1f)]
        [TestCase(3d, 1f)]
        [TestCase(6d, .5f)]
        [TestCase(9d, 0f)]
        [TestCase(12d, 0f)]
        public void TheLegacyCoreAndFalloffAreNormalizedToOneThirdOfTheNewHalfSupport(double distance, float intensity)
        {
            Assert.AreEqual(intensity, PlanetGridMath.Intensity(distance, 9), 1e-7);
        }

        [Test]
        public void FourMetersMeansBothSidesTogether_And512SamplesResolveOnlyTwoLitColumns()
        {
            double half = PlanetGridMath.HalfWidthPixels(6000, 1000, 4);
            Assert.AreEqual(.977847970356605f, half, 1e-7);
            int lit = 0;
            for (int x = 0; x < 512; x++)
            {
                float value = PlanetGridMath.PixelIntensity(x, 256, half);
                Assert.AreEqual(x == 0 || x == 511, value > 0);
                Assert.AreEqual(value, PlanetGridMath.PixelIntensity(256, x, half), 1e-7, "X/Y mask symmetry");
                Assert.AreEqual(value, PlanetGridMath.PixelIntensity(511 - x, 256, half), 1e-7, "periodic sides mirror");
                if (value > 0) lit++;
            }
            Assert.AreEqual(2, lit);
            Assert.AreEqual(.8242126f, PlanetGridMath.PixelIntensity(0, 256, half), .000001f);
            // Integrate the observed analytic support into independent equiangular world directions.
            // This is distinct from counting the two texel centers, whose total footprint is4.0906m.
            double low = 0, high = 10;
            const double actualPeriod = 1047.1975511965977;
            for (int i = 0; i < 60; i++)
            {
                double middle = (low + high) * .5;
                if (PlanetGridMath.Intensity(middle * 512 / actualPeriod, half) > 0) low = middle;
                else high = middle;
            }
            double faceArc = Math.PI * 6000 / 2, boundary = 4d / 9;
            CubeSphere.Direction(0, boundary - high / faceArc, .5, out double ax, out double ay, out double az);
            CubeSphere.Direction(0, boundary + high / faceArc, .5, out double bx, out double by, out double bz);
            double cx = ay * bz - az * by, cy = az * bx - ax * bz, cz = ax * by - ay * bx;
            double fullWorldSupport = 6000 * Math.Atan2(Math.Sqrt(cx * cx + cy * cy + cz * cz), ax * bx + ay * by + az * bz);
            Assert.AreEqual(4, fullWorldSupport, .00001);
            Metric.Log("P6 grid independent center-section: analytic full support=" + fullWorldSupport
                + "m;512px lit centers2, nominal texel footprint=" + (2 * actualPeriod / 512) + "m; filtering is separate.");
        }

        [TestCase(0f)]
        [TestCase(-2f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void InvalidOrZeroFullWidthProducesNoGrid(float width)
        {
            double half = PlanetGridMath.HalfWidthPixels(6000, 1000, width);
            Assert.AreEqual(0, half);
            Assert.AreEqual(0, PlanetGridMath.PixelIntensity(0, 0, half));
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void InvalidRadiusHasNoMetricPeriodOrSupport(float radius)
        {
            Assert.AreEqual(0, PlanetGridMath.PeriodMeters(radius, 1000));
            Assert.AreEqual(0, PlanetGridMath.HalfWidthPixels(radius, 1000, 4));
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void InvalidSpacingFallsBackToOneFaceRepeat_WithoutChangingRadius(float spacing)
        {
            Assert.AreEqual(1, PlanetGridMath.RepeatCount(150, spacing));
            Assert.AreEqual(235.61944901923448, PlanetGridMath.PeriodMeters(150, spacing), 1e-8);
        }

        [Test]
        public void InvalidSampleCoordinatesAndDistancesDoNotCreateEmission()
        {
            Assert.AreEqual(0, PlanetGridMath.PixelIntensity(-1, 0, 3));
            Assert.AreEqual(0, PlanetGridMath.PixelIntensity(0, -1, 3));
            Assert.AreEqual(0, PlanetGridMath.PixelIntensity(512, 0, 3));
            Assert.AreEqual(0, PlanetGridMath.PixelIntensity(0, 512, 3));
            Assert.AreEqual(0, PlanetGridMath.Intensity(double.NaN, 3));
            Assert.AreEqual(0, PlanetGridMath.Intensity(double.PositiveInfinity, 3));
            Assert.AreEqual(0, PlanetGridMath.Intensity(-1, 3));
            Assert.AreEqual(0, PlanetGridMath.Intensity(0, double.NaN));
        }

        [Test]
        public void Migration31FillsOnlyTheMissingGroup_AndPreservesEveryExistingCustomValue()
        {
            GameConfig config = GameConfig.CreateDefault();
            try
            {
                Assert.AreEqual(4, config.planetSurface.gridLineWidthMeters);
                Assert.AreEqual(.1f, config.planetSurface.gridEmissionMultiplier);
                Assert.GreaterOrEqual(GameConfigMigrations.LatestVersion, 31);
                Assert.AreEqual(31, GameConfigMigrations.Steps[30].Version);
                config.planetSurface.gridSpacingMeters = 777;
                config.planetSurface.detailTileMeters = 7;
                config.planetSurface.gridLineWidthMeters = 7.25f;
                config.planetSurface.gridEmissionMultiplier = 2.5f;
                config.planetSurface.chunksPerFrame = 9;
                config.pistol.range = 321;
                string custom = JsonUtility.ToJson(config);
                GameConfigMigrations.Steps[30].Apply(config);
                Assert.AreEqual(custom, JsonUtility.ToJson(config));
                config.planetSurface.gridLineWidthMeters = 0;
                config.planetSurface.gridEmissionMultiplier = 0;
                custom = JsonUtility.ToJson(config);
                GameConfigMigrations.Steps[30].Apply(config);
                Assert.AreEqual(custom, JsonUtility.ToJson(config), "explicit zero is a user setting");
                config.planetSurface = null;
                GameConfigMigrations.Steps[30].Apply(config);
                Assert.AreEqual(JsonUtility.ToJson(new PlanetSurfaceConfig()), JsonUtility.ToJson(config.planetSurface));
                config.schemaVersion = 30;
                Assert.AreEqual(GameConfigMigrations.LatestVersion - 30, GameConfigMigrations.Apply(config));
                string once = JsonUtility.ToJson(config);
                Assert.AreEqual(0, GameConfigMigrations.Apply(config)); Assert.AreEqual(once, JsonUtility.ToJson(config));
                Assert.AreEqual(321, config.pistol.range, "migration does not modify the pistol");
            }
            finally { Object.DestroyImmediate(config); }
        }
    }
}
