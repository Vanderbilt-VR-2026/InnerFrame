using UnityEngine;

/// <summary>
/// Gives a NetworkPlayer a full body (NetworkPlayer adds this when it spawns): the one the player chose in the
/// Entrance, Boy or Girl (NetworkPlayer.AvatarChoice, set by its owner and sent to everyone), in every scene.
///
/// The body stands under the player's head (the NetworkPlayer's head is their eyes), turns with them, and its arms
/// and head follow the player's controllers and gaze (PlayerAvatarRig). Your own body stays hidden.
/// </summary>
[DefaultExecutionOrder(10000)]   // after other scripts' Update (Fusion's Render, which moves remote heads, comes later)
public class PlayerAvatarBody : MonoBehaviour
{
    /// <summary>Resources/PlayerAvatars/&lt;name&gt;, indexed by InnerFrame.Entrance.VisitorRole (0 Boy, 1 Girl).</summary>
    public static readonly string[] Order = { "Avatar_BoyWorker", "Avatar_Girl" };
    const string Folder = "PlayerAvatars/";

    const float TurnAfter = 35f;      // degrees the head may turn before the body follows quickly
    const float FastTurn = 8f, SlowTurn = 1.5f;   // per second

    // Sized to the player's STANDING eye height above the floor, over the model's. Standing up taller grows the
    // estimate within a second or so; a slight slouch lowers it slowly; anything lower than StandingShare of it is a
    // crouch or a seat, which leaves it alone: PlayerAvatarRig bends the knees for that instead of shrinking the body.
    // The feet stand on the floor (not hung from the head), so a low head never pushes them through it.
    const float MinScale = 0.6f, MaxScale = 1.25f;
    const float GrowRate = 2f, SettleRate = 0.05f, StandingShare = 0.9f;   // per second, per second, share
    const float ScaleRate = 1.5f;     // per second, easing the body's size toward the estimate
    const float FloorSearch = 2.5f;   // metres below the eyes
    const float EyesAboveNeck = 0.10f;   // metres at scale 1: the neck pivot the head turns and nods about
    const float HandsTurnShare = 0.4f;   // how far the chest turns from the head's way toward the hands'
    const float HeldReach = 0.3f;        // metres: a held object this near a hand is in that hand

    const float ThingReach = 0.6f;       // metres: the same, for a thing that says this player holds it (IHeldThings)
    NetworkGrabbable[] grabbables;
    readonly System.Collections.Generic.List<Vector3> things = new System.Collections.Generic.List<Vector3>();
    float nextHeldCheck, nextGrabbableScan;

    NetworkPlayer player;
    PlayerAvatarRig body;
    string bodyName;
    float bodyYaw, bodyScale = 1f, standingEyes;
    float? floorY;
    bool placed;
    float nextCheck;

    /// <summary>The avatar this body uses now (for tests), or null.</summary>
    public string BodyName => bodyName;
    /// <summary>The player's standing eye height above the floor as estimated now, and the floor's height (for tests).</summary>
    public float StandingEyes => standingEyes;
    public float? FloorY => floorY;

    public void Init(NetworkPlayer owner) => player = owner;

    void Update()
    {
        if (player == null || player.Object == null || !player.Object.IsValid) return;
        if (Time.unscaledTime >= nextCheck)
        {
            nextCheck = Time.unscaledTime + 0.5f;
            var want = Choose(player.AvatarChoice);
            if (want != bodyName) Show(want);
        }
        Place();
    }

    /// <summary>The avatar for a player's choice (a VisitorRole); the first one there is if that one is missing.</summary>
    public static string Choose(int choice)
    {
        if (choice >= 0 && choice < Order.Length && Resources.Load<PlayerAvatarRig>(Folder + Order[choice]) != null) return Order[choice];
        foreach (var n in Order) if (Resources.Load<PlayerAvatarRig>(Folder + n) != null) return n;
        return null;
    }

    void Show(string name)
    {
        if (body != null) Destroy(body.gameObject);
        body = null;
        bodyName = name;
        placed = false;
        var prefab = name != null ? Resources.Load<PlayerAvatarRig>(Folder + name) : null;
        if (prefab == null) return;
        body = Instantiate(prefab, transform);
        body.name = name;
        body.head = player.head; body.leftHand = player.leftHand; body.rightHand = player.rightHand;
        if (player.HasStateAuthority)
        {
            // your own body: never seen, so it doesn't animate, reach or look for the floor either
            foreach (var r in body.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            body.GetComponent<Animator>().enabled = false;
            body.enabled = false;
        }
        Debug.Log($"[PlayerAvatarBody] {player.name}: {name}");
    }

    // Before the Animator runs its IK (between Update and LateUpdate), so the arms reach from where the body is now.
    // Fusion moves the other players' head and hands in Render, just before LateUpdate, so this uses last frame's
    // poses: the body and its arms trail the head by one frame, together.
    void Place()
    {
        if (body == null || player.head == null || player.HasStateAuthority) return;
        float dt = Time.deltaTime;
        var eyes = player.head.position;
        // the floor: a hit near the last floor if there is one, else the one about a standing player's height down
        float expect = floorY ?? eyes.y - (standingEyes > 0f ? standingEyes : body.eyeHeight);
        // (the ray goes through a table to the floor below it, and the floor is the hit nearer the last one)
        if (PlayerAvatarRig.FloorBelow(eyes, FloorSearch, expect) is float hit) floorY = hit;

        if (floorY is float floor)
        {
            float h = eyes.y - floor;
            if (!placed || standingEyes <= 0f) standingEyes = h;
            else if (h > standingEyes) standingEyes = Mathf.Lerp(standingEyes, h, 1f - Mathf.Exp(-GrowRate * dt));
            else if (h > standingEyes * StandingShare) standingEyes = Mathf.Lerp(standingEyes, h, 1f - Mathf.Exp(-SettleRate * dt));
        }
        float target = standingEyes > 0f ? Mathf.Clamp(standingEyes / body.eyeHeight, MinScale, MaxScale) : bodyScale;
        bodyScale = placed ? Mathf.Lerp(bodyScale, target, 1f - Mathf.Exp(-ScaleRate * dt)) : target;
        Pose(body, player.head, ref bodyYaw, !placed, dt, bodyScale, floorY, player.leftHand, player.rightHand);
        placed = true;
        if (Time.unscaledTime >= nextHeldCheck) { nextHeldCheck = Time.unscaledTime + 0.25f; CheckHeld(); }
    }

    // A hand holding a shared object keeps to its controller while walking (the object follows the controller);
    // the object is this player's (they hold its state authority) and Held, within reach of that hand; or one of the
    // things their avatar's links say they hold (IHeldThings).
    void CheckHeld()
    {
        bool left = false, right = false;
        if (grabbables == null || Time.unscaledTime >= nextGrabbableScan)
        {
            grabbables = FindObjectsByType<NetworkGrabbable>(FindObjectsSortMode.None);
            nextGrabbableScan = Time.unscaledTime + 3f;
        }
        foreach (var g in grabbables)
        {
            if (g == null || g.Object == null || !g.Object.IsValid || !g.Held || g.Object.StateAuthority != player.Object.StateAuthority) continue;
            Near(g.transform.position, HeldReach, ref left, ref right);
        }
        things.Clear();
        foreach (var t in player.GetComponents<IHeldThings>()) t.AddHeld(things);
        foreach (var p in things) Near(p, ThingReach, ref left, ref right);
        body.leftHolding = left; body.rightHolding = right;
    }

    // Which hand has the thing at p: the nearer one, within reach.
    void Near(Vector3 p, float reach, ref bool left, ref bool right)
    {
        float dl = player.leftHand ? Vector3.Distance(p, player.leftHand.position) : float.MaxValue;
        float dr = player.rightHand ? Vector3.Distance(p, player.rightHand.position) : float.MaxValue;
        if (Mathf.Min(dl, dr) > reach) return;
        if (dl < dr) left = true; else right = true;
    }

    /// <summary>
    /// Stands <paramref name="body"/> under <paramref name="head"/> (the player's eyes), turned toward where they
    /// look: the body follows the head's turn slowly, and quickly once it's more than TurnAfter degrees behind.
    /// With a <paramref name="floorY"/>, the feet stand on it (the Rig crouches for a head lower than standing);
    /// they only leave it when the head is higher than the body can reach standing (a jump, a size still easing in).
    /// The body hangs from the player's neck (EyesAboveNeck below and eyeForward behind the eyes, in the head's own
    /// frame), so looking down or up moves the eyes, not the chest. With both hands given, hands held out in front
    /// turn the chest a share of the way toward them.
    /// </summary>
    public static void Pose(PlayerAvatarRig body, Transform head, ref float bodyYaw, bool snap, float dt, float scale = 1f, float? floorY = null,
                            Transform leftHand = null, Transform rightHand = null)
    {
        var neck = head.position - head.rotation * new Vector3(0f, EyesAboveNeck, body.eyeForward) * scale;
        float headYaw = Yaw(head), wantYaw = headYaw;
        if (leftHand != null && rightHand != null)
        {
            var reach = Vector3.ProjectOnPlane((leftHand.position + rightHand.position) * 0.5f - neck, Vector3.up);
            if (reach.magnitude > 0.2f * scale)
            {
                float off = Mathf.DeltaAngle(headYaw, Quaternion.LookRotation(reach.normalized, Vector3.up).eulerAngles.y);
                if (Mathf.Abs(off) < 90f) wantYaw = headYaw + off * HandsTurnShare;
            }
        }
        if (snap) bodyYaw = wantYaw;
        float delta = Mathf.DeltaAngle(bodyYaw, wantYaw);
        float rate = Mathf.Abs(delta) > TurnAfter ? FastTurn : SlowTurn;
        bodyYaw += delta * (1f - Mathf.Exp(-rate * dt));

        var turn = Quaternion.Euler(0f, bodyYaw, 0f);
        var feet = neck - turn * new Vector3(0f, body.eyeHeight - EyesAboveNeck, 0f) * scale;
        if (floorY is float floor) feet.y = Mathf.Max(floor, feet.y);
        body.transform.SetPositionAndRotation(feet, turn);
        var parent = body.transform.parent;
        body.transform.localScale = Vector3.one * scale / (parent ? Mathf.Max(parent.lossyScale.y, 1e-4f) : 1f);
    }

    static float Yaw(Transform t)
    {
        var f = Vector3.ProjectOnPlane(t.forward, Vector3.up);
        if (f.sqrMagnitude < 0.04f) f = Vector3.ProjectOnPlane(t.up, Vector3.up);   // looking straight up or down
        return Quaternion.LookRotation(f.normalized, Vector3.up).eulerAngles.y;
    }
}
