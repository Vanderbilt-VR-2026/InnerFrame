using System;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace InnerFrame.CafeTerrace
{
    /// <summary>
    /// The cup of coffee Vincent sets down on a table at the end of the Café (CT_Coffee). Serena's cup model
    /// (Assets/InnerFrame_Unity_Assets/Small_Ceramic_Cup.obj), used by reference on Resources/CT_Cup.prefab, which
    /// CT_CoffeeSetup builds; this component is added at runtime by CT_Coffee, so the prefab carries no script of ours.
    ///   - The grip takes it (XRI's XRGrabInteractable, kinematic, never thrown), in either hand.
    ///   - Brought to the mouth it is drunk from: the rim's centre within drinkRadius of a point mouthBelowEyes under the
    ///     eyes, held any way round, no facing test (the Bedroom mirror's zone, MirrorScene.InZone: a distance and nothing
    ///     else). No button. One sip each time the rim comes in; it must go rearm further out before the next. A sip takes
    ///     sipAmount of a full cup and lowers the coffee's surface; an empty cup does nothing more.
    ///   - Let go anywhere, it glides back to its place on the table (Home) in returnSeconds, as the parchment does.
    ///   - In a hand and on its way back its colliders are triggers; on the table they are solid again. XRI's
    ///     GravityProvider grounds the player with a sphere cast down from the head that ignores triggers, so a solid cup
    ///     held under the chin would lift them (ground truth #41); XRI's near grab ignores triggers too, so on the table
    ///     it must be solid to be taken again. Both ways are checked (CT_CoffeeCheck).
    ///   - A hand's let-go is settled at the end of the frame (LateUpdate), as CT_FrameCarry's: XRI lets the first hand go
    ///     (selectExited) and only then selects with the second, in one call (XRInteractionManager.ResolveExistingSelect,
    ///     selectMode Single), so a swap of hands is not a let-go: no glide home, no PutDown. Until it is settled it is Held.
    /// Every length is in PLAYER metres, multiplied by MetresToWorld (the layout's rigScale), given in Bind.
    /// </summary>
    public class CT_Cup : MonoBehaviour
    {
        /// <summary>The prefab's Model is Serena's cup at this scale: 14.5 cm tall as made, 10.2 cm here.</summary>
        public const float ModelScale = 0.7f;
        /// <summary>The cup as made (Small_Ceramic_Cup.obj, model metres): its outside, height and radius, bottom to rim.
        /// The coffee's surface is a disc inside it; the model has no inner wall, so the disc stays just inside this.</summary>
        public static readonly Vector2[] Profile = { new Vector2(0f, 0.038f), new Vector2(0.02f, 0.045f), new Vector2(0.11f, 0.055f), new Vector2(0.135f, 0.056f) };
        /// <summary>The coffee's surface, model metres above the bottom: full, and just above an empty cup's bottom.</summary>
        public const float FullHeight = 0.115f, EmptyHeight = 0.024f;
        /// <summary>How much of the cup's radius the disc fills (the wall has no thickness).</summary>
        public const float DiscFill = 0.97f;

        [Tooltip("Seconds to glide back to its place on the table when let go.")]
        public float returnSeconds = 0.6f;
        [Tooltip("Player metres: the rim's centre within this of the mouth drinks (the Bedroom mirror's zone is 1.0 m round his head; a cup's is at the mouth, or every lift from the table would drink).")]
        public float drinkRadius = 0.2f;
        [Tooltip("Player metres the mouth is under the eyes (the head's position).")]
        public float mouthBelowEyes = 0.08f;
        [Tooltip("Player metres further out than drinkRadius the rim must go before the next sip.")]
        public float rearm = 0.08f;
        [Tooltip("How much of a full cup one sip takes.")]
        public float sipAmount = 1f / 3f;

        public float MetresToWorld { get; private set; } = 1f;
        /// <summary>Its place on the table (world): where it is set down, and where it goes back to.</summary>
        public Pose Home { get; private set; }
        /// <summary>Set down on the table (Serve): until then it is not in the world.</summary>
        public bool Served { get; private set; }
        /// <summary>In a hand; also for the rest of the frame in which a hand let go of it, until LateUpdate settles that
        /// let-go: a hand-over is not a let-go.</summary>
        public bool Held => heldByCode || letGoPending || (Grab != null && Grab.isSelected);
        public bool Returning => returning;
        public bool AtHome { get; private set; }
        /// <summary>Its colliders are triggers now: in a hand, or on its way back.</summary>
        public bool CollidersAreTriggers { get; private set; }
        /// <summary>How full it is: 1 full, 0 empty.</summary>
        public float Level { get; private set; } = 1f;
        public int Sips { get; private set; }
        /// <summary>The rim is in the drink zone now (it must leave by rearm before the next sip).</summary>
        public bool InZone { get; private set; }
        /// <summary>The rim's distance from the mouth at the last step (world), for the checks.</summary>
        public float MouthDistance { get; private set; } = float.PositiveInfinity;
        /// <summary>Settled let-gos (each starts the glide home): a hand-over is none.</summary>
        public int PutDowns { get; private set; }
        /// <summary>The visitor's head; null: the main camera's.</summary>
        public Transform Head { get; set; }
        /// <summary>Off: whoever owns it calls Step (the checks).</summary>
        public bool AutoStep { get; set; } = true;

        public event Action Taken, Sipped, PutDown, BackHome;

        public Transform Rim => rim != null ? rim : rim = transform.Find("RimCentre");
        public Transform Grip => GrabAttach;
        public Transform Coffee => coffee != null ? coffee : coffee = transform.Find("Model/Coffee");

        XRGrabInteractable grab;
        Rigidbody body;
        Collider[] own;
        Transform rim, coffee;
        bool returning, heldByCode, hooked, letGoPending;
        float returnT;
        Pose returnFrom;

        XRGrabInteractable Grab => grab != null ? grab : grab = GetComponent<XRGrabInteractable>();
        Rigidbody Body => body != null ? body : body = GetComponent<Rigidbody>();
        Collider[] Own => own != null ? own : own = GetComponentsInChildren<Collider>(true);
        Transform GrabAttach => Grab != null ? Grab.attachTransform : null;

        /// <summary>Called once by CT_Coffee: the scale, and its place on the table. It stays out of the world until Serve.</summary>
        public void Bind(float metresToWorld, Pose home)
        {
            MetresToWorld = Mathf.Max(0.0001f, metresToWorld);
            transform.localScale = Vector3.one * MetresToWorld;
            Home = home;
            Place(home);
            AtHome = true; returning = false;
            Level = 1f; Sips = 0; ShowLevel();
            Hook();   // also here: in edit mode (the checks) OnEnable does not run
            Solidity();
            if (!Served) gameObject.SetActive(false);
        }

        /// <summary>Vincent sets it down: it appears at Home, full, solid. Once.</summary>
        public void Serve()
        {
            if (Served) return;
            Served = true;
            gameObject.SetActive(true);
            Hook();
            returning = false;
            Place(Home); AtHome = true;
            Solidity();
            // a cup held against the body must not push the body (as the frame and the parchment). Only active
            // colliders: IgnoreCollision needs both enabled
            var origin = FindAnyObjectByType<XROrigin>();
            if (origin != null)
                foreach (var player in origin.GetComponentsInChildren<Collider>())
                    foreach (var c in Own) if (c != null && c.enabled) Physics.IgnoreCollision(player, c, true);
        }

        void OnEnable() => Hook();

        void OnDisable()
        {
            if (Grab == null) return;
            Grab.selectEntered.RemoveListener(OnGrabbed);
            Grab.selectExited.RemoveListener(OnReleased);
            hooked = false;
        }

        void Hook()
        {
            if (hooked || Grab == null) return;
            hooked = true;
            Grab.selectEntered.AddListener(OnGrabbed);
            Grab.selectExited.AddListener(OnReleased);
        }

        void OnGrabbed(SelectEnterEventArgs _) => Began();
        void OnReleased(SelectExitEventArgs _) => Ended(byHand: true);

        /// <summary>Takes hold of it without a hand, through the same path as a grab: for the checks, which then move it
        /// themselves. LetGo ends it, settled at once.</summary>
        public void Take() { if (Held || !Served) return; heldByCode = true; Began(); }
        public void LetGo() { if (!heldByCode) return; heldByCode = false; Ended(byHand: false); }

        void Began()
        {
            returning = false; letGoPending = false; AtHome = false;
            Solidity();
            Taken?.Invoke();
        }

        void Ended(bool byHand)
        {
            // a hand that lets go is settled in LateUpdate (see the class summary); Began clears it; until then it is Held
            if (byHand) { letGoPending = true; return; }
            LetGoNow();
        }

        void LateUpdate()
        {
            if (!letGoPending) return;
            letGoPending = false;
            if (!Held) LetGoNow();   // Held without the pending let-go: a hand has taken it since
        }

        void LetGoNow()
        {
            returnFrom = new Pose(transform.position, transform.rotation);
            returning = true; returnT = 0f; InZone = false;
            Solidity();
            PutDowns++;
            PutDown?.Invoke();
        }

        void Update() { if (AutoStep) Step(Time.deltaTime); }

        /// <summary>`dt` seconds on: the drink zone while it is held, and the glide home. Update calls it; the checks
        /// call it in edit mode.</summary>
        public void Step(float dt)
        {
            Drink();
            if (!returning) return;
            returnT += Mathf.Max(0f, dt) / Mathf.Max(0.01f, returnSeconds);
            float k = Mathf.SmoothStep(0f, 1f, returnT);
            Place(new Pose(Vector3.Lerp(returnFrom.position, Home.position, k), Quaternion.Slerp(returnFrom.rotation, Home.rotation, k)));
            if (returnT >= 1f) { returning = false; AtHome = true; Place(Home); Solidity(); BackHome?.Invoke(); }
        }

        /// <summary>The mouth (world): under the eyes by mouthBelowEyes. Null without a head.</summary>
        public Vector3? Mouth
        {
            get
            {
                var head = Head != null ? Head : Camera.main != null ? Camera.main.transform : null;
                return head != null ? head.position + Vector3.down * mouthBelowEyes * MetresToWorld : (Vector3?)null;
            }
        }

        void Drink()
        {
            var mouth = Mouth;
            if (!Held || returning || Rim == null || mouth == null) { InZone = false; MouthDistance = float.PositiveInfinity; return; }
            MouthDistance = Vector3.Distance(Rim.position, mouth.Value);
            if (!InZone && MouthDistance <= drinkRadius * MetresToWorld)
            {
                InZone = true;
                if (Level > 0f) Sip();
            }
            else if (InZone && MouthDistance > (drinkRadius + rearm) * MetresToWorld) InZone = false;
        }

        void Sip()
        {
            Sips++;
            Level = Mathf.Max(0f, Level - sipAmount);
            if (Level < 1e-3f) Level = 0f;
            ShowLevel();
            Sipped?.Invoke();
        }

        /// <summary>The coffee's surface for the Level: its height in the cup, and the cup's radius there.</summary>
        void ShowLevel()
        {
            if (Coffee == null) return;
            Coffee.gameObject.SetActive(Level > 0f);
            float h = SurfaceHeight(Level);
            Coffee.localPosition = new Vector3(0f, h, 0f);
            float d = 2f * RadiusAt(h) * DiscFill;
            Coffee.localScale = new Vector3(d, 1f, d);
        }

        /// <summary>The surface's height in the cup (model metres) at a level from 0 to 1.</summary>
        public static float SurfaceHeight(float level) => Mathf.Lerp(EmptyHeight, FullHeight, Mathf.Clamp01(level));

        /// <summary>The cup's outside radius at a height (model metres), along its profile.</summary>
        public static float RadiusAt(float h)
        {
            for (int i = 1; i < Profile.Length; i++)
                if (h <= Profile[i].x) return Mathf.Lerp(Profile[i - 1].y, Profile[i].y, Mathf.InverseLerp(Profile[i - 1].x, Profile[i].x, h));
            return Profile[Profile.Length - 1].y;
        }

        void Solidity()
        {
            bool trigger = Held || returning;
            foreach (var c in Own) if (c != null) c.isTrigger = trigger;
            CollidersAreTriggers = trigger;
        }

        void Place(Pose pose)
        {
            transform.SetPositionAndRotation(pose.position, pose.rotation);
            if (Body != null) { Body.position = pose.position; Body.rotation = pose.rotation; }
        }
    }
}
