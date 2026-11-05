using System;
using UnityEngine;

namespace ProjectMeteor
{
    [Serializable]
    public class AccessibilityConfig
    {
        [Range(0, 1)] public float defaultFlashStrength = 1;
        [Range(0, 1)] public float defaultShakeStrength = 1;
        [Tooltip("9차 4단계: 효과음 음량의 기본값 (0~1). 전투 소리 · 권총 명중음 · 핵 사이렌과 폭발음에 곱해진다. 사용자가 설정에서 바꾼 값이 저장돼 있으면 그 값이 쓰인다")]
        [Range(0, 1)] public float defaultEffectsVolume = 1;
    }
    /// <summary>기본값은 GameConfig, 사용자가 고른 값은 PlayerPrefs. 빌드/마이그레이션은 저장값을 덮어쓰지 않는다.</summary>
    public sealed class EffectPreferences
    {
        public const string DefaultPrefix = "ProjectMeteor.Visual";
        public string FlashKey { get; }
        public string ShakeKey { get; }
        /// <summary>9차 3단계: 지도 끌기 회전 방향 반전의 저장 키 (0 = 기본 '잡고 끄는' 방향, 1 = 예전 방향)</summary>
        public string MapRotationKey { get; }
        /// <summary>9차 4단계: 효과음 음량의 저장 키</summary>
        public string EffectsKey { get; }
        public float Flash { get; private set; }
        public float Shake { get; private set; }
        /// <summary>9차 4단계: 효과음 음량 (0~1). 0 이면 새 전투 소리를 만들지 않는다</summary>
        public float Effects { get; private set; }
        /// <summary>지도 끌기 회전을 예전 방향으로 되돌렸는가 (기본 false)</summary>
        public bool MapRotationInverted { get; private set; }
        bool dirty;
        public EffectPreferences(AccessibilityConfig defaults, string prefix = DefaultPrefix)
        {
            FlashKey = prefix + ".Flash"; ShakeKey = prefix + ".Shake"; MapRotationKey = prefix + ".MapRotationInverted"; EffectsKey = prefix + ".Effects";
            Flash = Sanitize(PlayerPrefs.GetFloat(FlashKey, defaults.defaultFlashStrength));
            Shake = Sanitize(PlayerPrefs.GetFloat(ShakeKey, defaults.defaultShakeStrength));
            Effects = Sanitize(PlayerPrefs.GetFloat(EffectsKey, defaults.defaultEffectsVolume));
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
        /// <summary>9차 4단계: 효과음 음량. 숫자가 아니거나 무한이면 1, 그 밖은 0~1 로 자른다 (섬광 · 진동과 같은 규칙). 바뀌었을 때만 저장 대상이 된다.</summary>
        public void SetEffects(float volume)
        {
            volume = Sanitize(volume);
            if (Effects == volume) return;
            Effects = volume; dirty = true;
        }
        public void Save()
        {
            if (!dirty) return;
            PlayerPrefs.SetFloat(FlashKey, Flash); PlayerPrefs.SetFloat(ShakeKey, Shake); PlayerPrefs.SetFloat(EffectsKey, Effects);
            PlayerPrefs.SetInt(MapRotationKey, MapRotationInverted ? 1 : 0); PlayerPrefs.Save(); dirty = false;
        }
    }
}
