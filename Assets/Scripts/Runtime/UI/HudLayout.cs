using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 앵커 고정 사각형의 명세 (Unity UI 규칙: 앵커 0~1, 피벗 0~1, 위치 = 앵커 기준 오프셋(y 위쪽이 +), 크기 = sizeDelta).
    /// 실제 HUD 는 이 값으로 사각형을 만들고(<see cref="UiKit.Panel(Transform, string, UiBox, Color)"/>), 테스트는 같은 값을 순수 계산으로 캔버스 좌표 사각형으로 바꾼다 -
    /// 화면에 놓이는 것과 검사하는 것이 같은 숫자 한 벌이다.
    /// </summary>
    public readonly struct UiBox
    {
        public readonly Vector2 Anchor;
        public readonly Vector2 Pivot;
        public readonly Vector2 Position;
        public readonly Vector2 Size;

        public UiBox(float anchorX, float anchorY, float pivotX, float pivotY, float x, float y, float width, float height)
        {
            Anchor = new Vector2(anchorX, anchorY);
            Pivot = new Vector2(pivotX, pivotY);
            Position = new Vector2(x, y);
            Size = new Vector2(width, height);
        }

        public UiBox WithSize(Vector2 size) => new UiBox(Anchor.x, Anchor.y, Pivot.x, Pivot.y, Position.x, Position.y, size.x, size.y);

        /// <summary>캔버스 크기 canvas(px) 위에서 이 사각형이 차지하는 영역. 원점은 왼쪽 위, y 는 아래로 늘어난다 (화면을 보는 방향).</summary>
        public Rect ToRect(Vector2 canvas)
        {
            float minX = Anchor.x * canvas.x + Position.x - Pivot.x * Size.x;
            float minYUp = Anchor.y * canvas.y + Position.y - Pivot.y * Size.y;
            return new Rect(minX, canvas.y - (minYUp + Size.y), Size.x, Size.y);
        }
    }

    /// <summary>이름이 붙은 화면 사각형 (캔버스 좌표, 원점 왼쪽 위)</summary>
    public readonly struct NamedRect
    {
        public readonly string Name;
        public readonly Rect Rect;

        public NamedRect(string name, Rect rect)
        {
            Name = name;
            Rect = rect;
        }
    }

    /// <summary>
    /// 전역 HUD 의 화면 배치 (2차 10단계, 순수 계산). 참조 해상도 1920x1080 에서 <c>HudCanvasScaler</c> 가 만드는 캔버스 크기와
    /// 패널 사각형을 계산해, 어떤 해상도에서도 패널이 화면 안에 있고 서로 겹치지 않는지 EditMode 에서 단정한다.
    ///
    /// 배치 표 (캔버스 좌표, 모서리 기준):
    ///   좌상단 TopLeft (자원 · 전력) / 상단 중앙 TopCenter (행성 생명력) / 우상단 TopRight (웨이브) / <b>우상단 그 아래 Status (현재 천체 · 낙하 구역 · 탐지 운석 · 보호막)</b> /
    ///   좌하단 BottomLeft (카메라) / 중앙 Crosshair / 십자선 오른쪽 Target (조준 건물 정보) / 하단 중앙 Prompt · Toast / 좌측 중앙 BuildMenu / <b>우하단 ShipPanel (우주선 계기, 조종 중에만 - 3차 2단계)</b> / 전체 GameOver (전체 덮개).
    /// 조종 중에는 십자선 · 조준 정보 · 건설 메뉴가 숨고 계기 패널이 켜진다. 겹침 검사는 이 모두를 한꺼번에 켠 가장 나쁜 경우로 한다 (무엇이 숨든 안전하다).
    /// </summary>
    public static class HudLayout
    {
        public static readonly Vector2 ReferenceResolution = new Vector2(1920f, 1080f);
        public const float MatchWidthOrHeight = 0.5f;

        /// <summary>16:9보다 넓으면 세로 기준(1): 캔버스 높이를 1080으로 유지한다. 그 밖에는 기존 가로/세로 반반 배율을 보존한다.</summary>
        public static float MatchForScreen(float width, float height)
        {
            return width * ReferenceResolution.y > height * ReferenceResolution.x ? 1f : MatchWidthOrHeight;
        }

        // 이전 단계에서 정한 패널 (HudView 의 상수였던 것을 옮겼다. 값은 그대로)
        public static readonly UiBox TopLeft = new UiBox(0f, 1f, 0f, 1f, 24f, -24f, 460f, 124f);
        public static UiBox TopCenter => PlanetHealth(DefaultMap);
        public static readonly UiBox TopRight = new UiBox(1f, 1f, 1f, 1f, -24f, -24f, 430f, 92f);
        public static readonly UiBox BottomLeft = new UiBox(0f, 0f, 0f, 0f, 24f, 24f, 330f, 52f);
        public static readonly UiBox Vitals = new UiBox(0f, 0f, 0f, 0f, 24f, 84f, 330f, 96f);
        public static readonly UiBox Crosshair = new UiBox(0.5f, 0.5f, 0.5f, 0.5f, 0f, 0f, 32f, 32f);
        public static readonly UiBox Prompt = new UiBox(0.5f, 0f, 0.5f, 0f, 0f, 150f, 900f, 40f);
        public static readonly UiBox Toast = new UiBox(0.5f, 0f, 0.5f, 0f, 0f, 200f, 900f, 44f);
        public const int HotbarViewSlots = 9, StorageViewSlots = 30, StorageColumns = 6;
        public const float InventorySlotSize = 64f, InventorySlotGap = 8f;
        public static readonly UiBox Hotbar = new UiBox(.5f, 0f, .5f, 0f, 0f, 24f, 664f, 88f);
        public static readonly UiBox Inventory = new UiBox(.5f, .5f, .5f, .5f, 0f, -140f, 520f, 440f);
        public static readonly UiBox InventoryToast = new UiBox(.5f, 0f, .5f, 0f, 0f, 120f, 900f, 44f);
        static readonly MapConfig DefaultMap = new MapConfig();
        public static float CompassHeight(MapConfig c) => Mathf.Max(c.compassHeight,
            c.compassTickRowHeight + Mathf.Max(c.compassIconRowHeight,c.iconSize) + c.compassDistanceRowHeight + 2*c.compassRowGap);
        public static UiBox Compass(MapConfig c) => new UiBox(.5f,1f,.5f,1f,0,-c.compassTop,c.compassWidth,CompassHeight(c));
        public static UiBox PlanetHealth(MapConfig c) => new UiBox(.5f,1f,.5f,1f,0,
            -(c.compassTop+CompassHeight(c)+c.compassHealthGap),640,
            2*c.planetHealthPadding+c.planetHealthTextHeight+c.planetHealthBarHeight+c.planetHealthRowGap);

        /// <summary>
        /// 조준 건물 정보 패널 (십자선 오른쪽). 3차 3단계: 모든 건물에 '전선 연결 n/m' 줄이 하나 더 생겨 한 줄(글자 21에서 약 28px)씩 커졌다 -
        /// 보통 470x160 (최대 5줄: 추출기 · 전선 기둥 · 건조소), 포탑 · 미사일 발사대 · 레이저 · 보호막 · 레이더 · 송전탑 · 송수신기는 줄이 많고 길어 540x188 (최대 6줄: 방어시설 · 송수신기).
        /// 큰 패널의 위 끝(1080p 캔버스에서 446)이 상태 패널 최대 줄(보호막 목록 한계 5줄: 아래 끝 440) 아래에 있어야 한다 - 더 키우면 보호막 목록 한계를 다시 정해야 한다.
        /// </summary>
        public static readonly Vector2 TargetSize = new Vector2(470f, 160f);
        public static readonly Vector2 TargetSizeLarge = new Vector2(540f, 188f);
        public static UiBox Target(Vector2 size) => new UiBox(0.5f, 0.5f, 0f, 0.5f, 46f, 0f, size.x, size.y);

        // ── 건설 메뉴 (좌측 중앙) ───────────────────────────────

        /// <summary>건설 메뉴의 도구 수 (5차 2단계: 추출기 2단 · 3단이 [;] ['] 키로 더해졌다). 메뉴 글자 · 키 배열 · 패널 높이가 모두 이 수를 따른다.</summary>
        public const int BuildMenuToolCount = 17;

        /// <summary>건설 메뉴 도구 한 줄에 잡는 세로 (px). 글자(22)의 줄 높이는 약 28px 라 줄마다 약 4px 여유가 있다</summary>
        public const float BuildMenuRowHeight = 32f;

        /// <summary>
        /// 건설 메뉴에서 도구 줄을 뺀 세로 합 (px): 위아래 여백 14 + 머리 · 빈 줄 · 안내(최대 두 줄) · 마지막 줄(우클릭 안내 또는 전선 미리보기 정보) 5줄 x 28.
        /// 가장 긴 상태(전선 도구로 첫 건물을 고른 뒤)는 머리 1 + 도구 17 + 빈 줄 1 + 안내 2 + 정보 2 = 23줄 이다. 정보는 길이와 두 자원 가격을 나눠 쓴다.
        /// </summary>
        public const float BuildMenuFrameHeight = 154f;

        /// <summary>도구 tools 개의 건설 메뉴 세로: 154 + 32 x 도구 수 (14개 602 -> 15개 634 -> 17개 698)</summary>
        public static float BuildMenuHeight(int tools) => BuildMenuFrameHeight + BuildMenuRowHeight * tools;

        /// <summary>건설 메뉴 (좌측 중앙): 도구 17개라 480x698. 좌하단 체력 패널과 겹치지 않는 최소 캔버스 높이는 1058이다.</summary>
        public static readonly UiBox BuildMenu = new UiBox(0f, 0.5f, 0f, 0.5f, 24f, 0f, 480f, BuildMenuHeight(BuildMenuToolCount));
        public static float MinimumCanvasHeight => BuildMenu.Size.y + 2 * (Vitals.Position.y + Vitals.Size.y);

        // ── 2차 10단계 ──────────────────────────────────────────
        // 이 단계에서 새로 생긴 여백 · 간격 · 최소 가로는 모두 GameConfig.hud 의 값이다 (코드 상수 없음).

        /// <summary>상태 패널 (우상단, 웨이브 패널 아래) - 가장 넓은 경우(최대 가로). 세로는 보이는 줄 수에 따라 달라진다. 겹침 검사는 이 사각형으로 한다.</summary>
        public static UiBox Status(HudConfig hud, int rows)
        {
            return Status(hud, rows, hud.statusPanelMaxWidth);
        }

        /// <summary>
        /// 상태 패널: 가로는 가장 긴 줄의 글자 너비에 맞춰 [최소, 최대] 사이에서 정해진다 (오른쪽 끝은 고정이라 왼쪽으로 늘어난다).
        /// 위치 = 웨이브 패널(<see cref="TopRight"/>) 오른쪽 끝에 맞추고 그 바로 아래 <c>hud.statusGap</c> 만큼 띄운다.
        /// </summary>
        public static UiBox Status(HudConfig hud, int rows, float width)
        {
            return new UiBox(1f, 1f, 1f, 1f, TopRight.Position.x, TopRight.Position.y - TopRight.Size.y - hud.statusGap, width, StatusHeight(hud, rows));
        }

        /// <summary>상태 패널 가로: 가장 긴 줄의 글자 너비(widestText) + 좌우 여백(<c>statusSidePadding</c>) + 오차 여유(<c>statusWidthSlack</c>)를 [statusPanelWidth, statusPanelMaxWidth] 로 자른다 (정수 px 로 올림)</summary>
        public static float StatusWidth(HudConfig hud, float widestText)
        {
            float needed = Mathf.Ceil(widestText + hud.statusSidePadding + hud.statusWidthSlack);
            return Mathf.Clamp(needed, hud.statusPanelWidth, Mathf.Max(hud.statusPanelWidth, hud.statusPanelMaxWidth));
        }

        /// <summary>상태 패널의 고정 줄 수 (현재 천체 · 낙하 구역 · 탐지 운석). 줄 구성이라 설정이 아니다.</summary>
        public const int StatusFixedRows = 3;

        /// <summary>상태 패널의 최대 줄 수 = 고정 줄 + 보호막 요약 1 + 재가동 목록 N + '외 k기' 1. N 은 <see cref="HudConfig.ShieldListLines"/> (0~5로 자른 값)</summary>
        public static int StatusMaxRows(HudConfig hud) => StatusFixedRows + 1 + hud.ShieldListLines + 1;

        public static float StatusHeight(HudConfig hud, int rows) => 2f * hud.statusPadding + Mathf.Max(1, rows) * hud.statusRowHeight;

        // ── 3차 2단계: 우주선 계기 패널 (우하단) ─────────────────
        // 이 패널의 가로 · 여백 · 간격 · 줄 수는 GameConfig 가 아니라 아래 상수다 (이번 단계에서 설정 파일은 건드리지 않았다).
        // 줄 높이 · 위아래 여백 · 글자 크기 · 좌우 여백 · 가로 오차 여유는 상태 패널과 같은 hud.status* 값을 쓴다 (두 패널의 모양이 같다).

        /// <summary>계기 패널 최소 가로 (px): 가장 긴 줄(감속 보조 · 수평 보정 줄 약 390px) + 좌우 여백이 들어가는 값. 패널은 가장 긴 줄을 잰 너비에 맞춰 이 값과 <see cref="ShipPanelMaxWidth"/> 사이에서 늘고 줄어든다.</summary>
        public const float ShipPanelWidth = 440f;

        /// <summary>계기 패널 최대 가로 (px). 겹침 검사용 사각형은 이 가장 넓은 경우다.</summary>
        public const float ShipPanelMaxWidth = 560f;

        /// <summary>계기 패널 오른쪽 여백 (px): 다른 패널과 같은 24</summary>
        public const float ShipPanelMargin = 24f;

        /// <summary>계기 패널 아래 끝과 알림 줄(<see cref="Toast"/>) 위 끝 사이 간격 (px)</summary>
        public const float ShipPanelGap = 16f;

        /// <summary>계기 패널의 고정 줄 수 (속도 · 천체와 고도 · 착륙 가능 여부 · 보조 장치). 착륙해 있을 때만 하차 안내 한 줄이 더 붙어 <see cref="ShipPanelRows"/> 줄이 된다.</summary>
        public const int ShipPanelFixedRows = 4;

        /// <summary>계기 패널의 최대 줄 수 (고정 4 + 하차 안내 1)</summary>
        public const int ShipPanelRows = ShipPanelFixedRows + 1;

        /// <summary>계기 패널 세로: 위아래 여백(<c>hud.statusPadding</c>) 두 번 + 줄 높이(<c>hud.statusRowHeight</c>) x 줄 수</summary>
        public static float ShipPanelHeight(HudConfig hud, int rows) => 2f * hud.statusPadding + Mathf.Max(1, rows) * hud.statusRowHeight;

        /// <summary>
        /// 계기 패널 가로: 가장 긴 줄의 글자 너비(widestText) + 좌우 여백(<c>statusSidePadding</c>) + 오차 여유(<c>statusWidthSlack</c>)를
        /// [<see cref="ShipPanelWidth"/>, <see cref="ShipPanelMaxWidth"/>] 로 자른다 (정수 px 로 올림)
        /// </summary>
        public static float ShipPanelWidthFor(HudConfig hud, float widestText)
        {
            float needed = Mathf.Ceil(widestText + hud.statusSidePadding + hud.statusWidthSlack);
            return Mathf.Clamp(needed, ShipPanelWidth, ShipPanelMaxWidth);
        }

        /// <summary>계기 패널의 겹침 검사용 사각형: 가장 넓은 경우(최대 가로)의 rows 줄</summary>
        public static UiBox ShipPanel(HudConfig hud, int rows)
        {
            return ShipPanel(hud, rows, ShipPanelMaxWidth);
        }

        /// <summary>
        /// 계기 패널 (우하단, 조종 중에만): 오른쪽 끝은 다른 패널과 같은 24, <b>아래 끝은 알림 줄(Toast) 위 16px</b> 이다.
        /// 우하단 모서리에 바짝 붙이면 좁은 화면(4:3, 캔버스 약 1663x1247)에서 가로 900 의 안내 · 알림 줄(가운데)과 겹쳐서 그 위로 올렸다.
        /// 위쪽 끝은 줄 수와 상관없이 고정이다 (하차 줄이 사라져도 나머지 줄은 제자리에 머물고, 아래 끝만 올라간다).
        /// </summary>
        public static UiBox ShipPanel(HudConfig hud, int rows, float width)
        {
            float bottom = Toast.Position.y + Toast.Size.y + ShipPanelGap;
            float top = bottom + ShipPanelHeight(hud, ShipPanelRows);
            return new UiBox(1f, 0f, 1f, 1f, -ShipPanelMargin, top, width, ShipPanelHeight(hud, rows));
        }

        // ── 캔버스 ──────────────────────────────────────────────

        /// <summary>
        /// 화면 크기(px)에서 캔버스 크기(캔버스 단위)를 구한다. <c>CanvasScaler.ScaleMode.ScaleWithScreenSize</c>:
        /// scale = 2^(lerp(log2(화면 가로/1920), log2(화면 세로/1080), match)), 캔버스 = 화면 / scale.
        /// match는 16:9보다 넓은 화면에서 1(세로 기준), 그 밖에는 기존 0.5(반반)이다.
        /// </summary>
        public static Vector2 CanvasSize(float screenWidth, float screenHeight)
        {
            float logW = Mathf.Log(screenWidth / ReferenceResolution.x, 2f);
            float logH = Mathf.Log(screenHeight / ReferenceResolution.y, 2f);
            float scale = Mathf.Pow(2f, Mathf.Lerp(logW, logH, MatchForScreen(screenWidth, screenHeight)));
            return new Vector2(screenWidth / scale, screenHeight / scale);
        }

        /// <summary>
        /// 화면에 동시에 보일 수 있는 패널들의 사각형 (캔버스 좌표). 가장 큰 상태를 가정한다:
        /// 상단 세 패널 + 상태 패널(최대 줄) + 좌하단 + 십자선 + 조준 정보(큰 것) + 안내 + 알림 + 건설 메뉴 + 우주선 계기 패널(최대 줄 · 최대 가로).
        /// 조종 중에는 십자선 · 조준 정보 · 건설 메뉴가 숨지만 전부 한꺼번에 켠 가장 나쁜 경우로 겹침을 검사한다 (3차 2단계: 로켓 목적지 선택 모달이 없어져 보통 화면 하나뿐이다).
        /// </summary>
        public static List<NamedRect> Panels(Vector2 canvas, HudConfig hud) => Panels(canvas, hud, DefaultMap);
        public static List<NamedRect> Panels(Vector2 canvas, HudConfig hud, MapConfig map)
        {
            var list = new List<NamedRect>();
            list.Add(new NamedRect("TopLeft", TopLeft.ToRect(canvas)));
            list.Add(new NamedRect("TopCenter", PlanetHealth(map).ToRect(canvas)));
            list.Add(new NamedRect("TopRight", TopRight.ToRect(canvas)));
            list.Add(new NamedRect("BottomLeft", BottomLeft.ToRect(canvas)));
            list.Add(new NamedRect("Prompt", Prompt.ToRect(canvas)));
            list.Add(new NamedRect("Toast", Toast.ToRect(canvas)));
            list.Add(new NamedRect("Status", Status(hud, StatusMaxRows(hud)).ToRect(canvas)));
            list.Add(new NamedRect("Crosshair", Crosshair.ToRect(canvas)));
            list.Add(new NamedRect("Target", Target(TargetSizeLarge).ToRect(canvas)));
            list.Add(new NamedRect("BuildMenu", BuildMenu.ToRect(canvas)));
            list.Add(new NamedRect("Vitals", Vitals.ToRect(canvas)));
            list.Add(new NamedRect("ShipPanel", ShipPanel(hud, ShipPanelRows).ToRect(canvas)));
            list.Add(new NamedRect("Hotbar", Hotbar.ToRect(canvas)));
            list.Add(new NamedRect("Compass", Compass(map).ToRect(canvas)));
            return list;
        }

        /// <summary>두 사각형의 안쪽이 겹치는가 (모서리만 닿는 것은 겹침이 아니다)</summary>
        public static bool Overlaps(Rect a, Rect b)
        {
            return a.xMin < b.xMax - 1e-3f && b.xMin < a.xMax - 1e-3f && a.yMin < b.yMax - 1e-3f && b.yMin < a.yMax - 1e-3f;
        }

        /// <summary>사각형 r 이 캔버스(0,0 ~ canvas) 안에 완전히 들어 있는가</summary>
        public static bool Inside(Rect r, Vector2 canvas)
        {
            return r.xMin >= -1e-3f && r.yMin >= -1e-3f && r.xMax <= canvas.x + 1e-3f && r.yMax <= canvas.y + 1e-3f;
        }
    }
}
