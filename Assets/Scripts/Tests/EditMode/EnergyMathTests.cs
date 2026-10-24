using System;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    public class EnergyMathTests
    {
        // 업그레이드 비용 = 기본비용 × 배율^(현재레벨)
        [TestCase(40f, 1.8f)]
        [TestCase(100f, 1.5f)]
        [TestCase(60f, 2.0f)]
        public void UpgradeCost_FollowsExponentialFormula(float baseCost, float multiplier)
        {
            var line = new StringBuilder();
            for (int level = 1; level <= 4; level++)
            {
                double expected = baseCost * Math.Pow(multiplier, level);
                float actual = EnergyMath.UpgradeCost(baseCost, multiplier, level);
                Assert.That(actual, Is.EqualTo(expected).Within(expected * 1e-5),
                    $"base={baseCost}, mult={multiplier}, level={level}");
                line.Append($"  Lv{level}->{level + 1}: {actual:F3} (공식 {expected:F3})");
            }
            Metric.Log($"UpgradeCost base={baseCost} mult={multiplier}{line}");
        }

        [Test]
        public void UpgradeCost_IsStrictlyExponential_RatioEqualsMultiplier()
        {
            float c1 = EnergyMath.UpgradeCost(40f, 1.8f, 1);
            float c2 = EnergyMath.UpgradeCost(40f, 1.8f, 2);
            float c3 = EnergyMath.UpgradeCost(40f, 1.8f, 3);
            Assert.That(c2 / c1, Is.EqualTo(1.8f).Within(1e-4f));
            Assert.That(c3 / c2, Is.EqualTo(1.8f).Within(1e-4f));
        }

        [Test]
        public void UpgradeCost_ReadsValuesFromConfig_NotHardcoded()
        {
            GameConfig cfg = GameConfig.CreateDefault();
            try
            {
                for (int level = 1; level <= 4; level++)
                {
                    Assert.That(cfg.energy.UpgradeCost(level),
                        Is.EqualTo(cfg.energy.upgradeBaseCost * Mathf.Pow(cfg.energy.upgradeCostMultiplier, level)).Within(1e-3f));
                }

                // 설정값만 바꿔도 결과가 따라 바뀌어야 한다.
                cfg.energy.upgradeBaseCost = 100f;
                cfg.energy.upgradeCostMultiplier = 3f;
                Assert.That(cfg.energy.UpgradeCost(2), Is.EqualTo(900f).Within(1e-3f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(cfg);
            }
        }

        [TestCase(40f, 1.8f, 1, 72)]
        [TestCase(40f, 1.8f, 2, 130)]   // 129.6 -> 130
        [TestCase(40f, 1.8f, 3, 233)]   // 233.28 -> 233
        [TestCase(40f, 1.8f, 4, 420)]   // 419.904 -> 420
        public void UpgradeCostInt_RoundsToNearestInteger(float baseCost, float multiplier, int level, int expected)
        {
            Assert.AreEqual(expected, EnergyMath.UpgradeCostInt(baseCost, multiplier, level));
        }

        // 출력 = 레벨별 기본출력 × (현재 행성 생명력 / 최대 생명력)
        [Test]
        public void ExtractorOutput_AtHalfLife_IsExactlyHalf_ForEveryLevel()
        {
            GameConfig cfg = GameConfig.CreateDefault();
            try
            {
                var line = new StringBuilder();
                for (int level = 1; level <= cfg.energy.maxLevel; level++)
                {
                    float baseOutput = cfg.energy.GetBaseOutput(level);
                    float full = EnergyMath.ExtractorOutput(baseOutput, 1000f, 1000f);
                    float half = EnergyMath.ExtractorOutput(baseOutput, 500f, 1000f);
                    Assert.That(full, Is.EqualTo(baseOutput).Within(1e-5f));
                    Assert.That(half, Is.EqualTo(baseOutput * 0.5f).Within(1e-5f));
                    Assert.That(half / full, Is.EqualTo(0.5f).Within(1e-6f));
                    line.Append($"  Lv{level}: {full:F2} -> {half:F2}");
                }
                Metric.Log("ExtractorOutput life 100% -> 50%" + line);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(cfg);
            }
        }

        [TestCase(1000f, 1f)]
        [TestCase(750f, 0.75f)]
        [TestCase(250f, 0.25f)]
        [TestCase(0f, 0f)]
        [TestCase(-5f, 0f)]      // 음수는 0으로
        [TestCase(1500f, 1f)]    // 최대 초과는 1로
        public void LifeRatio_IsClampedFraction(float life, float expected)
        {
            Assert.That(EnergyMath.LifeRatio(life, 1000f), Is.EqualTo(expected).Within(1e-6f));
        }

        [Test]
        public void LifeRatio_WithZeroMax_IsZero_NotNaN()
        {
            Assert.That(EnergyMath.LifeRatio(10f, 0f), Is.EqualTo(0f));
        }
    }
}
