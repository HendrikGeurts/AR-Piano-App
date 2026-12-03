"""
Builds the stone architecture the blockout lacks, from the concept's close-up: a massive pillar of big rough-hewn
blocks at each side of the open front, the arch springing from them over the opening (with the wall above it up to
the ceiling), and a projecting base course along the bottom of both side walls, all with rounded block edges and
snow on the ledges. Exports PianoMR/Assets/PianoMR/Models/Stonework.fbx, built in Unity world space (place it at
0,0,0 with no rotation), and renders previews.

    "D:/Program Files/Blender Foundation/Blender 5.3/blender.exe" --background --factory-startup \
        --python tools/blender/stonework.py -- [--seed 11] [--no-render]

Layout (Unity world, meters; walls' inner faces at x = +-3.1, floor edge at z = 8, ceiling at y = 7):
    pillars   x 2.45..3.1 (0.65 out from each wall), z 7.0..8.0, up to y 1.65, then an impost block to 1.9
    arch      a low segmental arch so it shows in the recording frame: springs at y 1.9, rises 1.5 m to an inner
              crown of 3.4 (inner radius 2.75, centre 1.25 m below the springing), 0.55 m deep stones, 11 voussoirs
              and a keystone, z 7.0..8.0
    spandrel  the wall between the arch and the ceiling, same depth
    feet      under each pillar a wider base block, 0.17 m out on the room side and the front, 0.5 m high
    base      x 2.78..3.1 (0.32 out from each wall), y 0..0.5, z -3.4..6.83 (to the pillar foot), blocks 0.8-1.4 m long
    snow      on the base's top (lumps with gaps), on the pillar feet and the imposts

Three objects: Stonework (stone; UVs box-mapped at 2 m per texture tile with a random offset per block),
Stonework_Snow (snow; UVs in meters) and Stonework_Icicles (ice: along the underside of the arch near both faces,
longer and denser towards the crown, and a few under the imposts).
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
ENV = os.path.join(REPO, "PianoMR", "Assets", "PianoMR", "Environments", "BellsOfMoscow")
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ap = argparse.ArgumentParser()
ap.add_argument("--seed", type=int, default=11)
ap.add_argument("--out", default=os.path.join(REPO, "PianoMR", "Assets", "PianoMR", "Models", "Stonework.fbx"))
ap.add_argument("--blend", default="D:/PianoMR Assets/BellTower/Stonework.blend")
ap.add_argument("--previews", default=os.path.join(HERE, "previews"))
ap.add_argument("--no-render", action="store_true")
a = ap.parse_args(argv)

rng = random.Random(a.seed)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

WALL, EDGE, CEIL = 3.1, 8.0, 7.0
PIER_IN, PIER_Z0, PIER_TOP = 2.45, 7.0, 1.65
IMPOST_H, SPRING = 0.25, 1.9
RISE, RING = 1.5, 0.55                                         # segmental arch: rise over the 4.9 m span, stone depth
R_IN = (PIER_IN ** 2 + RISE ** 2) / (2 * RISE)                 # 2.75
CY = SPRING - (R_IN - RISE)                                    # centre of the arc, below the springing
R_OUT = R_IN + RING
ALPHA = math.atan2(SPRING - CY, PIER_IN)                       # springing angle (~27 degrees)
BASE_OUT, BASE_H, BASE_Z0 = 2.78, 0.5, -3.4
FOOT = 0.17                                                     # the pillar feet stick out this far
FOOT_IN, FOOT_Z0 = PIER_IN - FOOT, PIER_Z0 - FOOT              # 2.28, 6.83: the wall base ends here
TILE = 2.0          # meters per texture tile (the stone texture is "2 m wide")
BEVEL = 0.04


def U(x, y, z):
    """Unity world -> Blender (the FBX export turns Blender (x, y, z) into Unity (-x, z, -y))."""
    return Vector((-x, -z, y))


stone_bm = bmesh.new()
stone_uv = stone_bm.loops.layers.uv.new("UVMap")


def add_block(corners, bevel=BEVEL):
    """A block from 8 Unity-space corners (bottom 4 then top 4, each counter-clockwise seen from outside), bevelled,
    box-mapped UVs with a random offset, appended to the stone mesh."""
    bm = bmesh.new()
    v = [bm.verts.new(U(*c)) for c in corners]
    for f in ((0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)):
        bm.faces.new([v[i] for i in f])
    bm.normal_update()
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=2, profile=0.5, affect="EDGES")
    off = (rng.random(), rng.random())
    me = bpy.data.meshes.new("tmp"); bm.to_mesh(me); bm.free()
    bm2 = stone_bm
    base = len(bm2.verts)
    vmap = [bm2.verts.new(vv.co) for vv in me.vertices]
    bm2.verts.ensure_lookup_table()
    for p in me.polygons:
        f = bm2.faces.new([vmap[i] for i in p.vertices])
        f.smooth = True
        n = p.normal
        ax = max(range(3), key=lambda i: abs(n[i]))
        for loop in f.loops:
            co = loop.vert.co
            uv = [co[i] for i in range(3) if i != ax]
            loop[stone_uv].uv = (uv[0] / TILE + off[0], uv[1] / TILE + off[1])
    bpy.data.meshes.remove(me)


def box(x0, x1, y0, y1, z0, z1, bevel=BEVEL):
    c = [(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1)]
    top = [(x0, y1, z0), (x1, y1, z0), (x1, y1, z1), (x0, y1, z1)]
    add_block(c + top, bevel)


# ---------------------------------------------------------------- pillar feet: a wider base block under each pillar,
# as high as the wall base and joining it, with snow on top
for side in (-1, 1):
    zs = FOOT_Z0 + rng.uniform(0.5, 0.65)
    for z0, z1 in ((FOOT_Z0, zs), (zs, EDGE)):
        xa, xb = sorted((side * (FOOT_IN + rng.uniform(-0.01, 0.01)), side * WALL))
        box(xa, xb, 0.0, BASE_H + rng.uniform(0.0, 0.02), z0, z1, bevel=0.05)

# ---------------------------------------------------------------- pillars (standing on their feet)
for side in (-1, 1):
    y = BASE_H
    split_first = True
    while y < PIER_TOP - 0.05:
        h = min(rng.uniform(0.42, 0.6), PIER_TOP - y)
        if PIER_TOP - (y + h) < 0.3:
            h = PIER_TOP - y
        zs = PIER_Z0 + (rng.uniform(0.35, 0.5) if split_first else rng.uniform(0.5, 0.65))
        split_first = not split_first
        for z0, z1 in ((PIER_Z0, zs), (zs, EDGE)):
            inner = PIER_IN + rng.uniform(-0.035, 0.03)                  # blocks sit unevenly, heavy and rounded
            xa, xb = sorted((side * inner, side * WALL))
            box(xa, xb, y, y + h, z0, z1, bevel=0.07)
        y += h
    xa, xb = sorted((side * (PIER_IN - 0.06), side * WALL))           # impost: a slab sticking out a little
    box(xa, xb, PIER_TOP, SPRING, PIER_Z0 - 0.06, EDGE + 0.06, bevel=0.03)

# ---------------------------------------------------------------- arch: voussoirs from the springing to the crown
N = 11
angles = [ALPHA + (math.pi - 2 * ALPHA) * i / N for i in range(N + 1)]
for i in range(N):
    a0, a1 = angles[i], angles[i + 1]
    r_out = R_OUT + (0.12 if i == N // 2 else rng.uniform(-0.02, 0.03))  # the keystone stands out
    pts = []
    for (r, ang) in ((R_IN, a0), (R_IN, a1), (r_out, a1), (r_out, a0)):
        pts.append((r * math.cos(ang), CY + r * math.sin(ang)))
    corners = [(x, y, PIER_Z0) for x, y in pts] + [(x, y, EDGE) for x, y in pts]
    add_block([corners[0], corners[3], corners[7], corners[4], corners[1], corners[2], corners[6], corners[5]])

# ---------------------------------------------------------------- spandrel: the wall above the arch, up to the ceiling
for side in (-1, 1):
    bm = bmesh.new()
    outline = [(side * WALL, SPRING), (side * WALL, CEIL), (0.0, CEIL)]
    # the arch's back from the crown down to its outer springing point, then along the first stone's sloping bed to
    # the inner springing point (the skewback); the impost below closes it
    for k in range(17):
        ang = math.pi / 2 + (side * -1) * (math.pi / 2 - ALPHA) * k / 16
        outline.append((R_OUT * math.cos(ang), CY + R_OUT * math.sin(ang)))
    outline.append((side * PIER_IN, SPRING))
    front = [bm.verts.new(U(x, y, PIER_Z0)) for x, y in outline]
    back = [bm.verts.new(U(x, y, EDGE)) for x, y in outline]
    bm.faces.new(front); bm.faces.new(list(reversed(back)))
    n = len(outline)
    for k in range(n):
        bm.faces.new((front[k], front[(k + 1) % n], back[(k + 1) % n], back[k]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new("tmp"); bm.to_mesh(me); bm.free()
    vmap = [stone_bm.verts.new(vv.co) for vv in me.vertices]
    off = (rng.random(), rng.random())
    for p in me.polygons:
        f = stone_bm.faces.new([vmap[i] for i in p.vertices])
        ax = max(range(3), key=lambda i: abs(p.normal[i]))
        for loop in f.loops:
            co = loop.vert.co
            uv = [co[i] for i in range(3) if i != ax]
            loop[stone_uv].uv = (uv[0] / TILE + off[0], uv[1] / TILE + off[1])
    bpy.data.meshes.remove(me)

# ---------------------------------------------------------------- base course along both side walls
for side in (-1, 1):
    z = BASE_Z0
    while z < FOOT_Z0 - 0.05:
        length = min(rng.uniform(0.8, 1.4), FOOT_Z0 - z)
        if FOOT_Z0 - (z + length) < 0.4:
            length = FOOT_Z0 - z
        out = BASE_OUT + rng.uniform(-0.015, 0.015)
        xa, xb = sorted((side * out, side * WALL))
        box(xa, xb, 0.0, BASE_H + rng.uniform(-0.02, 0.02), z, z + length)
        z += length

me = bpy.data.meshes.new("Stonework")
stone_bm.normal_update(); stone_bm.to_mesh(me); stone_bm.free()
stonework = bpy.data.objects.new("Stonework", me); scene.collection.objects.link(stonework)

# ---------------------------------------------------------------- snow on the ledges
snow_bm = bmesh.new()
snow_uv = snow_bm.loops.layers.uv.new("UVMap")


def snow_strip(side, x_in, x_out, y, z0, z1, depth, seed, gaps=True, nu=4):
    """A lumpy snow strip lying on a ledge from x_in (room side) to x_out (wall), z0..z1. At the ledge's front edge
    the snow bulges out over it and curls down under itself, like a small cornice, instead of just stopping."""
    nv = max(2, int((z1 - z0) * 16))
    rows, uvs = [], {}
    for j in range(nv + 1):
        z = z0 + (z1 - z0) * j / nv
        amount = 0.6 + 0.5 * noise.noise(Vector((z * 1.3, seed, 0.5)))
        if gaps and amount < 0.35:
            amount = 0.0
        amount *= min(1.0, (z - z0) / 0.15, (z1 - z) / 0.15)
        top = depth * amount * (0.8 + 0.4 * (noise.noise(Vector((x_in * 4, z * 4, seed))) * 0.5 + 0.5))
        reach = (0.035 + 0.03 * (noise.noise(Vector((z * 3.1, seed, 2.0))) * 0.5 + 0.5)) * min(1.0, amount * 1.5)
        # the lip: from under the ledge edge, out and up over it (in distance into the room, height above the ledge)
        pts = [(-0.01, -0.012 * min(1.0, amount * 3)), (reach * 0.7, top * 0.15 - 0.03 * min(1.0, amount * 2)),
               (reach, top * 0.5), (reach * 0.8, top * 0.85)]
        for i in range(nu + 1):                                            # then across the top to the wall
            t = i / nu
            hump = math.sin(math.pi * min(1.0, 0.35 + 0.65 * t)) ** 0.5
            h = top * hump * (0.85 + 0.3 * (noise.noise(Vector((t * 3, z * 4, seed + 1))) * 0.5 + 0.5))
            pts.append((-(x_out - x_in) * t, h))
        row = []
        for out, h in pts:
            x = x_in - out
            v = snow_bm.verts.new(U(side * x, y + h - 0.004, z)); uvs[v] = (side * x, z)
            row.append(v)
        rows.append(row)
    nu = len(rows[0]) - 1
    for j in range(nv):
        for i in range(nu):
            q = (rows[j][i], rows[j][i + 1], rows[j + 1][i + 1], rows[j + 1][i])
            f = snow_bm.faces.new(q if side > 0 else tuple(reversed(q)))
            f.smooth = True
            for loop in f.loops:
                loop[snow_uv].uv = uvs[loop.vert]


for side, s in ((-1, 1.0), (1, 5.0)):
    snow_strip(side, BASE_OUT, WALL, BASE_H, BASE_Z0 + 0.2, FOOT_Z0 + 0.05, 0.08, s)              # on the base
    snow_strip(side, FOOT_IN, WALL, BASE_H + 0.01, FOOT_Z0, EDGE - 0.02, 0.10, s + 4, gaps=False)  # on the foot
    snow_strip(side, PIER_IN - 0.06, PIER_IN + 0.12, SPRING, PIER_Z0 - 0.04, EDGE + 0.04, 0.06, s + 9, gaps=False, nu=3)
snow_bm.normal_update()
if sum(f.normal.z for f in snow_bm.faces) < 0:
    bmesh.ops.reverse_faces(snow_bm, faces=snow_bm.faces)
me = bpy.data.meshes.new("Stonework_Snow"); snow_bm.to_mesh(me); snow_bm.free()
snow_obj = bpy.data.objects.new("Stonework_Snow", me); scene.collection.objects.link(snow_obj)

# ---------------------------------------------------------------- icicles under the arch and under the imposts
ice_bm = bmesh.new()
ice_rng = random.Random(a.seed + 100)


def icicle(x, y_top, z, length, rad, sides=6):
    """A hanging cone: its top 2 cm up inside the stone, tip `length` below the stone, a slight random lean."""
    top = U(x, y_top + 0.02, z)
    tip = U(x + ice_rng.uniform(-0.012, 0.012), y_top - length, z + ice_rng.uniform(-0.012, 0.012))
    ring = [ice_bm.verts.new(top + rad * Vector((math.cos(2 * math.pi * k / sides), math.sin(2 * math.pi * k / sides), 0)))
            for k in range(sides)]
    tv = ice_bm.verts.new(tip)
    for k in range(sides):
        ice_bm.faces.new((ring[k], tv, ring[(k + 1) % sides]))                    # faces outward


n_ice = 0
for z_face in (PIER_Z0 + 0.06, EDGE - 0.06):                                    # along both faces of the arch
    th = ALPHA + 0.06
    while th < math.pi - ALPHA - 0.06:
        down = math.sin(th)                                                     # 1 at the crown, where the soffit faces down
        steep = (th - ALPHA) / (math.pi / 2 - ALPHA)                            # 0 at the springing .. 1 at the crown
        steep = min(steep, 2 - steep)
        if ice_rng.random() < 0.2 + 0.7 * steep:                                # fewer towards the sides, some gaps
            length = (0.04 + ice_rng.random() ** 2.0 * 0.42) * (0.35 + 0.65 * steep) * (1.25 if z_face > 7.5 else 1.0)
            x, y = R_IN * math.cos(th), CY + R_IN * math.sin(th)
            icicle(x, y, z_face + ice_rng.uniform(-0.04, 0.04), length, 0.010 + length * 0.07)
            n_ice += 1
        th += (0.06 + ice_rng.random() * 0.07) / R_IN                           # every 6-13 cm along the arch
for side in (-1, 1):                                                            # under the imposts' front lips
    for k in range(5):
        x = side * (PIER_IN - 0.03 + ice_rng.uniform(-0.01, 0.01))
        z = PIER_Z0 - 0.03 + (EDGE - PIER_Z0 + 0.06) * (k + 0.5) / 5
        length = 0.03 + ice_rng.random() ** 2 * 0.12
        icicle(x, PIER_TOP, z, length, 0.008 + length * 0.07)
        n_ice += 1
me = bpy.data.meshes.new("Stonework_Icicles"); ice_bm.to_mesh(me); ice_bm.free()
ice_obj = bpy.data.objects.new("Stonework_Icicles", me); scene.collection.objects.link(ice_obj)
print(f"[stonework] icicles: {n_ice}")


def mat(name, col, rough):
    m = bpy.data.materials.new(name); p = m.node_tree.nodes["Principled BSDF"]
    p.inputs["Base Color"].default_value = (*col, 1); p.inputs["Roughness"].default_value = rough
    return m


stonework.data.materials.append(mat("Stone", (0.26, 0.24, 0.24), 0.6))
snow_obj.data.materials.append(mat("Snow", (0.88, 0.88, 0.95), 0.7))
ice_obj.data.materials.append(mat("Ice", (0.88, 0.93, 1.0), 0.45))
for o in (stonework, snow_obj, ice_obj):
    tris = sum(len(p.vertices) - 2 for p in o.data.polygons)
    print(f"[stonework] {o.name}: {tris} triangles")

os.makedirs(os.path.dirname(a.blend), exist_ok=True)
bpy.ops.wm.save_as_mainfile(filepath=a.blend)
bpy.ops.object.select_all(action="DESELECT")
stonework.select_set(True); snow_obj.select_set(True); ice_obj.select_set(True)
bpy.context.view_layer.objects.active = stonework
bpy.ops.export_scene.fbx(
    filepath=a.out, use_selection=True, object_types={"MESH"},
    apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
    axis_forward="-Z", axis_up="Y", use_mesh_modifiers=True, mesh_smooth_type="OFF",
    use_triangles=True, add_leaf_bones=False, bake_anim=False, path_mode="STRIP")
print("[stonework] exported", a.out)

if a.no_render:
    sys.exit(0)

# ---------------------------------------------------------------- previews: recording frame and looking up
def blk(c, s, m):
    bpy.ops.mesh.primitive_cube_add(location=U(*c)); o = bpy.context.object
    o.scale = (s[0] / 2, s[2] / 2, s[1] / 2); o.data.materials.append(m)


wall_m = mat("WallPrev", (0.2, 0.19, 0.19), 0.6)
DRIFTS = os.path.join(REPO, "PianoMR", "Assets", "PianoMR", "Models", "Snowdrifts.fbx")
if os.path.exists(DRIFTS):                              # the drifts in front of the base (snow.py)
    bpy.ops.import_scene.fbx(filepath=DRIFTS, axis_forward="-Z", axis_up="Y")
    for o in list(bpy.context.selected_objects):
        if o.name.startswith("SnowOverlay"):                # see-through layers: not shown in this preview
            bpy.data.objects.remove(o); continue
        o.data.materials.clear(); o.data.materials.append(snow_obj.data.materials[0])
blk((0, -0.15, 2.1), (7.8, 0.3, 11.8), mat("FloorPrev", (0.12, 0.11, 0.12), 0.3))
blk((-3.5, 3.5, 2.5), (0.8, 7, 12.6), wall_m); blk((3.5, 3.5, 2.5), (0.8, 7, 12.6), wall_m)
blk((0, 7.2, 2.5), (7.8, 0.4, 12.6), wall_m)
w = bpy.data.worlds.new("W"); scene.world = w
SKY = os.path.join(ENV, "Sky", "Sky_BellsOfMoscow.png")
if os.path.exists(SKY):
    env = w.node_tree.nodes.new("ShaderNodeTexEnvironment"); env.image = bpy.data.images.load(SKY)
    w.node_tree.links.new(env.outputs["Color"], w.node_tree.nodes["Background"].inputs["Color"])
    w.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.6
for x in (-2.94, 2.94):
    l = bpy.data.objects.new("Lantern", bpy.data.lights.new("Lantern", "POINT")); scene.collection.objects.link(l)
    l.data.energy = 70; l.data.color = (1.0, 0.64, 0.31); l.data.shadow_soft_size = 0.03; l.location = U(x, 1.32, 5.5)
storm = bpy.data.objects.new("Storm", bpy.data.lights.new("Storm", "SUN")); scene.collection.objects.link(storm)
storm.data.energy = 0.6; storm.data.color = (0.45, 0.42, 0.75); storm.rotation_euler = (math.radians(55), 0, math.radians(180))
engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
scene.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "BLENDER_EEVEE_NEXT"
scene.render.resolution_x = scene.render.resolution_y = 900
scene.view_settings.view_transform = "Standard"
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); scene.collection.objects.link(cam); scene.camera = cam
cam.data.sensor_fit = "VERTICAL"; cam.data.angle = math.radians(80)
cam.location = U(0, 1.2, 0)
os.makedirs(a.previews, exist_ok=True)
for name, pitch in (("stonework_recording", 30), ("stonework_look_up", -15)):
    cam.rotation_euler = (math.radians(90 - pitch), 0, math.pi)       # ahead = Blender -Y
    scene.render.filepath = os.path.join(a.previews, name + ".png")
    bpy.ops.render.render(write_still=True)
    print("[stonework] preview:", scene.render.filepath)
