namespace ProjectMeteor
{
    /// <summary>
    /// 개발 도구(시간 배속 등)를 쓸 수 있는가 (5차 1단계). 에디터와 개발 빌드(<c>UNITY_EDITOR || DEVELOPMENT_BUILD</c>)에서만 true 이고,
    /// 출시 빌드에서는 설정 값과 상관없이 항상 false 다. 설정(<see cref="DevToolsConfig.enabled"/>)으로도 끌 수 있다.
    /// 컴파일 조건은 <c>const bool</c> 대신 <c>#if</c> 블록으로 쓴다 (const 는 반대쪽 구성에서 도달할 수 없는 코드 경고 CS0162 를 만든다).
    /// </summary>
    public static class DevTools
    {
        /// <summary>이 빌드가 개발 도구를 포함하는가 (에디터 · 개발 빌드)</summary>
        public static bool CompiledIn
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                return true;
#else
                return false;
#endif
            }
        }

        /// <summary>개발 도구를 지금 쓸 수 있는가: 개발 도구가 컴파일돼 있고 설정이 켜져 있을 때</summary>
        public static bool IsAvailable(GameConfig config)
        {
            if (!CompiledIn) return false;
            return IsAvailableFor(config != null && config.devTools != null && config.devTools.enabled);
        }

        /// <summary>
        /// <see cref="IsAvailable"/> 의 순수 형태: 설정이 켜져 있다(settingEnabled)고 하고 물었을 때의 답. 출시 구성에서는 설정이 켜져 있어도 항상 false 다.
        /// 출시 / 개발 두 구성의 플레이어 스크립트를 따로 컴파일해 반사로 부르는 시험(Phase6ReleaseCompileTests)이 두 구성의 답이 갈리는지 보려고 쓴다
        /// (설정 객체는 에디터 어셈블리와 다른 어셈블리의 같은 이름 타입이라 넘길 수 없다).
        /// </summary>
        public static bool IsAvailableFor(bool settingEnabled) => CompiledIn && settingEnabled;

        public static bool PlanetGridEnabledFor(bool toolsEnabled, bool requested)
            => requested && IsAvailableFor(toolsEnabled);

        /// <summary>Actual game time consumed this frame, including the simulation cap.</summary>
        public static float GameplayDeltaTime(float realDt)
        {
            GameManager gm = GameManager.Instance;
            return SimulationLoop.IsDriving && gm != null ? gm.Sim.FrameGameSeconds : realDt;
        }
    }
}
