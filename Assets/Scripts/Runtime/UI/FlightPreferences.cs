using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 우주선 비행 옵션 (9차 6단계): 고도 자동 유지. 기본값은 <see cref="SpaceshipConfig.altitudeHoldDefaultOn"/>, 사용자가 고른 값은 PlayerPrefs 다.
    /// [C] 키(우주선을 몰 때)와 설정(F10)이 같은 값을 바꾸고, 우주선은 이 값을 스텝마다 읽는다. 빌드 · 마이그레이션은 저장값을 덮어쓰지 않는다 (<see cref="EffectPreferences"/> 와 같은 규칙).
    /// 저장은 마지막으로 읽거나 저장한 값과 달라졌을 때만 한다 (켰다 바로 끈 것은 쓰지 않는다). C 키는 바로 저장하고(<see cref="Spaceship.SetAltitudeHold"/>), 설정 창은 닫을 때 · 앱을 멈추거나 끝낼 때 저장한다.
    /// </summary>
    public sealed class FlightPreferences
    {
        /// <summary>고도 자동 유지의 저장 키 (1 = 켬, 0 = 끔)</summary>
        public string AltitudeHoldKey { get; }

        /// <summary>고도 자동 유지가 켜져 있는가 (기본: 설정의 처음 상태)</summary>
        public bool AltitudeHold { get; private set; }

        bool saved;   // 마지막으로 읽거나 저장한 값 (PlayerPrefs · 설정 기본값과 같은 쪽)

        public FlightPreferences(SpaceshipConfig defaults, string prefix = EffectPreferences.DefaultPrefix)
        {
            AltitudeHoldKey = prefix + ".AltitudeHold";
            AltitudeHold = PlayerPrefs.GetInt(AltitudeHoldKey, defaults != null && defaults.altitudeHoldDefaultOn ? 1 : 0) != 0;
            saved = AltitudeHold;
        }

        /// <summary>값을 바꾼다. 저장된 값과 달라진 상태가 저장 대상이다 (같은 값을 다시 넣거나 켰다 바로 끄면 저장할 것이 없다)</summary>
        public void SetAltitudeHold(bool on) => AltitudeHold = on;

        public void Save()
        {
            if (AltitudeHold == saved) return;
            PlayerPrefs.SetInt(AltitudeHoldKey, AltitudeHold ? 1 : 0); PlayerPrefs.Save(); saved = AltitudeHold;
        }
    }
}
