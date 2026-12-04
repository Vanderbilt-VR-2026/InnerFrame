# InnerFrame

InnerFrame is a VR experience for Meta Quest 3 where people step inside Van Gogh's paintings, explore them together, and talk with the artist.
Since Sprint 4 it is one journey through his last two years, from *The Bedroom* (Arles, 1888) to *Almond Blossom* (Saint-Rémy, 1890).

## Team and roles

Roles are flexible, and design and QA are everyone's job.

| Member        | Major      | Relevant skills                                                            | Responsibilities                                                                    |
| ------------- | ---------- | -------------------------------------------------------------------------- | ----------------------------------------------------------------------------------- |
| Sonya Vu      | CS         | Programming, HCI                                                           | AI dialogue, programming interaction                                                |
| Charlyne Dong | CS         | Product ideation and development, agents/AI, prototyping                   | Project management, concept, player experience                                      |
| Rowling Lin   | Counseling | Graphic design, UX/UI design, Figma, interaction design                    | Storyboarding, prototyping, interaction design, visual design                       |
| Serena Deng   | CS         | Product ideation and development, programming, concept development         | Prototyping, player experience, programming interaction                             |
| Cici Luo      | CS         | Software engineering, networking, backend systems, Git, system integration | Multiplayer, player synchronization, shared interactions, Unity systems integration |

## Sprint 5 (Nov 15 – Dec 3)

Sprint 5 joins the paintings into one story: in Follow Vincent mode he leads you from *The Bedroom* through *Café Terrace at Night* and *The Starry Night* to Almond Studio, and the Gallery sign tells you when you have reached the end ([#210](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/210), [#228](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/228), [#230](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/230)). *Café Terrace at Night* is now a full scene with a moving crowd and Vincent at his easel, *Almond Blossom* is a hidden ending found through *Window in the Studio*, and a short film about Vincent plays at the end and can be watched again from the Gallery ([#191](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/191), [#229](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/229), [#227](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/227), [#226](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/226), [#231](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/231)). Other players now see you as a full-body Boy or Girl, dialogue panels can be grabbed with Grip and placed in the world, and the image on Quest is sharper ([#205](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/205), [#198](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/198), [#201](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/201)).

**Demo video:** [InnerFrame Sprint 5 demo (Google Drive)](https://drive.google.com/file/d/1CELYmFaPB7X2_2P5S4OFkyQ1tLrjmVX5/view?usp=sharing)

**APK:** [InnerFrame Sprint 5 APK (Google Drive)](https://drive.google.com/file/d/1S98eYBxO_vG6xy77fBMacIrJJMydqjTR/view?usp=sharing), built from main at `797ec4d` (Dec 3).

Access to the APK is restricted because the build contains our Convai API key. Request access through the Drive link.

**Board:** [InnerFrame Dashboard](https://github.com/orgs/Vanderbilt-VR-2026/projects/12)

### Run it

- **Quest 3:** install the APK above with Meta Quest Developer Hub (**Add a build**) or `adb install -r` with the downloaded file; or, with the Quest on USB in Developer Mode, **File > Build Profiles > Android > Build And Run**. If it says *Installation error*, an older InnerFrame build signed on another computer is in the way: uninstall it first (`adb uninstall com.UnityTechnologies.com.unity.template.urpblank`), then install again.
- **Editor:** Unity **6000.3.23f1**. Clone, run `bash scripts/setup.sh` (Git LFS), open `Assets/Entrance/Scenes/Entrance.unity` and press Play: the build starts there, then the Gallery. Without a headset, the Editor has a desktop player.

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

### Known issues

As stated in the merged pull requests:

- Every headset in the same room needs the same build: an older build reads the other players' state wrongly ([#205](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/205)).
- The Girl avatar's cuff frills float a little off her elbows when she reaches ([#205](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/205)).
- *The Starry Night*: a page taken with the trigger can't be let go; it stays with that controller until the scene changes ([#210](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/210)).
- *Café Terrace at Night*: the chairs have no colliders ([#191](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/191)).
- Painted Bedroom: the scenery outside the window is a flat-coloured low-poly model that doesn't match the room's painted look ([#189](https://github.com/Vanderbilt-VR-2026/InnerFrame/pull/189)).

---
Earlier sprints: [Sprint 1 README](https://github.com/Vanderbilt-VR-2026/InnerFrame/blob/4a446d02e9332498396e2c648747f50fe0cc165a/README.md) (getting started, APK install) · [Sprint 2 README](https://github.com/Vanderbilt-VR-2026/InnerFrame/blob/sprint_2/README.md) · [Sprint 3 README](https://github.com/Vanderbilt-VR-2026/InnerFrame/blob/sprint_3/README.md) · [Sprint 4 README](https://github.com/Vanderbilt-VR-2026/InnerFrame/blob/sprint_4/README.md) · Day-to-day work: [CONTRIBUTING.md](CONTRIBUTING.md) · *CS 4249 / CSET-CMA 3257: Virtual Reality Design*, Vanderbilt University, Fall 2026.
