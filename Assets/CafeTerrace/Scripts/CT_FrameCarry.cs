using System;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

namespace InnerFrame.CafeTerrace
{
    /// <summary>
    /// Carrying and planting the perspective frame ("The Little Window"). The grip picks it up (XRI's
    /// XRGrabInteractable, set up as the Bedroom's kinematic movables). While it is held:
    ///   - the TRIGGER, held, is looking through it: TriggerDown / TriggerUp, which CT_PerspectiveFrame turns into the
    ///     picture and Vincent's hints. It arrives as XRI's `activated` / `deactivated` events, which only the hand that
    ///     holds the object sends.
    ///   - Letting go of the grip plants it where it is: it stands upright with its spikes on the ground under it,
    ///     facing the way it was held, and CT_PerspectiveFrame scores it exactly as an A plant (OnPlanted). It is
    ///     settled at the end of that frame (LateUpdate), so the other hand taking it over is not a let-go (Ended).
    ///   - A (the right controller's primary button) plants it the same way without opening the hand.
    /// Taking hold of it again pulls it out. Only when there is no ground within reach below it (StandPose) is a plant
    /// refused: PlantRefused is raised so the scene can say so (CT_FrameQuest's "Not quite here"), and a frame let go
    /// there goes back to where it stood; from A it simply stays in the hand.
    /// Why letting go plants: until 2026-12-09 a let-go always sent the frame back to its rest, and only A planted. On
    /// a headset that read as "it always falls back, the task is impossible": letting go is the gesture people make to
    /// set a thing down, and the hint called it "put it down". A stays, as a second way (it was confirmed on a headset).
    ///
    /// In a hand and on its way back its colliders are triggers; planted and at rest they are solid (Solidity, as
    /// SN_Grabbable). XRI's GravityProvider grounds the player with a sphere cast down from the head that ignores
    /// triggers and is not touched by Physics.IgnoreCollision with the player's body: a solid frame held low under the
    /// head is ground to it (the Starry Night's lantern lifted the player about 0.4 m and dropped them). XRI's near grab
    /// ignores triggers too, so standing or resting it must be solid to be taken again.
    ///
    /// Why A, whichever hand holds the frame, and not "A or X by hand": X (the left primary button) is push-to-talk
    /// to the other players (PlayerVoice), and B is "Hold B to ask Vincent" (SpeechToProxy). A is bound by nothing
    /// else in the project. The action is made here in code, as SpeechToProxy and PlayerVoice make theirs, so no
    /// input action asset changes, and it is enabled only while the frame is held: the rest of the time A is free.
    ///
    /// THE SETTLE (2026-12-10): a plant scored right is then eased, over a short glide, to where it stands best (SettleTo,
    /// asked by CT_PerspectiveFrame, which knows where that is): round the given point on the ground, angle and distance
    /// eased together, so it never passes through the visitor standing there, upright all the way. Taking it again stops
    /// the glide where it is. A wrong plant is never moved: it stands at the heading it was held at.
    ///
    /// Every length here is in PLAYER metres and is multiplied by MetresToWorld (the layout's rigScale), given in Bind.
    /// It knows nothing about the painting or the viewpoint: CT_PerspectiveFrame does.
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable), typeof(Rigidbody))]
    public class CT_FrameCarry : MonoBehaviour
    {
        [Tooltip("At the spike tips: this point goes onto the ground when the frame is planted.")]
        public Transform plantAnchor;
        [Tooltip("Player metres: how far below the spike tips the ground may be and the frame still plants.")]
        public float plantReach = 1.5f;
        [Tooltip("Seconds to go back to its rest when let go where it cannot stand (no ground within reach below it).")]
        public float returnSeconds = 0.6f;

        /// <summary>World units per player metre: the layout's rigScale. Also the frame's own scale.</summary>
        public float MetresToWorld { get; private set; } = 1f;
        /// <summary>In a hand; also for the rest of the frame in which a hand let go of it, until LateUpdate settles that
        /// let-go (Ended): a hand-over is not a let-go, and for that frame nothing may read the frame as put down (his
        /// hint given back, the planted view, the hint going blank).</summary>
        public bool Held => heldByCode || letGoPending || (Grab != null && Grab.isSelected);
        public bool Planted { get; private set; }
        /// <summary>True from spawn until it is first taken, and again after a refused let-go has sent it back to its rest.</summary>
        public bool AtRest { get; private set; } = true;
        public Pose Rest { get; private set; }
        /// <summary>Its colliders are triggers now: in a hand, or on its way back to its rest after a refused let-go.</summary>
        public bool CollidersAreTriggers { get; private set; }
        public bool Returning => returning;
        /// <summary>Planted, and still easing to where SettleTo asked (see the class summary).</summary>
        public bool Settling => settling;
        /// <summary>How many plants have been refused (no ground within reach), by A or by letting go.</summary>
        public int PlantsRefused { get; private set; }

        public event Action Taken;
        /// <summary>Planted, with where it stands (world).</summary>
        public event Action<Pose> PlantedAt;
        /// <summary>A plant refused: no ground within reach below it. Raised before a let-go sends it back to its rest.</summary>
        public event Action PlantRefused;
        public event Action PulledUp;
        /// <summary>The trigger, pressed and let go, by the hand that holds the frame (only while it is held).</summary>
        public event Action TriggerDown, TriggerUp;

        /// <summary>The button that plants the frame: A, on the right controller.</summary>
        public const string PlantBinding = "<XRController>{RightHand}/primaryButton";
        public const string PlantActionName = "Plant the perspective frame";
        /// <summary>The plant action (play mode only; null in edit mode). Enabled while the frame is held.</summary>
        public InputAction PlantAction { get; private set; }

        XRGrabInteractable grab;
        Rigidbody body;
        Collider[] own;
        bool planting, returning, heldByCode, hooked, letGoPending, settling;
        float returnT, settleT, settleSeconds;
        Pose returnFrom, settleFrom, settleTo;
        Vector3 settleAround;

        XRGrabInteractable Grab => grab != null ? grab : grab = GetComponent<XRGrabInteractable>();
        Rigidbody Body => body != null ? body : body = GetComponent<Rigidbody>();
        Collider[] Own => own != null ? own : own = GetComponentsInChildren<Collider>(true);

        /// <summary>Called once by the scene: the scale, and where the frame stands until it is taken.</summary>
        public void Bind(float metresToWorld, Pose rest)
        {
            MetresToWorld = Mathf.Max(0.0001f, metresToWorld);
            transform.localScale = Vector3.one * MetresToWorld;
            Rest = rest;
            Place(rest);
            AtRest = true; Planted = false; returning = false; settling = false;
            Hook();   // also here: in edit mode (the checks) OnEnable does not run
            Solidity();
        }

        void Awake()
        {
            if (!Application.isPlaying) return;
            PlantAction = new InputAction(PlantActionName, InputActionType.Button, PlantBinding);
            PlantAction.performed += _ => { if (Held) TryPlant(); };
        }

        void OnEnable() => Hook();

        void OnDisable()
        {
            Grab.selectEntered.RemoveListener(OnGrabbed);
            Grab.selectExited.RemoveListener(OnReleased);
            Grab.activated.RemoveListener(OnTriggerDown);
            Grab.deactivated.RemoveListener(OnTriggerUp);
            hooked = false;
            PlantAction?.Disable();
        }

        void OnDestroy() => PlantAction?.Dispose();

        void Hook()
        {
            if (hooked) return;
            hooked = true;
            Grab.selectEntered.AddListener(OnGrabbed);
            Grab.selectExited.AddListener(OnReleased);
            Grab.activated.AddListener(OnTriggerDown);
            Grab.deactivated.AddListener(OnTriggerUp);
        }

        void OnGrabbed(SelectEnterEventArgs _) => Began();
        void OnReleased(SelectExitEventArgs _) => Ended(byHand: true);
        // XRI can send a deactivate without the activate before it (selected while the trigger was down): the
        // listener keeps its own state, so an unmatched TriggerUp does nothing there
        void OnTriggerDown(ActivateEventArgs _) { if (Held && !Planted) TriggerDown?.Invoke(); }
        void OnTriggerUp(DeactivateEventArgs _) => TriggerUp?.Invoke();

        /// <summary>Takes hold of it without a hand, through the same path as a grab: for the checks, which then move
        /// it themselves. LetGo ends it.</summary>
        public void Take() { if (Held) return; heldByCode = true; Began(); }
        public void LetGo() { if (!heldByCode) return; heldByCode = false; Ended(byHand: false); }

        void Began()
        {
            returning = false; letGoPending = false; settling = false;   // taken mid-glide: it stays where it got to
            bool wasPlanted = Planted;
            Planted = false; AtRest = false;
            Solidity();
            PlantAction?.Enable();
            if (wasPlanted) PulledUp?.Invoke(); else Taken?.Invoke();
        }

        void Ended(bool byHand)
        {
            PlantAction?.Disable();
            if (planting || Planted) return;
            // A hand that lets go is settled in LateUpdate, not here: the other hand taking it over reaches here too.
            // XRI lets the first hand go (selectExited) and only then selects with the second, in one call
            // (XRInteractionManager.ResolveExistingSelect, selectMode Single), so planting here would plant it for an
            // instant on every swap of hands (scored, chimed) and pull it out again. Began clears it; until then it is Held
            if (byHand) { letGoPending = true; return; }
            LetGoNow();
        }

        void LateUpdate()
        {
            if (!letGoPending) return;
            letGoPending = false;
            if (!Held && !Planted) LetGoNow();   // Held without the pending let-go: no hand has taken it since
        }

        void LetGoNow()
        {
            // letting go plants it where it is, as A does (see the class summary). Nothing selects it now, so TryPlant
            // cancels nothing
            if (TryPlant()) return;
            // refused (TryPlant raised PlantRefused): no ground to stand on, so back to where it stood
            returning = true; returnT = 0f;
            returnFrom = new Pose(transform.position, transform.rotation);
            Solidity();
        }

        void Update() => Step(Time.deltaTime);

        /// <summary>Planted: eases it from where it stands to `to` over `seconds`, round `around` (world; only its place on
        /// the ground counts). Nothing while it is not planted. Step moves it.</summary>
        public void SettleTo(Pose to, float seconds, Vector3 around)
        {
            if (!Planted) return;
            settleFrom = new Pose(transform.position, transform.rotation);
            settleTo = to; settleAround = around; settleT = 0f; settleSeconds = seconds;
            settling = seconds > 0f;
            if (!settling) Place(to);
        }

        /// <summary>The way back to its rest after a refused let-go, and the settle of a right plant, `dt` seconds on.
        /// Update calls it; the checks call it in edit mode.</summary>
        public void Step(float dt)
        {
            if (settling)
            {
                settleT += Mathf.Max(0f, dt) / Mathf.Max(0.01f, settleSeconds);
                Place(SettlePose(Mathf.SmoothStep(0f, 1f, settleT)));
                if (settleT >= 1f) settling = false;
            }
            if (!returning) return;
            returnT += Mathf.Max(0f, dt) / Mathf.Max(0.01f, returnSeconds);
            float k = Mathf.SmoothStep(0f, 1f, returnT);
            Place(new Pose(Vector3.Lerp(returnFrom.position, Rest.position, k), Quaternion.Slerp(returnFrom.rotation, Rest.rotation, k)));
            if (returnT >= 1f) { returning = false; AtRest = true; Solidity(); }
        }

        /// <summary>Triggers in a hand and on the way back, solid planted and at rest (see the class summary).</summary>
        void Solidity()
        {
            bool trigger = (Held && !Planted) || returning;
            foreach (var c in Own) if (c != null) c.isTrigger = trigger;
            CollidersAreTriggers = trigger;
        }

        /// <summary>Plants the frame under where it is now, at the heading it is held at. False when it is planted
        /// already, or when there is no ground within reach below it: then nothing changes here but PlantRefused is
        /// raised (the caller decides what follows). Where it is planted is never judged here.</summary>
        public bool TryPlant()
        {
            if (Planted) return false;
            float yaw = Yaw(transform.forward, transform.eulerAngles.y);
            if (!StandPose(transform.position, yaw, out var pose))
            {
                PlantsRefused++;
                PlantRefused?.Invoke();
                return false;
            }
            planting = true;
            // let go first: XRI moves a held object every frame
            if (Grab.isSelected && Grab.interactionManager != null)
                Grab.interactionManager.CancelInteractableSelection((IXRSelectInteractable)Grab);
            planting = false;
            heldByCode = false;
            returning = false;
            PlantAction?.Disable();
            Place(pose);
            Planted = true; AtRest = false;
            Solidity();
            PlantedAt?.Invoke(pose);
            return true;
        }

        /// <summary>Where the frame would stand, upright, spikes on the ground, under `over` (world), facing `yaw`.</summary>
        public bool StandPose(Vector3 over, float yaw, out Pose pose)
        {
            pose = default;
            float tips = plantAnchor != null ? -plantAnchor.localPosition.y : 0f;   // player metres below the origin
            Vector3 from = over + Vector3.up * 0.25f * MetresToWorld;
            float length = (0.25f + tips + plantReach) * MetresToWorld;
            bool found = false; float best = float.NegativeInfinity; bool bestWalkable = false;
            foreach (var hit in Physics.RaycastAll(from, Vector3.down, length, ~0, QueryTriggerInteraction.Ignore))
            {
                var t = hit.collider.transform;
                if (t.IsChildOf(transform) || t.GetComponentInParent<XROrigin>() != null) continue;   // itself, the player
                // the floor a visitor can stand on (the scene marks it as a teleport area) wins over a table top
                bool walkable = hit.collider.GetComponentInParent<TeleportationArea>() != null;
                if (found && (bestWalkable && !walkable || (bestWalkable == walkable && hit.point.y <= best))) continue;
                found = true; best = hit.point.y; bestWalkable = walkable;
            }
            if (!found) return false;
            var turn = Quaternion.Euler(0f, yaw, 0f);
            pose = new Pose(new Vector3(over.x, best + tips * MetresToWorld, over.z), turn);
            return true;
        }

        /// <summary>The compass heading of `forward` on the ground; `fallback` when it points straight up or down.</summary>
        public static float Yaw(Vector3 forward, float fallback)
        {
            forward.y = 0f;
            return forward.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(forward).eulerAngles.y : fallback;
        }

        /// <summary>Where the settle is at `k` (0 to 1): its bearing and distance from `settleAround` on the ground eased
        /// together, the shorter way round, its height straight; the heading eased the shorter way.</summary>
        Pose SettlePose(float k)
        {
            Vector3 a = settleFrom.position - settleAround, b = settleTo.position - settleAround;
            a.y = 0f; b.y = 0f;
            float ra = a.magnitude, rb = b.magnitude;
            float bearingB = Mathf.Atan2(b.x, b.z) * Mathf.Rad2Deg;
            float bearingA = ra > 1e-4f ? Mathf.Atan2(a.x, a.z) * Mathf.Rad2Deg : bearingB;
            float bearing = bearingA + Mathf.DeltaAngle(bearingA, bearingB) * k;
            Vector3 flat = Quaternion.Euler(0f, bearing, 0f) * Vector3.forward * Mathf.Lerp(ra, rb, k);
            var at = new Vector3(settleAround.x + flat.x, Mathf.Lerp(settleFrom.position.y, settleTo.position.y, k), settleAround.z + flat.z);
            return new Pose(at, Quaternion.Slerp(settleFrom.rotation, settleTo.rotation, k));
        }

        void Place(Pose pose)
        {
            transform.SetPositionAndRotation(pose.position, pose.rotation);
            Body.position = pose.position; Body.rotation = pose.rotation;
        }
    }
}
