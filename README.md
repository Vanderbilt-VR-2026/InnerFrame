# InnerFrame

*A multiplayer virtual reality museum for exploring Van Gogh's paintings through embodied interaction and dialogue with the artist.*

Charlyne Dong, Cici Luo, Rowling Lin, Sonya Vu, Serena Deng · Vanderbilt University · *CS 4249 / CSET-CMA 3257: Virtual Reality Design*, Fall 2026

**Sprint 5:** [demo video](https://drive.google.com/file/d/1CELYmFaPB7X2_2P5S4OFkyQ1tLrjmVX5/view?usp=sharing) · [Quest APK](https://drive.google.com/file/d/1S98eYBxO_vG6xy77fBMacIrJJMydqjTR/view?usp=sharing) (access on request) · [board](https://github.com/orgs/Vanderbilt-VR-2026/projects/12) · [what has run where](#status-what-has-run-where) · [getting started](#getting-started) · [building for Quest 3](#building-for-quest-3)

## What InnerFrame is

Van Gogh chose where the viewer stands. InnerFrame lets visitors move beyond that viewpoint: they enter four of his paintings and meet Vincent at work, in a shared VR museum for Meta Quest 3.

Visitors discover a painting's purpose by helping to make it. In the last chapter, Theo's letter brings the news that his son has been born and named Vincent, and brushing the almond tree outside the window into bloom becomes the painting Vincent makes for the baby's room.

Each painting is rebuilt as a 3D scene you can walk into. Unity tracks what visitors hold and where they point, and uses those cues to move the story on and, through Convai, to ground Vincent's replies.

## The journey

What a visitor does on `main` today:

1. **Enter the museum.** The app starts in the Entrance. Press **Begin**.
2. **Choose your character.** Pick the **Boy** or the **Girl**; other players see you as that body in every scene. Then choose **New Room** (it shows a four-digit code) or **Join Room** (type a code). These screens exist, but rooms are currently per scene: everyone in the same scene joins the same Photon room, `InnerFrame_<SceneName>`, whatever code they chose. A room holds at most 8 players. There is no offline single-player path: whenever a scene with an XR rig loads, `NetworkSession` joins that scene's room and retries every 3 s until it is in. Players in a room talk to each other by holding **X**.
3. **Choose your route.** In the Gallery, a sign asks how you would like to explore: **Explore Freely** (any painting, in any order) or **Follow Vincent** (four chapters in order: *The Bedroom*, *Café Terrace at Night*, *The Starry Night*, then Almond Studio). The choice is per headset. In the Gallery itself, Vincent answers from his 1887 self-portrait by the door: hold **B** to ask him something.
4. **Step into a painting.** Point at a painting and pull the trigger: a small menu opens beside it (**Enter**, **Back**). Almond Studio is entered through *Window in the Studio*. In every painting, hold **B** to ask Vincent about what you see; what each painting asks of you is [below](#the-four-paintings). In Follow Vincent mode, each of the first three paintings ends by offering to follow him into the next; Almond Studio ends with the film.
5. **Return to the Gallery.** The *Almond Blossom* frame beside *Window in the Studio* stays a blank canvas until you have painted it in the studio; then the painting is there. A 59.5-second film of Vincent's life plays by itself at the end of Almond Studio in Follow Vincent mode, and a **Watch Vincent's story** plaque in the Gallery plays it again once *Almond Blossom* is revealed. Both are per headset.

**Controls (Quest):** left stick moves; right stick turns in 20° snaps (#232) and, pushed forward, teleports where that is allowed; trigger selects; grip picks up; **B** asks Vincent; **X** talks to the other players; left **Menu** opens the player menu. The full guide is in [docs/controls/README.md](docs/controls/README.md).

## The four paintings

| Painting | Scene | Your part | More |
|---|---|---|---|
| *The Bedroom* (1889) | `PaintedBedroom` | Vincent is at his easel and needs a mirror. Take it off the back wall and hold it up near him: while the glass is within about 1 m of his head (held, or let go there), he paints his 1887 self-portrait, from sketch to colour to finished, in 24 s in all. With Convai, the first time you pick up or select an object, he talks about it. When the portrait is done he offers **Follow Vincent** or **Back to the Gallery**. | [docs/vangogh](docs/vangogh/README.md), [visitor flow](docs/bedroom/visitor-flow.md) |
| *Café Terrace at Night* (1888) | `CafeTerrace` | Walk or teleport among the tables, the crowd and the waiter, and talk with Vincent at his easel. **Finish visiting the café** beside the easel ends the visit. Arriving from the Bedroom or in Follow Vincent mode, it offers **Follow Vincent**: he walks down the street past the carriage on a fixed path, whether or not you go with him, and *The Starry Night* opens when he gets there. Otherwise it offers **Back to the Gallery**. | [docs/cafe-terrace](docs/cafe-terrace/README.md), [Vincent at the café](docs/cafe-terrace/vincent.md) |
| *The Starry Night* (1889) | `StarryNight` | Sit by Vincent and turn the lantern down. Wake the stars by pointing at them and pulling the trigger (the named ones move the story on only in order), then hold the trigger and trace the wind across the sky. At dawn, take the page he holds out. | [docs/starry-night](docs/starry-night/README.md) |
| *Almond Blossom* (1890) | `AlmondStudio`, entered through *Window in the Studio* | Read Theo's letter: Jo has had a boy, and they have named him Vincent. Open the window, take the brush and sweep its tip over the almond tree's buds. When three quarters of them are open, the rest open in a wave and the painting appears on the easel. | [docs/almond](docs/almond/README.md), [ending film](docs/ending/README.md) |

### How the story reads what you do

For each step of a story, the scene tests something you do in space, and a state machine (`SN_State` in *The Starry Night*, `AS_State` in Almond Studio) turns it into the next step: revealing the artwork, giving feedback, or unlocking the next task.

- **Time in a region** (*The Bedroom*, `MirrorScene`): time adds up while the mirror's glass is within 1.0 m of Vincent's head, in any orientation, held or parked; 24 s finishes the portrait. Away from him, he pauses and keeps his place.
- **A path through ordered points** (*The Starry Night*, `SN_Game`): the wind is 21 points, and each is passed when the controller's ray is within 6° of it with the trigger held. A star wakes when the ray is within 4° of it.
- **Coverage** (Almond Studio, `AS_Blossoms`): the brush tip casts a narrow beam (3°, 0.12 m) that opens the buds it touches; the act ends when 75 % of the buds seen through the window are open.
- **Handheld tools:** the Almond brush has a capsule grab collider, an attach point that fixes it in the hand, and a tip; the beam comes from the tip, so the test reads the tool itself. *The Starry Night*'s gestures use the controller's ray.
- **Shared progress:** each painting's progress is shared through Photon Fusion by a link on every player's avatar (`MirrorLink`, `BedroomLink`, `CafeLink`, `StarryNightLink`, `AlmondLink`). How far that has been tested is in [Status](#status-what-has-run-where).

## How Vincent talks

Vincent answers in one of two ways:

| | Convai web API | AI proxy |
|---|---|---|
| Who writes the answer | Vincent's character on convai.com, called straight from the headset (one web request; no Convai SDK). Its settings, including the language model, live on convai.com. | `Tools/VanGoghProxy` on a Mac next to the headset: faster-whisper (`base.en`), then a local model through Ollama (`qwen2.5:7b` by default), then macOS `say` |
| What it needs | Internet, and the API key in `Assets/VanGogh/Resources/ConvaiApiKey.txt` | The Mac, reachable from the headset (USB with `adb reverse`, or its IP) |
| His character | [docs/convai/character.md](docs/convai/character.md) | `Tools/VanGoghProxy/persona_*.txt` |
| Docs | [docs/convai/README.md](docs/convai/README.md) | [docs/vangogh/README.md](docs/vangogh/README.md) |

The committed `ConvaiDirectSettings` has **Use Convai** on, but the key is git-ignored, so each machine adds its own; without a key, Vincent uses the proxy. The team's batch build, `IntegratedQuestBuild`, leaves the key out of the APK, so Vincent in that APK uses the proxy.

His Convai character speaks "the way you wrote to your brother Theo" and knows "nothing that happened after your lifetime, except what you are told about this visit". The character's lines about his life are general knowledge, not yet checked against a source (character.md says so).

With Convai and the default settings (**Headset Voice** and **Headset Speech To Text** on in `ConvaiDirectSettings`), a question goes like this:

1. Hold **B**, ask, let go.
2. He says a short thinking line at once ("Hmm, let me think."), on every headset. These lines are made when his voice loads, so they cost nothing later.
3. The headset transcribes your question with **Moonshine tiny** (English) through sherpa-onnx (`VincentEars.cs`) and sends Convai the text. The question carries the notes for the object you hold, select or name (`Assets/VanGogh/Resources/VincentNotes/<scene>.json`, where each object is marked as in the painting or made for the visit) and, in Almond Studio, where the story is.
4. Convai streams the answer. Each sentence is spoken as it arrives, on every headset, in **Piper's `en_US-norman-medium` voice** (int8), run by sherpa-onnx 1.13.8 (`VincentVoice.cs`): the same voice as his pre-recorded scripted lines.
5. Only text travels between players. His voice is about 500 KB per answer, too big for the Photon messages, so `VincentLink` sends his words (and your question, with the first part) as Photon Fusion RPCs, and each headset speaks them itself.
6. There is one Convai conversation per scene. After each answer, the player who asked sends that scene's Convai session ID to everyone before releasing the turn (`VincentLink.RPC_Conversation`), so whoever asks next continues the same history. One question at a time: while someone asks, the others see *Player N is asking Vincent…*.

If the speech-to-text can't load or hears nothing, the recording goes to Convai instead. If the voice can't load, Convai's own voice is used, and only the asker hears it. The speech models add about 72 MB to the APK (an estimate, not measured from a build) and are copied once into the app's storage on first launch.

### How long his answer takes

From releasing **B** to his first sentence, measured in the Unity Editor on a Mac with real Convai ([docs/convai/README.md:75-80](docs/convai/README.md)). These were not measured on a Quest.

| | Audio, not streamed | Audio, streamed | Text, streamed (current) |
|---|---|---|---|
| Thinking line | none | 0 s | 0 s |
| His first sentence | 5.4–7 s | 3.0–4.5 s | **2.0–3.2 s** |
| Runs | 3 | 3 | 7 |

A separate comparison from the same week, recorded in `Assets/VanGogh/Scripts/VincentEars.cs:9-10` (commit `46c106b`, 5 streamed runs), found 1.5–2.7 s for a question sent as text and 2.8–4.0 s for the same question as audio. The two sets come from different runs. The table above is the one the Convai doc keeps. On a Quest, the Console prints each question's time (`[VanGogh] Convai (streamed): release->first words N ms`).

## How the worlds were made

Each painting is a reference for appearance and an incomplete description of space. Sprint 1 showed that generating a whole room at once (World Labs / Marble) gives one baked scene with no separate objects to pick up ([Sprint 1](#sprint-1-sep-17--oct-1)). So layout and assets are made separately: reference and target images come from ChatGPT Images, meshes from Tripo, layout, clean-up and baking happen in Blender, and figures are rigged in Mixamo (Vincent, the café waiter) or Blender (the player bodies). Every generated or third-party asset, with its source and licence, is in [docs/ASSETS.md](docs/ASSETS.md).

*Café Terrace at Night* is the worked example (`Art/Source/CafeTerrace`, `Assets/CafeTerrace`):

- **Layout first.** A Blender blockout checks scale and proportions before any detail is made (`make_blockout.py`). Its distances are design choices, not measured from the painting (`cafe_layout.json`). It has a 1.7 m standing stand-in for Vincent and a 1 m aisle between the two rows of tables. The scale was chosen on a Quest 3 (Charlyne, 2026-11-11).
- **Then meshes.** The chair, table and gas lantern are Tripo models made from four reference views generated with ChatGPT. The crowd and the waiter are Tripo models from ChatGPT reference views; the waiter is rigged in Mixamo, with its idle clip.
- **Shape and colour in separate passes.** Fixed check cameras, the painter's eye among them, render the same views in Blender and in Unity (`CT_Shots.cs`), and these are set side by side with the target images (`make_compare.py`). For colour, the median of a hand-picked patch on each surface in the Unity shot is compared with the same patch in the target image, in linear light, and the paint is retuned until they agree (`tone_check.py`). Light is baked into the vertices (`make_unity_export.py`).

*The Bedroom*'s daylight is baked in Blender (#189).

**How the team works with AI agents.** Agents work from [AGENTS.md](AGENTS.md) (the shared rules) and the per-feature `docs/<feature>/README.md`, using the skills in `.claude/skills/`. They run rebuilds and tests; people review and merge: `main` changes only through a pull request a teammate approves ([CONTRIBUTING.md](CONTRIBUTING.md)).

## Status: what has run where

As of 2026-12-09, `main` at `0e45eb2`. "On device" means a Quest 3 build with a written record.

| | Verified on device | Verified in the Editor only | Not yet run |
|---|---|---|---|
| *The Bedroom* | None for the current scene. The Sprint 1 Bedroom, an earlier scene, ran on a Quest 3 ([#12](https://github.com/Vanderbilt-VR-2026/InnerFrame/issues/12)). | Exit and walk check: 50 pass, 2 fail (his foot by the easel, his toe by the door; the same 2 fail on `main`). Two Editors in one room, `BedroomRoomTest` ([#244](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/244)). | A walkthrough on a Quest since the Tripo room ([visitor flow](docs/bedroom/visitor-flow.md)); the mirror's distances and sizes on a headset. |
| *Café Terrace at Night* | Scale, on a Quest 3 (Charlyne, 2026-11-11). | Entry from its Gallery card (2026-11-12, [docs/integration](docs/integration/README.md)); `scripts/test-cafe-exit.sh` and the two-player walk test ([#244](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/244)). | Meeting Vincent and his walk, on a Quest ([vincent.md](docs/cafe-terrace/vincent.md)); the aisle on a headset. |
| *The Starry Night* | Private Quest 3 builds, November 2026 ([docs/controls/VERIFICATION.md](docs/controls/VERIFICATION.md)): immersive launch and moving the dialogue caption; a question asked with **B** answered with voice and subtitles. | Exit check, 52 pass ([#244](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/244)). | The stars, the wind and the exit on a Quest; any two-player test. |
| Almond Studio | None. | Played through on a Mac (12 Nov); two Editors in one room, `AlmondRoomTest`, both roles (9 Dec). | A Quest build; the spoken instructions and outlines of 8 Dec; a late joiner, two players at the brush, two headsets ([docs/almond](docs/almond/README.md)). |
| Multiplayer | None with two headsets. | Two Editors on one Mac in one Photon room: the Bedroom, Café and Almond tests; joining together keeps both avatars, including five simultaneous joins; `NetworkRejoinTest`, 25 of 25 shared objects back after a dropped connection ([#244](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/244), [#245](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/245)). | Two headsets; *The Starry Night* with two players. |
| Moonshine on the headset | Indirect: in the private *Starry Night* session above, a spoken question was answered and "some speech was misrecognized". The record doesn't say which recogniser ran (Moonshine is the default; if it doesn't load, Convai transcribes the audio). | macOS: each question transcribed in 28–38 ms (7 runs over 3 questions, [#180](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/180)). | A logged load on a Quest (`[VincentEars] ready` in `adb logcat`) and its speed there. |
| Piper voice on the headset | Indirect: in the same session, voice and subtitles were confirmed. The record doesn't say which voice (Piper's is the default; Convai's own voice is the fallback). | **Test Headset Voice** passes; each sentence's voice is made in 0.1–0.4 s on a Mac ([#180](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/180), [docs/convai](docs/convai/README.md)). | A logged load on a Quest (`[VincentVoice] ready`) and its speed there. |
| Convai latency | None. | Mac Editor with real Convai: 5.4–7 s (n=3) and 2.0–3.2 s (n=7) ([above](#how-long-his-answer-takes)). | On a Quest. |

## Getting started

You only need to do these steps once per computer.

1. **Install the tools**
   - [Unity Hub](https://unity.com/download), then Unity **6000.3.23f1**. Please use this exact version. When installing it, also tick **Android Build Support**, which you need for building to the Quest.
   - Git and Git LFS:
     - Mac: `brew install git git-lfs`
     - Windows: install [Git for Windows](https://git-scm.com/download/win). It includes Git LFS; keep that box ticked.

2. **Download the project.** Put it in a folder that isn't synced by iCloud or OneDrive. On Windows, run these commands in Git Bash.

```bash
   git clone https://github.com/Vanderbilt-VR-2026/InnerFrame.git
   cd InnerFrame
   bash scripts/setup.sh
```

   `setup.sh` turns on Git LFS for this project and downloads the big files, such as models and textures. From then on, `git pull` downloads new ones automatically.

3. **Open it in Unity.** In Unity Hub, click **Add → Add project from disk** and choose the `InnerFrame` folder. The first time you open it, Unity takes a few minutes to import everything.

4. **Add the Convai API key.** Vincent's Convai answers need the API key in `Assets/VanGogh/Resources/ConvaiApiKey.txt` (one line). Git ignores this file: never commit it. Ask a teammate for the key; setup steps are in [docs/convai/README.md](docs/convai/README.md). Without it, Vincent answers through the AI proxy ([docs/vangogh/README.md](docs/vangogh/README.md)).

5. **Press Play.** Open `Assets/Entrance/Scenes/Entrance.unity` and press Play: the build starts there, then the Gallery. Without a headset, the Editor has a desktop player (W A S D and the mouse).

**Target device:** Meta Quest 3

For day-to-day work (branches, pushing, and what the automatic check does), see [CONTRIBUTING.md](CONTRIBUTING.md).

## Building for Quest 3

- **Use the Android build profile**, not a "Meta Quest" one. The settings that must stay set (OpenXR **Meta Quest Support (Android)**, Android minimum API 32, **GameActivity**) are listed in [AGENTS.md](AGENTS.md#the-stack-pinned).
- **From the Editor:** with the Quest on USB in Developer Mode, **File > Build Profiles > Android > Build And Run**. The build has the scenes enabled in Build Settings, Entrance first: Entrance, Gallery, PaintedBedroom, StarryNight, CafeTerrace, AlmondStudio.
- **Batch build:** `IntegratedQuestBuild.Run` builds the enabled scenes to `../InnerFrame-Integrated-Quest3.apk` and leaves the Convai key out, so its Vincent uses the AI proxy. Details, and the variant for sharing over Slack, are in [docs/integration/README.md](docs/integration/README.md).
- An APK built with the Convai key inside carries the key. Don't share it outside the team ([docs/convai/README.md](docs/convai/README.md), "Limits").

### Install an APK
1. Download the APK to your computer.
2. Connect your Meta Quest to your computer with a USB cable.
3. Enable Developer Mode and accept the headset’s USB debugging prompt.
4. Install the APK using Meta Quest Developer Hub (**Add a build**), or `adb install -r` with the downloaded file.
5. Launch InnerFrame on the headset.

If it says *Installation error*, an older InnerFrame build signed on another computer is in the way: uninstall it first (`adb uninstall com.UnityTechnologies.com.unity.template.urpblank`), then install again.

## Before you push

- **Run `bash scripts/ci-local.sh` and push only on `PASS`.** It runs the same checks GitHub runs, on your computer. What each result means, and what to do about it, is under [Start here](AGENTS.md#start-here-everyone-not-just-engineers) in AGENTS.md.
- **The daily loop** (your own branch, `git pull origin main`, a pull request into `main` that a teammate approves) is in [CONTRIBUTING.md](CONTRIBUTING.md).
- **Big files go through Git LFS**, which `scripts/setup.sh` turns on. A big file committed the wrong way stays in the repo's history forever, even after it is "fixed" in a later commit.
- **The hard rules** are in [AGENTS.md](AGENTS.md#hard-rules): branch from the current `origin/main`, stage files by name, no force-push, name every shared-settings change in the PR body, don't hand-edit Unity YAML, and add a row to [docs/ASSETS.md](docs/ASSETS.md) for every third-party asset.
- If you use an AI agent, ask it to "run the adversarial-review skill on my branch" before marking the PR ready for review.

## Where things are

| What | Where |
|---|---|
| Rules for people and AI agents | [AGENTS.md](AGENTS.md), [CONTRIBUTING.md](CONTRIBUTING.md) |
| Pre-push check, same as CI | `scripts/ci-local.sh` |
| Asset inventory (source, licence) | [docs/ASSETS.md](docs/ASSETS.md) |
| Entrance, Gallery and how the scenes fit together | [docs/integration](docs/integration/README.md), [docs/gallery](docs/gallery/README.md), [docs/gallery-welcome](docs/gallery-welcome/README.md) |
| The paintings | [Bedroom](docs/bedroom/visitor-flow.md) and [Vincent there](docs/vangogh/README.md), [Café Terrace](docs/cafe-terrace/README.md), [Starry Night](docs/starry-night/README.md), [Almond Studio](docs/almond/README.md), [ending film](docs/ending/README.md) |
| Vincent's dialogue | [docs/convai](docs/convai/README.md) (Convai, headset voice, speech-to-text, object notes), [docs/vangogh](docs/vangogh/README.md) (the AI proxy) |
| Multiplayer and voice chat | [docs/multiplayer](docs/multiplayer/README.md), [docs/voice](docs/voice/README.md) |
| Controls and the player menu | [docs/controls](docs/controls/README.md), [docs/menu](docs/menu/README.md) |
| Source files for art (Blender, scripts, in LFS) | `Art/Source/` |
| The AI proxy | `Tools/VanGoghProxy/` |

## Team and roles

Roles are flexible, and design and QA are everyone's job.

| Member | Major | Relevant skills | Responsibilities |
|---|---|---|---|
| Sonya Vu | CS | Programming, HCI | AI dialogue, programming interaction |
| Charlyne Dong | CS | Product ideation and development, agents/AI, prototyping | Project management, concept, player experience |
| Rowling Lin | Counseling | Graphic design, UX/UI design, Figma, interaction design | Storyboarding, prototyping, interaction design, visual design |
| Serena Deng | CS | Product ideation and development, programming, concept development | Prototyping, player experience, programming interaction |
| Cici Luo | CS | Software engineering, networking, backend systems, Git, system integration | Multiplayer, player synchronization, shared interactions, Unity systems integration |

## Future work

Plans, not yet in the repo:

- **Visual fidelity and interaction:** match character and prop contours, brushwork and lighting to each scene, then refine Vincent's gestures and transitions so visitors can follow him across a doorway without losing sight of him.
- **Beyond Van Gogh:** with museum curators, adapt the method to the cut edges of Henri Matisse's paper shapes or the shifting reflections in Claude Monet's water lilies.

## Course

Built for *CS 4249 / CSET-CMA 3257: Virtual Reality Design* at Vanderbilt University, Fall 2026.

## Sprint 5 (Nov 15 – Dec 3)

Sprint 5 joins the paintings into one story: in Follow Vincent mode he leads you from *The Bedroom* through *Café Terrace at Night* and *The Starry Night* to Almond Studio, and the Gallery sign tells you when you have reached the end ([#210](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/210), [#228](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/228), [#230](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/230)). *Café Terrace at Night* is now a full scene with a moving crowd and Vincent at his easel, *Almond Blossom* is a hidden ending found through *Window in the Studio*, and a short film about Vincent plays at the end and can be watched again from the Gallery ([#191](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/191), [#229](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/229), [#227](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/227), [#226](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/226), [#231](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/231)). Other players now see you as a full-body Boy or Girl, dialogue panels can be grabbed with Grip and placed in the world, and the image on Quest is sharper ([#205](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/205), [#198](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/198), [#201](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/201)).

**Demo video:** [InnerFrame Sprint 5 demo (Google Drive)](https://drive.google.com/file/d/1CELYmFaPB7X2_2P5S4OFkyQ1tLrjmVX5/view?usp=sharing)

**APK:** [InnerFrame Sprint 5 APK (Google Drive)](https://drive.google.com/file/d/1S98eYBxO_vG6xy77fBMacIrJJMydqjTR/view?usp=sharing), built from main at `797ec4d` (Dec 3).

Access to the APK is restricted because the build contains our Convai API key. Request access through the Drive link.

**Board:** [InnerFrame Dashboard](https://github.com/orgs/Vanderbilt-VR-2026/projects/12)

### Merged since Sprint 4 (`sprint_4` → `sprint_5`)

| PR | What | Author |
|---|---|---|
| [#201](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/201) | Sharper image on Quest: MSAA 4x, render scale 1.0, HDR off, shadows to 15 m | @Ferestric |
| [#208](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/208) | Almond Studio: music (Debussy, Deuxième Arabesque) | @SerenaDeng65 |
| [#209](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/209) | Almond Studio: Vincent speaks his lines and answers when you hold B (Convai) | @SerenaDeng65 |
| [#204](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/204) | Gallery: The Bedroom's hover rim outlines its frame, not the whole room | @Ferestric |
| [#210](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/210) | Vincent leads the player to the next painting (The Starry Night, The Bedroom) | @cici-lxy |
| [#205](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/205) | Player avatars: Boy or Girl, chosen in the Entrance, in every scene | @Ferestric |
| [#198](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/198) | World-fixed dialogue Grip and recall, menu and physical scene guidance | @zerozero0713 |
| [#229](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/229) | Adds a moving crowd to Café Terrace at Night. | @charlyne-dc |
| [#189](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/189) | Painted Bedroom: daylight baked in Blender (lightmaps, Cycles probes, shadows) | @charlyne-dc |
| [#191](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/191) | Café Terrace at Night: the environment, first pass (#141) | @charlyne-dc |
| [#228](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/228) | Café Terrace: follow Vincent into The Starry Night (#217) | @charlyne-dc |
| [#226](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/226) | Gallery: Window in the Studio + Almond Blossom's blank frame, found by leaving the studio | @SerenaDeng65 |
| [#230](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/230) | Follow Vincent mode: complete the whole story (Almond Studio reports), Café leads on after Begin | @SerenaDeng65 |
| [#231](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/231) | The ending film: plays by itself at the end of Almond Studio, and "Watch Vincent's story" in the Gallery | @SerenaDeng65 |
| [#227](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/227) | Meet Vincent at the Café Terrace easel (#218) | @charlyne-dc |

### Known issues at Sprint 5

As stated in the merged pull requests:

- Every headset in the same room needs the same build: an older build reads the other players' state wrongly ([#205](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/205)).
- The Girl avatar's cuff frills float a little off her elbows when she reaches ([#205](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/205)). Since then, [#238](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/238) (Dec 8) reweighted her cuff to move with the forearm as one piece.
- *The Starry Night*: a page taken with the trigger can't be let go; it stays with that controller until the scene changes ([#210](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/210)).
- *Café Terrace at Night*: the chairs have no colliders ([#191](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/191)).
- Painted Bedroom: the scenery outside the window is a flat-coloured low-poly model that doesn't match the room's painted look ([#189](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/189)).

### Since Sprint 5 (merged Dec 8–9)

| PR | What |
|---|---|
| [#232](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/232) | Comfort locomotion: 0.75 m/s walk, 20° snap turn, light tunneling vignette |
| [#237](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/237) | Players at their real height: XR rig at scale 1 in every scene |
| [#238](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/238) | Player bodies: T-pose Boy and Girl rigged in Blender, first-person arms, hands on the grip |
| [#239](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/239) | Gallery: Almond Blossom's blank frame shows the mystery canvas, and the painting comes out of it |
| [#240](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/240) | Bedroom: furniture in Vincent's way glides back, and his capsule by the easel goes off when he walks |
| [#241](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/241) | Almond Studio: two players share the story, the blossoms and the brush |
| [#242](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/242) | Café Terrace: Vincent's walk is shared between players |
| [#243](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/243) | Almond Studio: Vincent says what to do, and the letter and brush glow |
| [#244](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/244) | The Bedroom: Vincent's walk to the door is shared between players |
| [#245](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/245) | Multiplayer: joining together no longer loses a player's avatar |

## Sprint 1 (Sep 17 – Oct 1)

| | |
|---|---|
| Demo videos | [InnerFrame Sprint 1 demo (Google Drive)](https://drive.google.com/drive/folders/1R5MCu-oDcUeqRx6421TgvTctF0386qeQ?usp=sharing) |
| Quest build | [InnerFrame-Sprint1.apk](https://drive.google.com/file/d/17uiKnb5k6u_mXPp79ScKJSJxzH3hdjVu/view?usp=sharing) (install steps under [Install an APK](#install-an-apk)) |
| Backlog | [InnerFrame Dashboard](https://github.com/orgs/Vanderbilt-VR-2026/projects/12) (project board, 6 epics) · [Issues](https://github.com/Vanderbilt-VR-2026/InnerFrame/issues?q=is%3Aissue) |
| Headset test | [#12](https://github.com/Vanderbilt-VR-2026/InnerFrame/issues/12): the full path on a real Quest 3, built from `main` |

**Sprint goal:** a rough but playable path from the Gallery into the painting, and a decision on how to turn the painting into a 3D world. Visual polish was not the goal.

### What worked in the Sprint 1 build
1. Launch on Quest 3. You start in the **Gallery**, in immersive VR.
2. Teleport across the gallery floor to *The Bedroom*.
3. Press the button on its pedestal. The view fades out and you land in the **Bedroom**.
4. In the Bedroom: walk around, grab the tumbler and the brush (Grip), and open the hinged doors.
5. Press the pedestal button in the Bedroom to fade back to the Gallery.

The Bedroom in the build is the painterly version (`Bedroom_StyleExperiment`): Serena's stylized furniture on Rowling's layout. Rowling's original graybox, with more grabbable objects, is in `Assets/Scenes/Bedroom.unity` (see [docs/bedroom/README.md](docs/bedroom/README.md)) but isn't in the build.

All of this was checked on a Quest 3 in [#12](https://github.com/Vanderbilt-VR-2026/InnerFrame/issues/12) (immersive launch, tracking, teleport, the round trip, grabbing, no visible lag).

### Who did what in Sprint 1

| Member | Sprint 1 focus |
|---|---|
| Cici Luo | **Gallery and entry experience**: the VR gallery and the walk up to *The Bedroom*. Also the engineering foundation: Unity/XR setup (OpenXR + XR Interaction Toolkit for Quest 3), Git LFS and repo structure, asset checks that run locally and in CI, and review/merge onto `main`. |
| Rowling Lin | **Playable Bedroom**: graybox layout at the right scale, controller movement, grabbable objects, hinged doors, collision surfaces. |
| Sonya Vu | **Gallery ↔ Bedroom transition** (`SceneChangeButton`, `SceneFader`): press the pedestal button to fade out, load the other scene, and fade back in. Also painting-to-world prototyping. |
| Serena Deng | **Painterly visual direction**: stylized furniture and props in Blender with brushstroke textures, brought into Unity in `Bedroom_StyleExperiment` on top of Rowling's layout. Built the Sprint 1 APK. |
| Charlyne Dong | **Painting-to-world prototyping and project management**: World Labs/Marble and Meshy experiments, sprint specs, backlog, and the demo video. |

### Known issues at Sprint 1
- The controller ray reaches too far, so objects can be used from across the room ([#18](https://github.com/Vanderbilt-VR-2026/InnerFrame/issues/18)).
- The Bedroom's return button needs a better spot ([#17](https://github.com/Vanderbilt-VR-2026/InnerFrame/issues/17)).
- The transition fades to plain black instead of an image ([#16](https://github.com/Vanderbilt-VR-2026/InnerFrame/issues/16)).
- Single player only. Multiplayer, voice and the 3D Van Gogh come in later sprints.

### Painting-to-world experiments
We tested three ways to turn the painting into a 3D world ([#15](https://github.com/Vanderbilt-VR-2026/InnerFrame/issues/15)):

| Approach | Good at | Problem |
|---|---|---|
| World Labs / Marble | The whole room keeps the painting's look | One baked scene: no separate objects to grab |
| Meshy | Separate objects that keep the painterly style (the bed kept its yellow wood and red blanket) | Very heavy: one bed was about 790k faces, too much for Quest without cleanup |
| Blender + Unity (in the build then) | Clean objects that are easy to make interactive | Looks less like the painting |

### Next, as planned at the end of Sprint 1: Sprint 2 (Oct 1 – 15)
Combine the three: Marble builds the room, Meshy builds only the objects you interact with (chair and pitcher first), Blender cleans them up when needed, and Unity adds physics and VR interaction. The first problem to solve: the Marble room already has a chair baked in, so the real, grabbable chair needs a way to replace it. Basic multiplayer also starts in Sprint 2.

The Sprint 1 build was made on October 1, 2026.

---
Earlier sprints: [Sprint 1 README](https://github.com/Vanderbilt-VR-2026/InnerFrame/blob/4a446d02e9332498396e2c648747f50fe0cc165a/README.md) · [Sprint 2 README](https://github.com/Vanderbilt-VR-2026/InnerFrame/blob/sprint_2/README.md) · [Sprint 3 README](https://github.com/Vanderbilt-VR-2026/InnerFrame/blob/sprint_3/README.md) · [Sprint 4 README](https://github.com/Vanderbilt-VR-2026/InnerFrame/blob/sprint_4/README.md)
