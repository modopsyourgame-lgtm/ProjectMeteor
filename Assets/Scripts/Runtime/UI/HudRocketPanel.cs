using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectMeteor
{
    /// <summary>
    /// 로켓 목적지 선택 화면 (모달, 화면 가운데). 8단계의 기능(번호 · 천체 이름 · 발사대 유무 · 비행 시간 · 비용 · 부족하면 회색 · 귀환 주의 줄)은 그대로이고 2차 10단계에서 표시를 다듬었다:
    ///  - <b>열 간격은 글자를 잰 값</b>이다. 8단계에는 열마다 고정 x 좌표와 폭(폰트 크기 26 x 줄 간격 1.15 에 맞춘 줄 높이 40)을 상수로 박았고 폰트가 바뀌면 칸이 겹치거나 줄이 어긋났다.
    ///    지금은 칸마다 글자 상자를 따로 두고, 열 너비 = 그 열의 모든 칸(머리글 포함)의 <c>Text.preferredWidth</c> 중 가장 큰 값, 열 사이는 <c>hud.rocketColumnGap</c>,
    ///    줄 높이 = 잰 글자 높이 + <c>hud.rocketRowSpacing</c> 이다 (순수 계산 <see cref="HudLayout.TableColumns"/>). 패널 너비도 가장 긴 줄을 잰 값에 맞춘다.
    ///  - 머리에 <b>현재 천체 이름과 보유 자원</b>, 그 아래에 <b>지금 선택 가능한 번호 범위</b>, 비용 칸에 <b>모자란 양</b>('비용 150  부족 30')을 보여 준다.
    ///  - 목적지 줄은 최대 9줄이다 (숫자 키 1~9. <see cref="RocketRules.MaxDestinations"/> 가 목록을 9개로 자른다 - 현재 천체가 6개라 줄은 최대 5개).
    /// 내용은 키(자원 · 줄 구성)가 바뀔 때만 다시 만든다. Esc / 우클릭 취소는 <see cref="RocketSystem"/> 의 입력 처리 그대로다.
    /// 배치 값(여백 · 간격 · 글자 크기 · 최소 가로 · 올림 거리)은 전부 <c>GameConfig.hud</c> 에서 읽는다 (코드 상수 없음). 열 때(내용을 다시 만들 때) 읽는다.
    /// </summary>
    public sealed class HudRocketPanel
    {
        const int Columns = 4;   // 표 칸 수 (번호 + 천체 이름 / 발사대 / 비행 시간 / 비용): 구성이라 설정이 아니다

        static readonly Color PanelColor = new Color(0.02f, 0.05f, 0.09f, 0.9f);
        static readonly Color ColumnHeaderColor = new Color(0.54f, 0.64f, 0.70f, 1f);
        static readonly Color FooterColor = new Color(0.54f, 0.78f, 0.88f, 1f);
        static readonly string[] ColumnTitles = { "목적지", "발사대", "비행 시간", "비용" };

        readonly GameManager gm;
        readonly Canvas canvas;
        readonly RectTransform root;
        readonly Text title, header, selectable, warning, footer;
        readonly Text[] columnHeaders = new Text[Columns];
        readonly List<Text[]> rowCells = new List<Text[]>();
        readonly List<int> riskRows = new List<int>();
        readonly List<bool> affordableRows = new List<bool>();
        readonly List<float[]> measured = new List<float[]>();
        int[] key = new int[0], lastKey = new int[0];
        bool keyValid;
        string content = string.Empty;
        int rowCount;
        float[] columnWidth = new float[Columns];
        float[] columnLeft = new float[Columns];
        float tableLeft;

        /// <summary>목록 글자 크기 (시작값 = <c>hud.rocketRowFontSize</c>). 바꾸면 다음 갱신에서 열 너비 · 줄 높이를 다시 잰다 (폰트가 달라져도 열이 어긋나지 않음을 보는 테스트가 바꾼다).</summary>
        public int RowFontSize { get; set; }

        public RectTransform Rect => root;
        public bool Shown => root.gameObject.activeSelf;

        /// <summary>패널의 글자 전체 (제목 + 현재 천체/보유 자원 + 선택 가능 번호 + 목적지 줄들(칸을 공백 세 칸으로 이은 것) + 귀환 주의 + 안내). 켜져 있지 않으면 빈 문자열</summary>
        public string Content => Shown ? content : string.Empty;

        /// <summary>지금 보이는 목적지 줄 수</summary>
        public int RowCount => rowCount;

        /// <summary>표의 c 번째 열 왼쪽 x (패널 왼쪽 기준) / 열 너비 (잰 값) / 열 사이 간격</summary>
        public float ColumnLeft(int c) => tableLeft + columnLeft[c];
        public float ColumnWidth(int c) => columnWidth[c];
        public float ColumnGap => gm.Config.hud.rocketColumnGap;

        /// <summary>줄 r (0 부터) 의 c 번째 칸 글자 상자 / 머리글 칸</summary>
        public Text Cell(int row, int column) => rowCells[row][column];
        public Text ColumnHeader(int column) => columnHeaders[column];
        public Text TitleLabel => title;
        public Text HeaderLabel => header;
        public Text SelectableLabel => selectable;
        public Text WarningLabel => warning;
        public Text FooterLabel => footer;

        /// <summary>갱신 때 내용을 다시 만든 횟수 (관찰용: 키가 그대로인 프레임에는 올라가지 않는다)</summary>
        public int RebuildCount { get; private set; }

        public HudRocketPanel(GameManager manager, Transform canvasRoot)
        {
            gm = manager;
            HudConfig hud = manager.Config.hud;
            RowFontSize = hud.rocketRowFontSize;
            canvas = canvasRoot.GetComponent<Canvas>();
            // 크기는 열릴 때마다 글자를 잰 값으로 정한다 (Rebuild) - 처음에는 꺼져 있으니 0
            root = UiKit.Panel(canvasRoot, "RocketPanel", HudLayout.Rocket(hud, Vector2.zero), PanelColor);
            title = UiKit.Label(root, "RocketTitle", hud.rocketTitleFontSize, TextAnchor.UpperCenter, UiKit.Accent, 0f, 0f, 100f, 40f);
            header = UiKit.Label(root, "RocketCurrent", hud.rocketHeaderFontSize, TextAnchor.UpperCenter, UiKit.TextMain, 0f, 0f, 100f, 30f);
            selectable = UiKit.Label(root, "RocketSelectable", hud.rocketSelectableFontSize, TextAnchor.UpperCenter, UiKit.Good, 0f, 0f, 100f, 26f);
            for (int c = 0; c < Columns; c++)
            {
                columnHeaders[c] = UiKit.Label(root, "RocketHeader" + c, hud.rocketColumnHeaderFontSize, TextAnchor.UpperLeft, ColumnHeaderColor, 0f, 0f, 100f, 24f);
                columnHeaders[c].text = ColumnTitles[c];
            }
            warning = UiKit.Label(root, "RocketWarning", hud.rocketFooterFontSize, TextAnchor.UpperCenter, UiKit.Warn, 0f, 0f, 100f, 26f);
            footer = UiKit.Label(root, "RocketFooter", hud.rocketFooterFontSize, TextAnchor.UpperCenter, FooterColor, 0f, 0f, 100f, 26f);
            root.gameObject.SetActive(false);
        }

        /// <summary>한 프레임 갱신 (목적지 패널이 열려 있으면 내용을 맞추고 켠다)</summary>
        public void Refresh()
        {
            RocketSystem rockets = gm.Rockets;
            bool open = rockets != null && rockets.PanelOpen;
            if (root.gameObject.activeSelf != open) root.gameObject.SetActive(open);
            if (!open)
            {
                content = string.Empty;
                keyValid = false;
                return;
            }

            IReadOnlyList<RocketDestination> rows = rockets.RefreshDestinations();
            CelestialBody from = rockets.PanelFromBody;
            int wallet = gm.Wallet.Amount;

            int keyLength = 9 + rows.Count * 6;
            if (key.Length != keyLength)
            {
                key = new int[keyLength];
                lastKey = new int[keyLength];
                keyValid = false;
            }
            key[0] = wallet;
            key[1] = from != null ? from.GetInstanceID() : 0;
            key[2] = gm.Config.rocket.requireDestinationPad ? 1 : 0;
            key[3] = RowFontSize;
            key[4] = (int)(gm.Config.hud.rocketColumnGap * 10f);
            key[5] = (int)(gm.Config.hud.rocketRowSpacing * 10f);
            key[6] = gm.Config.rocket.launchCost;
            key[7] = gm.Config.build.launchPadCost;
            key[8] = canvas != null ? (int)(canvas.scaleFactor * 1000f) : 0;   // 창 크기가 바뀌어 캔버스 배율이 달라지면 글자 너비도 달라지므로 다시 잰다
            for (int i = 0; i < rows.Count; i++)
            {
                RocketDestination d = rows[i];
                int o = 9 + i * 6;
                key[o] = d.Body != null ? d.Body.GetInstanceID() : 0;
                key[o + 1] = d.HasPad ? 1 : 0;
                key[o + 2] = d.Affordable ? 1 : 0;
                key[o + 3] = d.StrandRisk ? 1 : 0;
                key[o + 4] = d.Cost;
                key[o + 5] = (int)(d.FlightSeconds * 10f);
            }
            if (keyValid && SameKey(key, lastKey)) return;
            int[] swap = lastKey;
            lastKey = key;
            key = swap;
            keyValid = true;

            Rebuild(rows, from, wallet);
        }

        static bool SameKey(int[] a, int[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }

        void Rebuild(IReadOnlyList<RocketDestination> rows, CelestialBody from, int wallet)
        {
            RebuildCount++;
            HudConfig hud = gm.Config.hud;
            RocketConfig rc = gm.Config.rocket;

            // ── 글자 ──
            title.text = HudView.RocketPanelTitleText;
            header.text = HudText.RocketHeader(from != null ? from.DisplayName : null, wallet);
            affordableRows.Clear();
            riskRows.Clear();
            for (int i = 0; i < rows.Count; i++)
            {
                affordableRows.Add(rows[i].Affordable);
                if (rows[i].StrandRisk) riskRows.Add(i + 1);
            }
            selectable.text = HudText.RocketSelectable(affordableRows);
            string warningText = HudView.RocketStrandWarningText(riskRows, wallet - rc.launchCost, rc.launchCost, gm.Config.build.launchPadCost);
            warning.text = warningText;
            bool hasWarning = warningText.Length > 0;
            if (warning.gameObject.activeSelf != hasWarning) warning.gameObject.SetActive(hasWarning);
            string footerText = HudView.RocketFooterText(rows.Count, rc.requireDestinationPad);
            footer.text = footerText;

            var sb = new StringBuilder();
            sb.Append(title.text).Append('\n').Append(header.text).Append('\n').Append(selectable.text);
            rowCount = rows.Count;
            while (rowCells.Count < rows.Count)
            {
                int r = rowCells.Count;
                var cells = new Text[Columns];
                for (int c = 0; c < Columns; c++) cells[c] = UiKit.Label(root, "RocketCell" + r + "_" + c, RowFontSize, TextAnchor.UpperLeft, UiKit.TextMain, 0f, 0f, 100f, 30f);
                rowCells.Add(cells);
            }
            for (int r = 0; r < rowCells.Count; r++)
            {
                bool used = r < rows.Count;
                for (int c = 0; c < Columns; c++)
                {
                    if (rowCells[r][c].gameObject.activeSelf != used) rowCells[r][c].gameObject.SetActive(used);
                }
                if (!used) continue;
                RocketDestination d = rows[r];
                int shortage = d.Affordable ? 0 : Mathf.Max(0, d.Cost - wallet);
                string[] texts = HudText.RocketRowCells(r + 1, d.Body.DisplayName, d.HasPad, d.FlightSeconds, d.Cost, d.Affordable, shortage);
                for (int c = 0; c < Columns; c++)
                {
                    rowCells[r][c].fontSize = RowFontSize;
                    rowCells[r][c].text = texts[c];
                }
                sb.Append('\n').Append(string.Join("   ", texts));
            }
            if (hasWarning) sb.Append('\n').Append(warningText);
            sb.Append('\n').Append(footerText);
            content = sb.ToString();

            // ── 잰 너비로 열 배치 ──
            measured.Clear();
            var headerWidths = new float[Columns];
            for (int c = 0; c < Columns; c++) headerWidths[c] = Mathf.Ceil(columnHeaders[c].preferredWidth);
            measured.Add(headerWidths);
            float rowTextHeight = 0f;
            for (int r = 0; r < rows.Count; r++)
            {
                var widths = new float[Columns];
                for (int c = 0; c < Columns; c++)
                {
                    widths[c] = Mathf.Ceil(rowCells[r][c].preferredWidth);
                    rowTextHeight = Mathf.Max(rowTextHeight, Mathf.Ceil(rowCells[r][c].preferredHeight));
                }
                measured.Add(widths);
            }
            float tableWidth = HudLayout.TableColumns(measured, Columns, hud.rocketColumnGap, out columnWidth, out columnLeft);
            float rowPitch = rowTextHeight + hud.rocketRowSpacing;

            float contentWidth = tableWidth;
            contentWidth = Mathf.Max(contentWidth, Mathf.Ceil(title.preferredWidth));
            contentWidth = Mathf.Max(contentWidth, Mathf.Ceil(header.preferredWidth));
            contentWidth = Mathf.Max(contentWidth, Mathf.Ceil(selectable.preferredWidth));
            if (hasWarning) contentWidth = Mathf.Max(contentWidth, Mathf.Ceil(warning.preferredWidth));
            contentWidth = Mathf.Max(contentWidth, Mathf.Ceil(footer.preferredWidth));
            float panelWidth = Mathf.Max(hud.rocketPanelMinWidth, contentWidth + 2f * hud.rocketPanelPadding);
            tableLeft = Mathf.Round((panelWidth - tableWidth) * 0.5f);

            // ── 위에서 아래로 쌓는다 ──
            float y = hud.rocketMarginTop;
            y = PlaceCentered(title, panelWidth, y) + hud.rocketTitleGap;
            y = PlaceCentered(header, panelWidth, y) + hud.rocketHeaderGap;
            y = PlaceCentered(selectable, panelWidth, y) + hud.rocketSelectableGap;
            float headerHeight = 0f;
            for (int c = 0; c < Columns; c++) headerHeight = Mathf.Max(headerHeight, Mathf.Ceil(columnHeaders[c].preferredHeight));
            for (int c = 0; c < Columns; c++) PlaceCell(columnHeaders[c], tableLeft + columnLeft[c], y, columnWidth[c], headerHeight, hud.rocketCellSlack);
            y += headerHeight + hud.rocketColumnHeaderGap;
            for (int r = 0; r < rows.Count; r++)
            {
                for (int c = 0; c < Columns; c++) PlaceCell(rowCells[r][c], tableLeft + columnLeft[c], y, columnWidth[c], rowTextHeight, hud.rocketCellSlack);
                y += rowPitch;
            }
            y += hud.rocketTableGap;
            if (hasWarning) y = PlaceCentered(warning, panelWidth, y) + hud.rocketTableGap;
            y = PlaceCentered(footer, panelWidth, y);
            float panelHeight = y + hud.rocketMarginBottom;
            root.sizeDelta = new Vector2(panelWidth, panelHeight);
        }

        static float PlaceCentered(Text label, float panelWidth, float y)
        {
            float h = Mathf.Ceil(label.preferredHeight);
            var rt = (RectTransform)label.transform;
            rt.anchoredPosition = new Vector2(0f, -y);
            rt.sizeDelta = new Vector2(panelWidth, h);
            return y + h;
        }

        static void PlaceCell(Text label, float x, float y, float width, float height, float slack)
        {
            var rt = (RectTransform)label.transform;
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(width + slack, height); // 열 너비에 여유 (hud.rocketCellSlack: 반올림 오차로 글자 끝이 잘리지 않게)
        }
    }
}
