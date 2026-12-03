using System;
using System.Collections;
using InnerFrame.Tutorial;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace InnerFrame.Gallery
{
    /// <summary>A physical, local welcome lectern. Its pose is chosen from Spawn_Point once;
    /// no player transform drives its position, rotation or scale afterwards.</summary>
    public sealed class GalleryWelcomeSign : MonoBehaviour
    {
        public enum Page { Home, Mode, Guided, Visit }
        public Texture2D paintedIcons;
        public Font paintedFont;
        public Sprite woodButton;
        public Canvas DisplayCanvas { get; private set; }
        public Page CurrentPage { get; private set; }
        public static GalleryWelcomeSign Current { get; private set; }
        public Button ControlsButton { get; private set; }
        public Button ModeButton { get; private set; }
        public RectTransform Content { get; private set; }
        public const float FaceHeight = 1.20f;
        public const float ModelScale = .71f; // Original 1.20 m board becomes 0.85 m wide.
        // The original inset is slightly tilted: its front is z=-.0208 at y=1.20.
        // Keep the painted controls less than 1 mm above that surface, inside the frame.
        public const float FaceDepth = -.0216f;
        public const float FaceTilt = .21f;
        public static readonly Color Ink = new Color32(73, 35, 15, 255);
        RectTransform home, modes, guided;
        Text status, next;
        Button begin, trail;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Current = null;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            SceneManager.sceneLoaded -= Loaded;
            SceneManager.sceneLoaded += Loaded;
            Loaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }
        static void Loaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single || scene.name != PaintingNames.Gallery || Current != null) return;
            var prefab = Resources.Load<GalleryWelcomeSign>("GalleryWelcomeSign");
            if (prefab == null) { Debug.LogError("[Gallery Welcome] Missing sign prefab."); return; }
            var sign = Instantiate(prefab);
            SceneManager.MoveGameObjectToScene(sign.gameObject, scene);
            var spawn = GameObject.Find("Spawn_Point");
            sign.PlaceAtEntrance(spawn != null ? spawn.transform : null);
        }
        public void PlaceAtEntrance(Transform spawn)
        {
            // On the left of the inward route, clear of the arch and central walking lane.
            var forward = spawn != null ? Vector3.ProjectOnPlane(spawn.forward, Vector3.up).normalized : Vector3.back;
            var right = Vector3.Cross(Vector3.up, forward);
            var at = spawn != null ? spawn.position : new Vector3(0, 0, 4.8f);
            // Both buttons must be within the Gallery's existing 2 m controller ray
            // from the arrival position. Keep the smaller stand out of the walking lane.
            var position = at + forward * 1.45f - right * .85f;
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(position - at, Vector3.up));
        }
        void Awake()
        {
            Current = this;
            transform.localScale = Vector3.one * ModelScale;
            Build();
            GalleryExperience.Changed += Refresh;
            Show(Page.Home);
        }
        IEnumerator Start()
        {
            while (Camera.main == null || PlayerMenu.Instance == null) yield return null;
            DisplayCanvas.worldCamera = Camera.main;
            VG_PanelInteraction.EnsureCanvas(DisplayCanvas);
        }
        void OnDestroy()
        {
            GalleryExperience.Changed -= Refresh;
            if (Current == this) Current = null;
        }
        public void Build()
        {
            if (DisplayCanvas != null) return;
            Content = Rect(transform, "Fixed sign face", Vector2.zero, new Vector2(1000, 600));
            Content.localPosition = new Vector3(0, FaceHeight, FaceDepth);
            Content.localRotation = Quaternion.Euler(FaceTilt, 0, 0);
            Content.localScale = Vector3.one * .001f;
            DisplayCanvas = Content.gameObject.AddComponent<Canvas>();
            DisplayCanvas.renderMode = RenderMode.WorldSpace;
            DisplayCanvas.worldCamera = Camera.main;
            DisplayCanvas.sortingOrder = 5;
            var background = Content.gameObject.AddComponent<Image>();
            background.color = Color.clear;
            VG_PanelInteraction.Attach(Content, null, DisplayCanvas);
            home = PageRoot("Home"); modes = PageRoot("Experience Mode");
            guided = PageRoot("Guided start");
            Label(home, "Welcome to InnerFrame", new Vector2(-177, 218), new Vector2(592, 105), 47);
            ControlsButton = PaintedChoice("Controls", new Vector2(-247, -25), 0, OpenControls);
            ModeButton = PaintedChoice("Experience Mode", new Vector2(247, -25), 1, () => Show(Page.Mode));
            status = Label(home, "", new Vector2(0, -246), new Vector2(930, 78), 30);

            Label(modes, "How would you like to explore?", new Vector2(0, 220), new Vector2(950, 65), 37);
            Choice(modes, "Explore Freely", "Choose any painting.\nGo at your own pace.", new Vector2(-247, -25),
                () => { GalleryExperience.Select(GalleryExperience.Mode.Free); Show(Page.Home); });
            Choice(modes, "Follow Vincent", "Follow his story\nfrom the next stop.", new Vector2(247, -25),
                () => { GalleryExperience.Select(GalleryExperience.Mode.Guided); Show(Page.Guided); });
            SmallButton(modes, "Back", new Vector2(0, -235), () => Show(Page.Home));

            Label(guided, "Follow Vincent", new Vector2(0, 220), new Vector2(950, 65), 43);
            next = Label(guided, "", new Vector2(0, 88), new Vector2(920, 100), 33);
            Label(guided, "Look down and follow the gold trail to the painting.", new Vector2(0, -10), new Vector2(940, 70), 33);
            trail = SmallButton(guided, "Follow trail", new Vector2(-165, -120), () => Show(Page.Home));
            begin = SmallButton(guided, "Enter now", new Vector2(165, -120), StartGuided);
            begin.name = "Begin"; // Preserve the original shortcut identifier for existing input bindings.
            SmallButton(guided, "Back", new Vector2(0, -235), () => Show(Page.Home));
            BuildVisit();
            Refresh();
        }
        // A third destination on the fixed sign, separate from the two large home controls.
        // The visitor opens it on demand, so the Gallery's blank-frame reveal is never covered.
        public Button VisitButton { get; private set; }
        public Button VisitBackButton { get; private set; }
        public Text VisitCountLabel { get; private set; }
        public RawImage VisitPreview { get; private set; }
        RectTransform visit, frame;
        Text visitTitle, visitSummary, caption, artworkNote;
        Text[] numbers, stops, badges;
        Image[] washes;
        string[] story;
        GalleryPainting almond;

        static Image Wash(Transform parent, string name, Vector2 at, Vector2 size, Color color)
        {
            var image = Rect(parent, name, at, size).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        void BuildVisit()
        {
            visit = PageRoot("My visit");
            VisitButton = Button(home, "My visit", new Vector2(307, 218), new Vector2(333, 102), () => Show(Page.Visit));
            VisitCountLabel = Label(VisitButton.transform, "", Vector2.zero, new Vector2(307, 74), 37);
            visitTitle = Label(visit, "", new Vector2(0, 231), new Vector2(948, 74), 49);
            visitSummary = Label(visit, "", new Vector2(0, 167), new Vector2(948, 52), 31);
            var order = VG_StoryOrder.Load();
            story = order == null ? Array.Empty<string>() :
                Array.ConvertAll(Array.FindAll(order.stops, s => s.ready), s => s.scene);
            numbers = new Text[story.Length];
            stops = new Text[story.Length];
            badges = new Text[story.Length];
            washes = new Image[story.Length];
            for (int i = 0; i < story.Length; i++)
            {
                float stride = 304f / story.Length;
                var strip = Wash(visit, "Visit row " + (i + 1), new Vector2(-203, 133 - stride * (i + .5f)),
                    new Vector2(524, stride - 7), Color.clear);
                washes[i] = strip;
                numbers[i] = Label(strip.transform, "", new Vector2(-221, 0), new Vector2(65, 60), 32);
                stops[i] = Label(strip.transform, "", new Vector2(29, 0), new Vector2(423, 60), 34);
                stops[i].alignment = TextAnchor.MiddleLeft;
                badges[i] = Label(strip.transform, "", new Vector2(397, 0), new Vector2(224, 58), 29);
            }
            frame = Rect(visit, "Almond Blossom keepsake", new Vector2(274, -19), new Vector2(378, 300));
            Wash(frame, "Ink edge", Vector2.zero, frame.sizeDelta, Ink);
            Wash(frame, "Gilding", Vector2.zero, new Vector2(371, 293), new Color32(212, 159, 63, 255));
            Wash(frame, "Linen", Vector2.zero, new Vector2(359, 281), new Color32(255, 240, 199, 255));
            VisitPreview = Rect(frame, "Almond Blossom", Vector2.zero, new Vector2(343, 269)).gameObject.AddComponent<RawImage>();
            VisitPreview.raycastTarget = false;
            artworkNote = Label(frame, "See the last frame\nin the Gallery to\nreveal your painting.", Vector2.zero, new Vector2(335, 240), 33);
            VisitBackButton = SmallButton(visit, "Back", new Vector2(-330, -232), () => Show(Page.Home));
            caption = Label(visit, "", new Vector2(140, -232), new Vector2(648, 96), 31);
        }

        void RefreshVisit(string destination)
        {
            bool complete = GalleryExperience.AllComplete;
            string count = GalleryExperience.CompletedCount + " / " + story.Length;
            VisitCountLabel.text = (complete ? "Souvenir   " : "My visit   ") + count;
            visitTitle.text = complete ? "Your journey with Vincent" : "Your gallery visit";
            visitSummary.text = complete ? "Every painting complete, in the order you finished them" : count + " paintings complete";
            for (int i = 0; i < story.Length; i++)
            {
                string scene = complete ? GalleryExperience.CompletionOrder[i] : story[i];
                bool done = GalleryExperience.IsComplete(scene);
                bool nextUp = scene == destination;
                numbers[i].text = (i + 1).ToString("00");
                // The fourth doorway is Window in the Studio. Almond Blossom is the work it reveals.
                string title = scene == PaintingNames.AlmondStudio && !done ? "Window in the Studio" : PaintingNames.Title(scene);
                if (paintedFont != null && !paintedFont.HasCharacter('é')) title = title.Replace('é', 'e');
                stops[i].text = title;
                badges[i].gameObject.SetActive(!complete);
                badges[i].text = done ? "Complete" : nextUp ? "Next stop" : "To explore";
                washes[i].color = done ? new Color32(102, 156, 128, 79) : nextUp ?
                    new Color32(239, 171, 38, 140) : new Color32(255, 242, 198, 80);
            }
            frame.gameObject.SetActive(complete);
            int blooms = GalleryExperience.PaintedBlossoms;
            caption.text = complete ? (blooms > 0 ?
                $"Almond Blossom, 1890\nYour brush opened {blooms} " + (blooms == 1 ? "blossom" : "blossoms") :
                "Almond Blossom, 1890\nThank you for painting with Vincent.") :
                "Finish each activity to collect your souvenir.";
            VisitPreview.enabled = false;
            artworkNote.gameObject.SetActive(true);
            if (complete && CurrentPage == Page.Visit)
            {
                foreach (var painting in FindObjectsByType<GalleryPainting>(FindObjectsSortMode.None))
                    if (painting.blankUntilPainted && painting.gameObject.scene == gameObject.scene)
                    { almond = painting; break; }
                TryRevealSouvenir();
            }
        }

        void LateUpdate()
        {
            if (CurrentPage == Page.Visit && frame.gameObject.activeSelf && !VisitPreview.enabled)
                TryRevealSouvenir();
        }

        void TryRevealSouvenir()
        {
            // Use the same texture as the player's revealed wall canvas. Never expose the
            // underlying picture during its cream veil animation or count an early departure.
            if (almond == null || almond.Blank || almond.canvas == null ||
                PlayerPrefs.GetInt(PaintingNames.AlmondRevealedPref, 0) != 1) return;
            var art = almond.canvas.sharedMaterial;
            if (art == null) return;
            var texture = art.HasProperty("_BaseMap") ? art.GetTexture("_BaseMap") : art.mainTexture;
            if (texture == null || texture == Texture2D.whiteTexture) return;
            VisitPreview.texture = texture;
            float aspect = texture.width / (float)texture.height;
            VisitPreview.rectTransform.sizeDelta = new Vector2(Mathf.Min(343, 269 * aspect), Mathf.Min(269, 343 / aspect));
            artworkNote.gameObject.SetActive(false);
            VisitPreview.enabled = true;
        }

        void OpenControls()
        {
            // The wood carries only an entry point. The same full-size manual used by Menu
            // opens in front of the visitor, remains world-anchored, and has its own close ×.
            if (PlayerMenu.Instance != null) PlayerMenu.Instance.OpenControls();
            else EntranceControllerGuide.Open(Camera.main);
        }
        Button PaintedChoice(string title, Vector2 at, int cell, Action clicked)
        {
            var button = Button(home, title, at, new Vector2(455, 340), clicked);
            var art = Rect(button.transform, "Painted icon", new Vector2(0, 35), new Vector2(320, 320)).gameObject.AddComponent<RawImage>();
            art.texture = paintedIcons; art.uvRect = new Rect(cell * .5f, 0, .5f, 1); art.raycastTarget = false;
            Label(button.transform, title, new Vector2(0, -116), new Vector2(435, 70), 49);
            return button;
        }
        RectTransform PageRoot(string name) => Rect(Content, name, Vector2.zero, new Vector2(1000, 600));
        public void Show(Page page)
        {
            if (DisplayCanvas == null) Build();
            VG_PanelInteraction.Consume();
            CurrentPage = page;
            home.gameObject.SetActive(page == Page.Home);
            visit.gameObject.SetActive(page == Page.Visit);
            modes.gameObject.SetActive(page == Page.Mode); guided.gameObject.SetActive(page == Page.Guided);
            Refresh();
        }
        void Refresh()
        {
            if (status == null) return;
            if (!GalleryExperience.HasChosen)
                status.text = "Start with Vincent's portrait on your left.\nThe Bedroom is straight ahead.";
            else if (GalleryExperience.Selected == GalleryExperience.Mode.Free)
                status.text = "Explore Freely\nPoint at a painting, pull the trigger, then choose Enter.";
            else
                status.text = GalleryExperience.AllComplete ? "Your visit is complete. Open Souvenir above." :
                    "Follow Vincent: look down and follow the gold trail.";
            string scene = GalleryExperience.NextStop;
            RefreshVisit(scene);
            next.text = string.IsNullOrEmpty(scene) ? "You have reached the end of the story." : "Next: " + (scene == PaintingNames.AlmondStudio ? "Window in the Studio" : PaintingNames.Title(scene));
            trail.interactable = begin.interactable = !string.IsNullOrEmpty(scene) && !SceneFader.IsFading;
        }
        public void StartGuided()
        {
            if (SceneFader.IsFading || GalleryExperience.Selected != GalleryExperience.Mode.Guided) return;
            string destination = GalleryExperience.NextStop;
            if (string.IsNullOrEmpty(destination) || !Application.CanStreamedLevelBeLoaded(destination)) return;
            VG_PanelInteraction.Consume();
            SceneFader.Instance.FadeToScene(destination);
        }
        Button Choice(Transform parent, string title, string subtitle, Vector2 at, Action clicked)
        {
            var button = Button(parent, title, at, new Vector2(455, 300), clicked);
            Label(button.transform, title, new Vector2(0, 35), new Vector2(430, 70), 49);
            Label(button.transform, subtitle, new Vector2(0, -50), new Vector2(430, 130), 30);
            return button;
        }
        Button SmallButton(Transform parent, string text, Vector2 at, Action clicked)
        {
            var button = Button(parent, text, at, new Vector2(260, 72), clicked);
            Label(button.transform, text, Vector2.zero, new Vector2(245, 60), 27);
            return button;
        }
        Button Button(Transform parent, string name, Vector2 at, Vector2 size, Action clicked)
        {
            var root = Rect(parent, name, at, size);
            // One shared painted wooden button for home, mode choices and Back/Begin.
            // Slicing preserves the gold corners and rim at each size; the full rectangular
            // hit area remains usable even around the softly painted transparent edge.
            var hit = root.gameObject.AddComponent<Image>();
            hit.sprite = woodButton; hit.type = Image.Type.Sliced; hit.color = Color.white;
            var button = root.gameObject.AddComponent<Button>(); button.targetGraphic = hit;
            var colours = button.colors; colours.normalColor = Color.white;
            colours.highlightedColor = new Color(1f, .92f, .72f);
            colours.pressedColor = new Color(.78f, .60f, .36f); colours.selectedColor = Color.white;
            colours.disabledColor = new Color(.65f, .60f, .50f, .6f); button.colors = colours;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() => { VG_PanelInteraction.Consume(); clicked(); });
            InnerFrame.Entrance.EntranceButtonSound.Bind(button);
            return button;
        }
        public static RectTransform Rect(Transform parent, string name, Vector2 at, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false); rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
            rect.anchoredPosition = at; rect.sizeDelta = size; return rect;
        }
        Text Label(Transform parent, string words, Vector2 at, Vector2 size, int fontSize)
        {
            var text = Rect(parent, words.Length > 0 ? words : "Status", at, size).gameObject.AddComponent<Text>();
            text.font = paintedFont != null ? paintedFont : MenuLook.Font; text.fontSize = fontSize; text.color = Ink; text.text = words;
            text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }
    }

}
