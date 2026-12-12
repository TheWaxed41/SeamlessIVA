"""Render a .mu model with Blender (headless) from a viewpoint given in Unity part coordinates.

    blender -b -P tools/murender.py -- model.mu out.png --eye x,y,z --at x,y,z [--fov 40] [--size 800]
        [--extra other.mu] [--mark x,y,z ...] [--wire]

Unity (x, y, z) maps to Blender (x, z, y), as the io_object_mu add-on imports.
For looking at models only; renders are not shipped.
"""
import argparse
import math
import sys

import bpy
import mathutils


def u2b(v):
    return mathutils.Vector((v[0], v[2], v[1]))


def parse_vec(s):
    return tuple(float(c) for c in s.split(","))


def main():
    argv = sys.argv[sys.argv.index("--") + 1:]
    ap = argparse.ArgumentParser()
    ap.add_argument("model")
    ap.add_argument("out")
    ap.add_argument("--eye", required=True)
    ap.add_argument("--at", required=True)
    ap.add_argument("--fov", type=float, default=40)
    ap.add_argument("--size", type=int, default=800)
    ap.add_argument("--extra", action="append", default=[])
    ap.add_argument("--iva", action="append", default=[], help="an IVA .mu, placed as KSP places internals (Euler 90,180,0)")
    ap.add_argument("--hide", action="append", default=[], help="hide objects whose name contains this")
    ap.add_argument("--clip", default="", help="x,y,z,nx,ny,nz: cut away everything on the normal's side of this plane")
    ap.add_argument("--mark", action="append", default=[])
    ap.add_argument("--wire", action="store_true")
    ap.add_argument("--ortho", type=float, default=0, help="orthographic view this many metres across")
    ap.add_argument("--up", default="0,1,0", help="camera up, Unity coordinates")
    ap.add_argument("--grid", type=float, default=0, help="draw a grid with this spacing in the plane through --at facing the eye")
    ap.add_argument("--solid", action="store_true", help="flat grey shading instead of textures")
    a = ap.parse_args(argv)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.preferences.addon_enable(module="io_object_mu")
    roots = []
    for path in [a.model] + a.extra + a.iva:
        before = set(bpy.data.objects)
        bpy.ops.import_object.ksp_mu(filepath=path)
        new = [o for o in bpy.data.objects if o not in before and o.parent is None]
        roots.append((path, new))
    # the add-on puts the file's root at its stored position; KSP ignores it, so zero every top-level object
    for path, objs in roots:
        for ob in objs:
            ob.location = (0, 0, 0)
            ob.rotation_mode = "QUATERNION"
            if path in a.iva:
                # Unity quaternion (0, .7071, -.7071, 0) = Euler(90, 180, 0); Blender = (w, -x, -z, -y)
                ob.rotation_quaternion = (0, 0, 0.70710678, -0.70710678)
            else:
                ob.rotation_quaternion = (1, 0, 0, 0)
    for ob in bpy.data.objects:
        if any(h.lower() in ob.name.lower() for h in a.hide):
            ob.hide_render = True
        if ob.type == "MESH" and any(m and m.name.lower().startswith(("mask", "material")) and False for m in ob.data.materials):
            pass
    if a.clip:
        c = parse_vec(a.clip)
        pt, nrm = u2b(c[:3]), u2b(c[3:])
        bpy.ops.mesh.primitive_plane_add(size=50, location=pt, rotation=nrm.to_track_quat("Z", "Y").to_euler())
        cutter = bpy.context.object
        bpy.ops.object.modifier_add(type="SOLIDIFY")
        cutter.modifiers[-1].thickness = 50
        cutter.modifiers[-1].offset = 1
        cutter.hide_render = True
        for ob in bpy.data.objects:
            if ob.type == "MESH" and ob is not cutter:
                mod = ob.modifiers.new("clip", "BOOLEAN")
                mod.operation = "DIFFERENCE"
                mod.object = cutter
                mod.solver = "FAST"
    # hide colliders and other non-visual helpers
    for ob in bpy.data.objects:
        n = ob.name.lower()
        if ob.type == "MESH" and ("col" in n and "color" not in n) :
            ob.hide_render = True

    for m in a.mark:
        bpy.ops.mesh.primitive_uv_sphere_add(radius=0.03, location=u2b(parse_vec(m)))
        mat = bpy.data.materials.new("mark")
        mat.diffuse_color = (1, 0, 0, 1)
        bpy.context.object.data.materials.append(mat)

    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.light = "STUDIO"
    scene.display.shading.color_type = "SINGLE" if a.solid else "TEXTURE"
    scene.display.shading.show_cavity = True
    if a.wire:
        scene.display.shading.show_object_outline = True
        for ob in bpy.data.objects:
            if ob.type == "MESH":
                mod = ob.modifiers.new("w", "WIREFRAME")
                mod.thickness = 0.002
                mod.use_replace = False
    scene.render.resolution_x = a.size
    scene.render.resolution_y = a.size
    cam_data = bpy.data.cameras.new("cam")
    cam_data.angle = math.radians(a.fov)
    if a.ortho:
        cam_data.type = "ORTHO"
        cam_data.ortho_scale = a.ortho
    cam_data.clip_start = 0.01
    cam = bpy.data.objects.new("cam", cam_data)
    scene.collection.objects.link(cam)
    eye, at = u2b(parse_vec(a.eye)), u2b(parse_vec(a.at))
    cam.location = eye
    fwd = (at - eye).normalized()
    up = u2b(parse_vec(a.up))
    right = fwd.cross(up).normalized()
    up = right.cross(fwd).normalized()
    rot = mathutils.Matrix((right, up, -fwd)).transposed()
    cam.rotation_euler = rot.to_euler()
    if a.grid:
        n = int(round((a.ortho or 2) / a.grid / 2)) + 1
        gm = bpy.data.materials.new("grid")
        gm.diffuse_color = (0, 0.6, 1, 1)
        for i in range(-n, n + 1):
            for axis, other in ((right, up), (up, right)):
                p = at + axis * (i * a.grid) - fwd * 0.3
                L = 2 * n * a.grid
                bpy.ops.mesh.primitive_cylinder_add(radius=0.0015 if i else 0.003, depth=L, location=p,
                                                    rotation=other.to_track_quat("Z", "Y").to_euler())
                bpy.context.object.data.materials.append(gm)
    scene.camera = cam
    scene.render.filepath = a.out
    bpy.ops.render.render(write_still=True)


main()
