"""
A painted backdrop (made by ChatGPT from the concept image) on a curved screen far out round the player, plus a
360-degree sky made from the same painting for reflections and for anything outside the painting. Made for the Bell
Tower's arch (the defaults); other environments pass --env, --name and their framing (Mrs Magic: see its DESIGN.md).

Run headless:
    "D:/Program Files/Blender Foundation/Blender 5.3/blender.exe" --background --factory-startup \
        --python tools/blender/sky_backdrop.py -- [--image <painting.png>] [--width-deg 70] [--horizon 0.35]
        [--env BellsOfMoscow] [--name BellsOfMoscow] [--pano-width 2048] [--zenith-gain 0.7] [--ground-gain 0.55]

Writes, in PianoMR/Assets/PianoMR/Environments/<env>/:
    Backdrop/Backdrop_<name>.png   the painting as is (Unity: PianoMR > Environments > Bell Tower > Place Sky Backdrop puts it on a
                                           cylinder round the player's eye, --width-deg wide, its horizon line at
                                           eye height)
    Backdrop/Backdrop_Layout.json         the framing (and the haze colour), read by the Unity menu
    Sky/Sky_Backdrop360.png               2048 x 1024 (--pano-width) equirectangular sky for Skybox/Panoramic at rotation 0: the
                                           painting exactly where the backdrop shows it (so the two meet without a
                                           seam), mirrored round the rest of the circle, fading to a dark zenith above
                                           and dark ground haze below.
and prints the haze colour just above the far skyline (the fog colour that matches the painting).

Skybox/Panoramic looks at u = 0.25 + rotation/360 straight ahead (+Z), u growing to the right (towards +X).
"""
import argparse
import math
import os
import shutil
import sys

import bpy
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ap = argparse.ArgumentParser()
ap.add_argument("--image", default="D:/PianoMR Assets/BellTower/Snowbound Moscow Beneath Violet Storm Clouds.png")
# Framing: the user's choice is the original one, 70 deg wide, centred straight ahead, the skyline at eye level, so
# the gold cathedral (73% across the painting) sits about 16 deg right of centre. (Tried 98 deg wide, skyline 5 deg
# down, turned 14.5 then 18.5 deg left to bring the cathedral to 4-8 deg right: the user didn't like the low horizon
# and wanted the cathedral further right again.)
ap.add_argument("--width-deg", type=float, default=70.0, help="How wide the backdrop is, seen from the eye.")
ap.add_argument("--yaw-deg", type=float, default=0.0, help="Where the painting's centre is, degrees right of ahead.")
ap.add_argument("--horizon-deg", type=float, default=0.0, help="Where its horizon appears, degrees above eye level.")
ap.add_argument("--horizon", type=float, default=0.35, help="Height of the painting's horizon, from its bottom (0-1).")
ap.add_argument("--env", default="BellsOfMoscow", help="Folder under PianoMR/Assets/PianoMR/Environments.")
ap.add_argument("--name", default="BellsOfMoscow", help="The painting is copied to Backdrop/Backdrop_<name>.png.")
ap.add_argument("--out-dir", default=None, help="Write here instead of the environment's folder (for tests).")
ap.add_argument("--pano-width", type=int, default=2048, help="Width of the 360 sky (height = half).")
ap.add_argument("--zenith-gain", type=float, default=0.7, help="Brightness of the sky straight up, x the painting's top.")
ap.add_argument("--ground-gain", type=float, default=0.55, help="Brightness straight down, x the painting's bottom.")
ap.add_argument("--haze-x", type=float, nargs=2, default=(0.05, 0.60),
                help="Where across the painting to measure the haze just above the horizon (0-1).")
a = ap.parse_args(argv)
ENV = a.out_dir or os.path.join(REPO, "PianoMR", "Assets", "PianoMR", "Environments", a.env)

src = bpy.data.images.load(a.image)
w, h = src.size
img = np.array(src.pixels[:], dtype=np.float32).reshape(h, w, 4)[..., :3]   # row 0 = bottom; raw (sRGB) values
print(f"[backdrop] painting {w} x {h}")

os.makedirs(os.path.join(ENV, "Backdrop"), exist_ok=True)
os.makedirs(os.path.join(ENV, "Sky"), exist_ok=True)
shutil.copyfile(a.image, os.path.join(ENV, "Backdrop", f"Backdrop_{a.name}.png"))
import json


def sample(x, y):
    """Bilinear lookup, x and y in 0..1 (y from the bottom)."""
    fx = np.clip(x * w - 0.5, 0, w - 1.001); fy = np.clip(y * h - 0.5, 0, h - 1.001)
    x0 = fx.astype(int); y0 = fy.astype(int); tx = (fx - x0)[..., None]; ty = (fy - y0)[..., None]
    c00 = img[y0, x0]; c10 = img[y0, x0 + 1]; c01 = img[y0 + 1, x0]; c11 = img[y0 + 1, x0 + 1]
    return (c00 * (1 - tx) + c10 * tx) * (1 - ty) + (c01 * (1 - tx) + c11 * tx) * ty


def sstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


theta = math.radians(a.width_deg)
aspect = h / w
t_h = math.tan(math.radians(a.horizon_deg))          # the screen is a cylinder: heights on it go with tan(angle)
lam_top = math.degrees(math.atan(t_h + (1 - a.horizon) * theta * aspect))
lam_bot = math.degrees(math.atan(t_h - a.horizon * theta * aspect))
print(f"[backdrop] covers {a.yaw_deg - a.width_deg / 2:.0f} to {a.yaw_deg + a.width_deg / 2:.0f} deg across, "
      f"{lam_bot:.1f} to {lam_top:.1f} deg up")

PW, PH = a.pano_width, a.pano_width // 2
u = (np.arange(PW) + 0.5) / PW
v = (np.arange(PH) + 0.5) / PH
U, V = np.meshgrid(u, v)                                             # row 0 = bottom
phi = ((U - 0.25) * 360 - a.yaw_deg + 180) % 360 - 180                # degrees right of the painting's centre
lam = (V - 0.5) * 180                                                 # degrees up
def mirror(z):
    z = np.mod(z, 2.0)
    return np.where(z > 1, 2 - z, z)


# Straight ahead the painting exactly as the backdrop shows it; past its edges mirrored copies, slightly squeezed so
# that 2.5 copies fill each side and both sides meet in the middle of a copy straight behind (no seam).
half = a.width_deg / 2
outer = (180 - half) / 2.5
t = (np.abs(phi) - half) / outer
x = np.where(np.abs(phi) <= half, 0.5 + phi / a.width_deg, np.where(phi > 0, mirror(1 + t), mirror(-t)))
y = a.horizon + (np.tan(np.radians(np.clip(lam, -89, 89))) - t_h) / (theta * aspect)
col = sample(x, np.clip(y, 0, 1))


def band(rows):
    """The mean colour of some rows, per column, blurred wide along the row (no streaks when stretched up or down)."""
    c = rows.mean(0)
    k = np.ones(151) / 151
    pad = np.concatenate([c[::-1][-75:], c, c[::-1][:75]])
    return np.stack([np.convolve(pad[:, i], k, mode="valid") for i in range(3)], -1)


top_band = band(img[int(h * 0.94):]); bottom_band = band(img[:int(h * 0.06)])
zenith = img[int(h * 0.92):].reshape(-1, 3).mean(0) * a.zenith_gain
ground = img[:int(h * 0.10)].reshape(-1, 3).mean(0) * a.ground_gain
xi = np.clip((x * w).astype(int), 0, w - 1)
above, below = (lam > lam_top)[..., None], (lam < lam_bot)[..., None]
up = sstep(lam_top, lam_top + 14, lam)[..., None]
down = sstep(-lam_bot, -lam_bot + 10, -lam)[..., None]
col = np.where(above, top_band[xi] * (1 - up) + zenith * up, col)
col = np.where(below, bottom_band[xi] * (1 - down) + ground * down, col)

pano = bpy.data.images.new("Sky_Backdrop360", PW, PH, alpha=True)
pano.colorspace_settings.name = "Non-Color"
pano.pixels.foreach_set(np.concatenate([np.clip(col, 0, 1), np.ones((PH, PW, 1))], -1).astype(np.float32).ravel())
pano.filepath_raw = os.path.join(ENV, "Sky", "Sky_Backdrop360.png"); pano.file_format = "PNG"; pano.save()
print("[backdrop] wrote", pano.filepath_raw)

# the haze just above the far skyline (Bell Tower: between the domes): the fog colour that matches the painting
band = img[int(h * (a.horizon + 0.02)):int(h * (a.horizon + 0.07)), int(w * a.haze_x[0]):int(w * a.haze_x[1])]
haze = band.reshape(-1, 3).mean(0)
print("[backdrop] haze colour (sRGB) %.3f %.3f %.3f  #%02X%02X%02X" % (*haze, *(int(round(c * 255)) for c in haze)))
with open(os.path.join(ENV, "Backdrop", "Backdrop_Layout.json"), "w") as f:     # Unity's Place Sky Backdrop reads it
    json.dump({"widthDeg": a.width_deg, "yawDeg": a.yaw_deg, "horizonDeg": a.horizon_deg, "horizon": a.horizon,
               "haze": [round(float(c), 4) for c in haze]}, f)
