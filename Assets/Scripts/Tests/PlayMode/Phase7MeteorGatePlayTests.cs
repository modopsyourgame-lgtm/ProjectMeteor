using System.Collections.Generic;
using NUnit.Framework;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 7차 5단계 (6차 독립 검사 M8): 운석 크기는 게임 시간으로 문이 열린다 - 중형 10분(600초), 대형 25분(1500초). 그 전에는 소형만 뽑힌다.
    /// 코드 기본값(<see cref="MeteorConfig.CreateDefaults"/>)과 실제 설정 에셋(마이그레이션 결과) 양쪽의 값을 보고,
    /// 실제 선택 경로(<see cref="WaveManager.PickSize"/>)로 경계(직전 / 정각)를 확인한다. 시간 문턱 자체의 동작은 MeteorPlayTests 가 임의 값으로 이미 본다.
    /// </summary>
    public sealed class Phase7MeteorGatePlayTests
    {
        TestWorld world;

        [TearDown]
        public void Cleanup()
        {
            world?.Dispose(); world = null;
        }

        static HashSet<MeteorSize> Rolls(WaveManager waves, double seconds)
        {
            var set = new HashSet<MeteorSize>();
            for (int i = 0; i < 6000; i++) set.Add(waves.PickSize(seconds));
            return set;
        }

        [Test]
        public void TheCodeDefaultsAndTheShippedAsset_GateMediumAtTenMinutesAndLargeAtTwentyFive()
        {
            MeteorConfig[] defaults = MeteorConfig.CreateDefaults();
            world = TestWorld.Create();
            foreach (MeteorConfig[] table in new[] { defaults, world.Config.meteors })
            {
                Assert.AreEqual(0d, table[0].minimumGameSeconds, "small meteors are always possible");
                Assert.AreEqual(600d, table[1].minimumGameSeconds, "medium from 10 minutes");
                Assert.AreEqual(1500d, table[2].minimumGameSeconds, "large from 25 minutes");
            }
        }

        [Test]
        public void ActualSelection_RollsOnlySmallBeforeTenMinutes_AndAddsMediumThenLargeAtTheirGates()
        {
            world = TestWorld.Create();
            WaveManager waves = world.Gm.Waves;
            CollectionAssert.AreEquivalent(new[] { MeteorSize.Small }, Rolls(waves, 0));
            CollectionAssert.AreEquivalent(new[] { MeteorSize.Small }, Rolls(waves, 599.999));
            CollectionAssert.AreEquivalent(new[] { MeteorSize.Small, MeteorSize.Medium }, Rolls(waves, 600));
            CollectionAssert.AreEquivalent(new[] { MeteorSize.Small, MeteorSize.Medium }, Rolls(waves, 1499.999));
            CollectionAssert.AreEquivalent(new[] { MeteorSize.Small, MeteorSize.Medium, MeteorSize.Large }, Rolls(waves, 1500));
        }
    }
}
