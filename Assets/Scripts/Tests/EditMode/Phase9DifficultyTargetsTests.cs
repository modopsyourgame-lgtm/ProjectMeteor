using NUnit.Framework;

namespace ProjectMeteor.Tests
{
    /// <summary>9차 7단계 난이도 목표 판정식의 경계 (양 끝 포함, 다른 끝남 이유 · 생존 못 함은 실패).</summary>
    public sealed class Phase9DifficultyTargetsTests
    {
        [TestCase(179.99, false)] [TestCase(180, true)] [TestCase(250, true)] [TestCase(300, true)] [TestCase(300.01, false)] [TestCase(double.NaN, false)]
        public void FirstArrivalIs180To300Seconds_Inclusive(double seconds, bool expected)
            => Assert.AreEqual(expected, DifficultyTargets.FirstArrival(seconds, out _));

        [TestCase(599.99, false)] [TestCase(600, true)] [TestCase(750, true)] [TestCase(900, true)] [TestCase(900.01, false)]
        public void NoDefenseFallsBetween10And15Minutes_Inclusive(double endedAt, bool expected)
            => Assert.AreEqual(expected, DifficultyTargets.NoDefense(GameState.GameOver, GameOverReason.HeadquartersDestroyed, endedAt, out _));

        [TestCase(1199.99, false)] [TestCase(1200, true)] [TestCase(1440, true)] [TestCase(1680, true)] [TestCase(1680.01, false)]
        public void OneTurretFallsBetween20And28Minutes_Inclusive(double endedAt, bool expected)
            => Assert.AreEqual(expected, DifficultyTargets.OneTurret(GameState.GameOver, GameOverReason.HeadquartersDestroyed, endedAt, out _));

        [Test]
        public void TheEndMustBeTheHeadquartersFalling_NotAnotherReasonOrStillPlaying()
        {
            Assert.IsFalse(DifficultyTargets.NoDefense(GameState.Playing, GameOverReason.None, 700, out string why)); StringAssert.Contains("not destroyed", why);
            Assert.IsFalse(DifficultyTargets.OneTurret(GameState.GameOver, GameOverReason.PlanetDestroyed, 1400, out why)); StringAssert.Contains("not destroyed", why);
            Assert.IsFalse(DifficultyTargets.OneTurret(GameState.Playing, GameOverReason.None, 1800, out _));
        }

        [TestCase(399.9f, 1, false)] [TestCase(400f, 1, true)] [TestCase(600f, 3, true)] [TestCase(800f, 1, true)] [TestCase(800.1f, 1, false)] [TestCase(600f, 0, false)]
        public void BasicDefenseKeeps40To80PercentOfTheHeadquarters_AndTheEnemiesDestroyAtLeastOneBuilding(float hp, int enemyKilledBuildings, bool expected)
            => Assert.AreEqual(expected, DifficultyTargets.Basic(GameState.Playing, 1800, hp, enemyKilledBuildings, out _));

        [Test]
        public void BasicDefenseMustReachThirtyMinutesStillPlaying()
        {
            Assert.IsFalse(DifficultyTargets.Basic(GameState.GameOver, 1500, 0, 5, out string why)); StringAssert.Contains("did not survive", why);
            Assert.IsFalse(DifficultyTargets.Basic(GameState.Playing, 1799, 600, 2, out _));
            Assert.IsTrue(DifficultyTargets.Basic(GameState.Playing, 1800.0004, 600, 2, out _));
        }
    }
}
