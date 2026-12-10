using System;
using System.Collections;
using UnityEngine;

namespace InnerFrame.CafeTerrace
{
    public enum CT_FrameStep { TakeTheFrame, FindThePainting, NightWithoutBlack }

    /// <summary>What the hint shows, from the frame and the hand. Each is one title (the goal) and one line (the action).</summary>
    public enum CT_FrameHint
    {
        None,          // the frame is not in a hand and not planted: no hint at all
        ReadyToLook,   // A: in a hand, not looked through since it was taken
        Looking,       // B: the trigger held
        Looked,        // C: in a hand, looked through at least once since it was taken, the trigger not held
        PlantedRight,  // D: planted where the painter stood
        PlantedWrong,  // E: planted somewhere else (not in a hand): what to do now, once Vincent's one line has gone
        Refused,       // F: let go where it cannot stand (no ground within reach): it has gone back to its rest. E's text,
                       //    for refusedHintSeconds, so the frame leaving the hand is never silent (see CT_FrameCarry)
        FinishWaits,   // G: the visitor pressed Finish, and Vincent's ask waits for the coffee (CT_Coffee.FinishWait: the cup
                       //    in a hand, or Vincent on his way back): said, never silent. Whatever the frame is doing
        Untaken,       // H: the frame at its rest, the goal not found yet: the task (the first step's title) and how to take it.
                       //    Before 2026-12-10 this was None: nothing said what the visit was for until the frame was in a hand
    }

    /// <summary>
    /// The Cafe Terrace's steps around the perspective frame, shaped like SN_Game: an enum, the conditions in Step(dt),
    /// and Enter, which logs "[CT] &lt;step&gt; t=&lt;seconds&gt;", raises StepEntered and gives Vincent his line.
    ///   Take the frame  ->  Find where the painting is  ->  A night without black
    /// Nothing here can fail: a frame planted in the wrong place gets one line from Vincent and can be pulled out again.
    ///
    /// THE TASK AND THE STEPS (2026-12-10, from the 12/09 Quest pass: "the player is never told what the task is"; the
    /// words are Cici's approved demo copy, still placeholders for Serena). Vincent's first line, as he hands over the
    /// frame, says what the visit is for (LineTake: he painted this from one spot, find where he stood), and the plate
    /// shows the first step from the start, before the frame is taken (hint H). Each title names the step, Starry Night
    /// style (SN_Game.TitleFor), and each line what to do (StepTitles, in order):
    ///   take Vincent's frame (H) -> find where he stood (A) -> look through it (B) -> stand it there (C) -> found (D)
    ///   -> have a coffee with Vincent (D, the coffee under way) -> finish by his easel (D, he is home).
    /// A WRONG PLANT gets one line from him (LinePlantedWrong) and E on the plate: not here, walk a little, try again.
    /// Scoring asks only where the visitor stands (CT_PerspectiveFrame), so there is one kind of miss. THE SECOND WRONG
    /// PLANT IN A VISIT (GhostAfterMisses; only plants scored wrong count, refusals and right plants do not) stands a
    /// golden ghost of the frame at the found pose (CT_FrameGhost), his line for it is LineGhost, and from then until the
    /// goal is found E, A and C's line is LineGoldenOutline. Once shown it stays.
    ///
    /// THE HINT follows the frame and the hand, not the step (HintFor): one title, the goal, and one smaller line
    /// under it, the action, never more. While the trigger is held it says "Release to hear Vincent": his direction
    /// comes only when the trigger is let go, and a visitor who is not told so may hold it for good. From the first
    /// moment in a hand (A) it also names how to plant it: letting go, or A (a let-go plants it, CT_FrameCarry). Not in a
    /// hand and not planted, nothing shows, but for a few seconds after a let-go that was refused (F: nowhere to stand,
    /// and it went back to its rest), which says "Not quite here" as a wrong plant does (E): before 2026-12-09 that
    /// moment was silent, and on a headset it read as "it always falls back". Planted right (D), its line has a second clause
    /// naming Charlyne's Finish plate as the way to move on (LineMoveOn). Text only: a correct plant presses nothing and
    /// calls nothing of her exit, because her FinishVisit also turns his talker off for the rest of the visit, and his
    /// spoken directions are this mechanic's loop. It is the shared dialogue UI's hint (VG_DialogueUI.SetHint, called, not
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
    /// VINCENT'S OWN HINT ("Hold (B) to ask Vincent", his caption's, shown within 4 m of him) is put away while the
    /// frame is in a hand or the visitor looks through it planted right (KeepVincentsHint), and given back when
    /// neither: it is placed once in front of the head and draws over everything, so it lay over the opening while
    /// the visitor compared the picture with the square. Only through the shared UI's own calls (DismissHint,
    /// RestoreDismissed), VanGoghCaption unchanged; his words (subtitles) are not touched. Given back means placed
    /// again in front of the head (RestoreDismissed snaps his panel there), which is why it waits until the visitor
    /// has left the planted view: at the plant itself it would land on the opening. His later words come up in that
    /// same place (a line does not move his panel while his caption has a hint), so after the frame left the hand at
    /// the painter's spot without the planted view (measured before 2026-12-09 for a let-go, which then sent it back)
    /// they lie over the lower part of the opening the next time he speaks there (not worked around: that is the shared
    /// UI's to change). A hint the visitor closed themselves is not given back by this.
    ///
    /// THE OBJECTIVE RESOLVES (2026-12-09, the coffee ending): once the frame has been planted right (NightWithoutBlack),
    /// the frame back in a hand no longer shows the open goal "Find where the painting is" (A, B, C): it is found, and
    /// the title says so (TitleFound). Before that, nothing changed.
    /// FINISH WAITING (G): CT_Coffee delays Charlyne's ask while the cup is in a hand or Vincent is away for the coffee;
    /// a Finish pressed then is answered on this plate (TitleCupFirst or TitleVincentComing), in front of the head, not
    /// above the frame: never a press that does nothing (as the refused let-go was before F).
    ///
    /// His lines go through CT_FrameVoice, the one channel he also gives his
    /// hints on, so a story line and a hint never overlap (VincentVoice.Speak for the clip, SpeechToProxy.Say to play it).
    ///
    /// THE SIX LINES AND THE HINT TEXTS BELOW ARE PLACEHOLDERS, written by the build, not by the writer.
    /// Serena: replace them here. LineOffer is his line when he holds out the painting (CT_Parchment), the first time
    /// the trigger is let go; CT_FrameBootstrap gives it, after that release's direction (CT_FrameVoice.After).
    /// </summary>
    public class CT_FrameQuest : MonoBehaviour
    {
        // ---- PLACEHOLDER LINES (for Serena to replace) -------------------------------------------------------------
        // the task, as he hands over the frame: what the visit is for, not which button to press
        public const string LineTake = "I painted this terrace from one spot, and one spot only. Take my frame — find where I stood."; // PLACEHOLDER
        public const string LineFind = "Walk with it. When the picture and the square agree, set it in the ground.";            // PLACEHOLDER
        public const string LinePlantedWrong = "Not here. Walk a little, and try again.";                                       // PLACEHOLDER
        public const string LinePlantedRight = "There. A night without black: only blue, and violet, and green.";               // PLACEHOLDER
        public const string LineOffer = "And take this, the painting as I made it. Hold it up beside the frame.";               // PLACEHOLDER
        public const string LineGhost = "Here. This is where I stood.";                                                         // PLACEHOLDER
        /// <summary>His correction for a wrong plant when the way is known (2026-12-10, Cici's structure; Serena owns the
        /// words): {0} is Way, the same words the plate ends with. LinePlantedWrong is said only with no head to measure from.</summary>
        public const string LinePlantedWrongWay = "Not there. {0}.";                                                           // PLACEHOLDER
        public static readonly string[] PlaceholderLines = { LineTake, LineFind, LinePlantedWrong, LinePlantedRight, LineOffer, LineGhost };

        // ---- PLACEHOLDER HINTS (for Serena to replace): a title (the goal), a line under it (the action) ----------
        // {A} draws the A button in a circle (VG_DialogueUI.SetHint). Each title names the step (StepTitles), each line its control
        // H, the first step, before the frame is taken (Vincent says the task in LineTake)
        public const string TitleTask = "Take Vincent's frame";                                      // PLACEHOLDER
        public const string LineTakeFrame = "Reach out and take it.";                                // PLACEHOLDER
        public const string TitleFind = "Find where he stood";                                       // PLACEHOLDER
        public const string TitleLook = "Look through it";                                           // PLACEHOLDER
        public const string TitleStand = "Stand it there";                                           // PLACEHOLDER
        public const string LineHoldToLook = "Hold the trigger to look through.";                    // PLACEHOLDER
        public const string LineRelease = "Release to hear Vincent";                                 // PLACEHOLDER
        // C. Letting go plants it (CT_FrameCarry), so the gesture people make comes first and A second
        public const string LinePlantOrPutDown = "Let go to stand it here · or press {A}";          // PLACEHOLDER
        public const string LinePullOut = "Grab the frame to pull it out";                           // PLACEHOLDER
        // F, a let-go refused (no ground to stand it on)
        public const string TitleNotHere = "Not quite here";                                         // PLACEHOLDER
        public const string LineTryAgain = "Grab the frame and try again";                           // PLACEHOLDER
        // E, planted wrong (one kind of miss: where the visitor stands)
        public const string TitleWrong = "Not here";                                                 // PLACEHOLDER
        public const string LineWalkOn = "Walk a little, and try again.";                            // PLACEHOLDER
        // E, A and C's line once the golden ghost stands and the goal is not found yet
        public const string LineGoldenOutline = "Stand the frame in the golden outline.";            // PLACEHOLDER
        // D's second clause: the way on is Charlyne's own Finish plate by the painter's spot (CT_ExitTrigger, its label
        // "Finish visiting the café"). Text only: nothing here presses it or calls her exit (see the class summary)
        public const string LineMoveOn = "press Finish visiting the café";                          // PLACEHOLDER
        public const string LinePlantedRightHint = LinePullOut + " · " + LineMoveOn;               // D: two clauses, as LinePlantOrPutDown has
        // D's title, and A, B and C's once the frame has been planted right: the goal is found, so the title no longer asks for it
        public const string TitleFound = "You found where he stood.";                                // PLACEHOLDER
        // D while the coffee is under way (CT_Coffee: he walks to his table, sets the cup down, waits), then once he is
        // home again. The way on stays in the line: the coffee is optional
        public const string TitleCoffee = "Have a coffee with Vincent";                              // PLACEHOLDER
        public const string LineCoffeeCup = "Grab the cup and lift it to drink · " + LineMoveOn;     // PLACEHOLDER
        public const string TitleFinish = "Finish by his easel";                                     // PLACEHOLDER
        public const string LineFinish = "Point at Finish visiting the café and pull the trigger";   // PLACEHOLDER
        /// <summary>The steps' titles, in the order a visit meets them (the first is the task).</summary>
        public static readonly string[] StepTitles = { TitleTask, TitleFind, TitleLook, TitleStand, TitleFound, TitleCoffee, TitleFinish };
        // G: Finish pressed while the ask waits for the coffee (CT_Coffee.FinishWait)
        public const string TitleCupFirst = "Put the cup down first";                               // PLACEHOLDER
        public const string TitleVincentComing = "Vincent is coming back";                          // PLACEHOLDER
        public const string LineThenHeAsks = "Then he will ask you";                                // PLACEHOLDER
        // -------------------------------------------------------------------------------------------------------------

        /// <summary>Where this scene's hint and fallback captions take their placement and look (a VG_DialogueSettings in Resources).</summary>
        public const string DialogueSettingsName = "CT_Dialogue_CafeTerrace";

        /// <summary>The hint for a frame `held` or `planted` (and if so, `plantedRight`), the trigger held (`looking`),
        /// whether it has been looked through since it was last taken, and whether a let-go was just `refused` (it went
        /// back to its rest: there was nowhere to stand it).</summary>
        public static CT_FrameHint HintFor(bool held, bool planted, bool plantedRight, bool looking, bool lookedSinceTaken, bool refused = false,
            CT_FinishWait finishWait = CT_FinishWait.None, bool task = false)
        {
            // a Finish that waits is answered whatever the frame is doing: it is what the visitor has just done
            if (finishWait != CT_FinishWait.None) return CT_FrameHint.FinishWaits;
            // planted wrong is not left blank: after Vincent's one line for it, a visitor who has stepped back has nothing else to go on
            if (planted) return plantedRight ? CT_FrameHint.PlantedRight : CT_FrameHint.PlantedWrong;
            // at its rest: the task while the goal is still to find (`task`), else nothing
            if (!held) return refused ? CT_FrameHint.Refused : task ? CT_FrameHint.Untaken : CT_FrameHint.None;
            if (looking) return CT_FrameHint.Looking;
            return lookedSinceTaken ? CT_FrameHint.Looked : CT_FrameHint.ReadyToLook;
        }

        /// <summary>The title and the line for a hint; both null for None.</summary>
        public static (string title, string line) TextFor(CT_FrameHint h)
        {
            switch (h)
            {
                case CT_FrameHint.Untaken: return (TitleTask, LineTakeFrame);
                case CT_FrameHint.ReadyToLook: return (TitleFind, LineHoldToLook);
                case CT_FrameHint.Looking: return (TitleLook, LineRelease);
                case CT_FrameHint.Looked: return (TitleStand, LinePlantOrPutDown);
                case CT_FrameHint.PlantedRight: return (TitleFound, LinePlantedRightHint);
                case CT_FrameHint.PlantedWrong: return (TitleWrong, LineWalkOn);
                // a refused let-go reuses E's words: "Not quite here" is what happened and "Grab the frame and try again"
                // what to do (it is back beside Vincent). Not Vincent's LinePlantedWrong: "Pull it up" names nothing here
                case CT_FrameHint.Refused: return (TitleNotHere, LineTryAgain);
                case CT_FrameHint.FinishWaits: return (TitleCupFirst, LineThenHeAsks);
                default: return (null, null);
            }
        }

        /// <summary>The title and the line as shown: TextFor, with the goal found once the frame has been planted right
        /// (`resolved`: A, B and C say TitleFound), G's title by why the Finish waits, E, A and C's line once the golden
        /// ghost stands and the goal is not found (`ghost`: stand it in the golden outline), and D's by the coffee (`coffee`: under way, have a coffee with him; he is home again, finish by his easel).</summary>
        public static (string title, string line) TextFor(CT_FrameHint h, bool resolved, CT_FinishWait finishWait,
            bool ghost = false, CT_CoffeeStep coffee = CT_CoffeeStep.Waiting)
        {
            var (title, line) = TextFor(h);
            if (resolved && (h == CT_FrameHint.ReadyToLook || h == CT_FrameHint.Looking || h == CT_FrameHint.Looked)) title = TitleFound;
            if (h == CT_FrameHint.FinishWaits && finishWait == CT_FinishWait.VincentComing) title = TitleVincentComing;
            if (ghost && !resolved && (h == CT_FrameHint.PlantedWrong || h == CT_FrameHint.ReadyToLook || h == CT_FrameHint.Looked)) line = LineGoldenOutline;
            if (h == CT_FrameHint.PlantedRight)
            {
                if (coffee == CT_CoffeeStep.Walking || coffee == CT_CoffeeStep.SettingDown || coffee == CT_CoffeeStep.AtTable) (title, line) = (TitleCoffee, LineCoffeeCup);
                else if (coffee == CT_CoffeeStep.WalkingBack || coffee == CT_CoffeeStep.Home) (title, line) = (TitleFinish, LineFinish);
            }
            return (title, line);
        }

        /// <summary>WHICH WAY TO GO (2026-12-10): while the painting is still to find and the frame is in a hand or planted
        /// wrong, the line ends with where his spot is from the visitor's FACE (`spot`: CT_FrameHints.SpotFromHead, x to the
        /// right, y ahead, player metres) and roughly how far, e.g. "… · Go left, a few steps". Nothing is added inside the
        /// plant's region (CT_PerspectiveFrame.PlantRadius), or with no head. The same plate; it changes as they move.</summary>
        public static string WithWay(string line, CT_FrameHint h, bool resolved, Vector2? spot)
        {
            if (line == null || resolved || spot == null) return line;
            if (h != CT_FrameHint.PlantedWrong && h != CT_FrameHint.ReadyToLook && h != CT_FrameHint.Looked) return line;
            string way = Way(spot.Value);
            return way == null ? line : line + " · " + way;
        }

        /// <summary>"Go left, a few steps" and the like, for his spot at `spot` from the face; null within the plant's region.</summary>
        public static string Way(Vector2 spot)
        {
            float d = spot.magnitude;
            if (d <= CT_PerspectiveFrame.PlantRadius) return null;
            string dir = Mathf.Abs(spot.x) >= Mathf.Abs(spot.y) ? (spot.x >= 0f ? "right" : "left") : (spot.y >= 0f ? "forward" : "back");
            string far = d <= 2f ? "a step or two" : d <= 4f ? "a few steps" : "further";
            return $"Go {dir}, {far}";
        }

        /// <summary>The wrong plants in a visit after which the golden ghost of the frame stands where a right plant stands.</summary>
        /// 2 until 2026-12-10; 1 since the plant's region is 1 m (CT_PerspectiveFrame.PlantRadius): almost nobody misses twice.
        public const int GhostAfterMisses = 1;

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
        [Tooltip("Seconds the hint says \"Not quite here\" after a let-go was refused (nowhere to stand it), unless it is taken again first.")]
        public float refusedHintSeconds = 4f;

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
        /// <summary>Vincent's caption's dialogue UI, found under the talker once his caption has built it (the checks
        /// give a stand-in).</summary>
        public VG_DialogueUI VincentPanel
        {
            get { if (his == null && Clock >= nextFind) { nextFind = Clock + 1f; his = FindHis(); } return his; }   // looked for once a second until found
            set => his = value;
        }
        /// <summary>Why the visitor's Finish waits now (CT_Coffee sets it every step): None, or G's reason.</summary>
        public CT_FinishWait FinishWait { get; set; }
        /// <summary>The goal is found: the frame has been planted right (the steps reached NightWithoutBlack).</summary>
        public bool Resolved => State == CT_FrameStep.NightWithoutBlack;
        /// <summary>His hint is put away by this, to be given back when the frame is neither in a hand nor looked through.</summary>
        public bool VincentHintPutAway { get; private set; }
        /// <summary>Plants scored wrong in this visit while the painting was still to find (the steps at FindThePainting).</summary>
        public int WrongPlants { get; private set; }
        /// <summary>The golden ghost of the frame where a right plant stands: made at the GhostAfterMisses-th wrong plant, then kept.</summary>
        public CT_FrameGhost Ghost { get; private set; }
        /// <summary>The coffee, for D's title (CT_FrameBootstrap sets it; none: D as before the coffee).</summary>
        public CT_Coffee Coffee { get; set; }
        CT_CoffeeStep CoffeeNow => Coffee != null ? Coffee.Now : CT_CoffeeStep.Waiting;

        CT_PerspectiveFrame frame;
        SpeechToProxy talker;
        CT_FrameVoice voice;
        VG_DialogueUI ui, his;
        RectTransform plate;
        readonly Vector3[] corners = new Vector3[4];
        string pending;
        float pendingAt, nextFind, refusedUntil = float.NegativeInfinity;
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
            frame.Carry.PlantRefused += Refused;
            Clock = 0f; nextFind = 0f; refusedUntil = float.NegativeInfinity;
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
            frame.Carry.PlantRefused -= Refused;
        }

        void OnDestroy() => Unbind();

        void Looked() => LookedSinceTaken = true;
        void NewCarry() { LookedSinceTaken = false; refusedUntil = float.NegativeInfinity; }
        // only a let-go that was refused (the frame leaves the hand for its rest) has to be told: refused from A, the
        // frame stays in the hand and its own hint stays (F's "Grab the frame and try again" would not fit there)
        void Refused() { if (!frame.Carry.Held) refusedUntil = Clock + refusedHintSeconds; }
        /// <summary>A let-go was refused within the last refusedHintSeconds and the frame has not been taken since (F).</summary>
        public bool ShowingRefusal => Clock < refusedUntil;

        void Update() { if (AutoStep) Step(Time.deltaTime); }

        // after the hand and the head have moved this frame, and after his caption has set his hint for it
        void LateUpdate() { if (AutoStep) { KeepHintOffReach(); PlaceHint(); KeepVincentsHint(); } }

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
            if (!AutoStep) KeepVincentsHint();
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

        /// <summary>A plant scored wrong: his one line for it; at the GhostAfterMisses-th in the visit, the golden ghost
        /// instead, and his line points at it. Only while the painting is still to find: after a right plant, a wrong one
        /// is the visitor's own play.</summary>
        void PlantedWrong()
        {
            if (State != CT_FrameStep.FindThePainting) return;
            WrongPlants++;
            string way = WayNow();   // one way for his line and the plate (ShowHint reads WayNow too)
            if (WrongPlants == GhostAfterMisses && Ghost == null)
            {
                Ghost = CT_FrameGhost.Make(frame, transform);
                Debug.Log($"[CT] the golden ghost at the wrong plant {WrongPlants} t={Clock:F1}{(Ghost == null ? ": NOT MADE (see the warning)" : "")}");
                if (Ghost != null) { Give(way == null ? LineGhost : LineGhost + " " + way + "."); return; }
            }
            Give(way == null ? LinePlantedWrong : string.Format(LinePlantedWrongWay, way));
        }

        /// <summary>His spot from the visitor's face now (CT_FrameHints.SpotFromHead); null with no head.</summary>
        Vector2? SpotNow() => frame != null && frame.Bound && frame.CurrentHead != null
            ? CT_FrameHints.SpotFromHead(frame.CurrentHead.position, CT_FrameHints.HeadYaw(frame.CurrentHead), frame.Target.position, frame.MetresToWorld)
            : (Vector2?)null;

        /// <summary>Which way to go now, as the plate and his correction both say it (Way); null inside the plant's region.</summary>
        public string WayNow() { var spot = SpotNow(); return spot == null ? null : Way(spot.Value); }

        void Give(string line) { LastLine = pending = line; pendingAt = Clock; LinesGiven++; }

        /// <summary>The hint for the frame as it is now; given to the UI only when it changes (or `force`).</summary>
        void ShowHint(bool force)
        {
            var h = HintFor(frame.Carry.Held, frame.Carry.Planted, frame.PlantedCorrect, frame.Looking, LookedSinceTaken, ShowingRefusal, FinishWait, task: !Resolved);
            var (title, line) = TextFor(h, Resolved, FinishWait, Ghost != null, CoffeeNow);
            line = WithWay(line, h, Resolved, SpotNow());
            if (h == Hint && title == HintTitle && line == HintLine && !force) return;
            Hint = h;
            (HintTitle, HintLine) = (title, line);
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
            Vector3 above;
            if (Hint == CT_FrameHint.FinishWaits)
            {
                // the answer to a Finish press: in front of the head, a little under level, wherever the frame is
                Vector3 ahead = head.forward; ahead.y = 0f;
                ahead = ahead.sqrMagnitude > 1e-6f ? ahead.normalized : Vector3.forward;
                above = head.position + (ahead - Vector3.up * 0.2f) * frame.MetresToWorld;
            }
            else
            {
                var opening = frame.overlay.transform;
                above = opening.TransformPoint(0f, 0.5f, 0f) + opening.up * HintAboveOpening * frame.MetresToWorld;
            }
            // the distance as the shared follow group uses it, so the plate keeps the size it was designed at
            var (lowerEdge, facing) = HintPlace(head.position, above, Mathf.Clamp(ui.settings.distance, 0.6f, 1.8f));
            var canvas = ui.DisplayCanvas.transform;
            canvas.rotation = facing;
            plate.GetWorldCorners(corners);   // the plate's own lower edge onto the line, not the canvas's origin
            canvas.position += lowerEdge - (corners[0] + corners[3]) * 0.5f;
        }

        /// <summary>His hint away while the frame is in a hand or looked through planted right; back when neither
        /// (see the class notes). Every frame, not on a change: his caption shows the hint again by itself whenever its
        /// line changes ("Listening…" while B is held), and the player menu's "Show hidden panels" brings it back.</summary>
        void KeepVincentsHint()
        {
            var panel = VincentPanel;
            if (panel == null || frame == null) return;
            if (frame.Carry.Held || frame.LookingThroughPlanted)
            {
                if (!panel.HintDismissed) { panel.DismissHint(); VincentHintPutAway = true; }   // closed already by the visitor: theirs, left alone
            }
            else if (VincentHintPutAway)
            {
                VincentHintPutAway = false;
                if (panel.HintDismissed) panel.RestoreDismissed();
            }
        }

        /// <summary>A free hand (holding nothing) hovers something it can grab: the frame, the painting, or any other
        /// XRGrabInteractable, a held one too (the other hand may take it).</summary>
        public bool Reaching { get; private set; }
        /// <summary>This scene's hint put away by KeepHintOffReach, to be given back when the reach ends.</summary>
        public bool HintPutAwayForReach { get; private set; }
        UnityEngine.XR.Interaction.Toolkit.Interactors.NearFarInteractor[] hands = Array.Empty<UnityEngine.XR.Interaction.Toolkit.Interactors.NearFarInteractor>();
        float nextHands;

        /// <summary>This scene's hint away while a free hand reaches for something to grab; back when the reach ends
        /// (2026-12-10). The shared panels' select filter (VG_PanelInteraction.AllowsSceneSelection) refuses every grab,
        /// near ones too, by a free hand whose ray crosses a shown panel within 2 m, and this plate is placed every frame on
        /// the line from the head to the frame (PlaceHint): no place for it stays out of a reach, so it is hidden, not
        /// moved. Put away as KeepVincentsHint puts his: through the shared UI's own calls (DismissHint, RestoreDismissed),
        /// every frame, and a hint the visitor closed is theirs. Before PlaceHint, so a hint given back (RestoreDismissed
        /// snaps it in front of the head) is back above the frame before it draws. Read from the hands every frame, not on
        /// hover or select events: a hand swap exits the first hand's select before the second's enters, in one call
        /// (XRInteractionManager.ResolveExistingSelect), which CT_FrameCarry also settles in its LateUpdate.</summary>
        void KeepHintOffReach()
        {
            if (Time.unscaledTime >= nextHands)
            {
                nextHands = Time.unscaledTime + 1f;   // the rig's hands, looked for once a second (as VG_PanelInteraction does)
                hands = FindObjectsByType<UnityEngine.XR.Interaction.Toolkit.Interactors.NearFarInteractor>(FindObjectsSortMode.None);
            }
            Reaching = false;
            foreach (var hand in hands)
            {
                if (hand == null || !hand.isActiveAndEnabled || hand.hasSelection) continue;
                foreach (var target in hand.interactablesHovered)
                    if (target is UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable) { Reaching = true; break; }
                if (Reaching) break;
            }
            if (ui == null) return;
            if (Reaching)
            {
                if (!ui.HintDismissed) { ui.DismissHint(); HintPutAwayForReach = true; }   // closed already by the visitor: theirs, left alone
            }
            else if (HintPutAwayForReach)
            {
                HintPutAwayForReach = false;
                if (ui.HintDismissed) ui.RestoreDismissed();
            }
        }

        VG_DialogueUI FindHis()
        {
            var caption = talker != null ? talker.GetComponentInChildren<VanGoghCaption>(true) : null;
            var found = caption != null ? caption.GetComponentInChildren<VG_DialogueUI>(true) : null;   // built by the caption on first use
            return found != ui ? found : null;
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
            ui.Prewarm(new[] { TitleTask, LineTakeFrame, TitleFind, TitleLook, TitleStand, TitleNotHere, LineHoldToLook, LineRelease, LinePlantOrPutDown,
                LinePlantedRightHint, LineTryAgain, TitleWrong, LineWalkOn, LineGoldenOutline,
                TitleFound, TitleCoffee, LineCoffeeCup, TitleFinish, LineFinish, TitleCupFirst, TitleVincentComing, LineThenHeAsks });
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
