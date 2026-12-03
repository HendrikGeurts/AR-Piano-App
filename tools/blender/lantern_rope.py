"""
Builds the wall lantern and the bell rope for the Bells of Moscow scene and exports them to Unity as
PianoMR/Assets/PianoMR/Models/Lantern.fbx and BellRope.fbx; saves an editable LanternRope.blend and renders previews.

Run headless (no need to open Blender):
    "D:/Program Files/Blender Foundation/Blender 5.3/blender.exe" --background --factory-startup \
        --python tools/blender/lantern_rope.py -- [--rope-length 3.725] [--no-render]

Lantern: an old hurricane oil lantern (tank, glass globe with wire guards, side tubes, vented cap, bail handle)
hanging from a wrought-iron wall bracket. Origin = where the bracket's arm meets the wall; the arm points along
Blender -X, which is Unity +X, so the left-wall lantern needs no rotation and the right one is turned 180 deg about Y.
The lantern hangs 0.1-0.55 m below the origin, 0.38 m out from the wall. Three objects, by material:
    Lantern        iron (bracket, frame, tank, cap)
    Lantern_Glass  the globe (glowing warm glass in Unity)
    Lantern_Flame  the flame (bright)

Rope: a thick three-strand hemp rope with a knot and a frayed tassel at the bottom. Origin = the bottom tip,
the rope goes straight up (+Z, Unity +Y) for --rope-length meters. One object, material "Rope". Its UVs run along
each strand (u round it, v along it, one tile = 10 cm), so the tileable hemp texture set written to
Environments/BellsOfMoscow/Textures/Rope/ (Rope_BaseColor, _Normal, _MetSmooth, _AO) follows the twisted yarns:
yarns lying at the twist angle, fibre streaks, grime, a few frost crystals.
"""
import argparse
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
MODELS = os.path.join(REPO, "PianoMR", "Assets", "PianoMR", "Models")
ROPE_TEX = os.path.join(REPO, "PianoMR", "Assets", "PianoMR", "Environments", "BellsOfMoscow", "Textures", "Rope")

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ap = argparse.ArgumentParser()
ap.add_argument("--rope-length", type=float, default=3.725, help="Bottom tip to the top end (m); the default reaches "
                "from 0.4 m up to the bottom of the bell beam at 4.125 m.")
ap.add_argument("--rope-lay", type=float, default=0.20, help="Length of one full twist of the strands (m).")
ap.add_argument("--blend", default="D:/PianoMR Assets/BellTower/LanternRope.blend")
ap.add_argument("--previews", default=os.path.join(HERE, "previews"))
ap.add_argument("--no-render", action="store_true")
a = ap.parse_args(argv)

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene


def material(name, color, metallic=0.0, rough=0.5, emit=None, strength=0.0):
    m = bpy.data.materials.new(name)
    p = m.node_tree.nodes["Principled BSDF"]
    p.inputs["Base Color"].default_value = (*color, 1)
    p.inputs["Metallic"].default_value = metallic
    p.inputs["Roughness"].default_value = rough
    if emit:
        p.inputs["Emission Color"].default_value = (*emit, 1)
        p.inputs["Emission Strength"].default_value = strength
    return m


IRON = material("Iron", (0.04, 0.04, 0.045), 0.8, 0.55)
GLASS = material("Glass", (1.0, 0.62, 0.28), 0.0, 0.2, emit=(1.0, 0.60, 0.25), strength=3.0)
FLAME = material("Flame", (1.0, 0.85, 0.55), 0.0, 0.5, emit=(1.0, 0.80, 0.45), strength=25.0)
ROPE = material("Rope", (0.42, 0.31, 0.17), 0.0, 0.9)


def activate(objs, active=None):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = active or objs[0]


def join(objs, name):
    activate(objs, objs[0])
    bpy.ops.object.join()
    o = bpy.context.object
    o.name = o.data.name = name
    return o


def spin(name, profile, steps=24):
    """Profile [(radius, z)] spun round Z (points on the axis close it)."""
    me = bpy.data.meshes.new(name)
    me.from_pydata([(r, 0.0, z) for r, z in profile], [(i, i + 1) for i in range(len(profile) - 1)], [])
    o = bpy.data.objects.new(name, me); scene.collection.objects.link(o)
    s = o.modifiers.new("Screw", "SCREW"); s.axis = "Z"; s.steps = s.render_steps = steps
    s.use_merge_vertices = True; s.merge_threshold = 0.0005
    activate([o]); bpy.ops.object.modifier_apply(modifier="Screw")
    return o


def bar(p0, p1, r, sides=8):
    """Round bar from p0 to p1."""
    p0, p1 = Vector(p0), Vector(p1)
    d = p1 - p0
    bpy.ops.mesh.primitive_cylinder_add(vertices=sides, radius=r, depth=d.length, location=(p0 + p1) / 2)
    o = bpy.context.object
    o.rotation_mode = "QUATERNION"; o.rotation_quaternion = d.to_track_quat("Z", "Y")
    return o


def box(center, size):
    bpy.ops.mesh.primitive_cube_add(location=center); o = bpy.context.object
    o.scale = (size[0] / 2, size[1] / 2, size[2] / 2)
    return o


def tube(bm, path, radii, sides=6, uvl=None):
    """Adds a tube along path (list of Vectors) to bm; radii = one radius per point. With a UV layer, u runs round
    the tube and v along it (one tile per circumference, so the texture keeps its proportions)."""
    vs = [0.0]
    for i in range(1, len(path)):
        vs.append(vs[-1] + (path[i] - path[i - 1]).length / (2 * math.pi * max(radii[i], 1e-4)))
    rings = []
    for i, c in enumerate(path):
        t = (path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]).normalized()
        u = t.cross(Vector((0, 0, 1)) if abs(t.z) < 0.9 else Vector((1, 0, 0))).normalized()
        v = t.cross(u)
        rings.append([bm.verts.new(c + radii[i] * (math.cos(2 * math.pi * k / sides) * u +
                                                    math.sin(2 * math.pi * k / sides) * v)) for k in range(sides)])
    for i in range(len(rings) - 1):
        for k in range(sides):
            f = bm.faces.new((rings[i][k], rings[i][(k + 1) % sides], rings[i + 1][(k + 1) % sides], rings[i + 1][k]))
            if uvl is not None:
                for loop, uv in zip(f.loops, ((k / sides, vs[i]), ((k + 1) / sides, vs[i]),
                                              ((k + 1) / sides, vs[i + 1]), (k / sides, vs[i + 1]))):
                    loop[uvl].uv = uv
    return rings


def finish(o, mat, sharp=35, unwrap=True):
    activate([o]); bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    o.data.materials.clear(); o.data.materials.append(mat)
    bm = bmesh.new(); bm.from_mesh(o.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0002)
    bm.to_mesh(o.data); bm.free()
    bpy.ops.object.shade_smooth_by_angle(angle=math.radians(sharp))
    if unwrap:
        bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.02)
        bpy.ops.object.mode_set(mode="OBJECT")
    return o


# ================================================================ lantern
LX = -0.38  # lantern axis, out from the wall (Blender -X = Unity +X)
parts = []
parts.append(box((-0.008, 0, -0.11), (0.016, 0.10, 0.34)))                    # wall plate
parts.append(bar((0, 0, 0), (LX - 0.04, 0, 0), 0.014, 8))                      # arm
parts.append(bar((-0.004, 0, -0.24), (-0.24, 0, -0.012), 0.010, 8))            # diagonal brace
bpy.ops.mesh.primitive_torus_add(major_radius=0.035, minor_radius=0.008, major_segments=16, minor_segments=6,
                                 location=(LX - 0.075, 0, -0.035), rotation=(math.pi / 2, 0, 0))
parts.append(bpy.context.object)                                              # scroll at the arm's tip
bpy.ops.mesh.primitive_torus_add(major_radius=0.022, minor_radius=0.006, major_segments=12, minor_segments=6,
                                 location=(LX, 0, -0.026), rotation=(0, math.pi / 2, 0))
parts.append(bpy.context.object)                                              # hook

# bail handle: upper half of a ring through the hook
bpy.ops.mesh.primitive_torus_add(major_radius=0.115, minor_radius=0.006, major_segments=24, minor_segments=6,
                                 location=(LX, 0, -0.155), rotation=(math.pi / 2, 0, 0))
bail = bpy.context.object
activate([bail]); bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
bm = bmesh.new(); bm.from_mesh(bail.data)
bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < -0.16], context="VERTS")
bm.to_mesh(bail.data); bm.free()
parts.append(bail)

cap = spin("Cap", [(0.0, -0.105), (0.035, -0.105), (0.035, -0.13), (0.062, -0.14), (0.105, -0.19),
                   (0.112, -0.205), (0.0, -0.205)], 24)                       # vented cap
cap.location.x = LX; parts.append(cap)
tank = spin("Tank", [(0.0, -0.43), (0.07, -0.43), (0.074, -0.445), (0.112, -0.465), (0.122, -0.50),
                     (0.116, -0.535), (0.09, -0.548), (0.0, -0.548)], 24)       # fuel tank and burner
tank.location.x = LX; parts.append(tank)
for s in (-1, 1):                                                             # the two side tubes
    parts.append(bar((LX + 0.125 * s, 0, -0.50), (LX + 0.125 * s, 0, -0.195), 0.009, 8))
    parts.append(bar((LX + 0.125 * s, 0, -0.195), (LX + 0.095 * s, 0, -0.17), 0.009, 8))
for k in range(4):                                                            # wire guards round the globe
    ang = math.radians(45 + 90 * k)
    x, y = LX + 0.112 * math.cos(ang), 0.112 * math.sin(ang)
    parts.append(bar((x, y, -0.43), (x, y, -0.205), 0.0035, 6))
bpy.ops.mesh.primitive_torus_add(major_radius=0.112, minor_radius=0.004, major_segments=24, minor_segments=4,
                                 location=(LX, 0, -0.32))
parts.append(bpy.context.object)                                              # guard ring
lantern = finish(join(parts, "Lantern"), IRON)

glass = spin("Lantern_Glass", [(0.062, -0.205), (0.085, -0.24), (0.102, -0.29), (0.103, -0.33),
                               (0.092, -0.39), (0.072, -0.43)], 24)
glass.location.x = LX
glass = finish(glass, GLASS, sharp=80)
bpy.ops.mesh.primitive_uv_sphere_add(segments=10, ring_count=8, radius=0.016, location=(LX, 0, -0.375))
flame = bpy.context.object; flame.scale = (1, 1, 2.2)
flame = finish(flame, FLAME, sharp=80); flame.name = flame.data.name = "Lantern_Flame"

# ================================================================ rope
L, LAY = a.rope_length, a.rope_lay
STRAND_R, LAY_R, SIDES = 0.016, 0.017, 8
z0 = 0.15                                   # strands start inside the knot
bm = bmesh.new(); suv = bm.loops.layers.uv.new("UVMap")
segs = max(8, int((L - z0) * 30))
STRAND_V = math.sqrt(1 + (2 * math.pi * LAY_R / LAY) ** 2) / (2 * math.pi * STRAND_R)  # tiles per meter of rope
for strand in range(3):
    phase = strand * 2 * math.pi / 3
    rings = []
    for i in range(segs + 1):
        z = z0 + (L - z0) * i / segs
        t = 2 * math.pi * z / LAY + phase
        c = Vector((LAY_R * math.cos(t), LAY_R * math.sin(t), z))
        out = Vector((math.cos(t), math.sin(t), 0))
        side = Vector((-math.sin(t), math.cos(t), 0))
        rings.append([bm.verts.new(c + STRAND_R * (math.cos(2 * math.pi * k / SIDES) * out +
                                                   math.sin(2 * math.pi * k / SIDES) * side))
                      for k in range(SIDES)])
    for i in range(segs):
        v0, v1 = (z0 + (L - z0) * i / segs) * STRAND_V, (z0 + (L - z0) * (i + 1) / segs) * STRAND_V
        v0, v1 = v0 + strand * 0.37, v1 + strand * 0.37                       # the strands don't repeat in step
        for k in range(SIDES):
            f = bm.faces.new((rings[i][k], rings[i][(k + 1) % SIDES], rings[i + 1][(k + 1) % SIDES], rings[i + 1][k]))
            for loop, uv in zip(f.loops, ((k / SIDES, v0), ((k + 1) / SIDES, v0), ((k + 1) / SIDES, v1), (k / SIDES, v1))):
                loop[suv].uv = uv
me = bpy.data.meshes.new("BellRope"); bm.normal_update(); bm.to_mesh(me); bm.free()
strands = bpy.data.objects.new("BellRope", me); scene.collection.objects.link(strands)
# the knot: rope wrapped round itself in a fat, slightly lumpy coil
import random
random.seed(7)
kb = bmesh.new(); kuv = kb.loops.layers.uv.new("UVMap")
turns, kz0, kz1 = 3.5, 0.17, 0.30
pts = []
for i in range(int(turns * 16) + 1):
    f = i / (turns * 16)
    ang = 2 * math.pi * turns * f
    rr = 0.040 + 0.010 * math.sin(math.pi * f)          # fatter in the middle
    pts.append(Vector((rr * math.cos(ang), rr * math.sin(ang), kz0 + (kz1 - kz0) * f)))
tube(kb, pts, [0.022] * len(pts), 8, kuv)
# the frayed tassel: loose fibres splaying out below the knot
for i in range(18):
    ang = 2 * math.pi * i / 18 + random.uniform(-0.15, 0.15)
    top = Vector((0.022 * math.cos(ang), 0.022 * math.sin(ang), 0.19))
    spread = random.uniform(0.045, 0.07)
    bot = Vector((spread * math.cos(ang), spread * math.sin(ang), random.uniform(0.0, 0.03)))
    mid = top.lerp(bot, 0.5) + Vector((0, 0, -0.01))
    tube(kb, [top, mid, bot], [0.0075, 0.006, 0.0035], 5, kuv)
kme = bpy.data.meshes.new("Knot"); kb.normal_update(); kb.to_mesh(kme); kb.free()
knot = bpy.data.objects.new("Knot", kme); scene.collection.objects.link(knot)
rparts = [strands, knot]
rope = join(rparts, "BellRope")
bm = bmesh.new(); bm.from_mesh(rope.data); bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.to_mesh(rope.data); bm.free()
rope = finish(rope, ROPE, sharp=75, unwrap=False)

# ---------------------------------------------------------------- hemp texture (tileable, one tile = 10 x 10 cm)
N = 512
rng = np.random.default_rng(11)


def fibre_noise(beta, angle, stretch):
    """Periodic noise, 0..1, whose features are `stretch` times longer along `angle` (radians from u)."""
    fu = np.fft.fftfreq(N)[None, :]; fv = np.fft.fftfreq(N)[:, None]
    along = fu * math.cos(angle) + fv * math.sin(angle)
    across = -fu * math.sin(angle) + fv * math.cos(angle)
    f = np.sqrt((along * stretch) ** 2 + across ** 2); f[0, 0] = 1
    amp = f ** (-beta); amp[0, 0] = 0
    out = np.real(np.fft.ifft2(amp * np.exp(1j * rng.uniform(0, 2 * np.pi, (N, N)))))
    return (out - out.min()) / (out.max() - out.min())


# The yarns in a strand lie about 27 degrees off the strand's length: ridges with wave vector (8, -4) per tile, so
# 8 yarns round the strand; the fibres run along them.
U, V = np.meshgrid((np.arange(N) + 0.5) / N, (np.arange(N) + 0.5) / N)
ANG = math.atan2(8, 4)                                          # fibre direction (4, 8) in uv, from the u axis
wobble = fibre_noise(2.2, ANG, 3.0)
ridge = 0.5 + 0.5 * np.cos(2 * np.pi * (8 * U - 4 * V) + 2.2 * (wobble - 0.5))
yarn = ridge ** 0.55                                            # round yarn tops, narrow grooves between them
fibres = fibre_noise(1.0, ANG, 14.0)                            # fine fibre streaks
fuzz = fibre_noise(0.6, ANG, 3.0)
grime = fibre_noise(2.4, ANG, 1.5)
height = 0.70 * yarn + 0.24 * fibres + 0.06 * fuzz

light = np.array([0.74, 0.62, 0.44]); dark = np.array([0.29, 0.21, 0.13])   # sRGB: weathered hemp
t = np.clip(0.25 + 0.55 * yarn + 0.45 * (fibres - 0.5), 0, 1)[..., None]
col = dark * (1 - t) + light * t
col *= (1 - 0.30 * np.clip((grime - 0.45) * 2.2, 0, 1))[..., None]          # handled and weathered patches
frost = (fuzz > np.quantile(fuzz, 0.975)) & (yarn > 0.75)                   # a few frost crystals on the yarn tops
col = np.where(frost[..., None], col * 0.35 + np.array([0.86, 0.89, 0.96]) * 0.65, col)
ao = 0.45 + 0.55 * np.clip(yarn, 0, 1) ** 0.7
col *= (0.85 + 0.15 * ao)[..., None]                                        # a little groove darkness in the colour too

texel = 0.1 / N
hm = height * 0.004                                                         # 4 mm from groove to yarn top
du = (np.roll(hm, -1, 1) - np.roll(hm, 1, 1)) / (2 * texel)
dv = (np.roll(hm, -1, 0) - np.roll(hm, 1, 0)) / (2 * texel)
ln = np.sqrt(du ** 2 + dv ** 2 + 1)
normal = np.stack([-du / ln * 0.5 + 0.5, -dv / ln * 0.5 + 0.5, 1 / ln * 0.5 + 0.5, np.ones_like(hm)], -1)
smooth = np.where(frost, 0.6, 0.06 + 0.10 * fibres)


def save_tex(name, px):
    im = bpy.data.images.new(name, N, N, alpha=True)
    im.colorspace_settings.name = "Non-Color"                                # values are written exactly as given
    im.pixels.foreach_set(np.ascontiguousarray(px, dtype=np.float32).ravel())
    im.filepath_raw = os.path.join(ROPE_TEX, name + ".png"); im.file_format = "PNG"; im.save()
    print("[lantern_rope] texture", name)
    return im


os.makedirs(ROPE_TEX, exist_ok=True)
one = np.ones((N, N, 1))
rope_bc = save_tex("Rope_BaseColor", np.concatenate([np.clip(col, 0, 1), one], -1))
rope_n = save_tex("Rope_Normal", normal)
rope_ms = save_tex("Rope_MetSmooth", np.concatenate([np.zeros((N, N, 3)), smooth[..., None]], -1))
rope_ao = save_tex("Rope_AO", np.concatenate([np.repeat(ao[..., None], 3, -1), one], -1))

# the preview material uses the same maps
nt = ROPE.node_tree; pb = nt.nodes["Principled BSDF"]
def tex_node(img, srgb):
    img.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
    n = nt.nodes.new("ShaderNodeTexImage"); n.image = img; return n
bc_n = tex_node(rope_bc, True); ao_n = tex_node(rope_ao, False)
mix = nt.nodes.new("ShaderNodeMix"); mix.data_type = "RGBA"; mix.blend_type = "MULTIPLY"
mix.inputs["Factor"].default_value = 1.0
nt.links.new(bc_n.outputs["Color"], mix.inputs[6]); nt.links.new(ao_n.outputs["Color"], mix.inputs[7])
nt.links.new(bc_n.outputs["Color"], pb.inputs["Base Color"])  # (Unity uses the AO map for ambient light only)
nmap = nt.nodes.new("ShaderNodeNormalMap"); nt.links.new(tex_node(rope_n, False).outputs["Color"], nmap.inputs["Color"])
nt.links.new(nmap.outputs["Normal"], pb.inputs["Normal"])
pb.inputs["Roughness"].default_value = 0.88

for o in (lantern, glass, flame, rope):
    o.data.update()
def tris(objs): return sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objs)
print(f"[lantern_rope] triangles: lantern {tris([lantern, glass, flame])}, rope {tris([rope])}")

os.makedirs(os.path.dirname(a.blend), exist_ok=True)
bpy.ops.wm.save_as_mainfile(filepath=a.blend)
print("[lantern_rope] saved", a.blend)


def export(objs, name):
    activate(objs)
    path = os.path.join(MODELS, name)
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH"},
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
        axis_forward="-Z", axis_up="Y", use_mesh_modifiers=True, mesh_smooth_type="OFF",
        use_triangles=True, add_leaf_bones=False, bake_anim=False, path_mode="STRIP")
    print("[lantern_rope] exported", path)


export([lantern, glass, flame], "Lantern_Simple.fbx")  # Lantern.fbx is now the Sketchfab lantern (lantern_import.py)
export([rope], "BellRope.fbx")

if a.no_render:
    sys.exit(0)

# ---------------------------------------------------------------- previews (close-ups, not saved)
world = bpy.data.worlds.new("W"); scene.world = world
world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.05, 0.045, 0.09, 1)
bpy.ops.mesh.primitive_cube_add(location=(0.1, 0, 0)); wall = bpy.context.object
wall.scale = (0.1, 1.5, 1.5); wall.data.materials.append(material("Stone", (0.2, 0.19, 0.2), 0, 0.8))
rope.location = (LX + 0.25, -0.5, -1.35)
lamp = bpy.data.objects.new("Glow", bpy.data.lights.new("Glow", "POINT")); scene.collection.objects.link(lamp)
lamp.data.energy = 15; lamp.data.color = (1.0, 0.65, 0.3); lamp.data.shadow_soft_size = 0.05
lamp.location = (LX, 0, -0.36)
fill = bpy.data.objects.new("Storm", bpy.data.lights.new("Storm", "SUN")); scene.collection.objects.link(fill)
fill.data.energy = 0.6; fill.data.color = (0.55, 0.5, 0.9); fill.rotation_euler = (math.radians(60), 0, math.radians(-40))

engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
scene.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "BLENDER_EEVEE_NEXT"
scene.render.resolution_x = scene.render.resolution_y = 900
scene.view_settings.view_transform = "Standard"
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); scene.collection.objects.link(cam); scene.camera = cam
os.makedirs(a.previews, exist_ok=True)


def shoot(name, loc, look, lens):
    cam.location = loc
    cam.rotation_euler = (Vector(look) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
    cam.data.lens = lens
    scene.render.filepath = os.path.join(a.previews, name + ".png")
    bpy.ops.render.render(write_still=True)
    print("[lantern_rope] preview:", scene.render.filepath)


shoot("lantern_closeup", (LX - 0.9, -1.4, -0.1), (LX, 0, -0.3), 50)
shoot("rope_knot_closeup", (LX + 0.25 - 0.3, -1.3, -1.0), (LX + 0.25, -0.5, -1.1), 50)
shoot("rope_strands_closeup", (LX + 0.25 - 0.15, -0.95, 0.1), (LX + 0.25, -0.5, 0.0), 60)
