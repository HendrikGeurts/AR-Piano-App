"""
The Bells of Moscow piano case (ChatGPT's design: dark wood with brass, swooping cheeks, a carved front apron with an
arched cathedral panel between two cross medallions, square tapered legs with brass collars, three brass pedals),
built around the real Korg B2 keys. CLAY STAGE: shapes only, for review; textures and the Unity export come later.

Run headless:
    "D:/Program Files/Blender Foundation/Blender 5.3/blender.exe" --background --factory-startup \
        --python tools/blender/bell_tower_piano.py -- [--no-render]

Writes D:/PianoMR Assets/BellTower/PianoCase_Clay.blend (open it in Blender to look around) and clay previews to
tools/blender/previews/bells_piano_*.png.

Keyboard space (see CLAUDE.md), meters: origin = front-left corner of the lowest key's top surface, X along the keys,
Y up, Z away from the player. The same Korg B2 limits as piano_frame.py: keys open, side blocks 45 mm wide and at
least 15 mm above the white keys where the hands are, the deck 15 mm above the keys (the note bars slide over it),
nothing smaller than the real piano.

Material slots (for later): Wood, Brass, Felt.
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

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ap = argparse.ArgumentParser()
ap.add_argument("--cheek-back", type=float, default=0.075, help="Cheek height at the back, above the keys (m).")
ap.add_argument("--cheek-front", type=float, default=0.022, help="Cheek height beside the keys (m).")
ap.add_argument("--apron-bottom", type=float, default=-0.36, help="Bottom of the front apron, below the keys (m).")
ap.add_argument("--deck-depth", type=float, default=0.45, help="Deck behind the keys (m).")
ap.add_argument("--floor", type=float, default=-0.74, help="Floor below the key tops (m).")
ap.add_argument("--look", choices=("material", "clay"), default="material",
                help="material: dark wood, brass and the ornaments; clay: shapes only.")
ap.add_argument("--variant", default="chatgpt",
                help="Which ornament pictures: 'chatgpt', 'code', or per ornament, e.g. 'chatgpt,rail=code,sunburst=code' "
                     "(ornaments: panel, cheek, rail, sunburst, leg).")
ap.add_argument("--no-compare", action="store_true", help="Skip the ChatGPT-vs-code comparison renders.")
ap.add_argument("--export", action="store_true",
                help="Bake the look into one texture set (Environments/BellsOfMoscow/Textures/PianoCase) and export "
                     "the case as Models/BellTower_PianoCase.fbx for Unity (bell_tower_piano_export.py).")
ap.add_argument("--bake-size", type=int, default=4096, help="Texture size of the bake (AO is baked at half).")
ap.add_argument("--blend", default=None, help="Default: D:/PianoMR Assets/BellTower/PianoCase[_Clay].blend")
ap.add_argument("--previews", default=os.path.join(HERE, "previews"))
ap.add_argument("--no-render", action="store_true")
a = ap.parse_args(argv)
if a.blend is None:
    a.blend = "D:/PianoMR Assets/BellTower/PianoCase" + ("_Clay" if a.look == "clay" else "") + ".blend"

# ---------------------------------------------------------------- dimensions (keyboard space)
W = 52 * 0.02352          # 88 keys = 52 white keys
KEY_LEN = 0.150
GAP = 0.0055              # outer keys to the cheeks; not 4 mm, the passthrough hole's side margin, or the
                          # cheeks' inner faces flicker against the hole's walls
CHEEK_W = 0.045
DECK_TOP = 0.015
FRONT = 0.008             # case in front of the key fronts
SLIP_TOP = -0.014         # keys go down ~10 mm
KEYBED = -0.030
BOTTOM = -0.100           # underside of the case body
DECK_END = KEY_LEN + a.deck_depth
XL, XR = -GAP - CHEEK_W, W + GAP + CHEEK_W
CX = W / 2

RAIL_TOP, RAIL_BOT = -0.022, -0.078    # the rail under the key slip, full width
RAIL_FACE = -0.013
APRON_FACE = -0.004
LEG = 0.090                            # leg capital width
LEG_X = (XL + LEG / 2, XR - LEG / 2)
LEG_Z = (0.030, DECK_END - LEG / 2)
LEG_TOP = RAIL_BOT


def B(x, y, z):
    """Keyboard space -> Blender space (Z up)."""
    return Vector((x, z, y))


# ---------------------------------------------------------------- helpers
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
case_col = bpy.data.collections.new("Case")
scene.collection.children.link(case_col)
prev_col = bpy.data.collections.new("Preview (not exported)")
scene.collection.children.link(prev_col)


def material(name, color, roughness, metallic=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    p = m.node_tree.nodes.get("Principled BSDF")
    p.inputs["Base Color"].default_value = (*color, 1)
    p.inputs["Roughness"].default_value = roughness
    p.inputs["Metallic"].default_value = metallic
    m.diffuse_color = (*color, 1)
    return m


# clay colours: brass parts a little warmer, so you can tell what will be brass
WOOD = material("Wood", (0.30, 0.30, 0.30), 0.55)
BRASS = material("Brass", (0.46, 0.36, 0.22), 0.4)
FELT = material("Felt", (0.30, 0.12, 0.12), 1.0)
parts = []


def new_object(name, bm, mat, bevel=0.002, segments=2, col=None):
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    me.materials.append(mat)
    ob = bpy.data.objects.new(name, me)
    (col or case_col).objects.link(ob)
    if bevel > 0:
        mod = ob.modifiers.new("Bevel", "BEVEL")
        mod.width = bevel
        mod.segments = segments
        mod.limit_method = "ANGLE"
        mod.angle_limit = math.radians(30)
        mod.harden_normals = True
        me.shade_smooth()
    else:
        me.shade_flat()
    if col is None:
        parts.append(ob)
    return ob


def _extrude(bm, ring0, ring1):
    bm.faces.new(ring0)
    bm.faces.new(list(reversed(ring1)))
    n = len(ring0)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((ring0[i], ring0[j], ring1[j], ring1[i]))


def prism(name, profile, x0, x1, mat, **kw):
    """A side profile [(z, y), ...] extruded along X from x0 to x1."""
    bm = bmesh.new()
    _extrude(bm, [bm.verts.new(B(x0, y, z)) for z, y in profile], [bm.verts.new(B(x1, y, z)) for z, y in profile])
    return new_object(name, bm, mat, **kw)


def plate(name, poly, z0, z1, mat, **kw):
    """A front outline [(x, y), ...] extruded along Z (towards the back) from z0 to z1."""
    bm = bmesh.new()
    _extrude(bm, [bm.verts.new(B(x, y, z0)) for x, y in poly], [bm.verts.new(B(x, y, z1)) for x, y in poly])
    return new_object(name, bm, mat, **kw)


def box(name, x0, x1, y0, y1, z0, z1, mat, **kw):
    return prism(name, [(z0, y0), (z1, y0), (z1, y1), (z0, y1)], x0, x1, mat, **kw)


def circle(cx, cy, r, n=32, a0=0.0, a1=360.0):
    full = abs(a1 - a0) >= 360
    m = n if full else n + 1
    return [(cx + r * math.cos(math.radians(a0 + (a1 - a0) * i / n)),
             cy + r * math.sin(math.radians(a0 + (a1 - a0) * i / n))) for i in range(m)]


def annulus(name, cx, cy, r0, r1, z0, z1, mat, n=40, **kw):
    """A ring facing the player (a medallion frame)."""
    bm = bmesh.new()
    rings = [[bm.verts.new(B(x, y, z)) for x, y in circle(cx, cy, r, n)] for r, z in ((r1, z0), (r0, z0), (r0, z1), (r1, z1))]
    for k in range(4):
        A, C = rings[k], rings[(k + 1) % 4]
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new((A[i], A[j], C[j], C[i]))
    return new_object(name, bm, mat, **kw)


def lathe(name, prof, cx, cz, mat, n=24, squash=1.0, **kw):
    """A profile [(r, y), ...] turned round a vertical axis at (cx, cz); squash < 1 flattens it towards the
    player (a relief, half sunk into the panel behind it)."""
    bm = bmesh.new()
    rings = []
    for r, y in prof:
        rings.append([bm.verts.new(B(cx + r * math.cos(2 * math.pi * i / n), y,
                                     cz + squash * r * math.sin(2 * math.pi * i / n))) for i in range(n)])
    for A, C in zip(rings, rings[1:]):
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new((A[i], A[j], C[j], C[i]))
    if prof[0][0] > 0:
        bm.faces.new(list(reversed(rings[0])))
    if prof[-1][0] > 0:
        bm.faces.new(rings[-1])
    return new_object(name, bm, mat, **kw)


def square_loft(name, cx, cz, rings, mat, **kw):
    """A square column [(y, half width), ...] from top to bottom (a step = two rings at the same y)."""
    bm = bmesh.new()
    loops = [[bm.verts.new(B(cx + dx * h, y, cz + dz * h)) for dx, dz in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
             for y, h in rings]
    bm.faces.new(loops[0])
    bm.faces.new(list(reversed(loops[-1])))
    for A, C in zip(loops, loops[1:]):
        for i in range(4):
            j = (i + 1) % 4
            bm.faces.new((A[i], C[i], C[j], A[j]))
    return new_object(name, bm, mat, **kw)


def rect_frame(name, x0, x1, y0, y1, w, z0, z1, mat):
    box(name + " Top", x0, x1, y1 - w, y1, z0, z1, mat, bevel=0.0015)
    box(name + " Bottom", x0, x1, y0, y0 + w, z0, z1, mat, bevel=0.0015)
    box(name + " Left", x0, x0 + w, y0 + w, y1 - w, z0, z1, mat, bevel=0.0015)
    box(name + " Right", x1 - w, x1, y0 + w, y1 - w, z0, z1, mat, bevel=0.0015)


def orthodox_cross(name, cx, cy, h, z0, z1, mat):
    """Three-bar cross, h tall, centred on (cx, cy)."""
    t = h * 0.09                               # bar thickness
    top, bot = cy + h / 2, cy - h / 2
    box(name + " Upright", cx - t / 2, cx + t / 2, bot, top, z0, z1, mat, bevel=0)
    box(name + " Head", cx - h * 0.15, cx + h * 0.15, top - h * 0.17 - t * 0.7, top - h * 0.17, z0, z1, mat, bevel=0)
    box(name + " Arms", cx - h * 0.27, cx + h * 0.27, top - h * 0.36 - t, top - h * 0.36, z0, z1, mat, bevel=0)
    s, ang = h * 0.2, math.radians(-22)        # the slanted foot bar
    yb = bot + h * 0.2
    pts = [(-s, -t * 0.4), (s, -t * 0.4), (s, t * 0.4), (-s, t * 0.4)]
    plate(name + " Foot", [(cx + x * math.cos(ang) - y * math.sin(ang), yb + x * math.sin(ang) + y * math.cos(ang))
                           for x, y in pts], z0, z1, mat, bevel=0)


def smooth(t):
    t = min(max(t, 0.0), 1.0)
    return t * t * (3 - 2 * t)


# ---------------------------------------------------------------- the case
# Deck behind the keys, between the cheeks (the note bars slide over it), its back edge rounded.
r_back = 0.012
deck_profile = [(KEY_LEN, BOTTOM), (DECK_END, BOTTOM)] + \
    [(DECK_END - r_back + r_back * math.cos(math.radians(90 * i / 6)),
      DECK_TOP - r_back + r_back * math.sin(math.radians(90 * i / 6))) for i in range(7)] + [(KEY_LEN, DECK_TOP)]
deck = prism("Deck", deck_profile, XL + CHEEK_W - 0.002, XR - CHEEK_W + 0.002, WOOD)

# Cheeks: low and rolled at the front beside the keys, swooping up in an S behind them, high along the deck sides.
lo, hi = a.cheek_front, a.cheek_back
z_s0, z_s1 = KEY_LEN - 0.03, KEY_LEN + 0.21       # where the S starts and ends
top = []
for i in range(41):                               # back to front along the top
    z = DECK_END - (DECK_END - (-FRONT + 0.016)) * i / 40
    top.append((z, lo + (hi - lo) * smooth((z - z_s0) / (z_s1 - z_s0))))
r_roll = 0.016                                    # the rolled front end
roll = [(-FRONT + r_roll - r_roll * math.sin(math.radians(90 * i / 8)),
         lo - r_roll + r_roll * math.cos(math.radians(90 * i / 8))) for i in range(1, 9)]
cheek_profile = [(-FRONT, BOTTOM), (DECK_END, BOTTOM)] + top + roll
for side, x0 in (("L", XL), ("R", XR - CHEEK_W)):
    prism(f"Cheek {side}", cheek_profile, x0, x0 + CHEEK_W, WOOD, bevel=0.004, segments=3)
    # a brass edge along the cheek's top, a little wider than the cheek and standing 1 mm proud of the wood
    # all along (top and rolled front), so no brass face lies in the same plane as a wood face (that flickers)
    cap = [(z, y) for z, y in top] + roll
    cap_n = []
    for i in range(len(cap)):
        (z0, y0), (z1, y1) = cap[max(i - 1, 0)], cap[min(i + 1, len(cap) - 1)]
        tz, ty = z1 - z0, y1 - y0
        ln = math.hypot(tz, ty)
        cap_n.append((ty / ln, -tz / ln))           # outward: up along the top, forwards at the rolled front
    cap_profile = [(z + nz * 0.001, y + ny * 0.001) for (z, y), (nz, ny) in zip(cap, cap_n)] + \
        [(z - nz * 0.005, y - ny * 0.005) for (z, y), (nz, ny) in reversed(list(zip(cap, cap_n)))]
    prism(f"Cheek {side} Brass Edge", cap_profile, x0 - 0.0015, x0 + CHEEK_W + 0.0015, BRASS, bevel=0.0015)

# Key bed and key slip between the cheeks (under and in front of the keys).
prism("Key Bed", [(-FRONT, BOTTOM), (KEY_LEN, BOTTOM), (KEY_LEN, KEYBED), (0.0, KEYBED), (0.0, SLIP_TOP),
                  (-FRONT, SLIP_TOP)], -GAP - 0.001, W + GAP + 0.001, WOOD)
box("Felt", 0.0, W, 0.0005, 0.0055, KEY_LEN - 0.0015, KEY_LEN, FELT, bevel=0.0)

# The rail under the key slip, the full width, with a brass band and a quatrefoil in the middle.
box("Rail", XL, XR, RAIL_BOT + 0.006, RAIL_TOP, RAIL_FACE, 0.10, WOOD)
box("Rail Lip", XL - 0.004, XR + 0.004, RAIL_BOT, RAIL_BOT + 0.007, RAIL_FACE - 0.005, 0.10, WOOD)
box("Rail Brass Band", XL + 0.004, XR - 0.004, RAIL_TOP - 0.012, RAIL_TOP - 0.005, RAIL_FACE - 0.003, RAIL_FACE + 0.002,
    BRASS, bevel=0.001)
for i, (dx, dy) in enumerate(((0, 1), (1, 0), (0, -1), (-1, 0))):
    plate(f"Quatrefoil {i}", circle(CX + dx * 0.0065, -0.046 + dy * 0.0065, 0.0065, 16), RAIL_FACE - 0.004,
          RAIL_FACE + 0.001, BRASS, bevel=0)

# Side and back skirting at the bottom of the case body.
for side, x0, x1 in (("L", XL - 0.005, XL + 0.02), ("R", XR - 0.02, XR + 0.005)):
    box(f"Skirt {side}", x0, x1, BOTTOM, BOTTOM + 0.016, 0.0, DECK_END + 0.005, WOOD)
box("Skirt Back", XL - 0.005, XR + 0.005, BOTTOM, BOTTOM + 0.016, DECK_END - 0.02, DECK_END + 0.005, WOOD)

# The front apron between the front legs, down to the knees' height in the picture.
AX0, AX1 = LEG_X[0] + LEG / 2 - 0.005, LEG_X[1] - LEG / 2 + 0.005
AB = a.apron_bottom
box("Apron", AX0, AX1, AB + 0.02, RAIL_BOT, APRON_FACE, 0.10, WOOD)
box("Apron Base", AX0 - 0.002, AX1 + 0.002, AB, AB + 0.022, APRON_FACE - 0.008, 0.10, WOOD)

# Its three panels: cross medallions left and right, the arched cathedral panel in the middle.
P_Y0, P_Y1 = AB + 0.04, RAIL_BOT - 0.018
fz0, fz1 = APRON_FACE - 0.006, APRON_FACE + 0.001
arch_w = 0.38
side_w = (AX1 - AX0 - arch_w - 2 * 0.04 - 2 * 0.025) / 2
pl = (AX0 + 0.04, AX0 + 0.04 + side_w)
pr = (AX1 - 0.04 - side_w, AX1 - 0.04)
for side, (x0, x1), mx in (("L", pl, pl[1] - 0.095), ("R", pr, pr[0] + 0.095)):
    rect_frame(f"Panel {side} Frame", x0, x1, P_Y0, P_Y1, 0.011, fz0, fz1, BRASS)
    annulus(f"Medallion {side}", mx, (P_Y0 + P_Y1) / 2, 0.056, 0.064, fz0, fz1, BRASS, bevel=0)
    orthodox_cross(f"Medallion {side} Cross", mx, (P_Y0 + P_Y1) / 2, 0.085, fz0, fz1, BRASS)

# The arched panel: a segmental arch over a flat bottom.
ax0, ax1 = CX - arch_w / 2, CX + arch_w / 2
spring, peak = P_Y0 + 0.11, P_Y1 + 0.006
c, s = arch_w / 2, peak - spring
R = (c * c + s * s) / (2 * s)
acy = peak - R
half = math.degrees(math.asin(c / R))
fw = 0.012
outer = circle(CX, acy, R, 32, 90 + half, 90 - half)
inner = circle(CX, acy, R - fw, 32, 90 - half, 90 + half)
plate("Arch Frame Top", outer + inner, fz0, fz1, BRASS, bevel=0)
box("Arch Frame Bottom", ax0, ax1, P_Y0, P_Y0 + fw, fz0, fz1, BRASS, bevel=0.0015)
box("Arch Frame Left", ax0, ax0 + fw, P_Y0 + fw, spring, fz0, fz1, BRASS, bevel=0.0015)
box("Arch Frame Right", ax1 - fw, ax1, P_Y0 + fw, spring, fz0, fz1, BRASS, bevel=0.0015)

# The cathedral relief inside it: a long wall, a central drum and onion dome, two pairs of smaller towers.
RZ = APRON_FACE                                    # reliefs sit half sunk in the panel


def onion(name, x, y, r, h, squash=0.45):
    prof = [(r * 0.62, 0), (r * 0.9, h * 0.12), (r, h * 0.3), (r * 0.9, h * 0.52), (r * 0.6, h * 0.72),
            (r * 0.28, h * 0.86), (r * 0.1, h * 0.95), (0.0, h)]
    lathe(name, [(p[0], y + p[1]) for p in prof], x, RZ, BRASS, n=20, squash=squash, bevel=0)
    box(name + " Cross", x - 0.0012, x + 0.0012, y + h, y + h + r * 0.9, RZ - 0.002, RZ + 0.0, BRASS, bevel=0)
    box(name + " Cross Bar", x - r * 0.28, x + r * 0.28, y + h + r * 0.55, y + h + r * 0.67, RZ - 0.002, RZ, BRASS,
        bevel=0)


def drum(name, x, y0, y1, r, squash=0.45):
    lathe(name, [(r, y0), (r, y1)], x, RZ, BRASS, n=20, squash=squash, bevel=0)


wall_y = P_Y0 + fw
box("Relief Wall", CX - 0.15, CX + 0.15, wall_y, wall_y + 0.032, RZ - 0.006, RZ + 0.002, BRASS, bevel=0.001)
box("Relief Hall", CX - 0.07, CX + 0.07, wall_y, wall_y + 0.058, RZ - 0.008, RZ + 0.002, BRASS, bevel=0.001)
drum("Relief Drum", CX, wall_y + 0.05, wall_y + 0.10, 0.026)
onion("Relief Dome", CX, wall_y + 0.10, 0.034, 0.06)
for k, (dx, y0, h, r) in enumerate(((0.052, 0.058, 0.03, 0.017), (0.105, 0.032, 0.03, 0.013))):
    for sgn in (-1, 1):
        drum(f"Relief Tower {k}{'LR'[sgn > 0]}", CX + sgn * dx, wall_y + y0 - 0.006, wall_y + y0 + h * 0.6, r * 0.75)
        onion(f"Relief Dome {k}{'LR'[sgn > 0]}", CX + sgn * dx, wall_y + y0 + h * 0.6, r, h * 1.3)

# Pedals near the floor, like a real piano: a pedal box standing on the floor with three brass pedals, held up to
# the apron by a lyre of two posts.
L = a.floor
PB0, PB1 = L + 0.012, L + 0.082                     # pedal box bottom and top
PY = L + 0.05                                       # pedal height at the box front
box("Pedal Box", CX - 0.1, CX + 0.1, PB0, PB1, 0.0, 0.09, WOOD)
box("Pedal Box Cap", CX - 0.106, CX + 0.106, PB1 - 0.008, PB1, -0.006, 0.096, WOOD)
for sgn in (-1, 1):
    box(f"Pedal Box Foot {'LR'[sgn > 0]}", CX + sgn * 0.085 - 0.012, CX + sgn * 0.085 + 0.012, L, PB0, 0.01, 0.08,
        BRASS, bevel=0.002)
    px = CX + sgn * 0.072
    square_loft(f"Lyre Post {'LR'[sgn > 0]}", px, 0.045, [(AB, 0.013), (PB1 + 0.03, 0.010), (PB1 + 0.03, 0.014),
                                                         (PB1, 0.014)], WOOD, bevel=0.002)
    box(f"Lyre Post {'LR'[sgn > 0]} Ring", px - 0.016, px + 0.016, PB1 + 0.026, PB1 + 0.036, 0.029, 0.061, BRASS,
        bevel=0.0015)
for i, dx in enumerate((-0.05, 0.0, 0.05)):
    x = CX + dx
    prof = [(0.03, PY - 0.010), (-0.075, PY - 0.022), (-0.085, PY - 0.018), (-0.085, PY - 0.010),
            (-0.075, PY - 0.006), (0.03, PY + 0.002)]
    prism(f"Pedal {i}", prof, x - 0.014, x + 0.014, BRASS, bevel=0.003)

# Four square tapered legs: a capital with a brass ring, a brass collar, and a brass foot.
L = a.floor
for side, lx in zip("LR", LEG_X):
    for end, lz in zip(("Front", "Back"), LEG_Z):
        n = f"Leg {side} {end}"
        y_col = LEG_TOP + (L - LEG_TOP) * 0.5
        square_loft(n, lx, lz, [
            (LEG_TOP, LEG / 2), (LEG_TOP - 0.05, LEG / 2),            # capital block
            (LEG_TOP - 0.05, 0.037), (y_col, 0.031),                   # upper shaft
            (y_col, 0.033), (L + 0.06, 0.026),                         # lower shaft
            (L + 0.06, 0.036), (L, 0.036)], WOOD, bevel=0.0025)        # plinth
        box(n + " Capital Ring", lx - 0.048, lx + 0.048, LEG_TOP - 0.062, LEG_TOP - 0.048, lz - 0.048, lz + 0.048,
            BRASS, bevel=0.003)
        box(n + " Collar", lx - 0.037, lx + 0.037, y_col - 0.024, y_col + 0.004, lz - 0.037, lz + 0.037, BRASS,
            bevel=0.0025)
        box(n + " Foot", lx - 0.04, lx + 0.04, L, L + 0.034, lz - 0.04, lz + 0.04, BRASS, bevel=0.003)


# ---------------------------------------------------------------- the look: dark wood, brass, brass relief ornaments
# Each ornament comes in two versions, drawn by ChatGPT (shaded relief pictures, turned into height maps here) and
# drawn in code (tools/blender/ornaments_code.py), both fitted to the same spot on the case, so the two can be
# swapped per ornament (--variant). In the shader an ornament is a height map projected flat onto one face: where it's
# raised the wood turns to brass, with a bump for the relief. (Later baked into textures for Unity.)
ORN = "D:/PianoMR Assets/BellTower/Ornaments"
SOURCES = {   # measured on the pictures: where the medallion hole, the bands, the rays' origin are (pixels)
    "chatgpt": {
        "panel": ("Baroque Acanthus Medallion Relief.png", dict(cx=1073, cy=512, r=320)),
        "cheek": ("Orthodox Cross Acanthus Relief.png", dict(x0=22, x1=2151, cy=357, ring_cx=513.5, ring_r=178)),
        "rail": ("Grayscale Acanthus Scrollwork Border.png", dict(x0=60, y0=418, y1=582, period=593)),
        "sunburst": ("Minimalist Monochrome Sunburst Fan.png", dict(ox=627, oy=961, r=708)),
        "leg": ("Ornate Orthodox Cross and Acanthus Relief.png", {}),
    },
    "code": {
        "panel": ("code/1_panel.png", dict(cx=0.70 * 1536, cy=512, r=0.57 * 1024 / 2 + 18)),
        "cheek": ("code/2_cheek.png", dict(x0=-203, x1=1740, cy=512, ring_cx=384, ring_r=1024 / 6 * 0.82 + 15)),
        "rail": ("code/3_rail.png", dict(x0=0, y0=427, y1=597, period=256)),
        "sunburst": ("code/4_sunburst.png", dict(ox=512, oy=1023.5, r=0.47 * 1024)),
        "leg": ("code/5_leg.png", {}),
    },
}
ORNAMENTS = ("panel", "cheek", "rail", "sunburst", "leg")


def load_gray(path):
    im = bpy.data.images.load(path)
    w, h = im.size
    ch = im.channels
    px = np.array(im.pixels[:], np.float32).reshape(h, w, ch)[::-1]               # row 0 = top
    bpy.data.images.remove(im)
    return px[..., :3].mean(2) if ch >= 3 else px[..., 0]


def blur(arr, r):
    """Box blur, twice (close to a Gaussian)."""
    for _ in range(2):
        for axis in (0, 1):
            n = arr.shape[axis]
            pd = np.pad(arr, [(r, r) if ax == axis else (0, 0) for ax in (0, 1)], mode="edge")
            c = np.cumsum(pd, axis=axis, dtype=np.float64)
            c = np.concatenate([np.zeros_like(np.take(c, [0], axis=axis)), c], axis=axis)
            arr = (np.take(c, np.arange(2 * r + 1, 2 * r + 1 + n), axis=axis) -
                   np.take(c, np.arange(n), axis=axis)) / (2 * r + 1)
    return arr.astype(np.float32)


def relief(lum):
    """A ChatGPT picture (a lit relief, white on black) as a height map: the shape from its outline, rounded at the
    edges, with the picture's own shading on top for the carved detail."""
    m = np.clip((lum - 0.10) / 0.18, 0, 1)
    m = m * m * (3 - 2 * m)
    return np.clip(m * (0.45 * np.clip(blur(m, 4) * 1.15, 0, 1) + 0.55 * lum), 0, 1)


def sample(src, x0, y0, x1, y1, w, h):
    """The source rectangle [x0, x1] x [y0, y1] (pixels, y down) resampled to w x h, black outside the source."""
    X, Y = np.meshgrid(x0 + (np.arange(w) + 0.5) * (x1 - x0) / w - 0.5,
                       y0 + (np.arange(h) + 0.5) * (y1 - y0) / h - 0.5)
    xi, yi = np.floor(X).astype(int), np.floor(Y).astype(int)
    tx, ty = X - xi, Y - yi
    sh, sw = src.shape

    def at(yy, xx):
        ok = (xx >= 0) & (xx < sw) & (yy >= 0) & (yy < sh)
        return np.where(ok, src[np.clip(yy, 0, sh - 1), np.clip(xx, 0, sw - 1)], 0)
    return (at(yi, xi) * (1 - tx) + at(yi, xi + 1) * tx) * (1 - ty) + \
        (at(yi + 1, xi) * (1 - tx) + at(yi + 1, xi + 1) * tx) * ty


def save_png16(path, arr):
    import struct
    import zlib
    h, w = arr.shape
    d = (np.clip(arr, 0, 1) * 65535 + 0.5).astype(">u2")
    raw = b"".join(b"\x00" + d[i].tobytes() for i in range(h))

    def chunk(t, b):
        return struct.pack(">I", len(b)) + t + b + struct.pack(">I", zlib.crc32(t + b) & 0xFFFFFFFF)
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 16, 0, 0, 0, 0)) +
                chunk(b"IDAT", zlib.compress(raw, 6)) + chunk(b"IEND", b""))


# where each ornament goes (keyboard space)
PANEL_F = (pl[0] + 0.011, pl[1] - 0.011, P_Y0 + 0.011, P_Y1 - 0.011)     # left panel's field inside its frame
PANEL_FR = (pr[0] + 0.011, pr[1] - 0.011)
MED = (pl[1] - 0.095, (P_Y0 + P_Y1) / 2, 0.068)                           # medallion centre, radius incl. a gap
CHEEK_Z, CHEEK_Y = (0.03, 0.56), (-0.079, 0.011)                          # the band on the cheeks' outer faces
RAIL_Y, RAIL_GAP = (-0.059, -0.035), 0.02                                 # the vine band on the rail, gap round the
SUN = (ax0 + fw, ax1 - fw, P_Y0 + fw, peak - fw)                          # quatrefoil; the arch panel's inside
LEG_W = 0.054                                                             # ornament width on the upper leg faces
LEG_SPAN = (y_col + 0.004 + 0.012, LEG_TOP - 0.062 - 0.012)


def fit(variant, key):
    """Fits one ornament to its spot; returns {name: (height map, row 0 = top)} plus where it goes."""
    f, p = SOURCES[variant][key]
    src = load_gray(os.path.join(ORN, f))
    if variant == "chatgpt":
        src = relief(src)
    out, info = {}, {}
    if key == "panel":
        fx0, fx1, fy0, fy1 = PANEL_F
        ppm = p["r"] / MED[2]
        sx0, sy0 = p["cx"] - (MED[0] - fx0) * ppm, p["cy"] - (fy1 - MED[1]) * ppm
        out["panel"] = sample(src, sx0, sy0, sx0 + (fx1 - fx0) * ppm, sy0 + (fy1 - fy0) * ppm,
                              int((fx1 - fx0) * 5000), int((fy1 - fy0) * 5000))
    elif key == "cheek":
        sw = p["x1"] - p["x0"]
        sh = sw * (CHEEK_Y[1] - CHEEK_Y[0]) / (CHEEK_Z[1] - CHEEK_Z[0])
        img = sample(src, p["x0"], p["cy"] - sh / 2, p["x1"], p["cy"] + sh / 2, 2650, int(2650 * sh / sw))
        out["cheek"] = img
        # the left cheek is seen from the other side: mirror the band so the cross is at the front there too, but
        # mirror the cross back (its slanted foot bar must slant the same way)
        fl = img[:, ::-1].copy()
        k = img.shape[1] / sw
        c = (img.shape[1] - 1) - (p["ring_cx"] - p["x0"]) * k
        cy, rr = img.shape[0] / 2, p["ring_r"] * k + 3
        yy, xx = np.mgrid[0:img.shape[0], 0:img.shape[1]]
        inside = (xx - c) ** 2 + (yy - cy) ** 2 < rr * rr
        mx_ = np.clip(np.round(2 * c - xx).astype(int), 0, img.shape[1] - 1)
        fl[inside] = fl[yy[inside], mx_[inside]]
        out["cheek_flipped"] = fl
    elif key == "rail":
        P, ov = p["period"], int(p["period"] * 0.08)
        crop = sample(src, p["x0"], p["y0"], p["x0"] + P + ov, p["y1"], P + ov, int(p["y1"] - p["y0"]))
        tile = crop[:, :P].copy()
        t = np.linspace(0, 1, ov)[None, :]
        tile[:, :ov] = crop[:, P:P + ov] * (1 - t) + crop[:, :ov] * t      # seamless where it repeats
        out["rail"] = tile
        info["rail_tile"] = (RAIL_Y[1] - RAIL_Y[0]) * P / (p["y1"] - p["y0"])
    elif key == "sunburst":
        x0, x1, y0, y1 = SUN
        ppm = p["r"] / ((y1 - y0) * 0.98)
        w_, h_ = int((x1 - x0) * 5000), int((y1 - y0) * 5000)
        img = sample(src, p["ox"] - (CX - x0) * ppm, p["oy"] - (y1 - y0) * ppm, p["ox"] + (x1 - CX) * ppm, p["oy"],
                     w_, h_)
        X, Y = np.meshgrid(x0 + (np.arange(w_) + 0.5) / 5000, y1 - (np.arange(h_) + 0.5) / 5000)
        img *= ((X - CX) ** 2 + (Y - acy) ** 2 < (R - fw - 0.003) ** 2)     # inside the arch only
        out["sunburst"] = img
    elif key == "leg":
        m = src > 0.12
        rows, cols = np.where(m.any(1))[0], np.where(m.any(0))[0]
        bx0, bx1, by0, by1 = cols[0], cols[-1] + 1, rows[0], rows[-1] + 1
        pad = 0.03 * (bx1 - bx0)
        bx0, bx1, by0, by1 = bx0 - pad, bx1 + pad, by0 - pad, by1 + pad
        hgt = min(LEG_W * (by1 - by0) / (bx1 - bx0), LEG_SPAN[1] - LEG_SPAN[0])
        wid = hgt * (bx1 - bx0) / (by1 - by0)
        out["leg"] = sample(src, bx0, by0, bx1, by1, 400, int(400 * hgt / wid))
        yc = (LEG_SPAN[0] + LEG_SPAN[1]) / 2
        info["leg"] = (wid, yc - hgt / 2, yc + hgt / 2)
    return out, info


images = {}        # images[variant][name] = bpy image
fit_info = {}      # fit_info[variant][...]
if a.look == "material":
    for variant in SOURCES:
        images[variant], fit_info[variant] = {}, {}
        os.makedirs(os.path.join(ORN, "fitted", variant), exist_ok=True)
        for key in ORNAMENTS:
            out, info = fit(variant, key)
            fit_info[variant].update(info)
            for name, arr in out.items():
                path = os.path.join(ORN, "fitted", variant, name + ".png")
                save_png16(path, arr)
                im = bpy.data.images.load(path)
                im.name = f"{variant} {name}"
                im.colorspace_settings.name = "Non-Color"
                images[variant][name] = im
        print(f"[bells_piano] fitted the {variant} ornaments")


def new_node(nt, kind, loc=(0, 0), **inputs):
    n = nt.nodes.new(kind)
    n.location = loc
    for k, v in inputs.items():
        n.inputs[k].default_value = v
    return n


def vmath(nt, op, a_, b_):
    n = nt.nodes.new("ShaderNodeVectorMath")
    n.operation = op
    for i, v in enumerate((a_, b_)):
        if isinstance(v, bpy.types.NodeSocket):
            nt.links.new(v, n.inputs[i])
        else:
            n.inputs[i].default_value = v
    return n.outputs["Value"] if op == "DOT_PRODUCT" else n.outputs["Vector"]


def fmath(nt, op, a_, b_=None):
    n = nt.nodes.new("ShaderNodeMath")
    n.operation = op
    for i, v in enumerate((a_, b_)):
        if v is None:
            continue
        if isinstance(v, bpy.types.NodeSocket):
            nt.links.new(v, n.inputs[i])
        else:
            n.inputs[i].default_value = v
    return n.outputs[0]


projections = []   # one per ornament spot: its picture name, image node, and the nodes holding its placement


def ornament(nt, geo, name, origin, U, V, normal, repeat=False, mirror_u=False, gap_u=None, tag=None):
    """The height of one ornament on this material: projected flat onto the faces facing `normal` (keyboard space),
    u = (p - origin) . U, v = (p - origin) . V."""
    rel = vmath(nt, "SUBTRACT", geo.outputs["Position"], tuple(B(*origin)))
    u = vmath(nt, "DOT_PRODUCT", rel, tuple(B(*U)))
    v = vmath(nt, "DOT_PRODUCT", rel, tuple(B(*V)))
    u_raw = u
    if mirror_u:
        u = fmath(nt, "ABSOLUTE", u)
    comb = nt.nodes.new("ShaderNodeCombineXYZ")
    nt.links.new(u, comb.inputs[0])
    nt.links.new(v, comb.inputs[1])
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.extension = "REPEAT" if repeat else "CLIP"
    tex.interpolation = "Cubic"
    nt.links.new(comb.outputs[0], tex.inputs["Vector"])
    proj = dict(name=name, tex=tex, sub=rel.node, du=u_raw.node, dv=v.node, gap=None, tag=tag)
    projections.append(proj)
    face = fmath(nt, "GREATER_THAN", vmath(nt, "DOT_PRODUCT", geo.outputs["Normal"], tuple(B(*normal))), 0.7)
    val = fmath(nt, "MULTIPLY", tex.outputs["Color"], face)
    if repeat:
        val = fmath(nt, "MULTIPLY", val, fmath(nt, "MULTIPLY", fmath(nt, "GREATER_THAN", v, 0.0),
                                               fmath(nt, "LESS_THAN", v, 1.0)))
    if gap_u is not None:
        g = fmath(nt, "GREATER_THAN", fmath(nt, "ABSOLUTE", u_raw), gap_u)
        proj["gap"] = g.node
        val = fmath(nt, "MULTIPLY", val, g)
    return val


WOOD_DARK, WOOD_LIGHT = (0.016, 0.009, 0.010), (0.055, 0.031, 0.030)      # dark plum-brown, as in the concept
BRASS_COL = (0.80, 0.56, 0.26)


def build_wood(m, grain="x", areas=()):
    """Rebuilds material m: dark wood with grain along keyboard x, y or z, and brass relief where the areas'
    ornaments are raised."""
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    outn = new_node(nt, "ShaderNodeOutputMaterial", (900, 0))
    bsdf = new_node(nt, "ShaderNodeBsdfPrincipled", (600, 0))
    nt.links.new(bsdf.outputs[0], outn.inputs[0])
    geo = new_node(nt, "ShaderNodeNewGeometry", (-1200, 0))
    # wood: wave bands across the grain, stretched along it, wobbled by noise
    stretch = {"x": (0.04, 1, 1), "z": (1, 0.04, 1), "y": (1, 1, 0.04)}[grain]          # Blender axes
    scaled = vmath(nt, "MULTIPLY", geo.outputs["Position"], stretch)
    wave = nt.nodes.new("ShaderNodeTexWave")
    wave.wave_type, wave.bands_direction = "BANDS", "DIAGONAL"
    wave.inputs["Scale"].default_value = 14
    wave.inputs["Distortion"].default_value = 9
    wave.inputs["Detail"].default_value = 5
    wave.inputs["Detail Scale"].default_value = 1.6
    nt.links.new(scaled, wave.inputs["Vector"])
    noise = nt.nodes.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = 90
    noise.inputs["Detail"].default_value = 6
    nt.links.new(scaled, noise.inputs["Vector"])
    grain_f = fmath(nt, "MULTIPLY", fmath(nt, "ADD", fmath(nt, "MULTIPLY", wave.outputs["Fac"], 0.7),
                                          fmath(nt, "MULTIPLY", noise.outputs["Fac"], 0.5)), 0.85)
    wood = nt.nodes.new("ShaderNodeMix")
    wood.data_type = "RGBA"
    nt.links.new(grain_f, wood.inputs["Factor"])
    wood.inputs[6].default_value = (*WOOD_DARK, 1)
    wood.inputs[7].default_value = (*WOOD_LIGHT, 1)
    wood_col = wood.outputs[2]
    if not areas:
        nt.links.new(wood_col, bsdf.inputs["Base Color"])
        bsdf.inputs["Roughness"].default_value = 0.42
        bump = new_node(nt, "ShaderNodeBump", (300, -300), Strength=0.15, Distance=0.0003)
        nt.links.new(grain_f, bump.inputs["Height"])
        nt.links.new(bump.outputs[0], bsdf.inputs["Normal"])
        return
    H = None
    for ar in areas:
        v = ornament(nt, geo, **ar)
        H = v if H is None else fmath(nt, "MAXIMUM", H, v)
    cov = nt.nodes.new("ShaderNodeMapRange")
    cov.interpolation_type = "SMOOTHSTEP"
    cov.inputs["From Min"].default_value, cov.inputs["From Max"].default_value = 0.04, 0.18
    nt.links.new(H, cov.inputs["Value"])
    shade = fmath(nt, "ADD", fmath(nt, "MULTIPLY", fmath(nt, "POWER", H, 0.7), 0.7), 0.3)    # darker in the recesses
    brass = nt.nodes.new("ShaderNodeMix")
    brass.data_type = "RGBA"
    brass.blend_type = "MULTIPLY"
    brass.inputs["Factor"].default_value = 1.0
    brass.inputs[6].default_value = (*BRASS_COL, 1)
    nt.links.new(shade, brass.inputs[7])
    col = nt.nodes.new("ShaderNodeMix")
    col.data_type = "RGBA"
    nt.links.new(cov.outputs[0], col.inputs["Factor"])
    nt.links.new(wood_col, col.inputs[6])
    nt.links.new(brass.outputs[2], col.inputs[7])
    nt.links.new(col.outputs[2], bsdf.inputs["Base Color"])
    nt.links.new(cov.outputs[0], bsdf.inputs["Metallic"])
    rough = nt.nodes.new("ShaderNodeMapRange")
    nt.links.new(cov.outputs[0], rough.inputs["Value"])
    rough.inputs["To Min"].default_value, rough.inputs["To Max"].default_value = 0.42, 0.3
    nt.links.new(rough.outputs[0], bsdf.inputs["Roughness"])
    bump = new_node(nt, "ShaderNodeBump", (300, -300), Strength=1.0, Distance=0.0015)
    nt.links.new(H, bump.inputs["Height"])
    nt.links.new(bump.outputs[0], bsdf.inputs["Normal"])


def build_brass(m):
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    outn = new_node(nt, "ShaderNodeOutputMaterial", (600, 0))
    bsdf = new_node(nt, "ShaderNodeBsdfPrincipled", (300, 0), Metallic=1.0)
    nt.links.new(bsdf.outputs[0], outn.inputs[0])
    noise = new_node(nt, "ShaderNodeTexNoise", (-300, 0), Scale=60.0, Detail=4.0)
    rough = nt.nodes.new("ShaderNodeMapRange")
    nt.links.new(noise.outputs["Fac"], rough.inputs["Value"])
    rough.inputs["To Min"].default_value, rough.inputs["To Max"].default_value = 0.22, 0.42
    nt.links.new(rough.outputs[0], bsdf.inputs["Roughness"])
    bsdf.inputs["Base Color"].default_value = (*BRASS_COL, 1)


def give(obj_name, mat):
    ob = bpy.data.objects[obj_name]
    ob.data.materials.clear()
    ob.data.materials.append(mat)


def leg_face(lx, lz, i, wid, ly0, ly1):
    """Placement of the leg ornament on face i (front, right, back, left), u running left to right as seen."""
    V = (0, 1 / (ly1 - ly0), 0)
    return [dict(origin=(lx - wid / 2, ly0, 0), U=(1 / wid, 0, 0), V=V),
            dict(origin=(0, ly0, lz - wid / 2), U=(0, 0, 1 / wid), V=V),
            dict(origin=(lx + wid / 2, ly0, 0), U=(-1 / wid, 0, 0), V=V),
            dict(origin=(0, ly0, lz + wid / 2), U=(0, 0, -1 / wid), V=V)][i]


if a.look == "material":
    build_brass(BRASS)
    build_wood(WOOD, "x")
    # the vine band takes the place of the rail's plain brass band
    rb = bpy.data.objects["Rail Brass Band"]
    parts.remove(rb)
    bpy.data.objects.remove(rb)

    fx0, fx1, fy0, fy1 = PANEL_F
    pw, ph = fx1 - fx0, fy1 - fy0
    sx0, sx1, sy0, sy1 = SUN
    apron = bpy.data.materials.new("Wood Apron")
    build_wood(apron, "x", [
        dict(name="panel", origin=(fx0, fy0, 0), U=(1 / pw, 0, 0), V=(0, 1 / ph, 0), normal=(0, 0, -1)),
        dict(name="panel", origin=(PANEL_FR[1], fy0, 0), U=(-1 / pw, 0, 0), V=(0, 1 / ph, 0), normal=(0, 0, -1)),
        dict(name="sunburst", origin=(sx0, sy0, 0), U=(1 / (sx1 - sx0), 0, 0), V=(0, 1 / (sy1 - sy0), 0),
             normal=(0, 0, -1)),
    ])
    give("Apron", apron)
    rail_tile = fit_info["chatgpt"]["rail_tile"]          # rebuilt per variant by set_variant (the tile length)
    rail = bpy.data.materials.new("Wood Rail")
    build_wood(rail, "x", [dict(name="rail", origin=(CX, RAIL_Y[0], 0), U=(1 / rail_tile, 0, 0),
                                V=(0, 1 / (RAIL_Y[1] - RAIL_Y[0]), 0), normal=(0, 0, -1), repeat=True,
                                mirror_u=True, gap_u=RAIL_GAP / rail_tile)])
    give("Rail", rail)
    cz0, cz1 = CHEEK_Z
    ch = CHEEK_Y[1] - CHEEK_Y[0]
    for side, normal, origin_z, sgn, img in (("L", (-1, 0, 0), cz1, -1, "cheek_flipped"),
                                             ("R", (1, 0, 0), cz0, 1, "cheek")):
        m = bpy.data.materials.new(f"Wood Cheek {side}")
        build_wood(m, "z", [dict(name=img, origin=(0, CHEEK_Y[0], origin_z), U=(0, 0, sgn / (cz1 - cz0)),
                                 V=(0, 1 / ch, 0), normal=normal)])
        give(f"Cheek {side}", m)
    for side, lx in zip("LR", LEG_X):
        for end, lz in zip(("Front", "Back"), LEG_Z):
            wid, ly0, ly1 = fit_info["chatgpt"]["leg"]
            m = bpy.data.materials.new(f"Wood Leg {side} {end}")
            V = (0, 1 / (ly1 - ly0), 0)
            build_wood(m, "y", [dict(name="leg", tag=(lx, lz, i), normal=nrm, **leg_face(lx, lz, i, wid, ly0, ly1))
                                for i, nrm in enumerate(((0, 0, -1), (1, 0, 0), (0, 0, 1), (-1, 0, 0)))])
            give(f"Leg {side} {end}", m)


def set_variant(choice):
    """choice: {ornament: 'chatgpt' | 'code'}. Swaps the pictures, and the placements that depend on the picture
    (the rail's repeat length, the leg ornament's size)."""
    for pj in projections:
        key = "cheek" if pj["name"].startswith("cheek") else pj["name"]
        v = choice[key]
        pj["tex"].image = images[v][pj["name"]]
        if key == "rail":
            t = fit_info[v]["rail_tile"]
            pj["du"].inputs[1].default_value = tuple(B(1 / t, 0, 0))
            pj["gap"].inputs[1].default_value = RAIL_GAP / t
        elif key == "leg":
            lx, lz, i = pj["tag"]
            f = leg_face(lx, lz, i, *fit_info[v]["leg"])
            pj["sub"].inputs[1].default_value = tuple(B(*f["origin"]))
            pj["du"].inputs[1].default_value = tuple(B(*f["U"]))
            pj["dv"].inputs[1].default_value = tuple(B(*f["V"]))


if a.look == "material":
    choice = {k: "chatgpt" for k in ORNAMENTS}
    for item in filter(None, a.variant.split(",")):
        if "=" in item:
            k, v = item.split("=")
            choice[k.strip()] = v.strip()
        else:
            choice = {k: item.strip() for k in ORNAMENTS}
    set_variant(choice)

# ---------------------------------------------------------------- stats
deps = bpy.context.evaluated_depsgraph_get()
tris = 0
for ob in parts:
    me = ob.evaluated_get(deps).to_mesh()
    tris += sum(len(p.vertices) - 2 for p in me.polygons)
    ob.evaluated_get(deps).to_mesh_clear()
print(f"[bells_piano] {len(parts)} parts, about {tris} triangles; "
      f"case {XR - XL:.3f} m wide, {DECK_END + FRONT:.3f} m deep, cheeks {a.cheek_front}-{a.cheek_back} m above the keys")

# ---------------------------------------------------------------- preview set
white = material("Preview White Key", (0.85, 0.85, 0.83), 0.35)
black = material("Preview Black Key", (0.02, 0.02, 0.02), 0.3)
floor_m = material("Preview Floor", (0.16, 0.16, 0.17), 0.6)
ww = W / 52
for i in range(52):
    box(f"White {i}", i * ww + 0.0005, (i + 1) * ww - 0.0005, -0.02, 0.0, 0.0, KEY_LEN, white, bevel=0.001,
        segments=1, col=prev_col)
    if "ABCDEFG"[i % 7] in "ACDFG" and i < 51:
        bx = (i + 1) * ww
        box(f"Black {i}", bx - 0.0068, bx + 0.0068, 0.0, 0.012, KEY_LEN - 0.095, KEY_LEN, black, bevel=0.0015,
            segments=2, col=prev_col)
box("Floor", -3, 4.5, L - 0.02, L, -3, 6, floor_m, bevel=0, col=prev_col)

world = bpy.data.worlds.new("Studio")
world.use_nodes = True
world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.035, 0.035, 0.04, 1)
world.node_tree.nodes["Background"].inputs["Strength"].default_value = 1.0
scene.world = world


def area(name, pos, target, energy, size, color=(1, 1, 1)):
    lt = bpy.data.lights.new(name, "AREA")
    lt.energy, lt.size, lt.color = energy, size, color
    ob = bpy.data.objects.new(name, lt)
    prev_col.objects.link(ob)
    ob.location = pos
    ob.rotation_euler = (target - pos).to_track_quat("-Z", "Y").to_euler()


mid = B(CX, -0.25, 0.25)
area("Key Light", B(-1.0, 1.3, -1.2), mid, 120, 1.6, (1.0, 0.96, 0.9))
area("Fill Light", B(2.4, 0.6, -0.8), mid, 40, 2.0, (0.85, 0.9, 1.0))
area("Rim Light", B(0.4, 1.4, 1.8), mid, 60, 1.5)

engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
scene.render.engine = next(e for e in ("BLENDER_EEVEE", "BLENDER_EEVEE_NEXT", "CYCLES") if e in engines)
if scene.render.engine == "CYCLES":
    scene.cycles.samples = 64
else:
    scene.eevee.taa_render_samples = 48
scene.view_settings.view_transform = "AgX"
os.makedirs(a.previews, exist_ok=True)

cams = {}


def camera(name, eye, target, lens):
    cam = bpy.data.objects.new(name, bpy.data.cameras.new(name))
    cam.data.lens = lens
    cam.data.clip_start = 0.01
    prev_col.objects.link(cam)
    cam.location = eye
    cam.rotation_euler = (target - eye).to_track_quat("-Z", "Y").to_euler()
    cams[name] = cam
    return cam


# from the seat (the Quest recording looks about 30 deg down, ~80 deg tall), like ChatGPT's first picture; 3/4 from
# front left above, like its second; straight from the side (the cheek's swoop) and from the front (the apron)
camera("bells_piano_seat", B(CX, 0.46, -0.33), B(CX, -0.10, 0.40), 16)
camera("bells_piano_34", B(-0.85, 0.75, -1.55), B(CX - 0.05, -0.28, 0.22), 30)
camera("bells_piano_side", B(-1.9, -0.25, 0.27), B(0.0, -0.25, 0.27), 35)
camera("bells_piano_front", B(CX, -0.15, -2.6), B(CX, -0.32, 0.2), 32)
scene.camera = cams["bells_piano_34"]

os.makedirs(os.path.dirname(a.blend), exist_ok=True)
bpy.ops.wm.save_as_mainfile(filepath=a.blend)
print("[bells_piano] saved", a.blend)

def save_png_rgb(path, rgb):
    import struct
    import zlib
    h, w, _ = rgb.shape
    d = (np.clip(rgb, 0, 1) * 255 + 0.5).astype(np.uint8)
    raw = b"".join(b"\x00" + d[i].tobytes() for i in range(h))

    def chunk(t, b):
        return struct.pack(">I", len(b)) + t + b + struct.pack(">I", zlib.crc32(t + b) & 0xFFFFFFFF)
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 2, 0, 0, 0)) +
                chunk(b"IDAT", zlib.compress(raw, 6)) + chunk(b"IEND", b""))


if a.look == "material" and not a.no_render and not a.no_compare:
    # the same close-ups with ChatGPT's ornaments (left) and the code ones (right)
    cmp_cams = {
        "cmp_apron": camera("cmp_apron", B(CX, -0.19, -1.05), B(CX, -0.19, 0.0), 35),
        "cmp_cheek": camera("cmp_cheek", B(-0.55, 0.05, -0.12), B(XL, -0.04, 0.29), 30),
        "cmp_leg": camera("cmp_leg", B(LEG_X[0] - 0.22, -0.20, LEG_Z[0] - 0.42), B(LEG_X[0], -0.28, LEG_Z[0]), 40),
    }
    for c in cmp_cams:
        cams.pop(c)
    scene.render.resolution_x, scene.render.resolution_y = 1100, 1000
    for cname, cam in cmp_cams.items():
        scene.camera = cam
        halves = []
        for v in ("chatgpt", "code"):
            set_variant({k: v for k in ORNAMENTS})
            path = os.path.join(a.previews, f"{cname}_{v}.png")
            scene.render.filepath = path
            bpy.ops.render.render(write_still=True)
            im = bpy.data.images.load(path)
            w_, h_ = im.size
            halves.append(np.array(im.pixels[:], np.float32).reshape(h_, w_, im.channels)[::-1, :, :3])
            bpy.data.images.remove(im)
            os.remove(path)
        gap = np.full((halves[0].shape[0], 12, 3), 0.9, np.float32)
        save_png_rgb(os.path.join(a.previews, cname + ".png"), np.concatenate([halves[0], gap, halves[1]], 1))
        print("[bells_piano] comparison:", os.path.join(a.previews, cname + ".png"))
    set_variant(choice)

if not a.no_render:
    for name, cam in cams.items():
        scene.camera = cam
        wide = name in ("bells_piano_34", "bells_piano_front", "bells_piano_side")
        scene.render.resolution_x, scene.render.resolution_y = (1440, 1000) if wide else (1200, 1200)
        scene.render.filepath = os.path.join(a.previews, name + ".png")
        bpy.ops.render.render(write_still=True)
        print("[bells_piano] preview:", scene.render.filepath)

if a.export:
    assert a.look == "material", "--export needs --look material"
    set_variant(choice)
    sys.path.insert(0, HERE)
    import bell_tower_piano_export
    bell_tower_piano_export.run(globals())
