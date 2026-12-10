using System;
using System.Linq;
using System.Reflection;
using InnerFrame.AlmondStudio;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Two-player check of the shared Almond Studio (AlmondLink): run it in two copies of the project at once (two Editors on
/// one machine, same Photon room, InnerFrame_AlmondStudio). Both open the studio and wait for each other.
///   ALMOND_ROLE=lead   plays the story: takes Theo's letter, puts it away, opens the window, takes the brush (as the
///                      Editor's G does), moves it, opens some blossoms with it, and blooms the tree. Passes if its own
///                      story got to Done and the other player's link re-sends Done (the round trip).
///   ALMOND_ROLE=follow only puts its own letter away, once the lead has closed theirs and opened the window (its own
///                      must still be up). Passes if its story went through ReadLetter, TakeBrush, Paint, Done, its brush followed the lead's (moved off the sill, can't be taken), he didn't tell it to paint, the
///                      other player's hand stayed on the brush while they walked, at least one blossom opened on it before Done, and the brush went back to the sill when let go.
/// With ALMOND_CASE=leave in both, the lead instead goes back to the Gallery while painting. The follower passes if its
/// tree doesn't bloom, its story stays at Paint, and the brush is back on the sill, free to take.
/// Each logs "[AlmondRoom] ..." lines. Command line: -executeMethod AlmondRoomTest.RunFromCommandLine (exit 0 = passed).
/// </summary>
public static class AlmondRoomTest
{
    const string ScenePath = "Assets/AlmondStudio/Scenes/AlmondStudio.unity";
    const string KeyRunning = "AlmondRoomTest.running";
    const double Timeout = 150;

    static int step;
    static double stepStarted, started;
    static bool lead, leaveCase, left;
    static double toldSince;
    static double leftAt, blossomsSeenAt;
    static int paintedWas;
    // the follower's observations
    static AS_State lastState;
    static string statesSeen;
    static bool keptReading, followed, blossomsBeforeDone, returned, roundTrip;
    static int blossomsAtPaint;
    static float maxBrushOff, handOff;
    static int handFrames;
    static float topSpeed;
    static Vector3 brushWas;
    static Vector3 home;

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
        lead = Environment.GetEnvironmentVariable("ALMOND_ROLE") == "lead";
        leaveCase = Environment.GetEnvironmentVariable("ALMOND_CASE") == "leave";
        left = false; toldSince = -1;
        paintedWas = PlayerPrefs.GetInt(PaintingNames.AlmondPaintedPref, 0);   // leaving the studio sets it; put back at the end
        handOff = topSpeed = 0f; handFrames = 0;
        step = 0; stepStarted = started = EditorApplication.timeSinceStartup;
        statesSeen = ""; keptReading = followed = blossomsBeforeDone = returned = roundTrip = false; maxBrushOff = 0f; blossomsAtPaint = 0;
        lastState = (AS_State)(-1);
        EditorApplication.update -= Tick; EditorApplication.update += Tick;
    }

    static double InStep => EditorApplication.timeSinceStartup - stepStarted;
    static void Next() { step++; stepStarted = EditorApplication.timeSinceStartup; }
    static void Log(string s) => Debug.Log("[AlmondRoom] " + (lead ? "lead: " : "follow: ") + s);

    static void Tick()
    {
        if (!EditorApplication.isPlaying) return;
        if (EditorApplication.timeSinceStartup - started > Timeout) { Finish(false, $"timed out at step {step}; states seen: {statesSeen}; {Situation()}"); return; }
        if (lead && leaveCase && step > 5 && UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == PaintingNames.Gallery)
        { Finish(true, "back in the Gallery"); return; }
        var runner = NetworkSession.Instance != null ? NetworkSession.Instance.Runner : null;
        if (runner == null || !runner.IsRunning) return;
        var boot = UnityEngine.Object.FindAnyObjectByType<AS_Bootstrap>();
        var game = boot != null ? boot.Game : null;
        if (game == null || !game.Started) return;
        var links = UnityEngine.Object.FindObjectsByType<AlmondLink>(FindObjectsSortMode.None).Where(l => l.Object != null && l.Object.IsValid).ToArray();

        if (step == 0)   // both in, both links spawned, a moment to settle
        {
            if (links.Length < 2) { stepStarted = EditorApplication.timeSinceStartup; return; }
            if (InStep < 3) return;
            home = game.brush.transform.position;
            Log($"both in the room ({links.Length} links), state {game.State}, {game.blossoms?.Count ?? 0} blossoms");
            Next();
            return;
        }
        if (lead) { if (!(leaveCase && step > 6)) LeadStep(game, links); }
        else if (leaveCase && links.Length < 2 && followed) CheckLeft(game);
        else FollowStep(game);
    }

    // what the room looks like from here, for a timeout
    static string Situation()
    {
        var runner = NetworkSession.Instance != null ? NetworkSession.Instance.Runner : null;
        var boot = UnityEngine.Object.FindAnyObjectByType<AS_Bootstrap>();
        var links = UnityEngine.Object.FindObjectsByType<AlmondLink>(FindObjectsSortMode.None);
        return $"runner {(runner == null ? "none" : runner.IsRunning ? "running" : "stopped")}, {(runner != null && runner.IsRunning ? runner.ActivePlayers.Count() : 0)} players, " +
               $"studio {(boot == null || boot.Game == null ? "none" : boot.Game.Started ? "started" : "not started")}, links: " +
               string.Join(", ", links.Select(l => $"{l.name} ({(l.Object != null && l.Object.IsValid ? "valid" : "not valid")})"));
    }

    static void LeadStep(AS_Game game, AlmondLink[] links)
    {
        var cam = Camera.main;
        switch (step)
        {
            case 1:
                game.TakeLetter();
                Log("took the letter"); Next(); break;
            case 2:
                if (InStep < 4) return;
                if (game.State != AS_State.ReadLetter) { Finish(false, $"after taking the letter the state is {game.State}"); return; }
                // put it away (the trigger, in a headset)
                typeof(AS_Game).GetMethod("Enter", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(game, new object[] { AS_State.Invite });
                Log("put the letter away"); Next(); break;
            case 3:
                if (InStep < 4) return;
                game.window.Open();
                Log("opened the window"); Next(); break;
            case 4:
                if (InStep < 3) return;
                if (game.State != AS_State.TakeBrush) { Finish(false, $"after the window the state is {game.State}"); return; }
                // take the brush as the Editor's G does: held in front of the camera
                game.BrushHeldInEditor = true;
                game.brush.transform.SetParent(cam.transform, false);
                game.brush.transform.localPosition = new Vector3(0.2f, -0.4f, 0.35f);   // where a hand can have it
                // the avatar's right hand goes with it, as it does with a controller
                var me = links.First(l => l.HasStateAuthority).GetComponent<NetworkPlayer>();
                typeof(NetworkPlayer).GetField("srcRight", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(me, game.brush.transform);
                game.brush.transform.localRotation = Quaternion.identity;
                Log("took the brush"); Next(); break;
            case 5:   // move it about for 3 s, then open blossoms toward the tree
                cam.transform.root.Rotate(0f, 40f * Time.deltaTime, 0f);
                // walking (past the desktop rig, whose own walk keeps to the floor): an arm that holds nothing swings
                var walker = cam.transform.root;
                if (walker.TryGetComponent<CharacterController>(out var cc)) cc.enabled = false;
                if (walker.TryGetComponent<DesktopTestRig>(out var desk)) desk.enabled = false;
                walker.position += Vector3.right * (Mathf.Sign(Mathf.Cos((float)InStep * 2.1f)) * 0.8f * Time.unscaledDeltaTime);
                if (InStep < 3) return;
                if (game.State != AS_State.Paint) { Finish(false, $"holding the brush, the state is {game.State}"); return; }
                // a wide beam from the camera to the tree's crown: some buds, not enough to finish (blossomFinish)
                var tree = UnityEngine.Object.FindAnyObjectByType<AS_TripoTree>();
                var crown = tree != null ? tree.transform.position + Vector3.up * 3f : game.window.transform.position;
                int opened = game.blossoms != null ? game.blossoms.Paint(new Ray(cam.transform.position, (crown - cam.transform.position).normalized), 6f, 0.4f) : 0;
                Log($"opened {opened} of {game.blossoms?.Count ?? 0} blossoms with the brush (fraction {game.blossoms?.Fraction ?? 0f:F2})"); Next(); break;
            case 6:
                if (InStep < 4) return;
                if (game.State != AS_State.Paint) { Finish(false, $"after a few blossoms the state is {game.State}"); return; }
                if (game.blossoms != null && game.blossoms.Opened == 0) { Finish(false, "the test's beam opened no blossoms (aim it at the tree)"); return; }
                if (leaveCase)
                {
                    Log("going back to the Gallery early");
                    SceneFader.Instance.FadeToScene(PaintingNames.Gallery, 1f);
                    Next(); return;
                }
                game.FinishNextBranch();
                Log($"bloomed the tree: state {game.State}"); Next(); break;
            case 7:
                if (InStep < 3) return;
                var other = links.FirstOrDefault(l => !l.HasStateAuthority);
                roundTrip = other != null && other.Done;   // checked now: the other copy leaves once the brush is back
                Log($"the other player re-sends Done: {roundTrip}");
                // let go: back to the sill (AS_Bootstrap.ReturnBrush on its G)
                game.BrushHeldInEditor = false;
                game.brush.transform.SetParent(game.transform, true);
                game.brush.transform.position = home;
                Log("put the brush down"); Next(); break;
            case 8:
                if (InStep < 2) return;
                Finish(game.State == AS_State.Done && roundTrip, $"state {game.State}, the other player re-sends Done: {roundTrip}");
                break;
        }
    }

    // While they walk with the brush: how far the other player's nearer wrist is from it, as we see them.
    static void CheckHand(AS_Game game)
    {
        var at = game.brush.transform.position;
        float speed = Time.deltaTime > 0f ? (at - brushWas).magnitude / Time.deltaTime : 0f;
        brushWas = at;
        if (game.BrushFollowing && speed < 10f) topSpeed = Mathf.Max(topSpeed, speed);
        if (!game.BrushFollowing || speed < 0.4f || speed > 3f) return;
        foreach (var rig in UnityEngine.Object.FindObjectsByType<PlayerAvatarRig>(FindObjectsSortMode.None))
        {
            var a = rig.GetComponent<Animator>();
            if (a == null || !rig.enabled || !a.enabled || !a.isHuman) continue;   // ours, hidden
            a.cullingMode = AnimatorCullingMode.AlwaysAnimate;   // no camera need see them here
            float d = Mathf.Min(Vector3.Distance(at, a.GetBoneTransform(HumanBodyBones.LeftHand).position), Vector3.Distance(at, a.GetBoneTransform(HumanBodyBones.RightHand).position));
            handOff += d; handFrames++;
        }
    }

    static bool BeingTold(AS_Game game)
    {
        object Get(string field) => typeof(AS_Game).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game);
        string line = game.layout.lineSweep;
        return (string)Get("lineNow") == line || ((bool)Get("lineLoading") && (string)Get("lineComing") == line)
               || ((System.Collections.Generic.List<string>)Get("lineQueue")).Contains(line);
    }

    static void FollowStep(AS_Game game)
    {
        if (game.State != lastState) { lastState = game.State; statesSeen += (statesSeen.Length > 0 ? " > " : "") + game.State; Log($"state {game.State}"); }
        // the lead has put their letter away and opened the window: ours stays up until we put it away
        if (game.State == AS_State.ReadLetter && game.window.IsOpen && !keptReading)
        {
            keptReading = true;
            Log("still reading after the other player closed theirs and opened the window; closing ours");
            game.CloseLetter();
        }
        if (game.BrushFollowing)
        {
            if (!followed) Log("the brush follows the other player's");
            followed = true;
            maxBrushOff = Mathf.Max(maxBrushOff, Vector3.Distance(game.brush.transform.position, home));
            // Vincent tells whoever has the brush how to paint, not us (a moment's grace: he stops when the pose arrives)
            if (!BeingTold(game)) toldSince = -1;
            else if (toldSince < 0) toldSince = EditorApplication.timeSinceStartup;
            else if (EditorApplication.timeSinceStartup - toldSince > 0.5) { Finish(false, "Vincent tells this player to paint while the other one has the brush"); return; }
            if (game.brush.enabled) { Finish(false, "the brush can be taken while the other player holds it"); return; }
        }
        CheckHand(game);
        // the lead's few buds, while the story is still at Paint (not the final wave, which opens them all)
        if (game.State == AS_State.Paint && game.blossoms != null && game.blossoms.Opened > 0 && game.blossoms.Fraction < game.layout.blossomFinish && !blossomsBeforeDone)
        {
            blossomsBeforeDone = true;
            blossomsAtPaint = game.blossoms.Opened;
            blossomsSeenAt = EditorApplication.timeSinceStartup;
            Log($"blossoms opened by the other player's brush: {blossomsAtPaint}");
        }
        // they open within about 0.1 s of each other: the count to compare with (CheckLeft) is the one a second later
        if (blossomsBeforeDone && EditorApplication.timeSinceStartup - blossomsSeenAt < 1) blossomsAtPaint = game.blossoms.Opened;
        if (followed && !game.BrushFollowing && game.brush.enabled && Vector3.Distance(game.brush.transform.position, home) < 0.01f && !returned)
        {
            returned = true;
            Log("the brush went back to the sill");
        }
        if (game.State == AS_State.Done && returned && InStep > 2)
        {
            bool order = statesSeen.Contains("ReadLetter > TakeBrush > Paint > Done");
            bool inHand = handFrames > 20 && handOff / handFrames < 0.2f;   // 0.07 m with the hand on it, 0.30 m with the arm swinging (9 Dec)
            Finish(order && inHand && keptReading && followed && maxBrushOff > 0.3f && blossomsBeforeDone,
                   $"states {statesSeen}; kept reading {keptReading}; their hand {(handFrames > 0 ? handOff / handFrames : -1f):F2} m from the brush while they walked ({handFrames} frames, the brush at {topSpeed:F1} m/s at most); brush followed {followed} (up to {maxBrushOff:F2} m off the sill); blossoms before Done {blossomsBeforeDone}; returned {returned}");
        }
    }

    // The lead has left early: nothing of their last look at the window may have reached us.
    static void CheckLeft(AS_Game game)
    {
        if (!left) { left = true; leftAt = EditorApplication.timeSinceStartup; return; }
        if (EditorApplication.timeSinceStartup - leftAt < 3) return;
        float fraction = game.blossoms.Fraction, off = Vector3.Distance(game.brush.transform.position, home);
        Finish(game.State == AS_State.Paint && blossomsBeforeDone && game.blossoms.Opened == blossomsAtPaint && !game.BrushFollowing && game.brush.enabled && off < 0.01f,
               $"the lead left; state {game.State}, {game.blossoms.Opened} blossoms open (were {blossomsAtPaint}, fraction {fraction:F2}), brush following {game.BrushFollowing}, can be taken {game.brush.enabled}, {off:F2} m off the sill");
    }

    static void Finish(bool ok, string why)
    {
        Debug.Log($"[AlmondRoom] {(lead ? "lead" : "follow")} {(ok ? "PASS" : "FAIL")}: {why}");
        PlayerPrefs.SetInt(PaintingNames.AlmondPaintedPref, paintedWas);
        PlayerPrefs.Save();
        EditorApplication.update -= Tick;
        SessionState.SetBool(KeyRunning, false);
        EditorApplication.isPlaying = false;
        EditorApplication.delayCall += () => EditorApplication.Exit(ok ? 0 : 1);
    }
}
