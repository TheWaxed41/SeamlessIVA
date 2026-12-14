"""Blender side of tools/doorpreview.py: the stock model with its hull meshes swapped for the cut pieces."""
import json
import os
import math
import sys

import bpy
import sys as _sys, os as _os
_sys.path.insert(0, _os.path.dirname(_os.path.abspath(__file__)))
import ivatrim
import mathutils
import numpy as np


def u2b(v):
    return mathutils.Vector((v[0], v[2], v[1]))


C = mathutils.Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))  # Unity <-> Blender (swap y, z)


def u2b_matrix(rows):
    return C @ mathutils.Matrix(rows) @ C


def base_name(ob):
    return ob.name.split(".")[0].split("\u2227")[0]


def import_props(spec, trim=None):
    """The interior's props, each placed as the game places it, and the inside hatch turned with the door."""
    swing = spec.get("swing")
    for pr in spec.get("props") or []:
        before = set(bpy.data.objects)
        try:
            bpy.ops.import_object.ksp_mu(filepath=pr["mu"])
        except Exception as e:  # a prop the importer can't read: leave it out
            print("prop not imported:", pr["mu"], e)
            continue
        new = [o for o in bpy.data.objects if o not in before]
        for ob in new:
            ob["siva_iva"] = True
            if pr.get("prop", -1) >= 0:
                ob["siva_prop"] = True
            if "hatch" in os.path.basename(os.path.dirname(pr["mu"])).lower() or "hatch" in os.path.basename(pr["mu"]).lower():
                ob["siva_hatchprop"] = str(pr.get("prop"))
            if swing and pr.get("prop") == swing["prop"]:
                ob["siva_hprop"] = True
        place = u2b_matrix(pr["m"])
        for ob in new:
            low = ob.name.lower()
            if ob.type == "MESH" and (("col" in low and "color" not in low) or "mask" in low or base_name(ob) in
                                      ("cutout", "tube", "flange", "shellCollider", "windowMask")
                                      or "blocked" in low or "collider" in low):
                ob.hide_render = True
            if ob.parent is None:
                ob.matrix_world = place @ ob.matrix_world
        if swing and pr.get("prop") == swing["prop"]:
            # the prop's own open animation would put the door back at render time (in the game, LateUpdate
            # poses it after animations)
            for ob in new:
                if ob.animation_data:
                    ob.animation_data_clear()
            bpy.context.view_layer.update()
            if trim and not os.environ.get("SIVA_NO_TRIM"):
                # as the game draws it: clipped to the hull and out of the shut door's space where it rests
                for ob in new:
                    if base_name(ob) != swing["door"]:
                        continue
                    for o in [ob] + list(ob.children_recursive):
                        o["siva_hatch"] = True
                        if o.type == "MESH" and not o.hide_render:
                            o.data = o.data.copy()
                            ivatrim.trim_object(o, trim["bound"], [trim.get("leaf")])
            cut = swing.get("cut") if not trim else None
            if cut and not os.environ.get("SIVA_NO_CUT"):
                import bmesh
                co, no = u2b(cut["point"]), u2b(cut["normal"])
                for ob in new:
                    if base_name(ob) != swing["door"] or ob.type != "MESH":
                        continue
                    for o in [ob] + [c for c in ob.children_recursive if c.type == "MESH"]:
                        o.data = o.data.copy()
                        inv = o.matrix_world.inverted()
                        lco = inv @ co
                        lno = (inv.to_3x3().transposed().inverted() @ no) if False else (o.matrix_world.to_3x3().transposed() @ no)
                        bm = bmesh.new()
                        bm.from_mesh(o.data)
                        bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=lco, plane_no=lno, clear_outer=True)
                        bm.to_mesh(o.data)
                        bm.free()
            for ob in new:
                if base_name(ob) == swing["door"] and (ob.parent is None or base_name(ob.parent) != swing["door"]):
                    ob.matrix_world = u2b_matrix(swing["rot"]) @ ob.matrix_world
                    bpy.context.view_layer.update()
                    if os.environ.get("SIVA_HIDE_DOOR"):
                        for o in [ob] + list(ob.children_recursive):
                            o.hide_render = True
    bpy.context.view_layer.update()


GLASS = ("translucent", "transparent", "additive")


def hide_glass():
    """Meshes drawn see-through in the game (KSP/Alpha/Translucent: the Mk1 cockpits' inner canopy glass, flags)
    would hide what is behind them here: hidden (SIVA_GLASS=1 keeps them)."""
    for ob in bpy.data.objects:
        if ob.type != "MESH" or not ob.data.materials:
            continue
        names = [(getattr(getattr(m, "mumatprop", None), "shaderName", "") or "").lower() for m in ob.data.materials if m]
        if names and all("depthmask" in n for n in names) and ob.get("siva_iva"):
            ob["siva_mask"] = True   # the IVA's depth mask: covers all but its windows (probe.py)
        if names and all(any(g in n for g in GLASS) for n in names) and not ob.hide_render:
            ob.hide_render = True
            ob["siva_glass"] = True


def painted_textures(painted):
    """The hull's textures as the cutter repainted them round the door (raw, rows in Unity's order: what
    simple_textures turns the DDS images into)."""
    import struct
    import numpy as np
    for img in bpy.data.images:
        stem = os.path.splitext(os.path.basename(img.filepath or img.name))[0]
        raw = painted.get(stem)
        if not raw or not os.path.exists(raw):
            continue
        with open(raw, "rb") as f:
            w, h = struct.unpack("<ii", f.read(8))
            px = np.frombuffer(f.read(), dtype="<f4")
        if (w, h) != tuple(img.size):
            print(f"painted {stem}: size {w}x{h} is not the image's {tuple(img.size)}")
            continue
        img.pixels.foreach_set(px)
        img.pack()
        print(f"painted {stem}")


def grey_lightmap(src):
    """A grey copy of a lightmap image (its channels averaged), made once."""
    import numpy as np
    name = src.name + "_grey"
    if name in bpy.data.images:
        return bpy.data.images[name]
    w, h = src.size
    px = np.empty(w * h * 4, dtype=np.float32)
    src.pixels.foreach_get(px)
    px = px.reshape(-1, 4)
    g = px[:, :3].mean(axis=1)
    px[:, 0] = px[:, 1] = px[:, 2] = g
    px[:, 3] = 1
    img = bpy.data.images.new(name, w, h)
    img.filepath = src.filepath  # still a .dds: flipped like the others
    img.pixels.foreach_set(px.ravel())
    img.pack()
    return img


def lightmap_meshes():
    """Meshes drawn with a lightmap (grey_lightmap) show their second uv set."""
    for ob in bpy.data.objects:
        if ob.type == "MESH" and any(m and m.get("siva_lightmap") for m in ob.data.materials) and len(ob.data.uv_layers) > 1:
            ob.data.uv_layers.active_index = 1


def simple_textures():
    """Give each material a plain node tree (its main texture straight in) that Workbench shows, and turn KSP's
    upside-down DDS images the right way up."""
    import numpy as np
    flipped = set()
    for m in bpy.data.materials:
        if not m.use_nodes:
            continue
        imgs = [n.image for n in m.node_tree.nodes if n.type == "TEX_IMAGE" and n.image]
        main = [i for i in imgs if not any(i.name.lower().endswith(x) for x in ("_n", "nrm", "_normal", "glow", "emissive", "_gw", "_w_n"))]
        if not main:
            continue
        if os.environ.get("SIVA_TEX") == "normal":
            main = [i for i in imgs if i.name.lower().endswith("_n") or "nrm" in i.name.lower() or "normal" in i.name.lower()] or main
        img = main[0]
        light = [i for i in imgs if "lightmap" in i.name.lower()]
        shader = (getattr(getattr(m, "mumatprop", None), "shaderName", "") or "").lower()
        if light and "internalspace" in shader and not os.environ.get("SIVA_NO_LIGHTMAP"):
            # KSP/InternalSpace: what the game shows is mostly the baked lightmap (on the second uv set); the main
            # texture is a small tiled detail. Drawn here as the lightmap's grey, on uv set 2 (lightmap_meshes)
            img = grey_lightmap(light[0])
            m["siva_lightmap"] = True
        if os.environ.get("SIVA_FLIP", "1") == "1" and img.name not in flipped and img.filepath.lower().endswith(".dds"):
            w, h = img.size
            px = np.empty(w * h * 4, dtype=np.float32)
            img.pixels.foreach_get(px)
            img.pixels.foreach_set(px.reshape(h, w, 4)[::-1].ravel())
            img.pack()  # the render must use the changed pixels, not reload the file
            flipped.add(img.name)
        img.alpha_mode = "NONE"  # KSP keeps specular or emissive masks in alpha, not transparency
        nt = m.node_tree
        nt.nodes.clear()
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = img
        bsdf = nt.nodes.new("ShaderNodeBsdfDiffuse")
        out = nt.nodes.new("ShaderNodeOutputMaterial")
        nt.links.new(tex.outputs["Color"], bsdf.inputs["Color"])
        nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
        nt.nodes.active = tex
        m.blend_method = "OPAQUE"


def main():
    spec = json.load(open(sys.argv[sys.argv.index("--") + 1]))
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.preferences.addon_enable(module="io_object_mu")
    files = [(spec["model"], False)] + ([(spec["iva"], True)] if spec["iva"] else [])
    originals = {}
    for path, iva in files:
        before = set(bpy.data.objects)
        bpy.ops.import_object.ksp_mu(filepath=path)
        new = [o for o in bpy.data.objects if o not in before]
        for ob in new:
            if iva:
                ob["siva_iva"] = True
                ob["siva_shell"] = True
            if ob.parent is None:
                ob.location = (0, 0, 0)
                ob.rotation_mode = "QUATERNION"
                ob.rotation_quaternion = (0, 0, 0.70710678, -0.70710678) if iva else (1, 0, 0, 0)
            base = ob.name.split(".")[0].split("\u2227")[0]  # the importer appends "∧" to object names
            if ob.type == "MESH":
                originals.setdefault((base, iva), ob)   # cut pieces take their materials
            if base in (spec.get("hideIva", []) if iva else spec["hide"]) and ob.type == "MESH":
                originals[(base, iva)] = ob
                ob.hide_render = True
            low = ob.name.lower()
            if ob.type == "MESH" and (("col" in low and "color" not in low) or "mask" in low):
                ob.hide_render = True
            if not iva and spec.get("noHull") and ob.type == "MESH":
                ob.hide_render = True
            if iva and spec.get("hideIvaProps") and ob.type == "MESH" and base not in spec.get("hideIva", []):
                ob.hide_render = True
    bpy.context.view_layer.update()
    if not os.environ.get("SIVA_GLASS"):
        hide_glass()
    result = json.load(open(spec["result"])) if spec["result"] else {"pieces": []}
    trim = result.get("trim")
    import_props(spec, trim)
    if not os.environ.get("SIVA_GLASS"):
        hide_glass()
    # as FreeIVA does while the game loads: each hatch prop's cutout cut out of the shell it names, and its Cut
    # nodes (a tool mesh out of a target mesh); then the tools are gone
    ct = spec.get("cutTargets") or {}
    hatch_targets = set(ct.get("hatch") or [])
    node_cuts = [tuple(x) for x in ct.get("cuts") or []]
    tools = {}
    for ob in bpy.data.objects:
        nm = base_name(ob)
        if ob.type != "MESH" or not ob.get("siva_iva"):
            continue
        if nm.lower().startswith("cutout") or nm in {t for t, _ in node_cuts}:
            ob.hide_render = True
            if len(ob.data.vertices) >= 4:
                tools.setdefault(nm, []).append((ob, ivatrim.hull_region([ob.matrix_world @ v.co for v in ob.data.vertices])))
    jobs = []  # (target name, region)
    for nm, lst in tools.items():
        for ob, reg in lst:
            if reg is None:
                continue
            if ob.get("siva_prop"):
                jobs += [(t, reg) for t in hatch_targets]
            jobs += [(tg, reg) for tl, tg in node_cuts if tl == nm and not ob.get("siva_prop")]
    n = 0
    for ob in list(bpy.data.objects):
        if ob.type != "MESH" or ob.hide_render or not ob.get("siva_iva"):
            continue
        regs = [r for t, r in jobs if t == base_name(ob)]
        if regs:
            ob.data = ob.data.copy()
            n += ivatrim.trim_object(ob, None, regs)[0]
    if jobs:
        print(f"interior trimmed: FreeIVA's cuts ({len(jobs)}) took {n} triangles")
    cut_away = []
    if trim and not os.environ.get("SIVA_NO_TRIM"):
        keep = os.environ.get("SIVA_KEEP", "1") == "1"
        changed = 0
        for ob in list(bpy.data.objects):
            if ob.type != "MESH" or ob.hide_render or not ob.get("siva_iva") or ob.get("siva_hatch"):
                continue
            ob.data = ob.data.copy()
            cut_away.append(ivatrim.outside_points(ob, trim["bound"]))
            # the inside hatch's prop (its frame round the way in) is clipped to the hull, never carved
            n, left = ivatrim.trim_object(ob, trim["bound"], [trim["doorway"]] if keep and trim.get("doorway") and not ob.get("siva_hprop") else [])
            changed += n
            if not left:
                ob.hide_render = True
        print(f"interior trimmed: {changed} triangles cut")
    # what FreeIVA deletes from the interior (DeleteInternalObject)
    for nm in (os.environ.get("SIVA_HIDE_OBJ") or "").split(",") + list(spec.get("hideObj") or []):
        for ob in bpy.data.objects:
            if nm and base_name(ob) == nm:
                ob.hide_render = True
    near = os.environ.get("SIVA_NEAR")  # x,y,z,r (Unity part coordinates): list the visible meshes there
    if near:
        x, y, z, rr = (float(t) for t in near.split(","))
        q = mathutils.Vector(u2b((x, y, z)))
        for ob in bpy.data.objects:
            if ob.type != "MESH" or ob.hide_render:
                continue
            if not len(ob.data.vertices):
                continue
            ws = [ob.matrix_world @ v.co for v in ob.data.vertices]
            lo = [min(w[i] for w in ws) for i in range(3)]
            hi = [max(w[i] for w in ws) for i in range(3)]
            d = math.sqrt(sum(max(lo[i] - q[i], 0, q[i] - hi[i]) ** 2 for i in range(3)))
            if d < rr:
                par = ob.parent.name if ob.parent else ""
                print(f"NEAR {ob.name} (parent {par}) {len(ob.data.polygons)} faces, {d:.3f} m")
    for piece in result["pieces"]:
        if spec.get("noHull") and not piece["iva"]:
            continue
        base = piece["name"].rsplit("_", 1)[0]
        src = originals.get((base, piece["iva"]))
        if src is None and piece["name"].endswith("_ring"):
            # an ivaRing takes the material of the prop mesh it continues
            src = next((o for o in bpy.data.objects if o.type == "MESH" and o.get("siva_prop")
                        and o.name.split(".")[0].split("\u2227")[0] == base), None)
        mesh = bpy.data.meshes.new(piece["name"])
        verts = [u2b(v) for v in piece["verts"]]
        faces, mats = [], []
        for s, tris in enumerate(piece["submeshes"]):
            for i in range(0, len(tris) - 2, 3):
                # Unity -> Blender swaps y and z, which mirrors: reverse the winding to keep the front face
                faces.append((tris[i], tris[i + 2], tris[i + 1]))
                mats.append(s)
        mesh.from_pydata(verts, [], faces)
        if piece["uv"]:
            layer = mesh.uv_layers.new(name="UVMap").data
            for poly in mesh.polygons:
                for li in poly.loop_indices:
                    layer[li].uv = piece["uv"][mesh.loops[li].vertex_index]
        if src is not None:
            for m in src.data.materials:
                mesh.materials.append(m)
            for poly, mi in zip(mesh.polygons, mats):
                poly.material_index = min(mi, len(mesh.materials) - 1) if mesh.materials else 0
        ob = bpy.data.objects.new(piece["name"], mesh)
        ob["siva_piece_iva"] = bool(piece["iva"])
        bpy.context.scene.collection.objects.link(ob)
        if piece["name"].endswith("_frame") and os.environ.get("SIVA_TINT"):
            m = bpy.data.materials.new("frameTint")
            m.diffuse_color = (0.9, 0.5, 0.1, 1)
            ob.data.materials.clear()
            ob.data.materials.append(m)

    cut_away = np.concatenate(cut_away) if cut_away else np.zeros((0, 3))
    if len(cut_away) and not os.environ.get("SIVA_NO_LINING"):
        # as the game draws it: the hull's inside behind the interior, where the interior was clipped at the hull
        print(f"lining: {len(cut_away)} points cut away")
        for ob in list(bpy.data.objects):
            if ob.type != "MESH" or ob.hide_render or not ob.name.endswith("_hull") or ob.get("siva_iva") or ob.get("siva_piece_iva"):
                continue
            lin = ob.copy()
            lin.data = ob.data.copy()
            lin.name = ob.name + "_lining"
            bpy.context.scene.collection.objects.link(lin)
            kept = ivatrim.keep_near(lin, cut_away)
            print(f"lining {ob.name}: {kept} of {len(ob.data.polygons)} faces")
            if not kept:
                bpy.data.objects.remove(lin)
                continue
            for poly in lin.data.polygons:
                poly.flip()
    if not spec.get("solid"):
        simple_textures()
        lightmap_meshes()
        painted_textures(spec.get("painted") or {})
    for m in bpy.data.materials:
        m.use_backface_culling = True
  # as in KSP: single-sided surfaces
    if os.environ.get("SIVA_PROBE"):
        # look for holes through the door (tools/blender/probe.py); SIVA_PROBE_ONLY=1 skips the render
        import probe
        probe.run(result, os.environ["SIVA_PROBE"])
        if os.environ.get("SIVA_PROBE_ONLY"):
            return
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.light = "STUDIO"
    scene.display.shading.color_type = "MATERIAL" if spec.get("solid") else "TEXTURE"
    scene.display.shading.show_cavity = bool(spec.get("solid"))
    if not spec.get("solid"):
        scene.display.shading.light = "FLAT"
        scene.view_settings.exposure = float(spec.get("exposure", 0.6))
    scene.display.shading.show_backface_culling = True
    if os.environ.get("SIVA_BG"):
        # a loud background (r,g,b), so anything seen out of the part shows
        w = bpy.data.worlds.new("bg")
        w.color = tuple(float(x) for x in os.environ["SIVA_BG"].split(","))
        scene.world = w
        scene.display.shading.background_type = "WORLD"
    scene.render.resolution_x = scene.render.resolution_y = int(spec.get("res", 800))
    cam_data = bpy.data.cameras.new("cam")
    cam_data.angle = math.radians(spec["fov"])
    cam_data.clip_start = 0.01
    cam = bpy.data.objects.new("cam", cam_data)
    scene.collection.objects.link(cam)
    eye, at, up = u2b(spec["eye"]), u2b(spec["at"]), u2b(spec["up"])
    fwd = (at - eye).normalized()
    right = fwd.cross(up).normalized()
    up = right.cross(fwd).normalized()
    cam.location = eye
    cam.rotation_euler = mathutils.Matrix((right, up, -fwd)).transposed().to_euler()
    scene.camera = cam
    if spec.get("ortho"):
        cam_data.type = "ORTHO"
        cam_data.ortho_scale = spec["ortho"]
    grid = spec.get("grid")
    if grid:
        gm = bpy.data.materials.new("grid")
        gm.diffuse_color = (0, 0.6, 1, 1)
        c, r, u = u2b(grid["center"]), u2b(grid["right"]), u2b(grid["up"])
        n = int(grid["extent"] / grid["spacing"])
        L = 2 * n * grid["spacing"]
        for i in range(-n, n + 1):
            for axis, other in ((r, u), (u, r)):
                p = c + axis * (i * grid["spacing"]) - fwd * 0.4
                bpy.ops.mesh.primitive_cylinder_add(radius=0.0012 if i else 0.0025, depth=L, location=p,
                                                    rotation=other.to_track_quat("Z", "Y").to_euler())
                bpy.context.object.data.materials.append(gm)
    for key, colour in (("marks", (1, 0.1, 0.1, 1)), ("marks2", (0.1, 0.9, 0.1, 1))):
      marks = spec.get(key) or []
      if marks:
        mm = bpy.data.materials.new(key)
        mm.diffuse_color = colour
        for i, p in enumerate(marks):
            a, b = u2b(p), u2b(marks[(i + 1) % len(marks)])
            mid, d = (a + b) / 2 - fwd * 0.4, (b - a)
            if d.length < 1e-6:
                continue
            bpy.ops.mesh.primitive_cylinder_add(radius=0.002, depth=d.length, location=mid,
                                                rotation=d.to_track_quat("Z", "Y").to_euler())
            bpy.context.object.data.materials.append(mm)
    if os.environ.get("SIVA_PICK"):
        # what lies along the rays through picked pixels (fractions across, down; several split by ;): every face
        # hit, front or back, in part (Unity) coordinates
        import probe
        tree, owner = probe.scene_tree()
        t = math.tan(cam_data.angle / 2)
        for pk in os.environ["SIVA_PICK"].split(";"):
            fx, fy = (float(x) for x in pk.split(","))
            d = (fwd + right * ((fx * 2 - 1) * t) + up * ((1 - fy * 2) * t)).normalized()
            # where the ray passes closest to a surface (a crack it slips through): the five nearest approaches
            near = []
            for k in range(1500):
                q = eye + d * (k * 0.002)
                hit = tree.find_nearest(q, 0.05)
                if hit[0] is not None:
                    near.append((hit[3], k, owner[hit[2]][0], tuple(round(x, 4) for x in probe.b2u(q))))
            near.sort()
            o = eye
            print(f"PICK {pk} from {tuple(round(x, 4) for x in probe.b2u(eye))} along {tuple(round(x, 4) for x in probe.b2u(d))}")
            for _ in range(30):
                loc, nor, idx, dist = tree.ray_cast(o, d, 30.0)
                if loc is None:
                    print("   (nothing more)")
                    break
                print(f"   {'front' if nor.dot(d) < 0 else 'back '} {owner[idx][0]} at {tuple(round(x, 4) for x in probe.b2u(loc))}")
                o = loc + d * 1e-4
            for dist, k, nm, q in near[:8]:
                print(f"   near {nm} {dist * 1000:.1f} mm at {q} (t {k * 0.002:.3f})")
    scene.render.filepath = spec["out"]
    bpy.ops.render.render(write_still=True)
    for mv in spec.get("more") or []:
        eye, at, up = u2b(mv["eye"]), u2b(mv["at"]), u2b(spec["up"])
        fwd = (at - eye).normalized()
        right = fwd.cross(up).normalized()
        up = right.cross(fwd).normalized()
        cam.location = eye
        cam.rotation_euler = mathutils.Matrix((right, up, -fwd)).transposed().to_euler()
        scene.render.filepath = mv["out"]
        bpy.ops.render.render(write_still=True)


main()
