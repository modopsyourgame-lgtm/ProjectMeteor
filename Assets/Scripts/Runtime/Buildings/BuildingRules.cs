namespace ProjectMeteor
{
    /// <summary>
    /// 건물을 어느 천체에 지을 수 있는가 (2차 8단계). <b>이 규칙은 이 한 곳에만 있다</b> - 9단계가 '소행성에도 전부 허용'으로 바꿀 때는 <see cref="AllowedOn"/> 만 고치면 된다.
    /// 지금은: 소행성 위에는 로켓 발사대만, 그 밖의 천체(행성 · 테스트용 천체)에는 모든 건물.
    /// 건설 배치 판정(<c>BuildingService.EvaluateAt</c>)이 막히면(<c>PlaceResult.NotAllowedOnBody</c>) 건설 유령이 무효 색이 되고 사유 알림이 뜬다.
    /// </summary>
    public static class BuildingRules
    {
        /// <summary>소행성에 지을 수 없는 건물을 지으려 할 때의 사유 문구 (건설 메뉴 힌트 · 클릭 알림)</summary>
        public const string AsteroidOnlyPadMessage = "소행성에는 발사대만 지을 수 있습니다";

        /// <summary>kind 건물을 body 천체 위에 지을 수 있는가</summary>
        public static bool AllowedOn(BuildingKind kind, CelestialBody body)
        {
            if (body is Asteroid) return kind == BuildingKind.LaunchPad;
            return true;
        }

        /// <summary>지을 수 없을 때 보여 주는 사유 문구. 지을 수 있으면 빈 문자열</summary>
        public static string DenyReason(BuildingKind kind, CelestialBody body)
        {
            if (AllowedOn(kind, body)) return string.Empty;
            return AsteroidOnlyPadMessage;
        }
    }
}
