using System;
using UnityEngine;

namespace ProjectMeteor
{
    [Serializable]
    public class AccessibilityConfig
    {
        [Range(0, 1)] public float defaultFlashStrength = 1;
        [Range(0, 1)] public float defaultShakeStrength = 1;
    }
    /// <summary>기본값은 GameConfig, 사용자가 고른 값은 PlayerPrefs. 빌드/마이그레이션은 저장값을 덮어쓰지 않는다.</summary>
    public sealed class EffectPreferences
    {
        public const string DefaultPrefix = "ProjectMeteor.Visual";
        public string FlashKey { get; }
        public string ShakeKey { get; }
        public float Flash { get; private set; }
        public float Shake { get; private set; }
        bool dirty;
        public EffectPreferences(AccessibilityConfig defaults, string prefix = DefaultPrefix)
        {
            FlashKey = prefix + ".Flash"; ShakeKey = prefix + ".Shake";
            Flash = Sanitize(PlayerPrefs.GetFloat(FlashKey, defaults.defaultFlashStrength));
            Shake = Sanitize(PlayerPrefs.GetFloat(ShakeKey, defaults.defaultShakeStrength));
        }
        public static float Sanitize(float value) => float.IsNaN(value) || float.IsInfinity(value) ? 1 : Mathf.Clamp01(value);
        public void Set(float flash, float shake)
        {
            flash = Sanitize(flash); shake = Sanitize(shake);
            if (Flash == flash && Shake == shake) return;
            Flash = flash; Shake = shake; dirty = true;
        }
        public void Save()
        {
            if (!dirty) return;
            PlayerPrefs.SetFloat(FlashKey, Flash); PlayerPrefs.SetFloat(ShakeKey, Shake); PlayerPrefs.Save(); dirty = false;
        }
    }
}
