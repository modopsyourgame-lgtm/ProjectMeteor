using UnityEngine;
using UnityEngine.UI;

namespace ProjectMeteor
{
    /// <summary>
    /// 우주선 계기 패널 (3차 2단계): 우주선을 직접 조종하는 동안에만 화면 우하단에 뜨는 작은 패널 (<see cref="HudView"/> 가 만들고 매 프레임 <see cref="Refresh"/> 한다. 일반 클래스).
    ///   1줄  지표 기준 상대 속도와 기체 체력
    ///   2줄  천체, 고도, 고도 유지 상태, 수직 추력 키
    ///   3줄  현재 자세와 속도의 접지 판정 (<see cref="LandingReadiness"/>)
    ///   4줄  보조 장치       "감속 보조 켜짐 [X]   수평 보정 꺼짐 [H]"
    ///   5줄  Space 명령. 착륙 중에는 이륙과 E 하차를, 비행 중에는 자동착륙 가능 여부를 표시한다.
    /// 위치는 알림 줄 위다 (<see cref="HudLayout.ShipPanel(HudConfig, int, float)"/>: 우하단 모서리는 좁은 화면에서 안내 · 알림 줄과 겹친다). 위쪽 끝이 고정이라 하차 줄이 생기고 사라져도 나머지 줄은 제자리에 머문다.
    ///
    /// <b>갱신 규칙</b> (상태 패널 <see cref="HudStatusPanel"/> 과 같다): 줄마다 '화면에 보이는 정수'(m/s · m · 도 · 켜짐/꺼짐)를 키로 들고 키가 바뀐 줄만 문자열을 새로 만든다.
    /// 착륙 줄은 문구에 쓰이는 숫자만 키에 넣으므로(<see cref="HudText.ShipLandingNumbers"/>) 멀다 · 가능일 때는 경사 · 속도가 변해도 문자열을 만들지 않는다.
    /// 값이 그대로인 프레임(착륙해 있거나 한 프레임 안에서 다시 갱신)에는 문자열 할당이 없다 (<c>HudAllocationPlayTests</c> 가 잰다). 조종 중이 아니면 패널이 꺼져 있고 갱신은 아무것도 하지 않는다.
    ///
    /// <b>가로</b>: 가장 긴 줄의 글자를 잰 너비에 맞춰 <see cref="HudLayout.ShipPanelWidth"/> ~ <see cref="HudLayout.ShipPanelMaxWidth"/> 사이에서 늘고 줄어든다 (오른쪽 끝 고정, 왼쪽으로 자란다).
    /// 보통은 감속 보조 줄(약 390px)이 가장 길어 최소 가로이고, 글꼴이 더 넓어 줄이 패널을 넘을 때만 넓어진다. 글자 너비는 글자가 바뀐 줄만 그때 한 번 잰다.
    /// 줄 높이 · 여백 · 글자 크기는 상태 패널과 같은 <c>hud.status*</c> 설정 값이다.
    /// </summary>
    public sealed class HudShipPanel
    {
        /// <summary>줄 번호 (위에서 아래로). 하차 줄(<see cref="RowDisembark"/>)은 착륙해 있을 때만 보인다.</summary>
        public const int RowSpeed = 0, RowAltitude = 1, RowLanding = 2, RowAssist = 3, RowDisembark = 4;

        readonly GameManager gm;
        readonly HudConfig cfg;
        readonly Canvas canvas;
        readonly RectTransform root;
        readonly Text[] rows;
        readonly float[] rowWidth;

        // 줄별 키 (바뀔 때만 문자열을 만든다)
        int speedKey = int.MinValue;
        int hpKey = -1, maxHpKey = -1, holdKey = -1, commandKey = -1;
        string commandBlock;
        int altitudeBodyKey = int.MinValue, altitudeKey = int.MinValue;
        int landingKey = -1, landingTiltKey, landingSpeedKey, landingLimitTiltKey, landingLimitSpeedKey;
        int assistKey = -1;
        int visibleRows = -1;
        float panelWidth;
        bool widthDirty = true;
        float lastScale = -1f;

        /// <summary>패널 사각형 (RectTransform)</summary>
        public RectTransform Rect => root;

        /// <summary>패널이 켜져 있는가 (조종 중에만 켜진다)</summary>
        public bool Shown => root != null && root.gameObject.activeSelf;

        /// <summary>줄 i 의 글자 (보이지 않는 줄도 마지막 내용이 남아 있다)</summary>
        public string RowText(int index) => rows[index].text;

        /// <summary>줄 i 의 글자 상자 (테스트가 색 · 글자 너비를 읽는다)</summary>
        public Text RowLabel(int index) => rows[index];

        /// <summary>줄 상자 개수 (<see cref="HudLayout.ShipPanelRows"/>)</summary>
        public int RowCapacity => rows.Length;

        /// <summary>계기 4줄과 현재 상태에 맞는 Space 명령 1줄</summary>
        public int VisibleRowCount => Mathf.Max(0, visibleRows);

        /// <summary>지금 패널 가로 (px): 가장 긴 줄의 글자 너비에 맞춘 값, <see cref="HudLayout.ShipPanelWidth"/> ~ <see cref="HudLayout.ShipPanelMaxWidth"/></summary>
        public float PanelWidth => panelWidth;

        public string SpeedContent => rows[RowSpeed].text;
        public string AltitudeContent => rows[RowAltitude].text;
        public string LandingContent => rows[RowLanding].text;
        public string AssistContent => rows[RowAssist].text;

        /// <summary>하차 줄의 글자. 줄이 보이지 않으면(날고 있을 때) 빈 문자열</summary>
        public string DisembarkContent => commandKey == 0 ? HudText.ShipDisembark : string.Empty;
        public string CommandContent => rows[RowDisembark].text;

        /// <summary>패널에 보이는 글자 전체 (보이는 줄을 줄바꿈으로 이은 것). 패널이 꺼져 있으면 빈 문자열</summary>
        public string Content
        {
            get
            {
                if (!Shown) return string.Empty;
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < visibleRows && i < rows.Length; i++)
                {
                    if (i > 0) sb.Append('\n');
                    sb.Append(rows[i].text);
                }
                return sb.ToString();
            }
        }

        /// <summary>문자열을 새로 만든 횟수 (관찰용: 내용이 그대로인 프레임에 올라가지 않아야 한다). 줄별 횟수는 아래 속성들, 이 값은 그 합이다. 하차 줄은 고정 문구라 세지 않는다.</summary>
        public int TextWriteCount => SpeedWriteCount + AltitudeWriteCount + LandingWriteCount + AssistWriteCount + CommandWriteCount;

        public int SpeedWriteCount { get; private set; }
        public int AltitudeWriteCount { get; private set; }
        public int LandingWriteCount { get; private set; }
        public int AssistWriteCount { get; private set; }
        public int CommandWriteCount { get; private set; }

        public HudShipPanel(GameManager manager, Transform canvasRoot)
        {
            gm = manager;
            cfg = manager.Config.hud;
            canvas = canvasRoot.GetComponent<Canvas>();
            panelWidth = HudLayout.ShipPanelWidth;
            // 바탕은 다른 패널과 같은 반투명 (조종 중에는 뒤로 우주가 비친다). 처음에는 꺼 둔다.
            root = UiKit.Panel(canvasRoot, "ShipPanel", HudLayout.ShipPanel(cfg, HudLayout.ShipPanelFixedRows, panelWidth), UiKit.PanelColor);
            rows = new Text[HudLayout.ShipPanelRows];
            rowWidth = new float[HudLayout.ShipPanelRows];
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i] = UiKit.Label(root, "ShipRow" + i, cfg.statusFontSize, TextAnchor.MiddleLeft, UiKit.TextMain,
                    cfg.statusSidePadding * 0.5f, cfg.statusPadding + i * cfg.statusRowHeight, panelWidth - cfg.statusSidePadding, cfg.statusRowHeight);
            }
            rows[RowDisembark].color = UiKit.Accent;
            ApplyVisibleRows(HudLayout.ShipPanelFixedRows);
            root.gameObject.SetActive(false);
        }

        /// <summary>
        /// 한 프레임 갱신. ship = 조종 중인 우주선 (조종 중이 아니면 null -> 패널을 끈다). 우주선의 읽기 전용 값(속도 · 천체 · 고도 · 착륙 가능 여부 · 보조 장치 · 착륙 상태)만 읽는다.
        /// </summary>
        public void Refresh(Spaceship ship)
        {
            bool show = ship != null;
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            if (!show) return;

            // 창 크기가 바뀌어 캔버스 배율이 달라지면 글자 너비(글꼴 픽셀 반올림)가 조금 달라지므로 줄 너비를 다시 잰다
            float scale = canvas != null ? canvas.scaleFactor : 1f;
            if (!Mathf.Approximately(scale, lastScale))
            {
                lastScale = scale;
                for (int i = 0; i < rows.Length; i++) rowWidth[i] = rows[i].preferredWidth;
                widthDirty = true;
            }

            RefreshSpeed(ship);
            RefreshAltitude(ship);
            RefreshLanding(ship);
            RefreshAssist(ship);
            RefreshCommand(ship);
            ApplyVisibleRows(HudLayout.ShipPanelRows);
            if (widthDirty) FitWidth();
        }

        /// <summary>줄 index 의 글자를 바꾸고 그 줄의 글자 너비를 잰다 (글자가 바뀐 줄만). 패널 가로는 이 값들의 최대에 맞춘다.</summary>
        void SetText(int index, string value)
        {
            rows[index].text = value;
            rowWidth[index] = rows[index].preferredWidth;
            widthDirty = true;
        }

        /// <summary>보이는 줄 중 가장 긴 글자 너비에 패널 가로를 맞춘다 (<see cref="HudLayout.ShipPanelWidthFor"/>)</summary>
        void FitWidth()
        {
            widthDirty = false;
            float widest = 0f;
            for (int i = 0; i < visibleRows && i < rows.Length; i++) widest = Mathf.Max(widest, rowWidth[i]);
            float width = HudLayout.ShipPanelWidthFor(cfg, widest);
            if (Mathf.Abs(width - panelWidth) < 0.5f) return;
            panelWidth = width;
            root.sizeDelta = new Vector2(panelWidth, HudLayout.ShipPanelHeight(cfg, visibleRows));
            for (int i = 0; i < rows.Length; i++) ((RectTransform)rows[i].transform).sizeDelta = new Vector2(panelWidth - cfg.statusSidePadding, cfg.statusRowHeight);
        }

        /// <summary>보이는 줄 수에 맞춰 하차 줄을 켜고 끄고 패널 세로를 맞춘다 (바뀔 때만). 위쪽 끝이 고정이라 아래 끝만 움직인다.</summary>
        void ApplyVisibleRows(int count)
        {
            if (count == visibleRows) return;
            visibleRows = count;
            widthDirty = true;
            for (int i = HudLayout.ShipPanelFixedRows; i < rows.Length; i++)
            {
                bool on = i < count;
                if (rows[i].gameObject.activeSelf == on) continue;
                rows[i].gameObject.SetActive(on);
                if (on) rowWidth[i] = rows[i].preferredWidth;   // 켜진 줄은 켜진 채로 다시 잰다 (꺼진 줄의 너비는 캔버스 배율을 모른다)
            }
            root.sizeDelta = new Vector2(panelWidth, HudLayout.ShipPanelHeight(cfg, count));
        }

        // ── 1줄: 속도 ───────────────────────────────────────────

        void RefreshSpeed(Spaceship ship)
        {
            int speed = HudText.Whole(ship.RelativeSpeed);
            int hp = Mathf.CeilToInt(ship.HitPoints), maxHp = Mathf.CeilToInt(ship.MaxHitPoints);
            if (speed == speedKey && hp == hpKey && maxHp == maxHpKey) return;
            speedKey = speed; hpKey = hp; maxHpKey = maxHp;
            SetText(RowSpeed, HudText.ShipSpeed(speed) + "   체력 " + hp + "/" + maxHp);
            SpeedWriteCount++;
        }

        // ── 2줄: 가장 가까운 천체와 고도 ───────────────────────

        void RefreshAltitude(Spaceship ship)
        {
            CelestialBody body = ship.NearestBody;
            int bodyId = body != null ? body.GetInstanceID() : 0;
            int altitude = body != null ? HudText.Whole(ship.Altitude) : 0;
            int hold = ship.AltitudeHoldOn ? 1 : 0;   // 9차 6단계: 순간 상태(IsAltitudeHolding)가 아니라 플레이어 옵션을 보인다 (C 키 · 설정)
            if (bodyId == altitudeBodyKey && altitude == altitudeKey && hold == holdKey) return;
            altitudeBodyKey = bodyId; holdKey = hold;
            altitudeKey = altitude;
            SetText(RowAltitude, HudText.ShipAltitude(body != null ? body.DisplayName : null, altitude) +
                "   " + HudText.ShipAltitudeHold(hold == 1) + "   [R/F] 상하");
            AltitudeWriteCount++;
        }

        // ── 3줄: 착륙 가능 여부 ─────────────────────────────────

        void RefreshCommand(Spaceship ship)
        {
            int key = ship.IsLanded ? 0 : ship.IsAutoLanding ? 1 : ship.CanStartAutoLanding ? 2 : 3;
            string reason = key == 3 ? ship.AutoLandingBlockReason : string.Empty;
            if (key == commandKey && reason == commandBlock) return;
            commandKey = key; commandBlock = reason;
            string command = key == 0 ? "[Space] 이륙   " + HudText.ShipDisembark :
                key == 1 ? "자동 착륙 중" : key == 2 ? "[Space] 자동 착륙" : "[Space] 착륙 불가 · " + reason;
            SetText(RowDisembark, command);
            rows[RowDisembark].color = key == 3 ? UiKit.Warn : UiKit.Accent;
            CommandWriteCount++;
        }

        void RefreshLanding(Spaceship ship)
        {
            SpaceshipConfig c = gm.Config.spaceship;
            LandingReadiness readiness = ship.Readiness;
            HudText.ShipLandingNumbers(readiness, ship.TiltDeg, ship.RelativeSpeed, c.landingMaxTiltDeg, c.landingMaxSpeed,
                out int tilt, out int speed, out int limitTilt, out int limitSpeed);
            int key = (int)readiness;
            if (key == landingKey && tilt == landingTiltKey && speed == landingSpeedKey && limitTilt == landingLimitTiltKey && limitSpeed == landingLimitSpeedKey) return;
            landingKey = key;
            landingTiltKey = tilt;
            landingSpeedKey = speed;
            landingLimitTiltKey = limitTilt;
            landingLimitSpeedKey = limitSpeed;
            Text label = rows[RowLanding];
            SetText(RowLanding, HudText.ShipLanding(readiness, tilt, speed, limitTilt, limitSpeed));
            label.color = LandingColor(readiness);
            LandingWriteCount++;
        }

        /// <summary>착륙 줄의 색: 가능 = 초록, 불가(경사 · 속도) = 경고색, 멀다 = 흐린 글자</summary>
        public static Color LandingColor(LandingReadiness readiness)
        {
            switch (readiness)
            {
                case LandingReadiness.Ready:
                    return UiKit.Good;
                case LandingReadiness.TooTilted:
                case LandingReadiness.TooFast:
                case LandingReadiness.TiltedAndFast:
                    return UiKit.Warn;
                default:
                    return UiKit.Dim;
            }
        }

        // ── 4줄: 보조 장치 ──────────────────────────────────────

        void RefreshAssist(Spaceship ship)
        {
            int key = (ship.AssistOn ? 1 : 0) | (ship.LevelOn ? 2 : 0);
            if (key == assistKey) return;
            assistKey = key;
            SetText(RowAssist, HudText.ShipAssist(ship.AssistOn, ship.LevelOn));
            AssistWriteCount++;
        }
    }
}
