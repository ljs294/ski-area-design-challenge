# Phase 4 · 02 Simulation rules

**Audience:** the project owner and coding agents. **Status:** ⛳ for the owner's approval. The time rules (§2) and the
pacing principle (SI-01) were decided in the design interview of 2026-11-07; everything else is *proposed* until the
decision rounds in §11 close. **Date:** 2026-11-07. **Plan:** [Phase 4 plan](phase3-13-phase4-plan.md), task 02.
**Sources:** the MapLibre game at `maplibre-final` (re-specified, never copied: [archive index](../reference/maplibre-archive.md)),
the owner's ideas doc, [snow rendering design](snow-rendering-design.md), [SLE snow guns](snow-guns-sle.md), and
[P3-02 design rules](p3-02-design-rules.md) for the network, lift and trail rules this builds on.

**⛳** marks a gate: the plan waits there for the owner's approval.

## 0. How to read this document

- **Every rule has an ID**, `PREFIX-NN`, and tests cite it: `LO03_QuadAtSixSecondsCarries2400`. IDs are never reused;
  a retired rule stays here marked *retired*.
- **A rule that holds a formula carries a version.** A behaviour change bumps it (`v2`) and re-pins its fixtures.
- **Numbers are imperial first, metric in brackets.** The game computes in metres, kilograms, seconds and newtons.
- **"(tuned at 4.NN)"** marks a value the named task may change without a rule change. Everything in the `Pacing`
  table (SI-01) is tuned by definition.
- **Which task implements what** is in §13. The MapLibre ledger (§10) says of every number from the old game
  whether it was **kept**, **changed** or **dropped**, and why.
- **Prefixes:** SI principles · TM time · WX weather inputs · SN snow · LK lakes · LO lift operations · GU guests ·
  WS water sources · PD ponds and dams · HY hydraulics · SG guns · SM making snow · BG budgets. None collides with a
  Phase 3 prefix.

## 1. SI · Principles

- **SI-01 v1, the `Pacing` table (owner, 2026-11-07).** Every pacing number is a named constant in one versioned
  `Pacing` table in `Simulation`, never a literal in code: day and night lengths, the chair-interval factor, the skier
  speed factor, the ride compression, the speed presets, the laps target, the day-type demand factors, the week shape
  and the days per season, the holiday calendar, the weather generator's per-third-of-month tunings, the draw and
  reputation constants, wear per pass, the gun loss factor. A dev switch (`-pacing <file>`) loads an override file for playtests. The
  table's version is part of every golden hash (SI-08), so tuning never silently breaks determinism. Rules below cite
  constants by name; changing one is a tuning, not a rule change. A Settings page later exposes the ones that are the
  player's.
- **SI-02, engine-free.** The simulation lives in the `Simulation` assembly (Domain only; no Unity APIs; the repo
  check's banned-API list applies). It runs on its own thread (0.3 §10).
- **SI-03 v2, snapshots out, commands in.** Presentation and UI read immutable snapshots (SI-16); nothing outside
  `Simulation` mutates or reads its working state. `TerrainEditPipeline`'s snowpack recompute (Presentation) moves
  behind a command (§13 Contradictions). Commands enter one ordered queue; the worker dequeues them at the start of
  a tick and **stamps each with that tick and a sequence number**: the stamped pair is what the replay log stores
  (the UI never guesses the worker's tick). A command may name the snapshot sequence it was issued against; one
  older than `Pacing.StaleCommandTicks = 20` is rejected and reported, as `DesignHistory` rejects a stale revision. A
  command issued while paused applies and republishes a snapshot without advancing time, within 100 ms (BG-07).
- **SI-04 v2, the tick (unified 1:1 clock, Pacing v21).** A fixed tick of **250 ms of real time at 1×**
  (`Pacing.TickMs = 250`). Four HUD presets (`Pacing.PresetSpeeds = 1, 18, 32, 0` where `0` is uncapped `Max`
  live-skip speed) and a fine-grained speed ladder (`Pacing.Speeds = 1, 2, 4, 8, 16, 32, 64`) run whole ticks per
  real tick. Nothing in a tick reads wall-clock time. (v1 was 100 ms with 1×–8×.)
- **SI-05 v2, the systems table and the phase order.** Systems are rows of an **ordered table in `Simulation`**
  (name, phase, the board columns and fields it reads and writes); the tick runs the table, and adding a system
  (economy, patrol, maintenance) adds a row and a test that its declared reads come before its writes in the order,
  never an edit to the loop. The Phase 4 table, in order: commands → the face-hour step when a face hour rolls
  (weather, snow, lakes, trail readiness; sliced, SI-19 flips the board once at the end) → lift holds and schedules →
  gun schedules and the solve request (HY-08) → gun deposit → skiers (arrive, choose, queue, board, ride, ski, leave)
  → wear counters → events → ledgers → snapshot publish. Events in a phase are ordered by (time ms, entity id,
  sequence). Never by dictionary order.
- **SI-06, keyed randomness.** Every draw is a keyed hash of (table version, seed, tag, entity, day, ordinal), never a
  running counter, never `System.Random`. `Simulation` keeps its own tag register, separate from `DesignKey`'s tags
  1–15, and a tag is never reused.
- **SI-07 v2, integer state and ledgers.** Fields carried between hours are stored quantised (**SWE in 0.001 mm as
  `int`**, which reaches 2 km, so a 0.005 mm wear term needs no carried remainder; density in kg/m³, ice in mm, water
  in gallons as `long`, money in cents); a remainder is carried only where a term is finer than its quantum. Ledgers
  are integer sums, so totals don't depend on evaluation order.
- **SI-08 v2, determinism and goldens.** The same replay header (SI-22) and (tick, command) log give the same
  snapshot hashes, at any speed preset and with any rendering. Goldens are pinned on the **Windows x64 player build
  with the project's scripting backend** (the editor is not the golden; Mono's and IL2CPP's maths libraries differ);
  the CoreCLR CI build checks invariants (conservation, ordering, gates) but not the byte-level hashes, because
  `Math.Pow`, `Exp` and the trig functions may differ across runtimes.
- **SI-09 v2, parallel work.** Only in fixed bands independent of core count, each band writing its own range, joined
  in band order, reductions in a fixed order. `Parallel.For` stays banned in engine-free code; `Simulation` owns a
  small band pool. A **Burst twin is allowed only for a kernel written in integer or fixed-point arithmetic with no
  transcendental calls** (as `PoissonForest`), and such twins must give identical bytes. Float kernels have one
  implementation (plain C#, banded) and no twin; a transcendental on a hot path (SG-03's Gaussian, HY-04's powers,
  SN-09's cosine) is evaluated once per face hour into a table over quantised inputs that the tick reads.
- **SI-10, conservation ledgers.** Three ledgers balance every day, to the quantum of SI-07:
  - **Snow (SWE):** snowfall + machine snow + retained rain = ∆stored + melt runoff + sublimation + edge outflow
    (wind past the ring) + shedding to the void (cliffs). Grooming and wind move snow; they create none.
  - **Water:** inflow + recharge + pumped in = ∆pool + gun draw + pumped out + spill + evaporation (pumped in and out
    are WS-11's transfers between sources; they cancel across the resort).
  - **Skiers:** target = arrived + turned away (GU-03; turned away is 0 until ticket caps exist); arrived = on the
    hill + left + went home from a line (GU-06).
  - **Operations (in kind, for the economy to price later, never recompute):** gun-hours, pump energy (hp × hours
    ÷ η, integer Wh), compressor-hours, groomer-hours, lift-hours and lift rides, water drawn, snow made; per day,
    integer sums. The day report (TM-15) shows them, so a player optimises gallons and gun-hours per foot of trail
    before money exists.
- **SI-11 v2, honest slowdown.** When the machine can't run the requested preset, the clock slows and the HUD shows
  the sustained rate. The simulation never skips ticks, aggregates skiers or coarsens physics **because of load**.
  Coarsening **by state** is allowed and deterministic: when no skier exists and no lift is running (nights,
  pre-season, summer), one tick advances `Pacing.IdleTickFactor = 10` motion ticks (gun deposit × 10; the integer
  sums are identical), because the rule reads the state, never the hardware or the preset (SI-08 holds).
- **SI-12 v2, saves.** Restoring a save gives the same future as not having saved. **Save is a command:** at the tick
  boundary the worker serialises its whole state (fields and fine tiles, the skier arrays, every queue and key
  ordinal, the weather generator's state, the hourly slice cursor and any half-built hourly tables, the design
  revision and the replay header SI-22) into an immutable blob handed to the host, which writes it off the worker;
  `save.json` records the blob's content hash. **The sidecar is a frozen format** like every other (0.3 §5): a
  `SidecarVersion` in its header, one migration step per bump, a `TestData/formats/v<N>-sim` fixture, and the format
  freeze tests cover it. A v10 (or older) save opens on bare ground at the clock's start (TM-11): nothing is
  converted.
- **SI-13, design edits while the simulation runs.** Undo is a forward command, never a rewind. A deleted lift
  unloads its riders at its bottom station; a deleted trail's skiers finish on the natural ground beneath (which keeps
  its snow); a removed pond's water is dropped from the ledger as a stated loss. Earthwork changes recompute the
  per-cell static inputs (SN-01) by dirty rectangle.
- **SI-14, construction.** In Phase 4 building is instant and free, at any time of the season (owner, 2026-11-07:
  "full Cities: Skylines"; pacing by money, unlocks and construction time comes with the economy, §13 Later).
- **SI-15, the season seed (owner, 2026-11-07).** Every season has one 64-bit seed, shown to the player and typeable
  when a season opens (a new one is drawn by keyed hash from the resort's seed and the season number unless the
  player pins one). The weather generator, the forecast noise, guest draws and every other SI-06 draw key off it.
  **The same seed on the same site gives the same weather, hour for hour, whatever the player builds (WX-08);** snow
  conditions, lines and money then follow from the weather plus the player's commands (SI-08), so they repeat only
  when the commands do. The seed is in the save (SI-12) and in the problem-report zip.

The following rules come from the architecture audit of 2026-11-07 (owner: "a back end that runs the data and a
front end that displays it"): they write down the boundary between the worker and everything else.

- **SI-16, the snapshot.** A snapshot is an **immutable record stamped with the tick it describes and a sequence
  number**: the clocks and label, per-lift state (line count, rope travel, hold, open), the entity board (SI-19),
  the per-skier render records (GU-16, 24 B a skier since 4.13, in a buffer beside the snapshot, §7.1–7.2; never the day record, GU-02), the
  ledgers, the event ring (SI-18) and the list of staged tiles (SI-17). The worker publishes latest-wins into a
  **triple buffer**; readers take the newest and hold it for one frame; a snapshot is never mutated after publish.
  The HUD reads the newest snapshot at most every 100 ms (TM-13), so 8× doesn't octuple UI work.
- **SI-17, fields cross as tiles, not as objects.** The 8 m fields and the fine tiles are owned by the worker. A
  tile dirtied by a gun, a skier or the hour step is **listed for staging at most once per `Pacing.TileFlushTicks =
  10`** (1 s real at 1×), from a backlog drained round-robin at ≤ `Pacing.StageTilesPerTick = 32` tiles a tick (so
  the hour flip's thousand dirty tiles take a few seconds to appear, which no one can see). The worker copies each
  staged tile's **render planes only** (depth R16, type and quality R8G8: 3 B a cell, 12 KB a 64 m tile), never the
  16 B record, into a presentation-owned **staging ring** (BG-11) and lists it in the snapshot; the main thread
  uploads textures from the staging ring only. `SnowDepthField`'s dirty rectangle becomes that ring; no main-thread
  code ever reads a worker-owned array.
- **SI-12 v2 and SI-17 as task 4.03 PR B built them.** The sidecar is `SimSidecar` v1 ("MPSM"): the replay header,
  then the world's fields in a fixed order, then the state hash the reader must reach (checked when the Pacing and the
  design match the save's). Commands staged for the next tick are applied before the state is taken (they would apply
  first anyway); the event ring and the command log aren't saved. A missing or damaged sidecar opens the design with the
  clock started over, said once. Time that passes after a save makes the design ask to be saved. Until 4.07 the snow
  is the ground's natural snowpack, which the presentation still works out and sends whole (then by changed rectangle)
  in a `SetSnowpack` command; the worker keeps it in whole mm and hashes it a 64-cell tile at a time. The staging ring's
  slots carry depth only (8 KB, 64 × 64 × 2 B) until 4.07 adds the type and quality planes. While paused the host still
  stages, so an edit's snow shows without the clock moving.
- **The sidecar's v12 step (task 4.07 B1 part 2c).** v12 appends the trail snow block (SN-20 v4: the day's trail
  counters and the fold remainder, the board, the guests' snow table, the late season, the layout's hash and each
  layout trail's label and main surface, then the fine squares) and the runoff of the snow's hour in flight (only the
  cells that ran; finding B2c-4: a save made between an hour's start and its landing lost that hour's runoff into the
  ponds). The fine squares are encoded on the save's task, as the 8 m snow is. A v11 sidecar opens with no trail snow
  (it seeds when the layout arrives) and its hour in flight lands with no runoff, as before.
- **SI-18, the event ring.** Every state change a player could care about (boarded, unloaded, hold on/off, trail
  readiness change, gun start/stop/short, source level band, solve failed, skier arrived/left/balked, season opened)
  is appended as a typed event (stable type id, tick, entity, value) to a fixed-size ring in the snapshot. Alerts
  (TM-12), the day ledgers (LO-12, SI-10) and, later, ratings, reputation and the economy are **consumers of the
  ring, never second computations**. A `PauseRequested` event is how an alert asks the host to pause; the simulation
  never pauses itself.
- **SI-19, the entity board.** The face-hour step and open/close events write a **per-segment and per-lift board**:
  open, posted and true band, quality per band (SN-16 with the band's taste), width factor, capacity, whale-blocked
  (SM-05), reachable-descent bitset per band (LO-10), per-node `canReachBase[band]` (GU-07), hold state,
  top-station gust. Per-tick phases (lifts, skiers,
  wear) **read only the board and per-entity counters** (skiers on a segment, line length), never a cell field. The
  board flips once, when the hour's last slice finishes, so no tick sees half an hour. Any system may add a column;
  Guests read columns, not systems.
- **SI-20, the design is an input, delivered by command.** The simulation holds one immutable `DesignSnapshot`
  (revision, document, terrain edits) and replaces it only through a `SetDesign` command. Every `DesignHistory`
  change, undo and redo included, is submitted as one such command; the replay log therefore holds the design's whole
  history, and "the same design" in SI-08 means the first revision plus the log.
- **SI-21, derived inputs travel with the command.** Footprint shares (SN-19), fine-tile seeds (SN-28), static
  inputs (SN-01), catchments (WS-04), the hydraulic graph and pipe profile (HY-01, HY-03) are computed by the
  submitter on a background task from the immutable design and package and arrive **inside the command as immutable
  arrays**; the worker only swaps pointers and folds state (SN-28's conservation) in bounded work. `Simulation`
  never computes geometry from shapes, so a future tool (a lodge, a park, a patrol hut) teaches the sim nothing
  about geometry.
- **SI-22, the replay header.** Every log and every save carries: the resort seed, the season seed and number, the
  start tick, the package id and manifest version, the design revision hash, the `Pacing` contents hash and version
  (an override file, SI-01, is in the hash), a content hash over every catalog the simulation reads (lifts, guns
  `GunCatalog`, SN-16's table, SN-14's order), the game version and scripting backend. Goldens are keyed by the
  header; a header mismatch is reported, never silently replayed. Selection and camera commands are logged like any
  other. The header has a `Goals` block, empty in Phase 4 (TM-16).
- **SI-23, the headless harness.** `Tests/Core` holds a `SeasonRunner` that opens the 2 km fixture with the P3-11
  test design, a scripted command log and a seed, and runs N face days **with no Unity**. Every PR runs one face
  day with 500 skiers and 50 guns and asserts the SI-10 ledgers, the SM-06 balance, GU-05's gate and **0 B per tick
  on CoreCLR** (`GC.GetAllocatedBytesForCurrentThread`, which Unity lacks); a nightly run plays a full season and
  records tick times report-only, timed by the test host (the repo check's `Stopwatch` ban is lifted for
  `Tests/Core` harness code only, never for `Simulation`). Windows-player goldens stay in EditMode (SI-08).

## 2. TM · Time

**The design interview in one paragraph (owner, 2026-11-07).** The player is a general manager watching a living
mountain and tweaking it: half the time just looking. A chair leaving the station every six seconds is the vibe, so
chairs run at real speed and everything bends around that. A season must fit a few sittings, so a day is short and a
season is 42 of them, with weekends every third day and holidays as the big days. The calendar is a label the weather
engine and the holidays hang on. Snow, water and money are tuned to the game's own days: no cleverness. Cities: Skylines
2 takes the same liberty (a day is a "month" and nobody checks a commute against the clock); RollerCoaster Tycoon goes
further and has no day at all. Real-calendar models (150 days, or compressed weeks shown hour by hour) were reviewed
adversarially and dropped: see §10.

- **TM-01, two time bases, one truth.** There is a **motion clock**, on which skiers, chairs, groomers, snowmobiles
  and gun plumes move and on which the tick runs, and a **face clock**, which the HUD shows (8:30 → 4:30), which
  weather, snow, water, lakes, guns and ledgers step on, and on which hours and days are counted. Skiers and lifts are
  simulated only on the motion clock; nothing is reconciled between the two. MapLibre's dual clock failed because its
  guests lived on both; here they live on one.
- **TM-02 v1, the day.** At 1×, the **operating day (8:30 AM–4:30 PM on the face) is 12 real minutes**
  (`Pacing.DayMinutes = 12`), so the face runs 40× real by day: one face hour every 90 s. The **night (4:30 PM–8:30 AM)
  is 4 real minutes** (`Pacing.NightMinutes = 4`): one face hour every 15 s. One day-night cycle is 16 real minutes.
- **TM-02 v2, the day is the resort's hours (owner, 2026-11-08; task 4.03).** The day rate (one face hour every 90 s at
  1×: 4 face seconds a tick, `Pacing.DayHourRealSeconds = 90`) runs from the resort's opening to its stop on a season day
  (LO-07 v2); every other face hour runs at the night rate (one every 15 s: 24 face seconds a tick,
  `Pacing.NightHourRealSeconds = 15`). A step never crosses a whole hour, the opening, the stop or the hour before
  opening, so every speed and skip gives the same state.
- **TM-02 v3, unified 1:1 operating day and normalized night (Pacing v21).** During a season day's operating hours
  (opening to stop, LO-07 v2), the face clock and motion clock run **1:1** (`Pacing.DayHourRealSeconds = 3600`,
  `Pacing.TickMs = 250` → 250 face ms/tick, 14,400 ticks/face hour): one real second equals one face second at `1×`.
  Outside operating hours (nights, pre-season, summer), one face hour takes `Pacing.NightHourRealSeconds = 15` s at
  `1×` (60,000 face ms/tick, 60 ticks/face hour), and the host auto-normalizes finite speeds to at most
  `Pacing.MaxNightSpeed = 2` (~2 real minutes for a 16-hour night) unless Preset 4 `Max` or a skip is active, so
  overnight snowmaking and grooming stay watchable without strobing. A step never crosses a whole hour, the opening,
  the stop or the landing point, so every speed and skip gives the same state.
- **TM-03 v2, speeds (Pacing v21).** Four HUD presets (`1–4` keys): **`1×`** (cozy real-time), **`18×`** (~27 min
  day), **`32×`** (~15 min day), and **`Max`** (uncapped live-skip worker batches, ~10–20 Hz snapshot publish, stops
  within 100 ms on pause/speed key). A fine-grained speed popover steps through `Pacing.Speeds = 1, 2, 4, 8, 16, 32,
  64` (~7.5 min day at `64×`). Changing speed never changes any result (SI-08). In Presentation, `RopeClock` caps
  3D chair visual velocity at `Pacing.MaxVisualChairSpeed = 8` (`VisualSeconds`) while `SimSeconds` stays exact, and
  smoothly phase-locks back on slow-down without moving chairs backward.
- **TM-04 v2, the motion constants (Pacing v21).** With the unified 1:1 day, chairs, skiers and lift rides all run at
  true real-time scale: `Pacing.ChairSpeedFactor = 1`, `Pacing.SkierSpeedFactor = 1`, `Pacing.RideCompression = 1`.
  (v1 used `SkierSpeedFactor = 2`, `RideCompression = 8` for the 40:1 clock.)
- **TM-05, the laps target.** The constants above give a skier about **4 laps** a day on a 3-minute lap
  (`Pacing.LapsTarget = 4`, used by GU-03's Lift-capacity readout). (The owner's "half a dozen" is the upper end for short
  lifts.)
- **TM-06, the evening stop and the night.** At 4:30 the clock stops for planning (reports, grooming orders, snowmaking
  schedules, building); any command is allowed. "Run the night" plays the night per TM-02 with guns and groomers only
  (no skiers, GU-12); "Skip to morning" is allowed anywhere in it and finishes the night's face hours at full fidelity
  within BG-05.
- **TM-06 v2, no stop at closing (owner, 2026-11-08; task 4.03).** Nothing pauses at closing: the clock runs on into the
  night at the night rate, and the player pauses when they want. The day report still arrives at closing (TM-15), and
  `PauseRequested` is kept for alerts only (TM-12). **Skip to morning lands an hour before opening** (7:30 at the
  default hours; `Pacing.SkipLandsBeforeOpenMinutes = 60`); it keeps the player's speed, so a paused clock stays paused
  and a running one plays that hour (15 s at 1×) before the day rate starts. It is refused while the lifts run and
  between that landing point and the opening.
- **TM-06 v3, every skip at any hour (owner, 2026-11-17; task 4.07 PR A3).** Skip to morning, Next third (TM-14 v2) and
  Next month (TM-08 v2) are allowed in every phase (pre-season, an open season, summer) and at every hour, the lift
  hours included; the only refusal left is a skip already running. Skip to morning lands an hour before the next
  opening: during the lift hours, or past today's landing point, that is tomorrow's. Through ski hours the guests are
  simulated tick by tick, as at any speed (SI-11), so the day report still arrives at each closing and satisfaction and
  reputation stay true; such a skip costs more than one through a night.
- **TM-07, the week.** Three face days make a week: **weekday, weekday, weekend day** (`Pacing.Week = [Weekday,
  Weekday, Weekend]`). Day types drive demand (GU-03) and lift schedules (LO-09).
- **TM-08 v1, the season and the calendar label.** The baseline season **December 1 to April 1 is 42 face days**
  (`Pacing.SeasonDays = 42`, 14 weeks). The calendar label advances about 2.9 calendar days per face day and shows
  **"Day 12 · mid-December · Weekend"**: months in thirds (early, mid, late) are the weather generator's tuning rows
  (WX-07) and how the player finds holidays. Opening and closing are the player's (TM-11): the game nudges to close
  when open trails fall below `Pacing.CloseNudgeShare = 25 %` of built trails (SN-20), and an early opening or late
  closing adds days at the same rate. The label runs through summer; in summer the only control is "next month".
- **TM-08 v2, Next month at any time (owner, 2026-11-17; task 4.07 PR A3).** "Next month" lands an hour before opening
  on the 1st of the next label month, from any phase and at any hour (TM-06 v3); a new game's October can skip straight
  to November.
- **TM-09, holidays.** From the calendar label (`Pacing.Holidays`): Thanksgiving weekend, Christmas week (two holiday
  days), New Year's, MLK weekend, Presidents' Day weekend, and the four spring-break weekends. A holiday day uses the
  Holiday day type (GU-03) whatever its slot in the week.
- **TM-10, the view's sun is not the simulation's clock.** F1's time slider, `[` `]`, `-time`/`-day` and photo mode
  move the lighting only; the simulation's face clock moves only forward, by ticks.
- **TM-11 v2, the clock's start and the season's (owner, 2026-11-07).** A new game starts paused on **October 1** of
  the label year on bare ground (no snow spin-up): the weather runs as the player builds, so by December the natural
  snow is whatever fell. There is no "start the season" button. The mountain has one switch, **Open / Closed**
  (default Closed); skiers come only while it is Open *and* at least one lift is open with a way down (LO-10, SN-20).
  **Day 1 of the season is the first face day on which both hold**: the season starts when the first lift serves the
  first open run. Switching to Closed (or no lift serving a run for `Pacing.SeasonEndDays = 7` face days after the
  melt-out nudge) ends the season; the season count, the seed (SI-15) and the summer label follow.
- **TM-14, days nobody skis.** Before the season opens, and in summer, a face day runs at the night rate (TM-02's 15 s
  per face hour, guns and groomers only) with "Skip to morning" and "Skip to the next third" allowed; every face hour
  is still simulated (SI-11). So October and November are the player's build time with the weather and the guns
  running, and opening early is a real choice, not a menu item.
- **TM-14 v2, every skip in every phase (owner, 2026-11-17; task 4.07 PR A3).** "Skip to the next third" lands an hour
  before opening on the first face day of the next third of a month, in any phase and at any hour (TM-06 v3), an open
  season and summer included. Every face hour is still simulated.
- **TM-15, the day report.** At 4:30 the worker emits one `DayReport` event built from the ring and the ledgers:
  target, arrived, turned away, went home, stranded; per lift rides and **utilisation %** (LO-12), peak and mean
  wait, hold minutes; trails Ready / Marginal / Bare and open, mean quality; snow made (ft³), water drawn, gun-hours,
  pump energy, groomer-hours (SI-10's operations ledger); mean satisfaction and its three largest reason lines
  (GU-13); each beside the previous day of the same type. 4.17 draws it as the first thing the player sees when the
  clock stops; Cities: Skylines and Transport Fever both end a period with a sheet that says what changed and why.
  The simulation keeps a `SeasonHistory` (per face day: the report's fields, per lift LO-12; ≤ 42 × 64 B × entities,
  saved, SI-12) so the Guests tab can draw a trend and the exit review a velocity.
- **TM-16, a scenario seam.** The replay header (SI-22) plus a `Pacing` override and a starting design is a
  scenario; the header carries a `Goals` block (target day-report fields by day) that is empty in Phase 4, so
  challenges and difficulty settings later are data, not a mode.
- **TM-12, alerts.** Consumers of the event ring (SI-18), each with a severity (pause, notify, log), a stable id, a
  dedupe key and a cooldown: lift wind hold on/off, lift closed for no way down, trail opened/closed by cover, source at minimum pool,
  gun short of pressure, gun short of air, solver failed, storm forecast (≥ `Pacing.StormAlertIn = 6 in`), thaw
  forecast, melt-out nudge. Critical ones pause at 1×–8× alike. (Tuned at 4.17.)
- **TM-13, dashboards.** View models refresh from snapshots at ≤4 Hz; the HUD's clock, counts and alerts at ≤10 Hz;
  never per tick (roadmap §5).

## 3. WX · Weather inputs

Weather's design (sources, the generator, lapse, inversions, storms, forecasts, difficulty) is task **4.04**'s, on
its own session. These rules say only what the simulation needs from it and the contract it must meet.

- **WX-01, generated, not replayed (owner, 2026-11-07).** The season's weather is **generated for the game's face
  days** by a state machine (clear → building → storm → clearing; thaw; refreeze) whose transition and intensity
  tables are **calibrated per third-of-month from the site's own record** (Daymet daily, NASA POWER hourly, as the
  plan lists). Storm cycles last 2–3 face days ("cloudy, snow, bluebird"). The real hourly history is calibration
  data, not playback. The generator is keyed (SI-06) and part of the save (SI-12).
- **WX-02, the per-cell fields, every face hour.** Air temperature (°F), relative humidity (%), **wet-bulb
  temperature** (°F, from one shared function: Stull's approximation, kept from MapLibre), precipitation rate (in/h
  liquid equivalent) and phase (snow, mixed, rain, freezing rain), wind speed and gust (mph) and direction (°),
  cloud cover (%), shortwave on a horizontal surface (W/m²). Fields vary over the map by elevation lapse, aspect and
  the inversion rule 4.04 chooses. **No per-cell weather is stored:** the hour is a parameter set (site-wide values
  plus the lapse, aspect and inversion coefficients 4.04 chooses, on a coarse grid of ≥ 500 m if 4.04 wants spatial
  storms) and one shared pure function `WeatherAt(hourParams, staticCell)`. The function is evaluated **once per
  hour into tables over (elevation bin 10 m × aspect octant × canopy class)**, Stull's wet bulb included (its
  `atan` and `sqrt` never run per cell, SI-09); the cell step reads the tables, and guns, lifts and the HUD sample
  the function at points. The view (4.06) may ease sky, cloud and wind between hours for the eye; the simulation
  steps.
- **WX-03, phase (default, 4.04 may refine).** Snow at wet bulb ≤ 30.2 °F (−1 °C); mixed below 33.8 °F (1 °C); rain
  above; freezing rain when the air is below 32 °F and the wet bulb below 35.6 °F (kept from MapLibre).
- **WX-04, sun.** Solar elevation and azimuth per face hour from the site's latitude and the label date, computed
  in Domain (the lighting already does this: one shared function).
- **WX-05, the forecast contract.** The player sees a forecast for the next 7 face days whose error grows with lead
  time: temperature ±2 °F at a day out to ±8 °F at a week; precipitation as a chance and a range; the storm's day
  firm 3 days out, its size 1 day out. The forecast is a keyed noisy view of the generator's truth, never a leak of it
  (no "omniscient" mode in Phase 4). Checking it is the morning ritual.
- **WX-06, what the simulation guarantees back.** Snow, lakes and guns step once per face hour in order (SI-05),
  reading that hour's fields; they never read the forecast.
- **WX-07, calibration targets 4.04 must hit per third-of-month** (so the snow rules below produce a sensible
  winter): the site's mean temperature, snowfall total, number of storm days, number of thaw days (max > 40 °F) and
  rain days, scaled to the season's face-day count. The owner's "first to open / last to close" challenges (Later)
  will read the same rows.
- **WX-08, the weather is a function of (site, seed, face hour) and nothing else.** The generator never reads the
  design, the snowpack, the skiers or the clock speed, so the same seed replays the same season (SI-15) and the
  player can't farm a storm by rebuilding. Its state is advanced once per face hour in SI-05's first phase; 4.04
  owns everything inside it (states, tables, lapse, inversions, how many storm types).

## 4. SN · Snow

The data model is the [snow design doc](snow-rendering-design.md) §3 with one change: natural depth becomes SWE and
density, so water and snow balance (SI-10).

### 4.1 Fields

- **SN-01 v2, static inputs per 8 m cell** (task 4.07 PR A2, owner 2026-11-14), built engine-free (`Domain/Snow/SnowTerrain`) at open beside the
  weather's inputs, from the downloaded heights and canopy. One sampler (`SurfaceSampler`) serves the opener, the edit
  pipeline and the tests, so all three build the same bytes. A cell is the **mean** of its 1 m posts and canopy
  texels, not one post (one post per cell was a cause of the faceted snow). Per cell: the unit normal's two horizontal
  parts (2 B, for SN-09's sun and the fall line), canopy share, the ridge rise over 7 × 7 cells (cm since SN-07 v3, Snowpack v0's),
  its own height, and the wind exposure blended between the weather's bands. On a 16 m lattice: the skyline in 16
  directions and the open-sky share. Lakes are 4.09's table on the worker. After earthwork or Clear trees, the
  changed rectangle's inputs go to the worker as a patch (command 32); the snow on the ground stays. The weather's
  terrain reads the same means, so its inputs moved slightly at every site (no format or golden moved).
- **SN-02 v2, the live field** (task 4.07 PR A2, owner 2026-11-14): per 8 m cell, A1's pack as proven (water and held water in µm, the surface's and
  the pack's temperatures, brightness, density), plus type, age, the water fallen since the last surface event and the
  spring-cycle state: 31 B a cell (BG-08 v3). Depth = water ÷ density. New games start bare on October 1; a seed
  (`SetSnowpack`: the old static picture, as packed powder at `Pacing.SeedDensity = 300 kg/m³`) serves the benchmark,
  the captures, the review movies and `-snowseed`. Old saves keep the snow they had, read the same way. The v1 text
  follows.
- **SN-02 v1- **SN-02 v1, the natural snow field** per 8 m cell over the ring: **SWE** (in, stored per SI-07: 0.001 mm `int`) and **density**
  (lb/ft³, stored kg/m³). Depth = SWE ÷ density, derived for the texture and `HeightAt`. The field replaces
  `SnowDepthField`'s metres as the source; the depth texture upload (dirty rows) is unchanged.
- **SN-03 v3, the fine field (task 4.07 PR B1, owner 2026-11-17), Q1).** Every 8 m cell a trail's 250 mm mask touches is split into a block
  of fine cells, **one fine size per resort**: 1 m, 2 m or 4 m, the finest whose cells fit under
  `Pacing.FineCellCap = 2,000,000` (1 m for a small resort, 2 m for a Jackson-sized one, 4 m beyond). Every trail gets
  the same size, so no trail is second-class; at 2 m a trail 16 m wide still has all eight lanes (SN-24). Each fine cell
  belongs to **one trail** (where trails overlap, the one SN-39 picks) and carries its distance along that centreline
  (grooming, SN-23) and its lane, 0–7 across the width (wear, SN-24). **The weather's physics stays on the 8 m cell:**
  each fine cell under it takes the cell's new snow and its losses per unit area, exactly to the quantum (never more
  than the fine cell holds; the rest stays on its neighbours so the block's sum is the cell's), then runs its own type,
  age, packing, wear and moguls. The 8 m cell's planes then show the block's roll-up (its most common type, mean
  quality and depth), so coverage, the ledger, the far view and the Snow conditions layer keep reading one source.
  Machine snow (3 bytes a fine cell kept for it) and the station aprons arrive with 4.16. v2's 1 m everywhere would
  cost a Jackson-sized resort 320 MB and 2.3 s more a skipped day.
- **SN-03 v2 (superseded by v3), the fine field (owner, 2026-11-07: "high def over painted trails and areas").** Sparse **1 m tiles**
  (64 m, as the snow doc §3) cover every trail footprint with a one-cell margin and every Area's station aprons; off
  them the 8 m field is the only state. Inside a fine tile **the whole state lives at 1 m**: SWE, density, machine
  snow, groomed shape, and the conditions record (SN-04); the 8 m cell beneath holds the tile's area-weighted roll-up
  so coverage, the ledger and the far view never read two sources. Machine snow is deposited at
  `Pacing.MachineSnowDensity = 25 lb/ft³` (400 kg/m³). Melt and wear act on each fine cell (SN-11 orders machine
  snow before natural).
- **SN-04, the conditions record** (the one map, owner 2026-10-02) per fine cell on the fine field and per 8 m cell
  elsewhere: type (SN-13), quality 0–1, moguls 0–1, age (face hours since new snow or grooming), passes (integer,
  since new snow or grooming). The spring-cycle state SN-14 rule 5 needs (cycles 0–3, last cycle day) lives **on the
  8 m cell only**; fine cells read the one beneath (nobody can tell per-metre corn from per-aspect corn).
- **SN-28, seeding and retiring fine tiles.** When a trail or Area is painted, its new fine cells are seeded by
  **bilinear interpolation of the 8 m field** (SWE, density, type and age from the nearest cell), conserving the
  tile's SWE total to the quantum; from then on the fine cells evolve on their own. When a trail is removed, the fine
  tiles fold back into the 8 m cells by area mean (conserving SWE) and are freed. A groomer pass, a gun plume and a
  skier's wear all write at 1 m, so a groomed lane, a whale and a mogul field have real edges.
- **SN-31, the Traffic info layer.** SN-24's band counters per segment per hour and the stations' line lengths are
  a free **Traffic** info layer (where they skied, where they waited): the most legible thing a lift-planning game
  can show, from counters that already exist. (An info layer per 12b: display only.)
  - **As built (task 4.13 PR C, the owner took the plan's defaults 2026-11-11).**
    - Shift+5. The ground goes to the Network view's dark relief.
    - Runs are coloured by crowding: skiers an hour per 100 ft of width, in five steps (Quiet, Light, Busy, Crowded,
      Packed). Walking paths are thin and grey.
    - Lifts are coloured by how full their chairs ran: boardings over the rolling hour against what the carriers hold
      in a face hour. This is one more view-only counter, beside the edges'.
    - A circle at each lift's bottom grows with its line, with "42 · 1:45" (the line and LO-04's wait) beside it.
    - The legend switches between the last hour and today's average hour. Past the stop the layer reads today.
    - The pointer reads the run or lift under it.
    - The dots fade back, coloured by ability, state or satisfaction as the legend's switch says.
- **SN-29 v2, the map is drawn smooth (owner: fluid, never jagged)** (task 4.07 PR A2, owner 2026-11-14). The 8 m field is drawn through one
  curved filter, a cubic B-spline over the 4 × 4 cells round each pixel (`Art/Shaders/Snow.hlsl`, four bilinear taps), everywhere
  snow is read: the ground's snow cover, the cliff ledges, the Snow depth layer, the Snow conditions layer (16 taps
  blending the type colours, so types blend across cell borders) and the cursor (the same curve on the CPU,
  `SnowCursor`, so the readout never disagrees with the picture). No snow texture is point-sampled. Since PR A3 the ground's
  lift (`_SnowLiftMap`, depth × keep) is drawn through the same curve, so skiers, the camera and the cursor stand where the
  picture puts the snow's top. How the 1 m trail
  tiles' edges look is PR B's question (v1 had them hard-edged).
- **SN-29 v1 (superseded):** the depth and conditions info layers draw the fine tiles at 1 m with hard type edges and the 8 m
  field between them bilinearly filtered, so the picture reads as one free-flowing heat map that snaps into detail
  over the trails; no 8 m blocks show anywhere. The look is 4.08's; the two-resolution source is this rule.

### 4.2 Accumulation

- **SN-05 v2, new snow** (task 4.07 PR A2, owner 2026-11-14). Each face hour, a cell's snow is the hour's water × the weather's own rain/snow ramp
  (WX-03 v4: all snow at a 32 °F wet bulb, all rain above 37 °F), not "snow 1, mixed 0.5, rain 0". Its density is
  1,000 ÷ the weather's snow-to-liquid ratio at the cell's wet bulb. The air is read smoothly: blended between
  elevation bands and cold-pool bands by the cell's own height, so an even slope shows no step at a band edge.
- **SN-05 v1 (superseded), new snow.** Per face hour, snowfall SWE = precipitation × phase share (snow 1, mixed 0.5, rain 0). New
  snow density = 1,000 ÷ SLR kg/m³ where the **snow-to-liquid ratio SLR = clamp(8 + 0.8 × (30 − wet bulb °F) ÷ 1.8,
  8, 18)** (MapLibre's rule in °F: 8:1 at a 30 °F wet bulb, 18:1 at about 8 °F). Mixed precipitation also leaves
  its rain share as retained water (SN-09).
- **SN-06 v3, the cliff-foot cone** (task 4.07 PR A2, owner 2026-11-14). SN-06 v2 as below, and a run-out fan's cell
  takes shed snow only while its water stands under `Pacing.ShedPileRatio = 3×` the mean water round it (the 128 m
  blocks' means at the hour's start, read bilinearly between their centres so the cap has no seam; never under an
  hour's `ShedPileMax`). A full fan runs on down the fall line to eight times its length (was three). So a couloir's
  foot builds a cone that spreads once it stands about three times the snow round it. Why: on the 11 km Jackson Hole
  lapse one cell on an 88 % cliff band under a converging catchment reached 736 in by February (19 × the 38 in mean);
  the shed's 100 m slide still ended on the band, and the fan landed there every storm. Test: a V-shaped bowl draining
  over a 200 % cliff, by November 30: 5.0 × the 128 m round it without the cap, 3.2 × with it (SnowShedTests).
- **SN-06 v2, retention on the ground** (task 4.07 PR A2, owner 2026-11-14). A full canopy holds back up to `Pacing.CanopyHolds = 30 %` of the
  hour's new snow (it sublimates there; the ledger's Canopy). A slope steeper than `ShedStartGrade = 85 %` sheds a
  share of the rest, rising to all of it at `ShedFullGrade = 175 %`. The shed slides down the fall line (the normal's
  downhill octant) to the first cell under 85 %, at most `DriftReach = 100 m`; a lake takes it.
  **New (for approval at the demo):** from there it spreads over a **run-out fan**. Along the fall line for
  `Pacing.ShedRunout = 64 m`, an equal share of what's still carried lands at each step on the 3 × 3 cells round the
  path (weights 1-2-1 by 1-2-1). No cell takes more than `Pacing.ShedPileMax = 0.5 in` of water an hour in all. A full
  fan runs on down the fall line, to three times its length; anything left at the end lands round its last cell. Snow
  that slides off the map's edge or into a hole in its heights leaves the field (the ledger's OffMap), as the world goes
  on past the edge. Without the fan, a whole cliff's catchment landed in one cell (65 m deep by late October at 11 km); with it, the
  deepest cell on the 2 km Jackson Hole crop on November 15 went from 109 in to 14 in (mean 1.4 in); over a season on
  the Olympic Valley crop the deepest went from 1,881 in (piled at the crop's edge) to 305 in (mean 55 in).
- **SN-06 v1 (superseded), retention on the ground.** New snow × canopy × shedding × ridge, all from Snowpack v0 (12b, owner):
  canopy keeps back up to 30 % under dense forest; shedding falls from 1 at 85 % grade to 0 at 175 %; ridges lose up
  to 30 % and hollows gain it (SN-07 moves it). MapLibre's slope-retention table (15–60°) is dropped for these.
- **SN-07 v3, the drift as a gather** (task 4.07 PR A2, owner 2026-11-14). What a cell gives and keeps, and where it goes:
  - **Gives:** above `DriftWind`, a cell gives a share of its new snow after shedding, as v2. It rises with the cell's
    rise over its 7 × 7 surroundings: nothing at or below them, all of v2's share at twice `DriftExposedRise` (1 m).
  - **Keeps:** how much of what reaches a cell it keeps runs from all of it at or below its surroundings (and water) to
    none at `DriftExposedRise` (0.5 m), a ramp, not a line between giving and taking. The rise is stored in cm; in dm,
    its steps made the take jump 20 % a step along every rise contour.
  - **The footprint:** one for the whole map each hour, along the hour's free wind: `DriftReach = 100 m` in 12 cell-long
    steps, an equal share a step, each spread 1-2-1 across the wind a cell either side and landed bilinearly. It's
    integers of 65,536, summing exactly.
  - **The gather:** each drifting cell sends each footprint cell its weight × that cell's keep. A footprint cell past the
    map's edge or in a hole sends its share off the map (OffMap). What finds no shelter within the reach stays where it
    fell, with the rounding. The shares are not renormalised over the cells that keep: that poured a ridge's whole drift
    onto a thin strip of shelter, a line along the keep's edge. Each cell then gathers from upwind with the same integers,
    so the drift conserves to the µm and runs on every thread like the rest of the hour.
  - **Tests:** 14 windy days balance to the µm; a windy run shows the same one-cell lines as a calm one (526 against
    480; the first form, with dm rise and renormalised shares, made 2,195); the footprint sums exactly in every
    direction (SnowDriftTests).
- **SN-07 v2 (superseded), wind moves snow** (task 4.07 PR A2, owner 2026-11-14). Above `Pacing.DriftWind = 20 mph`, a cell more than 0.5 m above its 7 × 7
  surroundings gives a share of its new snow (after shedding). The share rises over the next 60 mph to a cap of 30 %.
  The drift runs downwind along the cell's own wind direction, sampled along the true direction (no stripes), a cell
  a step, up to `DriftReach = 100 m` (was 40 m, as the weather thread recommended). At each step an equal share of
  what's still carried lands bilinearly on the cells round the point that take (at or below their surroundings, or
  water); what's left at the reach lands on the last cell passed, and what blows off the map's edge leaves the field
  (the ledger's OffMap; v1 ledgered it as well). It moves the hour's new snow only;
  scouring old snow stays for later. SWE is conserved (the ledger balances).
- **SN-07 v1 (superseded), wind moves snow.** When the hour's wind exceeds `Pacing.DriftWind = 20 mph`, a share
  min(0.3, (wind − 20) ÷ 60) of the hour's new snow on exposed cells (ridge exposure > 0) moves downwind into the
  first sheltered cells within `Pacing.DriftReach = 5` cells along the wind direction, split 50 / 30 / 20 % over
  three of them (else edge outflow), conserving SWE; what leaves the ring is ledgered. A one-cell hop would draw a
  stripe along every ridge. MapLibre's wind term deleted snow; this moves it.
- **SN-08 v2, settling** (task 4.07 PR A2, owner 2026-11-14) (approved with plan v2). Density settles toward a target by wetness: cold 300,
  near freezing 380, wet 450 kg/m³, with time constant `Pacing.SettleTau = 2,400,000 s`, three times faster when wet.
  SWE is unchanged by settling.
- **SN-08 v1 (superseded), compaction.** Density rises toward `Pacing.MaxDensity = 28 lb/ft³` (450 kg/m³): ρ += (ρmax − ρ) ×
  0.0015 per face hour (MapLibre's 0.9985/h on depth, now on density), faster when wet (×3 when the surface is WG/WP).
  SWE is unchanged by compaction.

### 4.3 Melt

- **SN-09 v2, the snow energy** (task 4.07 PR A2, owner 2026-11-14) (approved with plan v2; WX-59…64). Each face hour, `SnowEnergy.Step` balances a thin
  surface layer and the deep pack, each with its own temperature: the slope's sun (WX-60, with a soft skyline: the sun
  fades over about 3° as it crosses the ridge line), brightness that ages faster when melting and resets with 5 mm of
  new water (WX-61), the clear sky's longwave (WX-62), turbulent exchange with the air, rain's heat and the ground's.
  Melt below `Pacing.SnowCrumbUm = 0.1 in` of water takes the rest (v2; SN-09 v3 replaces it). One integer function
  serves the game and the pillow tests (demo 112).
- **SN-09 v3, thin snow melts faster, never all or nothing** (task 4.07 PR A2, owner 2026-11-14). While it melts, a
  pack under the crumb (0.1 in of water) loses up to one more hour's melt, more the thinner it is: melt × (crumb −
  pack) ÷ crumb. The patches that go take their share of the pack's liquid with them. What's left changes at most 1 +
  melt ÷ crumb times as fast as what was there, so two neighbours a few µm apart never split into bare and white. v2
  took the whole pack under the crumb at the first melt or drop of rain. A first v3 form, ÷ pack, steepened without
  bound as the pack thinned: a face hour (2.9 real hours) melts about 5 mm in a warm hour, and 0.1 mm more at the
  start left 0.4 mm instead of none. Fidelity: the pack and powder gates moved at most 0.009 in of water and 0.07
  days of melt-out, z at most 0.1; all 14 pass. The edges that remain are old melt-out lines under later snow, which
  follow the contours and fade over about four cells.
- **SN-09 v4, thin snow keeps its brightness** (task 4.07 PR A2, the owner's finding 2, 2026-11-15).
  - **The rule:** the ground shows through the snow's brightness only under `Pacing.SnowThinUm = 5 mm` of water,
    about 2 in of new snow. It was 20 mm, about 8 in.
  - **Why:** under the old value, 4 in of new snow reflected half the sun. A fresh inch at the base melted within two
    face hours while it was still snowing at 30–34 °F under cloud, and the valley floor went green between storms.
  - **Fidelity:**
    - All the pillow gates pass, and the daily error falls at all six pillows. Tahoe City goes from 0.96 to 0.79 in,
      against the reference model's 0.85. With the old value today's code missed that gate; it passed at 0.71 on
      2026-11-14, before A2's later changes.
    - Fool Creek's January 1 water goes from × 0.68 to × 0.78.
  - **Big piles:** a 4 m whale's middle melts the same to the µm and its edge tapers with no ring (`SnowWhaleTests`).
  - **The look (Presentation):** the ground draws fully white from 2 in (`SurfaceStates.FullCoverMetres`, was 6 in),
    and the readout says "Bare" under about 1 in.
  - **Report:** `SnowValleyProbeTests`, `tools/snow-a2/valley.mjs`.
- **SN-09 v1 (superseded), melt per face hour** (SWE lost, inches): **0.012 in per °F-hour** above 32 °F of cell air temperature
  (MapLibre's 0.55 mm per °C-hour, kept), plus **0.35 in per inch of rain** on snow (kept), plus **shortwave melt =
  1.2e-6 m per W/m²-hour × the slope's sun factor**, where the sun factor is the cosine of the angle between the
  hour's sun and the cell's slope normal (a dot product of the cell's stored unit normal, 3 × int16 in SN-01, with
  the hour's sun vector: no cosine per cell; 0 when the sun is below the slope's horizon, canopy ×0.5). MapLibre's
  radiation term had no slope or aspect; this one gives the owner's north/south rule. Melt below `Pacing.MeltCrumb =
  0.1 in` of SWE removes the rest (no slush crumbs; 0.5 in would snap 5 in of fresh depth away in an hour).
- **SN-10 v2, where melt water goes** (task 4.07 PR A2, owner 2026-11-14). The pack holds up to 5 % of its water as liquid; the rest runs off
  (ledgered). Held water refreezes against the pack's own cold (its cold content), not at a fixed air temperature.
- **SN-10 v1 (superseded), where melt water goes.** Melt and rain beyond the pack's holding capacity (5 % of SWE) run off (ledgered;
  into the streams body, LK-07). Below freezing, held water refreezes into the pack (density up, SN-08).
- **SN-11, managed snow melts and wears first** where it exists, then natural. A whale (SN-27) melts on its surface at
  the same rate per area but, being deep, lasts; that is the point of whales.
- **SN-12 v2, sublimation** (task 4.07 PR A2, owner 2026-11-14) (approved with plan v2): from the snow energy's latent heat; frost gains water
  (a negative sublimation in the ledger).
- **SN-12 v1 (superseded), sublimation.** 0.002 in SWE per face hour when RH < 50 % and wind > 10 mph (tuned at 4.07; small, for the
  ledger).

### 4.4 The conditions map

- **SN-13 v1, types (SR5, decided 2026-11-07: the ideas doc's 11).** Per cell: **P** powder, **PP** packed powder, **MG**
  machine groomed, **HP** hard packed, **IS** icy surface, **CO** corn, **FG** frozen granular, **LG** loose granular,
  **WG** wet granular, **WP** wet powder. **SC** spring conditions is a **trail-level label** (SN-21) when no type
  covers ≥ 50 % of the trail, never a cell type. The snow doc's *crud* and *wind-board* fold into quality and HP.
- **SN-14 v4, transitions (task 4.08 B2a, owner 2026-11-26, plan v9 decision 9; Pacing v18).** v3 with rule 6 changed
  (owner: "hard pack traffic should lead more to icy conditions ... hard pack revert to scraped off ice rather than mature
  mogul fields"):
  6. **Traffic**: passes ≥ `Pacing.PackedPasses = 200` on powder → **packed powder** (PP); passes ≥
     `Pacing.HardPasses = 800` on PP or MG → **hard packed** (HP); passes ≥ `HardPasses + IcePasses` (800 + 800) on HP →
     **icy** (IS), scraped by skis; 200 passes on frozen granular → LG (a spring crust breaks up). **Icy stays icy
     under traffic**: only new snow, grooming (rule 5) and the spring cycle change it.
  So a busy hard run polishes to scraped ice and its moguls stay small (SN-17 v4's hardness). It reaches hard pack only
  with traffic: at the game's light traffic HP takes weeks (M-F3), which the guests' tuning may change.
- **SN-14 v3 (superseded by v4, its rules kept but 6), transitions (task 4.07 PR B1, owner 2026-11-17), Q4).** v2's four natural rules first, unchanged, then on the fine cells:
  5. **Groomed** this night (SN-23 v3) → **machine groomed** (MG), age, passes and moguls 0. Frozen granular and icy
     go to **loose granular** (LG) first; the next grooming makes them MG.
  6. **Traffic**: passes ≥ `Pacing.PackedPasses = 200` on powder → **packed powder** (PP); passes ≥
     `Pacing.HardPasses = 800` on PP or MG → **hard packed** (HP); 200 passes on frozen granular or icy → LG.
  7. Five groomings in a row with no powder reset between them → **HP**.
  Each change caused by rain, a refreeze or a grooming records its cause for WX-52's line (SN-34).
- **SN-14 v2 (superseded by v3, its rules 1–4 kept), transitions** (task 4.07 PR A2, owner 2026-11-14) (approved with plan v2). The natural types only in A2; grooming and traffic arrive
  with PR B. Each face hour, after the snow energy, first match wins:
  1. **Powder** once 0.1 in of water has fallen since the last surface event (**wet powder** above a 31 °F wet bulb);
     the age starts again.
  2. **Corn**: a thaw (no rain) on frozen granular, loose granular or corn that would be the third thaw–refreeze cycle
     within 5 face days; corn while the thaw holds.
  3. A thaw or rain: **wet granular** (powder and packed powder become **wet powder** first). Rain marks the wet.
  4. A refreeze: the surface's skin below −2.2 °C for 2 face hours on wet granular, wet powder or corn. After rain:
     **icy**; otherwise **frozen granular**, which counts a cycle.
  Bare ground has no type; snow on bare ground starts as powder or wet powder.
- **SN-14 v1 (superseded), transitions**, evaluated per face hour in this order, first match wins (T is cell air temperature,
  "thaw" means the hour's melt > 0):
  1. new snow ≥ 0.2 in SWE this hour → **P** (or **WP** if T > 31 °F or phase mixed); age and passes reset.
  2. groomed this hour (SN-23) → **MG** (from FG, IS or LG → **LG** first, then MG the next grooming).
  3. thaw, or rain → **WG** (from P, PP: **WP**).
  4. refreeze: T < 28 °F for 2 hours and the type is WG/WP → **FG** (a crust); and IS if the thaw was ≥ 2 hours
     (a glaze): **IS**.
  5. spring cycle: the third thaw-refreeze in 5 days on FG/LG → **CO** while the daytime thaw holds; CO refreezes to
     **FG** overnight.
  6. traffic: passes ≥ `Pacing.PackedPasses = 200` on P → **PP**; passes ≥ `Pacing.HardPasses = 800` on PP/MG →
     **HP**; traffic on FG/IS → **LG** at 200 passes.
  7. groomed many times with no new snow (≥ 5 groomings) → **HP**.
- **SN-15 v2, the powder thresholds by aspect** (approved with plan v2; owner decision 2026-11-13). The table stays
  the game's rule, as a pattern the snow energy must show: CI checks that the thresholds fall from north to south on
  both sides and stay within 3 °F of the table's spread. The energy, not a lookup, decides when a cell's powder turns.
- **SN-15 v1, the powder thresholds by aspect (owner's ideas doc).** For rule 3 on a **P** cell the thaw test uses
  the owner's by-day thresholds instead of the hour's melt: powder stays powder while the air is below **42 °F N,
  40 NE, 36 E, 30 SE, 28 S, 32 SW, 34 W, 38 NW** by day and 32 °F at night (interpolated by aspect). This is the
  rule the player feels on a sunny day; the SWE physics (SN-09) still melts what melts.
- **SN-16 v3, quality (task 4.07 PR B1, owner 2026-11-17)).** v2's type base × age term, then × (1 − 0.0003 per pass, floor 0.5) with the
  passes since the last grooming or powder reset, then × (1 − 0.3 × moguls) for the bands below a trail's posted band
  only (experts like moguls; GU-07 reads it by band, per segment). Worlds without trails or snow keep the 900
  stand-in. In numbers: per pass `Pacing.QualityPassTenths = 3` tenths of a ‰, floor `Pacing.QualityPassFloor =
  500 ‰`; moguls `Pacing.QualityMogulPermille = 300 ‰` × moguls ÷ 255. The words stay v2's: Excellent from 0.8, Good
  from 0.6, Fair from 0.4, else Poor.
- **SN-16 v2 (superseded by v3), quality** (task 4.07 PR A2, owner 2026-11-14) (approved with plan v2): the type's base (`Pacing.QualityBase`, the v1 table) × (1 − 0.004
  per face hour of age, floor 0.6), with the age in face hours (WX-22 v2). The traffic and mogul terms arrive with PR B.
  The cursor reads it as a word: Excellent from 0.8, Good from 0.6, Fair from 0.4, else Poor.
- **SN-16 v1 (superseded), quality** per cell: the type's base quality × age and traffic terms: base **P .96, PP .90, MG .94,
  HP .68, IS .16, CO .84, FG .42, LG .64, WG .50, WP .78** (MapLibre's table, kept); × (1 − 0.004 per face hour of
  age, floor 0.6); × (1 − 0.0003 per pass, floor 0.5); moguls ×(1 − 0.3 × moguls) for the under-advanced bands only
  (GU-07 reads it by band).
- **SN-17 v4, moguls** (task 4.08 B2a, owner 2026-11-26, plan v9 decisions 1, 3, 6 and 8 after the realism review,
  p4-08-findings round 6; Pacing v18). v3 with four changes:
  - **the slope along the trail** (MR2): steepness reads the 8 m cell's natural grade in the direction the trail runs
    there (its centreline ±10 m, `TrailSnowLayout.DirX/DirY`), not the fall line, so a traverse or cat track across a
    steep face stays nearly smooth: skiers don't turn there. Wear still reads the fall line (SN-24).
  - **from 20 %, slowly** (decision 3): 0 under `MogulGradeMin` 20 %, rising to `MogulSlowPermille` 250 at
    `MogulGradeSlow` 30 %, to 1000 at `MogulGradeFull` 50 %, to `MogulSteepPermille` 1500 at `MogulGradeSteep` 80 % and
    held. Real fields do form on blue runs, rarely on greens; what's drawn there is small (0.2 m at 25 %).
  - **the harder the snow, the slower** (decision 8, owner: "the harder the snow, the slower the moguls to form"), per
    mille: powder, wet powder, corn `MogulPowderPermille` 2000; loose and wet granular `MogulGranularPermille` 1500;
    machine made and packed powder `MogulPackedPermille` 1000; machine groomed `MogulMachineGroomedPermille` 700; hard
    packed `MogulHardPackPermille` 250; frozen granular `MogulFrozenPermille` 150; icy `MogulIcyPermille` 50.
  - **new snow fills by depth** (decision 6, MR7): each hour takes 255 × the hour's new snow ÷ `MogulBuryMm` 300 mm off,
    rounded, at least 0, so 6 in halves a full field and 12 in buries it, the same in one hour or twelve (v3's
    proportional fill compounded hour by hour: 12 in at an inch an hour left a third).
  The finish (a quarter on the corduroy), the width share, grooming and `MogulsPerKPasses` 6500 stay v3's. How big a
  field is drawn (spacing and height by the pitch, a natural tile) is the look's: snow-rendering-design §4.2.
- **SN-17 v3 (superseded by v4), moguls** (task 4.08 B2a, owner 2026-11-26, plan v8 decisions 1-5). A fine cell's moguls (a
  byte, 255 a full field) grow with each hour's passes (SN-24 v3) × `MogulsPerKPasses` ÷ 1000 × three factors, each per
  mille, the growth telescoping over the cell's pass count so no fraction is lost:
  - **steepness** of the natural ground: 0 under `MogulGradeMin` 30 %, rising to 1000 at `MogulGradeFull` 50 %, then
    to `MogulSteepPermille` 1500 at `MogulGradeSteep` 80 % and held there;
  - **snow**: soft snow (powder, wet powder, corn, wet granular) `MogulSoftPermille` 2000; hard snow (hard packed,
    icy, frozen granular) `MogulHardPermille` 500; the rest 1000;
  - **finish**: a cell still carrying the groomer's finish (groomed and not yet skied to hard pack)
    `MogulGroomedPermille` 250, else 1000. This answers R19: passes made while groomed now count, at a quarter.

  New snow fills them in proportion: moguls × (1 − new depth ÷ `MogulBuryMm` 300 mm), rounded, so 6 in halves them
  and 12 in buries them. Grooming sets every cell the groomer works to 0; cells it can't reach (too steep for its
  winch, too thin, too deep, or past where a short night stopped) keep theirs.

  `MogulsPerKPasses` is **6500** (owner 2026-11-26, option A): tuned to the game's own traffic, which is light (the drawn
  resort's busiest run takes about 17 passes a cell a day, most runs 0–4), so a busy run left ungroomed is a full field after
  about 3 dry days and quiet runs stay smooth. **Width** (owner 2026-11-26: "more space for same amount of skiers means less
  skiers per cell"): a skier in the bumps works a `MogulTrackMm` 4 m track, so each pass counts 4 m ÷ the lane's width (an
  eighth of the trail's), at most 1: every pass up to about 105 ft wide, three quarters at 140 ft, half at 200 ft. The owner's note: guests will in time avoid runs in bad shape (moguls) and
  take other routes, which spreads the traffic.
- **SN-17 v1 (superseded by v3), moguls.** On an ungroomed trail cell with grade ≥ `Pacing.MogulGrade = 40 %`, moguls += passes ×
  0.0005 per face hour (so about 800 passes make a full field); grooming resets to 0; new snow ≥ 6 in halves them.
- **SN-18 v2, age** (task 4.07 PR A2, owner 2026-11-14): face hours since the last powder reset (0.1 in of water of new snow, SN-14 v2 rule 1) or
  grooming (PR B), to 255.
- **SN-18 v1 (superseded), age.** Face hours since the last new snow ≥ 0.2 in SWE or grooming.
- **SN-32, the Snow conditions info layer** (task 4.07 PR A2, owner 2026-11-14). Shift+0, info view 9. Four families by colour, lighter and
  darker inside each, checked for colour-blind readers: fresh blue (powder #5AA2EC, wet powder #2C74C6), groomed and
  packed teal (#2BB585, #168A5E), hard and icy violet (hard packed #B77AC9, frozen granular #9A4FB0, icy #6E2F88),
  spring amber (corn #F5C04A, loose granular #EDA100, wet granular #C47F00), bare #8B7458. The cursor reads the cell's
  type, depth, water, quality word and age ("Powder 14 in · 1.4 in water · Good · 2 days old"): the water is the drawn
  depth × the cell's density (in tenths of an inch, or mm).
- **A2's rule tests** (task 4.07 PR A2, 2026-11-14). Each SN-13/14 v2 transition runs on one cell through the hour's own
  function (SnowConditionsTests): powder at 0.1 in of new water with the age reset, wet powder above a 31 °F wet bulb,
  a thaw's wet powder then wet granular, two cold hours to a crust (ice after rain), corn on the third cycle within
  five face days (not after rain, not with older cycles); SN-16 v2's quality and SN-18 v2's age cap. SN-08 v2's density
  (SnowDensityTests): new snow 61 kg/m³ at 12 °F and 126 at 33 °F; ten face days from 120 kg/m³ settle a cold pack
  to 235 and a wet one to 434, the water exact and the depth water ÷ density every hour; settling never thins a pack.
  In a whole world (SnowWorldTests): earthwork leaves the snow where it lay (an edit with an hour in flight moves no
  snow; a day later 3 % of a 1 km map lives differently, the farthest 400 m away); a skip to morning and to the next
  third give the same bytes as ticking; an even slope across the bins shows no step you could see; the snow's hour
  allocates nothing once warm (the drift footprint's scratch is kept, was 1.9 KB a windy hour). Nightly: a whole
  season on the 2 km crop, every day's ledger balanced, the managed memory flat.
- **A finding, not changed (task 4.07 PR A2, 2026-11-14):** a thaw on thin snow can split neighbouring cells by about
  1 mm of water. The weather's wet bulb is whole tenths of a degree, so the new snow's temperature differs by 0.05 °C
  between some rows; the melt and refreeze carry that on, and SN-09 v3's faster melt of thin snow triples it (973 µm
  in one December thaw on the test slope, 346 µm without the crumb rule). It's under half an inch of snow on the 32 mm
  pack there, too little to see on the map.

### 4.5 Trails: coverage, open and closed, grooming, wear

- **SN-38, the simulation's trail is the player's trail (Bug Bash 2 BB126, owner 2026-12-16: "grooming should be
  per trail, not per original painted run").** Everything this section and GO keep per trail (cover, the label, open and
  closed, the grooming setting, tonight's order, a push and its level, powder nights, the snowmaking schedule, the gun's
  trail, mowing) is kept per trail as the player sees it on the Trails list: a shaped trail, or what is left of a run
  as its own trail. A painted run shared by two trails is worked as two trails; a trail over two runs is one length
  from its head to its foot, and "a line down the whole run" (SN-22 v6, v7) reads "down the whole trail". Where this
  document says "run" for one of those, read "trail". A whole painted run is known by the run's id as before, so a
  resort with no shaped or split trail behaves byte for byte as it did. A trail's kind, grading and width are those
  of the run that makes up most of its length. Through an edit a trail keeps its state by its id, else by the run it
  starts on, else by the run it is mostly made of; a trail the edit made new starts clean. Skiers and the network's
  edges are keyed by run as before (SI-13).

- **SN-39, who owns the ground two trails share, and the seam between them (task 4.38, owner 2026-12-17).** Where two
  trails' footprints overlap, every shared fine cell (SN-03 v3) belongs to one of them, decided for the pair in this
  order:
  1. A groomed run before a glade or zone (never groomed).
  2. At a merge, a split or a T-junction (one trail ends inside the other and the other carries on), the trail that
     carries on (owner: "the trail parallel to the camera should own the swatch with lower snow, not the merging
     trail"; "Through trail always", whatever the ratings). A trail ends inside another where its centreline, within
     its width (at least 8 m) of either end, enters the other's footprint.
  3. Where both end there (two trails leaving one lift top), the one falling more steeply over its first or last
     30 m: it runs straighter down the fall line.
  4. Where both cross straight through, and after 3, the easier posted rating (green, blue, black, double black; a
     run not yet posted counts as the hardest): "when trails intersect, the lower rated trail becomes the owner of
     the space. I.e. a green cat track should be groomed across a black diamond".
  5. Then the wider, the longer, and the lower id; only a full tie shares by the nearer centreline.
  The owner grooms, pushes and wears the shared ground as its own, so it runs unbroken across or past the other.
  **The seam** ("Grooming of either run should ensure that there is a nice smooth and realistic looking interface
  between them"): when a groom or a push of a trail ends, each of its cells within `Pacing.PushFeatherMm` (2 m) of
  another trail's cells, and worked that night, moves its depth toward the depth of the other trail's nearest cell:
  fully at the line, by less a cell further in, not at all 2 m in, never below the groomer's floor, and not on
  pitches steeper than the machine works. The water comes from, or goes to, the same trail's cells worked that night
  within half the light groom's reach along it, so the trail's total is exact. The other trail's snow is never moved;
  it eases the same way on its own night. Edges onto ground no trail owns are not eased (SN-23's feather does those).
  **Snow stays until a groomer comes** ("When the user changes trail assignments, the snow layer shouldn't change
  automatically. Everytime a groomer passes through the area is when this change should be made"): a new layout
  (a trail drawn, re-rated or re-assigned) keeps every cell's snow by position, as after any edit; only who owns the
  shared cells changes, and the new owner's grooming, with its seam, is what reshapes them.

- **SN-19 v1 (retired (task 4.07 PR B1, owner 2026-11-17)), footprints on cells.** SN-03 v3 gives every fine cell to one trail, so no area
  shares are kept. The old text: each trail's area share per 8 m cell is precomputed from its 250 mm mask when
  built (and per segment, NW-08); coverage, quality and wear use these shares.
- **SN-20 v6, a trail in Push is closed (task 4.37, owner 2026-12-06: "closed until the push is done").** v5's labels
  and v4's switch, with one more reason to be closed: a trail whose grooming order is Push (SN-22 v5) is closed to
  guests from the moment the owner chooses it, whatever its switch and its label, until the push is finished or the
  owner chooses Groom again. Then it opens by its usual rule at once (no wait for the morning). Lists and the card
  read "Closed · being pushed". So all three shifts may work it (GO-03 v3). `GP01`, `GE01`. No new Pacing row.
- **SN-20 v5, a line one groomer pass wide opens a trail (task 4.16 round 3, owner 2026-12-02, finding F4: "Auto
  opening should not require perfect wall to wall coverage").** v3's labels, with one more way to be **Covered**: no
  walk, and the skiable line at least one groomer pass wide (`GroomPassMm`, 18 ft, or the trail's own widest unbroken
  stretch at a row where it is narrower) at every row it crosses. 90 % of the trail's cells covered still counts, as
  before. A line narrower than a pass with under 90 % cover is Marginal. Auto (v4) is unchanged: it opens at Covered
  and keeps a Marginal trail as it was. The card's Cover figure stays the share of cells. A 30 m run with a 7 m line
  (23 % cover) is Covered; with a 4 m line it is Marginal (`TR03`). No new Pacing row.
- **SN-20 v4, the Open / Closed / Auto switch, and the board saved (task 4.07 B1 part 2c; owner 2026-11-19).** v3's
  readiness is unchanged; v4 replaces its "who opens it" and saves the board.
  - **The switch:** every trail and every shaped line has one, *Auto*, *Open* or *Closed* (default Auto; every older
    save opens on Auto). The line's switch wins over its run's, as the posted sign does. It's a field of its own on
    the trail and the line (`"Switch": "auto" | "open" | "closed"` in save.json, save v16, design shape 16), so
    changing it never regrades or redraws a trail. One undoable command switches many trails and lines at once
    (`SetTrailSwitch`); split, join and Edit sections keep it.
  - **What it does:** *Auto* opens a Covered trail and keeps a Marginal one open; *Open* opens anything that isn't
    Bare (how a mountain opens early or hangs on late); *Closed* closes it. **Bare closes a trail whatever its
    switch.** A path is always open.
  - **When:** a switch acts at once, not at the next hour: the game sends a switch-only edit to the worker on the
    network it already built, and the worker reads it per segment (a shaped line can cover part of a run). The
    guests' routes, the lifts' way down (LO-10), terrain capacity and the open count all read it.
  - **The late season** starts only when an *open* trail falls to Bare; a trail the player closed never starts it.
  - **Saved** (sim sidecar v12): the board (per trail by id: open, label, walk, cover, rating), the guests' snow
    table, the late season and its day, and every fine square's snow (`FineSnowCodec`: per 8 m block and plane, all
    zero, one value, runs or cell by cell, with a check). A reopened world's board is live at once, so it hashes and
    routes as the one that saved; the fine snow waits for the game's trail layout and the game's clock waits with it
    (a minute at most, or until the layout fails). The same layout takes every square back exactly; a changed one
    keeps the blocks it shares and seeds the rest from the 8 m snow, and a block that doesn't add up to its 8 m cell
    is seeded again and counted. An older sidecar seeds the trail snow from the 8 m snow, as before.
  - *The grooming setting moves to task 4.25 (Autopilot and priorities); until then runs groom nightly and glades
    and zones never, closed trails included.*
- **SN-20 v3, readiness from a skiable line (task 4.07 B1 part 2b; owner 2026-11-18 and 2026-11-19).** Replaces v2's
  covered shares. A **fine** trail cell (SN-03 v3) is *covered* when its depth is at least `Pacing.CoverGradedMm =
  152` (6 in) on a graded trail or `Pacing.CoverNaturalMm = 305` (12 in) on a natural one (task 4.29: SN-36 adds the
  trail's grass to both; a new trail needs the same). Every face hour, after
  the hour's snow, wear and grooming, the game walks each trail from top to bottom in rows one fine cell deep; a
  row's covered stretches count when at least `Pacing.LineWidthMm = 1219` (4 ft) wide (or the row's whole width, if
  narrower). A row is **reached** when one of its stretches overlaps a reached stretch of the row above (within one
  cell); a row with none is **walked** (its depth down the trail is added to the trail's **walk**), and the line
  starts again at the next reachable stretch. Where the trail's **own shape** breaks the line (found once per layout
  with every cell covered: near a join or a bend a row holds only scattered cells, or shifts aside), the line restarts
  without a walk, so only bare snow walks (finding B2b-3). The labels:
  - **Covered:** no walk, and at least `Pacing.ReadyCover = 900 ‰` of the trail's own fine cells covered;
  - **Marginal:** no walk but less covered (many bare patches, skiable all the way down); in the **late season**
    also a trail with a walk of at most twice the day's walk tolerance, shown "Marginal · walk N ft";
  - **Bare:** no covered cells, or any other walk. It can't be skied top to bottom.

  **Who opens it** (replaced by SN-20 v4's switch): every trail is on **Auto**: it opens when
  Covered and stays open while Marginal (owner 2026-11-19: Marginal is still skiable; the guests pay GU-17's penalty).
  **Bare closes a trail whatever its switch.** The board flips at the next hour roll, with the lifts; any change
  calls `GuestBoardChanged()` so the routes rebuild, and raises sim event 38 (`TrailReadinessChanged`). A trail
  without fine cells, and a world without a trail layout (every golden), keeps "ready".

  **The late season** starts on the first face day, on or after the season's calendar midpoint (December 1 + 21
  face days, whatever day the player opened), on which an open trail falls to Bare (sim event 37,
  `LateSeasonStarted`; a January thaw never starts spring). From then the walk tolerance L runs linearly from
  `Pacing.LateWalkStartFt = 60` that day to `Pacing.LateWalkEndFt = 250` on April 1. TM-08's close nudge counts the
  trails open by these labels. The flag is saved since SN-20 v4.
- **SN-20 v2 (superseded by v3), readiness, and who opens a trail (OQ2, owner 2026-11-07: "the game knows, the player decides").** A
  trail cell is *covered* when total depth ≥ `Pacing.CoverGraded = 6 in` on a graded trail, 12 in on a natural one.
  The game rates every trail's **readiness** each face hour: **Ready** (≥ `Pacing.ReadyCover = 90 %` of the area
  covered), **Marginal** (≥ `Pacing.MarginalCover = 60 %`: the white ribbon, some walking), **Bare** (below: it can't
  be opened). The player sets each trail **Open / Closed / Auto** (default Auto: opens at Ready, closes below
  `Pacing.AutoClose = 80 %`); Open on a Marginal trail is allowed and is how a mountain opens early or hangs on late.
  Readiness changes raise TM-12 alerts; a trail that falls to Bare closes whatever its switch. On a Marginal trail
  skiers cross uncovered cells at walking speed (GU-10 × 0.2) and pay GU-17's penalty. A closed trail takes no skiers
  (GU-07). MapLibre's rule (2 cm on 20 % of the area) is changed: it opened grass.
- **SN-21 v2, the snow rating (task 4.07 B1 part 2b).** Each face hour, per network segment and ability band, the
  mean over the segment's fine cells of SN-16 v3's quality with GU-07's taste (experts ×`Pacing.TasteExpert = 1.2` on
  powder or moguls ≥ `Pacing.TasteMogulMin = 64`/255, beginners ×`Pacing.TasteBeginner = 0.5` on moguls or ice);
  uncovered cells count 0, a segment with no fine cells reads the 900 stand-in. It feeds the guests (GU-07 v2), not
  the opening. The trail's rating is the mean of its bands, shown as SN-16's word. The trail summary (types, ice,
  moguls, coverage, **SC**) stays v1's, for the trail card (B2).
- **SN-21 v1 (the summary kept; the rating is v2's), the trail's conditions summary** (for the trail window and the rating 4.07 designs): the share of
  each type over the footprint, mean quality, ice share, mogul mean, coverage; **SC** when no type reaches 50 %.
  Per segment for the network (NW-08).
- **SN-22 v6, a push has a level, and the game may refuse it (task 4.37, owner 2026-12-07).** v5 stands. The Push order
  carries its level (Light, Medium or High, SN-23 v8). The game turns a push away, with nothing changed, when:
  - it would move nothing (`SimRefusal.PushNothingToMove`, 8): no pile on the trail or beside it;
  - it is **too thin**: the job would not leave a line a groomer pass wide at the floor down the whole run
    (`PushNeedsSnow`, 7; owner: "Don't allow pushing if it's too thin. Alert the user it needs more snow."). This is
    judged per level, so a Light push of one pile on a bare run is refused where a High push of the same snow, which
    reaches the whole run, may be taken;
  - it is the push the trail is already in (`NoChange`). Another level writes over the job in hand: what was moved
    stays, the rest is read again from the snow as it lies.
  One job a trail a night: a push or a groom, never both (owner: "Trails either get a push or a grooming. Not both
  please."). `TJ03`.
- **SN-22 v7, only a High push is refused as too thin (task 4.37, owner 2026-12-08).** v6 stands but for the too-thin
  rule: found in the game on a bare run with whales on its upper half only, where Light and Medium were refused and
  only an 81-hour High push was allowed. Owner: "we should allow light and medium passes to still work at upper
  portions of the run even if a lower portion isn't ready yet." A Light or Medium push is taken whenever it has snow
  to move; the game tells, before the choice, the share of the run's length it leaves with a line. A High push, which
  reaches the whole run, is still refused when it would not leave a line down it (`PushNeedsSnow`). `TJ03`, `TJ09`.
  - **No weather in a push's promise, and no weather warning (owner 2026-12-08).** The hours and the line a push is
    told at are read from the snow as it lies; melt while the push is under way is not allowed for and the game does
    not warn of it. Found in the game: a High push in a 40 °F thaw laid 13.4 in and lost about 5 in a game day. Owner:
    "Provide no warnings to weather, that's on the user to determine and why we have a weather tool! This is a great
    example of a decision point for the user: plowing the whales down may get your trail open, but also risks the
    trail melting out way faster than waiting a few days."
  - **Two faults found in the game and fixed (task 4.37).** A run groomed overnight still has its push hours told the
    next day (it read "nothing to move"). The too-thin test judges each cell as the push's finish leaves it, against
    the depth the game calls covered (SN-36); judged fully packed against the floor it refused every push on a run
    under 4 ft of powder.
  - **Review round 2's six Medium findings, fixed (task 4.37, 2026-12-08).**
    - The wide nightly groom on pushed snow (SN-23 v9) never takes a cell under the push's floor: a cell gives only
      what it holds over it (R2-P1; 540 cells fell under it in five nights beside lighter natural snow). `TJ12`.
    - The Pushed mark wears off: a marked cell the wide groom finds with nothing to give loses its mark, and a cell
      the spread brings snow to is marked, so a rise is worked as one until it is level and then is ordinary snow with
      the local groom (R2-P2; the mark never went, so storm snow on a once-pushed run was spread wide). `TJ13`.
    - Gun snow no groomer or push has worked is never "the run's own level": a long unbroken bank was read as the
      level and only its ends gave (R2-P3; a 78 in bank over a bare run's upper half stayed 78 in, now 36 in). `TJ17`.
    - The push hours are kept current between plans: while a night is under way, each hour's first snapshot reads
      again the estimates of trails not in Push whose mean water moved 0.25 mm or more (four trails a time at most,
      about 2 ms), and every trail's once after a reload (R2-G1). `TJ16`.
    - A push nobody can work is told on its row (`GroomView.PushStuck`, a bit of `Push`): no groomer, no way to it, or
      every shift's crew pinned to none; a shift on Auto crews itself, so it is not stuck (R2-G2). The words on the
      screens come with them. `TJ15` (no test of the no-route case).
    - A push keeps the share of the run it was told to leave with a line (`PushLine` in Push; one byte a trail in the
      v18 push block, in the hash), so a partial Light or Medium push says so while it is worked and after a reload
      (R2-G3). `TJ14`. Also: a push task with no figures in its cells ends at once (R2-G7).
- **SN-22 v5, Groom or Push, and only the owner starts a push (task 4.37, owner 2026-12-06).** v4's settings and
  priority stand. Beside them each trail is in **Groom** (the default: its setting decides when it is tilled) or in
  **Push** (the groomers push it, by its priority, in every shift, until the push is done; its setting is kept and not
  used meanwhile, "Unless it's snowing" included). Push is the grooming order `Push` (a simulation order: not a design
  change, no undo step, saved with the simulation); choosing Groom takes it back. When the push is done the trail is
  in Groom again by itself (event `PushFinished`). **Autopilot never starts a push**: it tills a trail with piles as
  any other, says what a push would take (GO-14 v4) and warns when piles keep a trail closed (GO-10's
  `WhalesBlockOpening`, now under every setting). v4's "pushes a whale once cured, or at once on a High trail or when
  the push would open a closed one" is gone, and so is the hidden carry-over order: an older saved state's is dropped
  on reading (owner 2026-12-07: older saves need no care).
- **SN-22 v4, the grooming setting (task 4.25, owner rounds 1–4, 2026-11-19).** Per trail and shaped trail: *Autopilot*
  (a run's default), *Every night*, *Unless it's snowing tonight*, *Only when I order*, *Never* (a glade's and zone's
  default), with a priority *High*, *Normal* or *Low*. Saved as *Default* until the player picks (save v17), so a run
  later made a glade follows its new kind. The sim takes each run's setting as the player sees it on that run: its
  shaped trail's at the run's middle, else the run's own. Split, join and reshape keep it. **Autopilot** tills a trail
  skied since its groom, with 2 in of new snow (`GroomNewSnowUm`) or icy; keeps the powder on a trail of
  `GroomPowderGrade = 35 %` or steeper once 4 in fell (`GroomPowderKeepUm`); pushes a whale once cured, or at once on a
  High trail or when the push would open a closed one (SM-05 v2). A held schedule (Every night, Unless snowing, When
  ordered, Never) is never overridden: Autopilot only warns (GO-10). Replaces v3's *Groomed nightly* default.
- **SN-22 v3, the grooming setting's defaults (task 4.07 PR B1, owner 2026-11-17), Q3).** The settings are SN-22 v2's: *Groomed nightly*,
  *Groom unless it's snowing tonight*, *Groom when ordered*, *Never*. A run defaults to *Groomed nightly*, a glade or
  zone to *Never*, for new trails and old saves alike; *unless it's snowing tonight* is the player's choice. Every
  trail's open switch defaults to Auto (SN-20). *(Its "Groomed nightly" default is replaced by task 4.25's SN-22 v4,
  Autopilot, owner 2026-11-19.)*
- **SN-22, the grooming setting (new trail attribute, NT29).** Per trail: *Groomed nightly*, *Groom when ordered*,
  *Never* (glades and zones default to Never). Saved in the design (a bump, §12). The groom direction is the
  trail's centreline direction (SH-05 derived).
- **SN-23 v2, grooming (owner, 2026-11-07: "grooming packs it down and evens it out, locally").** During the night
  (TM-06), each trail set to groom is groomed at a keyed hour within `Pacing.GroomWindow = 8 PM–6 AM` (later the
  groomer fleet's route; corduroy appearing everywhere at 10:00 sharp was the robot tell), in its fine tiles (SN-03):
  1. **Local smoothing, not a trail-wide average.** A pass is a rolling redistribution along the centreline: at each
     station, depth within a window of `Pacing.GroomReach = 50 ft` along the trail and the full width across it is
     moved toward the window's mean by `Pacing.GroomBlend = 70 %` of the difference, conserving SWE inside the window
     (a blade carries snow a few metres, not up the hill); computed with running sums along the centreline, O(cells). So the top of a trail stays deeper than its bottom and a
     sunny lower pitch still melts out first, but **at any one station the two sides of the trail end the night at
     about the same depth**; one pass doesn't erase a day's differential melt, nightly grooming nearly does. Whales
     and berms are spread by the same rule, so a whale feeds its own neighbourhood (SM-05), not the far end of the
     run. A thin trail opens sooner because its bare strips are filled from beside them (SN-20).
  2. **Packing:** every groomed cell's density rises toward `Pacing.GroomedDensity = 25 lb/ft³` (400 kg/m³) by
     `Pacing.GroomPack = 60 %` of the gap per pass, SWE unchanged, so **the depth reading drops** (fresh 8:1 snow loses
     about half its depth) while the water in the trail is the same.
  3. Cells go to **MG** with age 0, passes 0, moguls 0.
  A groomer can spread a whale at any age (SN-27 v2: a green push sets up harder), but not snow deeper than
  `Pacing.GroomMaxDepth = 10 ft`.
  Animated groomers are Later; the night shows them driving (Presentation only).
- **SN-23 v3, which trails are groomed (task 4.07 PR B1, owner 2026-11-17), Q5).** A Bare trail is skipped (nothing to push); Marginal and Ready
  ones are groomed on any night their setting says. *Unless it's snowing tonight* reads the evening forecast once
  (WX-43) and stores the night's decision, so the physics never reads the forecast. *When ordered* is a one-night
  order (command 36). Each trail's keyed hour is drawn from its id inside the window. *(The keyed hour is replaced:
  see SN-23 v4.)*
- **SN-23 v4, the groomer's floor (task 4.07 B1 part 2a, owner 2026-11-18: a groomer on snow too thin or too narrow
  "would tear the trail to mud").** A fine cell under `Pacing.GroomMinDepthMm = 12 in` (305 mm) of depth, or over
  `GroomMaxDepthMm = 10 ft`, isn't worked, nor any cell of a station (one fine cell of distance along) whose workable
  strip is narrower than `GroomMinWidthMm = 13 ft` (3,962 mm); draft numbers the owner tunes in the demo. The window's
  mean is over the workable cells only, and the trail's total water is kept exactly (the rounding spread back over the
  groomed cells). Five groomings in a row (`GroomsToHard`) make **HP**; new snow (P, WP) resets the count.
  **Strength** (task 4.25's light and heavy, owner 2026-11-19): a pass carries its reach, blend and pack. **Heavy** is
  the reach of 50 ft at 70 % above; **light** is `GroomLightReachMm = 15 ft` at `GroomLightBlend = 30 %`, packing as a
  heavy pass does. **When** is task 4.25's (shifts, Autopilot, owner 2026-11-19: "Yes, split it"): GO-03…GO-09 (4.07's nightly
  8 PM pass and its `GroomStartHour` went with it). **Bare
  trails:** a light groom skips a Bare trail; a heavy push may work one, because pushing whales is how a gunned trail
  first gets a skiable line (2b brings readiness; until then no trail counts as Bare). Fine-cell flag bit 5 is
  reserved for SN-27 v2's green push.
- **SN-23 v5, a push leaves an even thickness (task 4.16 round 2, owner 2026-12-01: "A grooming push should smooth the
  snow out to an even thickness, it currently does minor smoothing").** As v4 for a till. A **push** works every cell
  in its band: any depth (the 10 ft limit is a till's) and the thin and bare ones too (the 12 in floor is a till's), so
  a whale's snow spreads onto the snow beside it; its reach is `GroomReachMm = 200 ft` (60,960 mm) along the trail and
  its blend `GroomBlend = 100 %`, so every cell takes the mean of the trail's full width within 100 ft each way. The
  snow a push brings into a cell comes at the groomed density. A 15 ft whale 40 ft long across a 2 ft run falls to
  4.2 ft, the snow beside it rises from 2 to 4.2 ft, and each station is one depth across (`TS31`).
- **SN-23 v9, a push is a job fixed when it is chosen, and the nightly groom evens what it leaves (task 4.37, review
  round 1; owner 2026-12-07; Pacing v20).** v8's levels and reach stand; what gives, when it is read and the last pass
  change.
  - **Fixed at the order.** "The push should be set from the start. Any snow that falls or snow that is made after the
    push in that area should be added on top of the original pushes finished product." When Push is chosen the snow is
    read once (`PushPlan`) into a figure a fine cell: the water it gives or gets. The crews work those figures hour by
    hour (`PushWork`); snow that arrives later is not moved and is offered as a push of its own when this one is done.
    The same push worked in one go or in slices ends the same, cell for cell.
  - **Only piles give.** A pile is snow standing more than 1 ft (`PushPileRiseMm`) over the run's own snow at its row
    and over the push depth; it gives down to that level. The run's own level is the lower quartile of the depths
    across each 8 rows and then along the run two heavy reaches each way (`PushNatural`), so the natural trend, more
    snow higher up, stays where it is (owner: High "keeps the natural trend"). The run's own snow never gives, and the
    snow a push has just laid is never taken back under the floor (it was: review round 1, D4 and P6).
  - **Each row takes from the piles nearest it**, every row and cell of that pile giving its share, so a pile comes
    down evenly; the haul priced is that pile's mean distance.
  - **The last pass** spreads what is then left of the piles as an even layer on top of the snow that is there: over
    the whole run with High; under a reach, over the reach and then half of it, so a Light push leaves "a gentle rise".
  - **The nightly groom on pushed snow** (owner: wide only on snow a push has worked; "two weeks" of real life = five
    game nights, TM-07). A push marks the cells it worked (`FineSnow.Pushed`). The light groom works a marked cell
    however deep it stands (a pushed rise over the 10 ft limit stood for good: review round 1, M2). When a night's
    groom of the trail is done, every marked cell gives `GroomPushedBlend = 800` ‰ of what it holds over the mean of
    the groomable snow within `GroomPushedReachMm = 182880` (600 ft: 300 ft each way), evenly onto that snow, over the
    trail's whole width at once (`GroomPushedSpread`; not pass by pass, where a band evened only itself: M8). Snow no
    push has worked keeps v2's local groom (15 ft, 30 %) and never gives this way. New gun snow that lands or slumps
    onto a marked cell takes the mark away: it is a raw pile again and needs its push. A push's own snow that slumps
    stays pushed snow (from worked snow onto bare ground or worked snow; from a pile in hand onto snow that push has
    worked), so a pile settling during its push leaves no ridge the groom cannot touch. Measured in the game's own
    nights (`TJ06`, `TJ08`, `TJ07`): the rise a Light push leaves of a 13 ft whale, 85 in, is 43 in after the first
    groom and 24 in on the fifth morning; of a 26 ft whale, 165 in to 47 in; a raw 6.5 ft pile nobody pushed stays
    (78 in to 76 in).
  - **Then the seams** (task 4.38): a groom or push of the trail, once done, eases its edges into the trails it meets
    (SN-39's seam).
  - **Kept:** the figures in the fine cells' three machine bytes, the giving cells marked (`FineSnow.PushPile`, flag bit
    7; `Pushed` is bit 6), and each trail's level, price, minutes told and marks in a block of their own after the
    gun block: **sidecar v18** (fixture `TestData/formats/v18-sim`). An older state's push order is dropped.
  - **The numbers** are Pacing rows since v20: `PushMediumReaches = 3`, `PushReachTopPermille = 1500`,
    `PushFeatherMm = 2000`, `PushPileRiseMm = 305`. A split row's ribbon is its unbroken stretch at the centre line
    (`RibbonStretch`: review round 1, P13). An estimate reads the run's own level once for the three levels, by
    selection, and every 8 m cell's grade is kept (review round 1, P12: three levels in 0.2 to 0.5 ms for a run of
    31,744 fine cells; it was 1.4 to 4.2 ms a level).
  `TJ01` to `TJ10`, `TP07`, `TP09`, `TP10`, `TP11`.
- **SN-23 v10, deep snow, worked snow and the till's floor (Bug Bash 2, BB41 BB54 BB55 BB57 BB58; owner
  2026-12-10).** v9 stands, with these changes:
  - **Deep snow gives, whatever made it (BB41).** v9's "only piles give" means any snow standing more than
    `PushPileRiseMm` over the run's own level, gun pile or weather drift alike: the game keeps no record of which snow a
    gun made, and the screens call both "deep snow". The run's own level still never gives.
  - **Snow a push has worked is no pile once that push is over (BB55).** A cell marked `Pushed` gives nothing to a new
    push and counts for no pile on the Grooming tab, so the gentle rise a Light push leaves is the nightly groom's to even
    and does not offer a second push. Gun snow landing on it takes the mark away, as in v9. A push in hand that changes
    level reads its own worked snow as it lies.
  - **The till keeps the floor (BB58, review round 1 M6).** v2's pass evens water, so a dense cell beside light snow
    was given less water than held it at the 12 in floor. A till never takes a cell it works under `GroomMinDepthMm`:
    the cell keeps the water that holds the floor at its own density, and the packing stops at the floor (as a push's
    does, D4). Every worked cell stood at the floor, so the trail's water stays exact.
  - **Accepted and pinned (M7, M8):** the step where a run's round end stops (about 2 in in review round 1) and the
    evening where a run narrows (12 in over 100 ft against 8 in in one pass then; 13.1 in either way since v9's wide
    spread, after a Light push and a week of nights) stay, with a test that fails if either grows (over 14 in, over 3 in).
  - **"Piles keep this run closed" (BB54, G12)** is told from the trail itself: closed by the snow board, a pile on it,
    and a whole-run push would lay the line, whatever its setting, order or the night's weather; not for a trail in Push.
  - **GO-05 stands for a push (BB57, M23):** a push chosen after the day shift waits for the night crew; the run is
    ready by morning either way.
  - **A run several trails hold is groomed whole (BB102, owner 2026-12-11).** The worker grooms and pushes by run, and a
    run took the grooming of the trail on its middle, so a stretch Edit run gave another trail was never groomed or
    pushed by that trail. Now a run is worked by the most of every trail that holds part of it (`TrailGrooming.Most`:
    Every night, Unless snowing, Autopilot, When ordered, Never; the higher priority), and an order from the Grooming
    tab goes to every run the trail holds part of. Such a run is groomed or pushed whole, the other trail's part too:
    the owner's choice over working each stretch apart.
  `BB42`, `BB54`, `BB55`, `BB58` tests (Core); `BB102` in `TrailLineTests`.
- **SN-23 v8, a push has a level: Light, Medium or High (task 4.37, owner 2026-12-07: "more of a moving average approach
  to make it smoother ... users should be able to choose how aggressive their push is (and how much time and resources
  to put into it)"; approved 2026-12-07: "Looks correct.").** The level is the push's **reach** along the run:
  Light 200 ft (`GroomReachMm`), Medium three times that (600 ft, `PushMediumReaches`), High the whole run. v7's
  floor, push depth, givers and strip stand, and High is v7's rule. Under a reach:
  - a row takes snow only from piles within twice the reach, and only rows within the reach of snow to give are laid;
  - a row's strip is a share of its own width that falls with its distance from the nearest snow: the whole width out
    to half the reach, narrowing evenly to a groomer pass at the reach's end (the share at the snow is the largest the
    snow fills, 150 % at most: `PushReachTopPermille`); rows that share snow (no gap wider than the reach) share it;
  - the strip's edge eases off across the run over about 6 ft (`PushFeatherMm`: steps down from the push depth), under
    every level;
  - a pile gives row by row and cell by cell in proportion, so it comes down evenly as the work goes;
  - the last pass (`PushEven`) evens what stands at the floor or over by a moving average over the reach and then half
    of it (a pile left by a Light push is a rounded rise, which the owner allows: "nightly grooming will slowly even
    this out"); with High, over the whole run ("a uniform depth throughout");
  - the price counts the last pass too: the snow that leaves its row and how far it goes (`PushEvenMl`).
  Autopilot never pushes (SN-22 v5). Snow is taken from the trail and the pass beside it only, as v6. `TP07`, `TP08`,
  `TP09` (a push worked in slices ends where the same push in one go ends); pictures `PushPictureDump`. No new Pacing
  row (v9 makes them Pacing rows). The level in the order: SN-22 v6; the three estimates: GO-14 v5.
- **SN-23 v7, short of snow a push lays the same share of every station's width (task 4.37, owner 2026-12-06: "spread
  what is there into a width of acceptable depth ... a function of overall trail width at a given station").** v6's
  floor, push depth, givers and evening stand. The laying's target changes: one **strip**, the same share of each
  row's own width, centred, and that share is the largest (in thousandths) the snow to give can fill; 1000 is the
  whole width. Never narrower than v6's ribbon (one groomer pass), which is still laid first, the whole length, so
  the trail has a line early; with too little even for that, the ribbon goes as far from the biggest pile as the snow
  reaches (as v6). A 200 ft stretch so gets a wider strip than a 60 ft one, where v6 filled rows whole near the pile
  and left a bare ribbon far from it. The pile's own rows keep the push depth where they stand. `TP01`, `TP05`, `TP06`;
  pictures `PushPictureDump`. The finishing heavy till evens what stands over the floor, as v6. No new Pacing row.
- **SN-23 v6, a push lays the snow at the groomer's floor, a ribbon first (task 4.16 round 3, owner 2026-12-02,
  finding F6: "A push should flatten snow across a trail as wide as possible down to a minimum viable depth for snow
  grooming. It is ok if a push takes many many hours ... If pushing only gets a single groomer pass at an acceptable
  depth, then so be it.").** A till is v4's. A **push** has two parts.
  - **Laying (`PushRun`).** The *floor* is the groomer's 12 in (`GroomMinDepthMm`) or the trail's cover need (SN-20,
    up to 15 in on an ungraded, grassy run), whichever is deeper; the *push depth* is a tenth over it
    (`SimWorld.PushDepthPermille = 1100`), so the first thaw doesn't put laid snow under the floor. Every cell gives
    what it holds over the push depth (at its own density, or the groomed density if it is lighter). So does the snow
    in fine cells no trail owns within one groomer pass of the trail's edge (a gun's snow that landed just past the
    paint). Every cell under the floor is filled to the push depth at the groomed density. First each row's
    **ribbon**, its centre-most cells spanning one groomer pass (SN-20 v5's width), outward along the trail from the
    row with the most to give; then the rest of each row, centre-out, outward from that row again. A receiving row
    takes from the nearest rows that have snow to give (the lower row first on a tie). Cells it doesn't reach are
    untouched, and every µm of water stays.
  - **Evening.** What each slice of work has left after the laying lowers the piles where they stand: the snow
    more than `WhaleRiseMm` over the trail's mean depth is evened as v5 did (the full width, 100 ft each way, only the
    snow at or over the floor, so the ribbon isn't smeared back under it), a stretch at a time centred on the
    tallest pile's nearer edge (a pile is worked down from its edges, where there is lower snow to push it onto),
    and part way when the slice's work is short of the stretch's. So every hour of a push shows on the snow. (At
    first the evening came only when the whole push was finished, and a push longer than a night never was: three
    nights of "Push" left the piles standing in the review pictures of 2026-12-03.) When the push is finished the
    whole trail gets one last pass. A cell a push works again within 16 h is the same night's grooming (SN-14's
    count is one a night, not one an hour), and a push's slices add up to its pieces exactly, so it finishes.
    A 22.6 h push with one groomer: 17,300 m³ of pile, 6,700 m³ after the first night, none after the second (`GP02`).
  - **Work and hours.** The work is the snow moved × (100 ft + its haul) ÷ 100 ft, in yd³ at the groomed density: a
    groomer's `GroomPushYd3` an hour holds for a 100 ft push, and a longer haul takes in proportion. The plan reads
    it from the snow with the same routine that does the work (nothing moved), so the hours shown are the hours
    worked. A push has no 24-hour cap (the plan counts up to 500 h); each slice of work lays the nearest part, the
    next shift reads the snow again and carries on, and a push begun stays on the list until it is finished
    (`GroomOrder.PushOn`, the worker's own; a trail's order byte, so no format changes). The row, the trail card
    and the plan line say "Push · about 31 h · 3 nights" and "23 h of pushing carries on"; a push still going isn't
    listed as work that "won't" be done.
  - A whale 30 m long and 4 m deep on a bare 30 m run 760 m long: Bare becomes Covered at 53 % cover, a 6 m ribbon
    260 m up the run and the full width by the pile, 22,800 yd³·haul, about 23 groomer hours (`TP01`–`TP04`, `GP01`).
- **SN-30 v2, a packed base lasts (task 4.07 PR B1, owner 2026-11-17), Q2).** As v1, but `Pacing.PackedMeltFactor` applies only to
  **packed fine cells**: ones groomed or skied since their last powder reset. Naturally settled snow, dense or not,
  melts as A1 calibrated it, so the mountain's snow away from the trails doesn't move.
- **SN-30 v1 (superseded by v2), a packed base lasts (owner).** Two effects make groomed and skier-packed snow outlast loose snow under the
  same weather. (a) Melt removes SWE (SN-09), so **an inch of melt takes 2½ in of depth off a 400 kg/m³ base and 10 in
  off 100 kg/m³ powder**: this falls out of SN-02 with no extra rule. (b) A dense pack holds less air and sheds less to
  wind and sun: the SWE melt and sublimation of SN-09 and SN-12 are multiplied by `Pacing.PackedMeltFactor =
  clamp(1 − 0.25 × (ρ − 200) ÷ 200, 0.75, 1)` (1 at ≤ 200 kg/m³, 0.75 at ≥ 400). Without grooming or traffic every
  trail melts out at the same pace; with them the groomed base is the last snow standing. (Tuned at 4.07.)
- **SN-24 v3, wear (task 4.07 PR B1, owner 2026-11-17)).** As v2, on SN-03 v3's lanes: every fine cell in a lane gains that lane's count for
  the hour (each skier in the lane crosses each of its cells; no area share, SN-19 is retired) and loses its SWE
  wear; moguls grow by SN-17 v4 (from 20 % along the trail, by the snow's hardness, at a quarter on a groomed finish). The counters start each hour at zero.
- **SN-24 v2 (superseded by v3), wear.** A skier finishing a segment increments that **segment's hourly pass counter per lateral band**
  (`Pacing.WearBands = 8` across the width; the band is GU-16's lateral offset), O(1) per tick. At the face-hour step
  the snow system applies the hour's counts to the segment's cells in one banded pass: each cell gains passes by its
  band's count × area share × (segment width reference 100 ft ÷ actual width) and loses SWE **0.0002 in per pass ×
  clamp(grade ÷ 20 %, 0.5, 2)** (MapLibre's 0.005 mm, kept, with its slope factor). So a skied-in lane and a mogul
  field have 1 m edges from the band counts, while the per-tick work is O(segments finished) and the per-hour work
  O(fine cells) inside BG-02. Passes are integers (SI-07). Wear is per *visible* skier, tuned so a popular run shows
  it (owner, 2026-11-07).
- **SN-25, snow on water.** New snow on an ice cell goes to the lake's snow-on-ice (LK-05); on open water it is a
  ledgered sink.

- **SN-34, a trail's surface cause (task 4.07 PR B1, owner 2026-11-17), WX-52).** Each trail keeps the event that last changed its most
  common type (rain on snow, a refreeze, a grooming) with its day, for the trail window's line ("Icy since the rain on
  Day 18 · two groomings to Machine groomed"). The recovery count reads SN-14 v3: icy and frozen granular need two
  groomings, LG one.

- **SN-35, a trail's grass (task 4.29 PR A, owner 2026-11-23: "Once a trail opens, the tall grass is usually killed
  over the winter beneath the snow. But obviously grass can be tall and grow all summer").** Each trail has one grass
  height, 0–1000 ‰ (0 bare earth, 100 mown, 500 long grass, 1000 brush). Per layout trail, by trail id.
  - **A new trail** starts at `Pacing.GrassNewNaturalPermille = 500` when natural (the meadow it was cut through) and
    `GrassNewGradedPermille = 0` when graded (the earthwork stripped it and it was seeded). So does every trail of a
    save older than sidecar v15.
  - **It grows** `GrassGrowPermilleDay = 7` ‰ a face day from April 1 (`LabelCalendar.April1FaceDay`) to September 30,
    on any day the trail is bare: under `GrassBareCoverPermille = 100` ‰ of it covered (SN-20 v3's cover share). Snow
    keeps it from growing, so a late melt means a shorter summer. A summer adds about 450: mown grass (100) is long
    again (about 530) by October; a new natural trail left unmown and unskied is at about 850 after a year and brush
    after two.
  - **A winter kills it.** Each face day the trail is *packed* (open on the board at the hour's flip, or groomed that
    night) counts. At the first face day on or after April 1 the trail is bare, the winter just gone acts once: with at
    least `GrassKillPackedDays = 5` packed days the grass drops to `GrassKilledPermille = 100` (packed snow killed it);
    with fewer it keeps `GrassKeptPermille = 800` ‰ of its height (loose snow only flattened it); a kill never raises
    it (a seeded trail stays at 0). The count then starts
    again. Acting at the melt, not at the season's end, keeps the order right whether or not the player ever closed the
    mountain (TM-11 v2's switch).
  - **Saved** (sim sidecar v15): per layout trail by id, the height, the packed days this winter and whether this
    year's winter has acted and its mowing is done. A layout change keeps each trail's state by id; a trail new to the
    layout starts as a new trail.
- **SN-36, grass raises the snow a trail needs (task 4.29 PR A, owner 2026-11-23).** SN-20 v3's cover depth becomes a
  base plus the grass: graded `Pacing.CoverGradedMm = 152` (6 in), natural `CoverNaturalBaseMm = 229` (9 in; rougher
  ground under it even mown), plus `GrassCoverMm = 152` (6 in) × height ÷ 1000. A new trail needs exactly what it did
  before (graded 6 in, natural 9 + 3 = 12 in); a natural trail kept mown needs about 9.6 in, one left long and unskied
  for a year about 15 in. Everything that reads the cover depth follows by itself: the Covered / Marginal / Bare label,
  the skiable line, the cover share, the snow rating's uncovered cells, Auto's opening, grooming's *Too bare*. The
  groomer's own floor (SN-23 v4, `GroomMinDepthMm`) does not change.
- **SN-37, mowing (task 4.29 PR A, owner 2026-11-23: a setting, not a fleet).** Per trail and shaped line, *Mowing*:
  *Off* (default; every older save opens on Off) or *Every autumn*. Saved in save.json (`"Mowing": "off" |
  "every-autumn"`, save v18, design shape 18); one undoable command sets many trails and lines (`SetTrailMowing`); a
  shaped line's setting wins over its run's, as the switch does; split, join and Edit sections keep it.
  - From the first face day on or after September 15 (`Pacing.MowDay` days after October 1) until the trail is first
    covered, an *Every autumn* trail not yet mown this label year is mown at that face day's start: its grass drops to
    `GrassMownPermille = 100` (never up). It is mown once between one spring and the next, so a trail mown in late
    September isn't mown again in October. Switching it on in a bare October mows it the next face day; a trail
    already under snow waits for next year. A trail built after April 1 has no winter to come before its summer.
  - **The cost** is a contractor's: `MowUsdPerAcre = $45` × the trail's area, once a year. An estimate until the economy
    task (no bank), as GO-06's labour is.
  - Mowing a trail in June isn't offered: the setting mows once, in autumn, when it counts for the opening.

### 4.6 Machine snow (the output of §8)

- **SN-26, deposit.** Guns write SWE into the fine field (SN-03) each tick (SM-03); the density is SN-03's; the cell's
  type becomes **LG** (loose granular, machine snow) until groomed, then **MG**.
- **SN-27 v1, whales.** Managed depth is capped at `Pacing.WhaleMax = 26 ft` (8 m, owner 2026-10-02); deposit above
  the cap spills to the lowest neighbouring cell. A whale cures for `Pacing.WhaleCure = 12 face hours` before a groomer
  may spread it (SN-23). *(Superseded by v2.)*
- **SN-27 v2, whales (task 4.25, owner 2026-11-19).** As v1 (`WhaleMax = 26 ft`, the spill to the lowest neighbour). A
  whale is snow standing more than `Pacing.WhaleRise = 3 ft` above the trail's local mean (one number, shared by SM-05
  and 4.25's push jobs). It cures for `Pacing.WhaleCure = 12 face hours`, but **curing is optional**: a groomer may
  spread a whale at any age. Snow pushed before it has cured (**pushed green**) flags the cells it lands in (fine-cell
  flag bit 5): they set up as **HP** rather than MG, and their quality is multiplied by `Pacing.GreenPushQuality`
  until the next grooming clears the flag. The player may schedule a push for a later night to let a whale dry longer
  (GO rules, 4.25).
- **SN-27 v3, whales slump (task 4.16 round 2, owner 2026-12-01: the piles stood as 26 ft blocks with cliff sides).**
  As v2, but nothing is thrown away at the cap. After each hour's gun snow lands, machine made snow slides from a cell
  to a lower neighbour while the step between them is steeper than **35°** (`SimWorld.ReposeRisePermille = 700`, a rise
  of 0.7 cell per cell), or while it stands over `WhaleMax` (the top flattens onto any lower side). Half the excess
  moves a step; a work queue (first in, first out, from the cells the hour's snow landed on) looks again at every cell
  that gave or took until each side stands. Integers only and in a fixed order (SI-06); every µm of water stays in its
  field (fine snow within the fine squares, 8 m snow within the 8 m cells), so SM-06 balances with nothing spilled but
  dustings under a µm. A night of short-throw guns builds a mound with a flat top at the cap and 35° sides.
- **SN-27 v4, a pile slumps whatever its snow has become, and past its fine squares (task 4.16 round 3, owner
  2026-12-02, finding F8: whales "really tall for no reason").** As v3, but (1) any snow slumps, not only cells still
  typed machine made (a thaw passes the 8 m cell's type to a whale's fine cells, which then stood for good); (2) a
  cell that gives snow has its neighbours looked at again as well as the receiver (it now stands lower, so a higher
  neighbour's side onto it may be too steep); (3) at the edge of the fine squares the neighbour is the 8 m cell
  beyond, half of both cells away (a step of 0.7 × (8 + fine) ÷ 2 m), and the pile spills onto it in whole 8 m µm, so
  a pile that fills its apron spreads instead of rising past the cap behind a wall. Every mL still stays (SM-06).
  (4) After the groomers (finding F1: "snow piles from snowmaking gets lumps around them"): a till works only snow 1 to
  10 ft deep, so it cut a pile's skirt night after night and left the core standing as a cliff (measured: 0.7 m steps
  as made, 1.2 m after one night, 2.6 m after two). Each hour, wherever a cell of a trail groomed that hour stands
  steeper than repose over a neighbour, the slump runs from it, so the pile settles onto the groomed snow (0.7 m
  after every night, test `F1_APileOnAGroomedRunKeepsNoCliff`).
  Beside it, SN-03's settling: a fine cell settles by its 8 m cell's density ratio only while that cell has a density.
  The hour an 8 m cell melted out its density of 0 was taken as a ratio of 0, which left every unpacked fine cell
  still holding water at 1/64 kg/m³: a mm of water stood 64 m deep, drawn as a spire.

### 4.1 GO · Grooming operations (task 4.25 PR A, owner rounds 1–6, 2026-11-19…20)

- **GO-01, the fleet.** A resort owns up to 32 groomers (`GroomFleet.MaxGroomers`), each a Skogkatt model (400, 400 W,
  800, 800 W; W has a winch), a drive (diesel, hybrid +20 %, electric +40 % on the price and about 5 h a charge,
  `GroomElectricMinutes`) and optionally the wider tiller. A new resort has **none** (owner 2026-11-20); a save older
  than v17 opens with ⌈built run acres ÷ 87.5⌉ diesel 400s, crews on Autopilot (the usual night: a 400 tills 7 acres an
  hour over a 12.5 h swing and night). Buy, sell and the tiller are design commands with undo. The dev tool
  `-groomers N[:model]` adds N free groomers to what the game sends (numbered from 9001, not saved).
- **GO-02, two jobs.** *Till* is the light pass (SN-23 v4, 15 ft reach), worked by acres: `GroomTillCentiAcres` per
  model (7.0 / 6.7 / 8.5 / 8.1 acres an hour), the wider tiller ×1.12 on a trail at least 30 ft wide. *Push* is the
  heavy pass (200 ft since SN-23 v5, `GroomReachMm = 60960`; first 50 ft), worked by the piles' volume above `WhaleRiseMm = 3 ft` at `GroomPushYd3` per hour
  (800 / 760 / 1,100 / 1,050 yd³), then tilled. Each task adds `GroomTaskMinutes = 10` at the trail; each shift spends
  `GroomTravelMinutes = 30` getting out and back.
- **GO-03, the shifts.** *Swing* from `GroomSweepMinutes = 30` after the lift stop to `GroomSwingEndHour = 1 AM`;
  *night* from 1 AM to `GroomNightEndsBeforeOpenMinutes = 60` before the opening; *day* `GroomDayStartHour = 8` to
  `GroomDayEndHour = 4 PM`, closed trails only, and only what the night left (an unfinished task, an order, a push).
  Never an open trail. At a shared minute the night's end comes before the day's start.
- **GO-03 v2, equal shifts** (owner 2026-11-21: "Make each shift the same at 8 hours", then "Move times"). The swing
  starts at the lift stop and the night ends at the opening (`GroomSweepMinutes = 0`, `GroomNightEndsBeforeOpenMinutes
  = 0`); the two split the time between in half, so at the default hours each is 8 h: *swing* 4:30 PM–12:30 AM, *night*
  12:30 AM–8:30 AM. Other resort hours keep the shifts equal. `GroomSwingEndHour` is retired.
- **GO-03 v3, the day shift works closed trails (task 4.16 round 3, owner 2026-12-02, finding F5: "groomers should
  be permitted a day time shift on closed trails. They should be able to drive to a trail during the day as well.").**
  The day shift runs from `GroomDayStartHour` or the end of the night before, whichever is later, to `GroomDayEndHour`
  or the swing's start, whichever is sooner: 8:30 AM to 4 PM at the default hours. (It was planned at 8 AM while the
  night still ran to 8:30, so it was skipped every day.) It works **closed trails only**, and all their work: their
  grooming, pushes, orders and what the night left; a trail the night finished isn't tilled again. A piece of day
  work on a trail that has opened is left where it is (Auto opens a run once its ribbon is down); the night finishes
  it. An order given while the day shift is out is planned at once. Drives were never limited by the hour or by open
  trails, and still aren't. Auto crews the day just enough for its work; the Equipment tab's Day column always shows,
  so a day crew can be pinned at any time; while the day shift is out with work the tab shows today's plan.
  The groomers' routes are remade when the board learns which network trail each run is (they were cached from before
  it knew, on the first morning, with every head and foot unknown).
- **GO-04, slopes.** Full speed to `GroomFullSpeedGrade = 40 %`, half speed to `GroomWinchGrade = 70 %`; past it only a
  W works, at half speed, to `GroomWinchMaxGrade = 100 %`. A pitch no groomer can work is left as it is: the trail is
  groomed around it (*Pitch skipped*), and with no W in the fleet Autopilot warns (GO-10).
- **GO-05 v2, crews (4.25 PR B, owner 2026-11-21).** Auto crews just enough: the night first, then the swing with what's
  left; the day only for its own tasks. A pinned count per shift wins (never more than the fleet). The crews take the
  groomers in rank order: a W first when any task tonight has a pitch only a W climbs, then the 800s, then the fleet's
  order. The tab's per-groomer check sets the shift's count one fewer or one more.
- **GO-06, labour (in kind, priced).** A crew is paid its whole shift at `GroomPayUsdHour = $32` × `GroomShiftPayPermille`
  (swing 1.1, night 1.2, day 1.0); fuel and upkeep `GroomFuelUsd` per groomer-hour worked (45 / 47 / 55 / 58). An
  estimate until the economy task: no bank.
- **GO-07 v2, the list (task 4.37).** As GO-07, with the orders now Till, Push and Skip, where Push is the trail's
  mode (SN-22 v5) and lasts until its push is done. (GO-07 said orders are "cleared in the morning"; the code has
  kept an order until its job is done since task 4.25, and that is the rule.)
- **GO-07, tonight's list.** At each shift's start every trail gets its job from its setting and the player's order for
  tonight (Till, Push or Skip, A = 1, cleared in the morning). *Unless it's snowing* is decided once, at the swing's start.
- **GO-08 v3, a push and a groom are ranked together (task 4.37, owner 2026-12-07).** v2 with the order of work changed:
  High, then Normal, then Low; within each, the open trails by skier passes since their groom, then the pushes, then
  the other closed trails; then the trail id. A push so never goes ahead of an open trail of its own priority by
  itself: the owner raises its priority to put it first (under v2 every push counted as one "that opens a closed
  trail" and went ahead of every Normal groom: review round 1, D10). The day shift works closed trails only, so there
  the pushes come first ("The game should try to optimize pushes on closed trails during daytime shifts if available,
  but should otherwise follow priority."). Any Groom or Push order replans at once, in whatever shift is out, and a
  task ends only its own order. `GQ01` to `GQ05`.
- **GO-08 v2, the schedule.** Tasks in order: High; pushes that open a closed trail; open trails by skier passes since their
  groom; closed trails; Low; then the trail id. Each goes to the lane (groomer × shift) free soonest, lowest groomer on a
  tie, up to six pieces, so a long task may span groomers and shifts; a W-only pitch waits for a W lane. **B2a-3
  (4.07):** a trail with snow falling tonight is laid from the night's end backward, so it's groomed after the
  snowfall. Work is shared out minute by minute (parts per million); a task's `GroomTrail` runs once, when its share is
  whole, so water stays exact (SN-23). What doesn't fit is *Not reached* (or *Partial*: its share carries to the next
  shift). The snapshot's `GroomView` (10.7 KB at 1,024 trails) holds tonight per trail and per groomer. **v2 (PR B):**
  every lane's window is its whole shift (a swing groomer may leave the depot during the open hours, GO-15); a task goes
  to the lane that can reach it soonest, drive included, and is worked from its nearer end (GO-16 v2); the planned
  minutes and the drive minutes per lane are in the view, and the strip's drives (up to 64).
- **GO-09 v3, a push still going is not "short" (task 4.37).** v2, except that a push carries on shift after shift by
  design: the hours it leaves for the next shift are not counted in the minutes short, and a trail whose push is
  still going in the morning is not a trail "not reached". The push's end is told by its own event (`PushFinished`,
  48: the trail; its value's bit 0, snow was moved; the rest, the minutes it was told at).
- **GO-09 v2, the morning (owner 2026-11-21: report at the opening).** At the night's end the night closes: the trails not
  reached, the minutes short, the minutes worked and the estimate. The report, last night's rows and a `GroomShortfall`
  event (44) when any trail wasn't reached, comes at the opening (`DayHours.OpenSecond`, 8:30 AM by default; the player
  will set it later). *Skip to morning* lands at the opening too (`SkipLandsBeforeOpenMinutes = 0`, Pacing v15).
- **GO-10, Autopilot's four warnings** (`GroomWarning`, 45; never changes a setting): a Never or When-ordered trail
  whose whales keep it closed; a scheduled trail too bare to groom; powder held three nights running
  (`GroomPowderWarnNights`); a pitch skipped because no groomer has a winch.
- **GO-11, the state.** Save v17 holds the fleet, the crew pins and each trail's setting and priority; sidecar v13 (v14 with
  GO-15's drives, GO-16's signed share and the NoRoute row) holds
  tonight (the shifts, crews, tasks, pieces, shares, the blocks groomed so far by 8 m cell), the season minutes per
  groomer, last night and the warnings. A world never given a fleet hashes and saves as before (only the Pacing table
  moved the goldens).
- **GO-12, commands and events.** `SetGrooming = 36` (A = 0 the design's grooming, resent after every load; A = 1 one
  trail's order tonight); events `GroomShortfall 44`, `GroomWarning 45`, `GroomerBought 46`, `GroomerSold 47`.
- **GO-13, groomers on the map (owner 2026-11-20).** Each groomer is an amber dot, a little bigger than a skier's.
  - The snapshot carries each groomer's piece of work now: its trail, its share of the trail, and the piece's start and
    end minute. Between pieces it carries the pieces on either side, with the depot before a shift's first piece and
    after its last.
  - A working dot sweeps its trail in passes side by side, down one pass and up the next. The passes are 5.5 m apart,
    as many as fit the trail's width.
  - Between pieces it drives for at most 20 face minutes, then waits.
  - It parks in a row at the depot, on the run nearest the foot of the lowest built lift.
  - At night a working or driving dot carries a headlight glow.
  - Hovering a dot names the groomer, its model and its job.
  - The dots are drawn only; nothing is saved and no rule changes.
- **GO-13 v2, groomers are their machines (owner 2026-12-10; task 4.33 Gate 4).** Each groomer is drawn as its
  machine, the Skogkatt 800 (a W model with its winch), in red until a groomer's colour can be chosen. The 400 and
  400 W show as the 800 and 800 W until they have a model of their own.
  - The dot stays for the far view: it fades out as the machine grows from 20 to 32 pixels long on screen, and still
    takes the pointer, so hovering a machine names it as hovering its dot did.
  - **Its pace is its own.** The night's clock runs 240 times faster than real time (TM-02 v2), far faster than a
    machine can be watched driving. A machine drives at 24 km/h on the motion clock (TM-01; twice a real groomer's,
    as the skiers are), faster with the game's speed and stopped while paused. Its trail, its first pass and its job
    are the sim's; how far along the pass it is, is for show. The groomed band still comes from the sim each face
    hour (GO-14), so it can run ahead of the machine.
  - Working, it joins its trail where the sim has it and drives the passes from there, down one and up the next,
    turning on the spot at each end.
  - Between pieces it drives the last 30 m of the sim's route (all of a route under 60 m), then waits. When its next
    place is farther than 60 m it is put there.
  - It stands on the drawn snow, tilted to the slope under its tracks.
  - Its pose is its job's: parked with blade and tiller on the snow; driving with both raised and folded; tilling
    with the blade floating and the tiller down and turning; pushing with the blade down and angled and the tiller
    raised. A W machine working a pitch steeper than 70 % swings its boom up the hill (no rope is drawn).
  - Its lamps are on whenever it is not parked (the lenses glow at night).
  - **Its lamps light the mountain at night.** The front floodlights throw one long, even pool up to about 40 m
    ahead; the rear work lamps a short, wide one over the tiller. The light lies on snow, cliffs, trees, lift steel,
    buildings and the machine itself, and tilts with the machine. It fades in with the building lamps at dusk and
    is not there by day. No shadows; skiers, snow gun plumes and falling snow are not lit.
  - **Its beacons flash twice a second**, each machine on its own beat, by day as well. At night each flash washes
    the cab roof and about 12 m of snow in amber.
  - A lit machine has a small glare from far away, as a building lamp has. A machine put on a far run has its lamps
    dip for a blink.
  - At the depot each groomer has its own place: rows across the run centred on its line, 8 m apart, as many to a
    row as the run is wide there (six at most), the next row 12 m up the run, every machine facing down the run. (v1's dots took the next free place, so a
    drive ended at a different place from the one the dot then parked in.)
  - Drawn only, as v1: nothing is saved and no rule changes.
- **GO-15, transit (4.25 PR B, owner 2026-11-21).** Groomers park at the depot: the foot of the lowest built lift (a
  parking area the player places comes later). They drive over the trails only, downhill or up, at full speed
  (`GroomTransitKmh = 20`), on the shortest path, so cat tracks and work roads shorten the drives. Each lane drives
  from the depot to its first task, between tasks and home again, and the drive home ends before the shift does; the
  drive out may start during the open hours. The minutes driven are *Transit* in the night strip and the Equipment
  table. A trail no trail reaches from the depot is *No way there* (`NoRoute`, a needs-you row).
- **GO-16 v2, passes and partial grooming (owner 2026-11-21).** A groomer starts at the end of the run nearer it and
  works it in full-length passes side by side, down one and up the next, from the left edge looking downhill, until
  the clock says its job is done; then it drives to the next. A shift cut short leaves a band across part of the
  width groomed the whole length and the rest as it was; the job carries over and a later shift (or night) finishes
  it, from where the last one stopped. A push carries over the same way, with no nightly cap. The fine cells, the
  conditions map and the corduroy show the split; the trail's conditions report gives its majority surface.
  - **On the way:** a drive between runs (not the drive out before the shift, nor home) that runs along a run with a
    tilling job tonight not yet laid grooms one pass of it on that stretch, at the tilling speed (the model's acres an
    hour over `GroomPassMm = 5500`), uphill or down. The drive takes that much longer, and the run's own job needs
    that many minutes fewer (its passes still cover the whole width). It is skipped when the longer drive would leave
    no useful piece.
  - The map's dots follow the same passes at the sim's pace, from the end the sim started at, and drive in the sim's
    drive minutes.
  - (Grooming only a melting run's deep middle, "the white ribbon of death", is later.)
- **GO-14, the Grooming tab and corduroy (PR B).** Screen only: nothing here is hashed or saved, and no rule changes.
  - The snapshot adds each groomer's drive, last night's lane per trail (its groomer, start and end minute from that
    night's first shift, copied at the morning) and the hours since each trail's last groom (its youngest groomed fine
    cell, none once fresh snow buries it). After a reopen, last night shows only each trail's result until the next morning.
  - Analysis › Grooming has Trails (the night strip, Tonight | Last night, the needs-you rows with one-click fixes, the
    trail rows with setting and priority) and Equipment (the fleet, crews per shift, the catalogue with Park greyed, the
    groomer and buy cards). Settings, priority, buy, sell, tiller and crews go through the design history (one undo
    each); tonight's Till, Push and Skip are `SetGrooming` A = 1 orders.
  - While the tab is open the drawn trails take tonight's status colour; a morning toast names the trails not groomed.
  - The trail card's Grooming row holds the setting and priority, and a line "Groomed 3 AM · tonight on Groomer 2".
  - Corduroy shows by the 8 m snow type: machine groomed full, packed powder 0.45, hard packed 0.25, else none; from
    far away the passes read as faint stripes. Snow conditions' key gains Machine groomed. As each 8 m cell carries its
    own type, a run groomed part way shows corduroy on the groomed band only (GO-16 v2).
  - The Equipment table (round 3, owner 2026-11-21: simpler, still the information) has one row a groomer: its name,
    its short model (the maker is once in the header), a crew tick and its hours per shift, and the night's total. The
    hours count driving; the grooming and driving split is in the tooltips. One All groomers row gives "used of
    available" per shift and in all. The Day column shows only when a day shift is crewed or has work. One crews line
    says "Auto staffs just enough", or "Set by you" with Back to Auto (every shift, one undo step); a tick still sets that
    shift's crews. The season's hours are on the groomer's card.
- **GO-14 v7, the next 24 hours fit (Bug Bash 2, BB65, BB66, BB71; 2026-12-14).** The view holds up to 90 pieces (24,521
  bytes at 1,024 trails, inside 0.0's 24 KB). A piece that goes on from the last one (the same groomer, trail and job,
  no gap) joins it, and so does a drive that goes on from the groomer's last drive. Work comes first: when the pieces
  don't fit, the drives give up their room and none is drawn (the lanes show gaps, the hours stay in the totals and the
  budget line's tip says so). Only when the work alone doesn't fit does the tab show tonight's plan, and its budget
  line then says "(the next 24 h are too full to draw)". On main's 64 pieces a resort of 24 runs and 16 groomers with
  a third of its runs in Push fell back to tonight's plan without a word; it now shows its 24 hours with 55 work pieces
  and every drive (test BB66). The map's key says what the colours show: "Grooming · next 24 h", "Groomed in the next
  24 h" and "Nothing in the next 24 h"; tonight's (or today's) words with tonight's plan, last night's with Last night.
- **GO-14 v6, the next 24 hours of the crews (task 4.37, R7; owner 2026-12-06: "the budget graphic should show the
  crews you have chosen over the next 24 hours").** Screen only: nothing here is hashed or saved, and a world that
  never makes it ends the same (test GO24_01). With tonight's preview the worker makes a look-ahead from now over
  every shift inside the next 1,440 minutes, in time order: the shift in hand from its live plan, each coming one
  planned on a copy with the crews set (Auto or pinned), a push going on from the share the shift before reaches
  and a trail finished earlier not planned again. The view holds up to 4 shifts (their crews, and which groomers
  have one) and up to 64 pieces (groomer, from, to, trail or drive, push or till), and on a trail's last piece the
  minutes the 24 hours leave over. The budget line reads "Next 24 h · N h of work · M h fits", then "X h of tilling
  won't" (amber) and "Y h of pushing carries on" (a push that goes on is not short); the strip runs from "Now" with
  a part for each shift ("Swing 2 crews"), "No crew" where a groomer has none, and a dashed line at the next
  opening; the table's plan column is "Next 24 h" ("G1 · by 3 AM", "G1 · 5.0 h carries on", "No hours yet"). Last night keeps its own strip. Limits: with more than 64 pieces the tab shows tonight's plan as
  before (v7: 90, drives first, and said); a trail whose push finishes inside the 24 hours is not shown tilled afterwards; needs-you, the Equipment
  page and the trail card still read the plan in hand.
- **GO-14 v5, three levels' hours before choosing, and one price (task 4.37, owner 2026-12-07).** For every trail a push
  would move snow on (v4 told hours only with a pile 3 ft over the trail's mean: review round 1, D3) each plan reads
  the three levels' pushes as the snow lies, nothing moved: the minutes each would take the fleet's quickest groomer,
  and the share of the run's length it would leave with a line at the floor (100 %: the run can open on it; under
  that the game refuses a High push, and a Light or Medium one is taken and leaves that share, SN-22 v7; the share is
  kept with the job and told while the trail is in Push, review round 2, R2-G3, `TJ14`). The view carries both a level a trail (`GroomView.PushTime`,
  `PushLine`), the level of the push in hand and the "pushed green" warning (`Push`); 6 bytes a trail more than v4, in
  0.0's 24 KB ring. **The price is fixed at the order** (SN-23 v9): the job's yd³ once, the share of it done carried
  from shift to shift, and the hours left told from that share, so they come down every hour and are right after a
  reload. When a push finishes the estimates are read again from the snow as it then lies. `GE01`, `TJ03`, `TJ04`,
  `TJ05`.
- **GO-14 v4, what a push would take, told before choosing (task 4.37, owner 2026-12-06: "the game should tell you how
  many hours a push would take").** For every trail with piles, or in Push, each plan and preview reads the push as
  the snow lies (`PushRun`, nothing moved): its work (the piles' yd³, or the snow it would lay × its haul, whichever
  is more), the minutes that is for the fleet's quickest groomer with the till and the set-up counted, and the share
  of the width it would end at (SN-23 v7). The snapshot carries both per trail (`GroomView.Push`, `PushTime`: two
  bytes). **The price is fixed when the work begins**: a push that has been worked carries what is left of its price
  to the next shift's plan (the saved share field holds it, in yd³), so the hours told are the hours worked, drives
  apart; snow the guns add meanwhile is laid by the finishing pass. An order to or from Push starts clean. `GE01`.
- **GO-14 v3, the plan and its budget, live (round 3, owner 2026-11-21: "users should be able to choose a grooming plan
  and clearly see the budgets they have to work with").**
  - A budget line with a bar sits at the top of both sub-tabs: "Tonight's plan · 15.6 h of work · 14.5 h fits", then
    "1.1 h won't" in amber or "all of it", then the night's cost. The work is the grooming and the driving between the
    runs (owner 2026-11-21: driving counts), worked and still to do, plus what no groomer can fit in; the bar is the share
    that fits. Each groomer reads its work of its own hours ("11.1 of 14.5 h") on the strip and in Equipment, or "Idle"
    when crewed with nothing it can do; work no groomer is free for reads "No equipment available".
  - Picking a groomer (its lane, its Equipment row or its card) shows its path tonight on the map: its runs bright, its
    drives between them over the trails, the rest dimmed. Screen only.
  - It follows the plan at once, paused too (a paused clock applies commands at once and publishes a snapshot):
    - During a night, an order (Till, Push, Skip) plans the rest of the night again from now, as a design change does.
    - During the day, before the swing, the worker plans tonight on a copy whenever the grooming or the hour changes
      (`PreviewTonight`, made exactly as the swing start would make it now) and the tab shows it as "Tonight's plan
      (preview)". The live plan is swapped back before anything else reads it: the preview is never hashed or saved,
      raises no warnings or events, and moves no dot. At the swing start the real plan is made the same way.
  - A run no groomer can drive to ("No way there") is left out of the hours short and the hours wanted: more groomers
    wouldn't reach it. The morning toast names it ("Big Meadow: no way there").
  - A run with new snow tonight while it snows (B2a-3) still goes after the rest, but on the lane that reaches it soonest,
    the swing too (owner 2026-11-21: the swing took none and sat idle while the night was busy).
  - GO-04 v2 (owner 2026-11-21: blues shouldn't need a winch): a run needs a W only when at least
    `Pacing.GroomWinchSharePermille = 100` (a tenth of its area) is past the winch grade; a smaller steep patch is a slow
    stretch any groomer works at half speed.

## 5. LK · Lakes

MapLibre had no lake model; these rules are new. They give task 4.09 "each lake freezes and thaws on its own dates".

- **LK-01, bodies.** Connected parts of the water raster (OSM water, WorldCover fallback) above
  `Pacing.LakeMinArea = 1 acre` are lakes with stable keyed IDs (SI-06, from the body's centroid cell); smaller
  water and all stream pixels form the **streams body**. Ponds (PD) join as new bodies when built. `WaterBodies`
  gains one entry per body, replacing `AllWater`.
- **LK-01 v2, as 4.09 builds it (owner, 2026-11-13).** The ingest burns lakes and streams into one water band, so the
  body map tells them apart on the 8 m surface grid: a cell is water at a share of at least `Pacing.LakeWaterShare =
  50 %`; the mask is eroded by one cell (8-connected), which removes streams (2.5–14 m wide); the surviving cores are
  labelled (4-connected); a long thin core (area ÷ the square of its widest inscribed width above
  `Pacing.RiverElongation`) is a river and goes to the streams body; each other core grows back through the water by a
  breadth-first flood of up to `Pacing.LakeGrowCells = 6` cells (48 m), ties to the lowest core, so bays stay with their lake.
  A grown body of at least `LakeMinArea` is a lake. At most `Pacing.MaxLakes = 128` lakes (the smallest beyond it join
  the streams body) plus `Pacing.MaxPonds = 32` places kept for 4.14. A lake the ring cuts is flagged Clipped. The
  table is immutable and is rebuilt at open, never saved; ponds come as a new table.
- **LK-02 v1, depth.** Mean depth = median shoreline slope (4.09: per shore cell the steepest of the 8 directions, rise over
  the two cells beyond) × equivalent radius ÷ 3, clamped to [1.6 ft, min(160 ft,
  radius ÷ 3)] (MapLibre's estimator, kept); the player may override it in the lake's window (4.14, as a command).
  Volume = area × depth (WS-02).
- **LK-03 v2, the fall lag (owner, 2026-11-13).** A lake can't freeze until its heat is gone: ice starts once the
  running sum of freezing degree-days (°F-days below 32, hourly) since the last thaw-out reaches
  `Pacing.LakeLagPerFoot = 2` × mean depth (ft). Warm hours give heat back (the sum falls, never below 0). **Lake time is
  calendar time:** a face day stands for `SeasonCalendarDays ÷ SeasonDays` (121 ÷ 42, about 2.88) calendar days but
  carries one real day of temperatures, so every lake degree-day (LK-03, LK-04, LK-06) counts × 121 ÷ 42 and the
  rule numbers stay physical. (v1's 15 per foot, with its example, needed 1,500 °F-days for a 100 ft lake: more than
  a whole Jackson Hole winter. At 2, a 20 ft pond needs 40 calendar °F-days, two weeks at 29 °F; a 100 ft lake 200,
  about December at a cold site. Tuned from the 4.09 chart report.)
- **LK-04 v2, ice growth.** Stefan's law, h (in) = `Pacing.IceAlpha = 0.8` × √(FDD since ice-on), taken hour by hour
  as h² += (α × k)² × ΔFDD with the snow's insulation k = 1 ÷ (1 + snow depth (in) ÷ `Pacing.IceSnowInsulation =
  6`), so snow that comes and goes thins the growth while it lies. Kept as h² in whole 1e-4 in² (no hour rounds to 0).
- **LK-05 v2, snow on ice.** New snow lands on the ice (SN-25) and insulates it (LK-04). Its depth is its water at a
  settled `Pacing.IceSnowDensity = 250 kg/m³`, capped at `Pacing.IceSnowMax = 24 in`. It melts by a lake-only
  degree-hour melt (`Pacing.IceSnowMelt`, in 0.0001 in of water per °F-hour, plus rain on it) until 4.07's snow energy
  replaces it; its water runs off the body (ledger). Snow on open water is a ledgered sink. Lakes own the snow of their
  cells: the land snow field skips water cells (4.07).
- **LK-06 v2, thaw.** Ice loses `Pacing.IceMeltPerDegDay = 0.1 in` per thawing degree-day (°F above 32, hourly,
  calendar time) × `clamp(Pacing.LakeThawRefDepth = 20 ft ÷ depth, ½, 2)`, so shallow water opens first. Snow on the
  ice melts first and shields it. The shortwave term waits for an integer sun on the ice (4.07); a frozen body that
  reaches h ≤ 1 in while thawing is open water, and its FDD and lag reset.
- **LK-07 v2, the streams body.** Freezes as a shallow lake of depth `Pacing.StreamsDepth = 1 ft`, and moving water
  caps its ice at `Pacing.StreamsIceMax = 6 in`, so it ices quickly and opens first; it receives runoff (SN-10) for
  the water ledger and feeds dam inflow (WS-03).
- **LK-08 v2, states and dates.** `WaterBodies` per body: OpenWater; Ice (h > 1 in, snow < 1 in); SnowCoveredIce
  (snow ≥ 1 in); thicknesses as today. A body carries a Frozen flag: it turns on when the lag is met (ice under 1 in
  reads OpenWater but keeps growing) and off at the thaw-out of LK-06. The ice-on date is the label year's first
  freeze, the ice-out date its last thaw-out; both clear on October 1. `LakeFroze` and `LakeOpened` come at most once
  per body per face day. The renderer draws each body's own state through a body-ID map (4.09 PR B).
- **LK-09, as a source.** A frozen lake can still be drawn from through its intake (WS-05): the ice sits on the pool.
  Drawdown under ice lowers the water, not the ice.
- **LK-10, names and cards** (4.14, owner finding F1; MapLibre's lake and stream inspectors). A lake body takes the name
  of the OSM water area over it (WS-08's file); a stream line keeps its OSM name. The player may rename a lake or a
  stream (a design record, saved; Restore brings the OSM name back), set a lake's depth (LK-02) and a stream's width
  (WS-03; every dam on the stream follows it). A click on a lake, stream, pond or dam with no tool armed opens its card;
  named water shows on the Labels layer.

## 6. LO · Lift operations

Every number comes from the catalog in `Domain/Design/LiftRope.cs` (LC-01…LC-08, LT41, LD2, the surface lifts'
D-rules and C-rules). These rules say how a lift *runs*. Riders are hidden while riding (E29) until 3D skiers exist;
the chairs carry **decorative riders** (LO-05).

- **LO-01, the interval.** A lift loads one carrier every `IntervalSeconds` of motion time at 1× (fixed grips 6 s;
  detachable six 7.2 s; eight 8 s; T-bar 6 s; carpets 2.4 s, from seats × 3,600 ÷ capacity; trams per LO-08).
  `Pacing.ChairSpeedFactor` scales it.
- **LO-02, the line.** Skiers queue in a line **N wide** where N is the carrier's seats (4 for a quad, 2 for a double,
  1 for a J-bar or carpet), FIFO by arrival tick. Each interval the front N board; the line steps up one row. A
  party (GU-02) boards together when it fits, else the next singles fill the carrier. A queued skier's render record
  (GU-16) is segment = the lift, entry = the join tick, exit = 0, lateral = its column; its rank is its order by
  entry tick among that lift's queued skiers, and 4.13 folds the line serpentine inside the station hull at
  `Pacing.LineRowFeet = 2.5` (a 300-deep line is 75 rows, which doesn't fit in a straight line); the same ranks
  drive a maze when skiers go 3D.
- **LO-03, capacity.** Rated capacity = seats × 3,600 ÷ interval (LC-03): a quad at 6 s is 2,400 an hour; a T-bar
  1,200; a single carpet 1,500. The **lift card shows the rated figure**; the **day ledger counts rides** (LO-12). The
  two are never shown against face hours (TM-01).
- **LO-04 v2, the wait readout (Pacing v21).** Wait for a skier joining the line = (skiers ahead ÷ seats) × interval,
  in in-game (1× / face) seconds, shown as m:ss beside the count in line: **"300 in line · 7:30"** at a quad at any
  speed preset (since day face time and motion time are 1:1, the displayed wait stays meaningful at `18×`, `32×`, `64×`
  and `Max` alike).
- **LO-05 v1, decorative riders.** Carriers leave with as many riders as boarded (LO-02) and arrive at the top with
  the same, unloading at the catalog's rate; chairs and rope move at the catalog's real speed. These riders are the
  lift's, not the skiers' (TM-04).
- **LO-06 v1, the ride.** A skier who boards is hidden ("riding") for the catalog ride time
  (`LiftType.RideSeconds`, LC-04 with the detachables' ramps) ÷ `Pacing.RideCompression` and is released at the top
  station at the **next carrier-arrival tick** after that, in groups of at most the carrier's seats (one interval of
  delay at most), so dots step off arriving chairs rather than appearing from nothing. A hold (LO-11) adds its ticks
  to every hidden rider's exit tick when the lift resumes (O(riders), once). Surface lifts and carpets are **not
  compressed**: the rider is on the snow for the whole tow (the
  T-bar at 2.5 m/s, the carpet at 160 fpm), so there is no hidden state; their catalog ride time applies as is.
  **Because of the compression a skier is never on a carrier:** riders on chairs are and stay decorative (LO-05) even
  when skiers become 3D, and "3D skiers" in §13 Later means skiers on snow. Putting real skiers on chairs later is a
  `RideCompression = 1` tuning plus a re-pinned laps target, not a code change.
- **LO-07, hours.** The resort's hours are **8:30 AM open, 4:15 PM last chair, 4:30 PM stop** on the face (the HUD
  mockup, UI-7), with per-lift overrides. At last chair the line closes to new skiers; the line drains and the last
  rider unloads before the lift stops; skiers still on the hill ski to a base (GU-11).
- **LO-07 v2, the player's hours within daylight (owner, 2026-11-08; question 10; design shape 12).** The resort's
  hours (opening, last chair, stop; whole minutes; default 8:30, 4:15, 4:30) are the player's, saved in the design, and
  each lift may keep its own (LO-09). Each face day they are cut to civil daylight at the site on the label date (the
  sun 6° below the horizon, dawn rounded up and dusk down to the minute): the resort never opens before dawn or runs
  after dusk, and the day says so (`HoursTrimmed`). Chairs run only while the lifts and the mountain are open.
- **LO-08, trams.** A tram runs as a jig-back: one cabin each way, departing when full or at the catalog interval,
  capacity per the catalog's own figure (500 / 750 an hour: MapLibre's cabin ÷ (ride + 4 min dwell) is kept as the
  derivation of those placeholders).
- **LO-09, schedules (owner, 2026-11-07).** Per lift: **Daily** or **Peak days only** (weekend and holiday day
  types, TM-07/09); a lift on Peak days only stands idle on weekdays (its chairs parked, no operating cost later).
  This is the mechanic behind "a cheap double beside the detachable".
- **LO-10 v1, a way down.** A lift opens only if a descent route of open trails (SN-20) leads from its top to a base
  station or to the bottom of another open lift (NW-02's directed graph; MapLibre's "viable return", kept). If it
  loses that mid-day (a trail closes), it closes to boarding and **downloads**: riders may board at the top and ride
  down (chairs and gondolas; not tows or carpets, which just close).
- **LO-11 v1, wind holds (OQ1, taken as recommended).** Per type, a lift goes on hold when the hour's gust at its top
  station × a keyed per-lift factor (1 ± `Pacing.GustJitter = 0.1`) exceeds the lift's limit, checked at a
  keyed tick offset within the hour per lift (so two lifts of a type don't stop in the same frame), and resumes when
  the gust has been 10 mph below it for a full face hour (hysteresis; v2 below: ten minutes).
  On hold the rope stops (RP-07 v2: a chair's position is a pure function of the rope's travel, which pauses), the line
  waits, riders in the air wait, and an alert fires (TM-12). Maintenance downtime is Later.
  **v2 (owner 2026-11-08, task 4.11):** the limit depends on the type and the carrier's size. Tows, T-bars, J-bars and
  carpets never hold; a fixed grip holds later than a detachable of the same size; a bigger, heavier carrier holds
  later than a smaller one. Limit = `Pacing.HoldGustMph[type]` + `Pacing.HoldGustPerSeatTenths[type]` × seats ÷ 10:
  fixed-grip double 40 mph, triple 43, quad 46; detachable quad 35, six 38, eight 41; gondolas 45; trams 55.
  A held lift reads the gust every 5 face minutes (`Pacing.HoldRecheckFaceMinutes`), not hourly, and resumes after
  the gust has been 10 mph below its limit for ten face minutes (`Pacing.HoldResumeFaceMinutes = 10`; owner: holds
  ended too slowly).
- **LO-12, the day ledger per lift.** Rides, **utilisation** (rides ÷ (12 min × 60 ÷ interval × seats), the figure
  the player compares, since 2,400 pph beside 480 rides invites a division nobody should do), peak line, mean wait,
  minutes on hold, minutes closed; a consumer of the event ring (SI-18), for the day report (TM-15), the Guests tab
  and the later economy.
- **LO-13, the throughput golden.** A scripted feeder (no guests) joining a quad's line at 20 a minute for a face
  hour gives 2,400 rides and a line that never exceeds 40; 300 queued at once gives a 7:30 wait at 1×.
- **LO-14, plates (task 4.11 PR B, owner 2026-11-08; save v13, design shape 13).** A lift may wear a plate beside its
  name: one to three letters or digits, unique among the lifts that have one (letters compared without case). Plates are
  optional: a new lift and an older save's lifts have none. The player adds, changes or removes it on the card like the
  name (one undo step; an empty field removes it), where a lift with none shows a faint "#" chip to add one. The plate
  leads the name on the card, the Lifts list, the ride bar and the map label; a lift without one shows its name alone.
- **LO-15, ride a lift (task 4.11 PR B, owner 2026-11-08).** Display only: the card's Ride puts the camera on the next
  carrier to leave the bottom, every built type (a chair or gondola in its seat, a tow standing on the snow under the bar,
  a carpet standing on the belt), moving with the rope as drawn, so a hold stops it and a pause freezes it. The mouse looks
  about the seat, first person, the pointer locked and hidden; Esc leaves to the camera as it was; at the top the rider gets off by themself, to the top station with
  the card open. No riders are drawn and no skier boards. The card also shows the hold as one figure (LO-11 v2) and
  Today: on hold now, holds likely (4.05's forecast; until then the F1 gust) or none expected.

## 7. GU · Guests v1

- **GU-01, individual skiers, no aggregate mode (owner, 2026-11-07).** Every skier on the hill is simulated at every
  preset, in structure-of-arrays with no per-skier allocation (BG-01). Up to `Pacing.SkierCap = 3,000` on the hill at
  once. There is no cohort, flow or representative model; the dots you see are the skiers that exist, and the economy
  scales from them (GU-14).
- **GU-02, a skier.** Ability (0–1, GU-05), band, party id (1–4, boards together), arrival tick, planned stay, state
  (arriving, choosing, queued, riding, skiing, walking, leaving, gone), current segment and progress, laps, total
  wait, satisfaction 0–1, and a fixed-size **day record** of its last `Pacing.RecordSegments = 48` segments (entry
  and exit ticks), the same for every skier. The record **stays in the worker** (it is 1.2 MB across 3,000 skiers;
  it never rides in the snapshot): an `InspectSkier` command (logged, SI-22) makes the worker publish that skier's
  record as one event in the ring at most every 10 ticks until deselected, and the later ratings read records at
  day end in the worker. Selecting a skier changes no result.
- **GU-03 v4, the size of a day (OQ3, owner 2026-11-07: "skiers come based on the mountain's draw… location, rep
  (and within rep, archetype: who you cater to, conditions, amenities)… the user can control crowds with ticket
  prices… not a direct function of lifts, but how popular your mountain is", as Transport Fever's town demand).**
  The crowd is **demand, never capacity**: nothing about the lifts or the open acres sizes it. Skiers per face day,
  **per band b**, = **`Draw` × `Pacing.BandMix[b]` × reputation(b) × day type × conditions × price**, summed over the
  four bands and capped at `Pacing.SkierCap = 3,000` (proportionally), and the Guests tab shows the stack line by
  line (draw, each factor, the result) so the player sees what moved it. The lines:
  - **Draw** is the location's potential: the skiers who would come on a peak day to a mountain they love. In Phase
    4 it is a package constant, `Pacing.LocationDraw = 800` by default, set per demo package (the economy later
    derives it from the capture area and local-vs-destination pull, and marketing moves it; same line, new source).
  - **Reputation(b)** = `Pacing.RepFloor = 0.2` + 0.8 × r_b, where r_b is the band's reputation 0–1 (GU-18). This is
    the archetype: cater to experts and the expert line grows while the beginner line shrinks; the mountain's
    clientele is what the player made it.
  - **Day type** `Pacing.DayType[weekday 0.5, weekend 1.0, holiday 1.2]` (TM-07/08).
  - **Conditions** (GU-04), today's snow report as the morning's pull.
  - **Price** = 1.0 in Phase 4 (no money yet). The economy wires it as (ticket ÷ reference)^`Pacing.PriceElasticity`
    with MapLibre's −1.10 as the starting curve, so the player throttles the crowd with the ticket window, not the
    lift count. Passes, amenities and local-vs-destination pull arrive as further lines, never a new rule.

  **Infrastructure is the player's answer to demand, not its definition.** Beside the target the tab shows two
  read-only capacity lines, **Lift capacity** (Σ over open lifts of boardings per day ÷ `Pacing.LapsTarget`; a quad's
  480 boardings carry about 120 skiers at four laps) and **Terrain capacity** (Σ open-trail acres ×
  `Pacing.SkiersPerOpenAcre = 5`, a comfortable density), so the player can see "600 coming, lifts for 240" before
  8:30. The simulation never clamps to either: too few lifts means lines (LO-12's utilisation, GU-08's balking),
  too little terrain means crowded runs (GU-07's crowd term), both cost satisfaction with a reason (GU-13), the
  band's reputation follows (GU-18), and tomorrow fewer of that band come. That loop, demand → strain → reputation →
  demand, is the tycoon; the player strives for more guests and must build to hold them. Nobody is turned away in
  Phase 4 (the ledger's line stays at 0 until ticket caps and sell-outs exist). Visits are never inflated to
  real-resort numbers (owner): a day of 500 dots is a big day, and the economy scales per visible skier (GU-14).
- **GU-04 v1, conditions sell tickets.** The conditions factor = 0.5 + 0.5 × (share of built trails open) × (mean
  trail quality ÷ 0.9)^0.5, clamped 0.3–1.2, read at 6:00 AM from the snow report. Reputation is GU-18; local vs
  destination and the holiday's own pull are Later lines in GU-03's stack.
- **GU-05 v1, ability and bands (SR6, decided 2026-11-07).** Ability is a keyed draw 0–1; bands **beginner < 0.25,
  intermediate < 0.55, advanced < 0.82, expert** (MapLibre's legacy cut-offs, kept), drawn to the mix
  `Pacing.BandMix = 20 / 40 / 30 / 10 %`. Bands map to the four trail colours: a band may ski trails rated up to its
  own (beginner green; intermediate blue; advanced black; expert double black) and no higher: **the hard gate**.
  "A beginner never picks a black" is a test over a fixture.
- **GU-17, posted and true ratings (owner, 2026-11-07).** Every trail has two ratings. The **true rating** is the
  game's, **TD-02 v2: the band of the steepest sustained pitch**, the mean grade over the steepest
  `Pacing.SustainedPitch = 150 ft` window of stations (six 25 ft stations), not a weighted average: a flat trail with
  a cliff in it is the cliff's colour, because that is the pitch a beginner meets. The **posted rating** is the
  player's, a trail attribute defaulting to the true one (the sign on the trail, in the design, a bump in §12). The
  gate (GU-05) reads the **harder** of the two (skiers see the pitch and read the sign); *fit* in GU-07 reads the
  posted one (the sign sets expectations). A trail posted easier than it is costs every skier on it
  `Pacing.MisratePenalty = 0.1` satisfaction per lap. A trail opened Marginal (SN-20) costs `Pacing.MarginalPenalty =
  0.05` per lap × a season-phase factor `Pacing.MarginalPhase`: 1 in the first and last `Pacing.ShoulderDays = 6` face
  days of the season (opening early, hanging on late: the owner's "normal"), 2 in between (the white ribbon of death
  in February is a choice the mountain pays for). Both feed reputation later (GU-13 carries them).
- **GU-17 v2, Marginal by SN-20 v3 (task 4.07 B1 part 2b).** A lap on a trail labelled Marginal at the moment the
  skier finishes it sets the lap's Marginal flag, so `Pacing.MarginalPenalty` applies (nothing set it before 2b).
  The shoulder days stay v1's text, but see finding B2b-2: the season's last 6 days can't be known now that the
  player closes (TM-11 v2).
  - *Settled by task 4.21 (owner R1–R6, 2026-11-08; TD-07):* there's **no default**: a trail must be posted before
    it's built, and the player picks the sign in the build and edit flow. The true rating is hidden from players.
    The window is the Domain's `TrailRating.SustainedStations = 6`, not a pacing value, so tuning never re-rates a
    trail. A built trail can be unposted only in an older save the player changed before the game posted it; how
    guests read one is 4.12's to plan (the suggestion: its true rating for both, with no misrate penalty).
    `TrailRating.Harder` is the gate's helper.
- **GU-06 v3, target departure time stays, transfer-station bases, and pre-opening rope drop (Option 1a Milestone 2, Pacing v23,
  sidecar v20).** Under the unified 1:1 clock, each arriving party draws a planned stay duration from
  `Pacing.StayMinutesMin..StayMinutesMax` (`180–420` face min = 3–7 hours, half-day and full-day spread) and stores
  `DepartFaceMin = min(max(arriveMin, openMin) + stayMin, lastChairMin)` on all members (saved in sidecar v20). Lift
  boardings still count `Laps` as a stat, but no longer trigger departure, so multi-stage climbs (Whistler Base
  Gondola → Mid Chair → Summit Chair) never cut a visit short. `FindBases` excludes any lift bottom that sits at the
  top of another built lift (`AtAnyLiftTop`), so mid/upper-mountain chair junctions act as transfer stations rather
  than arrival parking lots. On active season days (Day 2+), `PlanTheDay` runs `Pacing.PreOpenArrivalMinutes` (`30`
  min, 8:00 AM) before opening so `Pacing.PreOpenArrivalPermille` (`150` = 15%) of daily demand queues natively at
  valley base lifts for rope drop without resetting `_arrived` at 8:30 AM. At each choice node, a party computes its
  ski-out time from `GuestRouting._dist` plus `Pacing.ReturnBufferMinutes` (`10` min) and flips `Homeward` when
  `nowFaceMin + returnMin >= DepartFaceMin` (or past last chair), clearing distant alpine bowls before closing.
  After each lap (`CloseLap`), great runs (`quality >= 850`, no flags, `sat >= 750`) have a keyed chance to extend
  the party's `DepartFaceMin` by `+Pacing.DepartNudgeGoodMin` (`20` min), while poor runs shorten it by
  `-Pacing.DepartNudgeBadMin` (`25` min).
- **GU-06 v2 (superseded by v3), arrivals and the stay (rescaled to the 12-minute day; MapLibre's real-minute constants were inert in
  it).** Skiers arrive at **arrival nodes** (an entity; in Phase 4 one per base station, a lift-bottom station no
  trail leaves downhill, or the lowest lift bottom if none qualifies; parking, lodges and a village add nodes later,
  not a rewrite), split between nodes by their lifts' capacity, over the **seven face hours 8:30–3:30** with
  MapLibre's hourly weights **38 / 30 / 16 / 9 / 4 / 2 / 1 %** (kept). A skier's stay is **`Pacing.StayLaps`, a keyed
  3–5 laps** (so `LapsTarget = 4` is its mean, TM-05); it leaves after the lap that completes it or at 4:15,
  whichever is first. A skier **queued longer than `Pacing.LeaveWait = 4 min`** (real, at 1×) leaves from the line
  (a `WentHome` event, ledgered). MapLibre's 4–6 hour stay was 6–9 real minutes here, in which a 7:30 line was most
  of a visit.
- **GU-07 v3, Hybrid Trail-Map & First-Hand Discovery (Pacing v24, SimSidecar v21).** Replaces 1-hop blind local choices
  with two-layer knowledge:
  - *Public knowledge (Trail Map + Wait Boards):* ability fit, width, length (`TrailLengthRefMetres`,
    `TrailLengthWeightPermille`), vertical drop (`TrailVertRefMetres`, `BandVertWeightPermille`), grooming status
    (`BandGroomedBonusPermille`), per-band Mountain Sense snow preview (`BandSnowSensePermille`, Pacing v25: default
    `0, 200, 550, 850` so Beginners stay blind while Advanced/Experts read snow quality relative to `StandInQuality`),
    public lift waits (`LoopWaitWeightPermille`), lift ride times (`LoopRideWeightPermille`), and live transit time
    (`TransitTimeWeightPermille`). Live-wait reverse Dijkstras refresh every `RouteRefreshSeconds` (30 s) per band and
    active hub (up to `MaxTrackedHubs`).
  - *First-hand discovery & stick-vs-switch loop:* actual trail crowding, misrated signs, and (for bands below
    `BandSnowSensePermille = 1000`) actual snow quality are discovered by skiing the trail. Parties commit to a target
    trail (`TargetEdge`), repeat it after satisfying laps
    with probability `max(0, RepeatBasePermille - TargetLaps × RepeatDecayPermille)` (halved if loop wait exceeds
    `ReEvalWaitSeconds`), and reject crowded / poor-snow (`< RepeatMinQuality`) / misrated runs into a 2-slot FIFO avoid
    memory (`AvoidEdge0/1`, scored at `AvoidEdgePenaltyPermille`).
  - Utility formula (pure integer, SI-09): `(MapAppeal × TimeCostRefSeconds / (TimeCostRefSeconds + LoopSec +
    TransitWeight × TransitSec)) ^ (ChoiceSelectivityTenths / 10)`.
  - Falls back to the 1-hop local scorer only when no skiable trail is reachable (e.g., RD-4 sightseeing ride-down-only tops).
- **GU-07 v2, the snow and the walk (task 4.07 B1 part 2b).** v1's score, with *snow* read from SN-21 v2's table
  per segment and band (the 900 stand-in only without trail snow), and × a **walk factor** on a late-season Marginal
  trail: exp(−(walk ÷ L)²) from SN-20 v3's walk and the day's tolerance L (an integer table; two 10 ft hops at L 60 ≈
  0.9, 300 ft at L 60 ≈ 0, 300 ft at L 250 ≈ 0.24). The walk also costs time: the skier ends the segment later by
  the walk at `Pacing.WalkSpeedMmS = 1341` (3 mph, GU-09's walking speed), so 300 ft costs about 70 s. The same table
  feeds the lap's satisfaction and the day's demand (the open trails' mean rating).
- **GU-07 v1, choosing a trail or lift.** At a node a skier scores each outgoing edge it may take (GU-05's gate,
  SN-20's open state, LO-10's way down): **score = fit × snow × width × crowd**, where *fit* = 1 − |trail rating band −
  own band| ÷ 2 (the snow doc's table: beginners want gentle, experts want steep); *snow* = the segment's quality
  (SN-16) with the band's taste (experts ×1.2 on P and moguls, beginners ×0.5 on moguls and ice); *width* = clamp(mean
  width ÷ 100 ft, 0.5, 1.2) for beginners and intermediates, 1 for the rest; *crowd* = 1 ÷ (1 + skiers on the
  segment ÷ its capacity). For a lift edge the score also multiplies by 1 ÷ (1 + wait ÷ 5 min). **Any edge into a
  node from which this band cannot reach a base scores 0:** SI-19 carries a per-node `canReachBase[band]` bitset,
  rebuilt by a reverse search per band over open edges at every open/close/design event (4 × O(edges),
  microseconds), so a beginner never takes a green into a pod whose only ways out are blue; the one-step lookahead
  of v1 wasn't enough. The pick is a keyed weighted draw (SI-06). Weights are the snow doc §5.1's, tuned at 4.12.
- **GU-08 v3, relative re-evaluation (Pacing v24).** Replaces the hard binary `BalkWaitSeconds` cliff. When a party
  arriving at a lift along the way to its target sees a wait above `ReEvalWaitSeconds`, it re-scores its current target
  (including any fresh wait delta since the last routing refresh) against all reachable alternatives across the mountain.
  It abandons its target (emitting `SkierBalked`, pushing to avoid memory, and picking a new target) only when an
  alternative using a different first step scores at least `ReEvalSwitchMarginPermille / 1000`× higher. `LeaveWaitSeconds`
  (30 min) remains intact so truly overloaded queues still send guests home.
- **GU-08 v2, balking and wait tolerance (Option 1a Milestone 2, Pacing v22).** Rebalanced for 1:1 operating hours:
  `Pacing.SkierCap = 12000`, `Pacing.LocationDraw = 4000`, `Pacing.WaitFreeMinutes = 5`,
  `Pacing.BalkWaitSeconds = 900` (15 min), `Pacing.LeaveWaitSeconds = 1800` (30 min),
  `Pacing.WaitPenaltyPerMinute = 15`, `Pacing.WaitHalfScoreSeconds = 600` (10 min in `WaitFactor`). Snow wear and
  mogul thresholds scale proportionally for 1:1 daily skier-pass volume (`PackedPasses = 1000`,
  `HardPasses = 4500`, `IcePasses = 4500`, `CrustPasses = 1000`, `MogulsPerKPasses = 1200`, `WearPerPassUm = 1`,
  `QualityPassTenths = 1`).
- **GU-08, balking.** A skier whose best lift wait exceeds `Pacing.BalkWait = 3 min` (real, at 1×) with another lift
  reachable goes there; with none, waits and loses satisfaction (GU-13) until GU-06's `LeaveWait`.
- **GU-09, walking.** Inside an Area (NW-15) a skier walks between lift bottoms at 3 mph × `Pacing.SkierSpeedFactor`;
  there is no walking between Areas (the network has no such edge).
- **GU-10 v1, skiing speed.** Along a segment: **base speed by rating band (green 13, blue 20, black 25, double black
  27 mph) × (0.6 + 0.8 × ability) × (1 + 0.15 × Z)**, Z a keyed standard normal clipped to ±3 (MapLibre's formula and
  base speeds, kept), × `Pacing.SkierSpeedFactor`. Speed **varies along the segment**: the submitter (SI-21) ships
  per segment a cumulative-time table over its 25 ft stations from the band speed × clamp(station grade ÷ the
  band's design grade, 0.4, 1.3); the simulation takes the table's total for the exit tick (one lookup) and the
  renderer maps progress through the table, so a dot slows on the runout instead of crossing it at the headwall's
  speed. Skiers enter a trail at least 1 s apart per entry node (kept).
- **GU-11 v2, leaving.** At the end of a stay, or at 4:30, a skier routes to the nearest base by open trails and
  leaves. With GU-07's reachability rule no skier is routed into a dead end; the natural-ground fallback (ski the
  ground to the lowest base) remains only for a trail that closes under a skier mid-segment, and fires a `Stranded`
  event the Guests tab counts.
- **GU-12, the night.** No skiers exist between 4:30 PM and 8:30 AM; the night simulates snow, guns and grooming
  only (TM-06).
- **GU-13 v2, satisfaction, with reasons.** Starts 0.8; each lap: 0.9 × s + 0.1 × trail quality, less GU-17's
  penalties; each wait: **−0.05 per real minute over 2** (so the owner's 7:30 line costs 0.27 and reads; v1's −0.01
  over 5 made it 0.025 and the tab a flat line). **Every change is a typed `SatisfactionDelta` event** in the ring
  (reason id: wait, snow quality, misrated, marginal, crowd, stranded; value in 0.001), so the skier card, the
  Guests tab and the day report aggregate by reason (RollerCoaster Tycoon's thoughts, CS2's happiness factors) and
  the scalar is their sum. GU-18 reads the day's satisfaction at 4:30; nothing else consumes it in Phase 4.
- **GU-18 v1, reputation per band (owner, 2026-11-07: demand follows "rep, and within rep, archetype").** The
  mountain carries four reputations r_b, one per ability band (GU-05), 0–1 in 0.001 steps, starting at
  `Pacing.StartRep = 0.5`. At 4:30 each band with at least `Pacing.RepMinSample = 10` arrivals moves toward the day's
  verdict: r_b += (v_b − r_b) × `Pacing.RepRate = 0.1`, where v_b maps the band's mean end-of-day satisfaction
  (GU-13, counted at leaving, including those who went home from a line) linearly from `Pacing.RepSatLow = 0.5` → 0
  to `Pacing.RepSatHigh = 0.9` → 1. A band that did not come does not move. So a good week lifts a band by about
  0.3, a bad one drops it as fast, and a mountain with no green terrain loses its beginners over a fortnight rather
  than overnight. The headline **Reputation** on the tab is the `BandMix`-weighted mean. r_b is simulation state
  (saved, SI-12; in `SeasonHistory`, TM-15) and part of the golden hash. Amenities, lodging, marketing and the
  season's opening date feed the same four numbers Later; Phase 4 has satisfaction only. (A per-band reputation is
  the smallest thing that gives "who you cater to" without a separate archetype system.)
- **GU-14, the economy scales per visible skier (owner, 2026-11-07).** When tickets and spending arrive they are per
  skier simulated; no multiplier stands between the skiers on screen and the ledger. Lift costs stay real-world
  (LiftPrices); the economy is balanced around that later.
- **GU-15, scripted skiers.** A command spawns N skiers of a band at a base for the style tile (4.10) and tests.
- **GU-16 v2, the snapshot for 4.13 and the render clock.** Per skier: segment id, entry tick, exit tick, lateral
  offset (keyed), state, band; the renderer interpolates along the segment's cached centreline and lifts the dot by
  `HeightAt` (ground + snow) from precomputed samples. Presentation keeps the two newest snapshots (SI-16) and renders
  at **(newest tick − 1) × the preset's real tick**, interpolating skier progress from entry/exit ticks and rope
  travel between the two; it never extrapolates past the newest snapshot. A hold eases the rope over 0.5 s on screen;
  the simulation's travel stops at once. The same record carries the 3D skiers on snow later (LO-06).

### 7.1 As task 4.12 built them (2026-11-09)

Where the code had to depart from §7 as written, it is written down here rather than left for the next reader to find.
Each was approved with the task's plan.

- **GU-02's selected skier rides in the snapshot, not the ring.** A record of 48 segments is about 600 B and an event is
  24 B, so `InspectSkier` publishes that one skier's record as a block of the snapshot, at most every
  `Pacing.InspectTicks`. The other skiers' records never leave the worker, which is what GU-02 is for. `InspectSkier` is
  stamped from its own view sequence, so selecting a skier leaves the state hash alone and a test proves it. The block
  is re-read from the columns at that interval but **carried in every snapshot**: a snapshot is cleared before it is
  filled and the screen reads whichever one is newest, so publishing it only on the tick it was re-read left the panel
  saying "nobody" nine readings out of ten. `InspectSkier` with **−1** means "whoever is next" and the worker picks,
  because only it knows which serials are on the hill: the render column carries serials cut to 16 bits for the dots,
  and after about 65,000 visits a guess taken from there names the wrong skier or none.
- **GU-16's render records are their own buffer, beside the snapshot.** SI-16 put them inside it, but 3,000 skiers are
  48 KB on top of the snapshot's existing 41 KB, and 30,000 are 480 KB: it never fitted. `SkierRenderBuffers` is a triple
  buffer of packed 16 B records (segment, entry and exit tick, lane, state, band, serial), published by a pointer swap
  once a tick; the snapshot carries its tick and count. 4.13 reads the array in place. Queued and riding skiers are in it,
  because LO-02's line and LO-06's ride have to be drawn too.
- **SI-18 and satisfaction at scale.** A per-skier `SatisfactionDelta` for every lap would be hundreds of events a tick
  against a ring of 4,096 and a snapshot of 512, so the reader would miss most of them. The day's **sums** per archetype
  and per reason are the ledger (saved and hashed), and the ring carries the deltas of the selected skier only. The
  closing sweep is one `SkiersLeftAtStop` event, not one per skier. This is the one place a ledger is not a consumer of
  the ring; everything a player can act on is still named, by `SatisfactionReason`.
- **GU-03's cap is on the hill, not on the day.** GU-01 caps the skiers *on the hill at once*; capping the day's demand
  would have halved it, because a stay is three to five laps. Demand is published uncapped and a party that finds no slot
  is counted on a **Cap** line. A party that arrives while the mountain is closed or no lift has a way down is **arrived
  closed**, a separate line: "turned away" stays reserved for the ticket caps and sell-outs GU-03 leaves for later. So
  SI-10's first equation reads **demand = arrived + arrived closed + capped**.
- **GU-08's balking happens in the score.** A lift edge's score already carries its wait (1 ÷ (1 + wait ÷ 5 min)), and
  ski edges compete with it, so a skier turning away from a long line falls out of the scoring rather than needing a
  reachability search of its own. On top of that, a lift whose wait is past `Pacing.BalkWaitSeconds` is dropped from the
  draw while anything else is on offer, and a `SkierBalked` event says so; with nothing else, the skier joins and waits.
  The per-node "lifts reachable without riding" bitset the plan considered is not built: it would be O(edges) per
  decision, and the emergent version gives the same behaviour.
- **GU-17's ratings are the trail's, not the segment's.** The gate reads `TrailRating.Harder(posted, true)` of the
  **trail**, fit reads its sign, the misrate penalty compares the two, and GU-10's base speed uses its band — which is
  what TD-02 v2 defines. A trail with no sign at all (only possible in a save made before posting was required, R1) is
  read by its true rating for all of these, with no misrate penalty.
- **GU-13 and GU-06 pull against each other, and GU-06 wins.** A 7:30 line costs 0.275 of satisfaction by GU-13's
  formula, but GU-06 sends a skier home after four real minutes, so the most a wait can actually cost is about 0.10. The
  four minutes are kept: a mountain that queues its guests loses them from the line, which costs it more than the
  satisfaction would. The formula is tested on its own.
- **GU-09's walking inside an Area is a time, not an edge.** An Area is a single station node (NW-15), so the network has
  no edge to walk along. Each lift carries a **walk-in time** from its Area's centre to its own bottom terminal, which a
  party pays before it joins that lift's line. Path edges are walked as GU-09 says; `DesignNetwork.AutomaticPaths` is off
  today, so there are none yet.
- **GU-07's width is a run's mean.** Nothing in the design stores a width, so the submitter sends each run's footprint
  area over its length, and every segment of that run reads it. A per-station width would be a Domain change.
- **`Pacing.MaxLine` is retired (LO-02).** A line was a ring of 2,048 per lift, which is 6 MB across 256 lifts and still
  too small for a base quad on a holiday once the cap rises. A line and a lift's hidden riders are now chains over the
  skier slots themselves, so a line is bounded only by `Pacing.SkierCap`, costs nothing per lift, and a dump is a walk.
  The scripted feeder (LO-13) takes real slots marked with a feeder archetype, so the lift code has one path.
- **The sidecar's v2 and v3 step.** Those versions wrote each queued skier and rider as a pair of numbers inside the lift
  block. From v4 they are chains over slots, so an older save's lines and chairs are read and let go — counted as having
  left the line — exactly as v1's absent lines were when v2 added them. Everything else comes back.
- **The timing wheel is an index, not a rule.** Skiers are woken from a wheel of `Pacing.WheelBuckets` buckets, so a tick
  costs what is happening rather than what the cap is. A skier due further ahead than the wheel is long shares a bucket
  with a nearer tick, so each bucket is kept sorted by (due tick, slot): a tick's skiers always come out in the same
  order, whatever size the wheel is, and a test holds it.
- **Measured (a test machine, not the reference PC).** At Phase 4's cap the guests cost about **0.007 ms a tick**. A day
  with an 11,000-skier peak on a fifty-lift mountain costs **0.53 ms a tick** — 42 ms of worker per real second at 8× —
  and 30,000 skiers take **13 MB**. Ten times the cap with the same crowd costs no more than the small one, which is the
  property that lets the cap rise.

### 7.2 As task 4.13 built them (2026-11-09)

Task 4.13's departures from §7 and LO-02. The owner approved them with the task's plan.

**Guests Engine v0.1** (the owner's name, 2026-11-09) is the guest system as of task 4.13: 4.12's crowd (§7) with
these rules, the dots, lines, card and follow camera, and GU-10 v3.

- **GU-10 v2, confidence speed (owner, 2026-11-09: "an expert on a green should be zooming, a beginner on a blue a bit
  slower").** A skier's speed on a trail segment is multiplied by **clamp(1 + `Pacing.ConfidenceStepPermille` × (own
  band − the segment's true band), `ConfidenceMinPermille`, `ConfidenceMaxPermille`)**: 0.2 per band, 0.7 to 1.4.
  - The true band is the pitch the skier actually meets.
  - A party goes at its slowest member's speed after the factor.
  - An expert on a green is × 1.4 on top of GU-10's ability term. The cap was proposed at 1.6 and lowered after a
    review: at 1.6 an expert crossed the screen at about 55 mph through beginners at 18.
  - A beginner meets a blue only through a sign posted easier than its pitch (the gate reads the harder rating), and
    goes × 0.8 there.
  - This made **Pacing v4**. `GoldenFoldValue` and `GuestDayFold` were re-pinned; with the factor held at 1 and the
    Pacing table unchanged, both pins stood.
- **GU-10 v3, steepness by ability (owner, 2026-11-09: guests should also move with the steepness of the slope, not
  only their ability).** Each 25 ft station's speed is
  **BandSpeed(trail) × clamp(grade / DesignGrade(trail), 0.4, RunCap(skier)) × clamp(2 − grade / Comfort(skier), 0.5, 1)**.
  - RunCap (how far a skier lets the skis run where it steepens): beginner 1.0, intermediate 1.15, advanced and
    expert 1.3 (v1's cap for everyone).
  - Comfort (the grade past which a skier snowploughs, side-slips and traverses, down to half speed): beginner 18 %,
    intermediate 32 %, advanced 50 %, expert none.
  - An expert's table is v1's exactly, so `BaseMs` (routing, paths) didn't move. Each trail edge also carries a time
    per band (`TrailEdgeFacts.MsFor`, `SimNetwork.EdgeBandMs`), and a party (one band, GU-05) is scheduled from its own.
  - On the 8 % runout of a green every band's factor is 0.53. On a 22 % pitch of a green it is 0.78 / 1.15 / 1.3 / 1.3,
    and on a 40 % headwall of a blue 0.5 / 0.86 / 1.25 / 1.25. Confidence (v2) and each skier's own speed multiply on
    top.
  - The numbers sit in `SkiTimeTable` beside GU-10's band speeds: the worker receives only times, so Pacing (v4) is
    unchanged. No save or sidecar change.
  - `GuestDayFold` was re-pinned. `GoldenFoldValue` stood: the golden script has no guests on trails.
  - The screen draws each dot down its own band's table, and where a band holds back (caution under 1) the dot
    traverses: a swing across the run of up to 0.6 of its half width, every 24 m, phased per skier. That is render
    only; the time down is the worker's.
- **GU-10's table is in Domain (`SkiTimeTable`).** The loop that gave each edge its `BaseMs` is unchanged. Its total is
  still what the worker uses, and the screen maps a skier's progress through the same station table. The two agree to
  the millisecond (a test). `SimNetwork` keeps each edge's start and end along its trail, so the screen finds an edge's
  piece of centreline without re-deriving the network's order.
- **GU-16's record is 24 bytes (v2), and the app publishes it.** 4.12's column was filled only when a test passed a
  snapshot to `Step`. The host now writes it with every snapshot it publishes, paused or not, at the snapshot's own
  tick. The record holds:
  - the whole serial, because about 68 pairs of 3,000 skiers share their low 16 bits;
  - the worker's slot, stable while a skier is on the hill, so the screen keeps easing state per skier;
  - LO-02's rank, 16 bits, because a line can be 300 deep;
  - for a rider, the rope travel at boarding and at release instead of ticks;
  - `Frame.DayStartTick`, for the absolute ticks;
  - the node a skier is choosing or dwelling at (or walking from), because a choosing skier's segment is 0 and would
    otherwise read as edge 0;
  - its satisfaction, cut to a byte, for the Satisfaction colour mode.

  The record is in memory only; nothing about it is saved.
- **`InspectSkier` refreshes on the tick it lands.** It already did: the block is re-read whenever the selection
  changes, and while paused a command applies at once and the host publishes. A test now holds both, because the
  selection bar is 100 ms and `InspectTicks` is a whole second at 1×.
- **SN-31's counters.** These ride in the render frame, view output only (never hashed or saved):
  - per edge, the skiers on it now;
  - its passes over a **rolling face hour** of twelve five-minute buckets, so the layer never flashes empty on the hour;
  - its passes today.

  The lines' lengths are already in the snapshot.
- **LO-02's rows are 7 ft on screen, not 2.5 ft.** A standing skier on skis is about 1.7 m long, so 2.5 ft rows put
  skis three deep through each other.
  - The screen lays a line out 3 ft per column and 7 ft per row, as wide as the carrier's seats.
  - It is laid over a free-space grid at the bottom station, so it never runs into terminals, chair lanes, towers,
    forest, steep ground, water, a run or another lift's line.
  - These are presentation constants: no Pacing row.
- **A line on screen grows as long as it needs to (owner, 2026-11-10, demo findings 1 and 2: "lines should grow as
  long as they need to, to hold every guest in them").** This replaces the plan's "+N" badge and its "No room for this
  line" problem.
  - A fold that meets a tree, a steep patch or another line turns there and steers round it.
  - A line boxed in strings out single file along the shortest open way to ground where it can fold again.
  - With no open ground in reach, it folds on, full width, over trees or steep ground right where it is, so it stays a
    line at its lift. Only a line hemmed in by hard ground even so strings out single file through the soft ground. It
    never stands on a terminal, a lift's line or a run.
  - The design build lays each line's first 100 places, and the screen adds 100 more when a line comes within 50 of
    its end. Places only append, so a skier's place never moves.
  - Nobody stands in a pile past the end: that pile was the two findings.
  - A skier joining a line reaches its place in about 1.5 s, however far off it is. A row forward is a short walk. At
    walking pace, newcomers to a distant tail were drawn as a loose stream across the snow.
  - Render only: LO-02's line in the worker is unchanged.

## 8. Snowmaking

MapLibre's snowmaking was a one-off pressure analysis run from a button, with the wet bulb typed in; its guns made no
snow and used no water. Phase 4 makes it an operating system (owner, 2026-11-05 and 2026-11-07).

### 8.1 WS · Water sources

- **WS-01, sources.** Lakes (LK-01) the player selects, ponds and dams (PD). Each has a pool volume, a level, an
  intake (WS-05) and a ledger (SI-10).
- **WS-02 v1, volume and level.** Lake volume = area × mean depth (LK-02); pond and dam volume from the graded surface
  (PD-04, PD-09). Level falls with drawdown by the stage–storage curve of the graded bowl (ponds, dams) or as a
  prism (lakes).
  **v2 (4.14 PR B):** the earthwork keeps every wet 1 m point's depth below full pool in 0.1 ft bins; the curve holds,
  at each 0.1 ft step L, the exact area and V(L) = Σ(L − z) over the points below L, in whole gallons. The level of a
  stored volume reads back by binary search with integer interpolation. A lake's prism uses the player's depth if set.
  All water terms run on **calendar time** (WX-22: one face hour is 121/42 calendar hours), so a stream's cfs and a
  draw's gpm compare directly with the dates on screen.
- **WS-03 v1, inflow to a dam** from the dammed stream's width (OSM `width` or the defaults: stream 8 ft, river
  46 ft): **≤ 3 ft: 1 cfs; 6.5 ft: 3.5; 13 ft: 11; 26 ft: 35; 50 ft: 106; 100 ft: 353; 200 ft: 1,060; wider: 2,650 cfs**
  (MapLibre's table in m³/s, kept) × a season factor (`Pacing.InflowSeason`: Oct–Nov 0.8, Dec–Feb 0.6, Mar 1.0,
  Apr 1.5, May–Sep 1.0, from the site's record via WX-07; tuned at 4.14).
- **WS-04, recharge of a pond.** A pond with no stream gets runoff from its catchment (SN-10's runoff over the cells
  draining to it, a D8 fill of the static inputs) and nothing else; a spring-fed override (gpm) is the player's.
  **v2 (4.14 PR B):** a priority flood over the 8 m mean heights climbs from every outlet at once (each water cell and
  the field's edge), so each land cell drains to the first outlet its water reaches: the land round a pond in its own
  bowl drains into it, not over its rim. Ties go by the order cells were reached (sides before corners). Each cell's
  runoff for the landed hour (SN-10: the rain on bare ground, else the melt's runoff) is summed into the source it
  drains to. A source lake refills the same way and spills at its natural level. Water landing on a source's own
  cells isn't counted in v1.
- **WS-05 v1, the intake and the minimum pool.** The intake sits at the source's full-pool elevation minus
  `Pacing.IntakeDepth = 6 ft`; its head is the **current** level (MapLibre's fixed full-pool head is changed). A
  source stops supplying at `Pacing.MinPool = 10 %` of volume (alert, TM-12). A natural lake may be drawn down at
  most `Pacing.LakeDrawdown = 3 ft` below its surface (a permit rule; alert at the limit). The source card shows
  **"days of making left"** at the current draw: on a lake the drawdown limit is the only water tension in Phase 4,
  so it must be visible.
  **v2 (4.14 PR B):** "Making left" reads the days at the last hour's net draw and the date it runs out ("12 days ·
  to Jan 9"); evaporation may still take a source below its floor. Alerts (events 41–43) at most once per source per
  face day. A Test draw (0–5,000 gpm, 250 steps, saved) draws from a source until 4.16's guns do.
- **WS-06, spill.** A full pond or dam spills inflow (ledgered) rather than overtopping.
- **WS-07, evaporation.** 0.01 in per day of open water (small; ledger).
- **WS-08, stream lines in the package.** Dams need the stream's line and width: the area package gains the OSM
  waterway vectors it already fetches but only rasterises (a format change, §12). The same file carries the names of
  OSM water areas, bound to LK-01's bodies (LK-10).
- **WS-09, pumped-only ponds** (owner, 2026-11-16, finding F5). A pond either **fills naturally** (WS-04's runoff and
  spring) or is **pumped only** (lined: no runoff, no spring); it then gains water only through WS-11. MapLibre's ponds
  never filled ("this pond will not fill on its own"); 4.14 lets the player choose. Dams always fill naturally (WS-03).
- **WS-10, starting empty.** A new pond or dam starts **full** (SI-14, the default) or **empty** (the player's choice),
  then fills by WS-03/04 or WS-11. A save's existing sources keep their stored water.
- **WS-11, transfers between sources.** Water moves from one source to another only through a pump house (4.15,
  HY-01): the simulation's transfer debits the source (stopping at its MinPool or a lake's drawdown limit, WS-05) and
  credits the target (up to full pool), both ledgered (SI-10: pumped out, pumped in). 4.14 owns the transfer; 4.15 owns
  the pump house and pipe that perform it.

### 8.2 PD · Ponds and dams (earthwork)

MapLibre's constants, kept, in imperial (the [reference inventory](phase0-0.1-reference-inventory.md) records the old
pond and dam doctrine):

- **PD-01, the pond ring is the waterline** at full pool; the berm sits outboard; design = max(fill envelope, min(ground,
  cut envelope)) by signed distance from the ring.
- **PD-02 v1, constants.** Freeboard **2 ft** (0.6 m); crest **11.5 ft** (3.5 m) wide; water face **3:1**; outer face
  **2:1**; cut **1:1** (TB rules); maximum reach **820 ft** (250 m); excavation 0–**50 ft** (15 m); berm height ≤
  **65 ft** (20 m) ("dam a stream instead"); area ≥ **1,100 ft²** (100 m²); the ring simple and inside the core.
- **PD-03, the suggested pool** = mean ground inside the ring rounded up to 1.6 ft (0.5 m) + 3.3 ft (1 m).
- **PD-04, the pond's bill and capacity** from the graded raster (cut, fill, balance; capacity = Σ depth × cell area
  on the geodesic area), as the trail bill (GR-08).
- **PD-05, dams: the first click sets full pool**; the second end snaps to the same contour within 250 ft (75 m), at
  least 16 ft (5 m) away; the alignment crosses exactly one stream (WS-08).
- **PD-06 v1, dam constants.** Crest = full pool + 2 ft freeboard; deck 11.5 ft; upstream 3:1; downstream 2:1; height ≤
  **130 ft** (40 m); the flood is a 4-neighbour fill to full pool from the upstream side (median DEM 65/165/330 ft
  along the stream decides which side), refused if it reaches the raster edge; re-flooded on the graded surface.
- **PD-07, a spillway** (new, MapLibre had none): every dam has one at full pool, so WS-06 holds; no overtopping.
- **PD-08, ponds and dams are design entities**: authored shapes with derived earthwork (SH-05), undo restores heights
  exactly, core only (SH-06), saved (§12).
- **PD-09, volume on the graded ground** = Σ (full pool − graded height) × cell area over the flooded cells.

Guardrails (owner, 2026-11-16, finding F4: the game stops a dam or pond no engineer would build; MapLibre had none of
these beyond its height and reach limits):

- **PD-10, no cliff edges.** An embankment or berm whose faces never meet the ground within its reach (the ground falls
  away faster than the 2:1 face, as at a cliff's lip) is refused: "it stands on a cliff edge".
- **PD-11 v1, worth building.** Water stored against earth moved (dam: fill; pond: cut + fill), by volume: under
  **1:10** the build is refused ("moves N× more earth than it holds water"); under **1:1** it is allowed with an amber
  warning.
- **PD-12, a dam starts at a stream.** The first bank must be within **250 ft** of a stream line (WS-08), or of the
  streams body on an area without lines; elsewhere the click is refused ("click beside a stream").
- **PD-13, a minimum dam.** Full pool stands at least **5 ft** over the lowest ground on the dam's line.
- **PD-14, the review shows the case.** The dam review lists dam length against embankment length and water stored per
  cubic yard of fill, so a poor site reads as poor before PD-11 refuses it.

### 8.3 HY · Hydraulics

- **HY-01, the network.** Nodes: intake, pump, pump house (a building that owns one pump), junction, hydrant, valve
  (new: open/closed per pipe end, for isolating a branch). Pipes between nodes with a diameter from **4, 6, 8, 10, 12,
  14, 16, 18, 20, 22, 24 in** (default 8). Guns are not nodes: a gun hangs on one hydrant within a **50 ft** hose
  (kept), one gun per hydrant.
- **HY-02, connectivity.** Explicit only: a pipe connects where it ends on a node; crossings don't connect (kept).
  Junctions appear when a pipe snaps onto another. **Loops are allowed and solved as loops** (SR8, proposed:
  MapLibre drew loops but solved a derived tree).
- **HY-03 v1, the pipe profile.** Pipes are buried `Pacing.PipeBury = 6 ft` below the ground and sampled every
  **82 ft** (25 m) along their route (kept); the **highest point** of each pipe is a pressure check node (new: MapLibre
  checked only the ends).
- **HY-04 v1, head loss (owner, 2026-11-07: the US coefficient).** Hazen–Williams:
  **h_f (ft) = 10.44 × L (ft) × Q (gpm)^1.852 ÷ (C^1.852 × D (in)^4.87)**, C = **120** for every pipe (kept). Worked
  example 1 from the ideas doc: 1,000 gpm through 1,000 ft of 8 in gives **21.2 ft** of friction (the doc's 21.7 used
  the SI coefficient 10.67 with US units; changed). Static head = elevation rise; velocity head is zero (the ideas doc's
  assumption, kept); pressure (psi) = head (ft) ÷ 2.31.
- **HY-05 v1, pumps.** A pump has horsepower and efficiency (default 85 %, kept; the pump house's 1,000 hp fixed,
  kept) and adds head **H = 3,960 × hp × η ÷ Q** (ft, gpm: the ideas doc's and MapLibre's constant-power rule,
  kept), **capped at a shut-off head of 1.5 × the head at the pump's rated flow** (`Pacing.PumpShutoff`; new: MapLibre's
  head went to infinity at low flow). Rated flow is the player's setting (default 1,000 gpm). A pump has a suction and
  a discharge end; an off pump passes water freely (kept).
  **HY-05 v3 (Bug Bash 2 BB132, 2026-12-16), a booster says what it adds.** (v2, task 4.15, was built and never
  written here: a pump holds a pressure setpoint as long as its power lasts, 600 psi for a pump house and 300 psi for a
  booster, ±25 psi on its card; off, it passes water forward only.) The booster tool's message gives what a booster
  would add at the spot under the pointer, from the network solved with the booster there and the guns as they are
  set: "Adds 300 psi here: 611 psi in, 911 psi out", "Adds only 200 psi here: the line already carries 800 psi and
  the pipe limit is 1,000 psi", or its power limit. A pump's card reads "+200 psi of 350 psi" when it adds less than
  its setpoint.
  **Booster size (Bug Bash 2 BB121, owner 2026-12-16: a horsepower choice on the card, not boosters side by side).**
  A booster's card steps its horsepower by 250 between 250 and 2,000 hp (`SnowRules.BoosterHpStep`, `MinBoosterHp`,
  `MaxBoosterHp`) and says how much water that size holds its setpoint for ("Holds it to 1,214 gpm" at 250 hp and
  300 psi: 3,960 × hp × η ÷ head). The horsepower was already saved with each pump, so no saved format changes. A
  pump costs nothing to build or run yet, at any size.
  **The pump house too (owner 2026-12-16).** Its card and the Pump house tool size its pump the same way, 250 hp a
  step from 250 to 5,000 hp (`SnowRules.HouseHpStep`, `MinHouseHp`, `MaxHouseHp`); HY-11's floor refuses a size its
  compressor leaves no room for, and the tool's compressor slider comes down to fit a bigger pump.
  **Line end not joined (HY-09 25, owner 2026-12-16).** A line's loose end within 50 ft (`SnowRules.NearMissMm`) of
  a line it is not joined to is a warning that names both: "Line 21 ends 32 ft from Line 11 and is not joined to
  it". The line it branches from does not count (a short stub off a main).
  **Water flow map's floor (owner 2026-12-16).** The legend's Show choice, "10 gpm and up" by default, draws a pipe
  carrying less than the least water any gun's stage draws (`GunCatalog.LeastStageGpm`) as no flow, with no arrows;
  "All water" draws every flow. The readout under the pointer always gives the true flow.
  **Before placing (owner 2026-12-16).** The Inline pump tool's window has the same horsepower choice (a slider; it
  stays for the next booster) and a "Pushes" switch, Away from the house or Towards it (Enter flips it too; it goes
  back to Away after each booster). The message under the pointer answers for the size and direction chosen.
- **HY-06 v1, the solver.** The global gradient method (Todini's, a Newton scheme on heads and flows) with the
  continuation in pump power MapLibre used (0.1 → 1.0 in five stages), tolerances **0.01 gpm** and **0.01 ft**,
  100 iterations per stage, a halving line search; the derivative floor 0.01 gpm. MapLibre's non-positive-derivative
  guard, which returned from inside a loop and never aborted, is **fixed**: a non-positive derivative stops the stage.
  Guns are fixed demands per stage (SG-03), so the system is linear in the guns and the solve is well posed.
  **HY-06 v3 (Bug Bash 2 BB131, owner 2026-12-16: "boosters appear to pump in loops without any source of water"),
  a booster's one-way valves.** Where open lines lead from a running pump's outlet back to its own inlet, the pump
  pushed water round them and added little past them (3,229 gpm round a loop on the owner's resort, none of it from
  the reservoir). The compile now puts a one-way valve on every such way back. The player sets nothing.
  - **Which lines.** For each running pump, highest inlet first: the shortest way back from its outlet to its inlet
    over open lines (pumps, intakes and outlets one way only, never through the water) gets a valve; again until no
    way back is left.
  - **Where on the way back (the owner's pick, 2026-12-16).** Only on a stretch the way back runs against the supply,
    towards the water as the network stands without that pump. A way back that climbs above the pump: the first such
    stretch past its top that comes down below the pump's own height, so every gun above the pump is on its boosted
    side and nothing below it takes its pressure. A way back that never climbs above the pump, or never comes back
    below it: its last such stretch, where it rejoins the pump's supply. A valve that would cut anything off from the
    water is not placed; the next stretch is tried. (The other rule tried, a valve at the top of the way back, cut the
    highest guns off: 13 of the owner's 22 top guns ran where this rule runs 20.)
  - **In the solve** it works like a pump's check valve: shut at the start while its pump runs, shut when water would
    run back, open when the heads push water up it. Hydrants on the way back keep their water from whichever side
    stands higher. A pump that is off has no valve, and the network solves as it did before.
  - **Not saved.** The valves are worked out at each compile, so no saved format changes.
  - **On screen.** A small arrow mark on the line, the way water may go; a click opens its booster, whose card lists
    the lines ("One-way valves: Line 7, Line 11"). "Why this pressure" does not pass a shut valve.
- **HY-07 v1, pressure limits.** A gun needs **200 psi** at its hydrant (kept). Pipes have a **1,000 psi** class
  (`Pacing.PipeClass`): a warning above 800, a refusal (the pump throttles to the limit) above 1,000 at any node or high
  point. Velocity above **15 ft/s** (Q ÷ (2.448 × D²)) warns. A high point below atmospheric (negative gauge) warns
  "air lock" and the branch past it carries nothing.
  **HY-07 v2 (Bug Bash 2, 2026-12-15), which pump throttles.** Only the pumps that push the over-class stretch give
  way: the stretch is everything joined to the worst node by pipes, reaching back through a pump that is off or
  already throttled to nothing, and the operating pumps that discharge into it throttle by the excess, counted from
  what they add at that moment (less than the setpoint at the power limit). v1 cut every operating pump on the
  network by the same amount, so a booster high on the mountain lowered the pump house's pressure on lines it never fed.
  **HY-07 v3 (Bug Bash 2 BB132, 2026-12-16), from the water outward.** Each round, the over-limit node taken in a
  network is the one the fewest running pumps from the water (ties: the highest pressure), not the worst anywhere; its
  stretch's pumps give way as in v2. A pump house over the limit is therefore held before the booster above it, and
  the booster is cut only by what is still over once the house is held. In v2 a throttle was never given back: a
  booster was cut by 250 while the house still stood at 1,100, then the house was cut and the booster stayed cut,
  adding 96 psi where 200 fits (a house set to 1,100 with a 350 psi booster 462 ft above it now ends at 1,000 and 200).
- **HY-08 v2, when it solves.** A solve is **requested, not run**, in the tick in which the network, a schedule, a
  valve, a source level (by ≥ 1 ft) or the wet-bulb stage of any gun changed; it runs as a job on the band pool
  across ticks and its result applies at request tick + `Pacing.SolveLatencyTicks = 5` (fixed, so replay is exact),
  the last good solution standing meanwhile; a job unfinished at its apply tick **stalls the tick** (SI-11), never
  applies late. Guns that can't get 200 psi are **shut off in order** (SG-07) and the network re-solved inside that
  one job, at most `Pacing.MaxResolves = 10` times; a failed job leaves the last good solution and raises an alert. (Every gun changes stage at the same face hour, so without this the hour roll would
  put ten solves in one tick.)
  **HY-08 v3 (Bug Bash 2, 2026-12-15), which guns go.** Shutting a gun off only raises the pressure elsewhere, so only
  the guns short with every asked gun running can go. Those short even with all of them off go first (no other gun's
  going helps them, and they take no other branch's guns with them); the rest go in SG-07's order, the fewest that
  leave every running gun its pressure, found by halving inside the ten re-solves (when those run out, the last count
  known to be enough goes). Diagnostic 12 says what the gun would have had with every gun running when its hydrant
  reads above its minimum once it is off. v2 shut off half of the short guns a round and never looked back: on a
  240-gun network 204 went where 195 had to.
  **HY-08 v4 (BB122, owner 2026-12-20), trails take turns.** Where the short guns stand on trails, the guns that may go
  are every running gun of a trail on their networks (a gun on no trail is a trail of its own). The hopeless go first
  (short with all of them off); then whole trails go in SG-07 v3's order, the fewest found by halving on the trails'
  boundaries; then the last trail to go is halved gun by gun, so it still runs what fits beside the trails left on.
  A gun off for its turn is **Waiting** (GunState 8, not a problem, no diagnostic); only the hopeless are short of
  pressure (diagnostic 12). Before, only the short guns went, one by one, so the guns left running were scattered over
  many trails and every gun off was a problem (195 on the owner's resort on a cold night).
- **HY-09, diagnostics (numbered; every one has a test).** 1 a pump house has no water (no source in reach and no
  inlet pipe; HY-11); 2 gun not on a hydrant; 3 hydrant on
  no pipe; 4 no route from a source to this gun; 5 pump has an end with no direction; 6 pump needs an inlet and an
  outlet; 7 an operating pump faces away from the source; 8 unresolved elevation; 9 pump needs positive horsepower and
  an efficiency in (0, 1]; 10 the equations did not converge; 11 pump has no forward flow (reverse / below rated);
  12 gun short of pressure (shut off); 13 pipe over its pressure class; 14 velocity high; 15 air lock at a high point;
  16 source at minimum pool; 17 lake at its drawdown limit; 18 gun short of air (SG-06); 19 valve closed isolates
  these guns; 20 gun forced on while too warm (water drawn, no snow; SM-02); 21 a pump house too far from its water
  (HY-11); 22 a line carrying hydrants joins a pump house's inlet (no pump pressure reaches its guns; HY-11); 23 a
  line ends on something that isn't in the network (remove it and lay it again); 24 an operating pump's water runs
  round a loop of open lines back to its own inlet, so it adds little past it (a warning: it names the loop's lines
  and one end valve that ends the loop and cuts nothing off; Bug Bash 2, 2026-12-15). (1–11 are MapLibre's list, kept
  and renumbered; 12–24 are new.)
  **24 since HY-06 v3 (2026-12-16):** raised only for a pump no one-way valve can be placed for; a booster on a loop
  otherwise gets its valves and no warning.
  **Branches (task 4.16 round 3, owner 2026-12-02, finding F7).** A line may start or end on another line's
  junction or hydrant. Lines compile in ID order and IDs are keyed hashes, so a branch comes before its host about
  half the time: a junction's or hydrant's hydraulic node is made by whichever line needs it first (the compile
  used to throw, the tool showed a stale "can't" and the game kept solving the network as it was before). A
  network that compiled before keeps its node order and its results.
- **HY-10, the pressure overlay.** Pressure at every node and high point, coloured over the pipe, range at least
  10 psi (kept), as an info layer.
- **HY-11, a pump house's water (task 4.16, owner 2026-11-23).**
  - **Reach.** A house drawing from a pond, lake or stream stands within 300 ft (`SnowRules.HouseReachMm`) of its
    water, measured from the house's centre to the nearest shore. Placing it there takes that source; placing it
    farther away makes a pipe-fed house. A house that is later out of reach (its pond redrawn) is not refused: it draws
    nothing and raises diagnostic 21, "Too far from its water: 340 ft, reach is 300 ft."
  - **Inlet or discharge.** Every pipe end at a house joins either its **inlet** (the water side, its suction) or its
    **discharge** (the far gable, after the pumps). A pipe snapped to a house takes the nearer socket; the pipe card
    switches an end. Only a pump house has an inlet. Houses therefore run in series: a house at a far lake pumps a
    transfer main into a booster house's inlet, and the booster lifts it to its own setpoint. A house with neither a
    source in reach nor an inlet pipe has no water (diagnostic 1).
  - **Pump only.** A house's compressor runs from 0 cfm ("Pump only": no air for the guns) to the floor's limit.
  - **The floor.** Pumps and compressors share one 2,000 sq ft floor: 0.40 sq ft per hp plus 0.13 per cfm, so at most
    15,000 cfm with no pumps, and 12,000 cfm beside the default 1,000 hp.
  - **Saves.** Save v20 (shape 20) stores each pipe end's side; an older save's ends at a house are all discharge, and an
    older compressor over the floor is trimmed to what the floor holds, its pumps kept.

### 8.4 SG · Guns

The guns are the [SLE stick guns (10, 20, 30 ft) and the ground gun](snow-guns-sle.md). The ideas doc's gun table is
re-specified for them; its real maker name does not appear here or in code (A2).

- **SG-01 v1, the SLE stages by wet bulb** (the ideas doc's table, kept; water and air per gun):

  | Stage | Wet bulb ≤ | Water | Air | Conditions |
  |---|---|---|---|---|
  | 1 | 28 °F | 18 gpm | 56 cfm | Marginal |
  | 2 | 24 °F | 28 gpm | 56 cfm | Fair |
  | 3 | 19 °F | 38 gpm | 56 cfm | Good |
  | 4 | 14 °F | 48 gpm | 16 cfm | Excellent |
  | 5 | 9 °F | 58 gpm | 16 cfm | Optimal |

  A gun runs at the coldest stage its hydrant's wet bulb allows; above `Pacing.TooWarmF = 28 °F` it is **too warm**:
  on Auto it takes nothing; forced On (SM-02) it draws stage 1's water and air and makes no snow. The wet bulb is
  the gun's cell's (WX-02), not a typed number.
- **SG-02, pressure.** Minimum **200 psi** at the hydrant (kept); demand per stage is fixed and does not rise with
  pressure (kept: the ideas doc's "output is a direct function of water flow").
- **SG-03 v1, throw and footprint.** Throw **30 / 80 / 125 ft** for the 10 / 20 / 30 ft sticks (kept); the ground gun
  **30 ft**. The footprint is an elongated Gaussian down the gun's aim, length = throw, width = throw ÷ 3, bent
  downwind by the hour's wind: its centre moves wind (mph) × 2 ft, its width grows 20 % per 10 mph; above
  `Pacing.GunWindLimit = 25 mph` the gun stops (the snow blows off the trail). The footprint is a **stencil** (cell
  offsets and integer weights summing to one) recomputed only when the gun's aim, stage or the hour's wind bucket
  (`Pacing.WindBucketMph = 5`) changes, at most once per face hour; the tick adds rate × stencil with no
  transcendental call (SI-09). Gun models live in a `GunCatalog` beside the lift catalog: data, not a switch.
- **SG-04, mounts.** The stick guns are towers (permanent); the ground gun is the sled: movable to any hydrant within
  the hose. The ideas doc's sled/tower split and prices (7,000 / 7,000 / 8,000 / 9,000 $) are kept for the economy
  later; not charged in Phase 4 (SI-14).
- **SG-05 v1, output.** Snow made per hour = water (gpm) × 60 × (1 − `Pacing.GunLoss = 15 %`) gallons of SWE →
  managed snow at SN-03's density: at stage 4, 48 gpm makes about **820 ft³ of snow an hour**; a 16-hour night about
  **13,000 ft³**, which is 1.7 ft over a 50 × 150 ft footprint. The lost 15 % is ledgered (sublimation and drift).
- **SG-06 v1, air (SR7, decided 2026-11-07: compressor capacity, no air network).** The snowmaking system has every
  input it needs to run as a real one in Phase 4 (owner): water, pressure **and air**. The pump house has a compressor
  of `Pacing.CompressorCfm = 2,000 cfm` (a second one is an upgrade later) shared by every gun it feeds, with air
  lines assumed to run beside the water pipes (no air pipes, no air solver). Each running gun draws its stage's cfm
  (SG-01); when demand exceeds supply, guns drop out in SG-07's order until it fits (diagnostic 18), so air is a limit
  the player plans around, not a second network to draw.
- **SG-07 v1, drop-out order** when water, pressure or air runs short: by the trail's **priority** (a number the player
  sets per trail; SM-02), then lowest hydrant pressure first, then furthest from the source.
- **SG-07 v2 (task 4.16 commit 3).** Each gun asks at the priority of the trail it belongs to (SM-01 v2); a gun on no
  trail asks at 3. The order is unchanged: priority 5 drops first, then lowest pressure, then furthest from water.
- **SG-07 v3 (BB122, owner 2026-12-20: all four defaults).** Each gun also asks with its trail (a stable key: the
  trail's place in the plan's id order) and whether any gun of that trail has made snow tonight (since noon, from the
  saved ledger, so a reloaded game takes the same turns). The order is: priority 5 first; then a trail that hasn't run
  tonight before one that has (a running trail keeps its turn); then by trail, the highest key first, so a trail's guns
  lie together; then, inside a trail, lowest pressure, then furthest from water, then by id. A trail that reaches its
  target stops asking (SM-02's latch, unchanged), which frees the water for the next in line. The Water line tool sizes
  a new line for its own guns with the rest off (a second row: with every gun on the mountain asking); the Snowmaking
  tab and a pump house's card, while the every-gun answer is shown, say how many guns the network can run at once.
- **SG-08, taking the network apart (Bug Bash 2 BB105, owner 2026-12-15: "I just need a delete option"; water lines and
  hydrants are removed, never moved).** Every snowmaking part can be removed, each removal one undo step:
  1. **Its card's Remove** (and **Delete** with the card open), as the building card's (BP-09).
  2. **The Snowmaking tab's Remove tool (X)**, the one that takes ponds and dams: the part under the pointer lights
     red. A gun, a hydrant or an inline pump goes on the click; a water line or a pump house is selected first, with
     what goes with it lit and said, and a second click or Enter removes it (Esc keeps it).
  3. **The gun lasso's Remove** (Do: Select), for many guns together.
  A water line takes the hydrants and inline pumps on it, and the hydrant at a free end; a hydrant or junction another
  line ends on stays as that line's end. The guns on hydrants that go either stay where they stand, unhooked, or go
  too: the card offers both buttons, the tool has "Guns too" (on by default). A pump house leaves a junction where its
  lines met, and its pad goes back to the ground in the same step. A line's end can't go alone.
- **SG-09, no two guns on one spot (BB105).** A new gun stands at least `SnowRules.GunSpacingMm` = 6 ft from every
  other gun: the gun in hand shows red there and a click places nothing, so a double click leaves one gun. Fill
  hydrants leaves a hydrant free where its gun would stand on another. Guns already closer (older saves) stay.
- **SG-10, placing guns faster (Bug Bash 2, owner 2026-12-15: "place guns generically").** In the Snow gun tool:
  1. **Add hydrant** (a tick box under Place, off by default): a gun placed with no free hydrant in its hose's reach
     brings a new one, at the allowed spot nearest the gun on any water line the hose reaches (10 ft clear of the
     line's ends and its other hydrants, HY-01). The hydrant and the gun are one undo step.
  2. **A drag in Place sweeps.** With the button held, each free hydrant the pointer passes (it crosses the line drawn
     across the water line at that hydrant, within the hose's 50 ft) gets a gun 10 ft off the line on the side the
     pointer passed, aimed straight away from the line. Nothing is built until the button comes up; the sweep is one
     undo step. A press becomes a drag after 4 pixels, and a press that passes no hydrant places the one gun in hand
     where the button comes up.
  3. **Fill hydrants follows the pointer:** its guns stand on the side of the line the pointer is on (it was always
     the left), aimed straight away from the line like every placed gun (owner 2026-12-15; they used to aim back
     across it).
  4. **Do: Hydrant has a "Gun" list**, None by default. With a model picked, each new hydrant comes with that gun 10 ft
     off the line on the pointer's side, hooked to it, in the same undo step.
  5. **The Water line tool has the same "Gun" list** (None by default) for the hydrants a new line lays, with a "Guns
     on" Left / Right switch (looking along the line). The line, its hydrants and their guns are one undo step.
- **SG-11, what moves (owner 2026-12-15: hydrants and water lines "are only deletable, guns moveable along with
  buildings").** A gun's card has **Move**, as a building's (BP-09): the gun rides the pointer at its own aim (Ctrl+wheel
  turns it), a click stands it there and its hose hooks to the nearest free hydrant in reach, its own included; with
  none in reach it stands unhooked. Its model and its Auto / On / Off setting stay. One undo step; Esc leaves it where
  it was. Water lines, hydrants and inline pumps don't move: remove them and lay them again (SG-08).

**Task 4.16 (owner 2026-12-01: every gun its own throw, output and snow made, from its real equivalent).** These
replace SG-01 v1, SG-03 v1 and SG-05 v1; SG-02 becomes the model's own minimum; the code is `GunCatalog` (one row a
model, any number of steps) and `GunYield`.

- **SG-01 v2, each model's own steps by wet bulb.** A model has its own steps (wet bulb at or below, water, hill air),
  its own start (the warmest step) and its own loss. The SLE sticks are six-step low-air tower guns: steps at
  28 / 25 / 22 / 18 / 14 / 9 °F, **8 cfm at every step**; water 10–45 gpm (10 ft), 12–70 (20 ft), 14–85 (30 ft). The
  ground gun has four steps (28 / 24 / 18 / 12 °F, 10–40 gpm, 8 cfm). The CSE fan gun, on its wheeled carriage or its
  platform tower (two models, the same gun; placeable since 4.33's models merged, owner 2026-12-02), has five
  (30 / 26 / 21 / 15 / 9 °F, 22–142 gpm), needs no hill air (its own compressor; 26 kW shown, not charged) and starts
  warmer, at **30 °F**. Too warm for its model (above its start), a gun on Auto takes nothing;
  forced On it draws step 1 and makes no snow (diagnostic 20). The card reads "step n of N" for the gun's own N.
- **SG-02 v2, pressure.** Each model's minimum: **200 psi** for the SLE guns, **100 psi** for the fan gun.
- **SG-03 v2, footprint.** As v1, with each model's width divisor: throw ÷ 3 for the sticks and the fan gun, ÷ 5 for
  the ground gun (narrow). Throw 30 / 80 / 125 ft (sticks), 60 ft (ground), 150 ft (fan)
  (owner 2026-12-06, commit 3: the ground gun was 30 ft, its plume too close to it; the fan gun 225 ft, too far). Above
  `Pacing.GunWindLimitMph = 25` a gun draws nothing that hour and its card says why. *(Its shape: see v3.)*
- **SG-03 v3, a fixed landing patch (task 4.16 round 2, owner 2026-12-01: "assume they are fixed in their positions";
  no wind effect; "the gun should have the centre of its whale further away").** A gun's snow lands in one patch that
  depends only on its model and its aim (set when it is placed, across its water line, on the side clicked; there is no
  aim step). Along the aim, for a throw T: nothing within **0.25 T**, the most at **0.7 T**, nothing past **1.15 T**
  (raised cosines up and down). Across it a teardrop: the model's full width (T ÷ its divisor) at the far end, half of it
  nearest the gun. A tenth of the water falls as a dusting skirt half as wide again and 0.1 T longer each way, so the
  edge fades. The wind moves none of it; it only stops the gun (above). Integer weights summing to 65,536 on 1 m cells
  (`GunStencil`); the tools draw its outline. A 20 ft stick drops nothing within 20 ft, most at 56 ft, none past 92 ft.
- **Gun aprons (task 4.16 round 2).** Every gun's patch, and 2 squares (16 m) round it, is split into fine snow
  squares in the trail layout (owner −1: no trail's), so a whale is drawn and slumps at 1 to 4 m on a trail or off one;
  grooming and skier wear skip them. A gun placed, moved or removed rebuilds the layout; with no guns it is the same
  bytes as before.
- **SG-05 v2, the yield rule.** Worked the same way by the worker, the tools and the report, integers only:
  1. the step from the gun's wet bulb (above);
  2. **drawn** in a face hour = the step's gpm × the face hour's water seconds ÷ 60, where a face hour is 121 ÷ 42 ≈
     2.88 real hours of water (WX-22, as the storms and the sources have it): 10,371 s;
  3. **landed** = drawn × (1 − the model's loss): 25 % (10 ft, ground), 20 % (20 ft), 15 % (30 ft), 10 % (fan); the
     lost share is ledgered as drift and evaporation;
  4. **where**: the stencil (SG-03 v3) on 1 m cells; the fine squares (a trail's or a gun's apron) take it as fine snow,
     any other as its 8 m cell;
  5. **depth**: the cell's water becomes machine made snow (MM) at `Pacing.GunSnowDensityKg = 400`: 1 mL on 1 m² is
     1 µm of water, 2.5 µm of snow; then the pile slumps (SN-27 v3).
  Worked: a 20 ft stick at step 4 (18 °F, 46 gpm) draws 7,951 gal in a face hour, lands 6,360, makes **2,126 ft³** of
  snow. Gallons for an acre-foot of snow: 174k (10 ft, ground), 163k (20 ft), 153k (30 ft), 145k (fan), against the
  industry's 160–180k. `GunSnowTests.YieldReport` prints every model's every step (demo 138).
- **SG-06 v2, air.** Only guns that need hill air draw it; at 8 cfm a 5,000 cfm compressor carries about 600 SLE
  sticks, so water and pressure decide.
- **SM-03 v2, the deposit (task 4.16).** The worker solves the hour cold (HourStepSnowmaking), draws each gun's water
  from its feeding sources by share (WS-05; short, each gun its share) and holds the landed water until the hour's
  snow lands (the same tick, so the snow job stays one job); then each stencil adds its water to its cells. Every mL is
  in one ledger term (**SM-06**: drawn = lost + landed + spilled + off the map + waiting), each gun keeps its
  remainder, and the field's resort term holds what landed. Per gun the worker keeps the step, gpm, run hours, snow
  tonight (since noon) and this season, and the season's gallons: the card's figures (sidecar v17).

### 8.5 SM · Making snow

- **SM-01, guns belong to trails.** A gun is assigned to the trail whose footprint its own footprint overlaps most
  (changeable by the player). A trail's guns share its schedule and target.
- **SM-02 v3, schedules (SR9, owner 2026-11-07: "they operate as auto now", then "guns also have a manual on/off
  for testing").** Per trail one switch, **Make snow: on / off**, and a priority (1 high – 5 low). A trail switched
  on runs its guns **automatically whenever the weather allows**: they start when the hydrants' wet bulb is ≤
  `Pacing.AutoOn = 27 °F` and stop above `Pacing.AutoOff = 28 °F` (hysteresis), with a **30 min** minimum run (face
  time), in any hour of the day or night, until the trail reaches its target. Each hydrant reads the hour's wet bulb
  plus a keyed offset of ±`Pacing.WetBulbJitterF = 0.5 °F` and each gun starts after a keyed delay of
  0–`Pacing.GunStartJitterTicks = 300`, so plumes and stages come on across the hour instead of 500 in one frame (a
  mountain, not a robot; all keyed, SI-06). Default **aim** is perpendicular to the trail toward its centreline from
  the gun's side, 15° downhill (player-adjustable Later). The trail's **target** is `Pacing.TargetDepth = 24 in` over
  `Pacing.TargetShare = 75 %` of its footprint; the guns also stop when the source hits its minimum pool; switched
  off they never run.
  **Per gun a manual override, `Auto / On / Off`, default Auto** (the trail switch decides). **On** opens the gun's
  valve now, whatever the trail switch, wet bulb, target or minimum run say: it draws its stage's water and air, the
  solve runs (HY-08 trigger), and it keeps running until the player sets it back, the source hits its minimum pool
  or SG-07 drops it for pressure or air (priority still orders that). Above `Pacing.TooWarmF = 28 °F` (SG-01's
  too-warm line) a forced gun makes **no snow**: its water is debited and ledgered as "too warm" loss (SI-10), the
  plume shows, and diagnostic 20 (HY-09) names it — exactly what a tester wants to see, and a mistake a player
  can see too. **Off** closes the gun whatever the trail says. The override is a per-gun command (SI-03) and part
  of the design shape (§12, 4.15); it survives save and load; the day report (TM-15) counts gun-hours forced on
  separately from automatic ones. Timed schedules and a per-trail "run now" stay **Later**; task 4.16 fleshes out
  the automatic rules. Guns on an open trail by day throw snow onto skiers: allowed, a vibe, no penalty in Phase 4.
- **SM-01 v2 (task 4.16 commit 3, owner 2026-12-04).** A gun belongs to the built run its fixed landing patch
  (SG-03 v3) lands on most: the stencil's weight summed per owning run over the fine cells, ties to the lower run;
  a patch on no run's cells belongs to none. Worked out on the worker whenever the guns or the trail layout change;
  not saved and, for now, not changeable by the player (owner: automatic only; a manual choice Later). The gun card
  names the trail.
- **SM-02 v4 (task 4.16 commit 3, owner 2026-12-04).** Each trail and shaped trail holds **Make snow** (on / off;
  a new trail and an older save's trails are **on**, since a trail without guns does nothing), a **priority** 1–5
  (default 3) and a **target** of 12 / 18 / 24 / 36 / 48 in (default 24), on the trail card under More details
  (save v20, shape 20; a shaped trail's wins over its runs'). An **Auto** gun on a trail with Make snow on **starts**
  once its hydrant's wet bulb, read ± a keyed jitter of up to `Pacing.WetBulbJitterTenthsF` = 0.5 °F per hydrant, is
  `Pacing.AutoStartUnderTenthsF` = 1 °F under its model's start (sticks and the ground gun 27 °F, the fan gun 29 °F)
  and the trail's target isn't met; it then **runs until** the wet bulb is above its start (28 / 30 °F) or the target
  is met. **Met:** `Pacing.TargetSharePermille` = 75 % of the run's painted fine cells hold the target depth, read each
  face hour; its guns start again under `Pacing.TargetRestartPermille` = 65 %. One latch byte a gun (idle, running,
  met) in sidecar v17's gun block. Dropped from v3: the 0–300 tick start delay and the 30 min minimum run (the solve
  is hourly, so every start already runs a whole hour). **New guns default to Auto** (the Snow gun tool's New guns);
  On and Off override as in v3, and the source's minimum pool still stops every gun.
- **SM-02 v5 (task 4.16 commit 3, owner 2026-12-06).** A trail's **Make snow** is no longer a standing gate on the
  worker; it is a switch over the trail's guns. **Changing it sets every gun on that trail in the same undo step: on →
  Auto, off → Off**, hand settings included. A gun can be **changed by hand** afterwards (Auto / On / Off) and keeps
  that until the switch changes again. Changing the priority or target resets nothing. The trail card warns first:
  "Changing Make snow resets all 13 guns · 3 were set by hand" (set by hand: not Auto on an on trail, not Off on an off
  trail); the gun card names its trail and says "Set by hand" when it differs. **Auto** means: on a trail, by the wet
  bulb (as v4) until that trail's target is met, at its priority; **on no trail, by the wet bulb alone** (no target,
  priority 3), so v4's "on no trail: set it On to run" goes. A gun placed where its patch lands on a trail with Make
  snow off starts Off. The gun → trail map (SM-01 v2) is published with every solve (`SimGunTrails`), not only on the
  hour, so the card counts a gun placed a moment ago. Nothing new is saved.
- **SM-02 v8, the latches read the hour's snow once it is done (Bug Bash 2 BB103; owner 2026-12-14: "Wait for the
  snow").** v7's latch and figures, read at a fixed point. The hour step launches the hour's snow on the snow crew's
  threads (it lands `SnowLandFaceMs` later) and then moves the Auto latches, which read every trail cell's depth; in
  v0.3.5 they read the cells while the job was writing them, so the latches and the dashboard's figures could differ
  run to run, and a cell melting out between `DepthUm`'s check and its divide crashed a time skip. Now the latches wait
  for the hour's snow first (`JoinSnow`, as grooming, painting and trail edits do; it keeps its landing tick), so they
  read exactly the hour's snow. Only an hour step with a gun on a trail waits. Nothing new is saved. `BB103`.
- **SM-02 v7, snow already made counts toward the target (task 4.37, review round 1, D7; owner 2026-12-07: "Fix here
  please.").** v6's latch, with the share it reads changed. Since only the owner starts a push (SN-22 v5), piles
  stand under the guns until then, and "75 % of the trail's cells at target depth" was never reached by piles: an
  Auto gun ran every cold hour. Now the share is the cells that would be at target were the piles' water over the
  target's (at the groomed density) spread onto the cells under it: cells at target + cells under it × (water over ÷
  water lacking, 1 at most), over the trail's cells; or the cells at target alone, if more. The same 75 % stops the
  guns and 65 % restarts them. A gun so stopped says why (`AutoWhy.TargetMade`, 5: "the snow is made: push it"),
  where `TargetMet` is the cells themselves at target. `SM02v7`: 25 Auto guns on a bare run with a 12 in target stop at
  hour 14 with 13 % of the cells at target and 79 % of the water the whole width needs.
- **SM-02 v6 (task 4.16 commit 4, owner 2026-12-06: "an option for no target snow depth, just make snow").** The
  target menu gains **No target · keep making snow** after 48 in (saved as target 0 in the same field: no new save
  or sidecar version). A trail with no target is never "at target": its share stays 0, so its Auto guns run by the
  wet bulb alone, as a gun on no trail does, and the worker never reports its target met. The default stays 24 in.
  The trail card's live line reads "no target: they keep making snow"; the dashboard shows "None" and a dash.
- **Gun status (task 4.16 commit 3, owner 2026-12-06).** Each gun shows a map icon of its type (stick, ground gun, fan
  gun barrel; no background) in a light: **green** making snow; **yellow** set to run but not making snow (waiting on
  the weather or its trail's target, or forced On while too warm), with a small **"!"** when it is wanted but short of
  pressure, air or water (power when the game has it); **red** Off, with "!" when no hydrant is in reach. A plume only
  on a gun making snow, and the thin mist only on a gun forced On while too warm.
- **SM-03, the deposit each tick.** Each running gun writes its hour's output × (tick ÷ hour) of SWE into its footprint
  (SG-03) in the 1 m fine tiles, snow type LG (SN-26); the same tick debits its source (WS-05) and the water
  ledger. Overlapping footprints add. The touched tiles are staged per SI-17's backlog, not every tick (500 guns
  dirty a few hundred tiles a tick; nobody sees 0.02 mm land).
- **SM-04, whales and caps** per SN-27; off-trail deposit (a footprint past the trail edge) goes into the natural
  field at the cell under it, so a badly aimed gun wastes snow visibly.
- **SM-05 v3, pushing whales (task 4.37).** A whale is pushed when the owner puts its trail in Push (SN-22 v5), at any
  age: before `GroomCureHours = 24` it leaves pushed green snow (SN-27 v2), and the choice warns of it. Nobody pushes
  unasked, so a night of guns leaves piles until the owner's Push (SM-07's acceptance test now orders it at 6 AM).
  The rest of v2 stands. (SN-27 v2's text says a 12-hour cure; the number has been 24 since task 4.25.)
- **SM-05 v2, pushing whales (task 4.25).** A push (GO-02) spreads a whale (SN-23's heavy pass) once cured (SN-27,
  `GroomCureHours = 24`), at once on a High trail or when it would open a closed trail; a push before the cure leaves
  pushed green snow (SN-27 v2). Until pushed, the whale stands. (v2 also said skiers route round it, its cells counting
  as closed for GU-07 when deeper than `WhaleRiseMm = 3 ft` above the trail's mean: never built, and struck by the
  owner 2026-12-07, task 4.37.) A Never or When-ordered trail's whales that keep it
  closed are Autopilot's first warning (GO-10). Replaces v1's "grooming spreads it".
  Task 4.16 round 3 (finding F6): "when it would open a closed trail" is read off the push itself: its laying would
  put down a new ribbon the whole length (SN-23 v6, SN-20 v5). The code asked for a cured pile in that case too, so
  a whale under running guns (its snow never older than an hour) was never pushed; it now goes at once. A gun's
  snow just past the painted edge counts in the trail's pile.
- **SM-06, the balance.** Water drawn × (1 − loss) = SWE deposited, every tick, to the quantum (SI-10): a test.
- **SM-07, opening earlier.** A night of guns at stage 3 on a 100 ft × 2,000 ft trail with 20 guns at 100 ft spacing
  puts about 2 ft of snow on it: that trail opens (SN-20) the next morning where the ungunned twin does not: the
  acceptance test of task 16.
- **SM-08, the dashboard.** Per source: level, draw, hours to minimum pool; per trail: guns running, stage, depth vs
  target; per pump: flow, head, status; the diagnostics list (HY-09). ≤4 Hz (TM-13).
- **SM-08 v2 (task 4.16 commit 4, owner 2026-12-06, mockup round 3).** Analysis › Snowmaking. A summary: "N of M
  guns making snow", the **wet bulb at the base / the summit**, **Water flow** (the water the guns draw now),
  **Pumping** (pump power in use of the power installed) and **Compressors** (hill air made of what they can make).
  Three pages. **Trails** (those with guns, by priority; All / Making snow / Waiting / Off): the Make snow tick, the
  priority and the target set from the row as on the trail card (one undo step each); guns running of all, or why
  none run; the trail's **average depth now**; the share at target (a dash with no target); the **gpm and cfm its
  guns draw now**; the guns on no trail last. **Water and pumps**: per source its **usable water** (held − minimum
  pool, of capacity − minimum pool: the game never draws below the minimum, so the total volume would mislead), the
  gallons left, flow in and out, and **Runtime left** (usable ÷ (out − in), amber under 48 h, a dash when not
  falling); a lake reads "x in below full"; per pump its flow, the head it adds, its **load** (flow × added psi ÷
  1,714 ÷ efficiency, of its hp; 100 % when power limited), its house's air and its status. **Problems**: HY-09's
  list grouped as Check network groups it, plus a pump at its power limit and a source under 48 h, each with Show me.
  A row under the pointer lights its trail, water or pump on the map; a click opens its card. Twice a second, rebuilt
  only when a shown figure moves. For it the worker publishes, each face hour and for every trail with a gun, the
  **mean depth over the trail's painted fine cells** and the share at target (before: only trails with an Auto
  gun; the latch still reads only those). Neither is saved or hashed.

## 9. BG · Budgets (SR10, taken as recommended)

On the reference PC with the benchmark resort (task 18: the drawn test design plus a snowmaking network), 3,000
skiers and 500 guns:

- **SM-08 v3, reading the network on the map (Bug Bash 2 BB123, owner 2026-12-16: "very hard to see in game where
  water resources are actually going. The pipe pressure gradiants are also confusing").** Drawing and cards only:
  no solver, save, sidecar or Pacing change.
  **Under the pointer** (owner: "hover on the pipe map and it tells the user in the display readout the water flow
  and pressure in any pipe at any location"): while the snow pipes show and no other info layer owns the readout,
  the HUD's readout line gives the part under the pointer with no click (under Analysis › Snowmaking, over the snow
  depth's reading). A water line, in short facts in the maps' own words: its name and size ("Line 2 · 6 in"), the
  pressure at that spot and its band ("421 psi · Optimal", or "Near pipe limit" from 800 psi; the head there over the
  ground there, not the stretch's ends), the flow past it and whether it climbs ("406 gpm uphill"), the friction and
  its step ("12 psi lost per 1,000 ft · Medium", per 100 m in metric; "(fast water)" over 15 ft/s); "No water flow"
  where nothing runs past; "solving…" until the first answer; "updating" on an older answer. Its colour chip is the
  map's colour there (the pipes' blue with no map). A hydrant,
  gun, pump or pump house: the figures its card leads with. A ring marks the spot on a line. 10 Hz, text made only
  when the spot (to 2 m of line), the answer or the units change.
  **Why this pressure:** a hydrant's, gun's and water line's card adds its pressure up from its pump house along
  the way its water comes (at each node the link bringing the most water in; with nothing moving, the open way
  nearest water): the pump house's pressure, plus each booster on the way, minus the climb, minus the friction
  (naming the line that takes most of it). The rows sum to the Pressure row to the psi. **Show path** lights those
  lines and fades the others until pressed again or the card closes.
  **Snow gun icons** (Settings › Interface): Pins (the default: task 4.16's status pins) or Dots: every gun is the far-view
  dot in its status colour at any distance, a gun with a problem keeps a white "!" on its dot, and the gun under
  the pointer shows its full pin; the click reach stays the pin's. Applied live, kept with the other settings.
  **Analysis › Snowmaking, part 2** (the owner's mockup `docs/plans/prototypes/snow-flow-mockup.html`, gate passed
  2026-12-16). The tab behaves like Analysis › Network: while it is open the ground is locked at Snow depth (the info
  rows greyed), the Snow pipes and Snow guns show (their rows on and greyed), the weather is off (the Weather on screen
  setting untouched), each gun's landing patch lies on the ground (the gun tool's outline, a dotted edge over black
  shading, under the pipes), and only the snowmaking parts can be picked. Closing it puts back the player's layers.
  The Pipe pressure info layer is gone. A **Maps** menu at the top of the tab turns on one of three maps (none when
  the tab opens; picking the one on turns it off); its legend takes the legend card (Snow depth's with none), with a
  **Guns** dropdown, Current Plan (the default) or All Guns, one choice with the Check network tool, held while the
  game is open and Current Plan in each loaded game; the every-gun solve runs only while the tab or the tool shows it.
  Line width is the pipe's size on every map; a pipe no water reaches is grey and dashed.
  - **Water flow:** colour by how much water on a log scale, 20 gpm pale aqua `#c8f0ec` → `#4fc3c9` → `#1f7fc4` →
    4,000+ gpm deep blue `#0d2f78`; white chevrons with a dark edge move the way the water goes; no flow grey.
  - **Water pressure** (version B): over the 1,000 psi pipe limit red and white diagonal hatching; from the most any gun
    needs (200 psi) to the limit light `#a9d6f5` to dark `#0f3a8a` blue ("Optimal Pressure"); from the least any gun
    needs (100 psi, the fan guns) to 200 yellow-orange `#f4b000` ("Marginal Pressure": only some guns run); under 100
    deep orange `#d9480f` ("Low/No Pressure"); no water grey and dashed.
  - **Friction loss:** psi lost per 1,000 ft (per 100 m in metric), Low under 10, Medium 10–30, High over 30, pale
    lavender `#ddd6f3` → `#9d84e0` → `#c2188f` → deep plum `#5a0a45` at 60; water faster than 15 ft/s counts as High;
    the flow's chevrons too.
  Every gradient runs light to dark and "too high" is a pattern, so the maps read for red-green colour blindness.
  The map's figures go beside the names, made again only when the map or the answer changes: on Water flow a line's
  most gpm, a pump house's gpm, a booster's "+N psi · N gpm" and each trail's "7 guns · 406 gpm" (its guns and the
  water the running ones draw; "7 guns" alone when none draws); on Water pressure a line's psi at its far end, a pump house's "out N psi", a booster's
  "in → out psi" and a hydrant's psi under 200; on Friction loss a line's "−N psi" end to end.
  A gun whose hydrant's pipe stands over the pipe limit gets the "!" on any light, and its card a "Pipe limit" row
  ("1,000 psi · over by 103"); a line's card says "Pipe limit · 1,000 psi · N spare". A gun's card reads "Pressure ·
  421 psi · Optimal" and "Gun needs · 200 psi · 221 spare".
  **The Lifts row** (BB127, owner 2026-12-16): off hides only the lifts' map lines and names; the lifts always draw.
- **BG-01 v3, the tick:** ≤ **1.5 ms mean, ≤ 4 ms p99** at 1×, **0 B** allocated, with parts that add up: hourly
  slice ≤ 0.5 ms, gun stencils ≤ 0.3, skiers and lifts ≤ 0.3, tile staging ≤ 0.2, snapshot publish ≤ 0.1 (v2's parts
  summed to 1.9 ms inside a 1 ms whole, which 4.03 would have met by shrinking whichever it measured last). At 8×
  that is 120 ms of worker per real second, within the honest-slowdown rule (SI-11).
- **BG-02 v3, a face hour's fields** (table lookups for weather, snow, lakes, trail readiness, the hour's wear over
  ~2 M 8 m cells plus up to `Pacing.FineCellCap = 2 M` 1 m fine cells, about 500 acres of trails): ≤ 40 ms total on
  the reference PC, in slices of ≤ 0.5 ms by day and ≤ `Pacing.NightSliceMs = 2` by night, finishing within
  `Pacing.HourStepMaxTicks = 80` ticks of the roll (so the board lags the weather ≤ 8 s real by day, ≤ 40 ticks by
  night; the lag is now stated, v2 left it implicit), banded (SI-09). A 64 m tile with zero SWE, no precipitation
  this hour and no gun is **skipped by a tile bitmask**, so bare rock in summer costs nothing. Past the cap new
  trails get fine tiles only over their graded footprint and a warning in the report.
- **BG-02 v4, the natural snow's hour** (task 4.07 PR A2, owner 2026-11-14). Measured on 11 km (1.89 M cells, all snowy, January): 407 ms a face
  hour on one thread in the game's runtime (Mono), 155 ms on four (.NET: 240 and 91). The hour's snow runs on
  `Pacing.SnowThreads = 4` snow threads from the roll, in a fixed split (any thread count gives the same bytes), and
  lands at the roll + `Pacing.SnowLandFaceMs` (80 ticks of the day clock), never on the main thread. Bare dry tiles
  are skipped. Skip to morning ≤ 5 s, skip a month ≤ 60 s. The surround stays on the 8 m grid (the 32 m option was not
  needed).
  - **Measured on the whole hour (2026-11-15).** The 2.5 s and 39 s above were projections from the read, sun and
    energy alone. The whole hour, on 11 km with every cell under a metre in January (Core, .NET, 4 snow threads,
    `SnowCostReportTests.ReportTheFillAndAWeekJump`), jumped a face week in 62 s: the shed walk (SN-06, one thread)
    took 42 s of it, because most of a busy hour's fans carry a walk's last µm to the end of its run-on and read the
    pile cap nine times for nothing.
  - **The fix, same bytes:** a fan whose shares all round to nothing returns at once, and a cell that has taken the
    hour's pile max needs no pile cap read. The whole field folds the same after the week; the week now takes 27.5 s
    (a face day 3.4 s median, 8.1 s the worst), so a month (about 10.8 face days) is about 42 s and a skip to morning
    (16 face hours) about 2.2 s, 5.4 s on the worst day.
  - **In the game** (Mono, real Jackson Hole at 11 km, the 45-day lapse from bare October 1): before the fix a whole
    face day's skip took 22 s median, 57 s the worst. With the fix (2026-11-15) it takes 9.7 s median, 21.2 s the worst
    (the lapse 967 s → 449 s, the same snow on the last day), about 6.4 s and 14 s for 16 face hours: still over 5 s.
    The game runs the hour about 2.7 times slower than Core on .NET. Accepted for now (owner, 2026-11-15); bringing the
    game under 5 s (threading the shed walk, a faster pass C, or the player's scripting backend) is a later Phase 4
    follow-up.
- **BG-03 v2, the hydraulic solve:** a 500-gun, 200-pipe network ≤ 20 ms **as a job off the tick** (HY-08), its ≤ 10
  shut-off re-solves inside it.
  **With boosters (HY-06 v3, 2026-12-16):** the same grid with three boosters half way up it is a second bench case.
  The compile places 8 one-way valves; a cold solve takes about 2 ms and all 500 guns run (without the valves: about
  3 ms, 459 run). Placing the valves adds to the compile, not the solve: about 2 ms on the owner's 360-node network.
- **BG-04 v2, gun deposit:** 500 guns' stencils (SG-03) ≤ 0.5 ms per tick; uploads by dirty tile ≤ 0.2 ms per frame
  (snow doc §6).
- **BG-05 v3, skips:** skip to morning finishes the night's remaining face hours within 3 s; skip to the next third
  (TM-14, ~240 face hours) within 20 s on the reference PC with SI-11's idle factor (36,000 motion ticks at 1 ms would
  be 36 s without it), cancellable, with a progress bar.
- **BG-06, open:** a mountain opens with the simulation ready within 0.3 §8's 10 s (the static inputs, SN-01, are
  cached in the terrain cache, which isn't frozen).
- **BG-07, pause, cancel and a paused command:** ≤ 100 ms to the snapshot (0.6 §5).
- **BG-08 v2, memory:** skiers ≤ 2 MB (3,000 × ~600 B with the day record and key ordinals), the 8 m snow fields
  ≤ 40 MB (SWE, density, conditions over the ring), the fine tiles ≤ 32 MB at the cap (16 B per 1 m cell), no
  per-cell weather (WX-02), no growth over a season (a soak test).
- **BG-08 v3, the natural snow's memory** (task 4.07 PR A2, owner 2026-11-14): the 8 m field ≤ 64 MB at 11 km (31 B a cell, exactly A1's proven
  precision; v2 said 40 MB), its static inputs ≤ 20 MB, the screen's copies about 8 MB more.
- **BG-09, measured from App** or the headless harness (SI-23), never inside `Simulation` (`Stopwatch` is banned
  there); the benchmark forces a scenario (all guns running, a holiday day) by command.
- **BG-10, minimum spec:** the 2016 laptop is the **simulation's** floor: it runs 1× within budget with 1,500 skiers
  and 250 guns; the RTX 2060 check before release (E8) is the frame's floor (0.3 §8).
- **BG-11, the boundary:** snapshot publish ≤ 0.1 ms per tick (≤ 64 KB), staging copies (SI-17) ≤ 0.2 ms per tick (32
  tiles × 12 KB), texture uploads ≤ 0.2 ms per frame, a `SetDesign` fold (SI-21) ≤ 2 ms, measured by the harness.

## 10. The MapLibre ledger

**K** kept · **C** changed · **D** dropped.

| MapLibre | Verdict | Here | Why |
|---|---|---|---|
| Macro clock 40 game s per real s | C | Face clock 40× by day, 240× by night (TM-02) | Same day rate; the night is short |
| Presets 1/2/4/8/16/64 | C | pause, 1, 2, 4, 8 (TM-03) | No fast-forward: a season is played; chairs at 0.75 s are the limit of sense |
| Micro motion 1 / 1.75 / 2.75 micro s per real s | C | Chairs 1×, skiers 2× (TM-04) | The 6-s chair is the anchor; skiers at 2× get their laps |
| Aggregate cohorts above 4×; representative limit 3,000 | D | Individual skiers at every preset (GU-01) | Owner: real lines, real dots; aggregate mode was the thing that failed |
| Representative motion reconciled at events | D | Rides compressed ÷8 with decorative riders (LO-05/06) | One truth clock for skiers; the compression is explicit |
| 08:00–16:00 | C | 8:30 open, 4:15 last chair, 4:30 stop (LO-07) | The accepted HUD mockup |
| 24-week winter from the first Monday on/after 1 Nov | C | 42 face days, Dec 1–Apr 1 baseline, player opens/closes (TM-08) | A season in a few sittings; the label calendar |
| Nights simulated at the day rate | C | 4-minute night, skippable (TM-02/06) | Owner: nights are for adjustments |
| Jumps: Next Opening, Day, Week, Month, Season, Skip to Winter | D | Skip to morning, next third, next month, any time (TM-06 v3, TM-08 v2, TM-14 v2) | Every skipped hour is still simulated |
| 1-minute accounting intervals, fractional seat credits | D | Chair-by-chair boarding (LO-02) | The line must step as a chair leaves |
| 8 ms worker slices, 10 Hz publish, snow ≤ 1 Hz | C | 100 ms tick, ≤10 Hz HUD, ≤4 Hz dashboards (SI-04, TM-13) | Same idea, fixed tick |
| New game 1 May; weather in 72 h chunks | C | 1 Oct start, generated weather (TM-11, WX-01) | |
| Weather replayed from MERRA-2/Daymet hours | C | Generated per face day, calibrated per third-of-month (WX-01) | Owner, 2026-11-07; the label calendar can't replay hours |
| Lapse −6.5 °C/km; cold pooling 1.5 °C when clear and calm | → 4.04 | WX-02 leaves these to the weather design | |
| Stull wet bulb | K | WX-02 | |
| Phase thresholds −1 / 1 / 2 °C wet bulb | K | WX-03 | |
| SLR clamp(8 − 0.8 WB°C, 8, 18) | K | SN-05 in °F | |
| Slope retention 15–60° table | D | Snowpack v0's shedding 85–175 % (SN-06) | The owner approved v0's factors (12b); one set |
| Wind retention max(0.55, 1 − (kph − 20)/140), site-wide | C | Wind moves snow downwind (SN-07) | Conservation |
| Settling depth × 0.9985/h | C | Density toward 28 lb/ft³ at 0.0015/h (SN-08) | SWE is conserved |
| Melt 0.55 mm per °C-h; rain 0.35 mm/mm | K | SN-09 in °F and inches | |
| Radiation 1.2e-6 m per W/m²-h, no slope/aspect | C | × the slope's sun factor (SN-09) | The owner's north/south rule |
| Depth cap 4.095 m; covered ≥ 2 cm | C | No cap on natural (SWE as long); covered per SN-20 | |
| Surface ladder: P → PP after one dry hour | D | SN-14 (traffic packs; powder by aspect thresholds SN-15) | The ideas doc's rules |
| 11 surface codes (6 never set) | K | SN-13, all reachable | |
| Quality table P .96 … WP .78 | K | SN-16 | |
| Wear 30 m width, 0.005 mm/pass, slope 0.5–2, 200/800 passes | K | SN-24, SN-14 rule 6 (100 ft reference) | |
| Thin warning 10 cm on 20 %, clear at 10 % | C | Open ≥ 90 % covered, close < 80 % (SN-20) | Auto open/close replaces the advisory |
| Edge usable at coverage ≥ 0.2 (2 cm) | C | SN-20 | It opened grass |
| Grooming quality fixed 0.5; MG never set | C | Grooming per trail nightly (SN-22/23) | |
| No moguls | C | SN-17 | Owner, 2026-10-02 |
| No lake ice | C | §5, new | |
| Lift catalog (rope tow 500 fpm/700 … tram 2000 fpm) | D | Unity's catalog (LC rules, LD2, D/C rules) | The catalog is the source |
| Tram = cabin × 3,600 ÷ (ride + 240 s) | K | LO-08 as the placeholder's derivation | |
| Wait = queued ÷ pph × 3,600 | K | LO-04, in the chair interval's terms | The owner's 300 → 7:30 |
| Lift viable only with a snow-covered return | K | LO-10 | |
| No wind closures | C | LO-11 | Owner wants redundancy to matter |
| Representative lift wait 6 s slot + ordinal stagger | D | LO-02 | |
| Ability: reps uniform 0.2–0.9; cohorts 0.2/0.4/0.6/0.8; no bands | C | 4 bands with a hard gate (GU-05) | Owner's "beginner never picks a black" |
| Legacy bands < .25 / .55 / .82 | K | GU-05 cut-offs | |
| Trail difficulty .2/.45/.7/.92; painted by (3 avg + max)/4 in degrees | C | SlopeBands in % and TD-02 (Phase 3) | |
| Route score: effective difficulty, comfort, compatibility… | C | GU-07's fit × snow × width × crowd | The snow doc's table; fewer terms |
| Hourly arrival weights .38 … 0 | K | GU-06 | |
| Demand Sun–Sat 1300/900…; price elasticity −1.10; 10,000¢ | C | Draw × reputation × day type × conditions × price (GU-03 v4); the −1.10 returns as the price line with the economy | Owner: demand is the mountain's draw, never the lifts; visits never inflated |
| Entrance 12/s within 75 m of a lift base | C | Base stations (GU-06) | NW-03: no guest entrance |
| Stay 4 h + hash % 2 h | K | GU-06 | |
| Speed (0.6 + 0.8 a)(1 + 0.15 Z); base 6/9/11/12 m/s; walk 1.4 m/s | K | GU-10, GU-09, × SkierSpeedFactor | |
| Trail entry 2 micro s apart | C | 1 s (GU-10) | |
| Rest, needs, café, amenities | D | — | E29: no needs |
| Injuries (legacy) | D | — | Ski Patrol is Later |
| Satisfaction 0.9 s + 0.1 q | K | GU-13 | |
| Snowmaking nodes intake/pump/junction/hydrant; 4–24 in; C 120; 50 ft hose; one gun per hydrant | K | HY-01, HY-04 | |
| Hazen–Williams coefficient 10.67 with ft/gpm/in | C | 10.44 (HY-04) | Owner: correct the error |
| Loops drawn, tree solved | C | Loops solved (HY-02) | |
| Elevation every 25 m, ends only checked | C | High points checked (HY-03) | |
| Newton–Raphson, Schur/PCG, tolerances 0.01, 5 stages, line search | K | HY-06 (global gradient) | |
| The non-aborting derivative guard | C | Fixed (HY-06) | A bug |
| Pump H = 3,960 hp η / Q, no shut-off; pump house 1,000 hp 85 % | C | Shut-off cap 1.5× rated (HY-05) | Infinite head at low flow |
| Only limit: 200 psi at the gun | C | + 1,000 psi class, velocity, air lock (HY-07) | |
| Diagnostics 1–11 | K | HY-09, + 12–19 | |
| Gun stages 28/24/19/14/9 °F, 18–58 gpm, 56/16 cfm; 200 psi; throw 30/80/125 | K | SG-01–03 | The owner's table |
| Air display-only | C | Compressor capacity (SG-06, SR7) | |
| Gun model named for a real maker | C | SLE (A2) | Code names only |
| No automation; wet bulb typed | C | Auto schedules by the cell's wet bulb, plus a manual On/Off per gun (SM-02) | |
| Guns made no snow, used no water | C | SM-03, SM-06 | Owner: the whole kahuna |
| Runtime = capacity ÷ draw; intake at full pool | C | Levels fall, intake follows (WS-02/05) | |
| Dam inflow by stream width table; ponds no inflow | K | WS-03, + season factor; ponds get runoff (WS-04) | |
| Lake depth estimator; volume = area × depth | K | LK-02, WS-02 | |
| Pond/dam constants (0.6 m, 3.5 m, 3:1, 2:1, 1:1, 250 m, 15 m, 20 m, 40 m, 100 m²) | K | PD-02, PD-06 in imperial | |
| No spillway | C | PD-07 | |
| Wet-bulb eligible-hours threshold −2 °C | D | SG-01's stages | |
| Benchmarks: a week in 1.7–2.7 s, a winter in 41–54 s (512² grid, 10,000/day) | — | BG | Not comparable: no jumps here |
| 9 px dots, 8 px hit radius | → 4.13 | | Presentation |

**Time models reviewed and dropped (2026-11-07):** a real 150-day calendar with one clock (3D skiers unreadable at play
speed; 80 h a season at a watchable rate); a real calendar with two clocks at ratio 2–4 (23–45 h; the lift card and
the day ledger disagree by the ratio); a composite week shown hour by hour (a sawtooth thermometer, five nights of guns
in one night, ×25 ledger bugs); a decoupled calendar with scripted weather (throws away the site's record). The chosen
model keeps the record as calibration (WX-01) and the clock as a label (TM-08).

## 11. Owner decisions ⛳ and open questions

Decided in the design interview of 2026-11-07: **SR1** the time model (TM-01, TM-04, TM-07, TM-08), **SR2** nights
(TM-02, TM-06), **SR3** the season (TM-08), **SR4** the day and the speeds (TM-02, TM-03), and the pacing principle
(SI-01), individual skiers (GU-01) and the economy per visible skier (GU-14).

Decided in round 1 of the doc review (owner, 2026-11-07, in text):
- **SR5 → the ideas doc's 11 types** (SN-13), labels as written.
- **SR6 → four bands matching the trail colours with a hard gate** (GU-05); and **two ratings per trail** (GU-17): the
  game's true rating is the **steepest sustained pitch** (TD-02 v2, reversing NT34's whole-length average: "a green
  with a cliff in it isn't a green"), the posted rating is the player's.
- **OQ2 → the game rates readiness, the player opens** (SN-20 v2: Ready / Marginal / Bare; Open / Closed / Auto per
  trail); opening Marginal is allowed and costs satisfaction, lightly at the season's shoulders and double
  mid-season (GU-17).
- **OQ3 → a target with a visible multiplier stack, sized by the mountain's draw** (GU-03 v4, Transport Fever's town
  demand). The owner ruled, after v3 proposed open acres with the lifts as a clamp: "the number of skiers who come to
  your mountain is not a direct function of lifts, but how popular your mountain is… location, rep (and within rep,
  archetype: who you cater to, conditions, amenities)… the user can control crowds with ticket prices… while also
  making sure they have the correct infrastructure." So: draw (location) × reputation per band (GU-18, the
  archetype) × day type × conditions × price (1.0 until the economy); lifts and acres are read-only capacity lines
  beside the target, never a clamp; strain costs satisfaction, satisfaction moves reputation, reputation moves
  tomorrow's crowd. This supersedes the interview's "sized to the visible lifts" (that sizing survives only as the
  Lift-capacity readout and as the scale the 3,000 cap and the dots were tuned for).
- Also ruled: **the season starts when the mountain opens** (TM-11 v2: an Open/Closed switch, Day 1 = the first lift
  serving an open run; no "start the season" button); **the season seed** (SI-15, WX-08); **1 m state over trails and
  Areas, 8 m elsewhere, seeded by interpolation when a trail is painted, and a sharp heat-map look** (SN-03 v2,
  SN-28, SN-29); **grooming evens and packs, and a packed base lasts** (SN-23 v2, SN-30).

**The architecture audit (2026-11-07).** At the owner's request ("a back end that runs the data and a front end that
displays it; make sure it can grow and perform") an independent adversarial review read this document against the
0.3 architecture, the roadmap's simulation principles and the existing code. Its verdict: the principles were right
but the worker's boundary with everything else was one sentence, under which the fields raced between threads, the
design had two owners, the replay log couldn't replay, and several per-tick rules couldn't meet their own budgets.
Every finding was folded in: **SI-16…23** (the snapshot, tiles as staged copies, the event ring, the entity board,
the design as a logged input with its derived geometry, the replay header, the headless harness), **SI-03/05/07/08/09/12
v2** (stamped commands, a systems table, SWE in micrometres, player-build goldens, no float Burst twins, save as a
command with a frozen sidecar), **WX-02** (weather as a function, not a stored grid), **SN-24 v2** (wear counted per
segment band, applied hourly), **HY-08 v2** and **SG-03** (the solve as a job with fixed latency; gun stencils),
**GU-02/GU-16 v2** (one record for every skier; the render clock), **LO-06** (skiers are never on carriers), and the
budgets **BG-01…05, 08, 10 v2 and BG-11**. Nothing in it changed a gameplay rule.

**The tycoon review (2026-11-07).** A second independent review, briefed as a lead designer of CS2 / Transport
Fever-class tycoons plus a performance engineer ("a tycoon with good graphics; best performance; the foundation for
the rest of the game"), found the architecture sound and the game not yet playing: demand was defined as lift
capacity so the capacity-vs-demand tension every tycoon runs on couldn't occur; MapLibre's guest constants had been
copied in real minutes into a 12-minute day so waits, balking and satisfaction were inert; and the 4:30 stop had
nothing to read. Folded in: **GU-03 v3** (base = open acres × 5, the lifts as a 1.5× clamp, turned away as a line,
per-band caps: the one change to a gameplay rule, flagged to the owner, who replaced it with **v4**, demand from the
mountain's draw and reputation with no clamp at all; see OQ3 above and GU-18), **GU-06 v2, GU-08, GU-13 v2** (the stay in
laps, leave-the-line at 4 min, balk at 3, satisfaction that moves and carries reasons), **GU-07/GU-11 v2** (per-band
reachability to a base, no stranded beginners), **TM-15/16** (the day report, season history, a scenario seam),
**SI-10** (an operations ledger in kind), **SI-11 v2** (coarsening by state, never by load), **SI-16/17, SM-03, GU-02,
BG-01/02/05/11 v3** (tile staging once a second with render planes only, the day record out of the snapshot, budgets
whose parts add up, the hour-step lag stated, idle tiles skipped), **WX-02** (weather tables by elevation bin, aspect
and canopy), **SM-02, SN-23, LO-11** (keyed jitter against lockstep guns, grooming and holds), **LO-02, LO-06, GU-10**
(queued render records, release at the next chair, speed along the segment), **SN-04/07/09** (spring state on the
8 m cell, drift over five cells, a 0.1 in crumb) and **SN-31** (the Traffic layer).

Decided in round 2 (owner, 2026-11-07, in text): **the snowmaking system has every input it needs to operate
normally in Phase 4 — water, pressure and air — and the guns run automatically** when the weather allows on the
trails the player has switched on. So **SR7 → compressor capacity in the pump house, no air pipes** (SG-06) and
**SR9 → automatic, plus a manual On/Off per gun** (SM-02 v3: one Make-snow switch and a priority per trail; each
gun `Auto / On / Off` so a tester, or a player, can open one valve by hand and watch the water, air and pressure
answer; timed schedules Later; 4.16 fleshes the automatic rules out — the owner added the manual switch in text
after the first ruling: "guns also have a manual on off for testing"). The owner did not rule on the three below; the
recommendation stands for each, in the same spirit (the simplest form that is real), and the owner may overrule at
the PR:

- **SR8, pipe loops or a tree.** (a) **Loops allowed and solved** (HY-02, HY-06), *taken*: the global gradient method
  handles both, so the only cost is a solver that doesn't assume a tree; loops are how real mountains keep pressure
  up, and refusing them is more UI work than solving them. (b) Tree only: simpler diagnostics, and a player who draws
  a loop is refused.
- **SR10, budgets.** (a) **§9 as written**, *taken*. (b) Looser (tick ≤ 2 ms, fields ≤ 80 ms): easier for 4.03, but 8×
  then stalls on the benchmark resort. (c) Tighter (tick ≤ 0.5 ms): not needed with no jumps.
- **OQ1, wind holds in Phase 4.** (a) **Yes, per-type gust thresholds with hysteresis** (LO-11), *taken*: it is the
  first reason to keep a fixed grip beside a detachable, which the owner wants, and it is one rule reading one board
  column. (b) Later, with maintenance downtime.
- **Open questions for later tasks, recorded here:** how a trail's conditions rating reads (4.07, owner at task 07);
  the choice weights (4.12); the per-type hold gusts (4.11); the inflow season factors (4.14); the sustained-pitch
  window and whether the Slope tool's chips (BR3) follow TD-02 v2 (the Domain change, see §13).

## 12. Formats to bump (for the coordinator to sequence; next free save is v13)

| Task | What grows | Format |
|---|---|---|
| 4.03 | Simulation state: tick, face clock, label calendar, the replay header (SI-22), key ordinals, the weather generator's state, the slice cursor, skier arrays, lift lines and holds | Save: `save.json` plus the **sim sidecar**, a new frozen binary format with its own `SidecarVersion`, migration steps and `v<N>-sim` fixtures (SI-12 v2) |
| 4.05 | The weather calibration rows per third-of-month | Package manifest (a weather chunk) |
| 4.07 | SWE, density and the conditions record at 8 m and in the 1 m fine tiles (SN-03); the trail grooming setting (SN-22) and the Open / Closed / Auto switch (SN-20) | Snow sidecar (binary, not JSON); the design shape |
| TD-02 v2 (before 4.12) | The posted rating per trail (GU-17); the true rating is derived, so the Domain change alone bumps nothing but the golden ratings | Design shape |
| 4.09 | Ice and snow per body; body IDs | Save |
| 4.11 | Lift schedules and hour overrides (the fields came early: design shape 12, save v12, task 4.03) | Design shape |
| 4.12 | The four band reputations r_b (GU-18), `SeasonHistory` (TM-15); `LocationDraw` per demo package (GU-03) | Sim sidecar; package manifest |
| 4.14 | Ponds, dams, selected lakes; stream vectors | Design shape; package (WS-08) |
| 4.15 | Pipes, nodes, pumps, hydrants, guns (each with its `Auto / On / Off` override, SM-02) | Design shape |
| 4.16 | Trail schedules, priorities, targets; machine snow in the fine tiles | Design shape; snow sidecar |
| 4.17 | — (view.json keeps its time for the sun only) | — |
| 4.25 | The fleet, crew pins, each trail's grooming setting and priority; tonight's plan and last night | Save v17 (design shape 17); sim sidecar v13; Pacing v14 |

Suggested batching: 03 + 11 together; 14 + 15 + 16 together; 07 + 09 together.

## 13. Contradictions, who implements, later

**Contradictions with earlier documents, to settle as noted:**
- **Phase 4 plan, task 03** lists jumps (next opening, day, week, season) and "chairs move on game time": replaced by
  TM-06 v3 (skip to morning, next third and next month, each simulated hour by hour) and TM-04 (chairs on the motion
  clock at real speed).
- **Task 04/05**: "how a game year is made (MapLibre's resampler, a generator, or a replay)" is decided: a generator
  calibrated on the record (WX-01); 05's "the same seed gives the same year" holds.
- **Task 12**: "aggregate flows at high speeds" is dropped (GU-01); "3,000 guests in structure-of-arrays" stands.
- **Task 17 and P2-02**: the four speed keys (60/180/600/1800 game s per real s, 1–4) become pause, 1, 2, 4, 8
  (TM-03); the key map changes; the HUD's "Day N from Sep 1" becomes the label of TM-08.
- **E28** ("start from the MapLibre dual clock"): honoured as the ledger shows (§10); the micro clock became the motion
  clock and the macro clock the face clock, with guests on one of them.
- **RP-07 v1** (a chair's position is a pure function of lift, clock and index): v2 makes it a function of the rope's
  travel, which stops on a hold (LO-11).
- **The snow doc §4.2–4.3** (7 looks, a 7-type legend): reworked at 4.08 under SR5.
- **CF-06** ("construction time comes with the simulation") and **BR19**: construction stays instant in Phase 4
  (SI-14); time and cost come with the economy (Later), as the plan's §8 says.
- **NT33** (trees regrow on removed trails): the exit review assigns it to Phase 4, the plan to Later; not in these
  rules; the coordinator decides.
- **`TerrainEditPipeline`** recomputes the snowpack in Presentation today: under SI-03 that becomes a command to the
  simulation (SI-13).
- **0.2 §5** ("winter only; the date moves the sun, not the season"): superseded by TM-08.
- **NT34 and TD-02 v1** ("a trail is rated over its whole length, (3 × mean + max) / 4"): the owner reverses it
  (2026-11-07) for **TD-02 v2, the steepest sustained pitch** (GU-17). This is a Domain change (`TrailRating`,
  `NetworkReport.SegmentRating`, TD-06's painting estimate, the profile strip's shading) that changes the colour of
  trails players have already drawn, so it needs its own small PR with the golden ratings re-pinned, sequenced by the
  coordinator before 4.12; BR3's Slope chips keep reading the band the trail is given.
- **TM-11 v1 and the plan's "Start the season"**: there is no such button; the mountain's Open/Closed switch and the
  first lift serving a run start the season (TM-11 v2).

**Who implements what:**

| Task | Rules |
|---|---|
| 4.03 Simulation core | SI-01…23 (the boundary, the systems table, the event ring, the board's shape, the headless harness), TM-01…16 (the day report and season history), WX-06, WX-08's call order, BG-01, BG-05…09, BG-11 |
| 4.04 Weather design | WX-01…05, WX-07, WX-08 |
| 4.05 Weather engine | WX-02…05 as built; BG-02's sampling |
| 4.07 Snow | SN-01…25, SN-28, SN-30, SN-31's counters, BG-02 |
| 4.08 Snow look | SN-03's atlas, SN-13's looks (SR5), SN-27's displacement, SN-29's two-resolution draw |
| TD-02 v2 (own PR) | GU-17's true rating in Domain; the posted rating attribute |
| 4.09 Lakes | LK-01…09 |
| 4.11 Lift operations | LO-01…13 |
| 4.12 Guests | GU-01…15, GU-17, GU-18 (reputation per band), SN-24's passes |
| 4.13 Guests on screen | GU-16 (the render clock), LO-02's queued records, GU-10's speed table, the skier card from GU-02's `InspectSkier` events, SN-31's Traffic layer. **Picking and following one is 4.13's to make real** (owner, 2026-11-09, on 4.12's panel: "tracking/following guests is a little hard to do"): click a dot to watch that skier (`InspectSkier` takes its serial; −1 asks the worker for whoever is next), and a camera that keeps the watched one in view as it skis and rides, the way the lift ride does |
| 4.14 Ponds, dams, water | WS-01…11, PD-01…14, LK-10 |
| 4.15 Pipes, pumps, guns | HY-01…10 (HY-08's solve job), SG-01…07 (SG-03's stencils, `GunCatalog`) |
| 4.16 Making snow | SM-01…08, SN-26…27 |
| 4.17 Sim bar, tabs | TM-03's controls, TM-06's night, TM-12's alerts, TM-13, TM-15's day report and trend, GU-03's stack, GU-13's reasons, LO-04's readout, SM-08, WS-05's days left |
| 4.18 Benchmark | BG-01…11 |

**Later (not Phase 4):** 3D skiers on snow (GU-16 carries them; riders on chairs stay decorative, LO-06); the economy (tickets per skier, GU-14;
operating costs by lift type; gun and pump prices, SG-04); a second compressor (SG-06), timed gun schedules and a per-trail "run now" (SM-02); unlocks and the tech tree; construction time (CF-06) and
cost; maintenance downtime by lift type (the detachable's weakness beside the fixed grip); ticket price, passes,
amenities, lodging, marketing, local vs destination and holiday pull as further lines in GU-03's stack and GU-18's
inputs; ticket caps and sell-outs (the turned-away line); real skiers on chairs only as a `RideCompression = 1` tuning (LO-06); animated groomers and snowmobiles as agents; summer
operations; "first to open / last to close" challenges (WX-07's rows); Ski Patrol's reasons for closing (SN-20 gains
them); a sandbox mode (unlimited money, everything unlocked); an omniscient forecast option.
