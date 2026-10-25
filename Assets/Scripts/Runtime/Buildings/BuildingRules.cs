namespace ProjectMeteor
{
    /// <summary>
    /// 건물을 어느 천체에 지을 수 있는가 (2차 8단계에서 도입, 9단계에서 '모든 천체에 모든 건물'로 바꿨다). <b>이 규칙은 이 한 곳에만 있다</b>.
    /// 8단계에는 소행성 위에 로켓 발사대만 허용했고, 9단계는 <see cref="AllowedOn"/> 한 곳만 고쳐 소행성에도 추출기 · 포탑 · 미사일 발사대 · 레이저 · 보호막 발생기 · 레이더 ·
    /// 송전탑 · 발사대 · 송신기 · 수신기를 모두 지을 수 있게 했다(전선은 건물이 아니라 전선 도구다).
    /// 이 함수가 false 를 돌려주면 건설 배치 판정(<c>BuildingService.EvaluateAt</c>)이 <c>PlaceResult.NotAllowedOnBody</c> 로 막고 건설 유령이 무효 색이 되며 사유 알림이 뜬다 -
    /// 지금 규칙으로는 막히는 경우가 없다. 천체 종류별 제한이 다시 필요하면 여기만 고친다.
    /// </summary>
    public static class BuildingRules
    {
        /// <summary>건물을 지을 수 없을 때 건설 메뉴 힌트 · 클릭 알림에 보여 주는 사유 문구 (규칙이 막을 때만)</summary>
        public const string NotAllowedMessage = "이 천체에는 지을 수 없습니다";

        /// <summary>kind 건물을 body 천체 위에 지을 수 있는가. 9단계부터 모든 천체(행성 · 소행성 · 테스트용 천체)에 모든 종류를 지을 수 있다.</summary>
        public static bool AllowedOn(BuildingKind kind, CelestialBody body)
        {
            return true;
        }

        /// <summary>지을 수 없을 때 보여 주는 사유 문구. 지을 수 있으면 빈 문자열</summary>
        public static string DenyReason(BuildingKind kind, CelestialBody body)
        {
            if (AllowedOn(kind, body)) return string.Empty;
            return NotAllowedMessage;
        }
    }
}
