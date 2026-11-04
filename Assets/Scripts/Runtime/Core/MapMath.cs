using System;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>천체 지표, double 월드 좌표와 축소한 지도 좌표 사이의 순수 기하.</summary>
    public static class MapMath
    {
        // Body-local forward defines the prime meridian. At the poles longitude is conventionally zero.
        public static Vector2 LatitudeLongitude(Vector3 direction, Vector3 northAxis)
        {
            Vector3 north = northAxis.normalized, point = direction.normalized;
            Vector3 meridian = Vector3.ProjectOnPlane(Vector3.forward, north);
            if (meridian.sqrMagnitude < 1e-8f) meridian = Vector3.ProjectOnPlane(Vector3.right, north);
            meridian.Normalize();
            float x = Vector3.Dot(point, meridian), y = Vector3.Dot(point, Vector3.Cross(north, meridian));
            float latitude = Mathf.Atan2(Vector3.Dot(point, north), Mathf.Sqrt(x * x + y * y)) * Mathf.Rad2Deg;
            float longitude = x*x + y*y < 1e-12f ? 0 : Mathf.Atan2(y, x) * Mathf.Rad2Deg;
            return new Vector2(latitude, longitude);
        }
        static void RequirePoint(DVec3 point, string parameter)
        {
            if (!CompassMath.Finite(point)) throw new ArgumentException("좌표는 유한해야 합니다", parameter);
        }
        static void RequireRadius(double radius)
        {
            if (!CompassMath.Finite(radius) || radius < 0.0) throw new ArgumentOutOfRangeException(nameof(radius));
        }
        static void RequireScale(double worldUnitsPerMapUnit)
        {
            if (!CompassMath.Finite(worldUnitsPerMapUnit) || !(worldUnitsPerMapUnit > 0.0))
                throw new ArgumentOutOfRangeException(nameof(worldUnitsPerMapUnit));
        }
        static bool TryRotation(Quaternion rotation, out DVec3 vector, out double scalar)
        {
            vector = default; scalar = 0.0;
            if (!CompassMath.Finite(rotation.x) || !CompassMath.Finite(rotation.y)
                || !CompassMath.Finite(rotation.z) || !CompassMath.Finite(rotation.w)) return false;
            double largest = Math.Max(Math.Max(Math.Abs((double)rotation.x), Math.Abs((double)rotation.y)),
                Math.Max(Math.Abs((double)rotation.z), Math.Abs((double)rotation.w)));
            if (!(largest > 0.0)) return false;
            double x = rotation.x / largest, y = rotation.y / largest, z = rotation.z / largest, w = rotation.w / largest;
            double inverseLength = 1.0 / Math.Sqrt(x * x + y * y + z * z + w * w);
            vector = new DVec3(x * inverseLength, y * inverseLength, z * inverseLength); scalar = w * inverseLength;
            return true;
        }
        static void RequireRotation(Quaternion rotation, out DVec3 vector, out double scalar)
        {
            if (!TryRotation(rotation, out vector, out scalar)) throw new ArgumentException("회전은 유한한 비영 Quaternion이어야 합니다", nameof(rotation));
        }
        static DVec3 Rotate(DVec3 point, DVec3 vector, double scalar)
        {
            DVec3 twiceCross = DVec3.Cross(vector, point) * 2.0;
            return point + twiceCross * scalar + DVec3.Cross(vector, twiceCross);
        }

        /// <summary>높이를 무시한 대원거리. 방향은 정규화하며 0 반지름은 거리0이다.</summary>
        public static double SurfaceDistance(Vector3 radialA, Vector3 radialB, double radius)
        {
            RequireRadius(radius);
            if (!CompassMath.TryUnit(radialA, out DVec3 a)) throw new ArgumentException("유한한 비영 방향이 필요합니다", nameof(radialA));
            if (!CompassMath.TryUnit(radialB, out DVec3 b)) throw new ArgumentException("유한한 비영 방향이 필요합니다", nameof(radialB));
            double distance = Math.Atan2(DVec3.Cross(a, b).Length, DVec3.Dot(a, b)) * radius;
            if (!CompassMath.Finite(distance)) throw new ArgumentOutOfRangeException(nameof(radius));
            return distance;
        }

        /// <summary>body-local 지표 방향을 현재 천체 pose의 월드 점으로 바꾼다. transform scale은 쓰지 않는다.</summary>
        public static DVec3 SurfacePoint(DVec3 center, Quaternion rotation, double radius, Vector3 localDirection)
        {
            RequirePoint(center, nameof(center)); RequireRadius(radius); RequireRotation(rotation, out DVec3 q, out double w);
            if (!CompassMath.TryUnit(localDirection, out DVec3 direction)) throw new ArgumentException("유한한 비영 방향이 필요합니다", nameof(localDirection));
            DVec3 result = center + Rotate(direction, q, w) * radius;
            RequirePoint(result, nameof(radius)); return result;
        }

        /// <summary>중심을 double로 뺀 뒤 축소·회전한다. 마지막 지도 점만 float로 내린다.</summary>
        public static Vector3 ToMap(DVec3 world, DVec3 origin, Quaternion rotation, double worldUnitsPerMapUnit)
        {
            RequirePoint(world, nameof(world)); RequirePoint(origin, nameof(origin)); RequireScale(worldUnitsPerMapUnit);
            RequireRotation(rotation, out DVec3 q, out double w);
            DVec3 relative = world - origin;
            var scaled = new DVec3(relative.X / worldUnitsPerMapUnit, relative.Y / worldUnitsPerMapUnit, relative.Z / worldUnitsPerMapUnit);
            DVec3 mapped = Rotate(scaled, q, w); RequirePoint(mapped, nameof(world));
            Vector3 result = mapped.ToVector3();
            if (!CompassMath.Finite(result)) throw new ArgumentException("지도 좌표가 float 범위를 넘습니다", nameof(world));
            return result;
        }

        /// <summary>지도 회전을 역변환하고 월드 단위를 복원한 뒤 double 중심을 더한다.</summary>
        public static DVec3 ToWorld(Vector3 map, DVec3 origin, Quaternion rotation, double worldUnitsPerMapUnit)
        {
            if (!CompassMath.Finite(map)) throw new ArgumentException("좌표는 유한해야 합니다", nameof(map));
            RequirePoint(origin, nameof(origin)); RequireScale(worldUnitsPerMapUnit); RequireRotation(rotation, out DVec3 q, out double w);
            DVec3 result = origin + Rotate(DVec3.From(map), -q, w) * worldUnitsPerMapUnit;
            RequirePoint(result, nameof(map)); return result;
        }

        /// <summary>표시 구의 가장 가까운 비음 교점을 body-local 방향으로 돌려준다. rayDistance는 지도 단위다.</summary>
        public static bool TryPickSurface(Ray mapRay, Vector3 mapCenter, float mapRadius, Quaternion bodyToMap,
            out float rayDistance, out Vector3 localDirection)
        {
            rayDistance = 0f; localDirection = Vector3.zero;
            if (!CompassMath.Finite(mapRay.origin) || !CompassMath.Finite(mapCenter)
                || !CompassMath.Finite(mapRadius) || !(mapRadius > 0f)
                || !CompassMath.TryUnit(mapRay.direction, out DVec3 direction)
                || !TryRotation(bodyToMap, out DVec3 q, out double w)) return false;

            DVec3 relative = DVec3.From(mapRay.origin) - DVec3.From(mapCenter);
            // float 정규화 Ray를 정확히 단위 길이라고 가정하지 않고 일반 이차식으로 구한다.
            double a = DVec3.Dot(direction, direction), b = DVec3.Dot(relative, direction);
            double c = DVec3.Dot(relative, relative) - (double)mapRadius * mapRadius;
            double discriminant = b * b - a * c;
            if (!CompassMath.Finite(discriminant) || discriminant < 0.0) return false;
            double root = Math.Sqrt(discriminant), near = (-b - root) / a, far = (-b + root) / a;
            double distance = near >= 0.0 ? near : far;
            if (!CompassMath.Finite(distance) || distance < 0.0 || distance > float.MaxValue) return false;
            if (!CompassMath.TryUnit(relative + direction * distance, out DVec3 radial)) return false;
            if (!CompassMath.TryUnit(Rotate(radial, -q, w), out DVec3 local)) return false;
            rayDistance = (float)distance; localDirection = local.ToVector3();
            return true;
        }
    }
}
