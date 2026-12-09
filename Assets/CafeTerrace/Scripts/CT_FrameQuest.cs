using System;
using System.Collections;
using UnityEngine;

namespace InnerFrame.CafeTerrace
{
    public enum CT_FrameStep { TakeTheFrame, FindThePainting, NightWithoutBlack }

    /// <summary>What the hint shows, from the frame and the hand. Each is one title (the goal) and one line (the action).</summary>
    public enum CT_FrameHint
    {
        None,          // the frame is not in a hand and not planted right: no hint at all
        ReadyToLook,   // A: in a hand, not looked through since it was taken
        Looking,       // B: the trigger held
        Looked,        // C: in a hand, looked through at least once since it was taken, the trigger not held
        PlantedRight,  // D: planted where the painter stood
    }

    /// <summary>
    /// The Cafe Terrace's steps around the perspective frame, shaped like SN_Game: an enum, the conditions in Step(dt),
    /// and Enter, which logs "[CT] &lt;step&gt; t=&lt;seconds&gt;", raises StepEntered and gives Vincent his line.
    ///   Take the frame  ->  Find where the painting is  ->  A night without black
    /// Nothing here can fail: a frame planted in the wrong place gets one line from Vincent and can be pulled out again.
    ///
    /// THE HINT follows the frame and the hand, not the step (HintFor): one title, the goal, and one smaller line
    /// under it, the action, never more. While the trigger is held it says "Release to hear Vincent": his direction
    /// comes only when the trigger is let go, and a visitor who is not told so may hold it for good. Taken and not
    /// planted right, nothing shows. It is the shared dialogue UI's hint (VG_DialogueUI.SetHint, called, not
    /// changed), on this scene's own instance of it, because Vincent's caption rewrites its own hint slot every
    /// frame; with the Cafe's settings (Resources/CT_Dialogue_CafeTerrace, made from VG_Dialogue_StarryNight by
    /// CT_FrameSetup.MakeDialogueSettings).
    ///
    /// WHERE IT SHOWS: just above the frame, on the line of sight past its top bar (HintPlace), at the settings'
    /// own distance, so its size is the designed one. Not the shared UI's default: that places a panel once, in
    /// front of the head, when it is first shown, and never moves it again, so a hint shown on taking the frame
    /// stays where the frame was taken while the visitor walks off to look for the place, and "Release to hear
    /// Vincent" would change on a plate behind them. Snapped in front of the head instead, it would lie over the
    /// opening (the plate draws over everything), on the very view the visitor is comparing. So the UI's
    /// FollowHead is off ("contextual instructions placed beside an object in the world") and this places it.
    ///
    /// His lines go through CT_FrameVoice, the one channel he also gives his
    /// hints on, so a story line and a hint never overlap (VincentVoice.Speak for the clip, SpeechToProxy.Say to play it).
    ///
    /// THE FOUR LINES AND THE HINT TEXTS BELOW ARE PLACEHOLDERS, written by the build, not by the writer.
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

        // ---- PLACEHOLDER HINTS (for Serena to replace): a title (the goal), a line under it (the action) ----------
        // {A} draws the A button in a circle (VG_DialogueUI.SetHint)
        public const string TitleFind = "Find where the painting is";                                // PLACEHOLDER
        public const string TitlePlanted = "Look through the frame";                                 // PLACEHOLDER
        public const string LineHoldToLook = "Hold the trigger to look through";                     // PLACEHOLDER
        public const string LineRelease = "Release to hear Vincent";                                 // PLACEHOLDER
        public const string LinePlantOrPutDown = "Press {A} to plant it here · let go to put it down"; // PLACEHOLDER
        public const string LinePullOut = "Grab the frame to pull it out";                           // PLACEHOLDER
        // -------------------------------------------------------------------------------------------------------------

        /// <summary>Where this scene's hint and fallback captions take their placement and look (a VG_DialogueSettings in Resources).</summary>
        public const string DialogueSettingsName = "CT_Dialogue_CafeTerrace";

        /// <summary>The hint for a frame `held` or `planted` (and if so, `plantedRight`), the trigger held (`looking`),
        /// and whether it has been looked through since it was last taken.</summary>
        public static CT_FrameHint HintFor(bool held, bool planted, bool plantedRight, bool looking, bool lookedSinceTaken)
        {
            if (planted) return plantedRight ? CT_FrameHint.PlantedRight : CT_FrameHint.None;
            if (!held) return CT_FrameHint.None;
            if (looking) return CT_FrameHint.Looking;
            return lookedSinceTaken ? CT_FrameHint.Looked : CT_FrameHint.ReadyToLook;
        }

        /// <summary>The title and the line for a hint; both null for None.</summary>
        public static (string title, string line) TextFor(CT_FrameHint h)
        {
            switch (h)
            {
                case CT_FrameHint.ReadyToLook: return (TitleFind, LineHoldToLook);
                case CT_FrameHint.Looking: return (TitleFind, LineRelease);
                case CT_FrameHint.Looked: return (TitleFind, LinePlantOrPutDown);
                case CT_FrameHint.PlantedRight: return (TitlePlanted, LinePullOut);
                default: return (null, null);
            }
        }

        /// <summary>The hint's lower edge is on the line of sight through this point: above the opening's top edge by
        /// the 4 cm top bar and 3 cm of air, in player metres.</summary>
        public const float HintAboveOpening = 0.07f;

        /// <summary>Where the hint's plate goes, seen from `eye`: its lower edge on the line to `aboveFrame`, at
        /// `distance` (the dialogue settings' own, which its size is designed for), upright, facing the eye.</summary>
        public static (Vector3 lowerEdge, Quaternion facing) HintPlace(Vector3 eye, Vector3 aboveFrame, float distance)
        {
            Vector3 forward = aboveFrame - eye;
            forward = forward.sqrMagnitude > 1e-8f ? forward.normalized : Vector3.forward;
            Vector3 up = Vector3.ProjectOnPlane(Vector3.up, forward);
            if (up.sqrMagnitude < 0.001f) up = Vector3.ProjectOnPlane(Vector3.forward, forward);
            return (eye + forward * distance, Quaternion.LookRotation(forward, up.normalized));
        }

        static string LineFor(CT_FrameStep s) =>
            s == CT_FrameStep.TakeTheFrame ? LineTake : s == CT_FrameStep.FindThePainting ? LineFind : LinePlantedRight;

        [Tooltip("Seconds after arriving before his first line.")] public float firstLineDelay = 2f;

        public event Action<CT_FrameStep, float> StepEntered;
        public CT_FrameStep State { get; private set; }
        public float Clock { get; private set; }
        /// <summary>The hint now, and its title and line as given to the UI (null, null: hidden).</summary>
        public CT_FrameHint Hint { get; private set; }
        public string HintTitle { get; private set; }
        public string HintLine { get; private set; }
        /// <summary>Looked through (the trigger pressed) since the frame was last taken or pulled out.</summary>
        public bool LookedSinceTaken { get; private set; }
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
        RectTransform plate;
        readonly Vector3[] corners = new Vector3[4];
        string pending;
        float pendingAt;
        Coroutine speaking;

        /// <summary>The frame to watch, who speaks and the channel he speaks on (null: straight to him, as before
        /// the hints). Called once by CT_FrameBootstrap.</summary>
        public void Bind(CT_PerspectiveFrame frame, SpeechToProxy talker, CT_FrameVoice voice = null)
        {
            Unbind();
            this.frame = frame;
            this.talker = talker;
            this.voice = voice;
            if (frame == null) return;
            frame.OnPlantedWrong.AddListener(PlantedWrong);
            frame.LookStarted += Looked;
            frame.Carry.Taken += NewCarry;
            frame.Carry.PulledUp += NewCarry;
            Clock = 0f;
            LookedSinceTaken = false;
            Enter(CT_FrameStep.TakeTheFrame);
            pendingAt = firstLineDelay;
            ShowHint(true);
        }

        void Unbind()
        {
            if (frame == null) return;
            frame.OnPlantedWrong.RemoveListener(PlantedWrong);
            frame.LookStarted -= Looked;
            frame.Carry.Taken -= NewCarry;
            frame.Carry.PulledUp -= NewCarry;
        }

        void OnDestroy() => Unbind();

        void Looked() => LookedSinceTaken = true;
        void NewCarry() => LookedSinceTaken = false;

        void Update() { if (AutoStep) Step(Time.deltaTime); }

        // after the hand and the head have moved this frame
        void LateUpdate() { if (AutoStep) PlaceHint(); }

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
            ShowHint(false);
            if (ui != null && !ui.autoStep) { ui.Step(dt); PlaceHint(); }   // in edit mode (the checks) nobody else steps it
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
            Give(LineFor(s));
        }

        void PlantedWrong() { if (State == CT_FrameStep.FindThePainting) Give(LinePlantedWrong); }

        void Give(string line) { LastLine = pending = line; pendingAt = Clock; LinesGiven++; }

        /// <summary>The hint for the frame as it is now; given to the UI only when it changes (or `force`).</summary>
        void ShowHint(bool force)
        {
            var h = HintFor(frame.Carry.Held, frame.Carry.Planted, frame.PlantedCorrect, frame.Looking, LookedSinceTaken);
            if (h == Hint && !force) return;
            Hint = h;
            (HintTitle, HintLine) = TextFor(h);
            var view = MakeUI();
            if (view != null) view.SetHint(HintTitle ?? "", HintLine);   // a null line hides the whole hint, title and all
            PlaceHint();
        }

        /// <summary>Puts the shown hint above the frame, as seen from the head (HintPlace).</summary>
        void PlaceHint()
        {
            if (ui == null || frame == null || Hint == CT_FrameHint.None || frame.overlay == null || ui.settings == null) return;
            var head = frame.CurrentHead;
            if (head == null) return;
            if (plate == null)
            {
                var hint = ui.LayoutRoot.GetComponentInChildren<VG_Hint>(true);
                if (hint == null) return;
                plate = hint.transform.Find("Plate") as RectTransform ?? hint.transform as RectTransform;
            }
            var opening = frame.overlay.transform;
            Vector3 above = opening.TransformPoint(0f, 0.5f, 0f) + opening.up * HintAboveOpening * frame.MetresToWorld;
            // the distance as the shared follow group uses it, so the plate keeps the size it was designed at
            var (lowerEdge, facing) = HintPlace(head.position, above, Mathf.Clamp(ui.settings.distance, 0.6f, 1.8f));
            var canvas = ui.DisplayCanvas.transform;
            canvas.rotation = facing;
            plate.GetWorldCorners(corners);   // the plate's own lower edge onto the line, not the canvas's origin
            canvas.position += lowerEdge - (corners[0] + corners[3]) * 0.5f;
        }

        /// <summary>This scene's own copy of the shared dialogue UI, with the Cafe's settings. Also in edit mode, so the
        /// checks read what it shows; there nobody steps it but Step.</summary>
        VG_DialogueUI MakeUI()
        {
            if (ui != null) return ui;
            var caption = Resources.Load<VanGoghCaption>("VG_Caption");   // where the shared UI prefab is kept (as CT_ExitTrigger)
            if (caption == null || caption.dialogue == null) return null;
            ui = Instantiate(caption.dialogue, transform);
            var settings = Resources.Load<VG_DialogueSettings>(DialogueSettingsName);
            if (settings != null) ui.settings = settings;   // before its first SetHint: it lays itself out then
            else Debug.LogWarning($"[CT] No Resources/{DialogueSettingsName}: the frame's hint uses the shared UI's own settings.", this);
            ui.autoStep = Application.isPlaying;
            ui.FollowHead = false;   // placed beside the frame by PlaceHint, not once in front of the head
            ui.Prewarm(new[] { TitleFind, TitlePlanted, LineHoldToLook, LineRelease, LinePlantOrPutDown, LinePullOut });
            return ui;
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
