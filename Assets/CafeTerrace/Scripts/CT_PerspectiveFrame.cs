using System;
using UnityEngine;
using UnityEngine.Events;

namespace InnerFrame.CafeTerrace
{
    /// <summary>What the perspective frame is doing. Carried, Warm and Found are all "in a hand"; whether the visitor
    /// is looking through it (the trigger held) is CT_PerspectiveFrame.Looking, beside these.</summary>
    public enum CT_FrameState
    {
        Stowed,    // standing at its rest, not taken yet (or let go where it could not stand, and gone back)
        Carried,   // in a hand, too far from the painter's spot for the picture to show
        Warm,      // in a hand, near enough and turned enough that looking would show the picture
        Found,     // in a hand, standing on the painter's spot and facing his way
        Planted,   // standing in the ground (planted right, from the found place it shows the picture by itself: ViewingPlanted)
    }

    /// <summary>Where a chime comes from: arriving on the found place while looking, or planting the frame there.</summary>
    public enum CT_ChimeKind { Arrival, Plant }

    /// <summary>
    /// "The Little Window": Vincent's perspective frame. The visitor holds the trigger to LOOK through it; only then is
    /// the picture in its opening (the square as the painter's eye sees it, CT_FrameWindow.shader) drawn, as strong as
    /// the score says: nearer the spot the painting was composed from and turned more the way the painter looked,
    /// stronger. On the spot and facing his way (Found) while looking: the picture at full strength, a gold inner edge,
    /// and one chime per arrival. Letting go of the trigger ends the look and raises LookEnded(true), which
    /// Vincent's hints listen to. Planting the frame there is what the scene waits for.
    ///
    /// PLANTED RIGHT (planted while Found, or within the tolerance), nobody holds it, so there is no trigger: the
    /// picture shows by itself, full strength with the gold edge, while the visitor's head is in the found disc and
    /// their face is turned within foundYawDegrees of his heading (ViewingPlanted), fading in and out at
    /// alphaPerSecond. A frame planted WRONG shows nothing, even from the painter's spot: from there the picture would
    /// line up through it wherever it stands, and showing it would tell the visitor, just after Vincent said "not
    /// there", that where it stands does not matter. A right plant chimes once, at the plant; coming back to look
    /// later does not chime.
    ///
    /// ONE CHIME FOR ONE MOMENT: the arrival chime and the plant chime are the same sound. When the plant comes within
    /// SameMomentSeconds of an arrival chime (the trigger held, the visitor arrives and presses A at once: in the same
    /// frame, or the next ones), only one sounds, and it counts as the plant's: the arrival's is not played again
    /// and is counted in ArrivalChimesTakenOver. Further apart, they are two moments and two chimes.
    ///
    /// How near is measured from the visitor's HEAD; which way is measured from the FRAME. Both on the ground: height,
    /// pitch and roll are ignored. Every length is in PLAYER metres (multiplied by the layout's rigScale, given in
    /// Bind), so the numbers mean the same whatever scale the rig has.
    ///
    /// There is no failure and no counter: planting anywhere works, and raises OnPlantedWrong or OnPlantedCorrect.
    /// The starting numbers have not been tuned on a headset.
    ///
    /// POSITION ONLY (2026-12-10, Cici: the heading does not matter, it need not be this exact): Found, and with it a
    /// plant scored right, asks only where the visitor stands: the head within foundRadius of his spot (kept
    /// leaveMargin further once found). The ±foundYawDegrees window was 24 of 360 degrees with nothing in the world
    /// pointing at it. The frame's heading now only shapes how strong the picture is while it is held and looked
    /// through (Score), and the planted view still asks the visitor's FACE to be turned his way (InFoundPlace). A plant
    /// scored right then SETTLES (CT_FrameCarry.SettleTo) over settleSeconds to the found pose, FoundPose: on the ground
    /// FoundAhead in front of his spot along his heading, facing his way, so looking through it always gives the view
    /// the painting was made from. A wrong plant stands at the heading it was held at, as before.
    ///
    /// THE MAGNET (2026-12-10, Cici on a headset: "朝向完全不重要,位置差不多就行,松手之后就到正确的地方"): a plant is right
    /// when the head is within PlantRadius (1 m) of his spot OR the FRAME lands within PlantRadius of the found pose, at any
    /// heading, and the settle is the Bedroom mirror's 0.25 s glide onto the found pose. One mover still: the same
    /// SettleTo. A plant outside both stays where it was put, at the heading it was held at (Fix A).
    /// </summary>
    [RequireComponent(typeof(CT_FrameCarry))]
    public class CT_PerspectiveFrame : MonoBehaviour
    {
        [Header("Tolerances (player metres, degrees)")]
        [Tooltip("Further than this from the painter's spot, the picture does not show.")]
        public float ghostAppear = 5.0f;
        [Tooltip("At this distance the picture is at half strength (when the frame is turned right).")]
        public float ghostHalf = 2.5f;
        [Tooltip("Within this of the painter's spot, on the ground, the place is found. 0.45: the visitor stands beside Vincent, not in him.")]
        public float foundRadius = 0.45f;
        [Tooltip("The frame within this of the painter's heading, the picture is at full strength while held (feel only: since 2026-12-10 the heading decides nothing).")]
        public float foundYawDegrees = 12f;
        [Tooltip("Seconds a right plant takes to glide to the found pose: the Bedroom mirror's glide (MirrorScene.GlideSeconds), so it reads as seating itself. It was 0.7 until 2026-12-10.")]
        public float settleSeconds = 0.25f;
        /// <summary>THE PLANT'S REGION (2026-12-10, Cici: 位置差不多就行): a plant is right when the visitor's head is within
        /// this of his spot, or the frame lands within this of the found pose, player metres on the ground. It was the
        /// head within foundRadius (0.45, serialized in CT_PerspectiveFrame.prefab), which still decides Found while the
        /// frame is held (the picture, the chime). A const, not a field: a new field would only be read from the prefab
        /// once someone saves it, and the prefab is not rebuilt for this.</summary>
        public const float PlantRadius = 1.0f;
        /// <summary>Player metres from his spot to the frame, along his heading, in the found pose (where the frame stands in
        /// front of a visitor's eyes on his spot: the checks' right plants, and the golden ghost).</summary>
        public const float FoundAhead = 0.45f;

        [Header("Feel")]
        [Tooltip("Turned this far off or more, the picture is at its faintest for that distance.")]
        public float yawFalloffDegrees = 60f;
        [Tooltip("How much of the picture stays when the frame is turned away: never nothing, so a visitor on the spot learns to turn.")]
        [Range(0f, 1f)] public float yawFloor = 0.35f;
        [Tooltip("Found is kept until this much further out (player metres) and this much further round (degrees), so it does not flicker at the edge.")]
        public float leaveMargin = 0.05f, leaveYawMargin = 2f;
        [Tooltip("The picture's strength at a score of 1 while not yet Found. Found is always full strength.")]
        [Range(0f, 1f)] public float maxAlpha = 0.9f;
        [Tooltip("How fast the picture's strength follows the score while looking, per second. Letting go of the trigger hides it at once.")]
        public float alphaPerSecond = 3f;
        [Tooltip("The inner edge of the opening, drawn while looking from the found place.")]
        public Color foundEdge = new Color(1f, 0.78f, 0.32f, 1f);

        // Player metres along the opening's normal. The original painting remains the approach cue.
        const float TitleApproach = .18f, TitleReadingDistance = .40f;
        float farthestFrontDistance;

        [Header("Set by CT_FrameSetup")]
        public Renderer overlay;

        [Header("What the scene listens to")]
        public UnityEvent OnFound;            // in a hand: came onto the spot, facing right
        public UnityEvent OnLostFound;        // in a hand: left it again
        public UnityEvent OnPlantedCorrect;   // planted while Found
        public UnityEvent OnPlantedWrong;     // planted anywhere else; it can be pulled out and tried again

        /// <summary>The trigger is held: the visitor is looking through the frame.</summary>
        public event Action LookStarted;
        /// <summary>The look is over. True: the visitor let go of the trigger (Vincent answers with a hint). False: it
        /// ended because the frame was planted or let go.</summary>
        public event Action<bool> LookEnded;
        /// <summary>Once per arrival on the found place, the first moment the visitor is looking from it; and once
        /// when the frame is planted right. Never for the planted view. One sound each; see SameMomentSeconds.</summary>
        public event Action<CT_ChimeKind> Chimed;

        /// <summary>A plant this soon after an arrival chime (seconds of the frame's own clock) is the same moment:
        /// one chime, the plant's. A frame at 72 Hz is 0.014 s; a person pressing "at once" is within about 0.1 s.</summary>
        public const float SameMomentSeconds = 0.1f;

        public CT_FrameState State { get; private set; } = CT_FrameState.Stowed;
        public bool Looking { get; private set; }
        /// <summary>Chimes sounded so far (for the checks).</summary>
        public int ChimeCount { get; private set; }
        /// <summary>Arrival chimes that a plant at the same moment took over (one sound, counted once, as the plant's).</summary>
        public int ArrivalChimesTakenOver { get; private set; }
        /// <summary>What the last chime that sounded stands for.</summary>
        public CT_ChimeKind LastChime { get; private set; }
        /// <summary>0 or 1: the gold inner edge.</summary>
        public float EdgeStrength { get; private set; }
        public float MetresToWorld => metresToWorld;
        /// <summary>Whose position is measured now: Head, or else the main camera.</summary>
        public Transform CurrentHead => Head != null ? Head : Camera.main != null ? Camera.main.transform : null;
        /// <summary>0 to 1: how well the visitor's place and the frame's heading match the painter's.</summary>
        public float Score { get; private set; }
        /// <summary>Head to the painter's spot, on the ground, in player metres.</summary>
        public float Distance { get; private set; } = float.PositiveInfinity;
        /// <summary>Between the frame's heading and the painter's, in degrees, 0 to 180: |TurnBy|.</summary>
        public float YawError { get; private set; } = 180f;
        /// <summary>The turn, in degrees (-180 to 180), that would bring the frame round to the painter's heading.
        /// Positive: clockwise seen from above, which is to the visitor's right whichever way they face.</summary>
        public float TurnBy { get; private set; } = 180f;
        /// <summary>Between the way the visitor's FACE points (on the ground) and the painter's heading, 0 to 180.</summary>
        public float HeadYawError { get; private set; } = 180f;
        /// <summary>Planted RIGHT: the picture shows, no trigger, wherever the visitor is (since 2026-12-10; it also asked for
        /// the head in the found disc facing his way, now LookingThroughPlanted).</summary>
        public bool ViewingPlanted { get; private set; }
        /// <summary>Planted right AND the visitor in the found place facing his way (InFoundPlace): what ViewingPlanted was
        /// until 2026-12-10. Only Vincent's hint reads it (it stays away while they look through the frame).</summary>
        public bool LookingThroughPlanted { get; private set; }
        public bool WithinTolerance { get; private set; }
        public bool PlantedCorrect { get; private set; }
        public float OverlayAlpha { get; private set; }
        public Pose Target { get; private set; }
        public bool Bound { get; private set; }
        /// <summary>Off: whoever owns it calls Step (the checks).</summary>
        public bool AutoStep { get; set; } = true;
        /// <summary>Whose position is measured. Null: the main camera.</summary>
        public Transform Head { get; set; }
        public CT_FrameCarry Carry => carry != null ? carry : carry = GetComponent<CT_FrameCarry>();

        static readonly int AlphaId = Shader.PropertyToID("_Alpha"), RightId = Shader.PropertyToID("_PainterRight"),
            UpId = Shader.PropertyToID("_PainterUp"), ForwardId = Shader.PropertyToID("_PainterForward"),
            TanId = Shader.PropertyToID("_TanHalfFov"), AspectId = Shader.PropertyToID("_Aspect"),
            FoundId = Shader.PropertyToID("_Found"), EdgeColorId = Shader.PropertyToID("_EdgeColor");

        bool chimedThisArrival;
        float clock, lastChimeAt = float.NegativeInfinity;   // the frame's own time (Step's dt), so the checks can drive it
        CT_FrameCarry carry;
        MaterialPropertyBlock block;
        Quaternion viewRotation = Quaternion.identity;
        float viewTan = Mathf.Tan(32.5f * Mathf.Deg2Rad), viewAspect = 0.8f;
        float metresToWorld = 1f;

        /// <summary>The painter's spot and heading (world), and world units per player metre. Called once by the scene.</summary>
        public void Bind(Pose target, float metresToWorld)
        {
            Target = target;
            this.metresToWorld = Mathf.Max(0.0001f, metresToWorld);
            Bound = true;
            Listen();
        }

        /// <summary>The view the picture was rendered from: its rotation in the world, its vertical field of view and
        /// its width / height. The same record of the layout that CT_Shots rendered it from.</summary>
        public void SetView(Quaternion rotation, float verticalFovDegrees, float aspect)
        {
            viewRotation = rotation;
            viewTan = Mathf.Tan(Mathf.Clamp(verticalFovDegrees, 1f, 170f) * 0.5f * Mathf.Deg2Rad);
            viewAspect = Mathf.Max(0.01f, aspect);
            Show();
        }

        /// <summary>
        /// The one score: 0 to 1 from how far the head is from the spot and how far the frame is turned from the
        /// painter's heading. Distance: 0 at ghostAppear and beyond, 0.5 at ghostHalf, 1 at foundRadius and nearer,
        /// straight lines between. Yaw: 1 within foundYawDegrees, falling to yawFloor at yawFalloffDegrees. Multiplied.
        /// </summary>
        public static float Scoring(float distance, float yawError, float ghostAppear, float ghostHalf, float foundRadius,
            float foundYawDegrees, float yawFalloffDegrees, float yawFloor)
        {
            float near;
            if (distance >= ghostAppear) near = 0f;
            else if (distance >= ghostHalf) near = 0.5f * Mathf.InverseLerp(ghostAppear, ghostHalf, distance);
            else if (distance > foundRadius) near = 0.5f + 0.5f * Mathf.InverseLerp(ghostHalf, foundRadius, distance);
            else near = 1f;
            float turned = yawError <= foundYawDegrees ? 1f
                : Mathf.Lerp(1f, yawFloor, Mathf.InverseLerp(foundYawDegrees, Mathf.Max(foundYawDegrees + 0.01f, yawFalloffDegrees), yawError));
            return Mathf.Clamp01(near * turned);
        }

        void OnEnable() { Listen(); Show(); }

        // also from Bind: in edit mode (the checks) OnEnable does not run
        void Listen()
        {
            Unlisten();
            Carry.PlantedAt += OnPlanted;
            Carry.TriggerDown += BeginLook;
            Carry.TriggerUp += ReleaseLook;
        }

        void Unlisten()
        {
            Carry.PlantedAt -= OnPlanted;
            Carry.TriggerDown -= BeginLook;
            Carry.TriggerUp -= ReleaseLook;
        }

        void OnDisable() { EndLook(false); Unlisten(); }

        void Update() { if (AutoStep) Step(Time.deltaTime); }

        /// <summary>The trigger is pressed while the frame is in a hand: start looking.</summary>
        public void BeginLook()
        {
            if (Looking || !Carry.Held || Carry.Planted) return;
            Looking = true;
            LookStarted?.Invoke();
        }

        void ReleaseLook() => EndLook(true);

        /// <summary>Stop looking: the picture goes at once. `released`: the visitor let go of the trigger (then
        /// LookEnded(true), after a fresh measurement, so whoever answers it reads where the visitor is now).</summary>
        public void EndLook(bool released)
        {
            if (!Looking) return;
            Measure();
            Looking = false;
            OverlayAlpha = 0f; EdgeStrength = 0f;
            Show();
            LookEnded?.Invoke(released);
        }

        public void Step(float dt)
        {
            clock += Mathf.Max(0f, dt);
            Measure();
            if (Looking && (!Carry.Held || Carry.Planted)) EndLook(false);
            var next = Carry.Planted ? CT_FrameState.Planted
                : !Carry.Held ? CT_FrameState.Stowed
                : WithinTolerance ? CT_FrameState.Found
                : Score > 0f ? CT_FrameState.Warm : CT_FrameState.Carried;
            if (next != State)
            {
                var was = State;
                State = next;
                if (next == CT_FrameState.Found) OnFound.Invoke();
                else if (was == CT_FrameState.Found && next != CT_FrameState.Planted) OnLostFound.Invoke();
            }
            // any time away from the found place ends the arrival, however the state left Found (planting sets it directly)
            if (State != CT_FrameState.Found) chimedThisArrival = false;
            // planted right: the picture from the found place, without the trigger (nobody holds the frame). No chime
            // here: a right plant chimed when it was made (OnPlanted)
            // 2026-12-10 (Cici): planted right, the frame has snapped onto the found pose, so the picture shows at once and
            // stays, wherever the visitor stands or faces. It was "and the visitor in the found place, facing his way"
            // (InFoundPlace), which is now only LookingThroughPlanted, for Vincent's hint (CT_FrameQuest.KeepVincentsHint)
            ViewingPlanted = State == CT_FrameState.Planted && PlantedCorrect;
            LookingThroughPlanted = ViewingPlanted && InFoundPlace(LookingThroughPlanted);
            bool foundAndLooking = Looking && State == CT_FrameState.Found;
            // one chime per arrival: entering the place while looking, or starting to look once there, whichever is first
            if (foundAndLooking && !chimedThisArrival)
            {
                chimedThisArrival = true;
                Ring(CT_ChimeKind.Arrival);
            }
            // nothing in the opening unless the visitor is looking through it, or it is planted and they are on the spot
            bool planted = State == CT_FrameState.Planted;
            // found while looking: as strong as the frame's heading allows (the score's turn part, 1 when it faces his way),
            // so a frame held the other way round on his spot does not show the whole picture in an opening that cannot
            // frame it. Found itself, the gold edge and the chime ask only where the visitor stands
            float turned = Scoring(0f, YawError, ghostAppear, ghostHalf, foundRadius, foundYawDegrees, yawFalloffDegrees, yawFloor);
            float want = ViewingPlanted ? 1f : foundAndLooking ? turned : Looking ? Score * maxAlpha : 0f;
            OverlayAlpha = Looking || planted ? Mathf.MoveTowards(OverlayAlpha, want, Mathf.Max(0f, alphaPerSecond) * dt) : 0f;
            EdgeStrength = foundAndLooking ? 1f : planted ? OverlayAlpha : 0f;   // planted: the edge fades with the picture
            Show();

            if (!arrivalTitleShown)
            {
                // Give the visitor a moment with the fully resolved picture before adding its title.
                bool closeEnough = false;
                if (Carry.Planted && PlantedCorrect && CurrentHead && overlay)
                {
                    float depth = FrontDistance();
                    farthestFrontDistance = Mathf.Max(farthestFrontDistance, depth);
                    closeEnough = depth > 0f && depth <= TitleReadingDistance
                        && farthestFrontDistance - depth >= TitleApproach;
                }
                pictureHold = closeEnough && PictureInView() ? pictureHold + Mathf.Max(dt, 0f) : 0f;
                if (pictureHold >= .65f && PaintingArrivalTitle.TryShow("CafeTerraceArrivalTitle", CurrentHead, overlay))
                {
                    arrivalTitleShown = true;
                    frameTitle = overlay.GetComponentInChildren<PaintingArrivalTitle>();
                }
            }
            else if (frameTitle && frameTitle.isActiveAndEnabled && !PictureInView())
            {
                Destroy(frameTitle.gameObject);
                frameTitle = null;
            }
        }

        PaintingArrivalTitle frameTitle;
        bool arrivalTitleShown;
        float pictureHold;

        float FrontDistance()
        {
            Vector3 forward = Vector3.ProjectOnPlane(overlay.transform.forward, Vector3.up).normalized;
            return Vector3.Dot(overlay.transform.position - CurrentHead.position, forward) / metresToWorld;
        }

        bool PictureInView()
        {
            if (!ViewingPlanted || OverlayAlpha < .999f || !overlay || !overlay.gameObject.activeInHierarchy || !overlay.enabled) return false;
            var camera = Camera.main;
            if (!camera || !overlay.sharedMaterial || !overlay.sharedMaterial.GetTexture("_BaseMap")) return false;
            var center = overlay.bounds.center;
            var ray = center - camera.transform.position;
            if (Vector3.Dot(ray, overlay.transform.forward) <= 0f) return false;
            Vector3 screen = camera.WorldToViewportPoint(center);
            if (screen.z <= camera.nearClipPlane || screen.x < .1f || screen.x > .9f || screen.y < .1f || screen.y > .9f) return false;
            // Same projection as CT_FrameWindow: the sightline through the opening must hit the picture.
            var painterRay = Quaternion.Inverse(viewRotation) * ray;
            float halfHeight = painterRay.z * viewTan;
            return Mathf.Abs(painterRay.y) < halfHeight * .9f && Mathf.Abs(painterRay.x) < halfHeight * viewAspect * .9f;
        }

        void Measure()
        {
            var head = CurrentHead;
            if (!Bound || head == null) { Distance = float.PositiveInfinity; YawError = TurnBy = HeadYawError = 180f; Score = 0f; WithinTolerance = false; return; }
            Vector3 to = head.position - Target.position; to.y = 0f;
            Distance = to.magnitude / metresToWorld;
            float targetYaw = Target.rotation.eulerAngles.y;
            TurnBy = Mathf.DeltaAngle(CT_FrameCarry.Yaw(transform.forward, targetYaw + 180f), targetYaw);
            YawError = Mathf.Abs(TurnBy);
            HeadYawError = Mathf.Abs(Mathf.DeltaAngle(CT_FrameHints.HeadYaw(head), targetYaw));
            Score = Scoring(Distance, YawError, ghostAppear, ghostHalf, foundRadius, foundYawDegrees, yawFalloffDegrees, yawFloor);
            // a hard test, not a threshold on the score; once found it is kept a little past the edge. Where the visitor
            // stands only: the frame's heading is not asked (see the class summary)
            float radius = foundRadius + (WithinTolerance ? leaveMargin : 0f);
            WithinTolerance = Distance <= radius;
        }

        /// <summary>The visitor's head in the found disc and their face turned his way (the planted view). Once in,
        /// kept a little past the edge, like Found, so it does not flicker.</summary>
        bool InFoundPlace(bool keep) =>
            Distance <= foundRadius + (keep ? leaveMargin : 0f) && HeadYawError <= foundYawDegrees + (keep ? leaveYawMargin : 0f);

        void OnPlanted(Pose plantedAt)
        {
            bool held = State == CT_FrameState.Found;   // what the visitor was shown a moment ago decides
            float shown = OverlayAlpha;
            EndLook(false);
            Measure();
            // THE MAGNET (2026-12-10, Cici: "一定范围都能上去"): the frame put down near the found pose is right too,
            // wherever the visitor's head is. The settle below then glides it onto the found pose
            bool hasFound = FoundPose(out var settled);
            PlantedNearFoundPose = hasFound && FlatMetres(plantedAt.position - settled.position) <= PlantRadius;
            PlantedCorrect = held || WithinTolerance || Distance <= PlantRadius || PlantedNearFoundPose;
            farthestFrontDistance = CurrentHead && overlay ? FrontDistance() : 0f;
            pictureHold = 0f;
            State = CT_FrameState.Planted;
            ViewingPlanted = PlantedCorrect;   // unconditional since 2026-12-10: see Step
            LookingThroughPlanted = PlantedCorrect && InFoundPlace(false);
            // planted right: the whole picture at once, no fade in (and no blink off and back from a look)
            if (ViewingPlanted) { OverlayAlpha = 1f; EdgeStrength = 1f; Show(); }
            if (PlantedCorrect)
            {
                Ring(CT_ChimeKind.Plant);   // the one chime for the planted frame
                if (hasFound) Carry.SettleTo(settled, settleSeconds, Target.position);
                OnPlantedCorrect.Invoke();
            }
            else OnPlantedWrong.Invoke();
        }

        /// <summary>The last plant stood within PlantRadius of the found pose (the magnet), whatever its score said otherwise.</summary>
        public bool PlantedNearFoundPose { get; private set; }

        float FlatMetres(Vector3 v) => new Vector2(v.x, v.z).magnitude / metresToWorld;

        /// <summary>The found pose: the frame upright on the ground FoundAhead in front of his spot along his heading, facing
        /// his way (CT_FrameCarry.StandPose). False before Bind, or with no ground there.</summary>
        public bool FoundPose(out Pose pose)
        {
            pose = default;
            if (!Bound || Carry == null) return false;
            float yaw = Target.rotation.eulerAngles.y;
            return Carry.StandPose(Target.position + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * FoundAhead * metresToWorld, yaw, out pose);
        }

        /// <summary>One chime, unless it is a plant at the same moment as an arrival chime: that one is already
        /// sounding (the same sound), so it becomes the plant's, and no second one starts on top of it.</summary>
        void Ring(CT_ChimeKind kind)
        {
            if (kind == CT_ChimeKind.Plant && LastChime == CT_ChimeKind.Arrival && ChimeCount > 0 && clock - lastChimeAt <= SameMomentSeconds)
            {
                ArrivalChimesTakenOver++;
                LastChime = CT_ChimeKind.Plant;
                lastChimeAt = clock;
                return;
            }
            ChimeCount++;
            LastChime = kind;
            lastChimeAt = clock;
            Chimed?.Invoke(kind);
        }

        void Show()
        {
            if (overlay == null) return;
            bool visible = OverlayAlpha > 0.002f && overlay.sharedMaterial != null;
            if (overlay.enabled != visible) overlay.enabled = visible;
            if (!visible) return;
            block ??= new MaterialPropertyBlock();
            overlay.GetPropertyBlock(block);
            block.SetFloat(AlphaId, OverlayAlpha);
            block.SetVector(RightId, viewRotation * Vector3.right);
            block.SetVector(UpId, viewRotation * Vector3.up);
            block.SetVector(ForwardId, viewRotation * Vector3.forward);
            block.SetFloat(TanId, viewTan);
            block.SetFloat(AspectId, viewAspect);
            block.SetFloat(FoundId, EdgeStrength);
            block.SetColor(EdgeColorId, foundEdge);
            overlay.SetPropertyBlock(block);
        }
    }
}
