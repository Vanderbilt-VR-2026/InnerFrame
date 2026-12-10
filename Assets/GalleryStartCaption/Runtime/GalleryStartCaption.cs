using UnityEngine;
using UnityEngine.SceneManagement;

namespace InnerFrame.Gallery
{
    /// <summary>
    /// A one-line sign beside Vincent's self-portrait in the Gallery naming where the visitor's journey goes ("Your journey
    /// starts in The Bedroom"), so the room says it and not only his voice (#164: museum-style signs in the world). It hangs
    /// flat on the wall on the viewer's left of the portrait's frame, at the gap and height of the Gallery's wall labels,
    /// mirroring the portrait's own label on the right (GalleryLayoutSetup.LabelPose). Words only: #248's gold trail
    /// already leads there.
    ///
    /// WHAT DRAWS IT: the shared wayfinding plate (WayfindingHint: VG_Hint, the dialogue hint's look, on its own canvas), not
    /// a dialogue UI. The Gallery's VG_DialogueUI is the portrait's own (VanGoghCaption): his subtitles, and his hint, which
    /// it rewrites every frame. A second VG_DialogueUI would not do either: any of them with a hint showing counts as a
    /// competing instruction (WayfindingHint.InstructionBusy, TutorialManager), so a sign that hangs for the whole visit
    /// would hold back the visit guide's hint and the controls tutorial. A WayfindingHint is not counted.
    ///
    /// WHEN: while the Gallery offers the guided way on (GalleryExperience.OffersGuidedExit: Follow Vincent, or no mode chosen
    /// yet) and a stop is left. Hidden in Explore Freely, where #248 draws no trail either, and once the journey is
    /// complete; it follows GalleryExperience.Changed. The name comes from NextStop through PaintingNames, never a scene name.
    /// </summary>
    public sealed class GalleryStartCaption : MonoBehaviour
    {
        // PLACEHOLDER: Serena owns the journey and its words. {0} is the painting's title, as PaintingNames gives it.
        public const string StartsLine = "Your journey starts in {0}.";
        public const string ContinuesLine = "Your journey continues in {0}.";

        /// <summary>Off: the Gallery gets no caption (for the checks' baseline, "the feature disabled").</summary>
        public static bool Enabled { get; set; } = true;

        // Metres as the Gallery hangs the portrait today (its frame's renderers span 1.122 to 2.226 m: 1.104 m tall), scaled by
        // the frame actually found, so a different hang or world scale keeps the same composition.
        const float HungFrameHeight = 1.104f;
        const float Gap = 0.25f, OffWall = 0.03f;   // GalleryLayoutSetup.LabelGap and LabelOffWall
        const float AboveFrameBottom = 0.328f;       // its centre at the wall labels' 1.45 m (GalleryLayoutSetup.LabelHeight)
        // The size it is designed to be read at. #248 ends the trail 1.2 m out from the portrait and counts 1.95 m as near
        // (GalleryVisitGuide.VisitPortrait); from the trail's end the sign, beside the frame, is about 1.6 m away.
        const float ReadDistance = 1.6f;
        const string SpeakerName = "VanGogh_Portrait", SlotName = "Slot_SelfPortrait";

        static readonly Vector3[] corners = new Vector3[4];
        WayfindingHint hint;
        RectTransform plate;
        Transform portrait, frame;
        Matrix4x4 placedFrom;
        bool started, warned;

        /// <summary>The plate (for the checks): its Text is what the visitor reads.</summary>
        public WayfindingHint Sign => hint;
        /// <summary>VanGogh_Portrait, the point it hangs beside.</summary>
        public Transform Portrait => portrait;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            SceneManager.sceneLoaded -= Loaded;
            SceneManager.sceneLoaded += Loaded;
            Loaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);   // the first scene loaded before this ran
        }

        static void Loaded(Scene scene, LoadSceneMode mode)
        {
            if (!Enabled || mode != LoadSceneMode.Single || scene.name != PaintingNames.Gallery) return;
            foreach (var caption in FindObjectsByType<GalleryStartCaption>(FindObjectsSortMode.None))
                if (caption.gameObject.scene == scene) return;
            var go = new GameObject("Gallery start caption");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<GalleryStartCaption>();
        }

        void OnEnable()
        {
            GalleryExperience.Changed += Refresh;
            if (started) Refresh();
        }

        void OnDisable()
        {
            GalleryExperience.Changed -= Refresh;
            if (hint == null || hint.DisplayCanvas == null) return;   // unloading: its canvas may already be gone
            hint.Visible = false;
            hint.Snap();
        }

        // In Start, not at load: VanGoghSpawner hangs his voice (VanGogh_Portrait) when the scene loads, so it is there by now.
        void Start() { started = true; Refresh(); }

        // Placed again only if the portrait moves, so a visitor who drags the plate (every shared panel has a grip) keeps it there.
        void LateUpdate()
        {
            if (hint != null && hint.Visible && frame != null && frame.localToWorldMatrix != placedFrom) Place();
        }

        /// <summary>The line for the visit as it stands, or null for none.</summary>
        string LineNow()
        {
            if (!GalleryExperience.OffersGuidedExit || GalleryExperience.AllComplete) return null;
            string next = GalleryExperience.NextStop;
            if (string.IsNullOrEmpty(next)) return null;
            string title = PaintingNames.Title(next);
            if (title == next)   // no row in PaintingNames: a scene name is never shown to the player
            {
                if (!warned) Debug.LogWarning($"[GalleryStartCaption] PaintingNames has no title for {next}: no caption.", this);
                warned = true;
                return null;
            }
            return string.Format(GalleryExperience.CompletedCount == 0 ? StartsLine : ContinuesLine, title);
        }

        void Refresh()
        {
            string line = LineNow();
            if (line == null || (portrait == null && !Find()))
            {
                if (hint != null) hint.Visible = false;
                return;
            }
            if (hint == null && !Build()) return;
            hint.Show("", line);   // no title: one line
            hint.Visible = true;
            Place();               // after Show: the plate's width is the line's
        }

        bool Find()
        {
            var speaker = GameObject.Find(SpeakerName);   // at the portrait's slot, facing the room (VanGoghSpawner)
            if (speaker == null || speaker.scene != gameObject.scene)
            {
                if (!warned) Debug.LogWarning($"[GalleryStartCaption] No {SpeakerName} in the Gallery: no caption.", this);
                warned = true;
                return false;
            }
            portrait = speaker.transform;
            var slot = GameObject.Find(SlotName);         // the picture and frame the Gallery hangs; else the spawner's own
            frame = slot != null && slot.scene == gameObject.scene ? slot.transform : portrait;
            return true;
        }

        bool Build()
        {
            // Not drawn over the room: it is part of it, so his words and the menus draw over it.
            hint = WayfindingHint.Create("Gallery start caption", transform, ReadDistance, false);
            var drawn = hint != null ? hint.LayoutRoot.GetComponentInChildren<VG_Hint>(true) : null;
            plate = drawn != null ? drawn.transform.Find("Plate") as RectTransform : null;
            if (plate != null) return true;
            enabled = false;   // no dialogue assets (WayfindingHint has said so): nothing to show
            return false;
        }

        /// <summary>Flat on the wall, on the viewer's left of the frame: its gap, height and distance off the wall in the
        /// frame's own scale, the plate's near edge Gap from the frame's outer edge.</summary>
        void Place()
        {
            if (hint == null || plate == null || portrait == null || frame == null) return;
            placedFrom = frame.localToWorldMatrix;   // also when it can't be measured: LateUpdate doesn't retry every frame
            Vector3 into = Vector3.ProjectOnPlane(portrait.forward, Vector3.up);   // into the room
            if (into.sqrMagnitude < 1e-6f) return;
            into.Normalize();
            Vector3 toLeft = Vector3.Cross(Vector3.up, into);   // the viewer's left, facing the wall
            Vector3 centre = portrait.position;
            if (!Measure(centre, toLeft, into, out float leftEdge, out float bottom, out float top, out float wall)) return;
            float k = (top - bottom) / HungFrameHeight;
            Vector3 at = centre + toLeft * (leftEdge + Gap * k + hint.WorldSize.x / 2f)
                       + Vector3.up * (bottom + AboveFrameBottom * k) + into * (wall + OffWall * k);
            var canvas = hint.DisplayCanvas.transform;
            canvas.rotation = Quaternion.LookRotation(-into, Vector3.up);   // read from the room
            plate.GetWorldCorners(corners);   // the plate's own centre onto the point, not the canvas's origin
            canvas.position += at - (corners[0] + corners[2]) / 2f;
        }

        // The frame's extent from the portrait's centre: its edge on the viewer's left, its bottom and top, and its back
        // (the wall). Each renderer's own box, so it stays tight on a wall at any angle.
        bool Measure(Vector3 centre, Vector3 toLeft, Vector3 into, out float leftEdge, out float bottom, out float top, out float wall)
        {
            leftEdge = top = float.NegativeInfinity;
            bottom = wall = float.PositiveInfinity;
            bool any = false;
            foreach (var r in frame.GetComponentsInChildren<MeshRenderer>())
            {
                if (!r.enabled) continue;
                var box = r.localBounds;
                var toWorld = r.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var sign = new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f);
                    var p = toWorld.MultiplyPoint3x4(box.center + Vector3.Scale(box.extents, sign)) - centre;
                    leftEdge = Mathf.Max(leftEdge, Vector3.Dot(p, toLeft));
                    bottom = Mathf.Min(bottom, p.y);
                    top = Mathf.Max(top, p.y);
                    wall = Mathf.Min(wall, Vector3.Dot(p, into));
                    any = true;
                }
            }
            return any && top > bottom;
        }
    }
}
