using System;
using System.Collections.Generic;
using UnityEngine;

namespace HSE.Training.Audio
{
    /// <summary>
    /// Small synthesised sound effects (no audio files needed): elastic snap, wipe, Velcro, click, plastic crinkle,
    /// zip, printer, pneumatic whoosh, monitor beep. Built once and cached.
    /// </summary>
    public static class ProceduralSfx
    {
        const int Rate = 44100;
        static readonly Dictionary<string, AudioClip> Cache = new Dictionary<string, AudioClip>();

        public static AudioClip Get(string name)
        {
            if (Cache.TryGetValue(name, out var c) && c) return c;
            c = name switch
            {
                "snap" => Make(name, 0.35f, Snap),
                "wipe" => Make(name, 0.7f, Wipe),
                "velcro" => Make(name, 0.45f, Velcro),
                "click" => Make(name, 0.12f, Click),
                "plop" => Make(name, 0.25f, Plop),
                "crinkle" => Make(name, 0.55f, Crinkle),
                "zip" => Make(name, 0.65f, Zip),
                "printer" => Make(name, 1.1f, Printer),
                "whoosh" => Make(name, 1.4f, Whoosh),
                "beep" => Make(name, 0.09f, Beep),
                "hiss" => Make(name, 1.6f, Hiss),
                _ => null,
            };
            if (c) Cache[name] = c;
            return c;
        }

        static AudioClip Make(string name, float seconds, Func<float, float, System.Random, float> f)
        {
            int n = Mathf.Max(1, (int)(Rate * seconds));
            var data = new float[n];
            var rng = new System.Random(name.GetHashCode());
            float lp = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                data[i] = f(t, seconds, rng);
            }
            // Soft limiter and 3 ms fade at both ends (no clicks).
            int fade = Mathf.Min(n / 4, (int)(Rate * 0.003f));
            for (int i = 0; i < n; i++)
            {
                float g = 1f;
                if (i < fade) g = i / (float)fade;
                if (i > n - fade) g = (n - i) / (float)fade;
                lp = data[i];
                data[i] = (float)Math.Tanh(lp * 1.2f) * g;
            }
            var clip = AudioClip.Create("SFX_" + name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static float Noise(System.Random r) => (float)(r.NextDouble() * 2 - 1);
        static float Env(float t, float attack, float decay) => t < attack ? t / attack : Mathf.Exp(-(t - attack) / decay);

        // Elastic band: a sharp crack plus a short low thump.
        static float Snap(float t, float len, System.Random r) =>
            Noise(r) * Env(t, 0.002f, 0.025f) * 0.8f + Mathf.Sin(2 * Mathf.PI * 120f * t) * Env(t, 0.003f, 0.06f) * 0.6f;

        // Swab / gauze rubbed on skin: soft noise with two strokes.
        static float _wipeLp;
        static float Wipe(float t, float len, System.Random r)
        {
            _wipeLp = Mathf.Lerp(_wipeLp, Noise(r), 0.15f); // low-passed noise
            float strokes = Mathf.Abs(Mathf.Sin(Mathf.PI * t / (len / 2)));
            return _wipeLp * strokes * 0.9f;
        }

        // Velcro: dense random crackle that fades out.
        static float Velcro(float t, float len, System.Random r) =>
            (r.NextDouble() < 0.18 ? Noise(r) : Noise(r) * 0.15f) * (1 - t / len) * 0.9f;

        // Plastic click.
        static float Click(float t, float len, System.Random r) =>
            Noise(r) * Env(t, 0.0005f, 0.004f) * 0.9f + Mathf.Sin(2 * Mathf.PI * 2200f * t) * Env(t, 0.001f, 0.02f) * 0.4f;

        // Tube seated / full: a soft "plop".
        static float Plop(float t, float len, System.Random r)
        {
            float f = Mathf.Lerp(900f, 300f, t / len);
            return Mathf.Sin(2 * Mathf.PI * f * t) * Env(t, 0.002f, 0.05f) * 0.7f;
        }

        // Specimen bag plastic: sparse crackles in a hiss bed.
        static float Crinkle(float t, float len, System.Random r) =>
            (r.NextDouble() < 0.04 ? Noise(r) * 0.9f : Noise(r) * 0.08f) * Mathf.Sin(Mathf.PI * t / len);

        // Zip-lock seal: a buzz rising in pitch.
        static float Zip(float t, float len, System.Random r)
        {
            float rate = Mathf.Lerp(60f, 160f, t / len);
            float teeth = Mathf.Repeat(t * rate, 1f) < 0.25f ? 1f : 0f;
            return (teeth * Noise(r) * 0.8f + Noise(r) * 0.05f) * Mathf.Sin(Mathf.PI * t / len);
        }

        // Label printer: stepper-motor buzz in bursts.
        static float Printer(float t, float len, System.Random r)
        {
            float on = Mathf.Repeat(t * 3.5f, 1f) < 0.7f ? 1f : 0.1f;
            float square = Mathf.Sign(Mathf.Sin(2 * Mathf.PI * 330f * t));
            return (square * 0.25f + Noise(r) * 0.05f) * on * Mathf.Min(1f, (len - t) * 8f);
        }

        // Pneumatic tube: air rushing away.
        static float _whooshLp;
        static float Whoosh(float t, float len, System.Random r)
        {
            _whooshLp = Mathf.Lerp(_whooshLp, Noise(r), Mathf.Lerp(0.05f, 0.4f, t / len));
            return _whooshLp * Mathf.Sin(Mathf.PI * Mathf.Pow(t / len, 0.6f)) * 1.2f;
        }

        // Bedside monitor QRS beep.
        static float Beep(float t, float len, System.Random r) =>
            Mathf.Sin(2 * Mathf.PI * 980f * t) * 0.6f * Mathf.Min(1f, (len - t) * 60f);

        // BP cuff deflating.
        static float Hiss(float t, float len, System.Random r) => Noise(r) * 0.35f * (1 - t / len);
    }
}
