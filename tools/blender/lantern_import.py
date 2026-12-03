"""
Turns the downloaded Sketchfab lantern (CC BY 4.0, see Environments/BellsOfMoscow/DESIGN.md for the credit) into the
wall lantern for the Bells of Moscow scene: PianoMR/Assets/PianoMR/Models/Lantern.fbx plus Unity-ready textures in
Environments/BellsOfMoscow/Textures/Lantern/. Also renders a preview.

Run headless:
    "D:/Program Files/Blender Foundation/Blender 5.3/blender.exe" --background --factory-startup \
        --python tools/blender/lantern_import.py -- [--glb <path>] [--scale 0.8] [--no-render]

The source model is in centimetres: a candle lantern hanging from a scrolled iron bracket on a wooden post (the
post is on the source's +Y side). This script drops the post (and the second, inner set of glass panes), mounts the
bracket on a wall instead, and puts the origin where the bracket's top meets the wall, with the lantern pointing
along Blender -X (Unity +X): the same origin and direction as the simple lantern it replaces, so the scene's
placements stay valid (left wall: no rotation; right wall: 180 deg about Y).

Four objects, one Unity material each:
    Lantern         bracket, frame, cap, ring, wick   (metal: base, normal, metallic/smoothness, AO)
    Lantern_Candle  the candle                         (+ emission: the glow at its top)
    Lantern_Glass   the glass panes                    (transparent)
    Lantern_Flame   the flame                          (additive glow)

Texture conversion from glTF to URP: glTF packs occlusion/roughness/metallic as R/G/B; URP wants metallic in R and
smoothness (= 1 - roughness) in A of one map, and occlusion in its own map.
"""
import argparse
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
ENV = os.path.join(REPO, "PianoMR", "Assets", "PianoMR", "Environments", "BellsOfMoscow")

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ap = argparse.ArgumentParser()
ap.add_argument("--glb", default="D:/PianoMR Assets/BellTower/lantern_sketchfab/lantern.glb")
ap.add_argument("--scale", type=float, default=0.8, help="Size relative to the source (0.8: 0.56 m from bracket top "
                "to lantern bottom, like the simple lantern).")
ap.add_argument("--tex", type=int, default=1024, help="Texture size for Unity.")
ap.add_argument("--out", default=os.path.join(REPO, "PianoMR", "Assets", "PianoMR", "Models", "Lantern.fbx"))
ap.add_argument("--textures", default=os.path.join(ENV, "Textures", "Lantern"))
ap.add_argument("--blend", default="D:/PianoMR Assets/BellTower/Lantern_Sketchfab.blend")
ap.add_argument("--previews", default=os.path.join(HERE, "previews"))
ap.add_argument("--no-render", action="store_true")
a = ap.parse_args(argv)

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
bpy.ops.import_scene.gltf(filepath=a.glb)
bpy.context.view_layer.update()

# ---------------------------------------------------------------- sort the meshes into the four parts
GROUPS = {"Lantern": ("bleak_metal", "metal", "bronza", "fitil_nit"), "Lantern_Candle": ("svecha",),
          "Lantern_Glass": ("steklo",), "Lantern_Flame": ("ogon",)}
parts = {k: [] for k in GROUPS}
for o in list(scene.objects):
    if o.type != "MESH":
        continue
    mat = o.data.materials[0].name if o.data.materials else ""
    if mat == "wood" or o.name.startswith("polySurface"):   # the post; the inner duplicate glass panes
        bpy.data.objects.remove(o)
        continue
    for k, mats in GROUPS.items():
        if mat in mats:
            parts[k].append(o)

# source (cm): wall plane y = 17.42, bracket top z = 184.71  ->  origin; -Y (away from the post) -> -X; cm -> m
WALL_Y, TOP_Z = 17.42, 184.71
M = Matrix.Scale(0.01 * a.scale, 4) @ Matrix.Rotation(math.radians(-90), 4, "Z") @ \
    Matrix.Translation((0, -WALL_Y, -TOP_Z))

objs = {}
for name, src in parts.items():
    for o in src:
        o.data = o.data.copy()
        o.data.transform(M @ o.matrix_world)
        o.parent = None
        o.matrix_world = Matrix.Identity(4)
    bpy.ops.object.select_all(action="DESELECT")
    for o in src:
        o.select_set(True)
    bpy.context.view_layer.objects.active = src[0]
    if len(src) > 1:
        bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    o.name = o.data.name = name
    keep = o.data.materials[0]
    o.data.materials.clear(); o.data.materials.append(keep)
    for p in o.data.polygons:
        p.material_index = 0
    objs[name] = o
for o in list(scene.objects):
    if o.type == "EMPTY":
        bpy.data.objects.remove(o)

for name, o in objs.items():
    mn = [min((o.matrix_world @ v.co)[i] for v in o.data.vertices) for i in range(3)]
    mx = [max((o.matrix_world @ v.co)[i] for v in o.data.vertices) for i in range(3)]
    tris = sum(len(p.vertices) - 2 for p in o.data.polygons)
    print(f"[lantern_import] {name:15s} tris {tris:5d}  min {tuple(round(x, 3) for x in mn)}  max {tuple(round(x, 3) for x in mx)}")
fl = objs["Lantern_Flame"].data.vertices
c = sum((v.co for v in fl), Vector()) / len(fl)
print(f"[lantern_import] flame centre (Blender) {tuple(round(x, 3) for x in c)} -> Unity local "
      f"({-c.x:.3f}, {c.z:.3f}, {-c.y:.3f})")

os.makedirs(os.path.dirname(a.blend), exist_ok=True)
bpy.ops.wm.save_as_mainfile(filepath=a.blend)

bpy.ops.object.select_all(action="DESELECT")
for o in objs.values():
    o.select_set(True)
bpy.ops.export_scene.fbx(
    filepath=a.out, use_selection=True, object_types={"MESH"},
    apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
    axis_forward="-Z", axis_up="Y", use_mesh_modifiers=True, mesh_smooth_type="OFF",
    use_triangles=True, add_leaf_bones=False, bake_anim=False, path_mode="STRIP")
print("[lantern_import] exported", a.out)

# ---------------------------------------------------------------- textures for URP
IMG = {n: bpy.data.images[n] for n in ("Image_0", "Image_1", "Image_2", "Image_3", "Image_5", "Image_6")}


def pixels(img, size):
    c = img.copy(); c.scale(size, size)
    px = np.empty(size * size * 4, dtype=np.float32); c.pixels.foreach_get(px)
    bpy.data.images.remove(c)
    return px.reshape(size, size, 4)


def save(name, px):
    h, w = px.shape[:2]
    im = bpy.data.images.new(name, w, h, alpha=True)
    im.colorspace_settings.name = "Non-Color"   # write the values as they are
    im.pixels.foreach_set(np.ascontiguousarray(px, dtype=np.float32).ravel())
    im.filepath_raw = os.path.join(a.textures, name + ".png"); im.file_format = "PNG"; im.save()
    print("[lantern_import] texture", name)


os.makedirs(a.textures, exist_ok=True)
T = a.tex
base, nrm, orm, ormc, glass, emis = (pixels(IMG[k], T) for k in ("Image_0", "Image_2", "Image_1", "Image_5",
                                                                    "Image_3", "Image_6"))
save("Lantern_BaseColor", base)
save("Lantern_Normal", nrm)
ms = np.zeros_like(orm); ms[..., 0] = orm[..., 2]; ms[..., 3] = 1 - orm[..., 1]
save("Lantern_MetSmooth", ms)
ao = np.ones_like(orm); ao[..., 0] = ao[..., 1] = ao[..., 2] = orm[..., 0]
save("Lantern_AO", ao)
msc = np.zeros_like(ormc); msc[..., 3] = 1 - ormc[..., 1]                      # the candle is not metal
save("Candle_MetSmooth", msc)
save("Lantern_Emission", emis)
save("Lantern_Glass", glass)
flame = emis.copy(); flame[..., 3] = glass[..., 3]
save("Lantern_Flame", flame)

if a.no_render:
    sys.exit(0)

# ---------------------------------------------------------------- preview: on a stone wall, at night
def mat(name, col, rough=0.8):
    m = bpy.data.materials.new(name); p = m.node_tree.nodes["Principled BSDF"]
    p.inputs["Base Color"].default_value = (*col, 1); p.inputs["Roughness"].default_value = rough; return m


bpy.ops.mesh.primitive_cube_add(location=(0.05, 0, -0.3)); wall = bpy.context.object
wall.scale = (0.05, 1.0, 1.0); wall.data.materials.append(mat("Stone", (0.2, 0.19, 0.21)))
w = bpy.data.worlds.new("W"); scene.world = w
w.node_tree.nodes["Background"].inputs["Color"].default_value = (0.05, 0.045, 0.09, 1)
glow = bpy.data.objects.new("Glow", bpy.data.lights.new("Glow", "POINT")); scene.collection.objects.link(glow)
glow.data.energy = 12; glow.data.color = (1.0, 0.66, 0.32); glow.data.shadow_soft_size = 0.02; glow.location = c
storm = bpy.data.objects.new("Storm", bpy.data.lights.new("Storm", "SUN")); scene.collection.objects.link(storm)
storm.data.energy = 0.7; storm.data.color = (0.55, 0.5, 0.9); storm.rotation_euler = (math.radians(60), 0, math.radians(-50))
engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
scene.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "BLENDER_EEVEE_NEXT"
scene.render.resolution_x = scene.render.resolution_y = 900
scene.view_settings.view_transform = "Standard"
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); scene.collection.objects.link(cam); scene.camera = cam
cam.location = (-1.0, -1.1, -0.15); cam.data.lens = 50
cam.rotation_euler = (Vector((-0.15, 0, -0.3)) - cam.location).to_track_quat("-Z", "Y").to_euler()
os.makedirs(a.previews, exist_ok=True)
scene.render.filepath = os.path.join(a.previews, "lantern_sketchfab.png")
bpy.ops.render.render(write_still=True)
print("[lantern_import] preview:", scene.render.filepath)
