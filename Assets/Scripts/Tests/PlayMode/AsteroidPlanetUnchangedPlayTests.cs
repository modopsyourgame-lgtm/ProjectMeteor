using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// '행성 위 기존 동작 불변' 차분 검증 (2차 7단계 수정 라운드 11). 실제 게임은 항상 소행성 5개가 켜져 있는데 기존 PlayMode 테스트는 소행성이 없는 세계(TestWorld 기본값)에서만 돈다.
    /// 그래서 같은 시드의 웨이브 운석을 소행성이 없는 세계(A)와 있는 세계(B)에서 생성 고도 8000m 부터 끝까지 똑같은 프레임 순서로 떨어뜨려 비교한다:
    /// 경로가 어느 소행성 구와도 닿지 않는 운석은 끝난 프레임 · 종류(행성 충돌 / 돔 흡수) · 충돌 지점(행성 로컬, float 비트) · 최초 탐지 프레임이 A 와 B 에서 비트 단위로 같아야 한다
    /// (소행성 판정이 float 오차로 엉뚱한 운석을 가로채거나, 돔 판정 · 낙하 위치를 건드리면 여기서 걸린다).
    /// 닿는지 여부는 게임 코드와 독립인 시간 표본(소행성의 해석 궤도 위치와 운석의 직선 낙하 사이 거리)으로 구한다.
    /// 장면: 웨이브 운석(시작 PlayTime 마다 다른 낙하 구역) + 낙하 지점 아래의 보호막 돔 2개(전력 연결) · 포탑 6개 · 레이더(전력 0 소비) - 돔 흡수 · 건물 파괴 · 탐지 전환을 같이 본다.
    /// 소행성을 일부러 스치는 운석(옆 거리 = 접촉 거리 + 5m 부터 -100m 까지)을 섞은 장면에서는 닿는 것은 소행성 충돌로 끝나고 놓치는 것은 여전히 비트 단위로 같다.
    /// 세 번째 테스트는 같은 비교를 [Test] 의 손 루프가 아니라 실제 Update 루프(WaveManager 타이머가 웨이브를 시작, 실행 순서 GameManager -200 -> 행성 -100 -> 소행성 -50 -> 운석 0 -> 탐지 5 -> 돔)에서 한다.
    /// </summary>
    public class AsteroidPlanetUnchangedPlayTests
    {
        const float Dt = 1f / 30f;

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
        }

        // ── 장면 ──────────────────────────────────────────────

        sealed class Extra
        {
            public string Label;
            public MeteorSize Size;
            public Vector3 Spawn;
        }

        sealed class Scene : IDisposable
        {
            public TestWorld World;
            public double StartTime;
            public Meteor[] Meteors;
            public MeteorSize[] Sizes;
            public Vector3[] Spawns;
            public string[] Labels;
            public int WaveMeteors;
            public Building[] Turrets;
            public ShieldGenerator[] Domes;

            public void Dispose() => World.Dispose();
        }

        sealed class Trace
        {
            public int Count;
            public string[] Labels;
            public float[] PlanetDamage;     // 운석 크기별 행성 피해 (설정)
            public double[] Margin;          // 소행성이 있는 세계에서만: 가장 가까이 간 소행성과의 (최소 거리 - 접촉 거리) m
            public int[] EndFrame;
            public string[] Kind;            // Planet / Absorbed / Asteroid / ShotDown
            public Vector3[] LocalPoint;
            public int[] DetectedFrame;
            public float PlanetLife;
            public int MeteorImpacts, MeteorsAbsorbed, AsteroidImpacts, BuildingsDestroyed, MeteorsSpawned;
            public bool[] TurretDestroyed;
            public int[] DomeAbsorbed, DomePierced;
            public float[] DomeHealth;
            public int Frames;
        }

        const double ClearMargin = 1.0;   // 접촉 경계에서 이 이상 떨어진 것만 '닿음/놓침'으로 단정한다 (시간 표본 간격 10ms x 상대 속도 90 m/s = 0.9m)

        static Scene BuildScene(bool asteroids, double startTime, int waves, bool withExtras, List<Extra> plan)
        {
            var scene = new Scene { StartTime = startTime };
            scene.World = TestWorld.Create(Tweak, asteroids: asteroids);
            TestWorld w = scene.World;
            w.SetSky(startTime);

            for (int i = 0; i < waves; i++) w.Gm.Waves.StartWave();
            var meteors = new List<Meteor>(Meteor.Active);
            var sizes = meteors.Select(m => m.Size).ToList();
            var spawns = meteors.Select(m => m.transform.position).ToList();
            var labels = meteors.Select((m, i) => "웨이브 운석 " + i).ToList();
            scene.WaveMeteors = meteors.Count;
            Assert.AreEqual(25 * waves, scene.WaveMeteors, "웨이브마다 25개");

            if (withExtras)
            {
                if (asteroids && plan.Count == 0) plan.AddRange(PlanExtras(w, startTime));
                Assert.Greater(plan.Count, 0, "소행성이 있는 세계에서 먼저 계획해 소행성이 없는 세계가 같은 위치를 쓴다");
                foreach (Extra e in plan)
                {
                    Meteor m = w.SpawnMeteor(e.Size, e.Spawn);
                    meteors.Add(m);
                    sizes.Add(e.Size);
                    spawns.Add(m.transform.position);
                    labels.Add(e.Label);
                }
            }

            PlaceBuildings(w, meteors, out scene.Domes, out scene.Turrets);

            scene.Meteors = meteors.ToArray();
            scene.Sizes = sizes.ToArray();
            scene.Spawns = spawns.ToArray();
            scene.Labels = labels.ToArray();
            return scene;
        }

        /// <summary>두 세계가 같이 쓰는 설정: 웨이브 하나 25개 즉시 생성 · 행성이 죽지 않게 · 돔이 닳지 않게 · 레이더 전력 0</summary>
        static void Tweak(GameConfig c)
        {
            DropZoneTestUtil.ManyMeteors(c);   // 웨이브 하나 25개, 세 크기 모두 첫 웨이브부터, 즉시 생성
            c.planet.maxLife = 1e6f;           // 행성이 도중에 죽어 자전/게임 시계가 멈추지 않게 한다 (생명력 감소는 정확히 비교한다)
            c.shield.maxHp = 1e7f;             // 돔이 닳아 뒤 운석의 흡수/관통이 달라지는 연쇄를 끊는다 (돔은 닿으면 항상 흡수)
            c.shield.radius = 150f;            // 낙하 구역 안의 운석이 실제로 돔에 걸리게 크게
            c.radar.energyConsumption = 0f;    // 전력 연결 없이 효율 100%
        }

        /// <summary>건물: 앞쪽 웨이브 운석의 예상 낙하 지점(행성 로컬) 아래에 돔 2개(전력 연결) · 포탑 6개 · 레이더 1개 (A 와 B 가 같은 시드라 같은 자리)</summary>
        static void PlaceBuildings(TestWorld w, IList<Meteor> meteors, out ShieldGenerator[] domes, out Building[] turrets)
        {
            domes = new[]
            {
                w.SpawnShield(meteors[0].PredictedImpactLocal),
                w.SpawnShield(meteors[1].PredictedImpactLocal),
            };
            Extractor power = w.SpawnExtractor(TestWorld.Dir(40f, 80f), 2, 1);
            foreach (ShieldGenerator dome in domes) Assert.IsTrue(w.Gm.Power.Connect(power, dome));
            turrets = new Building[6];
            for (int i = 0; i < turrets.Length; i++) turrets[i] = w.SpawnTurret(meteors[2 + i].PredictedImpactLocal);
            w.SpawnRadar(meteors[8].PredictedImpactLocal);
            foreach (ShieldGenerator dome in domes) Assert.IsTrue(dome.IsActive, "돔은 전력이 연결돼 켜져 있다");
        }

        /// <summary>
        /// 소행성을 일부러 스치는 운석 25개: 소행성 5개(L1 소 · L2 중 · L3 대 · H1 소 · H2 중) x 옆 거리 = 접촉 거리 + (-100, -5, +5, +12, +60)m.
        /// 소행성이 지나갈 위치에서 옆(운동 방향에 수직인 방위 90/270도)으로 비껴 지나가도록 생성 고도 8000m 에서 정한다 (AsteroidCourse.PassingSpawn).
        /// </summary>
        static List<Extra> PlanExtras(TestWorld w, double startTime)
        {
            var list = new List<Extra>();
            var plan = new[]
            {
                ("L1", MeteorSize.Small), ("L2", MeteorSize.Medium), ("L3", MeteorSize.Large), ("H1", MeteorSize.Small), ("H2", MeteorSize.Medium),
            };
            double[] margins = { -100.0, -5.0, 5.0, 12.0, 60.0 };
            double startDistance = w.Planet.Radius + w.Config.wave.spawnAltitude;
            foreach ((string name, MeteorSize size) in plan)
            {
                Asteroid a = w.AsteroidNamed(name);
                MeteorConfig ms = w.Config.GetMeteor(size);
                double contact = a.Radius + ms.visualRadius;
                for (int k = 0; k < margins.Length; k++)
                {
                    double lateral = contact + margins[k];
                    double target = Math.Sqrt(a.OrbitRadius * a.OrbitRadius + lateral * lateral);
                    double lead = (startDistance - target) / ms.fallSpeed;   // 생성 고도 8000m 에서 출발해 lead 초 뒤 소행성 곁을 지난다
                    double azimuth = (list.Count % 2 == 0) ? 90.0 : 270.0;
                    Vector3 spawn = AsteroidCourse.PassingSpawn(w.Planet.Center, a, ms.fallSpeed, startTime + lead, lead, lateral, azimuth);
                    list.Add(new Extra { Label = $"{name} {size} 옆 {margins[k]:+0.0;-0.0}m", Size = size, Spawn = spawn });
                }
            }
            return list;
        }

        /// <summary>
        /// 운석이 직선으로 낙하하는 동안 소행성 5개 중 가장 가까이 간 접촉 경계까지의 여유 = min(두 중심 거리) - (소행성 반지름 + 운석 반지름). 음수면 닿는다.
        /// 게임 코드와 독립: 운석은 행성 중심으로 곧게 등속 낙하, 소행성은 해석 궤도(ExactCenterAt). 소행성 중심은 항상 행성 중심에서 궤도 반지름만큼이라
        /// 운석이 그 거리 +-(접촉 거리 + 20m) 안에 있는 구간만 step(기본 10ms) 간격으로 훑는다.
        /// </summary>
        static double Margin(TestWorld w, Vector3 spawn, MeteorSize size, double startTime, double step = 0.01)
        {
            MeteorConfig ms = w.Config.GetMeteor(size);
            V3d c = V3d.From(w.Planet.Center);
            V3d offset = V3d.From(spawn) - c;
            double d0 = offset.Length;
            V3d dir = offset * (1.0 / d0);
            double fallSeconds = Math.Max(0.0, (d0 - w.Planet.Radius - ms.visualRadius) / ms.fallSpeed);
            double best = double.MaxValue;
            foreach (Asteroid a in w.Gm.Asteroids)
            {
                double contact = a.Radius + ms.visualRadius;
                double reach = contact + 20.0;
                double orbit = a.OrbitRadius;
                double t0 = Math.Max(0.0, (d0 - (orbit + reach)) / ms.fallSpeed);
                double t1 = Math.Min(fallSeconds, (d0 - (orbit - reach)) / ms.fallSpeed);
                for (double t = t0; t <= t1; t += step)
                {
                    V3d meteor = c + dir * (d0 - ms.fallSpeed * t);
                    double distance = (meteor - OrbitTestUtil.D(a.ExactCenterAt(startTime + t))).Length;
                    best = Math.Min(best, distance - contact);
                }
            }
            return best;
        }

        // ── 한 장면을 끝까지 떨어뜨리기 ───────────────────────────

        /// <summary>
        /// 게임의 프레임 순서대로 모든 운석이 끝날 때까지 진행한다: 게임 시계 + 소행성 이동(StepSky) -> 행성 자전 -> 모든 운석 Advance. 프레임마다 처음 탐지된 프레임을 기록한다.
        /// </summary>
        static Trace Simulate(Scene scene, bool classify)
        {
            TestWorld w = scene.World;
            Planet planet = w.Planet;
            int n = scene.Meteors.Length;
            var t = new Trace
            {
                Count = n,
                Labels = scene.Labels,
                PlanetDamage = scene.Sizes.Select(size => w.Config.GetMeteor(size).planetDamage).ToArray(),
                Margin = new double[n],
                EndFrame = Enumerable.Repeat(-1, n).ToArray(),
                Kind = new string[n],
                LocalPoint = new Vector3[n],
                DetectedFrame = Enumerable.Repeat(-1, n).ToArray(),
            };
            for (int i = 0; i < n; i++) t.Margin[i] = classify ? Margin(w, scene.Spawns[i], scene.Sizes[i], scene.StartTime) : double.NaN;

            var index = new Dictionary<Meteor, int>();
            for (int i = 0; i < n; i++) index[scene.Meteors[i]] = i;
            int frame = 0;
            Action<MeteorEnd> onEnd = e =>
            {
                int i = index[e.Meteor];
                t.EndFrame[i] = frame;
                t.Kind[i] = e.AsteroidImpact ? "Asteroid" : e.Absorbed ? "Absorbed" : e.Impacted ? "Planet" : "ShotDown";
                t.LocalPoint[i] = e.LocalPoint;
            };

            var buffer = new List<Meteor>();
            Meteor.Ended += onEnd;
            try
            {
                while (Meteor.Active.Count > 0 && frame < 40000)
                {
                    w.StepSky(Dt);
                    planet.Rotate(planet.RotationSpeedDeg * Dt);
                    buffer.Clear();
                    buffer.AddRange(Meteor.Active);
                    for (int i = 0; i < buffer.Count; i++) buffer[i].Advance(Dt);
                    for (int i = 0; i < n; i++)
                    {
                        Meteor m = scene.Meteors[i];
                        if (t.DetectedFrame[i] < 0 && t.EndFrame[i] < 0 && m.IsAlive && m.IsDetected) t.DetectedFrame[i] = frame;
                    }
                    frame++;
                }
            }
            finally
            {
                Meteor.Ended -= onEnd;
            }
            Assert.AreEqual(0, Meteor.Active.Count, "모든 운석이 끝나야 한다");
            FinishTrace(t, w, scene.Domes, scene.Turrets, frame);
            return t;
        }

        /// <summary>모든 운석이 끝난 뒤의 세계 전체 상태(행성 생명력 · 카운터 · 건물 · 돔)를 기록한다</summary>
        static void FinishTrace(Trace t, TestWorld w, ShieldGenerator[] domes, Building[] turrets, int frames)
        {
            t.Frames = frames;
            t.PlanetLife = w.Planet.Life;
            t.MeteorImpacts = w.Gm.Stats.MeteorImpacts;
            t.MeteorsAbsorbed = w.Gm.Stats.MeteorsAbsorbed;
            t.AsteroidImpacts = w.Gm.Stats.AsteroidImpacts;
            t.BuildingsDestroyed = w.Gm.Stats.BuildingsDestroyed;
            t.MeteorsSpawned = w.Gm.Stats.MeteorsSpawned;
            t.TurretDestroyed = turrets.Select(b => b.IsDestroyed).ToArray();
            t.DomeAbsorbed = domes.Select(d => d.AbsorbedCount).ToArray();
            t.DomePierced = domes.Select(d => d.PiercedCount).ToArray();
            t.DomeHealth = domes.Select(d => d.Health).ToArray();
        }

        /// <summary>닿는 운석이 하나도 없는 장면에서 두 세계의 세계 전체 상태가 비트 단위로 같지 않은 곳을 mismatches 에 더한다</summary>
        static void CompareWorldState(Trace a, Trace b, List<string> mismatches)
        {
            if (!SameBits(a.PlanetLife, b.PlanetLife)) mismatches.Add($"행성 생명력 {a.PlanetLife} / {b.PlanetLife}");
            if (a.MeteorImpacts != b.MeteorImpacts) mismatches.Add($"행성 충돌 수 {a.MeteorImpacts} / {b.MeteorImpacts}");
            if (a.MeteorsAbsorbed != b.MeteorsAbsorbed) mismatches.Add($"돔 흡수 수 {a.MeteorsAbsorbed} / {b.MeteorsAbsorbed}");
            if (a.BuildingsDestroyed != b.BuildingsDestroyed) mismatches.Add($"파괴된 건물 수 {a.BuildingsDestroyed} / {b.BuildingsDestroyed}");
            if (a.MeteorsSpawned != b.MeteorsSpawned) mismatches.Add($"생성된 운석 수 {a.MeteorsSpawned} / {b.MeteorsSpawned}");
            if (!a.TurretDestroyed.SequenceEqual(b.TurretDestroyed)) mismatches.Add("포탑 파괴 여부가 다르다");
            if (!a.DomeAbsorbed.SequenceEqual(b.DomeAbsorbed) || !a.DomePierced.SequenceEqual(b.DomePierced)) mismatches.Add("돔 흡수/관통 수가 다르다");
            for (int k = 0; k < a.DomeHealth.Length; k++)
            {
                if (!SameBits(a.DomeHealth[k], b.DomeHealth[k])) mismatches.Add($"돔 {k} 체력 {a.DomeHealth[k]} / {b.DomeHealth[k]}");
            }
            if (b.AsteroidImpacts != 0) mismatches.Add($"소행성 충돌 {b.AsteroidImpacts}건 - 소행성에 닿지 않는 장면이어야 한다");
        }

        static bool SameBits(float a, float b) => BitConverter.SingleToInt32Bits(a) == BitConverter.SingleToInt32Bits(b);

        static bool SameBits(Vector3 a, Vector3 b) => SameBits(a.x, b.x) && SameBits(a.y, b.y) && SameBits(a.z, b.z);

        /// <summary>한 운석의 결과가 두 세계에서 비트 단위로 같지 않은 곳을 모아 돌려준다 (같으면 빈 문자열)</summary>
        static string Difference(string label, Trace a, Trace b, int i)
        {
            var parts = new List<string>();
            if (a.EndFrame[i] != b.EndFrame[i]) parts.Add($"끝난 프레임 {a.EndFrame[i]} / {b.EndFrame[i]}");
            if (a.Kind[i] != b.Kind[i]) parts.Add($"종류 {a.Kind[i]} / {b.Kind[i]}");
            if (!SameBits(a.LocalPoint[i], b.LocalPoint[i])) parts.Add($"충돌 지점 {a.LocalPoint[i].ToString("F6")} / {b.LocalPoint[i].ToString("F6")}");
            if (a.DetectedFrame[i] != b.DetectedFrame[i]) parts.Add($"최초 탐지 프레임 {a.DetectedFrame[i]} / {b.DetectedFrame[i]}");
            return parts.Count == 0 ? string.Empty : label + ": " + string.Join(", ", parts) + " (소행성 없음 / 있음)";
        }

        static double cachedStart = double.NaN, cachedMargin;
        static int cachedCandidates;

        /// <summary>
        /// 웨이브 운석 50개(웨이브 2회)가 소행성 5개 곁을 가장 아슬아슬하게 '닿지 않고' 지나가는 시작 PlayTime 을 찾는다: 후보 0~1485초(15초 간격 100개)마다 같은 시드의 웨이브를 만들어
        /// 운석별 소행성과의 최소 여유를 거칠게(0.1초 간격) 구하고, 여유 20m 초과인 후보 중 가장 작은 것부터 촘촘히(10ms) 다시 확인해 모든 운석이 1m 넘게 비껴가는 첫 후보를 고른다.
        /// (결정적 계산이라 매번 같은 값이다. 한 번 구해 둔다.)
        /// </summary>
        static double FindClosestCallStart(out double fineMargin, out int candidates)
        {
            if (!double.IsNaN(cachedStart))
            {
                fineMargin = cachedMargin;
                candidates = cachedCandidates;
                return cachedStart;
            }
            var scored = new List<KeyValuePair<double, double>>();   // 시작 시각 -> 거친 최소 여유
            for (double start = 0.0; start < 1500.0; start += 15.0)
            {
                using (Scene s = BuildScene(true, start, 2, false, null))
                {
                    double worst = double.MaxValue;
                    for (int i = 0; i < s.Meteors.Length; i++) worst = Math.Min(worst, Margin(s.World, s.Spawns[i], s.Sizes[i], start, 0.1));
                    scored.Add(new KeyValuePair<double, double>(start, worst));
                }
            }
            foreach (KeyValuePair<double, double> candidate in scored.Where(c => c.Value > 20.0).OrderBy(c => c.Value))
            {
                using (Scene s = BuildScene(true, candidate.Key, 2, false, null))
                {
                    double worst = double.MaxValue;
                    for (int i = 0; i < s.Meteors.Length; i++) worst = Math.Min(worst, Margin(s.World, s.Spawns[i], s.Sizes[i], candidate.Key));
                    if (worst > ClearMargin)
                    {
                        cachedStart = candidate.Key;
                        cachedMargin = worst;
                        cachedCandidates = scored.Count;
                        fineMargin = worst;
                        candidates = scored.Count;
                        return cachedStart;
                    }
                }
            }
            fineMargin = double.NaN;
            candidates = scored.Count;
            Assert.Fail("웨이브 운석이 소행성에 닿지 않고 지나가는 시작 시각을 후보 " + scored.Count + "개에서 찾지 못했다");
            return 0.0;
        }

        // ── 두 세계 비교 ───────────────────────────────────────

        sealed class Summary
        {
            public int ClearHits, ClearMisses, Ambiguous, NearMisses;
            public int HitsThatReachedThePlanetInA, HitsThatWereAbsorbedInA;
            public float DamageNotDealt;
            public double NearestMissMargin = double.MaxValue;
            public double MinMargin = double.MaxValue;
        }

        /// <summary>
        /// 소행성이 없는 세계(a)와 있는 세계(b)의 결과를 비교한다. 소행성 세계의 시간 표본 여유(b.Margin)로 운석을 가른다:
        /// 닿는 코스는 소행성 충돌로 끝나야 하고(없는 세계에서는 아니어야 한다), 놓치는 코스는 끝난 프레임 · 종류 · 충돌 지점(float 비트) · 최초 탐지 프레임이 비트 단위로 같아야 한다.
        /// 닿는 운석이 하나도 없으면 세계 전체 상태(행성 생명력 · 카운터 · 건물 · 돔)도 비트 단위로 같아야 하고, 있으면 가로채인 운석이 한 일만큼만 다르다.
        /// </summary>
        static Summary CompareTraces(Trace a, Trace b, List<string> mismatches)
        {
            var s = new Summary();
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++)
            {
                string label = b.Labels[i];
                double margin = b.Margin[i];
                s.MinMargin = Math.Min(s.MinMargin, margin);
                if (margin < -ClearMargin)
                {
                    s.ClearHits++;
                    if (b.Kind[i] != "Asteroid") mismatches.Add($"{label}: 소행성에 {-margin:F2}m 파고드는 코스인데 게임은 {b.Kind[i]} 로 끝났다 (소행성이 있는 세계)");
                    if (a.Kind[i] == "Asteroid") mismatches.Add($"{label}: 소행성이 없는 세계에서 소행성 충돌로 끝났다");
                    if (a.Kind[i] == "Planet")
                    {
                        s.HitsThatReachedThePlanetInA++;
                        s.DamageNotDealt += a.PlanetDamage[i];
                    }
                    else if (a.Kind[i] == "Absorbed")
                    {
                        s.HitsThatWereAbsorbedInA++;
                    }
                }
                else if (margin > ClearMargin)
                {
                    s.ClearMisses++;
                    if (margin < 50.0)
                    {
                        s.NearMisses++;
                        s.NearestMissMargin = Math.Min(s.NearestMissMargin, margin);
                    }
                    if (b.Kind[i] == "Asteroid") mismatches.Add($"{label}: 소행성과 {margin:F2}m 비껴 지나가는 코스인데 게임은 소행성 충돌로 끝났다");
                    string d = Difference(label, a, b, i);
                    if (d.Length > 0) mismatches.Add(d);
                }
                else
                {
                    s.Ambiguous++;
                    mismatches.Add($"{label}: 접촉 경계에서 {margin:F2}m 라 닿음/놓침을 단정할 수 없다 (장면 계획을 고칠 것)");
                }
            }

            if (s.ClearHits == 0 && s.Ambiguous == 0)
            {
                CompareWorldState(a, b, mismatches);
            }
            else
            {
                // 소행성이 가로챈 만큼만 다르다: B 의 소행성 충돌 수 = 닿는 코스 수, 행성 충돌 수 · 흡수 수 · 행성 생명력은 A 에서 그 운석들이 한 일만큼 차이
                if (b.AsteroidImpacts != s.ClearHits) mismatches.Add($"소행성 충돌 카운터 {b.AsteroidImpacts} / 소행성에 닿는 코스 {s.ClearHits}개");
                if (a.AsteroidImpacts != 0) mismatches.Add($"소행성이 없는 세계의 소행성 충돌 카운터 {a.AsteroidImpacts}");
                if (b.MeteorImpacts != a.MeteorImpacts - s.HitsThatReachedThePlanetInA) mismatches.Add($"행성 충돌 수 {a.MeteorImpacts} -> {b.MeteorImpacts} (가로채인 {s.HitsThatReachedThePlanetInA}개만큼 적어야 한다)");
                if (b.MeteorsAbsorbed != a.MeteorsAbsorbed - s.HitsThatWereAbsorbedInA) mismatches.Add($"돔 흡수 수 {a.MeteorsAbsorbed} -> {b.MeteorsAbsorbed} (가로채인 {s.HitsThatWereAbsorbedInA}개만큼 적어야 한다)");
                if (Math.Abs((a.PlanetLife + s.DamageNotDealt) - b.PlanetLife) > 0.01f) mismatches.Add($"행성 생명력 {a.PlanetLife} -> {b.PlanetLife} (가로채인 운석의 행성 피해 합 {s.DamageNotDealt} 만큼 덜 깎여야 한다)");
            }
            return s;
        }

        // ── 테스트 ───────────────────────────────────────────

        [Test]
        public void WhenNoMeteorMeetsAnAsteroid_EveryEndOfTheFallIsBitIdenticalWithAndWithoutAsteroids()
        {
            double start = FindClosestCallStart(out double searchMargin, out int candidates);

            Trace b, a;
            using (Scene scene = BuildScene(true, start, 2, false, null))
            {
                b = Simulate(scene, true);
            }
            using (Scene scene = BuildScene(false, start, 2, false, null))
            {
                Assert.AreEqual(0, scene.World.Gm.Asteroids.Count, "A: 소행성이 없는 세계");
                Assert.AreEqual(0, Asteroid.Active.Count);
                a = Simulate(scene, false);
            }

            var mismatches = new List<string>();
            Summary s = CompareTraces(a, b, mismatches);
            Assert.That(a.Frames, Is.EqualTo(b.Frames), "모든 운석이 끝난 프레임 수");
            Assert.AreEqual(0, s.ClearHits, "이 장면은 소행성에 닿는 운석이 없다");
            Assert.AreEqual(0, s.Ambiguous);
            Assert.AreEqual(0, b.AsteroidImpacts, "소행성에 닿지 않는 장면이다");
            Assert.IsEmpty(mismatches, string.Join("\n", mismatches));

            // 장면이 의미 있는가: 돔 흡수 · 행성 충돌 · 건물 파괴 · 탐지가 실제로 일어났다
            Assert.Greater(a.MeteorImpacts, 5, "행성에 닿은 운석");
            Assert.Greater(a.MeteorsAbsorbed, 0, "돔이 막은 운석");
            Assert.Greater(a.BuildingsDestroyed, 0, "파괴된 건물");
            int detected = a.DetectedFrame.Count(f => f >= 0);
            Assert.Greater(detected, 20, "낙하 중 탐지된 운석");
            Assert.Greater(s.MinMargin, ClearMargin);
            int planetEnds = a.Kind.Count(k => k == "Planet");
            Metric.Log($"소행성 5개 있는/없는 세계의 낙하 비교(닿는 운석 없음): 시작 PlayTime {start}초, 웨이브 운석 {a.Count}개(생성 고도 8000m 에서 끝까지, 프레임 1/30초 {a.Frames}프레임), 소행성 5개와의 최소 여유 {s.MinMargin:F2}m(독립 시간 표본: 닿는 운석 0개; 시작 시각 후보 {candidates}개 중 닿지 않으면서 가장 아슬아슬한 장면, 탐색 때 잰 값 {searchMargin:F2}m) -> " +
                       $"끝난 프레임 · 종류 · 충돌 지점(float 비트) · 최초 탐지 프레임 {a.Count}개 전부 일치(불일치 {mismatches.Count}), 행성 생명력 {a.PlanetLife} 일치, 행성 충돌 {a.MeteorImpacts}({planetEnds}개 지점 비교) · 돔 흡수 {a.MeteorsAbsorbed} · 파괴된 건물 {a.BuildingsDestroyed} · 돔 체력 {string.Join("/", a.DomeHealth)} 일치, 탐지된 운석 {detected}개, 소행성 충돌 {b.AsteroidImpacts}");
        }

        [Test]
        public void MeteorsThatMissEveryAsteroid_StillEndExactlyAsBefore_WhileTheOnesThatMeetOneEndOnIt()
        {
            double start = FindClosestCallStart(out _, out _);
            var plan = new List<Extra>();

            Trace b, a;
            using (Scene scene = BuildScene(true, start, 1, true, plan))
            {
                b = Simulate(scene, true);
            }
            using (Scene scene = BuildScene(false, start, 1, true, plan))
            {
                a = Simulate(scene, false);
            }

            var mismatches = new List<string>();
            Summary s = CompareTraces(a, b, mismatches);
            Assert.IsEmpty(mismatches, string.Join("\n", mismatches));
            Assert.GreaterOrEqual(s.ClearHits, 8, "소행성에 닿는 코스가 충분히 있다");
            Assert.GreaterOrEqual(s.NearMisses, 8, "접촉 경계 50m 안을 스치는 놓침 코스가 충분히 있다");
            Assert.GreaterOrEqual(s.ClearMisses - s.NearMisses, 20, "웨이브 운석처럼 멀리 지나가는 놓침도 충분히 있다");
            Metric.Log($"소행성을 스치는 운석을 섞은 낙하 비교: 시작 PlayTime {start}초, 운석 {a.Count}개(웨이브 25 + 소행성 곁 코스 {plan.Count}, 8000m 에서 끝까지, 프레임 1/30초 {a.Frames}프레임) -> 닿는 코스 {s.ClearHits}개는 소행성 충돌로 끝남(소행성 충돌 카운터 {b.AsteroidImpacts}, 소행성이 없는 세계에서는 행성 충돌 {s.HitsThatReachedThePlanetInA}개 · 돔 흡수 {s.HitsThatWereAbsorbedInA}개였던 것), " +
                       $"놓치는 코스 {s.ClearMisses}개(접촉 경계 50m 안 {s.NearMisses}개, 가장 가까이 스친 여유 {s.NearestMissMargin:F2}m) 전부 끝난 프레임 · 종류 · 충돌 지점(float 비트) · 최초 탐지 프레임이 소행성 없는 세계와 일치(불일치 {mismatches.Count}), 경계 모호 {s.Ambiguous}개, " +
                       $"행성 충돌 {a.MeteorImpacts} -> {b.MeteorImpacts} · 돔 흡수 {a.MeteorsAbsorbed} -> {b.MeteorsAbsorbed} · 행성 생명력 {a.PlanetLife} -> {b.PlanetLife} (가로채인 운석의 행성 피해 합 {s.DamageNotDealt})");
        }

        // ── 실제 Update 루프: 웨이브 타이머 + 소행성 + 운석 + 돔 ──

        sealed class LoopResult
        {
            public Trace A, B;
            public double SpawnTime;
        }

        [UnityTest]
        public IEnumerator RealUpdateLoop_AWaveFromTheWaveManager_EndsTheSameWayWithAndWithoutAsteroids()
        {
            // 웨이브 타이머(WaveManager.Update)가 첫 웨이브를 실제로 시작하고, 실제 Update 순서(GameManager -200 -> 행성 -100 -> 소행성 -50 -> 운석 0 -> 탐지 5 -> 돔)로 끝까지 떨어진다.
            // 프레임 길이를 0.5초로 고정하고(두 세계가 같은 dt 로 돈다) 소행성 있는 세계 -> 없는 세계 순서로 돌린다.
            Time.captureDeltaTime = 0.5f;
            yield return null;
            var result = new LoopResult();
            var plan = new List<Extra>();   // 소행성이 있는 세계에서 먼저 계획해 없는 세계가 같은 위치를 쓴다
            try
            {
                yield return RealLoopWorld(true, result, plan);
                yield return RealLoopWorld(false, result, plan);
            }
            finally
            {
                Time.captureDeltaTime = 0f;
            }

            var mismatches = new List<string>();
            Summary s = CompareTraces(result.A, result.B, mismatches);
            Assert.IsEmpty(mismatches, string.Join("\n", mismatches));
            Assert.GreaterOrEqual(s.ClearHits, 8, "소행성에 닿는 코스가 충분히 있다");
            Assert.GreaterOrEqual(s.NearMisses, 8, "접촉 경계 50m 안을 스치는 놓침 코스가 충분히 있다");
            Assert.GreaterOrEqual(s.ClearMisses - s.NearMisses, 20, "웨이브 운석처럼 멀리 지나가는 놓침도 충분히 있다");
            Assert.Greater(result.A.MeteorImpacts + result.A.MeteorsAbsorbed, 10, "행성에 닿거나 돔에 막힌 운석");
            Assert.Greater(result.A.DetectedFrame.Count(f => f >= 0), 10, "낙하 중 탐지된 운석");
            Metric.Log($"실제 Update 루프(프레임 0.5초 고정, WaveManager 타이머가 PlayTime {result.SpawnTime}초에 웨이브 시작)의 낙하 비교: 운석 {result.A.Count}개(웨이브 25 + 소행성 곁 코스 {plan.Count}) {result.A.Frames}프레임 -> 닿는 코스 {s.ClearHits}개는 소행성 충돌로 끝남(소행성 충돌 {result.B.AsteroidImpacts}) · 놓치는 코스 {s.ClearMisses}개(접촉 경계 50m 안 {s.NearMisses}개, 가장 가까이 스친 여유 {s.NearestMissMargin:F2}m) 전부 끝난 프레임 · 종류 · 충돌 지점(float 비트) · 최초 탐지 프레임이 소행성 없는 세계와 일치(불일치 {mismatches.Count}), " +
                       $"행성 충돌 {result.A.MeteorImpacts} -> {result.B.MeteorImpacts} · 돔 흡수 {result.A.MeteorsAbsorbed} -> {result.B.MeteorsAbsorbed} · 행성 생명력 {result.A.PlanetLife} -> {result.B.PlanetLife} · 소행성 충돌 {result.B.AsteroidImpacts}");
        }

        /// <summary>
        /// 실제 Update 루프로 웨이브 하나(25개)와 소행성 곁을 스치는 운석(plan)을 끝까지 떨어뜨리고 결과를 result 에 담는다 (소행성 있는 세계면 B, 없으면 A).
        /// 소행성이 있는 세계에서 plan 이 비어 있으면 웨이브가 시작된 시각(PlayTime)을 기준으로 계획한다.
        /// </summary>
        IEnumerator RealLoopWorld(bool asteroids, LoopResult result, List<Extra> plan)
        {
            TestWorld w = TestWorld.Create(c =>
            {
                Tweak(c);
                c.wave.firstEventDelayMin = c.wave.firstEventDelayMax = 1f;     // 실제 웨이브 타이머가 곧 첫 웨이브를 시작한다
                c.wave.eventIntervalMin = c.wave.eventIntervalMax = 1e6f;     // 웨이브는 한 번만
            }, withWaves: true, asteroids: asteroids);
            var index = new Dictionary<Meteor, int>();
            Trace t = null;
            int frame = 0;
            Action<MeteorEnd> onEnd = e =>
            {
                if (t == null || !index.TryGetValue(e.Meteor, out int i)) return;
                t.EndFrame[i] = frame;
                t.Kind[i] = e.AsteroidImpact ? "Asteroid" : e.Absorbed ? "Absorbed" : e.Impacted ? "Planet" : "ShotDown";
                t.LocalPoint[i] = e.LocalPoint;
            };
            Meteor.Ended += onEnd;
            try
            {
                int guard = 0;
                while (Meteor.Active.Count == 0 && guard++ < 20) yield return null;
                Assert.AreEqual(25, Meteor.Active.Count, "웨이브 타이머가 첫 웨이브 25개를 만들었다");
                Meteor[] waveMeteors = Meteor.Active.ToArray();
                double spawnTime = w.Gm.PlayTime;
                PlaceBuildings(w, waveMeteors, out ShieldGenerator[] domes, out Building[] turrets);
                if (asteroids && plan.Count == 0) plan.AddRange(PlanExtras(w, spawnTime));
                var all = new List<Meteor>(waveMeteors);
                var labels = waveMeteors.Select((m, i) => "웨이브 운석 " + i).ToList();
                foreach (Extra e in plan)
                {
                    all.Add(w.SpawnMeteor(e.Size, e.Spawn));   // 웨이브 운석과 같은 프레임 경계에서 생성 -> 다음 프레임부터 같이 떨어진다
                    labels.Add(e.Label);
                }
                Meteor[] meteors = all.ToArray();
                int n = meteors.Length;
                var sizes = meteors.Select(m => m.Size).ToArray();
                var spawns = meteors.Select(m => m.transform.position).ToArray();

                t = new Trace
                {
                    Count = n,
                    Labels = labels.ToArray(),
                    PlanetDamage = sizes.Select(size => w.Config.GetMeteor(size).planetDamage).ToArray(),
                    Margin = new double[n],
                    EndFrame = Enumerable.Repeat(-1, n).ToArray(),
                    Kind = new string[n],
                    LocalPoint = new Vector3[n],
                    DetectedFrame = Enumerable.Repeat(-1, n).ToArray(),
                };
                for (int i = 0; i < n; i++)
                {
                    index[meteors[i]] = i;
                    t.Margin[i] = asteroids ? Margin(w, spawns[i], sizes[i], spawnTime) : double.NaN;
                }

                while (Meteor.Active.Count > 0 && frame < 2000)
                {
                    yield return null;
                    frame++;
                    for (int i = 0; i < n; i++)
                    {
                        if (t.DetectedFrame[i] < 0 && t.EndFrame[i] < 0 && meteors[i].IsAlive && meteors[i].IsDetected) t.DetectedFrame[i] = frame;
                    }
                }
                Assert.AreEqual(0, Meteor.Active.Count, "모든 운석이 끝나야 한다");
                FinishTrace(t, w, domes, turrets, frame);
                result.SpawnTime = spawnTime;
                if (asteroids) result.B = t; else result.A = t;
            }
            finally
            {
                Meteor.Ended -= onEnd;
                w.Dispose();
            }
        }
    }
}
