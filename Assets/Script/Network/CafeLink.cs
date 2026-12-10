using System.Collections.Generic;
using Fusion;
using InnerFrame.CafeTerrace;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Shares Vincent's walk in the Café Terrace (Assets/CafeTerrace) between players in the same room. When one player follows
/// him, he sets off down the street on every headset, and each keeps him as far along as the furthest one (CT_ExitTrigger.
/// ShareRoom). Everyone re-sends what they have, so a late joiner finds him where he is and a leaver takes nothing along.
/// The card, the gold and the next scene stay each player's own.
///
/// On each player's avatar (NetworkPlayer prefab). Each player writes only its own avatar's state; everyone reads it.
/// </summary>
public class CafeLink : NetworkBehaviour
{
    [Networked] public NetworkBool Walking { get; set; }
    [Networked] public float Walked { get; set; }   // metres

    static readonly List<CafeLink> All = new List<CafeLink>();

    CT_ExitTrigger cafe;
    float nextSearch;

    // Written in Update, sent in FixedUpdateNetwork (Fusion's tick).
    bool outWalking;
    float outWalked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => All.Clear();

    public override void Spawned() { if (!All.Contains(this)) All.Add(this); }
    public override void Despawned(NetworkRunner runner, bool hasState) => All.Remove(this);

    public override void FixedUpdateNetwork()
    {
        if (!HasStateAuthority) return;
        Walking = outWalking;
        Walked = outWalked;
    }

    // Only your own avatar's link drives your headset's café.
    void Update()
    {
        if (Object == null || !Object.IsValid || !HasStateAuthority) return;
        if (!FindCafe()) { outWalking = false; outWalked = 0f; return; }

        bool walking = false;
        float walked = 0f;
        foreach (var l in All)
            if (l != this && l != null && l.Object != null && l.Object.IsValid && l.Walking)
            {
                walking = true;
                walked = Mathf.Max(walked, l.Walked);
            }
        cafe.ShareRoom(walking, walked);
        outWalking = walking || cafe.VincentLeft;
        outWalked = Mathf.Max(walked, cafe.VincentWalked);
    }

    bool FindCafe()
    {
        var active = SceneManager.GetActiveScene();
        if (cafe != null && cafe.Ready && cafe.gameObject.scene == active) return true;
        cafe = null;
        if (Time.unscaledTime < nextSearch) return false;   // no café here: look again in a second
        nextSearch = Time.unscaledTime + 1f;
        foreach (var c in FindObjectsByType<CT_ExitTrigger>(FindObjectsSortMode.None))
            if (c.Ready && c.gameObject.scene == active) { cafe = c; break; }
        return cafe != null;
    }
}
