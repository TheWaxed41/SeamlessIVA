"""Tile pictures into one: blender -b -P sheet.py -- out.png cols cell a.png b.png ..."""
import sys
import bpy
import numpy as np

args = sys.argv[sys.argv.index("--") + 1:]
out, cols, cell, files = args[0], int(args[1]), int(args[2]), args[3:]
rows = (len(files) + cols - 1) // cols
sheet = np.ones((rows * cell, cols * cell, 4), dtype=np.float32)
for i, f in enumerate(files):
    img = bpy.data.images.load(f)
    w, h = img.size
    px = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    px = px.reshape(h, w, 4)
    ys = (np.arange(cell) * h // cell); xs = (np.arange(cell) * w // cell)
    small = px[ys][:, xs]
    r, c = rows - 1 - i // cols, i % cols
    sheet[r * cell:(r + 1) * cell, c * cell:(c + 1) * cell] = small
    sheet[r * cell:(r + 1) * cell, c * cell:c * cell + 2] = (0, 0, 0, 1)
    sheet[r * cell:r * cell + 2, c * cell:(c + 1) * cell] = (0, 0, 0, 1)
im = bpy.data.images.new("sheet", cols * cell, rows * cell, alpha=True)
im.pixels.foreach_set(sheet.ravel())
im.filepath_raw = out
im.file_format = "PNG"
im.save()
