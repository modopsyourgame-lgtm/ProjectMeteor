using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    public sealed class Phase6DevHudInputTests
    {
        TestWorld world;
        HudView hud;
        FakeInput input;
        Camera camera;
        Text power;
        RenderTexture target;
        GameManager Gm => world.Gm;

        [UnitySetUp]
        public IEnumerator Setup()
        {
            world = TestWorld.Create(withPlayer: true);
            world.Planet.RotationSpeedDeg = 0;
            input = new FakeInput(); GameInput.Source = input;
            camera = world.CreateCamera();
            var go = new GameObject("Phase6 developer HUD test"); world.Track(go);
            hud = go.AddComponent<HudView>();
            yield return null; yield return null;
            Gm.enabled = false;
            Assert.IsNotNull(Gm.Dev); Assert.IsTrue(Gm.Dev.Available);
            Assert.IsFalse(Gm.Dev.FlightEnabled); Assert.IsFalse(Gm.Dev.InfiniteResourcesEnabled);
            power = hud.Canvas.transform.Find("TopLeft/Power").GetComponent<Text>();
            hud.RefreshNow();
            Assert.AreEqual("전력  생산 0 / 소비 0\n전력망 0개", power.text, "independent unchanged default HUD golden");
        }

        [TearDown]
        public void Cleanup()
        {
            if (camera != null) camera.targetTexture = null;
            if (target != null) { target.Release(); Object.DestroyImmediate(target); target = null; }
            GameInput.ResetToDevice(); world?.Dispose();
        }

        void SetFlags(bool flight, bool infinite)
        {
            Assert.IsTrue(Gm.Dev.TrySetFlight(flight));
            Assert.IsTrue(Gm.Dev.TrySetInfiniteResources(infinite));
            Assert.AreEqual(flight, Gm.Dev.FlightEnabled); Assert.AreEqual(infinite, Gm.Dev.InfiniteResourcesEnabled);
            hud.RefreshNow();
        }

        [TestCase(false, false, "전력망 0개", "")]
        [TestCase(true, false, "전력망 0개 · 비행", "비행")]
        [TestCase(false, true, "전력망 0개 · 무한 자원", "무한 자원")]
        [TestCase(true, true, "전력망 0개 · 비행 · 무한 자원", "비행 · 무한 자원")]
        public void AllFourStates_UseTheExistingTwoPowerRows_WithoutChangingTheWallet(
            bool flight, bool infinite, string secondRow, string status)
        {
            ResourceCost before = Gm.Wallet.Balance;
            int changes = 0; Gm.Wallet.Changed += _ => changes++;
            SetFlags(flight, infinite);
            Assert.AreEqual("전력  생산 0 / 소비 0\n" + secondRow, power.text);
            Assert.AreEqual(status, hud.DevToolStatusContent);
            Assert.AreEqual(2, power.text.Split('\n').Length);
            Assert.AreEqual(before, Gm.Wallet.Balance); Assert.AreEqual(0, changes);
            Assert.AreEqual(2, hud.WaveContent.Split('\n').Length, "developer badges do not add a wave/impact HUD row");
            Assert.LessOrEqual(power.preferredWidth, power.rectTransform.rect.width + .1f);
            Assert.LessOrEqual(power.preferredHeight, power.rectTransform.rect.height + .1f);
        }

        [Test]
        public void FlagsArePartOfTheCacheKey_EvenWhenBalancesAndPowerNeverChange()
        {
            ResourceCost balance = Gm.Wallet.Balance;
            int writes = hud.PowerWriteCount;
            SetFlags(true, false);
            Assert.AreEqual(++writes, hud.PowerWriteCount);
            StringAssert.EndsWith(" · 비행", power.text);
            SetFlags(true, true);
            Assert.AreEqual(++writes, hud.PowerWriteCount);
            StringAssert.EndsWith(" · 비행 · 무한 자원", power.text);
            SetFlags(false, true);
            Assert.AreEqual(++writes, hud.PowerWriteCount);
            StringAssert.EndsWith(" · 무한 자원", power.text);
            SetFlags(false, false);
            Assert.AreEqual(++writes, hud.PowerWriteCount);
            Assert.AreEqual("전력  생산 0 / 소비 0\n전력망 0개", power.text);
            Assert.AreEqual(balance, Gm.Wallet.Balance);
            hud.RefreshNow(); Assert.AreEqual(writes, hud.PowerWriteCount);
        }

        [Test]
        public void DisabledConfigurationAndAutomationLock_RemoveTheActualBadges()
        {
            SetFlags(true, true);
            Assert.AreEqual("비행 · 무한 자원", hud.DevToolStatusContent);
            Gm.Config.devTools.enabled = false; hud.RefreshNow();
            Assert.IsFalse(Gm.Dev.Available);
            Assert.AreEqual(string.Empty, hud.DevToolStatusContent);
            Assert.AreEqual("전력  생산 0 / 소비 0\n전력망 0개", power.text);
            Gm.Config.devTools.enabled = true; SetFlags(true, true);
            Gm.Dev.LockForAutomation(); hud.RefreshNow();
            Assert.IsFalse(Gm.Dev.Available); Assert.IsFalse(Gm.Dev.FlightEnabled); Assert.IsFalse(Gm.Dev.InfiniteResourcesEnabled);
            Assert.AreEqual(string.Empty, hud.DevToolStatusContent);
            Assert.AreEqual("전력  생산 0 / 소비 0\n전력망 0개", power.text);
        }

        [UnityTest]
        public IEnumerator FakeInputEdges_AreConsumedByTheRealGameManagerUpdate_OnceAndBeforeTheHud()
        {
            ResourceCost before = Gm.Wallet.Balance;
            Gm.enabled = true;
            input.FlightTogglePressed = true; yield return null; input.FlightTogglePressed = false;
            Assert.IsTrue(Gm.Dev.FlightEnabled); Assert.IsFalse(Gm.Dev.InfiniteResourcesEnabled);
            Assert.AreEqual("비행", hud.DevToolStatusContent);
            yield return null;
            Assert.IsTrue(Gm.Dev.FlightEnabled, "the following frame without an edge does not toggle again");
            input.InfiniteResourcesTogglePressed = true; yield return null; input.InfiniteResourcesTogglePressed = false;
            Assert.IsTrue(Gm.Dev.FlightEnabled); Assert.IsTrue(Gm.Dev.InfiniteResourcesEnabled);
            Assert.AreEqual("비행 · 무한 자원", hud.DevToolStatusContent);
            input.FlightTogglePressed = input.InfiniteResourcesTogglePressed = true;
            yield return null;
            input.FlightTogglePressed = input.InfiniteResourcesTogglePressed = false;
            Assert.IsFalse(Gm.Dev.FlightEnabled); Assert.IsFalse(Gm.Dev.InfiniteResourcesEnabled);
            Assert.AreEqual(string.Empty, hud.DevToolStatusContent);
            Assert.AreEqual(before, Gm.Wallet.Balance);
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void EverySteadyFlagState_AllocatesNothingAndDoesNotRewritePower(bool flight, bool infinite)
        {
            SetFlags(flight, infinite);
            for (int i = 0; i < 10; i++) hud.RefreshNow();
            // Finish the existing small-object preparation first. Its byte-array classes stop at 240 bytes.
            HudAllocationPlayTests.MeasureBytes(1, () => { });
            byte[][] priming = HudAllocationPlayTests.PrimeKnownArrayClass(out int primeCollections, out long primeGrowth);
            var known = new byte[200][];
            int collectionsBefore = GC.CollectionCount(0);
            long positive = HudAllocationPlayTests.MeasureBytes(1, () =>
            { for (int i = 0; i < known.Length; i++) known[i] = new byte[1024]; }, prime: false);
            int positiveCollections = GC.CollectionCount(0) - collectionsBefore;
            Metric.Log("Phase6 developer HUD positive probe " + flight + "/" + infinite + ": same-class prefill arrays=" + priming.Length
                + ", prefill growth=" + primeGrowth + "B, prefill GC=" + primeCollections + ", measured GC=" + positiveCollections + ", measured200x1024=" + positive + "B");
            Assert.GreaterOrEqual(positive, 150 * 1024L, "the same heap probe detects a known positive allocation");
            string text = power.text, status = hud.DevToolStatusContent;
            int writes = hud.PowerWriteCount;
            long bytes = HudAllocationPlayTests.MeasureMinBytes(1000, hud.RefreshNow);
            Assert.AreEqual(0, bytes);
            Assert.AreEqual(writes, hud.PowerWriteCount);
            Assert.AreSame(text, power.text); Assert.AreSame(status, hud.DevToolStatusContent);
            GC.KeepAlive(known);
            GC.KeepAlive(priming);
            Metric.Log("Phase6 developer HUD flags " + flight + "/" + infinite + ": positive=" + positive + "B, stable1000=" + bytes + "B, power rewrites0");
        }

        [UnityTest]
        public IEnumerator BothBadgesFitTheActualPowerPanel_AtStandardAndUltrawideResolutions()
        {
            SetFlags(true, true);
            foreach (Vector2Int size in new[] { new Vector2Int(1920, 1080), new Vector2Int(3440, 1440) })
            {
                target = new RenderTexture(size.x, size.y, 24, RenderTextureFormat.ARGB32);
                target.Create(); camera.targetTexture = target; hud.AttachToCamera(camera);
                yield return null; yield return null;
                hud.RefreshNow(); Canvas.ForceUpdateCanvases();
                Assert.AreEqual("전력  생산 0 / 소비 0\n전력망 0개 · 비행 · 무한 자원", power.text);
                Assert.LessOrEqual(power.preferredWidth, power.rectTransform.rect.width + .1f, size + " text width");
                Assert.LessOrEqual(power.preferredHeight, power.rectTransform.rect.height + .1f, size + " two-row height");
                var panel = (RectTransform)power.transform.parent;
                var corners = new Vector3[4]; power.rectTransform.GetWorldCorners(corners);
                foreach (Vector3 corner in corners)
                {
                    Vector3 local = panel.InverseTransformPoint(corner);
                    Assert.That(local.x, Is.InRange(panel.rect.xMin - .1f, panel.rect.xMax + .1f));
                    Assert.That(local.y, Is.InRange(panel.rect.yMin - .1f, panel.rect.yMax + .1f));
                }
                camera.targetTexture = null; target.Release(); Object.DestroyImmediate(target); target = null;
            }
        }
    }
}
