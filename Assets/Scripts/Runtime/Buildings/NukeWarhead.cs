using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>지점 유도 미사일에 붙이는 탄두 정책. 이동·수명·목록은 Missile이 담당한다.</summary>
    public sealed class NukeWarhead
    {
        readonly NukeSilo silo;
        readonly CelestialBody body;
        readonly NukeConfig config;
        readonly Vector3 localExit;
        readonly CelestialBody destination;
        readonly Vector3 localDirection;
        bool clear, exploded;
        public bool IsClear => clear;
        public bool HasExploded => exploded;
        public Vector3 ExplosionPoint { get; private set; }
        public int Vaporized { get; private set; }
        public int Damaged { get; private set; }
        public static bool Vaporizes(MeteorSize size) => size == MeteorSize.Small || size == MeteorSize.Medium;

        public NukeWarhead(NukeSilo owner, CelestialBody targetBody, Vector3 targetLocalDirection)
        {
            silo = owner; body = owner.Body; config = owner.Settings;
            Vector3 exit = owner.transform.position + owner.transform.up * config.safeExitHeight;
            localExit = body != null ? body.transform.InverseTransformPoint(exit) : exit;
            destination = targetBody;
            localDirection = targetLocalDirection;
        }

        public Vector3 Guidance(Missile missile)
        {
            return body != null ? body.transform.TransformPoint(localExit) : localExit;
        }

        public bool Arrived(Missile missile)
        {
            clear = true;
            missile.transform.SetParent(null, true);
            if (silo != null) silo.OnSafeExit();
            if (destination == null) return true;
            missile.BeginCoordinateApproach(destination, localDirection, config.cruiseHeight, Impact);
            return false;
        }

        void Impact(Missile missile)
        {
            if (exploded) return;
            exploded = true;
            ExplosionPoint = missile.transform.position;
            (Vaporized, Damaged) = NuclearImpact.Detonate(GameManager.Instance, destination, localDirection, config);
        }

        public static void ApplyMeteorBlast(Vector3 center, NukeConfig config, out int vaporized, out int damaged)
        {
            vaporized = damaged = 0;
            GameManager gm = GameManager.Instance;
            if (gm != null && gm.State != GameState.Playing) return;
            // 격추가 Active에서 즉시 제거하므로 뒤부터 돈다. 탐지는 표적 선정에만 적용하고 폭발은 반경 내 모든 운석에 적용한다.
            for (int i = Meteor.Active.Count - 1; i >= 0; i--)
            {
                Meteor meteor = Meteor.Active[i];
                if (meteor == null || !meteor.IsAlive || !NukeTargeting.Inside(meteor.TargetPosition, center, config.blastRadius)) continue;
                if (Vaporizes(meteor.Size)) { meteor.Vaporize(); vaporized++; }
                else
                {
                    meteor.TakeDamage(Mathf.Min(config.largeDamage, Mathf.Max(0, meteor.Health - config.survivorHealthFloor)));
                    damaged++;
                }
            }
        }
    }
}
