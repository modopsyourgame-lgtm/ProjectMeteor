using NUnit.Framework;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// Esc 로 커서를 풀지 말지의 판정 (2차 8단계 수정 라운드 11): GameManager.Update 가 쓰는 순수 함수다.
    /// 모달 패널이 열려 있는 동안의 Esc 는 패널 취소에 쓰이고 커서는 그대로 잠겨 있어야 한다. 모달 패널을 켜는 곳은 3차 2단계에서 로켓 목적지 선택 화면이 없어지면서 지금은 없지만
    /// (GameManager.ModalOpen 장치만 남아 있다) 판정은 그대로다. 실제 Update 경로(가짜 커서의 잠금 상태를 읽는다)는 PlayMode CursorLockPlayTests 가 본다.
    /// (예전 RocketConfigAndTextTests 에서 로켓 시험이 없어지면서 남은 시험을 옮겼다.)
    /// </summary>
    public class CursorUnlockRuleTests
    {
        [Test]
        public void TheEscKey_UnlocksTheCursor_OnlyWhenNoModalPanelIsOpen()
        {
            // GameManager.Update 가 쓰는 판정이다. 배치 모드는 커서 잠금이 꺼져 있어 Update 의 분기를 실제 키로 못 돌리므로 판정을 순수 함수로 빼서 네 조합을 모두 단정한다
            // (실제 Update 경로는 PlayMode CursorLockPlayTests 가 가짜 커서(FakeCursor)의 잠금 상태로 본다).
            Assert.IsTrue(GameManager.ShouldUnlockCursor(true, false), "Esc + 패널 없음: 커서를 푼다");
            Assert.IsFalse(GameManager.ShouldUnlockCursor(true, true), "Esc + 모달 패널이 열려 있음: 패널 취소에 쓰고 커서는 그대로");
            Assert.IsFalse(GameManager.ShouldUnlockCursor(false, false), "Esc 를 안 눌렀으면 풀지 않는다");
            Assert.IsFalse(GameManager.ShouldUnlockCursor(false, true));
            Metric.Log("Esc 커서 해제 판정(순수): Esc+패널없음 -> 해제 True, Esc+패널열림 -> 해제 False, Esc 안 누름(패널 없음/열림) -> False/False");
        }
    }
}
