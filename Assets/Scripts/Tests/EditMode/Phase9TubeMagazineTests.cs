using System.Collections.Generic;
using NUnit.Framework;

namespace ProjectMeteor.Tests
{
    /// <summary>9차 5단계: 미사일 발사대의 발사관 탄창 규칙 (순수 C#). 연사 후 대기, 단일 재장전 시계, 순환 순서, 큰 시간 조각, 전력 효율(시간 조각 비례), 장기 평균 속도.</summary>
    public sealed class Phase9TubeMagazineTests
    {
        const float Reload = 2.5f, Salvo = .5f;
        const int Tubes = 4;

        /// <summary>쏠 수 있는 틱마다 한 발씩 쏘며 seconds 동안 간다. 발사 시각과 발사관 번호를 모은다 (한 틱에 한 발)</summary>
        static List<(float time, int tube)> Run(TubeMagazine m, float seconds, float dt, float efficiency = 1f)
        {
            var shots = new List<(float, int)>();
            int ticks = (int)System.Math.Round(seconds / dt);
            for (int i = 1; i <= ticks; i++)
            {
                m.Advance(dt * efficiency, Reload);
                int tube = m.PeekTube();
                bool fired = tube >= 0;
                if (fired) { m.Commit(tube, Reload, Salvo); shots.Add((i * dt, tube)); }
                m.EndTick(fired);
            }
            return shots;
        }

        [Test]
        public void StartsFullyLoaded_FirstTubeFirst()
        {
            var m = new TubeMagazine(Tubes);
            Assert.AreEqual(Tubes, m.TubeCount); Assert.AreEqual(Tubes, m.LoadedCount); Assert.AreEqual(0, m.NextTube);
            for (int i = 0; i < Tubes; i++) Assert.IsTrue(m.IsLoaded(i));
            Assert.IsFalse(m.IsLoaded(Tubes)); Assert.IsFalse(m.IsLoaded(-1));
            Assert.AreEqual(0f, m.RefillRemaining); Assert.AreEqual(0f, m.SalvoRemaining);
            Assert.IsTrue(m.CanFire); Assert.AreEqual(0, m.PeekTube());
        }

        [Test]
        public void ATubeCountBelowOne_IsOne()
        {
            Assert.AreEqual(1, new TubeMagazine(0).TubeCount); Assert.AreEqual(1, new TubeMagazine(-4).TubeCount);
        }

        [Test]
        public void FourShotSalvo_ThenOneEveryReloadInterval_InTubeOrder()
        {
            var m = new TubeMagazine(Tubes);
            const float dt = .05f;
            var shots = Run(m, 15f, dt);
            Assert.AreEqual(9, shots.Count, "15초: 연사 4발(약 0.05 · 0.55 · 1.05 · 1.55초) + 2.5초마다 한 발(약 2.55 · 5.05 · 7.55 · 10.05 · 12.55초)");
            // 연사: 첫 틱, 이어서 0.5초 간격
            Assert.AreEqual(dt, shots[0].time, 1e-4f);
            for (int i = 1; i < Tubes; i++) Assert.AreEqual(Salvo, shots[i].time - shots[i - 1].time, dt + 1e-3f, i + "번째 연사 간격");
            // 연사 뒤 첫 발은 첫 발사 + 재장전 시간에 발사관 하나가 찬 직후, 그 뒤로 정확히 재장전 간격
            Assert.AreEqual(dt + Reload, shots[Tubes].time, dt + 1e-3f, "연사 뒤 대기: 첫 발사 + 2.5초");
            for (int i = Tubes + 1; i < shots.Count; i++) Assert.AreEqual(Reload, shots[i].time - shots[i - 1].time, dt + 1e-3f, i + "번째 간격");
            // 발사관은 0,1,2,3,0,1,... 로 순환한다 (재장전도 같은 순서라 호가 이어진다)
            for (int i = 0; i < shots.Count; i++) Assert.AreEqual(i % Tubes, shots[i].tube, "발 " + i);
        }

        [Test]
        public void OneReloadClock_NotOnePerTube_SoTheLongRunRateEqualsOneShotPerReload()
        {
            // 발사관마다 따로 2.5초 쿨다운이면 연사 뒤 4발이 2.5초 안에 다시 나가 평균이 4배가 된다: 단일 시계라 평균은 1/2.5 그대로 (처음 비축분만 더).
            // 1발 300 피해 / 2.5초 = 초당 120 (Docs/CombatNumbers.md). 비축분: 시계가 첫 발사 때 시작하므로 기대 초과량은 N - 1 + 끝의 소수점 몫 = 3 ~ 4 발이다.
            foreach (float seconds in new[] { 60f, 120f, 600f })
            {
                var m = new TubeMagazine(Tubes);
                var shots = Run(m, seconds, 1f / 60f);
                float surplus = shots.Count - seconds / Reload;
                Assert.That(surplus, Is.InRange(2.5f, 4.0f), seconds + "초: 발사 " + shots.Count + "발, 1/재장전 속도에서 처음 비축분만 더 많다");
                // 연사 뒤 구간: 연사 다음 첫 발(shots[Tubes])부터 마지막 발까지 재장전 간격(2.5초)마다 한 발씩 - 간격 수 = 발 수 - (Tubes + 1)
                float sustainedDps = (shots.Count - Tubes - 1) * 300f / (shots[shots.Count - 1].time - shots[Tubes].time);
                Assert.AreEqual(120f, sustainedDps, 1f, seconds + "초: 연사 뒤 구간의 평균 초당 피해");
            }
        }

        [Test]
        public void EfficiencyScalesTheReloadAndTheSalvoGap_ByPassingASmallerTimeSlice()
        {
            var m = new TubeMagazine(Tubes);
            var shots = Run(m, 40f, .05f, .5f);
            Assert.AreEqual(Salvo / .5f, shots[1].time - shots[0].time, .05f + 1e-3f, "효율 0.5: 연사 간격 1초");
            for (int i = Tubes + 1; i < shots.Count; i++) Assert.AreEqual(Reload / .5f, shots[i].time - shots[i - 1].time, .05f + 1e-3f, "효율 0.5: 재장전 간격 5초");
            var stopped = new TubeMagazine(Tubes);
            Run(stopped, 5f, .05f, 1f);
            float frozen = stopped.RefillRemaining; int loaded = stopped.LoadedCount;
            Run(stopped, 20f, .05f, 0f);
            Assert.AreEqual(frozen, stopped.RefillRemaining, 1e-6f, "효율 0 이면 재장전이 멈춘다"); Assert.AreEqual(loaded, stopped.LoadedCount);
        }

        [Test]
        public void ABigTimeSlice_RefillsSeveralTubes_ButOnlyOneShotIsTakenPerTick()
        {
            var m = new TubeMagazine(Tubes);
            for (int i = 0; i < Tubes; i++) { m.Advance(0f, Reload); int t = m.PeekTube(); m.Commit(t, Reload, 0f); }   // 간격 없이 네 발 (한 틱 한 발)
            Assert.AreEqual(0, m.LoadedCount); Assert.IsFalse(m.CanFire); Assert.AreEqual(-1, m.PeekTube());
            m.Advance(20f, Reload);
            Assert.AreEqual(Tubes, m.LoadedCount, "20초면 발사관 넷이 다 찬다 (2.5 · 5 · 7.5 · 10초)");
            Assert.AreEqual(0f, m.RefillRemaining, "모두 차면 시계는 쉰다");
            int tube = m.PeekTube(); Assert.AreEqual(0, tube);
            m.Commit(tube, Reload, Salvo);
            Assert.AreEqual(Tubes - 1, m.LoadedCount, "한 틱에는 한 발만 (Commit 한 번)");
        }

        [Test]
        public void TheRefillClockCarriesItsOvershoot_SoACoarseFrameRateKeepsTheAverageRate()
        {
            // dt 0.8 로 거칠게 돌려도 재장전 평균 간격은 2.5초 (이월): 60초 동안 보충된 발사관 수 = 24
            var m = new TubeMagazine(Tubes);
            int fired = 0;
            for (int i = 0; i < 75; i++) // 75 x 0.8 = 60초
            {
                m.Advance(.8f, Reload);
                int tube = m.PeekTube();
                if (tube >= 0) { m.Commit(tube, Reload, 0f); fired++; }
                m.EndTick(tube >= 0);
            }
            Assert.That(fired - 60f / Reload, Is.InRange(2.5f, 4.5f), "거친 틱에서도 평균은 1/2.5 (발사 " + fired + "발)");
        }

        [Test]
        public void ARefusedShot_ChangesNothing_AndTheSalvoRemainderIsNotHoardedWhileNothingIsFired()
        {
            var m = new TubeMagazine(Tubes);
            int tube = m.PeekTube();
            Assert.AreEqual(0, tube); Assert.AreEqual(Tubes, m.LoadedCount);   // 보기만 하면 상태가 그대로
            m.EndTick(false);
            Assert.AreEqual(Tubes, m.LoadedCount); Assert.AreEqual(0, m.NextTube);
            m.Commit(tube, Reload, Salvo);
            Assert.AreEqual(Salvo, m.SalvoRemaining, 1e-6f); Assert.IsFalse(m.CanFire);
            m.Advance(10f, Reload);   // 쏘지 않고 오래 기다려도 연사 간격이 음수로 쌓이지 않는다
            m.EndTick(false);
            Assert.AreEqual(0f, m.SalvoRemaining); Assert.IsTrue(m.CanFire);
            m.Commit(m.PeekTube(), Reload, Salvo);
            Assert.AreEqual(Salvo, m.SalvoRemaining, 1e-6f, "오래 쉬고 나서의 첫 발도 보통 간격을 둔다");
        }

        [Test]
        public void CommitOnAnEmptyOrInvalidTube_IsIgnored()
        {
            var m = new TubeMagazine(Tubes);
            m.Commit(7, Reload, Salvo); m.Commit(-1, Reload, Salvo);
            Assert.AreEqual(Tubes, m.LoadedCount);
            int tube = m.PeekTube(); m.Commit(tube, Reload, 0f);
            m.Commit(tube, Reload, 0f);
            Assert.AreEqual(Tubes - 1, m.LoadedCount, "이미 빈 발사관은 다시 쏘지 못한다");
        }

        [Test]
        public void ResetRestoresAFullMagazine_AndCanChangeTheTubeCount()
        {
            var m = new TubeMagazine(Tubes);
            Run(m, 5f, .05f);
            m.Reset(2);
            Assert.AreEqual(2, m.TubeCount); Assert.AreEqual(2, m.LoadedCount); Assert.AreEqual(0, m.NextTube); Assert.AreEqual(0f, m.RefillRemaining); Assert.AreEqual(0f, m.SalvoRemaining);
            Assert.AreEqual(2, Run(m, 1.2f, .05f).Count, "두 발사관: 연사 2발");
        }

        [Test]
        public void PeekTubeWithASkip_WalksTheLoadedTubesInTurn_AndChangesNothing()
        {
            var m = new TubeMagazine(Tubes);
            for (int skip = 0; skip < Tubes; skip++) Assert.AreEqual(skip, m.PeekTube(skip), "가득 찬 탄창: skip 번째 장전된 발사관");
            Assert.AreEqual(-1, m.PeekTube(Tubes), "건너뛸 만큼 장전된 발사관이 없다"); Assert.AreEqual(-1, m.PeekTube(-1));
            m.Commit(1, Reload, 0f);   // 1 이 비고 다음 순서는 2: 2 → 3 → 0 순서로 장전돼 있다
            Assert.AreEqual(2, m.NextTube);
            Assert.AreEqual(2, m.PeekTube()); Assert.AreEqual(2, m.PeekTube(0)); Assert.AreEqual(3, m.PeekTube(1)); Assert.AreEqual(0, m.PeekTube(2));
            Assert.AreEqual(-1, m.PeekTube(3), "장전된 것은 셋뿐");
            Assert.AreEqual(3, m.LoadedCount, "고르기만 해서는 상태가 바뀌지 않는다");
            var gap = new TubeMagazine(Tubes);
            gap.Commit(0, Reload, Salvo);
            Assert.AreEqual(-1, gap.PeekTube(1), "연사 간격 안에서는 skip 이 얼마든 쏠 수 없다");
        }

        [Test]
        public void ASkippedBlockedTube_IsNeitherFiredNorRefilled_AndTheOthersKeepTheLongRunRate()
        {
            // 발사관 0 의 사선이 영구히 막힌 발사대: 호출하는 쪽이 0 을 건너뛰고 다음 장전된 발사관을 쏜다 (한 틱에 한 발).
            // 0 은 계속 장전된 채 남고(쏘지 않았으니 비지도 않는다), 나머지 셋이 단일 재장전 시계로 돌아가며 장기 평균은 그대로 1발 / 재장전 시간이다.
            var m = new TubeMagazine(Tubes);
            const float dt = 1f / 60f;
            var fired = new List<int>();
            for (int i = 0; i < 60 * 120; i++)
            {
                m.Advance(dt, Reload);
                bool shot = false;
                for (int skip = 0; skip < m.LoadedCount; skip++)
                {
                    int tube = m.PeekTube(skip);
                    if (tube < 0) break;
                    if (tube == 0) continue;   // 이 발사관은 막혀 있다
                    m.Commit(tube, Reload, Salvo); fired.Add(tube); shot = true; break;
                }
                m.EndTick(shot);
            }
            Assert.IsFalse(fired.Contains(0), "막힌 발사관은 한 번도 쏘지 않았다"); Assert.IsTrue(m.IsLoaded(0), "쏘지 않았으니 계속 장전돼 있다");
            Assert.AreEqual(1, fired[0]); Assert.AreEqual(2, fired[1]); Assert.AreEqual(3, fired[2], "연사는 막힌 0 을 건너뛰어 1 → 2 → 3");
            // 처음 세 발(연사) 뒤에는 2.5초마다 한 발씩 (재장전 시계 하나): 120초 동안 3 + (120 - 첫 발사 시각) / 2.5 발 안팎
            float seconds = 120f;
            Assert.That(fired.Count - seconds / Reload, Is.InRange(1.5f, 3.5f), "120초 동안 " + fired.Count + "발: 장기 평균은 1 / 재장전 시간 (처음 비축분만 더)");
        }

        [Test]
        public void TheEarliestEmptiedTubeFillsFirst_EvenWhenTheFiringOrderSkippedOne()
        {
            var m = new TubeMagazine(Tubes);
            m.Commit(2, Reload, 0f);   // 2 가 먼저 비고
            m.Commit(0, Reload, 0f);   // 0 이 그다음에 빈다 (1 을 건너뛰고 쐈다)
            Assert.AreEqual(2, m.NextToRefill, "가장 먼저 비운 발사관이 먼저 찬다");
            m.Advance(Reload, Reload);
            Assert.IsTrue(m.IsLoaded(2)); Assert.IsFalse(m.IsLoaded(0));
            Assert.AreEqual(0, m.NextToRefill);
            m.Advance(Reload, Reload);
            Assert.IsTrue(m.IsLoaded(0)); Assert.AreEqual(-1, m.NextToRefill, "모두 차면 대기열이 비었다"); Assert.AreEqual(0f, m.RefillRemaining);
        }

        [Test]
        public void ARefillFollowsTheFiringOrder_TheEarliestEmptiedTubeFillsFirst()
        {
            var m = new TubeMagazine(Tubes);
            // 0 과 1 을 쏘고 하나 채운 상태: 0 이 먼저 찬다 (발사 순서)
            m.Commit(0, Reload, 0f); m.Commit(1, Reload, 0f);
            Assert.AreEqual(2, m.NextTube); Assert.IsFalse(m.IsLoaded(0)); Assert.IsFalse(m.IsLoaded(1)); Assert.IsTrue(m.IsLoaded(2)); Assert.IsTrue(m.IsLoaded(3));
            m.Advance(Reload, Reload);
            Assert.IsTrue(m.IsLoaded(0)); Assert.IsFalse(m.IsLoaded(1), "가장 먼저 쏜 발사관부터 찬다");
            Assert.AreEqual(2, m.PeekTube(), "다음 순서는 아직 장전된 2");
            m.Commit(2, Reload, 0f); m.Commit(3, Reload, 0f);
            Assert.AreEqual(0, m.PeekTube(), "3 다음은 0 (채워진 발사관)");
        }
    }
}
