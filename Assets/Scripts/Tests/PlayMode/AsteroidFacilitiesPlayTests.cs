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
    /// 소행성 위 시설 (2차 9단계): 소행성 추출기 출력 = 행성 추출기 x 0.5 (행성 생명력과 무관, 업그레이드는 같은 규칙에 곱만) · 모든 시설이 소행성과 함께 움직임 ·
    /// 움직이는 소행성 위 포탑/레이저/미사일 발사대가 지나가는 운석을 격추(월드 좌표에서 정상 동작) · 소행성 위 보호막 돔이 흡수 · 소행성 위 레이더의 담당 구역이 궤도 이동에 따라 움직임.
    /// </summary>
    public class AsteroidFacilitiesPlayTests
    {
        TestWorld world;

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;   // 실제 Update 루프 테스트가 프레임 길이를 고정한다 (실패해도 다음 테스트로 새지 않게)
            world?.Dispose();
        }

        static readonly Vector3 Home = new Vector3(0.3f, 0.8f, 0.5f).normalized;

        /// <summary>소행성 위 home 에서 지표를 따라 arc 미터 떨어진 로컬 방향 (소행성 로컬 = 월드 방향)</summary>
        static Vector3 Along(Asteroid a, float arcMeters) => Quaternion.AngleAxis(arcMeters / a.Radius * Mathf.Rad2Deg, Vector3.Cross(Home, Vector3.right).normalized) * Home;

        // ── (e) 소행성 추출기 출력 ──────────────────────────────

        [Test]
        public void TheAsteroidExtractor_OutputsHalfOfThePlanetExtractor_WhateverThePlanetLife()
        {
            world = TestWorld.Create(asteroids: true);
            Asteroid a = world.AsteroidNamed("L1");
            world.SetSky(100.0);
            EnergyConfig energy = world.Config.energy;
            float[] lifePercents = { 100f, 50f, 0f };

            var planetExtractors = new Extractor[9];
            var asteroidExtractors = new Extractor[9];
            for (int tier = 1; tier <= 3; tier++)
            for (int level = 1; level <= 3; level++)
            {
                int index = (tier - 1) * 3 + level - 1;
                planetExtractors[index] = world.SpawnExtractor(TestWorld.Dir(30f * (index + 1), 20f), tier, level);
                asteroidExtractors[index] = world.SpawnExtractor(a, a.transform.TransformDirection(Along(a, 14f * (index + 1))), tier, level);
                Assert.IsFalse(planetExtractors[index].OnAsteroid);
                Assert.IsTrue(asteroidExtractors[index].OnAsteroid);
                Assert.AreSame(a, asteroidExtractors[index].Body);
            }

            var lines = new List<string>();
            foreach (float percent in lifePercents)
            {
                world.Planet.SetLife(world.Planet.MaxLife * percent / 100f);
                for (int index = 0; index < 9; index++)
                {
                    int tier = index / 3 + 1, level = index % 3 + 1;
                    float baseOutput = energy.GetBaseOutput(tier, level);
                    Assert.AreEqual(baseOutput * percent / 100f, planetExtractors[index].Production, 1e-4f, $"행성 추출기 {tier}단 Lv.{level} 생명력 {percent}%");
                    Assert.AreEqual(baseOutput * 0.5f, asteroidExtractors[index].Production, 1e-4f, $"소행성 추출기 {tier}단 Lv.{level} 생명력 {percent}% (생명력과 무관)");
                    Assert.AreEqual(baseOutput, asteroidExtractors[index].BaseOutput, "기본 출력은 같은 종류/레벨 행성 추출기와 같다");
                }
                lines.Add($"생명력 {percent:0}%: 행성 {string.Join("/", planetExtractors.Select(e => e.Production))} / 소행성 {string.Join("/", asteroidExtractors.Select(e => e.Production))}");
            }
            Assert.AreEqual(GameState.GameOver, world.Gm.State, "생명력 0 은 게임 오버");
            Assert.AreEqual(15f, asteroidExtractors[0].Production, "게임 오버에서도 소행성 추출기는 그대로");

            // 소행성 3단 Lv.3 + 소비 시설을 전선으로 이으면 망 합계에도 x0.5가 반영된다.
            Building turret = world.SpawnBuildingLocal(a, BuildingKind.Turret, Along(a, 150f));
            Building anchorExtractor = asteroidExtractors[8];
            Assert.IsTrue(world.Gm.Power.Connect(anchorExtractor, turret));
            PowerGrid grid = world.Gm.Power.GetGrid(turret);
            Assert.AreEqual(180f, grid.Production, 1e-4f);
            Assert.AreEqual(12f, grid.Consumption, 1e-4f);
            Assert.AreEqual(1f, grid.Satisfaction, 1e-5f);
            Metric.Log("소행성 추출기 3종 x 3레벨 출력(실제 건물, 배율 0.5): " + string.Join(" / ", lines) + $", 소행성 3단 Lv.3 + 포탑 한 망 [생산 {grid.Production} / 소비 {grid.Consumption} / 충족률 {grid.Satisfaction}]");
        }

        [Test]
        public void TheMultiplierIsASetting_TheUpgradeKeepsTheAsteroidRule_AndThePanelLineSaysAsteroid()
        {
            world = TestWorld.Create(asteroids: true);
            Asteroid a = world.AsteroidNamed("H2");
            world.SetSky(500.0);
            world.Fund(2500, 2500);
            var ex = (Extractor)world.SpawnBuildingLocal(a, BuildingKind.Extractor, Home);
            Assert.AreEqual(15f, ex.Production);
            Assert.AreEqual(0.5f, ex.AsteroidMultiplier);

            // 설정 값을 바꾸면 바로 반영된다 (코드에 0.5 가 박혀 있지 않다)
            world.Config.asteroid.extractorOutputMultiplier = 0.25f;
            Assert.AreEqual(7.5f, ex.Production, 1e-5f);
            world.Config.asteroid.extractorOutputMultiplier = 1f;
            Assert.AreEqual(30f, ex.Production, 1e-5f);
            world.Config.asteroid.extractorOutputMultiplier = 0.5f;

            // 제자리 업그레이드(Lv.1 -> 3): 같은 객체가 소행성의 자식으로 남고 같은 배율을 적용한다
            Extractor original = ex;
            var outputs = new List<string> { ex.Production.ToString() };
            for (int level = 2; level <= world.Config.energy.tierMaxLevel; level++)
            {
                Assert.IsTrue(world.Gm.Buildings.TryUpgrade(ex, out string message), message);
                Assert.AreEqual(level, ex.Level);
                Assert.AreSame(original, ex, "소행성에서도 객체는 그대로");
                Assert.AreSame(a, ex.Body, "업그레이드한 추출기도 소행성 위");
                Assert.IsTrue(ex.OnAsteroid);
                Assert.AreEqual(world.Config.energy.GetBaseOutput(1, level) * 0.5f, ex.Production, 1e-4f, $"Lv{level}");
                outputs.Add(ex.Production.ToString());
            }
            Assert.IsTrue(ex.IsMaxLevel);

            // 패널 줄: 소행성이면 '소행성 ×0.5', 행성이면 생명력
            string asteroidLine = HudView.ExtractorOutputText(ex.OnAsteroid, ex.Production, ex.BaseOutput, world.Planet.LifeRatio, ex.AsteroidMultiplier);
            Assert.AreEqual("출력  30  (기본 60 × 소행성 ×0.5)", asteroidLine);
            var planetEx = (Extractor)world.SpawnExtractor(TestWorld.Dir(40f, 40f), 2, 1);
            world.Planet.SetLife(850f);
            string planetLine = HudView.ExtractorOutputText(planetEx.OnAsteroid, planetEx.Production, planetEx.BaseOutput, world.Planet.LifeRatio, planetEx.AsteroidMultiplier);
            Assert.AreEqual("출력  76.5  (기본 90 × 생명력 85%)", planetLine);
            Metric.Log($"소행성 추출기 1단 업그레이드 Lv.1~3 출력 {string.Join("/", outputs)} (소행성 위에 그대로), 배율 0.25 -> 7.5 · 1 -> 30 (설정 값), 패널 줄 '{asteroidLine}' / 행성 위 '{planetLine}'");
        }

        // ── 소행성과 함께 움직임 ────────────────────────────────

        [Test]
        public void EveryFacilityBuiltOnAnAsteroid_MovesWithIt_AndKeepsItsLocalPlace()
        {
            world = TestWorld.Create(asteroids: true);
            Asteroid a = world.AsteroidNamed("H1");
            world.SetSky(0.0);
            world.Drain(); // Follow/spacing fixture: exact per-kind funds, never summed into a larger bag.
            PlayerController p = world.SpawnPlayer(Vector3.up);
            var kinds = (BuildingKind[])Enum.GetValues(typeof(BuildingKind));
            var built = new List<Building>();
            for (int i = 0; i < kinds.Length; i++)
            {
                ResourceCost price = world.Gm.Buildings.CostOf(kinds[i]); world.SetFunds(price.Wood,price.Ore);
                p.EnterBody(a, Along(a, i * 32f));   // 2단/3단 점유 반경 합 24.8m보다 넓게 배치한다.
                Vector3 up = p.transform.up, forward = p.transform.forward;
                Vector3 eye = p.transform.position + up * world.Config.player.eyeHeight;
                Vector3 targetDir = Quaternion.AngleAxis(6f / a.Radius * Mathf.Rad2Deg, Vector3.Cross(up, forward).normalized) * up;
                Vector3 target = a.Center + targetDir * a.Radius;
                Placement placement = world.Gm.Buildings.Evaluate(new Ray(eye, (target - eye).normalized), p.transform.position, forward, kinds[i]);
                Building b = world.Gm.Buildings.Place(kinds[i], placement);
                Assert.IsNotNull(b, kinds[i].ToString());
                Assert.AreEqual(ResourceCost.Zero,world.Gm.Wallet.Balance,kinds[i] + ": exact prepared payment");
                built.Add(b);
            }
            Assert.AreEqual(30,world.Gm.Inventory.StorageCount); Assert.AreEqual(9,world.Gm.Inventory.HotbarCount);
            Assert.AreEqual(kinds.Length,built.Count);
            Vector3[] local0 = built.Select(b => a.transform.InverseTransformPoint(b.transform.position)).ToArray();
            Vector3[] world0 = built.Select(b => b.transform.position).ToArray();
            double worstLocal = 0.0, worstUpAlign = 0.0;
            for (int s = 1; s <= 6; s++)
            {
                world.SetSky(s * 200.0);
                for (int i = 0; i < built.Count; i++)
                {
                    worstLocal = Math.Max(worstLocal, Vector3.Distance(a.transform.InverseTransformPoint(built[i].transform.position), local0[i]));
                    Vector3 radial = (built[i].transform.position - a.Center).normalized;
                    worstUpAlign = Math.Max(worstUpAlign, Vector3.Angle(built[i].transform.up, radial));
                }
            }
            double moved = built.Min(b => 0.0 + Vector3.Distance(b.transform.position, world0[built.IndexOf(b)]));
            Assert.Greater(moved, 5000.0, "1200초 동안 H1 은 월드에서 수 km 움직였고 건물도 모두 같이 움직였다");
            Assert.Less(worstLocal, 6e-3, "소행성 로컬 위치는 그대로 (월드 float 한 칸 1mm 대 변환 오차)");
            Assert.Less(worstUpAlign, 0.05, "건물의 위쪽은 계속 소행성 중심에서 바깥쪽");
            Metric.Log($"소행성 H1 위 건물 {built.Count}종({string.Join(", ", built.Select(b => b.DisplayName))})이 1200초 동안 소행성과 함께 최소 {moved:F0}m 움직임: 소행성 로컬 위치 변화 최대 {worstLocal:E2}m, 위쪽 정렬 오차 최대 {worstUpAlign:E2}도");
        }

        // ── 움직이는 소행성 위 시설이 지나가는 운석을 격추 ─────

        sealed class PassResult
        {
            public bool MeteorDied;
            public int ShotsOrLaunches;
            public double ClosestFacilityDistance = double.MaxValue;
            public int Frames;
        }

        /// <summary>
        /// 소행성 L1 곁을 옆 거리 lateral 로 비껴 지나는 소형 운석 코스를 정하고(게임 코드와 독립인 2ms 간격 시간 표본으로 소행성에 닿지 않음과 최근접 시각 · 방향을 확인),
        /// 최근접 방향의 소행성 지표에 시설을 짓고(소행성 추출기 2단 Lv.1 에서 전선으로 전력을 받는다), 게임 순서대로 한 프레임씩 진행해 운석이 격추되는지 본다.
        /// </summary>
        PassResult PassingMeteor(BuildingKind kind, bool powered, float dt, out double surfaceGap)
        {
            Asteroid a = world.AsteroidNamed("L1");
            MeteorConfig ms = world.Config.GetMeteor(MeteorSize.Small);
            double tNominal = 350.0, lead = 12.0, spawnTime = tNominal - lead;
            const double lateral = 280.0;
            Vector3 spawn = AsteroidCourse.PassingSpawn(world.Planet.Center, a, ms.fallSpeed, tNominal, lead, lateral, 0.0);

            // 정답: 소행성에 닿지 않고, 최근접 시각 · 방향을 찾는다
            CourseTruth truth = AsteroidCourse.Scan(a, world.Planet.Center, V3d.From(spawn), ms.fallSpeed, ms.visualRadius, spawnTime, 30.0);
            Assert.IsFalse(truth.Hit, "전제: 소행성에 닿지 않고 비껴 지나간다");
            V3d c = V3d.From(world.Planet.Center);
            V3d s0 = V3d.From(spawn) - c;
            V3d fall = s0.Normalized;
            double bestD = double.MaxValue, bestT = spawnTime;
            V3d bestDir = new V3d(0, 1, 0);
            for (double t = spawnTime; t <= spawnTime + 30.0; t += 0.002)
            {
                V3d meteor = c + fall * (s0.Length - ms.fallSpeed * (t - spawnTime));
                V3d diff = meteor - OrbitTestUtil.D(a.ExactCenterAt(t));
                if (diff.Length < bestD)
                {
                    bestD = diff.Length;
                    bestT = t;
                    bestDir = diff.Normalized;
                }
            }
            surfaceGap = bestD - a.Radius;

            world.SetSky(spawnTime);
            Building facility = world.SpawnBuildingLocal(a, kind, bestDir.ToFloat());
            if (powered)
            {
                Building power = world.SpawnBuildingLocal(a, BuildingKind.ExtractorTier2, Quaternion.AngleAxis(20f / a.Radius * Mathf.Rad2Deg, Vector3.Cross(bestDir.ToFloat(), Vector3.up).normalized) * bestDir.ToFloat());
                Assert.IsTrue(world.Gm.Power.Connect(power, facility));
                Assert.AreEqual(1f, facility.PowerSatisfaction, 1e-5f, "전력 연결");
            }
            else if (kind != BuildingKind.Laser)
            {
                Assert.AreEqual(0f, facility.PowerSatisfaction, 1e-5f, "전력 없음(대조군)");   // (레이저는 표적이 없을 때 소비 0 이라 충족률 1: 교전하는 순간 소비 18 / 생산 0 이 되어 0)
            }

            Meteor meteor0 = world.SpawnMeteor(MeteorSize.Small, spawn);
            var result = new PassResult();
            int frames = (int)Math.Ceiling(30.0 / dt);
            for (int i = 0; i < frames && meteor0.IsAlive; i++)
            {
                world.StepSky(dt);
                meteor0.Advance(dt);                       // 운석 (실행 순서 0)
                world.Gm.Detection.Refresh();              // 탐지 (5)
                switch (facility)                          // 방어시설 (10)
                {
                    case Turret turret: turret.Tick(dt); break;
                    case Laser laser: laser.Tick(dt); break;
                    case MissileLauncher launcher: launcher.Tick(dt); break;
                }
                foreach (Missile m in Missile.Active.ToArray()) m.Step(dt);   // 미사일 (20)
                if (meteor0.IsAlive) result.ClosestFacilityDistance = Math.Min(result.ClosestFacilityDistance, Vector3.Distance(meteor0.transform.position, facility.transform.position));
                result.Frames++;
            }
            result.MeteorDied = !meteor0.IsAlive;
            switch (facility)
            {
                case Turret turret: result.ShotsOrLaunches = turret.ShotsFired; break;
                case Laser laser: result.ShotsOrLaunches = laser.TotalDamageDealt > 0.0 ? 1 : 0; break;
                case MissileLauncher launcher: result.ShotsOrLaunches = launcher.MissilesLaunched; break;
            }
            return result;
        }

        [TestCase(BuildingKind.Turret)]
        [TestCase(BuildingKind.Laser)]
        [TestCase(BuildingKind.MissileLauncher)]
        public void AFacilityOnTheMovingAsteroid_ShootsDownAMeteorPassingByInWorldCoordinates_OnlyWhenPowered(BuildingKind kind)
        {
            Action<GameConfig> tweak = c =>
            {
                c.detection.baseAltitude = 20000f;   // 소행성 곁(고도 2500m 이상)의 운석도 탐지 대상 (소행성 위 방어시설은 탐지된 운석만 조준한다 - IsTargetable 그대로)
                c.detection.maxAltitude = 20000f;
                c.planet.rotationSpeedDeg = 0f;
            };
            world = TestWorld.Create(tweak, asteroids: true);
            PassResult control = PassingMeteor(kind, false, 1f / 60f, out double gap);
            Assert.IsFalse(control.MeteorDied, "대조군: 전력이 없으면 격추하지 못한다");
            Assert.AreEqual(0, control.ShotsOrLaunches, "전력이 없으면 쏘지 않는다");
            world.Dispose();

            world = TestWorld.Create(tweak, asteroids: true);
            PassResult powered = PassingMeteor(kind, true, 1f / 60f, out double gap2);
            Assert.IsTrue(powered.MeteorDied, kind + ": 움직이는 소행성 위의 시설이 지나가는 운석을 격추한다");
            Assert.Greater(powered.ShotsOrLaunches, 0);
            Assert.AreEqual(1, world.Gm.Stats.MeteorsShotDown);
            float range = kind == BuildingKind.Turret ? world.Config.turret.range : kind == BuildingKind.Laser ? world.Config.laser.range : world.Config.missileLauncher.range;
            Assert.Less(gap2, range, "코스: 소행성 표면에서 최근접 거리가 시설 사거리 안");
            Metric.Log($"움직이는 소행성 L1 위 {kind} 가 비껴 지나가는 소형 운석(표면 최근접 {gap2:F1}m, 사거리 {range}m)을 격추: 전력 연결 시 격추 True ({powered.Frames}프레임 뒤, 발사/사격 {powered.ShotsOrLaunches}), 대조군(전력 없음) 격추 {control.MeteorDied} · 발사/사격 {control.ShotsOrLaunches}, 소행성은 그동안 월드에서 수백 m 움직임");
        }

        // ── 보호막 돔 ───────────────────────────────────────────

        [TestCase(1f / 60f)]
        [TestCase(1f)]
        public void ADomeBuiltOnTheAsteroid_ThroughTheBuildingService_AbsorbsAMeteorThatWouldHaveHitIt(float dt)
        {
            world = TestWorld.Create(asteroids: true);
            Asteroid a = world.AsteroidNamed("H1");
            MeteorConfig ms = world.Config.GetMeteor(MeteorSize.Small);
            double tNominal = 350.0, lead = 9.0, spawnTime = tNominal - lead;
            Vector3 spawn = AsteroidCourse.PassingSpawn(world.Planet.Center, a, ms.fallSpeed, tNominal, lead, 10.0, 0.0);
            CourseTruth truth = AsteroidCourse.Scan(a, world.Planet.Center, V3d.From(spawn), ms.fallSpeed, ms.visualRadius, spawnTime, 20.0);
            Assert.IsTrue(truth.Hit, "전제: 돔이 없으면 소행성에 부딪힌다");

            // 대조군: 돔이 없으면 소행성 충돌
            world.SetSky(spawnTime);
            Meteor control = world.SpawnMeteor(MeteorSize.Small, spawn);
            MeteorEnd controlEnd = default;
            Action<MeteorEnd> handler = e => controlEnd = e;
            Meteor.Ended += handler;
            try
            {
                for (int i = 0; i < (int)Math.Ceiling(20.0 / dt) && control.IsAlive; i++) { world.StepSky(dt); control.Advance(dt); }
            }
            finally { Meteor.Ended -= handler; }
            Assert.IsTrue(controlEnd.AsteroidImpact, "대조군: 소행성에 충돌");

            // 돔을 플레이어 건설 경로(BuildingService.Evaluate -> Place)로 접촉 지점에 짓는다: 소행성 추출기 1단 Lv.3(출력 30)가 전선으로 전력을 댄다
            world.Fund(2500, 2500);
            world.SetSky(spawnTime);
            PlayerController player = world.SpawnPlayer(Vector3.up);
            Vector3 contact = truth.ContactDirection.ToFloat();
            player.EnterBody(a, contact);
            BuildingService svc = world.Gm.Buildings;
            Placement domePlacement = svc.EvaluateAt(a, a.Center + contact * a.Radius, Vector3.forward, player.transform.position, BuildingKind.ShieldGenerator);
            Assert.AreEqual(PlaceResult.Ok, domePlacement.Result);
            Building dome = svc.Place(BuildingKind.ShieldGenerator, domePlacement);
            Vector3 beside = Quaternion.AngleAxis(25f / a.Radius * Mathf.Rad2Deg, Vector3.Cross(contact, Vector3.up).normalized) * contact;
            Building power = svc.Place(BuildingKind.Extractor, svc.EvaluateAt(a, a.Center + beside * a.Radius, Vector3.forward, null, BuildingKind.Extractor));
            Assert.IsNotNull(dome);
            Assert.IsNotNull(power);
            Extractor extractor = (Extractor)power;
            while (!extractor.IsMaxLevel)
            {
                Assert.IsTrue(svc.TryUpgrade(extractor, out string upgradeMessage), upgradeMessage);
                Assert.AreSame(extractor, Building.All.OfType<Extractor>().Single(), "소행성에서도 제자리 업그레이드");
            }
            Assert.AreEqual(30f, extractor.Production, 1e-4f, "소행성 추출기 1단 Lv.3 = 60 x 0.5");
            Assert.IsTrue(world.Gm.Power.Connect(extractor, dome));
            var generator = (ShieldGenerator)dome;
            Assert.IsTrue(generator.IsActive, "전력이 연결된 돔 (소행성 추출기 1단 Lv.3 출력 30 >= 돔 소비 15)");
            Assert.AreEqual(1f, generator.Efficiency, 1e-5f);
            Assert.AreSame(a, generator.Body);

            Meteor meteor = world.SpawnMeteor(MeteorSize.Small, spawn);
            MeteorEnd end = default;
            bool ended = false;
            Action<MeteorEnd> h2 = e => { end = e; ended = true; };
            Meteor.Ended += h2;
            try
            {
                for (int i = 0; i < (int)Math.Ceiling(20.0 / dt) && meteor.IsAlive; i++)
                {
                    world.StepSky(dt);
                    meteor.Advance(dt);
                }
            }
            finally { Meteor.Ended -= h2; }
            Assert.IsTrue(ended);
            Assert.IsTrue(end.Absorbed, "돔이 소행성 접촉보다 먼저 막는다");
            Assert.IsFalse(end.AsteroidImpact);
            Assert.AreEqual(1, world.Gm.Stats.MeteorsAbsorbed);
            Assert.AreEqual(1, world.Gm.Stats.AsteroidImpacts, "소행성 충돌 카운터는 대조군의 1 뿐");
            Assert.AreEqual(0, world.Gm.Stats.BuildingsDestroyed, "돔 아래 건물은 무사");
            Metric.Log($"소행성 H1 위 돔(건설 경로로 지음, dt {dt:0.####}초): 돔이 없으면 소행성 충돌(대조군), 돔이 있으면 흡수 {world.Gm.Stats.MeteorsAbsorbed}, 건물 파괴 {world.Gm.Stats.BuildingsDestroyed}개, 돔 체력 {generator.Health:F0}/{generator.MaxHealth:F0}");
        }

        // ── 레이더 ──────────────────────────────────────────────

        [Test]
        public void TheZoneOfARadarOnAnAsteroid_MovesWithTheOrbit_AndTheDetectionFollowsIt()
        {
            world = TestWorld.Create(c =>
            {
                c.radar.energyConsumption = 0f;          // 전력 연결 없이도 효율 100%
                c.planet.rotationSpeedDeg = 0f;          // 행성 로컬 방향 = 월드 방향 (구역 중심만 움직임을 본다)
            }, asteroids: true);
            Asteroid a = world.AsteroidNamed("L1");
            world.SetSky(0.0);
            Radar radar = (Radar)world.SpawnBuildingLocal(a, BuildingKind.Radar, Home);
            DetectionSystem det = world.Gm.Detection;
            float zoneRadius = world.Config.radar.zoneRadius;
            double planetRadius = world.Planet.Radius;

            // 구역 중심의 독립 계산: 레이더(소행성 중심 + 로컬 방향 x 소행성 반지름)의 월드 위치를 행성 중심(원점)에서 본 방향
            V3d Below(double t) => (OrbitTestUtil.D(a.ExactCenterAt(t)) + V3d.From(Home).Normalized * a.Radius).Normalized;

            // 고정된 관찰 지점 24개: 시각 0 의 구역 중심 둘레 호 길이 0 ~ 2000m 와 궤도를 따라 앞선 여러 곳
            var locations = new List<Vector3>();
            for (int k = 0; k < 8; k++) locations.Add(Quaternion.AngleAxis(k * 45f, Below(0.0).ToFloat()) * Quaternion.AngleAxis((zoneRadius - 400f + k * 100f) / (float)planetRadius * Mathf.Rad2Deg, Vector3.Cross(Below(0.0).ToFloat(), Vector3.right).normalized) * Below(0.0).ToFloat());
            for (int k = 0; k < 16; k++) locations.Add(Below(k * 75.0).ToFloat());

            int samples = 0, covered = 0, mismatches = 0, skipped = 0, moved = 0;
            Vector3 previous = Vector3.zero;
            for (double t = 0.0; t <= 1200.0; t += 20.0)
            {
                world.SetSky(t);
                det.Refresh();
                Assert.AreEqual(1, det.RadarCount);
                Assert.IsTrue(radar.TryGetPlanetDirection(world.Planet, out Vector3 zone));
                Assert.That(Vector3.Angle(zone, Below(t).ToFloat()), Is.LessThan(0.002f), "구역 중심 = 레이더 바로 아래 지표 점 (t=" + t + ")");
                if (t > 0.0 && Vector3.Angle(zone, previous) > 5f) moved++;
                previous = zone;
                foreach (Vector3 loc in locations)
                {
                    double arc = Math.Acos(Math.Max(-1.0, Math.Min(1.0, V3d.Dot(V3d.From(loc).Normalized, Below(t))))) * planetRadius;
                    if (Math.Abs(arc - zoneRadius) < 1.0) { skipped++; continue; }
                    bool expectCovered = arc <= zoneRadius;
                    samples++;
                    if (expectCovered) covered++;
                    int count = det.RadarsCovering(loc);
                    double altitude = det.DetectionAltitudeAt(loc);
                    double expectedAltitude = expectCovered ? world.Config.detection.baseAltitude + world.Config.radar.altitudeBonus : world.Config.detection.baseAltitude;
                    if ((count == 1) != expectCovered || Math.Abs(altitude - expectedAltitude) > 1e-6) mismatches++;
                }
            }
            Assert.AreEqual(0, mismatches, "독립 계산과 다른 (관찰 지점, 시각) 쌍");
            Assert.Greater(covered, 20, "구역에 들어가는 때가 있다");
            Assert.Less(covered, samples - 20, "구역 밖인 때가 있다");
            Assert.Greater(moved, 20, "구역 중심이 갱신마다 크게 움직였다 (20초에 889m 이동 = 7.6도)");

            // 운석: 시각 0 의 구역 중심 위 고도 1200m 에 떠 있는 운석은 레이더가 구역을 덮는 동안만 탐지된다 (기본 탐지 고도 500m)
            world.SetSky(0.0);
            Vector3 dir0 = Below(0.0).ToFloat();
            Meteor hover = world.SpawnMeteor(MeteorSize.Small, world.Planet.Center + dir0 * (world.Planet.Radius + 1200f));
            hover.SetPredictedImpact(dir0);
            det.Refresh();
            Assert.IsTrue(hover.IsDetected, "t=0: 구역 안, 고도 1200m <= 1500m");
            world.SetSky(200.0);
            det.Refresh();
            Assert.IsFalse(hover.IsDetected, "t=200: 소행성이 8.9km 나아가 구역이 멀어졌다 - 같은 운석이 미탐지");
            world.SetSky(1200.0);
            det.Refresh();
            Assert.IsTrue(hover.IsDetected, "t=1200: 한 바퀴 돌아 구역이 돌아왔다");
            Metric.Log($"소행성 L1 위 레이더 구역 이동(자전 0): 시각 0~1200초 20초 간격 61곳 x 관찰 지점 24곳 = 판정 {samples}개(구역 안 {covered}), 독립 계산과 불일치 {mismatches} (경계 1m 이내라 건너뜀 {skipped}), 구역 중심은 레이더 바로 아래 지표 점과 일치(각도 오차 < 0.002도), 20초마다 5도 넘게 이동한 횟수 {moved}/60, 고도 1200m 정지 운석 탐지: t=0 True -> t=200 False -> t=1200 True");
        }

        // ── 레이더: 자전하는 행성 (9단계 수정 라운드 11) ──────────────────────
        //
        // 위 테스트는 행성 자전을 0 으로 두어 '행성 로컬 방향 = 월드 방향'이었다. 그러면 Radar.TryGetPlanetDirection 의 핵심인 월드 -> 행성 로컬 변환(InverseTransformPoint)을
        // 빼고 월드 방향을 그대로 써도 통과한다. 실제 게임은 행성이 계속 자전하고 소행성이 동시에 공전하므로, 아래 둘은 행성이 실제로 도는 구성에서 같은 판정을 한다.

        /// <summary>
        /// 소행성 위 레이더(소행성 로컬 방향 localDir)의 담당 구역 중심 = 레이더 바로 아래 행성 지표 점의 <b>행성 로컬</b> 방향. 게임 코드(Radar · InverseTransformPoint)와 독립인 계산이다:
        /// 레이더의 월드 위치 = 소행성 궤도 해석식 중심 + 로컬 방향 x 소행성 반지름 (소행성은 회전하지 않는다)을 행성 중심(원점) 방향으로 정규화하고,
        /// 행성 자전의 역회전(Rodrigues: 자전축 둘레 -spinDegrees)으로 행성 로컬 방향으로 바꾼다.
        /// </summary>
        public static V3d RadarZoneCenterLocal(Asteroid asteroid, Vector3 localDir, double playTime, double spinDegrees, V3d axis)
        {
            V3d world = OrbitTestUtil.D(asteroid.ExactCenterAt(playTime)) + V3d.From(localDir).Normalized * asteroid.Radius;
            return RelayTruth.Rotate(world.Normalized, axis, -spinDegrees);
        }

        /// <summary>
        /// 구역 중심 둘레의 관찰 지점 33개(행성 로컬 방향): 중심 1개 + 방위 8방향 x 중심으로부터 호 길이 {0.5, 0.9, 1.1, 1.6} x 구역 반지름.
        /// arcs 는 각 지점의 중심으로부터 호 길이(m) - 기대 판정은 '호 길이 &lt;= 구역 반지름이면 구역 안'이고 경계에서 10% 이상 떨어져 있다.
        /// </summary>
        public static Vector3[] ZoneProbePoints(Vector3 center, float planetRadius, float zoneRadius, out float[] arcs)
        {
            var points = new List<Vector3> { center.normalized };
            var arcList = new List<float> { 0f };
            Vector3 c = center.normalized;
            Vector3 u = Vector3.Cross(c, Mathf.Abs(c.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 v = Vector3.Cross(c, u);
            foreach (float factor in new[] { 0.5f, 0.9f, 1.1f, 1.6f })
            {
                float arc = zoneRadius * factor;
                float theta = arc / planetRadius;
                for (int k = 0; k < 8; k++)
                {
                    float beta = k * Mathf.PI / 4f;
                    Vector3 bearing = Mathf.Cos(beta) * u + Mathf.Sin(beta) * v;
                    points.Add((Mathf.Cos(theta) * c + Mathf.Sin(theta) * bearing).normalized);
                    arcList.Add(arc);
                }
            }
            arcs = arcList.ToArray();
            return points.ToArray();
        }

        [Test]
        public void TheZoneOfARadarOnAnAsteroid_UnderASpinningPlanet_IsTheSurfacePointBelowIt_InThePlanetLocalFrame()
        {
            world = TestWorld.Create(c => c.radar.energyConsumption = 0f, asteroids: true);   // 전력 연결 없이도 효율 100%. 행성 자전은 기본 설정 그대로 (0.8도/초)
            Asteroid a = world.AsteroidNamed("L1");
            Planet planet = world.Planet;
            V3d axis = RelayTruth.PlanetAxis(world.Config.planet);
            float rate = planet.RotationSpeedDeg;
            Assert.Greater(rate, 0f, "행성이 자전한다 (위 테스트와 달리 자전 0 이 아닌 구성)");
            world.SetSky(0.0);
            planet.Rotate(53f);                 // 시작 각도 53도: 행성 로컬 방향 != 월드 방향
            double spin = 53.0;                 // 자전 누적 각도를 게임 코드(planet.SpinDegrees)와 따로 센다
            Radar radar = (Radar)world.SpawnBuildingLocal(a, BuildingKind.Radar, Home);
            DetectionSystem det = world.Gm.Detection;
            float zoneRadius = world.Config.radar.zoneRadius;
            float planetRadius = planet.Radius;
            float baseAltitude = world.Config.detection.baseAltitude, bonus = world.Config.radar.altitudeBonus;

            // 행성 로컬 틀에 고정된 관찰 지점 24개 (자전하는 지표 위의 한 곳): 시작 구역 중심 둘레 고리 8개 + 시각 0~1125초의 구역 중심 16개
            Vector3 c0 = RadarZoneCenterLocal(a, Home, 0.0, spin, axis).ToFloat();
            var fixedLocations = new List<Vector3>();
            for (int k = 0; k < 8; k++)
            {
                fixedLocations.Add(Quaternion.AngleAxis(k * 45f, c0) * Quaternion.AngleAxis((zoneRadius - 400f + k * 100f) / planetRadius * Mathf.Rad2Deg, Vector3.Cross(c0, Vector3.right).normalized) * c0);
            }
            for (int k = 0; k < 16; k++) fixedLocations.Add(RadarZoneCenterLocal(a, Home, k * 75.0, 53.0 + rate * (k * 75.0), axis).ToFloat());

            const float dt = 20f;
            int steps = 0, pointSamples = 0, pointCovered = 0, pointMismatches = 0, fixedSamples = 0, fixedCovered = 0, fixedMismatches = 0, fixedSkipped = 0;
            int moved = 0, worldDiffers = 0;
            double worstAngle = 0.0;
            float worstWorldAngle = 0f;
            Vector3 previousZone = Vector3.zero;
            for (int step = 0; step <= 60; step++)
            {
                if (step > 0)
                {
                    world.StepFrame(dt);                  // PlayTime + 행성 자전 + 소행성 공전 (실제 실행 순서)
                    float stepDegrees = rate * dt;        // float 지역 변수에 담아 반올림한다 (StepFrame 이 Rotate(float) 에 넘기는 값과 같다. Mono 는 곱셈을 더 넓은 정밀도로 할 수 있다)
                    spin += stepDegrees;
                }
                double time = world.Gm.PlayTime;
                Assert.AreEqual(step * (double)dt, time, 1e-6, "게임 진행 시간");
                Assert.AreEqual(spin, planet.SpinDegrees, 1e-6, "행성이 실제로 이만큼 돌았다");
                det.Refresh();
                steps++;
                Assert.AreEqual(1, det.RadarCount);

                V3d truth = RadarZoneCenterLocal(a, Home, time, spin, axis);
                Vector3 truthF = truth.ToFloat();
                Assert.IsTrue(radar.TryGetPlanetDirection(planet, out Vector3 zone));
                double err = OrbitTestUtil.AngleDeg(V3d.From(zone), truth);   // double 각도 (Vector3.Angle 은 작은 각도에서 0.02도 단위로 거칠다)
                worstAngle = Math.Max(worstAngle, err);
                Assert.That(err, Is.LessThan(0.002), "구역 중심 = 레이더 바로 아래 지표 점의 행성 로컬 방향 (t=" + time + ", 자전 " + spin + "도)");

                // 월드 방향을 그대로 쓰면 이만큼 어긋난다 (이 테스트가 변환을 뺀 구현을 잡는다는 증거)
                V3d worldDir = (OrbitTestUtil.D(a.ExactCenterAt(time)) + V3d.From(Home).Normalized * a.Radius).Normalized;
                float worldAngle = Vector3.Angle(worldDir.ToFloat(), truthF);
                worstWorldAngle = Mathf.Max(worstWorldAngle, worldAngle);
                if (worldAngle > 5f) worldDiffers++;
                if (step > 0 && Vector3.Angle(zone, previousZone) > 5f) moved++;
                previousZone = zone;

                // (1) 구역 중심 둘레 33개 지점: 호 길이로 구역 안/밖이 정해진다
                Vector3[] points = ZoneProbePoints(truthF, planetRadius, zoneRadius, out float[] arcs);
                for (int i = 0; i < points.Length; i++)
                {
                    bool expectCovered = arcs[i] <= zoneRadius;
                    pointSamples++;
                    if (expectCovered) pointCovered++;
                    double expectedAltitude = expectCovered ? baseAltitude + bonus : baseAltitude;
                    if ((det.RadarsCovering(points[i]) == 1) != expectCovered || Math.Abs(det.DetectionAltitudeAt(points[i]) - expectedAltitude) > 1e-6) pointMismatches++;
                }
                // (2) 행성 로컬 틀에 고정된 24개 지점: 독립 계산한 호 길이
                foreach (Vector3 loc in fixedLocations)
                {
                    double arc = Math.Acos(Math.Max(-1.0, Math.Min(1.0, V3d.Dot(V3d.From(loc).Normalized, truth)))) * planetRadius;
                    if (Math.Abs(arc - zoneRadius) < 1.0) { fixedSkipped++; continue; }
                    bool expectCovered = arc <= zoneRadius;
                    fixedSamples++;
                    if (expectCovered) fixedCovered++;
                    double expectedAltitude = expectCovered ? baseAltitude + bonus : baseAltitude;
                    if ((det.RadarsCovering(loc) == 1) != expectCovered || Math.Abs(det.DetectionAltitudeAt(loc) - expectedAltitude) > 1e-6) fixedMismatches++;
                }
            }
            Assert.AreEqual(0, pointMismatches, "구역 중심 둘레 지점: 독립 계산과 다른 판정");
            Assert.AreEqual(0, fixedMismatches, "행성 로컬 틀에 고정된 지점: 독립 계산과 다른 판정");
            Assert.AreEqual(61 * 17, pointCovered, "각 시각에 구역 안 지점 17개 (중심 + 0.5R 8개 + 0.9R 8개)");
            Assert.Greater(fixedCovered, 3, "고정 지점이 구역에 들어가는 때가 있다");
            Assert.Greater(fixedSamples - fixedCovered, 20, "고정 지점이 구역 밖인 때가 있다");
            Assert.Greater(moved, 50, "행성 로컬 틀에서 구역 중심이 20초마다 5도 넘게 움직였다 (공전 + 자전: 20초에 약 9~11도)");
            Assert.Greater(worldDiffers, 40, "자전 때문에 월드 방향과 행성 로컬 방향이 5도 넘게 다른 시각이 대부분이다 (자전 0 이면 0)");
            Assert.AreEqual(1200.0, world.Gm.PlayTime, 1e-6);
            Assert.AreEqual(53.0 + rate * 1200.0, planet.SpinDegrees, 1e-3, "행성은 1200초 동안 960도 돌았다");

            // 운석: 구역 중심 위(행성 로컬 예상 낙하 지점)에 떠 있는 정지 운석. 탐지 고도 = 기본 500 + 레이더 1000 = 1500m (구역 안), 500m (구역 밖)
            Vector3 center = RadarZoneCenterLocal(a, Home, world.Gm.PlayTime, spin, axis).ToFloat();
            Vector3[] pts = ZoneProbePoints(center, planetRadius, zoneRadius, out float[] arcs2);
            Assert.AreEqual(0.9f * zoneRadius, arcs2[9], 1e-3f);
            Assert.AreEqual(1.1f * zoneRadius, arcs2[17], 1e-3f);
            Meteor Hover(Vector3 impactLocal, float altitude)
            {
                Meteor m = world.SpawnMeteor(MeteorSize.Small, planet.Center + planet.transform.rotation * impactLocal * (planetRadius + altitude));
                m.SetPredictedImpact(impactLocal);
                return m;
            }
            Meteor atCenter = Hover(pts[0], 1400f);          // 구역 중심, 고도 1400 <= 1500
            Meteor insideRim = Hover(pts[9], 1400f);         // 구역 안쪽 가장자리 0.9R, 고도 1400 <= 1500
            Meteor outsideRim = Hover(pts[17], 1400f);       // 구역 밖 1.1R: 탐지 고도 500
            Meteor tooHigh = Hover(pts[0], 1600f);           // 구역 중심이지만 고도 1600 > 1500
            Meteor farLow = Hover(pts[25], 400f);            // 구역 밖 1.6R 이지만 고도 400 <= 500
            det.Refresh();
            Assert.IsTrue(atCenter.IsDetected, "구역 중심 위 1400m");
            Assert.IsTrue(insideRim.IsDetected, "구역 안 0.9R, 1400m");
            Assert.IsFalse(outsideRim.IsDetected, "구역 밖 1.1R, 1400m: 탐지 고도 500m");
            Assert.IsFalse(tooHigh.IsDetected, "구역 중심이지만 1600m > 1500m");
            Assert.IsTrue(farLow.IsDetected, "구역 밖이어도 400m <= 기본 500m");
            Metric.Log($"자전하는 행성(0.8도/초, 시작 53도) 위에서 소행성 L1 레이더 구역 이동: 시각 0~1200초 20초 간격 {steps}곳, 구역 중심 둘레 지점 {pointSamples}개(구역 안 {pointCovered}) 판정 불일치 {pointMismatches}, 행성 로컬 틀에 고정된 지점 24곳 {fixedSamples}개(구역 안 {fixedCovered}, 경계 1m 이내라 건너뜀 {fixedSkipped}) 판정 불일치 {fixedMismatches}, 구역 중심 오차 최대 {worstAngle:E2}도 (한계 0.002도), 20초마다 5도 넘게 이동한 횟수 {moved}/60, 월드 방향을 그대로 썼다면 어긋났을 각도 최대 {worstWorldAngle:F1}도 (5도 넘는 시각 {worldDiffers}/{steps}), 자전 누적 {planet.SpinDegrees:F1}도, 정지 운석 5개 탐지(중심 1400m True / 0.9R 1400m True / 1.1R 1400m False / 중심 1600m False / 1.6R 400m True)");
        }

        [UnityTest]
        public IEnumerator RealUpdateLoop_TheZoneOfARadarOnAnAsteroid_FollowsTheOrbitAndThePlanetSpinTogether()
        {
            // 실제 Unity 루프(프레임 0.5초 고정): 행성 Update(자전, -100) -> 소행성 Update(공전, -50) -> 탐지 시스템 Update(5, 레이더 스냅샷)가 모두 실제 순서로 돈다.
            // 프레임 끝(LateUpdate 1000)의 PlayTime · 자전 각도 · 탐지 시스템의 구역 판정을 기록해, 그 시각의 독립 계산과 프레임마다 비교한다.
            world = TestWorld.Create(c => c.radar.energyConsumption = 0f, asteroids: true);
            Time.captureDeltaTime = 0.5f;
            yield return null;

            Asteroid a = world.AsteroidNamed("L1");
            Planet planet = world.Planet;
            V3d axis = RelayTruth.PlanetAxis(world.Config.planet);
            float planetRadius = planet.Radius, zoneRadius = world.Config.radar.zoneRadius;
            float baseAltitude = world.Config.detection.baseAltitude, bonus = world.Config.radar.altitudeBonus;
            double rate = planet.RotationSpeedDeg;
            Assert.Greater(rate, 0f);
            planet.Rotate(53f);                  // 시작 각도 (이어서 Update 가 돌린다)
            Radar radar = (Radar)world.SpawnBuildingLocal(a, BuildingKind.Radar, Home);

            var probeObject = new GameObject("RadarZoneProbe");
            world.Track(probeObject);
            RadarZoneProbe probe = probeObject.AddComponent<RadarZoneProbe>();
            probe.Gm = world.Gm;
            probe.Radar = radar;
            probe.PlanetRadius = planetRadius;
            probe.ZoneRadius = zoneRadius;
            probe.TruthCenter = (t, spin) => RadarZoneCenterLocal(a, Home, t, spin, axis).ToFloat();

            double start = world.Gm.PlayTime;
            int guard = 0;
            yield return null;
            while (world.Gm.PlayTime < start + 1200.0 && guard++ < 5000) yield return null;   // 소행성 L1 한 궤도 (프레임 2400개)
            Time.captureDeltaTime = 0f;

            int frames = 0, zoneMismatches = 0, pointMismatches = 0, worldDiffers = 0, pointSamples = 0, pointCovered = 0, radarMissing = 0;
            double worstAngle = 0.0;
            float worstWorldAngle = 0f;
            double pathDegrees = 0.0, firstTime = double.NaN, firstSpin = 0.0, lastTime = 0.0, lastSpin = 0.0;
            Vector3 previousZone = Vector3.zero;
            bool havePrevious = false;
            foreach (RadarZoneProbe.Frame f in probe.Frames)
            {
                if (f.PlayTime < start + 1.0) continue;    // 설정 직후 프레임(소행성 Update 가 새 시각으로 돌기 전일 수 있다)은 건너뛴다
                frames++;
                if (double.IsNaN(firstTime)) { firstTime = f.PlayTime; firstSpin = f.Spin; }
                lastTime = f.PlayTime;
                lastSpin = f.Spin;
                if (!f.ZoneValid || f.RadarCount != 1) { radarMissing++; continue; }
                double err = OrbitTestUtil.AngleDeg(V3d.From(f.Zone), V3d.From(f.Truth));
                worstAngle = Math.Max(worstAngle, err);
                if (err > 0.002) zoneMismatches++;
                V3d worldDir = (OrbitTestUtil.D(a.ExactCenterAt(f.PlayTime)) + V3d.From(Home).Normalized * a.Radius).Normalized;
                float worldAngle = Vector3.Angle(worldDir.ToFloat(), f.Truth);
                worstWorldAngle = Mathf.Max(worstWorldAngle, worldAngle);
                if (worldAngle > 5f) worldDiffers++;
                if (havePrevious) pathDegrees += Vector3.Angle(f.Zone, previousZone);
                previousZone = f.Zone;
                havePrevious = true;
                for (int i = 0; i < f.Arcs.Length; i++)
                {
                    bool expectCovered = f.Arcs[i] <= zoneRadius;
                    pointSamples++;
                    if (expectCovered) pointCovered++;
                    double expectedAltitude = expectCovered ? baseAltitude + bonus : baseAltitude;
                    if ((f.Covering[i] == 1) != expectCovered || Math.Abs(f.Altitude[i] - expectedAltitude) > 1e-6) pointMismatches++;
                }
            }
            Assert.Greater(frames, 2000, "프레임 수 (1200초 / 0.5초 = 2400)");
            Assert.AreEqual(0, radarMissing, "탐지 시스템이 소행성 위 레이더를 쓰지 않은 프레임");
            Assert.AreEqual(0, zoneMismatches, "구역 중심이 독립 계산(월드 위치의 자전 역회전)과 다른 프레임");
            Assert.AreEqual(0, pointMismatches, "구역 중심 둘레 지점의 판정이 독립 계산과 다른 (프레임, 지점)");
            Assert.Greater(worldDiffers, frames / 2, "월드 방향을 그대로 썼다면 5도 넘게 어긋났을 프레임이 대부분이다");
            Assert.AreEqual(rate * (lastTime - firstTime), lastSpin - firstSpin, 0.05, "행성이 실제 Update 루프에서 자전했다 (자전 속도 x 시간)");
            Assert.Greater(lastSpin - firstSpin, 900.0, "한 궤도 동안 행성이 900도 넘게 돌았다");
            Assert.Greater(pathDegrees, 500.0, "행성 로컬 틀에서 구역 중심이 움직인 총 각도 (공전 + 자전)");
            Metric.Log($"실제 Update 루프(프레임 0.5초 고정, 소행성 L1 위 레이더, PlayTime {firstTime:F1} ~ {lastTime:F1}초, 행성 자전 {lastSpin - firstSpin:F1}도): 프레임 {frames}개, 구역 중심 오차 최대 {worstAngle:E2}도 (한계 0.002도) 어긋난 프레임 {zoneMismatches}, 구역 중심 둘레 지점 {pointSamples}개(구역 안 {pointCovered}) 판정 불일치 {pointMismatches}, 월드 방향을 그대로 썼다면 어긋났을 각도 최대 {worstWorldAngle:F1}도 (5도 넘는 프레임 {worldDiffers}/{frames}), 행성 로컬 틀에서 구역 중심이 움직인 총 각도 {pathDegrees:F0}도");
        }
    }

    /// <summary>
    /// 프레임 끝(LateUpdate 순서 1000)의 소행성 위 레이더 구역을 프레임마다 기록한다 (9단계 수정 라운드 11): 그 프레임의 PlayTime · 행성 자전 각도, 레이더가 돌려주는 구역 중심,
    /// 시험 쪽 독립 계산이 낸 구역 중심 <see cref="TruthCenter"/>, 그리고 그 둘레 33개 지점에 대한 탐지 시스템의 질의 결과(<see cref="DetectionSystem.RadarsCovering"/> · <see cref="DetectionSystem.DetectionAltitudeAt"/>).
    /// 질의는 탐지 시스템(Update 순서 5)이 이번 프레임에 만든 레이더 스냅샷을 그대로 읽는다.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public sealed class RadarZoneProbe : MonoBehaviour
    {
        public struct Frame
        {
            public int Number;
            public double PlayTime, Spin;
            public bool ZoneValid;
            public Vector3 Zone, Truth;
            public int RadarCount;
            public float[] Arcs;
            public int[] Covering;
            public double[] Altitude;
        }

        public GameManager Gm;
        public Radar Radar;
        public float PlanetRadius, ZoneRadius;
        public Func<double, double, Vector3> TruthCenter;
        public readonly List<Frame> Frames = new List<Frame>();

        void LateUpdate()
        {
            if (Gm == null || Radar == null || TruthCenter == null || Gm.Planet == null) return;
            double time = Gm.PlayTime, spin = Gm.Planet.SpinDegrees;
            Vector3 truth = TruthCenter(time, spin);
            Vector3[] points = AsteroidFacilitiesPlayTests.ZoneProbePoints(truth, PlanetRadius, ZoneRadius, out float[] arcs);
            var f = new Frame
            {
                Number = Time.frameCount,
                PlayTime = time,
                Spin = spin,
                Truth = truth,
                Arcs = arcs,
                Covering = new int[points.Length],
                Altitude = new double[points.Length],
            };
            f.ZoneValid = Radar.TryGetPlanetDirection(Gm.Planet, out f.Zone);
            f.RadarCount = Gm.Detection.RadarCount;
            for (int i = 0; i < points.Length; i++)
            {
                f.Covering[i] = Gm.Detection.RadarsCovering(points[i]);
                f.Altitude[i] = Gm.Detection.DetectionAltitudeAt(points[i]);
            }
            Frames.Add(f);
        }
    }
}
