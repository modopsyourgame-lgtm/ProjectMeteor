using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>수치 보고용 로그. 로그 파일에서 [METRIC] 줄만 뽑아 결과를 정리한다. (EditMode/PlayMode 테스트 공용)</summary>
    public static class Metric
    {
        public static void Log(string message)
        {
            Debug.Log("[METRIC] " + message);
        }
    }
}
