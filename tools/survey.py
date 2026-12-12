#!/usr/bin/env python3
"""Survey crewed parts for door work: models, hull meshes, airlocks, interior model, FreeIVA's hatches.

Usage: python3 tools/survey.py <GameData-like folder with Parts/, Spaces/, FreeIva/> [part name ...]
Paths in model = ... are looked up by their tail under the folder (Squad/Parts/X -> Parts/X).
"""
import math, sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import kspcfg  # noqa: E402
import muread as M  # noqa: E402


def find_model(root, ref):
    parts = ref.split("/")
    for i in range(len(parts)):
        p = root.joinpath(*parts[i:]).with_suffix(".mu")
        if p.exists():
            return p
    return None


def main():
    root = Path(sys.argv[1])
    only = set(sys.argv[2:])
    internals = {}
    for f in (root / "Spaces").rglob("*.cfg"):
        for n in kspcfg.load(f).find_all(lambda n: n.name == "INTERNAL"):
            m = next(n.find_all(lambda x: x.name == "MODEL"), None)
            internals[n.get("name")] = (f, m.get("model") if m else None)
    fiva = {}
    for f in (root / "FreeIva").rglob("*.cfg"):
        fiva[f] = f.read_text(errors="replace")
    for f in sorted((root / "Parts").rglob("*.cfg")):
        for part in kspcfg.load(f).find_all(lambda n: n.name == "PART"):
            name = part.get("name")
            if not name or (only and name not in only):
                continue
            if float(part.get("CrewCapacity", "0") or 0) <= 0:
                continue
            print("=" * 100)
            print(f"{name}  ({f.relative_to(root)})  rescaleFactor={part.get('rescaleFactor', '1.25 (default)')} scale={part.get('scale')}")
            models = [(m.get("model"), m.get("position"), m.get("rotation"), m.get("scale")) for m in part.nodes if m.name == "MODEL"]
            if not models and part.get("mesh"):
                models = [(str(f.parent.relative_to(root)) + "/" + Path(part.get("mesh")).stem, None, None, None)]
            for ref, pos, rot, sc in models:
                mp = find_model(root, ref) if ref else None
                print(f"  MODEL {ref}  pos={pos} rot={rot} scale={sc}  -> {mp.relative_to(root) if mp else 'NOT FOUND'}")
                if not mp:
                    continue
                for obj, path, xf in M.walk(M.load(str(mp)).obj):
                    tl = getattr(obj, "tag_and_layer", None)
                    tag = tl.tag if tl is not None else ""
                    mesh = M.mesh_of(obj)
                    if tag == "Airlock" or "airlock" in obj.transform.name.lower() or "hatch" in obj.transform.name.lower():
                        fwd = xf.direction((0, 0, 1)); up = xf.direction((0, 1, 0))
                        print(f"    airlock {path} [{tag}] @ {M.fmt(xf.pos)} fwd {M.fmt(fwd, 2)} up {M.fmt(up, 2)}")
                    if mesh is not None and len(mesh.verts) > 300 and getattr(obj, "renderer", None) is not None:
                        xs = [xf.apply(v) for v in mesh.verts]
                        lo = [min(p[i] for p in xs) for i in range(3)]; hi = [max(p[i] for p in xs) for i in range(3)]
                        print(f"    mesh {path}: {len(mesh.verts)} verts, bounds {M.fmt(lo, 2)}..{M.fmt(hi, 2)}")
            internal = next(part.find_all(lambda n: n.name == "INTERNAL"), None)
            iname = internal.get("name") if internal else None
            icfg, imodel = internals.get(iname, (None, None))
            print(f"  INTERNAL {iname}: {imodel}  ({icfg.relative_to(root) if icfg else 'cfg not found'})")
            for ff, text in fiva.items():
                if f"[{name}]" in text or (imodel and imodel in text):
                    print(f"  FreeIVA: {ff.relative_to(root)}")
                    for line in text.splitlines():
                        l = line.strip()
                        if l.startswith(("name = FreeIva_Hatch", "airlockName", "position", "cutoutTargetTransformName", "target =", "autoCutoutTargetName", "attachNodeId")):
                            print("      " + l)


if __name__ == "__main__":
    main()
