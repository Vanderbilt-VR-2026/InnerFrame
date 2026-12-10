# Almond Blossom studio (Act 4)

Serena's scene (owner to confirm with the team). Concept page: https://claude.ai/artifact/2hC8PdVxAdJ7TZjEDYgm1D

Vincent's studio at the asylum in Saint-Rémy, February 1890, built in 3D after *Window in the Studio* (Van Gogh
Museum). A letter from Theo has just arrived: Jo has had a boy, named Vincent after him. Vincent asks you to help
him paint the almond tree outside the window for the baby's room; you open the window, take a brush and paint the
tree into bloom. At the end he turns to his easel, where *Almond Blossom* appears, and a card tells what became of
it. No fail state, no timer; one player is enough, and a second can play it with you (see "Two players").

## How to open it

1. Pull this branch and open the project in Unity 6000.3.23f1.
2. Open `Assets/AlmondStudio/Scenes/AlmondStudio.unity`.
3. Menu **Tools > InnerFrame > Almond Studio > Build**. It makes the materials, assigns the models and pictures,
   builds Vincent's animation controller, updates `AS_Layout.asset` (migrations) and marks the almond tree. Safe to
   run again; run it after pulling new models or pictures.
4. Press **Play**. The whole studio is built at runtime by `AS_Bootstrap` from `AS_Layout.asset`.

**From the Gallery.** Point at *Almond Blossom* in the Gallery, trigger, then **Enter**: the fade takes you into the
studio. The Gallery's **Tools > InnerFrame > Gallery > Build Layout** sets this up once the studio scene is in the
project (`GalleryLayoutSetup.AlmondStudioEntrance`): Almond Blossom's row in `GalleryLayout.asset` gets the scene
`AlmondStudio`, Gallery.unity gets `Entrance_AlmondBlossom`, and the scene is added, enabled, to the Build Settings'
list (a shared setting, named in the PR). In the studio, the menu (≡ on the left controller, M on a desktop) has
**Back to Gallery**, as in every painting.

**Models.** The Tripo props are in `Art/Props` and the almond tree in `Models`. The tree (10,000 faces) and the
casement (3,000) were reduced with Tripo's retopology; the chest, sill still life and paint box are still Tripo's raw
output (56–65 MB each), to be reduced for Quest. The tree in the scene carries its scattered buds (`AS_TripoTree`).

## The story

| State (`AS_Game`) | What happens |
|---|---|
| Arrive | Vincent holds out Theo's letter, pinched between his thumb and finger (`AS_HeldLetter`), arm held out (Mixamo *Giving*, stopped at `giveHoldAt`). The letter has a pulsing gold outline and an arrow over it (`AS_Guides.Cue`); you arrive facing the window, so until you look his way the arrow floats in front of you and points to it |
| ReadLetter | The letter flies from his hand to in front of your eyes and grows (`AS_LetterView`); a line of background, then Theo's news. Trigger puts it down |
| Invite | His joy; he turns to the window, points at the tree (Mixamo *Pointing*), turns back and asks you to paint it. Hint "Open the window" |
| TakeBrush | The window opens; take the brush standing in the glass on the sill. It has the same gold outline and arrow, and Vincent says which one and how; the two on the table are only props |
| Paint | Hold the trigger and sweep the beam over the branches: buds near it open (`AS_Blossoms`). Once `blossomFinish` (75%) of the buds you can see through the window are open, the rest open in a wave |
| Done | A petal shower drifts into the studio and settles on the floor; after `endEaselDelay` he turns to his easel, *Almond Blossom* grows onto it, hint "Turn around"; when you look at it: in Follow Vincent mode, the first time, the ending film, then straight to the Gallery from its cream ([ending](../ending/README.md)); otherwise a last look, and after `leaveAfterPainting` (8 s), or the trigger after `leaveTriggerAfter` (3 s), you leave. The epilogue card was removed on 2026-12-03 |

**Leaving (17 Nov).** Every way out ends the same way: the end of the story, or the player menu's **Back to Gallery**
at any moment (`AS_Game` hooks `SceneFader.BeforeSceneChange` while the studio is open). A quick dip
(`leaveDipSeconds`), and you stand at `leaveEye`, facing the window (paintEye's spot: the whole tree fits it); the
window opens if it was shut, and the tree is in full bloom (if you hadn't finished, the wave comes now). A look of
`leaveHoldSeconds`, then over `leaveFadeSeconds` the colour drains (a global Volume's saturation) while a primed
canvas's cream (`leaveCream`) comes up: `SceneFader.NextPlainColour`, its fade-out for this one transition. Almond
Blossom then counts as painted (PlayerPrefs `InnerFrame.AlmondBlossom.Painted`), and the Gallery comes out of the same
cream in front of its blank frame, where the painting appears the first time
([`docs/gallery/README.md`](../gallery/README.md), "Almond Blossom's blank frame"). The Gallery's way in is now
*Window in the Studio*, hung beside that frame.

Vincent is Cici's Vincent v2 (read only), on Cici's idle; he looks at you (`AS_VincentLook`, look-at IK) and nods
and sways while he talks (in code, no clip).

**He tells you what to do (8 Dec).** Vincent speaks each step's instruction: the brush (`lineTakeBrush`), painting
(`lineSweep`), halfway (`lineHalfway`). If nothing happens for `helpSeconds` (12 s, not counting while he talks), he
says how, at most `helpTimes` (3) a step: `helpLetter`, `helpWindow`, `lineTakeBrush`, `helpSweep`. An instruction stops
as soon as you have done it. Let go of the brush while painting (grip) and it glows by the window again. Outline and
arrow: `cue*`. All on `AS_Layout`; these are new fields, so no Build is needed.

**He speaks, and you can talk to him (16 Nov).** His story lines are spoken in his headset voice (Piper through
`VincentVoice`, the voice of his Convai answers in every scene), made in the background in the order he says them; a
line whose voice isn't ready within `lineVoiceWait` (3 s) shows as text only, as before. **Hold B** (B or T in the
Editor) to ask him anything: `SpeechToProxy` on his body, Convai with the shared dialogue box, as in The Starry Night
(set up once per machine: [`docs/convai/README.md`](../convai/README.md)). While you ask and he answers, his story
lines wait and the hint shows "Listening…"; a line you cut off with B is said again afterwards. Each question carries
where the story is (`AS_Game.StoryNow`) and, when it names something in the room, that thing's notes
([`docs/convai/almond-studio-objects.md`](../convai/almond-studio-objects.md)). The music ducks under him.

## Controls

| Headset | Editor (no headset) | What it does |
|---|---|---|
| Point at the letter + trigger (or grip), or trigger within 1.8 m | **L** | Takes Theo's letter |
| Trigger | **Space** | Puts the letter down |
| Point at a casement + trigger, or grip on it (near or by its ray) | **O** | Opens the window |
| Point at the brush + trigger, or trigger with the hand on it; or grip on it | **G** | Takes the brush (trigger: it stays in that hand; grip: until you let go) |
| Hold the trigger, sweeping the beam over the branches | Hold **Space**, aiming the view's centre | Opens the buds near the beam |
| Hold **B** (right controller), speak, let go | Hold **B** or **T** (microphone) | Ask Vincent (Convai) |
| | **N** | Finishes the painting (testing) |
| | **R** | Starts over |
| | W A S D, mouse | Walk and look (DesktopTestRig) |

Both buttons work on a Quest: the hints say "trigger", and XRI's grip (Select) works as before. The trigger acts on what
the hand points at (`AS_Game.PointAndPress`, from the Starter rig's `Left Controller` / `Right Controller` forward).
The casements' colliders are solid, not triggers: the Starter rig's Near-Far Interactor ignores trigger colliders, so
until 15 Nov the window could not be opened with a controller at all. They switch off once the window opens.
| | **P**, **1 2 3**, **C**, **[ ]** | Comparison views over the reference pictures (below) |

## How it works

| File | What it does |
|---|---|
| `Scripts/AS_Bootstrap.cs` | Builds the room, window, furniture, Vincent, the sky, the brush, the letter, the end painting at runtime; Editor keys |
| `Scripts/AS_Game.cs` | The story's states, Vincent's poses and turns, lines and hints, the ending |
| `Scripts/AS_Layout.cs` + `AS_Layout.asset` | Every number and line: room, window, furniture, Vincent, letter, blossoms, sky, ending |
| `Scripts/AS_LetterView.cs`, `AS_HeldLetter.cs` | The letter in his hand and the letter you read |
| `Scripts/AS_VincentLook.cs`, `AS_FeetOnFloor.cs` | His look-at, talking motion, feet on the floor |
| `Scripts/AS_TripoTree.cs`, `AS_Blossoms.cs` + `Shaders/AS_Blossom.shader` | The buds scattered on the Tripo tree, one mesh of painted blossoms opening under the beam, the petal shower |
| `Scripts/AS_EpilogueView.cs` | The former closing card (not shown since 2026-12-03; kept for `WorldPanelChecks`) |
| `Scripts/AS_Window.cs`, `AS_Input.cs`, `AS_Guides.cs` | The casements; trigger and haptics (headset) or keys (Editor); the brush's beam |
| `Shaders/AS_Painted.shader`, `AS_Sky.shader` | Flat painted shading for the room; the sky (a seamless painted picture, `Textures/Sky/AS_Sky`, repeated round a sphere) |
| `Editor/AS_Setup.cs`, `Editor/AS_TripoTreeTools.cs` | The Build menu; finding the tree and scattering its buds |
| `Scripts/AS_Tree.cs`, `AS_Branches.cs`, `Data/AS_Branches.json` | The earlier generated tree and branch paths (off: `showGeneratedTree`) |

**The almond tree.** Build marks the Tripo tree outside the window with `AS_TripoTree` and scatters buds over its
outer crown, if it has none. To redo them: select the tree, change `count`, `minSpacing`, `minHeight`, `minReach`
or `seed`, and run **Tools > InnerFrame > Almond Studio > Scatter Blossoms On Selected Tree**; save the scene.

**Tuning** (all on `AS_Layout`, live in Play): `giveHoldAt`, `pointHoldAt`, `pointTurn`, `pointSeconds` (Vincent);
`letterGripInset/Roll/Tip` (the letter in his hand); `blossomCluster`, `blossomSize`, `blossomBeamDegrees`,
`blossomFinish`, `blossomShower`, `blossomStreamPerSecond`, `blossomFloorPetals`, `blossomMaxDrifting` (the
painting and the petals); `skyTiles`, `skyTint`; `endEaselDelay`, `endPainting*` (the ending);
`leaveAfterPainting`, `leaveTriggerAfter`, `leaveEye`, `leaveYaw`, `leaveDipSeconds`, `leaveHoldSeconds`,
`leaveFadeSeconds`, `leaveCream` (leaving).

**Almond Blossom** is `Textures/Reference/AS_AlmondBlossom.jpg`; without it Build uses the Gallery's copy
(`Assets/Art/Gallery/Paintings/Almond_Blossom_Van_Gogh.jpg`).

**Comparison views (Editor).** In Play: **P** switches to a fixed camera; **1**, **2**, **3** choose the view (his
painting, the S02 arrival concept, the S03 turned-round concept); **C** lays that view's picture over it, half
see-through (**[** and **]** change how much). Pictures in `Textures/Reference/`.

## Two players

Set up like The Starry Night (`docs/starry-night/README.md` → Two players): nothing in the scene. `NetworkSession`
joins `InnerFrame_AlmondStudio` by itself and spawns your avatar. What the studio shares is done by **`AlmondLink`**
(`Assets/Script/Network/`), one more component on each avatar beside `StarryNightLink`:

- **The story.** Each player sends how far their visit has got (`AS_Game.Progress`: the letter taken, the window open,
  the brush taken, the tree in bloom). Each headset merges everyone else's into its own game
  (`AS_Game.ShareRoom`, applied at the start of its `Update`), which plays it through the same paths as its own
  player's actions, so Vincent says the same lines on every headset:
  - one player takes Theo's letter: it comes up in front of everyone, and each player puts their own away. The bloom
    waits for anyone still reading; someone who closes theirs after the window is open goes straight on to the brush;
  - one player opens the window: it opens for everyone, and everyone moves on to the brush;
  - the tree blooms for everyone when the player with the brush finishes, and each headset then plays its own ending
    (the easel, the film in Follow Vincent mode, the way out).
  Progress only ever grows and each player re-sends what it has merged, so a late joiner catches up and a leaver
  takes nothing with it.
- **The blossoms.** Which buds are open, as bits (`AS_Blossoms.ReadOpen` / `OpenFromRoom`). Every headset builds the
  same blossoms in the same order from the tree's seed, so a bud one player's beam opens opens on every headset.
- **The brush.** There is one. Whoever holds it sends where it is, and its beam while they paint (`AS_Game.Painting`,
  `BeamEnd`); everyone else's copy follows it, shows that beam, and can't be taken meanwhile (`AS_Game.FollowBrush`).
  If two players take it at the same moment, the lower player number keeps it. Let go, it goes back to the sill on
  every headset, and anyone can take it up and paint on. While another player has it, it doesn't glow for you and
  Vincent doesn't ask you to take it or tell you how to paint.
- **Leaving** is each player's own. Someone who goes back to the Gallery early sees the tree bloom for their last look
  (`AS_Game.Leave`); those still painting don't, and the brush returns to the sill for them.

Alone, or outside a room, nothing calls `ShareRoom` and the studio plays as before. Asking Vincent (hold B) is shared
by `VincentLink`, as in every scene.

**Check with two Editors** (two copies of the project on one machine, both with the team's
`PhotonAppSettings.asset`): `-executeMethod AlmondRoomTest.RunFromCommandLine` in each, one with `ALMOND_ROLE=lead`
(plays the story: the letter, the window, the brush, a few blossoms, the bloom) and one with `ALMOND_ROLE=follow`
(watches). Add `ALMOND_CASE=leave` to both to check leaving early instead.
Both log `[AlmondRoom]` lines and exit 0 on PASS.

## Facts and ours

- **From the record:** *Window in the Studio* (1889); Theo's letter of 31 January 1890 announcing the birth of
  Vincent Willem; *Almond Blossom* (February 1890), painted for the newborn nephew, hung above the piano in Theo
  and Jo's home, now in the Van Gogh Museum, which the nephew founded (Van Gogh Museum).
- **Ours:** Vincent's spoken lines; the letter's wording (a paraphrase of Theo's January 1890 letters, to check at
  vangoghletters.org); painting the tree into bloom; the room beyond the painting's one wall.

## What is verified

- [V] Plays through in the Unity Editor on Serena's Mac (12 Nov 2026): letter, invitation, window, brush, the
  blossoms opening, the petal shower and the epilogue card, seen in her screenshots. From her working copy, not
  a clean worktree; with the Tripo models present locally.
- [V] `bash scripts/ci-local.sh`: PASS on this branch (14 Nov 2026).
- [V] Every GUID the Almond Studio scene, prefab, materials and controller use resolves to a committed `.meta` or
  to Unity/URP (checked 14 Nov on `340447a`); the tree is no longer a missing prefab.
- [V] Two players, two Editors on one Mac (9 Dec 2026, branch `sonya/almond-sync`): `AlmondRoomTest` passed both roles,
  in both cases. Playing through: the watching copy went Arrive > ReadLetter > TakeBrush > Paint > Done, kept
  its letter up until it closed it itself, its brush followed the other's and couldn't be taken, the buds opened on it, and its brush went back to the sill. Leaving
  early: the painter left for the Gallery with 30 of 306 blossoms open; the watcher stayed at Paint with the same 30,
  the brush on the sill and free. Not tried: a late joiner, two players taking the brush at once, taking the brush up
  with the trigger after its holder left, the ending film with two players, two headsets.
- [I] Not yet opened from a clean worktree.
- [I] Never built for or tested on a Quest. The controller fixes of 15 Nov (trigger on the letter, window and brush;
  solid casement colliders) were written without a compiler or a headset.
- [I] The spoken instructions and the letter's and brush's outline and arrow (8 Dec): not yet played in Unity or on a Quest.

## Hardware tests

1. Arrive: Vincent holds the letter out at a reachable height; point and select takes it; it reads well at 45 cm.
2. The invitation: he turns to the window and points at the tree, then turns back.
3. Open the window, take the brush, sweep the branches: buds open under the beam; the wave comes.
4. The petal shower drifts into the room and settles; frame rate during it (OVR Metrics, target 72+).
5. "Turn around": the painting on the easel, then the card, legible at 75 cm.
6. Load hitch when the scene opens; the sky through the window (no seam).
7. Leaving: the menu's Back early (window shut, nothing painted) and at the end of the story. Each time: a short dip,
   you face the window, it opens, the tree is in full bloom, then the colour drains into cream with no hitch or flash
   (the saturation needs post-processing on the camera for those seconds: is it there in a Quest build?), and the
   Gallery comes out of the same cream in front of the blank frame. Comfortable (no motion felt in the move)?
8. On arrival the arrow points right, to Vincent, and glides over the letter as you turn (comfortable?). The letter and
   the brush by the window: the gold outline and arrow are clear and steady (no shimmer); they go
   when you take it; the brush's come back if you let go. Wait 12 s at each step: Vincent says what to do, in his voice.
9. Two headsets in the studio: one takes the letter (both read it; each closes their own), the other opens the window, one paints while the
   other watches the brush and its beam; the buds open on both; both see the bloom and hear the same lines.

## Next steps

1. Reduce the chest, sill still life and paint box for Quest (Tripo retopology, as for the tree and casement).
2. A clean-worktree check and a Quest build.
3. The Gallery after the act (Transition 5, with Cici): an empty frame that *Almond Blossom* fills when you come back.
4. Two players on two headsets (see "Two players"; checked with two Editors only).
