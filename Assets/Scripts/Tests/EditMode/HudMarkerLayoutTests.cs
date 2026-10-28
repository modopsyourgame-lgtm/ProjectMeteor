using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public class HudMarkerLayoutTests
    {
        readonly HudMarkerLayout layout = new HudMarkerLayout();
        static readonly Rect LabelBounds = new Rect(-9f, -14f, 260f, 28f);

        [Test]
        public void AnUnobstructedMarkerStaysAtItsProjection()
        {
            var source = new Vector2(600f, 600f);
            Assert.AreEqual(source, layout.Place(source, LabelBounds, new Vector2(1920f, 1080f), new Rect[0], 8f));
        }

        [Test]
        public void TheWholeLabelAvoidsPanelsEvenIfTheDiamondIsAlreadyOutside()
        {
            var panels = new[] { new Rect(800f, 100f, 400f, 300f) };
            var source = new Vector2(650f, 250f);
            Vector2 result = layout.Place(source, LabelBounds, new Vector2(1920f, 1080f), panels, 8f);
            Assert.AreEqual(541f, result.x, 0.001f, "라벨 오른쪽 끝 792 = 패널 왼쪽 800 - 여백 8");
            Assert.AreEqual(source.y, result.y, 0.001f, "가장 가까운 빈자리");
            Assert.IsTrue(HudMarkerLayout.ClearOfPanels(HudMarkerLayout.BoundsAt(result, LabelBounds), panels, 8f));
        }

        [TestCase(1280, 720)]
        [TestCase(1024, 768)]
        [TestCase(2560, 1080)]
        [TestCase(3440, 1440)]
        public void MarkersAvoidAllPanelsAndScreenEdgesEvenWhenTheShieldSummaryIsLargest(int width, int height)
        {
            Vector2 canvas = HudLayout.CanvasSize(width, height);
            var hud = new HudConfig { shieldListMaxLines = HudConfig.ShieldListLimit };
            var obstacles = new List<Rect>();
            foreach (NamedRect panel in HudLayout.Panels(canvas, hud)) obstacles.Add(panel.Rect);
            var sources = new List<Vector2> { Vector2.zero, canvas, new Vector2(canvas.x, 0f), new Vector2(0f, canvas.y) };
            foreach (Rect panel in obstacles) sources.Add(panel.center);
            foreach (Vector2 source in sources)
            {
                Vector2 result = layout.Place(source, LabelBounds, canvas, obstacles, hud.markerAvoidancePadding);
                Rect bounds = HudMarkerLayout.BoundsAt(result, LabelBounds);
                Assert.IsTrue(HudLayout.Inside(bounds, canvas), "전체 라벨이 화면 안: " + source);
                Assert.IsTrue(HudMarkerLayout.ClearOfPanels(bounds, obstacles, hud.markerAvoidancePadding), "패널 밖: " + source);
            }
        }

        [Test]
        public void WideningTheShieldPanelMovesTheMarkerAndShrinkingRestoresTheProjection()
        {
            Vector2 canvas = new Vector2(2560f, 1080f), source = new Vector2(1550f, 200f);
            var panels = new[] { new Rect(1956f, 124f, 580f, 316f) };
            Assert.AreEqual(source, layout.Place(source, LabelBounds, canvas, panels, 8f));
            panels[0] = new Rect(1736f, 124f, 800f, 316f);
            Vector2 moved = layout.Place(source, LabelBounds, canvas, panels, 8f);
            Assert.AreNotEqual(source, moved);
            Assert.IsTrue(HudMarkerLayout.ClearOfPanels(HudMarkerLayout.BoundsAt(moved, LabelBounds), panels, 8f));
            panels[0] = new Rect(1956f, 124f, 580f, 316f);
            Assert.AreEqual(source, layout.Place(source, LabelBounds, canvas, panels, 8f));
        }
    }
}
