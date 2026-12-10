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
    /// The perspective frame in Play mode, through XRI's own Right Near-Far Interactor: what CT_FrameCheck (edit mode,
    /// Take/LetGo by code) cannot see. The Café scene as it is, entered in Play; the frame taken and let go with the calls
    /// XRI makes on a grip press and release (XRInteractionManager.SelectEnter / SelectExit), so CT_FrameCarry's
    /// selectEntered / selectExited path and XRI's own detach run as on a headset. Asked:
    ///   - letting go plants it where it is, at the held heading, and it is still there 1.2 s later (XRI's detach does
    ///     not move it), scored right within 10 degrees of his heading on his spot and wrong at 30 (the let-go fix,
    ///     2026-12-09: until then a let-go always sent it back to its rest);
    ///   - a hand-over (the left hand takes it from the right) is neither a plant nor a refusal: XRI lets the first hand go
    ///     and selects with the second in one call (XRInteractionManager.ResolveExistingSelect), so CT_FrameCarry settles
    ///     a let-go only in LateUpdate; then the left hand lets go and it plants;
    ///   - A on an added right controller (the OpenXR Oculus Touch layout) still plants it, the same way;
    ///   - a let-go with no ground within reach below it is refused: back to its rest, and the plate says "Not quite here".
    /// Batch only (it quits the editor):
    ///   Unity -batchmode -projectPath . -executeMethod InnerFrame.CafeTerrace.CT_FramePlayCheck.RunBatch [-ctLogDir &lt;dir&gt;]
    /// Log: CT_frameplaycheck.log in Logs/CT_checks/ (or -ctLogDir), with a "RESULT: n passed, m failed" line; exit 0 only
    /// if all passed. A watchdog (wall clock) ends a stuck run as a FAIL with exit 2, so a hang never reads as progress.
    /// Batch mechanics, as the 2026-12-09 orientation probe found them: the editor's DesktopTestRig switches the XR
    /// Origin off without a headset, so it is removed and the origin switched on; the batch player loop does not process
    /// queued input events, so InputSystem.Update is forced; the head and the right hand are posed by the check (their
    /// TrackedPoseDrivers and the locomotion off). Nothing is saved: Play-mode changes end with Play mode.
    /// </summary>
    [InitializeOnLoad]
    public static class CT_FramePlayCheck
    {
        const string On = "CT_FramePlayCheck.on", LogKey = "CT_FramePlayCheck.log", DeadlineKey = "CT_FramePlayCheck.deadline";
        const double WallSeconds = 300;   // from RunBatch: the probe's whole run took about 40 s
        static readonly float[] Offsets = { -30f, -10f, 0f, 10f, 30f };
        static readonly List<string> lines = new List<string>(), errors = new List<string>();
        static int passed, failed;

        static IEnumerator<object> routine; static float waitTime; static int waitFrame; static Func<bool> waitCond; static float condDeadline;
        static CT_FrameBootstrap boot; static CT_Bootstrap cafe; static CT_FrameCarry carry; static CT_PerspectiveFrame w; static CT_FrameQuest quest;
        static XRGrabInteractable grab; static NearFarInteractor nearFar; static SphereInteractionCaster caster;
        static Transform head, rightCtl, leftCtl; static UnityEngine.InputSystem.XR.XRController dev, leftDev;
        static NearFarInteractor leftNearFar; static SphereInteractionCaster leftCaster; static Vector3 leftPos; static Quaternion leftRot; static bool driveLeft;
        static float m, hisYaw; static Vector3 spot, headAt, handPos; static Quaternion headRot, handRot; static bool driveHand, forceInput, finished;
        static int takesByPress, takesBySelect, releasesByPress, releasesBySelect, releasesFree;
        static bool hisAwayBefore, hisGivenBack, heldUntilSettled, hintBlank;
        static InputSettings.BackgroundBehavior bg; static InputSettings.EditorInputBehaviorInPlayMode ed; static bool settingsSaved;

        static CT_FramePlayCheck()
        {
            if (SessionState.GetBool(On, false)) Hook();
        }

        /// <summary>Called after the domain reload that entering Play mode makes, and from RunBatch in case there is none.</summary>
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
            string path = Path.Combine(dir, "CT_frameplaycheck.log");
            File.WriteAllText(path, "");
            SessionState.SetString(LogKey, path);
            SessionState.SetFloat(DeadlineKey, (float)(EditorApplication.timeSinceStartup + WallSeconds));
            SessionState.SetBool(On, true);
            Hook();
            EditorSceneManager.OpenScene(CT_Setup.ScenePath, OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        // ---- the log ----
        static void Line(string s) { lines.Add(s); File.AppendAllText(SessionState.GetString(LogKey, "CT_frameplaycheck.log"), s + "\n"); }
        static void Info(string s) => Line("INFO " + s);
        static void Check(bool ok, string what) { if (ok) passed++; else failed++; Line((ok ? "PASS " : "FAIL ") + what); }
        static string F(float f, int d = 2) => f.ToString("F" + d, CultureInfo.InvariantCulture);
        static float YawOf(Transform t) => CT_FrameCarry.Yaw(t.forward, t.eulerAngles.y);
        static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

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
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        static IEnumerable<object> Run()
        {
            cafe = Obj.FindAnyObjectByType<CT_Bootstrap>();
            boot = Obj.FindAnyObjectByType<CT_FrameBootstrap>();
            var origin = Obj.FindObjectsByType<XROrigin>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
            Check(cafe != null && boot != null && boot.Frame != null && boot.Window != null && boot.Quest != null && origin != null,
                "THE FRAME ADDED ITSELF when the scene loaded in Play mode (its bootstrap, the frame, its window and its steps), with an XR Origin");
            if (cafe == null || boot == null || boot.Frame == null || origin == null) yield break;
            if (!Setup(origin)) yield break;
            yield return 5;

            // the right controller: tracked, so XRI's modality manager switches the Right Controller on
            Send(("isTracked", 1f), ("trackingState", 3f));
            yield return (Func<bool>)(() => Btn("isTracked"));
            if (!Btn("isTracked")) { forceInput = true; ForceUpdate(); Info("the batch player loop did not process the controller's event within 5 s: InputSystem.Update forced from here on"); }
            yield return (Func<bool>)(() => rightCtl.gameObject.activeInHierarchy);
            if (!rightCtl.gameObject.activeInHierarchy)
            {
                Info("the Right Controller was not switched on by XRI's modality manager within 5 s: switched on by the check");
                for (var t = rightCtl; t != null; t = t.parent) t.gameObject.SetActive(true);
            }
            foreach (var b in rightCtl.GetComponentsInChildren<Behaviour>(true))
                if (b.GetType().Name.Contains("TrackedPoseDriver")) b.enabled = false;   // the check poses the hand
            nearFar = rightCtl.GetComponentInChildren<NearFarInteractor>(true);
            caster = nearFar != null ? nearFar.GetComponent<SphereInteractionCaster>() : null;
            Check(nearFar != null && nearFar.isActiveAndEnabled && caster != null, "XRI's Right Near-Far Interactor is there and on, with its near caster");
            if (nearFar == null || caster == null) yield break;
            driveHand = true; handRot = rightCtl.rotation; handPos = rightCtl.position;
            Info($"his spot {spot}, his heading {F(hisYaw, 1)}; the frame's rest {carry.Rest.position}, heading {F(carry.Rest.rotation.eulerAngles.y, 1)}; rigScale {m}, worldScale {cafe.layout.worldScale}");

            // ---- the grip let go: it plants where it is, at the held heading ----
            int right = 0;
            foreach (float off in Offsets)
            {
                string at = $"held {off:+0;-0;0} degrees from his heading on his spot: ";
                float target = hisYaw + off;
                headAt = spot + Vector3.up * 1.6f * m; headRot = Quaternion.Euler(0f, target, 0f);
                bool wasPlanted = carry.Planted;
                foreach (var y in Take()) yield return y;
                Check(grab.isSelected && carry.Held && grab.interactorsSelecting.Contains(nearFar) && !carry.Planted,
                    at + $"TAKEN through XRI (SelectEnter by the Right Near-Far Interactor){(wasPlanted ? ", pulled out of the ground" : "")}");
                if (!grab.isSelected) continue;
                foreach (var y in HoldAt(target)) yield return y;
                float held = YawOf(carry.transform); Vector3 heldAt = carry.transform.position;
                Check(Mathf.Abs(Mathf.DeltaAngle(held, target)) < 0.5f, at + $"the hand holds the frame at that heading ({F(Mathf.DeltaAngle(hisYaw, held), 2)} from his)");
                // 2026-12-10: where it stands is read AT THE PLANT (CT_FrameCarry.PlantedAt), no longer some frames after the
                // let-go: a plant scored right then settles to the found pose (CT_PerspectiveFrame), so it moves afterwards
                Pose? plantedPose = null; Action<Pose> atPlant = pose => plantedPose = pose;
                carry.PlantedAt += atPlant;
                foreach (var y in Release()) yield return y;
                carry.PlantedAt -= atPlant;
                float now = plantedPose.HasValue ? CT_FrameCarry.Yaw(plantedPose.Value.rotation * Vector3.forward, 0f) : YawOf(carry.transform);
                Vector3 nowAt = plantedPose.HasValue ? plantedPose.Value.position : carry.transform.position;
                Check(plantedPose.HasValue && !grab.isSelected && carry.Planted && !carry.Returning && !carry.AtRest && Flat(nowAt - heldAt) < 1e-3f * carry.MetresToWorld,
                    at + $"THE GRIP LET GO (SelectExit): it stands where it was let go, not on its way back (planted {carry.Planted}, returning {carry.Returning}, at rest {carry.AtRest}; {F(Flat(nowAt - heldAt) / m, 4)} player m across from where it was let go)");
                Check(heldUntilSettled && !hintBlank,
                    at + $"between the let-go and LateUpdate, which settles it, it still reads as held, and the plate never goes blank (held then {heldUntilSettled}, a blank hint {hintBlank}; else a frame of no hint, and a hand-over could not be told from a let-go)");
                Check(Mathf.Abs(Mathf.DeltaAngle(held, now)) < 1f,
                    at + $"at the plant it stands at the held heading within 1 degree (held {F(held)}, stands {F(now)}, diff {F(Mathf.Abs(Mathf.DeltaAngle(held, now)))})");
                yield return 1.2f;
                float later = YawOf(carry.transform);
                // 2026-12-10: it was "1.2 s later it is still there, as it was planted" for every plant. Still so for a plant
                // scored wrong; a plant scored right has settled to the found pose by then (settleSeconds 0.7)
                if (w.PlantedCorrect)
                {
                    bool hasPose = w.FoundPose(out var foundPose);
                    float offAt = (carry.transform.position - foundPose.position).magnitude, offYaw = Quaternion.Angle(carry.transform.rotation, foundPose.rotation);
                    Check(hasPose && carry.Planted && !carry.Settling && offAt < 2e-3f * carry.MetresToWorld && offYaw < 0.5f,
                        at + $"1.2 s later (XRI's detach has run) it is still planted and has settled to the found pose: {F(offAt / m, 5)} player m and {F(offYaw, 3)} degrees from it (it stood {F(Mathf.DeltaAngle(now, later), 2)} degrees off at the plant)");
                }
                else
                    Check(carry.Planted && Mathf.Abs(Mathf.DeltaAngle(now, later)) < 0.01f && (carry.transform.position - nowAt).magnitude < 1e-4f * carry.MetresToWorld,
                        at + $"1.2 s later (XRI's detach has run) it is still there, as it was planted: moved {F((carry.transform.position - nowAt).magnitude / m, 5)} player m, turned {F(Mathf.DeltaAngle(now, later), 3)} degrees since");
                bool want = Mathf.Abs(off) <= 10f;   // the visitor's FACE within the planted view's window (the frame's heading is no longer scored)
                if (want && hisAwayBefore)
                    Check(!hisGivenBack, at + "Vincent's hint, put away while it was in a hand, stayed away through the let-go: never given back in between (it would snap in front of the head, over the opening)");
                else if (want) Info(at + "Vincent's hint was not out when it was let go (not put away): its staying away is not asked here");
                if (w.PlantedCorrect) right++;
                // 2026-12-10: it was PlantedCorrect == want (30 degrees off was scored wrong). Position only: right at every
                // heading; the planted view still asks the face turned his way
                // 2026-12-10: it was ViewingPlanted == want. The picture now shows for every right plant; the face decides only
                // LookingThroughPlanted (Vincent's hint)
                Check(w.PlantedCorrect && w.ViewingPlanted && w.LookingThroughPlanted == want,
                    at + $"scored right (position only){(want ? ", and looked through from where he stood" : "; the face turned 30 degrees away: the picture shows, but not as looked through (his hint may come back)")} (PlantedCorrect {w.PlantedCorrect}, ViewingPlanted {w.ViewingPlanted}; hint {quest.Hint})");
            }
            Check(right == Offsets.Length, $"of {Offsets.Length} let-go plants on his spot, all are scored right, position only (2026-12-10; it was the 3 within 10 degrees of his heading): {right}");

            // ---- a hand-over: the left hand takes it from the right, on his spot facing his way (where a plant would be
            // scored right and chime). Neither a plant nor a refusal, in the call itself or after it ----
            headAt = spot + Vector3.up * 1.6f * m; headRot = Quaternion.Euler(0f, hisYaw, 0f);
            foreach (var y in Take()) yield return y;
            foreach (var y in HoldAt(hisYaw)) yield return y;
            foreach (var y in LeftOn()) yield return y;
            if (grab.isSelected && leftNearFar != null)
            {
                var gripT = carry.transform.Find("Grip");
                leftRot = handRot;
                for (int k = 0; k < 2; k++) { leftPos = gripT.position - (leftCaster.effectiveCastOrigin.position - leftCtl.position); yield return 3; }
                // counted from before the left grip press: XRI's own near grab may make the hand-over on it
                int plants = 0, pulls = 0, refusals = 0, chimes0 = w.ChimeCount, refused0 = carry.PlantsRefused;
                Action<Pose> onPlant = _ => plants++; Action onPull = () => pulls++, onRefuse = () => refusals++;
                carry.PlantedAt += onPlant; carry.PulledUp += onPull; carry.PlantRefused += onRefuse;
                Send(leftDev, ("gripPressed", 1f), ("grip", 1f));
                yield return 2;
                bool byLeft = grab.interactorsSelecting.Contains(leftNearFar);   // XRI's own near grab on the left grip press
                if (!byLeft) leftNearFar.interactionManager.SelectEnter((IXRSelectInteractor)leftNearFar, (IXRSelectInteractable)grab);
                Check(grab.interactorsSelecting.Contains(leftNearFar) && !grab.interactorsSelecting.Contains(nearFar) && carry.Held && !carry.Planted && plants == 0 && pulls == 0 && refusals == 0,
                    $"HAND-OVER (the left hand takes it from the right{(byLeft ? ", XRI's near grab" : ", SelectEnter")}): in the call itself the right hand let go and the left took it, and it was neither planted nor refused (plants {plants}, pull-outs {pulls}, refusals {refusals})");
                yield return 3;
                Check(grab.interactorsSelecting.Contains(leftNearFar) && carry.Held && !carry.Planted && !carry.Returning && plants == 0 && pulls == 0 && refusals == 0 && carry.PlantsRefused == refused0 && w.ChimeCount == chimes0,
                    $"3 frames after the hand-over: in the left hand, not planted, not on its way back, no chime (plants {plants}, refusals {refusals}, chimes +{w.ChimeCount - chimes0})");
                float held = YawOf(carry.transform);
                Send(leftDev, ("gripPressed", 0f), ("grip", 0f));
                yield return 2;
                if (grab.isSelected) leftNearFar.interactionManager.SelectExit((IXRSelectInteractor)leftNearFar, (IXRSelectInteractable)grab);
                yield return 1;
                Check(!grab.isSelected && carry.Planted && plants == 1 && Mathf.Abs(Mathf.DeltaAngle(held, YawOf(carry.transform))) < 1f && w.PlantedCorrect,
                    $"then the left hand lets go: it plants there, at the held heading, scored right (plants {plants}, PlantedCorrect {w.PlantedCorrect})");
                carry.PlantedAt -= onPlant; carry.PulledUp -= onPull; carry.PlantRefused -= onRefuse;
                leftPos = spot + Vector3.up * 30f * m;   // the left hand out of the way
                yield return 2;
            }
            else Check(false, $"a hand-over: the right hand holds it ({grab.isSelected}) and there is a Left Near-Far Interactor ({leftNearFar != null})");

            // ---- A, kept: the right controller's primary button plants it the same way ----
            headAt = spot + Vector3.up * 1.6f * m; headRot = Quaternion.Euler(0f, hisYaw, 0f);
            foreach (var y in Take()) yield return y;
            Check(grab.isSelected && carry.Held && !carry.Planted, "A: taken again, pulled out");
            if (grab.isSelected)
            {
                foreach (var y in HoldAt(hisYaw)) yield return y;
                float held = YawOf(carry.transform);
                bool bound = carry.PlantAction != null && carry.PlantAction.enabled && carry.PlantAction.controls.Contains(dev["primaryButton"]);
                Check(bound, $"A: the plant action ({CT_FrameCarry.PlantBinding}) is on and finds the added controller's A");
                Send(("primaryButton", 1f));
                yield return (Func<bool>)(() => carry.Planted);
                float now = YawOf(carry.transform);
                Check(carry.Planted && !grab.isSelected && Mathf.Abs(Mathf.DeltaAngle(held, now)) < 1f && w.PlantedCorrect,
                    $"A PRESSED, the grip still held: planted at the held heading within 1 degree (diff {F(Mathf.Abs(Mathf.DeltaAngle(held, now)))}), XRI let go of it, scored right (PlantedCorrect {w.PlantedCorrect})");
                Send(("primaryButton", 0f));
                foreach (var y in Release()) yield return y;
                Check(carry.Planted && Mathf.Abs(Mathf.DeltaAngle(now, YawOf(carry.transform))) < 0.01f, "and the grip let go after A changes nothing: still planted, same heading");
            }

            // ---- a let-go with no ground within reach below it: refused, back to its rest, and said ----
            headAt = spot + Vector3.up * 1.6f * m; headRot = Quaternion.Euler(0f, hisYaw, 0f);
            foreach (var y in Take()) yield return y;
            if (grab.isSelected)
            {
                Vector3 high = spot + Vector3.up * 12f * m;
                handPos += high - carry.transform.position;
                yield return 0.3f;
                Check(carry.transform.position.y > spot.y + 11f * m, $"held 12 player m above his spot, nothing within reach below it ({F((carry.transform.position.y - spot.y) / m, 1)} player m up)");
                int refused0 = carry.PlantsRefused;
                foreach (var y in Release()) yield return y;
                Check(!grab.isSelected && !carry.Planted && carry.Returning && carry.PlantsRefused == refused0 + 1,
                    $"LET GO THERE: refused (PlantsRefused {refused0} to {carry.PlantsRefused}), on its way back to its rest");
                yield return 0.5f;
                Check(quest.Hint == CT_FrameHint.Refused && quest.ShowingRefusal && CT_FrameQuest.TextFor(quest.Hint) == (CT_FrameQuest.TitleNotHere, CT_FrameQuest.LineTryAgain),
                    $"and the plate says so: hint {quest.Hint} (\"{CT_FrameQuest.TitleNotHere}\" / \"{CT_FrameQuest.LineTryAgain}\")");
                yield return (Func<bool>)(() => carry.AtRest);
                Check(carry.AtRest && (carry.transform.position - carry.Rest.position).magnitude < 1e-3f * carry.MetresToWorld, "back at its rest");
                yield return quest.refusedHintSeconds;
                Check(quest.Hint == CT_FrameHint.None, $"{quest.refusedHintSeconds} s after the refusal the plate is clear (hint {quest.Hint})");
            }
            else Check(false, "taken for the refusal");

            Info($"taken {takesByPress} time(s) by XRI on the grip press itself and {takesBySelect} by XRInteractionManager.SelectEnter; let go {releasesByPress} by the grip release itself and {releasesBySelect} by SelectExit, and {releasesFree} grip release(s) after A had already let go (the batch player loop does not deliver the grip to XRI's StateChange reliably)");
            var ours = errors.Where(e => e.Contains("CT_") || e.Contains("CafeTerrace")).Distinct().ToList();
            Check(ours.Count == 0, $"no error or exception from the Café's own code while playing ({ours.Count}){(ours.Count > 0 ? ": " + string.Join(" || ", ours.Take(5)) : "")}");
            foreach (var e in errors.Except(ours).Distinct().Take(10)) Info("logged while playing (not the Café's code): " + e.Substring(0, Math.Min(240, e.Length)));
        }

        /// <summary>The hand onto the frame's grip, a grip press, and XRI's SelectEnter: what XRI does on a grip press there.
        /// The batch player loop does not deliver the press to XRI's StateChange reliably, so the select is the call itself.</summary>
        static IEnumerable<object> Take()
        {
            var gripT = carry.transform.Find("Grip");
            for (int k = 0; k < 2; k++) { handPos = gripT.position - (caster.effectiveCastOrigin.position - rightCtl.position); yield return 3; }
            Send(("gripPressed", 1f), ("grip", 1f));
            yield return 2;
            if (grab.isSelected) takesByPress++;
            else { takesBySelect++; nearFar.interactionManager.SelectEnter((IXRSelectInteractor)nearFar, (IXRSelectInteractable)grab); }
            yield return 3;
        }

        /// <summary>The grip released, and XRI's SelectExit: what XRI does on a grip release (see Take).</summary>
        static IEnumerable<object> Release()
        {
            bool selected = grab.isSelected;   // not after A, which has already let go of it
            hisAwayBefore = quest.VincentHintPutAway; hisGivenBack = false;
            Send(("gripPressed", 0f), ("grip", 0f));
            yield return 2;
            if (!selected) releasesFree++;
            else if (!grab.isSelected) releasesByPress++;
            else { releasesBySelect++; nearFar.interactionManager.SelectExit((IXRSelectInteractor)nearFar, (IXRSelectInteractable)grab); }
            // let go, not yet settled (CT_FrameCarry does that in LateUpdate): it still reads as held
            heldUntilSettled = carry.Held && !carry.Planted && !carry.Returning; hintBlank = false;
            // frame by frame: did the plate go blank, or was Vincent's hint given back (it snaps in front of the head)?
            for (int k = 0; k < 3; k++)
            {
                yield return 1;
                hintBlank |= quest.Hint == CT_FrameHint.None;
                hisGivenBack |= hisAwayBefore && !quest.VincentHintPutAway;
            }
        }

        /// <summary>A left controller (OpenXR Oculus Touch layout, LeftHand), tracked so XRI switches the Left Controller on,
        /// its pose set by the check.</summary>
        static IEnumerable<object> LeftOn()
        {
            leftCtl = head.GetComponentInParent<XROrigin>(true).GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Left Controller");
            if (leftCtl == null) { Info("no Left Controller under the XR Origin"); yield break; }
            leftDev = InputSystem.AddDevice<OculusTouchControllerProfile.OculusTouchController>("CT_FramePlayCheck-left");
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

        /// <summary>Turns the hand until the frame's own yaw is `target`, its origin 0.45 player m ahead of the eye and 0.10 below.</summary>
        static IEnumerable<object> HoldAt(float target)
        {
            Quaternion R(float yaw) => Quaternion.Euler(10f, yaw, 4f);
            Vector3 want = headAt + Quaternion.Euler(0f, target, 0f) * new Vector3(0f, -0.10f, 0.45f) * m;
            float cmd = target; handRot = R(cmd);
            yield return 0.4f;
            for (int it = 0; it < 3; it++)
            {
                cmd += Mathf.DeltaAngle(YawOf(carry.transform), target); handRot = R(cmd);
                yield return 0.2f;
                handPos += want - carry.transform.position;
                yield return 0.2f;
            }
        }

        static bool Setup(XROrigin origin)
        {
            // the editor's desktop stand-in switches the XR Origin off without a headset (Play mode only, not saved)
            foreach (var b in Obj.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(b => b != null && b.GetType().Name == "DesktopTestRig").ToArray())
                Obj.DestroyImmediate(b.gameObject);
            origin.gameObject.SetActive(true);
            carry = boot.Frame; w = boot.Window; quest = boot.Quest; grab = carry.GetComponent<XRGrabInteractable>();
            m = cafe.layout.rigScale; spot = cafe.PainterPose.position; hisYaw = cafe.PainterPose.rotation.eulerAngles.y;
            head = origin.Camera.transform;
            foreach (var c in head.GetComponents<Behaviour>()) if (c.GetType().Name.Contains("TrackedPoseDriver")) c.enabled = false;
            w.Head = head;
            headAt = head.position; headRot = head.rotation;
            foreach (var b in origin.GetComponentsInChildren<MonoBehaviour>(true))
            {
                var n = b.GetType().Name;
                if (b.enabled && (n.EndsWith("Provider") || n.Contains("Gravity") || n.Contains("ComfortLocomotion"))) b.enabled = false;   // the rig stays put
            }
            rightCtl = origin.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Right Controller");
            Check(rightCtl != null && grab != null, "the XR Origin has a Right Controller, and the frame an XRGrabInteractable");
            if (rightCtl == null || grab == null) return false;
            var s = InputSystem.settings; bg = s.backgroundBehavior; ed = s.editorInputBehaviorInPlayMode; settingsSaved = true;
            s.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            s.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            dev = InputSystem.AddDevice<OculusTouchControllerProfile.OculusTouchController>("CT_FramePlayCheck-right");
            InputSystem.SetDeviceUsage(dev, UnityEngine.InputSystem.CommonUsages.RightHand);
            return true;
        }

        static bool Btn(string name) => ((ButtonControl)dev[name]).isPressed;

        /// <summary>One state event on the added controller, from its current state.</summary>
        static void Send(params (string control, float value)[] changes) => Send(dev, changes);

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
            Debug.Log($"[CT Checks] the perspective frame in Play mode: {(failed == 0 ? "PASS" : "FAIL")} ({passed} passed, {failed} failed); log {SessionState.GetString(LogKey, "")}");
            SessionState.SetBool(On, false);
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= Logged;
            EditorApplication.Exit(code);
        }
    }
}
