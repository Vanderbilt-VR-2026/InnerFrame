using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace InnerFrame.CafeTerrace.EditorTools
{
    /// <summary>
    /// Builds the perspective frame's picture, its materials and its prefab (Resources/CT_PerspectiveFrame.prefab, loaded by
    /// CT_FrameBootstrap) from the model and the wire texture. Nothing is placed by hand, as in the rest of the scene.
    /// Menu: Tools > InnerFrame > Cafe Terrace > Perspective Frame > Build Prefab (it makes the assets first).
    /// Batch: Unity -batchmode -projectPath . -executeMethod InnerFrame.CafeTerrace.EditorTools.CT_FrameSetup.BuildBatch -quit
    /// The prefab is in PLAYER metres at scale 1; CT_FrameBootstrap scales it by the layout's rigScale.
    /// </summary>
    public static class CT_FrameSetup
    {
        // The prop, as Tools~/clean_perspective_frame.py makes it from Cici's Tripo model (player metres); Depth, LegLength
        // and SpikeLength are measured on that mesh by the script, which stops if they disagree with it. CT_Checks
        // compares these with the mesh.
        public const float OpeningWidth = 0.24f, OpeningHeight = 0.32f, Bar = 0.04f, Depth = 0.0508f;
        // LegLength places the plant anchor (the spike tips) and the leg colliders: it must be the script's LEG_LENGTH, or the
        // planted frame floats or sinks while its mesh says otherwise
        public const float LegLength = 1.3722f, LegThickness = 0.032f, SpikeLength = 0.0878f;
        public const float OverlayZ = -0.005f, WiresZ = 0f;    // the overlay is the nearer of the two to the holder
        public const int OverlayQueue = 3000, WiresQueue = 3001;   // set, not left to sorting: the wires are drawn over the picture
        public static readonly Color WiresTint = new Color(0.80f, 0.76f, 0.70f, 0.90f);   // a warm grey

        public const string MaterialsDir = CT_FrameAssets.Root + "/Materials";
        public const string FrameMaterialPath = MaterialsDir + "/CT_Frame.mat", WiresMaterialPath = MaterialsDir + "/CT_FrameWires.mat";
        public const string WindowMaterialPath = MaterialsDir + "/CT_FrameWindow.mat";
        public const string PaintingPath = CT_FrameAssets.Root + "/Textures/CT_FramePainting.png";
        public const int PaintingMaxSize = 2048;
        public const string PrefabPath = CT_FrameAssets.Root + "/Resources/" + CT_FrameBootstrap.PrefabName + ".prefab";
        // the frame's hint (CT_FrameQuest): this scene's settings for the shared dialogue UI, made from the Starry Night's
        public const string DialogueSettingsPath = CT_FrameAssets.Root + "/Resources/" + CT_FrameQuest.DialogueSettingsName + ".asset";
        public const string DialogueSettingsSource = "Assets/VanGogh/Prefabs/VG_Dialogue_StarryNight.asset";
        // The hint's small line (the action) is 75 % of its title (the goal), as designed for the Cafe; the Starry
        // Night's settings it is copied from have 67 %, small enough to be hard to read on a headset.
        public const float LineToTitle = 0.75f;

        // The parchment (CT_Parchment): the Gallery's own Café Terrace texture on a plain board. Its material references
        // the texture where it is, so the prefab, under Resources, takes it into a build; nothing is copied or moved.
        public const string GalleryPaintingPath = "Assets/ArtworkCici/Gallery/CafeTerraceAtNight.jpg";
        public const string ParchmentMaterialPath = MaterialsDir + "/CT_Parchment.mat", ParchmentPaintingMaterialPath = MaterialsDir + "/CT_ParchmentPainting.mat";
        public const string ParchmentPrefabPath = CT_FrameAssets.Root + "/Resources/" + CT_FrameBootstrap.ParchmentName + ".prefab";
        // player metres: the picture as wide as the frame's opening, its height from the original's proportions, a
        // margin of plain board round it
        public const float ParchmentWidth = 0.24f, ParchmentMargin = 0.015f, ParchmentDepth = 0.01f, ParchmentPictureZ = -0.002f;
        public static readonly Color ParchmentColour = new Color(0.86f, 0.80f, 0.66f);

        // The sky (CT_NightSky): Cici's painted night, generated 2026-12-09 (night.png, copied byte for byte), on the dome
        // CT_Bootstrap spawns, and the frame's picture rendered against it. Its material and its switch's prefab are ours;
        // the dome's own material (CT_Sky.mat, made by CT_Setup) is read here, never written.
        public const string NightSkyPath = CT_FrameAssets.Root + "/Textures/CT_NightSky.png";
        public const string NightSkyPicturePath = CT_FrameAssets.Root + "/Textures/CT_FramePaintingNightSky.png";
        public const string NightSkyMaterialPath = MaterialsDir + "/CT_NightSky.mat";
        public const string NightSkyPrefabPath = CT_FrameAssets.Root + "/Resources/" + CT_NightSky.PrefabName + ".prefab";
        public const string DomeMaterialPath = MaterialsDir + "/CT_Sky.mat";
        public const float NightSkyAmount = 1f;      // the image carries its own top-to-bottom gradient: no blend with the dome's
        public const int NightSkyMaxSize = 2048;     // 1402 x 1122 fits: not scaled

        [MenuItem("Tools/InnerFrame/Cafe Terrace/Perspective Frame/Build Prefab")]
        public static void Build()
        {
            CT_FrameAssets.Build();
            var frame = Material(FrameMaterialPath, "InnerFrame/CafeTerrace/Painted", m =>
            {
                // Tripo's colour in the texture, a fixed light baked into the vertices (clean_perspective_frame.py), as the set's
                m.SetTexture("_BaseMap", Load<Texture2D>(CT_FrameAssets.ModelTexturePath));
                m.SetFloat("_VertexLight", 1f); m.SetFloat("_LightRange", 4f); m.SetFloat("_TexGain", 1f);
                m.SetFloat("_Saturation", 1f); m.SetFloat("_Cull", (float)CullMode.Back); m.SetColor("_Tint", Color.white);
            });
            var wires = Material(WiresMaterialPath, "Universal Render Pipeline/Unlit", m =>
            {
                Transparent(m, WiresQueue);
                m.SetFloat("_Cull", (float)CullMode.Off);   // Render Face: Both. The reticle is read from either side
                m.SetTexture("_BaseMap", Load<Texture2D>(CT_FrameAssets.WiresPath));
                m.SetColor("_BaseColor", WiresTint);
            });
            // the picture is rendered in Play mode, where the crowd stands as it does for the visitor (CT_FramePicture);
            // here only its import settings
            if (!File.Exists(PaintingPath)) throw new Exception($"[CT Frame] No {PaintingPath}: run Tools > InnerFrame > Cafe Terrace > Perspective Frame > Render Picture in Play Mode first.");
            ImportPainting();
            MakeDialogueSettings();
            var picture = Material(WindowMaterialPath, "InnerFrame/CafeTerrace/FrameWindow", m =>
            {
                m.SetTexture("_BaseMap", Load<Texture2D>(PaintingPath));
                m.SetFloat("_Alpha", 0f);   // CT_PerspectiveFrame sets it, and the view, at runtime
                m.renderQueue = OverlayQueue;
            });
            BuildPrefab(frame, wires, picture);
            BuildParchment();
            BuildNightSky();
            AssetDatabase.SaveAssets();
            Debug.Log($"[CT Frame] prefab ready: {PrefabPath}, {ParchmentPrefabPath}, {NightSkyPrefabPath}");
        }

        /// <summary>The painting's height on the parchment (player metres): ParchmentWidth times the original's
        /// proportions, read from the texture's source size (the import may make it square).</summary>
        public static float ParchmentHeight()
        {
            var i = AssetImporter.GetAtPath(GalleryPaintingPath) as TextureImporter;
            if (i == null) throw new Exception($"[CT Frame] No texture at {GalleryPaintingPath}");
            i.GetSourceTextureWidthAndHeight(out int w, out int h);
            return ParchmentWidth * h / w;
        }

        static void BuildParchment()
        {
            var texture = Load<Texture2D>(GalleryPaintingPath);
            var plain = Material(ParchmentMaterialPath, "Universal Render Pipeline/Unlit", m =>
            {
                m.SetColor("_BaseColor", ParchmentColour);
                m.SetTexture("_BaseMap", null);
                m.SetFloat("_Cull", (float)CullMode.Off);   // Render Face: Both: from behind it is the board's colour
            });
            var painted = Material(ParchmentPaintingMaterialPath, "Universal Render Pipeline/Unlit", m =>
            {
                m.SetTexture("_BaseMap", texture);         // the Gallery's texture itself, by reference
                m.SetColor("_BaseColor", Color.white);
                m.SetFloat("_Cull", (float)CullMode.Back);
            });

            Directory.CreateDirectory(Path.GetDirectoryName(ParchmentPrefabPath));
            bool exists = File.Exists(ParchmentPrefabPath);
            var root = exists ? PrefabUtility.LoadPrefabContents(ParchmentPrefabPath) : new GameObject(CT_FrameBootstrap.ParchmentName);
            var body = Comp<Rigidbody>(root);
            body.isKinematic = true; body.useGravity = false;   // carried, and glided back, by code; never dropped
            var grab = Comp<XRGrabInteractable>(root);
            grab.movementType = XRBaseInteractable.MovementType.Kinematic;
            grab.throwOnDetach = false;
            grab.useDynamicAttach = false;

            float w = ParchmentWidth, h = ParchmentHeight(), outerW = w + 2f * ParchmentMargin, outerH = h + 2f * ParchmentMargin;
            var quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");   // 1 x 1, seen from -Z: the holder's side
            var board = Child(root, "Board");
            board.transform.localPosition = Vector3.zero;
            board.transform.localScale = new Vector3(outerW, outerH, 1f);
            Comp<MeshFilter>(board).sharedMesh = quad;
            Plain(Comp<MeshRenderer>(board)).sharedMaterial = plain;
            var picture = Child(root, "Painting");
            picture.transform.localPosition = new Vector3(0f, 0f, ParchmentPictureZ);   // on the holder's side of the board
            picture.transform.localScale = new Vector3(w, h, 1f);
            Comp<MeshFilter>(picture).sharedMesh = quad;
            Plain(Comp<MeshRenderer>(picture)).sharedMaterial = painted;

            // the hand holds its lower edge; the board stands above it, the picture turned to the holder
            var grip = Child(root, "Grip");
            grip.transform.localPosition = new Vector3(0f, -outerH * 0.5f, 0f);
            grab.attachTransform = grip.transform;

            var colliders = Child(root, "Collider");
            var box = Comp<BoxCollider>(colliders);
            box.center = Vector3.zero; box.size = new Vector3(outerW, outerH, ParchmentDepth); box.isTrigger = false;

            Comp<CT_Parchment>(root).board = board.transform;

            PrefabUtility.SaveAsPrefabAsset(root, ParchmentPrefabPath);
            if (exists) PrefabUtility.UnloadPrefabContents(root); else UnityEngine.Object.DestroyImmediate(root);
        }

        /// <summary>The sky's switch: Resources/CT_NightSky.prefab (CT_NightSky) with our material (the dome's shader, the
        /// night texture at amount 1) and the picture rendered against it, if it has been rendered. The switch itself is
        /// left as it is on the prefab (ticked when the prefab is first made), so a rebuild never undoes someone's choice.</summary>
        static void BuildNightSky()
        {
            if (!File.Exists(NightSkyPath)) throw new Exception($"[CT Frame] No {NightSkyPath}: copy night.png there first.");
            ImportNightSky();
            var dome = Load<Material>(DomeMaterialPath);
            var sky = Material(NightSkyMaterialPath, dome.shader.name, m =>
            {
                m.CopyPropertiesFromMaterial(dome);   // the same dome as a preview; at run time only the two below are used
                m.SetTexture(CT_NightSky.NightTexId, Load<Texture2D>(NightSkyPath));
                m.SetFloat(CT_NightSky.NightTexAmountId, NightSkyAmount);
            });
            Texture2D picture = null;
            if (File.Exists(NightSkyPicturePath)) { ImportPainting(NightSkyPicturePath); picture = Load<Texture2D>(NightSkyPicturePath); }
            else Debug.LogWarning($"[CT Frame] No {NightSkyPicturePath} yet: with the switch on, run Render Picture in Play Mode, then Build Prefab again.");

            Directory.CreateDirectory(Path.GetDirectoryName(NightSkyPrefabPath));
            bool exists = File.Exists(NightSkyPrefabPath);
            var root = exists ? PrefabUtility.LoadPrefabContents(NightSkyPrefabPath) : new GameObject(CT_NightSky.PrefabName);
            var night = Comp<CT_NightSky>(root);   // useNightPng: kept as found (its default, ticked, when made)
            night.sky = sky;
            night.framePicture = picture;
            PrefabUtility.SaveAsPrefabAsset(root, NightSkyPrefabPath);
            if (exists) PrefabUtility.UnloadPrefabContents(root); else UnityEngine.Object.DestroyImmediate(root);
        }

        /// <summary>night.png's import: as the dome's own night texture (no mipmaps: the dome samples level 0 only; mirrored
        /// round in yaw), kept at its own 1402 x 1122 (NPOT None), and ASTC 4x4 on Android: the sky is seen magnified,
        /// where 6x6 blocks would show.</summary>
        public static void ImportNightSky()
        {
            AssetDatabase.Refresh();
            var i = AssetImporter.GetAtPath(NightSkyPath) as TextureImporter;
            i.textureType = TextureImporterType.Default; i.sRGBTexture = true; i.alphaSource = TextureImporterAlphaSource.None;
            i.mipmapEnabled = false; i.filterMode = FilterMode.Bilinear;
            i.wrapMode = TextureWrapMode.Clamp; i.wrapModeU = TextureWrapMode.Mirror;   // the mirrored repeat round the dome
            i.npotScale = TextureImporterNPOTScale.None;
            i.maxTextureSize = NightSkyMaxSize; i.textureCompression = TextureImporterCompression.CompressedHQ;
            var android = i.GetPlatformTextureSettings("Android");
            android.overridden = true; android.format = TextureImporterFormat.ASTC_4x4; android.maxTextureSize = NightSkyMaxSize;
            i.SetPlatformTextureSettings(android);
            i.SaveAndReimport();
        }

        public static void BuildBatch() => Build();

        /// <summary>URP/Unlit as a see-through surface: alpha blended, no depth written.</summary>
        public static void Transparent(Material m, int queue)
        {
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f); m.SetFloat("_AlphaClip", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetShaderPassEnabled("DepthOnly", false); m.SetShaderPassEnabled("ShadowCaster", false);
            // URP sets a material's queue again from _QueueOffset whenever it validates it (on import): give it both
            m.SetFloat("_QueueOffset", queue - (int)RenderQueue.Transparent);
            m.renderQueue = queue;
        }

        static void BuildPrefab(Material frame, Material wires, Material picture)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            bool exists = File.Exists(PrefabPath);
            var root = exists ? PrefabUtility.LoadPrefabContents(PrefabPath) : new GameObject(CT_FrameBootstrap.PrefabName);

            var body = Comp<Rigidbody>(root);
            body.isKinematic = true; body.useGravity = false;   // carried and planted by code, never dropped
            var grab = Comp<XRGrabInteractable>(root);
            // as the Bedroom's kinematic movables (PaintedBedroomMovable.ApplyWeightToGrab): follows the hand, is not thrown
            grab.movementType = XRBaseInteractable.MovementType.Kinematic;
            grab.throwOnDetach = false;
            grab.useDynamicAttach = false;

            var mesh = AssetDatabase.LoadAllAssetsAtPath(CT_FrameAssets.ModelPath).OfType<Mesh>().First();
            var model = Child(root, "Model");
            Comp<MeshFilter>(model).sharedMesh = mesh;
            Plain(Comp<MeshRenderer>(model)).sharedMaterial = frame;

            var quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");   // 1 x 1, seen from -Z: the holder's side
            var window = Child(root, "Window");
            var overlay = Quad(window, "Overlay", quad, OverlayZ);
            overlay.sharedMaterial = picture; overlay.enabled = false;   // the picture: CT_PerspectiveFrame turns it on with its strength
            Quad(window, "Wires", quad, WiresZ).sharedMaterial = wires;

            // the hand holds the lower cross-bar; the frame stands upright above it, the opening ahead of the hand
            var grip = Child(root, "Grip");
            grip.transform.localPosition = new Vector3(0f, -(OpeningHeight + Bar) * 0.5f, 0f);
            grab.attachTransform = grip.transform;

            float tips = OpeningHeight * 0.5f + Bar + LegLength + SpikeLength;
            var anchor = Child(root, "PlantAnchor");
            anchor.transform.localPosition = new Vector3(0f, -tips, 0f);

            // one box per bar and per leg; nothing across the opening or between the legs, so a ray passes through
            var colliders = Child(root, "Colliders");
            float w = OpeningWidth * 0.5f, h = OpeningHeight * 0.5f, outerW = OpeningWidth + 2f * Bar;
            Box(colliders, "Bar_Top", new Vector3(0f, h + Bar * 0.5f, 0f), new Vector3(outerW, Bar, Depth));
            Box(colliders, "Bar_Bottom", new Vector3(0f, -h - Bar * 0.5f, 0f), new Vector3(outerW, Bar, Depth));
            Box(colliders, "Bar_Left", new Vector3(-w - Bar * 0.5f, 0f, 0f), new Vector3(Bar, OpeningHeight, Depth));
            Box(colliders, "Bar_Right", new Vector3(w + Bar * 0.5f, 0f, 0f), new Vector3(Bar, OpeningHeight, Depth));
            float legCentre = -h - Bar - (LegLength + SpikeLength) * 0.5f;
            Box(colliders, "Leg_Left", new Vector3(-w - Bar * 0.5f, legCentre, 0f), new Vector3(LegThickness, LegLength + SpikeLength, LegThickness));
            Box(colliders, "Leg_Right", new Vector3(w + Bar * 0.5f, legCentre, 0f), new Vector3(LegThickness, LegLength + SpikeLength, LegThickness));

            var carry = Comp<CT_FrameCarry>(root);
            carry.plantAnchor = anchor.transform;

            Comp<CT_PerspectiveFrame>(root).overlay = overlay;

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            if (exists) PrefabUtility.UnloadPrefabContents(root); else UnityEngine.Object.DestroyImmediate(root);
        }

        /// <summary>The settings of the frame's hint on the shared dialogue UI (CT_FrameQuest): a copy of the Starry Night's
        /// (VG_DialogueSettings: 1.6 m away, a title and a smaller line under it), with no default title, since the
        /// hint always gives its own. Made once, then left alone, so tuning in the Inspector stays (as
        /// VanGoghAssetSetup does for the shared ones). Batch:
        ///   Unity -batchmode -projectPath . -executeMethod InnerFrame.CafeTerrace.EditorTools.CT_FrameSetup.MakeDialogueSettings -quit</summary>
        [MenuItem("Tools/InnerFrame/Cafe Terrace/Perspective Frame/Make Hint Settings")]
        public static void MakeDialogueSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<VG_DialogueSettings>(DialogueSettingsPath);
            if (settings == null)
            {
                settings = UnityEngine.Object.Instantiate(Load<VG_DialogueSettings>(DialogueSettingsSource));
                Directory.CreateDirectory(Path.GetDirectoryName(DialogueSettingsPath));
                AssetDatabase.CreateAsset(settings, DialogueSettingsPath);
            }
            // set on the asset that is there (its GUID kept), not only when it is made: the Cafe's two differences
            settings.hintTitle = "";                               // each hint brings its own title
            settings.lineCap = settings.titleCap * LineToTitle;    // the action line, under the goal
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            Debug.Log($"[CT Frame] hint settings made: {DialogueSettingsPath} (from {DialogueSettingsSource}): title {settings.titleCap:F3} deg, line {settings.lineCap:F3} deg ({settings.lineCap / settings.titleCap:P0} of the title), {settings.distance} m");
        }

        /// <summary>The picture's import settings. The picture itself, the layout's "painting" view from the painter's
        /// own eye, is rendered in Play mode by CT_FramePicture: the first one (PaintingPath) against the dome's own sky,
        /// the other (NightSkyPicturePath) against the painted night. Both import the same way.</summary>
        public static void ImportPainting(string path = PaintingPath)
        {
            AssetDatabase.Refresh();
            var i = AssetImporter.GetAtPath(path) as TextureImporter;
            i.textureType = TextureImporterType.Default; i.sRGBTexture = true; i.alphaSource = TextureImporterAlphaSource.None;
            i.mipmapEnabled = true; i.filterMode = FilterMode.Trilinear; i.wrapMode = TextureWrapMode.Clamp;
            i.npotScale = TextureImporterNPOTScale.None;   // keep the view's own proportions (1122 x 1402)
            i.maxTextureSize = PaintingMaxSize; i.textureCompression = TextureImporterCompression.Compressed;
            var android = i.GetPlatformTextureSettings("Android");
            android.overridden = true; android.format = TextureImporterFormat.ASTC_6x6; android.maxTextureSize = PaintingMaxSize;   // as the set's surfaces
            i.SetPlatformTextureSettings(android);
            i.SaveAndReimport();
        }

        static MeshRenderer Quad(GameObject parent, string name, Mesh quad, float z)
        {
            var go = Child(parent, name);
            go.transform.localPosition = new Vector3(0f, 0f, z);
            go.transform.localScale = new Vector3(OpeningWidth, OpeningHeight, 1f);
            Comp<MeshFilter>(go).sharedMesh = quad;
            return Plain(Comp<MeshRenderer>(go));
        }

        static MeshRenderer Plain(MeshRenderer r)
        {
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return r;
        }

        static void Box(GameObject parent, string name, Vector3 centre, Vector3 size)
        {
            var go = Child(parent, name);
            go.transform.localPosition = centre;
            var b = Comp<BoxCollider>(go);
            b.center = Vector3.zero; b.size = size; b.isTrigger = false;
        }

        public static Material Material(string path, string shader, Action<Material> set)
        {
            var sh = Shader.Find(shader);
            if (sh == null) throw new Exception($"[CT Frame] No shader {shader}");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            else if (m.shader != sh) m.shader = sh;
            set(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        public static GameObject Child(GameObject parent, string name)
        {
            var t = parent.transform.Find(name);
            if (t != null) return t.gameObject;
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            return go;
        }

        public static T Comp<T>(GameObject go) where T : Component => go.TryGetComponent<T>(out var c) ? c : go.AddComponent<T>();

        public static T Load<T>(string path) where T : UnityEngine.Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            if (a == null) throw new Exception($"[CT Frame] Missing {path}");
            return a;
        }
    }
}
