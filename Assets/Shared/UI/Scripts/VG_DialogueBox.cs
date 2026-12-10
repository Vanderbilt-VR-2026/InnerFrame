using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Speaker-bound subtitles and questions use a centred, glowing night-blue capsule.
/// Unbound panels retain the name tab, left alignment and paging star. Layout is in metres.
/// </summary>
public class VG_DialogueBox : MonoBehaviour
{
    public const float Width = 0.95f;   // its own width; about 40 deg at 1.3 m at scale 1
    public const int MostLines = 3;
    const float MarginX = 0.045f, MarginBottom = 0.03f;
    const float Slice = 0.032f, Line = 0.004f;       // VG_Box.png's 64 px border drawn this wide: its 8 px line is 4 mm
    const float TabHeight = 0.064f, TabLeft = 0.03f, TabPad = 0.008f, Ring = 0.05f;
    const float HintGap = 0.02f;                     // at least this between a hint above and the tab's top
    const float StarSize = 0.035f, StarInset = 0.022f, PulseHz = 1f;
    // The tab is centred on the top border's line, half above the box and half in it. The words' line starts one capital
    // height below the tab's bottom; their capitals sit a little lower still, so the gap is at least a capital height.
    const float TabMiddle = -Line / 2f, TabTop = TabMiddle + TabHeight / 2f, TabBottom = TabMiddle - TabHeight / 2f;
    bool overhead;
    Sprite glowingPlate;
    float MarginTop => overhead ? .046f : -TabBottom + Cap;
    float Bottom => overhead ? .046f : MarginBottom;
    float TextInset => overhead ? .102f : MarginX; // reserve both sides to keep words centred beside ×

    /// <summary>The words' capital height, in its own metres.</summary>
    public float Cap { get; private set; }
    public float Height => panel.sizeDelta.y / VG_UI.UnitsPerMetre;
    public Text[] Labels { get; } = new Text[2];
    public float TextWidth => VG_UI.U(Width - 2f * TextInset);
    /// <summary>Where a hint above it starts: the box's left edge, over the name tab (metres from the top edge's centre).</summary>
    public static Vector2 Above => new Vector2(-Width / 2f, TabTop + HintGap);
    public bool More { get; set; }

    const float Left = -Width / 2f + TabLeft;

    RectTransform panel, tab;
    Text speaker;
    Image star;

    public static VG_DialogueBox Make(Transform parent, VG_DialogueSettings settings, Font font, Sprite box, Sprite tabSprite, Sprite ring, Sprite starSprite, Material material, bool overhead = false)
    {
        var self = VG_UI.Rect("DialogueBox", parent, new Vector2(0.5f, 0.5f), Vector2.zero).gameObject.AddComponent<VG_DialogueBox>();
        var root = self.transform;
        self.overhead = overhead;
        self.Cap = settings.Cap(settings.wordsCap);
        if (overhead) self.glowingPlate = MakePlate();
        var panel = VG_UI.Picture("Panel", root, overhead ? self.glowingPlate : box, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(Width, self.MarginTop + self.Bottom), overhead ? .070f : Slice, material);
        panel.color = overhead ? Color.white : settings.boxTint;
        self.panel = panel.rectTransform;
        for (int i = 0; i < 2; i++)
        {
            var words = VG_UI.Label("Words", self.panel, font, self.Cap, settings.wordsColour, new Vector2(0f, 1f), overhead ? TextAnchor.UpperCenter : TextAnchor.UpperLeft, material);
            words.rectTransform.anchorMin = words.rectTransform.anchorMax = new Vector2(0f, 1f);
            words.rectTransform.anchoredPosition = new Vector2(VG_UI.U(self.TextInset), -VG_UI.U(self.MarginTop));
            words.rectTransform.sizeDelta = new Vector2(self.TextWidth, VG_UI.U(self.Cap));
            words.horizontalOverflow = HorizontalWrapMode.Wrap;
            self.Labels[i] = words;
        }
        self.speaker = VG_UI.Label("Name", root, font, settings.Cap(settings.nameCap), settings.wordsColour, new Vector2(0f, 0.5f), TextAnchor.MiddleLeft, material);
        var tab = VG_UI.Picture("NameTab", root, tabSprite, new Vector2(0f, 1f), new Vector2(Left, TabTop), new Vector2(0f, TabHeight), TabHeight / 2f, material);
        tab.color = settings.boxTint;
        tab.transform.SetSiblingIndex(1);
        self.tab = tab.rectTransform;
        VG_UI.Picture("Ring", root, ring, new Vector2(0.5f, 0.5f), new Vector2(Left + TabPad + Ring / 2f, TabMiddle), Vector2.one * Ring, 0f, material);
        self.speaker.transform.SetAsLastSibling();
        self.Speaker("");
        self.star = VG_UI.Picture("More", self.panel, starSprite, new Vector2(1f, 0f), Vector2.zero, Vector2.one * StarSize, 0f, material);
        self.star.rectTransform.anchorMin = self.star.rectTransform.anchorMax = new Vector2(1f, 0f);
        self.star.rectTransform.anchoredPosition = new Vector2(-VG_UI.U(StarInset), VG_UI.U(StarInset));
        if (overhead)
        {
            self.speaker.gameObject.SetActive(false);
            self.tab.gameObject.SetActive(false);
            root.Find("Ring").gameObject.SetActive(false);
            var mark = self.star.rectTransform;
            mark.pivot = Vector2.one * .5f;
            mark.anchorMin = mark.anchorMax = new Vector2(.5f, 0f);
            mark.anchoredPosition = new Vector2(0f, VG_UI.U(.021f));
        }
        self.Lines(1);
        return self;
    }

    /// <summary>The name on the tab; the tab fits it.</summary>
    public void Speaker(string name)
    {
        if (overhead) return;
        speaker.text = name;
        float width = speaker.preferredWidth / VG_UI.UnitsPerMetre;
        tab.sizeDelta = new Vector2(VG_UI.U(TabPad * 2f + Ring + TabPad + width + TabHeight / 2f), VG_UI.U(TabHeight));
        VG_UI.Fit(speaker, new Vector2(Left + TabPad * 2f + Ring, TabMiddle));
    }

    /// <summary>The box's height for this many lines of words.</summary>
    public void Lines(int lines) => panel.sizeDelta = new Vector2(VG_UI.U(Width), VG_UI.U(MarginTop + Bottom) + lines * VG_UI.LineHeight(Cap));

    // The halo is baked into the nine-slice so it remains visible on Quest without post-processing.
    static Sprite MakePlate()
    {
        const int side = 260, border = 128;
        var texture = new Texture2D(side, side, TextureFormat.RGBA32, true)
        {
            name = "Vincent caption • navy and gold", wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Trilinear, hideFlags = HideFlags.HideAndDontSave
        };
        var pixels = new Color32[side * side];
        Color navy = new Color32(12, 21, 44, 224);
        Color gold = new Color32(255, 178, 37, 255);
        Color light = new Color32(255, 231, 132, 255);
        for (int y = 0; y < side; ++y)
        for (int x = 0; x < side; ++x)
        {
            float dx = Mathf.Max(0f, Mathf.Abs(x + .5f - side * .5f) - 2f);
            float dy = Mathf.Max(0f, Mathf.Abs(y + .5f - side * .5f) - 2f);
            float d = Mathf.Sqrt(dx * dx + dy * dy) - 90f;
            float halo = .58f * Mathf.Exp(-.0036f * d * d);
            var colour = d <= 0f ? Color.Lerp(navy, gold, halo) : new Color(gold.r, gold.g, gold.b, halo);
            pixels[y * side + x] = Color.Lerp(colour, light, Mathf.Clamp01(3.1f - Mathf.Abs(d)));
        }
        texture.SetPixels32(pixels);
        texture.Apply(true, true);
        var sprite = Sprite.Create(texture, new Rect(0, 0, side, side), Vector2.one * .5f,
            100f, 0, SpriteMeshType.FullRect, Vector4.one * border);
        sprite.name = "Vincent caption glow";
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return sprite;
    }

    void OnDestroy()
    {
        if (glowingPlate == null) return;
        var texture = glowingPlate.texture;
        if (Application.isPlaying) { Destroy(glowingPlate); Destroy(texture); }
        else { DestroyImmediate(glowingPlate); DestroyImmediate(texture); }
    }

    void Update()
    {
        star.enabled = overhead || More;
        if (overhead && !More) star.color = Color.white;
        if (More) star.color = new Color(1f, 1f, 1f, 0.6f + 0.4f * Mathf.Cos(2f * Mathf.PI * PulseHz * Time.time));
    }
}
