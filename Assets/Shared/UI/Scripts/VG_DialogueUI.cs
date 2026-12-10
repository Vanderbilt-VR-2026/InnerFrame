using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The dialogue UI for any scene. Vincent's words follow his speaker anchor. Hints and unbound
/// reading panels keep their own world placement. Subtitles and hints are separately dismissible
/// and drawn over the room. Put Assets/Shared/UI/Prefabs/VG_DialogueUI.prefab in a scene with a main camera, give it a
/// VG_DialogueSettings asset, and call Say, Clear and SetHint. It plays no sound: the caller plays the voice, and sets
/// Voice so the pages keep its time.
/// </summary>
public class VG_DialogueUI : MonoBehaviour
{
    static readonly HashSet<VG_DialogueUI> activeViews = new HashSet<VG_DialogueUI>();
    static ulong utteranceSequence;
    public static IEnumerable<VG_DialogueUI> ActiveViews => activeViews;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetViews() { activeViews.Clear(); utteranceSequence = 0; }
    void OnEnable() => activeViews.Add(this);
    void OnDisable() => activeViews.Remove(this);
    const float FadeSeconds = 0.2f;   // the box and the hint fade in and out

    public const float SpeechLinger = 1.5f;
    public const float SpeechFade = .4f;
    public Transform SpeakerAnchor { get; private set; }
    public bool FollowingSpeaker => SpeakerAnchor != null && RespectSubtitlePreference && !detached && !WordsDismissed
        && words != null && words.gameObject.activeInHierarchy;
    internal bool ChoiceVisible { get; set; }
    float speakerOffset;
    float linger = float.PositiveInfinity;
    bool detached;
    Transform initialEye;

    /// <summary>Bind before the first layout request. Only the spoken words follow this world-space
    /// point. Offsets are vertical metres, independent of the orientation of a moving head bone.</summary>
    public void BindSpeaker(Transform anchor, float verticalOffset = 0f)
    {
        SpeakerAnchor = anchor;
        speakerOffset = verticalOffset;
        detached = false;
        PositionSpeaker();
    }

    /// <summary>Vincent's humanoid head, or the supplied world-space marker for a stand-in.</summary>
    public void BindVincent(Transform actor, Transform fallback, float fallbackOffset)
    {
        var animator = actor != null ? actor.GetComponentInChildren<Animator>(true) : null;
        var bone = animator != null && animator.avatar != null && animator.avatar.isValid && animator.isHuman
            ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
        if (bone != null) BindSpeaker(bone, .29f);
        else BindSpeaker(fallback, fallbackOffset);
    }

    [Tooltip("This scene's placement and look. Set it before the first Say or SetHint.")] public VG_DialogueSettings settings;
    [Tooltip("Set by VanGoghAssetSetup.")] public Font font;
    [Tooltip("Set by VanGoghAssetSetup.")] public Sprite box, nameTab, hintPlate, star, starRing, key;
    [Tooltip("Off: whoever owns it calls Step (tests, or a caller with its own clock).")] public bool autoStep = true;

    /// <summary>The voice playing the line: while it plays the line's clip, its own time turns the pages.</summary>
    public AudioSource Voice { get; set; }
    /// <summary>The eye used for initial placement and pointer projection; null: the main camera.</summary>
    public Transform Head
    {
        get => follow != null ? follow.head : initialEye;
        set { initialEye = value; if (follow != null) follow.head = value; }
    }
    /// <summary>The caller's utterance is active, from Say until EndSpeech or Clear. A retained caption is not ongoing speech:
    /// animation and tutorial priority must not remain busy while the reader keeps the last words open.</summary>
    public bool IsSpeaking => utteranceActive;
    /// <summary>A visible instruction, including its fade out. Other instruction presenters can yield to it.</summary>
    public bool HintVisible => hintGroup != null && hintGroup.gameObject.activeInHierarchy && hintGroup.alpha > 0f;
    /// <summary>False for contextual instructions placed beside an object in the world.</summary>
    public bool FollowHead { get; set; } = true;
    /// <summary>Legacy flag retained for caller compatibility; shared panels always remain in world space.</summary>
    public bool LockToView
    {
        get => lockToView;
        set { lockToView = value; if (follow != null) follow.LockToView = value; }
    }
    /// <summary>True for a guide opened from the player menu itself.</summary>
    public bool ShowWhileMenuOpen { get; set; }
    /// <summary>Opt-in for spoken captions. Retain the last words for recall even after they fade.
    /// Temporary hints and tutorials keep their existing lifetimes.</summary>
    public bool RespectSubtitlePreference { get; set; }
    /// <summary>Optional owner close (full guide or first-use prompt). Ordinary captions dismiss only their words.</summary>
    public System.Action CloseRequested { get; set; }
    public bool WordsDismissed { get; private set; }
    public bool HintDismissed { get; private set; }
    /// <summary>A current spoken caption, including retained or deliberately dismissed words. Queries do not
    /// build a panel or restore tutorials. Menu temporarily hiding the canvas does not expire its caption.</summary>
    public bool HasRecallableSpokenWords => isActiveAndEnabled && !ChoiceVisible && RespectSubtitlePreference && !ShowWhileMenuOpen
        && CloseRequested == null && PlayerMenuPreferences.Subtitles && paging != null && paging.Showing && paging.Pages.Count > 0;
    /// <summary>Actual caption visibility, distinct from speech/audio activity and recall eligibility.</summary>
    public bool SpokenWordsVisible => isActiveAndEnabled && RespectSubtitlePreference && !WordsDismissed
        && words != null && words.gameObject.activeInHierarchy && words.alpha > .01f
        && follow != null && follow.DisplayCanvas.enabled && follow.DisplayCanvas.gameObject.activeInHierarchy
        && paging != null && paging.Current >= 0;
    public static bool CanRecallCurrentScene => CurrentSceneCaption() != null;
    /// <summary>The existing dialogue layout, for placement and accessory buttons using the same assets.</summary>
    public Transform LayoutRoot { get { Build(); return follow.Layout; } }
    public Canvas DisplayCanvas { get { Build(); return follow.DisplayCanvas; } }
    public Material OverlayMaterial { get { Build(); return onTop; } }
    /// <summary>The hint's line as last set, tokens included.</summary>
    public string HintLine { get; private set; }
    /// <summary>The resolved hint title, including a scene's more specific activity title.</summary>
    public string HintTitle { get; private set; }
    /// <summary>The box's height now, in metres.</summary>
    public float BoxHeight => dialogue != null ? dialogue.Height * settings.Scale : 0f;

    public SpeechToProxy AskVincent { get; set; }
    VG_DialogueBox askBox;

    bool ShowAskPrompt()
    {
        if (AskVincent == null && askBox == null) return false;
        var eye = Head != null ? Head : Camera.main != null ? Camera.main.transform : null;
        bool available = eye && SpeakerAnchor && AskVincent && AskVincent.isActiveAndEnabled
            && !AskVincent.ConversationActive && !AskVincent.IsBusy && string.IsNullOrEmpty(AskVincent.BlockedBy)
            && !(AskVincent.dialogueUI == null && hintShown)
            && !ChoiceVisible && !HintDismissed && !IsSpeaking && !words.gameObject.activeSelf
            && !(Voice && Voice.isPlaying) && !PlayerMenu.ModalOpen && !SceneFader.IsFading && !PaintingArrivalTitle.Visible;
        if (available)
        {
            Vector3 toSpeaker = SpeakerAnchor.position - eye.position;
            available = toSpeaker.sqrMagnitude <= 9f && Vector3.Angle(eye.forward, toSpeaker) <= 20f;
        }
        if (available && askBox == null)
        {
            askBox = VG_DialogueBox.Make(follow.Layout, settings, font, box, nameTab, starRing, star, onTop, true);
            askBox.name = "Ask Vincent";
            MenuLook.IconLine("Ask shortcut", askBox.Labels[0].transform.parent, "Hold {B} to ask Vincent",
                askBox.Cap, settings.wordsColour, Vector2.zero, onTop);
            foreach (var graphic in askBox.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
        }
        if (askBox != null)
        {
            askBox.gameObject.SetActive(available);
            if (available) PositionAboveSpeaker(askBox.transform, askBox.Height * settings.Scale, eye);
        }
        return available;
    }

    VG_FollowGroup follow;
    VG_DialogueBox dialogue;
    VG_Hint hint;
    VG_Paging paging;
    CanvasGroup words, hintGroup;
    Material onTop;
    AudioClip clip;
    bool hintShown;
    bool utteranceActive;
    bool lockToView;
    string hintIdentity;
    ulong lastUtterance;

    /// <summary>`text` from `speaker`, a sentence a page in time with `clip` (without one, 0.06 s a character), until Clear.</summary>
    public void Say(string speaker, string text, AudioClip clip, bool continuePresentation = false)
    {
        Build();
        if (string.IsNullOrEmpty(text)) { Clear(); return; }
        if (!paging.Showing && !hintShown) follow.Snap();
        if (!continuePresentation)
        {
            if (detached) VG_PanelInteraction.CancelMovesFor(dialogue.transform);
            detached = false;
            WordsDismissed = false;
        }
        linger = float.PositiveInfinity;
        this.clip = clip;
        utteranceActive = true;
        lastUtterance = ++utteranceSequence;
        dialogue.Speaker(speaker ?? "");
        int size = VG_UI.FontSize(dialogue.Cap);
        paging.Show(text, clip != null ? clip.length : 0f, size, size, VG_DialogueBox.MostLines, 0, RespectSubtitlePreference);
    }

    /// <summary>Repeated end notifications cannot reset the countdown. Paging keeps the last line for recall.</summary>
    public void EndSpeech()
    {
        Build();
        if (utteranceActive && SpeakerAnchor != null && RespectSubtitlePreference) linger = SpeechLinger;
        utteranceActive = false;
        paging.End(RespectSubtitlePreference);
    }

    /// <summary>Explicitly clears the words, retaining the existing short fade for scene transitions and other
    /// presentation changes. Use EndSpeech for normal narration completion, so the reader can keep the caption.</summary>
    public void Clear() { Build(); utteranceActive = false; paging.End(); }

    public void DismissWords()
    {
        Build(); WordsDismissed = true;
        words.alpha = 0f; words.gameObject.SetActive(false);
        CloseRequested?.Invoke();
    }
    public void DismissHint()
    {
        Build(); HintDismissed = true;
        hintGroup.alpha = 0f; hintGroup.gameObject.SetActive(false);
        CloseRequested?.Invoke();
    }
    public void RestoreDismissed()
    {
        if (!WordsDismissed && !HintDismissed) return;
        bool restoreHint = HintDismissed;
        if (WordsDismissed) linger = float.PositiveInfinity;
        WordsDismissed = HintDismissed = false;
        // Recalling only Vincent's words must not pull a separate hint toward the viewer.
        if (follow != null && (SpeakerAnchor == null || (restoreHint && !detached))) follow.Snap();
    }

    /// <summary>Restores the latest caption over its speaker. An unbound reader uses the supplied eye.
    /// A deliberate recall may restore its dismissed words, but never changes hints, paging, sound or progress.
    /// Returns the number recalled (zero or one); Subtitles off is respected.</summary>
    public static int RecallCurrentScene(Transform eyes)
    {
        if (eyes == null) return 0;
        var view = CurrentSceneCaption();
        if (view == null) return 0;
        var canvas = view.follow.DisplayCanvas;
        bool bound = view.SpeakerAnchor != null;
        var target = bound ? view.dialogue.transform : canvas.transform;
        VG_PanelInteraction.CancelMovesFor(target);
        view.detached = false;
        view.linger = float.PositiveInfinity;
        view.follow.head = eyes;
        if (!bound || !view.follow.Placed) view.follow.Snap();
        if (bound)
        {
            view.PositionAboveSpeaker(target, view.BoxHeight, eyes);
        }
        else
        {
            Vector3 up = Vector3.ProjectOnPlane(Vector3.up, eyes.forward);
            if (up.sqrMagnitude < .001f) up = Vector3.ProjectOnPlane(eyes.up, eyes.forward);
            var rotation = Quaternion.LookRotation(eyes.forward, up.normalized);
            target.rotation = rotation;
            var panel = (RectTransform)view.dialogue.transform.Find("Panel");
            var centre = eyes.position + eyes.forward - rotation * Vector3.up * .15f;
            target.position += centre - panel.TransformPoint(panel.rect.center);
        }
        canvas.worldCamera = eyes.GetComponent<Camera>();
        canvas.enabled = true;
        canvas.gameObject.SetActive(true);
        view.WordsDismissed = false;
        view.words.gameObject.SetActive(true);
        view.words.alpha = 1f;
        VG_PanelInteraction.Consume();
        return 1;
    }

    static VG_DialogueUI CurrentSceneCaption()
    {
        var scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded) return null;
        VG_DialogueUI latest = null;
        foreach (var view in activeViews)
        {
            if (view == null || view.gameObject.scene != scene || !view.HasRecallableSpokenWords) continue;
            if (latest == null || (view.IsSpeaking && !latest.IsSpeaking)
                || (view.IsSpeaking == latest.IsSpeaking && view.lastUtterance > latest.lastUtterance)) latest = view;
        }
        return latest;
    }

    /// <summary>The hint: `title` (null: the settings' hintTitle; empty: no title row) and one `line`, where {X} draws X
    /// in a button circle ("Hold {B} to talk"). A null or empty line hides the hint.</summary>
    public void SetHint(string title, string line)
    {
        Build();
        hintShown = !string.IsNullOrEmpty(line);
        HintTitle = title ?? settings.hintTitle;
        if (!hintShown) { HintLine = line; return; }
        string identity = HintTitle + "|" + line;
        if (identity != hintIdentity) { HintDismissed = false; hintIdentity = identity; }
        if (line != HintLine && settings.hintFadeIn > 0f) hintGroup.alpha = 0f;
        HintLine = line;
        title = HintTitle;
        int open = line.IndexOf('{'), close = open >= 0 ? line.IndexOf('}', open) : -1;
        if (close > open + 1) hint.Show(title, line.Substring(0, open).TrimEnd(), line.Substring(open + 1, close - open - 1), line.Substring(close + 1).TrimStart());
        else hint.Show(title, line);
    }

    /// <summary>Puts these texts' characters into the font's atlas at every size the UI uses, so it isn't rebuilt
    /// mid-scene (a rebuild can draw a frame of misplaced glyphs).</summary>
    public void Prewarm(IEnumerable<string> texts)
    {
        Build();
        string all = string.Concat(texts);
        foreach (var label in follow.Layout.GetComponentsInChildren<Text>(true)) font.RequestCharactersInTexture(all, label.fontSize, FontStyle.Normal);
    }

    /// <summary>Straight into place in front of the head (tests, renders, a teleport).</summary>
    public void Snap() { Build(); follow.Snap(); }

    void Update() { if (autoStep) Step(Time.deltaTime); }

    // The star sits over the speaker. Keep its bearing when a distant actor would put × beyond
    // the interaction ray. Only move the words, leaving any simultaneous hint where it opened.
    internal void PositionSpeaker()
    {
        if (!FollowingSpeaker || follow == null) return;
        var eye = follow.head != null ? follow.head : follow.DisplayCanvas.worldCamera != null
            ? follow.DisplayCanvas.worldCamera.transform : Camera.main != null ? Camera.main.transform : null;
        PositionAboveSpeaker(dialogue.transform, BoxHeight, eye);
    }

    // Choices share the same bearing even if the scene has disabled the voice presenter.
    internal void PositionAboveSpeaker(Transform target, float height, Transform eye)
    {
        if (eye == null || SpeakerAnchor == null || target == null) return;
        Vector3 delta = SpeakerAnchor.position + Vector3.up * speakerOffset - eye.position;
        if (delta.sqrMagnitude < .0001f) return;
        var direction = delta.normalized;
        var up = Vector3.ProjectOnPlane(Vector3.up, direction);
        if (up.sqrMagnitude < .001f) up = Vector3.ProjectOnPlane(eye.up, direction);
        var rotation = Quaternion.LookRotation(direction, up.normalized);
        var bottom = eye.position + direction * Mathf.Clamp(delta.magnitude, .94f, 1.30f);
        target.SetPositionAndRotation(bottom + rotation * Vector3.up * height, rotation);
    }

    /// <summary>One frame: pages, fades and speaker placement, also available to simulation clocks.</summary>
    public void Step(float dt)
    {
        Build();
        paging.Step(dt, Voice != null && clip != null && Voice.isPlaying && Voice.clip == clip ? Voice.time : (float?)null);
        bool allowed = ShowWhileMenuOpen || !PlayerMenu.ModalOpen;
        // Hiding subtitles does not end paging or speech priority; hints remain independent.
        bool visible = paging.Showing && !ChoiceVisible && !WordsDismissed && allowed && (!RespectSubtitlePreference || PlayerMenuPreferences.Subtitles);
        float held = Mathf.Min(dt, linger);
        linger = Mathf.Max(0f, linger - dt);
        if (linger > 0f || held > 0f) Fade(words, visible, held, FadeSeconds);
        if (linger <= 0f) Fade(words, false, dt - held, SpeechFade);
        Fade(hintGroup, hintShown && !HintDismissed && allowed && !PaintingArrivalTitle.Visible, dt, settings.hintFadeIn > 0f ? settings.hintFadeIn : FadeSeconds);
        follow.PlaceAutomatically = FollowHead;
        if (!FollowHead) follow.ReleaseView();
        bool askingAvailable = ShowAskPrompt();
        follow.DisplayCanvas.gameObject.SetActive(words.gameObject.activeSelf || hintGroup.gameObject.activeSelf || askingAvailable);
        if (FollowingSpeaker && !follow.Placed) follow.Step(0f);
        else PositionSpeaker();
    }

    void OnDestroy()
    {
        if (onTop == null) return;
        if (Application.isPlaying) Destroy(onTop); else DestroyImmediate(onTop);
    }

    // Built on first use, so the settings can be set after Instantiate. Laid out at VG_UI.UnitsPerMetre and scaled down.
    void Build()
    {
        if (paging != null) return;
        follow = gameObject.AddComponent<VG_FollowGroup>();
        follow.CreateLayout(settings);
        follow.head = initialEye;
        follow.SpeechOwner = this;
        follow.FitDialogueLayout = true;
        follow.LockToView = lockToView;
        onTop = VG_UI.NewOverlayMaterial("Vincent dialogue overlay");
        bool overhead = SpeakerAnchor != null && RespectSubtitlePreference;
        dialogue = VG_DialogueBox.Make(follow.Layout, settings, font, box, nameTab, starRing, star, onTop, overhead);
        follow.DialogueBox = dialogue;
        hint = VG_Hint.Make(follow.Layout, VG_DialogueBox.Above, settings, font, hintPlate, star, key, onTop);
        paging = new VG_Paging(dialogue.Labels, dialogue.TextWidth, settings.wordsColour);
        paging.Resize = lines => { dialogue.More = paging.Current < paging.Pages.Count - 1; dialogue.Lines(lines); };
        words = Hidden(dialogue.gameObject);
        hintGroup = Hidden(hint.gameObject);
        var panel = (RectTransform)dialogue.transform.Find("Panel");
        var interaction = VG_PanelInteraction.Attach(panel, overhead ? dialogue.transform : follow.DisplayCanvas.transform, DisplayCanvas, DismissWords);
        if (overhead)
        {
            interaction.WithWholeFaceGrip();
            interaction.DragStarted = () => detached = true;
            // He speaks while he hands things over (the Café frame and cup): a ray resting on his words must not refuse
            // that grab. They stay readable and closable with ×; they are no longer a native Grip target.
            interaction.NativeGrip = false;
            // Keep the existing 55 mm hit area, but inset its artwork into the rounded corner.
            var close = (RectTransform)interaction.CloseButton.transform;
            close.anchoredPosition = new Vector2(-VG_UI.U(.067f), -VG_UI.U(.058f));
            var grip = (RectTransform)panel.Find("Grip handle");
            if (grip != null) grip.anchoredPosition = new Vector2(0f, -VG_UI.U(.021f));
        }
        else interaction.WithWholeFaceGrip((RectTransform)dialogue.transform.Find("NameTab"));
        VG_PanelInteraction.Attach((RectTransform)hint.transform.Find("Plate"),
            overhead ? hint.transform : follow.DisplayCanvas.transform, DisplayCanvas, DismissHint)
            .WithWholeFaceGrip();
    }

    static CanvasGroup Hidden(GameObject panel)
    {
        var group = panel.AddComponent<CanvasGroup>();
        group.interactable = true;
        group.blocksRaycasts = true;
        group.alpha = 0f;
        panel.SetActive(false);
        return group;
    }

    static void Fade(CanvasGroup group, bool shown, float dt, float seconds)
    {
        group.alpha = Mathf.MoveTowards(group.alpha, shown ? 1f : 0f, dt / seconds);
        group.gameObject.SetActive(group.alpha > 0f || shown);
    }
}
