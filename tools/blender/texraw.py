"""Texture <-> raw RGBA floats for the preview's repaint (tools/preview: ReadRaw/WriteRaw).

blender -b -P texraw.py -- toraw <image> <out.raw>   (a KSP .dds: rows turned to Unity's order, row 0 = uv v 0)
blender -b -P texraw.py -- topng <in.raw> <out.png>  (as a viewer shows the texture's uv layout, v up)
"""
import struct
import sys

import bpy
import numpy as np

a = sys.argv[sys.argv.index("--") + 1:]
if a[0] == "toraw":
    im = bpy.data.images.load(a[1])
    w, h = im.size
    px = np.empty(w * h * 4, dtype=np.float32)
    im.pixels.foreach_get(px)
    if a[1].lower().endswith(".dds"):
        px = px.reshape(h, w, 4)[::-1].ravel()   # KSP's DDS files are stored upside down
    with open(a[2], "wb") as f:
        f.write(struct.pack("<ii", w, h))
        f.write(px.astype("<f4").tobytes())
elif a[0] == "topng":
    with open(a[1], "rb") as f:
        w, h = struct.unpack("<ii", f.read(8))
        px = np.frombuffer(f.read(), dtype="<f4")
    im = bpy.data.images.new("out", w, h, alpha=True)
    im.pixels.foreach_set(px)
    im.filepath_raw = a[2]
    im.file_format = "PNG"
    im.save()
