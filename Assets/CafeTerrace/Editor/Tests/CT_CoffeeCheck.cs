using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using InnerFrame.CafeTerrace.EditorTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace InnerFrame.CafeTerrace
{
    /// <summary>
    /// The coffee at the end of the Café (CT_Coffee, CT_Cup, Resources/CT_Cup.prefab), in edit mode, at the layout's own
    /// scale and at the one it had before #237 (rigScale 0.8 / worldScale 0.9): the prefab and Serena's cup in it by
    /// reference; the table he sets it on (no floor within the rig's reach of its top) and the cup's place on it; his way
    /// there; the plant right that starts it; its colliders, triggers in a hand and solid on the table, both ways; the
    /// drink zone at the mouth, any way round; the level; his lines; the way back; and the delay of Charlyne's ask (a
    /// stand-in VG_ExitFlow, gated as CT_ExitTrigger's is in Play mode): the cup in a hand, or Vincent away, and nothing
    /// else, said on the hint plate. Through XRI's own interactor, in Play mode, is CT_CoffeePlayCheck.
    /// In CT_Checks.RunAll; alone: Unity -batchmode -projectPath . -executeMethod InnerFrame.CafeTerrace.CT_CoffeeCheck.RunBatch [-ctLogDir &lt;dir&gt;]
    /// </summary>
    public static class CT_CoffeeCheck
    {
        const float Mm = 0.001f;
        /// <summary>The rig climbs walls up to 0.55 m and is stopped at 0.60 m (SN_Layout.cs:71, measured 2026-11-09 at
        /// the 0.8 rig; its step offset is not scaled with the rig). A table top 0.60 m or more above every floor the
        /// rig's capsule can stand on beside it cannot be climbed.</summary>
        public const float RigBlockedAt = 0.60f;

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
            try { f = Run(Path.Combine(dir, "CT_coffeecheck.log")); }
            catch (Exception e) { Debug.LogError(e); f = 1; }
            Debug.Log($"[CT Coffee] {(f == 0 ? "PASS" : "FAIL")}: {f} failed; log {Path.Combine(dir, "CT_coffeecheck.log")}");
            if (Application.isBatchMode) EditorApplication.Exit(f == 0 ? 0 : 1);
        }

        public static int Run(string path)
        {
            log = new List<string>(); passed = failures = 0;
            try
            {
                Prefab();
                Texts();
                InScene(null, null);          // the layout as it is (rigScale 1 / worldScale 1.125)
                InScene(0.8f, 0.9f);          // the scale it had before #237: nothing may be baked
                Gate(null, null);
                Gate(0.8f, 0.9f);
                Optional();
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);   // drop the scene unsaved
                log.Add($"RESULT: {passed} passed, {failures} failed");
                File.WriteAllLines(path, log);
            }
            return failures;
        }

        // ------------------------------------------------------------------------------------------------ the prefab

        static void Prefab()
        {
            var prefab = Resources.Load<GameObject>(CT_Coffee.CupPrefabName);
            Check(prefab != null, $"the cup's prefab resolves: Resources/{CT_Coffee.CupPrefabName}");
            if (prefab == null) return;
            var root = prefab.transform;
            Check(root.GetComponentsInChildren<Transform>(true).All(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) == 0)
                  && prefab.GetComponent<CT_Cup>() == null, "no missing scripts in the prefab, and no script of ours on it (CT_Coffee adds CT_Cup)");
            var grab = prefab.GetComponent<XRGrabInteractable>(); var body = prefab.GetComponent<Rigidbody>();
            Check(grab != null && body != null && grab.movementType == XRBaseInteractable.MovementType.Kinematic && !grab.throwOnDetach && !grab.useDynamicAttach
                  && body.isKinematic && !body.useGravity && grab.attachTransform == root.Find("Grip") && root.Find("RimCentre") != null && root.Find("Model/Coffee") != null,
                "it is grabbed as the parchment is (kinematic, never thrown, no dynamic attach), held at its Grip; it has its RimCentre and its Coffee");
            Check(root.localScale == Vector3.one, $"the prefab is built at scale 1 (player metres): {root.localScale}");

            // Serena's cup by reference: her mesh and her two textures, the very assets, and no copy of them in the Café
            var cup = root.Find("Model/Cup");
            var filter = cup != null ? cup.GetComponent<MeshFilter>() : null; var renderer = cup != null ? cup.GetComponent<MeshRenderer>() : null;
            string meshPath = filter != null && filter.sharedMesh != null ? AssetDatabase.GetAssetPath(filter.sharedMesh) : "";
            var textures = renderer != null ? renderer.sharedMaterials.Select(mt => mt != null ? AssetDatabase.GetAssetPath(mt.GetTexture("_BaseMap")) : "").ToArray() : new string[0];
            Check(meshPath == CT_CoffeeSetup.CupModelPath && AssetDatabase.AssetPathToGUID(meshPath) == "10459a780fcda4425a59f94fadcf9873"
                  && textures.SequenceEqual(new[] { CT_CoffeeSetup.CupTexturePath, CT_CoffeeSetup.RimTexturePath }),
                $"SERENA'S CUP, BY REFERENCE: the mesh is her OBJ's ({meshPath}), the textures are hers ({string.Join(", ", textures)})");
            var copies = AssetDatabase.FindAssets("Small_Ceramic_Cup", new[] { CT_FrameAssets.Root })
                .Concat(AssetDatabase.FindAssets("Blue_Ceramic", new[] { CT_FrameAssets.Root }))
                .Concat(AssetDatabase.FindAssets("Cobalt_Rim", new[] { CT_FrameAssets.Root })).Distinct().Select(AssetDatabase.GUIDToAssetPath).ToList();
            Check(copies.Count == 0, $"no copy of her cup or its textures under {CT_FrameAssets.Root}{(copies.Count > 0 ? ": " + string.Join(", ", copies) : "")}");
            if (filter == null || filter.sharedMesh == null || renderer == null) return;

            // measured on the imported mesh, as placed in the prefab: upright, its base's centre on the origin, the size made
            var mesh = filter.sharedMesh;
            var toRoot = root.worldToLocalMatrix * cup.localToWorldMatrix;
            var v = mesh.vertices.Select(p => toRoot.MultiplyPoint3x4(p)).ToArray();
            float yMin = v.Min(p => p.y), yMax = v.Max(p => p.y), xMid = (v.Min(p => p.x) + v.Max(p => p.x)) / 2f, zMid = (v.Min(p => p.z) + v.Max(p => p.z)) / 2f;
            Check(Mathf.Abs(yMin) < 0.5f * Mm && Mathf.Abs(xMid) < 0.5f * Mm && Mathf.Abs(zMid) < 0.5f * Mm && Mathf.Abs(yMax - 0.145f * CT_Cup.ModelScale) < Mm,
                $"MEASURED, NOT ASSUMED: in the prefab the cup stands upright on the origin, {yMax * 100f:F2} cm tall (0.145 m x {CT_Cup.ModelScale}), base at {yMin * 1000f:F2} mm, centred ({xMid * 1000f:F2}, {zMid * 1000f:F2}) mm");
            // the profile the coffee's surface is sized by, against her wall's own vertices (model metres)
            var model = root.Find("Model");
            var toModel = model.worldToLocalMatrix * cup.localToWorldMatrix;
            var (_, wall, rim, _) = CT_CoffeeSetup.CupMesh();
            var mv = mesh.vertices;
            var wallV = mesh.GetIndices(wall).Distinct().Select(k => toModel.MultiplyPoint3x4(mv[k])).Where(p => new Vector2(p.x, p.z).magnitude > 0.03f && p.y <= 0.135f + Mm).ToArray();
            float worst = wallV.Select(p => Mathf.Abs(new Vector2(p.x, p.z).magnitude - CT_Cup.RadiusAt(p.y))).DefaultIfEmpty(float.NaN).Max();
            Check(wallV.Length > 20 && worst < 1.5f * Mm,
                $"CT_Cup.Profile is her wall: {wallV.Length} wall vertices within {worst * 1000f:F2} mm of the profile's radius at their height (model m)");
            Check(CT_CoffeeSetup.LowestY(mesh, rim) > CT_CoffeeSetup.LowestY(mesh, wall) && renderer.sharedMaterials.Length == 2
                  && renderer.sharedMaterials[wall] != null && renderer.sharedMaterials[wall].name == "CT_Cup" && renderer.sharedMaterials[rim] != null && renderer.sharedMaterials[rim].name == "CT_CupRim",
                $"the wall wears CT_Cup and the rim (sub-mesh {rim}, the higher) CT_CupRim");
            // the coffee's surface stays inside the wall at every level, under the rim
            bool inside = true; string levels = "";
            foreach (float level in new[] { 1f, 2f / 3f, 1f / 3f, 0.01f })
            {
                float h = CT_Cup.SurfaceHeight(level), r = CT_Cup.RadiusAt(h) * CT_Cup.DiscFill;
                inside &= h >= CT_Cup.EmptyHeight - 1e-6f && h <= CT_Cup.FullHeight + 1e-6f && r < CT_Cup.RadiusAt(h) && r > 0.9f * CT_Cup.RadiusAt(h) && h < 0.135f;
                levels += $" {level:F2}: {h * 100f:F1} cm, r {r * 100f:F2} cm;";
            }
            Check(inside, $"at every level the coffee's surface is inside the wall, under the rim (model m):{levels}");
            var box = root.Find("Collider")?.GetComponent<BoxCollider>();
            var bb = box != null ? new Bounds(root.InverseTransformPoint(box.transform.TransformPoint(box.center)), box.size) : new Bounds();
            Check(box != null && !box.isTrigger && Mathf.Abs(bb.min.y) < Mm && Mathf.Abs(bb.max.y - yMax) < Mm
                  && Mathf.Abs(bb.max.x - v.Max(p => p.x)) < Mm && Mathf.Abs(bb.min.x - v.Min(p => p.x)) < Mm && Mathf.Abs(bb.max.z - v.Max(p => p.z)) < Mm,
                $"its one collider is solid as built and wraps the cup: {bb.min * 100f} to {bb.max * 100f} cm");
            // lit by the table's top, on the Café's own shader
            var light = CT_CoffeeSetup.TableLight(out int sampled);
            var mats = new[] { CT_CoffeeSetup.CupMaterialPath, CT_CoffeeSetup.RimMaterialPath, CT_CoffeeSetup.CoffeeMaterialPath }.Select(AssetDatabase.LoadAssetAtPath<Material>).ToArray();
            bool lit = mats.All(mt => mt != null && mt.shader.name == CT_CoffeeSetup.PaintedShader && mt.GetFloat("_VertexLight") == 0f)
                       && Close(mats[0].GetColor("_Tint"), light) && Close(mats[1].GetColor("_Tint"), light) && Close(mats[2].GetColor("_Tint"), light * CT_CoffeeSetup.CoffeeColour)
                       && mats[0].GetFloat("_Cull") == (float)UnityEngine.Rendering.CullMode.Off;
            Check(lit, $"its materials are on CT_Painted with no baked light of their own, tinted by the light baked into Table_09's top ({light}, {sampled} vertices); the wall seen from inside too");
            var surface = root.Find("Model/Coffee")?.GetComponent<MeshFilter>()?.sharedMesh;
            bool disc = surface != null && surface.vertices.All(p => Mathf.Abs(p.y) < 1e-6f && new Vector2(p.x, p.z).magnitude <= 0.5f + 1e-5f)
                        && Mathf.Abs(surface.vertices.Max(p => p.x) - 0.5f) < 1e-4f && surface.normals.All(n => n == Vector3.up);
            int[] t = surface != null ? surface.triangles : new int[0];
            bool up = t.Length > 0 && Enumerable.Range(0, t.Length / 3).All(k =>
                Vector3.Cross(surface.vertices[t[3 * k + 1]] - surface.vertices[t[3 * k]], surface.vertices[t[3 * k + 2]] - surface.vertices[t[3 * k]]).y > 0f);
            Check(disc && up, $"the coffee's surface is a flat disc of unit diameter facing up ({(surface != null ? surface.vertexCount : 0)} vertices)");
        }

        static bool Close(Color a, Color b) => Mathf.Abs(a.r - b.r) < 1e-3f && Mathf.Abs(a.g - b.g) < 1e-3f && Mathf.Abs(a.b - b.b) < 1e-3f;

        // ------------------------------------------------------------------------------------------------ the words

        static void Texts()
        {
            // every new word the visitor sees is a placeholder for Serena, marked so in its source
            var marked = new Dictionary<string, string[]>
            {
                ["Assets/CafeTerrace/Scripts/CT_Coffee.cs"] = new[] { "LineCoffee", "LineDrink", "LineBack" },
                ["Assets/CafeTerrace/Scripts/CT_FrameQuest.cs"] = new[] { "TitleFound", "TitleCupFirst", "TitleVincentComing", "LineThenHeAsks" },
            };
            var unmarked = new List<string>();
            foreach (var kv in marked)
            {
                var src = File.ReadAllLines(kv.Key);
                foreach (var name in kv.Value)
                {
                    var line = src.FirstOrDefault(l => l.Contains($"const string {name} ="));
                    if (line == null || !line.TrimEnd().EndsWith("// PLACEHOLDER")) unmarked.Add(name);
                }
            }
            Check(unmarked.Count == 0, $"EVERY NEW LINE AND HINT IS A PLACEHOLDER, so marked in its source: 7 constants{(unmarked.Count > 0 ? "; not: " + string.Join(", ", unmarked) : "")}");
            // 2026-12-10: it was "the one after he is back names the way on, Finish" (LineBack.Contains("Finish")). His line is
            // now the invitation, with no place and no later year in it; the way on is named by the plate once he is home (D)
            var home = CT_FrameQuest.TextFor(CT_FrameHint.PlantedRight, true, CT_FinishWait.None, false, CT_CoffeeStep.Home);
            Check(CT_Coffee.PlaceholderLines.SequenceEqual(new[] { CT_Coffee.LineCoffee, CT_Coffee.LineDrink, CT_Coffee.LineBack })
                  && (home.title + " " + home.line).Contains("Finish")
                  && !new[] { "Saint-Rémy", "Saint-Remy", "1889", "Arles", "Starry", "Gallery" }.Any(x => CT_Coffee.LineBack.IndexOf(x, StringComparison.OrdinalIgnoreCase) >= 0),
                $"three lines of his for the coffee; the one after he is back is the invitation, naming no place and no year (\"{CT_Coffee.LineBack}\"), and the plate names the way on, Finish: \"{home.title}\" / \"{home.line}\"");
            var (gt, gl) = CT_FrameQuest.TextFor(CT_FrameHint.FinishWaits);
            var (vt, vl) = CT_FrameQuest.TextFor(CT_FrameHint.FinishWaits, true, CT_FinishWait.VincentComing);
            Check(gt == CT_FrameQuest.TitleCupFirst && gl == CT_FrameQuest.LineThenHeAsks && vt == CT_FrameQuest.TitleVincentComing && vl == CT_FrameQuest.LineThenHeAsks
                  && new[] { gt, gl, vt }.All(s => !string.IsNullOrEmpty(s) && !s.Contains('\n') && !s.Contains('{')),
                $"G is one title and one line, by why the Finish waits: \"{gt}\" / \"{vt}\", then \"{gl}\"");
            // G answers whatever the frame is doing; without a wait the hints are as before
            bool g = true, before = true;
            foreach (bool held in new[] { false, true }) foreach (bool planted in new[] { false, true }) foreach (bool right in new[] { false, true })
                foreach (bool look in new[] { false, true }) foreach (bool seen in new[] { false, true }) foreach (bool refused in new[] { false, true })
                {
                    g &= CT_FrameQuest.HintFor(held, planted, right, look, seen, refused, CT_FinishWait.CupInHand) == CT_FrameHint.FinishWaits
                         && CT_FrameQuest.HintFor(held, planted, right, look, seen, refused, CT_FinishWait.VincentComing) == CT_FrameHint.FinishWaits;
                    before &= CT_FrameQuest.HintFor(held, planted, right, look, seen, refused, CT_FinishWait.None) == CT_FrameQuest.HintFor(held, planted, right, look, seen, refused);
                }
            Check(g && before, "A FINISH THAT WAITS IS ANSWERED whatever the frame is doing (G, all 64 cases); with none, every hint is as before");
            // the objective resolves: A, B and C no longer ask to find what has been found; nothing else changes
            var abc = new[] { CT_FrameHint.ReadyToLook, CT_FrameHint.Looking, CT_FrameHint.Looked };
            var rest = new[] { CT_FrameHint.None, CT_FrameHint.PlantedRight, CT_FrameHint.PlantedWrong, CT_FrameHint.Refused };
            bool resolved = abc.All(h => CT_FrameQuest.TextFor(h, true, CT_FinishWait.None) == (CT_FrameQuest.TitleFound, CT_FrameQuest.TextFor(h).line))
                            && rest.All(h => CT_FrameQuest.TextFor(h, true, CT_FinishWait.None) == CT_FrameQuest.TextFor(h))
                            && abc.Concat(rest).All(h => CT_FrameQuest.TextFor(h, false, CT_FinishWait.None) == CT_FrameQuest.TextFor(h));
            Check(resolved, $"THE OBJECTIVE RESOLVES: once planted right, A, B and C say \"{CT_FrameQuest.TitleFound}\" over their own lines; D, E, F and none, and everything before, unchanged");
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

        /// <summary>Everything the coffee touches, stepped by hand in edit mode at 60 Hz.</summary>
        class Rig
        {
            public CT_Bootstrap cafe; public CT_FrameBootstrap boot; public CT_Coffee coffee; public CT_Cup cup;
            public CT_PerspectiveFrame w; public CT_FrameQuest quest; public CT_FrameVoice voice; public CT_FrameSounds sounds; public CT_Parchment parchment;
            public Transform head, figure; public float m; public string at; public VG_ExitFlow flow;
            public readonly List<string> started = new List<string>();
            public readonly List<CT_CoffeeStep> steps = new List<CT_CoffeeStep>();
            public void Tick(float seconds, Func<bool> until = null)
            {
                for (int k = 0, n = Mathf.RoundToInt(seconds * 60f); k < n; k++)
                {
                    if (until != null && until()) return;
                    const float dt = 1f / 60f;
                    w.Step(dt); coffee.Step(dt); quest.Step(dt); voice.Step(dt); cup.Step(dt);
                    if (parchment != null && parchment.gameObject.activeSelf) parchment.Step(dt);
                    if (flow != null && flow.Now == VG_ExitFlow.Beat.Waiting) flow.Step(dt);   // past Waiting it would want a card: read, not stepped
                }
            }
        }

        static Rig Open(float? rigScale, float? worldScale, string what)
        {
            var cafe = OpenCafe(rigScale, worldScale);
            if (cafe == null) return null;
            var r = new Rig { cafe = cafe, m = cafe.layout.rigScale, at = $"[rigScale {cafe.layout.rigScale}, worldScale {cafe.layout.worldScale}] {what}" };
            r.boot = new GameObject(nameof(CT_FrameBootstrap)).AddComponent<CT_FrameBootstrap>();
            r.boot.Spawn(cafe);
            r.coffee = r.boot.Coffee;
            Check(r.coffee != null && r.coffee.Cup != null && r.boot.Quest != null && r.boot.Voice != null && r.boot.Sounds != null,
                r.at + "the bootstrap brings the coffee (CT_Coffee and its cup) with the frame");
            if (r.coffee == null || r.coffee.Cup == null || r.boot.Quest == null || r.boot.Voice == null) return null;
            r.cup = r.coffee.Cup; r.w = r.boot.Window; r.quest = r.boot.Quest; r.voice = r.boot.Voice; r.sounds = r.boot.Sounds; r.parchment = r.boot.Parchment;
            r.w.AutoStep = false; r.quest.AutoStep = false; r.voice.AutoStep = false; r.coffee.AutoStep = false; r.cup.AutoStep = false;
            if (r.parchment != null) r.parchment.AutoStep = false;
            r.head = new GameObject("CT_CheckHead").transform; r.w.Head = r.head; r.coffee.Head = r.head;
            r.figure = cafe.Vincent.transform.Find("Figure");
            r.voice.LineStarted += (t, _) => r.started.Add(t);
            r.coffee.StepEntered += s => r.steps.Add(s);
            return r;
        }

        /// <summary>The frame planted right, as a visitor does it: taken, looked through and let go of the trigger (the
        /// painting comes), looked through on his spot facing his way, planted.</summary>
        static bool PlantRight(Rig r)
        {
            var carry = r.boot.Frame; var w = r.w; float m = r.m;
            Quaternion heading = r.cafe.PainterPose.rotation; Vector3 spot = r.cafe.PainterPose.position;
            var grab = carry.GetComponent<XRGrabInteractable>();
            void Hold(Vector3 onGround)
            {
                r.head.SetPositionAndRotation(onGround + Vector3.up * 1.6f * m, heading);
                carry.transform.SetPositionAndRotation(r.head.position + heading * new Vector3(0f, -0.1f, 0.45f) * m, heading * Quaternion.Euler(10f, 0f, 4f));
                r.Tick(1f);
            }
            carry.Take();
            grab.activated.Invoke(new UnityEngine.XR.Interaction.Toolkit.ActivateEventArgs());
            Hold(spot + heading * Vector3.back * 2f * m);
            grab.deactivated.Invoke(new UnityEngine.XR.Interaction.Toolkit.DeactivateEventArgs());   // the first release: the painting
            grab.activated.Invoke(new UnityEngine.XR.Interaction.Toolkit.ActivateEventArgs());
            Hold(spot);
            bool planted = carry.TryPlant();
            r.Tick(0.1f);
            return planted && w.PlantedCorrect && r.quest.State == CT_FrameStep.NightWithoutBlack;
        }

        /// <summary>Puts the cup so its rim's centre is at `rimAt`, turned `turn`.</summary>
        static void RimAt(Rig r, Vector3 rimAt, Quaternion turn)
        {
            r.cup.transform.rotation = turn;
            r.cup.transform.position += rimAt - r.cup.Rim.position;
        }

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        static void InScene(float? rigScale, float? worldScale)
        {
            var r = Open(rigScale, worldScale, "");
            if (r == null) return;
            var cafe = r.cafe; var coffee = r.coffee; var cup = r.cup; float m = r.m; string at = r.at;
            Physics.SyncTransforms();

            // ---- before it is set down it is not in the world ----
            Check(!cup.Served && !cup.gameObject.activeSelf && !Physics.OverlapSphere(cup.Home.position, 0.3f * m).Any(c => c.transform.IsChildOf(cup.transform)),
                at + "before he sets it down the cup is not in the world: inactive, no collider at its place");
            Check(Mathf.Abs(cup.transform.lossyScale.x - m) < 1e-4f, at + $"the cup is scaled by the layout's rigScale: {cup.transform.lossyScale.x:F3}");

            // ---- the table: nowhere beside it is within the rig's climb of its top ----
            var table = cafe.World.Find("CT_Tables/Colliders/" + CT_Coffee.TableName)?.GetComponent<BoxCollider>();
            Check(table != null, at + $"{CT_Coffee.TableName} has its collider");
            if (table == null) return;
            Vector3 top = table.transform.TransformPoint(table.center + Vector3.up * table.size.y * 0.5f);
            float tableR = table.transform.TransformVector(Vector3.right * table.size.x * 0.5f).magnitude;
            var cc = UnityEngine.Object.FindAnyObjectByType<CharacterController>(FindObjectsInactive.Include);
            float capsule = cc != null ? cc.radius * Mathf.Max(cc.transform.lossyScale.x, cc.transform.lossyScale.z) : 0.1f * m;
            if (cc == null) Skip(at + "the rig's capsule radius: no CharacterController in the scene in edit mode; 0.1 x rigScale assumed");
            float reach = capsule + 0.05f;   // where the capsule can stand while touching the table's side
            // every floor beside it, cast down from half a metre above its top (a ledge above the top would let the visitor
            // step down onto it; the awning is higher than that)
            float streetY = r.coffee.HomePosition.y;
            float highest = float.NegativeInfinity; Vector3 highestAt = Vector3.zero; string highestOn = "";
            float raisedGap = float.PositiveInfinity; string raisedOn = "";
            for (int a = 0; a < 72; a++)
                for (float d = 0.01f; d <= 1.5f; d += 0.01f)
                {
                    var p = top + Quaternion.Euler(0f, a * 5f, 0f) * Vector3.forward * (tableR + d) + Vector3.up * 0.5f;
                    if (!Physics.Raycast(p, Vector3.down, out var hit, 5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.collider == table) continue;
                    if (d <= reach && hit.point.y > highest) { highest = hit.point.y; highestAt = hit.point; highestOn = hit.collider.name; }
                    if (hit.point.y > streetY + 0.05f && d < raisedGap) { raisedGap = d; raisedOn = hit.collider.name; }
                }
            float margin = top.y - highest - RigBlockedAt;
            Check(!float.IsInfinity(highest) && margin > 0f,
                at + $"THE TABLE CANNOT BE CLIMBED: {CT_Coffee.TableName}'s top is {top.y - highest:F3} m above the highest floor within the rig's reach of its side ({highestOn} at {highestAt.y:F3} m, " +
                     $"within {reach:F2} m: capsule {capsule:F2} m + 5 cm), so {margin:+0.000;-0.000} m over the {RigBlockedAt} m the rig is stopped at; the nearest raised floor ({raisedOn}) is {raisedGap:F2} m from its edge");

            float standGap = Flat(coffee.StandAt - top) - tableR;
            Vector3 toStand = coffee.StandAt - top; toStand.y = 0f; Vector3 toCup = cup.Home.position - top; toCup.y = 0f;
            Check(standGap > 0.2f && standGap < 0.6f && Vector3.Dot(toStand, toCup) > 0f,
                at + $"he stands {standGap:F2} m from the table's edge to set it down, on the cup's side of it");

            // ---- the cup's place: on the top, all of it, touching nothing else ----
            float cupR = 0.061f * CT_Cup.ModelScale * m;
            float fromCentre = Flat(cup.Home.position - top);
            // the drawn table under the cup: a temporary MeshCollider of the tables' own mesh (its flat top has no vertex
            // inside its rim), cast down at the cup's centre and at four points of its base's edge
            var tablesMesh = cafe.World.Find("CT_Tables")?.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.sharedMesh != null);
            float meshWorst = float.NaN;
            if (tablesMesh != null)
            {
                var probe = new GameObject("CT_CheckTablesProbe");
                probe.transform.SetParent(tablesMesh.transform, false);
                var mc = probe.AddComponent<MeshCollider>(); mc.sharedMesh = tablesMesh.sharedMesh;
                Physics.SyncTransforms();
                float baseR = 0.038f * CT_Cup.ModelScale * m;
                var under = new[] { Vector3.zero, Vector3.right, Vector3.left, Vector3.forward, Vector3.back }.Select(o => cup.Home.position + o * baseR).ToArray();
                var tops = under.Select(p => mc.Raycast(new Ray(p + Vector3.up * 0.3f, Vector3.down), out var h, 1f) ? h.point.y : float.NaN).ToArray();
                meshWorst = tops.Any(float.IsNaN) ? float.NaN : tops.Max(y => Mathf.Abs(y - cup.Home.position.y));
                UnityEngine.Object.DestroyImmediate(probe);
            }
            Check(Mathf.Abs(cup.Home.position.y - top.y) < Mm && fromCentre + cupR < tableR - 0.01f && meshWorst < 0.01f,
                at + $"THE CUP STANDS ON THE TABLE: its base on the collider's top ({(cup.Home.position.y - top.y) * 1000f:F1} mm), the drawn table within {meshWorst * 1000f:F1} mm of it under the whole base, " +
                     $"all of it on the top ({fromCentre:F3} + {cupR:F3} m from the centre, the top's radius {tableR:F3} m)");

            // ---- planted right: he offers, after his line for it and the painting's, then walks and sets it down ----
            Check(PlantRight(r), at + "the frame planted right, as a visitor does it: the steps reach \"A night without black\"");
            Check(coffee.Now == CT_CoffeeStep.Offering && r.parchment != null && r.parchment.Offered, at + $"COMPLETION STARTS IT: the coffee is offered ({coffee.Now}); the painting was held out on the first release");
            // ---- his way, as it is when he sets off (the frame planted right on the painter's spot): clear of everything
            // but himself, the painting he held out (put away as he leaves) and the cup (not yet set down) ----
            Physics.SyncTransforms();
            var vincentParts = cafe.Vincent.GetComponentsInChildren<Collider>(true)
                .Concat(r.parchment != null ? r.parchment.GetComponentsInChildren<Collider>(true) : new Collider[0])
                .Concat(cup.GetComponentsInChildren<Collider>(true)).ToArray();
            var way = new[] { coffee.HomePosition }.Concat(coffee.Way).ToArray();
            float closest = float.PositiveInfinity; string blocker = "";
            for (int i = 0; i + 1 < way.Length; i++)
            {
                float len = Flat(way[i + 1] - way[i]);
                for (float s = 0f; s <= len; s += 0.05f)
                {
                    var p = Vector3.Lerp(way[i], way[i + 1], len > 0f ? s / len : 0f);
                    foreach (var c in Physics.OverlapCapsule(p + Vector3.up * 0.3f, p + Vector3.up * 1.7f, 0.25f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    {
                        if (vincentParts.Contains(c)) continue;
                        float gap = Flat(c.ClosestPoint(p) - p);
                        if (gap < closest) { closest = gap; blocker = c.name; }
                    }
                }
            }
            Check(blocker == "", at + $"HIS WAY IS CLEAR: from his easel by {coffee.Way.Length} points to the table, a 0.25 m body from 0.3 to 1.7 m up meets nothing, the frame planted right included{(blocker != "" ? $"; it meets {blocker}" : "")}");
            var aliveC = cafe.Vincent.GetComponent<VincentAlive>();
            bool aliveBefore = aliveC != null && aliveC.enabled;
            string sayingWhenOff = null;
            r.coffee.StepEntered += s => { if (s == CT_CoffeeStep.Walking) sayingWhenOff = r.voice.LastLine; };
            r.Tick(90f, () => coffee.Now != CT_CoffeeStep.Offering);
            int plantLine = r.started.IndexOf(CT_FrameQuest.LinePlantedRight), paintingLine = r.started.IndexOf(CT_FrameQuest.LineOffer), offer = r.started.IndexOf(CT_Coffee.LineCoffee);
            bool afterBoth = offer > plantLine && offer > paintingLine && plantLine >= 0 && paintingLine >= 0;
            Check(afterBoth && coffee.Now == CT_CoffeeStep.Walking && sayingWhenOff == CT_Coffee.LineCoffee,
                at + $"HE OFFERS once he is quiet, after his line for the plant and the painting's line ({string.Join(" | ", r.started.Skip(Mathf.Max(0, plantLine)))}); he sets off as his offer starts ({coffee.Now})");
            Check(aliveBefore && aliveC != null && !aliveC.enabled && r.figure.localScale == Vector3.one, at + "walking, VincentAlive is off (it would turn his Figure every frame), as Charlyne's walk does");
            r.Tick(60f, () => coffee.Now == CT_CoffeeStep.AtTable);
            Physics.SyncTransforms();
            Check(coffee.Now == CT_CoffeeStep.AtTable && Flat(r.figure.position - coffee.StandAt) < 0.05f && Mathf.Abs(r.figure.position.y - coffee.HomePosition.y) < Mm,
                at + $"HE WALKS TO THE TABLE: there, {Flat(r.figure.position - coffee.StandAt) * 100f:F1} cm from where he stands to set it down, on the street ({r.steps.Count} steps: {string.Join(", ", r.steps)})");
            Vector3 faces = r.figure.forward; faces.y = 0f; Vector3 toTable = cup.Home.position - r.figure.position; toTable.y = 0f;
            Check(cup.Served && cup.gameObject.activeSelf && cup.AtHome && Vector3.Distance(cup.transform.position, cup.Home.position) < 1e-4f && r.sounds.SetDownsPlayed == 1,
                at + $"AND SETS THE CUP DOWN: it appears at its place on the table, with one set-down sound ({r.sounds.SetDownsPlayed})");
            Check(r.parchment == null || (!r.parchment.gameObject.activeSelf && coffee.ParchmentPutAway),
                at + "while he is away, the painting he held out is not left hanging where his hand was: put away");

            // ---- solid on the table, triggers in a hand, solid again on the table: both ways ----
            Physics.SyncTransforms();
            var own = cup.GetComponentsInChildren<Collider>(true);
            bool Near() => Physics.OverlapSphere(cup.Grip.position, 0.1f * m, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).Any(c => c.transform.IsChildOf(cup.transform));
            Check(!cup.CollidersAreTriggers && own.All(c => !c.isTrigger) && Near(),
                at + "ON THE TABLE THE CUP IS SOLID: XRI's near grab (a 0.1 m sphere at its grip, triggers ignored) finds it");
            // the visitor at the table, the cup in a hand
            Vector3 street = coffee.StandAt - top; street.y = 0f; street = street.normalized;
            Vector3 feet = new Vector3(cup.Home.position.x, coffee.HomePosition.y, cup.Home.position.z) + street * 0.6f * m;
            Quaternion facing = Quaternion.LookRotation(-street);
            r.head.SetPositionAndRotation(feet + Vector3.up * 1.6f * m, facing * Quaternion.Euler(60f, 0f, 0f));
            bool Grounded(out float floor)
            {
                Physics.SyncTransforms();
                var hits = Physics.SphereCastAll(r.head.position, 0.09f * m, Vector3.down, (1.6f - 0.05f) * m, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                floor = hits.Where(h => !own.Contains(h.collider)).Select(h => h.distance / m).DefaultIfEmpty(float.NaN).Min();
                return hits.Any(h => own.Contains(h.collider));
            }
            cup.Take();
            cup.transform.SetPositionAndRotation(r.head.position + Vector3.down * 0.3f * m + facing * Vector3.forward * 0.03f * m, facing);
            bool onIt = Grounded(out float floor);
            Check(cup.Held && cup.CollidersAreTriggers && own.All(c => c.isTrigger) && !onIt && !float.IsNaN(floor),
                at + $"IN A HAND ITS COLLIDER IS A TRIGGER: held under the chin, GravityProvider's cast passes it and finds the ground {floor:F2} player m down (ground truth #41)");
            foreach (var c in own) c.isTrigger = false;
            bool wouldStand = Grounded(out _);
            foreach (var c in own) c.isTrigger = true;
            Check(wouldStand, at + "and the same cast would stand the player on it were it solid: the pose is a real one");
            cup.LetGo();
            Check(cup.Returning && !cup.Held && cup.CollidersAreTriggers && own.All(c => c.isTrigger) && cup.PutDowns == 1,
                at + "let go: on its way back to the table it is still a trigger");
            for (int k = 0; k < 600 && cup.Returning; k++) cup.Step(1f / 60f);
            Physics.SyncTransforms();
            Check(cup.AtHome && Vector3.Distance(cup.transform.position, cup.Home.position) < 1e-4f && !cup.CollidersAreTriggers && own.All(c => !c.isTrigger) && Near() && r.sounds.SetDownsPlayed == 2,
                at + "BACK ON THE TABLE IT IS SOLID AGAIN: the near grab finds it there to take it again; it is set down with a sound");

            // ---- the drink zone: at the mouth, in a hand, any way round; one sip per approach ----
            var mouth = r.head.position + Vector3.down * cup.mouthBelowEyes * m;
            float R = cup.drinkRadius * m;
            int sips0 = r.sounds.SipsPlayed;
            var heights = new List<float> { cup.Coffee.localPosition.y };
            var drinkLines = new List<string>();
            r.voice.LineStarted += (t, _) => { if (t == CT_Coffee.LineDrink) drinkLines.Add(t); };
            void Hold(Vector3 rim, Quaternion turn, float seconds = 0.2f) { RimAt(r, rim, turn); r.Tick(seconds); }
            // the head leans over the cup on the table: not in a hand, no sip
            r.head.SetPositionAndRotation(cup.Rim.position + Vector3.up * (cup.mouthBelowEyes * m + 0.05f * m), facing * Quaternion.Euler(80f, 0f, 0f));
            r.Tick(0.5f);
            Check(cup.Sips == 0 && !cup.InZone, at + "the head bent over the cup on the table: no sip; only a cup in a hand is drunk from");
            r.head.SetPositionAndRotation(feet + Vector3.up * 1.6f * m, facing);
            mouth = r.head.position + Vector3.down * cup.mouthBelowEyes * m;
            cup.Take();
            Hold(mouth + facing * new Vector3(0.05f, -0.35f, 0.25f) * m, facing);
            Check(cup.Sips == 0 && cup.MouthDistance > R, at + $"held at the chest: no sip ({cup.MouthDistance / m:F2} player m from the mouth; the zone is {cup.drinkRadius} m)");
            Hold(mouth + facing * Vector3.forward * (cup.drinkRadius + 0.01f) * m, facing);
            Check(!cup.InZone && cup.Sips == 0, at + $"just outside the zone ({cup.MouthDistance / m:F3} m): no sip");
            Hold(mouth + facing * Vector3.forward * (cup.drinkRadius - 0.01f) * m, facing);
            heights.Add(cup.Coffee.localPosition.y);
            Check(cup.InZone && cup.Sips == 1 && Mathf.Abs(cup.Level - 2f / 3f) < 1e-4f && r.sounds.SipsPlayed == sips0 + 1 && coffee.LastLine == CT_Coffee.LineDrink,
                at + $"DRUNK FROM: just inside the zone ({cup.MouthDistance / m:F3} m) one sip, the level to {cup.Level:F2}, a sip's sound, and his line for it is given");
            Hold(mouth, facing, 2f);
            Check(cup.Sips == 1, at + "kept at the mouth for 2 s: still one sip");
            Hold(mouth + facing * Vector3.forward * (cup.drinkRadius + cup.rearm * 0.5f) * m, facing);
            Hold(mouth, facing);
            Check(cup.Sips == 1, at + $"out by less than {cup.rearm} m past the zone and back: still one sip (it must go further to drink again)");
            Hold(mouth + facing * Vector3.forward * (cup.drinkRadius + cup.rearm + 0.05f) * m, facing);
            Quaternion upsideDown = facing * Quaternion.Euler(180f, 0f, 0f);
            r.head.rotation = facing * Quaternion.Euler(0f, 180f, 0f);   // the head turned away: no facing test
            Hold(mouth + Vector3.left * 0.05f * m, upsideDown);
            heights.Add(cup.Coffee.localPosition.y);
            Check(cup.Sips == 2 && Mathf.Abs(cup.Level - 1f / 3f) < 1e-4f, at + "ANY WAY ROUND: away and back, upside down, the head turned the other way: a second sip");
            Hold(mouth + Vector3.down * 0.5f * m, facing);
            r.head.rotation = facing * Quaternion.Euler(-60f, 90f, 0f);
            Hold(mouth + Vector3.up * 0.03f * m, facing * Quaternion.Euler(0f, 0f, 90f));
            heights.Add(cup.Coffee.localPosition.y);
            Check(cup.Sips == 3 && cup.Level == 0f && !cup.Coffee.gameObject.activeSelf, at + "on its side, the head turned and tilted: a third sip; the cup is empty and no coffee shows");
            Hold(mouth + Vector3.down * 0.5f * m, facing);
            Hold(mouth, facing);
            r.Tick(20f);
            Check(cup.Sips == 3 && r.sounds.SipsPlayed == sips0 + 3 && drinkLines.Count == 1,
                at + $"empty, to the mouth again: nothing more (sips {cup.Sips}, sounds {r.sounds.SipsPlayed - sips0}); his line for it was said once ({drinkLines.Count})");
            Check(heights.Count == 4 && heights[0] > heights[1] && heights[1] > heights[2] && Mathf.Abs(heights[0] - CT_Cup.SurfaceHeight(1f)) < 1e-5f,
                at + $"THE LEVEL DROPS with each sip: the surface at {string.Join(", ", heights.Take(3).Select(h => (h * 100f).ToString("F1")))} cm (model), then none");

            // ---- let go after drinking: back to the table; he walks back to his easel and points to Finish ----
            r.head.SetPositionAndRotation(feet + Vector3.up * 1.6f * m, facing);
            cup.LetGo();
            r.Tick(1f);
            // 2026-12-10 (fix/cafe-way-on): taking the cup was the drink; he asked at the table and stays there. Was: "PUT DOWN, it
            // goes back to the table; drunk from and out of the hand, he walks back" (WalkingBack), "HE IS BACK AT HIS EASEL …,
            // VincentAlive on again" (Home) and "and his line points to Finish (LineBack, last); the painting is given back"
            Check(cup.AtHome && coffee.Now == CT_CoffeeStep.AtTable && coffee.AskedAtTable, at + $"PUT DOWN, it goes back to the table; he stays at the table, no walk back ({coffee.Now}, asked there {coffee.AskedAtTable})");
            Vector3 stood = r.figure.position;
            r.Tick(60f);
            Check(coffee.Now == CT_CoffeeStep.AtTable && Vector3.Distance(r.figure.position, stood) < 0.02f,
                at + $"HE STAYS BY THE TABLE: 60 s on, {Vector3.Distance(r.figure.position, stood) * 100f:F1} cm from where he stood ({coffee.Now})");
            int back = r.started.IndexOf(CT_Coffee.LineBack), drink = r.started.IndexOf(CT_Coffee.LineDrink);
            Check(back >= 0 && (drink < 0 || back < drink) && r.started.Count(l => l == CT_Coffee.LineBack) == 1,
                at + $"his question (LineBack) was said once, at the table, when the cup was first taken: before the sip's line ({back} < {drink})");
        }

        // ------------------------------------------------------------------------------------------------ the delay

        /// <summary>A stand-in for Charlyne's flow, as CT_ExitTrigger sets it: over when Finish is pressed, the card at once.</summary>
        static VG_ExitFlow StandIn(Rig r, Func<bool> pressed, Func<bool> taken)
        {
            var flow = new GameObject("CT_CheckExitFlow").AddComponent<VG_ExitFlow>();
            flow.Over = pressed; flow.Ask = () => false; flow.Offers = () => true; flow.askAfter = 0f;
            flow.MenuOpen = () => false;
            r.coffee.Gate(flow, taken);
            r.flow = flow;
            return flow;
        }

        static void Gate(float? rigScale, float? worldScale)
        {
            var r = Open(rigScale, worldScale, "THE ASK WAITS: ");
            if (r == null) return;
            var coffee = r.coffee; var cup = r.cup; float m = r.m; string at = r.at;
            bool pressed = false, taken = false;
            var flow = StandIn(r, () => pressed, () => taken);
            Check(coffee.Gated == flow, at + "the coffee gates her flow (as it does CT_ExitTrigger's once her Start has made it)");
            r.voice.Story(CT_FrameQuest.LinePlantedRight);   // the plant's line, as the steps give it
            coffee.Begin();
            r.Tick(120f, () => coffee.Now == CT_CoffeeStep.AtTable);
            Check(coffee.Now == CT_CoffeeStep.AtTable && cup.Served, at + "he has set the cup down");
            // the visitor at the table, the cup in a hand, and Finish pressed
            Vector3 feet = new Vector3(cup.Home.position.x, coffee.HomePosition.y, cup.Home.position.z) + (coffee.StandAt - cup.Home.position).normalized * 0.6f * m;
            feet.y = coffee.HomePosition.y;
            r.head.SetPositionAndRotation(feet + Vector3.up * 1.6f * m, Quaternion.LookRotation(Vector3.ProjectOnPlane(cup.Home.position - feet, Vector3.up)));
            cup.Take();
            RimAt(r, r.head.position + r.head.rotation * new Vector3(0f, -0.4f, 0.3f) * m, r.head.rotation);
            pressed = true;
            r.Tick(0.2f);
            Check(coffee.Now == CT_CoffeeStep.WalkingBack, at + "Finish pressed while he is at the table: he comes back at once");
            r.Tick(2f);
            var ui = r.quest.UI;
            // 2026-12-10: was "FINISH WITH THE CUP IN HAND: the card does not open; the hint plate says so" with FinishWait CupInHand
            // and "Put the cup down first" / "Then he will ask you". The cup asks for nothing now: what waits is his walk back only
            Check(flow.Now == VG_ExitFlow.Beat.Waiting && coffee.FinishWait == CT_FinishWait.VincentComing && r.quest.Hint == CT_FrameHint.FinishWaits
                  && ui != null && ui.HintVisible && ui.HintTitle == CT_FrameQuest.TitleVincentComing && ui.HintTitle != CT_FrameQuest.TitleCupFirst,
                at + $"FINISH WITH THE CUP IN HAND (the Finish route): the card waits only for him to walk back, never for the cup: \"{(ui != null ? ui.HintTitle : null)}\" / \"{(ui != null ? ui.HintLine : null)}\"");
            // where the plate is: in front of the head
            var plate = ui != null ? ui.LayoutRoot.GetComponentsInChildren<VG_Hint>(true).FirstOrDefault() : null;
            var plateRect = plate != null ? (plate.transform.Find("Plate") as RectTransform ?? (RectTransform)plate.transform) : null;
            if (plateRect != null)
            {
                var pc = new Vector3[4]; plateRect.GetWorldCorners(pc);
                Vector3 centre = (pc[0] + pc[2]) * 0.5f, ahead = r.head.forward; ahead.y = 0f;
                float angle = Vector3.Angle(ahead, Vector3.ProjectOnPlane(centre - r.head.position, Vector3.up)), dist = Vector3.Distance(centre, r.head.position);
                float want = Mathf.Clamp(ui.settings.distance, 0.6f, 1.8f);   // the shared UI's own, in world metres (CT_FrameQuest.PlaceHint)
                Check(angle < 30f && Mathf.Abs(dist - want) < 0.05f, at + $"the plate is in front of the head, where the visitor looks after pressing: {angle:F0} degrees off, {dist:F2} m away (the dialogue settings' {want} m)");
            }
            else Check(false, at + "the hint plate (VG_Hint) is there to be placed");
            cup.LetGo();
            r.Tick(1f);
            Check(flow.Now == VG_ExitFlow.Beat.Waiting && coffee.VincentAway && coffee.FinishWait == CT_FinishWait.VincentComing && ui.HintTitle == CT_FrameQuest.TitleVincentComing,
                at + $"the cup put down, he is still on his way back: the card waits, and the plate says why: \"{ui.HintTitle}\"");
            r.Tick(60f, () => flow.Now != VG_ExitFlow.Beat.Waiting);
            Check(flow.Now == VG_ExitFlow.Beat.Choosing && coffee.Now == CT_CoffeeStep.Home && coffee.FinishWait == CT_FinishWait.None && cup.Sips == 0,
                at + $"HE IS BACK AND THE CUP IS DOWN: her card opens ({flow.Now}); the coffee was never drunk, and nothing waited for that");
            r.Tick(1f);
            Check(r.quest.Hint != CT_FrameHint.FinishWaits && !r.started.Contains(CT_Coffee.LineBack),
                at + $"the plate no longer says it ({r.quest.Hint}); and no line pointing to Finish, which has been pressed");
            // her card, open: it hides while the cup is in a hand (her flow's own way of hiding it for the menu)
            Check(!flow.MenuOpen(), at + "the card open, the cup on the table: nothing hides it");
            cup.Take();
            bool hides = flow.MenuOpen();
            cup.LetGo();
            // 2026-12-10: was "it is hidden while the cup is in a hand, and shown again when it is let go"
            Check(!hides && !flow.MenuOpen(), at + "THE CARD OPEN, THE CUP TAKEN: it stays shown (the cup in a hand hides nothing)");
        }

        /// <summary>The coffee is optional, and lets go of Vincent when her own walk takes him.</summary>
        static void Optional()
        {
            // Finish pressed before the frame was planted right: no coffee at all, and the card at once
            var r = Open(null, null, "OPTIONAL: ");
            if (r == null) return;
            bool pressed = true;
            var flow = StandIn(r, () => pressed, () => false);
            r.Tick(0.5f);
            Check(flow.Now == VG_ExitFlow.Beat.Choosing && r.coffee.Now == CT_CoffeeStep.Cancelled,
                r.at + $"FINISH BEFORE ANY COFFEE: her card opens at once ({flow.Now}); the coffee will not be offered ({r.coffee.Now})");
            r.coffee.Begin(); r.Tick(5f);
            Check(r.coffee.Now == CT_CoffeeStep.Cancelled && !r.cup.Served && r.coffee.Walk == null, r.at + "planted right after that: he does not set off");

            // her walk takes him while he is on his way: the coffee lets go of him at once
            var s = Open(null, null, "HER WALK: ");
            if (s == null) return;
            bool taken = false;
            StandIn(s, () => false, () => taken);
            s.voice.Story(CT_FrameQuest.LinePlantedRight);
            s.coffee.Begin();
            s.Tick(60f, () => s.coffee.Now == CT_CoffeeStep.Walking);
            s.Tick(1f);
            Check(s.coffee.Now == CT_CoffeeStep.Walking, s.at + "he is on his way to the table");
            taken = true;
            s.Tick(0.1f);
            var where = s.figure.position;
            s.Tick(2f);
            Check(s.coffee.Now == CT_CoffeeStep.Cancelled && s.coffee.Walk == null && Vector3.Distance(s.figure.position, where) < 1e-5f && !s.coffee.VincentAway,
                s.at + "HER OWN WALK TAKES HIM (her Follow, or the room's): the coffee drops its walk and moves him no more; nothing of it delays her flow");

            // Finish pressed while he is still on his way there: he turns back by the way he came
            var u = Open(null, null, "TURNED BACK: ");
            if (u == null) return;
            bool pressedU = false;
            var flowU = StandIn(u, () => pressedU, () => false);
            u.voice.Story(CT_FrameQuest.LinePlantedRight);
            u.coffee.Begin();
            u.Tick(60f, () => u.coffee.Now == CT_CoffeeStep.Walking && u.coffee.Walk != null && u.coffee.Walk.NextWaypoint >= 2);
            pressedU = true;
            u.Tick(0.1f);
            var back = u.coffee.Walk != null ? u.coffee.Walk.path : new Vector3[0];
            bool sameWay = back.Length == 3 && Vector3.Distance(back[0], u.coffee.Way[1]) < 1e-4f && Vector3.Distance(back[1], u.coffee.Way[0]) < 1e-4f && Vector3.Distance(back[2], u.coffee.HomePosition) < 1e-4f;
            u.Tick(60f, () => flowU.Now != VG_ExitFlow.Beat.Waiting);
            Check(sameWay && u.coffee.Now == CT_CoffeeStep.Home && !u.cup.Served && flowU.Now == VG_ExitFlow.Beat.Choosing && Vector3.Distance(u.figure.position, u.coffee.HomePosition) < 0.02f,
                u.at + $"FINISH WHILE HE IS ON HIS WAY: he turns back by the points he passed ({back.Length}), the cup never set down; her card opens when he is home ({flowU.Now})");
        }
    }
}
