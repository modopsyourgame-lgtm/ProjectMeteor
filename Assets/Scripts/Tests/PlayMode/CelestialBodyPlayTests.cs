using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 천체 구조(CelestialBody): 목록/Nearest, MoveTo 의 delta, 움직이는 천체 위의 플레이어·파편(천체를 갈아탈 때의 구독 포함),
    /// 건물의 소속 천체와 간격 검사, 충돌 판정의 천체 분리, 전선 표시(천체별 부모 · 천체 간 직선 · 미리보기 기준 천체).
    /// 이동 천체는 테스트 전용 TestBody(공전 + 자전)를 쓴다. 행성은 따로 옮기는 테스트 말고는 원점에 둔다.
    /// 움직임을 보내는 경로는 둘이다: 일반 행렬 곱(TestBody.Step)과 기반 클래스 MoveTo(TestBody.StepViaMoveTo, Planet.Rotate 와 같은 경로).
    /// </summary>
    public class CelestialBodyPlayTests
    {
        const float Dt = 1f / 60f;
        /// <summary>TestBody 의 자전축(0.28, 0.94, 0.19)에서 65° 떨어진 방향. 축과 가까우면 자전해도 표면 점이 거의 안 움직여 검증이 약해진다.</summary>
        static readonly Vector3 FarFromSpinAxis = new Vector3(0.8f, 0.3f, -0.5f);
        TestWorld world;

        /// <summary>
        /// 이 클래스의 시나리오는 "원점의 작은 행성(반지름 150m) 주변에 손으로 배치한 보조 천체(반지름 10~80m)"라는 구성이고
        /// 허용치(1e-3m)는 좌표가 수백 m 이내일 때의 float 오차(약 3e-5m) 기준이다. 반지름 6000m 에서는 float 한 칸이 0.49mm 라
        /// 같은 허용치가 흔들리고 배치 좌표(원점 기준 200~500m)가 행성 안쪽이 되므로, 이 클래스만 행성 반지름을 150m 로 두고 돈다.
        /// (6000m 행성에서의 동작은 PlanetScalePlayTests / PrecisionPlayTests / PlanetSurfacePlayTests 가 따로 검증한다.)
        /// </summary>
        const float SmallPlanetRadius = 150f;

        [SetUp]
        public void SetUp() => world = TestWorld.Create(c => c.planet.radius = SmallPlanetRadius);

        [TearDown]
        public void TearDown() => world.Dispose();

        TestBody MakeBody(Vector3 position, float radius, float gravity)
        {
            var go = new GameObject("TestBody");
            go.transform.position = position;
            var body = go.AddComponent<TestBody>();
            body.BodyRadius = radius;
            body.BodyGravity = gravity;
            world.Track(go);
            return body;
        }

        /// <summary>원점 행성(반지름 150) 바로 바깥을 도는 작은 이동 천체 (반지름 40, 공전 반지름 200 · 5°/초, 자전 40°/초). 좌표가 작아야 float 오차가 테스트 허용치(1e-3m)보다 충분히 작다.</summary>
        TestBody MakeMovingBody()
        {
            TestBody body = MakeBody(Vector3.zero, 40f, 10f);
            body.StartOrbit(Vector3.zero, 200f, 5f, 40f);
            return body;
        }

        /// <summary>두 회전 사이의 각도(도). Quaternion.Angle/Vector3.Angle 은 acos 라 0 근처에서 약 0.02° 단위로 거칠어지므로, 작은 각도에 정확한 atan2 로 잰다.</summary>
        static float RotationErrorDeg(Quaternion a, Quaternion b)
        {
            Quaternion d = Quaternion.Inverse(a) * b;
            float vector = new Vector3(d.x, d.y, d.z).magnitude;
            return 2f * Mathf.Atan2(vector, Mathf.Abs(d.w)) * Mathf.Rad2Deg;
        }

        /// <summary>스케일 없는 포즈 행렬 (localToWorld)</summary>
        static Matrix4x4 Pose(Transform t) => Matrix4x4.TRS(t.position, t.rotation, Vector3.one);

        static bool Has(CelestialBody body)
        {
            for (int i = 0; i < CelestialBody.All.Count; i++)
            {
                if (CelestialBody.All[i] == body) return true;
            }
            return false;
        }

        // ── a) All / Nearest ────────────────────────────────────

        [Test]
        public void Planet_IsACelestialBody_WithTheConfiguredValues()
        {
            Planet planet = world.Planet;
            CelestialBody body = planet;
            Assert.IsTrue(Has(body), "행성이 천체 목록에 있다");
            Assert.AreSame(planet, Planet.Current);
            Assert.AreEqual("행성", body.BodyName);
            Assert.AreEqual(world.Config.planet.radius, body.Radius);
            Assert.AreEqual(world.Config.planet.gravity, body.Gravity);
            Assert.AreEqual(planet.transform.position, body.Center);

            Vector3 above = planet.Center + Vector3.up * (planet.Radius + 50f);
            Assert.That(SphereMath.AngleBetween(body.UpAt(above), Vector3.up), Is.LessThan(1e-3f));
            Assert.That(Vector3.Distance(body.GravityAt(above), Vector3.down * planet.Gravity), Is.LessThan(1e-3f));
            Assert.That(Vector3.Distance(body.SurfacePointBelow(above), planet.Center + Vector3.up * planet.Radius), Is.LessThan(1e-3f));
            float quarter = body.SurfaceDistance(planet.Center + Vector3.up * planet.Radius, planet.Center + Vector3.right * (planet.Radius + 10f));
            Assert.That(quarter, Is.EqualTo(Mathf.PI * 0.5f * planet.Radius).Within(1e-2f));
            Metric.Log($"행성은 CelestialBody: 이름 {body.BodyName}, 반지름 {body.Radius}m, 중력 {body.Gravity}m/s², 지표 1/4 호 길이 {quarter:F4}m (기대 {Mathf.PI * 0.5f * planet.Radius:F4}m)");
        }

        [Test]
        public void All_ListsEveryActiveBody_AndFollowsEnableAndDestroy()
        {
            int baseline = CelestialBody.All.Count;
            Assert.IsTrue(Has(world.Planet));

            TestBody a = MakeBody(new Vector3(400f, 0f, 0f), 80f, 10f);
            TestBody b = MakeBody(new Vector3(0f, 0f, -500f), 60f, 6f);
            Assert.AreEqual(baseline + 2, CelestialBody.All.Count);
            Assert.IsTrue(Has(a) && Has(b));

            a.enabled = false;
            Assert.IsFalse(Has(a), "비활성화하면 목록에서 빠진다");
            Assert.AreEqual(baseline + 1, CelestialBody.All.Count);
            a.enabled = true;
            Assert.IsTrue(Has(a), "다시 활성화하면 돌아온다");
            Assert.AreEqual(baseline + 2, CelestialBody.All.Count);

            Object.DestroyImmediate(b.gameObject);
            Assert.AreEqual(baseline + 1, CelestialBody.All.Count, "파괴하면 목록에서 빠진다");
            Assert.IsTrue(CelestialBody.All.All(x => x != null), "목록에 파괴된 항목이 남지 않는다");
            Metric.Log($"CelestialBody.All: 기준 {baseline}개 -> 천체 2개 추가 {baseline + 2}개 -> 비활성화 1개 {baseline + 1}개 -> 재활성화 {baseline + 2}개 -> 파괴 1개 {baseline + 1}개");
        }

        [Test]
        public void Nearest_PicksTheBodyWithTheShortestDistanceToItsSurface()
        {
            Planet planet = world.Planet;                        // 원점, 반지름 150
            TestBody big = MakeBody(new Vector3(400f, 0f, 0f), 80f, 10f);
            TestBody small = MakeBody(new Vector3(0f, 0f, -300f), 10f, 2f);

            Assert.AreSame(big, CelestialBody.Nearest(big.Center + Vector3.up * (big.Radius + 5f)), "큰 천체 바로 위");
            Assert.AreSame(small, CelestialBody.Nearest(small.Center + Vector3.right * 25f), "작은 천체 바로 옆");
            Assert.AreSame(planet, CelestialBody.Nearest(planet.Center + Vector3.up * (planet.Radius + 20f)), "행성 위 20m");
            Assert.AreSame(planet, CelestialBody.Nearest(planet.Center + Vector3.up * 10f), "행성 안쪽 깊은 곳은 그 행성 소속");
            Assert.AreSame(planet, CelestialBody.Nearest(planet.Center), "행성 중심");

            // 중심까지 거리로 고르면 작은 천체(중심 100m)가 이기지만, 표면까지 거리로는 행성(50m)이 더 가깝다 (작은 천체는 90m)
            Vector3 probe = new Vector3(0f, 0f, -200f);
            Assert.AreSame(planet, CelestialBody.Nearest(probe), "중심이 아니라 표면까지 거리");
            float toPlanet = planet.SignedDistanceToSurface(probe);
            float toSmall = small.SignedDistanceToSurface(probe);
            Metric.Log($"CelestialBody.Nearest: 점 (0,0,-200)에서 행성 표면까지 {toPlanet:F1}m / 작은 천체 표면까지 {toSmall:F1}m (중심까지는 200m / 100m) -> 행성 선택");
        }

        [Test]
        public void Nearest_ReturnsNull_WhenThereAreNoBodies()
        {
            var disabled = CelestialBody.All.ToArray();
            foreach (CelestialBody b in disabled) b.enabled = false;
            try
            {
                Assert.AreEqual(0, CelestialBody.All.Count);
                Assert.IsNull(CelestialBody.Nearest(Vector3.zero));
                Assert.IsFalse(CelestialBody.RaycastNearest(new Ray(new Vector3(0f, 500f, 0f), Vector3.down), out CelestialBody none, out _));
                Assert.IsNull(none);
                Placement p = world.Gm.Buildings.EvaluateAt(Vector3.zero, Vector3.forward, null, BuildingKind.Turret);
                Assert.AreEqual(PlaceResult.NoSurface, p.Result, "천체가 없으면 지을 곳도 없다");
            }
            finally
            {
                foreach (CelestialBody b in disabled)
                {
                    if (b != null) b.enabled = true;
                }
            }
            Metric.Log("천체가 없을 때: Nearest -> null, RaycastNearest -> false, EvaluateAt -> NoSurface");
        }

        // ── b) MoveTo 의 delta ───────────────────────────────────

        /// <summary>월드 원점에서 떨어진 공전 궤도 중심. dp(이동 성분)가 0 이 아닌 상황을 만든다.</summary>
        static readonly Vector3 OffOriginOrbitCenter = new Vector3(150f, -50f, 100f);

        [Test]
        public void MoveTo_Delta_MatchesTheGeneralMatrixDelta_ForOrbitPlusSpinAwayFromTheOrigin()
        {
            // 같은 공전+자전을 하는 천체 둘: 하나는 기반 클래스 MoveTo 로, 다른 하나는 일반 행렬 곱 + 역행렬로 알린다.
            TestBody viaMoveTo = MakeBody(Vector3.zero, 40f, 10f);
            TestBody viaMatrix = MakeBody(Vector3.zero, 40f, 10f);
            viaMoveTo.StartOrbit(OffOriginOrbitCenter, 200f, 5f, 40f);
            viaMatrix.StartOrbit(OffOriginOrbitCenter, 200f, 5f, 40f);

            Matrix4x4 deltaMoveTo = Matrix4x4.identity, deltaMatrix = Matrix4x4.identity;
            int moveToEvents = 0, matrixEvents = 0;
            viaMoveTo.Moved += d => { deltaMoveTo = d; moveToEvents++; };
            viaMatrix.Moved += d => { deltaMatrix = d; matrixEvents++; };

            // 천체 로컬 좌표의 점들: 중심 + 상자 모서리 8개(반지름 40m)
            var localPoints = new System.Collections.Generic.List<Vector3> { Vector3.zero };
            for (int i = 0; i < 8; i++)
            {
                localPoints.Add(new Vector3((i & 1) == 0 ? -40f : 40f, (i & 2) == 0 ? -40f : 40f, (i & 4) == 0 ? -40f : 40f));
            }

            const int steps = 120; // 2초: 공전 10°(현 약 35m), 자전 80°
            float worstMoveTo = 0f, worstMatrix = 0f, worstBetween = 0f, worstNaive = 0f, worstNoTranslation = 0f, worstPoseGap = 0f;
            float orbitTravel = 0f, translationTerm = 0f;
            for (int step = 0; step < steps; step++)
            {
                Matrix4x4 beforeA = Pose(viaMoveTo.transform);
                Matrix4x4 beforeB = Pose(viaMatrix.transform);
                Vector3 startPos = viaMoveTo.Center;
                Quaternion startRot = viaMoveTo.transform.rotation;
                viaMoveTo.StepViaMoveTo(Dt);
                viaMatrix.Step(Dt);
                Matrix4x4 afterA = Pose(viaMoveTo.transform);
                orbitTravel += Vector3.Distance(startPos, viaMoveTo.Center);

                worstPoseGap = Mathf.Max(worstPoseGap, Vector3.Distance(viaMoveTo.Center, viaMatrix.Center), RotationErrorDeg(viaMoveTo.transform.rotation, viaMatrix.transform.rotation));

                // 틀린 식 둘(이 테스트가 잡아낼 수 있는지 확인용): 이동 성분을 (새 위치 - 이전 위치)로 쓴 것, 이동 성분을 빼 먹은 것
                Quaternion dq = viaMoveTo.transform.rotation * Quaternion.Inverse(startRot);
                Matrix4x4 naive = Matrix4x4.TRS(viaMoveTo.Center - startPos, dq, Vector3.one);
                Matrix4x4 noTranslation = Matrix4x4.TRS(Vector3.zero, dq, Vector3.one);
                translationTerm = Mathf.Max(translationTerm, new Vector3(deltaMoveTo.m03, deltaMoveTo.m13, deltaMoveTo.m23).magnitude);

                foreach (Vector3 local in localPoints)
                {
                    Vector3 world0 = beforeA.MultiplyPoint3x4(local);
                    Vector3 truth = afterA.MultiplyPoint3x4(local); // 천체에 붙은 점이 새 포즈에서 있어야 할 월드 좌표
                    worstMoveTo = Mathf.Max(worstMoveTo, Vector3.Distance(deltaMoveTo.MultiplyPoint3x4(world0), truth));
                    worstMatrix = Mathf.Max(worstMatrix, Vector3.Distance(deltaMatrix.MultiplyPoint3x4(beforeB.MultiplyPoint3x4(local)), truth));
                    worstBetween = Mathf.Max(worstBetween, Vector3.Distance(deltaMoveTo.MultiplyPoint3x4(world0), deltaMatrix.MultiplyPoint3x4(world0)));
                    worstNaive = Mathf.Max(worstNaive, Vector3.Distance(naive.MultiplyPoint3x4(world0), truth));
                    worstNoTranslation = Mathf.Max(worstNoTranslation, Vector3.Distance(noTranslation.MultiplyPoint3x4(world0), truth));
                }
            }

            Assert.AreEqual(steps, moveToEvents, "MoveTo 는 한 번에 Moved 를 한 번 보낸다");
            Assert.AreEqual(steps, matrixEvents);
            Assert.Greater(orbitTravel, 30f, "천체가 실제로 공전했다 (원점에서 떨어진 위치에서)");
            Assert.Greater(viaMoveTo.Center.magnitude, 100f, "원점에서 떨어진 곳이라 dp 가 0 이 아니다");
            Assert.Less(worstPoseGap, 1e-3f, "두 천체는 같은 움직임을 했다");
            Assert.Less(worstMoveTo, 1e-3f, "MoveTo 의 delta 를 이전 점에 적용하면 새 포즈의 점");
            Assert.Less(worstMatrix, 1e-3f, "일반 행렬 계산도 같다");
            Assert.Less(worstBetween, 1e-3f, "같은 움직임에서 두 경로의 delta 가 같다");
            Assert.Greater(worstNaive, 1f, "점검: 이동 성분을 (새 위치 - 이전 위치)로 쓰면 이 테스트가 1m 넘게 틀린다고 알아챈다");
            Assert.Greater(worstNoTranslation, 0.3f, "점검: 이동 성분을 빼 먹으면 이 테스트가 알아챈다");
            Metric.Log($"MoveTo delta ({steps}프레임, 궤도 중심 {OffOriginOrbitCenter}, 공전 {orbitTravel:F2}m + 자전 80°): MoveTo 경로 오차 최대 {worstMoveTo:F6}m, 일반 행렬 경로 오차 최대 {worstMatrix:F6}m, 두 경로 delta 차이 최대 {worstBetween:F6}m (이벤트 {moveToEvents}/{matrixEvents}회, delta 이동 성분 최대 {translationTerm:F2}m) / 점검용 틀린 식: (새-이전) 이동 성분 {worstNaive:F3}m, 이동 성분 없음 {worstNoTranslation:F3}m");
        }

        [Test]
        public void PlanetRotate_AwayFromTheOrigin_TurnsAroundItsOwnCenter_AndCarriesWhatStandsOnIt()
        {
            Planet planet = world.Planet;
            planet.transform.position = new Vector3(300f, -200f, 100f); // 알림 없이 원점에서 옮겨 둔다 (공전하는 행성이라고 치고)
            Physics.SyncTransforms();

            Vector3 axisDir = planet.Axis;
            Vector3 standDir = Vector3.Cross(axisDir, Vector3.forward).normalized; // 자전축에서 90° 떨어진 방향: 자전하면 가장 많이 움직인다
            PlayerController player = world.SpawnPlayer(standDir);
            Assert.That(Vector3.Distance(player.transform.position, planet.Center + standDir * planet.Radius), Is.LessThan(1e-3f));
            Vector3 playerLocal0 = planet.transform.InverseTransformPoint(player.transform.position);
            Vector3 playerStart = player.transform.position;

            Matrix4x4 delta = Matrix4x4.identity;
            int events = 0;
            planet.Moved += d => { delta = d; events++; };
            Matrix4x4 before = Pose(planet.transform);
            Vector3 centerBefore = planet.Center;

            const float degrees = 30f;
            planet.Rotate(degrees);
            Matrix4x4 after = Pose(planet.transform);

            Assert.AreEqual(1, events);
            Assert.That(Vector3.Distance(planet.Center, centerBefore), Is.LessThan(1e-4f), "자전은 제자리 회전");
            Quaternion q = Quaternion.AngleAxis(degrees, axisDir);
            Matrix4x4 expected = after * before.inverse;
            float worstAxis = 0f, worstMatrix = 0f;
            Vector3[] worldPoints =
            {
                planet.Center, planet.Center + standDir * planet.Radius, planet.Center + Vector3.forward * planet.Radius,
                planet.Center + new Vector3(0.7f, 0.2f, -0.6f).normalized * planet.Radius, new Vector3(0f, 0f, 0f), new Vector3(500f, 20f, -80f),
            };
            foreach (Vector3 p in worldPoints)
            {
                Vector3 aroundOwnCenter = planet.Center + q * (p - planet.Center); // 행성 중심을 지나는 자전축 둘레의 회전
                worstAxis = Mathf.Max(worstAxis, Vector3.Distance(delta.MultiplyPoint3x4(p), aroundOwnCenter));
                worstMatrix = Mathf.Max(worstMatrix, Vector3.Distance(delta.MultiplyPoint3x4(p), expected.MultiplyPoint3x4(p)));
            }
            Assert.Less(worstAxis, 1e-3f, "delta 는 행성 중심을 지나는 자전축 둘레의 회전 (월드 원점 둘레가 아님)");
            Assert.Less(worstMatrix, 1e-3f, "일반 행렬 계산(after * before.inverse)과 같다");
            Assert.Greater(Vector3.Distance(Vector3.zero, planet.Center), 300f);

            Vector3 playerLocal1 = planet.transform.InverseTransformPoint(player.transform.position);
            float localError = Vector3.Distance(playerLocal1, playerLocal0);
            float upError = SphereMath.AngleBetween(player.transform.up, (player.transform.position - planet.Center).normalized);
            float moved = Vector3.Distance(playerStart, player.transform.position);
            Assert.Greater(moved, 70f, "플레이어가 월드 좌표로는 크게 움직였다 (현 약 77.6m)");
            Assert.Less(localError, 1e-3f, "행성 기준 로컬 좌표 오차");
            Assert.Less(upError, 0.05f);
            Metric.Log($"원점에서 떨어진 행성(중심 {planet.Center}) 자전 {degrees}°: delta 와 '행성 중심 둘레 회전' 차이 최대 {worstAxis:F6}m, 일반 행렬 계산과 차이 최대 {worstMatrix:F6}m, 위에 선 플레이어 월드 이동 {moved:F2}m / 행성 기준 로컬 좌표 오차 {localError:F6}m, 위쪽 정렬 오차 {upError:F5}°");
        }

        // ── c) 움직이는 천체 위의 플레이어 / 파편 ─────────────────

        [TestCase(false, false, TestName = "Player_StandingOnAMovingBody_FollowsTheMovedEventAlone")]
        [TestCase(true, false, TestName = "Player_StandingOnAMovingBody_StaysPutInTheBodyFrame_WithItsOwnStepToo")]
        [TestCase(false, true, TestName = "Player_StandingOnAMovingBody_ViaMoveTo_FollowsTheMovedEventAlone")]
        [TestCase(true, true, TestName = "Player_StandingOnAMovingBody_ViaMoveTo_StaysPutInTheBodyFrame_WithItsOwnStepToo")]
        public void Player_StandingOnAMovingBody_StaysPutInTheBodyFrame(bool alsoStepThePlayer, bool viaMoveTo)
        {
            TestBody rock = MakeMovingBody();
            PlayerController player = world.SpawnPlayer(Vector3.up);
            Assert.AreSame(world.Planet, player.CurrentBody, "기본 천체는 행성");
            player.PlaceOnSurface(rock, FarFromSpinAxis);
            Assert.AreSame(rock, player.CurrentBody);
            player.Step(Dt, Vector2.zero, false, 0f);

            Vector3 rockStart = rock.Center;
            Vector3 startWorld = player.transform.position;
            Vector3 local0 = rock.transform.InverseTransformPoint(startWorld);
            Quaternion localRot0 = Quaternion.Inverse(rock.transform.rotation) * player.transform.rotation;

            // alsoStepThePlayer=false 이면 플레이어의 Step(자세/고도 재정렬)을 아예 부르지 않아 Moved 이벤트 처리만으로 따라가는지 본다.
            float maxPos = 0f, maxUp = 0f, maxRot = 0f, maxAltitude = 0f;
            const int frames = 360; // 6초: 공전 30°, 자전 240°
            for (int i = 0; i < frames; i++)
            {
                rock.Advance(Dt, viaMoveTo);
                if (alsoStepThePlayer) player.Step(Dt, Vector2.zero, false, 0f);

                Vector3 local = rock.transform.InverseTransformPoint(player.transform.position);
                maxPos = Mathf.Max(maxPos, Vector3.Distance(local, local0));
                maxUp = Mathf.Max(maxUp, SphereMath.AngleBetween(player.transform.up, (player.transform.position - rock.Center).normalized));
                Quaternion localRot = Quaternion.Inverse(rock.transform.rotation) * player.transform.rotation;
                maxRot = Mathf.Max(maxRot, RotationErrorDeg(localRot, localRot0));
                maxAltitude = Mathf.Max(maxAltitude, Mathf.Abs(player.Altitude));
            }

            float travelled = Vector3.Distance(startWorld, player.transform.position);
            float rockTravelled = Vector3.Distance(rockStart, rock.Center);
            Assert.Greater(rockTravelled, 80f, "천체가 실제로 공전했다 (6초 · 30° · 반지름 200m 의 현 약 103m)");
            Assert.Greater(travelled, 20f, "월드 좌표로는 플레이어도 크게 움직였다");
            Assert.Less(maxPos, 1e-3f, "천체 기준 로컬 좌표 오차");
            Assert.Less(maxUp, 0.05f, "머리 방향이 천체 중심 반대쪽");
            Assert.Less(maxRot, 0.05f, "천체 기준 자세(바라보는 방향)도 유지");
            Assert.Less(maxAltitude, 0.02f);
            Assert.IsTrue(player.IsGrounded);
            Metric.Log($"이동 천체 위 서 있기({frames}프레임, 플레이어 Step {(alsoStepThePlayer ? "함께 호출" : "없이 Moved 이벤트만")}, 천체 이동 경로 {(viaMoveTo ? "MoveTo" : "일반 행렬 곱")}): 천체 이동 {rockTravelled:F2}m, 플레이어 월드 이동 {travelled:F2}m, 천체 기준 로컬 좌표 오차 최대 {maxPos:F6}m, 위쪽 정렬 오차 최대 {maxUp:F5}°, 자세 오차 최대 {maxRot:F5}°, 고도 오차 최대 {maxAltitude:F5}m");
        }

        [TestCase(false, TestName = "Player_WalkingOnAMovingBody_MatchesWalkingOnAStillOne_InTheBodyFrame")]
        [TestCase(true, TestName = "Player_WalkingOnAMovingBody_ViaMoveTo_MatchesWalkingOnAStillOne_InTheBodyFrame")]
        public void Player_WalkingOnAMovingBody_MatchesWalkingOnAStillOne_InTheBodyFrame(bool viaMoveTo)
        {
            TestBody rock = MakeMovingBody();
            PlayerController player = world.SpawnPlayer(Vector3.up);
            Vector3 dir = FarFromSpinAxis;
            var input = new Vector2(0.3f, 1f);
            const int frames = 180; // 3초

            player.PlaceOnSurface(rock, dir);                    // 1) 천체가 가만히 있을 때
            for (int i = 0; i < frames; i++) player.Step(Dt, input, false, 0f);
            Vector3 stillLocal = rock.transform.InverseTransformPoint(player.transform.position);

            player.PlaceOnSurface(rock, dir);                    // 2) 같은 시작 포즈에서, 천체가 움직일 때 (1에서는 천체를 움직이지 않았다)
            Vector3 startLocal = rock.transform.InverseTransformPoint(player.transform.position);
            for (int i = 0; i < frames; i++)
            {
                rock.Advance(Dt, viaMoveTo);
                player.Step(Dt, input, false, 0f);
            }
            Vector3 movingLocal = rock.transform.InverseTransformPoint(player.transform.position);

            float walked = rock.Radius * SphereMath.AngleBetween(startLocal, stillLocal) * Mathf.Deg2Rad;
            float diff = Vector3.Distance(stillLocal, movingLocal);
            Assert.Greater(walked, 15f, "실제로 걸었다");
            Assert.Less(diff, 1e-3f, "천체 기준으로는 움직이는 천체 위에서 걸어도 같은 곳에 도착");
            Metric.Log($"이동 천체 위 걷기({frames}프레임, 천체 이동 경로 {(viaMoveTo ? "MoveTo" : "일반 행렬 곱")}): 걸은 거리 {walked:F2}m, 정지 천체 결과와 천체 기준 위치 차이 {diff:F6}m");
        }

        [Test]
        public void Jump_UsesTheGravityOfTheBodyTheyStandOn()
        {
            TestBody rock = MakeBody(new Vector3(0f, 0f, -400f), 80f, 10f);
            PlayerController p = world.SpawnPlayer(Vector3.up);
            p.PlaceOnSurface(rock, Vector3.up);
            float height = world.Config.player.jumpHeight;
            float g = rock.Gravity;

            p.Step(Dt, Vector2.zero, false, 0f);
            Assert.IsTrue(p.IsGrounded);
            p.Step(Dt, Vector2.zero, true, 0f);
            float apex = p.Altitude;
            int airSteps = 1;
            while (!p.IsGrounded && airSteps < 600)
            {
                p.Step(Dt, Vector2.zero, false, 0f);
                apex = Mathf.Max(apex, p.Altitude);
                airSteps++;
            }

            float expectedAir = 2f * Mathf.Sqrt(2f * height / g);
            float planetAir = 2f * Mathf.Sqrt(2f * height / world.Planet.Gravity);
            Assert.That(apex, Is.EqualTo(height).Within(0.15f));
            Assert.That(airSteps * Dt, Is.EqualTo(expectedAir).Within(0.08f), "체공 시간은 그 천체의 중력으로");
            Assert.Greater(airSteps * Dt, planetAir + 0.2f, "행성 중력(22)이었다면 훨씬 짧다");
            Metric.Log($"다른 천체 위 점프: 중력 {g}m/s² -> 최고 {apex:F2}m, 체공 {airSteps * Dt:F2}초 (기대 {expectedAir:F2}초, 행성 중력이면 {planetAir:F2}초)");
        }

        [TestCase(false, TestName = "FallingDebris_RidesTheMovingBody_AndLandsBelowTheKillPoint")]
        [TestCase(true, TestName = "FallingDebris_RidesTheMovingBody_ViaMoveTo_AndLandsBelowTheKillPoint")]
        public void FallingDebris_RidesTheMovingBody_AndLandsBelowTheKillPoint(bool viaMoveTo)
        {
            TestBody rock = MakeMovingBody();
            FxConfig fx = world.Config.fx;
            const float altitude = 40f;
            Vector3 dirLocal = FarFromSpinAxis.normalized; // 시작 때 행성 반대쪽 (+X)을 향하므로 가장 가까운 천체는 이 천체
            Vector3 spawn = rock.transform.TransformPoint(dirLocal * (rock.Radius + altitude));

            Debris debris = Debris.Spawn(spawn, 7);
            Assert.IsNotNull(debris);
            Assert.AreSame(rock, debris.Body, "가장 가까운 천체가 자기 천체");

            int steps = 0;
            float maxDirError = 0f;
            while (!debris.Landed && steps < 1000)
            {
                rock.Advance(Dt, viaMoveTo);
                debris.Fall(Dt);
                steps++;
                Vector3 local = rock.transform.InverseTransformPoint(debris.transform.position);
                maxDirError = Mathf.Max(maxDirError, SphereMath.AngleBetween(local, dirLocal));
            }

            Assert.IsTrue(debris.Landed);
            Assert.AreSame(rock.transform, debris.transform.parent, "착지하면 그 천체의 자식");
            float rest = rock.Radius + fx.debrisRestHeight;
            Vector3 expectedLocal = dirLocal * rest;
            float landError = Vector3.Distance(rock.transform.InverseTransformPoint(debris.transform.position), expectedLocal);

            for (int i = 0; i < 120; i++) rock.Advance(Dt, viaMoveTo); // 착지 뒤에도 천체와 함께 움직인다
            float carriedError = Vector3.Distance(rock.transform.InverseTransformPoint(debris.transform.position), expectedLocal);
            float carriedUp = SphereMath.AngleBetween((debris.transform.position - rock.Center).normalized, rock.transform.TransformDirection(dirLocal));

            float expectedFall = Mathf.Sqrt(2f * (altitude - fx.debrisRestHeight) / rock.Gravity);
            Assert.Less(maxDirError, 0.05f, "낙하 중 천체 중심 방향 정렬 오차");
            Assert.Less(landError, 1e-3f, "격추 지점 바로 아래(천체 기준 로컬 좌표 오차)");
            Assert.Less(carriedError, 1e-3f);
            Assert.Less(carriedUp, 0.05f);
            Assert.That(steps * Dt, Is.EqualTo(expectedFall).Within(0.05f), "그 천체의 중력(10)으로 낙하");
            Metric.Log($"이동 천체 위 파편 낙하(천체 이동 경로 {(viaMoveTo ? "MoveTo" : "일반 행렬 곱")}): 고도 {altitude}m, {steps * Dt:F2}초 (기대 {expectedFall:F2}초, 중력 {rock.Gravity}m/s²), 낙하 중 방향 오차 최대 {maxDirError:F5}°, 착지 로컬 좌표 오차 {landError:F6}m, 착지 뒤 2초 이동 후 오차 {carriedError:F6}m / 위쪽 정렬 {carriedUp:F5}°");
        }

        [Test]
        public void Debris_PicksItsBodyByDistance_SoOneNearThePlanetLandsOnThePlanet()
        {
            MakeMovingBody();
            Planet planet = world.Planet;
            Vector3 dir = TestWorld.Dir(30f, 40f);
            Debris debris = Debris.Spawn(planet.Center + dir * (planet.Radius + 30f), 3);
            Assert.AreSame(planet, debris.Body);
            int guard = 0;
            while (!debris.Landed && guard++ < 1000) debris.Fall(Dt);
            Assert.IsTrue(debris.Landed);
            Assert.AreSame(planet.transform, debris.transform.parent);
        }

        [Test]
        public void Player_SwitchingBodies_StopsFollowingTheOldBody_AndFollowsTheNewOne()
        {
            Planet planet = world.Planet;
            TestBody rock = MakeMovingBody();
            Vector3 aroundAxis = Vector3.Cross(planet.Axis, Vector3.forward).normalized; // 행성 자전축에서 90° 떨어진 방향
            PlayerController player = world.SpawnPlayer(aroundAxis);
            Assert.AreSame(planet, player.CurrentBody);

            // 1) 행성 -> 바위: 이제 행성이 돌아도 따라가지 않는다. 바위는 따라간다.
            player.PlaceOnSurface(rock, FarFromSpinAxis);
            Assert.AreSame(rock, player.CurrentBody);
            Vector3 onRockPos = player.transform.position;
            Quaternion onRockRot = player.transform.rotation;
            planet.Rotate(30f);
            planet.Rotate(30f);
            float ignoredPlanetPos = Vector3.Distance(player.transform.position, onRockPos);
            float ignoredPlanetRot = RotationErrorDeg(player.transform.rotation, onRockRot);
            Assert.Less(ignoredPlanetPos, 1e-5f, "바위 위의 플레이어는 행성 자전(60°)에 끌려가지 않는다");
            Assert.Less(ignoredPlanetRot, 1e-3f);

            Vector3 rockLocal0 = rock.transform.InverseTransformPoint(player.transform.position);
            for (int i = 0; i < 120; i++) rock.Step(Dt);
            float followedRock = Vector3.Distance(rock.transform.InverseTransformPoint(player.transform.position), rockLocal0);
            Assert.Less(followedRock, 1e-3f, "바위의 움직임은 따라간다");
            Assert.Greater(Vector3.Distance(player.transform.position, onRockPos), 20f, "월드 좌표로는 실제로 움직였다");

            // 2) 바위 -> 행성: 이제 바위가 움직여도 따라가지 않는다. 행성은 따라간다.
            player.PlaceOnSurface(planet, aroundAxis);
            Assert.AreSame(planet, player.CurrentBody);
            Vector3 onPlanetPos = player.transform.position;
            Quaternion onPlanetRot = player.transform.rotation;
            for (int i = 0; i < 120; i++) rock.Step(Dt);
            for (int i = 0; i < 120; i++) rock.StepViaMoveTo(Dt);
            float ignoredRockPos = Vector3.Distance(player.transform.position, onPlanetPos);
            float ignoredRockRot = RotationErrorDeg(player.transform.rotation, onPlanetRot);
            Assert.Less(ignoredRockPos, 1e-5f, "행성 위의 플레이어는 바위의 공전·자전(4초)에 끌려가지 않는다");
            Assert.Less(ignoredRockRot, 1e-3f);

            Vector3 planetLocal0 = planet.transform.InverseTransformPoint(player.transform.position);
            planet.Rotate(30f);
            float followedPlanet = Vector3.Distance(planet.transform.InverseTransformPoint(player.transform.position), planetLocal0);
            float movedWithPlanet = Vector3.Distance(player.transform.position, onPlanetPos);
            Assert.Less(followedPlanet, 1e-3f, "행성의 자전은 따라간다");
            Assert.Greater(movedWithPlanet, 50f, "월드 좌표로는 실제로 움직였다 (현 약 77.6m)");

            // 3) 파괴된 뒤에는 어느 천체가 움직여도 호출되지 않는다 (OnDestroy 에서 구독 해제)
            Object.DestroyImmediate(player.gameObject);
            Assert.DoesNotThrow(() =>
            {
                planet.Rotate(10f);
                rock.Step(Dt);
                rock.StepViaMoveTo(Dt);
            }, "파괴된 플레이어가 천체 이벤트에 남아 있으면 예외");
            Metric.Log($"천체 갈아타기: 행성->바위 뒤 행성 자전 60° 에도 플레이어 위치 변화 {ignoredPlanetPos:F6}m / 자세 {ignoredPlanetRot:F5}°, 바위 기준 로컬 오차 {followedRock:F6}m; 바위->행성 뒤 바위 공전·자전 4초에도 위치 변화 {ignoredRockPos:F6}m / 자세 {ignoredRockRot:F5}°, 행성 자전 30° 에는 월드 {movedWithPlanet:F2}m 이동하며 행성 기준 로컬 오차 {followedPlanet:F6}m; 파괴 뒤 천체 이동 예외 없음");
        }

        [Test]
        public void Debris_FollowsOnlyItsOwnBody_AndLeavesNoSubscriptionBehindWhenDestroyed()
        {
            Planet planet = world.Planet;
            TestBody rock = MakeMovingBody();
            Vector3 dirLocal = FarFromSpinAxis.normalized;
            Vector3 spawn = rock.transform.TransformPoint(dirLocal * (rock.Radius + 40f));

            // 낙하 중인 파편: 자기 천체(바위)만 따라가고 행성의 자전은 무시한다.
            Debris falling = Debris.Spawn(spawn, 1);
            Assert.AreSame(rock, falling.Body);
            Vector3 start = falling.transform.position;
            planet.Rotate(30f);
            float ignoredPlanet = Vector3.Distance(falling.transform.position, start);
            Assert.Less(ignoredPlanet, 1e-5f, "다른 천체(행성)의 움직임은 따라가지 않는다");
            Vector3 local0 = rock.transform.InverseTransformPoint(falling.transform.position);
            rock.Step(Dt);
            rock.StepViaMoveTo(Dt);
            float followedRock = Vector3.Distance(rock.transform.InverseTransformPoint(falling.transform.position), local0);
            Assert.Less(followedRock, 1e-3f, "자기 천체의 움직임은 따라간다");

            // 낙하 중에 파괴 -> 이후 천체가 움직여도 예외 없음
            Object.DestroyImmediate(falling.gameObject);
            Assert.DoesNotThrow(() =>
            {
                rock.Step(Dt);
                rock.StepViaMoveTo(Dt);
                planet.Rotate(5f);
            }, "낙하 중 파괴된 파편이 Moved 에 남아 있으면 예외");

            // 착지한 파편: 착지할 때 구독을 풀고 천체의 자식이 된다. 파괴된 뒤에도 예외 없음.
            Debris landed = Debris.Spawn(rock.transform.TransformPoint(dirLocal * (rock.Radius + 5f)), 1);
            int guard = 0;
            while (!landed.Landed && guard++ < 1000) landed.Fall(Dt);
            Assert.IsTrue(landed.Landed);
            Assert.AreSame(rock.transform, landed.transform.parent);
            Object.DestroyImmediate(landed.gameObject);
            Assert.DoesNotThrow(() =>
            {
                rock.Step(Dt);
                planet.Rotate(5f);
            });
            Metric.Log($"파편 구독: 낙하 중 행성 자전 30° 에도 위치 변화 {ignoredPlanet:F6}m, 자기 천체(바위) 이동에는 로컬 오차 {followedRock:F6}m; 낙하 중 파괴 / 착지 뒤 파괴 후 천체 이동 예외 없음");
        }

        // ── d) 건물의 소속 천체 / 간격 검사 ───────────────────────

        /// <summary>행성 꼭대기(0, R, 0)에 아래쪽이 맞닿는 작은 천체. 두 천체의 지표가 한 점에서 만난다.</summary>
        TestBody MakeTouchingRock()
        {
            Planet planet = world.Planet;
            return MakeBody(planet.Center + Vector3.up * (planet.Radius + 50f), 50f, 8f);
        }

        [Test]
        public void Buildings_KnowTheirBody_AndOnlyBlockEachOtherOnTheSameBody()
        {
            world.Fund(500, 500);
            Planet planet = world.Planet;
            TestBody rock = MakeTouchingRock();
            BuildingService svc = world.Gm.Buildings;
            // 에셋 연결 3단계: 전역 최소 간격 8m -> 점유 반경 합 + 여백 (포탑 2.5 + 추출기 Lv1 5.4 + 1.0 = 8.9m)
            float min = svc.FootprintOf(BuildingKind.Turret) + svc.FootprintOf(BuildingKind.Extractor) + world.Config.build.footprint.gap;

            Building onPlanet = world.SpawnBuilding(BuildingKind.Turret, Vector3.up);
            Assert.AreSame(planet, onPlanet.Body);
            Assert.AreSame(planet.transform, onPlanet.transform.parent);

            // 바위 아래쪽에서 행성 건물까지 약 3m(최소 간격 미만) 떨어진 바위 표면 점
            float angle = 3f / rock.Radius;
            Vector3 rockDir = new Vector3(Mathf.Sin(angle), -Mathf.Cos(angle), 0f);
            Vector3 rockPoint = rock.Center + rockDir * rock.Radius;
            float worldGap = Vector3.Distance(rockPoint, onPlanet.transform.position);
            Assert.Less(worldGap, min, "월드 좌표로는 행성 건물과 점유 반경 안쪽");

            float extractorRadius = svc.FootprintOf(BuildingKind.Extractor);
            Assert.IsTrue(svc.HasClearance(rock, rockPoint, extractorRadius), "다른 천체의 건물은 간격 검사에 섞이지 않는다");
            Placement onRock = svc.EvaluateAt(rock, rockPoint, Vector3.forward, null, BuildingKind.Extractor);
            Assert.AreEqual(PlaceResult.Ok, onRock.Result);
            Assert.AreSame(rock, onRock.Body);

            float planetAngle = 3f / planet.Radius; // 행성 건물에서 지표를 따라 약 3m
            Vector3 planetPoint = planet.Center + new Vector3(Mathf.Sin(planetAngle), Mathf.Cos(planetAngle), 0f) * planet.Radius;
            Assert.IsFalse(svc.HasClearance(planet, planetPoint, extractorRadius), "같은 천체의 건물과는 간격 검사에 걸린다");
            Placement onPlanetTooClose = svc.EvaluateAt(planet, planetPoint, Vector3.forward, null, BuildingKind.Extractor);
            Assert.AreEqual(PlaceResult.TooClose, onPlanetTooClose.Result);

            Building placed = svc.Place(BuildingKind.Extractor, onRock);
            Assert.IsNotNull(placed);
            Assert.AreSame(rock.transform, placed.transform.parent, "Place 의 부모는 그 천체 transform");
            Assert.AreSame(rock, placed.Body);
            Assert.AreSame(planet, onPlanet.Body, "행성 건물은 그대로 행성 소속");

            Vector3 rockPoint2 = rock.Center + new Vector3(Mathf.Sin(angle * 1.5f), -Mathf.Cos(angle * 1.5f), 0f) * rock.Radius;
            Assert.IsFalse(svc.HasClearance(rock, rockPoint2, extractorRadius), "같은 바위 위에 새로 세운 건물과는 간격 검사에 걸린다");
            Assert.AreEqual(2, Building.All.Count);
            Metric.Log($"건물 소속 천체: 행성 건물과 바위 표면 점의 월드 거리 {worldGap:F2}m (점유 반경 합 + 여백 {min:F1}m) -> 바위 위 건설 가능(Body=바위), 같은 점 근처 행성 위는 TooClose, 바위 위 두 번째 건물은 간격 검사에 걸림");
        }

        [Test]
        public void Evaluate_PicksTheNearestBodyAlongTheAimRay()
        {
            world.Fund(500, 500);
            Planet planet = world.Planet;
            TestBody rock = MakeTouchingRock();
            BuildingService svc = world.Gm.Buildings;

            // 위에서 아래로: 먼저 바위(꼭대기 높이 R+100)에 닿고, 그 뒤에 행성이 있다.
            var down = new Ray(planet.Center + Vector3.up * (planet.Radius + 400f), Vector3.down);
            Placement p1 = svc.Evaluate(down, null, Vector3.forward, BuildingKind.Turret);
            Assert.AreEqual(PlaceResult.Ok, p1.Result);
            Assert.AreSame(rock, p1.Body, "광선이 먼저 닿는 천체");
            Assert.That(Vector3.Distance(p1.Point, rock.Center + Vector3.up * rock.Radius), Is.LessThan(0.05f));
            Assert.That(SphereMath.AngleBetween(p1.Normal, Vector3.up), Is.LessThan(0.01f));

            // 옆에서: 바위 높이 아래로 지나가 행성에 닿는다.
            var side = new Ray(planet.Center + new Vector3(300f, 100f, 0f), Vector3.left);
            Placement p2 = svc.Evaluate(side, null, Vector3.forward, BuildingKind.Turret);
            Assert.AreEqual(PlaceResult.Ok, p2.Result);
            Assert.AreSame(planet, p2.Body);
            Assert.That(Mathf.Abs((p2.Point - planet.Center).magnitude - planet.Radius), Is.LessThan(0.05f));

            // 아무것도 안 맞는 광선
            Placement none = svc.Evaluate(new Ray(planet.Center + new Vector3(0f, 500f, 0f), Vector3.up), null, Vector3.forward, BuildingKind.Turret);
            Assert.AreEqual(PlaceResult.NoSurface, none.Result);

            Building onRock = svc.Place(BuildingKind.Turret, p1);
            Assert.AreSame(rock, onRock.Body);
            Assert.AreSame(rock.transform, onRock.transform.parent);
            Assert.That(SphereMath.AngleBetween(onRock.transform.up, Vector3.up), Is.LessThan(0.01f));
            Metric.Log($"조준 광선 교점: 위에서 아래로 쏘면 바위(먼저 닿음), 옆에서 쏘면 행성, 허공은 NoSurface. 바위 위 건물 법선 오차 {SphereMath.AngleBetween(onRock.transform.up, Vector3.up):F5}°");
        }

        [Test]
        public void BuildingsOnAMovingBody_MoveWithIt()
        {
            TestBody rock = MakeMovingBody();
            Building b = world.SpawnBuilding(rock, BuildingKind.Turret, FarFromSpinAxis);
            Assert.AreSame(rock, b.Body);
            Vector3 local0 = rock.transform.InverseTransformPoint(b.transform.position);
            Quaternion rot0 = Quaternion.Inverse(rock.transform.rotation) * b.transform.rotation;
            for (int i = 0; i < 120; i++) rock.Step(Dt);
            float posError = Vector3.Distance(rock.transform.InverseTransformPoint(b.transform.position), local0);
            float rotError = RotationErrorDeg(Quaternion.Inverse(rock.transform.rotation) * b.transform.rotation, rot0);
            Assert.Less(posError, 1e-3f);
            Assert.Less(rotError, 0.05f);
            Metric.Log($"이동 천체 위 건물(자식): 2초 뒤 천체 기준 위치 오차 {posError:F6}m, 자세 오차 {rotError:F5}°");
        }

        // ── e) 충돌 판정은 천체별 ────────────────────────────────

        [Test]
        public void ImpactResolver_OnlyTouchesBuildingsOfTheImpactedBody()
        {
            Planet planet = world.Planet;
            TestBody rock = MakeTouchingRock();
            Building onPlanet = world.SpawnBuilding(BuildingKind.Turret, Vector3.up);             // (0, R, 0)
            Building onRock = world.SpawnBuilding(rock, BuildingKind.Extractor, Vector3.down);    // 바위 바닥 = 같은 월드 점
            Building farOnPlanet = world.SpawnBuilding(BuildingKind.Turret, TestWorld.Dir(90f, 0f));
            Assert.That(Vector3.Distance(onPlanet.transform.position, onRock.transform.position), Is.LessThan(1e-3f), "두 건물은 월드 좌표가 같은 점");

            Vector3 impact = planet.Center + Vector3.up * planet.Radius;
            float radius = world.Config.GetMeteor(MeteorSize.Large).damageRadius;
            float damage = 33f;
            float lifeBefore = planet.Life;

            Assert.AreEqual(0, ImpactResolver.Resolve(null, impact, radius, damage), "천체가 없으면 아무 일도 없다");

            int destroyedOnPlanet = ImpactResolver.Resolve(planet, impact, radius, damage);
            Assert.AreEqual(1, destroyedOnPlanet);
            Assert.IsTrue(onPlanet.IsDestroyed, "행성 충돌: 행성 위 건물 파괴");
            Assert.IsFalse(onRock.IsDestroyed, "월드 좌표가 같아도 다른 천체의 건물은 그대로");
            Assert.IsFalse(farOnPlanet.IsDestroyed);
            Assert.That(planet.Life, Is.EqualTo(lifeBefore - damage).Within(1e-4f));

            float lifeMid = planet.Life;
            int destroyedOnRock = ImpactResolver.Resolve(rock, impact, radius, 999f);
            Assert.AreEqual(1, destroyedOnRock);
            Assert.IsTrue(onRock.IsDestroyed, "바위 충돌: 바위 위 건물 파괴");
            Assert.IsFalse(farOnPlanet.IsDestroyed, "바위 충돌은 행성 건물을 건드리지 않는다");
            Assert.AreEqual(lifeMid, planet.Life, "행성 생명력 피해는 Planet 일 때만 적용");
            Metric.Log($"천체별 충돌 판정: 같은 월드 점의 행성 건물/바위 건물 -> 행성 충돌은 행성 건물만 {destroyedOnPlanet}개 파괴(생명력 {lifeBefore} -> {planet.Life}), 바위 충돌은 바위 건물만 {destroyedOnRock}개 파괴(생명력 그대로 {planet.Life})");
        }

        // ── f) 전선 표시 (WireView / BuildController 미리보기) ─────

        /// <summary>전선의 index 번째 점의 월드 좌표 (로컬 좌표 선이면 선의 transform 으로 변환)</summary>
        static Vector3 LineWorldPoint(LineRenderer lr, int index)
        {
            Vector3 p = lr.GetPosition(index);
            return lr.useWorldSpace ? p : lr.transform.TransformPoint(p);
        }

        /// <summary>선의 모든 점이 center 에서 떨어진 거리의 (최소, 최대)</summary>
        static (float min, float max) RadialRange(LineRenderer lr, Vector3 center)
        {
            float min = float.MaxValue, max = 0f;
            for (int i = 0; i < lr.positionCount; i++)
            {
                float r = (LineWorldPoint(lr, i) - center).magnitude;
                min = Mathf.Min(min, r);
                max = Mathf.Max(max, r);
            }
            return (min, max);
        }

        [Test]
        public void Wire_BetweenBuildingsOnTheSameMovingBody_IsALocalSpaceChildAndFollowsTheBody()
        {
            TestBody rock = MakeMovingBody();
            Vector3 dirA = FarFromSpinAxis.normalized;
            Vector3 dirB = Quaternion.AngleAxis(35f, Vector3.Cross(dirA, Vector3.up).normalized) * dirA;
            Building a = world.SpawnBuilding(rock, BuildingKind.Turret, dirA);
            Building b = world.SpawnBuilding(rock, BuildingKind.Extractor, dirB);
            WireView wires = world.Gm.Wires;
            Assert.IsTrue(world.Gm.Power.Connect(a, b));
            Assert.AreEqual(1, wires.LineCount);

            LineRenderer lr = wires.LineAt(0);
            Assert.AreSame(rock.transform, lr.transform.parent, "같은 천체 건물 사이의 전선은 그 천체의 자식");
            Assert.IsFalse(lr.useWorldSpace, "천체 로컬 좌표");
            Assert.Greater(lr.positionCount, 2, "지표를 따라 휘는 호");

            float ra = rock.transform.InverseTransformPoint(a.WireAnchorPosition).magnitude;
            float rb = rock.transform.InverseTransformPoint(b.WireAnchorPosition).magnitude;
            // 3차 3단계: 전선은 처진 곡선이다 - 지표를 따라 휘는 호에서 가운데를 sag 만큼 낮춘다. 모든 점의 반지름은 (고정점 반지름 - 처짐) 이상, 고정점 반지름 이하다.
            float sag = new WireCurve(rock, a.WireAnchorPosition, b.WireAnchorPosition, false, world.Config.wire, world.Config.fx.wireSegmentLength).Sag;
            Assert.Greater(sag, 0.1f, "구성: 처짐이 눈에 보일 만큼 크다");
            float lo = Mathf.Min(ra, rb) - sag - 0.01f, hi = Mathf.Max(ra, rb) + 0.01f;

            var local0 = new Vector3[lr.positionCount];
            lr.GetPositions(local0);
            Vector3 anchorStart = a.WireAnchorPosition;
            (float min, float max) rangeBefore = RadialRange(lr, rock.Center);
            float endABefore = Vector3.Distance(LineWorldPoint(lr, 0), a.WireAnchorPosition);
            float endBBefore = Vector3.Distance(LineWorldPoint(lr, lr.positionCount - 1), b.WireAnchorPosition);
            Assert.Less(endABefore, 1e-3f, "선의 한 끝이 건물 A 의 전선 고정점");
            Assert.Less(endBBefore, 1e-3f, "다른 끝이 건물 B 의 전선 고정점");
            Assert.GreaterOrEqual(rangeBefore.min, lo, "천체 중심 쪽으로 파고드는 직선(현)이 아니라 지표를 따라 휜다 (처짐만큼만 낮다)");
            Assert.LessOrEqual(rangeBefore.max, hi);
            Assert.Less(rangeBefore.min, Mathf.Min(ra, rb) - sag * 0.5f, "가운데가 처져 있다 (고정점보다 낮은 늘어진 곡선)");

            for (int i = 0; i < 180; i++) rock.Step(Dt); // 3초: 공전 15°, 자전 120°

            Assert.AreEqual(1, wires.LineCount, "천체가 움직여도 전선을 다시 만들지 않는다");
            Assert.AreSame(lr, wires.LineAt(0));
            var local1 = new Vector3[lr.positionCount];
            lr.GetPositions(local1);
            float localDrift = 0f;
            for (int i = 0; i < local1.Length; i++) localDrift = Mathf.Max(localDrift, Vector3.Distance(local0[i], local1[i]));
            float anchorTravel = Vector3.Distance(anchorStart, a.WireAnchorPosition);
            float endAAfter = Vector3.Distance(LineWorldPoint(lr, 0), a.WireAnchorPosition);
            float endBAfter = Vector3.Distance(LineWorldPoint(lr, lr.positionCount - 1), b.WireAnchorPosition);
            (float min, float max) rangeAfter = RadialRange(lr, rock.Center);
            Assert.Greater(anchorTravel, 40f, "천체와 함께 건물 고정점이 월드 좌표로는 크게 움직였다");
            Assert.Less(localDrift, 1e-6f, "선의 로컬 좌표는 그대로");
            Assert.Less(endAAfter, 1e-3f);
            Assert.Less(endBAfter, 1e-3f);
            Assert.GreaterOrEqual(rangeAfter.min, lo);
            Assert.LessOrEqual(rangeAfter.max, hi);
            Metric.Log($"이동 천체 위 전선: 부모 = 그 천체, 로컬 좌표 선(점 {lr.positionCount}개). 천체 3초 이동(고정점 월드 이동 {anchorTravel:F2}m) 뒤 선 끝과 고정점 거리 {endAAfter:F6}m / {endBAfter:F6}m (이동 전 {endABefore:F6}m / {endBBefore:F6}m), 선 점의 로컬 변화 {localDrift:F6}m, 천체 중심에서의 거리 {rangeAfter.min:F3}~{rangeAfter.max:F3}m (고정점 {ra:F3}/{rb:F3}m, 처짐 {sag:F3}m: 호에서 가운데만 낮아지므로 {lo:F3}~{hi:F3}m 를 벗어나지 않는다)");
        }

        [Test]
        public void Wire_AcrossBodies_IsRefused_WhileSameBodyLinksStayChildrenOfTheirBody()
        {
            // 9단계 갱신: 1A~7단계에는 서로 다른 천체 건물 사이에 월드 좌표 직선 전선이 만들어졌다. 이제 전선은 같은 천체 위 건물끼리만 이을 수 있어
            // (송신기/수신기가 천체 사이를 잇는다) 천체가 다른 건물 사이는 거부된다. 같은 천체 위 전선이 그 천체의 자식으로 그려지는 단정은 그대로다.
            Planet planet = world.Planet;
            TestBody rock = MakeMovingBody();
            Building p1 = world.SpawnBuilding(BuildingKind.Turret, TestWorld.Dir(200f, 10f));
            Building p2 = world.SpawnBuilding(BuildingKind.Extractor, TestWorld.Dir(250f, 20f));
            Building r1 = world.SpawnBuilding(rock, BuildingKind.Turret, FarFromSpinAxis);
            Building r2 = world.SpawnBuilding(rock, BuildingKind.Extractor, -FarFromSpinAxis);
            Assert.AreSame(planet, p1.Body);
            Assert.AreSame(rock, r1.Body);
            WireView wires = world.Gm.Wires;

            Assert.IsTrue(world.Gm.Power.Connect(p1, p2));
            Assert.IsFalse(world.Gm.Power.Connect(p1, r1), "행성 건물-바위 건물: 천체가 다르면 거부");
            Assert.IsFalse(world.Gm.Power.Connect(r1, p1), "순서와 무관");
            Assert.AreEqual(1, world.Gm.Power.Links.Count);
            Assert.AreEqual(1, wires.LineCount, "거부된 전선은 그려지지 않는다");

            LineRenderer samePlanet = wires.LineAt(0);
            Assert.AreSame(planet.transform, samePlanet.transform.parent, "행성 건물끼리의 전선은 행성의 자식");
            Assert.IsFalse(samePlanet.useWorldSpace);
            Assert.Greater(samePlanet.positionCount, 2);
            float planetEndA = Vector3.Distance(LineWorldPoint(samePlanet, 0), p1.WireAnchorPosition);
            float planetEndB = Vector3.Distance(LineWorldPoint(samePlanet, samePlanet.positionCount - 1), p2.WireAnchorPosition);
            Assert.Less(planetEndA, 1e-3f);
            Assert.Less(planetEndB, 1e-3f);

            // 바위 위 건물끼리의 전선은 바위의 자식
            Assert.IsTrue(world.Gm.Power.Connect(r1, r2));
            Assert.AreEqual(2, wires.LineCount);
            LineRenderer onRock = wires.LineAt(1);
            Assert.AreSame(rock.transform, onRock.transform.parent, "바위 위 건물끼리의 전선은 그 바위의 자식");
            Assert.IsFalse(onRock.useWorldSpace);
            float rockEndA = Vector3.Distance(LineWorldPoint(onRock, 0), r1.WireAnchorPosition);
            float rockEndB = Vector3.Distance(LineWorldPoint(onRock, onRock.positionCount - 1), r2.WireAnchorPosition);
            Assert.Less(rockEndA, 1e-3f);
            Assert.Less(rockEndB, 1e-3f);

            // 끊으면 다시 그린다 (남은 선은 행성 건물끼리의 것)
            Assert.IsTrue(world.Gm.Power.Disconnect(r1, r2));
            Assert.AreEqual(1, wires.LineCount);
            Assert.AreSame(planet.transform, wires.LineAt(0).transform.parent);
            Metric.Log($"천체 간 전선 거부(9단계): 행성 포탑-바위 포탑 Connect 거부(양쪽 순서) 전선 {world.Gm.Power.Links.Count}개 유지, 행성 건물끼리는 행성의 자식 로컬 선(점 {samePlanet.positionCount}개, 끝점 오차 {planetEndA:F6}m / {planetEndB:F6}m), 바위 건물끼리는 바위의 자식 선(끝점 오차 {rockEndA:F6}m / {rockEndB:F6}m)");
        }

        [Test]
        public void WirePreview_BendsAroundTheBodyNearestToItsStart()
        {
            Planet planet = world.Planet;
            TestBody rock = MakeMovingBody(); // 중심 (200,0,0), 반지름 40 -- 행성 지표와 10m 떨어져 있다
            WireView wires = world.Gm.Wires;
            Assert.IsNull(wires.PreviewLine, "아직 한 번도 보이지 않았다");
            const float h = 1.5f;

            // 바위의 행성 반대쪽(+X)에서 시작하는 미리보기: 바위 중심 기준으로 휜다.
            Vector3 fromRock = rock.Center + new Vector3(1f, 0.25f, 0.1f).normalized * (rock.Radius + h);
            Vector3 toRock = rock.Center + new Vector3(1f, -0.3f, 0.35f).normalized * (rock.Radius + h);
            Assert.AreSame(rock, CelestialBody.Nearest(fromRock));
            wires.ShowPreview(fromRock, toRock, true);
            LineRenderer preview = wires.PreviewLine;
            Assert.IsNotNull(preview);
            Assert.IsTrue(preview.gameObject.activeSelf);
            Assert.IsTrue(preview.useWorldSpace);
            Assert.AreSame(wires.transform, preview.transform.parent);
            Assert.Greater(preview.positionCount, 2);
            (float min, float max) onRock = RadialRange(preview, rock.Center);
            float rockEndA = Vector3.Distance(preview.GetPosition(0), fromRock);
            float rockEndB = Vector3.Distance(preview.GetPosition(preview.positionCount - 1), toRock);
            // 3차 3단계: 미리보기도 처진 곡선이다 - 끝점이 가장 높고 (바위 반지름 + 높이) 가운데만 처짐만큼 낮다. 행성 기준이었다면 크게 어긋난다.
            float rockSag = new WireCurve(rock, fromRock, toRock, false, world.Config.wire, world.Config.fx.wireSegmentLength).Sag;
            Assert.Greater(rockSag, 0.1f, "구성: 처짐이 보인다");
            Assert.That(onRock.max, Is.EqualTo(rock.Radius + h).Within(0.01f), "끝점의 높이가 가장 높다: 바위 중심에서 바위 반지름 + 높이");
            Assert.That(onRock.min, Is.InRange(rock.Radius + h - rockSag - 0.01f, rock.Radius + h - rockSag * 0.5f), "가운데는 처짐만큼 낮다 (그래도 바위 중심 기준이다)");
            Assert.Less(rockEndA, 1e-3f);
            Assert.Less(rockEndB, 1e-3f);

            // 같은 선 객체를 재사용해 이번에는 행성 쪽(-X)에서 시작: 행성 중심 기준으로 휜다.
            Vector3 fromPlanet = planet.Center + new Vector3(-1f, 0.2f, 0.1f).normalized * (planet.Radius + h);
            Vector3 toPlanet = planet.Center + new Vector3(-1f, -0.3f, 0.35f).normalized * (planet.Radius + h);
            Assert.AreSame(planet, CelestialBody.Nearest(fromPlanet));
            wires.ShowPreview(fromPlanet, toPlanet);
            Assert.AreSame(preview, wires.PreviewLine);
            (float min, float max) onPlanet = RadialRange(preview, planet.Center);
            float planetSag = new WireCurve(planet, fromPlanet, toPlanet, false, world.Config.wire, world.Config.fx.wireSegmentLength).Sag;
            Assert.That(onPlanet.max, Is.EqualTo(planet.Radius + h).Within(0.01f));
            Assert.That(onPlanet.min, Is.InRange(planet.Radius + h - planetSag - 0.01f, planet.Radius + h - planetSag * 0.5f));

            wires.HidePreview();
            Assert.IsFalse(preview.gameObject.activeSelf);
            Metric.Log($"전선 미리보기 기준 천체: 바위에서 시작하면 바위 중심 거리 {onRock.min:F4}~{onRock.max:F4}m (바위 반지름 {rock.Radius}m + {h}m, 처짐 {rockSag:F3}m), 행성에서 시작하면 행성 중심 거리 {onPlanet.min:F4}~{onPlanet.max:F4}m (행성 반지름 {planet.Radius}m + {h}m, 처짐 {planetSag:F3}m), 끝점 오차 {rockEndA:F6}m / {rockEndB:F6}m");
        }

        [UnityTest]
        public IEnumerator WireTool_Preview_EndsOnTheBodyTheAimRayHits()
        {
            var input = new FakeInput();
            GameInput.Source = input;
            world.CreateCamera();

            // 행성(반지름 150, 원점)에서 먼 곳에 가만히 있는 바위. 플레이어는 그 꼭대기에 서서 발밑을 내려다본다.
            TestBody rock = MakeBody(new Vector3(0f, 0f, -450f), 80f, 10f);
            PlayerController player = world.SpawnPlayer(Vector3.up);
            player.PlaceOnSurface(rock, Vector3.up);
            var rig = player.GetComponent<PlayerCameraRig>();
            var build = player.GetComponent<BuildController>();
            rig.SetPitch(-35f);

            float angle = 25f / rock.Radius; // 플레이어에서 지표를 따라 약 25m
            Building first = world.SpawnBuilding(rock, BuildingKind.Turret, new Vector3(-Mathf.Sin(angle), Mathf.Cos(angle), 0f));
            build.SelectTool(BuildTool.Wire);
            build.HandleWireClick(first);
            Assert.AreSame(first, build.WireFirst);

            yield return null;
            yield return null;
            yield return null; // 카메라 배치 -> 조준 광선 -> 미리보기 갱신

            // 3차 3단계: 첫 건물을 고른 뒤 빈 땅을 가리키면 그 자리에 Mk1 기둥 유령이 서고, 미리보기 선은 첫 건물의 전선 고정점에서 새 기둥의 전선 고정점까지의 처진 곡선이다.
            // (예전에는 조준한 지표 점 + 전선 높이 1.4m 에서 끝났다.) 기준 천체는 조준 광선이 닿은 바위여야 한다 (행성이 아니다).
            LineRenderer preview = world.Gm.Wires.PreviewLine;
            Assert.IsNotNull(preview, "첫 건물을 고른 뒤에는 미리보기 선이 있다");
            Assert.IsTrue(preview.gameObject.activeSelf);
            Assert.IsTrue(build.WirePreviewActive, "건물이 아닌 땅을 가리키는 동안 판정이 켜진다");
            Assert.IsTrue(build.WirePreviewToGround, "빈 땅 조준");
            Assert.AreEqual(WireCheck.Ok, build.WirePreviewCheck, "25m 앞의 빈 땅: 기둥 + 전선을 이을 수 있다");
            Assert.AreEqual(world.Gm.Buildings.CostOf(BuildingKind.WirePoleMk1) + new ResourceCost(world.Gm.Wiring.CostOf(build.WirePreviewLength), 0), build.WirePreviewCost, "빈 땅이면 비용 = 기둥 + 전선");
            Assert.That(build.WirePreviewLength, Is.InRange(20.0, 30.0), "첫 건물에서 새 기둥까지 약 25m");
            Assert.IsTrue(build.Preview.IsVisible, "Mk1 기둥 유령");
            Assert.AreSame(world.Catalog.previewValidMaterial, build.Preview.CurrentMaterial, "유령: 초록");
            Assert.AreSame(world.Catalog.wireMaterial, preview.sharedMaterial, "이을 수 있으면 청록 전선");

            Placement spot = world.Gm.Buildings.Evaluate(rig.AimRay, player.transform.position, player.transform.forward, BuildingKind.WirePoleMk1);
            Assert.AreSame(rock, spot.Body, "조준 광선이 닿은 천체는 바위");
            Vector3 poleAnchor = world.Gm.Wiring.PoleAnchorAt(spot, BuildingKind.WirePoleMk1);
            Vector3 end = preview.GetPosition(preview.positionCount - 1);
            float endHeight = (end - rock.Center).magnitude - rock.Radius;
            float endFromPlayer = Vector3.Distance(end, player.transform.position);
            float endError = Vector3.Distance(end, poleAnchor);
            float startError = Vector3.Distance(preview.GetPosition(0), first.WireAnchorPosition);
            (float min, float max) range = RadialRange(preview, rock.Center);
            float ra = (first.WireAnchorPosition - rock.Center).magnitude;
            float rb = (poleAnchor - rock.Center).magnitude;
            float sag = new WireCurve(rock, first.WireAnchorPosition, poleAnchor, false, world.Config.wire, world.Config.fx.wireSegmentLength).Sag;

            Assert.Less(endError, 0.01f, "끝 = 새 기둥의 전선 고정점 (조준한 바위 표면 위)");
            Assert.That(endHeight, Is.EqualTo((poleAnchor - rock.Center).magnitude - rock.Radius).Within(0.05f), "끝의 높이는 바위 표면 기준 (행성 기준이었다면 크게 어긋난다)");
            Assert.Less(endFromPlayer, 8f, "허공 20m 앞이 아니라 발밑 가까운 지표에 선 기둥");
            Assert.Less(startError, 1e-3f, "시작은 첫 건물의 전선 고정점");
            Assert.GreaterOrEqual(range.min, Mathf.Min(ra, rb) - sag - 0.05f, "바위 중심 기준으로 휜다 (처짐만큼만 낮다)");
            Assert.LessOrEqual(range.max, Mathf.Max(ra, rb) + 0.05f);
            Metric.Log($"전선 도구 미리보기 끝점: 새 기둥 전선 고정점 = 바위 표면 위 {endHeight:F4}m (조준 오차 {endError:F6}m), 플레이어와 {endFromPlayer:F2}m, 시작점과 첫 건물 고정점 차이 {startError:F6}m, 바위 중심 거리 {range.min:F3}~{range.max:F3}m (처짐 {sag:F3}m), 판정 길이 {build.WirePreviewLength:F1}m 비용 {build.WirePreviewCost}");
        }
    }
}
