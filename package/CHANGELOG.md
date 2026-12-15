# SeamlessIVA changelog

## 0.2.22

- Mk2 Crew Cabin, top hatch: FreeIVA's hatch inside sits just under the hull again, and is half as thick.
  - 0.2.21's resize had sunk it 9 cm, so its connecting tube hung below the cabin ceiling. That was the odd white
    funnel around the hatch inside, and it made the hatch look oversized when open.
  - The door frame now runs straight down to the ceiling, in place of the flare traced from the old, larger hatch.

## 0.2.21

- Mk2 Cockpit, Mk2 Inline Cockpit, Mk2 Crew Cabin: FreeIVA's hatches inside are resized and moved so each one is
  exactly its outside door's size and place. Before, they were up to 16 cm wider (the Crew Cabin's side hatch) or
  5 cm off (the Mk2 Cockpit's side hatch).
- Mk2 Cockpit, side hatch: its frame runs back to FreeIVA's hatch, which sits tilted in the hull (5 cm deep at its
  hinge side, 11 cm at its handle side). This closes the gap that showed past the hatch's handle side.
- End hatches of all three: a ring, coloured like the hatch's frame, fills between the resized frame and the end
  wall's opening, which was cut for the old size.
- Mk2 Crew Cabin, end hatches: the frame runs 3 mm deeper, so it no longer flickers against FreeIVA's frame.

## 0.2.20

- Mk1 Inline Cockpit, canopy: a dark rim on its inside, matching the band on its outside, so it's no longer
  see-through all round. The glass inside the rim stays see-through.
  - The rim is the canopy's own band, from the cut in to the band's raised lip, 2 cm thick, with walls on both
    of its edges.
- New door keys:
  - `leafRim` (u, v points): the inner edge of a rim on the leaf's inside, in place of the plain edge.
  - `leafRimAxis` (a point and a direction): moves the rim towards that axis instead of along the surface's
    normals, which can't open cracks.
- Building against a KSP install whose game assemblies need netstandard.dll (KSP Retooled) works.

## 0.2.19

- Mk1 Inline Cockpit, canopy: cut along its painted dark edge, so no white edge is left on the canopy.
  - The cut follows the edge as traced from the hull's texture. Where it has to bridge a slight inward bend, that
    bit of canopy is painted the edge's colour.
  - The canopy and the hull share texture pixels along the cut. Each side now takes its texture from 4 mm its own
    side of the line, so neither shows the other's colour.
  - The canopy's own edge (its thickness) is the dark edge colour.
- Mk1 Inline Cockpit, canopy: the frame filling the gap round the open canopy is the hull's white, not black.
- New door keys:
  - `leafPlainAt`: where the door leaf's own edge takes its look from (default: `plainAt`'s).
  - `edgeUvPull`: how far each side of the cut takes its texture from the line (default 0, off).
  - `paintFill` (polygons), `paintFillLike` (where the colour comes from), `paintFillLighter` (only pixels brighter
    than this change): fills areas with a colour from the hull's texture.
  - `paintDepth`: how far from the door's plane the hull is repainted (default 0.15 m).

## 0.2.18

- Mk1 Inline Cockpit, canopy: no more gaps round the open canopy.
  - The slit along the back of the opening is closed, and so are the holes at its rear corners. The interior was
    being clipped 3 mm inside the hull, and its rim lies right on the hull.
  - The frame round the opening now ends on the interior's own edge. That edge is straight-sided and the canopy is
    curved, so the frame follows the hull's curve between the two, never coming up through the shut canopy.
- Mk1 Inline Cockpit, canopy: the frame is the canopy's own dark edge colour. It showed as a pale blue strip.
- Mk1 Inline Cockpit, canopy: see-through from inside, like the game's other windows. The interior's scuffed glass
  is gone, and so are the marks it left on the inside of the open canopy.
- New door keys:
  - `boundInset` sets how far inside the hull the interior is clipped (default 0.003).
  - `jambTop` sets how far under the hull's cut edge the frame's top edge sits (default 0.001).
  - `jambInner` may give a depth with each point (`u,v,w`). The frame then ends `jambInnerBelow` under that edge,
    following the hull in between.

## 0.2.17

- Mk1 Inline Cockpit, canopy: the interior's scuffed inner glass now swings up with the canopy. It used to stay
  hanging in the opening.
- Mk1 Inline Cockpit, canopy: the corners of the canopy's dark frame by the MK-1 marking open with it. Before,
  a sliver stayed on the hull.
- Mk1 Inline Cockpit, canopy: the frame round the opening ends flush with the interior's rim, 3 mm under the hull.
  It used to end 1.5 cm under it, which left jagged specks and a dark slit at the back of the opening.
- New door key: `jambInnerBelow` sets how far under the hull a `jambInner` frame ends, at least (default 0.015).

## 0.2.16

- Mk1 Inline Cockpit, end hatches: the hatches inside are the size and place of the hatches painted on the ends
  (they were 0.50 x 0.62 m against 0.47 x 0.58 m). A thin ring in the hatch frame's own dark finish fills round
  the smaller frame, where the end wall's opening was cut for the old size.
- Mk1 Inline Cockpit, canopy: no more gap round the open canopy down behind the interior's walls. A frame runs
  from the canopy's edge to the interior's opening, and the interior's sills under the canopy's frame are only
  trimmed while the canopy is shut (they stood through it when shut, and are what closes the gap when open).
- New door keys: `ivaRingInner`, `ivaRingOuter`, `ivaRingLike` (a ring round an inside hatch made smaller than
  its opening); `carve = shut | false`, `carveOutline`, `carveDepth` (how the interior is trimmed out of the doorway).

## 0.2.15

- Mk3 Cockpit, rear hatch: the plate FreeIVA puts round it is back as FreeIVA has it. 0.2.14's re-texturing
  gave it scrambled patches of the interior's texture in game.
- Mk1 Cockpit: both hatches inside are the size and place of the doors painted on the hull. The curved side one
  was 0.60 x 0.49 m and 2-4 cm off the 0.56 x 0.45 m door; the rear one 0.50 x 0.62 m against 0.48 x 0.59 m.
  They are moved and scaled by a ModuleManager patch to the interior.
- Mk1 Cockpit, side door: the interior's wall no longer shows as a strip down one side of the open doorway; the
  door's outline is cleared out of it.

## 0.2.14

- Mk3 Cockpit, side doors: the black border inside FreeIVA's hatch ring is gone. It was the interior's own door
  frame, 8 cm in, with a rectangular hole; the doorway is now cleared through it.
- Mk3 Cockpit, rear hatch: the plate FreeIVA puts round it sits just behind the wall and takes the wall's texture.
  It stood 6 mm out and was flat grey. (Taken back in 0.2.15: the texture came out scrambled in game.)
- Fixes to interiors are made as the interior loads (no interior file is shipped): `ivaClear` cuts the door's
  outline out of interior meshes, `ivaPanel` fits a panel into the wall it covers (removed in 0.2.15).

## 0.2.13

- Mk3 Cockpit: the side doors are the shape and size of FreeIVA's hatch inside them (0.88 x 0.71 m, rounded; they
  were teardrops 23 cm off it). The hull's texture is repainted to match when the game loads: the teardrop hatch
  and the two vent slots it overlapped are painted out, and a black line round the door and a window like the
  inside hatch's are painted on. Nothing of the stock texture is shipped.

## 0.2.12

- Mk1 Inline Cockpit: the canopy's hinge is at its front tip, where the canopy meets the nose (it sat 4 cm back,
  on a line across the canopy's curved front).

## 0.2.11

- Doors with a black outline painted round them (Mk1 and Mk2 cockpits, Mk1, Mk2 and Mk3 cabins, the Mk3 cockpit)
  now open on the outline's inner edge: the black line stays on the hull and everything inside it is the door.
- Mk2 Lander Can: the side door is cut inside the raised panel it is painted on, so the panel's bevelled edge stays
  on the hull. That edge made the jagged frame top.
- Door frames run 4.5 cm past FreeIVA's hatch ring into the cabin, which closes the slits seen beside the Mk2
  Lander Can's and the cupola's hatches. Frames that taper inward bend straight down under the hole's edge first,
  so they stay under the hull.
- Mk1 Pod (and other parts whose interior is bigger than the part): where the interior is clipped at the hull, the
  hull's inside is drawn behind it, so there are no holes into the world. Only there: it never covers what the
  interior's windows look out at.
- FreeIVA's hatch frames inside the cabin are no longer cut away by the doorway (the gap under the Mk1 Pod's top
  hatch ring).
- New editor setting (toolbar window, `editorHideHulls`): hide crewed parts' outsides and show their interiors
  alone, to look for gaps.

## 0.2.10

- No more square holes with "keep the IVA inside" on, and the Mk1 Lander Can's bars stay. FreeIVA already cuts its
  hatch openings into the cabin as the game loads; SeamlessIVA cut them again, too big and through everything
  behind them. It no longer does.
- New setting (toolbar window, `alwaysShowInteriors`): draw the interior all the time, not only while a door is
  open.
- Mk1 Cockpit: the side door's frame runs straight in under the hull. It no longer shows outside the shut door.
- Frames that taper to a wider inside hatch (Mk2 cabins, Mk2 Lander Cans) stay under a hull that curves away: no
  more frame showing beside shut doors.
- All stock doors were checked open and shut in the preview, which now shows FreeIVA's own cuts: no gaps found
  between the frames and the interiors.

## 0.2.9

- No more square holes in the interior round doors (in flight). FreeIVA throws its hatch cutout away once it has
  cut the cabin with it, so the opening fell back to a box. It now comes from the prop's original, and only the
  cabin's shell is cut by it, never the props (a seat over the cupola's floor hatch).
- The doorway is cut out of the interior in the frame's own shape: straight in, or tapering to the inside hatch
  (cupola, lander cans), following the hull's curve. Before, it was a column as wide as the outside door (the gap
  in the cupola's floor).
- Door frames (and the cupola's and Mk1 Lander Can's cones) are two-sided. From the cabin you see the frame's
  back where the interior is cut away, not the outside through it.
- Mk1 Cockpit: FreeIVA's curved hatch door is trimmed to the outside door's own curve, not to boxes under it (it
  was cut to pieces).
- With "keep the IVA inside" on, those cuts were what showed. Black lines on the hull should be gone with them:
  cracks at a door's seam now show the frame, not the outside behind it.

## 0.2.8

- Mk1 pod top hatch: the door is the size of FreeIVA's hatch door inside, and they open together (the inside one
  swung the other way).
- The interior no longer shows through the hull when a door is open (the black lines round the Mk1 Lander Can
  and the Mk1 pod). The trim to the part's shape now has a plane for each of the hull's flat faces, and stays 3 mm
  inside it.
- FreeIVA's hatch doors no longer stand out through their shut outside doors (Mk2 Inline Cockpit, Mk1 pod top).
- Behind an inside hatch, the interior is cut away in the shape of FreeIVA's own opening, round or rounded, not a
  box round it.
- Mk1 Cockpit: the side door's frame no longer stands out of the hull at the door's sides, where the cockpit
  curves away.

## 0.2.7

- Mk1-3 top hatch: the door is exactly the size of FreeIVA's hatch door inside, and they open together.
- PPD-12 Cupola floor hatch: the cone now reaches the hatch door inside (it stopped 3 cm short and too wide).
- Mk1 Lander Can top hatch: a cone down to the hatch inside too, swinging out with it as one piece.

## 0.2.6

- Mk1 and Mk1-3 pods: opening the side hatch no longer swings the top hatch's inside door. Each inside hatch now
  goes to the door it fits best.
- Mk1-3 top hatch: the door is the size of FreeIVA's hatch behind it (the painted ring is wider), with no gap
  around it.
- PPD-12 Cupola floor hatch: the door carries a cone down to the hatch inside and swings out with it as one piece
  (`plug`).
- Mk2 Lander Can top hatch: the outer shell's top, which ran under the door, is cut too.
- Mk1 Inline Cockpit canopy: hinged at the front (at the rear it swung into the hull), and its edge follows the
  canopy's frame smoothly (it left slivers of frame behind).
- Editor: FreeIVA's hatch tunnels no longer show through the hull (they're only meant for IVA).
- Keeping the interior inside: behind an inside hatch, only what FreeIVA itself hides there is cut away (it took
  a strip off the Mk1 Lander Can's wall below its hatch).

## 0.2.5

- Every door on a part now has its part-menu buttons. Only one did, because the first door's cut hid the others
  from the parts sharing that hull.
- New setting, on by default (`keepInsideHull`, also in the toolbar window): nothing of the cabin shows outside the
  part. Interior pieces are clipped to the hull, and out of each doorway and the opening its inside hatch swings
  out of. The doors and their hatches are left whole. This clears the two bars that stood in the Mk1 Lander Can's
  open doorway.
- Rounder door corners: each hatch's corner radius measured from its texture (most are 0.12-0.15 m, twice what
  they were).

## 0.2.4

- End hatches: doors on the ends of cockpits and cabins (and the tops of the Mk1 and Mk1-3 pods and the Mk1
  Lander Can), used while nothing is attached there. With a part attached, the door stays shut, its buttons go away
  and FreeIVA's own hatch is the way through.
- The Mk1 Inline Cockpit's canopy opens (hinged at its rear), and the Mk1 Crew Cabin has its end hatches.
- FreeIVA's hatch just inside a door now swings with it, with or without Harmony (it stayed shut without Harmony):
  as one thick door where it is close behind, or inwards on its own hinge where it is deep in the part.
- The door's frame now runs from the hatch on the hull to the hatch inside, so there are no gaps at the edges to see
  through the back of the cabin wall.
- Doors follow the hatches painted on the parts, round corners and all (they were too square), traced from the
  parts' own textures.
- Doors hinge on the side opposite the handle of the hatch inside (the Mk1 Cockpit's on its front edge).
- Each door has its own part-menu buttons and actions, named for it: "Open left hatch", "Close front hatch",
  "Open canopy".
- A toolbar button opens SeamlessIVA's settings: for now, whether the editor shows the cabin through open doors.

## 0.2.3

- Doors on 13 more crewed parts: the PPD-12 Cupola, PPD-10 Hitchhiker, Mk1 Lander Can, both Mk2 Lander Cans (the
  current model and the old one), Mk1 Cockpit, Mk2 Cockpit, Mk2 Inline Cockpit (both sides), Mk3 Cockpit (both
  sides), Mk2 Crew Cabin, Mk3 Passenger Module (both hatches) and Mobile Processing Lab (both sides).
- Where FreeIVA has a hatch of its own just inside the door, it opens and closes with the door, and the door's
  frame reaches back to it.
- Raised details on a hatch (handles, ridges) go with the door whole: their sides were left in the doorway.

## 0.2.2

- Doors now turn about their own edge: the hinge was set up to 17 cm outside the hull on curved pods, so the open
  door stood away from the opening.
- Mk1-3: the window's ring on the inside of the hatch goes with the door (it was left floating in the doorway).
- No gap between the outside of a door and its inside panel: the door's edge reaches back to the panel, and the
  panel is the door's back (a flat back face covered the door's window when seen from inside).

## 0.2.1

- Mk1 Command Pod: the door is now the whole hatch painted on the pod (window, handle and all), not just the
  window.
- The inside of the Mk1's door no longer takes part of the dashboard (the top of the radar screen) with it.
- Doors take everything on the hatch, so the Mk1-3's door comes away whole: no gaps in it and no ring of its window
  left floating in the doorway (seen from inside).
- The frame round the opening no longer shows as a thin line round a closed door.
- Interiors seen through an open door are no longer missing walls (the Mk1-3's sides): they are only clipped where
  they would stick out through the hull.

## 0.2.0

- Working outside doors on the Mk1 and Mk1-3 Command Pods: the painted hatch is cut out of the hull when the game
  loads and swings open on a hinge, with a frame and the inside of the hatch moving with it.
- Open and close from the part menu (flight and editor), action groups, the hatch key on EVA, and FreeIVA's hatch
  key from inside (with Harmony).
- See into the cabin through an open door from outside, with crew, within 50 m of the camera; interior pieces
  that poke through the hull are hidden.
- Door sounds from KSP's own latch and servo sounds.
