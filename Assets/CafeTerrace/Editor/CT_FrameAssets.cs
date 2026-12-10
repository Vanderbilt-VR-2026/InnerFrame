using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace InnerFrame.CafeTerrace.EditorTools
{
    /// <summary>
    /// The perspective frame's source assets ("The Little Window"): draws the wire texture, and sets the import
    /// settings of the wires, of the model (Models/CT_PerspectiveFrame.fbx) and of its texture
    /// (Textures/CT_PerspectiveFrame.png), both written from Cici's Tripo model by
    /// Assets/CafeTerrace/Tools~/clean_perspective_frame.py in Blender. Nothing is set by hand in the Inspector.
    /// Menu: Tools > InnerFrame > Cafe Terrace > Perspective Frame > Make Assets. Running it twice changes nothing.
    /// Batch: Unity -batchmode -projectPath . -executeMethod InnerFrame.CafeTerrace.EditorTools.CT_FrameAssets.BuildBatch -quit
    /// </summary>
    public static class CT_FrameAssets
    {
        // ---- the wire texture: every number that decides what is drawn ----
        public const int WiresWidth = 768, WiresHeight = 1024;       // pixels, portrait
        public const float OpeningWidthMm = 240f, OpeningHeightMm = 320f;   // what the texture covers: the frame's opening
        public const float WireMm = 0.9f;                            // each wire's width (2.88 px at 3.2 px per mm)
        public const int Supersample = 4;                            // samples per pixel, each way: soft edges, no stair-steps
        // The four wires and no others: the two centre lines and the two whole diagonals, corner to corner. No border.

        // ---- how Unity imports them ----
        public const int WiresMaxSize = 1024, WiresAniso = 4;
        // 4x4, not the set's 6x6: a wire is three texels wide, and a 6x6 block smears it.
        public const TextureImporterFormat WiresAndroidFormat = TextureImporterFormat.ASTC_4x4;

        public const string Root = "Assets/CafeTerrace";
        public const string WiresPath = Root + "/Textures/VG_FrameWires.png";
        public const string ModelPath = Root + "/Models/CT_PerspectiveFrame.fbx";
        public const string ModelTexturePath = Root + "/Textures/CT_PerspectiveFrame.png";   // Tripo's base colour, at 1024
        public const int ModelTextureMaxSize = 1024;

        [MenuItem("Tools/InnerFrame/Cafe Terrace/Perspective Frame/Make Assets")]
        public static void Build()
        {
            WriteWires();
            AssetDatabase.Refresh();
            ImportWires();
            ImportModel();
            ImportModelTexture();
            AssetDatabase.SaveAssets();
            var mesh = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Mesh>().FirstOrDefault();
            if (mesh == null) throw new Exception($"[CT Frame] No mesh in {ModelPath}. Run Assets/CafeTerrace/Tools~/clean_perspective_frame.py in Blender first.");
            Debug.Log($"[CT Frame] assets ready: {WiresPath} {WiresWidth} x {WiresHeight}; {ModelPath} {mesh.triangles.Length / 3} triangles, " +
                      $"bounds min {mesh.bounds.min:F3} max {mesh.bounds.max:F3}, {mesh.subMeshCount} material slot(s)");
        }

        public static void BuildBatch() => Build();

        /// <summary>How much of the pixel (x, y) the wires cover, 0 to 1. y counts from the bottom; the pattern is the
        /// same either way up.</summary>
        public static float WireCoverage(int x, int y)
        {
            float pxPerMm = WiresWidth / OpeningWidthMm, half = WireMm * 0.5f;
            float diagonal = Mathf.Sqrt(OpeningWidthMm * OpeningWidthMm + OpeningHeightMm * OpeningHeightMm);
            int inside = 0;
            for (int j = 0; j < Supersample; j++)
                for (int i = 0; i < Supersample; i++)
                {
                    float mx = (x + (i + 0.5f) / Supersample) / pxPerMm, my = (y + (j + 0.5f) / Supersample) / pxPerMm;
                    float d = Mathf.Abs(mx - OpeningWidthMm * 0.5f);                                            // the vertical centre line
                    d = Mathf.Min(d, Mathf.Abs(my - OpeningHeightMm * 0.5f));                                   // the horizontal centre line
                    d = Mathf.Min(d, Mathf.Abs(OpeningHeightMm * mx - OpeningWidthMm * my) / diagonal);         // corner to corner, rising
                    d = Mathf.Min(d, Mathf.Abs(OpeningHeightMm * mx + OpeningWidthMm * my - OpeningWidthMm * OpeningHeightMm) / diagonal);   // falling
                    if (d <= half) inside++;
                }
            return inside / (float)(Supersample * Supersample);
        }

        static void WriteWires()
        {
            if (Mathf.Abs(WiresWidth / OpeningWidthMm - WiresHeight / OpeningHeightMm) > 1e-4f)
                throw new Exception("[CT Frame] The texture and the opening have different proportions: the wires would be stretched.");
            // white everywhere, also where nothing is drawn: a transparent texel must not darken the edge of a wire
            var pixels = new Color32[WiresWidth * WiresHeight];
            for (int y = 0; y < WiresHeight; y++)
                for (int x = 0; x < WiresWidth; x++)
                    pixels[y * WiresWidth + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(WireCoverage(x, y) * 255f));
            var tex = new Texture2D(WiresWidth, WiresHeight, TextureFormat.RGBA32, false);
            tex.SetPixels32(pixels);
            byte[] png = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);
            Directory.CreateDirectory(Path.GetDirectoryName(WiresPath));
            if (!File.Exists(WiresPath) || !File.ReadAllBytes(WiresPath).SequenceEqual(png)) File.WriteAllBytes(WiresPath, png);
        }

        static void ImportWires()
        {
            var i = AssetImporter.GetAtPath(WiresPath) as TextureImporter;
            if (i == null) throw new Exception("[CT Frame] Not imported as a texture: " + WiresPath);
            i.textureType = TextureImporterType.Default; i.sRGBTexture = true;
            i.alphaSource = TextureImporterAlphaSource.FromInput; i.alphaIsTransparency = true;
            i.mipmapEnabled = true; i.filterMode = FilterMode.Trilinear; i.anisoLevel = WiresAniso;
            i.wrapMode = TextureWrapMode.Clamp;
            i.npotScale = TextureImporterNPOTScale.None;   // 768 x 1024 as drawn: rescaling to a power of two would resample every wire
            i.maxTextureSize = WiresMaxSize; i.textureCompression = TextureImporterCompression.Compressed;
            var android = i.GetPlatformTextureSettings("Android");
            android.overridden = true; android.format = WiresAndroidFormat; android.maxTextureSize = WiresMaxSize;
            i.SetPlatformTextureSettings(android);
            i.SaveAndReimport();
        }

        static void ImportModel()
        {
            var m = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
            if (m == null) throw new Exception("[CT Frame] Not imported as a model: " + ModelPath);
            m.materialImportMode = ModelImporterMaterialImportMode.None;   // the prefab gives it its one material
            m.animationType = ModelImporterAnimationType.None; m.importAnimation = false;
            m.importBlendShapes = false; m.importCameras = false; m.importLights = false; m.importVisibility = false;
            m.useFileScale = true; m.globalScale = 1f; m.bakeAxisConversion = true;
            m.meshCompression = ModelImporterMeshCompression.Off;   // the light is in the vertex colours, as for the set
            m.isReadable = false; m.weldVertices = false;
            m.importNormals = ModelImporterNormals.Import; m.importTangents = ModelImporterTangents.None;
            m.SaveAndReimport();
        }

        static void ImportModelTexture()
        {
            var i = AssetImporter.GetAtPath(ModelTexturePath) as TextureImporter;
            if (i == null) throw new Exception("[CT Frame] Not imported as a texture: " + ModelTexturePath + ". Run Assets/CafeTerrace/Tools~/clean_perspective_frame.py in Blender first.");
            i.textureType = TextureImporterType.Default; i.sRGBTexture = true; i.alphaSource = TextureImporterAlphaSource.None;
            i.mipmapEnabled = true; i.filterMode = FilterMode.Trilinear; i.anisoLevel = WiresAniso;   // seen close and at a slant
            i.wrapMode = TextureWrapMode.Clamp;
            i.maxTextureSize = ModelTextureMaxSize; i.textureCompression = TextureImporterCompression.Compressed;
            var android = i.GetPlatformTextureSettings("Android");
            android.overridden = true; android.format = TextureImporterFormat.ASTC_6x6; android.maxTextureSize = ModelTextureMaxSize;   // as the set's surfaces
            i.SetPlatformTextureSettings(android);
            i.SaveAndReimport();
        }
    }
}
