#!/usr/bin/env python3
"""Trace a hatch's painted outline from its texture: render the door square-on (tools/pv.sh ... --measure --bare),
then along rays from the outline's middle find the dark painted line within --band of the config's outline and
take its middle (or, with --edge inner, its inner edge: the door inside the line, the line left on the hull). Prints a convex `outline = ...` to paste in, and renders a check picture with the new outline.

    python3 tools/traceoutline.py <part> [door] [--band 0.04] [--rays 96] [--mode line|edge] [--across 1.2]
"""
import argparse
import json
import math
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def convex_hull(pts):
    pts = sorted(set((round(x, 4), round(y, 4)) for x, y in pts))
    if len(pts) < 3:
        return pts
    def cross(o, a, b):
        return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])
    lower, upper = [], []
    for p in pts:
        while len(lower) >= 2 and cross(lower[-2], lower[-1], p) <= 0:
            lower.pop()
        lower.append(p)
    for p in reversed(pts):
        while len(upper) >= 2 and cross(upper[-2], upper[-1], p) <= 0:
            upper.pop()
        upper.append(p)
    return lower[:-1] + upper[:-1]


def simplify(poly, tol):
    """Drop points that lie within tol of the line through their neighbours (keeps corners' curves)."""
    changed = True
    while changed and len(poly) > 8:
        changed = False
        for i in range(len(poly)):
            a, b, c = poly[i - 1], poly[i], poly[(i + 1) % len(poly)]
            ex, ey = c[0] - a[0], c[1] - a[1]
            ln = math.hypot(ex, ey)
            if ln < 1e-9:
                continue
            d = abs((b[0] - a[0]) * ey - (b[1] - a[1]) * ex) / ln
            if d < tol:
                poly.pop(i)
                changed = True
                break
    return poly


def rounded(cx, cy, bw, tw, h, r, step=10):
    """A trapezoid (inner widths bw at the bottom, tw at the top, height h, about (cx, cy)) grown by r: the
    outline with round corners of radius r, as points every `step` degrees round each corner."""
    inner = [(cx - bw / 2, cy - h / 2), (cx + bw / 2, cy - h / 2), (cx + tw / 2, cy + h / 2), (cx - tw / 2, cy + h / 2)]
    out = []
    n = len(inner)
    for i in range(n):
        a, b, c = inner[i - 1], inner[i], inner[(i + 1) % n]
        # outward normals of the edges in and out of b (ccw polygon: normal = (dy, -dx))
        def nrm(p, q):
            dx, dy = q[0] - p[0], q[1] - p[1]
            ln = math.hypot(dx, dy)
            return (dy / ln, -dx / ln)
        n0, n1 = nrm(a, b), nrm(b, c)
        a0, a1 = math.atan2(n0[1], n0[0]), math.atan2(n1[1], n1[0])
        while a1 < a0:
            a1 += 2 * math.pi
        k = max(1, int(math.ceil(math.degrees(a1 - a0) / step)))
        for j in range(k + 1):
            t = a0 + (a1 - a0) * j / k
            out.append((b[0] + r * math.cos(t), b[1] + r * math.sin(t)))
    return out


def dist_to_poly(p, poly):
    """Signed distance from p to a convex ccw polygon's boundary (negative inside)."""
    best = float("inf")
    inside = True
    for i in range(len(poly)):
        a, b = poly[i], poly[(i + 1) % len(poly)]
        ex, ey = b[0] - a[0], b[1] - a[1]
        ln2 = ex * ex + ey * ey
        t = max(0, min(1, ((p[0] - a[0]) * ex + (p[1] - a[1]) * ey) / ln2)) if ln2 else 0
        dx, dy = p[0] - (a[0] + ex * t), p[1] - (a[1] + ey * t)
        best = min(best, math.hypot(dx, dy))
        if ex * (p[1] - a[1]) - ey * (p[0] - a[0]) < 0:
            inside = False
    return -best if inside else best


def fit_rounded(pts, start, trapezoid, radius=None):
    """Least squares (with outliers dropped) of a rounded rectangle/trapezoid to traced points."""
    def shape(x):
        if radius is not None:
            x = list(x) + [radius - 2 * 0.0]
            cx, cy, bw, tw, h = x[:5] if trapezoid else (x[0], x[1], x[2], x[2], x[3])
            return cx, cy, bw, tw, h, radius
        cx, cy, bw, tw, h, r = x if trapezoid else (x[0], x[1], x[2], x[2], x[3], x[4])
        return cx, cy, bw, tw, h, r

    def cost(x, use):
        cx, cy, bw, tw, h, r = shape(x)
        if min(bw, tw, h) < 0.02 or r < 0.003:
            return 1e9
        inner = [(cx - bw / 2, cy - h / 2), (cx + bw / 2, cy - h / 2), (cx + tw / 2, cy + h / 2), (cx - tw / 2, cy + h / 2)]
        return sum((dist_to_poly(p, inner) - r) ** 2 for p in use)

    def nelder(f, x0, iters=1500):
        n = len(x0)
        simplex = [list(x0)] + [[x0[j] + (0.02 if j == i else 0) for j in range(n)] for i in range(n)]
        vals = [f(x) for x in simplex]
        for _ in range(iters):
            order = sorted(range(n + 1), key=lambda i: vals[i])
            simplex = [simplex[i] for i in order]; vals = [vals[i] for i in order]
            c = [sum(simplex[i][j] for i in range(n)) / n for j in range(n)]
            xr = [c[j] + (c[j] - simplex[-1][j]) for j in range(n)]; fr = f(xr)
            if fr < vals[0]:
                xe = [c[j] + 2 * (c[j] - simplex[-1][j]) for j in range(n)]; fe = f(xe)
                simplex[-1], vals[-1] = (xe, fe) if fe < fr else (xr, fr)
            elif fr < vals[-2]:
                simplex[-1], vals[-1] = xr, fr
            else:
                xc = [c[j] + 0.5 * (simplex[-1][j] - c[j]) for j in range(n)]; fc = f(xc)
                if fc < vals[-1]:
                    simplex[-1], vals[-1] = xc, fc
                else:
                    simplex = [simplex[0]] + [[simplex[0][j] + 0.5 * (s[j] - simplex[0][j]) for j in range(n)] for s in simplex[1:]]
                    vals = [vals[0]] + [f(x) for x in simplex[1:]]
            if max(vals) - min(vals) < 1e-12:
                break
        i = min(range(n + 1), key=lambda i: vals[i])
        return simplex[i]

    use = list(pts)
    x = start
    for _ in range(4):
        x = nelder(lambda y: cost(y, use), x)
        cx, cy, bw, tw, h, r = shape(x)
        inner = [(cx - bw / 2, cy - h / 2), (cx + bw / 2, cy - h / 2), (cx + tw / 2, cy + h / 2), (cx - tw / 2, cy + h / 2)]
        res = [abs(dist_to_poly(p, inner) - r) for p in pts]
        med = sorted(res)[len(res) // 2]
        use = [p for p, e in zip(pts, res) if e < max(0.012, 3 * med)]
    return shape(x), len(use), med


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("part"); ap.add_argument("door", nargs="?", default="hatch")
    ap.add_argument("--band", type=float, default=0.04)
    ap.add_argument("--rays", type=int, default=96)
    ap.add_argument("--mode", default="line", choices=["line", "edge", "grad"])
    ap.add_argument("--across", type=float, default=1.2)
    ap.add_argument("--contrast", type=float, default=0.75)
    ap.add_argument("--grow", type=float, default=0, help="with --fit: grow the fitted shape by this much (metres)")
    ap.add_argument("--skip", action="append", default=[], help="ray angles to ignore, degrees: --skip 240-300")
    ap.add_argument("--corner-fit", action="store_true", help="with --fit rect: then fit the corner radius to the corner rays alone")
    ap.add_argument("--radius", type=float, help="with --fit: the corner radius, not fitted")
    ap.add_argument("--fit", choices=["rect", "trapezoid"], help="fit a rounded rectangle/trapezoid to the traced points")
    ap.add_argument("--edge", default="middle", choices=["middle", "inner"],
                    help="line mode: where on the painted line the outline goes (inner: the line stays on the hull)")
    ap.add_argument("--inset", type=float, default=0.0, help="with --edge inner: this much further in (metres)")
    ap.add_argument("--min-grad", type=float, default=0.01)
    ap.add_argument("--check", action="store_true", help="render the door square-on with the traced outline (red)")
    ap.add_argument("--smooth", type=int, default=1, help="neighbour passes of smoothing on the traced radii")
    a = ap.parse_args()
    out = ROOT / "build" / "preview" / "trace"
    out.mkdir(parents=True, exist_ok=True)
    stem = f"{a.part}_{a.door}"
    png, res = out / (stem + ".png"), out / (stem + "_cut.json")
    r = subprocess.run([str(ROOT / "tools" / "pv.sh"), a.part, a.door, "--measure", str(a.across), "--bare", "--res", "1600",
                        "--no-props", "--out", str(png), "--json-out", str(res)], text=True, capture_output=True)
    if not png.exists():
        sys.exit(r.stdout + r.stderr)
    cut = json.loads(res.read_text())
    job = {"png": str(png), "across": a.across, "outline": cut["outline"], "band": a.band, "rays": a.rays,
           "mode": a.mode, "contrast": a.contrast, "minGrad": a.min_grad, "out": str(out / (stem + "_trace.json"))}
    jp = out / (stem + "_job.json")
    jp.write_text(json.dumps(job))
    subprocess.run(["blender", "-b", "-P", str(ROOT / "tools" / "blender" / "trace.py"), "--", str(jp)],
                   text=True, capture_output=True)
    tr = json.loads(Path(job["out"]).read_text())
    cu, cv = tr["centre"]
    rays = tr["rays"]
    for sk in a.skip:
        lo, hi = (float(x) for x in sk.split("-"))
        for x in rays:
            if lo <= math.degrees(x["a"]) <= hi:
                x["t"] = None
    if a.edge == "inner":
        for x in rays:
            if x["t"] is not None:
                x["t"] = x["t"] - x.get("width", 0) / 2 - a.inset
    found = [x for x in rays if x["t"] is not None]
    print(f"{len(found)} of {len(rays)} rays found the line"
          + (f"; line about {1000 * sum(x['width'] for x in found) / max(1, len(found)):.0f} mm wide" if a.mode == "line" else ""))
    if found:
        off = sorted(x["t"] - x["t0"] for x in found)
        print(f"moved from the config's outline: median {1000 * off[len(off) // 2]:+.1f} mm "
              f"(from {1000 * off[0]:+.1f} to {1000 * off[-1]:+.1f})")
    # rays that missed keep the old outline; smooth the radii a little
    n = len(rays)
    have = [i for i, x in enumerate(rays) if x["t"] is not None]
    if len(have) < 4:
        sys.exit("too few rays found it: try another --mode or a wider --band")
    ts = []
    for i, x in enumerate(rays):
        if x["t"] is not None:
            ts.append(x["t"])
            continue
        # missed: between the nearest found rays either side (as the outline's own radius changes between them)
        b = max((j for j in have if j < i), default=have[-1] - n)
        f = min((j for j in have if j > i), default=have[0] + n)
        tb, tf = rays[b % n]["t"] - rays[b % n]["t0"], rays[f % n]["t"] - rays[f % n]["t0"]
        k = (i - b) / (f - b)
        ts.append(x["t0"] + tb + (tf - tb) * k)
    # a median of 5 (as a change from the config's outline) drops single wild rays
    d = [t - x["t0"] for t, x in zip(ts, rays)]
    d = [sorted(d[(i + j) % n] for j in range(-2, 3))[2] for i in range(n)]
    ts = [x["t0"] + e for x, e in zip(rays, d)]
    for _ in range(a.smooth):
        ts = [(ts[i - 1] + 2 * ts[i] + ts[(i + 1) % len(ts)]) / 4 for i in range(len(ts))]
    pts = [(cu + math.cos(x["a"]) * t, cv + math.sin(x["a"]) * t) for x, t in zip(rays, ts)]
    if a.fit:
        raw = [(cu + math.cos(x["a"]) * x["t"], cv + math.sin(x["a"]) * x["t"]) for x in rays if x["t"] is not None]
        us = [p[0] for p in raw]; vs = [p[1] for p in raw]
        w0, h0 = max(us) - min(us), max(vs) - min(vs)
        r0 = a.radius if a.radius is not None else 0.05
        start = [(max(us) + min(us)) / 2, (max(vs) + min(vs)) / 2, w0 - 2 * r0, h0 - 2 * r0, r0]
        if a.fit == "trapezoid":
            start = start[:3] + [w0 - 2 * r0] + start[3:]
        if a.radius is not None:
            start = start[:-1]
        (cx, cy, bw, tw, h, r), kept, med = fit_rounded(raw, start, a.fit == "trapezoid", a.radius)
        if a.corner_fit:
            # the corner radius from the corner rays alone (the sides fixed: outer box kept, radius varied)
            W, Hh = bw + 2 * r, h + 2 * r
            corner = [p for p in raw if abs(abs(p[0] - cx) - W / 2) < W / 2 * 0.5 and abs(abs(p[1] - cy) - Hh / 2) < Hh / 2 * 0.5
                      and abs(p[0] - cx) > W / 2 - 0.2 and abs(p[1] - cy) > Hh / 2 - 0.2]
            best = None
            for rr in [x / 1000 for x in range(10, 220, 2)]:
                inner = [(cx - W / 2 + rr, cy - Hh / 2 + rr), (cx + W / 2 - rr, cy - Hh / 2 + rr), (cx + W / 2 - rr, cy + Hh / 2 - rr), (cx - W / 2 + rr, cy + Hh / 2 - rr)]
                err = sorted(abs(dist_to_poly(p, inner) - rr) for p in corner)
                cost = sum(e * e for e in err[:max(1, int(len(err) * 0.8))])
                if best is None or cost < best[0]:
                    best = (cost, rr)
            r = best[1]; bw, tw, h = W - 2 * r, W - 2 * r, Hh - 2 * r
            print(f"corner fit: radius {r:.3f} from {len(corner)} corner points")
        print(f"fit: middle ({cx:.3f}, {cy:.3f}), width {bw + 2 * r:.3f} (top {tw + 2 * r:.3f}), height {h + 2 * r:.3f}, "
              f"corner radius {r:.3f}; {kept} of {len(raw)} points kept, typical miss {1000 * med:.1f} mm")
        hull = rounded(cx, cy, bw, tw, h, r + a.grow)
    else:
        hull = simplify(convex_hull(pts), 0.0015)
    text = "; ".join((f"{u:.5f},{v:.5f}" if a.fit else f"{u:.3f},{v:.3f}") for u, v in hull)
    print(f"outline = {text}")
    print(f"({len(hull)} points; u {min(p[0] for p in hull):.3f}..{max(p[0] for p in hull):.3f}, "
          f"v {min(p[1] for p in hull):.3f}..{max(p[1] for p in hull):.3f})")
    missed = [round(math.degrees(x["a"])) for x in rays if x["t"] is None]
    if missed:
        print("missed at angles:", missed)
    (out / (stem + "_outline.txt")).write_text(text + "\n")
    if a.check:
        chk = out / (stem + "_check.png")
        subprocess.run([str(ROOT / "tools" / "pv.sh"), a.part, a.door, "--measure", str(a.across), "--no-props",
                        "--grid", "0.1", "--set", "outline=" + text, "--out", str(chk)], capture_output=True)
        print("check:", chk)


if __name__ == "__main__":
    main()
