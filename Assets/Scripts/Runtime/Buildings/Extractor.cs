using System;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 독립 설치하는 추출기 1~3단. 종류마다 같은 모델을 유지하며 Lv.1~3을 제자리 업그레이드한다.
    /// 행성에서는 생명력 비례, 소행성에서는 행성 생명력과 무관한 설정 배율로 생산한다.
    /// </summary>
    public sealed class Extractor : Building
    {
        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        static readonly EnergyConfig FallbackEnergy = new EnergyConfig();

        [SerializeField, Range(1, 3)] int tier = 1;
        [NonSerialized] int level = 1;

        Renderer[] glowRenderers;
        Color[] glowColors;
        MaterialPropertyBlock glowBlock;
        float appliedGlow = float.NaN;

        public int Tier => Mathf.Clamp(tier, 1, 3);
        public int Level => level;
        public int MaxLevel => Mathf.Clamp(EnergySettings.tierMaxLevel, 1, 3);
        public bool IsMaxLevel => level >= MaxLevel;

        EnergyConfig EnergySettings => GameManager.Instance != null ? GameManager.Instance.Config.energy : FallbackEnergy;

        public override BuildingKind Kind => Tier == 3 ? BuildingKind.ExtractorTier3 : Tier == 2 ? BuildingKind.ExtractorTier2 : BuildingKind.Extractor;
        public override string DisplayName => "추출기 " + Tier + "단 Lv." + level;
        public override int WireCapacity => WireSettings().extractorCapacity;

        /// <summary>행성 생명력이나 소행성 배율을 반영하기 전 종류·레벨별 출력.</summary>
        public float BaseOutput => EnergySettings.GetBaseOutput(Tier, level);

        public bool OnAsteroid => Body is Asteroid;

        public float AsteroidMultiplier
        {
            get
            {
                GameManager gm = GameManager.Instance;
                return gm != null ? gm.Config.asteroid.extractorOutputMultiplier : new AsteroidConfig().extractorOutputMultiplier;
            }
        }

        public override float Production
        {
            get
            {
                GameManager gm = GameManager.Instance;
                if (gm == null) return 0f;
                if (OnAsteroid) return EnergyMath.AsteroidExtractorOutput(BaseOutput, AsteroidMultiplier);
                if (gm.Planet == null) return 0f;
                return EnergyMath.ExtractorOutput(BaseOutput, gm.Planet.Life, gm.Planet.MaxLife);
            }
        }

        /// <summary>기존 기준으로 설정 비율을 반올림한 뒤 이행 배율로 총점·나무를 올림한다. 최대 레벨이면 0.</summary>
        public ResourceCost NextUpgradeCost
        {
            get
            {
                GameManager gm = GameManager.Instance;
                if (gm == null || IsMaxLevel) return ResourceCost.Zero;
                ResourceCost basis = gm.Buildings.CostOf(Kind);
                int scale = 20;
                if (gm.Config.derivedPrices != null)
                    gm.Config.derivedPrices.Resolve(Kind, basis, out basis, out scale);
                return PriceScaleMath.Scale(EnergyMath.TierUpgradeCost(basis, EnergySettings.upgradeCostRatios, level), scale);
            }
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            ApplyLevelGlow();
        }

        // 인스펙터에서 발광 배율을 바꿔도 재질 인스턴스나 매 프레임 할당 없이 반영한다.
        void LateUpdate()
        {
            float glow = LevelGlow;
            if (!appliedGlow.Equals(glow)) ApplyLevelGlow();
        }

        float LevelGlow
        {
            get
            {
                float[] glow = EnergySettings.levelGlow;
                return glow != null && glow.Length > 0 ? Mathf.Max(0f, glow[Mathf.Clamp(level - 1, 0, glow.Length - 1)]) : 1f;
            }
        }

        /// <summary>비용을 지불한 서비스만 호출한다. 객체·전선·위치·점유 반경은 유지된다.</summary>
        internal void UpgradeLevel()
        {
            level++;
            NotifyPowerChanged();
            ApplyLevelGlow();
        }

        protected override void OnHighlightCleared() => ApplyLevelGlow();

        void ApplyLevelGlow()
        {
            if (glowRenderers == null)
            {
                // 합친 모델은 재질 하나마다 렌더러 하나다. 발광 공유 재질을 쓰는 렌더러만 조절한다.
                Renderer[] all = GetComponentsInChildren<Renderer>(true);
                int count = 0;
                for (int i = 0; i < all.Length; i++) if (IsGlowRenderer(all[i])) count++;
                glowRenderers = new Renderer[count];
                glowColors = new Color[count];
                for (int i = 0, j = 0; i < all.Length; i++)
                {
                    if (!IsGlowRenderer(all[i])) continue;
                    glowRenderers[j] = all[i];
                    glowColors[j] = all[i].sharedMaterial.GetColor(EmissionColorId);
                    j++;
                }
                glowBlock = new MaterialPropertyBlock();
            }
            appliedGlow = LevelGlow;
            for (int i = 0; i < glowRenderers.Length; i++)
            {
                Renderer renderer = glowRenderers[i];
                if (renderer == null) continue;
                renderer.GetPropertyBlock(glowBlock);
                glowBlock.SetColor(EmissionColorId, glowColors[i] * appliedGlow);
                renderer.SetPropertyBlock(glowBlock);
            }
        }

        static bool IsGlowRenderer(Renderer renderer)
        {
            Material material = renderer.sharedMaterial;
            return material != null && material.name.StartsWith("Art_Emissive", StringComparison.Ordinal) && material.HasProperty(EmissionColorId);
        }
    }
}
