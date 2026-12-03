using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

/// <summary>
/// The ending film: Vincent's story told through the four paintings (59.5 s, docs/ending/README.md).
/// The room fades to a primed canvas's cream; the film plays on a screen that stays where it appeared, 2.4 m in
/// front of the eyes (it does not follow the head); then the screen fades and the cream either stays (Almond Studio:
/// the Gallery comes out of the same cream) or fades back to the room (the Gallery's "Watch Vincent's story").
/// Hold the trigger (or Space) to skip; the hint appears after a few seconds. One film at a time, per headset,
/// nothing goes over the network. The picture has no sound track: its music plays from an AudioSource kept in
/// step with the picture, as in the Entrance's Van Gogh interlude.
/// Draw order: above the world panels (4000), below SceneFader (5000), so a scene change still covers it.
/// </summary>
public class VG_EndingFilm : MonoBehaviour
{
    public const string ClipPath = "Ending/InnerFrameEnding", MusicPath = "Ending/InnerFrameEndingMusic";
    public const float Distance = 2.4f, Width = 2.56f, BackdropRadius = 3.2f;
    public const float CreamIn = 1.2f, ScreenIn = 0.6f, ScreenOut = 0.8f, CreamOut = 1.0f, SkipHold = 1.2f, HintAfter = 3f;
    const int BackdropQueue = 4500, ScreenQueue = 4501, HintQueue = 4502;
    /// <summary>A primed canvas's white: Almond Studio's leaving cream and the Gallery's blank canvas (AS_Layout.leaveCream).</summary>
    public static readonly Color Cream = new Color(0.96f, 0.94f, 0.89f);

    /// <summary>The film is up (cream, screen or picture): until its done callback, or with keepCream until the cream
    /// goes with its scene (the scene's music stays quiet and its input stays blocked under the cream).</summary>
    public static bool Playing => current != null;
    static VG_EndingFilm current;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetState() { current = null; }

    /// <summary>Plays the film; `done` runs once it has finished, been skipped or stopped. keepCream: the cream stays
    /// up afterwards (until this object goes with its scene). Returns null (and runs done at once) without a film, or
    /// while another is up.</summary>
    public static VG_EndingFilm Play(Color cream, bool keepCream, Action done)
    {
        if (current != null) { done?.Invoke(); return null; }   // one at a time; whoever waits still goes on
        var clip = Resources.Load<VideoClip>(ClipPath);
        var cam = Camera.main;
        if (clip == null || cam == null)
        {
            Debug.LogError(clip == null ? "[Ending] Missing film: Resources/" + ClipPath : "[Ending] No main camera for the film.");
            done?.Invoke();
            return null;
        }
        var film = new GameObject("Ending film").AddComponent<VG_EndingFilm>();
        film.cream = cream;
        film.keepCream = keepCream;
        film.done = done;
        film.eye = cam.transform;
        current = film;
        film.StartCoroutine(film.Run(clip));
        return film;
    }

    /// <summary>Ends the film now (a scene change got there first): no fades; done still runs.</summary>
    public static void StopCurrent() { if (current != null) current.Finish(); }

    /// <summary>For the checks: where the film is.</summary>
    public enum Stage { Cream, Picture, Out, Over }
    public Stage Now { get; private set; }
    public bool Skipped { get; private set; }

    Color cream;
    bool keepCream, finished;
    Action done;
    Transform eye, backdrop, screen;
    Material backdropMaterial, screenMaterial, hintMaterial;
    Text hint;
    VideoPlayer player;
    AudioSource music;
    RenderTexture buffer;
    float held;
    bool releasedOnce;   // the press that started the film doesn't count towards skipping it

    IEnumerator Run(VideoClip clip)
    {
        Now = Stage.Cream;
        BuildBackdrop();
        BuildScreen();
        BuildHint();

        // the room fades to cream while the picture gets ready
        player = gameObject.AddComponent<VideoPlayer>();
        player.playOnAwake = false;
        player.isLooping = false;
        player.audioOutputMode = VideoAudioOutputMode.None;
        player.source = VideoSource.VideoClip;
        player.clip = clip;
        player.renderMode = VideoRenderMode.RenderTexture;
        buffer = new RenderTexture((int)clip.width, (int)clip.height, 0, RenderTextureFormat.ARGB32);
        buffer.Create();
        player.targetTexture = buffer;
        screenMaterial.mainTexture = buffer;
        player.Prepare();
        var song = Resources.Load<AudioClip>(MusicPath);
        if (song == null) Debug.LogWarning("[Ending] Missing music: Resources/" + MusicPath + " (the film plays silent).");
        music = gameObject.AddComponent<AudioSource>();
        music.playOnAwake = false;
        music.spatialBlend = 0f;
        music.clip = song;

        for (float t = 0f; t < CreamIn; t += Time.unscaledDeltaTime) { SetBackdrop(Mathf.SmoothStep(0f, 1f, t / CreamIn)); yield return null; }
        SetBackdrop(1f);
        for (float wait = 0f; !player.isPrepared && wait < 8f; wait += Time.unscaledDeltaTime) yield return null;
        if (!player.isPrepared) { Debug.LogError("[Ending] The film could not prepare."); yield return Out(); yield break; }

        // the picture: the screen comes up on its first frame, the music with it
        Now = Stage.Picture;
        player.Play();
        if (music.clip != null) music.Play();
        for (float t = 0f; t < ScreenIn; t += Time.unscaledDeltaTime) { SetScreen(t / ScreenIn); if (Skipping()) break; yield return null; }
        SetScreen(1f);
        float clock = 0f;
        while (!Skipped && clock < (float)clip.length + 0.5f && (player.isPlaying || clock < 0.3f))
        {
            clock += Time.unscaledDeltaTime;
            KeepMusicInStep();
            SetHint(clock > HintAfter ? 1f : 0f);
            if (Skipping()) break;
            yield return null;
        }
        yield return Out();
    }

    /// <summary>The screen fades (and the music, if it was cut short); the cream stays or goes.</summary>
    IEnumerator Out()
    {
        Now = Stage.Out;
        if (hint != null) hint.color = new Color(hint.color.r, hint.color.g, hint.color.b, 0f);
        float startVolume = music != null ? music.volume : 0f;
        for (float t = 0f; t < ScreenOut; t += Time.unscaledDeltaTime)
        {
            float k = 1f - t / ScreenOut;
            SetScreen(k);
            if (music != null && (Skipped || !music.isPlaying)) music.volume = startVolume * k;
            yield return null;
        }
        SetScreen(0f);
        if (player != null) player.Stop();
        if (!keepCream)
            for (float t = 0f; t < CreamOut; t += Time.unscaledDeltaTime) { SetBackdrop(1f - Mathf.SmoothStep(0f, 1f, t / CreamOut)); yield return null; }
        Finish();
    }

    void Finish()
    {
        if (finished) return;
        finished = true;
        StopAllCoroutines();
        Now = Stage.Over;
        if (music != null) music.Stop();
        if (player != null) { player.Stop(); player.targetTexture = null; }
        if (buffer != null) { buffer.Release(); Destroy(buffer); buffer = null; }
        if (screen != null) Destroy(screen.gameObject);
        if (hint != null) Destroy(hint.canvas.gameObject);
        if (!keepCream) { if (backdrop != null) Destroy(backdrop.gameObject); }
        if (current == this && !keepCream) current = null;
        var then = done;
        done = null;
        then?.Invoke();
        if (!keepCream) Destroy(gameObject);   // with keepCream the cream goes with its scene
    }

    void OnDestroy()
    {
        if (current == this) current = null;
        if (buffer != null) { buffer.Release(); Destroy(buffer); }
        if (backdropMaterial != null) Destroy(backdropMaterial);
        if (screenMaterial != null) Destroy(screenMaterial);
        if (hintMaterial != null) Destroy(hintMaterial);
    }

    void LateUpdate()
    {
        if (backdrop != null && eye != null) backdrop.position = eye.position;   // the cream surrounds you wherever you stand
    }

    // ------------------------------------------------------------------------------------------------ skipping
    bool Skipping()
    {
        bool down = TriggerOrSpaceHeld();
        if (!down) releasedOnce = true;
        if (down && releasedOnce) held += Time.unscaledDeltaTime; else held = 0f;
        if (held < SkipHold) return false;
        Skipped = true;
        return true;
    }

    static readonly List<UnityEngine.XR.InputDevice> hands = new List<UnityEngine.XR.InputDevice>();
    static bool TriggerOrSpaceHeld()
    {
        UnityEngine.XR.InputDevices.GetDevicesWithCharacteristics(UnityEngine.XR.InputDeviceCharacteristics.Controller, hands);
        foreach (var hand in hands)
            if (hand.TryGetFeatureValue(UnityEngine.XR.CommonUsages.triggerButton, out bool down) && down) return true;
        var keyboard = UnityEngine.InputSystem.Keyboard.current;
        return keyboard != null && keyboard.spaceKey.isPressed;
    }

    void KeepMusicInStep()
    {
        if (music == null || music.clip == null || !player.isPlaying) return;
        float at = (float)player.time;
        if (at < music.clip.length && Mathf.Abs(music.time - at) > 0.1f) music.time = at;
    }

    // ------------------------------------------------------------------------------------------------ the pieces
    static Material Overlay(string name, int queue)
    {
        var m = new Material(Canvas.GetDefaultCanvasMaterial()) { name = name, renderQueue = queue };
        m.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
        return m;
    }

    static Transform Primitive(PrimitiveType type, string name, Material material)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        Destroy(go.GetComponent<Collider>());
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return go.transform;
    }

    void BuildBackdrop()
    {
        backdropMaterial = Overlay("Ending film cream", BackdropQueue);
        backdrop = Primitive(PrimitiveType.Sphere, "Ending film cream", backdropMaterial);
        backdrop.SetParent(transform, false);
        backdrop.localScale = Vector3.one * BackdropRadius * 2f;   // UI/Default draws both faces: seen from inside
        backdrop.position = eye.position;
        SetBackdrop(0f);
    }

    void BuildScreen()
    {
        var flat = eye.forward;
        flat.y = 0f;
        if (flat.sqrMagnitude < 0.001f) flat = Vector3.forward;
        flat.Normalize();
        screenMaterial = Overlay("Ending film screen", ScreenQueue);
        screen = Primitive(PrimitiveType.Quad, "Ending film screen", screenMaterial);
        screen.SetParent(transform, false);
        screen.SetPositionAndRotation(eye.position + flat * Distance, Quaternion.LookRotation(flat, Vector3.up));
        screen.localScale = new Vector3(Width, Width * 9f / 16f, 1f);
        SetScreen(0f);
    }

    void BuildHint()
    {
        var rect = new GameObject("Ending film hint", typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(transform, false);
        var canvas = rect.gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 32000;
        rect.SetPositionAndRotation(screen.position - Vector3.up * (Width * 9f / 32f + 0.12f), screen.rotation);
        rect.localScale = Vector3.one / VG_UI.UnitsPerMetre;
        rect.sizeDelta = new Vector2(1.2f, 0.08f) * VG_UI.UnitsPerMetre;
        hintMaterial = VG_UI.NewOverlayMaterial("Ending film hint");
        hintMaterial.renderQueue = HintQueue;
        hint = VG_UI.Label("Hint", rect, MenuLook.Font, 0.022f, new Color(0.33f, 0.24f, 0.16f, 1f),
            new Vector2(0.5f, 0.5f), TextAnchor.MiddleCenter, hintMaterial);
        hint.text = "Hold the trigger to skip";
        VG_UI.Fit(hint, Vector2.zero);
        SetHint(0f);
    }

    void SetBackdrop(float a) { if (backdropMaterial != null) backdropMaterial.color = new Color(cream.r, cream.g, cream.b, a); }
    void SetScreen(float a) { if (screenMaterial != null) screenMaterial.color = new Color(1f, 1f, 1f, Mathf.Clamp01(a)); }
    void SetHint(float target)
    {
        if (hint == null) return;
        var c = hint.color;
        c.a = Mathf.MoveTowards(c.a, target * 0.7f, Time.unscaledDeltaTime * 1.5f);
        hint.color = c;
    }
}
