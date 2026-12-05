"""Mrs Magic, step 3: the cloud meadow blockout. Builds the meadow's ground and simple flower stand-ins from the
layout file, exports them for Unity and renders previews from the recording angle.

    blender --background --factory-startup --python tools/blender/meadow_blockout.py -- [--no-render] [--size 900]

Reads PianoMR/Assets/PianoMR/Environments/MrsMagic/Blockout_Layout.json ('ground', 'items', 'lighting'; Unity world
space, meters: origin = ground under the middle of the keys, +Z straight ahead, eye ~(0, 1.2, 0)) and writes:
    PianoMR/Assets/PianoMR/Models/MrsMagic_MeadowBlockout.fbx   built in world space, placed at 0,0,0. Objects:
        Meadow_Ground (UVs in meters), Flowers_Pink / _White / _Purple / _Red (heads), Flowers_Stems
    tools/blender/previews/mrsmagic_meadow_recording.png   the Quest recording frame: 30 deg down, 80 deg view
    tools/blender/previews/mrsmagic_meadow_ahead.png       the same eye looking straight ahead
    tools/blender/previews/mrsmagic_meadow_overview.png    from above and behind, to see the hill's shape
    tools/blender/previews/mrsmagic_meadow_right/behind/left.png   the head turned, to check the sky all round
Flowers keep below the bars in the lane straight ahead (|x| < barLaneHalfWidth): their tops stay barClearance under
barHeight, measured from the ground they stand on.
"""
import argparse
import json
import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
ASSETS = os.path.join(REPO, "PianoMR", "Assets", "PianoMR")
LAYOUT = os.path.join(ASSETS, "Environments", "MrsMagic", "Blockout_Layout.json")
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ap = argparse.ArgumentParser()
ap.add_argument("--out", default=os.path.join(ASSETS, "Models", "MrsMagic_MeadowBlockout.fbx"))
ap.add_argument("--previews", default=os.path.join(HERE, "previews"))
ap.add_argument("--size", type=int, default=900)
ap.add_argument("--no-render", action="store_true")
ap.add_argument("--sky", default=os.path.join(ASSETS, "Environments", "MrsMagic", "Sky", "Sky_Backdrop360.png"),
                help="360 sky from tools/sky_panorama.py; if it exists the previews use it instead of the stand-in clouds.")
a = ap.parse_args(argv)

with open(LAYOUT, encoding="utf-8") as f:
    layout = json.load(f)
G = layout["ground"]

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene


def U(x, y, z):
    """Unity world -> Blender (the FBX export turns Blender (x, y, z) into Unity (-x, z, -y))."""
    return Vector((-x, -z, y))


def smoothstep(e0, e1, v):
    t = min(max((v - e0) / (e1 - e0), 0.0), 1.0)
    return t * t * (3 - 2 * t)


def summit_dist(x, z):
    """Distance from the summit, stretched sideways (the flanks fall away faster than the meadow ahead)."""
    dz = z - G["summitZ"]
    return math.hypot(x / G["sideScale"], dz if dz > 0 else dz / G["backScale"])


def height(x, z):
    """Ground height (Unity y) at x, z: a near-flat top round the piano, a rounded shoulder, then the mountain's flanks."""
    s = summit_dist(x, z)
    h = -G["plateauDrop"] * max(s - G["plateauRadius"], 0.0) ** 2
    h -= G["shoulderDrop"] * max(s - G["shoulderRadius"], 0.0) ** 2
    h -= G["cliffDrop"] * max(s - G["cliffRadius"], 0.0) ** 2
    # gentle swells so it doesn't look machined; none under the piano and bench
    r = math.hypot(x, z)
    h += 0.05 * smoothstep(2.5, 5.0, r) * (math.sin(x * 0.55 + 1.3) * math.cos(z * 0.43) + 0.5 * math.sin(x * 1.1 - z * 0.9))
    return max(h, G["floor"])


# ---------------------------------------------------------------- ground
STEP = 0.5
xs = [-26 + i * STEP for i in range(int(52 / STEP) + 1)]
zs = [-22 + i * STEP for i in range(int(52 / STEP) + 1)]
bm = bmesh.new()
uv = bm.loops.layers.uv.new("UVMap")
grid = [[bm.verts.new(U(x, height(x, z), z)) for x in xs] for z in zs]
for j in range(len(zs) - 1):
    for i in range(len(xs) - 1):
        vs = (grid[j][i], grid[j + 1][i], grid[j + 1][i + 1], grid[j][i + 1])
        face = bm.faces.new(vs)
        for loop in face.loops:
            co = loop.vert.co
            loop[uv].uv = (-co.x, -co.y)            # meters in Unity x, z
bm.normal_update()
bm.faces.ensure_lookup_table()
if bm.faces[len(bm.faces) // 2].normal.z < 0:
    bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
me = bpy.data.meshes.new("Meadow_Ground")
bm.to_mesh(me)
bm.free()
ground = bpy.data.objects.new("Meadow_Ground", me)
scene.collection.objects.link(ground)
for p in me.polygons:
    p.use_smooth = True

# ---------------------------------------------------------------- flower stand-ins
rng = random.Random(G["flowerSeed"])
KINDS = (  # name, share, head radius, head height factor
    ("Pink", 0.35, (0.07, 0.10), 0.45),    # cosmos
    ("White", 0.27, (0.045, 0.07), 0.5),   # daisies and dandelion clocks
    ("Purple", 0.22, (0.035, 0.045), 2.5), # lupine / lavender spikes
    ("Red", 0.16, (0.06, 0.08), 0.6),      # poppies
)
heads = {k[0]: bmesh.new() for k in KINDS}
stems = bmesh.new()


def keep_out(x, z):
    """Piano case and the player's seat."""
    return abs(x) < 0.9 and -1.6 < z < 0.95


def pick_kind():
    t = rng.random()
    for k in KINDS:
        t -= k[1]
        if t <= 0:
            return k
    return KINDS[-1]


clumps = 0
tries = 0
while clumps < G["flowerCount"] and tries < 200000:
    tries += 1
    x = rng.uniform(-7, 7)
    z = rng.uniform(-10, 12)
    if summit_dist(x, z) > G["flowerRadius"] or keep_out(x, z):
        continue
    r = math.hypot(x, z - 1.0)
    weight = 1.0 / (1.0 + (r / 5.0) ** 2)                       # densest round the piano
    if abs(x) < G["barLaneHalfWidth"] and z > 0:
        weight *= 0.45                                          # a slightly clearer lane ahead
    if z < -1:
        weight *= 0.5                                           # behind you matters less
    if rng.random() > weight:
        continue
    clumps += 1
    kind = pick_kind()
    near = smoothstep(9.0, 2.0, r)
    for _ in range(rng.randint(3, 6)):
        fx = x + rng.uniform(-0.25, 0.25)
        fz = z + rng.uniform(-0.25, 0.25)
        if keep_out(fx, fz):
            continue
        g = height(fx, fz)
        h = rng.uniform(0.25, 0.45) + near * rng.uniform(0.15, 0.5)   # tall near the piano, shorter towards the crest
        if abs(fx) < G["barLaneHalfWidth"] and fz > 0.5:
            h = min(h, G["barHeight"] - G["barClearance"] - g)
        if h < 0.12:
            continue
        rad = rng.uniform(*kind[2])
        tall = rad * kind[3]
        top = U(fx, g + h, fz)
        # stem: a thin four-sided spike from the ground to the head
        base = U(fx, g, fz)
        ring = [stems.verts.new(base + Vector((0.008 * math.cos(t), 0.008 * math.sin(t), 0)))
                for t in (0, math.pi / 2, math.pi, 1.5 * math.pi)]
        tip = stems.verts.new(top)
        for i in range(4):
            stems.faces.new((ring[i], ring[(i + 1) % 4], tip))
        # head: a squashed (or, for lupines, stretched) ball
        hb = heads[kind[0]]
        res = bmesh.ops.create_icosphere(hb, subdivisions=1, radius=1.0)
        cz = top.z + (tall * 0.5 if kind[0] == "Purple" else 0.0)
        for v in res["verts"]:
            v.co = Vector((top.x + v.co.x * rad, top.y + v.co.y * rad, cz + v.co.z * tall))
print(f"[meadow] {clumps} flower clumps")

objs = [ground]
for name, b in list(heads.items()) + [("Stems", stems)]:
    m = bpy.data.meshes.new("Flowers_" + name)
    b.normal_update()
    b.to_mesh(m)
    b.free()
    o = bpy.data.objects.new("Flowers_" + name, m)
    scene.collection.objects.link(o)
    objs.append(o)
for o in objs:
    tris = sum(len(p.vertices) - 2 for p in o.data.polygons)
    print(f"[meadow] {o.name}: {tris} triangles")

bpy.ops.object.select_all(action="DESELECT")
for o in objs:
    o.select_set(True)
bpy.context.view_layer.objects.active = ground
os.makedirs(os.path.dirname(a.out), exist_ok=True)
bpy.ops.export_scene.fbx(
    filepath=a.out, use_selection=True, object_types={"MESH"},
    apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
    axis_forward="-Z", axis_up="Y", use_mesh_modifiers=True, mesh_smooth_type="FACE",
    use_triangles=True, add_leaf_bones=False, bake_anim=False, path_mode="STRIP")
print("[meadow] exported", a.out)
if a.no_render:
    sys.exit(0)

# ---------------------------------------------------------------- previews


def mat(name, col, rough, emit=None, strength=4.0):
    m = bpy.data.materials.new(name)
    p = m.node_tree.nodes["Principled BSDF"]
    p.inputs["Base Color"].default_value = (*col, 1)
    p.inputs["Roughness"].default_value = rough
    if emit:
        p.inputs["Emission Color"].default_value = (*emit, 1)
        p.inputs["Emission Strength"].default_value = strength
    return m


mats = {m["name"]: mat(m["name"], m["color"], 1.0 - m["smoothness"]) for m in layout["materials"]}
ground.data.materials.append(mats["Meadow"])
for o in objs[1:]:
    o.data.materials.append(mats[o.name.split("_")[1].replace("Stems", "Stem")])


def place(shape, center, size, m):
    if shape == "cube":
        bpy.ops.mesh.primitive_cube_add(size=1)
    elif shape == "cylinder":
        bpy.ops.mesh.primitive_cylinder_add(radius=0.5, depth=1, vertices=32)
    else:
        bpy.ops.mesh.primitive_uv_sphere_add(radius=0.5, segments=48, ring_count=24)
        bpy.ops.object.shade_smooth()
    o = bpy.context.object
    o.location = U(*center)
    o.scale = (size[0], size[2], size[1])
    o.data.materials.append(m)
    return o


use_sky = os.path.exists(a.sky)
for it in layout["items"]:
    if use_sky and it["group"] in ("Clouds", "Peaks"):
        continue                                   # the painting has the cloud sea and the far peaks
    place(it["shape"], it["center"], it["size"], mats[it["mat"]])

# piano stand-in (cream case, keys) and a few bars on their way over the crest
place("cube", (0, 0.36, 0.5), (1.36, 0.72, 0.36), mat("Case", (0.92, 0.86, 0.76), 0.4))
place("cube", (0, 0.728, 0.425), (1.222, 0.024, 0.15), mat("Keys", (0.95, 0.93, 0.9), 0.3))
bar = mat("Bar", (1.0, 0.85, 0.9), 0.3, emit=(1.0, 0.8, 0.85), strength=3.0)
rnd = random.Random(4)
for _ in range(9):
    x = rnd.uniform(-0.55, 0.55)
    z0 = rnd.uniform(0.8, 14.0)
    ln = rnd.uniform(0.4, 1.6)
    place("cube", (x, 0.75, z0 + ln / 2), (0.02, 0.004, ln), bar)

L = layout["lighting"]
ex, ey = (math.radians(v) for v in L["sunEuler"][:2])
fwd = U(math.sin(ey) * math.cos(ex), -math.sin(ex), math.cos(ey) * math.cos(ex))   # where the light travels
sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
scene.collection.objects.link(sun)
sun.data.energy = 3.0 * L["sunIntensity"]
sun.data.color = L["sunColor"]
sun.data.angle = math.radians(1.0)
sun.rotation_euler = (-fwd).to_track_quat("Z", "Y").to_euler()
if not use_sky:
    disc = place("sphere", (0, 0, 0), (30, 30, 30), mat("SunDisc", (1, 0.9, 0.7), 1, emit=(1.0, 0.85, 0.6), strength=12))
    disc.location = -fwd * 900

# sky: lilac below the horizon (the cloud sea's far end), peach at the horizon, pink, then lavender blue overhead
w = bpy.data.worlds.new("W")
scene.world = w
nt = w.node_tree
tc = nt.nodes.new("ShaderNodeTexCoord")
sep = nt.nodes.new("ShaderNodeSeparateXYZ")
ramp = nt.nodes.new("ShaderNodeValToRGB")
nt.links.new(tc.outputs["Generated"], sep.inputs[0])
nt.links.new(sep.outputs["Z"], ramp.inputs["Fac"])
nt.links.new(ramp.outputs["Color"], nt.nodes["Background"].inputs["Color"])
cr = ramp.color_ramp
stops = ((0.0, (1.0, 0.72, 0.52)), (0.08, (0.98, 0.62, 0.62)), (0.25, (0.85, 0.6, 0.75)), (0.6, (0.55, 0.52, 0.78)))
cr.elements[0].position, cr.elements[0].color = stops[0][0], (*stops[0][1], 1)
cr.elements[1].position, cr.elements[1].color = stops[-1][0], (*stops[-1][1], 1)
for pos, col in stops[1:-1]:
    e = cr.elements.new(pos)
    e.color = (*col, 1)
nt.nodes["Background"].inputs["Strength"].default_value = 0.7
if use_sky:
    # the painted 360 sky. Unity's Skybox/Panoramic looks at u 0.25 straight ahead, Blender's equirectangular map at
    # u 0.75 (both growing to the right), so turn it half round. Shown as is (unlit painting), lights more softly.
    env = nt.nodes.new("ShaderNodeTexEnvironment")
    env.image = bpy.data.images.load(a.sky)
    coord = nt.nodes.new("ShaderNodeTexCoord")
    turn = nt.nodes.new("ShaderNodeMapping")
    turn.inputs["Rotation"].default_value[2] = math.pi
    nt.links.new(coord.outputs["Generated"], turn.inputs["Vector"])
    nt.links.new(turn.outputs["Vector"], env.inputs["Vector"])
    lp = nt.nodes.new("ShaderNodeLightPath")
    mix = nt.nodes.new("ShaderNodeMixShader")
    bg_cam = nt.nodes.new("ShaderNodeBackground")
    bg_lit = nt.nodes["Background"]
    nt.links.new(env.outputs["Color"], bg_cam.inputs["Color"])
    nt.links.new(env.outputs["Color"], bg_lit.inputs["Color"])
    bg_cam.inputs["Strength"].default_value = 1.0
    bg_lit.inputs["Strength"].default_value = 0.6
    out = nt.nodes["World Output"]
    nt.links.new(bg_lit.outputs[0], mix.inputs[1])
    nt.links.new(bg_cam.outputs[0], mix.inputs[2])
    nt.links.new(lp.outputs["Is Camera Ray"], mix.inputs["Fac"])
    nt.links.new(mix.outputs[0], out.inputs["Surface"])
    print("[meadow] previews use the painted sky", a.sky)
# in a world, 'Generated' is the view direction, so Z = sin(elevation): 0 at the horizon (below it is clamped)

engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
scene.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "BLENDER_EEVEE_NEXT"
scene.render.resolution_x = scene.render.resolution_y = a.size
scene.eevee.taa_render_samples = 64
scene.view_settings.view_transform = "Standard"
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
scene.collection.objects.link(cam)
scene.camera = cam
cam.data.sensor_fit = "VERTICAL"
cam.data.clip_end = 3000
os.makedirs(a.previews, exist_ok=True)
for name, pos, pitch, yaw in (("mrsmagic_meadow_recording", (0, 1.2, 0), 30, 0),
                              ("mrsmagic_meadow_ahead", (0, 1.2, 0), 0, 0),
                              ("mrsmagic_meadow_overview", (0, 9, -20), 22, 0),
                              # the head turned (yaw in degrees right of ahead), a little down
                              ("mrsmagic_meadow_right", (0, 1.2, 0), 10, 90),
                              ("mrsmagic_meadow_behind", (0, 1.2, 0), 10, 180),
                              ("mrsmagic_meadow_left", (0, 1.2, 0), 10, -90)):
    cam.location = U(*pos)
    cam.data.angle = math.radians(80)
    cam.rotation_euler = (math.radians(90 - pitch), 0, math.pi - math.radians(yaw))   # ahead = Blender -Y
    scene.render.filepath = os.path.join(a.previews, name + ".png")
    bpy.ops.render.render(write_still=True)
    print("[meadow] preview:", scene.render.filepath)
