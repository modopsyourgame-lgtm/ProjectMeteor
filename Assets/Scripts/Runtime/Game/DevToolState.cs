namespace ProjectMeteor
{
    /// <summary>Development-only, per-world session toggles. Never serialized into a scene or config.</summary>
    public sealed class DevToolState
    {
        readonly GameManager gm;
        bool flight, infinite, automationLocked;
        public DevToolState(GameManager owner) { gm = owner; }
        public bool Available => gm != null && DevTools.IsAvailable(gm.Config) && !automationLocked;
        public bool FlightEnabled => Available && flight && gm.Player != null && !gm.Player.IsRiding
            && (gm.PlayerHealth == null || !gm.PlayerHealth.IsDead);
        public bool InfiniteResourcesEnabled => Available && infinite;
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
        public void LockForAutomation() { automationLocked = true; flight = infinite = false; }
        public void ToggleInput()
        {
            if (!Available || gm.State != GameState.Playing || !gm.PlayerControlActive) return;
            if (GameInput.FlightTogglePressed) TrySetFlight(!FlightEnabled);
            if (GameInput.InfiniteResourcesTogglePressed) TrySetInfiniteResources(!InfiniteResourcesEnabled);
        }
    }
}
