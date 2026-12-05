# Bells of Moscow (Rachmaninoff, Prelude in C# minor Op. 3 No. 2): design notes

Mood: the open belfry at the top of an old Russian Orthodox bell tower, at night, in a heavy snowstorm, looking
out over a snowy old city with onion domes and warm windows. Cold midnight blue / violet against warm gold
(lanterns, city windows). Palette from the concept: midnight #151B36, violet #49466F, snow #ADA6D0,
lantern #E3A34E, gold #FFDB94. The user builds this scene by hand, step by step; Claude gives the steps.

## Framing (applies to every decision)
- The Quest recording looks ~30° down with ~80° FOV: the top edge is only ~10° above eye level, eye level is
  ~17% down from the top. Anything above that line is only seen when the head turns up.
- `PlayerView` (under Environment) is set to the recording angle; Align View to Selected shows the frame.
- Concept image v2 (drawn at this angle) is the target; v1 (looking straight ahead) is outdated.

## Decisions so far
- **Blockout v2** (PianoMR → Environments → Bell Tower → Build Blockout): belfry 6.2 m wide inside, side walls
  straight to an open front, floor edge 8 m ahead with no sill (the bars fly off it), snowdrifts along both walls.
- **Bells hang low** so their rims show along the top edge: main bell 2.4 m wide, rim at 1.6 m, 4.8 m ahead;
  side bells 1.2 m, rims at 1.45 m. Ropes down to 0.4 m beside the lanterns. Lanterns on the side walls at 1.45 m.
- **Only a small window of the sky is ever seen**: through the opening, about ±21° left/right and from -8.5°
  (floor edge) to +28° (lintel); in the recording only -8.5° to +10°. The city 25 m below is hidden by the floor
  edge, so the city lives in the sky panorama (no 3D city needed for a seated player).
- **Sky** (PianoMR → Environments → Bell Tower → Apply Sky and Fog): `Sky/Sky_BellsOfMoscow.png` (8192x4096, Blockade
  Labs, M3 Magic Realism; original + EXR in `D:\PianoMR Assets\BellTower`). Rotation 180 puts the gold-domed
  cathedral (u 0.78) about 12° right of centre; the floor edge cuts it just below the domes, so the domes rise
  over a sea of city lights. Tint (0.42, 0.45, 0.58), exposure 0.8 cools the red-magenta storm to violet.
  Fog exponential 0.015, #331F43 (the tinted sky just above the horizon). Night stand-in light: sun #49466F
  at 0.3, flat ambient #252840. Other slices were worse: u 0.32 is a close-up wall in snow, u 0.12 a valley without domes.
- **Floor and walls**: one stone texture (Poly Haven rock_tile_floor, 2 m per copy) on both, the user's choice.
  Floor tiling 3 x 4.5, smoothness from `rock_tile_floor_metsmooth_2k.png` (inverted roughness stretched over its
  narrow range, joints kept dull with AO squared) at Smoothness 1 = wet look; walls the same maps at 0.4.
- **Bells**: one Russian bell model (squat, broad shoulders, flared lip, two bands), built by `tools/blender/bell.py`
  (same profile as `tools/blender/reference/bell_blueprint.png`; editable copy `D:\PianoMR Assets\BellTower\Bell.blend`),
  3,688 triangles. **Bronze**: baked by `tools/blender/bell_bronze.py` into `Textures/Bronze` (1024; dark cast bronze
  with pitting, verdigris in the recesses and streaking from the top, worn bright lip and band edges, dark inside),
  material M_BoM_Bronze via PianoMR → Environments → Bell Tower → Apply Bronze to Bells. Origin at the centre of the mouth,
  2.4 m wide; main bell scale 1 at (0, 1.6, 4.8), side bells scale 0.5 at (±1.75, 1.45, 4.0). Separate clapper,
  shaped like the concept's (big ball, small ball, pointed tip) and hanging 0.64 m below the mouth so it shows in
  the recording (main bell tip 0.96 m above the floor, above the bars); the same baked bronze as the bell (its own 512 set, ClapperBronze_*, without the lip masks; the user found the
  first polished version too shiny next to the bell), material M_BoM_ClapperBronze.
- **Lanterns** (placed by PianoMR → Environments → Bell Tower → Place Lanterns and Ropes): "Lantern" by
  VladimirKrysenko, https://sketchfab.com/3d-models/lantern-b96cffa4485449b1b9d53afe26b1e4b8, **CC BY 4.0: credit
  it in every video description**, e.g. *Lantern model by VladimirKrysenko (CC BY 4.0)*. Converted by
  `tools/blender/lantern_import.py` (post removed, bracket wall-mounted, scale 0.8, 9,932 tris, textures to 1024 in
  `Textures/Lantern`). At (±3.1, 1.75, 5.5) (origin = bracket top at the wall; right one turned 180°), a warm #E3A34E
  point light at each candle flame (realtime for now). The earlier home-made hurricane lantern is kept as
  `tools/blender/lantern_rope.py` → Lantern_Simple.fbx (only if re-run).
- **Ropes** (`tools/blender/lantern_rope.py`):
  Three-strand hemp ropes with a wrapped knot and frayed tassel, bottom tip at (±2.45, 0.4, 4.8), up to the beam.
- **Stonework** (`tools/blender/stonework.py`, placed by PianoMR → Environments → Bell Tower → Place Stonework), from
  the concept's close-up: pillars of big rounded blocks at both sides of the opening (x 2.45-3.1, z 7-8, to 1.65 m,
  impost to 1.9), a low segmental arch so it shows in the recording frame (springs at 1.9 m, rises 1.5 m to a crown
  of 3.4 m, 11 voussoirs + keystone; the first semicircular version sprang at 3.85 m and was out of frame), the wall
  above it to the ceiling, a wider snowy base block under each pillar (0.17 m out, 0.5 m high) joining the wall base, and a knee-high stone base along both side walls (0.5 m high, 0.32 m out) with snow on top. Built in world
  space (Stonework.fbx at 0,0,0). Stone = M_BoM_StoneBlocks, a copy of M_BoM_Wall at tiling 1 (block UVs are real size).
  86 icicles hang under the arch near both its faces (longer and denser towards the crown) and under the imposts
  (Stonework_Icicles, M_BoM_Ice).
- **Snow** (`tools/blender/snow.py`, placed by PianoMR → Environments → Bell Tower → Place Snow): drifts in front of
  the stone base from z -3.3 to the pillars (z 7), up to ~0.45 m high (below the base's snowy top) and 0.55-1.35 m wide, built in world space
  (Snowdrifts.fbx at 0,0,0). M_BoM_Snowpack: tileable 512 snow textures (1 tile = 1 m), faint blue in the hollows,
  sparse glints in the smoothness for the lantern light. Bells (bell.py) carry a snow cap round the neck and ~30
  icicles (4-28 cm) on the lip. **Drift shape** (user feedback: piled snow bulges at its edge, it doesn't slope): the side drifts follow the whole stone base
  (along the wall, into the corner at each pillar foot, round the foot and along it to the floor edge; built as a
  height field of the pillow profile over the distance to the base) and use a "pillow"
  profile (full top rolling into a bulging shoulder, then a thin apron running out under the floor snow layer, so pile
  and layer meet without a step), with height, fullness and the shoulder's line varying along their length and
  lumps/wind ripples in the surface. At the arch the blown-in snow is only the thin layer (a solid band of floor snow
  across the opening breaking into patches); a piled bank with a cornice there was tried and rejected by the user. The ledge snow (stonework.py) bulges over the ledges' front edges. Snow textures have ~2.5x the
  relief they started with. ~24k triangles of drifts. **Snow overlays** (also snow.py, the user found the drifts alone too static with a hard
  cut-off): thin see-through layers on the floor (1024x2048) and both side walls (2048x1024) whose alpha masks paint
  crisp-edged patches breaking out of the drifts' toes, clumps and flecks with a dark wet path down the middle, more
  near the opening, snow clinging to the walls (more low down and near the opening). Materials M_BoM_SnowFloorOverlay /
  M_BoM_SnowWallOverlay (transparent Lit; one layer of overdraw over the floor). M_BoM_Ice is frosty white with a faint glow (clear glossy ice mirrored the dark
  night and read black; the user wants them white like the concept). The bronze bake adds a white snow/frost crust on
  the lip and its underside and on upward-facing surfaces, so the snow shows from below too.
- Bars: one colour (no hand split); temporary Max Distance 15 m, Speed 0.6 until the bar look is designed.
- Lighting (step 6, menu "Bell Tower → Set Up Lighting and Bake", Editor/BellTowerLighting.cs): Baked Indirect.
  Storm Light and both lantern lights are Mixed without shadows: their direct light stays realtime (the warm glints on
  the wet floor the user likes, normal maps), their bounce and the sky light are baked (directional lightmaps, ~12
  texels/m, one 1024 map, baked AO 0.6 m, indirect intensity 1.5). Stone, floor, walls, ceiling, beams, snow piles and
  the piano case are lightmapped; the bells block and bounce light in the bake but are probe-lit; lanterns, ropes,
  icicles and the see-through snow layers are probe-lit and stay out of the bake (the floor snow layer lies 6 mm above
  the floor and would black out its lightmap). A light probe grid fills the belfry (kept out of the bells, the snow
  piles and the arch) with a ring round each bell; one baked box-projected reflection probe (256, the inside of the
  belfry) makes bronze, ice and wet stone reflect the room instead of the open sky. ThemeLoader rebuilds the probe
  set after loading an environment additively (LightProbes.Tetrahedralize).
  After the first bake: the snow layers on floor and walls borrow the lightmap of the floor / side wall they lie on
  (SharedLightmap + a mesh copy whose UV2 lands on the surface's lightmap UVs, in Meshes/); probe light made them read
  as grey stains on the lantern-lit stone. Lantern lights 1.0 / range 6 (1.5 burned the wall behind them white).
- Wall snow thinned: mostly bare stone; a wavy 5-15 cm bank at the wall's foot, then solid white streaks and small
  clumps near the opening only (rank thresholds, ~6% of the wall). No half-see-through film: thin bluish snow read as
  grey stains on the lantern-lit stone.
- Ropes textured (menu "Bell Tower → Apply Rope Texture"): weathered hemp from lantern_rope.py, Textures/Rope (yarns at
  the twist angle, fibre streaks, grime, a few frost crystals; normal + AO). The rope's UVs now run along each strand
  (one tile = 10 cm); strands have 8 smooth sides.
- Sky replaced (user didn't like the Blockade Labs panorama; it didn't match the concept): only the arch shows sky, so
  the view through it is a painting (ChatGPT, from the concept: D:/PianoMR Assets/BellTower/Snowbound Moscow Beneath
  Violet Storm Clouds.png, 1672x941, horizon 35% up) on a curved screen 60 m out, centred on PlayerView. Framing
  (Backdrop/Backdrop_Layout.json, written by sky_backdrop.py): the original one, which the user prefers: 70 deg wide,
  centred straight ahead, skyline at eye level, the gold cathedral ~16 deg right of centre. (Tried 98 deg wide,
  skyline 5 deg down, turned 18.5 deg left: the user disliked the low horizon and wanted the cathedral further right.)
  (menu "Bell Tower → Place Sky Backdrop", shader PianoMR/Backdrop: unlit, no fog, brightness 0.9).
  tools/blender/sky_backdrop.py also makes Sky/Sky_Backdrop360.png (the painting where the screen shows it, mirrored
  copies round the rest, dark zenith and ground) for the skybox at rotation 0, so edges and reflections match. Fog =
  the painting's haze #6457A7 x 0.6. Don't rerun "Apply Sky and Fog": it puts the old panorama back.
- Snow in the air (step 7, menu "Bell Tower → Place Falling Snow", World/Weather): one wind from the arch, in gusts.
  Snow Outside (9-30 m out, unlit, fogged; dies at the arch plane z 8.6), Snow Blowing In (through the arch, fades and dies at z 3 or the floor: nothing over the keys or hands), Ground Drift (faint powder wisps low
  over the floor). ~1,800 particles at most; soft round flake texture Textures/Snow/Flake.png. The user prefers
  the first, near life-size look, just a tad stronger: flakes 1.5x (2-4 cm inside, 4.5-9 cm outside), a bit more of
  them, inside flakes lit by the lanterns with a faint glow. (Tried 3-4x bigger unlit flakes: too much.)
- Piano case (menu "Bell Tower → Place Piano Case", Editor/BellTowerPiano.cs; replaces the blockout case, kept switched
  off as "Piano Case (blockout)"): ChatGPT's design (D:/PianoMR Assets/BellTower/ChatGPT Image Dec 3 ... .png), built
  step by step in tools/blender/bell_tower_piano.py around the Korg B2 limits (keys open, cheeks 2.2 cm above the keys
  beside them, swooping to 7.5 cm at the back; deck 1.5 cm above the keys). Dark plum wood, brass trim, an apron of
  two scrollwork panels with cross medallions and an arched cathedral panel on a sunburst, a vine border on the rail
  round a quatrefoil, scroll bands on the cheeks' outer faces, a cross-and-acanthus ornament on every face of the
  upper legs, pedals near the floor on a lyre. Ornaments: the user compared ChatGPT's and code-drawn versions
  (tools/blender/ornaments_code.py) and chose all ChatGPT (D:/PianoMR Assets/BellTower/Ornaments/, fitted copies in
  Ornaments/fitted/). They're brass relief on the wood. `--export` bakes everything into one 4096 set
  (Textures/PianoCase: BaseColor, Normal, MetSmooth, AO at 2048) and exports Models/BellTower_PianoCase.fbx (~14k
  tris). Editable scene: D:/PianoMR Assets/BellTower/PianoCase.blend (clay version PianoCase_Clay.blend).

- **Note bars and particles** (from the user's reference images): bars use M_BoM_NoteBar (PianoMR/NoteBarAurora:
  dark violet, bright lavender rim, gold at the keys' end, pulsing core, flowing sine ribbons, twinkling ticks) plus
  the halo M_BoM_NoteBarGlow (PianoMR/NoteBarGlow, additive, with dust). Note particles: Prefabs/BoM_NoteParticles
  (menu "Bell Tower → Build Note Particles"): a gold flash where the bar starts, then while held a rising column of
  twinkling sparkles (gold-white turning blue) and blue smoke-wisp trails. Three shared systems emitted from code.
  Light on the floor: no real lights (too costly on the Quest); each bar draws a widened copy of itself on the floor
  (M_BoM_NoteBarLightPool, PianoMR/NoteBarLightPool, floor * (1 + light)), lit only from 0.45 m behind the keys
  (the piano case shadows the floor before that) to 7.5 m (where the belfry floor ends). Floor at keyboard y -0.74.
