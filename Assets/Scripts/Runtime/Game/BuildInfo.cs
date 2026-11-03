using UnityEngine;

namespace ProjectMeteor
{
    /// <summary>
    /// 플레이어 로그의 시작 줄 (7차 1단계). 어떤 구성의 빌드인지(출시 / 개발)와 개발 도구가 컴파일돼 있는지 · 켜져 있는지를 한 줄로 남긴다.
    /// 플레이어 스모크 시험(Tools/unity-smoke.ps1)이 이 줄을 읽어, 출시 플레이어에서는 꺼져 있고 개발 플레이어에서는 켜져 있는지를 견준다.
    /// </summary>
    public static class BuildInfo
    {
        public static string BootLine(GameConfig config)
        {
            return "[BOOT] build=" + (Debug.isDebugBuild ? "development" : "release")
                + " editor=" + Application.isEditor
                + " devToolsCompiled=" + DevTools.CompiledIn
                + " devToolsAvailable=" + DevTools.IsAvailable(config)
                + " builtinFont=" + (Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") != null) // UiKit 이 OS 글꼴이 없을 때 쓰는 대체 글꼴: 플레이어에도 있는가
                + " unity=" + Application.unityVersion
                + " platform=" + Application.platform;
        }
    }
}
