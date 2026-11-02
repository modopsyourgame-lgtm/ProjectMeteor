using System;

namespace ProjectMeteor
{
    /// <summary>전선을 이을 수 있는지 판정한 결과 (3차 3단계). <see cref="WireService.Check"/> 가 돌려주고 미리보기 색 · 알림 문구가 이걸 쓴다.</summary>
    public enum WireCheck
    {
        /// <summary>이을 수 있다</summary>
        Ok = 0,
        /// <summary>같은 건물이거나 이미 사라진 건물이다</summary>
        Self,
        /// <summary>송신기 - 수신기는 전선이 아니라 짝짓기로 잇는다</summary>
        RelayPair,
        /// <summary>두 건물이 다른 천체 위에 있다 (천체 사이는 송신기 / 수신기가 잇는다)</summary>
        DifferentBody,
        /// <summary>이미 전선으로 이어져 있다</summary>
        Duplicate,
        /// <summary>두 고정점 사이 직선거리가 최대 길이(100m, 송전탑끼리 300m)를 넘는다</summary>
        TooLong,
        /// <summary>첫 번째 건물의 전선 연결 수가 한도에 찼다</summary>
        CapacityA,
        /// <summary>두 번째 건물의 전선 연결 수가 한도에 찼다</summary>
        CapacityB,
        /// <summary>전선 비용(과 자동 기둥 비용)이 모자란다</summary>
        Funds,
        /// <summary>자동으로 세울 기둥 자리가 막혔다 (점유 · 거리 · 프리팹)</summary>
        NoPlacement,
    }

    /// <summary>
    /// 전선의 순수 계산 (3차 3단계, double): 길이 · 비용 · 최대 길이 · 처짐. 건물의 전선 고정점(전원 단자)은 float transform 이라 6000m 에서 0.5mm 단위로 양자화돼 있어
    /// 길이 경계(99.9 / 100 / 100.1m)의 정확한 판정은 이 순수 함수를 double 로 직접 시험하고, PlayMode 는 경계에서 +-0.1m 여유를 둔다.
    /// </summary>
    public static class WireMath
    {
        /// <summary>두 고정점 사이 직선거리 (m). 곡선(처진 전선)의 길이가 아니다.</summary>
        public static double Length(DVec3 a, DVec3 b) => (a - b).Length;

        /// <summary>
        /// 전선 비용 = ceil(길이 / metersPerCost) (자원). 정확히 배수면 올림하지 않는다: 25m 는 1, 25.001m 는 2, 50m 는 2, 100m 는 4.
        /// 길이가 0 이하면 0 (두 고정점이 같은 자리일 수는 없다).
        /// </summary>
        public static int Cost(double length, double metersPerCost)
        {
            if (!(length > 0.0) || !(metersPerCost > 0.0)) return 0;
            double units = Math.Ceiling(length / metersPerCost);
            return units >= int.MaxValue ? int.MaxValue : (int)units;
        }

        /// <summary>Scale the original rounded length cost exactly; 20 twentieths is the original price.</summary>
        public static int Cost(double length, double metersPerCost, int scaleTwentieths)
        {
            if (scaleTwentieths <= 0 || !(length > 0.0) || !(metersPerCost > 0.0)) return 0;
            double units = Math.Ceiling(length / metersPerCost);
            if (double.IsNaN(units)) return 0;
            // Saturate only the final scaled price, including custom scales below one.
            if (units >= int.MaxValue * 20d / scaleTwentieths) return int.MaxValue;
            long scaled = ((long)units * scaleTwentieths + 19) / 20;
            return (int)scaled;
        }

        /// <summary>최대 길이: 양 끝이 모두 송전탑이면 pylonMaxLength, 아니면 maxLength (송전탑 - 건물 · 기둥은 100m)</summary>
        public static double MaxLength(bool bothPylons, double maxLength, double pylonMaxLength) => bothPylons ? pylonMaxLength : maxLength;

        /// <summary>길이가 최대 이하인가 (경계 포함: 100m 는 되고 100.001m 는 안 된다)</summary>
        public static bool Within(double length, double maxLength) => length <= maxLength;

        /// <summary>
        /// 전선의 처짐 (m, 0 이상): min(길이 x sagRatio, 낮은 쪽 고정점의 지표 위 높이 - groundClearance). 짧고 낮은 전선은 지표를 뚫지 않게 처짐이 줄어든다.
        /// </summary>
        public static double Sag(double length, double lowAnchorHeight, double sagRatio, double groundClearance)
        {
            double sag = Math.Min(length * sagRatio, lowAnchorHeight - groundClearance);
            return sag > 0.0 ? sag : 0.0;
        }

        /// <summary>곡선 위 t(0 = 한쪽 고정점, 1 = 다른 쪽)에서 줄일 높이 = sag x 4t(1-t). 가운데(t = 0.5)에서 sag, 양 끝에서 0.</summary>
        public static double SagAt(double sag, double t) => sag * 4.0 * t * (1.0 - t);
    }
}
