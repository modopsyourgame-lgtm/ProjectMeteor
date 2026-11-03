using System;
using System.Globalization;
using System.Threading;
using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 플레이어 스모크 시험(Tools/unity-smoke.ps1)의 탐침 (7차 1단계). 명령줄에 <c>-meteorSmoke</c> 가 있을 때만 켜지고, 없으면 아무것도 하지 않는다.
    /// - 장면이 뜨기 전부터 오류 · 예외 로그를 센다 (플레이어 로그에서 LogError 는 'Error' 글자 없이 찍혀서 글자 검색으로는 못 잡는다).
    /// - 실시간 10초마다 한 줄을 남긴다: 경과 시간, 게임 시간, 프레임 수, 배속, 오류 수.
    /// - 시간 배속 사다리의 번호(<c>-meteorSmokeSpeedIndex</c>, 기본 3 = x8)를 고른다. 개발 도구가 컴파일돼 있지 않은 출시 빌드에서는 같은 명령줄이어도 적용되지 않는다
    ///   (applied=False, 배속 1). 두 빌드의 로그를 견주면 컴파일 조건이 실제 플레이어에서도 일하는지 보인다.
    /// </summary>
    public sealed class SmokeProbe : MonoBehaviour
    {
        const string Flag = "-meteorSmoke", SpeedFlag = "-meteorSmokeSpeedIndex";
        const float Period = 10f;

        static int errors, exceptions;
        float startReal, nextReport = Period;
        int speedIndex = 3;
        bool speedTried, speedApplied;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Bootstrap()
        {
            string[] args = Environment.GetCommandLineArgs();
            int speed = 3;
            bool requested = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == Flag) requested = true;
                else if (args[i] == SpeedFlag && i + 1 < args.Length) int.TryParse(args[i + 1], out speed);
            }
            if (!requested) return;

            Application.logMessageReceivedThreaded += Count;
            var host = new GameObject("SmokeProbe") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(host);
            SmokeProbe probe = host.AddComponent<SmokeProbe>();
            probe.speedIndex = speed;
            probe.startReal = Time.realtimeSinceStartup;
            Debug.Log("[SMOKE] begin speedIndex=" + speed + " build=" + (Debug.isDebugBuild ? "development" : "release"));
        }

        static void Count(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Exception) Interlocked.Increment(ref exceptions);
            else if (type == LogType.Error || type == LogType.Assert) Interlocked.Increment(ref errors);
        }

        void Update()
        {
            GameManager gm = GameManager.Instance;
            if (!speedTried && gm != null && gm.Sim != null)
            {
                speedTried = true;
                speedApplied = gm.Sim.SetMultiplierIndex(speedIndex);
                Debug.Log("[SMOKE] speed index=" + speedIndex + " applied=" + speedApplied + " multiplier=" + gm.Sim.Multiplier);
            }

            float elapsed = Time.realtimeSinceStartup - startReal;
            if (elapsed < nextReport) return;
            nextReport += Period;
            Debug.Log("[SMOKE] real=" + elapsed.ToString("F1", CultureInfo.InvariantCulture) + " playTime=" + (gm != null ? gm.PlayTime : 0.0).ToString("F1", CultureInfo.InvariantCulture)
                + " frames=" + Time.frameCount + " mult=" + (gm != null && gm.Sim != null ? gm.Sim.Multiplier : 0)
                + " applied=" + speedApplied + " errors=" + Volatile.Read(ref errors) + " exceptions=" + Volatile.Read(ref exceptions));
        }
    }
}
