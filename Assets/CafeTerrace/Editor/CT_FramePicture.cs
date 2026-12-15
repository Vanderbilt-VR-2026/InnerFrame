using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace InnerFrame.CafeTerrace.EditorTools
{
    /// <summary>
    /// The picture in the perspective frame's opening (Textures/CT_FramePainting.png), rendered in PLAY MODE: the
    /// layout's "painting" view from the painter's own eye, with the same camera as the check views (CT_Shots), of the
    /// scene as the visitor has it, crowd and all.
    ///
    /// Why Play mode: in edit mode the crowd stands in its bind pose (arms out), so the picture used to leave it out,
    /// and the people on the terrace, where the eye goes in this composition, vanished through the frame and came back
    /// around it. Only Play animates them (CT_CrowdActor). So this enters Play, steps game time at a fixed 60 per second
    /// (the poses then depend on the frame count, not on how fast the editor runs), waits until every crowd member has
    /// stopped moving for SettleSeconds (the youth walks in first) and RenderAtSeconds have passed, and renders.
    /// The crowd is not frozen: seated and standing, they keep their idle loops, so the picture is one moment of them.
    ///
    /// Left out of the picture: the frame itself, every canvas (captions, hints, buttons) and the player's rig, which
    /// are not part of what the painter saw; and the view's own list (CT_Layout.shots: the stand-ins).
    ///
    /// Two skies, two pictures: it writes the picture of the sky it rendered against. With CT_NightSky's switch on
    /// (Resources/CT_NightSky.prefab), Textures/CT_FramePaintingNightSky.png; with it off, Textures/CT_FramePainting.png.
    /// After rendering the night one for the first time, Build Prefab again so the switch's prefab references it.
    /// Menu: Tools > InnerFrame > Cafe Terrace > Perspective Frame > Render Picture in Play Mode. Batch (no -quit: it
    /// exits by itself, 0 when the picture is written, 1 if not):
    ///   Unity -batchmode -projectPath . -executeMethod InnerFrame.CafeTerrace.EditorTools.CT_FramePicture.RenderBatch
    /// </summary>
    [InitializeOnLoad]
    public static class CT_FramePicture
    {
        public const int FramesPerSecond = 60;
        public const float RenderAtSeconds = 8f;   // game seconds: the youth has walked in and settled by about 3
        public const float SettleSeconds = 1f;     // every crowd member still (its root has not moved) for this long
        public const float GiveUpSeconds = 40f;
        const float Still = 1e-4f;                 // metres

        const string StageKey = "CT.FramePicture.stage", BatchKey = "CT.FramePicture.batch", FailedKey = "CT.FramePicture.failed";
        const string PathKey = "CT.FramePicture.path";
        enum Stage { None, Rendering, Importing }

        static readonly Dictionary<int, Vector3> lastPositions = new Dictionary<int, Vector3>();
        static float stillSince;
        static double waitingSince;

        static Stage Now { get => (Stage)SessionState.GetInt(StageKey, 0); set => SessionState.SetInt(StageKey, (int)value); }

        static CT_FramePicture()
        {
            if (Now != Stage.None) EditorApplication.update += Tick;   // again after each domain reload (into and out of Play)
        }

        [MenuItem("Tools/InnerFrame/Cafe Terrace/Perspective Frame/Render Picture in Play Mode")]
        public static void Render() => Begin(false);

        public static void RenderBatch() => Begin(true);

        static void Begin(bool batch)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("[CT Frame] Leave Play mode first: this enters it itself.");
            if (!batch && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(CT_Setup.ScenePath, OpenSceneMode.Single);
            SessionState.SetBool(BatchKey, batch);
            SessionState.SetBool(FailedKey, false);
            Now = Stage.Rendering;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            EditorApplication.EnterPlaymode();
        }

        static void Tick()
        {
            try
            {
                switch (Now)
                {
                    case Stage.Rendering:
                        if (EditorApplication.isPlaying) RenderWhenSettled();
                        else if (!EditorApplication.isPlayingOrWillChangePlaymode) Fail("Play mode did not start");
                        return;
                    case Stage.Importing:
                        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                        CT_FrameSetup.ImportPainting(SessionState.GetString(PathKey, CT_FrameSetup.PaintingPath));
                        Done(SessionState.GetBool(FailedKey, false) ? 1 : 0);
                        return;
                    default:
                        EditorApplication.update -= Tick;
                        return;
                }
            }
            catch (Exception e) { Debug.LogException(e); Fail(e.Message); }
        }

        static void RenderWhenSettled()
        {
            if (Time.captureFramerate != FramesPerSecond) Time.captureFramerate = FramesPerSecond;
            if (waitingSince == 0) waitingSince = EditorApplication.timeSinceStartup;
            if (Time.time > GiveUpSeconds || EditorApplication.timeSinceStartup - waitingSince > GiveUpSeconds * 10)
            { Fail($"the crowd did not settle within {GiveUpSeconds} game seconds"); return; }
            var cafe = UnityEngine.Object.FindAnyObjectByType<CT_Bootstrap>();
            if (cafe == null || cafe.layout == null || cafe.World == null) return;
            var actors = cafe.World.GetComponentsInChildren<CT_CrowdActor>();
            if (actors.Length == 0)
            {
                if (Time.time > 2f) Fail("no crowd in the world: the picture would have no people");
                return;
            }
            foreach (var a in actors)
            {
                var p = a.transform.position;
                if (!lastPositions.TryGetValue(a.GetInstanceID(), out var was) || (p - was).sqrMagnitude > Still * Still) stillSince = Time.time;
                lastPositions[a.GetInstanceID()] = p;
            }
            if (Time.time < RenderAtSeconds || Time.time - stillSince < SettleSeconds) return;

            var shot = cafe.layout.shots.FirstOrDefault(s => s.name == CT_FrameBootstrap.PaintingShot);
            if (shot.name != CT_FrameBootstrap.PaintingShot) { Fail($"the layout has no \"{CT_FrameBootstrap.PaintingShot}\" view"); return; }
            if (Environment.GetCommandLineArgs().Contains("-ctFramePreview"))
            {
                HideWhatThePainterDidNotSee();
                PreviewOpenFrame(cafe, shot);
                Now = Stage.None;
                EditorApplication.Exit(0);
                return;
            }
            byte[] png;
            var hidden = HideWhatThePainterDidNotSee();
            try { png = CT_Shots.RenderShot(cafe.layout, cafe.World, shot); }
            finally { foreach (var undo in hidden) undo(); }
            // the picture of the sky it was rendered against: the painted night while CT_NightSky has it on the dome,
            // else the dome's own (the first picture). So a render never overwrites the other sky's picture.
            var night = UnityEngine.Object.FindAnyObjectByType<CT_FrameBootstrap>()?.NightSky;
            string path = night != null && night.On ? CT_FrameSetup.NightSkyPicturePath : CT_FrameSetup.PaintingPath;
            SessionState.SetString(PathKey, path);
            bool changed = !File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(png);
            if (changed) File.WriteAllBytes(path, png);
            Debug.Log($"[CT Frame] picture rendered in Play mode at game time {Time.time:F2} s (frame {Time.frameCount}), {actors.Length} crowd members " +
                      $"still for {Time.time - stillSince:F2} s, {hidden.Count} things left out; {shot.width} x {shot.height}; " +
                      $"sky: {(night != null && night.On ? "the painted night (CT_NightSky on)" : "the dome's own")}; {(changed ? "written to" : "unchanged:")} {path}");
            Time.captureFramerate = 0;
            Now = Stage.Importing;
            EditorApplication.ExitPlaymode();
        }

        /// <summary>Hides the frame, the canvases and the player's rig; returns how to show each again.</summary>
        static List<Action> HideWhatThePainterDidNotSee()
        {
            var undo = new List<Action>();
            void Off(Renderer r) { if (r.enabled) { r.enabled = false; undo.Add(() => r.enabled = true); } }
            var boot = UnityEngine.Object.FindAnyObjectByType<CT_FrameBootstrap>();
            if (boot != null && boot.Frame != null) foreach (var r in boot.Frame.GetComponentsInChildren<Renderer>()) Off(r);
            foreach (var origin in UnityEngine.Object.FindObjectsByType<XROrigin>(FindObjectsSortMode.None))
                foreach (var r in origin.GetComponentsInChildren<Renderer>()) Off(r);
            foreach (var c in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (c.enabled) { c.enabled = false; undo.Add(() => c.enabled = true); }
            return undo;
        }

        static void PreviewOpenFrame(CT_Bootstrap cafe, CT_Layout.Shot shot)
        {
            var boot = UnityEngine.Object.FindAnyObjectByType<CT_FrameBootstrap>();
            var rest = boot.Frame;
            var foot = rest.plantAnchor.position;
            var prop = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/FramePreview/Frame.fbx"));
            var mount = new GameObject("FramePreviewMount").transform;
            prop.transform.SetParent(mount,true);
            mount.SetPositionAndRotation(foot, Quaternion.Euler(0,-9f,0));
            var mesh = prop.GetComponentsInChildren<MeshRenderer>();
            var bounds = mesh[0].bounds;
            foreach (var r in mesh) bounds.Encapsulate(r.bounds);
            Debug.Log($"Frame initial dimensions {bounds.size}, local axes {prop.transform.localEulerAngles}");
            if (bounds.size.y < Mathf.Max(bounds.size.x,bounds.size.z)) throw new InvalidOperationException("Imported frame is horizontal");
            mount.localScale *= 1.86f / bounds.size.y;
            bounds=mesh[0].bounds;
            foreach(var r in mesh) bounds.Encapsulate(r.bounds);
            mount.position += foot-new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
            const string texPath="Assets/FramePreview/Base.jpg";
            var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if(texture==null) throw new InvalidOperationException("Missing frame texture");
            texture.anisoLevel=8;
            Debug.Log($"Frame preview: texture {texture.width}x{texture.height}, planted at {foot}, {mesh.Length} mesh renderers");

            foreach(var r in mesh)
            {
                var materials=r.sharedMaterials;
                for(int i=0;i<materials.Length;i++)
                {
                    bool cut=materials[i].name.Contains("Cut");
                    var mat=new Material(Shader.Find("Universal Render Pipeline/Lit"));
                    mat.SetFloat("_Smoothness",0.13f);
                    if(cut) mat.SetColor("_BaseColor",new Color(.54f,.36f,.23f));
                    else mat.SetTexture("_BaseMap",texture);
                    materials[i]=mat;
                }
                r.sharedMaterials=materials;
            }
            void Save(string name, Vector3 eye, Vector3 target, float fov)
            {
                var look=Quaternion.LookRotation(target-eye).eulerAngles;
                shot.position=CT_Layout.ToUnity(eye)/cafe.layout.worldScale;
                shot.yaw=look.y;shot.pitch=-Mathf.DeltaAngle(0,look.x);
                shot.verticalFov=fov;shot.width=1920;shot.height=1440;
                File.WriteAllBytes("/private/tmp/ct5-"+name+".png",CT_Shots.RenderShot(cafe.layout,cafe.World,shot));
            }
            Save("scene",foot+new Vector3(.25f,1.60f,-2.75f),foot+new Vector3(.25f,1.12f,0),51f);
            Save("detail",foot+new Vector3(.16f,1.65f,-.80f),foot+Vector3.up*1.65f,36f);
        }

        static void Fail(string why)
        {
            Debug.LogError("[CT Frame] the picture was NOT rendered: " + why);
            SessionState.SetBool(FailedKey, true);
            Time.captureFramerate = 0;
            if (EditorApplication.isPlaying) { Now = Stage.Importing; EditorApplication.ExitPlaymode(); }
            else Done(1);
        }

        static void Done(int code)
        {
            Now = Stage.None;
            EditorApplication.update -= Tick;
            lastPositions.Clear();
            if (SessionState.GetBool(BatchKey, false)) EditorApplication.Exit(code);
        }
    }
}
