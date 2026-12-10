using UnityEngine;

namespace InnerFrame.CafeTerrace
{
    /// <summary>What Vincent tells the visitor when they let go of the trigger. Left, Right, Forward and Back are
    /// where to MOVE, in the visitor's own frame; TurnLeft and TurnRight which way to TURN (with the frame).</summary>
    public enum CT_HintKind { Left, Right, Forward, Back, TurnLeft, TurnRight, Almost, Found }

    /// <summary>
    /// The hint that answers each release of the trigger: which way the visitor should go to stand where the painter
    /// stood.
    ///
    /// THE DIRECTION IS THE VISITOR'S OWN. The offset is PainterPose minus the HEAD position, on the ground, turned
    /// into the head's own yaw frame: x to the visitor's right, y straight ahead of their face. Never world axes and
    /// never Vincent's left and right: "a little to your left" must be the visitor's left whichever way they face.
    /// CT_Checks runs a table of cases at headings 0, 90, 180 and 270 degrees through the frame itself, and checks
    /// that four likely mistakes (world axes, Vincent's frame, turned the wrong way, the vector reversed) each fail it.
    ///
    /// Which kind, in this order:
    ///   Found   the frame says Found (on the spot, facing his way)
    ///   TurnLeft / TurnRight
    ///           within foundRadius, but the frame turned more than foundYawDegrees off his heading. Which way is the
    ///           sign of CT_PerspectiveFrame.TurnBy: the turn that would bring the frame round to his heading, positive
    ///           clockwise seen from above, which is to the visitor's RIGHT whichever way they face (a turn has no
    ///           world axes to get wrong: only its sign). A frame turned right of his heading: "turn to your left".
    ///   Almost  within twice foundRadius
    ///   else    the larger of the two components: Left / Right across, Forward / Back along the face.
    /// Turning comes before Almost, though both are "near": otherwise it could never be said.
    /// The turn is the FRAME's, not the face's: the frame's heading is what Found asks for.
    /// Every distance is in player metres.
    /// </summary>
    public static class CT_FrameHints
    {
        public const float AlmostFactor = 2f;

        // ---- PLACEHOLDER LINES (for Serena to replace) ------------------------------------------------------------
        // Two per kind, so the same words never come twice in a row. Index: (int)CT_HintKind.
        public static readonly string[][] Lines =
        {
            new[] { "A little to your left.", "Step to your left. Just a little." },                     // Left      PLACEHOLDER
            new[] { "A little to your right.", "To your right, a step or two." },                        // Right     PLACEHOLDER
            new[] { "Come forward a few steps.", "Closer. Walk on, straight ahead." },                   // Forward   PLACEHOLDER
            new[] { "Back up a step.", "Too close. Step back a little." },                               // Back      PLACEHOLDER
            new[] { "Turn a little to your left.", "You stand where I stood. Now turn it to your left." },  // TurnLeft  PLACEHOLDER
            new[] { "Turn a little to your right.", "Here, yes. Now turn it to your right." },              // TurnRight PLACEHOLDER
            new[] { "Almost.", "Nearly. One small step." },                                              // Almost    PLACEHOLDER
            new[] { "That's it.", "Yes, there. That is my square." },                                    // Found     PLACEHOLDER
        };
        // -----------------------------------------------------------------------------------------------------------

        public static string Line(CT_HintKind kind, int variant)
        {
            var two = Lines[(int)kind];
            return two[((variant % two.Length) + two.Length) % two.Length];
        }

        /// <summary>The compass heading the visitor's face points, in degrees. Looking straight down (or up) the
        /// forward vector has no heading; then the top of the head points the way the face does (or the opposite).</summary>
        public static float HeadYaw(Transform head)
        {
            Vector3 f = head.forward; f.y = 0f;
            if (f.sqrMagnitude < 0.04f) { f = head.forward.y < 0f ? head.up : -head.up; f.y = 0f; }
            return f.sqrMagnitude > 1e-8f ? Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg : 0f;
        }

        /// <summary>Where `spot` is from `head`, on the ground, in the frame of a face turned `headYaw` degrees: x to
        /// the right, y ahead, in player metres.</summary>
        public static Vector2 SpotFromHead(Vector3 head, float headYaw, Vector3 spot, float metresToWorld)
        {
            Vector3 d = spot - head; d.y = 0f;
            Vector3 local = Quaternion.Euler(0f, -headYaw, 0f) * d;
            return new Vector2(local.x, local.z) / Mathf.Max(1e-4f, metresToWorld);
        }

        /// <summary>The kind of hint for the spot seen from the head (SpotFromHead), with the frame's own verdict
        /// (`found`) and the turn, in degrees, that would bring the frame round to the painter's heading (positive: to
        /// the visitor's right, CT_PerspectiveFrame.TurnBy).</summary>
        public static CT_HintKind Classify(Vector2 spot, bool found, float turnBy, float foundRadius, float foundYawDegrees)
        {
            if (found) return CT_HintKind.Found;
            float d = spot.magnitude;
            if (d <= foundRadius && Mathf.Abs(turnBy) > foundYawDegrees) return turnBy > 0f ? CT_HintKind.TurnRight : CT_HintKind.TurnLeft;
            if (d <= AlmostFactor * foundRadius) return CT_HintKind.Almost;
            if (Mathf.Abs(spot.x) >= Mathf.Abs(spot.y)) return spot.x >= 0f ? CT_HintKind.Right : CT_HintKind.Left;
            return spot.y >= 0f ? CT_HintKind.Forward : CT_HintKind.Back;
        }

        /// <summary>The hint for the frame as it is now: its head, its painter's spot, its verdict.</summary>
        public static CT_HintKind For(CT_PerspectiveFrame frame) => For(frame, out _);

        public static CT_HintKind For(CT_PerspectiveFrame frame, out Vector2 spot)
        {
            spot = Vector2.zero;
            var head = frame.CurrentHead;
            if (head == null || !frame.Bound) return CT_HintKind.Almost;   // nothing to measure from: say nothing wrong
            spot = SpotFromHead(head.position, HeadYaw(head), frame.Target.position, frame.MetresToWorld);
            // 2026-12-10: the frame's heading decides nothing (CT_PerspectiveFrame, THE MAGNET), so no "turn it" hint: a
            // tolerance of 180 degrees never asks for a turn. Classify itself is unchanged
            return Classify(spot, frame.WithinTolerance, frame.TurnBy, frame.foundRadius, 180f);
        }
    }
}
