# Piano MR — notes for Claude

A Quest 3 mixed reality app: the user plays their real 88-key digital piano (USB MIDI into the
Quest). Passthrough shows only the real keys and hands, everything else is a virtual environment
themed per song, and each pressed key emits a flat bar that slides away along the floor into the distance. The
footage is recorded with the Quest's built-in recording for the user's YouTube channel. Every new
video = a new environment scene + SongTheme. README.md has the architecture and the user's workflow.

## Layout
- The repo lives at `D:/Projects/AR piano app` (moved off C:, which is nearly full; keep big files on D:).
- `PianoMR/` is the Unity project: Unity **6000.2.8f1** installed at `D:/Program Files/Unity/Hub/Editor/6000.2.8f1`
  (the only install with the Android module). URP, OpenXR 1.19, Meta XR Core SDK 209 (scoped registry
  npm.developer.oculus.com), XR Hands, new Input System only.
- Our code: `PianoMR/Assets/PianoMR/` (namespace `PianoMR`), Android MIDI plugin `PianoMR/Assets/Plugins/Android/MidiBridge.java`.
- Playable scenes = SongThemes listed in Scene Selection (`SceneSelection.cs`); each environment gets its own folder
  `PianoMR/Assets/PianoMR/Environments/<Name>/` (scene `Env_<Name>.unity` + its materials). `Default` is built by
  `Editor/DefaultEnvironmentSetup.cs`.
- 3D models are made by Python scripts for Blender 5.3 (`D:/Program Files/Blender Foundation/Blender 5.3/blender.exe`),
  run headless: `blender --background --factory-startup --python tools/blender/<script>.py -- <args>`. They export
  FBX into `PianoMR/Assets/PianoMR/Models/` (in keyboard space for the piano frame) and render previews to
  `tools/blender/previews/` to look at. `Editor/ModelImportSettings.cs` sets the import options and logs each
  model's bounds to the Editor log, which shows whether the axes came through right. Unity turns Blender
  (x, y, z) into (-x, z, -y), so scripts turn a mesh half round about Z before export. The piano frame is
  `tools/blender/piano_frame.py`, sized for the user's Korg B2.
- C: has almost no free space: run Blender bakes/renders with `TEMP` and `TMP` set to `D:/blender_tmp`, or Cycles'
  tile files fail to write and the bake comes out broken.
- `PianoMR/Assets/PianoMR/Editor/PianoMRSetup.cs` regenerates Core.unity, Env_Template.unity, materials and
  Theme_Default; it overwrites those two scenes, so don't rerun it once the user has edited them.

## New song environments
Follow `ENVIRONMENT-WORKFLOW.md`: step 1 is always ChatGPT concept-image prompts (one idea per prompt, starting with
its framing block) until the user picks one; log every attempt in the song's `DESIGN.md`. After that, one build step
per turn: Claude builds it, renders recording-angle previews, then stops for the user's review.
Editor menus for an environment go in its own submenu, `[MenuItem("PianoMR/Environments/<Name>/<Action>", false, <n>)]`,
with `<n>` numbering the items in build order.

## Conventions
- Keyboard local space: origin = front-left corner of the lowest key's top surface, +X along the keys,
  +Y up, +Z towards the fallboard. Meters. All key geometry goes through `KeyboardLayout` / `PianoKeyboard`.
- Environments never move at runtime; `ThemeLoader.Align` moves the camera rig root instead.
- MIDI messages are packed `status << 16 | data1 << 8 | data2` on every backend.
- Every note bar shader (one per song look if needed) includes `Shaders/NoteBarShape.hlsl`, the rounded bar shape
  that is the same in every theme: start from a copy of `NoteBar.shader` and change only the fragment colour
  (keep the include, `_CornerRadius`, the stencil blocks and the DepthOnly pass).
  A halo around the bars is a second material (`SongTheme.barGlowMaterial`, e.g. `NoteBarGlow.shader`): additive,
  no stencil, drawn on the bar mesh's halo-ring submesh via `GetNoteBarVertexPadded`.
  Light on the floor is a third optional material (`SongTheme.lightPoolMaterial`, `NoteBarLightPool.shader`) on a
  child of each bar placed at `lightPoolFloorHeight`; no realtime lights for bars.
- Black-key bars lie `blackBarLift` (4 mm) above white-key bars in every theme (`NoteBarVisualizer.BarLift`), so
  overlapping neighbours don't z-fight; anything placed per bar (light pools, particles) accounts for it.
- Keep code free of OVR types where possible (only the editor setup script uses them), so the SDK can be upgraded.

## Checking changes
Compile headless (the user must close the Unity editor first, or the project is locked):
```
"/d/Program Files/Unity/Hub/Editor/6000.2.8f1/Editor/Unity.exe" -batchmode -quit -projectPath "D:/Projects/AR piano app/PianoMR" -logFile <scratchpad>/compile.log
```
then grep the log for `error CS`.
While the user has the editor open, use the bridge instead (Editor/AgentBridge.cs, tools/unity_bridge.py): it runs
a menu item or static method in the open editor and prints what was logged, e.g.
`python tools/unity_bridge.py --refresh --menu "PianoMR/Environments/Mrs Magic/Grass"` (`--refresh` imports and
recompiles changed files first and reports compile errors; `--ping` checks it's there). Unity does less in the
background: if a request isn't picked up, ask the user to bring the editor to the front. On-device behaviour (MIDI over USB, hand tracking, passthrough
alpha) can only be checked by the user in the headset, so say so rather than claiming it works.
