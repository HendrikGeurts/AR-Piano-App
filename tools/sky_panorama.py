"""Stitch several overlapping sky paintings (ChatGPT, each continuing its neighbour) into one 360-degree sky.

Each painting is treated as a cylindrical view from the eye: its columns are evenly spaced in yaw, its rows evenly
spaced in tan(elevation), the horizon on one row. The pieces' placement lives in a JSON file next to the output
(Environments/<Name>/Sky/Sky_Pieces.json), e.g.

    {"folder": "D:/PianoMR Assets/MrsMagic",
     "pieces": [{"file": "sky_painting.png", "left": -55, "widthDeg": 110, "horizonRow": 575}, ...]}

left = yaw of the painting's left edge in degrees right of straight ahead, widthDeg = how wide it is, horizonRow =
the horizon's row counted from the top. List the pieces in order round the circle (left to right, wrapping), the
first one straight ahead: its colours are kept, the others get matched to it. --register refines every piece but the
first against the ones before it (start from a rough guess). The output is an equirectangular PNG laid out for
Unity's Skybox/Panoramic (u = 0.25 straight ahead, u growing to the right). Above and below the paintings the
sky fades into colours taken from their top and bottom edges. The haze just above the horizon ahead is written
back into the JSON ("haze", sRGB 0-1) for the fog.

    python tools/sky_panorama.py PianoMR/Assets/PianoMR/Environments/MrsMagic/Sky/Sky_Pieces.json [--register]
        [--out .../Sky_Backdrop360.png] [--width 8192] [--preview previews/x.png]
Needs numpy and Pillow.
"""
import argparse, json, math, os
import numpy as np
from PIL import Image


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3 - 2 * t)


def wrap(a):
    """Angle difference to -180..180."""
    return (a + 180.0) % 360.0 - 180.0


class Piece:
    def __init__(self, folder, d):
        self.d = d
        im = Image.open(os.path.join(folder, d["file"])).convert("RGB")
        self.rgb = np.asarray(im, dtype=np.float32) / 255.0
        self.lum = self.rgb.mean(axis=2)
        self.h, self.w = self.lum.shape
        self.gain = np.ones(3, np.float32)

    @property
    def left(self): return self.d["left"]
    @property
    def width(self): return self.d["widthDeg"]
    @property
    def dpp(self): return self.width / self.w          # degrees per pixel (and tan per px = radians of it)
    @property
    def hz(self): return self.d["horizonRow"]

    def coords(self, yaw, tan_e):
        x = np.mod(yaw - self.left, 360.0) / self.dpp
        r = self.hz - tan_e / math.radians(self.dpp)
        return x, r

    def inside(self, x, r, margin=0.0):
        return (x >= margin) & (x <= self.w - 1 - margin) & (r >= margin) & (r <= self.h - 1 - margin)

    def sample(self, img, x, r):
        """Bilinear sample of img (h, w[, c]) at x, r (clamped)."""
        x = np.clip(x, 0, self.w - 1.001); r = np.clip(r, 0, self.h - 1.001)
        x0 = x.astype(np.int32); r0 = r.astype(np.int32); fx = x - x0; fr = r - r0
        if img.ndim == 3: fx = fx[..., None]; fr = fr[..., None]
        a = img[r0, x0] * (1 - fx) + img[r0, x0 + 1] * fx
        b = img[r0 + 1, x0] * (1 - fx) + img[r0 + 1, x0 + 1] * fx
        return a * (1 - fr) + b * fr

    def top_elev(self): return math.degrees(math.atan(self.hz * math.radians(self.dpp)))
    def bottom_elev(self): return -math.degrees(math.atan((self.h - 1 - self.hz) * math.radians(self.dpp)))


# ---------------------------------------------------------------- registration
def register(piece, placed):
    """Search left / width / horizon row of piece so it best matches the pieces already placed (grey correlation)."""
    ys, xs = np.mgrid[0:piece.h:3, 0:piece.w:3]
    sub = piece.lum[ys, xs]

    def score(left, width, hz):
        dpp = width / piece.w
        yaw = left + xs * dpp
        tan_e = (hz - ys) * math.radians(dpp)
        ref = np.zeros(yaw.shape, np.float32); ok = np.zeros(yaw.shape, bool)
        for p in placed:
            x, r = p.coords(yaw, tan_e)
            m = p.inside(x, r, 8) & ~ok
            ref[m] = p.lum[r[m].astype(int), x[m].astype(int)]; ok |= m
        ok &= np.abs(tan_e) < 0.45
        if ok.sum() < 2000: return -1.0
        a = sub[ok] - sub[ok].mean(); b = ref[ok] - ref[ok].mean()
        return float((a * b).sum() / math.sqrt((a * a).sum() * (b * b).sum()))

    l0, w0, h0 = piece.left, piece.width, piece.hz
    best = (score(l0, w0, h0), l0, w0, h0)
    for w in np.arange(w0 * 0.9, w0 * 1.25, w0 * 0.04):          # coarse
        for hz in range(int(h0) - 60, int(h0) + 61, 8):
            for left in np.arange(l0 - 20, l0 + 20.1, 1.0):
                s = score(left, w, hz)
                if s > best[0]: best = (s, left, w, hz)
    _, l1, w1, h1 = best
    for w in np.arange(w1 - w0 * 0.04, w1 + w0 * 0.041, w0 * 0.01):  # fine
        for hz in range(int(h1) - 6, int(h1) + 7, 2):
            for left in np.arange(l1 - 1.5, l1 + 1.51, 0.25):
                s = score(left, w, hz)
                if s > best[0]: best = (s, left, w, hz)
    s, left, w, hz = best
    piece.d.update(left=round(float(left), 2), widthDeg=round(float(w), 2), horizonRow=float(hz))
    print(f"  {piece.d['file']}: correlation {s:.3f}, covers {left:.1f}..{left + w:.1f} deg, horizon row {hz}")


# ---------------------------------------------------------------- seams
def seam_weights(pieces, yaw):
    """Horizontal weight of each piece per yaw (sums to 1): a smooth crossfade in the middle of each overlap."""
    n = len(pieces)
    ws = []
    seams = []
    for i in range(n):
        a, b = pieces[i], pieces[(i + 1) % n]
        a_end = a.left + a.width
        overlap = wrap(a_end - b.left)                       # how far a runs past b's left edge
        if overlap <= 0: raise SystemExit(f"{a.d['file']} and {b.d['file']} don't overlap ({overlap:.1f} deg)")
        centre = b.left + overlap / 2
        half = min(overlap * 0.3, 7.0)
        seams.append((centre, half))
        print(f"  seam {a.d['file']} | {b.d['file']}: overlap {overlap:.1f} deg, centre {wrap(centre):.1f}, fade +-{half:.1f}")
    for i in range(n):
        lc, lh = seams[i - 1]                               # seam at this piece's left
        rc, rh = seams[i]                                   # seam at its right
        w = smoothstep(-lh, lh, wrap(yaw - lc)) * (1 - smoothstep(-rh, rh, wrap(yaw - rc)))
        # outside the piece's own span the products above can be nonzero on the far side: cut by coverage
        inside = np.mod(yaw - pieces[i].left, 360.0) <= pieces[i].width
        ws.append(np.where(inside, w, 0.0))
    total = np.maximum(sum(ws), 1e-6)
    return [w / total for w in ws]


# ---------------------------------------------------------------- colour matching
def match_colours(pieces):
    """Per-channel gain for every piece after the first, so neighbours agree where they overlap (least squares on log
    of the mean colour in each overlap, first piece fixed)."""
    n = len(pieces)
    rows, rhs = [], []
    for i in range(n):
        a, b = pieces[i], pieces[(i + 1) % n]
        ov = wrap(a.left + a.width - b.left)
        yaw = b.left + np.linspace(ov * 0.15, ov * 0.85, 60)
        el = np.radians(np.linspace(-20, 25, 50))
        Y, E = np.meshgrid(yaw, np.tan(el))
        xa, ra = a.coords(Y, E); xb, rb = b.coords(Y, E)
        ok = a.inside(xa, ra) & b.inside(xb, rb)
        ma = a.sample(a.rgb, xa[ok], ra[ok]).mean(axis=0)
        mb = b.sample(b.rgb, xb[ok], rb[ok]).mean(axis=0)
        row = np.zeros(n); row[i] = 1; row[(i + 1) % n] = -1   # log g_a - log g_b = log mb - log ma
        rows.append(row); rhs.append(np.log(mb) - np.log(ma))
    A = np.array(rows)[:, 1:]                                # first piece: gain 1
    for c in range(3):
        sol, *_ = np.linalg.lstsq(A, np.array([r[c] for r in rhs]), rcond=None)
        for k in range(1, n): pieces[k].gain[c] = math.exp(sol[k - 1])
    for p in pieces: print(f"  gain {p.d['file']}: {np.round(p.gain, 3).tolist()}")


# ---------------------------------------------------------------- the pano
def edge_colours(pieces, hw, yaw, band, blur_deg):
    """Mean colour of a band of rows (fractions of each painting's height, from the top) per output column, blended
    by the seam weights and blurred blur_deg wide in yaw (wrapping), so nothing streaks when stretched to the pole."""
    col = np.zeros((len(yaw), 3), np.float32)
    for p, w in zip(pieces, hw):
        x = np.mod(yaw - p.left, 360.0) / p.dpp
        prof = p.rgb[int(p.h * band[0]):int(p.h * band[1])].mean(axis=0) * p.gain   # (w, 3)
        xi = np.clip(x.astype(int), 0, p.w - 1)
        col += prof[xi] * w[:, None]
    k = max(3, int(len(yaw) * blur_deg / 360)) | 1
    pad = np.concatenate([col[-k:], col, col[:k]])
    cs = np.cumsum(np.vstack([np.zeros((1, 3)), pad]), axis=0)
    blur = (cs[k + k // 2 + 1: k + k // 2 + 1 + len(yaw)] - cs[k - k // 2: k - k // 2 + len(yaw)]) / k
    return blur.astype(np.float32)


def build(pieces, width):
    height = width // 2
    yaw = (np.arange(width) + 0.5) / width * 360.0 - 90.0     # u = 0.25 -> yaw 0
    yaw = wrap(yaw)
    hw = seam_weights(pieces, yaw)
    # above the paintings: their top edge colour, blurred more and more towards a single zenith colour; below: the
    # average colour of their lower clouds (not the edge row, which may be a bright cloud top), likewise
    top_n = edge_colours(pieces, hw, yaw, (0.03, 0.12), 30); top_w = edge_colours(pieces, hw, yaw, (0.03, 0.12), 150)
    bot_n = edge_colours(pieces, hw, yaw, (0.75, 0.97), 60); bot_w = edge_colours(pieces, hw, yaw, (0.75, 0.97), 180)
    zenith = top_w.mean(axis=0); nadir = bot_w.mean(axis=0)
    top_e = min(p.top_elev() for p in pieces); bot_e = max(p.bottom_elev() for p in pieces)
    print(f"  paintings reach {bot_e:.1f}..{top_e:.1f} deg everywhere; zenith {np.round(zenith, 3).tolist()}")
    out = np.zeros((height, width, 3), np.float32)
    fade_top, fade_bot = 5.0, 12.0
    for r0 in range(0, height, 128):
        rows = np.arange(r0, min(r0 + 128, height))
        elev = 90.0 - (rows + 0.5) / height * 180.0
        E = np.repeat(elev[:, None], width, axis=1)
        Y = np.repeat(yaw[None, :], len(rows), axis=0)
        T = np.tan(np.radians(np.clip(E, -89.9, 89.9)))
        paint = np.zeros(Y.shape + (3,), np.float32); cover = np.zeros(Y.shape, np.float32)
        for p, w in zip(pieces, hw):
            x, r = p.coords(Y, T)
            m = p.inside(x, r) & (w[None, :] > 0)
            if not m.any(): continue
            # fade out towards the painting's own top and bottom edges
            pe_top, pe_bot = p.top_elev(), p.bottom_elev()
            v = (1 - smoothstep(pe_top - fade_top, pe_top - 0.5, E)) * smoothstep(pe_bot + 0.5, pe_bot + fade_bot, E)
            wt = np.where(m, v * w[None, :], 0.0).astype(np.float32)
            c = np.zeros(Y.shape + (3,), np.float32)
            c[m] = p.sample(p.rgb, x[m], r[m]) * p.gain
            paint += c * wt[..., None]; cover += wt
        sw = smoothstep(top_e - fade_top, 65.0, E)[..., None]; up = smoothstep(55.0, 89.0, E)[..., None]
        bw = smoothstep(-bot_e - fade_bot, -bot_e + 15.0, -E)[..., None]; dn = smoothstep(50.0, 89.0, -E)[..., None]
        top = top_n[None] * (1 - sw) + top_w[None] * sw
        bot = bot_n[None] * (1 - bw) + bot_w[None] * bw
        ext = np.where(E[..., None] >= 0, top * (1 - up) + zenith * up, bot * (1 - dn) + nadir * dn)
        out[rows] = paint + ext * (1 - cover)[..., None]
    return np.clip(out, 0, 1), yaw


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("pieces")
    ap.add_argument("--out", default=None, help="default: Sky_Backdrop360.png next to the JSON")
    ap.add_argument("--width", type=int, default=8192)
    ap.add_argument("--register", action="store_true")
    ap.add_argument("--preview", default=None, help="also save a small strip of the result here")
    a = ap.parse_args()
    cfg = json.load(open(a.pieces))
    pieces = [Piece(cfg["folder"], d) for d in cfg["pieces"]]
    if a.register:
        print("registering")
        for i in range(1, len(pieces)): register(pieces[i], pieces[:i])
    print("matching colours"); match_colours(pieces)
    print("stitching"); img, yaw = build(pieces, a.width)
    out = a.out or os.path.join(os.path.dirname(a.pieces), "Sky_Backdrop360.png")
    Image.fromarray((img * 255 + 0.5).astype(np.uint8)).save(out)
    # the haze just above the horizon, ahead +-40 degrees
    h, w = img.shape[:2]
    r = slice(int(h * (0.5 - 2.5 / 180)), int(h * (0.5 - 0.5 / 180)))
    cols = np.abs(yaw) < 40
    haze = img[r][:, cols].reshape(-1, 3).mean(axis=0)
    cfg["haze"] = [round(float(c), 4) for c in haze]
    with open(a.pieces, "w") as f: json.dump(cfg, f, indent=2)
    print(f"wrote {out} ({w}x{h}); haze #{''.join(f'{int(c * 255 + 0.5):02X}' for c in haze)}")
    if a.preview:
        Image.fromarray((img * 255 + 0.5).astype(np.uint8)).resize((2048, 1024), Image.LANCZOS).save(a.preview)


if __name__ == "__main__":
    main()
