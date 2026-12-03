"""
Quick look at a 360 sky from the player's seat, before building anything in Unity: the piano frame
(PianoFrame.fbx), simple keys, a terrace slab and a stand-in moon, rendered from the seat (looking at
the keys) and looking ahead.

    blender --background --factory-startup --python tools/blender/sky_preview.py -- <out dir> <sky rotation deg> <tag>

Both programs put image u = 0.25 straight ahead at rotation 0, but turn the other way: Blender's
rotation r looks at u = 0.25 - r/360, Unity's Skybox/Panoramic "Rotation" at u = 0.25 + r/360. So
Unity's value = 360 - this script's value (Clair de Lune: 162 here, 198 in Unity).
"""
import bpy, math, os, sys
from mathutils import Vector
out = sys.argv[sys.argv.index("--")+1]
REPO = "D:/Projects/AR piano app"
SKY = REPO + "/PianoMR/Assets/PianoMR/Environments/ClairDeLune/Sky/Sky_ClairDeLune.png"
W = 52 * 0.02352
def B(x, y, z): return Vector((x, z, y))
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
bpy.ops.import_scene.fbx(filepath=REPO + "/PianoMR/Assets/PianoMR/Models/PianoFrame.fbx", axis_forward="-Z", axis_up="Y")
frame = [o for o in sc.objects if o.type == "MESH"][0]
frame.rotation_euler.z += math.pi
bpy.ops.object.transform_apply(rotation=True)
for m in frame.data.materials:
    p = m.node_tree.nodes.get("Principled BSDF")
    if "Felt" in m.name:
        p.inputs["Base Color"].default_value = (0.22, 0.015, 0.025, 1); p.inputs["Roughness"].default_value = 1
    else:
        p.inputs["Base Color"].default_value = (0.006, 0.006, 0.007, 1); p.inputs["Roughness"].default_value = 0.08
        p.inputs["Coat Weight"].default_value = 1
def mat(name, col, rough):
    m = bpy.data.materials.new(name); p = m.node_tree.nodes["Principled BSDF"]
    p.inputs["Base Color"].default_value = (*col, 1); p.inputs["Roughness"].default_value = rough; return m
def slab(name, x0, x1, y0, y1, z0, z1, m):
    bpy.ops.mesh.primitive_cube_add()
    o = bpy.context.object; o.name = name
    c = B((x0+x1)/2, (y0+y1)/2, (z0+z1)/2); o.location = c
    o.scale = (abs(x1-x0)/2, abs(z1-z0)/2, abs(y1-y0)/2); o.data.materials.append(m); return o
white = mat("w", (0.85,0.85,0.83), 0.35); black = mat("b", (0.02,0.02,0.02), 0.3)
ww = W/52
for i in range(52):
    slab(f"W{i}", i*ww+0.0005, (i+1)*ww-0.0005, -0.02, 0, 0, 0.15, white)
    if "ABCDEFG"[i % 7] in "ACDFG" and i < 51:
        cx = (i+1)*ww; slab(f"B{i}", cx-0.0068, cx+0.0068, 0, 0.012, 0.055, 0.15, black)
slab("Terrace", -2.5, 3.7, -0.80, -0.74, -1.5, 2.0, mat("marble", (0.55,0.56,0.62), 0.25))
# world: the sky, turned so the moon is straight ahead (+Y here = away from the player)
wd = bpy.data.worlds.new("Sky"); sc.world = wd; nt = wd.node_tree
env = nt.nodes.new("ShaderNodeTexEnvironment"); env.image = bpy.data.images.load(SKY)
tc = nt.nodes.new("ShaderNodeTexCoord"); mp = nt.nodes.new("ShaderNodeMapping")
mp.inputs["Rotation"].default_value[2] = math.radians(float(sys.argv[sys.argv.index("--")+2]))
nt.links.new(tc.outputs["Generated"], mp.inputs["Vector"]); nt.links.new(mp.outputs["Vector"], env.inputs["Vector"])
nt.links.new(env.outputs["Color"], nt.nodes["Background"].inputs["Color"])
sun = bpy.data.objects.new("Moon", bpy.data.lights.new("Moon", "SUN")); sc.collection.objects.link(sun)
sun.data.energy = 1.2; sun.data.color = (0.65, 0.75, 1.0); sun.rotation_euler = (math.radians(-45), 0, 0)
engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
sc.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "BLENDER_EEVEE_NEXT"
sc.eevee.taa_render_samples = 32
sc.render.resolution_x = sc.render.resolution_y = 1100
def shoot(name, eye, target, lens):
    cam = bpy.data.objects.new(name, bpy.data.cameras.new(name)); cam.data.lens = lens; cam.data.clip_start = 0.01
    sc.collection.objects.link(cam); cam.location = eye
    cam.rotation_euler = (target - eye).to_track_quat("-Z", "Y").to_euler(); sc.camera = cam
    sc.render.filepath = os.path.join(out, name + ".png"); bpy.ops.render.render(write_still=True)
    print("[preview]", sc.render.filepath)
tag = sys.argv[sys.argv.index("--")+3]
d = Vector((math.sin(math.radians(-15))*math.cos(math.radians(12)), math.cos(math.radians(-15))*math.cos(math.radians(12)), math.sin(math.radians(12))))
bpy.ops.mesh.primitive_uv_sphere_add(radius=12, location=B(W/2, 0.46, -0.33) + d*400)
mm = bpy.data.materials.new("moon"); pm = mm.node_tree.nodes["Principled BSDF"]
pm.inputs["Emission Color"].default_value = (0.9, 0.93, 1.0, 1); pm.inputs["Emission Strength"].default_value = 6
bpy.context.object.data.materials.append(mm)
sun.rotation_euler = (math.radians(-78), 0, math.radians(-15))
eye = B(W/2, 0.46, -0.33)
shoot("sky_seat_" + tag, eye, B(W/2, -0.06, 0.42), 18)
shoot("sky_ahead_" + tag, eye, B(W/2, 0.46 + 0.25, 4.0), 18)
