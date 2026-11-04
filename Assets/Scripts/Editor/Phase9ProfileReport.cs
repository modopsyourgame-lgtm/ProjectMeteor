using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditorInternal;

namespace ProjectMeteor.EditorTools
{
    /// <summary>
    /// 프로파일러 이진 기록(.raw)을 읽어 메인 스레드의 표본 이름별 프레임당 시간을 표로 만든다 (9차 1단계 성능 회귀 진단).
    /// 사용: Unity -batchmode -quit -projectPath ... -executeMethod ProjectMeteor.EditorTools.Phase9ProfileReport.Run -rawFile 입력.raw -reportOut 출력.txt [-topCount 80]
    /// 게임 동작과 무관한 읽기 전용 도구다.
    /// </summary>
    public static class Phase9ProfileReport
    {
        sealed class Row { public double Inclusive, Self, Max; public int Calls; }

        public static void Run()
        {
            string[] args = Environment.GetCommandLineArgs();
            string raw = Arg(args, "-rawFile"), output = Arg(args, "-reportOut");
            int top = int.TryParse(Arg(args, "-topCount"), out int parsed) ? parsed : 80;
            if (string.IsNullOrEmpty(raw) || string.IsNullOrEmpty(output)) { Console.WriteLine("[P9REPORT] -rawFile and -reportOut are required"); EditorApplication.Exit(2); return; }
            try
            {
                Report(raw, output, top);
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Console.WriteLine("[P9REPORT] failed: " + e);
                EditorApplication.Exit(1);
            }
        }

        static string Arg(string[] args, string name)
        {
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == name) return args[i + 1];
            return null;
        }

        static void Report(string raw, string output, int top)
        {
            if (!ProfilerDriver.LoadProfile(raw, false)) throw new IOException("LoadProfile failed: " + raw);
            int first = ProfilerDriver.firstFrameIndex, last = ProfilerDriver.lastFrameIndex;
            var rows = new Dictionary<string, Row>();
            var perFrame = new List<double>();
            string threadName = "";
            int frames = 0;
            for (int f = first; f <= last; f++)
            {
                using (RawFrameDataView view = ProfilerDriver.GetRawFrameDataView(f, 0))
                {
                    if (view == null || !view.valid) continue;
                    threadName = view.threadName;
                    frames++;
                    perFrame.Add(view.frameTimeMs);
                    int n = view.sampleCount;
                    for (int i = 0; i < n; i++)
                    {
                        double inclusive = view.GetSampleTimeMs(i);
                        int descendants = view.GetSampleChildrenCount(i);
                        double childSum = 0;
                        int j = i + 1, end = i + 1 + descendants;
                        while (j < end && j < n) { childSum += view.GetSampleTimeMs(j); j += view.GetSampleChildrenCount(j) + 1; }
                        string name = view.GetSampleName(i);
                        if (!rows.TryGetValue(name, out Row row)) { row = new Row(); rows.Add(name, row); }
                        row.Inclusive += inclusive; row.Self += Math.Max(0, inclusive - childSum); row.Calls++;
                        if (inclusive > row.Max) row.Max = inclusive;
                    }
                }
            }
            if (frames == 0) throw new InvalidOperationException("no frames in " + raw + " (first=" + first + " last=" + last + ")");
            var text = new StringBuilder();
            double meanFrame = 0; foreach (double v in perFrame) meanFrame += v; meanFrame /= perFrame.Count;
            text.Append("raw=").Append(raw).Append(" thread=").Append(threadName).Append(" frames=").Append(frames)
                .Append(" meanFrameMs=").Append(meanFrame.ToString("F3", CultureInfo.InvariantCulture)).Append('\n');
            var list = new List<KeyValuePair<string, Row>>(rows);
            list.Sort((a, b) => b.Value.Inclusive.CompareTo(a.Value.Inclusive));
            text.Append("== inclusive ms/frame (calls/frame, max single ms)\n");
            for (int i = 0; i < list.Count && i < top; i++) Line(text, list[i], frames);
            list.Sort((a, b) => b.Value.Self.CompareTo(a.Value.Self));
            text.Append("== self ms/frame\n");
            for (int i = 0; i < list.Count && i < top; i++) Line(text, list[i], frames, true);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
            File.WriteAllText(output, text.ToString(), new UTF8Encoding(false));
            Console.WriteLine("[P9REPORT] wrote " + output + " frames=" + frames);
        }

        static void Line(StringBuilder text, KeyValuePair<string, Row> item, int frames, bool self = false)
        {
            Row r = item.Value;
            text.Append((self ? r.Self : r.Inclusive) / frames > 0 ? ((self ? r.Self : r.Inclusive) / frames).ToString("F4", CultureInfo.InvariantCulture) : "0.0000")
                .Append("  calls/frame=").Append((r.Calls / (double)frames).ToString("F2", CultureInfo.InvariantCulture))
                .Append("  max=").Append(r.Max.ToString("F3", CultureInfo.InvariantCulture)).Append("  ").Append(item.Key).Append('\n');
        }
    }
}
