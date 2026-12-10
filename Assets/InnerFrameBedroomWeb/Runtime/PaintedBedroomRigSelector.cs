using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;

namespace InnerFrame.PaintedBedroom
{
    /// <summary>
    /// Keeps exactly one player rig active: the XR Origin when a headset is running,
    /// otherwise the desktop walker (Play mode in the editor without a headset).
    /// </summary>
    public class PaintedBedroomRigSelector : MonoBehaviour
    {
        public GameObject xrRig;
        public GameObject desktopRig;

        System.Collections.IEnumerator Start()
        {
            yield return null; // allow the scene transition and local rig to initialise
            while (!PaintingArrivalTitle.TryShow("BedroomArrivalTitle", Camera.main?.transform))
                yield return null;
        }

        void Awake() => Use(XRSettings.isDeviceActive);

        /// <summary>Turns on the headset's rig or the desktop one (public for the checks).</summary>
        public void Use(bool headset)
        {
            if (xrRig != null) xrRig.SetActive(headset);
            if (desktopRig != null) desktopRig.SetActive(!headset || xrRig == null);
            // the desktop walker starts where it is placed; a headset's player stands wherever they are in their own room
            if (headset && xrRig != null) gameObject.AddComponent<PaintedBedroomArrival>().eyes = xrRig.GetComponent<XROrigin>().Camera.transform;
        }
    }
}
