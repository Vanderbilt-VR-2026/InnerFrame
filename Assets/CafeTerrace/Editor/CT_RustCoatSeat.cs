using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using Object = UnityEngine.Object;

namespace InnerFrame.CafeTerrace.EditorTools
{
    internal static class CT_RustCoatSeat
    {
        // Fit the long split coat and trousers in the posed frame of Chair_19.
        // Keep the seated contact patch and shoes fixed while the chest and head breathe.
        internal static void Fit(CT_CrowdActor actor, string path, float seatTop)
        {
            var probe = Object.Instantiate(actor);
            probe.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var graph = PlayableGraph.Create("Fit rust coat to existing chair");
            var baked = new Mesh();
            try
            {
                var animator = probe.animator;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var clip = AnimationClipPlayable.Create(graph, probe.motion);
                clip.SetTime(probe.phase * probe.motion.length);
                AnimationPlayableOutput.Create(graph, "Seated", animator).SetSourcePlayable(clip);
                graph.Play();
                graph.Evaluate(.001f);
                probe.PlaceSeatedFeet();

                var skin = probe.GetComponentInChildren<SkinnedMeshRenderer>();
                skin.BakeMesh(baked);
                var points = baked.vertices;
                var weights = new BoneWeight[points.Length];
                var bones = Bones(probe);
                var bind = new Matrix4x4[bones.Length];
                for (int i = 0; i < bones.Length; i++)
                    bind[i] = bones[i].worldToLocalMatrix * skin.transform.localToWorldMatrix;
                for (int i = 0; i < points.Length; i++)
                {
                    // BakeMesh has already applied the uniform import scale.
                    var p = skin.transform.position + skin.transform.rotation * points[i];
                    float torso = Smooth(.66f, .86f, p.y);
                    float head = torso * Smooth(1.02f, 1.14f, p.y);
                    weights[i] = new BoneWeight
                    {
                        boneIndex0 = 0, weight0 = 1f - torso,
                        boneIndex1 = 1, weight1 = torso - head,
                        boneIndex2 = 2, weight2 = head
                    };
                    points[i] = skin.transform.InverseTransformPoint(FitClothing(p, seatTop));
                }
                baked.vertices = points;
                baked.bindposes = bind;
                baked.boneWeights = weights;
                baked.RecalculateNormals();
                baked.RecalculateBounds();
                baked.name = "Rust Coat Seated";
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (mesh)
                    EditorUtility.CopySerialized(baked, mesh);
                else
                {
                    mesh = baked;
                    AssetDatabase.CreateAsset(mesh, path);
                }
                var target = actor.GetComponentInChildren<SkinnedMeshRenderer>();
                target.sharedMesh = mesh;
                target.bones = Bones(actor);
                target.rootBone = target.transform;
                target.localBounds = mesh.bounds;
                EditorUtility.SetDirty(mesh);
            }
            finally
            {
                graph.Destroy();
                if (!EditorUtility.IsPersistent(baked)) Object.DestroyImmediate(baked);
                Object.DestroyImmediate(probe.gameObject);
            }
        }

        static Transform[] Bones(CT_CrowdActor actor) => new[]
        {
            actor.transform,
            actor.animator.GetBoneTransform(HumanBodyBones.Chest),
            actor.animator.GetBoneTransform(HumanBodyBones.Head)
        };

        static float Smooth(float from, float to, float value) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, value));

        static Vector3 FitClothing(Vector3 p, float top)
        {
            float forward = Smooth(-.12f, .20f, p.z);
            float lowerLeg = 1f - Smooth(.47f, .66f, p.y);
            p.z += .06f * lowerLeg * forward;
            p.y += .11f * forward * Smooth(0f, .35f, p.y) * (1f - Smooth(.42f, .66f, p.y));

            // Round the transition from the seat surface to the fabric over the front rim.
            float overSeat = 1f - Smooth(.203f, .271f, p.z);
            float gap = top + .0013f - p.y;
            float lift = .5f * (gap + Mathf.Sqrt(gap * gap + .012f * .012f));
            p.y += overSeat * Smooth(.09f, .26f, p.y) * lift;
            return p;
        }
    }
}
