using System;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>독립 계산의 판정</summary>
    public enum TruthState { Connected, OutOfRange, Blocked }

    /// <summary>
    /// 송신기-수신기 연결 판정의 <b>정답</b>을 게임 코드(<see cref="TransmissionSystem"/> · <see cref="TransmissionMath"/> · 건물/천체 transform)와 독립으로 구하는 도구 (2차 9단계 테스트용).
    /// 위치는 transform 이 아니라 해석식으로 구한다: 행성 위 건물 = 자전 누적 각도로 Rodrigues 회전한 (로컬 방향 x (행성 반지름 + 안테나 높이)), 소행성 위 건물 =
    /// 소행성 궤도 해석식(<see cref="Asteroid.ExactCenterAt"/>, 7단계에서 독립 측정으로 검증됨) 중심 + (로컬 방향 x (소행성 반지름 + 안테나 높이)) (소행성은 회전하지 않는다).
    /// 거리는 제곱근으로, 선분-구 교차는 이차방정식의 판별식으로 구한다 (게임 코드는 거리 제곱 비교 + 선분 위 최소 거리 제곱 비교).
    /// 경계에서 가까운 표본은 모호하다고 따로 센다 (transform 은 float 라 1~2mm 어긋날 수 있다).
    /// </summary>
    public static class RelayTruth
    {
        /// <summary>경계(거리 최대치 또는 구 표면)에서 이 거리(m) 안이면 판정이 모호하다고 본다. float transform 오차(수 mm)보다 충분히 크다.</summary>
        public const double AmbiguousMargin = 0.02;

        /// <summary>행성 자전축: 코드의 행성(<c>Planet.Configure</c>)과 같은 정의를 설정에서 다시 구한다 (+Z 둘레로 axisTiltDeg 만큼 기울인 +Y)</summary>
        public static V3d PlanetAxis(PlanetConfig cfg)
        {
            double tilt = cfg.axisTiltDeg * Math.PI / 180.0;
            return new V3d(-Math.Sin(tilt), Math.Cos(tilt), 0.0);
        }

        /// <summary>Rodrigues 회전: v 를 단위 축 k 둘레로 degrees 만큼 (오른손 법칙)</summary>
        public static V3d Rotate(V3d v, V3d k, double degrees)
        {
            double t = degrees * Math.PI / 180.0;
            double c = Math.Cos(t), s = Math.Sin(t);
            return v * c + V3d.Cross(k, v) * s + k * (V3d.Dot(k, v) * (1.0 - c));
        }

        /// <summary>행성 위 건물의 안테나 (월드). 행성은 원점, 자전 누적 각도 spinDegrees. 건물은 행성 로컬 방향 localDir 의 지표에 서 있다 (위쪽 = 그 방향).</summary>
        public static V3d PlanetAntenna(Vector3 localDir, double spinDegrees, V3d axis, double planetRadius, double antennaHeight)
        {
            V3d u = V3d.From(localDir).Normalized;
            V3d world = Rotate(u, axis, spinDegrees);
            return world * (planetRadius + antennaHeight);
        }

        /// <summary>소행성 위 건물의 안테나 (월드). 소행성은 회전하지 않으므로 로컬 방향 = 월드 방향.</summary>
        public static V3d AsteroidAntenna(Asteroid asteroid, double playTime, Vector3 localDir, double antennaHeight)
        {
            V3d u = V3d.From(localDir).Normalized;
            return OrbitTestUtil.D(asteroid.ExactCenterAt(playTime)) + u * (asteroid.Radius + antennaHeight);
        }

        /// <summary>두 안테나 지점의 판정. 거리 초과가 가림보다 우선 (게임 규칙). 모호 여부와 경계까지의 여유(m)도 돌려준다.</summary>
        public static TruthState Judge(V3d a, V3d b, double maxDistance, double planetRadius, out double margin)
        {
            double distance = (a - b).Length;
            double distanceMargin = Math.Abs(distance - maxDistance);

            // 선분 P(t) = a + t d (0 <= t <= 1) 이 구 |P| = R 의 안쪽을 지나는가: f(t) = |a|^2 + 2 t a.d + t^2 |d|^2 - R^2 < 0 인 t 가 [0, 1] 에 있는가
            V3d d = b - a;
            double qa = V3d.Dot(d, d), qb = 2.0 * V3d.Dot(a, d), qc = V3d.Dot(a, a) - planetRadius * planetRadius;
            bool blocked;
            if (qa <= 0.0)
            {
                blocked = qc < 0.0;
            }
            else
            {
                double disc = qb * qb - 4.0 * qa * qc;
                if (disc <= 0.0)
                {
                    blocked = false;
                }
                else
                {
                    double sq = Math.Sqrt(disc);
                    double t1 = (-qb - sq) / (2.0 * qa), t2 = (-qb + sq) / (2.0 * qa);
                    blocked = t2 > 0.0 && t1 < 1.0;
                }
            }
            // 경계까지의 여유: 선분 위 점 중 구 중심에 가장 가까운 점의 거리와 반지름의 차 (모호 판정용 - 판정 자체에는 쓰지 않는다)
            double s = qa > 0.0 ? Math.Min(1.0, Math.Max(0.0, -V3d.Dot(a, d) / qa)) : 0.0;
            double nearest = (a + d * s).Length;
            double blockMargin = Math.Abs(nearest - planetRadius);

            if (distance > maxDistance)
            {
                margin = distanceMargin;
                return TruthState.OutOfRange;
            }
            margin = Math.Min(distanceMargin, blockMargin);
            return blocked ? TruthState.Blocked : TruthState.Connected;
        }

        /// <summary>게임의 상태를 정답의 열거로</summary>
        public static TruthState Of(TransmissionState state)
        {
            switch (state)
            {
                case TransmissionState.Connected: return TruthState.Connected;
                case TransmissionState.OutOfRange: return TruthState.OutOfRange;
                case TransmissionState.Blocked: return TruthState.Blocked;
                default: throw new InvalidOperationException("짝 없음은 정답 비교 대상이 아니다: " + state);
            }
        }
    }
}
