using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace InnerFrame.CafeTerrace.EditorTools
{
    [InitializeOnLoad]
    public static class CT_CrowdReview
    {
        const string Session = "CT.CrowdReview";
        const string Folder = "Logs/CrowdReview/";
        static int samples;
        static float started, next;
        static readonly Dictionary<string,Quaternion> initial = new();
        static readonly Dictionary<string,float> change = new();
        static readonly Dictionary<string,Vector2> clearance = new();
        static float walkEnded, startingZ;
        static int rustChairSamples;
        static CT_CrowdReview() => EditorApplication.update += Tick;

        public static void Run()
        {
            CT_CrowdSetup.Build();
            RunInstalled();
        }

        public static void RunInstalled()
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Folder+"runtime.txt", "CafeTerrace Play Mode\n");
            EditorSceneManager.OpenScene(CT_Setup.ScenePath);
            SessionState.SetBool(Session,true);
            EditorApplication.EnterPlaymode();
        }

        static void Tick()
        {
            if (!SessionState.GetBool(Session,false) || !EditorApplication.isPlaying || Time.frameCount < 3) return;
            try
            {
                var cafe = Object.FindAnyObjectByType<CT_Bootstrap>();
                if (!cafe || !cafe.World) throw new Exception("Missing running Cafe world");
                var root = cafe.World.Find("CT_CafeCrowd");
                var actors = root.GetComponentsInChildren<CT_CrowdActor>();
                if (actors.Length != 11 || root.childCount != 13) throw new Exception("Incorrect cast");
                if (samples == 0) started = Time.time;
                if (Time.time < next) return;
                next = Time.time + .12f;
                foreach (var actor in actors)
                {
                    var bone = actor.animator.GetBoneTransform(actor.arrivalIdle ? HumanBodyBones.LeftFoot : HumanBodyBones.Chest);
                    if (!initial.ContainsKey(actor.name)) { initial[actor.name] = bone.rotation; change[actor.name] = 0; }
                    change[actor.name] = Mathf.Max(change[actor.name], Quaternion.Angle(initial[actor.name],bone.rotation));
                }
                var youth=actors.Single(a=>a.arrivalIdle);
                if (samples==0) startingZ=youth.transform.localPosition.z;
                if (walkEnded==0 && youth.transform.localPosition.z >= 11.149f) walkEnded=Time.time-started;
                if (samples == 0) CaptureFurniture(cafe.World);
                if (samples % 3 == 0)
                    foreach (var actor in actors.Where(a=>a.plantSeatedFeet || a.name=="CarriageDriver"))
                        MeasureContact(actor,cafe.World);
                samples++;
                if (Time.time-started < 9f) return;
                foreach (var actor in actors)
                {
                    var skin=actor.GetComponentInChildren<SkinnedMeshRenderer>();
                    var baked=new Mesh();
                    skin.BakeMesh(baked);
                    var vertices=baked.vertices.Select(v=>cafe.World.InverseTransformPoint(skin.transform.position + skin.transform.rotation * v)).ToArray();
                    Object.DestroyImmediate(baked);
                    File.AppendAllText(Folder+"runtime.txt",$"{actor.name} {actor.motion.name} bones={skin.bones.Length} triangles={skin.sharedMesh.GetIndexCount(0)/3} hip={cafe.World.InverseTransformPoint(actor.animator.GetBoneTransform(HumanBodyBones.Hips).position):F3} knee={cafe.World.InverseTransformPoint(actor.animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg).position):F3} position={actor.transform.localPosition:F3} minY={vertices.Min(p=>p.y):F3} maxY={vertices.Max(p=>p.y):F3} angularChange={change[actor.name]:F2}\n");
                }
                var driver=actors.Single(a=>a.name=="CarriageDriver").animator;
                Vector3 Joint(HumanBodyBones b) => cafe.World.InverseTransformPoint(driver.GetBoneTransform(b).position);
                var hip=Joint(HumanBodyBones.Hips);
                var knees=(Joint(HumanBodyBones.LeftLowerLeg)+Joint(HumanBodyBones.RightLowerLeg))*.5f;
                var head=Joint(HumanBodyBones.Head);
                var horse=root.Find("CT_DraftHorse").GetComponent<MeshFilter>().sharedMesh.bounds.center;
                float facing=Vector3.Dot(Vector3.ProjectOnPlane(knees-hip,Vector3.up).normalized,Vector3.ProjectOnPlane(horse-hip,Vector3.up).normalized);
                File.AppendAllText(Folder+"runtime.txt",$"Driver toward horse dot={facing:F4}, head={head:F3}, front roof edge z=20.04, head-to-edge={20.04f-head.z:F3} layout metres, cushion top=1.246.\n");
                File.AppendAllText(Folder+"runtime.txt", $"Rust coat against full chair mesh: {rustChairSamples} samples without crossings.\n");
                foreach (var entry in clearance)
                    File.AppendAllText(Folder+"runtime.txt",$"{entry.Key}: clearance range [{entry.Value.x:F4}, {entry.Value.y:F4}] layout metres\n");
                File.AppendAllText(Folder+"runtime.txt",$"Walk first sample z={startingZ:F3}, arrived z={youth.transform.localPosition.z:F3} after {walkEnded:F2}s.\n");
                var shot=cafe.layout.shots.Single(s=>s.name=="painting");
                Take(cafe,"painter",CT_Layout.ToUnity(shot.position),Quaternion.Euler(-shot.pitch,shot.yaw,0),shot.verticalFov,900,1125);
                var side=new Vector3(2.6f,1.85f,3.5f);
                Take(cafe,"side",side,Quaternion.LookRotation(new Vector3(-2.5f,1,7)-side),65,1440,900);
                if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CT_REVIEW_GEOMETRY")))
                {
                    foreach (var patron in actors.Where(a => a.plantSeatedFeet && a.name != "CarriageDriver"))
                    {
                        var seat = patron.transform.localPosition;
                        var eye = seat + new Vector3(1.45f, 1.02f, -.50f);
                        Take(cafe, "seat-" + patron.name, eye,
                            Quaternion.LookRotation(seat + Vector3.up * .74f - eye), 55, 640, 720);
                    }
                    var rust = actors.Single(a => a.name == "03_rust_coat_patron").transform;
                    var lookAt = rust.localPosition + Vector3.up * .64f;
                    var rearEye = lookAt + rust.localRotation * new Vector3(-1.15f, .36f, -1.35f);
                    Take(cafe, "rust-rear-quarter", rearEye, Quaternion.LookRotation(lookAt-rearEye), 55, 720, 720);
                }
                // Exactly side-on to the shaft axis. Keep the front box and the whole horse in frame.
                var profile=Quaternion.LookRotation(Vector3.left, Vector3.up);
                Take(cafe,"carriage-profile",new Vector3(3.35f,1.18f,19.60f),profile,49,1920,900);
                Take(cafe,"driver-profile",new Vector3(1.65f,1.50f,19.64f),profile,41,1400,900);
                var street=new Vector3(2.25f,1.75f,15.60f);
                Take(cafe,"carriage",street,Quaternion.LookRotation(new Vector3(-.2f,1,19.85f)-street),65,1200,800);
                File.AppendAllText(Folder+"runtime.txt",$"{samples} samples in {Time.time-started:F2}s; scaled world={cafe.World.localScale.x}; active crowd placeholders={cafe.World.Find("CT_Placeholders").GetComponentsInChildren<Renderer>().Count(r=>r.name.StartsWith("PH_Customer") || r.name.StartsWith("PH_Pedestrian") || r.name=="PH_Waiter" || r.name=="PH_CarriageAndHorse")}\n");
                if (change.Values.Any(angle=>angle < .05f) || facing < .9f) throw new InvalidOperationException("Crowd pose or driver heading failed");
                Finish(0);
            }
            catch(Exception e) { Debug.LogException(e); Finish(1); }
        }

        static void MeasureContact(CT_CrowdActor actor, Transform world)
        {
            var skin = actor.GetComponentInChildren<SkinnedMeshRenderer>();
            var mesh = new Mesh();
            try
            {
                skin.BakeMesh(mesh);
                var verts = mesh.vertices.Select(v=>world.InverseTransformPoint(skin.transform.position+skin.transform.rotation*v)).ToArray();
                Vector3 Joint(HumanBodyBones b) => world.InverseTransformPoint(actor.animator.GetBoneTransform(b).position);
                if (samples % 6 == 0 && actor.plantSeatedFeet)
                    SaveGeometry(actor.name + samples, verts, mesh.triangles);
                if (actor.name == "03_rust_coat_patron" && samples % 6 == 0)
                {
                    CheckChairContact(world, verts, mesh.triangles);
                    rustChairSamples++;
                }
                var hip = Joint(HumanBodyBones.Hips);
                float floor = actor.transform.localPosition.y;
                float seat = CT_CrowdSetup.SeatSurface(verts,mesh.triangles,hip,floor+.22f);
                Track(actor.name+" seat",seat-(floor+.45616f));
                if (!actor.plantSeatedFeet) return;
                var left=Joint(HumanBodyBones.LeftFoot);
                var right=Joint(HumanBodyBones.RightFoot);
                float leftSole=float.PositiveInfinity, rightSole=float.PositiveInfinity;
                foreach (var v in verts)
                {
                    if ((v-left).sqrMagnitude < (v-right).sqrMagnitude) leftSole=Mathf.Min(leftSole,v.y);
                    else rightSole=Mathf.Min(rightSole,v.y);
                }
                float footSurface = actor.name == "CarriageDriver" ? .833f : floor;
                Track(actor.name+" left shoe",leftSole-footSurface);
                Track(actor.name+" right shoe",rightSole-footSurface);
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        // Test the posed garment edges against both sides of the actual chair, including the seat.
        static void CheckChairContact(Transform world, Vector3[] verts, int[] indices)
        {
            var filter = world.Find("CT_Chairs").GetComponentInChildren<MeshFilter>();
            var chair = filter.gameObject.AddComponent<MeshCollider>();
            try
            {
                chair.sharedMesh = filter.sharedMesh;
                Physics.SyncTransforms();
                var vertices = verts.Select(world.TransformPoint).ToArray();
                for (int i = 0; i < indices.Length; i += 3)
                {
                    for (int edge = 0; edge < 3; edge++)
                    {
                        var a = vertices[indices[i + edge]];
                        var b = vertices[indices[i + (edge + 1) % 3]];
                        var delta = b - a;
                        float length = delta.magnitude;
                        if (length < .00001f) continue;
                        var direction = delta / length;
                        if (chair.Raycast(new Ray(a, direction), out _, length) ||
                            chair.Raycast(new Ray(b, -direction), out _, length))
                            throw new InvalidDataException($"Rust coat crosses the chair at playback sample {samples}.");
                    }
                }
            }
            finally { Object.DestroyImmediate(chair); }
        }

        static void CaptureFurniture(Transform world)
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CT_REVIEW_GEOMETRY"))) return;
            foreach (var name in new[] {"CT_Tables","CT_Chairs"})
            {
                var filter=world.Find(name).GetComponentInChildren<MeshFilter>();
                using var data=UnityEditor.MeshUtility.AcquireReadOnlyMeshData(filter.sharedMesh);
                var mesh=data[0];
                using var vertices=new Unity.Collections.NativeArray<Vector3>(mesh.vertexCount,Unity.Collections.Allocator.Temp);
                mesh.GetVertices(vertices);
                var indices=new List<int>();
                for (int i=0;i<mesh.subMeshCount;i++)
                {
                    using var sub=new Unity.Collections.NativeArray<int>(mesh.GetSubMesh(i).indexCount,Unity.Collections.Allocator.Temp);
                    mesh.GetIndices(sub,i);
                    indices.AddRange(sub.ToArray());
                }
                SaveGeometry(name,vertices.ToArray().Select(v=>world.InverseTransformPoint(filter.transform.TransformPoint(v))).ToArray(),indices.ToArray());
            }
        }

        static void SaveGeometry(string name, Vector3[] verts, int[] indices)
        {
            var folder=Environment.GetEnvironmentVariable("CT_REVIEW_GEOMETRY");
            if (string.IsNullOrEmpty(folder)) return;
            Directory.CreateDirectory(folder);
            using var file=new BinaryWriter(File.Create(Path.Combine(folder,name+".mesh")));
            file.Write(verts.Length);
            file.Write(indices.Length);
            foreach (var v in verts) { file.Write(v.x); file.Write(v.y); file.Write(v.z); }
            foreach (var i in indices) file.Write(i);
        }

        static void Track(string name,float value)
        {
            if (!clearance.TryGetValue(name,out var span)) span=new Vector2(value,value);
            clearance[name]=new Vector2(Mathf.Min(span.x,value),Mathf.Max(span.y,value));
        }

        static void Finish(int code)
        {
            SessionState.EraseBool(Session);
            EditorApplication.Exit(code);
        }

        static void Take(CT_Bootstrap cafe,string name,Vector3 eye,Quaternion rotation,float fov,int width,int height)
        {
            var cam=new GameObject("Review camera").AddComponent<Camera>();
            cam.transform.SetPositionAndRotation(cafe.World.TransformPoint(eye),rotation);
            cam.clearFlags=CameraClearFlags.SolidColor;
            cam.backgroundColor=cafe.layout.skyHorizon;
            cam.fieldOfView=fov;
            cam.nearClipPlane=.03f;
            var target=RenderTexture.GetTemporary(width,height,24);
            var previous=RenderTexture.active;
            var image=new Texture2D(width,height,TextureFormat.RGB24,false);
            try
            {
                cam.targetTexture=target;
                cam.Render();
                RenderTexture.active=target;
                image.ReadPixels(new Rect(0,0,width,height),0,0);
                image.Apply();
                File.WriteAllBytes(Folder+name+".png",image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active=previous;
                cam.targetTexture=null;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(image);
                Object.DestroyImmediate(cam.gameObject);
            }
        }
    }
}
