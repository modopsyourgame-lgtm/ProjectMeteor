using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>로켓 비행 경로의 구간 (2차 8단계)</summary>
    public enum RocketPhase { Takeoff, Cruise, Landing }

    /// <summary>
    /// 한 번의 비행 경로를 정하는 입력 (월드 좌표, double). 출발 지점과 도착 지점은 <b>지금 시각</b>의 두 천체 위 지점이다 - 천체가 공전/자전으로 움직이므로
    /// 호출하는 쪽이 매 프레임 다시 계산해서 넘긴다 (그래서 도착 천체가 궤도를 따라 움직여도 마지막 프레임에 정확히 도착 지점 위에 있다).
    /// </summary>
    public readonly struct RocketRoute
    {
        /// <summary>순항 경로의 기준점: 행성 중심 (경로가 행성 안으로 들어가지 않게 하는 극좌표의 원점)</summary>
        public readonly DVec3 PlanetCenter;
        /// <summary>순항 방향이 반대편 부근일 때 휘는 쪽을 정하는 축 (행성 자전축)</summary>
        public readonly DVec3 BiasAxis;
        public readonly DVec3 StartPoint, StartUp;
        public readonly DVec3 EndPoint, EndUp;
        public readonly double TakeoffFraction, LandingFraction, TakeoffAltitude, LandingAltitude, DetourStartDeg;

        public RocketRoute(DVec3 planetCenter, DVec3 biasAxis, DVec3 startPoint, DVec3 startUp, DVec3 endPoint, DVec3 endUp,
            double takeoffFraction, double landingFraction, double takeoffAltitude, double landingAltitude, double detourStartDeg)
        {
            PlanetCenter = planetCenter;
            BiasAxis = biasAxis.Normalized;
            StartPoint = startPoint;
            StartUp = startUp.Normalized;
            EndPoint = endPoint;
            EndUp = endUp.Normalized;
            TakeoffFraction = takeoffFraction;
            LandingFraction = landingFraction;
            TakeoffAltitude = takeoffAltitude;
            LandingAltitude = landingAltitude;
            DetourStartDeg = detourStartDeg;
        }
    }

    /// <summary>
    /// 로켓 경로 계산 (2차 8단계, 순수 함수, 전부 double). 경로는 비행 진행도 u (0 ~ 1) 의 함수이고 세 구간이다:
    ///  - 이륙 (u &lt; takeoffFraction): 출발 지점에서 그 지점의 위쪽(천체 중심의 반대 방향)으로 일정한 속도로 takeoffAltitude 까지 상승.
    ///  - 순항: 이륙 끝 점 T0 에서 착륙 시작 점 T1 까지, 행성 중심 기준 극좌표 보간 - 방향은 대원 구면 보간(slerp), 반지름은 두 점의 반지름의 선형 보간.
    ///    반지름이 두 끝 반지름 사이를 단조롭게 움직이므로 두 끝이 행성 지표 위에 있으면 경로는 행성 안으로 들어가지 않는다.
    ///  - 착륙 (u &gt; 1 - landingFraction): 도착 지점의 위쪽 landingAltitude 에서 일정한 속도로 하강.
    /// 구간 경계에서 위치가 이어진다 (이륙 끝 = 순항 시작 = T0, 순항 끝 = 착륙 시작 = T1). u = 0 이면 출발 지점, u = 1 이면 도착 지점을 정확히 돌려준다.
    /// </summary>
    public static class RocketMath
    {
        /// <summary>이륙/착륙 비율의 상한 (순항이 비행 시간의 10% 이상 남도록)</summary>
        public const double MaxEdgeFraction = 0.45;

        /// <summary>이륙/착륙 비율을 [0, 0.45] 로 맞춘다</summary>
        public static void Fractions(double takeoff, double landing, out double takeoffFraction, out double landingFraction)
        {
            takeoffFraction = takeoff < 0.0 ? 0.0 : (takeoff > MaxEdgeFraction ? MaxEdgeFraction : takeoff);
            landingFraction = landing < 0.0 ? 0.0 : (landing > MaxEdgeFraction ? MaxEdgeFraction : landing);
        }

        /// <summary>비행 진행도 = 경과 시간 / 비행 시간, [0, 1]. 비행 시간이 0 이하이면 1</summary>
        public static double Progress(double elapsedSeconds, double durationSeconds)
        {
            if (durationSeconds <= 0.0) return 1.0;
            double u = elapsedSeconds / durationSeconds;
            return u < 0.0 ? 0.0 : (u > 1.0 ? 1.0 : u);
        }

        public static RocketPhase PhaseAt(double u, double takeoffFraction, double landingFraction)
        {
            Fractions(takeoffFraction, landingFraction, out double take, out double land);
            if (u < take) return RocketPhase.Takeoff;
            if (u > 1.0 - land) return RocketPhase.Landing;
            return RocketPhase.Cruise;
        }

        /// <summary>순항 시작 점 T0 = 출발 지점 + 위쪽 x 이륙 높이</summary>
        public static DVec3 CruiseStart(in RocketRoute r) => r.StartPoint + r.StartUp * r.TakeoffAltitude;

        /// <summary>순항 끝 점 T1 = 도착 지점 + 위쪽 x 착륙 높이</summary>
        public static DVec3 CruiseEnd(in RocketRoute r) => r.EndPoint + r.EndUp * r.LandingAltitude;

        /// <summary>진행도 u 에서의 로켓 위치 (월드, double)</summary>
        public static DVec3 PositionAt(in RocketRoute r, double u)
        {
            if (u <= 0.0) return r.StartPoint;
            if (u >= 1.0) return r.EndPoint;
            Fractions(r.TakeoffFraction, r.LandingFraction, out double take, out double land);

            if (u < take) return r.StartPoint + r.StartUp * (r.TakeoffAltitude * (u / take));
            if (u > 1.0 - land) return r.EndPoint + r.EndUp * (r.LandingAltitude * ((1.0 - u) / land));

            double v = (u - take) / (1.0 - take - land);
            DVec3 fromCenter0 = CruiseStart(r) - r.PlanetCenter;
            DVec3 fromCenter1 = CruiseEnd(r) - r.PlanetCenter;
            double radius0 = fromCenter0.Length, radius1 = fromCenter1.Length;
            DVec3 direction = Direction(fromCenter0.Normalized, fromCenter1.Normalized, v, r.BiasAxis, r.DetourStartDeg);
            return r.PlanetCenter + direction * (radius0 + (radius1 - radius0) * v);
        }

        /// <summary>진행도 u 에서의 '위쪽' 단위 방향: 이륙 중에는 출발 지점의 위쪽, 착륙 중에는 도착 지점의 위쪽, 순항 중에는 둘 사이를 방향 보간으로 잇는다. 로켓의 자세와 탑승자의 시점 기준이다.</summary>
        public static DVec3 UpAt(in RocketRoute r, double u)
        {
            Fractions(r.TakeoffFraction, r.LandingFraction, out double take, out double land);
            if (u <= take) return r.StartUp;
            if (u >= 1.0 - land) return r.EndUp;
            double v = (u - take) / (1.0 - take - land);
            return Direction(r.StartUp, r.EndUp, v, r.BiasAxis, r.DetourStartDeg);
        }

        // ── 방향 보간 ───────────────────────────────────────────

        /// <summary>두 단위 벡터 사이의 각도 (라디안, 0 ~ π). acos 대신 atan2 라 작은 각도와 π 부근에서도 정확하다</summary>
        public static double AngleBetween(DVec3 a, DVec3 b) => System.Math.Atan2(DVec3.Cross(a, b).Length, DVec3.Dot(a, b));

        /// <summary>
        /// 단위 방향 a -> b 를 t (0 ~ 1)로 대원을 따라 일정한 각속도로 보간한다 (slerp). 두 방향이 같으면 a, 정확히 반대편이면 a 에 수직인 안정 축(가장 작은 성분의 월드 축과의 외적)을
        /// 회전축으로 쓴다 (반대편에서는 대원이 하나로 정해지지 않으므로 어느 쪽이든 같은 길이의 호다).
        /// </summary>
        public static DVec3 Slerp(DVec3 a, DVec3 b, double t)
        {
            DVec3 cross = DVec3.Cross(a, b);
            double sin = cross.Length;
            double dot = DVec3.Dot(a, b);
            if (sin < 1e-12)
            {
                if (dot > 0.0) return (a * (1.0 - t) + b * t).Normalized;
                DVec3 axis = StablePerpendicular(a);
                double angle = t * System.Math.PI;
                return (a * System.Math.Cos(angle) + DVec3.Cross(axis, a) * System.Math.Sin(angle)).Normalized;
            }
            double omega = System.Math.Atan2(sin, dot);
            double sinOmega = System.Math.Sin(omega);
            double wa = System.Math.Sin((1.0 - t) * omega) / sinOmega;
            double wb = System.Math.Sin(t * omega) / sinOmega;
            return (a * wa + b * wb).Normalized;
        }

        /// <summary>a 에 수직인 단위 벡터. a 의 성분이 가장 작은 월드 축과의 외적이라 a 가 어느 쪽이든 안정적이다.</summary>
        public static DVec3 StablePerpendicular(DVec3 a)
        {
            double ax = System.Math.Abs(a.X), ay = System.Math.Abs(a.Y), az = System.Math.Abs(a.Z);
            DVec3 e = ax <= ay && ax <= az ? new DVec3(1.0, 0.0, 0.0) : (ay <= az ? new DVec3(0.0, 1.0, 0.0) : new DVec3(0.0, 0.0, 1.0));
            return DVec3.Cross(a, e).Normalized;
        }

        /// <summary>단위 방향 a 에 수직이고 bias 축 쪽을 향하는 단위 벡터 (bias 가 a 와 나란하면 안정 축)</summary>
        static DVec3 PerpendicularToward(DVec3 a, DVec3 bias)
        {
            DVec3 p = bias - a * DVec3.Dot(bias, a);
            return p.Length > 1e-9 ? p.Normalized : StablePerpendicular(a);
        }

        /// <summary>
        /// 방향 a 에서 b 로 가는 경로의 v (0 ~ 1) 지점. a 와 b 가 detourStartDeg 이하로 벌어졌으면 대원 slerp 그대로다 (명세의 대원 구면 보간).
        /// 그보다 더 벌어져 거의 반대편이 되면 대원이 두 방향의 아주 작은 차이로 정해져 b 가 반대편을 지나는 순간 평면이 통째로 뒤집히므로(경로가 프레임 사이에 수 km 튄다),
        /// 중간 경유 방향 c = normalize((1 - s) x normalize(a + b) + s x m) 을 거쳐 가는 두 호 (a -> c, c -> b) 로 바꾼다.
        /// m 은 a 에 수직이고 bias 쪽인 방향, s 는 detourStartDeg 에서 0 이고 정확히 반대편(180도)에서 1 인 가중치라 경로가 두 방향에 대해 연속이다.
        /// 정확히 반대편이면 c = m 이라 a -> m -> b 의 대원(안정 축)이 된다.
        /// </summary>
        public static DVec3 Direction(DVec3 a, DVec3 b, double v, DVec3 bias, double detourStartDeg)
        {
            double angle = AngleBetween(a, b);
            double start = detourStartDeg * System.Math.PI / 180.0;
            double s;
            if (angle <= start) s = 0.0;
            else if (start >= System.Math.PI - 1e-12) s = angle >= System.Math.PI - 1e-9 ? 1.0 : 0.0;
            else s = (angle - start) / (System.Math.PI - start);
            if (s <= 0.0) return Slerp(a, b, v);

            DVec3 m = PerpendicularToward(a, bias);
            DVec3 mid = a + b;
            double midLength = mid.Length;
            DVec3 c = midLength > 1e-12 ? mid * ((1.0 - s) / midLength) + m * s : m;
            double cl = c.Length;
            c = cl > 1e-12 ? c * (1.0 / cl) : m;
            return v < 0.5 ? Slerp(a, c, v * 2.0) : Slerp(c, b, v * 2.0 - 1.0);
        }

        // ── 착륙 위치 ───────────────────────────────────────────

        /// <summary>
        /// 착륙 지점 방향(천체 로컬 단위 벡터)에서 지표를 따라 meters 만큼 떨어진 방향 (플레이어를 발사대 옆에 내려놓는 데 쓴다). 옆 방향은 로컬 +Z 를 접평면에 투영한 쪽(그게 안 되면 +X)이라
        /// 같은 착륙 지점이면 항상 같은 자리다.
        /// </summary>
        public static Vector3 OffsetDirection(Vector3 localDirection, float meters, float bodyRadius)
        {
            Vector3 up = localDirection.sqrMagnitude > 1e-12f ? localDirection.normalized : Vector3.up;
            Vector3 heading = Vector3.ProjectOnPlane(Vector3.forward, up);
            if (heading.sqrMagnitude < 1e-6f) heading = Vector3.ProjectOnPlane(Vector3.right, up);
            heading.Normalize();
            Vector3 axis = Vector3.Cross(up, heading).normalized;
            float angleDeg = bodyRadius > 1e-3f ? meters / bodyRadius * Mathf.Rad2Deg : 0f;
            return (Quaternion.AngleAxis(angleDeg, axis) * up).normalized;
        }
    }
}
