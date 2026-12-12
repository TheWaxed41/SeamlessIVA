#!/usr/bin/env python3
"""Where along a line do a model's surfaces lie? For finding a door's centre and its IVA shell's depth.

Usage: python3 tools/surfprobe.py <model.mu> --at x,y,z --dir x,y,z [--iva] [--mesh NAME ...] [--range 1.5]
Points and directions are in part space (an IVA model is placed as KSP places it: Euler(90, 180, 0)).
Prints each hit: distance along the line from --at, the mesh, and whether the surface faces along --dir ("out") or against it ("back").
"""
import argparse, sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import muread as M  # noqa: E402

IVA_ROT = (0, 0.70710678, -0.70710678, 0)


def sub(a, b): return (a[0] - b[0], a[1] - b[1], a[2] - b[2])
def dot(a, b): return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]
def cross(a, b): return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("model")
    ap.add_argument("--at", required=True)
    ap.add_argument("--dir", required=True)
    ap.add_argument("--iva", action="store_true")
    ap.add_argument("--mesh", nargs="*")
    ap.add_argument("--range", type=float, default=1.5)
    a = ap.parse_args()
    o = tuple(float(x) for x in a.at.split(","))
    d = tuple(float(x) for x in a.dir.split(","))
    ln = dot(d, d) ** 0.5
    d = (d[0] / ln, d[1] / ln, d[2] / ln)
    hits = []
    for obj, path, xf in M.walk(M.load(a.model).obj):
        mesh = M.mesh_of(obj)
        if mesh is None or (a.mesh and obj.transform.name not in a.mesh):
            continue
        place = (lambda p: M.qrot(IVA_ROT, xf.apply(p))) if a.iva else xf.apply
        vs = [place(v) for v in mesh.verts]
        for sm in mesh.submeshes:
            for tri in sm:
                p0, p1, p2 = vs[tri[0]], vs[tri[2]], vs[tri[1]]  # Unity winding
                e1, e2 = sub(p1, p0), sub(p2, p0)
                h = cross(d, e2)
                det = dot(e1, h)
                if abs(det) < 1e-12:
                    continue
                s = sub(o, p0)
                u = dot(s, h) / det
                if u < 0 or u > 1:
                    continue
                q = cross(s, e1)
                v = dot(d, q) / det
                if v < 0 or u + v > 1:
                    continue
                t = dot(e2, q) / det
                if abs(t) > a.range:
                    continue
                n = cross(e1, e2)  # Unity: clockwise front faces, so the normal is e1 x e2 for left-handed
                hits.append((t, obj.transform.name, "out" if dot(n, d) > 0 else "back"))
    for t, name, side in sorted(hits):
        print(f"{t:+.3f}  {name:30s} faces {side}")
    if not hits:
        print("no surface along the line")


if __name__ == "__main__":
    main()
