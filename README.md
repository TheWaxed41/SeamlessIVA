# SeamlessIVA

A FreeIVA add-on for KSP 1.12.5. It turns the hatches painted on crewed parts into working doors you can see
through, and (next) replaces the jump between IVA and EVA with walking through them. The player README and
changelog are in `package/`.

Phases (one version each):

1. **0.1, measurements**: how much the IVA costs (see the plan in the parent folder; small, so speed work waits).
2. **0.2.0, doors**: the painted hatch is cut out of the hull at load and hinged; the IVA shell is cut to match;
   the cabin is drawn through an open door from outside. 0.2.0–0.2.2 Mk1 and Mk1-3 pods; 0.2.3 the other stock
   crewed parts.
3. **0.3, the transition**: walk out of the door into EVA and back in, first and third person.
4. **0.4, culling**: interiors loaded near the camera only.
5. **0.5, IVA remakes**: interiors that stick out of their parts or miss their doors.
6. Then ReStock, Near Future and SSPX doors.

## Layout

| Path | What |
|---|---|
| `src/Core/` | Pure logic, no Unity or KSP (unit-tested): `Vec` (vectors, affine transforms), `MeshData` (a mesh's channels), `DoorShape` (the door's frame and outline), `HullCutter` (cuts the outline out of a mesh: the hull with a hole, the leaf with back face and rim, the frame, the hinge), `SurfaceMap` (the hull's height over the door plane, which the cut follows), `ConvexBound` (a convex shape round the hull that interiors are clipped to), `DoorMotion` (opening and closing over time), `DoorConfig` (reads a `ModuleSeamlessDoor` node) |
| `src/Ksp/` | KSP glue: `ModuleSeamlessDoor` (the part module: cuts the hull once per part type, makes the leaf and frame objects, cuts the IVA shell when the interior exists, part menu, action groups), `InteriorView` (draws a part's interior into the flight camera while a door is open, clipped to the part's outside), `SeamlessAddons` (startup: settings, Harmony; flight: EVA key, interior views), `FreeIvaPatches` (FreeIVA's EVA hatch opens the door; FreeIVA's hatch inside a door shown open with it), `DoorSounds`, `MeshBridge` (Unity meshes to and from `MeshData`), `Settings`, `Log` |
| `configs/Doors/<maker>/` | ModuleManager patches giving parts their doors (one file per part) |
| `package/` | Player README and CHANGELOG (shipped) |
| `tests/` | Console test program for `src/Core` |
| `tools/` | `build.py`, `package.py` (`--deploy`), `make.py`, `release.py`; door authoring: `survey.py`, `newdoor.py`, `pv.sh` (with `parts.py`), `doorpreview.py`, `surfprobe.py`, `uvmap.py`, `mudump.py`, `murender.py`, `muread.py`, `kspcfg.py`; `preview/` (runs `src/Core`'s cutter outside KSP), `blender/doorrender.py` |

## Build

`config.local.json` (copy `config.example.json`) sets `kspRoot`: a KSP folder holding `KSP_x64_Data/Managed`, with
FreeIVA in `GameData/FreeIva` and Harmony in `GameData/000_Harmony` (both compiled against, never shipped). Needs
Python 3 and the .NET SDK 8+.

```
python3 tools/make.py              # plugin + tests + package -> release/SeamlessIVA-<version>.zip
python3 tools/make.py --deploy     # ...and install into kspRoot's GameData (KSP closed; settings kept)
```

## Adding a door

Doors are configured per part in `configs/Doors/<maker>/<part>.cfg` (`ModuleSeamlessDoor`; every key is described
in `src/Core/DoorConfig.cs`). Coordinates are in the part model's space (the `.mu` file's root), in metres; `u` is
along the door's right, `v` along its up.

0. `python3 tools/survey.py <assets> [part ...]`: every crewed part's model, hull meshes, airlocks, interior and
   FreeIVA hatches. `python3 tools/newdoor.py <assets> <part> <airlock> --out configs/Doors/Squad/<part>.cfg
   [--door NAME] [--normal x,y,z] [--up x,y,z]` drafts a door from an airlock (hull mesh, centre on the hull,
   normal, the interior wall behind it); run it again with another airlock and `--door` to add a second door.
   `tools/pv.sh <part> [door] <doorpreview options>` runs `doorpreview.py` with the part's model and interior
   (listed in `tools/parts.py`).
1. `python3 tools/mudump.py <part.mu>`: the hull mesh's name and vertex count (`meshes`, `meshVertices`), and the
   airlock transform (its position and facing are a first guess for `center`, `normal` and `up`).
2. `python3 tools/surfprobe.py <part.mu> --at <airlock> --dir <normal>`: where the hull is along the normal; move
   `center` onto it. With `--iva` on the interior model: which IVA mesh is behind the door (`ivaMeshes`) and how deep.
3. `python3 tools/doorpreview.py <cfg> --model <part.mu> --measure 1.4 --solid`: a square-on view with a 5 cm grid
   and the outline in red. Fit the outline (`width`/`height`/`bottomWidth`/`topWidth`/`corner`/`offset`, or `outline`
   as `u,v; u,v; ...`, convex) to the hatch. Check against the texture too (drop `--solid`): a hatch is often only
   painted, and bigger than any recess in the model (the Mk1's window recess is not its hatch). To trace a painted
   border exactly, pick pixels on it in the texture and `python3 tools/uvmap.py <part.mu> --mesh <hull> --center ...
   --normal ... --up ... --px "x,y; ..." --flip` (KSP's DDS files are upside down; `--flip` is right for them).
4. `python3 tools/doorpreview.py <cfg> --model <part.mu> --iva <iva.mu> --view corner --angle 90 --solid`: the door
   cut and open, with the cutter's numbers (triangles cut, how far the surface is from `center`, and triangles "left
   in the hole", which should be 0 for the outside). `--no-hull` shows the interior's cut alone.

5. Inside: where FreeIVA has a hatch prop of its own behind the door (most stock parts; FreeIVA's configs in its
   `Squad/PartCfgs`, props placed in the interior's space, which is the part's turned by `Euler(90, 180, 0)`:
   part = (-x, -z, -y)), FreeIVA already cuts the wall behind it: give no `ivaMeshes`, and set `jambDepth` to the
   prop's depth behind the door so the frame meets it. Only where FreeIVA's hatch there is invisible (the Mk1 pods)
   cut the interior's wall yourself (`ivaMeshes`).
6. Painted borders: the frame and the door's edge take their look from 4 cm in from the hinge's middle, which can
   land on a dark painted line; `plainAt = u, v` picks a plain spot instead.

Negative coordinates in a single argument need `=`: `--at=-0.3,0.4,-0.5` (otherwise it reads as an option).

Blender 4.5 with the io_object_mu add-on is needed for the pictures (`blender` on the path, or `~/.local/bin`).

## How it works

- **The cut.** At a part's first `OnStart`, each listed hull mesh is copied and cut along the outline (prism along
  the door normal). The hull's outer surface is mapped over the door (`SurfaceMap`, looking up to `searchDepth`
  below the door plane, so a hull curving away at the door's sides is followed), and every triangle within
  `depthIn`/`depthOut` of that surface is cut, whichever way it faces (so a window's ring goes with the door). Triangles crossing the outline
  are clipped exactly. The hull gets the hole; the cut-out piece becomes the leaf, given a back face and a rim
  `leafThickness` thick, and a frame `jambDepth` deep lines the hole. Results are cached per part type, so every
  instance shares the meshes. A different vertex count than `meshVertices` (another mod's model) skips the door.
- **The hinge.** On a side of the outline (`hinge = left|right|top|bottom`, following a slanted side) or a line,
  fitted in 3D through the cut edge's points along that side (so it lies on the hull, not on the door plane).
  The leaf hangs under a pivot object at the hinge, turned by `DoorMotion` up to `openAngle`.
- **The inside.** When the part's interior exists, its shell meshes (`ivaMeshes`) are cut with the same outline and
  the same hinge (the interior placed as KSP places it, `Euler(90, 180, 0)` from the part), taking only surfaces
  within `ivaDepthIn` of the outside's surface, so whatever stands behind the wall (a dashboard) stays put.
  `ivaIslandDepth` (and `islandDepth` outside) also takes separate pieces lying wholly inside the outline down to
  that depth (the Mk1-3's window ring), while pieces running past the outline (struts) stay. With an inside cut
  the outer leaf gets no back face (`leafBack`): the interior's panel is its back, and `leafThickness` should reach
  it so the door's edge closes the gap.
- **Seeing in.** Stock draws interiors only with the IVA camera. While a door is open and the camera is within
  `interiorRange`, `InteriorView` draws each interior renderer again with `Graphics.DrawMesh` into the flight camera,
  placed relative to the part, skipping depth masks; skinned meshes (kerbals) are baked ten times a second. Interior meshes are
  clipped to a convex shape round the hull's vertices (`ConvexBound`, 1 cm margin; cached per part type), so
  nothing pokes out through the hull and nothing inside it is lost. Vessels other than the active one get an
  interior made for the view (without crew), removed before stock makes its own on a vessel switch.
- **Side-on faces.** Faces edge-on to the door (the sides of handles and ridges) have no area to clip: they go
  whole with the door when their middle is inside the outline.
- **FreeIVA's hatch inside.** When the door opens, FreeIVA's EVA hatch at the same airlock is shown open (its
  animation played, or its door hidden), and shown shut again as the door closes. Only its look changes: FreeIVA's
  "opening" an EVA hatch means going EVA, so its state is left alone.
- **FreeIVA.** Harmony postfix on `FreeIvaHatch.GetInteraction` and prefix on `SetDesiredOpen`: an EVA hatch whose
  part has a door (matched by airlock name, else the nearest within 0.5 m) opens the door while it's shut.

## Licence

Code MIT, configs CC BY-SA 4.0 (`LICENSE`). Uses FreeIVA (GPL-2) and Harmony only as references at build time; no
code or assets from either, or from KSP, are in this repository or the package.
