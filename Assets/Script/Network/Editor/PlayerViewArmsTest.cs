using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Utilities;
using CommonUsages = UnityEngine.InputSystem.CommonUsages;
using XRInputController = UnityEngine.InputSystem.XR.XRController;

/// <summary>
/// Play-mode look at your own arms (PlayerViewArms) without a headset: an empty floor, a camera as the eyes and two
/// fake controllers, each with a stand-in "Controller Visual" model and a simulated device whose OpenXR grip pose the
/// hands reach for through ControllerGrip, as on a headset, for each body in PlayerAvatarBody.Order and a few
/// poses. Fails if a shown hand ends up more than HandTolerance from its controller or bent more than BendTolerance
/// from its forearm, the head, the hips or a shown
/// upper arm (into its elbow) aren't folded away, a switched-off controller's arm still shows, or the controller models aren't hidden (and shown again
/// after). Pictures from the eyes and from behind go to VIEW_ARMS_OUT (default: Temp/PlayerViewArms).
/// Command line: -executeMethod PlayerViewArmsTest.RunFromCommandLine (exit 0 = passed). Menu: InnerFrame >
/// Multiplayer > Test Your Own Arms.
/// </summary>
public static class PlayerViewArmsTest
{
    const string KeyRunning = "PlayerViewArmsTest.running", KeyOut = "PlayerViewArmsTest.out", KeyExit = "PlayerViewArmsTest.exit";
    const float HandTolerance = 0.15f;   // as PlayerAvatarPoseTest: the wrist sits 7-12 cm from the palm (ControllerGrip)
    const float BendTolerance = 75f;     // degrees between the hand and its forearm: about as far as a wrist bends (held forward: under 25)
    const float FoldedTolerance = 0.05f; // a folded bone is this close to the base of the neck

    // name, eye yaw/pitch, left and right controller position (relative to the eyes) and aim, and whether the left one is on
    static readonly (string name, float yaw, float pitch, Vector3 left, Vector3 leftAim, Vector3 right, Vector3 rightAim, bool leftOn)[] Poses =
    {
        ("hold", 0, 25, new Vector3(-0.2f, -0.45f, 0.35f), new Vector3(0, -0.3f, 1), new Vector3(0.2f, -0.45f, 0.35f), new Vector3(0, -0.3f, 1), true),
        ("reach", 0, 10, new Vector3(-0.18f, -0.35f, 0.42f), Vector3.forward, new Vector3(0.18f, -0.35f, 0.42f), Vector3.forward, true),
        ("wave", -20, 0, new Vector3(-0.25f, -0.4f, 0.3f), new Vector3(0, -0.3f, 1), new Vector3(0.3f, 0.1f, 0.25f), Vector3.up, true),
        ("left-off", 0, 20, new Vector3(-0.2f, -0.45f, 0.35f), new Vector3(0, -0.3f, 1), new Vector3(0.2f, -0.4f, 0.4f), new Vector3(0, -0.3f, 1), false),
    };

    static int step, poseIndex, bodyIndex;
    static double stepStarted;
    static PlayerViewArms arms;
    static Transform floorAt, eyes, left, right;
    static Transform leftGrip, rightGrip;
    static XRInputController leftDevice, rightDevice;
    static GameObject leftModel, rightModel;
    static Camera eyeCam, sideCam;
    static string outDir;
    static readonly List<string> failures = new List<string>();

    public static void RunFromCommandLine()
    {
        SessionState.SetBool(KeyExit, true);
        Start();
    }

    [MenuItem("InnerFrame/Multiplayer/Test Your Own Arms")]
    static void RunFromMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        SessionState.SetBool(KeyExit, false);
        Start();
    }

    static void Start()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        SessionState.SetBool(KeyRunning, true);
        SessionState.SetString(KeyOut, Environment.GetEnvironmentVariable("VIEW_ARMS_OUT") ?? Path.GetFullPath("Temp/PlayerViewArms"));
        Hook();
        EditorApplication.isPlaying = true;
    }

    [InitializeOnLoadMethod]
    static void Resume() { if (SessionState.GetBool(KeyRunning, false)) Hook(); }

    static void Hook()
    {
        step = 0; poseIndex = 0; bodyIndex = 0; failures.Clear();
        stepStarted = EditorApplication.timeSinceStartup;
        EditorApplication.update -= Tick; EditorApplication.update += Tick;
    }

    static void Tick()
    {
        if (!EditorApplication.isPlaying) return;
        if (EditorApplication.timeSinceStartup - stepStarted > 60) { Finish(false, $"timed out at step {step}"); return; }
        switch (step)
        {
            case 0: Setup(); break;
            case 1:   // let the body turn to the eyes and the size settle, then check and take pictures
                if (EditorApplication.timeSinceStartup - stepStarted < 1.0) return;
                CheckAndShoot();
                break;
        }
    }

    static void Setup()
    {
        outDir = SessionState.GetString(KeyOut, "Temp/PlayerViewArms");
        Directory.CreateDirectory(outDir);
        foreach (var n in PlayerAvatarBody.Order)
            if (Resources.Load<PlayerAvatarRig>("PlayerAvatars/" + n) == null) { Finish(false, $"missing Resources/PlayerAvatars/{n} (run InnerFrame > Multiplayer > Build Player Avatars)"); return; }

        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.transform.localScale = Vector3.one * 0.5f;
        var light = new GameObject("Sun").AddComponent<Light>();
        light.type = LightType.Directional; light.intensity = 1.2f;
        light.transform.rotation = Quaternion.Euler(40, -30, 0);
        RenderSettings.ambientLight = new Color(0.55f, 0.55f, 0.6f);

        floorAt = new GameObject("XR Origin (stand-in)").transform;
        eyeCam = new GameObject("Main Camera").AddComponent<Camera>();
        eyeCam.transform.SetParent(floorAt, false);
        eyeCam.fieldOfView = 90f; eyeCam.nearClipPlane = 0.02f;   // about a Quest's view
        eyeCam.clearFlags = CameraClearFlags.SolidColor; eyeCam.backgroundColor = new Color(0.8f, 0.83f, 0.88f);
        eyes = eyeCam.transform;
        sideCam = new GameObject("Side Camera").AddComponent<Camera>();
        sideCam.fieldOfView = 35f; sideCam.enabled = false;
        sideCam.clearFlags = CameraClearFlags.SolidColor; sideCam.backgroundColor = eyeCam.backgroundColor;
        eyeCam.enabled = false;
        left = MakeController("Left Controller", out leftModel);
        right = MakeController("Right Controller", out rightModel);

        arms = new GameObject("PlayerViewArms (test)").AddComponent<PlayerViewArms>();
        arms.findRig = false;
        Pose();
        leftDevice = AddDevice(CommonUsages.LeftHand); rightDevice = AddDevice(CommonUsages.RightHand);
        leftGrip = ControllerGrip.For(left, true); rightGrip = ControllerGrip.For(right, false);
        arms.Bind(eyes, floorAt, left, right, leftGrip, rightGrip);
        ShowCurrent();
        step = 1; stepStarted = EditorApplication.timeSinceStartup;
    }

    // A controller with a stand-in for the XR Interaction Toolkit's model under it, named as the toolkit names it.
    static Transform MakeController(string name, out GameObject model)
    {
        var c = new GameObject(name).transform;
        c.SetParent(floorAt, false);
        model = new GameObject(name + " Visual");
        model.transform.SetParent(c, false);
        var mesh = GameObject.CreatePrimitive(PrimitiveType.Cube);
        mesh.name = "UniversalController";
        UnityEngine.Object.Destroy(mesh.GetComponent<Collider>());
        mesh.transform.SetParent(model.transform, false);
        mesh.transform.localScale = new Vector3(0.04f, 0.04f, 0.1f);
        return c;
    }

    static XRInputController AddDevice(InternedString hand)
    {
        var device = InputSystem.AddDevice<XRInputController>();
        InputSystem.SetDeviceUsage(device, hand);
        return device;
    }

    // The controller's OpenXR grip pose, as Unity gets it, for the pointer pose the fake controller stands in for: the
    // palm, a little behind and below the pointer's origin, its +Z up the handle (from the little finger to the thumb),
    // which a Touch controller tilts well up from where it points. Its +Y points back toward the wrist, not along the
    // fingers: ControllerGrip once took it for the fingers and folded the hand back into its own arm.
    static void SendGrip(XRInputController device, Transform controller)
    {
        if (device == null) return;
        using (StateEvent.From(device, out var e))
        {
            device.isTracked.WriteValueIntoEvent(1f, e);
            device.trackingState.WriteValueIntoEvent(3, e);
            device.devicePosition.WriteValueIntoEvent(controller.position + controller.rotation * new Vector3(0, -0.03f, -0.05f), e);
            device.deviceRotation.WriteValueIntoEvent(controller.rotation * Quaternion.Euler(-60, 0, 0), e);
            InputSystem.QueueEvent(e);
        }
    }

    // The angle between a hand and its forearm: 0 is a straight wrist, as in the body's T-pose (its prefab).
    static float WristBend(Animator animator, HumanBodyBones hand, HumanBodyBones lower)
    {
        var rest = Resources.Load<PlayerAvatarRig>("PlayerAvatars/" + arms.BodyName).transform;
        Transform h = animator.GetBoneTransform(hand), l = animator.GetBoneTransform(lower);
        Transform rh = FindChild(rest, h.name), rl = FindChild(rest, l.name);
        var straight = h.rotation * (Quaternion.Inverse(rh.rotation) * (rh.position - rl.position));
        return Vector3.Angle(straight, h.position - l.position);
    }

    static Transform FindChild(Transform root, string name)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        return null;
    }

    static void ShowCurrent()
    {
        arms.Show(PlayerAvatarBody.Order[bodyIndex]);
        Pose();
    }

    static void Pose()
    {
        var p = Poses[poseIndex];
        var look = Quaternion.Euler(p.pitch, p.yaw, 0);
        var eye = new Vector3(0, 1.58f, 0);
        eyes.SetPositionAndRotation(eye, look);
        var turn = Quaternion.Euler(0, p.yaw, 0);
        left.SetPositionAndRotation(eye + turn * p.left, Quaternion.LookRotation(turn * p.leftAim, turn * Vector3.Cross(p.leftAim, Vector3.right).normalized + Vector3.up * 0.01f));
        right.SetPositionAndRotation(eye + turn * p.right, Quaternion.LookRotation(turn * p.rightAim, turn * Vector3.Cross(p.rightAim, Vector3.right).normalized + Vector3.up * 0.01f));
        left.gameObject.SetActive(p.leftOn);
        SendGrip(leftDevice, left); SendGrip(rightDevice, right);
    }

    static void CheckAndShoot()
    {
        var p = Poses[poseIndex];
        string who = $"{arms.BodyName} {p.name}";
        var body = arms.Body;
        if (body == null) { failures.Add($"{who}: no body"); Next(); return; }
        var animator = body.GetComponent<Animator>();
        Transform B(HumanBodyBones b) => animator.GetBoneTransform(b);
        var neck = (B(HumanBodyBones.LeftUpperArm).parent.position + B(HumanBodyBones.RightUpperArm).parent.position) * 0.5f;
        float bodySize = body.transform.lossyScale.y;
        // a bone's size unfolded: the hips' now, over PlayerViewArms' fold (0.01); the bones under it are 1:1 to it
        float boneSize = B(HumanBodyBones.Hips).lossyScale.y / 0.01f;

        // shown hands on their controllers, at full size
        foreach (var (hand, lowerBone, grip, on, side) in new[] { (HumanBodyBones.LeftHand, HumanBodyBones.LeftLowerArm, leftGrip, p.leftOn, "left"), (HumanBodyBones.RightHand, HumanBodyBones.RightLowerArm, rightGrip, true, "right") })
        {
            float size = B(hand).lossyScale.y / boneSize;
            float d = Vector3.Distance(B(hand).position, grip.position);
            float bend = on ? WristBend(animator, hand, lowerBone) : 0f;
            if (!grip.GetComponent<ControllerGrip>().Tracked) failures.Add($"{who}: the {side} grip pose isn't tracked");
            if (on && bend > BendTolerance) failures.Add($"{who}: {side} wrist bent {bend:F0} degrees");
            Debug.Log($"[PlayerViewArmsTest] {who}: {side} hand {d * 100:F0} cm from its controller, {size * 100:F0}% size, wrist bent {bend:F0} degrees{(on ? "" : " (controller off)")}");
            if (on && d > HandTolerance) failures.Add($"{who}: {side} hand {d * 100:F0} cm from its controller");
            if (on && Mathf.Abs(size - 1f) > 0.05f) failures.Add($"{who}: {side} hand at {size * 100:F0}% size");
            if (!on && size > 0.05f) failures.Add($"{who}: {side} arm still shown with its controller off");
        }
        // only the forearms show: a shown upper arm is folded into its elbow, the forearm at full size
        foreach (var (upper, lower, on, side) in new[] { (B(HumanBodyBones.LeftUpperArm), B(HumanBodyBones.LeftLowerArm), p.leftOn, "left"), (B(HumanBodyBones.RightUpperArm), B(HumanBodyBones.RightLowerArm), true, "right") })
        {
            if (!on) continue;
            float d = Vector3.Distance(upper.position, lower.position);
            if (d > 0.01f || upper.lossyScale.y > 0.05f * boneSize) failures.Add($"{who}: {side} upper arm not folded into the elbow ({d * 100:F0} cm from it)");
            if (Mathf.Abs(lower.lossyScale.y / boneSize - 1f) > 0.05f) failures.Add($"{who}: {side} forearm at {lower.lossyScale.y / boneSize * 100:F0}% size");
        }
        // the rest folded away under the chin
        foreach (var b in new[] { HumanBodyBones.Head, HumanBodyBones.Hips, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot })
        {
            float d = Vector3.Distance(B(b).position, neck);
            if (d > FoldedTolerance * bodySize || B(b).lossyScale.y > 0.05f * boneSize) failures.Add($"{who}: {b} not folded away ({d * 100:F0} cm from the neck)");
        }
        // the controller models hidden while the arms show
        if (leftModel.activeSelf || rightModel.activeSelf) failures.Add($"{who}: a controller model still shows");

        Shoot(eyeCam, $"{who.Replace(' ', '_')}_eyes");
        var turn = Quaternion.Euler(0, p.yaw, 0);
        sideCam.transform.position = eyes.position + turn * new Vector3(0.9f, 0.1f, -1.3f);
        sideCam.transform.LookAt(eyes.position + turn * new Vector3(0, -0.35f, 0.3f));
        Shoot(sideCam, $"{who.Replace(' ', '_')}_behind");
        Next();
    }

    static void Next()
    {
        poseIndex++;
        if (poseIndex >= Poses.Length) { poseIndex = 0; bodyIndex++; }
        if (bodyIndex >= PlayerAvatarBody.Order.Length)
        {
            arms.Show(null);   // no arms: the controller models come back
            if (!leftModel.activeSelf || !rightModel.activeSelf) failures.Add("the controller models didn't come back without the arms");
            Finish(failures.Count == 0, failures.Count == 0 ? $"{PlayerAvatarBody.Order.Length} bodies x {Poses.Length} poses; pictures in {outDir}" : string.Join("; ", failures));
            return;
        }
        ShowCurrent();
        stepStarted = EditorApplication.timeSinceStartup;
    }

    static void Shoot(Camera cam, string file)
    {
        var rt = new RenderTexture(640, 640, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        tex.Apply();
        File.WriteAllBytes(Path.Combine(outDir, file + ".png"), tex.EncodeToPNG());
        RenderTexture.active = null; cam.targetTexture = null;
        UnityEngine.Object.Destroy(rt); UnityEngine.Object.Destroy(tex);
    }

    static void Finish(bool passed, string message)
    {
        if (leftDevice != null) InputSystem.RemoveDevice(leftDevice);
        if (rightDevice != null) InputSystem.RemoveDevice(rightDevice);
        leftDevice = rightDevice = null;
        EditorApplication.update -= Tick;
        SessionState.EraseBool(KeyRunning);
        Debug.Log($"[PlayerViewArmsTest] {(passed ? "PASSED" : "FAILED")}: {message}");
        EditorApplication.isPlaying = false;
        if (SessionState.GetBool(KeyExit, false)) EditorApplication.delayCall += () => EditorApplication.Exit(passed ? 0 : 3);
    }
}
