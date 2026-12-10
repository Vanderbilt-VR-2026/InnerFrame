using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using InnerFrame.PaintedBedroom;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem.XR;

/// <summary>
/// Play-mode check that you arrive inside the Painted Bedroom and stay on its floor, wherever you stand in your own
/// play space (the headset's place relative to the rig). No headset needed: it turns the scene's XR rig on, switches its
/// head tracking off and moves the camera by hand. Arrives from the Gallery through SceneFader, and by loading the
/// scene directly, then steps outside the room, and takes the places of players 2 to 8.
/// Command line: -executeMethod PaintedBedroomArrivalPlayCheck.RunFromCommandLine (exit 0 = passed).
/// </summary>
public static class PaintedBedroomArrivalPlayCheck
{
    const string Bedroom = "Assets/InnerFrameBedroomWeb/Scenes/PaintedBedroom.unity", Gallery = "Assets/Scenes/Gallery.unity";
    const string KeyRunning = "PaintedBedroomArrivalPlayCheck.running";

    // the head in the rig's space: x, z in metres, and the way it faces, degrees
    static readonly Vector3[] Heads =
    {
        new Vector3(0f, 0f, 0f), new Vector3(0f, -0.5f, 0f), new Vector3(0f, -1.5f, 0f), new Vector3(0f, 3f, 0f),
        new Vector3(2.5f, 0f, 90f), new Vector3(-2.5f, -2f, 180f), new Vector3(0.4f, 0.4f, -120f),
    };

    static Vector3 head;
    static bool desktop, latePose;
    static IEnumerator routine;
    static int failures;
    static double started;

    public static void RunFromCommandLine()
    {
        EditorSceneManager.OpenScene(Gallery, OpenSceneMode.Single);
        SessionState.SetBool(KeyRunning, true);
        EditorApplication.isPlaying = true;
    }

    [InitializeOnLoadMethod]
    static void Resume() { if (SessionState.GetBool(KeyRunning, false)) EditorApplication.update += Tick; }

    static void Tick()
    {
        if (!EditorApplication.isPlaying) return;
        if (routine == null) { started = EditorApplication.timeSinceStartup; Application.runInBackground = true; SceneManager.sceneLoaded += Loaded; routine = new GameObject("Check").AddComponent<Host>().Go(Run()); }
        if (EditorApplication.timeSinceStartup - started > 400) { Report(false, "timed out"); Finish(); }
    }

    class Host : MonoBehaviour
    {
        public IEnumerator Go(IEnumerator r) { DontDestroyOnLoad(gameObject); StartCoroutine(r); return r; }
    }

    // after the scene's Awake, before its Start: as RigSelector leaves the rigs when a headset is on
    static void Loaded(Scene s, LoadSceneMode m)
    {
        if (s.path != Bedroom || desktop) return;
        var sel = UnityEngine.Object.FindAnyObjectByType<PaintedBedroomRigSelector>();
        sel.desktopRig.SetActive(false);
        if (latePose) { var real = head; head = Vector3.zero; Pose(); head = real; } else Pose();
        sel.xrRig.SetActive(true);
        // as RigSelector does on a headset (looked up by name, so that this check also runs on a build without it)
        var arrival = typeof(PaintedBedroomRigSelector).Assembly.GetType("InnerFrame.PaintedBedroom.PaintedBedroomArrival");
        if (arrival != null && Environment.GetEnvironmentVariable("ARRIVAL_OFF") == null) arrival.GetField("rig").SetValue(sel.gameObject.AddComponent(arrival), sel.xrRig);
    }

    static XROrigin Rig => UnityEngine.Object.FindAnyObjectByType<XROrigin>(FindObjectsInactive.Include);

    static void Pose()
    {
        var cam = Rig.Camera.transform;
        foreach (var d in Rig.GetComponentsInChildren<TrackedPoseDriver>(true)) d.enabled = false;
        cam.parent.localPosition = Vector3.zero;
        cam.SetLocalPositionAndRotation(new Vector3(head.x, 1.6f, head.y), Quaternion.Euler(0f, head.z, 0f));
    }

    static IEnumerator Run()
    {
        Debug.Log("[BedroomArrival] start");
        yield return new WaitForSecondsRealtime(3f);
        foreach (var h in Heads)
        {
            head = h;
            if (h == Heads[0])
            {
                SceneFader.Instance.FadeToScene("PaintedBedroom", 0.2f);
                while (SceneManager.GetActiveScene().path != Bedroom || SceneFader.Instance.LastCompletedScene == null) yield return null;
            }
            else yield return SceneManager.LoadSceneAsync(Bedroom);
            yield return new WaitForSecondsRealtime(3f);
            Judge($"arrive, head at ({h.x:F1}, {h.y:F1}) facing {h.z:F0}", facing: true);
        }

        // the headset's first pose comes half a second after the scene
        head = new Vector3(0f, -1.5f, 90f);
        latePose = true;
        yield return SceneManager.LoadSceneAsync(Bedroom);
        yield return new WaitForSecondsRealtime(0.5f);
        Pose();
        yield return new WaitForSecondsRealtime(3f);
        Judge("arrive, late first pose", facing: true);
        latePose = false;

        // the Editor without a headset: the desktop walker
        desktop = true;
        yield return SceneManager.LoadSceneAsync(Bedroom);
        yield return new WaitForSecondsRealtime(3f);
        Judge("arrive on the desktop", facing: true, UnityEngine.Object.FindAnyObjectByType<PaintedBedroomWalker>().transform);
        desktop = false;
        head = Heads[6];
        yield return SceneManager.LoadSceneAsync(Bedroom);
        yield return new WaitForSecondsRealtime(3f);

        // walked backwards out through the wall, for real: no fall, and back in the room
        var rig = Rig;
        var eyes = rig.Camera.transform;
        eyes.position += new Vector3(0f, 0f, -1.2f);
        float lowest = 0f;
        for (float t = 0f; t < 4f; t += Time.unscaledDeltaTime) { lowest = Mathf.Min(lowest, rig.transform.position.y); yield return null; }
        Judge($"stepped out through the back wall (lowest {lowest:F2} m)", facing: false);
        if (lowest < -0.3f) Report(false, "fell while outside");

        // the places of the players who join later
        var shift = typeof(NetworkSession).GetMethod("ShiftRig", BindingFlags.Instance | BindingFlags.NonPublic);
        foreach (var h in new[] { Heads[0], Heads[4], Heads[5] })
        {
            head = h;
            yield return SceneManager.LoadSceneAsync(Bedroom);
            yield return new WaitForSecondsRealtime(2f);
            rig = Rig; eyes = rig.Camera.transform;
            var home = rig.transform.position;
            for (int slot = 1; slot < 8; slot++)
            {
                rig.GetComponent<CharacterController>().enabled = false;
                rig.transform.position = home;
                rig.GetComponent<CharacterController>().enabled = true;
                shift.Invoke(NetworkSession.Instance, new object[] { rig.transform, eyes, slot });
                yield return new WaitForSecondsRealtime(0.6f);
                Judge($"player {slot + 1}, head at ({h.x:F1}, {h.y:F1}) facing {h.z:F0}", facing: false);
            }
        }
        Finish();
    }

    static void Judge(string what, bool facing, Transform walker = null)
    {
        var feet = walker != null ? walker : Rig.transform;
        var eyes = feet.GetComponentInChildren<Camera>().transform;
        Vector3 p = eyes.position;
        // the room's inside: its corners in room.json's metres, scaled as it stands (the right wall slants)
        float s = GameObject.Find("Room_Floor").transform.lossyScale.x;
        Vector2 q = new Vector2(p.x, p.z) / s;
        float right = Mathf.Lerp(2.48f, 1.15f, Mathf.InverseLerp(-0.8f, 2.9f, q.y));
        bool inside = q.x > -1.8f && q.x < right && q.y > -0.8f && q.y < 2.9f;
        var body = feet.GetComponent<CharacterController>();   // not its own capsule
        bool bodyOn = body.enabled;
        body.enabled = false;
        bool floor = Physics.Raycast(p, Vector3.down, out var hit, 2.5f, 1, QueryTriggerInteraction.Ignore) && Mathf.Abs(hit.point.y) < 0.1f && Mathf.Abs(feet.position.y) < 0.1f;
        body.enabled = bodyOn;
        bool ahead = !facing || Mathf.Abs(Mathf.DeltaAngle(eyes.eulerAngles.y, 4f)) < 5f;
        Report(inside && floor && ahead, $"{what}: eyes {p:F2} yaw {eyes.eulerAngles.y:F0}, rig y {feet.position.y:F2}, over {(hit.collider ? hit.collider.name : "nothing")}" +
               (inside ? "" : " OUTSIDE") + (floor ? "" : " NOT ON FLOOR") + (ahead ? "" : " FACING AWAY"));
    }

    static void Report(bool ok, string what)
    {
        if (!ok) failures++;
        Debug.Log($"[BedroomArrival] {(ok ? "pass" : "FAIL")}: {what}");
    }

    static void Finish()
    {
        SessionState.SetBool(KeyRunning, false);
        EditorApplication.update -= Tick;
        Debug.Log($"[BedroomArrival] done, {failures} failure(s)");
        EditorApplication.Exit(failures == 0 ? 0 : 1);
    }
}
