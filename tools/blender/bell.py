"""
Builds the Russian bell for the Bells of Moscow scene and exports it to Unity as
PianoMR/Assets/PianoMR/Models/Bell_Russian.fbx, saves an editable Bell.blend, and renders previews.

Run headless (no need to open Blender):
    "D:/Program Files/Blender Foundation/Blender 5.3/blender.exe" --background --factory-startup \
        --python tools/blender/bell.py -- [--steps 48] [--no-render]

One bell, used three times in Unity: main bell at scale 1, side bells at scale 0.5. Size at scale 1: mouth
2.4 m wide, body 2.04 m tall, loop top 2.60 m. The origin is the centre of the mouth, so in Unity the
object's Y position is the rim height. Squat Russian shape: broad shoulders, straight sides, strong flared
lip, two decorative bands. The same profile is drawn in tools/blender/reference/bell_blueprint.png.

Four objects, one material each (Unity assigns materials by hand, the FBX carries none):
    Bell     bronze (body, neck and hanging loop; the loop opens along X, so the beam passes through it)
    Clapper  iron   (rod, big ball, small ball, pointed tip, hanging 0.64 m below the mouth so it shows in the video;
                     separate so it can swing later; polished bronze in Unity)
    Bell_Snow    snow   (a cap on the shoulder round the neck, uneven edge)
    Bell_Icicles ice    (about 30 icicles of 4-28 cm hanging from the lip)
"""
import argparse
import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Vector, noise

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ap = argparse.ArgumentParser()
ap.add_argument("--steps", type=int, default=48, help="Segments around the bell.")
ap.add_argument("--out", default=os.path.join(REPO, "PianoMR", "Assets", "PianoMR", "Models", "Bell_Russian.fbx"))
ap.add_argument("--blend", default="D:/PianoMR Assets/BellTower/Bell.blend")
ap.add_argument("--previews", default=os.path.join(HERE, "previews"))
ap.add_argument("--sky", default=os.path.join(REPO, "PianoMR", "Assets", "PianoMR", "Environments", "BellsOfMoscow",
                                              "Sky", "Sky_BellsOfMoscow.png"))
ap.add_argument("--no-render", action="store_true")
a = ap.parse_args(argv)

# Half cross-section (radius, height) in meters: outside from the lip up, inside from the lip up.
OUTER = [
    (1.20, 0.00), (1.21, 0.06), (1.16, 0.16), (1.07, 0.28),
    (1.03, 0.36), (1.04, 0.39), (1.00, 0.43),               # lower band
    (0.95, 0.60), (0.90, 0.85), (0.87, 1.10), (0.85, 1.35),
    (0.84, 1.50), (0.87, 1.53), (0.87, 1.62), (0.83, 1.65),  # upper (ornament) band
    (0.82, 1.78), (0.76, 1.90), (0.62, 1.98), (0.40, 2.03), (0.00, 2.04),
]
INNER = [
    (1.07, 0.00), (1.04, 0.10), (0.96, 0.26), (0.88, 0.48), (0.82, 0.75), (0.78, 1.05),
    (0.76, 1.35), (0.75, 1.62), (0.72, 1.78), (0.62, 1.88), (0.40, 1.94), (0.00, 1.95),
]
NECK = dict(radius=0.18, z0=2.04, z1=2.16)
LOOP = dict(major=0.20, minor=0.06, z=2.34)
# Clapper (heights from the mouth, negative = below it): the big ball hangs just below the rim, the tip 0.64 m
# below it (main bell: tip 0.96 m above the floor, 22 cm above the note bars).
CLAPPER = dict(rod_radius=0.035, rod_top=1.95, ball1_z=-0.13, ball1_r=0.17, neck_r=0.045,
               ball2_z=-0.40, ball2_r=0.10, tip_z=-0.64)

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene


def material(name, color, metallic, rough):
    m = bpy.data.materials.new(name)
    p = m.node_tree.nodes["Principled BSDF"]
    p.inputs["Base Color"].default_value = (*color, 1)
    p.inputs["Metallic"].default_value = metallic
    p.inputs["Roughness"].default_value = rough
    return m


bronze = material("Bronze", (0.30, 0.19, 0.09), 1.0, 0.42)
iron = material("Iron", (0.05, 0.05, 0.05), 0.8, 0.55)
snow = material("Snow", (0.88, 0.88, 0.95), 0.0, 0.7)
ice = material("Ice", (0.72, 0.82, 0.95), 0.0, 0.06)


def activate(obj):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj


def finish(obj, mat, sharp_angle=35, recalc=True):
    """Outward normals, one material, smooth with crisp edges, UVs. recalc=False keeps the built winding (open
    meshes, where Blender can't tell inside from outside)."""
    obj.data.materials.clear()
    obj.data.materials.append(mat)
    bm = bmesh.new(); bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0005)
    if recalc:
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(obj.data); bm.free()
    activate(obj)
    bpy.ops.object.shade_smooth_by_angle(angle=math.radians(sharp_angle))
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.02)
    bpy.ops.object.mode_set(mode="OBJECT")


# ---- the bell: closed half profile spun round Z
pts = list(reversed(OUTER)) + INNER
me = bpy.data.meshes.new("Bell")
me.from_pydata([(r, 0.0, z) for r, z in pts], [(i, i + 1) for i in range(len(pts) - 1)], [])
bell = bpy.data.objects.new("Bell", me)
scene.collection.objects.link(bell)
scr = bell.modifiers.new("Screw", "SCREW")
scr.axis = "Z"; scr.angle = 2 * math.pi
scr.steps = scr.render_steps = a.steps
scr.use_merge_vertices = True; scr.merge_threshold = 0.001
activate(bell)
bpy.ops.object.modifier_apply(modifier="Screw")

bpy.ops.mesh.primitive_cylinder_add(vertices=24, radius=NECK["radius"], depth=NECK["z1"] - NECK["z0"],
                                    location=(0, 0, (NECK["z0"] + NECK["z1"]) / 2))
neck = bpy.context.object
bpy.ops.mesh.primitive_torus_add(major_radius=LOOP["major"], minor_radius=LOOP["minor"], major_segments=24,
                                 minor_segments=8, location=(0, 0, LOOP["z"]), rotation=(0, math.pi / 2, 0))
loop = bpy.context.object
bpy.ops.object.select_all(action="DESELECT")
for o in (neck, loop, bell):
    o.select_set(True)
bpy.context.view_layer.objects.active = bell
bpy.ops.object.join()
finish(bell, bronze)

# ---- the clapper: one spun profile, hanging out below the mouth so it shows in the video: a rod, a collar, a big
# ball, a narrow neck, a smaller ball and a pointed tip (like the concept's)
def arc(cz, r, a0, a1, n):
    return [(r * math.cos(math.radians(a0 + (a1 - a0) * i / n)), cz + r * math.sin(math.radians(a0 + (a1 - a0) * i / n)))
            for i in range(n + 1)]


C = CLAPPER
prof = [(0.0, C["rod_top"]), (C["rod_radius"], C["rod_top"]), (C["rod_radius"], 0.10),
        (0.055, 0.075), (0.05, 0.055)]                                   # collar where the rod meets the ball
prof += arc(C["ball1_z"], C["ball1_r"], 78, -72, 12)                     # big ball
prof += [(C["neck_r"], C["ball1_z"] - C["ball1_r"] - 0.02)]              # neck
prof += arc(C["ball2_z"], C["ball2_r"], 62, -55, 9)                      # small ball
prof += [(0.045, C["ball2_z"] - C["ball2_r"] - 0.01), (0.026, C["tip_z"] + 0.07), (0.0, C["tip_z"])]  # point
me = bpy.data.meshes.new("Clapper")
me.from_pydata([(r, 0.0, z) for r, z in prof], [(i, i + 1) for i in range(len(prof) - 1)], [])
clapper = bpy.data.objects.new("Clapper", me)
scene.collection.objects.link(clapper)
cs = clapper.modifiers.new("Screw", "SCREW")
cs.axis = "Z"; cs.angle = 2 * math.pi; cs.steps = cs.render_steps = 24
cs.use_merge_vertices = True; cs.merge_threshold = 0.001
activate(clapper)
bpy.ops.object.modifier_apply(modifier="Screw")
finish(clapper, iron, sharp_angle=50)

# ---- snow on the shoulder: a cap following the bell's top, thick round the neck, thinning to an uneven edge
TOP = [(0.0, 2.04), (0.40, 2.03), (0.62, 1.98), (0.76, 1.90), (0.82, 1.78), (0.84, 1.70)]


def top_z(r):
    for (r0, z0), (r1, z1) in zip(TOP, TOP[1:]):
        if r <= r1:
            return z0 + (z1 - z0) * (r - r0) / (r1 - r0)
    return TOP[-1][1]


def top_normal(r):
    dzdr = (top_z(r + 0.01) - top_z(r - 0.01)) / 0.02
    ln = math.sqrt(1 + dzdr * dzdr)
    return -dzdr / ln, 1 / ln            # (radial, up)


bm = bmesh.new()
NPHI, NR = 64, 11
rings = []
for i in range(NR + 2):                  # the last ring is a skirt tucked under the edge, into the bronze
    ring = []
    for j in range(NPHI):
        phi = 2 * math.pi * j / NPHI
        c, s_ = math.cos(phi), math.sin(phi)
        edge = 0.70 + 0.09 * noise.noise(Vector((c * 1.4, s_ * 1.4, 2.0)))  # uneven edge of the cap
        t = min(i, NR) / NR
        r = 0.185 + (edge - 0.185) * t
        th = (0.14 * (1 - t ** 2.0) + 0.015) * (0.8 + 0.35 * (noise.noise(Vector((c * 3, s_ * 3, 5.0))) * 0.5 + 0.5))
        if i == NR + 1:
            th = -0.012
        nr, nz = top_normal(r)
        ring.append(bm.verts.new(Vector((r * c + nr * th * c, r * s_ + nr * th * s_, top_z(r) + nz * th))))
    rings.append(ring)
for i in range(NR + 1):
    for j in range(NPHI):
        k = (j + 1) % NPHI
        bm.faces.new((rings[i][j], rings[i + 1][j], rings[i + 1][k], rings[i][k]))   # winding faces up/out
me = bpy.data.meshes.new("Bell_Snow"); bm.to_mesh(me); bm.free()
bell_snow = bpy.data.objects.new("Bell_Snow", me); scene.collection.objects.link(bell_snow)
finish(bell_snow, snow, sharp_angle=80, recalc=False)

# ---- icicles hanging from the lip, in uneven clusters
rng = random.Random(3)
bm = bmesh.new()
n_ice = 0
for k in range(44):
    phi = 2 * math.pi * k / 44 + rng.uniform(-0.04, 0.04)
    if rng.random() < 0.3:
        continue
    length = 0.04 + rng.random() ** 2.2 * 0.24
    rad = 0.009 + length * 0.07
    c, s_ = math.cos(phi), math.sin(phi)
    top = Vector((1.14 * c, 1.14 * s_, 0.012))
    tip = top + Vector((0.02 * c * rng.random(), 0.02 * s_ * rng.random(), -length))
    ring = [bm.verts.new(top + rad * Vector((math.cos(2 * math.pi * m / 6), math.sin(2 * math.pi * m / 6), 0)))
            for m in range(6)]
    tv = bm.verts.new(tip)
    for m in range(6):
        bm.faces.new((ring[m], tv, ring[(m + 1) % 6]))                                  # winding faces out
    n_ice += 1
me = bpy.data.meshes.new("Bell_Icicles"); bm.to_mesh(me); bm.free()
icicles = bpy.data.objects.new("Bell_Icicles", me); scene.collection.objects.link(icicles)
finish(icicles, ice, sharp_angle=80, recalc=False)
print(f"[bell] icicles: {n_ice}")

PARTS = (bell, clapper, bell_snow, icicles)
for o in PARTS:
    o.data.update()
tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in PARTS)
print(f"[bell] triangles: {tris}")

# ---- save the editable .blend, then export the two objects
os.makedirs(os.path.dirname(a.blend), exist_ok=True)
bpy.ops.wm.save_as_mainfile(filepath=a.blend)
print("[bell] saved", a.blend)

bpy.ops.object.select_all(action="DESELECT")
for o in PARTS:
    o.select_set(True)
os.makedirs(os.path.dirname(a.out), exist_ok=True)
bpy.ops.export_scene.fbx(
    filepath=a.out, use_selection=True, object_types={"MESH"},
    apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
    axis_forward="-Z", axis_up="Y", use_mesh_modifiers=True, mesh_smooth_type="OFF",
    use_triangles=True, add_leaf_bones=False, bake_anim=False, path_mode="STRIP")
print("[bell] exported", a.out)

if a.no_render:
    sys.exit(0)

# ---------------------------------------------------------------- previews (not saved, not exported)
# Preview space = Blender space with +Y straight ahead of the player: Unity (x, y, z) -> Blender (x, z, y).
def unity(x, y, z): return Vector((x, z, y))


def instance(src, name, loc, scale):
    o = src.copy(); o.data = src.data; o.name = name
    o.location = loc; o.scale = (scale,) * 3
    scene.collection.objects.link(o)
    return o


stone = material("Stone", (0.22, 0.21, 0.23), 0.0, 0.55)
for x, y, s in ((0, 4.8, 1.0), (-1.75, 4.0, 0.5), (1.75, 4.0, 0.5)):
    rim = 1.6 if s == 1.0 else 1.45
    for part in PARTS:
        if s == 1.0:
            part.location = unity(x, rim, y)
        else:
            instance(part, f"{part.name} {x}", unity(x, rim, y), s)
bpy.ops.mesh.primitive_cube_add(location=unity(0, -0.15, 2.1)); fl = bpy.context.object
fl.scale = (3.9, 5.9, 0.15); fl.data.materials.append(stone)
for sx in (-1, 1):
    bpy.ops.mesh.primitive_cube_add(location=unity(3.5 * sx, 3.5, 2.5)); w = bpy.context.object
    w.scale = (0.4, 6.3, 3.5); w.data.materials.append(stone)

world = bpy.data.worlds.new("Sky"); scene.world = world
nt = world.node_tree
bg = nt.nodes["Background"]
if os.path.exists(a.sky):
    env = nt.nodes.new("ShaderNodeTexEnvironment"); env.image = bpy.data.images.load(a.sky)
    tc = nt.nodes.new("ShaderNodeTexCoord"); mp = nt.nodes.new("ShaderNodeMapping")
    mp.inputs["Rotation"].default_value[2] = math.radians(180)  # = Unity rotation 180 (Unity = 360 - Blender)
    nt.links.new(tc.outputs["Generated"], mp.inputs["Vector"]); nt.links.new(mp.outputs["Vector"], env.inputs["Vector"])
    nt.links.new(env.outputs["Color"], bg.inputs["Color"])
    bg.inputs["Strength"].default_value = 0.7
else:
    bg.inputs["Color"].default_value = (0.08, 0.06, 0.14, 1)
for x in (-2.95, 2.95):  # the lanterns
    lamp = bpy.data.objects.new("Lantern", bpy.data.lights.new("Lantern", "POINT"))
    lamp.data.energy = 120; lamp.data.color = (1.0, 0.62, 0.28); lamp.location = unity(x * 0.9, 1.45, 5.5)
    scene.collection.objects.link(lamp)

engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
scene.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "BLENDER_EEVEE_NEXT"
scene.render.resolution_x = scene.render.resolution_y = 900
scene.view_settings.view_transform = "Standard"
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); scene.collection.objects.link(cam); scene.camera = cam
cam.data.sensor_fit = "VERTICAL"
os.makedirs(a.previews, exist_ok=True)


def shoot(name, eye, pitch_down, vfov):
    cam.location = eye
    cam.rotation_euler = (math.radians(90 - pitch_down), 0, 0)
    cam.data.angle = math.radians(vfov)
    scene.render.filepath = os.path.join(a.previews, name + ".png")
    bpy.ops.render.render(write_still=True)
    print("[bell] preview:", scene.render.filepath)


shoot("bell_recording", unity(0, 1.2, 0), 30, 80)   # the real recording frame
shoot("bell_look_up", unity(0, 1.2, 0), -25, 80)     # looking up at the bells
