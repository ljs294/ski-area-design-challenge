# Task 4.32: Building placement

This task places buildings the way CS2 does, and shows a lift's extras while the lift is placed (owner,
2026-11-28 and 2026-11-29 PT; plan approved 2026-11-29). It's new scope, apart from 4.50.

The work is cleared with 0.0:
- **Save:** save v19 and shape 19. 4.16 then takes v20.
- **4.16's pump houses:** 4.32 ships the generic tool, the footprint, the pad and the grading, and the network pump
  house's and booster's models. 4.16 keeps the water rules through the tool's hook.
- **Models:** they're used by prefab id, so 4.50's T3 meshes swap in.
- **Demo:** 166.

## Rules

| Id | Rule |
| --- | --- |
| BP-01 | A **placed building** is a kind, a footprint centre and a long-axis bearing (centidegrees, [0, 36000)). It's saved under `Buildings` from save v19 (shape 19). Place, Move and Remove are commands in the 100-step undo. The pump house and booster stay snowmaking network pieces and are never placed buildings. |
| BP-02 | `BuildingCatalog`: each kind's name, saved word, prefab id, footprint (from `tools/assets/buildings/*.json`), price, and whether the Buildings tab places it. The rows are the garage, the patrol hut, the pump house and the booster. |
| BP-03 | **Rotate (CS2-style):** Ctrl+wheel turns the building in hand 15° a notch, Ctrl+Shift+wheel 1° (owner 2026-11-29, BF3: the plain wheel always zooms). A new pick starts with the long side along the contour. The next placement keeps the last turn. |
| BP-04 | A **booster's** long axis follows its pipe, the way its pump pushes: the main enters the inlet gable and leaves the discharge gable. It has no rotation of its own (it snaps to the pipe, as CS2 snaps to a road). |
| BP-05 | Every building stands on a **level pad**: `TerminalPad`'s footprint plus 5 ft, flattened to the mean ground under the footprint, with 1:1 faces within 50 ft. Pads are laid in the earthwork fold's phase 4, after water, in creation order. This covers placed buildings, pump houses on Flatten and boosters. New pump houses are always on Flatten; a save from before v19 opens its pump houses on Slab, so their ground stays (owner 2026-11-29: "Only new ones"). |
| BP-06 | **Where not:** on another building or pump house (5 ft kept clear round the footprint), a lift terminal, a pond, a dam or a trail. Also not where the pad's faces leave a step over 3 ft at 50 ft ("Too steep here"). The ghost turns red and shows the same words. |
| BP-07 | **Click places it,** and the tool stays armed. Esc or right-click backs out one step. |
| BP-08 | **Cost** (`Domain/Costs/BuildingCost.cs`): the building, plus the pad's Grading and Clearing at the site-work rates. It's shown at the cursor before the click. |
| BP-09 | Clicking a placed building opens its card, with **Move** (the CS2 relocate: the ghost goes back on the cursor) and **Remove**. Built 2026-11-29: the card shares the water card's panel; a move or a removal regrades the pads in one undo step. |
| BP-10 | Each lift terminal in hand carries its **extras** (huts, unload ramp, stop gate, op pedestal) as ghosts, through the same code a built lift uses. Their cost is in the running total. |
| BP-11 | **The hook for 4.16:** `PlaceBuildingTool.Begin(kind, IPlacementRule[] rules)`. Each rule returns a problem or null for a ghost's centre and bearing, so 4.16 adds the 300 ft reach and the inlet and discharge ends without editing the tool. |

## PRs

- **A (domain and save):** `Building.cs`, `BuildingCommands.cs`, `BuildingRules.cs`, `BuildingEarthwork.cs`,
  `Costs/BuildingCost.cs`, the design document and bytes (shape 19), save v19 with its migration and the
  `TestData/formats/v19-save` fixture, and `BuildingTests`.
- **B (the tool):** `PlaceBuildingTool` and the Buildings tab, the ghost, placed buildings drawn by prefab id, the
  pump house and booster models in `SnowNetworkView`, and `PumpHouseTool` on the shared ghost and rotate.
- **C (lift extras while placing):** `TerminalGhost` draws its end's extras.

Out of scope: what buildings do in the simulation, the colour chooser (save v20+), and lodges.
