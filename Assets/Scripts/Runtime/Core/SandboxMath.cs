using System.Globalization;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 9차 2단계 샌드박스(F7)의 순수 계산: 운석 발사 계획, 소환 배치 나선, 숫자 입력 해석. 상태 · 유니티 객체 의존 없음(EditMode 시험 대상).
    /// 한계값은 설정 파일이 아니라 코드 상수다(개발 도구 전용이라 스키마를 올리지 않는다).
    /// </summary>
    public static class SandboxMath
    {
        public const float MinMeteorSeconds = 0.5f;
        public const float MaxMeteorSeconds = 3600f;
        public const float MinMeteorDiameter = 0.2f;
        public const float MaxMeteorDiameter = 200f;
        public const int MaxSpawnCount = 100;
        public const float MaxAheadMeters = 3000f;
        /// <summary>한 번에 여러 마리를 놓을 때 이웃과의 최소 간격(m). 이동기 몸 지름 2 * agentRadius + clearance = 1.1m 보다 넉넉하다.</summary>
        public const float SpawnSpacingMeters = 1.5f;
        /// <summary>황금각(도): 해바라기 배치의 이웃이 서로 겹치지 않게 번호마다 이만큼 돌린다.</summary>
        public const float GoldenAngleDegrees = 137.50776f;

        /// <summary>착탄까지 걸리는 시간에 맞춘 운석 발사 값.</summary>
        public readonly struct MeteorLaunch
        {
            /// <summary>지표 위 생성 고도(m)</summary>
            public readonly float Altitude;
            /// <summary>낙하 속도(m/s)</summary>
            public readonly float Speed;
            /// <summary>착탄까지 시간(초, 입력을 한계 안으로 자른 값)</summary>
            public readonly float Seconds;
            /// <summary>고도 상한 때문에 기본 속도보다 느리게 잡았다</summary>
            public readonly bool Slowed;
            public MeteorLaunch(float altitude, float speed, float seconds, bool slowed) { Altitude = altitude; Speed = speed; Seconds = seconds; Slowed = slowed; }
        }

        /// <summary>
        /// "seconds 초 뒤에 땅에 닿는" 운석의 생성 고도와 속도. 낙하 시간은 (고도 - 반지름) / 속도 이다(Meteor 의 접촉 판정과 같은 식).
        /// 정책: 크기별 기본 속도를 먼저 쓰고 고도 = 반지름 + 속도 * 시간 으로 잡는다. 그 고도가 상한(기본 8000m)을 넘으면 고도를 상한에 고정하고 속도를 낮춰 같은 시간을 맞춘다.
        /// </summary>
        public static MeteorLaunch PlanMeteorLaunch(float seconds, float radius, float defaultSpeed, float altitudeCap)
        {
            float t = float.IsNaN(seconds) ? MinMeteorSeconds : Mathf.Clamp(seconds, MinMeteorSeconds, MaxMeteorSeconds);
            float r = Mathf.Max(0f, radius);
            float v = Mathf.Max(0.01f, defaultSpeed);
            float cap = Mathf.Max(r + 1f, altitudeCap);
            float altitude = r + v * t;
            if (altitude <= cap) return new MeteorLaunch(altitude, v, t, false);
            return new MeteorLaunch(cap, (cap - r) / t, t, true);
        }

        /// <summary>해바라기 배치: 0번은 중심, 이후 번호는 반지름 spacing * sqrt(번호)에 황금각씩 돌린 자리. 접선 평면의 (오른쪽, 앞) 미터.</summary>
        public static Vector2 SpreadOffset(int index, float spacing)
        {
            if (index <= 0 || !(spacing > 0f)) return Vector2.zero;
            float radius = spacing * Mathf.Sqrt(index);
            float angle = index * GoldenAngleDegrees * Mathf.Deg2Rad;
            return new Vector2(radius * Mathf.Sin(angle), radius * Mathf.Cos(angle));
        }

        /// <summary>
        /// 선택 입력 칸. 비어 있으면 성공하고 value 는 null(= 기본값을 쓴다). 숫자 · 소수점 하나만 받는다(쉼표 · 부호 · 지수 · 공백 안 됨).
        /// 유한하고 [min, max] 안이 아니면 실패한다.
        /// </summary>
        public static bool TryParseOptional(string text, float min, float max, out float? value)
        {
            value = null;
            if (string.IsNullOrWhiteSpace(text)) return true;
            if (!TryParseNumber(text.Trim(), out float parsed) || parsed < min || parsed > max) return false;
            value = parsed;
            return true;
        }

        /// <summary>필수 입력 칸(수량 · 거리 · 시간 · 지름). 비어 있거나 한계 밖이면 실패한다.</summary>
        public static bool TryParseRequired(string text, float min, float max, out float value)
        {
            value = 0f;
            if (string.IsNullOrWhiteSpace(text)) return false;
            return TryParseNumber(text.Trim(), out value) && value >= min && value <= max;
        }

        static bool TryParseNumber(string text, out float value)
        {
            value = 0f;
            if (text.Length == 0 || text.Length > 12) return false;
            bool dot = false, digit = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c >= '0' && c <= '9') digit = true;
                else if (c == '.' && !dot) dot = true;
                else return false;
            }
            return digit && float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
