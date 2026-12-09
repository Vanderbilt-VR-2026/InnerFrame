using Unity.XR.CoreUtils;
using UnityEngine;

namespace InnerFrame.CafeTerrace
{
    /// <summary>
    /// The only thing in CafeTerrace.unity besides the player rig (as in The Starry Night): at runtime it spawns the
    /// set, the tables, chairs and lantern, the stand-ins and the sky from Assets/CafeTerrace/Prefabs, places them from
    /// CT_Layout, and puts the rig at the entrance door. Nothing here is a realtime light: the light is baked into the
    /// vertices of the set and of every chair and table, each where it stands.
    /// Hooks for the rest of the journey: PainterPose and VincentPose (where the scene lines up with the painting, and
    /// where Vincent stands), CT_ExitTrigger.Reached (the end of the street, on to The Starry Night).
    /// </summary>
    public class CT_Bootstrap : MonoBehaviour
    {
        public CT_Layout layout;
        public GameObject setPrefab, placeholdersPrefab, chairsPrefab, tablesPrefab, lanternPrefab, treePrefab, flamePrefab, skyPrefab;

        public Transform World { get; private set; }

        // The scene owns the actor. The exit can use this same talker and animator when the visitor follows him.
        public SpeechToProxy Vincent { get; private set; }

        void Awake()
        {
            BuildWorld();
            MeetVincent();
            PlaceRig();
            RenderSettings.skybox = null;
            RenderSettings.fog = false;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = Color.white;
            var cam = Camera.main;
            if (cam != null) { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = layout.skyHorizon; }
        }

        /// <summary>Where the painter stands and looks, in world space: from here the scene lines up with the painting.</summary>
        public Pose PainterPose => new Pose(layout.World(layout.painter), Quaternion.Euler(0f, layout.painter.yaw, 0f));
        /// <summary>Where Vincent stands by his easel, in world space.</summary>
        public Pose VincentPose
        {
            get
            {
                var feet = layout.World(layout.vincent);
                var toward = SpawnPose.position - feet;
                var turn = toward.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(toward) : Quaternion.Euler(0f, layout.vincent.yaw, 0f);
                return new Pose(feet, turn);
            }
        }
        /// <summary>Where the visitor arrives: in front of the small door, facing down the street.</summary>
        public Pose SpawnPose => new Pose(layout.World(layout.spawn), Quaternion.Euler(0f, layout.spawn.yaw, 0f));

        void MeetVincent()
        {
            var prefab = Resources.Load<GameObject>("VG_Vincent");
            if (prefab == null)
            {
                Debug.LogError("[CT] Missing Resources/VG_Vincent. Check the project assets.", this);
                return;
            }

            var pose = VincentPose;
            var actor = Instantiate(prefab, pose.position, pose.rotation, transform);
            actor.name = "CT_Vincent";
            actor.transform.localScale = Vector3.one;   // 1.70 m, as in every scene: the visitor meets him at their own height (#233)

            // Leave room beside his brush arm when he turns or leans toward a visitor.
            var easel = actor.transform.Find("VG_Easel");
            if (easel != null) easel.localPosition += Vector3.right * 0.46f;

            // The shared standing prefab also serves the Bedroom. Its mirror quest must never start in the square.
            var mirror = actor.GetComponent<MirrorScene>();
            if (mirror != null) { mirror.enabled = false; Destroy(mirror); }
            Vincent = actor.GetComponent<SpeechToProxy>();
            var notes = VincentObjectTalk.Load(gameObject.scene.name);
            if (notes != null) Vincent.SceneContext = notes.room;  // audio proxy; Convai text uses VincentObjectTalk

            // The exported stand-ins are individual meshes. Keep the rest of the square and the edit-mode check views.
            var placeholders = World.Find("CT_Placeholders");
            if (placeholders != null)
                foreach (var mesh in placeholders.GetComponentsInChildren<MeshRenderer>())
                    if (mesh.name == "PH_Vincent" || mesh.name == "PH_Easel") mesh.gameObject.SetActive(false);
        }

        void PlaceRig()
        {
            var origin = FindAnyObjectByType<XROrigin>();
            if (origin == null) return;
            var at = SpawnPose;
            // Frame Vincent and the street together. Keep the door and the layout's down-street heading as anchors.
            var turn = at.rotation;
            var toward = VincentPose.position - at.position;
            if (Vincent != null && toward.sqrMagnitude > 0.0001f)
                turn = Quaternion.Slerp(turn, Quaternion.LookRotation(toward), 0.5f);
            origin.transform.SetPositionAndRotation(at.position + Vector3.up * 0.15f, turn);   // onto the pavement
        }

        /// <summary>Spawns everything; also used by the screenshot tool (edit mode, no Play).</summary>
        public Transform BuildWorld()
        {
            World = new GameObject("CT_World").transform;
            if (gameObject.scene.IsValid()) UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(World.gameObject, gameObject.scene);
            World.localScale = Vector3.one * layout.worldScale;

            Spawn(setPrefab, "CT_Set");
            Spawn(placeholdersPrefab, "CT_Placeholders");
            var sky = Spawn(skyPrefab, "CT_Sky");      // The Starry Night's dome and stars: in metres, not scaled with the set
            if (sky != null) { sky.transform.SetParent(null, false); sky.transform.SetParent(World, true); }

            // every chair, every table and the lantern: one mesh per kind, already in place and lit where it stands
            Spawn(chairsPrefab, "CT_Chairs");
            Spawn(tablesPrefab, "CT_Tables");
            Spawn(lanternPrefab, "CT_Lantern");
            Spawn(treePrefab, "CT_Tree");

            var flame = Spawn(flamePrefab, "CT_Flame");
            if (flame != null) flame.transform.localPosition = CT_Layout.ToUnity(layout.flame);
            var crowd = Resources.Load<GameObject>("CT_CafeCrowd");
            if (crowd != null)
            {
                Spawn(crowd, "CT_CafeCrowd");
                var markers = World.Find("CT_Placeholders");
                if (markers != null)
                    foreach (var marker in markers.GetComponentsInChildren<MeshRenderer>())
                        if (marker.name.StartsWith("PH_Customer_") || marker.name.StartsWith("PH_Pedestrian_") ||
                            marker.name == "PH_Waiter" || marker.name == "PH_CarriageAndHorse")
                            marker.gameObject.SetActive(false);
            }
            return World;
        }

        GameObject Spawn(GameObject prefab, string name)
        {
            if (prefab == null) return null;
            var go = Instantiate(prefab, World);
            go.name = name;
            return go;
        }
    }
}
