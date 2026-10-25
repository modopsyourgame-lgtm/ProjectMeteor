using System;

namespace ProjectMeteor
{
    /// <summary>운석 하나가 돔에 닿았을 때의 결과.</summary>
    public struct ShieldHit
    {
        /// <summary>운석이 여기서 사라졌는가 (운석 체력 &lt;= 보호막 체력). false 면 관통: 운석은 <see cref="MeteorHealthAfter"/> 로 계속 낙하한다.</summary>
        public bool MeteorDestroyed;
        /// <summary>충돌 뒤 운석 체력. 사라졌으면 0, 관통이면 (운석 체력 - 보호막 체력)</summary>
        public double MeteorHealthAfter;
        /// <summary>이번 충돌로 보호막 체력이 0 이 되어 꺼졌는가</summary>
        public bool ShieldDepleted;
        /// <summary>충돌 전 보호막 체력</summary>
        public double ShieldHealthBefore;
    }

    /// <summary>
    /// 보호막 하나의 상태 (순수 클래스, 2차 4단계): 체력 · 마지막 충돌 뒤 경과 시간 · 오프라인 재가동 카운트다운. Unity 객체를 모른다.
    /// 규칙:
    ///  - <see cref="Hit"/>: 운석 체력 meteorHealth 만큼 보호막 체력이 줄고 운석은 사라진다. meteorHealth &gt; 보호막 체력이면 보호막은 0 이 되고
    ///    운석은 (meteorHealth - 보호막 체력) 로 계속 낙하(관통). 보호막 체력이 0 이 되면 오프라인(재가동 카운트다운 시작).
    ///  - <see cref="Tick"/>: 마지막 충돌 뒤 regenDelay 초 동안 충돌이 없으면 그 이후 시간부터 초당 regenPerSecond x 효율 만큼 회복(최대 체력 상한).
    ///    지연 시간(경과 시간)은 효율과 무관한 실시간이고, 회복량과 재가동 카운트다운만 효율을 곱한다. 오프라인이면 회복 없이 카운트다운만 진행하고,
    ///    0 에 닿으면 체력을 최대로 복구하고 다시 켠다.
    /// </summary>
    public sealed class ShieldModel
    {
        public readonly double MaxHealth;
        public readonly double RegenDelay;
        public readonly double RegenPerSecond;
        public readonly double RestartSeconds;

        public double Health { get; private set; }

        /// <summary>HP 0 으로 꺼져 재가동을 기다리는 중인가</summary>
        public bool Offline { get; private set; }

        /// <summary>오프라인일 때 재가동까지 남은 시간 (효율 100% 기준 초). 온라인이면 0</summary>
        public double RestartRemaining { get; private set; }

        /// <summary>마지막 충돌 뒤 흐른 시간 (초). 생성 직후에는 regenDelay (바로 회복할 수 있는 상태, 어차피 체력이 가득 차 있다)</summary>
        public double SecondsSinceLastHit { get; private set; }

        /// <summary>지금까지 막은(소멸시킨) 운석 수와 관통당한 횟수 (통계용)</summary>
        public int Absorbed { get; private set; }
        public int Pierced { get; private set; }

        public ShieldModel(double maxHealth, double regenDelay, double regenPerSecond, double restartSeconds)
        {
            MaxHealth = Math.Max(0.0, maxHealth);
            RegenDelay = Math.Max(0.0, regenDelay);
            RegenPerSecond = Math.Max(0.0, regenPerSecond);
            RestartSeconds = Math.Max(0.0, restartSeconds);
            Health = MaxHealth;
            SecondsSinceLastHit = RegenDelay;
        }

        /// <summary>체력이 최대인가</summary>
        public bool IsFull => Health >= MaxHealth;

        /// <summary>회복이 진행 중인가: 온라인이고 체력이 모자라며 마지막 충돌 뒤 지연 시간이 지났다 (전력 효율은 따로 본다)</summary>
        public bool RegenWindowOpen => !Offline && Health < MaxHealth && SecondsSinceLastHit >= RegenDelay;

        /// <summary>운석이 돔에 닿았다. 오프라인 보호막은 아무것도 막지 않으므로 호출하는 쪽이 켜져 있을 때만 부른다.</summary>
        public ShieldHit Hit(double meteorHealth)
        {
            var result = new ShieldHit { ShieldHealthBefore = Health };
            SecondsSinceLastHit = 0.0;
            if (meteorHealth > Health)
            {
                result.MeteorDestroyed = false;
                result.MeteorHealthAfter = meteorHealth - Health;
                result.ShieldDepleted = true;
                Health = 0.0;
                Pierced++;
            }
            else
            {
                result.MeteorDestroyed = true;
                result.MeteorHealthAfter = 0.0;
                Health -= meteorHealth;
                result.ShieldDepleted = Health <= 0.0;
                if (result.ShieldDepleted) Health = 0.0;
                Absorbed++;
            }
            if (result.ShieldDepleted) GoOffline();
            return result;
        }

        void GoOffline()
        {
            Offline = true;
            RestartRemaining = RestartSeconds;
        }

        /// <summary>dt 초 진행. efficiency = 전력망 충족률 0~1 (0 이면 회복도 카운트다운도 멈춘다).</summary>
        public void Tick(double dt, double efficiency)
        {
            if (!(dt > 0.0)) return;
            efficiency = Math.Min(1.0, Math.Max(0.0, efficiency));

            if (Offline)
            {
                RestartRemaining -= dt * efficiency;
                if (RestartRemaining <= 0.0)
                {
                    Offline = false;
                    RestartRemaining = 0.0;
                    Health = MaxHealth;
                    SecondsSinceLastHit = RegenDelay;
                }
                return;
            }

            double before = SecondsSinceLastHit;
            SecondsSinceLastHit += dt;
            if (efficiency <= 0.0 || Health >= MaxHealth) return;

            // 지연 시간(마지막 충돌 뒤 regenDelay 초)을 넘어선 구간만 회복한다. 한 틱이 지연 시간의 경계를 걸치면 경계 이후의 몫만 센다.
            double regenSeconds = SecondsSinceLastHit - Math.Max(before, RegenDelay);
            if (regenSeconds > 0.0) Health = Math.Min(MaxHealth, Health + RegenPerSecond * efficiency * regenSeconds);
        }

        /// <summary>디버그/테스트용: 체력을 직접 지정한다 (0 이하면 오프라인으로 만들고, 0 보다 크면 온라인으로 되돌린다).</summary>
        public void SetHealth(double health)
        {
            Health = Math.Min(MaxHealth, Math.Max(0.0, health));
            if (Health <= 0.0)
            {
                if (!Offline) GoOffline();
            }
            else
            {
                Offline = false;
                RestartRemaining = 0.0;
            }
        }
    }
}
