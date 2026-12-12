# SeamlessIVA 0.2.3

An add-on for **FreeIVA**: the hatches painted on crewed parts become working doors you can open, see through and
see into. (Coming next: walking in and out through them without the jump between IVA and EVA.)

## Install

Copy the `SeamlessIVA` folder into `GameData`. KSP 1.12.5. Needs **FreeIVA** and **ModuleManager**.
**Harmony** (`000_Harmony`) is optional: with it, FreeIVA's hatch key opens the outside door from inside.

## Doors

Parts with a door (this version):

- Command pods: **Mk1 Command Pod**, **Mk1-3 Command Pod**, **Mk1 Lander Can**, **Mk2 Lander Can** (and its old
  model), **PPD-12 Cupola**
- Cockpits: **Mk1 Cockpit**, **Mk2 Cockpit**, **Mk2 Inline Cockpit** (both sides), **Mk3 Cockpit** (both sides)
- Cabins: **PPD-10 Hitchhiker**, **Mk2 Crew Cabin**, **Mk3 Passenger Module** (top and bottom), **Mobile Processing
  Lab** (both sides)

Not yet: the Mk1 Inline Cockpit (no hatch is drawn on it) and the Mk1 Crew Cabin (no side hatch). Making History
parts follow.

The door is the hatch already drawn on the part, cut out of its model when the game loads (nothing of KSP's is
copied or changed on disk). It swings open on a hinge with a frame round the opening, and the inside of the hatch
swings with it (or, where FreeIVA has its own hatch just inside, that hatch opens with the door).

- **Part menu**: Open hatch / Close hatch (in flight and in the editor).
- **Action groups**: Toggle / Open / Close hatch.
- **On EVA**: near a door, FreeIVA's hatch key (F) opens or closes it.
- **Inside (IVA, FreeIVA)**: at the side hatch, the hatch key opens the outside door; with the door open it goes EVA
  as before. Hold FreeIVA's modifier (Left Alt) to close the door instead.

With a door open, you can see the cabin (seats, props and crew) from outside when the camera is near.

Doors only appear on KSP's own models. If another mod replaces a part's model (ReStock, for one), that part gets no
door and `KSP.log` says so. Doors for ReStock, Near Future and SSPX parts come later.

## Settings

`GameData/SeamlessIVA/PluginData/settings.cfg` (written on first run):

| Setting | Default | |
|---|---|---|
| `interiorRange` | 50 | interiors show through open doors within this many metres of the camera |
| `showInteriors` | True | |
| `trimInteriors` | True | hide interior pieces that stick out through the hull |
| `cabinLight` | True | a soft light inside parts seen through an open door |
| `evaDoorKey` | (empty) | key for doors on EVA (a Unity KeyCode name); empty = FreeIVA's hatch key |
| `evaReach` | 1.6 | metres from a door to use the key |
| `soundVolume` | 1 | door sounds (KSP's own latch and servo sounds) |

Messages go to `KSP.log` as `[SeamlessIVA]` lines.

## Licence

Code: MIT. Configs: CC BY-SA 4.0. See `LICENSE`.
