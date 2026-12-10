using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using InnerFrame.CafeTerrace;
using InnerFrame.StarryNight;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Object = UnityEngine.Object;

/// <summary>
/// Explicit batch-only lifecycle diagnostic. Uses the scene's own Awake/Start-created captions;
/// never instantiates a caption, submits a question, records a microphone or saves a scene.
/// RunBatch [-captionScene PaintedBedroom|StarryNight|CafeTerrace] [-captionOut directory].
/// Produces all-scene inventories and 1600x1000 renders through natural speech/idle prompts,
/// then optional real XRI object grabs and a Cafe correct plant. No Say/Words is injected.
/// </summary>
[InitializeOnLoad]
public static class CaptionFramePlayChecks
{
    const string Key = "CaptionFramePlayChecks.";
    static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly FieldInfo TalkAction = typeof(SpeechToProxy).GetField("talk", Private);
    static bool finished, fed, capturedTwo;
    static double fedAt;
    static VG_DialogueUI selected;
    static Camera eye;
    static Vector3 eyePosition;
    static Quaternion eyeRotation;
    static bool grabbed, released;
    static double grabbedAt;
    static CaptionFrameDiagnosticHand hand;
    static XRGrabInteractable heldObject;
    static CT_FrameBootstrap cafeFrame;
    static Pose plantPose;
    static bool movingToPlant, sawCorrectPlant, sawCorrectWords, menuOpened, menuClosed;
    static double moveStarted, nextHandAdjustment, releasedAt, correctWordsAt;
    static bool sawAskVisible, correctWordsCaptured;
    static int uiExceptions;
    static readonly HashSet<int> partialBoxes = new HashSet<int>();
    static string Output => SessionState.GetString(Key + "output", "Logs/CaptionFramePlay");
    internal static bool Running => SessionState.GetBool(Key + "running", false);

    static CaptionFramePlayChecks() { if (Running) Hook(); }
    static void Hook()
    {
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        Application.logMessageReceived -= Logged;
        Application.logMessageReceived += Logged;
    }

    static void Logged(string message, string stack, LogType type)
    {
        if (!Running || (type != LogType.Exception && type != LogType.Error)) return;
        string trace = (message ?? "") + "\n" + (stack ?? "");
        if (!trace.Contains("VG_UI.") && !trace.Contains("VG_UI.cs") && !trace.Contains("VG_DialogueBox.") && !trace.Contains("VG_DialogueBox.cs")) return;
        uiExceptions++;
        Line("UI_RUNTIME_EXCEPTION " + type + " " + Clean(trace));
    }

    static void ObservePanelConstruction()
    {
        foreach (var box in Object.FindObjectsByType<VG_DialogueBox>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            bool partial = box.Labels == null || box.Labels.Length != 2 || box.Labels.Any(label => label == null)
                || box.transform.Find("Panel") == null;
            if (partial && partialBoxes.Add(box.GetInstanceID()))
                Line("PARTIAL_BOX id=" + box.GetInstanceID() + " path=" + PathOf(box.transform)
                    + " active=" + box.gameObject.activeInHierarchy + " children=" + box.transform.childCount);
            if (!partial && box.name == "Ask Vincent" && box.gameObject.activeInHierarchy && !sawAskVisible)
            {
                sawAskVisible = true;
                Line("ASK_CONFIRMED natural idle created and displayed the complete Ask Vincent box, id=" + box.GetInstanceID());
            }
        }
    }

    public static void RunBatch()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch-only diagnostic; it exits the Editor.");
        if (EditorApplication.isPlayingOrWillChangePlaymode || Enumerable.Range(0, SceneManager.sceneCount).Any(i => SceneManager.GetSceneAt(i).isDirty))
            throw new InvalidOperationException("Requires settled Edit Mode without unsaved scene changes.");
        var args = Environment.GetCommandLineArgs();
        string Arg(string name, string fallback) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback; }
        string scene = Arg("-captionScene", "PaintedBedroom");
        bool plant = args.Contains("-captionPlant");
        if (plant && scene != "CafeTerrace") throw new ArgumentException("-captionPlant requires CafeTerrace.");
        string path = scene == "PaintedBedroom" ? "Assets/InnerFrameBedroomWeb/Scenes/PaintedBedroom.unity"
            : scene == "StarryNight" ? "Assets/StarryNight/Scenes/StarryNight.unity"
            : scene == "CafeTerrace" ? "Assets/CafeTerrace/Scenes/CafeTerrace.unity"
            : throw new ArgumentException("Unknown caption scene: " + scene);
        string output = Path.GetFullPath(Path.Combine(Arg("-captionOut", "Logs/CaptionFramePlay"), scene));
        Directory.CreateDirectory(output);
        SessionState.SetString(Key + "output", output);
        SessionState.SetString(Key + "scene", scene);
        SessionState.SetBool(Key + "grab", args.Contains("-captionGrab") || plant);
        SessionState.SetBool(Key + "plant", plant);
        SessionState.SetFloat(Key + "deadline", (float)(EditorApplication.timeSinceStartup + 180));
        SessionState.SetBool(Key + "running", true);
        File.WriteAllText(Path.Combine(output, "inventory.txt"), "INFO Real scene lifecycle diagnostic; no simulated caption, AI request or microphone input.\n");
        Hook();
        EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        EditorApplication.EnterPlaymode();
    }

    // Runs in the Editor only, before scene Start. This guard leaves SpeechToProxy enabled so
    // its actual Start creates the caption, while disabling its private input action every frame.
    // NetworkSession.Join yields before connecting; the early Update stops it before that resumes.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void InstallGuard()
    {
        if (!Running) return;
        VincentObjectTalk.SendForTest = _ => { Line("INFO Blocked an object-talk AI request through its existing test hook."); return false; };
        var go = new GameObject("Caption frame diagnostic guard");
        Object.DontDestroyOnLoad(go);
        go.AddComponent<CaptionFramePlayGuard>();
    }

    internal static void Guard()
    {
        if (!Running) return;
        if (NetworkSession.Instance != null)
        {
            NetworkSession.Instance.StopAllCoroutines();
            NetworkSession.Instance.enabled = false;
        }
        foreach (var talker in Object.FindObjectsByType<SpeechToProxy>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            (TalkAction?.GetValue(talker) as InputAction)?.Disable();
    }

    static void Tick()
    {
        if (finished || !Running) return;
        if (EditorApplication.timeSinceStartup > SessionState.GetFloat(Key + "deadline", 0))
        { Line("FAIL Watchdog: actual scene/caption did not become ready."); Finish(2); return; }
        if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
        try
        {
            Guard();
            ObservePanelConstruction();
            if (!fed)
            {
                if (Time.timeSinceLevelLoad < 3f) return;
                var scene = SceneManager.GetActiveScene();
                if (scene.name != SessionState.GetString(Key + "scene", "")) return;
                var talker = Object.FindObjectsByType<SpeechToProxy>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .FirstOrDefault(t => t.gameObject.scene == scene && t.isActiveAndEnabled);
                if (talker == null) return;
                selected = talker.dialogueUI != null ? talker.dialogueUI : talker.GetComponentInChildren<VG_DialogueUI>(true);
                eye = Camera.main;
                if (selected == null || selected.SpeakerAnchor == null || eye == null) return;
                Line("INFO Actual scene-created talker=" + PathOf(talker.transform) + " ui=" + PathOf(selected.transform));
                Capture("01-natural-start");
                // Repose the real scene camera only after documenting the untouched start. No replacement rig.
                foreach (var behaviour in eye.GetComponentsInParent<Behaviour>(true))
                    if (behaviour.GetType().Name == "DesktopTestRig" || behaviour.GetType().Name == "PaintedBedroomWalker"
                        || behaviour.GetType().Name.Contains("TrackedPoseDriver")) behaviour.enabled = false;
                Vector3 outward = Vector3.ProjectOnPlane(talker.transform.forward, Vector3.up).normalized;
                if (outward.sqrMagnitude < .01f) outward = Vector3.back;
                eyePosition = selected.SpeakerAnchor.position + outward * 2f - Vector3.up * .15f;
                eyeRotation = Quaternion.LookRotation(selected.SpeakerAnchor.position + Vector3.up * .2f - eyePosition, Vector3.up);
                PoseEye();
                Line("INFO Native story/idle only; no Say/Words injection. Wait for actual Ask Vincent before interacting.");
                fed = true;
                fedAt = EditorApplication.timeSinceStartup;
                return;
            }
            PoseEye();
            double elapsed = EditorApplication.timeSinceStartup - fedAt;
            if (!capturedTwo && elapsed >= 2)
            { Capture("02-two-seconds"); capturedTwo = true; }
            if (elapsed >= 5)
            {
                if (!sawAskVisible)
                {
                    if (elapsed < 60 && uiExceptions == 0 && partialBoxes.Count == 0) return;
                    Capture("03-natural-ask-missing-or-partial");
                    throw new InvalidOperationException("Natural Ask Vincent was not displayed cleanly before interaction; UI exceptions="
                        + uiExceptions + ", partial boxes=" + partialBoxes.Count + ". No synthetic idle state was injected.");
                }
                if (!SessionState.GetBool(Key + "grab", false))
                { Capture("03-five-seconds"); Complete(); return; }
                if (!grabbed)
                {
                    Capture("03-five-seconds");
                    BeginGrab(); grabbed = true; grabbedAt = EditorApplication.timeSinceStartup;
                }
                else if (!released && EditorApplication.timeSinceStartup - grabbedAt >= 2)
                {
                    if (!heldObject.isSelected || !heldObject.interactorsSelecting.Contains(hand))
                        throw new InvalidOperationException("The XRI grab did not remain held; this run cannot establish the held-object path.");
                    if (!movingToPlant)
                    {
                        Capture("04-grab-held-two-seconds");
                        Line("GRAB selected=" + heldObject.isSelected + " byDiagnosticHand=" + heldObject.interactorsSelecting.Contains(hand));
                    }
                    if (SessionState.GetBool(Key + "plant", false) && !PositionForCorrectPlant()) return;
                    hand.gripping = false;
                    hand.interactionManager.SelectExit((IXRSelectInteractor)hand, (IXRSelectInteractable)heldObject);
                    released = true; releasedAt = EditorApplication.timeSinceStartup;
                    Line("RELEASE actual XRI SelectExit at " + heldObject.transform.position.ToString("F4"));
                }
                else if (released && SessionState.GetBool(Key + "plant", false))
                    ObserveCorrectPlant();
                else if (released && EditorApplication.timeSinceStartup - releasedAt >= 3)
                { Capture("05-three-seconds-after-release"); Complete(); }
            }
        }
        catch (Exception error) { Line("FAIL " + error); Finish(1); }
    }

    internal static void PoseEye()
    {
        if (fed && eye != null) eye.transform.SetPositionAndRotation(eyePosition, eyeRotation);
    }

    static void BeginGrab()
    {
        string scene = SceneManager.GetActiveScene().name;
        var candidates = Object.FindObjectsByType<XRGrabInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        heldObject = scene == "CafeTerrace" ? Object.FindAnyObjectByType<CT_FrameBootstrap>()?.Frame?.GetComponent<XRGrabInteractable>()
            : candidates.FirstOrDefault(g => scene == "PaintedBedroom" ? g.name == "Mirror" : g.name.Contains("Lantern"));
        if (heldObject == null) throw new InvalidOperationException("Actual scene grab target missing for " + scene);
        var manager = Object.FindAnyObjectByType<XRInteractionManager>();
        if (manager == null) throw new InvalidOperationException("Actual scene has no XRInteractionManager.");
        hand = new GameObject("Caption diagnostic XRI hand").AddComponent<CaptionFrameDiagnosticHand>();
        hand.interactionManager = manager;
        hand.transform.SetPositionAndRotation(heldObject.transform.position, heldObject.transform.rotation);
        hand.pointingAt = heldObject; hand.gripping = true;
        manager.SelectEnter((IXRSelectInteractor)hand, (IXRSelectInteractable)heldObject);
        Line("GRAB SelectEnter actual object=" + PathOf(heldObject.transform) + " selected=" + heldObject.isSelected
            + "; deterministic Editor hand (actual XRI callbacks, not physical controller input).");
        if (!heldObject.isSelected || !heldObject.interactorsSelecting.Contains(hand))
            throw new InvalidOperationException("XRI refused the diagnostic grab.");
    }

    // Pose the selected hand until XRI moves the real frame onto its own computed found pose.
    // Then the existing SelectExit -> LateUpdate -> TryPlant -> OnPlanted scoring path decides success.
    static bool PositionForCorrectPlant()
    {
        double now = EditorApplication.timeSinceStartup;
        if (!movingToPlant)
        {
            cafeFrame = Object.FindAnyObjectByType<CT_FrameBootstrap>();
            if (cafeFrame == null || cafeFrame.Window == null || !cafeFrame.Window.FoundPose(out plantPose))
                throw new InvalidOperationException("The real Cafe frame has no grounded found pose.");
            movingToPlant = true; moveStarted = now;
            Line("PLANT target=" + plantPose.position.ToString("F4") + " rotation=" + plantPose.rotation.eulerAngles.ToString("F3")
                + "; move the selected hand, never set PlantedCorrect or invoke a success event.");
        }
        float error = Vector3.Distance(heldObject.transform.position, plantPose.position);
        float yaw = Mathf.Abs(Mathf.DeltaAngle(heldObject.transform.eulerAngles.y, plantPose.rotation.eulerAngles.y));
        if (now - moveStarted >= .5 && error < .02f * cafeFrame.Frame.MetresToWorld && yaw < 1f)
        {
            Line("PLANT hand placed actual frame: position error=" + error + " yaw error=" + yaw);
            Capture("05-frame-at-found-pose-before-release");
            return true;
        }
        if (now - moveStarted > 10)
            throw new InvalidOperationException("XRI did not move the held frame onto the found pose: error=" + error + " yaw=" + yaw);
        if (now >= nextHandAdjustment)
        {
            hand.transform.rotation = plantPose.rotation * Quaternion.Inverse(heldObject.transform.rotation) * hand.transform.rotation;
            hand.transform.position += plantPose.position - heldObject.transform.position;
            nextHandAdjustment = now + .2;
        }
        return false;
    }

    static void ObserveCorrectPlant()
    {
        double now = EditorApplication.timeSinceStartup;
        if (!sawCorrectPlant)
        {
            if (!(cafeFrame.Frame.Planted && cafeFrame.Window.PlantedCorrect && cafeFrame.Quest.Resolved))
            {
                if (now - releasedAt < 4) return;
                Capture("06-plant-not-correct");
                throw new InvalidOperationException("Actual release did not reach the correct-plant phase: planted=" + cafeFrame.Frame.Planted
                    + " correct=" + cafeFrame.Window.PlantedCorrect + " quest=" + cafeFrame.Quest.State);
            }
            sawCorrectPlant = true;
            Line("PLANT_CONFIRMED actual scoring: " + cafeFrame.Quest.State + " lastLine=" + cafeFrame.Quest.LastLine
                + " hintTitle=" + cafeFrame.Quest.HintTitle + " hintLine=" + cafeFrame.Quest.HintLine);
            Capture("06-correct-plant-native-state");
        }
        if (!sawCorrectWords)
        {
            var follow = selected.GetComponent<VG_FollowGroup>();
            string shown = follow != null ? string.Join(" ", follow.DisplayCanvas.GetComponentsInChildren<Text>()
                .Where(t => t.isActiveAndEnabled && t.canvasRenderer.GetInheritedAlpha() > .01f).Select(t => t.text)) : "";
            if (selected.SpokenWordsVisible && shown.Contains("night without black"))
            {
                sawCorrectWords = true; correctWordsAt = now;
                Line("WORDS_CONFIRMED actual story presenter: " + Clean(shown));
            }
            else if (now - releasedAt > 40)
            {
                Capture("07-correct-plant-without-matching-voice");
                throw new InvalidOperationException("Correct plant reached, but its natural spoken caption did not appear within 40 seconds. No synthetic success caption was injected.");
            }
            return;
        }
        if (!correctWordsCaptured)
        {
            if (now - correctWordsAt < .2) return;
            Capture("07-correct-plant-original-spoken-line"); correctWordsCaptured = true;
            return;
        }
        if (!menuOpened && now - correctWordsAt >= .3)
        {
            var menu = PlayerMenu.Instance;
            if (menu == null) throw new InvalidOperationException("Actual scene PlayerMenu missing.");
            menu.Toggle(); menuOpened = true;
            Line("MENU actual Toggle opened=" + PlayerMenu.ModalOpen);
        }
        else if (menuOpened && !menuClosed && now - correctWordsAt >= 1)
        {
            Capture("08-correct-plant-menu-open");
            PlayerMenu.Instance.Toggle(); menuClosed = true;
            Line("MENU actual Toggle closed=" + !PlayerMenu.ModalOpen);
        }
        else if (menuClosed && now - correctWordsAt >= 2)
        { Capture("09-correct-plant-after-menu-close"); Complete(); }
    }

    static void Complete()
    {
        ObservePanelConstruction();
        bool passed = partialBoxes.Count == 0 && uiExceptions == 0 && sawAskVisible;
        Line((partialBoxes.Count == 0 ? "PASS " : "FAIL ") + "Zero partial VG_DialogueBox objects throughout the observed lifecycle: " + partialBoxes.Count);
        Line((uiExceptions == 0 ? "PASS " : "FAIL ") + "Zero VG_UI/VG_DialogueBox runtime exceptions: " + uiExceptions);
        Line((sawAskVisible ? "PASS " : "FAIL ") + "Natural idle displayed the complete Ask Vincent prompt without Say/Words injection.");
        Line("RESULT " + (passed ? "PASS" : "FAIL") + ": actual scene lifecycle, no headset/native-device input claim.");
        Finish(passed ? 0 : 1);
    }

    static void Capture(string stage)
    {
        using (var target = new HudTestCameraTarget(eye, 1600, 1000))
        {
            target.Render();
            Line("\nSTATE " + stage + " frame=" + Time.frameCount + " time=" + Time.time + " scene=" + SceneManager.GetActiveScene().name
                + " camera=" + PathOf(eye.transform) + " at=" + eye.transform.position.ToString("F4") + " subtitles=" + PlayerMenuPreferences.Subtitles);
            var views = Object.FindObjectsByType<VG_DialogueUI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var view in views)
                Line("UI " + PathOf(view.transform) + " active=" + view.isActiveAndEnabled + " anchor=" + PathOf(view.SpeakerAnchor)
                    + " respect=" + view.RespectSubtitlePreference + " speaking=" + view.IsSpeaking + " words=" + view.SpokenWordsVisible
                    + " hint=" + view.HintVisible + " hintText=" + Clean(view.HintLine));
            foreach (var box in Object.FindObjectsByType<VG_DialogueBox>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var canvas = box.GetComponentInParent<Canvas>(true);
                // Read only already-built follows: DisplayCanvas/LayoutRoot getters would build dormant UI.
                var owner = views.FirstOrDefault(v => v.GetComponent<VG_FollowGroup>()?.DisplayCanvas == canvas);
                Line("BOX " + PathOf(box.transform) + " id=" + box.GetInstanceID() + " canvasId=" + (canvas != null ? canvas.GetInstanceID() : 0)
                    + " active=" + box.gameObject.activeInHierarchy + " owner=" + PathOf(owner != null ? owner.transform : null)
                    + " ownerAnchor=" + PathOf(owner != null ? owner.SpeakerAnchor : null) + " nameTab=" + box.transform.Find("NameTab")?.gameObject.activeSelf);
                foreach (var graphic in box.GetComponentsInChildren<Graphic>(true))
                {
                    var corners = new Vector3[4]; graphic.rectTransform.GetWorldCorners(corners);
                    var material = graphic.materialForRendering;
                    Line(" GRAPHIC " + PathOf(graphic.transform) + " active=" + graphic.gameObject.activeInHierarchy + " enabled=" + graphic.enabled
                        + " alpha=" + graphic.canvasRenderer.GetInheritedAlpha() + " sprite=" + (graphic is Image i && i.sprite != null ? i.sprite.name : "")
                        + " text=" + (graphic is Text t ? Clean(t.text) : "") + " shader=" + (material != null ? material.shader.name : "")
                        + " rotation=" + graphic.transform.rotation.eulerAngles.ToString("F3")
                        + " viewport=" + string.Join(";", corners.Select(p => eye.WorldToViewportPoint(p).ToString("F4"))));
                }
            }
            // Empty backs/hint plates need not belong to a DialogueBox. Inventory every scene Image too.
            foreach (var graphic in Object.FindObjectsByType<Image>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!graphic.gameObject.scene.IsValid()) continue;
                var corners = new Vector3[4]; graphic.rectTransform.GetWorldCorners(corners);
                var canvas = graphic.GetComponentInParent<Canvas>(true);
                Line("SCENE_IMAGE " + PathOf(graphic.transform) + " id=" + graphic.GetInstanceID() + " canvasId=" + (canvas != null ? canvas.GetInstanceID() : 0)
                    + " active=" + graphic.gameObject.activeInHierarchy + " enabled=" + graphic.enabled
                    + " alpha=" + graphic.canvasRenderer.GetInheritedAlpha() + " color=" + graphic.color
                    + " groups=" + string.Join(";", graphic.GetComponentsInParent<CanvasGroup>(true).Select(g => g.name + ":" + g.alpha + ":ignore=" + g.ignoreParentGroups))
                    + " sprite=" + (graphic.sprite != null ? graphic.sprite.name : "<none>")
                    + " rotation=" + graphic.transform.rotation.eulerAngles.ToString("F3")
                    + " viewport=" + string.Join(";", corners.Select(p => eye.WorldToViewportPoint(p).ToString("F4"))));
            }
            var previous = RenderTexture.active;
            var image = new Texture2D(1600, 1000, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = eye.targetTexture;
                image.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0); image.Apply();
                File.WriteAllBytes(Path.Combine(Output, stage + ".png"), image.EncodeToPNG());
            }
            finally { RenderTexture.active = previous; Object.DestroyImmediate(image); }
        }
    }

    static string PathOf(Transform t)
    {
        if (t == null) return "<none>";
        string path = t.name;
        while (t.parent != null) { t = t.parent; path = t.name + "/" + path; }
        return path;
    }
    static string Clean(string text) => (text ?? "").Replace("\n", "\\n").Replace("\r", "");
    static void Line(string text) => File.AppendAllText(Path.Combine(Output, "inventory.txt"), text + "\n");
    static void Finish(int code)
    {
        if (finished) return;
        finished = true;
        Line("EXIT " + code + "; saved before Editor exit.");
        SessionState.SetBool(Key + "running", false);
        EditorApplication.update -= Tick;
        Application.logMessageReceived -= Logged;
        EditorApplication.Exit(code);
    }
}

[DefaultExecutionOrder(-32000)]
sealed class CaptionFramePlayGuard : MonoBehaviour
{
    void Update() => CaptionFramePlayChecks.Guard();
    void LateUpdate() => CaptionFramePlayChecks.PoseEye();
}

sealed class CaptionFrameDiagnosticHand : XRBaseInteractor
{
    public IXRInteractable pointingAt;
    public bool gripping;
    public override bool isSelectActive => gripping;
    public override void GetValidTargets(List<IXRInteractable> targets)
    {
        targets.Clear();
        if (pointingAt != null) targets.Add(pointingAt);
    }
}
