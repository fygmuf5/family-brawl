using System.Collections.Generic;
using UnityEngine;

namespace ApexStrike
{
    /// <summary>天氣圖示 (程式繪製，不依賴字型是否支援 emoji)。</summary>
    public static class WeatherIcons
    {
        const int N = 64;
        static readonly Dictionary<int, Texture2D> cache = new Dictionary<int, Texture2D>();

        public static Texture2D Get(WeatherCondition c, bool windy)
        {
            int key = (int)c * 2 + (windy ? 1 : 0);
            if (cache.TryGetValue(key, out var t) && t != null) return t;
            t = Draw(c, windy);
            cache[key] = t;
            return t;
        }

        static float Seg(float px, float py, float ax, float ay, float bx, float by)
        {
            float dx = bx - ax, dy = by - ay;
            float u = Mathf.Clamp01(((px - ax) * dx + (py - ay) * dy) / Mathf.Max(1e-4f, dx * dx + dy * dy));
            float x = ax + dx * u - px, y = ay + dy * u - py;
            return Mathf.Sqrt(x * x + y * y);
        }

        static float Cover(float dist, float halfWidth) => Mathf.Clamp01(halfWidth - dist + 0.5f);

        static Texture2D Draw(WeatherCondition c, bool windy)
        {
            var px = new Color[N * N];
            Color sunC = c == WeatherCondition.HeatWave ? new Color(1f, 0.45f, 0.15f) : new Color(1f, 0.82f, 0.2f);
            Color cloudC = c == WeatherCondition.HeavyRain ? new Color(0.5f, 0.55f, 0.62f) : c == WeatherCondition.Rain ? new Color(0.72f, 0.76f, 0.82f) : new Color(0.93f, 0.95f, 0.98f);
            Color dropC = new Color(0.35f, 0.65f, 1f);
            Color snowC = new Color(0.7f, 0.92f, 1f);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float fx = x + 0.5f, fy = N - y - 0.5f;   // fy：0 在上方
                    Color col = Color.clear;
                    void Put(Color k, float a) { if (a <= 0f) return; col = Color.Lerp(col, new Color(k.r, k.g, k.b, 1f), a); col.a = Mathf.Max(col.a, a); }

                    if (c == WeatherCondition.Clear || c == WeatherCondition.HeatWave || c == WeatherCondition.Cloudy)
                    {
                        float cx = c == WeatherCondition.Cloudy ? 24f : 32f, cy = c == WeatherCondition.Cloudy ? 22f : 30f;
                        float r = c == WeatherCondition.HeatWave ? 13f : 11f;
                        float d = Mathf.Sqrt((fx - cx) * (fx - cx) + (fy - cy) * (fy - cy));
                        float rays = 0f;
                        for (int k = 0; k < 8; k++)
                        {
                            float a = k * Mathf.PI / 4f;
                            float r0 = r + 4f, r1 = r + (c == WeatherCondition.HeatWave ? 13f : 9f);
                            rays = Mathf.Max(rays, Cover(Seg(fx, fy, cx + Mathf.Cos(a) * r0, cy + Mathf.Sin(a) * r0, cx + Mathf.Cos(a) * r1, cy + Mathf.Sin(a) * r1), 2f));
                        }
                        Put(sunC, Mathf.Max(Cover(d, r), rays));
                    }
                    if (c != WeatherCondition.Clear && c != WeatherCondition.HeatWave && c != WeatherCondition.ColdWave)
                    {
                        // 雲：三個圓 + 底部圓角矩形
                        float oy = c == WeatherCondition.Cloudy ? 6f : 0f;
                        float d1 = Mathf.Sqrt((fx - 24) * (fx - 24) + (fy - 28 - oy) * (fy - 28 - oy)) - 10f;
                        float d2 = Mathf.Sqrt((fx - 36) * (fx - 36) + (fy - 22 - oy) * (fy - 22 - oy)) - 13f;
                        float d3 = Mathf.Sqrt((fx - 46) * (fx - 46) + (fy - 30 - oy) * (fy - 30 - oy)) - 8f;
                        float d4 = Seg(fx, fy, 18, 34 + oy, 50, 34 + oy) - 5f;
                        float d = Mathf.Min(Mathf.Min(d1, d2), Mathf.Min(d3, d4));
                        Put(cloudC, Cover(d, 0f));
                    }
                    if (c == WeatherCondition.Rain || c == WeatherCondition.HeavyRain)
                    {
                        int n = c == WeatherCondition.HeavyRain ? 4 : 3;
                        float a = 0f;
                        for (int k = 0; k < n; k++)
                        {
                            float bx = 20f + k * (28f / (n - 1));
                            a = Mathf.Max(a, Cover(Seg(fx, fy, bx + 3, 44, bx - 3, 58), 1.8f));
                        }
                        Put(dropC, a);
                        if (c == WeatherCondition.HeavyRain)
                        {
                            float bolt = Mathf.Max(Cover(Seg(fx, fy, 36, 38, 30, 49), 2f), Mathf.Max(Cover(Seg(fx, fy, 30, 49, 37, 49), 2f), Cover(Seg(fx, fy, 37, 49, 31, 61), 2f)));
                            Put(new Color(1f, 0.85f, 0.2f), bolt);
                        }
                    }
                    if (c == WeatherCondition.ColdWave)
                    {
                        float a = 0f;
                        for (int k = 0; k < 3; k++)
                        {
                            float ang = k * Mathf.PI / 3f + Mathf.PI / 2f;
                            float dx = Mathf.Cos(ang) * 22f, dy = Mathf.Sin(ang) * 22f;
                            a = Mathf.Max(a, Cover(Seg(fx, fy, 32 - dx, 30 - dy, 32 + dx, 30 + dy), 2.2f));
                            for (int sgn = -1; sgn <= 1; sgn += 2)
                            {
                                float ex = 32 + dx * 0.6f * sgn, ey = 30 + dy * 0.6f * sgn;
                                float ox = Mathf.Cos(ang + 0.7f) * 6f * sgn, oy = Mathf.Sin(ang + 0.7f) * 6f * sgn;
                                float ox2 = Mathf.Cos(ang - 0.7f) * 6f * sgn, oy2 = Mathf.Sin(ang - 0.7f) * 6f * sgn;
                                a = Mathf.Max(a, Cover(Seg(fx, fy, ex, ey, ex + ox, ey + oy), 1.6f));
                                a = Mathf.Max(a, Cover(Seg(fx, fy, ex, ey, ex + ox2, ey + oy2), 1.6f));
                            }
                        }
                        Put(snowC, a);
                    }
                    if (windy)
                    {
                        float a = Mathf.Max(Cover(Seg(fx, fy, 6, 50, 30, 50), 1.6f), Mathf.Max(Cover(Seg(fx, fy, 12, 56, 40, 56), 1.6f), Cover(Seg(fx, fy, 4, 62, 24, 62), 1.6f)));
                        Put(new Color(0.85f, 0.95f, 1f), a * 0.95f);
                    }
                    px[y * N + x] = col;
                }
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "WeatherIcon_" + c, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            t.SetPixels(px);
            t.Apply(false);
            return t;
        }
    }
}
