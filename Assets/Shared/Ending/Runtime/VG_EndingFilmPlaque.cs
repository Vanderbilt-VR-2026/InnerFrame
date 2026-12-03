using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;
using InnerFrame.Gallery;

/// <summary>
/// "Watch Vincent's story" in the Gallery: a small plate just above Almond Blossom's wall label, there once the painting has come
/// through on the blank canvas (GalleryPainting.blankUntilPainted, not Blank). Point and pull the trigger: the ending
/// film plays in front of you, then the Gallery comes back. For Explore Freely, and for anyone to watch it again
/// (Follow Vincent plays it once by itself at the end of Almond Studio). Made at run time when the Gallery loads, as
/// the welcome sign is, so the Gallery scene (Cici's) is not changed. Each headset has its own; nothing is shared.
/// </summary>
public class VG_EndingFilmPlaque : MonoBehaviour
{
    public const string Label = "Watch Vincent’s story";
    public const float Width = 0.56f, Height = 0.1f, AboveLabel = 0.04f, RailTop = 1.03f;
    const string CardsRoot = "Cici Artwork Cards";   // as GalleryPainting.ReadCard: "<painting> Introduction"

    public GalleryPainting Painting { get; private set; }
    public Button Button { get; private set; }
    Graphic[] graphics = new Graphic[0];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Hook()
    {
        SceneManager.sceneLoaded -= Loaded;
        SceneManager.sceneLoaded += Loaded;
        Loaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    }

    static void Loaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single || scene.name != PaintingNames.Gallery) return;
        foreach (var p in Object.FindObjectsByType<GalleryPainting>(FindObjectsSortMode.None))
            if (p.blankUntilPainted && p.gameObject.scene == scene && Object.FindAnyObjectByType<VG_EndingFilmPlaque>() == null)
            {
                var plaque = new GameObject("Watch Vincent's story", typeof(RectTransform)).AddComponent<VG_EndingFilmPlaque>();
                SceneManager.MoveGameObjectToScene(plaque.gameObject, scene);   // goes with the Gallery
                plaque.Build(p);
                return;
            }
    }

    void Build(GalleryPainting painting)
    {
        Painting = painting;
        if (FindAnyObjectByType<EventSystem>() == null)
            new GameObject("EventSystem (XR UI)", typeof(EventSystem), typeof(XRUIInputModule));

        // Just above the painting's wall label, centred on it, in its plane. Under the frame there is no room (its
        // bottom edge is 1.13 m, the wainscot rail 1.03 m), nor under the label (1.2 x 0.85 m round 1.45 m reaches
        // the rail). Without a label: under the frame, a little proud of it.
        var rect = (RectTransform)transform;
        var card = FindLabel(painting);
        if (card != null)
        {
            var c = new Vector3[4];
            card.GetWorldCorners(c);   // bottom left, top left, top right, bottom right
            var top = (c[1] + c[2]) / 2f;
            var up = (c[1] - c[0]).normalized;
            rect.SetPositionAndRotation(top + up * (AboveLabel + Height / 2f) - card.forward * 0.005f, card.rotation);
        }
        else
        {
            Debug.LogWarning("[Ending] No wall label for " + painting.name + ": the button goes under the frame.", painting);
            var into = painting.transform.forward;   // out of the wall, into the room (as GalleryPainting.Arrive)
            into.y = 0f;
            into.Normalize();
            var bounds = painting.frame != null ? painting.frame.bounds : painting.canvas.bounds;
            var at = painting.Centre;
            at.y = Mathf.Max(bounds.min.y - 0.07f - Height / 2f, RailTop + 0.02f + Height / 2f);
            rect.SetPositionAndRotation(at + into * 0.1f, Quaternion.LookRotation(-into, Vector3.up));
        }
        rect.localScale = Vector3.one / VG_UI.UnitsPerMetre;   // world metres
        rect.sizeDelta = new Vector2(Width, Height) * VG_UI.UnitsPerMetre;
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        gameObject.AddComponent<TrackedDeviceGraphicRaycaster>();
        gameObject.AddComponent<GraphicRaycaster>();
        var face = gameObject.AddComponent<Image>();
        face.sprite = MenuLook.PlateSprite;
        face.type = Image.Type.Sliced;
        Button = gameObject.AddComponent<Button>();
        Button.targetGraphic = face;
        Button.onClick.AddListener(Watch);
        var label = VG_UI.Label("Label", rect, MenuLook.Font, 0.022f, MenuLook.Text, new Vector2(0.5f, 0.5f), TextAnchor.MiddleCenter, null);
        label.text = Label;
        VG_UI.Fit(label, Vector2.zero);
        graphics = GetComponentsInChildren<Graphic>(true);
        Refresh();
    }

    static RectTransform FindLabel(GalleryPainting painting)
    {
        var root = GameObject.Find(CardsRoot);
        var card = root != null ? root.transform.Find(painting.name + " Introduction") : null;
        return card as RectTransform;
    }

    void Update() => Refresh();

    void Refresh()
    {
        bool shown = Painting != null && !Painting.Blank && !VG_EndingFilm.Playing;
        foreach (var g in graphics) if (g != null && g.enabled != shown) g.enabled = shown;
        if (Button != null) Button.interactable = shown && !SceneFader.IsFading && !PlayerMenu.ModalOpen;
    }

    void Watch()
    {
        if (Painting == null || Painting.Blank || VG_EndingFilm.Playing || SceneFader.IsFading || PlayerMenu.ModalOpen) return;
        VG_PanelInteraction.Consume();
        GalleryExperience.EndingFilmSeen = true;
        VG_EndingFilm.Play(VG_EndingFilm.Cream, keepCream: false, done: null);
    }
}
