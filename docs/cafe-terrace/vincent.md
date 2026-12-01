# Meeting Vincent at the café

Charlyne owns the square and its story notes. This local change starts at `418dbc684b34a4857dd0819273aaf26dd24a4ea5` (main, #210). The playable café, its Gallery entry, build-list entry and layout anchors are already on main. #191 is still a draft at `380a29f`; its remaining 42-file diff adds the tree and associated bake, material, export and generated asset changes. The meeting needs only main's scene. Keep the environment work on #191.

## Try the meeting

1. Open this checkout in Unity 6000.3.23f1 with the project's Git LFS assets hydrated (`git lfs pull origin` in an online checkout). In Play Mode start from `Assets/Scenes/Gallery.unity`. Point at Café Terrace at Night, pull the trigger, choose **Enter**. From the Bedroom, finish the mirror portrait, hang the mirror back and choose **Follow Vincent**. Both paths lead to `Assets/CafeTerrace/Scenes/CafeTerrace.unity`.
2. At the little door, look toward the painter beside the easel, left of the street. Approach to about two metres. Check his boots on the cobbles, eye height, hand placement and whether you can still reach the front tables and walk down the street. The shared idle hint appears within four world metres of the actor root. In the desktop rig, click and move the mouse to look, and use WASD to walk.
3. Hold **B** (Quest right controller or desktop keyboard), ask “Why does the yellow awning stand out against the blue sky?”, then release. With the project's Convai Direct configuration, local speech recognition and headset voice available, expect the listening hint, a spoken answer and Vincent's subtitles. Ask “Did you paint this easel?” next. The first answer should contrast the lit terrace with the night sky. The second should identify the artist's easel beside you as a VR addition.
4. In Play Mode choose **Tools → InnerFrame → Cafe Terrace → Check Vincent in Play Mode**. Run it again after **Back to Gallery → Café → Enter**. It checks the active scene's talker, rig, voice source, shared UI, removal of both stand-ins and actual per-question context. This command can run without credentials.
5. On Quest 3, use the Android build profile. Test both entry paths, normal standing eye height, whether the face is visible without an initial search, button-hint reading distance, speech intelligibility and caption timing. Record tester, date, revision/working changes, whether the build was immersive, and what was asked.

## Scene and story ownership

- **Charlyne, meeting.** `CT_Bootstrap.Awake` creates one scene-owned instance of `Resources/VG_Vincent` beside the layout's easel and exposes its `SpeechToProxy` as `CT_Bootstrap.Vincent`. `VincentPose` gives his feet and his facing direction toward the arrival door. His scale uses the layout's world/rig ratio. The prefab supplies the v2 humanoid, BreathingIdle, hand IK, capsule, easel, palette, brush and head-mounted voice. The existing standing performance leans with speech audio. Starry Night's authored Talking clip is seated. The Bedroom mirror behaviour is removed before Start. The café stand-ins PH_Vincent and PH_Easel are hidden in play.
- **Sonya, #218.** `SpeechToProxy.Start` creates the existing caption and installs `VincentObjectTalk` by Unity scene name. Edit `Assets/VanGogh/Resources/VincentNotes/CafeTerrace.json` for the room, aliases and individual details. Name the object aloud as in Starry Night. Text-transcribed Convai questions carry the named notes and, at the start of the conversation, the room. The shared audio-only Convai path cannot attach these notes. The fallback AI proxy receives the room through `SceneContext`. Validate one real B-button conversation and both answers on Quest using the project's existing ignored local key resource.
- **Charlyne, #217.** Reuse `CT_Bootstrap.Vincent.transform` and its child Animator for the follow choice and walk. `CT_ExitTrigger.Reached` marks the street end and `loadScene` defaults off. Use #210's `VG_ExitFlow`, `VG_StoryOrder.NextReady("CafeTerrace")` and the Gallery return for the two choices. This change adds the meeting only.

## What Vincent knows

| Detail | Basis |
| --- | --- |
| Place du Forum in Arles, September 1888; yellow and orange gaslight against the blue sky | Kröller-Müller Museum collection record and curatorial text. |
| Tables and seated figures under the awning, stars above the roofs, cobbles receding down the street | Visible in the original painting, reproduced in the same museum record. Comments about where the eye travels are visual interpretations. |
| The visitor arrives by a small door and meets the painter beside his easel, palette and brush | InnerFrame's Café layout and the shared standing prefab. These describe this visit. |

Source: [Kröller-Müller Museum, *Terrace of a café at night (Place du Forum)*, museum collection on Google Arts & Culture](https://artsandculture.google.com/asset/wd/vAHKM2R5vOqbmg).

## Verification on December 1, 2026

- [V] Unity Editor Play Mode, local working copy of 418dbc6. The Gallery painting's Enter callback loaded the square with one standing Vincent and the easel. The arrival and approach screenshots in `Logs/CT_meeting/` show the textured actor at the left of the street. After a 3.48 m approach, the shared hint displayed “Hold B to ask Vincent”.
- [V] A fixed test sentence played through the local voice source with captions active. The context check resolved the awning and sky notes and identified the easel as a VR addition. Returning to the Gallery destroyed the first actor. Loading the Café through the Bedroom story destination callback created one actor again.
- [I] A live microphone question through Convai, the player-operated Bedroom exit sequence and this Café meeting on Quest 3 still need separate checks. The local CI run reported PASS with zero commits ahead of main.
