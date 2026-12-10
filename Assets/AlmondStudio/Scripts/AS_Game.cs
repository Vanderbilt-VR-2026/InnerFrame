using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace InnerFrame.AlmondStudio
{
    public enum AS_State { Arrive, ReadLetter, Invite, TakeBrush, Paint, Done }

    /// <summary>
    /// How far one headset's visit has got, as the room shares it (AlmondLink, Assets/Script/Network), the way SN_Shared
    /// shares The Starry Night. Every field only ever goes from false to true, so two merge by OR: a player who joins late
    /// catches up, and one who leaves never takes the story backwards. The blossoms travel beside it, as bits.
    /// </summary>
    public struct AS_Shared
    {
        public bool letterTaken, windowOpen, brushTaken, done;

        public static AS_Shared Merge(AS_Shared a, AS_Shared b) => new AS_Shared
        {
            letterTaken = a.letterTaken || b.letterTaken,
            windowOpen = a.windowOpen || b.windowOpen,
            brushTaken = a.brushTaken || b.brushTaken,
            done = a.done || b.done,
        };
    }

    /// <summary>
    /// The Almond Blossom act, blockout (step 1): arrive with the window shut and Vincent holding Theo's letter; open
    /// the window; take a brush; hold the trigger and follow a branch from its base to its tip while the branch is
    /// painted behind the stroke (the blossoms come in step 2). No fail state, no
    /// timer, loose tolerance; one player is enough (the optional second player comes in step 4).
    /// </summary>
    public class AS_Game : MonoBehaviour
    {
        public AS_Layout layout;
        public AS_Window window;
        public AS_Tree tree;
        public AS_Blossoms blossoms;
        public AS_Guides guides;
        public XRGrabInteractable brush;
        public Transform brushTip;
        public VG_DialogueUI ui;
        [Header("The story around the painting")]
        [Tooltip("Vincent v2's Animator (null: the capsule).")] public Animator vincent;
        [Tooltip("Theo's letter in Vincent's hand (taken in Arrive).")] public Transform letterInHand;
        public AS_LetterView letterView;
        [Tooltip("Almond Blossom on his easel, shown at the end.")] public GameObject endPainting;
        public AS_IInput Input { get; set; }
        [Header("Vincent talks (his voice, and hold B to ask him)")]
        [Tooltip("Vincent's body (v2 or the stand-in): his voice plays from here, and hold B asks him (SpeechToProxy, Convai).")]
        public Transform vincentBody;
        [Tooltip("A story line waits this long (seconds) for its voice, then shows as text only.")]
        public float lineVoiceWait = 3f;

        public AS_Branch[] Branches { get; set; }
        public AS_State State { get; private set; }
        /// <summary>The branch being followed, or -1.</summary>
        public int Active { get; private set; } = -1;
        /// <summary>True while the Editor fallback holds the brush (G).</summary>
        public bool BrushHeldInEditor { get; set; }

        const string Speaker = "Vincent";
        float offBranchFor, stateTime;
        int paintedBlossoms;
        bool triggerWas, letterTaken;
        Vector3 endPaintingScale = Vector3.one;
        bool endPaintingScaleRead;

        /// <summary>The controller holding the brush when it was taken with the trigger (null: not held that way).</summary>
        public Transform BrushHand { get; private set; }

        public bool BrushHeld => BrushHeldInEditor || BrushHand != null || (brush != null && brush.isSelected);

        bool brushWired;
        UnityEngine.Pose brushHome;

        [Tooltip("Pointing with the trigger: how far off the letter or the brush (degrees) the hand may point.")]
        public float pointToleranceDeg = 8f;
        [Tooltip("Pointing with the trigger: how far away (metres) the letter, a casement or the brush may be.")]
        public float pointReach = 8f;
        [Tooltip("Taking the brush with the trigger: within this many metres of it you needn't point at it.")]
        public float brushHandReach = 0.3f;

        public void Begin()
        {
            Started = true;
            sharedLetter = false;
            ConnectTalk();
            ResetLines();
            WireBrush();
            ReleaseBrush();
            foreach (var b in Branches) b.progress = 0f;
            tree?.SetProgress(Branches);
            blossoms?.ResetAll();
            paintedBlossoms = 0;
            localPaintStrokes = 0;
            uncountedStroke = false;
            guides.Show(false);
            letterTaken = false;
            invitePhase = 0;
            if (vincent != null)
            {
                if (!vincentYawRead) { vincentYaw = vincent.transform.eulerAngles.y; vincentYawRead = true; }
                turnTo = vincentYaw;
                var e = vincent.transform.eulerAngles; vincent.transform.rotation = Quaternion.Euler(e.x, vincentYaw, e.z);
            }
            if (letterInHand != null) letterInHand.gameObject.SetActive(true);
            if (letterView != null) letterView.Hide(atOnce: true);
            endPhase = 0;
            filmEnded = false;
            if (endPainting != null)
            {
                // its full size, read once (a restart in the middle of growing in must not keep the half size)
                if (!endPaintingScaleRead) { endPaintingScale = endPainting.transform.localScale; endPaintingScaleRead = true; }
                endPainting.transform.localScale = endPaintingScale;
                endPainting.SetActive(false);
            }
            Enter(AS_State.Arrive);
        }

        void Enter(AS_State s)
        {
            State = s;
            Painting = false;
            stateTime = 0f;
            DropHelp();   // that step is done: he stops telling you how
            idleFor = 0f;
            helpSaid = 0;
            switch (s)
            {
                case AS_State.Arrive:
                    // he holds Theo's letter out to you: the hand-over stops with his arm out (giveHoldAt)
                    Pose(layout.vincentGiveClip, holdAt: () => layout.giveHoldAt);
                    Say(layout.lineArrive);
                    Hint(letterInHand != null ? layout.hintPickLetter : layout.hintOpen);
                    break;
                case AS_State.ReadLetter:
                    // the letter comes up in front of you: Theo's news; he stands happily from now on
                    sharedLetter = true;
                    Pose(layout.vincentRestClip);
                    // the blurry sheet in his hand flies to you and grows; the words come in as it arrives
                    var cam = Camera.main;
                    if (letterView != null && cam != null) letterView.Show(cam.transform, layout.letterBackground, layout.letterText, letterInHand);
                    if (letterInHand != null) letterInHand.gameObject.SetActive(false);
                    if (ui != null) ui.Clear();
                    Hint(layout.hintRead);
                    Input?.Haptic(0.3f, 0.1f);
                    break;
                case AS_State.Invite:
                    // his joy, then he asks you to help him paint something for the baby's room
                    if (letterView != null) letterView.Hide();
                    Pose(layout.vincentHappyClip);
                    Say(layout.lineHappy);
                    Hint(null);
                    invitePhase = 0;
                    break;
                case AS_State.TakeBrush:
                    invitePhase = 0; turnTo = vincentYaw;
                    Pose(layout.vincentRestClip);
                    Say(layout.lineTakeBrush);
                    Hint(layout.hintPickBrush);
                    break;
                case AS_State.Paint:
                    brushWasHeld = BrushInUse;
                    halfwaySaid = false;
                    if (!BrushFollowing) Say(blossoms != null ? layout.lineSweep : layout.linePaint);   // how to paint: not to someone watching
                    Hint(PaintHint);
                    guides.Show(true);
                    break;
                case AS_State.Done:
                    // Count only manual painting. Early exits can reveal the tree but do not complete this stop.
                    InnerFrame.Gallery.GalleryExperience.ReportStoryComplete(gameObject.scene.name, paintedBlossoms);
                    // Bloom and petals first, followed by the easel and the guided ending film in Update.
                    Hint(null);
                    guides.Show(false);
                    Pose(layout.vincentHappyClip);
                    Say(layout.lineDone);
                    endPhase = 0;
                    if (endPainting != null) endPainting.SetActive(false);
                    Input?.Haptic(0.5f, 0.3f);
                    break;
            }
        }

        // Native input already filters the controller owning a panel. The one-pointer desktop fallback keeps
        // its existing hover guard; modal menus/fades still block both hands in every input mode.
        bool SceneInputBlocked => VG_EndingFilm.Playing || (Input != null && Input.AimsFromHead ? PlayerMenu.MenuOpen : PlayerMenu.BlocksSceneInput);

        void Update()
        {
            if (leaving) { guides.HideBeam(); return; }   // the last look at the window: the story has ended
            ApplyRoom();   // what the other players in the room did, through the same paths as your own
            bool held = Input != null && Input.TriggerHeld;   // the trigger's press, once per frame
            triggerPressed = held && !triggerWas && !SceneInputBlocked;
            triggerWas = held;
            if (triggerPressed && PointAndPress()) triggerPressed = false;   // used on what you pointed at
            if (!held || SceneInputBlocked) uncountedStroke = false;
            else if (triggerPressed) uncountedStroke = State == AS_State.Paint && BrushHeld;
            float dt = Time.deltaTime;
            stateTime += dt;
            switch (State)
            {
                case AS_State.Arrive:
                    // take the letter: point at it and press (XRI / the desktop rig's E), or pull the trigger near him
                    bool near = letterInHand != null && Camera.main != null && Vector3.Distance(Camera.main.transform.position, letterInHand.position) < layout.letterReach;
                    if (letterInHand == null) { if (window.IsOpening) { if (ui != null) ui.Clear(); Enter(AS_State.TakeBrush); } }
                    else if (letterTaken || (near && TriggerPressed())) Enter(AS_State.ReadLetter);
                    else if (window.IsOpening) { if (ui != null) ui.Clear(); Enter(AS_State.TakeBrush); }   // skipped the letter
                    break;
                case AS_State.ReadLetter:
                    // put it away: the trigger again (after a moment), or it closes by itself
                    if ((stateTime > layout.letterMinSeconds && (letterView == null || letterView.Arrived) && TriggerPressed()) || stateTime > layout.letterMaxSeconds) CloseLetter();
                    break;
                case AS_State.Invite:
                    // after his joy: he turns to the window, points at the tree, then turns back to you and asks
                    if (invitePhase == 0 && stateTime > layout.happySeconds)
                    {
                        invitePhase = 1; turnTo = YawToWindow();
                        Pose(layout.vincentRestClip);
                        Say(layout.linePoint);
                    }
                    else if (invitePhase == 1 && (vincent == null || Mathf.Abs(Mathf.DeltaAngle(vincent.transform.eulerAngles.y, turnTo)) < 4f))
                    {
                        invitePhase = 2; phaseAt = stateTime;
                        Pose(layout.vincentPointClip, holdAt: () => layout.pointHoldAt, fallBackToIdle: false);
                    }
                    else if (invitePhase == 2 && stateTime > phaseAt + layout.pointSeconds)
                    {
                        invitePhase = 3; turnTo = vincentYaw;
                        Pose(layout.vincentTalkClip);
                        Say(layout.lineInvite); Hint(layout.hintOpen);
                    }
                    if (window.IsOpening) { if (ui != null) ui.Clear(); Enter(AS_State.TakeBrush); }
                    break;
                case AS_State.TakeBrush:
                    if (BrushHeld) Enter(AS_State.Paint);
                    break;
                case AS_State.Paint:
                    // End a text-only utterance without removing its readable caption; never end an active answer.
                    if (stateTime > 4f && ui != null && ui.IsSpeaking && lineNow == null && (talker == null || !talker.IsBusy)) ui.EndSpeech();
                    if (blossoms != null) SweepStep(); else PaintStep(dt);
                    break;
                case AS_State.Done:
                    guides.HideBeam();
                    Ending();
                    break;
            }
            HoldAndTurn(dt);
            StepHelp(dt);
            StepLines();
            KeepStoryContext();
            var cam = Camera.main;
            bool letterWanted = State == AS_State.Arrive && letterInHand != null;
            if (letterWanted && letterGrab == null) letterGrab = letterInHand.GetComponent<XRSimpleInteractable>();
            guides.Cue(layout, letterWanted ? letterInHand : BrushWanted ? brush.transform : null,
                       letterWanted ? letterGrab != null && letterGrab.isHovered : brush != null && brush.isHovered,
                       cam != null ? cam.transform : null, dt);
            guides.Refresh(Branches, Active, cam != null ? cam.transform.position : layout.paintEye, dt);
        }

        void PaintStep(float dt)
        {
            Painting = false;
            if (!BrushHeld || Input == null) { Active = -1; OthersBeam(); return; }

            Ray aim;
            if (Input.AimsFromHead) { if (!Input.TryGetHeadAim(out aim)) return; }
            else aim = new Ray(brushTip.position, brushTip.forward);
            bool trigger = Input.TriggerHeld && !SceneInputBlocked;

            if (trigger && Active < 0) Active = PickStart(aim);
            Vector3 end = aim.GetPoint(layout.beamLength);
            if (trigger && Active >= 0)
            {
                var br = Branches[Active];
                float a = br.NearestAngle(aim, Mathf.Max(0f, br.progress - 0.02f), Mathf.Min(1f, br.progress + layout.lookAhead), out float t);
                if (a <= layout.followToleranceDeg)
                {
                    offBranchFor = 0f;
                    if (t > br.progress)
                    {
                        br.progress = t;
                        CountPaintStroke();
                    }
                    end = br.WorldAt(br.progress);
                    if (br.progress >= layout.finishAt) Finish(Active);
                }
                else if ((offBranchFor += dt) > layout.loseSeconds) Active = -1;
                tree?.SetProgress(Branches);
            }
            else if (!trigger) Active = -1;
            guides.Beam(brushTip.position, end, trigger);
            Painting = trigger; BeamEnd = end;
        }

        /// <summary>The Tripo tree: sweep the beam over the branches and the buds near it open.</summary>
        void SweepStep()
        {
            Painting = false;
            if (!BrushHeld || Input == null) { OthersBeam(); return; }
            Ray aim;
            if (Input.AimsFromHead) { if (!Input.TryGetHeadAim(out aim)) return; }
            else aim = new Ray(brushTip.position, brushTip.forward);
            bool trigger = Input.TriggerHeld && !SceneInputBlocked;
            guides.Beam(brushTip.position, aim.GetPoint(layout.beamLength), trigger);
            Painting = trigger; BeamEnd = aim.GetPoint(layout.beamLength);
            if (!trigger) return;
            int n = blossoms.Paint(aim, layout.blossomBeamDegrees, layout.blossomBeamMetres);
            // Count only buds the visitor actually opened, excluding the automatic finale.
            paintedBlossoms += n;
            if (n > 0)
            {
                CountPaintStroke();
                Input.Haptic(0.15f, 0.04f);
            }
            if (blossoms.Fraction >= layout.blossomFinish)
            {
                blossoms.OpenAllInAWave(layout.blossomWaveSeconds);
                Enter(AS_State.Done);
            }
        }

        /// <summary>The branch still to paint whose glowing dot is nearest the beam, if near enough.</summary>
        int PickStart(Ray aim)
        {
            int best = -1;
            float bestA = layout.startToleranceDeg;
            for (int i = 0; i < Branches.Length; i++)
            {
                var b = Branches[i];
                if (!b.Paintable || b.Done) continue;
                float a = b.NearestAngle(aim, b.progress, Mathf.Min(1f, b.progress + 0.05f), out _);
                if (a < bestA) { bestA = a; best = i; }
            }
            if (best >= 0) offBranchFor = 0f;
            return best;
        }

        void Finish(int i)
        {
            Branches[i].progress = 1f;
            Active = -1;
            Input?.Haptic(0.35f, 0.12f);
            tree?.SetProgress(Branches);
            int left = 0, paintable = 0;
            foreach (var b in Branches) if (b.Paintable) { paintable++; if (!b.Done) left++; }
            if (left == 0) Enter(AS_State.Done);
            else if (left == paintable - 1) Hint(layout.hintOthers);
        }

        /// <summary>Editor and tests: blooms the next bare branch at once.</summary>
        public void FinishNextBranch()
        {
            if (State != AS_State.Paint) return;
            if (blossoms != null) { blossoms.OpenAllInAWave(layout.blossomWaveSeconds); Enter(AS_State.Done); return; }
            for (int i = 0; i < Branches.Length; i++) if (Branches[i].Paintable && !Branches[i].Done) { Finish(i); return; }
        }


        /// <summary>Called when the letter is picked (XRI select, or E on the desktop rig).</summary>
        public void TakeLetter() { if (State == AS_State.Arrive) letterTaken = true; }

        // ------------------------------------------------------------------- shared with the room (AlmondLink)

        /// <summary>Begin has run (AlmondLink waits for it).</summary>
        public bool Started { get; private set; }
        bool sharedLetter;
        AS_Shared room;

        /// <summary>This headset's visit, for the room (AlmondLink sends it).</summary>
        public AS_Shared Progress => new AS_Shared
        {
            letterTaken = sharedLetter,
            windowOpen = window != null && window.IsOpening,
            brushTaken = State >= AS_State.Paint,
            done = State == AS_State.Done,
        };

        /// <summary>
        /// What the other players in the room have done (AlmondLink, every frame). Applied at the start of the next Update
        /// through the same paths as this player's own actions, so Vincent says the same lines on every headset. Alone, or
        /// outside a room, nothing calls this and the studio plays as before.
        /// </summary>
        public void ShareRoom(AS_Shared others) => room = AS_Shared.Merge(room, others);

        /// <summary>Which blossoms are open here (AlmondLink sends them); false without the Tripo tree's blossoms.</summary>
        public bool ReadBlossoms(int[] bits)
        {
            if (blossoms == null) return false;
            blossoms.ReadOpen(bits);
            return true;
        }

        /// <summary>Opens the blossoms another player opened (AlmondLink).</summary>
        public void ShareBlossoms(int[] bits)
        {
            if (blossoms != null && blossoms.OpenFromRoom(bits) > 0 && State == AS_State.Paint && BrushFollowing) Input?.Haptic(0.05f, 0.02f);
        }

        void ApplyRoom()
        {
            var r = room;
            if (r.done && State != AS_State.Done && State != AS_State.ReadLetter)   // the bloom waits while you read the letter
            {
                PutLetterAway();
                if (window != null && !window.IsOpening) window.Open();
                blossoms?.OpenAllInAWave(layout.blossomWaveSeconds);
                Enter(AS_State.Done);
                return;
            }
            // Theo's letter: it comes up for everyone with the one who took it; each player puts their own away (CloseLetter)
            if (r.letterTaken && State == AS_State.Arrive && letterInHand != null) Enter(AS_State.ReadLetter);
            // the window: Update's own check then moves Arrive / Invite on to TakeBrush
            if (r.windowOpen && window != null && !window.IsOpening) window.Open();
            if (r.brushTaken && State == AS_State.TakeBrush) Enter(AS_State.Paint);
        }

        /// <summary>You put the letter away: Vincent tells you his news and asks for your help. If another player has already
        /// opened the window meanwhile, what he'd ask is done: straight on to the brush.</summary>
        public void CloseLetter()
        {
            if (State != AS_State.ReadLetter) return;
            if (window != null && window.IsOpening) { PutLetterAway(); Enter(AS_State.TakeBrush); }
            else Enter(AS_State.Invite);
        }

        void PutLetterAway()
        {
            if (letterInHand != null) letterInHand.gameObject.SetActive(false);
            if (letterView != null) letterView.Hide();
        }

        /// <summary>This player is painting with the brush now (the trigger held while holding it), and where the beam ends.</summary>
        public bool Painting { get; private set; }
        public Vector3 BeamEnd { get; private set; }

        /// <summary>Another player holds the brush: this headset's copy follows theirs and can't be taken meanwhile.</summary>
        public bool BrushFollowing { get; private set; }
        bool othersPainting;
        Vector3 othersBeamEnd;

        /// <summary>Another player holds the brush (AlmondLink, every frame): ours goes where theirs is, with their beam.</summary>
        public void FollowBrush(Vector3 position, Quaternion rotation, bool painting, Vector3 beamEnd)
        {
            if (brush == null) return;
            if (!BrushFollowing)
            {
                BrushFollowing = true;
                brush.enabled = false;   // XRI can't take it while they have it
            }
            brush.transform.SetPositionAndRotation(position, rotation);
            othersPainting = painting;
            othersBeamEnd = beamEnd;
        }

        /// <summary>They let go: it goes back to the sill, as yours does (AS_Bootstrap.ReturnBrush), and can be taken again.</summary>
        public void StopFollowingBrush()
        {
            if (!BrushFollowing) return;
            BrushFollowing = false;
            othersPainting = false;
            if (brush == null) return;
            brush.enabled = true;
            WireBrush();
            brush.transform.SetPositionAndRotation(brushHome.position, brushHome.rotation);
        }

        /// <summary>Two players took the brush at the same moment and the other goes first: let go of it here.</summary>
        public void DropBrushLocal()
        {
            BrushHand = null;
            if (BrushHeldInEditor)
            {
                BrushHeldInEditor = false;
                if (brush != null) brush.transform.SetParent(transform, true);
            }
            if (brush != null && brush.isSelected && brush.interactionManager != null)
                brush.interactionManager.CancelInteractableSelection((UnityEngine.XR.Interaction.Toolkit.Interactables.IXRSelectInteractable)brush);
            Painting = false;
        }

        /// <summary>Your hands are free: show the beam of whoever is painting with the brush, else none.</summary>
        void OthersBeam()
        {
            if (BrushFollowing && othersPainting && brushTip != null) guides.Beam(brushTip.position, othersBeamEnd, true);
            else guides.HideBeam();
        }

        // ------------------------------------------------------------------------------------- the trigger on things

        /// <summary>
        /// On a Quest the trigger is what people press, and what the hints say; XRI picks things up with the grip. So the
        /// trigger also works on what you point at: the letter, a casement, the brush (or the brush within reach of the
        /// hand). XRI's grip still works as before. True if the press was used.
        /// </summary>
        bool PointAndPress()
        {
            if (Input == null || !Input.TryGetPointer(out var ray, out var hand)) return false;
            switch (State)
            {
                case AS_State.Arrive:
                    if (letterInHand != null && letterInHand.gameObject.activeInHierarchy && PointsAt(ray, letterInHand.position)) { TakeLetter(); return true; }
                    // the window is for after the letter; only without Vincent's letter can it open first
                    if (letterInHand == null && PointsAtWindow(ray)) { window.Open(); return true; }
                    return false;
                case AS_State.Invite:
                    if (PointsAtWindow(ray)) { window.Open(); return true; }
                    return false;
                case AS_State.TakeBrush:
                case AS_State.Paint:   // let go of, or its holder left the room: the trigger takes it
                    if (hand == null || brush == null || BrushHeld || BrushFollowing) return false;   // the Editor fallback has G; another player has it
                    if (Vector3.Distance(hand.position, brush.transform.position) <= brushHandReach || PointsAt(ray, brush.transform.position) ||
                        (brushTip != null && PointsAt(ray, brushTip.position)))   // or at its top, under the arrow
                    {
                        HoldBrushIn(hand);
                        return true;
                    }
                    return false;
            }
            return false;
        }

        bool PointsAt(Ray ray, Vector3 p)
        {
            var to = p - ray.origin;
            return to.magnitude <= pointReach && Vector3.Angle(ray.direction, to) <= pointToleranceDeg;
        }

        /// <summary>The ray's first hit (triggers too) is a casement.</summary>
        bool PointsAtWindow(Ray ray)
        {
            if (window == null || window.IsOpening) return false;
            return Physics.Raycast(ray, out var hit, pointReach, ~0, QueryTriggerInteraction.Collide) && hit.transform.IsChildOf(window.transform);
        }

        /// <summary>The brush taken with the trigger follows that hand (handle in the palm, tip along the controller's
        /// forward) until XRI grabs it with the grip or the act starts over. It is not parented to the hand: XRI's grab
        /// would remember the hand as its parent and put it back there on release.</summary>
        void HoldBrushIn(Transform hand)
        {
            BrushHand = hand;
            FollowHand();
            Input?.Haptic(0.25f, 0.08f);
        }

        void FollowHand()
        {
            if (BrushHand == null || brush == null) return;
            if (!BrushHand.gameObject.activeInHierarchy) return;   // tracking lost: it waits where it was
            var attach = brush.attachTransform;
            Vector3 back = attach != null && attach != brush.transform ? attach.localPosition : Vector3.zero;
            brush.transform.SetPositionAndRotation(BrushHand.TransformPoint(-back), BrushHand.rotation);
        }

        void WireBrush()
        {
            if (brushWired || brush == null) return;
            brushWired = true;
            brushHome = new UnityEngine.Pose(brush.transform.position, brush.transform.rotation);
            // the grip takes over from the trigger's hold
            brush.selectEntered.AddListener(_ => BrushHand = null);
        }

        /// <summary>Ends the trigger's hold (a restart): the brush goes back to the sill.</summary>
        void ReleaseBrush()
        {
            if (BrushHand == null) return;
            BrushHand = null;
            if (brush != null && !brush.isSelected) brush.transform.SetPositionAndRotation(brushHome.position, brushHome.rotation);
        }

        int localPaintStrokes;
        bool uncountedStroke, arrivalTitleShown;

        void CountPaintStroke()
        {
            if (!uncountedStroke) return;
            localPaintStrokes++;
            uncountedStroke = false;
        }

        void LateUpdate()
        {
            FollowHand();
            if (!leaving && !arrivalTitleShown && localPaintStrokes >= PaintingArrivalTitle.RequiredPaintingStrokes)
                arrivalTitleShown = PaintingArrivalTitle.TryShow("AlmondBlossomArrivalTitle", Camera.main?.transform);
        }
        void OnEnable()
        {
            Application.onBeforeRender += FollowHand;   // the controller's newest pose, as XRI does
            HookLeaving();
        }

        void OnDisable()
        {
            Application.onBeforeRender -= FollowHand;
            UnhookLeaving();
        }

        /// <summary>The trigger's press (not hold): true on the frame it goes down.</summary>
        bool triggerPressed;
        bool TriggerPressed() => triggerPressed;

        // Vincent's body: which clip he holds on a frame, and his turn
        int holdState;
        System.Func<float> holdAt;
        bool vincentYawRead;
        int invitePhase;   // Invite: 0 his joy, 1 turning to the window, 2 pointing, 3 back to you, asking
        float phaseAt, vincentYaw, turnTo;

        /// <summary>Crossfades Vincent v2 to the first of these controller states he has ("HappyIdle,Idle"). With
        /// holdAt, the clip stops on that point of itself (0-1) and holds it, as the hand-over does with his arm out.
        /// Returns false if he has none of them (then he goes to Idle, unless fallBackToIdle is false).</summary>
        bool Pose(string states, System.Func<float> holdAt = null, bool fallBackToIdle = true)
        {
            if (vincent == null || string.IsNullOrEmpty(states) || vincent.runtimeAnimatorController == null) return false;
            vincent.speed = 1f; holdState = 0; this.holdAt = null;
            foreach (var raw in states.Split(','))
            {
                string name = raw.Trim().Replace(" ", "");
                if (name.Length == 0) continue;
                int id = Animator.StringToHash(name);
                if (!vincent.HasState(0, id)) continue;
                vincent.CrossFadeInFixedTime(id, 0.35f);
                if (holdAt != null) { holdState = id; this.holdAt = holdAt; }
                return true;
            }
            if (fallBackToIdle && states != layout.vincentIdleClip) Pose(layout.vincentIdleClip);
            return false;
        }

        /// <summary>Stops a held clip on its frame (read live, so giveHoldAt can be tuned in Play: R replays it) and
        /// turns him toward turnTo.</summary>
        void HoldAndTurn(float dt)
        {
            if (vincent == null) return;
            if (holdState != 0 && holdAt != null && !vincent.IsInTransition(0))
            {
                var st = vincent.GetCurrentAnimatorStateInfo(0);
                if (st.shortNameHash == holdState && st.normalizedTime >= holdAt()) vincent.speed = 0f;
            }
            if (vincentYawRead)
            {
                var e = vincent.transform.eulerAngles;
                float y = Mathf.MoveTowardsAngle(e.y, turnTo, layout.vincentTurnSpeed * dt);
                if (!Mathf.Approximately(y, e.y)) vincent.transform.rotation = Quaternion.Euler(e.x, y, e.z);
            }
        }

        // ------------------------------------------------------------------------------------------------ the ending
        int endPhase;      // Done: 0 the bloom, 1 he turns to his easel and Almond Blossom appears, 2 a last look, 3 leaving, 4 the film
        float endPhaseAt;
        bool filmEnded;    // the film ended in the cream: the way out goes straight to the Gallery

        /// <summary>After the bloom (endEaselDelay): he turns to his easel, where Almond Blossom grows in, and says
        /// lineEasel; hint "Turn around". When you look at it (endLookDegrees) or after endEpilogueWait: in Follow Vincent
        /// mode (or with no mode chosen) the first time, the ending film (VG_EndingFilm), and from its cream the Gallery; otherwise a last look
        /// (leaveAfterPainting, or the trigger after leaveTriggerAfter) and the usual way out. The epilogue card is gone
        /// (2026-12-03): the film tells what became of the painting.</summary>
        void Ending()
        {
            var cam = Camera.main;
            if (endPhase == 0 && stateTime > layout.endEaselDelay)
            {
                endPhase = 1; endPhaseAt = stateTime;
                if (endPainting != null)
                {
                    endPainting.SetActive(true);
                    endPainting.transform.localScale = Vector3.zero;
                    if (vincent != null) turnTo = YawTo(endPainting.transform.position);
                }
                Pose(layout.vincentRestClip);
                Say(layout.lineEasel);
                Hint(layout.hintTurn);
            }
            else if (endPhase == 1)
            {
                float t = stateTime - endPhaseAt;
                if (endPainting != null)   // Almond Blossom grows in on his easel
                    endPainting.transform.localScale = endPaintingScale * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / layout.endPaintingSeconds));
                bool looking = endPainting != null && cam != null &&
                               Vector3.Angle(cam.transform.forward, endPainting.transform.position - cam.transform.position) < layout.endLookDegrees;
                if ((looking && t > layout.endPaintingSeconds) || t > layout.endEpilogueWait || endPainting == null)
                {
                    endPhase = 2; endPhaseAt = stateTime;
                    Hint(null);
                    Input?.Haptic(0.3f, 0.15f);
                    // Follow Vincent, or no mode chosen yet (as Vincent's exit invitations): the story's end, the film
                    // by itself, once a session. Only Explore Freely, chosen on the sign, leaves it to the Gallery button.
                    if (InnerFrame.Gallery.GalleryExperience.OffersGuidedExit
                        && !InnerFrame.Gallery.GalleryExperience.EndingFilmSeen)
                    {
                        // The studio goes dark, the film plays, and the Gallery comes out of the cream it ends on, in
                        // front of the blank frame (Leave, filmEnded).
                        if (ui != null) ui.Clear();
                        endPhase = 4;
                        InnerFrame.Gallery.GalleryExperience.EndingFilmSeen = true;
                        VG_EndingFilm.Play(layout.leaveCream, keepCream: true, done: () => { if (this != null) LeaveAfterFilm(); });
                    }
                }
            }
            else if (endPhase == 2)
            {
                // a last look at the painting on his easel: you leave by yourself after a while, or sooner with the trigger
                float t = stateTime - endPhaseAt;
                if (t > layout.leaveAfterPainting || (t > layout.leaveTriggerAfter && TriggerPressed()))
                {
                    endPhase = 3;
                    var fader = SceneFader.Instance;
                    if (!fader.IsTransitioning) fader.FadeToScene(PaintingNames.Gallery, 1f);   // LeaveHook runs first
                }
            }
        }

        void LeaveAfterFilm()
        {
            if (endPhase != 4 || leaving) return;
            endPhase = 3;
            filmEnded = true;
            var fader = SceneFader.Instance;
            if (!fader.IsTransitioning) fader.FadeToScene(PaintingNames.Gallery, 1f);   // LeaveHook runs first
        }

        // ------------------------------------------------------------------------------------------------ leaving
        // Every way out (the end of the story, or Back to Gallery from the menu at any moment) ends the same way (Serena,
        // 2026-11-17): a quick dip, and you stand where the whole tree fits the window; the window opens and the tree is
        // in full bloom (if you hadn't finished, it blooms now); a moment's look; then the colour drains and a canvas's
        // cream comes up (SceneFader.NextPlainColour), and the Gallery comes out of the same cream in front of the blank
        // frame, which then shows Almond Blossom (InnerFrame.Gallery.GalleryPainting.blankUntilPainted).

        bool leaving;
        Func<string, IEnumerator> leaveHook, leaveBefore;
        UnityEngine.Rendering.VolumeProfile drainProfile;

        /// <summary>True from the moment the last look at the window begins (for the checks).</summary>
        public bool Leaving => leaving;

        void HookLeaving()
        {
            if (leaveHook == null) leaveHook = LeaveHook;
            if (SceneFader.BeforeSceneChange == leaveHook) return;
            leaveBefore = SceneFader.BeforeSceneChange;
            SceneFader.BeforeSceneChange = leaveHook;
        }

        void UnhookLeaving()
        {
            if (leaveHook != null && SceneFader.BeforeSceneChange == leaveHook) SceneFader.BeforeSceneChange = leaveBefore;
            leaveBefore = null;
        }

        /// <summary>SceneFader.BeforeSceneChange while the studio is open: whatever was hooked before, then the ending.</summary>
        IEnumerator LeaveHook(string to)
        {
            if (leaveBefore != null) yield return leaveBefore(to);
            if (this != null && isActiveAndEnabled) yield return Leave(to);
        }

        IEnumerator Leave(string to)
        {
            if (leaving) yield break;
            leaving = true;
            Active = -1;
            ResetLines();
            if (ui != null) ui.Clear();
            Hint(null);
            if (letterView != null) letterView.Hide(atOnce: true);
            guides.Show(false);
            guides.HideBeam();
            guides.Cue(layout, null, false, null, 0f);
            if (PlayerMenu.MenuOpen) PlayerMenu.Instance.Toggle();   // its Back started this: out of the way of the last look

            if (filmEnded || VG_EndingFilm.Playing)
            {
                // The film's cream is already up (or the menu's Back came during the film): no last look at the window;
                // the fader's cream comes up over the film's, and the Gallery comes out of it in front of the frame.
                VG_EndingFilm.StopCurrent();
                if (blossoms != null) blossoms.OpenAllInAWave(0.01f);
                PlayerPrefs.SetInt(PaintingNames.AlmondPaintedPref, 1);
                PlayerPrefs.Save();
                PaintingNames.LeftAlmondStudio = to == PaintingNames.Gallery;
                var cream = SceneFader.Instance;
                cream.NextPlainColour = layout.leaveCream;
                cream.NextFadeOutSeconds = 0.3f;
                yield break;
            }

            // a quick dip; under it you are moved to the window, which opens, and the tree comes into full bloom
            var dip = MakeDip(out var dipMat);
            yield return DipTo(dipMat, 0f, 1f, layout.leaveDipSeconds);
            var eye = transform.TransformPoint(layout.leaveEye);
            float yaw = transform.eulerAngles.y + layout.leaveYaw;
            NetworkSession.PutPlayer(eye, yaw);
            if (window != null && !window.IsOpening) window.Open();
            bool wasInBloom = blossoms == null || blossoms.AllOpen;
            if (blossoms != null) blossoms.OpenAllInAWave(layout.blossomWaveSeconds);
            else if (Branches != null) { foreach (var b in Branches) b.progress = 1f; tree?.SetProgress(Branches); }
            yield return null;
            NetworkSession.PutPlayer(eye, yaw);   // again, with the headset's newest pose
            yield return DipTo(dipMat, 1f, 0f, layout.leaveDipSeconds);
            if (dip != null) Destroy(dip);
            if (dipMat != null) Destroy(dipMat);

            // the look: the wave first if the tree wasn't in bloom yet
            float hold = layout.leaveHoldSeconds + (wasInBloom ? 0f : layout.blossomWaveSeconds);
            for (float t = 0f; t < hold; t += Time.unscaledDeltaTime) yield return null;

            // it's painted: the Gallery's blank canvas shows it from now on, for good
            PlayerPrefs.SetInt(PaintingNames.AlmondPaintedPref, 1);
            PlayerPrefs.Save();
            PaintingNames.LeftAlmondStudio = to == PaintingNames.Gallery;
            // the fader's own fade-out is the cream; the colour drains under it at the same pace
            var fader = SceneFader.Instance;
            fader.NextPlainColour = layout.leaveCream;
            fader.NextFadeOutSeconds = layout.leaveFadeSeconds;
            StartCoroutine(Drain(layout.leaveFadeSeconds));
        }

        /// <summary>A black sphere round the eyes for the dip (SceneFader's own is busy with this transition).</summary>
        GameObject MakeDip(out Material mat)
        {
            mat = null;
            var cam = Camera.main;
            if (cam == null) return null;
            var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(s.GetComponent<Collider>());
            s.name = "AS Leave Dip";
            s.transform.SetParent(cam.transform, false);
            float d = Mathf.Max(cam.nearClipPlane * 3f, 0.1f) * 2f;
            s.transform.localScale = new Vector3(-d, d, d);
            mat = new Material(Shader.Find("Sprites/Default")) { renderQueue = 5000, color = new Color(0f, 0f, 0f, 0f) };
            var r = s.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return s;
        }

        static IEnumerator DipTo(Material mat, float from, float to, float seconds)
        {
            if (mat == null) yield break;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                mat.color = new Color(0f, 0f, 0f, Mathf.Lerp(from, to, t / seconds));
                yield return null;
            }
            mat.color = new Color(0f, 0f, 0f, to);
        }

        /// <summary>The colour drains out of the studio while the cream comes up (a global Volume's saturation, -100 at
        /// 60% of the way); near the end, under the cream, it comes back, so the last frame is the cream itself and not
        /// a grey one.</summary>
        IEnumerator Drain(float seconds)
        {
            var cam = Camera.main;
            var data = cam != null ? cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() : null;
            if (data != null) data.renderPostProcessing = true;
            var go = new GameObject("AS Leave Drain");
            var volume = go.AddComponent<UnityEngine.Rendering.Volume>();
            volume.isGlobal = true;
            volume.priority = 100f;
            drainProfile = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
            volume.sharedProfile = drainProfile;
            var colour = drainProfile.Add<UnityEngine.Rendering.Universal.ColorAdjustments>();
            colour.saturation.overrideState = true;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                float k = t / seconds;
                colour.saturation.value = -100f * Mathf.SmoothStep(0f, 1f, k / 0.6f) * (1f - Mathf.SmoothStep(0f, 1f, (k - 0.85f) / 0.15f));
                yield return null;
            }
            colour.saturation.value = 0f;
        }

        /// <summary>His yaw to face a point.</summary>
        float YawTo(Vector3 point)
        {
            var to = point - vincent.transform.position;
            return Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
        }

        /// <summary>His yaw part-way (pointTurn) from facing the room to facing the window's middle.</summary>
        float YawToWindow()
        {
            var to = transform.TransformPoint(layout.WindowCentreInner) - vincent.transform.position;
            float full = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            return Mathf.LerpAngle(vincentYaw, full, layout.pointTurn);
        }

        // ------------------------------------------------------------------- Vincent's voice, and asking him (B)

        SpeechToProxy talker;
        Func<string, string> storyContext;
        string hintLine;
        readonly List<string> lineQueue = new List<string>();                // story lines not started yet
        readonly Dictionary<string, AudioClip> lineClips = new Dictionary<string, AudioClip>();   // null: no voice for it
        readonly List<string> toVoice = new List<string>();
        bool voicing, lineLoading;
        string lineNow, lineComing;   // being said; waiting for its voice (while lineLoading)
        float lineEndsAt;
        Coroutine lineRoutine;

        /// <summary>Hold B to ask him (SpeechToProxy on his body: Convai, his headset voice, the shared dialogue box), as in
        /// The Starry Night; his story lines are spoken in the same voice. Once.</summary>
        void ConnectTalk()
        {
            if (talker != null || vincentBody == null) return;
            talker = vincentBody.gameObject.AddComponent<SpeechToProxy>();
            // his voice from his head, not his feet
            var mouth = new GameObject("Voice").transform;
            mouth.SetParent(vincentBody, false);
            mouth.position = vincentBody.position + Vector3.up * 1.6f;
            talker.voice = VanGoghSpawner.AddVoice(mouth.gameObject);
            talker.dialogueUI = ui;
            talker.ConversationChanged += OnConversation;
            if (ui != null) ui.Voice = talker.voice;   // the music ducks under him (EntranceAudioDirector)
            // his lines in the order he says them, so each is ready when its moment comes
            if (VincentVoice.Enabled)
                foreach (var l in new[] { layout.lineArrive, layout.lineHappy, layout.linePoint, layout.lineInvite, layout.lineTakeBrush,
                                          blossoms != null ? layout.lineSweep : layout.linePaint, layout.lineHalfway, layout.lineDone, layout.lineEasel,
                                          layout.helpLetter, layout.helpWindow, layout.helpSweep })
                    Want(l, false);
        }

        void OnDestroy()
        {
            if (talker != null) talker.ConversationChanged -= OnConversation;
            if (drainProfile != null) Destroy(drainProfile);
        }

        void OnConversation(bool active)
        {
            if (active)
            {
                // B cut his line short (SpeechToProxy stops his voice): he says it again after your conversation
                if (lineNow != null && lineQueue.Count == 0 && Time.time < lineEndsAt - 0.5f) lineQueue.Add(lineNow);
                if (lineNow != null && ui != null) ui.EndSpeech();
                lineNow = null;
            }
            else ShowHint();   // the story's hint again, in place of "Listening..."
        }

        void ResetLines()
        {
            if (lineRoutine != null) { StopCoroutine(lineRoutine); lineRoutine = null; }
            lineQueue.Clear();
            lineNow = null;
            lineLoading = false;
            if (talker != null && !talker.IsBusy && talker.voice != null) talker.voice.Stop();
        }

        /// <summary>He says `line`: in his voice when it's ready within lineVoiceWait, else as text only. A line already
        /// playing finishes; lines not started yet are dropped for the newest (he never says what's already done).
        /// While you are asking him or he is answering, it waits.</summary>
        void Say(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            if (talker == null) { ShowLine(line, null); return; }
            lineQueue.Clear();
            lineQueue.Add(line);
            if (VincentVoice.Enabled) Want(line, true);
        }

        void StepLines()
        {
            if (talker == null) return;
            if (lineNow != null)
            {
                if ((talker.voice != null && talker.voice.isPlaying) || Time.time < lineEndsAt) return;
                lineNow = null;
                if (ui != null) ui.EndSpeech();
            }
            if (lineQueue.Count == 0 || lineLoading || talker.IsBusy || talker.ConversationActive) return;
            string line = lineQueue[0];
            lineQueue.RemoveAt(0);
            lineRoutine = StartCoroutine(PlayLine(line));
        }

        IEnumerator PlayLine(string line)
        {
            lineLoading = true;
            lineComing = line;
            float waitFrom = Time.time;
            while (VincentVoice.Enabled && !lineClips.ContainsKey(line) && Time.time - waitFrom < lineVoiceWait) yield return null;
            lineLoading = false;
            lineRoutine = null;
            lineClips.TryGetValue(line, out var clip);
            if (lineQueue.Count > 0) yield break;   // a newer line came while this one waited for its voice: that one instead
            if (talker.IsBusy || talker.ConversationActive) { if (lineQueue.Count == 0) lineQueue.Add(line); yield break; }   // B meanwhile
            lineNow = line;
            if (clip != null && talker.voice != null)
            {
                talker.voice.clip = clip;
                talker.voice.Play();
                lineEndsAt = Time.time + clip.length + 0.3f;
            }
            else
            {
                clip = null;
                lineEndsAt = Time.time;   // text only: as before, the next line may replace it at once
            }
            ShowLine(line, clip);
        }

        void ShowLine(string line, AudioClip clip)
        {
            if (ui != null) ui.Say(Speaker, line, clip);
            // he talks while the line is up: nods and a slight sway, in code (AS_VincentLook), over any clip
            float seconds = clip != null ? clip.length : Mathf.Clamp(line.Length * 0.065f, 2f, 9f);
            if (vincent != null && vincent.TryGetComponent<AS_VincentLook>(out var look)) look.Talk(seconds);
        }

        // ------------------------------------------------------------------------------- he tells you what to do

        float idleFor;       // quiet seconds in which nothing happened
        int helpSaid, openedSeen;
        bool brushWasHeld, halfwaySaid;
        XRSimpleInteractable letterGrab;

        /// <summary>You are to take the brush: after the window opens, or when you let go of it while painting.</summary>
        bool BrushWanted => (State == AS_State.TakeBrush || State == AS_State.Paint) && brush != null && !BrushInUse;

        /// <summary>You hold the brush, or another player does (AlmondLink): then there is none for you to take.</summary>
        bool BrushInUse => BrushHeld || BrushFollowing;

        /// <summary>While painting: what to do with the brush, where to take it, or nothing while another player paints.</summary>
        string PaintHint => BrushFollowing ? null : !BrushHeld ? layout.hintPickBrush : blossoms != null ? layout.hintSweep : layout.hintFollow;

        /// <summary>What he says if you don't do this step (null: nothing to do now).</summary>
        string HelpNow()
        {
            switch (State)
            {
                case AS_State.Arrive: return letterInHand != null ? layout.helpLetter : layout.helpWindow;
                case AS_State.Invite: return invitePhase == 3 ? layout.helpWindow : null;
                case AS_State.TakeBrush: return BrushFollowing ? null : layout.lineTakeBrush;
                case AS_State.Paint: return BrushFollowing ? null : !BrushHeld ? layout.lineTakeBrush : blossoms != null ? layout.helpSweep : null;
                default: return null;   // reading the letter is left quiet; the hint says how to put it down
            }
        }

        void StepHelp(float dt)
        {
            if (State == AS_State.Paint)
            {
                if (BrushInUse != brushWasHeld)
                {
                    // let go of (it is back by the window, glowing) or taken again: the hint follows at once, his voice later
                    brushWasHeld = BrushInUse;
                    DropHelp();
                    idleFor = 0f;
                    helpSaid = 0;
                    Hint(PaintHint);
                }
                if (blossoms != null && blossoms.Opened != openedSeen) { openedSeen = blossoms.Opened; idleFor = 0f; }
            }
            bool quiet = lineNow == null && !lineLoading && lineQueue.Count == 0 && (talker == null || (!talker.IsBusy && !talker.ConversationActive));
            if (!quiet || SceneInputBlocked) return;
            if (State == AS_State.Paint && blossoms != null && BrushHeld && !halfwaySaid && blossoms.Fraction >= layout.blossomFinish * 0.5f)
            {
                halfwaySaid = true;
                Say(layout.lineHalfway);
                return;
            }
            string help = HelpNow();
            if (string.IsNullOrEmpty(help) || helpSaid >= layout.helpTimes) return;
            idleFor += dt;
            if (idleFor < layout.helpSeconds) return;
            idleFor = 0f;
            helpSaid++;
            Say(help);
        }

        bool IsHelp(string line) => line == layout.lineTakeBrush || line == layout.lineSweep || line == layout.lineHalfway ||
                                    line == layout.helpLetter || line == layout.helpWindow || line == layout.helpSweep;

        /// <summary>You did it: an instruction being said, or about to be, stops. His story lines still finish.</summary>
        void DropHelp()
        {
            if (talker == null) return;
            lineQueue.RemoveAll(IsHelp);
            if (lineLoading && IsHelp(lineComing))
            {
                if (lineRoutine != null) StopCoroutine(lineRoutine);
                lineRoutine = null;
                lineLoading = false;
            }
            if (lineNow == null || !IsHelp(lineNow)) return;
            if (!talker.IsBusy && talker.voice != null) talker.voice.Stop();
            lineNow = null;
            if (ui != null) ui.EndSpeech();
        }

        /// <summary>Makes `line`'s voice in the background (first: before the others waiting).</summary>
        void Want(string line, bool first)
        {
            if (string.IsNullOrEmpty(line) || lineClips.ContainsKey(line)) return;
            if (toVoice.Contains(line)) { if (!first) return; toVoice.Remove(line); }
            if (first) toVoice.Insert(0, line); else toVoice.Add(line);
            if (!voicing) StartCoroutine(VoiceLines());
        }

        IEnumerator VoiceLines()
        {
            voicing = true;
            while (toVoice.Count > 0)
            {
                string line = toVoice[0];
                toVoice.RemoveAt(0);
                AudioClip clip = null;
                yield return VincentVoice.Speak(line, c => clip = c);
                lineClips[line] = clip;   // null: no voice, the line shows as text
            }
            voicing = false;
        }

        /// <summary>Your question goes to Convai with what is happening in the story right now (after any notes on a
        /// thing you named, VincentObjectTalk), so "what should we paint?" makes sense to him. The proxy gets it as the
        /// scene sentence.</summary>
        void KeepStoryContext()
        {
            if (talker == null) return;
            talker.SceneContext = StoryNow();
            if (talker.QuestionContext == storyContext && storyContext != null) return;
            var inner = talker.QuestionContext;   // VincentObjectTalk's, set in its Start
            storyContext = q =>
            {
                string notes = inner?.Invoke(q);
                string now = "(What is happening now in this visit: " + StoryNow() + ")";
                return string.IsNullOrEmpty(notes) ? now : notes + " " + now;
            };
            talker.QuestionContext = storyContext;
        }

        /// <summary>Where the story is, in a sentence to him (ours, not from the letters).</summary>
        string StoryNow()
        {
            const string News = "Theo's letter of 31 January 1890 says Jo has given birth to a son, named Vincent Willem after you, " +
                                "and that Aurier has written about your work and your canvases hang in Brussels with Les Vingt. ";
            switch (State)
            {
                case AS_State.Arrive:
                    return "A letter from Theo has just come. You are holding it out to the visitor (it glows gold, with an arrow over it) and asking them to read it to you; you don't know its news yet.";
                case AS_State.ReadLetter:
                    return "The visitor is reading Theo's letter to you now; you are waiting to hear the news.";
                case AS_State.Invite:
                    return News + "You are overjoyed. The almond tree outside the window is coming into blossom, and you want to paint something " +
                           "for the baby's room; you have asked the visitor to help, starting by opening the window.";
                case AS_State.TakeBrush:
                    return News + "The window is open onto the almond tree. Your brush stands in a glass on the window sill, glowing gold with an arrow over it; the visitor is to take that one, not the two on the table.";
                case AS_State.Paint:
                    return News + "With your brush the visitor is waking the almond tree into blossom, branch by branch, through the open window.";
                default:
                    return News + "The almond tree is in full blossom against the blue sky, and you know what you will paint for the baby: branches of almond blossom.";
            }
        }

        /// <summary>The story's hint; "Hold B to ask Vincent" under it, as in The Starry Night. While you talk to him the
        /// hint is SpeechToProxy's ("Listening..."); the story's comes back after.</summary>
        void Hint(string line)
        {
            hintLine = line;
            ShowHint();
        }

        void ShowHint()
        {
            if (ui == null || (talker != null && talker.ConversationActive)) return;
            string line = hintLine;
            ui.SetHint(layout.hintTitle, line);
        }
    }
}
