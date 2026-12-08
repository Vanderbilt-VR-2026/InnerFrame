using System.Collections.Generic;
using InnerFrame.Entrance;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Your own arms, in place of the controller models: the arms of the body you chose in the Entrance (Boy or Girl,
/// PlayerAvatarBody.Order), holding your controllers, seen only by you. Creates itself; nothing goes in a scene.
///
/// A copy of that body stands under your eyes (PlayerAvatarBody.Pose) and reaches for the controllers with the same
/// Humanoid IK the other players see on you (PlayerAvatarRig), so both views agree. Before it is drawn, everything
/// but the forearms and hands is folded away: the hips bone shrinks to almost nothing between the shoulders, taking
/// the torso, head, legs and upper arms with it; each upper arm, still folded, is moved to its elbow, so the sleeve
/// closes there instead of running up past your shoulder toward your eyes; and each forearm (with its hand) is put
/// back at its full size where it was. The body is drawn with its forearms-only mesh (PlayerAvatarRig.forearms, made by
/// Build Player Avatars), so the upper sleeves aren't drawn at all and nothing stretches to the folded body. The next frame unfolds it before the Animator runs, so the IK always works on
/// a whole body.
///
/// The XR Interaction Toolkit's controller models (the "Left/Right Controller Visual" under each controller) are
/// hidden while the arms are shown. An arm whose controller is switched off (hand tracking, a controller asleep)
/// folds away with the body. No XR Origin (the Editor's desktop rig): no arms.
/// Your body as the others see it stays NetworkPlayer's (PlayerAvatarBody); this one is local and not networked.
/// </summary>
[DefaultExecutionOrder(10000)]   // Update after other scripts move the rig, before the Animator's IK; LateUpdate late
public class PlayerViewArms : MonoBehaviour
{
    /// <summary>Off: no arms, and the controller models stay (takes effect within half a second).</summary>
    public static bool Enabled = true;

    const string Folder = "PlayerAvatars/";
    const float Folded = 0.01f;           // the folded body's size: a centimetre-high doll between the shoulders
    const float MinScale = 0.6f, MaxScale = 1.25f;
    const float GrowRate = 2f, SettleRate = 0.05f, StandingShare = 0.9f, ScaleRate = 1.5f;   // as PlayerAvatarBody

    [Tooltip("Find the scene's XR Origin and its controllers by itself. Off for tests, which call Bind.")]
    public bool findRig = true;

    Transform eyes, floor, leftController, rightController;
    Transform leftHand, rightHand;   // where the hands go: each controller's grip (ControllerGrip), or the controller
    XROrigin origin;
    readonly List<GameObject> hiddenModels = new List<GameObject>();
    float nextCheck;

    PlayerAvatarRig body;
    string bodyName;
    Transform hips, leftShoulder, rightShoulder;
    // each side's upper arm and forearm: their scales as built, and their local poses as the Animator left them
    class Arm { public Transform upper, lower; public Vector3 lowerScale, upperPos, lowerPos; public Quaternion upperRot, lowerRot; }
    Arm leftArm, rightArm;
    Vector3 hipsScale, hipsPos;
    Quaternion hipsRot;
    bool folded, placed;
    float bodyYaw, bodyScale = 1f, standingEyes;

    /// <summary>The body whose arms are shown now (for tests), or null.</summary>
    public PlayerAvatarRig Body => body;
    public string BodyName => bodyName;
    /// <summary>Whether each arm is shown (its controller is on), as of the last frame drawn.</summary>
    public bool LeftShown { get; private set; }
    public bool RightShown { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        var go = new GameObject("PlayerViewArms");
        DontDestroyOnLoad(go);
        go.AddComponent<PlayerViewArms>();
    }

    /// <summary>
    /// Uses these as the player: <paramref name="eyes"/> (the camera), <paramref name="floorAt"/> (anything at
    /// floor height, the XR Origin) and the two controllers (either may be null). Hides the controllers' models.
    /// The hands reach for <paramref name="leftGrip"/> and <paramref name="rightGrip"/> if given (ControllerGrip),
    /// else for the controllers themselves.
    /// </summary>
    public void Bind(Transform eyes, Transform floorAt, Transform left, Transform right, Transform leftGrip = null, Transform rightGrip = null)
    {
        Unbind();
        this.eyes = eyes; floor = floorAt; leftController = left; rightController = right;
        leftHand = leftGrip != null ? leftGrip : left; rightHand = rightGrip != null ? rightGrip : right;
        Show(PlayerAvatarBody.Choose((int)EntranceChoice.Role));
    }

    /// <summary>Shows the arms of the body called <paramref name="name"/> (in Resources/PlayerAvatars), or none.</summary>
    public void Show(string name)
    {
        Unfold();
        if (body != null) Destroy(body.gameObject);
        body = null; hips = leftShoulder = rightShoulder = null; leftArm = rightArm = null;
        bodyName = name;
        placed = false;
        var prefab = name != null && eyes != null ? Resources.Load<PlayerAvatarRig>(Folder + name) : null;
        if (prefab == null) { ShowModels(); return; }

        body = Instantiate(prefab, transform);
        body.name = name + " (your arms)";
        body.head = eyes; body.leftHand = leftHand; body.rightHand = rightHand;
        // your own hands stay on your controllers: no walking swing, no pushing them out of a chest you can't see
        body.swingArmsWhenWalking = false;
        body.keepHandsOutOfBody = false;
        if (body.TryGetComponent(out PlayerAvatarSkirt skirt)) skirt.enabled = false;   // folded away anyway
        var animator = body.GetComponent<Animator>();
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        leftShoulder = Bone(animator, HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm);
        rightShoulder = Bone(animator, HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm);
        leftArm = MakeArm(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm);
        rightArm = MakeArm(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm);
        if (hips == null || leftShoulder == null || rightShoulder == null || leftArm == null || rightArm == null)
        {
            Debug.LogWarning($"[PlayerViewArms] {name} has no hips, shoulders or arms; showing the controllers instead");
            Destroy(body.gameObject); body = null; leftArm = rightArm = null; ShowModels(); return;
        }
        hipsScale = hips.localScale;
        foreach (var r in body.GetComponentsInChildren<Renderer>(true))
        {
            r.shadowCastingMode = ShadowCastingMode.Off;   // arms without a body would cast a strange shadow
            // the hips bone is the mesh's root: folded, its bounds would be a centimetre wide and the arms culled
            if (r is SkinnedMeshRenderer s)
            {
                s.updateWhenOffscreen = true;
                if (body.forearms != null) s.sharedMesh = body.forearms;   // sleeves cut off above the forearms
            }
        }
        HideModels(leftController);
        HideModels(rightController);
        Debug.Log($"[PlayerViewArms] {name}'s arms in place of the controllers");
    }

    void Unbind()
    {
        Show(null);
        eyes = floor = leftController = rightController = leftHand = rightHand = null;
        origin = null;
    }

    void OnDisable() => Show(null);

    void Update()
    {
        Unfold();
        if (findRig && Time.unscaledTime >= nextCheck)
        {
            nextCheck = Time.unscaledTime + 0.5f;
            FindRig();
        }
        if (body == null || eyes == null) return;
        Place(Time.deltaTime);
    }

    void LateUpdate() => Fold();

    // the scene's active XR Origin (rigs switch on late in some scenes), and the body chosen in the Entrance
    void FindRig()
    {
        var o = Enabled ? FindAnyObjectByType<XROrigin>() : null;   // active rigs only
        if (o == null || o.Camera == null) { if (eyes != null || body != null) Unbind(); return; }
        if (o != origin || eyes == null)
        {
            var left = FindChild(o.transform, "Left Controller");
            var right = FindChild(o.transform, "Right Controller");
            Bind(o.Camera.transform, o.transform, left, right, ControllerGrip.For(left, true), ControllerGrip.For(right, false));
            origin = o;
            return;
        }
        var want = PlayerAvatarBody.Choose((int)EntranceChoice.Role);
        if (want != bodyName) Show(want);
    }

    // Like PlayerAvatarBody.Place, from the real headset: sized to your standing eye height above the floor, the
    // eyes on yours. The body hangs from the eyes (no floor for its feet), so the shoulders keep their place under
    // the eyes when you crouch, and the rig never bends the knees or the back for it.
    void Place(float dt)
    {
        float h = floor != null ? eyes.position.y - floor.position.y : body.eyeHeight;
        if (h > 0.3f)
        {
            if (!placed || standingEyes <= 0f) standingEyes = h;
            else if (h > standingEyes) standingEyes = Mathf.Lerp(standingEyes, h, 1f - Mathf.Exp(-GrowRate * dt));
            else if (h > standingEyes * StandingShare) standingEyes = Mathf.Lerp(standingEyes, h, 1f - Mathf.Exp(-SettleRate * dt));
        }
        float target = standingEyes > 0f ? Mathf.Clamp(standingEyes / body.eyeHeight, MinScale, MaxScale) : 1f;
        bodyScale = placed ? Mathf.Lerp(bodyScale, target, 1f - Mathf.Exp(-ScaleRate * dt)) : target;
        PlayerAvatarBody.Pose(body, eyes, ref bodyYaw, !placed, dt, bodyScale, null, leftHand, rightHand);
        placed = true;
    }

    // After the IK: everything under the hips shrinks to a point between the shoulders; then each shown upper arm,
    // still that small, goes to its elbow (its sleeve and skin close there), and its forearm and hand are put back at
    // their full size where they were.
    void Fold()
    {
        if (body == null || folded) return;
        LeftShown = leftController != null && leftController.gameObject.activeInHierarchy;
        RightShown = rightController != null && rightController.gameObject.activeInHierarchy;
        hipsPos = hips.localPosition; hipsRot = hips.localRotation;
        Save(leftArm); Save(rightArm);
        Vector3 lp = leftShoulder.position, rp = rightShoulder.position;
        var (lPos, lRot, lSize) = World(leftArm.lower);
        var (rPos, rRot, rSize) = World(rightArm.lower);

        hips.position = (lp + rp) * 0.5f;   // the base of the neck: what's folded there is under the chin
        hips.localScale = hipsScale * Folded;
        folded = true;
        if (LeftShown) Cut(leftArm, lPos, lRot, lSize);
        if (RightShown) Cut(rightArm, rPos, rRot, rSize);
    }

    static (Vector3, Quaternion, float) World(Transform t) => (t.position, t.rotation, t.lossyScale.x);

    static void Save(Arm a)
    {
        a.upperPos = a.upper.localPosition; a.upperRot = a.upper.localRotation;
        a.lowerPos = a.lower.localPosition; a.lowerRot = a.lower.localRotation;
    }

    static void Cut(Arm a, Vector3 elbow, Quaternion forearmRot, float forearmSize)
    {
        a.upper.position = elbow;   // folded: the upper arm's skin is a point inside the elbow
        a.lower.localScale = a.lowerScale * (forearmSize / Mathf.Max(a.lower.lossyScale.x, 1e-6f));
        a.lower.SetPositionAndRotation(elbow, forearmRot);
    }

    // Puts the bones back as the Animator left them, before it runs again (it writes rotations, not every position).
    void Unfold()
    {
        if (!folded) return;
        folded = false;
        if (hips == null) return;
        hips.localScale = hipsScale;
        hips.SetLocalPositionAndRotation(hipsPos, hipsRot);
        foreach (var a in new[] { leftArm, rightArm })
        {
            a.upper.SetLocalPositionAndRotation(a.upperPos, a.upperRot);
            a.lower.localScale = a.lowerScale;
            a.lower.SetLocalPositionAndRotation(a.lowerPos, a.lowerRot);
        }
    }

    static Arm MakeArm(Animator animator, HumanBodyBones upper, HumanBodyBones lower)
    {
        var u = animator.GetBoneTransform(upper);
        var l = animator.GetBoneTransform(lower);
        if (u == null || l == null) return null;
        return new Arm { upper = u, lower = l, lowerScale = l.localScale };
    }

    // The XR Interaction Toolkit's controller model: the child of the controller holding its "UniversalController" mesh.
    void HideModels(Transform controller)
    {
        if (controller == null) return;
        foreach (var t in controller.GetComponentsInChildren<Transform>(true))
        {
            if (t.name != "UniversalController") continue;
            var top = t;
            while (top.parent != null && top.parent != controller) top = top.parent;
            if (top.parent != controller || !top.gameObject.activeSelf) continue;
            top.gameObject.SetActive(false);
            hiddenModels.Add(top.gameObject);
        }
    }

    void ShowModels()
    {
        foreach (var m in hiddenModels) if (m != null) m.SetActive(true);
        hiddenModels.Clear();
    }

    static Transform Bone(Animator animator, HumanBodyBones bone, HumanBodyBones otherwise) =>
        animator.GetBoneTransform(bone) ?? animator.GetBoneTransform(otherwise);

    static Transform FindChild(Transform root, string name)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        return null;
    }
}
