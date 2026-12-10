# The ending film

A 59.5-second film of Vincent's life told through the four paintings, ending on Almond Blossom and "There is nothing
more truly artistic than to love people." Owner: Serena. It touches the Gallery (Cici) only through a runtime-spawned
button. The Gallery scene is not changed.

## When it plays

| | Follow Vincent (guided), or no mode chosen | Explore Freely (free), chosen in the Gallery |
|---|---|---|
| End of Almond Studio | **Plays by itself**, once per session, after Vincent shows you Almond Blossom on his easel. Watching it from the Gallery button first doesn't use this up | Not played. A last look at his easel (`leaveAfterPainting`, 8 s, or the trigger after 3 s), then the usual way out (the window, the cream) |
| Gallery | "Watch Vincent's story" under Almond Blossom, to watch it again | "Watch Vincent's story" under Almond Blossom, to watch it whenever you like |

The epilogue card at the end of Almond Studio is gone (2026-12-03): the film tells what became of the painting.
`AS_EpilogueView` stays in the code only because `WorldPanelChecks` still builds one.

### Follow Vincent, the last minutes

Paint the tree → it blooms → Vincent turns to his easel, Almond Blossom grows in ("Come, look.") → you look at it →
the studio fades to a canvas's cream → **the film** → its screen fades, the cream stays → the Gallery comes out of
the same cream in front of the blank frame → Almond Blossom comes through on it (#226) → open **Menu → My Visit** for your souvenir after finishing all four activities.

From the film's cream there is no last look at the window: the cream is already up, so the studio goes straight
to the Gallery (`AS_Game.Leave`, `filmEnded`). Back to Gallery from the menu during the film does the same.

## How it is shown (`Assets/Shared/Ending/Runtime/VG_EndingFilm.cs`)

- The room fades to **black**, as in a cinema (a sphere round the eyes, following your position). The screen
  (3.8 × 2.14 m, about 65° wide) appears 3 m in front of where you were looking and **stays there** (it does not
  follow the head). At the end of Almond Studio the black turns into a canvas's cream as the film's last frame (the
  cream paper) fades, and the Gallery comes out of that cream; from the Gallery button the black fades back to the room.
- **Skip button: hold the trigger (either hand) for 1.2 s.** A button under the screen, on the dialogue box's dark
  plate, says "Hold the trigger to skip" (in the Editor: "Hold Space to skip"; not E or the mouse, which in the
  Gallery also press what is behind the film). It fades in after 3 s, or at once when you press, and a chrome-yellow bar along its foot fills while you
  hold; full, the film skips. A trigger already held when the film starts does not count until it has been released.
  The trigger is read through the Input System, bound as Almond Studio and Starry Night bind it, with the XR
  InputDevices fallback (2026-12-09: before this, the hint showed but holding did nothing for Serena).
- The picture has no sound. Its music (`InnerFrameEndingMusic.ogg`) plays from an AudioSource kept within 0.1 s of
  the picture, as the Entrance does with its handwriting. The scene's music (`EntranceAudioDirector`) goes quiet
  under it and comes back after.
- Draw order 4500–4502: above every world panel (4000), so captions and wall labels don't show through, and below
  SceneFader (5000), so a scene change still covers it. While it plays, Almond Studio's own trigger is blocked.
- One film at a time, on each headset. Nothing is networked.

## The Gallery button (`VG_EndingFilmPlaque.cs`)

When the Gallery loads, it creates a dark plate reading "Watch Vincent's story", 4 cm above
Almond Blossom's wall label (`Cici Artwork Cards/<painting> Introduction`), centred on it and in its plane, found
from the label's own corners. There is no room under the frame (its bottom edge is 1.13 m, the wainscot rail 1.03 m)
or under the label (1.2 × 0.85 m round 1.45 m). Without a label it goes under the frame and logs a warning.
It is shown only once the painting is there (`GalleryPainting.Blank` is false, so not during the reveal), and not
while the film plays. Point and pull the trigger (XRI UI, the controller's own 2 m ray: walk up to it).

## Files

| File | What |
|---|---|
| `Assets/Shared/Ending/Resources/Ending/InnerFrameEnding.mp4` | The picture, 1920×1080, 30 fps, H.264 High 4.1, BT.709 tagged, no audio, 26 MB (LFS) |
| `Assets/Shared/Ending/Resources/Ending/InnerFrameEndingMusic.ogg` | Its music, 59.5 s, Vorbis (LFS). Credit: "Adrift Among Infinite Stars" by Scott Buckley, CC BY 4.0 |
| `Assets/Shared/Ending/Runtime/VG_EndingFilm.cs` | The player |
| `Assets/Shared/Ending/Runtime/VG_EndingFilmPlaque.cs` | The Gallery button |
| `Assets/AlmondStudio/Scripts/AS_Game.cs` | Plays it in Follow Vincent mode, leaves from its cream |
| `Assets/GalleryWelcome/Runtime/GalleryExperience.cs` | `EndingFilmSeen` (this session) |
| `Assets/Entrance/Runtime/EntranceAudioDirector.cs` | The scene music goes quiet under the film |

To change the film itself: re-render it (the script and render code are kept with the team's project notes), then
replace the two files under `Resources/Ending` with the same names. Keep the picture without a sound track.

## Please test (Unity 6000.3.23f1, then Quest)

1. Clear PlayerPrefs. In the Gallery choose **Follow Vincent**, follow the gold trail and play through (or enter
   Almond Studio from Starry Night's Follow). Pressing Play directly in AlmondStudio (no mode chosen) also plays it.
2. Paint the tree. After "Come, look." and the painting on his easel: the room goes black, then the film with its music, the
   studio music gone.
3. Hold the trigger: the film skips after about a second. Without skipping, it ends on the cream paper, and the black turns cream.
4. Either way, the Gallery comes out of the cream in front of the blank frame and Almond Blossom comes through.
   No window look in between, and no epilogue card.
5. Above Almond Blossom's wall label, "Watch Vincent's story": the film plays in front of you, then the Gallery comes back and its
   music returns.
6. Explore Freely: Almond Studio ends with the last look and the window, and no film.
7. On Quest: the picture is sharp and plays smoothly, the music stays in step to the end, and the screen sits at a
   comfortable distance.
