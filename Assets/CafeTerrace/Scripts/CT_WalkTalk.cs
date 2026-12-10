using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace InnerFrame.CafeTerrace
{
    /// <summary>
    /// What Vincent says as he walks the visitor out of the Café (2026-12-10): once the visitor has picked Follow on the
    /// way-on card and the exit flow is Walking (CT_ExitTrigger.Flow), his lines one after the other, on his walking
    /// figure. CT_ExitTrigger is not changed for this: it is only read (Flow, Lead).
    ///
    /// THE WALK IS SHORT: the gold rises after Flow.goldAfter seconds of walking (10). When the three lines with their
    /// gaps do not fit in that, the middle one is dropped (Fit), so the last still lands as the gold rises.
    ///
    /// WHERE THE VOICE COMES FROM: its own AudioSource on the figure that walks (Lead.body), with the 3D settings of his
    /// talker's voice. The talker itself is switched off by the Finish plate (CT_ExitTrigger.FinishVisit) and its
    /// AudioSource stays at the easel. The words go to a copy of the shared dialogue UI bound to his head, as the card's
    /// fallback is (CT_ExitTrigger.OpenChoice). It is made only when the walk starts and nothing is left to grab: a shown
    /// panel refuses grabs by a hand whose ray crosses it (VG_PanelInteraction).
    ///
    /// The clips are made (VincentVoice.Speak) WarmAfter seconds into the visit, long before the card. A line whose
    /// clip is not there in time is shown as text for its reading time. Each line waits for the one before on the
    /// AudioSource itself, with a real-time limit, so a stuck audio clock cannot hold the walk's words for ever.
    ///
    /// ALL THREE LINES ARE PLACEHOLDERS (Cici's demo copy). Serena: replace them here.
    /// </summary>
    public class CT_WalkTalk : MonoBehaviour
    {
        // ---- PLACEHOLDER LINES (for Serena to replace) -------------------------------------------------------------
        public const string LineCome = "Come. I will walk you out.";                                                                    // PLACEHOLDER
        public const string LineNight = "The night has more colour in it than the day. There is no black in this one — not a stroke."; // PLACEHOLDER
        public const string LineThisWay = "This way. Keep your eyes up.";                                                               // PLACEHOLDER
        public static readonly string[] PlaceholderLines = { LineCome, LineNight, LineThisWay };
        // -------------------------------------------------------------------------------------------------------------

        [Tooltip("Seconds of quiet between two lines.")] public float gapSeconds = 0.35f;
        /// <summary>Seconds into the visit after which the walking lines' clips are made (VincentVoice), ahead of the walk.</summary>
        public const float WarmAfter = 20f;

        /// <summary>The lines said on this walk, in order (set when it starts), and how many have started.</summary>
        public IReadOnlyList<string> Said => said;
        public int Started { get; private set; }
        public bool Finished { get; private set; }

        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        readonly List<string> said = new List<string>();
        CT_ExitTrigger exit;
        AudioSource source;
        VG_DialogueUI ui;
        float nextFind;
        bool warming, warmed, walking;

        /// <summary>Which of the lines to say when each takes `seconds` and there are `gap` seconds between two: all of
        /// them when that fits `within`, else all but the middle ones (the first and the last).</summary>
        public static int[] Fit(float[] seconds, float gap, float within)
        {
            float total = 0f;
            for (int i = 0; i < seconds.Length; i++) total += seconds[i] + (i > 0 ? gap : 0f);
            if (total <= within || seconds.Length <= 2)
            {
                var all = new int[seconds.Length];
                for (int i = 0; i < all.Length; i++) all[i] = i;
                return all;
            }
            return new[] { 0, seconds.Length - 1 };
        }

        void Update()
        {
            if (exit == null)
            {
                if (Time.unscaledTime < nextFind) return;
                nextFind = Time.unscaledTime + 1f;
                exit = FindAnyObjectByType<CT_ExitTrigger>();
                if (exit == null) return;
            }
            var flow = exit.Flow;
            if (flow == null || exit.Lead == null) return;   // no walk in this visit (not Follow Vincent, or no way on)
            // the clips ahead of the walk: WarmAfter seconds into the visit (clear of his first line), or at the latest as the
            // card is asked for. Made only when the card opens, a quick Follow left the first lines without a voice
            if (!warming && (Time.timeSinceLevelLoad >= WarmAfter || flow.Now != VG_ExitFlow.Beat.Waiting)) { warming = true; StartCoroutine(Warm()); }
            if (!walking && flow.Now == VG_ExitFlow.Beat.Walking) { walking = true; StartCoroutine(Talk(flow)); }
        }

        IEnumerator Warm()
        {
            foreach (string line in PlaceholderLines)
            {
                if (!VincentVoice.Enabled) break;
                AudioClip clip = null;
                yield return VincentVoice.Speak(line, c => clip = c);   // null when his voice is not available
                if (clip != null) clips[line] = clip;
            }
            warmed = true;
        }

        float Seconds(string line) => clips.TryGetValue(line, out var clip) && clip != null ? clip.length : CT_FrameVoice.ReadingSeconds(line);

        IEnumerator Talk(VG_ExitFlow flow)
        {
            // the first clip, or a second of real time: he does not walk off in silence waiting for the voice
            float until = Time.realtimeSinceStartup + 1f;
            while (!warmed && !clips.ContainsKey(LineCome) && Time.realtimeSinceStartup < until) yield return null;
            var seconds = new float[PlaceholderLines.Length];
            for (int i = 0; i < seconds.Length; i++) seconds[i] = Seconds(PlaceholderLines[i]);
            foreach (int i in Fit(seconds, gapSeconds, flow.goldAfter)) said.Add(PlaceholderLines[i]);
            Debug.Log($"[CT] walk talk: {said.Count} of {PlaceholderLines.Length} lines ({string.Join(" + ", seconds)} s, gap {gapSeconds}, within {flow.goldAfter} s of walking)" +
                      $"{(said.Count < PlaceholderLines.Length ? ": the middle one dropped" : "")}, voice clips ready {clips.Count}");
            MakeVoice();
            foreach (string line in said)
            {
                clips.TryGetValue(line, out var clip);
                Started++;
                Debug.Log($"[CT] walk line {Started} starts \"{line}\" clip {(clip != null ? clip.length.ToString("F2") : "none")} s, t={Time.time:F2} dsp={AudioSettings.dspTime:F2} beat {flow.Now}");
                if (source != null && clip != null) { source.clip = clip; source.Play(); }
                if (ui != null) ui.Say("Vincent", line, clip);
                float length = clip != null ? clip.length : CT_FrameVoice.ReadingSeconds(line);
                float limit = Time.realtimeSinceStartup + length + 1f;   // real time: a stuck audio clock does not hold the next line
                float textUntil = Time.unscaledTime + length;
                while (Time.realtimeSinceStartup < limit && (clip != null && source != null ? source.isPlaying : Time.unscaledTime < textUntil)) yield return null;
                Debug.Log($"[CT] walk line {Started} ends t={Time.time:F2} dsp={AudioSettings.dspTime:F2} beat {flow.Now}");
                float gapUntil = Time.unscaledTime + gapSeconds;
                while (Time.unscaledTime < gapUntil) yield return null;
            }
            if (ui != null) ui.EndSpeech();
            Finished = true;
        }

        /// <summary>His voice on the figure that walks, and the words above his head.</summary>
        void MakeVoice()
        {
            var body = exit.Lead.body;
            if (body == null) return;
            source = body.gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            var talker = FindAnyObjectByType<SpeechToProxy>(FindObjectsInactive.Include);
            var his = talker != null ? talker.voice : null;
            if (his != null)
            {
                source.outputAudioMixerGroup = his.outputAudioMixerGroup;
                source.volume = his.volume;
                source.spatialBlend = his.spatialBlend;
                source.rolloffMode = his.rolloffMode;
                source.minDistance = his.minDistance;
                source.maxDistance = his.maxDistance;
                source.spread = his.spread;
                source.dopplerLevel = his.dopplerLevel;
            }
            else source.spatialBlend = 1f;
            var caption = Resources.Load<VanGoghCaption>("VG_Caption");   // where the shared UI prefab is kept (as CT_ExitTrigger)
            if (caption == null || caption.dialogue == null) return;
            ui = Instantiate(caption.dialogue, transform);
            var settings = Resources.Load<VG_DialogueSettings>(CT_FrameQuest.DialogueSettingsName);
            if (settings != null) ui.settings = settings;
            ui.Voice = source;
            ui.BindVincent(body, body, 1.99f);
        }
    }
}
