"""
Builds the virtual piano frame (the "case" around the real keys) for Piano MR and exports it to
Unity as PianoMR/Assets/PianoMR/Models/PianoFrame.fbx. Also renders previews from the player's seat.

Run headless (no need to open Blender):
    "D:/Program Files/Blender Foundation/Blender 5.3/blender.exe" --background --factory-startup \
        --python tools/blender/piano_frame.py -- [--rear-height 0.015] [--no-render]

Measurements are in meters, in keyboard space (see CLAUDE.md): origin = front-left corner of the
lowest key's top surface, X along the keys, Y up, Z away from the player. Sized for a Korg B2
(1312 x 336 x 117 mm): side blocks ~44 mm wide and ~15 mm above the white keys, 130 mm of body
behind the keys, 5 mm in front. The virtual frame is never smaller than the real piano, so your
hands never touch something they can't see.

The frame is one mesh with two materials, in this order (Unity assigns them by index):
    0  lacquer  (the whole case)
    1  felt     (the thin strip where the keys go under the back panel)
"""
import argparse
import math
import os
import sys

import bmesh
import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ap = argparse.ArgumentParser()
ap.add_argument("--rear-height", type=float, default=0.015,
                help="Top of the panel behind the keys, above the white key tops (m). The note bars slide over it.")
ap.add_argument("--cheek-height", type=float, default=0.015, help="Side blocks above the white key tops (m).")
ap.add_argument("--deck-depth", type=float, default=0.45,
                help="Lacquer deck behind the keys (m). The real panel is 0.13; the rest is virtual only.")
ap.add_argument("--floor", type=float, default=-0.74, help="Floor height below the key tops (m), for the legs.")
ap.add_argument("--out", default=os.path.join(REPO, "PianoMR", "Assets", "PianoMR", "Models", "PianoFrame.fbx"))
ap.add_argument("--previews", default=os.path.join(HERE, "previews"))
ap.add_argument("--no-render", action="store_true")
a = ap.parse_args(argv)

# ---------------------------------------------------------------- dimensions (keyboard space)
W = 52 * 0.02352          # 88 keys = 52 white keys
KEY_LEN = 0.150           # white key length (KeyboardLayout.StandardWhiteKeyLength)
GAP = 0.004               # between the outer keys and the side blocks (= passthrough box side margin)
CHEEK_W = 0.045           # side block width (real ~44 mm)
CHEEK_TOP = a.cheek_height
REAR_TOP = a.rear_height
FRONT = 0.008             # case in front of the key fronts (real 5 mm)
SLIP_TOP = -0.014         # key slip below the key fronts (keys go down ~10 mm)
KEYBED = -0.030           # case top under the keys (below the passthrough box, 28 mm)
BOTTOM = -0.100           # underside of the case
DECK_END = KEY_LEN + a.deck_depth
XL, XR = -GAP - CHEEK_W, W + GAP + CHEEK_W


def B(x, y, z):
    """Keyboard space -> Blender preview space (Z up)."""
    return Vector((x, z, y))


# ---------------------------------------------------------------- scene helpers
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene


def material(name, color, roughness, coat=0.0, emission=None):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    p = m.node_tree.nodes.get("Principled BSDF")
    p.inputs["Base Color"].default_value = (*color, 1)
    p.inputs["Roughness"].default_value = roughness
    if coat and "Coat Weight" in p.inputs:
        p.inputs["Coat Weight"].default_value = coat
        p.inputs["Coat Roughness"].default_value = 0.02
    if emission:
        p.inputs["Emission Color"].default_value = (*emission[0], 1)
        p.inputs["Emission Strength"].default_value = emission[1]
    return m


LACQUER = material("PianoLacquer", (0.006, 0.006, 0.007), 0.08, coat=1.0)
FELT = material("PianoFelt", (0.22, 0.015, 0.025), 1.0)


def new_object(name, bm, mat, bevel=0.003, segments=3):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    me.shade_smooth()
    me.materials.append(mat)
    ob = bpy.data.objects.new(name, me)
    scene.collection.objects.link(ob)
    if bevel > 0:
        mod = ob.modifiers.new("Bevel", "BEVEL")
        mod.width = bevel
        mod.segments = segments
        mod.limit_method = "ANGLE"
        mod.angle_limit = math.radians(30)
        mod.harden_normals = True
    return ob


def prism(name, profile, x0, x1, mat, **kw):
    """A side profile [(z, y), ...] in keyboard space, extruded along X from x0 to x1."""
    bm = bmesh.new()
    left = [bm.verts.new(B(x0, y, z)) for z, y in profile]
    right = [bm.verts.new(B(x1, y, z)) for z, y in profile]
    bm.faces.new(left)
    bm.faces.new(list(reversed(right)))
    n = len(profile)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((left[i], left[j], right[j], right[i]))
    return new_object(name, bm, mat, **kw)


def box(name, x0, x1, y0, y1, z0, z1, mat, **kw):
    return prism(name, [(z0, y0), (z1, y0), (z1, y1), (z0, y1)], x0, x1, mat, **kw)


def arc(cz, cy, r, a0, a1, n=8):
    return [(cz + r * math.cos(math.radians(a0 + (a1 - a0) * i / n)),
             cy + r * math.sin(math.radians(a0 + (a1 - a0) * i / n))) for i in range(n + 1)]


def leg(name, cx, cz, top_size, bottom_size, mat):
    bm = bmesh.new()
    vs = []
    for y, s in ((BOTTOM, top_size), (a.floor, bottom_size)):
        h = s / 2
        vs.append([bm.verts.new(B(cx + dx, y, cz + dz)) for dx, dz in ((-h, -h), (h, -h), (h, h), (-h, h))])
    top, bot = vs
    bm.faces.new(top)
    bm.faces.new(list(reversed(bot)))
    for i in range(4):
        j = (i + 1) % 4
        bm.faces.new((top[i], bot[i], bot[j], top[j]))
    return new_object(name, bm, mat, bevel=0.004)


# ---------------------------------------------------------------- the frame
parts = []

# Lacquer deck behind the keys: the real back panel plus a virtual extension, with a rounded back edge.
r_back = 0.015
deck_profile = [(KEY_LEN, BOTTOM), (DECK_END, BOTTOM)] + arc(DECK_END - r_back, REAR_TOP - r_back, r_back, 0, 90) \
    + [(KEY_LEN, REAR_TOP)]
deck = prism("Deck", deck_profile, XL, XR, LACQUER)
parts.append(deck)

# Side blocks with a rounded front top, like a grand piano's cheeks.
r_cheek = 0.02
cheek_profile = [(-FRONT, BOTTOM), (KEY_LEN, BOTTOM), (KEY_LEN, CHEEK_TOP)] \
    + arc(-FRONT + r_cheek, CHEEK_TOP - r_cheek, r_cheek, 90, 180)
parts.append(prism("Cheek L", cheek_profile, XL, XL + CHEEK_W, LACQUER))
parts.append(prism("Cheek R", cheek_profile, XR - CHEEK_W, XR, LACQUER))

# Key bed and key slip between the cheeks (under and in front of the keys).
body_profile = [(-FRONT, BOTTOM), (KEY_LEN, BOTTOM), (KEY_LEN, KEYBED), (0.0, KEYBED), (0.0, SLIP_TOP),
                (-FRONT, SLIP_TOP)]
parts.append(prism("Key Bed", body_profile, -GAP, W + GAP, LACQUER))

# Felt strip where the keys disappear under the back panel.
parts.append(box("Felt", 0.0, W, 0.0005, 0.0055, KEY_LEN - 0.0015, KEY_LEN, FELT, bevel=0.0))

# Four slim tapered legs.
for side, cx in (("L", XL + CHEEK_W / 2), ("R", XR - CHEEK_W / 2)):
    for end, cz in (("Front", 0.05), ("Back", DECK_END - 0.06)):
        parts.append(leg(f"Leg {side} {end}", cx, cz, CHEEK_W, 0.032, LACQUER))

# ---------------------------------------------------------------- preview set (not exported)
preview = []
if not a.no_render:
    white = material("Preview White Key", (0.85, 0.85, 0.83), 0.35)
    black = material("Preview Black Key", (0.02, 0.02, 0.02), 0.3)
    floor = material("Preview Floor", (0.10, 0.11, 0.14), 0.2)
    moon = material("Preview Moon", (1, 1, 1), 1, emission=((0.85, 0.9, 1.0), 25.0))
    ww = W / 52
    letters = "ABCDEFG"
    for i in range(52):
        preview.append(box(f"White {i}", i * ww + 0.0005, (i + 1) * ww - 0.0005, -0.02, 0.0, 0.0, KEY_LEN, white,
                           bevel=0.001, segments=1))
        if letters[i % 7] in "ACDFG" and i < 51:
            cx = (i + 1) * ww
            preview.append(box(f"Black {i}", cx - 0.0068, cx + 0.0068, 0.0, 0.012, KEY_LEN - 0.095, KEY_LEN, black,
                               bevel=0.0015, segments=2))
    preview.append(box("Floor", -3, 4.5, a.floor - 0.02, a.floor, -3, 6, floor, bevel=0))
    bpy.ops.mesh.primitive_uv_sphere_add(radius=1.2, location=B(W / 2, 9.0, 18.0))
    bpy.context.object.data.materials.append(moon)
    preview.append(bpy.context.object)

    world = bpy.data.worlds.new("Night")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.012, 0.018, 0.055, 1)
    scene.world = world

    sun = bpy.data.objects.new("Moonlight", bpy.data.lights.new("Moonlight", "SUN"))
    sun.data.energy = 1.6
    sun.data.color = (0.62, 0.72, 1.0)
    sun.data.angle = math.radians(1.5)
    sun.rotation_euler = (math.radians(-62), 0, math.radians(8))  # from the moon, towards the player
    lantern = bpy.data.objects.new("Lantern", bpy.data.lights.new("Lantern", "POINT"))
    lantern.data.energy = 12
    lantern.data.color = (1.0, 0.62, 0.3)
    lantern.location = B(-0.45, 0.30, 0.35)
    for ob in (sun, lantern):
        scene.collection.objects.link(ob)

    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    scene.render.engine = next(e for e in ("BLENDER_EEVEE", "BLENDER_EEVEE_NEXT", "CYCLES") if e in engines)
    if scene.render.engine == "CYCLES":
        scene.cycles.samples = 64
    else:
        scene.eevee.taa_render_samples = 48
    scene.render.resolution_x = scene.render.resolution_y = 1200
    os.makedirs(a.previews, exist_ok=True)

    def shoot(name, eye, target, lens):
        cam = bpy.data.objects.new(name, bpy.data.cameras.new(name))
        cam.data.lens = lens
        cam.data.clip_start = 0.01
        scene.collection.objects.link(cam)
        cam.location = eye
        cam.rotation_euler = (target - eye).to_track_quat("-Z", "Y").to_euler()
        scene.camera = cam
        scene.render.filepath = os.path.join(a.previews, name + ".png")
        bpy.ops.render.render(write_still=True)
        print("[piano_frame] preview:", scene.render.filepath)

    # Seated eye about 46 cm above and 33 cm in front of the key fronts.
    shoot("piano_frame_seat", B(W / 2, 0.46, -0.33), B(W / 2, -0.06, 0.42), 18)
    shoot("piano_frame_side", B(-0.75, 0.40, -0.70), B(W * 0.35, -0.20, 0.25), 26)

# ---------------------------------------------------------------- export
bpy.ops.object.select_all(action="DESELECT")
for ob in parts:
    ob.select_set(True)
bpy.context.view_layer.objects.active = deck  # lacquer becomes material 0, felt 1
bpy.ops.object.convert(target="MESH")         # applies the bevels
bpy.ops.object.join()
frame = bpy.context.view_layer.objects.active
frame.name = frame.data.name = "PianoFrame"

# Unity's FBX import turns Blender (x, y, z) into (-x, z, -y); turning the mesh half round about Z
# first makes Unity's axes come out as keyboard space.
frame.rotation_euler = (0, 0, math.pi)
bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)

os.makedirs(os.path.dirname(a.out), exist_ok=True)
bpy.ops.export_scene.fbx(
    filepath=a.out, use_selection=True, object_types={"MESH"},
    apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
    axis_forward="-Z", axis_up="Y", use_mesh_modifiers=True, mesh_smooth_type="OFF",
    use_triangles=True, add_leaf_bones=False, bake_anim=False, path_mode="STRIP")
tris = sum(len(p.vertices) - 2 for p in frame.data.polygons)
print(f"[piano_frame] exported {a.out} ({tris} triangles, materials: {[m.name for m in frame.data.materials]})")
