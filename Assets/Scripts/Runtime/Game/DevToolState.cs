namespace ProjectMeteor
{
    /// <summary>Development-only, per-world session toggles. Never serialized into a scene or config.</summary>
    public sealed class DevToolState
    {
        readonly GameManager gm;
        bool flight, infinite, automationLocked, invincible;
        // 9차 2단계 샌드박스가 직접 끈 자연 생성만 기억한다. 잠글 때 이것만 되살리고, 시험이 따로 Running=false 로 둔 것은 건드리지 않는다.
        bool nativePaused, invasionPaused, meteorPaused;
        bool? gridOverride;
        public DevToolState(GameManager owner) { gm = owner; }
        public bool Available => gm != null && DevTools.IsAvailable(gm.Config) && !automationLocked;
        public bool FlightEnabled => Available && flight && gm.Player != null && !gm.Player.IsRiding
            && (gm.PlayerHealth == null || !gm.PlayerHealth.IsDead);
        public bool InfiniteResourcesEnabled => Available && infinite;
        /// <summary>샌드박스의 플레이어 무적. 잠기면(자동 측정 · 출시) 항상 false.</summary>
        public bool PlayerInvincible => Available && invincible;
        // A visual preference. Economic and movement cheats stay locked during automated captures.
        public bool PlanetGridEnabled
        {
            get
            {
                var settings = gm.Config.devTools;
                return settings != null && DevTools.PlanetGridEnabledFor(settings.enabled, gridOverride ?? settings.showPlanetGrid);
            }
        }
        public void SetPlanetGrid(bool visible)
        {
            if (!DevTools.IsAvailable(gm.Config)) return;
            gridOverride = visible;
            gm.Planet?.Surface?.RefreshGridVisuals();
        }
        public bool TrySetFlight(bool value)
        {
            if (!value) { flight = false; return true; }
            if (!Available || gm.Player == null || gm.Player.IsRiding
                || (gm.PlayerHealth != null && gm.PlayerHealth.IsDead)) return false;
            flight = true; return true;
        }
        public bool TrySetInfiniteResources(bool value)
        {
            if (!value) { infinite = false; return true; }
            if (!Available) return false;
            infinite = true; return true;
        }
        public bool TrySetPlayerInvincible(bool value)
        {
            if (!value) { invincible = false; return true; }
            if (!Available) return false;
            invincible = true; return true;
        }

        /// <summary>자연 생성이 지금 켜져 있는가(해당 디렉터가 있고 Running). 디렉터가 없는 세계(시험 등)에서는 false.</summary>
        public bool NaturalSpawnEnabled(SandboxSwitch which)
        {
            switch (which)
            {
                case SandboxSwitch.NativeSpawns: return gm.Enemies != null && gm.Enemies.Running;
                case SandboxSwitch.InvasionSpawns: return gm.Invasions != null && gm.Invasions.Running;
                default: return gm.Waves != null && gm.Waves.Running;
            }
        }

        /// <summary>
        /// 토착 생물 · 우주 침공 · 운석 이벤트의 자연 생성을 끄거나 켠다. 끄는 것은 새로 생기는 것만 멈춘다(떠 있는 우주선 · 낙하 중 운석은 그대로).
        /// 게임 오버 뒤에는 건드리지 않는다(<c>WaveManager.Running</c> 은 종료가 영구로 꺼 둔다). 대상 디렉터가 없으면 false.
        /// </summary>
        public bool TrySetNaturalSpawn(SandboxSwitch which, bool enabled)
        {
            if (!Available || gm.State != GameState.Playing) return false;
            switch (which)
            {
                case SandboxSwitch.NativeSpawns:
                    if (gm.Enemies == null) return false;
                    if (!enabled && gm.Enemies.Running) nativePaused = true;
                    if (enabled) nativePaused = false;
                    gm.Enemies.Running = enabled;
                    return true;
                case SandboxSwitch.InvasionSpawns:
                    if (gm.Invasions == null) return false;
                    if (!enabled && gm.Invasions.Running) invasionPaused = true;
                    if (enabled) invasionPaused = false;
                    gm.Invasions.Running = enabled;
                    return true;
                default:
                    if (gm.Waves == null) return false;
                    if (!enabled && gm.Waves.Running) meteorPaused = true;
                    if (enabled) meteorPaused = false;
                    gm.Waves.Running = enabled;
                    return true;
            }
        }

        /// <summary>자동 측정 · 밸런스 시험이 부른다. 개발 기능을 잠그고 샌드박스가 걸어 둔 상태(무적 · 샌드박스가 끈 자연 생성)를 원래대로 돌린다.</summary>
        public void LockForAutomation()
        {
            automationLocked = true; flight = infinite = invincible = false;
            RestoreNaturalSpawns();
        }

        void RestoreNaturalSpawns()
        {
            bool playing = gm != null && gm.State == GameState.Playing;
            if (playing && nativePaused && gm.Enemies != null) gm.Enemies.Running = true;
            if (playing && invasionPaused && gm.Invasions != null) gm.Invasions.Running = true;
            if (playing && meteorPaused && gm.Waves != null) gm.Waves.Running = true;
            nativePaused = invasionPaused = meteorPaused = false;
        }

        public void ToggleInput()
        {
            if (!Available || gm.State != GameState.Playing || !gm.PlayerControlActive) return;
            if (GameInput.FlightTogglePressed) TrySetFlight(!FlightEnabled);
            if (GameInput.InfiniteResourcesTogglePressed) TrySetInfiniteResources(!InfiniteResourcesEnabled);
        }
    }
}
