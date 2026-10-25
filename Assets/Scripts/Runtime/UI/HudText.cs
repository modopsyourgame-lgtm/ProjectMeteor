using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ProjectMeteor
{
    /// <summary>
    /// 전역 HUD 의 문구 (2차 10단계, 순수 함수 - Unity 객체를 모른다). 화면 갱신은 <b>내용이 바뀔 때만</b> 이 함수로 문자열을 새로 만든다:
    /// 호출하는 쪽이 정수 키(미터 · 개수 · 초 · 10분의 1초)가 바뀐 것을 확인한 뒤에 부르므로, 정상 상태의 프레임에는 이 함수도 문자열 할당도 없다.
    /// 그래서 함수의 입력은 '화면에 보이는 정수'다 (실수를 받으면 같은 문구에 다른 입력이 생겨 키와 문구가 어긋난다).
    /// </summary>
    public static class HudText
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // ── 현재 있는 천체 / 비행 중 ───────────────────────────

        /// <summary>천체 이름이 없을 때(비행 중이 아닌데 서 있는 천체가 없음 · 플레이어 없음) 쓰는 표시</summary>
        public const string NoBodyName = "-";

        /// <summary>현재 있는 천체 줄. 예: "현재 천체  행성", "현재 천체  소행성 L1"</summary>
        public static string Location(string bodyName)
        {
            return "현재 천체  " + (string.IsNullOrEmpty(bodyName) ? NoBodyName : bodyName);
        }

        /// <summary>초를 10분의 1초 정수로 (반올림, 음수는 0). 비행 중 줄의 키이자 문구의 입력이다.</summary>
        public static int Tenths(float seconds)
        {
            return (int)Math.Floor(Math.Max(0.0, seconds) * 10.0 + 0.5);
        }

        /// <summary>비행 중 줄. 예: "비행 중 → 소행성 L1 (12.3s)". 8단계의 하단 한 줄('비행 중: 목적지  12.3s')을 이 줄이 대신한다.</summary>
        public static string Flight(string destinationName, int tenths)
        {
            int t = Math.Max(0, tenths);
            return "비행 중 → " + destinationName + " (" + (t / 10).ToString(Inv) + "." + (t % 10).ToString(Inv) + "s)";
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

        // ── 로켓 목적지 선택 화면 ───────────────────────────────

        /// <summary>패널 머리의 현재 천체 · 보유 자원 줄. 예: "현재 천체  행성   보유 자원 500" (앞부분은 8단계의 현재 천체 줄 그대로)</summary>
        public static string RocketHeader(string currentBodyName, int wallet)
        {
            return Location(currentBodyName) + "   보유 자원 " + wallet.ToString(Inv);
        }

        /// <summary>목적지 줄의 비용 칸. 낼 수 있으면 "비용 150", 모자라면 모자란 양까지 "비용 150  부족 30" (모자란 양을 모르면 0 -> "비용 150  부족")</summary>
        public static string RocketCostCell(int cost, bool affordable, int shortage)
        {
            if (affordable) return "비용 " + cost.ToString(Inv);
            return "비용 " + cost.ToString(Inv) + "  부족" + (shortage > 0 ? " " + shortage.ToString(Inv) : string.Empty);
        }

        /// <summary>
        /// 목적지 한 줄의 네 칸: [번호 + 천체 이름, 발사대 유무, 비행 시간, 비용(모자라면 부족분)]. 자원이 모자라면 줄 전체를 회색으로 한다 (선택할 수 없다).
        /// 예: ["[1]  행성", "발사대 있음", "20초", "비용 150"] / 모자랄 때 ["[4]  소행성 H1", "발사대 없음", "20초", "비용 150  부족 30"] (모두 회색)
        /// </summary>
        public static string[] RocketRowCells(int number, string bodyName, bool hasPad, float flightSeconds, int cost, bool affordable, int shortage)
        {
            string[] cells =
            {
                "[" + number.ToString(Inv) + "]  " + bodyName,
                hasPad ? "발사대 있음" : "발사대 없음",
                flightSeconds.ToString("0.#", Inv) + "초",
                RocketCostCell(cost, affordable, shortage),
            };
            if (!affordable)
            {
                for (int i = 0; i < cells.Length; i++) cells[i] = "<color=#6f7a83>" + cells[i] + "</color>";
            }
            return cells;
        }

        /// <summary>
        /// 지금 선택할 수 있는(자원이 되는) 번호 범위 줄. 번호는 1부터. 예: "지금 선택 가능  [1]~[5]", 한 줄만이면 "[3]", 띄엄띄엄이면 "[1]~[2], [4]",
        /// 하나도 없으면 "지금 선택 가능  없음 (자원 부족)", 목적지가 없으면 "지금 선택 가능  없음".
        /// </summary>
        public static string RocketSelectable(IReadOnlyList<bool> affordable)
        {
            const string label = "지금 선택 가능  ";
            if (affordable == null || affordable.Count == 0) return label + "없음";
            var sb = new StringBuilder(label);
            bool any = false;
            int i = 0;
            while (i < affordable.Count)
            {
                if (!affordable[i]) { i++; continue; }
                int start = i;
                while (i + 1 < affordable.Count && affordable[i + 1]) i++;
                if (any) sb.Append(", ");
                sb.Append('[').Append((start + 1).ToString(Inv)).Append(']');
                if (i > start) sb.Append('~').Append('[').Append((i + 1).ToString(Inv)).Append(']');
                any = true;
                i++;
            }
            if (!any) sb.Append("없음 (자원 부족)");
            return sb.ToString();
        }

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
