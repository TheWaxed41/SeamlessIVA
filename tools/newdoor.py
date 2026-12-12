#!/usr/bin/env python3
"""Draft a door config from a part's airlock: hull mesh, centre on the hull, normal, up, interior and its wall.

Usage: python3 tools/newdoor.py <assets folder> <part name> <airlock transform> [--door NAME] [--out cfg]
           [--normal x,y,z] [--up x,y,z]
The normal defaults to the airlock's -forward (airlocks face into the part), up to its up. The outline is a
placeholder 0.6 x 0.9 m: fit it with doorpreview.py --measure. Appends to --out if it exists (a second door).
"""
import argparse, sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import kspcfg  # noqa: E402
import muread as M  # noqa: E402
from survey import find_model  # noqa: E402

IVA_ROT = (0, 0.70710678, -0.70710678, 0)


def sub(a, b): return (a[0] - b[0], a[1] - b[1], a[2] - b[2])
def add(a, b): return (a[0] + b[0], a[1] + b[1], a[2] + b[2])
def mul(a, s): return (a[0] * s, a[1] * s, a[2] * s)
def dot(a, b): return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]
def cross(a, b): return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])
def norm(a): return mul(a, 1 / dot(a, a) ** 0.5)


def hits(path, o, d, iva=False):
    """(t, mesh name, vertex count, faces along d?) for every triangle the line o + t d crosses."""
    out = []
    for obj, p, xf in M.walk(M.load(str(path)).obj):
        mesh = M.mesh_of(obj)
        if mesh is None or getattr(obj, "renderer", None) is None:
            continue
        low = obj.transform.name.lower()
        if "mask" in low or ("col" in low and "color" not in low):
            continue
        vs = [M.qrot(IVA_ROT, xf.apply(v)) if iva else xf.apply(v) for v in mesh.verts]
        for sm in mesh.submeshes:
            for tri in sm:
                p0, p1, p2 = vs[tri[0]], vs[tri[2]], vs[tri[1]]
                e1, e2 = sub(p1, p0), sub(p2, p0)
                h = cross(d, e2); det = dot(e1, h)
                if abs(det) < 1e-12:
                    continue
                s = sub(o, p0); u = dot(s, h) / det
                if u < 0 or u > 1:
                    continue
                q = cross(s, e1); v = dot(d, q) / det
                if v < 0 or u + v > 1:
                    continue
                t = dot(e2, q) / det
                out.append((t, obj.transform.name, len(mesh.verts), dot(cross(e1, e2), d) > 0))
    return sorted(out)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("assets"); ap.add_argument("part"); ap.add_argument("airlock")
    ap.add_argument("--door", default="hatch"); ap.add_argument("--out")
    ap.add_argument("--normal"); ap.add_argument("--up")
    a = ap.parse_args()
    root = Path(a.assets)
    part = cfgfile = None
    for f in sorted((root / "Parts").rglob("*.cfg")):
        for p in kspcfg.load(f).find_all(lambda n: n.name == "PART"):
            if p.get("name") == a.part:
                part, cfgfile = p, f
    if part is None:
        sys.exit("part not found")
    model_ref = next((m.get("model") for m in part.nodes if m.name == "MODEL"), None)
    if model_ref is None:
        model_ref = str(cfgfile.parent.relative_to(root)) + "/" + Path(part.get("mesh")).stem
    model = find_model(root, model_ref)
    lock = None
    for obj, p, xf in M.walk(M.load(str(model)).obj):
        if obj.transform.name == a.airlock:
            lock = (xf.pos, xf.direction((0, 0, 1)), xf.direction((0, 1, 0)))
    if lock is None:
        sys.exit("airlock not found")
    pos, fwd, up = lock
    n = norm(tuple(float(x) for x in a.normal.split(","))) if a.normal else norm(mul(fwd, -1))
    up = tuple(float(x) for x in a.up.split(",")) if a.up else up
    up = norm(sub(up, mul(n, dot(up, n))))
    # the hull: the outermost surface facing out along the line through the airlock
    start = add(pos, mul(n, 1.0))
    hh = [h for h in hits(model, start, mul(n, -1)) if not h[3] and h[0] < 2.5]
    if not hh:
        sys.exit("no hull found along the airlock's line")
    t, hull, nverts, _ = hh[0]
    centre = add(start, mul(n, -t))
    # the interior
    internal = next(part.find_all(lambda x: x.name == "INTERNAL"), None)
    iname = internal.get("name") if internal else ""
    imodel = None
    for f in (root / "Spaces").rglob("*.cfg"):
        for i in kspcfg.load(f).find_all(lambda x: x.name == "INTERNAL"):
            if i.get("name") == iname:
                m = next(i.find_all(lambda x: x.name == "MODEL"), None)
                imodel = find_model(root, m.get("model")) if m else None
    wall, depth = "", None
    if imodel:
        ih = [h for h in hits(imodel, add(centre, mul(n, 0.3)), mul(n, -1), iva=True) if h[3] and h[0] > 0.2]
        if ih:
            wall, depth = ih[0][1], ih[0][0] - 0.3
    f3 = lambda v: ", ".join(f"{x:.3f}".replace("-0.000", "0.000") for x in v)
    print(f"{a.part}: hull {hull} ({nverts} vertices), centre ({f3(centre)}), normal ({f3(n)}), up ({f3(up)})")
    print(f"  interior {iname} ({imodel.relative_to(root) if imodel else 'not found'}): wall {wall or 'none found'}"
          + (f" {depth * 100:.1f} cm in" if depth is not None else ""))
    node = f"""	MODULE
	{{
		name = ModuleSeamlessDoor
		doorName = {a.door}
		airlockName = {a.airlock}
		meshes = {hull}
		meshVertices = {nverts}
		ivaInternal = {iname}
		ivaMeshes = {wall}
		center = {f3(centre)}
		normal = {f3(n)}
		up = {f3(up)}
		width = 0.6
		height = 0.9
		corner = 0.05
		hinge = left
		openAngle = 100
	}}
"""
    if a.out:
        out = Path(a.out)
        if out.exists():
            text = out.read_text().rstrip()
            assert text.endswith("}")
            out.write_text(text[:-1] + node + "}\n")
        else:
            out.write_text(f"// {a.part}\n@PART[{a.part}]:NEEDS[FreeIva]:AFTER[FreeIva]\n{{\n{node}}}\n")
        print("  written to", out)
    else:
        print(node)


if __name__ == "__main__":
    main()
