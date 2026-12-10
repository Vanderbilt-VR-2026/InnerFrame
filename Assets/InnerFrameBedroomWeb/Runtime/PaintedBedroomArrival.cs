using System.Collections;
using UnityEngine;

namespace InnerFrame.PaintedBedroom
{
    /// <summary>
    /// Starts a headset's player inside the room. Placing the rig isn't enough: the player stands wherever they are in
    /// their own play space, so their head could load in behind the back wall, over no floor. This places their eyes.
    /// PaintedBedroomRigSelector adds it when a headset is on.
    /// </summary>
    public class PaintedBedroomArrival : MonoBehaviour
    {
        static readonly Vector3 Spot = new Vector3(0.2f, 0f, -0.1f);   // on the floor, 61 cm in front of the back wall
        const float Facing = 4f;        // degrees: into the room
        const float PoseWait = 10f;     // seconds a headset has to send its first pose

        public Transform eyes;

        IEnumerator Start()
        {
            // an invisible floor, 2 cm under the room's and wider: stepping through a wall, you don't fall
            var floor = new GameObject("Floor around the room").AddComponent<BoxCollider>();
            floor.center = new Vector3(0.35f, -0.52f, 1f);
            floor.size = new Vector3(10f, 1f, 10f);

            var unposed = eyes.localPosition;
            NetworkSession.PutPlayer(Spot, Facing);

            // again once this scene's camera has the headset's pose
            for (float t = 0f; eyes.localPosition == unposed; t += Time.unscaledDeltaTime)
            {
                if (t > PoseWait) yield break;
                yield return null;
            }
            NetworkSession.PutPlayer(Spot, Facing);
        }
    }
}
