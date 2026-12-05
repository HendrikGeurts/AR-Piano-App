# Piano MR

A Meta Quest 3 mixed reality app for playing a real piano inside a virtual world. You see your
real keys and hands through passthrough. Everything else, including the piano's frame, is virtual
and changes for each song/video. Each key you press sends up a bar that grows while you hold it.

See [project-description.md](project-description.md) for the idea.

- **Unity project:** [PianoMR/](PianoMR/) (Unity **6000.2.8f1**, URP, Android)
- **Meta XR Core SDK 209** + Unity OpenXR 1.19 + XR Hands
- **Input:** digital piano (88 keys) over USB MIDI, plugged straight into the Quest

## How it works

```
 Core scene (always loaded)                     Env_<Song> scene (one per video)
 ┌──────────────────────────────────────────┐   ┌──────────────────────────────────┐
 │ OVRCameraRig + passthrough underlay      │   │ EnvironmentRoot                  │
 │ MIDI ─ MidiInput ─► note on/off events   │   │  └ PianoMount  ◄── real piano    │
 │ Piano Keyboard (calibrated to real keys) │   │       └ piano frame (virtual)    │
 │  ├ PianoCalibration                      │   │ world, lights, sky               │
 │  ├ NoteBarVisualizer ─► flat sliding bars│   └──────────────────────────────────┘
 │  └ Passthrough Cutout (box over keys)    │            ▲ loaded additively
 │ Theme Loader ── SongTheme ───────────────┼────────────┘
 └──────────────────────────────────────────┘
```

- **MidiInput** reads the piano. On the Quest it uses Android's MIDI API
  ([MidiBridge.java](PianoMR/Assets/Plugins/Android/MidiBridge.java)). In the Windows editor it
  reads any MIDI input, so you can play the real piano while previewing over Quest Link. In the
  editor the computer keyboard plays notes too: `A W S E D F T G Y H U J K` = one octave from C,
  `Z`/`X` change octave.
- **PianoCalibration** holds where the real keyboard is and how wide its keys are. It loads the
  result in every scene and puts the virtual keyboard on it. The result is stored relative to a
  Meta spatial anchor ([KeyboardAnchor.cs](PianoMR/Assets/PianoMR/Scripts/Piano/KeyboardAnchor.cs),
  the only runtime script that uses Meta SDK types), so it survives restarts and recenters.
  You make it in the **Calibration** scene (see below). Outside that scene, **hold A0 and C8
  together for 1.5 s** to jump to it.
- **KeyboardCutout** is an invisible shape over the keys that punches a hole into the virtual
  world. Passthrough shows through only there. By default it is a box tightly around the keys
  (tuned on the real piano); it can also follow the exact key shape, with the black keys sticking
  up. Adjust it in the **Passthrough** scene (below); the result is saved on the headset and used
  in every scene. Note bars are never hidden by it: their `PianoMR/NoteBar` shader marks them in
  the stencil, and the cutout skips those pixels. A theme's own bar material needs that shader (or
  its stencil block).
- **NoteBarVisualizer** creates the bars. Colour, speed, width, corner radius, stream height, slope and an optional
  press effect all come from the **SongTheme**. Every bar has the same rounded shape, drawn by
  `Shaders/NoteBarShape.hlsl`. A song's own bar look (gradients, glow, animation) is a copy of
  `NoteBar.shader` that changes only the colour part; the copy keeps the shape include, the stencil and
  the DepthOnly pass. If a bar shader lacks the shape, its bars come out square and the Console says so.
- **ThemeLoader** loads the song's environment scene. It moves the camera rig so the real piano
  lands on that scene's `PianoMount`. The environment itself never moves, so static batching and
  baked lighting work.

## Main menu (start scene)

`MainMenu.unity` is the first scene in the build. Passthrough shows everywhere, and a menu panel
follows your head: **Scene Selection**, **Test Mode**, **Calibration**, **Passthrough**, **Exit**. Point a controller
at a button and pull the trigger. Or move the highlight with either thumbstick and press A / X
(or click the stick). When the Quest puts an idle controller to sleep and switches to hand
tracking, point with that hand and **pinch** (thumb and index) to click. Hand rays only appear
while you point at the panel, so they stay out of the way while you play. In the editor without a headset, use the mouse, or the arrow keys + Enter.
The buttons load the scenes `SceneSelection`, `TestMode` and `Calibration`. Until those exist,
the menu says "isn't built yet". Rebuild it with **PianoMR → Build Main Menu Scene**, which
overwrites only `MainMenu.unity`. **PianoMR → Rebuild All Menu Scenes** regenerates all the generated menu scenes at once. Core and the environments are left alone.

## Scene Selection

Main menu → **Scene Selection** lists every scene you can play in, one button per **SongTheme**
(the list scrolls once there are more than fit). Pressing one loads Core with that theme, and
Core loads the theme's environment around your real keys: everything is virtual except the keys.
While playing, **hold B or Y for a second** (Escape in the editor) to go back to the main menu.

The list lives on the panel's `SceneSelection` component. **PianoMR → Build Scene Selection
Scene** rebuilds `SceneSelection.unity` and fills the list with every SongTheme in the project
(Theme_Default first). Run it after adding a theme, or drag the theme into the list yourself.
The button shows the theme's `displayName`.

### The Default scene

`Assets/PianoMR/Environments/Default/Env_Default.unity`, listed as **Default**: a plain, calm
world (soft sky, a floor that fades into haze, one sun, a low round platform) with a simple
satin-black digital-piano case around the keys. Behind the keys is a flat deck just below key
height, and the flat note bars (level with the keys) slide out over it into the distance. **PianoMR → Environments → Default → Build Default Environment**
(re)builds it and points `Theme_Default` at it; it asks before overwriting your edits.

## Calibration scene

Main menu → **Calibration**. Passthrough shows everywhere, and thin cyan outlines show where the
app thinks your keys are.

1. **Press the keys.** Put the controllers down. Press A0, C2, C4, C6 and C8 one after another
   with one index finger, and hold each one briefly. While each key is held, hand tracking samples
   your fingertip. All presses are then fitted together to get position, angle and key width.
   From the second key on, the outlines appear, and the next key to press lights green.
2. **Fine-tune by eye.** Pick up the controllers and line the outlines up with your real keys:
   left stick moves, right stick moves up/down and turns, **grip + right stick up/down** changes
   the key width. Keys you play light up orange, so you can check. Point at **Done**.
3. **Saved.** The calibration is anchored to the room. If the piano stays where it is, you won't
   need to calibrate again. When you come back, the scene offers **Fine-tune** or **Start over**.

In the editor without a headset, the computer keyboard plays the keys (Z/X change octave). The
wizard then pretends your finger hit the key where the scene put the keyboard. Arrow keys,
PageUp/PageDown, `,` `.` and `-` `=` fine-tune.
Rebuild the scene with **PianoMR → Build Calibration Scene**. That command also turns on
*Anchor Support* in the Meta project config.

## Passthrough scene

Main menu → **Passthrough**. You sit at your keys inside an environment (the last scene picked in
Scene Selection, else Default), exactly as when playing, with the cyan key outlines on. The panel
has three pages; the top row (**Page**) switches between them.

- **Move** between rows with the thumbstick (up/down) or by pointing.
- **Press** a row (trigger or A / X) to edit it. The row gets `<  >` marks, the highlight is
  locked on it, and the stick **left / right** changes the value (tap = small step, hold = faster).
  **Press again** to finish; only then can you move to another row. Toggle rows switch with one
  press. In the editor: arrow keys and Enter.

**Keyboard page:** *Shape* (box around the keys, the default tuned on the real piano: front -4 mm,
back -2 mm, sides +4 mm, height 0, depth 28 mm; or exact keys with raised black keys), the five
edges, *Move* left/right, closer/away, down/up, and *Key outlines*.

**Hands page:** *Hands show through* and *Hand margin*. With hand tracking on (controllers put
down), your real hands and a bit of forearm show through the virtual world wherever nothing
virtual is in front of them. The margin makes the hole a little larger than your hand, so fast
moves don't clip your fingertips; lower it if you see a halo of room around your hands.

**Colour page:** grades the passthrough image (real keys and hands) so it fits the virtual world.
- *Match scene lighting* (automatic): measures the light that falls on the keys in the current
  environment (ambient + sun) and tints and brightens/darkens the passthrough the same way, so a
  sunset scene makes the keys warm and a night scene makes them dim. The number shows the
  scene's exposure change in stops.
- *Brightness, Contrast, Saturation, Warmth*: fixed corrections for the Quest camera, whose image
  is darker, flatter, less saturated and warmer than the virtual world. The defaults (+0.3 stops,
  +15 %, +15 %, cooler 30 %) come from the first Default-scene recording.

**Save** keeps all pages for every scene and goes back to the menu, **Reset** restores the
defaults of the page you're on, **Cancel** (or holding B / Y) leaves without saving. Rebuild with
**PianoMR → Build Passthrough Scene**.

How it works: [HandPassthrough.cs](PianoMR/Assets/PianoMR/Scripts/Piano/HandPassthrough.cs) builds
a rough hand shape from the XR Hands joints every frame and renders it with the
`PianoMR/HandPassthrough` shader (material in `Resources/`), which fades the virtual image to
transparent there with soft edges. [PassthroughGrade.cs](PianoMR/Assets/PianoMR/Scripts/Piano/PassthroughGrade.cs)
builds a colour lookup table that the Quest applies to the camera image before mixing it with the
virtual world (so it shows in recordings too); it re-measures each time an environment loads.
ThemeLoader adds both to every song scene.

## Test Mode scene

Main menu → **Test Mode**. Passthrough shows everywhere, with the calibrated key outlines on your
piano. Every key you play sends up a note bar (the same `NoteBarVisualizer` and default theme as
Core), so you can check that each bar comes out right behind its key. **Light played keys**
also lights each played key orange, in the shape of its visible top. The panel shows the last
key played (name, MIDI number, velocity), the MIDI connection status, and a warning if the room
anchor wasn't found. Holding A0 + C8 also jumps to Calibration. Rebuild with
**PianoMR → Build Test Mode Scene**.

## First-time setup

1. **Unity Hub** → *Add project from disk* → select the `PianoMR` folder → open with 6000.2.8f1.
2. **Meta → Tools → Project Setup Tool** → Android tab → **Fix All**, then Apply All on the
   recommended items.
3. **Edit → Project Settings → XR Plug-in Management** → Android tab: tick **OpenXR** and the
   **Meta Quest** feature group. Under *OpenXR → Features*, enable **Hand Tracking Subsystem**,
   which calibration needs. Do the same on the Windows tab if you want to use Quest Link.
   **Keep HDR off** in the URP assets (`Assets/Settings/*_RPAsset`). With HDR on, URP renders
   without an alpha channel, so passthrough turns grey. **PianoMR → Fix Passthrough Rendering**
   turns it off, and Android builds warn about it.
4. Open `Assets/PianoMR/Scenes/Core.unity` and press **Play**. With no headset, the *Editor
   Preview Camera* looks at the keyboard. Type on the computer keyboard to see bars slide away.
5. **On the headset:** enable developer mode (Meta Horizon phone app), connect the Quest to the PC
   with USB, then *File → Build And Run*.
6. **Piano → Quest:** connect the piano's USB "to host" port (usually USB-B) to the Quest's USB-C
   port with a USB-B to USB-C cable. The Quest can't charge while that port is in use, so check
   your battery before a long recording session.
7. Calibrate once from the main menu. The fine-tune screen shows the key height above the floor,
   and the log (`adb logcat -s Unity`) prints it too. Set each environment's `PianoMount` to that
   height so the virtual floor matches your real floor (the template uses 74 cm).

To rebuild the starter scenes, materials and default theme, use **PianoMR → Build Starter Scenes**.
This overwrites `Core.unity` and `Env_Template.unity`.

## Making a new song environment

1. Duplicate `Env_Template.unity` (or `Env_Default.unity`) → `Env_<SongName>.unity`. Add it to *File → Build Profiles →
   Scene List*.
2. Build the world. Replace `PianoFrame (placeholder)` under `PianoMount` with this song's frame.
   The white and black key outlines drawn at the mount show where the real keys are. Keep the
   frame out of the key area, and keep the frame behind the keys below key height (or raise the theme's `streamHeight`) so the
   flat bars can slide out over it into the distance.
3. *Create → PianoMR → Song Theme*. Set `environmentScene` to the scene name and pick colours,
   speed, stream height and slope.
4. Add the theme to Scene Selection (**PianoMR → Build Scene Selection Scene**, or drag it into
   the list). To try it straight from Core in the editor, assign it on **Theme Loader** instead.
5. While designing, open the environment scene additively next to Core (drag it into the
   Hierarchy). The loader uses an already-open scene as it is.

## Menu inside a song scene

In a song scene (Core with an environment), **pull a controller trigger** (Tab in the editor) to
show the menu. It stands upright right behind the keys, where the note bars come out. It's built
as `Resources/PlayMenu.prefab` (**PianoMR → Build Play Menu**) and ThemeLoader adds it, so
Core.unity doesn't need rebuilding.

- **Colour:** the passthrough grading rows from the Passthrough scene's Colour page, adjusted while
  you see the scene. **Save** keeps them for every scene, **Back** undoes the changes.
- **Record a take:** see below.
- **View:** switches to **room view** (the real room everywhere, no environment or bars) and back.
- **Close** hides the menu again.

## Recording for YouTube

Video: the Quest's own recording (it is the only thing that can capture the real keys and hands).
MIDI: recorded by the app, take by take, because the piano can only be plugged into the headset.

**Before a session** (and after every headset restart), with the USB cable in, double-click
`tools/Quest Session Setup.bat`. It
- switches adb to **Wi-Fi**, so the PC can still reach the headset once the piano takes the USB port
  (the headset drops Wi-Fi while asleep; the script reconnects to the last address once it's awake);
- sets the Quest's recorder to a **1920x1920 square** at up to 40 Mbit/s (tested: 1920x1920, 30 fps,
  H.265, about 24 Mbit/s average). Crop it to **16:9 (1920x1080)** or **9:16 (1080x1920)** in CapCut.

**After a session**, `tools/Copy MIDI Takes.bat` copies new MIDI takes to
`D:\PianoMR Takes\<date>\` (skips takes already copied), over the cable or Wi-Fi.

1. Start the Quest's video recording.
2. Trigger → **Record a take**. A countdown (*Take 3 · 3, 2, 1*) shows above the keys, so you can
   find the take in the video later, then a **beep** marks time 0 of the MIDI file.
3. Play. To stop: a controller **trigger or A / X**, or **hold the three lowest keys** (A0, A#0,
   B0) for a moment. The stop gesture itself is cut off the recording.
4. **Keep** saves the take, **Start over** starts a new take straight away, **Discard** drops it.

Kept takes are Standard MIDI Files (`.mid`): notes, velocities and the sustain / soft / sostenuto
pedals, timed with Android's exact arrival time of each MIDI message (not the frame time). They
are saved on the headset in `Android/data/com.pianomr.app/files/Recordings/`
(`PianoMR_<date>_<time>_take<n>.mid`); with the Quest plugged into the PC, open it like a USB
drive. The file is 120 BPM with the beep at time 0, so in a DAW or CapCut line its start up with
the beep in the video.

**Audio from the MIDI file:** load the `.mid` into a DAW (Reaper, Cakewalk, GarageBand...) and play
it through a piano plugin (free: Spitfire LABS Soft Piano, Salamander Grand; paid: Pianoteq,
Keyscape), or send it back to your own digital piano over USB and record its line-out, which
gives your piano's exact sound with your exact timing and dynamics. Then sync it to the video by
the beep. Or record the piano's line-out while playing, as before, and sync that.

### Room-view takes: real hands, virtual world added on the PC

Live hand passthrough lags behind fast fingers. Instead you can play in **room view** (Play menu →
**View**), where the headset shows your whole real room, and add the virtual world afterwards:

1. Start the Quest's video recording, switch to room view, record takes as usual. While a take
   records, a **sync strip** (a row of black and white squares with a green and a magenta square at
   its ends) shows at the top of your view. It spells out the app's frame number in every video
   frame. Kept takes also save `<take>.frames.csv` (your eye positions, every frame) and
   `<take>.take.json`.
2. Copy the takes (`tools/Copy MIDI Takes.bat` copies the new files too) and the Quest video
   (`Oculus/VideoShots` on the headset) to the PC.
3. Unity: **PianoMR → Render Take**. Pick the take's `.mid` and the Quest video, press **Find the
   take in the video** (reads the strip in every frame: which app frame, so which head pose and which
   moment of the MIDI, and the video's exact framing), then **Render the clips**. Next to the take:
   - `.real.mp4`: the take cut out of the Quest video, with its sound;
   - `.virtual.mp4`: the virtual world filmed from your left eye in every frame, same size and framing;
   - `.matte.mp4`: white where the headset would show the real keys (the keyboard hole);
   - `.check.mp4`: the two mixed 50 / 50, to check the alignment.
   All have the same size, frame rate and frame count. In CapCut put `.virtual` at the bottom and
   `.real` on top, and cut out your hands and the keys.

If the bars and your fingers don't start together, change **MIDI offset** in the window (Preview
shows it) and render again.

## Still to decide

These came up while setting up and are not built yet:

- **Your arms.** Hands and a short piece of forearm show through with hand tracking (see the
  Passthrough scene); the rest of your arms still disappears into the virtual scene. Hand tracking
  has no elbow joints, so longer arms would need body tracking.
- **Bar style.** For now it's flat, unlit colour, one colour for every bar (no left/right hand split), and
  harder strikes look brighter. Glow, trails or particles can be added per theme. Bloom
  post-processing is expensive on Quest and can break passthrough.
- **Sustain pedal.** Pedal (CC64) events reach `MidiInput.ControlChange`, but nothing uses them
  yet. Bars could, for example, linger or glow while the pedal is down.
- **Camera framing.** Built-in recording follows your head. A steady or third-person shot would
  need a virtual camera plus mixed reality capture.
- **Picking a song in the headset.** Right now you switch themes in the editor and rebuild. An
  in-app picker would let one install hold every song.
