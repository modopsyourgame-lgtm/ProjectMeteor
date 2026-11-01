using System;

namespace ProjectMeteor
{
    /// <summary>큐브 면 반복 격자의 명목 주기와 전체 비영점 support 폭을 계산하는 순수 규칙.</summary>
    public static class PlanetGridMath
    {
        public const int TextureSize = 512;

        static bool PositiveFinite(float value) => value > 0f && !float.IsInfinity(value);

        /// <summary>기존 ApplyTiling의 float 나눗셈/짝수 반올림과 같은 면당 반복 수. 손상된 입력은 한 번 반복한다.</summary>
        public static int RepeatCount(float radius, float spacing)
        {
            if (!PositiveFinite(radius) || !PositiveFinite(spacing)) return 1;
            float ratio = (float)(Math.PI * .5 * radius / spacing);
            if (ratio >= int.MaxValue) return int.MaxValue;
            return Math.Max(1, (int)Math.Round(ratio, MidpointRounding.ToEven));
        }

        /// <summary>면 호 길이를 정수 반복 수로 나눈 명목 미터 주기. 유효하지 않은 반지름은 0이다.</summary>
        public static double PeriodMeters(float radius, float spacing)
            => PositiveFinite(radius) ? Math.PI * .5 * radius / RepeatCount(radius, spacing) : 0;

        /// <summary>fullWidth는 반복 경계를 가로지른 전체 support 폭이다. 0/음수/NaN/무한대 폭은 선을 끈다.</summary>
        public static double HalfWidthPixels(float radius, float spacing, float fullWidth)
        {
            if (!PositiveFinite(fullWidth)) return 0;
            double period = PeriodMeters(radius, spacing);
            return period > 0 ? fullWidth / period * TextureSize * .5 : 0;
        }

        /// <summary>반폭의 1/3까지 최대 세기, 나머지 2/3은 cubic smoothstep으로 support 경계의 0에 도달한다.</summary>
        public static float Intensity(double edgeDistancePx, double halfWidthPx)
        {
            if (!(halfWidthPx > 0) || double.IsInfinity(halfWidthPx)
                || !(edgeDistancePx >= 0) || double.IsInfinity(edgeDistancePx)) return 0;
            if (edgeDistancePx >= halfWidthPx) return 0;
            double core = halfWidthPx / 3;
            if (edgeDistancePx <= core) return 1;
            double t = (edgeDistancePx - core) / (halfWidthPx - core);
            return (float)(1 - t * t * (3 - 2 * t));
        }

        /// <summary>픽셀 중심과 가장 가까운 repeat 경계의 거리. 타일 양쪽에 대칭인 같은 선을 만든다.</summary>
        public static float PixelIntensity(int x, int y, double halfWidthPx)
        {
            if (x < 0 || x >= TextureSize || y < 0 || y >= TextureSize) return 0;
            double dx = Math.Min(x + .5, TextureSize - x - .5);
            double dy = Math.Min(y + .5, TextureSize - y - .5);
            return Intensity(Math.Min(dx, dy), halfWidthPx);
        }
    }
}
