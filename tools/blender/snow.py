"""
Builds the snowdrifts for the Bells of Moscow belfry and the tileable snow textures, exports them to Unity and
renders a preview from the recording angle.

    "D:/Program Files/Blender Foundation/Blender 5.3/blender.exe" --background --factory-startup \
        --python tools/blender/snow.py -- [--seed 4] [--no-render]

Outputs
    PianoMR/Assets/PianoMR/Models/Snowdrifts.fbx      Snowdrift_Left, Snowdrift_Right, built in Unity world space
                                                      (place the model at 0,0,0 with no rotation), plus three
                                                      overlays: SnowOverlay_Floor, _WallLeft, _WallRight (thin
                                                      see-through layers whose masks paint soft-edged snow)
    Environments/BellsOfMoscow/Textures/Snow/         SnowFloor_* (1024x2048) and SnowWall_* (2048x1024): colour
                                                      with the snow mask in alpha, normal, smoothness
    Environments/BellsOfMoscow/Textures/Snow/         Snow_BaseColor, Snow_Normal, Snow_MetSmooth (1 tile = 1 m;
                                                      sparse glints in the smoothness for the lantern light)

The drifts have a "pillow" profile: a full top rolling over into a bulging shoulder, then a thin apron that runs
out under the floor's snow layer (no step between pile and layer), with lumps and wind ripples in the surface. At the
arch the snow blown in is only the thin layer: a solid band of floor snow across the opening that breaks into patches.
The side drifts lie against the stone base along the side walls (its face at x = +-2.78; stonework.py) from behind the
player (z -3.3) to the pillars (z 7.0): up to ~0.45 m high, below the base's snowy top (0.5 m), 0.55-1.35 m wide,
a concave slope down onto the floor, uneven along their length, tapering out at both ends. UVs are world X/Z in meters, so the snow texture keeps its size.
"""
import argparse
import math
import os
import random
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Vector, noise

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
ENV = os.path.join(REPO, "PianoMR", "Assets", "PianoMR", "Environments", "BellsOfMoscow")
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ap = argparse.ArgumentParser()
ap.add_argument("--seed", type=float, default=4.0)
ap.add_argument("--tex", type=int, default=512)
ap.add_argument("--out", default=os.path.join(REPO, "PianoMR", "Assets", "PianoMR", "Models", "Snowdrifts.fbx"))
ap.add_argument("--textures", default=os.path.join(ENV, "Textures", "Snow"))
ap.add_argument("--previews", default=os.path.join(HERE, "previews"))
ap.add_argument("--no-render", action="store_true")
a = ap.parse_args(argv)

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene


def U(x, y, z):
    """Unity world -> Blender (the FBX export turns Blender (x, y, z) into Unity (-x, z, -y))."""
    return Vector((-x, -z, y))


def smooth01(v):
    v = max(0.0, min(1.0, v))
    return v * v * (3 - 2 * v)


# ---------------------------------------------------------------- the drifts
WALL, Z0, Z1 = 2.78, -3.3, 6.83    # the stone base's face (stonework.py); the pillar feet start at z 6.83
FOOT_IN = 2.28                       # the pillar feet's inner faces; they run from z 6.83 to the floor edge


def width(z, seed):
    """How far a drift reaches from the base onto the floor at z (its toe wiggles)."""
    return (0.95 + 0.38 * noise.noise(Vector((z * 0.33, seed, 0.3)))
            + 0.10 * noise.noise(Vector((z * 2.2, seed, 4.1))))


def taper(z):
    """The drifts fade in at the back and thin out only at the floor edge (they follow the base round the feet)."""
    return smooth01((z - Z0) / 1.4) * (0.35 + 0.65 * smooth01((8.0 - z) / 0.5))


def base_dist(ax, z):
    """Distance (m) from a floor point to the stone base on that side, with |x| = ax: the wall base strip, then the
    wider pillar foot. Negative inside the stone. A smooth minimum fills the inner corner where the foot steps out,
    the way snow fills a corner; round the foot's outer corner the distance rounds off, so the pile wraps round it."""
    def rect(x0, x1, z0, z1):
        cx, cz, hx, hz = (x0 + x1) / 2, (z0 + z1) / 2, (x1 - x0) / 2, (z1 - z0) / 2
        qx, qz = np.abs(ax - cx) - hx, np.abs(z - cz) - hz
        out = np.sqrt(np.maximum(qx, 0) ** 2 + np.maximum(qz, 0) ** 2)
        return out + np.minimum(np.maximum(qx, qz), 0)
    a_, b_ = rect(WALL, 3.1, -3.4, Z1), rect(FOOT_IN, 3.1, Z1, 8.0)
    k = 0.35
    hh = np.clip(0.5 + 0.5 * (b_ - a_) / k, 0, 1)
    return b_ * (1 - hh) + a_ * hh - k * hh * (1 - hh)


EDGE = 8.0          # the open floor edge under the arch
FRONT_X = 2.32      # the bank across the opening reaches into the pillar feet (their faces at x = +-2.28)


APRON = 0.4         # how far a drift's thin apron runs out past its bulge onto the floor


def pillow(W, h, n=20, start=-0.06, e=2.6, apron=APRON):
    """Cross-section of piled snow, (distance out, height): a full rounded top that rolls over into a bulging
    shoulder, then a thin apron that thins out to nothing under the floor's snow layer, so pile and layer meet
    without a step."""
    ys = 0.2                                                                    # the shoulder ends at 20% height
    th_max = math.acos(ys ** (e / 2))
    pts = []
    for k in range(n):
        th = th_max * k / (n - 1)
        pts.append((start + (W - start) * math.sin(th) ** (2 / e) / math.sin(th_max) ** (2 / e),
                    h * math.cos(th) ** (2 / e)))
    d0, y0 = pts[-1]
    for k in range(1, 9):                                                       # the apron
        t = k / 8
        pts.append((d0 + apron * t, y0 * (1 - t) ** 2.4 - 0.006 * t))           # ends just under the layer
    return pts


def relief(x, z, h):
    """Lumps, wind ripples and small bumps, stronger on deeper snow."""
    k = min(1.0, h / 0.3)
    return k * (0.085 * noise.noise(Vector((x * 1.1, z * 1.1, 2.0)))
                + 0.040 * noise.noise(Vector((x * 3.2, z * 1.6, 5.0)))
                + 0.015 * noise.noise(Vector((x * 9.0, z * 9.0, 8.0))))


def grid_object(name, rows):
    """A smooth mesh from rows of Unity-space points (all rows the same length), UVs = world X/Z in meters,
    turned to face up."""
    bm = bmesh.new(); uvl = bm.loops.layers.uv.new("UVMap")
    vs = [[bm.verts.new(U(*p)) for p in row] for row in rows]
    for j in range(len(rows) - 1):
        for i in range(len(rows[0]) - 1):
            q = (vs[j][i], vs[j][i + 1], vs[j + 1][i + 1], vs[j + 1][i])
            f = bm.faces.new(q); f.smooth = True
            for loop, (pj, pi) in zip(f.loops, ((j, i), (j, i + 1), (j + 1, i + 1), (j + 1, i))):
                px, _, pz = rows[pj][pi]
                loop[uvl].uv = (px, pz)
    bm.normal_update()
    if sum(f.normal.z * f.calc_area() for f in bm.faces) < 0:
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); scene.collection.objects.link(o)
    return o


def drift_rows(seed, nz):
    """Per z: reach, height, fullness and wander of the pile (they vary along the base so it reads as piled snow)."""
    zs_ = np.linspace(Z0, 8.0, nz)
    W = np.array([width(z, seed) for z in zs_])
    H = np.array([(0.30 + 0.15 * noise.noise(Vector((z * 0.5, seed + 7.1, 1.7)))
                   + 0.06 * noise.noise(Vector((z * 1.7, seed + 2.2, 0.4)))) * taper(z) for z in zs_])
    E = np.array([max(1.8, 2.6 + 0.9 * noise.noise(Vector((z * 0.8, seed + 4.4, 3.0)))) for z in zs_])
    Wob = np.array([relief(WALL, z * 1.3, 0.3) * 1.6 for z in zs_])
    return zs_, W, H, E, Wob


def drift(name, side, seed, cell=0.055):
    """The pile along one side's whole base, as a height field over the floor: its height at each point is the
    pillow profile of the distance to the base (along the wall, into the corner at the pillar foot, round the foot
    and along it to the floor edge). Quads that lie wholly under the floor snow layer are left out."""
    nz = int((8.0 - Z0) / cell) + 1
    zs_, W, H, E, Wob = drift_rows(seed, nz)
    axs = np.arange(0.75, 2.87, cell)
    rows = []
    for j, z in enumerate(zs_):
        prof = pillow(W[j], max(H[j], 0.004), e=E[j])
        pd = np.array([p_[0] for p_ in prof]); py = np.array([p_[1] for p_ in prof])
        dist = base_dist(axs, np.full_like(axs, z)) - Wob[j] * 0.5
        ys = np.interp(dist, pd, py, left=py[0], right=py[-1])
        row = []
        for ax, y in zip(axs, ys):
            x = side * ax
            if y > 0:
                y += relief(x, z, H[j]) * smooth01(y / (0.35 * max(H[j], 1e-3)))
            row.append((x, y, z))
        rows.append(row)
    # build, leaving out quads entirely under the layer
    bm = bmesh.new(); uvl = bm.loops.layers.uv.new("UVMap")
    vs = [[None] * len(axs) for _ in rows]
    def vert(j, i):
        if vs[j][i] is None:
            vs[j][i] = bm.verts.new(U(*rows[j][i]))
        return vs[j][i]
    for j in range(len(rows) - 1):
        for i in range(len(axs) - 1):
            ids = ((j, i), (j, i + 1), (j + 1, i + 1), (j + 1, i))
            if all(rows[a_][b_][1] < 0.0 for a_, b_ in ids):
                continue
            f = bm.faces.new([vert(a_, b_) for a_, b_ in ids]); f.smooth = True
            for loop, (a_, b_) in zip(f.loops, ids):
                loop[uvl].uv = (rows[a_][b_][0], rows[a_][b_][2])
    bm.normal_update()
    if sum(f.normal.z * f.calc_area() for f in bm.faces) < 0:
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); scene.collection.objects.link(o)
    return o


def front_width(x):
    return 1.45 + 0.40 * noise.noise(Vector((x * 0.5, 3.3, 7.0))) + 0.12 * noise.noise(Vector((x * 2.4, 1.1, 2.0)))


def front_height(x):
    return (0.19 + 0.06 * noise.noise(Vector((x * 0.6, 9.2, 1.0)))
            + 0.18 * math.exp(-(2.28 - abs(x)) / 0.35))                         # piled up against the pillar feet


def front_bank(name, nx=116):
    """Snow blown in through the arch, across the whole floor at the opening: a bank whose outer end is a cornice
    bulging out over the drop and curling down, and whose inner end rolls over like the side drifts."""
    rows = []
    for i in range(nx + 1):
        x = -FRONT_X + 2 * FRONT_X * i / nx
        h = front_height(x)
        cornice = [(0.02, -0.015), (-0.06, 0.22 * h), (-0.14, 0.50 * h), (-0.165, 0.76 * h), (-0.12, 0.94 * h),
                   (-0.04, 1.0 * h)]
        row = []
        for d, y in cornice + pillow(front_width(x), h, start=0.0)[1:]:
            z = EDGE - d
            if y > 0:
                y += relief(x, z, h) * smooth01(y / (0.35 * h))
            row.append((x, y, z))
        rows.append(row)
    return grid_object(name, rows)


snow_mat = bpy.data.materials.new("Snow")
left = drift("Snowdrift_Left", -1, a.seed)
right = drift("Snowdrift_Right", 1, a.seed + 21.0)
for o in (left, right):
    o.data.materials.append(snow_mat)
tris = sum(len(p.vertices) - 2 for o in (left, right) for p in o.data.polygons)
print(f"[snow] drift triangles: {tris}")

# ---------------------------------------------------------------- snow overlays: thin see-through layers on the floor
# and the side walls whose painted masks (below) put soft-edged snow where it would gather: fading out from the drifts'
# toes, in patches and flecks across the floor (fewer down the middle), blown in near the opening, clinging to the walls.
FLOOR_X, FLOOR_Z = (-3.1, 3.1), (-3.4, 8.0)
WALL_Y, WALL_Z = (0.5, 4.0), (-3.4, 6.83)
LIFT = 0.006                                          # above the stone, against z-fighting


def quad(name, corners, uvs, facing):
    """A one-quad mesh from 4 Unity-space corners with their UVs, turned to face the Unity direction `facing`."""
    bm = bmesh.new(); uvl = bm.loops.layers.uv.new("UVMap")
    vs = [bm.verts.new(U(*c)) for c in corners]
    f = bm.faces.new(vs)
    for loop, uv in zip(f.loops, uvs):
        loop[uvl].uv = uv
    bm.normal_update()
    if f.normal.dot(U(*facing)) < 0:
        bmesh.ops.reverse_faces(bm, faces=[f])
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); scene.collection.objects.link(o)
    o.data.materials.append(snow_mat)
    return o


(x0, x1), (z0, z1) = FLOOR_X, FLOOR_Z
overlays = [quad("SnowOverlay_Floor", [(x0, LIFT, z0), (x1, LIFT, z0), (x1, LIFT, z1), (x0, LIFT, z1)],
                 [(0, 0), (1, 0), (1, 1), (0, 1)], (0, 1, 0))]
(y0, y1), (z0, z1) = WALL_Y, WALL_Z
for side, name in ((-1, "SnowOverlay_WallLeft"), (1, "SnowOverlay_WallRight")):
    x = side * (3.1 - LIFT)
    overlays.append(quad(name, [(x, y0, z0), (x, y0, z1), (x, y1, z1), (x, y1, z0)],
                         [(0, 0), (1, 0), (1, 1), (0, 1)], (-side, 0, 0)))

bpy.ops.object.select_all(action="DESELECT")
for o in [left, right] + overlays:
    o.select_set(True)
bpy.context.view_layer.objects.active = left
os.makedirs(os.path.dirname(a.out), exist_ok=True)
bpy.ops.export_scene.fbx(
    filepath=a.out, use_selection=True, object_types={"MESH"},
    apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
    axis_forward="-Z", axis_up="Y", use_mesh_modifiers=True, mesh_smooth_type="OFF",
    use_triangles=True, add_leaf_bones=False, bake_anim=False, path_mode="STRIP")
print("[snow] exported", a.out)

# ---------------------------------------------------------------- tileable snow textures
rng = np.random.default_rng(int(a.seed * 1000))
N = a.tex


def tile_noise(beta):
    """Periodic (tileable) noise with a 1/f^beta spectrum, 0..1."""
    fx = np.fft.fftfreq(N)[:, None]; fy = np.fft.rfftfreq(N)[None, :]
    f = np.sqrt(fx ** 2 + fy ** 2); f[0, 0] = 1
    amp = f ** (-beta); amp[0, 0] = 0
    spec = amp * np.exp(1j * rng.uniform(0, 2 * np.pi, amp.shape))
    h = np.fft.irfft2(spec, s=(N, N))
    return (h - h.min()) / (h.max() - h.min())


def noise2d(h, w, beta, stretch_cols=1.0):
    """Non-square periodic noise, 0..1; stretch_cols > 1 makes the features long along the columns."""
    fr = np.fft.fftfreq(h)[:, None]; fc = np.fft.rfftfreq(w)[None, :] * stretch_cols
    f = np.sqrt(fr ** 2 + fc ** 2); f[0, 0] = 1
    amp = f ** (-beta); amp[0, 0] = 0
    out = np.fft.irfft2(amp * np.exp(1j * rng.uniform(0, 2 * np.pi, amp.shape)), s=(h, w))
    return (out - out.min()) / (out.max() - out.min())


low, mid, fine = tile_noise(2.2), tile_noise(1.5), tile_noise(0.9)
ripple = noise2d(N, N, 1.3, stretch_cols=0.3)                        # wind ripples
height = 0.42 * low + 0.28 * mid + 0.12 * fine + 0.18 * ripple      # metres: x 0.03 below
texel = 1.0 / N                                                      # one tile = 1 m
hm = height * 0.03
dx = (np.roll(hm, -1, 1) - np.roll(hm, 1, 1)) / (2 * texel)
dy = (np.roll(hm, -1, 0) - np.roll(hm, 1, 0)) / (2 * texel)
glint = rng.random((N, N)) < 0.004                                   # sparse ice crystals
nx, ny = -dx, -dy
nx = np.where(glint, nx + rng.normal(0, 0.35, (N, N)), nx)
ny = np.where(glint, ny + rng.normal(0, 0.35, (N, N)), ny)
nz = np.ones_like(nx)
ln = np.sqrt(nx ** 2 + ny ** 2 + nz ** 2)
normal = np.stack([nx / ln * 0.5 + 0.5, ny / ln * 0.5 + 0.5, nz / ln * 0.5 + 0.5, np.ones_like(nx)], -1)

white = np.array([0.91, 0.91, 0.97]); hollow = np.array([0.78, 0.82, 0.96])
k = np.clip((0.55 - low) * 1.4, 0, 1)[..., None] * 0.6               # faint blue in the hollows
base = white * (0.95 + 0.07 * mid[..., None]) * (1 - k) + hollow * k
base = np.concatenate([np.clip(base, 0, 1), np.ones((N, N, 1))], -1)
smooth = np.where(glint, 0.97, 0.16 + 0.12 * fine)
ms = np.stack([np.zeros_like(smooth)] * 3 + [smooth], -1)


def save(name, px):
    im = bpy.data.images.new(name, N, N, alpha=True)
    im.colorspace_settings.name = "Non-Color"                        # values are written exactly as given
    im.pixels.foreach_set(np.ascontiguousarray(px, dtype=np.float32).ravel())
    im.filepath_raw = os.path.join(a.textures, name + ".png"); im.file_format = "PNG"; im.save()
    print("[snow] texture", name)
    return im


os.makedirs(a.textures, exist_ok=True)
bc_img = save("Snow_BaseColor", base)
n_img = save("Snow_Normal", normal)
ms_img = save("Snow_MetSmooth", ms)



def sstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def overlay_maps(name, m, cell_m, fine_scale):
    """Colour+alpha, normal and smoothness maps for an overlay from its snow amount m (0..1), cell size in meters."""
    h, w = m.shape
    fine = noise2d(h, w, 1.0)
    alpha = sstep(0.06, 0.55, m)
    thick = sstep(0.25, 0.85, m)[..., None]
    col = np.array([0.74, 0.77, 0.90]) * (1 - thick) + np.array([0.93, 0.93, 0.98]) * thick
    col = col * (0.96 + 0.06 * fine[..., None])
    rgba = np.concatenate([np.clip(col, 0, 1), alpha[..., None]], -1)
    hm = m * 0.03 + (fine - 0.5) * 0.008 * m                      # snow is thicker where there is more of it
    dx = (np.roll(hm, -1, 1) - np.roll(hm, 1, 1)) / (2 * cell_m[1])
    dy = (np.roll(hm, -1, 0) - np.roll(hm, 1, 0)) / (2 * cell_m[0])
    nz = np.ones_like(hm); ln = np.sqrt(dx ** 2 + dy ** 2 + 1)
    nrm = np.stack([-dx / ln * 0.5 + 0.5, -dy / ln * 0.5 + 0.5, nz / ln * 0.5 + 0.5, np.ones_like(hm)], -1)
    glint = (rng.random((h, w)) < 0.003) & (m > 0.3)
    ms = np.zeros((h, w, 4)); ms[..., 3] = np.where(glint, 0.95, 0.18 + 0.15 * fine)
    for suffix, px in (("BaseColor", rgba), ("Normal", nrm), ("MetSmooth", ms)):
        im = bpy.data.images.new(f"{name}_{suffix}", w, h, alpha=True)
        im.colorspace_settings.name = "Non-Color"
        im.pixels.foreach_set(np.ascontiguousarray(px, dtype=np.float32).ravel())
        im.filepath_raw = os.path.join(a.textures, f"{name}_{suffix}.png"); im.file_format = "PNG"; im.save()
    print(f"[snow] overlay textures {name} {w}x{h}")


# floor: rows run along z (row 0 = the back), columns along x (column 0 = the left wall)
FH, FW = 2048, 1024
zs = FLOOR_Z[0] + (np.arange(FH) + 0.5) / FH * (FLOOR_Z[1] - FLOOR_Z[0])
xs = FLOOR_X[0] + (np.arange(FW) + 0.5) / FW * (FLOOR_X[1] - FLOOR_X[0])
X, Z = np.meshgrid(xs, zs)
_, WL, _, _, WobL = drift_rows(a.seed, FH)            # same rows as the meshes (FH samples from Z0 to the edge)
_, WR, _, _, WobR = drift_rows(a.seed + 21.0, FH)
tz = np.array([taper(z) for z in zs])[:, None]
reach = np.where(X < 0, WL[:, None] + 0.5 * WobL[:, None], WR[:, None] + 0.5 * WobR[:, None]) + 0.6 * APRON
d_side = base_dist(np.abs(X), Z) - reach                                    # meters out from the drift's apron end
wob = (noise2d(FH, FW, 1.6) - 0.5) * 0.30
nose = np.array([EDGE - 0.6 * front_width(x) for x in xs])[None, :]         # solid thin snow at the opening
d_front = np.where(np.abs(X) < FRONT_X, nose - Z, 9.0)
d = np.minimum(d_side, d_front) + wob                                       # meters out from the nearest toe
# how likely snow is: high at the drifts' toes and the walls, more near the opening, little down the middle
near = np.exp(-np.maximum(d, 0) / 0.40) * (0.3 + 0.7 * tz)
near = np.maximum(near, np.exp(-(3.1 - np.abs(X)) / 0.35) * 0.8)
lane = sstep(0.35, 1.9, np.abs(X))
front = sstep(4.8, 7.9, Z) * 0.35
likely = np.clip(near * 0.85 + lane * 0.15 + front, 0, 1)
# patch shapes: mid-sized clumps (10-40 cm) with fairly crisp edges; denser where snow is likely
clumps = noise2d(FH, FW, 1.45)
fleck = noise2d(FH, FW, 0.9)
m_patch = sstep(0.0, 0.07, clumps + likely * 0.55 - 0.74)
m_fleck = sstep(0.0, 0.03, fleck - 0.77) * (0.35 + 0.5 * likely) * 0.8
m_floor = np.where(d < 0, 1.0, np.clip(np.maximum(m_patch, m_fleck) + 0.06 * near, 0, 1))
m_floor[Z > 7.97] *= 0.0                                                    # nothing past the floor edge
vis = (Z > 0.5) & (Z < 7.9) & (np.abs(X) < 2.6)                            # what the recording sees of the floor
al = sstep(0.06, 0.55, m_floor)[vis]
print(f"[snow] floor coverage: mean alpha {al.mean():.2f}, {100 * (al > 0.5).mean():.0f}% solid snow, "
      f"{100 * (al > 0.1).mean():.0f}% any snow")
overlay_maps("SnowFloor", m_floor, ((FLOOR_Z[1] - FLOOR_Z[0]) / FH, (FLOOR_X[1] - FLOOR_X[0]) / FW), 1)

# walls: rows run up (row 0 = the top of the base), columns along z (column 0 = the back)
WH, WW = 1024, 2048
ys = WALL_Y[0] + (np.arange(WH) + 0.5) / WH * (WALL_Y[1] - WALL_Y[0])
zw = WALL_Z[0] + (np.arange(WW) + 0.5) / WW * (WALL_Z[1] - WALL_Z[0])
Zw, Yw = np.meshgrid(zw, ys)
# Mostly bare stone: solid white snow or none, since a half-see-through bluish film read as grey stains on the
# lantern-lit stone. A wavy bank at the wall's foot, then streaks and small clumps clinging near the opening.
def uniform(n):
    """The noise's rank, 0..1: a threshold of 1 - p then covers a share p of the wall, whatever the seed."""
    r = np.empty(n.size); r[np.argsort(n, axis=None)] = np.linspace(0, 1, n.size)
    return r.reshape(n.shape)


u_streak = uniform(noise2d(WH, WW, 1.6, stretch_cols=5.0))                      # long along the wall
u_clump = uniform(noise2d(WH, WW, 1.3))
grain = noise2d(WH, WW, 1.5)
fine = noise2d(WH, WW, 1.1, stretch_cols=3.0)
amount = sstep(1.0, 6.8, Zw) * (1 - sstep(1.4, 2.4, Yw))                        # more near the opening, none up high
bank = np.exp(-(Yw - WALL_Y[0]) / 0.22) * (0.4 + 0.6 * grain) * (0.6 + 0.4 * sstep(-2.0, 6.0, Zw))
m_low = sstep(0.30, 0.36, bank)                                                  # 5-15 cm, wavy
ledge = sstep(0.0, 0.006, u_streak - 1 + 0.08 * amount) * sstep(0.42, 0.52, fine)   # wind-plastered streaks
clump = sstep(0.0, 0.006, u_clump - 1 + 0.035 * amount)                           # small clumps stuck to the stone
m_wall = np.clip(m_low + ledge + clump, 0, 1)
alw = sstep(0.06, 0.55, m_wall)
print(f"[snow] wall coverage: mean alpha {alw.mean():.2f}, {100 * (alw > 0.5).mean():.0f}% solid snow")
overlay_maps("SnowWall", m_wall, ((WALL_Y[1] - WALL_Y[0]) / WH, (WALL_Z[1] - WALL_Z[0]) / WW), 1)

if a.no_render:
    sys.exit(0)

# ---------------------------------------------------------------- preview from the recording angle
nt = snow_mat.node_tree; p = nt.nodes["Principled BSDF"]
def tex(img, srgb):
    t = nt.nodes.new("ShaderNodeTexImage"); t.image = img
    img.colorspace_settings.name = "sRGB" if srgb else "Non-Color"; return t
nt.links.new(tex(bc_img, True).outputs["Color"], p.inputs["Base Color"])
msn = tex(ms_img, False); inv = nt.nodes.new("ShaderNodeMath"); inv.operation = "SUBTRACT"
inv.inputs[0].default_value = 1; nt.links.new(msn.outputs["Alpha"], inv.inputs[1]); nt.links.new(inv.outputs[0], p.inputs["Roughness"])
nm = nt.nodes.new("ShaderNodeNormalMap"); nt.links.new(tex(n_img, False).outputs["Color"], nm.inputs["Color"])
nt.links.new(nm.outputs["Normal"], p.inputs["Normal"])

def overlay_material(prefix):
    m = bpy.data.materials.new(prefix); t = m.node_tree; q = t.nodes["Principled BSDF"]
    try:
        m.surface_render_method = "BLENDED"
    except Exception:
        pass
    def img(suffix, srgb):
        n = t.nodes.new("ShaderNodeTexImage")
        n.image = bpy.data.images.load(os.path.join(a.textures, f"{prefix}_{suffix}.png"), check_existing=False)
        n.image.colorspace_settings.name = "sRGB" if srgb else "Non-Color"; return n
    bc = img("BaseColor", True)
    t.links.new(bc.outputs["Color"], q.inputs["Base Color"]); t.links.new(bc.outputs["Alpha"], q.inputs["Alpha"])
    nm = t.nodes.new("ShaderNodeNormalMap"); t.links.new(img("Normal", False).outputs["Color"], nm.inputs["Color"])
    t.links.new(nm.outputs["Normal"], q.inputs["Normal"]); q.inputs["Roughness"].default_value = 0.75
    return m


for o in overlays:
    o.data.materials.clear()
    o.data.materials.append(overlay_material("SnowFloor" if o.name.endswith("Floor") else "SnowWall"))

stone = bpy.data.materials.new("Stone"); sp = stone.node_tree.nodes["Principled BSDF"]
sp.inputs["Base Color"].default_value = (0.13, 0.12, 0.13, 1); sp.inputs["Roughness"].default_value = 0.35
def block(c, s):
    bpy.ops.mesh.primitive_cube_add(location=U(*c)); o = bpy.context.object
    o.scale = (s[0] / 2, s[2] / 2, s[1] / 2); o.data.materials.append(stone)
block((0, -0.15, 2.1), (7.8, 0.3, 11.8))
block((-3.5, 3.5, 2.5), (0.8, 7, 12.6)); block((3.5, 3.5, 2.5), (0.8, 7, 12.6))

w = bpy.data.worlds.new("W"); scene.world = w
SKY = os.path.join(ENV, "Sky", "Sky_BellsOfMoscow.png")
if os.path.exists(SKY):
    env = w.node_tree.nodes.new("ShaderNodeTexEnvironment"); env.image = bpy.data.images.load(SKY)
    mp = w.node_tree.nodes.new("ShaderNodeMapping"); tc = w.node_tree.nodes.new("ShaderNodeTexCoord")
    mp.inputs["Rotation"].default_value[2] = 0.0   # Unity rotation 180, seen from Blender's -Y "ahead"
    w.node_tree.links.new(tc.outputs["Generated"], mp.inputs["Vector"]); w.node_tree.links.new(mp.outputs["Vector"], env.inputs["Vector"])
    w.node_tree.links.new(env.outputs["Color"], w.node_tree.nodes["Background"].inputs["Color"])
    w.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.6
for x in (-2.94, 2.94):
    l = bpy.data.objects.new("Lantern", bpy.data.lights.new("Lantern", "POINT")); scene.collection.objects.link(l)
    l.data.energy = 60; l.data.color = (1.0, 0.64, 0.31); l.data.shadow_soft_size = 0.03; l.location = U(x, 1.32, 5.5)
storm = bpy.data.objects.new("Storm", bpy.data.lights.new("Storm", "SUN")); scene.collection.objects.link(storm)
storm.data.energy = 0.5; storm.data.color = (0.45, 0.42, 0.75); storm.rotation_euler = (math.radians(55), 0, math.radians(180))

engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
scene.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "BLENDER_EEVEE_NEXT"
scene.render.resolution_x = scene.render.resolution_y = 900
scene.view_settings.view_transform = "Standard"
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); scene.collection.objects.link(cam); scene.camera = cam
cam.data.sensor_fit = "VERTICAL"; cam.data.angle = math.radians(80)
cam.location = U(0, 1.2, 0); cam.rotation_euler = (math.radians(90 - 30), 0, math.pi)   # ahead = Blender -Y
os.makedirs(a.previews, exist_ok=True)
scene.render.filepath = os.path.join(a.previews, "snow_recording.png")
bpy.ops.render.render(write_still=True)
print("[snow] preview:", scene.render.filepath)
