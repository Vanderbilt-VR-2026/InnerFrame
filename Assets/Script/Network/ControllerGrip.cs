using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Where the hand holding a controller is, for the player bodies (NetworkPlayer sends it, PlayerViewArms reaches for
/// it): in the palm (the origin of the controller's grip pose), pointing where the controller points. The XR
/// Interaction Toolkit's "Left/Right Controller" follows the pointer (aim) pose, whose origin is the front tip of the
/// controller: right for the rays, but a hand put there sits too far forward.
///
/// A sibling of the controller ("Left Controller Grip"), in the same tracking space, made by For. It is turned so it
/// can be used like a controller by the bodies: forward along the fingers, up toward the thumb (the top of the
/// controller), and its origin in the palm.
///
/// Only the grip's position is used, not its rotation: that is the handle's, tilted well up from where the controller
/// points by an amount that differs between controllers, and its +Y points from the palm back toward the wrist
/// (taking it for the fingers folded each hand back into its own arm). Along the pointer, a controller held out in
/// front is a straight hand.
///
/// While the grip isn't tracked (hand tracking, a controller asleep, the Editor without a headset), it follows the
/// controller instead.
/// </summary>
[DefaultExecutionOrder(-100)]   // before NetworkPlayer and PlayerViewArms read it
public class ControllerGrip : MonoBehaviour
{
    Transform controller;
    InputAction position, tracked;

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
        // Value actions read the control's current state when enabled, not only after it changes
        tracked = new InputAction("Grip Tracked", InputActionType.Value, $"<XRController>{hand}/isTracked", expectedControlType: "Button");
        position.Enable(); tracked.Enable();
    }

    void OnEnable() => Application.onBeforeRender += Follow;
    void OnDisable() => Application.onBeforeRender -= Follow;

    void OnDestroy()
    {
        position?.Dispose(); tracked?.Dispose();
        position = tracked = null;
    }

    void Update() => Follow();

    void Follow()
    {
        Tracked = tracked != null && tracked.controls.Count > 0 && tracked.ReadValue<float>() > 0.5f
                  && position.controls.Count > 0;
        if (controller == null) return;
        transform.SetLocalPositionAndRotation(Tracked ? position.ReadValue<Vector3>() : controller.localPosition, controller.localRotation);
    }
}
