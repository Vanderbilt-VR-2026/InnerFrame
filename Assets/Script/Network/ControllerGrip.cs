using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Where the hand holding a controller is: the controller's grip pose, for the player bodies (NetworkPlayer sends it,
/// PlayerViewArms reaches for it). The XR Interaction Toolkit's "Left/Right Controller" follows the pointer (aim) pose
/// instead, which starts at the front tip of the controller and points where the rays go: right for the rays, but a
/// hand put there sits too far forward and its angle depends on how the ray is tilted.
///
/// A sibling of the controller ("Left Controller Grip"), in the same tracking space, made by For. It is turned so it
/// can be used like a controller by the bodies: forward along the fingers, up toward the thumb (the top of the
/// controller), and its origin in the palm.
///
/// OpenXR's grip pose, as Unity gets it (devicePosition/deviceRotation): the origin is the palm's centre; +Z runs
/// through the closed hand along the handle, from the little finger to the thumb; +Y points from the palm along the
/// fingers; +X is the palm's normal (to the left for both hands). GripToHand turns that into the frame above.
///
/// While the grip isn't tracked (hand tracking, a controller asleep, the Editor without a headset), it follows the
/// controller instead.
/// </summary>
[DefaultExecutionOrder(-100)]   // before NetworkPlayer and PlayerViewArms read it
public class ControllerGrip : MonoBehaviour
{
    // fingers along +Z (from the grip's +Y), the thumb up along +Y (from the grip's +Z)
    static readonly Quaternion GripToHand = Quaternion.LookRotation(Vector3.up, Vector3.forward);

    Transform controller;
    InputAction position, rotation, tracked;

    /// <summary>Whether the grip pose is tracked now (false: following the controller).</summary>
    public bool Tracked { get; private set; }

    /// <summary>The grip of <paramref name="controller"/> (made the first time), or null without a controller.</summary>
    public static Transform For(Transform controller, bool left)
    {
        if (controller == null) return null;
        var parent = controller.parent;
        string gripName = controller.name + " Grip";
        var existing = parent != null ? parent.Find(gripName) : null;
        if (existing != null && existing.TryGetComponent(out ControllerGrip _)) return existing;

        var go = new GameObject(gripName);
        go.transform.SetParent(parent, false);
        var grip = go.AddComponent<ControllerGrip>();
        grip.controller = controller;
        grip.Bind(left ? "{LeftHand}" : "{RightHand}");
        grip.Follow();
        return go.transform;
    }

    void Bind(string hand)
    {
        position = new InputAction("Grip Position", InputActionType.Value, $"<XRController>{hand}/devicePosition", expectedControlType: "Vector3");
        rotation = new InputAction("Grip Rotation", InputActionType.Value, $"<XRController>{hand}/deviceRotation", expectedControlType: "Quaternion");
        // Value actions read the control's current state when enabled, not only after it changes
        tracked = new InputAction("Grip Tracked", InputActionType.Value, $"<XRController>{hand}/isTracked", expectedControlType: "Button");
        position.Enable(); rotation.Enable(); tracked.Enable();
    }

    void OnEnable() => Application.onBeforeRender += Follow;
    void OnDisable() => Application.onBeforeRender -= Follow;

    void OnDestroy()
    {
        position?.Dispose(); rotation?.Dispose(); tracked?.Dispose();
        position = rotation = tracked = null;
    }

    void Update() => Follow();

    void Follow()
    {
        Tracked = tracked != null && tracked.controls.Count > 0 && tracked.ReadValue<float>() > 0.5f
                  && position.controls.Count > 0 && rotation.controls.Count > 0;
        if (Tracked)
        {
            var rot = rotation.ReadValue<Quaternion>();
            // no rotation yet (all zeros): not a pose
            if (rot.x * rot.x + rot.y * rot.y + rot.z * rot.z + rot.w * rot.w < 0.5f) Tracked = false;
            else { transform.SetLocalPositionAndRotation(position.ReadValue<Vector3>(), rot.normalized * GripToHand); return; }
        }
        if (controller != null) transform.SetLocalPositionAndRotation(controller.localPosition, controller.localRotation);
    }
}
