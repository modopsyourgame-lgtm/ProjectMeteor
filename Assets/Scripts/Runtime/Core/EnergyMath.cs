using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>에너지/업그레이드 수식. 상태가 없는 순수 함수라 EditMode 테스트로 바로 검증한다.</summary>
    public static class EnergyMath
    {
        /// <summary>업그레이드 비용 = 기본비용 × 배율^(현재레벨)</summary>
        public static float UpgradeCost(float baseCost, float multiplier, int currentLevel)
        {
            return baseCost * Mathf.Pow(multiplier, currentLevel);
        }

        /// <summary>실제 결제에 쓰는 정수 비용(반올림).</summary>
        public static int UpgradeCostInt(float baseCost, float multiplier, int currentLevel)
        {
            return Mathf.RoundToInt(UpgradeCost(baseCost, multiplier, currentLevel));
        }

        /// <summary>5차 추출기 업그레이드: 종류별 설치비 × 현재 레벨에 대응하는 비율. 실제 결제는 반올림.</summary>
        public static int TierUpgradeCostInt(int installCost, float[] ratios, int currentLevel)
        {
            if (ratios == null || ratios.Length == 0) return 0;
            float ratio = ratios[Mathf.Clamp(currentLevel - 1, 0, ratios.Length - 1)];
            return Mathf.Max(0, Mathf.RoundToInt(installCost * ratio));
        }

        /// <summary>나무·광석 각각을 반올림한다. 총점 반올림 뒤 재분배하지 않는다.</summary>
        public static ResourceCost TierUpgradeCost(ResourceCost installCost, float[] ratios, int currentLevel)
        {
            if (ratios == null || ratios.Length == 0) return ResourceCost.Zero;
            return installCost.ScaleRounded(ratios[Mathf.Clamp(currentLevel - 1, 0, ratios.Length - 1)]).NonNegative();
        }

        public static float LifeRatio(float life, float maxLife)
        {
            return maxLife > 0f ? Mathf.Clamp01(life / maxLife) : 0f;
        }

        /// <summary>추출기 출력 = 레벨별 기본출력 × (현재 행성 생명력 / 최대 생명력)</summary>
        public static float ExtractorOutput(float baseOutput, float life, float maxLife)
        {
            return baseOutput * LifeRatio(life, maxLife);
        }

        /// <summary>
        /// 소행성 위 추출기 출력 (2차 9단계) = 같은 레벨 행성 추출기의 기본 출력 × 배율(<c>asteroid.extractorOutputMultiplier</c>, 기본 0.5).
        /// 행성 생명력의 영향을 받지 않는다 - 행성 생명력이 줄어 행성 추출기 출력이 내려가도 소행성 추출기는 그대로다.
        /// </summary>
        public static float AsteroidExtractorOutput(float baseOutput, float multiplier)
        {
            return baseOutput * Mathf.Max(0f, multiplier);
        }
    }
}
