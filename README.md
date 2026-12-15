# SeamlessIVA

A FreeIVA add-on for KSP 1.12.5. It turns the hatches painted on crewed parts into working doors you can see
through, and (next) replaces the jump between IVA and EVA with walking through them. The player README and
changelog are in `package/`.

Phases (one version each):

1. **0.1, measurements**: how much the IVA costs (see the plan in the parent folder; small, so speed work waits).
2. **0.2.0, doors**: the painted hatch is cut out of the hull at load and hinged; the IVA shell is cut to match;
   the cabin is drawn through an open door from outside. 0.2.0–0.2.2 Mk1 and Mk1-3 pods; 0.2.3 the other stock
   crewed parts; 0.2.4 end hatches, the Mk1 Inline's canopy, FreeIVA's inside hatch swinging with the door.
3. **0.3, the transition**: walk out of the door into EVA and back in, first and third person.
4. **0.4, culling**: interiors loaded near the camera only.
5. **0.5, IVA remakes**: interiors that stick out of their parts or miss their doors.
6. Then ReStock, Near Future and SSPX doors.

## Layout

| Path | What |
|---|---|
| `src/Core/` | Pure logic, no Unity or KSP (unit-tested): `Vec` (vectors, affine transforms), `MeshData` (a mesh's channels), `DoorShape` (the door's frame and outline), `HullCutter` (cuts the outline out of a mesh: the hull with a hole, the leaf with back face and rim, the frame, the hinge), `SurfaceMap` (the hull's height over the door plane, which the cut follows), `ConvexBound` (a convex shape round the hull that interiors are clipped to), `DoorMotion` (opening and closing over time), `DoorConfig` (reads a `ModuleSeamlessDoor` node) |
| `src/Ksp/` | KSP glue: `ModuleSeamlessDoor` (the part module: cuts the hull once per part type, makes the leaf and frame objects, cuts the IVA shell when the interior exists, part menu, action groups), `InteriorView` (draws a part's interior into the flight camera while a door is open, clipped to the part's outside), `SeamlessAddons` (startup: settings, Harmony; flight: EVA key, interior views), `SeamlessEditor` (the editor's interior views; the toolbar settings window), `EditorInteriors` (inactive interior copies for the editor), `FreeIvaLink` (what is read from FreeIVA without Harmony: a hatch prop's door), `FreeIvaPatches` (with Harmony: FreeIVA's EVA hatch opens the door), `DoorSounds`, `MeshBridge` (Unity meshes to and from `MeshData`), `Settings`, `Log` |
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
7. The outline from the texture: `python3 tools/traceoutline.py <part> [door] --mode line|grad [--fit rect|trapezoid
   [--radius R] [--grow G]] [--band B] [--skip A-B] --check` renders the door square-on and, along rays from its
   middle, finds the painted line's middle (`line`) or a raised panel's edge (`grad`) within `--band` of the
   config's outline; `--fit` fits a rounded rectangle/trapezoid to those points (round corners, no noise). Prints
   `outline = ...` and renders it in red (`build/preview/trace/<part>_<door>_check.png`).
8. The inside hatch: `python3 tools/hatchfit.py <assets> <cfg> [--door]` finds FreeIVA's hatch prop behind each door
   and prints its depth, which side its hinge is on (hinge the door there: opposite its handles), and
   `jambInner`/`jambDepth` for a frame from the door to that prop's face. The prop's door swings with the door:
   `ivaHatchHinge = outer` (default: as one thick door) or `left|right|top|bottom` with `ivaHatchAngle = -95`
   (inwards on its own edge, for hatches deep in the part); `ivaHatch = <prop>|auto|none`.
   With `plug = true` the door carries the frame as a cone down to that hatch (a big door over a small hatch);
   `plugInner`/`plugDepth` end it at the hatch's door instead (FreeIVA's round hatch door: r 0.22, its outer face
   0.013 m outside the prop's middle; the props' +y points into the part).
9. End hatches: `python3 tools/enddoor.py <part> <node> [--radius R] [--airlock A] --out <cfg>` drafts a door where
   the node's axis meets the hull, with `attachNode = <node>`: the door is shut and its buttons hidden while
   something is attached there. `title` names a door in the part menu ("Open <title>").
10. `python3 tools/blender/sheet.py`-style contact sheets: `blender -b -P tools/blender/sheet.py -- out.png cols
   cell a.png b.png ...`.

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
- **The frame.** `jambDepth` deep; with `jambInner` it is lofted from the hull's outline to that outline at
  `jambDepth` (each point of the hull's ring meets the inner outline along the same direction from the middles),
  so it closes the gap to FreeIVA's hatch however the two are placed.
- **Seeing in.** Stock draws interiors only with the IVA camera. While a door is open and the camera is within
  `interiorRange`, `InteriorView` draws each interior renderer again with `Graphics.DrawMesh` into the flight camera,
  placed relative to the part, skipping depth masks; skinned meshes (kerbals) are baked ten times a second. Interior meshes are
  clipped to a convex shape round the hull's vertices (`ConvexBound`, 1 cm margin; cached per part type), so
  nothing pokes out through the hull and nothing inside it is lost. Vessels other than the active one get an
  interior made for the view (without crew), removed before stock makes its own on a vessel switch.
- **Side-on faces.** Faces edge-on to the door (the sides of handles and ridges) have no area to clip: they go
  whole with the door when their middle is inside the outline.
- **FreeIVA's hatch inside.** The hatch prop nearest behind the door (`ivaHatch`) has its door transform posed in
  `LateUpdate` (after its animations): its resting pose in the interior's space, turned with the door about the
  door's hinge (`outer`) or its own edge. No Harmony needed. FreeIVA's state is left alone: its "opening" an EVA
  hatch means going EVA.
- **End hatches.** `attachNode`: checked four times a second; with a part attached the door shuts at once, its
  buttons hide, and FreeIVA's own hatch (which handles passing between parts) is left alone.
- **The editor.** With `editorInteriors` on (the toolbar window), opening a door makes an inactive copy of the
  part's interior (`EditorInteriors`; its props never start, so FreeIVA's tool meshes are skipped) and draws it
  through the door as in flight.
- **Several doors on one hull mesh.** Cuts chain: each door's cut starts from the previous doors' result, keyed
  by the doors already in it, so every door on a part (and on every copy of it) finds its hull.
- **Keeping the interior inside** (`keepInsideHull`). On top of the convex-hull clip, `Carve.Without` takes convex
  regions out of each interior mesh, cutting triangles across their sides: each door's doorway (its outline, and
  the frame's inner outline, down to the frame's inner end, following the hull's curve). The hatch doors are never
  clipped. FreeIVA's own hatch openings need nothing more: it cuts them into the shell's prefab as the game loads
  (editor interiors included), then destroys its tools.
- **The part's shape.** `ConvexBound`: half-spaces facing 400 spread directions plus the hull's own face
  directions (flat faces get exact planes), each at the farthest hull point, 3 mm in. Interiors are clipped to it;
  inside hatch doors are clipped where they rest (and, with `ivaHatchTrim`, kept behind their outside door's back
  face), then swing clipped.
- **Doorway carve.** `Carve.Lining` gives a `Region`: a convex column split into cells (a fan of rays from the
  doorway's middle), each with a floor plane through the frame's points. Cells partition the column, so one pass
  over a triangle clips it to the column, then into each cell. Subtracting overlapping convex pieces one after
  another multiplied the fragments exponentially. Frames are two-sided.
- **Hole probe** (`SIVA_PROBE=out.json`, `SIVA_PROBE_ONLY=1` to skip the render; `tools/blender/probe.py`). Rays from
  nine eyes outside an open door through points across its opening, past back faces (KSP culls them) until a front
  face stops them, counting only rays that go into the hull. One nothing stops sees out of the part: it is a
  window when it passes glass just before it leaves (meshes whose materials are all translucent; hidden in the
  preview, as they are see-through in the game) or close to a FreeIVA hatch's middle (its porthole), else a hole.
  The IVA's depth mask is reported but can't tell windows (the Mk2 Lander Can's covers them). `SIVA_BG=r,g,b`
  renders on a loud background to see the holes.
- **Preview trim.** `tools/preview` writes the game's bound, doorway and door-space planes, and
  `tools/blender/ivatrim.py` applies them to the interior and props as `InteriorView` does (`SIVA_NO_TRIM=1` and
  `SIVA_KEEP=0` to compare). It first makes FreeIVA's load-time cuts (prop `cutout`s into the hatch's target mesh,
  `Cut` nodes' tools into theirs) and hides the tools.
- **Frames on curved hulls.** A frame's inner end never lies less than 1.5 cm below the hull, where it starts or
  where it ends. A frame tapering out to a wider inside hatch first runs straight in under the hole's edge to a
  knee (as deep as needed for the run from it to stay 2 mm under the hull, smoothed over neighbours), then out to
  the inside hatch. With `jambInner` the frame runs on 4.5 cm straight in past FreeIVA's hatch face, closing slits
  at its ring (the doorway carve still stops at the face).
- **Hull lining.** Where the interior is clipped at the hull (an interior bigger than its part: the Mk1 Pod), the
  hull's inside is drawn behind it (`Lining`): the trim samples points on what it takes away, and the hull meshes'
  triangles within 15 cm of those are drawn inside out. Only there, so the hull's painted windows never cover what
  the interior's windows look out at (the cupola).
- **FreeIVA's hatch props** (the frame round the inside hatch) are clipped to the hull but never carved by the
  doorway, which they line.
- **Painted outlines.** Doors with a black border painted round them use its inner edge
  (`tools/traceoutline.py --edge inner`), so the line stays on the hull.
- **Repainted hulls** (`paint*` keys; `Core/HullPaint.cs`, `Ksp/HullTextures.cs`). Where the painted hatch is a
  different shape from the interior's (Mk3 Cockpit), the door takes the interior hatch's shape and the hull texture
  is repainted to match at load: the texture is read back from the GPU (KSP's are not readable), each pixel is
  mapped to door coordinates through the hull triangles in the door's plane, `paintClear` polygons are filled
  smoothly from round them (Laplace), and `paintLine` (a line that wide outside the outline) and `paintWindow =
  u, v, width, height` are drawn, the window's glass glowing in `_Emissive`. Copies of the hull's materials take the
  textures, once per part type, before the cut (the leaf and frame use the hull's materials). No stock texture is
  shipped. The preview does the same (`tools/blender/texraw.py` moves textures to and from raw floats);
  `SIVA_PAINT_DEBUG=1` shows the mapped pixels (green) and the cleared ones (red). `tools/texmap.py` maps door
  points to texture pixels.
- **Interior fixes at load** (no stock interior is shipped). `ivaClear = mesh, ...` cuts the door's outline out
  of interior meshes to `ivaClearDepth` (default 0.15 m) and drops what it cut, nothing swinging (the Mk3 Cockpit's
  own door frame behind FreeIVA's ring; the Mk1 Cockpit's wall across its side doorway). It runs in
  `ModuleSeamlessDoor.CutShell`, so IVA and the outside view see it. (0.2.14's `ivaPanel`, re-texturing a panel
  from a wall's uvs, was removed in 0.2.15: the uvs came out scrambled in game.)
- **Inside hatches fitted to the doors** by ModuleManager patches to the interior (`@INTERNAL[...]
  { @PROP[hatch] { @position, @scale } }`, in the part's door cfg), when FreeIVA's hatch is not the painted door's
  size or place (Mk1 Cockpit; Mk2 Cockpit, Mk2 Inline, Mk2 Crew Cabin in 0.2.21). The leaf's door-plane extent is fitted to the outline per axis; a `jambInner`
  traced from the prop's frame is scaled with it. The preview's `ivaprops` reads this repo's `configs/` too.
  Where the interior's opening for the hatch was cut for its old size (Mk1 Inline's and the Mk2 parts' end walls), `ivaRingInner`,
  `ivaRingOuter`, `ivaRingLike = mesh` add a flat ring between the two outlines in the door's plane, parented to the
  interior (`Core/IvaRing.cs`, `ModuleSeamlessDoor.AddRing`): each vertex copies the uv and cabin-side depth of the
  nearest vertex of the named mesh nearest the door (the hatch frame), tucked 4 mm under it and 1 mm behind, so it
  continues the frame's edge with nothing projected.
- **Doorway carve modes.** `carve = false` leaves the interior uncarved; `carve = shut` carves only while the door
  is shut (`InteriorView` rebuilds when it opens or shuts, trims cached per state): the Mk1 Inline's canopy, whose
  interior sills stand through the shut canopy but close the gap round it when open. `carveOutline` (a list, or
  `outline` for the door's own, ignoring `jambInner`'s fan, which reaches the frame's deepest point) and
  `carveDepth` set what is carved, straight in from the hull.
- **A rim on a leaf's inside.** `leafRim` (u, v points, star-shaped from the outline's middle) gives the leaf a
  back face only between its cut and that edge: its own front, clipped, moved `leafThickness` in and turned to
  face in, so it carries the front's texture. Walls close both its edges. `leafRimAxis` (x, y, z, dx, dy, dz)
  moves it towards an axis, by the same share of each point's distance, instead of along the surface's normals.
  The Mk1 Inline canopy has one, its band seen from inside.
- **Doors cut on a painted edge.** `edgeUvPull` (metres) makes each side of the cut take its texture that far
  from the line, so a cut along a painted edge doesn't bleed. `leafPlainAt` gives the leaf's own edge its own look.
  `paintFill` / `paintFillLike` / `paintFillLighter` paint areas a colour taken from the hull, only over
  lighter pixels if given; `paintDepth` sets how far from the door's plane the hull is repainted. The Mk1 Inline
  canopy is cut on its traced dark band with all of these.
- **Frames ending on an interior's edge.** `jambInner` points may carry a depth (`u,v,w`): the frame ends
  `jambInnerBelow` under that edge, in strips kept under the hull between it and the cut. `boundInset` (default 3 mm)
  is how far inside the hull the interior is clipped; `jambTop` how far under the hull's cut edge the frame starts.
  The Mk1 Inline canopy uses all three (its interior's rim lies on the hull).
- **`jambInnerBelow`** sets the smallest depth under the hull at which a `jambInner` frame ends (default 1.5 cm).
  The Mk1 Inline canopy uses 3 mm, so its frame meets the interior's rim, which lies almost on the hull.
  The preview applies FreeIVA's `DeleteInternalObject` too (the Mk3's Object001, a closed door, hid the problem).
- **Editor hulls off** (`editorHideHulls`). In the editor, crewed parts with doors hide their own renderers and show
  their interiors alone (no lining), to look for gaps.
- **Always drawn** (`alwaysShowInteriors`). The interior views are made with every door shut too.
- **Which inside hatch.** A door takes the nearest FreeIVA hatch prop (`ivaHatch = auto`) unless another door on
  the part fits it better (the Mk1 pods' top hatch sits close to the side door).
- **Plugs** (`plug = true`). The door carries a copy of the frame, 3 mm inside it, facing out: a cone from the hull
  down to the inside hatch that swings out with both doors.
- **Editor tool meshes.** FreeIVA's props never start in the editor, so its tool meshes (`cutout`, `tube`, colliders,
  masks) are skipped by name.
- **FreeIVA.** Harmony postfix on `FreeIvaHatch.GetInteraction` and prefix on `SetDesiredOpen`: an EVA hatch whose
  part has a door (matched by airlock name, else the nearest within 0.5 m) opens the door while it's shut.

## Licence

Code MIT, configs CC BY-SA 4.0 (`LICENSE`). Uses FreeIVA (GPL-2) and Harmony only as references at build time; no
code or assets from either, or from KSP, are in this repository or the package.
