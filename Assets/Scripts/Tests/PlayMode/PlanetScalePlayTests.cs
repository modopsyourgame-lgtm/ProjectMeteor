using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace ProjectMeteor.Tests
{
    /// <summary>6000m 행성의 규모 검증: 시작점 -> 정반대 지점 걷기 시간/오차, 큰 구에 대한 레이캐스트 정밀도</summary>
    public class PlanetScalePlayTests
    {
        const float R = 6000f;
        TestWorld world;

        [TearDown]
        public void TearDown() => world?.Dispose();

        /// <summary>실제 게임 시작점: 씬의 항성광이 바로 위에서 비치는 지점에서 자전축 극을 피한 방향</summary>
        static Vector3 GameStartDirection(Planet planet, GameConfig config)
        {
            Vector3 sunForward = Quaternion.Euler(55f, -35f, 0f) * Vector3.forward; // PrototypeBuilder 의 Sun 회전
            return SphereMath.PushAwayFromPoles(-sunForward, planet.Axis, config.planet.spawnPoleClearanceDeg);
        }

        [Test]
        public void WalkingFromTheStartToTheOppositePoint_TakesAboutThirtyNineMinutes_AlongAGreatCircle()
        {
            world = TestWorld.Create();
            Planet planet = world.Planet;
            Vector3 startDir = GameStartDirection(planet, world.Config);
            PlayerController p = world.SpawnPlayer(startDir);

            float speed = world.Config.player.moveSpeed;
            const float dt = 1f / 60f;
            Vector3 antipode = planet.Center - startDir * R;
            double theory = Math.PI * R / speed;

            var sw = Stopwatch.StartNew();
            int steps = 0, bestStep = 0;
            float best = float.MaxValue, maxAltitude = 0f, maxTilt = 0f;
            Vector3 startPos = p.transform.position;
            // 대원 경로 이탈: 출발 지점과 정반대 지점을 지나는 대원(평면) 에서 벗어난 거리의 최댓값
            Vector3 planeNormal = Vector3.zero;
            double maxOffPlane = 0, travelled = 0, travelledAtBest = 0;
            Vector3 previous = startPos;
            while (steps < 400000)
            {
                p.Step(dt, new Vector2(0f, 1f), false, 0f);
                steps++;
                Vector3 pos = p.transform.position;
                travelled += Vector3.Distance(pos, previous);
                previous = pos;

                maxAltitude = Mathf.Max(maxAltitude, Mathf.Abs(p.Altitude));
                Vector3 radial = (pos - planet.Center).normalized;
                maxTilt = Mathf.Max(maxTilt, SphereMath.AngleBetween(p.transform.up, radial));

                if (steps == 600) planeNormal = Vector3.Cross(startPos - planet.Center, pos - planet.Center).normalized;
                if (steps > 600) maxOffPlane = Math.Max(maxOffPlane, Math.Abs(Vector3.Dot(pos - planet.Center, planeNormal)));

                float d = Vector3.Distance(pos, antipode);
                if (d < best)
                {
                    best = d;
                    bestStep = steps;
                    travelledAtBest = travelled;
                }
                else if (d > best + 100f)
                {
                    break; // 정반대 지점을 지나쳤다
                }
            }
            sw.Stop();

            double seconds = bestStep * (double)dt;
            double minutes = seconds / 60.0;
            Assert.That(seconds, Is.InRange(1800.0, 3000.0), "목표: 30~50분 사이");
            Assert.That(seconds - theory, Is.InRange(-0.2, 1.0), "이론값(πR / 속도)과의 차이는 가속 구간 손실(약 0.07초) 정도");
            Assert.Less(maxAltitude, 0.02f, "걷는 내내 고도 유지");
            Assert.Less(maxTilt, 0.05f, "up 벡터가 반지름 방향에 정렬");
            Assert.Less(best, 2f, "정반대 지점에 도착");

            Metric.Log($"시작점->정반대 지점 걷기(실제 PlayerController.Step, moveSpeed {speed}, 전진, 고정 dt 1/60초): {bestStep}걸음 = {seconds:F3}초 ({(int)minutes}분 {seconds - (int)minutes * 60:F1}초), " +
                       $"이론 πR/속도 = {theory:F3}초 ({(int)(theory / 60)}분 {theory - (int)(theory / 60) * 60:F1}초), 차이 {seconds - theory:F3}초, 30~50분 목표 충족 {(seconds >= 1800 && seconds <= 3000)}");
            Metric.Log($"정반대 걷기 오차: 최대 고도 오차 {maxAltitude:E3}m, up 벡터-반지름 방향 정렬 오차 최대 {maxTilt:F5}°, 도착 지점과 정반대 지점 사이 거리 {best:F4}m, 대원 평면에서 벗어난 거리 최대 {maxOffPlane:F4}m, 도착까지 걸은 거리(프레임 이동량 합) {travelledAtBest:F2}m (이론 πR {Math.PI * R:F2}m), 시뮬레이션 실행 {sw.Elapsed.TotalSeconds:F2}초");
        }

        // ── 레이캐스트 정밀도 ─────────────────────────────────

        /// <summary>1차의 float 식 (|oc|² - r² 를 float 로): 개선 전 정밀도를 비교하려고 남긴 참고용 구현</summary>
        static bool RaySphereFloat(Ray ray, Vector3 center, float radius, out float t)
        {
            Vector3 oc = ray.origin - center;
            float b = Vector3.Dot(oc, ray.direction);
            float c = oc.sqrMagnitude - radius * radius;
            float disc = b * b - c;
            t = 0f;
            if (disc < 0f) return false;
            float s = Mathf.Sqrt(disc);
            float t0 = -b - s, t1 = -b + s;
            if (t0 >= 0f) { t = t0; return true; }
            if (t1 >= 0f) { t = t1; return true; }
            return false;
        }

        static double RaySphereTruth(Ray ray, Vector3 center, double radius)
        {
            V3d oc = V3d.From(ray.origin) - V3d.From(center);
            V3d dir = V3d.From(ray.direction);
            double b = V3d.Dot(oc, dir);
            double c = V3d.Dot(oc, oc) - radius * radius;
            double disc = b * b - c;
            if (disc < 0) return double.NaN;
            double s = Math.Sqrt(disc);
            if (-b - s >= 0) return -b - s;
            return -b + s >= 0 ? -b + s : double.NaN;
        }

        [Test]
        public void RaycastsAgainstTheBigSphere_MatchTheAnalyticIntersection_ForPistolBuildAndCameraRanges()
        {
            world = TestWorld.Create();
            Planet planet = world.Planet;
            Physics.SyncTransforms();
            float pistolRange = world.Config.pistol.range;
            float cameraRadius = world.Config.player.cameraCollisionRadius;

            var rng = new System.Random(2024);
            int rays = 0, hitsChecked = 0, sphereChecked = 0;
            double worstPhysics = 0, worstSphereCast = 0, worstDouble = 0, worstFloat = 0, worstPhysicsGrazing = 0;
            double worstPhysicsSteep = 0, worstHitscan = 0;
            int physicsMissed = 0, hitscanChecked = 0;
            float[] eyeHeights = { 1.65f, 3.65f, 7.65f };

            for (int i = 0; i < 6000; i++)
            {
                Vector3 up = SphereMath.RandomUnitVector(rng);
                Vector3 t0 = Vector3.ProjectOnPlane(Vector3.forward, up).normalized;
                if (t0.sqrMagnitude < 0.5f) t0 = Vector3.ProjectOnPlane(Vector3.right, up).normalized;
                Vector3 heading = Quaternion.AngleAxis((float)(rng.NextDouble() * 360.0), up) * t0;
                float u = (float)rng.NextDouble();
                float pitch = 0.2f + 88.8f * u * u * u; // 수평에 가까운 광선(지평선 근처)을 많이 뽑는다
                Vector3 dir = Quaternion.AngleAxis(pitch, Vector3.Cross(up, heading)) * heading; // 아래로 pitch 도... (cross(up, heading) 축으로 heading 을 아래로 숙인다)
                if (Vector3.Dot(dir, up) > 0f) dir = Quaternion.AngleAxis(-2f * pitch, Vector3.Cross(up, heading)) * dir;
                Vector3 origin = planet.Center + up * (R + eyeHeights[i % eyeHeights.Length]);
                var ray = new Ray(origin, dir.normalized);
                rays++;

                double truth = RaySphereTruth(ray, planet.Center, R);
                if (double.IsNaN(truth)) continue;

                bool ok = SphereMath.RaySphere(ray, planet.Center, R, out float tDouble);
                Assert.IsTrue(ok);
                worstDouble = Math.Max(worstDouble, Math.Abs(tDouble - truth));
                if (RaySphereFloat(ray, planet.Center, R, out float tFloat)) worstFloat = Math.Max(worstFloat, Math.Abs(tFloat - truth));

                if (truth <= pistolRange)
                {
                    if (Physics.Raycast(ray, out RaycastHit hit, pistolRange + 10f))
                    {
                        double err = Math.Abs(hit.distance - truth);
                        worstPhysics = Math.Max(worstPhysics, err);
                        if (pitch < 2f) worstPhysicsGrazing = Math.Max(worstPhysicsGrazing, err);
                        if (pitch >= 10f) worstPhysicsSteep = Math.Max(worstPhysicsSteep, err);
                        hitsChecked++;
                    }
                    else
                    {
                        physicsMissed++;
                    }

                    // 게임이 실제로 쓰는 경로(권총/상호작용): 물리 교점을 분석식으로 보정한다
                    if (Hitscan.Cast(ray, pistolRange + 10f, null, out RaycastHit corrected))
                    {
                        worstHitscan = Math.Max(worstHitscan, Math.Abs(corrected.distance - truth));
                        worstHitscan = Math.Max(worstHitscan, (V3d.From(corrected.point) - (V3d.From(ray.origin) + V3d.From(ray.direction) * truth)).Length);
                        hitscanChecked++;
                    }
                }

                // 3인칭 카메라 충돌: 반지름 0.25 구 스윕 = (R + 0.25) 구와의 광선 교차. 카메라가 머리에서 뒤로 5~6m 물러난다.
                double truthSweep = RaySphereTruth(ray, planet.Center, R + cameraRadius);
                if (!double.IsNaN(truthSweep) && truthSweep <= 8.0 && Physics.SphereCast(ray, cameraRadius, out RaycastHit sh, 12f))
                {
                    worstSphereCast = Math.Max(worstSphereCast, Math.Abs(sh.distance - truthSweep));
                    sphereChecked++;
                }
            }

            Metric.Log($"큰 구 레이캐스트 정밀도(R={R}m, 광선 {rays}개 중 사거리 {pistolRange}m 안 {hitsChecked}개): Physics.Raycast 교점 거리 오차 최대 {worstPhysics:E3}m (수평 2° 이내 {worstPhysicsGrazing:E3}m, 10° 이상 {worstPhysicsSteep:E3}m), " +
                       $"카메라 구 스윕({sphereChecked}개) 오차 최대 {worstSphereCast:E3}m, 분석식 float 구현 오차 최대 {worstFloat:E3}m -> double 구현 {worstDouble:E3}m, 물리 레이캐스트가 분석상 맞는 광선을 놓친 수 {physicsMissed}; " +
                       $"게임이 쓰는 Hitscan.Cast(물리 교점을 분석식으로 보정, {hitscanChecked}개) 교점 오차 최대 {worstHitscan:E3}m");
            Assert.Less(worstHitscan, 0.002, "Hitscan.Cast 는 큰 구에서도 분석 교점과 2mm 이내");
            Assert.AreEqual(0, physicsMissed, "분석적으로 맞는 광선이 물리 레이캐스트에서 빗나가면 안 된다");
            Assert.Greater(hitsChecked, 3000);
            Assert.Less(worstDouble, 1e-3, "분석 교차(SphereMath.RaySphere, double)는 float 변환 수준 오차");
            Assert.Less(worstPhysicsSteep, 0.02, "10° 이상으로 내려다보는 광선(건설/상호작용/카메라 충돌의 일반적인 경우)은 물리 레이캐스트도 2cm 이내");
            Assert.Less(worstSphereCast, 0.02, "3인칭 카메라 충돌(구 스윕, 8m 이내)은 2cm 이내");
            Assert.Less(worstPhysics, 0.5, "권총 사거리(400m) 안 모든 광선(지평선 근처 포함)에서도 50cm 이내 - 지평선 근처 광선의 float 한계는 Phase2Log 에 기록");
        }

        [Test]
        public void BuildingPlacementRay_HitsTheSameGroundPointAsTheAnalyticSphere()
        {
            world = TestWorld.Create();
            Planet planet = world.Planet;
            PlayerController p = world.SpawnPlayer(GameStartDirection(planet, world.Config));
            Physics.SyncTransforms();

            var rng = new System.Random(5);
            double worst = 0;
            int n = 0;
            for (int i = 0; i < 400; i++)
            {
                Vector3 eye = p.transform.position + p.transform.up * 1.65f;
                float bearing = (float)(rng.NextDouble() * 360.0);
                float pitch = 3f + (float)rng.NextDouble() * 80f;
                Vector3 heading = Quaternion.AngleAxis(bearing, p.transform.up) * p.transform.forward;
                Vector3 dir = Quaternion.AngleAxis(pitch, Vector3.Cross(p.transform.up, heading)) * heading;
                var ray = new Ray(eye, dir);
                Placement pl = world.Gm.Buildings.Evaluate(ray, p.transform.position, p.transform.forward, BuildingKind.Turret);
                Assert.AreNotEqual(PlaceResult.NoSurface, pl.Result);
                Assert.AreSame(planet, pl.Body);
                double truth = RaySphereTruth(ray, planet.Center, R);
                Vector3 expected = ray.GetPoint((float)truth);
                // 배치 지점은 지표로 보정된 점 (분석 교점의 바로 아래 구 위)
                worst = Math.Max(worst, Vector3.Distance(pl.Point, planet.Center + (expected - planet.Center).normalized * R));
                Assert.That(Mathf.Abs((pl.Point - planet.Center).magnitude - R), Is.LessThan(0.002f));
                Assert.That(SphereMath.AngleBetween(pl.Normal, (pl.Point - planet.Center).normalized), Is.LessThan(0.001f));
                n++;
            }
            Assert.Less(worst, 0.002);
            Metric.Log($"건설 광선(분석 구 교점, 표본 {n}개): 배치 지점과 분석 교점의 차이 최대 {worst:E2}m");
        }
    }
}
