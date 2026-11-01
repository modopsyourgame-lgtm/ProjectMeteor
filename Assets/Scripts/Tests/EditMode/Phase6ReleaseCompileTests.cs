using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build.Player;

namespace ProjectMeteor.Tests
{
    public sealed class Phase6ReleaseCompileTests
    {
        [Test, Timeout(300000)]
        public void NonDevelopmentPlayerScripts_CompileAndHaveNoEnabledDevTools()
        {
            string output = Path.GetFullPath("TestResults/phase6_release_scripts");
            Directory.CreateDirectory(output);
            var settings = new ScriptCompilationSettings
            {
                target = BuildTarget.StandaloneWindows64,
                group = BuildTargetGroup.Standalone,
                options = ScriptCompilationOptions.None
            };
            ScriptCompilationResult result = PlayerBuildInterface.CompilePlayerScripts(settings, output);
            Assert.IsNotNull(result.assemblies);
            string runtime = null;
            foreach (string path in result.assemblies)
                if (Path.GetFileName(path) == "Meteor.Runtime.dll") runtime = path;
            Assert.IsNotNull(runtime, "the actual runtime assembly must be part of the non-Development Player compilation");
            if (!File.Exists(runtime)) runtime = Path.Combine(output, Path.GetFileName(runtime));
            Assert.IsTrue(File.Exists(runtime));
            // Byte loading creates a distinct assembly; do not resolve the Editor assembly with the same name.
            Assembly release = Assembly.Load(File.ReadAllBytes(runtime));
            Assert.AreNotSame(typeof(DevTools).Assembly, release);
            Type dev = release.GetType("ProjectMeteor.DevTools", true);
            Assert.IsFalse((bool)dev.GetProperty("CompiledIn").GetValue(null));
            Assert.IsFalse((bool)dev.GetMethod("IsAvailable").Invoke(null, new object[] { null }));
            Type loop = release.GetType("ProjectMeteor.SimulationLoop", true);
            Assert.IsFalse((bool)loop.GetProperty("IsDriving").GetValue(null));
            Assert.IsFalse((bool)loop.GetProperty("CosmeticFxMuted").GetValue(null));
            Metric.Log("[P6RELEASE] actual StandaloneWindows64 scripts compiled with options=None; separate runtime assembly CompiledIn/Available/IsDriving/CosmeticFxMuted false; this is script compilation, not a launched standalone player");
        }
    }
}
