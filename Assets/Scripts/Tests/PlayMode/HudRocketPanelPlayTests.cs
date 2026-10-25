using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 로켓 목적지 선택 화면 (2차 10단계 다듬기): 열 정렬이 글자를 잰 너비를 따르는가(폰트 크기 18 · 26 · 40 에서도 같은 열이 같은 x 에서 시작하고 겹치지 않음) /
    /// 머리의 현재 천체 · 보유 자원 / 선택 가능한 번호 범위 / 비용 칸의 부족분 / 줄 수 상한 / 8단계 기능(번호 · 천체 이름 · 발사대 유무 · 비행 시간 · 비용 · 귀환 주의)과 Esc / 우클릭 취소가 그대로인가.
    /// </summary>
    public class HudRocketPanelPlayTests
    {
        TestWorld world;
        HudView hud;

        GameManager Gm => world.Gm;

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            GameInput.ResetToDevice();
            world?.Dispose();
        }

        IEnumerator Open(int wallet, Action<GameConfig> tweak = null)
        {
            world = TestWorld.Create(tweak, withPlayer: true, asteroids: true);
            world.Planet.RotationSpeedDeg = 0f;
            GameInput.Source = new FakeInput();
            Gm.Wallet.Add(wallet - Gm.Wallet.Amount);
            var go = new GameObject("HUD (Test)");
            world.Track(go);
            hud = go.AddComponent<HudView>();
            LaunchPad pad = world.SpawnLaunchPad(TestWorld.Dir(100f, 60f));
            // H1 에는 발사대를 지어 '발사대 있음' 줄이 보이게 한다
            world.SpawnLaunchPad(world.AsteroidNamed("H1"), Vector3.up);
            yield return null;
            yield return null;
            Assert.IsTrue(Gm.Rockets.OpenPanel(pad, Gm.Player), "목적지 선택 패널 열기");
            yield return null;
            yield return null;
            Assert.IsTrue(hud.RocketPanelShown);
        }

        void AssertTableIsAligned(string label)
        {
            HudRocketPanel panel = hud.RocketPanelView;
            int rows = panel.RowCount;
            Assert.AreEqual(5, rows, label + ": 목적지는 현재 천체(행성)를 뺀 소행성 5개");
            float gap = Gm.Config.hud.rocketColumnGap;
            float spacing = Gm.Config.hud.rocketRowSpacing;
            float panelWidth = panel.Rect.rect.width, panelHeight = panel.Rect.rect.height;

            for (int c = 0; c < 4; c++)
            {
                float left = panel.ColumnLeft(c);
                float width = panel.ColumnWidth(c);
                var header = (RectTransform)panel.ColumnHeader(c).transform;
                Assert.AreEqual(left, header.anchoredPosition.x, 0.01f, label + ": 머리글 " + c + " 은 열의 왼쪽에서 시작");
                Assert.LessOrEqual(panel.ColumnHeader(c).preferredWidth, width + 0.01f, label + ": 머리글 " + c + " 글자가 열 너비 안");
                for (int r = 0; r < rows; r++)
                {
                    Text cell = panel.Cell(r, c);
                    var rt = (RectTransform)cell.transform;
                    Assert.AreEqual(left, rt.anchoredPosition.x, 0.01f, label + ": " + (r + 1) + "번 줄 " + c + "열은 열의 왼쪽(같은 x)에서 시작");
                    Assert.LessOrEqual(cell.preferredWidth, width + 0.01f, label + ": " + (r + 1) + "번 줄 " + c + "열 글자('" + cell.text + "')가 열 너비 안");
                    Assert.GreaterOrEqual(rt.sizeDelta.x, cell.preferredWidth, label + ": 글자 상자가 글자보다 좁지 않다");
                }
                if (c < 3)
                {
                    float space = panel.ColumnLeft(c + 1) - (left + width);
                    Assert.AreEqual(gap, space, 0.01f, label + ": " + c + "열과 " + (c + 1) + "열 사이 간격은 설정 값(" + gap + ")");
                    // 어느 줄에서도 글자 끝이 다음 열 시작을 넘지 않는다
                    for (int r = 0; r < rows; r++)
                    {
                        Text cell = panel.Cell(r, c);
                        float right = ((RectTransform)cell.transform).anchoredPosition.x + cell.preferredWidth;
                        Assert.LessOrEqual(right, panel.ColumnLeft(c + 1) - gap + 0.01f, label + ": " + (r + 1) + "번 줄 " + c + "열 글자 끝이 다음 열을 침범하지 않는다");
                    }
                }
            }
            // 줄 간격이 모두 같고 글자 높이보다 설정 간격만큼 크다
            float pitch = ((RectTransform)panel.Cell(0, 0).transform).anchoredPosition.y - ((RectTransform)panel.Cell(1, 0).transform).anchoredPosition.y;
            for (int r = 1; r < rows; r++)
            {
                float step = ((RectTransform)panel.Cell(r - 1, 0).transform).anchoredPosition.y - ((RectTransform)panel.Cell(r, 0).transform).anchoredPosition.y;
                Assert.AreEqual(pitch, step, 0.01f, label + ": 줄 간격은 모든 줄에서 같다");
            }
            float textHeight = 0f;
            for (int r = 0; r < rows; r++) for (int c = 0; c < 4; c++) textHeight = Mathf.Max(textHeight, panel.Cell(r, c).preferredHeight);
            Assert.AreEqual(Mathf.Ceil(textHeight) + spacing, pitch, 0.6f, label + ": 줄 간격 = 잰 글자 높이 + 설정 줄 간격(" + spacing + ")");
            // 같은 줄의 칸은 같은 y
            for (int r = 0; r < rows; r++)
            {
                float y0 = ((RectTransform)panel.Cell(r, 0).transform).anchoredPosition.y;
                for (int c = 1; c < 4; c++) Assert.AreEqual(y0, ((RectTransform)panel.Cell(r, c).transform).anchoredPosition.y, 0.01f, label + ": 한 줄의 칸은 같은 높이");
            }
            // 표가 패널 안에 있고 바깥 여백이 설정 값(hud.rocketPanelPadding) 이상
            float padding = Gm.Config.hud.rocketPanelPadding;
            Assert.GreaterOrEqual(panel.ColumnLeft(0), padding - 0.6f, label + ": 표 왼쪽 여백(설정 " + padding + ")");
            Assert.LessOrEqual(panel.ColumnLeft(3) + panel.ColumnWidth(3), panelWidth - padding + 0.6f, label + ": 표 오른쪽 여백");
            float lastRowBottom = -((RectTransform)panel.Cell(rows - 1, 0).transform).anchoredPosition.y + textHeight;
            Assert.Less(lastRowBottom, panelHeight, label + ": 마지막 줄이 패널 세로 안");
            Assert.Less(-((RectTransform)panel.FooterLabel.transform).anchoredPosition.y + panel.FooterLabel.preferredHeight, panelHeight + 0.6f, label + ": 안내 줄이 패널 세로 안");
        }

        static string Widths(HudRocketPanel panel)
        {
            var sb = new StringBuilder();
            for (int c = 0; c < 4; c++) sb.Append(panel.ColumnWidth(c).ToString("F0")).Append(c < 3 ? "/" : "");
            return sb.ToString();
        }

        [UnityTest]
        public IEnumerator TheColumns_StayAlignedAndDoNotOverlap_WhateverTheFontSize()
        {
            yield return Open(500);
            HudRocketPanel panel = hud.RocketPanelView;
            var report = new StringBuilder();
            float[] firstWidths = null;
            float previousPitch = 0f;
            var widthSums = new List<float>();
            foreach (int size in new[] { 26, 18, 40, 26 })
            {
                panel.RowFontSize = size;
                yield return null;
                yield return null;
                AssertTableIsAligned("글자 크기 " + size);
                float sum = 0f;
                for (int c = 0; c < 4; c++) sum += panel.ColumnWidth(c);
                widthSums.Add(sum);
                float pitch = ((RectTransform)panel.Cell(0, 0).transform).anchoredPosition.y - ((RectTransform)panel.Cell(1, 0).transform).anchoredPosition.y;
                report.Append("글자 ").Append(size).Append(": 열 너비 ").Append(Widths(panel)).Append(" 줄 간격 ").Append(pitch.ToString("F1")).Append(" 패널 ")
                      .Append(panel.Rect.rect.width.ToString("F0")).Append('x').Append(panel.Rect.rect.height.ToString("F0")).Append("; ");
                if (size == 26 && firstWidths == null)
                {
                    firstWidths = new float[4];
                    for (int c = 0; c < 4; c++) firstWidths[c] = panel.ColumnWidth(c);
                    previousPitch = pitch;
                }
                else if (size == 26)
                {
                    // 같은 크기로 돌아오면 같은 배치 (상태를 들고 있지 않다)
                    for (int c = 0; c < 4; c++) Assert.AreEqual(firstWidths[c], panel.ColumnWidth(c), 0.01f, "26 으로 돌아오면 열 너비도 그대로");
                    Assert.AreEqual(previousPitch, pitch, 0.01f);
                }
            }
            Assert.Less(widthSums[1], widthSums[0], "글자 18 은 26 보다 표가 좁다");
            Assert.Greater(widthSums[2], widthSums[0], "글자 40 은 26 보다 표가 넓다");
            Metric.Log("목적지 표 열 정렬(측정 폭 기반): " + report + $"열 간격 {Gm.Config.hud.rocketColumnGap}, 줄 간격 설정 {Gm.Config.hud.rocketRowSpacing} (모든 줄에서 같은 열이 같은 x 에서 시작, 글자 끝이 다음 열을 침범하지 않음)");
        }

        [UnityTest]
        public IEnumerator TheHeader_ShowsTheCurrentBodyAndWallet_TheShortage_AndTheSelectableNumbers()
        {
            yield return Open(500);
            HudRocketPanel panel = hud.RocketPanelView;
            int launch = Gm.Config.rocket.launchCost;
            Assert.AreEqual("현재 천체  행성   보유 자원 500", panel.HeaderLabel.text, "머리: 현재 천체 이름과 보유 자원");
            Assert.AreEqual("지금 선택 가능  [1]~[5]", panel.SelectableLabel.text, "자원이 되면 5줄 모두 선택 가능");
            string content = hud.RocketPanelContent;
            StringAssert.Contains(HudView.RocketPanelTitleText, content);
            StringAssert.Contains("[1]  소행성 L1   발사대 없음   20초   비용 150", content);
            StringAssert.Contains("[4]  소행성 H1   발사대 있음   20초   비용 150", content);
            StringAssert.DoesNotContain("<color=#6f7a83>", content, "자원이 충분하면 회색 줄이 없다");
            StringAssert.DoesNotContain("부족", content);

            // 자원이 모자라면: 모든 줄이 회색 + 비용 칸에 부족분 + 선택 가능 번호 없음
            Assert.IsTrue(Gm.Wallet.TrySpend(500 - 120));
            yield return null;
            yield return null;
            Assert.AreEqual("현재 천체  행성   보유 자원 120", panel.HeaderLabel.text);
            Assert.AreEqual("지금 선택 가능  없음 (자원 부족)", panel.SelectableLabel.text);
            for (int r = 0; r < panel.RowCount; r++)
            {
                StringAssert.StartsWith("<color=#6f7a83>", panel.Cell(r, 0).text);
                Assert.AreEqual("<color=#6f7a83>비용 " + launch + "  부족 " + (launch - 120) + "</color>", panel.Cell(r, 3).text, (r + 1) + "번 줄 비용 칸: 부족분 = 비용 - 보유 자원 = " + (launch - 120));
            }
            AssertTableIsAligned("자원 부족");
            Assert.IsFalse(Gm.Rockets.SelectDestination(0), "자원이 모자라면 발사하지 않는다 (8단계 그대로)");
            Assert.IsTrue(Gm.Rockets.PanelOpen);

            // 자원 0: 부족분 = 비용 전부
            Assert.IsTrue(Gm.Wallet.TrySpend(120));
            yield return null;
            yield return null;
            Assert.AreEqual("<color=#6f7a83>비용 " + launch + "  부족 " + launch + "</color>", panel.Cell(0, 3).text);
            Assert.AreEqual("현재 천체  행성   보유 자원 0", panel.HeaderLabel.text);

            // 정확히 발사 비용만큼이면 선택 가능 (경계)
            Gm.Wallet.Add(launch);
            yield return null;
            yield return null;
            Assert.AreEqual("지금 선택 가능  [1]~[5]", panel.SelectableLabel.text, "보유 자원 = 비용 150 이면 낼 수 있다");
            StringAssert.DoesNotContain("부족", hud.RocketPanelContent);

            // 자원이 돌아오면 귀환 주의 줄: 자원 300 -> 발사 뒤 150 이라 발사대 없는 소행성(귀환 250)은 위험, H1(발사대 있음, 귀환 150)은 안전
            Gm.Wallet.Add(300 - Gm.Wallet.Amount);
            yield return null;
            yield return null;
            string expectedWarning = HudView.RocketStrandWarningText(new[] { 1, 2, 3, 5 }, 300 - launch, launch, Gm.Config.build.launchPadCost);
            Assert.AreEqual(expectedWarning, panel.WarningLabel.text, "귀환 주의 줄 (8단계 기능 그대로)");
            Assert.IsTrue(panel.WarningLabel.gameObject.activeSelf);
            Assert.Greater(((RectTransform)panel.FooterLabel.transform).anchoredPosition.y * -1f, ((RectTransform)panel.WarningLabel.transform).anchoredPosition.y * -1f, "주의 줄 아래에 안내 줄");
            AssertTableIsAligned("귀환 주의");
            Metric.Log($"목적지 화면 머리/부족분: 자원 500 '현재 천체  행성   보유 자원 500' + '지금 선택 가능  [1]~[5]' -> 자원 120 '지금 선택 가능  없음 (자원 부족)' 비용 칸 '비용 {launch}  부족 {launch - 120}' -> 자원 0 '부족 {launch}' -> 자원 150 다시 선택 가능 -> 자원 300 귀환 주의 '{panel.WarningLabel.text}'");
        }

        [UnityTest]
        public IEnumerator EscAndRightClick_StillCancelThePanel_AndTheNumberKeysStillLaunch()
        {
            yield return Open(500);
            var input = (FakeInput)GameInput.Source;
            Assert.IsTrue(Gm.Rockets.PanelOpen);
            Assert.IsFalse(Gm.PlayerControlActive, "패널이 열려 있는 동안 조작이 막힌다");

            // 우클릭 취소
            input.CancelPressed = true;
            yield return null;
            input.CancelPressed = false;
            yield return null;
            Assert.IsFalse(Gm.Rockets.PanelOpen, "우클릭(취소)으로 닫힌다");
            Assert.IsFalse(hud.RocketPanelShown);
            Assert.IsTrue(Gm.PlayerControlActive);

            // 다시 열고 Esc 로 취소
            Assert.IsNull(Gm.Rockets.PanelPad, "닫으면 패널을 연 발사대 기억도 없다");
            LaunchPad any = null;
            foreach (LaunchPad p in LaunchPad.Pads) if (p.Body == Gm.Planet) any = p;
            Assert.IsNotNull(any);
            Assert.IsTrue(Gm.Rockets.OpenPanel(any, Gm.Player));
            yield return null;
            input.UnlockCursorPressed = true;
            yield return null;
            input.UnlockCursorPressed = false;
            yield return null;
            Assert.IsFalse(Gm.Rockets.PanelOpen, "Esc 로 닫힌다");
            Assert.IsFalse(hud.RocketPanelShown);

            // 숫자 키로 발사
            Assert.IsTrue(Gm.Rockets.OpenPanel(any, Gm.Player));
            yield return null;
            yield return null;
            int wallet = Gm.Wallet.Amount;
            input.NumberPressed = 2;   // 소행성 L2
            yield return null;
            input.NumberPressed = 0;
            yield return null;
            Assert.IsTrue(Gm.Rockets.IsFlying, "숫자 키 2 -> 두 번째 목적지로 발사");
            Assert.AreEqual(wallet - Gm.Config.rocket.launchCost, Gm.Wallet.Amount);
            Assert.IsFalse(hud.RocketPanelShown, "발사하면 패널이 꺼진다");
            Assert.IsTrue(hud.Status.LocationContent.StartsWith("비행 중 → 소행성 L2"), hud.Status.LocationContent);
            Metric.Log($"목적지 화면 취소/선택: 우클릭 취소 · Esc 취소 · 숫자 키 2 로 소행성 L2 발사(-{Gm.Config.rocket.launchCost}) 모두 그대로, 비행 중 상태 패널 '{hud.Status.LocationContent}'");
            Gm.Rockets.Cancel();
        }

        [UnityTest]
        public IEnumerator TheLayoutValues_ComeFromTheConfig_SoChangingTheAssetChangesTheScreen()
        {
            // 2차 10단계 수정 라운드 11: 글자 크기 · 위에서 아래로 쌓는 간격 · 좌우 여백 · 최소 가로 · 올림 거리 · 칸 여유는 GameConfig.hud 의 값이다.
            yield return Open(500, c =>
            {
                c.hud.rocketTitleFontSize = 40;
                c.hud.rocketHeaderFontSize = 30;
                c.hud.rocketSelectableFontSize = 24;
                c.hud.rocketColumnHeaderFontSize = 22;
                c.hud.rocketRowFontSize = 28;
                c.hud.rocketFooterFontSize = 24;
                c.hud.rocketMarginTop = 30f;
                c.hud.rocketTitleGap = 10f;
                c.hud.rocketHeaderGap = 6f;
                c.hud.rocketSelectableGap = 14f;
                c.hud.rocketColumnHeaderGap = 9f;
                c.hud.rocketTableGap = 11f;
                c.hud.rocketMarginBottom = 33f;
                c.hud.rocketPanelMinWidth = 1500f;
                c.hud.rocketPanelPadding = 60f;
                c.hud.rocketLift = 70f;
                c.hud.rocketCellSlack = 5f;
            });
            HudRocketPanel panel = hud.RocketPanelView;
            HudConfig cfg = Gm.Config.hud;

            // 글자 크기
            Assert.AreEqual(40, panel.TitleLabel.fontSize);
            Assert.AreEqual(30, panel.HeaderLabel.fontSize);
            Assert.AreEqual(24, panel.SelectableLabel.fontSize);
            Assert.AreEqual(22, panel.ColumnHeader(0).fontSize);
            Assert.AreEqual(28, panel.RowFontSize, "목적지 줄 글자 크기의 시작값은 설정 값");
            Assert.AreEqual(28, panel.Cell(0, 0).fontSize);
            Assert.AreEqual(24, panel.FooterLabel.fontSize);
            Assert.AreEqual(24, panel.WarningLabel.fontSize);

            // 위치와 크기
            Assert.AreEqual(cfg.rocketLift, panel.Rect.anchoredPosition.y, 1e-4f, "가운데에서 설정 값만큼 위");
            Assert.AreEqual(1500f, panel.Rect.rect.width, 1e-3f, "내용이 좁으면 최소 가로 설정 값");
            Assert.Less(panel.ColumnLeft(3) + panel.ColumnWidth(3) + 2f * cfg.rocketPanelPadding, 1500f, "(전제) 내용 + 좌우 여백은 최소 가로보다 좁다");
            Assert.IsFalse(panel.WarningLabel.gameObject.activeSelf, "(전제) 자원 500 에서는 귀환 주의 줄이 없다");

            // 위에서 아래로 쌓는 간격: 제목 -> 머리 -> 선택 가능 -> 표 머리글 -> 줄들 -> 안내 -> 아래 여백 (모두 설정 값)
            float y = cfg.rocketMarginTop;
            Assert.AreEqual(-y, ((RectTransform)panel.TitleLabel.transform).anchoredPosition.y, 1e-3f, "위 여백");
            y += Mathf.Ceil(panel.TitleLabel.preferredHeight) + cfg.rocketTitleGap;
            Assert.AreEqual(-y, ((RectTransform)panel.HeaderLabel.transform).anchoredPosition.y, 1e-3f, "제목-머리 간격");
            y += Mathf.Ceil(panel.HeaderLabel.preferredHeight) + cfg.rocketHeaderGap;
            Assert.AreEqual(-y, ((RectTransform)panel.SelectableLabel.transform).anchoredPosition.y, 1e-3f, "머리-선택 가능 간격");
            y += Mathf.Ceil(panel.SelectableLabel.preferredHeight) + cfg.rocketSelectableGap;
            Assert.AreEqual(-y, ((RectTransform)panel.ColumnHeader(0).transform).anchoredPosition.y, 1e-3f, "선택 가능-표 머리글 간격");
            float headerHeight = 0f;
            for (int c = 0; c < 4; c++) headerHeight = Mathf.Max(headerHeight, Mathf.Ceil(panel.ColumnHeader(c).preferredHeight));
            y += headerHeight + cfg.rocketColumnHeaderGap;
            Assert.AreEqual(-y, ((RectTransform)panel.Cell(0, 0).transform).anchoredPosition.y, 1e-3f, "표 머리글-첫 줄 간격");
            float rowHeight = 0f;
            for (int r = 0; r < panel.RowCount; r++) for (int c = 0; c < 4; c++) rowHeight = Mathf.Max(rowHeight, Mathf.Ceil(panel.Cell(r, c).preferredHeight));
            y += panel.RowCount * (rowHeight + cfg.rocketRowSpacing) + cfg.rocketTableGap;
            Assert.AreEqual(-y, ((RectTransform)panel.FooterLabel.transform).anchoredPosition.y, 1e-3f, "마지막 줄-안내 줄 간격");
            y += Mathf.Ceil(panel.FooterLabel.preferredHeight);
            Assert.AreEqual(y + cfg.rocketMarginBottom, panel.Rect.rect.height, 1e-3f, "아래 여백");

            // 칸 글자 상자 여유
            for (int c = 0; c < 4; c++)
            {
                Assert.AreEqual(panel.ColumnWidth(c) + cfg.rocketCellSlack, ((RectTransform)panel.Cell(0, c).transform).sizeDelta.x, 1e-3f, "칸 글자 상자 = 열 너비 + 설정 여유");
            }
            AssertTableIsAligned("설정을 바꾼 화면");
            Metric.Log($"목적지 화면 배치 값(설정 연동): 글자 40/30/24/22/28/24, 위 여백 30 -> 제목 y {((RectTransform)panel.TitleLabel.transform).anchoredPosition.y}, 올림 거리 70 -> 패널 y {panel.Rect.anchoredPosition.y}, 최소 가로 1500 -> {panel.Rect.rect.width}, 아래 여백 33 -> 세로 {panel.Rect.rect.height}, 칸 여유 5 -> 상자 {((RectTransform)panel.Cell(0, 0).transform).sizeDelta.x} (열 너비 {panel.ColumnWidth(0)})");
        }
    }
}
