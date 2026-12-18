# Lift asset pipeline (LP1-LP8)

Blender scripts build chairlift terminals and chairs from a dimension file, with no manual modelling. The same
spec always produces the same meshes (the build compares hashes). The first product is the fictional
**Sessellift FGQ-4**, a fixed-grip quad: a drive (top) terminal, a return (bottom) terminal, a quad chair and
a kit of line towers.
Its review, decisions and retrospective are in
[lift-pilot-sessellift-fgq4.md](../../../docs/plans/lift-pilot-sessellift-fgq4.md). The same pipeline builds
the **SLE snow guns** ([snow-guns-sle.md](../../../docs/plans/snow-guns-sle.md)): a stick gun on a 10, 20 or 30 ft
lance and a ground gun on a tripod; the **Monta FG4** terminals ([lift-monta-fg4.md](../../../docs/plans/lift-monta-fg4.md)),
which carry the Sessellift chair; and the **Chairworks quad chair** with either grip
([chairs-chairworks.md](../../../docs/plans/chairs-chairworks.md)).

| File | Purpose |
|---|---|
| `sessellift_fgq4.json` | Our dimensions in millimetres: `common` (rope elevation, line gauge, rope, sheaves, bullwheel), then one section per asset |
| `sle_guns.json` | The snow guns' dimensions (`stickGun`, `groundGun`, `tripod`) and their `catalog` names; an asset module names its spec with `SPEC` |
| `monta_fg4.json` | The Monta terminals' dimensions (`common`, `drive`, `return`) and their `catalog` |
| `chairworks_chair.json` | The Chairworks chair's dimensions (the body, both grips) and its `catalog` |
| `sessellift_g8.json` | The Sessellift G8 gondola cabin: the barrel's measured profile, door, ski racks, benches, roof frame and hanger; the G8 runs on the D6's terminals and heads (see Sessellift G8 below) |
| `sessellift_d4.json`, `sessellift_d4_towers.json` | The Sessellift D4 detachable quad: an overlay on `sessellift_d6.json` (its station one bay shorter, at a 4.8 m gauge) and its tower heads, the quad kit's at that gauge (see Sessellift D4 below) |
| `sessellift_stern4.json`, `sessellift_stern3.json`, `sessellift_stern2.json` | The Sessellift Stern, the second Sessellift fixed-grip style: the quad's terminals, and the triple and double as overlays on it at their gauges (see Sessellift Stern below) |
| `fixed_grip.json` | The fixed grip every fixed-grip chair carries (LP22) |
| `glidepath_carpet.json`, `glidepath_carpet2.json` | The Glidepath magic carpet: the single, and the double as an overlay on it (see Glidepath magic carpet below) |
| `budgets.json` | Triangle budgets per LOD and LOD switch distances. The build and the Unity tests both read it |
| `build_lifts.py` | Builds every asset and LOD, bakes AO, sweeps the pivots for clashes, exports one FBX per asset plus the textures, and checks budgets, pivots, sockets and AO tiling |
| `audit_lifts.py` | Game-rule audit before a model review: re-imports each FBX and checks the pivots' places, the nesting LiftImport will build, far trains kept as parts, ranges and AO tiling |
| `assets/*.py` | One module per asset: `drive_terminal`, `return_terminal`, `chair`, `tower` (the line tower kit, see below), `sle_stick_gun` (three lance lengths from one module), `sle_ground_gun`, `monta_drive`, `monta_return`, `chairworks_chair` (two grips from one module) and `terminal_footing` |
| `liftkit/` | The shared kit: `frame` (lift frame to Blender), `prims` (boxes, beams, cylinders, prisms, lathes), `parts` (sheaves, sheave trains, line assemblies, railings, ladders), `heads` (the entry head shared by the drive terminal and the towers), `mesh` (MeshBuilder, per-face data and part tags, flush-face separation), `palette`, `textures` (detail atlas), `ao`, `materials`, `export`, `clash` (the pivots' safe ranges), `pose` (posing for the review photos) |
| `render_review.py` | Review renders: orthographic views with dimensions (`gate1`), LOD lineup (`lods`), shader data (`data`), Cycles photos on snow (`photos`, `terminal_photos`, `tower_photos`; the snow guns' photos, line-up and both heads at one scale come with `photos`), leaned bases (`lean_photos`), posed heads, chair and raised terminals (`pose_photos`), the tower kit in clay (`towers`) |
| `render_surface.py` | The surface lifts' review (`--shots surface_gate1,surface_photos,surface_audit,surface_gate2,surface_heads`): orthographic views, the return's posed rows and a clay line (`surface_gate1`); Cycles photos (`surface_photos`); the holes the game would show where it culls back faces (`surface_audit`, `tbar_audit.json`, no images); Gate 2 photos as the game draws the models: back faces culled, the game's LODs at its camera's distances, snowfall, each model's LODs side by side (`surface_gate2`); the T-bar head beside the fixed-grip chair tower's head, whose lifting frame it carries in miniature (`surface_heads`, with `tower_s4`, `tower_mast`, `tower_base`) |
| `build-lifts.bat` | Double-click: builds everything and opens the photos |

```sh
blender -b --factory-startup --python-exit-code 1 --python tools/assets/lifts/build_lifts.py -- --out tools/assets/lifts/out
# review renders: --render DIR --shots gate1,lods,data,photos   (LIFT_PHOTOS=hero,back renders only those photos)
# diagnostics: --assets drive,chair   --ao off   --detail off   (LIFT_PICK="x,y;x,y" names what the photo camera sees)
# look: --look plain (renders as before T3)   --deep on (midwinter stills)   --variant FILE (a look study, own --out)
#       LIFT_SETS=drive,chair renders only those assets' photos
```

The review renders use the base art style (`look_t3.json`, [art-style-base.md](../../../docs/plans/art-style-base.md)
AS12): clean colours, 4 cm light-catching edges, full snow caps and the game's Bluebird grade on the photos. It
changes renders only, never the exports. The chairs are the one export change (AS13): a `cushions` block in a chair
spec builds one rounded seat pad and one back pad (`liftkit/cushion.py`) with rounder tubes up close.

This needs **Blender 5.2 LTS** (free). `out/` isn't committed. The build takes about 10 s; the photo set takes
about 6 minutes. Then `demo.bat` 22 imports into Unity (`MountainPlanner.Editor.LiftImport.Import`) and builds
the Lift Lab. 23 opens it.

## The lift frame

Every dimension is in the **lift frame**. The origin is the terminal's mast centreline at grade (0.00). **u**
points along the line toward the other terminal (Unity +Z), **v** to the right (Unity +X) and **w** up. The rope
runs at w = 3039 mm, and the line gauge (bullwheel pitch diameter) is 4120 mm.

## What each FBX holds

- `<id>_LOD0..3`: the body (chair: LOD0..2).
- `<id>_<part>_LODn` under the empty `<id>_pivot_<part>`: moving parts (the bullwheel and every sheave, a snow
  gun's hinged lance or gun, the posable trains and the chair's grip and hanger, below), with the origin on the
  real axle or hinge pin.
- `<id>_socket_<name>` empties:
  - terminals: `line`, `rope_{left,right}_{bw,out}`, `chair_load` or `chair_unload`, and `pier_top` (the Monta's
    two piers: `pier_top`, `pier_top_2`);
  - the Sessellift terminal footing: `foundation_base`, `pier_seat`;
  - chair: `grip`, `seat_1..4`, `bar_hinge` (the seats and the bar's hinge ride with the hanger);
  - snow guns: `base` (the origin, at grade), `nozzle`, and the hose couplers (`hose_side`, and `hose_bottom` or
    `hose_rear`).

LiftImport checks every pivot and socket against `out/lifts.json` to 1 mm, and nests the pivots and the riding sockets
as `lifts.json` says (see Posable parts). When an asset's spec has a `catalog`,
`lifts.json` carries its maker and the name the game shows (`LiftRig.Maker`, `LiftRig.CatalogName`).

| Channel | Meaning |
|---|---|
| **UV0** | Detail-atlas coordinates, box-mapped in metres. The atlas tile is in the integer part of x (`tile × 256 + metres + 128`) |
| **UV1 x** | Snow capacity of the face (the shader adds `_SnowLoad` on up-facing surfaces) |
| **UV1 y** | Livery mask: 1 on the drive hood panels and other livery faces, which take the lift's colour (`_LiveryColor`); 2 on accent faces, which take its accent (`_AccentColor`; the carpet's gallery glass, C16) |
| **UV2** | Palette swatch in `lift_palette.png`: albedo, with metallic and smoothness packed in alpha |
| **Vertex colour R** | Baked ambient occlusion (ray-cast, deterministic, floor 0.25; the ground plane only under what stands at its own 0.00: bases and snow guns, not heads, Sessellift terminals or mast sections) |
| **Submesh / slot** | `LiftStructure` (opaque), `LiftGlass` (tinted, 75 % face-on: drive LOD0-1), `LiftChair`; `LiftGlassClear` (45 % face-on, the carpet's gallery panes, owner C17) only on the assets that use it, as a third slot, so every other FBX keeps its two |

`lift_trim.png` is the detail atlas: 4 × 4 tiles of 256 px, one metre each. The tiles are plain, paint,
galvanised, grating, checker plate, concrete formwork, hood panel, rubber and seat vinyl. Its channels are
RG normal, B cavity and A brightness, with 0.5 neutral. Faces pick a tile by palette class
(`textures.CLASS_TILE`) or by `Style.trim`.

## Posable parts (task P3-07)

The game poses the lift's moving parts once, at build, from the rope (the model contract,
`docs/plans/p3-07-model-contract.md`). Shapes are unchanged: only how the faces are grouped and where they pivot.

- **Part tags.** A builder draws as before and tags faces with their pivot (`MeshBuilder.grouped`); `separate_flush`
  runs once on the whole merged LOD, then `MeshBuilder.split` cuts the tagged faces out into parts. Pins, axles and
  tubes are tagged `<part>#pin` (one piece of their part; `#pin` alone is the body's). UV0 is box-mapped in the
  lift frame before a part moves onto its pivot, so the texture stays put. On posable assets a corner shared by two
  pulled faces of one plane moves 2 mm once, not twice.
- **Pivots** in `lifts.json`: `pos`, `axis`, `parent` (a pivot name or null; parents come first), `hinge` (true when
  a part sits off its axle at any LOD), `range` ([min, max] degrees for `Quaternion.AngleAxis(angle, axis)` from the
  rest pose, from `liftkit/clash.py`; wheels get the whole turn) with `rangeBy` (what stops it), and per asset
  `socketParents`. The FBX keeps the empties flat: Blender's FBX export with `bake_space_transform` misplaces a third
  level of nesting, so LiftImport builds the nesting in the prefab (`LiftRig.PivotParents`, `PivotHinged`,
  `PivotRange`).
- **Trains** (per rope side `l`/`r`; numbers count along +u from the same end as the sheaves):

| Asset | Hierarchy |
|---|---|
| `b8`, `d8`, the return's row | `eq_r` (the main pin under the crossarm) → `yoke_r1`, `yoke_r2` → `rocker_r1..4` → sheaves (the return's are `sheave_r2..9`) |
| `s6` | `eq_r` → `yoke_r1` (→ `rocker_r1`, `rocker_r2`) and `link_r1` (the lone rocker's link, on its top pin, its rocker plates rigid with it) → sheaves |
| `s4` | `yoke_r1` (the top pin, no equaliser) → `rocker_r1`, `rocker_r2` → sheaves |
| `c8` | `block_r` (rigid with both triangular frames) → `yoke_sup_r`, `yoke_hold_r` (overlapping the frames: range 0) → `rocker_rs1/2`, `rocker_rh1/2` → `sheave_rs1..4`, `sheave_rh1..4` |
| the drive's row | `beam_r` (the beam's pin through the plate) → `rocker_r1`, `rocker_r2` → `sheave_r2..5` |
| the Monta drive's exit row | `eq_l` (the long carrier, on the pin through its clamp under the front cross tube) → `yoke_l1` (on a hanger block) and `eq_l2` (the link bar, on the other block) → `yoke_l2`, `yoke_l3` → `rocker_l1..6` → `sheave_l1..12`; on the right rope the reference has it end for end: `eq_r` → `yoke_r3` and `eq_r2` → `yoke_r1`, `yoke_r2` |
| Monta T-bar heads, the T-bar drive's rows | `eq_l`, `eq_r` (the end pin) → `rocker_<s>1..` → `sheave_<s>1..` |
| the Monta T-bar return's breakover rows | `eq_<s>` (the end pin through the drop plate) → `yoke_<s>1`, `yoke_<s>2` → `rocker_<s>1..4` → `sheave_<s>1..8` |

  The drive's row equalises a little (owner): stops of ±10° on `beam_r` and ±5° on its rockers (spec
  `drive.entryTrains.pinStops`; the build clamps the clash range to them). Sharing the turn equally up to the row's
  18° limit takes 8.6° and 4.7°, and the rope then comes in from the bullwheel at most 0.81° off level. The return's
  row keeps a level entry at the bullwheel's height (its first sheave held) for exits of about 8.3° to 29.9°.
  The Monta drive's exit rows are the reference's own equaliser tree, with stops of ±10° on the carrier, link bar and
  yokes and ±5° on the rockers (spec `drive.exit.pivots.pinStops`). The reference's rows step 0°, 5° and 10°, so a
  rope leaving at its 10° cut up to 58 mm into the middle sheaves (owner): the build settles each row to that rope
  (`restExitDeg`, the turn shared equally, the first sheave held at the bullwheel's height; `settle_rows`), which moves
  sheaves up to 74 mm, and the game's station-rope arc now runs within 6 mm under every sheave. From that rest
  (`pose.band`) every sheave stays on the rope for exits of 5° to 16° on the left rope and 6° to 16° on the right,
  inside the clash ranges. Its plates are spread across the rope's plane so the parts can turn. Its guide sheaves and
  the return's deflection sheaves stay single fixed wheels (owner, confirmed at P3-09): the return is a fixed row,
  which the game takes as rigid (LT33).
  The Monta T-bar return's breakover rows rest on their station arc with the rope level from the bullwheel onto the
  first sheave and leaving at 12° (`ropeExitDeg`, `rope_<side>_hold`); their yokes let them keep that level entry,
  the first sheave held, for exits of 7° to 22° (`pose.band`, inside the clash ranges).
  Sheaves are their own parts at LOD0 and ride in their rocker at LOD1; at LOD2-3 each side's whole train is one
  part under its top pivot, never the body. The main pin and the lug plates stay in the body.
- **The Sessellift chair:** `grip` (the origin, on the rope) → `hanger`, which turns about the grip's own stack axis
  (the cast arm's axis, reaching across to the rope, 8 mm under it), with no geometry added (owner). The hanger's
  socket rides with the hanger and turns inside the housing, which is turned round that axis, so no gap opens. LOD0-1
  are split; LOD2 stays one body.
- **Piers and footings:** every terminal's piers are really tall (owner): they run to 15 m below the 0.00 level, so a
  raised or lowered terminal still stands on them; `pier_top` marks a pier's top centre, and a terminal with more
  piers numbers the rest `pier_top_2`, ... (the Monta: the drive's left and right piers; the return's strut
  foundation, then its column's, whose top is 0.3 m below grade, P3-09 LT36). `sessellift_fgq4_terminal_footing`
  (kind `terminal_footing`) is the footing, placed by the game at grade under each.
- **Rope:** 1¾ in (`common.ropeDiameter` 44.45), the Monta's too (owner: rope sizes aligned; its sheaves sit 1.2 mm
  further from the rope than with its old 42 mm). The line heads' rows hang from fixed pins, so their sockets move with
  the rope; the terminal rows and the c8 rows sit 4.2 mm further from the rope than with the old 36 mm.
- **Ambient occlusion:** heads and Sessellift terminals are baked without the ground plane; a mast section between
  a cast-only ghost section above and one below, with every ray also cast mirrored, so its top and bottom corners
  agree (the build fails above 0.01). The scene is updated before the bake, so parts are baked where they hang.

## Terminal heads: drive at either end

The player chooses which end of a fixed-grip lift drives (owner, 2026-11-02), so every fixed-grip terminal (the
Sessellift quad, triple and double drive and return, the Monta drives) carries a head for each end, and the game shows
one (`liftkit/swap.py`). The bottom head holds the rope down: it runs level through loading and leaves climbing. The top
head takes it in over a support row, in three sizes for a gentler or sharper summit: 4, 6 and 8 sheaves (`top`, `top6`
flat, `top8` on the breakover arc), the kit rows of the line towers on heavy lug plates (`heads.hung_assembly`). The
Monta's bottom return has one head: the kit 8-sheave hold-down on the station arc.

- **Names:** the head a terminal was built with (its default) keeps plain names; every other head prefixes all its
  pivots and sockets with its key (`bottom_eq_l`, `top6_rope_right_out`, `top8_chair_unload`). Each head's steel is a
  part on a fixed pivot `<key>_head` (range 0, `rangeBy` fixed).
- **`lifts.json` `heads`:** per key its `end`, `default`, `prefix`, `pivots`, `sockets` and `dims` (`sheaves`, `arc`,
  `ropeExitDeg`, the rope's rest angle leaving the row).
- **Budgets:** a LOD's `shown` total is the body with its heaviest head (one head at a time); `heads` lists each.
- **Checks per head:** the clash sweep, the chair's fit, the rope sockets and the ambient occlusion run once per head
  (`swap.view`), and the review renders show each.
- **In Unity:** LiftImport records the heads on `LiftRig.Heads` (default first) and leaves only the default head's
  pivots active; `LiftRig.ShowHead(key)` swaps them and `HeadSocket(name)` finds the shown head's socket by its plain
  name. `LiftRig.Socket` and `Pivot` match by suffix, so a prefixed head never answers for a plain name. The Lift Lab's
  fixed-grip view (M, demo.bat 69f) steps every terminal through its heads with V.

## Line towers (LP11)

The tower kit is modular, so the game can build a tower of any height in 1 m steps:

| Piece | Origin | What it is |
|---|---|---|
| `tower_base` | grade, on the mast centreline | footing 2.5 m below grade, square pier, base plate with anchor nuts and gussets; socket `mast_foot` |
| `tower_mast` | the section's foot | 1 m of the Ø610 mast with its ladder (rungs on a continuous 250 mm pitch); socket `top` |
| `tower_<type>` | the mast top | the head: the drive terminal's entry head (`liftkit.heads`) on a mast cap, with a sheave assembly on each rope; sockets `rope_left`/`rope_right`, `mast_top`, `number_plate` |

**Head types** (`tower.heads`), with the sheave assemblies rebuilt from the owner's reference model
(`parts.line_assembly`, `parts.combo_assembly`): sheaves Ø432 in pairs on rockers, two rockers on a train yoke,
trains on a 163 mm square equaliser, sheaves on an arc.

| Type | Sheaves per rope | Arc |
|---|---|---|
| `s4`, `s6` general support | 4 or 6 | flat (40 m) |
| `b8` breakover | 8 | the reference arc (10.385 m) |
| `d8` hold-down | 8 | the same assembly flipped |
| `c8` combination | 4 hold-down over 4 support, aligned, on triangular plates | flat |

**Connection:** every assembly hangs from below the crossbeam end. Two lug plates under the end carry its pin,
320 mm below the crossbeam, as on the return terminal's integrated tower (itself a hold-down tower). The rope
height at the head therefore depends on the type, and the head records it in its rope sockets. At the return,
the row is levelled at its first sheave (`"level": "first"` on the 13 m `station` arc): the rope runs level
through the loading area and leaves climbing at about 16°, and the sockets `rope_*_hold` and `rope_*_out` mark
where it meets and leaves the row.

**Finish:** towers are galvanised throughout; the number plate is black. In every sheave row the first and last
sheave are red (lightning grounding) and the rest galvanised, on the terminals too (`parts.row_face`). Sheaves
spin only at LOD0 on towers; from LOD1 a head is one mesh.

## SLE snow guns (LP16-LP19)

| Asset | Origin | What it is |
|---|---|---|
| `sle_stick_gun_10`, `_20`, `_30` | grade, on the base mast's axis | a 4 in base mast (1.08 m above grade, 0.45 m below) with a base plate and ears; the lance (10, 20 or 30 ft of pipe on a U-channel) pinned 1.15 m up, held by a stay from a clevis on the mast; the head on the pipe's end: a Y block carrying the fan block, the barrel and the nucleator cap |
| `sle_ground_gun` | grade, under the tripod's pivot | the same head on a black valve body with the hose block, valve paddle, couplers and gauge, on an aluminium tripod (an inverted-U arch, a crossbar, a rear leg, a quadrant disc and T-pin) |

- **Frame:** +Z (u) is the way the gun fires, +Y up. The stick gun's spec is measured in the reference's frame,
  whose zero is its snow line; `grade` sets the asset's origin 845 mm below it, so the mast stands on the ground.
- **Aim:** one hinged moving part, the lance (`pivot_lance`) or the ground gun's gun (`pivot_gun`), tilted about
  X on its pivot; the build doesn't check a hinged part for centring on its axle (`"hinge": true`). The stay rides
  with the lance, so keep its tilt within a few degrees. Turning the whole gun about +Y is the placement's yaw.
- **One head:** both guns carry the ground gun's head dimensions (`make_gun_spec.py` keeps them in one place): a
  fan block with a 100 × 100 mm, 12-nozzle face, a 2 in barrel 305 mm long and a 74 mm cap with an octagonal nose.
- **Lance lengths:** one module builds all three (`MODULES` maps each id to the module and its variant); the head
  rides on the pipe's end, and the channel stops 5 ft short of it.

## CSE Super Lynx fan gun (task 4.33)

| Asset | Origin | What it is |
|---|---|---|
| `cse_super_lynx_head` | on the barrel's axis at the pivot | the barrel head: a gloss-black barrel (taper, lap seam, a constant middle, a bell to a thin lip; no livery band, owner 2026-11-30), the 30-nozzle ring, the domed guard (rim, two cross bars, a bold 10 × 10 grid), the motor, the 7-blade propeller and the fittings (plug, cable, ring tees, feed hoses into the curved valve bank, blue hoses, the seated water valve, rear water hose and coupling, pivot blocks, tilt and lifting lugs) |
| `cse_super_lynx_carriage` | on the ground under the head's pivot | the wheeled carriage with the shared equipment: a galvanised A-frame (a square front cross tube, two members from its ends to an apex under the control box, a single beam to a plug-in tail with a steerable castor on a drawbar), three smooth, big wheels on dished rims (tycoon: 600 × 290 against the photo's 530 × 254), a round front bar, three side-wind jacks in their sleeves, and the two side frames (formed-plate hook, bolted cover plates, pivot plate) that carry the head's pivot |

| `cse_super_lynx_tower` | on the snow at the mast's axis | the platform tower: a round galvanised pipe mast (220) on a round concrete pier that just breaks the snow, a flange and slewing ring at its top, a swivel saddle with one slim round-tube U to the head's pivot at 5.5 m, a grated basket beside the mast (the gun's left, Rev I) with its top rail just under the barrel, round-bar U step loops welded up the pipe's front ending under the deck, the shared equipment low (compressor under its little shroud at 0.8 m, the control box at 1.25 m, the beacon and work light on the U's left arm), and one blue insulated water hose from a fixed cam inlet at 1 m, clipped up the mast's left side to 2 m, behind the mast (Rev I), then hanging free to the barrel, where it carries straight on as the barrel's own hose (`cse_super_lynx_head_tower`) |
| `cse_super_lynx_head_tower` | on the barrel's axis at the pivot | the head's tower version (owner, Gate 2 mark-up 2026-12-01): the head with its rear water hose in the tower's blue hose back under the barrel to a clamp on the flare's lip, and no cam coupling, ferrule or pull rings; built from the head with the edits in the spec's `tower.head` block (`drop`, `replace`, `add`, `hose_end`). Its `hose` socket is that hose's end, where the tower's free hose carries on along `hoseEndDir*`, so the two read as one hose; the carriage keeps `cse_super_lynx_head` |

- **On the tower:** moving parts `swivel` (about W at the slewing ring; the head, `power` and `air_out` ride it; the
  game keeps it inside the stop, `yawMin` to `yawMax` degrees in `dims` (−125 to +25), parked in its middle at `parkYaw`
  (−50; owner, Rev I: toward the basket the hose stops it at +25, so at park the basket sits ahead of the left pivot); its pivot's opt-in `reach` makes the
  clash sweep run to the stop's far end both ways instead of the usual 60), `spring` (as the carriage's, on the
  swivel), `tilt` (the head's power lead: it rides the head's tilt about V at the
  pivot, drawn at tilt 0; nose up is negative in Unity degrees) and `hose`, flagged `"flex": true`: the free water hose,
  drawn at park and the rest tilt (`paths.hose_park`), which the game re-shapes, taut, between `hose_clip` (fixed,
  leaving straight up) and `hose_end` (on `tilt`, at the head's tower version's `hose` socket, leaving along
  `hoseEndDir*`, as that head's own hose ends); its length changes with the pose, so
  it stops nothing in the clash sweep. Its shapes are baked (Gate 3): the spec's `tower.hose_table` holds the taut
  hose at every swivel and tilt on a grid (5° by 5° over the stop and the tilt range, 13 points each), solved
  locally by the same solver as the review renders and checked there at every grid pose and every cell's centre (the
  blend the game draws). The build writes each as a path `hose_s<i>_t<j>`, by grid index from `yawMin` and `tiltMin` (and `hose_park`), smoothed as the
  LOD0 tube is, plus dims `hoseGridSwivel` and `hoseGridTilt`. The equipment parts come placed in the spec's `tower` block (its `units`: the
  compressor and box turned 180°), so the shared library is unchanged and the carriage builds byte-identical.
- **Mounts and equipment:** the head goes on a carriage, its tower version on a tower (build 3), with the same equipment:
  the air compressor lying across under a sloped stainless shield (a fan cowl, a finned motor with its terminal box, a bell housing, a drum of ring fins, the compressor's body, a dark intake cap), a low panel behind, the control box
  (isolator, buttons, e-stop, a blank number plate), the hanger rail, the beacon, the work light and the power
  cable to a red plug. `assets/cse_super_lynx_equipment.py` is a library, not an asset: it draws every part kind of
  the spec's `carriage` block (tube, rhs, box, wheel, plate, quad, loop, cyl, lathe) and builds the equipment into a mount
  at a `Place`. The carriage's frame is the asset's own (x forward, y the gun's right, z up), so nothing flips.
- **Head on the carriage:** the head sits on the carriage's `head` socket and only tilts there, about V (`tiltMin`
  to `tiltMax` degrees in `dims`, `restTilt` at rest); its heading is the placement's yaw. The tilt spring and its rod
  are the carriage's moving part `spring`, drawn to the head's lug at the rest tilt, on a pivot at `tilt_base` (its
  free end at `tilt_top`) flagged `"aim": true`: the game points it at the lug and stretches it as the head tilts, so
  the clash sweep gives it no range (as a plumb part). `power` is the plug's free end; the water goes to the head's
  `hose` socket.
- **In Unity (Gate 3):** `LiftImport` keeps `spin` (`LiftRig.PivotSpins`) and an asset's numeric `dims`
  (`LiftRig.Dim`). `Presentation/Lifts/FanGun.Assemble` puts the head on a placed carriage, joins its renderers to the
  carriage's LODGroup (the gun switches detail together at the carriage's distances), tilts it within the carriage's
  range (`Tilt`, the spring following) and can turn the propeller (`Spin`, unused for now: the Lab's propellers stand
  still, owner 2026-11-30); neither allocates. The Lift Lab shows it on
  Shift+7 (close up, a row at 0 to 30 degrees, the SLE guns for scale) and Shift+8 (60 guns, the benchmark field):
  demo 174. Placing fan guns on the mountain is the placement task's.
- **The tower in Unity (Gate 3):** `FanGun.HeadFor` pairs each mount with its head (the tower always carries the head's
  tower version). On the tower the head goes under the `swivel` pivot (the pivot its `head` socket rides);
  `Swivel`/`Aim` keep the swivel inside `yawMin`..`yawMax` (a positive turn takes the head's rear round through its
  left, as the build counts it), `Tilt` also turns the `tilt` part, and `Presentation/Lifts/FlexHose` re-shapes the free
  hose: the four nearest baked shapes blended point by point, both ends moved onto `hose_clip` and `hose_end`, and every
  vertex of the hose's LOD0 and LOD1 meshes laid at its place along the new centreline and round it (frames carried
  from the clip). It runs only when the aim changes and allocates nothing. `LiftImport` imports a model readable only
  when its asset has a `flex` pivot (the Lab is a player, which can't read a mesh otherwise). The Lift Lab shows the
  tower on Shift+9 (close up at park, a row across the stop, the carriage for scale; `,` `.` swivel, `[` `]` tilt,
  `/` sweeps from park through the stop and tilt) and Shift+0 (60 towers, a benchmark field).
- **Catalog:** `cse_super_lynx.json`'s `catalog` names the gun: maker CSE, "Super Lynx" (the carriage stands for the
  whole gun), "Super Lynx head" (both heads) and "Super Lynx tower".
- **Whole-gun check:** `build_lifts.WHOLES` lists the assets drawn together as one thing. When all of a set build in
  one run, their triangles per LOD, summed, must fit the kind's budget; a run with only one of them skips the check.
- **Carriage spec:** the `carriage` block of `cse_super_lynx.json`, in mm.
- **Spec:** `cse_super_lynx.json`, in mm: u back from the datum (the ring sits at `ring.u`), lat + the gun's right, vert
  + up; clock angles seen from the rear. Fittings are tubes, boxes, prisms and arcs (a curved block on the skin). The asset's U is (pivot.u − u): one axis flips (det −1), so the gun's right stays +V.
- **Kind `fangun`:** the whole gun's budget (7,600 / 1,340 / 120 / 16); the head takes 4,200 / 840 / 80 / 8 (the build fails past
  it) and its mount, the carriage or the tower with the equipment, 3,400 / 500 / 44 / 8 (the same); shadows to 150 m, as the guns stand on towers. The propeller (`pivot_prop`) spins on U (exported as `"spin": true`), centred: each blade's tip
  corners sit on the tip circle 180/(2n)° either side of the blade, so an odd blade count keeps the bounds centred.
- **Hoses:** the drawings route hoses at their real thickness; the game draws them 1.3× (tycoon), so the build pushes
  every hose's centre line out to clear the barrel (`clear_of_barrel`).

## Skogkatt 800 W groomer (task 4.33, build 4)

| Asset | Origin | What it is |
|---|---|---|
| `skogkatt_800` | on the snow at the centreline, under the third road wheel (x forward, y to the machine's right) | the groomer (task 4.33, build 4; budget kind `groomer`, with its winch 32,000 / 6,000 / 900 / 100): hull, cab and engine cover from the measured side and plan lines (`skogkatt_800.json`), two tracks of five road wheels, a toothed rear sprocket and a front idler each (spinning parts), the front blade on its push frame (`skogkatt_blade.py`: `blade_lift`, `blade_level`, `blade_angle`, `blade_tilt`, a folding wing each side) and the rear tiller on its hitch (`skogkatt_tiller.py`: `tiller_lift`, `tiller_roll`, the toothed shaft `tiller_drum`, a folding side finisher each side). The red parts carry the livery mask. Pivots with `limits` have measured stops (no sweep); every ram is a barrel on one pin and a rod on the other, each an `aim` pivot with `aimAt` naming the socket it points at; `dims.bladeLinkage` is the table (lift, level, ram length) that keeps the blade upright as it lifts. Socket `winch`: the turret ring on the deck |
| `skogkatt_800_winch` | the turret ring (the groomer's `winch` socket) | the winch that makes the 800 an 800 W: the red housing turning all the way round (`winch_turret`), the boom with its three cut-outs pitching 0 to 20 degrees (`winch_boom`) and the rope's wheel at its tip (`winch_sheave`, spinning; socket `rope` on its axle). No hook |

- **Kind `groomer`:** the whole machine's budget (32,000 / 6,000 / 900 / 100; switches at 20, 60, 250 and 1,000 m);
  the winch takes 3,000 / 500 / 140 / 24 of it. The game joins the two assets (`Snowcat.Assemble`): the winch seats on
  the body's `winch` socket and its detail levels merge into the body's, so the machine switches as one. The plain 800
  is the body alone.
- **Turning clear:** the winch's ring stands 160 mm above the drawn one on a taller foot (`WINCH_RAISE`), and the
  housing's underside outside the ring is lifted to the cover's top line plus 20 mm (`swing_floor`), so the turret
  turns all the way round without touching the engine cover. The build fails if a drum guard would cut into it.
- **Always red for now:** the red panels carry livery mask 1, so the game paints them (`Snowcat.Red`) and a groomer
  colour choice can come later.
- **Tracks:** the bars take the swatch `track_alu` (worn aluminium, darker than `aluminium`, which read white on
  the snow at night). The grouser bars are the parts `track_r` and `track_l` in the material `LiftTrack` (LOD0 and LOD1; the
  far levels draw a plain band). Every bar vertex stores its rigid move to the next bar's place round the loop: UV3
  `Roll` (the slide along the machine and up, metres) and UV4 `RollTurn` (the turn, radians). The shader's
  `_TRACK_ROLL` path moves each bar by the fraction `_TrackRoll` of that step, so 0 to 1 is one bar's travel and it
  repeats without a jump. `dims` carry `grouserPitch` (mm a bar), `wheelRadius` and `sprocketTeeth` (one tooth a bar).
- **Rams and links:** a part with `aimAt` turns on its pin to point at the socket `<part>_to`, which rides the other
  end's part: a barrel and its rod aim at each other's pins and stay in one line at any pose. The blade's yoke
  (`blade_level`) follows `blade_lift` by the tables `bladeLift` and `bladeLevel` in `lifts.json` (`LiftRig.Tables`).
- **Lenses:** UV1.y marks 5 (a lens that glows at night in its own colour: the lamps, the tail lamps) and 6 (the
  same, flashing: the beacons); the shader reads them beside the livery masks 1 and 2 and the buildings' 3 and 4.
- **Lift Lab:** `demo.bat` 190 (`-mode snowcat`; Shift+1), and the field of 32 (`-mode snowcatfield`; Shift+2).
  For pictures: `-catpose part:degrees,...` (a part's number in `Snowcat.Part`'s order), `-night 1`, `-catdrive n`,
  `-catshow seconds`.

## Monta FG4 (LP20)

| Asset | Origin | What it is |
|---|---|---|
| `monta_fg4_drive` | grade, on the bullwheel's axle | the bottom (loading) station: twin tubular booms, a ribbed rounded hood with a window band over the bullwheel, inclined legs on two piers, the Sessellift sheave trains; the rope leaves climbing over a hold-down row |
| `monta_fg4_return` | grade, on the bullwheel's axle | the top station: an exposed bullwheel on an H-section column and a diagonal strut, with a cross arm and deflection sheaves |

- **Gauge and rope:** the line gauge is the Sessellift's 4,120 mm (owner, P3-09), so the Monta uses the Sessellift
  tower heads. The spec's positions are the reference's, at its 4,895 mm (`common.referenceGauge`); the build scales
  the bullwheel's rim to the line gauge and moves every sheave in with its mounts (`monta_drive.gauge_shift`). Both terminals are lowered to the Sessellift chair's rope height
  (3,039 mm, `common.ropeElevation`), so the lift carries that chair unchanged.
- **Sockets:** as the Sessellift terminals (`line`, `rope_*_bw`, `rope_*_out`, the drive's `rope_*_hold`,
  `pier_top`, and `pier_top_2` for the second pier), but the drive has `chair_load` and the return `chair_unload`: the drive is at the bottom.
- **Spec:** `monta_fg4.json` is generated locally from the reference; its `_adjust` notes list every deliberate
  change (the lowering, the rope line, every pier carried down to 15 m below grade, `common.pierBottom`, with the
  drive's buried footing slabs left to the game's footing).

## Sessellift D4 detachable quad

| Asset | Origin | What it is |
|---|---|---|
| `sessellift_d4_bottom` | grade, on the bullwheel's axle | the D6's drive station one 3,200 mm bay shorter and 400 mm narrower a side, at a 4.8 m gauge, with no roof lifelines; its first tower built in: the D4's `d8` head (inboard yokes) on the kit's mast and base, its rows on a 24 m arc (`terminal.bottom.integratedTower`) |
| `sessellift_d4_top` | grade, on the bullwheel's axle | the D6's return station, cut the same way, with the tension carriage |
| `sessellift_d4_chair` | the grip, on the rope | the Sessellift quad chair's body on the D6's hanger, clamp and top bar, at the D6's drop, on the detachable grip with its jaw on a 1 3/4 in rope |
| `sessellift_d4_tower_{s4,s6,b8,d8,c8}` | the mast top | the quad kit's heads at the 4.8 m gauge (the doubles' and triples' gauge rule); `d8` keeps its inboard yokes only, clear of the detachable grip; on the kit's mast and bases |

- **Sockets:** as the D6's, plus the bottom's `rope_*_hold` (the first sheave of the built-in tower's row, at the
  rope elevation) and climbing `rope_*_out`; `dims.integratedTowerU` and `dims.ropeExitDeg` (8.6 at rest; the rows
  pose for exits of 5-16 degrees).
- **Heights:** the D6's (rope 3,600 mm), so the chair hangs on the D6's hanger unchanged.

## Sessellift G8 gondola (task 4.24)

| Asset | Origin | What it is |
|---|---|---|
| `sessellift_g8_cabin` | the grip, on the rope | an eight-seat cabin (`carrier_cabin`, `assets/g8_cabin.py`): a glazed barrel (glass slot up close, opaque glass from LOD2) with its skirt, roof band, roof and corner pillars in the livery, a two-leaf door with livery frames and ski racks (tipped baskets, standing-off straps) on the outboard side, rounded black bumpers, a guide tube under the inboard side, two benches of four facing each other, a roof frame with a fork, on a square-bar hanger (the D6's path, then a broad elbow and a level arm over the roof) and the Sessellift detachable grip |

- **Line:** the D6's terminals and wide heads unchanged (gauge 5.6 m, rope 3,600 mm); the cabin hangs centred under the
  haul rope, its floor 135 mm over the load level. The cabin passes both stations (LOD0-2) and all six heads, swung 8 degrees either way, with the 50 mm rule.
- **Sockets:** `grip`, and `seat_1..8` on the hanger: seats 1-4 on the bench at -u face +u, 5-8 face -u (`dims.seatFacing`).
- **Materials:** the chairs' `LiftChair` and the hoods' `LiftGlass` (the only carrier with two slots).

## Monta T-bar (surface lifts)

Built from `monta_tbar.json` by `assets/tbar.py` (towers), `tbar_terminal.py` and `tbar_carrier.py`; kinds
`surface_*` in `budgets.json`. Always a bottom drive (no drive-end swap). Gauge 3 m, the loaded track on +X.

| Asset | Kind | Origin | What it is |
|---|---|---|---|
| `monta_tbar_drive` | `surface_terminal` | grade, on the bullwheel's axle | the bottom station: box columns, the wheel under a railed grating deck, the machinery house, hold-down rows; rope 3,400 mm |
| `monta_tbar_return` | `surface_terminal` | grade, on the bullwheel's axle | the top station on its HSS diagonal and prop, tension hidden, breakover rows that pose for the line; rope 4,500 mm at the wheel |
| `monta_tbar_hut` | `surface_hut` | grade | the red operator hut; `door` |
| `monta_tbar_tower_{s4,s6,d4}` | `surface_tower_head` | the mast top, on the leaned axis | level heads: cone sleeve, gusseted crossarm, trains on end pins with catchers, the chair towers' lifting frame in miniature and their catwalk beside the arm |
| `monta_tbar_mast` | `surface_mast` | the section's foot | one 1 m section, built upright: the game tilts it by `dims.leanDeg` (8) toward +X about Z |
| `monta_tbar_base` | `surface_base` | grade, on the pier | footing, pier, leaned stub in the red pad; `mast_foot` along the leaned axis |
| `monta_tbar_springbox` | `surface_carrier` | the grip, on the rope | the recoil box, hinged on its pin; `cord` is the outlet |
| `monta_tbar_bar_t`, `monta_tbar_bar_j` | `surface_carrier` | the eye | the T and J bars; `seat_*` where riders sit |

- **Towers:** stack the base, sections up the leaned axis from `mast_foot`, and the head level on top; the pier stands
  off to -X by `dims.footOffsetPerSection` per section (the Lift Lab's T-bar mode, U, does this).
- **Sockets:** terminals `line`, `rope_*_bw`, `rope_*_out` (the return's also `rope_*_hold`, its `out` below it, and
  `wire`), `carrier_load` / `carrier_unload`; heads `rope_left/right`, `wire_left/right`, `number_plate`, `mast_top`.
- **Rope heights** are each terminal's own (`dims.rope`), not a line-wide `ropeElevation`.

## Sessellift Stern (second fixed-grip style)

| Asset | Origin | What it is |
|---|---|---|
| `sessellift_stern{4,3,2}_drive` | grade, on the bullwheel's axle | the bottom drive and tension station: a 508 pipe portal at the line end, a pipe frame per side back to a tapered column, the hood with flat glazed ends, the catwalk and door at the line end; its one head is `bottom` (8-sheave hold-down rows on a fixed mount) |
| `sessellift_stern{4,3,2}_return` | grade, on the bullwheel's axle | the fixed top return: a column and boom to the wheel's pedestal, a railed walkway, guide sheaves and a box girder to the crossbeam; head `top` (4-sheave support trains), with `top6` and `top8` |

- **Bottom drive only:** each terminal carries only its own end's head, so the game offers no drive-end swap for
  this style. Modules `assets/stern_drive.py`, `stern_return.py` and `stern_heads.py` (spec items may carry `from`,
  the first LOD drawn, and an `eye` slot cut at LOD0).
- **Gauges:** the quad's 4,120, the triple's 3,658, the double's 3,353, rope 3,039 above grade; the hood, column,
  boom and decks keep the quad's size, the arms, crossbeams, portals, rows and wheel plates follow the gauge.
- **Chairs:** the FGQ-4 family's (the Sessellift quad, triple and double chairs, and the Chairworks fixed chairs).

## Glidepath magic carpet (surface lifts)

Built from `glidepath_carpet.json` (the single, one 750 mm belt) and `glidepath_carpet2.json` (the double: two belts at
a 1,450 mm gauge with a walking deck between them) by `assets/carpet.py` (the line modules, gallery, post and hut) and
`assets/carpet_station.py`; fit checks in `carpet_fit.py`, review renders in `render_carpet.py`. Kinds `carpet_segment`,
`carpet_gallery`, `carpet_station` and `surface_hut` in `budgets.json`. A carpet drives at the top and tensions at the
bottom (C4). Ids are `glidepath_carpet_*` (single) and `glidepath_carpet2_*` (double); the post and the hut are shared.

| Asset | Kind | Origin | What it is |
|---|---|---|---|
| `*_segment`, `*_segment_1m` | `carpet_segment` | grade, under the belt's centre at the back joint | a 2 m (6' 6¾") belt module or the 1 m filler: the belt (its own part `belt`), wear strips, the cover bar with the livery line, ribbed decks, skirts, joint covers lapping the next module, screw feet (parts `feet_back`, `feet_front`) |
| `*_rail` | `carpet_segment` | as the module | optional side rails for one 2 m module; their top and knee rails run through to the next module under a sleeve coupler |
| `*_gallery`, `*_gallery_exit` | `carpet_gallery` | as the module | a 2 m gallery bay: an arch over the back joint and clear glass to the next arch (the exit bay has a door each side) |
| `*_portal` | `carpet_gallery` | grade, on the plane where the gallery starts | the dark steel portal at a gallery's end, standing on its -u side; turn it round at the far end |
| `*_bottom` | `carpet_station` | grade, under the deflection roller's axis | the tension station; u toward the line (uphill) |
| `*_top` | `carpet_station` | grade, under the drum's axis | the drive station; u toward the line, so it stands turned round at the top |
| `glidepath_carpet_post` | `surface_hut` | grade, at the post | the control post; its buttons face -u |
| `glidepath_carpet_hut` | `surface_hut` | grade, at the floor's centre | the operator hut on skids; `door` on -u |

- **Sockets** (lift frame, mm): modules, rails and bays `back` (0, 0, 350) and `front` (length, 0, 350), at the belt top
  on the centre line, the joints the game hinges about; modules also `foot_back`, `foot_front` at grade. Stations
  `belt_out` (bottom) or `belt_in` (top) at (1,800, 0, 350), where the first or last module's socket goes;
  `rider_load` / `rider_unload` (the double's `_l`, `_r`) on the plate; `post`, on the approach at the plate top
  (372). The portal's `gallery` (0, 0, 350); the post's `panel`; the hut's `door`.
- **Pivots:** `belt` on the modules and stations (fixed: the game scrolls the belt's UV0, which runs in metres along
  u, at 160 fpm, C11); `feet_back`, `feet_front` on the modules (stretched to the ground, 100-300 mm; more is cut and
  fill).
- **Chaining** (the Lift Lab's carpet mode, Y, does this on level ground): the bottom station; each module on the last
  socket by its `back`; the top station turned round by its `belt_in` on the last module's `front`; a bay or rails on a
  module at the module's own place; a portal at the first bay's `back` and one turned round at the last bay's `front`;
  the posts at the stations' `post` sockets (the top's turned with it).
- **The earth at each end** is the game's: each station's `dims.approach` (owner C13) gives the pad it grades level
  with the plate top, the top's run-off first, then the ease down to natural ground and the margin each side.
- **Glass:** the gallery panes are on `LiftGlassClear` and marked for the accent (UV1 y = 2), so each lift's accent tints
  them (`LiftMaterials` copies every glass material per accent). Nothing else uses the clear glass.

## Chairworks quad chair and the fixed grip (LP21-LP23)

| Asset | Origin | What it is |
|---|---|---|
| `chairworks_chair_detach` | the grip, on the rope | the body with the detachable grip, part by part: the jaw block, the carriage (arched top plate, webs, axle bar) and running wheels, two coil springs, the lever, the arm and the roller; the hanger narrows into the arm through a reducer |
| `chairworks_chair_fixed` | the grip, on the rope | the same body with the fixed grip (LP22); no safety bar for now (LP23) |

- **The body:** the hanger's dogleg into a clamp on the top bar; two inboard side frames of bent tube (300 mm
  knees, 120 mm corners, `prims.fillet`); a looped seat frame; a bench tilted up to the front and a low backrest.
  Tubes as the Sessellift chair's: hanger Ø80, frame Ø60, seat rails Ø52.
- **The fixed grip** (`fixed_grip.json`, `parts.fixed_grip`): one design for every fixed-grip chair, the
  Sessellift chair included. The hanger flows out of the grip's cast housing through a socket that shares the
  tube's first ring (`tube_path` returns its rings), so a chair builds its hanger before its grip.
- **Sockets:** `grip` (the origin) and `seat_1..4`.

## Budgets (enforced)

The build exits non-zero if an LOD is over budget, if totals don't decrease, if a wheel is off its axle,
if a rope socket is off the rope, or if a mast section's AO doesn't tile.

| Asset | LOD0 | LOD1 | LOD2 | LOD3 |
|---|---|---|---|---|
| Terminal budget | 24,000 | 10,000 | 2,500 | 500 |
| Drive terminal | 13,902 | 6,782 | 1,776 | 242 |
| Return terminal | 19,852 | 7,016 | 1,824 | 304 |
| Terminal footing (budget 12, one level) | 10 | - | - | - |
| Monta drive terminal | 20,404 | 9,628 | 2,084 | 360 |
| Monta return terminal | 3,640 | 1,824 | 948 | 244 |
| Chair budget | 1,600 | 250 | 60 | - |
| Sessellift quad chair | 984 | 246 | 60 | - |
| Chairworks chair, detachable grip | 1,596 | 248 | 56 | - |
| Chairworks chair, fixed grip | 752 | 186 | 56 | - |
| Tower head budget | 16,000 | 5,000 | 1,000 | 200 |
| Head `s4` | 7,512 | 2,384 | 484 | 96 |
| Head `s6` | 10,720 | 3,248 | 620 | 96 |
| Heads `b8`, `d8` | 13,848 | 4,064 | 732 | 96 |
| Head `c8` | 13,792 | 4,008 | 732 | 120 |
| Mast section budget | 150 | 100 | 50 | 16 |
| Mast section | 144 | 88 | 40 | 12 |
| Tower base budget | 400 | 300 | 60 | 40 |
| Tower base | 314 | 278 | 58 | 36 |
| Leaned bases (`l025`-`l150`) | 308 | 272 | 56 | 34 |
| Snow gun budget | 600 | 160 | 40 | 12 |
| Stick gun (10, 20 or 30 ft) | 598 | 154 | 38 | 8 |
| Ground gun | 534 | 156 | 30 | 12 |
| Carpet module budget (`carpet_segment`, hard switch) | 900 | 350 | 80 | 16 |
| Belt module, single / double (2 m or 1 m) | 268 / 370 | 152 / 222 | 32 / 52 | 10 / 14 |
| Side rails | 280 | 200 | 64 | 16 |
| Gallery budget (`carpet_gallery`, hard switch) | 700 | 350 | 80 | 32 |
| Gallery bay, single / double | 460 / 372 | 284 / 240 | 64 / 56 | 30 |
| Exit bay, single / double | 580 / 452 | 324 / 272 | 64 / 56 | 30 |
| Portal, single / double | 228 / 196 | 140 / 120 | 80 / 72 | 24 / 20 |
| Carpet station budget (`carpet_station`) | 10,000 | 4,000 | 1,000 | 200 |
| Top station, single / double | 650 / 984 | 368 / 520 | 128 / 172 | 54 / 68 |
| Bottom station, single / double | 468 / 712 | 250 / 378 | 102 / 146 | 44 / 58 |
| Hut budget (`surface_hut`) | 800 | 300 | 80 | 20 |
| Carpet control post | 196 | 78 | 42 | 10 |
| Glidepath hut | 174 | 100 | 52 | 20 |

## Modelling rules learned in the pilot

- **Orient faces explicitly.** `MeshBuilder.face` takes an outward direction; prisms and lathes use the
  outline's winding (shoelace sign), because a centroid test fails on concave outlines. An open lathe profile (one
  surface, not a section) still falls back on the centroid test: give a concave one `side=` (the T-bar's dished
  sheaves faced inward without it, invisible in Cycles, see-through in the game).
- **Check what the game culls.** Unity draws front faces only; Cycles draws both, so a hole or an inward face never
  shows in the review photos. `--shots surface_audit` casts rays at every LOD (and the towers as stacked) and lists
  the parts where a ray first meets a back face; `materials.cull_backfaces` makes a photo cull as the game does.
- **Flush parts are fine.** Parts are overlapping solids, so where two meet flush, two faces share a plane.
  `MeshBuilder.separate_flush` pulls the smaller face 2 mm into its own part (repeated until stable). Without
  it, those faces z-fight in Unity and render black in Cycles.
- **AO samples start inside the face** (inset toward its centre and lifted 1 cm). Corner samples that start
  inside a neighbouring part read as fully occluded.
- **Unity's linear colour space:** palette and livery colours are sRGB and converted like Unity does. A shader
  texture default must be `linearGrey`, not `grey`, which samples 0.21.
- **Review in photos, not just drawings.** The Cycles photo set (`--shots photos`) catches what orthographic
  views hide: colours, occlusion, glass and flush-face artefacts.
- **Check the glass in Unity, not only in the photos.** For two weeks `LiftStructure.shader`'s glass variant didn't
  compile: its `_ALPHAPREMULTIPLY_ON` define had no value, and URP tests it with `#if`. Unity then drew every pane
  with the opaque variant, solid and near black, while the Cycles photos showed clear glass. Only the build log
  said so. `LiftMaterialsTests.TheGlassVariantsCompile` now catches it. In the Lift Lab, `-glass a` sets every glass
  to one face-on opacity, and `-focus id` (with `-view`) frames one terminal, to compare glass settings by eye.

## Adding a lift

Copy `sessellift_fgq4.json` and an asset module, change the dimensions, and add the ids to `MODULES` in
`build_lifts.py` (and to `ALL`, to build them by default). A new spec names its maker and each asset in a
`catalog` section. Maker names are code names (Sessellift, Monta, Chairworks, SLE); never use a real maker, resort
or drawing name in this folder.
