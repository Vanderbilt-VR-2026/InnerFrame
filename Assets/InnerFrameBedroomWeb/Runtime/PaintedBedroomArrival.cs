using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;

namespace InnerFrame.PaintedBedroom
{
    /// <summary>
    /// Keeps a headset's player in the room. The scene's spawn point places the rig, and a headset's player stands
    /// wherever they are in their own play space, away from the rig. The spawn point is only 31 cm in front of the back
    /// wall, so a step back in the real room put their head outside, over no floor, and they fell.
    /// - On arrival it puts their eyes, not the rig, at the spawn point, facing into the room (the rig's yaw).
    /// - Under and around the room it lays an invisible floor: leaning or stepping out through a wall, you don't fall.
    /// - Whoever stays out there is put back at the spawn point (the walls stop the thumbstick both ways).
    /// PaintedBedroomRigSelector adds it when a headset is on; nothing needs to be placed in the scene.
    /// </summary>
    public class PaintedBedroomArrival : MonoBehaviour
    {
        const float StepIn = 0.3f;              // metres into the room from the spawn point: room to sway without meeting the wall
        const float PoseWait = 10f;             // seconds a headset has to send its first pose
        const float OutsideSeconds = 1.5f;      // out of the room this long: back in
        const float FloorMargin = 3f;           // metres of invisible floor around the room
        const float FloorDrop = 0.02f;          // it lies this far under the room's own floor, within the rig's ground check
        const float FellBelow = 0.5f;           // metres under the floor that count as fallen

        public GameObject rig;

        XROrigin origin;
        Vector3 spawn;
        float spawnYaw, outside;
        Collider roomFloor, floorAround;
        readonly List<Collider> walls = new List<Collider>();

        // not Awake: PaintedBedroomPhysicsApplier resizes the room and moves the rig with it, after Awake
        IEnumerator Start()
        {
            origin = rig != null ? rig.GetComponent<XROrigin>() : null;
            if (origin == null || origin.Camera == null) { enabled = false; yield break; }
            spawnYaw = rig.transform.eulerAngles.y;
            spawn = rig.transform.position + Flat(rig.transform.forward).normalized * StepIn;
            FindRoom();
            LayFloor();

            // now, and until the new scene's camera has the headset's pose (under the fade)
            var eyes = origin.Camera.transform;
            Vector3 unposed = eyes.localPosition;
            Quaternion unposedTurn = eyes.localRotation;
            NetworkSession.PutPlayer(spawn, spawnYaw);
            yield return null;
            float until = Time.realtimeSinceStartup + PoseWait;
            while (eyes.localPosition == unposed && eyes.localRotation == unposedTurn && Time.realtimeSinceStartup < until) yield return null;
            NetworkSession.PutPlayer(spawn, spawnYaw);
        }

        void FindRoom()
        {
            foreach (var c in FindObjectsByType<MeshCollider>(FindObjectsSortMode.None))
            {
                if (c.gameObject.scene != gameObject.scene) continue;
                if (IsPartOf(c.transform, "Room_Walls")) walls.Add(c);
                else if (roomFloor == null && IsPartOf(c.transform, "Room_Floor")) roomFloor = c;
            }
            if (roomFloor == null || walls.Count == 0)
                Debug.LogWarning("[InnerFrame] No Room_Floor or Room_Walls colliders in the Painted Bedroom: a player who leaves the room isn't brought back.", this);
        }

        void LayFloor()
        {
            if (roomFloor == null) return;
            var b = roomFloor.bounds;
            var box = new GameObject("Floor around the room").AddComponent<BoxCollider>();
            box.transform.SetParent(transform, false);
            box.transform.position = new Vector3(b.center.x, b.max.y - FloorDrop - 0.5f, b.center.z);
            floorAround = box;
            box.size = new Vector3(b.size.x + 2f * FloorMargin, 1f, b.size.z + 2f * FloorMargin);
        }

        void Update()
        {
            if (origin == null || roomFloor == null || walls.Count == 0) return;
            float floor = roomFloor.bounds.max.y;
            bool fell = rig.transform.position.y < floor - FellBelow;
            outside = fell || Outside(origin.Camera.transform.position) ? outside + Time.deltaTime : 0f;
            if (!fell && outside < OutsideSeconds) return;

            outside = 0f;
            Debug.Log("[InnerFrame] The player was outside the Painted Bedroom: back to the spawn point.");
            var cc = rig.GetComponent<CharacterController>();   // it would overwrite a move made while it is on
            bool ccWas = cc != null && cc.enabled;
            if (cc) cc.enabled = false;
            rig.transform.position = new Vector3(rig.transform.position.x, spawn.y, rig.transform.position.z);
            if (cc) cc.enabled = ccWas;
            NetworkSession.PutPlayer(spawn, spawnYaw);
        }

        /// <summary>Over the invisible floor, or with a wall's outer face between these eyes and the middle of the room
        /// (a line from inside meets no wall: raycasts skip the back of a face). The niches behind the doors, over
        /// their landings, count as the room.</summary>
        bool Outside(Vector3 eyes)
        {
            var b = roomFloor.bounds;
            var middle = new Vector3(b.center.x, Mathf.Clamp(eyes.y, b.max.y + 0.3f, b.max.y + 2f), b.center.z);
            var from = new Vector3(eyes.x, middle.y, eyes.z);
            var to = middle - from;
            if (to.sqrMagnitude < 0.01f) return false;
            var ray = new Ray(from, to);
            if (Physics.Raycast(from, Vector3.down, out var under, 3f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (under.collider == floorAround) return true;
                if (IsPartOf(under.transform, "Door_Frames")) return false;
            }
            foreach (var c in walls)
                if (c != null && c.Raycast(ray, out _, to.magnitude)) return true;
            return false;
        }

        static bool IsPartOf(Transform t, string root)
        {
            for (; t != null; t = t.parent) if (t.name == root) return true;
            return false;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}
