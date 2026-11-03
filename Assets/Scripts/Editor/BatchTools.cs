using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ProjectMeteor.EditorTools
{
    /// <summary>-batchmode -executeMethod 로 부르는 진입점 모음.</summary>
    public static class BatchTools
    {
        /// <summary>컴파일만 확인할 때 부르는 빈 메서드. 컴파일 에러가 있으면 여기까지 오지 못한다.</summary>
        public static void Ping()
        {
            Debug.Log("[BatchTools] Ping OK - 스크립트 컴파일 성공");
        }

        public static void BuildPrototype()
        {
            try
            {
                PrototypeBuilder.BuildAll();
                Debug.Log("[BatchTools] BuildPrototype OK");
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// 플레이어 스모크 시험(Tools/unity-smoke.ps1)용 Windows64 플레이어 빌드 (7차 1단계). 에디터 시험이 보지 못하는 것
        /// (출시 빌드에서 Shader.Find 가 null 을 주는 것, 컴파일 조건, 셰이더 · 에셋 포함 여부)을 실제 플레이어로 확인하는 첫 단계다.
        /// 명령줄: <c>-smokeOut &lt;폴더&gt;</c> (필수), <c>-smokeDevelopment</c> (개발 빌드. 없으면 출시 구성). 장면은 Game 씬 하나. 실패하면 종료 코드 1.
        /// </summary>
        public static void BuildSmokePlayer()
        {
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                string outDir = null;
                bool development = false;
                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i] == "-smokeOut" && i + 1 < args.Length) outDir = args[i + 1];
                    else if (args[i] == "-smokeDevelopment") development = true;
                }
                if (string.IsNullOrEmpty(outDir)) throw new ArgumentException("-smokeOut <folder> is required");
                Directory.CreateDirectory(outDir);

                var options = new BuildPlayerOptions
                {
                    scenes = new[] { PrototypeBuilder.ScenePath },
                    locationPathName = Path.Combine(outDir, "ProjectMeteorSmoke.exe"),
                    target = BuildTarget.StandaloneWindows64,
                    options = development ? BuildOptions.Development : BuildOptions.None,
                };
                BuildSummary summary = BuildPipeline.BuildPlayer(options).summary;
                Debug.Log("[BatchTools] BuildSmokePlayer " + summary.result + " development=" + development + " errors=" + summary.totalErrors
                    + " warnings=" + summary.totalWarnings + " size=" + summary.totalSize + " time=" + summary.totalTime);
                if (summary.result != BuildResult.Succeeded) EditorApplication.Exit(1);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }
    }
}
