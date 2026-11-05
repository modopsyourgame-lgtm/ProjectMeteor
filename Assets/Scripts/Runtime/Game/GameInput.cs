using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectMeteor
{
    /// <summary>게임이 쓰는 입력 목록. 실제 장치 구현과 테스트용 가짜 구현을 갈아 끼울 수 있다.</summary>
    public interface IInputSource
    {
        Vector2 Move { get; }           // WASD
        Vector2 Look { get; }           // 마우스 이동량(픽셀)
        bool JumpPressed { get; }       // Space (누른 프레임)
        bool FirePressed { get; }       // 좌클릭 (누른 프레임)
        bool FireHeld { get; }          // 좌클릭 (누르고 있는 동안)
        bool CancelPressed { get; }     // 우클릭
        bool InteractPressed { get; }   // E
        bool CameraTogglePressed { get; } // V
        bool BuildMenuPressed { get; }  // B
        bool UpgradePressed { get; }    // U
        bool TargetModePressed { get; } // T (바라보는 포탑의 조준 기준 전환)
        bool RestartPressed { get; }    // R
        bool UnlockCursorPressed { get; } // Esc
        bool SettingsPressed { get; } // F10
        int NumberPressed { get; }      // 1~9를 누른 프레임에 그 숫자, 0 키는 10, 마이너스(-) 키는 11 (건설 메뉴의 10번째 · 11번째 도구, 2차 9단계), 아니면 0
        float Scroll { get; }           // 마우스 휠

        // 우주선 조종 (3차 2단계). 이동은 Move(WASD) 와 마우스 Look 을 그대로 쓰고, 아래는 우주선에만 쓰는 키다.
        bool AscendHeld { get; }            // F5 개발 비행: Space / Ctrl
        bool DescendHeld { get; }
        bool ShipAscendHeld { get; }        // 우주선 수직 추력: R / F
        bool ShipDescendHeld { get; }
        bool ShipLandingPressed { get; }   // 우주선 이륙 / 자동 착륙: Space 누른 프레임
        bool BoostHeld { get; }             // 왼쪽 Shift (누르고 있는 동안): 부스트
        bool RollLeftHeld { get; }          // Q (누르고 있는 동안): 왼쪽으로 롤
        bool RollRightHeld { get; }         // E (누르고 있는 동안): 오른쪽으로 롤 (E 를 누른 프레임은 InteractPressed 이기도 하다 - 착륙 상태에서는 하차)
        bool AssistTogglePressed { get; }   // X (누른 프레임): 감속 보조 켜고 끄기
        bool LevelTogglePressed { get; }    // H (누른 프레임): 수평 자동 보정 켜고 끄기
        bool AltitudeHoldTogglePressed { get; }   // C (누른 프레임): 고도 자동 유지 켜고 끄기 (9차 6단계)

        // 5차 1단계 (시간 배속 · 철거) 와 5단계 (수리). 세 멤버를 한꺼번에 추가한다 (FakeInput 도 같이 고친다).
        int TimeScaleStepPressed { get; }   // ] 를 누른 프레임 +1, [ 를 누른 프레임 -1, 아니면(둘 다 눌렀어도) 0 - 개발 도구 시간 배속. 건설 메뉴가 열려 있으면 [ ] 는 도구 선택이다(소비하는 쪽이 거른다)
        bool DemolishHeld { get; }          // X (누르고 있는 동안): 바라보는 건물 철거 (우주선을 몰고 있지 않을 때)
        bool RepairPressed { get; }         // R (누른 프레임): 바라보는 손상된 건물 수리 (5단계, 게임 중에만 - 게임오버의 R 은 RestartPressed 가 읽는다)
        bool FlightTogglePressed { get; }   // F5 (누른 프레임): 개발용 자유 비행
        bool InfiniteResourcesTogglePressed { get; } // F6 (누른 프레임): 개발용 비용 결제 생략
        bool InventoryPressed { get; } // I: 시간은 계속되는 가방
        bool ShiftHeld { get; } // 왼쪽/오른쪽 Shift: 반대 보관 영역으로 빠르게 이동
        bool MapPressed { get; } // M: 시간은 계속되는 3D 지도
        bool SandboxTogglePressed { get; } // F7 (누른 프레임): 9차 개발 도구 샌드박스 패널 (개발 도구가 컴파일된 빌드에서만 읽는다. FakeInput 도 같이 고친다)
        bool SatelliteLaunchPressed { get; } // G (누른 프레임): 9차 3단계 우주선 건조소를 바라보며 위성 발사 (FakeInput 도 같이 고친다)
    }

    public static class GameInput
    {
        static IInputSource source;

        public static IInputSource Source
        {
            get => source ?? (source = new DeviceInputSource());
            set => source = value;
        }

        public static void ResetToDevice() => source = null;

        /// <summary>
        /// 건설 메뉴 숫자 키 매핑 (순수 함수, 2차 9단계): 이번 프레임에 눌린 키 판정 함수를 받아 1~9 키는 그 숫자, 0 키는 10(10번째 도구), 마이너스(-) 키는 11(11번째 도구), 아무 키도 없으면 0.
        /// 여러 키가 동시에 눌렸으면 숫자가 작은 쪽이 먼저다 (1~9, 0, 마이너스 순서). 실제 장치 구현(<c>DeviceInputSource</c>)이 이 함수를 쓰므로 키보드 장치 없이 매핑을 시험할 수 있다.
        /// </summary>
        public static int NumberFromKeys(Func<Key, bool> pressedThisFrame)
        {
            for (int i = 0; i < 9; i++)
            {
                if (pressedThisFrame(Key.Digit1 + i)) return i + 1;
            }
            if (pressedThisFrame(Key.Digit0)) return 10;   // 건설 메뉴 10번째 도구 (송신기)
            if (pressedThisFrame(Key.Minus)) return 11;    // 건설 메뉴 11번째 도구 (수신기)
            if (pressedThisFrame(Key.Equals)) return 12;   // 3차 3단계: 12번째 도구 (전선 기둥 Mk1) - 숫자 키 11개가 다 차서 = [ ] 를 쓴다
            if (pressedThisFrame(Key.LeftBracket)) return 13;    // 13번째 도구 (전선 기둥 Mk2)
            if (pressedThisFrame(Key.RightBracket)) return 14;   // 14번째 도구 (전선 기둥 Mk3)
            if (pressedThisFrame(Key.N)) return 15;
            if (pressedThisFrame(Key.Semicolon)) return 16;
            if (pressedThisFrame(Key.Quote)) return 17;
            return 0;
        }

        /// <summary>
        /// 시간 배속 키 매핑 (순수 함수, 5차 1단계): ] 를 누른 프레임 +1, [ 를 누른 프레임 -1, 아무 키도 없거나 둘 다 눌렀으면 0.
        /// <c>NumberFromKeys</c> 와 달리 건설 도구 번호와 무관하다 (같은 키가 건설 메뉴가 열려 있을 때는 도구 13 · 14 로 읽힌다 - 어느 쪽으로 쓸지는 읽는 쪽의 상황이 정한다).
        /// 실제 장치 구현(<c>DeviceInputSource</c>)이 이 함수를 쓰므로 키보드 장치 없이 매핑을 시험할 수 있다.
        /// </summary>
        public static int TimeScaleStepFromKeys(Func<Key, bool> pressedThisFrame)
        {
            bool down = pressedThisFrame(Key.LeftBracket);
            bool up = pressedThisFrame(Key.RightBracket);
            if (down == up) return 0;
            return up ? 1 : -1;
        }

        public static Vector2 Move => Source.Move;
        public static Vector2 Look => Source.Look;
        public static bool JumpPressed => Source.JumpPressed;
        public static bool FirePressed => Source.FirePressed;
        public static bool FireHeld => Source.FireHeld;
        public static bool CancelPressed => Source.CancelPressed;
        public static bool InteractPressed => Source.InteractPressed;
        public static bool CameraTogglePressed => Source.CameraTogglePressed;
        public static bool BuildMenuPressed => Source.BuildMenuPressed;
        public static bool UpgradePressed => Source.UpgradePressed;
        public static bool TargetModePressed => Source.TargetModePressed;
        public static bool RestartPressed => Source.RestartPressed;
        public static bool UnlockCursorPressed => Source.UnlockCursorPressed;
        public static bool SettingsPressed => Source.SettingsPressed;
        public static int NumberPressed => Source.NumberPressed;
        public static float Scroll => Source.Scroll;
        public static bool AscendHeld => Source.AscendHeld;
        public static bool DescendHeld => Source.DescendHeld;
        public static bool ShipAscendHeld => Source.ShipAscendHeld;
        public static bool ShipDescendHeld => Source.ShipDescendHeld;
        public static bool ShipLandingPressed => Source.ShipLandingPressed;
        public static bool BoostHeld => Source.BoostHeld;
        public static bool RollLeftHeld => Source.RollLeftHeld;
        public static bool RollRightHeld => Source.RollRightHeld;
        public static bool AssistTogglePressed => Source.AssistTogglePressed;
        public static bool LevelTogglePressed => Source.LevelTogglePressed;
        public static bool AltitudeHoldTogglePressed => Source.AltitudeHoldTogglePressed;
        public static int TimeScaleStepPressed => Source.TimeScaleStepPressed;
        public static bool DemolishHeld => Source.DemolishHeld;
        public static bool RepairPressed => Source.RepairPressed;
        public static bool FlightTogglePressed => Source.FlightTogglePressed;
        public static bool InfiniteResourcesTogglePressed => Source.InfiniteResourcesTogglePressed;
        public static bool InventoryPressed => Source.InventoryPressed;
        public static bool ShiftHeld => Source.ShiftHeld;
        public static bool MapPressed => Source.MapPressed;
        public static bool SandboxTogglePressed => Source.SandboxTogglePressed;
        public static bool SatelliteLaunchPressed => Source.SatelliteLaunchPressed;
    }

    /// <summary>Input System 패키지로 키보드/마우스를 직접 읽는다. (장치가 없으면 전부 0/false)</summary>
    sealed class DeviceInputSource : IInputSource
    {
        public Vector2 Move
        {
            get
            {
                Keyboard k = Keyboard.current;
                if (k == null) return Vector2.zero;
                var v = new Vector2(
                    (k.dKey.isPressed ? 1f : 0f) - (k.aKey.isPressed ? 1f : 0f),
                    (k.wKey.isPressed ? 1f : 0f) - (k.sKey.isPressed ? 1f : 0f));
                return v.sqrMagnitude > 1f ? v.normalized : v;
            }
        }

        public Vector2 Look => Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;

        public bool JumpPressed => Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame;
        public bool FirePressed => Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
        public bool FireHeld => Mouse.current != null && Mouse.current.leftButton.isPressed;
        public bool CancelPressed => Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame;
        public bool InteractPressed => Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame;
        public bool CameraTogglePressed => Keyboard.current != null && Keyboard.current.vKey.wasPressedThisFrame;
        public bool BuildMenuPressed => Keyboard.current != null && Keyboard.current.bKey.wasPressedThisFrame;
        public bool UpgradePressed => Keyboard.current != null && Keyboard.current.uKey.wasPressedThisFrame;
        public bool TargetModePressed => Keyboard.current != null && Keyboard.current.tKey.wasPressedThisFrame;
        public bool RestartPressed => Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame;
        public bool UnlockCursorPressed => Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
        public bool SettingsPressed => Keyboard.current != null && Keyboard.current.f10Key.wasPressedThisFrame;

        static bool WasPressedThisFrame(Key key)
        {
            Keyboard k = Keyboard.current;
            return k != null && k[key].wasPressedThisFrame;
        }

        static readonly Func<Key, bool> WasPressedFunc = WasPressedThisFrame;   // 매 프레임 delegate 를 새로 만들지 않는다

        public int NumberPressed => GameInput.NumberFromKeys(WasPressedFunc);

        public float Scroll => Mouse.current != null ? Mouse.current.scroll.ReadValue().y : 0f;

        public bool AscendHeld => Keyboard.current != null && Keyboard.current.spaceKey.isPressed;
        public bool DescendHeld => Keyboard.current != null && Keyboard.current.leftCtrlKey.isPressed;
        public bool ShipAscendHeld => Keyboard.current != null && Keyboard.current.rKey.isPressed;
        public bool ShipDescendHeld => Keyboard.current != null && Keyboard.current.fKey.isPressed;
        public bool ShipLandingPressed => JumpPressed;
        public bool BoostHeld => Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed;
        public bool RollLeftHeld => Keyboard.current != null && Keyboard.current.qKey.isPressed;
        public bool RollRightHeld => Keyboard.current != null && Keyboard.current.eKey.isPressed;
        public bool AssistTogglePressed => Keyboard.current != null && Keyboard.current.xKey.wasPressedThisFrame;
        public bool LevelTogglePressed => Keyboard.current != null && Keyboard.current.hKey.wasPressedThisFrame;
        public bool AltitudeHoldTogglePressed => Keyboard.current != null && Keyboard.current.cKey.wasPressedThisFrame;

        public int TimeScaleStepPressed => GameInput.TimeScaleStepFromKeys(WasPressedFunc);
        public bool DemolishHeld => Keyboard.current != null && Keyboard.current.xKey.isPressed;
        public bool RepairPressed => Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame;
        public bool FlightTogglePressed => Keyboard.current != null && Keyboard.current.f5Key.wasPressedThisFrame;
        public bool InfiniteResourcesTogglePressed => Keyboard.current != null && Keyboard.current.f6Key.wasPressedThisFrame;
        public bool InventoryPressed => Keyboard.current != null && Keyboard.current.iKey.wasPressedThisFrame;
        public bool ShiftHeld => Keyboard.current != null && (Keyboard.current.leftShiftKey.isPressed || Keyboard.current.rightShiftKey.isPressed);
        public bool MapPressed => Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame;
        // 출시 빌드에서는 DevTools.CompiledIn 이 false 라 키를 읽지도 않는다
        public bool SandboxTogglePressed => DevTools.CompiledIn && Keyboard.current != null && Keyboard.current.f7Key.wasPressedThisFrame;
        public bool SatelliteLaunchPressed => Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame;
    }
}
