using UnityEngine;
using UnityEngine.Events;

namespace InnerFrame.CafeTerrace
{
    /// <summary>What the perspective frame is doing. Carried, Warm and Found are all "in a hand".</summary>
    public enum CT_FrameState
    {
        Stowed,    // standing at its rest, not taken yet (or let go and gone back)
        Carried,   // in a hand, too far from the painter's spot for the picture to show
        Warm,      // in a hand, the picture showing: nearer and better turned, stronger
        Found,     // in a hand, standing on the painter's spot and facing his way
        Planted,   // standing in the ground
    }

    /// <summary>
    /// "The Little Window": Vincent's perspective frame. The picture in its opening (the square as the painter's eye
    /// sees it, CT_FrameWindow.shader) grows stronger as the visitor nears the spot the painting was composed from and
    /// turns the frame the way the painter looked. Planting it there is what the scene waits for.
    ///
    /// How near is measured from the visitor's HEAD; which way is measured from the FRAME. Both on the ground: height,
    /// pitch and roll are ignored. Every length is in PLAYER metres (multiplied by the layout's rigScale, given in
    /// Bind), so the numbers mean the same whatever scale the rig has.
    ///
    /// There is no failure and no counter: planting anywhere works, and raises OnPlantedWrong or OnPlantedCorrect.
    /// The starting numbers have not been tuned on a headset.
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
        [Tooltip("The frame within this of the painter's heading, the direction is found.")]
        public float foundYawDegrees = 12f;

        [Header("Feel")]
        [Tooltip("Turned this far off or more, the picture is at its faintest for that distance.")]
        public float yawFalloffDegrees = 60f;
        [Tooltip("How much of the picture stays when the frame is turned away: never nothing, so a visitor on the spot learns to turn.")]
        [Range(0f, 1f)] public float yawFloor = 0.35f;
        [Tooltip("Found is kept until this much further out (player metres) and this much further round (degrees), so it does not flicker at the edge.")]
        public float leaveMargin = 0.05f, leaveYawMargin = 2f;
        [Range(0f, 1f)] public float maxAlpha = 0.9f;
        [Tooltip("How fast the picture's strength follows the score, per second.")]
        public float alphaPerSecond = 3f;

        [Header("Set by CT_FrameSetup")]
        public Renderer overlay;

        [Header("What the scene listens to")]
        public UnityEvent OnFound;            // in a hand: came onto the spot, facing right
        public UnityEvent OnLostFound;        // in a hand: left it again
        public UnityEvent OnPlantedCorrect;   // planted while Found
        public UnityEvent OnPlantedWrong;     // planted anywhere else; it can be pulled out and tried again

        public CT_FrameState State { get; private set; } = CT_FrameState.Stowed;
        /// <summary>0 to 1: how well the visitor's place and the frame's heading match the painter's.</summary>
        public float Score { get; private set; }
        /// <summary>Head to the painter's spot, on the ground, in player metres.</summary>
        public float Distance { get; private set; } = float.PositiveInfinity;
        /// <summary>Between the frame's heading and the painter's, in degrees, 0 to 180.</summary>
        public float YawError { get; private set; } = 180f;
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
            TanId = Shader.PropertyToID("_TanHalfFov"), AspectId = Shader.PropertyToID("_Aspect");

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
        void Listen() { Carry.PlantedAt -= OnPlanted; Carry.PlantedAt += OnPlanted; }

        void OnDisable() => Carry.PlantedAt -= OnPlanted;

        void Update() { if (AutoStep) Step(Time.deltaTime); }

        public void Step(float dt)
        {
            Measure();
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
            // nothing in the opening until the frame has been taken: at its rest it is only a frame
            float want = State == CT_FrameState.Stowed ? 0f : Score * maxAlpha;
            OverlayAlpha = Mathf.MoveTowards(OverlayAlpha, want, Mathf.Max(0f, alphaPerSecond) * dt);
            Show();
        }

        void Measure()
        {
            var head = Head != null ? Head : Camera.main != null ? Camera.main.transform : null;
            if (!Bound || head == null) { Distance = float.PositiveInfinity; YawError = 180f; Score = 0f; WithinTolerance = false; return; }
            Vector3 to = head.position - Target.position; to.y = 0f;
            Distance = to.magnitude / metresToWorld;
            float targetYaw = Target.rotation.eulerAngles.y;
            YawError = Mathf.Abs(Mathf.DeltaAngle(CT_FrameCarry.Yaw(transform.forward, targetYaw + 180f), targetYaw));
            Score = Scoring(Distance, YawError, ghostAppear, ghostHalf, foundRadius, foundYawDegrees, yawFalloffDegrees, yawFloor);
            // a hard test, not a threshold on the score; once found it is kept a little past the edge
            float radius = foundRadius + (WithinTolerance ? leaveMargin : 0f), yaw = foundYawDegrees + (WithinTolerance ? leaveYawMargin : 0f);
            WithinTolerance = Distance <= radius && YawError <= yaw;
        }

        void OnPlanted(Pose _)
        {
            bool held = State == CT_FrameState.Found;   // what the visitor was shown a moment ago decides
            Measure();
            PlantedCorrect = held || WithinTolerance;
            State = CT_FrameState.Planted;
            if (PlantedCorrect) OnPlantedCorrect.Invoke(); else OnPlantedWrong.Invoke();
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
            overlay.SetPropertyBlock(block);
        }
    }
}
