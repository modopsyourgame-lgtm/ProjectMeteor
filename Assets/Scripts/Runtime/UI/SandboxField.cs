using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ProjectMeteor
{
    /// <summary>
    /// 샌드박스 패널의 숫자 입력 칸(숫자와 소수점만). uGUI InputField 는 IME 때문에 레거시 <c>UnityEngine.Input</c> 을 부르는데 이 프로젝트는
    /// 새 Input System 전용(activeInputHandler 1)이라, Input System 의 문자 이벤트(<c>Keyboard.onTextInput</c>)를 직접 받는다.
    /// 칸을 누르면 선택(포커스)되고, 다른 곳을 누르거나 Enter 를 누르면 풀린다. 지우기는 Backspace(누르고 있으면 반복).
    /// </summary>
    public sealed class SandboxField : MonoBehaviour, IPointerClickHandler, ISelectHandler, IDeselectHandler
    {
        const float RepeatDelay = .4f, RepeatInterval = .04f;
        static readonly Color IdleColor = new Color(.06f, .12f, .17f, 1f), FocusColor = new Color(.10f, .26f, .34f, 1f);
        Image background;
        Text valueLabel, hintLabel;
        Keyboard subscribed;
        float backspaceNext = -1f;
        int caretPhase = -1;

        public bool Focused { get; private set; }
        public string Value { get; private set; } = string.Empty;
        public int MaxLength { get; set; } = 10;
        /// <summary>true 면 부호(+ -)와 쉼표(소수점으로 읽는다)도 받는다 (9차 3단계: 지도의 위도 · 경도 입력 칸). 기본은 숫자와 소수점만.</summary>
        public bool AllowSign { get; set; }
        /// <summary>값이 바뀔 때(입력 · 지우기)</summary>
        public event Action Changed;
        /// <summary>칸이 선택된 채 Enter 를 눌렀을 때 (선택은 이 뒤에 풀린다)</summary>
        public event Action Submitted;

        public static SandboxField Create(Transform parent, string name, float x, float y, float width, float height, string hint, int fontSize = 22)
        {
            RectTransform rt = UiKit.Panel(parent, name, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, -y), new Vector2(width, height), IdleColor);
            var field = rt.gameObject.AddComponent<SandboxField>();
            field.background = rt.GetComponent<Image>();
            field.background.raycastTarget = true;
            float pad = fontSize >= 20 ? 10f : 6f;
            field.valueLabel = UiKit.Label(rt, "Value", fontSize, TextAnchor.MiddleLeft, Color.white, pad, 0, width - 2 * pad, height);
            field.valueLabel.supportRichText = false;
            field.hintLabel = UiKit.Label(rt, "Hint", Mathf.Max(10, fontSize - 2), TextAnchor.MiddleLeft, UiKit.Dim, pad, 0, width - 2 * pad, height);
            field.hintLabel.supportRichText = false;
            field.hintLabel.text = hint ?? string.Empty;
            field.Refresh();
            return field;
        }

        public void SetHint(string hint) { if (hintLabel != null) hintLabel.text = hint ?? string.Empty; }

        /// <summary>값을 코드로 바꾼다(Changed 는 부르지 않는다).</summary>
        public void SetValue(string value)
        {
            Value = value ?? string.Empty;
            Refresh();
        }

        /// <summary>문자 하나를 넣는다. 숫자와 소수점(<see cref="AllowSign"/> 이면 + - , 도)만 받고 길이 한계(기본 10)를 넘으면 무시한다. 시험도 이 길을 쓴다.</summary>
        public void Type(char c)
        {
            bool allowed = (c >= '0' && c <= '9') || c == '.' || AllowSign && (c == '-' || c == '+' || c == ',');
            if (!allowed || Value.Length >= MaxLength) return;
            Value += c;
            Refresh();
            Changed?.Invoke();
        }

        public void Backspace()
        {
            if (Value.Length == 0) return;
            Value = Value.Substring(0, Value.Length - 1);
            Refresh();
            Changed?.Invoke();
        }

        public void Focus()
        {
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(gameObject);
        }

        /// <summary>이 칸의 포커스를 푼다 (다른 것이 선택돼 있으면 건드리지 않는다)</summary>
        public void Unfocus()
        {
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject) EventSystem.current.SetSelectedGameObject(null);
        }

        public void OnPointerClick(PointerEventData eventData) => Focus();

        public void OnSelect(BaseEventData eventData)
        {
            Focused = true;
            Subscribe();
            backspaceNext = -1f;
            Refresh();
        }

        public void OnDeselect(BaseEventData eventData)
        {
            Focused = false;
            Unsubscribe();
            Refresh();
        }

        void OnDisable()
        {
            Unsubscribe();
            Focused = false;
            // 선택 상태가 EventSystem 에 남아 있으면 창을 다시 열었을 때 같은 칸을 눌러도 선택 이벤트가 오지 않는다
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject) EventSystem.current.SetSelectedGameObject(null);
        }

        void Subscribe()
        {
            Unsubscribe();
            subscribed = Keyboard.current;
            if (subscribed != null) subscribed.onTextInput += OnTextInput;
        }

        void Unsubscribe()
        {
            if (subscribed != null) subscribed.onTextInput -= OnTextInput;
            subscribed = null;
        }

        // 제어 문자('\b' · '\r')는 아래 Update 가 키로 따로 읽으므로 여기서는 버린다 (두 번 지워지지 않게).
        void OnTextInput(char c)
        {
            if (Focused) Type(c);
        }

        void Update()
        {
            if (!Focused) return;
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.backspaceKey.wasPressedThisFrame)
                {
                    Backspace();
                    backspaceNext = Time.unscaledTime + RepeatDelay;
                }
                else if (keyboard.backspaceKey.isPressed && backspaceNext > 0f && Time.unscaledTime >= backspaceNext)
                {
                    Backspace();
                    backspaceNext += RepeatInterval;
                }
                else if (!keyboard.backspaceKey.isPressed) backspaceNext = -1f;
                if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
                {
                    Submitted?.Invoke();
                    if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
                    return;
                }
            }
            int phase = (int)(Time.unscaledTime * 2f) & 1;
            if (phase != caretPhase) Refresh();
        }

        void Refresh()
        {
            if (background == null) return;
            caretPhase = (int)(Time.unscaledTime * 2f) & 1;
            background.color = Focused ? FocusColor : IdleColor;
            valueLabel.text = Value + (Focused && caretPhase == 0 ? "|" : string.Empty);
            hintLabel.enabled = Value.Length == 0 && !Focused;
        }
    }
}
