using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 운석-소행성 충돌 (2차 7단계). 운석은 여전히 행성 중심으로 곧게 떨어지고(소행성 중력의 영향 없음), 떨어지는 경로에서 소행성과 부딪히면 거기서 사라지고
    /// 소행성 위 피해 반경 안의 시설만 부순다 (소행성에는 생명력이 없고 행성 생명력은 줄지 않는다). 판정은 '소행성 기준 상대 선분'이라 큰 프레임에도 뚫고 지나가지 않는다.
    /// 정답은 게임 코드와 독립인 촘촘한 시간 표본(2ms 간격으로 운석 직선 운동과 소행성의 해석 궤도 위치를 비교)으로 구한다.
    /// </summary>
    public class AsteroidMeteorPlayTests
    {
        TestWorld world;

        [SetUp]
        public void SetUp() => world = TestWorld.Create(asteroids: true);

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            world.Dispose();
        }

        Planet Planet => world.Planet;

        sealed class Result
        {
            public bool Ended;
            public MeteorEnd End;
            public int Steps;
            public Meteor Meteor;
        }

        /// <summary>게임 순서대로 한 프레임씩 진행한다: PlayTime -> 소행성 Update -> 운석 Advance. 운석이 끝나면 멈춘다.</summary>
        Result Run(MeteorSize size, Vector3 spawn, double spawnTime, float dt, double window)
        {
            world.SetSky(spawnTime);
            Meteor meteor = world.SpawnMeteor(size, spawn);
            var result = new Result { Meteor = meteor };
            Action<MeteorEnd> handler = e => { result.Ended = true; result.End = e; };
            Meteor.Ended += handler;
            try
            {
                int frames = (int)Math.Ceiling(window / dt);
                for (int i = 0; i < frames && meteor.IsAlive; i++)
                {
                    world.StepSky(dt);
                    meteor.Advance(dt);
                    result.Steps++;
                }
            }
            finally
            {
                Meteor.Ended -= handler;
            }
            return result;
        }

        static double SagittaFor(Asteroid a, float dt)
        {
            double omega = 2.0 * Math.PI / a.Orbit.periodSeconds;
            return a.OrbitRadius * (1.0 - Math.Cos(omega * dt / 2.0));
        }

        // ── 정면 / 비껴 맞기 / 놓침을 정답과 비교 ────────────────

        static IEnumerable<TestCaseData> AgreementCases()
        {
            foreach (float dt in new[] { 1f / 60f, 0.05f, 0.5f, 5f })
            {
                yield return new TestCaseData("L1", dt).SetName($"LowOrbit_dt{dt:0.####}");
                yield return new TestCaseData("H1", dt).SetName($"HighOrbit_dt{dt:0.####}");
            }
        }

        [TestCaseSource(nameof(AgreementCases))]
        public void TheGameAgreesWithTheDenseTimeSampling_HitOrMiss_AndContactPoint(string name, float dt)
        {
            Asteroid a = world.AsteroidNamed(name);
            double sag = SagittaFor(a, dt);
            double band = dt <= 0.05f ? 0.05 : Math.Max(0.3, 4.0 * sag);   // 정답이 접촉 경계에서 이만큼 안에 있으면 직선(현) 근사 때문에 갈릴 수 있어 건너뛴다
            double contactTolerance = Math.Max(0.05, 3.0 * sag);              // 접촉 방향 오차(호 길이) 허용
            double tNominal = 400.0;
            const double lead = 9.0, window = 18.0;
            int hits = 0, misses = 0, skipped = 0;
            double worstContact = 0.0;
            var mismatches = new List<string>();
            var details = new List<string>();

            foreach (MeteorSize size in new[] { MeteorSize.Small, MeteorSize.Large })
            {
                MeteorConfig ms = world.Config.GetMeteor(size);
                foreach (double lateral in new[] { 0.0, 100.0, 154.0, 156.0, 200.0, 250.0, 320.0, 450.0 })
                {
                    foreach (double azimuth in new[] { 0.0, 200.0 })
                    {
                        Vector3 spawn = AsteroidCourse.PassingSpawn(Planet.Center, a, ms.fallSpeed, tNominal, lead, lateral, azimuth);
                        double spawnTime = tNominal - lead;
                        CourseTruth truth = AsteroidCourse.Scan(a, Planet.Center, V3d.From(spawn), ms.fallSpeed, ms.visualRadius, spawnTime, Math.Ceiling(window / dt) * dt);
                        double contact = a.Radius + ms.visualRadius;
                        if (Math.Abs(truth.MinDistance - contact) < band) { skipped++; continue; }   // 닿음/놓침 경계 근처

                        int impactsBefore = world.Gm.Stats.AsteroidImpacts;
                        Result r = Run(size, spawn, spawnTime, dt, window);
                        bool gameHit = r.Ended && r.End.AsteroidImpact;
                        string tag = $"{size} 옆 {lateral}m 방위 {azimuth}도";
                        if (gameHit != truth.Hit)
                        {
                            mismatches.Add($"{tag}: 게임 {(gameHit ? "닿음" : "놓침")} / 정답 {(truth.Hit ? "닿음" : "놓침")} (최소 거리 {truth.MinDistance:F3}m, 접촉 거리 {contact}m)");
                        }
                        else if (gameHit)
                        {
                            hits++;
                            double angle = OrbitTestUtil.AngleDeg(V3d.From(r.End.LocalPoint), truth.ContactDirection);
                            double arc = angle * Math.PI / 180.0 * a.Radius;
                            worstContact = Math.Max(worstContact, arc);
                            if (arc > contactTolerance) mismatches.Add($"{tag}: 접촉 지점 오차 {arc:F3}m > {contactTolerance:F3}m");
                            if (world.Gm.Stats.AsteroidImpacts != impactsBefore + 1) mismatches.Add($"{tag}: 소행성 충돌 카운터가 +1 이 아니다");
                            Assert.AreSame(a, r.End.Asteroid);
                            Assert.IsFalse(r.End.Impacted, "소행성 충돌은 행성 지표 충돌이 아니다");
                            Assert.IsFalse(r.End.Absorbed);
                            Assert.That(r.End.LocalPoint.magnitude, Is.EqualTo(a.Radius).Within(0.01f), "소행성 로컬 좌표의 지표 위 점");
                            double timeError = Math.Abs((spawnTime + r.Steps * (double)dt) - truth.HitTime);
                            if (timeError > dt + 0.01) mismatches.Add($"{tag}: 닿은 프레임이 정답 시각과 {timeError:F3}초 다르다 (프레임 길이 {dt})");
                        }
                        else
                        {
                            misses++;
                            if (!r.Meteor.IsAlive) mismatches.Add($"{tag}: 놓쳤는데 운석이 사라졌다");
                        }
                        if (r.Meteor != null && r.Meteor.IsAlive) UnityEngine.Object.DestroyImmediate(r.Meteor.gameObject);
                        if (details.Count < 4 && gameHit) details.Add($"{tag} -> 최소 거리 {truth.MinDistance:F2}m");
                    }
                }
            }
            Assert.IsEmpty(mismatches, string.Join("\n", mismatches));
            Assert.Greater(hits, 5, "닿는 장면이 충분히 섞여 있다");
            Assert.Greater(misses, 5, "놓치는 장면도 충분히 섞여 있다");
            Metric.Log($"운석-소행성 충돌 정답 비교 {name} (dt {dt:0.####}초, 운석 소/대 x 옆 거리 0·100·154·156·200·250·320·450m x 방위 2개): 닿음 {hits} / 놓침 {misses} (경계 {band:F2}m 이내라 건너뜀 {skipped}) 모두 2ms 간격 시간 표본 정답과 일치, 접촉 지점 오차 최대 {worstContact:F4}m (허용 {contactTolerance:F2}m = 호 sagitta {sag:E2}m 의 3배 이상), 직선(현) 근사 최대 오차 {sag:E2}m");
        }

        // ── 실제 Update 루프 (실행 순서: 소행성 -50 이 운석 0 보다 먼저) ──

        [UnityTest]
        public IEnumerator RealUpdateLoop_AMeteorHitsTheAsteroidWhereTheSamplingSaysItShould()
        {
            // 실제 Unity 루프에서 소행성(Update -50)이 운석(Update 0)보다 먼저 움직여 운석이 '이번 프레임의 소행성 위치'와 판정해야 한다.
            // 순서가 거꾸로면 한 프레임 전 소행성 위치로 판정해서 프레임 길이 x 소행성 속도만큼 접촉 지점이 어긋난다: 프레임 길이를 0.5초(소행성 22~16m 이동)로 고정해 변별한다.
            Time.captureDeltaTime = 0.5f;
            yield return null;   // 고정 프레임 길이가 적용된 프레임부터 시작한다
            int hits = 0, misses = 0;
            double worstContact = 0.0;
            var mismatches = new List<string>();
            foreach (string name in new[] { "L1", "H1" })
            {
                Asteroid a = world.AsteroidNamed(name);
                MeteorConfig ms = world.Config.GetMeteor(MeteorSize.Medium);
                double tNominal = 600.0, lead = 9.0, spawnTime = tNominal - lead;
                foreach (double lateral in new[] { 0.0, 100.0, 150.0, 200.0, 320.0 })
                {
                    foreach (double azimuth in new[] { 0.0, 200.0 })
                    {
                        Vector3 spawn = AsteroidCourse.PassingSpawn(Planet.Center, a, ms.fallSpeed, tNominal, lead, lateral, azimuth);
                        CourseTruth truth = AsteroidCourse.Scan(a, Planet.Center, V3d.From(spawn), ms.fallSpeed, ms.visualRadius, spawnTime, 20.0);
                        double contact = a.Radius + ms.visualRadius;
                        if (Math.Abs(truth.MinDistance - contact) < 0.4) continue;   // 경계 근처는 0.5초 프레임의 직선(현) 근사와 갈릴 수 있다

                        world.Gm.SetPlayTime(spawnTime);
                        foreach (Asteroid x in world.Gm.Asteroids) x.UpdateOrbit();   // 점프한 시각으로 직전 위치도 맞춘다
                        Meteor meteor = world.SpawnMeteor(MeteorSize.Medium, spawn);
                        MeteorEnd end = default;
                        bool ended = false;
                        Action<MeteorEnd> handler = e => { end = e; ended = true; };
                        Meteor.Ended += handler;
                        int guard = 0;
                        while (meteor != null && meteor.IsAlive && world.Gm.PlayTime < spawnTime + 20.0 && guard++ < 200) yield return null;
                        Meteor.Ended -= handler;

                        string tag = $"{name} 옆 {lateral}m 방위 {azimuth}도";
                        bool gameHit = ended && end.AsteroidImpact;
                        if (gameHit != truth.Hit) mismatches.Add($"{tag}: 게임 {(gameHit ? "닿음" : "놓침")} / 정답 {(truth.Hit ? "닿음" : "놓침")}");
                        else if (gameHit)
                        {
                            hits++;
                            double arc = OrbitTestUtil.AngleDeg(V3d.From(end.LocalPoint), truth.ContactDirection) * Math.PI / 180.0 * a.Radius;
                            worstContact = Math.Max(worstContact, arc);
                            if (arc > 0.1) mismatches.Add($"{tag}: 접촉 지점 오차 {arc:F2}m (소행성 한 프레임 이동 {OrbitMath.Speed(a.OrbitRadius, a.Orbit.periodSeconds) * 0.5:F1}m)");
                        }
                        else misses++;
                        if (meteor != null && meteor.IsAlive) UnityEngine.Object.DestroyImmediate(meteor.gameObject);
                    }
                }
            }
            Time.captureDeltaTime = 0f;
            Assert.IsEmpty(mismatches, string.Join("\n", mismatches));
            Assert.Greater(hits, 4, "닿는 장면이 섞여 있다");
            Assert.Greater(misses, 2, "놓치는 장면도 섞여 있다");
            Metric.Log($"실제 Update 루프(프레임 0.5초 고정)의 운석-소행성 충돌: 장면 {hits + misses}개(닿음 {hits} / 놓침 {misses}) 모두 시간 표본 정답과 일치, 접촉 지점 오차 최대 {worstContact:F4}m (실행 순서가 거꾸로면 소행성 22m/16m 이동만큼 어긋난다)");
        }

        // ── 소행성이 움직이며 다가오는 경우 / 큰 dt 터널링 ────────

        [TestCase(1f / 60f)]
        [TestCase(0.5f)]
        [TestCase(10f)]
        public void AnAsteroidSweepingIntoAStationaryMeteor_IsAHit_EvenWhenOneFrameMovesItFartherThanItsDiameter(float dt)
        {
            // 운석 낙하 속도를 0.01 m/s 로 낮춰 거의 제자리에 둔다: 소행성(44.5 m/s)이 혼자 다가와 부딪힌다.
            // dt 10초 프레임은 소행성이 445m(지름 300m 보다 큼)를 움직이는 프레임이다 - 프레임 끝 위치만 보면 통과해 버린다.
            world.Dispose();
            world = TestWorld.Create(c => c.meteors[0].fallSpeed = 0.01f, asteroids: true);
            Asteroid a = world.AsteroidNamed("L3");
            MeteorConfig ms = world.Config.GetMeteor(MeteorSize.Small);
            double tNominal = 300.0;
            Vector3 spawn = AsteroidCourse.PassingSpawn(Planet.Center, a, ms.fallSpeed, tNominal, 0.0, 0.0, 0.0);   // 소행성이 tNominal 에 도착할 바로 그 지점에 운석을 둔다
            double span = Math.Max(1.0, dt);
            double spawnTime = tNominal - 10.5 * span;   // 프레임 끝이 접촉 구간(tNominal 앞뒤 3.4초)에 걸리지 않게 반 프레임 어긋나게 시작한다
            double window = 21.0 * span;
            CourseTruth truth = AsteroidCourse.Scan(a, Planet.Center, V3d.From(spawn), ms.fallSpeed, ms.visualRadius, spawnTime, window);
            Assert.IsTrue(truth.Hit, "테스트 전제: 정답은 닿는다");

            // 프레임 끝 위치만 보는 판정이라면 어떤가 (대조군): 각 프레임 끝에서 소행성 중심과 운석 중심의 거리가 접촉 거리 이하인 적이 있는가
            double contact = a.Radius + ms.visualRadius;
            bool endpointOnlyHit = false;
            int frames = (int)Math.Ceiling(window / dt);
            for (int i = 1; i <= frames; i++)
            {
                double t = spawnTime + i * (double)dt;
                if ((V3d.From(spawn) - OrbitTestUtil.D(a.ExactCenterAt(t))).Length <= contact) endpointOnlyHit = true;
            }

            Result r = Run(MeteorSize.Small, spawn, spawnTime, dt, window);
            Assert.IsTrue(r.Ended && r.End.AsteroidImpact, "소행성이 운석 쪽으로 다가와 부딪힌다");
            Assert.AreSame(a, r.End.Asteroid);
            double arc = OrbitTestUtil.AngleDeg(V3d.From(r.End.LocalPoint), truth.ContactDirection) * Math.PI / 180.0 * a.Radius;
            double tolerance = Math.Max(0.05, 3.0 * SagittaFor(a, dt));
            Assert.Less(arc, tolerance, "접촉 지점: 소행성 앞면 (진행 방향 쪽)");
            Assert.Greater(V3d.Dot(truth.ContactDirection, (OrbitTestUtil.D(a.ExactCenterAt(truth.HitTime + 0.5)) - OrbitTestUtil.D(a.ExactCenterAt(truth.HitTime - 0.5))).Normalized), 0.9, "정답: 소행성의 진행 방향 쪽 면이 운석에 닿는다");
            if (dt >= 10f) Assert.IsFalse(endpointOnlyHit, "대조군: 프레임 끝 위치만 봤다면 이 큰 프레임에서는 통과해 버린다");
            Metric.Log($"소행성이 정지한 운석에 다가와 부딪힘(L3, dt {dt}초: 프레임당 소행성 이동 {44.5058 * dt:F1}m / 지름 300m): 게임 닿음, 접촉 지점 오차 {arc:F4}m (허용 {tolerance:F2}m), 프레임 끝 위치만 보는 판정이었다면 {(endpointOnlyHit ? "닿음" : "통과")}");
        }

        [Test]
        public void ABigFrame_ThatCarriesTheMeteorFarPastTheAsteroid_StillHitsIt()
        {
            // 한 프레임(5초)에 운석이 225m(소형 45 m/s) 떨어지고 소행성이 222m 움직인다: 운석이 소행성 중심 위 300m 에서 아래 75m 로 지나간다.
            Asteroid a = world.AsteroidNamed("H2");
            MeteorConfig ms = world.Config.GetMeteor(MeteorSize.Small);
            double tNominal = 600.0;
            Vector3 spawn = AsteroidCourse.PassingSpawn(Planet.Center, a, ms.fallSpeed, tNominal, 2.5, 0.0, 0.0);   // 도착 2.5초 전 = 소행성 중심 바로 위를 지나기 112m 전
            double spawnTime = tNominal - 2.5;
            CourseTruth truth = AsteroidCourse.Scan(a, Planet.Center, V3d.From(spawn), ms.fallSpeed, ms.visualRadius, spawnTime, 10.0);
            Assert.IsTrue(truth.Hit);
            Result r = Run(MeteorSize.Small, spawn, spawnTime, 5f, 10.0);
            Assert.IsTrue(r.Ended && r.End.AsteroidImpact, "한 프레임에 소행성을 스쳐 지나가도 놓치지 않는다");
            Assert.AreEqual(1, r.Steps, "첫 프레임에 끝난다");
            Metric.Log($"큰 프레임(5초): 운석 225m 낙하 + 소행성 {31.4159 * 5:F0}m 이동의 한 프레임에서 닿음 (스텝 {r.Steps}), 정답 닿은 시각 PlayTime {truth.HitTime:F3}초 (프레임 {spawnTime:F1}~{spawnTime + 5:F1}초)");
        }

        // ── 피해 반경 / 카운터 / 행성 ────────────────────────────

        /// <summary>from 방향에서 heading(from 에 수직으로 투영한 접선 방향) 쪽으로 구(반지름 bodyRadius) 표면을 따라 meters 만큼 간 방향</summary>
        static Vector3 Around(Vector3 from, float meters, Vector3 heading, float bodyRadius)
        {
            Vector3 up = from.normalized;
            Vector3 tangent = Vector3.ProjectOnPlane(heading, up).normalized;
            Vector3 axis = Vector3.Cross(up, tangent).normalized;
            return Quaternion.AngleAxis(meters / bodyRadius * Mathf.Rad2Deg, axis) * up;
        }

        static Vector3 Around(Vector3 from, float meters, float headingDeg, float bodyRadius)
        {
            Vector3 up = from.normalized;
            Vector3 baseTangent = Vector3.ProjectOnPlane(Vector3.forward, up);
            if (baseTangent.sqrMagnitude < 1e-6f) baseTangent = Vector3.ProjectOnPlane(Vector3.right, up);
            Vector3 tangent = Quaternion.AngleAxis(headingDeg, up) * baseTangent.normalized;
            Vector3 axis = Vector3.Cross(up, tangent).normalized;
            return Quaternion.AngleAxis(meters / bodyRadius * Mathf.Rad2Deg, axis) * up;
        }

        [TestCase(MeteorSize.Small)]
        [TestCase(MeteorSize.Medium)]
        [TestCase(MeteorSize.Large)]
        public void AnImpactOnTheAsteroid_DestroysOnlyTheBuildingsInsideTheDamageRadius_AndTheCountersSayWhatHappened(MeteorSize size)
        {
            Asteroid a = world.AsteroidNamed("L1");
            Asteroid other = world.AsteroidNamed("L2");
            MeteorConfig ms = world.Config.GetMeteor(size);
            double tNominal = 250.0;
            Vector3 spawn = AsteroidCourse.PassingSpawn(Planet.Center, a, ms.fallSpeed, tNominal, 9.0, 20.0, 40.0);   // 중심에서 20m 비껴 맞는 코스
            double spawnTime = tNominal - 9.0;
            CourseTruth truth = AsteroidCourse.Scan(a, Planet.Center, V3d.From(spawn), ms.fallSpeed, ms.visualRadius, spawnTime, 20.0);
            Assert.IsTrue(truth.Hit, "테스트 전제: 이 코스는 소행성에 닿는다");
            Vector3 contactLocal = truth.ContactDirection.ToFloat();   // 소행성은 회전하지 않으니 월드 방향 = 로컬 방향

            // 건물: 접촉 지점에서 지표를 따라 피해 반경 r 의 0 / 50% / 98% 안쪽 3개, 102% / 150% / 250% 바깥쪽 3개
            float r = ms.damageRadius;
            float[] insideDistances = { 0f, r * 0.5f, r * 0.98f };
            float[] outsideDistances = { r * 1.02f, r * 1.5f, r * 2.5f };
            var inside = new List<Building>();
            var outside = new List<Building>();
            for (int i = 0; i < 3; i++)
            {
                BuildingKind kind = i % 2 == 0 ? BuildingKind.Turret : BuildingKind.Extractor;
                inside.Add(world.SpawnBuilding(a, kind, Around(contactLocal, insideDistances[i], i * 120f, a.Radius)));
                outside.Add(world.SpawnBuilding(a, kind, Around(contactLocal, outsideDistances[i], i * 120f + 60f, a.Radius)));
            }
            // 대조군: 같은 소행성의 반대편 / 다른 소행성 위 / 행성 위 (행성에서 가장 가까운 지점) 건물은 상관없다
            Building farSide = world.SpawnBuilding(a, BuildingKind.Turret, -contactLocal);
            Building onOther = world.SpawnBuilding(other, BuildingKind.Turret, contactLocal);
            Building onPlanet = world.SpawnBuilding(Planet, BuildingKind.Turret, (a.Center - Planet.Center).normalized);
            float lifeBefore = Planet.Life;
            Vector3 centerBefore = a.transform.position;

            Result res = Run(size, spawn, spawnTime, 1f / 60f, 20.0);
            Assert.IsTrue(res.Ended && res.End.AsteroidImpact);
            Assert.IsFalse(res.Meteor.IsAlive, "운석은 소멸");
            Assert.IsTrue(inside.All(b => b.IsDestroyed), "피해 반경 안의 시설은 전부 파괴");
            Assert.IsTrue(outside.All(b => !b.IsDestroyed), "피해 반경 밖의 시설은 멀쩡");
            Assert.IsFalse(farSide.IsDestroyed);
            Assert.IsFalse(onOther.IsDestroyed, "다른 소행성의 건물은 월드 좌표상 가까워도 건드리지 않는다");
            Assert.IsFalse(onPlanet.IsDestroyed, "행성 위 건물은 건드리지 않는다");
            Assert.AreEqual(lifeBefore, Planet.Life, "행성 생명력은 줄지 않는다");
            Assert.AreEqual(1, world.Gm.Stats.AsteroidImpacts, "소행성 충돌 카운터");
            Assert.AreEqual(0, world.Gm.Stats.MeteorImpacts, "행성 충돌 카운터는 그대로");
            Assert.AreEqual(0, world.Gm.Stats.MeteorsShotDown);
            Assert.AreEqual(0, world.Gm.Stats.MeteorsAbsorbed);
            Assert.AreEqual(3, world.Gm.Stats.BuildingsDestroyed);
            Assert.AreEqual(0, Debris.All.Count, "소행성 충돌은 파편을 만들지 않는다");
            Assert.IsTrue(a != null && a.gameObject.activeInHierarchy, "소행성에는 생명력이 없다 - 그대로 남는다");
            Assert.Greater(Vector3.Distance(centerBefore, a.transform.position), 1f, "소행성은 계속 궤도를 돈다 (충돌해도 소행성은 영향이 없다)");
            Assert.AreEqual(5, Asteroid.Active.Count);
            double arc = OrbitTestUtil.AngleDeg(V3d.From(res.End.LocalPoint), truth.ContactDirection) * Math.PI / 180.0 * a.Radius;
            Assert.Less(arc, 0.05, "충돌 지점");
            Metric.Log($"소행성 충돌 {size}: 피해 반경 {r}m, 중심에서 20m 비껴 맞는 코스(운석 {ms.fallSpeed} m/s), 접촉 지점 오차 {arc:F4}m -> 안쪽 {inside.Count}개 중 {inside.Count(b => b.IsDestroyed)}개 파괴, 바깥쪽 {outside.Count}개 중 {outside.Count(b => b.IsDestroyed)}개 파괴, 반대편 · 다른 소행성 · 행성 위 건물 파괴 {farSide.IsDestroyed}/{onOther.IsDestroyed}/{onPlanet.IsDestroyed}, " +
                       $"행성 생명력 {lifeBefore} -> {Planet.Life}, 카운터 AsteroidImpacts {world.Gm.Stats.AsteroidImpacts} / MeteorImpacts {world.Gm.Stats.MeteorImpacts} / 격추 {world.Gm.Stats.MeteorsShotDown} / 흡수 {world.Gm.Stats.MeteorsAbsorbed} / 파편 {Debris.All.Count}개, MeteorEnd(AsteroidImpact {res.End.AsteroidImpact}, Impacted {res.End.Impacted}, Absorbed {res.End.Absorbed}, 소행성 {res.End.Asteroid.DisplayName})");
        }

        [Test]
        public void AMeteorOnTheWayToThePlanet_StillHitsThePlanetAsBefore_WhenNoAsteroidIsInTheWay()
        {
            Vector3 dir = TestWorld.Dir(40f, 20f);
            Building below = world.SpawnBuilding(BuildingKind.Turret, dir);
            MeteorConfig ms = world.Config.GetMeteor(MeteorSize.Medium);
            Meteor meteor = world.SpawnMeteor(MeteorSize.Medium, Planet.Center + dir * (Planet.Radius + 400f));
            int steps = 0;
            while (meteor.IsAlive && steps < 5000)
            {
                world.StepSky(1f / 30f);
                meteor.Advance(1f / 30f);
                steps++;
            }
            Assert.IsFalse(meteor.IsAlive);
            Assert.IsTrue(below.IsDestroyed);
            Assert.AreEqual(1, world.Gm.Stats.MeteorImpacts);
            Assert.AreEqual(0, world.Gm.Stats.AsteroidImpacts);
            Assert.That(Planet.Life, Is.EqualTo(Planet.MaxLife - ms.planetDamage).Within(1e-4f), "행성 생명력 감소는 그대로");
            Metric.Log($"소행성이 있어도 행성 충돌은 그대로: 고도 400m 중형 운석 {steps}프레임(1/30초) 뒤 지표 충돌, 건물 파괴 {below.IsDestroyed}, 행성 생명력 {Planet.MaxLife} -> {Planet.Life}, MeteorImpacts {world.Gm.Stats.MeteorImpacts} / AsteroidImpacts {world.Gm.Stats.AsteroidImpacts}");
        }

        [Test]
        public void TheMeteorKeepsFallingStraightTowardThePlanet_NoPullFromTheAsteroidGravity()
        {
            // 소행성 바로 옆(접촉 거리 밖 200m)을 스치는 운석: 소행성 중력의 영향을 받지 않고 직선으로 계속 떨어진다 (낙하 방향 불변, 속도 불변)
            Asteroid a = world.AsteroidNamed("L1");
            MeteorConfig ms = world.Config.GetMeteor(MeteorSize.Small);
            double tNominal = 500.0;
            Vector3 spawn = AsteroidCourse.PassingSpawn(Planet.Center, a, ms.fallSpeed, tNominal, 9.0, 220.0, 100.0);
            double spawnTime = tNominal - 9.0;
            CourseTruth truth = AsteroidCourse.Scan(a, Planet.Center, V3d.From(spawn), ms.fallSpeed, ms.visualRadius, spawnTime, 18.0);
            Assert.IsFalse(truth.Hit, "전제: 놓치는 코스");
            Assert.Less(truth.MinDistance, 260.0, "전제: 소행성 곁을 스친다 (최소 거리 " + truth.MinDistance.ToString("F1") + "m)");

            world.SetSky(spawnTime);
            Meteor meteor = world.SpawnMeteor(MeteorSize.Small, spawn);
            V3d c = V3d.From(Planet.Center);
            V3d direction0 = (V3d.From(spawn) - c).Normalized;
            double worstDirection = 0.0, worstSpeed = 0.0;
            V3d last = V3d.From(meteor.transform.position);
            for (int i = 0; i < 1080; i++)   // 18초
            {
                world.StepSky(1f / 60f);
                meteor.Advance(1f / 60f);
                V3d now = V3d.From(meteor.transform.position);
                worstDirection = Math.Max(worstDirection, OrbitTestUtil.AngleDeg((now - c).Normalized, direction0));
                worstSpeed = Math.Max(worstSpeed, Math.Abs((now - last).Length * 60.0 - ms.fallSpeed));
                last = now;
            }
            Assert.IsTrue(meteor.IsAlive);
            Assert.Less(worstDirection, 1e-4, "낙하 방향(행성 중심에서 본 방향)은 그대로 (도)");
            Assert.Less(worstSpeed, 0.2, "낙하 속도는 설정 그대로 (프레임 이동량을 float 위치 차이로 재서 1mm x 60 = 0.06 m/s 의 양자화 잡음이 있다)");
            Metric.Log($"소행성 곁을 스치는 운석(최소 거리 {truth.MinDistance:F1}m): 18초 동안 낙하 방향 변화 최대 {worstDirection:E2}도, 속도 오차 최대 {worstSpeed:F4} m/s (설정 {ms.fallSpeed}) - 소행성 중력의 영향 없음");
        }

        // ── 충돌 이펙트 ──────────────────────────────────────────

        [Test]
        public void TheImpactEffectOnAnAsteroid_RidesWithIt_WhileAPlanetImpactEffectStaysInTheWorld()
        {
            // 소행성은 44~31 m/s 로 움직이므로 월드에 고정된 이펙트는 0.7초 동안 30m 가량 뒤처진다 (스크린샷 s7v2 에서 발견)
            Asteroid a = world.AsteroidNamed("L1");
            MeteorConfig ms = world.Config.GetMeteor(MeteorSize.Large);
            double tNominal = 250.0;
            Vector3 spawn = AsteroidCourse.PassingSpawn(Planet.Center, a, ms.fallSpeed, tNominal, 9.0, 10.0, 0.0);
            Result r = Run(MeteorSize.Large, spawn, tNominal - 9.0, 1f / 60f, 20.0);
            Assert.IsTrue(r.Ended && r.End.AsteroidImpact);

            Transform fx = null;
            int count = 0;
            foreach (Transform child in FxRunner.Instance.transform) if (child.name == "ImpactFx") { fx = child; count++; }
            foreach (Transform child in a.transform) if (child.name == "ImpactFx") { fx = child; count++; }
            Assert.AreEqual(1, count, "충돌 이펙트 하나");
            Assert.AreSame(a.transform, fx.parent, "소행성의 자식 (소행성과 함께 움직인다)");
            Vector3 contactWorld = a.Center + a.transform.rotation * r.End.LocalPoint;
            Assert.Less(Vector3.Distance(fx.position, contactWorld), 0.01f, "이펙트의 중심 = 충돌 지점");
            Vector3 localBefore = fx.localPosition;
            for (int i = 0; i < 6; i++) world.StepSky(0.5f);   // 3초 = 소행성이 130m 이상 이동
            Assert.Less(Vector3.Distance(fx.localPosition, localBefore), 1e-5f, "로컬 위치 불변");
            Vector3 contactNow = a.Center + a.transform.rotation * r.End.LocalPoint;
            Assert.Less(Vector3.Distance(fx.position, contactNow), 0.01f, "소행성이 움직여도 이펙트는 그 충돌 지점에 붙어 있다");
            Assert.Greater(Vector3.Distance(contactWorld, contactNow), 100f, "그동안 충돌 지점은 월드에서 100m 넘게 움직였다");

            // 행성 충돌의 이펙트는 이전처럼 FxRunner 아래 월드에 고정된다
            Vector3 dir = TestWorld.Dir(40f, 20f);
            Meteor planetHit = world.SpawnMeteor(MeteorSize.Small, Planet.Center + dir * (Planet.Radius + 50f));
            for (int i = 0; i < 200 && planetHit.IsAlive; i++) planetHit.Advance(0.1f);
            Transform planetFx = null;
            foreach (Transform child in FxRunner.Instance.transform) if (child.name == "ImpactFx") planetFx = child;
            Assert.IsNotNull(planetFx, "행성 충돌 이펙트는 FxRunner 아래");
            Assert.AreSame(FxRunner.Instance.transform, planetFx.parent);
            Metric.Log($"소행성 충돌 이펙트: 소행성의 자식이라 3초(충돌 지점의 월드 이동 {Vector3.Distance(contactWorld, contactNow):F0}m) 뒤에도 충돌 지점과 {Vector3.Distance(fx.position, contactNow):E2}m 이내, 행성 충돌 이펙트는 이전처럼 월드 고정(FxRunner 의 자식)");
        }

        // ── 보호막 돔과의 순서 ───────────────────────────────────

        [TestCase(1f / 60f)]
        [TestCase(1f)]
        public void ADomeOnTheAsteroid_AbsorbsTheMeteorBeforeItReachesTheSurface(float dt)
        {
            Asteroid a = world.AsteroidNamed("H1");
            MeteorConfig ms = world.Config.GetMeteor(MeteorSize.Small);
            double tNominal = 350.0;
            Vector3 spawn = AsteroidCourse.PassingSpawn(Planet.Center, a, ms.fallSpeed, tNominal, 9.0, 10.0, 0.0);
            double spawnTime = tNominal - 9.0;
            CourseTruth truth = AsteroidCourse.Scan(a, Planet.Center, V3d.From(spawn), ms.fallSpeed, ms.visualRadius, spawnTime, 20.0);
            Assert.IsTrue(truth.Hit, "전제: 돔이 없으면 소행성에 부딪힌다");
            Vector3 contactLocal = truth.ContactDirection.ToFloat();

            world.SetSky(spawnTime);
            Building shield = world.SpawnBuilding(a, BuildingKind.ShieldGenerator, contactLocal);
            Building power = world.SpawnBuilding(a, BuildingKind.ExtractorTier2, Around(contactLocal, 20f, 90f, a.Radius));
            Assert.IsTrue(world.Gm.Power.Connect(power, shield));
            var generator = (ShieldGenerator)shield;
            Assert.IsTrue(generator.IsActive, "전력이 연결된 돔");
            Assert.AreSame(a, generator.Body);

            Result r = Run(MeteorSize.Small, spawn, spawnTime, dt, 20.0);
            Assert.IsTrue(r.Ended, "운석이 끝났다");
            Assert.IsTrue(r.End.Absorbed, "돔이 먼저 막는다 (선분 위 접촉 순서: 돔이 소행성 표면보다 먼저 닿는다)");
            Assert.IsFalse(r.End.AsteroidImpact);
            Assert.AreEqual(1, world.Gm.Stats.MeteorsAbsorbed);
            Assert.AreEqual(0, world.Gm.Stats.AsteroidImpacts);
            Assert.AreEqual(0, world.Gm.Stats.BuildingsDestroyed, "돔 아래 건물은 무사하다");
            Assert.IsFalse(shield.IsDestroyed);
            Metric.Log($"소행성 위 보호막 돔(dt {dt:0.####}초): 정면 코스의 운석을 돔이 막음 (흡수 {world.Gm.Stats.MeteorsAbsorbed}, 소행성 충돌 {world.Gm.Stats.AsteroidImpacts}), 돔 체력 {generator.Health:F0}/{generator.MaxHealth:F0}, 건물 파괴 {world.Gm.Stats.BuildingsDestroyed}개");
        }

        [TestCase(1f)]
        [TestCase(5f)]
        public void ADomeOnTheAsteroid_FollowsItsMotion_SoGrazingMeteorsAreJudgedLikeTheSamplingEvenInBigFrames(float dt)
        {
            // Preserve the original +/-60m positive and negative grazing samples at their 30m fixture radius.
            // Current 80m coverage is checked separately by the default shield collision tests.
            world.Config.shield.radius = 30f;
            // 돔의 중심은 소행성 위의 한 점이라 소행성과 함께 움직인다 (dt 1초에 31m, 5초에 157m). 돔 중심의 움직임을 무시하면 돔 경계를 스치는 운석이 틀리게 판정된다.
            Asteroid a = world.AsteroidNamed("H1");
            MeteorConfig ms = world.Config.GetMeteor(MeteorSize.Medium);
            float domeRadius = world.Config.shield.radius;
            double tNominal = 350.0, lead = 9.0, spawnTime = tNominal - lead;
            double window = Math.Ceiling(20.0 / dt) * dt;
            Vector3 spawn = AsteroidCourse.PassingSpawn(Planet.Center, a, ms.fallSpeed, tNominal, lead, 10.0, 0.0);
            CourseTruth surface = AsteroidCourse.Scan(a, Planet.Center, V3d.From(spawn), ms.fallSpeed, ms.visualRadius, spawnTime, window);
            Assert.IsTrue(surface.Hit, "전제: 돔이 없으면 소행성에 부딪힌다");
            Vector3 contactDir = surface.ContactDirection.ToFloat();
            V3d velocity = (OrbitTestUtil.D(a.ExactCenterAt(tNominal + 0.5)) - OrbitTestUtil.D(a.ExactCenterAt(tNominal - 0.5))).Normalized;
            Vector3 heading = Vector3.ProjectOnPlane(velocity.ToFloat(), contactDir).normalized;
            double sag = SagittaFor(a, dt);
            double band = Math.Max(0.1, 4.0 * sag);

            int absorbedCount = 0, impactCount = 0, skipped = 0;
            var mismatches = new List<string>();
            foreach (float offset in new[] { -60f, -45f, -36f, -33f, -29f, -25f, -15f, 0f, 15f, 25f, 29f, 33f, 36f, 45f, 60f })
            {
                Vector3 domeDir = Around(contactDir, offset, heading, a.Radius);
                // 정답: 운석 중심이 돔 중심(소행성 중심 + 돔 방향 x 소행성 반지름)에서 돔 반지름 + 운석 반지름 안으로 처음 들어오는 시각이 소행성 접촉 시각보다 앞인가
                V3d c = V3d.From(Planet.Center);
                V3d s0 = V3d.From(spawn) - c;
                V3d fall = s0.Normalized;
                double entry = double.NaN, minDistance = double.MaxValue;
                for (double t = spawnTime; t <= spawnTime + window; t += 0.002)
                {
                    V3d meteorPos = c + fall * (s0.Length - ms.fallSpeed * (t - spawnTime));
                    V3d domePos = OrbitTestUtil.D(a.ExactCenterAt(t)) + V3d.From(domeDir) * a.Radius;
                    double d = (meteorPos - domePos).Length;
                    minDistance = Math.Min(minDistance, d);
                    if (double.IsNaN(entry) && d <= domeRadius + ms.visualRadius) entry = t;
                    if (t > surface.HitTime + 1.0) break;
                }
                double reach = domeRadius + ms.visualRadius;
                bool truthAbsorbed = !double.IsNaN(entry) && entry < surface.HitTime;
                if (Math.Abs(minDistance - reach) < band || (!double.IsNaN(entry) && Math.Abs(entry - surface.HitTime) < 0.1)) { skipped++; continue; }

                world.SetSky(spawnTime);
                Building shield = world.SpawnBuilding(a, BuildingKind.ShieldGenerator, domeDir);
                Building power = world.SpawnBuilding(a, BuildingKind.ExtractorTier2, Around(domeDir, 12f, heading, a.Radius));
                world.Gm.Power.Connect(power, shield);
                Result r = Run(MeteorSize.Medium, spawn, spawnTime, dt, window);
                bool gameAbsorbed = r.Ended && r.End.Absorbed;
                bool gameImpact = r.Ended && r.End.AsteroidImpact;
                string tag = $"돔 위치 오프셋 {offset}m (운석-돔 최소 거리 {minDistance:F2}m, 돔 접촉 거리 {reach:F1}m)";
                if (truthAbsorbed && !gameAbsorbed) mismatches.Add($"{tag}: 정답은 돔이 막는다 / 게임은 {(gameImpact ? "소행성에 충돌" : "아직 살아 있음")}");
                else if (!truthAbsorbed && gameAbsorbed) mismatches.Add($"{tag}: 정답은 돔이 못 막는다 / 게임은 막았다");
                if (truthAbsorbed) absorbedCount++; else impactCount++;
                if (r.Meteor != null && r.Meteor.IsAlive) UnityEngine.Object.DestroyImmediate(r.Meteor.gameObject);
                shield.Dismantle();
                power.Dismantle();
            }
            Assert.IsEmpty(mismatches, string.Join("\n", mismatches));
            Assert.Greater(absorbedCount, 3, "돔이 막는 장면이 섞여 있다");
            Assert.Greater(impactCount, 3, "돔이 못 막고 소행성에 부딪히는 장면도 섞여 있다");
            Metric.Log($"소행성 위 돔의 움직임(dt {dt}초: 돔 중심 프레임당 {OrbitMath.Speed(a.OrbitRadius, a.Orbit.periodSeconds) * dt:F0}m 이동): 돔 위치를 접촉 지점 둘레 -60~60m 로 옮긴 장면 {absorbedCount + impactCount}개 (돔이 막음 {absorbedCount} / 소행성 충돌 {impactCount}, 경계 {band:F2}m 이내라 건너뜀 {skipped}) 모두 시간 표본 정답과 일치");
        }

        // ── 비용 ─────────────────────────────────────────────────

        [Test]
        public void TheCollisionCheck_OfFiveAsteroidsAnd240Meteors_CostsLittlePerFrame()
        {
            const int meteors = 240;
            const int frames = 300;
            const float dt = 1f / 60f;
            double withAsteroids = MeasureAdvanceMs(true, meteors, frames, dt, out int hitsWith);
            double without = MeasureAdvanceMs(false, meteors, frames, dt, out int hitsWithout);
            double extra = withAsteroids - without;
            Assert.AreEqual(0, hitsWith, "측정 장면의 운석은 소행성 근처를 지나지 않는다 (충돌로 운석이 줄지 않았다)");
            Assert.AreEqual(0, hitsWithout);
            Assert.Less(withAsteroids, 3.0, "운석 240개 Advance 가 프레임당 3ms 를 넘으면 안 된다");
            Metric.Log($"운석-소행성 충돌 검사 비용(PlayMode, 운석 {meteors}개 x 소행성 5개 = 프레임당 {meteors * 5}번 판정, {frames}프레임, 소행성 Update 5개 별도): Advance 240개 합계 소행성 있음 {withAsteroids:F4}ms/프레임 · 없음 {without:F4}ms/프레임 -> 소행성 때문에 늘어난 비용 {extra:F4}ms/프레임 (운석 한 개당 {extra / meteors * 1000.0:F2}us)");
        }

        double MeasureAdvanceMs(bool asteroids, int meteors, int frames, float dt, out int deaths)
        {
            world.Dispose();
            world = TestWorld.Create(asteroids: asteroids);
            var rng = new System.Random(240);
            var list = new List<Meteor>();
            for (int i = 0; i < meteors; i++)
            {
                // 소행성 궤도 껍질(반지름 8500 · 12000)을 가로지르되 소행성 위치와는 멀리 떨어진 방향/고도
                Vector3 dir;
                Vector3 pos;
                int guard = 0;
                do
                {
                    dir = SphereMath.RandomUnitVector(rng);
                    float altitude = 2800f + (float)rng.NextDouble() * 5000f;
                    pos = Planet.Center + dir * (Planet.Radius + altitude);
                    guard++;
                }
                while (world.Gm.Asteroids.Any(a => Vector3.Distance(a.transform.position, pos) < 3000f) && guard < 1000);
                list.Add(world.SpawnMeteor((MeteorSize)(i % 3), pos));
            }
            // 워밍업
            for (int i = 0; i < 20; i++)
            {
                world.StepSky(dt);
                foreach (Meteor m in list) m.Advance(dt);
            }
            var sw = new Stopwatch();
            for (int f = 0; f < frames; f++)
            {
                world.StepSky(dt);
                sw.Start();
                for (int i = 0; i < list.Count; i++) list[i].Advance(dt);
                sw.Stop();
            }
            deaths = list.Count(m => m == null || !m.IsAlive);
            return sw.Elapsed.TotalMilliseconds / frames;
        }
    }
}
