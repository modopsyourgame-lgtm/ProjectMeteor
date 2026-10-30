using NUnit.Framework;

namespace ProjectMeteor.Tests
{
    public class Phase5EconomyWavePlayTests
    {
        TestWorld world;
        [TearDown] public void Cleanup() => world?.Dispose();
        [Test]
        public void DefaultWavesAreThreeHundredGameSecondsApart_AndStartWalletKeepsBothResources()
        {
            world = TestWorld.Create(c => { c.wave.firstWaveDelay = 1; c.wave.spawnSpreadSeconds = 0; }, withWaves: true);
            Assert.AreEqual(new ResourceCost(150, 250), world.Gm.Wallet.Balance);
            Assert.AreEqual(300, world.Config.wave.waveInterval);
            Step(1);
            Assert.AreEqual(1, world.Gm.Waves.WaveNumber);
            int firstCount = world.Gm.Stats.MeteorsSpawned;
            Assert.AreEqual(3, firstCount);
            Step(299);
            Assert.AreEqual(1, world.Gm.Waves.WaveNumber);
            Assert.AreEqual(firstCount, world.Gm.Stats.MeteorsSpawned);
            Step(1);
            Assert.AreEqual(2, world.Gm.Waves.WaveNumber);
            Assert.AreEqual(7, world.Gm.Stats.MeteorsSpawned);
            Assert.AreEqual(301, world.Gm.PlayTime, .0001);
            Metric.Log("5차 기본 웨이브: 게임시각1초 첫 생성→300초 추가 경계에 두 번째 생성, 시작 나무150/광석250");
        }
        void Step(float seconds)
        {
            world.Gm.AdvancePlayTime(seconds);
            world.Gm.Waves.Tick(seconds);
        }
    }
}
