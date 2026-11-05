using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectMeteor
{
    /// <summary>
    /// 전역 상태 패널 (2차 10단계): 화면 우상단, 웨이브 패널 바로 아래. 흩어져 있던 정보를 한 구역에 모았다.
    ///   1줄  현재 있는 천체 (우주선을 조종 중이면 우주선에서 가장 가까운 천체 - 그때 플레이어는 어느 천체에도 서 있지 않다. 3차 2단계)
    ///   2줄  낙하 허용 구역의 현재 반경 / 행성 전체 반경 (최대에 이르면 '행성 전체')
    ///   3줄  탐지 운석 수 / 전체 비행 중 운석 수
    ///   4줄~ 보호막 (지어진 보호막이 없으면 숨김): 요약 한 줄 + 재가동 중인 보호막의 이름과 남은 시간(최대 <see cref="HudConfig.shieldListMaxLines"/> 줄) + '외 k기'
    ///
    /// <b>갱신 규칙</b>: 줄마다 '화면에 보이는 정수'(미터 · 개수 · 초 · 10분의 1초)를 키로 들고, 키가 바뀐 줄만 문자열을 새로 만들어 넣는다 -
    /// 값이 천천히 변해도(낙하 반경은 초당 약 3.4m 씩 커진다) 정수가 그대로인 프레임에는 문자열 할당이 없다. 보호막 재가동 남은 시간은 1초 단위로 바뀐다.
    /// 목록 정렬 · 개수 집계는 재사용하는 목록으로 하므로 정상 상태 프레임의 힙 할당은 0 바이트다 (<c>HudAllocationPlayTests</c> 가 잰다).
    ///
    /// <b>가로</b>: 패널은 가장 긴 줄의 글자를 잰 너비에 맞춰 <c>hud.statusPanelWidth</c> ~ <c>hud.statusPanelMaxWidth</c> 사이에서 늘고 줄어든다 (오른쪽 끝 고정, 왼쪽으로 자란다).
    /// 보호막이 없으면 가장 긴 줄이 낙하 구역 줄(약 520px)이라 최소 너비이고, 보호막 요약에 가동 · 재가동 · 무전력 · 가장 낮은 체력이 다 들어가면 약 750px 가 된다.
    /// 글자 너비는 <b>글자가 바뀐 줄만</b> 그때 한 번 잰다(줄마다 너비를 들고 있고 패널 가로 = 보이는 줄의 가장 큰 값). 맑은 고딕의 숫자는 너비가 조금씩 달라서(1 과 8 이 다르다)
    /// 글자 길이가 같아도 다시 재야 가장 긴 줄이 패널 밖으로 나가지 않는다. 내용이 그대로인 프레임에는 재지 않는다.
    /// </summary>
    public sealed class HudStatusPanel
    {
        static readonly Color DetectedColor = new Color(1f, 0.82f, 0.30f, 1f); // 탐지 운석 마커와 같은 색

        const int RowLocation = 0, RowZone = 1, RowDetection = 2, RowShieldSummary = 3, RowShieldFirstLine = 4;

        readonly GameManager gm;
        readonly HudConfig cfg;
        readonly RectTransform root;
        readonly Text[] rows;
        // 9차 3단계: 현재 천체 줄(0번) 오른쪽 끝에 같은 줄로 놓이는 플레이어 위도 · 경도 상자 (행성이 아니면 천체 이름). 새 줄 · 새 패널이 아니라 기존 줄 구조를 건드리지 않는다.
        readonly Text coordinates;
        float coordinatesWidth;
        bool coordinatesShown, coordinatesHas, coordinatesNamed;
        int coordinatesLatitude, coordinatesLongitude;
        CelestialBody coordinatesBody;

        // 줄별 키 (바뀔 때만 문자열을 만든다)
        bool locationValid;
        CelestialBody locationBody;
        int zoneMeters = -1, zoneMax = -1;
        bool zoneEntire;
        int detectionDetected = -1, detectionTotal = -1;
        int[] shieldKey, shieldLastKey;
        bool shieldKeyValid;
        int shieldRowCount;
        int visibleRows = -1;
        float panelWidth;
        bool widthDirty = true;
        float[] rowWidth;
        readonly Canvas canvas;
        float lastScale = -1f;

        readonly List<ShieldGenerator> restartList = new List<ShieldGenerator>();
        readonly List<int> restartSeconds = new List<int>();

        /// <summary>패널 사각형 (RectTransform)</summary>
        public RectTransform Rect => root;

        /// <summary>패널이 켜져 있는가</summary>
        public bool Shown => root != null && root.gameObject.activeSelf;

        /// <summary>줄 i 의 글자 (보이지 않는 줄도 마지막 내용이 남아 있다)</summary>
        public string RowText(int index) => rows[index].text;

        /// <summary>줄 i 의 글자 상자 (테스트가 글자 너비를 재는 데 쓴다)</summary>
        public Text RowLabel(int index) => rows[index];

        /// <summary>지금 패널 가로 (px): 가장 긴 줄의 글자 너비에 맞춘 값, <c>statusPanelWidth</c> ~ <c>statusPanelMaxWidth</c></summary>
        public float PanelWidth => panelWidth;

        /// <summary>줄 상자 개수 (고정 3 + 보호막 요약 1 + 재가동 목록 N + 외 k기 1)</summary>
        public int RowCapacity => rows.Length;

        /// <summary>지금 보이는 줄 수</summary>
        public int VisibleRowCount => Mathf.Max(0, visibleRows);

        public string LocationContent => rows[RowLocation].text;

        /// <summary>위도 · 경도 상자의 글자: 행성 위면 "위도 12.34°  경도 -56.78°", 다른 천체면 그 이름. 보이지 않을 때도 마지막 글자가 남아 있다.</summary>
        public string CoordinatesContent => coordinates.text;
        public bool CoordinatesShown => coordinatesShown;
        public Text CoordinatesLabel => coordinates;
        /// <summary>위도 · 경도 상자의 문자열을 새로 만든 횟수 (관찰용: 표시 단위 0.01도가 바뀔 때만 올라간다). 현재 천체 줄의 쓰기 횟수(<see cref="LocationWriteCount"/>)와 따로 센다.</summary>
        public int CoordinateWriteCount { get; private set; }
        public string ZoneContent => rows[RowZone].text;
        public string DetectionContent => rows[RowDetection].text;

        /// <summary>보호막 줄들(요약 + 재가동 목록 + 외 k기)을 줄바꿈으로 이은 글자. 보호막이 없으면 빈 문자열</summary>
        public string ShieldContent
        {
            get
            {
                if (shieldRowCount <= 0) return string.Empty;
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < shieldRowCount; i++)
                {
                    if (i > 0) sb.Append('\n');
                    sb.Append(rows[RowShieldSummary + i].text);
                }
                return sb.ToString();
            }
        }

        /// <summary>지금 보이는 보호막 줄 수 (0 = 보호막 줄이 통째로 숨어 있다)</summary>
        public int ShieldRowCount => shieldRowCount;

        /// <summary>문자열을 새로 만든 횟수 (관찰용: 내용이 그대로인 프레임에 올라가지 않아야 한다). 줄 묶음별 횟수는 아래 속성들, 이 값은 그 합이다.</summary>
        public int TextWriteCount => LocationWriteCount + ZoneWriteCount + DetectionWriteCount + ShieldWriteCount;

        /// <summary>줄 묶음별로 문자열을 새로 만든 횟수 (관찰용): 현재 천체 줄 / 낙하 구역 줄 / 탐지 운석 줄 / 보호막 줄 전체(요약 + 목록 + 외 k기를 한 번에)</summary>
        public int LocationWriteCount { get; private set; }
        public int ZoneWriteCount { get; private set; }
        public int DetectionWriteCount { get; private set; }
        public int ShieldWriteCount { get; private set; }

        public HudStatusPanel(GameManager manager, Transform canvasRoot)
        {
            gm = manager;
            cfg = manager.Config.hud;
            int capacity = HudLayout.StatusMaxRows(cfg);
            canvas = canvasRoot.GetComponent<Canvas>();
            panelWidth = cfg.statusPanelWidth;
            // 바탕은 다른 패널(알파 0.55)보다 진하다 (hud.statusBackgroundAlpha): 이 패널은 탐지 운석 마커가 그려지는 하늘 위쪽을 덮으므로 마커 글자가 비쳐 줄 글자와 겹쳐 보이지 않게 한다
            root = UiKit.Panel(canvasRoot, "Status", HudLayout.Status(cfg, HudLayout.StatusFixedRows, panelWidth), new Color(0.02f, 0.05f, 0.09f, cfg.statusBackgroundAlpha));
            rows = new Text[capacity];
            rowWidth = new float[capacity];
            for (int i = 0; i < capacity; i++)
            {
                rows[i] = UiKit.Label(root, "StatusRow" + i, cfg.statusFontSize, TextAnchor.MiddleLeft, UiKit.TextMain,
                    cfg.statusSidePadding * 0.5f, cfg.statusPadding + i * cfg.statusRowHeight, panelWidth - cfg.statusSidePadding, cfg.statusRowHeight);
                rows[i].gameObject.SetActive(i < HudLayout.StatusFixedRows);
            }
            coordinates = UiKit.Label(root, "StatusCoordinates", cfg.statusFontSize, TextAnchor.MiddleRight, UiKit.Accent,
                cfg.statusSidePadding * 0.5f, cfg.statusPadding + RowLocation * cfg.statusRowHeight, panelWidth - cfg.statusSidePadding, cfg.statusRowHeight);
            coordinates.gameObject.SetActive(false);
            ApplyVisibleRows(HudLayout.StatusFixedRows);
        }

        /// <summary>한 프레임 갱신. pilotedShip = 조종 중인 우주선(아니면 null): 1줄이 그 우주선에서 가장 가까운 천체를 보여 준다 (3차 2단계).</summary>
        public void Refresh(Spaceship pilotedShip)
        {
            // 창 크기가 바뀌어 캔버스 배율이 달라지면 글자 너비(글꼴 픽셀 반올림)가 조금 달라지므로 보이는 줄을 다시 잰다
            float scale = canvas != null ? canvas.scaleFactor : 1f;
            if (!Mathf.Approximately(scale, lastScale))
            {
                lastScale = scale;
                for (int i = 0; i < rows.Length; i++) rowWidth[i] = rows[i].preferredWidth;
                if (coordinatesShown) coordinatesWidth = coordinates.preferredWidth;
                widthDirty = true;
            }

            RefreshLocation(pilotedShip);
            RefreshCoordinates();
            RefreshZone();
            RefreshDetection();
            RefreshShields();
            ApplyVisibleRows(HudLayout.StatusFixedRows + shieldRowCount);
            if (widthDirty) FitWidth();
        }

        /// <summary>줄 index 의 글자를 바꾸고 그 줄의 글자 너비를 잰다 (글자가 바뀐 줄만). 패널 가로는 이 값들의 최대에 맞춘다.</summary>
        void SetText(int index, string value)
        {
            rows[index].text = value;
            rowWidth[index] = rows[index].preferredWidth;
            widthDirty = true;
        }

        /// <summary>보이는 줄 중 가장 긴 글자 너비에 패널 가로를 맞춘다 (<see cref="HudLayout.StatusWidth"/>)</summary>
        void FitWidth()
        {
            widthDirty = false;
            float widest = 0f;
            for (int i = 0; i < visibleRows && i < rows.Length; i++)
            {
                float needed = rowWidth[i];
                // 0번 줄은 오른쪽 끝에 위도 · 경도 상자가 같이 앉는다: 두 글자와 그 사이 간격(좌우 여백 값)이 한 줄에 들어가야 한다
                if (i == RowLocation && coordinatesShown) needed += coordinatesWidth + cfg.statusSidePadding;
                widest = Mathf.Max(widest, needed);
            }
            float width = HudLayout.StatusWidth(cfg, widest);
            if (Mathf.Abs(width - panelWidth) < 0.5f) return;
            panelWidth = width;
            root.sizeDelta = new Vector2(panelWidth, HudLayout.StatusHeight(cfg, visibleRows));
            for (int i = 0; i < rows.Length; i++) ((RectTransform)rows[i].transform).sizeDelta = new Vector2(panelWidth - cfg.statusSidePadding, cfg.statusRowHeight);
            ((RectTransform)coordinates.transform).sizeDelta = new Vector2(panelWidth - cfg.statusSidePadding, cfg.statusRowHeight);
        }

        // ── 현재 천체 줄 오른쪽: 플레이어 위도 · 경도 (9차 3단계) ───────────────

        /// <summary>
        /// 플레이어(조종 중이면 우주선)가 행성 위에 있으면 위도 · 경도(핵 목표 미리보기와 같은 기준: <see cref="MapMath.LatitudeLongitude"/>), 다른 천체면 그 천체 이름, 플레이어가 없으면(죽음 · 게임 끝) 숨는다.
        /// 화면에 보이는 100분의 1 도 정수가 바뀔 때만 문자열을 만든다 - 반올림 경계에서 깜박이지 않게 0.6 단위 히스테리시스(<see cref="HudText.StableCentiDegrees"/>)를 쓴다.
        /// </summary>
        void RefreshCoordinates()
        {
            Planet planet = gm.Planet;
            bool show = false, onPlanet = false;
            float latitude = 0f, longitude = 0f;
            CelestialBody frame = null;
            if (gm.TryGetMapObserver(out MapObserver observer) && observer.FrameBody != null)
            {
                show = true; frame = observer.FrameBody;
                onPlanet = planet != null && frame == planet && CoordinateMath.TryBodyCoordinates(observer.Position, planet.CenterExact, planet.transform.rotation, planet.Axis, out latitude, out longitude);
            }
            if (!show)
            {
                if (coordinatesShown)
                {
                    coordinates.gameObject.SetActive(false);
                    coordinatesShown = false; coordinatesHas = false; coordinatesBody = null; coordinatesWidth = 0f; widthDirty = true;
                }
                return;
            }
            if (onPlanet)
            {
                bool reuse = coordinatesHas && !coordinatesNamed;
                int la = HudText.StableCentiDegrees(latitude, reuse, coordinatesLatitude, false);
                int lo = HudText.StableCentiDegrees(longitude, reuse, coordinatesLongitude, true);
                if (reuse && coordinatesShown && la == coordinatesLatitude && lo == coordinatesLongitude) return;
                coordinatesHas = true; coordinatesNamed = false; coordinatesLatitude = la; coordinatesLongitude = lo;
                WriteCoordinates(HudText.Coordinates(la, lo), UiKit.Accent);
            }
            else
            {
                if (coordinatesHas && coordinatesNamed && coordinatesShown && coordinatesBody == frame) return;
                coordinatesHas = true; coordinatesNamed = true; coordinatesBody = frame;
                WriteCoordinates(string.IsNullOrEmpty(frame.DisplayName) ? HudText.NoBodyName : frame.DisplayName, UiKit.Dim);
            }
        }

        void WriteCoordinates(string text, Color color)
        {
            coordinates.text = text;
            coordinates.color = color;
            coordinatesWidth = coordinates.preferredWidth;
            if (!coordinatesShown) { coordinates.gameObject.SetActive(true); coordinatesShown = true; }
            widthDirty = true;
            CoordinateWriteCount++;
        }

        // ── 1줄: 현재 있는 천체 ─────────────────────────────────

        /// <summary>
        /// 현재 있는 천체: 걷고 있으면 플레이어가 서 있는 천체, 우주선을 조종 중이면 우주선에서 가장 가까운 천체 (탑승 중에는 플레이어가 어느 천체에도 서 있지 않아 <c>PlayerController.CurrentBody</c> 가 null 이다).
        /// 천체가 바뀔 때만 문자열을 만든다.
        /// </summary>
        void RefreshLocation(Spaceship pilotedShip)
        {
            CelestialBody body;
            if (pilotedShip != null)
            {
                body = pilotedShip.NearestBody;
            }
            else
            {
                PlayerController player = gm.Player;
                body = player != null ? player.CurrentBody : null;
            }
            if (locationValid && locationBody == body) return;
            locationValid = true;
            locationBody = body;
            SetText(RowLocation, HudText.Location(body != null ? body.DisplayName : null));
            LocationWriteCount++;
        }

        // ── 2줄: 낙하 허용 구역 ─────────────────────────────────

        void RefreshZone()
        {
            DropZone zone = gm.DropZone;
            if (zone == null) return;
            double playTime = gm.PlayTime;
            int meters = HudText.Meters(zone.RadiusAt(playTime));
            int max = HudText.Meters(zone.MaxRadius);
            bool entire = zone.HalfAngleRadAt(playTime) >= Math.PI;
            if (meters == zoneMeters && max == zoneMax && entire == zoneEntire) return;
            zoneMeters = meters;
            zoneMax = max;
            zoneEntire = entire;
            SetText(RowZone, HudText.DropZone(meters, max, entire));
            ZoneWriteCount++;
        }

        // ── 3줄: 탐지 운석 ──────────────────────────────────────

        void RefreshDetection()
        {
            int detected = 0, total = 0;
            DetectionSystem detection = gm.Detection;
            if (detection != null) detection.CountForHud(out detected, out total);
            if (detected == detectionDetected && total == detectionTotal) return;
            detectionDetected = detected;
            detectionTotal = total;
            Text label = rows[RowDetection];
            SetText(RowDetection, HudText.Detection(detected, total));
            label.color = detected > 0 ? DetectedColor : UiKit.TextMain;
            DetectionWriteCount++;
        }

        // ── 4줄~: 보호막 ────────────────────────────────────────

        void RefreshShields()
        {
            // 줄 상자는 만들 때의 설정 값으로 정해진다 (재가동 목록 N + 요약 1 + 외 k기 1 + 고정 3)
            int listMax = Mathf.Clamp(cfg.ShieldListLines, 0, rows.Length - RowShieldFirstLine - 1);
            IReadOnlyList<ShieldGenerator> generators = ShieldGenerator.Generators;

            int active = 0, restarting = 0, noPower = 0;
            float lowest = 1f;
            restartList.Clear();
            restartSeconds.Clear();
            for (int i = 0; i < generators.Count; i++)
            {
                ShieldGenerator g = generators[i];
                if (g == null || g.IsDestroyed) continue;
                float efficiency = g.Efficiency;
                if (efficiency <= 0f)
                {
                    noPower++;                      // 전력이 없어 돔이 꺼져 있다 (체력 0 으로 꺼져 재가동을 기다리는 중이어도 카운트다운이 멈춰 있으니 여기에 센다)
                }
                else if (g.IsOffline)
                {
                    restarting++;                   // 재가동 카운트다운 중: 실제 남은 시간 = 효율 100% 기준 남은 초 / 효율
                    int seconds = Mathf.Max(0, Mathf.CeilToInt(g.RestartRemaining / efficiency - 1e-4f));
                    int at = restartList.Count;     // 남은 시간이 짧은 순서로 끼워 넣는다 (같으면 먼저 지은 것이 앞)
                    while (at > 0 && restartSeconds[at - 1] > seconds) at--;
                    restartList.Insert(at, g);
                    restartSeconds.Insert(at, seconds);
                }
                else
                {
                    active++;
                    lowest = Mathf.Min(lowest, g.HealthRatio);
                }
            }

            int lines = Mathf.Min(listMax, restarting);
            int overflow = restarting - lines;
            int earliest = restarting > 0 ? restartSeconds[0] : 0;
            int lowestPercent = active > 0 ? (int)Math.Floor(lowest * 100.0 + 0.5) : 0;

            int keyLength = 7 + 2 * listMax;
            if (shieldKey == null || shieldKey.Length != keyLength)
            {
                shieldKey = new int[keyLength];
                shieldLastKey = new int[keyLength];
                shieldKeyValid = false;
            }
            shieldKey[0] = active;
            shieldKey[1] = restarting;
            shieldKey[2] = noPower;
            shieldKey[3] = lowestPercent;
            shieldKey[4] = earliest;
            shieldKey[5] = lines;
            shieldKey[6] = overflow;
            for (int i = 0; i < listMax; i++)
            {
                shieldKey[7 + 2 * i] = i < lines ? restartList[i].NodeId : 0;
                shieldKey[8 + 2 * i] = i < lines ? restartSeconds[i] : 0;
            }
            if (shieldKeyValid && SameKey(shieldKey, shieldLastKey)) return;
            int[] swap = shieldLastKey;
            shieldLastKey = shieldKey;
            shieldKey = swap;
            shieldKeyValid = true;

            int total = active + restarting + noPower;
            if (total == 0)
            {
                shieldRowCount = 0;
                return;
            }

            Text summary = rows[RowShieldSummary];
            SetText(RowShieldSummary, HudText.ShieldSummary(active, restarting, noPower, lowestPercent, earliest));
            summary.color = restarting + noPower > 0 ? UiKit.Warn : UiKit.Good;
            for (int i = 0; i < lines; i++)
            {
                ShieldGenerator g = restartList[i];
                Text line = rows[RowShieldFirstLine + i];
                string bodyName = g.Body != null ? g.Body.DisplayName : null;
                SetText(RowShieldFirstLine + i, HudText.ShieldRestartLine(HudText.ShieldName(bodyName, NumberOnBody(g, generators)), restartSeconds[i]));
                line.color = UiKit.Warn;
            }
            int count = 1 + lines;
            if (overflow > 0)
            {
                Text more = rows[RowShieldFirstLine + lines];
                SetText(RowShieldFirstLine + lines, HudText.ShieldOverflowLine(overflow));
                more.color = UiKit.Warn;
                count++;
            }
            shieldRowCount = count;
            ShieldWriteCount++;
        }

        static bool SameKey(int[] a, int[] b)
        {
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }

        /// <summary>g 가 속한 천체 위에서 몇 번째로 지은 보호막인가 (살아 있는 것만 지은 순서로 센다, 1부터)</summary>
        static int NumberOnBody(ShieldGenerator g, IReadOnlyList<ShieldGenerator> generators)
        {
            int n = 0;
            CelestialBody body = g.Body;
            for (int i = 0; i < generators.Count; i++)
            {
                ShieldGenerator other = generators[i];
                if (other == null || other.IsDestroyed || other.Body != body) continue;
                n++;
                if (other == g) return n;
            }
            return Mathf.Max(1, n);
        }

        /// <summary>보이는 줄 수에 맞춰 줄 상자를 켜고 끄고 패널 세로를 맞춘다 (바뀔 때만)</summary>
        void ApplyVisibleRows(int count)
        {
            if (count == visibleRows) return;
            visibleRows = count;
            widthDirty = true;
            for (int i = HudLayout.StatusFixedRows; i < rows.Length; i++)
            {
                bool on = i < count;
                if (rows[i].gameObject.activeSelf != on) rows[i].gameObject.SetActive(on);
            }
            root.sizeDelta = new Vector2(panelWidth, HudLayout.StatusHeight(cfg, count));
        }
    }
}
