using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 에너지 추출기. 레벨 1~5, 레벨마다 프리팹이 따로 있다.
    /// 출력 = 레벨별 기본출력 × (현재 행성 생명력 / 최대 생명력)
    /// </summary>
    public sealed class Extractor : Building
    {
        [SerializeField, Min(1)] int level = 1;

        public int Level => level;

        public override BuildingKind Kind => BuildingKind.Extractor;

        public override string DisplayName => "추출기 Lv." + level;

        /// <summary>행성 생명력이 반영되기 전 레벨별 기본 출력.</summary>
        public float BaseOutput
        {
            get
            {
                GameManager gm = GameManager.Instance;
                return gm != null ? gm.Config.energy.GetBaseOutput(level) : 0f;
            }
        }

        public override float Production
        {
            get
            {
                GameManager gm = GameManager.Instance;
                if (gm == null || gm.Planet == null) return 0f;
                return EnergyMath.ExtractorOutput(BaseOutput, gm.Planet.Life, gm.Planet.MaxLife);
            }
        }

        public bool IsMaxLevel
        {
            get
            {
                GameManager gm = GameManager.Instance;
                return gm == null || level >= gm.Config.energy.maxLevel;
            }
        }

        /// <summary>다음 레벨로 올리는 비용. 이미 최대 레벨이면 0.</summary>
        public int NextUpgradeCost
        {
            get
            {
                GameManager gm = GameManager.Instance;
                if (gm == null || IsMaxLevel) return 0;
                EnergyConfig e = gm.Config.energy;
                return EnergyMath.UpgradeCostInt(e.upgradeBaseCost, e.upgradeCostMultiplier, level);
            }
        }
    }
}
