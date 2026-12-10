# Choosing a Gallery visit

The first time you arrive in the Gallery, **Choose Your Experience** opens after the fade. Point at a mode and pull either trigger, or click it in the Editor. The choice takes effect immediately and the panel closes. There is no extra Begin step.

- **Follow Vincent** starts with a gold trail to Vincent’s self-portrait. Stand within 1.95 m and look at him for 1.5 seconds. If you speak with him, the trail waits for his reply to finish. No microphone is needed. Gold then leads to The Bedroom. Follow it to the painting, point at the painting, pull the trigger and choose **Enter**. To go there directly, open **Menu → My Visit → Enter now**.
- **Explore Freely** hides the trail. Choose any available painting and use its usual **Enter** button. You can still talk to Vincent and complete activities.

Before you choose, pressing the left controller’s Menu button (M in the Editor) brings the panel back in front of you. Painting controls wait for your selection. The Gallery has no wooden welcome stand or stand colliders. The panel uses the [player menu](../menu/README.md) artwork, font and controller input.

## Returning to the Gallery

Your mode and progress stay local to your play session. Returning from a painting keeps your choice and skips the popup. In the Gallery, open **Menu → My Visit → Change mode** to switch, or select **×** to keep your current choice. Open **Menu → Controls → Open controller guide** for the [controller diagram](../controls/README.md).

**My Visit** lists the stops and your progress. The portrait is an optional introduction once per session. Entering The Bedroom directly also skips it. After that, the gold trail follows the first unfinished, available stop in `VG_StoryOrder`. It pauses while a menu or an artwork card is open. A stop counts only when its activity is complete.

| Stop | Completes when | Where |
|---|---|---|
| The Bedroom | its exit flow's Over | `VG_BedroomExit` via `VG_ExitFlow` |
| Café Terrace | "Finish visiting the café" (#228) | `CT_ExitTrigger` via `VG_ExitFlow` |
| The Starry Night | `SN_State.Done` | `SN_Exit` via `VG_ExitFlow` |
| Almond Studio | the tree is painted (`AS_State.Done`) | `AS_Game.Enter` (2026-12-03) |

The fourth entrance is **Window in the Studio**, beside the frame where **Almond Blossom** appears. Leaving Almond Studio early can reveal the painting without completing the activity. After you finish all four activities, **My Visit** shows your souvenir in completion order. The painting preview waits for the Gallery reveal.

## Check the current experience

1. Open `Assets/Scenes/Gallery.unity` in a fresh Play session. Check that one mode panel appears after the fade. Move your head and press Menu to bring it back.
2. Choose **Follow Vincent**. Check that the trail leads first to the portrait, then to The Bedroom. Confirm progress stays at 0/4 and that you remain in the Gallery until you select **Enter** or **Enter now**.
3. Return before completing the activity. Check that the popup stays closed and the same stop remains next. Finish the activity, return and check that the trail advances.
4. Switch to **Explore Freely** in **My Visit**. Check that the trail disappears and the paintings still respond. Reopen the picker and press **×** to keep this choice.
5. Verify that the guide opens from Controls, its **×** returns to Controls, and closing Menu restores scene input.

**InnerFrame → Menu → Check controller Menu input in Gallery** exercises simulated input in the Editor. Check placement, controller reach and route visibility separately on Quest.

## Capture the current build

In Unity 6000.3.23f1 open **InnerFrame → Gallery Welcome → Capture Gallery and Vincent** in Edit Mode. This starts a new Play session in Gallery. The check uses the active camera and the real menu, dispatches simulated pointer events to the first raycast hit, and enters Painted Bedroom through **My Visit**. It supplies fixed lines to the Gallery portrait and to the animated character in the Bedroom. The camera is aimed for inspection, and the Bedroom greeting script pauses during its caption check. This test does not use a microphone, live AI replies, headset input or a multiplayer session.

The check writes 1920 × 1200 camera views of both trail legs, the menu and dialogue and its results in a fresh folder under `Logs/GalleryWelcome`. It reports failure for a missing capture, a failed assertion, a runtime exception or a logged Unity error during the check. The command line entry point `GalleryWelcomeChecks.RunModePreviewBatch` uses `IF_GOLD_OUT` for that same check. The other menu items are separate suites.

## Historical test records for the retired sign

The following checks and recordings covered earlier builds with the physical sign. They do not verify the current popup. The original model and its source remain in the repository for asset history.

### Quest feedback, 2026-11-21

The user reported an oversized board, buttons/text floating in front of it, and unsuccessful button clicks. Source inspection identified the previous UI plane at z=-0.14 m while the actual inset is approximately z=-0.0208 m: roughly 12 cm of separation. The previous entrance placement was about 2.4 m from Spawn_Point, beyond the Gallery's existing 2 m controller rays. The compact runtime placement addresses these two concrete causes without editing Cici's Gallery scene or increasing global controller reach.

The earlier 34-check suite uses a custom `IUIInteractor` with rays extended to each target, so it did not cover this arrival-distance failure. **InnerFrame > Gallery Welcome > Test native controller from arrival** (`GalleryWelcomeChecks.RunNativeBatch`) now drives the real scene's NearFarInteractor and Trigger binding using simulated tracked devices, keeps the rig at Spawn_Point, and checks both mode choices and the independent Controls overview. It also measures the paint gap against a temporary collider made from the imported frame mesh and captures front/oblique views. This remains an Editor simulation; the revised sign requires Quest acceptance.

Native controller reproduction also exposed a shared click-routing bug: the parent `VG_PanelInteraction` advertised a zero-threshold drag handler even when a child Button owned the press, or when the sign could not move. Slight hand movement made XRI cancel the button click as a parent drag. The shared handler now leaves child-button presses alone and never claims a drag on a fixed sign. Native checks include 6 mm of aim drift within the same button. The separate `RunNativeDialogueBatch` regression uses Starry's real L01/L02 caption after approaching Vincent, before opening Menu; it checks the close cross and the outer part of its 55 mm hit area through the original NearFar Trigger binding.

Unity 6000.3.23f1 graphical Play Mode on the isolated test clone passed **20/20** native Gallery checks: imported width 0.850 m, both painted controls 0.55 mm above the actual wood mesh, Controls hit at 1.69 m, Experience Mode at 1.64 m, independent overview/close and both mode selections. Front and oblique camera captures were visually inspected. The separate shared-close regression reproduced **6 passes / 2 failures** with the published runtime (actual Trigger performed, parent `Panel` began dragging), then passed **8/8** with the fix (actual `pointerClick: Dismiss`, no stolen drag). Both runs verified visible captions before attempting input. These are simulated tracked-device tests, not new Quest acceptance. Evidence is in the parent workspace's `deliverables/quest-feedback-2026-11-21/native-ui` folder; no scene or prefab was changed.

The additional `GalleryWelcomeChecks.RunNativeMenuFlowBatch` passed **29/29** in graphical Play Mode with the latest caption, Menu and guide changes. It operates the native left Menu binding and right NearFar Trigger, including 6 mm hand drift: guide × returns to Controls, Menu × clears the entire modal stack, subtitles become visible again, and Menu-button back/close does not retain a hidden guide. It also places a draggable caption explicitly across the right-hand lantern ray (Trigger correctly blocked), then beside it with the left native pointer on the caption and the right pointer on the lantern (the actual lantern dims). `SN_Game` now distinguishes a global open/closing modal from UI under only one hand; this does not permit that hand to click through a caption. The report and two inspected camera captures are `native-menu-flow-checks.txt`, `native-menu-controller-guide.png` and `native-controls-return-menu.png` in the same evidence folder. An unrelated Unity Editor Search startup-indexing exception was logged; the Play test itself finished normally with exit code 0. Quest acceptance is still separate.

### Verified 2026-11-18

Unity 6000.3.23f1 `GalleryWelcomeChecks.RunAllBatch` completed with exit code 0 after importing the approved gold-rim buttons. Actual Gallery Play Mode: **34 passed, 0 failed** using native simulated XRI input. Editor regressions: Controls 139/0, world panels 45/0, player menu 117/0, transitions 44/0, Vincent lead 15/0. Home, mode and independent overview screenshots were visually inspected for complete lettering, painted gold borders and a visible close control. Button mipmaps, sliced borders, alpha, reference integrity and LFS attributes checked.

One pre-existing transition test incorrectly assumed it was not starting in Gallery; its interruption now chooses a genuinely different scene. Production transition behavior was unchanged. No Quest build, fresh-checkout validation, live voice-service or multiplayer test is included. No commit or push was performed for this sign change.

### Recorded walkthrough, 2026-11-19

**InnerFrame > Gallery Welcome > Record tested walkthrough** runs the same native XRI checks with visible diagnostic pointing, readable pauses and smooth simulated head motion. It captures actual camera frames under `Logs/GalleryWelcome/Recording-<UTC timestamp>` with step subtitles, frame provenance and results. It neither saves scenes nor substitutes a mock UI. The recording is silent, fixed-step 24 fps, and must not be treated as Quest input, live voice, multiplayer or performance evidence.

The recorded run passed **34/34** checks and produced **1,339 frames (55.79 seconds)**. The exported video has English step labels and a permanent Unity/simulated-controller label. Capture cleanup also restores rendering/timing state and clears pending flags after cancellation or write errors; the subsequent ordinary Play Mode regression passed 34/34. The MP4 and result text are in the parent workspace's `test-videos/gallery-welcome-2026-11-19` folder, outside the repository.
