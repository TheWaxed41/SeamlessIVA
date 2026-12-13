"""Blender side of tools/traceoutline.py: find a hatch's painted line in a square-on render, along rays."""
import json
import math
import sys

import bpy
import numpy as np

job = json.load(open(sys.argv[sys.argv.index("--") + 1]))
img = bpy.data.images.load(job["png"])
w, h = img.size
px = np.empty(w * h * 4, dtype=np.float32)
img.pixels.foreach_get(px)
px = px.reshape(h, w, 4)  # row 0 is the bottom
lum = px[..., 0] * 0.3 + px[..., 1] * 0.59 + px[..., 2] * 0.11
scale = w / job["across"]  # pixels per metre; the door's middle (u, v) = (0, 0) is the image centre


def at(u, v):
    x = w / 2 + u * scale
    y = h / 2 + v * scale
    xi, yi = int(round(x)), int(round(y))
    if 0 <= xi < w and 0 <= yi < h:
        return float(lum[yi, xi])
    return float("nan")


outline = job["outline"]
cu = sum(p[0] for p in outline) / len(outline)
cv = sum(p[1] for p in outline) / len(outline)


def ray_hit(dx, dy):
    best = None
    n = len(outline)
    for i in range(n):
        ax, ay = outline[i]; bx, by = outline[(i + 1) % n]
        ex, ey = bx - ax, by - ay
        den = dx * ey - dy * ex
        if abs(den) < 1e-12:
            continue
        t = ((ax - cu) * ey - (ay - cv) * ex) / den
        s = ((ax - cu) * dy - (ay - cv) * dx) / den
        if t > 0 and -1e-9 <= s <= 1 + 1e-9 and (best is None or t < best):
            best = t
    return best


band, step = job["band"], 1.0 / scale
out = []
for k in range(job["rays"]):
    a = 2 * math.pi * k / job["rays"]
    dx, dy = math.cos(a), math.sin(a)
    t0 = ray_hit(dx, dy)
    if t0 is None:
        continue
    ts = np.arange(max(0.02, t0 - band), t0 + band, step)
    vals = np.array([at(cu + dx * t, cv + dy * t) for t in ts])
    if np.isnan(vals).any() or len(vals) < 9:
        out.append({"a": a, "t0": t0, "t": None})
        continue
    sm = np.convolve(vals, np.ones(5) / 5, mode="same")
    i = int(np.argmin(sm[2:-2])) + 2
    lo = float(sm[i])
    base = float(np.median(vals))
    if job.get("mode") == "grad":
        # the sharpest change in brightness (a panel's edge), nearest the old outline when there are several
        g = np.abs(np.gradient(sm))
        g[:3] = 0; g[-3:] = 0
        k = np.argsort(g)[::-1]
        top = g[k[0]]
        cands = [j for j in k[:12] if g[j] > top * 0.6]
        j = min(cands, key=lambda j: abs(ts[j] - t0))
        t, width = float(ts[j]), 0.0
        ok = top > job.get("minGrad", 0.01)
        out.append({"a": a, "t0": t0, "t": t if ok else None, "width": width, "grad": float(top)})
        continue
    if job.get("mode", "line") == "line":
        # the dark line's middle: between where it falls below and rises back above halfway to the surround (the
        # surround from the brighter part of the window: a wide line can fill half of it)
        base = float(np.percentile(vals, 85))
        half = (lo + base) / 2
        j0 = i
        while j0 > 0 and sm[j0 - 1] < half:
            j0 -= 1
        j1 = i
        while j1 < len(sm) - 1 and sm[j1 + 1] < half:
            j1 += 1
        t = float((ts[j0] + ts[j1]) / 2)
        width = float(ts[j1] - ts[j0])
        if j0 == 0 or j1 == len(sm) - 1:
            # the line runs off the window: not found whole
            out.append({"a": a, "t0": t0, "t": None})
            continue
    else:
        t, width = float(ts[i]), 0.0
    ok = lo < base * job.get("contrast", 0.75)
    out.append({"a": a, "t0": t0, "t": t if ok else None, "width": width, "dark": lo, "surround": base})
json.dump({"centre": [cu, cv], "rays": out}, open(job["out"], "w"))
