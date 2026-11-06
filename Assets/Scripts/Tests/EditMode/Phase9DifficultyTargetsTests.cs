using System.Linq;
using NUnit.Framework;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 난이도 목표 판정식의 경계 (양 끝 포함). 11차 1단계: 9차의 '모든 시드가 좁은 대역'을 분포 기준(판마다 넓은 범위 + 15판 중앙값 + 개수)으로 바꿨다 -
    /// 사용자가 명시한 판정 기준 변경이라 이전 경계 시험을 새 기준으로 교체했다(약화가 아니라 사양 변경).
    /// </summary>
    public sealed class Phase9DifficultyTargetsTests
    {
        static double[] Fifteen(double fill, params (int index, double value)[] set)
        {
            double[] v = Enumerable.Repeat(fill, 15).ToArray();
            foreach (var (i, x) in set) v[i] = x;
            return v;
        }

        [TestCase(179.99, false)] [TestCase(180, true)] [TestCase(250, true)] [TestCase(300, true)] [TestCase(300.01, false)] [TestCase(double.NaN, false)]
        public void FirstArrivalIs180To300Seconds_Inclusive(double seconds, bool expected)
            => Assert.AreEqual(expected, DifficultyTargets.FirstArrival(seconds, out _));

        // ── 무방어 ───────────────────────────────────────────

        [TestCase(479.99, false)] [TestCase(480, true)] [TestCase(750, true)] [TestCase(1080, true)] [TestCase(1080.01, false)]
        public void NoDefenseGame_IsEightToEighteenMinutes_Inclusive(double endedAt, bool expected)
            => Assert.AreEqual(expected, DifficultyTargets.NoDefenseGame(GameState.GameOver, GameOverReason.HeadquartersDestroyed, endedAt, out _));

        [Test]
        public void NoDefenseGame_MustEndWithTheHeadquartersFalling()
        {
            Assert.IsFalse(DifficultyTargets.NoDefenseGame(GameState.Playing, GameOverReason.None, 700, out string why)); StringAssert.Contains("not destroyed", why);
            Assert.IsFalse(DifficultyTargets.NoDefenseGame(GameState.GameOver, GameOverReason.PlanetDestroyed, 700, out _));
        }

        [TestCase(599.99, false)] [TestCase(600, true)] [TestCase(900, true)] [TestCase(900.01, false)]
        public void NoDefenseSet_MedianIsTenToFifteenMinutes_Inclusive(double median, bool expected)
            => Assert.AreEqual(expected, DifficultyTargets.NoDefenseSet(Fifteen(median), out _));

        [Test]
        public void NoDefenseSet_OneGameOutsideEightToEighteenMinutesFailsEvenWithAGoodMedian()
        {
            Assert.IsTrue(DifficultyTargets.NoDefenseSet(Fifteen(750, (0, 480), (1, 1080)), out _), "양 끝 포함");
            Assert.IsFalse(DifficultyTargets.NoDefenseSet(Fifteen(750, (0, 479)), out string why)); StringAssert.Contains("outside", why);
            Assert.IsFalse(DifficultyTargets.NoDefenseSet(Fifteen(750, (14, 1081)), out _));
        }

        // ── 포탑 1기 ─────────────────────────────────────────

        [TestCase(959.99, false)] [TestCase(960, true)] [TestCase(1440, true)] [TestCase(1800, true)] [TestCase(1920, true)] [TestCase(1920.01, false)]
        public void OneTurretGame_IsSixteenToThirtyTwoMinutes_Inclusive(double endedAt, bool expected)
            => Assert.AreEqual(expected, DifficultyTargets.OneTurretGame(GameState.GameOver, GameOverReason.HeadquartersDestroyed, endedAt, out _, out _));

        [Test]
        public void OneTurretGame_ThirtyMinuteSurvivalIsAllowedButReported()
        {
            Assert.IsTrue(DifficultyTargets.OneTurretGame(GameState.Playing, GameOverReason.None, 1800, out bool survived, out _)); Assert.IsTrue(survived);
            Assert.IsFalse(DifficultyTargets.OneTurretGame(GameState.Playing, GameOverReason.None, 1500, out survived, out string why)); Assert.IsFalse(survived); StringAssert.Contains("neither", why);
            Assert.IsFalse(DifficultyTargets.OneTurretGame(GameState.GameOver, GameOverReason.PlanetDestroyed, 1500, out _, out _));
        }

        [TestCase(1199.99, false)] [TestCase(1200, true)] [TestCase(1680, true)] [TestCase(1680.01, false)]
        public void OneTurretSet_MedianIsTwentyToTwentyEightMinutes_Inclusive(double median, bool expected)
            => Assert.AreEqual(expected, DifficultyTargets.OneTurretSet(Fifteen(median), out _));

        [Test]
        public void OneTurretSet_AllowsTwoSurvivorsButNotThree_AndEveryGameMustBeInRange()
        {
            Assert.IsTrue(DifficultyTargets.OneTurretSet(Fifteen(1500, (0, 1800), (1, 1800)), out _));
            Assert.IsFalse(DifficultyTargets.OneTurretSet(Fifteen(1500, (0, 1800), (1, 1800), (2, 1800)), out string why)); StringAssert.Contains("survivors", why);
            Assert.IsFalse(DifficultyTargets.OneTurretSet(Fifteen(1500, (3, 959)), out _));
            Assert.IsFalse(DifficultyTargets.OneTurretSet(Fifteen(1500, (3, 1921)), out _));
            Assert.IsTrue(DifficultyTargets.OneTurretSet(Fifteen(1500, (3, 960), (4, 1920)), out _), "양 끝 포함 (1920 은 생존이 아니라 범위 끝)");
        }

        // ── 기본 방어 ────────────────────────────────────────

        [TestCase(.1999f, false)] [TestCase(.20f, true)] [TestCase(.6f, true)] [TestCase(.95f, true)] [TestCase(.9501f, false)]
        public void BasicGame_MinimumHeadquartersIsTwentyToNinetyFivePercent_Inclusive(float ratio, bool expected)
            => Assert.AreEqual(expected, DifficultyTargets.BasicGame(GameState.Playing, 1800, ratio, out _));

        [Test]
        public void BasicGame_MustReachThirtyMinutesStillPlaying()
        {
            Assert.IsFalse(DifficultyTargets.BasicGame(GameState.GameOver, 1500, .5f, out string why)); StringAssert.Contains("did not survive", why);
            Assert.IsFalse(DifficultyTargets.BasicGame(GameState.Playing, 1799, .5f, out _));
            Assert.IsTrue(DifficultyTargets.BasicGame(GameState.Playing, 1800.0004, .5f, out _));
        }

        [TestCase(.3999, false)] [TestCase(.40, true)] [TestCase(.80, true)] [TestCase(.8001, false)]
        public void BasicSet_MedianOfTheMinimumsIsFortyToEightyPercent_Inclusive(double median, bool expected)
            => Assert.AreEqual(expected, DifficultyTargets.BasicSet(Fifteen(median), 15, out _));

        [Test]
        public void BasicSet_NeedsNineGamesWithABuildingKilledByEnemies_AndEveryGameInRange()
        {
            Assert.IsTrue(DifficultyTargets.BasicSet(Fifteen(.6), 9, out _));
            Assert.IsFalse(DifficultyTargets.BasicSet(Fifteen(.6), 8, out string why)); StringAssert.Contains("building", why);
            Assert.IsFalse(DifficultyTargets.BasicSet(Fifteen(.6, (0, .1999)), 15, out _));
            Assert.IsFalse(DifficultyTargets.BasicSet(Fifteen(.6, (0, .9501)), 15, out _));
            Assert.IsTrue(DifficultyTargets.BasicSet(Fifteen(.6, (0, .20), (1, .95)), 15, out _));
        }

        // ── 공통 ─────────────────────────────────────────────

        [Test]
        public void MedianOfAnEvenCountIsTheMeanOfTheMiddleTwo_AndASetNeedsExactlyFifteenGames()
        {
            Assert.AreEqual(2.5, DifficultyTargets.Median(new[] { 4.0, 1.0, 3.0, 2.0 }));
            Assert.IsNaN(DifficultyTargets.Median(new double[0]));
            Assert.IsFalse(DifficultyTargets.NoDefenseSet(new double[14], out string why)); StringAssert.Contains("15", why);
            Assert.IsFalse(DifficultyTargets.NoDefenseSet(Fifteen(750, (0, double.NaN)), out _));
        }
    }
}
