using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 에셋 연결 5단계: 플레이어 모델. 3인칭에서는 몸체가 보이고 양팔을 내린 차렷 자세(팔 뼈 회전만, 걷기 애니메이션 없음)이며 권총은 오른손 뼈에 Socket_Grip 으로 붙는다.
    /// 1인칭에서는 몸체 메시를 숨기되(ShadowsOnly) 그림자는 그대로이고 권총은 카메라 앞에 고정된다. 사격 위치는 권총의 Socket_Muzzle. Humanoid Avatar 는 유효하다.
    /// [Test] 안에서는 카메라 장치의 LateUpdate 가 돌지 않으므로 rig.Place(dt) 를 직접 부른다.
    /// </summary>
    public class PlayerAvatarPlayTests
    {
        TestWorld world;
        Camera cam;

        [SetUp]
        public void SetUp()
        {
            world = TestWorld.Create();
            world.Planet.RotationSpeedDeg = 0f;
        }

        [TearDown]
        public void TearDown() => world.Dispose();

        PlayerAvatar Spawn(out PlayerController player, out PlayerCameraRig rig)
        {
            cam = world.CreateCamera();
            player = world.SpawnPlayer(Vector3.up);
            rig = player.GetComponent<PlayerCameraRig>();
            PlayerAvatar avatar = player.GetComponentInChildren<PlayerAvatar>();
            Assert.IsNotNull(avatar, "플레이어 프리팹에 PlayerAvatar");
            Assert.AreSame(avatar, rig.Avatar, "카메라 장치가 아바타를 안다");
            return avatar;
        }

        static void Show(PlayerCameraRig rig, CameraMode mode)
        {
            rig.SetMode(mode);
            rig.Place(10f);   // 전환 보간을 한 번에 끝낸다
        }

        [Test]
        public void TheHumanoidAvatar_IsValid_AndTheModelStaysFullyActive()
        {
            PlayerAvatar avatar = Spawn(out PlayerController player, out PlayerCameraRig rig);
            Assert.IsNotNull(avatar.Animator, "Humanoid 모델에는 Animator 가 따라온다");
            Assert.IsNotNull(avatar.Avatar);
            Assert.IsTrue(avatar.Avatar.isValid, "Avatar isValid");
            Assert.IsTrue(avatar.Avatar.isHuman, "Avatar isHuman");
            Assert.IsNull(avatar.Animator.runtimeAnimatorController, "컨트롤러가 없다: 걷기 같은 애니메이션이 뼈를 덮어쓰지 않는다");
            Assert.IsTrue(avatar.gameObject.activeSelf);
            Assert.Greater(avatar.BodyRenderers.Count, 0, "몸체 렌더러");
            Metric.Log($"플레이어 Avatar: isValid=True isHuman=True (생성된 플레이어에서), Animator 컨트롤러 없음, 몸체 렌더러 {avatar.BodyRenderers.Count}개 (권총 제외)");
        }

        [Test]
        public void TheArmsHangDown_InTheAttentionPose_ByRotatingOnlyTheUpperArmBones()
        {
            PlayerAvatar avatar = Spawn(out PlayerController player, out PlayerCameraRig rig);
            Vector3 up = avatar.transform.up;
            float spread = world.Config.avatar.armSpreadDegrees;
            float left = Vector3.Angle(avatar.LeftLowerArm.position - avatar.LeftUpperArm.position, -up);
            float right = Vector3.Angle(avatar.RightLowerArm.position - avatar.RightUpperArm.position, -up);
            Assert.AreEqual(spread, left, 0.5f, "왼팔: 아래쪽에서 몸 바깥으로 설정 각도만큼");
            Assert.AreEqual(spread, right, 0.5f, "오른팔");

            // 손은 허리(약 0.92m) 아래로 내려와 있고, 양손은 몸의 양쪽에 있다
            Vector3 feet = player.transform.position;
            float leftHeight = Vector3.Dot(avatar.LeftLowerArm.position - feet, up);
            float rightHandHeight = Vector3.Dot(avatar.RightHand.position - feet, up);
            Assert.Less(rightHandHeight, 0.92f, "오른손이 허리 아래");
            Vector3 side = avatar.transform.right;
            float lateralLeft = Vector3.Dot(avatar.LeftLowerArm.position - avatar.RightLowerArm.position, side);
            Assert.AreNotEqual(0f, lateralLeft, "양팔은 서로 반대쪽");

            // 팔 뼈(위팔)만 돌렸다: 그 밖의 뼈는 모델의 원래 회전 그대로
            CollectionAssert.AreEquivalent(new[] { "LeftUpperArm", "RightUpperArm" }, avatar.BonesChangedByPose.ToArray());

            // 같은 자세를 다시 적용해도 더 바뀌지 않는다
            Quaternion l0 = avatar.LeftUpperArm.rotation, r0 = avatar.RightUpperArm.rotation;
            avatar.ApplyAttentionPose();
            Assert.Less(Quaternion.Angle(l0, avatar.LeftUpperArm.rotation), 0.01f);
            Assert.Less(Quaternion.Angle(r0, avatar.RightUpperArm.rotation), 0.01f);
            Metric.Log($"차렷 자세: 팔이 아래에서 바깥으로 {left:F2} / {right:F2}도 (설정 {spread}도), 오른손 높이 {rightHandHeight:F2}m, 회전이 바뀐 뼈 {string.Join(" · ", avatar.BonesChangedByPose)} (팔 뼈만), 다시 적용해도 변화 0");
        }

        [UnityTest]
        public IEnumerator ThePose_StaysWhileFramesRun_NoAnimatorOverwritesTheBones()
        {
            PlayerAvatar avatar = Spawn(out PlayerController player, out PlayerCameraRig rig);
            yield return null;
            Quaternion left = avatar.LeftUpperArm.localRotation, right = avatar.RightUpperArm.localRotation;
            for (int i = 0; i < 20; i++) yield return null;
            Assert.Less(Quaternion.Angle(left, avatar.LeftUpperArm.localRotation), 0.001f, "프레임이 흘러도 왼팔 자세 그대로");
            Assert.Less(Quaternion.Angle(right, avatar.RightUpperArm.localRotation), 0.001f, "프레임이 흘러도 오른팔 자세 그대로");
            float angle = Vector3.Angle(avatar.RightLowerArm.position - avatar.RightUpperArm.position, -avatar.transform.up);
            Assert.AreEqual(world.Config.avatar.armSpreadDegrees, angle, 0.5f);
            Metric.Log($"프레임 21개 뒤에도 팔 자세 그대로 (회전 변화 0.001도 미만, 아래에서 {angle:F2}도)");
        }

        [Test]
        public void InThirdPerson_TheBodyIsVisible_AndThePistolIsInTheRightHandByItsGripSocket()
        {
            PlayerAvatar avatar = Spawn(out PlayerController player, out PlayerCameraRig rig);
            Show(rig, CameraMode.ThirdPerson);
            Assert.IsTrue(avatar.IsThirdPerson);
            Assert.IsTrue(avatar.BodyVisible, "3인칭에서는 몸체가 보인다");
            foreach (Renderer r in avatar.BodyRenderers)
            {
                Assert.IsTrue(r.enabled);
                Assert.AreEqual(ShadowCastingMode.On, r.shadowCastingMode, r.name + ": 보이고 그림자도 드리운다");
            }

            Assert.AreSame(avatar.RightHand, avatar.Pistol.parent, "권총은 오른손 뼈의 자식");
            float grip = Vector3.Distance(avatar.PistolGrip.position, avatar.PalmPosition);
            Assert.Less(grip, 0.005f, "권총의 Socket_Grip 이 손바닥 위치");
            Assert.Less(Vector3.Angle(avatar.Pistol.forward, avatar.transform.forward), 0.5f, "권총은 캐릭터 앞쪽을 향한다");
            Assert.Less(Vector3.Angle(avatar.Pistol.up, avatar.transform.up), 0.5f);
            float ahead = Vector3.Dot(avatar.PistolMuzzle.position - avatar.PistolGrip.position, avatar.transform.forward);
            Assert.Greater(ahead, 0.15f, "총구는 그립보다 앞");

            // 손이 따라 움직이면 권총도 같이 간다 (손의 자식이라서)
            Vector3 gripLocal = avatar.RightHand.InverseTransformPoint(avatar.PistolGrip.position);
            avatar.RightHand.position += Vector3.up * 0.1f;
            Assert.Less(Vector3.Distance(avatar.RightHand.InverseTransformPoint(avatar.PistolGrip.position), gripLocal), 1e-3f, "손 기준 권총 위치 불변 (행성 반지름 6000m 의 float 정밀도 안쪽)");
            Metric.Log($"3인칭: 몸체 렌더러 {avatar.BodyRenderers.Count}개 보임 (그림자 켬), 권총은 오른손 뼈의 자식, Socket_Grip 과 손바닥 거리 {grip:F4}m, 권총 방향과 캐릭터 앞쪽 {Vector3.Angle(avatar.Pistol.forward, avatar.transform.forward):F3}도, 총구가 그립보다 {ahead:F2}m 앞");
        }

        [Test]
        public void InFirstPerson_TheBodyMeshIsHiddenButKeepsItsShadow_AndThePistolIsFixedInFrontOfTheCamera()
        {
            PlayerAvatar avatar = Spawn(out PlayerController player, out PlayerCameraRig rig);
            AvatarConfig cfg = world.Config.avatar;

            Show(rig, CameraMode.FirstPerson);
            Assert.IsFalse(avatar.IsThirdPerson);
            Assert.IsFalse(avatar.BodyVisible, "1인칭에서는 몸체 메시가 보이지 않는다");
            Assert.IsTrue(avatar.gameObject.activeSelf, "모델 오브젝트는 켜진 채 (그림자 · 뼈가 살아 있다)");
            foreach (Renderer r in avatar.BodyRenderers)
            {
                Assert.IsTrue(r.enabled, r.name + ": 렌더러는 켜져 있다");
                Assert.AreEqual(ShadowCastingMode.ShadowsOnly, r.shadowCastingMode, r.name + ": 그림자만 드리운다");
            }
            Vector3 wanted = cam.transform.position + cam.transform.forward * cfg.firstPersonPistolForward + cam.transform.right * cfg.firstPersonPistolRight - cam.transform.up * cfg.firstPersonPistolDown;
            float muzzleError = Vector3.Distance(avatar.PistolMuzzle.position, wanted);
            Assert.Less(muzzleError, 1e-3f, "총구는 카메라 기준 (오른쪽, 아래, 앞) 위치");
            Assert.Less(Quaternion.Angle(avatar.Pistol.rotation, cam.transform.rotation), 0.01f, "권총은 카메라와 같은 방향");
            foreach (Renderer r in avatar.Pistol.GetComponentsInChildren<Renderer>())
            {
                Assert.IsTrue(r.enabled);
                Assert.AreEqual(ShadowCastingMode.On, r.shadowCastingMode, "권총은 1인칭에서도 보이고 그림자를 드리운다");
            }

            // 카메라(시점)가 돌면 권총도 따라 돈다
            rig.SetPitch(35f);
            rig.Place(0.016f);
            Vector3 wanted2 = cam.transform.position + cam.transform.forward * cfg.firstPersonPistolForward + cam.transform.right * cfg.firstPersonPistolRight - cam.transform.up * cfg.firstPersonPistolDown;
            Assert.Less(Vector3.Distance(avatar.PistolMuzzle.position, wanted2), 1e-3f, "시점을 위로 35도 들어도 총구는 화면 오른쪽 아래");

            // 3인칭으로 갔다가 돌아와도 같다
            Show(rig, CameraMode.ThirdPerson);
            Assert.IsTrue(avatar.BodyVisible);
            Assert.AreSame(avatar.RightHand, avatar.Pistol.parent);
            Assert.Less(Vector3.Distance(avatar.PistolGrip.position, avatar.PalmPosition), 0.005f, "3인칭으로 돌아오면 권총이 다시 손에");
            Show(rig, CameraMode.FirstPerson);
            Assert.IsFalse(avatar.BodyVisible);
            Assert.Less(Vector3.Distance(avatar.PistolMuzzle.position, cam.transform.position + cam.transform.forward * cfg.firstPersonPistolForward + cam.transform.right * cfg.firstPersonPistolRight - cam.transform.up * cfg.firstPersonPistolDown), 1e-3f);
            Metric.Log($"1인칭: 몸체 렌더러 {avatar.BodyRenderers.Count}개는 켜진 채 ShadowsOnly (메시 안 보임 + 그림자 유지), 권총 총구가 카메라 기준 (오른쪽 {cfg.firstPersonPistolRight} / 아래 {cfg.firstPersonPistolDown} / 앞 {cfg.firstPersonPistolForward}m) 위치에서 {muzzleError:F5}m, 권총은 카메라와 같은 방향, 3인칭 <-> 1인칭 전환을 두 번 해도 상태가 같다");
        }

        [Test]
        public void TheBodyBlendThreshold_SwitchesTheVisibilityPartWayThroughTheCameraTransition()
        {
            PlayerAvatar avatar = Spawn(out PlayerController player, out PlayerCameraRig rig);
            Show(rig, CameraMode.FirstPerson);
            Assert.IsFalse(avatar.BodyVisible);
            rig.SetMode(CameraMode.ThirdPerson);
            float step = 0.02f;
            rig.Place(step);
            bool shownEarly = avatar.BodyVisible;
            int frames = 1;
            while (!avatar.BodyVisible && frames < 200) { rig.Place(step); frames++; }
            Assert.IsTrue(avatar.BodyVisible, "보간이 끝나기 전에 몸체가 나타난다");
            Assert.Less(rig.Blend, 1f, "전환이 아직 끝나기 전 (blend 0.15 를 넘는 순간)");
            Assert.Greater(rig.Blend, 0.15f);
            Metric.Log($"카메라 전환 {frames}프레임째(blend {rig.Blend:F3} > 0.15)에 몸체가 나타난다 (첫 프레임에 이미 보였는가: {shownEarly})");
        }

        [UnityTest]
        public IEnumerator TheShot_StartsAtThePistolsMuzzle_InFirstAndThirdPerson()
        {
            var input = new FakeInput();
            GameInput.Source = input;
            PlayerAvatar avatar = Spawn(out PlayerController player, out PlayerCameraRig rig);
            var pistol = player.GetComponent<PistolWeapon>();
            yield return null;

            foreach (CameraMode mode in new[] { CameraMode.FirstPerson, CameraMode.ThirdPerson })
            {
                rig.SetMode(mode);
                yield return new WaitForSeconds(world.Config.player.cameraBlendSeconds + 0.2f);
                Ray ray = rig.AimRay;
                int before = FxRunner.Instance.GetComponentsInChildren<LineRenderer>(false).Count(l => l.name == "Tracer");
                pistol.Fire(ray);
                var tracers = FxRunner.Instance.GetComponentsInChildren<LineRenderer>(false).Where(l => l.name == "Tracer").ToList();
                Assert.AreEqual(before + 1, tracers.Count, mode + ": 한 발 = 예광 하나");
                Vector3 start = tracers[tracers.Count - 1].GetPosition(0);
                Assert.Less(Vector3.Distance(start, avatar.PistolMuzzle.position), 1e-3f, mode + ": 예광 시작 = 권총 Socket_Muzzle");
                Assert.AreEqual(avatar.PistolMuzzle.position, pistol.TracerStart(ray), mode.ToString());
                yield return null;
            }
            Metric.Log("사격 위치: 1인칭 · 3인칭 모두 예광이 권총의 Socket_Muzzle 위치에서 시작한다 (오차 1mm 미만)");
        }
    }
}
