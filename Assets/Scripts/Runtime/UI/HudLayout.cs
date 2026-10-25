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
    /// 전역 HUD 의 화면 배치 (2차 10단계, 순수 계산). 참조 해상도 1920x1080 에서 <c>CanvasScaler(ScaleWithScreenSize, 가로/세로 반반)</c> 가 만드는 캔버스 크기와
    /// 패널 사각형을 계산해, 어떤 해상도에서도 패널이 화면 안에 있고 서로 겹치지 않는지 EditMode 에서 단정한다.
    ///
    /// 배치 표 (캔버스 좌표, 모서리 기준):
    ///   좌상단 TopLeft (자원 · 전력) / 상단 중앙 TopCenter (행성 생명력) / 우상단 TopRight (웨이브) / <b>우상단 그 아래 Status (현재 천체 · 낙하 구역 · 탐지 운석 · 보호막)</b> /
    ///   좌하단 BottomLeft (카메라) / 중앙 Crosshair / 십자선 오른쪽 Target (조준 건물 정보) / 하단 중앙 Prompt · Toast / 좌측 중앙 BuildMenu / 가운데 RocketPanel (모달) / 전체 GameOver (전체 덮개).
    /// 모달(로켓 목적지 선택)이 열리면 건설 메뉴 · 조준 정보 · 상태 패널 · 십자선이 숨는다 - 그래서 모달은 항상 켜져 있는 패널(상단 세 개 · 좌하단 · 안내/알림 줄)하고만 겹치지 않으면 된다.
    /// </summary>
    public static class HudLayout
    {
        public static readonly Vector2 ReferenceResolution = new Vector2(1920f, 1080f);
        public const float MatchWidthOrHeight = 0.5f;

        // 이전 단계에서 정한 패널 (HudView 의 상수였던 것을 옮겼다. 값은 그대로)
        public static readonly UiBox TopLeft = new UiBox(0f, 1f, 0f, 1f, 24f, -24f, 460f, 124f);
        public static readonly UiBox TopCenter = new UiBox(0.5f, 1f, 0.5f, 1f, 0f, -24f, 640f, 92f);
        public static readonly UiBox TopRight = new UiBox(1f, 1f, 1f, 1f, -24f, -24f, 430f, 92f);
        public static readonly UiBox BottomLeft = new UiBox(0f, 0f, 0f, 0f, 24f, 24f, 330f, 52f);
        public static readonly UiBox Crosshair = new UiBox(0.5f, 0.5f, 0.5f, 0.5f, 0f, 0f, 32f, 32f);
        public static readonly UiBox Prompt = new UiBox(0.5f, 0f, 0.5f, 0f, 0f, 150f, 900f, 40f);
        public static readonly UiBox Toast = new UiBox(0.5f, 0f, 0.5f, 0f, 0f, 200f, 900f, 44f);

        /// <summary>조준 건물 정보 패널 (십자선 오른쪽). 포탑 · 미사일 발사대 · 레이저 · 보호막 · 레이더 · 송전탑 · 송수신기는 줄이 하나 더 있어 더 크다.</summary>
        public static readonly Vector2 TargetSize = new Vector2(470f, 132f);
        public static readonly Vector2 TargetSizeLarge = new Vector2(540f, 160f);
        public static UiBox Target(Vector2 size) => new UiBox(0.5f, 0.5f, 0f, 0.5f, 46f, 0f, size.x, size.y);

        /// <summary>건설 메뉴 (좌측 중앙): 도구 11개라 480x506 (한 줄에 32px)</summary>
        public static readonly UiBox BuildMenu = new UiBox(0f, 0.5f, 0f, 0.5f, 24f, 0f, 480f, 506f);

        // ── 2차 10단계 ──────────────────────────────────────────
        // 이 단계에서 새로 생긴 여백 · 간격 · 최소 가로 · 올림 거리는 모두 GameConfig.hud 의 값이다 (코드 상수 없음).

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

        /// <summary>로켓 목적지 선택 패널 (모달): 가운데에서 <c>hud.rocketLift</c> 만큼 위. 아래 안내/알림 줄과 위 패널들 사이에 크게 들어가도록 조금 올렸다.</summary>
        public static UiBox Rocket(HudConfig hud, Vector2 size) => new UiBox(0.5f, 0.5f, 0.5f, 0.5f, 0f, hud.rocketLift, size.x, size.y);

        // ── 캔버스 ──────────────────────────────────────────────

        /// <summary>
        /// 화면 크기(px)에서 캔버스 크기(캔버스 단위)를 구한다. <c>CanvasScaler.ScaleMode.ScaleWithScreenSize</c>:
        /// scale = 2^(lerp(log2(화면 가로/1920), log2(화면 세로/1080), 0.5)), 캔버스 = 화면 / scale.
        /// </summary>
        public static Vector2 CanvasSize(float screenWidth, float screenHeight)
        {
            float logW = Mathf.Log(screenWidth / ReferenceResolution.x, 2f);
            float logH = Mathf.Log(screenHeight / ReferenceResolution.y, 2f);
            float scale = Mathf.Pow(2f, Mathf.Lerp(logW, logH, MatchWidthOrHeight));
            return new Vector2(screenWidth / scale, screenHeight / scale);
        }

        /// <summary>
        /// 화면에 동시에 보일 수 있는 패널들의 사각형 (캔버스 좌표). 가장 큰 상태를 가정한다:
        /// 보통 화면 = 상단 세 패널 + 상태 패널(최대 줄) + 좌하단 + 십자선 + 조준 정보(큰 것) + 안내 + 알림 + 건설 메뉴.
        /// 모달 = 상단 세 패널 + 좌하단 + 안내 + 알림 + 로켓 패널 (나머지는 숨는다).
        /// </summary>
        public static List<NamedRect> Panels(Vector2 canvas, HudConfig hud, bool rocketModalOpen, Vector2 rocketSize)
        {
            var list = new List<NamedRect>();
            list.Add(new NamedRect("TopLeft", TopLeft.ToRect(canvas)));
            list.Add(new NamedRect("TopCenter", TopCenter.ToRect(canvas)));
            list.Add(new NamedRect("TopRight", TopRight.ToRect(canvas)));
            list.Add(new NamedRect("BottomLeft", BottomLeft.ToRect(canvas)));
            list.Add(new NamedRect("Prompt", Prompt.ToRect(canvas)));
            list.Add(new NamedRect("Toast", Toast.ToRect(canvas)));
            if (rocketModalOpen)
            {
                list.Add(new NamedRect("RocketPanel", Rocket(hud, rocketSize).ToRect(canvas)));
            }
            else
            {
                list.Add(new NamedRect("Status", Status(hud, StatusMaxRows(hud)).ToRect(canvas)));
                list.Add(new NamedRect("Crosshair", Crosshair.ToRect(canvas)));
                list.Add(new NamedRect("Target", Target(TargetSizeLarge).ToRect(canvas)));
                list.Add(new NamedRect("BuildMenu", BuildMenu.ToRect(canvas)));
            }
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

        // ── 로켓 목적지 표 ──────────────────────────────────────

        /// <summary>
        /// 표 열 배치 (순수 계산): 열 너비는 그 열의 글자(머리글 포함)를 잰 가장 큰 너비이고, 열 사이에 gap 을 둔다.
        /// 모든 줄이 같은 열 너비를 쓰므로 어느 줄에서도 같은 열이 같은 x 에서 시작한다 - 폰트나 글자 크기가 달라져도 열이 겹치지 않는다.
        /// measured[r][c] = r 번째 줄(0 = 머리글) c 번째 칸의 글자 너비. left[c] = 표 왼쪽에서 c 번째 열이 시작하는 x. 표의 전체 너비를 돌려준다.
        /// </summary>
        public static float TableColumns(IReadOnlyList<float[]> measured, int columns, float gap, out float[] width, out float[] left)
        {
            width = new float[columns];
            left = new float[columns];
            for (int r = 0; r < measured.Count; r++)
            {
                for (int c = 0; c < columns && c < measured[r].Length; c++) width[c] = Mathf.Max(width[c], measured[r][c]);
            }
            float x = 0f;
            for (int c = 0; c < columns; c++)
            {
                left[c] = x;
                x += width[c] + (c < columns - 1 ? gap : 0f);
            }
            return x;
        }
    }
}
