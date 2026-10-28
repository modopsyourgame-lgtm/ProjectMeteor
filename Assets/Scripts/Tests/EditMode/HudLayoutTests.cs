using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 전역 HUD 배치 (2차 10단계, 순수 계산): 해상도 1280x720 · 1920x1080 · 2560x1440 · 4:3 1024x768 에서 CanvasScaler 기준 캔버스 크기를 구하고,
    /// 모든 패널 사각형이 화면 안에 있고 서로 겹치지 않는지 단정한다. 가장 큰 상태(보호막 줄 최대, 조준 패널 큰 것, 건설 메뉴 열림, 안내/알림, 우주선 계기 패널)를 가정한다.
    /// 실제 화면에 놓인 사각형이 이 계산과 같은지는 PlayMode <c>HudLayoutPlayTests</c> 가 본다.
    /// </summary>
    public class HudLayoutTests
    {
        static readonly Vector2Int[] Resolutions =
        {
            new Vector2Int(1280, 720), new Vector2Int(1920, 1080), new Vector2Int(2560, 1440), new Vector2Int(1024, 768),
        };

        [Test]
        public void TheCanvasSize_FollowsTheCanvasScalerRule()
        {
            // 16:9 는 해상도와 무관하게 참조 해상도 1920x1080 과 같은 캔버스다
            foreach (Vector2Int r in new[] { new Vector2Int(1280, 720), new Vector2Int(1920, 1080), new Vector2Int(2560, 1440), new Vector2Int(3840, 2160) })
            {
                Vector2 canvas = HudLayout.CanvasSize(r.x, r.y);
                Assert.AreEqual(1920f, canvas.x, 0.01f, r.x + "x" + r.y);
                Assert.AreEqual(1080f, canvas.y, 0.01f, r.x + "x" + r.y);
            }
            // 4:3 1024x768: scale = 2^(0.5 log2(1024/1920) + 0.5 log2(768/1080)) -> 독립 계산(double)과 비교
            double scale = Math.Pow(2.0, 0.5 * Math.Log(1024.0 / 1920.0, 2.0) + 0.5 * Math.Log(768.0 / 1080.0, 2.0));
            Vector2 c43 = HudLayout.CanvasSize(1024f, 768f);
            Assert.AreEqual(1024.0 / scale, c43.x, 0.05);
            Assert.AreEqual(768.0 / scale, c43.y, 0.05);
            Assert.Greater(c43.y, 1080f, "4:3 은 세로가 참조보다 길다");
            Assert.Less(c43.x, 1920f, "4:3 은 가로가 참조보다 좁다");
            Metric.Log($"캔버스 크기(참조 1920x1080, 가로/세로 반반): 1280x720 -> {HudLayout.CanvasSize(1280f, 720f)} / 1920x1080 -> {HudLayout.CanvasSize(1920f, 1080f)} / 2560x1440 -> {HudLayout.CanvasSize(2560f, 1440f)} / 1024x768 -> ({c43.x:F2}, {c43.y:F2})");
        }

        [Test]
        public void TheUiBox_ConvertsAnchorPivotAndOffsetToACanvasRect()
        {
            var canvas = new Vector2(1920f, 1080f);
            // 좌상단 (앵커 (0,1), 피벗 (0,1), 위치 (24,-24)) -> 왼쪽 24, 위 24
            Rect tl = HudLayout.TopLeft.ToRect(canvas);
            Assert.AreEqual(24f, tl.xMin, 1e-4f);
            Assert.AreEqual(24f, tl.yMin, 1e-4f);
            Assert.AreEqual(460f, tl.width, 1e-4f);
            Assert.AreEqual(124f, tl.height, 1e-4f);
            // 우상단 -> 오른쪽 끝이 캔버스 폭 - 24
            Rect tr = HudLayout.TopRight.ToRect(canvas);
            Assert.AreEqual(1920f - 24f, tr.xMax, 1e-4f);
            Assert.AreEqual(24f, tr.yMin, 1e-4f);
            // 좌하단 -> 아래 끝이 캔버스 높이 - 24
            Rect bl = HudLayout.BottomLeft.ToRect(canvas);
            Assert.AreEqual(24f, bl.xMin, 1e-4f);
            Assert.AreEqual(1080f - 24f, bl.yMax, 1e-4f);
            // 가운데 십자선 32x32
            Rect cross = HudLayout.Crosshair.ToRect(canvas);
            Assert.AreEqual(960f, cross.center.x, 1e-4f);
            Assert.AreEqual(540f, cross.center.y, 1e-4f);
            // 건설 메뉴: 좌측 중앙, 세로 506
            Rect menu = HudLayout.BuildMenu.ToRect(canvas);
            Assert.AreEqual(24f, menu.xMin, 1e-4f);
            Assert.AreEqual(540f, menu.center.y, 1e-4f);
            Assert.AreEqual(506f, menu.height, 1e-4f);
            // 조준 패널: 십자선 오른쪽 46px, 세로 가운데
            Rect target = HudLayout.Target(HudLayout.TargetSizeLarge).ToRect(canvas);
            Assert.AreEqual(960f + 46f, target.xMin, 1e-4f);
            Assert.AreEqual(540f, target.center.y, 1e-4f);
            // 안내 줄: 하단 중앙, 아래에서 150 위 (세로 40)
            Rect prompt = HudLayout.Prompt.ToRect(canvas);
            Assert.AreEqual(1080f - 150f, prompt.yMax, 1e-4f);
            Assert.AreEqual(960f, prompt.center.x, 1e-4f);
            // 상태 패널: 웨이브 패널(24 + 92) 아래 8px, 오른쪽 24px
            var hud = new HudConfig();
            Rect status = HudLayout.Status(hud, 9).ToRect(canvas);
            Assert.AreEqual(24f + 92f + 8f, status.yMin, 1e-4f, "웨이브 패널 바로 아래");
            Assert.AreEqual(1920f - 24f, status.xMax, 1e-4f);
            Assert.AreEqual(hud.statusPanelMaxWidth, status.width, 1e-4f, "겹침 검사용 사각형은 가장 넓은 경우(최대 가로)");
            Assert.AreEqual(2f * hud.statusPadding + 9f * hud.statusRowHeight, status.height, 1e-4f);
            Rect narrow = HudLayout.Status(hud, 3, hud.statusPanelWidth).ToRect(canvas);
            Assert.AreEqual(1920f - 24f, narrow.xMax, 1e-4f, "가로가 달라도 오른쪽 끝은 그대로 (왼쪽으로 자란다)");
            Assert.AreEqual(hud.statusPanelWidth, narrow.width, 1e-4f);
        }

        [Test]
        public void TheStatusPanelWidth_FollowsTheWidestLine_BetweenTheMinimumAndTheMaximum()
        {
            var hud = new HudConfig();
            Assert.AreEqual(580f, hud.statusPanelWidth);
            Assert.AreEqual(800f, hud.statusPanelMaxWidth);
            Assert.AreEqual(580f, HudLayout.StatusWidth(hud, 0f), "글자가 없으면 최소 가로");
            Assert.AreEqual(580f, HudLayout.StatusWidth(hud, 148.5f), "위치 줄만 있는 정도면 최소 가로");
            Assert.AreEqual(580f, HudLayout.StatusWidth(hud, 517.5f), "낙하 구역 줄(약 520px) + 여백 36 = 554 는 최소 가로 580 안");
            Assert.AreEqual(Mathf.Ceil(560f + 32f + 4f), HudLayout.StatusWidth(hud, 560f), "최소를 넘으면 글자 너비 + 좌우 여백 32 + 오차 여유 4 를 올림");
            Assert.AreEqual(786f, HudLayout.StatusWidth(hud, 750f), "보호막 요약이 다 들어간 가장 긴 줄(약 750px) -> 786");
            Assert.AreEqual(800f, HudLayout.StatusWidth(hud, 790f), "최대 가로에서 멈춘다");
            Assert.AreEqual(800f, HudLayout.StatusWidth(hud, 5000f));
            hud.statusPanelMaxWidth = 100f;   // 최대가 최소보다 작게 설정돼도 최소 아래로 내려가지 않는다
            Assert.AreEqual(580f, HudLayout.StatusWidth(hud, 700f));
            Metric.Log($"상태 패널 가로(순수 계산): 글자 0 -> {HudLayout.StatusWidth(new HudConfig(), 0f)}, 낙하 구역 줄 517.5 -> {HudLayout.StatusWidth(new HudConfig(), 517.5f)}, 보호막 요약 750 -> {HudLayout.StatusWidth(new HudConfig(), 750f)}, 5000 -> {HudLayout.StatusWidth(new HudConfig(), 5000f)} (최소 580 ~ 최대 800)");
        }

        [Test]
        public void TheStatusPanel_GrowsDownwardFromTheWavePanel()
        {
            var canvas = new Vector2(1920f, 1080f);
            var hud = new HudConfig();
            float previousBottom = 0f;
            for (int rows = HudLayout.StatusFixedRows; rows <= HudLayout.StatusMaxRows(hud); rows++)
            {
                Rect r = HudLayout.Status(hud, rows).ToRect(canvas);
                Assert.AreEqual(124f, r.yMin, 1e-4f, "줄이 늘어도 위쪽 끝은 그대로");
                Assert.Greater(r.yMax, previousBottom, "줄이 늘면 아래로 자란다");
                previousBottom = r.yMax;
            }
        }

        [Test]
        public void EveryPanel_IsInsideTheScreen_AndNoTwoPanelsOverlap_AtTheFourResolutions()
        {
            var hud = new HudConfig();
            var report = new StringBuilder();
            foreach (Vector2Int res in Resolutions)
            {
                Vector2 canvas = HudLayout.CanvasSize(res.x, res.y);

                // 가장 큰 상태: 보호막 줄 최대 + 조준 패널 큰 것 + 건설 메뉴 + 안내 + 알림 + 우주선 계기 패널(최대 줄 · 최대 가로).
                // 조종 중에는 십자선 · 조준 정보 · 건설 메뉴가 숨지만 (3차 2단계), 전부 한꺼번에 켠 채로도 겹치지 않게 잡았다 - 그래서 무엇이 숨든 안전하다.
                List<NamedRect> panels = HudLayout.Panels(canvas, hud);
                AssertInsideAndDisjoint(panels, canvas, res + " 최대 상태");
                Assert.AreEqual(11, panels.Count, "상단 3 + 상태 + 좌하단 + 안내 + 알림 + 십자선 + 조준 + 건설 메뉴 + 우주선 계기");
                Assert.IsTrue(panels.Exists(p => p.Name == "ShipPanel"), "우주선 계기 패널이 목록에 있다");

                report.Append(res.x).Append('x').Append(res.y).Append(" 캔버스 ").Append(canvas.x.ToString("F1")).Append('x').Append(canvas.y.ToString("F1")).Append(" 패널 ")
                    .Append(panels.Count).Append("개 겹침 0; ");
            }
            Metric.Log("HUD 배치(순수 계산): " + report);
        }

        [Test]
        public void ThePanelRects_AtThe1080pCanvas_AreAsDesigned()
        {
            // 사람이 보는 배치 표 (캔버스 1920x1080): 이 숫자가 DevNotes 3장의 HUD 배치 표다
            var canvas = new Vector2(1920f, 1080f);
            var hud = new HudConfig();
            var sb = new StringBuilder();
            foreach (NamedRect p in HudLayout.Panels(canvas, hud))
            {
                sb.Append(p.Name).Append(" x ").Append(p.Rect.xMin.ToString("F0")).Append("~").Append(p.Rect.xMax.ToString("F0"))
                  .Append(" y ").Append(p.Rect.yMin.ToString("F0")).Append("~").Append(p.Rect.yMax.ToString("F0")).Append(" / ");
            }
            Metric.Log("HUD 패널 배치 표(1920x1080 캔버스, 최대 상태): " + sb);

            Rect status = HudLayout.Status(hud, HudLayout.StatusMaxRows(hud)).ToRect(canvas);
            Rect target = HudLayout.Target(HudLayout.TargetSizeLarge).ToRect(canvas);
            Assert.Less(status.yMax, target.yMin, "상태 패널(최대 줄) 아래 끝이 조준 패널 위 끝보다 위에 있다 (1080p: " + status.yMax + " < " + target.yMin + ")");
        }

        // ── 보호막 목록 줄 수의 허용 범위 (2차 10단계 수정 라운드 11) ──────────

        [Test]
        public void EveryAllowedShieldListLength_KeepsEveryPanelInsideAndDisjoint_AtTheFourResolutions()
        {
            // shieldListMaxLines 의 허용 범위(0 ~ HudConfig.ShieldListLimit)의 모든 값에서, 가장 큰 상태(상태 패널 최대 줄 + 큰 조준 패널 + 건설 메뉴 + 안내 + 알림)가 겹치지 않는다.
            // (기본값 4 에서만 보던 이전 테스트로는 에셋에서 줄 수를 늘려도 못 잡았다.)
            var report = new StringBuilder();
            foreach (Vector2Int res in Resolutions)
            {
                Vector2 canvas = HudLayout.CanvasSize(res.x, res.y);
                for (int lines = 0; lines <= HudConfig.ShieldListLimit; lines++)
                {
                    var hud = new HudConfig { shieldListMaxLines = lines };
                    Assert.AreEqual(HudLayout.StatusFixedRows + 1 + lines + 1, HudLayout.StatusMaxRows(hud));
                    AssertInsideAndDisjoint(HudLayout.Panels(canvas, hud), canvas, res + " 목록 " + lines + "줄");
                }
                var worst = new HudConfig { shieldListMaxLines = HudConfig.ShieldListLimit };
                Rect status = HudLayout.Status(worst, HudLayout.StatusMaxRows(worst)).ToRect(canvas);
                Rect target = HudLayout.Target(HudLayout.TargetSizeLarge).ToRect(canvas);
                report.Append(res.x).Append('x').Append(res.y).Append(": 상태 패널 y ").Append(status.yMin.ToString("F0")).Append('~').Append(status.yMax.ToString("F0"))
                      .Append(" / 조준 패널 위 끝 ").Append(target.yMin.ToString("F1")).Append(" (여유 ").Append((target.yMin - status.yMax).ToString("F1")).Append("); ");
            }
            Metric.Log("보호막 목록 줄 수 0~" + HudConfig.ShieldListLimit + " 전부 4개 해상도 겹침 0 (목록 " + HudConfig.ShieldListLimit + "줄 최악): " + report);
        }

        [Test]
        public void TheShieldListLimit_IsTheLargestLengthThatStillFitsAboveTheAimedPanel_At1080p()
        {
            // 한계 5 는 임의 값이 아니다: 1920x1080 캔버스에서 5줄은 조준 패널(위 끝 460) 위에 들어가고 6줄부터는 같은 x 구간에서 겹친다.
            var canvas = new Vector2(1920f, 1080f);
            Rect target = HudLayout.Target(HudLayout.TargetSizeLarge).ToRect(canvas);
            var hud = new HudConfig();
            int fits = -1, overlaps = -1;
            for (int lines = 0; lines <= 12; lines++)
            {
                int rows = HudLayout.StatusFixedRows + 1 + lines + 1;
                bool overlap = HudLayout.Overlaps(HudLayout.Status(hud, rows).ToRect(canvas), target);
                if (!overlap) fits = lines;
                else if (overlaps < 0) overlaps = lines;
            }
            Assert.AreEqual(HudConfig.ShieldListLimit, fits, "겹치지 않는 가장 큰 목록 줄 수 = 허용 한계");
            Assert.AreEqual(HudConfig.ShieldListLimit + 1, overlaps, "한계보다 한 줄 더 늘리면 처음으로 겹친다");
            Metric.Log($"보호막 목록 줄 수 한계: 1080p 캔버스에서 겹치지 않는 가장 큰 값 {fits}, 처음 겹치는 값 {overlaps} (상태 패널 {fits + 5}줄 아래 끝 {HudLayout.Status(hud, fits + 5).ToRect(canvas).yMax} < 조준 패널 위 끝 {target.yMin} < {overlaps + 5}줄 아래 끝 {HudLayout.Status(hud, overlaps + 5).ToRect(canvas).yMax})");
        }

        [Test]
        public void AShieldListLengthBeyondTheLimit_IsTreatedAsTheLimit_SoTheLayoutGuaranteeHolds()
        {
            // 에셋을 손으로 고쳐 허용 범위를 넘겨도(12) 실제로 쓰는 줄 수는 한계로 잘려 패널이 조준 패널과 겹치지 않는다.
            var hud = new HudConfig { shieldListMaxLines = 12 };
            Assert.AreEqual(HudConfig.ShieldListLimit, hud.ShieldListLines);
            Assert.AreEqual(HudLayout.StatusFixedRows + 1 + HudConfig.ShieldListLimit + 1, HudLayout.StatusMaxRows(hud));
            hud.shieldListMaxLines = -3;
            Assert.AreEqual(0, hud.ShieldListLines, "음수는 0");
            Assert.AreEqual(HudLayout.StatusFixedRows + 2, HudLayout.StatusMaxRows(hud));
            hud.shieldListMaxLines = 12;
            foreach (Vector2Int res in Resolutions)
            {
                Vector2 canvas = HudLayout.CanvasSize(res.x, res.y);
                AssertInsideAndDisjoint(HudLayout.Panels(canvas, hud), canvas, res + " 목록 12줄(한계로 잘림)");
            }
        }

        [Test]
        public void TheLayoutValues_AreReadFromTheConfig_NotFromCodeConstants()
        {
            // 2차 10단계 수정 라운드 11: 상태 패널 여백 · 간격 · 최소 가로는 GameConfig.hud 의 값이다 - 설정을 바꾸면 배치가 따라 바뀐다.
            var canvas = new Vector2(1920f, 1080f);
            var hud = new HudConfig();
            Rect baseStatus = HudLayout.Status(hud, 5).ToRect(canvas);

            hud.statusGap = 20f;
            Assert.AreEqual(baseStatus.yMin + 12f, HudLayout.Status(hud, 5).ToRect(canvas).yMin, 1e-4f, "웨이브 패널과의 간격 8 -> 20");
            hud.statusGap = new HudConfig().statusGap;

            hud.statusPadding = 20f;
            Assert.AreEqual(baseStatus.height + 24f, HudLayout.Status(hud, 5).ToRect(canvas).height, 1e-4f, "위아래 여백 8 -> 20: 높이가 24 늘어난다");
            hud.statusPadding = new HudConfig().statusPadding;

            hud.statusSidePadding = 60f;
            hud.statusWidthSlack = 0f;
            Assert.AreEqual(Mathf.Ceil(600f + 60f), HudLayout.StatusWidth(hud, 600f), "좌우 여백 60 + 오차 여유 0");
            hud.statusSidePadding = new HudConfig().statusSidePadding;
            Assert.AreEqual(Mathf.Ceil(600f + 32f), HudLayout.StatusWidth(hud, 600f), "오차 여유 0 이면 글자 너비 + 여백 32");
            hud.statusWidthSlack = new HudConfig().statusWidthSlack;
        }

        // ── 우주선 계기 패널 (3차 2단계) ─────────────────────────

        [Test]
        public void TheShipPanel_SitsAtTheBottomRight_AboveTheToastLine_WithAFixedTopEdge()
        {
            var canvas = new Vector2(1920f, 1080f);
            var hud = new HudConfig();
            Rect toast = HudLayout.Toast.ToRect(canvas);

            Rect full = HudLayout.ShipPanel(hud, HudLayout.ShipPanelRows).ToRect(canvas);
            Assert.AreEqual(1920f - 24f, full.xMax, 1e-4f, "오른쪽 끝은 다른 패널처럼 캔버스 오른쪽에서 24");
            Assert.AreEqual(HudLayout.ShipPanelMaxWidth, full.width, 1e-4f, "겹침 검사용 사각형은 가장 넓은 경우(최대 가로)");
            Assert.AreEqual(2f * hud.statusPadding + 5f * hud.statusRowHeight, full.height, 1e-4f, "높이 = 위아래 여백 8 x 2 + 5줄 x 30 = 166");
            Assert.AreEqual(166f, full.height, 1e-4f);
            Assert.AreEqual(toast.yMin - HudLayout.ShipPanelGap, full.yMax, 1e-4f, "아래 끝은 알림 줄 위 16px");
            Assert.AreEqual(654f, full.yMin, 1e-4f, "1080p: y 654~820");
            Assert.AreEqual(820f, full.yMax, 1e-4f);

            // 하차 줄이 없는 4줄 (최소 가로): 위쪽 끝은 그대로고 아래 끝만 올라간다
            Rect flying = HudLayout.ShipPanel(hud, HudLayout.ShipPanelFixedRows, HudLayout.ShipPanelWidth).ToRect(canvas);
            Assert.AreEqual(full.yMin, flying.yMin, 1e-4f, "줄 수가 달라도 위쪽 끝은 고정");
            Assert.AreEqual(full.height - hud.statusRowHeight, flying.height, 1e-4f, "한 줄 적다");
            Assert.AreEqual(full.xMax, flying.xMax, 1e-4f, "가로가 달라도 오른쪽 끝은 그대로 (왼쪽으로 자란다)");
            Assert.AreEqual(440f, flying.width, 1e-4f);
            Assert.AreEqual(5, HudLayout.ShipPanelRows);
            Assert.AreEqual(4, HudLayout.ShipPanelFixedRows);
            Metric.Log($"우주선 계기 패널(1080p 캔버스): 5줄 최대 가로 x {full.xMin:F0}~{full.xMax:F0} y {full.yMin:F0}~{full.yMax:F0} / 4줄 최소 가로 x {flying.xMin:F0}~{flying.xMax:F0} y {flying.yMin:F0}~{flying.yMax:F0} (알림 줄 y {toast.yMin:F0}~{toast.yMax:F0} 위 {HudLayout.ShipPanelGap}px)");
        }

        [Test]
        public void TheShipPanelWidth_FollowsTheWidestLine_BetweenTheMinimumAndTheMaximum()
        {
            var hud = new HudConfig();
            Assert.AreEqual(440f, HudLayout.ShipPanelWidth);
            Assert.AreEqual(560f, HudLayout.ShipPanelMaxWidth);
            Assert.AreEqual(440f, HudLayout.ShipPanelWidthFor(hud, 0f), "글자가 없으면 최소 가로");
            Assert.AreEqual(440f, HudLayout.ShipPanelWidthFor(hud, 300f));
            Assert.AreEqual(440f, HudLayout.ShipPanelWidthFor(hud, 390f), "감속 보조 줄(약 390px) + 여백 36 = 426 은 최소 가로 안");
            Assert.AreEqual(440f, HudLayout.ShipPanelWidthFor(hud, 404f), "404 + 좌우 여백 32 + 오차 여유 4 = 440 (딱 맞음)");
            Assert.AreEqual(441f, HudLayout.ShipPanelWidthFor(hud, 404.2f), "최소를 넘으면 글자 너비 + 여백 + 오차 여유를 올림");
            Assert.AreEqual(Mathf.Ceil(450f + 32f + 4f), HudLayout.ShipPanelWidthFor(hud, 450f));
            Assert.AreEqual(560f, HudLayout.ShipPanelWidthFor(hud, 540f), "최대 가로에서 멈춘다 (540 + 36 = 576 -> 560)");
            Assert.AreEqual(560f, HudLayout.ShipPanelWidthFor(hud, 5000f));
        }

        [Test]
        public void TheShipPanel_KeepsClearOfThePromptAndToastLines_AtEveryWidthRowCountAndResolution()
        {
            var hud = new HudConfig();
            var report = new StringBuilder();
            foreach (Vector2Int res in Resolutions)
            {
                Vector2 canvas = HudLayout.CanvasSize(res.x, res.y);
                Rect toast = HudLayout.Toast.ToRect(canvas);
                Rect prompt = HudLayout.Prompt.ToRect(canvas);
                float worstGap = float.MaxValue;
                foreach (float width in new[] { HudLayout.ShipPanelWidth, HudLayout.ShipPanelMaxWidth })
                {
                    foreach (int rows in new[] { HudLayout.ShipPanelFixedRows, HudLayout.ShipPanelRows })
                    {
                        Rect ship = HudLayout.ShipPanel(hud, rows, width).ToRect(canvas);
                        string label = res + " 계기 패널 " + rows + "줄 가로 " + width + " " + ship;
                        Assert.IsTrue(HudLayout.Inside(ship, canvas), label + " 이(가) 캔버스 " + canvas + " 밖으로 나갔다");
                        Assert.LessOrEqual(ship.yMax, toast.yMin - HudLayout.ShipPanelGap + 1e-3f, label + ": 아래 끝은 알림 줄 위로 간격 " + HudLayout.ShipPanelGap + " 이상 떨어진다");
                        Assert.IsFalse(HudLayout.Overlaps(ship, toast), label + " 와(과) 알림 줄이 겹친다");
                        Assert.IsFalse(HudLayout.Overlaps(ship, prompt), label + " 와(과) 안내 줄이 겹친다");
                        worstGap = Mathf.Min(worstGap, toast.yMin - ship.yMax);
                    }
                }

                // 올린 이유: 우하단 모서리(아래 여백 24)에 붙이면 좁은 화면에서 가로 900 의 안내 · 알림 줄(가운데)과 겹친다 (정보로만 남긴다)
                Rect corner = new UiBox(1f, 0f, 1f, 0f, -HudLayout.ShipPanelMargin, 24f, HudLayout.ShipPanelWidth, HudLayout.ShipPanelHeight(hud, HudLayout.ShipPanelRows)).ToRect(canvas);
                bool cornerOverlaps = HudLayout.Overlaps(corner, prompt) || HudLayout.Overlaps(corner, toast);
                report.Append(res.x).Append('x').Append(res.y).Append(": 알림 줄과 최소 간격 ").Append(worstGap.ToString("F0")).Append("px (모서리에 붙이면 안내/알림 줄과 ")
                      .Append(cornerOverlaps ? "겹침" : "안 겹침").Append("); ");
            }
            Metric.Log("우주선 계기 패널과 안내/알림 줄: " + report);
        }

        [Test]
        public void TheShipPanel_UsesTheStatusPanelRowSettings()
        {
            // 줄 높이 · 위아래 여백은 상태 패널과 같은 hud.status* 설정이다 (코드 상수가 아니다) - 설정을 바꾸면 세로가 따라 바뀐다
            var canvas = new Vector2(1920f, 1080f);
            var hud = new HudConfig();
            Assert.AreEqual(166f, HudLayout.ShipPanelHeight(hud, 5), 1e-4f);
            Assert.AreEqual(136f, HudLayout.ShipPanelHeight(hud, 4), 1e-4f);
            Assert.AreEqual(HudLayout.StatusHeight(hud, 5), HudLayout.ShipPanelHeight(hud, 5), 1e-4f, "같은 식");

            hud.statusRowHeight = 40f;
            hud.statusPadding = 12f;
            Assert.AreEqual(2f * 12f + 5f * 40f, HudLayout.ShipPanelHeight(hud, 5), 1e-4f);
            Rect tall = HudLayout.ShipPanel(hud, 5).ToRect(canvas);
            Assert.AreEqual(224f, tall.height, 1e-4f);
            Assert.AreEqual(HudLayout.Toast.ToRect(canvas).yMin - HudLayout.ShipPanelGap, tall.yMax, 1e-4f, "줄이 커져도 아래 끝은 알림 줄 위 간격 그대로 (위쪽으로 자란다)");
            hud.statusSidePadding = 60f;
            hud.statusWidthSlack = 0f;
            Assert.AreEqual(Mathf.Ceil(400f + 60f), HudLayout.ShipPanelWidthFor(hud, 400f), "좌우 여백 60 + 오차 여유 0: 460");
        }

        // ── 도우미 ──────────────────────────────────────────────

        static void AssertInsideAndDisjoint(List<NamedRect> panels, Vector2 canvas, string label)
        {
            foreach (NamedRect p in panels)
            {
                Assert.IsTrue(HudLayout.Inside(p.Rect, canvas), label + ": " + p.Name + " " + p.Rect + " 이(가) 캔버스 " + canvas + " 밖으로 나갔다");
            }
            for (int i = 0; i < panels.Count; i++)
            {
                for (int j = i + 1; j < panels.Count; j++)
                {
                    Assert.IsFalse(HudLayout.Overlaps(panels[i].Rect, panels[j].Rect), label + ": " + panels[i].Name + " " + panels[i].Rect + " 와(과) " + panels[j].Name + " " + panels[j].Rect + " 이(가) 겹친다");
                }
            }
        }
    }
}
