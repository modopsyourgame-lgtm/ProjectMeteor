using System;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>월드 북축과 관찰자의 접평면만 사용하는 방위 계산.</summary>
    public static class CompassMath
    {
        // 단위 방향의 투영에서 부동소수점 잔차만 구분하는 수치 한계다.
        const double DirectionEpsilon = 1e-12;
        const double DegreesPerRadian = 180.0 / Math.PI;

        internal static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        internal static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);
        internal static bool Finite(DVec3 value) => Finite(value.X) && Finite(value.Y) && Finite(value.Z);

        internal static bool TryUnit(Vector3 value, out DVec3 unit) => TryUnit(DVec3.From(value), out unit);
        internal static bool TryUnit(DVec3 value, out DVec3 unit)
        {
            unit = default;
            if (!Finite(value)) return false;
            double largest = Math.Max(Math.Abs(value.X), Math.Max(Math.Abs(value.Y), Math.Abs(value.Z)));
            if (!(largest > 0.0)) return false;
            var scaled = new DVec3(value.X / largest, value.Y / largest, value.Z / largest);
            double length = scaled.Length;
            unit = scaled * (1.0 / length);
            return true;
        }

        static bool Frame(Vector3 up, Vector3 northAxis, out DVec3 unitUp, out DVec3 north, out DVec3 east)
        {
            unitUp = north = east = default;
            if (!TryUnit(up, out DVec3 u) || !TryUnit(northAxis, out DVec3 axis)) return false;
            DVec3 projected = axis - u * DVec3.Dot(axis, u);
            if (projected.Length <= DirectionEpsilon)
            {
                DVec3 reference = OrbitMath.ReferenceDirection(axis.ToVector3());
                projected = reference - u * DVec3.Dot(reference, u);
            }
            if (!TryUnit(projected, out north) || !TryUnit(DVec3.Cross(u, north), out east)) return false;
            unitUp = u;
            return true;
        }

        /// <summary>극점의 북은 궤도 계산과 같은 결정적 적도 기준 방향이다. 동은 up × north다.</summary>
        public static bool TryFrame(Vector3 up, Vector3 northAxis, out Vector3 north, out Vector3 east)
        {
            north = east = Vector3.zero;
            if (!Frame(up, northAxis, out _, out DVec3 n, out DVec3 e)) return false;
            north = n.ToVector3(); east = e.ToVector3();
            return true;
        }

        static float Heading(DVec3 tangent, DVec3 north, DVec3 east)
        {
            double degrees = Math.Atan2(DVec3.Dot(tangent, east), DVec3.Dot(tangent, north)) * DegreesPerRadian;
            if (degrees < 0.0) degrees += 360.0;
            float result = (float)degrees;
            return result >= 360f ? 0f : result;
        }

        /// <summary>0=북, 90=동, [0,360). 수직 look은 false여서 표시 쪽이 마지막 유효 방위를 유지한다.</summary>
        public static bool TryHeading(Vector3 up, Vector3 forward, Vector3 northAxis, out float degrees)
        {
            degrees = 0f;
            if (!Frame(up, northAxis, out DVec3 u, out DVec3 north, out DVec3 east)
                || !TryUnit(forward, out DVec3 f)) return false;
            DVec3 tangent = f - u * DVec3.Dot(f, u);
            if (tangent.Length <= DirectionEpsilon) return false;
            degrees = Heading(tangent, north, east);
            return true;
        }

        /// <summary>목표까지 최단 대원의 초기 접선. 동일점에는 방위가 없고 대척점은 북 접선을 선택한다.</summary>
        public static bool TrySurfaceBearing(Vector3 up, Vector3 targetUp, Vector3 northAxis, out Vector3 tangent, out float degrees)
        {
            tangent = Vector3.zero; degrees = 0f;
            if (!Frame(up, northAxis, out DVec3 u, out DVec3 north, out DVec3 east)
                || !TryUnit(targetUp, out DVec3 target)) return false;
            double dot = DVec3.Dot(target, u);
            DVec3 projected = target - u * dot;
            if (projected.Length <= DirectionEpsilon)
            {
                if (dot >= 0.0) return false;
                projected = north;
            }
            if (!TryUnit(projected, out DVec3 direction)) return false;
            tangent = direction.ToVector3(); degrees = Heading(direction, north, east);
            return true;
        }

        /// <summary>heading에서 bearing까지의 상대각 [-180,180). 정확한 반대 방향은 -180이다.</summary>
        public static float DeltaDegrees(float heading, float bearing)
        {
            if (!Finite(heading)) throw new ArgumentOutOfRangeException(nameof(heading));
            if (!Finite(bearing)) throw new ArgumentOutOfRangeException(nameof(bearing));
            double delta = ((double)bearing % 360.0 - (double)heading % 360.0) % 360.0;
            if (delta >= 180.0) delta -= 360.0;
            else if (delta < -180.0) delta += 360.0;
            float result = (float)delta;
            return result >= 180f ? -180f : result;
        }
    }
}
