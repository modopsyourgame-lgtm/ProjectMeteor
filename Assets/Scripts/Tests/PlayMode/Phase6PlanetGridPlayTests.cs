using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    public sealed class Phase6PlanetGridPlayTests
    {
        TestWorld world;
        PlanetSurface surface;
        Material source;
        Camera camera;
        readonly List<Object> owned = new List<Object>();
        float previousScale;
        PlanetSurfaceConfig Config => world.Config.planetSurface;

        [SetUp] public void SaveClock() => previousScale = Time.timeScale;
        [TearDown]
        public void Cleanup()
        {
            world?.Dispose(); world = null;
            foreach (Object value in owned) if (value != null) Object.DestroyImmediate(value);
            owned.Clear(); Time.timeScale = previousScale;
        }

        void Create()
        {
            world = TestWorld.Create(c => c.devTools.showPlanetGrid = true, terrain: true);
            world.Planet.RotationSpeedDeg = 0;
            GameInput.Source = new FakeInput(); world.Gm.Dev.LockForAutomation();
            camera = world.CreateCamera();
            camera.transform.SetPositionAndRotation(world.Planet.Center + Vector3.up * (world.Planet.Radius + 2),
                Quaternion.LookRotation(Vector3.forward, Vector3.up));
            surface = world.Planet.Surface;
            source = new Material(surface.SourceMaterial) { name = "Planet grid independent test source" };
            owned.Add(source);
            Assert.AreEqual("PlanetFaceGrid", source.GetTexture("_EmissionMap").name);
            AssertRgb(new Color(.4f, 1.36f, 1.6f), source.GetColor("_EmissionColor"));
            surface.Configure(world.Planet.Radius, Config, source);
            surface.Rebuild(camera.transform.position);
            Assert.Greater(surface.ActiveCount, 0); Assert.IsTrue(surface.ManagesGridVisuals);
            Assert.IsNotNull(surface.RuntimeMaterial); Assert.IsNotNull(surface.GridMask);
            world.Gm.Sim.ForceDriver = true; Time.timeScale = 0; world.Gm.Sim.BeginFrame();
        }

        static void AssertRgb(Color expected, Color actual)
        {
            Assert.AreEqual(expected.r, actual.r, .000001f);
            Assert.AreEqual(expected.g, actual.g, .000001f);
            Assert.AreEqual(expected.b, actual.b, .000001f);
        }
        static int LitColumns(Texture2D texture)
        {
            Color32[] pixels = texture.GetPixels32(); int result = 0;
            for (int x = 0; x < texture.width; x++)
            {
                Color32 pixel = pixels[(texture.height / 2) * texture.width + x];
                if (pixel.r != 0 || pixel.g != 0 || pixel.b != 0) result++;
            }
            return result;
        }
        static void AssertPixel(Color32 pixel, byte r, byte g, byte b)
        { Assert.AreEqual(r, pixel.r); Assert.AreEqual(g, pixel.g); Assert.AreEqual(b, pixel.b); Assert.AreEqual(255, pixel.a); }

        [Test]
        public void ActualChunksShareOneGeneratedTwoColumnMask_AndMultiplyTheOriginalHdrExactlyOnce()
        {
            Create();
            Material runtime = surface.RuntimeMaterial; Texture2D mask = surface.GridMask;
            Assert.AreNotSame(source, runtime); Assert.AreSame(mask, runtime.GetTexture("_EmissionMap"));
            Assert.AreEqual(512, mask.width); Assert.AreEqual(512, mask.height);
            Assert.AreEqual(TextureFormat.RGBA32, mask.format); Assert.Greater(mask.mipmapCount, 1);
            Assert.AreEqual(TextureWrapMode.Repeat, mask.wrapMode); Assert.AreEqual(FilterMode.Bilinear, mask.filterMode);
            Assert.AreEqual(source.GetTexture("_EmissionMap").anisoLevel, mask.anisoLevel);
            Assert.AreEqual(2, LitColumns(mask));
            Color32[] pixels = mask.GetPixels32();
            AssertPixel(pixels[256 * 512], 47, 161, 189);
            AssertPixel(pixels[256 * 512 + 511], 47, 161, 189);
            AssertPixel(pixels[256 * 512 + 1], 0, 0, 0);
            AssertPixel(pixels[256 * 512 + 256], 0, 0, 0);
            AssertRgb(new Color(.04f, .136f, .16f), runtime.GetColor("_EmissionColor"));
            Assert.AreSame(source.GetTexture("_BaseMap"), runtime.GetTexture("_BaseMap"));
            Assert.AreSame(source.GetTexture("_DetailAlbedoMap"), runtime.GetTexture("_DetailAlbedoMap"));
            Assert.AreEqual(source.GetColor("_BaseColor"), runtime.GetColor("_BaseColor"));
            Assert.AreEqual(new Vector2(9, 9), runtime.GetTextureScale("_BaseMap"));
            Assert.AreEqual(new Vector2(2356, 2356), runtime.GetTextureScale("_DetailAlbedoMap"));
            foreach (ChunkId id in surface.ActiveIds)
            {
                Assert.IsTrue(surface.TryGetChunk(id, out _, out Transform transform));
                Assert.AreSame(runtime, transform.GetComponent<MeshRenderer>().sharedMaterial);
            }
            Assert.AreNotSame(mask, source.GetTexture("_EmissionMap"));
            AssertRgb(new Color(.4f, 1.36f, 1.6f), source.GetColor("_EmissionColor"));
        }

        [Test]
        public void ExplicitRefreshRestoresOverridesWithoutRegenerating_AndStrengthDoesNotChangeBaseOrDetail()
        {
            Create(); Material runtime = surface.RuntimeMaterial; Texture2D mask = surface.GridMask;
            int builds = surface.GridMaskBuildCount;
            Texture baseMap = runtime.GetTexture("_BaseMap"), detail = runtime.GetTexture("_DetailAlbedoMap");
            Vector2 baseScale = runtime.GetTextureScale("_BaseMap"), detailScale = runtime.GetTextureScale("_DetailAlbedoMap");
            Color baseColor = runtime.GetColor("_BaseColor");
            runtime.SetTexture("_EmissionMap", source.GetTexture("_EmissionMap")); runtime.SetColor("_EmissionColor", Color.black);
            surface.RefreshGridVisuals();
            Assert.AreSame(mask, runtime.GetTexture("_EmissionMap")); Assert.AreSame(mask, surface.GridMask);
            Assert.AreEqual(builds, surface.GridMaskBuildCount); AssertRgb(new Color(.04f, .136f, .16f), runtime.GetColor("_EmissionColor"));
            Config.gridEmissionMultiplier = 2.5f; surface.RefreshGridVisuals();
            AssertRgb(new Color(1f, 3.4f, 4f), runtime.GetColor("_EmissionColor"));
            Assert.AreEqual(builds, surface.GridMaskBuildCount); Assert.AreSame(mask, surface.GridMask);
            surface.RefreshGridVisuals(); AssertRgb(new Color(1f, 3.4f, 4f), runtime.GetColor("_EmissionColor"));
            Assert.AreSame(baseMap, runtime.GetTexture("_BaseMap")); Assert.AreSame(detail, runtime.GetTexture("_DetailAlbedoMap"));
            Assert.AreEqual(baseScale, runtime.GetTextureScale("_BaseMap")); Assert.AreEqual(detailScale, runtime.GetTextureScale("_DetailAlbedoMap"));
            Assert.AreEqual(baseColor, runtime.GetColor("_BaseColor"));
            AssertRgb(new Color(.4f, 1.36f, 1.6f), source.GetColor("_EmissionColor"));
        }

        [Test]
        public void MaskBytesRoundTheOriginalFloatPalette_AndCustomRadiusSpacingChangeTheActualMask()
        {
            Create();
            Config.gridLineWidthMeters = (float)(1.5 * 1047.1975511965977 / 512);
            surface.RefreshGridVisuals();
            AssertPixel(surface.GridMask.GetPixels32()[256 * 512], 29, 98, 115);
            Config.gridLineWidthMeters = 4; Config.gridSpacingMeters = 600;
            surface.Configure(2000, Config, source); surface.RefreshGridVisuals();
            Assert.AreEqual(new Vector2(5, 5), surface.RuntimeMaterial.GetTextureScale("_BaseMap"));
            Assert.AreEqual(4, LitColumns(surface.GridMask), "4m support on the shorter628.3185m period resolves four centers");
            Config.gridSpacingMeters = 1000;
            surface.Configure(150, Config, source); surface.RefreshGridVisuals();
            Assert.AreEqual(Vector2.one, surface.RuntimeMaterial.GetTextureScale("_BaseMap"));
            Assert.AreEqual(8, LitColumns(surface.GridMask), "the same4m support uses eight centers on a235.6194m period");
        }

        [TestCase(0f)]
        [TestCase(-4f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void InvalidOrZeroWidthTurnsOnlyTheGridMaskOff_AndItsKeyRemainsCached(float width)
        {
            Create(); Material runtime = surface.RuntimeMaterial; Color baseColor = runtime.GetColor("_BaseColor");
            Config.gridLineWidthMeters = width; surface.RefreshGridVisuals();
            Texture2D mask = surface.GridMask; int builds = surface.GridMaskBuildCount;
            Assert.AreEqual(0, LitColumns(mask));
            for (int i = 0; i < 20; i++) { surface.RefreshGridVisuals(); surface.UpdateSurface(camera.transform.position, false); }
            Assert.AreSame(mask, surface.GridMask); Assert.AreEqual(builds, surface.GridMaskBuildCount);
            Assert.AreEqual(baseColor, runtime.GetColor("_BaseColor"));
            if (float.IsNaN(width)) Assert.IsTrue(float.IsNaN(Config.gridLineWidthMeters));
            else Assert.AreEqual(width, Config.gridLineWidthMeters, "runtime normalization preserves the user's stored value");
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void InvalidOrZeroMultiplierTurnsEmissionOff_WithoutRegeneratingOrRewritingTheSetting(float multiplier)
        {
            Create(); Texture2D mask = surface.GridMask; int builds = surface.GridMaskBuildCount;
            Config.gridEmissionMultiplier = multiplier;
            for (int i = 0; i < 20; i++) { surface.RefreshGridVisuals(); surface.UpdateSurface(camera.transform.position, false); }
            AssertRgb(Color.black, surface.RuntimeMaterial.GetColor("_EmissionColor"));
            Assert.AreSame(mask, surface.GridMask); Assert.AreEqual(builds, surface.GridMaskBuildCount);
            if (float.IsNaN(multiplier)) Assert.IsTrue(float.IsNaN(Config.gridEmissionMultiplier));
            else Assert.AreEqual(multiplier, Config.gridEmissionMultiplier);
        }

        [Test]
        public void ACustomEmissionMapIsPreservedAndNeverManagedAsThePrototypeGrid()
        {
            Create();
            var custom = new Texture2D(2, 2) { name = "User-authored emission" }; owned.Add(custom);
            source.SetTexture("_EmissionMap", custom); source.SetColor("_EmissionColor", new Color(.7f, .8f, 1.2f));
            surface.Configure(world.Planet.Radius, Config, source); surface.RefreshGridVisuals();
            Assert.IsFalse(surface.ManagesGridVisuals); Assert.IsNull(surface.GridMask);
            int builds = surface.GridMaskBuildCount;
            Config.gridLineWidthMeters = 0; Config.gridEmissionMultiplier = 0; surface.RefreshGridVisuals();
            Assert.AreSame(custom, surface.RuntimeMaterial.GetTexture("_EmissionMap"));
            AssertRgb(new Color(.7f, .8f, 1.2f), surface.RuntimeMaterial.GetColor("_EmissionColor"));
            Assert.AreEqual(builds, surface.GridMaskBuildCount); Assert.AreSame(custom, source.GetTexture("_EmissionMap"));
        }

        [Test]
        public void DefaultGridIsOffAndSettingsButtonTogglesBothLayersWithoutEditingTheAsset()
        {
            world = TestWorld.Create(terrain: true);
            surface = world.Planet.Surface;
            surface.RefreshGridVisuals();
            Material runtime = surface.RuntimeMaterial;
            Assert.IsFalse(world.Config.devTools.showPlanetGrid);
            Assert.IsFalse(world.Gm.Dev.PlanetGridEnabled);
            Assert.IsNull(surface.GridMask, "the default view does not allocate the development texture");
            AssertRgb(Color.black, runtime.GetColor("_EmissionColor"));
            Assert.IsFalse(runtime.IsKeywordEnabled("_DETAIL_MULX2"));
            Assert.IsTrue(surface.SourceMaterial.IsKeywordEnabled("_DETAIL_MULX2"));

            SettingsMenu menu = world.Gm.Settings;
            menu.Open();
            Assert.IsTrue(menu.PlanetGridButton.isActiveAndEnabled);
            menu.PlanetGridButton.onClick.Invoke();
            AssertRgb(new Color(.04f, .136f, .16f), runtime.GetColor("_EmissionColor"));
            Assert.IsTrue(runtime.IsKeywordEnabled("_DETAIL_MULX2"));
            Texture2D mask = surface.GridMask;
            Assert.IsNotNull(mask);
            menu.PlanetGridButton.onClick.Invoke();
            AssertRgb(Color.black, runtime.GetColor("_EmissionColor"));
            Assert.IsFalse(runtime.IsKeywordEnabled("_DETAIL_MULX2"));
            Assert.AreSame(mask, surface.GridMask);
            Assert.IsFalse(world.Config.devTools.showPlanetGrid, "the button only changes this running game");
            menu.Close();

            world.Config.devTools.enabled = false;
            world.Gm.Dev.SetPlanetGrid(true);
            menu.Open();
            Assert.IsFalse(menu.PlanetGridButton.gameObject.activeInHierarchy);
            Assert.IsFalse(world.Gm.Dev.PlanetGridEnabled);
            menu.Close();
        }

        [Test]
        public void TurningOffTheGridPreservesAuthoredDetailEvenAlongsideTheStockEmission()
        {
            Create();
            var uniqueDetail = new Texture2D(2, 2) { name = "Custom surface grain" };
            owned.Add(uniqueDetail);
            source.SetTexture("_DetailAlbedoMap", uniqueDetail);
            surface.Configure(world.Planet.Radius, Config, source);
            world.Gm.Dev.SetPlanetGrid(false);
            Assert.IsTrue(surface.RuntimeMaterial.IsKeywordEnabled("_DETAIL_MULX2"));
            Assert.AreSame(uniqueDetail, surface.RuntimeMaterial.GetTexture("_DetailAlbedoMap"));
            AssertRgb(Color.black, surface.RuntimeMaterial.GetColor("_EmissionColor"));
        }

        [Test]
        public void WarmRefreshAndActualSurfaceUpdatesAllocateNothing_WithTheSameProbePositiveControl()
        {
            Create(); Texture2D mask = surface.GridMask; Material runtime = surface.RuntimeMaterial;
            Action refresh = () => { surface.RefreshGridVisuals(); surface.UpdateSurface(camera.transform.position, false); };
            for (int i = 0; i < 20; i++) refresh();
            int builds = surface.GridMaskBuildCount;
            // The generic probe primes byte-array size classes only through 240 bytes.
            // Retain a bounded 1KB prefill before the unchanged 200-array positive sample.
            HudAllocationPlayTests.MeasureBytes(1, () => { });
            byte[][] priming = HudAllocationPlayTests.PrimeKnownArrayClass(out int primeCollections, out long primeGrowth);
            var known = new byte[200][];
            int collectionsBefore = GC.CollectionCount(0);
            long positive = HudAllocationPlayTests.MeasureBytes(1, () =>
            { for (int i = 0; i < known.Length; i++) known[i] = new byte[1024]; }, prime: false);
            int positiveCollections = GC.CollectionCount(0) - collectionsBefore;
            Metric.Log("P6 grid positive probe: same-class prefill arrays=" + priming.Length
                + ", prefill growth=" + primeGrowth + "B, prefill GC=" + primeCollections + ", measured GC=" + positiveCollections + ", measured200x1024=" + positive + "B");
            Assert.GreaterOrEqual(positive, 150 * 1024L);
            long bytes = HudAllocationPlayTests.MeasureMinBytes(1000, refresh);
            Assert.AreEqual(0, bytes); Assert.AreEqual(builds, surface.GridMaskBuildCount);
            Assert.AreSame(mask, surface.GridMask); Assert.AreSame(runtime, surface.RuntimeMaterial);
            GC.KeepAlive(known);
            GC.KeepAlive(priming);
            Metric.Log("P6 grid warm1000 refresh+surfaceUpdate: known200KiB probe=" + positive + "B, steady=" + bytes + "B, same material/mask/buildCount");
        }

        [UnityTest]
        public IEnumerator ReplacingAndDestroyingASurfaceReleasesEveryOldRuntimeMaskAndMaterial_ButKeepsTheSource()
        {
            Create(); Texture2D firstMask = surface.GridMask; Material firstMaterial = surface.RuntimeMaterial;
            Texture originalMap = source.GetTexture("_EmissionMap"); int builds = surface.GridMaskBuildCount;
            Config.gridLineWidthMeters = 8; surface.RefreshGridVisuals();
            Texture2D secondMask = surface.GridMask;
            Assert.AreNotSame(firstMask, secondMask); Assert.AreEqual(builds + 1, surface.GridMaskBuildCount);
            Assert.AreSame(firstMaterial, surface.RuntimeMaterial);
            yield return null;
            Assert.IsTrue(firstMask == null, "Destroy is deferred until the actual frame ends");
            surface.Configure(world.Planet.Radius, Config, source); surface.RefreshGridVisuals();
            Texture2D finalMask = surface.GridMask; Material finalMaterial = surface.RuntimeMaterial;
            Assert.AreEqual(builds + 2, surface.GridMaskBuildCount);
            Assert.AreNotSame(firstMaterial, finalMaterial); Assert.AreNotSame(secondMask, finalMask);
            yield return null;
            Assert.IsTrue(secondMask == null); Assert.IsTrue(firstMaterial == null);
            Object.Destroy(surface); yield return null;
            Assert.IsTrue(finalMask == null); Assert.IsTrue(finalMaterial == null);
            Assert.IsTrue(source != null); Assert.IsTrue(originalMap != null);
            Assert.AreSame(originalMap, source.GetTexture("_EmissionMap"));
            AssertRgb(new Color(.4f, 1.36f, 1.6f), source.GetColor("_EmissionColor"));
        }
    }
}
