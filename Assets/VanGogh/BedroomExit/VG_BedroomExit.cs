using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using InnerFrame.PaintedBedroom;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// The way on from The Bedroom (Cici, 2026-11-17), on Vincent's shared exit (VG_ExitFlow): AskAfter seconds after the
/// portrait is done and his lines have ended, he asks (the line "follow", mirror_lines.txt); the card is picked with
/// XRI's controller rays, as on the player menu. Follow: he tips his palette up against his chest (VG_Hands) and walks
/// round Chair_Front to Door_Left, the light-blue door by the window (the gap between the wall and the chair is narrower
/// than he is); he turns to its handle and reaches it with his right hand, and the real door swings into its niche. It is
/// opened through its own networked path, as a grab or the room's reset moves it: NetworkGrabbable.WhenOwned asks for its
/// state authority and the door moves once this headset has it, so its pose goes to everyone (the others see it open).
/// The niche's back (Door_Frames_12) is hidden on each headset where he goes through, so the stairs (Resources/VG_Stairs: a landing and
/// four steps, only drawn: no colliders, no teleport) can go deeper than the niche; he walks in and up as the gold rises.
/// With other players in the room they all see this walk (BedroomLink): one headset leads him, the others' keep up.
/// The door stays open for everyone, so another player's Vincent may find it open: the shut door's pose is kept in its
/// frames' space (Door_Frames, which never move) from when the room loads, and an open door is not reached for or swung.
/// His way and the stairs are in the shut door's space (the stairs' is it turned half round: their +x goes in), so they
/// follow the room's runtime scale (PaintedBedroomPhysicsApplier, 0.889). Added by VanGoghSpawner; Update steps it (the
/// checks do).
/// </summary>
public class VG_BedroomExit : MonoBehaviour
{
    public const string LineId = "follow", Scene = "PaintedBedroom", DoorName = "Door_Left", KnobName = "Door_Left_04", NicheBack = "Door_Frames_12", Frames = "Door_Frames";
    /// <summary>Door_Left's hinge in its own space: the niche side of its edge by the window (measured 2026-11-17).</summary>
    public static readonly Vector3 Hinge = new Vector3(-0.045f, 0f, 0.394f);
    public const float OpenDeg = 90f;   // into the niche, flat against its side by the window
    /// <summary>The stairs in their space (VG_StairsSetup builds them from these): the doorway's line, the first riser,
    /// each tread and rise, the back wall, the ceiling; the sides (z) just inside the niche's.</summary>
    public const float Doorway = 0.06f, FirstRiser = 0.55f, Tread = 0.25f, Rise = 0.16f, Back = 1.85f, Ceiling = 2.745f;
    public const int Steps = 4;
    public static readonly Vector2 Sides = new Vector2(-0.405f, 0.405f);
    /// <summary>His way to the door in the door's space (x z, +x into the room): east from his easel, north past the chair's
    /// far side, short of the washstand and Chair_Back, then across to his place before the door, through the 0.43 m
    /// between Chair_Front's back corner and the Washstand's front legs; then in the stairs' space: the doorway, the
    /// landing, the middle of the first and second steps, midway between the doorway's casing and the open door
    /// (2026-11-17, at his 1.70 m: no part of him in the furniture or within 1 cm of a wall or door; his left thigh and toe
    /// pass within 1 cm of Chair_Front's corner and leg, VG_BedroomExitCheck).</summary>
    public static readonly Vector2[] ToTheDoor = { new Vector2(1.408f, -1.187f), new Vector2(1.408f, -0.220f), new Vector2(1.127f, -0.079f), new Vector2(0.373f, -0.096f) };
    public static readonly Vector2[] Inside = { new Vector2(0.05f, 0.023f), new Vector2(0.35f, 0.023f), new Vector2(0.675f, 0.023f), new Vector2(0.925f, 0.023f) };
    public const float Stride = 1.5f;   // the Walking clip's ground speed at his own size (SN_Layout.exitWalkStride)
    const float TurnDegPerSecond = 480f;   // he turns quickly at the corners: his long strides sweep wide while he turns
    const float HaltWithin = 0.2f;   // metres before his place at the door his walk starts easing into standing: his walk clip
                                     // plays on for its 0.25 s blend after he stops, and its last stride would reach the shut door
    /// <summary>A piece the visitor has moved (further than Moved, or turned more than Turned degrees) and left within
    /// Corridor of his way's line glides back to where the room had it while he tips his palette up (CarrySeconds), before
    /// his first step: he walks his way without looking (VG_Lead), so he would walk through it. His way passes 0.16 m from
    /// the Washstand's box and 0.25 m from Chair_Front's where they stand, so Corridor takes in a piece moved only a little.
    /// Moved and Turned are more than the chairs settle by themselves as the room loads (Chair_Back rises 2.7 cm and leans
    /// 5.5 degrees against the wall, measured in Play 2026-12-08); a chair tipped over is turned far more.</summary>
    public const float Corridor = 0.45f, Moved = 0.05f, Turned = 15f;
    public const float AskAfter = 3f, CarrySeconds = 0.5f, ReachSeconds = 0.5f, SwingSeconds = 1.2f, LetGoAt = 0.35f, InAfter = 0.8f;

    public VG_ExitFlow flow;
    public VG_Lead lead;
    public VG_Hands hands;
    public MirrorScene mirror;
    public Transform door, stairs;
    /// <summary>The one collider he has: the capsule on VG_Vincent's root (VanGoghAssetSetup), where he stands by his easel.</summary>
    public CapsuleCollider capsule;
    public bool autoStep = true;   // off: the checks step it
    /// <summary>0: to the door, 1: the reach, 2: the door opens (once this headset owns it), 3: in and up.</summary>
    public int Phase { get; private set; }
    public float DoorAngle { get; private set; }
    /// <summary>This headset owns the door (NetworkGrabbable.WhenOwned ran), so it may move it.</summary>
    public bool Owned { get; private set; }
    /// <summary>Asks for the door, then runs its argument once this headset may move it (the door's NetworkGrabbable.WhenOwned;
    /// the checks hold it back).</summary>
    public System.Action<System.Action> AskForDoor;
    Transform frames;
    Pose shut, closed;
    Matrix4x4 doorSpace, stairsSpace;
    float t, angleFrom;
    bool reached;   // he reached for the handle (not when the door was found open)
    Vector3[] way;
    (PaintedBedroomMovable piece, Pose home)[] furniture = new (PaintedBedroomMovable, Pose)[0];   // as loaded, in the frames' space
    class Returning
    {
        public Transform piece; public Rigidbody body; public XRGrabInteractable grab; public NetworkGrabbable shared; public Pose from, to; public float u; public bool owned;
        /// <summary>In a hand: this headset's (XRI), or another player's (NetworkGrabbable.Held, which its owner writes
        /// and everyone reads; only while the object is in a network session).</summary>
        public bool InAHand => (grab != null && grab.isSelected) || (shared != null && shared.Object != null && shared.Object.IsValid && shared.Held);
    }
    readonly List<Returning> returning = new List<Returning>();
    /// <summary>The pieces sent back out of his way when he set off, and whether one is still on its way back (for the checks).</summary>
    public readonly List<string> PutBack = new List<string>();
    public bool Clearing => returning.Any(r => r.owned && r.u < 1f && r.piece != null);
    bool started;   // the palette tipped up and turned to his way on the spot, he walks

    public static VG_BedroomExit Build(GameObject vincent)
    {
        var door = GameObject.Find(DoorName);
        var anim = vincent.GetComponentInChildren<Animator>();
        if (door == null || anim == null) { Debug.LogWarning("[VanGogh] No Door_Left or no animated Vincent: no way on from The Bedroom."); return null; }
        var exit = vincent.AddComponent<VG_BedroomExit>();
        exit.door = door.transform;
        exit.frames = GameObject.Find(Frames)?.transform;   // the room as loaded: the door is shut (its network state comes later)
        if (exit.frames != null) exit.shut = new Pose(exit.frames.InverseTransformPoint(door.transform.position), Quaternion.Inverse(exit.frames.rotation) * door.transform.rotation);
        // the room's movables where they stand as loaded (not its doors, nor the mirror: MirrorScene moves that one)
        if (exit.frames != null)
            exit.furniture = FindObjectsByType<PaintedBedroomMovable>(FindObjectsSortMode.None)
                .Where(m => !m.name.StartsWith("Door_") && m.name != "Mirror")
                .Select(m => (m, new Pose(exit.frames.InverseTransformPoint(m.transform.position), Quaternion.Inverse(exit.frames.rotation) * m.transform.rotation))).ToArray();
        var shared = door.GetComponent<NetworkGrabbable>();
        exit.AskForDoor = granted => { if (shared != null) shared.WhenOwned(granted); else granted(); };
        exit.mirror = vincent.GetComponent<MirrorScene>();
        exit.capsule = vincent.GetComponent<CapsuleCollider>();
        exit.hands = anim.GetComponent<VG_Hands>();
        var lead = exit.lead = vincent.AddComponent<VG_Lead>();
        lead.animator = anim;
        lead.body = anim.transform.parent;   // his Figure: all of him, without the easel
        lead.speed = Stride * anim.transform.lossyScale.x;
        lead.turnDegPerSecond = TurnDegPerSecond;
        lead.GroundHeight = exit.Height;
        var talker = vincent.GetComponent<SpeechToProxy>();
        var f = exit.flow = vincent.AddComponent<VG_ExitFlow>();
        lead.Visitor = () => f.View != null ? f.View : (Camera.main != null ? Camera.main.transform : null);
        var order = VG_StoryOrder.Load();
        f.next = (order != null ? order.NextReady(Scene) : null) ?? PaintingNames.Gallery;
        f.askAfter = AskAfter;
        f.goldAfter = float.PositiveInfinity;   // actual stair progress, never a deadline for a slow visitor or pending door authority
        f.Over = () => exit.mirror.PortraitDone && !talker.IsBusy;
        f.Ask = () =>
        {
            var line = exit.mirror.lines.FirstOrDefault(l => l.id == LineId);
            var ui = vincent.GetComponentInChildren<VG_DialogueUI>(true);   // the dialogue box his caption made
            f.card = VG_ChoiceCard.Make(vincent.transform, ui, "Vincent", line.text ?? "", VG_ExitFlow.Follow, VG_ExitFlow.Back);
            f.card.Picked += f.Pick;
            if (line.clip == null) return false;
            exit.mirror.SayLine(LineId);
            return true;
        };
        f.Saying = () => talker.IsBusy;
        f.SetOff = exit.SetOff;
        f.Walk = exit.Walk;
        f.CanContinueWalk = lead.CanContinueWithVisitor;
        f.Stop = lead.Hold;
        f.ShowVincent = shown => { foreach (var r in lead.body.GetComponentsInChildren<Renderer>()) r.enabled = shown; };
        f.Focus = () => exit.Phase > 0 ? exit.InStairs(Back - 0.3f, Rise * Steps + 1f, 0f) : (Vector3?)null;   // the top of the stairs
        return exit;
    }

    void Update()
    {
        if (!autoStep) return;
        flow.Step(Time.deltaTime);
        StepRoomWalk(Time.deltaTime);
    }

    // ------------------------------------------------------------------- his walk, shared with the room (BedroomLink)

    const float MaxRoomPace = 1.2f, CatchUp = 1.5f;   // metres a second; and that much faster per metre behind
    bool setOff, borrowedDoor, roomWalking;
    float roomWalked, roomSpeed;
    int roomPhase;

    /// <summary>He has set off here, for whoever asked, and how far he has come (BedroomLink sends them).</summary>
    public bool VincentLeft => setOff;
    public float VincentWalked => lead.Walked;
    /// <summary>This headset's player follows him.</summary>
    public bool Leading => flow.Now == VG_ExitFlow.Beat.Walking || flow.Now == VG_ExitFlow.Beat.Gold;
    /// <summary>He has set off in the room and this headset isn't the one that leads him: here he keeps up with theirs, and
    /// leaves the door and the furniture to it.</summary>
    public bool Watching { get; private set; }

    /// <summary>His walk in the room (BedroomLink, every frame): whether he has set off, whether this headset leads him, how
    /// far the leading one has brought him (metres, speed, Phase). The gold and the way on stay with whoever chose them.</summary>
    public void ShareRoom(bool walking, bool leadHere, float walked, float speed, int phase)
    {
        roomWalking = walking;
        Watching = walking && !leadHere;
        roomWalked = walked; roomSpeed = speed; roomPhase = phase;
        lead.Pace = Watching ? RoomPace : (System.Func<float>)null;
    }

    float RoomPace()
    {
        if (roomPhase > Phase) return MaxRoomPace;   // theirs is already past this leg
        float gap = roomWalked - lead.Walked;
        if (gap < -0.05f) return 0f;
        float pace = roomSpeed + gap * CatchUp;
        return pace < 0.05f ? 0f : Mathf.Min(pace, MaxRoomPace);
    }

    /// <summary>Another player followed him: he goes to the door here as well, and up the stairs, and waits there.</summary>
    void StepRoomWalk(float dt)
    {
        if (!roomWalking || Leading || door == null) return;   // the flow steps him while this player follows him
        if (!setOff)
        {
            var talker = GetComponent<SpeechToProxy>();
            if (talker != null && talker.IsBusy) return;   // he finishes talking first
            SetOff();
        }
        Walk(dt);
    }

    /// <summary>A point in the stairs' space (the closed door's, turned half round), in the world.</summary>
    public Vector3 InStairs(float x, float y, float z) => stairsSpace.MultiplyPoint3x4(new Vector3(x, y, z));

    /// <summary>The floor, or up the steps (a ramp through each tread's middle), in the stairwell.</summary>
    public float Height(float x, float z)
    {
        var q = stairsSpace.inverse.MultiplyPoint3x4(new Vector3(x, closed.position.y, z));
        float up = q.z >= Sides.x && q.z <= Sides.y ? Mathf.Clamp((q.x - FirstRiser + Tread / 2f) / Tread, 0f, Steps) : 0f;
        return closed.position.y + stairsSpace.lossyScale.y * Rise * up;
    }

    void SetOff()
    {
        if (setOff || door == null) return;   // Follow again after a scene change that didn't happen: he goes on from where he is
        setOff = true;
        var alive = GetComponent<VincentAlive>();   // his turning and breathing would fight the walk
        if (alive != null) alive.enabled = false;
        // His capsule is on VG_Vincent's root ("nobody lands inside him"), which stays by the easel while his Figure
        // walks: off, or the place he left blocks the visitor and held props. Not put back on: he never returns to the
        // easel (a walk held by the menu, a slow visitor or the door's authority leaves him on his way; after a scene
        // change that didn't happen he goes on from where he is), and a visitor who comes back to the room gets a new
        // VG_Vincent from the prefab, its capsule on.
        if (capsule != null) capsule.enabled = false;
        lead.body.localRotation = Quaternion.identity;
        lead.body.localScale = Vector3.one;
        closed = frames != null ? new Pose(frames.TransformPoint(shut.position), frames.rotation * shut.rotation) : new Pose(door.position, door.rotation);   // now: the room is scaled
        doorSpace = Matrix4x4.TRS(closed.position, closed.rotation, door.lossyScale);
        stairsSpace = doorSpace * Matrix4x4.Rotate(Quaternion.Euler(0f, 180f, 0f));
        way = ToTheDoor.Select(p => doorSpace.MultiplyPoint3x4(new Vector3(p.x, 0f, p.y))).ToArray();
        if (!Watching) ClearTheWay();   // theirs does, and its pieces' poses come to everyone
    }

    /// <summary>Sends back the pieces the visitor moved into his way (see Corridor); Glide moves them. Not one in a hand,
    /// this headset's or another player's: asking for it would take it out of their hand (NetworkGrabbable: the previous
    /// holder lets go). Through the piece's own networked path, as the door: it moves once this headset owns it.</summary>
    void ClearTheWay()
    {
        var line = new List<Vector3> { lead.body.position };
        line.AddRange(way);
        line.AddRange(Inside.Select(p => InStairs(p.x, 0f, p.y)));
        float scale = door.lossyScale.x;
        foreach (var (piece, home) in furniture)
        {
            if (piece == null || !piece.liftable) continue;
            var r = new Returning { piece = piece.transform, body = piece.GetComponent<Rigidbody>(), grab = piece.GetComponent<XRGrabInteractable>(), shared = piece.GetComponent<NetworkGrabbable>() };
            r.to = new Pose(frames.TransformPoint(home.position), frames.rotation * home.rotation);
            if ((r.piece.position - r.to.position).magnitude < Moved * scale && Quaternion.Angle(r.piece.rotation, r.to.rotation) < Turned) continue;
            if (r.InAHand) continue;
            if (!piece.GetComponentsInChildren<Collider>().Any(c => !c.isTrigger && Near(c.bounds, line, Corridor * scale))) continue;
            System.Action granted = () => { if (r.piece == null) return; r.from = new Pose(r.piece.position, r.piece.rotation); r.owned = true; };
            if (r.shared != null) r.shared.WhenOwned(granted); else granted();
            returning.Add(r);
            PutBack.Add(piece.name);
            Debug.Log($"[VanGogh] {piece.name} was in Vincent's way to the door: it goes back where the room had it");
        }
    }

    /// <summary>One step of the pieces on their way back: over CarrySeconds each, eased, the Transform and the Rigidbody
    /// together (its interpolation would otherwise put the Transform back). One a player takes hold of is left to them.</summary>
    void Glide(float dt)
    {
        foreach (var r in returning)
        {
            if (!r.owned || r.u >= 1f || r.piece == null) continue;
            // taken up, or taken over (another player's grab asks for it before their Held reaches us): theirs now
            if (r.InAHand || (r.shared != null && r.shared.Object != null && r.shared.Object.IsValid && !r.shared.HasStateAuthority)) { r.u = 1f; continue; }
            r.u = Mathf.Clamp01(r.u + dt / CarrySeconds);
            float s = Mathf.SmoothStep(0f, 1f, r.u);
            var at = new Pose(Vector3.Lerp(r.from.position, r.to.position, s), Quaternion.Slerp(r.from.rotation, r.to.rotation, s));
            r.piece.SetPositionAndRotation(at.position, at.rotation);
            if (r.body == null) continue;
            r.body.position = at.position; r.body.rotation = at.rotation;
            if (!r.body.isKinematic) { r.body.linearVelocity = Vector3.zero; r.body.angularVelocity = Vector3.zero; }
        }
    }

    /// <summary>Whether the box comes within `reach` of the line, seen from above (every 5 cm of it).</summary>
    static bool Near(Bounds b, List<Vector3> line, float reach)
    {
        for (int i = 0; i + 1 < line.Count; i++)
        {
            int n = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(line[i], line[i + 1]) / 0.05f));
            for (int k = 0; k <= n; k++)
            {
                var p = Vector3.Lerp(line[i], line[i + 1], (float)k / n);
                float dx = Mathf.Max(0f, Mathf.Abs(p.x - b.center.x) - b.extents.x), dz = Mathf.Max(0f, Mathf.Abs(p.z - b.center.z) - b.extents.z);
                if (dx * dx + dz * dz < reach * reach) return true;
            }
        }
        return false;
    }

    bool Walk(float dt)
    {
        if (door == null) { lead.Step(dt); return true; }   // the room's network session ended and took its door: into the gold
        t += dt;
        Glide(dt);
        if (hands != null) hands.carry = Mathf.Clamp01(hands.carry + dt / CarrySeconds);
        var knob = door.Find(KnobName).GetComponent<Renderer>().bounds.center;
        if (Phase == 0)
        {
            if (!started)   // first, on the spot by his easel: the palette up against his chest, a turn to his way
            {
                Face(way[0] - lead.body.position, dt);
                if ((hands != null && hands.carry < 1f) || Clearing) return false;   // nor before his way is clear
                lead.Begin(way);
                started = true;
            }
            lead.Step(dt);
            if (lead.Remaining < HaltWithin && lead.animator != null) lead.animator.SetBool("Walking", false);   // he comes to a halt
            if (lead.State == VG_LeadState.Arrived) Next();
            return false;
        }
        if (Phase == 1)   // he turns to the handle and reaches it (not if another player's Vincent has opened the door)
        {
            if (Angle() > 30f) { Open(); Next(); return false; }
            Face(knob - lead.body.position, dt);
            Reach(knob, Mathf.Clamp01(t / ReachSeconds));
            reached = true;
            if (t >= ReachSeconds && !Watching) { Open(); Next(); }   // theirs opens it
            return false;
        }
        if (borrowedDoor && !Watching)   // whoever led him left: the door, if they hadn't got it open, is this headset's to open
        {
            borrowedDoor = reached = false;
            if (Angle() < OpenDeg - 0.5f) { Owned = false; AskForDoor(() => { Owned = true; angleFrom = Angle(); }); }
        }
        if (!Owned) { t = 0f; Reach(knob, reached ? 1f : 0f); return false; }   // his hand on the handle until the door is this headset's
        if (t <= SwingSeconds + dt && angleFrom < OpenDeg - 0.5f) Swing(Mathf.Lerp(angleFrom, OpenDeg, Mathf.SmoothStep(0f, 1f, t / SwingSeconds)));   // his hand goes with it, then lets go
        Reach(door.Find(KnobName).GetComponent<Renderer>().bounds.center, reached ? 1f - Mathf.Clamp01((t - LetGoAt) / 0.3f) : 0f);
        if (Phase == 2)
        {
            if (t >= InAfter) { lead.Begin(Inside.Select(p => InStairs(p.x, 0f, p.y)).ToArray()); Phase = 3; }
            return false;
        }
        lead.Step(dt);
        // Use his paced travel, not the original clip's stride: otherwise a slower visitor starts the gold before
        // he has crossed the doorway, and it is already full while he is still on the landing.
        return lead.Remaining <= lead.CurrentSpeed * flow.goldRise;
    }

    void Next() { Phase++; t = 0f; }

    /// <summary>How far the door is open, in degrees from shut.</summary>
    public float Angle() => Vector3.SignedAngle(closed.rotation * Vector3.forward, door.rotation * Vector3.forward, Vector3.up);

    void Reach(Vector3 at, float weight)
    {
        if (hands == null) return;
        hands.target = at;
        hands.weight = weight;
    }

    void Face(Vector3 to, float dt)
    {
        to.y = 0f;
        lead.body.rotation = Quaternion.RotateTowards(lead.body.rotation, Quaternion.LookRotation(to), lead.turnDegPerSecond * dt);
    }

    /// <summary>The door at `angle` degrees into the niche, about its hinge: the Transform and its kinematic Rigidbody
    /// (whose interpolation would otherwise put the Transform back), as NetworkGrabbable's owner moves it.</summary>
    void Swing(float angle)
    {
        DoorAngle = angle;
        var turn = Quaternion.AngleAxis(angle, Vector3.up);
        var hinge = closed.position + closed.rotation * Vector3.Scale(door.lossyScale, Hinge);
        var at = new Pose(hinge + turn * (closed.position - hinge), turn * closed.rotation);
        door.SetPositionAndRotation(at.position, at.rotation);
        var body = door.GetComponent<Rigidbody>();
        if (body != null) { body.position = at.position; body.rotation = at.rotation; }
    }

    /// <summary>Asks for the door through its networked path; on this headset the niche's back is hidden and the stairs
    /// appear behind the door.</summary>
    void Open()
    {
        if (Watching) { Owned = borrowedDoor = true; angleFrom = OpenDeg; }   // another headset is opening it
        else if (Angle() >= OpenDeg - 0.5f) { Owned = true; angleFrom = Angle(); }   // open already: nothing to ask for or swing
        else AskForDoor(() => { Owned = true; angleFrom = Angle(); });
        var back = GameObject.Find(NicheBack);
        if (back != null) back.GetComponent<Renderer>().enabled = false;
        var prefab = Resources.Load<GameObject>("VG_Stairs");
        if (prefab != null)
        {
            stairs = Instantiate(prefab, stairsSpace.GetPosition(), stairsSpace.rotation).transform;
            stairs.localScale = door.lossyScale;
        }
        Debug.Log($"[VanGogh] Door_Left asked for (state authority) and opens; the stairs {(stairs != null ? "shown" : "MISSING")}");
    }
}
