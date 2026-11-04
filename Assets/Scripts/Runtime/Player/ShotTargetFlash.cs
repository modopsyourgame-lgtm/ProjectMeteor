using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>Hold a short flash on a surviving target, then restore its previous appearance.</summary>
    public sealed class ShotTargetFlash : MonoBehaviour
    {
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int Emission = Shader.PropertyToID("_EmissionColor");
        MeshRenderer[] renderers;
        MaterialPropertyBlock[] original;
        MaterialPropertyBlock bright;
        double until;
        bool flashing;

        public static void Show(GameObject target, ShotFeedbackConfig config)
        {
            if (!(config.flashSeconds > 0f)) return;
            if (!target.TryGetComponent(out ShotTargetFlash flash)) flash = target.AddComponent<ShotTargetFlash>();
            flash.Begin(config);
        }

        void Begin(ShotFeedbackConfig config)
        {
            until = Time.unscaledTimeAsDouble + config.flashSeconds;
            if (flashing) return;
            if (renderers == null)
            {
                renderers = GetComponentsInChildren<MeshRenderer>(false);
                original = new MaterialPropertyBlock[renderers.Length];
                for (int i = 0; i < original.Length; i++) original[i] = new MaterialPropertyBlock();
                bright = new MaterialPropertyBlock();
            }
            for (int i = 0; i < renderers.Length; i++)
            {
                MeshRenderer rend = renderers[i];
                if (rend == null) continue;
                rend.GetPropertyBlock(original[i]);
                rend.GetPropertyBlock(bright);
                bright.SetColor(BaseColor, config.flashColor);
                bright.SetColor(Emission, config.flashColor);
                rend.SetPropertyBlock(bright);
            }
            flashing = true;
            enabled = true;
        }

        void Update()
        {
            if (Time.unscaledTimeAsDouble >= until) enabled = false;
        }

        void OnDisable()
        {
            if (!flashing) return;
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null)
                    renderers[i].SetPropertyBlock(original[i].isEmpty ? null : original[i]);
            flashing = false;
        }
    }
}
