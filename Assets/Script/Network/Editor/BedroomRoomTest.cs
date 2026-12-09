using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Two-player check of Vincent's shared walk out of the Painted Bedroom (BedroomLink): run it in two copies of the project
/// at once, one with BEDROOM_ROLE=lead and one with BEDROOM_ROLE=follow. Both bring the portrait to its end and get the card.
///   BEDROOM_CASE=walk (or none)  the lead follows him to the café; the follower only watches, then follows him itself.
///   BEDROOM_CASE=handover        the lead goes back to the Gallery part-way; the follower follows him from there.
///   BEDROOM_CASE=both            both follow him, the follower a moment later.
/// The follower passes if he set off here too, kept up with theirs, went through the door (opened by the lead's headset in
/// walk and both) with the stairs shown, and its own Follow then began the gold.
/// Each logs "[BedroomRoom] ..." lines. Command line: -executeMethod BedroomRoomTest.RunFromCommandLine (exit 0 = passed).
/// </summary>
public static class BedroomRoomTest
{
    const string ScenePath = "Assets/InnerFrameBedroomWeb/Scenes/PaintedBedroom.unity", KeyRunning = "BedroomRoomTest.running";
    const double Timeout = 200;

    static bool lead, prepared, doorTheirs;
    static string kase;
    static int step;
    static double started, stepStarted;
    static float worstGap;
    static Transform visitor;

    public static void RunFromCommandLine()
    {
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        SessionState.SetBool(KeyRunning, true);
        Hook();
        EditorApplication.isPlaying = true;
    }

    [InitializeOnLoadMethod]
    static void Resume() { if (SessionState.GetBool(KeyRunning, false)) Hook(); }

    static void Hook()
    {
        lead = Environment.GetEnvironmentVariable("BEDROOM_ROLE") == "lead";
        kase = Environment.GetEnvironmentVariable("BEDROOM_CASE");
        if (string.IsNullOrEmpty(kase)) kase = "walk";
        step = 0; worstGap = 0f; prepared = doorTheirs = false;
        started = stepStarted = EditorApplication.timeSinceStartup;
        EditorApplication.update -= Tick; EditorApplication.update += Tick;
    }

    static double InStep => EditorApplication.timeSinceStartup - stepStarted;
    static void Next(string log) { Debug.Log($"[BedroomRoom] {(lead ? "lead" : "follow")}: {log}"); step++; stepStarted = EditorApplication.timeSinceStartup; }

    static void Tick()
    {
        if (!EditorApplication.isPlaying) return;
        var exit = UnityEngine.Object.FindAnyObjectByType<VG_BedroomExit>();
        var links = UnityEngine.Object.FindObjectsByType<BedroomLink>(FindObjectsSortMode.None).Where(l => l.Object != null && l.Object.IsValid).ToArray();
        string scene = SceneManager.GetActiveScene().name;
        if (EditorApplication.timeSinceStartup - started > Timeout)
        {
            Finish(false, $"timed out at step {step}; in {scene}, {links.Length} links, " + (exit == null ? "no exit" :
                $"flow {exit.flow.Now}, portrait {exit.mirror.PortraitDone}, left {exit.VincentLeft}, watching {exit.Watching}, phase {exit.Phase}, owned {exit.Owned}, {exit.VincentWalked:F2} m walked, {exit.lead.Remaining:F2} m to go, {exit.lead.State}"));
            return;
        }
        if (lead && step == 3 && scene == (kase == "handover" ? PaintingNames.Gallery : "CafeTerrace")) { Finish(true, $"in {scene}"); return; }
        if (exit == null || links.Length == 0) return;
        var theirs = links.FirstOrDefault(l => !l.HasStateAuthority);
        if (visitor != null) visitor.position = exit.lead.body.position - exit.lead.body.forward * 1.2f + Vector3.up * 1.6f;   // the player keeps up with him
        if (!prepared)
        {
            if (theirs == null || exit.mirror.Mirror == null) { stepStarted = EditorApplication.timeSinceStartup; return; }
            if (InStep < 4) return;
            prepared = true;
            visitor = new GameObject("Bedroom room test visitor").transform;
            exit.lead.Visitor = () => visitor;
            exit.mirror.Resume(23.7f, true);   // the portrait 0.3 s before done, the mirror parked at his face (VG_BedroomExitPlayCheck.Prepare)
            var park = exit.mirror.ParkPose();
            exit.mirror.Mirror.SetPositionAndRotation(park.position, park.rotation);
            exit.mirror.Rehang();
        }
        if (step == 0) { if (exit.flow.CardOpen) Next("the portrait is done; his card is up"); return; }
        if (lead) LeadStep(exit); else FollowStep(exit, theirs);
    }

    static void LeadStep(VG_BedroomExit exit)
    {
        switch (step)
        {
            case 1:
                if (InStep < 6) return;   // the follower's card too
                exit.flow.Pick(0); Next("follows Vincent"); break;
            case 2:
                if (kase == "handover")
                {
                    if (exit.VincentWalked < 1.5f) return;
                    SceneFader.Instance.FadeToScene(PaintingNames.Gallery, 0.3f);
                    Next($"goes back to the Gallery, Vincent {exit.VincentWalked:F2} m on");
                }
                else if (exit.flow.Now == VG_ExitFlow.Beat.Gold) Next("the gold rises");
                break;
        }
    }

    static void FollowStep(VG_BedroomExit exit, BedroomLink theirs)
    {
        if (theirs != null && theirs.Leading) worstGap = Mathf.Max(worstGap, Mathf.Abs(theirs.Walked - exit.VincentWalked));
        var shared = exit.door != null ? exit.door.GetComponent<NetworkGrabbable>() : null;
        if (exit.VincentLeft && exit.Angle() > 30f && shared != null && shared.Object != null && shared.Object.IsValid && !shared.HasStateAuthority) doorTheirs = true;
        bool through = exit.Phase == 3 && exit.stairs != null && !GameObject.Find(VG_BedroomExit.NicheBack).GetComponent<Renderer>().enabled && exit.Angle() > 80f;
        switch (step)
        {
            case 1:
                if (!exit.VincentLeft) return;
                if (exit.flow.Now != VG_ExitFlow.Beat.Choosing) { Finish(false, $"set off with the flow at {exit.flow.Now}"); return; }
                if (kase == "both") exit.flow.Pick(0);
                Next(kase == "both" ? "Vincent set off here too; follows him as well" : "Vincent set off here too"); break;
            case 2:
                if (kase == "both") { if (exit.flow.Now == VG_ExitFlow.Beat.Gold) Finish(through && doorTheirs && worstGap < 0.8f, $"the gold rises; through the door {through}, opened by theirs {doorTheirs}, gap at most {worstGap:F2} m"); return; }
                if (theirs != null) { stepStarted = EditorApplication.timeSinceStartup; return; }
                if (InStep < 2) return;   // they have left
                bool ok = exit.flow.Now == VG_ExitFlow.Beat.Choosing && VG_GoldLight.Active == null && worstGap < 0.8f &&
                    (kase == "handover" ? exit.Phase == 0 && exit.VincentWalked > 1f : through && doorTheirs);
                string what = $"the other player left; flow {exit.flow.Now}, Vincent {exit.VincentWalked:F2} m on (phase {exit.Phase}, gap at most {worstGap:F2} m), through the door {through}, opened by theirs {doorTheirs}";
                if (!ok) { Finish(false, what); return; }
                Next(what);
                exit.flow.Pick(0); break;
            case 3:
                if (exit.flow.Now != VG_ExitFlow.Beat.Gold) { if (InStep > 30) Finish(false, $"no gold 30 s after Follow (flow {exit.flow.Now}, phase {exit.Phase}, owned {exit.Owned}, {exit.lead.Remaining:F2} m to go)"); return; }
                Finish(through, $"followed him: the gold rises, through the door {through}"); break;
        }
    }

    static void Finish(bool ok, string why)
    {
        Debug.Log($"[BedroomRoom] {(lead ? "lead" : "follow")} {(ok ? "PASS" : "FAIL")}: {why}");
        EditorApplication.update -= Tick;
        SessionState.SetBool(KeyRunning, false);
        EditorApplication.isPlaying = false;
        EditorApplication.delayCall += () => EditorApplication.Exit(ok ? 0 : 1);
    }
}
