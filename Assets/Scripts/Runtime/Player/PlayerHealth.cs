using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>아군 플레이어의 체력과 게임 시계 기준 부활. 적대 사격의 IDamageable과 분리한다.</summary>
    public sealed class PlayerHealth : MonoBehaviour, IHealthTarget, ISimStep
    {
        GameManager gm;
        PlayerController player;
        PlayerAvatar avatar;
        BuildController build;
        PlayerInteractor interactor;
        GatheringController gathering;
        float hitPoints;
        bool initialized, registered;
        double respawnAt;

        public bool IsDead { get; private set; }
        public bool IsAlive { get { EnsureHitPoints(); return initialized && !IsDead && hitPoints > 0; } }
        public float HitPoints { get { EnsureHitPoints(); return hitPoints; } }
        public float MaxHitPoints
        {
            get
            {
                EnsureInit();
                return ReadMaximum();
            }
        }
        public Vector3 HitPosition => transform.position + transform.up * (gm != null ? gm.Config.player.height * .5f : 1);
        public CelestialBody Body => player != null ? player.CurrentBody : null;
        public float RespawnRemaining => IsDead && gm != null ? (float)System.Math.Max(0, respawnAt - gm.PlayTime) : 0;

        void Awake() => EnsureInit();
        void OnEnable() { EnsureInit(); Register(); }
        void OnDisable()
        {
            if (registered && gm != null && gm.Sim != null) gm.Sim.Unregister(this);
            registered = false;
        }

        void EnsureInit()
        {
            if (initialized) return;
            gm = GameManager.Instance;
            if (gm == null) return;
            player = GetComponent<PlayerController>();
            avatar = GetComponentInChildren<PlayerAvatar>(true);
            build = GetComponent<BuildController>();
            interactor = GetComponent<PlayerInteractor>();
            gathering = GetComponent<GatheringController>();
            initialized = true;
            hitPoints = ReadMaximum();
            Register();
        }

        float ReadMaximum()
        {
            float value = gm != null ? gm.Config.health.playerHitPoints : 100;
            return value > 0 && !float.IsInfinity(value) ? value : 1;
        }

        void EnsureHitPoints()
        {
            EnsureInit();
            if (initialized) hitPoints = Mathf.Min(hitPoints, ReadMaximum());
        }

        void Register()
        {
            if (registered || !isActiveAndEnabled || gm == null || gm.Sim == null) return;
            gm.Sim.Register(this, SimPhase.World);
            registered = true;
        }

        void Update()
        {
            if (SimulationLoop.IsDriving) return;
            SimStep(Time.deltaTime);
        }

        public void TakeHit(float amount)
            => ApplyDamage(amount, false);

        internal void TakeEnvironmentalDamage(float amount)
            => ApplyDamage(amount, true);

        void ApplyDamage(float amount, bool affectsPilot)
        {
            EnsureHitPoints();
            if (!initialized || gm.State != GameState.Playing || IsDead || player == null || (player.IsRiding && !affectsPilot)
                || !(amount > 0) || float.IsInfinity(amount)) return;
            // 9차 2단계: 샌드박스의 플레이어 무적. 적 공격 · 방사능 · 우주선 파괴 때 탑승자 피해가 모두 이 한 입구를 지난다.
            // 피해 통계 · 사망 · 부활 경로를 통째로 건너뛴다 (적은 계속 무적 플레이어를 표적으로 삼는다). 본부 · 행성 체력은 막지 않는다.
            if (gm.Dev != null && gm.Dev.PlayerInvincible) return;
            float before = hitPoints;
            hitPoints -= Mathf.Min(hitPoints, amount);
            // 요청값이 아니라 실제로 줄어든 HP를 더한다. 건물과 같은 기준이다
            gm.Stats.PlayerDamageTaken += before - hitPoints;
            if (before - hitPoints > 0f) CombatAudio.PlayerHurt();   // 소리-2단계: 체력이 실제로 줄었을 때만, 맞아서 죽는 한 방도 포함한다 (소리는 규칙을 바꾸지 않는다)
            if (hitPoints > 0) return;
            if (player.IsRiding) gm.Ships.Cancel();
            IsDead = true;
            gm.Stats.PlayerDeaths++;
            gm.Wallet.TrySpendNormally(HealthMath.DeathLoss(gm.Wallet.Balance, gm.Config.health.deathResourceLossRatio));
            gm.Inventory.SelectHotbar(0);
            if (gm.InventoryUi != null) gm.InventoryUi.Close();
            gm.Dev.TrySetFlight(false);
            float delay = gm.Config.health.respawnSeconds;
            if (!(delay >= 0) || float.IsInfinity(delay)) delay = 5;
            respawnAt = gm.PlayTime + delay;
            if (build != null) build.CloseMenu();
            if (interactor != null) interactor.CancelActions();
            if (gathering != null) gathering.CancelForDeath();
            player.SetDead(true);
            if (avatar != null) avatar.SetDead(true);
        }

        public void SimStep(float h)
        {
            EnsureInit();
            Register();
            if (!initialized || !isActiveAndEnabled || gm.State != GameState.Playing || !IsDead || gm.PlayTime < respawnAt) return;
            Headquarters headquarters = gm.Headquarters;
            if (headquarters == null || !headquarters.IsAlive || headquarters.Body == null) return;
            CelestialBody body = headquarters.Body;
            player.PlaceOnSurface(body, gm.HeadquartersExitDirection());
            hitPoints = MaxHitPoints;
            IsDead = false;
            player.SetDead(false);
            if (avatar != null) avatar.SetDead(false);
            if (gathering != null) gathering.CancelForDeath();
            gm.Stats.PlayerRespawns++;
        }
    }
}
