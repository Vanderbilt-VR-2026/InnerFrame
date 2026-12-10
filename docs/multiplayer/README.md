# Multiplayer (Photon Fusion 2, Shared Mode)

Everyone in the same scene joins the same room and sees each other as a
full body, the **Boy** or the **Girl** each player chose in the Entrance, in every scene (see "Player bodies" below). Shared objects can be picked up by anyone and
handed from one player to another.

Code: `Assets/Script/Network/`.

| Script | What it does |
|---|---|
| `NetworkSession` | Creates itself on startup. When a scene with an XR Origin loads (in the Editor without a headset: a desktop camera), joins room `InnerFrame_<SceneName>` (max 8 players) and spawns your avatar. `SceneFader` makes it leave the room before a scene change. |
| `DesktopTestRig` | Editor only. Without a headset, replaces a scene's XR Origin with a W A S D + mouse player, so the Editor can walk around and count as a player (see "Testing with one headset"). |
| `NetworkPlayer` | A player in the room: head and hands as three tracked points with no shapes, and `AvatarChoice`, the body they chose in the Entrance (sent to everyone). Copies your headset and where your hands hold the controllers (`ControllerGrip`) onto the points. Adds `PlayerAvatarBody` when it spawns. |
| `ControllerGrip` | Each controller's grip pose (the palm), next to the XR rig's controller, which follows the pointer pose for the rays. The bodies' hands go there (see "Hands on the controllers"). |
| `PlayerAvatarBody`, `PlayerAvatarRig`, `PlayerAvatarSkirt` | The full body the others see, placed under the head and posed by Unity's Humanoid IK; the Girl's skirt kept clear of her legs (see "Player bodies"). |
| `Editor/PlayerAvatarBuilder` | Builds `Resources/PlayerAvatars/Avatar_BoyWorker.prefab` and `Avatar_Girl.prefab`, with their materials and Animator, from the FBXs in `Avatars/`. Menu: **InnerFrame → Multiplayer → Build Player Avatars**. |
| `NetworkGrabbable` | Makes a grab object shared (see below). |
| `StarryNightLink` | On each avatar: shares The Starry Night's progress and its lantern, sketchbook and page (`docs/starry-night/README.md` → Two players). |
| `AlmondLink` | On each avatar: shares Almond Studio's story, its blossoms and the brush (`docs/almond/README.md` → Two players). |
| `CafeLink` | On each avatar: shares Vincent's walk in the Café Terrace (`docs/cafe-terrace/README.md` → Two players). |
| `BedroomLink` | On each avatar: shares Vincent's walk out of the Painted Bedroom (`docs/vangogh/README.md` → The way on from the Painted Bedroom). |
| `Editor/NetworkPlayerPrefabBuilder` | Builds `Resources/NetworkPlayer.prefab`, the one player prefab for every scene. Menu: **InnerFrame → Multiplayer → Rebuild Network Player Prefab**. |
| `Editor/NetworkGrabbableMenu` | Makes many objects shared at once (see below). |
| `Editor/PlayerAvatarPoseTest`, `Editor/PlayerAvatarRoomTest` | Checks for the player bodies (see "Player bodies"). |
| `PlayerViewArms`, `Editor/PlayerViewArmsTest` | Your own arms in place of the controller models, and their check (see "Your own arms"). |

## Player bodies

Each player picks who they'll be on the Entrance's "Choose Who You'll Be" page, **Boy** or **Girl**
(`EntranceChoice.Role`), and everyone else sees that body in every scene: `NetworkPlayer.AvatarChoice` carries the
choice into each room, and `PlayerAvatarBody` shows `PlayerAvatarBody.Order[choice]` from
`Resources/PlayerAvatars`. Starting a scene directly (the Editor, skipping the Entrance) gives the Boy. Your own body
stays hidden, and it doesn't animate either: what you see of yourself are your arms (see "Your own arms").

| Choice | Prefab | Model |
|---|---|---|
| Boy | `Avatar_BoyWorker` | a boy in a worker's cap, jacket and baggy trousers, 1.70 m, 25k triangles; Tripo HD in a T-pose, simplified and rigged with Rigify in Blender (`Art/Source/Avatars/Boy/`). Body bones only, no fingers |
| Girl | `Avatar_Girl` | a girl in a red Victorian dress and bonnet, 1.60 m, 25k triangles; Tripo HD in a T-pose, simplified and rigged with Rigify in Blender (`Art/Source/Avatars/Girl/`), arms lengthened to reach the controllers, with 4 × 3 skirt bones (`Skirt_Front/Back/Left/Right_1-3`) under the hips. Body bones only, no fingers |

The skirt's front and sides follow the thighs a little (in the weights), its inner lining moves with the outer skirt,
the legs are cut free of that lining at the knee (inside the skirt), and `PlayerAvatarSkirt` (added by **Build
Player Avatars** to any body with `Skirt_*` bones) swings each skirt chain out of the way of the legs every frame,
after the IK: the front lifts as the knees come forward in a crouch or a step, the back for a leg behind, the sides for
a leg out, with the lower bones turning back so the hem drapes over the knee. Standing still it leaves the skirt as
modelled (a 6° dead zone).

- **Size:** scaled to the player's *standing* eye height (0.6 to 1.25 times the model). Crouching or sitting doesn't
  shrink it; the hips drop and the knees bend instead, up to 35% of eye height, then the back leans.
- **Feet:** stand on the floor found below the head (the hit nearest the last floor, so a table under your head isn't
  taken for it). Each foot stays planted and steps, one at a time, once it is 22 cm (times the body's scale) from its
  place under the body or the body has turned 35°. A foot left slightly off tidies up after 0.8 s; a jump of 1 m or more
  (a teleport) snaps both.
- **Arms and head:** the hands reach for the controllers and the head looks where the player looks. The body hangs
  from the neck (10 cm below and 9 cm behind the eyes, in the head's frame), so looking down doesn't push the chest
  into the hands; hands held out in front turn the chest 40% of the way toward them.
- **Hands near the chest:** a wrist inside the chest (an ellipse 17 cm wide each side and 14 cm deep in front of the
  spine, hips to shoulders, plus 3 cm) is moved straight out of it, and the elbows aim out and back, so hands held
  close together don't sink into the body.
- **Hands on the controllers:** each hand goes to the **position** of its controller's **grip** pose (OpenXR
  `devicePosition`: the palm's centre) and points where the XR rig's **Left/Right Controller** does (the **pointer**
  pose, along the ray); `ControllerGrip` puts the two together. The pointer's own position is the front tip of the
  controller, too far forward for a hand. The grip's rotation is the handle's, not the hand's: its +Y points back
  toward the wrist, and taking it for the fingers folded each hand into its own arm. The wrist sits `wristBack` (7 cm)
  behind the palm, with `gripPitch` 0 (it was 30, which bent the hands down). While the grip isn't tracked, the
  controller's position is used. On a headset, if the hands look tilted, tune `gripPitch` on the two prefabs in
  `Resources/PlayerAvatars`.
- **Walking:** from 0.35 m/s (thumbstick or on foot, full at 0.8 m/s) the arms stop following the controllers and
  swing at the sides, opposite each other, one swing per 1.1 m. A hand holding a shared object (a `NetworkGrabbable`
  this player holds, within 30 cm of that hand; or Almond Studio's brush, The Starry Night's lantern, sketchbook or page,
  or the Bedroom's mirror: `IHeldThings`) keeps to its controller. Your own first-person arms never swing.
- **Skin:** **Build Player Avatars** skins each body with a copy of its FBX mesh (`Avatars/<name>_Body.asset`, from
  `Editor/PlayerAvatarArmWeights`) whose arms are freed from the torso: arm vertices more than 6 to 10 cm from the
  shoulder joint carry no torso weight, and torso vertices lose their arm weight 3.5 to 5.5 cm from the arm bones (for a
  1.6 m body), so a lifted arm no longer pulls a sheet of jacket up from the side. The FBX itself, and so its Humanoid,
  is unchanged (it is imported Read/Write so the builder can copy it). Both materials draw both faces, so the inside of
  a sleeve, collar or trouser leg shows instead of a hole.
- **Armpits:** both bodies are Tripo models in a T-pose, arms clear of the body, so the armpit is modelled (the earlier
  Girl had her arms fused to the dress and showed a sheet or a gap under a raised arm). Their Blender builds already
  keep the arms out of the torso's weights; `PlayerAvatarArmWeights` does it again in Unity.
- The body trails the head by one frame (Fusion moves the head just before LateUpdate), together with its arms.

To change a body: simplify the Tripo HD export (`Art/Source/Avatars/scripts/make_avatar_lowpoly.py`), rig it
(`Art/Source/Avatars/Boy/scripts/build_boy_rig.py`, `Girl/scripts/build_girl_rig.py`), check it with
`scripts/pose_test.py`, and export it with `scripts/export_unity.py` (a one-frame standing take, and the FBX's
`Textures/<name>_BaseColor.jpg`) into `Assets/Script/Network/Avatars/`; set its name in `PlayerAvatarBody.Order` (the
index is the Entrance's `VisitorRole`), and run **Build Player Avatars**. If the FBX's bones were renamed or moved (a
new rest pose), that menu maps the Humanoid again. It re-saves every body's importer; commit only the ones you meant to
change.

Checks (close Unity first, or run them from the Editor's Play mode):

```
Unity -batchmode -projectPath . -executeMethod PlayerAvatarPoseTest.RunFromCommandLine
```

`PlayerAvatarPoseTest` poses each body on an empty floor (rest, reach, wave, crouch, walk, hands together) and fails if a hand misses
its controller by more than 15 cm, the eyes miss the head by more than 12 cm (except crouching), a foot goes through the
floor or both float, the hips bone drops less than 20 cm crouching, or a foot is left 50 cm behind walking. Walking holds the controllers up in front: it fails unless the arms swing
(wrists 15 cm or more below the controllers); hands together fails if a wrist is inside the chest or 25 cm from its
controller. Pictures go
to `Temp/PlayerAvatarPoses` (or `AVATAR_POSE_OUT`). It calls the posing code directly, so the sizing to standing
height, the floor finding, the tidy-up and the teleport snap are **not** covered: check those on a headset.

`PlayerAvatarRoomTest` (`-executeMethod PlayerAvatarRoomTest.RunFromCommandLine`, with a second player in the Painted
Bedroom's room, e.g. a headset) checks that each player has the body they chose, the others' are shown, your own is
hidden, and nothing else of the players shows. It skips the Entrance, so the environment stands in for the choice:
`AVATAR_CHOICE` is this copy's (0 Boy, 1 Girl) and `AVATAR_CHOICE_OTHER` the other copy's. With both set it also fails
if a choice isn't the one sent or shown; run one copy with `0`/`1` and the other with `1`/`0`.

Every headset in a room needs a build with the same `NetworkPlayer` (this PR adds a networked `AvatarChoice`): an
older build in the same room reads the player's state wrongly.

On a headset, with two players: stand, crouch, sit, walk, turn on the spot and teleport, and watch the other player's
body: feet on the floor, no sliding, hands on the controllers.

## Your own arms

Looking down at your hands, you see the arms of the body you chose holding the controllers, not the controller
models. `PlayerViewArms` creates itself (nothing goes in a scene), finds the scene's active XR Origin and its
**Left Controller** and **Right Controller**, and:

- puts a local, un-networked copy of your body under your eyes, sized to your standing eye height above the XR
  Origin, and lets it reach for the controllers with the same Humanoid IK the others see on you, so the two agree;
- after the IK, folds everything but the forearms and hands away: the hips bone shrinks to 1 % between the shoulders
  (taking the torso, head, legs and upper arms with it), each upper arm, still that small, moves to its elbow so the
  sleeve closes there, and each forearm is put back at full size; the next frame unfolds it before the Animator runs.
  Showing only the forearms keeps the arm from seeming to start above your shoulder, near your eyes, and hides the
  sleeve's cut edge at the shoulder. It is drawn with a forearms-only copy of the body's mesh
  (`Avatars/<name>_Forearms.asset`, `PlayerAvatarRig.forearms`, cut by **Build Player Avatars**: the triangles skinned
  at least 90 % to a forearm and hand), so the upper sleeve doesn't bunch up at the elbow and no stray strip of jacket
  stretches to the folded body. The cut end is an open sleeve. The Girl's flared cuff (red frill and lace, hanging from
  the elbow) is weighted wholly to the forearm in her Blender build, so her forearms end in the whole cuff, as others
  see it. (`PlayerAvatarBuilder.BareForearms` can cut a body's forearms to bare skin instead: its patches of 25 or more
  triangles whose base colour isn't skin are left out. No body uses it now; on the Girl it left her lace as pale
  shards.) The body hangs from your eyes, so crouching keeps the elbows under them;
- hides each controller's XR Interaction Toolkit model (the child holding `UniversalController`) while the arms
  show. An arm whose controller is switched off (hand tracking, a controller asleep) folds away with the body.

It works offline too: it doesn't need the Photon room. No XR Origin (the Editor's desktop rig): no arms, controller
models as they were. `PlayerViewArms.Enabled = false` brings the controllers back within half a second. The Boy's
hands keep the standing pose's open fingers and the Girl's body has no finger bones, so neither hand closes around
the controller. The arms are the body's length: a controller held further out than the body can reach (about 45 cm
in front of the Boy's eyes) leaves the hand a little short of it.

Check (close Unity first, or use **InnerFrame → Multiplayer → Test Your Own Arms**):

```
Unity -batchmode -projectPath . -executeMethod PlayerViewArmsTest.RunFromCommandLine
```

For each body and four poses (hold, reach, wave, left controller off) it fails if a shown hand misses its controller
by more than 15 cm, bends more than 75° from its forearm or isn't full size, the head, hips or feet aren't folded under the chin, a shown upper arm isn't
folded into its elbow (or its forearm isn't full size), the switched-off arm still
shows, or the controller models aren't hidden (and back once the arms go). Pictures from the eyes (90° view) and from
behind go to `Temp/PlayerViewArms` (or `VIEW_ARMS_OUT`). On a headset: look at your hands holding the controllers,
reach, raise them, put one controller down, and crouch.

## One player prefab for every scene

The per-scene placeholder avatars are gone (the coloured head with a visor that the Gallery and most scenes showed,
and the Painted Bedroom's Van Gogh head with its straw hat, `NetworkPlayer_PaintedBedroom` and
`Editor/PaintedAvatarBuilder`). Every scene uses `Resources/NetworkPlayer`: three tracked points, nothing to see,
and the chosen body over them.

`NetworkSession` still looks for `Resources/NetworkPlayer_<SceneName>` before `Resources/NetworkPlayer`; don't add
one, or that scene's players lose the shared links on `NetworkPlayer` (voice, Vincent, the mirror, The Starry Night, Almond Studio)
unless you copy them all. If you change the prefab, it needs `NetworkObject` and `NetworkPlayer` on the root with
**Head**, **Left Hand** and **Right Hand** set (head looks along +Z), a `NetworkTransform` on each, and no colliders.
Fusion registers it when it's imported; **Tools → Fusion → Rebuild Prefab Table** does it by hand.

## Making an object interactable by both players

**Add one script: `NetworkGrabbable`, on the object's root** (the same
GameObject as its XR Grab Interactable). Unity adds whatever is missing:
XR Grab Interactable, Rigidbody, Network Object and Network Transform.

Two ways:

- **One object:** select it → Add Component → *Network Grabbable*.
- **Many objects:** select them all → **InnerFrame → Multiplayer → Make
  Selected Objects Shared Grabbables**. Undo works.

Then **save the scene (or prefab)**. Fusion registers scene objects when the
scene is saved.

Checklist for a new shared object:

1. It works as a normal XR grab object first (it has a Collider, a Rigidbody
   and an XR Grab Interactable).
2. `NetworkGrabbable` is on the same GameObject as the XR Grab Interactable,
   **not** on a child, and no parent has a Network Object.
3. The scene is in **Build Settings**. If it isn't, its shared objects don't
   sync (the Console warns).
4. On the Network Object, leave **Is Master Client Object** off and
   **Allow State Authority Override** on. `NetworkGrabbable` sets these
   automatically.

### The Painted Bedroom

Open `PaintedBedroom.unity`, run **InnerFrame → Multiplayer → Make Painted
Bedroom Objects Shared**, and save the scene. It adds `NetworkGrabbable` to
every movable object (each one with a `PaintedBedroomMovable` and an XR Grab
Interactable) and skips the ones that already have it, so it's safe to run
again.

The one exception is Vincent's **Mirror**: it's shared by `MirrorLink` (PR
#120) instead, so the menu leaves it out and, if an older run made it shared,
takes `NetworkGrabbable`, `NetworkTransform` and `NetworkObject` off it again.

The bedroom's own scripts work with shared objects:

- Carrying or inspecting an object on desktop asks to own it first, so the
  other players see it move.
- **Backspace** (put everything back) moves each object once you own it, so
  everyone sees the room reset.
- An object with physics that rests until it's first grabbed stays woken
  when its owner changes.

Inspecting is still only on your screen apart from the move itself: the
others see the object float in front of you, not why.

Works on objects already in a scene and on prefabs. For a bedroom prefab
(`Assets/VanGoghBedroom/Prefabs/Tumbler.prefab` and the others), add it to the
prefab so every scene using it gets it. The bedroom belongs to Rowling, so
check with them first.

## How hand-off works

Whoever last grabbed an object owns it. The owner's physics moves the object,
and everyone else's copy is kinematic and follows the owner's position.

When player B grabs a cup player A is holding, B takes ownership and A's hand
lets go. When the owner drops or throws it, their physics plays out the fall
and everyone sees the result.

## Testing with one headset

Run a build on the Quest and press Play in the Editor at the same time; the
Editor is the second player.

Without a headset the Editor plays as a **desktop player**, and it still
joins the room: others see your avatar's head where your Game view camera is,
with its hands hanging at its sides. In scenes that only have an XR Origin
(the Gallery), `DesktopTestRig` swaps one in for you: **W A S D** to walk,
click and move the mouse to look (**Esc** frees the mouse, or hold the right
button), **Shift** to go faster. The dot in the middle of the view is an XR
ray: when it turns yellow you're aiming at something pressable, such as the
pedestal's scene button, and **E** (or a click while the mouse is captured)
presses it the way a controller would. It grabs nothing; grabbable objects
are skipped. The Painted Bedroom keeps its own desktop rig.
Both are Editor only; Quest builds don't have them. For grabbing and handing
things over from the Editor, use the XR Interaction Simulator instead (below).

- **Pin a region first:** Tools → Fusion → Realtime Settings → Fixed Region,
  for example `us`. Otherwise the two devices can land in different regions and
  never meet.
- **Internet Access:** Player Settings → Android → Internet Access → Require.

Order matters:

1. Keep the Quest awake. A sleeping headset pauses the app and Photon drops it.
   Run `adb shell am broadcast -a com.oculus.vrpowermanager.prox_close` (undo
   with `...automation_disable`, or reboot).
2. **Patch and Run** (or Build and Run) to the Quest with the Editor *not* in
   Play mode. Building stops Play mode and leaves the room.
3. Once the app is running in the headset, press **Play** in the Editor.
   Both Consoles should say `(2 in room)`. Each player has its own Console;
   the Quest's goes to Android Logcat.

### Moving the Editor player (XR Interaction Simulator)

One-time setup, Editor only (Quest builds are unaffected):

1. Package Manager → XR Interaction Toolkit → Samples → import
   **XR Interaction Simulator**.
2. Project Settings → XR Plug-in Management → XR Interaction Toolkit → tick
   **Use XR Interaction Simulator in scenes** and keep **Instantiate In Editor
   Only** ticked.

Controls in Play mode (click the Game view first):

| Do | Keys |
|---|---|
| Look around | Hold right mouse button and move the mouse (or arrow keys) |
| Move | W A S D, Q / E for down / up |
| Choose what you move | Tab cycles head → left controller → right controller; or H (head), `[` (left), `]` (right) |
| Grab (grip) | G |
| Trigger | T |
| Thumbstick | I J K L |
| Reset pose | R |

To hand something over: Tab to a controller, move it onto the object, press
G to grab, move it towards the headset player, and let them grab it.

With one headset you can check that a shared object syncs: pick it up in the
headset and watch it move in the Editor's Scene view, then drop it and check
it lands in the same place on both. A real hand-off needs a second pair of
hands: two headsets, or the XR Device Simulator (an XR Interaction Toolkit
sample) driving the Editor player.

## Vincent

Talking to Vincent and the Painted Bedroom's mirror scene are shared: see `docs/vangogh/README.md` →
Shared Vincent (`VincentLink`, `MirrorLink` on each avatar).

## The Starry Night

Same setup as the other scenes: `NetworkSession` joins `InnerFrame_StarryNight` by itself. Its objects are spawned at
runtime, so instead of `NetworkGrabbable` the scene is shared by `StarryNightLink` on each avatar, the same pattern as
`MirrorLink`: each player writes its own avatar's state, everyone reads it. See `docs/starry-night/README.md` → Two
players.

## Almond Studio

Same pattern as The Starry Night: `NetworkSession` joins `InnerFrame_AlmondStudio` by itself, and the scene, built at
runtime, is shared by `AlmondLink` on each avatar. See `docs/almond/README.md` → Two players.

## Not synced (yet)

- Hinged doors (`BedroomHingedDoor`) and anything that isn't a grab object.
- Objects created at runtime. Spawn those with `Runner.Spawn` from a
  prefab that has a Network Object.
- Voice: see `docs/voice/README.md` (push-to-talk with Photon Voice).
