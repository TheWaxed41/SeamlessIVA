#!/usr/bin/env python3
"""Preview a door: cut it with the mod's own code (tools/preview, src/Core) and render it in Blender.

    python3 tools/doorpreview.py configs/Doors/Squad/mk1pod_v2.cfg --model <part .mu> [--iva <internal .mu>]
        [--door side] [--angle 80] [--view out|in|side|top] [--dist 2.2] [--out build/preview/x.png]

The door's settings are read from the ModuleSeamlessDoor node in the config, exactly as the game reads them.
Stock models are read from wherever they are (never committed); renders go to build/preview/.
"""
import argparse
import json
import math
import os
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
import kspcfg  # noqa: E402
import muread as M  # noqa: E402

IVA_PLACEMENT = {"t": [0, 0, 0], "q": [0, 0.70710678, -0.70710678, 0], "s": [1, 1, 1]}  # Euler(90, 180, 0)


def door_node(cfg_path, door):
    root = kspcfg.load(cfg_path)
    mods = list(root.find_all(lambda n: n.name == "MODULE" and n.get("name") == "ModuleSeamlessDoor"))
    if not mods:
        sys.exit("no ModuleSeamlessDoor in " + str(cfg_path))
    if door:
        mods = [m for m in mods if m.get("doorName") == door]
        if not mods:
            sys.exit("no door named " + door)
    return mods[0]


def chains(obj, chain=None):
    """Yield (object, [TRS of each level below the file's root])."""
    chain = [] if chain is None else chain + [{
        "t": list(obj.transform.localPosition), "q": list(obj.transform.localRotation),
        "s": list(obj.transform.localScale)}]
    yield obj, chain
    for c in obj.children:
        yield from chains(c, chain)


def export(model_path, names, placement=None):
    m = M.load(model_path)
    out = []
    for obj, chain in chains(m.obj):
        name = obj.transform.name
        if name not in names:
            continue
        mesh = M.mesh_of(obj)
        if mesh is None:
            print(f"  {name}: no mesh renderer")
            continue
        out.append({
            "name": name,
            "positions": [list(v) for v in mesh.verts],
            "normals": [list(v) for v in mesh.normals] if mesh.normals else [],
            "uv": [list(v) for v in mesh.uvs] if mesh.uvs else [],
            # mu.py reverses each triangle for Blender; put Unity's winding back
            "submeshes": [[i for tri in sub for i in (tri[0], tri[2], tri[1])] for sub in mesh.submeshes],
            "meshToPart": ([placement] if placement else []) + chain,
            "vertices": len(mesh.verts),
        })
    missing = set(names) - {o["name"] for o in out}
    if missing:
        print("  not found in " + os.path.basename(model_path) + ": " + ", ".join(sorted(missing)))
    return out


def outline_points(door):
    """The outline as DoorConfig makes it (only the rounded-trapezoid form and explicit outlines)."""
    if "outline" in door:
        return [[float(x) for x in p.replace(" ", "").split(",")] for p in door["outline"].split(";") if p.strip()]
    w = float(door.get("width", 0.6))
    bw, tw = float(door.get("bottomWidth", w)), float(door.get("topWidth", w))
    h = float(door.get("height", 0.8))
    off = [float(x) for x in door.get("offset", "0,0").replace(" ", "").split(",")]
    return [[off[0] - bw / 2, off[1] - h / 2], [off[0] + bw / 2, off[1] - h / 2],
            [off[0] + tw / 2, off[1] + h / 2], [off[0] - tw / 2, off[1] + h / 2]]


def vec(s):
    return [float(x) for x in s.replace(" ", "").split(",")]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("cfg")
    ap.add_argument("--model", required=True)
    ap.add_argument("--iva")
    ap.add_argument("--door")
    ap.add_argument("--angle", type=float, default=80)
    ap.add_argument("--view", default="out", choices=["out", "in", "side", "top", "corner"])
    ap.add_argument("--dist", type=float, default=2.2)
    ap.add_argument("--fov", type=float, default=40)
    ap.add_argument("--hide-iva-props", action="store_true")
    ap.add_argument("--out")
    ap.add_argument("--measure", type=float, default=0,
                    help="square-on orthographic view this many metres across, with a 5 cm grid in door coordinates "
                         "(u right, v up, centred on the door's center) and the outline in red; the door is not cut")
    ap.add_argument("--solid", action="store_true", help="grey shading instead of textures")
    ap.add_argument("--no-hull", action="store_true", help="leave the part's outside out (to see the interior's cut)")
    a = ap.parse_args()

    node = door_node(a.cfg, a.door)
    door = {k: v for k, v in node.values}
    meshes = [x.strip() for x in door.get("meshes", "").split(",") if x.strip()]
    iva_meshes = [x.strip() for x in door.get("ivaMeshes", "").split(",") if x.strip()]
    job = {"door": door, "angle": 0 if a.measure else a.angle, "meshes": export(a.model, meshes)}
    for mm in job["meshes"]:
        print(f"  {mm['name']}: {mm['vertices']} vertices")
    if a.iva and iva_meshes:
        job["ivaMeshes"] = export(a.iva, iva_meshes, IVA_PLACEMENT)

    out_dir = ROOT / "build" / "preview"
    out_dir.mkdir(parents=True, exist_ok=True)
    stem = Path(a.cfg).stem + "_" + door.get("doorName", "door")
    job_path, result_path = out_dir / (stem + "_job.json"), out_dir / (stem + "_result.json")
    job_path.write_text(json.dumps(job))
    dotnet = str(Path.home() / ".dotnet" / "dotnet")
    env = dict(os.environ, DOTNET_ROLL_FORWARD="Major")
    r = subprocess.run([dotnet, "run", "--project", str(ROOT / "tools" / "preview" / "Preview.csproj"), "-c", "Release", "--",
                        str(job_path), str(result_path)], env=env, text=True, capture_output=True)
    print((r.stdout + r.stderr).strip())
    if not result_path.exists():
        sys.exit("preview failed")

    c, n = vec(door["center"]), vec(door["normal"])
    up = vec(door.get("up", "0,1,0"))
    ln = math.sqrt(sum(x * x for x in n))
    n = [x / ln for x in n]
    right = [n[1] * up[2] - n[2] * up[1], n[2] * up[0] - n[0] * up[2], n[0] * up[1] - n[1] * up[0]]
    d = a.dist
    if a.view == "out":
        eye = [c[i] + n[i] * d for i in range(3)]
    elif a.view == "in":
        eye = [c[i] - n[i] * 0.45 for i in range(3)]
        eye = [eye[i] - n[i] * 0.0 for i in range(3)]
    elif a.view == "side":
        eye = [c[i] + n[i] * d * 0.5 + right[i] * d for i in range(3)]
    elif a.view == "corner":
        eye = [c[i] + n[i] * d * 0.7 + right[i] * d * 0.6 + up[i] * d * 0.4 for i in range(3)]
    else:
        eye = [c[i] + n[i] * d * 0.3 + up[i] * d for i in range(3)]
    at = c if a.view != "in" else [c[i] + n[i] * 1.0 for i in range(3)]
    png = Path(a.out) if a.out else out_dir / f"{stem}_{'measure' if a.measure else a.view}_{int(a.angle)}.png"
    render = {"model": a.model, "iva": a.iva or "", "result": str(result_path), "hide": meshes + iva_meshes,
              "eye": eye, "at": at, "up": up, "fov": a.fov, "out": str(png.resolve()),
              "hideIvaProps": a.hide_iva_props, "solid": a.solid, "noHull": a.no_hull}
    if a.measure:
        # door frame as the game computes it (DoorShape): U = up made perpendicular to N, R = N x U
        dot = sum(up[i] * n[i] for i in range(3))
        U = [up[i] - n[i] * dot for i in range(3)]
        lu = math.sqrt(sum(x * x for x in U))
        U = [x / lu for x in U]
        R = [n[1] * U[2] - n[2] * U[1], n[2] * U[0] - n[0] * U[2], n[0] * U[1] - n[1] * U[0]]
        render.update({"eye": [c[i] + n[i] * 3 for i in range(3)], "at": c, "up": U, "ortho": a.measure,
                       "result": "", "hide": [],
                       "grid": {"center": c, "right": R, "up": U, "spacing": 0.05, "extent": a.measure / 2}})
        outline = outline_points(door)
        render["marks"] = [[c[i] + R[i] * p[0] + U[i] * p[1] + n[i] * 0.05 for i in range(3)] for p in outline]
    spec = out_dir / (stem + "_render.json")
    spec.write_text(json.dumps(render))
    r = subprocess.run(["blender", "-b", "-P", str(ROOT / "tools" / "blender" / "doorrender.py"), "--", str(spec)],
                       text=True, capture_output=True)
    if not png.exists():
        print(r.stdout[-3000:], r.stderr[-3000:])
        sys.exit("render failed")
    print("render:", png)


if __name__ == "__main__":
    main()
