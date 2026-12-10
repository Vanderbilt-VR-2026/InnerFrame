using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using InnerFrame.CafeTerrace.EditorTools;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.XR;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using Obj = UnityEngine.Object;

namespace InnerFrame.CafeTerrace
{
    /// <summary>
    /// The Café's choice card ("Follow Vincent" / "Back to the Gallery") in Play mode, pressed the way a headset presses
    /// it: XRI's simulated HMD and two simulated controllers drive the scene's own XR Origin with their TrackedPoseDrivers
    /// left ON, so the shared panel code sees tracked hands. (CT_CoffeePlayCheck and CT_FramePlayCheck switch those
    /// drivers off, and with them this class of bug.) The bug this guards: the ray that presses a card button always rests
    /// on the card's own panel (VG_ChoiceCard.cs, VG_PanelInteraction.Attach over the button row), so
    /// VG_PanelInteraction.ConsumingInput, and with it PlayerMenu.MenuOpen, is true at every press; the Café's handler on
    /// the card's Picked dropped every press while MenuOpen was true. Asked, on the layout as built, in Follow Vincent mode
    /// (as chosen in the Gallery; the card then has both answers):
    ///   - Finish pressed with the left controller's ray: the card opens with both answers;
    ///   - BACK pressed with the right controller's ray, and FOLLOW with the left's, each ray resting on the card's own
    ///     panel at the press (ConsumingInput and MenuOpen true): taken. Flow.GoBack and Flow.SetOff are counters here,
    ///     so nothing loads and he does not walk;
    ///   - the same press with nothing blocking is taken (the control for the rows below), and a press made while input
    ///     is genuinely blocked is NOT taken: the player menu open, the frame in which it was closed (PlayerMenu's
    ///     interaction window), a fade (SceneFader.IsFading), a click another panel consumed
    ///     (VG_PanelInteraction.ClickConsumed), and the card closed with its × (Flow.CardOpen false);
    ///   - with the player menu open the flow also hides the card itself (VG_ExitFlow's Choosing beat).
    /// Batch only (it quits the editor):
    ///   Unity -batchmode -projectPath . -executeMethod InnerFrame.CafeTerrace.CT_CardPlayCheck.RunBatch [-ctLogDir &lt;dir&gt;]
    /// Log: CT_cardplaycheck.log in Logs/CT_checks/ (or -ctLogDir), ending "RESULT: n passed, m failed"; exit 0 only if
    /// all passed. A throw anywhere in the run is a FAIL (exit 1); a wall-clock watchdog ends a stuck run as a FAIL
    /// (exit 2). Nothing is saved: Play-mode changes end with Play mode.
    /// </summary>
    [InitializeOnLoad]
    public static class CT_CardPlayCheck
    {
        const string On = "CT_CardPlayCheck.on", LogKey = "CT_CardPlayCheck.log", DeadlineKey = "CT_CardPlayCheck.deadline";
        const double WallSeconds = 360;
        static int passed, failed;
        static bool finished, made;

        static CT_CardPlayCheck()
        {
            if (SessionState.GetBool(On, false)) { EditorApplication.update -= Tick; EditorApplication.update += Tick; }
        }

        public static void RunBatch()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-ctLogDir");
            string dir = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.GetFullPath("Logs/CT_checks");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "CT_cardplaycheck.log");
            File.WriteAllText(path, "");
            SessionState.SetString(LogKey, path);
            SessionState.SetFloat(DeadlineKey, (float)(EditorApplication.timeSinceStartup + WallSeconds));
            SessionState.SetBool(On, true);
            EditorApplication.update -= Tick; EditorApplication.update += Tick;
            EditorSceneManager.OpenScene(CT_Setup.ScenePath, OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        internal static bool Running => SessionState.GetBool(On, false);
        internal static void Line(string s) => File.AppendAllText(SessionState.GetString(LogKey, "CT_cardplaycheck.log"), s + "\n");
        internal static void Info(string s) => Line("INFO " + s);
        internal static void Check(bool ok, string what) { if (ok) passed++; else failed++; Line((ok ? "PASS " : "FAIL ") + what); }

        static void Tick()
        {
            if (finished) return;
            if (EditorApplication.timeSinceStartup > SessionState.GetFloat(DeadlineKey, float.MaxValue))
            { Check(false, $"WATCHDOG: still running {WallSeconds} s (wall clock) after it started: stopped"); Finish(2); return; }
            if (!EditorApplication.isPlaying || made) return;
            made = true;
            new GameObject("CT_CardPlayCheck").AddComponent<CT_CardPlayRunner>();
        }

        internal static void Finish(int code)
        {
            if (finished) return;
            finished = true;
            var runner = Obj.FindAnyObjectByType<CT_CardPlayRunner>();
            if (runner != null) runner.Restore();
            if (code == 0 && (failed > 0 || passed == 0)) code = 1;
            Line($"RESULT: {passed} passed, {failed} failed");
            Debug.Log($"[CT Checks] the card in Play mode: {(code == 0 ? "PASS" : "FAIL")} ({passed} passed, {failed} failed); log {SessionState.GetString(LogKey, "")}");
            SessionState.SetBool(On, false);
            EditorApplication.update -= Tick;
            EditorApplication.Exit(code);
        }
    }

    /// <summary>CT_CardPlayCheck's Play-mode half: the tracked rig, the presses and the rows.</summary>
    public class CT_CardPlayRunner : MonoBehaviour
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static void Check(bool ok, string what) => CT_CardPlayCheck.Check(ok, what);
        static void Info(string s) => CT_CardPlayCheck.Info(s);
        static string F(float f, int d = 2) => f.ToString("F" + d, CultureInfo.InvariantCulture);
        /// <summary>A precondition: logged, not counted as a pass. If it does not hold, a FAIL row, and the run stops (the
        /// rows after it would mean nothing).</summary>
        static bool Require(bool ok, string what) { if (ok) Info("ok: " + what); else Check(false, "PRECONDITION " + what); return ok; }

        /// <summary>Follow Vincent mode, as chosen in the Gallery, before the Café's Start reads it (CT_ExitTrigger: guided).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void FollowVincentMode()
        {
            if (CT_CardPlayCheck.Running) InnerFrame.Gallery.GalleryExperience.Select(InnerFrame.Gallery.GalleryExperience.Mode.Guided);
        }

        CT_ExitTrigger exit; CT_Bootstrap cafe; VG_ExitFlow flow; VG_ChoiceCard card;
        XROrigin origin; Transform floor; NearFarInteractor R, L, presser;
        XRSimulatedHMD hmd; XRSimulatedController rDev, lDev;
        InputSettings.BackgroundBehavior bg; InputSettings.EditorInputBehaviorInPlayMode ed;
        bool settingsSaved, push, restored;
        Pose eye, rPose, lPose;
        float m = 1f;
        int backs, setOffs, picked;
        bool consumingAtPick, menuOpenAtPick, blocksAtPick, cardPanelAtPick;
        string atPick = "(the card's Picked did not fire)";

        void Start() => StartCoroutine(Guard(Run()));

        /// <summary>Runs the check and every coroutine it yields inside one try: a throw anywhere is a FAIL, never a hang.</summary>
        IEnumerator Guard(IEnumerator body)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(body);
            while (stack.Count > 0)
            {
                object current;
                try
                {
                    if (!stack.Peek().MoveNext()) { stack.Pop(); continue; }
                    current = stack.Peek().Current;
                }
                catch (Exception e) { Check(false, "the check threw: " + e); CT_CardPlayCheck.Finish(1); yield break; }
                if (current is IEnumerator nested) { stack.Push(nested); continue; }
                yield return current;
            }
            CT_CardPlayCheck.Finish(0);
        }

        // ------------------------------------------------------------------------------------------------- the run

        IEnumerator Run()
        {
            float until = Time.realtimeSinceStartup + 60f;
            while ((exit == null || !exit.Ready) && Time.realtimeSinceStartup < until)
            {
                exit = FindAnyObjectByType<CT_ExitTrigger>(); cafe = FindAnyObjectByType<CT_Bootstrap>();
                yield return null;
            }
            if (!Require(exit != null && exit.Ready && cafe != null, "the Café came up in Play mode with Charlyne's exit (CT_ExitTrigger) ready")) yield break;
            flow = exit.Flow;
            m = cafe.layout.rigScale;
            if (!Require(InnerFrame.Gallery.GalleryExperience.Selected == InnerFrame.Gallery.GalleryExperience.Mode.Guided && exit.Lead != null && flow.next != null,
                $"Follow Vincent mode: he leads on from here (a walk set up, the way on: {flow.next ?? "none"})")) yield break;

            yield return Rig();
            if (R == null || L == null) yield break;

            // ---- Finish, through XRI ----
            yield return Lower(R); yield return Lower(L);
            var plate = (RectTransform)exit.FinishButton.transform;
            Vector3 side = Flat(cafe.SpawnPose.position - plate.position).normalized;
            Vector3 at = plate.position + side * 1.0f * m;
            at.y = cafe.PainterPose.position.y + 1.6f * m;
            SetEye(at, plate.position);
            until = Time.realtimeSinceStartup + 120f;
            while (!exit.FinishButton.interactable && Time.realtimeSinceStartup < until) yield return null;
            if (!Require(exit.FinishButton.interactable, "her Finish plate can be pressed (Vincent quiet, nothing blocking)")) yield break;
            // ---- FINISH WITH THE OTHER HAND'S RAY RESTING ON A SHOWN PANEL (2026-12-10, demo blocker "the way on does
            // nothing"). On a headset the idle hand points somewhere: Vincent's caption, the frame's hint plate, any shared
            // panel, each a VG_PanelInteraction. One ray resting on one within reach makes ConsumingInput, and with it
            // PlayerMenu.MenuOpen, true for the whole scene; Finish's guard and its interactable read MenuOpen, so the plate
            // went grey and dropped every press. The stand-in is a shared panel made the way they all are (Attach). ----
            var standIn = StandInPanel(eye.position + (EyeRight * 0.35f + EyeAhead * 0.9f - Vector3.up * 0.25f) * m);
            yield return Aim(R, HandRest(R), standIn.TransformPoint(standIn.rect.center));
            yield return Settle(0.3f, 8);
            bool resting = VG_PanelInteraction.ConsumingInput && PlayerMenu.MenuOpen && !PlayerMenu.BlocksSceneInput;
            string idle = State(); bool live = exit.FinishButton.interactable;
            yield return Press(L, plate, lowerOther: false);
            until = Time.realtimeSinceStartup + 10f;
            while (!flow.CardOpen && Time.realtimeSinceStartup < until) yield return null;
            Check(resting && live && flow.CardOpen,
                $"FINISH pressed with the left ray WHILE THE RIGHT RAY RESTS ON A SHOWN PANEL (an idle hand): the plate stays live and the card opens " +
                $"(the right ray on the panel: ConsumingInput and MenuOpen true, BlocksSceneInput false: {resting}; plate interactable {live}; card open {flow.CardOpen}; {idle})");
            Destroy(standIn.root.gameObject);
            if (!flow.CardOpen)
            {
                Info("diagnosis: the same Finish press with the right ray lowered off every panel follows");
                yield return Press(L, plate);
            }
            until = Time.realtimeSinceStartup + 30f;
            while (!flow.CardOpen && Time.realtimeSinceStartup < until) yield return null;
            card = flow.card;
            if (!Require(flow.CardOpen && card.Buttons.Length == 2 && card.Buttons[0].name == CT_ExitTrigger.GoOn && card.Buttons[1].name == VG_ExitFlow.Back,
                $"Finish pressed with the left controller's ray: the card opens with both answers ({(card != null ? string.Join(", ", card.Buttons.Select(b => b.name)) : "no card")}; Flow {flow.Now})")) yield break;
            SetEye(at, (card.Buttons[0].position + card.Buttons[1].position) * 0.5f);
            yield return Settle(0.4f, 10);

            // ---- what the card's buttons lead to, counted; a reader ahead of the Café's own handler ----
            flow.GoBack = () => backs++;
            flow.SetOff = () => setOffs++;
            var field = typeof(VG_ChoiceCard).GetField("Picked", Any);
            var handlers = field != null ? field.GetValue(card) as Action<int> : null;
            if (!Require(handlers != null && handlers.GetInvocationList().Length == 1, "the card's Picked has one handler, the Café's (CT_ExitTrigger.OpenChoice)")) yield break;
            field.SetValue(card, (Action<int>)Delegate.Combine((Action<int>)AtPick, handlers));
            var follow = card.Buttons[0]; var back = card.Buttons[1];

            // ---- the buttons, pressed through XRI with the ray resting on the card's own panel ----
            int b0 = backs, p0 = picked;
            yield return Press(R, back);
            Check(picked == p0 + 1 && consumingAtPick && menuOpenAtPick && cardPanelAtPick && !blocksAtPick && backs == b0 + 1 && flow.Now == VG_ExitFlow.Beat.Leaving,
                $"BACK TO THE GALLERY pressed with the right controller's ray, resting on the card's own panel: TAKEN (Flow.Pick(1): GoBack {backs - b0}x, Flow {flow.Now}; {atPick})");
            yield return Reopen();
            int s0 = setOffs; p0 = picked;
            yield return Press(L, follow);
            Check(picked == p0 + 1 && consumingAtPick && menuOpenAtPick && cardPanelAtPick && !blocksAtPick && setOffs == s0 + 1 && flow.Now == VG_ExitFlow.Beat.Walking,
                $"FOLLOW VINCENT pressed with the left controller's ray, resting on the card's own panel: TAKEN (Flow.Pick(0): he sets off {setOffs - s0}x, Flow {flow.Now}; {atPick})");

            // ---- the same press while input is genuinely blocked: NOT taken. Rays off every panel first. ----
            yield return Lower(R); yield return Lower(L);
            yield return Reopen();
            Click(back, out bool taken, out string state);
            Check(taken && flow.Now == VG_ExitFlow.Beat.Leaving, $"control: the press with nothing blocking is taken ({state}; Flow {flow.Now})");

            // the player menu open. The flow hides the card a frame later itself (checked below); held off here so the
            // Café handler's own guard is what is asked.
            yield return Reopen();
            var hides = flow.MenuOpen;
            flow.MenuOpen = () => false;
            PlayerMenu.Instance.Toggle();
            yield return Frames(3);   // PlayerMenu's interaction window (this frame and the next) over: only the open menu left
            Click(back, out taken, out state);
            Check(PlayerMenu.ModalOpen && !VG_PanelInteraction.ClickConsumed && !SceneFader.IsFading && !taken,
                $"THE PLAYER MENU OPEN: the press is NOT taken ({state}; Flow {flow.Now})");
            if (taken) yield return Reopen();
            // the click that closes the menu must not reach the card in the same frame
            PlayerMenu.Instance.Toggle();
            Click(back, out taken, out state);
            Check(!PlayerMenu.ModalOpen && PlayerMenu.BlocksSceneInput && !VG_PanelInteraction.ClickConsumed && !SceneFader.IsFading && !taken,
                $"THE FRAME THE MENU WAS CLOSED IN (PlayerMenu's interaction window): the press is NOT taken ({state}; Flow {flow.Now})");
            flow.MenuOpen = hides;
            if (taken) yield return Reopen();
            yield return Frames(3);

            // a fade (SceneFader.IsFading: a scene change under way), set and cleared within this frame
            var fader = SceneFader.Instance;
            var busy = typeof(SceneFader).GetField("busy", Any);
            if (busy == null) throw new MissingFieldException("SceneFader.busy: renamed? this row sets it for one frame");
            busy.SetValue(fader, true);
            Click(back, out taken, out state);
            busy.SetValue(fader, false);
            Check(state.Contains("IsFading=True") && !taken, $"A FADE UNDER WAY: the press is NOT taken ({state}; Flow {flow.Now})");
            if (taken) yield return Reopen();

            // a click another panel has consumed (a × or a drag: VG_PanelInteraction.Consume, for this frame and the next)
            VG_PanelInteraction.Consume();
            Click(back, out taken, out state);
            Check(VG_PanelInteraction.ClickConsumed && !PlayerMenu.ModalOpen && !taken,
                $"A CLICK ANOTHER PANEL CONSUMED: the press is NOT taken ({state}; Flow {flow.Now})");
            if (taken) yield return Reopen();
            yield return Frames(3);

            // the card closed with its ×, and a press already on its way to the button
            card.Dismiss();
            int before = backs;
            var nowBefore = flow.Now;
            state = State();
            back.GetComponent<Button>().onClick.Invoke();
            taken = backs != before || flow.Now != nowBefore;
            Check(!flow.CardOpen && nowBefore == VG_ExitFlow.Beat.Choosing && !taken,
                $"THE CARD CLOSED WITH ITS ×: a press still on its way is NOT taken ({state}; Flow {flow.Now})");
            yield return Reopen();

            // the flow's own layer: with the menu open it hides the card, so there is nothing to press
            PlayerMenu.Instance.Toggle();
            yield return Frames(3);
            bool hidden = PlayerMenu.ModalOpen && !card.Shown && !flow.CardOpen;
            Check(hidden, $"with the player menu open the flow hides the card itself (shown {card.Shown}, ModalOpen {PlayerMenu.ModalOpen})");
            PlayerMenu.Instance.Toggle();
            yield return Frames(3);
            until = Time.realtimeSinceStartup + 5f;
            while (!flow.CardOpen && Time.realtimeSinceStartup < until) yield return null;
            Require(flow.CardOpen, "and shows it again once the menu is closed");
        }

        void AtPick(int answer)
        {
            picked++;
            consumingAtPick = VG_PanelInteraction.ConsumingInput;
            menuOpenAtPick = PlayerMenu.MenuOpen;
            blocksAtPick = PlayerMenu.BlocksSceneInput;
            cardPanelAtPick = presser != null && CardPanelUnder(presser);
            atPick = $"answer {answer}; at the press CardOpen={flow.CardOpen}, MenuOpen={menuOpenAtPick} (ConsumingInput={consumingAtPick}; " +
                     $"the card's own panel under the pressing ray: {cardPanelAtPick}), BlocksSceneInput={blocksAtPick}, IsFading={SceneFader.IsFading}";
        }

        /// <summary>Whether this hand's ray hits the card's own panel within its reach: the test ConsumingInput makes.</summary>
        bool CardPanelUnder(NearFarInteractor h)
        {
            var hit = typeof(VG_PanelInteraction).GetMethod("Hit", Any, null, new[] { typeof(Ray), typeof(float) }, null);
            if (hit == null) throw new MissingMethodException("VG_PanelInteraction.Hit(Ray, float): renamed? the check asks it which panel a ray is on");
            var o = h.curveOrigin != null ? h.curveOrigin : h.transform;
            float reach = h.farInteractionCaster is CurveInteractionCaster c ? c.castDistance : 2f;
            return card.Follow.DisplayCanvas.GetComponentsInChildren<VG_PanelInteraction>(true)
                .Any(p => p.isActiveAndEnabled && (bool)hit.Invoke(p, new object[] { new Ray(o.position, o.forward), reach }));
        }

        string State() =>
            $"CardOpen={flow.CardOpen}, BlocksSceneInput={PlayerMenu.BlocksSceneInput} (ModalOpen={PlayerMenu.ModalOpen}, " +
            $"ClickConsumed={VG_PanelInteraction.ClickConsumed}, IsFading={SceneFader.IsFading}), MenuOpen={PlayerMenu.MenuOpen}";

        /// <summary>A click on the button through the EventSystem (Button.OnPointerClick), this frame; taken if Flow.Pick ran.</summary>
        void Click(RectTransform button, out bool taken, out string state)
        {
            int b = backs, s = setOffs; var now = flow.Now;
            state = State();
            var data = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            ExecuteEvents.Execute(button.gameObject, data, ExecuteEvents.pointerClickHandler);
            taken = backs != b || setOffs != s || flow.Now != now;
        }

        /// <summary>The card open again on the same flow, as VG_ExitFlow.Open does after a failed departure.</summary>
        IEnumerator Reopen()
        {
            if (card.Dismissed) card.RestoreDismissed();
            if (flow.Now != VG_ExitFlow.Beat.Choosing)
            {
                var open = typeof(VG_ExitFlow).GetMethod("Open", Any);
                if (open == null) throw new MissingMethodException("VG_ExitFlow.Open: renamed? the check reopens the card with it");
                open.Invoke(flow, null);
            }
            float until = Time.realtimeSinceStartup + 5f;
            while (!flow.CardOpen && Time.realtimeSinceStartup < until) yield return null;
            if (!flow.CardOpen) throw new InvalidOperationException($"the card did not open again (Flow {flow.Now}, shown {card.Shown})");
            yield return Settle(0.3f, 8);
        }

        // ------------------------------------------------------------------------------------------------- the rig

        IEnumerator Rig()
        {
            var s = InputSystem.settings; bg = s.backgroundBehavior; ed = s.editorInputBehaviorInPlayMode; settingsSaved = true;
            s.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            s.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            SimulatedInputLayoutLoader.Initialize();
            hmd = InputSystem.AddDevice<XRSimulatedHMD>();
            rDev = InputSystem.AddDevice<XRSimulatedController>(); lDev = InputSystem.AddDevice<XRSimulatedController>();
            InputSystem.SetDeviceUsage(rDev, UnityEngine.InputSystem.CommonUsages.RightHand);
            InputSystem.SetDeviceUsage(lDev, UnityEngine.InputSystem.CommonUsages.LeftHand);
            yield return new WaitForSecondsRealtime(1f);
            foreach (var d in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(b => b != null && b.GetType().Name == "DesktopTestRig").ToArray())
                d.gameObject.SetActive(false);
            origin = FindObjectsByType<XROrigin>(FindObjectsInactive.Include, FindObjectsSortMode.None).Single();
            origin.gameObject.SetActive(true);
            foreach (var b in origin.GetComponentsInChildren<Behaviour>(true))
                if (b.enabled && (b is LocomotionProvider || b.GetType().Name == "XRInputModalityManager")) b.enabled = false;
            foreach (var t in origin.GetComponentsInChildren<Transform>(true))
                if (t.name == "Left Controller" || t.name == "Right Controller") t.gameObject.SetActive(true);
            floor = origin.CameraFloorOffsetObject.transform;
            var hands = origin.GetComponentsInChildren<NearFarInteractor>(true);
            R = hands.Single(h => h.handedness == InteractorHandedness.Right);
            L = hands.Single(h => h.handedness == InteractorHandedness.Left);
            foreach (var h in new[] { R, L })
            {
                h.selectInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue; h.selectInput.QueueManualState(false, 0f);
                h.uiPressInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue; h.uiPressInput.QueueManualState(false, 0f);
            }
            var vin = cafe.VincentPose;
            SetEye(vin.position + vin.forward * 1.0f * m + Vector3.up * 1.6f * m, vin.position + Vector3.up * 1.6f * m);
            SetHand(R, HandRest(R), eye.rotation); SetHand(L, HandRest(L), eye.rotation);
            InputSystem.onBeforeUpdate += BeforeInput;
            push = true;
            yield return Settle(1.0f, 20);
            bool tracked = new[] { R, L }.All(h =>
            {
                var tpd = h.GetComponentInParent<TrackedPoseDriver>();
                return h.isActiveAndEnabled && h.enableUIInteraction && h.TryGetUIModel(out _) && tpd != null && tpd.isActiveAndEnabled &&
                       Vector3.Distance(Ctl(h).position, HandRest(h)) < 0.005f;
            });
            Require(tracked, $"both Near-Far Interactors on, registered with the UI, their TrackedPoseDrivers ON and following the simulated controllers " +
                           $"(right {F(Vector3.Distance(Ctl(R).position, HandRest(R)), 3)} m, left {F(Vector3.Distance(Ctl(L).position, HandRest(L)), 3)} m off)");
            Info($"rigScale {F(cafe.layout.rigScale)}, worldScale {F(cafe.layout.worldScale)}; EventSystem {EventSystem.current?.currentInputModule?.GetType().Name}; " +
                 $"XR device active {UnityEngine.XR.XRSettings.isDeviceActive}; a mouse {(Mouse.current != null ? "present" : "absent")}");
            if (!tracked) { R = L = null; }
        }

        void BeforeInput()
        {
            if (!push || floor == null || hmd == null || InputState.currentUpdateType != InputUpdateType.Dynamic) return;
            try
            {
                Vector3 e = floor.InverseTransformPoint(eye.position); Quaternion q = Quaternion.Inverse(floor.rotation) * eye.rotation;
                InputSystem.QueueStateEvent(hmd, new XRSimulatedHMDState
                {
                    centerEyePosition = e, centerEyeRotation = q, devicePosition = e, deviceRotation = q,
                    leftEyePosition = e, leftEyeRotation = q, rightEyePosition = e, rightEyeRotation = q, isTracked = true, trackingState = 3
                });
                InputSystem.QueueStateEvent(rDev, Pad(rPose));
                InputSystem.QueueStateEvent(lDev, Pad(lPose));
            }
            catch (Exception ex) { push = false; Check(false, "posing the simulated devices threw: " + ex); CT_CardPlayCheck.Finish(1); }
        }

        XRSimulatedControllerState Pad(Pose w) => new XRSimulatedControllerState
        {
            devicePosition = floor.InverseTransformPoint(w.position), deviceRotation = Quaternion.Inverse(floor.rotation) * w.rotation,
            isTracked = true, trackingState = 3
        };

        public void Restore()
        {
            if (restored) return;
            restored = true; push = false;
            InputSystem.onBeforeUpdate -= BeforeInput;
            foreach (var d in new InputDevice[] { hmd, rDev, lDev })
                try { if (d != null && d.added) InputSystem.RemoveDevice(d); } catch (Exception e) { Info("remove device: " + e.Message); }
            if (settingsSaved) { var s = InputSystem.settings; s.backgroundBehavior = bg; s.editorInputBehaviorInPlayMode = ed; }
        }

        void OnDestroy() => Restore();

        // ------------------------------------------------------------------------------------------------- poses

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
        static IEnumerator Settle(float seconds, int minFrames)
        {
            float end = Time.realtimeSinceStartup + seconds; int frames = 0;
            do { frames++; yield return null; } while (frames < minFrames || Time.realtimeSinceStartup < end);
        }
        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        Transform Ctl(NearFarInteractor h) => h.GetComponentInParent<TrackedPoseDriver>().transform;
        static Transform CastFrom(NearFarInteractor h) => h.farInteractionCaster.effectiveCastOrigin != null ? h.farInteractionCaster.effectiveCastOrigin : h.transform;
        void SetHand(NearFarInteractor h, Vector3 p, Quaternion q) { if (h == R) rPose = new Pose(p, q); else lPose = new Pose(p, q); }
        void SetEye(Vector3 p, Vector3 lookAt) => eye = new Pose(p, Quaternion.LookRotation(lookAt - p));
        Vector3 EyeRight => eye.rotation * Vector3.right;
        Vector3 EyeAhead => Flat(eye.rotation * Vector3.forward).normalized;
        Vector3 HandRest(NearFarInteractor h) => eye.position + (EyeRight * (h == R ? 0.22f : -0.22f) - Vector3.up * 0.3f + EyeAhead * 0.3f) * m;
        Vector3 HandAside(NearFarInteractor h) => eye.position + (EyeRight * (h == R ? 0.8f : -0.8f) - Vector3.up * 0.55f + EyeAhead * 0.35f) * m;

        /// <summary>The hand at `handAt`, turned until its far ray points at `target`, then held until the far caster's
        /// stabilized origin is still (it lags a turn).</summary>
        IEnumerator Aim(NearFarInteractor h, Vector3 handAt, Vector3 target)
        {
            SetHand(h, handAt, Quaternion.LookRotation(target - handAt));
            for (int i = 0; i < 10; i++)
            {
                yield return Frames(2);
                var o = CastFrom(h);
                SetHand(h, handAt, Quaternion.FromToRotation(o.forward, (target - o.position).normalized) * Ctl(h).rotation);
            }
            var from = CastFrom(h); Vector3 p = from.position; Quaternion r = from.rotation; int still = 0;
            float until = Time.realtimeSinceStartup + 3f;
            while (still < 10 && Time.realtimeSinceStartup < until)
            {
                yield return null;
                still = (from.position - p).sqrMagnitude < 1e-8f && Quaternion.Angle(from.rotation, r) < 0.01f ? still + 1 : 0;
                p = from.position; r = from.rotation;
            }
        }

        /// <summary>This hand's ray turned down at the floor beside it: off every panel.</summary>
        IEnumerator Lower(NearFarInteractor h)
        {
            var at = HandAside(h);
            yield return Aim(h, at, at + Vector3.down + EyeAhead * 0.2f);
        }

        bool RayOn(NearFarInteractor h, Transform target) =>
            h.TryGetCurrentUIRaycastResult(out var r) && r.gameObject != null && r.gameObject.transform.IsChildOf(target);

        /// <summary>A shared world panel facing the eye at `at`, made as every shared panel is (VG_PanelInteraction.Attach on
        /// a world-space canvas), 0.4 x 0.25 player m: the stand-in for Vincent's caption or a hint plate.</summary>
        RectTransform StandInPanel(Vector3 at)
        {
            var rect = new GameObject("CT_CheckStandInPanel", typeof(RectTransform)).GetComponent<RectTransform>();
            var canvas = rect.gameObject.AddComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace;
            rect.position = at; rect.rotation = Quaternion.LookRotation(at - eye.position);
            rect.localScale = Vector3.one * m / VG_UI.UnitsPerMetre;
            rect.sizeDelta = new Vector2(0.4f, 0.25f) * VG_UI.UnitsPerMetre;
            var face = VG_UI.Rect("Panel", rect, new Vector2(0.5f, 0.5f), Vector2.zero);
            face.sizeDelta = rect.sizeDelta;
            face.gameObject.AddComponent<Image>().color = new Color(0.1f, 0.15f, 0.3f, 1f);
            VG_PanelInteraction.Attach(face, rect, canvas);
            return face;
        }

        /// <summary>A trigger press through XRI's UI (the interactor's uiPressInput), the other hand's ray lowered first
        /// (unless `lowerOther` is false: it stays where it rests).</summary>
        IEnumerator Press(NearFarInteractor h, RectTransform target, bool lowerOther = true)
        {
            if (lowerOther) yield return Lower(h == R ? L : R);
            yield return Aim(h, HandRest(h), target.TransformPoint(target.rect.center));
            int on = 0; float until = Time.realtimeSinceStartup + 3f;
            while (on < 5 && Time.realtimeSinceStartup < until) { yield return null; on = RayOn(h, target) ? on + 1 : 0; }
            if (on < 5) Info($"{(h == R ? "right" : "left")} ray not steady on '{target.name}' before the press");
            presser = h;
            h.uiPressInput.QueueManualState(true, 1f);
            yield return Settle(0.15f, 8);
            h.uiPressInput.QueueManualState(false, 0f);
            yield return Settle(0.3f, 8);
            presser = null;
        }
    }
}
