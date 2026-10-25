using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>탐지 계산에 쓰는 레이더 한 대의 스냅샷: 행성 로컬 단위 방향(레이더 위치) + 전력 효율 0~1</summary>
    public struct RadarSample
    {
        public Vector3 Direction;
        public float Efficiency;

        public RadarSample(Vector3 direction, float efficiency)
        {
            Direction = direction;
            Efficiency = efficiency;
        }
    }

    /// <summary>
    /// 탐지 시스템의 순수 계산 (2차 5단계, 상태 없음). 모든 방향은 행성 로컬 단위 벡터, 거리는 지표를 따라 잰 호 길이(m)다.
    ///  - 탐지 고도(낙하 지점) = min(기본 탐지 고도 + Σ(그 지점이 담당 구역 안에 있는 레이더의 증가량 x 전력 효율), 최대 탐지 고도).
    ///  - 담당 구역 = 레이더 위치 중심 호 길이 반경 이내(경계 포함). 레이더 위치도 행성 로컬 방향이라 행성 자전과 무관하다.
    ///  - 운석은 (지표 위 고도 &lt;= 탐지 고도)일 때 탐지된다. 운석 고도 = 행성 중심까지 거리 - 행성 반지름.
    ///  - '그 구역으로 떨어질 운석' = 운석의 예상 낙하 지점. 웨이브 운석은 생성 때 정한 목표를 쓰고, 없으면 현재 낙하 방향을 낙하 시간 동안의 자전만큼 돌려 구한다(<see cref="ImpactLocalDirection"/>).
    /// </summary>
    public static class DetectionMath
    {
        /// <summary>
        /// 레이더 전력 효율 = 소비전력 설정이 0 이하면 전력 연결 없이도 100%, 아니면 전력망 충족률(0~1로 제한).
        /// </summary>
        public static float Efficiency(float consumptionSetting, float powerSatisfaction)
        {
            if (consumptionSetting <= 0f) return 1f;
            return Mathf.Clamp01(powerSatisfaction);
        }

        /// <summary>두 행성 로컬 방향 사이의 지표 호 길이 (m)</summary>
        public static double ArcMeters(Vector3 a, Vector3 b, float planetRadius)
        {
            return DropZoneMath.AngleRad(a, b) * planetRadius;
        }

        /// <summary>location 이 레이더(radarDirection)의 담당 구역(호 길이 반경 zoneRadius, 경계 포함) 안인가</summary>
        public static bool InZone(Vector3 radarDirection, Vector3 location, float zoneRadius, float planetRadius)
        {
            return ArcMeters(radarDirection, location, planetRadius) <= zoneRadius;
        }

        /// <summary>
        /// 구역 반경의 코사인. 런타임은 매 운석마다 각도(atan2)를 구하는 대신 단위 벡터 내적 &gt;= 이 값 으로 같은 판정을 한다
        /// (각도 &lt;= 반경 / 행성 반지름 과 같은 조건). 반경이 π x 행성 반지름 이상이면 -1(구 전체).
        /// </summary>
        public static double CosOfZone(float zoneRadius, float planetRadius)
        {
            if (planetRadius <= 0f) return -1.0;
            double angle = Math.Min(Math.PI, Math.Max(0.0, (double)zoneRadius / planetRadius));
            return Math.Cos(angle);
        }

        /// <summary>
        /// 담당 구역 판정의 내적 형태: 두 단위 벡터(double)의 내적이 cosZone 이상이면 구역 안.
        /// 반경이 구 전체(cosZone == -1)면 항상 안. <see cref="InZone"/> 과 같은 판정이다(경계에서 수 mm 이내).
        /// </summary>
        public static bool InZoneByDot(double dot, double cosZone)
        {
            return dot >= cosZone;
        }

        /// <summary>구역 안에 location 을 담당하는 레이더가 몇 대인가 (전력 효율과 무관하게 센다)</summary>
        public static int CountCovering(IReadOnlyList<RadarSample> radars, Vector3 location, float zoneRadius, float planetRadius)
        {
            int count = 0;
            for (int i = 0; i < radars.Count; i++)
            {
                if (InZone(radars[i].Direction, location, zoneRadius, planetRadius)) count++;
            }
            return count;
        }

        /// <summary>
        /// location 의 탐지 고도 (m, 지표 위) = min(기본 + Σ(구역 안 레이더의 증가량 x 효율), 최대).
        /// </summary>
        public static double DetectionAltitude(float baseAltitude, float maxAltitude, float bonusPerRadar, float zoneRadius, float planetRadius,
            Vector3 location, IReadOnlyList<RadarSample> radars)
        {
            double sum = 0.0;
            if (radars != null)
            {
                for (int i = 0; i < radars.Count; i++)
                {
                    if (InZone(radars[i].Direction, location, zoneRadius, planetRadius))
                    {
                        sum += (double)bonusPerRadar * Mathf.Clamp01(radars[i].Efficiency);
                    }
                }
            }
            return Cap(baseAltitude, maxAltitude, sum);
        }

        /// <summary>min(기본 탐지 고도 + 레이더 기여 합계, 최대 탐지 고도)</summary>
        public static double Cap(float baseAltitude, float maxAltitude, double radarContribution)
        {
            return Math.Min((double)baseAltitude + radarContribution, maxAltitude);
        }

        /// <summary>운석 고도 &lt;= 탐지 고도 이면 탐지 (같으면 탐지)</summary>
        public static bool IsDetected(double meteorAltitude, double detectionAltitude)
        {
            return meteorAltitude <= detectionAltitude;
        }

        /// <summary>
        /// 곧게 떨어지는 운석의 예상 낙하 지점 (행성 로컬 단위 방향).
        /// 운석은 월드에서 행성 중심을 향해 곧게 떨어지므로 월드 방향(fallWorldDirection)이 변하지 않는다. 닿는 순간의 행성 자전 각도는
        /// spinNowDeg + spinRateDegPerSec x secondsToImpact 이고, 그 회전의 역으로 월드 방향을 돌리면 행성 로컬 낙하 지점이다
        /// (<see cref="DropZoneMath.SpawnDirection"/> 의 역함수). 자전 속도가 0 이면 현재 회전만 반영한다.
        /// </summary>
        public static Vector3 ImpactLocalDirection(Vector3 fallWorldDirection, Vector3 spinAxis, double spinNowDeg, float spinRateDegPerSec, float secondsToImpact)
        {
            double spinAtImpact = spinNowDeg + (double)spinRateDegPerSec * secondsToImpact;
            Vector3 dir = fallWorldDirection.sqrMagnitude > 1e-12f ? fallWorldDirection.normalized : Vector3.up;
            return (Quaternion.Inverse(SphereMath.SpinRotation(spinAxis, spinAtImpact)) * dir).normalized;
        }
    }
}
