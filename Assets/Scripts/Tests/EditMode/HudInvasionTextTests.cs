using NUnit.Framework;

namespace ProjectMeteor.Tests
{
    public sealed class HudInvasionTextTests
    {
        [Test]
        public void AlertReplacesOnlyTheFirstRowAndKeepsTheActualMultiplierAndImpactRow()
        {
            Assert.AreEqual("<size=18>침공 착륙 <b>25</b>초 (+2)  <color=#ff0000><b>x64 (실제 x31.9)</b></color></size>\n운석 착탄까지 약 <b>100</b>초",
                HudText.WavePanel(7, 64, 319, "ff0000", false, EtaKind.Estimate, 100, false, 25, 3));
            Assert.AreEqual("<size=18>침공 착륙 <b>0</b>초</size>\n운석 착탄까지 <b>0.5</b>초",
                HudText.WavePanel(7, 1, 0, "", false, EtaKind.Exact, 5, true, 0, 1));
        }

        [Test]
        public void NoDetectedShipAndGameOverPreserveTheExistingIndependentGoldenText()
        {
            Assert.AreEqual("운석 이벤트 7\n운석 착탄까지 -", HudText.WavePanel(7, 1, 0, "", false, EtaKind.None, 0, false, 25, 0));
            Assert.AreEqual("운석 이벤트 7\n종료", HudText.WavePanel(7, 1, 0, "", true, EtaKind.Exact, 5, true, 25, 3));
        }
    }
}
