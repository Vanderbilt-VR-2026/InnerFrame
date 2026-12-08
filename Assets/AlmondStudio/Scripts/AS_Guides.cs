using UnityEngine;

namespace InnerFrame.AlmondStudio
{
    /// <summary>
    /// What shows the player where to paint: for each branch still to paint, a faint line along the part not yet
    /// painted, lifted off the bark toward the viewer, and a small glowing dot where it starts; the branch being
    /// followed glows brighter. And the brush's beam. Line renderers with AS_Glow.shader.
    /// Before that, what to take (Theo's letter, then the brush by the window): a gold outline and an arrow over it.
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

        // ------------------------------------------------------------------------------- what to take now

        // the brush as AS_Bootstrap.Brush builds it, in its own space: the handle along z, then the flat head
        const float HandleRadius = 0.008f, HandleHalf = 0.13f, HeadZ = 0.15f, BrushTop = 0.17f;
        static readonly Vector3 HeadSize = new Vector3(0.022f, 0.008f, 0.04f);
        // while the thing is out of view, the arrow floats this far ahead, this far from the view's middle toward it
        const float TurnAhead = 0.9f, TurnOffset = 16f, TurnSlack = 6f;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        Transform cueBrush, cueLetter, cueHandle, cueHead, cueSheet, cueArrow, cueOn;
        Vector2 letterSize;
        Material cueMaterial;
        Mesh cueMesh;
        bool cueTurning;

        /// <summary>The outline is the tree's ink outline in gold: a slightly fatter copy of which only the inside is
        /// drawn (AS_Ink), so a rim shows round the brush or the letter. Its width is in metres, not pixels, so it is
        /// never a shimmering hairline up close. Nothing here has a collider. `letter` may be null (the capsule).</summary>
        public void BuildCue(Transform brush, Transform letter, Vector2 sheet, Material ink)
        {
            if (brush == null || ink == null) return;
            cueBrush = brush;
            cueLetter = letter;
            letterSize = sheet;
            cueMaterial = new Material(ink) { name = "AS_Cue (runtime)" };
            cueHandle = CuePart(brush, PrimitiveType.Cylinder, "Outline handle");
            cueHandle.localRotation = Quaternion.Euler(90f, 0f, 0f);
            cueHead = CuePart(brush, PrimitiveType.Cube, "Outline head");
            cueHead.localPosition = new Vector3(0f, 0f, HeadZ);
            if (letter != null) cueSheet = CuePart(letter, PrimitiveType.Cube, "Outline sheet");
            cueMesh = ArrowMesh();
            var go = new GameObject("Take arrow", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false);
            go.GetComponent<MeshFilter>().sharedMesh = cueMesh;
            Plain(go.GetComponent<MeshRenderer>());
            cueArrow = go.transform;
            cueArrow.gameObject.SetActive(false);
        }

        Transform CuePart(Transform parent, PrimitiveType type, string name)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            Plain(go.GetComponent<MeshRenderer>());
            go.SetActive(false);
            return go.transform;
        }

        void Plain(MeshRenderer r)
        {
            r.sharedMaterial = cueMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        /// <summary>Every frame: `thing` (the brush or the letter BuildCue got; null: neither) is what to take now. It
        /// pulses; `pointed` (a hand is at it, or its ray) keeps it bright. `eyes`: the player's head.</summary>
        public void Cue(AS_Layout l, Transform thing, bool pointed, Transform eyes, float dt)
        {
            if (cueMaterial == null) return;
            bool brush = thing != null && thing == cueBrush, letter = thing != null && thing == cueLetter;
            if (!brush && !letter) thing = null;
            bool changed = thing != cueOn;
            if (changed)
            {
                cueOn = thing;
                cueTurning = false;
                if (cueHandle != null) { cueHandle.gameObject.SetActive(brush); cueHead.gameObject.SetActive(brush); }
                if (cueSheet != null) cueSheet.gameObject.SetActive(letter);
            }
            bool arrow = thing != null && l.cueArrow > 0f;
            if (cueArrow.gameObject.activeSelf != arrow) { cueArrow.gameObject.SetActive(arrow); changed = true; }
            if (thing == null) return;

            float wave = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * l.cuePulse * Time.time);
            float k = pointed ? 1f : wave;
            float w = Mathf.Lerp(l.cueWidth.x, l.cueWidth.y, k);
            cueMaterial.SetColor(BaseColorId, Color.Lerp(l.cueColour, l.cueBright, k));
            Vector3 top;
            if (brush)
            {
                // the handle's outline ends where the head starts, so it never covers the head
                cueHandle.localPosition = new Vector3(0f, 0f, -w / 2f);
                cueHandle.localScale = new Vector3((HandleRadius + w) * 2f, HandleHalf + w / 2f, (HandleRadius + w) * 2f);
                cueHead.localScale = HeadSize + Vector3.one * (2f * w);
                top = thing.TransformPoint(new Vector3(0f, 0f, BrushTop));
            }
            else
            {
                cueSheet.localScale = new Vector3(letterSize.x + 2f * w, letterSize.y + 2f * w, 2f * w);
                // over the sheet's middle, above its highest corner however he holds it
                top = thing.position + Vector3.up * (Mathf.Abs(thing.up.y) * letterSize.y + Mathf.Abs(thing.right.y) * letterSize.x) * 0.5f;
            }
            if (!arrow) return;

            Vector3 at = top + Vector3.up * (0.03f + 0.03f * wave);
            var turn = Quaternion.identity;
            if (eyes != null)
            {
                var to = thing.position - eyes.position;
                float off = Vector3.Angle(eyes.forward, to);
                cueTurning = off > l.cueTurnDegrees + (cueTurning ? 0f : TurnSlack);
                if (cueTurning)
                {
                    // out of view: in front of you, pointing the way
                    var ahead = Vector3.RotateTowards(eyes.forward, to.normalized, TurnOffset * Mathf.Deg2Rad, 0f);
                    var way = Vector3.ProjectOnPlane(to, ahead);
                    if (way.sqrMagnitude < 1e-4f) way = eyes.right;
                    way.Normalize();
                    at = eyes.position + ahead * TurnAhead + way * (0.03f * wave);
                    turn = Quaternion.FromToRotation(Vector3.down, way);
                }
            }
            // it glides between the two places, so your eyes can follow it to the thing
            float glide = changed ? 1f : 1f - Mathf.Exp(-8f * dt);
            cueArrow.position = Vector3.Lerp(cueArrow.position, at, glide);
            cueArrow.rotation = Quaternion.Slerp(cueArrow.rotation, turn, glide);
            cueArrow.localScale = Vector3.one * l.cueArrow;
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
