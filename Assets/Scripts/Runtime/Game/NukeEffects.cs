using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectMeteor
{
    public static class NukeEffectMath
    {
        public static float Attenuation(float distance, NukeFxConfig c) => Mathf.Clamp01(1 - Mathf.Max(0, distance) / Mathf.Max(.01f, c.effectDistance));
        public static float Flash(float distance, bool inView, NukeFxConfig c) => c.flashPeak * Attenuation(distance, c) * (inView ? 1 : c.behindFlashScale);
        public static float SoundDelay(float distance, NukeFxConfig c) => Mathf.Min(c.soundMaxDelay, Mathf.Max(0, distance) / Mathf.Max(1, c.soundSpeed));
        public static Vector3 Shake(float age, float distance, NukeFxConfig c, float strength = 1)
        {
            float attenuation = Attenuation(distance, c), duration = c.shakeSeconds * attenuation;
            if (strength <= 0 || age >= duration || duration <= 0) return Vector3.zero;
            float envelope = (1 - age / duration) * attenuation * strength;
            float t = age * c.shakeFrequency;
            return new Vector3(Mathf.Sin(t * 1.73f), Mathf.Sin(t * 2.31f), Mathf.Sin(t * .91f)) * envelope;
        }
    }

    /// <summary>공용 Fx 아래 핵 연출. 무기/피해/탐지 로직은 소유하지 않는다.</summary>
    [DefaultExecutionOrder(25)]
    public sealed class NukeEffects : MonoBehaviour
    {
        struct Pulse { public float Age, Distance, Flash; public bool SoundPlayed; }
        GameManager gm;
        NukeFxConfig c;
        AudioSource siren, boom;
        readonly List<NukeCloud> clouds = new List<NukeCloud>();
        readonly List<Pulse> pulses = new List<Pulse>();
        Canvas canvas;
        Image flash;
        public static NukeEffects Instance { get; private set; }
        public bool WarningActive { get; private set; }
        public int SirenStarts { get; private set; }
        public float FirstSirenTime { get; private set; } = -1;
        public int ExplosionSounds { get; private set; }
        public float LastSoundAge { get; private set; }
        public float FlashAlpha { get; private set; }
        public Vector3 ShakeVector { get; private set; }
        public NukeCloud LastCloud { get; private set; }
        public AudioSource Siren => siren;
        public int ActiveCloudCount => clouds.Count;
        public float FlashStrength { get; set; } = 1;
        public float ShakeStrength { get; set; } = 1;

        public void Init(GameManager manager)
        {
            gm = manager; c = gm.Config.nukeFx; Instance = this;
            siren = gameObject.AddComponent<AudioSource>(); siren.playOnAwake = false; siren.loop = true;
            siren.spatialBlend = 0; siren.clip = gm.Catalog != null ? gm.Catalog.nukeSiren : null; siren.volume = c.sirenVolume;
            boom = gameObject.AddComponent<AudioSource>(); boom.playOnAwake = false; boom.spatialBlend = 0;
        }
        void Update() => Tick(Time.deltaTime);
        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            foreach (var cloud in clouds) if (cloud != null) Destroy(cloud.gameObject);
        }
        public void Tick(float dt)
        {
            bool warning = false;
            foreach (var b in Building.All) if (b is NukeSilo s && s.State == NukeState.Warning) { warning = true; break; }
            if (warning && !WarningActive)
            {
                SirenStarts++; if (FirstSirenTime < 0) FirstSirenTime = Time.time;
                siren.volume = c.sirenVolume; if (siren.clip != null) siren.Play();
            }
            else if (!warning && WarningActive) siren.Stop();
            WarningActive = warning;
            FlashAlpha = 0; ShakeVector = Vector3.zero;
            for (int i = pulses.Count - 1; i >= 0; i--)
            {
                Pulse p = pulses[i]; p.Age += Mathf.Max(0, dt);
                FlashAlpha = Mathf.Max(FlashAlpha, p.Flash * (1 - Mathf.Clamp01(p.Age / Mathf.Max(.01f, c.flashSeconds))) * Mathf.Clamp01(FlashStrength));
                ShakeVector += NukeEffectMath.Shake(p.Age, p.Distance, c, Mathf.Clamp01(ShakeStrength));
                if (!p.SoundPlayed && p.Age >= NukeEffectMath.SoundDelay(p.Distance, c))
                {
                    p.SoundPlayed = true; ExplosionSounds++; LastSoundAge = p.Age;
                    if (gm.Catalog != null && gm.Catalog.nukeExplosion != null) boom.PlayOneShot(gm.Catalog.nukeExplosion, c.explosionVolume * Mathf.Max(.05f, NukeEffectMath.Attenuation(p.Distance, c)));
                }
                if (p.SoundPlayed && p.Age >= Mathf.Max(c.flashSeconds, c.shakeSeconds)) pulses.RemoveAt(i);
                else pulses[i] = p;
            }
            ShakeVector = Vector3.ClampMagnitude(ShakeVector, 1);
            if (flash != null) flash.color = new Color(1, 1, 1, Mathf.Clamp01(FlashAlpha));
            for (int i = clouds.Count - 1; i >= 0; i--)
            {
                var cloud = clouds[i];
                if (cloud == null) { clouds.RemoveAt(i); continue; }
                cloud.SetAge(cloud.Age + Mathf.Max(0, dt));
                if (cloud.Finished) { clouds.RemoveAt(i); Destroy(cloud.gameObject); }
            }
        }
        public void Burst(Vector3 center)
        {
            if (gm.Catalog == null) return;
            Camera cam = gm.MainCamera;
            float distance = cam != null ? Vector3.Distance(center, cam.transform.position) : c.effectDistance;
            Vector3 viewport = cam != null ? cam.WorldToViewportPoint(center) : new Vector3(-1, -1, -1);
            bool visible = viewport.z > 0 && viewport.x >= 0 && viewport.x <= 1 && viewport.y >= 0 && viewport.y <= 1;
            pulses.Add(new Pulse { Distance = distance, Flash = NukeEffectMath.Flash(distance, visible, c) });
            EnsureFlash();
            var go = new GameObject("Nuclear cloud (particles)");
            CelestialBody body = CelestialBody.Nearest(center);
            Vector3 up = body != null ? body.UpAt(center) : Vector3.up;
            go.transform.SetPositionAndRotation(center, Quaternion.FromToRotation(Vector3.up, up));
            go.transform.SetParent(body != null ? body.transform : transform, true);
            LastCloud = go.AddComponent<NukeCloud>(); LastCloud.Init(c, gm.Catalog.nukeCloudMaterial, gm.Catalog.tracerMaterial);
            clouds.Add(LastCloud);
            Tick(0);
        }
        void EnsureFlash()
        {
            if (flash != null) return;
            var go = new GameObject("Nuclear flash", typeof(RectTransform)); go.transform.SetParent(transform, false);
            canvas = go.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 100;
            flash = new GameObject("White flash", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            flash.transform.SetParent(canvas.transform, false); flash.raycastTarget = false; flash.material = UiKit.Foreground;
            var rt = (RectTransform)flash.transform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero; flash.color = Color.clear;
        }
        public void AttachToCamera(Camera camera)
        {
            EnsureFlash(); canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = .5f;
        }
        public static void ApplyCamera(Camera camera)
        {
            var fx = Instance;
            if (fx == null || camera == null || fx.ShakeVector == Vector3.zero) return;
            camera.transform.position += camera.transform.rotation * fx.ShakeVector * fx.c.shakeMeters;
            camera.transform.rotation *= Quaternion.Euler(fx.ShakeVector * fx.c.shakeDegrees);
        }
    }
}
