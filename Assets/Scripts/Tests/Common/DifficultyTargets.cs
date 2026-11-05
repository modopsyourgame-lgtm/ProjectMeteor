using System;
using System.Globalization;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 9차 7단계 난이도 목표(사용자 명세)의 판정식. 5시드 x 3방식 판정 실행이 판마다 이 식으로 통과/실패와 이유를 [P7TARGET] 줄에 남긴다 -
    /// 목표를 코드로 한 곳에 두고(시험의 단언과 보고서 표가 같은 숫자를 쓰게), 후보 값을 METEOR_TWEAK 로 걸어 볼 때 표를 자동으로 만들기 위한 것이다.
    /// 범위는 모두 양 끝을 포함한다. 첫 무리(HQ50 진입) 180~300초는 세 방식 공통이다.
    /// 8차까지의 단언(무방어 900~1500초 등)은 그대로 시험에 있고, 이 식은 그것을 대체하지 않는다 (아직 기본값이 목표를 못 채웠다 - 보고서 7단계).
    /// </summary>
    public static class DifficultyTargets
    {
        public const double FirstArrivalMin = 180, FirstArrivalMax = 300;
        public const double NoDefenseMin = 600, NoDefenseMax = 900;
        public const double OneTurretMin = 1200, OneTurretMax = 1680;
        public const double BasicSurviveSeconds = 1800;
        public const float BasicHqMin = 400f, BasicHqMax = 800f;
        public const int BasicEnemyKilledBuildingsMin = 1;

        public static bool FirstArrival(double seconds, out string why)
        {
            bool ok = seconds >= FirstArrivalMin && seconds <= FirstArrivalMax;
            why = ok ? "firstArrival ok" : "firstArrival " + F(seconds) + " outside " + F(FirstArrivalMin) + ".." + F(FirstArrivalMax);
            return ok;
        }

        /// <summary>무방어: 본부 파괴(GameOver + HeadquartersDestroyed)가 10~15분.</summary>
        public static bool NoDefense(GameState state, GameOverReason reason, double endedAt, out string why)
        {
            if (state != GameState.GameOver || reason != GameOverReason.HeadquartersDestroyed) { why = "not destroyed (" + state + "/" + reason + ")"; return false; }
            bool ok = endedAt >= NoDefenseMin && endedAt <= NoDefenseMax;
            why = ok ? "destroyed in window" : "destroyed at " + F(endedAt) + " outside " + F(NoDefenseMin) + ".." + F(NoDefenseMax);
            return ok;
        }

        /// <summary>포탑 1기: 본부 파괴가 20~28분.</summary>
        public static bool OneTurret(GameState state, GameOverReason reason, double endedAt, out string why)
        {
            if (state != GameState.GameOver || reason != GameOverReason.HeadquartersDestroyed) { why = "not destroyed (" + state + "/" + reason + ")"; return false; }
            bool ok = endedAt >= OneTurretMin && endedAt <= OneTurretMax;
            why = ok ? "destroyed in window" : "destroyed at " + F(endedAt) + " outside " + F(OneTurretMin) + ".." + F(OneTurretMax);
            return ok;
        }

        /// <summary>기본 방어: 30분 생존(Playing) + 본부 400~800 + 적이 부순 건물 1개 이상.</summary>
        public static bool Basic(GameState state, double endedAt, float headquartersHp, int enemyKilledBuildings, out string why)
        {
            if (state != GameState.Playing || endedAt < BasicSurviveSeconds - .001) { why = "did not survive (" + state + " at " + F(endedAt) + ")"; return false; }
            if (!(headquartersHp >= BasicHqMin && headquartersHp <= BasicHqMax)) { why = "hq " + F(headquartersHp) + " outside " + F(BasicHqMin) + ".." + F(BasicHqMax); return false; }
            if (enemyKilledBuildings < BasicEnemyKilledBuildingsMin) { why = "no building destroyed by enemies"; return false; }
            why = "ok"; return true;
        }

        static string F(double value) => value.ToString("F1", CultureInfo.InvariantCulture);
    }
}
