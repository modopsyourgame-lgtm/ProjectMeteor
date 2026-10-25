namespace ProjectMeteor
{
    /// <summary>전선 도구로 건물 두 개를 차례로 클릭했을 때 송수신기 규칙이 어떻게 보는가 (2차 9단계)</summary>
    public enum RelayClick
    {
        /// <summary>둘 다 송수신기가 아니다 - 기존 전선 규칙(연결/끊기)</summary>
        NotRelay,
        /// <summary>송신기-수신기: 짝짓기 (이미 짝이면 해제)</summary>
        Pair,
        /// <summary>송신기-송신기 또는 수신기-수신기: 거부</summary>
        RejectSameKind,
        /// <summary>송수신기-일반 건물: 거부</summary>
        RejectOrdinary,
    }

    /// <summary>
    /// 송신기/수신기 짝짓기의 순수 규칙 (2차 9단계, 건물 종류만 본다):
    ///  - 송신기와 수신기를 차례로 클릭(순서 무관)하면 짝지어진다. 1:1 이다 - 송신기는 수신기 하나와만, 수신기는 송신기 하나와만.
    ///  - 이미 짝이 있는 쪽을 새 상대와 짝지으면 기존 짝은 풀린다. 같은 짝을 다시 클릭하면 짝이 해제된다.
    ///  - 송신기-송신기, 수신기-수신기, 송수신기-일반 건물은 거부하고 알린다 (송수신기는 전선으로 잇지 않는다).
    /// 짝짓기는 거리와 무관하게 가능하다. 연결 여부는 <see cref="TransmissionMath"/> 가 정한다.
    /// </summary>
    public static class RelayRules
    {
        public const string RejectSameKindMessage = "송신기끼리 / 수신기끼리는 짝지을 수 없습니다";
        public const string RejectOrdinaryMessage = "송신기/수신기는 서로만 짝지을 수 있습니다 (전선으로 잇지 않습니다)";
        public const string UnpairedMessage = "짝을 풀었습니다";

        public static bool IsRelay(BuildingKind kind) => kind == BuildingKind.Transmitter || kind == BuildingKind.Receiver;

        /// <summary>두 건물 종류를 차례로 클릭했을 때의 처리</summary>
        public static RelayClick Classify(BuildingKind first, BuildingKind second)
        {
            bool a = IsRelay(first), b = IsRelay(second);
            if (!a && !b) return RelayClick.NotRelay;
            if (!a || !b) return RelayClick.RejectOrdinary;
            return first == second ? RelayClick.RejectSameKind : RelayClick.Pair;
        }

        /// <summary>첫 번째로 송수신기를 골랐을 때의 안내 문구 (두 번째로 누를 상대)</summary>
        public static string FirstClickHint(BuildingKind first)
        {
            return first == BuildingKind.Transmitter ? "짝지을 수신기를 클릭하세요" : "짝지을 송신기를 클릭하세요";
        }

        /// <summary>
        /// 전선 도구로 송신기/수신기를 첫 클릭한 뒤 건설 메뉴 아래에 뜨는 안내 (2차 10단계): 전선 연결용 문구('두 번째 건물 선택 ...') 대신 짝짓기 중이라는 것과 눌러야 할 반대 종류를 알려 준다.
        /// 예: "송수신기 짝짓기: 짝으로 지을 반대 종류(수신기)를 클릭". first 가 송수신기가 아니면 빈 문자열(전선 문구를 쓴다).
        /// </summary>
        public static string PairingHint(BuildingKind first)
        {
            if (!IsRelay(first)) return string.Empty;
            return "송수신기 짝짓기: 짝으로 지을 반대 종류(" + (first == BuildingKind.Transmitter ? "수신기" : "송신기") + ")를 클릭";
        }

        /// <summary>
        /// <see cref="PairingHint"/> 를 건설 메뉴 폭(글자 450px)에 맞게 콜론 뒤에서 두 줄로 나눈 것. 한 줄로는 약 540px 라 메뉴 패널 밖으로 나간다.
        /// 예: 첫 줄 "송수신기 짝짓기:" 와 둘째 줄 "짝으로 지을 반대 종류(수신기)를 클릭" (줄바꿈으로 이어진 하나의 문자열)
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
