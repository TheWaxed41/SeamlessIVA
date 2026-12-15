# SeamlessIVA 0.2.22

An add-on for **FreeIVA**: the hatches painted on crewed parts become working doors you can open, see through and
see into. (Coming next: walking in and out through them without the jump between IVA and EVA.)

## Install

Copy the `SeamlessIVA` folder into `GameData`. KSP 1.12.5. Needs **FreeIVA** and **ModuleManager**.
**Harmony** (`000_Harmony`) is optional: with it, FreeIVA's hatch key opens the outside door from inside.

## Doors

Parts with a door (this version):

- Command pods: **Mk1 Command Pod**, **Mk1-3 Command Pod**, **Mk1 Lander Can**, **Mk2 Lander Can** (and its old
  model), **PPD-12 Cupola**
- Cockpits: **Mk1 Cockpit**, **Mk1 Inline Cockpit** (the canopy), **Mk2 Cockpit**, **Mk2 Inline Cockpit** (both
  sides), **Mk3 Cockpit** (both sides)
- Cabins: **PPD-10 Hitchhiker**, **Mk1 Crew Cabin**, **Mk2 Crew Cabin**, **Mk3 Passenger Module** (top and bottom),
  **Mobile Processing Lab** (both sides)
- **End hatches** on all of these that have one (the tops of the pods and landers, both ends of cabins, the rear of
  cockpits), while nothing is attached there. With a part attached the door stays shut and FreeIVA's own hatch is
  the way through.

Making History parts follow.

The door is the hatch already drawn on the part, cut out of its model when the game loads (nothing of KSP's is
copied or changed on disk). It swings open on a hinge with a frame round the opening, and the inside of the hatch
swings with it; FreeIVA's hatch just inside swings with the door too (as one thick door, or inwards on its own
hinge where it is deep in the part).

- **Part menu**: a button for each door, named for it: Open left hatch / Close front hatch / Open canopy (in flight
  and in the editor).
- **Action groups**: Toggle / Open / Close for each door.
- **On EVA**: near a door, FreeIVA's hatch key (F) opens or closes it.
- **Inside (IVA, FreeIVA)**: at the side hatch, the hatch key opens the outside door; with the door open it goes EVA
  as before. Hold FreeIVA's modifier (Left Alt) to close the door instead.

With a door open, you can see the cabin (seats, props and crew) from outside when the camera is near.

Doors only appear on KSP's own models. If another mod replaces a part's model (ReStock, for one), that part gets no
door and `KSP.log` says so. Doors for ReStock, Near Future and SSPX parts come later.

## Settings

The **SeamlessIVA toolbar button** (space centre, editors, flight) opens a small settings window:

- **Show the IVA in the editor when doors are open**: open a door in the VAB or SPH and see the cabin inside.
- **Keep the IVA inside the part (doors excepted)**: nothing of the cabin shows outside the part's hull or stands in
  a doorway; the doors and the hatches that swing with them are left whole.

All settings are in `GameData/SeamlessIVA/PluginData/settings.cfg` (written on first run; the same for every save):

| Setting | Default | |
|---|---|---|
| `interiorRange` | 50 | interiors show through open doors within this many metres of the camera |
| `showInteriors` | True | |
| `editorInteriors` | True | show the cabin through open doors in the editor (also in the toolbar window) |
| `trimInteriors` | True | hide interior pieces that stick out through the hull |
| `keepInsideHull` | True | keep the cabin inside the part: also clip it out of doorways, doors excepted (also in the toolbar window) |
| `alwaysShowInteriors` | False | draw the cabin all the time, not only while a door is open (also in the toolbar window) |
| `editorHideHulls` | False | in the editor, hide crewed parts' outsides and show their interiors alone, to look for gaps (also in the toolbar window) |
| `cabinLight` | True | a soft light inside parts seen through an open door |
| `evaDoorKey` | (empty) | key for doors on EVA (a Unity KeyCode name); empty = FreeIVA's hatch key |
| `evaReach` | 1.6 | metres from a door to use the key |
| `soundVolume` | 1 | door sounds (KSP's own latch and servo sounds) |

Messages go to `KSP.log` as `[SeamlessIVA]` lines.

## Licence

Code: MIT. Configs: CC BY-SA 4.0. See `LICENSE`.
