using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 전역 HUD 배치 (2차 10단계, 순수 계산): 해상도 1280x720 · 1920x1080 · 2560x1440 · 4:3 1024x768 · 21:9 2560x1080/3440x1440 에서 CanvasScaler 기준 캔버스 크기를 구하고,
    /// 모든 패널 사각형이 화면 안에 있고 서로 겹치지 않는지 단정한다. 가장 큰 상태(보호막 줄 최대, 조준 패널 큰 것, 건설 메뉴 열림, 안내/알림, 우주선 계기 패널)를 가정한다.
    /// 실제 화면에 놓인 사각형이 이 계산과 같은지는 PlayMode <c>HudLayoutPlayTests</c> 가 본다.
    /// </summary>
    public class HudLayoutTests
    {
        static readonly Vector2Int[] Resolutions =
        {
            new Vector2Int(1280, 720), new Vector2Int(1920, 1080), new Vector2Int(2560, 1440), new Vector2Int(1024, 768),
            new Vector2Int(2560, 1080), new Vector2Int(3440, 1440),
        };

        [Test]
        public void ThreeCompassRows_ExpandTheActualHeight_WithoutRewritingSavedHeight_AndRetainTheHealthValueAndBarSpace()
        {
            var map=new MapConfig(); var canvas=new Vector2(1920,1080);
            Assert.AreEqual(20,map.compassHeight,"saved pre-existing height remains compatible");
            Assert.AreEqual(20,map.mapLabelHeight,"map pins do not inherit the entire compass height");
            Assert.AreEqual(20,map.compassTickRowHeight); Assert.AreEqual(12,map.compassIconRowHeight);
            Assert.AreEqual(16,map.compassDistanceRowHeight); Assert.AreEqual(2,map.compassRowGap);
            foreach(float stored in new[] {0f,20f})
            {
                map.compassHeight=stored; Rect compass=HudLayout.Compass(map).ToRect(canvas);
                Assert.AreEqual(stored,map.compassHeight); Assert.AreEqual(52,compass.height,1e-4f);
                Assert.AreEqual(12,compass.yMin,1e-4f); Assert.AreEqual(64,compass.yMax,1e-4f);
                Rect health=HudLayout.PlanetHealth(map).ToRect(canvas);
                Assert.AreEqual(72,health.yMin,1e-4f); Assert.AreEqual(38,health.height,1e-4f);
                Assert.AreEqual(110,health.yMax,1e-4f);
                Assert.AreEqual(30,map.planetHealthTextHeight); Assert.AreEqual(20,map.planetHealthBarHeight);
                Assert.Less(health.yMax,HudLayout.Status(new HudConfig(),HudLayout.StatusFixedRows).ToRect(canvas).yMin);
            }
            map.compassHeight=120;
            Assert.AreEqual(120,HudLayout.Compass(map).ToRect(canvas).height,1e-4f);
            Assert.AreEqual(120,map.compassHeight,"large custom settings are preserved rather than silently clamped");
            Assert.IsTrue(HudLayout.Overlaps(HudLayout.PlanetHealth(map).ToRect(canvas),
                HudLayout.Status(new HudConfig(),HudLayout.StatusMaxRows(new HudConfig())).ToRect(canvas)),
                "the existing finite screen cannot promise disjoint panels for an arbitrarily tall custom compass");
        }

        [Test]
        public void TheHotbarAndOpenInventory_KeepAllRetainedPanelsSeparate_AtEverySupportedResolution()
        {
            var cfg = new HudConfig { shieldListMaxLines = 5 };
            foreach (Vector2Int resolution in Resolutions)
            {
                Vector2 canvas = HudLayout.CanvasSize(resolution.x, resolution.y);
                var shown = new List<NamedRect>();
                foreach (NamedRect panel in HudLayout.Panels(canvas, cfg))
                {
                    if (panel.Name == "Target" || panel.Name == "Crosshair" || panel.Name == "BuildMenu" || panel.Name == "Prompt" || panel.Name == "ShipPanel") continue;
                    shown.Add(panel.Name == "Toast" ? new NamedRect("Toast", HudLayout.InventoryToast.ToRect(canvas)) : panel);
                }
                shown.Add(new NamedRect("Inventory", HudLayout.Inventory.ToRect(canvas)));
                foreach (NamedRect panel in shown) Assert.IsTrue(HudLayout.Inside(panel.Rect, canvas), resolution + " " + panel.Name);
                for (int i = 0; i < shown.Count; i++) for (int j = i + 1; j < shown.Count; j++)
                    Assert.IsFalse(HudLayout.Overlaps(shown[i].Rect, shown[j].Rect), resolution + " " + shown[i].Name + "/" + shown[j].Name);
            }
        }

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
            foreach (Vector2Int r in UltraWideResolutions)
            {
                Vector2 wide = HudLayout.CanvasSize(r.x, r.y);
                Assert.AreEqual(1080f, wide.y, 0.01f, "21:9 는 세로 기준 배율");
                Assert.AreEqual(r.x * 1080f / r.y, wide.x, 0.01f);
                Assert.AreEqual(1f, HudLayout.MatchForScreen(r.x, r.y));
            }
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
            Rect vitals = HudLayout.Vitals.ToRect(canvas);
            Assert.AreEqual(new Vector2(330, 96), vitals.size);
            Assert.AreEqual(24f, vitals.xMin, 1e-4f);
            Assert.AreEqual(1080f - 84f, vitals.yMax, 1e-4f);
            Assert.Greater(bl.yMin, vitals.yMax, "카메라 패널과 체력 사이 8px");
            // 가운데 십자선 32x32
            Rect cross = HudLayout.Crosshair.ToRect(canvas);
            Assert.AreEqual(960f, cross.center.x, 1e-4f);
            Assert.AreEqual(540f, cross.center.y, 1e-4f);
            // 건설 메뉴: 좌측 중앙, 세로 698 (5차 2단계: 도구 17개 = 154 + 32 x 17)
            Rect menu = HudLayout.BuildMenu.ToRect(canvas);
            Assert.AreEqual(24f, menu.xMin, 1e-4f);
            Assert.AreEqual(540f, menu.center.y, 1e-4f);
            Assert.AreEqual(698f, menu.height, 1e-4f);
            Assert.AreEqual(480f, menu.width, 1e-4f);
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
        public void EveryPanel_IsInsideTheScreen_AndNoTwoPanelsOverlap_AtTheSixResolutions()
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
                Assert.AreEqual(14, panels.Count, "기존 패널 + 핫바 + 나침반");
                Assert.IsTrue(panels.Exists(p => p.Name == "ShipPanel"), "우주선 계기 패널이 목록에 있다");
                Assert.IsTrue(panels.Exists(p => p.Name == "Hotbar"), "실제 아홉 칸 핫바가 목록에 있다");
                Assert.IsTrue(panels.Exists(p => p.Name == "Compass"), "나침반도 같은 겹침 검사를 받는다");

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
        public void EveryAllowedShieldListLength_KeepsEveryPanelInsideAndDisjoint_AtTheSixResolutions()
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
            Metric.Log("보호막 목록 줄 수 0~" + HudConfig.ShieldListLimit + " 전부 6개 해상도 겹침 0 (목록 " + HudConfig.ShieldListLimit + "줄 최악): " + report);
        }

        [Test]
        public void TheShieldListLimit_IsTheLargestLengthThatStillFitsAboveTheAimedPanel_At1080p()
        {
            // 한계 5 는 임의 값이 아니다: 1920x1080 캔버스에서 5줄은 조준 패널(위 끝 446: 3차 3단계에서 전선 줄이 생겨 460 -> 446) 위에 들어가고 6줄부터는 같은 x 구간에서 겹친다.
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

        // ── 건설 메뉴 도구 14개 · 조준 패널의 전선 줄 (3차 3단계) ─────────────────

        /// <summary>3차 4단계: 전체 패널 검증에도 포함하는 21:9 두 해상도</summary>
        static readonly Vector2Int[] UltraWideResolutions = { new Vector2Int(2560, 1080), new Vector2Int(3440, 1440) };

        [Test]
        public void TheBuildMenuHeight_IsTheToolRowsPlusTheFrame_AndTheLongestTextStillFits()
        {
            Assert.AreEqual(17, HudLayout.BuildMenuToolCount, "도구 17개 (추출기 2단 · 3단 추가)");
            Assert.AreEqual(32f, HudLayout.BuildMenuRowHeight, "도구 한 줄에 32px");
            Assert.AreEqual(154f, HudLayout.BuildMenuFrameHeight);
            Assert.AreEqual(602f, HudLayout.BuildMenuHeight(14), 1e-4f, "154 + 32 x 14");
            Assert.AreEqual(634f, HudLayout.BuildMenuHeight(15), 1e-4f, "이전 15개 메뉴 높이도 같은 식");
            Assert.AreEqual(698f, HudLayout.BuildMenu.Size.y, 1e-4f, "패널 세로도 같은 식");
            Assert.AreEqual(480f, HudLayout.BuildMenu.Size.x, 1e-4f, "가로는 그대로 (안내 줄 · 알림 줄과 6px 떨어진 폭)");
            // 이전 단계의 높이도 같은 식이다 (4단계 6개 346 -> 5단계 7개 378 -> 6단계 8개 410 -> 8단계 9개 442 -> 9단계 11개 506)
            Assert.AreEqual(346f, HudLayout.BuildMenuHeight(6), 1e-4f);
            Assert.AreEqual(378f, HudLayout.BuildMenuHeight(7), 1e-4f);
            Assert.AreEqual(410f, HudLayout.BuildMenuHeight(8), 1e-4f);
            Assert.AreEqual(442f, HudLayout.BuildMenuHeight(9), 1e-4f);
            Assert.AreEqual(506f, HudLayout.BuildMenuHeight(11), 1e-4f);

            // 가장 긴 글자는 머리 1 + 도구 17 + 빈 줄 1 + 안내 2 + 정보 2 = 23줄 (정보는 길이와 두 자원 가격으로 나눈다).
            // 글자 22 의 실측 줄 높이는 28.1px (예전 11개 메뉴 15줄 = 421.5px, VisualSmokePlayTests 로그) 라 위 여백 14 를 더해도 한 줄 더 있는 24줄까지 들어간다.
            // 실제 글자 높이는 PlayMode HudStatusPlayTests / HudLayoutPlayTests 가 Text.preferredHeight 로 잰다.
            const float measuredLine = 28.1f;
            int longest = 1 + HudLayout.BuildMenuToolCount + 1 + 2 + 2;
            Assert.AreEqual(23, longest);
            Assert.LessOrEqual(14f + longest * measuredLine, HudLayout.BuildMenu.Size.y, "가장 긴 상태 23줄이 패널 안에 들어간다");
            Assert.LessOrEqual(14f + (longest + 1) * measuredLine, HudLayout.BuildMenu.Size.y, "한 줄 더 있어도 들어간다 (여유)");
            Metric.Log($"건설 메뉴 세로: 도구 {HudLayout.BuildMenuToolCount}개 x {HudLayout.BuildMenuRowHeight}px + 틀 {HudLayout.BuildMenuFrameHeight}px = {HudLayout.BuildMenu.Size.y}px (예전 11개 506px); 가장 긴 글자 {longest}줄 x 28.1 + 14 = {14f + longest * measuredLine:F1}px");
        }

        [Test]
        public void TheAimedPanels_GrewByOneWireLine_AndTheLargerOneStillClearsTheLongestStatusPanel()
        {
            // 모든 건물의 조준 패널에 '전선 연결 n/m' 줄이 생겨 한 줄(약 28px)씩 커졌다: 보통 470x132 -> 470x160, 줄이 많은 시설 540x160 -> 540x188
            Assert.AreEqual(470f, HudLayout.TargetSize.x, 1e-4f);
            Assert.AreEqual(160f, HudLayout.TargetSize.y, 1e-4f);
            Assert.AreEqual(540f, HudLayout.TargetSizeLarge.x, 1e-4f);
            Assert.AreEqual(188f, HudLayout.TargetSizeLarge.y, 1e-4f);
            Assert.AreEqual(132f + 28f, HudLayout.TargetSize.y, 1e-4f);
            Assert.AreEqual(160f + 28f, HudLayout.TargetSizeLarge.y, 1e-4f);
            // 글자 21 의 실측 줄 높이는 약 27.5px (5줄 + 위 여백 10 = 147.7px) 라 보통 패널은 5줄(추출기), 큰 패널은 6줄(방어시설 · 송수신기)이 들어간다
            const float measuredLine = 27.6f;
            Assert.LessOrEqual(10f + 5 * measuredLine, HudLayout.TargetSize.y, "보통 패널 5줄");
            Assert.LessOrEqual(10f + 6 * measuredLine, HudLayout.TargetSizeLarge.y, "큰 패널 6줄");

            // 큰 패널의 위 끝(1080p 에서 446)은 상태 패널 최대 줄(보호막 목록 한계 5줄 = 10줄, 아래 끝 440) 아래에 있다 -> 보호막 목록 한계 5 는 그대로다
            var canvas = new Vector2(1920f, 1080f);
            var worst = new HudConfig { shieldListMaxLines = HudConfig.ShieldListLimit };
            Rect target = HudLayout.Target(HudLayout.TargetSizeLarge).ToRect(canvas);
            Rect status = HudLayout.Status(worst, HudLayout.StatusMaxRows(worst)).ToRect(canvas);
            Assert.AreEqual(446f, target.yMin, 1e-4f, "540 - 188 / 2");
            Assert.AreEqual(634f, target.yMax, 1e-4f);
            Assert.AreEqual(440f, status.yMax, 1e-4f, "124 + 16 + 10줄 x 30");
            Assert.Less(status.yMax, target.yMin);
            Assert.IsFalse(HudLayout.Overlaps(status, target));
            // 우주선 계기 패널(위 끝 654)과도 떨어져 있다
            Rect ship = HudLayout.ShipPanel(worst, HudLayout.ShipPanelRows).ToRect(canvas);
            Assert.Less(target.yMax, ship.yMin, "조준 패널 아래 끝 < 계기 패널 위 끝 (1080p: " + target.yMax + " < " + ship.yMin + ")");
            Metric.Log($"조준 패널(1080p): 큰 패널 {target.xMin:F0}~{target.xMax:F0} x {target.yMin:F0}~{target.yMax:F0} (예전 460~620) / 상태 패널 최대 줄 아래 끝 {status.yMax:F0} (여유 {target.yMin - status.yMax:F0}px) / 계기 패널 위 끝 {ship.yMin:F0}");
        }

        [Test]
        public void TheBuildMenu_IsInsideTheScreen_AndClearOfEveryOtherPanel_AtTheUltraWideResolutionsToo()
        {
            // 3차 4단계: 21:9도 세로 1080 캔버스로 계산해서 상태/조준 패널을 포함한 전체 겹침 검사를 한다.
            // 메뉴 아래 끝이 체력 패널의 위 끝을 넘지 않아야 하므로 698 + 2 x (84+96) = 1058px이 필요하다.
            var hud = new HudConfig();
            var report = new StringBuilder();
            float topLeftBottom = HudLayout.TopLeft.ToRect(new Vector2(1920f, 1080f)).yMax;   // 148 (위쪽 패널이라 캔버스 크기와 무관)
            float neededHeight = Mathf.Max(2f * topLeftBottom + HudLayout.BuildMenu.Size.y, HudLayout.MinimumCanvasHeight);
            Assert.AreEqual(1058f, neededHeight, 1e-4f, "체력 패널의 아래 여백84 + 높이96을 두 배 + 메뉴698");
            foreach (Vector2Int res in Resolutions)
            {
                Vector2 canvas = HudLayout.CanvasSize(res.x, res.y);
                Rect menu = HudLayout.BuildMenu.ToRect(canvas);
                Assert.IsTrue(HudLayout.Inside(menu, canvas), res + " 건설 메뉴 " + menu + " 이(가) 캔버스 " + canvas + " 밖");
                Assert.GreaterOrEqual(canvas.y, neededHeight - 1e-3f, res + " 캔버스 높이가 메뉴 + 좌상단 패널에 모자라지 않다");
                foreach (NamedRect p in HudLayout.Panels(canvas, hud))
                {
                    if (p.Name == "BuildMenu") continue;
                    Assert.IsFalse(HudLayout.Overlaps(menu, p.Rect), res + " 건설 메뉴 " + menu + " 와(과) " + p.Name + " " + p.Rect + " 이(가) 겹친다");
                }
                report.Append(res.x).Append('x').Append(res.y).Append(": 캔버스 ").Append(canvas.x.ToString("F0")).Append('x').Append(canvas.y.ToString("F0")).Append(" 메뉴 y ")
                      .Append(menu.yMin.ToString("F0")).Append('~').Append(menu.yMax.ToString("F0")).Append(" (좌상단 패널 아래 끝 148, 좌하단 위 끝 ").Append(HudLayout.BottomLeft.ToRect(canvas).yMin.ToString("F0")).Append("); ");
            }
            Metric.Log("건설 메뉴 698px 가 6개 해상도에서 화면 안 · 겹침 0: " + report);

            // 이전 반반 배율에서는 겹쳤던 상태/조준 패널도 이제 겹치지 않는다.
            Vector2 wide = HudLayout.CanvasSize(2560f, 1080f);
            Rect statusWide = HudLayout.Status(hud, HudLayout.StatusMaxRows(hud)).ToRect(wide);
            Rect targetWide = HudLayout.Target(HudLayout.TargetSizeLarge).ToRect(wide);
            Assert.IsFalse(HudLayout.Overlaps(statusWide, targetWide), "21:9 상태/조준 패널 겹침 해소");
            Metric.Log($"21:9 세로 기준 배율: 2560x1080 캔버스 {wide}, 상태 아래 끝 {statusWide.yMax:F0}, 조준 위 끝 {targetWide.yMin:F0}, 겹침 0");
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
