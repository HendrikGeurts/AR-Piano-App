"""
The code-drawn versions of the piano case ornaments: height maps (white = highest relief, black = flat), in the same
five formats as the ChatGPT prompt, so either version of each can be baked onto the case:

    1_panel.png     1536 x 1024  apron side panel: vine scrollwork round an empty circle for the cross medallion
                                 (centre 70% across, halfway up, diameter 57% of the height); the right panel mirrors it
    2_cheek.png     1536 x 1024  cheek strip: a vine band (middle third) with a cross in a circle 1/4 from the left
    3_rail.png      1536 x 1024  rail border: a thin vine band (middle sixth), tileable left to right
    4_sunburst.png  1024 x 1024  rays fanning up from the bottom centre, behind the cathedral
    5_leg.png       1024 x 1536  leg face: a three-bar cross near the top over a climbing vine (middle third)

Run with Blender's Python (it has numpy):
    "D:/Program Files/Blender Foundation/Blender 5.3/5.3/python/bin/python.exe" tools/blender/ornaments_code.py

Writes 16-bit greyscale PNGs to D:/PianoMR Assets/BellTower/Ornaments/code/ and a contact sheet to
tools/blender/previews/ornaments_code.png.
"""
import argparse
import math
import os
import struct
import zlib

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))


# ---------------------------------------------------------------- drawing (image coordinates: x right, y down)
class Canvas:
    def __init__(self, w, h):
        self.w, self.h = w, h
        self.a = np.zeros((h, w), np.float32)

    def _window(self, x, y, r):
        x0, x1 = max(0, int(math.floor(x - r))), min(self.w, int(math.ceil(x + r)) + 1)
        y0, y1 = max(0, int(math.floor(y - r))), min(self.h, int(math.ceil(y + r)) + 1)
        if x0 >= x1 or y0 >= y1:
            return None
        yy, xx = np.mgrid[y0:y1, x0:x1].astype(np.float32)
        return x0, x1, y0, y1, xx + 0.5, yy + 0.5

    def put(self, x0, x1, y0, y1, v):
        sub = self.a[y0:y1, x0:x1]
        np.maximum(sub, v, out=sub)

    def dome(self, x, y, r, h=1.0):
        win = self._window(x, y, r)
        if win is None:
            return
        x0, x1, y0, y1, xx, yy = win
        d2 = ((xx - x) ** 2 + (yy - y) ** 2) / (r * r)
        self.put(x0, x1, y0, y1, h * np.sqrt(np.clip(1 - d2, 0, 1)))

    def stroke(self, pts, w0, w1=None, h=0.75):
        """A rounded stem along a polyline, its half width going from w0 to w1 (thinner = a little lower)."""
        pts = np.asarray(pts, float)
        L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(pts, axis=0), axis=1))])
        n = max(2, int(L[-1] / 0.8))
        t = np.linspace(0, L[-1], n)
        xs, ys = np.interp(t, L, pts[:, 0]), np.interp(t, L, pts[:, 1])
        w1 = w0 if w1 is None else w1
        ws = w0 + (w1 - w0) * t / max(L[-1], 1e-6)
        for x, y, w in zip(xs, ys, ws):
            self.dome(x, y, w, h * min(1.0, (w / max(w0, w1)) ** 0.35))

    def leaf(self, base, ang, length, width, bend=0.0, lobes=3, h=0.9):
        """An acanthus-like leaf from base, pointing at angle ang (radians, image space), with lobed edges, a
        sunken midrib, and a sideways bend (in leaf widths)."""
        c, s = math.cos(ang), math.sin(ang)
        mx, my = base[0] + c * length / 2, base[1] + s * length / 2
        win = self._window(mx, my, length / 2 + width * (2 + abs(bend)))
        if win is None:
            return
        x0, x1, y0, y1, xx, yy = win
        dx, dy = xx - base[0], yy - base[1]
        u = (dx * c + dy * s) / length
        uc = np.clip(u, 0, 1)
        v = (-dx * s + dy * c) - bend * width * uc ** 2
        hw = width * np.clip(np.sin(np.pi * uc), 0, 1) ** 0.75 * (1 - 0.45 * uc) * (0.78 + 0.22 * np.abs(np.cos(np.pi * lobes * uc)))
        hw = np.maximum(hw, 1e-3)
        prof = np.sqrt(np.clip(1 - (v / hw) ** 2, 0, 1))
        val = h * prof * (0.6 + 0.4 * np.clip(np.sin(np.pi * uc), 0, 1) ** 0.5)
        val -= 0.22 * h * np.exp(-(v / (0.12 * hw + 0.7)) ** 2) * (uc < 0.88)
        self.put(x0, x1, y0, y1, np.where((u > 0) & (u < 1) & (np.abs(v) < hw), np.clip(val, 0, None), 0))

    def disc_cut(self, x, y, r):
        yy, xx = np.mgrid[0:self.h, 0:self.w]
        self.a[(xx + 0.5 - x) ** 2 + (yy + 0.5 - y) ** 2 < r * r] = 0

    def shape(self, inside_dist, bevel, h=1.0):
        """A flat-topped shape with chamfered sides, from a signed 'distance inside' field over the whole canvas."""
        np.maximum(self.a, h * np.clip(inside_dist / bevel, 0, 1) ** 0.7, out=self.a)


def bezier(p0, t0, p1, t1, k0, k1, n=60):
    p0, p1, t0, t1 = (np.asarray(v, float) for v in (p0, p1, t0, t1))
    c0, c1 = p0 + t0 * k0, p1 - t1 * k1
    t = np.linspace(0, 1, n)[:, None]
    return (1 - t) ** 3 * p0 + 3 * (1 - t) ** 2 * t * c0 + 3 * (1 - t) * t ** 2 * c1 + t ** 3 * p1


def curl(C, r0, a0, sgn, turns=1.3, shrink=0.22, n=240):
    """A spiral round centre C from radius r0 at angle a0, turning sgn (+1 = clockwise on screen), shrinking to
    r0 * shrink. Returns the points, and the start tangent."""
    th = np.linspace(0, turns * 2 * math.pi, n)
    k = -math.log(shrink) / (turns * 2 * math.pi)
    r = r0 * np.exp(-k * th)
    ang = a0 + sgn * th
    pts = np.c_[C[0] + r * np.cos(ang), C[1] + r * np.sin(ang)]
    tan = np.array([-math.sin(a0), math.cos(a0)]) * sgn
    return pts, tan


def scroll(cv, S, tS, C, r0, a0, sgn, w, turns=1.3, leaves=True, rng=None):
    """A branch from stem point S (stem tangent tS) into a curl round C: tapering, with a bud at its end and
    leaves sprouting from the outside of its first turn."""
    pts, tan = curl(C, r0, a0, sgn, turns)
    P = pts[0]
    k = np.linalg.norm(P - np.asarray(S)) * 0.45
    branch = bezier(S, tS, P, tan, k, k)
    path = np.vstack([branch, pts[1:]])
    cv.stroke(path, w, w * 0.45)
    end = pts[-1]
    cv.dome(end[0], end[1], w * 1.25, 0.85)
    if leaves:
        for f, lf in ((0.12, 1.0), (0.27, 0.9), (0.42, 0.7), (0.56, 0.5)):
            i = int(len(pts) * f)
            p = pts[i]
            out = p - np.asarray(C)
            out /= np.linalg.norm(out)
            t = pts[min(i + 1, len(pts) - 1)] - pts[i]
            t /= np.linalg.norm(t)
            d = out * 0.3 + t * 0.95
            ang = math.atan2(d[1], d[0])
            cv.leaf(p, ang, r0 * 0.95 * lf, r0 * 0.3 * lf, bend=-sgn * 1.4, lobes=4, h=0.85)


def vine_band(cv, x0, x1, yc, half, lam, w, phase=0.0, leaves=True):
    """A running vine (rinceau) between yc - half and yc + half, from x0 to x1: a wavy stem with a curl filling the
    space over every trough and under every crest. Periodic in lam (drawn a period past both ends, so it tiles
    when the width is a multiple of lam)."""
    A = half * 0.32
    xs = np.arange(x0 - lam * 1.5, x1 + lam * 1.5, 1.0)
    ph = lambda x: 2 * math.pi * (x - x0) / lam + phase
    stem_y = lambda x: yc + A * math.sin(ph(x))
    stem_t = lambda x: np.array([1.0, A * 2 * math.pi / lam * math.cos(ph(x))]) / \
        math.hypot(1.0, A * 2 * math.pi / lam * math.cos(ph(x)))
    cv.stroke(np.c_[xs, [stem_y(x) for x in xs]], w)
    space = half + A                                    # free height over a trough / under a crest
    r0 = space * 0.36
    k0 = int(math.floor((x0 - lam * 1.5 - x0) / lam))
    k1 = int(math.ceil((x1 + lam * 1.5 - x0) / lam))
    for k in range(k0, k1):
        for up in (True, False):
            # trough (stem lowest) at phase pi/2: curl above; crest at 3pi/2: curl below
            base = x0 + (k + (0.25 if up else 0.75)) * lam - phase * lam / (2 * math.pi)
            Cx = base - lam * 0.02
            Cy = (yc - half + 0.5 * space) if up else (yc + half - 0.5 * space)
            Sx = base + lam * 0.17
            S = (Sx, stem_y(Sx))
            scroll(cv, S, stem_t(Sx), (Cx, Cy), r0, 0.0, -1 if up else 1, w * 0.85, leaves=leaves)
            if leaves:
                # a sheath leaf where the branch leaves the stem, pointing on along the stem
                t = stem_t(Sx)
                ang = math.atan2(t[1], t[0]) + (0.35 if up else -0.35)
                cv.leaf(S, ang, lam * 0.26, lam * 0.06, bend=(1.0 if up else -1.0), lobes=4, h=0.8)
                cv.leaf(S, ang + (0.9 if up else -0.9), lam * 0.14, lam * 0.04, bend=(1.5 if up else -1.5), h=0.75)
                # and a little tendril curling the other way
                Tx = base + lam * 0.36
                TS = (Tx, stem_y(Tx))
                tc = (Tx + lam * 0.05, stem_y(Tx) + (r0 * 0.55 if up else -r0 * 0.55))
                scroll(cv, TS, stem_t(Tx), tc, r0 * 0.28, math.pi, 1 if up else -1, w * 0.35, turns=1.1,
                       leaves=False)


def ring(cv, x, y, r, width, h=0.9):
    yy, xx = np.mgrid[0:cv.h, 0:cv.w]
    d = np.hypot(xx + 0.5 - x, yy + 0.5 - y)
    np.maximum(cv.a, h * np.sqrt(np.clip(1 - ((d - r) / width) ** 2, 0, 1)), out=cv.a)


def rect_dist(xx, yy, cx, cy, hw, hh, ang=0.0):
    c, s = math.cos(ang), math.sin(ang)
    dx, dy = xx - cx, yy - cy
    u, v = dx * c + dy * s, -dx * s + dy * c
    return np.minimum(hw - np.abs(u), hh - np.abs(v))


def orthodox_cross(cv, cx, cy, hgt, bevel=None, h=1.0):
    """Three-bar cross, hgt tall, centred on (cx, cy): head bar, wide arms, slanted foot bar."""
    yy, xx = np.mgrid[0:cv.h, 0:cv.w].astype(np.float32) + 0.5
    t = hgt * 0.09
    top = cy - hgt / 2
    d = rect_dist(xx, yy, cx, cy, t / 2, hgt / 2)
    d = np.maximum(d, rect_dist(xx, yy, cx, top + hgt * 0.17, hgt * 0.15, t * 0.38))
    d = np.maximum(d, rect_dist(xx, yy, cx, top + hgt * 0.36, hgt * 0.27, t / 2))
    d = np.maximum(d, rect_dist(xx, yy, cx, cy + hgt * 0.3, hgt * 0.2, t * 0.4, ang=math.radians(-22)))
    cv.shape(d, bevel or t * 0.4, h)


def save_png16(path, arr):
    h, w = arr.shape
    d = (np.clip(arr, 0, 1) * 65535 + 0.5).astype(">u2")
    raw = b"".join(b"\x00" + d[i].tobytes() for i in range(h))

    def chunk(t, b):
        return struct.pack(">I", len(b)) + t + b + struct.pack(">I", zlib.crc32(t + b) & 0xFFFFFFFF)

    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 16, 0, 0, 0, 0)) +
                chunk(b"IDAT", zlib.compress(raw, 6)) + chunk(b"IEND", b""))


def save_png8(path, arr):
    h, w = arr.shape
    d = (np.clip(arr, 0, 1) * 255 + 0.5).astype(np.uint8)
    raw = b"".join(b"\x00" + d[i].tobytes() for i in range(h))

    def chunk(t, b):
        return struct.pack(">I", len(b)) + t + b + struct.pack(">I", zlib.crc32(t + b) & 0xFFFFFFFF)

    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 0, 0, 0, 0)) +
                chunk(b"IDAT", zlib.compress(raw, 6)) + chunk(b"IEND", b""))


def soften(arr, r=1):
    """A light box blur (twice), so the stamped stems have smooth flanks."""
    for _ in range(2):
        for axis in (0, 1):
            arr = sum(np.roll(arr, k, axis=axis) for k in range(-r, r + 1)) / (2 * r + 1)
    return arr


# ---------------------------------------------------------------- the five ornaments (when run as a script; other
# scripts import the drawing helpers above, e.g. mrs_magic_paint.py)
def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default="D:/PianoMR Assets/BellTower/Ornaments/code")
    ap.add_argument("--sheet", default=os.path.join(HERE, "previews", "ornaments_code.png"))
    a = ap.parse_args()

    # ---------------------------------------------------------------- the five ornaments
    os.makedirs(a.out, exist_ok=True)
    results = {}

    # 1: apron side panel, the medallion hole at 70% across
    W, H = 1536, 1024
    cv = Canvas(W, H)
    mx, my, mr = 0.70 * W, 0.5 * H, 0.57 * H / 2
    vine_band(cv, 60, W - 60, H / 2, H / 2 - 80, (W - 120) / 3.0, 12, phase=0.0)
    cv.disc_cut(mx, my, mr + 18)
    ring(cv, mx, my, mr + 26, 7, 0.7)                   # a bead round the medallion, where the stems meet it
    results["1_panel"] = cv.a

    # 2: cheek strip with a cross medallion 1/4 from the left
    cv = Canvas(W, H)
    half = H / 6
    vine_band(cv, 0, W, H / 2, half - 12, W / 4.5, 8)
    cx, cr = W * 0.25, half * 0.82
    cv.disc_cut(cx, H / 2, cr + 14)
    ring(cv, cx, H / 2, cr, 11, 0.95)
    orthodox_cross(cv, cx, H / 2, cr * 1.45)
    results["2_cheek"] = cv.a

    # 3: rail border, tileable (the width is a whole number of vine periods)
    cv = Canvas(W, H)
    vine_band(cv, 0, W, H / 2, H / 12 - 6, W / 6, 5)
    results["3_rail"] = cv.a

    # 4: sunburst
    S = 1024
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32) + 0.5
    ox, oy = S / 2, S - 0.5
    r = np.hypot(xx - ox, yy - oy)
    th = np.degrees(np.arctan2(oy - yy, xx - ox))       # 0 = right, 90 = straight up
    sun = np.zeros((S, S), np.float32)
    n = 31
    rng = np.random.default_rng(7)
    for i in range(n):
        centre = 180 * (i + 0.5) / n
        long_ray = i % 2 == 0
        r_out = (0.47 if long_ray else 0.39) * S * (1 + rng.uniform(-0.02, 0.02))
        half_w = (1.6 if long_ray else 1.1) * (1 + rng.uniform(-0.15, 0.15))     # degrees at the outer end
        r_in = 0.09 * S
        taper = np.clip((r - r_in) / (r_out - r_in), 0, 1)
        wdeg = half_w * (0.35 + 0.65 * taper)
        across = np.abs(th - centre) / wdeg
        val = np.clip(1 - across, 0, 1) ** 0.6 * (r > r_in) * (r < r_out)
        val *= 1 - 0.4 * np.clip((r - (r_out - 0.06 * S)) / (0.06 * S), 0, 1)    # a little lower at the tip
        sun = np.maximum(sun, val * (th > 0) * (th < 180))
    results["4_sunburst"] = sun

    # 5: leg face, a cross above a climbing vine, in the middle third
    W5, H5 = 1024, 1536
    cv = Canvas(W5, H5)
    col_w = W5 / 3
    orthodox_cross(cv, W5 / 2, 300, 420)
    vine = Canvas(1536 - 600 - 60, int(col_w))          # drawn lying down, then stood up
    vine_band(vine, 0, vine.w, vine.h / 2, vine.h / 2 - 10, vine.w / 2.5, 9)
    stood = np.rot90(vine.a, 1)                          # its left end at the bottom
    cv.a[600:600 + stood.shape[0], int(W5 / 2 - stood.shape[1] / 2):int(W5 / 2 - stood.shape[1] / 2) + stood.shape[1]] = \
        np.maximum(cv.a[600:600 + stood.shape[0], int(W5 / 2 - stood.shape[1] / 2):int(W5 / 2 - stood.shape[1] / 2) +
                        stood.shape[1]], stood)
    results["5_leg"] = cv.a

    for name, arr in results.items():
        arr = soften(np.clip(arr, 0, 1))
        results[name] = arr
        save_png16(os.path.join(a.out, name + ".png"), arr)
        print("[ornaments] wrote", os.path.join(a.out, name + ".png"), arr.shape)


    # ---------------------------------------------------------------- contact sheet (a third of the size; the rail twice
    # side by side, to show the tiling)
    def third(arr):
        h, w = arr.shape[0] // 3 * 3, arr.shape[1] // 3 * 3
        return arr[:h, :w].reshape(h // 3, 3, w // 3, 3).mean((1, 3))


    tiles = {k: third(v) for k, v in results.items()}
    tiles["3_rail"] = np.hstack([tiles["3_rail"]] * 2)[:, 256:256 + 512]
    sheet = np.full((341 + 512 + 30, 512 * 3 + 40), 0.25, np.float32)
    x = 10
    for k in ("1_panel", "2_cheek", "3_rail"):
        t = tiles[k]
        sheet[10:10 + t.shape[0], x:x + t.shape[1]] = t
        x += 522
    t = tiles["4_sunburst"]
    sheet[361:361 + t.shape[0], 10:10 + t.shape[1]] = t
    t = tiles["5_leg"]
    sheet[361:361 + t.shape[0], 400:400 + t.shape[1]] = t
    os.makedirs(os.path.dirname(a.sheet), exist_ok=True)
    save_png8(a.sheet, sheet)
    print("[ornaments] sheet", a.sheet)


if __name__ == "__main__":
    main()
