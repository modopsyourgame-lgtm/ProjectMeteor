using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 탐지 표시 (2차 5단계): 행성 자전과 판정 / 예상 낙하 지점 계산 대 실제 낙하 지점 / 지표의 낙하 지점 표시(링 + 기둥, 풀링, 최대 개수) / HUD 마커 개수 = 탐지 운석 수.
    /// 낙하는 게임 루프와 같은 순서(프레임마다 planet.Rotate 후 Meteor.Advance, 그 뒤 탐지 갱신 · 표시 갱신)로 손으로 돌린다.
    /// </summary>
    public class DetectionDisplayPlayTests
    {
        const float R = 6000f;
        static readonly Vector3 Zone = Vector3.up;

        TestWorld world;

        [TearDown]
        public void TearDown() => world?.Dispose();

        static void FreeRadars(GameConfig c) => c.radar.energyConsumption = 0f;

        static Vector3 Arc(Vector3 center, double meters, float azimuthDeg) => DropZoneTestUtil.AroundCenter(center, meters, R, azimuthDeg);

        static double Meters(Vector3 a, Vector3 b) => DropZoneMath.AngleRad(a, b) * R;

        /// <summary>한 프레임: 행성이 자전하고 살아 있는 모든 운석이 낙하한다 (게임의 Update 순서). 그 뒤 탐지와 표시를 갱신한다.</summary>
        void Frame(float dt)
        {
            world.Planet.Rotate(world.Planet.RotationSpeedDeg * dt);
            foreach (Meteor m in Meteor.Active.ToArray())
            {
                if (m != null) m.Advance(dt);
            }
            world.Gm.Detection.Refresh();
            world.Gm.ImpactMarkers.Refresh();
        }

        // ── 행성 자전과 판정 ────────────────────────────────────

        [Test]
        public void RotatingThePlanet_DoesNotChangeTheJudgement_BecauseRadarsAndImpactPointsAreInPlanetLocalDirections()
        {
            world = TestWorld.Create(FreeRadars);
            Planet planet = world.Planet;
            DetectionSystem det = world.Gm.Detection;
            Radar radar = world.SpawnRadar(Zone);
            radar.TryGetPlanetDirection(planet, out Vector3 radarLocal);

            // 월드 위치를 행성과 같이 돌려 가며 둔 운석 둘 (예상 낙하 지점 = 레이더에서 1200m 안 / 1800m 밖), 고도 1000m
            Vector3 inside = Arc(Zone, 1200.0, 30f), outside = Arc(Zone, 1800.0, 30f);
            Meteor insideMeteor = null, outsideMeteor = null;
            double maxRadarShift = 0.0, maxWorldMove = 0.0;
            Vector3 firstWorld = radar.transform.position;
            int steps = 0, wrong = 0;
            for (float spin = 0f; spin <= 720.001f; spin += 10f)
            {
                if (spin > 0f) planet.Rotate(10f);
                if (insideMeteor != null) { UnityEngine.Object.DestroyImmediate(insideMeteor.gameObject); UnityEngine.Object.DestroyImmediate(outsideMeteor.gameObject); }
                Quaternion rot = planet.transform.rotation;
                insideMeteor = world.SpawnMeteor(MeteorSize.Medium, planet.Center + rot * (inside * (R + 1000f)));
                insideMeteor.SetPredictedImpact(inside);
                outsideMeteor = world.SpawnMeteor(MeteorSize.Medium, planet.Center + rot * (outside * (R + 1000f)));
                outsideMeteor.SetPredictedImpact(outside);
                det.Invalidate();

                radar.TryGetPlanetDirection(planet, out Vector3 now);
                maxRadarShift = Math.Max(maxRadarShift, Meters(radarLocal, now));
                maxWorldMove = Math.Max(maxWorldMove, Vector3.Distance(firstWorld, radar.transform.position));
                steps++;
                if (!insideMeteor.IsTargetable || outsideMeteor.IsTargetable) wrong++;
                if (Math.Abs(det.DetectionAltitudeAt(radarLocal) - 1500.0) > 1e-6) wrong++;
                Assert.AreEqual(1500f, insideMeteor.DetectionAltitude, 1e-3f);
                Assert.AreEqual(500f, outsideMeteor.DetectionAltitude, 1e-3f);
            }
            Assert.AreEqual(0, wrong, "행성이 720도 도는 동안 판정이 한 번도 바뀌지 않는다");
            Assert.Less(maxRadarShift, 0.01, "레이더의 행성 로컬 방향은 자전과 무관하게 일정");
            Assert.Greater(maxWorldMove, 1000.0, "구성: 월드에서는 레이더가 크게 움직였다 (월드 방향으로 판정하면 틀렸을 구성)");
            Metric.Log($"행성 자전과 판정: 10도씩 {steps}번(720도) 돌리는 동안 레이더 월드 위치는 최대 {maxWorldMove:F1}m 움직였지만 행성 로컬 방향 변화는 최대 {maxRadarShift:E2}m, 구역 안 1200m 지점의 운석은 항상 탐지(탐지 고도 1500m)·밖 1800m 지점은 항상 미탐지(500m), 틀린 판정 {wrong}번");
        }

        [TestCase(1499.0, true, TestName = "AFallingMeteor_KeepsBeingCovered_WhenTheRadarIs1499mFromItsImpactPoint")]
        [TestCase(1501.0, false, TestName = "AFallingMeteor_KeepsBeingUncovered_WhenTheRadarIs1501mFromItsImpactPoint")]
        public void AFallingMeteor_OverARotatingPlanet_HasAStableImpactPoint_AndTheJudgementDoesNotChange(double radarArc, bool covered)
        {
            world = TestWorld.Create(FreeRadars); // 자전 0.8도/초 그대로
            Planet planet = world.Planet;
            Vector3 worldDir = TestWorld.Dir(40f, 35f);
            const float altitude = 1200f;
            Meteor meteor = world.SpawnMeteor(MeteorSize.Small, planet.Center + worldDir * (R + altitude)); // 예상 낙하 지점 없음: 자전을 감안한 계산으로 구한다
            Vector3 impact0 = meteor.ImpactLocalDirection;
            double turnedByImpact = planet.RotationSpeedDeg * meteor.SecondsToImpact;
            Assert.Greater(turnedByImpact, 15.0, "구성: 낙하하는 동안 행성이 15도 넘게 돈다 (월드 방향으로 낙하 지점을 잡으면 1.5km 넘게 빗나간다)");
            Radar radar = world.SpawnRadar(Arc(impact0, radarArc, 70f));
            Vector3 radarWorld0 = radar.transform.position;

            double maxDeviation = 0.0;
            int frames = 0, wrong = 0;
            const float dt = 1f / 60f;
            double expected = covered ? 1500.0 : 500.0;
            using (var recorder = new EndRecorder(planet))
            {
                while (meteor.IsAlive && frames < 100000)
                {
                    planet.Rotate(planet.RotationSpeedDeg * dt);
                    meteor.Advance(dt);
                    world.Gm.Detection.Refresh(); // 게임의 Update 순서: 운석 이동 뒤 프레임마다 탐지 갱신 (레이더 위치와 효율을 프레임마다 다시 읽는다)
                    frames++;
                    if (!meteor.IsAlive) break;
                    maxDeviation = Math.Max(maxDeviation, Meters(impact0, meteor.ImpactLocalDirection));
                    if (Math.Abs(meteor.DetectionAltitude - expected) > 1e-3) wrong++;
                }
                Assert.AreEqual(1, recorder.Records.Count);
                Vector3 landed = recorder.Records[0].End.LocalPoint.normalized;
                double landingError = Meters(impact0, landed);
                Assert.AreEqual(0, wrong, "낙하하는 내내 구역 판정이 같다");
                Assert.Less(maxDeviation, 0.01, "낙하 중 예상 낙하 지점이 변하지 않는다 (m)");
                Assert.Less(landingError, 0.05, "실제 충돌 지점(Meteor.Ended 의 LocalPoint)과 처음 계산한 예상 낙하 지점의 차이 (m)");
                double radarMoved = Vector3.Distance(radarWorld0, radar.transform.position);
                Assert.Greater(radarMoved, 1000.0, "구성: 레이더는 월드에서 1km 넘게 움직였다");
                Metric.Log($"자전하는 행성 위 낙하(소형 45m/s, 고도 {altitude}m, {frames}프레임, 행성 {turnedByImpact:F2}도 자전): 레이더를 예상 낙하 지점에서 {radarArc}m 에 두면 구역 {(covered ? "안" : "밖")} -> 낙하 내내 탐지 고도 {expected}m 유지(틀린 프레임 {wrong}), 레이더는 월드에서 {radarMoved:F1}m 움직임, 예상 낙하 지점 변동 최대 {maxDeviation:E2}m, 실제 충돌 지점과의 차이 {landingError:F5}m");
            }
        }

        [Test]
        public void ThePredictedImpactPoint_OfAnUnpredictedMeteor_MatchesTheWaveTarget()
        {
            world = TestWorld.Create(FreeRadars);
            Planet planet = world.Planet;
            double worst = 0.0;
            var lines = new List<string>();
            planet.Rotate(37f);
            for (int i = 0; i < 12; i++)
            {
                Vector3 target = i % 2 == 0 ? TestWorld.Dir(i * 31f, 15f + i * 4f) : DropZoneTestUtil.ZoneCenterFor(planet, i % 4);
                MeteorSize size = (MeteorSize)(i % 3);
                Meteor wave = world.Gm.Waves.SpawnMeteorToTarget(size, target);
                Assert.IsTrue(wave.HasPredictedImpact);
                Assert.AreEqual(0.0, Meters(target, wave.PredictedImpactLocal), 1e-3, "웨이브 운석은 목표를 예상 낙하 지점으로 가진다");
                // 같은 월드 위치에 예상 낙하 지점을 모르는 운석을 하나 더 만들어 계산식으로 구한다
                Meteor plain = world.SpawnMeteor(size, wave.transform.position);
                Assert.IsFalse(plain.HasPredictedImpact);
                double error = Meters(wave.PredictedImpactLocal, plain.ImpactLocalDirection);
                worst = Math.Max(worst, error);
                if (i < 3) lines.Add($"{size} 오차 {error:F5}m");
                planet.Rotate(11f); // 자전 각도를 바꿔 가며
            }
            Assert.Less(worst, 0.01, "계산한 예상 낙하 지점과 웨이브가 정한 목표의 차이 (m)");
            Metric.Log($"예상 낙하 지점 계산식 대 웨이브 목표: 12개(크기 3종, 자전 각도 37~158도) 최대 차이 {worst:F5}m ({string.Join(", ", lines)} ...)");
        }

        // ── 지표의 낙하 지점 표시 ───────────────────────────────

        [Test]
        public void TheImpactMarker_SitsOnTheActualImpactPoint_ForAWaveMeteorAndForAnUnpredictedOne_AndFollowsThePlanet()
        {
            world = TestWorld.Create(); // 레이더 없음: 고도 500m 에서 탐지, 자전 0.8도/초
            Planet planet = world.Planet;
            ImpactMarkerView view = world.Gm.ImpactMarkers;
            DetectionConfig cfg = world.Config.detection;

            Meteor wave = world.Gm.Waves.SpawnMeteorToTarget(MeteorSize.Medium, TestWorld.Dir(120f, 20f));  // 예상 낙하 지점 있음
            Meteor plain = world.SpawnMeteor(MeteorSize.Small, planet.Center + TestWorld.Dir(-60f, -10f) * (R + 8000f)); // 예상 낙하 지점 없음
            var shownAt = new Dictionary<Meteor, Vector3>();
            var detectedAltitude = new Dictionary<Meteor, double>();
            int frames = 0, wrongVisibility = 0, maxSimultaneous = 0;
            double worstPlacement = 0.0;
            using (var recorder = new EndRecorder(planet))
            {
                while (Meteor.Active.Count > 0 && frames < 60000)
                {
                    Frame(1f / 60f);
                    frames++;
                    maxSimultaneous = Math.Max(maxSimultaneous, view.ActiveCount);
                    foreach (Meteor m in new[] { wave, plain })
                    {
                        if (m == null || !m.IsAlive) continue;
                        bool detected = m.AltitudeMeters <= 500.0;
                        bool hasMarker = false;
                        for (int i = 0; i < view.ActiveCount; i++)
                        {
                            ImpactMarker marker = view.ActiveMarker(i);
                            if (marker.Meteor != m) continue;
                            hasMarker = true;
                            if (!shownAt.ContainsKey(m))
                            {
                                shownAt[m] = marker.LocalDirection;
                                detectedAltitude[m] = m.AltitudeMeters;
                            }
                            // 위치: 행성 중심 + 행성 회전 x (방향 x (R + 띄운 높이)), 위쪽 = 지표 법선, 링 반지름 = 피해 반경
                            Vector3 expectedWorld = planet.Center + planet.transform.rotation * (marker.LocalDirection * (R + cfg.impactMarkerLift));
                            worstPlacement = Math.Max(worstPlacement, Vector3.Distance(expectedWorld, marker.transform.position));
                            Assert.Less(SphereMath.AngleBetween(marker.transform.up, (marker.transform.position - planet.Center).normalized), 0.01f, "기둥은 지표 법선 방향 (도)");
                            Assert.AreEqual(m.Settings.damageRadius, marker.RingRadius, 1e-4f, "링 반지름 = 피해 반경");
                        }
                        if (detected != hasMarker) wrongVisibility++;
                    }
                }
                Assert.AreEqual(2, recorder.Records.Count, "두 운석 모두 지표에 닿았다");
                Assert.AreEqual(0, wrongVisibility, "낙하 지점 표시는 고도 500m 이하(탐지)인 동안에만 있다");
                Assert.Less(worstPlacement, 0.01, "표시의 월드 위치가 방향 x (R + 띄운 높이) 와 일치 (m)");

                var lines = new List<string>();
                foreach (var record in recorder.Records)
                {
                    Meteor m = record.End.Meteor;
                    Assert.IsTrue(shownAt.TryGetValue(m, out Vector3 markerDir), "탐지된 뒤 표시가 생겼다");
                    double error = Meters(markerDir, record.End.LocalPoint.normalized);
                    Assert.Less(error, 0.05, m.Size + ": 표시 위치와 실제 낙하 지점(Meteor.Ended 의 LocalPoint)의 차이 (m)");
                    lines.Add($"{(m.HasPredictedImpact ? "웨이브 운석" : "예상 지점 없는 운석")}({m.Size}) 탐지 고도 {detectedAltitude[m]:F3}m 에서 표시, 실제 충돌 지점과 차이 {error:F5}m");
                }
                Assert.AreEqual(0, view.ActiveCount, "운석이 끝나면 표시가 사라진다");
                Assert.AreEqual(maxSimultaneous, view.PoolSize, "표시 객체는 동시에 필요했던 만큼만 만들고 풀에 남는다");
                Assert.GreaterOrEqual(maxSimultaneous, 1);
                Metric.Log($"낙하 지점 표시 대 실제 충돌 지점(낙하 {frames}프레임, 자전 0.8도/초): " + string.Join(" / ", lines) + $" / 표시 위치 오차 최대 {worstPlacement:E2}m, 판정과 어긋난 프레임 {wrongVisibility}, 풀 {view.PoolSize}개(동시 최대 {maxSimultaneous}개)");
            }
        }

        [Test]
        public void TheImpactMarker_IsFixedToTheSurface_SoItTurnsWithThePlanet()
        {
            world = TestWorld.Create();
            Planet planet = world.Planet;
            ImpactMarkerView view = world.Gm.ImpactMarkers;
            Vector3 target = TestWorld.Dir(30f, 40f);
            Meteor meteor = world.Gm.Waves.SpawnMeteorToTarget(MeteorSize.Large, target);
            meteor.Advance((world.Config.wave.spawnAltitude - 300f) / meteor.Settings.fallSpeed); // 고도 300m 근처로 (탐지)
            world.Gm.Detection.Refresh();
            view.Refresh();
            Assert.AreEqual(1, view.ActiveCount);
            ImpactMarker marker = view.ActiveMarker(0);
            Vector3 local0 = marker.transform.localPosition;
            Vector3 world0 = marker.transform.position;
            Assert.AreSame(planet.transform, marker.transform.parent, "행성의 자식");

            planet.Rotate(90f);
            view.Refresh();
            Assert.AreEqual(0.0, Vector3.Distance(local0, marker.transform.localPosition), 1e-3, "행성 로컬 위치는 그대로");
            Vector3 expected = planet.Center + planet.transform.rotation * local0;
            Assert.AreEqual(0.0, Vector3.Distance(expected, marker.transform.position), 5e-3, "월드 위치는 행성과 함께 90도 돌았다");
            Assert.Greater(Vector3.Distance(world0, marker.transform.position), 1000f, "구성: 월드에서는 크게 움직였다");
            Metric.Log($"낙하 지점 표시의 자전 추종: 행성 90도 자전 뒤 월드 위치 {Vector3.Distance(world0, marker.transform.position):F1}m 이동, 행성 로컬 위치 변화 {Vector3.Distance(local0, marker.transform.localPosition):E2}m, 계산한 위치와 차이 {Vector3.Distance(expected, marker.transform.position):E2}m");
        }

        [Test]
        public void TheImpactMarkers_AreCapped_SoonestImpactFirst_AndPooled()
        {
            world = TestWorld.Create(c =>
            {
                c.detection.impactMarkerMax = 4;
                c.detection.hudMarkerMax = 4;
            });
            world.Planet.RotationSpeedDeg = 0f;
            DetectionSystem det = world.Gm.Detection;
            ImpactMarkerView view = world.Gm.ImpactMarkers;

            // 소형 운석 10개: 고도 100~460m (모두 탐지), 고도가 낮을수록 먼저 닿는다. 서로 다른 지점
            var meteors = new List<Meteor>();
            for (int i = 0; i < 10; i++)
            {
                Vector3 dir = Arc(Zone, 60.0 * (i + 1), 36f * i);
                Meteor m = world.SpawnMeteor(MeteorSize.Small, world.Planet.Center + dir * (R + 100f + 40f * ((i * 7) % 10)));
                m.SetPredictedImpact(dir);
                meteors.Add(m);
            }
            det.Refresh();
            Assert.AreEqual(10, det.DetectedCount);
            view.Refresh();
            Assert.AreEqual(4, view.ActiveCount, "표시 최대 개수 4");
            Assert.AreEqual(4, view.PoolSize);

            var expected = meteors.OrderBy(m => m.SecondsToImpact).Take(4).ToList();
            string soonestTimes = string.Join("/", expected.Select(m => m.SecondsToImpact.ToString("F2"))); // 운석을 없애기 전에 적어 둔다
            var shown = new List<Meteor>();
            var instances = new HashSet<int>();
            for (int i = 0; i < view.ActiveCount; i++)
            {
                shown.Add(view.ActiveMarker(i).Meteor);
                instances.Add(view.ActiveMarker(i).GetInstanceID());
            }
            CollectionAssert.AreEquivalent(expected, shown, "낙하가 임박한 순서로 4개");
            Assert.AreEqual(4, instances.Count);

            // 운석이 줄면 표시도 줄고, 늘어도 같은 객체를 다시 쓴다 (새로 만들지 않는다)
            foreach (Meteor m in meteors.Skip(2)) UnityEngine.Object.DestroyImmediate(m.gameObject);
            det.Refresh();
            view.Refresh();
            Assert.AreEqual(2, view.ActiveCount);
            Assert.AreEqual(4, view.PoolSize, "풀 크기는 그대로");
            for (int i = 0; i < 3; i++)
            {
                Vector3 dir = Arc(Zone, 2000.0 + 70.0 * i, 20f);
                Meteor m = world.SpawnMeteor(MeteorSize.Small, world.Planet.Center + dir * (R + 200f));
                m.SetPredictedImpact(dir);
            }
            det.Refresh();
            view.Refresh();
            Assert.AreEqual(4, view.ActiveCount, "남은 2 + 새 3 = 5 중 최대 4");
            Assert.AreEqual(4, view.PoolSize, "객체를 새로 만들지 않고 풀을 재사용");
            for (int i = 0; i < view.ActiveCount; i++) Assert.IsTrue(instances.Contains(view.ActiveMarker(i).GetInstanceID()), "처음 만든 표시 객체를 재사용");
            Metric.Log($"낙하 지점 표시 최대 개수 4: 탐지 운석 10개 -> 표시 4개(지표에 닿을 시간 {soonestTimes}초인 가장 임박한 4개와 일치), 풀 4개 / 운석 8개 제거 -> 표시 2개, 풀 4개 유지 / 새 운석 3개 -> 표시 4개, 풀 4개 (같은 객체 재사용)");
        }

        // ── HUD 마커 ────────────────────────────────────────────

        [UnityTest]
        public IEnumerator TheHudDrawsOneMarkerPerDetectedMeteor_AndNoneForUndetectedOnes_AndFollowsTheDetection()
        {
            world = TestWorld.Create(FreeRadars);
            world.LimitFrameRate(60);
            world.Planet.RotationSpeedDeg = 0f;
            DetectionSystem det = world.Gm.Detection;

            // 지표 위 2m 에서 +Z 쪽을 20도 올려다보는 카메라
            Camera cam = world.CreateCamera();
            cam.aspect = 16f / 9f;
            cam.fieldOfView = 60f;
            Vector3 camPos = world.Planet.Center + Zone * (R + 2f);
            Vector3 forward = new Vector3(0f, Mathf.Sin(20f * Mathf.Deg2Rad), Mathf.Cos(20f * Mathf.Deg2Rad));
            cam.transform.SetPositionAndRotation(camPos, Quaternion.LookRotation(forward, Vector3.up));
            Vector3 right = cam.transform.right, up = cam.transform.up;

            // 탐지될 운석 6개(화면 앞 400m, 고도 약 110~250m) + 미탐지 4개(앞 1500m, 고도 약 630~890m)
            var all = new List<Meteor>();
            float[] nearDx = { -250f, -120f, 0f, 120f, 250f, 60f };
            float[] nearDy = { -20f, 60f, 100f, 40f, -10f, 120f };
            for (int i = 0; i < 6; i++)
            {
                all.Add(world.SpawnMeteor((MeteorSize)(i % 3), camPos + forward * 400f + right * nearDx[i] + up * nearDy[i]));
            }
            float[] farDx = { -200f, -50f, 100f, 250f };
            float[] farDy = { 120f, 200f, 300f, 380f };
            for (int i = 0; i < 4; i++)
            {
                all.Add(world.SpawnMeteor((MeteorSize)(i % 3), camPos + forward * 1500f + right * farDx[i] + up * farDy[i]));
            }
            int expectedDetected = all.Count(m => m.AltitudeMeters <= 500.0);
            Assert.AreEqual(6, expectedDetected, "구성: 탐지될 운석 6개 (고도 500m 이하, 독립 계산)");
            Assert.AreEqual(4, all.Count(m => m.AltitudeMeters > 600.0), "구성: 미탐지 운석 4개");
            foreach (Meteor m in all) Assert.IsTrue(IsInView(cam, m.transform.position), "구성: 모든 운석이 화면 안");

            var hudGo = new GameObject("HUD (Test)");
            world.Track(hudGo);
            HudView hud = hudGo.AddComponent<HudView>();
            yield return null;
            yield return null;
            yield return null;

            Assert.AreEqual(expectedDetected, det.DetectedCount, "탐지 시스템의 탐지 수");
            Assert.AreEqual(expectedDetected, hud.DetectionMarkerCount, "HUD 마커 수 = 탐지 운석 수");
            Assert.AreEqual(expectedDetected, hud.VisibleDetectionMarkerCount, "전부 화면 안이라 모두 보인다");
            var markedMeteors = new List<Meteor>();
            for (int i = 0; i < hud.DetectionMarkerCount; i++)
            {
                Meteor m = hud.DetectionMarkerMeteor(i);
                markedMeteors.Add(m);
                Assert.IsTrue(m.AltitudeMeters <= 500.0, "마커가 붙은 운석은 모두 탐지된 운석");
                Assert.IsTrue(hud.DetectionMarkerShown(i));
                Vector3 vp = cam.WorldToViewportPoint(m.transform.position);
                Assert.AreEqual(vp.x, hud.DetectionMarkerProjectedViewport(i).x, 0.002f, "원래 투영점 가로 = 운석의 화면 위치");
                Assert.AreEqual(vp.y, hud.DetectionMarkerProjectedViewport(i).y, 0.002f, "원래 투영점 세로");
                Vector2 indicated = hud.DetectionMarkerLeaderShown(i) ? hud.DetectionMarkerLeaderEndViewport(i) : hud.DetectionMarkerViewport(i);
                Assert.AreEqual(vp.x, indicated.x, 0.002f, "이동한 마커의 실제 연결선 끝 또는 원위치 마커가 운석을 가리킨다: 가로");
                Assert.AreEqual(vp.y, indicated.y, 0.002f, "운석을 가리키는 위치: 세로");
                StringAssert.IsMatch(@"^\d+m · \d+초$", hud.DetectionMarkerLabel(i), "라벨: '고도m · 남은 시간초'");
                Match match = Regex.Match(hud.DetectionMarkerLabel(i), @"^(\d+)m · (\d+)초$");
                Assert.AreEqual(m.AltitudeMeters, double.Parse(match.Groups[1].Value), 3.0, "라벨의 고도 (정수 반올림, 프레임 이동 몇 m 이내)");
                Assert.AreEqual(m.SecondsToImpact, double.Parse(match.Groups[2].Value), 1.5, "라벨의 낙하까지 남은 시간(초)");
            }
            CollectionAssert.AreEquivalent(all.Take(6).ToList(), markedMeteors, "마커는 탐지된 6개에만 있고 미탐지 4개에는 없다");
            string sampleLabel = hud.DetectionMarkerLabel(0);

            // 레이더가 미탐지 운석의 낙하 지점(앞 1400m 부근)을 덮으면 마커가 늘어난다
            Radar radar = world.SpawnRadar(world.Offset(Zone, 1400f, Vector3.forward));
            yield return null;
            yield return null;
            Assert.AreEqual(10, det.DetectedCount, "레이더 구역(+1000m -> 1500m)에 들어온 4개도 탐지");
            Assert.AreEqual(10, hud.DetectionMarkerCount, "마커 10개");
            Assert.AreEqual(10, hud.VisibleDetectionMarkerCount);

            radar.Break();
            yield return null;
            yield return null;
            Assert.AreEqual(6, hud.DetectionMarkerCount, "레이더가 부서지면 마커가 다시 6개");

            // 마커 최대 개수: 3 으로 줄이면 지표에 닿을 시간이 짧은 3개만
            world.Config.detection.hudMarkerMax = 3;
            yield return null;
            Assert.AreEqual(3, hud.DetectionMarkerCount);
            var soonest = all.Take(6).OrderBy(m => (m.AltitudeMeters - m.Settings.visualRadius) / m.Settings.fallSpeed).Take(3).ToList();
            var capped = new List<Meteor>();
            for (int i = 0; i < hud.DetectionMarkerCount; i++) capped.Add(hud.DetectionMarkerMeteor(i));
            CollectionAssert.AreEquivalent(soonest, capped, "넘으면 낙하가 임박한 3개");
            world.Config.detection.hudMarkerMax = 32;

            // 카메라가 딴 곳을 보면 마커는 그대로 배정되지만 화면에는 그리지 않는다(화면 밖 생략)
            cam.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            yield return null;
            Assert.AreEqual(6, hud.DetectionMarkerCount, "배정된 마커 수는 탐지 운석 수 그대로");
            Assert.AreEqual(0, hud.VisibleDetectionMarkerCount, "화면 밖 운석은 마커를 생략한다");
            Metric.Log($"HUD 마커: 탐지 운석 6개(고도 500m 이하) · 미탐지 4개 -> 마커 {expectedDetected}개 (미탐지에는 없음), 마커 위치 = 운석의 화면 위치(오차 0.002 이내), 라벨 예 '{sampleLabel}' / 레이더 건설 -> 탐지 10개 · 마커 10개 / 파괴 -> 마커 6개 / 최대 개수 3 -> 지표에 닿을 시간이 짧은 3개 / 카메라가 딴 곳을 보면 배정 6개 · 화면에 그린 것 0개");
        }

        // ── HUD 마커와 카메라 자세 (LateUpdate) ─────────────────

        [UnityTest]
        public IEnumerator TheHudMarkers_AreProjectedWithTheCameraPoseOfTheSameFrame_WhenTheViewTurnsALotAndWhenThePlanetSpins()
        {
            world = TestWorld.Create(c =>
            {
                FreeRadars(c);
                c.GetMeteor(MeteorSize.Large).fallSpeed = 0f; // 허공에 세워 둔다: 운석이 움직여서 생기는 차이가 섞이지 않게
            });
            world.LimitFrameRate(60);
            Planet planet = world.Planet;
            float spin = planet.RotationSpeedDeg;
            planet.RotationSpeedDeg = 0f;
            var input = new FakeInput();
            GameInput.Source = input;
            Camera cam = world.CreateCamera();
            cam.aspect = 16f / 9f;
            PlayerController player = world.SpawnPlayer(TestWorld.Dir(0f, 0f)); // 적도: 자전 속도가 가장 큰 곳 (초당 약 84m)
            Vector3 up = player.transform.up, forward = player.transform.forward;
            Vector3 eye = player.transform.position + up * world.Config.player.eyeHeight;

            // 눈높이에서 정면 기준 좌우 90도까지 15도 간격으로 13개: 앞 150m, 눈보다 60m 위 (탐지 고도 500m 안)
            var meteors = new List<Meteor>();
            for (int azimuth = -90; azimuth <= 90; azimuth += 15)
            {
                Vector3 direction = Quaternion.AngleAxis(azimuth, up) * forward;
                Meteor m = world.SpawnMeteor(MeteorSize.Large, eye + direction * 150f + up * 60f);
                m.SetPredictedImpact((m.transform.position - planet.Center).normalized); // 자전 0 일 때 월드 방향 = 로컬 방향
                meteors.Add(m);
            }
            var hudGo = new GameObject("HUD (Test)");
            world.Track(hudGo);
            HudView hud = hudGo.AddComponent<HudView>();
            var staleGo = new GameObject("Stale Camera (Test)");
            world.Track(staleGo);
            Camera stale = staleGo.AddComponent<Camera>();
            stale.enabled = false; // 투영 계산에만 쓴다
            var probeGo = new GameObject("Marker Probe (Test)");
            world.Track(probeGo);
            MarkerLateProbe probe = probeGo.AddComponent<MarkerLateProbe>();
            probe.Cam = cam;
            probe.Stale = stale;
            probe.Hud = hud;
            yield return null;
            yield return null;
            yield return null;
            Assert.AreEqual(meteors.Count, world.Gm.Detection.DetectedCount, "구성: 운석 13개 모두 탐지 (고도 500m 이하)");
            Assert.AreEqual(meteors.Count, hud.DetectionMarkerCount, "HUD 마커 수 = 탐지 운석 수");

            // 1) 한 프레임에 시점을 크게 돌린다: 요 30도 + 상하 10도 (마우스 300 / 100 픽셀 x 감도 0.1)
            input.Look = new Vector2(300f, 100f);
            yield return null; // 이 프레임의 Update 에서 입력이 쓰인다
            input.Look = Vector2.zero;
            int turnFrame = Time.frameCount;
            yield return null; // 다음 프레임: 위 프레임의 LateUpdate(카메라 배치 -> HUD 마커 -> 관찰자)가 끝나 있다
            Assert.IsTrue(probe.TryGet(turnFrame, out MarkerLateProbe.Record turn), "시점을 돌린 프레임의 기록");
            Assert.Greater(turn.TurnedDegrees, 25f, "구성: 그 프레임에 카메라가 크게 돌았다");
            Assert.GreaterOrEqual(turn.Shown, 5, "구성: 마커가 화면에 여럿 보인다");
            Assert.AreEqual(0, turn.ShownMismatch, "화면 안/밖 판정이 그 프레임 끝의 카메라와 같다");
            Assert.Less(turn.FinalError, 1e-4f, "마커 위치 = 같은 프레임 최종 카메라의 WorldToViewportPoint (한 프레임 뒤처지지 않는다)");
            Assert.Greater(turn.StaleError, 0.05f, "대조: 지난 프레임 자세로 투영했다면 뷰포트에서 0.05 이상 어긋났을 장면이다");

            // 2) 시점은 가만히, 행성이 자전한다: 적도의 지표는 초당 약 84m 움직여 카메라가 프레임마다 1m 안팎 옮겨 간다
            planet.RotationSpeedDeg = spin;
            yield return null;
            yield return null;
            int spinFrame = Time.frameCount - 1; // 직전 프레임(LateUpdate 까지 끝남)
            Assert.IsTrue(probe.TryGet(spinFrame, out MarkerLateProbe.Record spun), "자전하는 프레임의 기록");
            Assert.Greater(spun.MovedMeters, 0.3f, "구성: 한 프레임에 카메라가 자전으로 옮겨 갔다 (m)");
            Assert.GreaterOrEqual(spun.Shown, 5);
            Assert.AreEqual(0, spun.ShownMismatch);
            Assert.Less(spun.FinalError, 1e-4f, "자전하는 행성 위에서도 마커 위치 = 같은 프레임 최종 카메라의 투영");
            Assert.Greater(spun.StaleError, 0.002f, "대조: 지난 프레임 자세로 투영했다면 뷰포트에서 0.002 이상 어긋났을 장면이다");

            // 모든 기록 프레임(약 6프레임 이상)에서 마커가 그 프레임의 카메라와 일치
            yield return null;
            float worst = 0f;
            int frames = 0;
            for (int f = turnFrame - 3; f <= Time.frameCount - 1; f++)
            {
                if (!probe.TryGet(f, out MarkerLateProbe.Record rec)) continue;
                frames++;
                Assert.AreEqual(0, rec.ShownMismatch, "프레임 " + f);
                worst = Mathf.Max(worst, rec.FinalError);
            }
            Assert.Less(worst, 1e-4f, "기록한 모든 프레임에서 마커 = 그 프레임의 카메라 투영");
            Metric.Log($"HUD 마커와 카메라(LateUpdate): 시점을 한 프레임에 {turn.TurnedDegrees:F2}도 돌림 -> 마커 {turn.Shown}개 위치 오차 최대 {turn.FinalError:E2} (뷰포트 0~1; 지난 프레임 자세로 투영했다면 {turn.StaleError:F4}) / 행성 자전 {spin}도/초(적도 카메라가 한 프레임에 {spun.MovedMeters:F3}m 이동) -> 마커 {spun.Shown}개 오차 최대 {spun.FinalError:E2} (지난 프레임 자세였다면 {spun.StaleError:F4}) / 기록한 {frames}프레임 전체 오차 최대 {worst:E2}");
        }

        static bool IsInView(Camera cam, Vector3 point)
        {
            Vector3 vp = cam.WorldToViewportPoint(point);
            return vp.z > 0f && vp.x >= 0f && vp.x <= 1f && vp.y >= 0f && vp.y <= 1f;
        }
    }
}
