using NUnit.Framework;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 상태에 따라 소비 전력이 바뀌는 시설(2차 4단계 레이저: 빔을 유지하는 동안만 소비)과 전력망 합산 (순수 PowerGraph).
    /// PowerNetwork.Refresh 는 매번 노드의 지금 소비량으로 그래프를 새로 채워 푼다(Clear -> SetNode -> Solve)는 것이 전제다.
    /// </summary>
    public class PowerGridStateTests
    {
        const int Producer = 1, Turret = 2, Laser = 3;

        /// <summary>PowerNetwork.Refresh 와 같은 방식: 그래프를 비우고 노드 값을 다시 채워 푼 뒤 노드가 속한 전력망을 돌려준다.</summary>
        static PowerGrid Solve(PowerGraph g, float producerOutput, float turretUse, float laserUse, bool wired = true)
        {
            g.Clear();
            g.SetNode(Producer, producerOutput, 0f);
            g.SetNode(Turret, 0f, turretUse);
            g.SetNode(Laser, 0f, laserUse);
            g.Connect(Producer, Turret);
            if (wired) g.Connect(Turret, Laser);
            foreach (PowerGrid grid in g.Solve())
            {
                if (grid.NodeIds.Contains(Laser)) return grid;
            }
            return null;
        }

        [Test]
        public void TheGridConsumption_FollowsTheLasersStateBetweenSolves()
        {
            var g = new PowerGraph();
            PowerGrid idle = Solve(g, 10f, 12f, 0f);
            Assert.AreEqual(12f, idle.Consumption, 1e-6f, "빔이 꺼진 레이저는 소비 0");
            Assert.AreEqual(10f / 12f, idle.Satisfaction, 1e-6f);

            PowerGrid beam = Solve(g, 10f, 12f, 18f);
            Assert.AreEqual(30f, beam.Consumption, 1e-6f, "빔을 유지하는 동안 포탑 12 + 레이저 18");
            Assert.AreEqual(10f / 30f, beam.Satisfaction, 1e-6f);
            Assert.IsTrue(beam.InShortage);

            PowerGrid idleAgain = Solve(g, 10f, 12f, 0f);
            Assert.AreEqual(12f, idleAgain.Consumption, 1e-6f);
            Assert.AreEqual(10f / 12f, idleAgain.Satisfaction, 1e-6f, "빔이 꺼지면 충족률이 돌아온다");
            Metric.Log($"전력망 합산(상태 따라 바뀌는 소비): 생산 10 + 포탑 12 + 레이저 -> 빔 꺼짐 소비 {idle.Consumption} 충족 {idle.Satisfaction:P1} / 빔 유지(18) 소비 {beam.Consumption} 충족 {beam.Satisfaction:P1} / 빔 꺼짐 소비 {idleAgain.Consumption} 충족 {idleAgain.Satisfaction:P1}");
        }

        [Test]
        public void ALaserAloneOnItsOwnGrid_ShowsWhyEngagementCannotBeDerivedFromTheEfficiency()
        {
            // 전력이 전혀 없는 레이저: 소비 0(대기) -> 충족률 1 (소비가 없으면 1). 소비 18(교전) -> 충족률 0.
            // 만약 '충족률 > 0 이면 빔을 켠다(= 소비를 낸다)'로 만들었다면 매 프레임 (켬 -> 충족률 0 -> 끔 -> 충족률 1 -> 켬 ...) 로 깜박인다.
            // 그래서 Laser 는 교전 여부(표적이 사거리 안에 있는가)로 소비를 정하고, 효율은 빔이 실제로 나가는지만 정한다.
            var g = new PowerGraph();
            g.SetNode(Laser, 0f, 0f);
            PowerGrid standby = g.Solve()[0];
            Assert.AreEqual(1f, standby.Satisfaction, "소비 0 인 전력망의 충족률은 1");

            g.Clear();
            g.SetNode(Laser, 0f, 18f);
            PowerGrid engaged = g.Solve()[0];
            Assert.AreEqual(0f, engaged.Satisfaction, "생산이 없는데 소비를 내면 충족률 0");
            Metric.Log($"레이저 단독(생산 0): 대기(소비 0) 충족률 {standby.Satisfaction} / 교전(소비 18) 충족률 {engaged.Satisfaction} -> 효율로 교전 여부를 정하면 깜박이므로 교전 여부는 표적 유무로 정한다");
        }
    }
}
