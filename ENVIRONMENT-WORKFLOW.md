# How a new song environment is made

Every new video gets its own environment scene and SongTheme. We build it **step by step**: Claude does the work of
each step, then stops; you review it (in Unity, in the headset, or the preview renders) and adjust or ask for
changes. Only when you're happy do we go on to the next step.

## Step 1: the concept (always first)

Nothing gets built until there is a concept image you like.

1. Claude writes **one ChatGPT image prompt** for one idea for the song (setting, mood, palette, piano case, how the
   note bars look in it). Every prompt starts with the fixed framing block below, so the image matches what the
   Quest recording actually shows.
2. You generate it in ChatGPT and say what you think (or paste the image in the chat).
3. Not right yet? Claude writes the next prompt: a new idea, or a variation that keeps what you liked and changes
   what you didn't. Repeat until you find one you like.
4. Every prompt and your verdict go into the song's `DESIGN.md` under **Concept attempts**, so ideas aren't repeated
   and we can come back to an earlier one.
5. The chosen image is saved as `D:/PianoMR Assets/<Song>/concept.png` (originals and big files stay on D:, outside
   the repo). It is the target for every step after this.

### Framing block (paste at the start of every concept prompt)

> Square 1:1 image. First-person view of a pianist sitting at an 88-key digital piano, filmed by a VR headset with
> the head tilted about 30 degrees down towards the keys, about an 80-degree field of view. The pianist's hands and
> forearms rest on the keys. The keyboard runs across almost the whole width of the image, about 70-82% of the way
> down the frame; below it only the front of the piano case shows. The horizon / eye level is high, only about 17% down
> from the top edge, so only a thin band of sky shows: most of the image is the ground or floor between the piano and
> the horizon. Thin flat glowing note bars, one key wide, slide straight away from the keys at key height, over the
> ground into the distance.

Why: the recording is ~30° down with only ~10° visible above eye level (see `PlayerView` in each scene). An image drawn
looking straight ahead puts its best parts (sky, towers, the tops of things) outside the real video.

## Step 2: design notes and step plan

From the chosen concept Claude writes `PianoMR/Assets/PianoMR/Environments/<Song>/DESIGN.md`: mood, palette, what is
in the recording frame (the concept's horizon, landmarks and keys measured against the real recording angle, since
ChatGPT never gets it exactly right), what must be kept from the image, and the list of build steps for this world.
You check the plan before building starts.

## Step 3 and on: build, one step at a time

Usually: blockout (grey boxes at real size, to check scale and framing) → sky / view in the distance → ground and
main surfaces → the big props → smaller props → lighting and bake → piano case → note bars (look, halo, light on the
floor, particles) → atmosphere and last touches. The DESIGN.md plan says the order for each world.

A sky you can turn your head in: four overlapping ChatGPT paintings (ahead, right, left, behind; each made from a
canvas that already holds its neighbours' edges, so it continues them), stitched into one 360° sky by
`tools/sky_panorama.py` (see Mrs Magic's DESIGN.md). One painting mirrored round the circle shows extra suns.

For every step Claude:
- builds it: Unity editor menus, Blender scripts in `tools/blender/`, materials, textures. Each environment has its
  own submenu, **PianoMR → Environments → <Song> → ...**, with its items in build order (the step's menu goes
  below the previous step's). Numbers live in an easy-to-edit place (a layout file or the script's top) so changes
  are quick;
- renders a preview from the recording angle (`tools/blender/previews/`) and checks it against the concept first;
- tells you which menu to run and what to look at, then **stops** and waits for your review.

Your review: adjust things in Unity yourself, or tell Claude what to change. Each decision and its reason goes into
DESIGN.md under **Decisions so far**.

## Finishing

- The SongTheme (`Themes/Theme_<Song>.asset`) and the scene are in the build and in Scene Selection.
- Credits for any downloaded models or textures (e.g. CC BY) are listed in DESIGN.md for the video description.
- Commit when a step you're happy with is done.
