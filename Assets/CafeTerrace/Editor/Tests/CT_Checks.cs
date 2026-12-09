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
    /// Logs: Logs/CT_checks/ (or -ctLogDir). There is no Play-mode check yet: the summary says so.
    /// </summary>
    public static class CT_Checks
    {
        static readonly (string name, string file, Func<string, int> run)[] EditMode =
        {
            ("the perspective frame", "CT_framecheck.log", CT_FrameCheck.Run),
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
            skips.Add("Play mode: nothing here enters Play mode, so the frame adding itself when the scene loads, the grab and the trigger are not exercised");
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
        /// <summary>The only branch on which "no shared file modified" is asked: the one that must not touch them.</summary>
        public const string Branch = "feat/cafe-perspective-frame";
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
            ( 0.44f, 0.22f,  3.3f,     20f, CT_HintKind.TurnLeft,  "on the spot, frame turned right of his heading"),
            (-0.33f, 0.44f, -2.5f,     20f, CT_HintKind.TurnRight, "on the spot, frame turned left of his heading"),
            ( 0.1f, -0.3f,   8f,       20f, CT_HintKind.TurnLeft,  "on the spot, frame turned far right"),
            ( 0.3f,  0.1f,  -9f,       20f, CT_HintKind.TurnRight, "on the spot, frame turned far left"),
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
            var lines = new[] { CT_FrameHint.ReadyToLook, CT_FrameHint.Looking, CT_FrameHint.Looked, CT_FrameHint.PlantedRight }.Select(CT_FrameQuest.TextFor).ToList();
            Check(lines.All(t => !string.IsNullOrEmpty(t.title) && !string.IsNullOrEmpty(t.line) && !t.title.Contains('\n') && !t.line.Contains('\n')
                                 && t.line.Count(ch => ch == '{') <= 1),
                "every hint is one title and one line, never more rows (and at most one button in a circle)");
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
                SharedFiles();
                InScene(null, null);          // the layout as it is (rigScale 1 / worldScale 1.125 since #237)
                InScene(0.8f, 0.9f);          // the scale it had before #237: nothing may be baked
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
            if (branch != Branch) { Skip($"no shared file modified: asked only on {Branch}; this is {branch}"); return; }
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
        static void InScene(float? rigScale, float? worldScale)
        {
            EditorSceneManager.OpenScene(CT_Setup.ScenePath, OpenSceneMode.Single);
            var cafe = UnityEngine.Object.FindAnyObjectByType<CT_Bootstrap>();
            if (cafe == null) { Check(false, "the scene has its CT_Bootstrap"); return; }
            if (rigScale.HasValue)
            {
                cafe.layout = UnityEngine.Object.Instantiate(cafe.layout);
                cafe.layout.rigScale = rigScale.Value; cafe.layout.worldScale = worldScale.Value;
            }
            float m = cafe.layout.rigScale;
            string at = $"[rigScale {m}, worldScale {cafe.layout.worldScale}] ";
            cafe.BuildWorld();
            typeof(CT_Bootstrap).GetMethod("MeetVincent", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(cafe, null);
            Physics.SyncTransforms();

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
            Check(quest.Hint == CT_FrameHint.None && quest.HintLine == null && ui != null && !ui.HintVisible, at + "NOT IN A HAND, NOT PLANTED RIGHT (untaken): no hint");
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
            Check(quest.State == CT_FrameStep.FindThePainting && quest.LastLine == CT_FrameQuest.LinePlantedWrong, at + "the steps stay where they are; Vincent has one line for it");

            carry.Take();
            Press();
            Hold(spot + heading * Vector3.right * (w.foundRadius - 0.02f) * m, 0f);
            Check(w.State == CT_FrameState.Found && found == 1, at + $"just inside foundRadius, facing his way: Found ({w.Distance:F2} player m, {w.YawError:F1} degrees)");
            Hold(spot + heading * Vector3.right * (w.foundRadius + w.leaveMargin + 0.03f) * m, 0f);
            Check(w.State == CT_FrameState.Warm && lost == 1, at + $"just outside it: Warm again, OnLostFound ({w.Distance:F2} player m)");
            Hold(spot, w.foundYawDegrees + w.leaveYawMargin + 3f);
            Check(w.State == CT_FrameState.Warm && w.Score < 1f && w.Score > 0f, at + $"on the spot but turned {w.YawError:F0} degrees: Warm, score {w.Score:F2}");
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
            if (easelParts.Length > 0)
            {
                var eb = easelParts[0].bounds; foreach (var part in easelParts.Skip(1)) eb.Encapsulate(part.bounds);
                float gap = frameColliders.Min(c => Gap(c.bounds, eb)) / m;
                Check(gap > 0.05f, at + $"planted right, it is clear of the easel's bounds: {gap * 100f:F1} cm (player) between their boxes");
            }
            else Skip(at + "planted right, clear of the easel: no easel renderer under Vincent");
            Check(quest.State == CT_FrameStep.NightWithoutBlack && quest.Hint == CT_FrameHint.PlantedRight && quest.LastLine == CT_FrameQuest.LinePlantedRight, at + "and the steps end at \"A night without black\"");
            Check(entered.SequenceEqual(new[] { CT_FrameStep.FindThePainting, CT_FrameStep.NightWithoutBlack }), at + $"the steps were entered in order, each once: {string.Join(", ", entered)}");
            Check(quest.LinesGiven == 4 && CT_FrameQuest.PlaceholderLines.Length == 4, at + $"four lines given to Vincent in all: {quest.LinesGiven}");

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
            Vector2 Right((int c, float heading, Vector3 head, float headYaw, bool found, float turnBy, CT_HintKind? got) row) => CT_FrameHints.SpotFromHead(row.head, row.headYaw, spot, m);
            bool IsTurn(CT_HintKind k) => k == CT_HintKind.TurnLeft || k == CT_HintKind.TurnRight;
            Check(rows.All(x => x.got == Pure(CT_FrameHints.SpotFromHead(x.head, x.headYaw, spot, m), x)), at + "the frame's hints match CT_FrameHints' own maths on every row");
            // six likely mistakes, run on the same rows: the table must catch each. Four in where to go, two in which way to turn
            var mistakes = new (string name, Func<(int c, float heading, Vector3 head, float headYaw, bool found, float turnBy, CT_HintKind? got), CT_HintKind> kindOf)[]
            {
                ("world axes", x => Pure(CT_FrameHints.SpotFromHead(x.head, 0f, spot, m), x)),
                ($"Vincent's left and right (his heading, {vincentYaw:F1} degrees)", x => Pure(CT_FrameHints.SpotFromHead(x.head, vincentYaw, spot, m), x)),
                ("turned-the-wrong-way (+yaw)", x => Pure(CT_FrameHints.SpotFromHead(x.head, -x.headYaw, spot, m), x)),
                ("vector reversed (head minus spot)", x => Pure(CT_FrameHints.SpotFromHead(spot, x.headYaw, x.head, m), x)),
                ("turn sign reversed", x => CT_FrameHints.Classify(Right(x), x.found, -x.turnBy, r, yawUnit)),
                ("turn of the face, not the frame", x => CT_FrameHints.Classify(Right(x), x.found, Mathf.DeltaAngle(x.headYaw, hisYaw), r, yawUnit)),
            };
            int turnRows = rows.Count(x => IsTurn(HintCases[x.c].expected));
            Check(turnRows == 4 * HintHeadings.Length, at + $"the table has turn-left and turn-right rows at every heading: {turnRows}");
            foreach (var (name, kindOf) in mistakes)
            {
                var caught = rows.Where(x => kindOf(x) != HintCases[x.c].expected).ToList();
                if (name == "turn sign reversed")
                    Check(caught.Count(x => IsTurn(HintCases[x.c].expected)) == turnRows, at + $"with the turn's sign reversed, every turn row is wrong at every heading: {caught.Count(x => IsTurn(HintCases[x.c].expected))} of {turnRows}");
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
            Check(!w.ViewingPlanted && !w.overlay.enabled && w.OverlayAlpha == 0f && w.EdgeStrength == 0f, at + "PLANTED, THE VISITOR OUTSIDE THE DISC: no picture" + Seen());
            Stand(spot + heading * Vector3.right * (w.foundRadius - 0.02f) * m, hisYaw);
            Check(w.ViewingPlanted && w.overlay.enabled && w.OverlayAlpha == 1f, at + "planted, the visitor just inside foundRadius: the picture" + Seen());
            Stand(spot + heading * Vector3.right * (w.foundRadius + w.leaveMargin + 0.03f) * m, hisYaw);
            Check(!w.ViewingPlanted && !w.overlay.enabled, at + "planted, just outside it: gone" + Seen());
            Stand(spot, hisYaw + w.foundYawDegrees + w.leaveYawMargin + 3f);
            Check(!w.ViewingPlanted && !w.overlay.enabled, at + "planted, on the spot but the face turned away from his heading: no picture" + Seen());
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
            Hold(spot + heading * Vector3.forward * 1.0f * m, 0f);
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
                before.text + (Active(key) && letter != null ? $" {{{letter.text}}} {after.text}" : ""),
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
            void ExpectHint(CT_FrameHint kind, string what)
            {
                Tick(1f);
                var (t, l) = CT_FrameQuest.TextFor(kind);
                var (st, sl, rows) = OnPlate();
                Check(quest.Hint == kind && ui.HintVisible && st == t && sl == l && rows == 2 && ui.HintTitle == t && ui.HintLine == l,
                    at + $"{what}: \"{st}\" / \"{sl}\" ({rows} rows, visible {ui.HintVisible})");
                ExpectAboveTheFrame(what.Split(':')[0]);
            }
            void ExpectNoHint(string what)
            {
                Tick(1f);
                Check(quest.Hint == CT_FrameHint.None && !ui.HintVisible && quest.HintLine == null, at + $"{what}: no hint (visible {ui.HintVisible})");
            }
            Check(new[] { false, true }.All(held => new[] { false, true }.All(look => new[] { false, true }.All(seen => CT_FrameQuest.HintFor(held, true, false, look, seen) == CT_FrameHint.PlantedWrong)))
                  && CT_FrameQuest.TextFor(CT_FrameHint.PlantedWrong) == (CT_FrameQuest.TitleNotHere, CT_FrameQuest.LineTryAgain),
                at + $"planted wrong is E whatever the hand and the trigger: \"{CT_FrameQuest.TitleNotHere}\" / \"{CT_FrameQuest.LineTryAgain}\"");
            carry.Take(); Hold(spot + heading * Vector3.forward * 1.0f * m, 0f);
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
            carry.LetGo();
            ExpectNoHint("NOT IN A HAND (let go, going back to its rest), NOT PLANTED");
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
            Check(!carry.Held && !carry.Planted && his.HintVisible && !quest.VincentHintPutAway, at + "VINCENT'S HINT, the frame not in a hand: his hint shows");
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
            Check(!w.ViewingPlanted && back <= 1f, at + $"stepped off the spot, no longer looking through it: his hint is back within a second ({back:F2} s)");
            carry.Take(); Hold(spot + heading * Vector3.forward * 1.0f * m, 0f);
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

        /// <summary>The model against the prefab, measured from the mesh itself (Tools~/make_perspective_frame.py builds it;
        /// CT_FrameSetup copies its lengths). The plant anchor, the leg colliders and the opening quads are placed from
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
