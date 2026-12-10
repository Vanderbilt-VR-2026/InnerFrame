using System.Collections;
using UnityEngine;

/// <summary>One local title per scene visit. The scene decides when its painted view is ready.</summary>
[RequireComponent(typeof(CanvasGroup))]
public sealed class PaintingArrivalTitle : MonoBehaviour
{
    public const int RequiredPaintingStrokes = 10;

    Camera viewport;
    RectTransform shade;
    Material frameMaterial;
    static PaintingArrivalTitle visible;
    public static bool Visible => visible != null && visible.isActiveAndEnabled;

    public static bool ForScene(string scene) => scene == "PaintedBedroom" || scene == "StarryNight"
        || scene == "CafeTerrace" || scene == PaintingNames.AlmondStudio;

    void OnDisable()
    {
        if (visible == this) visible = null;
    }

    void Awake() => GetComponent<CanvasGroup>().alpha = 0f;

    public static bool TryShow(string resource, Transform eye, Renderer opening = null)
    {
        if (!Application.isPlaying || !eye || SceneFader.IsFading || VG_GoldLight.Active != null || PlayerMenu.ModalOpen) return false;
        var camera = eye.TryGetComponent<Camera>(out var eyeCamera) ? eyeCamera : Camera.main;
        if (!camera) return false;
        var prefab = Resources.Load<PaintingArrivalTitle>(resource);
        if (prefab == null)
        {
            Debug.LogError("Missing painting title: " + resource);
            return true;
        }
        var title = Instantiate(prefab);
        title.Show(camera, opening);
        return true;
    }

    void Show(Camera camera, Renderer opening)
    {
        visible = this;
        var caption = transform.Find("Caption").GetComponent<UnityEngine.UI.Text>();
        string shortcut = UnityEngine.XR.XRSettings.isDeviceActive ? "Press left {menu} to open the menu" : "Press {M} to open the menu";
        MenuLook.IconLine("Menu shortcut", transform, shortcut, .017f, caption.color, new Vector2(0f, -.094f), caption.material);
        shade = (RectTransform)transform.Find("Soft navy backing");
        if (opening) PlaceInFrame(opening);
        else
        {
            viewport = camera;
            transform.SetParent(camera.transform, false);
            PlaceInView();
        }
        StartCoroutine(Reveal());
    }

    // Lay out in fractions of the view height. Parenting to the eye keeps the title registered
    // to the image even when XR updates the head pose after LateUpdate.
    void PlaceInView()
    {
        float depth = Mathf.Max(1.5f, viewport.nearClipPlane * 2f);
        Vector3 bottom = viewport.ViewportToWorldPoint(new Vector3(.5f, 0f, depth));
        Vector3 top = viewport.ViewportToWorldPoint(new Vector3(.5f, 1f, depth));
        float height = Vector3.Distance(bottom, top);
        float width = height * viewport.aspect;
        transform.SetPositionAndRotation(Vector3.Lerp(bottom, top, .16f), viewport.transform.rotation);
        float unit = Mathf.Min(height / 3900f, width / 3100f);
        var scale = viewport.transform.lossyScale;
        transform.localScale = new Vector3(unit / scale.x, unit / scale.y, unit / scale.z);
        // The extra side and bottom coverage also covers asymmetric eye projections in stereo.
        shade.sizeDelta = new Vector2(width * 1.35f, height * .55f) / unit;
        shade.anchoredPosition = Vector2.up * (height * .055f / unit);
    }

    void LateUpdate()
    {
        if (viewport) PlaceInView();
    }

    void PlaceInFrame(Renderer opening)
    {
        var pane = opening.transform; // the unit quad is scaled to the exact inner edges
        transform.SetParent(pane, false);
        float unitX = .89f / ((RectTransform)transform.Find("Painting")).sizeDelta.x;
        float unitY = unitX * pane.lossyScale.x / pane.lossyScale.y;
        transform.localScale = new Vector3(unitX, unitY, unitX);
        transform.localRotation = Quaternion.identity;
        transform.localPosition = new Vector3(0f, -.34f, -.0006f);
        shade.sizeDelta = new Vector2(.98f / unitX, .39f / unitY);
        shade.anchoredPosition = Vector2.up * (.04f / unitY);
        // Use ordinary depth testing here so the wooden rails and nearby objects can occlude the lettering.
        frameMaterial = new Material(Canvas.GetDefaultCanvasMaterial()) { renderQueue = 3002 };
        foreach (var graphic in GetComponentsInChildren<UnityEngine.UI.Graphic>()) graphic.material = frameMaterial;
    }

    void OnDestroy()
    {
        if (frameMaterial) Destroy(frameMaterial);
    }

    IEnumerator Reveal()
    {
        var group = GetComponent<CanvasGroup>();
        const float fadeIn = .45f, hold = 3.4f, fadeOut = .7f;
        for (float time = 0f; time < fadeIn + hold + fadeOut; time += Time.unscaledDeltaTime)
        {
            if (PlayerMenu.ModalOpen) break;
            float blend = Mathf.Min(time / fadeIn, (fadeIn + hold + fadeOut - time) / fadeOut);
            group.alpha = Mathf.SmoothStep(0f, 1f, blend);
            yield return null;
        }
        gameObject.SetActive(false);
    }
}
