using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using InnerFrame.CafeTerrace.EditorTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using Debug = UnityEngine.Debug;

namespace InnerFrame.CafeTerrace
{
    /// <summary>
    /// Every check of the Cafe Terrace in one go, in the pattern of SN_Checks: a table of edit-mode checks, each writing
    /// its own log with a "RESULT: n passed, m failed" line, then one summary line per check; in batchmode the exit code
    /// is 0 only if all passed. A SKIP line is something that could not be tested here: not a pass.
    /// Menu: Tools > InnerFrame > Cafe Terrace > Run all checks. Batch:
    ///   Unity -batchmode -projectPath . -executeMethod InnerFrame.CafeTerrace.CT_Checks.RunAll [-ctLogDir &lt;dir&gt;]
    /// Logs: Logs/CT_checks/ (or -ctLogDir). Nothing here enters Play mode, and the summary says so: the frame in Play mode,
    /// through XRI's own interactor, is CT_FramePlayCheck, a batch run of its own (it quits the editor), the coffee
    /// through it is CT_CoffeePlayCheck, another, and the exit card's two buttons and their guard CT_CardPlayCheck:
    ///   Unity -batchmode -projectPath . -executeMethod InnerFrame.CafeTerrace.CT_FramePlayCheck.RunBatch [-ctLogDir &lt;dir&gt;]
    ///   Unity -batchmode -projectPath . -executeMethod InnerFrame.CafeTerrace.CT_CoffeePlayCheck.RunBatch [-ctLogDir &lt;dir&gt;]
    ///   Unity -batchmode -projectPath . -executeMethod InnerFrame.CafeTerrace.CT_CardPlayCheck.RunBatch [-ctLogDir &lt;dir&gt;]
    /// </summary>
    public static class CT_Checks
    {
        static readonly (string name, string file, Func<string, int> run)[] EditMode =
        {
            ("the perspective frame", "CT_framecheck.log", CT_FrameCheck.Run),
            ("the coffee", "CT_coffeecheck.log", CT_CoffeeCheck.Run),
            // ---- task guidance (2026-12-10): its own rows, in CT_GuidanceCheck.cs. No mutant controls yet (see its summary) ----
            ("the task guidance", "CT_guidancecheck.log", CT_GuidanceCheck.Run),
        };

        [MenuItem("Tools/InnerFrame/Cafe Terrace/Run all checks")]
        public static void RunAll()
        {
            bool batch = Application.isBatchMode;
            if (!batch && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-ctLogDir");
            string dir = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.GetFullPath("Logs/CT_checks");
            Directory.CreateDirectory(dir);
            var lines = new List<string>();
            bool failed = false;
            foreach (var (name, file, run) in EditMode)
            {
                string path = Path.Combine(dir, file);
                int f;
                try { f = run(path); }
                catch (Exception e) { f = 1; File.AppendAllText(path, $"FAIL the check threw: {e}\nRESULT: stopped by an exception\n"); }
                failed |= f != 0;
                lines.Add($"[CT Checks] {name}: {(f == 0 ? "PASS" : "FAIL")} ({Result(path)}); log {path}");
            }
            var skips = new List<string>();
            foreach (var file in EditMode.Select(m => m.file))
            {
                string path = Path.Combine(dir, file);
                if (File.Exists(path)) skips.AddRange(File.ReadLines(path).Where(l => l.StartsWith("SKIP")).Select(l => $"{file}: {l.Substring(4).Trim()}"));
            }
            skips.Add("Play mode: nothing here enters Play mode, so the trigger and the Café's other Play-mode paths are not exercised; the frame's grab, let-go, A and refused let-go through XRI are CT_FramePlayCheck.RunBatch, the cup's grab, drink, let-go, hand swap and the card while it is held CT_CoffeePlayCheck.RunBatch, and the exit card's two buttons and what still blocks them CT_CardPlayCheck.RunBatch, separate batch runs");
            foreach (var sk in skips) lines.Add($"[CT Checks] SKIP (not a pass): {sk}");
            lines.Add($"[CT Checks] {(failed ? "FAIL: at least one check failed" : $"PASS: every check that ran passed; {skips.Count} skipped (not a pass, listed above)")}");
            foreach (var l in lines) Debug.Log(l);
            File.WriteAllLines(Path.Combine(dir, "CT_checks_summary.txt"), lines);
            if (batch) { EditorApplication.Exit(failed ? 1 : 0); return; }
            EditorUtility.DisplayDialog("Cafe Terrace checks", string.Join("\n", lines.Select(l => l.Replace("[CT Checks] ", "").Split(new[] { "; log " }, StringSplitOptions.None)[0])), "OK");
        }

        static string Result(string path)
        {
            if (!File.Exists(path)) return "no log";
            string last = File.ReadLines(path).LastOrDefault(l => l.StartsWith("RESULT: "));
            return last != null ? last.Substring(8) : "no RESULT line";
        }
    }

    /// <summary>The perspective frame ("The Little Window"): its prefab, its sizes, its numbers, and how it behaves in
    /// the scene at the layout's own scale and at the one it had before #237 (rigScale 0.8). Edit mode only.</summary>
    public static class CT_FrameCheck
    {
        /// <summary>The branches on which "no shared file modified" is asked: the ones that must not touch them (the
        /// frame's own, the let-go fix after it was merged, and the coffee ending stacked on that fix).</summary>
        public static readonly string[] Branches = { "feat/cafe-perspective-frame", "fix/cafe-frame-letgo-plants", "feat/cafe-coffee-ending" };
        static readonly string[] Shared = { "CT_Layout.asset", "CT_Bootstrap.cs", "CT_ExitTrigger.cs", "CafeTerrace.unity" };
        const float Mm = 0.001f;

        static List<string> log;
        static int passed, failures;

        /// <summary>
        /// The hint table. Where the painter's spot is from the visitor, in the VISITOR'S OWN frame (x to their right,
        /// y ahead of their face), in units of foundRadius so the table survives tuning; how the frame is turned from
        /// the painter's heading, in units of foundYawDegrees (NaN: held the way the face points); the head's pitch
        /// (down positive); the hint expected. Every case runs at headings 0, 90, 180 and 270 degrees, through the
        /// frame itself: the trigger pressed and let go through the grab's XRI events.
        /// </summary>
        static readonly (float x, float y, float turn, float pitch, CT_HintKind expected, string what)[] HintCases =
        {
            ( 3.5f,  0.7f, float.NaN,  20f, CT_HintKind.Right,   "to the right"),
            (-3.5f, -0.9f, float.NaN,  20f, CT_HintKind.Left,    "to the left"),
            ( 0.9f,  4.9f, float.NaN,  20f, CT_HintKind.Forward, "ahead"),
            (-0.7f, -4.4f, float.NaN,  20f, CT_HintKind.Back,    "behind"),
            ( 2.7f, -2.0f, float.NaN,  20f, CT_HintKind.Right,   "right and behind, right larger"),
            (-1.6f,  2.9f, float.NaN,  20f, CT_HintKind.Forward, "left and ahead, ahead larger"),
            ( 6.7f,  8.9f, float.NaN,  20f, CT_HintKind.Forward, "far, past ghostAppear"),
            ( 2.1f,  0.0f, float.NaN,  20f, CT_HintKind.Right,   "just outside twice foundRadius"),
            (-3.3f,  0.4f, float.NaN,  80f, CT_HintKind.Left,    "to the left, looking almost straight down"),
            ( 0.4f, -3.3f, float.NaN, -50f, CT_HintKind.Back,    "behind, looking up"),
            ( 1.33f, 1.1f, float.NaN,  20f, CT_HintKind.Almost,  "within twice foundRadius"),
            (-0.44f,-1.67f, float.NaN, 20f, CT_HintKind.Almost,  "within twice foundRadius, behind"),
            // 2026-12-10, position-only scoring: on the spot is Found whatever the frame's heading. These four expected
            // TurnLeft, TurnRight, TurnLeft, TurnRight until then
            ( 0.44f, 0.22f,  3.3f,     20f, CT_HintKind.Found,   "on the spot, frame turned right of his heading"),
            (-0.33f, 0.44f, -2.5f,     20f, CT_HintKind.Found,   "on the spot, frame turned left of his heading"),
            ( 0.1f, -0.3f,   8f,       20f, CT_HintKind.Found,   "on the spot, frame turned far right"),
            ( 0.3f,  0.1f,  -9f,       20f, CT_HintKind.Found,   "on the spot, frame turned far left"),
            ( 0.22f, 0.11f,  0f,       20f, CT_HintKind.Found,   "on the spot, facing his way"),
            ( 0f,    0f,     0.4f,     20f, CT_HintKind.Found,   "exactly on it, a little off his heading"),
        };
        static readonly float[] HintHeadings = { 0f, 90f, 180f, 270f };

        static void InputBindings()
        {
            string plant = CT_FrameCarry.PlantBinding;
            Check(plant == "<XRController>{RightHand}/primaryButton", $"A plants the frame: {plant}");
            Check(!plant.Contains("secondaryButton") && !plant.Contains("{LeftHand}"),
                "planting is bound to neither B or Y (secondaryButton: Ask Vincent) nor X (the left primaryButton: talk to players)");
            Check(SpeechToProxy.ButtonKey == "B", $"asking Vincent is still on B: \"Hold {SpeechToProxy.ButtonKey} to ask Vincent\"");
            Check(CT_FrameQuest.LineHoldToLook.Contains("trigger") && CT_FrameQuest.LinePlantOrPutDown.Contains("{A}") && !CT_FrameQuest.LinePlantOrPutDown.Contains("{B}"),
                $"the hints name the inputs: \"{CT_FrameQuest.LineHoldToLook}\", \"{CT_FrameQuest.LinePlantOrPutDown}\"");
            // the let-go fix (2026-12-09): letting go plants the frame, so the hints lead with it and keep A second, and
            // the first hint in a hand (A) already names the plant, not only C after a look
            string c = CT_FrameQuest.LinePlantOrPutDown, a = CT_FrameQuest.TextFor(CT_FrameHint.ReadyToLook).line;
            Check(c.StartsWith("Let go") && c.IndexOf("{A}", StringComparison.Ordinal) > 0 && !c.Contains("put it down"),
                $"C leads with letting go and names A second, and no longer calls the let-go \"put it down\": \"{c}\"");
            Check(a == CT_FrameQuest.LineHoldToLook && a.Contains("trigger") && !a.Contains("{") && a.IndexOf("let go", StringComparison.OrdinalIgnoreCase) < 0,
                $"A, the first hint in a hand, names the trigger only: the plant is C's (2026-12-10; since 12-09 it named the trigger, then letting go, then A): \"{a}\"");
            // the plate splits a line at its one button and rebuilds it with a space either side: none may sit at the start
            var withKey = new[] { c, a }.Where(t => t.Contains("{")).ToList();
            Check(withKey.Count > 0 && withKey.All(t => { int o = t.IndexOf('{'); return o > 0 && t[o - 1] == ' '; }),
                $"each button comes after words, a space before it (2026-12-10: C ends with its button; until then none could sit at either end): {string.Join(" | ", withKey)}");
            var lines = new[] { CT_FrameHint.ReadyToLook, CT_FrameHint.Looking, CT_FrameHint.Looked, CT_FrameHint.PlantedRight, CT_FrameHint.PlantedWrong, CT_FrameHint.Refused }.Select(CT_FrameQuest.TextFor).ToList();
            Check(lines.All(t => !string.IsNullOrEmpty(t.title) && !string.IsNullOrEmpty(t.line) && !t.title.Contains('\n') && !t.line.Contains('\n')
                                 && t.line.Count(ch => ch == '{') <= 1),
                "every hint is one title and one line, never more rows (and at most one button in a circle)");
        }

        /// <summary>The hint texts before commit 13, but D, which gains the way on (Charlyne's Finish plate) after its own
        /// line; and since the let-go fix (2026-12-09) A, which names the plant too (LineLookOrPlant, was LineHoldToLook
        /// alone), C, whose text now leads with letting go (the same constant, new words), and F, new: a refused let-go
        /// says E's words. Since the coffee ending (2026-12-09) G, new: a Finish that waits for the coffee (CT_Coffee) is
        /// answered on the plate; its title by why (CT_FrameQuest.TextFor with the wait; CT_CoffeeCheck). Since the task
        /// guidance (2026-12-10) each title names its step (B, C and D new titles, H new: the task before the frame is
        /// taken) and E says which test failed: its text here is the spot's, its heading's in CT_GuidanceCheck.</summary>
        static readonly Dictionary<CT_FrameHint, (string, string)> HintTexts = new Dictionary<CT_FrameHint, (string, string)>
        {
            [CT_FrameHint.None] = (null, null),
            [CT_FrameHint.Untaken] = (CT_FrameQuest.TitleTask, CT_FrameQuest.LineTakeFrame),
            [CT_FrameHint.ReadyToLook] = (CT_FrameQuest.TitleFind, "Hold the trigger to look through."),
            [CT_FrameHint.Looking] = (CT_FrameQuest.TitleLook, CT_FrameQuest.LineRelease),
            [CT_FrameHint.Looked] = (CT_FrameQuest.TitleStand, CT_FrameQuest.LinePlantOrPutDown),
            [CT_FrameHint.PlantedRight] = (CT_FrameQuest.TitleFound, CT_FrameQuest.LinePullOut + " · " + CT_FrameQuest.LineMoveOn),
            [CT_FrameHint.PlantedWrong] = (CT_FrameQuest.TitleWrong, CT_FrameQuest.LineWalkOn),
            [CT_FrameHint.Refused] = (CT_FrameQuest.TitleNotHere, CT_FrameQuest.LineTryAgain),
            [CT_FrameHint.FinishWaits] = (CT_FrameQuest.TitleCupFirst, CT_FrameQuest.LineThenHeAsks),
        };

        /// <summary>Commit 13: the way on is in state D only, and no other state changed (but for the let-go fix's A, C and F).</summary>
        static void HintMoveOn()
        {
            var all = (CT_FrameHint[])Enum.GetValues(typeof(CT_FrameHint));
            var changed = all.Where(h => !HintTexts.ContainsKey(h) || CT_FrameQuest.TextFor(h) != HintTexts[h]).ToArray();
            Check(all.Length == HintTexts.Count && changed.Length == 0,
                $"NO OTHER STATE CHANGED: none as before, A, C and F as the let-go fix made them, G as the coffee made it, A, B, C, D, E and H as the task guidance and its demo copy made them (2026-12-10); D is \"{CT_FrameQuest.TextFor(CT_FrameHint.PlantedRight).line}\"" +
                (changed.Length > 0 ? $" (differs: {string.Join(", ", changed)})" : ""));
            bool Has(CT_FrameHint h) { var (t, l) = CT_FrameQuest.TextFor(h); return (t != null && t.Contains(CT_FrameQuest.LineMoveOn)) || (l != null && l.Contains(CT_FrameQuest.LineMoveOn)); }
            var with = all.Where(Has).ToArray();
            Check(with.Length == 1 && with[0] == CT_FrameHint.PlantedRight, $"THE WAY ON IS IN STATE D ONLY: in {(with.Length > 0 ? string.Join(", ", with) : "no state")}");
        }

        static void Check(bool ok, string what) { log.Add((ok ? "PASS " : "FAIL ") + what); if (ok) passed++; else failures++; }
        static void Skip(string what) => log.Add("SKIP " + what);

        public static int Run(string path)
        {
            log = new List<string>(); passed = failures = 0;
            try
            {
                Prefab();
                Numbers();
                InputBindings();
                HintMoveOn();
                SharedFiles();
                InScene(null, null);          // the layout as it is (rigScale 1 / worldScale 1.125 since #237)
                InScene(0.8f, 0.9f);          // the scale it had before #237: nothing may be baked
                PlantedHeading(null, null);
                PlantedHeading(0.8f, 0.9f);
                Magnet(null, null);
                Magnet(0.8f, 0.9f);
                ParchmentPrefab();
                ParchmentInScene(null, null);
                ParchmentInScene(0.8f, 0.9f);
                NightSkyPrefab();
                NightSkyInScene(null, null);
                NightSkyInScene(0.8f, 0.9f);
                OtherScene();
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);   // drop the scene unsaved
                log.Add($"RESULT: {passed} passed, {failures} failed");
                File.WriteAllLines(path, log);
            }
            return failures;
        }

        static void Prefab()
        {
            var carry = Resources.Load<CT_FrameCarry>(CT_FrameBootstrap.PrefabName);
            Check(carry != null, $"the prefab resolves: Resources/{CT_FrameBootstrap.PrefabName}");
            if (carry == null) return;
            var root = carry.transform;
            Check(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(carry.gameObject) == 0
                  && root.GetComponentsInChildren<Transform>(true).All(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) == 0), "no missing scripts in the prefab");
            Check(carry.GetComponent<XRGrabInteractable>() != null && carry.GetComponent<CT_PerspectiveFrame>() != null && carry.plantAnchor != null,
                "it has its grab, its window logic and its plant anchor");
            Check(root.localScale == Vector3.one, $"the prefab is built at scale 1 (player metres): {root.localScale}");

            // the opening, twice: the gap the bars' colliders leave, and the quads in it
            var bars = root.GetComponentsInChildren<BoxCollider>(true).Where(b => b.name.StartsWith("Bar_")).ToDictionary(b => b.name, b => InRoot(root, b));
            if (bars.Count == 4)
            {
                float w = bars["Bar_Right"].min.x - bars["Bar_Left"].max.x, h = bars["Bar_Top"].min.y - bars["Bar_Bottom"].max.y;
                Check(Mathf.Abs(w - 0.24f) < Mm && Mathf.Abs(h - 0.32f) < Mm, $"the opening between the bars is 24 x 32 cm at rigScale 1: {w * 100f:F2} x {h * 100f:F2} cm");
            }
            else Check(false, $"four bar colliders (Bar_Top, Bar_Bottom, Bar_Left, Bar_Right): found {bars.Count}");
            var overlay = root.Find("Window/Overlay"); var wires = root.Find("Window/Wires");
            Check(overlay != null && wires != null, "the opening has its two quads: Window/Overlay and Window/Wires");
            if (overlay == null || wires == null) return;
            foreach (var q in new[] { overlay, wires })
                Check(Mathf.Abs(q.lossyScale.x - 0.24f) < Mm && Mathf.Abs(q.lossyScale.y - 0.32f) < Mm, $"{q.name} fills the opening, 24 x 32 cm: {q.lossyScale.x * 100f:F2} x {q.lossyScale.y * 100f:F2} cm");
            Check(root.GetComponentsInChildren<Collider>(true).All(c => !InRoot(root, c).Intersects(new Bounds(Vector3.zero, new Vector3(0.23f, 0.31f, 0.001f)))), "no collider across the opening");
            Model(root, carry);

            var om = overlay.GetComponent<Renderer>().sharedMaterial; var wm = wires.GetComponent<Renderer>().sharedMaterial;
            Check(om != null && om.shader != null && om.shader.name == "InnerFrame/CafeTerrace/FrameWindow", $"the overlay has its material: {(om != null ? om.name + ", " + om.shader.name : "none")}");
            Check(wm != null && wm.mainTexture != null, $"the wires have their material and texture: {(wm != null ? wm.name : "none")}");
            if (om == null || wm == null) return;
            var picture = om.GetTexture("_BaseMap");
            Check(picture != null, $"the overlay's picture is assigned: {(picture != null ? $"{picture.name} {picture.width} x {picture.height}" : "none")}");
            Check(carry.GetComponent<CT_PerspectiveFrame>().overlay == overlay.GetComponent<Renderer>(), "the window logic drives that overlay");
            // order: the picture first, the wires over it; both after the opaque scene, neither writing depth
            Check(om.renderQueue >= 3000 && wm.renderQueue > om.renderQueue, $"the quads are drawn in order, picture then wires: queues {om.renderQueue} then {wm.renderQueue}");
            Check(overlay.localPosition.z < wires.localPosition.z + 1e-6f && Mathf.Abs(overlay.localPosition.z) <= 0.016f && Mathf.Abs(wires.localPosition.z) <= 0.016f,
                $"both quads sit inside the frame's depth, the picture on the holder's side: z {overlay.localPosition.z:F3} and {wires.localPosition.z:F3}");
            Check(wm.GetFloat("_ZWrite") == 0f && wm.GetFloat("_Cull") == 0f, "the wires do not write depth and show from both sides");
        }

        static void Numbers()
        {
            var carry = Resources.Load<CT_FrameCarry>(CT_FrameBootstrap.PrefabName);
            var f = carry != null ? carry.GetComponent<CT_PerspectiveFrame>() : null;
            if (f == null) { Check(false, "the tolerances: no CT_PerspectiveFrame on the prefab"); return; }
            Check(f.foundRadius >= 0.2f && f.foundRadius <= 1f, $"foundRadius is a step or less, not a point: {f.foundRadius} player m");
            Check(f.foundRadius < f.ghostHalf && f.ghostHalf < f.ghostAppear && f.ghostAppear <= 20f, $"foundRadius < ghostHalf < ghostAppear <= 20: {f.foundRadius}, {f.ghostHalf}, {f.ghostAppear}");
            Check(f.foundYawDegrees >= 3f && f.foundYawDegrees <= 45f && f.yawFalloffDegrees > f.foundYawDegrees && f.yawFalloffDegrees <= 180f,
                $"foundYawDegrees between 3 and 45, the falloff beyond it: {f.foundYawDegrees}, {f.yawFalloffDegrees}");
            Check(f.yawFloor >= 0f && f.yawFloor < 1f && f.maxAlpha >= 0.5f && f.maxAlpha <= 1f && f.alphaPerSecond > 0f && f.leaveMargin >= 0f && f.leaveMargin < f.foundRadius && f.leaveYawMargin >= 0f,
                $"the feel numbers are in range: yawFloor {f.yawFloor}, maxAlpha {f.maxAlpha}, alphaPerSecond {f.alphaPerSecond}, margins {f.leaveMargin} m and {f.leaveYawMargin} degrees");
            float S(float d, float y) => CT_PerspectiveFrame.Scoring(d, y, f.ghostAppear, f.ghostHalf, f.foundRadius, f.foundYawDegrees, f.yawFalloffDegrees, f.yawFloor);
            Check(S(f.ghostAppear, 0f) == 0f && Mathf.Abs(S(f.ghostHalf, 0f) - 0.5f) < 1e-4f && S(f.foundRadius, 0f) == 1f && S(0f, f.foundYawDegrees) == 1f,
                "the score is 0 at ghostAppear, 0.5 at ghostHalf, 1 at foundRadius and within foundYawDegrees");
            bool monotone = true; float last = 2f;
            for (float d = 0f; d <= f.ghostAppear + 1f; d += 0.05f) { float s = S(d, 0f); monotone &= s <= last + 1e-6f && s >= 0f && s <= 1f; last = s; }
            last = 2f;
            for (float y = 0f; y <= 180f; y += 1f) { float s = S(0f, y); monotone &= s <= last + 1e-6f && s >= 0f && s <= 1f; last = s; }
            Check(monotone, "the score never rises with distance or with turning away, and stays within 0 to 1");
        }

        static void SharedFiles()
        {
            string branch = Git("rev-parse --abbrev-ref HEAD");
            if (branch == null) { Skip("no shared file modified: git did not run here"); return; }
            if (!Branches.Contains(branch)) { Skip($"no shared file modified: asked only on {string.Join(", ", Branches)}; this is {branch}"); return; }
            string against = Git("merge-base origin/main HEAD");
            if (against == null) { Skip("no shared file modified: no origin/main to compare with"); return; }
            string changed = Git("-c core.quotepath=false diff --name-only " + against), untracked = Git("-c core.quotepath=false ls-files --others --exclude-standard");
            if (changed == null || untracked == null) { Skip("no shared file modified: git diff did not run"); return; }
            var files = (changed + "\n" + untracked).Split('\n').Select(s => s.Trim()).Where(s => s.Length > 0).Distinct().ToList();
            var shared = files.Where(p => Shared.Any(n => Path.GetFileName(p) == n || Path.GetFileName(p) == n + ".meta")).ToList();
            var outside = files.Where(p => !p.StartsWith("Assets/CafeTerrace/") && p != "docs/ASSETS.md").ToList();
            Check(shared.Count == 0, $"no shared file modified since origin/main ({string.Join(", ", Shared)}), {files.Count} file(s) changed{(shared.Count > 0 ? ": " + string.Join(", ", shared) : "")}");
            Check(outside.Count == 0, $"nothing changed outside Assets/CafeTerrace/ and docs/ASSETS.md{(outside.Count > 0 ? ": " + string.Join(", ", outside) : "")}");
        }

        /// <summary>The frame in the scene as built, at the layout's own scale or at another one (a copy of the layout in
        /// memory; nothing is saved): spawned by its bootstrap, taken, carried, planted wrong, planted right.</summary>
        /// <summary>The Cafe as built, at the layout's own scale or at another one (a copy of the layout in memory).</summary>
        static CT_Bootstrap OpenCafe(float? rigScale, float? worldScale)
        {
            EditorSceneManager.OpenScene(CT_Setup.ScenePath, OpenSceneMode.Single);
            var cafe = UnityEngine.Object.FindAnyObjectByType<CT_Bootstrap>();
            if (cafe == null) { Check(false, "the scene has its CT_Bootstrap"); return null; }
            if (rigScale.HasValue)
            {
                cafe.layout = UnityEngine.Object.Instantiate(cafe.layout);
                cafe.layout.rigScale = rigScale.Value; cafe.layout.worldScale = worldScale.Value;
            }
            cafe.BuildWorld();
            typeof(CT_Bootstrap).GetMethod("MeetVincent", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(cafe, null);
            Physics.SyncTransforms();
            return cafe;
        }

        /// <summary>
        /// The heading the frame STANDS at once planted, by both ways of planting (A, and letting go of the grip), held at
        /// five headings either side of his on his spot, at both scales. PlantedCorrect scores the heading the frame was
        /// HELD at a moment before the plant (CT_PerspectiveFrame.OnPlanted: Found decides), not the one it then stands at,
        /// so no other row here would see a frame planted at another heading: in run 2026-12-09-cafe-frame-orientation a
        /// mutant that planted every frame at its rest's heading (107.5 degrees) still scored right at -10, 0 and +10.
        /// Hence three rows per heading: A keeps the held heading; letting go keeps it too and is scored as A is; and a
        /// plant scored right stands within foundYawDegrees (+ leaveYawMargin) of his heading.
        /// </summary>
        static void PlantedHeading(float? rigScale, float? worldScale)
        {
            var cafe = OpenCafe(rigScale, worldScale);
            if (cafe == null) return;
            float m = cafe.layout.rigScale;
            string at = $"[rigScale {m}, worldScale {cafe.layout.worldScale}] PLANTED HEADING: ";
            var boot = new GameObject(nameof(CT_FrameBootstrap)).AddComponent<CT_FrameBootstrap>();
            var carry = boot.Spawn(cafe);
            Check(carry != null && boot.Window != null, at + "the bootstrap stands the frame");
            if (carry == null || boot.Window == null) return;
            var w = boot.Window; w.AutoStep = false;
            if (boot.Quest != null) boot.Quest.AutoStep = false;
            var head = new GameObject("CT_CheckHead").transform; w.Head = head;
            Quaternion heading = cafe.PainterPose.rotation;
            float hisYaw = heading.eulerAngles.y, tolerance = w.foundYawDegrees + w.leaveYawMargin;
            head.SetPositionAndRotation(cafe.PainterPose.position + Vector3.up * 1.6f * m, heading);
            // in a hand on his spot, turned `turned` from his heading (tilted as a hand holds it), a moment for Found
            void HoldTurned(float turned)
            {
                carry.transform.SetPositionAndRotation(head.position + heading * Quaternion.Euler(0f, turned, 0f) * new Vector3(0f, -0.1f, 0.45f) * m, heading * Quaternion.Euler(10f, turned, 4f));
                for (int k = 0; k < 30; k++) w.Step(1f / 60f);
            }
            float Yaw() => CT_FrameCarry.Yaw(carry.transform.forward, 0f);
            float OffHis() => Mathf.Abs(Mathf.DeltaAngle(Yaw(), hisYaw));
            int scoredRight = 0, plants = 0;
            foreach (float turned in new[] { -30f, -10f, 0f, 10f, 30f })
            {
                string held = $"held {turned:+0;-0;0} degrees from his heading on his spot";
                // A
                carry.Take(); HoldTurned(turned);
                float before = Yaw();
                bool planted = carry.TryPlant();
                float after = Yaw(), offA = OffHis(); bool rightA = planted && w.PlantedCorrect;
                Check(planted && Mathf.Abs(Mathf.DeltaAngle(before, after)) < 1f,
                    at + $"{held}, planted with A: it stands at the held heading within 1 degree (held {before:F2}, stands {after:F2}, diff {Mathf.DeltaAngle(before, after):F2})");
                if (planted) { plants++; if (rightA) scoredRight++; }
                // 2026-12-10: it was "a plant scored right stands within 14 degrees of his heading" (the heading was scored)
                for (int k = 0; k < Mathf.CeilToInt((w.settleSeconds + 0.3f) * 60f); k++) carry.Step(1f / 60f);
                Check(rightA && !carry.Settling && OffHis() < 1f,
                    at + $"{held}, planted with A: scored right (position only), and it then settles to his heading ({offA:F2} off at the plant, {OffHis():F2} after {w.settleSeconds} s)");
                // the grip let go instead, from the same hold
                carry.Take(); HoldTurned(turned);
                before = Yaw();
                carry.LetGo();
                after = Yaw();   // at the let-go itself, before any step: a right plant then settles (2026-12-10; it was read 90 steps later)
                bool plantedAtLetGo = carry.Planted;
                for (int k = 0; k < 90; k++) carry.Step(1f / 60f);   // longer than a glide back to its rest (returnSeconds), and than the settle
                float offLetGo = OffHis(); bool rightLetGo = carry.Planted && w.PlantedCorrect;
                Check(plantedAtLetGo && carry.Planted && !carry.Returning && Mathf.Abs(Mathf.DeltaAngle(before, after)) < 1f,
                    at + $"{held}, the grip let go: at the let-go it stands at the held heading within 1 degree, and it is not on its way back (held {before:F2}, stands {after:F2}, diff {Mathf.DeltaAngle(before, after):F2}; planted {carry.Planted}, at rest {carry.AtRest})");
                Check(carry.Planted && rightLetGo == rightA,
                    at + $"{held}, the grip let go: scored as A is from the same hold ({(rightLetGo ? "right" : "wrong")}; A: {(rightA ? "right" : "wrong")})");
                if (carry.Planted) { plants++; if (rightLetGo) scoredRight++; }
                Check(rightLetGo && !carry.Settling && offLetGo < 1f,
                    at + $"{held}, let go: scored right (position only), and it has settled to his heading ({offLetGo:F2} off; it was \"a plant scored right stands within {tolerance} degrees\")");
            }
            // 2026-12-10, position only: all of them are right. It was "the five headings give plants scored right and wrong"
            Check(plants == 10 && scoredRight == plants, at + $"on his spot every heading plants right: {scoredRight} right of {plants}");
        }

        /// <summary>
        /// THE MAGNET (2026-12-10): the visitor's head 1.6 m to the side of his spot, outside PlantRadius (1 m), so only the
        /// frame's own place can make a plant right. Planted 0.9 m from the found pose, turned 40 degrees off his heading
        /// (let go) or held backwards, 180 degrees (A): right, and it glides onto the found pose (place and heading) in
        /// settleSeconds. Planted 1.1 m from it: wrong, and it stays where it was put at the heading it was held at
        /// (Fix A: a wrong plant is never moved).
        /// </summary>
        static void Magnet(float? rigScale, float? worldScale)
        {
            var cafe = OpenCafe(rigScale, worldScale);
            if (cafe == null) return;
            float m = cafe.layout.rigScale;
            string at = $"[rigScale {m}, worldScale {cafe.layout.worldScale}] MAGNET: ";
            var boot = new GameObject(nameof(CT_FrameBootstrap)).AddComponent<CT_FrameBootstrap>();
            var carry = boot.Spawn(cafe);
            Check(carry != null && boot.Window != null, at + "the bootstrap stands the frame");
            if (carry == null || boot.Window == null) return;
            var w = boot.Window; w.AutoStep = false;
            if (boot.Quest != null) boot.Quest.AutoStep = false;
            var head = new GameObject("CT_CheckHead").transform; w.Head = head;
            Quaternion heading = cafe.PainterPose.rotation;
            float hisYaw = heading.eulerAngles.y;
            head.SetPositionAndRotation(cafe.PainterPose.position + heading * Vector3.right * 1.6f * m + Vector3.up * 1.6f * m, heading);
            Check(w.FoundPose(out var found), at + "there is a found pose");
            float Yaw() => CT_FrameCarry.Yaw(carry.transform.forward, 0f);
            // in a hand, its origin `aside` player metres to the side of the found pose, turned `turned` degrees off his heading
            void HoldBeside(float aside, float turned)
            {
                carry.transform.SetPositionAndRotation(found.position + heading * Vector3.right * aside * m + Vector3.up * 0.3f * m, heading * Quaternion.Euler(10f, turned, 4f));
                for (int k = 0; k < 30; k++) w.Step(1f / 60f);
            }
            // WHICH WAY TO GO, before any plant (a right plant resolves the task, and then no way is given). His spot is
            // 1.6 m to the head's left while it faces his heading, and to its right once it turns round: the plate's line
            // says so, from the face, not the world
            var quest = boot.Quest;
            Check(CT_FrameQuest.Way(new Vector2(-1.6f, 0.2f)) == "Go left, a step or two" && CT_FrameQuest.Way(new Vector2(0.3f, 3f)) == "Go forward, a few steps"
                  && CT_FrameQuest.Way(new Vector2(0f, -6f)) == "Go back, further" && CT_FrameQuest.Way(new Vector2(0.6f, 0.6f)) == null,
                at + $"WAY: left 1.6 \"{CT_FrameQuest.Way(new Vector2(-1.6f, 0.2f))}\", ahead 3 \"{CT_FrameQuest.Way(new Vector2(0.3f, 3f))}\", behind 6 \"{CT_FrameQuest.Way(new Vector2(0f, -6f))}\", 0.85 m away nothing");
            if (quest != null)
            {
                carry.Take(); HoldBeside(0f, 0f);
                for (int k = 0; k < 10; k++) quest.Step(1f / 60f);
                string facing = quest.HintLine;
                head.rotation = heading * Quaternion.Euler(0f, 180f, 0f);
                for (int k = 0; k < 10; k++) quest.Step(1f / 60f);
                string turnedRound = quest.HintLine;
                head.rotation = heading;
                Check(facing != null && facing.EndsWith(" · Go left, a step or two") && turnedRound != null && turnedRound.EndsWith(" · Go right, a step or two") && !quest.Resolved,
                    at + $"WAY on the plate, frame in a hand, his spot 1.6 m away: facing his way \"{facing}\"; turned round \"{turnedRound}\"");
            }
            else Skip(at + "WAY on the plate: no quest");
            int glide = Mathf.CeilToInt((w.settleSeconds + 0.1f) * 60f);
            bool Plant(bool withA) { if (withA) return carry.TryPlant(); carry.LetGo(); return carry.Planted; }
            foreach (bool byA in new[] { false, true })
            {
                string how = byA ? "planted with A" : "the grip let go";
                float turned = byA ? 180f : 40f;
                const float R = CT_PerspectiveFrame.PlantRadius;
                // inside
                carry.Take(); HoldBeside(R - 0.1f, turned);
                bool outOfDisc = w.Distance > R && w.State != CT_FrameState.Found;
                bool planted = Plant(byA);
                bool right = planted && w.PlantedCorrect && w.PlantedNearFoundPose, gliding = carry.Settling;
                for (int k = 0; k < glide; k++) carry.Step(1f / 60f);
                float off = Flat(carry.transform.position - found.position) / m, offYaw = Mathf.Abs(Mathf.DeltaAngle(Yaw(), hisYaw));
                Check(outOfDisc && right && gliding && !carry.Settling && off < 0.002f && offYaw < 0.5f,
                    at + $"head {w.Distance:F2} player m from his spot, frame {R - 0.1f:F2} m beside the found pose turned {turned} degrees, {how}: right (near {w.PlantedNearFoundPose}), it glides ({gliding}) and after {w.settleSeconds} s stands on the found pose ({off * 1000f:F1} mm, {offYaw:F2} degrees off)");
                // outside
                carry.Take(); HoldBeside(R + 0.1f, turned);
                float heldYaw = Yaw();
                planted = Plant(byA);
                Vector3 where = carry.transform.position;
                bool wrong = planted && !w.PlantedCorrect && !w.PlantedNearFoundPose && !carry.Settling;
                for (int k = 0; k < glide; k++) carry.Step(1f / 60f);
                float moved = (carry.transform.position - where).magnitude / m, turnedBy = Mathf.Abs(Mathf.DeltaAngle(Yaw(), heldYaw));
                Check(wrong && carry.Planted && !carry.Returning && moved < 1e-4f && turnedBy < 1f,
                    at + $"frame {R + 0.1f:F2} m beside the found pose, head {w.Distance:F2} m from his spot, {how}: wrong, and it stays where it was put at the held heading (moved {moved * 1000f:F2} mm, {turnedBy:F2} degrees off the held heading)");
            }
        }

        static void InScene(float? rigScale, float? worldScale)
        {
            var cafe = OpenCafe(rigScale, worldScale);
            if (cafe == null) return;
            float m = cafe.layout.rigScale;
            string at = $"[rigScale {m}, worldScale {cafe.layout.worldScale}] ";

            var boot = new GameObject(nameof(CT_FrameBootstrap)).AddComponent<CT_FrameBootstrap>();
            var carry = boot.Spawn(cafe);
            Check(carry != null && boot.Window != null && boot.Quest != null, at + "the bootstrap stands the frame, with its window logic and its steps");
            if (carry == null || boot.Window == null || boot.Quest == null) return;
            var w = boot.Window; var quest = boot.Quest;
            w.AutoStep = false; quest.AutoStep = false;
            var entered = new List<CT_FrameStep>(); quest.StepEntered += (s, _) => entered.Add(s);
            int found = 0, lost = 0, right = 0, wrong = 0;
            w.OnFound.AddListener(() => found++); w.OnLostFound.AddListener(() => lost++);
            w.OnPlantedCorrect.AddListener(() => right++); w.OnPlantedWrong.AddListener(() => wrong++);

            Check(Mathf.Abs(carry.transform.lossyScale.x - m) < 1e-4f, at + $"the frame is scaled by the layout's rigScale: {carry.transform.lossyScale.x:F3}");
            var quad = carry.transform.Find("Window/Wires");
            Check(Mathf.Abs(quad.lossyScale.x - 0.24f * m) < Mm && Mathf.Abs(quad.lossyScale.y - 0.32f * m) < Mm, at + $"the opening is 24 x 32 cm in player metres: {quad.lossyScale.x / m * 100f:F2} x {quad.lossyScale.y / m * 100f:F2} cm");
            Check(Mathf.Abs(carry.plantAnchor.position.y) < 0.02f * m, at + $"at rest its spikes are on the ground: {carry.plantAnchor.position.y:F3}");
            Physics.SyncTransforms();
            var vincent = cafe.Vincent != null ? cafe.Vincent.GetComponentInChildren<CapsuleCollider>() : null;
            if (vincent != null)
                Check(!carry.GetComponentsInChildren<Collider>().Any(c => Physics.ComputePenetration(c, c.transform.position, c.transform.rotation, vincent, vincent.transform.position, vincent.transform.rotation, out _, out _)),
                    at + "at rest it does not stand in Vincent");
            else Skip(at + "the frame clear of Vincent: no capsule on him in edit mode");
            float restToSpot = Flat(carry.transform.position - cafe.PainterPose.position) / m;
            Check(restToSpot > w.foundRadius + 0.3f, at + $"its rest is not the answer: {restToSpot:F2} player m from the painter's spot");

            var ui = quest.UI;
            for (int k = 0; k < 60; k++) quest.Step(1f / 60f);
            Check(quest.State == CT_FrameStep.TakeTheFrame && quest.LastLine == CT_FrameQuest.LineTake, at + "the steps start at \"Take the frame\" with Vincent's first line");
            Check(quest.Hint == CT_FrameHint.Untaken && quest.HintTitle == CT_FrameQuest.TitleTask && quest.HintLine == CT_FrameQuest.LineTakeFrame && ui != null && ui.HintVisible,
                at + "NOT IN A HAND, NOT PLANTED (untaken): the task (H), since 2026-12-10; it was no hint");
            var head = new GameObject("CT_CheckHead").transform; w.Head = head;
            Quaternion heading = cafe.PainterPose.rotation; Vector3 spot = cafe.PainterPose.position, eyeUp = Vector3.up * 1.6f * m;
            // the head there and the frame in its hand, turned `turned` from his heading; no time passes
            void Place(Vector3 headOnGround, float turned)
            {
                head.position = headOnGround + eyeUp;
                carry.transform.SetPositionAndRotation(head.position + heading * Quaternion.Euler(0f, turned, 0f) * new Vector3(0f, -0.1f, 0.45f) * m, heading * Quaternion.Euler(10f, turned, 4f));
            }
            void Hold(Vector3 headOnGround, float turned)
            {
                Place(headOnGround, turned);
                for (int k = 0; k < 60; k++) { w.Step(1f / 60f); quest.Step(1f / 60f); }
            }
            // the trigger, through XRI's own events on the frame's grab: what the holding hand sends
            var grab = carry.GetComponent<XRGrabInteractable>();
            void Press() => grab.activated.Invoke(new ActivateEventArgs());
            void Release() => grab.deactivated.Invoke(new DeactivateEventArgs());
            for (int k = 0; k < 30; k++) { w.Step(1f / 60f); quest.Step(1f / 60f); }
            Press();
            Check(!w.Looking, at + "the trigger does nothing to a frame nobody holds");
            Check(w.State == CT_FrameState.Stowed && w.OverlayAlpha == 0f && !w.overlay.enabled, at + "untaken, it is Stowed and shows no picture");

            carry.Take();
            Hold(spot + heading * Vector3.back * (w.ghostAppear + 1f) * m, 0f);
            Check(w.State == CT_FrameState.Carried && w.OverlayAlpha == 0f, at + $"taken, beyond ghostAppear: Carried, no picture ({w.Distance:F2} player m)");
            Check(quest.State == CT_FrameStep.FindThePainting && quest.HintTitle == CT_FrameQuest.TitleFind && quest.LastLine == CT_FrameQuest.LineFind, at + "taking it moves the steps to \"Find where the painting is\"");
            Press();
            Hold(spot + heading * Vector3.back * w.ghostHalf * m, 0f);
            Check(w.Looking && w.State == CT_FrameState.Warm && Mathf.Abs(w.Score - 0.5f) < 0.01f && Mathf.Abs(w.OverlayAlpha - 0.5f * w.maxAlpha) < 0.01f, at + $"at ghostHalf, looking: Warm, score {w.Score:F3}, alpha {w.OverlayAlpha:F3}");
            Check(Mathf.Abs(w.Distance - w.ghostHalf) < 0.01f, at + $"the distance is in player metres whatever the scale: {w.Distance:F3}");
            bool planted = carry.TryPlant();
            Check(planted && w.State == CT_FrameState.Planted && !w.PlantedCorrect && wrong == 1 && right == 0, at + $"planted in the wrong place it still plants, and raises OnPlantedWrong (wrong {wrong}, right {right})");
            Check(!w.Looking && w.OverlayAlpha == 0f && !w.overlay.enabled, at + "planting ends the look: no picture");
            Check(Mathf.Abs(carry.plantAnchor.position.y) < 0.02f * m && Vector3.Angle(carry.transform.up, Vector3.up) < 0.1f, at + "planted, it stands upright with its spikes on the ground");
            for (int k = 0; k < 5; k++) quest.Step(1f / 60f);
            // 2026-12-10: it was LastLine == LinePlantedWrong. The ghost now comes at the first wrong plant, and his line
            // names the way, from the face (his spot 2.5 m ahead)
            Check(quest.State == CT_FrameStep.FindThePainting && quest.LastLine == CT_FrameQuest.LineGhost + " Go forward, a few steps." && quest.Ghost != null,
                at + $"the steps stay where they are; Vincent has one line for it, with the way: \"{quest.LastLine}\"");

            carry.Take();
            Press();
            Hold(spot + heading * Vector3.right * (w.foundRadius - 0.02f) * m, 0f);
            Check(w.State == CT_FrameState.Found && found == 1, at + $"just inside foundRadius, facing his way: Found ({w.Distance:F2} player m, {w.YawError:F1} degrees)");
            Hold(spot + heading * Vector3.right * (w.foundRadius + w.leaveMargin + 0.03f) * m, 0f);
            Check(w.State == CT_FrameState.Warm && lost == 1, at + $"just outside it: Warm again, OnLostFound ({w.Distance:F2} player m)");
            Hold(spot, w.foundYawDegrees + w.leaveYawMargin + 3f);
            Check(w.State == CT_FrameState.Found && w.Score < 1f && w.Score > 0f, at + $"on the spot but turned {w.YawError:F0} degrees: Found, position only (2026-12-10; it was Warm), score {w.Score:F2}");
            Hold(spot, 0f);
            Check(w.State == CT_FrameState.Found && found == 2 && w.OverlayAlpha == 1f && w.EdgeStrength == 1f, at + $"on the spot, facing his way, looking: Found, full alpha {w.OverlayAlpha:F2}, gold edge {w.EdgeStrength:F0}");
            planted = carry.TryPlant();
            for (int k = 0; k < 5; k++) { w.Step(1f / 60f); quest.Step(1f / 60f); }
            Check(planted && w.PlantedCorrect && right == 1 && wrong == 1 && lost == 1, at + $"planted there: OnPlantedCorrect once, no OnLostFound for it (right {right}, wrong {wrong}, lost {lost})");
            // planted right, as tall as it stands, it must not stand in Vincent or his easel (both beside the spot)
            Physics.SyncTransforms();
            var frameColliders = carry.GetComponentsInChildren<BoxCollider>().Where(c => c.enabled && !c.isTrigger).ToArray();
            if (vincent != null)
                Check(!frameColliders.Any(c => Physics.ComputePenetration(c, c.transform.position, c.transform.rotation, vincent, vincent.transform.position, vincent.transform.rotation, out _, out _)),
                    at + $"planted right, it does not stand in Vincent (his capsule {Flat(vincent.transform.TransformPoint(vincent.center) - carry.transform.position) / m:F2} player m away, centre to centre)");
            else Skip(at + "planted right, clear of Vincent: no capsule on him");
            var easel = cafe.Vincent != null ? cafe.Vincent.transform.Find("VG_Easel") : null;
            var easelParts = easel != null ? easel.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled).ToArray() : new Renderer[0];
            if (frameColliders.Length == 0) Check(false, at + "planted right, the frame has solid colliders to measure against the easel");
            else if (easelParts.Length > 0)
            {
                var eb = easelParts[0].bounds; foreach (var part in easelParts.Skip(1)) eb.Encapsulate(part.bounds);
                float gap = frameColliders.Min(c => Gap(c.bounds, eb)) / m;
                Check(gap > 0.05f, at + $"planted right, it is clear of the easel's bounds: {gap * 100f:F1} cm (player) between their boxes");
            }
            else Skip(at + "planted right, clear of the easel: no easel renderer under Vincent");
            Check(quest.State == CT_FrameStep.NightWithoutBlack && quest.Hint == CT_FrameHint.PlantedRight && quest.LastLine == CT_FrameQuest.LinePlantedRight, at + "and the steps end at \"A night without black\"");
            Check(entered.SequenceEqual(new[] { CT_FrameStep.FindThePainting, CT_FrameStep.NightWithoutBlack }), at + $"the steps were entered in order, each once: {string.Join(", ", entered)}");
            Check(quest.LinesGiven == 4 && CT_FrameQuest.PlaceholderLines.Length == 6,
                at + $"four lines given to Vincent by the steps in all: {quest.LinesGiven}; six placeholder lines with the parchment's offer (given by the bootstrap) and the ghost's (five before 2026-12-10)");

            // ---- looking: the picture only while the trigger is held; one chime per arrival ----
            var sounds = boot.Sounds; var voice = boot.Voice;
            Check(sounds != null && voice != null, at + "the bootstrap adds the chime and Vincent's voice channel");
            if (sounds == null || voice == null) return;
            voice.AutoStep = false;
            Vector3 away = spot + heading * Vector3.back * 1.5f * m;
            carry.Take();
            int chimes0 = w.ChimeCount, played0 = sounds.ChimesPlayed;
            string Now() => $" [{w.State}, looking {w.Looking}, alpha {w.OverlayAlpha:F2}, edge {w.EdgeStrength:F0}, chimes +{w.ChimeCount - chimes0}]";
            Hold(spot, 0f);
            Check(w.State == CT_FrameState.Found && !w.Looking && w.OverlayAlpha == 0f && !w.overlay.enabled && w.EdgeStrength == 0f && w.ChimeCount == chimes0,
                at + "on the found place, not looking: no picture, no gold edge, no chime" + Now());
            Press(); Hold(spot, 0f);
            Check(w.overlay.enabled && w.OverlayAlpha == 1f && w.EdgeStrength == 1f && w.ChimeCount == chimes0 + 1, at + "starting to look there: the full picture, the gold edge, one chime" + Now());
            Hold(spot, 0f); Hold(spot, 0f);
            Check(w.ChimeCount == chimes0 + 1, at + "two more seconds there, looking: still one chime (not one per frame)" + Now());
            Release();
            Check(!w.Looking && w.OverlayAlpha == 0f && !w.overlay.enabled && w.EdgeStrength == 0f, at + "letting go of the trigger hides the picture at once, before the next frame" + Now());
            Press(); Hold(spot, 0f); Release(); Press(); Hold(spot, 0f);
            Check(w.ChimeCount == chimes0 + 1, at + "looking again and again without leaving: no new chime (one per arrival, not per press)" + Now());
            Hold(away, 0f);
            Check(w.State == CT_FrameState.Warm && w.overlay.enabled && w.EdgeStrength == 0f && w.OverlayAlpha <= w.maxAlpha + 1e-4f && w.OverlayAlpha > 0f,
                at + $"leaving while looking: Warm, a weaker picture ({w.OverlayAlpha:F2}), no gold" + Now());
            Hold(spot, 0f);
            Check(w.ChimeCount == chimes0 + 2, at + "coming back while looking: a second chime" + Now());
            Release(); Hold(away, 0f); Hold(spot, 0f);
            Check(w.ChimeCount == chimes0 + 2 && !w.overlay.enabled, at + "coming back without looking: no chime, no picture" + Now());
            Press(); w.Step(1f / 60f);
            Check(w.ChimeCount == chimes0 + 3, at + "then looking: that arrival's chime" + Now());
            Check(sounds.ChimesPlayed - played0 == w.ChimeCount - chimes0, at + $"every chime reached CT_FrameSounds ({sounds.ChimesPlayed - played0})");
            Release();

            // ---- the hint table: the visitor's own left and right, at four headings ----
            float r = w.foundRadius, yawUnit = w.foundYawDegrees, vincentYaw = cafe.VincentPose.rotation.eulerAngles.y, hisYaw = heading.eulerAngles.y;
            var rows = new List<(int c, float heading, Vector3 head, float headYaw, bool found, float turnBy, CT_HintKind? got)>();
            foreach (float yaw in HintHeadings)
            {
                var wrongHere = new List<string>();
                for (int c = 0; c < HintCases.Length; c++)
                {
                    var hc = HintCases[c];
                    var face = Quaternion.Euler(0f, yaw, 0f);
                    Vector3 ground = spot - face * new Vector3(hc.x * r, 0f, hc.y * r) * m;
                    head.SetPositionAndRotation(ground + eyeUp, Quaternion.Euler(hc.pitch, yaw, 0f));
                    float frameYaw = float.IsNaN(hc.turn) ? yaw : heading.eulerAngles.y + hc.turn * yawUnit;
                    var turnedTo = Quaternion.Euler(0f, frameYaw, 0f);
                    carry.transform.SetPositionAndRotation(head.position + turnedTo * new Vector3(0f, -0.1f, 0.45f) * m, turnedTo * Quaternion.Euler(10f, 0f, 0f));
                    Press();
                    for (int k = 0; k < 10; k++) w.Step(1f / 60f);
                    int asked = voice.HintsAsked;
                    Release();
                    CT_HintKind? got = voice.HintsAsked == asked + 1 ? voice.LastHintKind : null;
                    rows.Add((c, yaw, head.position, CT_FrameHints.HeadYaw(head), w.WithinTolerance, w.TurnBy, got));
                    if (got != hc.expected) wrongHere.Add($"{hc.what}: {(got.HasValue ? got.Value.ToString() : "no hint")}, expected {hc.expected}");
                }
                Check(wrongHere.Count == 0, at + $"hints facing {yaw} degrees: {HintCases.Length - wrongHere.Count} of {HintCases.Length} right{(wrongHere.Count > 0 ? ": " + string.Join("; ", wrongHere) : "")}");
            }
            CT_HintKind Pure(Vector2 v, (int c, float heading, Vector3 head, float headYaw, bool found, float turnBy, CT_HintKind? got) row) =>
                CT_FrameHints.Classify(v, row.found, row.turnBy, r, yawUnit);
            bool IsTurn(CT_HintKind k) => k == CT_HintKind.TurnLeft || k == CT_HintKind.TurnRight;
            Check(rows.All(x => x.got == Pure(CT_FrameHints.SpotFromHead(x.head, x.headYaw, spot, m), x)), at + "the frame's hints match CT_FrameHints' own maths on every row");
            // four likely mistakes in where to go, run on the same rows: the table must catch each. Until 2026-12-10 there
            // were two more, in which way to turn ("turn sign reversed", "turn of the face, not the frame"), with a row
            // that the reversed sign got every turn row wrong: since position-only scoring the frame gives no turn hint
            // (on the spot is Found), so the table has no turn rows left to catch them with. CT_FrameHints.Classify's
            // turn branch is still there, reached by nothing in the scene
            var mistakes = new (string name, Func<(int c, float heading, Vector3 head, float headYaw, bool found, float turnBy, CT_HintKind? got), CT_HintKind> kindOf)[]
            {
                ("world axes", x => Pure(CT_FrameHints.SpotFromHead(x.head, 0f, spot, m), x)),
                ($"Vincent's left and right (his heading, {vincentYaw:F1} degrees)", x => Pure(CT_FrameHints.SpotFromHead(x.head, vincentYaw, spot, m), x)),
                ("turned-the-wrong-way (+yaw)", x => Pure(CT_FrameHints.SpotFromHead(x.head, -x.headYaw, spot, m), x)),
                ("vector reversed (head minus spot)", x => Pure(CT_FrameHints.SpotFromHead(spot, x.headYaw, x.head, m), x)),
            };
            int turnRows = rows.Count(x => IsTurn(HintCases[x.c].expected));
            Check(turnRows == 0 && rows.All(x => !x.got.HasValue || !IsTurn(x.got.Value)), at + $"position only: the frame gives no turn hint at any heading, and the table expects none (2026-12-10; it had {4 * HintHeadings.Length} turn rows): {turnRows}");
            foreach (var (name, kindOf) in mistakes)
            {
                var caught = rows.Where(x => kindOf(x) != HintCases[x.c].expected).ToList();
                var byHeading = HintHeadings.Select(h => $"{h}: {caught.Count(x => x.heading == h)}");
                Check(caught.Count > 0, at + $"the table catches the {name} mistake: {caught.Count} of {rows.Count} rows wrong (by heading {string.Join(", ", byHeading)})");
                foreach (float h in HintHeadings)
                    log.Add($"INFO {at}{name}, facing {h}: passes {string.Join(" | ", rows.Where(x => x.heading == h && !caught.Contains(x)).Select(x => HintCases[x.c].what))}");
            }


            // ---- planted: from the found place the picture shows by itself, no trigger; one chime, at a right plant ----
            void Stand(Vector3 headOnGround, float faceYaw)
            {
                head.SetPositionAndRotation(headOnGround + eyeUp, Quaternion.Euler(20f, faceYaw, 0f));
                for (int k = 0; k < 60; k++) w.Step(1f / 60f);
            }
            string Seen() => $" [{w.State}, viewing {w.ViewingPlanted}, {w.Distance:F2} player m, face {w.HeadYawError:F1} degrees off his heading, alpha {w.OverlayAlpha:F2}, edge {w.EdgeStrength:F2}, chimes +{w.ChimeCount - chimes0}]";
            if (!carry.Held) carry.Take();
            head.rotation = Quaternion.Euler(20f, hisYaw, 0f);
            Hold(spot, 0f);
            chimes0 = w.ChimeCount; played0 = sounds.ChimesPlayed;
            Check(w.State == CT_FrameState.Found && !w.Looking && !w.overlay.enabled, at + "held on the found place, not looking: no picture" + Seen());
            planted = carry.TryPlant();
            Check(planted && w.PlantedCorrect && w.ChimeCount == chimes0 + 1 && sounds.ChimesPlayed == played0 + 1, at + "planted there with A, no trigger: one chime, at the plant" + Seen());
            Stand(spot, hisYaw);
            Check(w.PlantedCorrect && w.ViewingPlanted && w.overlay.enabled && w.OverlayAlpha == 1f && w.EdgeStrength == 1f && !w.Looking && !carry.Held,
                at + "PLANTED RIGHT, THE VISITOR IN THE DISC facing his way: the full picture and the gold edge, though nobody holds it or the trigger" + Seen());
            Stand(away, hisYaw);
            // 2026-12-10 (Cici, the payoff not conditional): it was "PLANTED, THE VISITOR OUTSIDE THE DISC: no picture"
            Check(w.ViewingPlanted && !w.LookingThroughPlanted && w.overlay.enabled && w.OverlayAlpha == 1f && w.EdgeStrength == 1f, at + "PLANTED RIGHT, THE VISITOR OUTSIDE THE DISC: the picture stays (not looking through it, for his hint)" + Seen());
            Stand(spot + heading * Vector3.right * (w.foundRadius - 0.02f) * m, hisYaw);
            Check(w.ViewingPlanted && w.overlay.enabled && w.OverlayAlpha == 1f, at + "planted, the visitor just inside foundRadius: the picture" + Seen());
            Stand(spot + heading * Vector3.right * (w.foundRadius + w.leaveMargin + 0.03f) * m, hisYaw);
            Check(w.ViewingPlanted && !w.LookingThroughPlanted && w.overlay.enabled, at + "planted, just outside it: the picture stays (it was \"gone\")" + Seen());
            Stand(spot, hisYaw + w.foundYawDegrees + w.leaveYawMargin + 3f);
            Check(w.ViewingPlanted && !w.LookingThroughPlanted && w.overlay.enabled, at + "planted, on the spot but the face turned away from his heading: the picture stays (it was \"no picture\")" + Seen());
            Stand(spot, hisYaw - w.foundYawDegrees + 2f);
            Check(w.ViewingPlanted && w.overlay.enabled, at + "on the spot, the face a little off his heading but within foundYawDegrees: the picture" + Seen());
            Stand(away, hisYaw); Stand(spot, hisYaw); Stand(away, hisYaw); Stand(spot, hisYaw);
            Check(w.ViewingPlanted && w.ChimeCount == chimes0 + 1 && sounds.ChimesPlayed == played0 + 1, at + "coming back to look, again and again: the picture each time, no more chimes" + Seen());
            Press();
            Check(!w.Looking && w.ViewingPlanted, at + "the trigger does nothing to the planted frame, and the picture needs none" + Seen());
            Release();
            carry.Take(); w.Step(1f / 60f);
            Check(carry.Held && !w.ViewingPlanted && !w.overlay.enabled, at + "pulled out again, not looking: no picture (in a hand it needs the trigger)" + Seen());
            Press(); Hold(spot, 0f);
            Check(w.Looking && w.OverlayAlpha == 1f && w.ChimeCount == chimes0 + 2, at + "looking from the found place again: that arrival's chime" + Seen());
            planted = carry.TryPlant();
            Check(planted && w.ViewingPlanted && w.overlay.enabled && w.OverlayAlpha == 1f && w.EdgeStrength == 1f, at + "planted while looking from there: the picture stays, no blink off and back" + Seen());
            Check(w.ChimeCount == chimes0 + 3 && w.LastChime == CT_ChimeKind.Plant, at + "a second after arriving, the plant has its own chime: two moments, two chimes" + Seen());
            Release();
            carry.Take();
            Hold(spot + heading * Vector3.forward * 1.6f * m, 0f);   // 1.6 m: 1.0 was wrong until PlantRadius (1 m), 2026-12-10
            planted = carry.TryPlant();
            Stand(spot, hisYaw);
            Check(planted && !w.PlantedCorrect && !w.ViewingPlanted && !w.overlay.enabled && w.OverlayAlpha == 0f && w.EdgeStrength == 0f && w.ChimeCount == chimes0 + 3,
                at + "PLANTED WRONG (a metre too far), THE VISITOR IN THE DISC facing his way: no picture, no gold edge, no chime" + Seen());
            Stand(spot + heading * Vector3.right * 0.1f * m, hisYaw - 3f);
            Check(!w.ViewingPlanted && !w.overlay.enabled, at + "planted wrong, anywhere in the disc: still nothing" + Seen());

            // ---- one chime for one moment: arriving while looking and pressing A at once sound once, as the plant ----
            void Arrive(int extraFrames, float frameSeconds, out int sounded, out int heard, out int takenOver)
            {
                carry.Take(); Release();
                Hold(away, 0f); Press(); Hold(away, 0f);   // looking, not there yet
                int c0 = w.ChimeCount, s0 = sounds.ChimesPlayed, t0 = w.ArrivalChimesTakenOver;
                Place(spot, 0f);
                w.Step(frameSeconds);                       // this frame it arrives: the arrival chime
                for (int k = 0; k < extraFrames; k++) w.Step(frameSeconds);
                carry.TryPlant();                           // and A, in that same frame (extraFrames 0) or later
                sounded = w.ChimeCount - c0; heard = sounds.ChimesPlayed - s0; takenOver = w.ArrivalChimesTakenOver - t0;
                Release();
            }
            Arrive(0, 1f / 72f, out int sounded, out int heard, out int taken);
            Check(sounded == 1 && heard == 1 && taken == 1 && w.PlantedCorrect && w.LastChime == CT_ChimeKind.Plant,
                at + $"THE SAME FRAME, TWO SOURCES (arriving while looking, and A): one chime plays, and it is the plant's (sounded {sounded}, played {heard}, arrival taken over {taken}, last {w.LastChime})");
            Arrive(3, 1f / 72f, out sounded, out heard, out taken);
            Check(sounded == 1 && heard == 1 && taken == 1 && w.LastChime == CT_ChimeKind.Plant,
                at + $"A in the third frame after arriving (0.04 s at 72 Hz): still one chime, the plant's (sounded {sounded}, played {heard})");
            Arrive(36, 1f / 72f, out sounded, out heard, out taken);
            Check(sounded == 2 && heard == 2 && taken == 0 && w.LastChime == CT_ChimeKind.Plant,
                at + $"A half a second after arriving: two moments, two chimes (sounded {sounded}, played {heard}); {CT_PerspectiveFrame.SameMomentSeconds} s is the same moment");
            Check(sounds.ChimesPlayed - played0 == w.ChimeCount - chimes0, at + $"every chime that sounded reached CT_FrameSounds, and no other ({sounds.ChimesPlayed - played0})");

            // ---- the hint: one title (the goal), one line (the action), from the frame and the hand ----
            void Tick(float seconds) { for (int k = 0, n = Mathf.RoundToInt(seconds * 60f); k < n; k++) { w.Step(1f / 60f); quest.Step(1f / 60f); } }
            var plate = ui.LayoutRoot.GetComponentsInChildren<VG_Hint>(true).FirstOrDefault();
            Check(plate != null && ui.settings != null && ui.settings.name == CT_FrameQuest.DialogueSettingsName,
                at + $"the hint is the shared dialogue UI's (VG_Hint), with the Cafe's settings: {(ui.settings != null ? ui.settings.name : "none")}");
            if (plate == null) return;
            Text Part(string name) => plate.transform.Find(name)?.GetComponent<Text>();
            Text titleText = Part("Title"), before = Part("Line"), after = Part("LineAfter"), extra = Part("Instruction"), letter = Part("Key/Letter");
            var key = plate.transform.Find("Key");
            bool Active(Component c) => c != null && c.gameObject.activeSelf;
            // what the plate shows, read back from its own texts: the title row, and the line with its button in braces
            (string title, string line, int rows) OnPlate() => (Active(titleText) ? titleText.text : null,
                (before.text + (Active(key) && letter != null ? $" {{{letter.text}}} {after.text}" : "")).TrimEnd(),   // a button at the line's end (C, 2026-12-10) leaves nothing after it
                (Active(titleText) ? 1 : 0) + 1 + (Active(extra) ? extra.text.Split('\n').Length : 0));
            var plateRect = plate.transform.Find("Plate") as RectTransform ?? (RectTransform)plate.transform;
            // seen from the eye looking through the opening (90 degrees): the plate is above it, never over it, in view,
            // its lower edge at the settings' distance (the size it is designed for)
            void ExpectAboveTheFrame(string what)
            {
                var opening = w.overlay.transform;
                var eye = new GameObject("check eye").AddComponent<Camera>();
                eye.transform.SetPositionAndRotation(head.position, Quaternion.LookRotation(opening.position - head.position, Vector3.up));
                eye.fieldOfView = 90f; eye.aspect = 1f;
                Rect Seen(Vector3[] c)
                {
                    var v = c.Select(p => eye.WorldToViewportPoint(p)).ToArray();
                    return v.Any(p => p.z <= 0f) ? new Rect(-9f, -9f, 0f, 0f) : Rect.MinMaxRect(v.Min(p => p.x), v.Min(p => p.y), v.Max(p => p.x), v.Max(p => p.y));
                }
                var pc = new Vector3[4]; plateRect.GetWorldCorners(pc);
                Rect p = Seen(pc), o = Seen(new[] { opening.TransformPoint(-0.5f, -0.5f, 0f), opening.TransformPoint(0.5f, -0.5f, 0f), opening.TransformPoint(0.5f, 0.5f, 0f), opening.TransformPoint(-0.5f, 0.5f, 0f) });
                float lower = Vector3.Distance(head.position, (pc[0] + pc[3]) * 0.5f);
                UnityEngine.Object.DestroyImmediate(eye.gameObject);
                Check(p.width > 0f && p.yMin >= o.yMax && !p.Overlaps(o) && p.xMin >= 0f && p.xMax <= 1f && p.yMax <= 1f && Mathf.Abs(lower - ui.settings.distance) < 0.01f,
                    at + $"{what}: the plate above the opening, not over it: plate y {p.yMin:F2}-{p.yMax:F2} x {p.xMin:F2}-{p.xMax:F2}, opening y {o.yMin:F2}-{o.yMax:F2} " +
                         $"(of a 90-degree view through it); its lower edge {lower:F2} m from the eye (settings {ui.settings.distance})");
            }
            // Since the coffee ending (2026-12-09) the objective resolves: once the steps have reached "A night without
            // black", A, B and C show TitleFound over their own lines (CT_FrameQuest.TextFor with `resolved`). These rows
            // run after the right plant, so there they expect that title; written out here, not read from TextFor
            (string, string) Expected(CT_FrameHint kind)
            {
                var (rt, rl) = HintTexts[kind];
                bool abc = kind == CT_FrameHint.ReadyToLook || kind == CT_FrameHint.Looking || kind == CT_FrameHint.Looked;
                return (quest.State == CT_FrameStep.NightWithoutBlack && abc ? CT_FrameQuest.TitleFound : rt, rl);
            }
            void ExpectHint(CT_FrameHint kind, string what)
            {
                Tick(1f);
                var (t, l) = Expected(kind);
                var (st, sl, rows) = OnPlate();
                Check(quest.Hint == kind && ui.HintVisible && st == t && sl == l && rows == 2 && ui.HintTitle == t && ui.HintLine == l,
                    at + $"{what}: \"{st}\" / \"{sl}\" ({rows} rows, visible {ui.HintVisible})");
                bool wayOn = (st != null && st.Contains(CT_FrameQuest.LineMoveOn)) || (sl != null && sl.Contains(CT_FrameQuest.LineMoveOn));
                Check(wayOn == (kind == CT_FrameHint.PlantedRight) && (st, sl) == Expected(kind),
                    at + $"{what}: as drawn, the way on (Charlyne's Finish plate) is {(wayOn ? "" : "not ")}on the plate (only in D), and the plate shows this state's recorded text (HintTexts{(t != HintTexts[kind].Item1 ? ", the goal found: " + t : "")}){(kind == CT_FrameHint.PlantedRight ? ", with the way on" : "")}");
                ExpectAboveTheFrame(what.Split(':')[0]);
            }
            void ExpectNoHint(string what)
            {
                Tick(1f);
                Check(quest.Hint == CT_FrameHint.None && !ui.HintVisible && quest.HintLine == null, at + $"{what}: no hint (visible {ui.HintVisible})");
            }
            Check(new[] { false, true }.All(held => new[] { false, true }.All(look => new[] { false, true }.All(seen => CT_FrameQuest.HintFor(held, true, false, look, seen) == CT_FrameHint.PlantedWrong)))
                  && CT_FrameQuest.TextFor(CT_FrameHint.PlantedWrong) == (CT_FrameQuest.TitleWrong, CT_FrameQuest.LineWalkOn),
                at + $"planted wrong is E whatever the hand and the trigger: \"{CT_FrameQuest.TitleWrong}\" / \"{CT_FrameQuest.LineWalkOn}\"");
            carry.Take(); Hold(spot + heading * Vector3.forward * 1.6f * m, 0f);   // 1.6 m: 1.0 was wrong until PlantRadius (1 m), 2026-12-10
            Check(carry.TryPlant() && !w.PlantedCorrect, at + "planted a metre too far, for the hint");
            ExpectHint(CT_FrameHint.PlantedWrong, "E. NOT IN A HAND, PLANTED WRONG: not left blank");
            Stand(spot, hisYaw);
            ExpectHint(CT_FrameHint.PlantedWrong, "E. planted wrong, the visitor stepped back onto the spot: still E");
            carry.Take(); Hold(away, 0f);
            ExpectHint(CT_FrameHint.ReadyToLook, "A. in a hand, not looked through since it was taken");
            string titleA = ui.HintTitle;
            Press();
            ExpectHint(CT_FrameHint.Looking, "B. the trigger held");
            Check(ui.HintTitle == titleA, at + $"B keeps A's title: \"{ui.HintTitle}\"");
            Release();
            ExpectHint(CT_FrameHint.Looked, "C. in a hand, looked through, the trigger let go");
            Press(); Tick(0.2f); Release();
            ExpectHint(CT_FrameHint.Looked, "C again after another look (not A, it has been looked through)");
            // Until the let-go fix (2026-12-09) this row was "NOT IN A HAND (let go, going back to its rest), NOT PLANTED:
            // no hint": letting go sent the frame back, by design. It now plants the frame where it is (here, away from
            // his spot: planted wrong), so the hint is E. "No hint" is still asked: untaken (above), and once a refused
            // let-go's F has run out (below)
            carry.LetGo();
            Check(carry.Planted && !carry.Returning && !w.PlantedCorrect, at + "LET GO in a hand away from his spot: it stands there, planted wrong, not on its way back");
            ExpectHint(CT_FrameHint.PlantedWrong, "E. LET GO AWAY FROM HIS SPOT: planted wrong, not left blank");
            // ---- F: a let-go where there is no ground within reach below the frame is refused; the frame goes back to
            // its rest, and the plate says so (E's words) for refusedHintSeconds, never silently ----
            carry.Take(); Hold(away, 0f);
            int refused0 = carry.PlantsRefused, refusedEvents = 0;
            carry.PlantRefused += CountRefusal;
            void CountRefusal() => refusedEvents++;
            Vector3 noGround = spot + Vector3.up * 12f * m;   // above the square: nothing within plantReach below the spikes
            carry.transform.position = noGround;
            bool fromA = carry.TryPlant();
            Tick(0.5f);
            Check(!fromA && carry.Held && carry.PlantsRefused == refused0 + 1 && refusedEvents == 1 && quest.Hint == CT_FrameHint.ReadyToLook && !quest.ShowingRefusal,
                at + $"A where there is no ground within reach: refused (PlantRefused raised once), the frame stays in the hand and its hint stays A ({quest.Hint})");
            carry.transform.position = noGround;
            carry.LetGo();
            Check(!carry.Planted && carry.Returning && carry.PlantsRefused == refused0 + 2 && refusedEvents == 2,
                at + "LET GO where there is no ground within reach: refused (PlantRefused raised), the frame goes back to its rest");
            for (int k = 0; k < 600 && carry.Returning; k++) carry.Step(1f / 60f);
            Check(carry.AtRest && Vector3.Distance(carry.transform.position, carry.Rest.position) < 1e-4f, at + "and it is back at its rest");
            Tick(0.5f);
            var (refusedTitle, refusedLine, refusedRows) = OnPlate();
            Check(quest.Hint == CT_FrameHint.Refused && ui.HintVisible && (refusedTitle, refusedLine) == (CT_FrameQuest.TitleNotHere, CT_FrameQuest.LineTryAgain) && refusedRows == 2,
                at + $"F. A REFUSED LET-GO IS NOT SILENT: \"{refusedTitle}\" / \"{refusedLine}\" ({refusedRows} rows; E's words, the same plate)");
            Tick(quest.refusedHintSeconds);
            ExpectNoHint($"F has run out after {quest.refusedHintSeconds} s, the frame at its rest");
            carry.Take(); carry.transform.position = noGround; carry.LetGo();
            for (int k = 0; k < 600 && carry.Returning; k++) carry.Step(1f / 60f);
            Tick(0.5f);
            bool showing = quest.Hint == CT_FrameHint.Refused;
            carry.Take(); Hold(away, 0f);
            Check(showing && quest.Hint == CT_FrameHint.ReadyToLook && !quest.ShowingRefusal, at + "F again after another refused let-go, and taking the frame ends it at once: A");
            carry.PlantRefused -= CountRefusal;
            Check(refusedEvents == 3, at + $"every refusal raised PlantRefused once: {refusedEvents} for 3");
            carry.LetGo();
            ExpectHint(CT_FrameHint.PlantedWrong, "let go away from his spot again: E");
            carry.Take(); Hold(away, 0f);
            ExpectHint(CT_FrameHint.ReadyToLook, "taken again: A again (the look counts since it was taken)");
            Press(); Hold(spot, 0f); Release(); Tick(0.1f);
            Check(w.State == CT_FrameState.Found && quest.Hint == CT_FrameHint.Looked, at + "on the found place, let go of the trigger: C (plant it here)");
            planted = carry.TryPlant();
            ExpectHint(CT_FrameHint.PlantedRight, "D. planted right");
            Stand(away, hisYaw); Tick(0.5f);
            ExpectHint(CT_FrameHint.PlantedRight, "D. planted right, the visitor away from the spot: still D");
            float lineToTitle = ui.settings.lineCap / ui.settings.titleCap;
            // as drawn: the font sizes the plate's own texts were given, within the one point of rounding to a whole size
            Check(Active(titleText) && Mathf.Abs(lineToTitle - CT_FrameSetup.LineToTitle) < 0.001f && Mathf.Abs(before.fontSize - titleText.fontSize * CT_FrameSetup.LineToTitle) <= 1f,
                at + $"the line is {CT_FrameSetup.LineToTitle:P0} of the title, as drawn: font size {before.fontSize} under {titleText.fontSize} ({before.fontSize / (float)titleText.fontSize:P1}); " +
                $"the settings' caps {ui.settings.lineCap:F4} / {ui.settings.titleCap:F4} degrees ({lineToTitle:P1})");
            carry.Take(); Hold(away, 0f);
            ExpectHint(CT_FrameHint.ReadyToLook, "pulled out again: A");
            Release();

            // ---- Vincent's own hint ("Hold (B) to ask Vincent"): away while the frame is in a hand or looked through planted
            // right, back within a second when neither. His caption's UI is a stand-in from the same prefab, stepped as his
            // caption steps it: SetHint every frame, then Step; this scene's quest after it, as LateUpdate comes after Update ----
            var shared = Resources.Load<VanGoghCaption>("VG_Caption");
            var his = shared != null && shared.dialogue != null ? UnityEngine.Object.Instantiate(shared.dialogue) : null;
            Check(his != null, at + "a stand-in for Vincent's caption UI (Resources/VG_Caption's dialogue)");
            if (his == null) return;
            his.name = "CT_CheckVincentPanel"; his.autoStep = false; his.RespectSubtitlePreference = true;   // as his caption sets it
            string hisLine = "Hold {B} to ask Vincent";
            quest.VincentPanel = his;
            void Both(float seconds)
            {
                for (int k = 0, n = Mathf.Max(1, Mathf.RoundToInt(seconds * 60f)); k < n; k++)
                { w.Step(1f / 60f); his.SetHint("", hisLine); his.Step(1f / 60f); quest.Step(1f / 60f); }
            }
            carry.LetGo(); Both(1f);
            var hisGroup = his.LayoutRoot.GetComponentInChildren<VG_Hint>(true).GetComponentInParent<CanvasGroup>(true);
            float Back()   // seconds until his hint is fully back (alpha 1), at most two
            {
                for (int k = 1; k <= 120; k++) { Both(1f / 60f); if (his.HintVisible && hisGroup.alpha >= 0.99f) return k / 60f; }
                return float.PositiveInfinity;
            }
            // the let-go above (2026-12-09 on) leaves the frame standing where it was let go, away from his spot: not in a
            // hand and nothing to look through. This row asked "!Planted" while a let-go sent it back; what it is about is
            // the hand and the planted view, which is what KeepVincentsHint reads
            Check(!carry.Held && !w.ViewingPlanted && his.HintVisible && !quest.VincentHintPutAway, at + "VINCENT'S HINT, the frame not in a hand (let go: it stands away from his spot): his hint shows");
            carry.Take(); Hold(away, 0f); Both(1f / 60f);
            Check(!his.HintVisible && his.HintDismissed && quest.VincentHintPutAway && ui.HintVisible && quest.Hint == CT_FrameHint.ReadyToLook,
                at + "taken (A): his hint is put away; ours shows");
            Press(); Both(0.5f);
            Check(!his.HintVisible && ui.HintVisible && quest.Hint == CT_FrameHint.Looking, at + "the trigger held (B): his hint still away; ours shows");
            Release(); Both(0.5f);
            Check(!his.HintVisible && ui.HintVisible && quest.Hint == CT_FrameHint.Looked, at + "the trigger let go (C): still away; ours shows");
            his.Say("Vincent", "Look again, from where I stand.", null); Both(0.5f);
            Check(his.SpokenWordsVisible && !his.WordsDismissed && !his.HintVisible,
                at + "he speaks while his hint is away (his answer to a release): his words show, only the hint is put away, not the subtitles");
            his.Clear(); Both(0.5f);
            hisLine = "Listening…"; Both(0.5f);
            Check(!his.HintVisible, at + "his line changes while it is away (\"Listening…\", B held to ask him), which shows a hint again by itself: put away again");
            hisLine = "Hold {B} to ask Vincent"; Both(0.1f);
            carry.LetGo();
            float back = Back();
            Check(back <= 1f && !quest.VincentHintPutAway, at + $"let go: his hint is back within a second ({back:F2} s to full)");
            carry.Take(); Press(); Hold(spot, 0f); Release();
            planted = carry.TryPlant(); Stand(spot, hisYaw); Both(1f);
            Check(planted && w.PlantedCorrect && w.ViewingPlanted && !his.HintVisible && quest.VincentHintPutAway && quest.Hint == CT_FrameHint.PlantedRight && ui.HintVisible,
                at + "planted right and looked through from the spot (D): his hint stays away, so it is not snapped over the opening; ours shows");
            Stand(away, hisYaw);
            back = Back();
            Check(!w.LookingThroughPlanted && w.ViewingPlanted && back <= 1f, at + $"stepped off the spot, no longer looking through it (the picture stays): his hint is back within a second ({back:F2} s; it asked !ViewingPlanted)");
            carry.Take(); Hold(spot + heading * Vector3.forward * 1.6f * m, 0f);   // 1.6 m: 1.0 was wrong until PlantRadius (1 m), 2026-12-10
            planted = carry.TryPlant();
            back = Back();
            Check(planted && !w.PlantedCorrect && back <= 1f && quest.Hint == CT_FrameHint.PlantedWrong, at + $"planted wrong (E), nothing to look through: his hint is back within a second ({back:F2} s)");
            his.DismissHint();   // the visitor closes it themselves
            carry.Take(); Hold(away, 0f); Both(0.2f);
            carry.LetGo(); Both(1f);
            Check(his.HintDismissed && !his.HintVisible && !quest.VincentHintPutAway, at + "closed by the visitor before the frame was taken: not given back when it is let go");
            his.RestoreDismissed(); Both(1f);   // the player menu's "Show hidden panels"
            Check(his.HintVisible, at + "and \"Show hidden panels\" still gives it back");
            quest.VincentPanel = null; UnityEngine.Object.DestroyImmediate(his.gameObject);

            // ---- the cooldown, under a mash: a release every 0.1 s for 4 s ----
            var mash = new GameObject("CT_CheckVoice").AddComponent<CT_FrameVoice>();
            mash.AutoStep = false;
            var starts = new List<(string text, float at)>();
            mash.LineStarted += (t, c) => starts.Add((t, c));
            int mostWaiting = 0; string lastQueued = null; const float dt = 0.02f;
            for (int i = 0; i < 200; i++)
            {
                if (i % 5 == 0) mash.Hint((CT_HintKind)((i / 5) % 4));
                mash.Step(dt);
                mostWaiting = Math.Max(mostWaiting, mash.QueuedCount);
                if (mash.Queued != null) lastQueued = mash.Queued;
            }
            int duringMash = starts.Count;
            for (int i = 0; i < 400; i++) mash.Step(dt);
            var gaps = new List<float>();
            for (int j = 1; j < starts.Count; j++) gaps.Add(starts[j].at - (starts[j - 1].at + CT_FrameVoice.ReadingSeconds(starts[j - 1].text)));
            Check(mostWaiting <= 1, at + $"under the mash at most one line waits: {mostWaiting}");
            Check(gaps.All(g => g >= mash.cooldownSeconds - dt), at + $"no line starts while one plays, and {mash.cooldownSeconds} s of quiet between lines: gaps {string.Join(", ", gaps.Select(g => g.ToString("F2")))} s");
            Check(mash.HintsAsked == 40 && duringMash <= 2 && starts.Count == duringMash + 1 && starts.Last().text == lastQueued,
                at + $"40 releases in 4 s: {duringMash} line(s) during the mash, then only the newest waiting one ({starts.Count} in all)");
            Check(Enumerable.Range(1, starts.Count - 1).All(j => starts[j].text != starts[j - 1].text), at + "never the same words twice in a row");
            Check(!mash.Speaking && mash.QueuedCount == 0, at + "then quiet, nothing waiting");
            UnityEngine.Object.DestroyImmediate(mash.gameObject);
        }

        // ======== the parchment (CT_Parchment): the painting Vincent holds out at the first release ========

        /// <summary>Assets/ArtworkCici/Gallery/CafeTerraceAtNight.jpg, the Gallery's Café Terrace texture.</summary>
        const string GalleryPaintingGuid = "f722b5cb4545d4e789676a92ae275497";

        static void ParchmentPrefab()
        {
            var p = Resources.Load<CT_Parchment>(CT_FrameBootstrap.ParchmentName);
            Check(p != null, $"the parchment's prefab resolves: Resources/{CT_FrameBootstrap.ParchmentName}");
            if (p == null) return;
            var root = p.transform;
            Check(root.GetComponentsInChildren<Transform>(true).All(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) == 0), "the parchment: no missing scripts");
            var grab = p.GetComponent<XRGrabInteractable>(); var body = p.GetComponent<Rigidbody>();
            Check(grab != null && body != null && grab.movementType == XRBaseInteractable.MovementType.Kinematic && !grab.throwOnDetach && body.isKinematic && !body.useGravity
                  && grab.attachTransform != null && grab.attachTransform != root && grab.attachTransform.IsChildOf(root),
                "the parchment is taken as the frame is: kinematic, never thrown, held at its grip");
            Check(root.localScale == Vector3.one, $"the parchment's prefab is built at scale 1 (player metres): {root.localScale}");
            var picture = root.Find("Painting"); var board = root.Find("Board");
            Check(picture != null && board != null && p.board == board, "the parchment has its two quads, Painting and Board, and knows its board");
            if (picture == null || board == null) return;
            var importer = AssetImporter.GetAtPath(CT_FrameSetup.GalleryPaintingPath) as TextureImporter;
            int sw = 0, sh = 0;
            if (importer != null) importer.GetSourceTextureWidthAndHeight(out sw, out sh);
            float pw = picture.localScale.x, ph = picture.localScale.y, margin = CT_FrameSetup.ParchmentMargin;
            Check(sw > 0 && Mathf.Abs(pw - CT_FrameSetup.ParchmentWidth) < Mm && Mathf.Abs(ph / pw - sh / (float)sw) < 1e-3f,
                $"the picture is as wide as the frame's opening, its height from the original's own proportions ({sw} x {sh}): {pw * 100f:F1} x {ph * 100f:F2} cm");
            Check(Mathf.Abs(board.localScale.x - pw - 2f * margin) < Mm && Mathf.Abs(board.localScale.y - ph - 2f * margin) < Mm
                  && picture.localPosition.z < board.localPosition.z && Mathf.Abs(picture.localPosition.z - board.localPosition.z) < 0.005f,
                $"a plain margin of {margin * 100f:F1} cm round it, the picture on the holder's side of the board: board {board.localScale.x * 100f:F1} x {board.localScale.y * 100f:F2} cm");

            // the texture: the Gallery's own, through this scene's material, and so in the prefab's dependencies under Resources
            var pm = picture.GetComponent<Renderer>() != null ? picture.GetComponent<Renderer>().sharedMaterial : null;
            var bm = board.GetComponent<Renderer>() != null ? board.GetComponent<Renderer>().sharedMaterial : null;
            var texture = pm != null ? pm.GetTexture("_BaseMap") : null;
            string texturePath = texture != null ? AssetDatabase.GetAssetPath(texture) : "none";
            string prefabPath = AssetDatabase.GetAssetPath(p.gameObject);
            var dependencies = AssetDatabase.GetDependencies(prefabPath, true);
            Check(texturePath == CT_FrameSetup.GalleryPaintingPath && AssetDatabase.AssetPathToGUID(texturePath) == GalleryPaintingGuid
                  && dependencies.Contains(CT_FrameSetup.GalleryPaintingPath) && dependencies.Contains(CT_FrameSetup.ParchmentPaintingMaterialPath)
                  && prefabPath.StartsWith(CT_FrameAssets.Root + "/Resources/"),
                $"THE TEXTURE IS REACHABLE IN A BUILD: the picture's material references the Gallery's own texture ({texturePath}), which is among the " +
                $"dependencies of the prefab under Resources ({prefabPath}, {dependencies.Length} dependencies), loaded by Resources.Load");
            string source = File.ReadAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), CT_FrameAssets.Root + "/Scripts/CT_Parchment.cs"));
            Check(!source.Contains("AssetDatabase") && !source.Contains("UnityEditor") && !source.Contains("Resources.Load") && !source.Contains("CafeTerraceAtNight"),
                "the parchment's runtime code loads nothing itself (no AssetDatabase, no UnityEditor, no Resources.Load, no path): the picture comes through the material only");
            Check(bm != null && pm != null && bm.shader.name == "Universal Render Pipeline/Unlit" && pm.shader.name == "Universal Render Pipeline/Unlit"
                  && bm.GetTexture("_BaseMap") == null && bm.GetFloat("_Cull") == 0f
                  && AssetDatabase.GetAssetPath(bm) == CT_FrameSetup.ParchmentMaterialPath && AssetDatabase.GetAssetPath(pm) == CT_FrameSetup.ParchmentPaintingMaterialPath,
                $"the board is a plain colour, no texture, drawn from both sides; both are this scene's URP Unlit materials ({(bm != null ? bm.name : "none")}, {(pm != null ? pm.name : "none")})");
            var colliders = root.GetComponentsInChildren<Collider>(true);
            var box = colliders.Length == 1 ? colliders[0] as BoxCollider : null;
            Check(box != null && !box.isTrigger && Mathf.Abs(box.size.x - board.localScale.x) < Mm && Mathf.Abs(box.size.y - board.localScale.y) < Mm,
                $"one box collider, the board's size, solid as built: {colliders.Length} collider(s)");
        }

        /// <summary>The share of rays from the eye through a 12 x 16 grid over the opening (a quad: its transform) that
        /// meet the board (a rectangle: its four corners) anywhere in front of the eye. A measure apart from
        /// CT_Parchment.Covered, which the parchment plans its way back with.</summary>
        static float RayCover(Vector3 eye, Transform opening, Vector3[] b)
        {
            Vector3 c = (b[0] + b[2]) * 0.5f, ux = b[1] - b[0], uy = b[3] - b[0];
            float hx = ux.magnitude * 0.5f, hy = uy.magnitude * 0.5f;
            ux.Normalize(); uy.Normalize();
            var n = Vector3.Cross(ux, uy);
            float planeAt = Vector3.Dot(c - eye, n);
            const int nx = 12, ny = 16;
            int hit = 0;
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < ny; j++)
                {
                    var d = opening.TransformPoint((i + 0.5f) / nx - 0.5f, (j + 0.5f) / ny - 0.5f, 0f) - eye;
                    float den = Vector3.Dot(d, n);
                    if (Mathf.Abs(den) < 1e-12f) continue;
                    float t = planeAt / den;
                    if (t <= 0f) continue;
                    var q = eye + d * t - c;
                    if (Mathf.Abs(Vector3.Dot(q, ux)) <= hx && Mathf.Abs(Vector3.Dot(q, uy)) <= hy) hit++;
                }
            return hit / (float)(nx * ny);
        }

        /// <summary>The parchment in the scene as built, at the layout's own scale or at another one: held out at the
        /// first release, held, let go anywhere, the way back in the found state, and Vincent's hint with it in a hand.</summary>
        static void ParchmentInScene(float? rigScale, float? worldScale)
        {
            var cafe = OpenCafe(rigScale, worldScale);
            if (cafe == null) return;
            float m = cafe.layout.rigScale;
            string at = $"[rigScale {m}, worldScale {cafe.layout.worldScale}] ";
            var boot = new GameObject(nameof(CT_FrameBootstrap)).AddComponent<CT_FrameBootstrap>();
            var carry = boot.Spawn(cafe);
            var p = boot.Parchment;
            Check(carry != null && p != null && boot.Voice != null && boot.Quest != null, at + "the bootstrap brings the parchment with the frame");
            if (carry == null || p == null || boot.Voice == null || boot.Quest == null) return;
            var w = boot.Window; var quest = boot.Quest; var voice = boot.Voice;
            w.AutoStep = false; quest.AutoStep = false; voice.AutoStep = false; p.AutoStep = false;
            var head = new GameObject("CT_CheckHead").transform; w.Head = head;
            Quaternion heading = cafe.PainterPose.rotation;
            Vector3 spot = cafe.PainterPose.position, eyeUp = Vector3.up * 1.6f * m, away = spot + heading * Vector3.back * 1.5f * m;
            float hisYaw = heading.eulerAngles.y;
            var grab = carry.GetComponent<XRGrabInteractable>();
            void Press() => grab.activated.Invoke(new ActivateEventArgs());
            void Release() => grab.deactivated.Invoke(new DeactivateEventArgs());
            void Place(Vector3 headOnGround, float turned)
            {
                head.SetPositionAndRotation(headOnGround + eyeUp, Quaternion.Euler(20f, hisYaw + turned, 0f));
                carry.transform.SetPositionAndRotation(head.position + heading * Quaternion.Euler(0f, turned, 0f) * new Vector3(0f, -0.1f, 0.45f) * m, heading * Quaternion.Euler(10f, turned, 4f));
            }
            void Hold(Vector3 headOnGround, float turned) { Place(headOnGround, turned); for (int k = 0; k < 60; k++) { w.Step(1f / 60f); quest.Step(1f / 60f); } }
            void Stand(Vector3 headOnGround, float faceYaw) { head.SetPositionAndRotation(headOnGround + eyeUp, Quaternion.Euler(20f, faceYaw, 0f)); for (int k = 0; k < 60; k++) w.Step(1f / 60f); }
            void Talk(float seconds) { for (int k = 0, n = Mathf.RoundToInt(seconds * 60f); k < n; k++) { quest.Step(1f / 60f); voice.Step(1f / 60f); } }
            void Glide() { for (int k = 0; k < 1000 && p.Returning; k++) p.Step(1f / 72f); }
            void Settle() { for (int k = 0; k < 600 && carry.Returning; k++) carry.Step(1f / 60f); }
            Collider[] Of(Component thing) => thing.GetComponentsInChildren<Collider>(true);
            // XRI's near grab (SphereInteractionCaster: radius 0.1, triggers ignored), at the thing's grip
            bool Near(Component thing) =>
                Physics.OverlapSphere(thing.GetComponent<XRGrabInteractable>().attachTransform.position, 0.1f * m, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    .Any(c => c.transform.IsChildOf(thing.transform));
            Physics.SyncTransforms();

            // ---- before he holds it out it is not in the world ----
            var vincent = cafe.VincentPose;
            var home = new Pose(vincent.position + vincent.rotation * (boot.offerFromVincent * m), vincent.rotation * Quaternion.Euler(0f, 180f, 0f));
            Check(!p.Offered && !p.gameObject.activeSelf && !Physics.OverlapSphere(p.Home.position, 0.5f * m).Any(c => c.transform.IsChildOf(p.transform)),
                at + "before he holds it out, the parchment is not in the world: inactive, no collider there");
            Check(Vector3.Distance(p.Home.position, home.position) < 1e-4f && Quaternion.Angle(p.Home.rotation, home.rotation) < 0.01f && Mathf.Abs(p.transform.lossyScale.x - m) < 1e-4f,
                at + $"its home is where Vincent holds it out ({boot.offerFromVincent} player m from his feet, in his own frame), and it is scaled by rigScale: {p.transform.lossyScale.x:F3}");
            // the one spawned in this scene, at this scale: its picture shows the Gallery's own texture, the same object (by GUID)
            var shown = p.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name == "Painting").Select(r => r.sharedMaterial != null ? r.sharedMaterial.GetTexture("_BaseMap") : null).ToArray();
            string shownGuid = shown.Length == 1 && shown[0] != null ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(shown[0])) : "";
            Check(shownGuid == GalleryPaintingGuid,
                at + $"THE PICTURE IN THIS SCENE IS THE GALLERY'S TEXTURE: the spawned parchment's Painting shows {(shown.Length == 1 && shown[0] != null ? AssetDatabase.GetAssetPath(shown[0]) : "(none)")} (GUID {(shownGuid == "" ? "none" : shownGuid)})");

            // ---- the first release of the trigger: the painting at once; that release's direction kept; his line after it ----
            var started = new List<string>();
            voice.LineStarted += (t, _) => started.Add(t);
            carry.Take(); Hold(away, 0f);
            Talk(60f);
            Check(!voice.Speaking && voice.QueuedCount == 0, at + $"before the first release Vincent has said his lines and is quiet ({started.Count} said)");
            voice.Story("(a line of his, under way)"); Talk(0.1f);
            bool busy = voice.Speaking;
            started.Clear();
            Press(); Hold(away, 0f);
            Check(!p.Offered, at + "looking through the frame does not bring the painting: only letting go of the trigger does");
            int asked = voice.HintsAsked;
            Release();
            string direction = voice.Queued;
            Physics.SyncTransforms();
            Check(busy && voice.Speaking && p.Offered && p.gameObject.activeSelf && p.AtHome && Vector3.Distance(p.transform.position, home.position) < 1e-4f,
                at + "THE FIRST RELEASE brings the painting at once, to Vincent's hand, while he is still speaking another line: it waits on no line");
            bool isDirection = voice.HintsAsked == asked + 1 && voice.LastHintKind.HasValue && direction != null
                               && CT_FrameHints.Lines[(int)voice.LastHintKind.Value].Contains(direction);
            Check(isDirection && voice.Waiting == CT_FrameQuest.LineOffer,
                at + $"THAT RELEASE'S DIRECTION is queued as every release's is, not replaced by the offer (\"{direction}\"); the offer line waits behind it (\"{voice.Waiting}\")");
            Talk(30f);
            Check(started.SequenceEqual(new[] { direction, CT_FrameQuest.LineOffer }) && voice.Waiting == null,
                at + $"then he says the direction, then the offer line, each after the cooldown: {string.Join(" | ", started)}");
            Press(); Hold(away, 0f); Release(); Talk(15f);
            Check(started.Count(t => t == CT_FrameQuest.LineOffer) == 1 && p.Offered, at + $"a second release: no second offer, no second offer line ({started.Count} lines since the first release)");
            // the queue holds one line: what is given meanwhile goes first, and the offer still comes, later
            var solo = new GameObject("CT_CheckVoice").AddComponent<CT_FrameVoice>();
            solo.AutoStep = false;
            var said = new List<string>();
            solo.LineStarted += (t, _) => said.Add(t);
            solo.Hint(CT_HintKind.Left); string left = solo.Queued;
            solo.After(CT_FrameQuest.LineOffer);
            solo.Story(CT_FrameQuest.LinePlantedWrong);                 // a story line replaces the waiting hint, as always
            for (int k = 0; k < 3000 && solo.Queued != CT_FrameQuest.LineOffer; k++) solo.Step(1f / 60f);
            solo.Hint(CT_HintKind.Right); string right = solo.Queued;  // a release while the offer waits: its direction first
            for (int k = 0; k < 3000 && (solo.Waiting != null || solo.Speaking); k++) solo.Step(1f / 60f);
            Check(said.SequenceEqual(new[] { CT_FrameQuest.LinePlantedWrong, right, CT_FrameQuest.LineOffer }) && !said.Contains(left) && solo.Waiting == null,
                at + $"when the one place in the queue is wanted (a story line, then a newer release), the offer line comes later, not never: {string.Join(" | ", said)}");
            UnityEngine.Object.DestroyImmediate(solo.gameObject);

            // ---- in a hand, colliders are triggers: XRI's GravityProvider cannot stand the player on them ----
            // GravityProvider.CheckGrounded (XRI 3.3.2): a sphere cast from the head, down, radius 0.09 x the rig's scale,
            // as far as the head's height less 0.05, default layers, triggers ignored
            bool Grounded(Collider[] on, out float floor)
            {
                Physics.SyncTransforms();
                var hits = Physics.SphereCastAll(head.position, 0.09f * m, Vector3.down, (1.6f - 0.05f) * m, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                floor = hits.Where(h => !on.Contains(h.collider)).Select(h => h.distance / m).DefaultIfEmpty(float.NaN).Min();
                return hits.Any(h => on.Contains(h.collider));
            }
            bool WouldIfSolid(Collider[] on)
            {
                var was = on.Select(c => c.isTrigger).ToArray();
                foreach (var c in on) c.isTrigger = false;
                bool hit = Grounded(on, out _);
                for (int i = 0; i < on.Length; i++) on[i].isTrigger = was[i];
                return hit;
            }
            head.SetPositionAndRotation(away + eyeUp, Quaternion.Euler(60f, hisYaw, 0f));   // looking down at what the hands hold
            p.Take();
            p.transform.SetPositionAndRotation(head.position + Vector3.down * 0.3f * m + heading * Vector3.forward * 0.05f * m, heading * Quaternion.Euler(80f, 0f, 0f));
            var pc = Of(p);
            bool onIt = Grounded(pc, out float floor);
            Check(p.CollidersAreTriggers && pc.All(c => c.isTrigger) && !onIt && !float.IsNaN(floor),
                at + $"HELD, THE PARCHMENT'S COLLIDER IS A TRIGGER: held flat under the chin, GravityProvider's cast passes it and finds the ground {floor:F2} player m down");
            Check(WouldIfSolid(pc), at + "and the same cast would stand the player on it were it solid: the pose is a real one");
            if (carry.Held) carry.LetGo();
            Settle();
            carry.Take();
            carry.transform.SetPositionAndRotation(head.position + Vector3.down * 0.4f * m + heading * Vector3.forward * 0.05f * m, heading);
            var fc = Of(carry);
            onIt = Grounded(fc, out floor);
            Check(carry.CollidersAreTriggers && fc.All(c => c.isTrigger) && !onIt && !float.IsNaN(floor),
                at + $"HELD, THE FRAME'S COLLIDERS ARE TRIGGERS: its top bar under the chin, the cast passes it and finds the ground {floor:F2} player m down");
            Check(WouldIfSolid(fc), at + "and the same cast would stand the player on the frame were it solid: the pose is a real one");
            // solid again where it stands, so the near grab finds it.
            // Until the let-go fix (2026-12-09) the next two rows were "the frame let go: on its way back its colliders are
            // still triggers" and "AT REST the frame is solid again: XRI's near grab finds it at its grip": a let-go always
            // sent it back, by design. A let-go now plants it where it is, solid at once. The way back and its two rows are
            // kept for the one let-go that still goes back: refused, with no ground within reach below the frame
            carry.LetGo(); Physics.SyncTransforms();
            Check(carry.Planted && !carry.Returning && !carry.CollidersAreTriggers && fc.All(c => !c.isTrigger) && Near(carry),
                at + "LET GO, THE FRAME STANDS WHERE IT IS, solid at once: XRI's near grab finds it at its grip there");
            carry.Take();
            carry.transform.position = spot + Vector3.up * 12f * m;   // above the square: nothing within plantReach below its spikes
            carry.LetGo();
            Check(!carry.Planted && carry.Returning && carry.CollidersAreTriggers, at + "let go where there is no ground within reach (refused): on its way back its colliders are still triggers");
            Settle(); Physics.SyncTransforms();
            Check(carry.AtRest && !carry.CollidersAreTriggers && fc.All(c => !c.isTrigger) && Near(carry), at + "AT REST after a refused let-go the frame is solid again: XRI's near grab finds it at its grip");
            carry.Take(); Hold(spot, 0f);
            bool planted = carry.TryPlant(); Physics.SyncTransforms();
            Check(planted && !carry.CollidersAreTriggers && fc.All(c => !c.isTrigger) && Near(carry), at + "PLANTED the frame is solid: the near grab finds it to pull it out");
            p.LetGo();
            Check(p.Returning && p.CollidersAreTriggers, at + "the parchment let go: on its way back its collider is still a trigger");
            Glide(); Physics.SyncTransforms();
            Check(p.AtHome && !p.CollidersAreTriggers && pc.All(c => !c.isTrigger) && Near(p), at + "AT HOME the parchment is solid again: the near grab finds it at its grip");

            // ---- let go anywhere, it goes back to his hand and is taken again from there ----
            var anywhere = new (string what, Pose pose)[]
            {
                ("across the café at the spawn", new Pose(cafe.SpawnPose.position + Vector3.up * 1.2f * m, Quaternion.Euler(30f, 200f, 10f))),
                ("under the floor", new Pose(spot + Vector3.down * 2f * m, Quaternion.Euler(-80f, 0f, 0f))),
                ("high above the square", new Pose(spot + Vector3.up * 6f * m, Quaternion.Euler(0f, 90f, 90f))),
                ("inside Vincent", new Pose(vincent.position + Vector3.up * 1f * m, vincent.rotation)),
                ("at the painter's spot", new Pose(spot + Vector3.up * 1.2f * m, heading)),
                ("at its home, turned over", new Pose(home.position, home.rotation * Quaternion.Euler(0f, 180f, 0f))),
            };
            var notBack = new List<string>();
            int most = 0;
            foreach (var (what, pose) in anywhere)
            {
                p.Take();
                p.transform.SetPositionAndRotation(pose.position, pose.rotation);
                p.LetGo();
                bool onTheWay = p.Returning && p.CollidersAreTriggers;
                int frames = 0;
                while (p.Returning && frames < 1000) { p.Step(1f / 72f); frames++; }
                most = Math.Max(most, frames);
                Physics.SyncTransforms();
                bool returned = p.AtHome && Vector3.Distance(p.transform.position, home.position) < 1e-4f && Quaternion.Angle(p.transform.rotation, home.rotation) < 0.01f;
                bool solid = !p.CollidersAreTriggers && pc.All(c => !c.isTrigger), near = Near(p);
                p.Take(); bool again = p.Held; p.LetGo(); Glide();
                if (!(onTheWay && returned && solid && near && again && frames <= Mathf.CeilToInt(p.returnSeconds * 72f) + 1))
                    notBack.Add($"{what}: on the way {onTheWay}, back {returned}, solid {solid}, near grab {near}, taken again {again}, {frames} frames");
            }
            Check(notBack.Count == 0,
                at + $"LET GO ANYWHERE ({string.Join(", ", anywhere.Select(a => a.what))}), it glides back to his hand within {p.returnSeconds} s ({most} frames at 72 Hz), " +
                     $"a trigger on the way, solid there, found by the near grab and taken again{(notBack.Count > 0 ? ": " + string.Join("; ", notBack) : "")}");
            // reachable there: from in front of him, at the height of a hand, nothing stands between the visitor and it
            // where it is, not where it should be (that is the rows above)
            Vector3 reach = p.Home.position + Vector3.ProjectOnPlane(vincent.rotation * Vector3.forward, Vector3.up).normalized * 0.6f * m;
            bool floorThere = Physics.RaycastAll(reach + Vector3.up * 0.5f * m, Vector3.down, 3f * m, ~0, QueryTriggerInteraction.Ignore)
                .Any(h => h.collider.GetComponentInParent<UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation.TeleportationArea>() != null);
            bool clearLine = Physics.Linecast(reach, p.Home.position, out var first, ~0, QueryTriggerInteraction.Ignore) && first.collider.transform.IsChildOf(p.transform);
            var his = cafe.Vincent != null ? cafe.Vincent.GetComponentInChildren<CapsuleCollider>() : null;
            bool clearOfHim = his == null || !pc.Any(c => Physics.ComputePenetration(c, c.transform.position, c.transform.rotation, his, his.transform.position, his.transform.rotation, out _, out _));
            Check(floorThere && clearLine && clearOfHim,
                at + $"at home it can be reached: floor to stand on 0.6 player m in front of it ({floorThere}), nothing between a hand there and it ({clearLine}), not inside Vincent ({clearOfHim})");

            // ---- never in front of the frame's opening in the found state: at home, and all the way back ----
            var opening = w.overlay.transform;
            var real = new Vector3[4];
            Vector3 axis = default; float coneHalf = 0f;
            void Opening(Vector3 eye)
            {
                for (int i = 0; i < 4; i++) real[i] = opening.TransformPoint(i == 1 || i == 2 ? 0.5f : -0.5f, i >= 2 ? 0.5f : -0.5f, 0f);
                axis = opening.position - eye;
                coneHalf = real.Max(c => Vector3.Angle(c - eye, axis));
            }
            float Cover(Vector3 eye, Vector3[] b)
            {
                // a quick answer first: the board's whole circle outside the cone of the view through the opening
                Vector3 c = (b[0] + b[2]) * 0.5f;
                float radius = 0.5f * Vector3.Distance(b[0], b[2]), dist = Vector3.Distance(c, eye);
                if (dist > radius && Vector3.Angle(c - eye, axis) - Mathf.Asin(radius / dist) * Mathf.Rad2Deg > coneHalf + 1f) return 0f;
                return Mathf.Max(CT_Parchment.Covered(eye, real, b), RayCover(eye, opening, b));
            }
            float r = w.foundRadius, turnBy = w.foundYawDegrees - 1f;
            var places = new List<(string what, Vector3 ground, float turned, bool plant)>
            {
                ("on the spot", spot, 0f, false), ($"on the spot, the frame turned {turnBy:F0} degrees right", spot, turnBy, false),
                ($"on the spot, turned {turnBy:F0} degrees left", spot, -turnBy, false),
                ("0.8 foundRadius right of it", spot + heading * Vector3.right * 0.8f * r * m, 0f, false), ("0.8 foundRadius left", spot + heading * Vector3.left * 0.8f * r * m, 0f, false),
                ("0.8 foundRadius ahead", spot + heading * Vector3.forward * 0.8f * r * m, 0f, false), ("0.8 foundRadius behind", spot + heading * Vector3.back * 0.8f * r * m, 0f, false),
                ("planted right, the visitor on the spot looking through it", spot, 0f, true),
            };
            float[] xs = { -0.7f, -0.5f, -0.3f, -0.1f, 0.1f, 0.3f, 0.5f, 0.7f }, ys = { -0.9f, -0.7f, -0.5f, -0.3f, -0.1f, 0.1f, 0.3f }, zs = { -0.3f, -0.1f, 0.1f, 0.3f, 0.5f, 0.7f };
            var kinds = new Dictionary<string, int>();
            int outside = 0, over = 0, crossedStraight = 0, replayed = 0, notFound = 0;
            float homeWorst = 0f, worst = 0f, straightWorst = 0f, grew = 0f, replayWorst = 0f;
            int cameBack = 0;
            var corners = new Vector3[4];
            if (carry.Planted) carry.Take();
            foreach (var place in places)
            {
                if (place.plant)
                {
                    if (!carry.Held) carry.Take();
                    Hold(place.ground, 0f);
                    if (!carry.TryPlant()) { notFound++; continue; }
                    Stand(place.ground, hisYaw);
                    if (!w.ViewingPlanted) { notFound++; continue; }
                }
                else
                {
                    if (!carry.Held) carry.Take();
                    Hold(place.ground, place.turned);
                    if (w.State != CT_FrameState.Found) { notFound++; continue; }
                }
                Physics.SyncTransforms();
                Vector3 eye = head.position;
                Opening(eye);
                homeWorst = Mathf.Max(homeWorst, Cover(eye, p.CornersAt(p.Home, corners)));   // its own Home: where it goes, wherever that is
                var face = Quaternion.Euler(0f, hisYaw + place.turned, 0f);
                foreach (float x in xs) foreach (float y in ys) foreach (float z in zs) for (int turn = 0; turn < 2; turn++)
                {
                    Vector3 at0 = eye + face * new Vector3(x, y, z) * m;
                    if (Vector3.Distance(at0, eye) < 0.2f * m) continue;   // in the head
                    var rot = Quaternion.LookRotation(at0 - eye, Vector3.up);   // the picture turned to the holder
                    if (turn == 1) rot *= Quaternion.Euler(50f, 30f, 20f);
                    p.Take();
                    p.transform.SetPositionAndRotation(at0, rot);
                    p.LetGo();
                    kinds[p.RouteKind] = kinds.TryGetValue(p.RouteKind, out int seen) ? seen + 1 : 1;
                    float start = Cover(eye, p.CornersAt(new Pose(at0, rot), corners));
                    bool cleared = start == 0f, wouldCross = false; float last = start;
                    for (int k = 1; k <= 200; k++)
                    {
                        float u = k / 200f;
                        float now = Cover(eye, p.CornersAt(p.PoseAt(u), corners));
                        if (start == 0f)
                        {
                            worst = Mathf.Max(worst, now);
                            // what a straight glide, as the frame's own, would have done from there
                            float straight = Cover(eye, p.CornersAt(new Pose(Vector3.Lerp(at0, p.Home.position, u), Quaternion.Slerp(rot, p.Home.rotation, u)), corners));
                            straightWorst = Mathf.Max(straightWorst, straight);
                            wouldCross |= straight > 0f;
                        }
                        else if (!cleared) { grew = Mathf.Max(grew, now - last); last = now; cleared = now == 0f; }
                        else if (now > 0f) cameBack++;
                    }
                    if (start == 0f)
                    {
                        outside++;
                        if (wouldCross) crossedStraight++;
                        // the glide as shown, stepped at 72 Hz, on the routed ones: the same curve
                        if (wouldCross && replayed < 40)
                        {
                            replayed++;
                            p.Take(); p.transform.SetPositionAndRotation(at0, rot); p.LetGo();
                            while (p.Returning) { p.Step(1f / 72f); replayWorst = Mathf.Max(replayWorst, Cover(eye, p.CornersAt(new Pose(p.transform.position, p.transform.rotation), corners))); }
                        }
                    }
                    else over++;
                }
                if (place.plant) carry.Take();
            }
            string routes = string.Join(", ", kinds.OrderByDescending(k => k.Value).Select(k => $"{k.Key} {k.Value}"));
            Check(notFound == 0 && homeWorst == 0f,
                at + $"AT HOME, IN THE FOUND STATE the parchment covers none of the frame's opening, from each of {places.Count} found places (held at the spot, turned within tolerance, " +
                     $"off it within foundRadius, planted right): worst {homeWorst:P1}{(notFound > 0 ? $"; {notFound} place(s) not found" : "")}");
            Check(outside > 0 && worst == 0f,
                at + $"THE WAY BACK, IN THE FOUND STATE, let go anywhere outside the view through the opening ({outside} places and turns within reach of the head): " +
                     $"it never covers any of the opening at any point, worst {worst:P1} (exact cut and 192 rays). A straight glide would have covered up to {straightWorst:P1} " +
                     $"from {crossedStraight} of them. Routes: {routes}");
            Check(over > 0 && grew <= 1e-4f && cameBack == 0,
                at + $"LET GO OVER THE OPENING ({over} places: the visitor put it there), the part it covers only shrinks on the way out (most growth {grew:P2}) and never comes back ({cameBack} samples)");
            Check(replayed > 0 && replayWorst == 0f, at + $"the glide as shown, stepped at 72 Hz, is the planned one: {replayed} routed glides, worst {replayWorst:P1} of the opening");
            log.Add($"INFO {at}the parchment's way back in the found state: {outside + over} let-gos, {outside} outside the view, {over} over the opening; routes {routes}; " +
                    $"straight, {crossedStraight} of the {outside} would have crossed the opening, worst {straightWorst:P1}");

            // ---- where its home is from the visitor's view: on the painter's spot and where the frame is taken ----
            string FromView(Vector3 eye, float yaw)
            {
                Vector3 to = p.Home.position - eye, flat = Vector3.ProjectOnPlane(to, Vector3.up);
                float side = Vector3.SignedAngle(Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, flat, Vector3.up);
                float below = Mathf.Atan2(-to.y, flat.magnitude) * Mathf.Rad2Deg;
                return $"{Mathf.Abs(side):F0} degrees to the {(side >= 0f ? "right" : "left")}, {Mathf.Abs(below):F0} degrees {(below >= 0f ? "below" : "above")} eye level, {to.magnitude / m:F2} player m away";
            }
            Vector3 restGround = new Vector3(carry.Rest.position.x, vincent.position.y, carry.Rest.position.z);
            Vector3 fromSpawn = Vector3.ProjectOnPlane(cafe.SpawnPose.position - restGround, Vector3.up).normalized;
            Vector3 pickup = restGround + fromSpawn * 0.5f * m;
            float pickupYaw = Quaternion.LookRotation(-fromSpawn).eulerAngles.y;
            log.Add($"INFO {at}the parchment's home seen from the painter's spot (eye 1.6 player m, facing his heading {hisYaw:F0}): {FromView(spot + eyeUp, hisYaw)}");
            log.Add($"INFO {at}the parchment's home seen from where the frame is taken (0.5 player m in front of its rest, on the side the visitor comes from, facing it): {FromView(pickup + eyeUp, pickupYaw)}");

            // ---- commit 10's rule holds with the parchment in a hand: Vincent's hint away while the FRAME is in use ----
            var shared = Resources.Load<VanGoghCaption>("VG_Caption");
            var panel = shared != null && shared.dialogue != null ? UnityEngine.Object.Instantiate(shared.dialogue) : null;
            Check(panel != null, at + "a stand-in for Vincent's caption UI (Resources/VG_Caption's dialogue)");
            if (panel == null) return;
            panel.name = "CT_CheckVincentPanel"; panel.autoStep = false; panel.RespectSubtitlePreference = true;
            quest.VincentPanel = panel;
            void Both(float seconds)
            {
                for (int k = 0, n = Mathf.Max(1, Mathf.RoundToInt(seconds * 60f)); k < n; k++)
                { w.Step(1f / 60f); panel.SetHint("", "Hold {B} to ask Vincent"); panel.Step(1f / 60f); quest.Step(1f / 60f); }
            }
            var group = panel.LayoutRoot.GetComponentInChildren<VG_Hint>(true).GetComponentInParent<CanvasGroup>(true);
            float Back()
            {
                for (int k = 1; k <= 120; k++) { Both(1f / 60f); if (panel.HintVisible && group.alpha >= 0.99f) return k / 60f; }
                return float.PositiveInfinity;
            }
            // the frame out of the hand, away from his spot. Until the let-go fix (2026-12-09) this let it go wherever it was
            // (on the spot, after the rows above) and it went back to its rest; a let-go there would now plant it right
            // and in view, and his hint would rightly stay away (commit 10's rule). The row is about neither being in a
            // hand, so the frame is let go away from his spot
            if (!carry.Held) carry.Take();
            Hold(away, 0f);
            carry.LetGo(); Settle();
            if (p.Held) p.LetGo();
            Glide();
            Both(1f);
            Check(!carry.Held && !p.Held && !w.ViewingPlanted && panel.HintVisible, at + "VINCENT'S HINT, neither in a hand (the frame let go away from his spot): it shows");
            p.Take(); p.transform.SetPositionAndRotation(head.position + heading * new Vector3(-0.3f, -0.2f, 0.35f) * m, heading);
            float back = Back();
            Check(back <= 1f && !quest.VincentHintPutAway, at + $"THE PARCHMENT ALONE in a hand: his hint still shows ({back:F2} s), the rule is the frame's");
            carry.Take(); Hold(away, 0f); Both(0.5f);
            Check(!panel.HintVisible && quest.VincentHintPutAway, at + "THE FRAME TAKEN TOO, one in each hand: his hint is put away, as with the frame alone");
            Press(); Both(0.5f); Release(); Both(0.5f);
            Check(!panel.HintVisible, at + "looking and letting go, both in hand: still away");
            carry.LetGo();
            back = Back();
            Check(back <= 1f && p.Held, at + $"the frame let go, the parchment still in a hand: his hint is back within a second ({back:F2} s)");
            carry.Take(); Press(); Hold(spot, 0f); Release();
            planted = carry.TryPlant(); Stand(spot, hisYaw); Both(1f);
            Check(planted && w.PlantedCorrect && w.ViewingPlanted && p.Held && !panel.HintVisible,
                at + "planted right and looked through from the spot, the parchment in a hand: his hint away");
            p.LetGo(); Glide(); Both(0.5f);
            Check(!panel.HintVisible && w.ViewingPlanted && p.AtHome, at + "the parchment let go there and back at his hand: his hint still away, not snapped over the opening");
            Stand(away, hisYaw);
            back = Back();
            Check(back <= 1f, at + $"stepped off the spot: back within a second ({back:F2} s)");
            quest.VincentPanel = null; UnityEngine.Object.DestroyImmediate(panel.gameObject);
        }

        // ------------------------------------------------------------------------------------------------ the night sky
        // Cici's night.png (2026-12-09), copied byte for byte: its SHA-1 as it came, and its pixels
        const string NightPngSha1 = "a49ae252c3babe0bcc040c755991409e3baddf7b";
        const int NightPngWidth = 1402, NightPngHeight = 1122;

        static string Sha1(string path)
        {
            using (var sha = System.Security.Cryptography.SHA1.Create())
                return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
        }

        static void NightSkyPrefab()
        {
            string full = Path.Combine(Path.GetDirectoryName(Application.dataPath), CT_FrameSetup.NightSkyPath);
            var importer = AssetImporter.GetAtPath(CT_FrameSetup.NightSkyPath) as TextureImporter;
            int sw = 0, sh = 0;
            if (importer != null) importer.GetSourceTextureWidthAndHeight(out sw, out sh);
            Check(File.Exists(full) && Sha1(full) == NightPngSha1 && sw == NightPngWidth && sh == NightPngHeight,
                $"the sky is night.png as Cici made it, byte for byte (SHA-1 {(File.Exists(full) ? Sha1(full).Substring(0, 12) : "none")}…, {sw} x {sh})");
            if (importer != null)
            {
                var android = importer.GetPlatformTextureSettings("Android");
                Check(!importer.mipmapEnabled && importer.npotScale == TextureImporterNPOTScale.None && importer.wrapModeU == TextureWrapMode.Mirror
                      && importer.wrapModeV == TextureWrapMode.Clamp && importer.sRGBTexture && importer.alphaSource == TextureImporterAlphaSource.None
                      && importer.maxTextureSize >= Mathf.Max(sw, sh)
                      && android.overridden && android.format == TextureImporterFormat.ASTC_4x4 && android.maxTextureSize >= Mathf.Max(sw, sh),
                    $"its import: no mipmaps (the dome samples level 0), NPOT None (kept {sw} x {sh}), mirrored round in yaw, clamped in pitch; " +
                    $"Android {android.format}, max {android.maxTextureSize}");
            }
            var skyNight = AssetImporter.GetAtPath(CT_FrameAssets.Root + "/Textures/CT_SkyNight.png") as TextureImporter;
            if (skyNight != null)
                log.Add($"INFO the dome's own night texture on Android (not overridden there, so automatic): {skyNight.GetAutomaticFormat("Android")}");

            var night = Resources.Load<CT_NightSky>(CT_NightSky.PrefabName);
            Check(night != null, $"the sky's switch resolves: Resources/{CT_NightSky.PrefabName}");
            if (night == null) return;
            string prefabPath = AssetDatabase.GetAssetPath(night.gameObject);
            Check(night.useNightPng, $"THE SWITCH is ticked on the prefab ({prefabPath}): the painted night is the café's sky by default");
            var texture = night.sky != null ? night.sky.GetTexture(CT_NightSky.NightTexId) : null;
            string texturePath = texture != null ? AssetDatabase.GetAssetPath(texture) : "none";
            var dependencies = AssetDatabase.GetDependencies(prefabPath, true);
            Check(texturePath == CT_FrameSetup.NightSkyPath && dependencies.Contains(CT_FrameSetup.NightSkyPath) && dependencies.Contains(CT_FrameSetup.NightSkyMaterialPath)
                  && dependencies.Contains(CT_FrameSetup.NightSkyPicturePath) && prefabPath.StartsWith(CT_FrameAssets.Root + "/Resources/"),
                $"THE SKY TEXTURE IS REACHABLE IN A BUILD: the switch's material references {texturePath}, and it and the picture rendered against it " +
                $"are among the dependencies of the prefab under Resources ({prefabPath}, {dependencies.Length} dependencies), loaded by Resources.Load");
            var dome = AssetDatabase.LoadAssetAtPath<Material>(CT_FrameSetup.DomeMaterialPath);
            Check(night.sky != null && dome != null && night.sky.shader == dome.shader && Mathf.Approximately(night.sky.GetFloat(CT_NightSky.NightTexAmountId), CT_FrameSetup.NightSkyAmount),
                $"the switch's material is the dome's own shader ({(dome != null ? dome.shader.name : "none")}) with the night at amount {(night.sky != null ? night.sky.GetFloat(CT_NightSky.NightTexAmountId) : -1f)}");
            var picture = night.framePicture;
            var pictureImporter = picture != null ? AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(picture)) as TextureImporter : null;
            var firstImporter = AssetImporter.GetAtPath(CT_FrameSetup.PaintingPath) as TextureImporter;
            int pw = 0, ph = 0, fw = 0, fh = 0;
            if (pictureImporter != null) pictureImporter.GetSourceTextureWidthAndHeight(out pw, out ph);
            if (firstImporter != null) firstImporter.GetSourceTextureWidthAndHeight(out fw, out fh);
            Check(picture != null && AssetDatabase.GetAssetPath(picture) == CT_FrameSetup.NightSkyPicturePath && pw == fw && ph == fh && pw > 0
                  && pictureImporter.GetPlatformTextureSettings("Android").format == firstImporter.GetPlatformTextureSettings("Android").format,
                $"the frame's picture against the night ({(picture != null ? AssetDatabase.GetAssetPath(picture) : "none")}, {pw} x {ph}) is the first one's size and import (CT_FramePainting.png, {fw} x {fh})");
            // the code only: its comments name the files and what it leaves alone
            string source = string.Join("\n", File.ReadAllLines(Path.Combine(Path.GetDirectoryName(Application.dataPath), CT_FrameAssets.Root + "/Scripts/CT_NightSky.cs"))
                .Select(l => l.IndexOf("//", StringComparison.Ordinal) is int c && c >= 0 ? l.Substring(0, c) : l));
            // (its tooltips name CT_NightSky.png for whoever reads the Inspector; naming is not loading)
            string[] loads = { "AssetDatabase", "UnityEditor", "RenderSettings", "Resources.Load<Texture", "Resources.Load(\"", "LoadImage", "File.Read", "UnityWebRequest" };
            var found = loads.Where(source.Contains).ToArray();
            Check(found.Length == 0 && source.Contains("Resources.Load<CT_NightSky>(PrefabName)"),
                $"the switch's runtime code loads only its own prefab, no file by path, and touches no RenderSettings: the texture comes through the material only " +
                $"({(found.Length == 0 ? "none of " + string.Join(", ", loads) : "found " + string.Join(", ", found))})");
        }

        static void NightSkyInScene(float? rigScale, float? worldScale)
        {
            var cafe = OpenCafe(rigScale, worldScale);
            if (cafe == null) return;
            string at = $"[rigScale {cafe.layout.rigScale}, worldScale {cafe.layout.worldScale}] ";
            var domeT = cafe.World.Find("CT_Sky/Dome");
            var dome = domeT != null ? domeT.GetComponent<MeshRenderer>() : null;
            var stars = new[] { cafe.World.Find("CT_Sky/StarsSmall"), cafe.World.Find("CT_Sky/StarsMedium") }
                .Select(t => t != null ? t.GetComponent<MeshRenderer>() : null).ToArray();
            var hers = AssetDatabase.LoadAssetAtPath<Material>(CT_FrameSetup.DomeMaterialPath);
            var herNight = hers != null ? hers.GetTexture(CT_NightSky.NightTexId) : null;
            float herAmount = hers != null ? hers.GetFloat(CT_NightSky.NightTexAmountId) : -1f;
            Check(dome != null && dome.sharedMaterial == hers && stars.All(s => s != null && s.enabled),
                at + "before the frame's bootstrap: the dome draws with CT_Sky.mat itself, and both star fields are on");
            if (dome == null || hers == null) return;
            var windowMat = AssetDatabase.LoadAssetAtPath<Material>(CT_FrameSetup.WindowMaterialPath);

            var boot = new GameObject(nameof(CT_FrameBootstrap)).AddComponent<CT_FrameBootstrap>();
            boot.Spawn(cafe);
            var night = boot.NightSky; var overlay = boot.Window != null ? boot.Window.overlay : null;
            Check(night != null && overlay != null, at + "the bootstrap spawns the sky's switch, with the frame");
            if (night == null || overlay == null) return;
            string Guid(Texture t) => t != null ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(t)) : "none";
            string nightGuid = AssetDatabase.AssetPathToGUID(CT_FrameSetup.NightSkyPath), pictureGuid = AssetDatabase.AssetPathToGUID(CT_FrameSetup.NightSkyPicturePath);
            string firstGuid = AssetDatabase.AssetPathToGUID(CT_FrameSetup.PaintingPath);
            string Short(string g) => g.Length > 8 ? g.Substring(0, 8) + "…" : g;
            // every property of her shader but the night texture and its amount: as CT_Sky.mat has it
            bool SameAsHers(Material m)
            {
                var sh = hers.shader;
                if (m.shader != sh) return false;
                for (int k = 0; k < sh.GetPropertyCount(); k++)
                {
                    string n = sh.GetPropertyName(k);
                    if (n == CT_NightSky.NightTexId || n == CT_NightSky.NightTexAmountId) continue;
                    switch (sh.GetPropertyType(k))
                    {
                        case UnityEngine.Rendering.ShaderPropertyType.Color:
                        case UnityEngine.Rendering.ShaderPropertyType.Vector: if (hers.GetVector(n) != m.GetVector(n)) return false; break;
                        case UnityEngine.Rendering.ShaderPropertyType.Float:
                        case UnityEngine.Rendering.ShaderPropertyType.Range: if (hers.GetFloat(n) != m.GetFloat(n)) return false; break;
                        case UnityEngine.Rendering.ShaderPropertyType.Texture:
                            if (hers.GetTexture(n) != m.GetTexture(n) || hers.GetTextureScale(n) != m.GetTextureScale(n) || hers.GetTextureOffset(n) != m.GetTextureOffset(n)) return false; break;
                    }
                }
                return true;
            }

            // ---- ticked (as the prefab is): the painted night on the dome, in a copy of her material; her stars on ----
            var on = dome.sharedMaterial;
            Check(night.On && on != hers && Guid(on.GetTexture(CT_NightSky.NightTexId)) == nightGuid && Mathf.Approximately(on.GetFloat(CT_NightSky.NightTexAmountId), 1f)
                  && SameAsHers(on),
                at + $"TICKED: the dome shows night.png ({Short(Guid(on.GetTexture(CT_NightSky.NightTexId)))}) at amount {on.GetFloat(CT_NightSky.NightTexAmountId)}, " +
                $"in a copy of its own material: every other property of its shader (colours, eye, panel, dawn) as CT_Sky.mat has it");
            Check(hers.GetTexture(CT_NightSky.NightTexId) == herNight && Mathf.Approximately(hers.GetFloat(CT_NightSky.NightTexAmountId), herAmount)
                  && AssetDatabase.GetAssetPath(herNight).EndsWith("/CT_SkyNight.png") && Mathf.Approximately(herAmount, 0.5f),
                at + $"CT_Sky.mat itself is untouched: still {herNight?.name} at {hers.GetFloat(CT_NightSky.NightTexAmountId)}");
            Check(stars.All(s => s.enabled && s.gameObject.activeInHierarchy && s.GetComponent<MeshFilter>().sharedMesh != null),
                at + "THE GENERATED STARS STAY ON with the painted night: StarsSmall and StarsMedium drawn (one layer where the frame looks; the painted ones are above 40 degrees)");
            Check(overlay.sharedMaterial != windowMat && Guid(overlay.sharedMaterial.GetTexture(CT_NightSky.PictureId)) == pictureGuid && overlay.sharedMaterial.shader == windowMat.shader
                  && overlay.sharedMaterial.renderQueue == windowMat.renderQueue,
                at + $"TICKED: the frame's picture is the one rendered against the night ({overlay.sharedMaterial.GetTexture(CT_NightSky.PictureId)?.name}), in a copy of its own material");

            // ---- unticked on the running switch: the very same materials back, nothing of the night left ----
            night.useNightPng = false; night.Refresh();
            Check(!night.On && dome.sharedMaterial == hers && overlay.sharedMaterial == windowMat && Guid(windowMat.GetTexture(CT_NightSky.PictureId)) == firstGuid
                  && stars.All(s => s.enabled),
                at + $"UNTICKED RESTORES THE OLD SKY: the dome draws with CT_Sky.mat itself ({hers.GetTexture(CT_NightSky.NightTexId)?.name} at {hers.GetFloat(CT_NightSky.NightTexAmountId)}), " +
                $"the frame with its own material and first picture ({windowMat.GetTexture(CT_NightSky.PictureId)?.name}), the stars as they were");
            night.useNightPng = true; night.Refresh();
            Check(night.On && dome.sharedMaterial == on && overlay.sharedMaterial != windowMat && Guid(overlay.sharedMaterial.GetTexture(CT_NightSky.PictureId)) == pictureGuid,
                at + "ticked again: the night and its picture are back (the same copies)");

            // ---- a fresh café with the switch unticked from the start: nothing is touched at all ----
            var fresh = OpenCafe(rigScale, worldScale);
            if (fresh == null) return;
            var freshDome = fresh.World.Find("CT_Sky/Dome").GetComponent<MeshRenderer>();
            var off = UnityEngine.Object.Instantiate(Resources.Load<CT_NightSky>(CT_NightSky.PrefabName));
            off.useNightPng = false;
            off.Bind(fresh, null);
            Check(!off.On && freshDome.sharedMaterial == hers,
                at + "the switch unticked from the start: the dome keeps CT_Sky.mat itself; nothing is copied or changed");
            UnityEngine.Object.DestroyImmediate(off.gameObject);
        }

        static void OtherScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var add = typeof(CT_FrameBootstrap).GetMethod("AddTo", BindingFlags.Static | BindingFlags.NonPublic);
            if (add == null) { Check(false, "CT_FrameBootstrap.AddTo exists"); return; }
            add.Invoke(null, new object[] { scene });
            Check(UnityEngine.Object.FindObjectsByType<CT_FrameBootstrap>(FindObjectsSortMode.None).Length == 0, $"in a scene not called {CT_FrameBootstrap.SceneName} the bootstrap adds nothing");
            Check(Path.GetFileNameWithoutExtension(CT_Setup.ScenePath) == CT_FrameBootstrap.SceneName, $"the scene it waits for is the Cafe Terrace's: {CT_Setup.ScenePath}");
        }

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        /// <summary>The model against the prefab, measured from the mesh itself (Tools~/clean_perspective_frame.py makes it
        /// from Cici's Tripo model; CT_FrameSetup copies its lengths). The plant anchor, the leg colliders and the opening quads are placed from
        /// CT_FrameSetup's constants, so a mesh re-exported with other lengths, and those constants left alone, would
        /// stand the frame in the ground or above it while every check on the prefab alone still passed.</summary>
        static void Model(Transform root, CT_FrameCarry carry)
        {
            var model = root.Find("Model");
            var mesh = model != null ? model.GetComponent<MeshFilter>()?.sharedMesh : null;
            Check(mesh != null, "the prefab's Model has its mesh");
            if (mesh == null) return;
            Check(model.localPosition == Vector3.zero && model.localRotation == Quaternion.identity && model.localScale == Vector3.one,
                $"the Model sits on the frame's own axes, so the mesh's +Z is the frame's: position {model.localPosition}, rotation {model.localRotation.eulerAngles}, scale {model.localScale}");
            var v = mesh.vertices.Select(p => root.InverseTransformPoint(model.TransformPoint(p))).ToArray();
            var t = mesh.triangles;
            float lowest = v.Min(p => p.y), anchor = carry.plantAnchor.localPosition.y;
            Check(Mathf.Abs(lowest - anchor) < Mm, $"the mesh's spike tips are the plant anchor: lowest point {lowest:F4}, anchor {anchor:F4} ({(lowest - anchor) * 1000f:F2} mm)");
            var legs = root.GetComponentsInChildren<BoxCollider>(true).Where(b => b.name.StartsWith("Leg_")).Select(b => InRoot(root, b)).ToArray();
            Check(legs.Length == 2 && legs.All(b => Mathf.Abs(b.min.y - lowest) < Mm),
                $"the two leg colliders reach down to the spike tips: {string.Join(", ", legs.Select(b => b.min.y.ToString("F4")))} against {lowest:F4}");
            float openingCentre = CT_FrameSetup.OpeningHeight * 0.5f + CT_FrameSetup.Bar + CT_FrameSetup.LegLength + CT_FrameSetup.SpikeLength;
            Check(Mathf.Abs(-anchor - openingCentre) < Mm, $"planted, the opening's centre stands {-anchor:F3} player m above the ground (the setup's lengths: {openingCentre:F3})");

            // the opening, from rays along z through the mesh: from the origin, 0.1 mm steps out along each axis to the first triangle
            bool Hit(float x, float y)
            {
                var o = new Vector3(x, y, -1f);
                for (int i = 0; i < t.Length; i += 3) if (RayHits(o, Vector3.forward, v[t[i]], v[t[i + 1]], v[t[i + 2]])) return true;
                return false;
            }
            float Edge(Vector2 step) { for (int k = 0; k < 4000; k++) { var p = step * k * 0.0001f; if (Hit(p.x, p.y)) return k * 0.0001f; } return float.NaN; }
            float right = Edge(Vector2.right), left = Edge(Vector2.left), top = Edge(Vector2.up), bottom = Edge(Vector2.down);
            float w = left + right, h = top + bottom;
            bool cornersOpen = !Hit(right - Mm, top - Mm) && !Hit(-left + Mm, top - Mm) && !Hit(right - Mm, -bottom + Mm) && !Hit(-left + Mm, -bottom + Mm);
            Check(Mathf.Abs(w - CT_FrameSetup.OpeningWidth) < Mm && Mathf.Abs(h - CT_FrameSetup.OpeningHeight) < Mm && h > w && cornersOpen,
                $"the mesh's own opening is 24 x 32 cm, portrait, open to its corners: {w * 100f:F2} x {h * 100f:F2} cm (corners open {cornersOpen})");
            Check(Mathf.Abs(right - left) * 0.5f < Mm && Mathf.Abs(top - bottom) * 0.5f < Mm,
                $"the frame's origin is the centre of the mesh's opening: off by ({(right - left) * 500f:F2}, {(top - bottom) * 500f:F2}) mm");
            // the bars (above the legs' tops; the legs are a little thicker) are Depth deep along z, and the whole mesh centred on 0
            float barsFrom = -(CT_FrameSetup.OpeningHeight * 0.5f + CT_FrameSetup.Bar) + Mm;
            var bars = v.Where(p => p.y > barsFrom).ToArray();
            float bMin = bars.Min(p => p.z), bMax = bars.Max(p => p.z), zMin = v.Min(p => p.z), zMax = v.Max(p => p.z);
            Check(Mathf.Abs(bMax - bMin - CT_FrameSetup.Depth) < Mm && Mathf.Abs(zMax + zMin) < Mm,
                $"the bars are {(bMax - bMin) * 100f:F1} cm deep along z, the mesh centred on 0 ({zMin:F4} to {zMax:F4}), and the rays above go along z: the opening looks along the frame's Z");

            // the side the holder sees (-Z) is the brighter one, as the eye gets it: the texture times the light baked into
            // the vertices (CT_Painted.shader: colour^2 x _LightRange), area-weighted over the triangles facing each way.
            // Commit 9 found the scripted frame lit on +Z. The Tripo texture's own shading is a little brighter on its
            // back, which the 180-degree turn (brackets to the holder) puts on +Z: the baked light has to outweigh it.
            var cols = mesh.colors; var uvs = mesh.uv;
            var frameMat = model.GetComponent<MeshRenderer>().sharedMaterial;
            var tex = new Texture2D(2, 2);
            bool texRead = File.Exists(CT_FrameAssets.ModelTexturePath) && tex.LoadImage(File.ReadAllBytes(CT_FrameAssets.ModelTexturePath));
            if (cols.Length != v.Length || uvs.Length != v.Length || !texRead || frameMat == null)
                Check(false, $"the holder's side is the brighter: the mesh has colours {cols.Length}, uvs {uvs.Length} of {v.Length}; texture read {texRead}; material {frameMat}");
            else
            {
                float range = frameMat.GetFloat("_LightRange");
                double aHolder = 0, sHolder = 0, aAway = 0, sAway = 0;
                for (int i = 0; i < t.Length; i += 3)
                {
                    var cr = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                    float area = cr.magnitude * 0.5f;
                    if (area < 1e-12f || Mathf.Abs(cr.z) < 0.5f * cr.magnitude) continue;
                    float seen = 0f;
                    for (int k = 0; k < 3; k++)
                    {
                        var c = cols[t[i + k]]; var uv = uvs[t[i + k]];
                        var albedo = tex.GetPixelBilinear(uv.x, uv.y).linear;
                        seen += (albedo.r * c.r * c.r * 0.2126f + albedo.g * c.g * c.g * 0.7152f + albedo.b * c.b * c.b * 0.0722f) * range / 3f;
                    }
                    if (cr.z < 0f) { aHolder += area; sHolder += area * seen; } else { aAway += area; sAway += area * seen; }
                }
                float holder = (float)(sHolder / Math.Max(aHolder, 1e-12)), away = (float)(sAway / Math.Max(aAway, 1e-12));
                Check(holder > away, $"the holder's side (-Z) is the brighter, texture times baked light: {holder:F4} against {away:F4} on +Z (area-weighted over {aHolder * 1e4:F0} and {aAway * 1e4:F0} cm2 of faces)");
            }
            UnityEngine.Object.DestroyImmediate(tex);
        }

        /// <summary>The distance between two axis-aligned boxes; 0 when they touch or overlap.</summary>
        static float Gap(Bounds a, Bounds b)
        {
            float dx = Mathf.Max(0f, Mathf.Max(a.min.x - b.max.x, b.min.x - a.max.x));
            float dy = Mathf.Max(0f, Mathf.Max(a.min.y - b.max.y, b.min.y - a.max.y));
            float dz = Mathf.Max(0f, Mathf.Max(a.min.z - b.max.z, b.min.z - a.max.z));
            return Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        /// <summary>Möller-Trumbore: does the ray from `o` along `d` cross the triangle abc (either face)?</summary>
        static bool RayHits(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 e1 = b - a, e2 = c - a, p = Vector3.Cross(d, e2);
            float det = Vector3.Dot(e1, p);
            if (Mathf.Abs(det) < 1e-12f) return false;
            float inv = 1f / det; Vector3 s = o - a;
            float u = Vector3.Dot(s, p) * inv; if (u < 0f || u > 1f) return false;
            Vector3 q = Vector3.Cross(s, e1);
            float w = Vector3.Dot(d, q) * inv; if (w < 0f || u + w > 1f) return false;
            return Vector3.Dot(e2, q) * inv > 0f;
        }

        static Bounds InRoot(Transform root, Collider c)
        {
            var box = c as BoxCollider;
            if (box == null) return new Bounds(root.InverseTransformPoint(c.bounds.center), c.bounds.size);
            var b = new Bounds(root.InverseTransformPoint(box.transform.TransformPoint(box.center)), Vector3.zero);
            for (int i = 0; i < 8; i++)
                b.Encapsulate(root.InverseTransformPoint(box.transform.TransformPoint(box.center + Vector3.Scale(box.size * 0.5f, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)))));
            return b;
        }

        static string Git(string arguments)
        {
            try
            {
                var info = new ProcessStartInfo("git", arguments)
                {
                    WorkingDirectory = Path.GetDirectoryName(Application.dataPath), RedirectStandardOutput = true, RedirectStandardError = true,
                    UseShellExecute = false, CreateNoWindow = true,
                };
                using (var p = Process.Start(info))
                {
                    string text = p.StandardOutput.ReadToEnd();
                    p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    return p.ExitCode == 0 ? text.Trim() : null;
                }
            }
            catch (Exception) { return null; }
        }
    }
}
