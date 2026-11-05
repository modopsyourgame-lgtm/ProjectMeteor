using System;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 위성 한 기의 궤도 (9차 3단계). 소행성 궤도와 같은 해석식(<see cref="OrbitMath"/>)을 쓴다: 위치는 게임 진행 시간만의 함수다.
    /// 궤도면은 행성 자전축 기준이다 (기울기 = 궤도 법선과 자전축 사이 각, 승교점 = 적도면을 아래에서 위로 가로지르는 점의 경도).
    /// </summary>
    [Serializable]
    public class SatelliteOrbitConfig
    {
        [Tooltip("지표 위 고도 (m). 궤도 반지름 = 행성 반지름 + 고도. 4,000m 는 소행성의 낮은 궤도(2,500m)와 높은 궤도(6,000m) 사이의 서로 겹치지 않는 껍질이다")] [Min(1f)] public float altitude = 4000f;
        [Tooltip("궤도 주기 (초). 행성 자전 주기(450초)의 정수배나 약수(225 · 450 · 900 · 1350 · 1800 …)는 피한다 - 그러면 지표 궤적이 매 바퀴 같은 자리를 지나 일부 경도를 영영 지나가지 못한다")] [Min(1f)] public float periodSeconds = 1260f;
        [Tooltip("궤도면 기울기 (도): 궤도 법선과 행성 자전축 사이의 각. 위성이 갈 수 있는 가장 높은 위도 = min(기울기, 180 - 기울기)")] [Range(0f, 180f)] public float inclinationDeg = 80f;
        [Tooltip("승교점 경도 (도): 자전축 둘레로 기준 방향에서 잰 각")] public float ascendingNodeDeg = 0f;
        [Tooltip("발사 순간의 궤도 각도 (도), 승교점에서 잰다. 위성 세 기가 같은 궤도에서 한 자리에 겹쳐 시작하지 않게 서로 다르게 둔다")] public float startAngleDeg = 0f;
    }

    /// <summary>
    /// 위성 (9차 3단계): 우주선 건조소에서 발사하는 파괴되지 않는 관측 위성. 핵 목표를 '위성 바로 아래 반경 <see cref="footprintRadius"/> m 안'에서만 지정할 수 있다.
    /// 최대 <see cref="maxCount"/> 기, 발사 순서대로 <see cref="orbits"/> 의 0, 1, 2 번 궤도를 받는다. 비용은 우주선 건조 비용과 같은 값이다(최종 단위: 가격 배율을 따로 곱하지 않는다).
    /// 순수 계산은 <see cref="SatelliteMath"/>.
    /// </summary>
    [Serializable]
    public class SatelliteConfig
    {
        [Tooltip("동시에 띄울 수 있는 위성 수. 파괴되지 않으므로 지금까지 발사한 수와 같다")] [Min(0)] public int maxCount = 3;
        [Tooltip("위성 발사 비용 (총점). 우주선 건조 비용(spaceship.buildCost)과 같은 값 - 그쪽 값을 바꾸면 여기도 직접 바꾼다")] [Min(0)] public int buildCost = 2713;
        [Tooltip("위성 발사 비용 중 나무 몫. 우주선(spaceship.buildWood)과 같은 값")] [Min(0)] public int buildWood = 1085;
        [Tooltip("위성 바로 아래 점에서 지표를 따라 잰 핵 목표 지정 가능 반경 (m). 경계 포함")] [Min(1f)] public float footprintRadius = 1500f;
        [Tooltip("위성 궤도 목록. 발사한 순서대로 0, 1, 2 번을 받는다")]
        public SatelliteOrbitConfig[] orbits =
        {
            new SatelliteOrbitConfig { altitude = 4000f, periodSeconds = 1260f, inclinationDeg = 80f, ascendingNodeDeg = 0f,   startAngleDeg = 0f },
            new SatelliteOrbitConfig { altitude = 4000f, periodSeconds = 1260f, inclinationDeg = 55f, ascendingNodeDeg = 120f, startAngleDeg = 120f },
            new SatelliteOrbitConfig { altitude = 4000f, periodSeconds = 1260f, inclinationDeg = 30f, ascendingNodeDeg = 240f, startAngleDeg = 240f },
        };
        [Tooltip("위성 시점의 처음 시야각 (도). 고도 4,000m 에서 50도면 정면 아래를 볼 때 지표 반경 약 1,865m 가 보여 반경 1,500m 고리가 한 화면에 다 들어온다")] [Range(5f, 120f)] public float viewFovDegrees = 50f;
        [Tooltip("확대 한계 (도): 시야각이 이보다 작아지지 않는다")] [Range(1f, 120f)] public float minFovDegrees = 8f;
        [Tooltip("축소 한계 (도): 시야각이 이보다 커지지 않는다")] [Range(5f, 120f)] public float maxFovDegrees = 60f;
        [Tooltip("휠 한 칸에 시야각에 곱하는 비율 (확대는 이 값, 축소는 그 역수)")] [Range(0.5f, 0.99f)] public float zoomRatioPerStep = 0.8f;
        [Tooltip("보는 점을 위성 바로 아래에서 얼마나 옮길 수 있는가 (m, 지표 접평면). 지정 가능 반경과 같게 두면 반경 가장자리까지 화면 가운데로 가져올 수 있다")] [Min(0f)] public float panLimit = 1500f;
        [Tooltip("위성 모델 배율 (임시 기본 도형: 본체 + 태양 전지판 2장 + 안테나). 고도 4,000m 에서 맨눈으로 점으로 보이게 키운다")] [Min(0.1f)] public float visualScale = 3f;
    }
}
