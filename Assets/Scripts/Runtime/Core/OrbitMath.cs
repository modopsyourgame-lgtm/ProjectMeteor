using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 순수 계산용 double 3차원 벡터 (2차 7단계). 소행성은 원점에서 최대 12150m 떨어져 있어 float 한 칸이 1mm 라서(오차를 쌓지 않으려고)
    /// 궤도 위치와 운석-소행성 충돌 판정을 double 로 계산한다. 테스트의 V3d 와는 별개인 런타임용이다.
    /// </summary>
    public readonly struct DVec3
    {
        public readonly double X, Y, Z;

        public DVec3(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public static DVec3 From(Vector3 v) => new DVec3(v.x, v.y, v.z);

        public static DVec3 operator +(DVec3 a, DVec3 b) => new DVec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static DVec3 operator -(DVec3 a, DVec3 b) => new DVec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static DVec3 operator *(DVec3 a, double s) => new DVec3(a.X * s, a.Y * s, a.Z * s);
        public static DVec3 operator -(DVec3 a) => new DVec3(-a.X, -a.Y, -a.Z);

        public double Length => System.Math.Sqrt(X * X + Y * Y + Z * Z);

        public DVec3 Normalized
        {
            get
            {
                double l = Length;
                return l > 0.0 ? new DVec3(X / l, Y / l, Z / l) : new DVec3(0.0, 1.0, 0.0);
            }
        }

        public static double Dot(DVec3 a, DVec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        public static DVec3 Cross(DVec3 a, DVec3 b) => new DVec3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

        /// <summary>float 로 내린다 (Unity transform 에 쓰거나 float 인터페이스에 넘길 때)</summary>
        public Vector3 ToVector3() => new Vector3((float)X, (float)Y, (float)Z);
    }

    /// <summary>
    /// 소행성 궤도 계산 (2차 7단계, 순수 함수). 원 궤도이고 위치는 게임 진행 시간의 해석식이다 - 위치를 적분해 가지 않으므로 오차가 쌓이지 않는다.
    ///  - 궤도 반지름 = 행성 반지름 + 고도 (소행성 '중심'이 지표 위 고도에 오도록: 낮은 궤도 6000 + 2500 = 8500m, 높은 궤도 6000 + 6000 = 12000m)
    ///  - 궤도 각도(도) = 위상 + 360 x 시간 / 주기
    ///  - 궤도면은 행성의 자전축(적도면)을 기준으로 정한다: 승교점(적도면을 아래에서 위로 가로지르는 점)의 방향은 적도면 안의 기준 방향에서 자전축 둘레로
    ///    '승교점 경도'만큼 돈 방향이고, 궤도면은 그 승교점 방향 둘레로 자전축에서 '기울기'만큼 기울어진 면이다 (기울기 = 궤도면 법선과 자전축 사이 각도).
    ///  - 소행성은 행성의 자전과 같은 방향(순행)으로 돈다 (기울기 90도 미만일 때 궤도 법선이 자전축 쪽).
    /// 위치는 행성 중심에 대한 상대 좌표다.
    /// </summary>
    public static class OrbitMath
    {
        /// <summary>궤도 반지름(m) = 행성 반지름 + 고도</summary>
        public static double OrbitRadius(double planetRadius, double altitude) => planetRadius + altitude;

        /// <summary>궤도 각도(도) [0, 360) = 위상 + 360 x 시간 / 주기. 시간이 커도 주기 단위로 나머지만 써서 반올림이 커지지 않게 한다.</summary>
        public static double AngleDeg(double phaseDeg, double timeSeconds, double periodSeconds)
        {
            double turns = periodSeconds > 0.0 ? timeSeconds / periodSeconds : 0.0;
            double fraction = turns - System.Math.Floor(turns);
            double angle = (phaseDeg + 360.0 * fraction) % 360.0;
            return angle < 0.0 ? angle + 360.0 : angle;
        }

        /// <summary>궤도 속력(m/s) = 2π x 궤도 반지름 / 주기</summary>
        public static double Speed(double orbitRadius, double periodSeconds) => periodSeconds > 0.0 ? 2.0 * System.Math.PI * orbitRadius / periodSeconds : 0.0;

        /// <summary>자전축에 수직인 적도면 안의 기준 방향 (월드 +X 를 적도면에 투영한 방향. 자전축이 +X 와 나란하면 +Z)</summary>
        public static DVec3 ReferenceDirection(Vector3 axis)
        {
            DVec3 a = DVec3.From(axis).Normalized;
            DVec3 r = new DVec3(1.0, 0.0, 0.0) - a * a.X;
            if (r.Length < 1e-9) r = new DVec3(0.0, 0.0, 1.0) - a * a.Z;
            return r.Normalized;
        }

        /// <summary>
        /// 궤도면의 기저. node = 승교점 방향(적도면 안), inPlane = 궤도면 안에서 node 에 수직이고 위쪽(자전축 쪽)으로 기운 방향,
        /// normal = 궤도 법선(= node x inPlane, 소행성이 도는 방향의 오른손 법칙 축). normal 과 자전축 사이 각도가 기울기다.
        /// </summary>
        public static void PlaneBasis(Vector3 axis, double inclinationDeg, double ascendingNodeDeg, out DVec3 node, out DVec3 inPlane, out DVec3 normal)
        {
            DVec3 a = DVec3.From(axis).Normalized;
            DVec3 r0 = ReferenceDirection(axis);
            double omega = ascendingNodeDeg * System.Math.PI / 180.0;
            // 기준 방향을 자전축 둘레로 승교점 경도만큼 돌린다 (r0 는 축에 수직이라 로드리게스 공식의 마지막 항이 0)
            node = (r0 * System.Math.Cos(omega) + DVec3.Cross(a, r0) * System.Math.Sin(omega)).Normalized;
            double inc = inclinationDeg * System.Math.PI / 180.0;
            inPlane = (DVec3.Cross(a, node) * System.Math.Cos(inc) + a * System.Math.Sin(inc)).Normalized;
            normal = DVec3.Cross(node, inPlane).Normalized;
        }

        /// <summary>
        /// 시간 timeSeconds 일 때 행성 중심에 대한 소행성 중심의 상대 위치 (m). 궤도 각도는 승교점에서 잰다.
        /// </summary>
        public static DVec3 Position(Vector3 axis, double orbitRadius, double inclinationDeg, double ascendingNodeDeg,
            double phaseDeg, double timeSeconds, double periodSeconds)
        {
            PlaneBasis(axis, inclinationDeg, ascendingNodeDeg, out DVec3 node, out DVec3 inPlane, out _);
            double theta = AngleDeg(phaseDeg, timeSeconds, periodSeconds) * System.Math.PI / 180.0;
            return (node * System.Math.Cos(theta) + inPlane * System.Math.Sin(theta)) * orbitRadius;
        }
    }
}
