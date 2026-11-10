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
        struct Pulse { public float Age, Distance, Flash; public Transform Body; public Vector3 Center; public bool SoundPlayed; }   // Center: Body 기준 좌표 (Body 가 없으면 월드)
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
            siren.volume = c.sirenVolume * CombatAudio.UserVolume;   // 9차 4단계: 사용자 효과음 음량 (설정 메뉴에서 바꾸면 울리는 중에도 바로 따라간다)
            if (warning && !WarningActive)
            {
                SirenStarts++; if (FirstSirenTime < 0) FirstSirenTime = Time.time;
                if (siren.clip != null) siren.Play();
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
                    if (gm.Catalog != null && gm.Catalog.nukeExplosion != null)
                    {
                        // 9차 4단계: 폭발음은 폭심에서 나는 3D 소리다 (거리 감쇠는 재생기의 로그 곡선이, 소리가 늦게 닿는 지연은 위의 SoundDelay 가 그대로 맡는다).
                        // 재생기가 없는 경우(에디터 도구 등)에만 예전의 2D 소리를 쓴다.
                        // 폭심은 천체 기준 좌표로 기억해 둔다: 소리가 닿기까지 최대 8초 동안 행성과 리스너가 함께 돈다.
                        CombatAudio audio = CombatAudio.Instance;
                        // 소리-1단계: 폭발음은 두 소리를 겹친다 - 본 소리(NukeExplosion)와 낮은 울림 층(NukeBlastLayer)이 같은 순간 같은 자리에서 난다.
                        // 층 소리는 본 소리의 카운터(ExplosionSounds · LastSoundAge)를 건드리지 않고 자기 카운터(재생기의 NukeBlastLayer)로만 센다.
                        float attenuation = c.explosionVolume * Mathf.Max(.05f, NukeEffectMath.Attenuation(p.Distance, c)) * CombatAudio.UserVolume;
                        if (audio != null && audio.Ready)
                        {
                            Vector3 center = p.Body != null ? p.Body.TransformPoint(p.Center) : p.Center;
                            audio.Play(CombatSound.NukeBlast, center, c.explosionVolume);
                            audio.Play(CombatSound.NukeBlastLayer, center, c.explosionVolume);
                        }
                        else
                        {
                            boom.PlayOneShot(gm.Catalog.nukeExplosion, attenuation);
                            if (gm.Catalog.nukeBlastLayer != null) boom.PlayOneShot(gm.Catalog.nukeBlastLayer, attenuation);
                        }
                    }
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
            CelestialBody body = CelestialBody.Nearest(center);
            pulses.Add(new Pulse { Distance = distance, Body = body != null ? body.transform : null, Center = body != null ? body.transform.InverseTransformPoint(center) : center, Flash = NukeEffectMath.Flash(distance, visible, c) });
            EnsureFlash();
            var go = new GameObject("Nuclear cloud (particles)");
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
