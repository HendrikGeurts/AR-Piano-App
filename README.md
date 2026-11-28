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
 │  ├ NoteBarVisualizer ─► rising bars      │   └──────────────────────────────────┘
 │  └ Passthrough Cutout (box over keys)    │            ▲ loaded additively
 │ Theme Loader ── SongTheme ───────────────┼────────────┘
 └──────────────────────────────────────────┘
```

- **MidiInput** reads the piano. On the Quest it uses Android's MIDI API
  ([MidiBridge.java](PianoMR/Assets/Plugins/Android/MidiBridge.java)). In the Windows editor it
  reads any MIDI input, so you can play the real piano while previewing over Quest Link. In the
  editor the computer keyboard plays notes too: `A W S E D F T G Y H U J K` = one octave from C,
  `Z`/`X` change octave.
- **PianoCalibration** lines the virtual keyboard up with the real one: press the lowest key
  (A0), then the highest (C8), each with one index finger. Hand tracking samples your fingertip
  at the moment each note arrives. **Hold A0 and C8 together for 1.5 s** to calibrate again,
  for example after recentering the headset.
- **KeyboardCutout** is an invisible box over the keys that punches a hole into the virtual
  world. Passthrough shows through only there. Tune its margins on the `Passthrough Cutout` object.
- **NoteBarVisualizer** creates the bars. Colour, speed, width, tilt and an optional press effect
  all come from the **SongTheme**.
- **ThemeLoader** loads the song's environment scene. It moves the camera rig so the real piano
  lands on that scene's `PianoMount`. The environment itself never moves, so static batching and
  baked lighting work.

## First-time setup

1. **Unity Hub** → *Add project from disk* → select the `PianoMR` folder → open with 6000.2.8f1.
2. **Meta → Tools → Project Setup Tool** → Android tab → **Fix All**, then Apply All on the
   recommended items.
3. **Edit → Project Settings → XR Plug-in Management** → Android tab: tick **OpenXR** and the
   **Meta Quest** feature group. Under *OpenXR → Features*, enable **Hand Tracking Subsystem**,
   which calibration needs. Do the same on the Windows tab if you want to use Quest Link.
4. Open `Assets/PianoMR/Scenes/Core.unity` and press **Play**. With no headset, the *Editor
   Preview Camera* looks at the keyboard. Type on the computer keyboard to see bars rise.
5. **On the headset:** enable developer mode (Meta Horizon phone app), connect the Quest to the PC
   with USB, then *File → Build And Run*.
6. **Piano → Quest:** connect the piano's USB "to host" port (usually USB-B) to the Quest's USB-C
   port with a USB-B to USB-C cable. The Quest can't charge while that port is in use, so check
   your battery before a long recording session.
7. On first launch the app asks you to calibrate. The log (`adb logcat -s Unity`) prints the
   measured key height. Set each environment's `PianoMount` to that height so the virtual floor
   matches your real floor (the template uses 74 cm).

To rebuild the starter scenes, materials and default theme, use **PianoMR → Build Starter Scenes**.
This overwrites `Core.unity` and `Env_Template.unity`.

## Making a new song environment

1. Duplicate `Env_Template.unity` → `Env_<SongName>.unity`. Add it to *File → Build Profiles →
   Scene List*.
2. Build the world. Replace `PianoFrame (placeholder)` under `PianoMount` with this song's frame.
   The white and black key outlines drawn at the mount show where the real keys are. Keep the
   frame out of the key area, and leave a slot behind the keys for the bars to rise from.
3. *Create → PianoMR → Song Theme*. Set `environmentScene` to the scene name and pick colours,
   speed and tilt.
4. In `Core.unity`, select **Theme Loader** and assign the new theme.
5. While designing, open the environment scene additively next to Core (drag it into the
   Hierarchy). The loader uses an already-open scene as it is.

## Recording for YouTube

Use the Quest's built-in recording. Record a short test clip first, to check that the passthrough
keys show up in the video alongside the virtual world.
Record the piano's audio separately, either from its line out or with a microphone into your
DAW or phone. Then sync both in CapCut: one sharp note at the start of each take makes this easy.

## Still to decide

These came up while setting up and are not built yet:

- **Your hands and arms.** Only what is inside the cutout box shows the real world. Above the box,
  your arms disappear into the virtual scene. Options: a taller box, hand-shaped passthrough, or
  virtual hands.
- **Bar style.** For now it's flat, unlit colour: right hand / left hand split at middle C, and
  harder strikes look brighter. Glow, trails or particles can be added per theme. Bloom
  post-processing is expensive on Quest and can break passthrough.
- **Sustain pedal.** Pedal (CC64) events reach `MidiInput.ControlChange`, but nothing uses them
  yet. Bars could, for example, linger or glow while the pedal is down.
- **Camera framing.** Built-in recording follows your head. A steady or third-person shot would
  need a virtual camera plus mixed reality capture.
- **Picking a song in the headset.** Right now you switch themes in the editor and rebuild. An
  in-app picker would let one install hold every song.
- **Calibration that survives a recenter.** It is saved in tracking space today. Meta spatial
  anchors would remove the need to recalibrate.
