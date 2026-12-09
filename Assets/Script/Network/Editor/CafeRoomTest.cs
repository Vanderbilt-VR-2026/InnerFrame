using System;
using System.Linq;
using InnerFrame.CafeTerrace;
using InnerFrame.Gallery;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Two-player check of Vincent's shared walk in the Café Terrace (CafeLink): run it in two copies of the project at once.
///   CAFE_ROLE=lead   in Follow Vincent mode: finishes the visit and follows him. Passes once it is in The Starry Night.
///   CAFE_ROLE=follow in Explore Freely. Passes if he set off here too and kept up with theirs, this player stayed in the
///                    café when they left, he waited at the street's end, and coming up to him offered Follow and Back,
///                    and Follow began the gold.
/// CAFE_CASE=late in both, and start the follower a minute after the lead: the lead only sets him off (no gold, so it stays
/// in the café). The follower passes if it finds him at the street's end straight away.
/// Each logs "[CafeRoom] ..." lines. Command line: -executeMethod CafeRoomTest.RunFromCommandLine (exit 0 = passed).
/// </summary>
public static class CafeRoomTest
{
    const string ScenePath = "Assets/CafeTerrace/Scenes/CafeTerrace.unity", KeyRunning = "CafeRoomTest.running";
    const double Timeout = 240;

    static bool lead, late, kept;
    static int step;
    static double started, stepStarted;
    static float worstGap;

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
        lead = Environment.GetEnvironmentVariable("CAFE_ROLE") == "lead";
        late = Environment.GetEnvironmentVariable("CAFE_CASE") == "late";
        step = 0; worstGap = 0f; kept = false;
        started = stepStarted = EditorApplication.timeSinceStartup;
        SceneManager.sceneLoaded -= Choose; SceneManager.sceneLoaded += Choose;   // after Awake, before the café's Start reads it
        EditorApplication.update -= Tick; EditorApplication.update += Tick;
    }

    static void Choose(Scene s, LoadSceneMode m)
    {
        if (s.path == ScenePath) GalleryExperience.Select(lead ? GalleryExperience.Mode.Guided : GalleryExperience.Mode.Free);
    }

    static double InStep => EditorApplication.timeSinceStartup - stepStarted;
    static void Next(string log) { Debug.Log($"[CafeRoom] {(lead ? "lead" : "follow")}: {log}"); step++; stepStarted = EditorApplication.timeSinceStartup; }

    static void Tick()
    {
        if (!EditorApplication.isPlaying) return;
        var exit = UnityEngine.Object.FindAnyObjectByType<CT_ExitTrigger>();
        var links = UnityEngine.Object.FindObjectsByType<CafeLink>(FindObjectsSortMode.None).Where(l => l.Object != null && l.Object.IsValid).ToArray();
        string scene = SceneManager.GetActiveScene().name;
        if (EditorApplication.timeSinceStartup - started > Timeout)
        {
            Finish(false, $"timed out at step {step}; in {scene}, {links.Length} links, " +
                (exit == null || !exit.Ready ? "no café" : $"flow {exit.Flow.Now}, mode {GalleryExperience.Selected}, Vincent {(exit.Lead == null ? "not walking" : exit.Lead.State.ToString())} {exit.VincentWalked:F1} m"));
            return;
        }
        if (lead && !late && step == 3 && scene == "StarryNight") { Finish(true, "in The Starry Night"); return; }
        if (exit == null || !exit.Ready || links.Length == 0) return;
        var theirs = links.FirstOrDefault(l => !l.HasStateAuthority);
        if (late) { if (lead) LateLead(exit, theirs); else LateFollow(exit, theirs); }
        else if (lead) LeadStep(exit, theirs); else FollowStep(exit, theirs);
    }

    static void LeadStep(CT_ExitTrigger exit, CafeLink theirs)
    {
        switch (step)
        {
            case 0:
                if (theirs == null) { stepStarted = EditorApplication.timeSinceStartup; return; }
                if (InStep < 3 || !exit.FinishButton.interactable) return;
                exit.FinishButton.onClick.Invoke(); Next("finished the visit"); break;
            case 1:
                if (!exit.Flow.CardOpen) return;
                exit.Flow.Pick(0); Next("follows Vincent"); break;
            case 2:
                if (exit.Flow.Now == VG_ExitFlow.Beat.Gold) Next($"he arrived, {exit.VincentWalked:F1} m on; the gold rises"); break;
        }
    }

    static void FollowStep(CT_ExitTrigger exit, CafeLink theirs)
    {
        switch (step)
        {
            case 0:
                if (theirs == null) return;
                if (GalleryExperience.OffersGuidedExit || exit.Lead != null) { Finish(false, "this player isn't exploring freely"); return; }
                Next("in the café with the other player, exploring freely"); break;
            case 1:
                if (!exit.VincentLeft) return;
                Next("Vincent set off here too"); break;
            case 2:
                if (theirs != null && theirs.Walking) worstGap = Mathf.Max(worstGap, Mathf.Abs(theirs.Walked - exit.VincentWalked));
                if (exit.Lead.State != VG_LeadState.Arrived) return;
                Next($"Vincent at the street's end, {exit.VincentWalked:F1} m on; at most {worstGap:F2} m from theirs"); break;
            case 3:
                if (theirs != null) { stepStarted = EditorApplication.timeSinceStartup; return; }
                if (InStep < 3) return;
                kept = exit.Flow.Now == VG_ExitFlow.Beat.Waiting && exit.Flow.card == null && VG_GoldLight.Active == null && exit.Lead.body.gameObject.activeInHierarchy;
                Next($"the other player left; still here, Vincent too, nothing asked: {kept}");
                var at = exit.Lead.body.position;
                NetworkSession.PutPlayer(at + Vector3.back * 2f, 0f); break;
            case 4:
                if (!exit.Flow.CardOpen) { if (InStep > 10) Finish(false, $"beside Vincent: no card (flow {exit.Flow.Now})"); return; }
                int answers = exit.Flow.card.Buttons.Length;
                if (answers != 2) { Finish(false, $"the card has {answers} answers"); return; }
                exit.Flow.Pick(0); Next("beside him: Follow and Back; picked Follow"); break;
            case 5:
                if (exit.Flow.Now != VG_ExitFlow.Beat.Gold) { if (InStep > 5) Finish(false, $"no gold after Follow (flow {exit.Flow.Now})"); return; }
                Finish(kept && worstGap < 1.5f, $"stayed {kept}, gap at most {worstGap:F2} m, the gold rises"); break;
        }
    }

    static void LateLead(CT_ExitTrigger exit, CafeLink theirs)
    {
        if (step == 0) { if (theirs != null) { Finish(false, "the follower was already here: start it later"); return; } exit.ShareRoom(true, 0f); Next("set Vincent off, alone"); }
        else if (step == 1) { if (exit.Lead != null && exit.Lead.State == VG_LeadState.Arrived) { if (theirs != null) { Finish(false, "the follower came before he arrived: start it later"); return; } Next("he arrived"); } }
        else if (theirs != null && theirs.Walked > exit.VincentWalked - 0.5f && InStep > 5) Finish(true, "the late joiner has him at the street's end too");
    }

    static void LateFollow(CT_ExitTrigger exit, CafeLink theirs)
    {
        if (step == 0) { if (theirs != null && theirs.Walking) Next($"joined late; theirs is {theirs.Walked:F1} m on"); }
        else if (step == 1)
        {
            if (exit.Lead != null && exit.Lead.State == VG_LeadState.Arrived) Next($"Vincent at the street's end {InStep:F1} s after joining");
            else if (InStep > 3) Finish(false, $"3 s after joining he is {exit.VincentWalked:F1} m on");
        }
        else if (InStep > 8) Finish(true, "found him at the street's end");   // stay long enough for the lead to see it
    }

    static void Finish(bool ok, string why)
    {
        Debug.Log($"[CafeRoom] {(lead ? "lead" : "follow")} {(ok ? "PASS" : "FAIL")}: {why}");
        EditorApplication.update -= Tick;
        SceneManager.sceneLoaded -= Choose;
        SessionState.SetBool(KeyRunning, false);
        EditorApplication.isPlaying = false;
        EditorApplication.delayCall += () => EditorApplication.Exit(ok ? 0 : 1);
    }
}
