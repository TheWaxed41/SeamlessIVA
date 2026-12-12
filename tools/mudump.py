"""Print a .mu model's tree: transforms (model space), meshes with bounds, colliders, materials.

    python3 tools/mudump.py model.mu [--filter text]
"""
import argparse
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import muread as M  # noqa: E402


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("model")
    ap.add_argument("--filter", default="")
    a = ap.parse_args()
    m = M.load(a.model)
    mats = [(x.name, x.shaderName) for x in m.materials]
    print("materials:", mats)
    print("textures:", [t.name for t in m.textures])
    for obj, path, xf in M.walk(m.obj):
        if a.filter and a.filter.lower() not in path.lower():
            continue
        depth = path.count("/")
        line = "  " * depth + obj.transform.name + " @" + M.fmt(xf.pos) + " " + M.euler_hint(xf.rot)
        if any(abs(s - 1) > 1e-4 for s in xf.scale):
            line += " scale" + M.fmt(xf.scale)
        tl = getattr(obj, "tag_and_layer", None)
        if tl is not None and (tl.tag not in ("", "Untagged") or tl.layer != 0):
            line += " [tag %s layer %d]" % (tl.tag, tl.layer)
        print(line)
        mesh = M.mesh_of(obj)
        if mesh is not None:
            pts = [xf.apply(v) for v in mesh.verts]
            lo = tuple(min(p[i] for p in pts) for i in range(3))
            hi = tuple(max(p[i] for p in pts) for i in range(3))
            r = getattr(obj, "renderer", None) or obj.skinned_mesh_renderer
            mi = [mats[i][0] + ":" + mats[i][1] for i in r.materials if i < len(mats)]
            ntri = sum(len(s) for s in mesh.submeshes)
            print("  " * depth + "  mesh %d verts %d tris bounds %s..%s mats %s" % (
                len(mesh.verts), ntri, M.fmt(lo), M.fmt(hi), mi))
        col = getattr(obj, "collider", None)
        if col is not None:
            kind = type(col).__name__.replace("MuCollider", "")
            extra = ""
            if hasattr(col, "center"):
                extra += " center" + M.fmt(xf.apply(col.center))
            if hasattr(col, "size"):
                extra += " size" + M.fmt(col.size)
            if hasattr(col, "radius"):
                extra += " r%.3f" % col.radius
            if getattr(col, "isTrigger", 0):
                extra += " trigger"
            print("  " * depth + "  collider " + kind + extra)


if __name__ == "__main__":
    main()
