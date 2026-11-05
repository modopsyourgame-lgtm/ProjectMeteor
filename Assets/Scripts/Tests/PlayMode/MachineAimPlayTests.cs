using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 에셋 연결 4단계: 모델의 Yaw / Pitch 노드와 Socket 으로 조준하는 방어시설 (포탑 · 미사일 발사대 · 레이저)과 짝을 바라보는 송수신기 접시.
    /// 조준은 노드의 실제 로컬 축(Yaw = 로컬 Z, Pitch = 로컬 X)으로 돌리고, 발사/빔/미사일의 시작점과 방향은 소켓의 위치와 transform.forward 다.
    /// 세 방향(정면 낮게 / 옆으로 높게 / 뒤쪽 높이 + 바로 위)의 조준 오차가 1도 이하, 노드 · 소켓 이름이 모두 있음을 본다.
    /// [Test] 안에서는 Update 가 돌지 않으므로 Tick(dt) 를 직접 불러 프레임을 만든다.
    /// </summary>
    public class MachineAimPlayTests
    {
        TestWorld world;

        [SetUp]
        public void SetUp()
        {
            // 큰 운석은 죽지도 떨어지지도 않게 해서 그 자리에 머물게 한다 (포탑이 쏴도 체력이 닳지 않는다)
            world = TestWorld.Create(c => { c.meteors[2].health = 1e9f; c.meteors[2].fallSpeed = 0f; }, asteroids: true);
        }

        [TearDown]
        public void TearDown() => world.Dispose();

        /// <summary>건물 기준 방향: azimuth = 건물 위쪽 축 둘레 (앞 0도, 오른쪽 +), elevation = 위로 올려다보는 각도</summary>
        static Vector3 Direction(Transform frame, float azimuthDeg, float elevationDeg)
        {
            return Quaternion.AngleAxis(azimuthDeg, frame.up) * (Quaternion.AngleAxis(-elevationDeg, frame.right) * frame.forward);
        }

        static readonly (float azimuth, float elevation)[] Directions = { (0f, 8f), (100f, 35f), (-160f, 72f), (0f, 89.5f) };

        Meteor Place(Vector3 position)
        {
            Meteor meteor = world.SpawnMeteor(MeteorSize.Large, position);
            Assert.IsNotNull(meteor);
            return meteor;
        }

        // ── 노드 · 소켓 이름 ───────────────────────────────────

        [Test]
        public void EveryRigNodeAndSocket_IsFoundByItsModelName_OnTheSpawnedBuildings()
        {
            Turret turret = world.SpawnTurret(TestWorld.Dir(10f, 10f));
            MissileLauncher launcher = world.SpawnMissileLauncher(TestWorld.Dir(10f, 40f));
            Laser laser = world.SpawnLaser(TestWorld.Dir(10f, 70f));
            Transmitter transmitter = world.SpawnTransmitter(TestWorld.Dir(10f, 100f));
            Receiver receiver = world.SpawnReceiver(TestWorld.Dir(10f, 130f));
            Radar radar = world.SpawnRadar(TestWorld.Dir(10f, 160f));

            Assert.AreEqual("Turret_Yaw", turret.YawNode.name);
            Assert.AreEqual("Turret_Pitch", turret.PitchNode.name);
            CollectionAssert.AreEqual(new[] { "Socket_Muzzle_01", "Socket_Muzzle_02" }, turret.Muzzles.Select(t => t.name).ToArray());
            Assert.AreEqual("MissileLauncher_Yaw", launcher.YawNode.name);
            Assert.AreEqual("MissileLauncher_Pitch", launcher.PitchNode.name);
            CollectionAssert.AreEqual(new[] { "Socket_Missile_01", "Socket_Missile_02", "Socket_Missile_03", "Socket_Missile_04" }, launcher.Sockets.Select(t => t.name).ToArray());
            Assert.AreEqual("Laser_Yaw", laser.YawNode.name);
            Assert.AreEqual("Laser_Pitch", laser.PitchNode.name);
            Assert.AreEqual("Socket_Beam", laser.BeamSocket.name);
            Assert.AreEqual("InterplanetaryTransmitter_Yaw", transmitter.YawNode.name);
            Assert.AreEqual("InterplanetaryTransmitter_Dish", transmitter.Dish.name);
            Assert.IsTrue(transmitter.Dish.IsChildOf(transmitter.YawNode), "접시는 Yaw 의 자식 (좌우로 돌면 같이 간다)");
            Assert.AreEqual("Socket_Beam", transmitter.BeamSocket.name);
            Assert.AreEqual("InterplanetaryReceiver_Yaw", receiver.YawNode.name);
            Assert.AreEqual("InterplanetaryReceiver_Dish", receiver.Dish.name);
            Assert.IsTrue(receiver.Dish.IsChildOf(receiver.YawNode), "접시는 Yaw 의 자식");
            Assert.AreEqual("Socket_Beam", receiver.BeamSocket.name);
            Assert.AreEqual("Radar_Dish", radar.Dish.name);
            Metric.Log("노드/소켓 이름: 포탑 Yaw · Pitch · 포구 2 / 미사일 발사대 Yaw · Pitch · 미사일 소켓 4 / 레이저 Yaw · Pitch · 빔 소켓 / 송신기 · 수신기 Yaw + 접시 + Socket_Beam / 레이더 접시 = 16개를 생성된 건물에서 이름으로 모두 찾았다");
        }

        // ── 조준 (세 방향 + 바로 위) ────────────────────────────

        [Test]
        public void TheTurret_AimsItsMuzzlesAtTheTarget_WithinOneDegree_FromEveryDirection()
        {
            Turret turret = world.SpawnTurret(TestWorld.Dir(10f, 10f));
            var lines = new List<string>();
            foreach ((float azimuth, float elevation) in Directions)
            {
                Vector3 direction = Direction(turret.transform, azimuth, elevation);
                Meteor meteor = Place(turret.AimPivotPosition + direction * 30f);
                for (int i = 0; i < 120; i++) turret.Tick(1f / 60f);
                Assert.AreSame(meteor, turret.Target, "표적을 잡았다");
                float error = Vector3.Angle(turret.AimForward, meteor.transform.position - turret.AimPivotPosition);
                float fromMuzzle = Vector3.Angle(turret.AimForward, meteor.transform.position - turret.MuzzleWorldPosition);
                foreach (Transform muzzle in turret.Muzzles)
                {
                    float own = Vector3.Angle(muzzle.forward, meteor.transform.position - muzzle.position);
                    Assert.Less(own, 1.5f, $"방향({azimuth}도, {elevation}도): {muzzle.name} 에서 본 표적 방향과의 차이 (소켓이 축에서 0.32m 비껴 있어 시차 포함)");
                }
                Assert.Less(error, 1f, $"방향({azimuth}도, {elevation}도): Pitch 노드에서 본 조준 오차");
                Assert.Less(fromMuzzle, 1f, $"방향({azimuth}도, {elevation}도): 포구 가운데에서 본 조준 오차");
                Assert.Less(turret.AimError, 1f);
                lines.Add($"({azimuth}도, {elevation}도) {error:F3}도");
                Object.DestroyImmediate(meteor.gameObject);
            }
            Metric.Log("포탑 조준 오차 (Pitch 노드 기준, 표적 30m): " + string.Join(", ", lines) + " - 모두 1도 이하 (정면 낮게 / 옆 100도 높게 / 뒤 160도 높이 / 바로 위)");
        }

        [Test]
        public void TheTurretsNodeAxes_AreTheModelsOwnLocalAxes_NotUnityUp()
        {
            Turret turret = world.SpawnTurret(TestWorld.Dir(10f, 10f));
            // Yaw 노드의 로컬 Z 가 건물의 위쪽이고 Pitch 노드의 로컬 X 가 오른쪽이다 (조준 코드는 이 축으로만 돌린다)
            Assert.Greater(Vector3.Dot(turret.YawNode.TransformDirection(Vector3.forward), turret.transform.up), 0.9999f, "Yaw 노드의 로컬 Z = 위");
            Assert.Greater(Vector3.Dot(turret.PitchNode.TransformDirection(Vector3.right), turret.transform.right), 0.9999f, "Pitch 노드의 로컬 X = 오른쪽");
            Vector3 yawAxisBefore = turret.YawNode.TransformDirection(Vector3.forward);

            Meteor meteor = Place(turret.AimPivotPosition + Direction(turret.transform, 100f, 35f) * 30f);
            for (int i = 0; i < 120; i++) turret.Tick(1f / 60f);
            // 조준한 뒤: Yaw 축은 여전히 위쪽(Yaw 는 자기 로컬 Z 둘레로만 돈다), Pitch 노드의 로컬 X 는 수평이고 포신 앞쪽과 수직이다
            Assert.Greater(Vector3.Dot(turret.YawNode.TransformDirection(Vector3.forward), yawAxisBefore), 0.99999f, "Yaw 축은 돌려도 그대로");
            Vector3 right = turret.PitchNode.TransformDirection(Vector3.right);
            Assert.AreEqual(0f, Vector3.Dot(right, turret.transform.up), 1e-4f, "Pitch 축은 수평");
            Assert.AreEqual(0f, Vector3.Dot(right, turret.AimForward), 1e-4f, "Pitch 축은 포신 앞쪽과 수직");
            Assert.IsNotNull(meteor);
            Metric.Log("포탑 노드 축: Yaw 노드 로컬 Z = 건물 위쪽 / Pitch 노드 로컬 X = 건물 오른쪽 (조준 전), 옆 100도 높게 35도로 조준한 뒤에도 Yaw 축 불변 · Pitch 축은 수평이고 포신과 수직");
        }

        [Test]
        public void TheMissileLauncher_AimsItsTubesAtTheTarget_WithinOneDegree_FromEveryDirection()
        {
            MissileLauncher launcher = world.SpawnMissileLauncher(TestWorld.Dir(10f, 10f));
            var lines = new List<string>();
            foreach ((float azimuth, float elevation) in Directions)
            {
                Vector3 direction = Direction(launcher.transform, azimuth, elevation);
                Meteor meteor = Place(launcher.AimPivotPosition + direction * 40f);
                launcher.Tick(1f / 60f);   // 발사 장치는 표적 쪽으로 바로 돈다 (회전 시간 없음)
                Assert.AreSame(meteor, launcher.Target);
                float error = Vector3.Angle(launcher.AimForward, meteor.transform.position - launcher.AimPivotPosition);
                Assert.Less(error, 1f, $"방향({azimuth}도, {elevation}도): 조준 오차");
                foreach (Transform socket in launcher.Sockets)
                {
                    Assert.Less(Vector3.Angle(socket.forward, launcher.AimForward), 1e-3f, socket.name + ": 소켓들은 서로 평행");
                }
                lines.Add($"({azimuth}도, {elevation}도) {error:F3}도");
                Object.DestroyImmediate(meteor.gameObject);
                world.Gm.Power.MarkDirty();
            }
            Metric.Log("미사일 발사대 조준 오차 (Pitch 노드 기준, 표적 40m): " + string.Join(", ", lines) + " - 모두 1도 이하");
        }

        [Test]
        public void TheLaser_AimsItsBeamSocketAtTheTarget_WithinOneDegree_FromEveryDirection()
        {
            Laser laser = world.SpawnLaser(TestWorld.Dir(10f, 10f));
            var lines = new List<string>();
            foreach ((float azimuth, float elevation) in Directions)
            {
                Vector3 direction = Direction(laser.transform, azimuth, elevation);
                Meteor meteor = Place(laser.AimPivotPosition + direction * 35f);
                laser.Tick(1f / 60f);
                Assert.AreSame(meteor, laser.Target);
                float error = Vector3.Angle(laser.AimForward, meteor.transform.position - laser.AimPivotPosition);
                float fromSocket = Vector3.Angle(laser.BeamSocket.forward, meteor.transform.position - laser.BeamSocket.position);
                Assert.Less(error, 1f, $"방향({azimuth}도, {elevation}도): 조준 오차");
                Assert.Less(fromSocket, 1f, $"방향({azimuth}도, {elevation}도): 빔 소켓에서 본 표적 방향과 소켓 앞쪽의 차이");
                lines.Add($"({azimuth}도, {elevation}도) {error:F3}도");
                Object.DestroyImmediate(meteor.gameObject);
            }
            Metric.Log("레이저 조준 오차 (Pitch 노드 기준, 표적 35m): " + string.Join(", ", lines) + " - 모두 1도 이하");
        }

        // ── 발사 / 빔 / 미사일의 시작점과 방향 = 소켓 ───────────────

        static List<LineRenderer> ActiveTracers()
        {
            return FxRunner.Instance.GetComponentsInChildren<LineRenderer>(false).Where(l => l.name == "Tracer").ToList();
        }

        [Test]
        public void TheTurretShoots_FromItsMuzzleSockets_InTurn_AlongTheSocketForward()
        {
            Turret turret = world.SpawnTurret(TestWorld.Dir(10f, 10f));
            world.Gm.Power.Connect(world.SpawnExtractor(TestWorld.Dir(40f, 80f), 2, 1), turret);
            Meteor meteor = Place(turret.AimPivotPosition + Direction(turret.transform, 30f, 20f) * 30f);

            // 한 발씩: 발사한 틱의 예광이 그 순간의 소켓 위치에서 소켓 forward 로 나갔는지 바로 본다 (포신은 그 뒤에도 계속 돌 수 있다)
            int tracersBefore = ActiveTracers().Count;
            var starts = new List<string>();
            for (int shot = 0; shot < 2; shot++)
            {
                int safety = 0;
                while (turret.ShotsFired == shot && safety++ < 600) turret.Tick(1f / 60f);
                Assert.AreEqual(shot + 1, turret.ShotsFired, "발사 " + (shot + 1));
                List<LineRenderer> tracers = ActiveTracers();
                Assert.AreEqual(tracersBefore + shot + 1, tracers.Count, "발사마다 예광 하나");
                LineRenderer line = tracers[tracers.Count - 1];
                Vector3 start = line.GetPosition(0), end = line.GetPosition(1);
                Transform socket = turret.Muzzles[shot];
                Assert.Less(Vector3.Distance(start, socket.position), 1e-3f, $"{shot + 1}번째 발: 시작점 = {socket.name} 위치");
                Assert.Less(Vector3.Angle(end - start, socket.forward), 0.01f, $"{shot + 1}번째 발: 방향 = {socket.name} 의 forward");
                Assert.AreEqual(Vector3.Distance(socket.position, meteor.transform.position), Vector3.Distance(start, end), 1e-2f, "예광은 표적까지의 거리만큼 뻗는다");
                starts.Add($"{socket.name} 위치 오차 {Vector3.Distance(start, socket.position):F5}m / 방향 오차 {Vector3.Angle(end - start, socket.forward):F4}도 / 표적과의 어긋남 {Vector3.Angle(end - start, meteor.transform.position - start):F3}도");
            }
            Assert.IsNotNull(meteor);
            Metric.Log("포탑 발사: 첫 발 포구 1 / 둘째 발 포구 2 에서 번갈아, " + string.Join(", ", starts));
        }

        [Test]
        public void TheMissiles_LeaveFromTheFourSockets_InTurn_AlongTheSocketForward()
        {
            world.Config.missileLauncher.reloadSeconds = 0.05f;   // 0.06초 틱마다 한 발씩 나가게 한다 (재장전이 틱보다 짧다)
            world.Config.missileLauncher.salvoIntervalSeconds = 0f;   // 9차 5단계: 연사 간격(기본 0.5초)도 없앤다
            MissileLauncher launcher = world.SpawnMissileLauncher(TestWorld.Dir(10f, 10f));
            world.Gm.Power.Connect(world.SpawnExtractor(TestWorld.Dir(40f, 80f), 2, 1), launcher);
            Meteor meteor = Place(launcher.AimPivotPosition + Direction(launcher.transform, 40f, 25f) * 40f);

            var lines = new List<string>();
            for (int shot = 0; shot < 8; shot++)
            {
                launcher.Tick(0.06f);
                Assert.AreEqual(shot + 1, launcher.MissilesLaunched, "발사 " + (shot + 1));
                Missile missile = Missile.Active[Missile.Active.Count - 1];
                Transform socket = launcher.Sockets[shot % 4];
                float start = Vector3.Distance(missile.transform.position, socket.position);
                float direction = Vector3.Angle(missile.Direction, socket.forward);
                Assert.Less(start, 1e-3f, $"{shot + 1}번째 미사일: 시작점 = {socket.name} 위치");
                Assert.Less(direction, 0.01f, $"{shot + 1}번째 미사일: 방향 = {socket.name} 의 forward");
                if (shot < 4) lines.Add($"{socket.name} 위치 오차 {start:F5}m / 방향 오차 {direction:F4}도");
            }
            Assert.IsNotNull(meteor);
            Metric.Log("미사일 발사: 소켓 4개에서 번갈아 (8발: 01 -> 04 를 두 바퀴), " + string.Join(", ", lines));
        }

        [Test]
        public void TheLaserBeam_StartsAtTheBeamSocket_AndPointsAlongItsForward()
        {
            Laser laser = world.SpawnLaser(TestWorld.Dir(10f, 10f));
            world.Gm.Power.Connect(world.SpawnExtractor(TestWorld.Dir(40f, 80f), 2, 1), laser);
            Meteor meteor = Place(laser.AimPivotPosition + Direction(laser.transform, -70f, 30f) * 35f);

            laser.Tick(1f / 60f);
            laser.Tick(1f / 60f);
            Assert.IsTrue(laser.BeamActive, "빔이 나간다");
            Vector3 start = laser.Beam.GetPosition(0), end = laser.Beam.GetPosition(1);
            Assert.Less(Vector3.Distance(start, laser.BeamSocket.position), 1e-3f, "빔 시작 = 빔 소켓 위치");
            Assert.Less(Vector3.Angle(end - start, laser.BeamSocket.forward), 1f, "빔 방향 = 빔 소켓의 forward");
            Assert.AreEqual(0f, Vector3.Distance(end, meteor.TargetPosition), 1e-3f, "빔 끝 = 표적");
            Metric.Log($"레이저 빔: 시작점 오차 {Vector3.Distance(start, laser.BeamSocket.position):F5}m, 빔 방향과 소켓 forward 의 차이 {Vector3.Angle(end - start, laser.BeamSocket.forward):F4}도");
        }

        // ── 송수신기 접시 ───────────────────────────────────────

        [Test]
        public void TheRelayDishes_FaceTheirPartner_WithinOneDegree_OnThePlanetAndTowardTheSky()
        {
            Transmitter transmitter = world.SpawnTransmitter(TestWorld.Dir(30f, 20f));
            var lines = new List<string>();
            // 같은 행성 위 세 방위 (250m 거리)
            foreach (float azimuth in new[] { 0f, 120f, 250f })
            {
                Vector3 partnerDir = world.Offset(TestWorld.Dir(30f, 20f), 250f, Quaternion.AngleAxis(azimuth, transmitter.transform.up) * transmitter.transform.forward);
                Receiver receiver = world.SpawnReceiver(partnerDir);
                world.Gm.Transmission.Pair(transmitter, receiver);
                float t = transmitter.FaceThePartner(), r = receiver.FaceThePartner();
                Assert.Less(t, 1f, $"방위 {azimuth}도 송신기 접시");
                Assert.Less(r, 1f, $"방위 {azimuth}도 수신기 접시");
                Assert.Less(transmitter.DishErrorToPartner, 1f);
                Assert.Less(receiver.DishErrorToPartner, 1f);
                lines.Add($"행성 방위 {azimuth}도: 송신기 {transmitter.DishErrorToPartner:F4}도 / 수신기 {receiver.DishErrorToPartner:F4}도");
                world.Gm.Transmission.Unpair(transmitter);
                Object.DestroyImmediate(receiver.gameObject);
            }

            // 하늘의 소행성 위 수신기 (올려다보는 큰 고도)
            Asteroid asteroid = world.AsteroidNamed("L1");
            world.SetSky(300.0);
            Receiver sky = (Receiver)world.SpawnBuildingLocal(asteroid, BuildingKind.Receiver, Vector3.up);
            world.Gm.Transmission.Pair(transmitter, sky);
            transmitter.FaceThePartner();
            sky.FaceThePartner();
            Vector3 toSky = sky.AntennaPosition - transmitter.Dish.position;
            float elevation = 90f - Vector3.Angle(toSky, transmitter.transform.up);
            Assert.Less(transmitter.DishErrorToPartner, 1f, "소행성 쪽 송신기 접시");
            Assert.Less(sky.DishErrorToPartner, 1f, "소행성 위 수신기 접시");
            lines.Add($"소행성 L1 (고도각 {elevation:F1}도, 거리 {toSky.magnitude:F0}m): 송신기 {transmitter.DishErrorToPartner:F4}도 / 수신기 {sky.DishErrorToPartner:F4}도");
            Metric.Log("송수신기 접시가 짝을 향한 오차 (Socket_Beam forward 기준): " + string.Join(" / ", lines));
        }

        [Test]
        public void TheYawNode_TurnsOnlyAroundItsLocalZ_AndTheDish_OnlyAroundItsLocalX()
        {
            // 3차 1단계: 좌우는 *_Yaw(원본 로컬 Z), 상하는 *_Dish(로컬 X) - 임시로 접시 하나가 방위까지 돌던 처리를 없앴다.
            Transmitter transmitter = world.SpawnTransmitter(TestWorld.Dir(30f, 20f));
            Transform yaw = transmitter.YawNode, dish = transmitter.Dish;
            Quaternion yawRest = yaw.localRotation, dishRest = dish.localRotation;
            Vector3 yawAxisWorld = yaw.TransformDirection(Vector3.forward);
            var lines = new List<string>();
            foreach (float azimuth in new[] { 40f, 160f, 290f })
            {
                Vector3 partnerDir = world.Offset(TestWorld.Dir(30f, 20f), 250f, Quaternion.AngleAxis(azimuth, transmitter.transform.up) * transmitter.transform.forward);
                Receiver receiver = world.SpawnReceiver(partnerDir);
                world.Gm.Transmission.Pair(transmitter, receiver);
                transmitter.FaceThePartner();

                // Yaw 노드의 회전 = 자기 로컬 Z 둘레의 회전 하나뿐 (로컬 회전축이 Z)
                Quaternion yawDelta = Quaternion.Inverse(yawRest) * yaw.localRotation;
                yawDelta.ToAngleAxis(out float yawAngle, out Vector3 yawAxis);
                if (yawAngle > 0.01f) Assert.Greater(Mathf.Abs(Vector3.Dot(yawAxis.normalized, Vector3.forward)), 0.9999f, $"방위 {azimuth}도: Yaw 는 로컬 Z 둘레로만 돈다 (축 {yawAxis})");
                // Dish 노드의 Yaw 에 대한 상대 회전 = 로컬 X 둘레의 회전 하나뿐
                Quaternion dishDelta = Quaternion.Inverse(dishRest) * dish.localRotation;
                dishDelta.ToAngleAxis(out float dishAngle, out Vector3 dishAxis);
                if (dishAngle > 0.01f) Assert.Greater(Mathf.Abs(Vector3.Dot(dishAxis.normalized, Vector3.right)), 0.9999f, $"방위 {azimuth}도: 접시는 로컬 X 둘레로만 돈다 (축 {dishAxis})");
                Assert.Less(transmitter.DishErrorToPartner, 1f, $"방위 {azimuth}도 조준 오차");
                lines.Add($"방위 {azimuth}도: Yaw {yawAngle:F1}도 (축 로컬 Z) / 접시 {dishAngle:F1}도 (축 로컬 X) -> 오차 {transmitter.DishErrorToPartner:F4}도");
                world.Gm.Transmission.Unpair(transmitter);
                Object.DestroyImmediate(receiver.gameObject);
            }
            Assert.Greater(Vector3.Dot(yaw.TransformDirection(Vector3.forward), yawAxisWorld), 0.9999f, "Yaw 의 회전축(월드)은 돌아도 그대로 (위쪽)");
            Metric.Log("송수신기 Yaw / 접시 분리: " + string.Join(" / ", lines));
        }

        [Test]
        public void ADishWithNoPartner_StaysWhereItWas_AndTheAimErrorReadsMinusOne()
        {
            Transmitter transmitter = world.SpawnTransmitter(TestWorld.Dir(30f, 20f));
            Quaternion before = transmitter.Dish.rotation, beforeYaw = transmitter.YawNode.rotation;
            Assert.AreEqual(-1f, transmitter.FaceThePartner());
            Assert.AreEqual(-1f, transmitter.DishErrorToPartner);
            Assert.AreEqual(0f, Quaternion.Angle(before, transmitter.Dish.rotation), 1e-5f, "짝이 없으면 접시는 가만히");
            Assert.AreEqual(0f, Quaternion.Angle(beforeYaw, transmitter.YawNode.rotation), 1e-5f, "짝이 없으면 Yaw 도 가만히");
        }
    }
}
