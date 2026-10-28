using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 커서 잠금 경로 (2차 8단계 수정 라운드 11에 로켓 목적지 선택 화면 시험으로 생겼고, 3차 2단계에서 그 화면이 없어지면서 모달 장치만 남겨 옮겼다):
    /// 실제 Update 루프에서 Esc 가 커서를 푸는가. 모달 패널(GameManager.ModalOpen)이 열려 있는 동안의 Esc 는 패널 취소에 쓰이므로 커서를 풀지 않는다.
    /// 지금은 모달을 켜는 화면이 없어서 시험이 ModalOpen 을 직접 켠다. 판정 자체(네 조합)는 EditMode CursorUnlockRuleTests 가 순수 함수로 본다.
    /// </summary>
    public class CursorLockPlayTests
    {
        TestWorld world;

        [SetUp]
        public void SetUp() => world = TestWorld.Create();

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            world.Dispose();
        }

        [UnityTest]
        public IEnumerator TheEscKey_KeepsTheCursorLockedWhileAModalIsOpen_AndUnlocksItOtherwise()
        {
            // TestWorld/배치 모드는 커서 잠금이 꺼져 있어서(GameManager.CursorLockEnabled = false) GameManager.Update 의 Esc 분기가 아예 실행되지 않고,
            // 배치 모드에서는 Cursor.lockState = Locked 도 None 으로 남는다(s8f11p1 에서 확인). 그래서 가짜 커서(FakeCursor)를 꽂고 잠금을 켠 채 실제 Update 루프에서
            // FakeInput 의 Esc 로 GameManager.Update 의 분기를 돌려 가짜 커서의 잠금 상태를 읽는다.
            var input = new FakeInput();
            GameInput.Source = input;
            GameManager gm = world.Gm;
            var cursor = new FakeCursor();
            Time.captureDeltaTime = 0.05f;
            try
            {
                gm.CursorControl = cursor;
                gm.CursorLockEnabled = true;
                gm.LockCursor();
                yield return null;
                yield return null;
                CursorLockMode locked0 = cursor.LockState;
                Assert.AreEqual(CursorLockMode.Locked, locked0, "구성: 커서 잠금을 켰고 잠겨 있다");
                Assert.IsTrue(gm.InputLive);
                Assert.IsTrue(gm.PlayerControlActive);

                // 모달 패널이 열린 채 Esc 한 번: 커서는 그대로 잠겨 있다 (Esc 는 모달을 연 쪽이 취소에 쓴다)
                gm.ModalOpen = true;
                Assert.IsFalse(gm.PlayerControlActive, "모달이 열려 있는 동안 플레이어 조작이 막힌다");
                input.UnlockCursorPressed = true;
                yield return null;
                input.UnlockCursorPressed = false;
                CursorLockMode afterModalEsc = cursor.LockState;
                Assert.AreEqual(CursorLockMode.Locked, afterModalEsc, "모달 중 Esc: 커서는 풀리지 않는다");
                Assert.IsTrue(gm.InputLive, "커서가 잠겨 있으니 '화면을 클릭하면 조작이 재개됩니다' 상태가 아니다");
                Assert.IsTrue(gm.ModalOpen, "GameManager 는 모달을 닫지 않는다 (닫는 것은 모달을 연 쪽의 일)");

                // 모달을 닫으면 클릭 없이 바로 조작할 수 있다
                gm.ModalOpen = false;
                bool controlAfterModalEsc = gm.PlayerControlActive;
                Assert.IsTrue(controlAfterModalEsc, "모달을 닫은 뒤 클릭 없이 바로 조작할 수 있다");
                yield return null;
                Assert.AreEqual(CursorLockMode.Locked, cursor.LockState, "다음 프레임에도 잠겨 있다");

                // 모달이 없을 때 Esc: 커서가 풀린다
                input.UnlockCursorPressed = true;
                yield return null;
                input.UnlockCursorPressed = false;
                CursorLockMode afterPlainEsc = cursor.LockState;
                Assert.AreEqual(CursorLockMode.None, afterPlainEsc, "모달이 없을 때 Esc: 커서가 풀린다");
                Assert.IsFalse(gm.InputLive);
                Assert.IsFalse(gm.PlayerControlActive);
                Metric.Log($"모달 중 Esc 와 커서(실제 Update 루프, 커서 잠금 켬): 시작 {locked0} -> 모달 열고 Esc 한 번 -> 커서 {afterModalEsc} -> 모달 닫음 -> 조작 가능 {controlAfterModalEsc} -> 모달 없이 Esc -> 커서 {afterPlainEsc}");
            }
            finally
            {
                gm.ModalOpen = false;
                gm.CursorLockEnabled = false;
                gm.CursorControl = null;
                input.UnlockCursorPressed = false;
            }
        }
    }
}
