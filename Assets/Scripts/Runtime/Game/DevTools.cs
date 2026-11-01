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
            return config != null && config.devTools != null && config.devTools.enabled;
        }

        /// <summary>Actual game time consumed this frame, including the simulation cap.</summary>
        public static float GameplayDeltaTime(float realDt)
        {
            GameManager gm = GameManager.Instance;
            return SimulationLoop.IsDriving && gm != null ? gm.Sim.FrameGameSeconds : realDt;
        }
    }
}
