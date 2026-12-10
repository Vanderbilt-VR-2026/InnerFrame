using System;
using System.Collections.Generic;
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

namespace InnerFrame.CafeTerrace
{
    /// <summary>
    /// The Café's task guidance (2026-12-10), in edit mode, at the layout's own scale and at 0.8 / 0.9:
    ///   - THE TASK: Vincent's first line, said before the frame is first taken, is the task (he painted this from one spot;
    ///     find where he stood), not a button; the plate shows the first step from the start (H);
    ///   - THE STEPS: the titles a visit meets come in the order of CT_FrameQuest.StepTitles, through the coffee;
    ///   - A WRONG PLANT: one line from him and E on the plate (not here; walk a little, and try again);
    ///   - THE GOLDEN GHOST on the second wrong plant, not the first; refusals and right plants not counted; once shown it
    ///     stays; his line for it, and E, A and C's line then name the golden outline; it stands at the found pose (a
    ///     frame put in it plants right), in the frame's own gold, with nothing that could stop a grab (no collider,
    ///     canvas, panel or interactable);
    ///   - POSITION ONLY: on his spot a frame turned well off his heading plants right, and then settles to the found pose;
    ///   - THE WALK OUT: the gold after 10 s of walking, he waits for the visitor once the flow sets off (CT_ExitTrigger's
    ///     source is read), and his walking lines drop the middle one when the three do not fit.
    /// NOT PROVEN (2026-12-10 demo freeze): none of these rows has had a mutant control. A green run here says the rows
    /// pass, not that they would fail on a regression. Nothing here goes through XRI or Play mode.
    /// In CT_Checks.RunAll; alone: Unity -batchmode -projectPath . -executeMethod InnerFrame.CafeTerrace.CT_GuidanceCheck.RunBatch [-ctLogDir &lt;dir&gt;]
    /// </summary>
    public static class CT_GuidanceCheck
    {
        const float Mm = 0.001f;
        static List<string> log;
        static int passed, failures;
        static void Check(bool ok, string what) { log.Add((ok ? "PASS " : "FAIL ") + what); if (ok) passed++; else failures++; }
        static void Skip(string what) => log.Add("SKIP " + what);

        public static void RunBatch()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-ctLogDir");
            string dir = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.GetFullPath("Logs/CT_checks");
            Directory.CreateDirectory(dir);
            int f;
            try { f = Run(Path.Combine(dir, "CT_guidancecheck.log")); }
            catch (Exception e) { Debug.LogError(e); f = 1; }
            Debug.Log($"[CT Guidance] {(f == 0 ? "PASS" : "FAIL")}: {f} failed; log {Path.Combine(dir, "CT_guidancecheck.log")}");
            if (Application.isBatchMode) EditorApplication.Exit(f == 0 ? 0 : 1);
        }

        public static int Run(string path)
        {
            log = new List<string>(); passed = failures = 0;
            try
            {
                Texts();
                WalkOut();
                Steps(null, null);            // the layout as it is (rigScale 1 / worldScale 1.125)
                Steps(0.8f, 0.9f);            // the scale it had before #237: nothing may be baked
                Wrong(null, null);
                Wrong(0.8f, 0.9f);
            }
            catch (Exception e) { Check(false, "the check threw: " + e); }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);   // drop the scene unsaved
                log.Add($"RESULT: {passed} passed, {failures} failed");
                File.WriteAllLines(path, log);
            }
            return failures;
        }

        // ------------------------------------------------------------------------------------------------ the texts

        static readonly string[] Controls = { "Grab", "trigger", "{A}", "Let go", "Release", "Point" };
        static bool NamesAControl(string line) => line != null && Controls.Any(c => line.IndexOf(c, StringComparison.OrdinalIgnoreCase) >= 0);

        static void Texts()
        {
            string task = CT_FrameQuest.LineTake;
            Check(task == "I painted this terrace from one spot, and one spot only. Take my frame — find where I stood." && !task.Contains("{") &&
                  !new[] { "trigger", "button", "grip", "press" }.Any(w => task.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0),
                $"THE TASK IN HIS FIRST LINE: one spot, find where he stood, and no button (\"{task}\")");
            Check(CT_FrameQuest.StepTitles.Length == 7 && CT_FrameQuest.StepTitles[0] == CT_FrameQuest.TitleTask &&
                  CT_FrameQuest.TextFor(CT_FrameHint.Untaken) == (CT_FrameQuest.TitleTask, CT_FrameQuest.LineTakeFrame),
                $"THE FIRST STEP IS ON THE PLATE BEFORE THE FRAME IS TAKEN (H): \"{CT_FrameQuest.TitleTask}\" / \"{CT_FrameQuest.LineTakeFrame}\"");
            Check(CT_FrameQuest.StepTitles.Distinct().Count() == CT_FrameQuest.StepTitles.Length && CT_FrameQuest.StepTitles.All(t => !string.IsNullOrEmpty(t) && t.Length <= 36 && !t.Contains('\n')),
                $"the step titles are seven, all different, one short row each: {string.Join(" > ", CT_FrameQuest.StepTitles)}");
            // each step, as shown: H, A, B, C, D, D with the coffee under way, D with him home
            var shown = new (string step, (string t, string l) text)[]
            {
                ("H", CT_FrameQuest.TextFor(CT_FrameHint.Untaken)), ("A", CT_FrameQuest.TextFor(CT_FrameHint.ReadyToLook)),
                ("B", CT_FrameQuest.TextFor(CT_FrameHint.Looking)), ("C", CT_FrameQuest.TextFor(CT_FrameHint.Looked)),
                ("D", CT_FrameQuest.TextFor(CT_FrameHint.PlantedRight)),
                ("D, the coffee", CT_FrameQuest.TextFor(CT_FrameHint.PlantedRight, true, CT_FinishWait.None, false, CT_CoffeeStep.AtTable)),
                ("D, he is home", CT_FrameQuest.TextFor(CT_FrameHint.PlantedRight, true, CT_FinishWait.None, false, CT_CoffeeStep.Home)),
            };
            Check(shown.Select(s => s.text.t).SequenceEqual(CT_FrameQuest.StepTitles), $"the steps' states show the step titles in order: {string.Join(" > ", shown.Select(s => s.step + " \"" + s.text.t + "\""))}");
            // the approved copy, word for word (Cici, 2026-12-10)
            var copy = new (string what, string has, string want)[]
            {
                ("look (A)", CT_FrameQuest.TextFor(CT_FrameHint.ReadyToLook).line, "Hold the trigger to look through."),
                ("plant (C)", CT_FrameQuest.TextFor(CT_FrameHint.Looked).line, "Let go to stand it here · or press {A}"),
                ("wrong plant, his line", CT_FrameQuest.LinePlantedWrong, "Not here. Walk a little, and try again."),
                ("wrong plant, the plate", CT_FrameQuest.TextFor(CT_FrameHint.PlantedWrong).title + ". " + CT_FrameQuest.TextFor(CT_FrameHint.PlantedWrong).line, "Not here. Walk a little, and try again."),
                ("two misses, his line", CT_FrameQuest.LineGhost, "Here. This is where I stood."),
                ("two misses, the plate", CT_FrameQuest.LineGoldenOutline, "Stand the frame in the golden outline."),
                ("found", CT_FrameQuest.TitleFound, "You found where he stood."),
                ("coffee", CT_Coffee.LineCoffee, "You have earned a cup. Sit a moment — the coffee here is worth the walk."),
                ("drink", CT_Coffee.LineDrink, "Good, is it not. I painted half this terrace waiting on one of those."),
                ("at the easel", CT_Coffee.LineBack, "Take your time. And when you are ready — there is a sky I would rather show you than paint. Will you come and look at it with me?"),
                ("cup in hand at Finish", CT_FrameQuest.TitleCupFirst + " / " + CT_FrameQuest.LineThenHeAsks, "Put the cup down first / Then he will ask you"),
                ("walking out", string.Join(" / ", CT_WalkTalk.PlaceholderLines), "Come. I will walk you out. / The night has more colour in it than the day. There is no black in this one — not a stroke. / This way. Keep your eyes up."),
            };
            var off = copy.Where(c => c.has != c.want).ToArray();
            Check(off.Length == 0, $"THE APPROVED COPY, word for word: {copy.Length} texts{(off.Length > 0 ? "; not: " + string.Join(" | ", off.Select(c => c.what + " \"" + c.has + "\"")) : "")}");
            // the ghost's line replaces E, A and C's only while the goal is not found; B and D keep theirs
            bool Golden(CT_FrameHint h, bool resolved) => CT_FrameQuest.TextFor(h, resolved, CT_FinishWait.None, true).line == CT_FrameQuest.LineGoldenOutline;
            var eac = new[] { CT_FrameHint.PlantedWrong, CT_FrameHint.ReadyToLook, CT_FrameHint.Looked };
            var others = ((CT_FrameHint[])Enum.GetValues(typeof(CT_FrameHint))).Except(eac).ToArray();
            Check(eac.All(h => Golden(h, false) && !Golden(h, true)) && others.All(h => !Golden(h, false))
                  && eac.All(h => CT_FrameQuest.TextFor(h, false, CT_FinishWait.None, false) == CT_FrameQuest.TextFor(h)),
                $"with the ghost standing and the goal not found, E, A and C's line is \"{CT_FrameQuest.LineGoldenOutline}\"; no other hint's, none once found, none without the ghost");
            // his voice here is Arles, September 1888: no later place or year, and the invitation names no place
            string all = string.Join(" ", CT_FrameQuest.PlaceholderLines.Concat(CT_Coffee.PlaceholderLines).Concat(CT_WalkTalk.PlaceholderLines));
            var banned = new[] { "Saint-Rémy", "Saint-Remy", "Rémy", "1889", "asylum" }.Where(b => all.IndexOf(b, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            var places = new[] { "Arles", "Starry", "Rhône", "Rhone", "Gallery", "Paris" }.Where(b => CT_Coffee.LineBack.IndexOf(b, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            Check(banned.Length == 0 && places.Length == 0, $"NO SAINT-RÉMY AND NO 1889 in his lines ({string.Join(", ", banned)}), and the invitation names no place ({string.Join(", ", places)})");

            // every text is marked for Serena
            var marked = new Dictionary<string, string[]>
            {
                ["Assets/CafeTerrace/Scripts/CT_FrameQuest.cs"] = new[] { "LineTake", "LinePlantedWrong", "LineGhost", "TitleTask", "LineTakeFrame", "TitleFind", "TitleLook", "TitleStand",
                    "LineHoldToLook", "LinePlantOrPutDown", "TitleWrong", "LineWalkOn", "LineGoldenOutline", "TitleFound", "TitleCoffee", "LineCoffeeCup", "TitleFinish", "LineFinish" },
                ["Assets/CafeTerrace/Scripts/CT_Coffee.cs"] = new[] { "LineCoffee", "LineDrink", "LineBack" },
                ["Assets/CafeTerrace/Scripts/CT_WalkTalk.cs"] = new[] { "LineCome", "LineNight", "LineThisWay" },
            };
            var unmarked = marked.SelectMany(f => { var lines = File.ReadAllLines(f.Key); return f.Value.Where(n => !lines.Any(l => l.Contains("public const string " + n + " =") && l.TrimEnd().EndsWith("// PLACEHOLDER"))); }).ToArray();
            Check(unmarked.Length == 0 && CT_FrameQuest.PlaceholderLines.Length == 6 && CT_FrameQuest.PlaceholderLines.Contains(CT_FrameQuest.LineGhost),
                $"EVERY TEXT IS A PLACEHOLDER, marked for Serena ({marked.Sum(f => f.Value.Length)} constants in 3 files){(unmarked.Length > 0 ? "; unmarked: " + string.Join(", ", unmarked) : "")}");
        }

        // ------------------------------------------------------------------------------------------------ the walk out

        /// <summary>The walk out's settings and lines. The settings are read from CT_ExitTrigger's source: its flow is built
        /// in Start, which does not run in edit mode. A text match, so it proves the line is written, not what a headset does.</summary>
        static void WalkOut()
        {
            string src = File.ReadAllText("Assets/CafeTerrace/Scripts/CT_ExitTrigger.cs");
            Check(src.Contains("Flow.goldAfter = 10f;") && !src.Contains("Flow.goldAfter = float.PositiveInfinity"),
                "THE GOLD RISES AFTER 10 S OF WALKING (CT_ExitTrigger: Flow.goldAfter = 10f; it was the far end of the walk only, about 22 s)");
            int setOff = src.IndexOf("Flow.SetOff = () => { goAt = Time.realtimeSinceStartup; Lead.Visitor =", StringComparison.Ordinal), make = src.IndexOf("void MakeLead()", StringComparison.Ordinal),
                makeEnd = make >= 0 ? src.IndexOf("Transform MakeFigure()", make, StringComparison.Ordinal) : -1;
            Check(setOff >= 0 && src.Contains("Flow.CanContinueWalk = () => GoldDue || Lead == null || Lead.CanContinueWithVisitor();") && make >= 0 && makeEnd > make
                  && src.IndexOf("Visitor", make, makeEnd - make, StringComparison.Ordinal) < 0,
                "HE WAITS FOR THE VISITOR: Lead.Visitor is set as the flow sets off and Flow.CanContinueWalk asks the lead (until GoldDue); MakeLead (shared with the room's walk) sets no visitor");
            // 2026-12-10 (fix/cafe-way-on): the gold on a wall clock from the choice, that nothing holds back
            Check(src.Contains("public const float GoldSeconds = 10f;") && src.Contains("Flow.SetOff = () => { goAt = Time.realtimeSinceStartup;")
                  && src.Contains("Flow.Walk = dt => { StepLead(dt); return GoldDue; };")
                  && src.Contains("Flow.MenuOpen = () => !(Flow.Now == VG_ExitFlow.Beat.Walking && GoldDue) && menuOpen();"),
                "THE GOLD AT 10 S OF WALL CLOCK FROM THE CHOICE: started in SetOff, it is the walk's only end, and neither his waiting (CanContinueWalk) nor the menu (MenuOpen) holds it once due");
            // the lines: all three when they fit, else the first and the last
            Check(CT_WalkTalk.Fit(new[] { 1.5f, 4.5f, 1.5f }, 0.35f, 10f).SequenceEqual(new[] { 0, 1, 2 }) && CT_WalkTalk.Fit(new[] { 2f, 7f, 2f }, 0.35f, 10f).SequenceEqual(new[] { 0, 2 })
                  && CT_WalkTalk.Fit(new[] { 1.5f, 4.5f, 1.5f }, 0.35f, float.PositiveInfinity).Length == 3,
                "his walking lines: all three when they fit the walk (8.2 s in 10), the middle one dropped when they do not (11.7 s in 10)");
            float[] reading = CT_WalkTalk.PlaceholderLines.Select(CT_FrameVoice.ReadingSeconds).ToArray();
            log.Add($"INFO at the text's reading pace ({CT_FrameVoice.SecondsPerCharacter} s a character, no voice clip) the three lines take {string.Join(" + ", reading.Select(x => x.ToString("F1")))} s + 2 gaps: " +
                    $"{CT_WalkTalk.Fit(reading, 0.35f, 10f).Length} of 3 said. With his voice the clips' own lengths decide (Play mode; not measured here).");
        }

        // ------------------------------------------------------------------------------------------------ the scene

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

        /// <summary>Everything the guidance touches, stepped by hand in edit mode at 60 Hz; the plate's titles recorded as they change.</summary>
        class Rig
        {
            public CT_Bootstrap cafe; public CT_FrameBootstrap boot; public CT_FrameCarry carry; public CT_PerspectiveFrame w; public CT_FrameQuest quest;
            public CT_FrameVoice voice; public CT_Coffee coffee; public CT_Cup cup; public CT_Parchment parchment;
            public Transform head; public float m; public string at;
            public Quaternion heading; public Vector3 spot;
            public readonly List<string> started = new List<string>(), titles = new List<string>();
            public void Tick(float seconds, Func<bool> until = null)
            {
                for (int k = 0, n = Mathf.Max(1, Mathf.RoundToInt(seconds * 60f)); k < n; k++)
                {
                    if (until != null && until()) return;
                    const float dt = 1f / 60f;
                    w.Step(dt); if (coffee != null) coffee.Step(dt); quest.Step(dt); voice.Step(dt); if (cup != null) cup.Step(dt);
                    if (carry.Returning || carry.Settling) carry.Step(dt);
                    if (parchment != null && parchment.gameObject.activeSelf) parchment.Step(dt);
                    var ui = quest.UI;
                    if (ui != null && ui.HintVisible && quest.HintTitle != null && (titles.Count == 0 || titles[titles.Count - 1] != quest.HintTitle)) titles.Add(quest.HintTitle);
                }
            }
            /// <summary>The head on the ground there (eyes 1.6 player m up), and the frame in its hand turned `turned` from his heading.</summary>
            public void Place(Vector3 headOnGround, float turned)
            {
                head.SetPositionAndRotation(headOnGround + Vector3.up * 1.6f * m, heading);
                carry.transform.SetPositionAndRotation(head.position + heading * Quaternion.Euler(0f, turned, 0f) * new Vector3(0f, -0.1f, 0.45f) * m, heading * Quaternion.Euler(10f, turned, 4f));
            }
            public void Hold(Vector3 headOnGround, float turned, float seconds = 1f) { Place(headOnGround, turned); Tick(seconds); }
        }

        static Rig Open(float? rigScale, float? worldScale, string what)
        {
            var cafe = OpenCafe(rigScale, worldScale);
            if (cafe == null) return null;
            var r = new Rig { cafe = cafe, m = cafe.layout.rigScale, at = $"[rigScale {cafe.layout.rigScale}, worldScale {cafe.layout.worldScale}] {what}: " };
            r.boot = new GameObject(nameof(CT_FrameBootstrap)).AddComponent<CT_FrameBootstrap>();
            r.carry = r.boot.Spawn(cafe);
            if (r.carry == null || r.boot.Quest == null || r.boot.Voice == null) { Check(false, r.at + "the bootstrap stands the frame with its steps and his voice"); return null; }
            r.w = r.boot.Window; r.quest = r.boot.Quest; r.voice = r.boot.Voice; r.coffee = r.boot.Coffee; r.cup = r.coffee != null ? r.coffee.Cup : null;
            r.parchment = r.boot.Parchment;
            r.w.AutoStep = false; r.quest.AutoStep = false; r.voice.AutoStep = false;
            if (r.coffee != null) r.coffee.AutoStep = false;
            if (r.cup != null) r.cup.AutoStep = false;
            if (r.parchment != null) r.parchment.AutoStep = false;
            r.head = new GameObject("CT_CheckHead").transform; r.w.Head = r.head;
            if (r.coffee != null) r.coffee.Head = r.head;
            r.heading = cafe.PainterPose.rotation; r.spot = cafe.PainterPose.position;
            r.voice.LineStarted += (t, _) => r.started.Add(t);
            return r;
        }

        static void Activate(Rig r) => r.carry.GetComponent<XRGrabInteractable>().activated.Invoke(new ActivateEventArgs());
        static void Deactivate(Rig r) => r.carry.GetComponent<XRGrabInteractable>().deactivated.Invoke(new DeactivateEventArgs());

        // ------------------------------------------------------------------------------------------------ the task and the steps

        static void Steps(float? rigScale, float? worldScale)
        {
            var r = Open(rigScale, worldScale, "the steps");
            if (r == null) return;
            var quest = r.quest; var ui = quest.UI; float m = r.m;
            // arrived: at the door, looking at Vincent and his frame
            var spawn = r.cafe.SpawnPose;
            r.head.SetPositionAndRotation(spawn.position + Vector3.up * 1.6f * m, Quaternion.LookRotation(r.carry.transform.position - (spawn.position + Vector3.up * 1.6f * m)));
            r.Tick(0.5f);
            Check(!r.carry.Held && r.carry.AtRest && quest.Hint == CT_FrameHint.Untaken && ui != null && ui.HintVisible && ui.HintTitle == CT_FrameQuest.TitleTask && ui.HintLine == CT_FrameQuest.LineTakeFrame,
                r.at + $"ARRIVED, THE FRAME UNTOUCHED: the plate shows the task as its first step, \"{ui?.HintTitle}\" / \"{ui?.HintLine}\" (hint {quest.Hint})");
            r.Tick(quest.firstLineDelay + 30f, () => r.started.Contains(CT_FrameQuest.LineTake));
            Check(r.started.FirstOrDefault() == CT_FrameQuest.LineTake && !r.carry.Held && r.carry.AtRest && quest.Hint == CT_FrameHint.Untaken,
                r.at + $"THE TASK IS SAID BEFORE THE FIRST GRAB: his first line, as the frame waits untouched, is the task ({r.started.Count} lines started: \"{r.started.FirstOrDefault()}\")");

            // the steps, as a visit goes: taken; looked through away from his spot; let go of the trigger; on his spot, looked
            // through, planted; the coffee: he walks, sets it down; drunk from and put down; he walks back, home
            r.carry.Take(); r.Hold(r.spot + r.heading * Vector3.back * 2f * m, 0f);
            Activate(r); r.Tick(1f);
            Deactivate(r); r.Tick(1f);
            Activate(r); r.Hold(r.spot, 0f);
            bool planted = r.carry.TryPlant();
            r.Tick(1f);
            Check(planted && r.w.PlantedCorrect && quest.State == CT_FrameStep.NightWithoutBlack, r.at + "planted right on his spot: found");
            if (r.coffee == null || r.cup == null) { Skip(r.at + "the coffee's and the finish's titles: no coffee in this scene"); return; }
            r.Tick(120f, () => r.coffee.Now == CT_CoffeeStep.AtTable);
            bool atTable = r.coffee.Now == CT_CoffeeStep.AtTable;
            // drunk from at the mouth, by the table, and put down: he walks back
            var facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(r.cup.Home.position - r.head.position, Vector3.up));
            var feet = new Vector3(r.cup.Home.position.x, r.coffee.HomePosition.y, r.cup.Home.position.z) + (r.coffee.StandAt - r.cup.Home.position).normalized * 0.6f * m;
            r.head.SetPositionAndRotation(feet + Vector3.up * 1.6f * m, facing);
            r.cup.Take();
            var mouth = r.head.position + Vector3.down * r.cup.mouthBelowEyes * m;
            r.cup.transform.position += mouth - r.cup.Rim.position;
            r.Tick(0.3f);
            r.cup.LetGo(); r.Tick(1f);
            r.Tick(90f, () => r.coffee.Now == CT_CoffeeStep.Home);
            r.Tick(1f);
            // 2026-12-10 (fix/cafe-way-on): was "set down, drunk from, he is home" (Home): he no longer walks back
            Check(atTable && r.cup.Sips >= 1 && r.coffee.AskedAtTable && r.coffee.Now == CT_CoffeeStep.AtTable, r.at + $"the coffee went its way: set down, taken (the drink), he asked at the table and stays there ({r.coffee.Now}, {r.cup.Sips} sip)");
            // the titles shown, in the order they first came
            // 2026-12-10: "Finish by his easel" (TitleFinish) is no step now: it was shown once he was home, and he stays at the table
            var first = CT_FrameQuest.StepTitles.Where(t => t != CT_FrameQuest.TitleFinish).Select(t => r.titles.IndexOf(t)).ToArray();
            bool inOrder = first.All(i => i >= 0) && first.Zip(first.Skip(1), (a, b) => a < b).All(x => x);
            var strangers = r.titles.Where(t => !CT_FrameQuest.StepTitles.Contains(t)).Distinct().ToArray();
            Check(inOrder && strangers.Length == 0,
                r.at + $"THE STEP TITLES CAME IN ORDER, each once first: {string.Join(" > ", r.titles)}" + (strangers.Length > 0 ? $" (not a step: {string.Join(", ", strangers)})" : ""));
        }

        // ------------------------------------------------------------------------------------------------ wrong plants and the ghost

        static void Wrong(float? rigScale, float? worldScale)
        {
            var r = Open(rigScale, worldScale, "wrong plants");
            if (r == null) return;
            var quest = r.quest; var ui = quest.UI; var w = r.w; var carry = r.carry; float m = r.m;
            Vector3 right = r.heading * Vector3.right, ahead = r.heading * Vector3.forward;
            r.Tick(quest.firstLineDelay + 0.5f);
            carry.Take(); r.Hold(r.spot + ahead * -2f * m, 0f);
            (string, string) Plate() => (ui.HintTitle, ui.HintLine);
            bool Plant(Vector3 headOnGround, float turned)
            {
                if (!carry.Held) carry.Take();
                r.Hold(headOnGround, turned, 0.5f);
                bool ok = carry.TryPlant();
                r.Tick(0.5f);
                return ok;
            }

            // 1. 1.6 m down his heading (outside PlantRadius, 1 m; it was 1.0 m when the region was 0.45): wrong. Since
            // 2026-12-10 the golden ghost comes at the FIRST wrong plant (GhostAfterMisses 1; it was 2, and this row said
            // "THE FIRST WRONG PLANT: NO GHOST"), with his line for it, and the plate names the outline and the way
            bool p1 = Plant(r.spot + ahead * 1.6f * m, 0f);
            var ghost = quest.Ghost;
            Check(p1 && !w.PlantedCorrect && w.Distance > CT_PerspectiveFrame.PlantRadius && quest.Hint == CT_FrameHint.PlantedWrong &&
                  Plate().Item1 == CT_FrameQuest.TitleWrong && Plate().Item2 == CT_FrameQuest.LineGoldenOutline + " · Go back, a step or two" && quest.LastLine == CT_FrameQuest.LineGhost + " Go back, a step or two.",
                r.at + $"1.6 M DOWN HIS HEADING: wrong, \"{Plate().Item1}\" / \"{Plate().Item2}\"; his line \"{quest.LastLine}\" ({w.Distance:F2} m)");
            Check(quest.WrongPlants == 1 && ghost != null && ghost.isActiveAndEnabled && UnityEngine.Object.FindObjectsByType<CT_FrameGhost>(FindObjectsSortMode.None).Length == 1,
                r.at + $"THE FIRST WRONG PLANT: THE GOLDEN GHOST (GhostAfterMisses {CT_FrameQuest.GhostAfterMisses}; wrong plants {quest.WrongPlants})");
            if (ghost == null) return;
            // a let-go refused (no ground below): not a plant, not counted
            carry.Take(); r.Tick(0.2f);
            carry.transform.position = r.spot + Vector3.up * 12f * m; carry.LetGo();
            r.Tick(2f, () => carry.AtRest);
            Check(!carry.Planted && carry.PlantsRefused >= 1 && quest.WrongPlants == 1 && quest.Ghost == ghost,
                r.at + $"a let-go refused (no ground within reach) is not a wrong plant: still {quest.WrongPlants}, the one ghost");

            // 2. 1.6 m to the right (it was 1.0), turned 40: the second wrong plant. The same one ghost; his line is the wrong
            // plant's (it was LineGhost here, when the ghost came at the second); the plate names the outline and the way
            bool p2 = Plant(r.spot + right * 1.6f * m, 40f);
            Check(p2 && !w.PlantedCorrect && quest.WrongPlants == 2 && quest.Ghost == ghost && ghost.isActiveAndEnabled && quest.LastLine == string.Format(CT_FrameQuest.LinePlantedWrongWay, "Go left, a step or two")
                  && Plate().Item2.EndsWith("Go left, a step or two") && UnityEngine.Object.FindObjectsByType<CT_FrameGhost>(FindObjectsSortMode.None).Length == 1,
                r.at + $"THE SECOND WRONG PLANT: the one ghost stays; his correction and the plate name the same way (\"{quest.LastLine}\"; wrong plants {quest.WrongPlants})");
            Check(Plate().Item1 == CT_FrameQuest.TitleWrong && Plate().Item2 == CT_FrameQuest.LineGoldenOutline + " · Go left, a step or two",
                r.at + $"and the plate (E) names the outline and the way, from the face: \"{Plate().Item1}\" / \"{Plate().Item2}\"");
            carry.Take(); r.Hold(r.spot + right * 1.0f * m, 0f, 0.3f);
            Check(quest.Hint == CT_FrameHint.ReadyToLook && Plate() == (CT_FrameQuest.TitleFind, CT_FrameQuest.LineGoldenOutline),
                r.at + $"taken again (A), the ghost standing: \"{Plate().Item1}\" / \"{Plate().Item2}\"");
            GhostBlocksNothing(r, ghost);

            // 3. a third wrong plant: his line for a wrong plant again, the same one ghost
            bool p3 = Plant(r.spot - ahead * 1.5f * m, 0f);
            Check(p3 && !w.PlantedCorrect && quest.WrongPlants == 3 && quest.LastLine == string.Format(CT_FrameQuest.LinePlantedWrongWay, "Go forward, a step or two") && quest.Ghost == ghost && ghost.isActiveAndEnabled
                  && UnityEngine.Object.FindObjectsByType<CT_FrameGhost>(FindObjectsSortMode.None).Length == 1,
                r.at + $"ONCE SHOWN IT STAYS: a third wrong plant keeps the one ghost, and his line is the wrong plant's again ({quest.WrongPlants} wrong plants)");

            // 4. POSITION ONLY: on his spot, the frame turned 60 degrees off his heading: right. Then it settles to the found pose
            bool found = w.FoundPose(out var foundPose);
            if (!carry.Held) carry.Take();
            r.Hold(r.spot, 60f, 0.5f);
            float heldYaw = CT_FrameCarry.Yaw(carry.transform.forward, 0f);
            bool p4 = carry.TryPlant();
            float plantedYaw = CT_FrameCarry.Yaw(carry.transform.forward, 0f);
            bool settlingAtPlant = carry.Settling;
            Check(p4 && w.PlantedCorrect && Mathf.Abs(Mathf.DeltaAngle(heldYaw, plantedYaw)) < 1f && settlingAtPlant,
                r.at + $"POSITION ONLY: on his spot, the frame held 60 degrees off his heading, plants RIGHT ({w.Distance:F2} m, {w.YawError:F0} degrees off), at the held heading at the plant, and the settle begins");
            r.Tick(w.settleSeconds + 0.3f);
            float offPose = found ? Vector3.Distance(carry.transform.position, foundPose.position) : float.NaN, offYaw = found ? Quaternion.Angle(carry.transform.rotation, foundPose.rotation) : float.NaN;
            Check(found && !carry.Settling && carry.Planted && offPose < 2f * Mm * m && offYaw < 0.1f,
                r.at + $"THE SETTLE: {w.settleSeconds} s later it stands at the found pose ({offPose / m * 1000f:F1} mm, {offYaw:F2} degrees from it), still planted");
            Check(Vector3.Distance(ghost.transform.position, foundPose.position) < 2f * Mm * m && Quaternion.Angle(ghost.transform.rotation, foundPose.rotation) < 0.1f,
                r.at + "the ghost stands at that same found pose (CT_PerspectiveFrame.FoundPose): the settled frame stands in the outline");
            // taken mid-settle, it stays where it got to (nothing moves a frame in a hand)
            carry.Take(); r.Hold(r.spot, -60f, 0.5f);
            bool again = carry.TryPlant(); bool wasSettling = carry.Settling;
            r.Tick(w.settleSeconds * 0.4f);
            carry.Take();
            Vector3 takenAt = carry.transform.position;
            for (int k = 0; k < 30; k++) carry.Step(1f / 60f);
            Check(again && wasSettling && !carry.Settling && Vector3.Distance(carry.transform.position, takenAt) < 1e-5f,
                r.at + "taken again mid-settle: the settle stops, and the frame in the hand is not moved");
            // 5. the ghost's own pose, worked out apart from FoundPose; and a frame put in it plants right
            GhostPose(r, ghost);
            Check(w.PlantedCorrect && quest.Resolved && quest.WrongPlants == 3 && quest.Ghost == ghost && ghost.isActiveAndEnabled,
                r.at + $"planted right: the ghost stays, and right plants are not counted ({quest.WrongPlants})");
        }

        /// <summary>The ghost stands where a right plant stands: worked out here from his spot and heading, the ground under
        /// it, and the frame's own spikes; and a frame put in it, the head on his spot, plants right.</summary>
        static void GhostPose(Rig r, CT_FrameGhost ghost)
        {
            float m = r.m; var carry = r.carry;
            float hisYaw = r.heading.eulerAngles.y;
            Vector3 over = r.spot + r.heading * Vector3.forward * 0.45f * m;
            float tips = -carry.plantAnchor.localPosition.y;
            // the floor a visitor can stand on (a teleport area) first, as CT_FrameCarry.StandPose takes it; else the highest
            var below = Physics.RaycastAll(over + Vector3.up * 2f * m, Vector3.down, 6f * m, ~0, QueryTriggerInteraction.Ignore)
                .Where(h => !h.collider.transform.IsChildOf(carry.transform) && h.collider.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>() == null).ToArray();
            var walkable = below.Where(h => h.collider.GetComponentInParent<UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation.TeleportationArea>() != null).ToArray();
            float ground = (walkable.Length > 0 ? walkable : below).Select(h => h.point.y).DefaultIfEmpty(float.NaN).Max();
            Vector3 want = new Vector3(over.x, ground + tips * m, over.z);
            var g = ghost.transform;
            float off = Vector3.Distance(g.position, want), yaw = Mathf.Abs(Mathf.DeltaAngle(g.eulerAngles.y, hisYaw)), tilt = Vector3.Angle(g.up, Vector3.up);
            Check(!float.IsNaN(ground) && off < 2f * Mm * m && yaw < 0.1f && tilt < 0.1f && Mathf.Abs(g.lossyScale.x - carry.transform.lossyScale.x) < 1e-4f,
                r.at + $"THE GHOST'S POSE IS THE FOUND POSE: {off / m * 1000f:F1} mm from a frame stood {0.45f} m ahead of his spot on the walkable ground, " +
                       $"{yaw:F2} degrees from his heading, {tilt:F2} degrees from upright, at the frame's scale");
            var spikes = g.TransformPoint(carry.plantAnchor.localPosition);
            Check(Mathf.Abs(spikes.y - ground) < 0.02f * m, r.at + $"it stands on the ground: its spike tips {(spikes.y - ground) / m * 100f:F1} cm from it");
            // a frame put exactly in it, the head on his spot: planted right
            carry.Take();
            r.head.SetPositionAndRotation(r.spot + Vector3.up * 1.6f * m, r.heading);
            carry.transform.SetPositionAndRotation(g.position + Vector3.up * 0.3f * m, g.rotation);
            r.Tick(0.5f);
            bool planted = carry.TryPlant();
            r.Tick(0.2f);
            Check(planted && r.w.PlantedCorrect && Vector3.Distance(carry.transform.position, g.position) < 2f * Mm * m,
                r.at + $"A FRAME PUT IN THE GHOST, the head on his spot: it plants right, where the ghost stands ({r.w.Distance:F2} m, {r.w.YawError:F1} degrees)");
            // what it is drawn with: the frame's own meshes and gold, the lantern glass's shader (so it is in the build)
            var frameMeshes = (carry.transform.Find("Model") ?? carry.transform).GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh).Where(x => x != null).ToArray();
            var ghostMeshes = ghost.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh).ToArray();
            var lantern = AssetDatabase.LoadAssetAtPath<Material>("Assets/CafeTerrace/Materials/CT_LanternGlass.mat");
            Check(ghost.Parts > 0 && ghostMeshes.Length == frameMeshes.Length && ghostMeshes.All(frameMeshes.Contains) && ghost.Material != null && lantern != null &&
                  ghost.Material.shader == lantern.shader && ghost.Material.shader.name == CT_FrameGhost.ShaderName && ghost.Gold == r.w.foundEdge,
                r.at + $"drawn with the frame's own meshes ({ghost.Parts}), in the frame's found gold {ghost.Gold}, with the lantern glass's shader {ghost.Material?.shader?.name} (in the build through CT_LanternGlass.mat)");
        }

        /// <summary>Nothing on the ghost can stop a grab: no collider (physics and XRI's casters go through it), no canvas,
        /// graphic or panel (VG_PanelInteraction), not an interactable; on Ignore Raycast. Through XRI: CT_GuidancePlayCheck.</summary>
        static void GhostBlocksNothing(Rig r, CT_FrameGhost ghost)
        {
            var all = ghost.GetComponentsInChildren<Component>(true);
            var blockers = all.Where(c => c is Collider || c is Canvas || c is Graphic || c is VG_PanelInteraction || c is XRBaseInteractable || c is UnityEngine.EventSystems.BaseRaycaster).ToArray();
            var layers = ghost.GetComponentsInChildren<Transform>(true).Select(t => t.gameObject.layer).Distinct().ToArray();
            Check(blockers.Length == 0 && layers.SequenceEqual(new[] { 2 }),
                r.at + $"THE GHOST CAN STOP NO GRAB: no collider, canvas, graphic, panel, raycaster or interactable on it ({string.Join(", ", blockers.Select(b => b.GetType().Name))}); layer Ignore Raycast");
            // a ray through its top bar, from behind it: physics meets nothing of it
            var bar = r.carry.transform.Find("Colliders/Bar_Top");
            Vector3 barAt = ghost.transform.TransformPoint(r.carry.transform.InverseTransformPoint(bar.position));
            var ray = new Ray(barAt - r.heading * Vector3.forward * 0.6f * r.m, r.heading * Vector3.forward);
            var hits = Physics.RaycastAll(ray, 1.5f * r.m, ~0, QueryTriggerInteraction.Collide);
            Check(!hits.Any(h => h.collider.transform.IsChildOf(ghost.transform)), r.at + $"a ray through its top bar meets nothing of it ({hits.Length} hits, none the ghost's)");
        }
    }
}
