using System;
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
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;
using UnityEngine.XR.OpenXR.Features.Interactions;
using Obj = UnityEngine.Object;

namespace InnerFrame.CafeTerrace
{
    /// <summary>
    /// The coffee in Play mode, through XRI's own Near-Far Interactors: what CT_CoffeeCheck (edit mode, Take/LetGo by code,
    /// a stand-in exit flow) cannot see. The Café scene as it is, entered in Play; the frame planted right by code (its
    /// XRI path is CT_FramePlayCheck's); then, once Vincent has set the cup down, everything with the calls XRI makes on a
    /// grip press and release (XRInteractionManager.SelectEnter / SelectExit), so CT_Cup's selectEntered / selectExited
    /// path, its LateUpdate let-go and XRI's attach run as on a headset; and Charlyne's own Finish plate and flow
    /// (CT_ExitTrigger, gated by CT_Coffee once her Start has made it). Asked, in order:
    ///   - picked up by the right hand: in it, its collider a trigger, following the hand;
    ///   - brought to the mouth (the camera's): a sip, the level down, the sound, his line for it;
    ///   - a hand-over to the left hand: XRI lets the right go and selects with the left in one call
    ///     (XRInteractionManager.ResolveExistingSelect), and CT_Cup settles a let-go only in LateUpdate, so it is no let-go:
    ///     not put down, not sent back, no sound;
    ///   - Finish pressed with the cup in hand: her card does not open, and the hint plate says why (never silent);
    ///   - let go: it still reads as held until LateUpdate, then glides back to the table, solid again; when Vincent is
    ///     back at his easel her card opens;
    ///   - the card open, the cup taken again: the card hides while it is in a hand and comes back when it is let go.
    /// Batch only (it quits the editor):
    ///   Unity -batchmode -projectPath . -executeMethod InnerFrame.CafeTerrace.CT_CoffeePlayCheck.RunBatch [-ctLogDir &lt;dir&gt;]
    /// Log: CT_coffeeplaycheck.log in Logs/CT_checks/ (or -ctLogDir), with a "RESULT: n passed, m failed" line; exit 0 only
    /// if all passed. A watchdog (wall clock) ends a stuck run as a FAIL with exit 2. Waits for his lines are by event, with
    /// long game-time limits: his voice may be fetched over the network, in wall time, while batch Play runs faster.
    /// Batch mechanics as CT_FramePlayCheck's (the DesktopTestRig removed, InputSystem.Update forced when needed, the head
    /// and hands posed by the check). Nothing is saved: Play-mode changes end with Play mode.
    /// </summary>
    [InitializeOnLoad]
    public static class CT_CoffeePlayCheck
    {
        const string On = "CT_CoffeePlayCheck.on", LogKey = "CT_CoffeePlayCheck.log", DeadlineKey = "CT_CoffeePlayCheck.deadline";
        const double WallSeconds = 420;
        const float LineLimit = 900f;   // game seconds for anything that waits on his voice
        static readonly List<string> lines = new List<string>(), errors = new List<string>();
        static int passed, failed;

        sealed class Until { public Func<bool> c; public float s; }
        static IEnumerator<object> routine; static float waitTime; static int waitFrame; static Func<bool> waitCond; static float condDeadline;
        static CT_FrameBootstrap boot; static CT_Bootstrap cafe; static CT_Coffee coffee; static CT_Cup cup; static CT_FrameQuest quest; static CT_ExitTrigger exit;
        static CT_FrameSounds sounds; static XRGrabInteractable grab; static SpeechToProxy talker;
        static NearFarInteractor nearFar, leftNearFar; static SphereInteractionCaster caster, leftCaster;
        static Transform head, rightCtl, leftCtl; static UnityEngine.InputSystem.XR.XRController dev, leftDev;
        static float m; static Vector3 headAt, handPos, leftPos; static Quaternion headRot, handRot, leftRot;
        static bool driveHand, driveLeft, forceInput, finished, settingsSaved;
        static int takesByPress, takesBySelect, releasesByPress, releasesBySelect;
        static bool exitHeldThen, exitReturningThen; static int exits;
        static InputSettings.BackgroundBehavior bg; static InputSettings.EditorInputBehaviorInPlayMode ed;

        static CT_CoffeePlayCheck()
        {
            if (SessionState.GetBool(On, false)) Hook();
        }

        static void Hook()
        {
            Application.logMessageReceived -= Logged; Application.logMessageReceived += Logged;
            EditorApplication.update -= Tick; EditorApplication.update += Tick;
        }

        static void Logged(string msg, string stack, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error)
                errors.Add($"{type}: {msg.Split('\n')[0]} | {(stack ?? "").Split('\n').FirstOrDefault(s => s.Contains("CafeTerrace")) ?? ""}");
        }

        public static void RunBatch()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-ctLogDir");
            string dir = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.GetFullPath("Logs/CT_checks");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "CT_coffeeplaycheck.log");
            File.WriteAllText(path, "");
            SessionState.SetString(LogKey, path);
            SessionState.SetFloat(DeadlineKey, (float)(EditorApplication.timeSinceStartup + WallSeconds));
            SessionState.SetBool(On, true);
            Hook();
            EditorSceneManager.OpenScene(CT_Setup.ScenePath, OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        static void Line(string s) { lines.Add(s); File.AppendAllText(SessionState.GetString(LogKey, "CT_coffeeplaycheck.log"), s + "\n"); }
        static void Info(string s) => Line("INFO " + s);
        static void Check(bool ok, string what) { if (ok) passed++; else failed++; Line((ok ? "PASS " : "FAIL ") + what); }
        static string F(float f, int d = 2) => f.ToString("F" + d, CultureInfo.InvariantCulture);

        static void Tick()
        {
            if (finished) return;
            if (EditorApplication.timeSinceStartup > SessionState.GetFloat(DeadlineKey, float.MaxValue))
            { failed++; Line($"FAIL WATCHDOG: still running {WallSeconds} s (wall clock) after it started: stopped"); Finish(2); return; }
            if (!EditorApplication.isPlaying) return;
            if (Time.captureFramerate != 60) Time.captureFramerate = 60;
            try { Step(); }
            catch (Exception e) { failed++; Line("FAIL the check threw: " + e); Finish(1); }
        }

        static void Step()
        {
            if (head != null) head.SetPositionAndRotation(headAt, headRot);
            if (driveHand && rightCtl != null) rightCtl.SetPositionAndRotation(handPos, handRot);
            if (driveLeft && leftCtl != null) leftCtl.SetPositionAndRotation(leftPos, leftRot);
            if (routine == null) { if (Time.time < 1f) return; routine = Run().GetEnumerator(); }
            if (Time.time < waitTime || Time.frameCount < waitFrame) return;
            if (waitCond != null) { if (!waitCond() && Time.time < condDeadline) return; waitCond = null; }
            if (!routine.MoveNext()) { Finish(failed == 0 ? 0 : 1); return; }
            switch (routine.Current)
            {
                case float s: waitTime = Time.time + s; break;
                case int n: waitFrame = Time.frameCount + n; break;
                case Func<bool> c: waitCond = c; condDeadline = Time.time + 5f; break;
                case Until u: waitCond = u.c; condDeadline = Time.time + u.s; break;
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        static IEnumerable<object> Run()
        {
            cafe = Obj.FindAnyObjectByType<CT_Bootstrap>();
            boot = Obj.FindAnyObjectByType<CT_FrameBootstrap>();
            exit = Obj.FindAnyObjectByType<CT_ExitTrigger>();
            var origin = Obj.FindObjectsByType<XROrigin>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
            coffee = boot != null ? boot.Coffee : null;
            Check(cafe != null && boot != null && coffee != null && coffee.Cup != null && exit != null && origin != null,
                "THE COFFEE ADDED ITSELF with the frame when the scene loaded in Play mode (CT_Coffee and its cup), beside Charlyne's exit and an XR Origin");
            if (cafe == null || boot == null || coffee == null || exit == null || origin == null) yield break;
            if (!Setup(origin)) yield break;
            yield return new Until { c = () => coffee.Gated != null, s = 10f };
            Check(coffee.Gated != null && coffee.Gated == exit.Flow, "the coffee gates her flow once her Start has made it (CT_ExitTrigger.Flow)");
            yield return 5;

            // ---- the right controller, as CT_FramePlayCheck brings it up ----
            Send(dev, ("isTracked", 1f), ("trackingState", 3f));
            yield return (Func<bool>)(() => Btn(dev, "isTracked"));
            if (!Btn(dev, "isTracked")) { forceInput = true; ForceUpdate(); Info("the batch player loop did not process the controller's event within 5 s: InputSystem.Update forced from here on"); }
            yield return (Func<bool>)(() => rightCtl.gameObject.activeInHierarchy);
            if (!rightCtl.gameObject.activeInHierarchy)
            {
                Info("the Right Controller was not switched on by XRI's modality manager within 5 s: switched on by the check");
                for (var t = rightCtl; t != null; t = t.parent) t.gameObject.SetActive(true);
            }
            foreach (var b in rightCtl.GetComponentsInChildren<Behaviour>(true))
                if (b.GetType().Name.Contains("TrackedPoseDriver")) b.enabled = false;
            nearFar = rightCtl.GetComponentInChildren<NearFarInteractor>(true);
            caster = nearFar != null ? nearFar.GetComponent<SphereInteractionCaster>() : null;
            Check(nearFar != null && nearFar.isActiveAndEnabled && caster != null, "XRI's Right Near-Far Interactor is there and on, with its near caster");
            if (nearFar == null || caster == null) yield break;
            driveHand = true; handRot = rightCtl.rotation; handPos = rightCtl.position + Vector3.up * 30f * m;   // out of the way

            // ---- the frame planted right, by code (its XRI path is CT_FramePlayCheck's) ----
            var carry = boot.Frame; var w = boot.Window;
            Quaternion heading = cafe.PainterPose.rotation; Vector3 spot = cafe.PainterPose.position;
            headAt = spot + Vector3.up * 1.6f * m; headRot = heading;
            w.Head = head;
            carry.Take();
            carry.transform.SetPositionAndRotation(headAt + heading * new Vector3(0f, -0.1f, 0.45f) * m, heading * Quaternion.Euler(10f, 0f, 4f));
            yield return 1f;
            bool planted = carry.TryPlant();
            yield return new Until { c = () => quest.State == CT_FrameStep.NightWithoutBlack, s = 5f };
            Check(planted && w.PlantedCorrect && quest.State == CT_FrameStep.NightWithoutBlack && coffee.Now != CT_CoffeeStep.Waiting,
                $"the frame planted right on his spot: the steps reach \"A night without black\" and the coffee starts ({coffee.Now})");
            float t0 = Time.time;
            yield return new Until { c = () => coffee.Now == CT_CoffeeStep.AtTable, s = LineLimit };
            Check(coffee.Now == CT_CoffeeStep.AtTable && cup.Served && cup.AtHome && !cup.CollidersAreTriggers,
                $"HE HAS SET THE CUP DOWN on {CT_Coffee.TableName}, {F(Time.time - t0, 1)} game s after the plant (his lines first, then the walk): it is solid on the table ({coffee.Now})");
            if (!cup.Served) yield break;

            // ---- the visitor at the table ----
            Vector3 street = coffee.StandAt - cup.Home.position; street.y = 0f; street.Normalize();
            Vector3 feet = new Vector3(cup.Home.position.x, coffee.HomePosition.y, cup.Home.position.z) + street * 0.55f * m;
            Quaternion facing = Quaternion.LookRotation(-street);
            headAt = feet + Vector3.up * 1.6f * m; headRot = facing;
            yield return 3;
            Check(Camera.main != null && Camera.main.transform == head, $"the cup's mouth is the main camera's, the head the check poses ({(Camera.main != null ? Camera.main.name : "none")})");

            // ---- picked up ----
            foreach (var y in Take()) yield return y;
            Check(grab.isSelected && grab.interactorsSelecting.Contains(nearFar) && cup.Held && cup.CollidersAreTriggers && cup.GetComponentsInChildren<Collider>(true).All(c => c.isTrigger),
                "PICKED UP through XRI (SelectEnter by the Right Near-Far Interactor): in the hand, its collider a trigger (GravityProvider cannot stand the player on it)");
            if (!grab.isSelected) yield break;
            // 2026-12-10 (fix/cafe-way-on): taking the cup is the drink. He asks at the table, and the card opens at once
            yield return new Until { c = () => exit.Flow.CardOpen, s = 3f };
            Check(exit.Flow.CardOpen && coffee.AskedAtTable && coffee.Now == CT_CoffeeStep.AtTable && coffee.LastLine == CT_Coffee.LineBack && cup.Sips == 0 && cup.Held,
                $"TAKING THE CUP IS THE DRINK: the card opens at once (no sip, still in the hand, no Finish press), and he asks at the table ({exit.Flow.Now}; {coffee.Now}; \"{coffee.LastLine}\")");
            Vector3 before = cup.transform.position;
            handPos += facing * new Vector3(0f, 0.2f, -0.15f) * m;
            yield return 0.3f;
            Check((cup.transform.position - before - facing * new Vector3(0f, 0.2f, -0.15f) * m).magnitude < 0.01f * m,
                $"it follows the hand ({F((cup.transform.position - before).magnitude / m, 3)} player m for the hand's {F(0.25f, 3)})");

            // ---- drunk from at the mouth ----
            Vector3 mouth = headAt + Vector3.down * cup.mouthBelowEyes * m;
            int sounds0 = sounds.SipsPlayed; float level0 = cup.Level;
            Check(cup.Sips == 0 && cup.MouthDistance > cup.drinkRadius * m, $"in the hand, below the face: not drunk from ({F(cup.MouthDistance / m)} player m from the mouth)");
            handPos += mouth - cup.Rim.position;
            yield return 0.3f;
            Check(cup.Sips == 1 && cup.Level < level0 && sounds.SipsPlayed == sounds0 + 1 && coffee.LastLine == CT_Coffee.LineDrink,
                $"BROUGHT TO THE MOUTH: one sip, the level {F(level0)} to {F(cup.Level)}, a sip's sound, his line for it given (no button)");
            handPos += facing * new Vector3(0f, -0.35f, 0.1f) * m;   // back down
            yield return 0.3f;

            // ---- a hand-over: the left hand takes it from the right ----
            foreach (var y in LeftOn()) yield return y;
            if (leftNearFar != null)
            {
                int puts = cup.PutDowns, setDowns = sounds.SetDownsPlayed;
                leftRot = handRot;
                for (int k = 0; k < 2; k++) { leftPos = cup.Grip.position - (leftCaster.effectiveCastOrigin.position - leftCtl.position); yield return 3; }
                Send(leftDev, ("gripPressed", 1f), ("grip", 1f));
                yield return 2;
                bool byLeft = grab.interactorsSelecting.Contains(leftNearFar);
                if (!byLeft) leftNearFar.interactionManager.SelectEnter((IXRSelectInteractor)leftNearFar, (IXRSelectInteractable)grab);
                Check(grab.interactorsSelecting.Contains(leftNearFar) && !grab.interactorsSelecting.Contains(nearFar) && cup.Held && !cup.Returning && cup.PutDowns == puts,
                    $"HAND-OVER (the left hand takes it from the right{(byLeft ? ", XRI's near grab" : ", SelectEnter")}): in the call itself the right let go and the left took it; it was not put down (put-downs {cup.PutDowns - puts})");
                yield return 5;
                Check(grab.interactorsSelecting.Contains(leftNearFar) && cup.Held && !cup.Returning && cup.PutDowns == puts && sounds.SetDownsPlayed == setDowns && cup.CollidersAreTriggers,
                    $"5 frames later: in the left hand, not on its way back, no set-down sound, still a trigger (put-downs +{cup.PutDowns - puts}, sounds +{sounds.SetDownsPlayed - setDowns})");
                Send(dev, ("gripPressed", 0f), ("grip", 0f));   // the right grip, still pressed on its device, up
                driveHand = true; handPos = rightCtl.position + Vector3.up * 30f * m;
            }
            else Check(false, "a hand-over: there is a Left Near-Far Interactor");

            // ---- Finish pressed with the cup in hand ----
            yield return new Until { c = () => talker == null || !talker.IsBusy, s = LineLimit };
            var flow = exit.Flow;
            bool cardBefore = flow.CardOpen;
            exit.FinishButton.onClick.Invoke();   // the plate is put away when the card opens at the table; a press changes nothing
            yield return 1f;
            Check(coffee.FinishPressed, $"Finish pressed (her plate's button): her visit is finished (talker busy then: {(talker != null && talker.IsBusy)})");
            bool cardAll = true;
            for (int k = 0; k < 120; k++) { cardAll &= flow.CardOpen; yield return 1; }
            var ui = quest.UI;
            // 2026-12-10: was "FINISH WITH THE CUP IN HAND: her card does not open in 2 s" (Waiting)
            Check(cardBefore && cardAll && flow.Now == VG_ExitFlow.Beat.Choosing,
                $"THE CUP IN HAND HOLDS NOTHING: the card stays open for 2 s ({flow.Now}, card {(flow.card != null ? (flow.card.Shown ? "shown" : "hidden") : "not made")})");
            // 2026-12-10: was "and it is not silent: the hint plate says \"Put the cup down first\"" (FinishWait CupInHand)
            Check(coffee.FinishWait == CT_FinishWait.None && quest.Hint != CT_FrameHint.FinishWaits && (ui == null || ui.HintTitle != CT_FrameQuest.TitleCupFirst),
                $"and nothing asks to put the cup down: FinishWait {coffee.FinishWait}, the hint plate \"{(ui != null ? ui.HintTitle : null)}\" / \"{(ui != null ? ui.HintLine : null)}\"");

            // ---- let go: settled in LateUpdate, back to the table; then her card ----
            {
                int puts = cup.PutDowns, setDowns = sounds.SetDownsPlayed;
                exits = 0;
                UnityEngine.Events.UnityAction<SelectExitEventArgs> seen = _ => { exits++; exitHeldThen = cup.Held; exitReturningThen = cup.Returning; };
                grab.selectExited.AddListener(seen);
                var holder = grab.interactorsSelecting.FirstOrDefault();
                Send(leftDev, ("gripPressed", 0f), ("grip", 0f));
                yield return 2;
                if (grab.isSelected) { releasesBySelect++; grab.interactionManager.SelectExit(holder, (IXRSelectInteractable)grab); }
                else releasesByPress++;
                grab.selectExited.RemoveListener(seen);
                Check(exits == 1 && exitHeldThen && !exitReturningThen,
                    $"LET GO (SelectExit): in that call it still reads as held, not yet on its way back (held {exitHeldThen}, returning {exitReturningThen}): LateUpdate settles it, so a hand-over is never a let-go");
                yield return 2;
                Check(!cup.Held && (cup.Returning || cup.AtHome) && cup.PutDowns == puts + 1, $"settled: put down once, on its way back ({cup.PutDowns - puts})");
                yield return new Until { c = () => cup.AtHome, s = 5f };
                Check(cup.AtHome && (cup.transform.position - cup.Home.position).magnitude < 1e-3f * m && !cup.CollidersAreTriggers && sounds.SetDownsPlayed == setDowns + 1,
                    "BACK ON THE TABLE, solid again (XRI's near grab can find it), with a set-down sound");
                driveLeft = false;
            }
            // 2026-12-10: was "while Vincent walks back the card stays closed", then "HE IS BACK AND THE CUP IS DOWN: her card opens" (Home)
            yield return 2f;
            Check(coffee.Now == CT_CoffeeStep.AtTable && flow.CardOpen && coffee.FinishWait == CT_FinishWait.None,
                $"HE STAYS AT THE TABLE, NO WALK BACK: the card open there with the cup down ({coffee.Now}, {flow.Now}; {quest.Hint})");

            // ---- the card open, the cup taken again: hidden while in a hand ----
            if (flow.CardOpen)
            {
                driveHand = true;
                foreach (var y in Take()) yield return y;
                yield return 3;
                // 2026-12-10: was "the card hides while it is in a hand"
                Check(cup.Held && flow.card != null && flow.card.Shown && flow.CardOpen,
                    $"THE CARD OPEN, THE CUP TAKEN AGAIN: the card stays shown with it in a hand (held {cup.Held}, card shown {(flow.card != null && flow.card.Shown)})");
                foreach (var y in Release()) yield return y;
                yield return new Until { c = () => flow.CardOpen, s = 3f };
                Check(!cup.Held && flow.CardOpen, $"let go, the card is still open ({flow.Now})");   // 2026-12-10: was "the card is back"
            }

            Info($"taken {takesByPress} time(s) by XRI on the grip press itself and {takesBySelect} by SelectEnter; let go {releasesByPress} by the grip release itself and {releasesBySelect} by SelectExit");
            Info($"his lines meanwhile: voice made {boot.Voice.LinesStarted}, the last \"{boot.Voice.LastLine}\"; VincentVoice enabled {VincentVoice.Enabled}");
            var ours = errors.Where(e => e.Contains("CT_") || e.Contains("CafeTerrace")).Distinct().ToList();
            Check(ours.Count == 0, $"no error or exception from the Café's own code while playing ({ours.Count}){(ours.Count > 0 ? ": " + string.Join(" || ", ours.Take(5)) : "")}");
            foreach (var e in errors.Except(ours).Distinct().Take(10)) Info("logged while playing (not the Café's code): " + e.Substring(0, Math.Min(240, e.Length)));
        }

        /// <summary>The right hand onto the cup's grip, a grip press, and XRI's SelectEnter if the press did not select it.</summary>
        static IEnumerable<object> Take()
        {
            for (int k = 0; k < 2; k++) { handPos = cup.Grip.position - (caster.effectiveCastOrigin.position - rightCtl.position); yield return 3; }
            Send(dev, ("gripPressed", 1f), ("grip", 1f));
            yield return 2;
            if (grab.isSelected && grab.interactorsSelecting.Contains(nearFar)) takesByPress++;
            else { takesBySelect++; nearFar.interactionManager.SelectEnter((IXRSelectInteractor)nearFar, (IXRSelectInteractable)grab); }
            yield return 3;
        }

        /// <summary>The right grip released, and XRI's SelectExit if the release did not let go.</summary>
        static IEnumerable<object> Release()
        {
            Send(dev, ("gripPressed", 0f), ("grip", 0f));
            yield return 2;
            if (!grab.isSelected) releasesByPress++;
            else { releasesBySelect++; nearFar.interactionManager.SelectExit((IXRSelectInteractor)nearFar, (IXRSelectInteractable)grab); }
            yield return 2;
        }

        static IEnumerable<object> LeftOn()
        {
            leftCtl = head.GetComponentInParent<XROrigin>(true).GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Left Controller");
            if (leftCtl == null) { Info("no Left Controller under the XR Origin"); yield break; }
            leftDev = InputSystem.AddDevice<OculusTouchControllerProfile.OculusTouchController>("CT_CoffeePlayCheck-left");
            InputSystem.SetDeviceUsage(leftDev, UnityEngine.InputSystem.CommonUsages.LeftHand);
            Send(leftDev, ("isTracked", 1f), ("trackingState", 3f));
            yield return (Func<bool>)(() => leftCtl.gameObject.activeInHierarchy);
            if (!leftCtl.gameObject.activeInHierarchy)
            {
                Info("the Left Controller was not switched on by XRI's modality manager within 5 s: switched on by the check");
                for (var t = leftCtl; t != null; t = t.parent) t.gameObject.SetActive(true);
            }
            foreach (var b in leftCtl.GetComponentsInChildren<Behaviour>(true))
                if (b.GetType().Name.Contains("TrackedPoseDriver")) b.enabled = false;
            leftNearFar = leftCtl.GetComponentInChildren<NearFarInteractor>(true);
            leftCaster = leftNearFar != null ? leftNearFar.GetComponent<SphereInteractionCaster>() : null;
            if (leftNearFar == null || leftCaster == null || !leftNearFar.isActiveAndEnabled) { Info($"Left Near-Far Interactor: {(leftNearFar == null ? "none" : "on " + leftNearFar.isActiveAndEnabled)}"); leftNearFar = null; yield break; }
            leftPos = leftCtl.position; leftRot = leftCtl.rotation; driveLeft = true;
            yield return 2;
        }

        static bool Setup(XROrigin origin)
        {
            foreach (var b in Obj.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(b => b != null && b.GetType().Name == "DesktopTestRig").ToArray())
                Obj.DestroyImmediate(b.gameObject);
            origin.gameObject.SetActive(true);
            cup = coffee.Cup; quest = boot.Quest; sounds = boot.Sounds; grab = cup.GetComponent<XRGrabInteractable>();
            talker = cafe.Vincent;
            m = cafe.layout.rigScale;
            head = origin.Camera.transform;
            foreach (var c in head.GetComponents<Behaviour>()) if (c.GetType().Name.Contains("TrackedPoseDriver")) c.enabled = false;
            headAt = head.position; headRot = head.rotation;
            foreach (var b in origin.GetComponentsInChildren<MonoBehaviour>(true))
            {
                var n = b.GetType().Name;
                if (b.enabled && (n.EndsWith("Provider") || n.Contains("Gravity") || n.Contains("ComfortLocomotion"))) b.enabled = false;
            }
            rightCtl = origin.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Right Controller");
            Check(rightCtl != null && grab != null && quest != null && sounds != null, "the XR Origin has a Right Controller; the cup an XRGrabInteractable");
            if (rightCtl == null || grab == null || quest == null || sounds == null) return false;
            var s = InputSystem.settings; bg = s.backgroundBehavior; ed = s.editorInputBehaviorInPlayMode; settingsSaved = true;
            s.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            s.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            dev = InputSystem.AddDevice<OculusTouchControllerProfile.OculusTouchController>("CT_CoffeePlayCheck-right");
            InputSystem.SetDeviceUsage(dev, UnityEngine.InputSystem.CommonUsages.RightHand);
            return true;
        }

        static bool Btn(InputDevice d, string name) => ((ButtonControl)d[name]).isPressed;

        static void Send(InputDevice d, params (string control, float value)[] changes)
        {
            using (StateEvent.From(d, out var ev))
            {
                foreach (var (name, value) in changes)
                {
                    var c = d[name];
                    if (c is AxisControl a) a.WriteValueIntoEvent(value, ev);
                    else if (c is IntegerControl i) i.WriteValueIntoEvent((int)value, ev);
                    else throw new InvalidOperationException($"{name}: {c.GetType().Name}");
                }
                InputSystem.QueueEvent(ev);
            }
            if (forceInput) ForceUpdate();
        }

        static void ForceUpdate() =>
            typeof(InputSystem).GetMethod("Update", BindingFlags.Static | BindingFlags.NonPublic, null, new[] { typeof(InputUpdateType) }, null)
                .Invoke(null, new object[] { InputUpdateType.Dynamic });

        static void Finish(int code)
        {
            finished = true;
            Time.captureFramerate = 0;
            foreach (var d in new InputDevice[] { dev, leftDev })
                try { if (d != null && d.added) InputSystem.RemoveDevice(d); } catch (Exception e) { Info("remove device: " + e.Message); }
            if (settingsSaved) { var s = InputSystem.settings; s.backgroundBehavior = bg; s.editorInputBehaviorInPlayMode = ed; }
            if (code == 0 && failed > 0) code = 1;
            Line($"RESULT: {passed} passed, {failed} failed");
            Debug.Log($"[CT Checks] the coffee in Play mode: {(failed == 0 ? "PASS" : "FAIL")} ({passed} passed, {failed} failed); log {SessionState.GetString(LogKey, "")}");
            SessionState.SetBool(On, false);
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= Logged;
            EditorApplication.Exit(code);
        }
    }
}
