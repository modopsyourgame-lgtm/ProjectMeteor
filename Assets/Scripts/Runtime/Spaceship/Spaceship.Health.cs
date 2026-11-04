using UnityEngine;

namespace ProjectMeteor
{
    public sealed partial class Spaceship
    {
        float hitPoints;
        bool healthInitialized;

        public bool IsDestroyed { get; private set; }
        public float MaxHitPoints
        {
            get { EnsureInit(); return SurfaceNav.Finite(cfg.maxHitPoints) ? Mathf.Max(1, cfg.maxHitPoints) : 1; }
        }
        public float HitPoints
        {
            get
            {
                float max = MaxHitPoints;
                if (!healthInitialized) { hitPoints = max; healthInitialized = true; }
                hitPoints = Mathf.Min(hitPoints, max);
                return hitPoints;
            }
        }
        public bool IsDamaged => !IsDestroyed && HitPoints < MaxHitPoints;

        internal void RestoreHitPoints()
        {
            if (IsDestroyed) return;
            hitPoints = MaxHitPoints;
            healthInitialized = true;
        }

        public void ApplyImpact(float closingSpeed)
        {
            EnsureInit();
            if (IsDestroyed || gm == null || gm.State != GameState.Playing || !SurfaceNav.Finite(closingSpeed)) return;
            float aboveThreshold = Mathf.Max(0, closingSpeed - Mathf.Max(0, cfg.impactSafeSpeed));
            float damage = aboveThreshold * Mathf.Max(0, cfg.impactDamagePerSpeed);
            if (!(damage > 0)) return;
            hitPoints = Mathf.Max(0, HitPoints - damage);
            if (hitPoints > 0) return;
            IsDestroyed = true;
            if (gm.Ships != null) gm.Ships.NotifyDestroyed(this);
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
    }
}
