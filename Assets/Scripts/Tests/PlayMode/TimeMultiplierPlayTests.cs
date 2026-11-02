using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 시간 배속 검증 (5차 1단계, 개발 도구 [ ] 키 1 -> 2 -> ... -> 64배). 배속은 Time.timeScale 이 아니라 구동기(<see cref="SimulationLoop"/>)가 같은 갱신 순서를 잘게 나눈 스텝으로 여러 번 도는 것이다.
    /// 그래서 64배에서도 게임 시간으로 본 결과가 1배와 같아야 한다 - 이 파일이 그것을 구동기의 공개 면(계약)만 보고 독립적으로 확인한다:
    ///  (1) 시나리오 S1~S7 을 배율 1 · 8 · 64 (일부는 2 · 4 · 16 · 32 도)로 돌려 사건 목록 · 횟수 · 결과 · 시각 · 착탄 지점 · 발사/피해 · 재가동/재장전 시각 · 공전 주기가 같다 (2의 거듭제곱 배율 + 프레임 1/60초에서는 같은 스텝이라 비트까지 같다),
    ///  (2) 음성 대조군: 프레임 하나를 하위 스텝으로 나누지 않고 거친 스텝 '하나'로 돌리면 알려진 열화(포탑 발사 약 1/12.8, 레이저 격추 늦음, 웨이브 생성 격자화)가 나온다 - 이 비교가 열화를 잡아낸다는 증거,
    ///  (3) 구동기 자체: 손으로 쓴 기준 루프와 같다, 프레임 길이가 달라도 스텝은 잘게 나뉜다, 스텝 상한, 등록 시스템의 단계, 한 시스템이 매 스텝 예외를 던져도 나머지는 돌고 로그는 프레임당 3개로 막는다,
    ///      꺼 둔 컴포넌트는 얼어 있다, 배속 키(사다리 · 건설 메뉴 · 모달 · 게임 오버 · 개발 도구 꺼짐 · 우주선 조종),
    ///  (4) 실제 Update 루프 두 가지 ([UnityTest]): 64배의 프레임당 시간 흐름, 구동기를 1배로 강제한 것이 기존 Update 들과 같은 세계를 만든다 (웨이브 + 자전 + 돔 + 포탑 + 소행성 + 극의 방어 마당:
    ///      포탑 · 레이저 · 미사일 발사대 · 핵 사일로 - 프레임마다 SampleFrame 으로 표본을 떠서 가드가 빠지면 발사 수 · 피해 · 미사일 · 재장전 시간이 달라지게 한다),
    ///  (5) 5차 1단계 검토 보강: 두 웨이브 + 떨어지는 파편(S4w, 기준 루프와 견줘 웨이브 타이머와 파편 스냅샷을 잡는다), 연출 억제의 아래쪽 경계(섬광 · 폭발이 마지막 스텝에는 반드시 있다).
    /// 하네스는 <c>SimHarness.cs</c>.
    /// </summary>
    public class TimeMultiplierPlayTests
    {
        const float Dt = 1f / 60f;

        TestWorld world;
        float savedCaptureDeltaTime;
        bool captureSaved;
        int savedVSync;
        int savedTargetFrameRate;

        [TearDown]
        public void TearDown()
        {
            if (captureSaved)
            {
                Time.captureDeltaTime = savedCaptureDeltaTime;
                QualitySettings.vSyncCount = savedVSync;
                Application.targetFrameRate = savedTargetFrameRate;
                captureSaved = false;
            }
            GameInput.ResetToDevice();
            if (world != null)
            {
                world.Dispose();
                world = null;
            }
        }

        /// <summary>
        /// 실제 루프 시험의 프레임 길이를 고정한다: Time.captureDeltaTime = seconds (게임 시간은 프레임마다 정확히 이만큼), 수직 동기화와 목표 프레임 속도는 풀어서 프레임을 가능한 한 빨리 돈다.
        /// 바꾼 전역 설정은 TearDown 이 되돌린다.
        /// </summary>
        void FixFrameLength(float seconds)
        {
            savedCaptureDeltaTime = Time.captureDeltaTime;
            savedVSync = QualitySettings.vSyncCount;
            savedTargetFrameRate = Application.targetFrameRate;
            captureSaved = true;
            Time.captureDeltaTime = seconds;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
        }

        // ── 도우미 ──────────────────────────────────────────────

        /// <summary>시나리오를 배율마다 돌리고 첫 번째(기준) 기록과 나머지가 모두 같은지 단정한다. 기록들을 돌려준다.</summary>
        static SimTrace[] RunLadder(SimScenario scenario, params int[] multipliers)
        {
            var traces = new SimTrace[multipliers.Length];
            for (int i = 0; i < multipliers.Length; i++) traces[i] = SimHarness.Run(scenario, SimRunOptions.X(multipliers[i]));
            for (int i = 1; i < traces.Length; i++) SimCompare.AssertSame(traces[0], traces[i], SimCompareOptions.Exact, scenario.Name);
            return traces;
        }

        static void Press(FakeInput input, SimulationLoop sim, int direction)
        {
            input.TimeScaleStepPressed = direction;
            sim.BeginFrame();
            input.TimeScaleStepPressed = 0;
        }

        static string Grid(double seconds)
        {
            return seconds.ToString("F4", CultureInfo.InvariantCulture);
        }

        // ── (1) S1~S7: 배율마다 같다 ─────────────────────────────

        [Test]
        public void S1_ThreeTurretsAgainstAStream_ShootTheSameShotsAtTheSameTimes_AtX1_X8_X64()
        {
            SimTrace[] t = RunLadder(SimScenarios.TurretStream(), 1, 8, 64);
            SimTrace x1 = t[0], x8 = t[1], x64 = t[2];

            // 시나리오가 의미 있다: 대본이 운석 10개를 만들었고, 64배에서도 하나도 지표에 닿지 않고 모두 격추됐다 (총알이 운석을 건너뛰지 않는다)
            Assert.AreEqual(10, x64.MeteorsSpawned, "대본이 작은 운석 10개를 만들었다");
            Assert.AreEqual(10, x64.CountEnds(SimEndKind.ShotDown), x64.Describe());
            Assert.AreEqual(0, x64.MeteorImpacts, "64배에서도 운석이 지표에 닿지 않는다");
            Assert.AreEqual(0, x64.Ends.FindAll(e => e.Kind != SimEndKind.ShotDown).Count);
            Assert.GreaterOrEqual(x64.TotalShots, 50, "소형(체력 25)을 5발에 한 마리씩: 최소 50발");
            Assert.AreEqual(3, x64.Turrets.Count);
            for (int i = 0; i < 3; i++) Assert.Greater(x64.Turrets[i].Shots, 0, "포탑 " + i + " 도 쐈다");
            Assert.AreEqual(x1.TotalShots, x64.TotalShots);
            Assert.AreEqual(x1.TotalShots, x8.TotalShots);

            // 구동 방식: 1배는 프레임당 1 스텝, 64배는 프레임당 64 스텝 (스텝 길이는 같다), 실제 배속은 선택한 배율 그대로
            Assert.AreEqual(1, x1.StepsPerFrame);
            Assert.AreEqual(64, x64.StepsPerFrame);
            Assert.AreEqual(x1.StepSeconds, x64.StepSeconds, "하위 스텝 길이는 배율과 무관하다");
            Assert.AreEqual(x1.SubSteps, x64.SubSteps, "같은 게임 시간 = 같은 스텝 수");
            Assert.AreEqual(x1.Frames, x64.Frames * 64, "64배는 렌더 프레임 1/64 로 같은 게임 시간을 돈다");
            Assert.AreEqual(64f, x64.EffectiveMultiplier, 0.01f);
            Metric.Log("시간 배속 S1 포탑 3대 vs 작은 운석 10개: " + x64.Describe() + " / x1 · x8 · x64 의 사건 목록 · 발사 시각 · 끝 상태가 같다 (" + SimCompare.Deviation(x1, x64) + ")");
        }

        [Test]
        public void S2_MissileLauncherWithRadars_HitsTheSameMeteorsAtTheSameTimes_AtX1_X8_X64()
        {
            SimTrace[] t = RunLadder(SimScenarios.MissileDefense(), 1, 8, 64);
            SimTrace x64 = t[2];

            Assert.AreEqual(3, x64.CountEnds(SimEndKind.ShotDown), "소 · 중 · 대 운석 모두 격추: " + x64.Describe());
            Assert.AreEqual(0, x64.MeteorImpacts, "64배에서도 미사일이 표적을 건너뛰지 않아 운석이 지표에 닿지 않는다");
            Assert.AreEqual(7, x64.MissileHits, "명중은 필요한 소 1 + 중 2(120 -> 20 -> 0) + 대 4 = 7발과 정확히 같다 (표적이 먼저 죽어 놓친 미사일은 명중이 아니다): " + x64.Describe());
            int checkedHits = 0;
            for (int i = 0; i < x64.Missiles.Count; i++)
            {
                SimMissileRecord m = x64.Missiles[i];
                if (m.Outcome != MissileOutcome.Hit) continue;
                Assert.IsTrue(m.HadTarget);
                Assert.LessOrEqual(m.ClosestApproach, m.HitRadius, "미사일 " + i + ": 명중한 미사일은 판정 구 안으로 들어왔다 (건너뛰지 않았다)");
                checkedHits++;
            }
            Assert.AreEqual(7, checkedHits);
            Assert.AreEqual(t[0].Launchers[0].Launched, x64.Launchers[0].Launched);
            Metric.Log("시간 배속 S2 미사일 발사대 + 레이더 vs 운석 3개: " + x64.Describe() + " / 발사 시각 · 명중 시각 · 최근접 거리 · 명중점이 x1 · x8 · x64 에서 같다 (" + SimCompare.Deviation(t[0], x64) + ")");
        }

        [Test]
        public void S3_LaserAgainstMixedSizes_MeltsThemInTheSameOrderAtTheSameTimes_AtX1_X8_X64()
        {
            SimTrace[] t = RunLadder(SimScenarios.LaserMixed(), 1, 8, 64);
            SimTrace x1 = t[0], x64 = t[2];

            Assert.AreEqual(4, x64.CountEnds(SimEndKind.ShotDown), x64.Describe());
            Assert.AreEqual(MeteorSize.Small, x64.Ends[0].Size);
            Assert.AreEqual(MeteorSize.Small, x64.Ends[1].Size);
            Assert.AreEqual(MeteorSize.Medium, x64.Ends[2].Size);
            Assert.AreEqual(MeteorSize.Large, x64.Ends[3].Size);
            // 1/60초 틱에서 소형(체력 25)은 38틱(37.5 올림)에 죽는다 (LaserPlayTests 와 같은 기준). 대형까지 합쳐 약 14.27초
            Assert.AreEqual(38 * Dt, x64.Ends[0].Time, 2 * Dt, "첫 격추 시각");
            Assert.AreEqual(14.2667, x64.Ends[3].Time, 0.2, "마지막(대형) 격추 시각");
            Assert.That(x64.TotalLaserDamage, Is.InRange(569.0, 574.0), "누적 피해 = 체력 합 570 + 틱마다의 초과분");
            Assert.AreEqual(x1.TotalLaserDamage, x64.TotalLaserDamage);
            Assert.AreEqual(x1.DebrisCount, x64.DebrisCount, "격추한 운석마다 파편");
            Assert.AreEqual(4, x64.DebrisCount);
            Metric.Log("시간 배속 S3 레이저 vs 소 · 소 · 중 · 대: " + x64.Describe() + " / 격추 시각 " + Grid(x64.Ends[0].Time) + " · " + Grid(x64.Ends[1].Time) + " · " + Grid(x64.Ends[2].Time) + " · " + Grid(x64.Ends[3].Time) + "s 가 x1 · x8 · x64 에서 같다");
        }

        [Test]
        public void S3_EveryStepOfTheLadder_GivesTheSameTraceAsX1()
        {
            // 사다리의 모든 단계(1 2 4 8 16 32 64)가 1배와 같다
            SimTrace[] t = RunLadder(SimScenarios.LaserMixed(), 1, 2, 4, 8, 16, 32, 64);
            Assert.AreEqual(7, t.Length);
            for (int i = 0; i < t.Length; i++) Assert.AreEqual(i == 0 ? 1 : 1 << i, t[i].Multiplier);
            Metric.Log("시간 배속 사다리 전 단계(S3 레이저): x1 x2 x4 x8 x16 x32 x64 의 기록이 모두 같다 - " + t[6].Describe());
        }

        [Test]
        public void S4_WaveDrivenMeteorsOnASpinningPlanet_LandOnThePredictedPoints_ThroughTheDomeAndPastAnAsteroid_AtX1_X8_X64()
        {
            var options = new WaveFlowOptions { Dome = true, Asteroid = true, ScriptedAsteroidHit = true };
            SimTrace[] t = RunLadder(SimScenarios.WaveFlow(options), 1, 8, 64);
            SimTrace x1 = t[0], x64 = t[2];

            // 시나리오가 의미 있다: 웨이브 24개 + 소행성을 향한 1개가 모두 끝났고 종류가 섞여 있다
            Assert.AreEqual(25, x64.MeteorsSpawned, "웨이브 24 + 대본 1");
            Assert.AreEqual(x64.MeteorsSpawned, x64.Ends.Count, "생성한 운석이 모두 끝났다: " + x64.Describe());
            Assert.AreEqual(1, x64.CountEnds(SimEndKind.Asteroid), "소행성을 향한 운석은 소행성에 부딪힌다: " + x64.Describe());
            Assert.Greater(x64.CountEnds(SimEndKind.Absorbed), 0, "구역 한가운데 돔이 일부를 흡수한다: " + x64.Describe());
            Assert.Greater(x64.CountEnds(SimEndKind.Impact), 0, "돔 밖의 운석은 지표에 닿는다: " + x64.Describe());
            Assert.AreEqual(25, x64.Ends.Count);

            // 착탄 예측 오차: 64배에서도 1배와 같고 (같은 스텝 열이므로) 0.1m 아래
            Assert.Less(x64.MaxPredictionError, 0.1, "예측 충돌 지점과의 오차(m): " + x64.Describe());
            Assert.AreEqual(x1.MaxPredictionError, x64.MaxPredictionError, 1e-6, "착탄 예측 오차는 1배와 같다");
            for (int i = 0; i < x1.Ends.Count; i++)
            {
                Assert.AreEqual(x1.Ends[i].PredictionError, x64.Ends[i].PredictionError, 1e-6, "운석 " + i + " 예측 오차");
            }

            // 행성 자전과 소행성 공전은 프레임이 아니라 하위 스텝마다 한 번씩 갱신된다 (충돌 보간 · 돔 역회전 · 소행성 상대 선분이 요구)
            Assert.AreEqual(x64.SubSteps, x64.PlanetMoves, "행성은 하위 스텝마다 한 번 돈다");
            Assert.AreEqual(x64.SubSteps, x64.Asteroids[0].MovedEvents, "소행성은 하위 스텝마다 한 번 움직인다");
            Assert.AreEqual(x1.SubSteps, x64.SubSteps);
            Metric.Log("시간 배속 S4 웨이브 흐름(자전 3도/초 + 돔 + 소행성): " + x64.Describe() + " / 착탄 예측 오차 최대 x1 " + x1.MaxPredictionError.ToString("E3", CultureInfo.InvariantCulture) + "m = x64 " + x64.MaxPredictionError.ToString("E3", CultureInfo.InvariantCulture) + "m (" + SimCompare.Deviation(x1, x64) + ")");
        }

        [Test]
        public void S4w_TwoWavesAndFallingDebris_FollowTheHandWrittenLoop_AndLandAtTheSameTimes_AtX1_X8_X64()
        {
            // S4 의 웨이브는 한 번만 시작하고 격추가 거의 없어 웨이브 타이머의 누적(웨이브 사이 간격)과 파편(스냅샷 · 낙하 · 착지)이 비교에 들어오지 않았다.
            // 이 시나리오는 8.5초 간격으로 웨이브가 이어지고 (1.0 · 9.5 · 18.0초), 포탑이 소형을 한 발에 격추해 (발당 피해 25) 파편이 계속 떨어지며, 파편은 천체 중력으로 떨어져 착지한다.
            // 구동기가 파편을 스텝 끝에서 복사하거나(만든 스텝에 바로 떨어지게 된다) 웨이브 시계를 두 번 올리면 웨이브 시작 시각 · 운석 생성 시각 · 파편 착지 시각이 손으로 쓴 기준 루프와 어긋난다.
            var options = new WaveFlowOptions
            {
                Count = 5, Spread = 2f, Altitude = 240f, Seconds = 19.0, SpinDeg = 0.4f, Dome = false, Turret = true, TurretDamage = 25f,
                FirstWaveDelay = 1f, WaveInterval = 8.5f,
            };
            SimScenario scenario = SimScenarios.WaveFlow(options);
            Action<GameConfig> waveTweak = scenario.Tweak;
            scenario.Tweak = c =>
            {
                waveTweak(c);
                c.meteors[0].damageRadius = 1f;   // 소형이 땅에 닿아도 곁(15m)의 포탑을 부수지 않게 한다 - 포탑이 살아 있어야 둘째 웨이브도 격추한다 (피해 반경은 건물 파괴에만 쓰이고 낙하 · 격추 규칙과 무관하다)
            };
            SimTrace reference = SimHarness.Run(scenario, SimRunOptions.Reference());
            SimTrace x1 = SimHarness.Run(scenario, SimRunOptions.X(1));
            SimTrace x8 = SimHarness.Run(scenario, SimRunOptions.X(8));
            SimTrace x64 = SimHarness.Run(scenario, SimRunOptions.X(64));

            // 시나리오가 의미 있다: 웨이브가 둘 이상 시작했고, 둘째 웨이브의 운석이 포탑에 격추돼 그 파편이 첫 웨이브 파편이 모두 내려앉은 뒤에도 떨어진다
            Assert.GreaterOrEqual(reference.WaveStarts.Count, 2, reference.Describe());
            Assert.AreEqual(8.5, reference.WaveStarts[1] - reference.WaveStarts[0], 2 * Dt + 1e-6, "웨이브 사이 간격 8.5초 (웨이브 타이머는 float 누적이라 스텝 하나쯤 어긋난다)");
            Assert.AreEqual(1.0, reference.WaveStarts[0], 2 * Dt + 1e-6, "첫 웨이브");
            Assert.Greater(reference.SpawnTimes.Count, options.Count, "둘째 웨이브의 운석도 생성됐다");
            Assert.AreEqual(reference.MeteorsSpawned, reference.SpawnTimes.Count);
            int shotDown = reference.CountEnds(SimEndKind.ShotDown);
            Assert.GreaterOrEqual(shotDown, 3, "포탑이 소형을 한 발에 격추한다: " + reference.Describe());
            Assert.AreEqual(shotDown, reference.DebrisCount, "격추마다 파편이 하나 떨어졌다 (증발이 없는 시나리오)");
            Assert.IsTrue(reference.Ends.Exists(e => e.Kind == SimEndKind.ShotDown && e.Time > reference.WaveStarts[1]),
                "둘째 웨이브 시작(" + Grid(reference.WaveStarts[1]) + "초) 뒤에도 격추가 있다 (첫 웨이브의 마지막 운석은 약 8.4초에 끝난다)");
            Assert.Greater(reference.DebrisLanded, 0, "파편이 내려앉았다");
            Assert.Greater(reference.DebrisLandings.Count, 0, "착지 시각이 기록됐다");
            Assert.LessOrEqual(reference.DebrisLandings.Count, reference.DebrisLanded, "기록은 끝 상태보다 많을 수 없다 (마지막 스텝에 내려앉은 파편은 다음 스텝 훅이 없어 기록에 빠질 수 있다)");
            double firstWaveDone = reference.WaveStarts[0] + options.Spread + (options.Altitude - 1.2f) / 45f + 4.0;   // 첫 웨이브의 마지막 운석 착탄 + 파편 낙하 3.3초 이내
            Assert.IsTrue(reference.DebrisLandings.Exists(l => l.Time > firstWaveDone),
                "첫 웨이브의 파편은 모두 " + Grid(firstWaveDone) + "초 안에 내려앉는다 - 그 뒤의 착지는 둘째 웨이브 파편이다");

            SimCompare.AssertSame(reference, x1, SimCompareOptions.Exact, "기준 루프 대 구동기 x1");
            SimCompare.AssertSame(reference, x8, SimCompareOptions.Exact, "기준 루프 대 구동기 x8");
            SimCompare.AssertSame(reference, x64, SimCompareOptions.Exact, "기준 루프 대 구동기 x64");
            Metric.Log("시간 배속 S4w 두 웨이브 + 파편: " + reference.Describe() + " / 웨이브 시작 " + Grid(reference.WaveStarts[0]) + " · " + Grid(reference.WaveStarts[1]) + "초, 마지막 파편 착지 "
                + Grid(reference.DebrisLandings[reference.DebrisLandings.Count - 1].Time) + "초 - 기준 루프 = x1 = x8 = x64 (" + SimCompare.Deviation(reference, x64) + ")");
        }

        [Test]
        public void S5_AShieldKnockedOfflineByAMeteor_ComesBackOnlineSixHundredGameSecondsLater_AtX1_X8_X64()
        {
            SimTrace[] t = RunLadder(SimScenarios.ShieldRestart(), 1, 8, 64);
            for (int i = 0; i < t.Length; i++)
            {
                SimTrace trace = t[i];
                SimShieldRecord shield = trace.Shields[0];
                Assert.IsFalse(shield.OfflineAtStart, "구성: 처음에는 켜져 있다");
                Assert.That(shield.OfflineSince, Is.InRange(3.5, 6.0), trace.Label + ": 대형 운석(체력 400)이 가득 찬 보호막(400)을 한 방에 꺼뜨린다 (약 4.6초)");
                Assert.IsFalse(shield.OfflineAtEnd, trace.Describe());
                double offline = shield.BackOnlineTime - shield.OfflineSince;
                Assert.That(offline, Is.EqualTo(600.0).Within(Dt + 1e-4),
                    trace.Label + ": 꺼진 뒤 게임 시간 600초 + 한 스텝 이내에 다시 켜진다 (꺼진 " + Grid(shield.OfflineSince) + "초 -> 재가동 " + Grid(shield.BackOnlineTime) + "초 = " + Grid(offline) + "초)");
                Assert.AreEqual(3, trace.Ends.Count, trace.Describe());
                Assert.AreEqual(SimEndKind.Absorbed, trace.Ends[0].Kind, "대형 운석은 돔이 흡수하고 보호막이 꺼진다");
                Assert.AreEqual(MeteorSize.Large, trace.Ends[0].Size);
                Assert.AreEqual(SimEndKind.Impact, trace.Ends[1].Kind, "꺼져 있는 동안 돔 곁을 지나는 운석은 막히지 않고 지표에 닿는다");
                Assert.AreEqual(SimEndKind.Absorbed, trace.Ends[2].Kind, "재가동 뒤에는 같은 곳의 운석을 돔이 흡수한다");
                Assert.Greater(trace.Ends[2].Time, shield.BackOnlineTime);
                Assert.AreEqual(2, shield.Absorbed, "대형 + 재가동 뒤 소형");
                Assert.AreEqual(0, shield.Pierced);
                Assert.That(shield.Health, Is.InRange(375f, 400f), "재가동 때 최대 체력으로 켜지고 소형 25 를 흡수한 뒤 회복이 시작되었을 수 있다");
            }
            Assert.AreEqual(t[0].Shields[0].BackOnlineTime, t[2].Shields[0].BackOnlineTime, "x1 과 x64 의 재가동 시각이 같다");
            Metric.Log("시간 배속 S5 보호막 10분 재가동: 운석에 맞아 게임 시각 " + Grid(t[0].Shields[0].OfflineSince) + "초에 꺼지고 " + Grid(t[0].Shields[0].BackOnlineTime) + "초에 재가동 (꺼진 시간 " + Grid(t[0].Shields[0].BackOnlineTime - t[0].Shields[0].OfflineSince) + "초, x1 = x8 = x64), 꺼진 동안 지표 충돌 " + Grid(t[2].Ends[1].Time) + "초 / 재가동 뒤 흡수 " + Grid(t[2].Ends[2].Time) + "초 (" + t[2].SubSteps + "스텝)");
        }

        [Test]
        public void S6_ANukeSilo_FinishesItsReloadOneHundredEightyGameSecondsAfterLaunch_AtX1_X8_X64()
        {
            SimTrace[] t = RunLadder(SimScenarios.NukeReload(), 1, 8, 64);
            for (int i = 0; i < t.Length; i++)
            {
                SimTrace trace = t[i];
                SimSiloRecord silo = trace.Silos[0];
                Assert.AreEqual(2, silo.Launches, trace.Label + ": 첫 구름 + 재장전 뒤 두 번째 구름에 두 번 발사: " + trace.Describe());
                Assert.AreEqual(6, trace.CountEnds(SimEndKind.ShotDown), "탄두 둘이 작은 운석 6개를 증발시킨다: " + trace.Describe());
                Assert.AreEqual(0, trace.MeteorImpacts);
                double launch = silo.LaunchTimes[0];
                Assert.That(launch, Is.EqualTo(3.0).Within(0.25), "경보 3초 뒤 발사");

                // 상태 전이: 대기 -> 경보 -> 발사 -> 재장전 -> 대기 (재장전이 끝난 시각 = 첫 재장전 뒤의 첫 대기)
                int reloading = silo.States.FindIndex(s => s.State == NukeState.Reloading);
                Assert.GreaterOrEqual(reloading, 0, "재장전 상태를 거쳤다");
                int idle = silo.States.FindIndex(reloading, s => s.State == NukeState.Idle);
                Assert.Greater(idle, reloading, "재장전이 끝나 대기로 돌아왔다");
                double ready = silo.States[idle].Time;
                Assert.That(ready - launch, Is.GreaterThanOrEqualTo(180.0 - 1e-6).And.LessThanOrEqualTo(180.0 + Dt + 1e-6),
                    trace.Label + ": 발사 " + Grid(launch) + "초 -> 재장전 완료 " + Grid(ready) + "초 (게임 시간 180초 + 한 스텝 이내)");
                Assert.Greater(silo.LaunchTimes[1], ready, "두 번째 발사는 재장전이 끝난 뒤");
            }
            SimSiloRecord first = t[0].Silos[0];
            SimSiloRecord last = t[2].Silos[0];
            Assert.AreEqual(first.States.Count, last.States.Count);
            Metric.Log("시간 배속 S6 핵 사일로 재장전: 첫 발사 " + Grid(first.LaunchTimes[0]) + "초, 재장전 완료 " + Grid(first.States[first.States.FindIndex(s => s.State == NukeState.Reloading) + 1].Time) + "초 근처 (발사 후 180초 + 한 스텝 이내), 두 번째 발사 " + Grid(first.LaunchTimes[1]) + "초, x1 = x8 = x64 (" + t[2].SubSteps + "스텝)");
        }

        [Test]
        public void S7_AnAsteroidOrbit_HasTheSamePeriodAndPositions_AtX1_X8_X64()
        {
            SimTrace[] t = RunLadder(SimScenarios.AsteroidOrbit(), 1, 8, 64);
            for (int i = 0; i < t.Length; i++)
            {
                SimTrace trace = t[i];
                SimAsteroidRecord asteroid = trace.Asteroids[0];
                Assert.That(asteroid.Period, Is.EqualTo(100.0).Within(0.05), trace.Label + ": 첫 바퀴 주기 실측");
                Assert.That(asteroid.SecondLapPeriod, Is.EqualTo(100.0).Within(0.05), trace.Label + ": 둘째 바퀴 주기 실측");
                Assert.AreEqual(trace.SubSteps, asteroid.MovedEvents, trace.Label + ": 소행성은 프레임이 아니라 하위 스텝마다 UpdateOrbit 한다");
                Assert.Less(asteroid.ExactError, 0.003, trace.Label + ": 끝 transform 위치 = PlayTime 의 해석 위치 (float 한 칸 이내)");
            }
            Assert.AreEqual(t[0].Asteroids[0].Period, t[2].Asteroids[0].Period, 1e-9);
            Metric.Log("시간 배속 S7 소행성 공전(주기 100초, 2바퀴): 실측 주기 x1 " + Grid(t[0].Asteroids[0].Period) + " / x8 " + Grid(t[1].Asteroids[0].Period) + " / x64 " + Grid(t[2].Asteroids[0].Period) + "초, 둘째 바퀴 " + Grid(t[2].Asteroids[0].SecondLapPeriod) + "초, 끝 위치의 해석 위치 오차 " + t[2].Asteroids[0].ExactError.ToString("E2", CultureInfo.InvariantCulture) + "m, 움직임 알림 " + t[2].Asteroids[0].MovedEvents + "회 = 하위 스텝 수");
        }

        // ── (3) 프레임 길이 · 배율이 달라도 스텝은 잘게 나뉜다 ─────

        [Test]
        public void OddMultipliers_AndALongFrame_StillGiveTheSameOutcome_ThatIsTheWholePointOfSubStepping()
        {
            SimScenario laser = SimScenarios.LaserMixed();
            // 사다리에 없는 배율 3 · 5 와, 0.2초짜리 긴 프레임(= 1/60초 스텝 12개)을 8배로 / 1배로, 1/45초 프레임(= 1/90초 스텝 2개) x4: 스텝 길이는 바뀌어도 결과는 같다
            const double align = 3.2;
            SimRunOptions baseline = SimRunOptions.X(1);
            baseline.AlignSeconds = align;
            SimTrace x1 = SimHarness.Run(laser, baseline);

            int[] ladder = { 1, 3, 5, 64 };
            foreach (int m in new[] { 3, 5 })
            {
                SimRunOptions odd = SimRunOptions.X(m);
                odd.AlignSeconds = 16.0;   // 960 스텝 = 1 · 3 · 5 · 64 의 최소공배수
                odd.Ladder = ladder;
                SimRunOptions oddBase = SimRunOptions.X(1);
                oddBase.AlignSeconds = 16.0;
                oddBase.Ladder = ladder;
                SimCompare.AssertSame(SimHarness.Run(laser, oddBase), SimHarness.Run(laser, odd), SimCompareOptions.Exact, "배율 " + m + " (1/60초 프레임)");
            }

            SimRunOptions longFrame = SimRunOptions.X(8);
            longFrame.RealDt = 0.2f;
            longFrame.AlignSeconds = align;
            SimTrace hitch = SimHarness.Run(laser, longFrame);
            Assert.AreEqual(96, hitch.StepsPerFrame, "0.2초 프레임 x8 = 12조각 x 8 = 96스텝");
            Assert.LessOrEqual(hitch.StepSeconds, Dt + 1e-6f, "긴 프레임도 스텝 하나는 최대 스텝 길이(1/60초) 이하");
            Assert.AreEqual(8f, hitch.EffectiveMultiplier, 0.01f);
            SimCompare.AssertSame(x1, hitch, SimCompareOptions.Loose(Dt), "0.2초 프레임 x8 대 1/60초 프레임 x1");

            SimRunOptions longFrameX1 = SimRunOptions.X(1);
            longFrameX1.RealDt = 0.2f;
            longFrameX1.AlignSeconds = align;
            SimTrace hitchX1 = SimHarness.Run(laser, longFrameX1);
            Assert.AreEqual(12, hitchX1.StepsPerFrame);
            SimCompare.AssertSame(x1, hitchX1, SimCompareOptions.Loose(Dt), "0.2초 프레임 x1 대 1/60초 프레임 x1");

            SimRunOptions fine = SimRunOptions.X(4);
            fine.RealDt = 1f / 45f;
            fine.AlignSeconds = align;
            SimTrace shorter = SimHarness.Run(laser, fine);
            Assert.AreEqual(8, shorter.StepsPerFrame, "1/45초 프레임 x4 = 2조각 x 4 = 8스텝");
            Assert.AreEqual(1f / 90f, shorter.StepSeconds, 1e-6f);
            SimCompare.AssertSame(x1, shorter, SimCompareOptions.Loose(3 * Dt), "스텝 1/90초 x4 대 스텝 1/60초 x1: 체력을 틱 수로 올림하는 사건 넷이 이어져 시각이 몇 틱 어긋날 수 있다");
            Assert.AreEqual(x1.Ends[0].Time, shorter.Ends[0].Time, Dt, "첫 격추(소형 38틱 = 57틱 x 2/3)는 스텝 하나 이내로 같은 시각");
            Metric.Log("시간 배속: 배율 3 · 5, 긴 프레임 0.2초(스텝 " + hitch.StepSeconds.ToString("F5", CultureInfo.InvariantCulture) + "초 x " + hitch.StepsPerFrame + "), 프레임 1/45초 x4(스텝 1/90초)도 1배와 같은 격추 순서 · 시각 · 피해 합 - " + shorter.Describe());
        }

        [Test]
        public void TheDriver_FollowsAHandWrittenLoopOfTheContractPipeline_InAMixedDefenseScenario()
        {
            // 계약의 Step(h) 순서를 이 시험이 손으로 다시 적은 기준 루프(SimSession.ReferenceStep)와 구동기(x1 · x64)가 같은 결과를 내야 한다.
            // 웨이브 + 자전 + 돔 + 포탑 + 소행성(대본으로 맞는 운석 1개)이 한꺼번에 얽힌 시나리오라 순서가 어긋나면 사건 시각 · 발사 시각이 달라진다.
            var options = new WaveFlowOptions { Count = 16, Spread = 6f, Altitude = 400f, Seconds = 20.0, SpinDeg = 0.8f, Dome = true, Turret = true, ScriptedAsteroidHit = true };
            SimScenario mixed = SimScenarios.WaveFlow(options);
            SimTrace reference = SimHarness.Run(mixed, SimRunOptions.Reference());
            SimTrace x1 = SimHarness.Run(mixed, SimRunOptions.X(1));
            SimTrace x64 = SimHarness.Run(mixed, SimRunOptions.X(64));

            Assert.AreEqual(17, reference.MeteorsSpawned);
            Assert.AreEqual(reference.MeteorsSpawned, reference.Ends.Count, "모두 끝났다: " + reference.Describe());
            Assert.AreEqual(1, reference.CountEnds(SimEndKind.Asteroid), reference.Describe());
            SimCompare.AssertSame(reference, x1, SimCompareOptions.Exact, "기준 루프 대 구동기 x1");
            SimCompare.AssertSame(reference, x64, SimCompareOptions.Exact, "기준 루프 대 구동기 x64");
            Metric.Log("시간 배속: 손으로 쓴 기준 루프 = 구동기 x1 = x64 (웨이브 + 자전 + 돔 + 포탑 + 소행성) - " + reference.Describe() + " / 포탑 발사 " + reference.TotalShots);
        }

        // ── (2) 음성 대조군: 거친 스텝 하나로 돌리면 열화가 나온다 ──

        [Test]
        public void NegativeControl_OneCoarseStep_CutsTheTurretFireToAboutOneTwelfth()
        {
            SimScenario dummy = SimScenarios.TurretDummy();
            SimTrace fine = SimHarness.Run(dummy, SimRunOptions.X(64));
            SimTrace coarse = SimHarness.Run(dummy, SimRunOptions.Coarse());

            Assert.AreEqual(1, coarse.StepsPerFrame, "거친 실행은 프레임당 스텝이 하나");
            Assert.AreEqual(64f / 60f, coarse.StepSeconds, 1e-5f, "스텝 하나 = 64배 프레임 하나의 게임 시간");
            Assert.AreEqual(fine.PlayTime, coarse.PlayTime, 1e-4, "같은 게임 시간을 돌았다");
            Assert.AreEqual(fine.PlayTime / (64.0 / 60.0), coarse.SubSteps, 0.01, "거친 스텝 수 = 게임 시간 / 1.0667초");

            // 포탑은 한 틱에 최대 한 발: 이상적으로는 초당 12발 x 3대 x 10.67초 = 약 384발 대 틱당 한 발 x 3대 x 10틱 = 30발.
            // 잘게 나눈 쪽의 실제 발수는 포탑이 표적 쪽으로 돌아 조준이 맞을 때까지 걸리는 시간과 포탑마다 표적이 사거리 안에 머무는 시간만큼 이상값보다 적다 (처음 실행에서 253발 = 이상값의 66%).
            // 정확한 값은 장면의 기하에 달려 있으니 여기서는 '이상값의 절반 이상이고 이상값을 넘지 않는다'만 단정하고, 구동기가 실제로 잡아내는 열화는 바로 아래 비율 단정이 지킨다.
            Assert.That(fine.TotalShots, Is.InRange(192, 400), "잘게 나눈 64배: 포탑 3대가 초당 12발씩 쏘되 조준이 맞는 데 걸리는 시간만큼 모자란다: " + fine.Describe());
            Assert.LessOrEqual(coarse.TotalShots, 3 * (int)coarse.SubSteps, "거친 스텝에서는 틱당 한 발");
            double ratio = coarse.TotalShots / (double)fine.TotalShots;
            Assert.That(ratio, Is.InRange(1.0 / 20.0, 1.0 / 8.0), "발사 수가 1/12.8 근처로 준다: 거친 " + coarse.TotalShots + "발 / 잘게 " + fine.TotalShots + "발 = " + ratio.ToString("F4", CultureInfo.InvariantCulture));
            Metric.Log("시간 배속 음성 대조군(포탑): 거친 스텝 하나(1.0667초)는 " + coarse.TotalShots + "발, 잘게 나눈 x64 는 " + fine.TotalShots + "발 (비율 " + ratio.ToString("F4", CultureInfo.InvariantCulture) + ", 1/12.8 = " + (1.0 / 12.8).ToString("F4", CultureInfo.InvariantCulture) + ") - 하네스가 열화를 잡아낸다");
        }

        [Test]
        public void NegativeControl_OneCoarseStep_DelaysTheLaserKills_AndWastesDamage()
        {
            SimScenario mixed = SimScenarios.LaserMixed();
            SimTrace fine = SimHarness.Run(mixed, SimRunOptions.X(64));
            SimTrace coarse = SimHarness.Run(mixed, SimRunOptions.Coarse());

            Assert.AreEqual(4, fine.CountEnds(SimEndKind.ShotDown));
            Assert.AreEqual(4, coarse.CountEnds(SimEndKind.ShotDown), "느리지만 결국 다 죽는다: " + coarse.Describe());
            Assert.AreEqual(64f / 60f, coarse.Ends[0].Time, 1e-4, "소형이 첫 틱(1.0667초)에야 죽는다 (잘게 나누면 38틱 = 0.6333초)");
            Assert.Greater(coarse.Ends[0].Time, fine.Ends[0].Time * 1.5, "레이저 격추가 늦다");
            Assert.Greater(coarse.Ends[3].Time, fine.Ends[3].Time + 0.5, "마지막 격추도 늦다");
            // 틱마다 42.7 피해를 한꺼번에 주니 죽는 틱의 초과분이 낭비된다: 잘게는 약 571, 거친 것은 15틱 x 42.67 = 640
            Assert.Greater(coarse.TotalLaserDamage, fine.TotalLaserDamage + 40.0, "초과 피해(낭비)가 늘었다");
            Metric.Log("시간 배속 음성 대조군(레이저): 첫 격추 거친 " + Grid(coarse.Ends[0].Time) + "초 / 잘게 " + Grid(fine.Ends[0].Time) + "초, 마지막 격추 " + Grid(coarse.Ends[3].Time) + "초 / " + Grid(fine.Ends[3].Time) + "초, 누적 피해 " + coarse.TotalLaserDamage.ToString("F1", CultureInfo.InvariantCulture) + " / " + fine.TotalLaserDamage.ToString("F1", CultureInfo.InvariantCulture));
        }

        [Test]
        public void NegativeControl_OneCoarseStep_QuantisesTheWaveStartAndTheMeteorSpawns()
        {
            var options = new WaveFlowOptions { Count = 6, Spread = 3f, Altitude = 300f, Seconds = 14.0, Dome = false };
            SimScenario waves = SimScenarios.WaveFlow(options);
            SimTrace fine = SimHarness.Run(waves, SimRunOptions.X(64));
            SimTrace coarse = SimHarness.Run(waves, SimRunOptions.Coarse());

            Assert.AreEqual(6, fine.SpawnTimes.Count, fine.Describe());
            Assert.AreEqual(6, coarse.SpawnTimes.Count, coarse.Describe());
            Assert.Greater(coarse.FirstWaveTime - fine.FirstWaveTime, 0.03, "웨이브 시작이 거친 스텝 격자로 늦어진다 (잘게 " + Grid(fine.FirstWaveTime) + "초 / 거친 " + Grid(coarse.FirstWaveTime) + "초)");

            const double grid = 64.0 / 60.0;
            for (int i = 0; i < coarse.SpawnTimes.Count; i++)
            {
                double units = coarse.SpawnTimes[i] / grid;
                Assert.Less(Math.Abs(units - Math.Round(units)), 1e-4, "거친 실행의 생성 시각은 1.0667초의 배수뿐이다: " + Grid(coarse.SpawnTimes[i]));
            }
            int offGrid = 0;
            for (int i = 0; i < fine.SpawnTimes.Count; i++)
            {
                double units = fine.SpawnTimes[i] / grid;
                if (Math.Abs(units - Math.Round(units)) > 1e-3) offGrid++;
            }
            Assert.GreaterOrEqual(offGrid, 3, "잘게 나눈 실행의 생성 시각은 1/60초 격자라 1.0667초 격자에 맞지 않는 것이 대부분이다");
            Assert.Greater(coarse.FirstEndTime, fine.FirstEndTime + 0.5, "첫 운석이 지표에 닿는 시각도 늦다 (생성이 늦고 낙하가 스텝 단위로 올림된다)");
            Metric.Log("시간 배속 음성 대조군(웨이브): 첫 웨이브 시작 거친 " + Grid(coarse.FirstWaveTime) + "초 / 잘게 " + Grid(fine.FirstWaveTime) + "초, 첫 착탄 " + Grid(coarse.FirstEndTime) + "초 / " + Grid(fine.FirstEndTime) + "초, 생성 시각 격자 밖 " + offGrid + "/6 (잘게)");
        }

        [Test]
        public void TheCosmeticFxAreMutedInTheSubSteps_ButNeverTheGameRules()
        {
            // 64배에서 포탑 하나가 프레임당 수십 발의 예광 · 섬광을 만들어 풀이 끝없이 커지는 것을 막는다: 마지막 하위 스텝만 연출을 만든다. 발사 수 · 피해 같은 규칙은 그대로.
            SimScenario dummy = SimScenarios.TurretDummy();
            SimTrace x1 = SimHarness.Run(dummy, SimRunOptions.X(1));
            SimTrace x64 = SimHarness.Run(dummy, SimRunOptions.X(64));

            Assert.AreEqual(x1.TotalShots, x64.TotalShots, "규칙(발사 수)은 연출 억제와 무관하다");
            Assert.Greater(x1.MuzzleFlashes, 0, "1배에서는 발사마다 섬광이 있다");
            Assert.AreEqual(x1.TotalShots, x1.MuzzleFlashes, "1배: 프레임당 스텝이 하나라 항상 마지막 스텝 = 발사마다 섬광");
            Assert.LessOrEqual(x64.MuzzleFlashes, 3 * x64.Frames, "64배: 프레임마다 마지막 스텝의 발사(포탑 3대, 틱당 최대 한 발)만 섬광을 만든다");
            Assert.Less(x64.MuzzleFlashes * 4, x64.TotalShots, "발사 " + x64.TotalShots + "회에 섬광 " + x64.MuzzleFlashes + "개");

            // 아래쪽 경계 (5차 1단계 검토 보강): 위의 상한만으로는 연출을 전부 꺼 버려도 (섬광 0개) 통과한다. 섬광은 '프레임의 마지막 하위 스텝에서 쏜 발'마다 정확히 하나씩 있어야 한다 -
            // 발사 시각(기록)이 프레임 길이의 정수배인 발이 그것이다. 억제가 마지막 스텝까지 삼키면 모자라고, 억제가 없으면 넘친다.
            Assert.AreEqual(ShotsOnLastSubStep(x1), x1.MuzzleFlashes, "1배: 프레임마다 스텝이 하나뿐이라 모든 발사가 마지막 스텝이다");
            Assert.AreEqual(ShotsOnLastSubStep(x64), x64.MuzzleFlashes,
                "64배: 섬광 = 프레임 마지막 스텝의 발사 수 (섬광 " + x64.MuzzleFlashes + "개, 마지막 스텝의 발사 " + ShotsOnLastSubStep(x64) + "회, 전체 발사 " + x64.TotalShots + "회)");
            Metric.Log("시간 배속 연출 억제: 발사 " + x64.TotalShots + "회에 섬광 x1 " + x1.MuzzleFlashes + "개 / x64 " + x64.MuzzleFlashes + "개 (프레임 " + x64.Frames + "개 x 포탑 3대 이하, 마지막 스텝의 발사 " + ShotsOnLastSubStep(x64) + "회)");
        }

        /// <summary>프레임의 마지막 하위 스텝에서 쏜 발 수: 그 발의 기록 시각(스텝이 끝난 게임 시각)이 프레임 길이(스텝 수 x 스텝 길이)의 정수배다. 스텝은 모두 같은 길이라 게임 시각은 스텝 수의 정확한 배수다</summary>
        static int ShotsOnLastSubStep(SimTrace trace)
        {
            double frameSeconds = trace.StepsPerFrame * (double)trace.StepSeconds;
            int count = 0;
            for (int i = 0; i < trace.Turrets.Count; i++)
            {
                List<double> times = trace.Turrets[i].ShotTimes;
                for (int k = 0; k < times.Count; k++)
                {
                    double frames = times[k] / frameSeconds;
                    if (Math.Abs(frames - Math.Round(frames)) < 1e-6) count++;
                }
            }
            return count;
        }

        [Test]
        public void WhenTheTurretsFireEveryStep_EveryRenderedFrameKeepsOneFlashPerTurret_FromItsLastSubStep()
        {
            // 포탑이 스텝마다 쏘면 (S1e) 하위 스텝이 여럿인 프레임은 마지막 스텝에도 반드시 발사가 있다: 섬광은 프레임마다 쏘는 포탑 수만큼 정확히 있어야 한다. 전부 억제되면 0개,
            // 억제가 없으면 발사 수(수백 개)가 된다. 조준이 맞는 데 걸리는 처음 몇 프레임(최대 1초)만 빠질 수 있다.
            var report = new System.Text.StringBuilder();
            foreach (int multiplier in new[] { 8, 64 })
            {
                SimTrace t = SimHarness.Run(SimScenarios.TurretEveryTick(), multiplier);
                Assert.AreEqual(3, t.Turrets.Count);
                Assert.AreEqual(multiplier, t.StepsPerFrame, "구성: 프레임당 스텝 수");
                int firing = t.Turrets.FindAll(r => r.Shots > 0).Count;   // 보통 3대 모두 쏜다. 한 대가 조준이 어긋나 못 쏴도 나머지로 아래 경계를 센다
                Assert.GreaterOrEqual(firing, 2, "구성: 포탑 대부분이 쏜다: " + t.Describe());
                Assert.GreaterOrEqual(t.TotalShots, firing * (t.SubSteps - 60), "스텝마다 쏜다 (조준 시간 1초 = 60스텝만 빠진다): " + t.Describe());
                int lostFrames = (int)Math.Ceiling(60.0 / t.StepsPerFrame);
                Assert.GreaterOrEqual(t.MuzzleFlashes, firing * (t.Frames - lostFrames), "x" + multiplier + ": 프레임마다 마지막 스텝의 섬광이 있다 (프레임 " + t.Frames + "개, 섬광 " + t.MuzzleFlashes + "개, 발사 " + t.TotalShots + "회, 쏜 포탑 " + firing + "대)");
                Assert.LessOrEqual(t.MuzzleFlashes, firing * t.Frames, "x" + multiplier + ": 프레임마다 마지막 스텝의 섬광만 있다 (억제가 풀리면 발사 수만큼 쌓인다)");
                Assert.AreEqual(ShotsOnLastSubStep(t), t.MuzzleFlashes, "x" + multiplier + ": 섬광 = 마지막 스텝의 발사 수");
                Assert.Less(t.MuzzleFlashes * 3, t.TotalShots, "x" + multiplier + ": 규칙(발사 수)은 연출 억제와 무관하게 스텝마다 쏜 만큼이다");
                report.Append("x").Append(multiplier).Append(": 프레임 ").Append(t.Frames).Append("개 / 섬광 ").Append(t.MuzzleFlashes).Append("개 / 발사 ").Append(t.TotalShots).Append("회 (포탑 ").Append(firing).Append("대); ");
            }
            Metric.Log("시간 배속 연출 억제(스텝마다 쏘는 포탑): " + report);
        }

        [Test]
        public void AKillOnTheLastSubStepOfAFrame_KeepsItsBurst_ButKillsOnTheEarlierSubStepsAreMuted()
        {
            // 격추 폭발도 같은 규칙이다. 운석 넷을 하위 스텝 번호로 못박은 때에 죽인다 (등록한 Defense 단계 훅이 스텝을 세어 TakeDamage 를 부른다):
            // 프레임 1 은 스텝 1 (마지막 아님 - 억제) 과 64 (마지막 - 폭발), 프레임 2 는 스텝 127 (억제) 과 128 (폭발). 규칙(격추 통계 · 파편)은 넷 모두 적용된다.
            world = TestWorld.Create();
            world.Planet.RotationSpeedDeg = 0f;
            world.UseMultiplier(64);
            SimulationLoop sim = world.Gm.Sim;
            Assert.IsNotNull(FxRunner.Instance, "구성: 연출 입구");
            var meteors = new Meteor[4];
            for (int i = 0; i < meteors.Length; i++)
            {
                meteors[i] = world.SpawnMeteor(MeteorSize.Small, world.Planet.Center + TestWorld.Dir(i * 40f, 50f) * (world.Planet.Radius + 1500f));
                Assert.IsNotNull(meteors[i], "구성: 소형 운석 프리팹");
            }
            var killAtStep = new Dictionary<int, int> { { 1, 0 }, { 64, 1 }, { 127, 2 }, { 128, 3 } };
            int steps = 0;
            sim.Register(new SimProbe(() =>
            {
                steps++;
                if (killAtStep.TryGetValue(steps, out int index)) meteors[index].TakeDamage(1e6f);
            }), SimPhase.Defense);
            int bursts0 = FxRunner.Instance.MeteorBurstsEmitted;

            sim.RunFrame(Dt);
            Assert.AreEqual(64, steps, "구성: 프레임 하나 = 64스텝");
            Assert.AreEqual(2, world.Gm.Stats.MeteorsShotDown, "프레임 1: 규칙은 연출과 무관 - 스텝 1 과 64 의 운석이 모두 격추");
            Assert.AreEqual(bursts0 + 1, FxRunner.Instance.MeteorBurstsEmitted, "프레임 1: 스텝 1 (마지막이 아님)의 폭발은 만들지 않고 스텝 64 (마지막)의 폭발은 만든다");
            sim.RunFrame(Dt);
            Assert.AreEqual(128, steps);
            Assert.AreEqual(4, world.Gm.Stats.MeteorsShotDown, "프레임 2: 스텝 127 과 128 의 운석도 격추");
            Assert.AreEqual(bursts0 + 2, FxRunner.Instance.MeteorBurstsEmitted, "프레임 2: 스텝 127 의 폭발은 억제, 128 (마지막)은 만든다 - 억제는 프레임마다 다시 시작한다");
            Assert.AreEqual(4, Debris.All.Count, "파편은 연출이 아니라 규칙이라 넷 모두 떨어진다");
        }

        // ── (3) 구동기 자체 ──────────────────────────────────────

        [Test]
        public void RunFrame_AndStep_WithoutTime_DoNothing()
        {
            world = TestWorld.Create();
            world.UseMultiplier(8);
            SimulationLoop sim = world.Gm.Sim;
            double before = world.Gm.PlayTime;

            sim.RunFrame(0f);
            sim.RunFrame(-0.5f);
            sim.RunFrame(float.NaN);
            sim.Step(0f);
            sim.Step(-1f);
            sim.Step(float.NaN);

            Assert.AreEqual(before, world.Gm.PlayTime, "시간이 흐르지 않은 프레임 · 스텝은 아무것도 하지 않는다 (Time.timeScale 0 의 일시정지도 같다)");
            Assert.AreEqual(0, sim.LastStepCount);
        }

        [Test]
        public void StepWorld_AdvancesPlayTimeAndThePlanetByTheStepLength()
        {
            world = TestWorld.Create();
            Planet planet = world.Planet;
            double time = world.Gm.PlayTime;
            double spin = planet.SpinDegrees;

            world.StepWorld(0.25f);

            Assert.AreEqual(time + 0.25, world.Gm.PlayTime, 1e-9);
            Assert.AreEqual(spin + planet.RotationSpeedDeg * 0.25, planet.SpinDegrees, 1e-5);
        }

        [Test]
        public void AtX1_WithoutForce_TheDriverLeavesTheFrameToTheLegacyUpdates()
        {
            world = TestWorld.Create();
            GameInput.Source = new FakeInput();
            SimulationLoop sim = world.Gm.Sim;
            world.UseMultiplier(1, forceDriver: false);
            double before = world.Gm.PlayTime;

            sim.BeginFrame();
            Assert.IsFalse(sim.DrivesThisFrame, "배율 1 · 강제 아님: 구동하지 않는다");
            sim.RunFrame(Dt);
            Assert.AreEqual(before, world.Gm.PlayTime, "구동하지 않는 배율에서 RunFrame 은 아무것도 하지 않는다 (기존 Update 들이 그 프레임을 돈다)");
            Assert.AreEqual(1f, sim.EffectiveMultiplier);

            sim.ForceDriver = true;
            sim.BeginFrame();
            Assert.IsTrue(sim.DrivesThisFrame, "강제하면 배율 1 이어도 구동한다 (시험이 구동기 경로를 1배와 견줄 때 쓴다)");
            sim.RunFrame(Dt);
            Assert.AreEqual(before + Dt, world.Gm.PlayTime, 1e-7);
            Assert.AreEqual(1, sim.LastStepCount);
            Assert.AreEqual(Dt, sim.LastStepSeconds, 1e-9f);
        }

        [Test]
        public void AHitchFrame_IsSplitIntoSmallSteps_SoNothingIsSkipped()
        {
            world = TestWorld.Create();
            world.UseMultiplier(8);
            SimulationLoop sim = world.Gm.Sim;
            double before = world.Gm.PlayTime;

            sim.RunFrame(0.2f);   // 히치: 0.2초 프레임

            Assert.AreEqual(96, sim.LastStepCount, "0.2초 = 1/60초 조각 12개, x8 = 96스텝");
            Assert.LessOrEqual(sim.LastStepSeconds, Dt + 1e-6f, "스텝 하나는 최대 스텝 길이 이하");
            Assert.AreEqual(before + 8 * 0.2, world.Gm.PlayTime, 1e-4, "게임 시간은 8 x 프레임 길이만큼 흐른다");
            Assert.AreEqual(8f, sim.EffectiveMultiplier, 0.01f);
        }

        [Test]
        public void TheStepCap_DropsTheRest_AndLowersTheEffectiveMultiplier_WithoutABacklog()
        {
            world = TestWorld.Create(c => c.devTools.maxStepsPerFrame = 32);
            world.UseMultiplier(64);
            SimulationLoop sim = world.Gm.Sim;
            double before = world.Gm.PlayTime;

            sim.RunFrame(Dt);
            Assert.AreEqual(32, sim.LastStepCount, "한 프레임 스텝 상한 32");
            Assert.AreEqual(before + 32 * (double)Dt, world.Gm.PlayTime, 1e-5, "상한까지만 돌고 나머지는 버린다");
            Assert.AreEqual(32f, sim.EffectiveMultiplier, 0.01f, "실제 배속이 선택한 64 보다 낮아진다 (HUD 가 실제 배속을 알린다)");

            sim.RunFrame(Dt);
            Assert.AreEqual(before + 64 * (double)Dt, world.Gm.PlayTime, 1e-5, "밀린 시간을 다음 프레임에 얹지 않는다 (따라잡기 악순환 없음)");
            Assert.AreEqual(32, sim.LastStepCount);
        }

        /// <summary>한 렌더 프레임에서 실패가 반복될 때 남는 로그: 처음 3개는 예외, 4번째에 경고 한 줄 (<c>SimulationLoop.MaxFailureLogsPerFrame</c> = 3, 그 뒤는 남기지 않는다)</summary>
        const int FailureLogsPerFrame = 3;

        static void ExpectFailureLogsOfOneFrame()
        {
            for (int i = 0; i < FailureLogsPerFrame; i++) LogAssert.Expect(LogType.Exception, new Regex("시험용 하위 스텝 실패"));
            LogAssert.Expect(LogType.Warning, new Regex("예외가 이 프레임에 더 있었다"));
        }

        [Test]
        public void AFailingSystem_IsLogged_ButNeverStopsTheOtherSystems_AndTheLogsAreCappedPerRenderedFrame()
        {
            // 기존 Unity Update 는 컴포넌트마다 예외가 갈라져 한 시스템의 실패가 다른 시스템의 갱신을 막지 않았다. 중앙 구동기도 같은 격리를 지킨다: 매 스텝 예외를 던지는 시스템이 있어도
            // (a) 게임 시간 · 행성 · 같은 단계의 다음 시스템 · 이후 단계 · 스텝 맨 끝의 파편 낙하까지 모든 스텝이 끝까지 돈다, (b) 예외는 삼키지 않고 로그로 남긴다 (시험에서는 LogAssert 가 기대해야만 통과한다).
            // 로그는 프레임당 3개까지만: 64배에서 같은 예외가 스텝마다 나면 프레임당 백여 줄이 쌓이기 때문이다. 직접 부른 Step 은 호출마다 새 프레임으로 센다.
            world = TestWorld.Create();
            world.Planet.RotationSpeedDeg = 6f;
            world.UseMultiplier(8);
            SimulationLoop sim = world.Gm.Sim;
            Debris piece = Debris.Spawn(world.Planet.Center + Vector3.up * (world.Planet.Radius + 50f), 5);   // 스텝 맨 끝에서 낙하하는 시스템
            Assert.IsNotNull(piece, "구성: 파편 프리팹");
            float height0 = (piece.transform.position - world.Planet.Center).magnitude;

            int thrown = 0, laterInSamePhase = 0, defense = 0, projectile = 0;
            sim.Register(new SimProbe(() =>
            {
                thrown++;
                throw new InvalidOperationException("시험용 하위 스텝 실패 #" + thrown);
            }), SimPhase.World);
            sim.Register(new SimProbe(() => laterInSamePhase++), SimPhase.World);   // 같은 단계에서 실패하는 시스템 '뒤에' 등록
            sim.Register(new SimProbe(() => defense++), SimPhase.Defense);
            sim.Register(new SimProbe(() => projectile++), SimPhase.Projectile);

            // 렌더 프레임 하나 = 8스텝: 예외 3개 + 경고 1개만 남고, 8스텝은 모두 끝까지 돈다
            double time0 = world.Gm.PlayTime;
            double spin0 = world.Planet.SpinDegrees;
            ExpectFailureLogsOfOneFrame();
            sim.RunFrame(Dt);
            Assert.AreEqual(8, sim.LastStepCount);
            Assert.AreEqual(8, thrown, "실패하는 시스템도 스텝마다 불렸다 (한 번 실패했다고 빠지지 않는다)");
            Assert.AreEqual(8, laterInSamePhase, "같은 단계에서 실패한 시스템 뒤의 시스템도 매 스텝 돌았다");
            Assert.AreEqual(8, defense, "이후 단계(Defense)도 매 스텝 돌았다");
            Assert.AreEqual(8, projectile, "이후 단계(Projectile)도 매 스텝 돌았다");
            Assert.AreEqual(time0 + 8 * (double)Dt, world.Gm.PlayTime, 1e-6, "게임 시간은 8스텝 흘렀다");
            Assert.AreEqual(spin0 + 6.0 * 8 * Dt, world.Planet.SpinDegrees, 1e-4, "행성 자전도 8스텝");
            Assert.Less((piece.transform.position - world.Planet.Center).magnitude, height0 - 0.1f, "스텝 맨 끝의 파편 낙하까지 돌았다 (8스텝 약 0.22m)");

            // 다음 렌더 프레임: 로그 상한이 프레임마다 다시 시작한다 (또 예외 3개 + 경고 1개)
            ExpectFailureLogsOfOneFrame();
            sim.RunFrame(Dt);
            Assert.AreEqual(16, thrown);
            Assert.AreEqual(16, laterInSamePhase);
            Assert.AreEqual(16, projectile);

            // 직접 부른 Step 은 호출마다 새 프레임: 각각 예외 하나가 남는다 (상한 3 아래라 경고는 없다)
            LogAssert.Expect(LogType.Exception, new Regex("시험용 하위 스텝 실패"));
            sim.Step(Dt);
            LogAssert.Expect(LogType.Exception, new Regex("시험용 하위 스텝 실패"));
            sim.Step(Dt);
            Assert.AreEqual(18, thrown);
            Assert.AreEqual(18, laterInSamePhase);
            Assert.AreEqual(18, defense);
            Assert.AreEqual(time0 + 18 * (double)Dt, world.Gm.PlayTime, 1e-6);
        }

        [Test]
        public void RegisteredSystems_RunAtTheirPhaseInsideEveryStep_AndAMissileLaunchedInAStepFliesFromTheNextStep()
        {
            world = TestWorld.Create();
            world.Planet.RotationSpeedDeg = 0f;
            MissileLauncher launcher = world.SpawnMissileLauncher(Vector3.up);
            world.PowerUp(launcher);
            const float startAltitude = 400f;   // 탐지 고도(500m) 안, 발사대 사거리(1500m) 안
            Meteor meteor = world.SpawnMeteor(MeteorSize.Small, launcher.transform.position + launcher.transform.up * startAltitude);
            float fallSpeed = meteor.Settings.fallSpeed;
            SimulationLoop sim = world.Gm.Sim;

            var calls = new List<string>();
            var altitudes = new List<double>();
            var launched = new List<int>();
            var missileSteps = new List<int>();
            var worldProbe = new SimProbe(() => { calls.Add("World"); altitudes.Add(meteor.AltitudeMeters); });
            var defenseProbe = new SimProbe(() => { calls.Add("Defense"); launched.Add(launcher.MissilesLaunched); });
            var projectileProbe = new SimProbe(() => { calls.Add("Projectile"); missileSteps.Add(Missile.Active.Count > 0 ? Missile.Active[0].Steps : -1); });
            sim.Register(projectileProbe, SimPhase.Projectile);
            sim.Register(worldProbe, SimPhase.World);
            sim.Register(defenseProbe, SimPhase.Defense);
            sim.Register(worldProbe, SimPhase.World);   // 같은 객체를 다시 등록해도 한 번만 불린다

            world.StepWorld(Dt);
            CollectionAssert.AreEqual(new[] { "World", "Defense", "Projectile" }, calls, "한 스텝 안의 순서: World -> Defense -> Projectile (등록 순서와 무관)");
            Assert.AreEqual(startAltitude - fallSpeed * Dt, altitudes[0], 1e-3, "World 단계에서는 운석이 이번 스텝만큼 이미 떨어져 있다");
            Assert.AreEqual(1, launched[0], "Defense 단계에서는 발사대가 이번 스텝에 이미 쐈다");
            Assert.AreEqual(1, Missile.Active.Count);
            Assert.AreEqual(0, missileSteps[0], "이번 스텝에 만들어진 미사일은 이번 스텝에 움직이지 않는다 (스냅샷)");

            world.StepWorld(Dt);
            Assert.AreEqual(startAltitude - 2 * fallSpeed * Dt, altitudes[1], 1e-3);
            Assert.AreEqual(1, missileSteps[1], "다음 스텝부터 움직인다");
            Assert.AreEqual(1, launched[1], "재장전 3초: 두 번째 스텝에는 쏘지 않는다");
            Assert.AreEqual(6, calls.Count);

            sim.Unregister(defenseProbe);
            world.StepWorld(Dt);
            Assert.AreEqual(8, calls.Count, "해제한 시스템은 더 불리지 않는다 (World 와 Projectile 만 남았다)");
            Assert.AreEqual("World", calls[6]);
            Assert.AreEqual("Projectile", calls[7]);
            Assert.AreEqual(2, missileSteps[2]);
        }

        [Test]
        public void DisabledComponents_StayFrozen_InsideTheDriver_LikeTheyWereUnderTheLegacyUpdates()
        {
            // 시험은 enabled = false 로 운석 · 시설을 얼려 둔다. 구동기가 돌려도 얼어 있어야 하고, 다시 켜면 이어서 움직인다.
            world = TestWorld.Create(c =>
            {
                c.meteors[2].health = 1e6f;
                c.meteors[2].fallSpeed = 0f;
            });
            world.Planet.RotationSpeedDeg = 0f;
            Turret turret = world.SpawnTurret(Vector3.up);
            world.PowerUp(turret);
            Meteor dummy = world.SpawnMeteor(MeteorSize.Large, turret.transform.position + turret.transform.up * 100f);
            Meteor faller = world.SpawnMeteor(MeteorSize.Small, turret.transform.position + turret.transform.up * 3000f);
            Assert.IsNotNull(dummy);

            turret.enabled = false;
            faller.enabled = false;
            double altitude = faller.AltitudeMeters;
            for (int i = 0; i < 60; i++) world.StepWorld(Dt);
            Assert.AreEqual(0, turret.ShotsFired, "꺼 둔 포탑은 쏘지 않는다");
            Assert.AreEqual(altitude, faller.AltitudeMeters, 1e-9, "꺼 둔 운석은 떨어지지 않는다");

            turret.enabled = true;
            faller.enabled = true;
            for (int i = 0; i < 60; i++) world.StepWorld(Dt);
            Assert.Greater(turret.ShotsFired, 0, "다시 켜면 쏜다");
            Assert.Less(faller.AltitudeMeters, altitude - 40.0, "다시 켜면 이어서 떨어진다 (1초에 45m)");
        }

        // ── 배속 키 ─────────────────────────────────────────────

        [Test]
        public void Keys_StepTheLadder_AndClampAtBothEnds()
        {
            world = TestWorld.Create(withPlayer: true);
            var input = new FakeInput();
            GameInput.Source = input;
            SimulationLoop sim = world.Gm.Sim;
            int[] ladder = world.Config.devTools.timeMultipliers;
            Assert.IsTrue(sim.Available);
            Assert.AreEqual(1, sim.Multiplier);
            Assert.AreEqual(0, sim.MultiplierIndex);
            Assert.AreEqual(1, ladder[0], "사다리의 첫 값은 1");
            Assert.AreEqual(64, ladder[ladder.Length - 1], "사다리의 끝은 64");

            sim.BeginFrame();
            Assert.IsFalse(sim.DrivesThisFrame, "1배: 기존 Update 들이 돈다");

            for (int i = 1; i < ladder.Length; i++)
            {
                Press(input, sim, +1);
                Assert.AreEqual(i, sim.MultiplierIndex, "] 키 " + i + "번");
                Assert.AreEqual(ladder[i], sim.Multiplier);
                Assert.IsTrue(sim.DrivesThisFrame, "1배보다 크면 구동기가 돌린다");
            }
            for (int i = 0; i < 3; i++) Press(input, sim, +1);
            Assert.AreEqual(ladder.Length - 1, sim.MultiplierIndex, "맨 위에서 더 눌러도 그대로");
            Assert.AreEqual(64, sim.Multiplier);

            for (int i = ladder.Length - 2; i >= 0; i--)
            {
                Press(input, sim, -1);
                Assert.AreEqual(i, sim.MultiplierIndex, "[ 키로 내려가기");
            }
            for (int i = 0; i < 3; i++) Press(input, sim, -1);
            Assert.AreEqual(0, sim.MultiplierIndex, "맨 아래에서 더 눌러도 그대로");
            Assert.AreEqual(1, sim.Multiplier);
            Assert.IsFalse(sim.DrivesThisFrame);
            Metric.Log("시간 배속 키: ] 가 1 -> 2 -> 4 -> 8 -> 16 -> 32 -> 64, 양 끝에서 그대로, [ 가 거꾸로 (사다리 " + string.Join(" ", Array.ConvertAll(ladder, v => v.ToString(CultureInfo.InvariantCulture))) + ")");
        }

        [Test]
        public void Keys_AreIgnored_WhileTheBuildMenuIsOpen_AndWorkAgainWhenItCloses()
        {
            world = TestWorld.Create(withPlayer: true);
            var input = new FakeInput();
            GameInput.Source = input;
            SimulationLoop sim = world.Gm.Sim;
            var build = world.Gm.Player.GetComponent<BuildController>();
            Assert.IsNotNull(build);

            build.OpenMenu();
            Press(input, sim, +1);
            Press(input, sim, +1);
            Assert.AreEqual(0, sim.MultiplierIndex, "건설 메뉴가 열려 있으면 [ ] 는 전선 기둥 도구 선택이다: 배속 키는 무시");
            Assert.IsFalse(sim.DrivesThisFrame);

            build.CloseMenu();
            Press(input, sim, +1);
            Assert.AreEqual(1, sim.MultiplierIndex, "메뉴를 닫으면 다시 동작");
            Assert.IsTrue(sim.DrivesThisFrame);

            build.OpenMenu();
            Press(input, sim, -1);
            Press(input, sim, +1);
            Assert.AreEqual(1, sim.MultiplierIndex, "메뉴가 열려 있는 동안은 올려도 내려도 그대로");
            Assert.IsTrue(sim.DrivesThisFrame, "선택한 배율(x2)은 메뉴가 열려도 유지돼 구동기는 계속 돈다");
        }

        [Test]
        public void Keys_AreIgnored_WhileAModalIsOpen_OrAfterGameOver()
        {
            world = TestWorld.Create(withPlayer: true);
            var input = new FakeInput();
            GameInput.Source = input;
            SimulationLoop sim = world.Gm.Sim;

            world.Gm.ModalOpen = true;
            Press(input, sim, +1);
            Assert.AreEqual(0, sim.MultiplierIndex, "모달 패널이 열려 있으면 플레이어 조작이 막히고 배속 키도 무시");
            world.Gm.ModalOpen = false;
            Press(input, sim, +1);
            Assert.AreEqual(1, sim.MultiplierIndex);

            world.Planet.SetLife(0f);
            Assert.AreEqual(GameState.GameOver, world.Gm.State);
            Press(input, sim, +1);
            Assert.AreEqual(1, sim.MultiplierIndex, "게임 오버 뒤에는 키를 무시");
            Press(input, sim, -1);
            Assert.AreEqual(1, sim.MultiplierIndex);
        }

        [Test]
        public void WithDevToolsOff_TheDriverIsInert_TheKeysDoNothing_AndNothingIsDriven()
        {
            world = TestWorld.Create(c => c.devTools.enabled = false, withPlayer: true);
            var input = new FakeInput();
            GameInput.Source = input;
            SimulationLoop sim = world.Gm.Sim;

            Assert.IsFalse(sim.Available, "개발 도구가 꺼졌다");
            Assert.AreEqual(1, sim.Multiplier);
            Assert.IsFalse(sim.SetMultiplierIndex(3), "개발 도구가 꺼져 있으면 배율을 고를 수 없다");
            Assert.IsFalse(sim.StepMultiplier(+1));
            Press(input, sim, +1);
            Assert.AreEqual(0, sim.MultiplierIndex);
            Assert.AreEqual(1, sim.Multiplier);
            Assert.IsFalse(sim.DrivesThisFrame);

            sim.ForceDriver = true;
            sim.BeginFrame();
            Assert.IsFalse(sim.DrivesThisFrame, "강제해도 개발 도구가 꺼져 있으면 구동하지 않는다");
            double before = world.Gm.PlayTime;
            sim.RunFrame(Dt);   // 프레임 구동은 개발 도구가 꺼져 있으면 강제해도 아무것도 하지 않는다 (Step 하나를 직접 부르는 시험용 통로는 이 판정과 무관하다)
            Assert.AreEqual(before, world.Gm.PlayTime, "구동기는 프레임을 돌리지 않는다");
            Assert.IsFalse(SimulationLoop.IsDriving);
        }

        [Test]
        public void WhilePilotingTheShip_TheDriverAndMultiplierKeysRemainActive_AndDisembarkingKeepsTheSelectedSpeed()
        {
            world = TestWorld.Create(withPlayer: true);
            var input = new FakeInput();
            GameInput.Source = input;
            SimulationLoop sim = world.Gm.Sim;
            Assert.IsTrue(sim.SetMultiplierIndex(world.MultiplierIndexOf(8)));
            sim.BeginFrame();
            Assert.IsTrue(sim.DrivesThisFrame);
            Assert.AreEqual(8, sim.Multiplier);

            HudShipTestUtil.BuildAndBoard(world, out _);
            Assert.IsTrue(world.Gm.Ships.IsPiloting);
            sim.BeginFrame();
            Assert.IsTrue(sim.DrivesThisFrame, "우주선도 세계와 같은 게임 시간 하위 스텝으로 구동한다");
            Assert.AreEqual(8, sim.Multiplier, "선택한 배율 값은 유지된다");
            Assert.AreEqual(world.MultiplierIndexOf(8), sim.MultiplierIndex);
            double before = world.Gm.PlayTime;
            sim.RunFrame(Dt);
            Assert.AreEqual(before + 8 * (double)Dt, world.Gm.PlayTime, 1e-6);
            Assert.AreEqual(8f, sim.EffectiveMultiplier);
            Assert.IsTrue(SimulationLoop.IsDriving, "기존 Update는 중복 구동하지 않는다");

            Press(input, sim, +1);
            Assert.AreEqual(world.MultiplierIndexOf(16), sim.MultiplierIndex, "조종 중에도 ]가 배속을 한 단계 올린다");

            Assert.IsTrue(world.Gm.Ships.Disembark(), "착륙한 우주선에서 하차");
            sim.BeginFrame();
            Assert.IsTrue(sim.DrivesThisFrame, "내리면 선택해 둔 배속으로 돌아온다");
            Assert.AreEqual(16, sim.Multiplier);
        }

        // ── (4) 실제 Update 루프 ([UnityTest]) ───────────────────

        [UnityTest, Timeout(120000)]
        public IEnumerator RealLoop_AtX64_AdvancesSixtyFourGameSecondsInSixtyFrames_AndTheWorldIsSteppedOnlyByTheDriver()
        {
            FixFrameLength(1f / 60f);
            yield return null;   // 고정 프레임 길이가 적용된 프레임부터 시작한다

            world = TestWorld.Create();
            GameInput.Source = new FakeInput();
            GameManager gm = world.Gm;
            Planet planet = world.Planet;
            planet.RotationSpeedDeg = 6f;
            world.UseMultiplier(64, forceDriver: false);   // 실제 경로: 프레임 맨 앞 BeginFrame 이 배율 > 1 이라 구동을 정한다
            SimulationLoop sim = gm.Sim;
            yield return null;

            // 기존 Update 가 같이 돌면 두 번 움직여 두 배가 된다: 시간, 행성 자전, 떨어지는 운석으로 확인
            Meteor meteor = world.SpawnMeteor(MeteorSize.Small, planet.Center + Vector3.up * (planet.Radius + 4000f));
            double t0 = gm.PlayTime;
            double spin0 = planet.SpinDegrees;
            double altitude0 = meteor.AltitudeMeters;
            for (int i = 0; i < 60; i++) yield return null;

            double advanced = gm.PlayTime - t0;
            Assert.AreEqual(64.0, advanced, Dt + 0.01, "60프레임(1초) 동안 게임 시간이 64초 흘렀다");
            Assert.AreEqual(64f, sim.EffectiveMultiplier, 0.5f, "실제 배속");
            Assert.AreEqual(64, sim.LastStepCount, "프레임당 하위 스텝 64개");
            Assert.IsTrue(sim.DrivesThisFrame);
            Assert.AreEqual(6.0 * advanced, planet.SpinDegrees - spin0, 0.05, "행성은 하위 스텝에서만 돈다 (Planet.Update 는 비켜선다)");
            double fallen = altitude0 - meteor.AltitudeMeters;
            Assert.AreEqual(meteor.Settings.fallSpeed * advanced, fallen, 1.0, "운석은 하위 스텝에서만 떨어진다 (Meteor.Update 는 비켜선다)");
            Metric.Log("시간 배속 실제 루프(captureDeltaTime 1/60초, x64): 60프레임에 게임 시간 " + Grid(advanced) + "초, 실제 배속 " + sim.EffectiveMultiplier.ToString("F2", CultureInfo.InvariantCulture) + ", 프레임당 스텝 " + sim.LastStepCount + ", 행성 자전 " + (planet.SpinDegrees - spin0).ToString("F2", CultureInfo.InvariantCulture) + "도, 운석 낙하 " + fallen.ToString("F1", CultureInfo.InvariantCulture) + "m");
        }

        struct ShieldOrderFrameEvidence
        {
            public int Pass, Frame, EngineFrame, ShieldIndex, BeforeAbsorbed, Absorbed, BeforePierced, Pierced;
            public double GameTime;
            public float Dt, Health, SecondsSinceLastHit, RestartRemaining, Efficiency;
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator RealLoop_TheDriverForcedAtX1_MakesTheSameWorldAsTheLegacyUpdates()
        {
            // 질서 복제 검증: 같은 시나리오(웨이브 + 자전 + 돔 + 포탑 + 소행성 + 방어 마당)를 실제 Unity 루프 프레임 그대로 한 번은 기존 Update 들로, 한 번은 구동기를 1배로 강제해 돌려
            // 기록이 같아야 한다. 프레임 길이는 captureDeltaTime 1/60초(= 최대 스텝 길이)라 프레임마다 스텝 하나다.
            // 방어 마당(5차 1단계 검토 보강): 극에 포탑 · 레이저 · 미사일 발사대, 1km 밖에 핵 사일로. 구동기의 IsDriving 가드가 하나라도 빠지면 그 시스템이 프레임마다 두 번 돌아
            // 포탑 발사 수 · 레이저 누적 피해 · 발사대 발사 수와 미사일 기록 · 사일로의 발사 시각 / 남은 재장전 시간 · 구름이 증발한 시각이 달라진다. 그 기록이 0 대 0 이 아니도록 아래에서 일을 했는지도 단정한다.
            // 프레임이 끝날 때마다 session.SampleFrame() 으로 기록을 떠야 한다 (엔진 루프에는 하위 스텝 훅이 없다) - 포탑 발사 수는 Finish 가 끝 값도 옮긴다.
            var options = new WaveFlowOptions { Count = 8, Spread = 2f, Altitude = 300f, Seconds = 11.0, SpinDeg = 0.8f, Dome = true, Asteroid = true, Turret = true, Yard = true };
            SimScenario scenario = SimScenarios.WaveFlow(options);
            FixFrameLength(Dt);
            yield return null;   // 고정 프레임 길이가 적용된 프레임부터 시작한다

            SimTrace legacy = null;
            SimTrace driven = null;
            var shieldOrderEvidence = new List<ShieldOrderFrameEvidence>(32);
            for (int pass = 0; pass < 2; pass++)
            {
                bool driver = pass == 1;
                var run = new SimRunOptions { EngineLoop = true, ForceDriver = driver };
                using (SimSession session = SimHarness.Begin(scenario, run))
                {
                    int frames = session.Frames;
                    GameManager observedManager = GameManager.Instance;
                    var observedShields = new ShieldGenerator[ShieldGenerator.Generators.Count];
                    var lastAbsorbed = new int[observedShields.Length];
                    var lastPierced = new int[observedShields.Length];
                    for (int shieldIndex = 0; shieldIndex < observedShields.Length; shieldIndex++)
                    {
                        ShieldGenerator shield = ShieldGenerator.Generators[shieldIndex]; observedShields[shieldIndex] = shield;
                        lastAbsorbed[shieldIndex] = shield.AbsorbedCount; lastPierced[shieldIndex] = shield.PiercedCount;
                    }
                    for (int i = 0; i < frames; i++)
                    {
                        yield return null;
                        session.SampleFrame();
                        // Value-type observations only. Do not change order, fixture, inputs, clocks or assertions.
                        for (int shieldIndex = 0; shieldIndex < observedShields.Length; shieldIndex++)
                        {
                            ShieldGenerator shield = observedShields[shieldIndex];
                            if (shield == null || shield.AbsorbedCount == lastAbsorbed[shieldIndex] && shield.PiercedCount == lastPierced[shieldIndex]) continue;
                            shieldOrderEvidence.Add(new ShieldOrderFrameEvidence
                            {
                                Pass=pass, Frame=i, EngineFrame=Time.frameCount, ShieldIndex=shieldIndex,
                                BeforeAbsorbed=lastAbsorbed[shieldIndex], Absorbed=shield.AbsorbedCount,
                                BeforePierced=lastPierced[shieldIndex], Pierced=shield.PiercedCount,
                                GameTime=observedManager.PlayTime, Dt=Time.deltaTime, Health=shield.Health,
                                SecondsSinceLastHit=shield.SecondsSinceLastHit, RestartRemaining=shield.RestartRemaining, Efficiency=shield.Efficiency
                            });
                            lastAbsorbed[shieldIndex]=shield.AbsorbedCount; lastPierced[shieldIndex]=shield.PiercedCount;
                        }
                    }
                    SimTrace trace = session.Finish();
                    if (driver) driven = trace;
                    else legacy = trace;
                }
                yield return null;   // 정리한 월드의 Destroy 가 프레임 끝에 반영되게 한 프레임 쉰다
            }

            // Emit after both original runs and before the first comparison so a failing run retains observations.
            foreach (ShieldOrderFrameEvidence e in shieldOrderEvidence)
                Metric.Log("[P6SHIELDORDER] pass=" + e.Pass + " driver=" + (e.Pass==1) + " frame=" + e.Frame + " engineFrame=" + e.EngineFrame
                    + " shield=" + e.ShieldIndex + " gameTime=" + e.GameTime.ToString("G17",CultureInfo.InvariantCulture)
                    + " dt=" + e.Dt.ToString("G9",CultureInfo.InvariantCulture) + " health=" + e.Health.ToString("G9",CultureInfo.InvariantCulture)
                    + " sinceHit=" + e.SecondsSinceLastHit.ToString("G9",CultureInfo.InvariantCulture)
                    + " restart=" + e.RestartRemaining.ToString("G9",CultureInfo.InvariantCulture) + " efficiency=" + e.Efficiency.ToString("G9",CultureInfo.InvariantCulture)
                    + " absorbed=" + e.BeforeAbsorbed + "->" + e.Absorbed + " pierced=" + e.BeforePierced + "->" + e.Pierced);
            // Actual hit-frame observations must be nonempty and prove the order in both engine paths.
            var legacyHits = shieldOrderEvidence.FindAll(e => e.Pass == 0);
            var drivenHits = shieldOrderEvidence.FindAll(e => e.Pass == 1);
            Assert.Greater(legacyHits.Count, 0, "the legacy loop observed actual dome contacts");
            Assert.Greater(drivenHits.Count, 0, "the forced driver observed actual dome contacts");
            Assert.AreEqual(legacyHits.Count, drivenHits.Count, "every observed contact has a matching engine-path sample");
            for (int hit = 0; hit < legacyHits.Count; hit++)
            {
                ShieldOrderFrameEvidence a = legacyHits[hit], b = drivenHits[hit];
                Assert.AreEqual(Dt, a.Dt); Assert.AreEqual(Dt, b.Dt);
                Assert.AreEqual(a.Dt, a.SecondsSinceLastHit, "legacy shield timer advances once after this frame's meteor hit");
                Assert.AreEqual(b.Dt, b.SecondsSinceLastHit, "driver shield timer advances once after this frame's meteor hit");
                Assert.AreEqual(a.Frame, b.Frame); Assert.AreEqual(a.GameTime, b.GameTime);
                Assert.AreEqual(a.ShieldIndex, b.ShieldIndex);
                Assert.AreEqual(a.BeforeAbsorbed, b.BeforeAbsorbed); Assert.AreEqual(a.Absorbed, b.Absorbed);
                Assert.AreEqual(a.BeforePierced, b.BeforePierced); Assert.AreEqual(a.Pierced, b.Pierced);
                Assert.AreEqual(a.Health, b.Health); Assert.AreEqual(a.RestartRemaining, b.RestartRemaining);
                Assert.AreEqual(a.Efficiency, b.Efficiency);
            }
            AssertTheYardWorked(legacy, options);
            AssertTheYardWorked(driven, options);
            Assert.AreEqual(legacy.Frames, driven.Frames);
            SimCompare.AssertSame(legacy, driven, SimCompareOptions.Engine, "기존 Update 대 구동기(1배 강제)");

            // 프레임 단위로 뜬 표본도 같다 (끝 값이 우연히 같은 경우를 막는다): 포탑 · 발사대의 발사 시각, 사일로의 상태 전이 (대기 -> 경보 -> 발사 -> 재장전)
            Assert.AreEqual(legacy.Turrets.Count, driven.Turrets.Count);
            for (int i = 0; i < legacy.Turrets.Count; i++)
            {
                CollectionAssert.AreEqual(legacy.Turrets[i].ShotTimes, driven.Turrets[i].ShotTimes, "포탑 " + i + " 의 발사 시각(프레임 표본)");
                Assert.AreEqual(legacy.Turrets[i].Shots, driven.Turrets[i].Shots, "포탑 " + i + " 의 발사 수");
            }
            CollectionAssert.AreEqual(legacy.Launchers[0].LaunchTimes, driven.Launchers[0].LaunchTimes, "발사대의 발사 시각(프레임 표본)");
            Assert.AreEqual(legacy.Silos[0].States.Count, driven.Silos[0].States.Count, "사일로 상태 전이 횟수");
            for (int k = 0; k < legacy.Silos[0].States.Count; k++)
            {
                Assert.AreEqual(legacy.Silos[0].States[k].State, driven.Silos[0].States[k].State, "사일로 " + k + "번째 상태");
                Assert.AreEqual(legacy.Silos[0].States[k].Time, driven.Silos[0].States[k].Time, 1e-9, "사일로 " + k + "번째 상태(" + legacy.Silos[0].States[k].State + ")로 바뀐 시각");
            }
            Metric.Log("시간 배속: 구동기를 1배로 강제한 실제 루프 = 기존 Update 들의 실제 루프 (" + legacy.Frames + "프레임) - " + legacy.Describe() + " / 포탑 발사 " + legacy.TotalShots + ", " + SimCompare.Deviation(legacy, driven));
        }

        /// <summary>
        /// 방어 마당이 실제로 일했다 (실제 루프 비교용): 포탑 · 레이저 · 발사대가 죽지 않는 표적을 쐈고, 미사일이 명중했고, 사일로가 한 번 쏘고 재장전에 들어갔고, 중형 구름 셋이 증발했다.
        /// 이것이 없으면 두 기록이 0 대 0 으로 '같아' 보여 가드가 빠져도 통과한다.
        /// </summary>
        static void AssertTheYardWorked(SimTrace t, WaveFlowOptions options)
        {
            string why = t.Label + ": " + t.Describe();
            Assert.AreEqual(2, t.Turrets.Count, "구역 곁 포탑 + 마당 포탑");
            for (int i = 0; i < t.Turrets.Count; i++)
            {
                Assert.Greater(t.Turrets[i].Shots, 0, "포탑 " + i + " 이(가) 실제로 쐈다 (끝 값이 0 이면 비교가 0 대 0 이다): " + why);
                Assert.AreEqual(t.Turrets[i].Shots, t.Turrets[i].ShotTimes.Count, "포탑 " + i + ": 프레임 표본이 모든 발사를 적었다");
            }
            Assert.Greater(t.Turrets[1].Shots, 60, "마당 포탑은 죽지 않는 표적에 초당 12발씩 약 11초 (조준 지연과 발사 간격 올림을 넉넉히 빼고): " + why);
            Assert.Greater(t.TotalLaserDamage, 200.0, "레이저는 초당 40 의 피해를 계속 준다: " + why);
            Assert.GreaterOrEqual(t.Launchers[0].Launched, 3, "발사대는 3초마다 쏜다 (약 4발): " + why);
            int launcherHits = t.Missiles.FindAll(m => m.HadTarget && m.Outcome == MissileOutcome.Hit).Count;
            Assert.GreaterOrEqual(launcherHits, 2, "발사대 미사일이 죽지 않는 표적에 명중했다: " + why);
            SimSiloRecord silo = t.Silos[0];
            Assert.AreEqual(1, silo.Launches, "사일로는 경보 3초 뒤 한 번 쐈다: " + why);
            Assert.AreEqual(NukeState.Reloading, silo.FinalState, "발사 뒤 180초 재장전 중: " + why);
            Assert.That(silo.ReloadRemaining, Is.InRange(150f, 179.9f), "남은 재장전 시간 (발사 약 3.3초 + 끝 11.7초): " + why);
            Assert.AreEqual(3, t.Ends.FindAll(e => e.Size == MeteorSize.Medium).Count, "핵이 중형 구름 셋을 증발시켰다: " + why);
            Assert.AreEqual(options.Count + 4, t.MeteorsSpawned, "웨이브 " + options.Count + " + 대형 1 + 중형 구름 3: " + why);
            Assert.AreEqual(1, t.LiveMeteors, "죽지 않는 대형 운석 하나만 남고 모두 끝났다: " + why);
            Assert.AreEqual(t.MeteorsSpawned - 1, t.Ends.Count, why);
            Assert.AreEqual(800, t.Wallet, "핵탄두 200 결제: " + why);
        }
    }
}
