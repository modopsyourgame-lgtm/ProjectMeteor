using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>어느 방어 무기가 맞혔는가 (명중음 선택용, 9차 4단계). 핵은 폭심의 큰 소리(<see cref="NukeEffects"/>)가 그 몫이다.</summary>
    public enum HitWeapon { Turret, Laser, Missile }

    /// <summary>탄을 쏜 쪽 (스쳐 가는 소리에서 내 총알을 거르는 데 쓴다)</summary>
    public enum ShotOwner { Player, Turret, Enemy }

    /// <summary>
    /// 전투 소리 재생기 (9차 4단계, <c>FX</c> 오브젝트 아래). 보이스 풀(순간음 + 루프)을 시작할 때 한 번 만들고, 요청을 받아 거리 · 간격 · 상한 · 중요도로 걸러 가까운 소리를 살린다.
    /// 소리는 모두 3D(맞은 자리 · 쏜 자리 · 미사일 위치)이고 도플러는 끈다. 연사(포탑) · 빔(레이저) · 비행(미사일)은 요청이 아니라 매 프레임 상태를 읽어(폴링) 루프로 켜므로 시간 배속에서도 깜박이지 않는다.
    /// 규칙(피해 · 발사)은 건드리지 않는다: 이 클래스는 읽기만 하고 규칙 쪽은 한 줄 호출만 한다. 순간음은 시간 배속 중 마지막 하위 스텝이 아니면(<see cref="SimulationLoop.CosmeticFxMuted"/>) 내지 않는다.
    /// 오디오 장치가 없는 환경에서도 같은 결과가 나오도록 '비어 있음 · 상한'은 AudioSource.isPlaying 이 아니라 이 클래스가 센 종료 시각으로 판정한다 - 시험은 카운터와 보이스 필드를 본다.
    /// </summary>
    [DefaultExecutionOrder(40)]
    public sealed class CombatAudio : MonoBehaviour
    {
        const int KindCount = CombatAudioConfig.SoundCount;
        const int CandidateCapacity = 64;
        const int CandidatesPerLoopKind = CandidateCapacity / 4;   // 루프 네 종류(연사 · 빔 · 비행 · 추출기 가동)

        struct Voice
        {
            public AudioSource Source;
            public CombatSound Kind;
            public float Score;          // 순간음: 요청 순간의 중요도
            public double EndsAt;        // 순간음: 종료 예정(시계 기준)
            public Transform Frame;      // 순간음: 소리가 난 자리에 가장 가까운 천체. 행성은 월드에서 돌기 때문에(적도 표면 약 84m/s) 월드 좌표에 고정하면 재생 중에 '맞은 자리'에서 밀려난다
            public Vector3 Local;        // 순간음: 그 천체 기준 좌표
            public int Owner;            // 루프: 소유자(포탑 · 레이저 · 미사일)의 인스턴스 번호, 0 이면 비어 있음
            public float Level;          // 루프: 지금 음량 비율 (0~1, 페이드)
            public float Target;         // 루프: 이번 프레임 목표 음량 비율
            public bool Active;
        }

        public static CombatAudio Instance { get; private set; }

        /// <summary>사용자 효과음 음량 (0~1). 새 전투 소리와 기존 소리(권총 명중 · 처치, 핵 사이렌 · 폭발)가 모두 이 값을 곱한다. 설정 메뉴가 세계를 만들 때마다 다시 넣는다.</summary>
        public static float UserVolume { get; private set; } = 1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Instance = null; UserVolume = 1f; }

        GameManager gm;
        CombatAudioConfig cfg;
        AudioClip[] clips, altClips;   // altClips: 같은 종류의 둘째 소리 (있으면 재생마다 무작위로 번갈아 쓴다)
        Voice[] oneShots, loops;
        GameObject voiceRoot;
        readonly int[] requested = new int[KindCount], played = new int[KindCount], culledFar = new int[KindCount], cooldown = new int[KindCount],
            dropped = new int[KindCount], stolen = new int[KindCount], missingClip = new int[KindCount], noListener = new int[KindCount], ignored = new int[KindCount],
            lastVoice = new int[KindCount];
        readonly double[] lastStart = new double[KindCount];
        readonly float[] lastScore = new float[KindCount];
        // 루프 후보 (프레임마다 채우고 종류별 상위 몇 개만 고른다): 고정 배열이라 할당이 없다. 칸은 종류별로 나눈다 (포탑이 아무리 많아도 레이저 · 미사일 후보를 밀어내지 못한다)
        readonly int[] candPerKind = new int[KindCount];
        readonly CombatSound[] candKind = new CombatSound[CandidateCapacity];
        readonly int[] candOwner = new int[CandidateCapacity];
        readonly Vector3[] candPosition = new Vector3[CandidateCapacity];
        readonly float[] candScore = new float[CandidateCapacity];
        readonly bool[] candChosen = new bool[CandidateCapacity];
        int candCount;
        Transform listener;
        double nextListenerSearch;
        double clockOverride = -1d;
        // 음높이 흔들림 · 루프 시작 위상용 자체 난수 (xorshift32). UnityEngine.Random 의 수열을 건드리면 운석 생성 방향 · 낙하 지점 같은 게임 무작위가 달라져
        // 같은 시드의 두 세계를 비트 단위로 비교하는 시험이 깨진다 (VisualVariants 와 같은 이유). 소리 쪽 무작위는 게임 규칙과 완전히 분리한다.
        uint noise = 2463534242u;

        float NextUnit()
        {
            noise ^= noise << 13; noise ^= noise >> 17; noise ^= noise << 5;
            return (noise & 0xFFFFFFu) / 16777216f;
        }

        static uint flatNoise = 2463534243u;

        /// <summary>
        /// 재생기 밖의 2D 소리(권총 처치음 등)용 음높이: 1 +- amount 비율. 게임 난수(<c>UnityEngine.Random</c>)를 당기지 않는 자체 xorshift32 라서 소리 켬/끔이 같은 시드의 두 세계를 갈라놓지 않는다.
        /// </summary>
        public static float JitteredPitch(float amount)
        {
            flatNoise ^= flatNoise << 13; flatNoise ^= flatNoise >> 17; flatNoise ^= flatNoise << 5;
            float unit = (flatNoise & 0xFFFFFFu) / 16777216f;
            return 1f + Mathf.Clamp(amount, 0f, .5f) * (unit * 2f - 1f);
        }

        public bool Ready => oneShots != null;
        public CombatAudioConfig Config => cfg;
        public int OneShotVoiceCount => oneShots != null ? oneShots.Length : 0;
        public int LoopVoiceCount => loops != null ? loops.Length : 0;
        public int Requested(CombatSound kind) => requested[(int)kind];
        public int Played(CombatSound kind) => played[(int)kind];
        public int CulledFar(CombatSound kind) => culledFar[(int)kind];
        public int Cooldown(CombatSound kind) => cooldown[(int)kind];
        public int Dropped(CombatSound kind) => dropped[(int)kind];
        public int Stolen(CombatSound kind) => stolen[(int)kind];
        public int MissingClip(CombatSound kind) => missingClip[(int)kind];
        public int NoListener(CombatSound kind) => noListener[(int)kind];
        public int Ignored(CombatSound kind) => ignored[(int)kind];
        public AudioClip ClipOf(CombatSound kind) => clips != null ? clips[(int)kind] : null;
        /// <summary>종류의 둘째 소리 (없으면 null). 지금은 레이저 명중(LaserHitB)뿐이다.</summary>
        public AudioClip AltClipOf(CombatSound kind) => altClips != null ? altClips[(int)kind] : null;
        public bool HasListener => listener != null;

        /// <summary>시계 (초, 실시간). 설정 메뉴가 열려 timeScale 이 0 이어도 흐른다. 시험은 <see cref="SetClock"/> 으로 직접 고정할 수 있다.</summary>
        public static double Now => Instance != null && Instance.clockOverride >= 0d ? Instance.clockOverride : Time.unscaledTimeAsDouble;

        /// <summary>시험용: 시계를 이 값으로 고정한다 (0 이상). 간격 · 연사 유지 시간을 실제로 기다리지 않고 건너뛴다.</summary>
        public void SetClock(double seconds) => clockOverride = seconds < 0d ? -1d : seconds;
        /// <summary>시험용: 실제 시계로 되돌린다</summary>
        public void UseRealClock() => clockOverride = -1d;

        /// <summary>지금 울리고 있는 순간음 수 (종료 시각 기준)</summary>
        public int ActiveOneShots { get { int n = 0; double now = Now; for (int i = 0; i < oneShots.Length; i++) if (oneShots[i].Active && oneShots[i].EndsAt > now) n++; return n; } }
        public int ActiveOneShotsOf(CombatSound kind) { int n = 0; double now = Now; for (int i = 0; i < oneShots.Length; i++) if (oneShots[i].Active && oneShots[i].Kind == kind && oneShots[i].EndsAt > now) n++; return n; }
        /// <summary>켜져 있는 루프 보이스 수 (종류 지정 가능)</summary>
        public int ActiveLoops(CombatSound kind) { int n = 0; for (int i = 0; i < loops.Length; i++) if (loops[i].Active && loops[i].Owner != 0 && loops[i].Kind == kind) n++; return n; }
        public int ActiveLoops() { int n = 0; for (int i = 0; i < loops.Length; i++) if (loops[i].Active && loops[i].Owner != 0) n++; return n; }
        public AudioSource OneShotSource(int index) => oneShots[index].Source;
        public CombatSound OneShotKind(int index) => oneShots[index].Kind;
        public float OneShotScore(int index) => oneShots[index].Score;
        public bool OneShotBusy(int index) => oneShots[index].Active && oneShots[index].EndsAt > Now;
        public AudioSource LoopSource(int index) => loops[index].Source;
        public CombatSound LoopKind(int index) => loops[index].Kind;
        public int LoopOwner(int index) => loops[index].Owner;
        public float LoopLevel(int index) => loops[index].Level;
        public bool LoopActive(int index) => loops[index].Active;
        /// <summary>종류의 가장 최근 순간음 보이스 (없으면 null)</summary>
        public AudioSource LastOneShot(CombatSound kind) { int i = lastVoice[(int)kind]; return i >= 0 && i < oneShots.Length ? oneShots[i].Source : null; }

        public void Init(GameManager manager)
        {
            gm = manager; cfg = manager.Config.combatAudio ?? new CombatAudioConfig();
            Instance = this;
            PrefabCatalog catalog = manager.Catalog;
            clips = new AudioClip[KindCount];
            altClips = new AudioClip[KindCount];
            if (catalog != null)
            {
                clips[(int)CombatSound.NukeBlastLayer] = catalog.nukeBlastLayer; clips[(int)CombatSound.LaserFireStart] = catalog.laserFireStart;
                clips[(int)CombatSound.PlayerHurt] = catalog.playerHurt; clips[(int)CombatSound.ShieldHit] = catalog.shieldHit;
                clips[(int)CombatSound.MeteorShotDown] = catalog.meteorShotDown; clips[(int)CombatSound.Demolish] = catalog.demolish;
                clips[(int)CombatSound.UiDeny] = catalog.uiDeny; clips[(int)CombatSound.Pickup] = catalog.pickup;
                clips[(int)CombatSound.MeteorWarning] = catalog.meteorWarning; clips[(int)CombatSound.ExtractorHum] = catalog.extractorHumLoop;
                altClips[(int)CombatSound.LaserHit] = catalog.laserHitB;
                clips[(int)CombatSound.TurretBurst] = catalog.turretBurstLoop; clips[(int)CombatSound.BulletHit] = catalog.bulletHit;
                clips[(int)CombatSound.LaserBeam] = catalog.laserBeamLoop; clips[(int)CombatSound.LaserHit] = catalog.laserHit;
                clips[(int)CombatSound.MissileLaunch] = catalog.missileLaunch; clips[(int)CombatSound.MissileFlight] = catalog.missileFlightLoop;
                clips[(int)CombatSound.MissileExplosion] = catalog.missileExplosion; clips[(int)CombatSound.PistolShot] = catalog.pistolShot;
                clips[(int)CombatSound.EnemyShot] = catalog.enemyShot; clips[(int)CombatSound.BulletWhiz] = catalog.bulletWhiz;
                clips[(int)CombatSound.NukeBlast] = catalog.nukeExplosion;
            }
            for (int i = 0; i < clips.Length; i++)   // 첫 재생 때 동기 로드가 걸리지 않게
            {
                if (clips[i] != null && clips[i].loadState == AudioDataLoadState.Unloaded) clips[i].LoadAudioData();
                if (altClips[i] != null && altClips[i].loadState == AudioDataLoadState.Unloaded) altClips[i].LoadAudioData();
            }
            for (int i = 0; i < KindCount; i++) lastVoice[i] = -1;
            voiceRoot = new GameObject("Combat Audio");
            voiceRoot.transform.SetParent(transform, false);
            oneShots = MakeVoices(Mathf.Max(1, cfg.oneShotVoices), false);
            loops = MakeVoices(Mathf.Max(0, cfg.loopVoices), true);
            RefreshListener(true);
        }

        Voice[] MakeVoices(int count, bool loop)
        {
            var voices = new Voice[count];
            for (int i = 0; i < count; i++)
            {
                // 꺼 둔 채로 만들고 설정을 마친 뒤 켠다: AddComponent 가 Awake 를 바로 불러 playOnAwake(기본 true)로 클립 없는 재생 상태가 되는 것을 막는다 (isPlaying 이 거짓으로 시작한다)
                var go = new GameObject((loop ? "Loop " : "Shot ") + i);
                go.SetActive(false);
                go.transform.SetParent(voiceRoot.transform, false);
                AudioSource source = go.AddComponent<AudioSource>();
                source.playOnAwake = false; source.loop = loop; source.spatialBlend = 1f; source.dopplerLevel = 0f; source.spread = 0f;
                source.rolloffMode = AudioRolloffMode.Logarithmic; source.priority = loop ? 140 : 110;
                go.SetActive(true);
                voices[i] = new Voice { Source = source };
            }
            return voices;
        }

        void OnDestroy()
        {
            if (Instance == this) { Instance = null; UserVolume = 1f; }
        }

        /// <summary>사용자 효과음 음량 (설정 메뉴가 부른다). 0 이면 새 소리를 만들지 않고 루프는 줄어 사라진다. 숫자가 아니거나 무한이면 1.</summary>
        public static void SetUserVolume(float volume)
        {
            UserVolume = float.IsNaN(volume) || float.IsInfinity(volume) ? 1f : Mathf.Clamp01(volume);
        }

        // ── 리스너 ─────────────────────────────────────────

        /// <summary>활성 AudioListener 를 다시 찾는다 (평소에는 listenerRefreshSeconds 마다)</summary>
        public void RefreshListener(bool force)
        {
            double now = Now;
            if (!force && now < nextListenerSearch) return;
            nextListenerSearch = now + Mathf.Max(.1f, cfg.listenerRefreshSeconds);
            if (listener != null && listener.gameObject.activeInHierarchy)
            {
                AudioListener current = listener.GetComponent<AudioListener>();
                if (current != null && current.enabled) return;
            }
            // 켜져 있는 첫 리스너 (Unity 도 꺼진 리스너는 세지 않는다). 배열을 만드는 검색은 리스너가 없거나 꺼졌을 때 listenerRefreshSeconds 마다 한 번뿐이다.
            listener = null;
            AudioListener[] all = FindObjectsByType<AudioListener>(FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
                if (all[i].isActiveAndEnabled) { listener = all[i].transform; break; }
        }

        /// <summary>시험용: 이 AudioListener 를 리스너로 쓴다 (켜져 있는 동안 다시 찾기가 바꾸지 않는다). 다른 시험이 남긴 리스너가 섞여 있어도 소리의 기준 위치를 고정하려고. null 이면 리스너 없음에서 다시 찾는다.</summary>
        public void UseListener(AudioListener target)
        {
            listener = target != null ? target.transform : null;
            nextListenerSearch = Now + Mathf.Max(.1f, cfg.listenerRefreshSeconds);
        }

        /// <summary>리스너 위치 (없으면 주 카메라)</summary>
        public Vector3 ListenerPosition
        {
            get
            {
                if (listener != null) return listener.position;
                Camera cam = gm != null ? gm.MainCamera : null;
                return cam != null ? cam.transform.position : Vector3.zero;
            }
        }

        // ── 순간음 ────────────────────────────────────────

        static bool Muted => SimulationLoop.CosmeticFxMuted;

        bool Switched => oneShots != null && cfg.enabled && gm != null && UserVolume > 0f;

        bool Usable => Switched && gm.State == GameState.Playing;

        /// <summary>핵 폭심의 소리(본 소리 · 낮은 울림 층): 게임 중에 터진 폭발의 소리가 늦게 닿는 것이라 게임이 끝나도 난다</summary>
        static bool IsNukeSound(CombatSound kind) => kind == CombatSound.NukeBlast || kind == CombatSound.NukeBlastLayer;

        /// <summary>
        /// 순간음 요청. 소리가 시작됐으면 true. 거리 · 간격 · 상한 · 중요도로 거르고, 가득 차면 가장 약한 것을 밀어낸다.
        /// 요청 하나는 정확히 한 가지 결과로 끝난다: 시작(Played) · 무시(Ignored: 꺼짐 · 게임 중 아님 · 좌표 이상) · 클립 없음 · 리스너 없음 · 너무 멂 · 간격 · 상한(Dropped).
        /// 핵 폭심 소리만 게임이 끝나도 난다: 게임 중에 터진 폭발의 소리가 전달 지연(최대 8초) 뒤에 닿는 것이라, 본부를 파괴한 폭발이 소리 없이 끝나지 않게 한다.
        /// </summary>
        public bool Play(CombatSound kind, Vector3 position, float scale = 1f, float pitch = 1f)
        {
            int k = (int)kind;
            requested[k]++;
            if (IsFlat(kind)) position = ListenerPosition;   // 2D 소리는 자리가 없다: 리스너 자리에서 평면 소리로 낸다 (거리 컷 · 감쇠 없음)
            if (!(IsNukeSound(kind) ? Switched : Usable) || !CombatAudioMath.IsFinite(position)) { ignored[k]++; return false; }
            CombatSoundConfig sound = cfg.Get(kind);
            AudioClip clip = clips[k];
            if (clip == null) { missingClip[k]++; return false; }
            if (!HasListener) { noListener[k]++; return false; }
            double now = Now;
            float distance = Vector3.Distance(position, ListenerPosition);
            float score = CombatAudioMath.Audibility(sound.volume, scale, distance, sound.minDistance, sound.maxDistance);
            if (!(score > 0f)) { culledFar[k]++; return false; }
            // 최소 간격: 직전에 시작한 소리보다 강한(가까운) 요청은 넘어간다 - 먼 소리가 먼저 와서 간격을 차지해도 가까운 소리를 막지 않는다. 동시 수는 아래 상한이 계속 막는다.
            if (sound.minIntervalSeconds > 0f && now - lastStart[k] < sound.minIntervalSeconds && !(score > lastScore[k])) { cooldown[k]++; return false; }

            // 같은 종류 동시 상한: 넘으면 같은 종류에서 가장 약한 보이스만 밀어낼 수 있다. 풀이 가득 차면 전체에서 가장 약한 보이스.
            int sameKind = 0, weakestSame = -1, free = -1, weakest = -1;
            float weakestSameScore = float.MaxValue, weakestScore = float.MaxValue;
            for (int i = 0; i < oneShots.Length; i++)
            {
                bool busy = oneShots[i].Active && oneShots[i].EndsAt > now;
                if (!busy) { if (free < 0) free = i; continue; }
                if (oneShots[i].Kind == kind) { sameKind++; if (oneShots[i].Score < weakestSameScore) { weakestSameScore = oneShots[i].Score; weakestSame = i; } }
                if (oneShots[i].Score < weakestScore) { weakestScore = oneShots[i].Score; weakest = i; }
            }
            int slot;
            if (sameKind >= Mathf.Max(1, sound.maxVoices))
            {
                if (!(score > weakestSameScore)) { dropped[k]++; return false; }
                slot = weakestSame; stolen[k]++;
            }
            else if (free >= 0) slot = free;
            else
            {
                if (weakest < 0 || !(score > weakestScore)) { dropped[k]++; return false; }
                slot = weakest; stolen[(int)oneShots[weakest].Kind]++;
            }
            StartOneShot(slot, kind, clip, sound, position, score, scale, pitch, now);
            lastStart[k] = now; lastScore[k] = score; lastVoice[k] = slot; played[k]++;
            return true;
        }

        void StartOneShot(int slot, CombatSound kind, AudioClip clip, CombatSoundConfig sound, Vector3 position, float score, float scale, float pitchScale, double now)
        {
            AudioSource source = oneShots[slot].Source;
            source.Stop();
            AudioClip alt = altClips[(int)kind];
            if (alt != null && NextUnit() < .5f) clip = alt;   // 둘째 소리가 있으면 재생마다 무작위로 번갈아 (게임 난수가 아니라 재생기 안의 난수)
            float pitch = Mathf.Max(.1f, pitchScale) * (1f + sound.pitchJitter * (NextUnit() * 2f - 1f));
            source.clip = clip; source.pitch = pitch; source.volume = Mathf.Clamp01(sound.volume * Mathf.Max(0f, scale) * UserVolume);
            source.minDistance = sound.minDistance; source.maxDistance = sound.maxDistance;
            source.transform.position = position;
            source.spatialBlend = IsFlat(kind) ? 0f : 1f;   // 풀의 보이스는 종류가 바뀌며 재사용된다: 시작할 때마다 3D / 2D 를 다시 정한다
            source.Play();
            bool flat = IsFlat(kind);
            CelestialBody body = flat ? null : CelestialBody.Nearest(position);
            oneShots[slot].Frame = body != null ? body.transform : null;
            oneShots[slot].Local = body != null ? body.transform.InverseTransformPoint(position) : position;
            oneShots[slot].Kind = kind; oneShots[slot].Score = score; oneShots[slot].Active = true; oneShots[slot].EndsAt = now + clip.length / pitch;
        }

        /// <summary>울리고 있는 순간음을 천체의 움직임(자전 · 소행성 궤도)에 맞춰 옮긴다. 일시정지 · 게임 끝과 무관하다.</summary>
        void FollowBodies()
        {
            double now = Now;
            for (int i = 0; i < oneShots.Length; i++)
            {
                if (!oneShots[i].Active) continue;
                if (oneShots[i].EndsAt <= now) { oneShots[i].Active = false; oneShots[i].Frame = null; continue; }
                Transform frame = oneShots[i].Frame;
                if (frame != null) oneShots[i].Source.transform.position = frame.TransformPoint(oneShots[i].Local);
            }
        }

        // ── 무기별 입구 (규칙 쪽은 이 한 줄만 부른다) ─────────────────

        /// <summary>방어 무기가 표적을 맞혔다: 맞은 자리 position 에서 명중음. 시간 배속 중 마지막 하위 스텝이 아니면 내지 않는다(연출과 같은 규칙).</summary>
        public static void Hit(HitWeapon weapon, Vector3 position)
        {
            CombatAudio audio = Instance;
            if (audio == null || Muted) return;
            switch (weapon)
            {
                case HitWeapon.Turret: audio.Play(CombatSound.BulletHit, position); break;
                case HitWeapon.Laser: audio.Play(CombatSound.LaserHit, position); break;
                default: audio.Play(CombatSound.MissileExplosion, position); break;
            }
        }

        public static void MissileLaunch(Vector3 position) { if (Instance != null && !Muted) Instance.Play(CombatSound.MissileLaunch, position); }
        /// <summary>핵 사일로 발사: 미사일 발사음을 낮은 음높이(<see cref="CombatAudioConfig.siloLaunchPitch"/>)로 쓴다</summary>
        public static void SiloLaunch(Vector3 position) { if (Instance != null && !Muted) Instance.Play(CombatSound.MissileLaunch, position, 1f, Instance.cfg.siloLaunchPitch); }
        public static void PistolShot(Vector3 position) { if (Instance != null && !Muted) Instance.Play(CombatSound.PistolShot, position); }
        public static void EnemyShot(Vector3 position) { if (Instance != null && !Muted) Instance.Play(CombatSound.EnemyShot, position); }

        // ── 소리-2단계: 새 사건의 입구 (규칙 쪽은 이 한 줄만 부른다). 사건 하나에 요청 하나, 같은 소리 동시 재생 상한과 최소 간격은 종류별 설정이 막는다. ──

        /// <summary>위치 없는 평면(2D) 소리인가: 리스너 자리에서 3D 감쇠 없이 낸다</summary>
        public static bool IsFlat(CombatSound kind) => kind == CombatSound.PlayerHurt || kind == CombatSound.UiDeny || kind == CombatSound.Pickup || kind == CombatSound.MeteorWarning;

        /// <summary>플레이어가 맞아 체력이 실제로 줄었다 (2D). 시간 배속 중 마지막 하위 스텝이 아니면 내지 않는다.</summary>
        public static void PlayerHurt() { if (Instance != null && !Muted) Instance.Play(CombatSound.PlayerHurt, Vector3.zero); }
        /// <summary>보호막 돔이 운석을 막았다: 접촉점에서</summary>
        public static void ShieldHit(Vector3 contactPoint) { if (Instance != null && !Muted) Instance.Play(CombatSound.ShieldHit, contactPoint); }
        /// <summary>운석이 격추돼 터졌다: 운석 자리에서 (보호막 흡수 · 지표 충돌 · 조용한 증발은 아니다)</summary>
        public static void MeteorShotDown(Vector3 position) { if (Instance != null && !Muted) Instance.Play(CombatSound.MeteorShotDown, position); }
        /// <summary>플레이어가 건물을 철거했다: 건물이 있던 자리에서 (플레이어의 동작이라 배속 규칙을 따르지 않는다)</summary>
        public static void Demolish(Vector3 position) { if (Instance != null) Instance.Play(CombatSound.Demolish, position); }
        /// <summary>자원 부족 · 불가 안내 (2D). 플레이어의 동작에 대한 응답이라 배속 규칙을 따르지 않는다.</summary>
        public static void UiDeny() { if (Instance != null) Instance.Play(CombatSound.UiDeny, Vector3.zero); }
        /// <summary>채집 · 바닥 자원 줍기에 성공했다 (2D)</summary>
        public static void Pickup() { if (Instance != null) Instance.Play(CombatSound.Pickup, Vector3.zero); }
        /// <summary>운석 접근 경보 (2D). 아직 이 입구를 부르는 사건이 없다 - 어느 사건에 달지는 Docs/AudioReport.md 의 후보 위치를 보고 정한다.</summary>
        public static void MeteorWarning() { if (Instance != null && !Muted) Instance.Play(CombatSound.MeteorWarning, Vector3.zero); }

        /// <summary>포탑이 방금 쐈다: 연사 루프를 turretLoopHoldSeconds 더 유지한다. 연사 루프는 상태를 읽어 켜므로 배속과 무관하게 매 발 기록한다.</summary>
        public static void NoteTurretShot(Turret turret)
        {
            CombatAudio audio = Instance;
            if (audio != null && audio.cfg != null) turret.AudioBurstUntil = Now + audio.cfg.turretLoopHoldSeconds;
        }

        /// <summary>
        /// 탄 한 발(선분 from -> to)이 리스너 곁을 스쳐 가면 가장 가까운 점에서 소리. 내 총알(<see cref="ShotOwner.Player"/>)은 거른다.
        /// 가장 가까운 점이 쏜 자리에서 whizMinTravel 이상 떨어져 있을 때만 (쏜 사람 곁에서 매 발 울리지 않게).
        /// </summary>
        public static void Whiz(Vector3 from, Vector3 to, ShotOwner owner)
        {
            CombatAudio audio = Instance;
            if (audio == null || Muted || owner == ShotOwner.Player || !audio.Usable) return;
            if (CombatAudioMath.WhizTriggered(from, to, audio.ListenerPosition, audio.cfg.whizDistance, audio.cfg.whizMinTravel, out Vector3 closest))
                audio.Play(CombatSound.BulletWhiz, closest);
        }

        // ── 루프 (프레임마다 상태를 읽어 켠다) ───────────────────────────

        void LateUpdate()
        {
            if (oneShots != null) Tick(Time.unscaledDeltaTime);
        }

        /// <summary>
        /// 한 프레임: 리스너 갱신, 포탑 연사 · 레이저 빔 · 미사일 비행 후보를 모아 종류별로 가까운(중요한) 것부터 정해진 수만큼 루프를 켜고,
        /// 선택되지 않은 루프는 loopFadeSeconds 에 걸쳐 줄여 끈다. 시험이 직접 부른다.
        /// </summary>
        public void Tick(float dt)
        {
            if (oneShots == null) return;
            RefreshListener(false);
            FollowBodies();
            bool on = Usable && Time.timeScale > 0f && HasListener;
            for (int i = 0; i < loops.Length; i++) loops[i].Target = 0f;
            if (on)
            {
                GatherLoopCandidates();
                ChooseLoops(CombatSound.TurretBurst);
                ChooseLoops(CombatSound.LaserBeam);
                ChooseLoops(CombatSound.MissileFlight);
                ChooseLoops(CombatSound.ExtractorHum);
            }
            for (int i = 0; i < loops.Length; i++)
            {
                if (!loops[i].Active) continue;
                loops[i].Level = CombatAudioMath.FadeToward(loops[i].Level, loops[i].Target, dt, cfg.loopFadeSeconds);
                loops[i].Source.volume = Mathf.Clamp01(cfg.Get(loops[i].Kind).volume * loops[i].Level * UserVolume);
                if (loops[i].Target <= 0f && loops[i].Level <= .0001f) { loops[i].Source.Stop(); loops[i].Active = false; loops[i].Owner = 0; loops[i].Level = 0f; }
            }
        }

        /// <summary>후보 하나 추가. 그 종류의 칸이 차면 같은 종류에서 가장 약한 후보를 새 것이 더 클 때만 밀어낸다 (그래서 종류별 상위가 항상 남고, 한 종류가 다른 종류의 후보를 없애지 못한다).</summary>
        void AddCandidate(CombatSound kind, int owner, Vector3 position, float score)
        {
            if (!(score > 0f)) return;
            int slot, k = (int)kind;
            if (candPerKind[k] >= CandidatesPerLoopKind)
            {
                slot = -1;
                for (int i = 0; i < candCount; i++) if (candKind[i] == kind && (slot < 0 || candScore[i] < candScore[slot])) slot = i;
                if (!(score > candScore[slot])) return;
            }
            else { slot = candCount++; candPerKind[k]++; }
            candKind[slot] = kind; candOwner[slot] = owner; candPosition[slot] = position; candScore[slot] = score; candChosen[slot] = false;
        }

        void GatherLoopCandidates()
        {
            candCount = 0;
            System.Array.Clear(candPerKind, 0, KindCount);
            double now = Now;
            Vector3 listenerPosition = ListenerPosition;
            CombatSoundConfig turretSound = cfg.Get(CombatSound.TurretBurst), laserSound = cfg.Get(CombatSound.LaserBeam), missileSound = cfg.Get(CombatSound.MissileFlight), extractorSound = cfg.Get(CombatSound.ExtractorHum);
            var buildings = Building.All;
            for (int i = 0; i < buildings.Count; i++)
            {
                Building building = buildings[i];
                if (building == null || building.IsDestroyed) continue;
                if (building is Turret turret)
                {
                    if (!(turret.AudioBurstUntil > now)) continue;
                    Vector3 p = turret.MuzzleWorldPosition;
                    AddCandidate(CombatSound.TurretBurst, turret.GetInstanceID(), p,
                        CombatAudioMath.Audibility(turretSound.volume, 1f, Vector3.Distance(p, listenerPosition), turretSound.minDistance, turretSound.maxDistance));
                }
                else if (building is Laser laser)
                {
                    if (!laser.BeamActive) continue;
                    Vector3 from = laser.EmitterWorldPosition;
                    ICombatTarget target = laser.CurrentTarget;
                    // 인터페이스의 != null 은 파괴된 Unity 객체를 걸러 내지 못한다: 표적이 이 프레임에 파괴되고 레이저의 다음 틱 전이면 여기서 그 위치를 읽게 된다
                    Vector3 to = CombatTargets.Present(target) ? target.TargetPosition : from;
                    Vector3 p = CombatAudioMath.ClosestPointOnSegment(from, to, listenerPosition, out _);   // 긴 빔이 가까이 지나가면 소리가 따라온다
                    AddCandidate(CombatSound.LaserBeam, laser.GetInstanceID(), p,
                        CombatAudioMath.Audibility(laserSound.volume, 1f, Vector3.Distance(p, listenerPosition), laserSound.minDistance, laserSound.maxDistance));
                }
                else if (building is Extractor extractor)
                {
                    // 소리-2단계: 가동 중 = 모델의 드릴 · 기어가 도는 조건(전력망 충족률 > 0, ExtractorMotion 과 같다)
                    if (!(extractor.PowerSatisfaction > 0f)) continue;
                    Vector3 p = extractor.transform.position;
                    AddCandidate(CombatSound.ExtractorHum, extractor.GetInstanceID(), p,
                        CombatAudioMath.Audibility(extractorSound.volume, 1f, Vector3.Distance(p, listenerPosition), extractorSound.minDistance, extractorSound.maxDistance));
                }
            }
            var missiles = Missile.Active;
            for (int i = 0; i < missiles.Count; i++)
            {
                Missile missile = missiles[i];
                if (missile == null || !missile.isActiveAndEnabled || missile.Outcome != MissileOutcome.Flying) continue;
                Vector3 p = missile.transform.position;
                AddCandidate(CombatSound.MissileFlight, missile.GetInstanceID(), p,
                    CombatAudioMath.Audibility(missileSound.volume, 1f, Vector3.Distance(p, listenerPosition), missileSound.minDistance, missileSound.maxDistance));
            }
        }

        /// <summary>이 종류의 후보 중 가장 중요한 maxVoices 개에 루프 보이스를 붙이고 목표 음량(1/sqrt(n))을 준다</summary>
        void ChooseLoops(CombatSound kind)
        {
            AudioClip clip = clips[(int)kind];
            if (clip == null || loops.Length == 0) return;
            CombatSoundConfig sound = cfg.Get(kind);
            int keep = Mathf.Max(1, sound.maxVoices), chosen = 0;
            for (int pick = 0; pick < keep; pick++)
            {
                int best = -1; float bestScore = 0f;
                for (int i = 0; i < candCount; i++) if (candKind[i] == kind && !candChosen[i] && candScore[i] > bestScore) { bestScore = candScore[i]; best = i; }
                if (best < 0) break;
                candChosen[best] = true; chosen++;
            }
            if (chosen == 0) return;
            float crowd = CombatAudioMath.LoopCrowdGain(chosen);
            for (int i = 0; i < candCount; i++)
            {
                if (candKind[i] != kind || !candChosen[i]) continue;
                int voice = FindLoopVoice(kind, candOwner[i]);
                if (voice < 0) voice = FreeLoopVoice();
                if (voice < 0) continue;   // 풀이 가득: 줄어드는 보이스가 비는 다음 프레임에 붙는다
                bool started = !loops[voice].Active || loops[voice].Owner != candOwner[i] || loops[voice].Kind != kind;
                if (started) StartLoop(voice, kind, clip, sound, candOwner[i]);
                loops[voice].Source.transform.position = candPosition[i];
                if (started && kind == CombatSound.LaserBeam && !Muted) Play(CombatSound.LaserFireStart, candPosition[i]);   // 소리-1단계: 빔이 켜지는 순간 한 번 (루프가 다시 붙을 때마다가 아니라 새로 시작할 때만)
                loops[voice].Target = crowd;
            }
        }

        void StartLoop(int voice, CombatSound kind, AudioClip clip, CombatSoundConfig sound, int owner)
        {
            AudioSource source = loops[voice].Source;
            source.Stop();
            source.clip = clip; source.loop = true;
            source.pitch = 1f + sound.pitchJitter * (NextUnit() * 2f - 1f);
            source.minDistance = sound.minDistance; source.maxDistance = sound.maxDistance;
            source.volume = 0f;
            source.Play();
            source.timeSamples = Mathf.Clamp((int)(NextUnit() * clip.samples), 0, Mathf.Max(0, clip.samples - 1));   // 시작 위상을 흩뜨려 같은 클립 여러 개가 겹쳐 합쳐지지 않게
            loops[voice].Kind = kind; loops[voice].Owner = owner; loops[voice].Active = true; loops[voice].Level = 0f; loops[voice].Target = 0f;
        }

        int FindLoopVoice(CombatSound kind, int owner)
        {
            for (int i = 0; i < loops.Length; i++) if (loops[i].Active && loops[i].Owner == owner && loops[i].Kind == kind) return i;
            return -1;
        }

        int FreeLoopVoice()
        {
            for (int i = 0; i < loops.Length; i++) if (!loops[i].Active) return i;
            return -1;
        }
    }
}
