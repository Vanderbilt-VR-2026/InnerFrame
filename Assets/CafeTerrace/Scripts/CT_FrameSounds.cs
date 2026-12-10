using UnityEngine;

namespace InnerFrame.CafeTerrace
{
    /// <summary>
    /// The perspective frame's sound: the chime when the visitor, looking through it, arrives on the painter's spot.
    /// In the project's pooled-voice convention (PaintedBedroomSounds, SN_Soundscape): a few child AudioSources made
    /// once, priority 200 so Vincent's voice wins if the headset runs out of voices, no Doppler, logarithmic falloff,
    /// a silent voice or else the oldest. Sounds are local: each player hears only their own frame.
    ///
    /// The chime is made here, not loaded, so it needs no audio file and no licence row: three sine partials (C6, E6,
    /// G6) entering 45 ms apart, each with a short raised-cosine attack and an exponential decay, 0.7 s, mono.
    /// The same samples every time (MakeChime has no randomness).
    ///
    /// The coffee's two sounds (CT_Coffee, 2026-12-09) are made the same way, also without a file: the cup set down on the
    /// table (a short ceramic tap: five inharmonic partials over a low knock, 0.25 s) and a sip (noise from a fixed seed,
    /// softened by a low-pass, in two swells, 0.4 s). From where the cup is.
    /// </summary>
    public class CT_FrameSounds : MonoBehaviour
    {
        const int Voices = 2;
        const int LowPriority = 200;   // the default is 128 and lower numbers win: if voices run out, Vincent is kept
        public const float ChimeGain = 0.3f;
        public const int SampleRate = 44100;
        public const float ChimeSeconds = 0.7f;
        public const float SetDownGain = 0.35f, SetDownSeconds = 0.25f;
        public const float SipGain = 0.25f, SipSeconds = 0.4f;
        static readonly float[] TapPartials = { 2093f, 3359f, 4632f, 5870f, 7406f };   // a small cup's ring: not harmonic
        const float TapDecay = 0.035f, KnockHz = 170f, KnockDecay = 0.02f;
        static readonly float[] Partials = { 1046.50f, 1318.51f, 1567.98f };   // C6, E6, G6
        const float Stagger = 0.045f, Attack = 0.006f, Decay = 0.22f;

        readonly AudioSource[] sources = new AudioSource[Voices];
        readonly float[] startedAt = new float[Voices];

        public AudioClip ChimeClip { get; private set; }
        /// <summary>Chimes asked for (for the checks; in edit mode nothing is heard).</summary>
        public int ChimesPlayed { get; private set; }
        public AudioClip SetDownClip { get; private set; }
        public AudioClip SipClip { get; private set; }
        /// <summary>The cup set down, and sips (for the checks).</summary>
        public int SetDownsPlayed { get; private set; }
        public int SipsPlayed { get; private set; }

        /// <summary>Adds the sounds to `host`, once.</summary>
        public static CT_FrameSounds Attach(GameObject host)
        {
            var self = host.GetComponent<CT_FrameSounds>();
            if (self != null) return self;
            self = host.AddComponent<CT_FrameSounds>();
            self.ChimeClip = MakeChime();
            self.SetDownClip = MakeClip("CT_CupSetDown", SetDownSamples());
            self.SipClip = MakeClip("CT_CupSip", SipSamples());
            for (int i = 0; i < Voices; i++)
            {
                var child = new GameObject("Frame sound " + i);
                child.transform.SetParent(self.transform, false);
                var s = child.AddComponent<AudioSource>();
                s.playOnAwake = false; s.loop = false;
                s.priority = LowPriority;
                s.dopplerLevel = 0f;
                s.rolloffMode = AudioRolloffMode.Logarithmic;   // the same falloff as Vincent's voice
                s.minDistance = 1f; s.maxDistance = 5f;
                s.spatialBlend = 0.7f;   // from the frame in the hand, but never lost: it is an acknowledgement
                self.sources[i] = s;
            }
            return self;
        }

        /// <summary>The chime, from `at` (world).</summary>
        public void Chime(Vector3 at)
        {
            ChimesPlayed++;
            Play(ChimeClip, ChimeGain, at);
        }

        /// <summary>The cup set down on the table, from `at` (world).</summary>
        public void SetDown(Vector3 at)
        {
            SetDownsPlayed++;
            Play(SetDownClip, SetDownGain, at);
        }

        /// <summary>A sip, from the cup's rim `at` (world).</summary>
        public void Sip(Vector3 at)
        {
            SipsPlayed++;
            Play(SipClip, SipGain, at);
        }

        void Play(AudioClip clip, float gain, Vector3 at)
        {
            if (clip == null) return;
            int v = FreeVoice();
            var s = sources[v];
            if (s == null) return;
            s.Stop();
            s.transform.position = at;
            s.clip = clip;
            s.volume = gain;
            s.pitch = 1f;
            startedAt[v] = Time.unscaledTime;
            if (Application.isPlaying) s.Play();
        }

        int FreeVoice()
        {
            int oldest = 0;
            for (int i = 0; i < Voices; i++)
            {
                if (sources[i] != null && !sources[i].isPlaying) return i;
                if (startedAt[i] < startedAt[oldest]) oldest = i;
            }
            return oldest;
        }

        /// <summary>The chime's samples, the same every time: mono, SampleRate, ChimeSeconds long, peak 0.8.</summary>
        public static float[] ChimeSamples()
        {
            int n = Mathf.RoundToInt(SampleRate * ChimeSeconds);
            var data = new float[n];
            float peak = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate, sum = 0f;
                for (int p = 0; p < Partials.Length; p++)
                {
                    float local = t - p * Stagger;
                    if (local < 0f) continue;
                    float rise = local < Attack ? 0.5f - 0.5f * Mathf.Cos(Mathf.PI * local / Attack) : 1f;
                    float gain = rise * Mathf.Exp(-local / Decay) / (1f + p * 0.35f);
                    sum += gain * Mathf.Sin(2f * Mathf.PI * Partials[p] * local);
                }
                // fade the last 20 ms to silence, so it never ends on a click
                float tail = (n - i) / (0.02f * SampleRate);
                data[i] = sum * Mathf.Clamp01(tail);
                peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            }
            if (peak > 0f) for (int i = 0; i < n; i++) data[i] *= 0.8f / peak;
            return data;
        }

        public static AudioClip MakeChime() => MakeClip("CT_FrameChime", ChimeSamples());

        static AudioClip MakeClip(string name, float[] samples)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        /// <summary>The cup set down: SetDownSeconds, mono, peak 0.8, the same every time.</summary>
        public static float[] SetDownSamples()
        {
            int n = Mathf.RoundToInt(SampleRate * SetDownSeconds);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float rise = t < Attack ? 0.5f - 0.5f * Mathf.Cos(Mathf.PI * t / Attack) : 1f;
                float sum = 0.9f * Mathf.Exp(-t / KnockDecay) * Mathf.Sin(2f * Mathf.PI * KnockHz * t);
                for (int p = 0; p < TapPartials.Length; p++)
                    sum += Mathf.Exp(-t / (TapDecay / (1f + 0.3f * p))) * Mathf.Sin(2f * Mathf.PI * TapPartials[p] * t) / (1f + 0.6f * p);
                data[i] = rise * sum * Mathf.Clamp01((n - i) / (0.02f * SampleRate));
            }
            return Normalised(data);
        }

        /// <summary>A sip: SipSeconds, mono, peak 0.8, the same every time (noise from a fixed seed, not Random).</summary>
        public static float[] SipSamples()
        {
            int n = Mathf.RoundToInt(SampleRate * SipSeconds);
            var data = new float[n];
            uint seed = 0x2545F491u;
            float low = 0f, lower = 0f;
            for (int i = 0; i < n; i++)
            {
                seed = seed * 1664525u + 1013904223u;   // a plain LCG: the same noise every time
                float noise = (seed >> 8) / 8388608f - 1f;
                low += 0.18f * (noise - low);             // two one-pole low-passes: a soft hiss, not a tone
                lower += 0.35f * (low - lower);
                float u = i / (float)n;
                // two swells, the second smaller: the draw, then the swallow's tail
                float swell = Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp01(u / 0.55f)), 2f)
                            + 0.55f * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp01((u - 0.5f) / 0.5f)), 2f);
                data[i] = lower * swell;
            }
            return Normalised(data);
        }

        static float[] Normalised(float[] data)
        {
            float peak = 0f;
            foreach (float x in data) peak = Mathf.Max(peak, Mathf.Abs(x));
            if (peak > 0f) for (int i = 0; i < data.Length; i++) data[i] *= 0.8f / peak;
            return data;
        }
    }
}
