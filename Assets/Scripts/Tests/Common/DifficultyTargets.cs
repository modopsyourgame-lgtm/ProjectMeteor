using System;
using System.Collections.Generic;
using System.Globalization;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 난이도 목표의 판정식 (11차 1단계가 9차 7단계의 '모든 시드가 좁은 대역 안'을 분포 기준으로 바꿨다).
    /// 방어 경우(무방어 · 포탑 1기 · 기본 방어)마다 15판(씨앗 15개)을 재고, 두 층으로 본다:
    ///  - 판마다(Game*): 그 판이 넓은 허용 범위 안인가.
    ///  - 한 경우의 판 모음(*Set): 판마다 범위 + 중앙값이 목표 대역 안 + 개수 조건.
    /// 범위는 모두 양 끝 포함. 시각은 게임 초, 체력은 비율(0~1, 본부 최대 체력 대비)이다.
    /// 기본 방어의 체력은 30분 스냅샷이 아니라 30분 동안의 <b>최저값</b>이다 (본부 수리로 되돌아간 값을 쓰지 않는다).
    /// 첫 무리 3~5분(<see cref="FirstArrival"/>) · 간격 2~4분 · 침공 10분부터는 기존 그대로다.
    /// </summary>
    public static class DifficultyTargets
    {
        public const double FirstArrivalMin = 180, FirstArrivalMax = 300;
        public const int SetSize = 15;

        // 방어 없음: 본부 파괴, 중앙값 10~15분, 모든 판 8~18분
        public const double NoDefenseMedianMin = 600, NoDefenseMedianMax = 900, NoDefenseGameMin = 480, NoDefenseGameMax = 1080;
        // 포탑 1기: 본부 파괴, 중앙값 20~28분, 모든 판 16~32분(32분 = 30분 생존까지 포함), 30분 생존은 15판 중 2판까지
        public const double OneTurretMedianMin = 1200, OneTurretMedianMax = 1680, OneTurretGameMin = 960, OneTurretGameMax = 1920;
        public const double SurvivedSeconds = 1800;
        public const int OneTurretMaxSurvivors = 2;
        // 기본 방어: 모든 판 30분 생존, 최저 본부 체력 중앙값 40~80%, 모든 판 20~95%, 적이 건물을 부순 판이 15판 중 9판 이상
        public const double BasicMedianMin = .40, BasicMedianMax = .80, BasicGameMin = .20, BasicGameMax = .95;
        public const int BasicMinGamesWithBuildingKilled = 9;

        public static bool FirstArrival(double seconds, out string why)
        {
            bool ok = seconds >= FirstArrivalMin && seconds <= FirstArrivalMax;
            why = ok ? "firstArrival ok" : "firstArrival " + F(seconds) + " outside " + F(FirstArrivalMin) + ".." + F(FirstArrivalMax);
            return ok;
        }

        // ── 판마다 ───────────────────────────────────────────

        /// <summary>무방어 한 판: 본부 파괴(GameOver + HeadquartersDestroyed)가 8~18분</summary>
        public static bool NoDefenseGame(GameState state, GameOverReason reason, double endedAt, out string why)
        {
            if (state != GameState.GameOver || reason != GameOverReason.HeadquartersDestroyed) { why = "not destroyed (" + state + "/" + reason + ")"; return false; }
            bool ok = endedAt >= NoDefenseGameMin && endedAt <= NoDefenseGameMax;
            why = ok ? "destroyed in window" : "destroyed at " + F(endedAt) + " outside " + F(NoDefenseGameMin) + ".." + F(NoDefenseGameMax);
            return ok;
        }

        /// <summary>포탑 1기 한 판: 본부가 16~32분에 파괴되거나, 30분 생존(survived 로 알린다; 개수 조건은 모음에서 본다)</summary>
        public static bool OneTurretGame(GameState state, GameOverReason reason, double endedAt, out bool survived, out string why)
        {
            survived = state == GameState.Playing && endedAt >= SurvivedSeconds - .001;
            if (survived) { why = "survived the thirty minutes (counted against the limit of " + OneTurretMaxSurvivors + " per set)"; return true; }
            if (state != GameState.GameOver || reason != GameOverReason.HeadquartersDestroyed) { why = "neither destroyed nor survived (" + state + "/" + reason + " at " + F(endedAt) + ")"; return false; }
            bool ok = endedAt >= OneTurretGameMin && endedAt <= OneTurretGameMax;
            why = ok ? "destroyed in window" : "destroyed at " + F(endedAt) + " outside " + F(OneTurretGameMin) + ".." + F(OneTurretGameMax);
            return ok;
        }

        /// <summary>기본 방어 한 판: 30분 생존(Playing)하고 30분 동안의 최저 본부 체력 비율이 20~95%</summary>
        public static bool BasicGame(GameState state, double endedAt, float minHeadquartersRatio, out string why)
        {
            if (state != GameState.Playing || endedAt < SurvivedSeconds - .001) { why = "did not survive (" + state + " at " + F(endedAt) + ")"; return false; }
            bool ok = minHeadquartersRatio >= BasicGameMin && minHeadquartersRatio <= BasicGameMax;
            why = ok ? "ok" : "min hq " + F(minHeadquartersRatio) + " outside " + F(BasicGameMin) + ".." + F(BasicGameMax);
            return ok;
        }

        // ── 한 경우의 판 모음 ────────────────────────────────

        /// <summary>무방어 15판: 모든 판 8~18분 + 파괴 시각 중앙값 10~15분</summary>
        public static bool NoDefenseSet(IReadOnlyList<double> endedAt, out string why)
        {
            if (!HasSetSize(endedAt, out why)) return false;
            foreach (double t in endedAt)
                if (!(t >= NoDefenseGameMin && t <= NoDefenseGameMax)) { why = "game at " + F(t) + " outside " + F(NoDefenseGameMin) + ".." + F(NoDefenseGameMax); return false; }
            return MedianIn(endedAt, NoDefenseMedianMin, NoDefenseMedianMax, out why);
        }

        /// <summary>
        /// 포탑 1기 15판: 시각은 본부 파괴 시각이고 30분 생존한 판은 1800 으로 센다(검열값). 모든 판 16~32분, 생존 2판 이하, 중앙값 20~28분.
        /// </summary>
        public static bool OneTurretSet(IReadOnlyList<double> endedAt, out string why)
        {
            if (!HasSetSize(endedAt, out why)) return false;
            int survivors = 0;
            foreach (double t in endedAt)
            {
                if (t >= SurvivedSeconds - .001) survivors++;
                if (!(t >= OneTurretGameMin && t <= OneTurretGameMax)) { why = "game at " + F(t) + " outside " + F(OneTurretGameMin) + ".." + F(OneTurretGameMax); return false; }
            }
            if (survivors > OneTurretMaxSurvivors) { why = survivors + " survivors > " + OneTurretMaxSurvivors; return false; }
            return MedianIn(endedAt, OneTurretMedianMin, OneTurretMedianMax, out why);
        }

        /// <summary>기본 방어 15판: 모든 판 20~95%, 최저 체력 중앙값 40~80%, 적이 건물을 부순 판 9판 이상 (30분 생존은 판마다 따로 본다)</summary>
        public static bool BasicSet(IReadOnlyList<double> minHeadquartersRatio, int gamesWithBuildingKilled, out string why)
        {
            if (!HasSetSize(minHeadquartersRatio, out why)) return false;
            foreach (double r in minHeadquartersRatio)
                if (!(r >= BasicGameMin && r <= BasicGameMax)) { why = "game min hq " + F(r) + " outside " + F(BasicGameMin) + ".." + F(BasicGameMax); return false; }
            if (!MedianIn(minHeadquartersRatio, BasicMedianMin, BasicMedianMax, out why)) return false;
            if (gamesWithBuildingKilled < BasicMinGamesWithBuildingKilled) { why = "only " + gamesWithBuildingKilled + " games with a building killed by enemies (need " + BasicMinGamesWithBuildingKilled + ")"; return false; }
            why = "ok"; return true;
        }

        public static double Median(IReadOnlyList<double> values)
        {
            if (values == null || values.Count == 0) return double.NaN;
            var sorted = new List<double>(values); sorted.Sort();
            int n = sorted.Count;
            return n % 2 == 1 ? sorted[n / 2] : (sorted[n / 2 - 1] + sorted[n / 2]) * .5;
        }

        static bool HasSetSize(IReadOnlyList<double> values, out string why)
        {
            if (values == null || values.Count != SetSize) { why = "need " + SetSize + " games, got " + (values == null ? 0 : values.Count); return false; }
            foreach (double v in values) if (double.IsNaN(v)) { why = "NaN value"; return false; }
            why = null; return true;
        }

        static bool MedianIn(IReadOnlyList<double> values, double min, double max, out string why)
        {
            double median = Median(values);
            bool ok = median >= min && median <= max;
            why = ok ? "ok" : "median " + F(median) + " outside " + F(min) + ".." + F(max);
            return ok;
        }

        static string F(double value) => value.ToString("F2", CultureInfo.InvariantCulture);
    }
}
