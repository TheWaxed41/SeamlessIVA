#!/usr/bin/env python3
"""Where on a part do texture pixels land? For tracing a hatch painted on a texture.

Usage: python3 tools/uvmap.py <part.mu> --mesh NAME --center x,y,z --normal x,y,z --up x,y,z --size 1024
                              --px "x,y; x,y; ..." [--flip]
Pixels are (x, y) with y counted from the top of the image as a viewer shows it (Blender's view of the DDS file);
--flip if the texture is the other way up. Prints each pixel's every hit in door coordinates (u right, v up, w out).
"""
import argparse, sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import muread as M  # noqa: E402


def v3(s): return tuple(float(x) for x in s.split(","))
def sub(a, b): return (a[0] - b[0], a[1] - b[1], a[2] - b[2])
def dot(a, b): return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]
def cross(a, b): return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])
def norm(a):
    l = dot(a, a) ** 0.5
    return (a[0] / l, a[1] / l, a[2] / l)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("model"); ap.add_argument("--mesh", required=True)
    ap.add_argument("--center", required=True); ap.add_argument("--normal", required=True); ap.add_argument("--up", required=True)
    ap.add_argument("--size", type=int, default=1024); ap.add_argument("--px", required=True)
    ap.add_argument("--flip", action="store_true")
    a = ap.parse_args()
    C, N = v3(a.center), norm(v3(a.normal))
    up = v3(a.up)
    U = norm(sub(up, tuple(n * dot(up, N) for n in N)))
    R = cross(N, U)
    tris = []
    for obj, path, xf in M.walk(M.load(a.model).obj):
        if obj.transform.name != a.mesh:
            continue
        mesh = M.mesh_of(obj)
        P = [xf.apply(v) for v in mesh.verts]
        T = mesh.uvs
        for sm in mesh.submeshes:
            for t in sm:
                tris.append(([P[i] for i in t], [T[i] for i in t]))
    for pt in a.px.split(";"):
        x, y = (float(s) for s in pt.split(","))
        uv = ((x + 0.5) / a.size, (y + 0.5) / a.size if a.flip else 1 - (y + 0.5) / a.size)
        hits = []
        for P, T in tris:
            (x0, y0), (x1, y1), (x2, y2) = T
            det = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0)
            if abs(det) < 1e-14:
                continue
            l1 = ((uv[0] - x0) * (y2 - y0) - (x2 - x0) * (uv[1] - y0)) / det
            l2 = ((x1 - x0) * (uv[1] - y0) - (uv[0] - x0) * (y1 - y0)) / det
            l0 = 1 - l1 - l2
            if min(l0, l1, l2) < -1e-6:
                continue
            p = tuple(P[0][k] * l0 + P[1][k] * l1 + P[2][k] * l2 for k in range(3))
            d = sub(p, C)
            hits.append((dot(d, R), dot(d, U), dot(d, N)))
        print(f"px {x:.0f},{y:.0f}: " + "  ".join(f"({h[0]:+.3f}, {h[1]:+.3f}, w {h[2]:+.3f})" for h in hits))


if __name__ == "__main__":
    main()
