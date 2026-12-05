"""
Bake-and-export stage of bell_tower_piano.py and mrs_magic_piano.py (run by them with --export; it shares the
script's globals; EXPORT_ENV, EXPORT_FBX, EXPORT_MATERIAL, EXPORT_PREVIEWS name the outputs, Bell Tower's by default):
joins the case into one mesh, lays out one UV atlas, bakes the look into one URP texture set in
Environments/BellsOfMoscow/Textures/PianoCase (BaseColor, Normal, MetSmooth = R metallic + A smoothness, AO), renders
the baked result from the seat and 3/4 (previews/*_baked.png) and exports Models/BellTower_PianoCase.fbx.
"""
import math
import os
import struct
import zlib

import bmesh
import bpy
import numpy as np
from mathutils import Vector


def save_png_rgba(path, rgba):
    h, w, _ = rgba.shape
    d = (np.clip(rgba, 0, 1) * 255 + 0.5).astype(np.uint8)
    raw = b"".join(b"\x00" + d[i].tobytes() for i in range(h))

    def chunk(t, b):
        return struct.pack(">I", len(b)) + t + b + struct.pack(">I", zlib.crc32(t + b) & 0xFFFFFFFF)
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)) +
                chunk(b"IDAT", zlib.compress(raw, 6)) + chunk(b"IEND", b""))


def pixels(img):
    w, h = img.size
    return np.array(img.pixels[:], np.float32).reshape(h, w, 4)[::-1]     # row 0 = top


def use_gpu(scene):
    try:
        prefs = bpy.context.preferences.addons["cycles"].preferences
        for kind in ("OPTIX", "CUDA", "HIP", "ONEAPI", "METAL"):
            try:
                prefs.compute_device_type = kind
            except TypeError:
                continue
            prefs.get_devices()
            if any(d.type == kind for d in prefs.devices):
                for d in prefs.devices:
                    d.use = d.type == kind
                scene.cycles.device = "GPU"
                print("[bells_piano] baking on", kind)
                return
    except Exception as e:  # noqa: BLE001
        print("[bells_piano] no GPU for baking:", e)
    print("[bells_piano] baking on the CPU")


def run(g):
    """g: bell_tower_piano.py's globals (parts, prev_col, cams, scene, args a, ...)."""
    a, scene, parts, prev_col, cams = g["a"], g["scene"], g["parts"], g["prev_col"], g["cams"]
    repo = os.path.dirname(os.path.dirname(g["HERE"]))
    # another case script (mrs_magic_piano.py) names its own outputs in these globals
    env_dir = g.get("EXPORT_ENV", "BellsOfMoscow")
    tex_dir = os.path.join(repo, "PianoMR", "Assets", "PianoMR", "Environments", env_dir, "Textures", "PianoCase")
    fbx_out = os.path.join(repo, "PianoMR", "Assets", "PianoMR", "Models", g.get("EXPORT_FBX", "BellTower_PianoCase.fbx"))
    baked_name = g.get("EXPORT_MATERIAL", "M_BoM_PianoCase")
    baked_previews = g.get("EXPORT_PREVIEWS", ("bells_piano_seat", "bells_piano_34"))
    for ob in parts:
        ob.hide_render = False

    # one mesh: copies of all the parts with their bevels applied
    bpy.ops.object.select_all(action="DESELECT")
    for ob in parts:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.duplicate()
    bpy.ops.object.convert(target="MESH")
    bpy.ops.object.join()
    case = bpy.context.view_layer.objects.active
    case.name = case.data.name = "PianoCase"
    for ob in parts:
        ob.hide_render = True
        ob.hide_set(True)
    prev_col.hide_render = True
    # the collection flag alone doesn't keep its objects out of a bake: the reference keys darkened the key bed's AO
    preview_objs = [ob for ob in prev_col.all_objects if not ob.hide_render]
    for ob in preview_objs:
        ob.hide_render = True

    # one UV layout for the whole case: even texel density, the faces looking down (never seen) at a quarter
    me = case.data
    while me.uv_layers:
        me.uv_layers.remove(me.uv_layers[0])
    me.uv_layers.new(name="UVMap")
    scene.tool_settings.use_uv_select_sync = True
    bpy.ops.object.mode_set(mode="EDIT")
    bm = bmesh.from_edit_mesh(me)
    down = {f.index for f in bm.faces if f.normal.z < -0.7}
    for want_down in (False, True):
        bm = bmesh.from_edit_mesh(me)
        for f in bm.faces:
            f.select_set((f.index in down) == want_down)
        bmesh.update_edit_mesh(me)
        bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.0, scale_to_bounds=False)
    bm = bmesh.from_edit_mesh(me)
    for f in bm.faces:
        f.select_set(True)
    bmesh.update_edit_mesh(me)
    bpy.ops.uv.average_islands_scale()
    bm = bmesh.from_edit_mesh(me)
    uvl = bm.loops.layers.uv.active
    dl = [lp for f in bm.faces if f.index in down for lp in f.loops]
    cu = sum((lp[uvl].uv for lp in dl), Vector((0, 0))) / max(1, len(dl))
    for lp in dl:
        lp[uvl].uv = cu + (lp[uvl].uv - cu) * 0.25
    bmesh.update_edit_mesh(me)
    bpy.ops.uv.pack_islands(rotate=True, margin=0.003)
    bpy.ops.object.mode_set(mode="OBJECT")

    # bake: colour, metallic and roughness through emission, the tangent-space normal (incl. the ornaments' relief),
    # and ambient occlusion (the case shading itself)
    scene.render.engine = "CYCLES"
    use_gpu(scene)
    scene.render.bake.margin = 16
    S = a.bake_size
    mats = [s_.material for s_ in case.material_slots]
    for m in mats:
        n = m.node_tree.nodes.new("ShaderNodeTexImage")
        n.name = "Bake Target"
        m.node_tree.nodes.active = n

    def bake(kind, name, size, samples, data, socket=None, non_color=None):
        img = bpy.data.images.new(name, size, size, alpha=False, float_buffer=data)
        if data if non_color is None else non_color:      # before baking: changing it afterwards blanks the image
            img.colorspace_settings.name = "Non-Color"
        for m in mats:
            m.node_tree.nodes["Bake Target"].image = img
        undo = []
        if socket:
            for m in mats:
                nt = m.node_tree
                bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
                out = next(n for n in nt.nodes if n.type == "OUTPUT_MATERIAL")
                em = nt.nodes.new("ShaderNodeEmission")
                src = bsdf.inputs[socket]
                if src.is_linked:
                    nt.links.new(src.links[0].from_socket, em.inputs["Color"])
                else:
                    v = src.default_value
                    em.inputs["Color"].default_value = (v, v, v, 1) if isinstance(v, float) else tuple(v)
                old = out.inputs["Surface"].links[0].from_socket
                nt.links.new(em.outputs[0], out.inputs["Surface"])
                undo.append((nt, em, old, out))
        scene.cycles.samples = samples
        bpy.ops.object.select_all(action="DESELECT")
        case.select_set(True)
        bpy.context.view_layer.objects.active = case
        bpy.ops.object.bake(type=kind, normal_space="TANGENT")
        for nt, em, old, out in undo:
            nt.links.new(old, out.inputs["Surface"])
            nt.nodes.remove(em)
        print(f"[bells_piano] baked {name}")
        return img

    os.makedirs(tex_dir, exist_ok=True)
    col = bake("EMIT", "PianoCase_BaseColor", S, 4, False, "Base Color")
    col.filepath_raw = os.path.join(tex_dir, "PianoCase_BaseColor.png")
    col.file_format = "PNG"
    col.save()
    nrm = bake("NORMAL", "PianoCase_Normal", S, 8, False, non_color=True)
    nrm.filepath_raw = os.path.join(tex_dir, "PianoCase_Normal.png")
    nrm.file_format = "PNG"
    nrm.save()
    met = pixels(bake("EMIT", "Metallic", S, 4, True, "Metallic"))[..., 0]
    rough = pixels(bake("EMIT", "Roughness", S, 4, True, "Roughness"))[..., 0]
    save_png_rgba(os.path.join(tex_dir, "PianoCase_MetSmooth.png"),
                  np.stack([met, np.zeros_like(met), np.zeros_like(met), 1 - rough], -1))
    scene.world.light_settings.distance = 0.08
    ao = pixels(bake("AO", "AO", S // 2, g.get("EXPORT_AO_SAMPLES", 48), True))[..., 0]
    save_png_rgba(os.path.join(tex_dir, "PianoCase_AO.png"), np.stack([ao, ao, ao, np.ones_like(ao)], -1))
    print("[bells_piano] textures in", tex_dir)

    # check the bake: the joined case with only the baked textures, rendered from the seat and 3/4
    baked = bpy.data.materials.new(baked_name)
    baked.use_nodes = True
    nt = baked.node_tree
    bsdf = nt.nodes["Principled BSDF"]

    def tex_node(path, data):
        n = nt.nodes.new("ShaderNodeTexImage")
        n.image = bpy.data.images.load(path)
        if data:
            n.image.colorspace_settings.name = "Non-Color"
        return n
    tc = tex_node(os.path.join(tex_dir, "PianoCase_BaseColor.png"), False)
    tao = tex_node(os.path.join(tex_dir, "PianoCase_AO.png"), True)
    mul = nt.nodes.new("ShaderNodeMix")
    mul.data_type, mul.blend_type = "RGBA", "MULTIPLY"
    mul.inputs["Factor"].default_value = 1.0
    nt.links.new(tc.outputs["Color"], mul.inputs[6])
    nt.links.new(tao.outputs["Color"], mul.inputs[7])
    nt.links.new(mul.outputs[2], bsdf.inputs["Base Color"])
    tms = tex_node(os.path.join(tex_dir, "PianoCase_MetSmooth.png"), True)
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(tms.outputs["Color"], sep.inputs[0])
    nt.links.new(sep.outputs[0], bsdf.inputs["Metallic"])
    inv = nt.nodes.new("ShaderNodeMath")
    inv.operation = "SUBTRACT"
    inv.inputs[0].default_value = 1.0
    nt.links.new(tms.outputs["Alpha"], inv.inputs[1])
    nt.links.new(inv.outputs[0], bsdf.inputs["Roughness"])
    tn = tex_node(os.path.join(tex_dir, "PianoCase_Normal.png"), True)
    nm = nt.nodes.new("ShaderNodeNormalMap")
    nt.links.new(tn.outputs["Color"], nm.inputs["Color"])
    nt.links.new(nm.outputs[0], bsdf.inputs["Normal"])
    me.materials.clear()
    me.materials.append(baked)
    for poly in me.polygons:
        poly.material_index = 0

    prev_col.hide_render = False
    for ob in preview_objs:
        ob.hide_render = False
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    scene.render.engine = next(e for e in ("BLENDER_EEVEE", "BLENDER_EEVEE_NEXT", "CYCLES") if e in engines)
    for name in baked_previews:
        scene.camera = cams[name]
        scene.render.resolution_x, scene.render.resolution_y = (1200, 1200) if name.endswith("seat") else (1440, 1000)
        scene.render.filepath = os.path.join(a.previews, name + "_baked.png")
        bpy.ops.render.render(write_still=True)
        print("[bells_piano] baked preview:", scene.render.filepath)

    # export: turned half round about Z so Unity's (-x, z, -y) import comes out as keyboard space
    bpy.ops.object.select_all(action="DESELECT")
    case.select_set(True)
    bpy.context.view_layer.objects.active = case
    case.rotation_euler = (0, 0, math.pi)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
    os.makedirs(os.path.dirname(fbx_out), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=fbx_out, use_selection=True, object_types={"MESH"},
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
        axis_forward="-Z", axis_up="Y", use_mesh_modifiers=True, mesh_smooth_type="FACE",
        use_triangles=True, add_leaf_bones=False, bake_anim=False, path_mode="STRIP")
    tris = sum(len(p.vertices) - 2 for p in me.polygons)
    print(f"[bells_piano] exported {fbx_out} ({tris} triangles)")
