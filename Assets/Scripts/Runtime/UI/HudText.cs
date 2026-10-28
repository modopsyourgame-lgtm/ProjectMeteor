using System;
using System.Globalization;
using System.Text;

namespace ProjectMeteor
{
    /// <summary>
    /// 전역 HUD 의 문구 (2차 10단계, 순수 함수 - Unity 객체를 모른다). 화면 갱신은 <b>내용이 바뀔 때만</b> 이 함수로 문자열을 새로 만든다:
    /// 호출하는 쪽이 정수 키(미터 · 개수 · 초 · 10분의 1초)가 바뀐 것을 확인한 뒤에 부르므로, 정상 상태의 프레임에는 이 함수도 문자열 할당도 없다.
    /// 그래서 함수의 입력은 '화면에 보이는 정수'다 (실수를 받으면 같은 문구에 다른 입력이 생겨 키와 문구가 어긋난다).
    /// 3차 2단계: 로켓 목적지 선택 화면과 비행 중 줄의 문구는 없어졌고, 우주선 계기 패널(<see cref="HudShipPanel"/>)의 문구가 생겼다.
    /// </summary>
    public static class HudText
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // ── 현재 있는 천체 ──────────────────────────────────────

        /// <summary>천체 이름이 없을 때(서 있는 천체가 없음 · 플레이어 없음 · 우주선에서 가까운 천체를 아직 모름) 쓰는 표시</summary>
        public const string NoBodyName = "-";

        /// <summary>현재 있는 천체 줄. 예: "현재 천체  행성", "현재 천체  소행성 L1"</summary>
        public static string Location(string bodyName)
        {
            return "현재 천체  " + (string.IsNullOrEmpty(bodyName) ? NoBodyName : bodyName);
        }

        /// <summary>초를 10분의 1초 정수로 (반올림, 음수는 0). 웨이브 패널의 '다음 웨이브까지' 줄의 키이자 문구의 입력이다.</summary>
        public static int Tenths(float seconds)
        {
            return (int)Math.Floor(Math.Max(0.0, seconds) * 10.0 + 0.5);
        }

        // ── 낙하 허용 구역 ──────────────────────────────────────

        /// <summary>미터 실수를 정수 미터로 (반올림, 음수는 0). 낙하 구역 줄의 키이자 문구의 입력이다.</summary>
        public static int Meters(double meters)
        {
            return (int)Math.Floor(Math.Max(0.0, meters) + 0.5);
        }

        /// <summary>
        /// 낙하 허용 구역 줄. 예: "낙하 구역 반경 1,250 m / 행성 전체 18,850 m (6.6%)". 최대(구 전체)에 이르면 "낙하 구역 반경 행성 전체 (18,850 m)".
        /// 퍼센트는 정수 미터 입력으로 계산한다 (표시된 두 수의 비와 항상 같다).
        /// </summary>
        public static string DropZone(int radiusMeters, int maxMeters, bool entirePlanet)
        {
            string max = maxMeters.ToString("N0", Inv);
            if (entirePlanet) return "낙하 구역 반경 행성 전체 (" + max + " m)";
            double percent = maxMeters > 0 ? radiusMeters * 100.0 / maxMeters : 100.0;
            return "낙하 구역 반경 " + radiusMeters.ToString("N0", Inv) + " m / 행성 전체 " + max + " m (" + percent.ToString("0.0", Inv) + "%)";
        }

        // ── 탐지 운석 ───────────────────────────────────────────

        /// <summary>탐지 운석 줄. 예: "탐지 운석 12 / 전체 15" (비행 중 운석이 없으면 "탐지 운석 0 / 전체 0")</summary>
        public static string Detection(int detected, int total)
        {
            return "탐지 운석 " + detected.ToString(Inv) + " / 전체 " + total.ToString(Inv);
        }

        // ── 보호막 ──────────────────────────────────────────────

        /// <summary>초를 분:초 로. 예: 0 -> "0:00", 59 -> "0:59", 60 -> "1:00", 599 -> "9:59", 600 -> "10:00"</summary>
        public static string MinutesSeconds(int totalSeconds)
        {
            int t = Math.Max(0, totalSeconds);
            return (t / 60).ToString(Inv) + ":" + (t % 60).ToString("00", Inv);
        }

        /// <summary>
        /// 보호막 요약 줄. 가동(전력이 있고 켜져 있음) / 재가동(체력 0 으로 꺼져 카운트다운 중) / 무전력(전력이 없어 돔이 꺼져 있음)의 수를 센다 - 세 가지는 겹치지 않는다.
        /// 0 인 항목은 쓰지 않는다. 재가동이 있으면 그 뒤에 가장 빠른 재가동 남은 시간, 가동이 있으면 끝에 가장 낮은 체력 비율.
        /// 예: "보호막 3기: 가동 2 · 재가동 1 (가장 빠른 9:42) · 가장 낮은 체력 35%". 보호막이 하나도 없으면 빈 문자열(줄 숨김).
        /// </summary>
        public static string ShieldSummary(int active, int restarting, int noPower, int lowestHealthPercent, int earliestRestartSeconds)
        {
            int total = active + restarting + noPower;
            if (total <= 0) return string.Empty;
            var sb = new StringBuilder("보호막 ");
            sb.Append(total.ToString(Inv)).Append("기: ");
            bool first = true;
            if (active > 0)
            {
                sb.Append("가동 ").Append(active.ToString(Inv));
                first = false;
            }
            if (restarting > 0)
            {
                if (!first) sb.Append(" · ");
                sb.Append("재가동 ").Append(restarting.ToString(Inv)).Append(" (가장 빠른 ").Append(MinutesSeconds(earliestRestartSeconds)).Append(')');
                first = false;
            }
            if (noPower > 0)
            {
                if (!first) sb.Append(" · ");
                sb.Append("무전력 ").Append(noPower.ToString(Inv));
            }
            if (active > 0)
            {
                sb.Append(" · 가장 낮은 체력 ").Append(Math.Min(100, Math.Max(0, lowestHealthPercent)).ToString(Inv)).Append('%');
            }
            return sb.ToString();
        }

        /// <summary>보호막 이름: 천체 이름 + 그 천체 위 번호(지은 순서, 1부터). 예: "행성 #1", "소행성 L2 #3"</summary>
        public static string ShieldName(string bodyName, int number)
        {
            return (string.IsNullOrEmpty(bodyName) ? NoBodyName : bodyName) + " #" + number.ToString(Inv);
        }

        /// <summary>재가동 중인 보호막 한 줄. 예: "  · 행성 #1  재가동 9:42" (이름은 <see cref="ShieldName"/>)</summary>
        public static string ShieldRestartLine(string shieldName, int remainingSeconds)
        {
            return "  · " + shieldName + "  재가동 " + MinutesSeconds(remainingSeconds);
        }

        /// <summary>목록에 다 못 넣은 재가동 보호막 수. 예: "  · 외 2기"</summary>
        public static string ShieldOverflowLine(int more)
        {
            return "  · 외 " + more.ToString(Inv) + "기";
        }

        // ── 우주선 계기 패널 (3차 2단계) ────────────────────────

        /// <summary>
        /// 실수 값(속도 m/s · 고도 m · 경사 도)을 화면에 보이는 정수로 (반올림, 음수 · NaN 은 0). 계기 패널 줄의 키이자 문구의 입력이다.
        /// </summary>
        public static int Whole(float value)
        {
            if (float.IsNaN(value)) return 0;
            double rounded = Math.Floor(Math.Max(0.0, value) + 0.5);
            return rounded >= int.MaxValue ? int.MaxValue : (int)rounded;
        }

        /// <summary>속도 줄. 예: "속도  123 m/s" (가장 가까운 천체의 지표 기준 상대 속도, 정수 m/s)</summary>
        public static string ShipSpeed(int metersPerSecond)
        {
            return "속도  " + Math.Max(0, metersPerSecond).ToString(Inv) + " m/s";
        }

        /// <summary>
        /// 가장 가까운 천체와 고도 줄. 예: "행성  고도 432 m", "소행성 L1  고도 85 m".
        /// 가까운 천체를 모르면 줄 전체가 "-" 이다 (고도는 그 천체의 지표로부터 잰 값이라 천체 없이는 뜻이 없다).
        /// </summary>
        public static string ShipAltitude(string bodyName, int altitudeMeters)
        {
            if (string.IsNullOrEmpty(bodyName)) return NoBodyName;
            return bodyName + "  고도 " + Math.Max(0, altitudeMeters).ToString(Inv) + " m";
        }

        /// <summary>착륙 한계(경사 도 · 속도 m/s)의 표시 정수: 소수는 내린다 (25.9도 -> 25). 0 이하 · NaN 은 0</summary>
        public static int Limit(float limit)
        {
            if (float.IsNaN(limit) || limit <= 0f) return 0;
            double floored = Math.Floor((double)limit);
            return floored >= int.MaxValue ? int.MaxValue : (int)floored;
        }

        /// <summary>
        /// 한계를 넘었다고 알리는 값(경사 · 속도)의 표시 정수: 반올림한 값이 표시 한계(<see cref="Limit"/>) 이하로 보이면 한계 + 1 로 올린다.
        /// 접지 판정은 실수로 하므로 경사 25.4도는 이미 '불가'인데 반올림하면 25 라, 그대로 쓰면 '경사 25도 / 최대 25도' 처럼 표시된 두 수가 불가 이유와 어긋난다.
        /// </summary>
        public static int OverLimit(float value, float limit)
        {
            int shown = Whole(value);
            int floor = Limit(limit);
            return floor >= int.MaxValue ? shown : Math.Max(shown, floor + 1);
        }

        /// <summary>
        /// 착륙 줄에 보이는 숫자 넷(정수 키). <b>문구에 쓰이지 않는 숫자는 0</b> 이다 - 멀다 · 가능일 때는 경사 · 속도가 매 프레임 달라져도 넷 모두 0 이라 키가 그대로이고 문자열을 만들지 않는다.
        /// 경사 불가: 경사 + 한계 / 속도 불가: 속도 + 한계 / 둘 다: 경사 + 속도 (한계는 문구에 없다). 넘은 값은 <see cref="OverLimit"/>, 한계는 <see cref="Limit"/> 로 구한다.
        /// </summary>
        public static void ShipLandingNumbers(LandingReadiness readiness, float tiltDeg, float relativeSpeed, float maxTiltDeg, float maxSpeed,
            out int tilt, out int speed, out int limitTilt, out int limitSpeed)
        {
            tilt = 0;
            speed = 0;
            limitTilt = 0;
            limitSpeed = 0;
            switch (readiness)
            {
                case LandingReadiness.TooTilted:
                    tilt = OverLimit(tiltDeg, maxTiltDeg);
                    limitTilt = Limit(maxTiltDeg);
                    break;
                case LandingReadiness.TooFast:
                    speed = OverLimit(relativeSpeed, maxSpeed);
                    limitSpeed = Limit(maxSpeed);
                    break;
                case LandingReadiness.TiltedAndFast:
                    tilt = OverLimit(tiltDeg, maxTiltDeg);
                    speed = OverLimit(relativeSpeed, maxSpeed);
                    break;
            }
        }

        /// <summary>
        /// 착륙 줄 (지금 접지하면 어떻게 되는가, <see cref="LandingReadiness"/> 별). 입력은 <see cref="ShipLandingNumbers"/> 가 구한 화면에 보이는 정수다.
        ///   Away          "착륙: -"                                   착륙할 만큼 가깝지 않다 (흐린 글자)
        ///   Ready         "착륙: 가능"                                (초록)
        ///   TooTilted     "착륙: 불가 (경사 31도 / 최대 25도)"          (경고색)
        ///   TooFast       "착륙: 불가 (속도 14 m/s / 최대 10)"          (경고색)
        ///   TiltedAndFast "착륙: 불가 (경사 31도 · 속도 14 m/s)"        (경고색)
        /// </summary>
        public static string ShipLanding(LandingReadiness readiness, int tiltDeg, int speed, int maxTiltDeg, int maxSpeed)
        {
            switch (readiness)
            {
                case LandingReadiness.Ready:
                    return "착륙: 가능";
                case LandingReadiness.TooTilted:
                    return "착륙: 불가 (경사 " + tiltDeg.ToString(Inv) + "도 / 최대 " + maxTiltDeg.ToString(Inv) + "도)";
                case LandingReadiness.TooFast:
                    return "착륙: 불가 (속도 " + speed.ToString(Inv) + " m/s / 최대 " + maxSpeed.ToString(Inv) + ")";
                case LandingReadiness.TiltedAndFast:
                    return "착륙: 불가 (경사 " + tiltDeg.ToString(Inv) + "도 · 속도 " + speed.ToString(Inv) + " m/s)";
                default:
                    return "착륙: -";
            }
        }

        /// <summary>보조 장치 줄. 예: "감속 보조 켜짐 [X]   수평 보정 꺼짐 [H]" (감속 보조 X 키 · 수평 자동 보정 H 키의 지금 상태)</summary>
        public static string ShipAssist(bool assistOn, bool levelOn)
        {
            return "감속 보조 " + (assistOn ? "켜짐" : "꺼짐") + " [X]   수평 보정 " + (levelOn ? "켜짐" : "꺼짐") + " [H]";
        }

        /// <summary>착륙해 있을 때만 보이는 하차 안내 줄</summary>
        public const string ShipDisembark = "[E] 하차";

        // ── 건설 메뉴: 전선 도구 안내 ───────────────────────────

        /// <summary>
        /// 전선 도구를 들었을 때 건설 메뉴 아래의 안내. 첫 건물을 아직 안 골랐으면 "좌클릭: 첫 번째 건물 선택", 일반 건물을 골랐으면 기존 "좌클릭: 두 번째 건물 선택 (이미 연결돼 있으면 끊김)",
        /// 송신기/수신기를 골랐으면 짝짓기 안내(<see cref="RelayRules.PairingHint"/>). wrapPairing 이면 건설 메뉴 폭에 맞게 두 줄로 나눈 안내(<see cref="RelayRules.PairingHintWrapped"/>) - 화면은 이쪽을 쓴다.
        /// </summary>
        public static string WireHint(bool hasFirst, BuildingKind firstKind, bool wrapPairing = false)
        {
            if (!hasFirst) return "좌클릭: 첫 번째 건물 선택";
            if (RelayRules.IsRelay(firstKind)) return wrapPairing ? RelayRules.PairingHintWrapped(firstKind) : RelayRules.PairingHint(firstKind);
            return "좌클릭: 두 번째 건물 선택 (이미 연결돼 있으면 끊김)";
        }
    }
}
