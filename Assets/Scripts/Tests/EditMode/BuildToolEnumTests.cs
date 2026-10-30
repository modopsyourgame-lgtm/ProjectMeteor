using NUnit.Framework;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 건설 열거 번호 (2차 8단계, 9단계 갱신): 새 값은 기존 번호 뒤에 붙고 건설 메뉴 번호 키 매핑이 그대로다.
    /// 3차 2단계에서 로켓 발사대가 우주선 건조소로 바뀌었지만 클래스 · 건설 종류 · 건설 도구의 식별자는 그대로여서 BuildingKind.LaunchPad = 7 / BuildTool.LaunchPad = 9 (키 9)도 그대로다.
    /// (예전 RocketConfigAndTextTests 에서 로켓 시험이 없어지면서 남은 시험을 옮겼다.)
    /// </summary>
    public class BuildToolEnumTests
    {
        [Test]
        public void TheNewEnumValues_AreAppendedAfterTheOldOnes_AndTheLaunchPadToolIsKeyNine()
        {
            Assert.AreEqual(7, (int)BuildingKind.LaunchPad, "8단계: BuildingKind 7 = 발사대 (송전탑 6 뒤. 3차 2단계부터 우주선 건조소)");
            Assert.AreEqual(9, (int)BuildTool.LaunchPad, "8단계: BuildTool 9 = 발사대 (키 9. 3차 2단계부터 우주선 건조소)");
            Assert.AreEqual(6, (int)BuildingKind.Pylon, "기존 번호는 그대로");
            Assert.AreEqual(8, (int)BuildTool.Pylon);
            Assert.IsTrue(BuildController.TryKindOf(BuildTool.LaunchPad, out BuildingKind kind));
            Assert.AreEqual(BuildingKind.LaunchPad, kind);
            Assert.IsFalse(BuildController.TryKindOf(BuildTool.Wire, out _));
            // 3차 3단계: 기존 번호를 유지하고 Mk1/2/3을 끝에 추가한다.
            Assert.AreEqual(18, System.Enum.GetValues(typeof(BuildTool)).Length, "도구 17개 + 없음 = 휠 순환 18칸");
            Assert.AreEqual(17, System.Enum.GetValues(typeof(BuildingKind)).Length);
            Assert.AreEqual(13, (int)BuildingKind.NukeSilo);
            Assert.AreEqual(14, (int)BuildingKind.ExtractorTier2);
            Assert.AreEqual(15, (int)BuildingKind.ExtractorTier3);
            Assert.AreEqual(16, (int)BuildingKind.Headquarters, "본부는 기존 종류 뒤에 추가되고 건설 도구는 늘리지 않는다");
            foreach (BuildTool tool in System.Enum.GetValues(typeof(BuildTool)))
                if (BuildController.TryKindOf(tool, out BuildingKind toolKind)) Assert.AreNotEqual(BuildingKind.Headquarters, toolKind);
            Assert.AreEqual(16, (int)BuildTool.ExtractorTier2);
            Assert.AreEqual(17, (int)BuildTool.ExtractorTier3);
            Assert.AreEqual(16, GameInput.NumberFromKeys(k => k == UnityEngine.InputSystem.Key.Semicolon));
            Assert.AreEqual(17, GameInput.NumberFromKeys(k => k == UnityEngine.InputSystem.Key.Quote));
            Assert.AreEqual(15, GameInput.NumberFromKeys(k => k == UnityEngine.InputSystem.Key.N || k == UnityEngine.InputSystem.Key.Semicolon));
            Assert.AreEqual(12, (int)BuildTool.WirePoleMk1);
            Assert.AreEqual(13, (int)BuildTool.WirePoleMk2);
            Assert.AreEqual(14, (int)BuildTool.WirePoleMk3);
            Assert.AreEqual(BuildingRules.NotAllowedMessage, BuildController.Describe(PlaceResult.NotAllowedOnBody), "규칙으로 막히면 사유 문구 (9단계부터 모든 천체에 모든 건물을 허용해 지금 규칙으로는 막히는 경우가 없다. 8단계 문구는 '소행성에는 발사대만 지을 수 있습니다')");
            Assert.AreEqual(string.Empty, BuildController.Describe(PlaceResult.Ok));
            Assert.AreEqual(string.Empty, BuildingRules.DenyReason(BuildingKind.Turret, null), "천체가 없으면(행성 아닌 일반 천체와 같다) 허용");
            Assert.IsTrue(BuildingRules.AllowedOn(BuildingKind.Turret, null));
            Assert.IsTrue(BuildingRules.AllowedOn(BuildingKind.LaunchPad, null));
            Metric.Log($"열거 번호: BuildingKind.LaunchPad = {(int)BuildingKind.LaunchPad}, BuildTool.LaunchPad = {(int)BuildTool.LaunchPad} (키 9), 건설 도구 {System.Enum.GetValues(typeof(BuildTool)).Length - 1}개 + 없음");
        }
    }
}
