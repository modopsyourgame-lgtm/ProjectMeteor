using System;
using System.Collections;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 9차 3단계: 핵 목표를 좌표로 직접 입력하는 길. 잘못된 값은 거부하고 상태를 바꾸지 않으며, 맞는 값은 지도 클릭과 같은 미리보기 · 확인 절차
    /// (아군 건물 근처 추가 확인 · 경보 끝 결제 · 재장전)로 들어간다.
    /// </summary>
    public sealed partial class Phase6MapUiPlayTests
    {
        static readonly (string lat, string lon, string message)[] RejectedCoordinates =
        {
            ("", "10", CoordinateMath.MissingMessage), ("10", "", CoordinateMath.MissingMessage), (" ", " ", CoordinateMath.MissingMessage),
            ("abc", "10", CoordinateMath.LatitudeNumberMessage), ("10", "abc", CoordinateMath.LongitudeNumberMessage),
            ("100", "100", CoordinateMath.LatitudeRangeMessage),
            ("91", "0", CoordinateMath.LatitudeRangeMessage), ("-91", "0", CoordinateMath.LatitudeRangeMessage), ("90.0000001", "0", CoordinateMath.LatitudeRangeMessage),
            ("0", "181", CoordinateMath.LongitudeRangeMessage), ("0", "-181", CoordinateMath.LongitudeRangeMessage), ("0", "180.0001", CoordinateMath.LongitudeRangeMessage),
            ("NaN", "0", CoordinateMath.LatitudeNumberMessage), ("0", "Infinity", CoordinateMath.LongitudeNumberMessage), ("1e1", "0", CoordinateMath.LatitudeNumberMessage),
            ("1.2.3", "0", CoordinateMath.LatitudeNumberMessage), ("--5", "0", CoordinateMath.LatitudeNumberMessage), ("0", "1 2", CoordinateMath.LongitudeNumberMessage),
            ("12345678901234567", "0", CoordinateMath.LatitudeNumberMessage),
        };

        static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);

        /// <summary>미리보기 글자의 위도 · 경도 두 수를 읽는다 ("위도 12.35°\n경도 -56.79°\n...")</summary>
        static void ReadPreviewCoordinates(string info, out float latitude, out float longitude)
        {
            string[] lines = info.Split('\n');
            Assert.IsTrue(lines[0].StartsWith("위도 ") && lines[0].EndsWith("°"), "첫 줄: " + lines[0]);
            Assert.IsTrue(lines[1].StartsWith("경도 ") && lines[1].EndsWith("°"), "둘째 줄: " + lines[1]);
            latitude = Number(lines[0].Substring(3, lines[0].Length - 4)); longitude = Number(lines[1].Substring(3, lines[1].Length - 4));
        }

        [UnityTest]
        public IEnumerator P9Coordinates_RejectEveryBadValue_AndChangeNothing()
        {
            yield return Setup();
            MapController map = gm.MapUi; MapView view = map.View;
            Vector3 base0 = -view.Camera.transform.forward;
            NukeSilo silo = ArmedSilo(-base0);
            ResourceCost balance = gm.Wallet.Balance;
            map.ToggleStrike();
            Assert.AreEqual(MapStrikeMode.Pick, map.StrikeMode);
            foreach ((string lat, string lon, string message) in RejectedCoordinates)
            {
                Assert.IsFalse(map.SubmitCoordinates(lat, lon), "'" + lat + "' , '" + lon + "' 는 거부");
                Assert.AreEqual(MapStrikeMode.Pick, map.StrikeMode); Assert.IsNull(map.StrikeBody, "선택이 생기지 않는다");
                Assert.IsNull(map.SelectedSilo); StringAssert.Contains(message, map.StrikeInfo);
                Assert.IsFalse(view.StrikeConfirmButton.gameObject.activeInHierarchy, "발사 확인 버튼이 없다");
                Assert.AreEqual(NukeState.Idle, silo.State); Assert.AreEqual(balance, gm.Wallet.Balance);
                Assert.AreEqual(0, gm.MapMarkers.Entries.Count, "표식도 놓이지 않는다");
            }
        }

        [UnityTest]
        public IEnumerator P9Coordinates_ARejectedValueClearsAStalePreview_SoNoOldTargetCanBeConfirmed()
        {
            yield return Setup();
            MapController map = gm.MapUi;
            ArmedSilo(gm.Planet.Axis * -1f);
            map.ToggleStrike();
            Assert.IsTrue(map.SubmitCoordinates("10", "20"));
            Assert.AreEqual(MapStrikeMode.Preview, map.StrikeMode);
            Assert.IsFalse(map.SubmitCoordinates("10", "999"));
            Assert.AreEqual(MapStrikeMode.Pick, map.StrikeMode, "미리보기가 풀렸다");
            Assert.IsNull(map.StrikeBody); Assert.IsFalse(map.ConfirmStrike(), "낡은 목표를 확인할 수 없다");
        }

        [UnityTest]
        public IEnumerator P9Coordinates_AcceptTheBounds_AndPreviewTheSameWayAMapClickDoes()
        {
            yield return Setup();
            MapController map = gm.MapUi; MapView view = map.View;
            Vector3 front = -view.Camera.transform.forward;
            NukeSilo silo = ArmedSilo(front);
            map.ToggleStrike();
            foreach ((string lat, string lon) in new[] { ("90", "0"), ("-90", "0"), ("0", "180"), ("0", "-180"), ("0", "0"), ("-0", "-0"), ("12.3456", "-56.789"), ("45", "135.5"), (" 30,5 ", "+20") })
            {
                Assert.IsTrue(map.SubmitCoordinates(lat, lon), "'" + lat + "' , '" + lon + "' 는 받는다");
                Assert.AreEqual(MapStrikeMode.Preview, map.StrikeMode); Assert.AreSame(gm.Planet, map.StrikeBody); Assert.AreSame(silo, map.SelectedSilo);
                ReadPreviewCoordinates(map.StrikeInfo, out float shownLatitude, out float shownLongitude);
                float expectedLatitude = Number(lat.Trim().Replace(',', '.').TrimStart('+')), expectedLongitude = Number(lon.Trim().Replace(',', '.').TrimStart('+'));
                Assert.AreEqual(expectedLatitude, shownLatitude, .0051f, lat + " 위도가 미리보기에 그대로");
                float longitudeDifference = Mathf.Abs(Mathf.DeltaAngle(expectedLongitude, shownLongitude));
                // 극에서는 경도가 의미 없고 0 으로 보인다
                if (Mathf.Abs(expectedLatitude) < 89.99f) Assert.AreEqual(0f, longitudeDifference, .0051f, lon + " 경도가 미리보기에 그대로");
                StringAssert.Contains(" m", map.StrikeInfo); StringAssert.Contains("초", map.StrikeInfo);
                Assert.IsTrue(view.StrikeConfirmButton.gameObject.activeInHierarchy, "발사 확인 버튼이 생긴다");
                Assert.AreEqual(NukeState.Idle, silo.State, "미리보기는 발사하지 않는다");
            }
            // 지도 클릭으로 고른 점의 위도 · 경도를 그대로 입력하면 같은 목표 · 같은 사일로 · 같은 미리보기가 된다
            Vector3 clicked = Quaternion.AngleAxis(33f, view.Camera.transform.up) * front;
            Assert.IsTrue(map.AddAt(ScreenOnPlanet(clicked)));
            Vector3 clickedDirection = map.StrikeDirection; string clickedInfo = map.StrikeInfo; NukeSilo clickedSilo = map.SelectedSilo;
            ReadPreviewCoordinates(clickedInfo, out float clickedLat, out float clickedLon);
            Assert.IsTrue(map.SubmitCoordinates(clickedLat.ToString("F2", CultureInfo.InvariantCulture), clickedLon.ToString("F2", CultureInfo.InvariantCulture)));
            Assert.Less(Vector3.Angle(clickedDirection, map.StrikeDirection), .01f, "같은 곳 (소수 둘째 자리 입력)");
            Assert.AreSame(clickedSilo, map.SelectedSilo);
            Assert.AreEqual(clickedInfo, map.StrikeInfo, "표시 글자도 같다");
        }

        [UnityTest]
        public IEnumerator P9Coordinates_UseTheSameConfirmation_FriendlyWarning_PaymentAtTheEndOfTheAlarm_AndReload()
        {
            yield return Setup();
            MapController map = gm.MapUi; MapView view = map.View;
            Vector3 front = -view.Camera.transform.forward;
            NukeSilo silo = ArmedSilo(-front);
            ResourceCost start = gm.Wallet.Balance;
            Vector3 hq = gm.Planet.transform.InverseTransformPoint(gm.Headquarters.transform.position).normalized;
            Vector2 hqCoordinates = MapMath.LatitudeLongitude(hq, gm.Planet.transform.InverseTransformDirection(gm.Planet.Axis));
            map.ToggleStrike();
            // 본부 좌표 -> 미리보기 -> 첫 확인은 아군 경고 -> 둘째 확인에서 경보
            Assert.IsTrue(map.SubmitCoordinates(hqCoordinates.x.ToString("F4", CultureInfo.InvariantCulture), hqCoordinates.y.ToString("F4", CultureInfo.InvariantCulture)));
            Assert.AreEqual(MapStrikeMode.Preview, map.StrikeMode);
            Assert.IsFalse(map.ConfirmStrike()); Assert.AreEqual(MapStrikeMode.FriendlyWarning, map.StrikeMode); StringAssert.Contains("아군 건물", map.StrikeInfo);
            Assert.AreEqual(NukeState.Idle, silo.State); Assert.AreEqual(start, gm.Wallet.Balance);
            // 경고 상태에서 새 좌표를 넣으면 경고가 풀리고 다시 미리보기부터
            Assert.IsTrue(map.SubmitCoordinates(hqCoordinates.x.ToString("F4", CultureInfo.InvariantCulture), hqCoordinates.y.ToString("F4", CultureInfo.InvariantCulture)));
            Assert.AreEqual(MapStrikeMode.Preview, map.StrikeMode, "새 목표는 아군 경고를 다시 거친다");
            Assert.IsFalse(map.ConfirmStrike()); Assert.AreEqual(MapStrikeMode.FriendlyWarning, map.StrikeMode);
            Assert.IsTrue(map.ConfirmStrike());
            Assert.AreEqual(NukeState.Warning, silo.State); Assert.AreEqual(MapStrikeMode.Off, map.StrikeMode);
            Assert.AreEqual(start, gm.Wallet.Balance, "결제는 경보가 끝날 때다");
            silo.Tick(gm.Config.nuke.warningSeconds + .05f);
            Assert.AreEqual(NukeState.Launching, silo.State);
            Assert.AreEqual(start - new ResourceCost(0, gm.Config.nuke.warheadCost), gm.Wallet.Balance, "경보가 끝나는 순간 탄두값이 한 번 빠진다");
            Assert.Greater(silo.ReloadRemaining, 0f, "재장전이 시작된다");
            // 재장전 중에는 같은 사일로로 새 목표를 확인할 수 없다
            map.ToggleStrike();
            Assert.IsFalse(map.SubmitCoordinates("10", "10"));
            StringAssert.Contains("경보·발사·재장전", map.StrikeInfo);
        }

        [UnityTest]
        public IEnumerator P9Coordinates_TheInputBoxesAndButtonDoTheSameThing_WithTypedKeys()
        {
            yield return Setup();
            MapController map = gm.MapUi; MapView view = map.View;
            ArmedSilo(view.Camera.transform.forward);
            map.ToggleStrike();
            view.LatitudeField.SetValue(string.Empty); view.LongitudeField.SetValue(string.Empty);
            foreach (char c in "-12.5") view.LatitudeField.Type(c);
            foreach (char c in "34,5") view.LongitudeField.Type(c);
            Assert.AreEqual("-12.5", view.LatitudeField.Value); Assert.AreEqual("34,5", view.LongitudeField.Value);
            view.CoordinateButton.onClick.Invoke();
            Assert.AreEqual(MapStrikeMode.Preview, map.StrikeMode);
            ReadPreviewCoordinates(map.StrikeInfo, out float lat, out float lon);
            Assert.AreEqual(-12.5f, lat, .006f); Assert.AreEqual(34.5f, lon, .006f);
            // 길이 한도 (16) 와 허용 문자
            view.LatitudeField.SetValue(string.Empty);
            foreach (char c in "12345678901234567890") view.LatitudeField.Type(c);
            Assert.AreEqual(CoordinateMath.MaxTextLength, view.LatitudeField.Value.Length);
            view.LatitudeField.SetValue(string.Empty);
            foreach (char c in "a-1e+2 x") view.LatitudeField.Type(c);
            Assert.AreEqual("-1+2", view.LatitudeField.Value, "숫자 · 점 · 쉼표 · 부호만 들어간다");
        }
        [UnityTest]
        public IEnumerator P9Coordinates_RealKeyboardEvents_TypeIntoTheBoxes_EnterPreviews_AndTheFirstEscOnlyDropsTheFocus()
        {
            yield return Setup();
            MapController map = gm.MapUi; MapView view = map.View;
            Vector3 front = -view.Camera.transform.forward;
            ArmedSilo(-front);
            InputSettings.BackgroundBehavior savedBackground = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode savedEditor = InputSystem.settings.editorInputBehaviorInPlayMode;
            Keyboard keyboard = null;
            try
            {
                // 배치 모드에는 게임 창 포커스가 없어 키 상태 이벤트가 걸러질 수 있으므로 시험 동안만 포커스를 무시한다 (끝나면 되돌린다)
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                keyboard = InputSystem.AddDevice<Keyboard>(); keyboard.MakeCurrent();
                map.ToggleStrike(); map.RefreshNow(); yield return null;
                view.LatitudeField.Focus();
                foreach (char c in "100") InputSystem.QueueTextEvent(keyboard, c);
                yield return null;
                view.CoordinateButton.onClick.Invoke();
                StringAssert.Contains(CoordinateMath.MissingMessage, map.StrikeInfo);
                view.LongitudeField.Focus();
                foreach (char c in "100") InputSystem.QueueTextEvent(keyboard, c);
                yield return null;
                Assert.AreEqual("100", view.LatitudeField.Value);
                Assert.AreEqual("100", view.LongitudeField.Value);
                view.CoordinateButton.onClick.Invoke();
                StringAssert.Contains(CoordinateMath.LatitudeRangeMessage, map.StrikeInfo);
                view.LatitudeField.SetValue("0");
                view.LongitudeField.SetValue(string.Empty);
                foreach (char c in "1..2") InputSystem.QueueTextEvent(keyboard, c);
                yield return null;
                view.CoordinateButton.onClick.Invoke();
                StringAssert.Contains(CoordinateMath.LongitudeNumberMessage, map.StrikeInfo);
                view.LatitudeField.SetValue(string.Empty);
                view.LongitudeField.SetValue(string.Empty);
                view.LatitudeField.Focus(); Assert.IsTrue(view.LatitudeField.Focused); Assert.IsTrue(view.CoordinateFieldFocused);
                foreach (char c in "-12.5x") InputSystem.QueueTextEvent(keyboard, c);
                yield return null;
                Assert.AreEqual("-12.5", view.LatitudeField.Value, "부호 · 숫자 · 소수점만 들어간다");
                // 첫 Esc 는 칸의 포커스만 풀고 지도는 그대로 열려 있다
                input.UnlockCursorPressed = true; yield return null; input.UnlockCursorPressed = false; yield return null;
                Assert.IsFalse(view.CoordinateFieldFocused, "첫 Esc: 포커스 해제"); Assert.IsTrue(map.IsOpen, "지도는 그대로");
                view.LongitudeField.Focus();
                foreach (char c in "34,5") InputSystem.QueueTextEvent(keyboard, c);
                yield return null;
                Assert.AreEqual("34,5", view.LongitudeField.Value);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Enter)); yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState()); yield return null; yield return null;
                Assert.AreEqual(MapStrikeMode.Preview, map.StrikeMode, "Enter 가 좌표를 제출한다"); Assert.AreEqual(StrikeSource.Coordinates, map.Source);
                ReadPreviewCoordinates(map.StrikeInfo, out float lat, out float lon);
                Assert.AreEqual(-12.5f, lat, .006f); Assert.AreEqual(34.5f, lon, .006f);
                Assert.IsFalse(view.CoordinateFieldFocused, "제출 뒤 포커스가 풀렸다");
                // 둘째 Esc 는 지도를 닫는다
                input.UnlockCursorPressed = true; yield return null; input.UnlockCursorPressed = false; yield return null;
                Assert.IsFalse(map.IsOpen, "포커스가 없을 때의 Esc 는 지도를 닫는다");
            }
            finally
            {
                InputSystem.settings.backgroundBehavior = savedBackground; InputSystem.settings.editorInputBehaviorInPlayMode = savedEditor;
                if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            }
        }
    }
}
