"""Mrs Magic, step 5 part 1: the meadow ground. Builds the terrain (the summit meadow and the mountain's flanks running
down through the cloud sea) and its two textures, for Editor/MrsMagicGround.cs (menu PianoMR > Environments >
Mrs Magic > Meadow Ground) to place.

    blender --background --factory-startup --python tools/blender/meadow_ground.py

Reads PianoMR/Assets/PianoMR/Environments/MrsMagic/Blockout_Layout.json ('ground': the summit, kept exactly as the
blockout had it inside its cliff radius, so the flower stand-ins and the piano stay put) and Ground_Layout.json
('flanks', 'mesh', 'texture'). Unity world space, meters, origin under the middle of the keys, +Z ahead. Writes:
    PianoMR/Assets/PianoMR/Models/MrsMagic_Meadow.fbx        object Meadow_Ground, in world space at 0,0,0; UV0 =
        top-down over the texture's extent, centred on the summit
    .../Environments/MrsMagic/Ground/T_MM_Meadow.png          the painted texture over the whole mountain (sRGB):
        meadow patches, ragged grass to rock on the steep flanks
    .../Environments/MrsMagic/Ground/T_MM_GrassDetail.png     tiled fine grass detail (linear, mean 0.5 per channel,
        for the Lit shader's detail map, which multiplies by 2x it)
"""
import json
import math
import os
import struct
import sys
import zlib

import bpy
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
ASSETS = os.path.join(REPO, "PianoMR", "Assets", "PianoMR")
ENV = os.path.join(ASSETS, "Environments", "MrsMagic")
OUT_FBX = os.path.join(ASSETS, "Models", "MrsMagic_Meadow.fbx")
OUT_TEX = os.path.join(ENV, "Ground")

with open(os.path.join(ENV, "Blockout_Layout.json"), encoding="utf-8") as f:
    G = json.load(f)["ground"]
with open(os.path.join(ENV, "Ground_Layout.json"), encoding="utf-8") as f:
    L = json.load(f)
FL, ME, TX = L["flanks"], L["mesh"], L["texture"]
SZ = G["summitZ"]
S0 = FL["startS"]


# ---------------------------------------------------------------- noise
def smoothstep(e0, e1, v):
    t = np.clip((v - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3 - 2 * t)


class Noise:
    """Value noise on a periodic lattice: fbm(u, v) in about -1..1. Periodic in u over nu cells (and v over nv)."""

    def __init__(self, seed, nu=512, nv=512, octaves=4):
        rng = np.random.default_rng(seed)
        self.lat = [rng.random((nv << k, nu << k), dtype=np.float32) for k in range(octaves)]

    @staticmethod
    def _one(lat, u, v):
        nv, nu = lat.shape
        iu = np.floor(u); iv = np.floor(v)
        fu = u - iu; fv = v - iv
        fu = fu * fu * (3 - 2 * fu); fv = fv * fv * (3 - 2 * fv)
        iu = iu.astype(np.int64); iv = iv.astype(np.int64)
        u0, u1 = iu % nu, (iu + 1) % nu
        v0, v1 = iv % nv, (iv + 1) % nv
        a = lat[v0, u0]; b = lat[v0, u1]; c = lat[v1, u0]; d = lat[v1, u1]
        top = a + (b - a) * fu
        return top + (c + (d - c) * fu - top) * fv

    def fbm(self, u, v):
        total = np.zeros_like(u, dtype=np.float32); norm = 0.0; amp = 1.0
        for k, lat in enumerate(self.lat):
            total += amp * self._one(lat, u * (1 << k), v * (1 << k)); norm += amp; amp *= 0.5
        return (total / norm - 0.5) * 2.0


NU_RIDGE = max(8, round(2 * math.pi * 50.0 / FL["ridgeAcross"]))   # ridges ~ridgeAcross apart 50 m out
ridge_noise = Noise(FL["seed"], nu=NU_RIDGE, nv=64, octaves=4)
rough_noise = Noise(FL["seed"] + 1, octaves=3)
lobe_noise = Noise(FL["seed"] + 2, nu=7, nv=1, octaves=2)          # round the mountain: buttresses and hollows


# ---------------------------------------------------------------- the ground's height
def summit_s(x, z):
    dz = z - SZ
    return np.hypot(x / G["sideScale"], np.where(dz > 0, dz, dz / G["backScale"]))


def top_h(s):
    """The summit as the blockout had it (plateau, rounded shoulder), without its cliff."""
    return (-G["plateauDrop"] * np.maximum(s - G["plateauRadius"], 0) ** 2
            - G["shoulderDrop"] * np.maximum(s - G["shoulderRadius"], 0) ** 2)


TOP_SLOPE_S0 = 2 * G["plateauDrop"] * (S0 - G["plateauRadius"]) + 2 * G["shoulderDrop"] * (S0 - G["shoulderRadius"])


def ramp_integral(t):
    """Integral of smoothstep(0, 1, t) from 0 to t."""
    t = np.maximum(t, 0.0)
    return np.where(t < 1.0, t ** 3 - 0.5 * t ** 4, t - 0.5)


def height(x, z):
    x = np.asarray(x, dtype=np.float64); z = np.asarray(z, dtype=np.float64)
    s = summit_s(x, z)
    rho = np.hypot(x, z - SZ)
    k = s / np.maximum(rho, 1e-6)                      # summit distance per meter in this direction
    h = top_h(np.minimum(s, S0))
    r = np.hypot(x, z)                                 # gentle swells, none under the piano and bench (as the blockout)
    h += 0.05 * smoothstep(2.5, 5.0, r) * (np.sin(x * 0.55 + 1.3) * np.cos(z * 0.43) + 0.5 * np.sin(x * 1.1 - z * 0.9))
    # the flanks, past the summit's edge: d = meters out from the edge along the ray from the summit
    d = np.maximum(rho - S0 / np.maximum(k, 1e-6), 0.0)
    g0 = TOP_SLOPE_S0 * k                              # the summit's own slope at the edge, in this direction
    E, gt, gl = FL["easeTop"], FL["slopeTop"], FL["slopeLow"]
    fall = g0 * d + (gt - g0) * E * ramp_integral(d / E) + (gl - gt) * FL["lowOver"] * ramp_integral((d - FL["lowFrom"]) / FL["lowOver"])
    psi = np.arctan2(z - SZ, x)
    turn = psi / (2 * math.pi) % 1.0
    lobes = lobe_noise.fbm((turn * 7).astype(np.float32), np.zeros_like(turn, dtype=np.float32))
    fall = fall * (1.0 + FL["lobes"] * lobes * smoothstep(0.0, 20.0, d))   # eased in: no crease at the edge
    u = turn * NU_RIDGE
    ridges = ridge_noise.fbm(u.astype(np.float32), (d / FL["ridgeAlong"]).astype(np.float32))
    rough = rough_noise.fbm((x / FL["roughScale"]).astype(np.float32), (z / FL["roughScale"]).astype(np.float32))
    h = h - fall + ridges * np.minimum(FL["ridgeDepth"] * d, FL["ridgeMax"]) + rough * np.minimum(FL["rough"] * d, 4.0)
    return h, d


# ---------------------------------------------------------------- the mesh: rings round the summit
SEG = ME["segments"]
psi = np.arange(SEG) * (2 * math.pi / SEG)
cs, sn = np.cos(psi), np.sin(psi)
kdir = np.hypot(cs / G["sideScale"], np.where(sn > 0, sn, sn / G["backScale"]))   # s per meter along each ray
rings_rho = []
n_in = int(round(S0 / ME["innerStep"]))
for i in range(1, n_in + 1):
    rings_rho.append(i * (S0 / n_in) / kdir)           # inner rings: even steps in summit distance s
d, step = 0.0, ME["outerStep"]
while d < FL["depth"]:
    d = min(d + step, FL["depth"]); step = min(step * ME["outerGrowth"], ME["outerMax"])
    rings_rho.append(S0 / kdir + d)                    # outer rings: meters past the edge
rho = np.stack(rings_rho)                              # (rings, SEG)
X = rho * cs; Zc = SZ + rho * sn
Y, _ = height(X, Zc)
rings = rho.shape[0]
xs = np.concatenate([[0.0], X.ravel(), X[-1]])
zs = np.concatenate([[SZ], Zc.ravel(), Zc[-1]])
ys = np.concatenate([height(np.array([0.0]), np.array([SZ]))[0], Y.ravel(), np.full(SEG, FL["skirt"])])
total_rings = rings + 1                                 # + the skirt ring


def vid(ring, j):
    return 1 + ring * SEG + (j % SEG)


faces = [(0, vid(0, j + 1), vid(0, j)) for j in range(SEG)]
for r in range(total_rings - 1):
    for j in range(SEG):
        faces.append((vid(r, j), vid(r, j + 1), vid(r + 1, j + 1), vid(r + 1, j)))
# Unity (x, y, z) -> Blender (-x, -z, y); check the winding faces up (Blender +Z), flip if not
verts_b = np.stack([-xs, -zs, ys], axis=1)
a, b, c = (verts_b[i] for i in faces[SEG + 5][:3])
if np.cross(b - a, c - a)[2] < 0:
    faces = [tuple(reversed(f)) for f in faces]

me = bpy.data.meshes.new("Meadow_Ground")
me.from_pydata(verts_b.tolist(), [], faces)
me.update()
ext = TX["extent"]
uv_v = np.stack([xs / ext + 0.5, (zs - SZ) / ext + 0.5], axis=1).astype(np.float32)
uvl = me.uv_layers.new(name="UVMap")
loop_v = np.empty(len(me.loops), dtype=np.int64)
me.loops.foreach_get("vertex_index", loop_v)
uvl.data.foreach_set("uv", uv_v[loop_v].ravel())
me.polygons.foreach_set("use_smooth", np.ones(len(me.polygons), dtype=bool))
me.update()
obj = bpy.data.objects.new("Meadow_Ground", me)
bpy.context.scene.collection.objects.link(obj)
tris = sum(len(p.vertices) - 2 for p in me.polygons)
print(f"[ground] {len(me.vertices)} vertices, {tris} triangles; lowest {Y.min():.1f} m (skirt to {FL['skirt']}), "
      f"widest {rho.max():.0f} m from the summit")

bpy.ops.object.select_all(action="DESELECT")
obj.select_set(True)
bpy.context.view_layer.objects.active = obj
os.makedirs(os.path.dirname(OUT_FBX), exist_ok=True)
bpy.ops.export_scene.fbx(
    filepath=OUT_FBX, use_selection=True, object_types={"MESH"},
    apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
    axis_forward="-Z", axis_up="Y", use_mesh_modifiers=True, mesh_smooth_type="FACE",
    use_triangles=True, add_leaf_bones=False, bake_anim=False, path_mode="STRIP")
print("[ground] exported", OUT_FBX)


# ---------------------------------------------------------------- textures
def write_png(path, rgb):
    """8-bit RGB PNG from an (h, w, 3) uint8 array."""
    h, w, _ = rgb.shape
    raw = np.concatenate([np.zeros((h, 1), np.uint8), rgb.reshape(h, w * 3)], axis=1).tobytes()

    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data) & 0xFFFFFFFF)

    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 2, 0, 0, 0))
                + chunk(b"IDAT", zlib.compress(raw, 6)) + chunk(b"IEND", b""))


def col(name):
    return np.array(TX[name], dtype=np.float32) / 255.0


os.makedirs(OUT_TEX, exist_ok=True)
N = TX["size"]
texel = ext / N
patch = Noise(TX["seed"], octaves=4)
patch2 = Noise(TX["seed"] + 1, octaves=3)
mottle = Noise(TX["seed"] + 2, octaves=3)
ragged = Noise(TX["seed"] + 3, octaves=3)
stone = Noise(TX["seed"] + 4, octaves=4)
img = np.empty((N, N, 3), dtype=np.uint8)
cols = (np.arange(N) + 0.5) * texel - ext / 2                       # x of each column
CH = 256
for r0 in range(0, N, CH):
    r1 = min(r0 + CH, N)
    rows = np.arange(r0 - 1, r1 + 1)                                  # one row more each side for the slope
    zr = SZ + ext / 2 - (rows + 0.5) * texel                          # row 0 = top of the image = v 1 = far +Z
    xg = np.concatenate([[cols[0] - texel], cols, [cols[-1] + texel]])
    XX, ZZ = np.meshgrid(xg, zr)
    H, _ = height(XX, ZZ)
    gz, gx = np.gradient(H, texel)
    slope = np.degrees(np.arctan(np.hypot(gx, gz)))[1:-1, 1:-1].astype(np.float32)
    H = H[1:-1, 1:-1].astype(np.float32)
    x = XX[1:-1, 1:-1].astype(np.float32); z = ZZ[1:-1, 1:-1].astype(np.float32)
    ps = TX["patchScale"]
    p1 = patch.fbm(x / ps, z / ps)
    p2 = patch2.fbm(x / (ps * 0.37), z / (ps * 0.37))
    grass = col("grass")[None, None]
    grass = grass + (col("grassGolden") - col("grass")) * (0.8 * smoothstep(-0.25, 0.45, p1))[..., None]
    grass = grass + (col("grassDeep") - grass) * (0.7 * smoothstep(0.1, 0.6, -p2))[..., None]
    grass = grass * (1.0 + 0.04 * mottle.fbm(x / 0.6, z / 0.6))[..., None]
    rk = smoothstep(TX["grassSlope"], TX["rockSlope"], slope + 7.0 * ragged.fbm(x / 3.5, z / 3.5))
    st = stone.fbm(x / 2.5, z / 2.5)                                  # blotches (no strata: they'd ring the summit)
    rock = col("rock")[None, None] + (col("rockDark") - col("rock")) * smoothstep(-0.3, 0.6, st)[..., None]
    earth_amt = (4.0 * rk * (1.0 - rk) * 0.6)[..., None]
    c = grass + (col("earth") - grass) * earth_amt
    c = c + (rock - c) * rk[..., None]
    c = c * (1.0 - 0.22 * smoothstep(-60.0, -150.0, H))[..., None]   # deep down, in the clouds' shade
    img[r0:r1] = np.clip(c * 255.0 + 0.5, 0, 255).astype(np.uint8)
write_png(os.path.join(OUT_TEX, "T_MM_Meadow.png"), img)
print(f"[ground] T_MM_Meadow.png {N}x{N} over {ext:.0f} m ({100 * texel:.1f} cm a texel)")

# fine grass detail, tiling: band-passed noise (periodic, made with the FFT), mean 0.5 in every channel
D = TX["detailSize"]
rng = np.random.default_rng(TX["seed"] + 10)
fy = np.fft.fftfreq(D)[:, None]; fx = np.fft.fftfreq(D)[None, :]
fr = np.hypot(fx, fy) * D                                            # cycles per tile


def band(lo, hi):
    spec = np.fft.fft2(rng.standard_normal((D, D)))
    filt = np.exp(-((np.log(np.maximum(fr, 1e-3)) - math.log(math.sqrt(lo * hi))) / (0.5 * math.log(hi / lo))) ** 2)
    out = np.real(np.fft.ifft2(spec * filt))
    return (out / out.std()).astype(np.float32)


fine = band(150, 400)       # blades and specks, ~4-10 mm
clump = band(15, 40)        # tufts, ~4-10 cm
tint = band(6, 18)          # yellower and greener patches, ~10-25 cm
lum = 0.5 + 0.11 * fine + 0.09 * clump
y = 0.03 * tint                     # + yellower, - greener; never bluer
det = np.stack([lum + y, lum + 0.3 * np.abs(y), lum - 0.5 * np.abs(y)], axis=-1)
det = det - det.mean(axis=(0, 1)) + 0.5
write_png(os.path.join(OUT_TEX, "T_MM_GrassDetail.png"), np.clip(det * 255.0 + 0.5, 0, 255).astype(np.uint8))
tile = TX["detailTile"]
print(f"[ground] T_MM_GrassDetail.png {D}x{D}, tiles every {tile} m ({ext / tile:.0f} times over the extent)")
