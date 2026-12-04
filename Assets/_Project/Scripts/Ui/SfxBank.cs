// 程序生成的音效：不需要任何音檔，打包就能有聲音。
// 之後要換成真音檔：把 sfx_*.ogg 丟進 Resources/Art/Audio/，SfxBank 會優先使用。
using System.Collections.Generic;
using UnityEngine;

namespace Profiteer
{
    public static class SfxBank
    {
        private static AudioSource _src;
        private static readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();
        private static readonly Dictionary<string, AudioClip> _loaded = new Dictionary<string, AudioClip>();
        public static float Volume = 0.55f;
        public static bool Muted;

        public static void Init(GameObject host)
        {
            if (_src != null) return;
            _src = host.AddComponent<AudioSource>();
            _src.playOnAwake = false;
            _src.spatialBlend = 0f;
        }

        public static void Play(string key)
        {
            if (Muted || _src == null) return;
            var clip = Load(key);
            if (clip != null) _src.PlayOneShot(clip, Volume);
        }

        private static AudioClip Load(string key)
        {
            AudioClip c;
            if (_loaded.TryGetValue(key, out c)) return c;
            var real = Resources.Load<AudioClip>("Art/Audio/" + key);
            if (real != null) { _loaded[key] = real; return real; }
            c = Build(key);
            _loaded[key] = c;
            return c;
        }

        private static AudioClip Build(string key)
        {
            switch (key)
            {
                case "sfx_click": return Tone("click", 0.06f, 900f, 0.35f, false);
                case "sfx_error": return Tone("error", 0.16f, 170f, 0.5f, true);
                case "sfx_coins": return Coin("coins", 0.28f);
                case "sfx_craft": return Craft("craft", 0.35f);
                case "sfx_backfire": return Noise("backfire", 0.7f, 0.9f);
                case "sfx_bid": return Bell("bid", 0.9f);
                case "sfx_phase": return Rise("phase", 1.0f);
                case "sfx_cannon": return Noise("cannon", 0.45f, 0.5f);
                case "sfx_win": return Rise("win", 1.4f);
                // v2.5 戰爭市場
                case "sfx_horn": return Rise("horn", 0.7f);
                case "sfx_boom": return Noise("boom", 0.55f, 0.85f);
                default: return Tone(key, 0.1f, 600f, 0.4f, false);
            }
        }

        private const int SR = 44100;

        private static AudioClip Tone(string name, float dur, float freq, float amp, bool square)
        {
            int n = Mathf.Max(1, (int)(SR * dur));
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR;
                float env = Mathf.Pow(1f - (float)i / n, 2f);
                float s = Mathf.Sin(2f * Mathf.PI * freq * t);
                if (square) s = Mathf.Sign(s) * 0.6f;
                data[i] = s * amp * env;
            }
            return Make(name, data);
        }

        private static AudioClip Coin(string name, float dur)
        {
            int n = (int)(SR * dur);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR;
                float env = Mathf.Pow(1f - (float)i / n, 3f);
                float f = i < n * 0.4f ? 1180f : 1560f;
                data[i] = Mathf.Sin(2f * Mathf.PI * f * t) * 0.4f * env;
            }
            return Make(name, data);
        }

        private static AudioClip Craft(string name, float dur)
        {
            int n = (int)(SR * dur);
            var data = new float[n];
            var rnd = new System.Random(7);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR;
                float k = (float)i / n;
                float env = Mathf.Pow(1f - k, 2.5f);
                float tone = Mathf.Sin(2f * Mathf.PI * (420f - 180f * k) * t) * 0.5f;
                float hit = (float)(rnd.NextDouble() * 2 - 1) * Mathf.Exp(-k * 30f) * 0.5f;
                data[i] = (tone + hit) * env * 0.8f;
            }
            return Make(name, data);
        }

        private static AudioClip Noise(string name, float dur, float amp)
        {
            int n = (int)(SR * dur);
            var data = new float[n];
            var rnd = new System.Random(11);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float k = (float)i / n;
                float env = Mathf.Pow(1f - k, 2.2f);
                float white = (float)(rnd.NextDouble() * 2 - 1);
                lp = lp * 0.72f + white * 0.28f;
                float boom = Mathf.Sin(2f * Mathf.PI * (70f - 40f * k) * i / SR) * Mathf.Exp(-k * 6f);
                data[i] = (lp * 0.7f + boom * 0.7f) * env * amp;
            }
            return Make(name, data);
        }

        private static AudioClip Bell(string name, float dur)
        {
            int n = (int)(SR * dur);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR;
                float env = Mathf.Exp(-t * 3.2f);
                float s = Mathf.Sin(2f * Mathf.PI * 880f * t) * 0.5f
                        + Mathf.Sin(2f * Mathf.PI * 1320f * t) * 0.26f
                        + Mathf.Sin(2f * Mathf.PI * 1760f * t) * 0.14f;
                data[i] = s * env * 0.6f;
            }
            return Make(name, data);
        }

        private static AudioClip Rise(string name, float dur)
        {
            int n = (int)(SR * dur);
            var data = new float[n];
            float[] notes = { 523f, 659f, 784f, 1046f };
            for (int i = 0; i < n; i++)
            {
                float k = (float)i / n;
                int idx = Mathf.Min(notes.Length - 1, (int)(k * notes.Length));
                float t = (float)i / SR;
                float env = Mathf.Clamp01(1f - k) * Mathf.Clamp01(k * 12f);
                data[i] = Mathf.Sin(2f * Mathf.PI * notes[idx] * t) * 0.4f * env;
            }
            return Make(name, data);
        }

        private static AudioClip Make(string name, float[] data)
        {
            var clip = AudioClip.Create("gen_" + name, data.Length, 1, SR, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
