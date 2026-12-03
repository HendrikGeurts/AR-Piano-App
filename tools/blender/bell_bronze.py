"""
Bakes the bronze look of the Russian bell into textures for Unity: dark cast bronze, green-turquoise verdigris
gathering in the recesses (under the bands, round the shoulder) and running down in streaks from the top, a dark
oxidised inside, and the lip worn bright where it is handled and struck. Reads the bell from Bell.blend (made by
bell.py, same mesh and UVs as Bell_Russian.fbx), writes PNGs to Environments/BellsOfMoscow/Textures/Bronze/:
    Bronze_BaseColor   sRGB colour
    Bronze_MetSmooth   R = metallic, A = smoothness (URP's metallic map)
    Bronze_Normal      tangent-space normal (OpenGL), subtle cast-metal pitting
    Bronze_AO          ambient occlusion
    ClapperBronze_*    the same set for the clapper (512), from the same bronze without the bell's lip
and renders a preview with the baked maps. Also bakes in snow and frost: a white crust round the lip (and its
underside, which is what you see from below) and snow on every upward-facing surface (the flare, the bands, the shoulder).

    "D:/Program Files/Blender Foundation/Blender 5.3/blender.exe" --background --factory-startup \
        --python tools/blender/bell_bronze.py -- [--size 1024] [--samples 64] [--no-render]
"""
import argparse
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ap = argparse.ArgumentParser()
ap.add_argument("--blend", default="D:/PianoMR Assets/BellTower/Bell.blend")
ap.add_argument("--size", type=int, default=1024)
ap.add_argument("--samples", type=int, default=32)
ap.add_argument("--out", default=os.path.join(REPO, "PianoMR", "Assets", "PianoMR", "Environments", "BellsOfMoscow",
                                              "Textures", "Bronze"))
ap.add_argument("--previews", default=os.path.join(HERE, "previews"))
ap.add_argument("--no-render", action="store_true")
ap.add_argument("--preview-only", action="store_true", help="Skip the bake; preview the saved PNGs.")
a = ap.parse_args(argv)

bpy.ops.wm.open_mainfile(filepath=a.blend)
scene = bpy.context.scene
bell = bpy.data.objects["Bell"]
for o in scene.objects:
    o.select_set(False)
bell.select_set(True)
bpy.context.view_layer.objects.active = bell

scene.render.engine = "CYCLES"
scene.cycles.device = "CPU"
scene.cycles.samples = a.samples
scene.render.bake.margin = 6

def bake_all(target_obj, prefix, size, bell_mode):
    """Bakes the bronze onto target_obj into <prefix>_*.png. bell_mode: the bell's own masks (inside/outside, the
    worn and frosted lip); off for the clapper, which is all outside and has no lip (only its edges wear, and
    snow sits on the tops of its balls)."""
    for o in scene.objects:
        o.select_set(False)
    target_obj.select_set(True)
    bpy.context.view_layer.objects.active = target_obj
    # ---------------------------------------------------------------- the procedural bronze
    mat = bpy.data.materials.new("BronzeBake")
    nt = mat.node_tree
    N, L = nt.nodes, nt.links
    for n in list(N):
        N.remove(n)
    out = N.new("ShaderNodeOutputMaterial")


    def node(kind, **props):
        n = N.new(kind)
        for k, v in props.items():
            setattr(n, k, v)
        return n


    def sock(n, ident):
        return next(s for s in list(n.inputs) + list(n.outputs) if s.identifier == ident)


    def math_(op, a_, b_=None, clamp=False):
        m = node("ShaderNodeMath", operation=op, use_clamp=clamp)
        for i, v in enumerate((a_, b_)):
            if v is None:
                continue
            if isinstance(v, (int, float)):
                m.inputs[i].default_value = v
            else:
                L.new(v, m.inputs[i])
        return m.outputs[0]


    def ramp(v, lo, hi):
        """0 below lo, 1 above hi, smooth in between."""
        m = node("ShaderNodeMapRange", interpolation_type="SMOOTHSTEP", clamp=True)
        L.new(v, m.inputs["Value"]); m.inputs["From Min"].default_value = lo; m.inputs["From Max"].default_value = hi
        return m.outputs["Result"]


    def mixf(f, x, y):
        m = node("ShaderNodeMix", data_type="FLOAT", clamp_factor=True)
        for s, v in ((sock(m, "Factor_Float"), f), (sock(m, "A_Float"), x), (sock(m, "B_Float"), y)):
            if isinstance(v, (int, float)):
                s.default_value = v
            else:
                L.new(v, s)
        return sock(m, "Result_Float")


    def mixc(f, x, y):
        m = node("ShaderNodeMix", data_type="RGBA", clamp_factor=True)
        L.new(f, sock(m, "Factor_Float"))
        for s, v in ((sock(m, "A_Color"), x), (sock(m, "B_Color"), y)):
            if isinstance(v, tuple):
                s.default_value = (*v, 1)
            else:
                L.new(v, s)
        return sock(m, "Result_Color")


    def noise(scale, detail, vec=None, stretch=None, rough=0.55):
        t = node("ShaderNodeTexNoise"); t.inputs["Scale"].default_value = scale
        t.inputs["Detail"].default_value = detail; t.inputs["Roughness"].default_value = rough
        src = vec
        if stretch:
            mp = node("ShaderNodeMapping"); mp.inputs["Scale"].default_value = stretch
            L.new(vec, mp.inputs["Vector"]); src = mp.outputs["Vector"]
        L.new(src, t.inputs["Vector"])
        return t.outputs["Fac"]


    tc = node("ShaderNodeTexCoord")
    obj = tc.outputs["Object"]
    xyz = node("ShaderNodeSeparateXYZ"); L.new(obj, xyz.inputs[0])
    z = xyz.outputs["Z"]
    geo = node("ShaderNodeNewGeometry")
    ao_n = node("ShaderNodeAmbientOcclusion", samples=16, only_local=True); ao_n.inputs["Distance"].default_value = 0.25
    ao = ao_n.outputs["AO"]
    # inside or outside: the normal points away from the axis on the outside
    nx = node("ShaderNodeSeparateXYZ"); L.new(geo.outputs["Normal"], nx.inputs[0])
    px = node("ShaderNodeSeparateXYZ"); L.new(geo.outputs["Position"], px.inputs[0])
    radial = math_("ADD", math_("MULTIPLY", nx.outputs["X"], px.outputs["X"]), math_("MULTIPLY", nx.outputs["Y"], px.outputs["Y"]))
    outside = ramp(radial, -0.05, 0.05) if bell_mode else 1.0
    inside = math_("SUBTRACT", 1.0, outside)

    blotch = noise(3.5, 10, obj)
    fine = noise(28, 8, obj)
    streaks = noise(5.0, 6, obj, stretch=(3.0, 3.0, 0.25))       # long vertical runs
    crevice = math_("SUBTRACT", 1.0, ao)                             # 0 open .. 1 deep
    height = ramp(z, 0.4, 2.0)                                       # more patina towards the top

    # verdigris: in the recesses, towards the top, along streaks; only outside
    pat = math_("ADD", math_("MULTIPLY", crevice, 2.2), math_("MULTIPLY", height, 0.35))
    pat = math_("ADD", pat, math_("MULTIPLY", math_("SUBTRACT", streaks, 0.5), 1.1))
    pat = math_("ADD", pat, math_("MULTIPLY", math_("SUBTRACT", blotch, 0.5), 0.6))
    verdigris = math_("MULTIPLY", ramp(pat, 0.42, 0.75), outside)

    # worn bright: the outer lip and the sharp band edges
    lip = math_("MULTIPLY", math_("SUBTRACT", 1.0, ramp(z, 0.03, 0.22)), outside) if bell_mode else math_("MULTIPLY", z, 0.0)
    edges = ramp(geo.outputs["Pointiness"], 0.52, 0.58)
    wear = math_("MULTIPLY", math_("MAXIMUM", lip, math_("MULTIPLY", edges, 0.7)), ramp(fine, 0.35, 0.6))
    wear = math_("MULTIPLY", wear, math_("SUBTRACT", 1.0, verdigris))

    BRONZE, DARK, GREEN, PALE, WORN, INSIDE = ((0.30, 0.18, 0.08), (0.10, 0.065, 0.04), (0.16, 0.36, 0.30),
                                               (0.34, 0.52, 0.44), (0.72, 0.48, 0.24), (0.06, 0.045, 0.035))
    col = mixc(ramp(blotch, 0.35, 0.7), BRONZE, DARK)                       # cast bronze, darkened in patches
    col = mixc(ramp(fine, 0.3, 0.8), col, mixc(ramp(fine, 0.5, 0.9), DARK, BRONZE))
    greens = mixc(ramp(fine, 0.35, 0.75), GREEN, PALE)
    col = mixc(verdigris, col, greens)
    col = mixc(wear, col, WORN)
    col = mixc(math_("MULTIPLY", inside, 0.85), col, INSIDE)
    col = mixc(math_("MULTIPLY", crevice, 0.5), col, DARK)                  # dirt in the deepest corners

    # snow and frost, as in the concept: a white crust round the lip (its underside is what you see from below)
    # and snow on every ledge that faces up (the bands, the shoulder), broken up so some bronze shows through
    up = math_("MULTIPLY", ramp(nx.outputs["Z"], 0.3, 0.6), outside)
    lipcrust = math_("SUBTRACT", 1.0, ramp(z, 0.015, 0.12)) if bell_mode else math_("MULTIPLY", z, 0.0)
    frost = math_("MULTIPLY", math_("MAXIMUM", up, lipcrust), ramp(noise(7.0, 8, obj), 0.30, 0.48))
    FROST = (0.80, 0.82, 0.90)
    col = mixc(frost, col, mixc(ramp(fine, 0.3, 0.7), FROST, (0.92, 0.93, 0.98)))

    metal = mixf(verdigris, mixf(ramp(blotch, 0.35, 0.7), 1.0, 0.75), 0.0)
    metal = mixf(wear, metal, 1.0)
    metal = mixf(inside, metal, 0.6)
    rough = mixf(ramp(blotch, 0.3, 0.75), 0.38, 0.62)
    rough = mixf(verdigris, rough, 0.85)
    rough = mixf(wear, rough, 0.18)
    rough = mixf(inside, rough, 0.75)
    metal = mixf(frost, metal, 0.0)
    rough = mixf(frost, rough, 0.8)

    # cast-metal pitting for the normal map
    pits = noise(60, 4, obj)
    bump = node("ShaderNodeBump"); bump.inputs["Strength"].default_value = 0.6; bump.inputs["Distance"].default_value = 0.01
    L.new(math_("ADD", pits, math_("MULTIPLY", verdigris, 0.6)), bump.inputs["Height"])

    emit = node("ShaderNodeEmission")
    bsdf = node("ShaderNodeBsdfPrincipled")
    L.new(col, bsdf.inputs["Base Color"]); L.new(metal, bsdf.inputs["Metallic"]); L.new(rough, bsdf.inputs["Roughness"])
    L.new(bump.outputs["Normal"], bsdf.inputs["Normal"])

    target = node("ShaderNodeTexImage")
    N.active = target
    target_obj.data.materials.clear()
    target_obj.data.materials.append(mat)


    def bake_emit(name, value, colour):
        img = bpy.data.images.new(name, size, size, alpha=False, float_buffer=True)
        img.colorspace_settings.name = "Linear Rec.709" if colour else "Non-Color"
        target.image = img
        for l in list(out.inputs["Surface"].links):
            L.remove(l)
        if isinstance(value, tuple):
            emit.inputs["Color"].default_value = (*value, 1)
        else:
            for l in list(emit.inputs["Color"].links):
                L.remove(l)
            L.new(value, emit.inputs["Color"])
        L.new(emit.outputs["Emission"], out.inputs["Surface"])
        bpy.ops.object.bake(type="EMIT", use_clear=True)
        print("[bell_bronze] baked", name)
        return img


    def array(img):
        px = np.empty(size * size * 4, dtype=np.float32); img.pixels.foreach_get(px)
        return px.reshape(size, size, 4)


    def save(name, px, srgb):
        im = bpy.data.images.new(name, size, size, alpha=True)
        im.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
        im.pixels.foreach_set(np.ascontiguousarray(px, dtype=np.float32).ravel())
        im.filepath_raw = os.path.join(a.out, name + ".png"); im.file_format = "PNG"; im.save()
        print("[bell_bronze] wrote", name)
        return im


    os.makedirs(a.out, exist_ok=True)
    c_img = bake_emit("bc", col, True)
    m_img = bake_emit("met", metal, False)
    r_img = bake_emit("rgh", rough, False)
    ao_img = bake_emit("ao", ao, False)

    # normal: bake the bumped principled
    for l in list(out.inputs["Surface"].links):
        L.remove(l)
    L.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    n_img = bpy.data.images.new("nrm", size, size, alpha=False, float_buffer=True)
    n_img.colorspace_settings.name = "Non-Color"
    target.image = n_img
    bpy.ops.object.bake(type="NORMAL", normal_space="TANGENT", use_clear=True)
    print("[bell_bronze] baked normal")

    base = array(c_img); base[..., 3] = 1
    save(prefix + "_BaseColor", base, True)
    ms = np.zeros((size, size, 4), np.float32)
    ms[..., 0] = array(m_img)[..., 0]; ms[..., 3] = 1 - array(r_img)[..., 0]
    save(prefix + "_MetSmooth", ms, False)
    aop = array(ao_img); aop[..., 3] = 1
    save(prefix + "_AO", aop, False)
    nrm = array(n_img); nrm[..., 3] = 1
    save(prefix + "_Normal", nrm, False)


clapper = bpy.data.objects["Clapper"]
if not a.preview_only:
    bake_all(bell, "Bronze", a.size, True)
    bake_all(clapper, "ClapperBronze", 512, False)

if a.no_render:
    sys.exit(0)

# ---------------------------------------------------------------- preview with the baked maps (Eevee)
def preview_material(prefix):
    pm = bpy.data.materials.new(prefix + "Preview"); pn = pm.node_tree
    pb = pn.nodes["Principled BSDF"]

    def tex(name, colour):
        t = pn.nodes.new("ShaderNodeTexImage")
        t.image = bpy.data.images.load(os.path.join(a.out, f"{prefix}_{name}.png"), check_existing=False)
        t.image.colorspace_settings.name = "sRGB" if colour else "Non-Color"
        return t

    pn.links.new(tex("BaseColor", True).outputs["Color"], pb.inputs["Base Color"])
    ms_t = tex("MetSmooth", False)
    sep = pn.nodes.new("ShaderNodeSeparateColor"); pn.links.new(ms_t.outputs["Color"], sep.inputs["Color"])
    pn.links.new(sep.outputs["Red"], pb.inputs["Metallic"])
    inv = pn.nodes.new("ShaderNodeMath"); inv.operation = "SUBTRACT"; inv.inputs[0].default_value = 1.0
    pn.links.new(ms_t.outputs["Alpha"], inv.inputs[1]); pn.links.new(inv.outputs[0], pb.inputs["Roughness"])
    nm = pn.nodes.new("ShaderNodeNormalMap")
    pn.links.new(tex("Normal", False).outputs["Color"], nm.inputs["Color"])
    pn.links.new(nm.outputs["Normal"], pb.inputs["Normal"])
    return pm


bell.data.materials.clear(); bell.data.materials.append(preview_material("Bronze"))
clapper.data.materials.clear(); clapper.data.materials.append(preview_material("ClapperBronze"))
# snow cap and icicles as Unity shows them (M_BoM_Snowpack, M_BoM_Ice: frosty white with a faint glow)
for name, colr, rough_, glow in (("Snow", (0.88, 0.88, 0.95), 0.7, 0.0), ("Ice", (0.88, 0.93, 1.0), 0.45, 0.6)):
    if name in bpy.data.materials:
        q = bpy.data.materials[name].node_tree.nodes["Principled BSDF"]
        q.inputs["Base Color"].default_value = (*colr, 1); q.inputs["Roughness"].default_value = rough_
        q.inputs["Emission Color"].default_value = (0.10, 0.12, 0.17, 1); q.inputs["Emission Strength"].default_value = glow

w = bpy.data.worlds.new("W"); scene.world = w          # the storm sky, so the metal has something to reflect
SKY = os.path.join(REPO, "PianoMR", "Assets", "PianoMR", "Environments", "BellsOfMoscow", "Sky", "Sky_BellsOfMoscow.png")
env = w.node_tree.nodes.new("ShaderNodeTexEnvironment"); env.image = bpy.data.images.load(SKY)
w.node_tree.links.new(env.outputs["Color"], w.node_tree.nodes["Background"].inputs["Color"])
w.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.8
for name, energy, col_, loc in (("Lantern", 260, (1.0, 0.63, 0.3), (2.2, -1.6, 0.4)),
                                ("Storm", 120, (0.5, 0.5, 0.95), (-2.5, -2.0, 2.5))):
    l = bpy.data.objects.new(name, bpy.data.lights.new(name, "POINT")); scene.collection.objects.link(l)
    l.data.energy = energy; l.data.color = col_; l.location = loc
engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
scene.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "BLENDER_EEVEE_NEXT"
scene.render.resolution_x = scene.render.resolution_y = 900
scene.view_settings.view_transform = "Standard"
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); scene.collection.objects.link(cam); scene.camera = cam
os.makedirs(a.previews, exist_ok=True)
for name, loc, look, lens in (("bell_bronze_side", (0, -6.5, 1.0), (0, 0, 1.05), 40),
                              ("bell_bronze_below", (0.4, -3.2, -1.2), (0, 0, 0.6), 35)):
    cam.location = loc; cam.data.lens = lens
    cam.rotation_euler = (Vector(look) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
    scene.render.filepath = os.path.join(a.previews, name + ".png")
    bpy.ops.render.render(write_still=True)
    print("[bell_bronze] preview:", scene.render.filepath)
