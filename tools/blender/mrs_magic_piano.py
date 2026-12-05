"""
The Mrs Magic piano case: a vintage French painted piano (the concept's ivory case with gold trim and painted rose
garlands), built around the real Korg B2 keys. CLAY STAGE: shapes only, for review; the painted roses and gold
ornaments (ChatGPT pictures in D:/PianoMR Assets/MrsMagic/Ornaments/), the bake and the Unity export come later.
PAINTED STAGE (--look material, the default): mrs_magic_piano_look.py paints it; --export bakes it and exports the
FBX for Unity (menu Mrs Magic > Place Piano Case).

Run headless:
    "D:/Program Files/Blender Foundation/Blender 5.3/blender.exe" --background --factory-startup \
        --python tools/blender/mrs_magic_piano.py -- [--no-render]

Writes D:/PianoMR Assets/MrsMagic/PianoCase_Clay.blend (open it in Blender to look around) and clay previews to
tools/blender/previews/mrsmagic_piano_*.png.

Keyboard space (see CLAUDE.md), meters: origin = front-left corner of the lowest key's top surface, X along the keys,
Y up, Z away from the player. The same Korg B2 limits as Bell Tower's case (bell_tower_piano.py): keys open, cheeks
45 mm wide and at least 15 mm above the white keys beside the hands, the deck behind the keys 15 mm above them (the
note bars slide over it: the theme's streamHeight goes to 0.017), nothing smaller than the real piano.

Parts: a low deck with a rounded back edge; cheeks that roll at the front and rise in an S behind the keys, gold
along their tops, a gold rosette on their outer faces; the rail under the keys (the concept's painted key slip) with
gold beads above and below; a serpentine front apron with three moulded gold-framed panels and a gold shell at its
centre; scalloped side aprons; four cabriole legs on corner blocks with gold rosettes and gold shoes; a lyre with
three gold pedals. Material slots: Paint (cream), Gold, Felt.
"""
import argparse
import math
import os
import sys

import bmesh
import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ap = argparse.ArgumentParser()
ap.add_argument("--cheek-back", type=float, default=0.060, help="Cheek height along the deck, above the keys (m).")
ap.add_argument("--cheek-front", type=float, default=0.022, help="Cheek height beside the keys (m).")
ap.add_argument("--deck-depth", type=float, default=0.25,
                help="Deck behind the keys (m). 0.25, not Bell Tower's 0.45: more meadow right behind the keys, as in the concept.")
ap.add_argument("--floor", type=float, default=-0.74, help="Floor below the key tops (m).")
ap.add_argument("--look", choices=("material", "clay"), default="material",
                help="material: cream paint, gilding, pinstripes and the ornament pictures (mrs_magic_piano_look.py); "
                     "clay: shapes only.")
ap.add_argument("--ornaments", default="D:/PianoMR Assets/MrsMagic/Ornaments",
                help="Folder with the ChatGPT ornament pictures (1_garland.png ... 6_corner.png); missing ones are skipped.")
ap.add_argument("--export", action="store_true",
                help="Bake the look into one texture set (Environments/MrsMagic/Textures/PianoCase) and export the case "
                     "as Models/MrsMagic_PianoCase.fbx for Unity (bell_tower_piano_export.py does the work).")
ap.add_argument("--bake-size", type=int, default=4096, help="Texture size of the bake (AO is baked at half).")
ap.add_argument("--blend", default=None, help="Default: D:/PianoMR Assets/MrsMagic/PianoCase[_Clay].blend")
ap.add_argument("--previews", default=os.path.join(HERE, "previews"))
ap.add_argument("--no-render", action="store_true")
ap.add_argument("--export-clay", action="store_true",
                help="Also export the clay shapes as Models/MrsMagic_PianoCase.fbx (three submeshes: Paint, Gold, Felt) "
                     "so the case can be judged in the meadow (Unity: Mrs Magic > Place Piano Case).")
a = ap.parse_args(argv)
if a.blend is None:
    a.blend = "D:/PianoMR Assets/MrsMagic/PianoCase" + ("_Clay" if a.look == "clay" else "") + ".blend"
assert not (a.export_clay and a.look != "clay"), "--export-clay goes with --look clay"

# ---------------------------------------------------------------- dimensions (keyboard space)
W = 52 * 0.02352          # 88 keys = 52 white keys
KEY_LEN = 0.150
GAP = 0.0055              # outer keys to the cheeks (the passthrough hole's side margin; less flickers)
CHEEK_W = 0.045
DECK_TOP = 0.015
FRONT = 0.008             # case in front of the key fronts
SLIP_TOP = -0.014         # keys go down ~10 mm
KEYBED = -0.030
BOTTOM = -0.100           # underside of the case body
DECK_END = KEY_LEN + a.deck_depth
XL, XR = -GAP - CHEEK_W, W + GAP + CHEEK_W
CX = W / 2
L = a.floor

RAIL_TOP, RAIL_BOT = -0.022, -0.078    # the rail under the key slip (the concept's painted key slip band)
RAIL_FACE = -0.013
APRON_FACE = -0.004
BLOCK = 0.078                          # corner block (and leg top) width
BLOCK_BOT = -0.215
LEG_X = (XL + BLOCK / 2 + 0.004, XR - BLOCK / 2 - 0.004)
LEG_Z = (0.034, DECK_END - BLOCK / 2 - 0.004)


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


# clay colours: a warm pale clay for the cream paint, the gold parts a darker ochre so you can tell them apart
PAINT = material("Paint", (0.62, 0.58, 0.52), 0.6)
GOLD = material("Gold", (0.46, 0.33, 0.14), 0.45)
FELT = material("Felt", (0.30, 0.12, 0.12), 1.0)
parts = []


def new_object(name, bm, mat, bevel=0.002, segments=2, col=None, smooth_all=False):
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
    elif smooth_all:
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


def ring_plate(name, outer, inner, z0, z1, mat, **kw):
    """A flat frame facing the player: the band between two closed outlines with the same number of points."""
    bm = bmesh.new()
    n = len(outer)
    loops = [[bm.verts.new(B(x, y, z)) for x, y in pts] for pts, z in ((outer, z0), (inner, z0), (inner, z1),
                                                                       (outer, z1))]
    for k in range(4):
        A, C = loops[k], loops[(k + 1) % 4]
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new((A[i], A[j], C[j], C[i]))
    return new_object(name, bm, mat, **kw)


def lathe(name, prof, centre, axis, mat, n=24, **kw):
    """A profile [(r, h), ...] turned round an axis through centre (keyboard space): axis 'y' (upright) or 'x' / 'z'
    (lying, facing along that axis: h runs along it)."""
    bm = bmesh.new()
    cx, cy, cz = centre
    rings = []
    for r, h in prof:
        ring = []
        for i in range(n):
            c, s = r * math.cos(2 * math.pi * i / n), r * math.sin(2 * math.pi * i / n)
            p = {"y": (cx + c, cy + h, cz + s), "x": (cx + h, cy + c, cz + s), "z": (cx + c, cy + s, cz + h)}[axis]
            ring.append(bm.verts.new(B(*p)))
        rings.append(ring)
    for A, C in zip(rings, rings[1:]):
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new((A[i], A[j], C[j], C[i]))
    if prof[0][0] > 0:
        bm.faces.new(list(reversed(rings[0])))
    if prof[-1][0] > 0:
        bm.faces.new(rings[-1])
    return new_object(name, bm, mat, bevel=0, smooth_all=True, **kw)


def tube(name, pts, r, mat, n=10, caps=True, **kw):
    """A round rod along a polyline of keyboard-space points (radius r, or a list of radii)."""
    bm = bmesh.new()
    pts = [Vector(p) for p in pts]
    rs = r if isinstance(r, (list, tuple)) else [r] * len(pts)
    rings = []
    prev_n = None
    for i, p in enumerate(pts):
        t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        if prev_n is None:
            up = Vector((0, 1, 0)) if abs(t.y) < 0.9 else Vector((1, 0, 0))
            prev_n = (up - t * up.dot(t)).normalized()
        else:
            prev_n = (prev_n - t * prev_n.dot(t)).normalized()       # parallel transport: no twisting
        bn = t.cross(prev_n)
        rings.append([bm.verts.new(B(*(p + rs[i] * (math.cos(2 * math.pi * k / n) * prev_n +
                                                    math.sin(2 * math.pi * k / n) * bn))))
                      for k in range(n)])
    for A, C in zip(rings, rings[1:]):
        for k in range(n):
            j = (k + 1) % n
            bm.faces.new((A[k], A[j], C[j], C[k]))
    if caps:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])
    return new_object(name, bm, mat, bevel=0, smooth_all=True, **kw)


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


def rounded_rect(x0, x1, y0, y1, r, n=6):
    """Outline of a rectangle with rounded corners, counter-clockwise, 4 * (n + 1) points."""
    pts = []
    for cx, cy, a0 in ((x1 - r, y0 + r, -90), (x1 - r, y1 - r, 0), (x0 + r, y1 - r, 90), (x0 + r, y0 + r, 180)):
        for i in range(n + 1):
            t = math.radians(a0 + 90 * i / n)
            pts.append((cx + r * math.cos(t), cy + r * math.sin(t)))
    return pts


def smooth(t):
    t = min(max(t, 0.0), 1.0)
    return t * t * (3 - 2 * t)


def spline(keys, s):
    """Catmull-Rom through [(s, value), ...] (s increasing), clamped at the ends."""
    if s <= keys[0][0]:
        return keys[0][1]
    if s >= keys[-1][0]:
        return keys[-1][1]
    i = max(k for k in range(len(keys) - 1) if keys[k][0] <= s)
    s0, v0 = keys[max(i - 1, 0)]
    s1, v1 = keys[i]
    s2, v2 = keys[i + 1]
    s3, v3 = keys[min(i + 2, len(keys) - 1)]
    t = (s - s1) / (s2 - s1)
    m1 = (v2 - v0) / (s2 - s0) * (s2 - s1)
    m2 = (v3 - v1) / (s3 - s1) * (s2 - s1)
    return (2 * t ** 3 - 3 * t ** 2 + 1) * v1 + (t ** 3 - 2 * t ** 2 + t) * m1 + \
        (-2 * t ** 3 + 3 * t ** 2) * v2 + (t ** 3 - t ** 2) * m2


def rosette(name, x, y, z, r, facing, petals=8):
    """A small gold rosette (a domed button with a ring of petals) on a face looking along `facing` (keyboard
    space, e.g. (0, 0, -1) = towards the player), its back at z (or x) on that face."""
    ax = "z" if facing[2] else "x"
    sgn = facing[2] or facing[0]
    k = sgn                                           # h runs out of the face, towards the viewer
    prof = [(r * 0.98, 0.0), (r, k * 0.0015), (r * 0.85, k * 0.0035), (r * 0.55, k * 0.0045), (r * 0.5, k * 0.0045),
            (r * 0.42, k * 0.0065), (r * 0.25, k * 0.0085), (0.0, k * 0.0092)]
    lathe(name, prof, (x, y, z), ax, GOLD, n=petals * 4)


# ---------------------------------------------------------------- the case body
# Deck behind the keys, between the cheeks (the note bars slide over it), its back edge rounded.
r_back = 0.012
deck_profile = [(KEY_LEN, BOTTOM), (DECK_END, BOTTOM)] + \
    [(DECK_END - r_back + r_back * math.cos(math.radians(90 * i / 6)),
      DECK_TOP - r_back + r_back * math.sin(math.radians(90 * i / 6))) for i in range(7)] + [(KEY_LEN, DECK_TOP)]
prism("Deck", deck_profile, XL + CHEEK_W - 0.002, XR - CHEEK_W + 0.002, PAINT)

# Cheeks: rolled at the front beside the keys, rising in an S behind them, level along the deck, rounded down at
# the back.
lo, hi = a.cheek_front, a.cheek_back
z_s0, z_s1 = KEY_LEN - 0.03, KEY_LEN + 0.17       # where the S starts and ends
r_end = 0.035                                     # the rounded back end
top = []
for i in range(48):                               # back to front along the top
    z = (DECK_END - r_end) - ((DECK_END - r_end) - (-FRONT + 0.016)) * i / 47
    top.append((z, lo + (hi - lo) * smooth((z - z_s0) / (z_s1 - z_s0))))
back_round = [(DECK_END - r_end + r_end * math.sin(math.radians(90 * i / 8)),
               hi - r_end + r_end * math.cos(math.radians(90 * i / 8))) for i in range(7, 0, -1)]
r_roll = 0.016                                    # the rolled front end
roll = [(-FRONT + r_roll - r_roll * math.sin(math.radians(90 * i / 8)),
         lo - r_roll + r_roll * math.cos(math.radians(90 * i / 8))) for i in range(1, 9)]
edge = back_round + top + roll                    # the top edge, back to front
cheek_profile = [(-FRONT, BOTTOM), (DECK_END, BOTTOM), (DECK_END, hi - r_end)] + edge
for side, x0 in (("L", XL), ("R", XR - CHEEK_W)):
    prism(f"Cheek {side}", cheek_profile, x0, x0 + CHEEK_W, PAINT, bevel=0.005, segments=3)
    # a gold edge along the cheek's top, a little wider than the cheek and standing 1 mm proud of the paint all
    # along (so no gold face lies in the same plane as a painted one; that flickers)
    cap_n = []
    for i in range(len(edge)):
        (z0, y0), (z1, y1) = edge[max(i - 1, 0)], edge[min(i + 1, len(edge) - 1)]
        tz, ty = z1 - z0, y1 - y0
        ln = math.hypot(tz, ty)
        cap_n.append((ty / ln, -tz / ln))           # outward
    cap_profile = [(z + nz * 0.001, y + ny * 0.001) for (z, y), (nz, ny) in zip(edge, cap_n)] + \
        [(z - nz * 0.004, y - ny * 0.004) for (z, y), (nz, ny) in reversed(list(zip(edge, cap_n)))]
    prism(f"Cheek {side} Gold Edge", cap_profile, x0 - 0.0015, x0 + CHEEK_W + 0.0015, GOLD, bevel=0.0015)
    # a gold rosette on the outer face, near the front
    xo, facing = (XL, (-1, 0, 0)) if side == "L" else (XR, (1, 0, 0))
    rosette(f"Cheek {side} Rosette", xo, -0.042, 0.03, 0.016, facing)

# Key bed and key slip between the cheeks (under and in front of the keys).
prism("Key Bed", [(-FRONT, BOTTOM), (KEY_LEN, BOTTOM), (KEY_LEN, KEYBED), (0.0, KEYBED), (0.0, SLIP_TOP),
                  (-FRONT, SLIP_TOP)], -GAP - 0.001, W + GAP + 0.001, PAINT)
box("Felt", 0.0, W, 0.0005, 0.0055, KEY_LEN - 0.0015, KEY_LEN, FELT, bevel=0.0)

# The rail under the key slip, the full width: the band the concept paints with roses round a gold cartouche. Gold
# beads along its top and bottom edges, a rounded lip below.
# 1 mm inside the cheeks' outer faces: a face flush with them flickers (and bakes dark there)
box("Rail", XL + 0.001, XR - 0.001, RAIL_BOT + 0.006, RAIL_TOP, RAIL_FACE, 0.10, PAINT, bevel=0.0025)
lip = [(0.10, RAIL_BOT), (RAIL_FACE - 0.002, RAIL_BOT)] + \
    [(RAIL_FACE - 0.002 - 0.0065 * math.sin(math.radians(90 * i / 6)),
      RAIL_BOT + 0.0065 - 0.0065 * math.cos(math.radians(90 * i / 6))) for i in range(7)] + \
    [(RAIL_FACE - 0.0085, RAIL_BOT + 0.008), (0.10, RAIL_BOT + 0.008)]
prism("Rail Lip", lip, XL + 0.001, XR - 0.001, PAINT, bevel=0.0015)
for nm, y in (("Top", RAIL_TOP - 0.0035), ("Bottom", RAIL_BOT + 0.0115)):
    tube(f"Rail Bead {nm}", [(XL + 0.008, y, RAIL_FACE + 0.0005), (XR - 0.008, y, RAIL_FACE + 0.0005)], 0.0022, GOLD,
         n=10)

# ---------------------------------------------------------------- under the case: aprons and corner blocks
AX0, AX1 = LEG_X[0] + BLOCK / 2 - 0.004, LEG_X[1] - BLOCK / 2 + 0.004
HALF = (AX1 - AX0) / 2


def apron_bottom(x):
    """The front apron's serpentine lower edge: a C dropping off each corner block, a long rising sweep, and a deep
    curve down to the shell in the middle."""
    t = abs(x - CX) / HALF
    return (-0.172 - 0.075 * math.exp(-(t / 0.24) ** 2) - 0.03 * math.exp(-((t - 0.97) / 0.07) ** 2)
            + 0.012 * math.exp(-((t - 0.62) / 0.2) ** 2))


A_TOP = RAIL_BOT
xs = [AX0 + (AX1 - AX0) * i / 160 for i in range(161)]
plate("Apron", [(AX1, A_TOP), (AX0, A_TOP)] + [(x, apron_bottom(x)) for x in xs], APRON_FACE, 0.022, PAINT,
      bevel=0.004, segments=3)
# a gold bead following the apron's lower edge
tube("Apron Bead", [(x, apron_bottom(x) + 0.0045, APRON_FACE - 0.0002) for x in xs], 0.0026, GOLD, n=10)

# three moulded panels on the apron, each in a raised gold frame
P_TOP = A_TOP - 0.018
fw, fz0, fz1 = 0.0055, APRON_FACE - 0.003, APRON_FACE + 0.001


def panel_bottom(x0, x1):
    return max(apron_bottom(x0 + (x1 - x0) * i / 40) for i in range(41)) + 0.02


centre_w = 0.42
panels = [("Centre", CX - centre_w / 2, CX + centre_w / 2)]
side_w = (HALF - centre_w / 2 - 0.035 - 0.05)
panels += [("L", AX0 + 0.05, AX0 + 0.05 + side_w), ("R", AX1 - 0.05 - side_w, AX1 - 0.05)]
for nm, x0, x1 in panels:
    y0 = panel_bottom(x0, x1)
    r = 0.014
    ring_plate(f"Apron Panel {nm} Frame", rounded_rect(x0, x1, y0, P_TOP, r), rounded_rect(x0 + fw, x1 - fw, y0 + fw,
               P_TOP - fw, r - fw), fz0, fz1, GOLD, bevel=0.0012, segments=2)

# the gold shell hanging over the middle of the apron's lower edge
sy = apron_bottom(CX) + 0.028
shell = []
for i in range(73):
    th = math.radians(200 + 140 * i / 72)                        # fanning downwards
    rr = 0.042 * (1 + 0.07 * math.cos(9 * (th - math.radians(270))))
    shell.append((CX + rr * math.cos(th), sy + rr * math.sin(th)))
plate("Apron Shell", [(CX, sy + 0.006)] + shell, APRON_FACE - 0.006, APRON_FACE + 0.004, GOLD, bevel=0.0015)
for k in range(9):
    th = math.radians(212 + 116 * k / 8)
    tube(f"Apron Shell Rib {k}", [(CX + 0.006 * math.cos(th), sy + 0.006 * math.sin(th), APRON_FACE - 0.0062),
                                  (CX + 0.04 * math.cos(th), sy + 0.04 * math.sin(th), APRON_FACE - 0.0062)],
         [0.0012, 0.0024], GOLD, n=8)
rosette("Apron Shell Boss", CX, sy + 0.002, APRON_FACE - 0.006, 0.011, (0, 0, -1), petals=6)

# side aprons (between the front and back blocks) and the back apron: plainer scallops
SZ0, SZ1 = LEG_Z[0] + BLOCK / 2 - 0.004, LEG_Z[1] - BLOCK / 2 + 0.004


def side_bottom(z):
    t = abs(z - (SZ0 + SZ1) / 2) / ((SZ1 - SZ0) / 2)
    return -0.165 - 0.04 * math.exp(-(t / 0.3) ** 2) - 0.02 * math.exp(-((t - 0.97) / 0.07) ** 2)


zs = [SZ0 + (SZ1 - SZ0) * i / 100 for i in range(101)]
side_profile = [(SZ0, BOTTOM + 0.005)] + [(z, side_bottom(z)) for z in zs] + [(SZ1, BOTTOM + 0.005)]
for side, x0 in (("L", XL + 0.006), ("R", XR - 0.026)):
    prism(f"Side Apron {side}", side_profile, x0, x0 + 0.02, PAINT, bevel=0.004, segments=3)
    xo = x0 - 0.0002 if side == "L" else x0 + 0.0202
    tube(f"Side Apron {side} Bead", [(xo, side_bottom(z) + 0.0045, z) for z in zs], 0.0024, GOLD, n=10)
box("Back Apron", AX0, AX1, -0.165, BOTTOM + 0.005, DECK_END - 0.03, DECK_END - 0.01, PAINT, bevel=0.003)

# corner blocks under the case corners, the legs' tops, with a gold rosette on each outer face
for side, lx in zip("LR", LEG_X):
    for end, lz in zip(("Front", "Back"), LEG_Z):
        h = BLOCK / 2
        square_loft(f"Block {side} {end}", lx, lz, [(BOTTOM + 0.004, h), (BLOCK_BOT + 0.012, h),
                                                     (BLOCK_BOT + 0.012, h - 0.002), (BLOCK_BOT, h - 0.006)],
                    PAINT, bevel=0.004, segments=3)
        yc = (BOTTOM + BLOCK_BOT + 0.012) / 2
        faces = [((0, 0, -1), (lx, yc, lz - h))] if end == "Front" else [((0, 0, 1), (lx, yc, lz + h))]
        faces.append(((-1, 0, 0), (lx - h, yc, lz)) if side == "L" else ((1, 0, 0), (lx + h, yc, lz)))
        for k, (f, (px, py, pz)) in enumerate(faces):
            rosette(f"Block {side} {end} Rosette {k}", px, py, pz, 0.017, f)

# ---------------------------------------------------------------- cabriole legs
# The spine bows out along the corner's diagonal at the knee, in at the ankle, and out again into the foot; the
# section is a rounded square turned 45 degrees (an edge facing out along the diagonal), thinning to the ankle.
OFF = [(0.0, 0.0), (0.12, 0.030), (0.32, 0.020), (0.62, -0.010), (0.84, -0.022), (0.93, -0.010), (1.0, 0.014)]
HW = [(0.0, 0.036), (0.1, 0.038), (0.35, 0.027), (0.7, 0.018), (0.85, 0.0155), (0.93, 0.021), (0.975, 0.029),
      (1.0, 0.027)]
LEG_TOP, FOOT = BLOCK_BOT, L
NS, NR = 64, 32


def leg(name, lx, lz, dx, dz):
    bm = bmesh.new()
    d = Vector((dx, 0, dz)).normalized()
    side = Vector((-d.z, 0, d.x))
    rings = []
    for i in range(NS + 1):
        s = i / NS
        y = LEG_TOP + (FOOT - LEG_TOP) * s
        o = spline(OFF, s)
        hw = spline(HW, s)
        c = Vector((lx, y, lz)) + d * o
        ring = []
        for k in range(NR):
            th = 2 * math.pi * k / NR
            cu, su = math.cos(th), math.sin(th)
            p = 3.0                                                   # superellipse: a softened square
            ru = math.copysign(abs(cu) ** (2 / p), cu)
            rv = math.copysign(abs(su) ** (2 / p), su)
            # the square turned 45 degrees in the leg's (d, side) frame
            u, v = (ru - rv) * 0.7071, (ru + rv) * 0.7071
            pt = c + d * (u * hw * 1.18) + side * (v * hw)
            ring.append(bm.verts.new(B(pt.x, pt.y, pt.z)))
        rings.append(ring)
    for A, C in zip(rings, rings[1:]):
        for k in range(NR):
            j = (k + 1) % NR
            bm.faces.new((A[k], C[k], C[j], A[j]))
    bm.faces.new(rings[0])
    bm.faces.new(list(reversed(rings[-1])))
    new_object(name, bm, PAINT, bevel=0, smooth_all=True)
    # a gold shoe round the foot
    s0 = 0.955
    y0 = LEG_TOP + (FOOT - LEG_TOP) * s0
    c0 = Vector((lx, 0, lz)) + d * spline(OFF, 1.0)
    dy = FOOT - y0                                   # negative: down to the floor
    lathe(name + " Shoe", [(0.0, 0.003), (0.029, 0.003), (0.0315, 0.0), (0.033, dy * 0.5), (0.0325, dy + 0.003),
                           (0.031, dy), (0.0, dy)], (c0.x, y0, c0.z), "y", GOLD, n=32)


for side, lx, dx in (("L", LEG_X[0], -1), ("R", LEG_X[1], 1)):
    for end, lz, dz in (("Front", LEG_Z[0], -1), ("Back", LEG_Z[1], 1)):
        leg(f"Leg {side} {end}", lx, lz, dx, dz)

# ---------------------------------------------------------------- lyre and pedals
# A lyre from the apron's middle down to a pedal box on the floor: two curved arms with gold strings between them,
# three gold pedals in front.
PB0, PB1 = L + 0.012, L + 0.075
PY = L + 0.045
LZ = 0.05
box("Pedal Box", CX - 0.095, CX + 0.095, PB0, PB1, LZ - 0.04, LZ + 0.04, PAINT, bevel=0.006, segments=3)
for sgn in (-1, 1):
    lathe(f"Pedal Box Foot {'LR'[sgn > 0]}", [(0.0, 0.0), (0.016, 0.0), (0.017, -0.004), (0.014, -(PB0 - L)),
                                              (0.0, -(PB0 - L))], (CX + sgn * 0.075, PB0, LZ), "y", GOLD, n=24)
ly0, ly1 = PB1, apron_bottom(CX) + 0.03                       # lyre bottom and top
arms = {}
for sgn in (-1, 1):
    pts = []
    for i in range(41):
        s = i / 40
        y = ly0 + (ly1 - ly0) * s
        w = 0.022 + 0.05 * math.sin(math.pi * min(1.0, s * 1.15)) ** 1.3
        pts.append((CX + sgn * w, y, LZ))
    arms[sgn] = pts
    tube(f"Lyre Arm {'LR'[sgn > 0]}", pts, [0.010 - 0.003 * math.sin(math.pi * i / 40) for i in range(41)], PAINT, n=14)
for k, dx in enumerate((-0.012, 0.0, 0.012)):
    tube(f"Lyre String {k}", [(CX + dx, ly0 + 0.02, LZ), (CX + dx, ly1 - 0.05, LZ)], 0.0018, GOLD, n=8)
box("Lyre Bar Bottom", CX - 0.04, CX + 0.04, ly0 + 0.012, ly0 + 0.024, LZ - 0.008, LZ + 0.008, GOLD, bevel=0.002)
box("Lyre Bar Top", CX - 0.032, CX + 0.032, ly1 - 0.058, ly1 - 0.046, LZ - 0.008, LZ + 0.008, GOLD, bevel=0.002)
for i, dx in enumerate((-0.045, 0.0, 0.045)):
    x = CX + dx
    prof = [(LZ - 0.03, PY - 0.010), (-0.07, PY - 0.020), (-0.08, PY - 0.016), (-0.08, PY - 0.008),
            (-0.07, PY - 0.005), (LZ - 0.03, PY + 0.002)]
    prism(f"Pedal {i}", prof, x - 0.012, x + 0.012, GOLD, bevel=0.003)

# ---------------------------------------------------------------- the look
if a.look == "material":
    sys.path.insert(0, HERE)
    import mrs_magic_piano_look as look
    spots = look.run(globals())
    look.build_gold(GOLD)
    look.build_paint(PAINT, B, "x")

    def painted(mat_name, obj_names, grain, areas):
        m = bpy.data.materials.new(mat_name)
        look.build_paint(m, B, grain, areas, spots["images"])
        for n in obj_names:
            ob = bpy.data.objects[n]
            ob.data.materials.clear()
            ob.data.materials.append(m)

    painted("Paint Deck", ["Deck"], "x", spots["deck"])
    painted("Paint Cheek L", ["Cheek L"], "z", spots["cheek"]["L"])
    painted("Paint Cheek R", ["Cheek R"], "z", spots["cheek"]["R"])
    painted("Paint Rail", ["Rail"], "x", spots["rail"])
    painted("Paint Apron", ["Apron"], "x", spots["apron"])
    painted("Paint Legs", [o.name for o in parts if o.name.startswith("Leg ") and o.name.count(" ") == 2], "y", [])

# ---------------------------------------------------------------- stats
deps = bpy.context.evaluated_depsgraph_get()
tris = 0
for ob in parts:
    me = ob.evaluated_get(deps).to_mesh()
    tris += sum(len(p.vertices) - 2 for p in me.polygons)
    ob.evaluated_get(deps).to_mesh_clear()
print(f"[mrsmagic_piano] {len(parts)} parts, about {tris} triangles; case {XR - XL:.3f} m wide, "
      f"{DECK_END + FRONT:.3f} m deep, cheeks {a.cheek_front}-{a.cheek_back} m above the keys")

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
world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.16, 0.15, 0.15, 1)   # something for gold to reflect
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


def camera(name, eye, target, lens=None, vfov=None):
    cam = bpy.data.objects.new(name, bpy.data.cameras.new(name))
    if vfov:
        cam.data.sensor_fit = "VERTICAL"
        cam.data.angle = math.radians(vfov)
    else:
        cam.data.lens = lens
    cam.data.clip_start = 0.01
    prev_col.objects.link(cam)
    cam.location = eye
    cam.rotation_euler = (target - eye).to_track_quat("-Z", "Y").to_euler()
    cams[name] = cam
    return cam


# from the seat like the Quest recording (eye 46 cm over the keys and 33 cm in front, 30 deg down, 80 deg tall);
# 3/4 from front left above; straight from the side (the cheek's S and the legs); from the front (the apron)
eye = B(CX, 0.46, -0.33)
camera("mrsmagic_piano_seat", eye, eye + B(0, -math.sin(math.radians(30)), math.cos(math.radians(30))), vfov=80)
camera("mrsmagic_piano_34", B(-0.85, 0.75, -1.55), B(CX - 0.05, -0.28, 0.22), 30)
camera("mrsmagic_piano_side", B(-1.9, -0.3, 0.29), B(0.0, -0.3, 0.29), 35)
camera("mrsmagic_piano_front", B(CX, -0.2, -2.6), B(CX, -0.34, 0.2), 32)
camera("mrsmagic_piano_detail", B(-0.25, 0.02, -0.42), B(0.12, -0.12, 0.05), 35)
scene.camera = cams["mrsmagic_piano_34"]

os.makedirs(os.path.dirname(a.blend), exist_ok=True)
bpy.ops.wm.save_as_mainfile(filepath=a.blend)
print("[mrsmagic_piano] saved", a.blend)

if not a.no_render:
    for name, cam in cams.items():
        scene.camera = cam
        wide = name in ("mrsmagic_piano_34", "mrsmagic_piano_front", "mrsmagic_piano_side", "mrsmagic_piano_detail")
        scene.render.resolution_x, scene.render.resolution_y = (1440, 1000) if wide else (1200, 1200)
        scene.render.filepath = os.path.join(a.previews, name + ".png")
        bpy.ops.render.render(write_still=True)
        print("[mrsmagic_piano] preview:", scene.render.filepath)

if a.export_clay:
    # one mesh: copies of all the parts with their bevels applied, material slots in the order Paint, Gold, Felt
    # (Unity gets no material names: MrsMagicPiano.cs assigns its materials by submesh index)
    for ob in parts:
        ob.hide_set(False)
    bpy.ops.object.select_all(action="DESELECT")
    for ob in parts:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.duplicate()
    bpy.ops.object.convert(target="MESH")
    bpy.ops.object.join()
    case = bpy.context.view_layer.objects.active
    case.name = case.data.name = "PianoCase"
    slots = [sl.material.name for sl in case.material_slots]
    assert slots == ["Paint", "Gold", "Felt"], slots
    # turned half round about Z so Unity's (-x, z, -y) import comes out as keyboard space
    case.rotation_euler = (0, 0, math.pi)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
    repo = os.path.dirname(os.path.dirname(HERE))
    fbx_out = os.path.join(repo, "PianoMR", "Assets", "PianoMR", "Models", "MrsMagic_PianoCase.fbx")
    bpy.ops.object.select_all(action="DESELECT")
    case.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=fbx_out, use_selection=True, object_types={"MESH"},
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
        axis_forward="-Z", axis_up="Y", use_mesh_modifiers=True, mesh_smooth_type="FACE",
        use_triangles=True, add_leaf_bones=False, bake_anim=False, path_mode="STRIP")
    print(f"[mrsmagic_piano] exported the clay case: {fbx_out} "
          f"({sum(len(p_.vertices) - 2 for p_ in case.data.polygons)} triangles)")

if a.export:
    assert a.look == "material", "--export needs --look material"
    EXPORT_ENV, EXPORT_FBX, EXPORT_MATERIAL = "MrsMagic", "MrsMagic_PianoCase.fbx", "M_MM_PianoCase"
    EXPORT_PREVIEWS = ("mrsmagic_piano_seat", "mrsmagic_piano_34")
    EXPORT_AO_SAMPLES = 128                                   # 48 left the porcelain speckled
    sys.path.insert(0, HERE)
    import bell_tower_piano_export
    bell_tower_piano_export.run(globals())
