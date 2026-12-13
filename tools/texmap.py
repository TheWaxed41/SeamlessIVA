#!/usr/bin/env python3
"""Door coordinates to texture pixels (the inverse of uvmap.py), for repainting a hatch.

Usage: python3 tools/texmap.py <part.mu> --mesh NAME --center x,y,z --normal x,y,z --up x,y,z [--size 1024]
                               [--depth 0.05] [--pts "u,v; u,v; ..."]
Maps each point through the mesh triangle in the door's plane that holds it (exact where the hull is flat),
and prints the pixels per metre at the door's middle.

"""
import argparse, sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import muread as M  # noqa: E402


def v3(s): return tuple(float(x) for x in s.split(","))
def sub(a, b): return (a[0] - b[0], a[1] - b[1], a[2] - b[2])
def dot(a, b): return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]
def cross(a, b): return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])
def unit(a):
    l = dot(a, a) ** 0.5
    return (a[0] / l, a[1] / l, a[2] / l)


def solve3(M, b):
    """Gaussian elimination for a 3x3 system."""
    A = [list(M[i]) + [b[i]] for i in range(3)]
    for c in range(3):
        p = max(range(c, 3), key=lambda r: abs(A[r][c]))
        A[c], A[p] = A[p], A[c]
        for r in range(3):
            if r != c:
                f = A[r][c] / A[c][c]
                A[r] = [A[r][k] - f * A[c][k] for k in range(4)]
    return [A[i][3] / A[i][i] for i in range(3)]


def apply(X, u, v):
    return (X[0][0] * u + X[1][0] * v + X[2][0], X[0][1] * u + X[1][1] * v + X[2][1])


def triangles(model, mesh_name, C, N, up, size=1024, depth=0.05):
    """The mesh's triangles lying in the door's plane (within depth): their corners in door coordinates (u, v)
    and in pixels."""
    N = unit(N)
    U = unit(sub(up, tuple(n * dot(up, N) for n in N)))
    R = cross(N, U)
    res = []
    for obj, path, xf in M.walk(M.load(model).obj):
        if obj.transform.name != mesh_name:
            continue
        mesh = M.mesh_of(obj)
        P = [tuple(xf.apply(v)) for v in mesh.verts]
        T = mesh.uvs
        for sm in mesh.submeshes:
            for t in sm:
                uvw = [(dot(sub(P[i], C), R), dot(sub(P[i], C), U), dot(sub(P[i], C), N)) for i in t]
                if any(abs(w) > depth for _, _, w in uvw):
                    continue
                res.append(([(u, v) for u, v, _ in uvw], [(T[i][0] * size - 0.5, (1 - T[i][1]) * size - 0.5) for i in t]))
    return res


def to_px(tris, u, v):
    """The pixel at door point (u, v), through the in-plane triangle holding it (None if none does)."""
    for D, X in tris:
        (x0, y0), (x1, y1), (x2, y2) = D
        det = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0)
        if abs(det) < 1e-12:
            continue
        l1 = ((u - x0) * (y2 - y0) - (x2 - x0) * (v - y0)) / det
        l2 = ((x1 - x0) * (v - y0) - (u - x0) * (y1 - y0)) / det
        l0 = 1 - l1 - l2
        if min(l0, l1, l2) < -1e-9:
            continue
        return (X[0][0] * l0 + X[1][0] * l1 + X[2][0] * l2, X[0][1] * l0 + X[1][1] * l1 + X[2][1] * l2)
    return None


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("model"); ap.add_argument("--mesh", required=True)
    ap.add_argument("--center", required=True); ap.add_argument("--normal", required=True); ap.add_argument("--up", required=True)
    ap.add_argument("--size", type=int, default=1024); ap.add_argument("--reach", type=float, default=0.8)
    ap.add_argument("--depth", type=float, default=0.05); ap.add_argument("--pts")
    a = ap.parse_args()
    tris = triangles(a.model, a.mesh, v3(a.center), v3(a.normal), v3(a.up), a.size, a.depth)
    print(f"{len(tris)} triangles in the door's plane")
    # the map near the middle: pixels per metre along u and v
    o, pu, pv = to_px(tris, 0, 0), to_px(tris, 0.01, 0), to_px(tris, 0, 0.01)
    if o and pu and pv:
        print(f"middle at px {o[0]:.1f}, {o[1]:.1f}; per metre: u -> ({(pu[0]-o[0])*100:.1f}, {(pu[1]-o[1])*100:.1f}), "
              f"v -> ({(pv[0]-o[0])*100:.1f}, {(pv[1]-o[1])*100:.1f})")
    if a.pts:
        for pt in a.pts.split(";"):
            u, v = (float(x) for x in pt.split(","))
            q = to_px(tris, u, v)
            print(f"({u:+.3f}, {v:+.3f}) -> " + (f"px {q[0]:.1f}, {q[1]:.1f}" if q else "off the plane"))


if __name__ == "__main__":
    main()
