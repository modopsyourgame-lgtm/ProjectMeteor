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
    /// 3차 3단계: 전선 도구 안내(<see cref="WireHint"/>) · 전선 미리보기 정보 줄(<see cref="WirePreviewLine"/>, 정수 미터 키 <see cref="WireMeters"/>) · 조준 건물의 전선 줄(<see cref="WireUsage"/>)의 문구가 새 전선 규칙으로 바뀌거나 생겼다.
    /// 5차 1단계: 우상단 웨이브 패널의 문구(<see cref="WavePanel"/>: 1줄 웨이브 번호 + 시간 배속 태그, 2줄 '운석 착탄까지') 와 길게 누르기 진행 라벨(<see cref="HoldLabel"/>)이 생겼다.
    /// </summary>
    public static class HudText
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>개발 도구 상태의 네 문구. 고정 문자열을 반환하므로 같은 상태 조회에는 할당이 없다.</summary>
        public static string DevToolStatus(bool flight, bool infiniteResources)
        {
            if (flight) return infiniteResources ? "비행 · 무한 자원" : "비행";
            return infiniteResources ? "무한 자원" : string.Empty;
        }

        // ── 현재 있는 천체 ──────────────────────────────────────

        /// <summary>천체 이름이 없을 때(서 있는 천체가 없음 · 플레이어 없음 · 우주선에서 가까운 천체를 아직 모름) 쓰는 표시</summary>
        public const string NoBodyName = "-";

        /// <summary>현재 있는 천체 줄. 예: "현재 천체  행성", "현재 천체  소행성 L1"</summary>
        public static string Location(string bodyName)
        {
            return "현재 천체  " + (string.IsNullOrEmpty(bodyName) ? NoBodyName : bodyName);
        }

        // ── 플레이어 위도 · 경도 (9차 3단계) ─────────────────────

        /// <summary>도(실수)를 100분의 1 도 정수로 (반올림, 음수 포함). 위도 · 경도 칸의 키이자 문구의 입력이다.</summary>
        public static int CentiDegrees(double degrees)
        {
            return (int)Math.Floor(degrees * 100.0 + 0.5);
        }

        /// <summary>
        /// 이전에 보인 값(previous, 100분의 1 도)이 있으면 새 값이 그 값에서 0.6 단위(100분의 1 도) 이상 벗어났을 때만 새 정수를 돌려주고 아니면 이전 값을 그대로 준다.
        /// 반올림 경계(예: 12.345도)에서 걷다 서다 해도 글자가 깜박이며 매 프레임 다시 쓰이지 않게 하는 히스테리시스다. wrap360 이면 경도처럼 360도(36,000 단위) 주기로 거리를 잰다.
        /// </summary>
        public static int StableCentiDegrees(double degrees, bool hasPrevious, int previous, bool wrap360)
        {
            double scaled = degrees * 100.0;
            if (hasPrevious)
            {
                double difference = scaled - previous;
                if (wrap360)
                {
                    difference %= 36000.0;
                    if (difference > 18000.0) difference -= 36000.0;
                    else if (difference < -18000.0) difference += 36000.0;
                }
                if (Math.Abs(difference) < 0.6) return previous;
            }
            return (int)Math.Floor(scaled + 0.5);
        }

        /// <summary>플레이어 위치 줄. 예: "위도 12.34°  경도 -56.78°" (소수 둘째 자리, 핵 목표 미리보기와 같다). 정수 입력만 받는다 - -0.00 은 만들어지지 않는다.</summary>
        public static string Coordinates(int latitudeCenti, int longitudeCenti)
        {
            return "위도 " + Centi(latitudeCenti) + "°  경도 " + Centi(longitudeCenti) + "°";
        }

        static string Centi(int value)
        {
            long v = value;
            string sign = v < 0 ? "-" : string.Empty;
            if (v < 0) v = -v;
            return sign + (v / 100).ToString(Inv) + "." + (v % 100).ToString("00", Inv);
        }

        /// <summary>
        /// 초(또는 배율)를 10분의 1 정수로 (반올림, 음수는 0). 5차 1단계부터 웨이브 패널의 착탄 줄은 <see cref="ImpactEta.DisplayValue"/> 의 키를 쓰고, 이 함수는 '실제 배속' 의 10분의 1 키에 쓴다.
        /// 입력이 NaN · 무한대면 정의되지 않은 캐스트가 되므로 호출하는 쪽이 먼저 거른다 (<see cref="ImpactEta"/> 가 거른다).
        /// </summary>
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
        ///   Away          "접지: -"                                   착륙할 만큼 가깝지 않다 (흐린 글자)
        ///   Ready         "접지: 가능"                                (초록)
        ///   TooTilted     "접지: 불가 (경사 31도 / 최대 25도)"          (경고색)
        ///   TooFast       "접지: 불가 (속도 14 m/s / 최대 10)"          (경고색)
        ///   TiltedAndFast "접지: 불가 (경사 31도 · 속도 14 m/s)"        (경고색)
        /// </summary>
        public static string ShipLanding(LandingReadiness readiness, int tiltDeg, int speed, int maxTiltDeg, int maxSpeed)
        {
            switch (readiness)
            {
                case LandingReadiness.Ready:
                    return "접지: 가능";
                case LandingReadiness.TooTilted:
                    return "접지: 불가 (경사 " + tiltDeg.ToString(Inv) + "도 / 최대 " + maxTiltDeg.ToString(Inv) + "도)";
                case LandingReadiness.TooFast:
                    return "접지: 불가 (속도 " + speed.ToString(Inv) + " m/s / 최대 " + maxSpeed.ToString(Inv) + ")";
                case LandingReadiness.TiltedAndFast:
                    return "접지: 불가 (경사 " + tiltDeg.ToString(Inv) + "도 · 속도 " + speed.ToString(Inv) + " m/s)";
                default:
                    return "접지: -";
            }
        }

        /// <summary>보조 장치 줄. 예: "감속 보조 켜짐 [X]   수평 보정 꺼짐 [H]" (감속 보조 X 키 · 수평 자동 보정 H 키의 지금 상태)</summary>
        /// <summary>고도 줄의 고도 자동 유지 옵션 표시 (9차 6단계): 옵션이 켜졌는지와 토글 키</summary>
        public static string ShipAltitudeHold(bool on) => "유지 " + (on ? "켬" : "끔") + " [C]";

        public static string ShipAssist(bool assistOn, bool levelOn)
        {
            return "감속 보조 " + (assistOn ? "켜짐" : "꺼짐") + " [X]   수평 보정 " + (levelOn ? "켜짐" : "꺼짐") + " [H]";
        }

        /// <summary>착륙해 있을 때만 보이는 하차 안내 줄</summary>
        public const string ShipDisembark = "[E] 하차";

        // ── 건설 메뉴: 전선 도구 안내 (3차 3단계에서 전선 규칙과 함께 바뀌었다) ───────────────

        /// <summary>
        /// 전선 도구를 들고 첫 건물을 아직 안 골랐을 때의 안내. 건설 메뉴 글자 폭(450px)에는 한 줄이 빠듯해(약 415px) 화면에는 ' · ' 에서 두 줄로 나눈 <see cref="WireHintStartWrapped"/> 를 쓴다.
        /// </summary>
        public const string WireHintStart = "좌클릭: 시작 건물 선택 · 우클릭: 전선 철거";

        /// <summary><see cref="WireHintStart"/> 를 ' · ' 에서 두 줄로 나눈 것 (줄바꿈으로 이어진 하나의 문자열)</summary>
        public const string WireHintStartWrapped = "좌클릭: 시작 건물 선택\n우클릭: 전선 철거";

        /// <summary>
        /// 전선 도구로 첫 건물을 골랐을 때의 안내: 다른 건물을 이을 수도, 빈 땅을 눌러 전선 기둥 Mk1 을 자동으로 세우며 이을 수도 있다. 한 줄은 약 530px 라 메뉴 폭을 넘어 화면에는 <see cref="WireHintNextWrapped"/> 를 쓴다.
        /// </summary>
        public const string WireHintNext = "좌클릭: 다른 건물 또는 빈 땅(기둥 자동 설치) · 우클릭: 선택 취소";

        /// <summary><see cref="WireHintNext"/> 를 '(' 앞에서 두 줄로 나눈 것 (첫 줄 약 280px, 둘째 줄 약 350px)</summary>
        public const string WireHintNextWrapped = "좌클릭: 다른 건물 또는 빈 땅\n(기둥 자동 설치) · 우클릭: 선택 취소";

        /// <summary>
        /// 전선 도구를 들었을 때 건설 메뉴 아래의 안내:
        ///   첫 건물을 아직 안 골랐으면  "좌클릭: 시작 건물 선택 · 우클릭: 전선 철거"
        ///   첫 건물을 골랐으면          "좌클릭: 다른 건물 또는 빈 땅(기둥 자동 설치) · 우클릭: 선택 취소"
        ///   송신기/수신기를 골랐고 Shift 를 누르며 반대 종류 송수신기를 조준 중이면 짝짓기 안내 (<see cref="RelayRules.PairingHint"/>)
        /// Shift 를 누르지 않으면 송수신기끼리도 일반 전선이다(연결 수 1). 반대 종류를 조준하지 않는 동안도 전선 안내다.
        /// wrap 이면 건설 메뉴 폭에 맞게 두 줄로 나눈 안내를 돌려준다 (짝짓기 안내는 <see cref="RelayRules.PairingHintWrapped"/>) - 화면은 이쪽을 쓴다.
        /// pairingAimed 는 송수신기를 골랐고 Shift 를 누르며 반대 종류를 조준 중인가(금빛 짝짓기 미리보기가 떠 있는가). 호출하는 HUD 가 현재 입력 상태를 전달한다.
        /// </summary>
        public static string WireHint(bool hasFirst, BuildingKind firstKind, bool wrap = false, bool pairingAimed = true)
        {
            if (!hasFirst) return wrap ? WireHintStartWrapped : WireHintStart;
            if (pairingAimed && RelayRules.IsRelay(firstKind)) return wrap ? RelayRules.PairingHintWrapped(firstKind) : RelayRules.PairingHint(firstKind);
            return wrap ? WireHintNextWrapped : WireHintNext;
        }

        /// <summary>
        /// 전선 미리보기의 정수 미터 둘 (길이, 최대): 최대는 소수를 내리고(<see cref="Limit"/>) 길이는 반올림하되 판정과 어긋나지 않게 맞춘다 -
        /// 너무 길면(<paramref name="tooLong"/>) 길이가 최대보다 크게 보이고(100.4m 가 '100m / 최대 100m' 로 보이지 않게), 그 밖에는 최대를 넘지 않는다. 미리보기 정보 줄의 키이자 문구의 입력이다.
        /// </summary>
        public static void WireMeters(double length, float maxLength, bool tooLong, out int lengthShown, out int maxShown)
        {
            maxShown = Limit(maxLength);
            int rounded = Meters(length);
            lengthShown = tooLong ? Math.Max(rounded, maxShown < int.MaxValue ? maxShown + 1 : maxShown) : Math.Min(rounded, maxShown);
        }

        /// <summary>
        /// 전선 도구로 첫 건물을 고른 뒤 조준하는 곳까지의 미리보기 정보 줄 (판정 <see cref="WireCheck"/> 별). 입력은 <see cref="WireMeters"/> 가 구한 화면에 보이는 정수다.
        ///   Ok (건물)      1줄 길이/최대, 2줄 "비용 나무 3 · 광석 0"
        ///   Ok (빈 땅)     1줄 길이/최대, 2줄 "기둥 포함 비용 나무 18 · 광석 5" (기둥 + 전선)
        ///   TooLong        "너무 김 (123m / 최대 100m)"
        ///   CapacityA / B  "시작 건물 연결 가득" / "대상 건물 연결 가득"
        ///   Funds          "자원 부족 (필요 나무 18 · 광석 5)"
        ///   DifferentBody  "다른 천체"    Duplicate  "이미 이어짐"    NoPlacement  "자리 없음"    RelayPair  "송수신기끼리는 전선 불가"
        ///   Self           빈 문자열 (보여 줄 정보가 없다 - 첫 건물을 가리키는 중)
        /// Ok 가 아닌 줄은 화면에서 경고색으로 쓴다.
        /// </summary>
        public static string WirePreviewLine(WireCheck check, int lengthMeters, int maxMeters, ResourceCost cost, bool toGround)
        {
            switch (check)
            {
                case WireCheck.Ok:
                    return "길이 " + lengthMeters.ToString(Inv) + "m / 최대 " + maxMeters.ToString(Inv) + "m\n" + (toGround ? "기둥 포함 비용 " : "비용 ") + cost;
                case WireCheck.TooLong:
                    return "너무 김 (" + lengthMeters.ToString(Inv) + "m / 최대 " + maxMeters.ToString(Inv) + "m)";
                case WireCheck.CapacityA:
                    return "시작 건물 연결 가득";
                case WireCheck.CapacityB:
                    return "대상 건물 연결 가득";
                case WireCheck.Funds:
                    return "자원 부족 (필요 " + cost + ")";
                case WireCheck.DifferentBody:
                    return "다른 천체";
                case WireCheck.Duplicate:
                    return "이미 이어짐";
                case WireCheck.NoPlacement:
                    return "자리 없음";
                case WireCheck.RelayPair:
                    return "송수신기끼리는 전선 불가";
                default:
                    return string.Empty;
            }
        }

        /// <summary>
        /// 조준 건물 정보 패널의 전선 줄: 이은 전선 수 / 이을 수 있는 수. 예: "전선 연결 1/1", "전선 연결 3/7".
        /// 전선만 센다 - 송전탑의 근접 자동 연결과 송수신기의 짝은 세지 않는다 (<see cref="PowerNetwork.WireCountOf"/>, <see cref="Building.WireCapacity"/>).
        /// </summary>
        public static string WireUsage(int used, int capacity)
        {
            return "전선 연결 " + Math.Max(0, used).ToString(Inv) + "/" + Math.Max(0, capacity).ToString(Inv);
        }

        // ── 우상단 웨이브 패널 (5차 1단계) ──────────────────────

        /// <summary>착탄 줄의 앞머리 (뒤에 시간 또는 '-')</summary>
        public const string ImpactPrefix = "운석 착탄까지 ";

        /// <summary>게임오버일 때 착탄 줄 대신 보이는 문구 (예전 '다음 웨이브까지' 줄도 게임오버에는 이렇게 끝났다)</summary>
        public const string WaveEnded = "종료";

        /// <summary>
        /// 착탄 시간의 숫자. 입력은 <see cref="ImpactEta.DisplayValue"/> 가 정한 화면에 보이는 정수와 모드다:
        /// 10분의 1초 모드(tenths=true)면 95 -> "9.5", 정수 초 모드면 203 -> "203". 음수는 0.
        /// </summary>
        public static string ImpactNumber(int value, bool tenths)
        {
            int v = Math.Max(0, value);
            return tenths ? (v / 10).ToString(Inv) + "." + (v % 10).ToString(Inv) : v.ToString(Inv);
        }

        /// <summary>
        /// 웨이브 패널 2줄 (게임오버가 아닐 때). 숫자 부분만 굵게 한다.
        ///   Exact     "운석 착탄까지 <b>N</b>초"            떨어지는 운석 / 생성 대기 중인 운석 중 가장 먼저 닿을 것
        ///   Estimate  "운석 착탄까지 약 <b>N</b>초"         운석이 없을 때 다음 웨이브 첫 운석의 예상 ('약' 이 맨 앞 글자라 예상임이 한눈에 보인다)
        ///   None      "운석 착탄까지 -"                      보여 줄 값이 없다
        /// 10초 미만은 소수 첫째 자리까지("4.5"), 이상은 정수 초("203") - 모드와 값은 <see cref="ImpactEta.DisplayValue"/> 가 정한다. None 이면 value · tenths 는 쓰지 않는다.
        /// </summary>
        public static string ImpactLine(EtaKind kind, int value, bool tenths)
        {
            switch (kind)
            {
                case EtaKind.Exact:
                    return ImpactPrefix + "<b>" + ImpactNumber(value, tenths) + "</b>초";
                case EtaKind.Estimate:
                    return ImpactPrefix + "약 <b>" + ImpactNumber(value, tenths) + "</b>초";
                default:
                    return ImpactPrefix + "-";
            }
        }

        /// <summary>
        /// 이벤트 패널 1줄: "운석 이벤트 N" 뒤에, 시간 배속이 1 이 아니면 굵은 배속 태그를 붙인다 ("운석 이벤트 3  x16").
        /// 구동이 잘려 실제 배속이 더 낮으면(effectiveTenths &gt; 0, 실제 배속의 10분의 1 정수) 태그가 "x16 (실제 x9.8)" 이 된다 - 괄호까지 한 덩어리 굵은 글씨라 글자가 끊기지 않는다.
        /// tagColorHex 는 태그 색의 RRGGBB (UiKit.Hex 결과, 비우면 색 없이 굵게만).
        /// </summary>
        public static string WaveTitle(int waveNumber, int multiplier, int effectiveTenths, string tagColorHex)
            => WaveTitleFrom("운석 이벤트 " + waveNumber.ToString(Inv), multiplier, effectiveTenths, tagColorHex);

        static string WaveTitleFrom(string title, int multiplier, int effectiveTenths, string tagColorHex)
        {
            if (multiplier == 1) return title;

            var sb = new StringBuilder(title, 96);
            sb.Append("  ");
            bool colored = !string.IsNullOrEmpty(tagColorHex);
            if (colored) sb.Append("<color=#").Append(tagColorHex).Append('>');
            sb.Append("<b>x").Append(multiplier.ToString(Inv));
            if (effectiveTenths > 0)
            {
                sb.Append(" (실제 x").Append((effectiveTenths / 10).ToString(Inv)).Append('.').Append((effectiveTenths % 10).ToString(Inv)).Append(')');
            }
            sb.Append("</b>");
            if (colored) sb.Append("</color>");
            return sb.ToString();
        }

        /// <summary>
        /// 웨이브 패널 글자 전체 = 1줄(<see cref="WaveTitle"/>) + 줄바꿈 + 2줄. 게임오버(over)면 2줄은 "종료" 다 (착탄 줄 입력은 쓰지 않는다).
        /// HUD 는 이 함수의 입력인 정수들이 하나라도 바뀔 때만 부른다.
        /// </summary>
        public static string WavePanel(int waveNumber, int multiplier, int effectiveTenths, string tagColorHex, bool over, EtaKind kind, int value, bool tenths)
        {
            return WaveTitle(waveNumber, multiplier, effectiveTenths, tagColorHex) + "\n" + (over ? WaveEnded : ImpactLine(kind, value, tenths));
        }

        public static string WavePanel(int waveNumber, int multiplier, int effectiveTenths, string tagColorHex, bool over,
            EtaKind kind, int value, bool tenths, int invasionSeconds, int invasionCount)
        {
            if (over || invasionCount <= 0) return WavePanel(waveNumber, multiplier, effectiveTenths, tagColorHex, over, kind, value, tenths);
            string seconds = invasionSeconds > 9999 ? "9999+" : Math.Max(0, invasionSeconds).ToString(Inv);
            int extra = Math.Max(0, invasionCount - 1);
            string alert = "침공 착륙 <b>" + seconds + "</b>초";
            if (extra > 0) alert += " (+" + (extra > 999 ? "999+" : extra.ToString(Inv)) + ")";
            return "<size=18>" + WaveTitleFrom(alert, multiplier, effectiveTenths, tagColorHex) + "</size>\n" + ImpactLine(kind, value, tenths);
        }

        public static string HealthSuffix(int hitPoints, int maximum)
            => "  <size=15>HP " + hitPoints.ToString(Inv) + "/" + maximum.ToString(Inv) + "</size>";

        public static string Vitals(int playerHp, int playerMax, int hqHp, int hqMax, bool dead, int remaining)
        {
            string player = playerHp < 0 ? "플레이어  -" : "플레이어  " + playerHp.ToString(Inv) + " / " + playerMax.ToString(Inv);
            string headquarters = hqHp < 0 ? "본부  -" : "본부  " + hqHp.ToString(Inv) + " / " + hqMax.ToString(Inv);
            return player + "\n" + headquarters + (dead ? "\n<size=18>부활까지 " + remaining.ToString(Inv) + "초</size>" : string.Empty);
        }

        public static string RepairHint(ResourceCost cost, bool affordable, bool demolishable, string warningHex)
        {
            string price = cost.ToString();
            if (!affordable) price = "<color=#" + warningHex + ">" + price + "</color>";
            return "[R] 수리  " + price + (demolishable ? "  ·  [X] 길게: 철거" : string.Empty);
        }

        // ── 길게 누르기 진행 (5차 1단계) ────────────────────────

        /// <summary>
        /// 길게 누르는 동작의 진행 라벨 (기존 안내 줄에 뜬다). 예: "철거 62%  기관총 포탑". 대상 이름이 없으면 "철거 62%".
        /// 퍼센트는 0~100 으로 자른 정수 (<see cref="HudHoldBar.PercentOf"/>) - 라벨의 키이기도 하다.
        /// </summary>
        public static string HoldLabel(string verb, int percent, string targetName)
        {
            string head = (verb ?? string.Empty) + " " + Math.Min(100, Math.Max(0, percent)).ToString(Inv) + "%";
            return string.IsNullOrEmpty(targetName) ? head : head + "  " + targetName;
        }
    }
}
