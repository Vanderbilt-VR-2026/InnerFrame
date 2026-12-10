using System;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace InnerFrame.CafeTerrace
{
    /// <summary>
    /// The painting itself, small, on a plain board ("the parchment"): what the visitor holds up beside the
    /// perspective frame to compare the two. Vincent holds it out the first time the visitor lets go of the frame's
    /// trigger (CT_FrameBootstrap); until then it is not in the world. Its picture is the Gallery's own Café Terrace
    /// texture, referenced by the prefab's material (CT_FrameSetup builds both), so the prefab, under Resources, takes
    /// it into a build.
    ///   - The grip takes it (XRI's XRGrabInteractable, kinematic, never thrown), in either hand.
    ///   - Let go anywhere, it glides back to where Vincent holds it out (Home) in returnSeconds, and is taken again
    ///     from there. Nothing else moves it, and it never stays anywhere else.
    ///   - In a hand and on its way back its collider is a trigger; at home it is solid. XRI's GravityProvider grounds
    ///     the player with a sphere cast down from the head that ignores triggers, so a board held low under the head
    ///     cannot lift them; XRI's near grab ignores triggers too, so at home it must be solid to be taken.
    ///   - Its way back keeps out of the view through the frame's opening while the frame is in use (in a hand, or
    ///     looked through planted right: the same test as CT_FrameQuest's for Vincent's hint): straight when that is
    ///     clear, else under the view, else round behind the eye, which is always clear when its two ends are (Plan).
    ///     Let go over the opening (the visitor put it there), it first leaves the view the shortest way, the part it
    ///     covers never growing.
    /// Every length is in PLAYER metres, multiplied by MetresToWorld (the layout's rigScale), given in Bind.
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable), typeof(Rigidbody))]
    public class CT_Parchment : MonoBehaviour
    {
        [Tooltip("Seconds to glide back to Vincent's hand when let go.")]
        public float returnSeconds = 0.6f;
        [Tooltip("Player metres kept between the parchment and the view through the frame's opening, at the opening, on its way back.")]
        public float clearance = 0.05f;
        [Tooltip("Player metres above the ground at his feet: the height of the way back under the view.")]
        public float lowHeight = 0.45f;
        [Tooltip("The board (a quad, the painting's margin round it): its corners are the parchment's outline.")]
        public Transform board;

        /// <summary>World units per player metre: the layout's rigScale. Also the parchment's own scale.</summary>
        public float MetresToWorld { get; private set; } = 1f;
        /// <summary>Where Vincent holds it out, and where it goes back to (world).</summary>
        public Pose Home { get; private set; }
        public bool Offered { get; private set; }
        public bool Held => heldByCode || (Grab != null && Grab.isSelected);
        public bool Returning => returning;
        public bool AtHome { get; private set; }
        /// <summary>Its collider is a trigger now: in a hand, or on its way back.</summary>
        public bool CollidersAreTriggers { get; private set; }
        /// <summary>Off: whoever owns it calls Step (the checks).</summary>
        public bool AutoStep { get; set; } = true;
        /// <summary>The frame whose opening the way back keeps out of.</summary>
        public CT_PerspectiveFrame Frame { get; set; }
        /// <summary>The visitor's head; null: the frame's (its Head, else the main camera).</summary>
        public Transform Head { get; set; }
        /// <summary>The way back planned at the last let-go: "straight", "lower" or "behind", after "exit + " when it
        /// was let go over the opening; "straight, no frame in use" when there was nothing to keep out of.</summary>
        public string RouteKind { get; private set; } = "";
        /// <summary>Its corner points (world), from where it was let go to Home.</summary>
        public IReadOnlyList<Vector3> Route => route;

        public event Action Taken;
        /// <summary>It has been held out, at Home, for the first time.</summary>
        public event Action OfferedNow;

        XRGrabInteractable grab;
        Rigidbody body;
        Collider[] own;
        Vector3[] localCorners;
        bool returning, heldByCode, hooked;
        float returnT, groundY, routeLength;
        Quaternion fromRotation;
        int turnLeg;
        readonly List<Vector3> route = new List<Vector3>();
        readonly List<float> legLength = new List<float>();

        XRGrabInteractable Grab => grab != null ? grab : grab = GetComponent<XRGrabInteractable>();
        Rigidbody Body => body != null ? body : body = GetComponent<Rigidbody>();
        Collider[] Own => own != null ? own : own = GetComponentsInChildren<Collider>(true);

        /// <summary>Called once by the scene: the scale, Home, and the ground's height there. It stays out of the
        /// world until Offer.</summary>
        public void Bind(float metresToWorld, Pose home, float groundHeight)
        {
            MetresToWorld = Mathf.Max(0.0001f, metresToWorld);
            transform.localScale = Vector3.one * MetresToWorld;
            Home = home;
            groundY = groundHeight;
            Place(home);
            AtHome = true; returning = false;
            Hook();   // also here: in edit mode (the checks) OnEnable does not run
            Solidity();
            if (!Offered) gameObject.SetActive(false);
        }

        /// <summary>Vincent holds it out: it appears at Home. Once; then it is always there or in a hand or on its way back.</summary>
        public void Offer()
        {
            if (Offered) return;
            Offered = true;
            gameObject.SetActive(true);
            Hook();
            returning = false;
            Place(Home); AtHome = true;
            Solidity();
            // a board held against the body must not push the body (as the frame, CT_FrameBootstrap). Only active
            // colliders: IgnoreCollision needs both enabled
            var origin = FindAnyObjectByType<XROrigin>();
            if (origin != null)
                foreach (var player in origin.GetComponentsInChildren<Collider>())
                    foreach (var c in Own) if (c != null && c.enabled) Physics.IgnoreCollision(player, c, true);
            OfferedNow?.Invoke();
        }

        void OnEnable() => Hook();

        void OnDisable()
        {
            Grab.selectEntered.RemoveListener(OnGrabbed);
            Grab.selectExited.RemoveListener(OnReleased);
            hooked = false;
        }

        void Hook()
        {
            if (hooked) return;
            hooked = true;
            Grab.selectEntered.AddListener(OnGrabbed);
            Grab.selectExited.AddListener(OnReleased);
        }

        void OnGrabbed(SelectEnterEventArgs _) => Began();
        void OnReleased(SelectExitEventArgs _) => Ended();

        /// <summary>Takes hold of it without a hand, through the same path as a grab: for the checks and the probe,
        /// which then move it themselves. LetGo ends it.</summary>
        public void Take() { if (Held || !Offered) return; heldByCode = true; Began(); }
        public void LetGo() { if (!heldByCode) return; heldByCode = false; Ended(); }

        void Began()
        {
            returning = false; AtHome = false;
            Solidity();
            Taken?.Invoke();
        }

        void Ended()
        {
            Plan(new Pose(transform.position, transform.rotation));
            returning = true; returnT = 0f;
            Solidity();
        }

        void Update() { if (AutoStep) Step(Time.deltaTime); }

        public void Step(float dt)
        {
            if (!returning) return;
            returnT += Mathf.Max(0f, dt) / Mathf.Max(0.01f, returnSeconds);
            Place(PoseAt(Mathf.SmoothStep(0f, 1f, returnT)));
            if (returnT >= 1f) { returning = false; AtHome = true; Place(Home); Solidity(); }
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
            Body.position = pose.position; Body.rotation = pose.rotation;
        }

        // ---- the way back ----

        /// <summary>Where it is on the way back, `u` from 0 (where it was let go) to 1 (Home), by the route's length.
        /// It turns from its own rotation to Home's on one leg only, keeping its rotation on the others.</summary>
        public Pose PoseAt(float u)
        {
            if (route.Count < 2) return Home;
            float at = Mathf.Clamp01(u) * routeLength;
            for (int i = 0; i < legLength.Count; i++)
            {
                if (at > legLength[i] && i < legLength.Count - 1) { at -= legLength[i]; continue; }
                float k = legLength[i] > 1e-6f ? Mathf.Clamp01(at / legLength[i]) : 1f;
                var rotation = i < turnLeg ? fromRotation : i > turnLeg ? Home.rotation : Quaternion.Slerp(fromRotation, Home.rotation, k);
                return new Pose(Vector3.Lerp(route[i], route[i + 1], k), rotation);
            }
            return Home;
        }

        /// <summary>The board's four corners (world, in order round it) were it at `pose`.</summary>
        public Vector3[] CornersAt(Pose pose, Vector3[] into = null)
        {
            if (localCorners == null)
            {
                localCorners = new Vector3[4];
                var b = board != null ? board : transform;
                for (int i = 0; i < 4; i++)
                    localCorners[i] = transform.InverseTransformPoint(b.TransformPoint(new Vector3(i == 1 || i == 2 ? 0.5f : -0.5f, i >= 2 ? 0.5f : -0.5f, 0f)));
            }
            into ??= new Vector3[4];
            for (int i = 0; i < 4; i++) into[i] = pose.position + pose.rotation * (localCorners[i] * MetresToWorld);
            return into;
        }

        /// <summary>Half the board's diagonal (world): no part of it is further than this from its centre.</summary>
        public float Radius
        {
            get { var c = CornersAt(Home); return 0.5f * Vector3.Distance(c[0], c[2]); }
        }

        readonly Vector3[] opening = new Vector3[4], wide = new Vector3[4], corners = new Vector3[4];

        /// <summary>The opening of the frame in use and the eye looking through it: `real`, its four corners, and
        /// `grown`, the same with `clearance` round it. False when there is nothing to keep out of.</summary>
        public bool KeepOut(out Vector3 eye, Vector3[] real, Vector3[] grown)
        {
            eye = default;
            if (Frame == null || Frame.overlay == null || !(Frame.Carry.Held || Frame.ViewingPlanted)) return false;
            var head = Head != null ? Head : Frame.CurrentHead;
            if (head == null) return false;
            eye = head.position;
            var q = Frame.overlay.transform;
            Vector3 c = q.position, x = q.right * (q.lossyScale.x * 0.5f), y = q.up * (q.lossyScale.y * 0.5f);
            Vector3 gx = q.right * (clearance * MetresToWorld), gy = q.up * (clearance * MetresToWorld);
            for (int i = 0; i < 4; i++)
            {
                float sx = i == 1 || i == 2 ? 1f : -1f, sy = i >= 2 ? 1f : -1f;
                real[i] = c + sx * x + sy * y;
                grown[i] = real[i] + sx * gx + sy * gy;
            }
            return true;
        }

        /// <summary>Plans the way back from `from` to Home (see the class summary). The checks call it too.</summary>
        public void Plan(Pose from)
        {
            fromRotation = from.rotation;
            if (!KeepOut(out var eye, opening, wide)) { Use("straight, no frame in use", 0, from.position, Home.position); return; }
            if (Covered(eye, wide, CornersAt(Home, corners)) > 0f) { Use("straight, home in view", 0, from.position, Home.position); return; }

            var start = from.position;
            string exit = "";
            var head = new List<Vector3> { start };
            if (Covered(eye, wide, CornersAt(new Pose(start, fromRotation), corners)) > 0f)
            {
                start = Exit(eye, start);
                head.Add(start);
                exit = "exit + ";
            }
            float m = MetresToWorld, r = Radius + clearance * m;
            var low = new Vector3(start.x, groundY + lowHeight * m, start.z);
            var lowHome = new Vector3(Home.position.x, low.y, Home.position.z);
            Vector3 f = ((opening[0] + opening[2]) * 0.5f - eye).normalized;
            Vector3 back = start - f * Mathf.Max(0f, Vector3.Dot(start - eye, f) + r);
            Vector3 backHome = Home.position - f * Mathf.Max(0f, Vector3.Dot(Home.position - eye, f) + r);
            int t = head.Count - 1;   // the leg it turns on, counted after the exit
            if (Try(exit + "straight", t, eye, head, Home.position)) return;
            if (Try(exit + "lower", t + 1, eye, head, low, lowHome, Home.position)) return;
            // clear whenever its two ends are: the cone of the view through the opening contains the line of sight
            // f, so a board outside it, moved straight back along -f, stays outside; and behind the eye by its own
            // radius it is outside whichever way it turns
            if (Try(exit + "behind", t + 1, eye, head, back, backHome, Home.position)) return;
            Use(exit + "behind (not clear: " + Where(eye) + ")", t + 1, Concat(head, back, backHome, Home.position));
            UnityEngine.Debug.LogWarning($"[CT] The parchment's way back crosses the view through the frame: {RouteKind}", this);
        }

        string Where(Vector3 eye) => $"eye {eye}, from {route[0]}";

        static Vector3[] Concat(List<Vector3> head, params Vector3[] rest)
        {
            var all = new Vector3[head.Count + rest.Length];
            head.CopyTo(all); rest.CopyTo(all, head.Count);
            return all;
        }

        bool Try(string kind, int turn, Vector3 eye, List<Vector3> head, params Vector3[] rest)
        {
            Use(kind, turn, Concat(head, rest));
            // a step of about a centimetre, so a corner moves about that much between two tests (the clearance is
            // five, at the opening); the exit leg is not tested: it starts over the opening by the visitor's doing
            int n = Mathf.Clamp(Mathf.CeilToInt(routeLength / (0.01f * MetresToWorld)), 8, 4000);
            for (int k = head.Count > 1 ? Mathf.CeilToInt(n * legLength[0] / Mathf.Max(1e-6f, routeLength)) : 0; k <= n; k++)
                if (Covered(eye, wide, CornersAt(PoseAt(k / (float)n), corners)) > 0f) return false;
            return true;
        }

        void Use(string kind, int turn, params Vector3[] points)
        {
            RouteKind = kind;
            route.Clear(); route.AddRange(points);
            turnLeg = Mathf.Clamp(turn, 0, route.Count - 2);
            legLength.Clear(); routeLength = 0f;
            float turning = Radius * Quaternion.Angle(fromRotation, Home.rotation) * Mathf.Deg2Rad;
            for (int i = 0; i + 1 < route.Count; i++)
            {
                float length = Vector3.Distance(route[i], route[i + 1]);
                if (i == turnLeg) length = Mathf.Max(length, turning);   // a turn in place still takes its time
                legLength.Add(length); routeLength += length;
            }
        }

        /// <summary>Let go over the opening: the shortest way out of the view, in the opening's own plane, down, left
        /// or right (up only if none of those), the part of the opening it covers never growing on the way.</summary>
        Vector3 Exit(Vector3 eye, Vector3 start)
        {
            Vector3 right = (opening[1] - opening[0]).normalized, up = (opening[3] - opening[0]).normalized;
            float step = 0.01f * MetresToWorld, best = float.PositiveInfinity;
            Vector3 bestEnd = start;
            foreach (var dir in new[] { -up, -right, right, up })
            {
                if (dir == up && !float.IsPositiveInfinity(best)) break;
                float last = Covered(eye, opening, CornersAt(new Pose(start, fromRotation), corners));
                for (int k = 1; k * step <= 1.5f * MetresToWorld && k * step < best; k++)
                {
                    var p = start + dir * (k * step);
                    var at = CornersAt(new Pose(p, fromRotation), corners);
                    float now = Covered(eye, opening, at);
                    if (now > last + 1e-4f) break;   // this way it would cover more first
                    last = now;
                    if (Covered(eye, wide, at) <= 0f) { best = k * step; bestEnd = p; break; }
                }
            }
            return bestEnd;
        }

        // ---- what part of the opening a board covers, from the eye ----

        static readonly List<Vector3> poly = new List<Vector3>(16), clipped = new List<Vector3>(16);

        /// <summary>How much of the view through an opening (its four corners, in order round it, world) a board (its
        /// four corners) covers, seen from `eye`: 0 to 1 of the opening's area. The board is cut to the pyramid from the
        /// eye through the opening (it lies in front of the eye only) and what is left is seen on the opening's plane.</summary>
        public static float Covered(Vector3 eye, Vector3[] opening, Vector3[] boardCorners)
        {
            var centre = (opening[0] + opening[1] + opening[2] + opening[3]) * 0.25f;
            poly.Clear(); poly.AddRange(boardCorners);
            for (int i = 0; i < 4 && poly.Count > 0; i++)
            {
                var n = Vector3.Cross(opening[i] - eye, opening[(i + 1) % 4] - eye);
                if (Vector3.Dot(n, centre - eye) < 0f) n = -n;
                Clip(eye, n);
            }
            if (poly.Count < 3) return 0f;
            var normal = Vector3.Cross(opening[1] - opening[0], opening[3] - opening[0]);
            float whole = normal.magnitude, depth = Vector3.Dot(centre - eye, normal);
            Vector3 ax = (opening[1] - opening[0]).normalized, ay = Vector3.Cross(normal / whole, ax);
            float twice = 0f; Vector2 first = default, previous = default;
            for (int i = 0; i < poly.Count; i++)
            {
                float d = Vector3.Dot(poly[i] - eye, normal);
                if (Mathf.Abs(d) < 1e-12f) return 1f;   // through the eye itself
                var q = eye + (poly[i] - eye) * (depth / d) - centre;
                var p = new Vector2(Vector3.Dot(q, ax), Vector3.Dot(q, ay));
                if (i == 0) first = p; else twice += previous.x * p.y - p.x * previous.y;
                previous = p;
            }
            twice += previous.x * first.y - first.x * previous.y;
            return Mathf.Clamp01(Mathf.Abs(twice) * 0.5f / Mathf.Max(1e-12f, whole));
        }

        // Sutherland-Hodgman, one plane through `o`: keeps the side `n` points to
        static void Clip(Vector3 o, Vector3 n)
        {
            clipped.Clear();
            for (int i = 0; i < poly.Count; i++)
            {
                Vector3 a = poly[i], b = poly[(i + 1) % poly.Count];
                float da = Vector3.Dot(n, a - o), db = Vector3.Dot(n, b - o);
                if (da >= 0f) clipped.Add(a);
                if ((da >= 0f) != (db >= 0f)) clipped.Add(a + (b - a) * (da / (da - db)));
            }
            poly.Clear(); poly.AddRange(clipped);
        }
    }
}
