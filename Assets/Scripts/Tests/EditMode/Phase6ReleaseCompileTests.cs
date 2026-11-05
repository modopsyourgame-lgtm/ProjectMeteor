using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build.Player;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 출시 / 개발 두 구성의 플레이어 스크립트를 실제로 컴파일하고, 구성에 따라 답이 갈려야 하는 것만 견준다.
    /// 6차에는 출시 어셈블리만 보았고 단언 넷 중 셋(IsAvailable(null), IsDriving, CosmeticFxMuted)이 개발 구성에서도 false 라서 컴파일 조건이 깨져도 통과했다 (6차 독립 검사 M1).
    /// 7차 1단계부터는 같은 질문을 두 구성에 던져 답이 서로 다른지를 본다. 개발 구성이 양성 대조다: 이 시험이 구성 차이를 볼 수 있다는 증거.
    /// 컴파일만 하는 시험이므로 실제로 띄운 플레이어는 Tools/unity-smoke.ps1 이 확인한다.
    /// </summary>
    public sealed class Phase6ReleaseCompileTests
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        static Assembly CompileRuntime(ScriptCompilationOptions options, string folder)
        {
            string output = Path.GetFullPath("TestResults/" + folder);
            Directory.CreateDirectory(output);
            var settings = new ScriptCompilationSettings
            {
                target = BuildTarget.StandaloneWindows64,
                group = BuildTargetGroup.Standalone,
                options = options
            };
            ScriptCompilationResult result = PlayerBuildInterface.CompilePlayerScripts(settings, output);
            Assert.IsNotNull(result.assemblies);
            string runtime = null;
            foreach (string path in result.assemblies)
                if (Path.GetFileName(path) == "Meteor.Runtime.dll") runtime = path;
            Assert.IsNotNull(runtime, "the actual runtime assembly must be part of the " + options + " Player compilation");
            if (!File.Exists(runtime)) runtime = Path.Combine(output, Path.GetFileName(runtime));
            Assert.IsTrue(File.Exists(runtime));
            // Byte loading creates a distinct assembly; do not resolve the Editor assembly with the same name.
            Assembly loaded = Assembly.Load(File.ReadAllBytes(runtime));
            Assert.AreNotSame(typeof(DevTools).Assembly, loaded);
            return loaded;
        }

        static bool CompiledIn(Type devTools) => (bool)devTools.GetProperty("CompiledIn").GetValue(null);

        static bool IsAvailableFor(Type devTools, bool settingEnabled) => (bool)devTools.GetMethod("IsAvailableFor").Invoke(null, new object[] { settingEnabled });

        static int IlSize(Type type, string method)
        {
            MethodInfo m = type.GetMethod(method, Any);
            Assert.IsNotNull(m, type.Name + "." + method + " must exist in both configurations (only its body differs)");
            MethodBody body = m.GetMethodBody();
            Assert.IsNotNull(body);
            return body.GetILAsByteArray().Length;
        }

        [Test, Timeout(900000)]
        public void ReleaseAndDevelopmentPlayerScripts_CompileAndDifferWhereTheyMust()
        {
            Assembly release = CompileRuntime(ScriptCompilationOptions.None, "phase6_release_scripts");
            Assembly dev = CompileRuntime(ScriptCompilationOptions.DevelopmentBuild, "phase7_development_scripts");
            Assert.AreNotSame(release, dev, "the two configurations must be two separately loaded assemblies");
            Type releaseTools = release.GetType("ProjectMeteor.DevTools", true), devTools = dev.GetType("ProjectMeteor.DevTools", true);

            // Positive control first: the development configuration does have the dev tools. A compile that ignored the options would fail here, not slip through.
            Assert.IsTrue(CompiledIn(devTools), "development configuration: DevTools.CompiledIn");
            Assert.IsTrue(IsAvailableFor(devTools, true), "development configuration: a switched-on setting gives dev tools");
            Assert.IsFalse(IsAvailableFor(devTools, false), "development configuration: the setting still turns them off");

            // Release: the same questions have the opposite answer.
            Assert.IsFalse(CompiledIn(releaseTools), "release configuration: DevTools.CompiledIn");
            Assert.IsFalse(IsAvailableFor(releaseTools, true), "release configuration: a setting that asks for dev tools must still get none");
            Assert.IsFalse(IsAvailableFor(releaseTools, false));

            foreach (Type tools in new[] { devTools, releaseTools })
            {
                MethodInfo grid = tools.GetMethod("PlanetGridEnabledFor");
                Assert.IsNotNull(grid);
                foreach (bool enabled in new[] { false, true })
                foreach (bool requested in new[] { false, true })
                    Assert.AreEqual(tools == devTools && enabled && requested,
                        grid.Invoke(null, new object[] { enabled, requested }),
                        $"compiled planet grid: development={tools == devTools}, master={enabled}, request={requested}");
            }

            // The time-scale driver itself. In release its per-frame Update and the bodies of BeginFrame / RunFrame / Step / the two static probes are compiled out.
            Type releaseLoop = release.GetType("ProjectMeteor.SimulationLoop", true), devLoop = dev.GetType("ProjectMeteor.SimulationLoop", true);
            Assert.IsNotNull(devLoop.GetMethod("Update", Any), "development configuration: SimulationLoop.Update (the driver) exists");
            Assert.IsNull(releaseLoop.GetMethod("Update", Any), "release configuration: SimulationLoop.Update must not exist");
            foreach (string method in new[] { "BeginFrame", "RunFrame", "Step", "Register", "get_IsDriving", "get_CosmeticFxMuted" })
            {
                int releaseSize = IlSize(releaseLoop, method), devSize = IlSize(devLoop, method);
                Assert.Less(releaseSize, 16, "release " + method + " body is a stub (" + releaseSize + " bytes of IL)");
                Assert.Greater(devSize, 4 * releaseSize, "development " + method + " carries the real body (" + devSize + " vs " + releaseSize + " bytes of IL)");
            }

            // 9차 2단계 샌드박스(F7): 패널의 입력 처리 · 열기 · 줄 세운 운석 생성은 출시에서 빈 몸통이다 (GameManager 는 개발 도구가 컴파일됐을 때만 패널 컴포넌트를 만든다). 개발 구성에는 진짜 몸통이 있다 (양성 대조).
            Type releasePanel = release.GetType("ProjectMeteor.SandboxPanel", true), devPanel = dev.GetType("ProjectMeteor.SandboxPanel", true);
            foreach (string method in new[] { "HandleInput", "Open", "LateUpdate" })
            {
                int releaseSize = IlSize(releasePanel, method), devSize = IlSize(devPanel, method);
                Assert.Less(releaseSize, 16, "release SandboxPanel." + method + " body is a stub (" + releaseSize + " bytes of IL)");
                Assert.Greater(devSize, 4 * releaseSize, "development SandboxPanel." + method + " carries the real body (" + devSize + " vs " + releaseSize + " bytes of IL)");
            }

            Metric.Log("[P6RELEASE] actual StandaloneWindows64 scripts compiled twice (options=None and options=DevelopmentBuild) and loaded as separate runtime assemblies; "
                + "DevTools.CompiledIn/IsAvailableFor(true) release=false/false development=true/true; SimulationLoop.Update absent in release, present in development; "
                + "BeginFrame/RunFrame/Step/Register/IsDriving/CosmeticFxMuted bodies are stubs in release; this is script compilation, the launched player is Tools/unity-smoke.ps1");
        }
    }
}
