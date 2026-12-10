using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace InnerFrame.CafeTerrace
{
    /// <summary>
    /// Vincent's voice around the perspective frame: one channel for the steps' story lines (CT_FrameQuest) and the
    /// hints that answer each release of the trigger (CT_FrameHints), so the two can never talk over each other.
    ///   - Never starts a line while one is playing: his own line (until its clip, or without a clip its reading
    ///     time, is over), or anything else he is doing (SpeechToProxy.IsBusy: recording a question, waiting for or
    ///     speaking an answer, a scripted line).
    ///   - Cooldown: at least cooldownSeconds of quiet after he stops before the next line starts.
    ///   - At most one line waiting. A new hint replaces a waiting hint (the newest release says where the visitor is
    ///     now); a story line replaces a waiting hint too, and a hint never replaces a waiting story line.
    /// So mashing the trigger asks for many hints and gets one line, then at most one more, never two at once.
    ///   - One line can wait behind all of that (After, the parchment's offer): it goes into the queue only when
    ///     nothing else waits, anything given meanwhile goes first, and it is kept until it has started, so it comes
    ///     later, never not at all.
    ///
    /// The words go the way every scripted line of his goes: VincentVoice.Speak makes the clip, SpeechToProxy.Say
    /// plays it through his voice and shows it in his caption. Clips are kept per text; the hints are made ahead,
    /// one at a time, once the frame is first taken. Without his voice, the words alone, for their reading time.
    /// </summary>
    public class CT_FrameVoice : MonoBehaviour
    {
        /// <summary>Reading time per character when there is no clip: VG_DialogueUI's pace.</summary>
        public const float SecondsPerCharacter = 0.06f;

        [Tooltip("Seconds of quiet after a line before the next one starts.")]
        public float cooldownSeconds = 1.2f;

        public event Action<string, float> LineStarted;   // the words, Clock

        public float Clock { get; private set; }
        /// <summary>Off: whoever owns it calls Step (the checks).</summary>
        public bool AutoStep { get; set; } = true;
        /// <summary>A line of his is being made or played, or he is busy with something else.</summary>
        public bool Speaking => making || Clock < playingUntil || (talker != null && talker.IsBusy);
        public int QueuedCount => queued != null ? 1 : 0;
        public string Queued => queued;
        /// <summary>The line waiting behind everything (After) until it starts; null when there is none.</summary>
        public string Waiting => after;
        public int LinesStarted { get; private set; }
        public string LastLine { get; private set; }
        public int HintsAsked { get; private set; }
        /// <summary>The kind of the last hint asked for (spoken or not).</summary>
        public CT_HintKind? LastHintKind { get; private set; }
        /// <summary>When the line now playing ends (Clock), as far as is known.</summary>
        public float PlayingUntil => playingUntil;

        SpeechToProxy talker;
        Func<VG_DialogueUI> fallback;
        string queued, after;
        bool queuedIsStory, making, prewarmed;
        float playingUntil = float.NegativeInfinity, quietSince = float.NegativeInfinity;
        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        readonly int[] nextVariant = new int[CT_FrameHints.Lines.Length];

        /// <summary>Who speaks, and where the words go when he can't (the steps' own dialogue box).</summary>
        public void Bind(SpeechToProxy talker, Func<VG_DialogueUI> fallback)
        {
            this.talker = talker;
            this.fallback = fallback;
        }

        /// <summary>A hint, after a release of the trigger. Its two wordings take turns.</summary>
        public void Hint(CT_HintKind kind)
        {
            HintsAsked++;
            LastHintKind = kind;
            if (queued != null && queuedIsStory) return;   // the story goes first; this hint would be stale behind it
            queued = CT_FrameHints.Line(kind, nextVariant[(int)kind]++);
            queuedIsStory = false;
        }

        /// <summary>A line of the story (CT_FrameQuest). It replaces a waiting hint.</summary>
        public void Story(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            queued = line;
            queuedIsStory = true;
        }

        /// <summary>A line that goes after whatever waits now and whatever is given before it starts (a hint, a story
        /// line): it is queued only when nothing else is, and kept until it has started.</summary>
        public void After(string line)
        {
            if (!string.IsNullOrEmpty(line)) after = line;
        }

        void Update() { if (AutoStep) Step(Time.deltaTime); }

        public void Step(float dt)
        {
            Clock += dt;
            if (queued == null && after != null) { queued = after; queuedIsStory = false; }   // a hint or a story line may still replace it
            if (Speaking) { quietSince = Clock; return; }
            if (queued == null || Clock - quietSince < cooldownSeconds) return;
            string line = queued;
            queued = null;
            Begin(line);
        }

        public static float ReadingSeconds(string text) => string.IsNullOrEmpty(text) ? 0f : text.Length * SecondsPerCharacter;

        void Begin(string text)
        {
            LinesStarted++;
            LastLine = text;
            if (text == after) after = null;
            playingUntil = Clock + ReadingSeconds(text);   // until the clip's own length is known
            LineStarted?.Invoke(text, Clock);
            if (Application.isPlaying && isActiveAndEnabled) StartCoroutine(Say(text));
        }

        IEnumerator Say(string text)
        {
            making = true;
            if (!clips.TryGetValue(text, out var clip) && VincentVoice.Enabled)
            {
                yield return VincentVoice.Speak(text, c => clip = c);   // null when his voice is not available
                if (clip != null) clips[text] = clip;
            }
            while (talker != null && talker.IsBusy) yield return null;   // the visitor started asking him meanwhile
            making = false;
            if (talker != null && talker.isActiveAndEnabled && talker.voice != null) talker.Say(clip, text);
            else { var ui = fallback?.Invoke(); if (ui != null) ui.Say("Vincent", text, clip); }
            playingUntil = Clock + (clip != null ? clip.length : ReadingSeconds(text));
        }

        /// <summary>Makes every hint's clip ahead, one at a time, so a release is answered without waiting for the
        /// voice. Once; play mode only.</summary>
        public void PrewarmHints()
        {
            if (prewarmed || !Application.isPlaying || !isActiveAndEnabled || !VincentVoice.Enabled) return;
            prewarmed = true;
            StartCoroutine(Prewarm());
        }

        IEnumerator Prewarm()
        {
            // the likeliest first: near the spot, then the four ways, then turning
            var order = new[] { CT_HintKind.Almost, CT_HintKind.Found, CT_HintKind.Left, CT_HintKind.Right,
                CT_HintKind.Forward, CT_HintKind.Back, CT_HintKind.TurnLeft, CT_HintKind.TurnRight };
            foreach (var kind in order)
                foreach (string text in CT_FrameHints.Lines[(int)kind])
                {
                    if (clips.ContainsKey(text)) continue;
                    AudioClip clip = null;
                    yield return VincentVoice.Speak(text, c => clip = c);
                    if (clip == null) yield break;   // his voice is not there: the words will show alone
                    clips[text] = clip;
                }
        }

        /// <summary>Clips made so far (for the checks and the probe).</summary>
        public int ClipsReady => clips.Count;
    }
}
