using NUnit.Framework;

namespace ProjectMeteor.Tests
{
    public class Phase5EconomyWavePlayTests
    {
        TestWorld world;
        [TearDown] public void Cleanup() => world?.Dispose();
        [Test]
        public void DefaultMeteorEventsUseSixHundredToTwelveHundredSecondRanges_OneToThreeMeteors_AndTheMeasuredStarter()
        {
            world = TestWorld.Create(c => { c.wave.randomSeed=20261102; c.wave.spawnSpreadSeconds = 0; }, withWaves: true);
            Assert.AreEqual(new ResourceCost(250, 434), world.Gm.Wallet.Balance);
            Assert.AreEqual(600,world.Config.wave.firstEventDelayMin); Assert.AreEqual(1200,world.Config.wave.firstEventDelayMax);
            Assert.AreEqual(600,world.Config.wave.eventIntervalMin); Assert.AreEqual(1200,world.Config.wave.eventIntervalMax);
            Assert.AreEqual(1,world.Config.wave.eventMeteorMin); Assert.AreEqual(3,world.Config.wave.eventMeteorMax);
            Assert.AreEqual(0,world.Config.wave.eventMeteorGrowth); Assert.AreEqual(3,world.Config.wave.eventMeteorCap);
            double first=Deadline(); Assert.That(first,Is.InRange(600.0,1200.0));
            Step((float)(first-.01));
            Assert.AreEqual(0,world.Gm.Waves.WaveNumber); Assert.AreEqual(0,world.Gm.Stats.MeteorsSpawned);
            Step(.02f);
            Assert.AreEqual(1, world.Gm.Waves.WaveNumber);
            int firstCount = world.Gm.Stats.MeteorsSpawned;
            Assert.That(firstCount,Is.InRange(1,3));
            double second=Deadline(); Assert.That(second-first,Is.InRange(600.0,1200.0));
            Step((float)(second-world.Gm.PlayTime-.01));
            Assert.AreEqual(1, world.Gm.Waves.WaveNumber);
            Assert.AreEqual(firstCount, world.Gm.Stats.MeteorsSpawned);
            Step(.02f);
            Assert.AreEqual(2, world.Gm.Waves.WaveNumber);
            Assert.That(world.Gm.Stats.MeteorsSpawned-firstCount,Is.InRange(1,3));
            Metric.Log("6차 기본 운석 이벤트: 첫 기한"+first.ToString("F6")+"초/다음 간격"+(second-first).ToString("F6")
                +"초, 개수"+firstCount+"/"+(world.Gm.Stats.MeteorsSpawned-firstCount)+", 시작 나무250/광석434");
        }
        double Deadline()
        {
            var field=typeof(WaveManager).GetField("nextDeadline",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(field,"inspect the sampled deadline, then test the actual timer on both sides of it");
            return (double)field.GetValue(world.Gm.Waves);
        }
        void Step(float seconds)
        {
            world.Gm.AdvancePlayTime(seconds);
            world.Gm.Waves.Tick(seconds);
        }
    }
}
