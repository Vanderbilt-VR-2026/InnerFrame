using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>Regression for lazy Ask Vincent creation under an inactive world canvas.
/// Production UI art/settings, fixture anchors and a manual Editor clock; no voice, input or headset claim.</summary>
public static class CaptionFrameChecks
{
    const string SubtitleKey = "InnerFrame.PlayerMenu.Subtitles";
    static readonly List<string> notes = new List<string>();

    public static void RunBatch()
    {
        var args = Environment.GetCommandLineArgs();
        string Value(string key, string fallback) { int i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback; }
        EditorApplication.Exit(Run(Value("-captionPhase", "regression"), Value("-captionOut", "Logs/CaptionFrame")) == 0 ? 0 : 1);
    }

    public static int Run(string phase, string directory)
    {
        notes.Clear();
        notes.Add("INFO " + phase + ": isolated production presenter tests; no full-scene, native-input, audio or headset acceptance.");
        var original = SceneManager.GetActiveScene();
        Scene fixture = default;
        bool replacedEmptyStartup = false;
        bool subtitles = PlayerMenuPreferences.Subtitles, hadKey = PlayerPrefs.HasKey(SubtitleKey);
        int savedValue = PlayerPrefs.GetInt(SubtitleKey, 1);
        try
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Requires Edit Mode.");
            if (PlayerMenu.ModalOpen || SceneFader.IsFading || PaintingArrivalTitle.Visible)
                throw new InvalidOperationException("Requires no menu, transition or arrival overlay.");
            // Unity refuses additive creation beside an untitled startup scene, even
            // when that scene is empty and clean. Replace only that safe empty case;
            // never discard an unsaved scene containing objects or other edits.
            bool untitled = Enumerable.Range(0, SceneManager.sceneCount)
                .Any(i => string.IsNullOrEmpty(SceneManager.GetSceneAt(i).path));
            if (untitled)
            {
                bool emptyStartup = SceneManager.sceneCount == 1 && original.IsValid()
                    && !original.isDirty && original.rootCount == 0;
                if (!emptyStartup) throw new InvalidOperationException("Save the nonempty/edited untitled scene before running this fixture.");
                replacedEmptyStartup = true;
            }
            fixture = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,
                replacedEmptyStartup ? NewSceneMode.Single : NewSceneMode.Additive);
            SceneManager.SetActiveScene(fixture);
            PlayerMenuPreferences.Subtitles = true;
            var source = Resources.Load<VanGoghCaption>("VG_Caption");
            if (source == null || source.dialogue == null) throw new InvalidOperationException("Missing shared Vincent caption prefab.");
            var starry = AssetDatabase.LoadAssetAtPath<VG_DialogueSettings>("Assets/VanGogh/Prefabs/VG_Dialogue_StarryNight.asset");
            // Bedroom and Cafe's VanGoghCaption use the prefab settings; Starry overrides them.
            foreach (var sample in new[] {
                (name: "Bedroom", style: source.dialogue.settings, anchor: new Vector3(0f, 1.75f, 1.6f)),
                (name: "StarryNight", style: starry, anchor: new Vector3(.3f, 1.6f, 1.8f)),
                (name: "CafeTerrace", style: source.dialogue.settings, anchor: new Vector3(-.3f, 1.7f, 2f)) })
            {
                try { Scenario(source.dialogue, sample.name, sample.style, sample.anchor); }
                catch (Exception error) { Check(false, sample.name + ": " + error); }
            }
        }
        catch (Exception error) { Check(false, error.ToString()); }
        finally
        {
            PlayerMenuPreferences.Subtitles = subtitles;
            if (hadKey) PlayerPrefs.SetInt(SubtitleKey, savedValue); else PlayerPrefs.DeleteKey(SubtitleKey);
            if (replacedEmptyStartup) EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            else if (fixture.IsValid() && fixture.isLoaded) EditorSceneManager.CloseScene(fixture, true);
            if (original.IsValid() && original.isLoaded) SceneManager.SetActiveScene(original);
        }
        int failures = notes.Count(line => line.StartsWith("FAIL ", StringComparison.Ordinal));
        int passes = notes.Count(line => line.StartsWith("PASS ", StringComparison.Ordinal));
        notes.Add($"RESULT: {passes} passed, {failures} failed.");
        string output = Path.GetFullPath(Path.Combine(directory, phase));
        Directory.CreateDirectory(output);
        File.WriteAllLines(Path.Combine(output, "checks.txt"), notes);
        Debug.Log($"[CaptionFrameChecks] {passes} passed, {failures} failed; {output}");
        return failures;
    }

    static void Scenario(VG_DialogueUI source, string name, VG_DialogueSettings style, Vector3 at)
    {
        if (style == null) throw new InvalidOperationException("Missing production settings.");
        notes.Add("INFO " + name + " settings=" + AssetDatabase.GetAssetPath(style));
        var owner = new GameObject(name + " caption fixture");
        var eye = new GameObject("Fixture eye").AddComponent<Camera>();
        eye.transform.SetParent(owner.transform, false); eye.transform.position = new Vector3(0f, 1.6f, 0f);
        var actor = new GameObject("Fixture speaker");
        actor.transform.SetParent(owner.transform, false); actor.transform.position = at;
        var talker = actor.AddComponent<SpeechToProxy>(); // Start is never called in Edit Mode.
        var view = Object.Instantiate(source, owner.transform);
        view.settings = style; view.autoStep = false; view.RespectSubtitlePreference = true;
        view.BindSpeaker(actor.transform, .08f); view.Head = eye.transform;
        eye.transform.LookAt(actor.transform.position);
        Canvas canvas = null;
        try
        {
            view.Clear(); view.SetHint(null, null); view.Step(.3f);
            canvas = view.DisplayCanvas;
            Check(!canvas.gameObject.activeInHierarchy && Boxes(view).Length == 1,
                name + ": empty Step hides the canvas before the first Ask prompt exists");
            var spoken = Boxes(view).Single();
            var interaction = spoken.transform.Find("Panel").GetComponent<VG_PanelInteraction>();
            Check(interaction != null && !interaction.NativeGrip, name + ": #259 overhead NativeGrip remains false");
            view.AskVincent = talker; talker.dialogueUI = view;
            Exception creationError = null;
            try { view.Step(.05f); } catch (Exception error) { creationError = error; }
            Check(creationError == null, name + ": first Ask builds beneath the INACTIVE canvas without exception"
                + (creationError == null ? "" : " — " + creationError));
            Complete(view, name + ": first creation");
            if (creationError != null) return; // Old Picture leaves a partial Box/Panel here.
            var ask = Boxes(view).Single(box => box.name == "Ask Vincent");
            Check(canvas.gameObject.activeInHierarchy && ShortcutVisible(ask), name + ": first Ask prompt has visible shortcut text");
            var ids = Boxes(view).Select(box => box.GetInstanceID()).OrderBy(id => id).ToArray();
            for (int cycle = 0; cycle < 3; cycle++)
            {
                eye.transform.rotation *= Quaternion.Euler(0f, 180f, 0f); view.Step(.3f);
                Check(!canvas.gameObject.activeInHierarchy && !ask.gameObject.activeSelf, name + ": turn away hides canvas, cycle " + cycle);
                eye.transform.LookAt(actor.transform.position); view.Step(.3f);
                Check(canvas.gameObject.activeInHierarchy && ShortcutVisible(ask) && SameBoxes(view, ids),
                    name + ": return reuses complete prompt without extra frame, cycle " + cycle);
            }
            foreach (string text in new[] { "Look at the light.", "There. A night without black: only blue, and violet, and green." })
            {
                view.Say("Vincent", text, null); view.Step(.3f);
                Check(view.SpokenWordsVisible && !ask.gameObject.activeSelf
                    && spoken.Labels.Any(label => label.color.a > .01f && !string.IsNullOrWhiteSpace(label.text)),
                    name + ": narration displays actual words and hides Ask");
                view.EndSpeech(); for (int frame = 0; frame < 60; frame++) view.Step(.05f);
                Check(!view.SpokenWordsVisible && !view.IsSpeaking && ShortcutVisible(ask) && SameBoxes(view, ids),
                    name + ": speech ends and returns to one complete idle prompt");
            }
            view.SetHint("Interaction", "Hold the frame up to look through it."); view.Step(.3f);
            Check(view.HintVisible && SameBoxes(view, ids), name + ": interaction hint creates no extra dialogue box");
            view.SetHint(null, null); view.Clear(); view.Step(.3f);
            Complete(view, name + ": final structure");
            Check(interaction.CloseButton != null && !interaction.NativeGrip, name + ": close control and no-native-Grip policy remain intact");
        }
        finally
        {
            talker.dialogueUI = null;
            Object.DestroyImmediate(owner);
            if (canvas != null) Object.DestroyImmediate(canvas.gameObject);
        }
    }

    static VG_DialogueBox[] Boxes(VG_DialogueUI view) => view.LayoutRoot.GetComponentsInChildren<VG_DialogueBox>(true);
    static bool SameBoxes(VG_DialogueUI view, int[] ids) => Boxes(view).Select(box => box.GetInstanceID()).OrderBy(id => id).SequenceEqual(ids);
    static bool ShortcutVisible(VG_DialogueBox ask)
    {
        var shortcut = ask.transform.Find("Panel/Ask shortcut");
        return ask.gameObject.activeInHierarchy && shortcut != null && shortcut.gameObject.activeInHierarchy
            && shortcut.GetComponentsInChildren<Text>().Any(label => label.color.a > .01f && label.text.Contains("ask Vincent"));
    }
    static void Complete(VG_DialogueUI view, string state)
    {
        var boxes = Boxes(view);
        Check(boxes.Length == 2 && boxes.Count(box => box.name == "DialogueBox") == 1 && boxes.Count(box => box.name == "Ask Vincent") == 1,
            state + ": exactly spoken and Ask boxes; no orphan frame");
        Check(boxes.All(box => box.Labels.All(label => label != null) && box.transform.Find("Panel/More") != null),
            state + ": every box completed its labels and paging hierarchy");
        foreach (var box in boxes) notes.Add("INFO " + state + " box=" + box.name + " active=" + box.gameObject.activeInHierarchy
            + " labels=" + box.Labels.Count(label => label != null));
    }
    static void Check(bool ok, string text) => notes.Add((ok ? "PASS " : "FAIL ") + text);
}
