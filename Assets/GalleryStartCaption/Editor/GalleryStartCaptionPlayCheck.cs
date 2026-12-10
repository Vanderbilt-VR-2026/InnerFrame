using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace InnerFrame.Gallery.EditorTools.Tests
{
    /// <summary>
    /// The start caption beside Vincent's self-portrait (GalleryStartCaption), in Play mode in the real Gallery, offline.
    /// Six Play sessions: the caption off (a baseline) and on, at rigScale 1 / worldScale 1 (the Gallery as it ships: it has
    /// no world scale of its own), and at the Café's 1 / 1.125 and 0.8 / 0.9 (#237). The scales are applied to the open scene
    /// in memory before Play: the XR Origin's scale, and every other root scaled about the origin. Nothing is saved.
    ///
    /// In each "on" session it checks:
    /// - The caption reads the line made from GalleryExperience.NextStop through PaintingNames, read back from its Text:
    ///   with no mode chosen; hidden in Explore Freely; again in Follow Vincent; the second stop once the first is complete;
    ///   hidden when every stop is complete.
    /// - It hangs beside VanGogh_Portrait, flat on the wall.
    /// - Seen from where #248 stops a visitor (the trail's end 1.2 m out, and 1.95 m), it covers neither the portrait nor
    ///   The Bedroom's frame, nor the portrait's own label, his words or his hint.
    ///
    /// In both sessions, Vincent's hint (on a first visit, and with the controls tutorial done), his subtitles and, away from
    /// him, the instruction arbitration are recorded at the same moments, and the "on" values are compared against the "off".
    ///
    /// Menu: InnerFrame > Gallery > Run Start Caption Play Check.
    /// Batch: -executeMethod InnerFrame.Gallery.EditorTools.Tests.GalleryStartCaptionPlayCheck.RunBatch -gscOut &lt;dir&gt; (no -quit).
    /// Writes &lt;dir&gt;/play-check.txt, which ends with "RESULT: N passed, M failed", and &lt;dir&gt;/renders/*.png.
    /// </summary>
    [InitializeOnLoad]
    public static class GalleryStartCaptionPlayCheck
    {
        const string GalleryPath = "Assets/Scenes/Gallery.unity";
        const string KActive = "GalleryStartCaptionPlay.active", KOut = "GalleryStartCaptionPlay.out", KRun = "GalleryStartCaptionPlay.run",
                     KPending = "GalleryStartCaptionPlay.pending", KLog = "GalleryStartCaptionPlay.log", KBase = "GalleryStartCaptionPlay.baseline.";
        const float HungFrameHeight = 1.104f;   // the portrait's frame renderers as the Gallery hangs them (measured in Play at worldScale 1)
        const float EyeHeight = 1.6f;           // a standing visitor's eyes at rigScale 1 (DesktopTestRig, GalleryWelcomeChecks)
        static readonly (float rig, float world, bool on)[] Runs =
        {
            (1f, 1f, false), (1f, 1f, true),
            (1f, 1.125f, false), (1f, 1.125f, true),
            (0.8f, 0.9f, false), (0.8f, 0.9f, true),
        };

        static GalleryStartCaptionPlayCheck()
        {
            if (!SessionState.GetBool(KActive, false)) return;
            int run = SessionState.GetInt(KRun, 0);
            // On every domain load, so also before the Gallery loads in Play: the caption's bootstrap (AfterSceneLoad) reads it.
            GalleryStartCaption.Enabled = run >= Runs.Length || Runs[run].on;
            // offline: stop NetworkSession's Photon join, as GalleryCardPlayCheck and GalleryLayoutPlayCheck do
            SceneManager.sceneLoaded += (s, m) => new GameObject("Offline (start caption check)").AddComponent<global::CardCheckOffline>();
            EditorApplication.playModeStateChanged += PlayModeChanged;
            if (SessionState.GetBool(KPending, false) && !EditorApplication.isPlayingOrWillChangePlaymode) EditorApplication.delayCall += Next;
        }

        [MenuItem("InnerFrame/Gallery/Run Start Caption Play Check")]
        static void RunFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Begin(Path.GetFullPath("Logs/GalleryStartCaption"));
        }

        public static void RunBatch()
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, "-gscOut");
            Begin(i >= 0 && i + 1 < a.Length ? a[i + 1] : Path.GetFullPath("Logs/GalleryStartCaption"));
        }

        static void Begin(string dir)
        {
            Directory.CreateDirectory(Path.Combine(dir, "renders"));
            SessionState.SetString(KOut, dir);
            SessionState.SetString(KLog, $"# GalleryStartCaptionPlayCheck {DateTime.Now:yyyy-MM-dd HH:mm}, Unity {Application.unityVersion}, Play mode, offline\n");
            for (int r = 0; r < Runs.Length; r++) SessionState.EraseString(KBase + r);
            SessionState.SetInt(KRun, 0);
            SessionState.SetBool(KActive, true);
            SessionState.SetBool(KPending, true);
            Next();
        }

        static void PlayModeChanged(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(KActive, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                var go = new GameObject("Start caption play check");
                Object.DontDestroyOnLoad(go);
                go.AddComponent<Runner>().index = SessionState.GetInt(KRun, 0);
            }
            else if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(KPending, false)) EditorApplication.delayCall += Next;
        }

        // Each run in its own Play session, so nothing (tutorial progress, the visit) carries from one to the next.
        static void Next()
        {
            if (!SessionState.GetBool(KPending, false) || EditorApplication.isPlayingOrWillChangePlaymode) return;
            SessionState.SetBool(KPending, false);
            int run = SessionState.GetInt(KRun, 0);
            if (run >= Runs.Length) { Finish(); return; }
            Prepare(Runs[run].rig, Runs[run].world);
            GalleryStartCaption.Enabled = Runs[run].on;
            EditorApplication.EnterPlaymode();
        }

        /// <summary>The Gallery at a world scale and a rig scale, in memory: every root scaled about the origin (the floor stays
        /// at y = 0), then the XR Origin set to the rig scale. Never saved.</summary>
        static void Prepare(float rig, float world)
        {
            var scene = EditorSceneManager.OpenScene(GalleryPath, OpenSceneMode.Single);
            foreach (var root in scene.GetRootGameObjects())
            {
                root.transform.position *= world;
                root.transform.localScale *= world;
            }
            var origin = Object.FindAnyObjectByType<XROrigin>(FindObjectsInactive.Include);
            if (origin == null) return;
            var parent = origin.transform.parent;
            origin.transform.localScale = Vector3.one * (rig / (parent != null ? parent.lossyScale.x : 1f));
        }

        static void Finish()
        {
            SessionState.SetBool(KActive, false);
            GalleryStartCaption.Enabled = true;
            string log = SessionState.GetString(KLog, "");
            var lines = log.Split('\n');
            int passes = lines.Count(l => l.StartsWith("PASS ")), failures = lines.Count(l => l.StartsWith("FAIL "));
            int done = lines.Count(l => l.StartsWith("  (run "));
            if (done != Runs.Length) { log += $"FAIL all {Runs.Length} runs finished (only {done})\n"; failures++; }
            string result = $"RESULT: {passes} passed, {failures} failed";
            log += "\n" + result + "\n";
            string dir = SessionState.GetString(KOut, Path.GetFullPath("Logs/GalleryStartCaption"));
            File.WriteAllText(Path.Combine(dir, "play-check.txt"), log);
            Debug.Log($"[GalleryStartCaptionPlayCheck] {result} ({Path.Combine(dir, "play-check.txt")})");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);   // drop the scaled Gallery: never saved
            if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
        }

        // ---------------------------------------------------------------------------------------------- one Play session
        public class Runner : MonoBehaviour
        {
            public int index;
            readonly StringBuilder log = new StringBuilder();
            readonly Dictionary<string, string> vincent = new Dictionary<string, string>();
            readonly List<string> errors = new List<string>();
            IEnumerator steps;
            object waiting;
            float began;
            bool ended;
            Camera lens;

            (float rig, float world, bool on) R => Runs[index];
            string At => $"[rigScale {R.rig}, worldScale {R.world}, caption {(R.on ? "on" : "off")}] ";
            static float Now => Time.realtimeSinceStartup;
            static object Seconds(float s) => Now + s;
            void Check(bool ok, string what) => log.AppendLine((ok ? "PASS " : "FAIL ") + At + what);
            void Info(string what) => log.AppendLine("  " + what);

            void OnEnable() => Application.logMessageReceived += Logged;
            void OnDisable() => Application.logMessageReceived -= Logged;
            void Logged(string message, string stack, LogType type)
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert
                    || message.Contains("[GalleryStartCaption]")) errors.Add($"{type}: {message.Split('\n')[0]}");
            }

            void Start()
            {
                began = Now;
                log.AppendLine($"\n## run {index + 1}/{Runs.Length}: rigScale {R.rig}, worldScale {R.world}, caption {(R.on ? "ON" : "OFF (the baseline)")}");
                steps = Steps();
            }

            // The steps by hand, not as a coroutine: an exception is a FAIL and the run still ends, instead of hanging.
            void Update()
            {
                if (ended) return;
                if (Now - began > 240f) { Check(false, "the run ends within 240 s (it hung)"); End(); return; }
                if (waiting is float until && Now < until) return;
                try
                {
                    if (!steps.MoveNext()) { End(); return; }
                    waiting = steps.Current;
                }
                catch (Exception e)
                {
                    Check(false, $"no exception ({e.GetType().Name}: {e.Message} {e.StackTrace?.Split('\n').FirstOrDefault()?.Trim()})");
                    End();
                }
            }

            void End()
            {
                ended = true;
                var ours = errors.Where(e => e.Contains("GalleryStartCaption")).ToList();
                Check(ours.Count == 0, $"no error or warning from GalleryStartCaption ({ours.Count}{(ours.Count > 0 ? ": " + ours[0] : "")})");
                Info($"other errors logged in this session: {errors.Count - ours.Count}" +
                     string.Concat(errors.Except(ours).Take(3).Select(e => "\n    " + e)));
                if (lens != null) Destroy(lens.gameObject);
                log.AppendLine($"  (run {index + 1} took {Now - began:F1} s)");
                SessionState.SetString(KLog, SessionState.GetString(KLog, "") + log);
                SessionState.SetInt(KRun, index + 1);
                SessionState.SetBool(KPending, true);
                EditorApplication.ExitPlaymode();
            }

            IEnumerator Steps()
            {
                // ---- arrival: the Gallery, Vincent's portrait with his caption, and (on) this feature's caption
                GameObject speaker = null;
                VanGoghCaption his = null;
                VG_DialogueUI hisUI = null;
                float t0 = Now;
                while (Now - t0 < 30f)
                {
                    speaker = GameObject.Find("VanGogh_Portrait");
                    his = speaker != null ? speaker.GetComponentInChildren<VanGoghCaption>(true) : null;
                    hisUI = his != null ? his.GetComponentInChildren<VG_DialogueUI>(true) : null;
                    if (SceneManager.GetActiveScene().name == PaintingNames.Gallery && Camera.main != null && hisUI != null && !SceneFader.IsFading) break;
                    yield return null;
                }
                if (hisUI == null) { Check(false, "the Gallery loads with VanGogh_Portrait and his dialogue UI within 30 s"); yield break; }
                var desktop = Object.FindAnyObjectByType<DesktopTestRig>();
                if (desktop != null) desktop.enabled = false;   // the check moves the head; nothing else may
                var head = Camera.main.transform;
                var origin = Object.FindAnyObjectByType<XROrigin>(FindObjectsInactive.Include);
                var captions = Object.FindObjectsByType<GalleryStartCaption>(FindObjectsSortMode.None);
                if (R.on) Check(captions.Length == 1 && captions[0].gameObject.scene == SceneManager.GetActiveScene(), $"the Gallery has one start caption ({captions.Length})");
                else Check(captions.Length == 0, $"caption off: the Gallery made none, so this run is the Gallery without the feature ({captions.Length})");
                var caption = captions.FirstOrDefault();

                var portrait = speaker.transform;
                Vector3 into = Vector3.ProjectOnPlane(portrait.forward, Vector3.up).normalized, toLeft = Vector3.Cross(Vector3.up, into);
                var slot = GameObject.Find("Slot_SelfPortrait");
                var frame = slot != null ? slot.transform : portrait;
                var frameBox = Extent(frame.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled), portrait.position, toLeft, into);
                float k = (frameBox.top - frameBox.bottom) / HungFrameHeight;
                Info($"scale took: XR Origin {(origin != null ? origin.transform.lossyScale.y : -1f):F3}, the portrait's frame {frameBox.top - frameBox.bottom:F3} m tall " +
                     $"(k = {k:F3}, expect {R.world:F3}); its renderers: {string.Join(", ", frame.GetComponentsInChildren<MeshRenderer>().Select(r => r.name))}");
                Check(Mathf.Abs(k - R.world) < 0.01f, $"the world scale reached Play: the portrait's frame is {k:F3} times the shipped one");

                var order = VG_StoryOrder.Load();
                var stops = order != null ? order.stops.Where(s => s.ready).Select(s => s.scene).ToList() : new List<string>();
                Check(stops.Count >= 2 && !GalleryExperience.HasChosen && GalleryExperience.NextStop == stops[0],
                    $"arrival: no mode chosen, the next stop is the story order's first ({GalleryExperience.NextStop}; ready stops {string.Join(", ", stops)})");

                // ---- no mode chosen yet: shown
                if (R.on)
                {
                    t0 = Now; while (Now - t0 < 5f && !Shown(caption)) yield return null;
                    Read(caption, true, "no mode chosen yet (the picker open)");
                }
                else yield return Seconds(0.5f);

                // ---- Explore Freely, with the picker's own button: hidden
                var arrival = new global::GalleryCardPlayCheck.FirstArrivalChoice();
                t0 = Now;
                while (!arrival.Ready())
                {
                    if (Now - t0 > 25f) { Check(false, "the first-visit picker opens and its Explore Freely button chooses it"); yield break; }
                    yield return null;
                }
                Check(GalleryExperience.HasChosen && GalleryExperience.Selected == GalleryExperience.Mode.Free, "Explore Freely chosen with the picker's own button");
                if (R.on)
                {
                    t0 = Now; while (Now - t0 < 5f && !Hidden(caption)) yield return null;
                    Check(Hidden(caption), $"Explore Freely: hidden (#248 draws no trail there either; alpha {Alpha(caption):F2})");
                }
                else yield return Seconds(0.5f);

                // ---- Follow Vincent: shown again, the first stop
                GalleryExperience.Select(GalleryExperience.Mode.Guided);
                if (R.on)
                {
                    t0 = Now; while (Now - t0 < 5f && !Shown(caption)) yield return null;
                    Read(caption, true, "Follow Vincent");
                }
                else yield return Seconds(0.5f);

                // ---- where #248 stops a visitor at the portrait: the trail's end (1.2 m out) and "near" (1.95 m), looking at him
                float eye = EyeHeight * R.rig;
                Vector3 Stand(float metres) { var p = portrait.position + into * metres; return new Vector3(p.x, eye, p.z); }
                Vector3 trailEnd = Stand(1.2f), near = Stand(1.95f);
                head.SetPositionAndRotation(trailEnd, Quaternion.LookRotation(portrait.position - trailEnd));
                yield return Seconds(1f);   // his hint shows within 4 m (VanGoghCaption.BoxHint) and fades in
                hisUI.Snap();               // his panel, placed now in front of this head: the same moment in both runs
                yield return null; yield return null; yield return null;
                Record("hint", hisUI);   // a first visit: the controls tutorial's prompts hold his hint back (VanGoghCaption.BoxHint)
                var tutorial = InnerFrame.Tutorial.TutorialManager.Instance;
                vincent["hint.tutorialPrompt"] = (tutorial != null && tutorial.HasAvailablePrompt).ToString();

                // A visitor who has done the controls tutorial: his own hint ("Hold B to ask Vincent") shows. Done in both runs.
                if (tutorial != null)
                    foreach (InnerFrame.Tutorial.TutorialStep step in Enum.GetValues(typeof(InnerFrame.Tutorial.TutorialStep))) tutorial.Complete(step);
                t0 = Now; while (Now - t0 < 5f && !hisUI.HintVisible) yield return null;
                yield return Seconds(0.5f);   // its fade done
                hisUI.Snap();
                yield return null; yield return null; yield return null;
                Check(hisUI.HintVisible, $"his hint shows once the controls tutorial is done, so it can be compared and measured (\"{hisUI.HintLine}\")");
                Record("hintAfterTutorial", hisUI);
                Vector3[] hisHint = hisUI.HintVisible ? Corners(Plate(hisUI)) : null;   // only what the visitor can see

                his.Words("I painted this face in Paris, with a mirror instead of a model.");
                t0 = Now; while (Now - t0 < 5f && !hisUI.SpokenWordsVisible) yield return null;
                yield return Seconds(0.5f);   // the words' fade (0.2 s) done
                Record("words", hisUI);
                Vector3[] hisWords = hisUI.SpokenWordsVisible ? Corners(WordsPanel(hisUI)) : null;
                his.Words(null);

                if (R.on && caption != null && caption.Sign != null)
                {
                    var plate = Plate(caption.Sign);
                    var c = Corners(plate);
                    Placement(c, frameBox, portrait.position, toLeft, into, k);
                    var bedroom = new[] { "Frame_Bedroom", "Painting_TheBedroom" }.Select(GameObject.Find).Where(g => g != null)
                        .SelectMany(g => g.GetComponentsInChildren<MeshRenderer>()).ToList();
                    Check(bedroom.Count > 0, $"The Bedroom's frame and canvas found to measure against ({bedroom.Count} renderers)");
                    var portraitPoints = Points(frame.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled)).ToList();
                    var bedroomPoints = Points(bedroom).ToList();
                    var card = GameObject.Find("SelfPortrait Introduction");
                    var placard = card != null ? card.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(t => t.name == "Placard") : null;
                    foreach (var (label, from) in new[] { ("the trail's end, 1.2 m out", trailEnd), ("1.95 m out, the edge of #248's \"near\"", near) })
                    {
                        OnScreen(label, from, portrait.position, c, portraitPoints, bedroomPoints, placard != null ? Corners(placard) : null,
                               label.StartsWith("the trail") ? hisWords : null, label.StartsWith("the trail") ? hisHint : null);
                    }
                    Shot($"run{index + 1}-trail-end", trailEnd, Vector3.Lerp(portrait.position, (c[0] + c[2]) / 2f, 0.5f));
                    Shot($"run{index + 1}-near", near, Vector3.Lerp(portrait.position, (c[0] + c[2]) / 2f, 0.5f));
                }

                // ---- away from him (over 4 m, so his hint goes): does anything count the caption as a competing instruction?
                var away = new Vector3(0f, eye, 0f);
                head.SetPositionAndRotation(away, Quaternion.LookRotation(-into));
                yield return Seconds(1f);
                vincent["away.instructionBusy"] = WayfindingHint.InstructionBusy().ToString();
                vincent["away.dialogueViews"] = VG_DialogueUI.ActiveViews.Count(v => v != null && v.isActiveAndEnabled).ToString();
                vincent["away.hisHintVisible"] = hisUI.HintVisible.ToString();
                if (R.on) Info($"away (room centre, {Vector3.Distance(away, portrait.position):F2} m from him): caption shown {Shown(caption)}, " +
                               $"InstructionBusy {vincent["away.instructionBusy"]}, dialogue views {vincent["away.dialogueViews"]}");
                Compare();

                // ---- progress: the second stop, then every stop complete
                string first = GalleryExperience.NextStop;
                GalleryExperience.ReportStoryComplete(first);
                yield return null; yield return null;
                string second = GalleryExperience.NextStop;
                if (R.on)
                {
                    Check(second != null && second != first, $"{first} complete: the next stop is {second}");
                    Read(caption, true, $"{first} complete (a second stop named)");
                }
                while (GalleryExperience.NextStop != null)
                {
                    string stop = GalleryExperience.NextStop;
                    if (R.on && stop != second) Info($"next stop {stop}: reads \"{string.Join(" | ", Texts(caption))}\"");
                    GalleryExperience.ReportStoryComplete(stop);
                    yield return null;
                    if (GalleryExperience.NextStop == stop) { Check(false, $"{stop} can be reported complete"); break; }
                }
                if (R.on)
                {
                    t0 = Now; while (Now - t0 < 5f && !Hidden(caption)) yield return null;
                    Check(GalleryExperience.AllComplete && Hidden(caption),
                        $"all {GalleryExperience.CompletedCount} stops complete: hidden (alpha {Alpha(caption):F2})");
                }
            }

            // ---------------------------------------------------------------------------------------------- the caption
            static CanvasGroup Group(GalleryStartCaption c) => c != null && c.Sign != null ? c.Sign.DisplayCanvas.GetComponent<CanvasGroup>() : null;
            static float Alpha(GalleryStartCaption c) { var g = Group(c); return g != null ? g.alpha : 0f; }
            static bool Shown(GalleryStartCaption c) => c != null && c.Sign != null && c.Sign.Visible && Alpha(c) >= 0.99f
                && c.Sign.DisplayCanvas.enabled && c.Sign.DisplayCanvas.gameObject.activeInHierarchy;
            static bool Hidden(GalleryStartCaption c) => c == null || c.Sign == null || (!c.Sign.Visible && Alpha(c) <= 0.01f);

            /// <summary>What the visitor can read on the plate: its Text components that draw something, other than the glyph of a
            /// control on it (the close button every hint plate gets from VG_PanelInteraction, whose "×" is not the caption's words).</summary>
            static List<Text> Lines(GalleryStartCaption c) => c == null || c.Sign == null ? new List<Text>() :
                c.Sign.DisplayCanvas.GetComponentsInChildren<Text>(false)
                    .Where(t => t.enabled && t.gameObject.activeInHierarchy && t.color.a > 0.01f && !string.IsNullOrEmpty(t.text)
                                && t.GetComponentInParent<Selectable>() == null)
                    .ToList();
            static List<string> Texts(GalleryStartCaption c) => Lines(c).Select(t => t.text).ToList();
            static string Controls(GalleryStartCaption c) => c == null || c.Sign == null ? "" : string.Join(", ",
                c.Sign.DisplayCanvas.GetComponentsInChildren<Selectable>(false).Select(s => $"{s.name} \"{string.Join("", s.GetComponentsInChildren<Text>(false).Select(t => t.text))}\""));

            /// <summary>The line the brief asks for, made here from NextStop and PaintingNames (not from the caption's own code).</summary>
            static string Expected()
            {
                string next = GalleryExperience.NextStop;
                return next == null ? null : string.Format(GalleryExperience.CompletedCount == 0 ? GalleryStartCaption.StartsLine : GalleryStartCaption.ContinuesLine,
                    PaintingNames.Title(next));
            }

            void Read(GalleryStartCaption c, bool shown, string when)
            {
                Canvas.ForceUpdateCanvases();
                var lines = Lines(c);
                var texts = lines.Select(t => t.text).ToList();
                string expected = Expected();
                int rows = lines.Count == 1 ? lines[0].cachedTextGenerator.lineCount : 0;
                bool raw = GalleryExperience.NextStop != null && PaintingNames.Title(GalleryExperience.NextStop) == GalleryExperience.NextStop;
                Check(shown == Shown(c) && texts.Count == 1 && texts[0] == expected && rows == 1 && !raw,
                    $"{when}: shown {Shown(c)}, its Text reads \"{string.Join(" | ", texts)}\" on {rows} line(s); " +
                    $"from NextStop {GalleryExperience.NextStop} through PaintingNames: \"{expected}\" (controls on the plate: {Controls(c)})");
            }

            // ---------------------------------------------------------------------------------------------- where it hangs
            struct Box { public float left, bottom, top, wall; }

            /// <summary>Renderers' own boxes in the portrait's frame: the edge on the viewer's left, bottom, top and back.</summary>
            static Box Extent(IEnumerable<Renderer> renderers, Vector3 centre, Vector3 toLeft, Vector3 into)
            {
                var b = new Box { left = float.NegativeInfinity, top = float.NegativeInfinity, bottom = float.PositiveInfinity, wall = float.PositiveInfinity };
                foreach (var p in Points(renderers))
                {
                    var d = p - centre;
                    b.left = Mathf.Max(b.left, Vector3.Dot(d, toLeft));
                    b.top = Mathf.Max(b.top, d.y); b.bottom = Mathf.Min(b.bottom, d.y);
                    b.wall = Mathf.Min(b.wall, Vector3.Dot(d, into));
                }
                return b;
            }

            static IEnumerable<Vector3> Points(IEnumerable<Renderer> renderers)
            {
                foreach (var r in renderers)
                {
                    var box = r.localBounds;
                    for (int i = 0; i < 8; i++)
                        yield return r.localToWorldMatrix.MultiplyPoint3x4(box.center + Vector3.Scale(box.extents,
                            new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f)));
                }
            }

            void Placement(Vector3[] c, Box frame, Vector3 centre, Vector3 toLeft, Vector3 into, float k)
            {
                float near = c.Min(p => Vector3.Dot(p - centre, toLeft)), far = c.Max(p => Vector3.Dot(p - centre, toLeft));
                float low = c.Min(p => p.y - centre.y), high = c.Max(p => p.y - centre.y);
                Vector3 mid = (c[0] + c[2]) / 2f;
                float gap = near - frame.left;
                Check(near > frame.left && Mathf.Abs(gap - 0.25f * k) < 0.01f,
                    $"beside VanGogh_Portrait: the whole plate on the viewer's left of the frame, {gap:F3} m from its edge (the wall labels' gap 0.25 x {k:F3} = {0.25f * k:F3}); plate {far - near:F3} x {high - low:F3} m");
                float centreY = mid.y, designed = centre.y + frame.bottom + 0.328f * k;   // the wall labels' 1.45 m at the shipped hang
                Check(Mathf.Abs(centreY - designed) < 0.01f && low >= frame.bottom && high <= frame.top,
                    $"at the wall labels' height: centre {centreY:F3} m above the floor (frame bottom + 0.328 x k = {designed:F3}), inside the frame's height {centre.y + frame.bottom:F3}..{centre.y + frame.top:F3}");
                Vector3 normal = Vector3.Cross(c[1] - c[0], c[3] - c[0]).normalized;   // up x right: out of the wall, into the room
                float tilt = Vector3.Angle(normal, into);
                Check(tilt < 0.5f, $"flat on the wall, facing the room: {tilt:F2} deg from the portrait's facing");
                bool hit = Physics.Raycast(mid + into * 0.3f, -into, out var wall, 1f, ~0, QueryTriggerInteraction.Ignore);
                float off = hit ? wall.distance - 0.3f : float.NaN;
                var inside = Physics.OverlapBox(mid, new Vector3((far - near) / 2f, (high - low) / 2f, 0.004f), Quaternion.LookRotation(-into),
                    ~0, QueryTriggerInteraction.Ignore);
                Check(hit && off > 0.005f && off < 0.06f * k && inside.Length == 0,
                    $"{off * 100f:F1} cm in front of the wall ({(hit ? wall.collider.name : "no collider behind it")}; designed 3 x {k:F3} cm), " +
                    $"no collider inside the plate ({string.Join(", ", inside.Select(x => x.name))})");
            }

            // ---------------------------------------------------------------------------------------------- on screen
            void OnScreen(string label, Vector3 from, Vector3 lookAt, Vector3[] caption, List<Vector3> portrait, List<Vector3> bedroom,
                        Vector3[] card, Vector3[] hisWords, Vector3[] hisHint)
            {
                if (lens == null)
                {
                    lens = new GameObject("Start caption check lens").AddComponent<Camera>();
                    lens.enabled = false;
                }
                lens.fieldOfView = 90f; lens.aspect = 1f; lens.nearClipPlane = 0.05f;   // 90 x 90 degrees: the overlaps don't depend on it
                lens.transform.SetPositionAndRotation(from, Quaternion.LookRotation(lookAt - from));
                var cap = Seen(caption, out bool capFront);
                var pic = Seen(portrait, out bool picFront);
                var bed = Seen(bedroom, out bool bedFront);
                Vector3 mid = (caption[0] + caption[2]) / 2f;
                float distance = Vector3.Distance(from, mid);
                float turn = Vector3.Angle(lookAt - from, mid - from);
                float elevation = Mathf.Asin((mid.y - from.y) / distance) * Mathf.Rad2Deg;
                // corners run bottom-left, top-left, top-right, bottom-right: up x right points out of the wall, toward the reader
                float incidence = Vector3.Angle(-Vector3.Cross(caption[1] - caption[0], caption[3] - caption[0]), mid - from);
                float height = Vector3.Distance(caption[0], caption[1]);
                Info($"from {label} (eye {from.y:F2} m, lens 90x90 deg looking at the portrait's centre):");
                Info($"  caption x {cap.xMin:F3}..{cap.xMax:F3} y {cap.yMin:F3}..{cap.yMax:F3}; portrait x {pic.xMin:F3}..{pic.xMax:F3} y {pic.yMin:F3}..{pic.yMax:F3}; " +
                     $"The Bedroom x {bed.xMin:F3}..{bed.xMax:F3} y {bed.yMin:F3}..{bed.yMax:F3}");
                Info($"  the caption {distance:F2} m away, {turn:F1} deg from his centre, {elevation:+0.0;-0.0} deg from eye level, read {incidence:F1} deg off square, " +
                     $"its plate {2f * Mathf.Atan(height / 2f / distance) * Mathf.Rad2Deg:F2} deg tall; fully in this 90 deg view: {cap.xMin >= 0f && cap.xMax <= 1f && cap.yMin >= 0f && cap.yMax <= 1f}");
                Check(capFront && picFront && !Overlap(cap, pic), $"from {label}: covers no part of the portrait (gap {Gap(cap, pic):F3} of the view's width)");
                Check(capFront && bedFront && !Overlap(cap, bed), $"from {label}: covers no part of The Bedroom's frame (gap {Gap(cap, bed):F3})");
                if (card != null)
                {
                    var c = Seen(card, out bool cardFront);
                    Check(cardFront && !Overlap(cap, c), $"from {label}: covers no part of the portrait's own wall label (gap {Gap(cap, c):F3})");
                }
                if (hisWords != null && hisWords.Length == 4)
                {
                    var w = Seen(hisWords, out bool f);
                    Check(f && !Overlap(cap, w), $"from {label}: does not lie under his words, panel x {w.xMin:F3}..{w.xMax:F3} y {w.yMin:F3}..{w.yMax:F3} (gap {Gap(cap, w):F3})");
                }
                if (hisHint != null && hisHint.Length == 4)
                {
                    var h = Seen(hisHint, out bool f);
                    Check(f && !Overlap(cap, h), $"from {label}: does not lie under his hint, plate x {h.xMin:F3}..{h.xMax:F3} y {h.yMin:F3}..{h.yMax:F3} (gap {Gap(cap, h):F3})");
                }
            }

            Rect Seen(IEnumerable<Vector3> world, out bool inFront)
            {
                float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                inFront = true;
                foreach (var p in world)
                {
                    var v = lens.WorldToViewportPoint(p);
                    if (v.z <= lens.nearClipPlane) inFront = false;
                    x0 = Mathf.Min(x0, v.x); y0 = Mathf.Min(y0, v.y); x1 = Mathf.Max(x1, v.x); y1 = Mathf.Max(y1, v.y);
                }
                return Rect.MinMaxRect(x0, y0, x1, y1);
            }

            static bool Overlap(Rect a, Rect b) => a.xMin < b.xMax && b.xMin < a.xMax && a.yMin < b.yMax && b.yMin < a.yMax;
            static float Gap(Rect a, Rect b) => Mathf.Max(b.xMin - a.xMax, a.xMin - b.xMax, b.yMin - a.yMax, a.yMin - b.yMax);

            void Shot(string name, Vector3 from, Vector3 lookAt)
            {
                var cam = new GameObject("Start caption check shot").AddComponent<Camera>();
                cam.CopyFrom(Camera.main);
                cam.enabled = false;
                cam.fieldOfView = 70f;
                cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(lookAt - from));
                var rt = new RenderTexture(1600, 1000, 24);
                // The first picture of a session drew the portrait's frame empty: the editor skips a shader variant still compiling.
                bool async = ShaderUtil.allowAsyncCompilation;
                ShaderUtil.allowAsyncCompilation = false;
                cam.targetTexture = rt; cam.aspect = 1.6f; cam.Render();
                ShaderUtil.allowAsyncCompilation = async;
                var prior = RenderTexture.active; RenderTexture.active = rt;
                var tex = new Texture2D(1600, 1000, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0); tex.Apply();
                string path = Path.Combine(SessionState.GetString(KOut, "Logs/GalleryStartCaption"), "renders", name + ".png");
                File.WriteAllBytes(path, tex.EncodeToPNG());
                RenderTexture.active = prior; cam.targetTexture = null;
                Destroy(tex); Destroy(rt); Destroy(cam.gameObject);
                Info($"picture: renders/{name}.png");
            }

            // ---------------------------------------------------------------------------------------------- Vincent, on against off
            static RectTransform Plate(VG_DialogueUI ui) => ui.LayoutRoot.GetComponentInChildren<VG_Hint>(true)?.transform.Find("Plate") as RectTransform;
            static RectTransform Plate(WayfindingHint sign) => sign.LayoutRoot.GetComponentInChildren<VG_Hint>(true)?.transform.Find("Plate") as RectTransform;
            static RectTransform WordsPanel(VG_DialogueUI ui) => ui.LayoutRoot.GetComponentInChildren<VG_DialogueBox>(true)?.transform.Find("Panel") as RectTransform;
            static Vector3[] Corners(RectTransform t)
            {
                var c = new Vector3[4];
                if (t != null) t.GetWorldCorners(c); else return Array.Empty<Vector3>();
                return c;
            }
            static string V(Vector3 v) => string.Format(CultureInfo.InvariantCulture, "{0:F4} {1:F4} {2:F4}", v.x, v.y, v.z);

            /// <summary>His panel as the visitor sees it: placement mode, the hint's words and state, the words' text and
            /// visibility, and where the canvas, the hint's plate and the words' panel are in the world.</summary>
            void Record(string moment, VG_DialogueUI ui)
            {
                string p = moment + ".";
                vincent[p + "followHead"] = ui.FollowHead.ToString();
                vincent[p + "hintLine"] = ui.HintLine ?? "(none)";
                vincent[p + "hintVisible"] = ui.HintVisible.ToString();
                vincent[p + "hintDismissed"] = ui.HintDismissed.ToString();
                vincent[p + "speaking"] = ui.IsSpeaking.ToString();
                vincent[p + "wordsVisible"] = ui.SpokenWordsVisible.ToString();
                var box = ui.LayoutRoot.GetComponentInChildren<VG_DialogueBox>(true);
                vincent[p + "words"] = box == null ? "(none)" : string.Join(" / ", box.GetComponentsInChildren<Text>(false)
                    .Where(t => t.enabled && !string.IsNullOrEmpty(t.text)).Select(t => t.text.Replace("\n", " ")));
                var canvas = ui.DisplayCanvas.transform;
                vincent[p + "canvasPosition"] = V(canvas.position);
                vincent[p + "canvasRotation"] = V(canvas.rotation.eulerAngles);
                vincent[p + "hintPlate"] = string.Join(" ", Corners(Plate(ui)).Select(V));
                vincent[p + "wordsPanel"] = string.Join(" ", Corners(WordsPanel(ui)).Select(V));
            }

            void Compare()
            {
                string key = KBase + index / 2;
                string now = string.Join("\n", vincent.Select(kv => kv.Key + "\t" + kv.Value));
                if (!R.on)
                {
                    SessionState.SetString(key, now);
                    Info($"Vincent, caption off (the baseline), {vincent.Count} values:\n    " + now.Replace("\n", "\n    "));
                    return;
                }
                var before = SessionState.GetString(key, "").Split('\n').Where(l => l.Contains('\t'))
                    .ToDictionary(l => l.Split('\t')[0], l => l.Split('\t')[1]);
                if (before.Count == 0) { Check(false, "a caption-off run at these scales to compare Vincent with"); return; }
                foreach (var moment in new[] { "hint", "hintAfterTutorial", "words", "away" })
                {
                    var keys = vincent.Keys.Where(x => x.StartsWith(moment + ".")).ToList();
                    var differ = keys.Where(x => !before.TryGetValue(x, out var was) || !Same(was, vincent[x])).ToList();
                    Check(differ.Count == 0 && keys.Count > 0 && keys.Count == before.Keys.Count(x => x.StartsWith(moment + ".")),
                        $"Vincent's {(moment == "hint" ? "hint, at the portrait, a first visit" : moment == "hintAfterTutorial" ? "hint, at the portrait, the controls tutorial done" : moment == "words" ? "subtitles, at the portrait" : "panels and the instruction arbitration, away from him")} " +
                        $"unchanged against the caption-off run: {keys.Count} values ({string.Join(", ", keys.Select(x => x.Substring(moment.Length + 1)))})" +
                        string.Concat(differ.Select(x => $"; {x}: off \"{(before.TryGetValue(x, out var was) ? was : "-")}\" on \"{vincent[x]}\"")));
                }
                Info($"Vincent, caption on, {vincent.Count} values:\n    " + now.Replace("\n", "\n    "));
            }

            /// <summary>Equal words, or numbers within 1 mm (or 0.01 deg).</summary>
            static bool Same(string a, string b)
            {
                if (a == b) return true;
                var x = a.Split(' '); var y = b.Split(' ');
                if (x.Length != y.Length) return false;
                for (int i = 0; i < x.Length; i++)
                {
                    if (!float.TryParse(x[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float u) ||
                        !float.TryParse(y[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) return false;
                    float d = Mathf.Abs(u - v);
                    if (d > 0.001f && Mathf.Abs(d - 360f) > 0.01f) return false;
                }
                return true;
            }
        }
    }
}
