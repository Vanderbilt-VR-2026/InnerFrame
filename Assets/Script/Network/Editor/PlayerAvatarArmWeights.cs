using System;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Part of Build Player Avatars: frees each body's arms from its torso in the skin weights, on a copy of the FBX's
/// mesh (Avatars/&lt;name&gt;_Body.asset), which the prefab then uses. The FBX, its Humanoid and its rest pose stay as
/// they are.
///
/// Bone heat (Mixamo's, Blender's) leaks the arms into the torso and the torso into the arms: a lifted arm pulled a
/// sheet of jacket or bodice up from the side, and the inside of the upper arm stayed half on the chest (in your
/// own view, where PlayerViewArms folds the torso away, the arm tore toward the neck). So:
///   1. arm vertices further than 6-10 cm from the shoulder joint carry no torso weight;
///   2. torso vertices lose their arm weight from 3.5 to 5.5 cm away from the arm bones (the Girl's build in Blender
///      already did this one).
/// Distances are for a 1.6 m body and scale with the model. Art/Source/Avatars/fix_arm_weights.py does the same in
/// Blender, for a model that is still being made there.
/// </summary>
public static class PlayerAvatarArmWeights
{
    public static Mesh Free(string name, string dir, SkinnedMeshRenderer smr, Animator animator)
    {
        var src = smr.sharedMesh;
        var mesh = UnityEngine.Object.Instantiate(src);
        mesh.name = name + "_Body";
        var bones = smr.bones;
        var bind = mesh.bindposes;
        Vector3 P(int i) => bind[i].inverse.MultiplyPoint3x4(Vector3.zero);   // a bone's joint, in mesh space
        int Index(HumanBodyBones b)
        {
            var t = animator.GetBoneTransform(b);
            return t != null ? Array.IndexOf(bones, t) : -1;
        }

        var size = mesh.bounds.size;
        float S = Mathf.Max(size.x, size.y, size.z) / 1.6f;
        var side = new int[bones.Length];   // 0 not an arm bone, 1 left, 2 right
        var clavicle = new bool[bones.Length];
        var shoulder = new Vector3[3];
        var segs = new (Vector3 a, Vector3 b)[3][];
        foreach (var (s, upper, lower, hand, clav) in new[]
        {
            (1, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.LeftShoulder),
            (2, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, HumanBodyBones.RightShoulder),
        })
        {
            int u = Index(upper), l = Index(lower), h = Index(hand), c = Index(clav);
            if (u < 0 || l < 0 || h < 0) { Debug.LogWarning($"[PlayerAvatarArmWeights] {name}: arm bones not skinned, weights left as they are"); return src; }
            side[u] = side[l] = s;
            var handT = bones[h];
            for (int i = 0; i < bones.Length; i++)
                if (bones[i] != null && (bones[i] == handT || bones[i].IsChildOf(handT))) side[i] = s;   // the fingers too
            if (c >= 0) clavicle[c] = true;
            shoulder[s] = P(u);
            var tip = P(h) + (P(h) - P(l)) * 0.45f;
            segs[s] = new[] { (P(u), P(l)), (P(l), P(h)), (P(h), tip) };
        }
        int fallback = Index(HumanBodyBones.Chest);
        if (fallback < 0) fallback = Index(HumanBodyBones.Spine);

        var verts = mesh.vertices;
        var bw = mesh.boneWeights;
        int freed = 0, faded = 0;
        var idx = new int[4];
        var w = new float[4];
        for (int v = 0; v < verts.Length; v++)
        {
            Read(bw[v], idx, w);
            float left = 0f, right = 0f;
            for (int k = 0; k < 4; k++) { if (side[idx[k]] == 1) left += w[k]; else if (side[idx[k]] == 2) right += w[k]; }
            float arm = left + right;
            bool changed = false;
            if (arm >= 0.5f)
            {
                // 1) on the arm: no torso weight away from the shoulder joint
                int s = left >= right ? 1 : 2;
                float keep = 1f - Smooth(((verts[v] - shoulder[s]).magnitude - 0.06f * S) / (0.04f * S));
                if (keep < 1f)
                    for (int k = 0; k < 4; k++)
                        if (w[k] > 0f && side[idx[k]] == 0 && !clavicle[idx[k]]) { w[k] *= keep; changed = true; }
            }
            else if (arm > 0f)
            {
                // 2) on the torso: arm weight fades out away from the arm bones
                for (int k = 0; k < 4; k++)
                {
                    int s = side[idx[k]];
                    if (s == 0 || w[k] <= 0f) continue;
                    float d = float.MaxValue;
                    foreach (var (a, b) in segs[s]) d = Mathf.Min(d, SegDist(verts[v], a, b));
                    w[k] *= 1f - Smooth((d - 0.035f * S) / (0.020f * S));
                    changed = true;
                }
                float sum = w[0] + w[1] + w[2] + w[3];
                if (sum < 0.05f && fallback >= 0) { idx[0] = fallback; w[0] = 1f; w[1] = w[2] = w[3] = 0f; }
            }
            if (!changed) continue;
            if (arm >= 0.5f) freed++; else faded++;
            bw[v] = Write(idx, w);
        }
        mesh.boneWeights = bw;

        string path = $"{dir}/{name}_Body.asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null) { EditorUtility.CopySerialized(mesh, existing); UnityEngine.Object.DestroyImmediate(mesh); mesh = existing; }
        else AssetDatabase.CreateAsset(mesh, path);
        // the game only draws it: no CPU copy of the vertices at runtime
        var so = new SerializedObject(mesh);
        so.FindProperty("m_IsReadable").boolValue = false;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(mesh);
        Debug.Log($"[PlayerAvatarArmWeights] {path}: torso weight off {freed} arm vertices, arm weight faded on {faded} torso vertices");
        return mesh;
    }

    const float ForearmShare = 0.9f;   // a vertex is on the forearm with at least this much forearm and hand weight

    /// <summary>
    /// Just the forearms and hands of <paramref name="smr"/>'s mesh (Avatars/&lt;name&gt;_Forearms.asset), for your own
    /// view (PlayerViewArms): the triangles whose three vertices are each skinned at least ForearmShare to one side's
    /// forearm and hand. The upper sleeves, the elbow's bend and everything else are left out, so nothing of the arm
    /// shows above the elbow and nothing stretches to the folded body. Same bones and bindposes as the body.
    /// With <paramref name="skinOnly"/> (the body's base colour), the sleeves and cuffs go too: only triangles whose
    /// colour there is skin (the Girl's lace cuffs are too spiky to look at from this close).
    /// </summary>
    public static Mesh Forearms(string name, string dir, SkinnedMeshRenderer smr, Animator animator, Texture2D skinOnly = null)
    {
        var src = smr.sharedMesh;
        var bones = smr.bones;
        var side = new int[bones.Length];
        foreach (var (s, lower, hand) in new[]
        {
            (1, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand),
            (2, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand),
        })
        {
            var l = animator.GetBoneTransform(lower);
            if (l == null) return null;
            for (int i = 0; i < bones.Length; i++)
                if (bones[i] != null && (bones[i] == l || bones[i].IsChildOf(l))) side[i] = s;   // hand and fingers too
        }

        var bw = src.boneWeights;
        var on = new bool[bw.Length];
        var idx = new int[4];
        var w = new float[4];
        for (int v = 0; v < bw.Length; v++)
        {
            Read(bw[v], idx, w);
            float left = 0f, right = 0f;
            for (int k = 0; k < 4; k++) { if (side[idx[k]] == 1) left += w[k]; else if (side[idx[k]] == 2) right += w[k]; }
            on[v] = Mathf.Max(left, right) >= ForearmShare;
        }

        var cloth = Cloth(src, on, skinOnly, out int skinDropped);

        // keep those triangles, and only the vertices they use
        var map = new int[bw.Length];
        for (int i = 0; i < map.Length; i++) map[i] = -1;
        var kept = new System.Collections.Generic.List<int>();
        var subTris = new System.Collections.Generic.List<int>[src.subMeshCount];
        for (int sm = 0; sm < src.subMeshCount; sm++)
        {
            subTris[sm] = new System.Collections.Generic.List<int>();
            var tris = src.GetTriangles(sm);
            for (int t = 0; t < tris.Length; t += 3)
            {
                if (!on[tris[t]] || !on[tris[t + 1]] || !on[tris[t + 2]]) continue;
                if (cloth != null && cloth.Contains((sm, t))) continue;
                for (int k = 0; k < 3; k++)
                {
                    int v = tris[t + k];
                    if (map[v] < 0) { map[v] = kept.Count; kept.Add(v); }
                    subTris[sm].Add(map[v]);
                }
            }
        }
        if (kept.Count == 0) { Debug.LogWarning($"[PlayerAvatarArmWeights] {name}: no forearm triangles; your own view shows the whole arm"); return null; }

        T[] Pick<T>(T[] all) { if (all == null || all.Length != bw.Length) return null; var o = new T[kept.Count]; for (int i = 0; i < o.Length; i++) o[i] = all[kept[i]]; return o; }
        // filled in place (a copy over a saved mesh of another size keeps stale buffers: scrambled triangles)
        string path = $"{dir}/{name}_Forearms.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        bool isNew = mesh == null;
        if (isNew) mesh = new Mesh();
        else { var ro = new SerializedObject(mesh); ro.FindProperty("m_IsReadable").boolValue = true; ro.ApplyModifiedPropertiesWithoutUndo(); }
        mesh.Clear();
        mesh.name = name + "_Forearms";
        mesh.indexFormat = kept.Count > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        mesh.vertices = Pick(src.vertices);
        var normals = Pick(src.normals); if (normals != null) mesh.normals = normals;
        var tangents = Pick(src.tangents); if (tangents != null) mesh.tangents = tangents;
        var colors = Pick(src.colors); if (colors != null) mesh.colors = colors;
        var uv = new System.Collections.Generic.List<Vector4>();
        for (int ch = 0; ch < 8; ch++)
        {
            src.GetUVs(ch, uv);
            if (uv.Count != bw.Length) continue;
            var o = new System.Collections.Generic.List<Vector4>(kept.Count);
            foreach (var v in kept) o.Add(uv[v]);
            mesh.SetUVs(ch, o);
        }
        mesh.boneWeights = Pick(bw);
        mesh.bindposes = src.bindposes;
        mesh.subMeshCount = src.subMeshCount;
        for (int sm = 0; sm < src.subMeshCount; sm++) mesh.SetTriangles(subTris[sm], sm);
        mesh.RecalculateBounds();

        if (isNew) AssetDatabase.CreateAsset(mesh, path);
        var so = new SerializedObject(mesh);
        so.FindProperty("m_IsReadable").boolValue = false;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(mesh);
        Debug.Log($"[PlayerAvatarArmWeights] {path}: {kept.Count} of {bw.Length} vertices, the forearms and hands" +
                  (skinOnly != null ? $" ({skinDropped} sleeve and cuff triangles left out)" : ""));
        return mesh;
    }

    const int MinCloth = 25;   // triangles: a smaller patch of cloth colour inside the skin is a spot, not a sleeve

    // With a base colour: the forearm triangles (all three vertices on) whose colour isn't skin, in connected patches
    // of at least MinCloth triangles (sleeves and cuffs). Smaller patches stay, so an off-colour spot on the skin
    // isn't a hole. Vertices are joined by position, across UV seams.
    static System.Collections.Generic.HashSet<(int, int)> Cloth(Mesh src, bool[] on, Texture2D colour, out int dropped)
    {
        dropped = 0;
        var uv0 = colour != null ? src.uv : null;
        if (uv0 == null || uv0.Length != on.Length) return null;
        var verts = src.vertices;
        var weld = new int[verts.Length];
        var byPos = new System.Collections.Generic.Dictionary<Vector3Int, int>();
        for (int v = 0; v < verts.Length; v++)
        {
            var key = Vector3Int.RoundToInt(verts[v] * 10000f);   // a tenth of a millimetre
            if (!byPos.TryGetValue(key, out int id)) byPos[key] = id = byPos.Count;
            weld[v] = id;
        }
        var parent = new int[byPos.Count];
        for (int i = 0; i < parent.Length; i++) parent[i] = i;
        int Find(int x) { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; }

        var tris = new System.Collections.Generic.List<(int sm, int t, int a)>();
        for (int sm = 0; sm < src.subMeshCount; sm++)
        {
            var tr = src.GetTriangles(sm);
            for (int t = 0; t < tr.Length; t += 3)
            {
                int a = tr[t], b = tr[t + 1], c = tr[t + 2];
                if (!on[a] || !on[b] || !on[c]) continue;
                bool skin = true;
                foreach (var uv in new[] { uv0[a], uv0[b], uv0[c], (uv0[a] + uv0[b] + uv0[c]) / 3f })
                    if (!IsSkin(colour.GetPixelBilinear(uv.x, uv.y))) { skin = false; break; }
                if (skin) continue;
                parent[Find(weld[b])] = Find(weld[a]);
                parent[Find(weld[c])] = Find(weld[a]);
                tris.Add((sm, t, weld[a]));
            }
        }
        var size = new System.Collections.Generic.Dictionary<int, int>();
        foreach (var x in tris) { int r = Find(x.a); size[r] = size.TryGetValue(r, out int n) ? n + 1 : 1; }
        var result = new System.Collections.Generic.HashSet<(int, int)>();
        foreach (var x in tris) if (size[Find(x.a)] >= MinCloth) result.Add((x.sm, x.t));
        dropped = result.Count;
        return result;
    }

    // Skin, not cloth: light and warm, but not the saturated red or the dark lace of the Girl's dress.
    static bool IsSkin(Color c)
    {
        Color.RGBToHSV(c, out float h, out float sat, out float val);
        return val > 0.45f && sat < 0.5f && (h < 0.12f || h > 0.97f);
    }

    static void Read(BoneWeight b, int[] idx, float[] w)
    {
        idx[0] = b.boneIndex0; idx[1] = b.boneIndex1; idx[2] = b.boneIndex2; idx[3] = b.boneIndex3;
        w[0] = b.weight0; w[1] = b.weight1; w[2] = b.weight2; w[3] = b.weight3;
    }

    // renormalised, heaviest first (Unity expects them sorted)
    static BoneWeight Write(int[] idx, float[] w)
    {
        var order = new[] { 0, 1, 2, 3 };
        Array.Sort(order, (a, b) => w[b].CompareTo(w[a]));
        float sum = w[0] + w[1] + w[2] + w[3];
        if (sum <= 1e-6f) sum = 1f;
        float W(int k) => w[order[k]] / sum;
        int I(int k) => w[order[k]] > 0f ? idx[order[k]] : 0;
        return new BoneWeight
        {
            boneIndex0 = I(0), weight0 = W(0), boneIndex1 = I(1), weight1 = W(1),
            boneIndex2 = I(2), weight2 = W(2), boneIndex3 = I(3), weight3 = W(3),
        };
    }

    static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

    static float SegDist(Vector3 p, Vector3 a, Vector3 b)
    {
        var ab = b - a;
        float t = ab.sqrMagnitude > 1e-12f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
        return (p - (a + ab * t)).magnitude;
    }
}
