namespace ProjectMeteor
{
    /// <summary>전선 도구에서 Shift+클릭으로 무선 짝짓기를 요청했을 때의 규칙. 일반 클릭은 모든 건물 사이의 전선이다.</summary>
    public enum RelayClick
    {
        /// <summary>
        /// 송수신기 짝짓기 규칙의 대상이 아니다: 둘 다 일반 건물이거나, 송수신기 + 일반 건물 · 전선 기둥 · 송전탑이다 (3차 3단계부터 송수신기도 일반 전선을 하나 이을 수 있다).
        /// 호출한 쪽이 일반 전선 규칙(길이 · 연결 수 · 비용)으로 처리한다.
        /// </summary>
        NotRelay,
        /// <summary>송신기-수신기: 짝짓기 (이미 짝이면 해제)</summary>
        Pair,
        /// <summary>송신기-송신기 또는 수신기-수신기: 거부</summary>
        RejectSameKind,
    }

    /// <summary>
    /// 송신기/수신기 짝짓기의 순수 규칙 (2차 9단계, 건물 종류만 본다):
    ///  - 송신기와 수신기를 차례로 클릭(순서 무관)하면 짝지어진다. 1:1 이다 - 송신기는 수신기 하나와만, 수신기는 송신기 하나와만.
    ///  - 이미 짝이 있는 쪽을 새 상대와 짝지으면 기존 짝은 풀린다. 같은 짝을 다시 클릭하면 짝이 해제된다.
    ///  - 송신기-송신기, 수신기-수신기는 거부하고 알린다.
    ///  - 3차 3단계: 일반 클릭은 송수신기끼리도 전선이다. 두 번째 클릭에 Shift를 누르면 이 무선 짝짓기 규칙을 사용한다.
    /// 짝짓기는 거리와 무관하게 가능하다. 연결 여부는 <see cref="TransmissionMath"/> 가 정한다.
    /// </summary>
    public static class RelayRules
    {
        public const string RejectSameKindMessage = "송신기끼리 / 수신기끼리는 짝지을 수 없습니다";
        /// <summary>송신기-수신기를 전선으로 이으려 할 때의 안내 (<see cref="WireCheck.RelayPair"/>). 3차 3단계 이전에는 송수신기-일반 건물 거부 문구였다 (이름은 그대로 둔다)</summary>
        public const string RejectOrdinaryMessage = "송신기와 수신기는 전선이 아니라 서로 짝지어 잇습니다";
        public const string UnpairedMessage = "짝을 풀었습니다";

        public static bool IsRelay(BuildingKind kind) => kind == BuildingKind.Transmitter || kind == BuildingKind.Receiver;

        /// <summary>두 건물 종류를 차례로 클릭했을 때의 처리. 둘 다 송수신기일 때만 짝짓기 규칙이고, 그 밖에는 일반 전선 규칙(<see cref="RelayClick.NotRelay"/>)이다.</summary>
        public static RelayClick Classify(BuildingKind first, BuildingKind second)
        {
            if (!IsRelay(first) || !IsRelay(second)) return RelayClick.NotRelay;
            return first == second ? RelayClick.RejectSameKind : RelayClick.Pair;
        }

        /// <summary>첫 번째로 송수신기를 골랐을 때의 안내 문구 (두 번째로 누를 상대)</summary>
        public static string FirstClickHint(BuildingKind first)
        {
            return first == BuildingKind.Transmitter ? "연결할 건물 클릭 / Shift+클릭: 수신기와 짝짓기" : "연결할 건물 클릭 / Shift+클릭: 송신기와 짝짓기";
        }

        /// <summary>
        /// 전선 도구로 송신기/수신기를 첫 클릭한 뒤 건설 메뉴 아래에 뜨는 안내 (2차 10단계): 전선 연결용 문구('두 번째 건물 선택 ...') 대신 짝짓기 중이라는 것과 눌러야 할 반대 종류를 알려 준다.
        /// first 가 송수신기가 아니면 빈 문자열(전선 문구를 쓴다).
        /// </summary>
        public static string PairingHint(BuildingKind first)
        {
            if (!IsRelay(first)) return string.Empty;
            return "송수신기 짝짓기: Shift+클릭으로 " + (first == BuildingKind.Transmitter ? "수신기" : "송신기") + " 선택";
        }

        /// <summary>
        /// <see cref="PairingHint"/> 를 건설 메뉴 폭(글자 450px)에 맞게 콜론 뒤에서 두 줄로 나눈 것. 한 줄로는 약 540px 라 메뉴 패널 밖으로 나간다.
        /// 첫 줄은 짝짓기, 둘째 줄은 Shift+클릭할 상대를 안내한다.
        /// </summary>
        public static string PairingHintWrapped(BuildingKind first)
        {
            return PairingHint(first).Replace(": ", ":\n");
        }

        /// <summary>짝짓기에 성공했을 때의 알림 (상태 문구 포함). replaced = 기존 짝이 풀렸다</summary>
        public static string PairedMessage(TransmissionState state, bool replaced)
        {
            return "짝지었습니다: " + TransmissionMath.Label(state) + (replaced ? " (기존 짝은 풀림)" : string.Empty);
        }
    }
}
