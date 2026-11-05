using System;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>9차 6단계: 우주선 고도 자동 유지 옵션의 저장 (<see cref="FlightPreferences"/>). 기본값은 설정, 사용자가 고른 값은 PlayerPrefs 가 우선한다.</summary>
    public sealed class Phase9FlightPreferencesTests
    {
        static string NewPrefix() => "ProjectMeteor.Tests." + Guid.NewGuid().ToString("N");

        [Test]
        public void ItStartsAtTheConfiguredDefault_OffByDefault_AndTheKeyIsItsOwn()
        {
            string prefix = NewPrefix();
            var off = new FlightPreferences(new SpaceshipConfig(), prefix);
            var on = new FlightPreferences(new SpaceshipConfig { altitudeHoldDefaultOn = true }, prefix);
            try
            {
                Assert.IsFalse(new SpaceshipConfig().altitudeHoldDefaultOn, "시험의 전제: 코드 기본값은 꺼짐");
                Assert.IsFalse(off.AltitudeHold, "저장된 값이 없으면 설정의 처음 상태(꺼짐)");
                Assert.IsTrue(on.AltitudeHold, "처음 상태를 켬으로 바꾼 설정이면 켜진 채 시작");
                Assert.AreEqual(prefix + ".AltitudeHold", off.AltitudeHoldKey);
                Assert.AreNotEqual(new EffectPreferences(new AccessibilityConfig(), prefix).MapRotationKey, off.AltitudeHoldKey, "다른 설정의 키와 겹치지 않는다");
                Assert.IsFalse(new FlightPreferences(null, prefix).AltitudeHold, "설정이 없으면 꺼짐 (NRE 없음)");
            }
            finally { PlayerPrefs.DeleteKey(off.AltitudeHoldKey); }
        }

        [Test]
        public void ASavedChoice_SurvivesARestart_AndBeatsAChangedDefault_InBothDirections()
        {
            string prefix = NewPrefix();
            var first = new FlightPreferences(new SpaceshipConfig(), prefix);
            try
            {
                first.SetAltitudeHold(true); first.Save();
                Assert.IsTrue(new FlightPreferences(new SpaceshipConfig(), prefix).AltitudeHold, "저장돼 다음 실행에서도 켜져 있다");
                Assert.IsTrue(new FlightPreferences(new SpaceshipConfig { altitudeHoldDefaultOn = false }, prefix).AltitudeHold, "설정의 기본값(꺼짐)보다 사용자가 고른 값이 우선한다");
                first.SetAltitudeHold(false); first.Save();
                Assert.IsFalse(new FlightPreferences(new SpaceshipConfig { altitudeHoldDefaultOn = true }, prefix).AltitudeHold, "사용자가 끈 것도 저장돼, 기본값을 켬으로 바꿔도 꺼져 있다");
            }
            finally { PlayerPrefs.DeleteKey(first.AltitudeHoldKey); }
        }

        [Test]
        public void TurningItOnAndBackOffBeforeSaving_WritesNothing_SoTheDevelopersSavedValueIsNotTouched()
        {
            string prefix = NewPrefix();
            var p = new FlightPreferences(new SpaceshipConfig(), prefix);
            try
            {
                p.SetAltitudeHold(true); p.SetAltitudeHold(false);
                p.Save();
                Assert.IsFalse(PlayerPrefs.HasKey(p.AltitudeHoldKey), "처음(저장된) 값으로 돌아왔으면 저장할 것이 없다");
                p.SetAltitudeHold(true); p.Save();
                Assert.AreEqual(1, PlayerPrefs.GetInt(p.AltitudeHoldKey, -1));
                p.SetAltitudeHold(false); p.SetAltitudeHold(true);
                PlayerPrefs.SetInt(p.AltitudeHoldKey, 1);
                p.Save();   // 저장된 값(켬)과 같으니 쓰지 않는다
                Assert.AreEqual(1, PlayerPrefs.GetInt(p.AltitudeHoldKey, -1));
            }
            finally { PlayerPrefs.DeleteKey(p.AltitudeHoldKey); }
        }

        [Test]
        public void SaveWritesOnlyWhenTheValueChanged()
        {
            string prefix = NewPrefix();
            var p = new FlightPreferences(new SpaceshipConfig(), prefix);
            try
            {
                p.SetAltitudeHold(false); p.Save();   // 같은 값: 저장할 것이 없다
                Assert.IsFalse(PlayerPrefs.HasKey(p.AltitudeHoldKey), "바뀌지 않았으면 키를 만들지 않는다");
                p.SetAltitudeHold(true);
                Assert.IsFalse(PlayerPrefs.HasKey(p.AltitudeHoldKey), "Save 전에는 쓰지 않는다");
                p.Save();
                Assert.AreEqual(1, PlayerPrefs.GetInt(p.AltitudeHoldKey, -1));
                PlayerPrefs.SetInt(p.AltitudeHoldKey, 0);   // 밖에서 값을 바꿔도 dirty 가 아니면 덮어쓰지 않는다
                p.Save();
                Assert.AreEqual(0, PlayerPrefs.GetInt(p.AltitudeHoldKey, -1), "저장 뒤 같은 값 Save 는 아무것도 하지 않는다");
                p.SetAltitudeHold(true); p.SetAltitudeHold(true);
                p.Save();
                Assert.AreEqual(0, PlayerPrefs.GetInt(p.AltitudeHoldKey, -1), "이미 켜진 값을 다시 켜도 저장 대상이 되지 않는다");
            }
            finally { PlayerPrefs.DeleteKey(p.AltitudeHoldKey); }
        }
    }
}
