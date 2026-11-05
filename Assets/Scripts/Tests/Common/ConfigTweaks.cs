using System;
using System.Globalization;
using System.Reflection;

namespace ProjectMeteor.Tests
{
    /// <summary>
    /// 시험 전용 설정 덮어쓰기 (9차 7단계 난이도 조정용). 환경 변수 <c>METEOR_TWEAK</c> 의 값 "경로=값;경로=값" 을 설정 복사본에 적용한다 - 에셋은 건드리지 않는다.
    /// 경로는 GameConfig 아래 공개 필드를 '.' 로 이은 것(배열 칸은 [번호]): <c>enemy.archetypes[0].hitPoints=600;nest.populationCaps=2,6,12,20,26;invasion.initialChance=.9</c>.
    /// 값은 숫자 · true/false · 쉼표로 이은 숫자 목록(배열 <b>통째</b> 교체). 모르는 경로 · 변환 실패 · 범위 밖 번호는 <b>예외</b>로 시험을 멈춘다 (조용히 무시해 측정이 기본값으로 도는 것을 막는다).
    /// 실제로 걸린 값은 판 시작 때 텔레메트리가 남기는 설정 JSON(<c>*_config.json</c>)으로 확인한다.
    /// </summary>
    public static class ConfigTweaks
    {
        public const string Variable = "METEOR_TWEAK";

        /// <summary>환경 변수 값 (비어 있으면 null)</summary>
        public static string FromEnvironment()
        {
            string text = Environment.GetEnvironmentVariable(Variable);
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }

        /// <summary>text 의 모든 "경로=값" 을 root 에 적용한다 (맨 앞에서 틀린 항목이 있으면 예외 - 그 앞 항목은 이미 적용돼 있을 수 있으므로 복사본에만 쓴다).</summary>
        public static void Apply(object root, string text)
        {
            if (root == null) throw new ArgumentNullException(nameof(root));
            if (string.IsNullOrWhiteSpace(text)) return;
            foreach (string raw in text.Split(';'))
            {
                string item = raw.Trim();
                if (item.Length == 0) continue;
                int equals = item.IndexOf('=');
                if (equals <= 0 || equals == item.Length - 1) throw new FormatException(Variable + " 항목은 '경로=값' 이어야 한다: '" + item + "'");
                SetPath(root, item.Substring(0, equals).Trim(), item.Substring(equals + 1).Trim());
            }
        }

        static void SetPath(object root, string path, string value)
        {
            string[] parts = path.Split('.');
            object current = root;
            for (int i = 0; i < parts.Length; i++)
            {
                string name = parts[i].Trim();
                int index = -1;
                int open = name.IndexOf('[');
                if (open >= 0)
                {
                    if (!name.EndsWith("]", StringComparison.Ordinal) || !int.TryParse(name.Substring(open + 1, name.Length - open - 2), NumberStyles.Integer, CultureInfo.InvariantCulture, out index) || index < 0)
                        throw new FormatException("배열 번호가 틀렸다: '" + parts[i] + "' (경로 " + path + ")");
                    name = name.Substring(0, open);
                }
                FieldInfo field = current.GetType().GetField(name, BindingFlags.Public | BindingFlags.Instance);
                if (field == null) throw new ArgumentException("공개 필드가 없다: '" + name + "' (" + current.GetType().Name + ", 경로 " + path + ")");
                bool last = i == parts.Length - 1;
                if (index < 0)
                {
                    if (last) { field.SetValue(current, Parse(field.FieldType, value, path)); return; }
                    object next = field.GetValue(current);
                    current = next ?? throw new ArgumentException("중간 값이 null 이다: '" + name + "' (경로 " + path + ")");
                    continue;
                }
                var array = field.GetValue(current) as Array ?? throw new ArgumentException("배열이 아니다: '" + name + "' (경로 " + path + ")");
                if (index >= array.Length) throw new ArgumentOutOfRangeException(path, "배열 길이 " + array.Length + " 밖 번호 " + index);
                if (last) { array.SetValue(Parse(field.FieldType.GetElementType(), value, path), index); return; }
                current = array.GetValue(index) ?? throw new ArgumentException("배열 칸이 null 이다: '" + parts[i] + "' (경로 " + path + ")");
            }
        }

        static object Parse(Type type, string value, string path)
        {
            try
            {
                if (type == typeof(float)) return float.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);
                if (type == typeof(double)) return double.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);
                if (type == typeof(int)) return int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture);
                if (type == typeof(bool)) return bool.Parse(value);
                if (type == typeof(float[])) return ParseList(value, text => float.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture));
                if (type == typeof(int[])) return ParseList(value, text => int.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture));
            }
            catch (FormatException ex) { throw new FormatException("값 '" + value + "' 을 " + type.Name + " 으로 바꿀 수 없다 (경로 " + path + "): " + ex.Message); }
            throw new NotSupportedException("지원하지 않는 형식 " + type.Name + " (경로 " + path + ")");
        }

        static T[] ParseList<T>(string value, Func<string, T> parse)
        {
            string[] items = value.Split(',');
            var result = new T[items.Length];
            for (int i = 0; i < items.Length; i++) result[i] = parse(items[i].Trim());
            return result;
        }
    }
}
