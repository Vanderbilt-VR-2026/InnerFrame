using System.Collections.Generic;
using InnerFrame.ArtworkCici;
using InnerFrame.Tutorial;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using CommonUsages = UnityEngine.XR.CommonUsages;

namespace InnerFrame.Gallery
{
    /// <summary>Local guidance in the Gallery. The painting's own menu remains the only way to enter from the trail.</summary>
    [DefaultExecutionOrder(1100)]
    public sealed class GalleryVisitGuide : MonoBehaviour
    {
        // The rug rises 10 mm above the floor. Keep the paint just above it, free of colliders and raycasts.
        const float PaintHeight = .016f;
        const float ReadingDistance = .90f;
        const float HintDuration = 7f;
        public float IdleDelay { get; set; } = 20f;
        public bool TrailVisible => paint != null && paint.enabled && paint.gameObject.activeInHierarchy;
        public bool HintVisible => hint != null && hint.Visible;
        public string HintText => hint != null ? hint.Shown : null;
        public string Destination { get; private set; }
        public IReadOnlyList<Vector3> Route => route;

        GalleryPainting[] paintings;
        ArtworkCiciActions[] cards;
        GalleryPainting target;
        Transform portrait;
        SpeechToProxy portraitVoice;
        const string PortraitName = "SelfPortrait";
        const float LookSeconds = 1.5f;
        float looking;
        bool metVincent;
        public bool GuidingToPortrait => Destination == PortraitName;
        Vector3 Centre => GuidingToPortrait ? portrait.position : target.Centre;
        Vector3 Facing => GuidingToPortrait ? portrait.forward : target.transform.forward;
        WayfindingHint hint;
        Transform eyes;
        Vector3 lastPosition, lastStart;
        Quaternion lastRotation;
        Vector2 pointer;
        float idleSince, shownAt;
        bool offered, dirty = true;
        readonly List<Vector3> route = new List<Vector3>();
        readonly List<Bounds> obstacles = new List<Bounds>();
        readonly List<Vector3> nodes = new List<Vector3>();
        float[] distances;
        bool[] visited;
        int[] previous;
        MeshRenderer paint;
        Mesh mesh;
        Material ink;
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<int> indices = new List<int>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            SceneManager.sceneLoaded -= Loaded;
            SceneManager.sceneLoaded += Loaded;
            Loaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        static void Loaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            // An early entry through the frame or My Visit is an intentional shortcut.
            if (scene.name == "PaintedBedroom") GalleryExperience.FinishPortrait();
            if (scene.name != PaintingNames.Gallery) return;
            foreach (var guide in FindObjectsByType<GalleryVisitGuide>(FindObjectsSortMode.None))
                if (guide.gameObject.scene == scene) return;
            var go = new GameObject("Gallery visitor guidance");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<GalleryVisitGuide>();
        }

        void Start()
        {
            paintings = FindObjectsByType<GalleryPainting>(FindObjectsSortMode.None);
            cards = FindObjectsByType<ArtworkCiciActions>(FindObjectsSortMode.None);
            var slot = GameObject.Find("Slot_SelfPortrait");
            var speaker = GameObject.Find("VanGogh_Portrait");
            var anchor = slot != null ? slot : speaker;
            if (anchor != null && anchor.scene == gameObject.scene) portrait = anchor.transform;
            if (speaker != null && speaker.scene == gameObject.scene) portraitVoice = speaker.GetComponent<SpeechToProxy>();
            Physics.SyncTransforms();
            MapRoom();
            var shader = Resources.Load<Shader>("GalleryGildedTrail");
            if (shader != null)
            {
                // Resolve native shader handles on Unity's main thread, never during type loading.
                lengthId = Shader.PropertyToID("_PathMetres");
                sweepId = Shader.PropertyToID("_Sweep");
                ink = new Material(shader) { name = "Gallery gold leaf" };
                mesh = new Mesh { name = "Painted brush trail" };
                mesh.MarkDynamic();
                gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                paint = gameObject.AddComponent<MeshRenderer>();
                paint.sharedMaterial = ink;
                paint.shadowCastingMode = ShadowCastingMode.Off;
                paint.receiveShadows = false;
                paint.enabled = false;
            }
            else Debug.LogError("Missing the gallery brush shader.");
            GalleryExperience.Changed += Refresh;
            Refresh();
        }

        void Refresh()
        {
            RegisterActivity();
            HideTrail();
            reveal=0;
            target = null;
            looking = 0f;
            metVincent = false;
            Destination = GalleryExperience.Selected == GalleryExperience.Mode.Guided ? GalleryExperience.NextStop : null;
            if (Destination == null) return;
            if (Destination == "PaintedBedroom" && !GalleryExperience.PortraitSeen &&
                portrait != null && portrait.gameObject.activeInHierarchy)
            {
                Destination = PortraitName;
                return;
            }
            // The final stop is Window in the Studio. The adjacent blank reveal is never a shortcut.
            foreach (var p in paintings)
                if (p != null && p.gameObject.scene == gameObject.scene && !p.blankUntilPainted &&
                    p.CanEnter && p.entrance.targetScene == Destination) { target = p; break; }
        }

        void VisitPortrait(Vector3 start)
        {
            if (portrait == null || !portrait.gameObject.activeInHierarchy) { Refresh(); return; }
            Vector3 offset = Ground(portrait.position) - start;
            bool nearby = offset.sqrMagnitude <= 1.95f * 1.95f;
            // Use head direction on both desktop and Quest. A passer-by should not advance the trail.
            bool watching = nearby && Vector3.Angle(eyes.forward, portrait.position - eyes.position) <= 36f;
            bool speaking = portraitVoice != null && (portraitVoice.IsBusy ||
                (portraitVoice.voice != null && portraitVoice.voice.isPlaying));
            if (watching && speaking) metVincent = true;
            looking = watching ? looking + Mathf.Min(.12f, Time.unscaledDeltaTime) : 0f;
            if (speaking || (!metVincent && looking < LookSeconds)) return;
            GalleryExperience.FinishPortrait();
            Refresh();
        }

        void OnDisable()
        {
            HideTrail();
            RegisterActivity();
        }

        void OnDestroy()
        {
            GalleryExperience.Changed -= Refresh;
            if (mesh != null) Destroy(mesh);
            if (ink != null) Destroy(ink);
        }

        public void RegisterActivity()
        {
            idleSince = Time.unscaledTime;
            offered = false;
            if (hint != null) hint.Visible = false;
        }

        static Vector3 Ground(Vector3 v) => new Vector3(v.x, PaintHeight, v.z);

        bool Covered()
        {
            if (PlayerMenu.ModalOpen || EntranceControllerGuide.IsOpen || SceneFader.IsFading) return true;
            var menu = GalleryPaintingMenu.Instance;
            if (menu != null && menu.IsOpen) return true;
            foreach (var card in cards) if (card != null && card.IsOpen) return true;
            return false;
        }

        static bool HandActive(XRNode hand)
        {
            var device = InputDevices.GetDeviceAtXRNode(hand);
            return device.isValid && (device.TryGetFeatureValue(CommonUsages.triggerButton, out bool trigger) && trigger
                || device.TryGetFeatureValue(CommonUsages.gripButton, out bool grip) && grip
                || device.TryGetFeatureValue(CommonUsages.primaryButton, out bool primary) && primary
                || device.TryGetFeatureValue(CommonUsages.secondaryButton, out bool secondary) && secondary
                || device.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 stick) && stick.sqrMagnitude > .05f);
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null || cam.transform != eyes)
            {
                eyes = cam != null ? cam.transform : null;
                RegisterActivity();
                HideTrail();
            }
            if (eyes == null || Covered())
            {
                looking = 0f;
                HideTrail();
                RegisterActivity();
                if (hint != null && !hint.Gone) hint.Snap();
                return;
            }

            var start = Ground(eyes.position);
            if (GuidingToPortrait) VisitPortrait(start);
            bool valid = GuidingToPortrait || (target != null && target.isActiveAndEnabled && target.CanEnter);
            bool near = valid && (Ground(Centre) - start).sqrMagnitude <= 1.55f * 1.55f;
            if (!valid || near) HideTrail();
            else if (paint != null && (dirty || (lastStart - start).sqrMagnitude > .035f))
            {
                lastStart = start;
                if (dirty || !OnCourse(start))
                {
                    dirty = false;
                    var goal = Ground(Centre + Facing * (GuidingToPortrait ? 1.2f : ReadingDistance));
                    Plan(start, goal);
                    if (route.Count < 2) Plan(start, Ground(Centre + Facing * 1.6f));
                    Draw();
                }
            }
            Animate(start);

            var mouse = Mouse.current;
            var at = mouse != null ? mouse.position.ReadValue() : Vector2.zero;
            if ((eyes.position - lastPosition).sqrMagnitude > .01f || Quaternion.Angle(lastRotation, eyes.rotation) > 12f
                || (at - pointer).sqrMagnitude > 144f || (mouse != null && (mouse.leftButton.isPressed || mouse.rightButton.isPressed))
                || (Keyboard.current != null && Keyboard.current.anyKey.isPressed) || HandActive(XRNode.LeftHand) || HandActive(XRNode.RightHand))
            {
                lastPosition = eyes.position;
                lastRotation = eyes.rotation;
                pointer = at;
                RegisterActivity();
                return;
            }
            UpdateHint(near);
        }

        void UpdateHint(bool near)
        {
            if (Time.unscaledTime - idleSince < IdleDelay || (offered && !HintVisible)) return;
            if (offered && Time.unscaledTime - shownAt >= HintDuration) { hint.Visible = false; return; }
            if ((TutorialManager.Instance != null && TutorialManager.Instance.HasAvailablePrompt) ||
                WayfindingHint.InstructionBusy())
            {
                RegisterActivity();
                if (hint != null) hint.Snap();
                return;
            }
            if (offered) return;
            offered = true;
            if (hint == null) hint = WayfindingHint.Create("A little direction", transform, 1.25f, true);
            if (hint == null) return;
            if (GalleryExperience.AllComplete)
                hint.Show("Journey complete", "Open My Visit in the Menu to see your souvenir.");
            else if (!GalleryExperience.HasChosen)
                hint.Show("Where to begin", "Choose Follow Vincent or Explore Freely.");
            else if (GalleryExperience.Selected == GalleryExperience.Mode.Free)
                hint.Show("Explore freely", "Point at a painting, pull the trigger, then choose Enter.");
            else if (Destination == null)
                hint.Show("Journey complete", "Open My Visit in the Menu.");
            else if (GuidingToPortrait)
                hint.Show("Meet Vincent", near ? "Look at his self-portrait to continue to The Bedroom." :
                    "Follow the gold to Vincent’s self-portrait.");
            else if (target != null && near)
                hint.Show(target.title, "Point at the painting, pull the trigger, then choose Enter.");
            else if (target != null && TrailVisible)
                hint.Show(target.title, "Follow the golden brushstrokes.");
            else
                hint.Show("Follow Vincent", "Open My Visit in the Menu and choose Enter now.");
            hint.FollowView(eyes);
            hint.Visible = true;
            shownAt = Time.unscaledTime;
        }

        void HideTrail()
        {
            if (paint != null) paint.enabled = false;
            route.Clear();
            dirty = true;
        }

        // Route around the permanent Gallery props. The floating menu has no footprint.
        // Only the nearest footprint matters on this single level, not the paintings or their invisible UI.
        void MapRoom()
        {
            foreach (string name in new[] { "Bench_01", "Statue_Arch", "Plant_NorthEast", "Plant_NorthWest",
                                            "Plant_ByArch", "Vase_EastWall", "Vase_WestWall" })
            {
                var prop = GameObject.Find(name);
                if (prop != null) AddSolid(prop);
            }
            // GalleryLayout's south wall has a single central arch. A visitor can also walk down its corridor.
            obstacles.Add(new Bounds(new Vector3(-2.7f, 0, 6.1f), new Vector3(4.4f, 2, .9f)));
            obstacles.Add(new Bounds(new Vector3( 2.7f, 0, 6.1f), new Vector3(4.4f, 2, .9f)));
            nodes.Add(Vector3.zero);
            nodes.Add(Vector3.zero);
            foreach (var box in obstacles)
                for (int i = 0; i < 4; i++)
                {
                    Vector3 p = new Vector3((i & 1) == 0 ? box.min.x - .04f : box.max.x + .04f, PaintHeight,
                                            (i & 2) == 0 ? box.min.z - .04f : box.max.z + .04f);
                    if (Mathf.Abs(p.x) < 4.2f && (Mathf.Abs(p.z) < 5.7f || (p.z > 6f && Mathf.Abs(p.x) < .6f))) nodes.Add(p);
                }
            distances = new float[nodes.Count];
            previous = new int[nodes.Count];
            visited = new bool[nodes.Count];
        }

        void AddSolid(GameObject prop)
        {
            Bounds bounds = default;
            foreach (var c in prop.GetComponentsInChildren<Collider>())
            {
                if (!c.enabled || c.isTrigger || c.bounds.min.y > 1.55f) continue;
                if (bounds.size == Vector3.zero) bounds = c.bounds;
                else bounds.Encapsulate(c.bounds);
            }
            if (bounds.size == Vector3.zero && prop.TryGetComponent<Renderer>(out var renderer)) bounds = renderer.bounds;
            if (bounds.size == Vector3.zero) return;
            bounds.center = Ground(bounds.center);
            bounds.Expand(new Vector3(.62f, 2f, .62f));
            obstacles.Add(bounds);
        }

        bool Clear(Vector3 a, Vector3 b)
        {
            var delta = b - a;
            float length = delta.magnitude;
            if (length < .001f) return false;
            var ray = new Ray(a, delta / length);
            foreach (var box in obstacles)
                if (box.IntersectRay(ray, out float distance) && distance <= length) return false;
            return true;
        }

        // Shortest visible path around inflated footprints. Recompute only after moving ~19 cm or changing stops.
        void Plan(Vector3 start, Vector3 end)
        {
            route.Clear();
            foreach (var box in obstacles)
            {
                if (!box.Contains(start)) continue;
                // A head can lean into a clearance margin. Start the paint just outside its nearest edge.
                var d = start - box.center;
                if (box.extents.x - Mathf.Abs(d.x) < box.extents.z - Mathf.Abs(d.z))
                    start.x = box.center.x + Mathf.Sign(d.x) * (box.extents.x + .02f);
                else start.z = box.center.z + Mathf.Sign(d.z) * (box.extents.z + .02f);
            }
            if (Clear(start, end)) { route.Add(start); route.Add(end); return; }
            nodes[0] = start;
            nodes[1] = end;
            for (int i = 0; i < nodes.Count; i++) { distances[i] = float.PositiveInfinity; visited[i] = false; }
            distances[0] = 0f;
            while (true)
            {
                int here = -1;
                for (int i = 0; i < nodes.Count; i++)
                    if (!visited[i] && !float.IsInfinity(distances[i]) && (here < 0 || distances[i] < distances[here])) here = i;
                if (here < 0) return;
                if (here == 1) break;
                visited[here] = true;
                for (int i = 0; i < nodes.Count; i++)
                {
                    if (visited[i]) continue;
                    float cost = distances[here] + Vector3.Distance(nodes[here], nodes[i]);
                    if (cost >= distances[i] || !Clear(nodes[here], nodes[i])) continue;
                    distances[i] = cost;
                    previous[i] = here;
                }
            }
            for (int i = 1; i != 0; i = previous[i]) route.Add(nodes[i]);
            route.Add(start);
            route.Reverse();
        }

        // Ribbon UVs hold transverse position, distance in metres, arc fraction and primitive type.
        // All the paint, airborne flecks and lens-shaped stars are submitted as one transparent mesh.
        readonly List<Vector3> curve = new List<Vector3>(200);
        readonly List<float> arc = new List<float>(200);
        readonly List<Vector4> coords = new List<Vector4>(3000);
        readonly List<Vector4> motion = new List<Vector4>(3000);
        float reveal, travel, clock, total;
        int sparkleCount;
        public float RevealProgress => TrailVisible ? reveal : 0;
        public int SparkleCount => TrailVisible ? sparkleCount : 0;
        public float ShimmerTime => clock;
        public bool DestinationStarVisible => TrailVisible && reveal >= .999f && sparkleCount > 0;
        int lengthId, sweepId;

        void Animate(Vector3 start)
        {
            if (!TrailVisible) return;
            clock = (clock + Time.unscaledDeltaTime) % 600f;
            reveal = Mathf.Min(1, reveal + Mathf.Min(Time.unscaledDeltaTime, .12f) / 1.55f);
            float remaining = Vector3.Distance(start, Ground(Centre));
            float fade = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.55f, 2.35f, remaining));
            ink.SetVector(sweepId, new Vector4(reveal, clock, travel, fade));
            ink.SetFloat(lengthId,total);
        }

        // Retain the painted curve while walking along it. Only replan if the visitor strays.
        bool OnCourse(Vector3 p)
        {
            if (curve.Count < 2) return false;
            float best = float.MaxValue, where = 0;
            for (int i = 1; i < curve.Count; i++)
            {
                Vector3 v = curve[i]-curve[i-1];
                float t = Mathf.Clamp01(Vector3.Dot(p-curve[i-1],v)/Mathf.Max(v.sqrMagnitude,.000001f));
                float d = (curve[i-1] + v*t-p).sqrMagnitude;
                if (d >= best) continue;
                best = d;
                where = Mathf.Lerp(arc[i-1],arc[i],t);
            }
            if (best > .58f*.58f) return false;
            travel = where;
            return true;
        }

        static Vector3 Right(Vector3 dir) => new Vector3(dir.z,0,-dir.x);
        void Append(Vector3 p)
        {
            if (curve.Count != 0)
            {
                float step = Vector3.Distance(p,curve[curve.Count-1]);
                if (step < .001f) return;
                total += step;
            }
            curve.Add(p);
            arc.Add(total);
        }
        void SweepSegment(Vector3 a, Vector3 b)
        {
            float len = Vector3.Distance(a,b);
            if (len < .005f) return;
            int samples = Mathf.CeilToInt(len/.055f);
            Vector3 side = Right((b-a).normalized);
            float amplitude = .82f * Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.9f,7.9f,len));
            // Try both sweep directions, then narrow the stroke's excursion for tight spaces.
            int keep = curve.Count;
            float savedLength = total;
            for (int k=0;k<7;k++)
            {
                if (k==6) amplitude=0;
                bool ok = true;
                for (int j=1;j<=samples;j++)
                {
                    float t = (float)j/samples;
                    float wave = -.88f * Mathf.SmoothStep(0,1,Mathf.InverseLerp(.21f,.417f,t))
                               + 1.69f * Mathf.SmoothStep(0,1,Mathf.InverseLerp(.417f,.73f,t))
                               - .81f * Mathf.SmoothStep(0,1,Mathf.InverseLerp(.73f,1,t));
                    Vector3 pt = Vector3.Lerp(a,b,t) + side*(amplitude*wave);
                    if (j==samples) pt=b;
                    if (amplitude!=0 && (!Clear(curve[curve.Count-1],pt) || Mathf.Abs(pt.x)>4.16f || Mathf.Abs(pt.z)>5.75f))
                    { ok=false; break; }
                    Append(pt);
                }
                if (ok) return;
                curve.RemoveRange(keep,curve.Count-keep);
                arc.RemoveRange(keep,arc.Count-keep);
                total=savedLength;
                amplitude *= (k%2==0 ? -.78f : -.72f);
            }
        }
        void BuildCurve()
        {
            curve.Clear(); arc.Clear(); total=0; travel=0;
            if (route.Count<2) return;
            Vector3 start=route[0];
            Append(start);
            for (int i=1;i<route.Count-1;i++)
            {
                Vector3 corner=route[i], next=route[i+1];
                float radius=Mathf.Min(.46f,.3f*Mathf.Min(Vector3.Distance(start,corner),Vector3.Distance(corner,next)));
                Vector3 entry=corner, exit=corner;
                // The chord must also be clear before rounding a planner corner.
                while (radius>.025f)
                {
                    Vector3 a=Vector3.MoveTowards(corner,start,radius), b=Vector3.MoveTowards(corner,next,radius);
                    if (Clear(a,b)) { entry=a; exit=b; break; }
                    radius*=.5f;
                }
                SweepSegment(start,entry);
                for (int j=1;j<=8;j++)
                {
                    float t=j/8f;
                    Append(Vector3.Lerp(Vector3.Lerp(entry,corner,t),Vector3.Lerp(corner,exit,t),t));
                }
                start=exit;
            }
            SweepSegment(start,route[route.Count-1]);
        }

        void Quad(int k)
        {
            indices.Add(k); indices.Add(k+2); indices.Add(k+1);
            indices.Add(k+1); indices.Add(k+2); indices.Add(k+3);
        }
        void Spark(Vector3 p, Vector3 dir, float t, int kind, float size, float phase)
        {
            int k=vertices.Count;
            for(int j=0;j<4;j++)
            {
                vertices.Add(p);
                coords.Add(new Vector4((j&1)==0?-1:1, j<2?-1:1, t, kind));
                motion.Add(new Vector4(size,phase,dir.x,dir.z));
            }
            Quad(k);
            sparkleCount++;
        }

        uint seed;
        float Sample()
        {
            seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
            return (seed & 0xFFFFFF)/16777216f;
        }

        void Draw()
        {
            BuildCurve();
            if (curve.Count<2 || total<.05f) { HideTrail(); return; }
            vertices.Clear(); indices.Clear(); coords.Clear(); motion.Clear();
            sparkleCount=0;
            seed=0x9e3779b9;
            for(int i=0;i<curve.Count;i++)
            {
                float t=arc[i]/total;
                Vector3 dir=(curve[Mathf.Min(i+1,curve.Count-1)]-curve[Mathf.Max(0,i-1)]).normalized;
                float width=(.151f+.018f*Mathf.Sin(arc[i]*3.1f)+.009f*Mathf.Sin(arc[i]*5.23f+.85f)) *
                    Mathf.Lerp(1f,.18f,Mathf.SmoothStep(0,1,Mathf.InverseLerp(.63f,1,t)));
                Vector3 edge=Right(dir)*(width*2.75f);
                vertices.Add(curve[i]-edge); vertices.Add(curve[i]+edge);
                coords.Add(new Vector4(-2.75f,arc[i],t,0)); coords.Add(new Vector4(2.75f,arc[i],t,0));
                motion.Add(Vector4.zero); motion.Add(Vector4.zero);
                if (i>0) Quad(vertices.Count-4);
            }

            int count=Mathf.Clamp(Mathf.RoundToInt(total*64),45,670);
            int index=1;
            for(int i=0;i<count;i++)
            {
                float t=(i+Sample())/count, distance=t*total;
                while(index<curve.Count-1 && arc[index]<distance) index++;
                Vector3 dir=(curve[index]-curve[index-1]).normalized;
                Vector3 p=Vector3.Lerp(curve[index-1],curve[index],Mathf.InverseLerp(arc[index-1],arc[index],distance));
                bool glint=(i%26)==9;
                float scatter=Sample();
                float offset=(.073f + scatter*scatter*.32f)*(Sample()>.5f?1:-1);
                p += Right(dir)*offset + Vector3.up*(.018f + Sample()*Sample()*.115f);
                Spark(p,dir,t,glint?2:1,glint?Mathf.Lerp(.045f,.106f,Sample()):Mathf.Lerp(.0045f,.024f,Sample()),Sample());
            }
            Vector3 end=curve[curve.Count-1];
            for (int i=0;i<53;i++)
            {
                float t=i/52f, angle=t*Mathf.PI*2.65f;
                Vector3 pt=end+new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*(.235f*(1-t)) + Vector3.up*(.02f+.14f*t);
                Spark(pt,Vector3.zero,.97f+t*.03f,1,.008f+Sample()*.013f,Sample());
            }
            Spark(end+Vector3.up*.19f,Vector3.zero,1,3,.235f,.43f);
            // Carry the eye from the floor to the intended frame on the shared wall.
            // The last glint stays below the canvas, never across the painted face.
            if (GuidingToPortrait || Destination == "PaintedBedroom")
            {
                Vector3 lip = Ground(Centre) + Facing * .25f + Vector3.up * .96f;
                for (int j = 1; j < 33; j++)
                {
                    float u = j / 33f;
                    var pos = Vector3.Lerp(end + Vector3.up * .19f, lip, u);
                    pos += Right(Facing) * (Mathf.Sin(6.28f * u) * .105f + (Sample() - .5f) * .07f);
                    Spark(pos, Vector3.zero, .98f + .02f * u, 1, .009f + .014f * Sample(), Sample());
                }
                Spark(lip, Vector3.zero, 1, 3, .115f, .22f);
            }
            mesh.Clear();
            mesh.SetVertices(vertices); mesh.SetUVs(0,coords); mesh.SetUVs(1,motion);
            mesh.SetTriangles(indices,0);
            var bounds=mesh.bounds; bounds.Expand(.85f); mesh.bounds=bounds;
            paint.enabled=true;
        }
    }
}
