using System;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>전투 소리의 종류 (9차 4단계). 값은 <see cref="CombatAudioConfig.sounds"/> 의 칸 번호다 - 순서를 바꾸면 저장된 설정의 뜻이 바뀐다.</summary>
    public enum CombatSound
    {
        TurretBurst = 0,      // 포탑 연사(루프)
        BulletHit = 1,        // 포탑 명중
        LaserBeam = 2,        // 레이저 빔(루프)
        LaserHit = 3,         // 레이저 명중
        MissileLaunch = 4,
        MissileFlight = 5,    // 미사일 비행(루프)
        MissileExplosion = 6, // 미사일 명중 · 도착
        PistolShot = 7,
        EnemyShot = 8,
        BulletWhiz = 9,       // 스쳐 가는 탄
        NukeBlast = 10,       // 핵 폭심 (기존 NukeExplosion 클립을 3D 로)
        NukeBlastLayer = 11,  // 핵 폭심의 낮은 울림 층 (소리-1단계: 폭심 소리와 같은 순간 같은 자리에서 겹쳐 난다)
        LaserFireStart = 12   // 레이저 빔 루프가 시작될 때 한 번 (소리-1단계)
    }

    /// <summary>소리 한 종류의 재생 설정 (9차 4단계). 거리는 m, 간격은 실시간 초.</summary>
    [Serializable]
    public class CombatSoundConfig
    {
        [Tooltip("사람이 읽는 이름 (설정 파일에서 어느 칸인지 알아보는 용도)")] public string label = "";
        [Tooltip("기본 음량 (0~1). 사용자 효과음 음량이 여기에 곱해진다")] [Range(0f, 1f)] public float volume = .5f;
        [Tooltip("이 거리 안에서는 최대 음량 (m)")] [Min(.1f)] public float minDistance = 4f;
        [Tooltip("이 거리 밖의 요청은 소리를 만들지 않는다 (m). 3D 감쇠는 minDistance 밖에서 minDistance / 거리 로 줄어든다")] [Min(1f)] public float maxDistance = 250f;
        [Tooltip("같은 종류가 동시에 낼 수 있는 수 (순간음) / 같은 종류 루프의 수. 넘으면 가까운(중요한) 것만 남는다")] [Min(1)] public int maxVoices = 3;
        [Tooltip("같은 종류의 새 소리 사이 최소 간격 (실시간 초). 0 이면 제한 없음")] [Min(0f)] public float minIntervalSeconds = 0f;
        [Tooltip("재생마다 음높이를 +-이 비율만큼 흔든다 (같은 소리가 겹쳐 합쳐지는 것을 막는다)")] [Range(0f, .2f)] public float pitchJitter = .05f;

        public CombatSoundConfig() { }
        public CombatSoundConfig(string name, float volume, float minDistance, float maxDistance, int maxVoices, float minInterval, float jitter = .05f)
        {
            label = name; this.volume = volume; this.minDistance = minDistance; this.maxDistance = maxDistance; this.maxVoices = maxVoices; minIntervalSeconds = minInterval; pitchJitter = jitter;
        }

        public CombatSoundConfig Clone() => (CombatSoundConfig)MemberwiseClone();
    }

    /// <summary>
    /// 전투 소리 (9차 4단계): 방어 무기(포탑 · 레이저 · 미사일)의 명중음을 맞은 자리에서 3D 로 내고, 핵 폭발은 폭심에서 3D 로, 포탑 연사 · 레이저 빔 · 미사일 비행은 루프로, 스쳐 가는 탄 · 발사음을 더한다.
    /// 소리 파일은 코드로 합성해 <c>Assets/Audio/*.wav</c> 로 만든다(외부 음원 없음) - 같은 경로에 같은 이름의 WAV 를 덮어쓰면 그 파일이 쓰인다(빌드는 있는 파일을 덮어쓰지 않는다).
    /// 순수 수식은 <see cref="CombatAudioMath"/>, 재생은 <see cref="CombatAudio"/>.
    /// </summary>
    [Serializable]
    public class CombatAudioConfig
    {
        /// <summary><see cref="sounds"/> 의 칸 수 (= <see cref="CombatSound"/> 값의 수)</summary>
        public const int SoundCount = 13;

        [Tooltip("전투 소리 전체 켜기. 끄면 어떤 요청도 소리를 만들지 않는다")] public bool enabled = true;
        [Tooltip("순간음 보이스 수 (동시에 울릴 수 있는 짧은 소리의 합). 풀은 시작할 때 한 번 만든다")] [Min(1)] public int oneShotVoices = 14;
        [Tooltip("루프 보이스 수 (포탑 연사 3 · 레이저 빔 2 · 미사일 비행 3 + 줄어드는 중인 것 2). Unity 실제 보이스 한도(32) 안에서 기존 소리와 합쳐 여유를 남긴다")] [Min(0)] public int loopVoices = 10;
        [Tooltip("포탑이 마지막으로 쏜 뒤 연사 루프를 유지하는 시간 (실시간 초). 12발/초 사이를 이어 붙인다")] [Min(.05f)] public float turretLoopHoldSeconds = .25f;
        [Tooltip("루프를 켜고 끌 때 소리를 키우고 줄이는 시간 (초). 딱 소리를 막는다")] [Min(0f)] public float loopFadeSeconds = .08f;
        [Tooltip("스쳐 가는 탄: 탄 궤적이 리스너에서 이 거리(m) 안으로 지나갈 때")] [Min(.5f)] public float whizDistance = 6f;
        [Tooltip("스쳐 가는 탄: 가장 가까운 점이 쏜 자리에서 이 거리(m) 이상 떨어져 있을 때만 (쏜 사람 곁에서 매 발 울리지 않게)")] [Min(0f)] public float whizMinTravel = 8f;
        [Tooltip("활성 AudioListener 를 다시 찾는 간격 (실시간 초)")] [Min(.1f)] public float listenerRefreshSeconds = 1f;
        [Tooltip("핵 사일로 발사음: 미사일 발사음을 이 음높이 배율로 쓴다")] [Range(.1f, 2f)] public float siloLaunchPitch = .6f;
        [Tooltip("합성 표본율 (Hz)")] [Min(8000)] public int sampleRate = 22050;
        [Tooltip("종류별 설정. 칸 번호 = CombatSound 값 (0 포탑 연사, 1 총알 명중, 2 레이저 빔, 3 레이저 명중, 4 미사일 발사, 5 미사일 비행, 6 미사일 폭발, 7 권총 발사, 8 적 사격, 9 스침, 10 핵 폭심, 11 핵 폭심 낮은 울림 층, 12 레이저 발사 시작)")]
        public CombatSoundConfig[] sounds = CreateDefaultSounds();

        /// <summary>코드 기본값 (칸 번호 = <see cref="CombatSound"/>). 마이그레이션 · 새 설정이 쓴다.</summary>
        public static CombatSoundConfig[] CreateDefaultSounds() => new[]
        {
            new CombatSoundConfig("포탑 연사(루프)", .35f, 5f, 350f, 3, 0f, .03f),
            new CombatSoundConfig("총알 명중", .45f, 4f, 250f, 4, .05f),
            new CombatSoundConfig("레이저 빔(루프)", .30f, 5f, 350f, 2, 0f, .03f),
            new CombatSoundConfig("레이저 명중", .30f, 4f, 250f, 2, .25f),
            new CombatSoundConfig("미사일 발사", .60f, 6f, 700f, 3, .10f),
            new CombatSoundConfig("미사일 비행(루프)", .35f, 8f, 700f, 3, 0f, .03f),
            new CombatSoundConfig("미사일 폭발", .80f, 8f, 900f, 3, .04f),
            new CombatSoundConfig("권총 발사", .50f, 2f, 400f, 2, 0f),
            new CombatSoundConfig("적 사격", .40f, 4f, 160f, 3, .08f),
            new CombatSoundConfig("스쳐 가는 탄", .55f, 2f, 12f, 2, .12f),
            // 핵 폭심: 음량은 기존 nukeFx.explosionVolume(.8)이 곱해진다. 가까운 곳(300m 안)은 최대, 멀수록 min/거리 로 줄고 3,200m 밖은 소리를 만들지 않는다.
            new CombatSoundConfig("핵 폭심", 1f, 300f, 3200f, 2, 0f, 0f),
            // 소리-1단계: 폭심 소리와 같은 설정(음량 1 x 기존 explosionVolume .8, 반경 · 동시 상한 2)으로 겹친다. 두 소리의 크기 균형은 가공 단계에서 이미 맞췄다.
            new CombatSoundConfig("핵 폭심 낮은 울림 층", 1f, 300f, 3200f, 2, 0f, 0f),
            // 레이저가 켜지는 순간 한 번: 빔 루프와 같은 반경, 같은 순간 여럿이 켜져도 둘까지만, 연달아 켜져도 .3초에 한 번
            new CombatSoundConfig("레이저 발사 시작", .35f, 5f, 350f, 2, .3f, .03f),
        };

        /// <summary>종류의 설정 (없거나 칸이 모자라면 코드 기본값)</summary>
        public CombatSoundConfig Get(CombatSound kind)
        {
            int i = (int)kind;
            if (sounds != null && i >= 0 && i < sounds.Length && sounds[i] != null) return sounds[i];
            return Fallback[Mathf.Clamp(i, 0, Fallback.Length - 1)];
        }

        /// <summary>칸이 모자라거나 비어 있으면 코드 기본값으로 채운다 (마이그레이션). 이미 있는 칸은 그대로. 바뀐 것이 있으면 true.</summary>
        public bool FillMissingSounds()
        {
            CombatSoundConfig[] defaults = CreateDefaultSounds();
            bool changed = false;
            if (sounds == null || sounds.Length < SoundCount)
            {
                var grown = new CombatSoundConfig[SoundCount];
                if (sounds != null) Array.Copy(sounds, grown, Math.Min(sounds.Length, SoundCount));
                sounds = grown; changed = true;
            }
            for (int i = 0; i < SoundCount; i++) if (sounds[i] == null) { sounds[i] = defaults[i]; changed = true; }
            return changed;
        }

        static readonly CombatSoundConfig[] Fallback = CreateDefaultSounds();
    }
}
