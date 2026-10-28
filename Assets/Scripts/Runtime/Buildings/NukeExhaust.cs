using UnityEngine;

namespace ProjectMeteor
{
    public sealed class NukeExhaust : MonoBehaviour
    {
        [SerializeField] ParticleSystem particles;
        [SerializeField] TrailRenderer trail;
        public ParticleSystem Particles => particles;
        public void Ignite(NukeConfig c)
        {
            var main = particles.main;
            main.startLifetime = c.exhaustLifetime;
            main.startSpeed = c.exhaustSpeed;
            main.startSize = c.exhaustSize;
            main.startColor = c.exhaustColor;
            var emission = particles.emission; emission.rateOverTime = c.exhaustRate;
            var shape = particles.shape; shape.angle = c.exhaustConeDegrees; shape.radius = c.exhaustRadius;
            trail.time = c.trailSeconds; trail.widthMultiplier = c.trailWidth;
            trail.Clear(); trail.emitting = true;
            particles.Play();
        }
    }
}
