using NUnit.Framework;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 보호막 체력 규칙 (2차 4단계, 순수 클래스 ShieldModel): 감소 = 운석 남은 체력, 관통 잔여 체력, 회복 시작 시점(마지막 충돌 뒤 정확히 3초), 효율 비례, 오프라인 600초 재가동.
    /// 기본값(GameConfig): 최대 체력 400, 회복 지연 3초, 회복 20/초, 재가동 600초. 중형 운석 체력 120, 소형 25, 대형 400.
    /// </summary>
    public class ShieldModelTests
    {
        const double MaxHp = 400.0, Delay = 3.0, Regen = 20.0, Restart = 600.0;

        static ShieldModel New() => new ShieldModel(MaxHp, Delay, Regen, Restart);

        [Test]
        public void Hit_ReducesTheShieldByTheMeteorsRemainingHealth_AndTheMeteorIsGone()
        {
            ShieldModel s = New();
            ShieldHit hit = s.Hit(120.0); // 중형 운석
            Assert.IsTrue(hit.MeteorDestroyed);
            Assert.AreEqual(0.0, hit.MeteorHealthAfter);
            Assert.IsFalse(hit.ShieldDepleted);
            Assert.AreEqual(400.0, hit.ShieldHealthBefore);
            Assert.AreEqual(280.0, s.Health, "400 - 120");
            Assert.IsFalse(s.Offline);

            // 소형(25), 대형 일부 손상(남은 체력 37.5) 같은 임의의 체력도 그만큼 줄어든다
            s.Hit(25.0);
            s.Hit(37.5);
            Assert.AreEqual(280.0 - 25.0 - 37.5, s.Health, 1e-12);
            Assert.AreEqual(3, s.Absorbed);
            Assert.AreEqual(0, s.Pierced);
            Metric.Log($"보호막 체력 감소: 최대 {MaxHp} -> 중형(체력 120) 흡수 후 280, 소형(25) 흡수 후 255, 남은 체력 37.5 운석 흡수 후 {s.Health} (감소량 = 운석 남은 체력, 흡수 3회 관통 0회)");
        }

        [Test]
        public void MeteorWithMoreHealthThanTheShield_PiercesWithTheDifference_AndTheShieldGoesOffline()
        {
            ShieldModel s = new ShieldModel(100.0, Delay, Regen, Restart);
            ShieldHit hit = s.Hit(120.0); // 중형 120 > 보호막 100
            Assert.IsFalse(hit.MeteorDestroyed, "관통");
            Assert.AreEqual(20.0, hit.MeteorHealthAfter, "운석 체력 - 보호막 체력 = 120 - 100");
            Assert.IsTrue(hit.ShieldDepleted);
            Assert.AreEqual(100.0, hit.ShieldHealthBefore);
            Assert.AreEqual(0.0, s.Health);
            Assert.IsTrue(s.Offline, "체력 0 이면 꺼진다");
            Assert.AreEqual(Restart, s.RestartRemaining);
            Assert.AreEqual(1, s.Pierced);
            Assert.AreEqual(0, s.Absorbed);

            // 대형(400)이 중형 3개를 막고 남은 보호막(40) 위로: 3번 흡수 뒤 4번째 중형이 80 으로 관통
            ShieldModel full = New();
            full.Hit(120.0);
            full.Hit(120.0);
            full.Hit(120.0);
            Assert.AreEqual(40.0, full.Health, "중형 3개를 막으면 40 이 남는다");
            ShieldHit fourth = full.Hit(120.0);
            Assert.IsFalse(fourth.MeteorDestroyed);
            Assert.AreEqual(80.0, fourth.MeteorHealthAfter, "120 - 40");
            Assert.IsTrue(full.Offline);
            Metric.Log($"보호막 관통: 보호막 100 vs 중형 120 -> 운석 잔여 체력 {hit.MeteorHealthAfter}, 보호막 {s.Health} 오프라인 재가동 {s.RestartRemaining}초 / 최대 400 으로 중형 3개 흡수(남은 40) 후 4번째 중형은 잔여 체력 {fourth.MeteorHealthAfter} 로 관통, 오프라인");
        }

        [Test]
        public void MeteorWithEqualHealth_IsAbsorbed_NotPierced_ButTheShieldStillGoesOffline()
        {
            ShieldModel s = New();
            ShieldHit hit = s.Hit(400.0); // 대형 400 == 보호막 400
            Assert.IsTrue(hit.MeteorDestroyed, "운석 체력 > 보호막 체력 이 아니므로 관통하지 않는다");
            Assert.AreEqual(0.0, hit.MeteorHealthAfter);
            Assert.IsTrue(hit.ShieldDepleted);
            Assert.AreEqual(0.0, s.Health);
            Assert.IsTrue(s.Offline);
            Assert.AreEqual(1, s.Absorbed);
            Metric.Log("보호막 경계: 운석 체력 400 == 보호막 400 -> 운석 소멸(관통 없음), 보호막 0 으로 꺼짐");
        }

        [Test]
        public void Regeneration_StartsExactlyThreeSecondsAfterTheLastHit_NotBefore()
        {
            ShieldModel s = New();
            s.Hit(120.0); // 400 -> 280
            Assert.AreEqual(280.0, s.Health);

            // 0.25초(정확한 이진수) x 12 = 3.0초. 3.0초가 될 때까지 회복 0
            for (int i = 1; i <= 12; i++)
            {
                s.Tick(0.25, 1.0);
                Assert.AreEqual(280.0, s.Health, "마지막 충돌 뒤 " + (i * 0.25) + "초: 아직 회복하지 않는다");
            }
            Assert.AreEqual(3.0, s.SecondsSinceLastHit);
            Assert.IsFalse(s.IsFull);
            Assert.IsTrue(s.RegenWindowOpen, "정확히 3.0초에 회복 구간이 열린다");

            s.Tick(0.25, 1.0);
            Assert.AreEqual(280.0 + Regen * 0.25, s.Health, 1e-12, "3.0초 이후 첫 0.25초: +5");
            s.Tick(0.25, 1.0);
            Assert.AreEqual(290.0, s.Health, 1e-12);
            Metric.Log($"보호막 회복 시작: 충돌 뒤 0~3.00초 동안 체력 280 유지(12틱 x 0.25초), 3.25초 {280.0 + Regen * 0.25} (+5), 3.50초 {s.Health} (회복 {Regen}/초)");
        }

        [Test]
        public void Regeneration_OfATickThatCrossesTheDelay_CountsOnlyTheTimeAfterIt()
        {
            ShieldModel s = New();
            s.Hit(120.0);
            s.Tick(2.0, 1.0);
            Assert.AreEqual(280.0, s.Health);
            s.Tick(1.5, 1.0); // 2.0 -> 3.5초: 3.0 이후 0.5초만 회복
            Assert.AreEqual(280.0 + Regen * 0.5, s.Health, 1e-12);

            // 한 틱이 지연 시간을 한참 넘겨도 마찬가지: 충돌 뒤 10초 = 7초 회복
            ShieldModel big = New();
            big.Hit(200.0);
            big.Tick(10.0, 1.0);
            Assert.AreEqual(200.0 + Regen * 7.0, big.Health, 1e-12);
            Metric.Log($"보호막 회복 경계 틱: 2.0초 틱 후 1.5초 틱(3.5초) -> {s.Health} (기대 290), 10초 한 틱 -> {big.Health} (기대 340)");
        }

        [Test]
        public void Regeneration_AtTheRealFrameRate_MatchesTheClosedForm_AndStopsAtMax()
        {
            ShieldModel s = New();
            s.Hit(120.0);
            double dt = 1.0 / 60.0;
            double t = 0.0;
            double maxErr = 0.0;
            int ticks = 0;
            while (!s.IsFull && ticks < 100000)
            {
                s.Tick(dt, 1.0);
                t += dt;
                ticks++;
                double expected = System.Math.Min(MaxHp, 280.0 + Regen * System.Math.Max(0.0, t - Delay));
                maxErr = System.Math.Max(maxErr, System.Math.Abs(expected - s.Health));
            }
            Assert.IsTrue(s.IsFull);
            Assert.AreEqual(MaxHp, s.Health, "최대 체력 상한");
            Assert.Less(maxErr, 1e-9, "닫힌 식과의 오차");
            double expectedTime = Delay + 120.0 / Regen;
            Assert.AreEqual(expectedTime, t, 2.0 / 60.0);
            Metric.Log($"보호막 회복 (1/60초 틱): 280 -> 400 까지 {t:F4}초 (기대 {expectedTime:F4}초 = 3초 지연 + 120/20), 닫힌 식과 최대 오차 {maxErr:E2}, 최대 체력에서 멈춤");
        }

        [Test]
        public void ANewHit_RestartsTheThreeSecondWait()
        {
            ShieldModel s = New();
            s.Hit(100.0);
            s.Tick(5.0, 1.0); // 3초 지연 + 2초 회복 = +40
            Assert.AreEqual(300.0 + 40.0, s.Health, 1e-12);

            s.Hit(40.0); // 회복 중에 다시 맞음 -> 타이머 처음부터
            Assert.AreEqual(300.0, s.Health, 1e-12);
            Assert.AreEqual(0.0, s.SecondsSinceLastHit);
            s.Tick(2.75, 1.0);
            Assert.AreEqual(300.0, s.Health, 1e-12, "새 충돌 뒤 2.75초: 아직 회복 없음");
            s.Tick(0.5, 1.0); // 3.25초: 0.25초 회복
            Assert.AreEqual(300.0 + Regen * 0.25, s.Health, 1e-12);
        }

        [Test]
        public void Efficiency_ScalesRegenerationAndTheRestartCountdown_ButNotTheThreeSecondWait()
        {
            // 효율 0.5: 3초 지연은 그대로, 회복량은 절반
            ShieldModel half = New();
            half.Hit(120.0);
            half.Tick(3.0, 0.5);
            Assert.AreEqual(280.0, half.Health, "효율이 낮아도 지연은 실시간 3초");
            half.Tick(1.0, 0.5);
            Assert.AreEqual(280.0 + Regen * 0.5 * 1.0, half.Health, 1e-12, "회복 20/초 x 효율 0.5");

            // 효율 0: 지연 시간은 흐르지만 회복도 없다. 효율이 돌아오면 바로 회복이 시작된다.
            ShieldModel none = New();
            none.Hit(120.0);
            none.Tick(10.0, 0.0);
            Assert.AreEqual(280.0, none.Health, "효율 0: 회복 없음");
            Assert.AreEqual(10.0, none.SecondsSinceLastHit, 1e-12, "지연 시간(실시간)은 흐른다");
            none.Tick(1.0, 1.0);
            Assert.AreEqual(280.0 + Regen, none.Health, 1e-12, "효율이 돌아오면 이미 3초가 지났으니 바로 회복");

            // 오프라인 카운트다운: 효율 0.5 면 두 배(1200초), 0 이면 멈춤
            ShieldModel off = new ShieldModel(100.0, Delay, Regen, Restart);
            off.Hit(1000.0);
            Assert.IsTrue(off.Offline);
            off.Tick(1000.0, 0.0);
            Assert.AreEqual(Restart, off.RestartRemaining, 1e-9, "효율 0: 카운트다운 정지");
            off.Tick(600.0, 0.5);
            Assert.IsTrue(off.Offline);
            Assert.AreEqual(Restart - 300.0, off.RestartRemaining, 1e-9, "효율 0.5: 600초 동안 300초만 줄어든다");
            off.Tick(599.0, 0.5);
            Assert.IsTrue(off.Offline, "1199초 시점: 아직 오프라인");
            off.Tick(2.0, 0.5);
            Assert.IsFalse(off.Offline, "1201초 시점: 재가동");
            Assert.AreEqual(100.0, off.Health, "재가동하면 최대 체력");
            Metric.Log($"보호막 효율 비례: 효율 0.5 -> 회복 1초에 +{Regen * 0.5} (20 x 0.5), 3초 지연은 효율 무관 / 효율 0 -> 회복 0·지연 시간은 흐름·카운트다운 정지 / 재가동 카운트다운 효율 0.5 -> 1200초");
        }

        [Test]
        public void Offline_RestartsAfterExactlySixHundredSeconds_WithFullHealth()
        {
            ShieldModel s = New();
            s.Hit(1000.0); // 관통, 보호막 0
            Assert.IsTrue(s.Offline);
            Assert.AreEqual(0.0, s.Health);

            // 1초 틱 599번: 아직 오프라인 (남은 1초)
            for (int i = 0; i < 599; i++)
            {
                s.Tick(1.0, 1.0);
                Assert.IsTrue(s.Offline, "경과 " + (i + 1) + "초");
                Assert.AreEqual(0.0, s.Health, "오프라인 동안 회복 없음");
            }
            Assert.AreEqual(1.0, s.RestartRemaining, 1e-9);

            s.Tick(1.0, 1.0); // 정확히 600초
            Assert.IsFalse(s.Offline);
            Assert.AreEqual(MaxHp, s.Health, "재가동하면 최대 체력으로 복구");
            Assert.AreEqual(0.0, s.RestartRemaining);
            Metric.Log($"보호막 재가동: 체력 0 오프라인 -> 599초 시점 남은 {1.0}초 (체력 0 유지) -> 600초 시점 재가동, 체력 {s.Health} (최대)");
        }

        [Test]
        public void Offline_AtRealFrameRate_RestartsAtSixHundredSecondsWithinOneFrame()
        {
            ShieldModel s = New();
            s.Hit(1000.0);
            double dt = 1.0 / 60.0, t = 0.0;
            int ticks = 0;
            while (s.Offline && ticks < 100000)
            {
                s.Tick(dt, 1.0);
                t += dt;
                ticks++;
            }
            Assert.IsFalse(s.Offline);
            Assert.AreEqual(600.0, t, dt * 1.01, "한 틱 이내");
            Assert.AreEqual(MaxHp, s.Health);
            Metric.Log($"보호막 재가동 (1/60초 틱 {ticks}번): {t:F4}초 만에 재가동 (기대 600초, 오차 {t - 600.0:F4}초)");
        }

        [Test]
        public void SetHealth_DrivesTheOfflineState()
        {
            ShieldModel s = New();
            s.SetHealth(0.0);
            Assert.IsTrue(s.Offline);
            Assert.AreEqual(Restart, s.RestartRemaining);
            s.SetHealth(150.0);
            Assert.IsFalse(s.Offline);
            Assert.AreEqual(150.0, s.Health);
            s.SetHealth(1e9);
            Assert.AreEqual(MaxHp, s.Health, "상한");
        }
    }
}
