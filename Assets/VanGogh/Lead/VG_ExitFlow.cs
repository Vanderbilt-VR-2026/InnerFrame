using System;
using UnityEngine;

/// <summary>
/// Vincent's way on to the next painting, the same in every scene (Cici, 2026-11-17). askAfter seconds after the scene
/// has been over (Over) without a break, he asks (Ask; false if the line can't be said); when his line has ended (Saying) the card offers
/// Follow Vincent or Back to the Gallery, until the player picks (Pick: the scene's pointing, or the card's buttons).
/// Back: the player menu's own way back, unchanged. Follow: the scene walks him (Walk, stepped here: true when the
/// gold should begin), and the opening's gold (VG_GoldLight) rises then, or after goldAfter seconds of unpaused walking,
/// hides him once full and stays through the load of `next`. If it clears without a scene change, he and the card
/// come back. Each headset runs its own (only the walks in the café and The Bedroom are shared: CafeLink, BedroomLink). The scene steps it, so its tests' clock drives it.
/// </summary>
public class VG_ExitFlow : MonoBehaviour
{
    public const string Follow = "Follow Vincent", Back = "Back to the Gallery";
    public enum Beat { Waiting, Asking, Choosing, Walking, Gold, Leaving }

    public VG_ChoiceCard card;
    public string next;
    public float askAfter = 3f, goldAfter = 5f, goldRise = VG_GoldLight.RiseSeconds;
    public Func<bool> Over, Ask, Saying, MenuOpen = () => PlayerMenu.ModalOpen || SceneFader.IsFading;
    /// <summary>Whether he offers the way on once it is over (Explore Freely: not by himself). A scene where the visitor asks
    /// for it, as with the café's Finish button, says yes.</summary>
    public Func<bool> Offers = () => InnerFrame.Gallery.GalleryExperience.OffersGuidedExit;
    /// <summary>Follow: he sets off (SetOff), then one step of his walk (Walk: true when the gold should begin); Stop: he
    /// stops where he is (another scene change got there first).</summary>
    public Action SetOff, Stop;
    public Func<float, bool> Walk;
    /// <summary>False while the visitor is behind or unavailable. Waiting also pauses the fallback clock.</summary>
    public Func<bool> CanContinueWalk;
    public Action<bool> ShowVincent;
    public Func<Vector3?> Focus;
    public Transform View;
    public Action GoBack = () => SceneFader.Instance.FadeToScene(PlayerMenu.Instance != null ? PlayerMenu.Instance.BackScene : PaintingNames.Gallery);
    public Func<string, bool> Load = VG_GoldLight.LoadWithFader, Arrived = VG_GoldLight.FaderArrived;

    public Beat Now { get; private set; }
    public bool CardOpen => Now == Beat.Choosing && card.Shown;
    public bool VincentHidden { get; private set; }
    public VG_GoldLight Gold { get; private set; }
    /// <summary>Its own clock, and when it was over, he asked, the card showed, he set off, the gold began (-1: not yet).</summary>
    public float Clock { get; private set; }
    public float OverAt { get; private set; } = -1f;
    public float AskedAt { get; private set; } = -1f;
    public float CardAt { get; private set; } = -1f;
    public float WalkAt { get; private set; } = -1f;
    public float GoldAt { get; private set; } = -1f;

    bool lineStarted;
    float walkingSeconds;
    SceneFader fader;

    public void Step(float dt)
    {
        Clock += dt;
        switch (Now)
        {
            case Beat.Waiting:
                if (!Over()) { OverAt = -1f; return; }   // askAfter of it without a break (a line starting counts as one)
                InnerFrame.Gallery.GalleryExperience.ReportStoryComplete(gameObject.scene.name);
                if (!Offers()) return;
                if (OverAt < 0f) OverAt = Clock;
                if (Clock - OverAt < askAfter) return;
                Now = Beat.Asking;
                AskedAt = Clock;
                Debug.Log($"[VG_ExitFlow] Vincent asks; Follow -> {next}");
                if (!Ask()) Open();   // no line: the card at once
                break;
            case Beat.Asking:
                if (Saying()) lineStarted = true;
                else if (lineStarted) Open();
                break;
            case Beat.Choosing:   // the player menu covers the card and takes the trigger
                bool menu = MenuOpen();
                if (card.Shown && menu) card.Hide();
                else if (!card.Shown && !menu && !card.Dismissed) card.Show();
                break;
            case Beat.Walking:
                if (fader != null && fader.IsTransitioning) { Now = Beat.Leaving; Stop(); break; }   // the menu's Back got there first
                if (MenuOpen() || (CanContinueWalk != null && !CanContinueWalk())) { Stop?.Invoke(); break; }
                walkingSeconds += dt;
                if (Walk(dt) | walkingSeconds >= goldAfter) Rise();
                break;
            case Beat.Gold:
                Walk(dt);   // he walks on under it
                if (Gold == null) { Show(true); Open(); }   // gone, and we're still here: no scene change
                break;
            case Beat.Leaving:
                // A rejected load or failed departure hook can leave the visitor in this same painting.
                if (fader != null && !fader.IsTransitioning && !string.IsNullOrEmpty(fader.LastFailure)) Open();
                break;
        }
    }

    void Open() { Now = Beat.Choosing; CardAt = Clock; }

    /// <summary>0: Follow Vincent, 1: Back to the Gallery.</summary>
    public void Pick(int answer)
    {
        if (Now != Beat.Choosing) return;
        card.Hide();
        Debug.Log($"[VG_ExitFlow] {(answer == 0 ? Follow : Back)}");
        if (answer != 0)
        {
            Now = Beat.Leaving;
            GoBack();
            fader = FindAnyObjectByType<SceneFader>();   // GoBack creates it on the first departure
            return;
        }
        Now = Beat.Walking;
        WalkAt = Clock;
        walkingSeconds = 0f;
        fader = FindAnyObjectByType<SceneFader>();   // none in the edit-mode checks
        SetOff();
    }

    void Rise()
    {
        Now = Beat.Gold;
        GoldAt = Clock;
        Gold = VG_GoldLight.Begin(next, Focus);
        Gold.rise = goldRise;
        Gold.View = View;
        Gold.Load = Load; Gold.Arrived = Arrived;
        Gold.Full += () => { if (this != null) Show(false); };
    }

    void Show(bool shown) { ShowVincent(shown); VincentHidden = !shown; }
}
