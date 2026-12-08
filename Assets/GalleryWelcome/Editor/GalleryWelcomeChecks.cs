using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using InnerFrame.ArtworkCici;
using InnerFrame.Gallery;
using InnerFrame.Tutorial;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.XR;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.UI;
using Object = UnityEngine.Object;

/// <summary>Actual Gallery Play Mode, native XRI UI press/release and world-pose checks.
/// Local simulated controller only; no Quest, microphone, AI-service or multiplayer claim.</summary>
[InitializeOnLoad]
public static class GalleryWelcomeChecks
{
    const string Pending = "InnerFrame.GalleryWelcome.Check", Record = "InnerFrame.GalleryWelcome.Record", Out = "Logs/GalleryWelcome";
    const string PreviewOutput = "InnerFrame.GalleryWelcome.PreviewOutput";
    const string NativePending = "InnerFrame.GalleryWelcome.NativeCheck";
    const string NativeDialogue = "InnerFrame.GalleryWelcome.NativeDialogue";
    const string NativeMenuFlow = "InnerFrame.GalleryWelcome.NativeMenuFlow";
    const string NativeGrip = "InnerFrame.GalleryWelcome.NativeGrip";
    [MenuItem("InnerFrame/Gallery Welcome/Record tested walkthrough")]
    public static void RecordPlay() => StartPlay(true);
    static GalleryWelcomeChecks()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                SessionState.EraseString(PreviewOutput);
                SessionState.SetBool(Pending, false);
            }
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(NativePending, false))
            {
                var runner = new GameObject("Native controller checks (temporary)").AddComponent<NativeRunner>();
                runner.dialogueOnly = SessionState.GetBool(NativeDialogue, false);
                runner.checkMenuFlow = SessionState.GetBool(NativeMenuFlow, false);
                runner.checkGripMovement = SessionState.GetBool(NativeGrip, false);
            }
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Pending, false))
            {
                var go = new GameObject("Gallery welcome checks (temporary)");
                Object.DontDestroyOnLoad(go); go.AddComponent<Runner>();
            }
        };
    }
    [MenuItem("InnerFrame/Gallery Welcome/Test in Play Mode")]
    public static void RunPlay() => StartPlay(false);
    [MenuItem("InnerFrame/Gallery Welcome/Capture Gallery and Vincent")]
    public static void RunModePreviewInteractive()
    {
        var folder = Path.GetFullPath(Path.Combine(Out, "Preview-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")));
        StartPlay(false, folder);
    }
    [MenuItem("InnerFrame/Gallery Welcome/Check Vincent in every scene")]
    public static void RunAllSpeakers() => StartPlay(false, Path.GetFullPath(Path.Combine(Out, "Speakers-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"))));
    static void StartPlay(bool recording, string previewPath = null)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play Mode before this check.");
        SessionState.SetBool(Record, false);
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        SessionState.EraseString(PreviewOutput);
        EditorSceneManager.OpenScene(GalleryWelcomeSetup.Gallery);
        if (!string.IsNullOrEmpty(previewPath))
        {
            Directory.CreateDirectory(previewPath);
            SessionState.SetString(PreviewOutput, previewPath);
        }
        SessionState.SetBool(Record, recording);
        SessionState.SetBool(NativePending, false);
        SessionState.SetBool(Pending, true);
        EditorApplication.EnterPlaymode();
    }
    public static void RunBatch() => RunPlay();
    public static void RunModePreviewBatch()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("IF_GOLD_OUT")))
            throw new InvalidOperationException("Missing preview output directory.");
        StartPlay(false, Path.GetFullPath(Environment.GetEnvironmentVariable("IF_GOLD_OUT")));
    }
    [MenuItem("InnerFrame/Gallery Welcome/Test native controller from arrival")]
    public static void RunNativeBatch()
        => BeginNative(false);
    [MenuItem("InnerFrame/Gallery Welcome/Test Starry dialogue close before Menu")]
    public static void RunNativeDialogueBatch()
        => BeginNative(true);
    [MenuItem("InnerFrame/Gallery Welcome/Test Controls return and Starry input")]
    public static void RunNativeMenuFlowBatch() => BeginNative(true, true);
    [MenuItem("InnerFrame/Gallery Welcome/Test native dialogue Grip and recall")]
    public static void RunNativeGripBatch() => BeginNative(true, false, true);
    static void BeginNative(bool dialogueOnly, bool menuFlow = false, bool gripMovement = false)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play Mode before this check.");
        SessionState.SetBool(Pending, false); SessionState.SetBool(Record, false);
        SessionState.SetBool(NativePending, true);
        SessionState.SetBool(NativeDialogue, dialogueOnly);
        SessionState.SetBool(NativeMenuFlow, menuFlow);
        SessionState.SetBool(NativeGrip, gripMovement);
        EditorSceneManager.OpenScene(dialogueOnly ? "Assets/StarryNight/Scenes/StarryNight.unity" : GalleryWelcomeSetup.Gallery);
        EditorApplication.EnterPlaymode();
    }
    public static void RunAllBatch()
    {
        try
        {
            if (!RunRegressions()) { EditorApplication.Exit(1); return; }
            RunPlay();
        }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }
    public static void RunRegressionBatch() => EditorApplication.Exit(RunRegressions() ? 0 : 1);
    static bool RunRegressions()
    {
        var results = new List<string>();
        void Run(string name, Func<bool> test)
        {
            try
            {
                // Each suite owns its temporary scenes; do not pass the previous suite's
                // untitled restore scene into an additive fixture.
                EditorSceneManager.OpenScene(GalleryWelcomeSetup.Gallery, OpenSceneMode.Single);
                results.Add((test() ? "PASS " : "FAIL ") + name);
            }
            catch (Exception error) { results.Add("FAIL " + name + ": " + error); }
        }
        Run("Controls", () => ControlsTutorialChecks.RunChecks() == 0);
        Run("World panels", () => WorldPanelChecks.Run(false));
        Run("Player menu", () => PlayerMenuSplitPreview.RunValidation(null));
        Run("Transitions", () => VG_TransitionsCheck.Run(Path.GetFullPath(Out + "/transitions.txt")) == 0);
        Run("Vincent lead", () => VG_LeadCheck.Run(Path.GetFullPath(Out + "/lead.txt")) == 0);
        Directory.CreateDirectory(Out); File.WriteAllLines(Out + "/regressions.txt", results);
        EditorSceneManager.OpenScene(GalleryWelcomeSetup.Gallery);
        return results.All(s => s.StartsWith("PASS "));
    }
    /// <summary>Real scene NearFarInteractor, original 2 m range and trigger action.
    /// No artificial IUIInteractor, manual EventSystem registration, or input preparation call.</summary>
    public class NativeRunner : MonoBehaviour
    {
        public bool dialogueOnly;
        public bool checkMenuFlow;
        public bool checkGripMovement;
        readonly List<string> log = new List<string>();
        readonly List<Behaviour> disabled = new List<Behaviour>();
        XRSimulatedHMD hmd;
        XRSimulatedController right, left;
        XROrigin origin;
        Transform offset;
        NearFarInteractor hand;
        NearFarInteractor leftHand;
        XRUIInputModule observedModule;
        DesktopTestRig desktop;
        InputSettings settings;
        InputSettings.BackgroundBehavior oldBackground;
        InputSettings.EditorInputBehaviorInPlayMode oldInput;
        Vector3 eyeLocal, handLocal;
        Quaternion eyeRotation, handRotation;
        Vector3 leftLocal;
        Quaternion leftRotation;
        bool menuPressed, leftControlled;
        InnerFrame.StarryNight.SN_Game sceneGame;
        InnerFrame.StarryNight.SN_IInput previousSceneInput;
        InnerFrame.StarryNight.SN_InputXR sceneInput;
        float trigger, leftTrigger, grip, leftGrip, began;
        bool rightTracked = true, leftTracked = true;
        bool frozenScene, previousAutoStep, previousGameEnabled, previousSubtitles;
        GameObject behindHandle, galleryCardFixture;
        float previousMasterVolume;
        string nativeOut = Out;
        int passes, failures;
        bool push, finished, originWasActive;

        void Start()
        {
            began = Time.realtimeSinceStartup;
            var arguments = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < arguments.Length; i++) if (arguments[i] == "-gwOut") nativeOut = Path.GetFullPath(arguments[i + 1]);
            Directory.CreateDirectory(nativeOut);
            previousSubtitles = PlayerMenuPreferences.Subtitles;
            previousMasterVolume = PlayerMenuPreferences.MasterVolume;
            if (checkGripMovement) PlayerMenuPreferences.Subtitles = true;
            if (NetworkSession.Instance != null)
            { NetworkSession.Instance.StopAllCoroutines(); Object.DestroyImmediate(NetworkSession.Instance.gameObject); }
            InputSystem.onBeforeUpdate += BeforeInput;
            StartCoroutine(Run());
        }
        void Update()
        {
            if (!finished && Time.realtimeSinceStartup - began > (checkGripMovement ? 180 : checkMenuFlow ? 150 : 90))
            { Check(false, "Native controller check timed out"); Finish(); }
        }
        void Check(bool passed, string message) { log.Add((passed ? "PASS " : "FAIL ") + message); if (passed) passes++; else failures++; }
        IEnumerator Run()
        {
            settings = InputSystem.settings; oldBackground = settings.backgroundBehavior; oldInput = settings.editorInputBehaviorInPlayMode;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            SimulatedInputLayoutLoader.Initialize();
            hmd = InputSystem.AddDevice<XRSimulatedHMD>(); right = InputSystem.AddDevice<XRSimulatedController>(); left = InputSystem.AddDevice<XRSimulatedController>();
            InputSystem.SetDeviceUsage(right, UnityEngine.InputSystem.CommonUsages.RightHand);
            InputSystem.SetDeviceUsage(left, UnityEngine.InputSystem.CommonUsages.LeftHand);
            yield return new WaitForSecondsRealtime(1);
            desktop = Object.FindAnyObjectByType<DesktopTestRig>();
            if (desktop != null) desktop.gameObject.SetActive(false);
            origin = Object.FindObjectsByType<XROrigin>(FindObjectsInactive.Include, FindObjectsSortMode.None).Single();
            originWasActive = origin.gameObject.activeSelf; origin.gameObject.SetActive(true);
            foreach (var component in origin.GetComponentsInChildren<Behaviour>(true))
                if (component.enabled && (component is LocomotionProvider || component.GetType().Name == "XRInputModalityManager"))
                { component.enabled = false; disabled.Add(component); }
            foreach (var t in origin.GetComponentsInChildren<Transform>(true))
                if (t.name == "Left Controller" || t.name == "Right Controller") t.gameObject.SetActive(true);
            offset = origin.CameraFloorOffsetObject.transform;
            hand = origin.GetComponentsInChildren<NearFarInteractor>(true).Single(h => h.handedness == InteractorHandedness.Right);
            leftHand = origin.GetComponentsInChildren<NearFarInteractor>(true).Single(h => h.handedness == InteractorHandedness.Left);
            if (dialogueOnly)
            {
                yield return CheckDialogue();
                if (checkMenuFlow && failures == 0) yield return CheckControlsReturnAndLantern();
                if (checkGripMovement && failures == 0) yield return CheckGripMovement();
                Finish();
                yield break;
            }
            var spawn = GameObject.Find("Spawn_Point").transform;
            Check(Vector3.Distance(Vector3.ProjectOnPlane(origin.transform.position - spawn.position, Vector3.up), Vector3.zero) < .05f,
                "Actual scene XR Origin starts at Gallery Spawn_Point");
            var eye = origin.transform.position + Vector3.up * (1.6f * origin.transform.lossyScale.y);
            SetEye(eye, origin.transform.rotation);
            SetHand(eye + origin.transform.right * .18f - Vector3.up * .25f + origin.transform.forward * .15f,
                origin.transform.rotation);
            push = true;
            yield return Settle(.6f);
            // The fixture swaps out the Editor camera. Reopen on the simulated headset using the standard UI path.
            PlayerMenu.Instance.OpenGalleryModes();
            yield return Settle(.3f);
            var panel = Object.FindAnyObjectByType<PlayerMenuPanel>();
            var curve = hand.farInteractionCaster as CurveInteractionCaster;
            Check(curve != null && Mathf.Approximately(curve.castDistance, 2f), "Original Gallery NearFar range remains 2 m");
            Check(hand.TryGetUIModel(out _) && EventSystem.current.currentInputModule is XRUIInputModule module && module.enableXRInput,
                "Menu registers the existing NearFar UI input");
            Check(panel && panel.IsGalleryModePicker && !Object.FindAnyObjectByType<GalleryWelcomeSign>(),
                "First Gallery visit offers two modes without the wooden stand");
            if (!panel) { Finish(); yield break; }
            Button Choice(string name) => panel.GetComponentsInChildren<Button>().Single(b => b.name == name);
            Shot("native-arrival");
            yield return Press(Choice("Follow Vincent"));
            Check(GalleryExperience.HasChosen && GalleryExperience.Selected == GalleryExperience.Mode.Guided && !PlayerMenu.ModalOpen,
                "Native trigger starts guided exploration without a second confirmation");
            PlayerMenu.Instance.OpenPage(PlayerMenuPage.Gallery);
            yield return Settle(.25f);
            yield return Press(Choice("Change mode"));
            yield return Press(Choice("Explore Freely"));
            Check(GalleryExperience.Selected == GalleryExperience.Mode.Free && !PlayerMenu.ModalOpen,
                "Native trigger changes mode to free exploration");
            PlayerMenu.Instance.OpenPage(PlayerMenuPage.Controls);
            yield return Settle(.25f);
            yield return Press(Choice("Open controller guide"));
            Check(EntranceControllerGuide.IsOpen, "Controller overview remains accessible from Menu");
            if (EntranceControllerGuide.IsOpen)
            {
                yield return Press(EntranceControllerGuide.Current.GetComponentInChildren<Button>());
                Check(!EntranceControllerGuide.IsOpen && panel.CurrentPage == PlayerMenuPage.Controls && PlayerMenu.ModalOpen,
                    "Closing controls returns to the same Menu page");
            }
            Finish();
        }
        IEnumerator CheckDialogue()
        {
            var game = Object.FindAnyObjectByType<InnerFrame.StarryNight.SN_Game>();
            var ui = game.ui;
            // Starry does not speak at the entrance. Approach the real conversation
            // location so the scene itself queues L01/L02, without calling ui.Say.
            origin.transform.position = game.layout.OnGround(game.layout.playerSeat);
            var eye = origin.transform.position + Vector3.up * (1.6f * origin.transform.lossyScale.y);
            SetEye(eye, origin.transform.rotation);
            SetHand(eye + origin.transform.right * .18f - Vector3.up * .25f + origin.transform.forward * .15f, origin.transform.rotation);
            push = true;
            yield return Settle(.3f);
            // The Editor replaced the scene camera with DesktopTestRig; reposition
            // the existing dialogue once for the simulated headset. No UI input setup.
            ui.Snap();
            var box = ui.DisplayCanvas.GetComponentInChildren<VG_DialogueBox>(true);
            float until = Time.realtimeSinceStartup + 12f;
            while ((!box.gameObject.activeInHierarchy || box.GetComponent<CanvasGroup>().alpha < .99f) && Time.realtimeSinceStartup < until)
                yield return null;
            Canvas.ForceUpdateCanvases();
            yield return Settle(.3f);
            var surface = box.transform.Find("Panel").GetComponent<VG_PanelInteraction>();
            var close = surface.CloseButton;
            Check(!PlayerMenu.ModalOpen, "Initial Starry dialogue is tested before ever opening Menu");
            Check(hand.TryGetUIModel(out _) && EventSystem.current.currentInputModule is XRUIInputModule,
                "Existing Starry NearFar has active UI input without test-side preparation");
            observedModule = EventSystem.current.GetComponent<XRUIInputModule>();
            observedModule.beginDrag += ObserveBeginDrag;
            observedModule.pointerClick += ObserveClick;
            bool visible = box.gameObject.activeInHierarchy && box.GetComponent<CanvasGroup>().alpha > .99f && !ui.WordsDismissed;
            Check(visible, "Actual L01/L02 dialogue is visibly rendered after approaching Vincent, before the close test");
            if (!visible)
            {
                log.Add("ABORT: no visible dialogue; close interaction cannot be assessed. State=" + game.State +
                    ", speaking=" + ui.IsSpeaking + ", line=" + game.voice.CurrentId + ", subtitles=" + PlayerMenuPreferences.Subtitles);
                yield break;
            }
            log.Add("Close hit state before input: cullTransparentMesh=" + close.image.canvasRenderer.cullTransparentMesh +
                ", culled=" + close.image.canvasRenderer.cull + ", depth=" + close.image.depth);
            Shot("native-starry-before-close");
            yield return Press(close);
            Check(ui.WordsDismissed && box.GetComponent<CanvasGroup>().alpha <= .001f,
                "Actual Trigger on the shared upper-right cross dismisses Starry words before Menu opens");
            // Test the generous invisible target outside the small visible ring, after
            // several rendered frames. Merely invoking Button.onClick would miss culling.
            ui.Say("Vincent", "You can close these words whenever you are ready.", null);
            ui.Snap(); yield return Settle(.35f);
            var edge = close.transform.position + close.transform.right * .023f;
            yield return Press(close, edge);
            Check(ui.WordsDismissed && box.GetComponent<CanvasGroup>().alpha <= .001f,
                "The 55 mm invisible hit area remains clickable beside the quiet gold ring");
            Check(!PlayerMenu.ModalOpen, "No Menu opening or synthetic pointer click was used to make close work");
        }
        IEnumerator CheckGripMovement()
        {
            sceneGame = Object.FindAnyObjectByType<InnerFrame.StarryNight.SN_Game>();
            var ui = sceneGame.ui;
            var box = ui.DisplayCanvas.GetComponentInChildren<VG_DialogueBox>(true);
            var rectangle = (RectTransform)box.transform.Find("Panel");
            var surface = rectangle.GetComponent<VG_PanelInteraction>();
            var canvas = ui.SpeakerAnchor != null ? box.transform : ui.DisplayCanvas.transform;
            var initialEye = offset.TransformPoint(eyeLocal);
            var initialLook = offset.rotation * eyeRotation;
            // Only narrative progression is frozen for this presentation/input fixture.
            // Native pose drivers, NearFar selection, XRUIInputModule and all device bindings remain live.
            previousGameEnabled = sceneGame.enabled; previousAutoStep = ui.autoStep;
            sceneGame.enabled = false; ui.autoStep = true; frozenScene = true;
            ui.Say("Vincent", "Keep these words here.\nHold Grip anywhere on the panel.\nRelease Grip to leave it in place.", null);
            ui.EndSpeech();
            VG_DialogueUI.RecallCurrentScene(origin.Camera.transform);
            yield return Settle(.3f);
            var rightDriver = hand.GetComponentInParent<TrackedPoseDriver>();
            var leftDriver = leftHand.GetComponentInParent<TrackedPoseDriver>();
            var headDriver = origin.Camera.GetComponentInParent<TrackedPoseDriver>();
            Check(rightDriver != null && rightDriver.isActiveAndEnabled && leftDriver != null && leftDriver.isActiveAndEnabled &&
                headDriver != null && headDriver.isActiveAndEnabled,
                "Both controller and HMD TrackedPoseDrivers remain enabled during native movement checks");
            Check(ui.SpokenWordsVisible && !ui.IsSpeaking, "Retained spoken words are visibly available for native Grip");

            var firstBodyTarget = rectangle.TransformPoint(rectangle.rect.center);
            float centreBelowTop = (rectangle.rect.yMax - rectangle.rect.center.y) * Mathf.Abs(rectangle.lossyScale.y);
            Check(centreBelowTop > .065f,
                "Three-line caption centre is below the old 65 mm strip: " + (centreBelowTop * 1000f).ToString("F1") + " mm");
            yield return Aim(1, firstBodyTarget);
            var ray = hand.curveOrigin != null ? hand.curveOrigin : hand.transform;
            behindHandle = GameObject.CreatePrimitive(PrimitiveType.Cube);
            behindHandle.name = "Selectable behind dialogue centre (test fixture)";
            behindHandle.layer = sceneGame.sketchbook.gameObject.layer;
            behindHandle.transform.localScale = Vector3.one * .08f;
            behindHandle.transform.position = firstBodyTarget + ray.forward * .14f;
            var body = behindHandle.AddComponent<Rigidbody>(); body.isKinematic = true; body.useGravity = false;
            var prop = behindHandle.AddComponent<XRGrabInteractable>();
            prop.interactionLayers = sceneGame.sketchbook.GetComponent<XRGrabInteractable>().interactionLayers;
            prop.movementType = XRBaseInteractable.MovementType.Kinematic;
            prop.throwOnDetach = false;
            Physics.SyncTransforms(); yield return Settle(.3f);
            grip = 1f; yield return Settle(.2f);
            log.Add("Right Grip diagnostic: device=" + right.grip.ReadValue() + ", performed=" + hand.selectInput.ReadIsPerformed() +
                ", tracking=" + right.trackingState.ReadValue() + ", selected=" + hand.hasSelection + ", dragging=" + surface.Dragging +
                ", body distance=" + Vector3.Distance(ray.position, firstBodyTarget).ToString("F3"));
            Check(surface.Dragging && hand.selectInput.ReadIsPerformed(), "Actual right Grip captures the caption CENTRE, outside the former top strip");
            Check(!prop.isSelected && !hand.hasSelection, "Grip on the caption centre does not select the scene object behind it");
            var held = PoseOf(canvas);
            var handBefore = PoseOf(hand.transform);
            SetHand(offset.TransformPoint(handLocal) + initialLook * new Vector3(.08f, .04f, .18f),
                Quaternion.Euler(9f, 17f, -12f) * offset.rotation * handRotation);
            yield return Settle(.25f);
            CheckFollowsController(held, handBefore, canvas, hand.transform,
                "Right Grip changes caption depth and rotation through the real tracked controller");
            var stillHeld = PoseOf(canvas);
            SetEye(initialEye + new Vector3(.1f, .04f, -.08f), initialLook * Quaternion.Euler(18f, 38f, 25f));
            yield return Settle(.3f);
            Check(SamePose(stillHeld, canvas), "Head-only movement does not move or rotate a held caption");
            Shot("native-whole-caption-centre-held");
            yield return InnerFrame.AlmondStudio.EditorTools.AS_PanelInputProbe.Run(origin,
                value => trigger = value, value => leftTrigger = value, Check);
            grip = 0; yield return Settle(.2f);
            var released = PoseOf(canvas);
            SetHand(offset.TransformPoint(handLocal) + new Vector3(-.12f, .03f, -.1f), offset.rotation * handRotation * Quaternion.Euler(0, 35, 0));
            SetEye(initialEye, initialLook); yield return Settle(.3f);
            Check(!surface.Dragging && SamePose(released, canvas), "Released caption stays at its world pose while head and hand move");

            // Positive control: the exact same prop is natively selectable once its UI obstruction is gone.
            ui.DismissWords(); yield return Settle(.25f);
            yield return Aim(1, behindHandle.transform.position);
            grip = 1; yield return WaitUntil(() => prop.isSelected, 2f);
            Check(prop.isSelected && prop.firstInteractorSelecting == (IXRSelectInteractor)hand,
                "Behind-centre prop has a working native Grip binding when the caption is hidden (positive control)");
            grip = 0; yield return Settle(.25f);
            Object.Destroy(behindHandle); behindHandle = null;
            VG_DialogueUI.RecallCurrentScene(origin.Camera.transform); yield return Settle(.25f);

            yield return Aim(0, rectangle.TransformPoint(rectangle.rect.center));
            leftGrip = 1; yield return Settle(.2f);
            var leftRay = leftHand.curveOrigin != null ? leftHand.curveOrigin : leftHand.transform;
            var selectReader = leftHand.selectInput;
            var selectAction = selectReader.inputActionReferencePerformed != null ? selectReader.inputActionReferencePerformed.action : selectReader.inputActionPerformed;
            var leftPlane = new Plane(rectangle.forward, rectangle.position);
            var leftAim = new Ray(leftRay.position, leftRay.forward);
            bool leftPlaneHit = leftPlane.Raycast(leftAim, out float leftDistance);
            log.Add("Left Grip diagnostic: device=" + left.grip.ReadValue() + ", performed=" + selectReader.ReadIsPerformed() +
                ", tracking=" + left.trackingState.ReadValue() + ", selected=" + leftHand.hasSelection + ", dragging=" + surface.Dragging +
                ", enabled=" + leftHand.isActiveAndEnabled + ", far=" + leftHand.enableFarCasting + ", UI=" + leftHand.enableUIInteraction +
                ", action=" + selectAction?.name + ", action enabled=" + selectAction?.enabled + ", phase=" + selectAction?.phase +
                ", hit=" + (leftHand.TryGetCurrentUIRaycastResult(out var leftUiHit) && leftUiHit.gameObject != null ? leftUiHit.gameObject.name : "none") +
                ", handle distance=" + Vector3.Distance(leftRay.position, surface.GripHandlePoint).ToString("F3") +
                ", tangent error=" + Vector3.Angle(leftRay.forward, surface.GripHandlePoint - leftRay.position).ToString("F2") +
                ", plane hit=" + leftPlaneHit + ", plane distance=" + leftDistance.ToString("F3") +
                ", plane local=" + (leftPlaneHit ? rectangle.InverseTransformPoint(leftAim.GetPoint(leftDistance)).ToString("F2") : "none"));
            Check(surface.Dragging && leftHand.selectInput.ReadIsPerformed() && !leftHand.hasSelection,
                "Actual left Grip independently captures the caption centre");
            held = PoseOf(canvas); handBefore = PoseOf(leftHand.transform);
            var leftPosition = offset.TransformPoint(leftLocal) + initialLook * new Vector3(-.06f, .03f, .15f);
            var leftTurn = Quaternion.Euler(-8, -15, 9) * offset.rotation * leftRotation;
            leftLocal = offset.InverseTransformPoint(leftPosition); leftRotation = Quaternion.Inverse(offset.rotation) * leftTurn;
            yield return Settle(.25f);
            CheckFollowsController(held, handBefore, canvas, leftHand.transform,
                "Left Grip supports full controller-relative depth and rotation");
            leftGrip = 0; yield return Settle(.2f);
            Check(!surface.Dragging, "Left Grip release ends ownership without transferring to the right hand");
            for (int attempt = 0; attempt < 3; attempt++)
            {
                // Each attempt starts at a distinct tracked controller pose and an actual released Grip.
                // Let the native pose driver apply that pose before deriving aim from its curve origin.
                var start = initialEye + initialLook * new Vector3(-.22f - attempt * .035f, -.23f + attempt * .015f, .13f + attempt * .03f);
                leftLocal = offset.InverseTransformPoint(start);
                leftRotation = Quaternion.Inverse(offset.rotation) * Quaternion.LookRotation(surface.GripHandlePoint - start, Vector3.up);
                yield return Settle(.2f);
                yield return Aim(0, surface.GripHandlePoint);
                leftGrip = 1f; yield return Settle(.2f);
                Check(surface.Dragging && leftHand.selectInput.ReadIsPerformed() && !leftHand.hasSelection,
                    "Repeated left Grip " + (attempt + 1) + " captures the caption from a new native controller pose");
                leftGrip = 0f; yield return Settle(.2f);
                var leftReleased = PoseOf(canvas);
                leftLocal += new Vector3(-.04f, .02f, -.05f);
                leftRotation *= Quaternion.Euler(0, 12f, -5f);
                yield return Settle(.2f);
                Check(!surface.Dragging && SamePose(leftReleased, canvas),
                    "Repeated left Grip " + (attempt + 1) + " release keeps the caption fixed as the controller moves away");
            }
            yield return CheckWholeCaptionFace(ui, box, initialEye, initialLook);

            var centre = rectangle.TransformPoint(rectangle.rect.center);
            var backEye = centre + canvas.forward * .85f;
            SetEye(backEye, Quaternion.LookRotation(centre - backEye, Vector3.up));
            SetHand(backEye - Vector3.up * .2f, Quaternion.LookRotation(surface.CloseButton.transform.position - backEye));
            yield return Settle(.25f);
            yield return Aim(1, surface.CloseButton.transform.position);
            Check(!hand.TryGetCurrentUIRaycastResult(out var backHit) || backHit.gameObject != surface.CloseButton.gameObject,
                "The reversed caption does not expose its close button to the native UI ray");
            yield return PullTrigger();
            Check(!ui.WordsDismissed && !surface.Dragging, "Actual Trigger from the back neither closes nor drags the caption");
            Shot("native-grip-back");
            yield return Aim(1, rectangle.TransformPoint(rectangle.rect.center));
            grip = 1; yield return Settle(.2f);
            centre = rectangle.TransformPoint(rectangle.rect.center);
            var forward = (centre - origin.Camera.transform.position).normalized;
            var upright = Vector3.ProjectOnPlane(Vector3.up, forward).normalized;
            Check(surface.Dragging && Vector3.Dot(rectangle.forward, forward) > .99f && Vector3.Dot(rectangle.up, upright) > .99f,
                "Gripping the rear CENTRE presents its readable front upright once");
            stillHeld = PoseOf(canvas);
            SetEye(backEye + new Vector3(.04f, .03f, 0), offset.rotation * eyeRotation * Quaternion.Euler(0, 25, 20));
            yield return Settle(.25f);
            Check(SamePose(stillHeld, canvas), "Backside re-grab does not start following later head movement");

            // Tracking loss must end the hold and require a new press after tracking recovers.
            rightTracked = false; yield return Settle(.25f);
            var trackingRelease = PoseOf(canvas);
            Check(!surface.Dragging, "Losing the right controller tracking cancels Grip ownership");
            rightTracked = true;
            SetHand(offset.TransformPoint(handLocal) + new Vector3(.1f, .04f, .1f), offset.rotation * handRotation);
            yield return Settle(.25f);
            Check(!surface.Dragging && SamePose(trackingRelease, canvas), "Tracking recovery with Grip still held cannot resume a stale hold");
            grip = 0; yield return Settle(.2f);

            SetEye(initialEye, initialLook); yield return Settle(.2f);
            VG_DialogueUI.RecallCurrentScene(origin.Camera.transform); yield return Settle(.2f);
            SetHand(initialEye + initialLook * new Vector3(.18f, -.25f, .15f), initialLook);
            yield return Aim(1, surface.GripHandlePoint);
            grip = 1; yield return Settle(.2f);
            Check(surface.Dragging, "A fresh Grip press can capture the caption after tracking recovery");
            ui.DismissWords(); yield return Settle(.2f);
            Check(!surface.Dragging && !ui.SpokenWordsVisible, "Hiding a held caption cancels its Grip ownership");
            VG_DialogueUI.RecallCurrentScene(origin.Camera.transform); yield return Settle(.2f);
            var recalledWhileHeld = PoseOf(canvas);
            SetHand(offset.TransformPoint(handLocal) + new Vector3(.08f, 0, .06f), offset.rotation * handRotation);
            yield return Settle(.2f);
            Check(!surface.Dragging && SamePose(recalledWhileHeld, canvas), "Recall while Grip remains down does not restore the cancelled drag");
            grip = 0; yield return Settle(.2f);

            // Native XRI ownership is checked with the actual scene notebook, never SelectEnter/HoldFallback.
            ui.DismissWords(); yield return Settle(.2f);
            var book = sceneGame.sketchbook.GetComponent<XRGrabInteractable>();
            var bookCollider = sceneGame.sketchbook.GetComponent<BoxCollider>();
            yield return Aim(1, bookCollider.bounds.center);
            grip = 1; yield return WaitUntil(() => book.isSelected, 2f);
            bool bookHeld = book.isSelected && book.firstInteractorSelecting == (IXRSelectInteractor)hand && !sceneGame.sketchbook.HeldByFallback;
            Check(bookHeld, "Actual right Grip selects the existing notebook through XRI before the ownership test");
            if (bookHeld)
            {
                VG_DialogueUI.RecallCurrentScene(origin.Camera.transform); yield return Settle(.25f);
                var beforeBookAim = PoseOf(canvas);
                yield return Aim(1, rectangle.TransformPoint(rectangle.rect.center)); yield return Settle(.25f);
                Check(book.isSelected && book.firstInteractorSelecting == (IXRSelectInteractor)hand && !surface.Dragging && SamePose(beforeBookAim, canvas),
                    "Holding the notebook across the caption body never steals its Grip or moves the caption");
            }
            grip = 0; yield return Settle(.3f);
            Check(!book.isSelected, "Actual Grip release releases the scene notebook after the ownership test");

            VG_DialogueUI.RecallCurrentScene(origin.Camera.transform); yield return Settle(.25f);
            yield return Aim(1, surface.GripHandlePoint); grip = 1; yield return Settle(.2f);
            Check(surface.Dragging, "Caption is actively held immediately before opening Menu");
            var textBeforeMenu = string.Join("|", box.Labels.Select(t => t.text));
            var page = (VG_Paging)typeof(VG_DialogueUI).GetField("paging", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(ui);
            int pageBeforeMenu = page.Current;
            yield return PressMenu();
            Check(!surface.Dragging && PlayerMenu.ModalOpen, "Actual Menu button cancels active caption Grip before opening the menu");
            grip = 0; yield return Settle(.2f);
            var menu = Object.FindAnyObjectByType<PlayerMenuPanel>();
            if (menu == null) { Check(false, "Native Menu exists for Show last dialogue"); yield break; }
            yield return CheckMenuGrip(menu);
            yield return Press(menu.GetComponentsInChildren<Button>().Single(b => b.name == "Nav Controls"));
            var bring = menu.GetComponentsInChildren<Button>().Single(b => b.name == "Show last dialogue");
            int recallClicks = 0; bool guardedClose = false;
            UnityEngine.Events.UnityAction observeRecall = () => { recallClicks++; guardedClose = !PlayerMenu.ModalOpen && PlayerMenu.BlocksSceneInput; };
            bring.onClick.AddListener(observeRecall);
            yield return Press(bring);
            bring.onClick.RemoveListener(observeRecall);
            Check(recallClicks == 1 && guardedClose && !PlayerMenu.ModalOpen && !menu.gameObject.activeSelf,
                "Actual Trigger invokes Show last dialogue once, closes Menu and guards its closing frame");
            centre = rectangle.TransformPoint(rectangle.rect.center);
            var eyeNow = origin.Camera.transform;
            var viewUp = Vector3.ProjectOnPlane(Vector3.up, eyeNow.forward).normalized;
            Check(ui.SpokenWordsVisible && !ui.IsSpeaking && page.Current == pageBeforeMenu &&
                string.Join("|", box.Labels.Select(t => t.text)) == textBeforeMenu,
                "Native Menu recall preserves the retained words and page without replaying speech");
            bool AtSpeaker()
            {
                if (ui.SpeakerAnchor == null || !ui.FollowingSpeaker) return false;
                var bottom = rectangle.TransformPoint(new Vector3(rectangle.rect.center.x, rectangle.rect.yMin, 0f));
                return Vector3.Angle(bottom - eyeNow.position, ui.SpeakerAnchor.position + Vector3.up * .29f - eyeNow.position) < .5f;
            }
            Check(ui.SpeakerAnchor != null ? AtSpeaker() : Vector3.Distance(centre, eyeNow.position + eyeNow.forward - viewUp * .15f) < .005f,
                "Native Menu recall restores the caption to the active speaker or unbound reading position");
            var finalPose = PoseOf(canvas);
            SetEye(initialEye + new Vector3(.07f, 0, -.05f), initialLook * Quaternion.Euler(10, -30, 20));
            yield return Settle(.3f);
            Check(ui.SpeakerAnchor != null ? AtSpeaker() : SamePose(finalPose, canvas), "Recall preserves the intended anchor after further head movement");
            Shot("native-grip-recalled");
            ui.DismissWords(); yield return Settle(.2f);
            yield return CheckGalleryCardPhysics();
        }

        IEnumerator CheckWholeCaptionFace(VG_DialogueUI ui, VG_DialogueBox box, Vector3 eye, Quaternion look)
        {
            var rectangle = (RectTransform)box.transform.Find("Panel");
            var surface = rectangle.GetComponent<VG_PanelInteraction>();
            var canvas = ui.SpeakerAnchor != null ? box.transform : ui.DisplayCanvas.transform;
            var text = box.Labels.First(label => label.gameObject.activeSelf);
            var textRect = text.rectTransform;
            float xInset = .01f / Mathf.Abs(rectangle.lossyScale.x);
            float yInset = .01f / Mathf.Abs(rectangle.lossyScale.y);
            var bounds = rectangle.rect;
            var targets = new List<(string label, RectTransform rect, Vector2 local)>
            {
                ("printed text body", textRect, new Vector2(textRect.rect.xMin + textRect.rect.width * .45f,
                    textRect.rect.yMax - Mathf.Min(textRect.rect.height, text.preferredHeight) * .5f)),
                ("left edge", rectangle, new Vector2(bounds.xMin + xInset, bounds.center.y)),
                ("right edge", rectangle, new Vector2(bounds.xMax - xInset, bounds.center.y)),
                ("lower edge", rectangle, new Vector2(bounds.center.x, bounds.yMin + yInset)),
                ("upper-left corner", rectangle, new Vector2(bounds.xMin + xInset, bounds.yMax - yInset)),
                ("upper-right corner", rectangle, new Vector2(bounds.xMax - xInset, bounds.yMax - yInset)),
                ("lower-left corner", rectangle, new Vector2(bounds.xMin + xInset, bounds.yMin + yInset)),
                ("lower-right corner", rectangle, new Vector2(bounds.xMax - xInset, bounds.yMin + yInset)),
            };
            for (int i = 0; i < targets.Count; i++)
            {
                SetEye(eye, look); yield return Settle(.1f);
                VG_DialogueUI.RecallCurrentScene(origin.Camera.transform); yield return Settle(.15f);
                var target = targets[i]; int index = i % 2;
                var controller = index == 0 ? leftHand : hand;
                var start = eye + look * new Vector3(index == 0 ? -.18f : .18f, -.25f, .15f);
                SetController(index, start, look); yield return Settle(.2f);
                yield return Aim(index, target.rect.TransformPoint(target.local));
                if (index == 0) leftGrip = 1f; else grip = 1f;
                yield return Settle(.2f);
                Check(surface.Dragging && controller.selectInput.ReadIsPerformed() && !controller.hasSelection && !ui.WordsDismissed,
                    "Native " + (index == 0 ? "left" : "right") + " Grip captures " + target.label + " (visible edges inset 10 mm)");
                var before = PoseOf(canvas); var controllerBefore = PoseOf(controller.transform);
                var local = index == 0 ? leftLocal : handLocal;
                var rotation = index == 0 ? leftRotation : handRotation;
                SetController(index, offset.TransformPoint(local) + look * new Vector3(.04f, .02f, .12f),
                    Quaternion.Euler(7f, 15f, -8f) * offset.rotation * rotation);
                yield return Settle(.2f);
                CheckFollowsController(before, controllerBefore, canvas, controller.transform,
                    "Grip from " + target.label + " moves the complete caption in depth and rotation");
                if (i == 0 || i == targets.Count - 1) Shot(i == 0 ? "native-whole-caption-text-held" : "native-whole-caption-edge-held");
                if (index == 0) leftGrip = 0f; else grip = 0f;
                yield return Settle(.2f);
                var released = PoseOf(canvas);
                local = index == 0 ? leftLocal : handLocal;
                rotation = index == 0 ? leftRotation : handRotation;
                SetController(index, offset.TransformPoint(local) + new Vector3(.06f, -.02f, -.06f), offset.rotation * rotation * Quaternion.Euler(0, 18, 0));
                yield return Settle(.2f);
                Check(!surface.Dragging && SamePose(released, canvas), "Release after " + target.label + " leaves the caption fixed");
            }
            SetEye(eye, look); yield return Settle(.1f);
            VG_DialogueUI.RecallCurrentScene(origin.Camera.transform); yield return Settle(.2f);
            for (int index = 0; index < 2; index++)
            {
                var outside = new Vector2(index == 0 ? bounds.xMin - .1f / Mathf.Abs(rectangle.lossyScale.x)
                    : bounds.xMax + .1f / Mathf.Abs(rectangle.lossyScale.x), bounds.center.y);
                yield return Aim(index, rectangle.TransformPoint(outside));
                var before = PoseOf(canvas);
                if (index == 0) leftGrip = 1f; else grip = 1f;
                yield return Settle(.2f);
                Check(!surface.Dragging && SamePose(before, canvas), "Native " + (index == 0 ? "left" : "right") + " Grip outside the visible caption does not capture it");
                if (index == 0) leftGrip = 0f; else grip = 0f;
                yield return Settle(.2f);
            }
            yield return Press(surface.CloseButton);
            Check(ui.WordsDismissed && !surface.Dragging, "Actual Trigger on × still closes after whole-face Grip, instead of moving the caption");
            VG_DialogueUI.RecallCurrentScene(origin.Camera.transform); yield return Settle(.2f);
            Shot("native-whole-caption-front");
        }
        void SetController(int index, Vector3 position, Quaternion rotation)
        {
            if (index == 1) { SetHand(position, rotation); return; }
            leftControlled = true;
            leftLocal = offset.InverseTransformPoint(position); leftRotation = Quaternion.Inverse(offset.rotation) * rotation;
        }

        IEnumerator CheckMenuGrip(PlayerMenuPanel menu)
        {
            var title = menu.transform.Find("Canvas/Title Bar (grab to move)").GetComponent<VG_PanelInteraction>();
            Check(title != null, "Real Menu title uses shared native Grip interaction");
            if (title == null) yield break;
            yield return Aim(1, title.GripHandlePoint);
            grip = 1; yield return Settle(.2f);
            Check(title.Dragging && PlayerMenu.ModalOpen, "Actual right Grip can move the open modal Menu itself");
            var before = PoseOf(menu.transform); var controllerBefore = PoseOf(hand.transform);
            SetHand(offset.TransformPoint(handLocal) + new Vector3(.08f, .04f, .16f),
                Quaternion.Euler(8, 13, -8) * offset.rotation * handRotation);
            yield return Settle(.25f);
            CheckFollowsController(before, controllerBefore, menu.transform, hand.transform,
                "Menu Grip supports controller depth and rotation rather than a flat drag plane");
            var moved = PoseOf(menu.transform);
            var savedEye = eyeLocal; var savedLook = eyeRotation;
            SetEye(offset.TransformPoint(eyeLocal) + new Vector3(.05f, .03f, -.04f), offset.rotation * eyeRotation * Quaternion.Euler(0, 25, 20));
            yield return Settle(.25f);
            Check(SamePose(moved, menu.transform), "Head-only movement leaves a held Menu at the same world pose");
            grip = 0; yield return Settle(.2f);
            eyeLocal = savedEye; eyeRotation = savedLook;
            SetHand(offset.TransformPoint(handLocal) + new Vector3(-.05f, .02f, -.06f), offset.rotation * handRotation * Quaternion.Euler(0, -10, 0));
            yield return Settle(.25f);
            Check(!title.Dragging && SamePose(moved, menu.transform), "Released Menu remains at the chosen pose as the head and controller move");
            yield return Press(menu.GetComponentsInChildren<Button>().Single(b => b.name == "Nav Audio"));
            var slider = menu.GetComponentInChildren<Slider>();
            var sliderRect = (RectTransform)slider.transform;
            float beforeVolume = PlayerMenuPreferences.MasterVolume;
            var sliderPoint = sliderRect.TransformPoint(sliderRect.rect.center + Vector2.right * sliderRect.rect.width * (beforeVolume < .5f ? .26f : -.26f));
            yield return Aim(1, sliderPoint);
            Check(hand.TryGetCurrentUIRaycastResult(out var volumeHit) && volumeHit.gameObject.transform.IsChildOf(slider.transform),
                "Native UI ray targets the moved Menu's real volume control");
            yield return PullTrigger();
            Check(Mathf.Abs(PlayerMenuPreferences.MasterVolume - beforeVolume) > .05f && SamePose(moved, menu.transform),
                "Native volume change updates preferences without resetting the moved Menu pose");
            yield return Press(menu.GetComponentsInChildren<Button>().Single(b => b.name == "Nav Settings"));
            var subtitles = menu.GetComponentsInChildren<Button>().Single(b => b.name == "Subtitles");
            yield return Press(subtitles);
            Check(!PlayerMenuPreferences.Subtitles && SamePose(moved, menu.transform),
                "Native Subtitles Off refresh leaves the moved Menu at its released pose");
            yield return Press(subtitles);
            Check(PlayerMenuPreferences.Subtitles && SamePose(moved, menu.transform),
                "Native Subtitles On refresh also preserves Menu pose for subsequent recall");
            Shot("native-menu-grip-released");
        }

        IEnumerator CheckGalleryCardPhysics()
        {
            // The production bridge and XRSimpleInteractable wiring are used on a small collider fixture.
            // This isolates Gallery's physics Select path; it is not a rendering or scene-placement assertion.
            galleryCardFixture = new GameObject("Gallery card physics guard (test fixture)");
            var detail = new GameObject("Movable Gallery detail", typeof(RectTransform));
            detail.SetActive(false); detail.transform.SetParent(galleryCardFixture.transform, false);
            detail.AddComponent<GalleryDetailPlacement>().enabled = false;
            var buttonObject = new GameObject("Gallery guarded action", typeof(RectTransform), typeof(Image), typeof(Button), typeof(BoxCollider));
            buttonObject.transform.SetParent(detail.transform, false);
            var collider = buttonObject.GetComponent<BoxCollider>(); collider.size = Vector3.one * .12f;
            buttonObject.GetComponent<RectTransform>().sizeDelta = Vector2.one * .12f;
            var button = buttonObject.GetComponent<Button>(); button.targetGraphic = buttonObject.GetComponent<Image>();
            var bridge = buttonObject.AddComponent<GalleryCardButton>();
            var interactable = buttonObject.AddComponent<XRSimpleInteractable>();
            interactable.colliders.Clear(); interactable.colliders.Add(collider);
            interactable.selectEntered.AddListener(bridge.Press);
            int clicks = 0; button.onClick.AddListener(() => clicks++);
            var eye = origin.Camera.transform;
            detail.transform.SetPositionAndRotation(eye.position + eye.forward * .7f, Quaternion.LookRotation(eye.forward, Vector3.up));
            detail.SetActive(true); Physics.SyncTransforms(); yield return Settle(.2f);
            Check(bridge.CanPressFrom(detail.transform.position - detail.transform.forward * .3f) &&
                !bridge.CanPressFrom(detail.transform.position + detail.transform.forward * .3f),
                "Production GalleryCardButton accepts the movable detail front and rejects its rear");
            var back = detail.transform.position + detail.transform.forward * .4f;
            SetHand(back, Quaternion.LookRotation(detail.transform.position - back));
            yield return Settle(.2f); yield return Aim(1, collider.bounds.center);
            grip = 1; yield return WaitUntil(() => interactable.isSelected, 1.5f);
            Check(interactable.isSelected && clicks == 0,
                "Actual native physics Select reaches the Gallery button from the rear but cannot invoke its action");
            grip = 0; yield return Settle(.25f);
            var front = detail.transform.position - detail.transform.forward * .4f;
            SetHand(front, Quaternion.LookRotation(detail.transform.position - front));
            yield return Settle(.2f); yield return Aim(1, collider.bounds.center);
            grip = 1; yield return WaitUntil(() => interactable.isSelected, 1.5f);
            Check(interactable.isSelected && clicks == 1,
                "The same real Gallery bridge invokes exactly once for native physics Select from its front");
            grip = 0; yield return Settle(.25f);
            buttonObject.transform.SetParent(galleryCardFixture.transform, true);
            Check(bridge.CanPressFrom(front) && bridge.CanPressFrom(back),
                "Fixed placard buttons without GalleryDetailPlacement retain their existing two-sided physics rule");
            Object.Destroy(galleryCardFixture); galleryCardFixture = null;
        }
        static Pose PoseOf(Transform target) => new Pose(target.position, target.rotation);
        static bool SamePose(Pose before, Transform target) => Vector3.Distance(before.position, target.position) < .003f && Quaternion.Angle(before.rotation, target.rotation) < .3f;
        void CheckFollowsController(Pose panelBefore, Pose controllerBefore, Transform panel, Transform controller, string message)
        {
            var turn = controller.rotation * Quaternion.Inverse(controllerBefore.rotation);
            var expected = controller.position + turn * (panelBefore.position - controllerBefore.position);
            Check(Vector3.Distance(panel.position, expected) < .005f && Quaternion.Angle(panel.rotation, turn * panelBefore.rotation) < .5f &&
                Vector3.Distance(panelBefore.position, panel.position) > .08f && Quaternion.Angle(panelBefore.rotation, panel.rotation) > 10f, message);
        }
        static IEnumerator WaitUntil(Func<bool> condition, float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            do { yield return null; } while (!condition() && Time.realtimeSinceStartup < end);
            yield return Settle(.1f);
        }
        IEnumerator Press(Button button, Vector3? aimPoint = null)
        {
            trigger = 0;
            Vector3 target = aimPoint ?? button.transform.position;
            for (int i = 0; i < 10; i++)
            {
                var ray = hand.curveOrigin != null ? hand.curveOrigin : hand.transform;
                var correction = Quaternion.FromToRotation(ray.forward, (target - ray.position).normalized);
                SetHand(offset.TransformPoint(handLocal), correction * offset.rotation * handRotation);
                yield return Settle(.04f);
            }
            Check(hand.TryGetCurrentUIRaycastResult(out var hit) && hit.gameObject == button.gameObject,
                "Existing NearFar ray targets " + button.name + " at " + Vector3.Distance(hand.curveOrigin.position, button.transform.position).ToString("F2") + " m");
            trigger = 1; yield return Settle(.08f);
            // Six millimetres of hand aim drift stays inside the same button but
            // catches a parent panel stealing the press as a zero-threshold drag.
            var rayNow = hand.curveOrigin != null ? hand.curveOrigin : hand.transform;
            var driftTarget = target + button.transform.right * (aimPoint.HasValue ? -.006f : .006f);
            var drift = Quaternion.FromToRotation(rayNow.forward, (driftTarget - rayNow.position).normalized);
            SetHand(offset.TransformPoint(handLocal), drift * offset.rotation * handRotation);
            yield return Settle(.16f);
            if (dialogueOnly)
            {
                var reader = hand.uiPressInput;
                var action = reader.inputActionReferencePerformed != null ? reader.inputActionReferencePerformed.action : reader.inputActionPerformed;
                log.Add("Press diagnostic: device="+right.trigger.ReadValue()+", UI performed="+reader.ReadIsPerformed()+
                    ", action="+action?.name+", enabled="+action?.enabled+", phase="+action?.phase+
                    ", current hit="+(hand.TryGetCurrentUIRaycastResult(out var during)?during.gameObject.name:"none"));
            }
            trigger = 0; yield return Settle(.2f);
        }
        void ObserveBeginDrag(GameObject target, PointerEventData data)
            => log.Add("Native beginDrag: " + (target != null ? target.name : "none") + ", pressed=" + data?.pointerPress?.name + ", eligible=" + data?.eligibleForClick);
        void ObserveClick(GameObject target, PointerEventData data)
        { if (target != null) log.Add("Native pointerClick: " + target.name); }
        IEnumerator CheckControlsReturnAndLantern()
        {
            sceneGame = Object.FindAnyObjectByType<InnerFrame.StarryNight.SN_Game>();
            previousSceneInput = sceneGame.Input;
            sceneGame.Input = sceneInput = new InnerFrame.StarryNight.SN_InputXR(origin);
            var ui = sceneGame.ui;
            var box = ui.DisplayCanvas.GetComponentInChildren<VG_DialogueBox>(true);
            var group = box.GetComponent<CanvasGroup>();
            // A stable short caption is a presentation fixture; the real scene/input
            // still handles Menu and lantern progression, with no synthetic success.
            ui.Say("Vincent", "Your controls are ready. We can continue.", null);
            yield return Settle(.3f);
            var eye = offset.TransformPoint(eyeLocal);
            var look = offset.rotation * eyeRotation;
            var menuLook = look * Quaternion.Euler(0, -65, 0);
            SetEye(eye, menuLook); yield return Settle(.15f);
            yield return PressMenu();
            var panel = Object.FindAnyObjectByType<PlayerMenuPanel>();
            Check(panel != null && panel.gameObject.activeInHierarchy && PlayerMenu.ModalOpen,
                "Actual left Menu binding opens a modal menu");
            if (panel == null) yield break;
            Check(group.alpha <= .001f, "Open Menu temporarily hides Vincent subtitles");

            Vector3 lantern = sceneGame.lanternGrab.GetComponent<BoxCollider>().bounds.center;
            yield return Aim(1, lantern);
            Check(sceneGame.LanternTargeted(1), "Right controller genuinely targets the lantern behind the open-menu state");
            yield return PullTrigger();
            Check(!sceneGame.lantern.IsDown && !sceneGame.lantern.Dimming, "Open Menu blocks lantern Trigger");
            yield return Press(panel.GetComponentsInChildren<Button>().Single(b => b.name == "Nav Controls"));
            yield return Press(panel.GetComponentsInChildren<Button>().Single(b => b.name == "Open controller guide"));
            var guide = EntranceControllerGuide.Current;
            Check(guide != null && !panel.gameObject.activeSelf && PlayerMenu.ModalOpen,
                "Menu Controls opens one guide and hides its parent Menu");
            if (guide == null) yield break;
            Shot("native-menu-controller-guide");
            yield return Press(guide.GetComponentInChildren<Button>());
            Check(EntranceControllerGuide.Current == null && panel.gameObject.activeInHierarchy && panel.CurrentPage == PlayerMenuPage.Controls,
                "Guide cross destroys the guide and returns to the Controls menu");
            Shot("native-controls-return-menu");
            yield return Press(panel.GetComponentsInChildren<Button>().Single(b => b.name == "Close"));
            SetEye(eye, look); yield return Settle(.3f);
            Check(!PlayerMenu.ModalOpen && EntranceControllerGuide.Current == null && !panel.gameObject.activeSelf,
                "Menu cross clears the entire modal stack instead of restoring a hidden guide");
            Check(group.alpha > .99f, "Vincent subtitles reappear after Menu closes");

            SetEye(eye, menuLook); yield return Settle(.15f); yield return PressMenu();
            yield return Press(panel.GetComponentsInChildren<Button>().Single(b => b.name == "Nav Controls"));
            yield return Press(panel.GetComponentsInChildren<Button>().Single(b => b.name == "Open controller guide"));
            yield return PressMenu();
            Check(EntranceControllerGuide.Current == null && panel.gameObject.activeInHierarchy && panel.CurrentPage == PlayerMenuPage.Controls,
                "Menu button also backs out of a guide to Controls without suspending it");
            yield return PressMenu();
            Check(!PlayerMenu.ModalOpen && EntranceControllerGuide.Current == null,
                "A second Menu press resumes gameplay without an orphan modal");
            SetEye(eye, look); yield return Settle(.3f);

            // Deliberately put a visible world caption in front of the lantern ray.
            // The same hand must not click through it into the scene.
            ui.Say("Vincent", "This caption owns the pointer aimed at it.", null);
            VG_DialogueUI.RecallCurrentScene(origin.Camera.transform);
            yield return Settle(.3f);
            var canvas = ui.SpeakerAnchor != null ? box.transform : ui.DisplayCanvas.transform;
            var panelRect = (RectTransform)box.transform.Find("Panel");
            yield return Aim(1, lantern);
            var rightOrigin = hand.curveOrigin != null ? hand.curveOrigin : hand.transform;
            var direction = (lantern - rightOrigin.position).normalized;
            canvas.rotation = Quaternion.LookRotation(direction, Vector3.up);
            canvas.position += rightOrigin.position + direction * .5f - panelRect.TransformPoint(panelRect.rect.center);
            Canvas.ForceUpdateCanvases(); yield return Settle(.3f);
            sceneInput.TryGetAim(1, out var rightAim);
            Check(VG_PanelInteraction.BlocksHand(sceneInput.Hand(1), rightAim) && sceneGame.LanternTargeted(1),
                "Positive occlusion setup: right-hand UI pointer covers the otherwise-targeted lantern");
            yield return PullTrigger();
            Check(!sceneGame.lantern.IsDown && !sceneGame.lantern.Dimming,
                "Trigger on a caption does not activate the lantern through that caption");
            // Reposition this draggable caption beside the lantern for an explicit
            // two-hand isolation fixture. Its original arrival pose may cover the
            // lantern, which would correctly keep blocking the right-hand trigger.
            float side = panelRect.rect.width * Mathf.Abs(panelRect.lossyScale.x) * .5f + .35f;
            Vector3 captionCenter = rightOrigin.position + direction * .65f - canvas.right * side;
            canvas.position += captionCenter - panelRect.TransformPoint(panelRect.rect.center);
            Canvas.ForceUpdateCanvases(); yield return Settle(.3f);
            yield return Aim(0, panelRect.TransformPoint(panelRect.rect.center));
            yield return Aim(1, lantern);
            sceneInput.TryGetAim(0, out var leftAim); sceneInput.TryGetAim(1, out rightAim);
            log.Add("Two-hand fixture: left UI=" + VG_PanelInteraction.BlocksHand(sceneInput.Hand(0), leftAim) +
                ", right UI=" + VG_PanelInteraction.BlocksHand(sceneInput.Hand(1), rightAim) +
                ", left native=" + (leftHand.TryGetCurrentUIRaycastResult(out var leftHit) ? leftHit.gameObject.name : "none") +
                ", right native=" + (hand.TryGetCurrentUIRaycastResult(out var rightHit) ? rightHit.gameObject.name : "none"));
            Check(VG_PanelInteraction.BlocksHand(sceneInput.Hand(0), leftAim) && !VG_PanelInteraction.BlocksHand(sceneInput.Hand(1), rightAim),
                "Left hand points at the caption while the right hand independently targets the lantern");
            Check(VG_PanelInteraction.ConsumingInput && !PlayerMenu.BlocksSceneInput && sceneGame.LanternTargeted(1),
                "A resting left UI pointer is not a global modal or closing-click guard");
            yield return PullTrigger();
            Check(sceneGame.lantern.IsDown || sceneGame.lantern.Dimming,
                "Right Trigger dims the actual lantern even while the left hand hovers a caption");
        }
        IEnumerator PressMenu()
        {
            menuPressed = true; yield return Settle(.12f); menuPressed = false; yield return Settle(.25f);
        }
        IEnumerator PullTrigger()
        {
            trigger = 1f; yield return Settle(.12f); trigger = 0f; yield return Settle(.25f);
        }
        IEnumerator Aim(int index, Vector3 target)
        {
            if (index == 0 && !leftControlled)
            {
                leftControlled = true;
                var p = offset.TransformPoint(eyeLocal) - origin.transform.right * .18f - Vector3.up * .25f + origin.transform.forward * .15f;
                leftLocal = offset.InverseTransformPoint(p); leftRotation = Quaternion.Inverse(offset.rotation) * Quaternion.LookRotation(target - p);
                // Before this call the left device used the idle/downward pose. The first correction must
                // read the newly tracked curve origin, not combine that old pose with this new rotation.
                yield return Settle(.2f);
            }
            var interactor = index == 0 ? leftHand : hand;
            for (int i = 0; i < 10; i++)
            {
                var ray = interactor.curveOrigin != null ? interactor.curveOrigin : interactor.transform;
                var correction = Quaternion.FromToRotation(ray.forward, (target - ray.position).normalized);
                if (index == 0) leftRotation = Quaternion.Inverse(offset.rotation) * correction * offset.rotation * leftRotation;
                else SetHand(offset.TransformPoint(handLocal), correction * offset.rotation * handRotation);
                yield return Settle(.04f);
            }
        }
        void SetEye(Vector3 p, Quaternion q) { eyeLocal = offset.InverseTransformPoint(p); eyeRotation = Quaternion.Inverse(offset.rotation) * q; }
        void SetHand(Vector3 p, Quaternion q) { handLocal = offset.InverseTransformPoint(p); handRotation = Quaternion.Inverse(offset.rotation) * q; }
        static IEnumerator Settle(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds; int frames = 0;
            do { frames++; yield return null; } while (frames < 4 || Time.realtimeSinceStartup < end);
        }
        void BeforeInput()
        {
            if (!push || InputState.currentUpdateType != InputUpdateType.Dynamic) return;
            InputSystem.QueueStateEvent(hmd, new XRSimulatedHMDState {
                centerEyePosition=eyeLocal, centerEyeRotation=eyeRotation, devicePosition=eyeLocal, deviceRotation=eyeRotation,
                leftEyePosition=eyeLocal,leftEyeRotation=eyeRotation,rightEyePosition=eyeLocal,rightEyeRotation=eyeRotation,isTracked=true,trackingState=3 });
            var state = new XRSimulatedControllerState { devicePosition=handLocal,deviceRotation=handRotation,trigger=trigger,grip=grip,isTracked=rightTracked,trackingState=rightTracked?3:0 };
            if (trigger > .5f) state = state.WithButton(ControllerButton.TriggerButton);
            if (grip > .5f) state = state.WithButton(ControllerButton.GripButton);
            InputSystem.QueueStateEvent(right,state);
            var other = new XRSimulatedControllerState {
                devicePosition=leftControlled?leftLocal:eyeLocal + new Vector3(-.3f,-.5f,0),
                deviceRotation=leftControlled?leftRotation:Quaternion.Euler(70,0,0),grip=leftGrip,trigger=leftTrigger,isTracked=leftTracked,trackingState=leftTracked?3:0 };
            if (leftGrip > .5f) other = other.WithButton(ControllerButton.GripButton);
            if (leftTrigger > .5f) other = other.WithButton(ControllerButton.TriggerButton);
            InputSystem.QueueStateEvent(left,menuPressed?other.WithButton(ControllerButton.MenuButton):other);
        }
        void Shot(string name)
        {
            var camera = origin.Camera; var oldTarget = camera.targetTexture; var oldActive = RenderTexture.active;
            var target = new RenderTexture(1600,1000,24); var image = new Texture2D(1600,1000,TextureFormat.RGB24,false);
            try { camera.targetTexture=target; camera.Render(); RenderTexture.active=target; image.ReadPixels(new Rect(0,0,1600,1000),0,0); image.Apply(); File.WriteAllBytes(nativeOut+"/"+name+".png",image.EncodeToPNG()); }
            finally { camera.targetTexture=oldTarget; RenderTexture.active=oldActive; Object.Destroy(image); Object.Destroy(target); }
        }
        void Restore()
        {
            push=false; InputSystem.onBeforeUpdate-=BeforeInput;
            if(observedModule!=null) { observedModule.beginDrag-=ObserveBeginDrag; observedModule.pointerClick-=ObserveClick; }
            if(sceneGame!=null && previousSceneInput!=null)sceneGame.Input=previousSceneInput;
            if(frozenScene && sceneGame!=null) { sceneGame.enabled=previousGameEnabled; sceneGame.ui.autoStep=previousAutoStep; }
            if(behindHandle!=null) Object.Destroy(behindHandle);
            if(galleryCardFixture!=null) Object.Destroy(galleryCardFixture);
            if(checkGripMovement) { PlayerMenuPreferences.Subtitles=previousSubtitles; PlayerMenuPreferences.MasterVolume=previousMasterVolume; PlayerMenuPreferences.Save(); }
            sceneInput?.Dispose(); sceneInput=null;
            foreach(var device in new InputDevice[] { hmd,right,left }) if(device!=null && device.added) InputSystem.RemoveDevice(device);
            foreach(var component in disabled) if(component!=null) component.enabled=true;
            if(origin!=null) origin.gameObject.SetActive(originWasActive);
            if(desktop!=null) desktop.gameObject.SetActive(true);
            if(settings!=null) { settings.backgroundBehavior=oldBackground; settings.editorInputBehaviorInPlayMode=oldInput; }
            typeof(GalleryExperience).GetMethod("Reset",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);
            SessionState.SetBool(NativePending,false);
            SessionState.SetBool(NativeDialogue,false);
            SessionState.SetBool(NativeMenuFlow,false);
            SessionState.SetBool(NativeGrip,false);
        }
        void Finish()
        {
            if(finished)return; finished=true; Restore();
            log.Add("RESULT: "+passes+" passed, "+failures+" failed. Real scene NearFar and trigger bindings, simulated tracked devices; not a Quest readability or touch test.");
            File.WriteAllLines(nativeOut+(checkGripMovement?"/native-grip-checks.txt":checkMenuFlow?"/native-menu-flow-checks.txt":dialogueOnly?"/native-dialogue-close-checks.txt":"/native-controller-checks.txt"),log); Debug.Log(string.Join("\n",log));
            if(Application.isBatchMode) EditorApplication.Exit(failures==0?0:1); else EditorApplication.ExitPlaymode();
        }
        void OnDestroy() { if(!finished)Restore(); }
    }
    public class Runner : MonoBehaviour
    {
        readonly List<string> log = new List<string>();
        Camera eye;
        GalleryWelcomeVideo recorder;
        int failures;
        static readonly string[] Expected = { "01-Modes", "02-Gold", "02b-Bedroom", "03-Free", "04-Portrait", "05-Portrait-Closed", "06-Vincent", "07-Vincent-Closed" };
        readonly HashSet<string> captured = new HashSet<string>();
        void OnEnable() { Application.logMessageReceived += OnEngineLog; }
        void OnDisable() { Application.logMessageReceived -= OnEngineLog; }
        void OnEngineLog(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                Check(false, type + ": " + message + "\n" + stack);
        }
        void Check(bool ok, string message) { log.Add((ok ? "PASS " : "FAIL ") + message); if (!ok) failures++; }
        void Start()
        {
            Directory.CreateDirectory(Out);
            SceneManager.sceneLoaded += Offline;
            StopNetwork();
            StartCoroutine(Guard(Run()));
        }
        void LateUpdate()
        {
            if (recorder == null) return;
            try { recorder.Frame(Camera.main, false, Vector3.zero, Vector3.zero, false); }
            catch (Exception error) { Check(false, "Recording: " + error); recorder.Dispose(); recorder = null; }
        }
        void OnDestroy()
        {
            recorder?.Dispose(); recorder = null;
            SessionState.SetBool(Pending, false); SessionState.SetBool(Record, false);
        }
        IEnumerator Hold(string caption, float seconds, Action<float> animate = null)
        {
            if (recorder == null) yield break;
            recorder.Mark(caption);
            int frames = Mathf.RoundToInt(seconds * GalleryWelcomeVideo.Fps);
            for (int i = 0; i < frames; i++) { animate?.Invoke((i+1f)/frames); yield return null; }
        }
        static void StopNetwork()
        {
            if (NetworkSession.Instance == null) return;
            NetworkSession.Instance.StopAllCoroutines(); Object.DestroyImmediate(NetworkSession.Instance.gameObject);
        }
        static void Offline(Scene scene, LoadSceneMode mode) => new GameObject("Offline welcome check").AddComponent<CardCheckOffline>();
        IEnumerator Guard(IEnumerator run)
        {
            var work = new Stack<IEnumerator>(); work.Push(run);
            while (work.Count > 0)
            {
                object next;
                try { if (!work.Peek().MoveNext()) { work.Pop(); continue; } next = work.Peek().Current; }
                catch (Exception e)
                {
                    Check(false, e.ToString());
                    while (work.Count > 0) (work.Pop() as IDisposable)?.Dispose();
                    break;
                }
                if (next is IEnumerator nested) work.Push(nested); else yield return next;
            }
            if (recorder != null)
            {
                yield return Hold($"Result: {log.Count - failures} checks passed, {failures} failed. Unity simulation only.", 3);
                try { recorder?.Finish(log); }
                catch (Exception error) { Check(false, "Finishing recording: " + error); }
                finally { recorder?.Dispose(); recorder = null; }
            }
            SceneManager.sceneLoaded -= Offline;
            typeof(GalleryExperience).GetMethod("Reset", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
            SessionState.SetBool(Pending, false);
            SessionState.SetBool(Record, false);
            if (Preview)
            {
                foreach (string name in Expected)
                    if (!captured.Contains(name)) Check(false, "Missing camera capture: " + name);
                log.Add("INFO Unity " + Application.unityVersion + " / " + SystemInfo.graphicsDeviceType +
                    ". Sample lines on live scene objects, no speech service.");
            }
            int passed = log.Count(s => s.StartsWith("PASS ", StringComparison.Ordinal));
            log.Add($"RESULT: {passed} passed, {failures} failed. Unity Play Mode, UGUI raycasts and pointer events; no headset test.");
            File.WriteAllLines(Out + "/play-checks.txt", log); Debug.Log(string.Join("\n", log));
            if (Preview) File.WriteAllLines(Path.Combine(OutputPath, failures == 0 ? "Verified.txt" : "Failure.txt"), log);
            if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
            else
            {
                if (Preview) EditorUtility.RevealInFinder(Path.Combine(OutputPath, failures == 0 ? "Verified.txt" : "Failure.txt"));
                EditorApplication.ExitPlaymode();
            }
        }
        static string OutputPath => SessionState.GetString(PreviewOutput, Out);
        static bool Preview => !string.IsNullOrEmpty(SessionState.GetString(PreviewOutput, ""));
        Button Button(string name) => Object.FindAnyObjectByType<PlayerMenuPanel>().GetComponentsInChildren<Button>().Single(b => b.name == name);
        IEnumerator Run()
        {
            Directory.CreateDirectory(OutputPath);
            float deadline = Time.realtimeSinceStartup + 25f;
            PlayerMenuPanel panel;
            do
            {
                yield return null;
                panel = Object.FindAnyObjectByType<PlayerMenuPanel>();
            } while ((panel == null || !panel.IsGalleryModePicker || SceneFader.IsFading || Camera.main == null)
                     && Time.realtimeSinceStartup < deadline);
            eye = Camera.main;
            if (eye == null || panel == null || !panel.IsGalleryModePicker || SceneFader.IsFading)
                throw new InvalidOperationException("No Gallery mode picker after arrival.");
            var guide = Object.FindAnyObjectByType<GalleryVisitGuide>();
            if (!guide) throw new InvalidOperationException("No GalleryVisitGuide in Gallery.");
            Check(!Object.FindAnyObjectByType<GalleryWelcomeSign>() && !GameObject.Find("Welcome_Frame"),
                "The Gallery's old welcome stand is absent");
            Check(PlayerMenu.ModalOpen && !EntranceControllerGuide.IsOpen && !guide.TrailVisible &&
                !GalleryExperience.HasChosen, "First visit waits for a choice and hides the trail");
            var desktop = Object.FindAnyObjectByType<DesktopTestRig>();
            if (desktop != null) desktop.enabled = false;
            if (SessionState.GetBool(Record, false)) recorder = new GalleryWelcomeVideo(Out);
            var arrival = new Pose(eye.transform.position, eye.transform.rotation);
            yield return null; yield return null;
            Canvas.ForceUpdateCanvases();
            var guided = Button("Follow Vincent");
            var freely = Button("Explore Freely");
            Check(guided && freely && guided.IsInteractable() && freely.IsInteractable() &&
                guided.image.sprite == MenuLook.NameTabSprite && MenuLook.NameTabSprite != null &&
                guided.GetComponentInChildren<Text>().font == MenuLook.Font, "Both modes are enabled and share the player menu artwork and font");
            Shot("01-Modes");
            yield return Hold("Choose Your Experience", 2);
            yield return SelectByRay(guided);
            Check(GalleryExperience.HasChosen && GalleryExperience.Selected == GalleryExperience.Mode.Guided &&
                !PlayerMenu.ModalOpen && SceneManager.GetActiveScene().name == PaintingNames.Gallery,
                "Follow Vincent closes the picker without changing scenes");
            deadline = Time.realtimeSinceStartup + 20f;
            while (!guide.DestinationStarVisible && Time.realtimeSinceStartup < deadline) yield return null;
            if (!guide.TrailVisible || !guide.DestinationStarVisible || guide.Route.Count < 2 ||
                !guide.GuidingToPortrait || guide.SparkleCount == 0)
                throw new InvalidOperationException("No fully revealed guided route to the portrait.");
            var paint = guide.GetComponent<MeshRenderer>();
            var mesh = guide.GetComponent<MeshFilter>().sharedMesh;
            if (!paint || !mesh || mesh.vertexCount < 4 || !paint.sharedMaterial || !paint.sharedMaterial.shader ||
                !paint.sharedMaterial.shader.isSupported || paint.sharedMaterial.shader.name != "InnerFrame/Gallery/GildedTrail" ||
                ShaderUtil.ShaderHasError(paint.sharedMaterial.shader))
                throw new InvalidOperationException("The golden shader or route mesh is missing or invalid.");
            var toward = Vector3.ProjectOnPlane(guide.Route[guide.Route.Count - 1] - eye.transform.position, Vector3.up);
            if (toward.sqrMagnitude < 1f) throw new InvalidOperationException("No visible forward route from spawn.");
            var portrait = GameObject.Find("Slot_SelfPortrait").transform;
            var firstGoal = guide.Route[guide.Route.Count-1];
            Check(Vector3.ProjectOnPlane(firstGoal - portrait.position - portrait.forward * 1.2f, Vector3.up).magnitude < .1f
                && GalleryExperience.NextStop == "PaintedBedroom" && GalleryExperience.StopCount == 4 &&
                GalleryExperience.CompletedCount == 0, "First trail ends at the self-portrait without creating a fifth story stop");
            eye.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(portrait.position - arrival.position,Vector3.up)) * Quaternion.Euler(13,0,0);
            yield return new WaitForSecondsRealtime(.32f);
            Shot("02-Gold", paint);
            yield return Hold("The golden trail leads to Vincent’s self-portrait.", 2);
            var guidedLook = eye.transform.rotation;
            var close = portrait.position + portrait.forward * 1.45f;
            close.y = 1.60f;
            eye.transform.SetPositionAndRotation(close, Quaternion.LookRotation(portrait.forward));
            yield return new WaitForSecondsRealtime(1.72f);
            Check(guide.GuidingToPortrait && !guide.TrailVisible && !GalleryExperience.PortraitSeen,
                "Standing beside the portrait facing away does not advance the route");
            eye.transform.LookAt(portrait.position);
            yield return new WaitForSecondsRealtime(.25f);
            Check(guide.GuidingToPortrait, "A passing glance does not skip the introduction");
            if (AllSpeakers)
            {
                var speaker = GameObject.Find("VanGogh_Portrait").GetComponent<SpeechToProxy>();
                var clip = AudioClip.Create("Portrait pacing check", 3 * 16000, 1, 16000, false);
                speaker.Say(clip, "Let me show you my paintings.");
                yield return new WaitForSecondsRealtime(1.75f);
                Check(speaker.IsBusy && guide.GuidingToPortrait && !guide.TrailVisible,
                    "The route waits while the portrait is speaking");
                deadline = Time.realtimeSinceStartup + 5;
                while (speaker.IsBusy && Time.realtimeSinceStartup < deadline) yield return null;
                if (speaker.voice && speaker.voice.clip == clip) speaker.voice.clip = null;
                Object.Destroy(clip);
            }
            deadline = Time.realtimeSinceStartup + 12;
            while ((!guide.DestinationStarVisible || guide.GuidingToPortrait) && Time.realtimeSinceStartup < deadline) yield return null;
            var bedroom = Object.FindObjectsByType<GalleryPainting>(FindObjectsSortMode.None).First(x => x.CanEnter && x.entrance.targetScene == "PaintedBedroom");
            Check(guide.Destination == "PaintedBedroom" && guide.DestinationStarVisible && guide.Route.Count > 1 &&
                GalleryExperience.PortraitSeen && GalleryExperience.CompletedCount == 0 &&
                Vector3.ProjectOnPlane(guide.Route[guide.Route.Count-1] - bedroom.Centre,Vector3.up).magnitude < 1.7f,
                "The second trail reaches The Bedroom at 0/4 " + (AllSpeakers ? "after the reply" : "without speech or microphone input"));
            // Stand back slightly so the frame, the turn and the end of the brushstroke share the view.
            var second = portrait.position + portrait.forward * 2.55f;
            second.y = 1.60f;
            eye.transform.SetPositionAndRotation(second, Quaternion.LookRotation(Vector3.ProjectOnPlane(bedroom.Centre - second, Vector3.up)) * Quaternion.Euler(12,0,0));
            yield return new WaitForSecondsRealtime(.45f);
            Shot("02b-Bedroom", paint);
            yield return Hold("The trail now points to The Bedroom.", 2);
            eye.transform.SetPositionAndRotation(arrival.position, arrival.rotation);
            PlayerMenu.Instance.Toggle();
            yield return null;
            yield return SelectByRay(Button("My Visit"));
            yield return SelectByRay(Button("Change mode"));
            Check(panel.IsGalleryModePicker && !guide.TrailVisible, "My Visit opens mode selection and hides the trail");
            yield return SelectByRay(Button("Explore Freely"));
            eye.transform.rotation = guidedLook;
            yield return null; yield return null;
            Check(!PlayerMenu.ModalOpen && GalleryExperience.Selected == GalleryExperience.Mode.Free &&
                !guide.TrailVisible && guide.Destination == null, "Free exploration disables the route and clears its target");
            Shot("03-Free");
            yield return Hold("Explore Freely leaves the Gallery floor clear.", 2);
            eye.transform.SetPositionAndRotation(arrival.position, arrival.rotation);
            if (Preview)
            {
                yield return PreviewDialogue(false);
                eye.transform.SetPositionAndRotation(arrival.position, arrival.rotation);
                PlayerMenu.Instance.OpenGalleryModes();
                yield return SelectByRay(Button("Follow Vincent"));
                Check(guide.Destination == "PaintedBedroom" && GalleryExperience.CompletedCount == 0,
                    "Changing mode preserves the introduction without granting activity credit");
                PlayerMenu.Instance.OpenPage(PlayerMenuPage.Gallery);
                yield return SelectByRay(Button("Enter now"));
                float limit = Time.realtimeSinceStartup + 90f;
                while ((SceneManager.GetActiveScene().name != "PaintedBedroom" || SceneFader.IsFading ||
                        Camera.main == null || Time.timeSinceLevelLoad < 2f) && Time.realtimeSinceStartup < limit) yield return null;
                if (SceneManager.GetActiveScene().name != "PaintedBedroom" || SceneFader.IsFading || Camera.main == null)
                    throw new InvalidOperationException("The Bedroom did not finish loading from My Visit.");
                Check(GalleryExperience.Selected == GalleryExperience.Mode.Guided && !GalleryExperience.IsComplete("PaintedBedroom"),
                    "Entering The Bedroom retains Guided mode without completing the story");
                eye = Camera.main;
                var walker = Object.FindAnyObjectByType<InnerFrame.PaintedBedroom.PaintedBedroomWalker>();
                if (walker != null) walker.enabled = false;
                var fallbackRig = Object.FindAnyObjectByType<DesktopTestRig>();
                if (fallbackRig != null) fallbackRig.enabled = false;
                PlayerMenu.Instance.PreparePanelInput();
                yield return PreviewDialogue(true);
                if (AllSpeakers) yield return OtherSpeakers();
                yield break;
            }
            var flow = new GameObject("Completed story fixture").AddComponent<VG_ExitFlow>();
            int asked = 0;
            flow.Over = () => true; flow.Ask = () => { asked++; return false; }; flow.askAfter = 0;
            flow.Step(1); flow.Step(1);
            Check(asked == 0 && flow.Now == VG_ExitFlow.Beat.Waiting, "Free mode suppresses automatic exit invitations");
            PlayerMenu.Instance.OpenGalleryModes();
            yield return SelectByRay(Button("Follow Vincent"));
            flow.Step(1);
            Check(asked == 1 && flow.Now == VG_ExitFlow.Beat.Choosing, "Guided mode enables Vincent's exit invitation");
            Object.Destroy(flow.gameObject);
            PlayerMenu.Instance.OpenPage(PlayerMenuPage.Gallery);
            yield return SelectByRay(Button("Enter now"));
            float until = Time.realtimeSinceStartup + 35;
            while ((SceneManager.GetActiveScene().name != "PaintedBedroom" || SceneFader.IsFading) && Time.realtimeSinceStartup < until) yield return null;
            Check(SceneManager.GetActiveScene().name == "PaintedBedroom" && !SceneFader.IsFading,
                "Enter now completes actual Gallery to Bedroom transition");
            Check(GalleryExperience.Selected == GalleryExperience.Mode.Guided && !GalleryExperience.IsComplete("PaintedBedroom"),
                "mode survives scene transition; arriving does not invent story completion");
            yield return Hold("Actual scene load complete: The Bedroom. Arrival does not mark its story complete.", 3);
            if (SceneManager.GetActiveScene().name == "PaintedBedroom")
            {
                SceneFader.Instance.FadeToScene("Gallery");
                until = Time.realtimeSinceStartup + 35;
                while ((SceneManager.GetActiveScene().name != "Gallery" || SceneFader.IsFading) && Time.realtimeSinceStartup < until) yield return null;
                yield return null;
                Check(SceneManager.GetActiveScene().name == "Gallery" && Object.FindObjectsByType<GalleryWelcomeSign>(FindObjectsSortMode.None).Length == 0 && !PlayerMenu.ModalOpen,
                    "return to Gallery does not recreate the stand or picker");
                Check(GalleryExperience.Selected == GalleryExperience.Mode.Guided && !EntranceControllerGuide.IsOpen,
                    "return keeps visitor mode without opening operation tutorial");
                var returnedGuide = Object.FindAnyObjectByType<GalleryVisitGuide>();
                Check(returnedGuide && returnedGuide.Destination == "PaintedBedroom" && GalleryExperience.CompletedCount == 0,
                    "Returning early does not restart the portrait or count The Bedroom");
                yield return Hold("Returned to Gallery: the selected mode retained, no automatic tutorial.", 3);
            }
            PlayerMenu.Instance.OpenControls();
            var overview = EntranceControllerGuide.Current;
            Check(overview != null, "Menu Controls opens the same manual overview");
            if (overview != null)
            {
                yield return Hold("Menu > Controls opens the same complete overview.", 2);
                var pos = overview.transform.position; var rot = overview.transform.rotation;
                var camera = Camera.main; var rig = Object.FindAnyObjectByType<DesktopTestRig>(); if (rig != null) rig.enabled = false;
                camera.transform.SetPositionAndRotation(camera.transform.position + Vector3.right * .3f, camera.transform.rotation * Quaternion.Euler(20,35,25));
                for (int i = 0; i < 6; i++) yield return null;
                Check(Vector3.Distance(pos,overview.transform.position) < .0001f && Quaternion.Angle(rot,overview.transform.rotation) < .001f,
                    "manual overview stays world-fixed across six live head-motion frames");
                overview.Close();
            }
        }
        // The batch Editor may have no focused Game tab. Raycast through the production
        // canvas and send real UGUI events only to the top hit. RunNativeBatch separately
        // exercises the tracked NearFarInteractor and physical trigger bindings.
        IEnumerator SelectByRay(Button button)
        {
            yield return null; yield return null;
            Canvas.ForceUpdateCanvases();
            if (!button || !button.isActiveAndEnabled || !button.IsInteractable())
                throw new InvalidOperationException("Unavailable control: " + (button ? button.name : "(missing)"));
            var sys = EventSystem.current;
            if (sys == null) throw new InvalidOperationException("No EventSystem for " + button.name);
            var start = eye.transform.position;
            var aim = button.transform.position;
            var end = aim + (aim-start).normalized * .06f;
            var data = new TrackedDeviceEventData(sys) { layerMask = ~0, button = PointerEventData.InputButton.Left,
                position = eye.WorldToScreenPoint(aim), rayPoints = new List<Vector3> { start, end } };
            var hits = new List<RaycastResult>();
            sys.RaycastAll(data, hits);
            var top = hits.Count == 0 ? null : ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
            if (top != button.gameObject)
                throw new InvalidOperationException("UI ray missed " + button.name + ". First hit: " + (hits.Count == 0 ? "none" : hits[0].gameObject.name));
            data.pointerCurrentRaycast = hits[0];
            data.pointerPressRaycast = hits[0];
            ExecuteEvents.Execute(top, data, ExecuteEvents.pointerEnterHandler);
            ExecuteEvents.Execute(top, data, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(top, data, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(top, data, ExecuteEvents.pointerClickHandler);
            ExecuteEvents.Execute(top, data, ExecuteEvents.pointerExitHandler);
            Check(true, "UGUI pointer hit " + button.name);
            yield return null; yield return null;
        }

        static bool AllSpeakers => Path.GetFileName(OutputPath).StartsWith("Speakers-", StringComparison.Ordinal);
        IEnumerator OtherSpeakers()
        {
            foreach (var scene in new[] { "CafeTerrace", "StarryNight", "AlmondStudio" })
            {
                yield return SceneManager.LoadSceneAsync(scene);
                float limit = Time.realtimeSinceStartup + 40f;
                while ((Camera.main == null || SceneFader.IsFading || Time.timeSinceLevelLoad < 1.5f)
                    && Time.realtimeSinceStartup < limit) yield return null;
                if (SceneManager.GetActiveScene().name != scene || Camera.main == null)
                    throw new InvalidOperationException("Failed to open " + scene);
                eye = Camera.main;
                var rig = Object.FindAnyObjectByType<DesktopTestRig>();
                if (rig != null) rig.enabled = false;
                var ui = VG_DialogueUI.ActiveViews.Single(v => v.gameObject.scene.name == scene && v.RespectSubtitlePreference);
                var head = ui.SpeakerAnchor;
                var animator = head == null ? null : head.GetComponentInParent<Animator>();
                if (animator == null || !animator.isHuman || animator.GetBoneTransform(HumanBodyBones.Head) != head)
                    throw new InvalidOperationException(scene + " has no live humanoid head binding.");
                Check(true, scene + " uses the animated head");
                // Keep the character animation live, but pause narration while using a fixed sample.
                var starry = Object.FindAnyObjectByType<InnerFrame.StarryNight.SN_Game>();
                if (starry) { starry.enabled = false; ui.autoStep = true; }
                var studio = Object.FindAnyObjectByType<InnerFrame.AlmondStudio.AS_Game>();
                if (studio) { studio.enabled = false; studio.StopAllCoroutines(); }
                if (ui.Voice != null) ui.Voice.Stop();
                PlayerMenu.Instance.PreparePanelInput();
                var front = Vector3.ProjectOnPlane(animator.transform.forward, Vector3.up).normalized;
                var view = head.position + front * 2.35f - Vector3.up * .13f;
                eye.fieldOfView = 60f;
                eye.transform.position = view;
                eye.transform.LookAt(head.position - Vector3.up * .08f, Vector3.up);
                bool before = PlayerMenuPreferences.Subtitles;
                const string key = "InnerFrame.PlayerMenu.Subtitles";
                bool had = PlayerPrefs.HasKey(key);
                try
                {
                    PlayerMenuPreferences.Subtitles = true;
                    string line = starry ? "Can you see the stars moving?" : studio ? "Look at the almond blossoms." : "The night is alive with colour.";
                    ui.Say("Vincent", line, null);
                    yield return new WaitForSecondsRealtime(.55f);
                    if (!ui.SpokenWordsVisible || !ui.FollowingSpeaker)
                        throw new InvalidOperationException(scene + " did not show its bound caption.");
                    var rect = (RectTransform)ui.LayoutRoot.Find("DialogueBox/Panel");
                    var close = rect.GetComponent<VG_PanelInteraction>().CloseButton;
                    Check(Above(rect,head), scene + " caption above head");
                    Shot(scene, caption: rect.GetComponentInParent<CanvasGroup>(), closeTarget: (RectTransform)close.transform, anchor: head);
                    yield return SelectByRay(close);
                    Check(ui.WordsDismissed && !ui.SpokenWordsVisible && ui.IsSpeaking, scene + " dismiss leaves the voice active");
                    ui.EndSpeech();
                    eye.transform.position += eye.transform.right * .25f;
                    Check(VG_DialogueUI.RecallCurrentScene(eye.transform) == 1 && ui.FollowingSpeaker && Above(rect,head),
                        scene + " recalled words are above the same head after a change of viewpoint");
                    ui.Clear();
                    yield return new WaitForSecondsRealtime(.35f);
                    if (!studio) yield return CheckQuestion(ui,scene);
                }
                finally
                {
                    PlayerMenuPreferences.Subtitles = before;
                    if (!had) PlayerPrefs.DeleteKey(key);
                }
            }
        }
        bool Above(RectTransform rect, Transform anchor)
        {
            var bottom = eye.WorldToViewportPoint(rect.TransformPoint(new Vector3(rect.rect.center.x,rect.rect.yMin,0f)));
            var head = eye.WorldToViewportPoint(anchor.position);
            return head.z > 0 && bottom.z > 0 && bottom.y > head.y && Mathf.Abs(bottom.x - head.x) < .025f;
        }
        IEnumerator CheckQuestion(VG_DialogueUI ui,string scene)
        {
            var card = VG_ChoiceCard.Make(ui.transform.root, ui, "Vincent", "Shall we walk a little farther into the night?",
                VG_ExitFlow.Follow, VG_ExitFlow.Back);
            try
            {
                card.Show();
                yield return null; yield return null;
                var panel = (RectTransform)card.Follow.Layout.Find("DialogueBox/Panel");
                Check(Above(panel,ui.SpeakerAnchor) && card.Buttons.All(b => card.Hit(new Ray(eye.transform.position,
                    b.position-eye.transform.position)) == Array.IndexOf(card.Buttons,b)), scene + " overhead question and both answers");
                Shot(scene + "-Question");
                yield return SelectByRay(panel.GetComponent<VG_PanelInteraction>().CloseButton);
                Check(card.Dismissed && !card.Shown,scene + " question closes with the cross");
                card.RestoreDismissed(); card.Show();
                yield return null;
                int picked = -1; card.Picked += i => picked = i;
                yield return SelectByRay(card.Buttons[0].GetComponent<Button>());
                Check(picked == 0 && Above(panel,ui.SpeakerAnchor),scene + " restored question accepts Follow");
            }
            finally { card.Hide(); Object.Destroy(card.gameObject); }
        }

        IEnumerator PreviewDialogue(bool bedroom)
        {
            string ownerName = bedroom ? "VG_Vincent" : "VanGogh_Portrait";
            var owner = GameObject.Find(ownerName);
            if (owner == null) throw new InvalidOperationException("Missing scene speaker " + ownerName);
            var ui = owner.GetComponentsInChildren<VG_DialogueUI>(true)
                .FirstOrDefault(v => v.isActiveAndEnabled && v.RespectSubtitlePreference && v.SpeakerAnchor != null);
            if (ui == null) throw new InvalidOperationException(ownerName + " has no bound speaker.");
            if (bedroom)
            {
                var body = owner.GetComponentsInChildren<Animator>(true).FirstOrDefault(v =>
                    v.avatar != null && v.avatar.isValid && v.isHuman);
                if (body == null || body.GetBoneTransform(HumanBodyBones.Head) != ui.SpeakerAnchor)
                    throw new InvalidOperationException("The live Vincent caption is not bound to his animated head.");
            }
            // The Bedroom greeting begins about two seconds after arrival. Let the current
            // clip finish and pause its script during the fixed-line capture, keeping animation live.
            var mirror = bedroom ? owner.GetComponent<MirrorScene>() : null;
            bool resumeMirror = mirror != null && mirror.enabled;
            bool before = PlayerMenuPreferences.Subtitles;
            const string key = "InnerFrame.PlayerMenu.Subtitles";
            bool hadSubtitles = PlayerPrefs.HasKey(key);
            try
            {
                if (resumeMirror) mirror.enabled = false;
                float quietBy = Time.realtimeSinceStartup + 45f;
                while (ui.Voice != null && ui.Voice.isPlaying && Time.realtimeSinceStartup < quietBy)
                    yield return null;
                if (ui.Voice != null && ui.Voice.isPlaying)
                    throw new InvalidOperationException("The speaker did not finish the introduction.");
                yield return null;
                PlayerMenuPreferences.Subtitles = true;
                var target = ui.SpeakerAnchor;
                // Face the portrait squarely. In the Bedroom keep the actual arrival position.
                if (!bedroom) eye.transform.position = owner.transform.position + owner.transform.forward * 2.25f;
                eye.fieldOfView = 65f;
                eye.transform.LookAt(target.position - Vector3.up * (bedroom ? .08f : .30f), Vector3.up);
                string line = bedroom ? "What do you notice about this room?" : "Let me show you my paintings.";
                ui.Say("Vincent", line, null);
                yield return new WaitForSecondsRealtime(.55f);
                var surface = ui.LayoutRoot.Find("DialogueBox/Panel").GetComponent<VG_PanelInteraction>();
                if (!ui.FollowingSpeaker || !ui.SpokenWordsVisible || !surface || !surface.CloseButton ||
                    !surface.CloseButton.isActiveAndEnabled || !surface.CloseButton.IsInteractable() ||
                    !surface.CloseButton.GetComponentsInChildren<Text>().Any(t => t.text == "×" && t.isActiveAndEnabled))
                    throw new InvalidOperationException(ownerName + " is missing a visible, interactive ×.");
                Check(true, ownerName + " has a speaker-bound C caption and active × button");
                if (!ui.LayoutRoot.Find("DialogueBox/Panel").GetComponentsInChildren<Text>()
                        .Any(t => t.name == "Words" && t.isActiveAndEnabled && t.text == line && t.color.a > .01f))
                    throw new InvalidOperationException("No active label for the sample line.");
                var wordsGroup = surface.GetComponentInParent<CanvasGroup>();
                if (!wordsGroup) throw new InvalidOperationException("Missing spoken-word group.");
                Shot(bedroom ? "06-Vincent" : "04-Portrait", caption: wordsGroup,
                    closeTarget: (RectTransform)surface.CloseButton.transform, anchor: target);
                yield return SelectByRay(surface.CloseButton);
                Check(ui.WordsDismissed && !ui.SpokenWordsVisible && ui.IsSpeaking &&
                    !wordsGroup.gameObject.activeInHierarchy && wordsGroup.alpha <= .01f,
                    "The upper-right cross hides the current words without ending the utterance");
                ui.Say("Vincent", "The rest of that same reply.", null, true);
                yield return new WaitForSecondsRealtime(.35f);
                if (!ui.WordsDismissed || ui.SpokenWordsVisible || surface.CloseButton.isActiveAndEnabled)
                    throw new InvalidOperationException("A streamed continuation reopened the dismissed words.");
                Shot(bedroom ? "07-Vincent-Closed" : "05-Portrait-Closed");
                ui.Say("Vincent", "A new line.", null);
                yield return new WaitForSecondsRealtime(.45f);
                Check(ui.SpokenWordsVisible && !ui.WordsDismissed, "New speech appears normally after closing a previous caption");
                ui.EndSpeech();
                yield return new WaitForSecondsRealtime(.75f);
                Check(ui.SpokenWordsVisible, "A short reading pause follows speech");
                yield return new WaitForSecondsRealtime(1.45f);
                Check(!ui.SpokenWordsVisible && ui.HasRecallableSpokenWords && !ui.WordsDismissed,
                    "Caption fades on its own and remains available for recall");
                if (AllSpeakers)
                {
                    Check(VG_DialogueUI.RecallCurrentScene(eye.transform) == 1 && ui.FollowingSpeaker
                        && Above((RectTransform)surface.transform, target),ownerName + " recall stays over the speaker");
                    if (bedroom) yield return CheckQuestion(ui,"PaintedBedroom");
                }
            }
            finally
            {
                PlayerMenuPreferences.Subtitles = before;
                if (!hadSubtitles) PlayerPrefs.DeleteKey(key);
                if (resumeMirror && mirror != null) mirror.enabled = true;
                if (ui != null) ui.Clear();
            }
        }

        void Shot(string name, MeshRenderer paint = null, CanvasGroup caption = null,
            RectTransform closeTarget = null, Transform anchor = null)
        {
            const int width = 1920, height = 1200;
            Canvas.ForceUpdateCanvases();
            var oldTarget = eye.targetTexture; var oldActive = RenderTexture.active;
            var target = RenderTexture.GetTemporary(width,height,24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(width,height,TextureFormat.RGB24,false);
            bool hidden = paint != null && paint.forceRenderingOff;
            float alpha = caption != null ? caption.alpha : 0f;
            try
            {
                eye.targetTexture = target;
                Color32[] Read()
                {
                    eye.Render(); RenderTexture.active = target;
                    image.ReadPixels(new Rect(0,0,width,height),0,0,false); image.Apply(false);
                    return image.GetPixels32();
                }
                Color32[] baseline = null;
                if (paint)
                {
                    if (hidden) throw new InvalidOperationException("The trail is hidden.");
                    paint.forceRenderingOff = true; baseline = Read(); paint.forceRenderingOff = false;
                }
                if (caption != null)
                {
                    var corners = new Vector3[4];
                    closeTarget.GetWorldCorners(corners);
                    bool InFrame(Vector3 point)
                    {
                        Vector3 v = eye.WorldToViewportPoint(point);
                        return v.z > eye.nearClipPlane && v.x > 0 && v.x < 1 && v.y > 0 && v.y < 1;
                    }
                    if (alpha < .5f || !corners.All(InFrame) || !InFrame(anchor.position) ||
                        eye.WorldToViewportPoint(closeTarget.position).y <= eye.WorldToViewportPoint(anchor.position).y)
                        throw new InvalidOperationException(name + ": the speaker and overhead close button must both be visible.");
                    caption.alpha = 0f;
                    Canvas.ForceUpdateCanvases();
                    baseline = Read();
                    caption.alpha = alpha;
                    Canvas.ForceUpdateCanvases();
                }
                var frame = Read();
                int gold = 0, changed = 0, magenta = 0, minimum = 765, maximum = 0;
                for (int i = 0; i < frame.Length; i++)
                {
                    var a = frame[i]; int value = a.r + a.g + a.b;
                    minimum = Math.Min(minimum, value); maximum = Math.Max(maximum, value);
                    if (a.r > 240 && a.b > 240 && a.g < 22) magenta++;
                    if (baseline == null) continue;
                    var b = baseline[i];
                    if (Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b) <= 50) continue;
                    changed++;
                    if (a.r > 130 && a.r > a.b + 32 && a.g > a.b + 12) gold++;
                }
                if (maximum - minimum < 55 || magenta > frame.Length / 100 || (paint && gold < 500))
                    throw new InvalidOperationException(name + " failed pixel validation. Gold changes: " + gold + ", magenta: " + magenta);
                if (caption != null && changed < 1500)
                    throw new InvalidOperationException(name + ": caption not distinguishable from the room (" + changed + " pixels).");
                File.WriteAllBytes(Path.Combine(OutputPath, name+".png"), image.EncodeToPNG());
                captured.Add(name);
                Check(true, name + " real camera frame" + (paint ? " with " + gold + " changed warm trail pixels" : ""));
            }
            finally
            {
                if (caption != null) caption.alpha = alpha;
                if (paint) paint.forceRenderingOff = hidden;
                eye.targetTexture = oldTarget; RenderTexture.active = oldActive;
                RenderTexture.ReleaseTemporary(target); Object.Destroy(image);
            }
        }
    }
}
