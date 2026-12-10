using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace InnerFrame.CafeTerrace
{
    /// <summary>
    /// Puts the perspective frame ("The Little Window") into the Cafe Terrace without the scene file or CT_Bootstrap
    /// knowing about it: it adds itself when the scene called CafeTerrace has loaded, the way NetworkSession creates
    /// itself. In every other scene it does nothing. If the scene has no CT_Bootstrap, no layout or no world yet, it
    /// switches itself off quietly.
    /// At Start it reads the layout from CT_Bootstrap (rigScale, VincentPose, PainterPose, the painting view), stands the
    /// frame beside Vincent, tells it where the painter stood and starts the steps around it (CT_FrameQuest), his
    /// hints on each release of the trigger (CT_FrameHints, CT_FrameVoice) and the chime (CT_FrameSounds). The first
    /// release also brings the painting he holds out (CT_Parchment, out of the world until then). Planted right, he brings
    /// a coffee to Table_09 (CT_Coffee, CT_Cup: out of the world until he sets it down). The sky is Cici's painted
    /// night behind one switch (CT_NightSky, on Resources/CT_NightSky.prefab).
    /// Lengths are PLAYER metres, multiplied by the layout's rigScale here and nowhere else.
    /// </summary>
    public class CT_FrameBootstrap : MonoBehaviour
    {
        public const string SceneName = "CafeTerrace";
        public const string PrefabName = "CT_PerspectiveFrame";   // Assets/CafeTerrace/Resources
        public const string PaintingShot = "painting";            // CT_Layout.shots: the painter's own eye
        public const string ParchmentName = "CT_Parchment";        // Assets/CafeTerrace/Resources

        [Tooltip("Player metres from Vincent's feet, in his own frame (x to his right, z the way he faces: the door). " +
                 "In front of him and to his left: seen on arriving, clear of him, of the easel and of the painter's spot.")]
        public Vector3 restFromVincent = new Vector3(-0.45f, 0f, 0.55f);
        [Tooltip("Player metres from Vincent's feet, in his own frame: where he holds out the painting (CT_Parchment), and " +
                 "where it goes back to when let go. To his right at hand height, ahead of him; from the painter's spot it is " +
                 "far to the right of the view, out of the view through the frame there.")]
        public Vector3 offerFromVincent = new Vector3(0.30f, 1.20f, 0.45f);

        public CT_Bootstrap Cafe { get; private set; }
        public CT_FrameCarry Frame { get; private set; }
        public CT_Parchment Parchment { get; private set; }
        /// <summary>The sky's switch (CT_NightSky), as spawned from Resources/CT_NightSky.prefab. Null when that is missing.</summary>
        public CT_NightSky NightSky { get; private set; }
        public CT_PerspectiveFrame Window { get; private set; }
        public CT_FrameQuest Quest { get; private set; }
        public CT_FrameSounds Sounds { get; private set; }
        public CT_FrameVoice Voice { get; private set; }
        /// <summary>The coffee at the end (CT_Coffee). Null when its cup prefab, Table_09's collider or Vincent's Figure is missing.</summary>
        public CT_Coffee Coffee { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;   // once, also with domain reload off
            SceneManager.sceneLoaded += OnSceneLoaded;
            AddTo(SceneManager.GetActiveScene());
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => AddTo(scene);

        static void AddTo(Scene scene)
        {
            if (!scene.IsValid() || scene.name != SceneName) return;
            foreach (var root in scene.GetRootGameObjects())
                if (root.GetComponentInChildren<CT_FrameBootstrap>(true) != null) return;
            var go = new GameObject(nameof(CT_FrameBootstrap));
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<CT_FrameBootstrap>();
        }

        void Start()
        {
            var cafe = FindAnyObjectByType<CT_Bootstrap>();
            if (cafe == null || cafe.layout == null || cafe.World == null || Spawn(cafe) == null) enabled = false;
        }

        /// <summary>Stands the frame at its rest. Also what the checks call (edit mode, after BuildWorld). Null, with
        /// nothing spawned, when the prefab is missing or there is no ground at the rest.</summary>
        public CT_FrameCarry Spawn(CT_Bootstrap cafe)
        {
            if (Frame != null) return Frame;
            var prefab = Resources.Load<CT_FrameCarry>(PrefabName);
            if (prefab == null) { Debug.LogWarning($"[CT] No Resources/{PrefabName}: the perspective frame is left out.", this); return null; }
            Cafe = cafe;
            float m = cafe.layout.rigScale;
            var vincent = cafe.VincentPose;
            Vector3 over = vincent.position + vincent.rotation * (restFromVincent * m) + Vector3.up * m;

            var frame = Instantiate(prefab, transform);
            frame.name = PrefabName;
            frame.Bind(m, new Pose(over, vincent.rotation));   // the scale first: StandPose measures in it
            if (!frame.StandPose(over, vincent.rotation.eulerAngles.y, out var rest))
            {
                Debug.LogWarning("[CT] No ground where the perspective frame should stand: it is left out.", this);
                if (Application.isPlaying) Destroy(frame.gameObject); else DestroyImmediate(frame.gameObject);
                return null;
            }
            frame.Bind(m, rest);

            Window = frame.GetComponent<CT_PerspectiveFrame>();
            if (Window != null)
            {
                Window.Bind(cafe.PainterPose, m);
                // the picture's own view: the record of the layout that CT_Shots rendered it from, so the two cannot drift
                var shot = System.Array.Find(cafe.layout.shots, s => s.name == PaintingShot);
                if (shot.name == PaintingShot && shot.height > 0)
                    Window.SetView(Quaternion.Euler(-shot.pitch, shot.yaw, 0f), shot.verticalFov, shot.width / (float)shot.height);
                else
                {
                    Debug.LogWarning($"[CT] The layout has no \"{PaintingShot}\" view: the frame's picture uses the painter's heading and a guess.", this);
                    Window.SetView(cafe.PainterPose.rotation, 65f, 0.8f);
                }
            }

            // A frame carried in front of the body must not stop the body from walking.
            var origin = FindAnyObjectByType<XROrigin>();
            if (origin != null)
                foreach (var own in origin.GetComponentsInChildren<Collider>(true))
                    foreach (var c in frame.GetComponentsInChildren<Collider>(true))
                        Physics.IgnoreCollision(own, c, true);
            if (Window != null)
            {
                Quest = gameObject.AddComponent<CT_FrameQuest>();
                Voice = gameObject.AddComponent<CT_FrameVoice>();
                var quest = Quest; var voice = Voice; var window = Window;
                Voice.Bind(cafe.Vincent, () => quest.UI);
                Quest.Bind(Window, cafe.Vincent, Voice);
                Sounds = CT_FrameSounds.Attach(gameObject);
                var sounds = Sounds;
                Window.Chimed += _ => sounds.Chime(frame.transform.position);
                Parchment = SpawnParchment(cafe, m);
                var parchment = Parchment;
                // each release of the trigger: one hint, in the visitor's own left and right (CT_FrameHints). The first
                // also brings the painting: it is there at once, and his line about it waits behind that release's
                // direction, and behind anything else, however long that takes (CT_FrameVoice.After)
                Window.LookEnded += released =>
                {
                    if (!released) return;
                    voice.Hint(CT_FrameHints.For(window));
                    if (parchment != null && !parchment.Offered) { parchment.Offer(); voice.After(CT_FrameQuest.LineOffer); }
                };
                frame.Taken += voice.PrewarmHints;
                Coffee = CT_Coffee.Spawn(cafe, quest, voice, sounds, transform);
                if (Coffee != null) { Coffee.Parchment = parchment; quest.Coffee = Coffee; }   // D's title follows the coffee
            }
            // what he says as he walks the visitor out (CT_WalkTalk; it only reads CT_ExitTrigger)
            gameObject.AddComponent<CT_WalkTalk>();
            // the sky: Cici's painted night, and the frame's picture rendered against it, behind one switch on
            // Resources/CT_NightSky.prefab (CT_NightSky). Unticked, it changes nothing.
            NightSky = CT_NightSky.Spawn(cafe, Window, transform);
            return Frame = frame;
        }

        /// <summary>The painting Vincent holds out (CT_Parchment), out of the world until the first release. Null when
        /// its prefab is missing: the frame works without it.</summary>
        CT_Parchment SpawnParchment(CT_Bootstrap cafe, float m)
        {
            var prefab = Resources.Load<CT_Parchment>(ParchmentName);
            if (prefab == null) { Debug.LogWarning($"[CT] No Resources/{ParchmentName}: Vincent has no painting to hold out.", this); return null; }
            var vincent = cafe.VincentPose;
            // its picture (the quad's -Z face) turned to whoever stands in front of him
            var home = new Pose(vincent.position + vincent.rotation * (offerFromVincent * m), vincent.rotation * Quaternion.Euler(0f, 180f, 0f));
            var parchment = Instantiate(prefab, transform);
            parchment.name = ParchmentName;
            parchment.Frame = Window;
            parchment.Bind(m, home, vincent.position.y);
            return parchment;
        }
    }
}
