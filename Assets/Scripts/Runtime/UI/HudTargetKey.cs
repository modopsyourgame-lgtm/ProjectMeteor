using System;
using System.Globalization;

namespace ProjectMeteor
{
    /// <summary>
    /// 조준 패널에 표시되는 값만 비교하는 재사용 키. 숫자를 기존 문구와 같은 포맷으로 버퍼에 직접 쓴다.
    /// float 반올림 경계·NaN·Infinity도 ToString과 같으며 문자열/boxing/해시 충돌 없이 비교한다.
    /// 버퍼는 긴 사용자 천체 이름 등이 처음 등장했을 때만 자란다.
    /// </summary>
    public sealed class HudTargetKey
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        char[] current = new char[512], previous = new char[512];
        int length, previousLength;
        bool valid;

        public void Begin() => length = 0;
        public void Invalidate() => valid = false;

        void Ensure(int remaining)
        {
            if (current.Length - length >= remaining) return;
            Array.Resize(ref current, Math.Max(current.Length * 2, length + remaining));
        }

        void EndToken(int written)
        {
            length += written;
            Ensure(1);
            current[length++] = '|';
        }

        public void Add(bool value)
        {
            Ensure(2);
            current[length++] = value ? 'T' : 'F';
            current[length++] = '|';
        }

        public void Add(int value)
        {
            Ensure(16);
            value.TryFormat(current.AsSpan(length), out int written, default, Inv);
            EndToken(written);
        }

        public void Add(float value, string format = "0.#")
        {
            Ensure(64);
            int count;
            while (!value.TryFormat(current.AsSpan(length), out count, format.AsSpan(), Inv)) Ensure(current.Length + 1);
            EndToken(count);
        }

        public void Add(double value, string format)
        {
            Ensure(64);
            int count;
            while (!value.TryFormat(current.AsSpan(length), out count, format.AsSpan(), Inv)) Ensure(current.Length + 1);
            EndToken(count);
        }

        public void Add(string value)
        {
            Add(value != null ? value.Length : -1);
            if (value == null) return;
            Ensure(value.Length + 1);
            value.AsSpan().CopyTo(current.AsSpan(length));
            EndToken(value.Length);
        }

        /// <summary>직전 키와 다른가. 다르면 현재 버퍼를 직전 키로 저장한다.</summary>
        public bool Changed()
        {
            bool same = valid && length == previousLength;
            for (int i = 0; same && i < length; i++) same = current[i] == previous[i];
            if (same) return false;
            char[] swap = previous;
            previous = current;
            current = swap;
            previousLength = length;
            valid = true;
            return true;
        }
    }
}
