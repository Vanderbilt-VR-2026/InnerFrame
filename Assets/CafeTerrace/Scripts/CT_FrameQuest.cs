using System;
using System.Collections;
using UnityEngine;

namespace InnerFrame.CafeTerrace
{
    public enum CT_FrameStep { TakeTheFrame, FindThePainting, NightWithoutBlack }

    /// <summary>
    /// The Cafe Terrace's steps around the perspective frame, shaped like SN_Game: an enum, TitleFor / HintFor, the
    /// conditions in Step(dt), and Enter, which logs "[CT] &lt;step&gt; t=&lt;seconds&gt;", raises StepEntered and sets the hint.
    ///   Take the frame  ->  Find where the painting is  ->  A night without black
    /// Nothing here can fail: a frame planted in the wrong place gets one line from Vincent and can be pulled out again.
    ///
    /// The hint is the shared dialogue UI's hint (VG_DialogueUI.SetHint), on this scene's own instance of it, because
    /// Vincent's caption rewrites its own hint slot every frame. It names the input: hold the trigger to look through
    /// the frame, A to plant it. His lines go through CT_FrameVoice, the one channel he also gives his hints on, so a
    /// story line and a hint never overlap (VincentVoice.Speak for the clip, SpeechToProxy.Say to play it).
    ///
    /// THE FOUR LINES AND THE THREE HINT LINES BELOW ARE PLACEHOLDERS, written by the build, not by the writer.
    /// Serena: replace them here.
    /// </summary>
    public class CT_FrameQuest : MonoBehaviour
    {
        // ---- PLACEHOLDER LINES (for Serena to replace) -------------------------------------------------------------
        public const string LineTake = "Here, take my frame. Come and stand where I stand.";                                   // PLACEHOLDER
        public const string LineFind = "Walk with it. When the picture and the square agree, set it in the ground.";            // PLACEHOLDER
        public const string LinePlantedWrong = "Not from there, I think. Pull it up and look again. There is no hurry.";        // PLACEHOLDER
        public const string LinePlantedRight = "There. A night without black: only blue, and violet, and green.";               // PLACEHOLDER
        public static readonly string[] PlaceholderLines = { LineTake, LineFind, LinePlantedWrong, LinePlantedRight };
        // -------------------------------------------------------------------------------------------------------------

        public static string TitleFor(CT_FrameStep s)
        {
            switch (s)
            {
                case CT_FrameStep.TakeTheFrame: return "Take the frame";
                case CT_FrameStep.FindThePainting: return "Find where the painting is";
                default: return "A night without black";
            }
        }

        // {A} draws the A button in a circle (VG_DialogueUI.SetHint)
        public static string HintFor(CT_FrameStep s)
        {
            switch (s)
            {
                case CT_FrameStep.TakeTheFrame: return "Grip the frame beside Vincent";                  // PLACEHOLDER
                case CT_FrameStep.FindThePainting: return "Hold the trigger to look; press {A} to plant";  // PLACEHOLDER
                default: return "Look through the frame where it stands";                              // PLACEHOLDER
            }
        }

        static string LineFor(CT_FrameStep s) =>
            s == CT_FrameStep.TakeTheFrame ? LineTake : s == CT_FrameStep.FindThePainting ? LineFind : LinePlantedRight;

        [Tooltip("Seconds after arriving before his first line.")] public float firstLineDelay = 2f;

        public event Action<CT_FrameStep, float> StepEntered;
        public CT_FrameStep State { get; private set; }
        public float Clock { get; private set; }
        public string HintTitle { get; private set; }
        public string HintLine { get; private set; }
        /// <summary>The last line given to Vincent (said once he is free; in edit mode only recorded).</summary>
        public string LastLine { get; private set; }
        public int LinesGiven { get; private set; }
        /// <summary>Off: whoever owns it calls Step (the checks).</summary>
        public bool AutoStep { get; set; } = true;
        public bool Bound => frame != null;
        /// <summary>This scene's own dialogue UI (for the hint; and Vincent's words when he can't speak).</summary>
        public VG_DialogueUI UI => ui;

        CT_PerspectiveFrame frame;
        SpeechToProxy talker;
        CT_FrameVoice voice;
        VG_DialogueUI ui;
        string pending;
        float pendingAt;
        Coroutine speaking;

        /// <summary>The frame to watch, who speaks and the channel he speaks on (null: straight to him, as before
        /// the hints). Called once by CT_FrameBootstrap.</summary>
        public void Bind(CT_PerspectiveFrame frame, SpeechToProxy talker, CT_FrameVoice voice = null)
        {
            if (this.frame != null) this.frame.OnPlantedWrong.RemoveListener(PlantedWrong);
            this.frame = frame;
            this.talker = talker;
            this.voice = voice;
            if (frame == null) return;
            frame.OnPlantedWrong.AddListener(PlantedWrong);
            Clock = 0f;
            Enter(CT_FrameStep.TakeTheFrame);
            pendingAt = firstLineDelay;
        }

        void OnDestroy() { if (frame != null) frame.OnPlantedWrong.RemoveListener(PlantedWrong); }

        void Update() { if (AutoStep) Step(Time.deltaTime); }

        public void Step(float dt)
        {
            if (frame == null) return;
            Clock += dt;
            switch (State)
            {
                case CT_FrameStep.TakeTheFrame:
                    if (frame.Carry.Held || frame.Carry.Planted) Enter(CT_FrameStep.FindThePainting);
                    break;
                case CT_FrameStep.FindThePainting:
                    if (frame.State == CT_FrameState.Planted && frame.PlantedCorrect) Enter(CT_FrameStep.NightWithoutBlack);
                    break;
            }
            if (pending != null && Clock >= pendingAt && voice != null)
            {
                voice.Story(pending);   // the channel waits for him to be free, and for the cooldown
                pending = null;
            }
            else if (pending != null && Clock >= pendingAt && (talker == null || !talker.IsBusy) && Application.isPlaying)
            {
                if (speaking != null) StopCoroutine(speaking);
                speaking = StartCoroutine(Speak(pending));
                pending = null;
            }
        }

        void Enter(CT_FrameStep s)
        {
            State = s;
            Debug.Log($"[CT] {s} t={Clock:F1}");
            StepEntered?.Invoke(s, Clock);
            SetHint(TitleFor(s), HintFor(s));
            Give(LineFor(s));
        }

        void PlantedWrong() { if (State == CT_FrameStep.FindThePainting) Give(LinePlantedWrong); }

        void Give(string line) { LastLine = pending = line; pendingAt = Clock; LinesGiven++; }

        void SetHint(string title, string line)
        {
            HintTitle = title; HintLine = line;
            if (!Application.isPlaying) return;
            if (ui == null)
            {
                var caption = Resources.Load<VanGoghCaption>("VG_Caption");   // where the shared UI prefab is kept (as CT_ExitTrigger)
                if (caption == null || caption.dialogue == null) return;
                ui = Instantiate(caption.dialogue, transform);
            }
            ui.SetHint(title, line);
        }

        IEnumerator Speak(string text)
        {
            AudioClip clip = null;
            if (VincentVoice.Enabled) yield return VincentVoice.Speak(text, c => clip = c);   // null when his voice is not available
            while (talker != null && talker.IsBusy) yield return null;                         // never over the visitor's own question
            if (talker != null && talker.isActiveAndEnabled && talker.voice != null) talker.Say(clip, text);
            else if (ui != null) ui.Say("Vincent", text, clip);
            speaking = null;
        }
    }
}
