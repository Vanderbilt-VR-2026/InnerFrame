using System.Collections.Generic;
using Fusion;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Shares Vincent's walk out of the Painted Bedroom (VG_BedroomExit) between players in the same room. When one player
/// follows him, he tips his palette up, goes to the door and up the stairs on every headset. One headset leads him: whoever
/// followed him first (a tie: the lower player number), at that player's pace; the others' keep up with it. Only the leading
/// one asks for the door. When its player leaves, the next who followed him leads; with nobody, he waits where he is.
/// Everyone re-sends how far he has come, so someone who comes in later sees him go too. The card, the gold and the next
/// scene stay each player's own.
///
/// On each player's avatar (NetworkPlayer prefab). Each player writes only its own avatar's state; everyone reads it.
/// </summary>
public class BedroomLink : NetworkBehaviour
{
    [Networked] public NetworkBool Walking { get; set; }   // he has set off
    [Networked] public NetworkBool Leading { get; set; }   // this player follows him
    [Networked] public int Turn { get; set; }              // the order in which players followed him
    [Networked] public float Walked { get; set; }          // metres
    [Networked] public float Speed { get; set; }           // metres a second
    [Networked] public int Phase { get; set; }             // VG_BedroomExit.Phase

    static readonly List<BedroomLink> All = new List<BedroomLink>();

    PlayerRef owner;
    VG_BedroomExit exit;
    float nextSearch;

    // Written in Update, sent in FixedUpdateNetwork (Fusion's tick).
    bool outWalking, outLeading;
    int outTurn, outPhase;
    float outWalked, outSpeed;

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
        if (exit != null) exit.ShareRoom(false, false, 0f, 0f, 0);   // our own connection ended: he is this headset's alone
    }

    public override void FixedUpdateNetwork()
    {
        if (!HasStateAuthority) return;
        Walking = outWalking; Leading = outLeading; Turn = outTurn;
        Walked = outWalked; Speed = outSpeed; Phase = outPhase;
    }

    // Only your own avatar's link drives your headset's Vincent.
    void Update()
    {
        if (Object == null || !Object.IsValid || !HasStateAuthority) return;
        if (!FindExit())
        {
            outWalking = outLeading = false;
            outTurn = outPhase = 0;
            outWalked = outSpeed = 0f;
            return;
        }

        bool walking = exit.VincentLeft;
        float walked = exit.VincentWalked;
        int phase = exit.Phase, lastTurn = 0;
        BedroomLink lead = null;   // who leads him, other than us
        foreach (var l in All)
        {
            if (l == this || l == null || l.Object == null || !l.Object.IsValid) continue;
            walking |= l.Walking;
            walked = Mathf.Max(walked, l.Walked);
            phase = Mathf.Max(phase, l.Phase);
            lastTurn = Mathf.Max(lastTurn, l.Turn);
            if (l.Leading && (lead == null || Before(l.Turn, l.owner, lead.Turn, lead.owner))) lead = l;
        }

        if (exit.Leading && !outLeading) outTurn = lastTurn + 1;
        outLeading = exit.Leading;
        bool leadHere = outLeading && (lead == null || Before(outTurn, owner, lead.Turn, lead.owner));
        if (lead != null && !leadHere) exit.ShareRoom(walking, false, lead.Walked, lead.Speed, lead.Phase);
        else exit.ShareRoom(walking, leadHere, walked, 0f, phase);

        outWalking = walking;
        outWalked = walked;
        outPhase = phase;
        if (leadHere) { outWalked = exit.VincentWalked; outPhase = exit.Phase; }
        outSpeed = leadHere ? exit.lead.CurrentSpeed : 0f;
    }

    static bool Before(int turn, PlayerRef who, int otherTurn, PlayerRef other) =>
        turn < otherTurn || (turn == otherTurn && who.PlayerId < other.PlayerId);

    bool FindExit()
    {
        var active = SceneManager.GetActiveScene();
        if (exit != null && exit.gameObject.scene == active) return true;
        exit = null;
        if (Time.unscaledTime < nextSearch) return false;   // no Vincent's exit here: look again in a second
        nextSearch = Time.unscaledTime + 1f;
        foreach (var e in FindObjectsByType<VG_BedroomExit>(FindObjectsSortMode.None))
            if (e.gameObject.scene == active) { exit = e; break; }
        return exit != null;
    }
}
