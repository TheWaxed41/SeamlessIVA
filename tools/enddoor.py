#!/usr/bin/env python3
"""Draft a door on a part's end (an attach node): the hull where the node's axis meets it, facing along the node.

    python3 tools/enddoor.py <part> <node> [--door NAME] [--radius 0.3] [--offset x,y,z] [--out cfg] [--airlock NAME]

The part comes from tools/parts.py. The outline is a circle (24 sides) of --radius: fit it with
traceoutline.py. The door is locked while something is attached at the node (attachNode = <node>).
"""
import argparse
import math
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import kspcfg  # noqa: E402
from newdoor import hits, add, mul, norm  # noqa: E402
from parts import PARTS  # noqa: E402

ROOT = Path(__file__).resolve().parents[1]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("part"); ap.add_argument("node")
    ap.add_argument("--door"); ap.add_argument("--radius", type=float, default=0.3)
    ap.add_argument("--offset", help="move the door's middle off the node's axis (part space)")
    ap.add_argument("--airlock", default=""); ap.add_argument("--out"); ap.add_argument("--title")
    ap.add_argument("--assets", default=str(ROOT.parent / "KSP&FreeIVA Assets"))
    a = ap.parse_args()
    assets = Path(a.assets)
    node = None
    for f in (assets / "Parts").rglob("*.cfg"):
        for p in kspcfg.load(f).find_all(lambda n: n.name == "PART"):
            if p.get("name") == a.part:
                v = p.get("node_stack_" + a.node)
                if v:
                    node = [float(x) for x in v.replace(" ", "").split(",")[:6]]
    if node is None:
        sys.exit(f"{a.part} has no node_stack_{a.node}")
    pos, d = tuple(node[:3]), norm(tuple(node[3:6]))
    if a.offset:
        pos = add(pos, tuple(float(x) for x in a.offset.split(",")))
    model = assets / PARTS[a.part][0]
    start = add(pos, mul(d, 0.5))
    hh = [h for h in hits(model, start, mul(d, -1)) if not h[3] and h[0] < 1.5]
    if not hh:
        sys.exit("no hull facing out along the node's axis")
    t, hull, nverts, _ = hh[0]
    centre = add(start, mul(d, -t))
    up = (0, 0, 1) if abs(d[1]) > 0.9 else (0, 1, 0)
    f3 = lambda v: ", ".join(f"{x:.3f}".replace("-0.000", "0.000") for x in v)
    door = a.door or a.node + "Hatch"
    title = a.title or f"{a.node} hatch"
    print(f"{a.part} {a.node}: hull {hull} ({nverts} vertices) at ({f3(centre)}), {t - 0.5:+.3f} m from the node"
          f" along it; all hits: " + ", ".join(f"{h[1]} {0.5 - h[0]:+.3f}{'' if not h[3] else ' (back)'}" for h in hh[:4]))
    circle = "; ".join(f"{a.radius * math.cos(2 * math.pi * k / 24):.4f},{a.radius * math.sin(2 * math.pi * k / 24):.4f}"
                       for k in range(24))
    text = f"""	MODULE
	{{
		name = ModuleSeamlessDoor
		doorName = {door}
		title = {title}
		attachNode = {a.node}
""" + (f"\t\tairlockName = {a.airlock}\n" if a.airlock else "") + f"""		meshes = {hull}
		meshVertices = {nverts}
		center = {f3(centre)}
		normal = {f3(d)}
		up = {f3(up)}
		outline = {circle}
		hinge = left
		openAngle = 100
		jambDepth = 0.1
	}}
"""
    if a.out:
        out = Path(a.out)
        s = out.read_text().rstrip()
        assert s.endswith("}")
        out.write_text(s[:-1] + text + "}\n")
        print("  added to", out)
    else:
        print(text)


if __name__ == "__main__":
    main()
