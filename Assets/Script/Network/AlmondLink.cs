using System.Collections.Generic;
using Fusion;
using InnerFrame.AlmondStudio;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Shares Almond Studio (Assets/AlmondStudio) between players in the same room, the way StarryNightLink shares The Starry
/// Night.
///
/// - The story: each player sends how far their visit has got (AS_Game.Progress: the letter taken, the window open,
///   the brush taken, the tree in bloom). Each headset merges everyone else's into its own game (AS_Game.ShareRoom),
///   which plays it through its own paths: Theo's letter comes up for everyone when one player takes it (each puts their own away), Vincent says the same
///   line on every headset, and the tree blooms for everyone. Progress only ever grows, and each player re-sends what it
///   has merged, so a late joiner catches up and a leaver takes nothing with it.
/// - The blossoms: which buds are open, as bits. A bud one player's beam opens opens on every headset.
/// - The brush: there is one. Whoever holds it sends where it is, and its beam while they paint; everyone else's copy
///   follows it and can't be taken meanwhile. If two players take it at the same moment, the lower player number keeps it.
///   When it's let go it goes back to the sill on every headset.
/// - Leaving isn't shared: each player's last look at the window, the ending film and the way out are their own, and a
///   player who leaves early doesn't bloom the tree for those still painting.
///
/// On each player's avatar (NetworkPlayer prefabs; added by their builders). Each player writes only its own avatar's
/// state; everyone reads it. Alone, or outside a room, AS_Game runs as before.
/// </summary>
public class AlmondLink : NetworkBehaviour, IHeldThings
{
    public const int BlossomWords = 32;    // 1,024 blossoms; the studio's tree has about 400 (130 points x 3)
    const float FollowSharpness = 20f;     // per second, as StarryNightLink
    const float SnapDistance = 1f;         // metres

    // The story, as this player's headset has it (its own progress and everything it merged).
    [Networked] public NetworkBool LetterTaken { get; set; }
    [Networked] public NetworkBool WindowOpen { get; set; }
    [Networked] public NetworkBool BrushTaken { get; set; }
    [Networked] public NetworkBool Done { get; set; }
    [Networked, Capacity(BlossomWords)] public NetworkArray<int> Blossoms => default;

    // The brush. Stamp orders the grabs: a new grab takes one more than any stamp in the room.
    [Networked] public NetworkBool Holding { get; set; }
    [Networked] public int Stamp { get; set; }
    [Networked] public Vector3 BrushPosition { get; set; }
    [Networked] public Quaternion BrushRotation { get; set; }
    [Networked] public NetworkBool Painting { get; set; }
    [Networked] public Vector3 BeamEnd { get; set; }

    public void AddHeld(List<Vector3> at) { if (Holding) at.Add(BrushPosition); }

    static readonly List<AlmondLink> All = new List<AlmondLink>();

    PlayerRef owner;
    AS_Game game;
    float nextSearch;

    // Written in Update, sent in FixedUpdateNetwork (Fusion's tick).
    AS_Shared outStory;
    readonly int[] outBlossoms = new int[BlossomWords];
    readonly int[] mine = new int[BlossomWords], others = new int[BlossomWords];
    bool holding, painting;
    int stamp;
    Vector3 brushPosition, beamEnd;
    Quaternion brushRotation;

    // The brush's pose arrives once per network tick: eased every frame instead of jumping.
    bool easing;
    Vector3 eased;
    Quaternion easedRotation;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => All.Clear();

    public override void Spawned()
    {
        owner = Object.StateAuthority;
        if (!All.Contains(this)) All.Add(this);
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        All.Remove(this);
        if (game != null) game.StopFollowingBrush();   // our own connection ended: nobody here holds the brush any more
    }

    public override void FixedUpdateNetwork()
    {
        if (!HasStateAuthority) return;
        LetterTaken = outStory.letterTaken; WindowOpen = outStory.windowOpen;
        BrushTaken = outStory.brushTaken; Done = outStory.done;
        for (int i = 0; i < BlossomWords; i++) Blossoms.Set(i, outBlossoms[i]);
        Holding = holding; Stamp = stamp; Painting = painting;
        BrushPosition = brushPosition; BrushRotation = brushRotation; BeamEnd = beamEnd;
    }

    AS_Shared Story => new AS_Shared
    {
        letterTaken = LetterTaken, windowOpen = WindowOpen, brushTaken = BrushTaken, done = Done,
    };

    // Only your own avatar's link drives your headset's studio.
    void Update()
    {
        if (Object == null || !Object.IsValid || !HasStateAuthority) return;
        if (!FindGame()) return;

        // On the way out the game opens the window and blooms the tree for that player's last look (AS_Game.Leave), even
        // when they leave early. That is theirs alone: what we last sent stays, and the brush is let go.
        if (game.Leaving) { holding = painting = false; game.StopFollowingBrush(); return; }

        // ---- the story ----
        var room = default(AS_Shared);
        foreach (var l in All) if (l != this && Valid(l)) room = AS_Shared.Merge(room, l.Story);
        game.ShareRoom(room);
        outStory = AS_Shared.Merge(game.Progress, room);   // re-sent, so it outlives the player who did it

        // ---- the blossoms ----
        System.Array.Clear(others, 0, BlossomWords);
        foreach (var l in All)
            if (l != this && Valid(l))
                for (int i = 0; i < BlossomWords; i++) others[i] |= l.Blossoms[i];
        game.ShareBlossoms(others);
        if (game.ReadBlossoms(mine))
            for (int i = 0; i < BlossomWords; i++) outBlossoms[i] = mine[i] | others[i];

        // ---- the brush ----
        StepBrush();
    }

    void StepBrush()
    {
        // whoever else holds it: the newest grab, a tie to the lower player number
        AlmondLink lead = null;
        foreach (var l in All)
        {
            if (l == this || !Valid(l) || !l.Holding) continue;
            if (lead == null || Beats(l, lead.Stamp, lead.owner)) lead = l;
        }

        bool held = game.BrushHeld && !game.BrushFollowing;
        if (held && !holding)   // a new grab: newer than any in the room
        {
            stamp = MaxStamp() + 1;
            holding = true;
        }
        if (holding && lead != null && Beats(lead, stamp, owner))
        {
            game.DropBrushLocal();   // they took it at the same moment and go first
            holding = false;
            held = false;
        }
        if (holding && !held) holding = false;   // let go: it goes back to the sill (AS_Bootstrap.ReturnBrush)

        if (holding)
        {
            var t = game.brush != null ? game.brush.transform : null;
            if (t != null) { brushPosition = t.position; brushRotation = t.rotation; }
            painting = game.Painting;
            beamEnd = game.BeamEnd;
            easing = false;
            return;
        }
        painting = false;

        if (lead != null && !IsZero(lead.BrushRotation))   // until their first pose arrives, leave ours where it is
        {
            game.FollowBrush(Eased(lead.BrushPosition, lead.BrushRotation), easedRotation, lead.Painting, lead.BeamEnd);
            return;
        }
        easing = false;
        if (lead == null) game.StopFollowingBrush();
    }

    // Ease toward the newest pose every frame; far jumps snap.
    Vector3 Eased(Vector3 position, Quaternion rotation)
    {
        if (!easing || Vector3.Distance(eased, position) > SnapDistance)
        {
            eased = position;
            easedRotation = rotation;
            easing = true;
            return eased;
        }
        float t = 1f - Mathf.Exp(-FollowSharpness * Time.deltaTime);
        eased = Vector3.Lerp(eased, position, t);
        easedRotation = Quaternion.Slerp(easedRotation, rotation, t);
        return eased;
    }

    // l's grab comes after (stamp, who): a higher stamp, or the same with a lower player number.
    static bool Beats(AlmondLink l, int stamp, PlayerRef who) =>
        l.Stamp > stamp || (l.Stamp == stamp && l.owner.PlayerId < who.PlayerId);

    int MaxStamp()
    {
        int max = stamp;
        foreach (var l in All) if (Valid(l) && l != this) max = Mathf.Max(max, l.Stamp);
        return max;
    }

    static bool IsZero(Quaternion q) => q.x == 0f && q.y == 0f && q.z == 0f && q.w == 0f;   // not sent yet

    static bool Valid(AlmondLink l) => l != null && l.Object != null && l.Object.IsValid;

    bool FindGame()
    {
        if (game != null && game.isActiveAndEnabled && game.Started && game.gameObject.scene == SceneManager.GetActiveScene()) return true;
        if (game != null) Forget();
        if (Time.unscaledTime < nextSearch) return false;   // no Almond Studio here: look again in a second
        nextSearch = Time.unscaledTime + 1f;
        var active = SceneManager.GetActiveScene();
        foreach (var g in FindObjectsByType<AS_Game>(FindObjectsSortMode.None))
            if (g.gameObject.scene == active && g.isActiveAndEnabled && g.Started) { game = g; break; }
        return game != null;
    }

    // Left the scene: nothing to share until the next Almond Studio (a new room, so everything starts again).
    void Forget()
    {
        game = null;
        outStory = default;
        System.Array.Clear(outBlossoms, 0, BlossomWords);
        holding = painting = easing = false;
        stamp = 0;
    }
}
