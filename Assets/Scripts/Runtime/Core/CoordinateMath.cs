using System.Globalization;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 9차 3단계: 위도 · 경도 입력 해석과 역변환(순수 함수). 기준은 <see cref="MapMath.LatitudeLongitude"/> 와 같다:
    /// 본초자오선 = 천체 로컬 forward 를 북축에 투영한 방향(극에서는 right), +경도 쪽 = cross(북, 본초자오선).
    /// (이 +경도 방향은 나침반의 서쪽이다: 나침반 동쪽은 up x north. 핵 좌표와 같은 기준을 쓰는 것이 요구라 그대로 둔다.)
    /// </summary>
    public static class CoordinateMath
    {
        public const int MaxTextLength = 16;
        public const string LatitudeRangeMessage = "위도는 -90 ~ 90 사이 숫자여야 합니다";
        public const string LongitudeRangeMessage = "경도는 -180 ~ 180 사이 숫자여야 합니다";
        public const string MissingMessage = "위도와 경도를 모두 입력하세요";
        public const string LatitudeNumberMessage = "위도를 숫자로 입력하세요";
        public const string LongitudeNumberMessage = "경도를 숫자로 입력하세요";

        /// <summary>위도 · 경도(도)에 해당하는 천체 로컬 단위 방향. <see cref="MapMath.LatitudeLongitude"/> 의 역이다.</summary>
        public static Vector3 DirectionFromLatitudeLongitude(float latitudeDegrees, float longitudeDegrees, Vector3 northAxis)
        {
            Vector3 north = northAxis.normalized;
            Vector3 meridian = Vector3.ProjectOnPlane(Vector3.forward, north);
            if (meridian.sqrMagnitude < 1e-8f) meridian = Vector3.ProjectOnPlane(Vector3.right, north);
            meridian.Normalize();
            Vector3 positiveLongitude = Vector3.Cross(north, meridian);
            float latitude = latitudeDegrees * Mathf.Deg2Rad, longitude = longitudeDegrees * Mathf.Deg2Rad;
            float cosine = Mathf.Cos(latitude);
            return (north * Mathf.Sin(latitude) + cosine * (meridian * Mathf.Cos(longitude) + positiveLongitude * Mathf.Sin(longitude))).normalized;
        }

        /// <summary>
        /// 월드의 한 점이 천체 위에서 가리키는 위도 · 경도(도). 핵 목표 미리보기와 같은 기준이다:
        /// 천체 중심에서 점까지의 방향을 천체의 현재 자전만큼 거꾸로 돌려 로컬 방향으로 만들고, 북축(월드 자전축)도 같이 로컬로 돌려 <see cref="MapMath.LatitudeLongitude"/> 에 넘긴다.
        /// 점이 천체 중심과 겹치면 false.
        /// </summary>
        public static bool TryBodyCoordinates(DVec3 world, DVec3 bodyCenter, Quaternion bodyRotation, Vector3 northAxisWorld,
            out float latitudeDegrees, out float longitudeDegrees)
        {
            latitudeDegrees = 0f; longitudeDegrees = 0f;
            DVec3 relative = world - bodyCenter;
            if (!(relative.Length > 0.0) || !CompassMath.Finite(northAxisWorld) || !(northAxisWorld.sqrMagnitude > 1e-12f)) return false;
            Quaternion inverse = Quaternion.Inverse(bodyRotation);
            Vector3 direction = inverse * relative.Normalized.ToVector3();
            Vector3 north = inverse * northAxisWorld.normalized;
            Vector2 coordinates = MapMath.LatitudeLongitude(direction, north);
            if (float.IsNaN(coordinates.x) || float.IsNaN(coordinates.y)) return false;
            latitudeDegrees = coordinates.x; longitudeDegrees = coordinates.y;
            return true;
        }

        /// <summary>
        /// 각도 한 칸을 읽는다. 숫자 · 소수점 하나 · 맨 앞 부호 하나만 받고(쉼표는 소수점으로 본다, 지수 · 천 단위 · 공백 안 됨), 유한하고 [min, max] 안(경계 포함)이어야 한다. -0 은 0 이다.
        /// </summary>
        public static bool TryParseAngle(string text, double min, double max, out double value)
        {
            value = 0.0;
            if (!TryParseNumber(text, out double parsed) || parsed < min || parsed > max) return false;
            value = parsed;
            return true;
        }

        static bool TryParseNumber(string text, out double value)
        {
            value = 0.0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string trimmed = text.Trim().Replace(',', '.');
            if (trimmed.Length == 0 || trimmed.Length > MaxTextLength) return false;
            int start = trimmed[0] == '-' || trimmed[0] == '+' ? 1 : 0;
            bool digit = false, dot = false;
            for (int i = start; i < trimmed.Length; i++)
            {
                char c = trimmed[i];
                if (c >= '0' && c <= '9') digit = true;
                else if (c == '.' && !dot) dot = true;
                else return false;
            }
            if (!digit) return false;
            if (!double.TryParse(trimmed, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double parsed)) return false;
            if (double.IsNaN(parsed) || double.IsInfinity(parsed)) return false;
            value = parsed == 0.0 ? 0.0 : parsed;
            return true;
        }

        /// <summary>위도 · 경도 두 칸을 함께 읽는다. 실패하면 한국어 이유를 돌려준다(둘 중 하나라도 비면 "모두 입력하세요").</summary>
        public static bool TryParseLatitudeLongitude(string latitude, string longitude, out float latitudeDegrees, out float longitudeDegrees, out string error)
        {
            latitudeDegrees = 0f; longitudeDegrees = 0f; error = string.Empty;
            if (string.IsNullOrWhiteSpace(latitude) || string.IsNullOrWhiteSpace(longitude)) { error = MissingMessage; return false; }
            if (!TryParseNumber(latitude, out double lat)) { error = LatitudeNumberMessage; return false; }
            if (lat < -90.0 || lat > 90.0) { error = LatitudeRangeMessage; return false; }
            if (!TryParseNumber(longitude, out double lon)) { error = LongitudeNumberMessage; return false; }
            if (lon < -180.0 || lon > 180.0) { error = LongitudeRangeMessage; return false; }
            latitudeDegrees = (float)lat; longitudeDegrees = (float)lon;
            return true;
        }
    }
}
