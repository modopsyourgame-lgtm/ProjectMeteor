using NUnit.Framework;

namespace ProjectMeteor.Tests
{
    /// <summary>신규 방어시설 3종(2차 4단계)의 정보 패널 문구(순수 함수)와 건설 도구 번호 매핑</summary>
    public class DefenseFacilityTextTests
    {
        [Test]
        public void MinutesSeconds_RoundsUp_AndShowsTheTenMinuteRestart()
        {
            Assert.AreEqual("10:00", HudView.MinutesSeconds(600f));
            Assert.AreEqual("9:59", HudView.MinutesSeconds(599f));
            Assert.AreEqual("9:59", HudView.MinutesSeconds(598.4f), "올림: 598.4초 남았으면 9:59");
            Assert.AreEqual("0:01", HudView.MinutesSeconds(0.2f), "0.2초 남아도 0:01");
            Assert.AreEqual("0:00", HudView.MinutesSeconds(0f));
            Assert.AreEqual("0:00", HudView.MinutesSeconds(-3f));
            Assert.AreEqual("20:00", HudView.MinutesSeconds(1200f));
            Assert.AreEqual("1:05", HudView.MinutesSeconds(65f));
            Metric.Log($"재가동 남은 시간 표시: 600초 {HudView.MinutesSeconds(600f)}, 599초 {HudView.MinutesSeconds(599f)}, 65초 {HudView.MinutesSeconds(65f)}, 0.2초 {HudView.MinutesSeconds(0.2f)}");
        }

        [Test]
        public void ShieldHealthText_ShowsHealth_OrTheRestartCountdown()
        {
            Assert.AreEqual("보호막  400 / 400  (100%)", HudView.ShieldHealthText(400f, 400f, false, 0f, 1f));
            Assert.AreEqual("보호막  280 / 400  (70%)", HudView.ShieldHealthText(280f, 400f, false, 0f, 1f));
            string offline = HudView.ShieldHealthText(0f, 400f, true, 600f, 1f);
            StringAssert.Contains("꺼짐", offline);
            StringAssert.Contains("재가동까지 10:00", offline);
            string slow = HudView.ShieldHealthText(0f, 400f, true, 300f, 0.5f);
            StringAssert.Contains("재가동까지 10:00", slow, "효율 0.5 라 남은 300초는 실제로 600초 걸린다");
            StringAssert.Contains("50%", slow);
            string stopped = HudView.ShieldHealthText(0f, 400f, true, 300f, 0f);
            StringAssert.Contains("재가동 정지", stopped);
            StringAssert.Contains("5:00", stopped);
            Metric.Log($"보호막 패널 문구: '{HudView.ShieldHealthText(280f, 400f, false, 0f, 1f)}' / 오프라인 '{offline}' / 효율 50% '{slow}' / 전력 없음 '{stopped}'");
        }

        [Test]
        public void ShieldStateText_CoversEveryState()
        {
            Assert.AreEqual("상태  가동 중", HudView.ShieldStateText(ShieldState.Ready, 0f, 20f));
            StringAssert.Contains("2.5초 후 회복", HudView.ShieldStateText(ShieldState.Holding, 2.5f, 20f));
            StringAssert.Contains("+20/초", HudView.ShieldStateText(ShieldState.Regenerating, 0f, 20f));
            StringAssert.Contains("전력 없음", HudView.ShieldStateText(ShieldState.NoPower, 0f, 0f));
            StringAssert.Contains("오프라인", HudView.ShieldStateText(ShieldState.Offline, 0f, 0f));
        }

        [Test]
        public void MissileReloadText_ReportsLoadedReloadingAndStalled()
        {
            Assert.AreEqual("재장전  장전 완료", HudView.MissileReloadText(0f, 1f));
            Assert.AreEqual("재장전  장전 완료", HudView.MissileReloadText(-0.01f, 0f));
            Assert.AreEqual("재장전  1.5초 남음", HudView.MissileReloadText(1.5f, 1f));
            Assert.AreEqual("재장전  3.0초 남음", HudView.MissileReloadText(1.5f, 0.5f), "효율 0.5: 남은 1.5(효율 100% 기준)는 실제로 3.0초");
            StringAssert.Contains("정지", HudView.MissileReloadText(1.5f, 0f));
            Metric.Log($"미사일 패널 문구: 장전 완료 '{HudView.MissileReloadText(0f, 1f)}' / 재장전 '{HudView.MissileReloadText(1.5f, 1f)}' / 효율 50% '{HudView.MissileReloadText(1.5f, 0.5f)}' / 전력 없음 '{HudView.MissileReloadText(1.5f, 0f)}'");
        }

        [Test]
        public void LaserBeamText_ReportsIdleOffAndFiring()
        {
            StringAssert.Contains("대기", HudView.LaserBeamText(false, false, 40f, 1f));
            StringAssert.Contains("꺼짐", HudView.LaserBeamText(true, false, 40f, 0f));
            Assert.AreEqual("빔  대기 (미탐지 · 전력 예약)", HudView.LaserBeamText(true, false, 40f, 0.35f));
            Assert.AreEqual("빔  대기 (미탐지 · 전력 예약)", HudView.LaserBeamText(true, false, 40f, 0.00001f), "반올림효율0%여도 전력은 있다");
            string firing = HudView.LaserBeamText(true, true, 40f, 1f);
            StringAssert.Contains("발사 중", firing);
            StringAssert.Contains("40", firing);
            StringAssert.Contains("20", HudView.LaserBeamText(true, true, 40f, 0.5f), "효율 0.5 면 초당 피해 20");
            Metric.Log($"레이저 패널 문구: 대기 '{HudView.LaserBeamText(false, false, 40f, 1f)}' / 전력 없음 '{HudView.LaserBeamText(true, false, 40f, 0f)}' / 발사 '{firing}' / 효율 50% '{HudView.LaserBeamText(true, true, 40f, 0.5f)}'");
        }

        [Test]
        public void BuildToolNumbers_ExtendTheMenu_WithoutChangingTheOldOnes()
        {
            // 기존 도구의 번호(enum 값)는 그대로, 신규 3종은 뒤에 붙는다
            Assert.AreEqual(0, (int)BuildTool.None);
            Assert.AreEqual(1, (int)BuildTool.Extractor);
            Assert.AreEqual(2, (int)BuildTool.Turret);
            Assert.AreEqual(3, (int)BuildTool.Wire);
            Assert.AreEqual(4, (int)BuildTool.MissileLauncher);
            Assert.AreEqual(5, (int)BuildTool.Laser);
            Assert.AreEqual(6, (int)BuildTool.ShieldGenerator);
            Assert.AreEqual(5, (int)BuildingKind.ShieldGenerator + 1, "BuildingKind 도 뒤에 추가: Extractor 0, Turret 1, MissileLauncher 2, Laser 3, ShieldGenerator 4");
            Assert.AreEqual(0, (int)BuildingKind.Extractor);
            Assert.AreEqual(1, (int)BuildingKind.Turret);

            Assert.IsTrue(BuildController.TryKindOf(BuildTool.Extractor, out BuildingKind kind));
            Assert.AreEqual(BuildingKind.Extractor, kind);
            Assert.IsTrue(BuildController.TryKindOf(BuildTool.Turret, out kind));
            Assert.AreEqual(BuildingKind.Turret, kind);
            Assert.IsTrue(BuildController.TryKindOf(BuildTool.MissileLauncher, out kind));
            Assert.AreEqual(BuildingKind.MissileLauncher, kind);
            Assert.IsTrue(BuildController.TryKindOf(BuildTool.Laser, out kind));
            Assert.AreEqual(BuildingKind.Laser, kind);
            Assert.IsTrue(BuildController.TryKindOf(BuildTool.ShieldGenerator, out kind));
            Assert.AreEqual(BuildingKind.ShieldGenerator, kind);
            Assert.IsFalse(BuildController.TryKindOf(BuildTool.Wire, out _));
            Assert.IsFalse(BuildController.TryKindOf(BuildTool.None, out _));
        }
    }
}
