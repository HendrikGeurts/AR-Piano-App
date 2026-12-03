# Clair de Lune: design notes

Mood: a moonlit marble terrace high on a cliff above a lake at night, wisteria, hydrangeas, lanterns,
a thinking statue in a small round temple, a lit château on a rock across the water. Blue and violet,
with warm lantern light. Mood images: the user's two AI images (arches + statue + lake + château).

## Decisions so far
- **Sky**: `Sky/Sky_ClairDeLune.png` (8192x4096, Blockade Labs, M3 Cinematic Realism, generated without a
  moon). Shot from a hilltop, so the lake lies far below: the terrace sits on a cliff edge. The first sky
  (moon too high and planet-like, no château) is archived in `D:\PianoMR Assets\ClairDeLune\sky_v1`.
- **Sky rotation 198° in Unity** (Skybox/Panoramic Rotation; 162° in the Blender previews, which turn the
  other way): open lake straight ahead and to the left, the château
  on its rock ahead-right (about 25-35° right, top right of the seated view). Previews:
  `tools/blender/previews/clairdelune_sky2_*.png`.
- **Our own moon** (not in the sky image): low, ahead-left, about 15° left and 12° up, so it is in the
  video frame. Real moon photo (public-domain NASA texture), glow that can follow the music, and a
  moonlight path on the lake below in line with it.
- **Piano frame**: `Models/PianoFrame.fbx` (tools/blender/piano_frame.py), black high-gloss lacquer; the
  note bars slide over the deck, off the terrace edge and out over the lake.
- No balustrade straight ahead (it would block the bars); balustrades, arches and the temple at the sides.
- Nothing tall ahead-right between 15° and 30°: that is where the château shows (the lanterns first stood
  there on the opening's posts and hid it; they are now on the lower landing only).
