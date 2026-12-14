"""Looks through an open door for holes: rays from eyes outside the door through points across its opening, past
back faces (KSP culls them) until a front face stops them. A ray nothing stops sees out of the part: a missing face
(or a window). Writes where those rays leave, per eye, in the door's frame (r, u, n: right, up, out)."""
import json
import math
import os

import bpy
import mathutils
import numpy as np
from mathutils.bvhtree import BVHTree


def u2b(v):
    return mathutils.Vector((v[0], v[2], v[1]))


def b2u(v):
    return (v[0], v[2], v[1])


def _inside(pt, poly):
    x, y = pt
    c = False
    n = len(poly)
    for i in range(n):
        (x1, y1), (x2, y2) = poly[i], poly[(i + 1) % n]
        if (y1 > y) != (y2 > y) and x < x1 + (y - y1) * (x2 - x1) / (y2 - y1):
            c = not c
    return c


def _inside_length(bound, eye, d):
    """How long the ray from eye along d stays inside the convex bound (planes nx, ny, nz, d in Unity
    coordinates: inside n.p <= d)."""
    p, v = b2u(eye), b2u(d)
    t0, t1 = 0.0, 30.0
    for nx, ny, nz, dd in bound:
        a = nx * v[0] + ny * v[1] + nz * v[2]
        b = dd - (nx * p[0] + ny * p[1] + nz * p[2])
        if abs(a) < 1e-12:
            if b < 0:
                return 0.0
            continue
        t = b / a
        if a > 0:
            t1 = min(t1, t)
        else:
            t0 = max(t0, t)
        if t0 >= t1:
            return 0.0
    return t1 - t0


def scene_tree(glass=False, tag="siva_glass"):
    deps = bpy.context.evaluated_depsgraph_get()
    verts, polys, owner = [], [], []
    for ob in bpy.data.objects:
        if ob.type != "MESH" or (ob.hide_render if not glass else not ob.get(tag)):
            continue
        ev = ob.evaluated_get(deps)
        me = ev.to_mesh()
        M = ob.matrix_world
        base = len(verts)
        verts.extend(M @ v.co for v in me.vertices)
        flip = M.determinant() < 0
        for p in me.polygons:
            vs = [base + i for i in p.vertices]
            polys.append(vs[::-1] if flip else vs)
            owner.append((ob.name, not ob.get("siva_iva") and not ob.get("siva_prop")))
        ev.to_mesh_clear()
    return BVHTree.FromPolygons(verts, polys, all_triangles=False), owner


def run(result, out_path, eyes=None, step=0.02, shrink=0.92):
    fr = result["frame"]
    c, r, u, n = (u2b(fr[k]) for k in ("c", "r", "u", "n"))
    outline = result["outline"]
    cu = sum(p[0] for p in outline) / len(outline)
    cv = sum(p[1] for p in outline) / len(outline)
    lo_u, hi_u = min(p[0] for p in outline), max(p[0] for p in outline)
    lo_v, hi_v = min(p[1] for p in outline), max(p[1] for p in outline)
    # points across the opening, a little in from the outline (the frame's own edge is not the question)
    small = [(cu + (p[0] - cu) * shrink, cv + (p[1] - cv) * shrink) for p in outline]
    # rim mode (SIVA_PROBE_RIM=1): only the band round the edge of the opening, finely, from low eyes all round too:
    # where the frame meets the interior's rim (the default's points stop short of it)
    rim = os.environ.get("SIVA_PROBE_RIM") == "1"
    inner_band = None
    if rim:
        step = float(os.environ.get("SIVA_PROBE_STEP", "0.004"))
        small = [(cu + (p[0] - cu) * 1.002, cv + (p[1] - cv) * 1.002) for p in outline]
        inner_band = [(cu + (p[0] - cu) * 0.85, cv + (p[1] - cv) * 0.85) for p in outline]
    targets = []
    for a in np.arange(lo_u, hi_u + 1e-9, step):
        for b in np.arange(lo_v, hi_v + 1e-9, step):
            if _inside((a, b), small) and not (inner_band and _inside((a, b), inner_band)):
                targets.append((a, b))
    size = max(hi_u - lo_u, hi_v - lo_v)
    if os.environ.get("SIVA_PROBE_EYES"):
        # eyes given in the door's frame (r,u,n; several split by ;), as --eye takes them
        eyes = [tuple(float(x) for x in e.split(",")) for e in os.environ["SIVA_PROBE_EYES"].split(";")]
        eyes = [(e[0] - cu, e[1] - cv, e[2]) for e in eyes]
    if eyes is None and rim:
        d = max(0.5, size * 1.2)
        eyes = [(0, 0, d)] + [(d * f * math.cos(t), d * f * math.sin(t), d * h)
                              for f, h in ((0.75, 0.7), (1.0, 0.35), (1.0, 0.15))
                              for t in np.radians(np.arange(0, 360, 22.5))]
    if eyes is None:
        d = max(0.5, size * 1.2)
        eyes = [(0, 0, d)] + [(d * 0.75 * math.cos(t), d * 0.75 * math.sin(t), d * 0.7)
                              for t in np.radians([0, 45, 90, 135, 180, 225, 270, 315])]
    tree, owner = scene_tree()
    glass_tree = scene_tree(glass=True)[0]   # see-through windows: a ray through one looks out of a window
    # the IVA's depth mask covers all but its windows: a ray out through a gap in the mask looks out of a window
    mask_tree, mask_owner = scene_tree(glass=True, tag="siva_mask")
    has_mask = len(mask_owner) > 0
    # FreeIVA hatch props' middles: a ray passing close to one looks out through its porthole (a window, not a hole)
    groups = {}
    for ob in bpy.data.objects:
        hid = ob.get("siva_hatchprop")
        if ob.type == "MESH" and hid and not ob.hide_render:
            for corner in ob.bound_box:
                groups.setdefault(hid, []).append(ob.matrix_world @ mathutils.Vector(corner))
    hatch_mids = [sum(pts, mathutils.Vector()) / len(pts) for pts in groups.values()]
    bound = (result.get("trim") or {}).get("bound")
    per_eye = []
    escapes = []
    total = 0
    for e in eyes:
        eye = c + r * (cu + e[0]) + u * (cv + e[1]) + n * e[2]
        esc = 0
        for (a, b) in targets:
            t = c + r * a + u * b
            dirv = (t - eye).normalized()
            if dirv.dot(n) > -0.05:
                continue
            if bound is not None and _inside_length(bound, eye, dirv) < 0.05:
                continue   # over a curved hull: the ray never goes into the part
            total += 1
            o = eye
            passed = []
            stopped = False
            hits = []
            for _ in range(60):
                loc, nor, idx, dist = tree.ray_cast(o, dirv, 30.0)
                if loc is None:
                    break
                # coincident faces (two-sided frames): any front face at this point stops the ray
                front = nor.dot(dirv) < 0
                if not front:
                    for co, nn, ii, dd in tree.find_nearest_range(loc, 2e-4):
                        if nn.dot(dirv) < 0 and abs((co - loc).dot(dirv)) < 2e-4:
                            front = True
                            idx = ii
                            break
                if front:
                    stopped = True
                    break
                passed.append(owner[idx])
                q = loc - c
                hits.append((owner[idx][0], round(q.dot(r), 3), round(q.dot(u), 3), round(q.dot(n), 3)))
                o = loc + dirv * 1e-4
            if not stopped and not any(h for _, h in passed) and not (rim and passed):
                continue   # never inside the hull (it passed outside it, through a concave part of the bound)
                # (rim mode: past the underside of an interior surface and back out of the opening counts too)
            if not stopped:
                esc += 1
                # where it leaves: the last back face passed (the part's hull from inside, usually)
                exit_pt = (o - c)
                seg = o - t
                window = False
                for m in hatch_mids:
                    k = max(0.0, min(seg.length, (m - t).dot(dirv)))
                    if ((t + dirv * k) - m).length < 0.12:
                        window = True
                # glass just inside where it leaves the hull: it looks out of a window (glass anywhere on the way
                # would count the Mk1 Inline's canopy glass, right under its door)
                if glass_tree.ray_cast(o - dirv * 0.5, dirv, 0.6)[0] is not None:
                    window = True
                # (only near where it leaves the hull: the mask covers the IVA's wall at the doorway too)
                mh = mask_tree.ray_cast(o - dirv * 0.4, dirv, 0.8) if has_mask else (None,)
                masked = mh[0] is not None if has_mask else None
                maskd = round(mh[3] - 0.4, 3) if mh[0] is not None else None
                # (masked: reported only; the Mk2 Lander Can's mask covers its windows too, so it can't tell them)
                escapes.append({"eye": e, "at": [a, b], "window": window, "masked": masked, "maskd": maskd,
                                "dir": [round(dirv.dot(r), 3), round(dirv.dot(u), 3), round(dirv.dot(n), 3)],
                                "exit": [round(exit_pt.dot(r), 3), round(exit_pt.dot(u), 3), round(exit_pt.dot(n), 3)],
                                "through": [nm for nm, _ in passed[-3:]], "hits": hits})
        per_eye.append({"eye": [round(x, 3) for x in e], "rays": len(targets), "escaped": esc})
    rep = {"rays": total, "escaped": len(escapes), "perEye": per_eye, "escapes": escapes}
    json.dump(rep, open(out_path, "w"))
    win = sum(1 for x in escapes if x["window"])
    rep["window"] = win
    json.dump(rep, open(out_path, "w"))
    print(f"PROBE {total} rays, {len(escapes)} escaped, {win} through windows")
    return rep
