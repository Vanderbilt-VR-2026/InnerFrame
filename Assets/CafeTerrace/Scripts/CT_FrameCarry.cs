using System;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

namespace InnerFrame.CafeTerrace
{
    /// <summary>
    /// Carrying and planting the perspective frame ("The Little Window"). The grip picks it up (XRI's
    /// XRGrabInteractable, set up as the Bedroom's kinematic movables). While it is held, the trigger plants it: it
    /// leaves the hand and stands upright with its spikes on the ground under it, facing the way it was held. Taking
    /// hold of it again pulls it out. Let go without planting, it goes back to where it stood.
    /// The trigger arrives as XRI's `activated` event, which only the hand that holds the object sends. No other
    /// script in this project used that event before this one; the scenes that read the trigger (The Starry Night)
    /// read the input action themselves, for pointing at things nobody holds.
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
        [Tooltip("Seconds to go back to its rest when let go without planting.")]
        public float returnSeconds = 0.6f;

        /// <summary>World units per player metre: the layout's rigScale. Also the frame's own scale.</summary>
        public float MetresToWorld { get; private set; } = 1f;
        public bool Held => heldByCode || (Grab != null && Grab.isSelected);
        public bool Planted { get; private set; }
        /// <summary>True from spawn until it is first taken, and again after it has gone back to its rest.</summary>
        public bool AtRest { get; private set; } = true;
        public Pose Rest { get; private set; }

        public event Action Taken;
        /// <summary>Planted, with where it stands (world).</summary>
        public event Action<Pose> PlantedAt;
        public event Action PulledUp;

        XRGrabInteractable grab;
        Rigidbody body;
        bool planting, returning, heldByCode;
        float returnT;
        Pose returnFrom;

        XRGrabInteractable Grab => grab != null ? grab : grab = GetComponent<XRGrabInteractable>();
        Rigidbody Body => body != null ? body : body = GetComponent<Rigidbody>();

        /// <summary>Called once by the scene: the scale, and where the frame stands until it is taken.</summary>
        public void Bind(float metresToWorld, Pose rest)
        {
            MetresToWorld = Mathf.Max(0.0001f, metresToWorld);
            transform.localScale = Vector3.one * MetresToWorld;
            Rest = rest;
            Place(rest);
            AtRest = true; Planted = false; returning = false;
        }

        void OnEnable()
        {
            Grab.selectEntered.AddListener(OnGrabbed);
            Grab.selectExited.AddListener(OnReleased);
            Grab.activated.AddListener(OnTrigger);
        }

        void OnDisable()
        {
            Grab.selectEntered.RemoveListener(OnGrabbed);
            Grab.selectExited.RemoveListener(OnReleased);
            Grab.activated.RemoveListener(OnTrigger);
        }

        void OnGrabbed(SelectEnterEventArgs _) => Began();
        void OnReleased(SelectExitEventArgs _) => Ended();
        void OnTrigger(ActivateEventArgs _) => TryPlant();

        /// <summary>Takes hold of it without a hand, through the same path as a grab: for the checks, which then move
        /// it themselves. LetGo ends it.</summary>
        public void Take() { if (Held) return; heldByCode = true; Began(); }
        public void LetGo() { if (!heldByCode) return; heldByCode = false; Ended(); }

        void Began()
        {
            returning = false;
            bool wasPlanted = Planted;
            Planted = false; AtRest = false;
            if (wasPlanted) PulledUp?.Invoke(); else Taken?.Invoke();
        }

        void Ended()
        {
            if (planting || Planted) return;
            returning = true; returnT = 0f;
            returnFrom = new Pose(transform.position, transform.rotation);
        }

        void Update()
        {
            if (!returning) return;
            returnT += Time.deltaTime / Mathf.Max(0.01f, returnSeconds);
            float k = Mathf.SmoothStep(0f, 1f, returnT);
            Place(new Pose(Vector3.Lerp(returnFrom.position, Rest.position, k), Quaternion.Slerp(returnFrom.rotation, Rest.rotation, k)));
            if (returnT >= 1f) { returning = false; AtRest = true; }
        }

        /// <summary>Plants the frame under where it is now. False only when there is no ground within reach below it;
        /// then nothing changes. Where it is planted is never judged here.</summary>
        public bool TryPlant()
        {
            if (Planted) return false;
            float yaw = Yaw(transform.forward, transform.eulerAngles.y);
            if (!StandPose(transform.position, yaw, out var pose)) return false;
            planting = true;
            // let go first: XRI moves a held object every frame
            if (Grab.isSelected && Grab.interactionManager != null)
                Grab.interactionManager.CancelInteractableSelection((IXRSelectInteractable)Grab);
            planting = false;
            heldByCode = false;
            returning = false;
            Place(pose);
            Planted = true; AtRest = false;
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

        void Place(Pose pose)
        {
            transform.SetPositionAndRotation(pose.position, pose.rotation);
            Body.position = pose.position; Body.rotation = pose.rotation;
        }
    }
}
