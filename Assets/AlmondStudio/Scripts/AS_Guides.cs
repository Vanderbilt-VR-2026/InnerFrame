using UnityEngine;

namespace InnerFrame.AlmondStudio
{
    /// <summary>
    /// What shows the player where to paint: for each branch still to paint, a faint line along the part not yet
    /// painted, lifted off the bark toward the viewer, and a small glowing dot where it starts; the branch being
    /// followed glows brighter. And the brush's beam. Line renderers with AS_Glow.shader.
    /// Before that, which brush to take: a gold outline round the one by the window and an arrow bobbing over it.
    /// </summary>
    public class AS_Guides : MonoBehaviour
    {
        const int Samples = 40;
        const float Width = 0.008f, DotSize = 0.04f;
        static readonly Color Idle = new Color(1f, 0.96f, 0.82f, 0.4f), Active = new Color(1f, 0.93f, 0.7f, 0.9f);

        LineRenderer[] lines;
        Transform[] dots;
        LineRenderer beam;
        float shown, showTarget;

        public void Build(AS_Branch[] branches, Material glow, Material dotMaterial)
        {
            lines = new LineRenderer[branches.Length];
            dots = new Transform[branches.Length];
            for (int i = 0; i < branches.Length; i++)
            {
                if (!branches[i].Paintable) continue;
                var go = new GameObject("Guide " + branches[i].Name);
                go.transform.SetParent(transform, false);
                lines[i] = Line(go, glow, Width);
                lines[i].positionCount = Samples;
                var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                dot.name = "Start " + branches[i].Name;
                DestroyImmediate(dot.GetComponent<Collider>());
                dot.transform.SetParent(transform, false);
                dot.transform.localScale = Vector3.one * DotSize;
                dot.GetComponent<MeshRenderer>().sharedMaterial = dotMaterial;   // a plain unlit colour: a sphere has no vertex colours
                dots[i] = dot.transform;
            }
            var b = new GameObject("Beam");
            b.transform.SetParent(transform, false);
            beam = Line(b, glow, 0.006f);
            beam.positionCount = 2;
            beam.enabled = false;
        }

        static LineRenderer Line(GameObject go, Material glow, float width)
        {
            var l = go.AddComponent<LineRenderer>();
            l.sharedMaterial = glow;
            l.useWorldSpace = true;
            l.widthMultiplier = width;
            l.numCapVertices = 2;
            l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            l.receiveShadows = false;
            return l;
        }

        /// <summary>The guides fade in (brush in hand) and out (the ending).</summary>
        public void Show(bool on) => showTarget = on ? 1f : 0f;

        /// <summary>`viewer`: where the line is lifted toward (the player's head).</summary>
        public void Refresh(AS_Branch[] branches, int active, Vector3 viewer, float dt)
        {
            if (lines == null) return;
            shown = Mathf.MoveTowards(shown, showTarget, dt * 2f);
            for (int i = 0; i < branches.Length && i < lines.Length; i++)
            {
                if (lines[i] == null) continue;
                var br = branches[i];
                bool visible = !br.Done && shown > 0.01f;
                lines[i].enabled = visible;
                dots[i].gameObject.SetActive(visible);
                if (!visible) continue;
                for (int k = 0; k < Samples; k++)
                {
                    float t = Mathf.Lerp(br.progress, 1f, k / (Samples - 1f));
                    lines[i].SetPosition(k, Lifted(br, t, viewer));
                }
                var c = i == active ? Active : Idle;
                c.a *= shown;
                lines[i].startColor = c;
                lines[i].endColor = new Color(c.r, c.g, c.b, c.a * 0.4f);
                dots[i].position = Lifted(br, br.progress, viewer);
                dots[i].localScale = Vector3.one * DotSize * (i == active ? 1.4f : 1f + 0.2f * Mathf.Sin(Time.time * 3f + i));
            }
        }

        static Vector3 Lifted(AS_Branch br, float t, Vector3 viewer)
        {
            Vector3 p = br.WorldAt(t);
            return p + (viewer - p).normalized * (br.RadiusAt(t) + 0.012f);
        }

        public void Beam(Vector3 from, Vector3 to, bool strong)
        {
            beam.enabled = true;
            beam.SetPosition(0, from);
            beam.SetPosition(1, to);
            var c = strong ? new Color(1f, 0.92f, 0.7f, 0.9f) : new Color(1f, 0.95f, 0.85f, 0.25f);
            beam.startColor = c;
            beam.endColor = new Color(c.r, c.g, c.b, c.a * 0.3f);
        }

        public void HideBeam() { if (beam != null) beam.enabled = false; }

        // ------------------------------------------------------------------------------- which brush to take

        // the brush as AS_Bootstrap.Brush builds it, in its own space: the handle along z, then the flat head
        const float HandleRadius = 0.008f, HandleHalf = 0.13f, HeadZ = 0.15f, BrushTop = 0.17f;
        static readonly Vector3 HeadSize = new Vector3(0.022f, 0.008f, 0.04f);
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        Transform cueBrush, cueHandle, cueHead, cueArrow;
        Material cueMaterial;
        Mesh cueMesh;

        /// <summary>The outline is the tree's ink outline in gold: a slightly fatter copy of which only the inside is
        /// drawn (AS_Ink), so a rim shows round the brush. Its width is in metres, not pixels, so it is never a
        /// shimmering hairline up close. Nothing here has a collider.</summary>
        public void BuildBrushCue(Transform brush, Material ink)
        {
            if (brush == null || ink == null) return;
            cueBrush = brush;
            cueMaterial = new Material(ink) { name = "AS_BrushCue (runtime)" };
            cueHandle = CuePart(brush, PrimitiveType.Cylinder, "Outline handle");
            cueHandle.localRotation = Quaternion.Euler(90f, 0f, 0f);
            cueHead = CuePart(brush, PrimitiveType.Cube, "Outline head");
            cueHead.localPosition = new Vector3(0f, 0f, HeadZ);
            cueMesh = ArrowMesh();
            var go = new GameObject("Brush arrow", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false);
            go.GetComponent<MeshFilter>().sharedMesh = cueMesh;
            Plain(go.GetComponent<MeshRenderer>());
            cueArrow = go.transform;
            BrushCue(null, false, false);
        }

        Transform CuePart(Transform parent, PrimitiveType type, string name)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            Plain(go.GetComponent<MeshRenderer>());
            return go.transform;
        }

        void Plain(MeshRenderer r)
        {
            r.sharedMaterial = cueMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        /// <summary>Every frame: the cue pulses while `on`; `pointed` (a hand is at the brush, or its ray) keeps it bright.</summary>
        public void BrushCue(AS_Layout l, bool on, bool pointed)
        {
            if (cueMaterial == null || cueBrush == null) return;
            on &= l != null;
            if (cueHandle.gameObject.activeSelf != on) { cueHandle.gameObject.SetActive(on); cueHead.gameObject.SetActive(on); }
            bool arrow = on && l.brushCueArrow > 0f;
            if (cueArrow.gameObject.activeSelf != arrow) cueArrow.gameObject.SetActive(arrow);
            if (!on) return;

            float wave = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * l.brushCuePulse * Time.time);
            float k = pointed ? 1f : wave;
            float w = Mathf.Lerp(l.brushCueWidth.x, l.brushCueWidth.y, k);
            cueMaterial.SetColor(BaseColorId, Color.Lerp(l.brushCueColour, l.brushCueBright, k));
            // the handle's outline ends where the head starts, so it never covers the head
            cueHandle.localPosition = new Vector3(0f, 0f, -w / 2f);
            cueHandle.localScale = new Vector3((HandleRadius + w) * 2f, HandleHalf + w / 2f, (HandleRadius + w) * 2f);
            cueHead.localScale = HeadSize + Vector3.one * (2f * w);
            if (!arrow) return;
            cueArrow.position = cueBrush.TransformPoint(0f, 0f, BrushTop) + Vector3.up * (0.03f + 0.03f * wave);
            cueArrow.rotation = Quaternion.identity;
            cueArrow.localScale = Vector3.one * l.brushCueArrow;
        }

        /// <summary>A round arrow pointing down, 1 high, its point at the origin: the same from every side.</summary>
        static Mesh ArrowMesh()
        {
            const int n = 16;
            // radius and height from the point up: the cone, the step in to the shaft, the shaft, its closed top
            var ring = new[] { new Vector2(0f, 0f), new Vector2(0.3f, 0.5f), new Vector2(0.11f, 0.5f), new Vector2(0.11f, 1f), new Vector2(0f, 1f) };
            var v = new Vector3[ring.Length * n];
            var tri = new int[(ring.Length - 1) * n * 6];
            int at = 0;
            for (int r = 0; r < ring.Length; r++)
                for (int i = 0; i < n; i++)
                {
                    float a = 2f * Mathf.PI * i / n;
                    v[r * n + i] = new Vector3(Mathf.Cos(a) * ring[r].x, ring[r].y, Mathf.Sin(a) * ring[r].x);
                    if (r == ring.Length - 1) continue;
                    int p = r * n + i, q = r * n + (i + 1) % n;
                    tri[at++] = p; tri[at++] = p + n; tri[at++] = q;
                    tri[at++] = q; tri[at++] = p + n; tri[at++] = q + n;
                }
            var mesh = new Mesh { name = "AS brush arrow (runtime)", vertices = v, triangles = tri };
            mesh.RecalculateBounds();
            return mesh;
        }

        void OnDestroy()
        {
            if (cueMaterial != null) Destroy(cueMaterial);
            if (cueMesh != null) Destroy(cueMesh);
        }
    }
}
