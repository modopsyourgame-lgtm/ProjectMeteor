using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectMeteor
{
    /// <summary>구/메시 모델 없이 billboard 파티클과 선만으로 만든 불덩이·기둥·갓·충격파.</summary>
    public sealed class NukeCloud : MonoBehaviour
    {
        NukeFxConfig c;
        ParticleSystem smoke, fire;
        ParticleSystem.Particle[] smokeItems, fireItems;
        LineRenderer shock;
        Vector3[] ring;
        public float Age { get; private set; }
        public float Height { get; private set; }
        public float Radius { get; private set; }
        public float Opacity { get; private set; }
        public bool Finished => Age >= c.cloudSeconds;
        public int ParticleCount => smokeItems.Length + fireItems.Length;

        public void Init(NukeFxConfig config, Material material, Material lineMaterial)
        {
            c = config;
            smokeItems = new ParticleSystem.Particle[Mathf.Max(1, c.capParticles) + Mathf.Max(1, c.stemParticles)];
            fireItems = new ParticleSystem.Particle[Mathf.Max(1, c.fireParticles)];
            smoke = MakeParticles("StemAndCap", smokeItems.Length, material, 1);
            fire = MakeParticles("Fireball", fireItems.Length, material, Mathf.Max(1, c.fireColor.maxColorComponent));
            var go = new GameObject("Shockwave"); go.transform.SetParent(transform, false);
            shock = go.AddComponent<LineRenderer>();
            shock.useWorldSpace = false; shock.loop = true; shock.sharedMaterial = lineMaterial;
            shock.shadowCastingMode = ShadowCastingMode.Off; shock.receiveShadows = false;
            ring = new Vector3[Mathf.Max(12, c.shockSegments)]; shock.positionCount = ring.Length;
            SetAge(0);
        }

        ParticleSystem MakeParticles(string label, int count, Material material, float glow)
        {
            var go = new GameObject(label); go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.loop = false; main.playOnAwake = false; main.maxParticles = count;
            main.simulationSpace = ParticleSystemSimulationSpace.Local; main.startSpeed = 0;
            var emission = ps.emission; emission.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            var renderer = ps.GetComponent<ParticleSystemRenderer>(); renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            var block = new MaterialPropertyBlock(); block.SetFloat("_Glow", glow); renderer.SetPropertyBlock(block);
            return ps;
        }

        public void SetAge(float seconds)
        {
            Age = Mathf.Max(0, seconds);
            float grow = Mathf.Clamp01(Age / Mathf.Max(.01f, c.riseSeconds));
            grow = 1 - Mathf.Pow(1 - grow, 2);
            Height = c.cloudHeight * grow; Radius = c.capRadius * Mathf.Sqrt(grow);
            Opacity = 1 - Mathf.InverseLerp(c.fadeStartSeconds, Mathf.Max(c.fadeStartSeconds + .01f, c.cloudSeconds), Age);
            float smokeFade = Mathf.Clamp01(Age / Mathf.Max(.01f, c.fireSeconds));
            Color smokeColor = c.smokeColor; smokeColor.a *= Opacity * smokeFade;
            int caps = Mathf.Max(1, c.capParticles), stems = smokeItems.Length - caps;
            for (int i = 0; i < smokeItems.Length; i++)
            {
                float angle = i * 2.39996323f; // golden-angle: 순서/프레임에 독립적인 고른 분포
                Vector3 p; float size;
                if (i < caps)
                {
                    float r = Mathf.Sqrt((i + .5f) / caps);
                    p = new Vector3(Mathf.Cos(angle) * Radius * r, Height + Mathf.Sqrt(1 - r * r) * Radius * .35f, Mathf.Sin(angle) * Radius * r);
                    size = c.puffSize * (.55f + .45f * grow);
                }
                else
                {
                    float t = (i - caps + .5f) / Mathf.Max(1, stems);
                    float r = c.stemRadius * (.45f + .55f * t) * grow;
                    p = new Vector3(Mathf.Cos(angle) * r, Height * t, Mathf.Sin(angle) * r);
                    size = c.puffSize * (.45f + .35f * t) * (.3f + .7f * grow);
                }
                SetParticle(ref smokeItems[i], p, size, smokeColor);
            }
            float fireFade = 1 - Mathf.Clamp01(Age / Mathf.Max(.01f, c.fireSeconds));
            Color fireColor = c.fireColor / Mathf.Max(1, c.fireColor.maxColorComponent); fireColor.a = fireFade;
            for (int i = 0; i < fireItems.Length; i++)
            {
                float y = 1 - 2f * (i + .5f) / fireItems.Length, a = i * 2.39996323f;
                float r = Mathf.Sqrt(1 - y * y);
                Vector3 p = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r) * c.fireSize * .25f * (1 - fireFade);
                p.y += Height * .25f;
                SetParticle(ref fireItems[i], p, c.fireSize * (.6f + .4f * (1 - fireFade)), fireColor);
            }
            smoke.SetParticles(smokeItems, Finished ? 0 : smokeItems.Length);
            fire.SetParticles(fireItems, fireFade <= 0 ? 0 : fireItems.Length);
            float shock01 = Mathf.Clamp01(Age / Mathf.Max(.01f, c.shockSeconds));
            shock.enabled = shock01 < 1 && Age > 0;
            if (shock.enabled)
            {
                Color color = c.shockColor; color.a *= 1 - shock01;
                shock.startColor = shock.endColor = color; shock.widthMultiplier = c.shockWidth * (1 - shock01);
                for (int i = 0; i < ring.Length; i++)
                {
                    float angle = i * 2 * Mathf.PI / ring.Length;
                    ring[i] = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * c.shockRadius * shock01;
                }
                shock.SetPositions(ring);
            }
        }

        static void SetParticle(ref ParticleSystem.Particle p, Vector3 position, float size, Color color)
        {
            p.position = position; p.startSize = size; p.startColor = color;
            p.startLifetime = p.remainingLifetime = 1; p.velocity = Vector3.zero;
        }
    }
}
