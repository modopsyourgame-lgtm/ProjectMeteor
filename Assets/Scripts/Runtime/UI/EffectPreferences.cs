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
        /// <summary>9차 3단계: 지도 끌기 회전 방향 반전의 저장 키 (0 = 기본 '잡고 끄는' 방향, 1 = 예전 방향)</summary>
        public string MapRotationKey { get; }
        public float Flash { get; private set; }
        public float Shake { get; private set; }
        /// <summary>지도 끌기 회전을 예전 방향으로 되돌렸는가 (기본 false)</summary>
        public bool MapRotationInverted { get; private set; }
        bool dirty;
        public EffectPreferences(AccessibilityConfig defaults, string prefix = DefaultPrefix)
        {
            FlashKey = prefix + ".Flash"; ShakeKey = prefix + ".Shake"; MapRotationKey = prefix + ".MapRotationInverted";
            Flash = Sanitize(PlayerPrefs.GetFloat(FlashKey, defaults.defaultFlashStrength));
            Shake = Sanitize(PlayerPrefs.GetFloat(ShakeKey, defaults.defaultShakeStrength));
            MapRotationInverted = PlayerPrefs.GetInt(MapRotationKey, 0) != 0;
        }
        public static float Sanitize(float value) => float.IsNaN(value) || float.IsInfinity(value) ? 1 : Mathf.Clamp01(value);
        public void Set(float flash, float shake)
        {
            flash = Sanitize(flash); shake = Sanitize(shake);
            if (Flash == flash && Shake == shake) return;
            Flash = flash; Shake = shake; dirty = true;
        }
        public void SetMapRotationInverted(bool inverted)
        {
            if (MapRotationInverted == inverted) return;
            MapRotationInverted = inverted; dirty = true;
        }
        public void Save()
        {
            if (!dirty) return;
            PlayerPrefs.SetFloat(FlashKey, Flash); PlayerPrefs.SetFloat(ShakeKey, Shake);
            PlayerPrefs.SetInt(MapRotationKey, MapRotationInverted ? 1 : 0); PlayerPrefs.Save(); dirty = false;
        }
    }
}
