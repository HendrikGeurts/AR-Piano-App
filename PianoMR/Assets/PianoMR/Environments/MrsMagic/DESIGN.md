# Mrs Magic (Strawberry Guy): design notes

Song: dreamy, warm, nostalgic baroque/indie pop. Built by the workflow in `ENVIRONMENT-WORKFLOW.md` (repo root).
**Current stage: all build steps done; finishing** (a Play-mode check, a test in the headset, commit). Step 9 done: the note bars, see-through glass with stronger sparkles, approved 2026-12-06 ("Looks good"). Step 8 done: the piano case, painted porcelain with the six ChatGPT ornaments, approved 2026-12-04 ("looks good"). Step 10 done (taken before steps 8 and 9 at the user's request): the atmosphere, approved 2026-12-04 ("It looks sooo beautiful, next step"). Step 7 done: the light, approved 2026-12-04 ("okay, now lets move on"). Step 6 done: the wildflowers, built in code and made more realistic, approved by the user 2026-12-04 ("looks good"). Step 5 done: the meadow ground (terrain and textures) and the swaying grass and weeds (third try) approved by the user 2026-12-04. Step 4 done: the 360 sky stitched from four paintings, and the cloud sea under the summit as real volumetric clouds (PC renders only), colour and motion approved.

## Concept: a floating cloud meadow at sunset (chosen 2026-12-04)

Target image: `D:/PianoMR Assets/MrsMagic/concept.png` (ChatGPT, prompt in attempt 2 below).
A small hilltop meadow full of pastel wildflowers, floating high above a sea of pink and lilac clouds. The sun sits
on the cloud horizon a little right of centre and lights everything from behind: golden rims on grass and petals,
a warm haze. Glowing bars glide out over the flowers, over the meadow's rounded crest and on out over the clouds.
Mood: a daydream, romantic, a little magical, warm 1970s-film softness.

Palette (from the image): sunset peach #FFB27A, blush pink #F7C6D0, lilac cloud #C9B6E4, lavender shadow #8E7BB8,
sun gold #FFE0A0, meadow green #6E7F3A (warm, sun-washed), cream case #F3E6D2, gold trim #C9A15A.

### What the concept shows, measured against the real recording frame
(Recording: head ~30° down, 80° field of view, eye level 17% from the top; see PlayerView.)
| In the concept | Where in the image | Angle from eye level | What we build |
|---|---|---|---|
| Sun and cloud horizon | 10% from top | about +4° | The real video has eye level at 17%, so it shows a slightly wider band of sky than the concept: sun on the horizon, ~12° right of centre, inside the frame. |
| Cloud sea in front of the meadow | 14-20% | 0° to -3° | A sea of cloud tops well below us, reaching to the horizon. |
| Meadow crest | ~21% | about -4° | The meadow rises a little to a rounded crest about 12 m ahead, barely above the piano's ground, then drops away out of sight. |
| Keys | 68-85% | -47° to -60° | Matches the real frame (69-82%). |

Things to keep from the concept:
- The ground between the piano and the crest is most of the video: tall grass and dense flowers close by
  (pink cosmos, red poppies, daisies, purple lupine/lavender spikes, dandelion clocks), getting finer towards the crest.
- A slightly clearer lane straight ahead where the bars run: flowers there stay below the bars (bars fly at key
  height, 0.74 m), so nothing pokes through them.
- Backlight: the sun is low and ahead, so grass, petals and dandelion clocks glow at their edges and the ground in
  front of us is in soft warm shade.
- Floating dandelion seeds, a few petals and small golden fireflies in the air.
- Bars: milky, see-through glass in lavender-pink with a warm peach-gold glow, brightest at the keys, with a soft
  halo; they glide over the flowers and on past the crest into the clouds (so they need to fly 15+ m).
- Piano case: ivory/cream painted wood, gold trim, painted pink rose garlands, a gold ornament in the middle of the
  rail behind the keys and on the key slip. The rail behind the keys must stay low (like Bell Tower's 1.5 cm deck)
  or the bars slide into it.

## Step plan
Each step: Claude builds it, renders a preview from the recording angle next to the concept, then stops for review.

3. **Blockout**: the meadow's ground shape (a mountain summit: flat around the piano, edge ~8 m ahead (v2), falling
   away behind it and at the sides), the cloud sea level, the sun position, the piano stand-in, PlayerView. Check the
   crest line, horizon and sun against the concept. (Replaces the rejected sunroom blockout: `Editor/MrsMagicBlockout.cs`
   and `Blockout_Layout.json` get rewritten for the meadow.)
4. **Sky and cloud sea**: a sunset sky painted to match the concept (backdrop like Bell Tower's), and layers of soft
   clouds below the crest so the clouds have depth when the head moves.
5. **Meadow ground**: the terrain mesh, a warm grass texture, and dense grass blades that sway in a breeze.
6. **Flowers**: cosmos, poppies, daisies, lupine/lavender and dandelion clocks, made in Blender, scattered thickest
   close to the piano and at the sides, with the low lane for the bars; swaying with the grass.
7. **Light**: low backlight sun, golden rim light, warm haze/fog, bake.
8. **Piano case**: cream painted wood with gold trim and rose garlands, built around the Korg B2 like Bell Tower's.
9. **Note bars**: the milky lavender-pink glass look with the warm core, halo, light on the flowers below, particles.
10. **Atmosphere**: dandelion seeds, petals and fireflies drifting in the air.

Watch-out: thousands of grass blades and flowers are heavy for the Quest. The videos are rendered on the PC
(room-view workflow), so the PC version can be dense; the headset version may need fewer blades/flowers.

## Concept attempts
1. Golden-hour sunroom: an old sunlit room, curtains, floorboards, bars out through open French doors. A blockout was
   built first (never run in Unity) and rejected; a concept prompt was written later. Not chosen.
2. **Floating cloud meadow at sunset: chosen.** Prompt:
   > (framing block from ENVIRONMENT-WORKFLOW.md) Setting: a dreamy little meadow on a hilltop that floats high
   > above a sea of soft pink and lilac clouds at sunset. The piano stands in tall grass full of pastel wildflowers
   > (cosmos, poppies, daisies, lavender, cornflowers). The meadow runs about 8 meters ahead of the piano and ends in a
   > soft, rounded grassy edge where it drops away; beyond it the cloud sea stretches to a glowing peach horizon, with
   > the low sun just touching it. Dandelion seeds, tiny petals and a few fireflies drift through the warm light.
   > Gentle haze, soft bloom, the warm grain of 1970s film: nostalgic, romantic and a little magical, like a daydream.
   > The note bars are soft peach light fading to lilac at their far ends, with rounded corners and a faint halo; they
   > hover just above the flowers, light up the petals beneath them, and float on past the meadow's edge out over the
   > clouds. Several bars of different lengths, spaced like notes being played. The piano case is vintage
   > white-painted wood with delicate gold trim and small painted flowers, fitting the pastel world. Palette: blush
   > pink #F7C6D0, lilac #C9B6E4, peach #FFD3A5, pale sky blue #BFD9F2, warm gold light. Photorealistic magical
   > realism. No text, no sheet music, no other people or instruments.
3. The magician's old theatre: empty 1920s stage, spotlight, footlights, velvet seats, floating cards. Not chosen.
4. Water-lily pond at dusk: wooden dock, glowing lilies, mirrored pastel sky, ripples behind the bars. Not chosen.
5. Empty fairground at twilight: boardwalk, a carousel turning by itself, string lights, candy-floss sky. Not chosen.

## Decisions so far
- Concept: the floating cloud meadow (attempt 2). Plan approved by the user 2026-12-04.
- **Blockout** (step 3): PianoMR → Environments → Mrs Magic → Build Blockout (Editor/MrsMagicBlockout.cs). The first
  run copies Env_Default to Env_MrsMagic (own LightingSettings_MrsMagic, PlayerView (0, 1.2, 0) rot X 30), adds it
  to the build, makes Theme_MrsMagic (pale pink bars, Speed 0.8, Max Distance 30, temporary) and rebuilds Scene
  Selection; later runs only replace Environment/World/Blockout. Numbers live in `Blockout_Layout.json`.
  - Ground and flower stand-ins: `tools/blender/meadow_blockout.py` → Models/MrsMagic_MeadowBlockout.fbx (world
    space, ~22k ground triangles, ~30k flower triangles).
  - **Ground v2: a mountain summit** (user, after v1: "too flat, you can't tell you're on a mountain and you can't
    see the clouds well"). v1 was a broad oval rising to a crest 13 m ahead (4° below eye level, like the concept).
    v2: an almost flat top round the piano (falls 0.2 m by 7 m), then a rounded shoulder and steep flanks; the
    flanks fall away faster at the sides (x scaled 0.6) and a little behind you (0.8). Straight ahead the edge is
    ~8 m out, 10° below eye level (28% from the top of the recording, the concept had 21%), and lower towards the
    frame's sides, so the summit reads as a dome with clouds all round it.
  - Flower stand-ins (balls on spikes: pink cosmos, white daisies, purple lupines, red poppies): 300 clumps, densest
    round the piano, taller near it (up to ~0.95 m), shorter towards the crest; in the bar lane (|x| < 1 m ahead)
    their tops stay 10 cm under the bars (0.74 m).
  - Clouds (v2, raised so they fill more of the frame): a cloud-sea slab with its top at y -13 (1.8 km, inside the
    1000 m far clip with fog), puffs hugging the mountain's flanks 20-45 m out (tops 3-7 m below the summit, seen
    over the edge at the frame's sides), more 90-360 m out. Three far peaks rise through the clouds 560-780 m out
    (tops ~3° above the horizon) for scale. All stand-ins until step 4.
  - Sun Euler (4, 192, 0): 4° up, 12° right of ahead, shining towards you; procedural sunset sky, pink-peach linear
    fog 60-850 m, warm trilight ambient. Realtime for now.
  - Preview vs concept: `tools/blender/previews/mrsmagic_meadow_vs_concept.png` (v2: edge ~28% from the top in the
    middle, lower at the sides, sun ~10%, a wide band of clouds between).
- **Sky and cloud sea** (step 4), the plan:
  - Part 1, the far view: a painting of the sky and the cloud sea (ChatGPT, with concept.png attached for style; the
    prompt is below), on a curved screen 400 m out round the eye, 110° wide, horizon at eye level and 40% up the
    painting (so it covers -27° to +37.5°); the 360 sky is the same painting mirrored round the rest of the circle
    (4096 wide; past the screen's edges and in reflections). Fog = the painting's haze. The far peaks are in the painting,
    so the blockout's stand-in clouds and peaks get switched off. Same machinery as Bell Tower's backdrop, now shared:
    `Editor/SkyBackdrop.cs` (Bell Tower's menu uses it too) and `tools/blender/sky_backdrop.py` (now takes --env/--name).
    Why a painting: ChatGPT matches the concept's look best (Bell Tower: the user preferred the painting over a Blockade
    Labs panorama), and the PC here (GTX 1050) is too slow for rendering volumetric clouds in Blender.
    Once the painting is saved as `D:/PianoMR Assets/MrsMagic/sky_painting.png`:
    `blender --background --factory-startup --python tools/blender/sky_backdrop.py -- --image "D:/PianoMR Assets/MrsMagic/sky_painting.png" --env MrsMagic --name MrsMagic --width-deg 110 --horizon 0.4 --pano-width 4096 --zenith-gain 0.9 --ground-gain 1.0 --haze-x 0.1 0.9`
    then PianoMR → Environments → Mrs Magic → Place Sky Backdrop (since replaced, see below). Line the sun light up with the painted sun
    (`sunEuler` in Blockout_Layout.json, or the backdrop's yaw).
    The previews (`meadow_blockout.py`) use the 360 sky automatically once it exists.
  - **Part 1 done** (2026-12-04): `D:/PianoMR Assets/MrsMagic/sky_painting.png` (ChatGPT, 1536 x 1024) →
    Backdrop/Backdrop_MrsMagic.png + Sky/Sky_Backdrop360.png (4096). Measured on the painting: horizon (the cloud sea's
    far edge) at row 575 = 43.8% up (`--horizon 0.438`; it covers -29° to +36°), the sun at 61.8% across and 27 px
    above the horizon = 13° right, 2° up, so the sun light is now Euler (2, 193, 0) (was (4, 192, 0)). Far peaks at
    about -31°, +33° and +44°. Haze just above the horizon #F9946B (orange; the fog colour).
    Preview: `tools/blender/previews/mrsmagic_sky_vs_concept.png`.
  - **Full 360 from four paintings** (user 2026-12-04: the mirrored copies put extra suns at the far left and right
    when you turn your head). ChatGPT can't extend an image pixel for pixel (it repaints), so each new painting
    repeats the neighbour's edge and sky_backdrop.py cross-fades them over 20° of overlap. Four 110° paintings at the
    same scale and horizon (43.8% up): front (the existing one, -55° to +55°), right (+35° to +145°), left (-145° to
    -35°), behind (+125° to +235°, overlapping right and left). Right and left are made from the front painting;
    behind is made with the right and left ones attached. Away from the sun the sky turns lavender-blue with a pink band
    above the horizon (the Belt of Venus) and the clouds are lit pink instead of gold.
    Prompts: see the chat of 2026-12-04 (right / left now, behind after them). Save as sky_right.png, sky_left.png,
    sky_behind.png next to sky_painting.png.
    Matched against the front painting (correlation search over position, scale and horizon height):
    - sky_right.png: a near-perfect continuation (correlation 0.96), scale 1.0, covers +20.5° to +130.5°, horizon row 574.
    - sky_left.png (kept as sky_left_try1.png): didn't continue the front's edge (correlation 0.56; ChatGPT painted a
      new composition with a look-alike peak). Redone from a canvas instead: canvas_left.png = the front painting's
      first 23° (321 px) on the right edge of a white 1536 x 1024 canvas, which ChatGPT fills in; it then covers -142°
      to -32°. The view behind will be made the same way: a canvas with the right and left paintings' edges, so it
      covers about +119° to +229° with ~11° of overlap on each side.
    - sky_left.png (from the canvas): ChatGPT repainted the strip too, but it matches well (correlation 0.93): covers
      -150.2° to -31.4°, drawn 8% smaller (scale 1.08), horizon row 520.
    - canvas_behind.png: a 1536 x 1024 canvas at the front painting's scale covering +115.2° to +225.2° (the gap
      between right and left plus ~15° of overlap each side), with the right painting's last 15° on its left edge and
      the left painting's first 15° on its right edge, both resampled to the same scale and horizon (row 575).
    - sky_behind.png (from the canvas): correlation 0.89 against right and left, covers +114.5° to +225.6° (scale
      1.01), horizon row 528.
  - **Stitched 360 sky** (2026-12-04): `tools/sky_panorama.py` (plain Python, numpy + Pillow) builds
    Sky/Sky_Backdrop360.png (8192 x 4096, ~23 px a degree, about the Quest 3's) from the four paintings, placed as listed
    in `Sky/Sky_Pieces.json` (the numbers above; `--register` refines them). Each painting is a cylindrical view
    (columns even in yaw, rows even in tan(elevation)). Seams cross-fade in the middle of each overlap (±5-7°, narrow
    so repainted clouds don't double), colours matched by a gain per painting (right 0.99/0.96/0.94, behind
    0.92/0.94/0.91, left 0.96/0.99/0.95 RGB against the front). Above ~34° and below ~-29°, where the paintings stop, the sky fades
    into their edge colours, blurred wider towards zenith (lavender) and nadir (pink cloud). One sun, ahead.
    Haze just above the horizon ahead #F18C72 (written into Sky_Pieces.json; the fog colour).
    `python tools/sky_panorama.py PianoMR/Assets/PianoMR/Environments/MrsMagic/Sky/Sky_Pieces.json`
  - **No curved screen any more**: its edges would show against the blends, and with 360 paintings the skybox alone
    is as sharp. The menu is now **PianoMR → Environments → Mrs Magic → Apply 360 Sky**: sets M_MM_Sky (Skybox/Panoramic)
    and the fog, switches off the blockout's clouds and peaks, and deletes the old screen (Sky Backdrop object,
    M_MM_Backdrop.mat, Meshes/, Backdrop/). The texture imports at 8192 with no mipmaps (they'd draw a seam where it
    wraps), ASTC 4x4 on the Quest (~32 MB).
    Previews all round: `tools/blender/previews/mrsmagic_sky360_all_round.png` (recording, ahead, overview; left,
    right, behind).
  - Part 2, near clouds: soft 3D cloud banks round the summit's flanks, 20-60 m out, just below the edge, in the
    painting's colours, so the clouds move with your head (parallax) and the summit really stands in them.
  - **Part 2, first try: baked cloud meshes** (2026-12-04; replaced by the volumetric clouds below, and removed:
    cloud_banks.py, Clouds_Layout.json, CloudBank.shader, the menu and the Near Clouds object). `tools/blender/cloud_banks.py` builds the near clouds from `Clouds_Layout.json`
    into `Clouds/CloudBanks.bytes`; **PianoMR → Environments → Mrs Magic → Place Near Clouds** turns it into
    Meshes/MM_CloudBanks.asset and places "Near Clouds" under World (`Shaders/CloudBank.shader`, M_MM_Clouds.mat with
    Brightness and Opacity). About 28k vertices, 50k triangles, one draw call.
    - A puffy cloud deck round the mountain at y -12 (round domes as a height field, bigger further out), out to
      ~60 m and faded out from 34 m: it hides what's under the mountain and gives parallax looking down over the
      flanks. A first try ran it out to 175 m and turned it into the painting's colour with distance: that smeared
      the painting's detailed cloud sea into flat pink, so the far view is the painting's alone now.
    - Nine cloud heaps (metaballs, "cauliflower": puffs with smaller puffs on them, twice over) round the flanks.
      The front two rise to about eye level 25-30 m out, so they show in the recording's top corners like the
      clouds beside the meadow in the concept (a first try kept their tops below the edge, where you couldn't see
      them); the others at the sides and behind; two smaller ones 65-75 m out.
    - Shading baked into the vertex colours, from the painting's own cloud tones per degree of yaw (its darkest 2-15%,
      its lit 55-85% and its brightest 5%, between -22° and -3°): gold and orange towards the sun, pink at the sides,
      lilac behind. Lit by height in the heap, the sun direction, the sky above, darker in the creases between puffs,
      a silver lining on outlines seen towards the sun; soft outlines (alpha from the angle to the eye), a little
      haze of the painting's colour with distance. The player sits still, so view-dependent shading baked for the eye
      holds up. Triangles are sorted far to near from the eye, so plain alpha blending is right; the shader writes
      colour only (ColorMask RGB) so it never opens the passthrough.
    - Rebuild: `blender --background --factory-startup --python tools/blender/cloud_banks.py`, then the menu. Rerun
      it after changing the sky (the colours come from it). meadow_blockout.py's previews show the clouds.
    - Previews: `tools/blender/previews/mrsmagic_clouds_vs_concept.png` (concept, recording, overview) and
      `mrsmagic_clouds_all_round.png`.
  - **Part 2: real volumetric clouds instead** (user 2026-12-04, asked to try jiaozi158/UnityVolumetricCloudsURP;
    chosen over the baked meshes the same day: "keep volumetric").
    Too heavy for the Quest, but the videos' virtual world is rendered on the PC by Render Take (room-view
    workflow), frame by frame, so speed only sets how long a render takes. Copied into
    `Assets/ThirdParty/VolumetricClouds` (MIT; its PIANOMR-NOTES.md lists the source commit and our patches:
    cloud altitude may be below 0, shorter ray-march steps, a clock Render Take sets). The renderer feature is on the PC renderer only
    (PC_Renderer.asset); the Quest's Mobile renderer ignores the Volume, so in the headset the cloud sea is only the
    painting's. That's fine for the room-view workflow, where the video's virtual world is the PC render.
    - Menu **PianoMR → Environments → Mrs Magic → Volumetric Clouds** (Editor/MrsMagicVolumetricClouds.cs):
      adds the feature, a global Volume "Volumetric Clouds" under World with `Clouds/VolumetricClouds_Profile.asset`,
      deletes the old Near Clouds object if it's there and renders `tools/blender/previews/mrsmagic_vclouds_*.png`.
      The profile's numbers can be changed in the inspector (Show Additional Properties).
    - The cloud sea: altitude -120 to -8 m (tops just under the meadow's edge), Custom preset, density 1.0, shape
      0.75 at scale 150 (puffs tens of meters across; the package is made for kilometre skies), erosion 0.8 at 2500
      plus micro erosion, 256 steps, 8 light steps, no temporal accumulation (it would smear with head movement),
      multiple scattering 0.5, powder 0.15. Lit by the scene's sun, so their brightest edges sit towards the
      painted sun.
    - Colour (user 2026-12-04: "too white, they should match the orange/pink of the scene"): the PC pipeline has
      HDR off (it would drop the alpha the matte needs), so cloud light above 1.0 clips, and the peach sun
      (1.6 x pi) clipped the lit sides to white. Now scattering tint (0.4, 0.1, 0.45): light inside the cloud
      loses green fastest, so the shadowed parts turn lilac and the bodies pink, with pale pink-peach tops towards
      the sun (`mrsmagic_vclouds_colour_before_after.png`, then sun 0.4, ambient 0.75). The user then found the
      clouds at the sides too dark (they get little direct sun and live on the ambient, the dynamic probe of the
      pink sky), so: ambient 1.2, sun 0.38 (`mrsmagic_vclouds_sides_before_after.png`). More multiple scattering
      (0.85) barely lightened the sides and dulled the sun side, so it stays 0.5.
    - Motion (user 2026-12-04: "realistic dynamics"): a breeze carrying the cloud sea from left to right as seen
      from the piano (orientation 0 = +X), fine detail carried along with the shapes (erosion speed 1; at the
      package's 0.25 the near clouds morphed in place, "swimming"), and the shapes rising so they billow. First
      15 km/h with billowing 3 / 6 km/h (shapes / detail): the far cloud sea drifted ~0.16 degrees a second, real
      clouds-across-a-valley pace; the user wanted it faster, so now 40 km/h with billowing 8 / 16 km/h: ~0.45
      degrees a second, and over 5 seconds the clouds visibly rise and change shape, still smooth frame to frame.
      Approved by the user (2026-12-04: "Speed is right").
      The clouds' clock is the take's clip time (patch: `VolumetricCloudsURP.TimeOverride`, set by TakeReplay), so a
      frame looks the same in Preview, after a seek and in the final render. Menu **Render Cloud Motion Test**
      (MrsMagicVolumetricClouds.RenderMotion) renders 20 s from the piano towards the sun to
      `tools/blender/previews/mrsmagic_vclouds_motion.mp4`. The ray reaches ~1 km; past that the painting's own cloud sea and
      peaks show, which blends well at the horizon.
    - Speed on the GTX 1050: 50-250 ms a frame at 1000 x 1000, so ~0.2-0.9 s at the Quest video's 1920 x 1920:
      a 4-minute take renders in about 30-60 minutes.
    - Render Take renders with PC_RPAsset: while the platform is Android, Play mode only has the Mobile quality
      level (the PC level is excluded from Android), so TakeReplay swaps the Mobile level's pipeline for
      PC_RPAsset during the replay and puts it back after (Editor/TakeReplayPipelineGuard.cs puts it back if
      Play mode ended without that). Before this, Preview and renders used the Mobile pipeline: no clouds,
      no SSAO, render scale 0.8.
    - Not checked yet: a real Render Take (frame-to-frame flicker of the ray-march noise without temporal
      accumulation), and the blockout's flat floor under the mountain still shows from above (step 5 shapes the
      mountain's sides).
    - Previews: `mrsmagic_vclouds_vs_concept.png`, `mrsmagic_vclouds_all_round.png`,
      `mrsmagic_clouds_mesh_vs_volumetric.png` (left: the baked cloud meshes, right: volumetric).
  - Sky painting prompt (attach concept.png):
    > Use the attached image as the reference for style, colours and light. Paint only the far view from that
    > mountaintop: the sunset sky and the sea of clouds. No meadow, no grass or flowers, no piano, no hands, no glowing
    > bars, no dandelion seeds or petals in the air, nothing in the foreground. Landscape 3:2, as wide and as high
    > resolution as possible. The camera looks straight out, level (not tilted down), with a very wide view like a
    > 110-degree panorama. The horizon is perfectly straight and level, 40% up from the bottom of the image.
    > Below the horizon: a vast sea of soft, billowy clouds seen from above, pink and lilac, backlit by the low sun with
    > glowing golden edges; the cloud tops grow bigger and more detailed towards the bottom of the image, and melt into
    > a hazy peach glow at the horizon. Two or three small, distant mountain peaks rise out of the cloud sea in hazy
    > lavender-blue, one left of centre and one or two right of centre. The sun sits just above the horizon, a little
    > right of centre (about 55% across), glowing gold with a soft halo, and lays a warm shimmering path of light over
    > the cloud tops towards the viewer. Above the horizon: a sunset sky from gold and peach at the horizon through pink
    > to soft lavender at the top, with scattered small pink and orange clouds lit from below. Soft, dreamy and
    > painterly-realistic with the warm grain of 1970s film, exactly the colours of the reference. No text, no people,
    > no birds, nothing cut off at the edges.
- **Meadow ground** (step 5), in two parts like step 4: part 1 the terrain and its textures, part 2 dense grass
  blades swaying in a breeze.
  - **Part 1 approved** (2026-12-04, "Good, do the grass"): `tools/blender/meadow_ground.py` builds the terrain
    from `Ground_Layout.json` and Blockout_Layout.json's 'ground' into `Models/MrsMagic_Meadow.fbx`, and its textures
    into `Ground/`; **PianoMR → Environments → Mrs Magic → Meadow Ground** (Editor/MrsMagicGround.cs) places it as
    "Meadow Ground" under World with M_MM_Meadow, hides the blockout's ground and renders
    `tools/blender/previews/mrsmagic_ground_*.png` (with `_far`: the whole mountain in the clouds).
    - The summit inside the blockout's cliff radius is exactly the blockout's (plateau, shoulder, swells), so the
      piano, the edge 8 m ahead and the flower stand-ins stay where they were. Past it the blockout's cliff to a flat
      floor at -40 (which showed through the clouds from above) is gone: the flanks carry on from the summit's own
      steepness, ~51° below the edge easing to ~39° lower down, to about -200 m, with a skirt straight down to -600,
      so no edge or floor shows under the cloud sea. Ridges and gullies run down them (deeper further down) and
      buttresses make some sides fall faster than others, so it isn't a smooth cone. Rings round the summit, 15 cm
      apart on the meadow, up to 4 m on the lower flanks: 56k vertices, 112k triangles.
    - Textures: T_MM_Meadow.png (4096, 10 cm a texel over 400 m, top-down): meadow green with golden and deeper green
      patches; ragged grass to rock where the slope passes 48-62°, a little earth between. T_MM_GrassDetail.png
      (1024, tiling every 1.6 m, linear, mean 0.5): specks, tufts and yellower / greener patches, on the Lit shader's
      detail map (x2 multiply). First tries were too yellow-olive and too rocky with contour-line "strata" rings.
    - Previews: `mrsmagic_ground_vs_concept.png` (concept, recording, overview, the whole mountain).
    - Quest: the ground textures import as ASTC 6x6; 112k triangles is fine on the PC, maybe heavy in the headset
      with the grass to come (the flanks could be thinned for the Quest).
  - **Part 2, grass and weeds** (2026-12-04): **PianoMR → Environments → Mrs Magic → Grass** (Editor/MrsMagicGrass.cs)
    scatters blades in clumps on Meadow Ground from `Grass_Layout.json` (raycast from above), writes them to
    `Grass/MM_Grass.bytes`, makes M_MM_Grass (`Shaders/Grass.shader`) and places a `GrassField` "Meadow Grass" under
    World, then renders `tools/blender/previews/mrsmagic_grass_*.png`.
    - GrassField (Scripts/Visuals) builds the blades into meshes when enabled (editor and play, nothing saved with the
      scene), in 4 m chunks: 3 segments and a tip a blade (7 vertices, 5 triangles), curved by its lean.
    - Grass.shader: dark root to green tip times the blade's tint, wrap lighting, the low sun glowing through the blades
      (translucency, strongest at the tips), darker roots, no shadow casting. Wind: waves rolling across the meadow
      (+X, the clouds' way), slower gusts and a little flutter, on `EnvironmentClock` (game time; Render Take sets it to
      the clip time, like the clouds, so a frame always looks the same).
    - About 120k blades, densest round the piano (falling off over ~6 m), none on slopes over 45°, none under the piano
      and seat, and in the bar lane ahead of the keys no blade top above 0.64 m, so the bars run over them.
    - First try: one kind of blade everywhere, yellow-olive. The user liked the colour but found it "too uniform".
      Second try varied height, density and colour in patches: rejected, the colour looked fake, and "it was all
      the same grass type, size and slight colour changes aren't going to fix that, add like weeds".
    - Third try, **approved** (2026-12-04, "looks good"): the first try's colours exactly (the shader's defaults, a slight random tint a blade), plus other
      plants, more of them in weedy patches (noise, from 0.2 to 2 times each kind's chance) and almost none elsewhere:
      seed grasses (thin stems with airy heads of golden spikelets, in clumps and 2.5% of grass blades), spike grasses
      (foxtail/timothy: a dense spike on a stem), broadleaf rosettes (dandelion/plantain leaves, half with a brown
      plantain spike), sedge (fountains of wide, arching, darker leaves) and now and then a dock (big leaves and a tall
      rusty seed stalk). The rosettes and docks are placed first and the grass leaves a circle round each (as a real
      broadleaf weed shades it out), or the tall grass hid them. Their heads and leaves carry their own colour
      (`uv1.y` = 1 in Grass.shader); everything bends in the same wind. Mix in the last build: 110k blades, 4.7k
      seed grasses, 2.9k spikes, 1.9k rosettes, 140 docks. Tuned once: docks were bright orange sticks (now dark
      rust, thinner); rosettes were hidden in the grass (now bigger, more upright, with the grass-free circles).
    - Quest: GrassField builds 30% of the blades on Android (`questDensity`); the PC renders take all of them.
- **Flowers** (step 6, 2026-12-04): **PianoMR → Environments → Mrs Magic → Flowers** (Editor/MrsMagicFlowers.cs)
  scatters drifts of the concept's six flowers on Meadow Ground from `Flowers_Layout.json`, writes them to
  `Grass/MM_Flowers.bytes`, places a second GrassField "Meadow Flowers" under World (material M_MM_Grass), hides the
  blockout's flower stand-ins and renders `tools/blender/previews/mrsmagic_flowers_*.png`
  (`MrsMagicFlowers.CloseUps` adds `_close` and `_close2`; comparison: `mrsmagic_flowers_vs_concept.png`).
  - Built in code, not Blender as the step plan said: GrassField builds them (`GrassField.Flowers.cs`) like the grass,
    so they share its wind, its backlight glow and its chunks, and thousands stay cheap.
  - The six: pink cosmos (eight broad blunt petals, yellow eye, ~5-6 cm), small pink and lilac flower clusters
    (phlox / yarrow: a dome of tiny florets), daisies (18 white petals, yellow eye), purple lupine spikes (50-70
    florets spiralling up the stem, paler to the tip), red poppies (four cupped petals, dark eye) and dandelion clocks
    (a ball of 56 seeds on fine stalks). Each on a thin stem; the head moves with the stem's top in the wind.
  - Faces turn about halfway towards where the player sits (`faceTowards`, `faceBias` 0.55), as in the concept;
    real flowers would face the sun ahead, so we would see their backs.
  - About 8,500 flowers in 1,700 drifts (one kind each, a fifth of each drift mixed): densest round the piano (falling
    off over ~5 m), thinner in the bar lane (45%) and behind you (50%), none on slopes over 35°; tall near the piano
    (up to ~0.9 m), shorter towards the crest; in the bar lane the heads stay under 0.64 m. Mix: daisies and clusters
    24% each, cosmos 20%, lupines 15%, dandelion clocks 10%, poppies 7%.
  - Fixed on the way: the first build's cosmos and poppies were wind-smeared streaks. Each vertex's alpha is the plant's
    flutter phase and the petals' colour blends had blended it too, so parts of one flower fluttered apart. Now every
    vertex of a plant has the same alpha. The petals got rounded outlines (they were boxy), the cosmos and poppies were
    made smaller and fewer, and the lupines got denser.
  - Quest: the flowers follow GrassField's questDensity (30%) like the grass.
  - Wind (2026-12-04): the user found the grass and flowers moving too much. The breeze (shared by grass, weeds and
    flowers, now in Grass_Layout.json's `wind`; **Mrs Magic → Apply Wind** sets it without scattering again) went from
    bend 0.35, waves 6 m apart at 3 m/s, flutter 0.08 at speed 7 (a 0.5 m blade's tip swung ~20 cm, a tall flower's
    ~30 cm) to bend 0.12, waves 5 m at 1.6 m/s, flutter 0.025 at 4: about a third of the sway, slower. The meadow's
    frame-to-frame change in the recording view halved (9.0 to 4.7). Clips: `mrsmagic_wind_before.mp4`,
    `mrsmagic_wind_after.mp4`, side by side in `mrsmagic_wind_before_after.mp4` (before left);
    `MrsMagicGrass.RenderWindClip` renders 10 s from the recording angle. User: "looks better".
  - Flower models (2026-12-04): the user asked for Sketchfab packs instead (ToonFlora pack 2; Romulea Subfistulosa;
    Stylized Low Poly Flowers Pack 1; "flower pack"); all are paid store items, not downloadable, so the user chose to
    keep the flowers built in code and tune them.
  - Density and height (2026-12-04, user: "make the flower density half and lower the tops of the grass and flowers"):
    half the flower drifts (850, ~4,300 flowers) and every height range of the grass, weeds and flowers times 0.68
    (grass blades now 0.10-0.34 m, seed grasses 0.31-0.51 m, flowers about 0.17-0.6 m; the rosettes, already low,
    unchanged). The crest and more of the cloud sea now show over the meadow.
    Comparison: `tools/blender/previews/mrsmagic_flowers_lower_before_after.png`.
  - Sides (2026-12-04, user: "I like the grass in front, but on the sides it looks like this with a hard cutoff", a
    screenshot of a bare carpet of rosette leaves right of the piano): the broadleaf weeds are placed as densely as
    the grass clumps (thickest round the piano), and in weedy patches their grass-free circles overlapped until no
    grass was left, with a hard edge where the patch ended. Now each clears only 0.4 x its leaf length round it, none
    stands within 0.35 m of another's circle (`broadleafClear`, `broadleafSpacing`), and fewer are placed (chance
    0.05): ~340 rosettes and ~60 docks, spread out. The grass's keep-out box beside the piano narrowed from |x| < 0.9
    to 0.72 m (the B2 is 1.31 m wide), so the grass grows up to the case; the flowers keep 0.9.
    `MrsMagicGrass.RenderSides` renders both sides; comparison `mrsmagic_grass_sides_before_after.png`.
  - More realistic flowers (2026-12-04, user: "Take time to make the 3D flowers more realistic looking"). Before, every
    petal was a flat ribbon, the eyes flat discs, every flower of a kind alike, no buds or leaves. Now
    (`GrassField.Flowers.cs`):
    - Petals and leaves are curved sheets (`Sheet`): up to 5 vertices across, the midrib rising and arching, the cross
      section cupped or creased, a little crinkle, toothed tips. Eyes, buds and the poppy's capsule are bodies of
      revolution (`Revolve`), the eyes domed and bumpy in three golds, a green cup under cosmos and daisy heads.
    - Cosmos: wedge petals with three teeth, a darker foot; 15% white, 20% magenta, 20% pale pink, the rest the drift's
      pink; 12% closed buds.
    - Daisies: 18-26 narrow rays in two layers, reflexed; 22% with pink tips; 8% buds.
    - Poppies: four broad crinkled petals in a shallow bowl, 40% with a black blotch at the foot; a grey-green capsule
      with a dark seven-rayed star and a ring of 20 dark stamens; 25% are hairy green buds nodding on a hooked stem.
    - Lupines: 80-110 pea flowers spiralling up the spike (a banner standing up over a keel pointing out and down),
      the top third closed buds; 15% pink-purple, 10% deep violet; two or three hand-shaped leaves low on the stem.
      (Whorls of florets looked like stacked cups, so they spiral now.)
    - Clusters: 16-24 five-lobed florets with darker eyes in a dome, buds round the edge.
    - Dandelion clocks: 60 seeds, each a small brown seed, a fine white beak and a six-spoke parachute.
    - Leaves on the stems: arching lanceolate ones (lobed for poppies and dandelions, in pairs for clusters, thread-fine
      for cosmos).
    - Flowers more than 3.5 m from the seat (two thirds of them; a head there is about 10 pixels) are built coarser:
      fewer rows and columns, half the florets, rays and seeds. The flowers take 2.1 M vertices (the grass 1.2 M), fine
      on the PC that renders the world; heavy if the meadow ever runs on the Quest itself.
    - `MrsMagicFlowers.Specimens` renders one flower of each kind from 30 cm (`mrsmagic_flowers_spec_*.png`, tiled in
      `mrsmagic_flowers_specimens.png`); comparison `mrsmagic_flowers_real_before_after.png`; `Stats` logs the
      vertex counts.
    User: "looks good" (2026-12-04): step 6 approved.
- Step 7, light (2026-12-04, first version). `Editor/MrsMagicLight.cs` (**Mrs Magic → Light**) follows
  `Light_Layout.json`; **Mrs Magic → Grass** applies its grass part again after remaking the material.
  - Compared with the concept, the meadow was flat and evenly lit, too green and too bright (meadow band, mean
    RGB 142/100/53 against the concept's 143/92/68), and the crest cut hard against the clouds.
  - The sun stays where the sky painting has it (2° up, 13° right of ahead), more orange (1, 0.66, 0.44) and a little
    stronger (2.0); the ambient light is dimmer and more lilac. The near meadow is now in warm shade.
  - Haze: exponential fog (density 0.012: about 11% at 10 m, 16% at the crest), peach-lilac. On the grass and flowers
    its colour turns golden-peach towards the sun (`_HazeSun`), so the meadow melts into a glow under the sun.
  - Grass shader (`Shaders/Grass.shader`): a golden rim where blades and petals turn edge-on to us, strongest looking
    into the sun (`_Rim`); the sun shining through blades now lights mostly their tips (`_TransRoot`), more orange.
    The grass colours themselves are the approved ones; under this light they read golden-olive, like the concept.
  - Meadow band now 156/96/59, warmer and less green, softer contrast.
  - No lightmaps: the grass and flowers are built when the scene loads and everything is lit by the realtime sun, so
    a bake would only cover the bare ground. Lighting is regenerated for reflections and ambient. (The piano case,
    step 8, may get baked shading of its own.) No post-processing (bloom, grading): the take render reads the key
    matte from the alpha channel, which post effects can disturb.
  - Side effect: from far away (the overview) the haze makes the mountain's flanks pale; not seen while recording.
  - Previews `mrsmagic_light_*.png`; comparisons `mrsmagic_light_vs_concept.png` (recording view),
    `mrsmagic_light_band.png` (the meadow band, zoomed), `mrsmagic_light_close_before_after.png`.
    User: "okay, now lets move on" (2026-12-04): step 7 approved.
- Step 10, atmosphere (2026-12-04, first version; the user moved on to it before the piano case and the bars).
  The user's ideas: golden shining circles coming out of the ground here and there (as in the concept), drifting
  petals, a lens flare from the sun (a reference photo: a bright core with a row of coloured hexagons and soft discs),
  and a subtle drawn wind-gust animation.
  `Editor/MrsMagicAtmosphere.cs` (**Mrs Magic → Atmosphere**) follows `Atmosphere_Layout.json` and builds
  World/Atmosphere (`MeadowAtmosphere`): four static meshes, each moved entirely by its shader on the environment's
  clock (`_PianoMRTime`), like the grass: nothing is simulated, so every frame of a take is the same each render.
  - Golden Glows (`Shaders/MeadowGlow.shader`): 200 soft circles (5-9 cm) with a brighter edge and a halo,
    additive, rising 0.5-1.5 m out of the meadow over 7-13 s with a little sway and twinkle, fading in and out;
    densest round the piano (within 10 m), none under it.
    User (2026-12-04): "make the light balls spawn rate less dense and make them a smidge smaller and brighter":
    now 120 (were 200), 4-7 cm (were 5-9), intensity 1.5 (was 1.0).
  - Drifting Petals (`Shaders/MeadowPetal.shader`): 420 pink, pale pink, white and red petals (4-6 cm), tumbling
    along the grass's wind through an 18 x 10 m box in front of you, 0.2-1.6 m up, bobbing; they shrink away near the
    piano and the player (`clear` box) so none crosses the keys. Lit like the flowers (backlight through them).
    At 3 cm they were too small to see from the seat, hence the size.
  - Wind Streaks (`Shaders/WindStreak.shader`): 12 thin pale strokes (2.5-3.5 cm wide), 2-3.5 m long, most with one
    curl, over the near meadow (2-8 m ahead, 0.25-0.9 m up). Each draws itself along its path and wipes away from its
    tail in half of its 7-12 s period, drifting downwind, then rests.
    Fix (user: a stroke at the back "sometimes makes this hexagonal shape"): its 64 points were spread evenly in s,
    so a loop got about ten and showed corners. Now each path is sampled finely and 160 points are spaced evenly
    along its length: a loop gets 30-60 and stays round.
    Then (user, 2026-12-04: the circles mixed into the wind strokes must go, "just curvy lines without the half
    loop"): `loopShare` 0, so every stroke is a gentle wave with no curl (the loop code stays, unused).
  - Sun Flare (`Shaders/SunFlare.shader`): a glow and a short horizontal streak on the sun, and hexagons, discs, a
    faint ring and a sharp blue dot along the line from the sun towards the picture's middle; drawn by its shader
    straight onto the picture (no post-processing, which could disturb the key matte), fading as the sun nears the
    frame's edge. Its elements stop short of the middle (k < 0.9) so they stay over the sky and meadow, not the piano
    case and keys. PC renders only: `MeadowAtmosphere` switches it off on the Quest (a flare belongs to a camera).
    The big glow's quad showed a hard edge at first; every element now fades out before its quad's edge.
  - Previews `mrsmagic_atmosphere_*.png`; 12 s clip from the recording angle `mrsmagic_atmosphere_motion.mp4`
    (`MrsMagicAtmosphere.RunWithClip`).
    Approved 2026-12-04 ("It looks sooo beautiful, next step").
- Step 8, piano case (2026-12-04, started). Built like Bell Tower's around the Korg B2 (same limits: keys open, cheeks
  2.2 cm beside the keys, the deck only 1.5 cm above the keys so the bars clear it). The concept's tall painted rail
  behind the keys can't be built that tall, so its rose garland and gold centre ornament go on the low deck's top,
  which the recording sees just behind the keys; the concept's key-slip band is the rail under the keys.
  Ornaments: the user chose ChatGPT pictures first (as for Bell Tower), asked for in the concept's chat, saved to
  D:/PianoMR Assets/MrsMagic/Ornaments/. Painted pictures on flat case cream (the cream becomes the case paint); gold
  pictures as height maps (white = highest) that turn into gold relief. Prompt:
  > I'm turning the painted piano case from your Mrs Magic concept (the cloud meadow at sunset) into a 3D model. Its
  > decoration will be put onto the case as textures, so I need flat artwork, not illustrations of a piano. Please
  > make these images one at a time, all in the same style.
  > Rules for the painted images (1-4): hand-painted roses like on vintage French painted furniture, matching the
  > concept: soft pink roses (from pale blush #F7C6D0 to deep rose in the centres), sage-green leaves, small buds,
  > tiny white and lilac filler blossoms, thin green stems. Painted on a completely flat, even cream background,
  > exactly #F3E6D2, with no texture, no wood, no cracks, no vignette, no shadows and no lighting. Seen perfectly
  > straight on. No gold in these. No frame or border, no text, no signature. Keep a clear cream margin round the
  > painting; nothing touches the image's edge unless I say so.
  > Rules for the gold images (5-6): height maps. Pure black background; the ornament is white and light grey: white
  > = highest relief, darker grey = lower. No other colours, no perspective, no lighting, no shadows, no shine.
  > Style: delicate French rococo gilt scrollwork (C-scrolls, acanthus leaves, small shells, fine tendrils), like
  > the gold ornaments in the concept. Bold enough to read at small size. No frame, no text.
  > 1. Rose garland strip, 1536x1024. A running garland of roses, buds, leaves and small blossoms in a horizontal
  >    band 1/3 of the image height, centred vertically, running the full width and seamlessly tileable left to
  >    right (it touches the left and right edges and joins up). Above and below the band: plain cream.
  > 2. Rose bouquet, 1536x1024. A loose bouquet of three or four roses with buds, leaves and small blossoms, tied
  >    with a thin pale-pink ribbon bow, centred, about 3/4 of the width and 2/3 of the height.
  > 3. Small rose spray, 1536x1024. One open rose, one bud and a few leaves and blossoms on a stem lying
  >    horizontally, centred, about 2/3 of the width and 1/2 of the height.
  > 4. Single rose, 1024x1024. One open rose seen from the front with a few leaves round it, all inside a centred
  >    circle 3/4 of the image height.
  > 5. Centre cartouche, 1536x1024. A symmetric gold cartouche in a horizontal band 1/3 of the image height, centred
  >    vertically: an empty black oval in the middle (2/3 of the band's height tall, 1.3 times as wide as tall) framed
  >    by a thin gold bead, with C-scrolls and acanthus leaves to its left and right that thin out into fine tendrils
  >    ending about 1/10 of the width from each edge. A small shell or leaf crest on top of the oval.
  > 6. Corner flourish, 1024x1024. A gold scroll ornament for the corner of a panel frame: two C-scrolls with a
  >    small acanthus leaf, fitting the top-left quarter-circle of the image (the corner itself at the top left),
  >    everything else black.
  Before the pictures, at the user's request: the CLAY case (shapes only), tools/blender/mrs_magic_piano.py
  (`--export-clay` writes Models/MrsMagic_PianoCase.fbx with three submeshes: paint, gold, felt; editable scene
  D:/PianoMR Assets/MrsMagic/PianoCase_Clay.blend; Blender previews mrsmagic_piano_seat/34/side/front/detail.png).
  Placed in the meadow by menu "Mrs Magic > Place Piano Case" (Editor/MrsMagicPiano.cs, 11) with plain cream and
  gold materials, the blockout case switched off as "Piano Case (blockout)"; Unity previews mrsmagic_piano_*.png,
  case34/caseclose show the case itself. It also lifts Theme_MrsMagic's streamHeight to 0.017 (bars just over the
  deck). The style: a vintage French painted spinet. Cheeks rolled at the front and rising in an S behind the keys
  (2.2 to 6 cm) with gold top edges and a gold rosette outside; the rail under the keys (the concept's painted key
  slip) between two gold beads; a serpentine front apron with three gold-framed panels (for the bouquet and sprays)
  and a gold shell in the middle; scalloped side aprons with gold beads; corner blocks with gold rosettes; four
  cabriole legs with gold shoes; a lyre with gold strings and three gold pedals. ~51k triangles.
  Deck 25 cm deep, not Bell Tower's 45: from the seat the 45 cm deck filled a wide band where the concept has
  meadow right behind the keys (comparison: previews/mrsmagic_piano_deck_compare.png).
  Tried and dropped: a small gold leaf on each knee (read as an odd crescent; the knee can get a proper ornament with
  the painted stage).
  Clay case approved 2026-12-04 ("its good, lets start painting").
  Painting, first pass (2026-12-04; the ChatGPT pictures weren't there yet): tools/blender/mrs_magic_piano_look.py
  (run by mrs_magic_piano.py, now --look material by default; editable scene D:/PianoMR Assets/MrsMagic/
  PianoCase.blend). Cream paint over wood (#F3E6D2 a touch lighter, faint brush strokes along the grain, a soft
  mottle, satin), warm gilding on the mouldings, rosettes, shell, lyre and pedals, and gold pinstripes drawn in code:
  a rounded border 12 mm in round the deck top, and one following each cheek's outline from behind its rosette.
  The six ornament spots are wired and were checked with stand-in pictures (not kept): garland bands on the deck
  just behind the keys, on the rail under the keys and on the cheeks; a cartouche with the rose in its oval in the
  middle of the deck band and the rail; the bouquet with garland either side in the apron's centre panel, a spray in
  each side panel (mirrored on the right), a gold flourish in every panel corner. Missing pictures are skipped;
  painted ones are keyed off their cream background. `--export` bakes one 4096 set (Textures/PianoCase) and writes
  Models/MrsMagic_PianoCase.fbx; "Place Piano Case" gives it M_MM_PianoCase (URP Lit with the set).
  Fixes: the rail and its ledge ended flush with the cheeks' outer faces (flicker, and a black baked patch round the
  cheek rosettes): now 1 mm inside. The case read dusty pink: the sun is low behind the piano, so the faces you see
  only get the pink sky. M_MM_PianoCase now has a little warm light of its own (emission = the paint's colour times
  (0.34, 0.27, 0.17), `BounceLight` in MrsMagicPiano.cs), like light bounced off the sunlit meadow: it reads ivory
  like the concept. (0.16 was too little.)
  Note: C: was full (141 MB free) and the first bake came out broken (Cycles' tile files failed to write) and
  Blender's Vulkan pipeline cache got truncated (crash; set aside as static.bin.truncated). Bakes now run with
  TEMP/TMP on D:/blender_tmp.
  Waiting for the ChatGPT pictures (then: rerun --export and Place Piano Case).
- 2026-12-04, the ornament pictures: the user saved the six ChatGPT pictures in `D:/PianoMR Assets/MrsMagic/Ornaments/`
  (1_garland … 6_corner). ChatGPT didn't keep to the asked proportions (the bouquet fills the whole height, the
  cartouche has wide scrolls and a shell crest, the garland band is only the middle third), so
  `mrs_magic_piano_look.py` now places each by what it measures: painted pictures are keyed off their cream and cropped
  to their paint, gold ones become relief height maps cropped to the relief; the garland is cut to its band (rows
  337-675, its two ends match well enough to tile, seam difference 0.04) and its height is the band's; the cartouche is
  as tall as its band and its oval's inside is found in the picture (the longest dark run down its middle), and the rose
  is cut from 4_rose round its pink bloom in a window of the oval's shape, faded at the edge, and fills the oval just
  inside the bead. Where they go: the garland round the deck (5 cm band behind the keys), along the name rail between
  its beads and along the cheeks; the cartouche with the rose in the middle of the deck band and the rail; the bouquet
  in the centre apron panel with the garland either side; the spray in the side panels (mirrored on the right) with a
  gilt corner flourish in each corner. The cropped pictures are saved in `Ornaments/fitted/`. Baked again and placed.
- 2026-12-04, the user on the Unity view: "i dont know what that black fog is on the keys but remove it, i want the
  piano to have a clean porcelain look, so also change the smoothness a bit higher". The fog was the PC renderer's
  screen-space AO (PC_Renderer.asset): a 30 cm radius let the deck's front edge darken the whole keys' well, in
  blue-noise blotches. Now radius 6 cm, high samples: only contact shading left (this is the PC renderer, so it also
  changes the PC renders of the other environments; the Quest's Mobile renderer has no SSAO). The paint is now clean
  porcelain: the brush streaks and mottle are down to a trace (colour ±1 %, bump 0.01) and its roughness is 0.22-0.25
  (smoothness about 0.77, was about 0.52); the gilt stays at 0.4. The AO bake now takes 128 samples and keeps the
  preview objects (reference keys, floor) out of the bake one by one.
- Step 9, note bars (2026-12-04): before building, the user asked for a ChatGPT prompt to check the bar idea. The prompt
  edits the real Unity recording preview (`tools/blender/previews/mrsmagic_piano_recording.png`, uploaded with it),
  so the bars are judged in the built world:
  > Edit this image, keep everything else exactly as it is: the sky, the sun, the cloud sea, the meadow and the
  > flowers, the cream piano case with its rose garlands, and the camera angle (a pianist's view from a VR headset,
  > tilted about 30 degrees down). In the empty band between the lid and the front rail, draw an 88-key keyboard with
  > the pianist's hands playing (a soft cream sweater). Add glowing note bars: thin flat strips one key wide (black-key
  > bars a little narrower), lying flat at key height, sliding straight away from the pressed keys, low over
  > the lid, then over the flowers in a slightly clearer lane, over the meadow's rounded edge and on out over the
  > clouds towards the sun. Six to eight bars of different lengths, some side by side like a chord. Each bar is milky,
  > see-through glass in lavender-pink with a warm peach-gold glow inside, brightest and most golden where it leaves
  > the key and fading to soft lilac at its far end, with rounded corners and a faint soft halo around it. Each bar
  > casts a soft warm pool of light on the petals and grass beneath it, and a few tiny golden sparkles rise where a bar
  > leaves its key. Dreamy, romantic golden hour, soft bloom, photorealistic magical realism. Square 1:1. No text, no
  > sheet music, no other people.
- Step 9, first version (2026-12-05; the user: "okay you can build the bars", without generating the ChatGPT check).
  Menu "Mrs Magic → Note Bars" (Editor/MrsMagicBars.cs) makes, once, and sets on Theme_MrsMagic:
  - M_MM_NoteBar (new shader PianoMR/NoteBarMilkGlass, a copy of NoteBar.shader with only the fragment changed):
    milky glass, the bar's pink (theme barColor 0.95/0.52/0.80, towards peach on hard strikes) fading to lilac at the
    far end, a peach-gold glow over the first ~16 cm from the key (and warmer along a long bar's near half), a warm
    glow down the middle, a whiter milky rim and a slow shimmer along it.
  - M_MM_NoteBarGlow (PianoMR/NoteBarGlow, as Bell Tower's halo but without its ribbons): soft pink halo, gold at
    the keys' end, a few golden twinkles.
  - Light on the flowers: a light pool on the ground can't work here (the grass hides the ground), so the bars'
    light is drawn every frame into a small top-down map of the bar stream (new NoteBarLightMap.cs + shader
    PianoMR/NoteBarLightMap, M_MM_NoteBarLight, SongTheme.barLightMapMaterial; NoteBarVisualizer draws it), and the
    grass shader (grass and flowers) adds it per vertex, weaker the further below the bars (_BarLight 1.5, reach
    0.3 m). From 0.25 m behind the keys to 12 m. No real lights; one tiny draw per bar into 128 x 512.
  - Prefabs/MM_NoteParticles: a golden flash where a bar leaves its key and, while held, a few golden and pale pink
    sparkles drifting up and turning lilac (no smoke).
  "Render Bar Previews" (mrsmagic_bars_*.png) draws a phrase of bars over stand-in keys without playing; "Reset Note
  Bars" makes the materials, prefab and theme colours afresh. First renders came out washed white (too much core
  and milky rim); the colours were deepened and the light on the flowers made stronger.
  Compared with the concept: ours are one key wide (the concept paints them several keys wide) and more lilac,
  the concept's are peach-white with a stronger glow; bars far out disappear behind the meadow's crest.
  Not checked yet: the particles (only seen while playing) and anything on the Quest.
- Step 9, second version (2026-12-06). The user, with a reference image (see-through glass bars, bright golden
  edges, a hot glow where the bar leaves the key, a golden far-end cap, the lid and garland visible through them,
  golden sparkles over the lid): "The particles coming of the bars is too subtle, make them more prominent, also,
  the bars dont look like the one from the reference image, they need to become more transparent and brighter near
  the beginning".
  - Bars see-through without breaking the passthrough cutout: the bar material is now M_MM_NoteBarStencil (new
    PianoMR/NoteBarStencil, a copy of NoteBar.shader that only marks the stencil, no colour, no depth), so the
    cutout still leaves the bar's pixels alone. The look is a new overlay drawn after the world:
    SongTheme.barOverlayMaterial = M_MM_NoteBarGlass (new PianoMR/NoteBarGlass, premultiplied transparent, on a
    third submesh of the bar mesh, the top face again; NoteBarVisualizer builds that mesh when a theme has an
    overlay). Clear glass (opacity 0.07) in pink fading to lilac, bright golden edges, a hot gold glow at the key
    fading over ~45 cm, a golden cap at the far end, faded with the fog. NoteBarMilkGlass is no longer used.
  - Sparkles: about twice as many (170 a second while held), bigger (6-20 mm), brighter (intensity 4.5), living
    2-3.5 s, rising from the first 40 cm of the bar and drifting out with it (new NoteParticles.spawnLength /
    streamDrift); a bigger flash and 45 sparks on the strike.
  The previews now show the garland and flowers through the bars and the sparkles readable at the recording angle.
  Not checked yet: the bars and particles in Play mode, and anything on the Quest.
  Approved by the user 2026-12-06: "Looks good". All steps of the plan (3-10) are now done.
