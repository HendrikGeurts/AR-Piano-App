"""
The painted look of the Mrs Magic piano case (run by mrs_magic_piano.py unless --look clay; it shares that script's
globals): cream paint over wood, gilding, gold pinstripes drawn here in code, and the ChatGPT ornament pictures
(D:/PianoMR Assets/MrsMagic/Ornaments/, see the case's DESIGN.md entry for the prompt) projected flat onto their
faces:

    1_garland.png    painted rose garland, a band in the middle third, tileable: the rail under the keys, a band on
                     the deck just behind the keys, the cheeks' outer faces, beside the apron's centre bouquet
    2_bouquet.png    painted bouquet: the middle of the apron's centre panel
    3_spray.png      painted spray: the apron's side panels
    4_rose.png       painted rose: inside the cartouches' ovals
    5_cartouche.png  gold relief (height map): the middle of the rail and of the deck band
    6_corner.png     gold relief: the corners of the apron panels

Painted pictures are keyed off their cream background (the cream becomes the case's own paint); gold ones turn into
raised gilding where they're light. A picture that isn't there yet is skipped, so the case can be painted and
baked before all of them exist. Fitted copies go to <ornaments>/fitted/.
"""
import math
import os
import struct
import zlib

import bpy
import numpy as np

CREAM_SRGB = (0.96, 0.91, 0.83)           # the concept's ivory case (#F3E6D2), a touch lighter for the backlight
GOLD_LIN = (0.80, 0.57, 0.25)
PPM = 2500                                # pixels per meter of the code-drawn pinstripe maps


def lin(c):
    return tuple(((v + 0.055) / 1.055) ** 2.4 if v > 0.04045 else v / 12.92 for v in c)


# ---------------------------------------------------------------- images
def save_png16(path, arr):
    h, w = arr.shape
    d = (np.clip(arr, 0, 1) * 65535 + 0.5).astype(">u2")
    raw = b"".join(b"\x00" + d[i].tobytes() for i in range(h))

    def chunk(t, b):
        return struct.pack(">I", len(b)) + t + b + struct.pack(">I", zlib.crc32(t + b) & 0xFFFFFFFF)
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 16, 0, 0, 0, 0)) +
                chunk(b"IDAT", zlib.compress(raw, 6)) + chunk(b"IEND", b""))


def save_png_rgba(path, rgba):
    h, w, _ = rgba.shape
    d = (np.clip(rgba, 0, 1) * 255 + 0.5).astype(np.uint8)
    raw = b"".join(b"\x00" + d[i].tobytes() for i in range(h))

    def chunk(t, b):
        return struct.pack(">I", len(b)) + t + b + struct.pack(">I", zlib.crc32(t + b) & 0xFFFFFFFF)
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)) +
                chunk(b"IDAT", zlib.compress(raw, 6)) + chunk(b"IEND", b""))


def load_rgb(path):
    """Row 0 = top, values as stored (sRGB for pictures)."""
    im = bpy.data.images.load(path)
    im.colorspace_settings.name = "Non-Color"           # raw values, no conversion
    w, h = im.size
    ch = im.channels
    px = np.array(im.pixels[:], np.float32).reshape(h, w, ch)[::-1]
    bpy.data.images.remove(im)
    return px[..., :3] if ch >= 3 else np.repeat(px[..., :1], 3, 2)


def blur(arr, r):
    for _ in range(2):
        for axis in (0, 1):
            n = arr.shape[axis]
            pd = np.pad(arr, [(r, r) if ax == axis else (0, 0) for ax in range(arr.ndim)], mode="edge")
            c = np.cumsum(pd, axis=axis, dtype=np.float64)
            c = np.concatenate([np.zeros_like(np.take(c, [0], axis=axis)), c], axis=axis)
            arr = (np.take(c, np.arange(2 * r + 1, 2 * r + 1 + n), axis=axis) -
                   np.take(c, np.arange(n), axis=axis)) / (2 * r + 1)
    return arr.astype(np.float32)


def key_painting(rgb, rows=None):
    """A painting on flat cream -> straight-alpha RGBA: alpha from the distance to the background colour (the median
    of the picture's border), the colour un-mixed from the background where the paint is thin. rows = (top, bottom)
    share of the height to keep (the garland's band); everything else is cleared."""
    h, w, _ = rgb.shape
    border = np.concatenate([rgb[:8].reshape(-1, 3), rgb[-8:].reshape(-1, 3), rgb[:, :8].reshape(-1, 3),
                             rgb[:, -8:].reshape(-1, 3)])
    bg = np.median(border, 0)
    d = np.sqrt(((rgb - bg) ** 2).sum(-1))
    a = np.clip((d - 0.035) / 0.10, 0, 1)
    a = a * a * (3 - 2 * a)
    if rows is not None:
        y = (np.arange(h) + 0.5) / h
        keep = np.clip((y - rows[0]) / 0.015, 0, 1) * np.clip((rows[1] - y) / 0.015, 0, 1)
        a *= keep[:, None]
    col = bg + (rgb - bg) / np.maximum(a, 0.08)[..., None]
    col = np.where(a[..., None] > 0.02, np.clip(col, 0, 1), np.array(CREAM_SRGB, np.float32))
    print(f"[mrsmagic_piano] keyed a painting: background {np.round(bg, 3)}, {100 * (a > 0.5).mean():.1f}% paint")
    return np.concatenate([col, a[..., None]], -1)


def relief(lum):
    """A gold picture (white relief on black) as a height map: the shape from its outline, rounded at the edges, the
    picture's own shading on top (as for Bell Tower's ornaments)."""
    m = np.clip((lum - 0.10) / 0.18, 0, 1)
    m = m * m * (3 - 2 * m)
    return np.clip(m * (0.45 * np.clip(blur(m, 4) * 1.15, 0, 1) + 0.55 * lum), 0, 1)


# ---------------------------------------------------------------- code-drawn pinstripes
def polygon_sdf(px, py, poly):
    """Signed distance (positive inside) from points to a closed polygon [(x, y), ...]."""
    poly = np.asarray(poly, np.float64)
    d = np.full(px.shape, np.inf)
    inside = np.zeros(px.shape, bool)
    for i in range(len(poly)):
        (x0, y0), (x1, y1) = poly[i], poly[(i + 1) % len(poly)]
        ex, ey = x1 - x0, y1 - y0
        t = np.clip(((px - x0) * ex + (py - y0) * ey) / max(ex * ex + ey * ey, 1e-12), 0, 1)
        d = np.minimum(d, np.hypot(px - x0 - t * ex, py - y0 - t * ey))
        cross = ((y0 > py) != (y1 > py)) & (px < x0 + (py - y0) * ex / np.where(ey == 0, 1e-12, ey))
        inside ^= cross
    return np.where(inside, d, -d)


def line(sdf, half_w):
    """A pinstripe along the zero line of sdf (meters), rounded across."""
    return np.sqrt(np.clip(1 - (sdf / half_w) ** 2, 0, 1)) * 0.6


def smin(a, b, k):
    h = np.clip(0.5 + 0.5 * (b - a) / k, 0, 1)
    return b * (1 - h) + a * h - k * h * (1 - h)


# ---------------------------------------------------------------- shader nodes
def node(nt, kind, **inputs):
    n = nt.nodes.new(kind)
    for k, v in inputs.items():
        n.inputs[k].default_value = v
    return n


def link_or_set(nt, sock, v):
    if isinstance(v, bpy.types.NodeSocket):
        nt.links.new(v, sock)
    else:
        sock.default_value = v


def vmath(nt, op, a_, b_):
    n = nt.nodes.new("ShaderNodeVectorMath")
    n.operation = op
    link_or_set(nt, n.inputs[0], a_)
    link_or_set(nt, n.inputs[1], b_)
    return n.outputs["Value"] if op == "DOT_PRODUCT" else n.outputs["Vector"]


def fmath(nt, op, a_, b_=None):
    n = nt.nodes.new("ShaderNodeMath")
    n.operation = op
    link_or_set(nt, n.inputs[0], a_)
    if b_ is not None:
        link_or_set(nt, n.inputs[1], b_)
    return n.outputs[0]


def mix(nt, fac, c0, c1, blend="MIX"):
    n = nt.nodes.new("ShaderNodeMix")
    n.data_type = "RGBA"
    n.blend_type = blend
    link_or_set(nt, n.inputs["Factor"], fac)
    link_or_set(nt, n.inputs[6], c0)
    link_or_set(nt, n.inputs[7], c1)
    return n.outputs[2]


def run(g):
    a, B = g["a"], g["B"]
    orn_dir = a.ornaments
    fit_dir = os.path.join(orn_dir, "fitted")
    os.makedirs(fit_dir, exist_ok=True)
    KEY_LEN, DECK_TOP, DECK_END = g["KEY_LEN"], g["DECK_TOP"], g["DECK_END"]
    XL, XR, CHEEK_W, CX = g["XL"], g["XR"], g["CHEEK_W"], g["CX"]
    RAIL_TOP, RAIL_BOT, RAIL_FACE, APRON_FACE = g["RAIL_TOP"], g["RAIL_BOT"], g["RAIL_FACE"], g["APRON_FACE"]
    BOTTOM, FRONT = g["BOTTOM"], g["FRONT"]
    images = {}

    def image(name, arr, color):
        path = os.path.join(fit_dir, name + ".png")
        if color:
            save_png_rgba(path, arr)
        else:
            save_png16(path, arr)
        im = bpy.data.images.load(path)
        im.name = name
        if color:
            im.alpha_mode = "STRAIGHT"
        else:
            im.colorspace_settings.name = "Non-Color"
        images[name] = im
        return im

    # the ChatGPT pictures that are there, each cropped to what's painted / raised on it (ChatGPT doesn't keep to
    # the proportions asked for, so everything is placed by what's measured here)
    have, aspect, info = {}, {}, {}

    def bbox(mask, pad=0.015):
        """Rows and columns holding the picture's content (ignoring stray specks), with a small margin."""
        rows = np.where(mask.sum(1) >= 3)[0]
        cols = np.where(mask.sum(0) >= 3)[0]
        h, w = mask.shape
        p = int(pad * max(h, w))
        return max(rows[0] - p, 0), min(rows[-1] + 1 + p, h), max(cols[0] - p, 0), min(cols[-1] + 1 + p, w)

    def window(rgba, cx, cy, w, h):
        """The w x h pixel window centred on (cx, cy), transparent where it runs off the picture."""
        out = np.zeros((int(h), int(w), 4), np.float32)
        out[..., :3] = CREAM_SRGB
        x0, y0 = int(round(cx - w / 2)), int(round(cy - h / 2))
        sx0, sy0 = max(x0, 0), max(y0, 0)
        sx1, sy1 = min(x0 + int(w), rgba.shape[1]), min(y0 + int(h), rgba.shape[0])
        out[sy0 - y0:sy1 - y0, sx0 - x0:sx1 - x0] = rgba[sy0:sy1, sx0:sx1]
        return out

    for f, kind in (("1_garland", "paint"), ("2_bouquet", "paint"), ("3_spray", "paint"), ("5_cartouche", "gold"),
                    ("4_rose", "paint"), ("6_corner", "gold")):
        p = os.path.join(orn_dir, f + ".png")
        if not os.path.exists(p):
            print(f"[mrsmagic_piano] no {f}.png yet: that ornament is left out")
            continue
        rgb = load_rgb(p)
        if kind == "paint":
            arr = key_painting(rgb, (0.22, 0.78) if f == "1_garland" else None)
            al = arr[..., 3]
            if f == "1_garland":
                r0, r1, _, _ = bbox(al > 0.3, pad=0.005)
                arr = arr[r0:r1]                                  # full width: it tiles
                seam = np.abs(arr[:, 0] - arr[:, -1]).mean()
                print(f"[mrsmagic_piano] garland band rows {r0}-{r1}, seam difference {seam:.3f}")
            elif f == "4_rose":
                # the bloom (pink, not the green leaves), in a window shaped like the cartouche's oval, faded to
                # nothing at the oval's edge
                pink = (al > 0.5) & ((rgb[..., 0] - rgb[..., 1]) > 0.12)
                ys, xs = np.where(pink)
                bx0, bx1 = np.percentile(xs, [1, 99])
                by0, by1 = np.percentile(ys, [1, 99])
                oval_aspect = info.get("oval_aspect", 1.3)
                hh = (by1 - by0) * 1.0
                arr = window(arr, (bx0 + bx1) / 2, (by0 + by1) / 2, hh * oval_aspect, hh)
                yy, xx = np.mgrid[0:arr.shape[0], 0:arr.shape[1]]
                d = np.hypot((xx + 0.5) / arr.shape[1] * 2 - 1, (yy + 0.5) / arr.shape[0] * 2 - 1)
                arr[..., 3] *= np.clip((1 - d) / 0.06, 0, 1)
            else:
                r0, r1, c0, c1 = bbox(al > 0.3)
                arr = arr[r0:r1, c0:c1]
        else:
            arr = relief(rgb.mean(-1))
            r0, r1, c0, c1 = bbox(arr > 0.08, pad=0.004)
            arr = arr[r0:r1, c0:c1]
            if f == "5_cartouche":
                # the oval's inside: the longest dark run down the middle column, then across at its middle
                h, w = arr.shape
                col = arr[:, w // 2] < 0.05
                runs, start = [], None
                for y in range(h + 1):
                    on = y < h and col[y]
                    if on and start is None:
                        start = y
                    if not on and start is not None:
                        runs.append((y - start, start, y))
                        start = None
                _, ya, yb = max(runs)
                row = arr[(ya + yb) // 2] < 0.05
                xa = w // 2
                while xa > 0 and row[xa - 1]:
                    xa -= 1
                xb = w // 2
                while xb < w and row[xb]:
                    xb += 1
                info["oval"] = (xa / w, xb / w, ya / h, yb / h)           # shares of the cropped picture, y down
                info["oval_aspect"] = ((xb - xa) / w * arr.shape[1]) / (yb - ya)
                print(f"[mrsmagic_piano] cartouche oval: x {xa}-{xb}, y {ya}-{yb} of {w} x {h}")
        have[f] = image(f, arr, kind == "paint")
        aspect[f] = arr.shape[1] / arr.shape[0]

    # ---------------------------------------------------------------- where everything goes (keyboard space)
    # A band of height Hb holds the garland (its cropped band = Hb, so one tile is Hb * its aspect long) and, in the
    # middle, the cartouche (as tall as the band) with the rose filling its oval.
    deck_x0, deck_x1 = XL + CHEEK_W, XR - CHEEK_W
    deck_z0, deck_z1 = KEY_LEN, DECK_END - 0.012
    inset = 0.012
    deck_band = (KEY_LEN + inset + 0.008, KEY_LEN + inset + 0.008 + 0.05)          # z range, Hb = 5 cm
    rail_band = (RAIL_BOT + 0.0115 + 0.0035, RAIL_TOP - 0.0035 - 0.0035)            # y range, between the beads
    cheek_poly = g["cheek_profile"]                                                # (z, y), back to front on top
    cheek_band = (-0.076, -0.044)                                                  # y range on the cheeks
    cheek_z = (0.075, DECK_END - 0.05)

    def band_areas(axis_u, u_sign, centre_u, band, normal, cart, plane_v, half_len=None, gap=None):
        """Projections for a garland band (mirrored at centre_u, a gap round the middle when there's a cartouche
        or `gap`) and the cartouche + rose in the middle. axis_u: 'x' or 'z'; plane_v: 'y' or 'z'."""
        Hb = band[1] - band[0]
        out = []
        V = {"y": (0, 1, 0), "z": (0, 0, 1)}[plane_v]
        U = {"x": (1, 0, 0), "z": (0, 0, 1)}[axis_u]
        ui, vi = {"x": 0, "z": 2}[axis_u], {"y": 1, "z": 2}[plane_v]

        def org(u, v):
            o = [0.0, 0.0, 0.0]
            o[ui], o[vi] = u, v
            return o
        wid = 0.0
        if cart and "5_cartouche" in have:
            wid = Hb * aspect["5_cartouche"]
            out.append(dict(img="5_cartouche", kind="gold", origin=org(centre_u - u_sign * wid / 2, band[0]),
                            U=tuple(c * u_sign / wid for c in U), V=tuple(c / Hb for c in V), normal=normal))
            if "4_rose" in have:
                xa, xb, ya, yb = info["oval"]
                k = 0.97                                          # just inside the bead
                ou0, ou1 = centre_u - wid / 2 + xa * wid, centre_u - wid / 2 + xb * wid
                ov0, ov1 = band[0] + (1 - yb) * Hb, band[0] + (1 - ya) * Hb
                cu, cv = (ou0 + ou1) / 2, (ov0 + ov1) / 2
                rw, rh = (ou1 - ou0) * k, (ov1 - ov0) * k
                out.append(dict(img="4_rose", kind="paint", origin=org(cu - u_sign * rw / 2, cv - rh / 2),
                                U=tuple(c * u_sign / rw for c in U), V=tuple(c / rh for c in V), normal=normal))
        if "1_garland" in have:
            tile = Hb * aspect["1_garland"]
            g_ = gap if gap is not None else (wid / 2 + 0.006 if wid else None)
            out.append(dict(img="1_garland", kind="paint", origin=org(centre_u, band[0]),
                            U=tuple(c * u_sign / tile for c in U), V=tuple(c / Hb for c in V), normal=normal,
                            repeat=True, mirror_u=True, gap_u=(g_ / tile) if g_ else None,
                            clip_u=(half_len / tile) if half_len else None))
        return out

    # deck top: a gold pinstripe border, the garland band just behind the keys with a cartouche in the middle
    nx, nz = int((deck_x1 - deck_x0) * PPM), int((deck_z1 - deck_z0) * PPM)
    X, Z = np.meshgrid(deck_x0 + (np.arange(nx) + 0.5) / PPM, deck_z1 - (np.arange(nz) + 0.5) / PPM)
    r = 0.02
    qx = np.abs(X - (deck_x0 + deck_x1) / 2) - ((deck_x1 - deck_x0) / 2 - inset - r)
    qz = np.abs(Z - (deck_z0 + deck_z1) / 2) - ((deck_z1 - deck_z0) / 2 - inset - r)
    rr = np.hypot(np.maximum(qx, 0), np.maximum(qz, 0)) + np.minimum(np.maximum(qx, qz), 0) - r
    image("deck_pinstripe", line(rr, 0.0011), False)
    deck_areas = [dict(img="deck_pinstripe", kind="gold", origin=(deck_x0, 0, deck_z0),
                       U=(1 / (deck_x1 - deck_x0), 0, 0), V=(0, 0, 1 / (deck_z1 - deck_z0)), normal=(0, 1, 0))]
    deck_areas += band_areas("x", 1, CX, deck_band, (0, 1, 0), True, "z",
                             half_len=(deck_x1 - deck_x0) / 2 - inset - 0.012)

    # cheeks' outer faces: a pinstripe following the cheek's outline 12 mm in, from behind the rosette back
    z0c, z1c = -FRONT, DECK_END
    y0c, y1c = BOTTOM, max(y for _, y in cheek_poly)
    nz, ny = int((z1c - z0c) * PPM), int((y1c - y0c) * PPM)
    Zc, Yc = np.meshgrid(z0c + (np.arange(nz) + 0.5) / PPM, y1c - (np.arange(ny) + 0.5) / PPM)
    sd = smin(polygon_sdf(Zc, Yc, cheek_poly) - 0.012, Zc - 0.058, 0.012)
    image("cheek_pinstripe", line(sd, 0.0011), False)
    cheek_areas = {}
    for side, normal, sgn in (("L", (-1, 0, 0), 1), ("R", (1, 0, 0), -1)):
        # the pinstripe follows the cheek's own outline: the same mapping on both sides
        ar = [dict(img="cheek_pinstripe", kind="gold", origin=(0, y0c, z0c), U=(0, 0, 1 / (z1c - z0c)),
                   V=(0, 1 / (y1c - y0c), 0), normal=normal)]
        if "1_garland" in have:
            ar += band_areas("z", sgn, (cheek_z[0] + cheek_z[1]) / 2, cheek_band, normal, False, "y",
                             half_len=(cheek_z[1] - cheek_z[0]) / 2)
        cheek_areas[side] = ar

    # the rail under the keys: garland and the cartouche in the middle
    rail_areas = band_areas("x", 1, CX, rail_band, (0, 0, -1), True, "y", half_len=(XR - XL) / 2 - 0.012)

    # the apron's panels: the bouquet in the middle of the centre one with the garland either side, a spray in each
    # side one, a gold flourish in every panel's corners
    apron_areas = []
    fw = g["fw"]
    for nm, x0, x1 in g["panels"]:
        y0 = g["panel_bottom"](x0, x1) + fw + 0.004
        y1 = g["P_TOP"] - fw - 0.004
        x0f, x1f = x0 + fw + 0.004, x1 - fw - 0.004
        fh = y1 - y0
        if nm == "Centre":
            gap = 0.04
            if "2_bouquet" in have:
                ih = fh * 0.98
                iw = ih * aspect["2_bouquet"]
                apron_areas.append(dict(img="2_bouquet", kind="paint", origin=(CX - iw / 2, y0 + (fh - ih) / 2, 0),
                                        U=(1 / iw, 0, 0), V=(0, 1 / ih, 0), normal=(0, 0, -1)))
                gap = iw / 2 + 0.008
            if "1_garland" in have:
                Hb = fh * 0.7
                band = (y0 + (fh - Hb) / 2, y0 + (fh + Hb) / 2)
                apron_areas += band_areas("x", 1, CX, band, (0, 0, -1), False, "y", half_len=x1f - CX - 0.004,
                                          gap=gap)
        elif "3_spray" in have:
            ih = fh * 0.95
            iw = ih * aspect["3_spray"]
            if iw > (x1f - x0f) * 0.62:
                iw = (x1f - x0f) * 0.62
                ih = iw / aspect["3_spray"]
            cxp = (x0f + x1f) / 2
            sgn = 1 if nm == "L" else -1                          # mirrored on the right
            apron_areas.append(dict(img="3_spray", kind="paint", origin=(cxp - sgn * iw / 2, (y0 + y1) / 2 - ih / 2, 0),
                                    U=(sgn / iw, 0, 0), V=(0, 1 / ih, 0), normal=(0, 0, -1)))
        if "6_corner" in have and nm != "Centre":
            sh = fh * 0.62
            sw = sh * aspect["6_corner"]
            for cx_, cy_, su, sv in ((x0f, y1, 1, -1), (x1f, y1, -1, -1), (x0f, y0, 1, 1), (x1f, y0, -1, 1)):
                # the picture's corner (its top left: u = 0, v = 1) at the panel's corner, growing into the panel
                apron_areas.append(dict(img="6_corner", kind="gold", origin=(cx_, cy_, 0), U=(su / sw, 0, 0),
                                        V=(0, sv / sh, 0), normal=(0, 0, -1), flip_v=True))
    return dict(have=have, images=images, deck=deck_areas, cheek=cheek_areas, rail=rail_areas, apron=apron_areas)


def project(nt, geo, B, im, origin, U, V, normal, repeat=False, mirror_u=False, gap_u=None, clip_u=None,
            flip_v=False, **_):
    """One picture projected flat onto the faces facing `normal`: u = (p - origin) . U, v = (p - origin) . V.
    Returns its texture node and the mask (1 where it applies)."""
    rel = vmath(nt, "SUBTRACT", geo.outputs["Position"], tuple(B(*origin)))
    u = vmath(nt, "DOT_PRODUCT", rel, tuple(B(*U)))
    v = vmath(nt, "DOT_PRODUCT", rel, tuple(B(*V)))
    u_raw = u
    if mirror_u:
        u = fmath(nt, "ABSOLUTE", u)
    if flip_v:
        v = fmath(nt, "SUBTRACT", 1.0, v)
    comb = nt.nodes.new("ShaderNodeCombineXYZ")
    nt.links.new(u, comb.inputs[0])
    nt.links.new(v, comb.inputs[1])
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = im
    tex.extension = "REPEAT" if repeat else "CLIP"
    tex.interpolation = "Cubic"
    nt.links.new(comb.outputs[0], tex.inputs["Vector"])
    mask = fmath(nt, "GREATER_THAN", vmath(nt, "DOT_PRODUCT", geo.outputs["Normal"], tuple(B(*normal))), 0.7)
    if repeat:
        mask = fmath(nt, "MULTIPLY", mask, fmath(nt, "MULTIPLY", fmath(nt, "GREATER_THAN", v, 0.0),
                                                 fmath(nt, "LESS_THAN", v, 1.0)))
    if gap_u is not None:
        mask = fmath(nt, "MULTIPLY", mask, fmath(nt, "GREATER_THAN", fmath(nt, "ABSOLUTE", u_raw), gap_u))
    if clip_u is not None:
        mask = fmath(nt, "MULTIPLY", mask, fmath(nt, "LESS_THAN", fmath(nt, "ABSOLUTE", u_raw), clip_u))
    return tex, mask


def build_paint(m, B, grain="x", areas=(), images=None):
    """Material m: cream paint over wood (faint brush strokes along the grain, a soft mottle), with the areas'
    paintings mixed in and gilding where their gold pictures are raised."""
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = node(nt, "ShaderNodeOutputMaterial")
    bsdf = node(nt, "ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs[0], out.inputs[0])
    geo = nt.nodes.new("ShaderNodeNewGeometry")
    stretch = {"x": (0.05, 1, 1), "z": (1, 0.05, 1), "y": (1, 1, 0.05)}[grain]          # Blender axes
    streak = node(nt, "ShaderNodeTexNoise", Scale=180.0, Detail=4.0, Roughness=0.6)
    nt.links.new(vmath(nt, "MULTIPLY", geo.outputs["Position"], stretch), streak.inputs["Vector"])
    mottle = node(nt, "ShaderNodeTexNoise", Scale=7.0, Detail=3.0)
    nt.links.new(geo.outputs["Position"], mottle.inputs["Vector"])
    # clean porcelain (the user, after the ornaments): only a breath of brush and mottle left in the cream
    shade = fmath(nt, "ADD", fmath(nt, "MULTIPLY", fmath(nt, "SUBTRACT", streak.outputs["Fac"], 0.5), 0.012),
                  fmath(nt, "MULTIPLY", fmath(nt, "SUBTRACT", mottle.outputs["Fac"], 0.5), 0.02))
    cream = lin(CREAM_SRGB)
    col = mix(nt, fmath(nt, "ADD", shade, 0.5), tuple(c * 0.94 for c in cream) + (1,),
              tuple(min(1.0, c * 1.04) for c in cream) + (1,))
    H = None
    for ar in areas:
        tex, mask = project(nt, geo, B, images[ar["img"]], **ar)
        if ar["kind"] == "paint":
            col = mix(nt, fmath(nt, "MULTIPLY", tex.outputs["Alpha"], mask), col, tex.outputs["Color"])
        else:
            hgt = fmath(nt, "MULTIPLY", tex.outputs["Color"], mask)
            H = hgt if H is None else fmath(nt, "MAXIMUM", H, hgt)
    rough = fmath(nt, "ADD", 0.22, fmath(nt, "MULTIPLY", streak.outputs["Fac"], 0.03))    # smoothness ~0.77
    bump_h = fmath(nt, "MULTIPLY", streak.outputs["Fac"], 0.01)
    if H is not None:
        cov = nt.nodes.new("ShaderNodeMapRange")
        cov.interpolation_type = "SMOOTHSTEP"
        cov.inputs["From Min"].default_value, cov.inputs["From Max"].default_value = 0.04, 0.16
        nt.links.new(H, cov.inputs["Value"])
        gold_shade = fmath(nt, "ADD", fmath(nt, "MULTIPLY", fmath(nt, "POWER", H, 0.7), 0.6), 0.4)
        gold = mix(nt, 1.0, GOLD_LIN + (1,), gold_shade, "MULTIPLY")
        col = mix(nt, cov.outputs[0], col, gold)
        nt.links.new(cov.outputs[0], bsdf.inputs["Metallic"])
        rough = fmath(nt, "ADD", fmath(nt, "MULTIPLY", rough, fmath(nt, "SUBTRACT", 1.0, cov.outputs[0])),
                      fmath(nt, "MULTIPLY", cov.outputs[0], 0.4))     # gilt paint: softer than the gold mouldings
        bump_h = fmath(nt, "ADD", bump_h, H)
    nt.links.new(col, bsdf.inputs["Base Color"])
    link_or_set(nt, bsdf.inputs["Roughness"], rough)
    bump = node(nt, "ShaderNodeBump", Strength=0.6, Distance=0.0012)
    nt.links.new(bump_h, bump.inputs["Height"])
    nt.links.new(bump.outputs[0], bsdf.inputs["Normal"])


def build_gold(m):
    """Gilding: warm gold, its roughness and colour varying a little (rubbed, old leaf)."""
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = node(nt, "ShaderNodeOutputMaterial")
    bsdf = node(nt, "ShaderNodeBsdfPrincipled", Metallic=1.0)
    nt.links.new(bsdf.outputs[0], out.inputs[0])
    noise = node(nt, "ShaderNodeTexNoise", Scale=70.0, Detail=4.0)
    rough = nt.nodes.new("ShaderNodeMapRange")
    nt.links.new(noise.outputs["Fac"], rough.inputs["Value"])
    rough.inputs["To Min"].default_value, rough.inputs["To Max"].default_value = 0.2, 0.42
    nt.links.new(rough.outputs[0], bsdf.inputs["Roughness"])
    col = mix(nt, noise.outputs["Fac"], tuple(c * 0.85 for c in GOLD_LIN) + (1,), GOLD_LIN + (1,))
    nt.links.new(col, bsdf.inputs["Base Color"])
