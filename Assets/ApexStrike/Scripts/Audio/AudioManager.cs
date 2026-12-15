using System.Collections.Generic;
using UnityEngine;

namespace ApexStrike
{
    public enum Sfx { Whoosh, WhooshHeavy, HitLight, HitHeavy, Block, JustGuard, Counter, Launch, Throw, Tech, KO, OdBurst, Super, Projectile, Clash, Land, Step, UiMove, UiOk, Fight, GuardBreak, Wall,
        Pickup, Crash, Roar, Cry, Ouch, Clang, Whistle, Armor }

    /// <summary>
    /// 程式合成音效與動態背景音樂 (不依賴外部音檔)。
    /// 任一方血量低於 20% 時，BGM 節奏 (pitch) 加快。
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        const int SR = 44100;
        readonly Dictionary<Sfx, AudioClip> clips = new Dictionary<Sfx, AudioClip>();
        AudioSource[] voices;
        int next;
        AudioSource bgm;
        float bgmTargetPitch = 1f;
        // 數位孿生：環境音 (窗外雨聲、風切聲)
        AudioSource rainSrc, windSrc;
        float rainTarget, windTarget;
        public float ambienceVolume = 0.5f;
        public float sfxVolume = 0.8f, bgmVolume = 0.32f;

        System.Random rnd = new System.Random(7);
        float Noise() => (float)(rnd.NextDouble() * 2.0 - 1.0);

        void Awake()
        {
            voices = new AudioSource[12];
            for (int i = 0; i < voices.Length; i++)
            {
                voices[i] = gameObject.AddComponent<AudioSource>();
                voices[i].playOnAwake = false;
                voices[i].spatialBlend = 0f;
            }
            bgm = gameObject.AddComponent<AudioSource>();
            bgm.loop = true; bgm.playOnAwake = false; bgm.volume = bgmVolume;
            Build();
            bgm.clip = MakeBgm();
            rainSrc = MakeLoop(MakeRain());
            windSrc = MakeLoop(MakeWind());
        }

        AudioSource MakeLoop(AudioClip c)
        {
            var a = gameObject.AddComponent<AudioSource>();
            a.clip = c; a.loop = true; a.playOnAwake = false; a.volume = 0f; a.spatialBlend = 0f;
            return a;
        }

        /// <summary>環境音量 (0~1)：rain = 雨聲、wind = 風切聲。會平滑淡入淡出。</summary>
        public void SetAmbience(float rain, float wind) { rainTarget = Mathf.Clamp01(rain); windTarget = Mathf.Clamp01(wind); }

        public void PlayBgm() { if (!bgm.isPlaying) bgm.Play(); }
        public void SetIntense(bool intense) { bgmTargetPitch = intense ? 1.2f : 1f; }

        void Update()
        {
            bgm.pitch = Mathf.MoveTowards(bgm.pitch, bgmTargetPitch, Time.unscaledDeltaTime * 0.25f);
            bgm.volume = bgmVolume;
            FadeLoop(rainSrc, rainTarget);
            FadeLoop(windSrc, windTarget);
        }

        public void Play(Sfx s, float vol = 1f, float pitchVar = 0.06f)
        {
            if (!clips.TryGetValue(s, out var c)) return;
            var v = voices[next]; next = (next + 1) % voices.Length;
            v.clip = c;
            v.volume = vol * sfxVolume;
            v.pitch = 1f + Random.Range(-pitchVar, pitchVar);
            v.Play();
        }

        void FadeLoop(AudioSource a, float target)
        {
            if (a == null) return;
            float v = Mathf.MoveTowards(a.volume, target * ambienceVolume, Time.unscaledDeltaTime * 0.5f);
            a.volume = v;
            if (v > 0.001f && !a.isPlaying) a.Play();
            else if (v <= 0.001f && a.isPlaying) a.Stop();
        }

        /// <summary>雨聲迴圈：粉紅雜訊 (遠方雨幕) + 隨機雨滴打在窗上的滴答聲。</summary>
        AudioClip MakeRain()
        {
            const float sec = 4f;
            int n = Mathf.CeilToInt(sec * SR);
            var d = new float[n];
            var r = new System.Random(11);
            float b0 = 0, b1 = 0, b2 = 0, hp = 0, prev = 0;
            float drop = 0, dropF = 0, dropT = 0;
            for (int i = 0; i < n; i++)
            {
                float w = (float)(r.NextDouble() * 2 - 1);
                b0 = 0.997f * b0 + w * 0.029f; b1 = 0.985f * b1 + w * 0.032f; b2 = 0.95f * b2 + w * 0.048f;
                float pink = b0 + b1 + b2 + w * 0.02f;
                hp = 0.97f * (hp + pink - prev); prev = pink;      // 去掉低頻，聽起來像沙沙雨聲
                if (r.NextDouble() < 0.0009) { drop = 0.35f + (float)r.NextDouble() * 0.4f; dropF = 1800f + (float)r.NextDouble() * 2500f; dropT = 0; }
                dropT += 1f / SR;
                float tick = drop * Mathf.Sin(2 * Mathf.PI * dropF * dropT) * Mathf.Exp(-dropT * 140f);
                d[i] = hp * 1.6f + tick;
            }
            // 頭尾交叉淡化，避免迴圈接縫爆音
            int fade = SR / 10;
            for (int i = 0; i < fade; i++) { float k = i / (float)fade; d[i] = d[i] * k + d[n - fade + i] * (1 - k); }
            var c = AudioClip.Create("rain", n - fade, 1, SR, false);
            var outp = new float[n - fade];
            System.Array.Copy(d, outp, n - fade);
            for (int i = 0; i < outp.Length; i++) outp[i] = Mathf.Clamp(outp[i], -1f, 1f);
            c.SetData(outp, 0);
            return c;
        }

        /// <summary>風切聲迴圈：低通雜訊 + 緩慢的陣風起伏與呼嘯。</summary>
        AudioClip MakeWind()
        {
            const float sec = 6f;
            int n = Mathf.CeilToInt(sec * SR);
            var d = new float[n];
            var r = new System.Random(23);
            float lp1 = 0, lp2 = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float gust = 0.55f + 0.3f * Mathf.Sin(2 * Mathf.PI * t / sec) + 0.15f * Mathf.Sin(2 * Mathf.PI * 3f * t / sec + 1.3f);
                float w = (float)(r.NextDouble() * 2 - 1);
                float a = 0.01f + 0.03f * gust;
                lp1 += (w - lp1) * a; lp2 += (lp1 - lp2) * a;
                float whistle = Mathf.Sin(2 * Mathf.PI * (380f + 120f * gust) * t) * 0.04f * gust * gust;
                d[i] = (lp2 * 9f + whistle) * gust;
            }
            int fade = SR / 5;
            var outp = new float[n - fade];
            for (int i = 0; i < outp.Length; i++)
            {
                float v = d[i];
                if (i < fade) { float k = i / (float)fade; v = d[i] * k + d[n - fade + i] * (1 - k); }
                outp[i] = Mathf.Clamp(v, -1f, 1f);
            }
            var c = AudioClip.Create("wind", outp.Length, 1, SR, false);
            c.SetData(outp, 0);
            return c;
        }

        // ------------------------------------------------------------ 合成
        AudioClip Make(string name, float sec, System.Func<float, float> f)
        {
            int n = Mathf.CeilToInt(sec * SR);
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(f(i / (float)SR), -1f, 1f);
            var c = AudioClip.Create(name, n, 1, SR, false);
            c.SetData(data, 0);
            return c;
        }

        static float Env(float t, float a, float d) => t < a ? t / a : Mathf.Exp(-(t - a) * d);

        void Build()
        {
            float lp = 0;
            clips[Sfx.Whoosh] = Make("whoosh", 0.18f, t => { lp += (Noise() - lp) * (0.08f + 0.25f * Mathf.Sin(t / 0.18f * Mathf.PI)); return lp * Mathf.Sin(t / 0.18f * Mathf.PI) * 0.9f; });
            clips[Sfx.WhooshHeavy] = Make("whoosh2", 0.3f, t => { lp += (Noise() - lp) * (0.05f + 0.15f * Mathf.Sin(t / 0.3f * Mathf.PI)); return lp * Mathf.Sin(t / 0.3f * Mathf.PI) * 1.1f; });
            clips[Sfx.HitLight] = Make("hitL", 0.16f, t =>
            {
                float n = Noise() * Mathf.Exp(-t * 45f) * 0.7f;
                float f = 190f * Mathf.Exp(-t * 18f) + 60f;
                return n + Mathf.Sin(2 * Mathf.PI * f * t) * Mathf.Exp(-t * 22f) * 0.8f;
            });
            clips[Sfx.HitHeavy] = Make("hitH", 0.38f, t =>
            {
                lp += (Noise() - lp) * 0.3f;
                float f = 140f * Mathf.Exp(-t * 10f) + 38f;
                float s = Mathf.Sin(2 * Mathf.PI * f * t) * Mathf.Exp(-t * 9f) * 1.2f + lp * Mathf.Exp(-t * 20f) * 1.3f + Noise() * Mathf.Exp(-t * 60f) * 0.6f;
                return (float)System.Math.Tanh(s * 1.6f) * 0.9f;
            });
            clips[Sfx.Block] = Make("block", 0.26f, t =>
            {
                float e = Mathf.Exp(-t * 22f);
                return (Mathf.Sin(2 * Mathf.PI * 920 * t) * 0.35f + Mathf.Sin(2 * Mathf.PI * 1373 * t) * 0.25f + Mathf.Sin(2 * Mathf.PI * 2210 * t) * 0.15f) * e
                       + Noise() * Mathf.Exp(-t * 80f) * 0.5f;
            });
            clips[Sfx.JustGuard] = Make("jg", 0.7f, t =>
            {
                float e = Mathf.Exp(-t * 5f);
                return (Mathf.Sin(2 * Mathf.PI * 1760 * t) * 0.35f + Mathf.Sin(2 * Mathf.PI * 2637 * t) * 0.25f + Mathf.Sin(2 * Mathf.PI * 3520 * t) * 0.1f) * e
                       + Noise() * Mathf.Exp(-t * 70f) * 0.4f;
            });
            clips[Sfx.Counter] = Make("counter", 0.5f, t => (Mathf.Sin(2 * Mathf.PI * 1320 * t) + Mathf.Sin(2 * Mathf.PI * 1980 * t) * 0.6f) * Env(t, 0.005f, 7f) * 0.35f);
            clips[Sfx.Launch] = Make("launch", 0.45f, t => { lp += (Noise() - lp) * (0.05f + t * 0.6f); return lp * Env(t, 0.05f, 6f) * 1.2f + Mathf.Sin(2 * Mathf.PI * (200 + 600 * t) * t) * Env(t, 0.01f, 8f) * 0.3f; });
            clips[Sfx.Throw] = Make("throw", 0.4f, t => Mathf.Sin(2 * Mathf.PI * (90f * Mathf.Exp(-t * 6f) + 40f) * t) * Env(t, 0.005f, 8f) + Noise() * Mathf.Exp(-t * 30f) * 0.5f);
            clips[Sfx.Tech] = Make("tech", 0.25f, t => (Mathf.Sin(2 * Mathf.PI * 600 * t) + Mathf.Sin(2 * Mathf.PI * 900 * t)) * Env(t, 0.003f, 18f) * 0.4f + Noise() * Mathf.Exp(-t * 50f) * 0.4f);
            clips[Sfx.KO] = Make("ko", 1.6f, t =>
            {
                lp += (Noise() - lp) * 0.08f;
                float f = 70f * Mathf.Exp(-t * 2f) + 30f;
                float s = Mathf.Sin(2 * Mathf.PI * f * t) * Mathf.Exp(-t * 2.5f) * 1.3f + lp * Mathf.Exp(-t * 3f) * 2f;
                return (float)System.Math.Tanh(s * 1.5f) * 0.9f;
            });
            clips[Sfx.OdBurst] = Make("od", 0.9f, t =>
            {
                float f = 150f + 700f * t;
                float saw = 2f * ((f * t) % 1f) - 1f;
                lp += (Noise() - lp) * 0.2f;
                return (saw * 0.35f + lp * 0.8f) * Env(t, 0.08f, 3.5f);
            });
            clips[Sfx.Super] = Make("super", 1.0f, t =>
            {
                float s = Mathf.Sin(2 * Mathf.PI * 55 * t) * 0.8f + Mathf.Sin(2 * Mathf.PI * 110 * t) * 0.4f + Mathf.Sin(2 * Mathf.PI * (440 + 880 * t) * t) * 0.2f;
                return (float)System.Math.Tanh(s * 1.3f) * Env(t, 0.02f, 2.5f);
            });
            clips[Sfx.Projectile] = Make("proj", 0.45f, t =>
            {
                float f = 320f + Mathf.Sin(t * 60f) * 40f;
                lp += (Noise() - lp) * 0.15f;
                return (Mathf.Sin(2 * Mathf.PI * f * t) * 0.4f + lp * 0.6f) * Env(t, 0.02f, 6f);
            });
            clips[Sfx.Clash] = Make("clash", 0.5f, t => (Mathf.Sin(2 * Mathf.PI * 700 * t) * 0.4f + Noise() * 0.6f) * Env(t, 0.003f, 9f));
            clips[Sfx.Land] = Make("land", 0.2f, t => Mathf.Sin(2 * Mathf.PI * (80 * Mathf.Exp(-t * 10)) * t) * Env(t, 0.003f, 20f) * 0.8f + Noise() * Mathf.Exp(-t * 40f) * 0.3f);
            clips[Sfx.Step] = Make("step", 0.12f, t => { lp += (Noise() - lp) * 0.2f; return lp * Env(t, 0.003f, 35f) * 0.6f; });
            clips[Sfx.UiMove] = Make("uim", 0.06f, t => Mathf.Sin(2 * Mathf.PI * 880 * t) * Env(t, 0.002f, 50f) * 0.4f);
            clips[Sfx.UiOk] = Make("uio", 0.2f, t => (Mathf.Sin(2 * Mathf.PI * (t < 0.07f ? 880 : 1320) * t)) * Env(t, 0.002f, 12f) * 0.4f);
            clips[Sfx.Fight] = Make("fight", 0.9f, t =>
            {
                float e = Env(t, 0.01f, 3f);
                float s = 0;
                float[] fs = { 220f, 277.18f, 329.63f, 440f };
                foreach (var f in fs) { float saw = 2f * ((f * t) % 1f) - 1f; s += saw * 0.15f; }
                return s * e + Noise() * Mathf.Exp(-t * 40f) * 0.4f;
            });
            clips[Sfx.GuardBreak] = Make("gb", 0.6f, t => (Mathf.Sin(2 * Mathf.PI * 300 * t) * 0.3f + Mathf.Sin(2 * Mathf.PI * 450 * t) * 0.2f + Noise() * 0.5f) * Env(t, 0.003f, 6f));
            clips[Sfx.Pickup] = Make("pickup", 0.25f, t => Mathf.Sin(2 * Mathf.PI * (660 + 900 * t) * t) * Env(t, 0.005f, 10f) * 0.4f);
            clips[Sfx.Crash] = Make("crash", 0.8f, t =>
            {
                lp += (Noise() - lp) * 0.5f;
                float ring = Mathf.Sin(2 * Mathf.PI * 1800 * t) * 0.2f + Mathf.Sin(2 * Mathf.PI * 2650 * t) * 0.15f;
                return (lp * 1.2f + ring * Mathf.Exp(-t * 6f) + Noise() * 0.3f) * Env(t, 0.002f, 5f);
            });
            clips[Sfx.Roar] = Make("roar", 0.9f, t =>
            {
                float f = 140f + 40f * Mathf.Sin(t * 30f);
                float saw = 2f * ((f * t) % 1f) - 1f;
                lp += (Noise() - lp) * 0.3f;
                return (float)System.Math.Tanh((saw * 0.7f + lp * 0.6f) * 2f) * Env(t, 0.05f, 2.2f) * 0.8f;
            });
            clips[Sfx.Cry] = Make("cry", 1.0f, t =>
            {
                float f = 700f + 250f * Mathf.Sin(t * 14f) - 200f * t;
                return (Mathf.Sin(2 * Mathf.PI * f * t) * 0.5f + Mathf.Sin(2 * Mathf.PI * f * 2f * t) * 0.15f) * Env(t, 0.04f, 1.8f);
            });
            clips[Sfx.Ouch] = Make("ouch", 0.35f, t => Mathf.Sin(2 * Mathf.PI * (900 - 1200 * t) * t) * Env(t, 0.005f, 9f) * 0.45f + Noise() * Mathf.Exp(-t * 60f) * 0.2f);
            clips[Sfx.Clang] = Make("clang", 0.7f, t =>
            {
                float e = Mathf.Exp(-t * 7f);
                return (Mathf.Sin(2 * Mathf.PI * 520 * t) * 0.35f + Mathf.Sin(2 * Mathf.PI * 1310 * t) * 0.25f + Mathf.Sin(2 * Mathf.PI * 2083 * t) * 0.2f) * e
                       + Noise() * Mathf.Exp(-t * 90f) * 0.5f;
            });
            clips[Sfx.Whistle] = Make("whistle", 0.5f, t => Mathf.Sin(2 * Mathf.PI * (1400 + 500 * Mathf.Sin(t * 20f)) * t) * Env(t, 0.02f, 4f) * 0.35f);
            clips[Sfx.Armor] = Make("armor", 0.3f, t => (Mathf.Sin(2 * Mathf.PI * 300 * t) * 0.4f + Noise() * 0.3f) * Env(t, 0.003f, 14f));
            clips[Sfx.Wall] = Make("wall", 0.5f, t => { lp += (Noise() - lp) * 0.1f; return (float)System.Math.Tanh((lp * 2f + Mathf.Sin(2 * Mathf.PI * 50 * t)) * Env(t, 0.002f, 7f) * 1.5f); });
        }

        /// <summary>A 小調 128 BPM 迴圈 (8 小節)：大鼓、小鼓、Hi-hat、貝斯、琶音。</summary>
        AudioClip MakeBgm()
        {
            const float bpm = 128f;
            float beat = 60f / bpm;
            int bars = 8;
            float len = bars * 4 * beat;
            int n = Mathf.CeilToInt(len * SR);
            var d = new float[n];
            float[] roots = { 110f, 87.31f, 130.81f, 98f, 110f, 87.31f, 130.81f, 123.47f }; // Am F C G Am F C B
            float[][] chords = {
                new[]{220f,261.63f,329.63f}, new[]{174.61f,220f,261.63f}, new[]{261.63f,329.63f,392f}, new[]{196f,246.94f,293.66f},
                new[]{220f,261.63f,329.63f}, new[]{174.61f,220f,261.63f}, new[]{261.63f,329.63f,392f}, new[]{246.94f,293.66f,369.99f} };
            var r = new System.Random(3);
            float lpf = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float bt = t / beat;
                int bar = Mathf.Min(bars - 1, (int)(bt / 4f));
                float inBeat = (bt % 1f) * beat;
                float inEighth = (bt * 2f % 1f) * beat * 0.5f;
                float inSix = (bt * 4f % 1f) * beat * 0.25f;
                int six = (int)(bt * 4f) % 16;
                float s = 0;
                // Kick (每拍)
                float kf = 50f + 110f * Mathf.Exp(-inBeat * 30f);
                s += Mathf.Sin(2 * Mathf.PI * kf * inBeat) * Mathf.Exp(-inBeat * 9f) * 0.75f;
                // Snare (2、4 拍)
                int beatIdx = (int)bt % 4;
                if (beatIdx == 1 || beatIdx == 3)
                    s += ((float)r.NextDouble() * 2f - 1f) * Mathf.Exp(-inBeat * 16f) * 0.35f + Mathf.Sin(2 * Mathf.PI * 190 * inBeat) * Mathf.Exp(-inBeat * 20f) * 0.2f;
                // Hi-hat (8 分)
                float hn = (float)r.NextDouble() * 2f - 1f;
                lpf += (hn - lpf) * 0.6f;
                s += (hn - lpf) * Mathf.Exp(-inEighth * 60f) * 0.18f;
                // Bass (16 分)
                float bf = roots[bar] * ((six % 4 == 2) ? 2f : 1f);
                float bph = (bf * t) % 1f;
                float saw = 2f * bph - 1f;
                s += saw * 0.22f * Mathf.Exp(-inSix * 10f);
                // 琶音
                var ch = chords[bar];
                float af = ch[six % 3] * 2f;
                float sq = ((af * t) % 1f) < 0.5f ? 1f : -1f;
                s += sq * 0.045f * Mathf.Exp(-inSix * 14f);
                // Pad
                foreach (var f in ch) s += Mathf.Sin(2 * Mathf.PI * f * t) * 0.03f;
                d[i] = (float)System.Math.Tanh(s * 1.1f) * 0.8f;
            }
            var c = AudioClip.Create("bgm", n, 1, SR, false);
            c.SetData(d, 0);
            return c;
        }
    }
}
