using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 좌표 정밀도 측정 (2차 1B단계). 판정 기준: 어느 항목이든 0.01m 이상이면 완화를 도입한다.
    ///  (b) 행성 자전을 3600초(216000프레임) 따라가는 동안의 로컬 좌표 드리프트
    ///      - 개선 전 방식(월드 좌표에 프레임마다 델타를 곱함)을 그대로 재현해 함께 잰다.
    ///  (c) 행성 반대편 / 중심에서 12000m / 14000m / 20000m 지점에서 플레이어를 프레임당 0.0005m 로 느리게 걸리며
    ///      월드 위치 양자화(프레임 간 이동량의 기대값 대비 오차), 카메라 위치/회전의 프레임 간 떨림, 정점 위치 양자화(CPU float 변환 재현)
    /// </summary>
    public class PrecisionPlayTests
    {
        const float R = 6000f;
        const float Dt = 1f / 60f;
        const double ThresholdMeters = 0.01;
        TestWorld world;

        [TearDown]
        public void TearDown() => world?.Dispose();

        static double Distance(Vector3 a, Vector3 b) => (V3d.From(a) - V3d.From(b)).Length;

        // ── (b) 자전 추종 드리프트 ────────────────────────────

        [Test]
        public void FollowingThePlanetRotationFor3600Seconds_HasNoDrift_UnlikeTheOldDeltaFollowing()
        {
            world = TestWorld.Create();
            Planet planet = world.Planet;
            float spin = world.Config.planet.rotationSpeedDeg; // 0.8°/초
            const int frames = 216000;                           // 3600초 x 60fps
            float stepDeg = spin * Dt;                            // 프레임당 자전 증분 (float 로 확정)

            PlayerController standing = world.SpawnPlayer(TestWorld.Dir(30f, 40f));        // 서 있는 플레이어 (Moved 이벤트만)
            PlayerController stepping = world.SpawnPlayer(TestWorld.Dir(-80f, 15f));       // 서 있는 플레이어 (매 프레임 Step 도 호출 = 실제 게임)
            Debris hovering = Debris.Spawn(planet.Center + TestWorld.Dir(120f, -35f) * (R + 50f), 5); // 낙하 중인 파편(여기서는 Fall 을 부르지 않아 허공에 머문다)
            Assert.IsNotNull(hovering);
            stepping.Step(Dt, Vector2.zero, false, 0f);

            // 개선 전 방식 재현: 월드 위치에 매 프레임 Moved 델타를 곱한다 (1A 의 PlayerController/Debris 가 하던 일)
            Vector3 oldPlayer = standing.transform.position;
            Vector3 oldDebris = hovering.transform.position;
            planet.Moved += d =>
            {
                oldPlayer = d.MultiplyPoint3x4(oldPlayer);
                oldDebris = d.MultiplyPoint3x4(oldDebris);
            };

            Vector3 localStanding0 = planet.transform.InverseTransformPoint(standing.transform.position);
            Vector3 localStepping0 = planet.transform.InverseTransformPoint(stepping.transform.position);
            Vector3 localDebris0 = planet.transform.InverseTransformPoint(hovering.transform.position);
            Vector3 localOldPlayer0 = localStanding0, localOldDebris0 = localDebris0;

            double oldPlayerMax = 0, oldDebrisMax = 0, standingMax = 0, steppingMax = 0, debrisMax = 0;
            double standingEarly = 0, standingLate = 0; // 처음 10% / 마지막 10% 구간의 최대: 시간이 갈수록 커지는가(= 드리프트)
            var sw = Stopwatch.StartNew();
            for (int f = 1; f <= frames; f++)
            {
                planet.Rotate(stepDeg);
                stepping.Step(Dt, Vector2.zero, false, 0f);
                if (f % 120 == 0 || f == frames)
                {
                    oldPlayerMax = Math.Max(oldPlayerMax, Distance(planet.transform.InverseTransformPoint(oldPlayer), localOldPlayer0));
                    oldDebrisMax = Math.Max(oldDebrisMax, Distance(planet.transform.InverseTransformPoint(oldDebris), localOldDebris0));
                    double standingNow = Distance(planet.transform.InverseTransformPoint(standing.transform.position), localStanding0);
                    standingMax = Math.Max(standingMax, standingNow);
                    if (f <= frames / 10) standingEarly = Math.Max(standingEarly, standingNow);
                    if (f > frames - frames / 10) standingLate = Math.Max(standingLate, standingNow);
                    steppingMax = Math.Max(steppingMax, Distance(planet.transform.InverseTransformPoint(stepping.transform.position), localStepping0));
                    debrisMax = Math.Max(debrisMax, Distance(planet.transform.InverseTransformPoint(hovering.transform.position), localDebris0));
                }
            }
            sw.Stop();

            double oldPlayerFinal = Distance(planet.transform.InverseTransformPoint(oldPlayer), localOldPlayer0);
            double oldDebrisFinal = Distance(planet.transform.InverseTransformPoint(oldDebris), localOldDebris0);
            double standingFinal = Distance(planet.transform.InverseTransformPoint(standing.transform.position), localStanding0);
            double steppingFinal = Distance(planet.transform.InverseTransformPoint(stepping.transform.position), localStepping0);
            double debrisFinal = Distance(planet.transform.InverseTransformPoint(hovering.transform.position), localDebris0);

            Metric.Log($"자전 추종 드리프트(3600초 = {frames}프레임, 행성 {spin}°/초 x 3600 = {spin * 3600f:F0}° 회전, 반지름 {R}m) - 개선 전(월드 좌표에 델타 곱셈): 서 있는 플레이어 최대 {oldPlayerMax:F4}m / 최종 {oldPlayerFinal:F4}m, 낙하 중 파편 최대 {oldDebrisMax:F4}m / 최종 {oldDebrisFinal:F4}m (기준 {ThresholdMeters}m)");
            Metric.Log($"자전 추종 드리프트(3600초) - 개선 후(천체 로컬 좌표 저장 + 매 프레임 월드 포즈 재계산, 행성 자전은 double 누적각): 서 있는 플레이어(Moved만) 최대 {standingMax:F5}m / 최종 {standingFinal:F5}m, 서 있는 플레이어(매 프레임 Step) 최대 {steppingMax:F5}m / 최종 {steppingFinal:F5}m, 낙하 중 파편 최대 {debrisMax:F5}m / 최종 {debrisFinal:F5}m, 서 있는 플레이어(Moved만) 오차 최대: 처음 10% 구간 {standingEarly:F5}m -> 마지막 10% 구간 {standingLate:F5}m (커지지 않으면 드리프트 아님, 반올림 잡음), 시뮬레이션 실행 {sw.Elapsed.TotalSeconds:F1}초");

            Assert.Less(standingMax, ThresholdMeters, "서 있는 플레이어(Moved)의 로컬 드리프트");
            Assert.Less(steppingMax, ThresholdMeters, "서 있는 플레이어(Step)의 로컬 드리프트");
            Assert.Less(debrisMax, ThresholdMeters, "낙하 중 파편의 로컬 드리프트");
            Assert.AreEqual((double)stepDeg * frames, planet.SpinDegrees, 1e-6, "자전 각도는 double 로 누적 (프레임당 증분은 float 값 그대로)");
        }

        // ── (c) 먼 좌표의 양자화 / 떨림 ──────────────────────

        sealed class Scenario
        {
            public string Name;
            public double Distance;       // 원점에서 플레이어까지 거리
            public bool OnPlanet;
        }

        static readonly Scenario[] Scenarios =
        {
            new Scenario { Name = "행성 반대편 지표", Distance = 6000, OnPlanet = true },
            new Scenario { Name = "고도 6000m (소행성 낮은 궤도)", Distance = 12000 },
            new Scenario { Name = "고도 8000m (소행성 높은 궤도/운석 생성 고도)", Distance = 14000 },
            new Scenario { Name = "고도 14000m (참고)", Distance = 20000 },
        };

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void SlowWalking_FarFromTheOrigin_HasPositionAndCameraJitterBelowTheThreshold(int index)
        {
            Scenario sc = Scenarios[index];
            const float perFrame = 0.0005f;
            world = TestWorld.Create(c => c.player.moveSpeed = perFrame / Dt); // 프레임당 0.0005m
            Planet planet = world.Planet;
            Camera cam = world.CreateCamera();
            Vector3 startDir = SphereMath.PushAwayFromPoles(new Vector3(0.329f, 0.819f, -0.470f), planet.Axis, 25f);
            Vector3 dir = -startDir; // 행성 반대편 방향

            PlayerController p;
            TestBody rock = null;
            if (sc.OnPlanet)
            {
                p = world.SpawnPlayer(dir);
            }
            else
            {
                // 행성 위 소행성 모양의 작은 천체(반지름 100m)를 원점에서 sc.Distance - 100 에 두고 그 위 꼭대기에 선다.
                var go = new GameObject("TestBody");
                world.Track(go);
                rock = go.AddComponent<TestBody>();
                rock.BodyRadius = 100f;
                rock.BodyGravity = 8f;
                go.transform.position = dir * (float)(sc.Distance - 100.0);
                p = world.SpawnPlayer(dir);
                p.PlaceOnSurface(rock, dir);
            }
            var rig = p.GetComponent<PlayerCameraRig>();
            rig.SetMode(CameraMode.FirstPerson);

            // 몸이 지표에 안착하도록 한 프레임
            p.Step(Dt, Vector2.zero, false, 0f);
            rig.Place(Dt);

            const int frames = 1200;
            double bodyRadius = sc.OnPlanet ? R : 100.0;
            double expectedRotation = perFrame / bodyRadius; // 곡면 위를 걸을 때 프레임마다 자세가 도는 각 (라디안)
            double worstMove = 0, worstCamMove = 0, worstCamVsPlayer = 0, worstRot = 0, worstRotJitterMeters = 0, worstAltitude = 0;
            Vector3 lastPos = p.transform.position, lastCam = cam.transform.position;
            Vector3 startPos = p.transform.position;
            Quaternion lastRot = cam.transform.rotation;
            double totalMoved = 0;
            for (int f = 0; f < frames; f++)
            {
                p.Step(Dt, new Vector2(0f, 1f), false, 0f);
                rig.Place(Dt);

                Vector3 pos = p.transform.position, cpos = cam.transform.position;
                double moved = Distance(pos, lastPos);
                double camMoved = Distance(cpos, lastCam);
                totalMoved += moved;
                worstMove = Math.Max(worstMove, Math.Abs(moved - perFrame));
                worstCamMove = Math.Max(worstCamMove, Math.Abs(camMoved - perFrame));
                worstCamVsPlayer = Math.Max(worstCamVsPlayer, Distance(cpos - lastCam, pos - lastPos));
                worstAltitude = Math.Max(worstAltitude, Math.Abs(p.Altitude));

                Quaternion dq = cam.transform.rotation * Quaternion.Inverse(lastRot);
                double angle = 2.0 * Math.Atan2(new V3d(dq.x, dq.y, dq.z).Length, Math.Abs(dq.w));
                double rotErr = Math.Abs(angle - expectedRotation);
                worstRot = Math.Max(worstRot, rotErr);
                worstRotJitterMeters = Math.Max(worstRotJitterMeters, rotErr * 10.0); // 10m 앞 물체가 화면에서 흔들리는 거리
                lastPos = pos; lastCam = cpos; lastRot = cam.transform.rotation;
            }

            double ulpHalf = FloatUlp((float)sc.Distance) * 0.5;
            double netError = Math.Abs(Distance(p.transform.position, startPos) - perFrame * frames); // 순 이동 거리의 오차 (프레임 이동량 합은 반올림 잡음이 더해져 부풀려진다)
            Metric.Log($"느린 걷기 정밀도 [{sc.Name}, 원점에서 {sc.Distance}m, 프레임당 {perFrame}m x {frames}프레임, float ULP {FloatUlp((float)sc.Distance):E3}m]: " +
                       $"프레임 간 이동량의 기대값({perFrame}m) 대비 오차 최대 {worstMove:E3}m (프레임 이동량 합 {totalMoved:F4}m(반올림 잡음 포함), 순 이동 {Distance(p.transform.position, startPos):F4}m / 기대 {perFrame * frames:F4}m, 순 이동 오차 {netError:E3}m), 카메라 위치 프레임 간 이동 오차 최대 {worstCamMove:E3}m, " +
                       $"카메라-플레이어 이동 불일치 최대 {worstCamVsPlayer:E3}m, 카메라 회전 떨림(기대 회전 대비) 최대 {worstRot * Mathf.Rad2Deg:E3}° (10m 앞에서 {worstRotJitterMeters:E3}m), 고도 오차 최대 {worstAltitude:E3}m");

            Assert.Less(worstMove, ThresholdMeters, sc.Name + ": 월드 위치 양자화");
            Assert.Less(worstCamMove, ThresholdMeters, sc.Name + ": 카메라 위치 떨림");
            Assert.Less(worstCamVsPlayer, ThresholdMeters);
            Assert.Less(worstRotJitterMeters, ThresholdMeters, sc.Name + ": 카메라 회전 떨림(10m 앞 환산)");
            Assert.Less(worstAltitude, 0.02);
            Assert.Less(netError, ThresholdMeters, sc.Name + ": 순 이동 거리 오차");
            Assert.That(worstMove, Is.LessThan(4 * ulpHalf * 2 + 1e-6), "양자화 오차는 float ULP 몇 개 수준이어야 한다");
        }

        /// <summary>float 한 칸(ULP)의 크기</summary>
        public static double FloatUlp(float x)
        {
            int bits = BitConverter.SingleToInt32Bits(x);
            return BitConverter.Int32BitsToSingle(bits + 1) - (double)x;
        }

        // ── 정점 위치 양자화 (렌더 경로의 float 변환을 CPU 에서 재현) ──────

        [Test]
        public void VertexWorldPositions_OfAnObjectOnTheRotatingPlanet_AreQuantizedFarBelowTheThreshold()
        {
            world = TestWorld.Create();
            Planet planet = world.Planet;
            float spin = world.Config.planet.rotationSpeedDeg;
            Vector3 startDir = SphereMath.PushAwayFromPoles(new Vector3(0.329f, 0.819f, -0.470f), planet.Axis, 25f);
            PlayerController p = world.SpawnPlayer(-startDir);
            Camera cam = world.CreateCamera();
            var rig = p.GetComponent<PlayerCameraRig>();
            rig.SetMode(CameraMode.FirstPerson);

            // 플레이어 앞 3m 지표 위 큐브 (행성의 자식) - 렌더러가 쓰는 localToWorld 행렬로 정점을 변환한다
            Building turret = world.SpawnBuilding(BuildingKind.Turret, world.Offset(-startDir, 3f, p.transform.forward));
            MeshFilter mf = TestWorld.AddProbeCube(turret); // 아트 모델 메시는 정점을 읽을 수 없어(Read/Write 꺼짐) 정점을 읽을 수 있는 큐브를 건물에 붙여 쓴다
            Vector3[] verts = mf.sharedMesh.vertices;
            Transform mt = mf.transform;
            Vector3[] localInPlanet = new Vector3[verts.Length];
            for (int i = 0; i < verts.Length; i++) localInPlanet[i] = planet.transform.InverseTransformPoint(mt.TransformPoint(verts[i]));

            double worstWorld = 0, worstCamSpace = 0;
            const int frames = 600;
            for (int f = 0; f < frames; f++)
            {
                planet.Rotate(spin * Dt);
                p.Step(Dt, Vector2.zero, false, 0f);
                rig.Place(Dt);
                Physics.SyncTransforms();

                Matrix4x4 toWorld = mt.localToWorldMatrix;
                Matrix4x4 toCamera = cam.transform.worldToLocalMatrix;
                double ang = planet.SpinDegrees * Math.PI / 180.0;
                // 정확한 값(double): 행성 로컬 좌표를 자전축 둘레로 누적각만큼 돌린다 (행성은 원점에서 제자리 회전)
                V3d axis = V3d.From(planet.Axis).Normalized;
                Quaternion cq = cam.transform.rotation;
                V3d camPos = V3d.From(cam.transform.position);
                for (int i = 0; i < verts.Length; i++)
                {
                    Vector3 wf = toWorld.MultiplyPoint3x4(verts[i]);          // 렌더러가 하는 float 변환
                    V3d exact = Rodrigues(V3d.From(localInPlanet[i]), axis, ang);
                    worstWorld = Math.Max(worstWorld, (V3d.From(wf) - exact).Length);

                    Vector3 cf = toCamera.MultiplyPoint3x4(wf);                // 카메라 공간 (float)
                    // 카메라 자세/위치는 float 값 그대로 두고, 정점만 정확한 값으로 카메라 공간에 옮긴다
                    V3d exactCam = RotateInverse(cq, exact - camPos);
                    worstCamSpace = Math.Max(worstCamSpace, (V3d.From(cf) - exactCam).Length);
                }
            }

            Metric.Log($"정점 위치 양자화(행성 반대편, 큐브 정점 {verts.Length}개 x {frames}프레임, 행성 자전 중, CPU float 행렬 변환으로 재현): 월드 정점 위치 오차(정확한 double 값 대비) 최대 {worstWorld:E3}m, 카메라 공간 정점 위치 오차 최대 {worstCamSpace:E3}m (기준 {ThresholdMeters}m, float ULP at 6000 = {FloatUlp(6000f):E3}m)");
            Assert.Less(worstWorld, ThresholdMeters);
            Assert.Less(worstCamSpace, ThresholdMeters);
        }

        /// <summary>쿼터니언 q 의 역회전을 double 로 적용 (카메라 월드 -> 카메라 공간)</summary>
        static V3d RotateInverse(Quaternion q, V3d v)
        {
            var u = new V3d(-q.x, -q.y, -q.z); // 켤레 쿼터니언의 벡터부
            V3d t = V3d.Cross(u, v) * 2.0;
            return v + t * q.w + V3d.Cross(u, t);
        }

        static V3d Rodrigues(V3d v, V3d axis, double angleRad)
        {
            double c = Math.Cos(angleRad), s = Math.Sin(angleRad);
            V3d cross = V3d.Cross(axis, v);
            double dot = V3d.Dot(axis, v);
            return v * c + cross * s + axis * (dot * (1 - c));
        }
    }
}
