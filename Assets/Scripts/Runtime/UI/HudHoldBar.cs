using System;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 길게 누르는 동작의 진행 막대 (5차 1단계, 일반 클래스 - <see cref="HudView"/> 가 <c>BuildUi</c> 에서 만들고 매 프레임 <see cref="Refresh"/> 한다).
    /// 십자선 바로 아래(<see cref="Box"/>: 앵커 가운데, 피벗 위쪽 가운데, 아래로 36px, 80x8)에 가늘게 뜨고, 길게 누르는 동안에만 보인다.
    /// 막대에는 글자가 없다 - 라벨("철거 62%  기관총 포탑")은 하단 안내 줄(<c>Prompt</c>)에 뜬다 (<see cref="Label"/> 을 HudView 가 안내 줄에 쓴다).
    /// 십자선 오른쪽의 조준 건물 패널은 가운데에서 46px 오른쪽에서 시작하므로(<see cref="HudLayout.Target"/>) 가로 80(좌우 40)인 이 막대와 겹치지 않는다 - 그래서 <c>HudLayout.Panels()</c> 에 넣지 않는다.
    ///
    /// <b>재사용</b>: 철거(X 길게 누르기)가 처음 쓰고, 4단계 채집이 같은 막대를 쓴다. 철거는 <see cref="Refresh"/> 가 <see cref="PlayerInteractor"/> 의 철거 진행(<c>DemolishHolding</c> ·
    /// <c>DemolishProgress</c> · <c>DemolishTarget</c>)을 읽고, 다른 동작은 <see cref="Show"/> / <see cref="ShowNamed"/> 를 직접 부르면 된다 (동사는 상수 문자열을 넘긴다).
    ///
    /// <b>갱신 규칙</b> (HudAllocationPlayTests 규약): 정수 퍼센트 · 동사 · 대상이 그대로이면 아무것도 만들지 않는다. 라벨은 키가 바뀔 때만 새로 만들고, 건물 이름(<c>DisplayName</c>, 추출기는 문자열을 만든다)도 그때만 읽는다.
    /// 길게 누르는 중이 아니면 막대가 꺼져 있고 갱신은 아무것도 하지 않는다.
    /// </summary>
    public sealed class HudHoldBar
    {
        /// <summary>막대 배치: 십자선 아래 (앵커 .5,.5 / 피벗 .5,1 / 위치 0,-36 / 크기 80x8). 레이아웃 시험이 이 값으로 다른 패널과 겹치지 않는지 본다.</summary>
        public static readonly UiBox Box = new UiBox(0.5f, 0.5f, 0.5f, 1f, 0f, -36f, 80f, 8f);

        /// <summary>철거 라벨의 동사</summary>
        public const string DemolishVerb = "철거";
        public const string GatherVerb = "채집";

        /// <summary>바탕과 채움 사이 여백 (px)</summary>
        const float FillInset = 1f;

        static readonly Color Track = new Color(0f, 0f, 0f, 0.55f);

        readonly RectTransform root;
        readonly RectTransform fill;
        bool visible;
        int percent = -1;
        string shownVerb, shownName;
        Building shownTarget;
        string label = string.Empty;

        public HudHoldBar(Transform canvasRoot)
        {
            // 바탕(80x8) 안에 1px 여백을 둔 궤도 사각형을 두고, 채움은 그 안에서 앵커 오른쪽 끝(0~1)으로 늘린다 (기본 도형 Image 는 fillAmount 를 쓰지 않는다 - 생명력 막대와 같은 방식)
            root = UiKit.Panel(canvasRoot, "HoldBar", Box, Track);
            RectTransform lane = UiKit.Rect(root, "HoldBarLane", Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            lane.anchorMin = Vector2.zero;
            lane.anchorMax = Vector2.one;
            lane.offsetMin = new Vector2(FillInset, FillInset);
            lane.offsetMax = new Vector2(-FillInset, -FillInset);
            fill = UiKit.Panel(lane, "HoldBarFill", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, UiKit.Accent);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(0f, 1f);
            fill.offsetMin = Vector2.zero;
            fill.offsetMax = Vector2.zero;
            root.gameObject.SetActive(false);
        }

        /// <summary>막대 바탕 사각형 (RectTransform, 켜고 끄는 대상)</summary>
        public RectTransform Rect => root;

        /// <summary>채움 사각형 (앵커 오른쪽 끝 x 가 진행 비율)</summary>
        public RectTransform FillRect => fill;

        /// <summary>막대가 지금 보이는가</summary>
        public bool Visible => visible;

        /// <summary>보이는 퍼센트 (0~100 정수, 보이지 않으면 0)</summary>
        public int Percent => visible ? percent : 0;

        /// <summary>막대 채움 비율 (0~1 = 퍼센트 / 100, 보이지 않으면 0)</summary>
        public float FillRatio => visible ? percent / 100f : 0f;

        /// <summary>하단 안내 줄에 뜰 라벨 ("철거 62%  기관총 포탑"). 보이지 않으면 빈 문자열</summary>
        public string Label => label;

        /// <summary>라벨 문자열을 새로 만든 횟수 (관찰용: 퍼센트 · 동사 · 대상이 그대로인 프레임에는 올라가지 않는다)</summary>
        public int LabelWriteCount { get; private set; }

        /// <summary>
        /// 시험용: true 이면 <see cref="Refresh"/> 가 아무것도 하지 않는다 (시험이 <see cref="Show"/> / <see cref="Hide"/> 로 막대를 직접 움직인다).
        /// 게임에서는 항상 false.
        /// </summary>
        public bool ExternalControl { get; set; }

        /// <summary>
        /// 진행 비율(0~1)의 표시 퍼센트: 내림한 정수 0~100 (100 은 다 찼을 때만). NaN · 음수는 0, 1 이상은 100.
        /// 부동소수 오차로 29% 가 28% 로 보이지 않게 아주 작은 보정을 더하되, 1 미만이면 99 를 넘기지 않는다 (보정이 99.99999 를 100 으로 올려 끝나기 전에 가득 찬 것처럼 보이지 않게).
        /// </summary>
        public static int PercentOf(float progress01)
        {
            if (float.IsNaN(progress01) || progress01 <= 0f) return 0;
            if (progress01 >= 1f) return 100;
            int percent = (int)Math.Floor(progress01 * 100.0 + 1e-4);
            return percent > 99 ? 99 : percent;
        }

        /// <summary>
        /// 철거 진행을 읽어 막대를 갱신한다 (HudView 가 매 프레임 부른다). 길게 누르는 중(<c>DemolishHolding</c>)이고 우주선을 몰고 있지 않으면(suppressed=false) 막대를 보이고, 아니면 끈다.
        /// 라벨의 대상 이름은 진행 중인 대상(<c>DemolishTarget</c>)의 이름이다.
        /// </summary>
        public void Refresh(PlayerInteractor interactor, bool suppressed, GatheringController gathering = null)
        {
            if (ExternalControl) return;
            if (suppressed)
            {
                Hide();
                return;
            }
            if (interactor != null && interactor.DemolishHolding)
                Show(DemolishVerb, interactor.DemolishProgress, interactor.DemolishTarget);
            else if (gathering != null && gathering.Holding)
                ShowNamed(GatherVerb, gathering.Progress, gathering.TargetName);
            else Hide();
        }

        /// <summary>
        /// 막대를 보이고 진행(0~1)과 라벨을 갱신한다. 대상은 건물이다 - 이름은 라벨을 새로 만들 때만 읽는다. 동사는 상수 문자열을 넘긴다 (같은 문자열 참조인지로 바뀜을 본다).
        /// </summary>
        public void Show(string verb, float progress01, Building target)
        {
            Apply(verb, progress01, target, null);
        }

        /// <summary>건물이 아닌 대상(나무 · 광석 등)용: 이미 만들어 둔 이름 문자열을 넘긴다 (같은 문자열 참조면 바뀌지 않은 것으로 본다)</summary>
        public void ShowNamed(string verb, float progress01, string targetName)
        {
            Apply(verb, progress01, null, targetName);
        }

        /// <summary>막대를 끄고 라벨을 비운다. 이미 꺼져 있으면 아무것도 하지 않는다.</summary>
        public void Hide()
        {
            if (!visible) return;
            visible = false;
            percent = -1;
            shownVerb = null;
            shownName = null;
            shownTarget = null;
            label = string.Empty;
            root.gameObject.SetActive(false);
        }

        void Apply(string verb, float progress01, Building target, string name)
        {
            if (verb == null) verb = string.Empty;
            int p = PercentOf(progress01);
            if (visible && p == percent && ReferenceEquals(verb, shownVerb) && target == shownTarget && ReferenceEquals(name, shownName)) return;   // 정상 상태: 할당 0

            if (!visible)
            {
                visible = true;
                root.gameObject.SetActive(true);
            }
            if (p != percent)
            {
                percent = p;
                fill.anchorMax = new Vector2(p / 100f, 1f);
            }
            shownVerb = verb;
            shownTarget = target;
            shownName = name;
            label = HudText.HoldLabel(verb, p, name ?? (target != null ? target.DisplayName : null));
            LabelWriteCount++;
        }
    }
}
