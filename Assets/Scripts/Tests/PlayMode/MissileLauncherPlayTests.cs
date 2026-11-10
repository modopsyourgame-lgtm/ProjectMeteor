using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 미사일 발사대 (2차 4단계): 사거리 안 표적에 유도 미사일 발사 / 움직이는 표적 추적 명중 / 재장전 간격 / 전력 효율 비례 / 표적을 잃으면 직진 후 소멸 / 큰 dt 에서도 뚫고 지나가지 않음 /
    /// 한 프레임에 표적이 판정 반경보다 멀리 가로질러 가도 상대 선분으로 명중 / 실제 Update 루프(실행 순서).
    /// [Test] 안에서는 Update 가 돌지 않으므로 launcher.Tick(dt) · missile.Step(dt) · meteor.Advance(dt) 를 직접 불러 프레임을 만든다 ([UnityTest] 한 개만 실제 Update 루프).
    /// 기하: 발사대는 (0, 6000, 0) 지표 위, 운석은 발사대 위 고도(m)와 오른쪽 수평 거리(m)로 놓는다.
    /// </summary>
    public class MissileLauncherPlayTests
    {
        TestWorld world;

        [TearDown]
        public void TearDown() => world?.Dispose();

        static readonly Vector3 LauncherDir = new Vector3(0f, 1f, 0f);

        /// <summary>발사대 + 추출기 2단 Lv.1(전력 90) 를 전선으로 이어 전력 효율 100% 로 만든다 (소비 14)</summary>
        MissileLauncher PoweredLauncher()
        {
            MissileLauncher launcher = world.SpawnMissileLauncher(LauncherDir);
            world.Gm.Power.Connect(world.SpawnExtractor(TestWorld.Dir(40f, 80f), 2, 1), launcher);
            return launcher;
        }

        Meteor MeteorAt(MissileLauncher launcher, MeteorSize size, float altitude, float right = 0f)
        {
            Vector3 p = launcher.transform.position + launcher.transform.up * altitude + launcher.transform.right * right;
            return world.SpawnMeteor(size, p);
        }

        // ── 추적 명중 ───────────────────────────────────────────

        struct ChaseResult
        {
            public MissileOutcome Outcome;
            public int Frames;
            public float Seconds;
            public float ClosestApproach;
            public float HitRadius;
            public float TargetTravelMeters;
            public float MissileTravelMeters;
            public float HitPointToTargetCenter;
            public float DamageDealt;
            /// <summary>명중 프레임에서 미사일 선분을 따라간 비율 (명중점까지 거리 / 프레임 이동 거리)</summary>
            public float HitFraction;
            /// <summary>| (명중점과 '프레임 안에서 보간한 표적 중심'의 거리) - 판정 반경 | (m). 명중점이 판정 구 위에 있어야 0</summary>
            public float HitRadiusError;
        }

        /// <summary>
        /// 미사일 선분(a0 -> a1)과 표적 선분(b0 -> b1)이 같은 비율 s 에서 이루는 거리가 radius 이하가 되는 첫 비율 s (n 등분 표본, 없으면 -1).
        /// ShieldMath 를 쓰지 않는 독립 계산이라 Missile 의 판정(상대 선분)이 놓치거나 지나치게 맞히면 어긋난다.
        /// </summary>
        static float SampledEntryFraction(Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1, float radius, int n = 2000)
        {
            for (int i = 0; i <= n; i++)
            {
                float s = (float)i / n;
                if (Vector3.Distance(Vector3.Lerp(a0, a1, s), Vector3.Lerp(b0, b1, s)) <= radius) return s;
            }
            return -1f;
        }

        /// <summary>점 p 와 선분 a-b 사이의 최소 거리 (ShieldMath 를 쓰지 않는 독립 계산)</summary>
        static float PointToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float t = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            return Vector3.Distance(p, a + ab * t);
        }

        /// <summary>
        /// 발사대가 고도 60m, 왼쪽 20m 의 소형 운석(반지름 1.2m)을 보고 쏜다. 운석은 오른쪽으로 targetSpeed(m/s) 로 일정하게 움직이고 매 프레임 미사일이 한 걸음 따라간다.
        /// 운석 체력은 1e5 로 두어 피해량을 정확히 잰다. turnSpeedDeg = 유도 회전 속도 (음수면 설정 기본값, 0 에 가까우면 유도 없는 직진 미사일).
        /// </summary>
        ChaseResult Chase(float turnSpeedDeg, float targetSpeed, float dt, int maxFrames = 600)
        {
            world?.Dispose();
            world = TestWorld.Create(c =>
            {
                c.meteors[0].health = 1e5f;
                c.meteors[0].fallSpeed = 0f;
                // 과거 80m/s 장면의 정밀한 접촉/추적 회귀 기준은 고정한다.
                // 새 기본 250m/s·1500m 실제 레이더 명중은 Phase4MissilePlayTests에서 별도로 검사한다.
                c.missileLauncher.missileSpeed = 80f;
                if (turnSpeedDeg >= 0f) c.missileLauncher.turnSpeedDeg = turnSpeedDeg;
            });
            MissileLauncher launcher = PoweredLauncher();
            Vector3 right = launcher.transform.right;
            Vector3 start = launcher.transform.position + launcher.transform.up * 60f - right * 20f;
            Meteor meteor = world.SpawnMeteor(MeteorSize.Small, start);
            float healthBefore = meteor.Health;

            launcher.Tick(dt); // 첫 틱: 사거리 안 표적 -> 발사
            Assert.AreEqual(1, Missile.Active.Count, "첫 틱에 한 발 나간다");
            Missile missile = Missile.Active[0];
            float missilePath = 0f;

            var r = new ChaseResult { HitRadius = meteor.Settings.visualRadius + world.Config.missileLauncher.hitMargin };
            float missileSpeed = world.Config.missileLauncher.missileSpeed;
            Vector3 previousTarget = start; // 미사일이 지난 Step 에서 본 표적 위치 (발사 순간 = 시작 위치)
            int frame = 0;
            while (missile.Outcome == MissileOutcome.Flying && frame < maxFrames)
            {
                frame++;
                Vector3 targetNow = start + right * (targetSpeed * frame * dt);
                meteor.transform.position = targetNow;
                Vector3 before = missile.transform.position;
                missile.Step(dt);
                missilePath += Vector3.Distance(before, missile.transform.position);

                // 독립 검증(프레임마다): 이 프레임의 미사일 선분(before -> before + 방향 x 속도 x dt)과 표적 선분(지난 위치 -> 지금 위치)이
                // 같은 비율에서 판정 반경 안으로 들어오는 첫 비율을 촘촘한 표본으로 찾는다. 명중한 프레임이면 그 비율이 Missile 의 명중점과 같아야 하고,
                // 명중하지 않은 프레임이면 들어오는 곳이 없어야 한다 (놓친 명중 없음).
                Vector3 to = before + missile.Direction * (missileSpeed * dt);
                if (missile.Outcome == MissileOutcome.Hit)
                {
                    float entry = SampledEntryFraction(before, to, previousTarget, targetNow, r.HitRadius);
                    Assert.GreaterOrEqual(entry, 0f, $"프레임 {frame}: 명중했는데 표본으로는 판정 반경 안에 들어온 적이 없다");
                    r.HitFraction = Vector3.Distance(before, missile.HitPoint) / Vector3.Distance(before, to);
                    Assert.AreEqual(entry, r.HitFraction, 5e-3f, $"프레임 {frame}: 명중 비율이 표본으로 찾은 첫 접촉과 같다");
                    r.HitRadiusError = Mathf.Abs(Vector3.Distance(missile.HitPoint, Vector3.Lerp(previousTarget, targetNow, r.HitFraction)) - r.HitRadius);
                }
                else
                {
                    float entry = SampledEntryFraction(before, to, previousTarget, targetNow, r.HitRadius - 1e-3f);
                    Assert.Less(entry, 0f, $"프레임 {frame}: 명중하지 않았는데 선분이 판정 반경 안으로 들어왔다 (놓친 명중, 비율 {entry})");
                }
                previousTarget = targetNow;
            }
            r.Outcome = missile.Outcome;
            r.Frames = frame;
            r.Seconds = missile.Age;
            r.ClosestApproach = missile.ClosestApproach;
            r.TargetTravelMeters = targetSpeed * frame * dt;
            r.MissileTravelMeters = missilePath;
            r.HitPointToTargetCenter = Vector3.Distance(missile.HitPoint, meteor.transform.position);
            r.DamageDealt = healthBefore - meteor.Health;
            return r;
        }

        [Test]
        public void Missile_FollowsAMovingTarget_AndHits_WhereAnUnguidedMissileMisses()
        {
            const float dt = 1f / 60f;
            const float targetSpeed = 30f;

            ChaseResult guided = Chase(-1f, targetSpeed, dt);
            float guidedTurn = world.Config.missileLauncher.turnSpeedDeg;
            float missileSpeed = world.Config.missileLauncher.missileSpeed;
            Assert.AreEqual(MissileOutcome.Hit, guided.Outcome, "유도 미사일은 움직이는 표적을 따라가 명중한다");
            Assert.LessOrEqual(guided.Frames, 240, "4초 수명 안, 실제로는 훨씬 빨리");
            // 8137cb8 and the updated short-range guidance both hit in 45 frames at 0.7500 s.
            Assert.That(guided.Frames, Is.InRange(44, 46), "추적 명중 프레임 수 (기대 45 근처)");
            Assert.That(guided.Seconds, Is.InRange(44 * dt - 1e-4f, 46 * dt + 1e-4f), "추적 명중 시각 (기대 0.7500초 근처)");
            Assert.LessOrEqual(System.Math.Round(guided.ClosestApproach, 4), 0.9151, "11차와 같은 계측 정밀도로 비교한 상대 선분 최근접 거리");
            Assert.Less(guided.HitRadiusError, 5e-3f, "명중점은 그 프레임 안에서 보간한 표적 중심에서 정확히 판정 반경만큼 떨어진 판정 구 위에 있다");
            Assert.AreEqual(world.Config.missileLauncher.damage, guided.DamageDealt, 1e-3f, "명중 피해 = 설정 피해");
            Assert.AreEqual(0, Missile.Active.Count, "명중하면 사라진다");
            Assert.Greater(guided.TargetTravelMeters, 10f, "명중하기까지 표적이 10m 넘게 움직였다: 발사 순간의 표적 위치로 곧장 가서는 맞을 수 없는 장면");

            ChaseResult straight = Chase(0.001f, targetSpeed, dt);
            Assert.AreEqual(MissileOutcome.Expired, straight.Outcome, "유도가 없으면 같은 장면에서 놓친다");
            Assert.Greater(straight.ClosestApproach, guided.HitRadius * 5f, "놓친 거리는 판정 반경의 5배보다 훨씬 크다");
            Assert.AreEqual(0f, straight.DamageDealt, "놓치면 피해 없음");
            Assert.AreEqual(world.Config.missileLauncher.missileLifetime, straight.Seconds, 2f * dt, "수명이 끝날 때까지 날다가 사라진다");

            Metric.Log($"미사일 추적 명중(표적 {targetSpeed}m/s 로 옆으로 이동, 미사일 {missileSpeed}m/s, 유도 {guidedTurn}도/초, 1/60초 프레임): {guided.Frames}프레임({guided.Seconds:F4}초)에 명중, 최근접 거리 {guided.ClosestApproach:F4}m (판정 반경 {guided.HitRadius}m = 운석 반지름 1.2 + 여유 0.5), 명중점과 프레임 끝 표적 중심의 거리 {guided.HitPointToTargetCenter:F4}m (표적이 그 프레임 안에서 {targetSpeed * dt:F2}m 움직여 판정 반경과 다를 수 있다), 명중점과 프레임 안에서 보간한 표적 중심의 거리 오차 {guided.HitRadiusError:E2}m (판정 반경 대비, 명중 비율 {guided.HitFraction:F4}), 미사일 비행 {guided.MissileTravelMeters:F2}m, 표적 이동 {guided.TargetTravelMeters:F2}m, 피해 {guided.DamageDealt} / 대조군(유도 회전 0.001도/초): {straight.Frames}프레임 {straight.Seconds:F4}초 뒤 소멸, 최근접 거리 {straight.ClosestApproach:F2}m, 피해 {straight.DamageDealt}");
        }

        [Test]
        public void Missile_Hits_AtDifferentFrameLengths()
        {
            // 프레임 길이가 달라도(1/120 ~ 0.1초) 따라가서 맞춘다. 프레임 수는 로그 값(89 / 45 / 22 / 8) 근처의 좁은 범위로 단정하고, 프레임마다의 독립 검증은 Chase 가 한다.
            var lines = new List<string>();
            foreach ((float dt, int expectedFrames, double closestBaseline) in new[]
            {
                (1f / 120f, 89, 1.4673), (1f / 60f, 45, 0.9151), (1f / 30f, 22, 1.6667), (0.1f, 8, 0.7594)
            })
            {
                ChaseResult r = Chase(-1f, 30f, dt, (int)(8f / dt));
                Assert.AreEqual(MissileOutcome.Hit, r.Outcome, $"dt {dt}");
                Assert.That(r.Frames, Is.InRange(expectedFrames - 1, expectedFrames + 1), $"dt {dt}: 명중 프레임 수 (기대 {expectedFrames} 근처)");
                Assert.That(r.Seconds, Is.InRange(0.70f, 0.85f), $"dt {dt}: 명중 시각은 프레임 길이와 거의 무관하다 (0.73~0.80초)");
                Assert.LessOrEqual(System.Math.Round(r.ClosestApproach, 4), closestBaseline, $"dt {dt}: 8137cb8 대비 최근접 거리");
                Assert.Less(r.HitRadiusError, 5e-3f, $"dt {dt}: 명중점이 판정 구 위");
                lines.Add($"dt {dt:F4}s: {r.Frames}프레임({r.Seconds:F3}초) 최근접 {r.ClosestApproach:F3}m 명중 반경 오차 {r.HitRadiusError:E1}m");
            }
            Metric.Log("미사일 추적 명중(프레임 길이별, 표적 30m/s): " + string.Join(" / ", lines) + " (판정 반경 1.7m)");
        }

        /// <summary>
        /// 발사대 사거리 구에 막 들어온 운석(발사대에서 수평 dx, 고도 altitude)을 낙하시키며 미사일이 쫓는다 (운석은 Meteor.Advance 로 실제 낙하, 미사일은 Step).
        /// 운석이 지표에 닿거나 미사일이 끝날 때까지 1/60초 프레임으로 진행한다.
        /// </summary>
        (MissileOutcome outcome, int frames, float seconds, float closest, Meteor meteor) Intercept(MeteorSize size, float dx, float altitude)
        {
            world?.Dispose();
            world = TestWorld.Create();
            MissileLauncher launcher = PoweredLauncher();
            Meteor meteor = MeteorAt(launcher, size, altitude, dx);
            Assert.Less(Vector3.Distance(launcher.MuzzleWorldPosition, meteor.transform.position), world.Config.missileLauncher.range, "구성: 사거리 안");
            const float dt = 1f / 60f;

            launcher.Tick(dt);
            Assert.AreEqual(1, Missile.Active.Count);
            Missile missile = Missile.Active[0];
            Assert.AreSame(meteor, missile.Target);
            int frame = 0;
            while (missile.Outcome == MissileOutcome.Flying && meteor.IsAlive && frame < 600)
            {
                frame++;
                meteor.Advance(dt);   // 운석은 낙하
                missile.Step(dt);     // 미사일은 추적
            }
            return (missile.Outcome, frame, missile.Age, missile.ClosestApproach, meteor);
        }

        [Test]
        public void Missile_ShootsDownAFallingSmallMeteor_EndToEnd()
        {
            // 소형 운석(체력 25, 45m/s 로 행성 중심을 향해 낙하) 고도 70m, 옆 30m: 발사대 사거리(90m) 안. 순수 추격에서는 어려운 (빠르게 옆으로 지나는) 구성이다.
            var r = Intercept(MeteorSize.Small, 30f, 70f);
            Assert.AreEqual(MissileOutcome.Hit, r.outcome);
            Assert.IsFalse(r.meteor.IsAlive, "소형 운석(체력 25)은 미사일 한 발(피해 100)에 격추된다");
            Assert.AreEqual(1, world.Gm.Stats.MeteorsShotDown);
            Assert.AreEqual(0, world.Gm.Stats.MeteorImpacts, "지표에 닿기 전에 격추");
            Assert.AreEqual(1, Debris.All.Count, "격추하면 파편이 떨어진다");
            Metric.Log($"미사일 격추(소형 운석 45m/s 낙하, 고도 70m·옆 30m, 사거리 {world.Config.missileLauncher.range}m): {r.frames}프레임({r.seconds:F4}초)에 명중·격추, 최근접 거리 {r.closest:F4}m, 격추 {world.Gm.Stats.MeteorsShotDown} 충돌 {world.Gm.Stats.MeteorImpacts} 파편 {Debris.All.Count}");
        }

        [Test]
        public void Missile_HitsEveryFallingSize_ThatEntersTheRangeSphere_AtAnyHorizontalDistance()
        {
            // 운석은 8000m 위에서 곧게 떨어져 사거리 구에 위쪽에서 들어온다: 수평 거리 dx 이면 고도 sqrt(85² - dx²) 부근에서 만난다.
            // 세 크기(낙하 속도 45/30/20 m/s) x 수평 거리 0/20/40/60m 전부, 운석이 지표에 닿기 전에 명중해야 한다.
            var lines = new List<string>();
            int hits = 0, total = 0;
            foreach (MeteorSize size in new[] { MeteorSize.Small, MeteorSize.Medium, MeteorSize.Large })
            {
                foreach (float dx in new[] { 0f, 20f, 40f, 60f })
                {
                    float altitude = Mathf.Sqrt(85f * 85f - dx * dx);
                    var r = Intercept(size, dx, altitude);
                    total++;
                    Assert.AreEqual(MissileOutcome.Hit, r.outcome, $"{size} dx {dx}m 고도 {altitude:F1}m");
                    Assert.AreEqual(0, world.Gm.Stats.MeteorImpacts, "지표에 닿기 전에 명중");
                    float radius = r.meteor.Settings.visualRadius + world.Config.missileLauncher.hitMargin;
                    Assert.LessOrEqual(r.closest, radius, $"{size} dx {dx}m: 최근접 거리는 판정 반경 이내");
                    hits++;
                    lines.Add($"{size} dx {dx:F0}m 고도 {altitude:F1}m: {r.seconds:F3}초 명중(최근접 {r.closest:F2}m / 판정 {radius:F1}m)");
                }
            }
            Metric.Log($"미사일 낙하 운석 명중({hits}/{total}, 낙하 속도 소 45·중 30·대 20 m/s, 미사일 {world.Config.missileLauncher.missileSpeed}m/s·유도 {world.Config.missileLauncher.turnSpeedDeg}도/초): " + string.Join(" / ", lines));
        }

        // ── 재장전 / 전력 효율 ──────────────────────────────────

        /// <summary>정지한 표적을 두고 seconds 동안 틱을 돌리며 발사 시각(초)을 모은다</summary>
        List<float> LaunchTimes(MissileLauncher launcher, float seconds, float dt)
        {
            var times = new List<float>();
            int ticks = Mathf.RoundToInt(seconds / dt);
            for (int i = 1; i <= ticks; i++)
            {
                int before = launcher.MissilesLaunched;
                launcher.Tick(dt);
                if (launcher.MissilesLaunched > before) times.Add(i * dt);
            }
            return times;
        }

        [Test]
        public void Reload_FiresOncePerReloadInterval_ForAStationaryTarget()
        {
            world = TestWorld.Create(c => { c.meteors[2].health = 1e9f; c.meteors[2].fallSpeed = 0f; });
            MissileLauncher launcher = PoweredLauncher();
            MeteorAt(launcher, MeteorSize.Large, 40f);
            MissileLauncherConfig cfg = world.Config.missileLauncher;
            float reload = cfg.reloadSeconds, salvo = cfg.salvoIntervalSeconds;
            Assert.IsTrue(launcher.IsLoaded, "처음에는 장전된 상태");
            Assert.AreEqual(1f, launcher.Efficiency, 1e-6f);
            int tubes = launcher.TubeCount;
            Assert.AreEqual(4, tubes, "기존 모델의 발사관 4개");

            const float dt = 0.05f;
            List<float> times = LaunchTimes(launcher, 15f, dt);

            Assert.AreEqual(2.5f, reload); Assert.AreEqual(.5f, salvo);
            // 9차 5단계(발사관 4개): 가득 찬 채 시작하므로 첫 틱부터 연사 간격(0.5초)으로 4발, 그 뒤에는 첫 발사 + 재장전 시간부터 2.5초마다 한 발이다.
            // 예전 기대(15초에 6발, 발사관이 없어 첫 틱 + 2.5초마다)는 이 설계에서 근거가 바뀌었다: 15초 = 연사 4발 + 2.55 · 5.05 · 7.55 · 10.05 · 12.55초의 5발 = 9발.
            // 장기 평균은 그대로다 (연사 뒤 1발 / 2.5초 = 초당 피해 120, Phase9TubeMagazineTests · Phase9MissileTubePlayTests 가 긴 구간으로 확인한다).
            Assert.AreEqual(tubes + 5, times.Count, "15초 동안 연사 4발 + 2.5초 간격 5발");
            Assert.AreEqual(dt, times[0], dt * 0.01f, "장전된 채 시작하므로 표적을 잡은 첫 틱에 쏜다");
            var gaps = new List<string>();
            for (int i = 1; i < times.Count; i++)
            {
                float gap = times[i] - times[i - 1];
                if (i < tubes) Assert.AreEqual(salvo, gap, dt + 1e-3f, $"{i}번째 간격 (연사)");
                else if (i == tubes) Assert.AreEqual(reload - (tubes - 1) * salvo, gap, dt + 1e-3f, $"{i}번째 간격 (연사 뒤: 첫 발사부터 센 재장전 시간까지 기다린다)");
                else Assert.AreEqual(reload, gap, dt + 1e-3f, $"{i}번째 간격");
                gaps.Add(gap.ToString("F2"));
            }
            Assert.AreEqual(tubes + 5, launcher.MissilesLaunched);
            Assert.AreEqual(tubes + 5, Missile.Active.Count, "쏜 미사일은 (이 테스트에서는 Step 을 안 불렀으므로) 그대로 떠 있다");
            Metric.Log($"미사일 재장전: 정지 표적, 재장전 {reload}초, 연사 간격 {salvo}초, 15초간 {times.Count}발 (발사 시각 {string.Join(", ", times.ConvertAll(t => t.ToString("F2")))}초), 간격 {string.Join(" / ", gaps)}초 (기대: 연사 {salvo}초 x {tubes - 1}, 그 뒤 {reload}초 ± {dt}초)");
        }

        [Test]
        public void ReloadTimer_RunsAtTheGridSatisfaction_AndStopsWithoutPower()
        {
            // 전력 효율 0.5: 소비 20 / 추출기 Lv1 생산 10
            world = TestWorld.Create(c =>
            {
                c.meteors[2].health = 1e9f;
                c.meteors[2].fallSpeed = 0f;
                c.missileLauncher.energyConsumption = 20f;
            });
            MissileLauncher launcher = world.SpawnMissileLauncher(LauncherDir);
            world.Config.energy.outputByTier[0] = 10f; // 재장전이 부분 충족률에서 느려지고 두 공급원에서는 충분하도록 구성.
            Extractor extractor = world.SpawnExtractor(TestWorld.Dir(40f, 80f), 1, 1);
            world.Gm.Power.Connect(extractor, launcher);
            MeteorAt(launcher, MeteorSize.Large, 40f);
            float reload = world.Config.missileLauncher.reloadSeconds;
            float efficiency = launcher.Efficiency;
            Assert.AreEqual(0.5f, efficiency, 1e-6f);

            const float dt = 0.05f;
            float salvo = world.Config.missileLauncher.salvoIntervalSeconds;
            int tubes = launcher.TubeCount;
            List<float> half = LaunchTimes(launcher, 30f, dt);
            // 9차 5단계(발사관 4개): 재장전과 연사 간격이 둘 다 효율에 비례해 느려진다. 효율 0.5: 연사 간격 1초로 4발(0.05 · 1.05 · 2.05 · 3.05초), 그 뒤 첫 발사 + 5초부터 5초마다 (5.05 ... 25.05초) = 30초에 9발.
            // 예전 기대(30초에 5초 간격 6발)는 발사관이 없던 설계의 것이라 근거가 바뀌었다. 효율에 비례해 느려진다는 성질은 그대로 확인한다.
            Assert.AreEqual(tubes + 5, half.Count, "효율 0.5: 30초에 연사 4발 + 5초 간격 5발");
            for (int i = 1; i < tubes; i++) Assert.AreEqual(salvo / efficiency, half[i] - half[i - 1], dt + 1e-3f, "연사 간격 = 0.5 / 0.5 = 1초");
            Assert.AreEqual(reload / efficiency, half[tubes] - half[0], dt + 1e-3f, "연사 뒤 첫 발은 첫 발사 + 재장전 시간 / 효율");
            for (int i = tubes + 1; i < half.Count; i++) Assert.AreEqual(reload / efficiency, half[i] - half[i - 1], dt + 1e-3f, "재장전 간격 = 2.5 / 0.5 = 5초");

            // 같은 발사대에 추출기를 하나 더(효율 1.0): 간격 3초
            Extractor second = world.SpawnExtractor(TestWorld.Dir(-40f, 80f), 1, 1);
            world.Gm.Power.Connect(second, launcher);
            Assert.AreEqual(1f, launcher.Efficiency, 1e-6f);
            int launchedBefore = launcher.MissilesLaunched;
            List<float> full = LaunchTimes(launcher, 15f, dt);
            Assert.GreaterOrEqual(full.Count, 4);
            for (int i = 1; i < full.Count; i++) Assert.AreEqual(reload, full[i] - full[i - 1], dt + 1e-3f, "효율 1.0: 3초 간격");

            // 방금 한 발 쏜 상태(재장전 중)로 만들고 1초 더 진행한 뒤 전력을 끊는다
            int beforeLast = launcher.MissilesLaunched;
            while (launcher.MissilesLaunched == beforeLast) launcher.Tick(dt);
            for (int i = 0; i < 20; i++) launcher.Tick(dt);

            // 전력이 끊기면(효율 0) 재장전 타이머가 멈추고, 장전이 끝났어도 쏘지 않는다
            world.Gm.Power.Disconnect(extractor, launcher);
            world.Gm.Power.Disconnect(second, launcher);
            Assert.AreEqual(0f, launcher.Efficiency);
            float frozen = launcher.ReloadRemaining;
            int launched = launcher.MissilesLaunched;
            for (int i = 0; i < 400; i++) launcher.Tick(dt); // 20초
            Assert.AreEqual(frozen, launcher.ReloadRemaining, 1e-5f, "효율 0: 재장전 타이머 정지");
            Assert.AreEqual(launched, launcher.MissilesLaunched, "효율 0: 발사 없음");

            // 전력이 돌아오면 남은 시간부터 이어진다
            world.Gm.Power.Connect(extractor, launcher);
            world.Gm.Power.Connect(second, launcher);
            float remaining = launcher.ReloadRemaining;
            Assert.Greater(remaining, 0f);
            int ticksToFire = 0;
            while (launcher.MissilesLaunched == launched && ticksToFire < 1000)
            {
                launcher.Tick(dt);
                ticksToFire++;
            }
            Assert.AreEqual(remaining, ticksToFire * dt, dt + 1e-3f, "정지했던 남은 시간만큼만 기다렸다 쏜다");
            Metric.Log($"미사일 전력 비례: 효율 {efficiency:P0} -> 재장전 간격 {string.Join(" / ", half.ConvertAll(t => t.ToString("F2")))}초 중 {(half[1] - half[0]):F2}초 (기대 {reload / efficiency:F2}초), 효율 100% -> 간격 {(full[1] - full[0]):F2}초, 효율 0 -> 20초 동안 타이머 {frozen:F3}초 그대로·발사 0발, 복구 뒤 남은 {remaining:F3}초 기다렸다 발사({ticksToFire * dt:F3}초)");
        }

        // ── 표적 조건 ───────────────────────────────────────────

        [Test]
        public void Launcher_FiresOnlyAtTargetsInRange_AndPicksTheNearest()
        {
            world = TestWorld.Create(c => { c.meteors[2].health = 1e9f; c.meteors[2].fallSpeed = 0f; });
            MissileLauncher launcher = PoweredLauncher();
            float range = world.Config.missileLauncher.range;

            for (int i = 0; i < 100; i++) launcher.Tick(0.05f);
            Assert.AreEqual(0, launcher.MissilesLaunched, "표적이 없으면 쏘지 않는다");
            Assert.IsNull(launcher.Target);
            Assert.IsTrue(launcher.IsLoaded, "쏠 곳이 없는 동안 타이머가 음수로 쌓이지 않는다");

            Meteor far = MeteorAt(launcher, MeteorSize.Large, range + 15f);
            for (int i = 0; i < 100; i++) launcher.Tick(0.05f);
            Assert.AreEqual(0, launcher.MissilesLaunched, "사거리 밖 표적에는 쏘지 않는다");

            // 사거리 안에 먼 것과 가까운 것: 가까운 쪽으로 쏜다
            far.transform.position = launcher.transform.position + launcher.transform.up * (range - 10f);
            Meteor near = MeteorAt(launcher, MeteorSize.Large, 30f, 10f);
            launcher.Tick(0.05f);
            Assert.AreEqual(1, launcher.MissilesLaunched);
            Assert.AreSame(near, launcher.Target, "가장 가까운 운석 고정");
            Assert.AreSame(near, Missile.Active[0].Target);

            Metric.Log($"미사일 발사 조건: 표적 없음 5초 0발(타이머 장전 상태 유지), 사거리 {range}m 밖 5초 0발, 사거리 안 두 운석 중 가까운 쪽({Vector3.Distance(launcher.MuzzleWorldPosition, near.transform.position):F2}m, 먼 쪽 {Vector3.Distance(launcher.MuzzleWorldPosition, far.transform.position):F2}m)으로 1발 발사");
        }

        [Test]
        public void Launch_AimsTheTubesAndTheMissileAtTheTarget()
        {
            world = TestWorld.Create(c => { c.meteors[2].health = 1e9f; c.meteors[2].fallSpeed = 0f; });
            MissileLauncher launcher = PoweredLauncher();
            Meteor meteor = MeteorAt(launcher, MeteorSize.Large, 45f, -25f);

            launcher.Tick(0.02f);
            Missile missile = Missile.Active[0];
            // 에셋 연결 4단계: 미사일은 미사일 소켓(첫 발은 Socket_Missile_01)의 위치에서 소켓의 transform.forward 로 나간다.
            // 소켓은 발사 장치 축에서 최대 0.9m 비껴 있어 소켓에서 본 표적 방향과는 시차만큼(45m 거리에서 약 1도) 다르다 - 유도가 이어서 맞춘다.
            Transform socket = launcher.Sockets[0];
            float launchAngle = Vector3.Angle(missile.Direction, socket.forward);
            float startError = Vector3.Distance(missile.transform.position, socket.position);
            float parallax = Vector3.Angle(missile.Direction, (meteor.transform.position - missile.transform.position).normalized);
            float headAngle = Vector3.Angle(launcher.AimForward, (meteor.transform.position - launcher.AimPivotPosition).normalized);
            Assert.Less(launchAngle, 0.01f, "발사 방향 = 소켓의 앞쪽(transform.forward)");
            Assert.Less(startError, 1e-3f, "발사 위치 = 소켓 위치");
            Assert.Less(parallax, 2f, "소켓에서 본 표적 방향과의 시차는 몇 도 안쪽");
            Assert.Less(headAngle, 0.5f, "발사 장치가 표적을 향한다");
            Assert.AreEqual(world.Config.missileLauncher.missileSpeed, missile.Speed);
            Assert.AreEqual(world.Config.missileLauncher.damage, missile.Damage);
            Metric.Log($"미사일 발사 방향: 소켓 앞쪽과 발사 방향 각도 {launchAngle:F5}도, 소켓 위치 오차 {startError:F5}m, 소켓에서 본 표적 방향과의 시차 {parallax:F3}도, 발사 장치(Yaw/Pitch 노드) 방향 오차 {headAngle:F4}도, 속도 {missile.Speed}m/s, 피해 {missile.Damage}");
        }

        // ── 표적을 잃으면 ───────────────────────────────────────

        [Test]
        public void WhenTheTargetDisappears_TheMissileFliesStraight_UntilItsLifetimeEnds()
        {
            world = TestWorld.Create(c => { c.meteors[0].health = 1e5f; c.meteors[0].fallSpeed = 0f; });
            MissileLauncher launcher = PoweredLauncher();
            Meteor meteor = MeteorAt(launcher, MeteorSize.Small, 60f, 10f);
            // 표적보다 먼 곳(사거리 안)에 다른 운석을 하나 더 둔다: 표적을 잃어도 미사일은 재조준하지 않는다
            Meteor decoy = MeteorAt(launcher, MeteorSize.Small, 70f, -30f);
            launcher.Tick(0.02f);
            Missile missile = Missile.Active[0];
            Assert.AreSame(meteor, missile.Target);
            Assert.IsTrue(missile.IsTracking);

            const float dt = 1f / 60f;
            for (int i = 0; i < 5; i++) missile.Step(dt);
            Assert.AreEqual(MissileOutcome.Flying, missile.Outcome);
            Assert.IsTrue(missile.IsTracking, "표적이 살아 있는 동안은 쫓는다");

            meteor.TakeDamage(1e9f); // 표적이 격추된다
            Assert.IsFalse(meteor.IsAlive);
            Vector3 straight = missile.Direction;
            Vector3 position = missile.transform.position;
            float speed = world.Config.missileLauncher.missileSpeed;
            int frames = 5;
            while (missile.Outcome == MissileOutcome.Flying && frames < 1000)
            {
                missile.Step(dt);
                frames++;
                if (missile.Outcome != MissileOutcome.Flying) break;
                Assert.IsFalse(missile.IsTracking, "표적을 잃었다");
                position += straight * (speed * dt);
                Assert.AreEqual(straight, missile.Direction, "표적이 사라진 뒤에는 방향이 바뀌지 않는다(직진)");
                Assert.That(Vector3.Distance(position, missile.transform.position), Is.LessThan(1e-3f), "마지막 방향으로 일정한 속도로 직진");
            }

            float lifetime = world.Config.missileLauncher.missileLifetime;
            Assert.AreEqual(MissileOutcome.Expired, missile.Outcome, "수명이 끝나면 사라진다");
            Assert.AreEqual(lifetime, missile.Age, 2f * dt);
            Assert.AreEqual(0, Missile.Active.Count);
            Assert.AreEqual(1e5f, decoy.Health, "다른 운석은 재조준 대상이 아니다(피해 없음)");
            Assert.IsTrue(decoy.IsAlive);
            Metric.Log($"미사일 표적 소실: 표적 격추 후 방향 변화 0 (직진), {frames}프레임({missile.Age:F4}초, 수명 {lifetime}초)에 소멸, 다른 운석 재조준 없음(체력 {decoy.Health})");
        }

        [Test]
        public void ABigFrameStep_DoesNotTunnelThroughTheTarget()
        {
            world = TestWorld.Create(c => { c.meteors[0].health = 1e5f; c.meteors[0].fallSpeed = 0f; });
            MissileLauncher launcher = PoweredLauncher();
            Meteor meteor = MeteorAt(launcher, MeteorSize.Small, 30f);
            launcher.Tick(0.02f);
            Missile missile = Missile.Active[0];
            Vector3 muzzle = missile.transform.position;
            float distance = Vector3.Distance(muzzle, meteor.transform.position);
            float speed = world.Config.missileLauncher.missileSpeed;
            float radius = meteor.Settings.visualRadius + world.Config.missileLauncher.hitMargin;

            // 한 프레임이 1초: 미사일이 70m 를 한 걸음에 간다. 표적은 30m 앞이라 끝 위치(70m 앞)는 표적에서 40m 지나 있다.
            float stepEndToTarget = Mathf.Abs(speed * 1f - distance);
            Assert.Greater(stepEndToTarget, radius * 10f, "구성: 끝 위치만 보면 크게 빗나간 것으로 보인다");
            missile.Step(1f);

            Assert.AreEqual(MissileOutcome.Hit, missile.Outcome, "이동 구간(선분)으로 판정하므로 뚫고 지나가지 않는다");
            Assert.AreEqual(1, missile.Steps);
            Assert.AreEqual(distance - radius, Vector3.Distance(muzzle, missile.HitPoint), 0.01f, "명중점 = 표적 구에 처음 닿는 지점");
            Assert.AreEqual(300f, 1e5f - meteor.Health, 1e-3f);
            Metric.Log($"미사일 큰 프레임: 프레임 1초(미사일 {speed}m 이동), 표적까지 {distance:F3}m 라 끝 위치는 표적 중심에서 {stepEndToTarget:F3}m 지난 곳 -> 한 번의 Step 으로 명중, 명중점은 발사 위치에서 {Vector3.Distance(muzzle, missile.HitPoint):F4}m (기대 {distance - radius:F4}m = 거리 - 판정 반경 {radius}m), 피해 {1e5f - meteor.Health}");
        }

        // ── 한 프레임에 표적이 판정 반경보다 멀리 가로질러 가는 경우: 표적도 움직이므로 '상대 선분'으로 판정한다 ───────────

        /// <summary>
        /// 미사일은 m0 에서 f 방향으로 일정 속도 직진하고(유도 회전 0), 표적은 f 와 수직인 r 방향으로 일정 속도 targetSpeed 로 움직여 시각 crossAt 에 미사일 경로를 가로지른다.
        /// 그 시각에 두 점이 같은 곳에 오도록 표적 시작 위치를 정했다 (표적은 시각 0 에 경로 옆 -targetSpeed x crossAt, 경로 위 거리 speed x crossAt 앞).
        /// 월드 좌표 6100m 근처에 둔다 (실제 좌표 크기의 float 반올림을 같이 겪는다).
        /// </summary>
        sealed class CrossingScene
        {
            public Missile Missile;
            public Meteor Meteor;
            public Vector3 M0, F, R, T0;
            public float Speed, TargetSpeed, Radius;

            public Vector3 MissileAt(float t) => M0 + F * (Speed * t);
            public Vector3 TargetAt(float t) => T0 + R * (TargetSpeed * t);
        }

        CrossingScene MakeCrossing(float crossAt, float targetSpeed)
        {
            world?.Dispose();
            world = TestWorld.Create(c =>
            {
                c.meteors[0].health = 1e5f;
                c.meteors[0].fallSpeed = 0f;
                c.missileLauncher.turnSpeedDeg = 0f; // 유도 없음: 방향이 바뀌지 않아 기하를 닫힌 식으로 쓸 수 있다
            });
            MissileLauncherConfig cfg = world.Config.missileLauncher;
            var s = new CrossingScene
            {
                M0 = world.SurfacePoint(Vector3.up) + Vector3.up * 100f,
                F = Vector3.forward,
                R = Vector3.right,
                Speed = cfg.missileSpeed,
                TargetSpeed = targetSpeed,
            };
            s.T0 = s.M0 + s.F * (s.Speed * crossAt) - s.R * (targetSpeed * crossAt);
            s.Meteor = world.SpawnMeteor(MeteorSize.Small, s.T0);
            s.Radius = s.Meteor.Settings.visualRadius + cfg.hitMargin;

            GameObject go = Object.Instantiate(world.Catalog.missilePrefab, s.M0, Quaternion.LookRotation(s.F));
            world.Track(go);
            s.Missile = go.GetComponent<Missile>();
            s.Missile.Init(s.Meteor, s.F, cfg); // 지난 표적 위치 = T0
            return s;
        }

        /// <summary>
        /// 시각 frameStart 에서 dt 짧은 프레임 하나를 진행하고(표적을 프레임 끝 위치로 옮긴 뒤 Step), 그 프레임 안(시각 crossAt)에 미사일 경로를 가로지르는 표적을 상대 선분 판정으로 맞혔는지 단정한다.
        /// staleSample 은 '지난 Step 의 표적 위치를 갱신하지 않는' 잘못된 구현이 상대 선분의 시작으로 쓸 낡은 표적 위치다 (없으면 null).
        /// 돌려주는 값은 (명중 비율, 프레임 끝 표적 중심과 명중점의 거리).
        /// </summary>
        (float fraction, float hitToEndTarget) StepAndAssertRelativeHit(CrossingScene s, float frameStart, float dt, float crossAt, Vector3? staleSample)
        {
            float radius = s.Radius;
            Vector3 m0 = s.MissileAt(frameStart), m1 = s.MissileAt(frameStart + dt);
            Vector3 a0 = s.TargetAt(frameStart), a1 = s.TargetAt(frameStart + dt);

            // 구성: 끝점 표본으로는 놓치는 장면이다. 프레임 시작 표본, 프레임 끝 표본의 미사일-표적 거리가 판정 반경보다 훨씬 멀고,
            // 표적의 프레임 끝 위치를 '시작 위치'로도 쓰는 잘못된 구현(상대 선분 시작 = 미사일 시작 - 지금 표적)도, 낡은 표적 표본을 쓰는 잘못된 구현도 놓친다.
            Assert.Greater(Vector3.Distance(m0, a0), radius * 10f, "구성: 프레임 시작 표본은 판정 반경보다 훨씬 멀다");
            Assert.Greater(Vector3.Distance(m1, a1), radius * 10f, "구성: 프레임 끝 표본도 훨씬 멀다 -> 끝점 표본만으로는 명중을 알 수 없다");
            Assert.Greater(PointToSegment(a1, m0, m1), radius * 3f, "구성: 표적의 지금 위치를 상대 선분의 시작에도 쓰면(지난 표적 위치를 안 쓰면) 놓친다");
            if (staleSample.HasValue)
            {
                Assert.Greater(PointToSegment(Vector3.zero, m0 - staleSample.Value, m1 - a1), radius * 3f, "구성: 지난 Step 의 표적 위치를 갱신하지 않고 낡은 값을 쓰면 놓친다");
            }

            s.Meteor.transform.position = a1;
            int stepsBefore = s.Missile.Steps;
            s.Missile.Step(dt);

            Assert.AreEqual(stepsBefore + 1, s.Missile.Steps);
            Assert.AreEqual(MissileOutcome.Hit, s.Missile.Outcome, "표적이 프레임 중간에 경로를 가로질렀다: 상대 선분 판정이면 명중한다");

            // 닫힌 식: 상대 속도 = 미사일 속도 f 성분 + 표적 속도 -r 성분 이라 크기 sqrt(v² + u²). 상대 위치는 경로를 가로지르는 시각 crossAt 에 원점을 지나고,
            // 그보다 판정 반경 / 상대 속력 초 전에 구(반경 radius)에 처음 닿는다.
            float relativeSpeed = Mathf.Sqrt(s.Speed * s.Speed + s.TargetSpeed * s.TargetSpeed);
            float expectedFraction = (crossAt - frameStart) / dt - radius / (relativeSpeed * dt);
            float travelled = Vector3.Distance(m0, s.Missile.HitPoint);
            Assert.AreEqual(s.Speed * dt * expectedFraction, travelled, 5e-3f, $"명중점은 프레임 시작 위치에서 {s.Speed * dt * expectedFraction:F4}m (닫힌 식)");
            float fraction = travelled / (s.Speed * dt);

            // 명중점과 '프레임 안에서 보간한 표적 중심'의 거리 = 판정 반경
            float radiusError = Mathf.Abs(Vector3.Distance(s.Missile.HitPoint, Vector3.Lerp(a0, a1, fraction)) - radius);
            Assert.Less(radiusError, 5e-3f, "명중점은 그 시각의 표적 중심에서 정확히 판정 반경만큼 떨어져 있다");

            // 프레임 끝 표적 중심과의 거리는 판정 반경과 전혀 다르다: 끝 위치의 표적으로는 이 명중을 설명할 수 없다
            float hitToEndTarget = Vector3.Distance(s.Missile.HitPoint, a1);
            Assert.Greater(hitToEndTarget, radius * 3f);
            Assert.AreEqual(s.Missile.Damage, 1e5f - s.Meteor.Health, 1e-3f, "명중 피해");
            return (fraction, hitToEndTarget);
        }

        [TestCase(1f)]
        [TestCase(0.5f)]
        public void ATargetCrossingTheFlightPathInOneFrame_IsHitOnTheRelativeSegment_WhereTheEndPointsAloneWouldMiss(float dt)
        {
            const float targetSpeed = 40f;
            CrossingScene s = MakeCrossing(dt * 0.5f, targetSpeed); // 프레임 한가운데에서 경로를 가로지른다 (프레임 동안 표적이 옆으로 targetSpeed x dt 움직인다)
            Assert.Greater(targetSpeed * dt, s.Radius * 5f, "구성: 한 프레임에 표적이 판정 반경의 5배 넘게 움직인다");

            (float fraction, float hitToEndTarget) = StepAndAssertRelativeHit(s, 0f, dt, dt * 0.5f, null);
            Assert.AreEqual(1, s.Missile.Steps, "Step 한 번으로 명중");
            Metric.Log($"미사일 상대 선분 명중(프레임 {dt}초, 미사일 {s.Speed}m/s 직진, 표적 {targetSpeed}m/s 로 경로를 가로지름, 판정 반경 {s.Radius}m): 프레임 시작 거리 {Vector3.Distance(s.M0, s.T0):F2}m·끝 거리 {Vector3.Distance(s.MissileAt(dt), s.TargetAt(dt)):F2}m (끝점 표본만 쓰면 놓침) -> 한 번의 Step 으로 명중, 명중 비율 {fraction:F5}, 명중점은 프레임 시작 위치에서 {Vector3.Distance(s.M0, s.Missile.HitPoint):F4}m, 프레임 끝 표적 중심과 {hitToEndTarget:F2}m, 보간한 표적 중심과 판정 반경의 차이 < 5E-03m, 피해 {s.Missile.Damage}");
        }

        [Test]
        public void TheLastTargetSample_IsRefreshedEveryStep_SoASecondFrameIsJudgedAgainstTheFirstFramesEnd()
        {
            // 두 프레임(각 0.5초): 첫 프레임은 접촉 없음, 두 번째 프레임 한가운데에서 표적이 경로를 가로지른다.
            // 지난 Step 의 표적 위치를 갱신하지 않으면(발사 순간 값을 계속 쓰면) 두 번째 프레임의 상대 선분이 틀려 놓친다.
            const float dt = 0.5f, targetSpeed = 40f;
            CrossingScene s = MakeCrossing(1.5f * dt, targetSpeed);
            Vector3 launchSample = s.Meteor.transform.position; // 발사(Init) 순간의 표적 위치
            Assert.AreEqual(launchSample, s.Missile.LastTargetSample, "Init: 지난 표적 위치 = 발사 순간의 표적 위치");

            // 첫 프레임
            s.Meteor.transform.position = s.TargetAt(dt);
            s.Missile.Step(dt);
            Assert.AreEqual(MissileOutcome.Flying, s.Missile.Outcome, "첫 프레임에는 접촉이 없다");
            Assert.Greater(s.Missile.ClosestApproach, s.Radius * 10f, "첫 프레임의 최근접 거리는 판정 반경보다 훨씬 멀다");
            Assert.AreEqual(s.Meteor.transform.position, s.Missile.LastTargetSample, "Step 이 끝나면 지난 표적 위치가 이 프레임 끝의 표적 위치로 갱신된다");
            Assert.AreNotEqual(launchSample, s.Missile.LastTargetSample, "발사 순간 값이 그대로 남지 않았다");
            float firstFrameClosest = s.Missile.ClosestApproach;
            Assert.AreEqual(1, s.Missile.Steps);

            // 두 번째 프레임
            (float fraction, float hitToEndTarget) = StepAndAssertRelativeHit(s, dt, dt, 1.5f * dt, launchSample);
            Assert.AreEqual(2, s.Missile.Steps, "두 번째 Step 에서 명중");
            Metric.Log($"미사일 표적 표본 갱신(프레임 {dt}초 두 번, 표적 {targetSpeed}m/s): 첫 프레임 최근접 {firstFrameClosest:F2}m 접촉 없음·지난 표적 위치가 프레임 끝 위치로 갱신, 두 번째 프레임에서 경로를 가로지르는 표적에 명중(명중 비율 {fraction:F5}, 프레임 끝 표적 중심과 {hitToEndTarget:F2}m), 발사 순간 표본을 계속 쓰면 놓치는 구성(상대 선분의 최근접 7.07m > 판정 반경의 3배)");
        }

        // ── 실행 순서 / 실제 Update 루프 ────────────────────────

        [Test]
        public void TheMissileAndItsLauncher_RunAfterTheMeteors_InTheUpdateOrder()
        {
            int OrderOf(System.Type type)
            {
                var attributes = (DefaultExecutionOrder[])type.GetCustomAttributes(typeof(DefaultExecutionOrder), false);
                return attributes.Length > 0 ? attributes[0].order : 0;
            }
            int meteor = OrderOf(typeof(Meteor)), launcher = OrderOf(typeof(MissileLauncher)), missile = OrderOf(typeof(Missile));
            Assert.Greater(launcher, meteor, "발사대는 운석이 움직인 뒤에 표적 위치를 읽는다");
            Assert.Greater(missile, launcher, "미사일은 발사대가 만든 뒤 프레임에서, 운석이 움직인 뒤에 Step 한다");
            Metric.Log($"Update 실행 순서: Meteor {meteor} < MissileLauncher {launcher} < Missile {missile}");
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator RealUpdateLoop_ALauncherShootsDownAFallingMeteor_AndTheMissileReadsTheTargetAfterItMoved()
        {
            // 위 테스트들은 Tick/Step/Advance 를 손으로 부른다. 이 테스트는 실제 Unity Update 루프(60fps 로 맞춘 가변 Time.deltaTime)에서:
            // 발사대가 사거리 안 소형 낙하 운석에 쏘고(Update), 미사일이 날아(Update) 격추하는가,
            // 그리고 미사일의 Step 이 읽는 표적 위치가 매 프레임 '운석이 이미 움직인 뒤'의 같은 시점 값인가(LastTargetSample == 운석 위치)를 본다.
            world = TestWorld.Create();
            world.LimitFrameRate(60);
            world.Planet.RotationSpeedDeg = 0f; // 지표가 도는 효과를 빼고 순서만 본다
            MissileLauncher launcher = PoweredLauncher();
            yield return null;
            yield return null; // 첫 프레임들(길 수 있다)은 건너뛴다

            float dx = 20f;
            Meteor meteor = MeteorAt(launcher, MeteorSize.Small, Mathf.Sqrt(85f * 85f - dx * dx), dx); // 사거리 구에 막 들어온 소형 운석 (45m/s 로 낙하)
            Assert.Less(Vector3.Distance(launcher.MuzzleWorldPosition, meteor.transform.position), world.Config.missileLauncher.range, "구성: 사거리 안");

            Missile missile = null;
            bool missileSeen = false;
            int frames = 0, lastSteps = 0, checkedFrames = 0;
            var staleFrames = new List<int>();
            float simTime = 0f, maxDt = 0f, started = Time.realtimeSinceStartup;
            while (meteor.IsAlive && simTime < 10f && Time.realtimeSinceStartup - started < 60f)
            {
                yield return null;
                frames++;
                simTime += Time.deltaTime;
                maxDt = Mathf.Max(maxDt, Time.deltaTime);
                if (!missileSeen && Missile.Active.Count > 0)
                {
                    missile = Missile.Active[0];
                    missileSeen = true;
                }
                if (missileSeen && meteor.IsAlive && missile.Outcome == MissileOutcome.Flying && missile.Steps != lastSteps)
                {
                    // 이 프레임에 Step 이 불렸고 아직 맞히지 못했다: 지난 표적 위치는 운석이 이번 프레임에 옮겨 간 위치와 정확히 같아야 한다 (한 프레임 전 값이면 순서가 어긋난 것)
                    lastSteps = missile.Steps;
                    checkedFrames++;
                    if (!missile.LastTargetSample.Equals(meteor.transform.position)) staleFrames.Add(frames);
                }
            }

            Assert.IsTrue(missileSeen, "발사대가 미사일을 쐈다");
            Assert.IsFalse(meteor.IsAlive, "운석이 격추됐다");
            Assert.AreEqual(MissileOutcome.Hit, missile.Outcome);
            Assert.AreEqual(1, launcher.MissilesLaunched, "미사일 한 발로 격추 (재장전 3초 안에 끝남)");
            Assert.AreEqual(1, world.Gm.Stats.MeteorsShotDown);
            Assert.AreEqual(0, world.Gm.Stats.MeteorImpacts, "지표에 닿기 전에 격추");
            Assert.AreEqual(0, Missile.Active.Count, "명중한 미사일은 사라졌다");
            Assert.Greater(checkedFrames, 0, "맞히기 전에 Step 이 최소 한 번은 불렸다");
            Assert.AreEqual(0, staleFrames.Count, "미사일이 읽은 표적 위치가 운석 위치보다 한 프레임 낡은 프레임: " + string.Join(",", staleFrames));
            Metric.Log($"실제 Update 루프(60fps 제한, 가변 Time.deltaTime): 소형 운석 45m/s 낙하(옆 {dx}m)를 발사대가 쏴서 {frames}프레임({simTime:F3}초, 최대 프레임 길이 {maxDt * 1000f:F1}ms)에 격추, 미사일 {missile.Steps}번 Step (맞히기 전 {checkedFrames}프레임의 표적 위치 표본이 모두 운석의 같은 프레임 위치와 일치, 어긋난 프레임 {staleFrames.Count}개), 발사 {launcher.MissilesLaunched}발·격추 {world.Gm.Stats.MeteorsShotDown}·충돌 {world.Gm.Stats.MeteorImpacts}");
        }
    }
}
