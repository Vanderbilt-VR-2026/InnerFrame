using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace InnerFrame.CafeTerrace
{
    /// <summary>
    /// The golden ghost of the perspective frame (2026-12-10): after the second wrong plant in a visit
    /// (CT_FrameQuest.GhostAfterMisses), the frame's own shape stands, in gold, exactly where a right plant stands. One
    /// object carries both answers: where (on the ground, just ahead of the painter's spot) and which way (facing his
    /// heading, so the visitor looking through it looks the way he painted). Once made it stays for the visit.
    ///
    /// THE POSE is CT_PerspectiveFrame.FoundPose, the one a right plant settles to: on the ground FoundAhead (0.45 player
    /// m) in front of the painter's spot, facing his heading, stood by the frame's own CT_FrameCarry.StandPose.
    ///
    /// THE LOOK is gold, this project's "this is the way" colour: the frame's own found edge (CT_PerspectiveFrame.foundEdge),
    /// added over what is behind it and breathing slowly. The shader is the Café's own lantern glass
    /// (InnerFrame/CafeTerrace/Glass: additive, both sides, no depth write, stereo instancing), already in the build through
    /// CT_LanternGlass.mat: no new shader and no material asset. The meshes are the frame's own Model's, so a new model of
    /// the frame gives a new ghost.
    ///
    /// IT CANNOT STOP A GRAB: no collider (XRI's casters and every physics ray go through it), no canvas and no panel
    /// (VG_PanelInteraction refuses a grab only for a ray across a shown panel), not an interactable, on the Ignore Raycast
    /// layer. CT_GuidanceCheck asks all of that; CT_GuidancePlayCheck grabs the frame and the cup through it.
    /// </summary>
    public class CT_FrameGhost : MonoBehaviour
    {
        public const string ShaderName = "InnerFrame/CafeTerrace/Glass";
        const int IgnoreRaycastLayer = 2;
        static readonly int ColorId = Shader.PropertyToID("_Color");

        [Tooltip("How much of the gold is added at the middle of a breath.")] public float brightness = 0.55f;
        [Tooltip("How far the gold breathes either side of brightness.")] public float breathe = 0.2f;
        [Tooltip("Seconds per breath.")] public float period = 2.4f;

        public Color Gold { get; private set; }
        public Material Material { get; private set; }
        /// <summary>The root pose it was made at: the found pose.</summary>
        public Pose Pose { get; private set; }
        public int Parts { get; private set; }
        float clock;

        /// <summary>The ghost of `frame` at its found pose, under `parent`. Null (with a warning) when there is no ground
        /// there or the shader is not in the build.</summary>
        public static CT_FrameGhost Make(CT_PerspectiveFrame frame, Transform parent)
        {
            var carry = frame != null ? frame.Carry : null;
            if (carry == null || !frame.FoundPose(out var pose))
            {
                Debug.LogWarning("[CT] No ground where a right plant stands: no golden ghost.", frame);
                return null;
            }
            var shader = Shader.Find(ShaderName);
            if (shader == null) { Debug.LogWarning($"[CT] No shader {ShaderName}: no golden ghost.", frame); return null; }

            var go = new GameObject("CT_FrameGhost") { layer = IgnoreRaycastLayer };
            go.transform.SetPositionAndRotation(pose.position, pose.rotation);
            go.transform.localScale = carry.transform.lossyScale;
            if (parent != null) go.transform.SetParent(parent, true);
            var ghost = go.AddComponent<CT_FrameGhost>();
            ghost.Pose = pose;
            ghost.Gold = frame.foundEdge;
            ghost.Material = new Material(shader) { name = "CT_FrameGhost (made at runtime)" };

            var root = carry.transform;
            var model = root.Find("Model") ?? root;
            foreach (var drawn in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                var filter = drawn.GetComponent<MeshFilter>();
                if (!drawn.enabled || filter == null || filter.sharedMesh == null) continue;
                var part = new GameObject(drawn.name) { layer = IgnoreRaycastLayer };
                part.transform.SetParent(go.transform, false);
                part.transform.localPosition = root.InverseTransformPoint(drawn.transform.position);
                part.transform.localRotation = Quaternion.Inverse(root.rotation) * drawn.transform.rotation;
                Vector3 s = drawn.transform.lossyScale, r = root.lossyScale;
                part.transform.localScale = new Vector3(s.x / r.x, s.y / r.y, s.z / r.z);
                part.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                var paint = part.AddComponent<MeshRenderer>();
                paint.sharedMaterials = Enumerable.Repeat(ghost.Material, filter.sharedMesh.subMeshCount).ToArray();
                paint.shadowCastingMode = ShadowCastingMode.Off;
                paint.receiveShadows = false;
                paint.lightProbeUsage = LightProbeUsage.Off;
                paint.reflectionProbeUsage = ReflectionProbeUsage.Off;
                ghost.Parts++;
            }
            ghost.Breathe(0f);
            return ghost;
        }

        void Update() => Breathe(Time.deltaTime);

        /// <summary>`dt` seconds on: the gold added now (also what the checks call in edit mode).</summary>
        public void Breathe(float dt)
        {
            clock += dt;
            float k = brightness + breathe * Mathf.Sin(clock * 2f * Mathf.PI / Mathf.Max(0.1f, period));
            if (Material != null) Material.SetColor(ColorId, new Color(Gold.r * k, Gold.g * k, Gold.b * k, 1f));
        }

        void OnDestroy()
        {
            if (Material == null) return;
            if (Application.isPlaying) Destroy(Material); else DestroyImmediate(Material);
        }
    }
}
