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
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using Obj = UnityEngine.Object;

namespace InnerFrame.CafeTerrace
{
    /// <summary>
    /// Taking Vincent's frame WHILE HE IS TALKING, the way a headset takes it (2026-12-10, demo blocker, link L4 of the
    /// chain Gallery -> Café -> quest -> The Starry Night): XRI's simulated HMD and controllers drive the scene's own XR
    /// Origin with the TrackedPoseDrivers left ON, and the idle hand's ray rests on a shown panel, as an idle hand does.
    /// His subtitle (VG_DialogueUI over his head) is a whole-face grip panel: a hand whose ray crosses it within reach has
    /// its grip taken by the panel (VG_PanelInteraction.AllowsSceneSelection) instead of the frame. Asked, at the given
    /// scale: the frame taken by a near grab and by a far grab, with his subtitle down (the control: it must be taken)
    /// and up.
    ///   Unity -batchmode -projectPath . -executeMethod InnerFrame.CafeTerrace.CT_ChainPlayCheck.RunBatch [-ctLogDir d] [-ctScale r,w]
    /// Log: CT_chainplaycheck.log, ending "RESULT: n passed, m failed"; exit 0 only if all passed.
    /// </summary>
    [InitializeOnLoad]
    public static class CT_ChainPlayCheck
    {
        const string On = "CT_ChainPlayCheck.on", LogKey = "CT_ChainPlayCheck.log", DeadlineKey = "CT_ChainPlayCheck.deadline";
        const double WallSeconds = 600;
        static int passed, failed;
        static bool finished, made;

        static CT_ChainPlayCheck()
        {
            if (SessionState.GetBool(On, false)) { EditorApplication.update -= Tick; EditorApplication.update += Tick; }
        }

        /// <summary>After Follow: -ctStill, the visitor stands where they pressed and he walks off alone; -ctLag, the visitor
        /// keeps 8 player m behind him. Neither: 1.2 player m behind, as before.</summary>
        public static string After => Array.IndexOf(Environment.GetCommandLineArgs(), "-ctStill") >= 0 ? "still"
            : Array.IndexOf(Environment.GetCommandLineArgs(), "-ctLag") >= 0 ? "lag" : "follow";

        /// <summary>-ctCup: the way on by taking Vincent's cup at the table, and nothing else (no sip, not put down, no
        /// Finish press); the card's answer is then pressed with the other (left) ray, the right hand holding the cup.</summary>
        public static bool Cup => Array.IndexOf(Environment.GetCommandLineArgs(), "-ctCup") >= 0;

        public static void RunBatch()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-ctLogDir");
            string dir = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.GetFullPath("Logs/CT_checks");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "CT_chainplaycheck.log");
            File.WriteAllText(path, "");
            SessionState.SetString(LogKey, path);
            SessionState.SetFloat(DeadlineKey, (float)(EditorApplication.timeSinceStartup + WallSeconds));
            SessionState.SetBool(On, true);
            int k = Array.IndexOf(args, "-ctScale");
            if (k >= 0 && k + 1 < args.Length)
            {
                string scale = args[k + 1];
                EditorSceneManager.SceneOpenedCallback swap = null;
                swap = (s, m) => { EditorSceneManager.sceneOpened -= swap; Swap(scale); };
                EditorSceneManager.sceneOpened += swap;
            }
            EditorApplication.update -= Tick; EditorApplication.update += Tick;
            EditorSceneManager.OpenScene(CT_Setup.ScenePath, OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        /// <summary>An in-memory copy of the layout at another scale (never saved).</summary>
        static void Swap(string s)
        {
            var cafe = Obj.FindAnyObjectByType<CT_Bootstrap>();
            var p = s.Split(',');
            float r = float.Parse(p[0], CultureInfo.InvariantCulture), w = float.Parse(p[1], CultureInfo.InvariantCulture);
            if (cafe == null || (Mathf.Approximately(cafe.layout.rigScale, r) && Mathf.Approximately(cafe.layout.worldScale, w))) return;
            cafe.layout = Obj.Instantiate(cafe.layout);
            cafe.layout.rigScale = r; cafe.layout.worldScale = w;
        }

        internal static bool Running => SessionState.GetBool(On, false);
        internal static void Line(string s) => File.AppendAllText(SessionState.GetString(LogKey, "CT_chainplaycheck.log"), s + "\n");
        internal static void Info(string s) => Line("INFO " + s);
        internal static void Check(bool ok, string what) { if (ok) passed++; else failed++; Line((ok ? "PASS " : "FAIL ") + what); }

        static void Tick()
        {
            if (finished) return;
            if (EditorApplication.timeSinceStartup > SessionState.GetFloat(DeadlineKey, float.MaxValue))
            { Check(false, $"WATCHDOG: still running {WallSeconds} s (wall clock) after it started: stopped"); Finish(2); return; }
            if (!EditorApplication.isPlaying || made) return;
            made = true;
            var go = new GameObject("CT_ChainPlayCheck");
            Obj.DontDestroyOnLoad(go);   // L7 ends in another scene
            go.AddComponent<CT_ChainPlayRunner>();
        }

        internal static void Finish(int code)
        {
            if (finished) return;
            finished = true;
            var runner = Obj.FindAnyObjectByType<CT_ChainPlayRunner>();
            if (runner != null) runner.Restore();
            if (code == 0 && (failed > 0 || passed == 0)) code = 1;
            Line($"RESULT: {passed} passed, {failed} failed");
            Debug.Log($"[CT Checks] the chain in Play mode: {(code == 0 ? "PASS" : "FAIL")} ({passed} passed, {failed} failed)");
            SessionState.SetBool(On, false);
            EditorApplication.update -= Tick;
            EditorApplication.Exit(code);
        }
    }

    public class CT_ChainPlayRunner : MonoBehaviour
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static void Check(bool ok, string what) => CT_ChainPlayCheck.Check(ok, what);
        static void Info(string s) => CT_ChainPlayCheck.Info(s);
        static string F(float f, int d = 2) => f.ToString("F" + d, CultureInfo.InvariantCulture);
        static bool Require(bool ok, string what) { if (ok) Info("ok: " + what); else Check(false, "PRECONDITION " + what); return ok; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void FollowVincentMode()
        {
            if (CT_ChainPlayCheck.Running) InnerFrame.Gallery.GalleryExperience.Select(InnerFrame.Gallery.GalleryExperience.Mode.Guided);
        }

        CT_Bootstrap cafe; CT_FrameCarry carry; XRGrabInteractable grab; SpeechToProxy talker; VG_DialogueUI his;
        XROrigin origin; Transform floor; NearFarInteractor R, L;
        XRSimulatedHMD hmd; XRSimulatedController rDev, lDev;
        InputSettings.BackgroundBehavior bg; InputSettings.EditorInputBehaviorInPlayMode ed;
        bool settingsSaved, push, restored;
        Pose eye, rPose, lPose;
        float m = 1f;

        void Start() => StartCoroutine(Guard(Run()));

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
                catch (Exception e) { Check(false, "the check threw: " + e); CT_ChainPlayCheck.Finish(1); yield break; }
                if (current is IEnumerator nested) { stack.Push(nested); continue; }
                yield return current;
            }
            CT_ChainPlayCheck.Finish(0);
        }

        IEnumerator Run()
        {
            float until = Time.realtimeSinceStartup + 60f;
            while ((cafe == null || carry == null) && Time.realtimeSinceStartup < until)
            {
                cafe = FindAnyObjectByType<CT_Bootstrap>(); carry = FindAnyObjectByType<CT_FrameCarry>();
                yield return null;
            }
            if (!Require(cafe != null && carry != null, "the Café came up with Vincent's frame")) yield break;
            m = cafe.layout.rigScale;
            grab = carry.GetComponent<XRGrabInteractable>();
            talker = cafe.GetComponentInChildren<SpeechToProxy>();
            his = talker == null ? null : talker.dialogueUI != null ? talker.dialogueUI : talker.GetComponentInChildren<VG_DialogueUI>(true);
            if (his == null) his = FindObjectsByType<VG_DialogueUI>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
            if (!Require(grab != null && talker != null && his != null, $"his talker and his subtitle are there ({(his != null ? Path(his.transform) : "none")})")) yield break;
            Info($"rigScale {F(cafe.layout.rigScale)}, worldScale {F(cafe.layout.worldScale)}");

            yield return Rig();
            if (R == null || L == null) yield break;

            // the idle hand's ray rests on a shown panel for every attempt (a stand-in shared panel, on the left)
            var standIn = StandInPanel(eye.position + (-EyeRight * 0.4f + EyeAhead * 0.9f - Vector3.up * 0.2f) * m);
            yield return Aim(L, HandRest(L), standIn.TransformPoint(standIn.rect.center));

            // his first line over first: the control needs his subtitle down
            until = Time.realtimeSinceStartup + 60f;
            while ((talker.IsBusy || SubtitleUp()) && Time.realtimeSinceStartup < until) yield return null;
            Info($"before the attempts: talker busy {talker.IsBusy}, his subtitle up {SubtitleUp()}");

            grip0 = GripNow(); gripKnown = true;
            int[] took = new int[5]; int[] tried = new int[5];
            string[] names = { "near grab, his subtitle DOWN", "far grab, his subtitle DOWN", "near grab, WHILE HE TALKS", "far grab, WHILE HE TALKS",
                               "near grab WHILE HE TALKS, the hand at the grip, its ray crossing HIS SUBTITLE" };
            for (int round = 0; round < 2; round++)
                for (int c = 0; c < 5; c++)
                {
                    bool talking = c >= 2, near = c % 2 == 0 || c == 4;
                    if (talking)
                    {
                        his.Say("Vincent", CT_FrameQuest.LineTake, null);   // his words up, as when he hands it over
                        until = Time.realtimeSinceStartup + 5f;
                        while (!SubtitleUp() && Time.realtimeSinceStartup < until) yield return null;
                    }
                    else
                    {
                        until = Time.realtimeSinceStartup + 15f;
                        while (SubtitleUp() && Time.realtimeSinceStartup < until) yield return null;
                    }
                    bool up = SubtitleUp();
                    tried[c]++;
                    bool got = false; string why = "";
                    var words = c == 4 ? SubtitlePanel() : null;
                    if (c == 4 && words == null) { Info($"{names[c]} (round {round + 1}): his subtitle not up, not tried"); tried[c]--; continue; }
                    yield return Take(near, (g, w) => { got = g; why = w; }, words != null ? words.TransformPoint(words.rect.center) : (Vector3?)null);
                    if (got) took[c]++;
                    Info($"{names[c]} (round {round + 1}): subtitle up {up}, taken {got}; {why}");
                    if (talking) his.Clear();   // his forced line ends (Say without EndSpeech would stay up)
                    yield return LetGoIfHeld();
                }
            Check(took[0] == tried[0] && took[1] == tried[1],
                $"[rigScale {F(m)}] CONTROL, his subtitle down, the idle ray on a panel: the frame is taken, near {took[0]}/{tried[0]}, far {took[1]}/{tried[1]}");
            Check(took[2] == tried[2],
                $"[rigScale {F(m)}] L4: THE FRAME TAKEN BY A NEAR GRAB WHILE HE TALKS (his subtitle up, the idle ray on a panel): {took[2]}/{tried[2]}");
            Check(took[3] == tried[3],
                $"[rigScale {F(m)}] L4: THE FRAME TAKEN BY A FAR GRAB WHILE HE TALKS (his subtitle up, the idle ray on a panel): {took[3]}/{tried[3]}");
            Check(tried[4] > 0 && took[4] == tried[4],
                $"[rigScale {F(m)}] L4: THE FRAME TAKEN BY A NEAR GRAB WHILE HE TALKS WITH THE HAND'S RAY CROSSING HIS SUBTITLE (the hand on the grip): {took[4]}/{tried[4]}");
            Destroy(standIn.root.gameObject);
            bool on = false;
            yield return QuestOn(ok => on = ok);
            if (on) yield return WayOn();
        }

        /// <summary>L5 and L6: the frame taken, carried to his spot and let go there at his heading (a plant), scored right;
        /// the success region measured around his spot before the plant; then the coffee: he brings it, sets it down and
        /// comes back. The idle (left) ray rests on a shown panel at his spot throughout.</summary>
        IEnumerator QuestOn(Action<bool> done)
        {
            done(false);
            var boot = FindAnyObjectByType<CT_FrameBootstrap>();
            var w = boot != null ? boot.Window : null; var quest = boot != null ? boot.Quest : null;
            var coffee = FindAnyObjectByType<CT_Coffee>();
            if (!Require(w != null && quest != null && coffee != null, "the frame's window, its steps and the coffee are there")) yield break;
            float until = Time.realtimeSinceStartup + 20f;
            while (!carry.AtRest && Time.realtimeSinceStartup < until) yield return null;
            var rest = carry.Rest.position; Vector3 toSpawn = Flat(cafe.SpawnPose.position - rest).normalized;
            var stand = rest + toSpawn * 0.9f * m; stand.y = rest.y + 1.6f * m;
            SetEye(stand, rest + Vector3.up * 0.7f * m);
            yield return Settle(0.4f, 8);
            bool got = false; string why = "";
            yield return Take(true, (g, x) => { got = g; why = x; });
            if (!Require(got, "L5: the frame taken for the walk to his spot (" + why + ")")) yield break;
            R.selectInput.QueueManualState(true, 1f);
            Vector3 spot = cafe.PainterPose.position; float his = cafe.PainterPose.rotation.eulerAngles.y;
            Vector3 hisFwd = Quaternion.Euler(0f, his, 0f) * Vector3.forward;
            // the walk there, in 0.3 m steps, the frame in front
            Vector3 from = eye.position, to = spot + Vector3.up * 1.6f * m;
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to) / (0.3f * m)));
            for (int k = 1; k <= steps; k++)
            {
                var e = Vector3.Lerp(from, to, k / (float)steps);
                eye = new Pose(e, Quaternion.LookRotation(Flat(to - from).sqrMagnitude > 1e-4f && k < steps ? Flat(to - from) : hisFwd));
                SetHand(R, eye.position + (eye.rotation * new Vector3(0f, -0.10f, 0.45f)) * m, Quaternion.Euler(10f, eye.rotation.eulerAngles.y, 4f));
                yield return Frames(3);
            }
            var standIn = StandInPanel(to + (Quaternion.Euler(0f, his, 0f) * new Vector3(-0.45f, -0.2f, 0.8f)) * m);
            yield return Aim(L, HandRest(L), standIn.TransformPoint(standIn.rect.center));
            Check(grab.isSelected && carry.Held, $"[rigScale {F(m)}] L5: the frame carried to his spot in the right hand (held {carry.Held})");
            // the success region, entered from outside (Found is kept 5 cm past its edge once in)
            string region = "";
            float inside = 0f, outside = float.MaxValue;
            foreach (float r in new[] { 0f, 0.30f, 0.40f, 0.44f, 0.46f, 0.50f })
                foreach (float dir in new[] { 0f, 90f, 180f, 270f })
                {
                    if (r == 0f && dir > 0f) continue;
                    var d = Quaternion.Euler(0f, his + dir, 0f) * Vector3.forward;
                    eye = new Pose(spot + d * 0.9f * m + Vector3.up * 1.6f * m, Quaternion.Euler(0f, his, 0f));
                    yield return HoldAt(his);
                    eye = new Pose(spot + d * r * m + Vector3.up * 1.6f * m, Quaternion.Euler(0f, his, 0f));
                    yield return HoldAt(his);
                    yield return Settle(0.15f, 4);
                    bool inn = w.WithinTolerance;
                    region += $"{F(r * 100f, 0)}cm@{F(dir, 0)}:{(inn ? "IN" : "out")}({F(w.Distance * 100f, 1)},{F(w.YawError, 1)}) ";
                    if (inn) inside = Mathf.Max(inside, w.Distance); else outside = Mathf.Min(outside, w.Distance);
                }
            Info($"[rigScale {F(m)}] L5 REGION (head offset from his spot in player cm @ direction from his heading: IN/out (Distance player cm, frame yaw error deg)): {region}");
            string yaws = "";
            foreach (float off in new[] { 0f, 8f, 11f, 13f, 16f, -11f, -13f })
            {
                eye = new Pose(spot + Vector3.up * 1.6f * m, Quaternion.Euler(0f, his + 40f, 0f));
                yield return HoldAt(his + 40f);
                eye = new Pose(spot + Vector3.up * 1.6f * m, Quaternion.Euler(0f, his + off, 0f));
                yield return HoldAt(his + off);
                yield return Settle(0.15f, 4);
                yaws += $"{F(off, 0)}deg:{(w.WithinTolerance ? "IN" : "out")}({F(w.YawError, 1)}) ";
            }
            Info($"[rigScale {F(m)}] L5 HEADING (frame turned from his heading, on his spot: IN/out (yaw error)): {yaws}");
            Check(inside > 0f || region.Contains("0cm@0:IN"), $"[rigScale {F(m)}] L5: his spot at his heading is inside (largest inside {F(inside * 100f, 1)} player cm, smallest outside {F(outside * 100f, 1)} player cm; world radius = player radius x rigScale)");
            // SNAP (2026-12-10, fix/frame-snap): the 1 m plant region and its 0.25 s glide, through XRI with the
            // TrackedPoseDrivers ON. The head and the frame both about 1.2 m to the side of his spot / the found pose
            // (outside), 0.9 m (inside, the frame 30 degrees off), and 0.9 m on the other side held REVERSED (180 degrees).
            // Outside first, so it is a wrong plant made before any right one.
            if (w.FoundPose(out var target))
            {
                float targetYaw = target.rotation.eulerAngles.y;
                Vector3 side = Quaternion.Euler(0f, his + 90f, 0f) * Vector3.forward;
                foreach (var (label, off, turn) in new[] { ("OUTSIDE 1.2 m", 1.2f, 30f), ("INSIDE 0.9 m", 0.9f, 30f), ("INSIDE 0.9 m REVERSED 180", -0.9f, 180f) })
                {
                    if (!grab.isSelected)
                    {
                        bool again = false; string whyAgain = "";
                        yield return Take(true, (g, x) => { again = g; whyAgain = x; });
                        if (!again) { Check(false, $"[rigScale {F(m)}] SNAP {label}: the frame taken again ({whyAgain})"); break; }
                        R.selectInput.QueueManualState(true, 1f);
                    }
                    eye = new Pose(spot + side * off * m + Vector3.up * 1.6f * m, Quaternion.Euler(0f, his, 0f));
                    yield return HoldTurned(his, his + turn);
                    yield return Settle(0.3f, 6);
                    Vector3 heldAt = carry.transform.position; float heldYaw = CT_FrameCarry.Yaw(carry.transform.forward, 0f);
                    float fromTarget = Flat(heldAt - target.position).magnitude / m, headFrom = w.Distance, heldOff = Mathf.Abs(Mathf.DeltaAngle(heldYaw, targetYaw));
                    R.selectInput.QueueManualState(false, 0f);
                    yield return Settle(1.0f, 20);
                    float nowYaw = CT_FrameCarry.Yaw(carry.transform.forward, 0f);
                    float endOff = Flat(carry.transform.position - target.position).magnitude / m, endYawOff = Mathf.Abs(Mathf.DeltaAngle(nowYaw, targetYaw));
                    float moved = Flat(carry.transform.position - heldAt).magnitude / m, turnedSince = Mathf.Abs(Mathf.DeltaAngle(nowYaw, heldYaw));
                    string snapSeen = $"released {F(fromTarget * 100f, 1)} player cm from the target pose, the frame {F(heldOff, 1)} deg off its heading, the head {F(headFrom * 100f, 1)} cm from his spot -> " +
                                  $"planted {carry.Planted}, right {w.PlantedCorrect}, still gliding {carry.Settling}; 1 s later {F(endOff * 100f, 2)} cm and {F(endYawOff, 2)} deg from the target pose, " +
                                  $"{F(moved * 100f, 1)} cm and {F(turnedSince, 1)} deg from where it was let go";
                    if (Mathf.Abs(off) > CT_PerspectiveFrame.PlantRadius)
                        Check(carry.Planted && !w.PlantedCorrect && !carry.Settling && moved < 0.01f && turnedSince < 1f,
                            $"[rigScale {F(m)}] SNAP {label}: wrong, NOT snapped: it stands where it was let go at the held heading ({snapSeen})");
                    else
                    {
                        Check(carry.Planted && w.PlantedCorrect && !carry.Settling && endOff < 0.005f && endYawOff < 0.5f,
                            $"[rigScale {F(m)}] SNAP {label}: right, and it has glided onto the target pose ({snapSeen})");
                        // 2026-12-10 (Cici): the payoff is not conditional. The eye has not moved closer nor turned since the
                        // let-go (still 0.9 m out, outside the 0.45 m found disc): the picture is there, whole
                        if (turn < 90f)
                            Check(w.ViewingPlanted && w.overlay != null && w.overlay.enabled && w.OverlayAlpha >= 0.999f && Flat(eye.position - spot).magnitude / m > w.foundRadius + w.leaveMargin,
                                $"[rigScale {F(m)}] SNAP {label}: THE PICTURE SHOWS without moving closer or turning (viewing {w.ViewingPlanted}, overlay {(w.overlay != null && w.overlay.enabled)}, alpha {F(w.OverlayAlpha, 3)}, head {F(Flat(eye.position - spot).magnitude / m * 100f, 1)} cm from his spot, face {F(w.HeadYawError, 1)} deg off his heading; it was 'only in the found disc, facing his way')");
                    }
                }
                if (!grab.isSelected)
                {
                    bool again = false; string whyAgain = "";
                    yield return Take(true, (g, x) => { again = g; whyAgain = x; });
                    if (!Require(again, "SNAP: the frame taken again for L5 (" + whyAgain + ")")) yield break;
                    R.selectInput.QueueManualState(true, 1f);
                }
            }
            else Check(false, $"[rigScale {F(m)}] SNAP: no found pose to measure against");
            // the plant: on his spot, his heading, let go
            eye = new Pose(spot + Vector3.up * 1.6f * m, Quaternion.Euler(0f, his, 0f));
            yield return HoldAt(his);
            yield return Settle(0.3f, 6);
            bool found = w.WithinTolerance;
            R.selectInput.QueueManualState(false, 0f);
            yield return Settle(1.0f, 20);
            Check(carry.Planted && w.PlantedCorrect && quest.Resolved,
                $"[rigScale {F(m)}] L5: LET GO ON HIS SPOT AT HIS HEADING: planted and scored right (within before {found}, planted {carry.Planted}, PlantedCorrect {w.PlantedCorrect}, quest {quest.State})");
            if (!(carry.Planted && w.PlantedCorrect && quest.Resolved)) yield break;
            // L6: the coffee
            yield return Aim(R, HandRest(R), HandRest(R) + Vector3.down + EyeAhead * 0.2f);
            double dsp0 = AudioSettings.dspTime;
            var seen = new List<string>();
            until = Time.realtimeSinceStartup + 180f;
            while (coffee.Now != CT_CoffeeStep.AtTable && coffee.Now != CT_CoffeeStep.WalkingBack && coffee.Now != CT_CoffeeStep.Home &&
                   coffee.Now != CT_CoffeeStep.Cancelled && Time.realtimeSinceStartup < until)
            {
                if (seen.Count == 0 || seen[seen.Count - 1] != coffee.Now.ToString()) seen.Add(coffee.Now.ToString());
                yield return null;
            }
            double atTable = AudioSettings.dspTime - dsp0;
            Check(coffee.Now == CT_CoffeeStep.AtTable || coffee.Now == CT_CoffeeStep.WalkingBack || coffee.Now == CT_CoffeeStep.Home,
                $"[rigScale {F(m)}] L6: THE COFFEE: he brings it and sets it on the table ({string.Join(" > ", seen)} > {coffee.Now}, {F((float)atTable, 1)} s audio clock after the plant)");
            // He waits at the table until a sip (CT_Coffee.cs:255); Finish sends him back at once (:227) and the card
            // waits for him (FinishWait). So the way on is pressed now, without drinking.
            Destroy(standIn.root.gameObject);
            done(coffee.Now == CT_CoffeeStep.AtTable || coffee.Now == CT_CoffeeStep.WalkingBack || coffee.Now == CT_CoffeeStep.Home);
        }

        /// <summary>The frame in the right hand in front of the eye along `placeYaw`, turned to `frameYaw` (HoldAt, with the
        /// place and the heading apart: for a frame held reversed).</summary>
        IEnumerator HoldTurned(float placeYaw, float frameYaw)
        {
            Quaternion Q(float yaw) => Quaternion.Euler(10f, yaw, 4f);
            Vector3 want = eye.position + Quaternion.Euler(0f, placeYaw, 0f) * new Vector3(0f, -0.10f, 0.45f) * m;
            float cmd = frameYaw; Vector3 hp = want;
            SetHand(R, hp, Q(cmd));
            yield return Settle(0.25f, 6);
            for (int it = 0; it < 3; it++)
            {
                cmd += Mathf.DeltaAngle(CT_FrameCarry.Yaw(carry.transform.forward, frameYaw), frameYaw); SetHand(R, hp, Q(cmd));
                yield return Settle(0.12f, 4);
                hp += want - carry.transform.position; SetHand(R, hp, Q(cmd));
                yield return Settle(0.12f, 4);
            }
        }

        IEnumerator HoldAt(float target)
        {
            Quaternion Q(float yaw) => Quaternion.Euler(10f, yaw, 4f);
            Vector3 want = eye.position + Quaternion.Euler(0f, target, 0f) * new Vector3(0f, -0.10f, 0.45f) * m;
            float cmd = target; Vector3 hp = want;
            SetHand(R, hp, Q(cmd));
            yield return Settle(0.25f, 6);
            for (int it = 0; it < 3; it++)
            {
                cmd += Mathf.DeltaAngle(CT_FrameCarry.Yaw(carry.transform.forward, target), target); SetHand(R, hp, Q(cmd));
                yield return Settle(0.12f, 4);
                hp += want - carry.transform.position; SetHand(R, hp, Q(cmd));
                yield return Settle(0.12f, 4);
            }
        }

        /// <summary>L7: Finish, pressed while the idle ray rests on a shown panel; the card's Follow Vincent, pressed while
        /// the idle ray rests on the card; then his walk, the gold and The Starry Night loading, nothing stubbed. The walk is
        /// timed on the audio clock (AudioSettings.dspTime) and on the game's.</summary>
        IEnumerator WayOn()
        {
            var exit = FindAnyObjectByType<CT_ExitTrigger>();
            if (!Require(exit != null && exit.Ready && exit.Lead != null && exit.Flow.next == "StarryNight",
                $"Follow Vincent mode: the Café's way on leads to StarryNight (next {(exit != null && exit.Flow != null ? exit.Flow.next : "none")})")) yield break;
            var flow = exit.Flow;
            var plate = (RectTransform)exit.FinishButton.transform;
            Vector3 side = Flat(cafe.SpawnPose.position - plate.position).normalized;
            // L7 SIDE: from 1 m to the side, toward where the visitor came in (as a visitor stands after the plant), the frame
            // planted: what the right ray meets (Info); then Cici's two no-code fallbacks, each a row
            float until;
            if (CT_ChainPlayCheck.Cup)
            {
                var coffee = FindAnyObjectByType<CT_Coffee>();
                if (!Require(coffee != null && coffee.Cup != null && coffee.Now == CT_CoffeeStep.AtTable, $"-ctCup: the cup is on the table and he is at it ({(coffee != null ? coffee.Now.ToString() : "no coffee")})")) yield break;
                var cupGrab = coffee.Cup.GetComponent<XRGrabInteractable>();
                if (grab.isSelected) { R.selectInput.QueueManualState(false, 0f); yield return Settle(0.6f, 10); }
                Vector3 c = coffee.Cup.transform.position;
                Vector3 from = Flat(c - coffee.StandAt).normalized; if (from.sqrMagnitude < 0.5f) from = side;
                var standAt = c + from * 0.45f * m; standAt.y = cafe.PainterPose.position.y + 1.6f * m;
                SetEye(standAt, c);
                SetHand(L, HandRest(L), eye.rotation);
                var look = Quaternion.LookRotation(c - eye.position);
                for (int k = 0; k < 8; k++)
                {
                    var caster = R.nearInteractionCaster as SphereInteractionCaster;
                    Vector3 off = caster != null && caster.effectiveCastOrigin != null ? caster.effectiveCastOrigin.position - Ctl(R).position : Vector3.zero;
                    SetHand(R, c - off, look);
                    yield return Frames(4);
                }
                yield return Settle(0.2f, 6);
                var figure = coffee.Cup != null && talker != null ? talker.transform.Find("Figure") : null;
                Vector3 vincentAt = figure != null ? figure.position : Vector3.zero;
                int sips0 = coffee.Cup.Sips;
                R.selectInput.QueueManualState(true, 1f);   // the grip, held from here on: nothing else is done
                yield return Settle(0.25f, 10);
                bool took = cupGrab != null && cupGrab.isSelected && cupGrab.interactorsSelecting.Contains(R);
                Check(took && coffee.Cup.Held, $"[rigScale {F(m)}] CUP: TAKEN BY THE RIGHT CONTROLLER'S NEAR GRAB (XRI, TrackedPoseDriver on): held {coffee.Cup.Held}, by the right {took}");
                double dspTake = AudioSettings.dspTime; float realTake = Time.realtimeSinceStartup;
                until = Time.realtimeSinceStartup + 10f;
                while (!flow.CardOpen && Time.realtimeSinceStartup < until) yield return null;
                float moved = figure != null ? Vector3.Distance(figure.position, vincentAt) : -1f;
                Check(flow.CardOpen && coffee.Cup.Held && coffee.Cup.Sips == sips0 && coffee.AskedAtTable && coffee.Now == CT_CoffeeStep.AtTable && moved >= 0f && moved < 0.1f * m,
                    $"[rigScale {F(m)}] CUP: THE CARD OPENS ON TAKING IT, NOTHING ELSE DONE (no sip: {coffee.Cup.Sips - sips0} sips; still held {coffee.Cup.Held}; no Finish press): card open {flow.CardOpen} after {F((float)(AudioSettings.dspTime - dspTake))} s audio clock, he asked at the table (asked {coffee.AskedAtTable}, {coffee.Now}, his last line \"{coffee.LastLine}\", Vincent moved {F(moved)} m)");
                if (!flow.CardOpen) yield break;
            }
            else
            {
            bool viaFallback = false;
            {
                var sideAt = plate.position + side * 1.0f * m; sideAt.y = cafe.PainterPose.position.y + 1.6f * m;
                SetEye(sideAt, plate.position);
                SetHand(R, HandRest(R), eye.rotation);
                var idle = StandInPanel(eye.position + (-EyeRight * 0.4f + EyeAhead * 0.9f - Vector3.up * 0.2f) * m);
                yield return Aim(L, HandRest(L), idle.TransformPoint(idle.rect.center));
                yield return Settle(0.4f, 8);
                var target = plate.TransformPoint(plate.rect.center);
                yield return Aim(R, HandRest(R), target);
                yield return Settle(0.3f, 8);
                Info($"[rigScale {F(m)}] L7 SIDE, the frame planted, the right ray from 1 m to the side: {RayReport(R, plate, target)}");
                yield return PressUI(R, plate);
                bool sideTaken = !plate.gameObject.activeInHierarchy;
                Info($"[rigScale {F(m)}] L7 SIDE press, the frame planted: taken {sideTaken}; {lastPress}");
                viaFallback = sideTaken;
                if (!viaFallback)
                {
                    // the same place, the frame still planted: the LEFT ray on the plate, the right ray on the stand-in panel
                    yield return Aim(R, HandRest(R), idle.TransformPoint(idle.rect.center));
                    yield return Settle(0.3f, 8);
                    bool restingR = VG_PanelInteraction.ConsumingInput && PlayerMenu.MenuOpen && !PlayerMenu.BlocksSceneInput;
                    target = plate.TransformPoint(plate.rect.center);
                    yield return Aim(L, HandRest(L), target);
                    yield return Settle(0.3f, 8);
                    Info($"[rigScale {F(m)}] L7 SIDE, the frame planted, the LEFT ray from 1 m to the side: {RayReport(L, plate, target)}");
                    yield return PressUI(L, plate);
                    bool leftTaken = !plate.gameObject.activeInHierarchy;
                    Check(restingR && leftTaken, $"[rigScale {F(m)}] L7: FINISH FROM 1 m TO THE SIDE, THE FRAME STILL PLANTED, the left ray on the plate and the right ray on a shown panel: taken {leftTaken} (right ray on a panel {restingR}; {lastPress})");
                    viaFallback = leftTaken;
                }
                var quest = FindAnyObjectByType<CT_FrameBootstrap>()?.Quest;
                Vector3 fpos = carry.transform.position;
                if (!viaFallback)
                {
                    // FALLBACK A: the frame picked back up and held in the right hand; Finish pressed with the LEFT ray, same place
                    var toSide = Flat(sideAt - fpos).normalized;
                    var byFrame = fpos + toSide * 0.5f * m; byFrame.y = sideAt.y;
                    SetEye(byFrame, fpos + Vector3.up * 0.6f * m);
                    yield return Settle(0.3f, 6);
                    bool got = false; string why = "";
                    yield return Take(true, (g2, w2) => { got = g2; why = w2; });
                    R.selectInput.QueueManualState(true, 1f);
                    Info($"[rigScale {F(m)}] L7 FALLBACK A: the frame picked back up {got}; held {carry.Held}, planted {carry.Planted}, quest {(quest != null ? quest.State.ToString() : "?")} ({why})");
                    SetEye(sideAt, plate.position);
                    SetHand(R, HandRest(R), eye.rotation);
                    yield return Settle(0.4f, 8);
                    target = plate.TransformPoint(plate.rect.center);
                    yield return Aim(L, HandRest(L), target);
                    yield return Settle(0.3f, 8);
                    Info($"[rigScale {F(m)}] L7 FALLBACK A, the left ray: {RayReport(L, plate, target)}");
                    yield return PressUI(L, plate);
                    bool aTaken = !plate.gameObject.activeInHierarchy;
                    Check(got && aTaken, $"[rigScale {F(m)}] L7 FALLBACK A (no code): THE FRAME PICKED BACK UP AND HELD, Finish pressed with the other ray from 1 m to the side: taken {aTaken} (picked up {got}; {lastPress})");
                    viaFallback = aTaken;
                    if (!aTaken && got)
                    {
                        // FALLBACK B: planted again 0.6 m off the line from that stance to the plate, then pressed with the right ray
                        var lineDir = Flat(plate.position - sideAt).normalized;
                        var offLine = Vector3.Cross(Vector3.up, lineDir);
                        var spotB = fpos + offLine * 0.6f * m;
                        float yawB = Quaternion.LookRotation(lineDir).eulerAngles.y;
                        var eyeB = spotB - lineDir * 0.45f * m; eyeB.y = sideAt.y;
                        eye = new Pose(eyeB, Quaternion.Euler(0f, yawB, 0f));
                        yield return HoldAt(yawB);
                        R.selectInput.QueueManualState(false, 0f);
                        yield return Settle(0.8f, 15);
                        Info($"[rigScale {F(m)}] L7 FALLBACK B: planted again off the line: planted {carry.Planted}, returning {carry.Returning}, {F(Vector3.Distance(carry.transform.position, fpos) / m)} player m from where it stood");
                        SetEye(sideAt, plate.position);
                        SetHand(R, HandRest(R), eye.rotation);
                        yield return Aim(L, HandRest(L), idle.TransformPoint(idle.rect.center));
                        yield return Settle(0.4f, 8);
                        target = plate.TransformPoint(plate.rect.center);
                        yield return Aim(R, HandRest(R), target);
                        yield return Settle(0.3f, 8);
                        Info($"[rigScale {F(m)}] L7 FALLBACK B, the right ray: {RayReport(R, plate, target)}");
                        yield return PressUI(R, plate);
                        bool bTaken = !plate.gameObject.activeInHierarchy;
                        Check(carry.Planted && bTaken, $"[rigScale {F(m)}] L7 FALLBACK B (no code): THE FRAME PLANTED AGAIN 0.6 m OFF THE LINE, Finish pressed from 1 m to the side: taken {bTaken} (planted {carry.Planted}; {lastPress})");
                        viaFallback = bTaken;
                    }
                }
                if (grab.isSelected) { R.selectInput.QueueManualState(false, 0f); yield return Settle(0.6f, 10); }   // the card is pressed with the right ray
                Destroy(idle.root.gameObject);
            }
            // 0.6 m straight in front of it (from 1 m to the side the planted frame stands between: no UI hit there)
            var at = plate.position - Flat(plate.forward).normalized * 0.6f * m; at.y = cafe.PainterPose.position.y + 1.6f * m;
            SetEye(at, plate.position);
            SetHand(R, HandRest(R), eye.rotation);
            var standIn = StandInPanel(eye.position + (-EyeRight * 0.4f + EyeAhead * 0.9f - Vector3.up * 0.2f) * m);
            yield return Aim(L, HandRest(L), standIn.TransformPoint(standIn.rect.center));
            until = Time.realtimeSinceStartup + 120f;
            while ((talker.IsBusy || SceneFader.IsFading || PlayerMenu.BlocksSceneInput) && Time.realtimeSinceStartup < until) yield return null;
            yield return Settle(0.5f, 10);
            bool resting = VG_PanelInteraction.ConsumingInput && PlayerMenu.MenuOpen && !PlayerMenu.BlocksSceneInput;
            bool live = exit.FinishButton.interactable;
            if (!viaFallback) yield return PressUI(R, plate);
            bool taken = !plate.gameObject.activeInHierarchy;   // FinishVisit took it: the plate goes, the card follows
            until = Time.realtimeSinceStartup + 120f;   // the card waits for him to walk back from the coffee table
            while (taken && !flow.CardOpen && Time.realtimeSinceStartup < until) yield return null;
            Check(resting && taken && flow.CardOpen,
                $"[rigScale {F(m)}] L7: FINISH pressed with the right ray WHILE THE LEFT RAY RESTS ON A SHOWN PANEL{(viaFallback ? " (taken already, from the side)" : ", 0.6 m in front of the plate")}: taken and the card opens (left ray on a panel {resting}, plate interactable {live}, taken {taken}, card open {flow.CardOpen}; {lastPress})");
            if (!taken)
            {
                yield return Aim(L, HandRest(L), HandRest(L) + Vector3.down + EyeAhead * 0.2f);
                yield return Settle(0.4f, 10);
                live = exit.FinishButton.interactable;
                yield return PressUI(R, plate);
                taken = !plate.gameObject.activeInHierarchy;
                until = Time.realtimeSinceStartup + 120f;
                while (taken && !flow.CardOpen && Time.realtimeSinceStartup < until) yield return null;
                Info($"diagnosis: the same Finish press with the left ray lowered off every panel: plate interactable {live}, taken {taken}, card open {flow.CardOpen}; {lastPress}");
                if (!flow.CardOpen) yield break;
            }
            Destroy(standIn.root.gameObject);
            }
            var card = flow.card;
            yield return Settle(0.4f, 10);
            // the idle ray on the card's own panel (its title), the right ray presses Follow Vincent
            var follow = card.Buttons[0];
            // 2026-12-10 (Cici: the destination is not named there): it was "THE CARD'S BUTTON NAMES THE STARRY NIGHT",
            // name == GoOn && name.Contains("The Starry Night")
            Check(follow.name == CT_ExitTrigger.GoOn && follow.name == "Follow Vincent",
                $"[rigScale {F(m)}] THE CARD'S BUTTON READS JUST \"Follow Vincent\" (\"{follow.name}\")");
            var panel = card.Follow.DisplayCanvas.GetComponentsInChildren<VG_PanelInteraction>(true).FirstOrDefault(p => p.isActiveAndEnabled);
            var presser = CT_ChainPlayCheck.Cup ? L : R;   // -ctCup: the right hand holds the cup
            if (panel != null && !CT_ChainPlayCheck.Cup) yield return Aim(L, HandRest(L), panel.transform.position);
            double dsp0 = AudioSettings.dspTime; float game0 = Time.time, real0 = Time.realtimeSinceStartup;
            yield return PressUI(presser, follow);
            until = Time.realtimeSinceStartup + 5f;
            while (flow.Now != VG_ExitFlow.Beat.Walking && flow.Now != VG_ExitFlow.Beat.Gold && Time.realtimeSinceStartup < until) yield return null;
            Check(flow.Now == VG_ExitFlow.Beat.Walking || flow.Now == VG_ExitFlow.Beat.Gold,
                $"[rigScale {F(m)}] L7: FOLLOW VINCENT pressed with the {(CT_ChainPlayCheck.Cup ? "left ray, the right hand holding the cup" : "right ray, the left ray on the card")}: he sets off (Flow {flow.Now})");
            if (flow.Now != VG_ExitFlow.Beat.Walking && flow.Now != VG_ExitFlow.Beat.Gold) yield break;
            dsp0 = AudioSettings.dspTime; game0 = Time.time; real0 = Time.realtimeSinceStartup;
            // the visitor: 1.2 player m behind him, looking at him; or (-ctStill) where they pressed; or (-ctLag) 8 player m behind
            string after = CT_ChainPlayCheck.After;
            float behind = after == "lag" ? 8f : 1.2f;
            Pose still = eye;
            Info($"[rigScale {F(m)}] after the choice the visitor: {after}");
            double dspGold = -1; float gameGold = -1f, realGold = -1f;
            until = Time.realtimeSinceStartup + 300f;
            var body = exit.Lead.body;
            while (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != "StarryNight" && Time.realtimeSinceStartup < until)
            {
                if (body != null && flow != null)
                {
                    var back = Flat(-body.forward).normalized; if (back.sqrMagnitude < 0.5f) back = side;
                    var e = body.position + back * behind * m; e.y = body.position.y + 1.6f * m;
                    if (after == "still") SetEye(still.position, body.position + Vector3.up * 1.2f * m);   // turns to watch him, does not move
                    else SetEye(e, body.position + Vector3.up * 1.2f * m);
                    SetHand(R, HandRest(R), eye.rotation); SetHand(L, HandRest(L), eye.rotation);
                    if (dspGold < 0 && flow.Now == VG_ExitFlow.Beat.Gold) { dspGold = AudioSettings.dspTime; gameGold = Time.time; realGold = Time.realtimeSinceStartup; }
                }
                yield return null;
            }
            double dspEnd = AudioSettings.dspTime; float gameEnd = Time.time, realEnd = Time.realtimeSinceStartup;
            bool loaded = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "StarryNight";
            Check(loaded, $"[rigScale {F(m)}] L7: AND THE STARRY NIGHT LOADS (active scene {UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}; visitor {after})");
            Check(realGold >= 0f && Mathf.Abs(realGold - real0 - CT_ExitTrigger.GoldSeconds) <= 1f,
                $"[rigScale {F(m)}] THE GOLD AT {F(CT_ExitTrigger.GoldSeconds, 0)} S OF WALL CLOCK FROM THE CHOICE, the visitor {after}: real {F(realGold - real0)} s, audio clock {F((float)(dspGold - dsp0))} s (±1 s)");
            Info($"[rigScale {F(m)}] L7 WALK, Follow -> gold: audio clock {F((float)(dspGold - dsp0))} s, game {F(gameGold - game0)} s, real {F(realGold - real0)} s; " +
                 $"Follow -> StarryNight active: audio clock {F((float)(dspEnd - dsp0))} s, game {F(gameEnd - game0)} s, real {F(realEnd - real0)} s");
        }

        string RayReport(NearFarInteractor h, Transform target, Vector3 at)
        {
            var o = h.curveOrigin != null ? h.curveOrigin : h.transform;
            string ui = h.TryGetCurrentUIRaycastResult(out var r) && r.gameObject != null ? $"{Path(r.gameObject.transform)} at {F(r.distance)} m" : "none";
            var cc = h.farInteractionCaster as CurveInteractionCaster;
            string hit3 = cc != null ? $"far caster mask {cc.raycastMask.value}, triggers {cc.raycastTriggerInteraction}" : "far caster ?";
            float toTarget = Vector3.Distance(o.position, at);
            var line = Physics.RaycastAll(new Ray(o.position, (at - o.position).normalized), toTarget + 0.05f, ~0, QueryTriggerInteraction.Collide)
                .OrderBy(x => x.distance).Select(x => $"{Path(x.collider.transform)}[{LayerMask.LayerToName(x.collider.gameObject.layer)}{(x.collider.isTrigger ? ",trigger" : "")}]@{F(x.distance)}");
            string hovered = string.Join(", ", h.interactablesHovered.Select(x => Path(((Component)x).transform)));
            string region = "";
            try { var pr = typeof(NearFarInteractor).GetProperty("selectionRegion"); var v = pr?.GetValue(h); region = v?.GetType().GetProperty("Value")?.GetValue(v)?.ToString() ?? ""; } catch { }
            return $"UI hit {ui}; {hit3}; colliders on the line to the plate ({F(toTarget)} m): [{string.Join("; ", line)}]; hovered [{hovered}]; region {region}; " +
                   $"ray off the plate centre {F(Vector3.Angle(o.forward, at - o.position), 1)} deg";
        }

        string lastPress = "";
        bool RayOn(NearFarInteractor h, Transform target) =>
            h.TryGetCurrentUIRaycastResult(out var r) && r.gameObject != null && r.gameObject.transform.IsChildOf(target);

        IEnumerator PressUI(NearFarInteractor h, RectTransform target)
        {
            yield return Aim(h, HandRest(h), target.TransformPoint(target.rect.center));
            int on = 0; float until = Time.realtimeSinceStartup + 3f;
            while (on < 5 && Time.realtimeSinceStartup < until) { yield return null; on = RayOn(h, target) ? on + 1 : 0; }
            string hit = h.TryGetCurrentUIRaycastResult(out var r) && r.gameObject != null ? $"{Path(r.gameObject.transform)} at {F(r.distance)} m" : "no UI hit";
            var g = GripTarget(h);
            lastPress = $"ray on '{target.name}' {on >= 5}; UI hit {hit}; grip panel {(g != null ? Path(g.transform) : "none")}; " +
                        $"eye->target {F(Vector3.Distance(eye.position, target.position))} m";
            h.uiPressInput.QueueManualState(true, 1f);
            yield return Settle(0.15f, 8);
            h.uiPressInput.QueueManualState(false, 0f);
            yield return Settle(0.3f, 8);
        }

        /// <summary>His subtitle shown and taking rays (VG_PanelInteraction ready on his dialogue box).</summary>
        RectTransform SubtitlePanel() => FindObjectsByType<VG_PanelInteraction>(FindObjectsSortMode.None).Where(p =>
            p.isActiveAndEnabled && p.transform.parent != null && p.transform.parent.GetComponent<VG_DialogueBox>() != null &&
            (bool)typeof(VG_PanelInteraction).GetProperty("Ready", Any).GetValue(p)).Select(p => (RectTransform)p.transform).FirstOrDefault();

        bool SubtitleUp() => his.SpokenWordsVisible && FindObjectsByType<VG_PanelInteraction>(FindObjectsSortMode.None).Any(p =>
            p.isActiveAndEnabled && p.transform.parent != null && p.transform.parent.GetComponent<VG_DialogueBox>() != null &&
            (bool)typeof(VG_PanelInteraction).GetProperty("Ready", Any).GetValue(p));

        /// <summary>The right hand takes the frame the way a person does: NEAR, the hand at its grip, the controller pointed
        /// along the line from the eye to the grip (where one looks while taking it); FAR, from the hand's rest, the ray on
        /// the frame's grip. Then the grip pressed (XRI Select).</summary>
        IEnumerator Take(bool near, Action<bool, string> result, Vector3? rayThrough = null)
        {
            var gripT = carry.transform.Find("Grip");
            Vector3 g = gripT != null ? gripT.position : carry.transform.position + Vector3.up * 0.6f * m;
            if (near && rayThrough.HasValue)
            {
                var back = g - (rayThrough.Value - g).normalized * 0.25f * m;
                yield return Aim(R, back, rayThrough.Value);
                var hold = rPose.rotation;
                var nc = R.nearInteractionCaster as SphereInteractionCaster;
                for (int k = 1; k <= 5; k++)
                {
                    Vector3 off = nc != null && nc.effectiveCastOrigin != null ? nc.effectiveCastOrigin.position - Ctl(R).position : Vector3.zero;
                    SetHand(R, Vector3.Lerp(back, g - off, k / 5f), hold); yield return Frames(3);
                }
                yield return Settle(0.2f, 6);
            }
            else if (near)
            {
                var look = Quaternion.LookRotation(g - eye.position);
                for (int k = 0; k < 8; k++)
                {
                    var caster = R.nearInteractionCaster as SphereInteractionCaster;
                    Vector3 off = caster != null && caster.effectiveCastOrigin != null ? caster.effectiveCastOrigin.position - Ctl(R).position : Vector3.zero;
                    if (rayThrough.HasValue && k > 0)
                    {
                        var o = R.farInteractionCaster.castOrigin != null ? R.farInteractionCaster.castOrigin : R.transform;
                        var rel = Quaternion.Inverse(Ctl(R).rotation) * o.rotation;
                        look = Quaternion.LookRotation(rayThrough.Value - o.position) * Quaternion.Inverse(rel);
                    }
                    SetHand(R, g - off, look);
                    yield return Frames(4);
                }
                yield return Settle(0.2f, 6);
            }
            else yield return Aim(R, HandRest(R), g);
            var gt = GripTarget(R);
            string ui = R.TryGetCurrentUIRaycastResult(out var r) && r.gameObject != null ? r.gameObject.name : "none";
            string state = $"the right ray's grip panel: {(gt != null ? Path(gt.transform) : "none")}; UI hit '{ui}'; hovered {R.interactablesHovered.Any(h => (Component)h == grab)}; " +
                           (rayThrough.HasValue ? $"ray to his subtitle {F(Vector3.Distance(CastFrom(R).position, rayThrough.Value))} m, off its centre {F(Vector3.Angle(CastFrom(R).forward, rayThrough.Value - CastFrom(R).position), 1)} deg; " : "") +
                           $"ConsumingInput {VG_PanelInteraction.ConsumingInput}";
            R.selectInput.QueueManualState(true, 1f);
            yield return Settle(0.25f, 10);
            result(grab.isSelected && grab.interactorsSelecting.Contains(R), state);
        }

        Vector3 grip0; bool gripKnown;
        Vector3 GripNow() { var t = carry.transform.Find("Grip"); return t != null ? t.position : carry.transform.position; }

        IEnumerator LetGoIfHeld()
        {
            if (!gripKnown) { grip0 = GripNow(); gripKnown = true; }
            if (grab.isSelected)
            {
                // put it back where it stood before letting go, so every attempt starts from the same place
                Vector3 hp = rPose.position;
                for (int k = 0; k < 4; k++) { hp += grip0 - GripNow(); SetHand(R, hp, rPose.rotation); yield return Settle(0.12f, 4); }
            }
            R.selectInput.QueueManualState(false, 0f);
            yield return Settle(0.4f, 10);
            yield return Aim(R, HandRest(R), HandRest(R) + Vector3.down + EyeAhead * 0.2f);
            yield return Settle(0.3f, 6);
        }

        static VG_PanelInteraction GripTarget(NearFarInteractor h)
        {
            var mi = typeof(VG_PanelInteraction).GetMethod("GripTarget", Any, null, new[] { typeof(NearFarInteractor), typeof(Vector3).MakeByRefType() }, null);
            if (mi == null) throw new MissingMethodException("VG_PanelInteraction.GripTarget");
            var args = new object[] { h, Vector3.zero };
            return (VG_PanelInteraction)mi.Invoke(null, args);
        }

        static string Path(Transform t) { var s = t.name; while (t.parent != null && t.parent.parent != null) { t = t.parent; s = t.name + "/" + s; } return s; }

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
            // where a visitor stands to take it: 0.9 player m from its rest, on the side toward where they came in
            var rest = carry.Rest.position;
            Vector3 toSpawn = Flat(cafe.SpawnPose.position - rest).normalized;
            var stand = rest + toSpawn * 0.9f * m; stand.y = rest.y + 1.6f * m;
            SetEye(stand, rest + Vector3.up * 0.7f * m);
            SetHand(R, HandRest(R), eye.rotation); SetHand(L, HandRest(L), eye.rotation);
            InputSystem.onBeforeUpdate += BeforeInput;
            push = true;
            yield return Settle(1.0f, 20);
            bool tracked = new[] { R, L }.All(h =>
            {
                var tpd = h.GetComponentInParent<TrackedPoseDriver>();
                return h.isActiveAndEnabled && h.enableUIInteraction && tpd != null && tpd.isActiveAndEnabled &&
                       Vector3.Distance(Ctl(h).position, HandRest(h)) < 0.005f;
            });
            Require(tracked, $"both Near-Far Interactors on, their TrackedPoseDrivers ON and following the simulated controllers");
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
            catch (Exception ex) { push = false; Check(false, "posing the simulated devices threw: " + ex); CT_ChainPlayCheck.Finish(1); }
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

        IEnumerator Aim(NearFarInteractor h, Vector3 handAt, Vector3 target)
        {
            SetHand(h, handAt, Quaternion.LookRotation(target - handAt));
            for (int i = 0; i < 10; i++)
            {
                yield return Frames(2);
                var o = CastFrom(h);
                SetHand(h, handAt, Quaternion.FromToRotation(o.forward, (target - o.position).normalized) * Ctl(h).rotation);
            }
            yield return Settle(0.2f, 8);
        }
    }
}
