namespace ProjectMeteor
{
    /// <summary>
    /// 송신기-수신기 한 쌍의 연결 상태 (2차 9단계). 값은 뒤에 추가한다.
    /// </summary>
    public enum TransmissionState
    {
        /// <summary>짝이 없다</summary>
        NoPartner = 0,
        /// <summary>연결됨: 안테나 사이 거리가 최대치 이하이고 행성이 시야를 가리지 않는다</summary>
        Connected = 1,
        /// <summary>끊김: 안테나 사이 거리가 최대치를 넘었다</summary>
        OutOfRange = 2,
        /// <summary>끊김: 두 안테나 사이 선분이 행성 구를 지난다 (행성이 시야를 가린다)</summary>
        Blocked = 3,
    }

    /// <summary>
    /// 송신기-수신기 연결 규칙의 순수 계산 (2차 9단계, Unity 객체를 모른다). 규칙(가장 단순한 형태):
    ///  - 짝지어진 두 건물의 '안테나 지점'(건물 위치 + 위쪽 방향 x 안테나 높이) 사이 직선거리가 최대치 이하(경계 포함)이고
    ///  - 두 지점 사이 선분이 행성 구(중심, 반지름)를 지나지 않을 때(구 안쪽으로 파고들지 않을 때) '연결됨'이다. 행성만 시야를 가리는 물체로 본다.
    ///    선분이 구에 정확히 접하기만 하면(최소 거리 = 반지름) 가리지 않는다 (스침은 통과).
    ///  - 둘 다 어긋나면 '거리 초과'가 우선한다 (거리부터 본다).
    /// 같은 행성 위의 두 송수신기도, 소행성끼리도 같은 규칙이다. 모든 계산은 double 이다 (6000~12000m 좌표의 float 뺄셈 오차 없이 경계 판정).
    /// 비교는 제곱 값으로 해서 제곱근 반올림이 경계 판정에 끼지 않는다.
    /// </summary>
    public static class TransmissionMath
    {
        /// <summary>두 점 사이 거리 (m)</summary>
        public static double Distance(DVec3 a, DVec3 b)
        {
            return (a - b).Length;
        }

        /// <summary>선분 a-b 위의 점과 점 p 사이 최소 거리의 제곱</summary>
        public static double SegmentMinDistanceSquared(DVec3 a, DVec3 b, DVec3 p)
        {
            DVec3 ab = b - a;
            double len2 = DVec3.Dot(ab, ab);
            double s = 0.0;
            if (len2 > 0.0)
            {
                s = DVec3.Dot(p - a, ab) / len2;
                if (s < 0.0) s = 0.0;
                else if (s > 1.0) s = 1.0;
            }
            DVec3 closest = a + ab * s;
            DVec3 d = closest - p;
            return DVec3.Dot(d, d);
        }

        /// <summary>선분 a-b 위의 점과 점 p 사이 최소 거리 (m)</summary>
        public static double SegmentMinDistance(DVec3 a, DVec3 b, DVec3 p)
        {
            return System.Math.Sqrt(SegmentMinDistanceSquared(a, b, p));
        }

        /// <summary>선분 a-b 가 중심 center, 반지름 radius 인 구의 안쪽을 지나는가 (최소 거리 &lt; 반지름. 정확히 접하기만 하면 false)</summary>
        public static bool IsBlockedBySphere(DVec3 a, DVec3 b, DVec3 center, double radius)
        {
            return SegmentMinDistanceSquared(a, b, center) < radius * radius;
        }

        /// <summary>안테나 사이 거리가 최대치 이하인가 (경계 포함)</summary>
        public static bool IsWithinRange(DVec3 a, DVec3 b, double maxDistance)
        {
            DVec3 d = a - b;
            return DVec3.Dot(d, d) <= maxDistance * maxDistance;
        }

        /// <summary>두 안테나 지점의 연결 상태. 거리 초과가 가림보다 우선한다.</summary>
        public static TransmissionState Evaluate(DVec3 antennaA, DVec3 antennaB, double maxDistance, DVec3 planetCenter, double planetRadius)
        {
            if (!IsWithinRange(antennaA, antennaB, maxDistance)) return TransmissionState.OutOfRange;
            if (IsBlockedBySphere(antennaA, antennaB, planetCenter, planetRadius)) return TransmissionState.Blocked;
            return TransmissionState.Connected;
        }

        /// <summary>정보 패널의 상태 문구 (짝 없음 / 연결됨 / 끊김: 거리 초과 / 끊김: 행성에 가림)</summary>
        public static string Label(TransmissionState state)
        {
            switch (state)
            {
                case TransmissionState.Connected: return "연결됨";
                case TransmissionState.OutOfRange: return "끊김: 거리 초과";
                case TransmissionState.Blocked: return "끊김: 행성에 가림";
                default: return "짝 없음";
            }
        }
    }
}
