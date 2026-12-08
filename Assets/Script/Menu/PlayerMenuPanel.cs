using System;
using System.Collections.Generic;
using InnerFrame.Tutorial;
using InnerFrame.Gallery;
using InnerFrame.ArtworkCici;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

public enum PlayerMenuPage { Controls, Audio, Gallery, Settings, Restart, Leave }

/// <summary>Shared two-column menu. Navigation stays in place; only the right-hand content changes.
/// Built from the existing Vincent UI sprites/font. Opens in front, then stays in the world until moved.</summary>
public class PlayerMenuPanel : MonoBehaviour
{
    public const string BackLabel = "Back to Gallery";
    const float W = 820, H = 450, MetresPerPixel = .001f;
    const float SpawnDistance = 1.05f, DesktopDistance = 1.1f;
    static readonly string[] Labels = { "Controls", "Audio", BackLabel, "Settings", "Restart", "Leave session" };
    readonly Dictionary<PlayerMenuPage, Button> navigation = new Dictionary<PlayerMenuPage, Button>();
    readonly Dictionary<PlayerMenuPage, RectTransform> pages = new Dictionary<PlayerMenuPage, RectTransform>();
    readonly List<Button> confirmations = new List<Button>();
    Transform cam;
    RectTransform canvasRect;
    Canvas canvas;
    Text moveHint, volumeLabel, muteLabel, subtitleLabel, scaleLabel, credit;
    Slider volume;
    Button smaller, larger, recallDialogue, centerArtwork;
    string backScene;
    PlayerMenuPage cancelPage;
    bool built, isGallery;
    RectTransform modePicker;
    readonly Dictionary<GalleryExperience.Mode, Button> modeButtons = new Dictionary<GalleryExperience.Mode, Button>();
    Text visitStatus, visitList, visitNote, souvenirHint;
    Button changeMode, enterNow;
    RawImage souvenir;
    GalleryPainting almond;
    public bool IsGalleryModePicker => modePicker != null && modePicker.gameObject.activeInHierarchy;
    public Camera ViewingCamera => canvas != null ? canvas.worldCamera : null;
    Material overlayMaterial;
    Vector3 openingPosition;
    Quaternion openingRotation;
    float openingDepth;
    public Vector2 DragOffset { get; private set; }
    public bool IsQuickAudio { get; private set; }

    public PlayerMenuPage CurrentPage { get; private set; }
    public bool GalleryAvailable => !string.IsNullOrEmpty(backScene);
    public bool IsConfirmationPage => !IsGalleryModePicker && ((!isGallery && CurrentPage == PlayerMenuPage.Gallery) || CurrentPage == PlayerMenuPage.Restart || CurrentPage == PlayerMenuPage.Leave);
    public string ShownBackLabel => GalleryAvailable ? BackLabel : null;
    public event Action ControlsRequested;
    public event Action DialogueRecallRequested;
    public event Action<PlayerMenuPage> ConfirmRequested;
    public event Action Closed;

    public static PlayerMenuPanel Create(Camera camera)
    {
        var go = new GameObject("Player Menu Panel");
        var panel = go.AddComponent<PlayerMenuPanel>();
        panel.cam = camera.transform;
        panel.Build(camera);
        return panel;
    }

    public void ShowInFrontOf(Transform eyes, string back, bool desktop = false)
    {
        SetQuickAudio(false);
        cam = eyes;
        var camera = eyes.GetComponent<Camera>();
        canvas.worldCamera = camera;
        transform.SetParent(null, false);
        openingDepth = desktop ? DesktopDistance : SpawnDistance;
        openingPosition = eyes.position + eyes.forward * openingDepth;
        Vector3 up = Vector3.ProjectOnPlane(Vector3.up, eyes.forward);
        if (up.sqrMagnitude < .001f) up = Vector3.ProjectOnPlane(eyes.up, eyes.forward);
        openingRotation = Quaternion.LookRotation(eyes.forward, up.normalized);
        DragOffset = Vector2.zero;
        transform.SetPositionAndRotation(openingPosition, openingRotation);
        transform.localScale = Vector3.one;
        backScene = back;
        navigation[PlayerMenuPage.Gallery].interactable = isGallery || GalleryAvailable;
        moveHint.text = desktop ? "M to close" : ControlsCatalog.MoveMenu;
        credit.text = InnerFrame.Entrance.EntranceAudioDirector.MusicCredit(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name) ?? "";
        gameObject.SetActive(true);
        SelectPage(PlayerMenuPage.Audio);
        RefreshPreferences();
    }

    /// <summary>The Audio shortcut opens only its compact controls; the Menu's Audio category stays in two columns.</summary>
    public void ShowAudioQuick(Transform eyes, string back, bool desktop = false)
    {
        ShowInFrontOf(eyes, back, desktop);
        SetQuickAudio(true);
        SelectPage(PlayerMenuPage.Audio);
        Place(Vector2.zero);
    }

    public bool TryDragPoint(Ray ray, out Vector2 point, out float distance)
    {
        point = default;
        if (!new Plane(openingRotation * Vector3.forward, openingPosition).Raycast(ray, out distance)) return false;
        point = Quaternion.Inverse(openingRotation) * (ray.GetPoint(distance) - openingPosition);
        return true;
    }

    public void Place(Vector2 offset)
    {
        var camera = canvas.worldCamera;
        if (camera == null || openingDepth <= 0f) return;
        float halfHeight = VG_CompositorCanvas.UsesViewPlane(camera) ? .62f : Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f);
        float halfWidth = VG_CompositorCanvas.UsesViewPlane(camera) ? .80f : halfHeight * camera.aspect;
        var halfSize = Vector2.Scale(canvasRect.rect.size * .5f + new Vector2(4f, 30f), canvasRect.localScale);
        Vector2 room = Vector2.Max(Vector2.zero, new Vector2(halfWidth, halfHeight) * openingDepth - halfSize);
        DragOffset = new Vector2(Mathf.Clamp(offset.x, -room.x, room.x), Mathf.Clamp(offset.y, -room.y, room.y));
        transform.SetPositionAndRotation(openingPosition + openingRotation * (Vector3)DragOffset, openingRotation);
    }

    void SetQuickAudio(bool compact)
    {
        if (!built) return;
        IsQuickAudio = compact;
        if (modePicker != null) modePicker.gameObject.SetActive(false);
        canvasRect.Find("Close").gameObject.SetActive(true);
        ((RectTransform)canvasRect.Find("Corner Star")).anchoredPosition = new Vector2(375, -194);
        canvasRect.sizeDelta = compact ? new Vector2(350, 220) : new Vector2(W, H);
        ((RectTransform)canvasRect.Find("Gallery Frame")).sizeDelta = canvasRect.sizeDelta;
        var title = (RectTransform)canvasRect.Find("Title Bar (grab to move)");
        title.anchoredPosition = compact ? new Vector2(-68, 110) : new Vector2(-284, H / 2);
        title.Find("Text Menu").GetComponent<Text>().text = compact ? "Audio" : "Menu";
        ((RectTransform)canvasRect.Find("Close")).anchoredPosition = compact ? new Vector2(145, 82) : new Vector2(375, 190);
        canvasRect.Find("Column Divider").gameObject.SetActive(!compact);
        canvasRect.Find("Corner Star").gameObject.SetActive(!compact);
        moveHint.gameObject.SetActive(!compact); credit.gameObject.SetActive(!compact);
        foreach (var button in navigation.Values) button.gameObject.SetActive(!compact);
        var page = pages[PlayerMenuPage.Audio];
        page.anchoredPosition = compact ? new Vector2(0, -4) : new Vector2(143, -4);
        page.localScale = compact ? Vector3.one * .7f : Vector3.one;
        page.Find("Text Audio").gameObject.SetActive(!compact);
        page.Find("Audio Settings").gameObject.SetActive(!compact);
        ((RectTransform)page.Find("Mute")).anchoredPosition = compact ? new Vector2(0, -74) : new Vector2(-118, -74);
    }

    public void SelectPage(PlayerMenuPage page)
    {
        if (!built || (page == PlayerMenuPage.Gallery && !isGallery && !GalleryAvailable)) return;
        if (IsGalleryModePicker) SetQuickAudio(false);
        if (!IsConfirmationPage) cancelPage = CurrentPage;
        CurrentPage = page;
        if (isGallery && page == PlayerMenuPage.Gallery) RefreshVisit();
        foreach (var pair in pages) pair.Value.gameObject.SetActive(pair.Key == page);
        foreach (var pair in navigation)
        {
            var label = pair.Value.GetComponentInChildren<Text>(true);
            label.color = pair.Key == page ? MenuLook.Star : pair.Value.interactable ? MenuLook.Text : MenuLook.Muted;
            pair.Value.transform.Find("Selected").gameObject.SetActive(pair.Key == page && (isGallery || pair.Key != PlayerMenuPage.Gallery));
            var icon = pair.Value.GetComponentInChildren<PlayerMenuShortcutIcon>(true);
            if (icon != null) icon.color = label.color;
        }
        RefreshPreferences();
    }

    public void Hide() { PlayerMenuPreferences.Save(); gameObject.SetActive(false); Closed?.Invoke(); }
    void OnEnable() { PlayerMenuPreferences.Changed += RefreshPreferences; if (built) RefreshPreferences(); }
    void OnDisable() { PlayerMenuPreferences.Changed -= RefreshPreferences; }
    void OnDestroy()
    {
        PlayerMenuPreferences.Changed -= RefreshPreferences;
        if (overlayMaterial != null)
        {
            if (Application.isPlaying) Destroy(overlayMaterial); else DestroyImmediate(overlayMaterial);
        }
    }

    void LateUpdate()
    {
        if (isGallery && !IsGalleryModePicker && CurrentPage == PlayerMenuPage.Gallery && !souvenir.enabled && almond != null)
            TryShowSouvenir();
        foreach (var button in confirmations) button.interactable = !SceneFader.IsFading;
        if (recallDialogue != null) recallDialogue.interactable = !SceneFader.IsFading && VG_DialogueUI.CanRecallCurrentScene;
        if (centerArtwork != null) centerArtwork.interactable = !SceneFader.IsFading && GalleryDetailPlacement.CanRecall;
    }

    void RefreshPreferences()
    {
        if (!built) return;
        canvasRect.localScale = Vector3.one * MetresPerPixel * PlayerMenuPreferences.MenuScale;
        // Preference changes resize content in place; only reopening the menu resets its world anchor.
        volume.SetValueWithoutNotify(PlayerMenuPreferences.MasterVolume);
        volumeLabel.text = Mathf.RoundToInt(PlayerMenuPreferences.MasterVolume * 100) + "%";
        muteLabel.text = PlayerMenuPreferences.Muted ? "Unmute" : "Mute";
        subtitleLabel.text = PlayerMenuPreferences.Subtitles ? "On" : "Off";
        scaleLabel.text = Mathf.RoundToInt(PlayerMenuPreferences.MenuScale * 100) + "%";
        smaller.interactable = PlayerMenuPreferences.MenuScale > .851f;
        larger.interactable = PlayerMenuPreferences.MenuScale < 1.149f;
        recallDialogue.interactable = !SceneFader.IsFading && VG_DialogueUI.CanRecallCurrentScene;
        if (centerArtwork != null) centerArtwork.interactable = !SceneFader.IsFading && GalleryDetailPlacement.CanRecall;
    }

    void Build(Camera camera)
    {
        PlayerMenuPreferences.Initialize();
        isGallery = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == PaintingNames.Gallery;
        canvasRect = Rect(transform, "Canvas", Vector2.zero, new Vector2(W, H));
        canvas = canvasRect.gameObject.AddComponent<Canvas>();
        canvas.sortingOrder = 205;
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = camera;
        canvasRect.localScale = Vector3.one * MetresPerPixel;
        var raycaster = canvasRect.gameObject.AddComponent<PlayerMenuRaycaster>();
        raycaster.checkFor2DOcclusion = raycaster.checkFor3DOcclusion = false;
        Picture(canvasRect, "Gallery Frame", MenuLook.BoxSprite, Vector2.zero, new Vector2(W, H));
        var title = Picture(canvasRect, "Title Bar (grab to move)", MenuLook.NameTabSprite, new Vector2(-284, H / 2), new Vector2(190, 44));
        Picture(title, "Title Star Ring", MenuLook.StarRingSprite, new Vector2(-67, 0), new Vector2(34, 34));
        Label(title, "Menu", new Vector2(12, 0), new Vector2(125, 36), 24, TextAnchor.MiddleCenter);
        title.GetComponent<Image>().raycastTarget = true;
        VG_PanelInteraction.Attach(title, transform, canvas);
        VG_PanelSurface.Attach((RectTransform)canvasRect.Find("Gallery Frame"), canvas);
        var close = ButtonAt(canvasRect, "Close", "×", new Vector2(375, 190), new Vector2(36, 36), Hide);
        close.image.sprite = MenuLook.FocusRing;
        close.image.type = Image.Type.Simple;
        close.image.color = MenuLook.Star;
        var divider = Rect(canvasRect, "Column Divider", new Vector2(-116, -3), new Vector2(1, 320));
        var dividerImage = divider.gameObject.AddComponent<Image>(); dividerImage.color = new Color(1, .83f, .35f, .35f); dividerImage.raycastTarget = false;

        for (int i = 0; i < Labels.Length; i++)
        {
            var page = (PlayerMenuPage)i;
            bool visit = isGallery && page == PlayerMenuPage.Gallery;
            string labelText = visit ? "My Visit" : Labels[i];
            var button = ButtonAt(canvasRect, visit ? "My Visit" : "Nav " + page, labelText, new Vector2(-264, 137 - i * 52), new Vector2(235, 44), () => SelectPage(page));
            navigation.Add(page, button);
            if (!visit && page == PlayerMenuPage.Gallery)
            {
                var icon = Rect(button.transform, "Original Gallery Icon", new Vector2(-99, 0), new Vector2(22, 22))
                    .gameObject.AddComponent<PlayerMenuShortcutIcon>();
                icon.Kind = PlayerMenuShortcutIcon.Symbol.Gallery;
                var label = button.GetComponentInChildren<Text>();
                label.rectTransform.anchoredPosition = new Vector2(12, 0);
                label.rectTransform.sizeDelta = new Vector2(190, 40);
            }
            var selected = Picture(button.transform, "Selected", MenuLook.StarSprite, new Vector2(-100, 0), new Vector2(14, 14));
            selected.gameObject.SetActive(false);
            var root = Rect(canvasRect, "Page " + page, new Vector2(143, -4), new Vector2(450, 332));
            pages.Add(page, root);
            Label(root, labelText, new Vector2(0, 145), new Vector2(450, 42), 27, TextAnchor.MiddleLeft);
        }

        BuildControls(pages[PlayerMenuPage.Controls]);
        BuildAudio(pages[PlayerMenuPage.Audio]);
        BuildSettings(pages[PlayerMenuPage.Settings]);
        if (isGallery)
        {
            BuildGalleryModes();
            BuildVisit(pages[PlayerMenuPage.Gallery]);
        }
        else BuildConfirmation(PlayerMenuPage.Gallery, "Return to the Gallery?", "Leave this painting and return to the Gallery.", "Return");
        BuildConfirmation(PlayerMenuPage.Restart, "Restart this scene?", "Start the current scene again.", "Restart");
        BuildConfirmation(PlayerMenuPage.Leave, "Leave the experience?", "Choose Leave to exit this experience.", "Leave");
        moveHint = Label(canvasRect, "", new Vector2(-40, -190), new Vector2(680, 26), 14, TextAnchor.MiddleCenter);
        moveHint.color = MenuLook.Muted;
        credit = Label(canvasRect, "", new Vector2(-20, -213), new Vector2(730, 24), 10, TextAnchor.MiddleCenter);
        credit.color = MenuLook.Muted;
        Picture(canvasRect, "Corner Star", MenuLook.StarSprite, new Vector2(375, -194), new Vector2(24, 24));
        overlayMaterial = VG_UI.NewOverlayMaterial("Player menu overlay");
        foreach (var graphic in canvasRect.GetComponentsInChildren<Graphic>(true)) graphic.material = overlayMaterial;
        built = true;
        SelectPage(PlayerMenuPage.Controls);
    }

    // The arrival picker uses the existing world canvas, grip tab, overlay, XR raycaster,
    // menu scale and close-frame input guard. No duplicate event system or scene canvas.
    public void ShowGalleryModes()
    {
        if (!isGallery || modePicker == null || SceneFader.IsFading) return;
        SetQuickAudio(false);
        foreach (var pair in pages) pair.Value.gameObject.SetActive(false);
        foreach (var button in navigation.Values) button.gameObject.SetActive(false);
        canvasRect.Find("Column Divider").gameObject.SetActive(false);
        canvasRect.Find("Close").gameObject.SetActive(GalleryExperience.HasChosen);
        moveHint.gameObject.SetActive(false);
        credit.gameObject.SetActive(false);
        canvasRect.sizeDelta = new Vector2(W, 380);
        ((RectTransform)canvasRect.Find("Gallery Frame")).sizeDelta = canvasRect.sizeDelta;
        var title = (RectTransform)canvasRect.Find("Title Bar (grab to move)");
        title.anchoredPosition = new Vector2(-284, 190);
        title.Find("Text Menu").GetComponent<Text>().text = "Gallery";
        ((RectTransform)canvasRect.Find("Close")).anchoredPosition = new Vector2(375, 155);
        ((RectTransform)canvasRect.Find("Corner Star")).anchoredPosition = new Vector2(375, -159);
        modePicker.gameObject.SetActive(true);
        HighlightMode(GalleryExperience.HasChosen ? GalleryExperience.Selected : GalleryExperience.Mode.Guided);
    }

    void BuildGalleryModes()
    {
        modePicker = Rect(canvasRect, "Gallery mode picker", Vector2.zero, new Vector2(W, 380));
        Label(modePicker, "Choose Your Experience", new Vector2(0, 116), new Vector2(710, 58), 34, TextAnchor.MiddleCenter);
        AddModeChoice(GalleryExperience.Mode.Guided, "Follow Vincent", "Follow the golden trail through Vincent’s story.", 33);
        AddModeChoice(GalleryExperience.Mode.Free, "Explore Freely", "Explore the paintings at your own pace.", -56);
        var footer = Label(modePicker, "You can change modes in the Menu at any time.",
            new Vector2(0, -140), new Vector2(700, 36), 17, TextAnchor.MiddleCenter);
        footer.color = MenuLook.Muted;
        modePicker.gameObject.SetActive(false);
    }

    void AddModeChoice(GalleryExperience.Mode mode, string label, string description, float y)
    {
        var button = ButtonAt(modePicker, label, label, new Vector2(-198, y), new Vector2(344, 60), () =>
        {
            if (!IsGalleryModePicker || SceneFader.IsFading) return;
            VG_PanelInteraction.Consume();
            GalleryExperience.Select(mode);
            Hide();
        });
        modeButtons.Add(mode, button);
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        var words = button.GetComponentInChildren<Text>();
        words.fontSize = 25;
        words.rectTransform.anchoredPosition = new Vector2(8, 0);
        Picture(button.transform, "Focus star", MenuLook.StarSprite, new Vector2(-126, 0), new Vector2(25, 25));
        var trigger = button.gameObject.AddComponent<EventTrigger>();
        var hover = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
        hover.callback.AddListener(_ => HighlightMode(mode));
        trigger.triggers.Add(hover);
        var divider = Rect(modePicker, "Mode divider", new Vector2(8, y), new Vector2(1, 60)).gameObject.AddComponent<Image>();
        divider.color = new Color(1, .83f, .35f, .65f);
        divider.raycastTarget = false;
        var details = Label(modePicker, description, new Vector2(206, y), new Vector2(342, 78), 20, TextAnchor.MiddleLeft);
        details.horizontalOverflow = HorizontalWrapMode.Wrap;
    }

    void HighlightMode(GalleryExperience.Mode focus)
    {
        foreach (var pair in modeButtons)
        {
            bool active = pair.Key == focus;
            pair.Value.GetComponentInChildren<Text>().color = active ? MenuLook.Star : MenuLook.Text;
            pair.Value.transform.Find("Focus star").gameObject.SetActive(active);
        }
    }

    void BuildVisit(RectTransform page)
    {
        visitStatus = Label(page, "", new Vector2(0, 102), new Vector2(450, 32), 18, TextAnchor.MiddleLeft);
        visitStatus.color = MenuLook.Star;
        visitList = Label(page, "", new Vector2(0, 11), new Vector2(450, 138), 17, TextAnchor.MiddleLeft);
        visitList.lineSpacing = 1.25f;
        visitNote = Label(page, "", new Vector2(0, -87), new Vector2(450, 58), 15, TextAnchor.MiddleLeft);
        visitNote.horizontalOverflow = HorizontalWrapMode.Wrap;
        souvenir = Rect(page, "Almond Blossom souvenir", new Vector2(146, 11), new Vector2(155, 122))
            .gameObject.AddComponent<RawImage>();
        souvenir.raycastTarget = false;
        souvenir.enabled = false;
        souvenirHint = Label(page, "See the last frame\nin the Gallery to\nreveal your painting.",
            new Vector2(146, 11), new Vector2(171, 122), 15, TextAnchor.MiddleCenter);
        souvenirHint.color = MenuLook.Muted;
        changeMode = ButtonAt(page, "Change mode", "Change mode", new Vector2(-118, -145), new Vector2(212, 43),
            () => { VG_PanelInteraction.Consume(); ShowGalleryModes(); });
        enterNow = ButtonAt(page, "Enter now", "Enter now", new Vector2(118, -145), new Vector2(212, 43), () =>
        {
            string scene = GalleryExperience.NextStop;
            if (GalleryExperience.Selected != GalleryExperience.Mode.Guided || string.IsNullOrEmpty(scene)
                || SceneFader.IsFading || !Application.CanStreamedLevelBeLoaded(scene)) return;
            VG_PanelInteraction.Consume();
            SceneFader.Instance.FadeToScene(scene);
            if (SceneFader.IsFading) Hide();
        });
    }

    void RefreshVisit()
    {
        bool complete = GalleryExperience.AllComplete;
        bool guided = GalleryExperience.Selected == GalleryExperience.Mode.Guided;
        string next = GalleryExperience.NextStop;
        string count = GalleryExperience.CompletedCount + " / " + GalleryExperience.StopCount;
        visitStatus.text = (complete ? "Souvenir" : guided ? "Follow Vincent" : "Explore Freely") + "    ·    " + count;
        var lines = new List<string>();
        if (complete)
        {
            foreach (var scene in GalleryExperience.CompletionOrder)
                lines.Add((lines.Count + 1).ToString("00") + "   " + PaintingNames.Title(scene));
        }
        else
        {
            var order = VG_StoryOrder.Load();
            if (order != null)
                foreach (var stop in order.stops)
                {
                    if (!stop.ready) continue;
                    bool done = GalleryExperience.IsComplete(stop.scene);
                    string name = stop.scene == PaintingNames.AlmondStudio && !done ? "Window in the Studio" : PaintingNames.Title(stop.scene);
                    string status = done ? "Complete" : guided && next == stop.scene ? "Next stop" : "To explore";
                    lines.Add(name + "   ·   " + status);
                }
        }
        visitList.text = string.Join("\n", lines);
        int n = GalleryExperience.PaintedBlossoms;
        visitNote.text = complete ? (n > 0 ? $"Your brush opened {n} " + (n == 1 ? "blossom." : "blossoms.") :
            "Thank you for painting with Vincent.") :
            guided && next == "PaintedBedroom" && !GalleryExperience.PortraitSeen && FindAnyObjectByType<GalleryVisitGuide>() is GalleryVisitGuide guide && guide.GuidingToPortrait ?
                "Look at Vincent’s self-portrait, then follow the gold to The Bedroom. Enter now skips the portrait." :
            guided ? "Follow the golden trail to your next painting." :
            "Finish each activity to collect your souvenir.";
        bool shortcut = !complete && guided && !string.IsNullOrEmpty(next);
        enterNow.gameObject.SetActive(shortcut);
        changeMode.GetComponent<RectTransform>().anchoredPosition = new Vector2(shortcut ? -118 : 0, -145);
        souvenir.enabled = false;
        souvenirHint.gameObject.SetActive(complete);
        almond = null;
        if (!complete) return;
        foreach (var art in FindObjectsByType<GalleryPainting>(FindObjectsSortMode.None))
            if (art.blankUntilPainted && art.gameObject.scene == gameObject.scene) { almond = art; break; }
        TryShowSouvenir();
    }

    void TryShowSouvenir()
    {
        // The blank frame's reveal must finish before the souvenir can display its texture.
        if (almond == null || almond.Blank || almond.canvas == null ||
            PlayerPrefs.GetInt(PaintingNames.AlmondRevealedPref, 0) != 1) return;
        var material = almond.canvas.sharedMaterial;
        if (material == null) return;
        var art = material.HasProperty("_BaseMap") ? material.GetTexture("_BaseMap") : material.mainTexture;
        if (art == null || art == Texture2D.whiteTexture) return;
        souvenir.texture = art;
        float aspect = art.width / (float)art.height;
        souvenir.rectTransform.sizeDelta = new Vector2(Mathf.Min(155, 122 * aspect), Mathf.Min(122, 155 / aspect));
        souvenirHint.gameObject.SetActive(false);
        souvenir.enabled = true;
    }

    void BuildControls(RectTransform page)
    {
        string[] names = { "Move", "Smooth Turn", "Teleport", "Interact" };
        string[] bindings = { "Left stick", "Right stick left / right", "Right stick forward", "pull the trigger" };
        for (int i = 0; i < names.Length; i++)
        {
            Label(page, names[i], new Vector2(-149, 83 - i * 34), new Vector2(150, 28), 18, TextAnchor.MiddleLeft);
            Label(page, bindings[i], new Vector2(70, 83 - i * 34), new Vector2(300, 28), 17, TextAnchor.MiddleRight);
        }
        ButtonAt(page, "Open controller guide", "Open controller guide", new Vector2(0, -65), new Vector2(450, 42), () => ControlsRequested?.Invoke());
        recallDialogue = ButtonAt(page, "Show last dialogue", "Show last dialogue", new Vector2(0, -112), new Vector2(450, 38),
            () => DialogueRecallRequested?.Invoke());
        // The same Controls page opens from the left Menu button or desktop M.
        // Split only the Gallery's bottom row, keeping caption recall independent.
        bool gallery = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == PaintingNames.Gallery;
        ButtonAt(page, "Show hidden panels", "Show hidden panels", new Vector2(gallery ? -116 : 0, -157),
            new Vector2(gallery ? 218 : 450, 34), () => { Hide(); VG_PanelInteraction.RestoreDismissed(); });
        if (gallery)
            centerArtwork = ButtonAt(page, "Center artwork", "Center artwork", new Vector2(116, -157),
                new Vector2(218, 34), () =>
                {
                    if (GalleryDetailPlacement.RecallOpen(canvas.worldCamera)) Hide();
                });
    }

    void BuildAudio(RectTransform page)
    {
        Label(page, "Master volume", new Vector2(-90, 74), new Vector2(270, 40), 22, TextAnchor.MiddleLeft);
        volumeLabel = Label(page, "", new Vector2(173, 74), new Vector2(104, 40), 22, TextAnchor.MiddleRight);
        var sliderRoot = Rect(page, "Master Volume", new Vector2(0, 13), new Vector2(450, 48));
        // The hit surface covers the complete track and handle for mouse and tracked controller rays.
        var hit = sliderRoot.gameObject.AddComponent<Image>(); hit.color = Color.clear;
        volume = sliderRoot.gameObject.AddComponent<Slider>(); volume.minValue = 0; volume.maxValue = 1;
        var track = Rect(sliderRoot, "Track", Vector2.zero, new Vector2(426, 8));
        var trackImage = track.gameObject.AddComponent<Image>(); trackImage.color = MenuLook.Line; trackImage.raycastTarget = false;
        var fillArea = Rect(sliderRoot, "Fill Area", Vector2.zero, new Vector2(426, 8));
        var fill = Rect(fillArea, "Fill", Vector2.zero, Vector2.zero);
        var fillImage = fill.gameObject.AddComponent<Image>(); fillImage.color = MenuLook.Star; fillImage.raycastTarget = false;
        fill.anchorMin = Vector2.zero; fill.anchorMax = Vector2.one; fill.offsetMin = fill.offsetMax = Vector2.zero;
        var handleArea = Rect(sliderRoot, "Handle Area", Vector2.zero, new Vector2(426, 32));
        // Slider stretches the handle vertically across its parent; zero delta preserves a round 32 px knob.
        var knob = Picture(handleArea, "Handle", MenuLook.KeySprite, Vector2.zero, new Vector2(32, 0));
        volume.fillRect = fill; volume.handleRect = knob; volume.targetGraphic = knob.GetComponent<Image>();
        volume.onValueChanged.AddListener(v => PlayerMenuPreferences.MasterVolume = v);
        var mute = ButtonAt(page, "Mute", "Mute", new Vector2(-118, -74), new Vector2(212, 46), PlayerMenuPreferences.ToggleMute);
        muteLabel = mute.GetComponentInChildren<Text>();
        ButtonAt(page, "Audio Settings", "More settings", new Vector2(118, -74), new Vector2(212, 46), () => SelectPage(PlayerMenuPage.Settings));
    }

    void BuildSettings(RectTransform page)
    {
        Label(page, "Vincent subtitles", new Vector2(-100, 74), new Vector2(250, 40), 19, TextAnchor.MiddleLeft);
        var subtitles = ButtonAt(page, "Subtitles", "On", new Vector2(142, 74), new Vector2(166, 43), () => PlayerMenuPreferences.Subtitles = !PlayerMenuPreferences.Subtitles);
        subtitleLabel = subtitles.GetComponentInChildren<Text>();
        Label(page, "Off: voice only. Instructions stay visible.", new Vector2(0, -115), new Vector2(450, 34), 15, TextAnchor.MiddleLeft);
        Label(page, "Menu size", new Vector2(-133, 9), new Vector2(184, 40), 19, TextAnchor.MiddleLeft);
        smaller = ButtonAt(page, "Smaller menu", "−", new Vector2(37, 9), new Vector2(42, 42), () => PlayerMenuPreferences.MenuScale -= .05f);
        scaleLabel = Label(page, "100%", new Vector2(121, 9), new Vector2(112, 40), 19, TextAnchor.MiddleCenter);
        larger = ButtonAt(page, "Larger menu", "+", new Vector2(204, 9), new Vector2(42, 42), () => PlayerMenuPreferences.MenuScale += .05f);
        Label(page, "Language", new Vector2(-133, -56), new Vector2(184, 40), 19, TextAnchor.MiddleLeft);
        Label(page, "English", new Vector2(130, -56), new Vector2(190, 40), 19, TextAnchor.MiddleRight);
        ButtonAt(page, "Back to volume", "Back to volume", new Vector2(0, -160), new Vector2(450, 38),
            () => SelectPage(PlayerMenuPage.Audio));
    }

    void BuildConfirmation(PlayerMenuPage kind, string question, string explanation, string action)
    {
        var page = pages[kind];
        Label(page, question, new Vector2(0, 61), new Vector2(450, 52), 24, TextAnchor.MiddleLeft);
        var body = Label(page, explanation, new Vector2(0, -4), new Vector2(450, 84), 19, TextAnchor.UpperLeft);
        body.horizontalOverflow = HorizontalWrapMode.Wrap;
        ButtonAt(page, "Cancel " + kind, "Cancel", new Vector2(-118, -118), new Vector2(212, 46), () => SelectPage(cancelPage));
        confirmations.Add(ButtonAt(page, "Confirm " + kind, action, new Vector2(118, -118), new Vector2(212, 46), () =>
        {
            if (!SceneFader.IsFading && (kind != PlayerMenuPage.Gallery || GalleryAvailable)) ConfirmRequested?.Invoke(kind);
        }));
    }

    static RectTransform Rect(Transform parent, string name, Vector2 at, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform)); go.transform.SetParent(parent, false);
        var rect = (RectTransform)go.transform; rect.anchoredPosition = at; rect.sizeDelta = size; return rect;
    }
    static RectTransform Picture(Transform parent, string name, Sprite sprite, Vector2 at, Vector2 size)
    {
        var rect = Rect(parent, name, at, size); var image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite; image.type = Image.Type.Sliced; image.raycastTarget = false;
        if (sprite != null && sprite.border.x > 0)
        {
            float slice = sprite == MenuLook.BoxSprite ? 16f : Mathf.Min(size.x, size.y) * .5f;
            var canvas = parent.GetComponentInParent<Canvas>();
            image.pixelsPerUnitMultiplier = sprite.border.x * (canvas != null ? canvas.referencePixelsPerUnit : 100f)
                / (sprite.pixelsPerUnit * Mathf.Max(1f, slice));
        }
        image.color = sprite != null ? Color.white : new Color32(17, 29, 64, 255); return rect;
    }
    static Text Label(Transform parent, string text, Vector2 at, Vector2 size, int fontSize, TextAnchor align)
    {
        var rect = Rect(parent, "Text " + text, at, size); var label = rect.gameObject.AddComponent<Text>();
        label.font = MenuLook.Font; label.fontSize = fontSize; label.color = MenuLook.Text; label.alignment = align;
        label.text = text; label.raycastTarget = false; label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.verticalOverflow = VerticalWrapMode.Truncate; return label;
    }
    static Button ButtonAt(Transform parent, string name, string text, Vector2 at, Vector2 size, UnityEngine.Events.UnityAction clicked)
    {
        var rect = Picture(parent, name, MenuLook.NameTabSprite, at, size);
        var image = rect.GetComponent<Image>(); image.raycastTarget = true;
        var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = image;
        var colors = button.colors; colors.highlightedColor = new Color(1, .91f, .62f); colors.pressedColor = new Color(.85f, .72f, .4f); colors.disabledColor = new Color(.6f, .6f, .6f, .5f); button.colors = colors;
        Label(rect, text, Vector2.zero, size - new Vector2(size.x < 60 ? 6 : 28, 4), 19, TextAnchor.MiddleCenter);
        button.onClick.AddListener(clicked); InnerFrame.Entrance.EntranceButtonSound.Bind(button);
        return button;
    }
}

/// <summary>Uses the same world-plane hit test for controller and desktop pointers.</summary>
public sealed class PlayerMenuRaycaster : TrackedDeviceGraphicRaycaster
{
    TrackedDeviceEventData mouseRay;
    readonly List<Vector3> mousePoints = new List<Vector3>(2) { Vector3.zero, Vector3.zero };

    public override void Raycast(PointerEventData data, List<RaycastResult> results)
    {
        if (data is TrackedDeviceEventData) { base.Raycast(data, results); return; }
        var camera = eventCamera;
        if (camera == null || data.displayIndex != camera.targetDisplay) return;
        var view = camera.ScreenToViewportPoint(data.position);
        if (view.x < 0 || view.x > 1 || view.y < 0 || view.y > 1) return;
        // Unity's screen-rectangle test can reject the small close button after a
        // camera rotation even at its projected centre. XRI tests the actual plane.
        var ray = camera.ScreenPointToRay(data.position);
        mousePoints[0] = ray.origin;
        mousePoints[1] = ray.GetPoint(camera.farClipPlane);
        if (mouseRay == null)
        {
            var system = EventSystem.current != null ? EventSystem.current : FindAnyObjectByType<EventSystem>();
            if (system == null) return;
            mouseRay = new TrackedDeviceEventData(system);
        }
        mouseRay.rayPoints = mousePoints;
        mouseRay.layerMask = camera.cullingMask;
        base.Raycast(mouseRay, results);
    }
}
