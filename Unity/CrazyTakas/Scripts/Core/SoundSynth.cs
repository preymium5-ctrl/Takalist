using System.Collections.Generic;
using UnityEngine;

namespace CrazyTakas
{
    /// <summary>
    /// Every sound in the game is synthesised at runtime, so the project needs no audio files.
    /// Clips are generated once and cached. Swap any of them for real recordings by assigning
    /// an AudioClip in the inspector of the component that uses it (fields named *Override).
    /// </summary>
    public static class SoundSynth
    {
        public const int SR = 44100;
        static readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();
        static System.Random rng = new System.Random(1234);

        static float Rand() => (float)(rng.NextDouble() * 2.0 - 1.0);
        static float Rand01() => (float)rng.NextDouble();

        static AudioClip Make(string name, float[] data)
        {
            Normalize(data, 0.95f);
            var clip = AudioClip.Create(name, data.Length, 1, SR, false);
            clip.SetData(data, 0);
            cache[name] = clip;
            return clip;
        }

        static bool TryGet(string name, out AudioClip c) => cache.TryGetValue(name, out c) && c != null;

        static void Normalize(float[] d, float peak)
        {
            float m = 0f;
            for (int i = 0; i < d.Length; i++) m = Mathf.Max(m, Mathf.Abs(d[i]));
            if (m < 1e-6f) return;
            float k = peak / m;
            for (int i = 0; i < d.Length; i++) d[i] *= k;
        }

        // simple one-pole filters
        struct LP { public float y; public float Run(float x, float a) { y += a * (x - y); return y; } }
        static float Coef(float hz) => 1f - Mathf.Exp(-2f * Mathf.PI * hz / SR);

        static float Tanh(float x) { float e = Mathf.Exp(2 * x); return (e - 1) / (e + 1); }

        static float[] Trimmed(float[] d, int fade)
        {
            int n = d.Length;
            var o = new float[n - fade];
            for (int i = 0; i < o.Length; i++) o[i] = d[i];
            for (int i = 0; i < fade; i++)
            {
                float t = i / (float)fade;
                o[i] = d[i] * t + d[n - fade + i] * (1 - t);
            }
            return o;
        }

        // ------------------------------------------------------------------ monster
        /// <summary>Long, wolf-like but human howl. Played with echo + reverb for the far-away effect.</summary>
        public static AudioClip Howl()
        {
            if (TryGet("howl", out var c)) return c;
            float dur = 5.2f;
            int n = (int)(dur * SR);
            var d = new float[n];
            float ph1 = 0, ph2 = 0, ph3 = 0;
            LP br = new LP(), body = new LP();
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float u = t / dur;
                // pitch contour: rise, hold with break, fall
                float f = Mathf.Lerp(170f, 430f, Mathf.SmoothStep(0, 1, u * 3f));
                f = Mathf.Lerp(f, 300f, Mathf.SmoothStep(0, 1, (u - 0.55f) * 2.2f));
                f *= 1f + 0.018f * Mathf.Sin(2 * Mathf.PI * 5.3f * t) + 0.01f * Rand();
                if (u > 0.4f && u < 0.46f) f *= 1.25f; // voice crack
                ph1 += f / SR; ph2 += f * 2.01f / SR; ph3 += f * 3.02f / SR;
                float tone = Mathf.Sin(2 * Mathf.PI * ph1) + 0.45f * Mathf.Sin(2 * Mathf.PI * ph2) + 0.2f * Mathf.Sin(2 * Mathf.PI * ph3);
                float breath = br.Run(Rand(), Coef(1800f)) * 0.9f;
                float env = Mathf.SmoothStep(0, 1, u * 6f) * Mathf.Pow(1f - u, 0.7f);
                float s = (tone * 0.8f + breath * 0.5f) * env;
                d[i] = body.Run(Tanh(s * 1.6f), Coef(2600f));
            }
            return Make("howl", d);
        }

        /// <summary>Wet, heavy, ragged breathing loop (in/out) for when he is close.</summary>
        public static AudioClip Breath()
        {
            if (TryGet("breath", out var c)) return c;
            float dur = 3.4f;
            int n = (int)(dur * SR);
            var d = new float[n];
            LP a = new LP(), b = new LP(), g = new LP();
            float gph = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float cyc = t / dur; // one in + one out
                float inhale = Mathf.Sin(Mathf.Clamp01(cyc / 0.42f) * Mathf.PI);
                float exhale = cyc > 0.48f ? Mathf.Sin(Mathf.Clamp01((cyc - 0.48f) / 0.5f) * Mathf.PI) : 0f;
                float noise = Rand();
                float hiss = a.Run(noise, Coef(1400f)) - b.Run(noise, Coef(250f));
                gph += (55f + 8f * Mathf.Sin(t * 13f)) / SR;
                float growl = Mathf.Sign(Mathf.Sin(2 * Mathf.PI * gph)) * 0.25f * exhale; // throat rattle
                float s = hiss * (inhale * 0.7f + exhale * 1.0f) + g.Run(growl * (0.6f + 0.4f * Rand01()), Coef(500f));
                d[i] = Tanh(s * 2.2f);
            }
            return Make("breath", d);
        }

        /// <summary>Psychotic human scream / shriek.</summary>
        public static AudioClip Scream()
        {
            if (TryGet("scream", out var c)) return c;
            float dur = 2.6f;
            int n = (int)(dur * SR);
            var d = new float[n];
            float[] ph = new float[5];
            float[] det = { 1f, 1.013f, 0.987f, 2.02f, 1.51f };
            LP ns = new LP(), outLp = new LP();
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float u = t / dur;
                float f = Mathf.Lerp(520f, 980f, Mathf.SmoothStep(0, 1, u * 2.5f)) * (1f + 0.06f * Mathf.Sin(2 * Mathf.PI * 9f * t))
                          * (1f + 0.03f * Rand());
                float s = 0f;
                for (int k = 0; k < ph.Length; k++)
                {
                    ph[k] += f * det[k] / SR;
                    float saw = 2f * (ph[k] - Mathf.Floor(ph[k] + 0.5f));
                    s += saw * (k < 3 ? 0.35f : 0.18f);
                }
                s += ns.Run(Rand(), Coef(4000f)) * 0.8f;
                float env = Mathf.SmoothStep(0, 1, u * 14f) * Mathf.Pow(1f - u, 0.5f);
                d[i] = outLp.Run(Tanh(s * env * 3.5f), Coef(5200f));
            }
            return Make("scream", d);
        }

        public static AudioClip HeavyStep()
        {
            if (TryGet("hstep", out var c)) return c;
            int n = (int)(0.45f * SR);
            var d = new float[n];
            LP l = new LP();
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float env = Mathf.Exp(-t * 18f);
                float thump = Mathf.Sin(2 * Mathf.PI * (70f - 30f * t) * t) * Mathf.Exp(-t * 12f);
                float creak = Mathf.Sin(2 * Mathf.PI * (300f + 80f * Mathf.Sin(t * 30f)) * t) * Mathf.Exp(-t * 9f) * 0.15f;
                d[i] = thump + l.Run(Rand(), Coef(900f)) * env * 1.2f + creak;
            }
            return Make("hstep", d);
        }

        // ------------------------------------------------------------------ player
        public static AudioClip Step(int variant)
        {
            string key = "step" + variant;
            if (TryGet(key, out var c)) return c;
            var r = new System.Random(variant * 77 + 3);
            int n = (int)(0.22f * SR);
            var d = new float[n];
            LP l = new LP(), h = new LP();
            float cut = 1200f + variant * 260f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float x = (float)(r.NextDouble() * 2 - 1);
                float env = Mathf.Exp(-t * 35f) + 0.3f * Mathf.Exp(-Mathf.Pow((t - 0.05f) * 60f, 2));
                float s = l.Run(x, Coef(cut)) - h.Run(x, Coef(120f)) * 0.5f;
                d[i] = s * env + Mathf.Sin(2 * Mathf.PI * 90f * t) * Mathf.Exp(-t * 40f) * 0.4f;
            }
            return Make(key, d);
        }

        public static AudioClip SnowStep(int variant)
        {
            string key = "snow" + variant;
            if (TryGet(key, out var c)) return c;
            var r = new System.Random(variant * 31 + 9);
            int n = (int)(0.3f * SR);
            var d = new float[n];
            LP l = new LP();
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float crunch = (r.NextDouble() < 0.08 ? 1f : 0.15f) * (float)(r.NextDouble() * 2 - 1);
                float env = Mathf.Sin(Mathf.Clamp01(t / 0.25f) * Mathf.PI);
                d[i] = l.Run(crunch, Coef(3500f)) * env;
            }
            return Make(key, d);
        }

        public static AudioClip Heartbeat()
        {
            if (TryGet("heart", out var c)) return c;
            int n = (int)(0.9f * SR);
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float lub = Mathf.Sin(2 * Mathf.PI * 55f * t) * Mathf.Exp(-t * 22f);
                float t2 = t - 0.28f;
                float dub = t2 > 0 ? Mathf.Sin(2 * Mathf.PI * 48f * t2) * Mathf.Exp(-t2 * 26f) * 0.75f : 0f;
                d[i] = Tanh((lub + dub) * 2f);
            }
            return Make("heart", d);
        }

        public static AudioClip Click()
        {
            if (TryGet("click", out var c)) return c;
            int n = (int)(0.06f * SR);
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                d[i] = (Rand() * 0.6f + Mathf.Sin(2 * Mathf.PI * 2400f * t)) * Mathf.Exp(-t * 120f);
            }
            return Make("click", d);
        }

        public static AudioClip Pickup()
        {
            if (TryGet("pickup", out var c)) return c;
            int n = (int)(0.5f * SR);
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float clank = Mathf.Sin(2 * Mathf.PI * 410f * t) * 0.6f + Mathf.Sin(2 * Mathf.PI * 1130f * t) * 0.35f + Mathf.Sin(2 * Mathf.PI * 2210f * t) * 0.2f;
                d[i] = clank * Mathf.Exp(-t * 9f) + Rand() * Mathf.Exp(-t * 60f) * 0.5f;
            }
            return Make("pickup", d);
        }

        public static AudioClip KeyJingle()
        {
            if (TryGet("keys", out var c)) return c;
            int n = (int)(0.8f * SR);
            var d = new float[n];
            for (int k = 0; k < 6; k++)
            {
                int start = (int)((0.04f + k * 0.09f + Rand01() * 0.04f) * SR);
                float f = 2500f + Rand01() * 2500f;
                for (int i = start; i < n; i++)
                {
                    float t = (i - start) / (float)SR;
                    d[i] += Mathf.Sin(2 * Mathf.PI * f * t) * Mathf.Exp(-t * 25f) * 0.5f;
                }
            }
            return Make("keys", d);
        }

        public static AudioClip Pour()
        {
            if (TryGet("pour", out var c)) return c;
            float dur = 2.6f;
            int n = (int)(dur * SR);
            var d = new float[n];
            LP l = new LP();
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                d[i] = l.Run(Rand(), Coef(700f)) * 0.5f * Mathf.Sin(Mathf.Clamp01(t / dur) * Mathf.PI);
            }
            // glugs
            for (int k = 0; k < 22; k++)
            {
                int start = (int)(Rand01() * (n - SR * 0.2f));
                float f0 = 180f + Rand01() * 260f;
                for (int i = 0; i < (int)(0.12f * SR); i++)
                {
                    float t = i / (float)SR;
                    d[start + i] += Mathf.Sin(2 * Mathf.PI * (f0 + 900f * t) * t) * Mathf.Exp(-t * 30f) * 0.6f;
                }
            }
            return Make("pour", d);
        }

        public static AudioClip DoorSlam()
        {
            if (TryGet("slam", out var c)) return c;
            int n = (int)(2.0f * SR);
            var d = new float[n];
            LP l = new LP();
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float boom = Mathf.Sin(2 * Mathf.PI * (60f - 15f * t) * t) * Mathf.Exp(-t * 4f);
                float crack = l.Run(Rand(), Coef(1500f)) * Mathf.Exp(-t * 14f);
                float rattle = Rand() * Mathf.Exp(-Mathf.Abs(t - 0.15f) * 25f) * 0.3f;
                d[i] = Tanh((boom * 1.5f + crack * 1.4f + rattle) * 1.5f);
            }
            return Make("slam", d);
        }

        public static AudioClip Unlock()
        {
            if (TryGet("unlock", out var c)) return c;
            int n = (int)(1.4f * SR);
            var d = new float[n];
            float[] hits = { 0.05f, 0.32f, 0.38f, 0.85f };
            foreach (var h in hits)
            {
                int start = (int)(h * SR);
                for (int i = start; i < n; i++)
                {
                    float t = (i - start) / (float)SR;
                    d[i] += (Mathf.Sin(2 * Mathf.PI * 820f * t) * 0.5f + Rand() * 0.5f) * Mathf.Exp(-t * 45f);
                }
            }
            return Make("unlock", d);
        }

        public static AudioClip PowerUp()
        {
            if (TryGet("powerup", out var c)) return c;
            int n = (int)(2.2f * SR);
            var d = new float[n];
            float ph = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float f = 50f + 70f * Mathf.SmoothStep(0, 1, t / 1.6f);
                ph += f / SR;
                float hum = Mathf.Sin(2 * Mathf.PI * ph) + 0.4f * Mathf.Sin(4 * Mathf.PI * ph) + 0.15f * Rand();
                float clunk = i < SR / 8 ? Rand() * Mathf.Exp(-t * 40f) * 2f : 0f;
                d[i] = (hum * Mathf.Clamp01(t * 3f) * (1f - Mathf.SmoothStep(0, 1, (t - 1.6f) / 0.6f)) + clunk) * 0.6f;
            }
            return Make("powerup", d);
        }

        // ------------------------------------------------------------------ machines
        /// <summary>Loud, rough generator engine loop (single cylinder ~1800 rpm).</summary>
        public static AudioClip GeneratorLoop()
        {
            if (TryGet("genloop", out var c)) return c;
            float firing = 30f; // Hz, integer cycles per loop for seamlessness
            float dur = 2.0f;
            int n = (int)(dur * SR);
            var d = new float[n + 2205];
            LP l = new LP(), m = new LP();
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)SR;
                float cyc = t * firing;
                float p = cyc - Mathf.Floor(cyc);
                float pulse = Mathf.Exp(-p * 9f) * (0.8f + 0.2f * Mathf.Sin(t * 3.1f));
                float noise = Rand();
                float s = pulse * (0.7f + 0.6f * l.Run(noise, Coef(500f)))
                          + m.Run(noise, Coef(3000f)) * 0.25f
                          + Mathf.Sin(2 * Mathf.PI * 120f * t) * 0.18f
                          + Mathf.Sin(2 * Mathf.PI * 240f * t) * 0.08f;
                d[i] = Tanh(s * 1.8f);
            }
            return Make("genloop", Trimmed(d, 2205));
        }

        public static AudioClip GeneratorStart()
        {
            if (TryGet("genstart", out var c)) return c;
            float dur = 3.2f;
            int n = (int)(dur * SR);
            var d = new float[n];
            LP l = new LP();
            float ph = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                // cord pull (0-0.5s)
                float cord = t < 0.5f ? l.Run(Rand(), Coef(600f + t * 6000f)) * Mathf.Sin(t / 0.5f * Mathf.PI) * 0.8f : 0f;
                // sputter then catch
                float f = t < 1.4f ? 8f + t * 6f : Mathf.Lerp(16f, 30f, Mathf.Clamp01((t - 1.4f) / 1.2f));
                ph += f / SR;
                float p = ph - Mathf.Floor(ph);
                bool miss = t < 1.4f && Mathf.Sin(t * 37f) > 0.3f;
                float pulse = t > 0.55f && !miss ? Mathf.Exp(-p * 10f) : 0f;
                d[i] = Tanh((cord + pulse * (0.8f + 0.4f * Rand())) * 1.8f);
            }
            return Make("genstart", d);
        }

        public static AudioClip CarEngineLoop()
        {
            if (TryGet("car", out var c)) return c;
            float dur = 2.0f;
            int n = (int)(dur * SR);
            var d = new float[n + 2205];
            LP l = new LP(), r = new LP();
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)SR;
                float rpm = 40f; // firing Hz
                float s = Mathf.Sin(2 * Mathf.PI * rpm * t) * 0.6f + Mathf.Sin(2 * Mathf.PI * rpm * 2f * t) * 0.3f
                          + l.Run(Rand(), Coef(220f)) * 0.9f   // road rumble
                          + r.Run(Rand(), Coef(1200f)) * 0.12f;  // tyre hiss on snow
                d[i] = Tanh(s * 1.3f);
            }
            return Make("car", Trimmed(d, 2205));
        }

        public static AudioClip EngineDie()
        {
            if (TryGet("cardie", out var c)) return c;
            float dur = 2.6f;
            int n = (int)(dur * SR);
            var d = new float[n];
            float ph = 0;
            LP l = new LP();
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float f = Mathf.Lerp(40f, 6f, t / dur);
                ph += f / SR;
                float p = ph - Mathf.Floor(ph);
                bool miss = Mathf.Sin(t * 23f) > 0.1f;
                float pulse = miss ? 0f : Mathf.Exp(-p * 7f);
                d[i] = Tanh((pulse + l.Run(Rand(), Coef(300f)) * 0.3f) * (1f - t / dur) * 2f);
            }
            return Make("cardie", d);
        }

        // ------------------------------------------------------------------ ambience
        public static AudioClip Wind()
        {
            if (TryGet("wind", out var c)) return c;
            float dur = 8f;
            int fade = SR;
            int n = (int)(dur * SR) + fade;
            var d = new float[n];
            LP a = new LP(), b = new LP();
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float gust = 0.55f + 0.45f * Mathf.Sin(t * 0.7f) * Mathf.Sin(t * 0.23f + 1f);
                float x = Rand();
                float lo = a.Run(x, Coef(250f + 500f * gust));
                float whistle = b.Run(x, Coef(1800f)) - lo;
                d[i] = lo * gust + whistle * 0.15f * gust * gust;
            }
            return Make("wind", Trimmed(d, fade));
        }

        public static AudioClip Drone()
        {
            if (TryGet("drone", out var c)) return c;
            float dur = 10f;
            int fade = SR;
            int n = (int)(dur * SR) + fade;
            var d = new float[n];
            LP l = new LP();
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float s = Mathf.Sin(2 * Mathf.PI * 41.2f * t) * 0.5f + Mathf.Sin(2 * Mathf.PI * 43.65f * t) * 0.4f  // dissonant
                          + Mathf.Sin(2 * Mathf.PI * 61.7f * t) * 0.25f * (0.5f + 0.5f * Mathf.Sin(t * 0.4f))
                          + l.Run(Rand(), Coef(120f)) * 0.6f;
                d[i] = s;
            }
            return Make("drone", Trimmed(d, fade));
        }

        public static AudioClip Stinger()
        {
            if (TryGet("sting", out var c)) return c;
            float dur = 2.5f;
            int n = (int)(dur * SR);
            var d = new float[n];
            float[] fs = { 311f, 329.6f, 466f, 493.9f, 622f, 77.8f };
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float s = 0f;
                foreach (var f in fs) s += Mathf.Sin(2 * Mathf.PI * f * t * (1f + 0.002f * Mathf.Sin(t * 40f)));
                s += Rand() * 0.8f;
                d[i] = Tanh(s * 0.6f) * Mathf.Exp(-t * 1.4f);
            }
            return Make("sting", d);
        }

        public static AudioClip RadioStatic()
        {
            if (TryGet("static", out var c)) return c;
            int fade = SR / 2;
            int n = 4 * SR + fade;
            var d = new float[n];
            LP l = new LP();
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float crackle = Rand01() < 0.002f ? Rand() * 4f : 0f;
                d[i] = (l.Run(Rand(), Coef(4000f)) * 0.5f + crackle) * (0.7f + 0.3f * Mathf.Sin(t * 2.3f));
            }
            return Make("static", Trimmed(d, fade));
        }

        /// <summary>Muffled radio-announcer "voice" (formant-filtered babble) for subtitled lines.</summary>
        public static AudioClip RadioVoice(float seconds, int seed)
        {
            string key = "voice" + seed + "_" + seconds.ToString("0.0");
            if (TryGet(key, out var c)) return c;
            var r = new System.Random(seed);
            int n = (int)(seconds * SR);
            var d = new float[n];
            float ph = 0;
            float syl = 0, sylLen = 0.18f, f1 = 600f, f2 = 1200f;
            LP a = new LP(), b = new LP(), hp = new LP();
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                syl += 1f / SR;
                if (syl > sylLen)
                {
                    syl = 0;
                    sylLen = 0.1f + (float)r.NextDouble() * 0.18f;
                    f1 = 350f + (float)r.NextDouble() * 500f;
                    f2 = 900f + (float)r.NextDouble() * 1400f;
                }
                float pitch = 115f + 18f * Mathf.Sin(t * 2.1f) + 10f * Mathf.Sin(t * 7.7f);
                ph += pitch / SR;
                float glottal = 2f * (ph - Mathf.Floor(ph + 0.5f));
                float env = Mathf.Sin(Mathf.Clamp01(syl / sylLen) * Mathf.PI);
                float pause = Mathf.Sin(t * 1.3f + seed) > 0.85f ? 0.1f : 1f;
                float s = a.Run(glottal, Coef(f1)) * 0.8f + b.Run(glottal, Coef(f2)) * 0.4f;
                s -= hp.Run(s, Coef(300f)); // telephone band
                d[i] = Tanh(s * env * pause * 3f) * 0.8f + (float)(r.NextDouble() * 2 - 1) * 0.04f;
            }
            return Make(key, d);
        }

        public static AudioClip Creak()
        {
            if (TryGet("creak", out var c)) return c;
            float dur = 1.6f;
            int n = (int)(dur * SR);
            var d = new float[n];
            float ph = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float f = 180f + 120f * Mathf.Sin(t * 2.5f) + 40f * Mathf.Sin(t * 17f);
                ph += f / SR;
                float stick = Mathf.Sin(t * 90f) > 0.6f ? 1f : 0.3f;
                d[i] = Mathf.Sign(Mathf.Sin(2 * Mathf.PI * ph)) * 0.3f * stick * Mathf.Sin(t / dur * Mathf.PI);
            }
            return Make("creak", d);
        }
    }
}
