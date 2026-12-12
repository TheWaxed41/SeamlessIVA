# SeamlessIVA

A FreeIVA add-on for KSP 1.12.5. It turns the hatches painted on crewed parts into working doors you can see
through, and (next) replaces the jump between IVA and EVA with walking through them. The player README and
changelog are in `package/`.

Phases (one version each):

1. **0.1, measurements**: how much the IVA costs (see the plan in the parent folder; small, so speed work waits).
2. **0.2.0, doors**: the painted hatch is cut out of the hull at load and hinged; the IVA shell is cut to match;
   the cabin is drawn through an open door from outside. Mk1 and Mk1-3 pods first, then the other crewed parts.
3. **0.3, the transition**: walk out of the door into EVA and back in, first and third person.
4. **0.4, culling**: interiors loaded near the camera only.
5. **0.5, IVA remakes**: interiors that stick out of their parts or miss their doors.
6. Then ReStock, Near Future and SSPX doors.

## Layout

| Path | What |
|---|---|
| `src/Core/` | Pure logic, no Unity or KSP (unit-tested): `Vec` (vectors, affine transforms), `MeshData` (a mesh's channels), `DoorShape` (the door's frame and outline), `HullCutter` (cuts the outline out of a mesh: the hull with a hole, the leaf with back face and rim, the frame, the hinge), `DoorMotion` (opening and closing over time), `DoorConfig` (reads a `ModuleSeamlessDoor` node) |
| `src/Ksp/` | KSP glue: `ModuleSeamlessDoor` (the part module: cuts the hull once per part type, makes the leaf and frame objects, cuts the IVA shell when the interior exists, part menu, action groups), `InteriorView` (draws a part's interior into the flight camera while a door is open, trimmed to the part's colliders), `SeamlessAddons` (startup: settings, Harmony; flight: EVA key, interior views), `FreeIvaPatches` (FreeIVA's EVA hatch opens the door), `DoorSounds`, `MeshBridge` (Unity meshes to and from `MeshData`), `Settings`, `Log` |
| `configs/Doors/<maker>/` | ModuleManager patches giving parts their doors (one file per part) |
| `package/` | Player README and CHANGELOG (shipped) |
| `tests/` | Console test program for `src/Core` |
| `lib/` | `0Harmony.dll`, a build reference for KSP folders without Harmony (not shipped) |
| `tools/` | `build.py`, `package.py` (`--deploy`), `make.py`, `release.py`; door authoring: `doorpreview.py`, `surfprobe.py`, `mudump.py`, `murender.py`, `muread.py`, `kspcfg.py`; `preview/` (runs `src/Core`'s cutter outside KSP), `blender/doorrender.py` |

## Build and deploy

Copy `config.example.json` to `config.local.json` (not committed) and set `kspRoot` to your KSP folder, the one
holding `GameData` and `KSP_x64_Data`. That folder needs FreeIVA (`GameData/FreeIva`) to compile against. Harmony
comes from its GameData if it has one, otherwise from `lib/0Harmony.dll` (MIT, used for building only, never
shipped). Needs Python 3 and the .NET SDK 8+.

```
py tools\make.py                                  # plugin + tests + package -> release\SeamlessIVA-<version>.zip
py tools\make.py --deploy                         # ...and install into kspRoot's GameData
py tools\make.py --deploy --ksp "D:\KSP clean"    # build against and install into another KSP folder
```

(Linux: `python3 tools/make.py ...`.) KSP must be closed to deploy. The old `GameData/SeamlessIVA` is replaced
and its `PluginData` (your settings) is kept. Single steps: `tools/build.py`, `tools/package.py [--deploy]`.

## Adding a door

Doors are configured per part in `configs/Doors/<maker>/<part>.cfg` (`ModuleSeamlessDoor`; every key is described
in `src/Core/DoorConfig.cs`). Coordinates are in the part model's space (the `.mu` file's root), in metres; `u` is
along the door's right, `v` along its up.

1. `python3 tools/mudump.py <part.mu>`: the hull mesh's name and vertex count (`meshes`, `meshVertices`), and the
   airlock transform (its position and facing are a first guess for `center`, `normal` and `up`).
2. `python3 tools/surfprobe.py <part.mu> --at <airlock> --dir <normal>`: where the hull is along the normal; move
   `center` onto it. With `--iva` on the interior model: which IVA mesh is behind the door (`ivaMeshes`) and how deep.
3. `python3 tools/doorpreview.py <cfg> --model <part.mu> --measure 1.4 --solid`: a square-on view with a 5 cm grid
   and the outline in red. Fit the outline (`width`/`height`/`bottomWidth`/`topWidth`/`corner`/`offset`, or `outline`
   as `u,v; u,v; ...`, convex) to the painted hatch.
4. `python3 tools/doorpreview.py <cfg> --model <part.mu> --iva <iva.mu> --view corner --angle 90 --solid`: the door
   cut and open, with the cutter's numbers (triangles cut, how far the surface is from `center`).

Blender 4.5 with the io_object_mu add-on is needed for the pictures (`blender` on the path, or `~/.local/bin`).

## How it works

- **The cut.** At a part's first `OnStart`, each listed hull mesh is copied and cut along the outline (prism along
  the door normal, within `depthOut`/`depthIn` of `center`, on surfaces facing out). Triangles crossing the outline
  are clipped exactly. The hull gets the hole; the cut-out piece becomes the leaf, given a back face and a rim
  `leafThickness` thick, and a frame `jambDepth` deep lines the hole. Results are cached per part type, so every
  instance shares the meshes. A different vertex count than `meshVertices` (another mod's model) skips the door.
- **The hinge.** On a side of the outline (`hinge = left|right|top|bottom`, following a slanted side) or a line.
  The leaf hangs under a pivot object at the hinge, turned by `DoorMotion` up to `openAngle`.
- **The inside.** When the part's interior exists, its shell meshes (`ivaMeshes`) are cut with the same outline and
  the same hinge (the interior placed as KSP places it, `Euler(90, 180, 0)` from the part), the cut facing inward.
- **Seeing in.** Stock draws interiors only with the IVA camera. While a door is open and the camera is within
  `interiorRange`, `InteriorView` draws each interior renderer again with `Graphics.DrawMesh` into the flight camera,
  placed relative to the part, skipping depth masks; skinned meshes (kerbals) are baked ten times a second. Vertices
  outside the part's convex colliders are trimmed (cached per part type). Vessels other than the active one get an
  interior made for the view (without crew), removed before stock makes its own on a vessel switch.
- **FreeIVA.** Harmony postfix on `FreeIvaHatch.GetInteraction` and prefix on `SetDesiredOpen`: an EVA hatch whose
  part has a door (matched by airlock name, else the nearest within 0.5 m) opens the door while it's shut.

## Licence

Code MIT, configs CC BY-SA 4.0 (`LICENSE`). Uses FreeIVA (GPL-2) and Harmony only as references at build time; no
code or assets from either, or from KSP, are in this repository or the package.
