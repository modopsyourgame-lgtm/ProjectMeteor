using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 9차 3단계: 위성의 궤도 위치 · 바로 아래 점 · 지점 지정 가능 범위 (순수 함수 - Unity 객체를 모른다).
    /// 위치는 소행성 궤도와 같은 해석식(<see cref="OrbitMath.Position"/>)이라 게임 진행 시간 하나만으로 정해진다 -
    /// 적분하지 않으므로 시간 배속(64배)에서도 1배와 같은 값이고 오차가 쌓이지 않는다.
    /// </summary>
    public static class SatelliteMath
    {
        /// <summary>지정 범위 경계의 허용 오차 (m). 경계는 포함한다(1,500m 는 되고 1,500.1m 는 안 된다). float 방향 두 개의 대원거리에 생기는 반올림(약 0.0004m)이 경계 위의 점을 밀어내지 않게 한다.</summary>
        public const double BoundaryToleranceMeters = 0.001;

        /// <summary>행성 중심에 대한 위성의 상대 위치 (m, 월드 축 기준, 행성 자전과 무관).</summary>
        public static DVec3 RelativePosition(Vector3 axis, double planetRadius, double altitude, double inclinationDeg,
            double ascendingNodeDeg, double phaseDeg, double periodSeconds, double playTime)
        {
            return OrbitMath.Position(axis, OrbitMath.OrbitRadius(planetRadius, altitude), inclinationDeg, ascendingNodeDeg,
                phaseDeg, playTime, periodSeconds);
        }

        /// <summary>
        /// 발사한 순간(launchPlayTime)에 궤도 각도가 startAngleDeg 이 되는 위상 [0, 360).
        /// <see cref="OrbitMath.AngleDeg"/> = 위상 + 360 x frac(시간 / 주기) 이므로 위상 = 원하는 각도 - 360 x frac(발사 시각 / 주기).
        /// </summary>
        public static double PhaseForStartAngle(double startAngleDeg, double launchPlayTime, double periodSeconds)
        {
            double turns = periodSeconds > 0.0 ? launchPlayTime / periodSeconds : 0.0;
            double fraction = turns - System.Math.Floor(turns);
            double phase = (startAngleDeg - 360.0 * fraction) % 360.0;
            return phase < 0.0 ? phase + 360.0 : phase;
        }

        /// <summary>궤도 속력 (m/s, 행성 중심 기준 관성계)</summary>
        public static double Speed(double planetRadius, double altitude, double periodSeconds)
        {
            return OrbitMath.Speed(OrbitMath.OrbitRadius(planetRadius, altitude), periodSeconds);
        }

        /// <summary>
        /// 위성 바로 아래 점의 천체 로컬 방향(단위). 위성 월드 위치에서 행성 중심을 빼고 행성의 현재 자전을 거꾸로 돌린다.
        /// 행성이 자전하므로 같은 위성도 시간이 지나면 다른 로컬 방향 위에 있다. 위성이 행성 중심과 겹치면 false.
        /// </summary>
        public static bool TrySubPointLocal(DVec3 satelliteWorld, DVec3 planetCenter, Quaternion bodyRotation, out Vector3 localDirection)
        {
            localDirection = Vector3.up;
            DVec3 relative = satelliteWorld - planetCenter;
            if (!(relative.Length > 0.0)) return false;
            Vector3 world = relative.Normalized.ToVector3();
            Vector3 local = Quaternion.Inverse(bodyRotation) * world;
            if (!(local.sqrMagnitude > 1e-12f) || float.IsNaN(local.x) || float.IsNaN(local.y) || float.IsNaN(local.z)) return false;
            localDirection = local.normalized;
            return true;
        }

        /// <summary>
        /// 지표 위 한 점(천체 로컬 방향)이 위성 바로 아래 점에서 footprintMeters(m) 안인가 (경계 포함, 지표를 따라 잰 대원거리).
        /// <paramref name="surfaceDistance"/> 는 잰 거리다. 방향이 유한하지 않거나 반지름이 0 이하면 false.
        /// </summary>
        public static bool InFootprint(Vector3 subPointLocal, Vector3 targetLocal, double planetRadius, double footprintMeters, out double surfaceDistance)
        {
            surfaceDistance = double.PositiveInfinity;
            if (!(planetRadius > 0.0) || !(footprintMeters >= 0.0)) return false;
            if (!CompassMath.Finite(subPointLocal) || !CompassMath.Finite(targetLocal)) return false;
            if (!(subPointLocal.sqrMagnitude > 1e-12f) || !(targetLocal.sqrMagnitude > 1e-12f)) return false;
            surfaceDistance = MapMath.SurfaceDistance(subPointLocal, targetLocal, planetRadius);
            return surfaceDistance <= footprintMeters + BoundaryToleranceMeters;
        }

        /// <summary>위성에서 지표를 내려다볼 때, 시야 절반 각(fovDegrees/2)이 지표를 가르는 반경 (m): 고도 x tan(절반 각). 평면 근사 - 고도 4,000m 에서 지표가 휘는 영향은 1,500m 안에서 몇 %다.</summary>
        public static double GroundHalfExtent(double altitude, double fovDegrees)
        {
            return altitude * System.Math.Tan(fovDegrees * 0.5 * System.Math.PI / 180.0);
        }
    }
}
