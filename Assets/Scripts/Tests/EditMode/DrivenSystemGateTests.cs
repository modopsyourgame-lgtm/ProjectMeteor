using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 구동기 가드 검사기 (5차 1단계 검토 보강): 시간 배속 구동기(<c>SimulationLoop</c>)가 프레임을 돌리는 동안 기존 시스템의 <c>Update()</c> 가 스스로 또 돌면 그 시스템은 프레임마다 두 번 갱신된다
    /// (구동기 스텝 + 자기 Update). 그 가드(<c>if (SimulationLoop.IsDriving) return;</c>)가 시스템 열세 곳 모두에 남아 있는지 <b>C# 소스</b>를 읽어 확인한다.
    /// 실제 루프 시험(<c>TimeMultiplierPlayTests</c> 의 엔진 루프 비교)은 장면에 있는 시스템만 잡는다 - 이 검사는 장면에 없어도 모든 시스템의 가드가 빠지는 회귀를 잡는다.
    /// 정규식이 주석과 문자열에 속지 않도록 먼저 주석 · 문자열 · 문자 리터럴의 내용을 공백으로 지운 뒤(위치와 줄바꿈은 그대로) <c>void Update()</c> 본문을 중괄호로 잘라 본다. CRLF · LF 모두 같다.
    /// 이 클래스는 Unity 를 모른다 (순수 C#) - 소스 문자열만 받는다.
    /// </summary>
    static class DrivenGateScanner
    {
        /// <summary>구동기가 대신 부르는 시스템 갱신 호출들의 이름 (Update 안에서 가드보다 먼저 나오면 안 된다)</summary>
        public static readonly string[] SimulationCalls = { "Tick", "Advance", "Step", "SimStep", "Evaluate", "Refresh", "UpdateOrbit", "Fall" };

        static readonly Regex UpdateHeader = new Regex(@"\bvoid\s+Update\s*\(\s*\)\s*\{");
        static readonly Regex EarlyReturnGate = new Regex(@"\bif\s*\(\s*SimulationLoop\s*\.\s*IsDriving\s*\)\s*(\{\s*)?return\b");
        static readonly Regex NegatedGate = new Regex(@"\bif\s*\(\s*!\s*SimulationLoop\s*\.\s*IsDriving\s*\)");

        public static string Normalize(string source)
        {
            return source.Replace("\r\n", "\n").Replace('\r', '\n');
        }

        /// <summary>
        /// 주석(<c>//</c> · <c>/* */</c>) · 문자열(<c>"..."</c> · <c>@"..."</c> · <c>$"..."</c>) · 문자(<c>'x'</c>) 리터럴의 내용을 공백으로 바꾼다. 글자 위치와 줄바꿈은 그대로 두어 중괄호 짝 맞추기와 위치 비교가 안전하다.
        /// </summary>
        public static string Strip(string source)
        {
            string s = Normalize(source);
            var sb = new StringBuilder(s.Length);
            int n = s.Length;
            int i = 0;
            while (i < n)
            {
                char c = s[i];
                char next = i + 1 < n ? s[i + 1] : '\0';
                if (c == '/' && next == '/')
                {
                    while (i < n && s[i] != '\n')
                    {
                        sb.Append(' ');
                        i++;
                    }
                }
                else if (c == '/' && next == '*')
                {
                    sb.Append("  ");
                    i += 2;
                    while (i < n && !(s[i] == '*' && i + 1 < n && s[i + 1] == '/'))
                    {
                        sb.Append(s[i] == '\n' ? '\n' : ' ');
                        i++;
                    }
                    if (i < n)
                    {
                        sb.Append("  ");
                        i += 2;
                    }
                }
                else if (c == '"' || ((c == '@' || c == '$') && StartsString(s, i)))
                {
                    // 접두사($ @)를 지나 여는 따옴표까지 공백으로
                    bool verbatim = false;
                    while (i < n && s[i] != '"')
                    {
                        if (s[i] == '@') verbatim = true;
                        sb.Append(' ');
                        i++;
                    }
                    sb.Append(' ');   // 여는 따옴표
                    i++;
                    while (i < n)
                    {
                        if (verbatim)
                        {
                            if (s[i] == '"')
                            {
                                if (i + 1 < n && s[i + 1] == '"')
                                {
                                    sb.Append("  ");
                                    i += 2;
                                    continue;
                                }
                                break;
                            }
                        }
                        else
                        {
                            if (s[i] == '\\' && i + 1 < n)
                            {
                                sb.Append(' ').Append(s[i + 1] == '\n' ? '\n' : ' ');
                                i += 2;
                                continue;
                            }
                            if (s[i] == '"' || s[i] == '\n') break;   // 줄바꿈에서 끝나는 것은 잘못된 소스에 대한 방어
                        }
                        sb.Append(s[i] == '\n' ? '\n' : ' ');
                        i++;
                    }
                    if (i < n && s[i] == '"')
                    {
                        sb.Append(' ');   // 닫는 따옴표
                        i++;
                    }
                }
                else if (c == '\'')
                {
                    sb.Append(' ');
                    i++;
                    while (i < n && s[i] != '\'' && s[i] != '\n')
                    {
                        if (s[i] == '\\' && i + 1 < n)
                        {
                            sb.Append("  ");
                            i += 2;
                            continue;
                        }
                        sb.Append(' ');
                        i++;
                    }
                    if (i < n && s[i] == '\'')
                    {
                        sb.Append(' ');
                        i++;
                    }
                }
                else
                {
                    sb.Append(c);
                    i++;
                }
            }
            return sb.ToString();
        }

        /// <summary>i 에서 시작하는 접두사 열($ @ 의 연속)이 문자열 리터럴의 여는 따옴표로 이어지는가</summary>
        static bool StartsString(string s, int i)
        {
            int k = i;
            while (k < s.Length && (s[k] == '@' || s[k] == '$')) k++;
            return k < s.Length && s[k] == '"' && k - i <= 2;
        }

        /// <summary>open 위치의 '{' 와 짝이 맞는 '}' 의 위치. 없으면 -1</summary>
        public static int MatchingBrace(string text, int open)
        {
            int depth = 0;
            for (int i = open; i < text.Length; i++)
            {
                if (text[i] == '{') depth++;
                else if (text[i] == '}')
                {
                    depth--;
                    if (depth == 0) return i;
                }
            }
            return -1;
        }

        /// <summary>start 에서 시작하는 문장 하나의 끝(제외 위치): 블록이면 짝이 맞는 '}' 다음, 아니면 괄호 · 중괄호 밖의 첫 ';' 다음</summary>
        public static int StatementEnd(string text, int start)
        {
            int i = start;
            while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
            if (i >= text.Length) return text.Length;
            if (text[i] == '{')
            {
                int close = MatchingBrace(text, i);
                return close < 0 ? text.Length : close + 1;
            }
            int paren = 0, brace = 0;
            for (; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '(') paren++;
                else if (c == ')') paren--;
                else if (c == '{') brace++;
                else if (c == '}') brace--;
                else if (c == ';' && paren == 0 && brace == 0) return i + 1;
            }
            return text.Length;
        }

        /// <summary>text 의 index 위치가 중괄호 몇 겹 안에 있는가 (본문 바로 아래 문장이면 0)</summary>
        static int DepthAt(string text, int index)
        {
            int depth = 0;
            for (int i = 0; i < index && i < text.Length; i++)
            {
                if (text[i] == '{') depth++;
                else if (text[i] == '}') depth--;
            }
            return depth;
        }

        /// <summary><c>void Update()</c> 본문(바깥 중괄호 안쪽, 주석 · 문자열은 이미 지워져 있다). 정확히 하나여야 한다 - 없거나 여럿이거나 식 본문(<c>=&gt;</c>)이면 null 과 이유를 돌려준다</summary>
        public static string UpdateBody(string source, out string problem)
        {
            problem = null;
            string stripped = Strip(source);
            MatchCollection matches = UpdateHeader.Matches(stripped);
            if (matches.Count != 1)
            {
                problem = "'void Update() { ... }' 가 " + matches.Count + "개다 (정확히 하나여야 한다. 식 본문 '=>' 로 바뀌었다면 가드를 확인하고 이 검사를 고친다)";
                return null;
            }
            int open = matches[0].Index + matches[0].Length - 1;
            int close = MatchingBrace(stripped, open);
            if (close < 0)
            {
                problem = "Update 본문의 중괄호 짝이 맞지 않는다";
                return null;
            }
            return stripped.Substring(open + 1, close - open - 1);
        }

        /// <summary>본문에서 가장 먼저 나오는 시뮬레이션 호출의 위치 (없으면 -1)와 이름</summary>
        public static int FirstSimulationCall(string body, out string name)
        {
            name = null;
            int best = -1;
            foreach (string call in SimulationCalls)
            {
                Match m = Regex.Match(body, @"\b" + call + @"\s*\(");
                if (m.Success && (best < 0 || m.Index < best))
                {
                    best = m.Index;
                    name = call;
                }
            }
            return best;
        }

        /// <summary>
        /// 흔한 가드: <c>Update</c> 본문 바로 아래(중괄호 안이 아닌 곳)에 <c>if (SimulationLoop.IsDriving) return;</c> 가 있고, 그것이 시스템의 어떤 갱신 호출(<see cref="SimulationCalls"/>)보다 앞서며,
        /// 이 시스템이 부르는 호출 <paramref name="expectedCall"/> 이 실제로 본문에 있다. 문제가 없으면 null, 있으면 이유 한 문장.
        /// </summary>
        public static string CheckEarlyReturnGate(string source, string expectedCall)
        {
            string body = UpdateBody(source, out string problem);
            if (body == null) return problem;

            if (!Regex.IsMatch(body, @"\b" + expectedCall + @"\s*\(")) return "Update 가 " + expectedCall + "(...) 을 부르지 않는다 (호출이 바뀌었으면 가드를 다시 확인하고 이 검사의 호출 이름을 고친다)";
            int call = FirstSimulationCall(body, out string callName);
            Match gate = EarlyReturnGate.Match(body);
            if (!gate.Success) return "Update 에 'if (SimulationLoop.IsDriving) return;' 가드가 없다 (구동기가 도는 프레임에 이 시스템이 " + callName + " 을 한 번 더 부른다)";
            if (DepthAt(body, gate.Index) != 0) return "가드가 다른 블록 안에 있다 (Update 본문 바로 아래에 있어야 모든 경로를 막는다)";
            if (gate.Index > call) return "가드가 " + callName + "(...) 호출보다 뒤에 있다 (먼저 불린 호출은 막지 못한다)";
            return null;
        }

        /// <summary>
        /// 파편 <c>Debris.Update</c>: 낙하(<paramref name="guardedCall"/>)만 <c>if (!SimulationLoop.IsDriving) ...;</c> 로 감싸고 자전 연출(<paramref name="alwaysCall"/>)은 구동 중에도 실제 시간으로 돌아야 한다
        /// (early return 으로 막으면 구동 중 파편이 자전을 멈춘다). 문제가 없으면 null.
        /// </summary>
        public static string CheckGuardsOnlyOneCall(string source, string guardedCall, string alwaysCall)
        {
            string body = UpdateBody(source, out string problem);
            if (body == null) return problem;

            Match gate = NegatedGate.Match(body);
            if (!gate.Success) return "Update 에 'if (!SimulationLoop.IsDriving) " + guardedCall + "(...);' 가드가 없다";
            if (DepthAt(body, gate.Index) != 0) return "가드가 다른 블록 안에 있다";
            int start = gate.Index + gate.Length;
            int end = StatementEnd(body, start);
            string guarded = body.Substring(start, end - start);
            if (!Regex.IsMatch(guarded, @"\b" + guardedCall + @"\s*\(")) return "가드가 " + guardedCall + "(...) 을 감싸지 않는다";
            if (Regex.IsMatch(guarded, @"\b" + alwaysCall + @"\s*\(")) return alwaysCall + "(...) 까지 가드 안에 있다 (구동 중에는 멈춘다)";
            foreach (Match m in Regex.Matches(body, @"\b" + guardedCall + @"\s*\("))
            {
                if (m.Index < start || m.Index >= end) return "가드 밖에도 " + guardedCall + "(...) 호출이 있다 (구동 중에 또 떨어진다)";
            }
            Match always = Regex.Match(body, @"\b" + alwaysCall + @"\s*\(");
            if (!always.Success) return "Update 에 " + alwaysCall + "(...) 연출이 없다 (검사 대상이 바뀌었으면 이 검사를 고친다)";
            if (always.Index < end) return alwaysCall + "(...) 이 가드와 같은 문장이거나 앞에 있다";
            if (Regex.IsMatch(body.Substring(0, always.Index), @"\breturn\b")) return alwaysCall + "(...) 앞에 return 이 있어 구동 중에는 도달하지 못한다";
            return null;
        }

        /// <summary>
        /// <c>GameManager.Update</c>: 맨 앞에서 <c>Sim.BeginFrame()</c> 으로 이 프레임을 구동기가 돌릴지 정하고, 그 뒤에서만 <c>if (!SimulationLoop.IsDriving) AdvancePlayTime(...)</c> 로 게임 시간을 올린다
        /// (구동기가 돌리면 시간도 하위 스텝마다 구동기가 올린다 - 둘 다 올리면 시간이 두 배로 흐른다). 문제가 없으면 null.
        /// </summary>
        public static string CheckPlayTimeGate(string source)
        {
            string body = UpdateBody(source, out string problem);
            if (body == null) return problem;

            Match begin = Regex.Match(body, @"\bSim\s*\.\s*BeginFrame\s*\(");
            if (!begin.Success) return "Update 가 Sim.BeginFrame() 을 부르지 않는다 (구동 여부가 정해지지 않는다)";
            Match gate = NegatedGate.Match(body);
            if (!gate.Success) return "AdvancePlayTime 을 'if (!SimulationLoop.IsDriving)' 로 감싸지 않았다 (구동 중 게임 시간이 두 배로 흐른다)";
            if (DepthAt(body, gate.Index) != 0) return "가드가 다른 블록 안에 있다";
            int start = gate.Index + gate.Length;
            int end = StatementEnd(body, start);
            if (!Regex.IsMatch(body.Substring(start, end - start), @"\bAdvancePlayTime\s*\(")) return "가드가 AdvancePlayTime(...) 을 감싸지 않는다";
            if (begin.Index > gate.Index) return "Sim.BeginFrame() 이 가드보다 뒤에 있다 (IsDriving 이 지난 프레임의 값이다)";
            foreach (Match m in Regex.Matches(body, @"\bAdvancePlayTime\s*\("))
            {
                if (m.Index < start || m.Index >= end) return "가드 밖에도 AdvancePlayTime(...) 호출이 있다";
            }
            return null;
        }
    }

    /// <summary>
    /// 시간 배속 구동기 가드 검사 (5차 1단계 검토 보강). 구동기가 프레임을 돌리는 동안 기존 시스템 열세 곳의 <c>Update()</c> 는 비켜서야 하고 (<c>if (SimulationLoop.IsDriving) return;</c>,
    /// 파편만 낙하를 건너뛰고 자전 연출은 그대로), <c>GameManager.Update</c> 는 <c>Sim.BeginFrame()</c> 으로 구동 여부를 정한 뒤 구동 중이 아닐 때만 게임 시간을 올린다.
    /// 소스 코드를 읽는 정적 검사라 장면에 없는 시스템의 회귀도 잡는다. 검사기가 이빨이 있는지(가드가 없는 소스를 실제로 거부하는지)는 음성 대조군이 지킨다.
    /// </summary>
    public class DrivenSystemGateTests
    {
        static string ReadRuntime(string relativePath)
        {
            string path = Path.Combine(Application.dataPath, "Scripts/Runtime/" + relativePath);
            Assert.IsTrue(File.Exists(path), "소스 파일이 없다 (파일이 옮겨졌으면 이 시험의 경로를 고친다): " + path);
            return File.ReadAllText(path);
        }

        /// <summary>가드(<c>return</c> 형태)를 가져야 하는 열두 시스템과 각자의 갱신 호출 (파편은 따로)</summary>
        public static IEnumerable<TestCaseData> GatedSystems()
        {
            yield return new TestCaseData("Planet/Planet.cs", "Step").SetName("Planet");
            yield return new TestCaseData("Planet/Asteroid.cs", "UpdateOrbit").SetName("Asteroid");
            yield return new TestCaseData("Meteors/WaveManager.cs", "Tick").SetName("WaveManager");
            yield return new TestCaseData("Meteors/Meteor.cs", "Advance").SetName("Meteor");
            yield return new TestCaseData("Meteors/DetectionSystem.cs", "Refresh").SetName("DetectionSystem");
            yield return new TestCaseData("Buildings/TransmissionSystem.cs", "Evaluate").SetName("TransmissionSystem");
            yield return new TestCaseData("Buildings/Turret.cs", "Tick").SetName("Turret");
            yield return new TestCaseData("Buildings/Laser.cs", "Tick").SetName("Laser");
            yield return new TestCaseData("Buildings/MissileLauncher.cs", "Tick").SetName("MissileLauncher");
            yield return new TestCaseData("Buildings/NukeSilo.cs", "Tick").SetName("NukeSilo");
            yield return new TestCaseData("Buildings/Missile.cs", "Step").SetName("Missile");
            yield return new TestCaseData("Buildings/ShieldGenerator.cs", "Tick").SetName("ShieldGenerator");
            yield return new TestCaseData("Resources/ResourceField.cs", "SimStep").SetName("ResourceField");
            yield return new TestCaseData("Player/PlayerHealth.cs", "SimStep").SetName("PlayerHealth");
            yield return new TestCaseData("Enemies/SurfaceMover.cs", "SimStep").SetName("SurfaceMover");
        }

        [TestCaseSource(nameof(GatedSystems))]
        public void TheUpdateOfEveryGatedSystem_ReturnsWhileTheDriverDrives_BeforeItsFirstSimulationCall(string file, string call)
        {
            string problem = DrivenGateScanner.CheckEarlyReturnGate(ReadRuntime(file), call);
            Assert.IsNull(problem, file + ": " + problem);
        }

        [Test]
        public void TheDebrisUpdate_SkipsOnlyTheFall_AndKeepsSpinningWhileTheDriverDrives()
        {
            string problem = DrivenGateScanner.CheckGuardsOnlyOneCall(ReadRuntime("Meteors/Debris.cs"), "Fall", "Rotate");
            Assert.IsNull(problem, "Debris.cs: " + problem);
        }

        [Test]
        public void TheGameManagerUpdate_BeginsTheFrame_AndAdvancesPlayTimeOnlyWhenTheDriverIsNotDriving()
        {
            string problem = DrivenGateScanner.CheckPlayTimeGate(ReadRuntime("Game/GameManager.cs"));
            Assert.IsNull(problem, "GameManager.cs: " + problem);
        }

        [Test]
        public void TheListCoversTheOriginalThirteen_AndAllThreeNewAutonomousSystems()
        {
            var seen = new HashSet<string>();
            foreach (TestCaseData data in GatedSystems()) seen.Add((string)data.Arguments[0]);
            Assert.AreEqual(15, seen.Count, "기존12 + 자원/부활/이동3 (+ 파편 별도)");
            Assert.IsTrue(seen.Contains("Planet/Planet.cs") && seen.Contains("Buildings/NukeSilo.cs") && seen.Contains("Buildings/ShieldGenerator.cs"));
            Assert.IsTrue(seen.Contains("Resources/ResourceField.cs") && seen.Contains("Player/PlayerHealth.cs") && seen.Contains("Enemies/SurfaceMover.cs"));
        }

        // ── 검사기 자체: 음성 대조군 (이빨이 있는지) ─────────────────

        const string GoodSystem = @"
using UnityEngine;
namespace Demo
{
    public sealed class FakeSystem : MonoBehaviour
    {
        // 주석에도 Tick( 이 나온다 - 주석은 무시해야 한다. if (SimulationLoop.IsDriving) return; 도 마찬가지
        void Update()
        {
            if (SimulationLoop.IsDriving) return; // 5차 1단계: 구동기가 대신 부른다
            Tick(Time.deltaTime);
        }

        public void Tick(float dt)
        {
            Advance(dt);
        }

        void Advance(float dt) { }
    }
}";

        const string NoGate = @"
public sealed class FakeSystem
{
    void Update()
    {
        Tick(Time.deltaTime);
    }
    public void Tick(float dt) { }
}";

        const string GateAfterTheCall = @"
public sealed class FakeSystem
{
    void Update()
    {
        Tick(Time.deltaTime);
        if (SimulationLoop.IsDriving) return;
    }
    public void Tick(float dt) { }
}";

        const string GateOnlyInAComment = @"
public sealed class FakeSystem
{
    void Update()
    {
        // if (SimulationLoop.IsDriving) return;
        /* if (SimulationLoop.IsDriving) return; */
        Tick(Time.deltaTime);
    }
    public void Tick(float dt) { }
}";

        const string GateOnlyInAString = @"
public sealed class FakeSystem
{
    void Update()
    {
        string note = ""if (SimulationLoop.IsDriving) return;"";
        Tick(Time.deltaTime);
    }
    public void Tick(float dt) { }
}";

        const string GateWithoutReturn = @"
public sealed class FakeSystem
{
    void Update()
    {
        if (SimulationLoop.IsDriving) { Log(); }
        Tick(Time.deltaTime);
    }
    public void Tick(float dt) { }
}";

        const string GateInsideAnotherBlock = @"
public sealed class FakeSystem
{
    void Update()
    {
        if (Enabled)
        {
            if (SimulationLoop.IsDriving) return;
        }
        Tick(Time.deltaTime);
    }
    public void Tick(float dt) { }
}";

        const string GateInTheWrongMethod = @"
public sealed class FakeSystem
{
    void LateUpdate()
    {
        if (SimulationLoop.IsDriving) return;
    }
    void Update()
    {
        Tick(Time.deltaTime);
    }
    public void Tick(float dt) { }
}";

        const string ExpressionBodiedUpdate = @"
public sealed class FakeSystem
{
    void Update() => Tick(Time.deltaTime);
    public void Tick(float dt) { }
}";

        const string GoodDebris = @"
public sealed class FakeDebris
{
    void Update()
    {
        if (!SimulationLoop.IsDriving) Fall(Time.deltaTime); // 낙하만 건너뛴다
        if (fx != null) transform.Rotate(spinAxis, fx.debrisSpinDeg * Time.deltaTime, Space.World);
    }
    public void Fall(float dt) { }
}";

        const string DebrisFallNotGuarded = @"
public sealed class FakeDebris
{
    void Update()
    {
        Fall(Time.deltaTime);
        if (fx != null) transform.Rotate(spinAxis, fx.debrisSpinDeg * Time.deltaTime, Space.World);
    }
    public void Fall(float dt) { }
}";

        const string DebrisSpinGuardedToo = @"
public sealed class FakeDebris
{
    void Update()
    {
        if (!SimulationLoop.IsDriving)
        {
            Fall(Time.deltaTime);
            transform.Rotate(spinAxis, 90f * Time.deltaTime, Space.World);
        }
    }
    public void Fall(float dt) { }
}";

        const string DebrisEarlyReturnFreezesTheSpin = @"
public sealed class FakeDebris
{
    void Update()
    {
        if (SimulationLoop.IsDriving) return;
        Fall(Time.deltaTime);
        transform.Rotate(spinAxis, 90f * Time.deltaTime, Space.World);
    }
    public void Fall(float dt) { }
}";

        const string GoodManager = @"
public sealed class FakeManager
{
    void Update()
    {
        if (Sim != null) Sim.BeginFrame();
        if (!SimulationLoop.IsDriving) AdvancePlayTime(Time.deltaTime);
        if (Settings != null && Settings.HandleInput()) return;
    }
    public void AdvancePlayTime(float dt) { }
}";

        const string ManagerAdvancesAlways = @"
public sealed class FakeManager
{
    void Update()
    {
        if (Sim != null) Sim.BeginFrame();
        AdvancePlayTime(Time.deltaTime);
    }
    public void AdvancePlayTime(float dt) { }
}";

        const string ManagerWithoutBeginFrame = @"
public sealed class FakeManager
{
    void Update()
    {
        if (!SimulationLoop.IsDriving) AdvancePlayTime(Time.deltaTime);
    }
    public void AdvancePlayTime(float dt) { }
}";

        const string ManagerBeginsTooLate = @"
public sealed class FakeManager
{
    void Update()
    {
        if (!SimulationLoop.IsDriving) AdvancePlayTime(Time.deltaTime);
        if (Sim != null) Sim.BeginFrame();
    }
    public void AdvancePlayTime(float dt) { }
}";

        const string ManagerAdvancesAgainOutsideTheGate = @"
public sealed class FakeManager
{
    void Update()
    {
        if (Sim != null) Sim.BeginFrame();
        if (!SimulationLoop.IsDriving) AdvancePlayTime(Time.deltaTime);
        AdvancePlayTime(0.1f);
    }
    public void AdvancePlayTime(float dt) { }
}";

        /// <summary>줄바꿈을 CRLF 로 (이 파일 자체의 줄바꿈과 무관하게 먼저 LF 로 맞춘 뒤 바꾼다)</summary>
        static string Crlf(string s)
        {
            return DrivenGateScanner.Normalize(s).Replace("\n", "\r\n");
        }

        /// <summary>줄바꿈을 낱개 CR 로</summary>
        static string Cr(string s)
        {
            return DrivenGateScanner.Normalize(s).Replace('\n', '\r');
        }

        static void AssertViolation(string problem, string what)
        {
            Assert.IsNotNull(problem, "검사기가 이 위반을 놓쳤다 (이빨이 없다): " + what);
            Assert.IsNotEmpty(problem, what);
        }

        [Test]
        public void TheScanner_AcceptsAGatedSystem_AndRejectsEveryKindOfMissingOrMisplacedGate()
        {
            // 양성 대조군: 올바른 소스는 통과한다 (아래 거부가 엉뚱한 이유로 나오지 않았음을 보인다)
            Assert.IsNull(DrivenGateScanner.CheckEarlyReturnGate(GoodSystem, "Tick"), "구성: 올바른 소스");

            // 음성 대조군: 가드가 없다 / 호출 뒤에 있다 / 주석 · 문자열에만 있다 / return 하지 않는다 / 다른 블록 안에 있다 / 다른 메서드에 있다 / 식 본문이라 볼 수 없다
            AssertViolation(DrivenGateScanner.CheckEarlyReturnGate(NoGate, "Tick"), "가드가 아예 없다");
            AssertViolation(DrivenGateScanner.CheckEarlyReturnGate(GateAfterTheCall, "Tick"), "가드가 호출보다 뒤에 있다");
            AssertViolation(DrivenGateScanner.CheckEarlyReturnGate(GateOnlyInAComment, "Tick"), "가드가 주석에만 있다");
            AssertViolation(DrivenGateScanner.CheckEarlyReturnGate(GateOnlyInAString, "Tick"), "가드가 문자열에만 있다");
            AssertViolation(DrivenGateScanner.CheckEarlyReturnGate(GateWithoutReturn, "Tick"), "가드가 return 하지 않는다");
            AssertViolation(DrivenGateScanner.CheckEarlyReturnGate(GateInsideAnotherBlock, "Tick"), "가드가 다른 블록 안에 있다");
            AssertViolation(DrivenGateScanner.CheckEarlyReturnGate(GateInTheWrongMethod, "Tick"), "가드가 LateUpdate 에 있다");
            AssertViolation(DrivenGateScanner.CheckEarlyReturnGate(ExpressionBodiedUpdate, "Tick"), "Update 가 식 본문이다");
            AssertViolation(DrivenGateScanner.CheckEarlyReturnGate(GoodSystem, "Evaluate"), "기대한 호출 이름이 본문에 없다");
        }

        [Test]
        public void TheScanner_ChecksTheDebrisRule_TheFallIsGuardedButTheSpinIsNot()
        {
            Assert.IsNull(DrivenGateScanner.CheckGuardsOnlyOneCall(GoodDebris, "Fall", "Rotate"), "구성: 올바른 파편 Update");
            AssertViolation(DrivenGateScanner.CheckGuardsOnlyOneCall(DebrisFallNotGuarded, "Fall", "Rotate"), "낙하가 가드되지 않았다");
            AssertViolation(DrivenGateScanner.CheckGuardsOnlyOneCall(DebrisSpinGuardedToo, "Fall", "Rotate"), "자전 연출까지 가드 안에 있다");
            AssertViolation(DrivenGateScanner.CheckGuardsOnlyOneCall(DebrisEarlyReturnFreezesTheSpin, "Fall", "Rotate"), "early return 이 자전 연출을 멈춘다");
            AssertViolation(DrivenGateScanner.CheckGuardsOnlyOneCall(NoGate, "Fall", "Rotate"), "가드가 없다");
        }

        [Test]
        public void TheScanner_ChecksTheGameManagerRule_BeginFrameFirst_ThenAdvancePlayTimeOnlyWhenNotDriving()
        {
            Assert.IsNull(DrivenGateScanner.CheckPlayTimeGate(GoodManager), "구성: 올바른 GameManager.Update");
            AssertViolation(DrivenGateScanner.CheckPlayTimeGate(ManagerAdvancesAlways), "AdvancePlayTime 이 가드되지 않았다");
            AssertViolation(DrivenGateScanner.CheckPlayTimeGate(ManagerWithoutBeginFrame), "BeginFrame 호출이 없다");
            AssertViolation(DrivenGateScanner.CheckPlayTimeGate(ManagerBeginsTooLate), "BeginFrame 이 가드보다 뒤에 있다");
            AssertViolation(DrivenGateScanner.CheckPlayTimeGate(ManagerAdvancesAgainOutsideTheGate), "가드 밖에 AdvancePlayTime 이 또 있다");
        }

        [Test]
        public void TheScanner_ToleratesCrlfAndLf_AndIgnoresBracesInsideStringsAndComments()
        {
            // CRLF · 낱개 CR 이어도 결과가 같다
            Assert.IsNull(DrivenGateScanner.CheckEarlyReturnGate(Crlf(GoodSystem), "Tick"), "CRLF 소스");
            Assert.IsNull(DrivenGateScanner.CheckEarlyReturnGate(Cr(GoodSystem), "Tick"), "낱개 CR 소스");
            AssertViolation(DrivenGateScanner.CheckEarlyReturnGate(Crlf(NoGate), "Tick"), "CRLF 인 가드 없는 소스");
            AssertViolation(DrivenGateScanner.CheckEarlyReturnGate(Crlf(GateOnlyInAComment), "Tick"), "CRLF 인 주석 속 가드");
            Assert.IsNull(DrivenGateScanner.CheckGuardsOnlyOneCall(Crlf(GoodDebris), "Fall", "Rotate"), "CRLF 파편");
            Assert.IsNull(DrivenGateScanner.CheckPlayTimeGate(Crlf(GoodManager)), "CRLF 매니저");

            // 문자열 · 주석 · 문자 리터럴 속 중괄호가 본문 경계를 흩뜨리지 않는다
            const string tricky = @"
public sealed class FakeSystem
{
    void Update()
    {
        string a = ""}{ } Tick("";
        char brace = '}';
        string path = @""C:\{x}\"";
        string hole = $""{{ {a} }}"";
        // } 주석 속 중괄호
        /* { 블록 주석
           속 중괄호 } */
        if (SimulationLoop.IsDriving) return;
        Tick(Time.deltaTime);
    }
    public void Tick(float dt) { }
}";
            Assert.IsNull(DrivenGateScanner.CheckEarlyReturnGate(tricky, "Tick"), "문자열 · 주석 · 문자 속 중괄호가 있는 올바른 소스");
            string stripped = DrivenGateScanner.Strip(tricky);
            Assert.AreEqual(tricky.Replace("\r\n", "\n").Length, stripped.Length, "지운 소스는 글자 위치가 그대로다");
            StringAssert.DoesNotContain("}{ }", stripped, "문자열 내용은 지워졌다");
            StringAssert.Contains("if (SimulationLoop.IsDriving) return;", stripped, "코드는 남았다");
        }
    }
}
