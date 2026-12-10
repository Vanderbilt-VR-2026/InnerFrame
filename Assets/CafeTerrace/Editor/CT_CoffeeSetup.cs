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
    /// Builds the coffee's cup (Resources/CT_Cup.prefab, loaded by CT_Coffee) and its assets: Serena's cup model
    /// (Assets/InnerFrame_Unity_Assets/Small_Ceramic_Cup.obj, its two meshes and two textures, BY REFERENCE: nothing of hers
    /// is copied or changed), our three materials on the Café's own shader, and the coffee's surface, a disc made here.
    /// Unity imports her OBJ as ONE mesh ("default", the file has no groups) with two sub-meshes, one per material: the
    /// cup's wall and the rim. Which is which is measured (the rim's lowest vertex is the higher), not taken from names.
    /// Nothing is placed by hand, as in the rest of the scene.
    /// Menu: Tools > InnerFrame > Cafe Terrace > Coffee > Build Cup.
    /// Batch: Unity -batchmode -projectPath . -executeMethod InnerFrame.CafeTerrace.EditorTools.CT_CoffeeSetup.BuildBatch -quit
    ///
    /// The cup is lit as the Café's set is, without lights: CT_Painted with its baked light off (_VertexLight 0), so the
    /// light is _Tint alone, and _Tint is the light baked into Table_09's own top (the vertex colours of CT_Tables.fbx
    /// there, as the shader reads them: colour² x _LightRange). It stands on that table, so it looks lit by the same lamp.
    /// The prefab is in PLAYER metres at scale 1 (CT_Cup scales it by rigScale); the model in it is Serena's at
    /// CT_Cup.ModelScale, its base's centre on the prefab's origin.
    /// </summary>
    public static class CT_CoffeeSetup
    {
        public const string CupModelPath = "Assets/InnerFrame_Unity_Assets/Small_Ceramic_Cup.obj";
        public const string CupTexturePath = "Assets/InnerFrame_Unity_Assets/Blue_Ceramic.png";
        public const string RimTexturePath = "Assets/InnerFrame_Unity_Assets/Cobalt_Rim.png";
        public const string MaterialsDir = CT_FrameAssets.Root + "/Materials";
        public const string CupMaterialPath = MaterialsDir + "/CT_Cup.mat", RimMaterialPath = MaterialsDir + "/CT_CupRim.mat", CoffeeMaterialPath = MaterialsDir + "/CT_Coffee.mat";
        public const string SurfaceMeshPath = CT_FrameAssets.Root + "/Meshes/CT_CoffeeSurface.asset";
        public const string CupPrefabPath = CT_FrameAssets.Root + "/Resources/" + CT_Coffee.CupPrefabName + ".prefab";
        public const string TablesPrefabPath = CT_FrameAssets.Root + "/Prefabs/CT_Tables.prefab";
        public const string TablesMaterialPath = MaterialsDir + "/CT_Tables.mat";
        public const string PaintedShader = "InnerFrame/CafeTerrace/Painted";
        /// <summary>Coffee, black: its colour before the table's light.</summary>
        public static readonly Color CoffeeColour = new Color(0.17f, 0.10f, 0.06f);
        public const int SurfaceSegments = 24;
        /// <summary>The grip: player metres above the base, at the cup's side toward the hand (the cup has no handle).</summary>
        public const float GripHeight = 0.045f;

        [MenuItem("Tools/InnerFrame/Cafe Terrace/Coffee/Build Cup")]
        public static void Build()
        {
            var (mesh, cupSub, rimSub, names) = CupMesh();
            var light = TableLight(out int sampled);
            float saturation = CT_FrameSetup.Load<Material>(TablesMaterialPath).GetFloat("_Saturation");

            var cupMat = CT_FrameSetup.Material(CupMaterialPath, PaintedShader, m => Painted(m, CT_FrameSetup.Load<Texture2D>(CupTexturePath), light, saturation, CullMode.Off));
            var rimMat = CT_FrameSetup.Material(RimMaterialPath, PaintedShader, m => Painted(m, CT_FrameSetup.Load<Texture2D>(RimTexturePath), light, saturation, CullMode.Back));
            var coffeeMat = CT_FrameSetup.Material(CoffeeMaterialPath, PaintedShader, m => Painted(m, null, light * CoffeeColour, saturation, CullMode.Off));
            var surface = Surface();

            Directory.CreateDirectory(Path.GetDirectoryName(CupPrefabPath));
            bool exists = File.Exists(CupPrefabPath);
            var root = exists ? PrefabUtility.LoadPrefabContents(CupPrefabPath) : new GameObject(CT_Coffee.CupPrefabName);
            var body = CT_FrameSetup.Comp<Rigidbody>(root);
            body.isKinematic = true; body.useGravity = false;   // carried, and glided back, by code; never dropped
            var grab = CT_FrameSetup.Comp<XRGrabInteractable>(root);
            grab.movementType = XRBaseInteractable.MovementType.Kinematic;
            grab.throwOnDetach = false;
            grab.useDynamicAttach = false;

            // Serena's model, its base's centre on the origin (measured on the imported mesh, not assumed: the importer
            // turns the file's axes), at ModelScale
            var b = mesh.bounds;
            float s = CT_Cup.ModelScale;
            var model = CT_FrameSetup.Child(root, "Model");
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one * s;
            var offset = new Vector3(-b.center.x, -b.min.y, -b.center.z);
            var mats = new Material[2];
            mats[cupSub] = cupMat; mats[rimSub] = rimMat;
            MeshPart(model, "Cup", mesh, mats, offset);
            // the coffee: a disc of unit diameter, placed and sized by CT_Cup for its level (model metres, from the base)
            var coffee = CT_FrameSetup.Child(model, "Coffee");
            coffee.transform.localPosition = new Vector3(0f, CT_Cup.SurfaceHeight(1f), 0f);
            float d = 2f * CT_Cup.RadiusAt(CT_Cup.FullHeight) * CT_Cup.DiscFill;
            coffee.transform.localScale = new Vector3(d, 1f, d);
            CT_FrameSetup.Comp<MeshFilter>(coffee).sharedMesh = surface;
            Plain(CT_FrameSetup.Comp<MeshRenderer>(coffee)).sharedMaterial = coffeeMat;

            float height = (b.size.y) * s, radius = Mathf.Max(b.extents.x, b.extents.z) * s;
            // the rim's centre: where the drink zone is measured from (CT_Cup.Rim)
            var rim = CT_FrameSetup.Child(root, "RimCentre");
            rim.transform.localPosition = new Vector3(0f, height, 0f);
            // the hand holds it at its side, low, as a cup without a handle is held; the cup stands upright in the hand
            var grip = CT_FrameSetup.Child(root, "Grip");
            grip.transform.localPosition = new Vector3(0f, GripHeight, 0f);
            grip.transform.localRotation = Quaternion.identity;
            grab.attachTransform = grip.transform;

            var collider = CT_FrameSetup.Child(root, "Collider");
            var box = CT_FrameSetup.Comp<BoxCollider>(collider);
            box.center = new Vector3(0f, height * 0.5f, 0f);
            box.size = new Vector3(2f * radius, height, 2f * radius);
            box.isTrigger = false;

            PrefabUtility.SaveAsPrefabAsset(root, CupPrefabPath);
            if (exists) PrefabUtility.UnloadPrefabContents(root); else UnityEngine.Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            Debug.Log($"[CT Coffee] cup ready: {CupPrefabPath}; mesh \"{mesh.name}\", wall sub-mesh {cupSub}, rim {rimSub} (her materials, in order: {names}); " +
                      $"model bounds {b.min:F4} to {b.max:F4} (model m), height {height:F4}, radius {radius:F4} (player m); " +
                      $"table light {light} from {sampled} vertices of Table_09's top");
        }

        public static void BuildBatch() => Build();

        /// <summary>Serena's cup as imported: its one mesh, which sub-mesh is the wall and which the rim (the rim's lowest
        /// vertex is the higher of the two), and the names of her imported materials in sub-mesh order (for the log).</summary>
        public static (Mesh mesh, int wall, int rim, string names) CupMesh()
        {
            var model = CT_FrameSetup.Load<GameObject>(CupModelPath);
            var filters = model.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh != null).ToArray();
            if (filters.Length != 1 || filters[0].sharedMesh.subMeshCount != 2)
                throw new Exception($"[CT Coffee] {CupModelPath}: expected one mesh of two sub-meshes, found {filters.Length} mesh(es): " +
                                    string.Join(", ", filters.Select(f => $"{f.sharedMesh.name} ({f.sharedMesh.subMeshCount})")));
            var mesh = filters[0].sharedMesh;
            var renderer = filters[0].GetComponent<MeshRenderer>();
            string names = renderer != null ? string.Join(", ", renderer.sharedMaterials.Select(m => m != null ? m.name : "none")) : "no renderer";
            int rim = LowestY(mesh, 1) > LowestY(mesh, 0) ? 1 : 0;
            return (mesh, 1 - rim, rim, names);
        }

        /// <summary>The lowest vertex of one sub-mesh (mesh space).</summary>
        public static float LowestY(Mesh mesh, int sub)
        {
            var v = mesh.vertices;
            return mesh.GetIndices(sub).Select(i => v[i].y).DefaultIfEmpty(float.NaN).Min();
        }

        /// <summary>The light baked into Table_09's top, as CT_Painted reads it (colour² x the tables' _LightRange), averaged
        /// over the vertices of CT_Tables.fbx within its top's circle and within 2 cm of its top. `sampled`: how many.</summary>
        public static Color TableLight(out int sampled)
        {
            var prefab = CT_FrameSetup.Load<GameObject>(TablesPrefabPath);
            var box = prefab.transform.Find("Colliders/" + CT_Coffee.TableName)?.GetComponent<BoxCollider>();
            var filter = prefab.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.sharedMesh != null);
            if (box == null || filter == null) throw new Exception($"[CT Coffee] {TablesPrefabPath} has no {CT_Coffee.TableName} collider or no mesh");
            float range = CT_FrameSetup.Load<Material>(TablesMaterialPath).GetFloat("_LightRange");
            var toRoot = prefab.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            var boxToRoot = prefab.transform.worldToLocalMatrix * box.transform.localToWorldMatrix;
            Vector3 top = boxToRoot.MultiplyPoint3x4(box.center + Vector3.up * box.size.y * 0.5f);
            float r = boxToRoot.MultiplyVector(Vector3.right * box.size.x * 0.5f).magnitude;
            var v = filter.sharedMesh.vertices; var c = filter.sharedMesh.colors;
            if (c.Length != v.Length) throw new Exception($"[CT Coffee] CT_Tables' mesh has {c.Length} colours for {v.Length} vertices");
            Vector3 sum = Vector3.zero; sampled = 0;
            for (int i = 0; i < v.Length; i++)
            {
                var p = toRoot.MultiplyPoint3x4(v[i]);
                if (new Vector2(p.x - top.x, p.z - top.z).magnitude > r || Mathf.Abs(p.y - top.y) > 0.02f) continue;
                sum += new Vector3(c[i].r * c[i].r, c[i].g * c[i].g, c[i].b * c[i].b) * range;
                sampled++;
            }
            if (sampled == 0) throw new Exception($"[CT Coffee] No vertex of CT_Tables within {CT_Coffee.TableName}'s top (at {top}, radius {r})");
            sum /= sampled;
            return new Color(sum.x, sum.y, sum.z, 1f);
        }

        static void Painted(Material m, Texture2D texture, Color light, float saturation, CullMode cull)
        {
            m.SetTexture("_BaseMap", texture);   // Serena's texture itself, by reference (null: the shader's white)
            m.SetFloat("_TexGain", 1f);
            m.SetFloat("_TexDesat", 0f);
            m.SetColor("_Tint", new Color(light.r, light.g, light.b, 1f));
            m.SetFloat("_VertexLight", 0f);      // her mesh has no baked light: the table's, in _Tint
            m.SetFloat("_Saturation", saturation);
            m.SetFloat("_Cull", (float)cull);    // the cup's wall is one surface: seen from inside too
        }

        static void MeshPart(GameObject model, string name, Mesh mesh, Material[] materials, Vector3 offset)
        {
            var go = CT_FrameSetup.Child(model, name);
            go.transform.localPosition = offset;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            CT_FrameSetup.Comp<MeshFilter>(go).sharedMesh = mesh;
            Plain(CT_FrameSetup.Comp<MeshRenderer>(go)).sharedMaterials = materials;
        }

        static MeshRenderer Plain(MeshRenderer r)
        {
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return r;
        }

        /// <summary>The coffee's surface: a flat disc of unit diameter in the XZ plane, facing up, SurfaceSegments round.</summary>
        static Mesh Surface()
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(SurfaceMeshPath);
            bool created = mesh == null;
            if (created) mesh = new Mesh { name = "CT_CoffeeSurface" };
            var v = new Vector3[SurfaceSegments + 1];
            var uv = new Vector2[SurfaceSegments + 1];
            var t = new int[SurfaceSegments * 3];
            v[0] = Vector3.zero; uv[0] = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < SurfaceSegments; i++)
            {
                float a = 2f * Mathf.PI * i / SurfaceSegments;
                v[i + 1] = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.5f;
                uv[i + 1] = new Vector2(0.5f + 0.5f * Mathf.Cos(a), 0.5f + 0.5f * Mathf.Sin(a));
                // clockwise seen from above: Unity's front face, so it faces up
                t[i * 3] = 0; t[i * 3 + 1] = 1 + (i + 1) % SurfaceSegments; t[i * 3 + 2] = 1 + i;
            }
            mesh.Clear();
            mesh.vertices = v; mesh.uv = uv; mesh.triangles = t;
            mesh.normals = Enumerable.Repeat(Vector3.up, v.Length).ToArray();
            mesh.RecalculateBounds();
            Directory.CreateDirectory(Path.GetDirectoryName(SurfaceMeshPath));
            if (created) AssetDatabase.CreateAsset(mesh, SurfaceMeshPath); else EditorUtility.SetDirty(mesh);
            return mesh;
        }
    }
}
