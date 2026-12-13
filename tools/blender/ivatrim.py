"""The interior's trim as the game makes it (src/Ksp/InteriorView.cs), on Blender objects: clipped to the hull's
bound, and the doorway (and the inside hatch's opening) taken out. Planes come from tools/preview (src/Core), in
Unity part coordinates: n . p <= d is inside."""
import math
import bpy
import numpy as np


def b2u(v):
    return (v[0], v[2], v[1])


def u2b(v):
    return (v[0], v[2], v[1])


def _clip(poly, n, d):
    """The part of a polygon [(p, w)] with n . p <= d (p: position, w: barycentric weights)."""
    res = []
    cnt = len(poly)
    for i in range(cnt):
        cp, cw = poly[i]
        np_, nw = poly[(i + 1) % cnt]
        sc = d - (cp[0] * n[0] + cp[1] * n[1] + cp[2] * n[2])
        sn = d - (np_[0] * n[0] + np_[1] * n[1] + np_[2] * n[2])
        if sc >= 0:
            res.append((cp, cw))
        if (sc >= 0) != (sn >= 0):
            t = sc / (sc - sn)
            res.append((tuple(cp[k] + (np_[k] - cp[k]) * t for k in range(3)),
                        tuple(cw[k] + (nw[k] - cw[k]) * t for k in range(3))))
    return res


def _neg(h):
    return ((-h[0], -h[1], -h[2]), -h[3])


def _pl(h):
    return ((h[0], h[1], h[2]), h[3])


def _inside(p, h):
    return p[0] * h[0] + p[1] * h[1] + p[2] * h[2] <= h[3]


def _without(poly, region):
    """Polygons of poly outside the region (tools/preview's Region: column, cells with sides and a floor), and
    whether anything was taken."""
    pieces, touched = [], False
    for h in region["column"]:
        if len(poly) < 3:
            break
        if all(_inside(p, h) for p, _ in poly):
            continue
        out = _clip(poly, *_neg(h))
        if len(out) >= 3:
            pieces.append(out)
        poly = _clip(poly, *_pl(h))
    if len(poly) >= 3:
        for cell in region["cells"]:
            q = poly
            clear = False
            for h in cell["sides"]:
                if len(q) < 3 or not any(_inside(p, h) for p, _ in q):
                    clear = True
                    break
                if all(_inside(p, h) for p, _ in q):
                    continue
                q = _clip(q, *_pl(h))
            if clear or len(q) < 3:
                continue
            f = cell["floor"]
            if f is not None:
                if not any(_inside(p, f) for p, _ in q):
                    pieces.append(q)
                    continue
                below = _clip(q, *_neg(f))
                if len(below) >= 3:
                    pieces.append(below)
            touched = True
    return pieces, touched


def trim_object(ob, bound=None, regions=(), matrix=None):
    """Clips the object's mesh to the bound and takes the regions out of it, in place (its own coordinates kept).
    matrix: the object's placement to use (default its world matrix): the inside hatch's door is trimmed where it
    rests, before it swings. Returns (triangles changed, whether anything is left)."""
    me = ob.data
    me.calc_loop_triangles()
    M = matrix if matrix is not None else ob.matrix_world
    nv = len(me.vertices)
    if nv == 0:
        return 0, True
    co = np.empty(nv * 3)
    me.vertices.foreach_get("co", co)
    co = co.reshape(nv, 3)
    Mn = np.array(M)
    wb = co @ Mn[:3, :3].T + Mn[:3, 3]
    P = wb[:, [0, 2, 1]]  # Unity part coordinates
    tris = [(lt.vertices[:], lt.loops[:], lt.material_index) for lt in me.loop_triangles]
    if not tris:
        return 0, True
    T = np.array([t[0] for t in tris])
    work = np.zeros(len(tris), dtype=bool)
    if bound:
        B = np.array(bound)
        out = P @ B[:, :3].T - B[:, 3] > 0  # nv x planes
        work |= out[T].any(axis=(1, 2))
    for reg in regions:
        if reg is None:
            continue
        C = np.array(reg["column"]) if reg["column"] else np.zeros((0, 4))
        if len(C):
            out = P @ C[:, :3].T - C[:, 3] > 0
            clear = (out[T[:, 0]] & out[T[:, 1]] & out[T[:, 2]]).any(axis=1)
            work |= ~clear
        else:
            work[:] = True
    if not work.any():
        return 0, True
    uv = None
    if me.uv_layers.active:
        uvd = np.empty(len(me.loops) * 2)
        me.uv_layers.active.data.foreach_get("uv", uvd)
        uv = uvd.reshape(-1, 2)
    inv = np.linalg.inv(Mn)
    verts, faces, fuv, fmat = [], [], [], []
    changed = 0
    for ti, (vs, ls, mi) in enumerate(tris):
        if not work[ti]:
            base = len(verts)
            verts.extend(co[v] for v in vs)
            faces.append((base, base + 1, base + 2))
            fuv.append([uv[l] for l in ls] if uv is not None else None)
            fmat.append(mi)
            continue
        poly = [(tuple(P[vs[k]]), tuple(1.0 if j == k else 0.0 for j in range(3))) for k in range(3)]
        hit = False
        if bound:
            for h in bound:
                if len(poly) < 3:
                    break
                if all(_inside(p, h) for p, _ in poly):
                    continue
                poly = _clip(poly, *_pl(h))
                hit = True
        polys = [poly] if len(poly) >= 3 else []
        for reg in regions:
            if reg is None:
                continue
            nxt = []
            for pg in polys:
                pieces, touched = _without(pg, reg)
                if touched:
                    hit = True
                    nxt.extend(pieces)
                else:
                    nxt.append(pg)
            polys = nxt
        if not hit:
            base = len(verts)
            verts.extend(co[v] for v in vs)
            faces.append((base, base + 1, base + 2))
            fuv.append([uv[l] for l in ls] if uv is not None else None)
            fmat.append(mi)
            continue
        changed += 1
        for pg in polys:
            base = len(verts)
            for p, w in pg:
                pb = np.array([p[0], p[2], p[1], 1.0])
                verts.append((inv @ pb)[:3])
            faces.append(tuple(range(base, base + len(pg))))
            fuv.append([sum(uv[ls[k]] * w[k] for k in range(3)) for _, w in pg] if uv is not None else None)
            fmat.append(mi)
    if changed == 0:
        return 0, True
    new = bpy.data.meshes.new(me.name + "_trim")
    new.from_pydata([tuple(v) for v in verts], [], faces)
    for m in me.materials:
        new.materials.append(m)
    if uv is not None:
        layer = new.uv_layers.new(name="UVMap").data
        for poly, fu in zip(new.polygons, fuv):
            for k, li in enumerate(poly.loop_indices):
                layer[li].uv = fu[k]
    for poly, mi in zip(new.polygons, fmat):
        poly.material_index = mi
    ob.data = new
    return changed, len(faces) > 0


def prism(frame, uvs, w0, w1):
    """tools/preview's Carve.Prism: over the convex hull of (u, v) points, w0..w1 along the door's normal; planes
    in part coordinates."""
    pts = sorted(set((round(u, 7), round(v, 7)) for u, v in uvs))
    if len(pts) < 3:
        return None

    def cross(o, a, b):
        return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])
    lo, up = [], []
    for p in pts:
        while len(lo) >= 2 and cross(lo[-2], lo[-1], p) <= 0:
            lo.pop()
        lo.append(p)
    for p in reversed(pts):
        while len(up) >= 2 and cross(up[-2], up[-1], p) <= 0:
            up.pop()
        up.append(p)
    hull = lo[:-1] + up[:-1]
    c, r, u, n = (np.array(frame[k]) for k in ("c", "r", "u", "n"))

    def P(a, b, w=0.0):
        return c + r * a + u * b + n * w
    mid = np.mean(np.array(hull), axis=0)
    inside = P(*mid)
    res = []
    for i in range(len(hull)):
        p1, p2 = P(*hull[i]), P(*hull[(i + 1) % len(hull)])
        nn = np.cross(p2 - p1, n)
        nn /= np.linalg.norm(nn)
        d = nn @ p1
        if nn @ inside > d:
            nn, d = -nn, -d
        res.append([*nn, d])
    c0 = n @ c
    res.append([*n, c0 + w1])
    res.append([*(-n), -(c0 + w0)])
    return {"column": res, "cells": [{"sides": [], "floor": None}]}


def to_door(frame, p):
    c, r, u, n = (np.array(frame[k]) for k in ("c", "r", "u", "n"))
    d = np.array(p) - c
    return d @ r, d @ u, d @ n


def hull_region(points_blender):
    """The convex hull of points (Blender coordinates) as a whole region in Unity part coordinates, or None."""
    import bmesh
    bm = bmesh.new()
    for p in points_blender:
        bm.verts.new(p)
    res = bmesh.ops.convex_hull(bm, input=bm.verts)
    faces = [g for g in res["geom"] if isinstance(g, bmesh.types.BMFace)]
    if not faces:
        bm.free()
        return None
    import mathutils
    cen = sum(points_blender, mathutils.Vector((0, 0, 0))) / len(points_blender)
    planes = []
    for f in faces:
        n = f.normal.copy()
        if n.length < 1e-9:
            continue
        d = n.dot(f.verts[0].co)
        if n.dot(cen) > d:
            n, d = -n, -d
        planes.append([n.x, n.z, n.y, d])
    bm.free()
    return {"column": planes, "cells": [{"sides": [], "floor": None}]}


def _part_coords(ob):
    me = ob.data
    nv = len(me.vertices)
    co = np.empty(nv * 3)
    me.vertices.foreach_get("co", co)
    Mn = np.array(ob.matrix_world)
    return (co.reshape(nv, 3) @ Mn[:3, :3].T + Mn[:3, 3])[:, [0, 2, 1]]


def outside_points(ob, bound, step=0.04, cap=20000):
    """Points (Unity part coordinates) on the parts of the object outside the bound: what the hull clip takes
    away (as Core.Lining.AddOutside)."""
    B = np.array(bound)
    me = ob.data
    me.calc_loop_triangles()
    if not len(me.vertices) or not len(me.loop_triangles):
        return np.zeros((0, 3))
    P = _part_coords(ob)
    out = (P @ B[:, :3].T - B[:, 3] > 0).any(axis=1)
    if not out.any():
        return np.zeros((0, 3))
    res = []
    total = 0
    for lt in me.loop_triangles:
        a, b, c = lt.vertices
        if not (out[a] or out[b] or out[c]):
            continue
        pa, pb, pc = P[a], P[b], P[c]
        edge = max(np.linalg.norm(pb - pa), np.linalg.norm(pc - pb), np.linalg.norm(pa - pc))
        n = int(min(30, max(1, math.ceil(edge / step))))
        g = np.array([(x, y) for x in range(n + 1) for y in range(n + 1 - x)], dtype=float) / n
        pts = pa + np.outer(g[:, 0], pb - pa) + np.outer(g[:, 1], pc - pa)
        pts = pts[(pts @ B[:, :3].T - B[:, 3] > 0).any(axis=1)]
        res.append(pts)
        total += len(pts)
        if total >= cap:
            break
    return np.concatenate(res)[:cap] if res else np.zeros((0, 3))


def keep_near(ob, points, reach=0.15):
    """Deletes the object's faces farther than reach from every point (as Core.Lining.Near, by sampling each
    face). Returns how many faces are left."""
    import bmesh
    P = _part_coords(ob)
    me = ob.data
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.verts.ensure_lookup_table()
    try:
        from scipy.spatial import cKDTree
        tree = cKDTree(points)
        near = lambda q: tree.query(q, distance_upper_bound=reach)[0] <= reach
    except ImportError:
        near = lambda q: (np.linalg.norm(points[None, :, :] - q[:, None, :], axis=2) <= reach).any(axis=1)
    gone = []
    for f in bm.faces:
        V = P[[v.index for v in f.verts]]
        c = V.mean(axis=0)
        edge = max(np.linalg.norm(V[i] - V[i - 1]) for i in range(len(V)))
        k = int(min(12, max(1, math.ceil(edge / (reach * 0.5)))))
        # samples over the face (a fan from its middle)
        qs = [c] + [c + (v - c) * (j / k) for v in V for j in range(1, k + 1)]
        qs += [V[i - 1] + (V[i] - V[i - 1]) * (j / k) for i in range(len(V)) for j in range(1, k)]
        if not near(np.array(qs)).any():
            gone.append(f)
    bmesh.ops.delete(bm, geom=gone, context="FACES")
    bm.to_mesh(me)
    left = len(bm.faces)
    bm.free()
    return left
