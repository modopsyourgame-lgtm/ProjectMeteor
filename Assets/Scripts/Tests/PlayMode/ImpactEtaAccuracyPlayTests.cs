using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 웨이브 패널 "운석 착탄까지" 숫자의 정확도 (5차 1단계 검토 보강). HUD 시험(<c>HudTimerPlayTests</c>)은 문구 · 키 · 우선순위를 보고, <c>ImpactEtaTests</c> 는 순수 계산을 본다 -
    /// 이 파일은 그 입력 세 값(떨어지는 운석 <c>ImpactEta.LiveMin</c> · 생성 대기 운석 <c>Waves.EarliestPendingImpactSeconds</c> · 다음 웨이브 예상 <c>Waves.NextWaveImpactEstimateSeconds</c>)이
    /// <b>실제로 일어나는 일</b>과 맞는지 본다: 구동기(<c>SimulationLoop.RunFrame</c>, 1/60초 스텝)로 세계를 끝까지 돌려 <c>Meteor.Ended</c> 에 적힌 실제 착탄 시각과 견준다.
    /// 방어시설 · 보호막 · 소행성이 없으니 모든 운석이 지표에 닿고, 행성 생명력은 크게 올려 게임오버가 시간을 멈추지 않게 한다. 배율 1 과 64 는 같은 스텝 열이라 결과가 비트까지 같아야 한다.
    ///
    /// 오차의 성질 (스텝 하나 = h = 1/60초): 연속식 예측은 '지표에 닿는 순간'이고 실제 착탄은 그 순간을 덮는 첫 스텝의 끝이다.
    ///  - 떨어지는 운석: 실제 - 예측 ∈ [0, h) (낙하가 스텝 단위로 올림된다).
    ///  - 생성 대기 운석: 생성도 스텝 단위로 올림되고 (생성 스텝의 끝에 만들어져 다음 스텝부터 떨어진다) 낙하도 올림되므로 실제 - 예측 ∈ [0, 2h). '한 스텝 이내'가 아니라 두 스텝 이내다.
    ///  - 다음 웨이브 예상: 하한이다 (웨이브 시작 시각 올림 + 가장 이른 생성 간격 + 낙하 올림). 실제 - 예상 &lt; 생성 흩어짐 + (적격 크기 사이 낙하 시간 차) + 3h.
    /// 예측이 실제보다 늦으면 안 된다 (아래쪽 경계는 부동소수 오차 1ms 만 허용).
    /// </summary>
    public class ImpactEtaAccuracyPlayTests
    {
        const float Dt = 1f / 60f;

        /// <summary>부동소수 오차 여유 (초)</summary>
        const double Eps = 1e-3;

        /// <summary>한 번 돌릴 때의 스텝 수 = 64배 프레임 하나. 배율 1 · 64 가 같은 게임 시각마다 값을 읽도록 모든 배율이 이 단위로 읽는다</summary>
        const int BatchSteps = 64;

        const int MaxSteps = 6000;

        struct EndEvent
        {
            public MeteorSize Size;
            public bool Impacted;
            public double Time;
        }

        /// <summary>어느 한 순간(게임 시각)에 HUD 입력 세 값을 읽은 것</summary>
        struct Reading
        {
            public double Now;
            public float Live;
            public float Pending;
            public float Estimate;
            public int WaveNumber;
            public int PendingCount;
        }

        TestWorld world;
        readonly List<EndEvent> ends = new List<EndEvent>();
        bool subscribed;

        [TearDown]
        public void TearDown()
        {
            Unsubscribe();
            GameInput.ResetToDevice();
            if (world != null)
            {
                world.Dispose();
                world = null;
            }
        }

        // ── 도우미 ──────────────────────────────────────────────

        void OnEnded(MeteorEnd e)
        {
            ends.Add(new EndEvent { Size = e.Size, Impacted = e.Impacted, Time = world.Gm.PlayTime });
        }

        void Unsubscribe()
        {
            if (!subscribed) return;
            Meteor.Ended -= OnEnded;
            subscribed = false;
        }

        /// <summary>새 세계를 만든다: 행성 자전 없음 (착탄 시각이 자전과 무관하다), 생명력은 아주 크게 (충돌이 게임오버를 부르지 않는다). 끝나면 <see cref="End"/>.</summary>
        void Begin(Action<GameConfig> tweak, bool withWaves)
        {
            ends.Clear();
            world = TestWorld.Create(c =>
            {
                c.planet.maxLife = 1e6f;
                tweak?.Invoke(c);
            }, withWaves);
            world.Planet.RotationSpeedDeg = 0f;
            Meteor.Ended += OnEnded;
            subscribed = true;
        }

        void End()
        {
            Unsubscribe();
            if (world != null)
            {
                world.Dispose();
                world = null;
            }
        }

        /// <summary>스텝 steps 개(1/60초씩)를 구동기로 돈다. 프레임 하나 = 스텝 multiplier 개라 steps 는 배율의 배수여야 한다</summary>
        void RunSteps(int steps, int multiplier)
        {
            Assert.AreEqual(0, steps % multiplier, "구성: 스텝 수는 배율의 배수");
            for (int i = 0; i < steps / multiplier; i++) world.Gm.Sim.RunFrame(Dt);
        }

        Reading Read()
        {
            WaveManager waves = world.Gm.Waves;
            return new Reading
            {
                Now = world.Gm.PlayTime,
                Live = ImpactEta.LiveMin(Meteor.Active),
                Pending = waves.EarliestPendingImpactSeconds,
                Estimate = waves.NextWaveImpactEstimateSeconds,
                WaveNumber = waves.WaveNumber,
                PendingCount = waves.PendingCount,
            };
        }

        /// <summary>운석 endCount 개가 모두 끝날 때까지 64스텝씩 돌며 읽는다 (readings 에 이어 붙인다)</summary>
        void RunUntilEnded(int multiplier, int endCount, List<Reading> readings)
        {
            int steps = 0;
            while (ends.Count < endCount && steps < MaxSteps)
            {
                RunSteps(BatchSteps, multiplier);
                steps += BatchSteps;
                readings.Add(Read());
            }
            Assert.AreEqual(endCount, ends.Count, "구성: " + MaxSteps + "스텝 안에 운석 " + endCount + "개가 모두 끝났다");
            for (int i = 0; i < ends.Count; i++) Assert.IsTrue(ends[i].Impacted, "구성: 방어시설이 없으니 모든 운석이 지표에 닿는다 (" + ends[i].Size + ")");
        }

        static string F(double value)
        {
            return value.ToString("F4", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// 지금(now) 읽은 카운트다운 eta(초)가 실제로 닿는 게임 시각 actual 과 맞는가. 예측(now + eta)은 실제보다 늦지 않고, 실제는 예측보다 stepsOfSlack 스텝 미만으로만 늦다.
        /// </summary>
        static void AssertCountsDownTo(double now, double eta, double actual, int stepsOfSlack, string what)
        {
            double predicted = now + eta;
            Assert.LessOrEqual(predicted, actual + Eps, what + ": 예측 " + F(predicted) + "초가 실제 착탄 " + F(actual) + "초보다 늦다 (하한이어야 한다)");
            Assert.Less(actual - predicted, stepsOfSlack * (double)Dt + Eps, what + ": 실제 착탄 " + F(actual) + "초가 예측 " + F(predicted) + "초보다 " + F(actual - predicted) + "초나 늦다 (허용 " + stepsOfSlack + "스텝)");
        }

        /// <summary>HUD 가 보일 숫자(초): <see cref="ImpactEta.Compute"/> → <see cref="ImpactEta.DisplayValue"/> 의 정수와 모드. kind 는 예상한 종류여야 한다</summary>
        static double Displayed(EtaKind expectedKind, Reading r, out bool tenths, out float seconds)
        {
            EtaKind kind = ImpactEta.Compute(r.Live, r.Pending, r.Estimate, out seconds);
            Assert.AreEqual(expectedKind, kind, "HUD 가 보일 종류 (live " + r.Live + ", pending " + r.Pending + ", estimate " + r.Estimate + ")");
            int value = ImpactEta.DisplayValue(seconds, out tenths);
            return tenths ? value / 10.0 : value;
        }

        /// <summary>화면 숫자의 반올림 허용치: 10분의 1초 모드 0.05, 정수 초 모드 0.5</summary>
        static double Rounding(bool tenths)
        {
            return tenths ? 0.05 : 0.5;
        }

        static void AssertSameReadings(List<Reading> a, List<Reading> b, string what)
        {
            Assert.AreEqual(a.Count, b.Count, what + ": 읽은 횟수");
            for (int i = 0; i < a.Count; i++)
            {
                string at = what + " #" + i + " (게임 시각 " + F(a[i].Now) + "초)";
                Assert.AreEqual(a[i].Now, b[i].Now, 1e-9, at + " 시각");
                Assert.AreEqual(a[i].Live, b[i].Live, at + " LiveMin");
                Assert.AreEqual(a[i].Pending, b[i].Pending, at + " 대기 운석 착탄");
                Assert.AreEqual(a[i].Estimate, b[i].Estimate, at + " 다음 웨이브 예상");
                Assert.AreEqual(a[i].WaveNumber, b[i].WaveNumber, at + " 웨이브 번호");
                Assert.AreEqual(a[i].PendingCount, b[i].PendingCount, at + " 대기 수");
            }
        }

        // ── (a) 떨어지는 운석 ───────────────────────────────────

        sealed class LiveRun
        {
            public double T0;
            public float LiveMin0;
            public readonly float[] Remaining = { 900f, 450f, 200f };   // 지표까지 남은 거리 (m): 소 45m/s -> 20초, 중 30m/s -> 15초, 대 20m/s -> 10초
            public readonly float[] Eta0 = new float[3];
            public readonly double[] Impact = new double[3];
            public readonly List<Reading> Readings = new List<Reading>();
        }

        LiveRun RunLive(int multiplier)
        {
            Begin(c => { }, withWaves: false);
            try
            {
                var run = new LiveRun();
                world.UseMultiplier(multiplier);
                for (int i = 0; i < 3; i++)
                {
                    MeteorConfig mc = world.Config.GetMeteor((MeteorSize)i);
                    float distance = world.Planet.Radius + mc.visualRadius + run.Remaining[i];
                    Meteor meteor = world.SpawnMeteor((MeteorSize)i, world.Planet.Center + Vector3.up * distance);
                    Assert.IsNotNull(meteor, "구성: " + (MeteorSize)i + " 운석 프리팹");
                    run.Eta0[i] = meteor.SecondsToImpact;
                    Assert.AreEqual(run.Remaining[i] / mc.fallSpeed, run.Eta0[i], Eps, "구성: " + (MeteorSize)i + " 운석의 남은 시간 = 남은 거리 / 낙하 속도");
                }
                run.T0 = world.Gm.PlayTime;
                run.LiveMin0 = ImpactEta.LiveMin(Meteor.Active);
                run.Readings.Add(Read());
                RunUntilEnded(multiplier, 3, run.Readings);
                for (int i = 0; i < 3; i++)
                {
                    int index = ends.FindIndex(e => e.Size == (MeteorSize)i);
                    Assert.GreaterOrEqual(index, 0, "구성: " + (MeteorSize)i + " 운석이 끝났다");
                    run.Impact[i] = ends[index].Time;
                }
                return run;
            }
            finally
            {
                End();
            }
        }

        [Test]
        public void ALiveMeteorsCountdown_IsTheMomentItReallyHitsTheGround_ForEverySize_AtX1AndX64()
        {
            LiveRun x1 = RunLive(1);
            LiveRun x64 = RunLive(64);

            foreach (LiveRun run in new[] { x1, x64 })
            {
                string who = run == x1 ? "x1" : "x64";
                double earliest = Math.Min(run.Impact[0], Math.Min(run.Impact[1], run.Impact[2]));

                // 운석 하나하나의 SecondsToImpact 는 실제 착탄 시각과 스텝 하나 이내로 맞는다 (소 · 중 · 대의 낙하 속도가 다르다)
                for (int i = 0; i < 3; i++) AssertCountsDownTo(run.T0, run.Eta0[i], run.Impact[i], 1, who + " " + (MeteorSize)i + " 운석의 SecondsToImpact");

                // LiveMin(Meteor.Active) = 가장 가까운 운석(대형 10초)이고 실제 첫 착탄과 맞는다
                Assert.AreEqual(run.Eta0[2], run.LiveMin0, 1e-6f, who + ": LiveMin 은 가장 먼저 닿을 운석(대형)의 시간");
                AssertCountsDownTo(run.T0, run.LiveMin0, earliest, 1, who + " LiveMin(Meteor.Active)");
                Assert.Less(run.Impact[2], run.Impact[1], "구성: 낙하 속도가 달라 착탄 순서는 대 -> 중 -> 소다");
                Assert.Less(run.Impact[1], run.Impact[0]);

                // 카운트다운 도중에도 맞는다: 읽은 순간마다 'now + LiveMin' = 아직 안 닿은 운석 중 가장 이른 실제 착탄
                int checkedReadings = 0;
                foreach (Reading r in run.Readings)
                {
                    double next = double.PositiveInfinity;
                    for (int i = 0; i < 3; i++)
                    {
                        if (run.Impact[i] > r.Now + 1e-9) next = Math.Min(next, run.Impact[i]);
                    }
                    if (double.IsPositiveInfinity(next))
                    {
                        Assert.IsTrue(float.IsPositiveInfinity(r.Live), who + ": 모두 닿은 뒤에는 LiveMin 이 +무한대 (게임 시각 " + F(r.Now) + "초)");
                        continue;
                    }
                    AssertCountsDownTo(r.Now, r.Live, next, 1, who + " 게임 시각 " + F(r.Now) + "초의 LiveMin");

                    // HUD 가 보일 숫자는 실제 남은 시간과 화면 반올림 + 스텝 하나 이내로 같다 (떨어지는 운석만 있으니 '정확')
                    double shown = Displayed(EtaKind.Exact, r, out bool tenths, out _);
                    Assert.AreEqual(next - r.Now, shown, Rounding(tenths) + Dt + Eps, who + " 게임 시각 " + F(r.Now) + "초: HUD 숫자 " + shown.ToString(CultureInfo.InvariantCulture) + " vs 실제 남은 시간 " + F(next - r.Now));
                    checkedReadings++;
                }
                Assert.GreaterOrEqual(checkedReadings, 10, who + ": 카운트다운 도중 읽은 횟수 (20초 / 64스텝)");
            }

            // 1배와 64배는 같은 스텝 열이라 착탄 시각도 읽은 값도 똑같다
            Assert.AreEqual(x1.T0, x64.T0, 1e-12);
            Assert.AreEqual(x1.LiveMin0, x64.LiveMin0);
            for (int i = 0; i < 3; i++)
            {
                Assert.AreEqual(x1.Eta0[i], x64.Eta0[i], (MeteorSize)i + " 남은 시간");
                Assert.AreEqual(x1.Impact[i], x64.Impact[i], 1e-9, (MeteorSize)i + " 실제 착탄 시각");
            }
            AssertSameReadings(x1.Readings, x64.Readings, "떨어지는 운석");
            Metric.Log("착탄 시간 정확도(떨어지는 운석): 대 " + F(x1.Eta0[2]) + " -> 실제 " + F(x1.Impact[2] - x1.T0) + "초, 중 " + F(x1.Eta0[1]) + " -> " + F(x1.Impact[1] - x1.T0) + "초, 소 " + F(x1.Eta0[0]) + " -> " + F(x1.Impact[0] - x1.T0)
                + "초 (스텝 " + F(Dt) + "초 이내, x1 = x64)");
        }

        // ── (b) 생성 대기 중인 운석 ─────────────────────────────

        sealed class PendingRun
        {
            public double T0;
            public float Pending0, Live0, Estimate0;
            public double FirstImpact;
            public int Distinct;
            public readonly List<Reading> Readings = new List<Reading>();
            public readonly List<EndEvent> Ends = new List<EndEvent>();
        }

        PendingRun RunPending(int multiplier)
        {
            Begin(c =>
            {
                c.wave.firstEventDelayMin = c.wave.firstEventDelayMax = 1e6f;      // 웨이브는 시험이 직접 시작한다 (자동 시작이 끼어들지 않게)
                c.wave.eventIntervalMin = c.wave.eventIntervalMax = 1e6f;
                c.wave.spawnAltitude = 600f;       // 낙하 시간이 짧다: 소 13.3초 · 중 19.9초 · 대 29.8초
                c.wave.spawnSpreadSeconds = 8f;
                c.wave.eventMeteorMin = c.wave.eventMeteorMax = 12;
                c.wave.eventMeteorGrowth = 0;
                c.wave.eventMeteorCap = 12;
                for (int i = 0; i < c.meteors.Length; i++)
                {
                    c.meteors[i].minimumGameSeconds = 0; c.meteors[i].lateWeightMultiplier = 1;    // 세 크기가 모두 첫 웨이브부터, 같은 가중치로 -> 크기가 섞인다 (가장 먼저 닿는 것이 가장 먼저 생성된 것이라는 보장이 없다)
                    c.meteors[i].spawnWeight = 1f;
                }
            }, withWaves: true);
            try
            {
                var run = new PendingRun();
                world.UseMultiplier(multiplier);
                WaveManager waves = world.Gm.Waves;
                RunSteps(192, multiplier);   // 3.2초: 웨이브 시계(elapsed)가 0 이 아니어야 '- elapsed' 가 빠진 공식이 드러난다
                Assert.AreEqual(0, waves.WaveNumber, "구성: 아직 첫 웨이브 전");
                run.T0 = world.Gm.PlayTime;
                Assert.AreEqual(192 * (double)Dt, run.T0, 1e-6, "구성: 게임 시간 3.2초");

                waves.StartWave();
                Assert.AreEqual(12, waves.PendingCount + Meteor.Active.Count, "구성: 웨이브 운석 12개가 대기 중이거나 이미 생성됐다");
                Assert.Greater(waves.PendingCount, 0, "구성: 흩어짐 8초라 대부분 생성 대기 중이다");
                run.Pending0 = waves.EarliestPendingImpactSeconds;
                run.Live0 = ImpactEta.LiveMin(Meteor.Active);
                run.Estimate0 = waves.NextWaveImpactEstimateSeconds;
                run.Readings.Add(Read());

                RunUntilEnded(multiplier, 12, run.Readings);
                run.Ends.AddRange(ends);
                run.FirstImpact = ends[0].Time;   // 이벤트는 일어난 순서대로 쌓인다: 첫 이벤트 = 전체 중 가장 이른 착탄
                var sizes = new HashSet<MeteorSize>();
                for (int i = 0; i < ends.Count; i++) sizes.Add(ends[i].Size);
                run.Distinct = sizes.Count;
                Assert.AreEqual(12, world.Gm.Stats.MeteorsSpawned, "구성: 12개가 모두 생성됐다");
                return run;
            }
            finally
            {
                End();
            }
        }

        [Test]
        public void APendingWaveMeteorsCountdown_IsTheEarliestRealImpactOfTheWave_WithinTwoSteps_AtX1AndX64()
        {
            PendingRun x1 = RunPending(1);
            PendingRun x64 = RunPending(64);

            foreach (PendingRun run in new[] { x1, x64 })
            {
                string who = run == x1 ? "x1" : "x64";
                Assert.GreaterOrEqual(run.Distinct, 2, who + ": 웨이브에 크기가 섞여 있다 (같은 크기 12개는 확률 1e-5)");
                Assert.IsTrue(float.IsPositiveInfinity(run.Live0), who + ": 웨이브가 시작된 직후에는 떨어지는 운석이 없다");
                Assert.IsFalse(float.IsInfinity(run.Pending0), who + ": 대기 운석의 착탄 시간이 있다");

                // 시작 직후 읽은 값 = 웨이브 전체의 실제 첫 착탄 (생성 · 낙하 올림 때문에 실제가 0 ~ 2 스텝 늦다)
                double actual0 = run.FirstImpact - run.T0;
                AssertCountsDownTo(run.T0, run.Pending0, run.FirstImpact, 2, who + " 웨이브 시작 직후의 EarliestPendingImpactSeconds");

                // 정확한 값이 있으니 HUD 는 예상('약')이 아니라 이 값을 보인다 (다음 웨이브 예상은 1e6 초 뒤로 유한하지만 쓰이지 않는다)
                Reading start = run.Readings[0];
                Assert.IsFalse(float.IsInfinity(start.Estimate), who + ": 구성: 예상도 유한하다");
                double shown0 = Displayed(EtaKind.Exact, start, out bool tenths0, out float seconds0);
                Assert.AreEqual(run.Pending0, seconds0, who + ": HUD 입력은 대기 운석 값이다");
                Assert.AreEqual(actual0, shown0, Rounding(tenths0) + 2 * Dt + Eps, who + ": HUD 숫자 " + shown0.ToString(CultureInfo.InvariantCulture) + " vs 실제 첫 착탄까지 " + F(actual0));

                // 카운트다운 도중: 대기 운석이 생성되어 떨어지는 운석으로 넘어가는 동안에도 min(LiveMin, 대기) 는 실제 첫 착탄을 계속 가리킨다
                int checkedReadings = 0;
                bool sawLive = false, sawPendingAndLive = false;
                foreach (Reading r in run.Readings)
                {
                    if (r.Now >= run.FirstImpact - 1e-9) continue;   // 첫 착탄 뒤에는 '첫 착탄'이 더는 앞일이 아니다
                    float minEta = Math.Min(r.Live, r.Pending);
                    Assert.IsFalse(float.IsInfinity(minEta), who + " 게임 시각 " + F(r.Now) + "초: 첫 착탄 전에는 정확한 값이 있다");
                    AssertCountsDownTo(r.Now, minEta, run.FirstImpact, 2, who + " 게임 시각 " + F(r.Now) + "초의 min(LiveMin, 대기)");
                    double shown = Displayed(EtaKind.Exact, r, out bool tenths, out _);
                    Assert.AreEqual(run.FirstImpact - r.Now, shown, Rounding(tenths) + 2 * Dt + Eps, who + " 게임 시각 " + F(r.Now) + "초의 HUD 숫자");
                    if (!float.IsInfinity(r.Live)) sawLive = true;
                    if (!float.IsInfinity(r.Live) && !float.IsInfinity(r.Pending)) sawPendingAndLive = true;
                    checkedReadings++;
                }
                Assert.GreaterOrEqual(checkedReadings, 4, who + ": 첫 착탄 전에 읽은 횟수");
                Assert.IsTrue(sawLive, who + ": 읽는 도중 대기 운석이 생성되어 떨어지는 운석이 생겼다 (대기 -> 떨어지는 중 넘어감)");
                Assert.IsTrue(sawPendingAndLive, who + ": 떨어지는 운석과 대기 운석이 함께 있는 순간도 읽었다 (둘 중 먼저 닿는 쪽을 고른다)");
            }

            // 1배와 64배는 같은 스텝 열이라 똑같다
            Assert.AreEqual(x1.T0, x64.T0, 1e-12);
            Assert.AreEqual(x1.Pending0, x64.Pending0, "시작 직후 대기 운석 착탄 시간");
            Assert.AreEqual(x1.FirstImpact, x64.FirstImpact, 1e-9, "실제 첫 착탄 시각");
            Assert.AreEqual(x1.Ends.Count, x64.Ends.Count);
            for (int i = 0; i < x1.Ends.Count; i++)
            {
                Assert.AreEqual(x1.Ends[i].Size, x64.Ends[i].Size, "끝난 운석 " + i + " 의 크기");
                Assert.AreEqual(x1.Ends[i].Time, x64.Ends[i].Time, 1e-9, "끝난 운석 " + i + " 의 시각");
            }
            AssertSameReadings(x1.Readings, x64.Readings, "대기 중인 운석");
            Metric.Log("착탄 시간 정확도(생성 대기): 웨이브 시작 직후 " + F(x1.Pending0) + "초 -> 실제 첫 착탄 " + F(x1.FirstImpact - x1.T0) + "초 (차이 " + F(x1.FirstImpact - x1.T0 - x1.Pending0) + "초, 두 스텝 " + F(2 * Dt) + "초 미만), 크기 "
                + x1.Distinct + "종류가 섞인 12개, 읽은 횟수 " + x1.Readings.Count + ", x1 = x64");
        }

        // ── (c) 다음 웨이브 예상 ────────────────────────────────

        /// <summary>실행이 쓴 설정의 운석 크기 정보 (세계를 치운 뒤에도 기대값을 계산하려고 값으로 복사해 둔다)</summary>
        struct MeteorFacts
        {
            public MeteorSize Size;
            public double MinimumGameSeconds;
            public float SpawnWeight, FallSpeed, Radius;
        }

        sealed class EstimateRun
        {
            public float Estimate0, TimeToNextWave0, Altitude, Spread;
            public double T0, FirstImpact;
            public readonly List<MeteorFacts> Meteors = new List<MeteorFacts>();
            public readonly List<Reading> Readings = new List<Reading>();
        }

        EstimateRun RunEstimate(int multiplier, bool mixedSizes)
        {
            Begin(c =>
            {
                c.wave.firstEventDelayMin = c.wave.firstEventDelayMax = 5f;
                c.wave.eventIntervalMin = c.wave.eventIntervalMax = 1e6f;
                c.wave.spawnAltitude = 600f;
                c.wave.spawnSpreadSeconds = 6f;
                c.wave.eventMeteorMin = c.wave.eventMeteorMax = 6;
                c.wave.eventMeteorGrowth = 0;
                c.wave.eventMeteorCap = 6;
                // 기본 변형은 첫 이벤트에 소형만 나오게 해 낙하 시간 차 0의 엄격한 상한을 유지한다.
                // 7차 2단계 (6차 독립 검사): 고정하지 않은 변형(mixedSizes)은 세 크기가 모두 후보인 첫 이벤트에서 낙하 시간 차가 있는 일반 상한을 확인한다 - 고정만으로는 크기가 섞이는 경우를 못 본다.
                c.meteors[0].minimumGameSeconds=0;
                c.meteors[1].minimumGameSeconds = mixedSizes ? 0 : 1000005; c.meteors[2].minimumGameSeconds = mixedSizes ? 0 : 3000005;
                foreach(MeteorConfig meteor in c.meteors) meteor.lateWeightMultiplier=1;
            }, withWaves: true);
            try
            {
                var run = new EstimateRun();
                world.UseMultiplier(multiplier);
                WaveManager waves = world.Gm.Waves;
                Assert.AreEqual(0, waves.WaveNumber, "구성: 첫 웨이브 전");
                run.Altitude = world.Config.wave.spawnAltitude;
                run.Spread = world.Config.wave.spawnSpreadSeconds;
                for (int i = 0; i < world.Config.meteors.Length; i++)
                {
                    MeteorConfig m = world.Config.meteors[i];
                    Assert.AreEqual(1,m.lateWeightMultiplier,"fixture weights stay constant for the independent ETA bound");
                    run.Meteors.Add(new MeteorFacts { Size = (MeteorSize)i, MinimumGameSeconds = m.minimumGameSeconds, SpawnWeight = m.spawnWeight, FallSpeed = m.fallSpeed, Radius = m.visualRadius });
                }
                run.T0 = world.Gm.PlayTime;
                run.Estimate0 = waves.NextWaveImpactEstimateSeconds;
                run.TimeToNextWave0 = waves.TimeToNextWave;
                run.Readings.Add(Read());
                RunUntilEnded(multiplier, 6, run.Readings);
                run.FirstImpact = ends[0].Time;
                return run;
            }
            finally
            {
                End();
            }
        }

        [TestCase(false)]   // 첫 이벤트에 소형만 (중 · 대형 등장 시각을 뒤로 고정)
        [TestCase(true)]    // 세 크기가 모두 후보 (7차 2단계)
        public void TheNextWaveEstimate_IsALowerBoundOfTheFirstRealImpact_AndTheGapNeverExceedsTheSpawnSpreadPlusTheFallSpread_AtX1AndX64(bool mixedSizes)
        {
            EstimateRun x1 = RunEstimate(1, mixedSizes);
            EstimateRun x64 = RunEstimate(64, mixedSizes);

            // 설정에서 따로 구한 기대값: 웨이브 1 에 나올 수 있는 크기 (최소 게임 시각이 지났고 고정 가중치가 양수이고 떨어진다) 와 그 낙하 시간 = (생성 고도 - 운석 반지름) / 낙하 속도.
            // WaveManager 의 식을 부르지 않고 여기서 다시 적는다.
            float altitude = x1.Altitude, spread = x1.Spread;
            Assert.AreEqual(600f, altitude, "구성: 생성 고도");
            Assert.AreEqual(6f, spread, "구성: 생성 흩어짐");
            var eligible = new List<MeteorSize>();
            double fastest = double.PositiveInfinity, slowest = 0.0;
            foreach (MeteorFacts m in x1.Meteors)
            {
                if (m.MinimumGameSeconds > x1.T0 + x1.TimeToNextWave0 || !(m.SpawnWeight > 0f) || !(m.FallSpeed > 0f)) continue;
                eligible.Add(m.Size);
                double fall = (altitude - m.Radius) / m.FallSpeed;
                fastest = Math.Min(fastest, fall);
                slowest = Math.Max(slowest, fall);
            }
            if (mixedSizes)
            {
                Assert.AreEqual(3, eligible.Count, "고정하지 않은 변형: 첫 이벤트에 세 크기가 모두 나올 수 있다");
                Assert.Greater(slowest - fastest, 1.0, "크기마다 낙하 시간이 달라 상한에 낙하 시간 차이가 더해진다");
            }
            else
            {
                Assert.AreEqual(1, eligible.Count, "명시한 시간 gate에서 첫 이벤트에 나올 수 있는 크기는 소형 하나다");
                Assert.AreEqual(MeteorSize.Small, eligible[0]);
                Assert.AreEqual(0.0, slowest - fastest, 1e-12, "적격 크기가 소형 하나뿐이라 낙하 시간 차이는 0 이다 - 그래서 아래 상한은 정확히 '흩어짐 + 올림 3스텝' 이다");
            }

            foreach (EstimateRun run in new[] { x1, x64 })
            {
                string who = run == x1 ? "x1" : "x64";

                // 예상 = 다음 웨이브까지 + 가장 빨리 떨어지는 적격 크기의 낙하 시간
                Assert.AreEqual(5f, run.TimeToNextWave0, 1e-6f, who + ": 구성: 첫 웨이브까지 5초");
                Assert.AreEqual(run.TimeToNextWave0 + fastest, run.Estimate0, Eps, who + ": 예상 = TimeToNextWave + 가장 빠른 적격 낙하 시간");

                // 실제 첫 착탄에 대해 하한이고, 차이는 생성 흩어짐 + 낙하 시간 차(0) + 올림 3스텝을 넘지 않는다
                double actual = run.FirstImpact - run.T0;
                Assert.GreaterOrEqual(actual, run.Estimate0 - Eps, who + ": 예상 " + F(run.Estimate0) + "초는 실제 첫 착탄 " + F(actual) + "초의 하한이다 (실제는 같거나 늦다)");
                double bound = spread + (slowest - fastest) + 3 * (double)Dt;
                Assert.LessOrEqual(actual - run.Estimate0, bound + Eps, who + ": 실제 첫 착탄 " + F(actual) + "초 - 예상 " + F(run.Estimate0) + "초 = " + F(actual - run.Estimate0) + "초가 상한 " + F(bound) + "초 (흩어짐 " + spread + "초 + 올림 3스텝)를 넘는다");

                // HUD: 첫 웨이브 전에는 운석이 없으니 '약' (예상) 이고 숫자는 예상과 화면 반올림 이내다. 하한이라 실제보다 크게 먼저 보일 수는 있어도 늦지는 않는다.
                Reading start = run.Readings[0];
                double shown0 = Displayed(EtaKind.Estimate, start, out bool tenths0, out float seconds0);
                Assert.AreEqual(run.Estimate0, seconds0, who + ": HUD 입력은 예상이다");
                Assert.AreEqual(run.Estimate0, shown0, Rounding(tenths0) + Eps, who + ": HUD 숫자는 예상의 반올림");
                Assert.LessOrEqual(shown0, actual + Rounding(tenths0) + Eps, who + ": 화면의 '약' 숫자가 실제 첫 착탄보다 늦게 나오면 안 된다");

                // 카운트다운: 웨이브 전에는 예상이 게임 시간과 1:1 로 줄고 (하한이 일정하게 유지된다), 웨이브가 시작되면 정확한 값으로 바뀌어 실제 첫 착탄을 두 스텝 이내로 가리킨다
                int beforeWave = 0, afterWave = 0;
                foreach (Reading r in run.Readings)
                {
                    if (r.Now >= run.FirstImpact - 1e-9) continue;
                    if (r.WaveNumber == 0)
                    {
                        Assert.AreEqual(run.Estimate0 - (r.Now - run.T0), r.Estimate, Eps, who + " 게임 시각 " + F(r.Now) + "초: 예상이 게임 시간과 함께 줄어든다");
                        Assert.IsTrue(float.IsPositiveInfinity(r.Live) && float.IsPositiveInfinity(r.Pending), who + ": 웨이브 전에는 떨어지는 운석도 대기 운석도 없다");
                        double shown = Displayed(EtaKind.Estimate, r, out bool tenths, out float seconds);
                        Assert.AreEqual(r.Estimate, seconds);
                        Assert.LessOrEqual(r.Now + shown, run.FirstImpact + Rounding(tenths) + Eps, who + " 게임 시각 " + F(r.Now) + "초: 예상 숫자는 실제 첫 착탄의 하한이다");
                        beforeWave++;
                    }
                    else
                    {
                        float minEta = Math.Min(r.Live, r.Pending);
                        Assert.IsFalse(float.IsInfinity(minEta), who + " 게임 시각 " + F(r.Now) + "초: 웨이브가 시작되면 정확한 값이 있다");
                        AssertCountsDownTo(r.Now, minEta, run.FirstImpact, 2, who + " 게임 시각 " + F(r.Now) + "초의 min(LiveMin, 대기)");
                        double shown = Displayed(EtaKind.Exact, r, out bool tenths, out _);
                        Assert.AreEqual(run.FirstImpact - r.Now, shown, Rounding(tenths) + 2 * Dt + Eps, who + " 게임 시각 " + F(r.Now) + "초의 HUD 숫자 (정확)");
                        afterWave++;
                    }
                }
                Assert.GreaterOrEqual(beforeWave, 3, who + ": 웨이브 전에 읽은 횟수 (5초 / 64스텝)");
                Assert.GreaterOrEqual(afterWave, 3, who + ": 웨이브 시작 뒤 첫 착탄 전에 읽은 횟수");
            }

            // 1배와 64배는 같은 스텝 열이라 똑같다
            Assert.AreEqual(x1.Estimate0, x64.Estimate0, "예상");
            Assert.AreEqual(x1.TimeToNextWave0, x64.TimeToNextWave0);
            Assert.AreEqual(x1.FirstImpact, x64.FirstImpact, 1e-9, "실제 첫 착탄 시각");
            AssertSameReadings(x1.Readings, x64.Readings, "다음 웨이브 예상");
            Metric.Log("착탄 시간 정확도(다음 웨이브 예상, " + (mixedSizes ? "세 크기 모두 후보" : "소형만") + "): 예상 " + F(x1.Estimate0) + "초 = 5초 + 가장 빠른 적격 낙하 " + F(fastest) + "초 -> 실제 첫 착탄 " + F(x1.FirstImpact - x1.T0) + "초 (차이 " + F(x1.FirstImpact - x1.T0 - x1.Estimate0)
                + "초 <= 흩어짐 " + spread + "초 + 3스텝), x1 = x64");
        }
    }
}
