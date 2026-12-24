# Performance audit: findings

**Date:** 2026-12-18 · **Code read:** `origin/main` 8bf36e30 · **Judged at:** 1920×1080 on the reference PC
(RTX 3060 Ti) · **Status of every finding:** Recorded here as of 2026-12-18. Since 2026-12-20 each finding's
batch and state live in the [performance ledger](performance-ledger.md); this report is not edited as they change.

This is a read-only audit of the whole code base. Nothing was built, run or benchmarked; costs come from runs
already on disk, or are counted from the code and labelled as such.

## 1. Summary

**Where the game stands.** The typical frame is fast: 7.8 ms at High with a drawn resort and 3,000 guests (about
128 frames a second), 11.1 ms at p95. The frame waits on the graphics card. So the game does not have a "slow"
problem. It has three others:

1. **It is uneven.** Edits, saves, first uses and the hour's turn each produce single long frames or stalls,
   from 15 ms to over a second. None of them shows in the benchmark, which skips them all.
2. **Fast-forward and skips redo too much.** Each game hour re-sends nearly every snow tile to the graphics
   card, rebuilds the far shadows several times a second, and runs the hour as one unsliced lump on the worker.
3. **There is little spare room where the next work will land.** The slowest views are already 10 to 13 ms, and
   the simulation's hour edge is already tens of milliseconds over its 4 ms budget on a big resort.

**How many.** 186 findings: 28 Large, 71 Medium, 83 Small, and 4 with no gain rating (limits and cross-references).
A row with a range, such as "M to L", is counted at its lower end. Every one is in section 3.

**The ten largest**, in the order I would weigh them. "Held" means the second reader could not break it.

| # | Finding | Rows | Why it matters | Second reader |
| --- | --- | --- | --- | --- |
| 1 | Frame pacing: V-Sync off and no cap by default, and moving things have no delay buffer behind the newest snapshot | PA-029, PA-030, PA-031 | The cheapest route to "buttery": the same frame rate looks smoother | Held; PA-030 narrowed (stalls, rarely jumps) |
| 2 | Any edit, even a rename, re-sends the design, rebuilds paths and line layouts, and rebuilds the whole snow keep field with a full upload | PA-001, PA-002, PA-003 | A hitch on every edit; likely the measured 23 ms spike | PA-002 held; PA-001 narrowed |
| 3 | Saving runs wholly on the main thread and autosave fires every interval | PA-004, PA-154 to PA-157 | A 0.4 to 1 s freeze every 10 minutes | Held |
| 4 | Real play pays for up to four pointer ray marches a frame, each ground sample up to 18 native reads; gun pins and labels add more. The benchmark skips all of it | PA-083 to PA-086, PA-185 | Possibly several ms of main thread that no number on file shows | Held as an upper bound |
| 5 | Every near tree is drawn again in all four shadow cascades; the snow shell's shadow pass runs its full edge code | PA-065, PA-069, PA-071 | The largest card-time room that leaves the picture alone | Held |
| 6 | Each game hour re-sends every fine snow tile and nearly every 8 m tile; the far shadow map is rebuilt whole about 4 times a second at speed, even when switched off | PA-015, PA-016 | Why 8× and the minutes after a skip feel rough | Held; PA-015 is worse than first written |
| 7 | The hour's turn is one lump: the rules' slicing is unused, the pipe solve and a per-trail grooming preview run on the tick | PA-017, PA-118, PA-100, PA-119 | Chairs and skiers stall at each game hour; it is also the first wall for a deeper sim | Held; PA-100 narrowed |
| 8 | First-use stalls: no shader warm-up, about 20 late loads | PA-005, PA-006 | The first hour of play stutters most, which is when a new player judges the game | Not sent (needs a run) |
| 9 | The maths behind edits: the grader locates points it never reads, and a bit helper is 30× slower than it need be | PA-129, PA-130, PA-131 | Edit previews are 139 to 674 ms against a 100 ms budget | PA-130 held; PA-129 narrowed |
| 10 | Launch opens the mountain twice, and loading a save freezes the window | PA-140, PA-148 | Seconds off every start | Not sent |

Also worth the owner's eye, though smaller: snow shells draw on tiles with no snow (PA-047, 1.1 ms off-season);
the command log grows for ever (PA-113); a stack trace is taken for every log line (PA-169); and CI has no speed
gate at all (PA-177).

**What the second reader changed.** Of the 18 largest claims, 10 held as written, 8 were narrowed and none was
wrong. The two weakest were PA-123 (threads fighting over memory in the snow hour: now marked unconfirmed and
small) and PA-045 (the soft shadow filter beyond range: now unconfirmed, because Unity's own shader could not be
read here). The tables carry the corrected wording.

**What this does not say.** No row here has been measured for this report. About a third are labelled "Needs a
run"; section 6 lists the nine runs that would settle them.

## 2. Charts

![Where a typical frame goes](performance-audit/frame.svg)

![Hitches against the 60 and 30 a second lines](performance-audit/hitches.svg)

![Findings by area and gain](performance-audit/areas.svg)
## 3. Findings

Every row has the status **Recorded**. Nothing here is fixed, planned or scheduled.

How to read the columns:

- **Where**: paths are under `Assets/MountainPlanner/`; `R/` is `Runtime/`, `S/` is `Art/Shaders/`. Lines are as of
  `origin/main` 8bf36e30.
- **Cost**: **Measured** (a stored run), **Reasoned** (counted from the code), or **Needs a run**.
- **Gain**: **L** is at least 1 ms a frame, a hitch over 50 ms, or 20% of a skip. **M** and **S** are below that.
- **Effort**: S is days, M is a week or so, L is more.
- **Picture**: *none*, *near* (near-identical: the owner picks from before-and-after pictures), *look* (changes the
  look), *low* (lower settings only).
- **Bytes**: *same* (sim bytes and golden values stay), *moves* (the golden value would move, needs approval),
  *n/a* (not simulation).
- **Conf.**: *Yes* (I opened the lines and they say this), *Likely*, *Unconf.* (only a run can settle it). **2×**
  means the second reader also tried to break it and could not.

### 3.1 Hitches on the main thread

These are single long frames. The typical frame is 7.8 ms, so anything here over 16.7 ms is a visible stutter.

| ID | Finding | Where | Bites | Cost | Fix idea | Gain | Effort | Picture | Bytes | Conf. |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-001 | Every design command, even a rename, bumps the revision. That always re-encodes and hashes the whole design for the sim, rebuilds skier paths, makes a new line layout, and re-runs the trail map pass, the trail layer, the lift list, the labels and a network request. Unchanged lifts and unchanged trail shapes are skipped inside the rebuild. | `R/Domain/Design/DesignHistory.cs:183-192`, `R/Simulation/SimDesign.cs:71`, `R/App/MountainViewer.Built.cs:215-330`, `R/App/MountainViewer.Skiers.cs:214,316-319` | Every edit | Likely the Measured 23.3 ms worst Skiers frame and the 2.5 MB garbage spike (4.36 step 0) | Give each part its own stamp (lifts, trails, network shape) and rebuild only what moved | L | M | none | same | Narrowed 2× |
| PA-002 | Any design revision rebuilds the whole snow "keep" field, re-uploads the whole lift map and re-queues every fine snow tile, even when no station moved. | `R/App/MountainViewer.Skiers.cs:170-200`, `R/Presentation/SurfaceStates.cs:452-503`, `R/Presentation/FineSnowAtlas.cs:262-266` | Every edit | Reasoned: about 15 ms at 1.9 M cells, then about 250 frames of fine uploads | Compare the station list first; rebuild only the changed rectangle | L | S | none | n/a | Yes 2× |
| PA-003 | Lift lines grow one planner run a frame, and every line starts again at 100 places after each rebuild (PA-001). | `R/Presentation/Guests/LineLayout.cs:301-309`, `LineLayout.Ribbon.cs` | After every edit, 15 to 30 frames | Reasoned: 5 to 15 ms a frame, worst case over 50 ms | Keep a line's places when its lift did not change; plan on a job | L | M | none | n/a | Yes |
| PA-004 | The whole save runs on the main thread: it waits up to 2 s for the worker, encodes the snow state, hashes it, encodes and hashes every edit tile, and flushes files. The clock moving marks the game as changed, so autosave fires every interval. | `R/App/Flow/AppFlow.Saves.cs:166-195`, `R/Persistence/Saves/OpenDesign.cs:197-220`, `R/App/MountainViewer.Simulation.cs:229-254,646`, `R/Persistence/Saves/SaveStore.cs:61-156` | Every autosave (default 10 min) and manual save | Reasoned: 0.4 to 1 s freeze, more with many edit tiles (encode about 200 ms by the code's own note) | Worker hands over its copy (it already does); encode, hash and write on a task; main thread only shows the toast | L | M | none | same | Yes 2× |
| PA-005 | Shader variants are compiled the first time a keyword mix is drawn. Terrain has 24 fragment variants; the warm-ups cover one or two. No variant collection exists. | `ProjectSettings/GraphicsSettings.asset:37`, `R/Presentation/Weather/WeatherView.cs:328-334,459`, `R/Presentation/Lifts/GroomerLights.cs:54-68`, `R/Presentation/FineSnowAtlas.cs:329` | First storm, first night, first moguls, first hover | Needs a run (usually 5 to 50 ms each on Direct3D 11) | Record a variant collection from a play session and warm it under the loading cover | L | S | none | n/a | Likely |
| PA-006 | About 20 things are loaded or built the first time they are used: the building set on the first lift, the outline on the first hover, weather shaders, map layers, guns one by one, the screenshot at a skip's start. | `Resources.Load` and `Instantiate` sites across `R/App` and `R/Presentation` | First use of each | Needs a run | Load them under the cover, or on a task before first use | M | S | none | n/a | Yes |
| PA-007 | The fine snow atlas is rebuilt whole when its layout changes. | `R/Presentation/FineSnowAtlas.cs:107-155` | A trail edit that changes the fine tiles | Reasoned: 30 to 70 ms at the cap | Grow in place; move only new tiles | L | M | none | n/a | Yes |
| PA-008 | The earthwork fold runs on the main thread when a tool commits with pads, and when undo crosses a save. | `R/UI/Tools/ToolHost.cs:186-194`, `R/App/Edits/TerrainEditSession.cs:107-112` | Those edits | Measured range for the fold: 66 to 674 ms (`docs/perf/edit-timing.md`) | Run on the edit task like the other folds | L | M | none | same | Yes |
| PA-009 | Whole-field copies on timers: the skier layer copies the whole snow depth every 2 s, traffic resets paths every 10 s, lift lines are re-draped every 15 s while tiles flow. | `R/Presentation/Guests/SkierLayer.cs:284`, `R/App/MountainViewer.Traffic.cs`, `R/App/MountainViewer.Skiers.cs` | Always in play | Reasoned: 2 to 5 ms spikes | Copy only dirty tiles; read the depth field in place | M | S | none | n/a | Yes |
| PA-010 | An edit landing spends its 6 ms a frame budget, then adds `SyncHeightmap` (7.4 ms), the splat, the basemap and two whole-field copies in the same frames. | `R/Presentation/Edits/TerrainEditPipeline.cs:743-744` and the landing steps | Every terrain edit | Measured: commit's slowest frame p95 60 ms (`edit-timing.md`) | Count all landing work against one budget; copy by rectangle | L | M | none | n/a | Yes |
| PA-011 | `UpdateBuiltWork` rebuilds every lift and list in one frame and writes one long log line per lift (with a stack trace, PA-169). | `R/App/MountainViewer.Built.cs:215-330` | Every lift or trail change | Reasoned: about 0.5 ms a lift for the log alone | Rebuild only changed lifts; log behind a switch | M | S | none | n/a | Yes |
| PA-012 | Tree wells re-splat every tree on the site (0.6 to 3 M) when the camera's focus crosses a 32 m step. | `R/Presentation/ForestRenderer.cs:330-359`, `S/ForestCull.compute:163-183` | Every few frames in a pan | Needs a run (about one cull pass each) | Splat only the tiles the 256 m window touches | S | S | none | n/a | Yes |
| PA-013 | Once a second the main thread scans every fourth cell of the snow field. | `R/App/MountainViewer.Simulation.cs:458-478` | Always | Reasoned: about 120 k reads, under 1 ms | Let the worker publish the figure | S | S | none | n/a | Yes |
| PA-014 | Garbage arrives in bursts: 2.6 MB in 3 of 15,489 frames. Sources are PA-001, PA-011 and the list rebuilds (PA-088, PA-089). | 4.36 step 0 runs | Edits, panels | Measured (commit 13b8349f) | See those rows | M | n/a | none | n/a | Yes |

Checked and fine: the whole-field copy in `SurfaceStates.Sync` rarely runs in live play; `contours.Wait()`
(`MountainViewer.Trails.cs:606`) is benchmark-only; the camera makes no depth or opaque copy.

### 3.2 Fast-forward, skips and the hour

| ID | Finding | Where | Bites | Cost | Fix idea | Gain | Effort | Picture | Bytes | Conf. |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-015 | The far shadow map is rebuilt whole in one call each time the light passes its step: one dispatch of about 1.9 M texels with up to 200 samples each, plus about a dozen more dispatches. That is about 4 times a second at a fast clock and more at the very top speed (the code's note says four at most; the 3° cap breaks that above 12° a second). It also builds at 1×, less often, and at night for the moon. It still builds when far shadows are switched off (Low, `-nofarshadows`). A time jump can build twice in one frame. | `R/Presentation/FarTerrainShadow.cs:20-25,184-229,275-340`, `S/FarShadow.compute:62-69`, `R/App/MountainViewer.Settings.cs:54-59` | Fast clock, time scrubs, night | Needs a run; Reasoned 1 to 4 ms on the graphics card each time | Build in row bands over 4 to 8 frames and swap when whole; skip when disabled; or a cheaper sweep | L | M | none | n/a | Yes 2× |
| PA-016 | Each landed snow hour marks every fine snow tile due, with no compare, and the screen copies and queues each one with its 8 neighbours. On the 8 m grid, every tile with snow is re-sent too, because the age value goes up every hour (until a cell is 255 hours old) and the screen takes tiles with no compare. At 8× the uploads never stop. | `R/Simulation/SimWorld.FineStage.cs:21-32`, `R/Simulation/Snow/SimWorld.Snow.cs:180`, `R/Presentation/FineSnowAtlas.cs:173-196`, `R/Simulation/Snow/SnowHour.cs:1031-1042,1085`, `R/Presentation/SurfaceStates.cs:162-176` | Every game hour | Reasoned: 80 or more frames of uploads an hour | Mark a fine tile due only when it changed; stage age in coarser steps; compare before queueing | L | M | near | same | Narrowed 2× |
| PA-017 | The hour roll is one unsliced tick. The rule for slicing it (`HourStepMaxTicks` = 80) and its cursor are never used. | `R/Simulation/SimWorld.cs:480-494,54`, `R/Simulation/Pacing.cs:280` | Every game hour | See PA-018, PA-022, PA-100, PA-118, PA-119 | Use the slicing the rules already describe | L | M | none | moves (order of work in a tick) | Yes 2× |
| PA-018 | The trails' hour makes three blocking crew rounds over all fine cells. | `R/Simulation/Snow/SimWorld.Trails.cs:154-377`, `R/Simulation/Snow/TrailReadiness.cs:249-270` | Every game hour | Needs a run | One round; or fold into the fine-cell hour | M | M | none | same | Yes |
| PA-019 | The worker blocks until the snow hour's crew finishes. In play the hour has a window of 162 ms of real time at 8× against 155 ms measured on four threads. Play uses 4 threads; skips use 11. | `R/Simulation/Snow/SimWorld.Snow.cs:146-169` | Night at 8×, every skip | Measured 155 ms (BG-02 v4, Core test); the game's Mono is about 2.7× slower than .NET | Faster hour (PA-123 to PA-128); more threads in play when cores are free | L | M | none | same | Yes |
| PA-020 | The snow hour's main pass redoes per cell what depends only on weather or only on terrain. | `R/Simulation/Snow/SnowHour.cs:810-945`, `R/Simulation/Weather/WeatherFields.cs:447-463`, `R/Domain/Weather/SnowEnergy.cs:202-473` | Every hour; most of a skip (about 560 s of thread time per 11-day skip, task 4.34) | Reasoned | Remember weather-only terms per row; precompute terrain constants | L | M | none | same | Yes |
| PA-021 | The crew takes one global lock and wakes every thread per unit; the shed walk is serial; whole-field clears; pile caps for all cells. | `R/Simulation/Snow/SnowCrew.cs`, `R/Simulation/Snow/SnowHour.cs:421-439,649-658` | Wet hours | Needs a run | See PA-127 | M | M | none | same | Yes |
| PA-022 | A full state hash runs every hour on the tick, a byte at a time. | `R/Simulation/SimWorld.cs:493,754-837`, `R/Simulation/Guests/SimWorld.Guests.Boundary.cs:247-288` | Every game hour | Reasoned: 1 to 3 ms now, about 6× at 10,000 guests with twice the state | Keep the function, hash off the landing tick | S now, M later | M | none | same if the function is kept | Yes |
| PA-023 | Skips step single ticks while the hill is running, publish a full snapshot and skier render every 50 ms, and take the command queue's lock every step. | `R/Simulation/SimulationHost.cs:169-214,294,312` | Skips | Needs a run | Publish only the clock during a skip | M | S | none | same | Yes |
| PA-024 | After a skip, 80 or more frames of tile uploads land under a live camera. | `R/Presentation/SurfaceStates.cs` | End of every skip | Reasoned | Upload more a frame while the skip's cover is still up | M | S | none | n/a | Yes |
| PA-025 | An edit that lands while tile uploads are pending forces a whole-map sync. Likely the Measured 5.7 ms worst "Snow sync" frame. | `R/Presentation/SurfaceStates.cs` (`Sync`) | Edits at speed | Measured 5.7 ms worst (4.36 step 0) | Sync the edit's rectangle | M | S | none | n/a | Likely |
| PA-026 | The skip dialog builds strings every frame, and the veil and keep variants are not warmed (PA-005). | Skip dialog in `R/UI`, `R/App` | Skips | Small | Update text on change | S | S | none | n/a | Yes |
| PA-027 | The sun and all lighting values are pushed every frame while the clock runs: about 25 native sets. | `R/Presentation/SceneLighting.cs:242-306` | Always in play | Reasoned: under 0.1 ms | Step values at 10 to 15 Hz, keep the sun's turn every frame | S | S | near | n/a | Yes |
| PA-028 | The cloud map updates every third frame, the far shadow at 4 Hz, and timers at 0.1, 0.5, 1 and 2 s all line up, so some frames carry several jobs. | Timers across `R/App/MountainViewer.*.cs` | Always | Reasoned: uneven frames | Spread the phases | S | S | none | n/a | Yes |

Known from task 4.34: a skip to 14 March takes about 186 s; midwinter cost is the snow hour's main pass.

### 3.3 Smooth motion and frame pacing

| ID | Finding | Where | Bites | Cost | Fix idea | Gain | Effort | Picture | Bytes | Conf. |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-029 | A new player runs with V-Sync off and no frame cap. There is no lower cap in menus or when the window loses focus. | `R/Presentation/FramePacing.cs:26-80`, `R/UI/Settings/SettingsWindow.cs:798-799` | Always, until the player changes it | Uneven frame times and tearing; the card runs flat out in menus | V-Sync on by default (or a cap at the display's rate); 30 to 60 in menus and unfocused | L (feel) | S | none | n/a | Yes 2× |
| PA-030 | The clock that moves chairs and skiers runs right up to the newest snapshot and stops there: there is no planned delay behind it. When a snapshot is late, everything stalls for that frame. Afterwards the lost time stays as slack, so the clock only builds a buffer by stalling first; it jumps only when it has fallen more than one snapshot behind. | `R/Simulation/SimulationHost.cs:500-548`, `R/Presentation/Guests/SkierLayer.cs:358` | Early in a session, after any hitch, after a speed change | Visible stalls | Start one snapshot interval behind the newest (a small delay buffer), and ease the rate | L (feel) | M | none | n/a | Narrowed 2× |
| PA-031 | A skier jumps then freezes at each state change: the newest record is drawn with an older draw tick. | `R/Presentation/Guests/SkierLayer.cs:341-358`, `R/Presentation/Guests/SkierPlaceJob.cs:283-290` | Every state change | Visible | Keep the previous record until the draw tick reaches the new one | M | M | none | n/a | Yes |
| PA-032 | The order of the LateUpdate steps is not pinned (camera, viewer, forest). Hovers in Update read last frame's camera. | `R/Presentation/ViewCamera.cs:242`, `R/App/MountainViewer.cs:721-753`, `R/Presentation/ForestRenderer.cs:509` | Camera moves | One frame of lag or shimmer | Set script execution order | M | S | none | n/a | Yes |
| PA-033 | Right-drag pan uses raw mouse deltas. | `R/Presentation/ViewCamera.cs:268,284-285` | Panning | Jitter with the mouse's report rate | Smooth over the frame | S | S | none | n/a | Yes |
| PA-034 | The camera's target and eye follow the raw ground height. | `R/Presentation/ViewCamera.cs:353-369` | Moving over rough ground | Bobbing | Ease the height | S | S | none | n/a | Yes |
| PA-035 | Camera easing uses the raw unscaled frame time. | `R/Presentation/ViewCamera.cs` | After any hitch | One long step | Use a smoothed or clamped time | S | S | none | n/a | Yes |
| PA-036 | Tree LOD switches are hard cuts: no dither, no hysteresis. | `S/ForestCull.compute:54-63` | Camera moves | Popping | Dithered cross-fade over a band; hysteresis | M | M | near | n/a | Yes |
| PA-037 | The automatic tree detail setting steps the LOD bias during the first seconds. | Tree detail timing in `R/Presentation` | First seconds after open | Visible steps | Decide under the cover | S | S | none | n/a | Yes |
| PA-038 | Chair LOD is a hard distance test, and the distances are fixed when the lift is built. | `R/Presentation/Lifts/LiftView.cs:1631-1633,1452` | Camera moves | Popping; wrong after a quality change | Cross-fade; refresh distances with the setting | S | S | near | n/a | Yes |
| PA-039 | During a skip the game asks for 10 frames a second, which V-Sync on ignores. | `R/Presentation/FramePacing.cs:70-80` | Skips with V-Sync on | The screen takes time from the sim | Use V-Sync count instead while held | S | S | none | n/a | Yes |
| PA-040 | The snow shell and the ground pick their detail level separately, so their edges can disagree. | `R/World/TerrainTiles.cs:70,200` | Mid distance | Shimmer at snow edges | Tie the shell's level to the ground's | S | M | near | n/a | Likely |
| PA-041 | Map labels hop between spots. | `R/UI/LabelPlacement.cs` | Camera moves | Visible hops | Ease between spots; hysteresis | S | S | near | n/a | Yes |
| PA-042 | Skier figures turn instantly. | `R/Presentation/Skiers/SkierFigureJob.cs` | Always | Visible snaps | Ease the heading | S | S | near | n/a | Yes |
| PA-043 | The sun turns a little every frame, so the shadow maps never hold still. | `R/App/MountainViewer.Sun.cs`, `R/Presentation/SceneLighting.cs` | Always in play | Possible shadow crawl | Step the sun in small angles | S | S | near | n/a | Unconf. |
| PA-044 | Skier jobs are scheduled and completed in the same call, and the figure job runs on the main thread. | `R/Presentation/Guests/SkierLayer.cs:338-381`, `R/Presentation/Skiers/SkierFigures.cs:198-243` | Every frame | Measured: Skiers step 0.52 ms mean | Schedule in Update, complete in LateUpdate | M | M | none | n/a | Yes |

### 3.4 The graphics card, per pixel

The frame waits on the graphics card (7.7 ms of 7.8), so these rows are where a richer look gets its room.
One terrain pixel today pays about 45 to 60 texture reads, 16 shadow reads and 40 to 50 noise hashes.

| ID | Finding | Where | Bites | Cost | Fix idea | Gain | Effort | Picture | Bytes | Conf. |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-045 | Lit terrain, near-tree and lift pixels ask for the sun's shadow with no distance test of our own, at High's top soft-shadow setting. Whether Unity's filter (about 16 reads) is skipped past the 150 m shadow distance could not be checked here (the pipeline's source is not in this worktree). Tree cards and cables take hard shadows. Medium uses a lighter filter; Low has none. | `S/FarShadow.hlsl:48-53`, `Assets/Settings/Quality_High_RPAsset.asset:57-69` | High and Ultra, sun up | Needs a run; Reasoned 0.3 to 1 ms if the filter is not skipped | Skip the sun's shadow read past the shadow distance (the far map covers it); see also PA-071 | M | S | none | n/a | Unconf. 2× |
| PA-046 | The mogul code is switched on by one global keyword, so every terrain pixel pays it when any trail has moguls. | `R/Presentation/FineSnowAtlas.cs:323-329` | Whenever moguls exist | Measured 0.57 ms (4.36 step 0) | A per-tile material. Deferred by the owner on 2026-11-28; recorded only | M | M | none | n/a | Yes |
| PA-047 | Snow shells draw on every tile whenever the Snow layer is on, even tiles with no snow. | `R/Presentation/GroundLayers.cs:234-240`, `R/World/TerrainTiles.cs:258-283` | Summer, autumn, spring | Measured: the whole shell is 1.12 ms on the plain mountain | Hide a tile's shell when its deepest snow is zero; hide far shells where 1 m of snow is under a pixel | L off-season, M in winter | S to M | none (near for the far switch) | n/a | Yes 2× |
| PA-048 | A shell pixel that is clipped away still runs its snow maths first, and shells are still drawn (then clipped everywhere) while a map overlay is on. | `S/MountainTerrain.shader:756-763` | Snow edges; any overlay | Part of the 1.12 ms | Hide shells while an overlay is on; clip earlier | M | S | none | n/a | Yes |
| PA-049 | The shell pays for inputs only the ground uses (ragged edges, crease reads, ground layers). | `S/MountainTerrain.shader:910,920` | Every shell pixel | Part of the 1.12 ms | Compile them out of the shell variant | M | S | none | n/a | Yes |
| PA-050 | Ambient occlusion runs over the full screen, but only lifts and skiers write the normals it reads. Skiers are drawn in that prepass for little effect. | `Assets/Settings/PC_Renderer.asset:74-86`, `S/LiftStructure.shader:420`, `SkierFigure.shader:196` | Every frame | Measured 0.19 ms | Decide what it is for. If machines only: half resolution. If the whole scene: terrain and trees need a normals pass, which costs more | S | S | near | n/a | Yes |
| PA-051 | Bloom is above zero through winter afternoons. The benchmark is pinned at noon, so it never sees this. | `R/Presentation/SceneLighting.cs:305`, `R/Presentation/LightingPreset.cs:28-127` | Afternoons, night | Needs a run | Measure it; keep if wanted | S | S | n/a | n/a | Yes |
| PA-052 | The weather pass smooths 5×5 twice and repeats its depth work. It is on whenever cloud cover is over 3%. | `S/WeatherVolume.shader:216-233`, `R/Presentation/Weather/WeatherVolume.cs:126-222`, `R/Presentation/Weather/WeatherView.cs:347,358` | Most winter days | Measured: weather on screen moved High p95 from 8.5 to 9.9 ms | Separable smooth (5+5 instead of 25); share the depth; half resolution with a depth-aware upscale | L | M | near | n/a | Yes |
| PA-053 | Lifts, skiers and cables draw last, on top of terrain already shaded. | Shader queue `AlphaTest+40` in `S/LiftStructure.shader` and others | Lift base | Reasoned: overdraw where the frame is slowest (13.4 ms) | Draw them before terrain | M | S | none | n/a | Yes |
| PA-054 | Lift and skier pixels run pipeline features the game has no use for (extra lights, cookies, light layers). | `S/LiftStructure.shader:142-152`, `Assets/Settings/Quality_High_RPAsset.asset` | Every lift pixel | Small | See PA-172 | S | S | none | n/a | Yes |
| PA-055 | Tree card pixels that are clipped still run full lighting first. | `S/TreeInstanced.shader:167-199` | Forest views (ring forest 10.2 ms) | Needs a run | Clip before lighting | M | S | none | n/a | Yes |
| PA-056 | Anisotropic filtering is forced on for every texture. | `ProjectSettings/QualitySettings.asset` | Every textured pixel | Needs a run | Per texture, where the angle needs it | S | S | near | n/a | Yes |
| PA-057 | The same maps are read more than once in a pixel. | `S/MountainTerrain.shader` | Terrain pixels | Small | Read once, pass along | S | S | none | n/a | Yes |
| PA-058 | Edge, warp and mottle noise runs at any distance, including where it is under a pixel. | `S/MountainTerrain.shader`, `S/SnowEdge.hlsl` | Far terrain (most of an overview) | Measured: snow edges 0.38 ms, sparkle 0.28 ms | Fade the detail out by distance and skip its code past the fade | M | S | none (by construction) | n/a | Yes |
| PA-059 | Code for idle features is compiled in and guarded by run-time tests. | `S/MountainTerrain.shader` | Always | Small | Keywords for the big blocks | S | M | none | n/a | Likely |
| PA-060 | The ground's vertex stage runs the full snow body function. | `S/MountainTerrain.shader` | Every terrain vertex | Small | A lighter path for the ground | S | S | none | n/a | Yes |
| PA-061 | Precipitation always draws 18,000 instances. | `R/Presentation/Weather/Precipitation.cs` | Storms | Small | Scale by intensity and setting | S | S | near | n/a | Yes |
| PA-062 | Upscaling is not available as the renderer stands: MSAA blocks depth priming, temporal anti-aliasing and STP. FSR 1 works with a render scale under 1. | URP assets, `PC_Renderer.asset` | n/a | n/a | A decision for the owner: see section 5 | L (headroom) | L | look | n/a | Yes |
| PA-063 | Whether the shell's "draw before the ground" queue is honoured by Unity's terrain is not proven. If not, ground under deep snow is shaded for nothing. | `R/Presentation/GroundLayers.cs:113-119` | Winter | Needs a run | Frame Debugger check | M if false | S | none | n/a | Unconf. |
| PA-064 | Terrain is rendered into the shadow cascades twice (ground and shell). See PA-069 and PA-070. | `S/MountainTerrain.shader:1291-1347` | Every frame | See those rows | See those rows | | | | | | |

Measured per-feature costs at High on the drawn resort (4.36 step 0, commit 13b8349f, measured on 9e185359):
moguls 0.57 ms, snow edges 0.38, sparkle 0.28, ambient occlusion 0.19, tree wells 0.11.

### 3.5 Shadows and geometry

| ID | Finding | Where | Bites | Cost | Fix idea | Gain | Effort | Picture | Bytes | Conf. |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-065 | Every near tree (LOD 0 and 1) is drawn again in all four shadow cascades. There is one list of visible trees, culled by the camera only, and each draw has a 40 km box. Most LOD 1 trees are past the 150 m shadow distance and can never land in a cascade. | `R/Presentation/ForestRenderer.cs:154,210,453-454`, `S/ForestCull.compute:56-57` | Every frame with sun shadows | Reasoned: 20 to 24 M shadow triangles a frame in a forest view against about 10 M in the main pass. Measured: +96 state changes per cascade across the quality levels | A separate caster list (by reach of shadow, not by camera); reject per cascade in the vertex stage; or cast from LOD 1 only | L in forest | M | none to near | n/a | Yes 2× |
| PA-066 | Trees just outside the view cast no shadow into it, because the shadow passes reuse the camera's list. A low sun's 100 m shadows appear and vanish as the camera pans. | `S/ForestCull.compute:56-57`, `R/Presentation/ForestRenderer.cs:439-444` | Low sun near a forest edge | A picture fault, not time | Fixed by PA-065's caster list | S | with PA-065 | look (fixes it) | n/a | Yes 2× |
| PA-067 | About 480 forest draws are submitted even when they are certainly empty (camera high above the trees). | `R/Presentation/ForestRenderer.cs:150-151,453-454` | Overview, the usual seat | Reasoned: about 0.25 ms of CPU and 384 state changes | Skip a LOD's draws when the camera's height rules it out (exact) | S to M | S | none | n/a | Yes |
| PA-068 | Each forest draw has its own material: 168 draws a pass, none batch. With the cascades that is about 552 of the frame's 690 state changes. | `R/Presentation/ForestRenderer.cs:173-203` | Every frame | Measured counts (pinned baselines); time Needs a run | Texture arrays and one small buffer of per-species values: 2 or 3 materials | S to M | M | none | n/a | Likely |
| PA-069 | The snow shell's shadow pass runs the full snow-edge code per vertex (up to 17 height reads) and per shadow texel, then clips. Up to about 4 M heavy texels a frame. | `S/MountainTerrain.shader:1320,1341-1342`, `S/SnowEdge.hlsl:136-236` | Every frame with snow and sun | Needs a run; part of the shell's 1.12 ms | Drop the per-texel test in the shadow pass; a lighter vertex path | M | S | near | n/a | Yes 2× |
| PA-070 | Ground and shell both cast into every cascade; neither sets its casting mode. | `R/World/TerrainTiles.cs:166-174,262-270` | Every frame | Needs a run | Options with different looks: recorded for the owner | S to M | S | near to look | n/a | Yes 2× |
| PA-071 | From a high camera the four cascades are still drawn and sampled although nothing within 150 m is on screen. | `R/Presentation/SceneLighting.cs:273`, `S/FarShadow.hlsl:50` | Overview | Needs a run (overview is 8.3 ms on the card) | Turn sun shadows off when the nearest surface is past the shadow distance, with a fade | M to L in overview | S | none (by construction) | n/a | Likely |
| PA-072 | A lift terminal is up to 106 separate renderers at full detail and 13 to 14 at its farthest. Tower heads are 3 to 41. | `Editor/LiftImport.cs:213-222`, `Art/Lifts/Prefabs/sessellift_fgq4_drive.prefab` | Every frame a lift is in view | Measured: 6 lifts take draws from 752 to 1,469; 40 lifts reach 2,433 mean and 3,820 in the valley | Merge parts per LOD at import, except moving ones | M now, L at 40 lifts | M | none | n/a | Yes |
| PA-073 | A tower mast is one object, one LOD group and one draw per metre. | `R/Presentation/Lifts/LiftView.cs:1072-1080` | Every frame | Reasoned: about 900 renderers for 6 lifts | Draw masts instanced per lift, or one stretched piece at far LODs | M | M | none | n/a | Yes 2× |
| PA-074 | Every chair of every lift is posed on the CPU each frame before any distance or view test, even when paused or off screen. All chair LODs cast shadows with the whole lift's box. | `R/Presentation/Lifts/LiftView.cs:1616-1651,1276-1278` | Every frame | Measured: Chairs step 0.55 ms mean with 6 lifts, 0.81 with 40 in the run on file | Early-out per lift; cull before posing; cast only from near LODs; pose in a Burst job | M | S to M | none | n/a | Yes 2× |
| PA-075 | Skier figures are skinned again in all four cascades with their full meshes. The asset budget says shadows use the next coarser mesh; the code does not. | `R/Presentation/Skiers/SkierFigures.cs:236-243`, `tools/assets/skiers/budgets.json` | Lift base queue | Reasoned: 1.2 M skinned shadow triangles for a full queue | Shadow-only draws with the coarser mesh; reject per cascade | S to M | S | near | n/a | Yes |
| PA-076 | The forest cull reads every tree on the site every frame (19 to 96 MB of buffer), with no coarse test by tile. | `R/Presentation/ForestRenderer.cs:450-452`, `S/ForestCull.compute:43-68` | Every frame | Needs a run | Test the 121 tile boxes on the CPU and dispatch only visible ranges; a 16-byte cull record | S to M | S to M | none | n/a | Yes |
| PA-077 | Sky visibility is built at open in one dispatch of about 1.2 billion samples. | `R/Presentation/FarTerrainShadow.cs:131-136`, `S/FarShadow.compute:93-106` | Open | Reasoned: tens of ms, under the cover | Store in the terrain cache | S | S | none | n/a | Yes |
| PA-078 | Two Terrain components a tile: 242 for Unity to walk each frame. | `R/App/ResortOpener.cs:237`, `R/World/TerrainTiles.cs:258-283` | Every frame | Main-thread share Needs a run | Kept by design (task 4.07); PA-047 trims it | M | S to M | none | n/a | Yes |
| PA-079 | Padding the shell's culling boxes for snow also loosens the ground's culling, because they share data. | `R/World/TerrainTiles.cs:207-245` | Slightly, every frame | Needs a run; expected small | None unless a run shows more than a few percent | S | n/a | none | n/a | Yes |
| PA-080 | The snowcat's tracks and beacons use property blocks, which take its 37 renderers out of batching. | `R/Presentation/Lifts/Snowcat.cs:351-377` | Groomers in view | Small today | Per-instance data that keeps batching | S | S | none | n/a | Yes |
| PA-081 | Unity's GPU Resident Drawer is off, and the lift shader has no path for it. | `Assets/Settings/Quality_High_RPAsset.asset:86` | n/a | n/a | PA-072 and PA-073 get most of the gain with less risk | M | M to L | none | n/a | Unconf. |
| PA-082 | Why the worst views are slow. Lift base 13.4 ms: the same path with no resort is already 10.8 ms, so most of it is the ground-level view itself (near trees through four cascades, shell shadows, close-up snow). Graded trail 9.9 ms: 8.1 on the bare path. Ring forest 10.2 ms: only 980 draws, so it is tree-card overdraw and the cull, not draw count. | Pinned baselines in `docs/perf/` | Those views | Measured, by subtraction across commits | PA-065, PA-069, PA-055, PA-076 | | | | | Likely |

### 3.6 The main thread and the screen's text, every frame

The benchmark runs with hovers skipped and the HUD off (`R/App/MountainViewer.cs:511`,
`R/App/MountainViewer.Review.cs:200`). So the measured 4.0 ms main thread leaves out rows PA-083 to PA-086.

| ID | Finding | Where | Bites | Cost | Fix idea | Gain | Effort | Picture | Bytes | Conf. |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-083 | One "where is the ground" question on off-trail snow deep enough for the smoothing costs up to 18 native terrain height reads, each with a dictionary lookup, plus 6 spline reads. On trails and bare ground it is one read. | `R/World/TerrainTiles.cs:36,455-477`, `R/Presentation/SnowCursor.cs:24-37`, `R/Presentation/SnowEdge.cs:88-107` | Winter, off-trail snow (most of the map) | Reasoned: 4 to 8 µs a sample against under 1 on bare ground | A CPU copy of earth heights per tile; remember the last tile; march on a cheap height and use the full one only at the end | L (it multiplies the next three rows) | M | none | n/a | Yes 2× |
| PA-084 | Up to four separate pointer ray marches run every frame for hovers (lift, then trail, then building, then water: each runs only if the ones before found nothing), 70 to 450 samples each, even when the mouse and camera are still. It is four over empty ground and one over a lift. Nothing shares or remembers the answer. The HUD readout, an armed tool and the snow card march again. | `R/Presentation/ViewCamera.cs:442-466`, `R/App/MountainViewer.Built.cs:556`, `Sections.cs:233`, `BuildingCards.cs:62`, `WaterCards.cs:108` | Every frame with the pointer on the map | Reasoned: up to about 3 ms a frame in winter at mid zoom, 0.4 ms on bare ground | One shared pointer hit a frame, kept while nothing moved | L | S to M | none | n/a | Narrowed 2× |
| PA-085 | Snow gun pins: every pin is re-grounded once a second and up to 64 sight checks (15 ground samples each) run a frame while the camera moves. | `R/App/MountainViewer.SnowIcons.cs:28-63`, `R/Presentation/Snowmaking/SnowGunIconsView.cs:110,159-240` | Any resort with guns (the layer is on by default) | Reasoned: up to 4.8 ms a frame with 64 or more guns | Re-ground on change, not on a timer; fewer checks a frame; cheap height | L with many guns | M | near | n/a | Yes |
| PA-086 | World labels are projected and their styles rewritten every frame with a still camera. | `R/UI/LandmarkLabelOverlay.cs:146-216`, `R/UI/ContourLabelOverlay.cs:68-110` | HUD on | Reasoned: 0.3 to 0.8 ms at 200 labels; the UI's own cost Unconf. | Skip when camera, size, labels and snow are unchanged; write only on change | M | S | none | n/a | Yes |
| PA-087 | The camera samples the snow three times a frame and writes the near plane every frame. | `R/Presentation/ViewCamera.cs:337-412` | Every frame | Small | Skip when nothing moved | S | S | none | n/a | Yes |
| PA-088 | The Analysis lists rebuild every row up to twice a second even when the panel is closed, once the player has visited the Lifts or Trails tab. | `R/UI/Hud/MountainHud.Lifts.cs:202-209`, `R/UI/Hud/AnalysisList.cs:137-260` | Rest of the session | Reasoned: tens of KB of garbage and a layout each time | Refresh only while shown; update cells in place | M | S | none | n/a | Yes |
| PA-089 | The skier card rebuilds its rows four times a second. | `R/App/MountainViewer.Skiers.cs:530-569`, `R/UI/Hud/MountainHud.Skier.cs:101-131` | A skier selected | Small, steady garbage | Set text in place | S to M | S | none | n/a | Yes |
| PA-090 | Live figures are polled for hidden tabs (trails, grooming, snowmaking), twice a second. | `R/App/MountainViewer.Guests.cs:163-208`, `GroomingTab.cs:73-104`, `SnowTab.cs:47-82` | Always | Small | Poll only what is shown | S | S | none | n/a | Yes |
| PA-091 | The viewer itself gained an `OnGUI` on 2026-12-06 (for a caption used in one review run). The code's own note says every enabled `OnGUI` costs garbage each frame. | `R/App/MountainViewer.WinterWeekRun.cs:354`, `R/App/ViewerOverlay.cs:6-9` | Every frame, every session | Needs a run | Move the caption to a part that is on only in that run | S | S | none | n/a | Yes (cost Unconf.) |
| PA-092 | "Is the pointer over a panel" is asked 6 to 8 times a frame, each a full pick. | `R/UI/PanelPointer.cs` | Every frame | Small | Once a frame | S | S | none | n/a | Yes |
| PA-093 | The camera component is looked up 15 to 20 times a frame, and five render callbacks look up their camera data each frame. | `R/App/MountainViewer.cs:732-751`, `R/Presentation/Weather/WeatherVolume.cs:77` and others | Every frame | Small | Cache | S | S | none | n/a | Yes |
| PA-094 | Three timers walk every icon, shown or hidden, 12 times a second to re-tint it. | `R/UI/MountainHud.cs:138`, `R/UI/Hud/HudIcon.cs:96-135` | Always | Small | One timer; tint on change | S | S | none | n/a | Yes |
| PA-095 | Small writes that happen every frame without need: landmark line widths, about 25 key tests each redoing the modifier check, hut lights, a fan rotation per running gun with no distance cut, the save symbol. | `R/App/MountainViewer.cs:490-575`, `R/App/MountainViewer.Lights.cs:47-71`, `R/Presentation/Lifts/FanGun.cs:197-203` | Every frame | Reasoned: 0.1 to 0.2 ms together | Write on change | S | S | none | n/a | Yes |

Checked and fine in this pass: every send to the sim is gated; the HUD bar's text is set only on change; hoses
deform only at build; map layers do nothing when off; the HUD style sheets have no per-frame transitions.

### 3.7 The simulation: steady state and room to grow

The simulation runs on its own thread, so these rows do not slow the picture directly. They matter for three
reasons: a slow tick shows as stalled chairs and skiers (PA-030), the hour's cost is the cost of a skip, and this
is the room a deeper simulation will spend. The rules' budget is 1.5 ms mean and 4 ms p99 a tick (BG-01 v3).

**Publishing the snapshot**

| ID | Finding | Where | Bites | Cost | Fix idea | Gain | Effort | Picture | Bytes | Conf. |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-096 | Every publish rewrites the whole snapshot (every lift, trail, guest figure, traffic, grooming, lakes, snowmaking), up to about 80 times a second at 8×. Only weather and trail snow are gated by a stamp. | `R/Simulation/SimulationHost.cs:169-214,369-390`, `R/Simulation/SimWorld.cs:690-744` | Always; worst at 8× | Needs a run (budget 0.1 ms a tick) | Split into a per-tick part (clock, skiers) and a board part with stamps; cap the board at 10 to 15 a second | M (L past 10,000 guests) | M | none | same | Yes |
| PA-097 | Two scans over the guest cap (3,000 slots, live or not) in every publish, plus a third while a skier is selected. | `R/Simulation/Guests/SimWorld.Guests.Boundary.cs:20,175` | Every publish | Reasoned: about 3 M reads a second at 8×; ten times that at a 30,000 cap | Running counts per state; a dense list of live slots | S now, M later | M | none | same | Yes |
| PA-098 | Day-level guest figures (lift and terrain capacity, four route searches) are recomputed every publish. | `R/Simulation/Guests/SimWorld.Guests.Boundary.cs:13-49`, `R/Simulation/Guests/GuestDemand.cs` | Every publish | Needs a run | Recompute on a board flip or a new day | S to M | S | none | same | Yes |
| PA-099 | Traffic sums 12 buckets per edge on every publish. | `R/Simulation/Guests/SimWorld.Traffic.cs:79-108` | Every publish | Reasoned: about 2 M adds a second at 8× | A running sum per edge | S | S | none | same | Yes |
| PA-100 | The grooming preview and the 24-hour outlook are rebuilt inside the publish after every game hour, reading every trail's cells, whether or not the grooming tab is open. It is skipped with no groomers, and reduced while a night is already planned. The neighbouring refresh caps itself at 4 trails; this has no cap. | `R/Simulation/Snow/SimWorld.Grooming.cs:1816,215-251,818-852,955-995` (the code's own figure at `:699-700`: about 0.5 ms a trail) | First publish after each game hour by day; every skipped hour | Reasoned: 10 ms or more a game hour at 20 trails, before the game's slower runtime | Build only while the tab is watching; a few trails a publish; never in a skip | M to L | M | none | same | Narrowed 2× |
| PA-101 | Small loops in the grooming snapshot that grow as lanes × pieces, every publish. | `R/Simulation/Snow/SimWorld.Grooming.cs:1825-2021` | Every publish | Small today | Write on a stamp | S | S | none | same | Yes |
| PA-102 | The host sorts 256 step times on every publish. | `R/Simulation/SimulationHost.cs:392-401` | Every publish | Small | A few times a second | S | S | none | n/a | Yes |

**The tick**

| ID | Finding | Where | Bites | Cost | Fix idea | Gain | Effort | Picture | Bytes | Conf. |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-103 | The wind check hashes and divides per lift per tick to find a moment that is fixed per lift. | `R/Simulation/Lifts/SimWorld.Lifts.cs:534-563` | Every tick | Reasoned: 3 µs at 20 lifts, 40 µs at 256 | Store each lift's next check tick | S | S | none | same | Yes |
| PA-104 | Per lift per tick: an 80-byte input struct copied twice, 4 to 6 64-bit divisions, and a walk of all lifts for the next boundary. | `R/Simulation/Lifts/SimWorld.Lifts.cs:327-372`, `R/Simulation/SimWorld.cs:214-240` | Every tick | Small | Read by reference; carry remainders; keep the next boundary | S | S | none | same (golden test) | Yes |
| PA-105 | Guests copy the whole edge-occupancy array every tick, even with no guests. | `R/Simulation/Guests/SimWorld.Guests.cs:237-256` | Every tick | Small | Copy when a count changed | S | S | none | same | Yes |
| PA-106 | Arrivals recompute the cumulative weight per guest type per tick. | `R/Simulation/Guests/SimWorld.Guests.cs:310-330` | Every tick | Small | Carry the running value | S | S | none | same | Yes |
| PA-107 | Popularity is recomputed on every tick with traffic and again in every publish; only the snapshot reads it. | `R/Simulation/Guests/GuestLedger.cs:176-190` | Every tick | Small | Compute at publish | S | S | none | same if not hashed (Unconf.) | Likely |
| PA-108 | Each guest choice does 4 to 5 64-bit divisions per out-edge, and each wake several more. | `R/Simulation/Guests/GuestChoice.cs:63-152`, `R/Simulation/Guests/SimWorld.Guests.cs:345-382,617-623` | Every wake | Small now | Cache per-edge fixed terms when routes rebuild | S now, M at 10,000 | M | none | same | Yes |
| PA-109 | The guests' timing wheel inserts in sorted order, so a burst on one tick costs the square of its size. | `R/Simulation/Guests/GuestColumns.cs:241-259` | Opening, a lift emptying, closing bell | Reasoned: up to 4.5 M steps at 3,000, 50 M at 10,000 | Append, then sort the bucket once when it drains | M at scale | M | none | same if the order key is kept | Yes |
| PA-110 | Leaving a lift line walks the whole line, so a mass give-up costs the square of the line. | `R/Simulation/Guests/SimWorld.Guests.cs:906-914` | A lift on hold with a long line | Reasoned: 0.5 M steps at 1,000 queued | A back link for a direct unlink | S now, M later | S | none | same | Yes |
| PA-111 | Routes are rebuilt (4 guest bands × a full search, plus a lifts-squared pass) on every design message and every hourly board flip, even when only a building or a gun changed. | `R/Simulation/Guests/GuestRouting.cs:144-194` | Every edit, every hour | Reasoned: several ms a time (the test allows 20 ms at 50 lifts) | Skip when the network's shape and the lifts are unchanged | M | M | none | same | Yes |
| PA-112 | A change to the network's shape remaps every skier by linear search. | `R/Simulation/Guests/SimWorld.Guests.cs:120` | Every trail or lift edit | Reasoned: about 3 M compares | Build an old-to-new map once | M | S | none | same | Yes |

**Memory and allocation on the worker**

| ID | Finding | Where | Bites | Cost | Fix idea | Gain | Effort | Picture | Bytes | Conf. |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-113 | The command log grows for the whole session and keeps every design message alive. Only tests read it. | `R/Simulation/SimWorld.cs:92,345-353` | Long sessions with many edits | Reasoned: unbounded | Record only when a test asks, or keep a ring | S a frame, real for memory | S | none | same | Yes 2× |
| PA-114 | Each design fold allocates about 45 arrays on the worker. | `R/Simulation/SimWorld.cs:371-412`, `R/Simulation/Lifts/SimWorld.Lifts.cs:75-142` | Every edit | Small | Reuse when counts are unchanged | S | S | none | same | Yes |
| PA-115 | Snowmaking publishes new objects per solve and per hour. | `R/Simulation/Snowmaking/SimWorld.Snowmaking.cs:105-128`, `SimWorld.Making.cs:645` | Every hour, every network edit | Small | Rotate two or three instances | S | S | none | same | Yes |
| PA-116 | The 8 m snow field is about 86 bytes a cell against the rules' 31 (about 162 MB at the largest site against 64 MB). 53 MB of it is hour scratch kept for ever; 15 MB is a whole-field plane for gun snow that touches a few thousand cells. | `R/Simulation/Snow/SnowField.cs`, `R/Simulation/Snow/SnowHour.cs:134-138`, `R/Simulation/Snowmaking/SimWorld.Making.cs:239` | Memory and cache | Reasoned from field sizes | Sparse gun plane; narrower scratch | M (memory) | M | none | same | Likely |
| PA-117 | Guest state is about 37 separate arrays; one wake touches 10 or more of them. | `R/Simulation/Guests/GuestColumns.cs` | Every wake | Needs a run | One struct for the hot fields | S now, M at 10,000 with deeper state | M to L | none | same if hash and save order are kept | Yes |

**Work on the tick that the rules say is off it**

| ID | Finding | Where | Bites | Cost | Fix idea | Gain | Effort | Picture | Bytes | Conf. |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-118 | The snowmaking pipe solve runs inside the tick every game hour and after any network edit. The rules say "as a job off the tick" (BG-03). | `R/Simulation/Snowmaking/SimWorld.Snowmaking.cs:78-132` | Every game hour with a network | Measured bound: 20 ms at 500 guns on .NET (the test's limit); Reasoned about 50 ms in the game | Run on a second thread and land at a fixed later tick, as the snow hour does | L | M | none | same if it lands before its first reader | Yes 2× |
| PA-119 | Collecting runoff walks every snow cell on one thread at the landing tick, 24 times a game day, frozen or not. | `R/Simulation/Water/SimWorld.Sources.cs:264-272` | Every game hour with a water source | Reasoned: 3 to 6 ms | Skip when the hour had no runoff; or sum inside the snow hour's units | M | S | none | same | Yes |
| PA-120 | Grooming makes two or three passes over every trail cell each hour on the tick. | `R/Simulation/Snow/SimWorld.Grooming.cs:397-419,636-655,703-710` | Every game hour | Reasoned: 2 to 4 ms | One pass; or let the fine-cell hour produce the sums | S to M | M | none | same | Yes |
| PA-121 | A command that touches snow terrain mid-hour blocks the worker until the snow hour ends. | `R/Simulation/Snow/SimWorld.Snow.cs:152`, callers in `SimWorld.cs:269`, `SimWorld.Paint.cs:55`, `SimWorld.Trails.cs:71`, `SimWorld.Grooming.cs:258` | Edits during play | Measured upper bound 155 ms | Hold the command to the landing tick | M to L | M | none | may move (if the golden script sends such commands mid-hour) | Yes |
| PA-122 | Staging writes four planes a cell at a time. | `R/Simulation/SimSnow.cs:423-431` | Tiles due | Small (budget 0.2 ms a tick) | Keep the four bytes together and block-copy | S to M | M | none | same | Yes |

**Inside the snow hour (per cell; this is the cost of a skip)**

| ID | Finding | Where | Bites | Cost | Fix idea | Gain | Effort | Picture | Bytes | Conf. |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-123 | Every cell writes into a per-unit ledger, and two per-band flag arrays sit side by side in memory. The second reader found the ledgers are large enough (88 bytes) that threads rarely share a cache line, so this is at most a small part of why 4 threads give 2.6× and not 4×. | `R/Simulation/Snow/SnowHour.cs:352-383,821,931`, `R/Simulation/Snow/SnowField.cs:180-183` | Every hour | Needs a run | Add up in locals; store once per unit (cheap to try) | S to M | S | none | same | Unconf. 2× |
| PA-124 | The rounding divide used in the innermost loops costs one 64-bit division and a branch a call; reading a cell's weather makes 5 of them (7 when wet), and the energy step more. Every divisor is a constant. | `R/Domain/Weather/WeatherMath.cs:182-189`, `R/Simulation/Weather/WeatherFields.cs:447-461`, `R/Domain/Weather/SnowEnergy.cs:116-119,202-473` | Every snowy cell, every hour | Needs a run; Reasoned 10 to 25% of the 407 ms hour | Fixed-divisor versions; exact multiply-and-shift where the range is proven and tested | M to L | M | none | same if exact (must be proven) | Narrowed 2× |
| PA-125 | Constants for the hour and small pure functions are recomputed per cell. | `R/Domain/Weather/SnowEnergy.cs:209,462`, `R/Simulation/Snow/SnowHour.cs:810-945,1031-1043` | Every cell | Reasoned | Lift them out; small tables | M | S | none | same | Yes |
| PA-126 | The first pass clears five scratch planes a cell at a time and computes a value the main pass computes again. | `R/Simulation/Snow/SnowHour.cs:360,874` | Wet hours | Reasoned | Block clear; keep the value | S to M | S | none | same | Yes |
| PA-127 | Wet hours: pile caps for the whole field, a one-thread scan of every cell to scatter sheds, and up to 1,024 kernel entries per drifting cell. | `R/Simulation/Snow/SnowHour.cs:421-439,649-658,779-806` | Storm hours (the 21 s worst day) | Needs a run | Caps only where a route delivers; scatter over the sorted source list | M to L on storms | M | none | same if the order is kept | Yes |
| PA-128 | The fine-cell hour loops each block 6 to 8 times, and its roll-up counts types 16 times over. | `R/Simulation/Snow/SnowHour.cs:959-1028`, `R/Simulation/Snow/FineSnow.cs:277-282` | Every hour, up to 2 M fine cells | Reasoned | One histogram pass; fuse loops | M | M | none | same | Yes |

Already decided and not re-argued: IL2CPP and Burst for the snow would remove most of the bounds checks and much
of the division cost above. The owner shelved both on 2026-11-30.

**The maths behind edits** (Measured, `docs/perf/edit-timing.md`: grading a built run previews in 630 ms p95 after
task P4-01, a new lift 674 ms; the budget is 100 ms)

| ID | Finding | Where | Bites | Cost | Fix idea | Gain | Effort | Picture | Bytes | Conf. |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-129 | The grader locates every span point in each segment's box before it knows which points are claimed (painted and not fixed), though only claimed points are ever read. The root-finder itself runs only for points between two section lines. The waste is largest on switchbacks and diagonal runs, as the code's own note says. | `R/Domain/Design/TrailGrader.Footprint.cs:150-186,412-457` | Every regrade | Reasoned: up to about 600 k visits for about 43 k useful points on a 1.45 km run | Fill the claims first and skip the rest | M to L | S | none | same (the probe checks byte equality) | Narrowed 2× |
| PA-130 | A "count trailing zeros" helper is a bit-by-bit loop, called once per set bit when laying earthwork. A full word costs 2,016 steps instead of 64. | `R/Domain/Design/EarthworkWrites.cs:184-202,305-313` | Every preview | Reasoned: 30 to 100 ms on a preview that opens 100 to 150 tiles | Walk each word once | L | S | none | same | Yes 2× |
| PA-131 | Each opened tile scans every remembered piece and all 4,096 points, and each fresh tile is laid with every earlier piece. | `R/Domain/Design/DesignEarthwork.cs:573-574,617-631` | Every preview on a busy design | Reasoned: 25 to 50 ms at 150 tiles × 300 pieces | An index from tile to pieces; test by word | M to L | M | none | same | Yes |
| PA-132 | Every height sample over edited ground does four binary searches over all edit tiles. | `R/Domain/Edits/EditedHeights.cs:78,100`, `R/Domain/Edits/TerrainEdits.cs:133-160` | Every regrade | Reasoned: 5 to 15 ms | Remember the last tile | M | S | none | same | Yes |
| PA-133 | A regrade allocates about 150 bytes per grid point, plus 17 KB per opened tile. | `R/Domain/Design/TrailGrader.Footprint.cs:487-493`, `R/Domain/Design/DesignEarthwork.cs:542-544` | Every regrade | Reasoned: 15 to 75 MB a run, then a collection | Pooled scratch | M | M | none | same | Yes |
| PA-134 | Three scans of the run's whole bounding box per grade (about 3 M cells for 40 k painted). | `R/Domain/Design/TrailGrader.Footprint.cs:272-280,328-334,372-377` | Every regrade | Reasoned: 10 to 20 ms | Walk the paint's rows | M | S | none | same | Yes |
| PA-135 | The "is this point fixed" test is a callback per point: a dictionary lookup and every lift round. | `R/Domain/Design/TrailEarthwork.cs:320-327`, `R/Domain/Design/DesignEarthwork.cs:100-105` | Every regrade | Reasoned: 3 to 8 ms | Fetch per row | S to M | S | none | same | Yes |
| PA-136 | Tiles are compared point by point and then again by word. | `R/Domain/Design/EarthworkWrites.cs:248-299` | Every preview | Small | One pass | S | S | none | same | Yes |
| PA-137 | The structural limit: a run is regraded whole for any change in its blocks. Station values depend on neighbours only through fixed windows, so a windowed regrade can be exact. `edit-timing.md` already names this as the owner's design decision (DB8). | `R/Domain/Design/TrailGrader.Footprint.cs:45-283` | Every regrade | Measured 100 to 300 ms a run | Regrade only the stations a change reaches | L | L | none | same if exact | Likely |

Not explained by this reading: the new-lift preview (674 to 1,497 ms). The lift earthwork, rope and tower code
was not read.

**Hard limits a deeper simulation will meet**

| ID | Finding | Where | Bites | Cost | Fix idea | Gain | Effort | Picture | Bytes | Conf. |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-138 | The guest cap and the day record's length are pinned in the save format: a save with other values is refused. Raising either is a format change with a migration. | `R/Simulation/Guests/SimWorld.Guests.Boundary.cs:367-371` | When the cap is raised | n/a | Plan the version bump with the deeper sim | n/a | M | none | moves | Yes |
| PA-139 | Fixed widths and table sizes: skier slot and node numbers are 16-bit (65,535), edge codes 15-bit; 256 lifts, 1,024 trails, 4,096 events, 512 queued commands, 800 stations a trail. | `R/Simulation/Guests/SkierRenderBuffers.cs`, `R/Simulation/SimSnapshot.cs:60-423`, `R/Domain/Design/TrailGrader.cs:29` | Past 10,000 guests or very large resorts | n/a | Recorded for planning | n/a | M | none | moves | Yes |

What breaks first as the simulation grows, in order: (1) the hour-edge ticks (PA-118, PA-100, PA-119, PA-022);
(2) publish cost × publish rate at 8× (PA-096, PA-097); (3) the square-law bursts (PA-109, PA-110); (4) the
pinned cap (PA-138); (5) per-guest memory and hashing (PA-117, PA-022); (6) routing (PA-111); (7) the widths
(PA-139); (8) the snow hour past four threads (PA-123, PA-127).

Checked and fine: no per-tick allocation in the guests (a test asserts 0 bytes over 4,000 ticks at 3,000 skiers);
tick cost follows the crowd, not the cap; dry hours skip tiles with no snow; snapshots swap without locks.

### 3.8 Loading, saving, memory and settings

**Starting the game and opening a resort** (one open of Jackson Hole 5 km is 4.9 s, Measured in
`docs/plans/phase0-0.3-technical-architecture.md`; 4.2 s of that is Unity's own terrain set-up)

| ID | Finding | Where | Bites | Cost | Fix idea | Gain | Effort | Picture | Bytes | Conf. |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-140 | Launch opens a whole mountain behind the title. Continue or Load then reloads the scene and opens a second one. Going back to the title opens a third. | `R/App/Flow/AppFlow.cs:100-129,433-451,474-479` | Every launch | Two full opens to reach a saved game | Cancel the backdrop when the player clicks; keep the terrain when it is the same site; or a still picture as the backdrop | L | M | none (look for the still) | n/a | Yes |
| PA-141 | The terrain, cliff and splat stages do 4 tiles then give up the frame, whatever the tiles cost. With V-Sync on, each of about 93 yields waits a display refresh. | `R/App/ResortOpener.cs:124,219-231,280-291,323-335` | Every open | Reasoned: up to 1.5 s of waiting at 60 Hz | Pace by time (work about 12 ms, then yield); V-Sync off under the cover | M | S | none | n/a | Yes (wait Likely) |
| PA-142 | All 121 snow shells are created in one frame. | `R/App/ResortOpener.cs:233-240` | Every open, under the cover | Needs a run (0.2 to 0.5 s) | Fold into the paced loop | S | S | none | n/a | Yes |
| PA-143 | Every open re-hashes the whole terrain cache (about 390 MB) with SHA-256, after copying each array first. | `R/Persistence/TerrainCache.cs:121-151`, `R/Persistence/GridFile.cs:139-144` | Every open | Reasoned: 2 to 4 core-seconds | The cache is not a frozen format: verify once, or use a fast checksum, in place | M | S | none | n/a | Yes |
| PA-144 | Decoding makes four or five copies of each tile: about 1.2 GB of short-lived arrays per open. | `R/Persistence/GridFile.cs:130-248`, `R/World/TerrainTiles.cs:116-140` | Every open | Reasoned; it also sizes the managed heap for the session | Inflate straight into the target; pool buffers | M | M | none | n/a | Yes |
| PA-145 | All decoded heights (206 MB) and splat texels (about 250 MB) stay alive until the snowpack is built, though Unity has its own copies by then. All 121 decodes start at once. | `R/App/ResortOpener.cs:195-198,267` | Open's memory peak | Reasoned: about 450 MB held together | Build the snowpack's plane as each tile lands; bound the decodes in flight | M | M | none | same (check the golden hash) | Yes |
| PA-146 | Forest instances are flattened with a generic one-by-one copy (about 190 MB of passing copies), then uploaded in one 96 MB call on the main thread. | `R/App/ResortOpener.cs:361-363`, `R/Presentation/ForestRenderer.cs:103-108` | Every open | Reasoned: 30 to 80 ms main-thread hitch | Allocate once and block-copy; upload in slices | M | S | none | n/a | Yes |
| PA-147 | Building the snowpack is one thread and about ten whole-grid arrays. | `R/App/ResortOpener.cs:381-392,437-524` | Every open | Needs a run | Per-tile in parallel, keeping sums exact | S to M | S to M | none | same (must be kept) | Yes |
| PA-148 | Opening a save reads the save, every edit tile and the snow state on the main thread, with the window frozen and no progress bar; later the snow state is decoded on the main thread too. | `R/App/Flow/AppFlow.Saves.cs:43-78`, `R/Persistence/Saves/SaveStore.cs:229-259`, `R/App/MountainViewer.Simulation.cs:198-216` | Every load | Reasoned: 0.4 to 1 s | Do it on a task while the terrain opens | L | M | none | same | Yes |
| PA-149 | Loading live snow builds a full snow field, throws it away, and refreshes every tile three times. | `R/Simulation/SimSnow.cs:92-112,217-233` | Every load | Reasoned: about 80 MB of garbage, tens of ms | Adopt the loaded field; refresh once | S to M | S | none | same (check the fixture) | Yes |
| PA-150 | The cache check makes 484 file-exists calls, and the manifests are parsed two or three times. | `R/Persistence/TerrainCache.cs:100-114`, `R/App/ResortOpener.cs:151-169` | Every open | Reasoned: 10 to 50 ms | List the folder once; pass the parsed manifests | S | S | none | n/a | Yes |
| PA-151 | Each showing of the title re-scans the library and parses every save file of the site in full to read five fields. | `R/App/Flow/AppFlow.cs:386-397`, `R/Persistence/Saves/SaveStore.cs:265-299`, `R/Persistence/Saves/SaveJson.cs:679-698` | Title screen, with many saves | Reasoned: 0.5 to 1 s at 20 large saves | Read only the header; or a small index file | M | S to M | none | n/a | Yes |
| PA-152 | The site picker's screen is built at boot. | `R/App/Flow/AppFlow.cs:132-152` | Launch | Needs a run (10 to 50 ms) | Build on first use | S | S | none | n/a | Yes |
| PA-153 | First open of a new site: three download loops read one window after another, and the cache is compressed at the slowest level. | `R/Acquisition/CoverAssembler.cs:157,233`, `R/Acquisition/HeightAssembler.cs:147`, `R/Persistence/GridFile.cs:254` | First open only | Needs a run | Start reads together under the existing gate; faster compression | S to M | S | none | n/a | Yes (loops only) |

**What a save costs** (the freeze itself is PA-004)

| ID | Finding | Where | Bites | Cost | Fix idea | Gain | Effort | Picture | Bytes | Conf. |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-154 | Each save re-encodes and re-hashes every edit tile, changed or not, then finds the file already exists. | `R/Persistence/Saves/SaveStore.cs:87-104`, `R/Persistence/Saves/SaveTileFile.cs:29-51` | Every save | Reasoned: 33 KB of garbage and 0.15 ms a tile; 0.75 s at 5,000 tiles | Keep the hash on the tile (tiles never change once made) | L on heavily edited resorts | S | none | same, no format change | Yes |
| PA-155 | After writing, the save and its backup are both read back and parsed in full to list which tile files are in use. | `R/Persistence/Saves/SaveStore.cs:144-183` | Every save | Reasoned: 40 to 100 ms | Pass the list just written | M | S | none | same | Yes |
| PA-156 | The snow state is encoded as 23 M small numbers through a per-value switch, into a buffer copied three times. | `R/Simulation/Snow/SnowCodec.cs:20-45`, `R/Simulation/SimSidecar.cs:228-299` | Every save | About 200 ms by the code's own note | One loop per plane; reserve room per tile | M | S to M | none | same | Yes |
| PA-157 | The snow state is hashed with SHA-256 for its file name on top of its own state hash, on save and on load. | `R/Persistence/Saves/SaveStore.cs:107-121` | Every save and load | Reasoned: about 200 ms at 30 MB | Keep it (frozen format) but off the main thread | M | S | none | same | Yes |
| PA-158 | Renaming a save reads and rewrites the whole save. | `R/Persistence/Saves/SaveStore.cs` (`Rename`) | Rename | Small | Rewrite only the header file | S | S | none | same | Yes |

**Memory** (total today is about 2.5 GB; graphics memory 1.3 to 1.6 GB of a 7 GB budget)

| ID | Finding | Where | Bites | Cost | Fix idea | Gain | Effort | Picture | Bytes | Conf. |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-159 | After the first save the worker keeps a spare full snow field for ever (72 MB), including a plane it never copies. | `R/Simulation/SimWorld.Sidecar.cs:31-35` | After first save | Reasoned | Drop the unused plane; release after idle | S | S | none | same | Yes |
| PA-160 | Snow depth lives in seven or eight places: worker, two staging planes, the screen's field, two textures each with a CPU mirror, the skier layer's copy, the resort's seed. | `R/Simulation/SimSnow.cs`, `R/Domain/Snow/SnowDepthField.cs`, `R/Presentation/SurfaceStates.cs:90-156`, `R/Presentation/Guests/SkierLayer.cs:283-284`, `R/App/ResortOpener.cs:302-305` | Memory | Reasoned: about 68 MB outside the worker | Share one array with the skier job; drop the seed once the worker has it | M (memory) | M | none | n/a | Yes |
| PA-161 | Textures made by script keep a CPU mirror that the code itself calls stale. | `R/Presentation/SurfaceStates.cs:72,90-156`, `R/Presentation/FineSnowAtlas.cs:118-126` | Memory | Reasoned: about 50 MB | Non-readable textures with one shared scratch for whole-map uploads | M (memory) | M | none | n/a | Yes |
| PA-162 | Depth and lift maps are 32-bit float on the graphics card though the source is whole millimetres in 16 bits. | `R/Presentation/SurfaceStates.cs:90-156` | Memory, upload size | Reasoned: about 15 MB, and half the upload bytes | 16-bit with a scale, as the fine atlas already does | S | S to M | near | n/a | Yes |
| PA-163 | The screen's snow state holds several whole-grid planes that could be bytes. | `R/Presentation/SurfaceStates.cs:90-156` | Memory | Reasoned: about 11 MB | Bytes for the keep factors | S | S to M | near | n/a | Yes |
| PA-164 | The resort keeps three or four whole-grid seed arrays for the session; the worker has its own clones. | `R/App/ResortOpener.cs:302-305` | Memory | Reasoned: about 25 MB | Hand them to the worker | S | S to M | none | same | Likely |
| PA-165 | The forest's visible list is sized for every tree in all four LODs, though a tree is in one. Each tree is 32 bytes on the card and again in managed memory; on disk it is 8. | `R/Presentation/ForestRenderer.cs:107,147`, `R/World/ForestInstance.cs` | Memory; the cull's traffic each frame | Reasoned at 3 M trees: 96 + 96 + 48 MB | One list with offsets (36 MB back); a 16-byte tree | M | S for the list, L for packing | none | n/a | Yes |
| PA-166 | A 26 MB scratch buffer for the crown map is kept for redraws. | `R/Presentation/ForestRenderer.cs:403-407` | Memory | Reasoned | Allocate for the redraw | S | S to M | none | n/a | Yes |
| PA-167 | Tree models are imported readable, with a rig, animation and blend shapes. Lifts and buildings turn these off. | `Editor/TreeShading.cs:26-32`, the 54 metas under `Art/Trees/Models/` | Memory | Reasoned: 20 to 40 MB | Free the CPU copy after shading; rig off. A re-import costs LFS space, so batch it with a planned tree import | S | S | none | n/a | Yes |
| PA-168 | Terrain is about 460 MB for heights and splat maps by design. Whether Unity also keeps CPU copies of the splat maps (another 250 MB) is not known. | `R/World/TerrainTiles.cs:146-187` | Memory | Needs a run (a memory snapshot) | Drop the copies if they exist | M if they exist | M | none | n/a | Unconf. |

Nothing was found that grows without bound in memory, except the command log (PA-113). UI lists and event
histories were not read for growth.

**Settings and logging**

| ID | Finding | Where | Bites | Cost | Fix idea | Gain | Effort | Picture | Bytes | Conf. |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-169 | A stack trace is captured for every plain log line. Some fire in play: one long line per lift on every rebuild, one per committed edit, one per design revision. | `ProjectSettings/ProjectSettings.asset:58`; 587 log calls in `Runtime/` | Every edit | Reasoned: about 15 ms and 100 KB of garbage per design change at 30 lifts | No stack trace for plain logs (keep it for warnings and errors); per-lift line behind a switch | M | S | none | n/a | Yes |
| PA-170 | Physics and 2D physics simulate 50 times a second with nothing to simulate. | `ProjectSettings/DynamicsManager.asset`, `Physics2DSettings.asset:41`, `TimeManager.asset` | Every frame | Reasoned: 0.02 to 0.1 ms | Script mode; longer fixed step | S | S | none | n/a | Yes |
| PA-171 | The audio engine runs with no audio in the game. | `ProjectSettings/AudioManager.asset` | Always | Small | Off until sound arrives | S | S | none | n/a | Yes |
| PA-172 | The pipeline keeps light features on that the game has no lights for: extra lights and their shadows, cookies, light layers, probe blending, lens flares, terrain holes, mixed lighting, adaptive performance. Forward+ builds its light clusters each frame for zero lights. | `Assets/Settings/Quality_High_RPAsset.asset`, `Assets/Settings/PC_Renderer.asset` | Every frame; build size; shader load | Needs a run (likely under 0.1 ms) | Turn them off; check the Lift Lab, which has a probe | S | S | none expected | n/a | Yes (cost Unconf.) |
| PA-173 | Graphics jobs are off, so culling and draw set-up use two threads of twelve. | `ProjectSettings/ProjectSettings.asset:586-587` | CPU-bound scenes | No gain while the card is the limit | Try it in a benchmark; Direct3D 11 stability is the known risk | S now | S to try | none | n/a | Yes |
| PA-174 | Unused packages and engine modules ship in the build (navigation, timeline, cloth, vehicles, tilemap, video, VR, 2D physics, particles, analytics and more). | `Packages/manifest.json` | Start-up, build size | Needs a run (build report) | Remove one at a time with the compile check | S | S to M | none | n/a | Likely |
| PA-175 | A template input-actions asset is preloaded and enabled; no code uses it. | `ProjectSettings/ProjectSettings.asset` (`preloadedAssets`) | Every input event | Small | Clear the slot; check menus still take the mouse | S | S | none | n/a | Likely |
| PA-176 | Smaller settings: frame timing queries are on in every release frame for the benchmark's sake; unused mesh channels are not stripped; analytics makes a start-up network call; the 8192 title picture may hold up to 64 MB of graphics memory (not checked whether it is released). | `ProjectSettings/ProjectSettings.asset:96,161,197`, `Editor/TitleStillImport.cs:24-26` | Various | Small | One by one | S | S | none | n/a | Yes |

Checked and fine: no terrain collider; camera depth and opaque textures off; pipeline shader stripping on;
incremental collection on; batching settings right; lift and building models non-readable; the loading cover
turns the camera off until the mountain is whole; cache and forest builds run across cores.

### 3.9 Guard rails: how speed is kept once it is won

| ID | Finding | Where | Cost of leaving it | Fix idea | Effort |
| --- | --- | --- | --- | --- | --- |
| PA-177 | CI has no speed gate. The workflow runs repo checks and .NET tests only. | `.github/workflows/repo-checks.yml` | A slow change merges unseen | A nightly benchmark on the reference PC, compared by `tools/perf/compare.mjs` | M |
| PA-178 | The budgets are far looser than today's numbers: High p95 may be 20 ms against 11.1 measured. A change could cost 8 ms and pass. | `R/App/Benchmark/PerformanceBudget.cs` | Slow drift is allowed | Budgets a little above the pinned run, tightened as wins land | S |
| PA-179 | The compare tool fails only on a rise of more than 0.5 ms and more than 10%. Each re-pin then absorbs the rise. Since November the per-pixel features added about 1.5 ms this way. | `tools/perf/compare.mjs`, `docs/perf/README.md` | Death by small cuts | Keep one fixed reference from a release tag beside the rolling pin | S |
| PA-180 | Hitches under 50 ms are not gated, and the worst frame is recorded but not judged. A 30 ms frame every few seconds passes. | `R/App/Benchmark/FrameStats.cs`, `PerformanceBudget.cs` | Stutter passes | Count frames over 16.7 and 33.3 ms; judge the worst frame per leg | S |
| PA-181 | The warm-up lap hides every first-use stall (PA-005, PA-006). | `R/App/Benchmark/` | First-hour stutter is never measured | A cold run with no warm-up, hitches reported | S |
| PA-182 | The garbage check already fails in all six runs pinned on 2026-12-04 (heap +0.2 to +19.9 MB). | `docs/perf/README.md` | A failing check teaches people to ignore it | Fix the sources (PA-001, PA-088, PA-169) or set a truthful limit | M |
| PA-183 | Main thread, render thread and per-step times are not in the main branch's benchmark. The tools exist on the shelved 4.36 branch (`-featureab`, `FrameSteps`, the CPU split, `tools/perf/pictures.mjs`). | `feature/p4-36-game-audit` (13b8349f) | No one can say where a regression went | Merge those tools | S |
| PA-184 | The benchmark covers one moment: 10:30, 1× speed, no autosave, no night, no storm in most pins, no skip, no edit, a small resort (20 trails, 6 lifts, 3,000 guests). | `R/App/Flow/AppFlow.Saves.cs:130,163`, `R/App/Benchmark/` | Night, 8×, saves, skips and big resorts are unmeasured | Legs for night, 8×, a save, a skip, and a large resort | M |
| PA-185 | Real play is not measured at all: hovers are skipped and the HUD is off, so PA-083 to PA-086 are invisible. The one HUD run on file is the undrawn site. | `R/App/MountainViewer.cs:511`, `R/App/MountainViewer.Review.cs:200` | Several ms of real cost unseen | A leg with the HUD on and a scripted pointer over snow | S |
| PA-186 | Open time, save time and the sim's tick time are not benchmarked. The sim's budgets (BG-01 to BG-11) are checked on .NET in tests; the game's runtime is about 2.7× slower. | `docs/plans/p4-02-sim-rules.md` §9, `Tests/Core` | The game can break budgets the tests pass | Record open, save and tick p99 in the Development player's run | M |

## 4. Room to grow

Two things are coming that cost speed: a more striking look and a deeper simulation. This is the room the
findings would open, and what to build first so the new work lands cheaply.

**The picture.** The frame waits on the graphics card, so new looks spend card time. Today's 7.8 ms typical frame
leaves 8.9 ms under the 60 a second line on the reference card, but the worst views (lift base 13.4 ms) leave 3.

| Where the room comes from | Rows | Card time back (estimate) | Label |
| --- | --- | --- | --- |
| Shadows: trees per cascade, shell caster, shadows off in overview, filter past range | PA-065, PA-069, PA-071, PA-045 | 1 to 2.5 ms in forest and ground views | Needs a run |
| Snow shell: only where there is snow, lighter variant | PA-047 to PA-049 | up to 1.1 ms off-season, 0.2 to 0.4 in winter | Measured bound |
| Detail that fades with distance | PA-058, PA-046 | 0.3 to 0.8 ms in overview | Measured parts |
| Weather pass | PA-052 | 0.5 to 1 ms on storm days | Measured bound (p95 moved 1.4 ms) |
| Tree cards and draw order | PA-055, PA-053 | 0.3 to 1 ms in the worst views | Needs a run |

Taken together that is roughly 2 to 4 ms in the views that are slowest today, with the picture unchanged. An
upscaler (section 5) is a separate, larger lever with a visible cost.

Build first, before new looks: the per-feature switch and step timing from the shelved 4.36 branch (PA-183), so
every new effect states its cost the day it lands; and a fixed reference pin (PA-179).

**The simulation.** The worker has a 1.5 ms mean tick budget and is one thread. A deeper per-guest model spends
three things: tick time per wake, publish time per snapshot, and hour-edge time.

| Where the room comes from | Rows | What it frees |
| --- | --- | --- |
| Hour-edge work off the tick | PA-017, PA-118, PA-100, PA-119, PA-022 | The 4 ms p99: today's hour edge is tens of ms on a big resort |
| Publish by stamp, capped rate | PA-096 to PA-099 | Publish cost stops growing with speed × guests |
| Square-law bursts | PA-109, PA-110 | Opening and closing bell stay flat at 10,000 guests |
| Snow hour | PA-020, PA-123 to PA-128 | Skips and 8× nights; Reasoned 30 to 50% of an hour |
| The cap and widths | PA-138, PA-139 | A planned format bump instead of a surprise |

Build first, before a deeper sim: tick p99 and publish time recorded in the game itself (PA-186), because the
budgets are only checked on .NET today and the game's runtime is about 2.7× slower.

**Feel.** The cheapest change in this report for "buttery smooth" is not a speed-up at all: even frame times
(PA-029) and a small delay buffer for moving things (PA-030, PA-031) make the same frame rate look smoother.

## 5. SKI-E-O: what is public, and what has an equivalent here

Source: its store pages (https://store.steampowered.com/app/4493130/SkiEO_Ski_Resort_Tycoon/ and
https://fallingdamage.itch.io/ski-e-o). These are the maker's own statements and are not verified by me.

| What they say they use | What it does | Equivalent here | Status here |
| --- | --- | --- | --- |
| Unreal Engine 5 with Nanite | Geometry detail scales with the screen automatically; no hand-made LODs, little popping | Unity has no Nanite. The nearest parts: merged lift meshes (PA-072, PA-073), cross-faded LODs (PA-036, PA-038), GPU Resident Drawer (PA-081) | Recorded |
| Upscaling (DLSS, FSR) in the recommended settings | Renders fewer pixels and rebuilds the rest; buys 30 to 50% of card time | FSR 1 works today with a render scale under 1. The better temporal ones (STP, FSR 2, DLSS) need MSAA off and motion vectors, which changes how trees and snow edges are anti-aliased (PA-062) | A decision for the owner: it trades the crisp MSAA look for headroom |
| A modern engine's frame pacing defaults | Even frames out of the box | PA-029, PA-030 | Recorded |

The honest read: their speed comes mostly from rendering fewer real pixels and from an engine that manages
geometry detail for them. This game's typical frame is already fast without either. Where it trails is evenness
(hitches, stalls, popping), which sections 3.1 to 3.3 cover.

## 6. Not judged without a run

Nothing was built, run or benchmarked for this report. These are the measurements that would settle the rows
marked "Needs a run", in order of value. Each is a `measure` lane job through `tools/gpu/gpu.ps1` with
`-errorlogs` and `-quality` passed, on the drawn Jackson Hole resort unless noted.

1. **Real play, HUD on, pointer on snow.** A Development player, not scripted, winter save, markers round
   `GroundAlong`, `HeightAt`, label placement and the gun pins. Settles PA-083 to PA-086.
2. **A cold run.** The benchmark with no warm-up lap and shader compile logging on, first run after a fresh
   install. Settles PA-005, PA-006.
3. **Shadow switches.** The benchmark with tree casting off, shell casting off and figure casting off in turn,
   and with sun shadows off in the overview legs. Settles PA-065, PA-069, PA-071, PA-075.
4. **8× and night.** Graphics-card frame times at 8× with far shadows on and off; upload counts per hour.
   Settles PA-015, PA-016.
5. **A save and a load.** Stopwatch the autosave and the open of a large, heavily edited save (the owner's own).
   Settles PA-004, PA-148, PA-154.
6. **The worker.** Tick p99 and publish time at 1× and 8×; time the first publish after an hour; the snow cost
   report test on 1 and 4 threads before and after PA-123. Settles PA-096, PA-100, PA-118, PA-123.
7. **The edit bench.** `DrawnResortTests.Probe_TheResortsEditsThroughTheFold` lists each regraded piece's time.
   Settles PA-129 to PA-134 (this one needs no graphics card).
8. **A memory snapshot** right after open. Settles PA-145, PA-161, PA-168.
9. **Off-season.** A summer benchmark with the Snow layer on against off. Settles PA-047.

## 7. Already decided or shelved

Recorded with their status; not re-argued here.

| Item | Status |
| --- | --- |
| IL2CPP for the Windows build | Shelved by the owner 2026-11-30. Many rows in 3.7 and 3.8 are exactly where Mono is slowest |
| Burst for the snow simulation | Shelved by the owner 2026-11-30 |
| Direct3D 11 (not 12) | The owner's choice. It limits graphics jobs (PA-173) |
| Moguls as a per-tile material | Deferred by the owner 2026-11-28 (PA-046) |
| A grader that regrades only what a change reaches | Named in `docs/perf/edit-timing.md` as a design change for the owner (PA-137) |
| The game camera has no depth texture | By design; kept |
| Two terrains a tile (ground and snow shell) | By design, task 4.07; PA-047 trims it without changing it |

## 8. How this audit was done

- Read-only, on a fresh worktree of `origin/main` 8bf36e30. No build, test, benchmark or graphics-card run.
- Eight readers each read one area in full and reported with file and line. I opened the cited lines for the
  largest findings of every pass (about 60 line checks); all of those held. A second, independent reader then
  tried to prove the 18 largest claims wrong; its verdicts are marked **2×** in the tables and summarised in
  section 1.
- Measured numbers come from: the pinned baselines in `docs/perf/` (2026-12-05, commit bcd9adf1);
  the shelved 4.36 audit's step 0 (`docs/perf/game-audit.md` on `feature/p4-36-game-audit`, commit 13b8349f,
  measured on 9e185359 and bcd9adf1); `docs/perf/edit-timing.md`; task 4.34's skip profile; and the rules'
  budgets (`docs/plans/p4-02-sim-rules.md` §9).
- Not read, so not judged: the lift earthwork, rope and tower maths; the push planner; the pipe solver's
  internals; the weather step; most of `Acquisition`; UI lists for growth over a long session.
