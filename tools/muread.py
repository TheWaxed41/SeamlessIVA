"""Read KSP .mu models in Unity's own coordinates (left-handed, x/y/z as in the game).

Uses the mu.py reader from Blender's io_object_mu add-on (taniwha), found through MU_ADDON or the usual Blender
add-on folders, with its Blender conversions undone. Read only: used to inspect models, never to ship them.
"""
import glob
import math
import os
import sys


def _find_addon():
    env = os.environ.get("MU_ADDON")
    if env:
        return env
    hits = sorted(glob.glob(os.path.expanduser("~/.config/blender/*/scripts/addons/io_object_mu")))
    if not hits:
        sys.exit("io_object_mu add-on not found: set MU_ADDON to its folder")
    return hits[-1]


sys.path.insert(0, _find_addon())
import mu as _mu  # noqa: E402

_mu.Mu.read_vector = lambda self: tuple(self.read_float(3))
_mu.Mu.read_quaternion = lambda self: tuple(self.read_float(4))  # x, y, z, w


def load(path):
    m = _mu.Mu()
    if not m.read(path):
        raise IOError("could not read " + path)
    return m


# --- small maths on tuples (Unity conventions) ---
def qmul(a, b):
    ax, ay, az, aw = a
    bx, by, bz, bw = b
    return (aw * bx + ax * bw + ay * bz - az * by,
            aw * by - ax * bz + ay * bw + az * bx,
            aw * bz + ax * by - ay * bx + az * bw,
            aw * bw - ax * bx - ay * by - az * bz)


def qrot(q, v):
    x, y, z, w = q
    vx, vy, vz = v
    # v' = q v q*
    tx = 2 * (y * vz - z * vy)
    ty = 2 * (z * vx - x * vz)
    tz = 2 * (x * vy - y * vx)
    return (vx + w * tx + y * tz - z * ty,
            vy + w * ty + z * tx - x * tz,
            vz + w * tz + x * ty - y * tx)


class Xf:
    """Local-to-model transform: p_model = pos + rot * (scale * p)."""

    def __init__(self, pos=(0, 0, 0), rot=(0, 0, 0, 1), scale=(1, 1, 1)):
        self.pos, self.rot, self.scale = pos, rot, scale

    def child(self, t):
        s = (self.scale[0] * t.localScale[0], self.scale[1] * t.localScale[1], self.scale[2] * t.localScale[2])
        p = self.apply(t.localPosition)
        return Xf(p, qmul(self.rot, t.localRotation), s)

    def apply(self, v):
        sv = (v[0] * self.scale[0], v[1] * self.scale[1], v[2] * self.scale[2])
        r = qrot(self.rot, sv)
        return (self.pos[0] + r[0], self.pos[1] + r[1], self.pos[2] + r[2])

    def direction(self, v):
        return qrot(self.rot, v)


def walk(obj, xf=None, path=""):
    """Yield (object, path, model transform) for every object in the tree.

    The file's root transform is ignored, as KSP does: the root is the part's model origin."""
    xf = Xf() if xf is None else xf.child(obj.transform)
    path = (path + "/" if path else "") + obj.transform.name
    yield obj, path, xf
    for c in obj.children:
        yield from walk(c, xf, path)


def mesh_of(obj):
    if hasattr(obj, "shared_mesh") and getattr(obj, "renderer", None) is not None:
        return obj.shared_mesh
    smr = getattr(obj, "skinned_mesh_renderer", None)
    if smr is not None:
        return smr.mesh
    return None


def fmt(v, n=3):
    return "(" + ", ".join(("%." + str(n) + "f") % c for c in v) + ")"


def euler_hint(q):
    """Rough forward/up of a rotation, easier to read than a quaternion."""
    return "fwd" + fmt(qrot(q, (0, 0, 1)), 2) + " up" + fmt(qrot(q, (0, 1, 0)), 2)
