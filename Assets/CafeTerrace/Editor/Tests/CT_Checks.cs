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
    /// the scene at the layout's scale and at the scale the layout is about to move to. Edit mode only.</summary>
    public static class CT_FrameCheck
    {
        /// <summary>The only branch on which "no shared file modified" is asked: the one that must not touch them.</summary>
        public const string Branch = "feat/cafe-perspective-frame";
        static readonly string[] Shared = { "CT_Layout.asset", "CT_Bootstrap.cs", "CT_ExitTrigger.cs", "CafeTerrace.unity" };
        const float Mm = 0.001f;

        static List<string> log;
        static int passed, failures;

        static void Check(bool ok, string what) { log.Add((ok ? "PASS " : "FAIL ") + what); if (ok) passed++; else failures++; }
        static void Skip(string what) => log.Add("SKIP " + what);

        public static int Run(string path)
        {
            log = new List<string>(); passed = failures = 0;
            try
            {
                Prefab();
                Numbers();
                SharedFiles();
                InScene(null, null);          // the layout as it is
                InScene(1f, 1.125f);          // the scale the layout is moving to: nothing may be baked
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

            Check(quest.State == CT_FrameStep.TakeTheFrame && quest.HintTitle == "Take the frame" && quest.LastLine == CT_FrameQuest.LineTake, at + $"the steps start at \"{quest.HintTitle}\" with Vincent's first line");
            var head = new GameObject("CT_CheckHead").transform; w.Head = head;
            Quaternion heading = cafe.PainterPose.rotation; Vector3 spot = cafe.PainterPose.position, eyeUp = Vector3.up * 1.6f * m;
            void Hold(Vector3 headOnGround, float turned)
            {
                head.position = headOnGround + eyeUp;
                carry.transform.SetPositionAndRotation(head.position + heading * Quaternion.Euler(0f, turned, 0f) * new Vector3(0f, -0.1f, 0.45f) * m, heading * Quaternion.Euler(10f, turned, 4f));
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
            Check(quest.State == CT_FrameStep.FindThePainting && quest.HintTitle == "Find where the painting is" && quest.LastLine == CT_FrameQuest.LineFind, at + "taking it moves the steps to \"Find where the painting is\"");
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
            Check(quest.State == CT_FrameStep.NightWithoutBlack && quest.HintTitle == "A night without black" && quest.LastLine == CT_FrameQuest.LinePlantedRight, at + "and the steps end at \"A night without black\"");
            Check(entered.SequenceEqual(new[] { CT_FrameStep.FindThePainting, CT_FrameStep.NightWithoutBlack }), at + $"the steps were entered in order, each once: {string.Join(", ", entered)}");
            Check(quest.LinesGiven == 4 && CT_FrameQuest.PlaceholderLines.Length == 4, at + $"four lines given to Vincent in all: {quest.LinesGiven}");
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
