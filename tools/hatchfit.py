#!/usr/bin/env python3
"""Where FreeIVA's hatch prop stands behind each door of a door config, in the door's coordinates.

    python3 tools/hatchfit.py <assets folder> configs/Doors/Squad/<part>.cfg [--door NAME]

For each door: the nearest hatch prop (by the airlock it serves, else by distance), its depth behind the door
(w < 0 is inside), its middle, its frame's and its cutout's extent in (u, v), where its hinge is (the door
transform's pivot, opposite its handles) and so which side the outside door should hinge on.
"""
import argparse
import math
import re
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import kspcfg  # noqa: E402
import muread as M  # noqa: E402
import ivaprops  # noqa: E402

IVA_ROT = (0, 0.70710678, -0.70710678, 0)


def frame_of(door):
    v = lambda s: tuple(float(x) for x in s.replace(" ", "").split(","))
    c, n = v(door["center"]), v(door["normal"])
    up = v(door.get("up", "0,1,0"))
    ln = math.sqrt(sum(x * x for x in n)); n = tuple(x / ln for x in n)
    d = sum(up[i] * n[i] for i in range(3))
    U = tuple(up[i] - n[i] * d for i in range(3)); lu = math.sqrt(sum(x * x for x in U)); U = tuple(x / lu for x in U)
    R = (n[1] * U[2] - n[2] * U[1], n[2] * U[0] - n[0] * U[2], n[0] * U[1] - n[1] * U[0])
    return c, R, U, n


def to_door(fr, p):
    c, R, U, N = fr
    d = [p[i] - c[i] for i in range(3)]
    return tuple(sum(d[i] * a[i] for i in range(3)) for a in (R, U, N))


def prop_points(assets, prop, fr):
    """{transform name: [(u, v, w) of its mesh vertices]}, {transform name: (u, v, w) of its origin}."""
    models = ivaprops.prop_models(assets).get(prop.name) or []
    meshes, origins = {}, {}
    place = M.Xf(prop.pos, prop.rot, prop.scale)
    for mu in models:
        for obj, path, xf in M.walk(M.load(str(mu)).obj):
            name = obj.transform.name
            to_part = lambda q: M.qrot(IVA_ROT, place.apply(xf.apply(q)))
            origins[name] = to_door(fr, to_part((0, 0, 0)))
            mesh = M.mesh_of(obj) if hasattr(obj, "shared_mesh") else None
            if mesh is None and hasattr(obj, "shared_mesh"):
                mesh = obj.shared_mesh
            if mesh is not None:
                meshes[name] = [to_door(fr, to_part(q)) for q in mesh.verts]
    return meshes, origins


def hull2(pts):
    pts = sorted(set((round(x, 4), round(y, 4)) for x, y in pts))
    if len(pts) < 3:
        return pts
    cross = lambda o, a, b: (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])
    lo, up = [], []
    for q in pts:
        while len(lo) >= 2 and cross(lo[-2], lo[-1], q) <= 0:
            lo.pop()
        lo.append(q)
    for q in reversed(pts):
        while len(up) >= 2 and cross(up[-2], up[-1], q) <= 0:
            up.pop()
        up.append(q)
    return lo[:-1] + up[:-1]


def thin(poly, tol=0.002):
    """Drops points within tol of the line through their neighbours."""
    poly = list(poly)
    i = 0
    while len(poly) > 6 and i < len(poly):
        a, b, c = poly[i - 1], poly[i], poly[(i + 1) % len(poly)]
        ex, ey = c[0] - a[0], c[1] - a[1]
        ln = math.hypot(ex, ey) or 1
        if abs((b[0] - a[0]) * ey - (b[1] - a[1]) * ex) / ln < tol:
            poly.pop(i)
        else:
            i += 1
    return poly


def mouth(pts, slab=0.012):
    """The outline of a tube's outer end: its points within slab of its outermost w, as a convex hull."""
    top = max(p[2] for p in pts)
    near = [(p[0], p[1]) for p in pts if p[2] > top - slab]
    return top, thin(hull2(near))


def bounds(pts):
    us = [p[0] for p in pts]; vs = [p[1] for p in pts]; ws = [p[2] for p in pts]
    return (min(us), max(us), min(vs), max(vs), min(ws), max(ws))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("assets"); ap.add_argument("cfg"); ap.add_argument("--door")
    a = ap.parse_args()
    root = kspcfg.load(a.cfg)
    pnode = root.nodes[0]
    pname = re.search(r"\[(.*?)\]", pnode.name).group(1)
    internal = None
    for f in (Path(a.assets) / "Parts").rglob("*.cfg"):
        for p in kspcfg.load(f).find_all(lambda n: n.name == "PART"):
            if p.get("name") == pname:
                i = next(p.find_all(lambda n: n.name == "INTERNAL"), None)
                internal = i.get("name") if i else None
    _, _, plist = ivaprops.props(a.assets, internal)
    ivaprops.prop_models(a.assets)
    for d in pnode.nodes:
        if d.name != "MODULE" or (a.door and d.get("doorName") != a.door):
            continue
        door = dict(d.values)
        fr = frame_of(door)
        best = None
        for p in plist:
            if p.name not in ivaprops.HATCH_MODULES:
                continue
            hc = p.module("HatchConfig")
            pos = to_door(fr, M.qrot(IVA_ROT, p.pos))
            dist = math.sqrt(pos[0] ** 2 + pos[1] ** 2 + min(pos[2], 0) ** 2 * 0.25)
            if hc is not None and door.get("airlockName") and hc.get("airlockName") == door.get("airlockName"):
                dist = -1
            if best is None or dist < best[0]:
                best = (dist, p)
        print(f"== {pname} {door.get('doorName')} (airlock {door.get('airlockName')}, interior {internal})")
        if best is None or best[0] > 1.0:
            print("   no FreeIVA hatch prop near it")
            continue
        p = best[1]
        mod = ivaprops.HATCH_MODULES[p.name]
        meshes, origins = prop_points(a.assets, p, fr)
        door_t = mod.get("doorTransformName")
        allpts = [q for k, v in meshes.items() if k not in ("cutout", "tube", "flange") and "Blocked" not in k for q in v]
        if not allpts:
            print(f"   prop {p.name}: nothing visible (an invisible hatch)")
            continue
        b = bounds(allpts)
        mid = ((b[0] + b[1]) / 2, (b[2] + b[3]) / 2)
        print(f"   prop {p.name} at depth {-(b[4] + b[5]) / 2:.3f} (w {b[4]:.3f}..{b[5]:.3f}), middle u {mid[0]:.3f} v {mid[1]:.3f}")
        print(f"   prop extent u {b[0]:.3f}..{b[1]:.3f}  v {b[2]:.3f}..{b[3]:.3f}  ({b[1] - b[0]:.3f} x {b[3] - b[2]:.3f})")
        if "cutout" in meshes:
            c = bounds(meshes["cutout"])
            print(f"   cutout extent u {c[0]:.3f}..{c[1]:.3f}  v {c[2]:.3f}..{c[3]:.3f}  w {c[4]:.3f}..{c[5]:.3f}")
        if door_t in meshes:
            d_ = bounds(meshes[door_t])
            print(f"   inner door extent u {d_[0]:.3f}..{d_[1]:.3f}  v {d_[2]:.3f}..{d_[3]:.3f}  w {d_[4]:.3f}..{d_[5]:.3f}")
        # the frame runs from the outside hatch to the inside one: the prop's outline (all of it, seen square-on)
        # at its face nearest the hull
        vis = [q for k, v in meshes.items() if not any(x in k.lower() for x in ("cutout", "tube", "flange", "blocked", "col"))
               for q in v]
        if vis:
            front = max(q[2] for q in vis)
            out = thin(hull2([(q[0], q[1]) for q in vis]))
            print(f"   frame to the prop's face at w {front:.3f}: jambDepth = {max(0.01, -front):.3f}")
            print("   jambInner = " + "; ".join(f"{u:.3f},{v:.3f}" for u, v in out))
        if door_t in origins:
            h = origins[door_t]
            du, dv = h[0] - mid[0], h[1] - mid[1]
            side = ("right" if du > 0 else "left") if abs(du) > abs(dv) else ("top" if dv > 0 else "bottom")
            print(f"   inner hinge ({door_t}) at u {h[0]:.3f} v {h[1]:.3f} w {h[2]:.3f}: hinge = {side}")
        for k in origins:
            if k.startswith("handle"):
                print(f"   {k} at u {origins[k][0]:.3f} v {origins[k][1]:.3f}")
        hc = p.module("HatchConfig")
        if hc is not None:
            print("   HatchConfig " + ", ".join(f"{k} = {v}" for k, v in hc.values if k != "name"))


if __name__ == "__main__":
    main()
