# Format fixtures (task 08, T11)

Saved files from each frozen format version. The rules are in
[0.3 §5](../../docs/plans/phase0-0.3-technical-architecture.md#5-package-cache-and-library-t5-t11), and the tests are
`FormatFreezeTests` in `Assets/MountainPlanner/Tests/Core`.

- **`v1-library/`** is a Phase 1 data folder, laid out as the game keeps `%LOCALAPPDATA%\SkiAreaDesignChallenge`:
  - It has no `library.json`, because Phase 1 wrote none. A folder without one is layout v1.
  - `recent.json`, the recently opened list (v1).
  - Under `Resorts/`, two real Phase 1 package manifests (format 1), with no grids:
    - Jackson Hole 2 km, the committed test terrain;
    - Crystal Mountain 5 km, on 3DEP fallback terrain (10 m, 3 m and 1 m). Its folder name differs from its package
      id, as it does after `acquire refresh-osm`.
  - `Resorts/5792676e513f5302/view.json`, a view state (v1).
  - `Downloads/sugarloaf-21248405/download.json`, a paused download (v1).

- **`v2-view/view.json`** is a view state as task P2-04 saves it (v2): the Jackson Hole view above, renamed
  "Teton Village" in Manage Areas. v2 added `Name`, the player's own name for the area; a v1 file migrates with an
  empty one, so the area keeps the name it was downloaded with.

- **`v1-save/Saves/5792676e513f5302/save-001/`** is a save (task P3-04, format "save" v1) of the Jackson Hole area:
  `save.json` (the P3-03 scripted design plus a planned trail) and three terrain edit tiles under `tiles/` (graded and
  cleared, graded only, cleared only), each named by its SHA-256.
  `SaveFileTests` checks that it reads unchanged and that today's writer reproduces it byte for byte. Git keeps these
  bytes exactly (`-text` in `.gitattributes`).

- **`v3-save/Saves/5792676e513f5302/save-001/`** is the same save in format v3 (task P3-09, LT44): every tower carries
  its `Kind`, and the lift with towers has one of each kind the player can choose (hold-down, support, combination).
  v1 and v2 saves migrate with every tower `auto`.

- **`v4-save/Saves/5792676e513f5302/save-001/`** is the same save in format v4 (task P3-15, TB-14): the design (shape 4)
  gains `Strokes`, one confirmed terrain brush stroke of each kind (raise, lower, flatten, smooth, slope), with their
  dabs delta-coded. v1, v2 and v3 saves migrate with no strokes. `SaveFileTests` checks that the writer reproduces it
  byte for byte, and that every older fixture opens through v3 → v4 unchanged.

- **`v5-save/Saves/5792676e513f5302/save-001/`** is the same save in format v5 (task P3-10, NW-15): the design (shape 5)
  gains `Areas`, the names the player gave Areas, each with the lift ends it held; here one, "Teton Village". v1 to v4
  saves migrate with no Areas named. `SaveFileTests` checks that the writer reproduces it byte for byte, and that every
  older fixture opens through v4 → v5 unchanged.

**`demo/`** holds files from a future version (format 99), for `demo.bat` 44 and 45. Each has only what the refusal
reads: a version number, and a name for the greyed library row.

- **`v6-save/Saves/5792676e513f5302/save-001/`** is the same save in format v6 (task P3-10, owner NT24): the design
  (shape 6) gains `TrailLines`, the trails made of two or more sections. Here "Lower Run 1" is taken back into Run 1 and
  cut once more, so Run 1 is three sections with a shared cut node. v1 to v5 saves migrate with none: every trail is one
  section, as it was. `SaveFileTests` checks that the writer reproduces it byte for byte, and that every older fixture
  opens through v5 → v6 unchanged.

- **`v7-save/Saves/5792676e513f5302/save-001/`** is the same save in format v7 (task P3-10, owner NT43–NT46): a shaped
  trail holds spans of runs between nodes, each end by its anchor (head, tail, a run landing, a crossing, a lift
  station, a cut) and its place along the run, and the design gains `Cuts`. Here the v6 trail's sections are whole-run
  spans, and a second trail, "Teton Ridge", ends at every kind of anchor, with one cut point. v1 to v6 saves migrate with
  no cut points and a v6 trail's sections as whole runs.

- **`v8-save/Saves/5792676e513f5302/save-001/`** is the same save in format v8 (task P3-10, sections finding 7): a
  trail keeps its clearing's `Outline` (rings of points, the 250 mm cells inside them by the even-odd rule) instead of
  the `Parts` it was painted with. Here Run 2 is repainted round an unpainted island, so one clearing has a hole. v1 to
  v7 saves migrate by rasterising each trail's strokes once; `SaveFileTests` pins the converted v7 fixture's hash, and a
  game opening an older save grades its built trails once more.

- **`v9-save/Saves/5792676e513f5302/save-001/`** is the same save in format v9 (task P3-15 round 4, owner BR22): the
  design (shape 9) gives each terrain stroke its clearing depth (TB-10 v2, `ClearMm`): the v8 fixture's five strokes clear
  at 1 ft (305), and a sixth, painted with Clear trees off, clears nothing (0). v1 to v8 saves migrate with every stroke at
  305, so they replay with the trees they had. `SaveFileTests` checks that the writer reproduces it byte for byte.

- **`v10-save/Saves/5792676e513f5302/save-001/`** is the same save in format v10 (lift overhaul B2, owner LD9): each lift
  keeps its `Drive` end, `"top"` or `"bottom"` (design shape 10). Here the first Sessellift FGQ-4 drives at the bottom,
  the second lift is a Monta FG4 driven at the top, and a Sessellift Stern Q-4 (`sessellift-stern4`, a catalog id new in
  v10, bottom drive only) is added. v1 to v9 saves migrate with each lift at its type's own end: the Sessellift's top, the
  Monta's bottom. `SaveFileTests` checks that the writer reproduces it byte for byte.

- **`v11-save/Saves/5792676e513f5302/save-001/`** is the same save in format v11 (task 4.21, TD-07): each trail and
  each shaped trail keeps its `Posted` rating, `"green"`, `"blue"`, `"black"`, `"double-black"` or `null` (design shape
  11). Here the shaped Run 1 is posted blue, Teton Ridge black, Run 2's own trail green and the first Run 1 piece
  double-black; the plan "Planned glade" stays null. v1 to v10 saves migrate with every one null; the game posts an
  older save's built trails once when it opens. `SaveFileTests` checks that the writer reproduces it byte for byte.

- **`v12-save/Saves/5792676e513f5302/save-001/`** is the same save in format v12 (task 4.03, owner 2026-11-08: LO-07 v2,
  LO-09, SI-12 v2). The design (shape 12) keeps the resort's `Hours` (`OpenSecond`, `LastChairSecond`, `StopSecond`; here
  9:00, 3:45 and 4:00), and each lift its `Schedule` (`"daily"` or `"peak-days"`) and its own `Hours` (or null to follow the
  resort's); here the Stern Chair runs on peak days, 9:30 to 3:15. The save gains a top-level `"Sim"`, the simulation
  sidecar's `{ SidecarVersion, Sha256 }`, null here (no simulation is saved before task 4.03's PR B). v1 to v11 saves migrate
  with the old hours (8:30, 4:15, 4:30), every lift daily, and `"Sim"` null. `SaveFileTests` checks that the writer
  reproduces it byte for byte.

- **`v13-save/Saves/5792676e513f5302/save-001/`** is the same save in format v13 (task 4.11 PR B, owner 2026-11-08): each
  lift wears a `Plate`, one to three letters or digits shown beside its name (design shape 13). Here the lifts are
  given `"1"`, `"A"` and `"12"`. Plates are optional (owner 2026-11-08): `""` is no plate, a new lift has none, and v1 to
  v12 saves migrate with none.
  `SaveFileTests` checks that it still reads unchanged.

- **`v14-save/Saves/5792676e513f5302/save-001/`** is the same save in format v14 (task 4.14, PD-08, WS-01, WS-09,
  WS-10, LK-10): the design (shape 14) gains `Ponds` (a shoreline `Ring`, `FullPoolMm`, `ExcavationMm`, `SpringGpm`,
  `Fill` `"natural"` or `"pumped"` and `StartsEmpty`), `Dams` (`BankA`, `BankB`, `FullPoolMm`, the `Water` side
  `"left"` or `"right"` of A→B, the `Spillway` bank `"first"` or `"far"`, the OSM `StreamWay` and `StartsEmpty`),
  `Lakes` (`Lake`, the player's `Name`, "" for OSM's, `DepthTenthsFt`, 0 for LK-02's estimate, and `Source`) and
  `Streams` (the OSM `Way`, the player's `Name` and `WidthCm`, 0 for OSM's; every dam on the stream reads it). Here one
  of each, every field set. v1 to v13 saves migrate with none. `SaveFileTests` checks that it still reads unchanged.

- **`v15-save/Saves/5792676e513f5302/save-001/`** is the same save in format v15 (task 4.15, HY-01): the design (shape 15)
  gains `Snowmaking`: `Nodes` (`Kind` `"intake"`, `"junction"`, `"hydrant"`, `"pump"`, `"outlet"` or `"house"`, the `Label`
  number, the water `Source`, the `Host` pipe a tap sits on, the pump's `Forward` direction and its `Hp`,
  `EfficiencyPermille`, `BoostPsi` and `PumpOn`, and the `House` a house node belongs to), `Pipes` (`Name`, `DiameterIn`,
  the `Route`, the `From` and `To` nodes and a valve at each end, `FromClosed` and `ToClosed`), `PumpHouses` (`Centre`,
  `BearingCentideg`, `LengthMm`, `WidthMm`, `Source`, `CompressorCfm` and `Foundation` `"flatten"` or `"slab"`) and `Guns`
  (`Model` `"stick10"`, `"stick20"`, `"stick30"` or `"ground"`, `At`, the `Hydrant`, `AimCentideg` and `Override` `"auto"`,
  `"on"` or `"off"`). Here a pump house on the pond, a main with a closed far valve and a hydrant run, a booster facing
  back, an intake on the lake, an outlet into the pond and one gun of each model. v1 to v14 saves migrate with none.
  `SaveFileTests` checks that it still reads unchanged.

- **`v16-save/Saves/5792676e513f5302/save-001/`** is the same save in format v16 (task 4.07 B1 part 2c, SN-20 v4): the
  design (shape 16) gains a `Switch` on every trail and shaped trail, `"auto"`, `"open"` or `"closed"`, after its
  `Posted`. Here one run is `"closed"` and one shaped trail `"open"`; the rest stay `"auto"`. v1 to v15 saves migrate with
  every trail on `"auto"`. `SaveFileTests` checks that the writer reproduces it byte for byte.

- **`v17-save/Saves/5792676e513f5302/save-001/`** is the same save in format v17 (task 4.25 PR A, SN-22 v4, GO-01): the
  design (shape 17) gains a `Groom` (`"default"`, `"autopilot"`, `"every-night"`, `"unless-snowing"`,
  `"when-ordered"` or `"never"`) and a `GroomPriority` (`"high"`, `"normal"` or `"low"`) on every trail and shaped
  trail after its `Switch`, and a `Grooming` block: `Groomers` (`Number`, `Model` `"400"`, `"400w"`, `"800"` or
  `"800w"`, `Drive` `"diesel"`, `"hybrid"` or `"electric"`, `WideTiller`) and `Crews` (`Swing`, `Night`, `Day`; -1
  is Autopilot). Here a diesel 400 and a hybrid 800 W with the wider tiller, two night crews pinned, one run on Never with
  High priority, one shaped trail on When ordered. v1 to v16 saves migrate with every trail on `"default"` and a free diesel
  400 fleet of ⌈built run acres ÷ 87.5⌉. `SaveFileTests` checks that the writer reproduces it byte for byte.

- **`v19-save/Saves/5792676e513f5302/save-001/`** is the same save in format v19 (task 4.32, BP-01): the v18 save
  (each trail's `Mowing`, here one run and one shaped trail `"every-autumn"`) plus a `Buildings` list after `Grooming`:
  each placed building's `Id`, `Kind` (`"garage"` or `"patrol-hut"`), `Name`, `Centre` and `BearingCentideg`. Here a
  groomer garage and a ski patrol hut turned 37.5°. v1 to v18 saves migrate with no buildings. `SaveFileTests` checks that
  the writer reproduces it byte for byte. (No v18-save entry was written; v18 is the v17 save plus `Mowing`.)

- **`v20-save/Saves/5792676e513f5302/save-001/`** is the same save in format v20 (task 4.16: HY-11 and SM-02 v4): the v19
  save with each snowmaking pipe's `FromSide` and `ToSide` (`"discharge"` or `"inlet"`) and each trail's and shaped
  trail's `MakeSnow` (`"on"` or `"off"`), `SnowPriority` (1 to 5) and `SnowTargetIn` (12, 18, 24, 36 or 48) after its
  `Mowing`. Here one run makes no snow and one shaped trail runs at priority 1 to 36 in. v1 to v19 saves migrate with every
  pipe end on its house's discharge, every trail on (priority 3, 24 in), and a pump house over the floor cap trimmed.
  `SaveFileTests` checks that the writer reproduces it byte for byte.

- **`v21-save/Saves/5792676e513f5302/save-001/`** is the same save in format v21 (BB36: built ground is permanent once the
  player saves): the v20 save as an autosave, with `Settled` after `Edits` and then `SettledLanes`. `Settled` is the ground
  taking work away leaves, as `{ "TileMetres", "Tiles" }`, or null when it's the same as `Edits` (every save the player
  makes). Only an autosave made after work since the last save has one of its own. Here it's one graded tile. `SettledLanes`
  is the lift chair lanes whose trees stay cut: each lane's `Bottom` and `Top` (site-centred mm) and `HalfMm`, or null for
  every built lift's. Here it's the built lifts' lanes plus one from a lift since removed. v1 to v20 saves migrate with both
  null, so an older save's ground and lifts' lanes are settled when it opens. `SaveFileTests` checks that the writer
  reproduces it byte for byte.

- **`v3-package/`** is a package manifest in format v3 (task 4.14, WS-08, LK-10): the `v2-package` manifest plus a
  `Water` entry and its `water.json`: `streams`, the OSM stream lines (way, class, name, width and whether OSM gave it,
  Albers points), and `names`, each named OSM water area with a point inside it (which names the lake under it). The
  entry is outside the package id, so the id equals v2's: adding water moves no area and no save. A v2 package
  migrates with none (the rasterised streams only, no names). `StreamsTests` checks that it reads back and keeps the id.

- **`v1-sim/golden.sim`** is a simulation sidecar (task 4.03 PR B, SI-12 v2, `SimSidecar` v1): the golden script's world
  at 10:00 on Day 4 of its first season, with a 150 × 90 cell snow field, as a save keeps it under `sim/<sha256>.sim`.
  Its header carries the replay header (SI-22: the Pacing hash, the resort seed, the design's revision hash, the start
  year and the tick), and its last eight bytes the state hash the reader must reach. `SimSaveTests` checks that the
  writer reproduces it byte for byte and that it reads back. A change to the sidecar bumps `SimSidecar.Version` and
  adds a `v2-sim` fixture; a change to `Pacing`'s defaults moves the header's hash, so the fixture is made again only
  with that change approved.

- **`v2-sim/golden.sim`** is the same world in `SimSidecar` v2 (task 4.11, lift operations): v1's fields, then the
  lift-operations block (each lift's top-station gust, its line with its join ticks, hidden riders, carrier riders, hold and feeder state,
  today's lift ledger, the way down and the trails an open lift reaches). Here the first lift has a line and a feeder and
  the second is on a wind hold. `SimSaveTests` checks that the writer reproduces it byte for byte; `v1-sim` still opens
  (no block: lines and chairs empty, the ledger zero, holds as saved) and plays on. Pacing v2 (the hold gusts, the line
  size) moved the header's hash, so v1's header no longer matches today's Pacing, which v1 tolerates as any older save.
  Made again once, with the owner's OK (2026-11-08, PR B of task 4.11): LO-11 v2's calm ten minutes (Pacing
  `HoldResumeFaceMinutes` 10, `HoldRecheckFaceMinutes` 5) moved the header's Pacing hash and the held lift's state.

- **`v5-sim/golden.sim`** is the golden world in `SimSidecar` v5 (task 4.05 PR B1, the weather): v4's fields, then
  the weather block (the rows the world plays and the rows waiting for October 1, each with its generic flag, base and
  summit and content hash; then the seed, label year and hour the generator reached). Here the Jackson Hole rows play,
  a lift's gust is held at 60 mph and the eastern rows wait for October 1. `SimSaveTests` checks that the writer
  reproduces it apart from the header's replay fields and the hash; `v4-sim` still opens and starts its weather from
  October 1. Pacing v5 moved the header's hash.

- **`v7-sim/golden.sim`** is a world in `SimSidecar` v7 (task 4.09 PR A, the lakes): v6's fields, then the lake block
  (the body table's hash, then per body its kind, id, centroid and radius for matching, the Frozen flag, the lag, the
  ice as h², the snow's water, the remainders, the ledger counters and the ice-on and ice-out days). The golden design
  under Jackson Hole weather with the four `LakeTests.FourBodies` bodies, a week into December. `SimSaveTests` checks
  the writer reproduces it; `v6-sim` still opens and its bodies start as open water when the table arrives.

- **`v8-sim/golden.sim`** is the same world in `SimSidecar` v8 (task 4.07 PR A1): v7's fields, with each weather block's
  rows in rows format 2 (WX-26 v2's `DewDiurnal`, the dew depression by hour, per third of a month). `SimSaveTests`
  checks the writer reproduces it; `v7-sim` still opens, its rows read as format 1 (κ = 0) and hash as they did, and
  it saves as v8.

- **`v9-sim/golden.sim`** is a world in `SimSidecar` v9 (task 4.07 PR A2, the live snow): v8's fields, with the snow
  block led by its mode (0 none, 1 set depths, 2 live). A live block holds the landing tick and the hour, today's and
  the last day's ledgers, the landed tile hashes, and, with an hour in flight, its ledger, its water and the next tile
  hashes; then the field, tile by tile (`SnowCodec`: a bare tile is one byte, a snowy one its twelve planes as
  differences in short numbers). A 64 × 64 live mountain under Jackson Hole's rows, into December's cover, saved with
  an hour in flight. `SimSaveTests` checks a round trip gives back its bytes (all but the header's Pacing hash and
  version and the closing state hash) and that it lands its hour as the world that saved it would have; `v8-sim`
  still opens with its set depths and saves as v9. Since the save split (same PR) the worker only copies the field and
  the save's task encodes it; the bytes are the same.

- **`v10-sim/golden.sim`** is a world in `SimSidecar` v10 (task 4.14 PR B, the water): v9's fields, then the water
  block: per source (id order) its id, kind, the water it holds (milligallons), its test draw, its alert days and its
  season ledger, then the resort's ledger. A pond, a reservoir on its stream and a lake as sources, into December with
  test draws on two. `SimSaveTests` checks it still opens and saves as the newest version; `v9-sim`'s sources start full.

- **`v11-sim/golden.sim`** is the ride-down resort in `SimSidecar` v11 (task 4.24 PR B): v10's fields, then the
  ride-down block: per lift, the top line's and the down riders' chain ends and counts and today's rides down; a
  skier's state may be 8 (in line at the top) or 9 (riding down). At 11:00 on its first day, the gondola's top line
  standing and cabins on the way down. `SimSaveTests` checks it still opens and saves as the newest version.

- **`v12-sim/golden.sim`** is a world in `SimSidecar` v12 (task 4.07 B1 part 2c, the trail snow): v11's fields, then
  the trail snow block: the day's trail counters and the fold remainder; with the trails' board live, the late season,
  the readouts, the board per trail of the design's network (by id: open, label, walk, cover, rating), the guests'
  snow table with the network's shape hash, the layout's hash, fine size and grid with each layout trail's label, walk,
  cover, rating and main surface, then the fine cells (`FineSnowCodec`: the blocks' 8 m cells, then per block ten
  planes, each all zero, one value, runs or cell by cell, and a check). One double's green on a 128 × 128 live
  mountain, groomed nightly over three days of the golden weather, the late season set, saved halfway through an hour.
  `SimSaveTests` checks a round trip before the layout arrives gives back its bytes (all but the header's Pacing hash
  and the closing state hash) and that every block adds up when it does; `v11-sim` still opens and its trail snow
  seeds from the 8 m snow.

- **`v13-sim/golden.sim`** is a world in `SimSidecar` v13 (task 4.25 PR A, GO-11): v12's fields, then the grooming
  block, written only by a world that was ever given a fleet: the fleet and crew pins as the worker has them, each
  layout trail's setting, priority, order tonight, carried share and powder nights, tonight's shifts, crews, tasks and
  pieces with their shares, the blocks groomed so far (8 m cells, ascending), the season's minutes per groomer, last
  night's rows and the warnings. The one double's green with two 800 W groomers, saved in the middle of a night shift.
  `SimSaveTests` checks a round trip gives back its bytes (all but the header's Pacing hash and the closing state hash)
  and that `v12-sim` still opens.

- **`v14-sim/golden.sim`** is a world in `SimSidecar` v14 (task 4.25 PR B, GO-15, GO-16): v13's bytes, holding more. A
  piece with task -1 is a groomer's drive over the trails (its share packs the network nodes from and to, each + 1), a
  trail's carried share is negative when its groomer started at the foot, and a last-night row may be NoRoute. The same
  world as `v13-sim`, now with its drives. `SimSaveTests` checks a round trip gives back its bytes (all but the header's
  Pacing hash and the closing state hash) and that `v13-sim` still opens, saves as v14 and reads back the same.

The `v1-library` files are never edited. When a format gains version N + 1:
- add a `vN+1-…` folder;
- keep this one, and test that it still migrates to the same values.
