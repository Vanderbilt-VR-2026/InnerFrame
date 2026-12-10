# Café Terrace at Night

The Gallery painting menu and the Bedroom's Follow Vincent exit both lead to this scene. See [Meeting Vincent](vincent.md) for the controls, painting sources, test record and handoff to #218 and #217.

## Environment baseline (November 11)

## Café crowd in Play Mode (December 2)

Open `Assets/CafeTerrace/Scenes/CafeTerrace.unity` and press Play. The scene loads the installed crowd prefab at runtime. Five patrons sit at existing chairs, the youth walks down the street and settles, and three pedestrians and the waiter use the approved standing idle. The horse and coach stay parked. The seated driver shares the dark-coat patron’s rig.

**Tools > InnerFrame > Cafe Terrace > Rebuild Crowd** regenerates `Resources/CT_CafeCrowd.prefab` from the installed models, motion and diffuse maps. For a repeatable batch Play Mode capture, use `-executeMethod InnerFrame.CafeTerrace.EditorTools.CT_CrowdReview.RunInstalled`. The probe exits after writing painter, side and coach views plus motion and contact measurements to `Logs/CrowdReview/`. The editor needs graphics enabled for camera captures.


Owner: Charlyne (Sprint 4, #141). The square in front of the café in Arles at night: the yellow wall and awning, the
terrace with its tables, the cobbled street running down between blue houses, a starry sky. The visitor walks in; Vincent
will stand at his easel where the scene lines up with the painting.

**State (2026-11-11): the environment only.** It builds and renders in the Editor. Not yet: in the build list, entered
from the Gallery, a multiplayer room, Vincent, people, the carriage (grey and pink stand-ins named `PH_...`),
sound. **Not tried on a headset yet.**

## Open it

- Scene: `Assets/CafeTerrace/Scenes/CafeTerrace.unity`. As in The Starry Night, it holds only the player rig (the Starter
  Assets `XR Origin (XR Rig)`, at scale 1 with 2 m rays) and one `CT_Bootstrap`, which spawns everything else from
  `Assets/CafeTerrace/Prefabs` at runtime.
- **Tools > InnerFrame > Cafe Terrace > Build** remakes the layout asset, import settings, materials, star meshes, prefabs
  and the scene. Running it twice changes nothing.
- **Tools > InnerFrame > Cafe Terrace > Render Check Views** writes the fixed check views to `Logs/CT_shots` (Editor, no
  Play, no headset) and logs the triangle and renderer counts.

Batch:

```
Unity -batchmode -projectPath . -executeMethod InnerFrame.CafeTerrace.EditorTools.CT_Setup.BuildBatch -quit -logFile Logs/ct_build.log
Unity -batchmode -projectPath . -executeMethod InnerFrame.CafeTerrace.EditorTools.CT_Shots.RunBatch -ctOut <dir> -quit -logFile Logs/ct_shots.log
```

## Where the numbers live

One source of truth: `Art/Source/CafeTerrace/cafe_layout.json` (real-world metres; x right, y down the street, z up; its
notes say who decided what and from which picture). Nothing is placed by hand in Unity.

```
cafe_layout.json ──> make_unity_export.py (Blender) ──> Assets/CafeTerrace/Models/*.fbx, Textures/CT_Chair|Table|Lantern.png
                                                   └──> Art/Source/CafeTerrace/unity_export.json ──> Build ──> CT_Layout.asset, prefabs, scene
```

- `make_blockout.py`: the grey blockout and the fixed cameras (scale check).
- `make_environment.py`: the set as geometry (each cobble a stone, cut openings, slatted shutters, planks, awning, balcony).
  `--look lit` renders it in Blender with the same lights that get baked.
- `make_unity_export.py`: bakes the light into the vertices and exports. About 3 minutes.
  `Blender --background --factory-startup --python Art/Source/CafeTerrace/make_unity_export.py -- --objects <folder with the Tripo .glb files>`
  (`objects.json` names the files; the `.glb` files are raw inputs and are not in the repo).
- `tone_check.py`: measures each surface's colour in Unity's check views against the target images and retunes the paint
  (`tone` in the layout). The target images are raw inputs and are not in the repo.
- `make_compare.py`, `make_swatches.py`: side-by-side sheets; the grey streak textures.

## How it is lit

No realtime lights. Blender computes the lantern, the glow under the awning and the night sky once and writes
paint × light into every vertex (the set, and each chair and table where it stands). `CT_Painted.shader` is unlit: vertex
light × texture. The lit windows and the lantern's flame are just bright colours.

## The sky

A copy of The Starry Night's dome and stars (Cici's `SN_Sky.shader`, `SN_StarField.shader`, night texture and star atlas,
copied into this folder so the scenes don't depend on each other): her painting, swirl and dawn stay off; the blue is
tuned to this scene's target image; more stars than hers, as in the painting.

## Scale

The rig is 1, as in every scene: the player is their real height (#233; it was 0.8 before). The set is modelled in
real metres and scaled 1.125 at runtime (`CT_Layout.worldScale`), so it feels 1.125× real size: chosen on a Quest 3 on
2026-11-11 as rig 0.8 with set 0.9 (at 0.8 / 0.8, 1:1, it felt a little small), the same ratio. Both numbers come from
the layout. Vincent is 1.70 m (scale 1), as in every scene, so a visitor meets him at their own height; before #233 he
used the set's ratio and felt about 2.4 m tall.

## Hooks for the rest of the journey

- `CT_Bootstrap.SpawnPose`: where the visitor arrives, in front of the small door of the back row (from the Bedroom).
- `CT_Bootstrap.PainterPose`, `VincentPose`: where the scene lines up with the painting, and where Vincent stands.
- The street-end box emits `CT_ExitTrigger.Reached` once per visit. At world scale 0.9, its center is
  (−0.09, 0.90, 20.25) and the carriage stands at Z = 18.00. Vincent finishes on the right side of that box.

### Leaving the café (#217)

Point at **Finish visiting the café** beside the easel and pull the trigger. In guided mode or after following Vincent from the Bedroom, choose **Follow Vincent** or **Back to the Gallery**. Follow sends Vincent down the street and past the carriage.
You can move or stay by the easel. When he arrives, the gold rises and the story order selects The Starry Night.
Entering Café from the Gallery in **Explore Freely** or opening Café directly in the Editor offers **Back to the Gallery**.

The Café checks the departure scene while the incoming fade is active, even if the gold has timed out.
A failed Gallery departure reopens the same choice card if the player is still in the café. The player
menu and the card share the same Gallery return. The exit binds to the animated Figure on the conversational Vincent
created under the bootstrap in Awake (#218). Without that actor, it uses the Figure from the shared Vincent prefab at
`VincentPose`, hides the Vincent stand-in, and keeps the existing easel. No voice service is needed for the exit.

### Two players

Vincent's walk is shared by `CafeLink` (`Assets/Script/Network/`), on each avatar. When one player follows him, he sets
off on every headset. Walk along or stay, as you like: the gold and the next scene are only for the player who chose
them. He waits at the street's end; come within 3 m and he offers you **Follow Vincent** and **Back to the Gallery**
too, also in Explore Freely. If he is talking with you when he's followed, he finishes first and then catches up.
Someone who comes in later finds him where he is by then.

In Explore Freely, **Finish visiting the café** offers **Back to the Gallery** (before `CafeLink` it did nothing there).

**Check with two Editors** (two copies of the project, both with the team's `PhotonAppSettings.asset`):
`-executeMethod CafeRoomTest.RunFromCommandLine` in each, one with `CAFE_ROLE=lead` and one with `CAFE_ROLE=follow`.
With `CAFE_CASE=late` in both, start the follower a minute later to check joining late.

### Integrated Editor check

Run from this worktree with Unity closed and Git LFS assets downloaded. On macOS:

```bash
git lfs pull && bash scripts/test-cafe-exit.sh
```

The script runs the existing Bedroom Play check twice using the pinned Editor and saves each result under `Logs/`.
Each pass exercises Bedroom → Gallery → the Gallery’s Café painting → Gallery, followed by Bedroom → Café via Follow.
One pass then chooses Follow for The Starry Night and the other chooses Back. The runner casts synthetic 2 m rays
from the visitor's side, dispatches clicks to the first tracked-device UI hit, replays clicks and counts scene arrivals.
It checks that Vincent plays the walking clip, reaches the street-end box and leaves the local rig in place horizontally.
Physical aiming, route clearance and the appearance of the transition need a headset check.

### Verification record, December 1, 2026

- [V] The exit and Editor runner compiled against the Unity 6000.3.23f1 managed assemblies, both with the branch bootstrap and with the in-progress #218 bootstrap.
- [V] A standalone harness using the production exit, flow and lead with simulated engine, UI and loading passed six visits. It covered guided Follow, guided Back, repeat free visits, a failed Gallery return and a failed menu departure during the walk. Each visit produced one card and one successful load request. Guided Follow ended at world Z = 20.25.
- [V] A batch Editor attempt timed out connecting to the Unity Licensing Client before Play Mode. Android Debug Bridge listed no attached devices.
- [I] The real journeys, walking animation playback and controller interaction still need the integrated Editor and Quest checks.

### Quest 3 acceptance for #217

1. From Bedroom, finish the portrait and follow Vincent into Café. Walk to the carriage and back to the easel. Exploring should leave you in Café until you explicitly finish.
2. At the easel, aim at **Finish visiting the café**, pull twice, and choose **Follow Vincent**. Look for one actor walking past the carriage. Walk a few steps, then stand still. Check movement remains yours, the easel stays put, and the gold reveals The Starry Night once.
3. Repeat the Bedroom arrival and choose **Back to the Gallery**. In **Menu → My Visit → Change mode**, choose **Explore Freely** and enter Café again from the Gallery painting. Finish and check the only answer returns you to the Gallery once. Repeat with the player menu open and closed to check it takes priority.

## Counts (Editor, edit mode, 2026-11-11)

About 434,000 triangles, 51 renderers, 55 material slots, 20 materials. Budget on Quest: 300–500k triangles. The people
and the carriage are not in yet. Draw calls in a frame and frame rate on a headset: not measured.

## Known gaps

- Surfaces: the yellow wall, cobbles, planks and awning use prototype textures cut from the target images; the other
  walls, the shop front and the shutters use script-made streaks. Painted swatches are to come.
- Stand-ins for people, carriage, easel. The tree is the full Tripo model reduced by script (no Tripo retopo yet), and
  it branches lower than in the target images.
- No colliders on chairs; tables have boxes. The ground, terrace and pavements are teleport areas.

## Headset tests wanted

1. Does it hold 72 fps standing by the terrace and looking down the street?
2. Do the terrace, the tables and the doors feel real-sized (rig 1, set 1.125)? Is Vincent an adult of about your height?
3. Can you walk and teleport onto the terrace and along the street to its end without getting stuck?
