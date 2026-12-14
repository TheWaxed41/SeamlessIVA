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
import ivaprops  # noqa: E402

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


def export_prop_mesh(assets, internal, like, center):
    """The interior's prop mesh named `like` nearest `center` (part space), exported as export() does, placed as
    the prop is (for ivaRing, which continues it)."""
    _, _, plist = ivaprops.props(assets, internal)
    models = ivaprops.prop_models(assets)
    best, best_d = None, 1e9
    for pr in plist:
        for mu in models.get(pr.name, []):
            for obj, chain in chains(M.load(str(mu)).obj):
                mesh = M.mesh_of(obj) if obj.transform.name == like else None
                if mesh is None:
                    continue
                full = [IVA_PLACEMENT, {"t": list(pr.pos), "q": list(pr.rot), "s": list(pr.scale)}] + chain
                m = None
                for x in full:
                    t = mat_trs(x["t"], x["q"], x["s"])
                    m = t if m is None else mat_mul(m, t)
                o = apply_m(m, (0, 0, 0))
                d = math.dist(o, center)
                if d < best_d:
                    best_d, best = d, {
                        "name": like,
                        "positions": [list(v) for v in mesh.verts],
                        "normals": [list(v) for v in mesh.normals] if mesh.normals else [],
                        "uv": [list(v) for v in mesh.uvs] if mesh.uvs else [],
                        "submeshes": [[i for tri in sub for i in (tri[0], tri[2], tri[1])] for sub in mesh.submeshes],
                        "meshToPart": full,
                        "vertices": len(mesh.verts),
                    }
    return best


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


KNOWN_DOORS = ["Hatch_External_Door", "door", "Hatch_Size0_Door", "Hatch_Size1_Door", "Hatch_Plane_Hinge_Curved"]


def mat_trs(t, q, s):
    """4x4 (row lists) for p -> t + q * (s * p), Unity conventions."""
    cols = [M.qrot(q, (s[0], 0, 0)), M.qrot(q, (0, s[1], 0)), M.qrot(q, (0, 0, s[2]))]
    return [[cols[0][i], cols[1][i], cols[2][i], t[i]] for i in range(3)] + [[0, 0, 0, 1]]


def mat_mul(a, b):
    return [[sum(a[i][k] * b[k][j] for k in range(4)) for j in range(4)] for i in range(4)]


def mat_rot_about(point, axis, deg):
    """Rotation about a line, as V3.Rotate / Quaternion.AngleAxis turn (Unity space)."""
    ln = math.sqrt(sum(x * x for x in axis))
    x, y, z = (a / ln for a in axis)
    c, s_, C = math.cos(math.radians(deg)), math.sin(math.radians(deg)), 1 - math.cos(math.radians(deg))
    r = [[c + x * x * C, x * y * C - z * s_, x * z * C + y * s_],
         [y * x * C + z * s_, c + y * y * C, y * z * C - x * s_],
         [z * x * C - y * s_, z * y * C + x * s_, c + z * z * C]]
    t = [point[i] - sum(r[i][k] * point[k] for k in range(3)) for i in range(3)]
    return [r[0] + [t[0]], r[1] + [t[1]], r[2] + [t[2]], [0, 0, 0, 1]]


def apply_m(m, p):
    return [sum(m[i][k] * p[k] for k in range(3)) + m[i][3] for i in range(3)]


def other_doors(cfg_path, door):
    """The part's other doors that pick their inside hatch themselves: (frame, outline middle, configured hatch)."""
    from hatchfit import frame_of
    out = []
    for m in kspcfg.load(cfg_path).find_all(lambda n: n.name == "MODULE" and n.get("name") == "ModuleSeamlessDoor"):
        if m.get("doorName") == door.get("doorName") or not m.get("outline"):
            continue
        d = {k: m.get(k) for k in ("center", "normal", "up") if m.get(k)}
        pts = [tuple(float(x) for x in q.split(",")) for q in m.get("outline").split(";") if q.strip()]
        mid = (sum(p[0] for p in pts) / len(pts), sum(p[1] for p in pts) / len(pts))
        out.append((frame_of(d), mid, m.get("ivaHatch") or "auto"))
    return out


def cut_targets(assets, internal):
    """FreeIVA's load-time cuts in this INTERNAL: the shells its hatch props' cutouts cut (autoCutoutTargetName,
    cutoutTargetTransformName) and its Cut nodes (tool -> target)."""
    import re
    if not assets or not internal:
        return {"hatch": [], "cuts": [], "delete": []}
    names, cuts, delete = set(), set(), set()
    for f in (Path(assets) / "FreeIva").rglob("*.cfg"):
        text = f.read_text(errors="ignore")
        if not re.search(re.escape(internal) + r"\b", text):
            continue
        names.update(m.strip() for m in re.findall(r"(?:autoCutoutTargetName|cutoutTargetTransformName)\s*=\s*(\S+)", text))
        for body in re.findall(r"\bCut\s*\{([^}]*)\}", text):
            kv = dict((k, v.strip()) for k, v in re.findall(r"(\w+)\s*=\s*(\S+)", body))
            if kv.get("tool") and kv.get("target"):
                cuts.add((kv["tool"], kv["target"]))
        for body in re.findall(r"\bDeleteInternalObject\s*\{([^}]*)\}", text):
            delete.update(re.findall(r"objectName\s*=\s*([^/\n]+?)\s*(?://[^\n]*)?$", body, re.M))
    return {"hatch": sorted(names), "cuts": sorted(cuts), "delete": sorted(delete)}


def find_hatch(assets, internal, door, frame, hinge, angle, others=()):
    """The interior's props (model, placement in part space) and the inside hatch's swing, as the game picks them."""
    _, extra, plist = ivaprops.props(assets, internal)
    models = ivaprops.prop_models(assets)
    iva = mat_trs((0, 0, 0), IVA_PLACEMENT["q"], (1, 1, 1))
    c, R, U, N = frame["c"], frame["r"], frame["u"], frame["n"]
    to_door = lambda p: [sum((p[i] - c[i]) * a[i] for i in range(3)) for a in (R, U, N)]
    out, best = [], None
    want = door.get("ivaHatch", "auto")
    outline = None
    for idx, pr in enumerate(plist):
        place = mat_mul(iva, mat_trs(pr.pos, pr.rot, pr.scale))
        for mu in models.get(pr.name, []):
            out.append({"mu": str(mu), "m": place, "prop": idx})
        if want == "none" or (want != "auto" and pr.name != want):
            continue
        mod = ivaprops.HATCH_MODULES.get(pr.name)
        dname = door.get("ivaHatchDoor") or (mod.get("doorTransformName") if mod is not None else None)
        names = [dname] if dname else KNOWN_DOORS
        found = None
        for mu in models.get(pr.name, []):
            for obj, path, xf in M.walk(M.load(str(mu)).obj):
                if obj.transform.name in names and found is None:
                    found = (obj, xf, mu)
        if found is None:
            continue
        u, v, w = to_door(apply_m(place, (0, 0, 0)))
        if outline is None:
            outline = door["_outline"]
        mu_ = sum(p[0] for p in outline) / len(outline); mv_ = sum(p[1] for p in outline) / len(outline)
        lateral = math.hypot(u - mu_, v - mv_)
        if want == "auto" and (lateral > 0.8 or w > 0.1 or w < -2.0):
            continue
        score = lateral + abs(w) * 0.25
        # a hatch another door here fits better is that door's (as ModuleSeamlessDoor.LinkHatch)
        theirs = False
        for fr, mid, hw in others if want == "auto" else ():
            if hw == pr.name:
                theirs = True
                break
            if hw != "auto":
                continue
            oc, oR, oU, oN = fr
            q = apply_m(place, (0, 0, 0))
            ou, ov, ow = (sum((q[i] - oc[i]) * ax[i] for i in range(3)) for ax in (oR, oU, oN))
            ol = math.hypot(ou - mid[0], ov - mid[1])
            if not (ol > 0.8 or ow > 0.1 or ow < -2.0) and ol + abs(ow) * 0.25 < score:
                theirs = True
                break
        if theirs:
            continue
        if best is None or score < best[0]:
            best = (score, idx, found)
    swing = None
    if best is not None:
        _, idx, (obj, xf, mu) = best
        pr = plist[idx]
        place = mat_mul(iva, mat_trs(pr.pos, pr.rot, pr.scale))
        mode = door.get("ivaHatchHinge", "outer").lower()
        full = float(door.get("ivaHatchAngle", door.get("openAngle", 100)))
        scale = full / float(door.get("openAngle", 100))
        if mode == "outer":
            pivot, axis = hinge["point"], hinge["axis"]
        else:
            pts = []
            def collect(o, x):
                m = M.mesh_of(o) if hasattr(o, "shared_mesh") else None
                if m is not None:
                    pts.extend(to_door(apply_m(place, x.apply(q))) for q in m.verts)
                for ch in o.children:
                    collect(ch, x.child(ch.transform))
            collect(obj, xf)
            us = [p[0] for p in pts]; vs = [p[1] for p in pts]; hw = sum(p[2] for p in pts) / len(pts)
            P = lambda uu, vv: [c[i] + R[i] * uu + U[i] * vv + N[i] * hw for i in range(3)]
            a_, b_ = {"left": (P(min(us), min(vs)), P(min(us), max(vs))), "right": (P(max(us), min(vs)), P(max(us), max(vs))),
                      "top": (P(min(us), max(vs)), P(max(us), max(vs))), "bottom": (P(min(us), min(vs)), P(max(us), min(vs)))}[mode]
            axis = [b_[i] - a_[i] for i in range(3)]
            mid = P((min(us) + max(us)) / 2, (min(vs) + max(vs)) / 2)
            turned = apply_m(mat_rot_about(a_, axis, math.degrees(0.3)), mid)
            if sum((turned[i] - mid[i]) * N[i] for i in range(3)) < 0:
                axis = [-x for x in axis]
            pivot = a_
        t = max(float(door.get("leafThickness", 0.03)), 0.005) + 0.002
        swing = {"prop": idx, "door": obj.transform.name, "rot": mat_rot_about(pivot, axis, angle * scale),
                 "name": pr.name,
                 # as the game draws it: nothing of it outwards of the outside door's back face (flat here)
                 "cut": {"point": [c[i] - N[i] * t for i in range(3)], "normal": list(N)}
                 if door.get("ivaHatchTrim", "true").strip().lower() != "false" else None}
    for e in extra:
        out.append({"mu": str(e), "m": iva, "prop": -1})
    return out, swing


def hull_textures(model_path, names):
    """The main and emissive textures of the hull meshes' materials: (name, file, emissive) each."""
    m = M.load(model_path)
    found, out = set(), []
    for obj, path, xf in M.walk(m.obj):
        if obj.transform.name not in names or not getattr(obj, "renderer", None):
            continue
        for mi in obj.renderer.materials:
            mat = m.materials[mi]
            for prop, emissive in (("_MainTex", False), ("_Emissive", True)):
                tp = mat.textureProperties.get(prop)
                if tp is None:
                    continue
                stem = Path(m.textures[tp.index].name).stem
                hits = [p for p in Path(model_path).parent.iterdir() if p.stem == stem and p.suffix.lower() in (".dds", ".png", ".tga")]
                if hits and stem not in found:
                    found.add(stem)
                    out.append((stem, hits[0], emissive))
    return out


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
    ap.add_argument("--eye", help="camera at r,u,n in the door's frame (right, up, out), metres; overrides --view")
    ap.add_argument("--at", help="with --eye: look at r,u,n (default the door's middle)")
    ap.add_argument("--also", action="append", help="another view in the same run: eye r,u,n[@at r,u,n], written to <out>_<k>.png")
    ap.add_argument("--dist", type=float, default=2.2)
    ap.add_argument("--fov", type=float, default=40)
    ap.add_argument("--hide-iva-props", action="store_true")
    ap.add_argument("--out")
    ap.add_argument("--measure", type=float, default=0,
                    help="square-on orthographic view this many metres across, with a 5 cm grid in door coordinates "
                         "(u right, v up, centred on the door's center) and the outline in red; the door is not cut")
    ap.add_argument("--solid", action="store_true", help="grey shading instead of textures")
    ap.add_argument("--grid", type=float, default=0.05, help="grid spacing for --measure (metres)")
    ap.add_argument("--res", type=int, default=800)
    ap.add_argument("--set", action="append", help="override a config key: --set 'outline=...' (empty value removes it)")
    ap.add_argument("--bare", action="store_true", help="--measure without grid or outline (for tools/traceoutline.py)")
    ap.add_argument("--json-out", help="write the cutter's result (outline, frame, hinge) here too")
    ap.add_argument("--no-hull", action="store_true", help="leave the part's outside out (to see the interior's cut)")
    ap.add_argument("--assets", help="assets folder (Spaces, FreeIva, Squad/Props): with --internal, draws the interior's props")
    ap.add_argument("--internal", help="the INTERNAL's name, for its props and inside hatch")
    ap.add_argument("--no-props", action="store_true")
    a = ap.parse_args()

    node = door_node(a.cfg, a.door)
    door = {k: v for k, v in node.values}
    for kv in a.set or []:
        k, _, v = kv.partition("=")
        k, v = k.strip(), v.strip()
        if k == "outline":
            for drop in ("width", "height", "topWidth", "bottomWidth", "corner", "offset"):
                door.pop(drop, None)
        if v:
            door[k] = v
        else:
            door.pop(k, None)
    meshes = [x.strip() for x in door.get("meshes", "").split(",") if x.strip()]
    iva_meshes = [x.strip() for x in door.get("ivaMeshes", "").split(",") if x.strip()]
    job = {"door": door, "angle": 0 if a.measure else a.angle, "meshes": export(a.model, meshes)}
    for mm in job["meshes"]:
        print(f"  {mm['name']}: {mm['vertices']} vertices")
    if a.iva and iva_meshes:
        job["ivaMeshes"] = export(a.iva, iva_meshes, IVA_PLACEMENT)
    iva_clear = [x.strip() for x in door.get("ivaClear", "").split(",") if x.strip()]
    if a.iva and iva_clear:
        job["ivaClear"] = export(a.iva, iva_clear, IVA_PLACEMENT)
    if a.assets and a.internal and door.get("ivaRingLike"):
        c = [float(x) for x in door["center"].split(",")]
        like = export_prop_mesh(a.assets, a.internal, door["ivaRingLike"].strip(), c)
        if like:
            job["ivaRingLike"] = like
        else:
            print("  ivaRingLike " + door["ivaRingLike"] + ": no such prop mesh")
    out_dir = ROOT / "build" / "preview"
    out_dir.mkdir(parents=True, exist_ok=True)
    stem = Path(a.cfg).stem + "_" + door.get("doorName", "door")
    painted = {}
    if any(k.startswith("paint") for k in door) and not a.solid:
        # the hull's textures, for the cutter to repaint round the door as the game does
        job["paint"] = []
        for name, path, emissive in hull_textures(a.model, meshes):
            raw_in, raw_out = out_dir / (stem + "_" + name + ".raw"), out_dir / (stem + "_" + name + "_painted.raw")
            subprocess.run(["blender", "-b", "-P", str(ROOT / "tools" / "blender" / "texraw.py"), "--", "toraw", str(path), str(raw_in)],
                           capture_output=True)
            job["paint"].append({"in": str(raw_in), "out": str(raw_out), "emissive": emissive})
            if not emissive:
                painted[name] = str(raw_out)
    job_path, result_path = out_dir / (stem + "_job.json"), out_dir / (stem + "_result.json")
    job_path.write_text(json.dumps(job))
    dotnet = str(Path.home() / ".dotnet" / "dotnet")
    env = dict(os.environ, DOTNET_ROLL_FORWARD="Major")
    r = subprocess.run([dotnet, "run", "--project", str(ROOT / "tools" / "preview" / "Preview.csproj"), "-c", "Release", "--",
                        str(job_path), str(result_path)], env=env, text=True, capture_output=True)
    print((r.stdout + r.stderr).strip())
    if not result_path.exists():
        sys.exit("preview failed")
    result = json.loads(result_path.read_text())
    if a.json_out:
        Path(a.json_out).write_text(json.dumps({k: result[k] for k in ("outline", "jambInner", "frame", "hinge")}))
    door["_outline"] = result["outline"]
    props, swing = [], None
    if a.assets and a.internal and not a.no_props and result.get("hinge"):
        props, swing = find_hatch(a.assets, a.internal, door, result["frame"], result["hinge"], 0 if a.measure else a.angle,
                                  other_doors(a.cfg, door))
        if swing:
            print(f"inside hatch: {swing['name']} ({swing['door']}), {door.get('ivaHatchHinge', 'outer')} hinge")
        else:
            print("inside hatch: none found")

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
    if a.eye:
        def door_point(t):
            r_, u_, n_ = (float(x) for x in t.split(","))
            upn = [x / math.sqrt(sum(y * y for y in right)) for x in right]
            # up = right x out (out x right pointed down: --eye's u was flipped before 0.2.12)
            uu = [upn[1] * n[2] - upn[2] * n[1], upn[2] * n[0] - upn[0] * n[2], upn[0] * n[1] - upn[1] * n[0]]
            return [c[i] + upn[i] * r_ + uu[i] * u_ + n[i] * n_ for i in range(3)]
        eye = door_point(a.eye)
        at = door_point(a.at) if a.at else c
    more = []
    for k, v in enumerate(a.also or []):
        e_, _, t_ = v.partition("@")
        more.append({"eye": door_point(e_), "at": door_point(t_) if t_ else c})
    png = Path(a.out) if a.out else out_dir / f"{stem}_{'measure' if a.measure else a.view}_{int(a.angle)}.png"
    ct = cut_targets(a.assets, a.internal)
    render = {"model": a.model, "iva": a.iva or "", "result": str(result_path), "hide": meshes, "hideIva": iva_meshes + iva_clear,
              "hideObj": ct.get("delete", []),
              "cutTargets": ct,
              "eye": eye, "at": at, "up": up, "fov": a.fov, "out": str(png.resolve()),
              "hideIvaProps": a.hide_iva_props, "solid": a.solid, "noHull": a.no_hull,
              "props": props, "swing": swing, "res": a.res, "painted": painted}
    for k, mv in enumerate(more if a.eye else []):
        mv["out"] = str(png.resolve().with_name(png.stem + f"_{k}.png"))
    render["more"] = more if a.eye else []
    if a.measure:
        # door frame as the game computes it (DoorShape): U = up made perpendicular to N, R = N x U
        dot = sum(up[i] * n[i] for i in range(3))
        U = [up[i] - n[i] * dot for i in range(3)]
        lu = math.sqrt(sum(x * x for x in U))
        U = [x / lu for x in U]
        R = [n[1] * U[2] - n[2] * U[1], n[2] * U[0] - n[0] * U[2], n[0] * U[1] - n[1] * U[0]]
        render.update({"eye": [c[i] + n[i] * 3 for i in range(3)], "at": c, "up": U, "ortho": a.measure,
                       "result": "", "hide": [], "props": [] if not a.iva else props,
                       "grid": {"center": c, "right": R, "up": U, "spacing": a.grid, "extent": a.measure / 2}})
        outline = result["outline"]
        render["marks"] = [[c[i] + R[i] * p[0] + U[i] * p[1] + n[i] * 0.05 for i in range(3)] for p in outline]
        if a.bare:
            render.pop("grid", None)
            render["marks"] = []
        if result.get("jambInner") and not a.bare:
            render["marks2"] = [[c[i] + R[i] * p[0] + U[i] * p[1] + n[i] * 0.05 for i in range(3)] for p in result["jambInner"]]
    spec = out_dir / (stem + "_render.json")
    spec.write_text(json.dumps(render))
    r = subprocess.run(["blender", "-b", "-P", str(ROOT / "tools" / "blender" / "doorrender.py"), "--", str(spec)],
                       text=True, capture_output=True)
    if not png.exists():
        print(r.stdout[-3000:], r.stderr[-3000:])
        sys.exit("render failed")
    for line in r.stdout.splitlines():
        if line.startswith(("SWING", "prop not imported", "interior trimmed", "Traceback", "Error", "NEAR", "lining", "PROBE", "PICK", "   ", "painted")) or "Error:" in line:
            print(line[:400])
    print("render:", png)


if __name__ == "__main__":
    main()
