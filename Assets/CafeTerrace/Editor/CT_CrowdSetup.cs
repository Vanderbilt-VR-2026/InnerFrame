using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using Object = UnityEngine.Object;

namespace InnerFrame.CafeTerrace.EditorTools
{
    public static class CT_CrowdSetup
    {
        const string Source = "Assets/CafeTerrace/Crowd/";
        const string Output = "Assets/CafeTerrace/Resources/";
        const float SeatHeight = .45616f;

        [MenuItem("Tools/InnerFrame/Cafe Terrace/Rebuild Crowd")]
        public static void Build()
        {
            if (!AssetDatabase.IsValidFolder(Output.TrimEnd('/')))
                AssetDatabase.CreateFolder("Assets/CafeTerrace", "Resources");
            foreach (var name in new[] { "SittingIdle", "Walking", "Waiter" })
            {
                var importer = (ModelImporter)AssetImporter.GetAtPath(Source + name + ".fbx");
                var clips = importer.defaultClipAnimations;
                string label = name == "Waiter" ? "Idle" : name;
                if (importer.clipAnimations.Any(c => c.name == label && c.loopTime)) continue;
                foreach (var clip in clips)
                {
                    clip.name = label;
                    clip.loopTime = true;
                    clip.lockRootRotation = clip.lockRootHeightY = true;
                    clip.lockRootPositionXZ = name != "Walking";
                    clip.keepOriginalPositionY = clip.keepOriginalOrientation = true;
                }
                importer.clipAnimations = clips;
                importer.SaveAndReimport();
            }
            var crowd = new GameObject("CT_CafeCrowd");
            try
            {
                var layout = AssetDatabase.LoadAssetAtPath<CT_Layout>("Assets/CafeTerrace/CT_Layout.asset");
                Vector3 Place(string name) => CT_Layout.ToUnity(layout.objects.Single(p => p.name == name).position);
                var sit = Clip("SittingIdle");
                var idle = Clip("Waiter");
                var walk = Clip("Walking");
                string Model(int id) => Path.GetFileNameWithoutExtension(Directory.GetFiles(Source, $"{id:D2}_*.fbx").Single());
                // Offsets are measured from the chair center in Cafe layout space.
                CT_CrowdActor Seated(int id, string chair, float offsetX, float offsetZ, float yaw,
                    float phase, float height = 1.28f, string name = null, float seatHeight = SeatHeight)
                {
                    var pelvis = Place(chair) + new Vector3(offsetX, 0, offsetZ);
                    return Actor(crowd, Model(id), sit, pelvis, yaw, height, phase, true, null, name, seatHeight);
                }
                Seated(1, "Chair_01", -0.05674f, -0.06860f, 149.7519f, 0.05f);
                Seated(2, "Chair_16", 0.11716f, -0.01062f, 165.5431f, 0.42f, height: 1.1648f);
                var rust = Seated(3, "Chair_19", -.0306f, -.0583f, 149f, .71f, height: 1.1264f, seatHeight: SeatHeight - .014f);
                CT_RustCoatSeat.Fit(rust, Source + "RustCoatSeated.asset", SeatHeight);
                Seated(1, "Chair_04", 0.12984f, -0.13538f, 218.5154f, 0.65f, name: "RearDark");
                Seated(2, "Chair_06", -0.00917f, -0.09672f, 175.7292f, 0.92f, name: "RearTan");
                Actor(crowd, Model(4), walk, new Vector3(0,0,9.5f), 0, 1.25f, 0, false, idle);
                Actor(crowd, Model(5), idle, new Vector3(1.3f,0,11), 142, 1.70f, .23f);
                Actor(crowd, Model(6), idle, new Vector3(1.9f,0,10.8f), 285, 1.64f, .58f);
                Actor(crowd, Model(7), idle, new Vector3(.5f,0,12.2f), 195, 1.66f, .81f);
                Actor(crowd, "Waiter", idle, new Vector3(-4.04f, .12f, 5.44f), 215, 1.70f, 0);
                Actor(crowd, Model(1), sit, new Vector3(-.20f,1.246f-SeatHeight,19.74f), 180, 1.28f, .84f,
                    true, null, "CarriageDriver");
                Parked(crowd, "CT_DraftHorse");
                Parked(crowd, "CT_GreenCarriage");
                PrefabUtility.SaveAsPrefabAsset(crowd, Output + "CT_CafeCrowd.prefab", out var ok);
                if (!ok) throw new InvalidOperationException("Crowd prefab save failed");
                AssetDatabase.SaveAssets();
            }
            finally { Object.DestroyImmediate(crowd); }
        }

        static AnimationClip Clip(string file) => AssetDatabase.LoadAllAssetsAtPath(Source + file + ".fbx")
            .OfType<AnimationClip>().Single(c => c.humanMotion && !c.name.StartsWith("__preview__"));

        static Material Paint(string model, bool driver = false)
        {
            string path = Source + (driver ? "CarriageDriver" : model) + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Source + model + ".jpg");
            mat.color = driver ? new Color(.61f,.66f,.71f) : new Color(.92f,.88f,.82f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static CT_CrowdActor Actor(GameObject crowd, string model, AnimationClip clip, Vector3 at, float yaw,
            float height, float phase, bool seated = false, AnimationClip arrival = null, string variant = null, float seatHeight = SeatHeight)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Source + model + ".fbx");
            var anchor = new GameObject(variant ?? model);
            anchor.transform.SetParent(crowd.transform, false);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(source, anchor.transform);
            var actor = anchor.AddComponent<CT_CrowdActor>();
            actor.animator = instance.GetComponentInChildren<Animator>();
            actor.motion = clip;
            actor.phase = phase;
            actor.arrivalIdle = arrival;
            bool driver = variant == "CarriageDriver";
            var material = Paint(model, driver);
            material.shader = Shader.Find("InnerFrame/CafeTerrace/CrowdPaint");
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Source + model + ".jpg"));
            material.SetColor("_BaseColor", driver ? new Color(.76f,.81f,.90f) : Color.white);
            var layout = AssetDatabase.LoadAssetAtPath<CT_Layout>("Assets/CafeTerrace/CT_Layout.asset");
            var lamp = CT_Layout.ToUnity(layout.flame) * layout.worldScale;
            material.SetVector("_Lamp", new Vector4(lamp.x, lamp.y, lamp.z, 4f * layout.worldScale));
            foreach (var skin in instance.GetComponentsInChildren<SkinnedMeshRenderer>())
                skin.sharedMaterial = material;

            // Measure the posed skin on a disposable instance. Keep the prefab skeleton at bind pose.
            var probe = Object.Instantiate(source);
            var graph = PlayableGraph.Create("Measure crowd placement");
            var mesh = new Mesh();
            try
            {
                var animator = probe.GetComponentInChildren<Animator>();
                if (!animator || !animator.isHuman || !animator.avatar.isValid)
                    throw new InvalidDataException("Invalid humanoid on " + model);
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var sample = AnimationClipPlayable.Create(graph, clip);
                sample.SetTime(phase * clip.length);
                AnimationPlayableOutput.Create(graph, model, animator).SetSourcePlayable(sample);
                graph.Play();
                graph.Evaluate(.001f);
                Vector3 Bone(HumanBodyBones bone) => animator.GetBoneTransform(bone).position;
                var hips = Bone(HumanBodyBones.Hips);
                var foot = .5f*(Bone(HumanBodyBones.LeftFoot)+Bone(HumanBodyBones.RightFoot));
                var heading = seated ? .5f*(Bone(HumanBodyBones.LeftLowerLeg)+Bone(HumanBodyBones.RightLowerLeg))-hips :
                    .5f*(Bone(HumanBodyBones.LeftToes)+Bone(HumanBodyBones.RightToes))-foot;
                var skin = probe.GetComponentInChildren<SkinnedMeshRenderer>();
                skin.BakeMesh(mesh);
                var verts = mesh.vertices.Select(v => skin.transform.TransformPoint(v)).ToArray();
                float floor = verts.Min(v => v.y);
                float span = verts.Max(v => v.y) - floor;
                float scale = height / span;
                var center = seated ? hips : foot;
                center.y = floor;
                if (seated)
                {
                    var seat = SeatSurface(verts, mesh.triangles, hips, floor + span*.18f);
                    center.y = seat - seatHeight / scale;
                    {
                        var left = Bone(HumanBodyBones.LeftFoot);
                        var right = Bone(HumanBodyBones.RightFoot);
                        float Sole(Vector3 ankle, Vector3 other) => verts
                            .Where(v => (v-ankle).sqrMagnitude < (v-other).sqrMagnitude)
                            .Min(v => v.y);
                        actor.plantSeatedFeet = true;
                        actor.ankleHeights = new Vector2(left.y-Sole(left,right), right.y-Sole(right,left))*scale;
                        if (variant == "CarriageDriver") actor.ankleHeights += Vector2.one*(.833f-at.y);
                    }
                }
                var turn = Quaternion.Euler(0, -Mathf.Atan2(heading.x,heading.z)*Mathf.Rad2Deg, 0);
                instance.transform.localRotation = turn * source.transform.rotation;
                instance.transform.localScale = source.transform.localScale * scale;
                instance.transform.localPosition = turn * ((source.transform.position - center) * scale);
                anchor.transform.SetLocalPositionAndRotation(at, Quaternion.Euler(0,yaw,0));
                Debug.Log($"CT_FIT {anchor.name} posed height={span*scale:F3} sole={at.y:F3} at={at:F3}");
            }
            finally { graph.Destroy(); Object.DestroyImmediate(mesh); Object.DestroyImmediate(probe); }
            return actor;
        }

        // Lowest clothing surface on the vertical line through the pelvis, above the shins.
        internal static float SeatSurface(Vector3[] verts, int[] indices, Vector3 pelvis, float lowerBound)
        {
            float seat = float.PositiveInfinity;
            for (int i = 0; i < indices.Length; i += 3)
            {
                var a = verts[indices[i]];
                var ab = verts[indices[i+1]] - a;
                var ac = verts[indices[i+2]] - a;
                float det = ab.x * ac.z - ab.z * ac.x;
                if (Mathf.Abs(det) < 1e-9f) continue;
                var delta = pelvis-a;
                float u = (delta.x*ac.z-delta.z*ac.x)/det;
                float v = (ab.x*delta.z-ab.z*delta.x)/det;
                if (u < 0 || v < 0 || u+v > 1) continue;
                float y = a.y+u*ab.y+v*ac.y;
                if (y >= lowerBound) seat = Mathf.Min(y,seat);
            }
            if (float.IsInfinity(seat)) throw new InvalidDataException("No seat surface under pelvis");
            return seat;
        }

        static void Parked(GameObject crowd, string name)
        {
            using var reader = new BinaryReader(File.OpenRead(Source + name + ".bytes"));
            var points = new Vector3[reader.ReadInt32()];
            var indices = new int[reader.ReadInt32()];
            var uv = new Vector2[points.Length];
            for (int i=0; i<points.Length; i++) points[i] = new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
            for (int i=0; i<uv.Length; i++) uv[i] = new Vector2(reader.ReadSingle(),reader.ReadSingle());
            for (int i=0; i<indices.Length; i++) indices[i] = reader.ReadInt32();
            var path = Source + name + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!mesh) { mesh = new Mesh {name = name}; AssetDatabase.CreateAsset(mesh, path); }
            mesh.Clear();
            mesh.vertices = points;
            mesh.uv = uv;
            mesh.triangles = indices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            var item = new GameObject(name);
            item.transform.SetParent(crowd.transform, false);
            item.AddComponent<MeshFilter>().sharedMesh = mesh;
            var paint = Paint(name);
            paint.SetFloat("_Cull",0);
            item.AddComponent<MeshRenderer>().sharedMaterial = paint;
        }
    }
}
