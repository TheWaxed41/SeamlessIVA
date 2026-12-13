#!/usr/bin/env python3
"""An interior's props as the game places them: the INTERNAL's own PROP nodes with FreeIVA's patches applied
(a small ModuleManager subset: PROP added, @PROP[name](,index) edited, !PROP[name] removed, MODEL added), and each
prop's model file (FreeIVA swaps some stock props' models for its own).

    python3 tools/ivaprops.py <assets folder> <INTERNAL name> [--hatches]

As a module: props(assets, internal) -> (internal model path, [Prop]), prop_models(assets) -> {name: [mu paths]}.
Positions and rotations are in the interior's space (the part's space turned by Euler(90, 180, 0)).
"""
import re
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import kspcfg  # noqa: E402

_cache = {}
HATCH_MODULES = {}  # prop name -> its FreeIvaHatch MODULE node (after prop_models())


class Prop:
    def __init__(self, name, pos, rot, scale, modules):
        self.name, self.pos, self.rot, self.scale, self.modules = name, pos, rot, scale, modules

    def module(self, name):
        for m in self.modules:
            if m.get("name") == name:
                return m
        return None

    def __repr__(self):
        return f"Prop({self.name} @ {self.pos})"


def vec(s, n=3, default=None):
    if s is None:
        return default
    v = tuple(float(x) for x in s.replace(" ", "").split(",") if x != "")
    return v if len(v) == n else default


def _cfgs(assets):
    if "cfgs" not in _cache:
        out = []
        for top in ("Spaces", "FreeIva", "Squad"):
            d = Path(assets) / top
            if d.exists():
                for f in sorted(d.rglob("*.cfg")):
                    try:
                        out.append((f, kspcfg.load(f)))
                    except Exception:
                        pass
        # this mod's own patches to interiors (applied after FreeIVA's), so the preview shows them
        for f in sorted((Path(__file__).resolve().parent.parent / "configs").rglob("*.cfg")):
            try:
                out.append((f, kspcfg.load(f)))
            except Exception:
                pass
        _cache["cfgs"] = out
    return _cache["cfgs"]


def find_mu(assets, ref):
    """A MODEL's model = path (GameData-relative, no extension) as a file under the assets folder."""
    assets = Path(assets)
    parts = ref.replace("\\", "/").split("/")
    for i in range(len(parts)):
        p = assets.joinpath(*parts[i:]).with_suffix(".mu")
        if p.exists():
            return p
    return None


def prop_models(assets):
    """{prop name: [model paths]} with FreeIVA's @PROP model swaps applied."""
    if "models" in _cache:
        return _cache["models"]
    models = {}
    patches = []
    for f, root in _cfgs(assets):
        for n in root.nodes:
            if n.name == "PROP" and n.get("name"):
                ms = [find_mu(assets, m.get("model")) for m in n.nodes if m.name == "MODEL" and m.get("model")]
                if not ms and n.get("mesh"):
                    ms = [f.parent / n.get("mesh")]
                models.setdefault(n.get("name"), [p for p in ms if p])
            m = re.match(r"@PROP\[([^\]]+)\]", n.name)
            if m:
                patches.append((m.group(1), n))
            if n.name == "PROP" or m:
                pname = n.get("name") if n.name == "PROP" else m.group(1)
                for mod in n.nodes:
                    if mod.name == "MODULE" and mod.get("name") == "FreeIvaHatch":
                        HATCH_MODULES[pname] = mod
    for name, n in patches:
        if name not in models:
            continue
        if any(x.name.startswith("-MODEL") or x.name.startswith("!MODEL") for x in n.nodes):
            models[name] = []
        for x in n.nodes:
            if x.name == "MODEL" and x.get("model"):
                p = find_mu(assets, x.get("model"))
                if p:
                    models[name].append(p)
    _cache["models"] = models
    return models


def _apply_props(props, node):
    for x in node.nodes:
        if x.name == "PROP":
            props.append(Prop(x.get("name"), vec(x.get("position"), 3, (0, 0, 0)), vec(x.get("rotation"), 4, (0, 0, 0, 1)),
                              vec(x.get("scale"), 3, (1, 1, 1)), [m for m in x.nodes if m.name == "MODULE"]))
            continue
        m = re.match(r"([@!])PROP\[([^\]]+)\](?:,(\d+|\*))?", x.name)
        if not m:
            continue
        op, name, idx = m.group(1), m.group(2), m.group(3)
        matches = [p for p in props if p.name == name]
        if idx == "*":
            chosen = matches
        else:
            k = int(idx) if idx else 0
            chosen = matches[k:k + 1]
        for p in chosen:
            if op == "!":
                props.remove(p)
                continue
            for k, v in x.values:
                key = k.lstrip("@%")
                if key == "position":
                    p.pos = vec(v, 3, p.pos)
                elif key == "rotation":
                    p.rot = vec(v, 4, p.rot)
                elif key == "scale":
                    p.scale = vec(v, 3, p.scale)
            for mm in x.nodes:
                if mm.name == "MODULE":
                    p.modules.append(mm)


def props(assets, internal):
    """(internal model path, extra model paths, [Prop]) for an INTERNAL by name."""
    base = None
    for f, root in _cfgs(assets):
        for n in root.nodes:
            if n.name == "INTERNAL" and n.get("name") == internal:
                base = n
    if base is None:
        raise KeyError("no INTERNAL " + internal)
    model_refs = [m.get("model") for m in base.nodes if m.name == "MODEL" and m.get("model")]
    plist = []
    _apply_props(plist, base)
    tags = {}
    extra = []
    # FreeIVA's patches, in file order: by name, by model path, or by a FreeIva_InternalModel tag set earlier
    for f, root in _cfgs(assets):
        if "FreeIva" not in f.parts and "configs" not in f.parts:
            continue
        for n in root.nodes:
            if not n.name.startswith("@INTERNAL"):
                continue
            head = n.name
            hit = (f"@INTERNAL[{internal}]" in head
                   or any(r and f"#model[{r}]" in head for r in model_refs)
                   or any(f"#FreeIva_InternalModel[{t}]" in head for t in tags.get("FreeIva_InternalModel", [])))
            if not hit:
                continue
            for k, v in n.values:
                if k.lstrip("%@") == "FreeIva_InternalModel":
                    tags.setdefault("FreeIva_InternalModel", []).append(v)
            for m in n.nodes:
                if m.name == "MODEL" and m.get("model"):
                    p = find_mu(assets, m.get("model"))
                    if p:
                        extra.append(p)
            _apply_props(plist, n)
    main = find_mu(assets, model_refs[0]) if model_refs else None
    return main, extra, plist


def main():
    assets, internal = sys.argv[1], sys.argv[2]
    model, extra, plist = props(assets, internal)
    models = prop_models(assets)
    print("model", model, "extra", [str(e) for e in extra])
    for p in plist:
        if "--hatches" in sys.argv and "atch" not in (p.name or ""):
            continue
        hc = p.module("HatchConfig")
        print(f"  {p.name:28s} pos {p.pos} rot {p.rot} scale {p.scale} models {[m.name for m in models.get(p.name, [])]}"
              + (f" hatch {dict(hc.values)}" if hc else ""))


if __name__ == "__main__":
    main()
