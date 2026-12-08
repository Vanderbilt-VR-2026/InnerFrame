using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace InnerFrame.CafeTerrace.EditorTools
{
    /// <summary>
    /// The fixed check views (CT_Layout.shots: the same cameras as the Blender renders), rendered in the Editor without
    /// Play or a headset, and the counts for the Quest budget. Batch:
    ///   Unity -batchmode -projectPath . -executeMethod InnerFrame.CafeTerrace.EditorTools.CT_Shots.RunBatch -ctOut <dir> -quit
    /// Nothing is saved: the world is spawned into the open scene and the scene is thrown away.
    /// </summary>
    public static class CT_Shots
    {
        [MenuItem("Tools/InnerFrame/Cafe Terrace/Render Check Views")]
        public static void RunMenu() => Run(Path.Combine("Logs", "CT_shots"));

        [MenuItem("Tools/InnerFrame/Cafe Terrace/Check Vincent in Play Mode")]
        public static void CheckMeeting()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (!Application.isPlaying || scene.path != CT_Setup.ScenePath)
                throw new InvalidOperationException("Enter Café Terrace in Play Mode, then run this check.");

            var roots = scene.GetRootGameObjects();
            var talker = roots.SelectMany(r => r.GetComponentsInChildren<SpeechToProxy>()).Single();
            var boot = roots.SelectMany(r => r.GetComponentsInChildren<CT_Bootstrap>()).Single();
            if (boot.Vincent != talker || talker.voice == null || talker.GetComponentInChildren<VG_DialogueUI>() == null)
                throw new InvalidOperationException("Expected the Café actor with one connected voice and the shared dialogue UI.");
            if (boot.World.GetComponentsInChildren<MeshRenderer>().Any(r => r.name == "PH_Vincent" || r.name == "PH_Easel"))
                throw new InvalidOperationException("A stand-in is still visible.");
            var animator = talker.GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman || animator.runtimeAnimatorController == null)
                throw new InvalidOperationException("Vincent's standing rig or controller is missing.");
            var context = talker.QuestionContext?.Invoke("Why does the yellow awning stand out against the blue sky?");
            var easel = talker.QuestionContext?.Invoke("Did you paint this easel?");
            var notes = VincentObjectTalk.Load(scene.name);
            if (notes == null || context == null ||
                !context.Contains(notes.objects.Single(n => n.id == "Terrace").knows) ||
                !context.Contains(notes.objects.Single(n => n.id == "Sky").knows) ||
                easel == null || !easel.Contains(VincentObjectTalk.NotPainted))
                throw new InvalidOperationException("The shared conversation did not resolve the two painted details and the VR easel.");

            Debug.Log($"[CT] Meeting check passed in {scene.name}: one talker, rig, voice, UI and Café context. " +
                $"Head bone at {animator.GetBoneTransform(HumanBodyBones.Head).position:F2}; actor at {talker.transform.position:F2}. " +
                "No microphone or service request was made.");
        }

        public static void RunBatch()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-ctOut");
            Run(i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine("Logs", "CT_shots"));
        }

        static void Run(string outDir)
        {
            Directory.CreateDirectory(outDir);
            var scene = EditorSceneManager.OpenScene(CT_Setup.ScenePath, OpenSceneMode.Single);
            var boot = UnityEngine.Object.FindAnyObjectByType<CT_Bootstrap>();
            if (boot == null) throw new Exception("[CT Shots] No CT_Bootstrap in " + CT_Setup.ScenePath);
            var layout = boot.layout;
            var world = boot.BuildWorld();

            var filters = world.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh != null).ToArray();
            long tris = filters.Sum(f => (long)f.sharedMesh.triangles.Length / 3 * 1);
            int renderers = world.GetComponentsInChildren<MeshRenderer>(true).Length;
            int slots = world.GetComponentsInChildren<MeshRenderer>(true).Sum(r => r.sharedMaterials.Length);
            int materials = world.GetComponentsInChildren<MeshRenderer>(true).SelectMany(r => r.sharedMaterials).Distinct().Count();
            Debug.Log($"CT_COUNT|triangles {tris}|renderers {renderers}|material slots (draw calls at most, before batching) {slots}|materials {materials}");

            var cam = NewCamera(layout);
            foreach (var shot in layout.shots)
            {
                string path = Path.Combine(outDir, shot.name + ".png");
                Render(cam, layout, world, shot, path);
                Debug.Log("CT_SHOT|" + path);
            }
            UnityEngine.Object.DestroyImmediate(cam.gameObject);
            UnityEngine.Object.DestroyImmediate(world.gameObject);
            if (Application.isBatchMode) EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);   // drop it unsaved
        }
        /// <summary>One of the layout's views of a world already built (CT_Bootstrap.BuildWorld), as PNG bytes: the same
        /// camera and settings as the check views. For the perspective frame's picture (CT_FrameSetup).</summary>
        public static byte[] RenderShot(CT_Layout layout, Transform world, CT_Layout.Shot shot)
        {
            var cam = NewCamera(layout);
            byte[] png = Render(cam, layout, world, shot, null);
            UnityEngine.Object.DestroyImmediate(cam.gameObject);
            return png;
        }

        static Camera NewCamera(CT_Layout layout)
        {
            var cam = new GameObject("CT_ShotCamera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = layout.skyHorizon;
            cam.nearClipPlane = 0.05f; cam.farClipPlane = 1000f;
            cam.allowHDR = false;
            return cam;
        }

        static byte[] Render(Camera cam, CT_Layout layout, Transform world, CT_Layout.Shot shot, string path)
        {
            var hidden = world.GetComponentsInChildren<Transform>(true)
                .Where(t => shot.hide.Any(h => t.name.StartsWith(h)) && t.gameObject.activeSelf).Select(t => t.gameObject).ToArray();
            foreach (var go in hidden) go.SetActive(false);
            cam.transform.SetPositionAndRotation(CT_Layout.ToUnity(shot.position) * layout.worldScale, Quaternion.Euler(-shot.pitch, shot.yaw, 0f));
            cam.fieldOfView = shot.verticalFov;
            var rt = new RenderTexture(shot.width, shot.height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(shot.width, shot.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, shot.width, shot.height), 0, 0);
            tex.Apply();
            byte[] png = tex.EncodeToPNG();
            if (path != null) File.WriteAllBytes(path, png);
            RenderTexture.active = null;
            cam.targetTexture = null;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(tex);
            foreach (var go in hidden) go.SetActive(true);
            return png;
        }
    }
}
