# Performance ledger

Every finding of the [performance audit](performance-audit.md) (PA-001 to PA-186), the batch it is fixed in,
and where it stands. The audit stays as written on 2026-12-18; states change here. `node tools/perf/ledger.mjs
--check` keeps this complete; `--chart` redraws `performance-audit/ledger.svg`.

**Reference:** v0.3.6 (`dbdb3b9b`), measured once and never re-pinned: `docs/perf/reference-v0.3.6/`.

**States:** *Open*, *In progress*, *Fixed*, *No gain*, *Not real*, *Owner's call*, *Kept as is*. *Fixed* = merged with a measured before and
after; *No gain* = built, measured inside noise, reverted; *Not real* = a run showed the cost is not there;
*Owner's call* = on a phase's decision list; *Kept as is* = an earlier decision, re-shown with numbers at the end.

**Before / After** are the row's own number (a frame time, a hitch, a skip, bytes) at the batch's start and end.

![Findings by batch and state](performance-audit/ledger.svg)

## The index

The same table after every batch, on the reference PC at 1920×1080, measure lane. Each cell will read: v0.3.6
reference → previous batch → now. It is filled from the first baseline run (batch B0).

| Measure | Leg | v0.3.6 | Latest | Batch |
| --- | --- | --- | --- | --- |
| Frame p50 / p95 / p99 (ms) | High, drawn + 3,000 guests | | | |
| Frames over 16.7 / 33.3 ms, worst frame | same | | | |
| Worst views: lift base, forest, graded trail (ms) | same | | | |
| Real-play main thread (ms) | HUD on, pointer on snow | | | |
| Edit preview / commit slowest frame (ms) | `-designbench` | | | |
| Autosave freeze (ms) | save leg | | | |
| Open time (s) | open leg | | | |
| Cold-start worst stall (ms) | cold leg | | | |
| 8×: tile uploads per game hour, frame p95 | 8× and night | | | |
| Snow hour (ms, 1 and 4 threads) | Core cost test | | | |
| Worker tick p99, publish (ms) | Development player | | | |
| Garbage per frame, heap growth | Development player | | | |
| Graphics memory (MB) | Development player | | | |

## How a batch runs

1. Rebase on `origin/main`; tell the Coordinator which files the batch touches; ask for the GPU slot.
2. Re-open each row's lines (the code moves) and confirm it still holds.
3. Fix; targeted tests, `node tools/repo-checks/check.mjs`, `tools/release/compile-check.ps1`, the sim golden value
   unchanged, and a picture compare for anything drawn.
4. Measure after; update the rows here and the index; `--check` and `--chart`.
5. A batch report to the owner (numbers, a chart, trade-offs in plain words); a `demo.bat` entry where there is
   something to feel; one PR, which the owner approves.

Rows marked *look* or *near*, or *moves* under Bytes, go to the phase's decision list instead of being fixed on
their own.

## B0. Measuring tools (phase 0, 7)

| ID | Finding | Gain | Effort | Picture | Bytes | State | PR | Before | After | Trade-off |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-179 | The compare tool fails only on a rise of more than 0.5 ms and more than 10%. | — | S | none | n/a | In progress | | | | |
| PA-180 | Hitches under 50 ms are not gated, and the worst frame is recorded but not judged. | — | S | none | n/a | In progress | | | | |
| PA-181 | The warm-up lap hides every first-use stall (PA-005, PA-006). | — | S | none | n/a | In progress | | | | |
| PA-183 | Main thread, render thread and per-step times are not in the main branch's benchmark. | — | S | none | n/a | In progress | | | | |
| PA-184 | The benchmark covers one moment: 10:30, 1× speed, no autosave, no night, no storm in most pins, no skip, no edit, a… | — | M | none | n/a | In progress | | | | |
| PA-185 | Real play is not measured at all: hovers are skipped and the HUD is off, so PA-083 to PA-086 are invisible. | — | S | none | n/a | In progress | | | | |
| PA-186 | Open time, save time and the sim's tick time are not benchmarked. | — | M | none | n/a | In progress | | | | |

## B1. Edit hitches (phase 1, 9)

| ID | Finding | Gain | Effort | Picture | Bytes | State | PR | Before | After | Trade-off |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-001 | Every design command, even a rename, bumps the revision. | L | M | none | same | Open | | | | |
| PA-002 | Any design revision rebuilds the whole snow "keep" field, re-uploads the whole lift map and re-queues every fine… | L | S | none | n/a | Open | | | | |
| PA-003 | Lift lines grow one planner run a frame, and every line starts again at 100 places after each rebuild (PA-001). | L | M | none | n/a | Open | | | | |
| PA-007 | The fine snow atlas is rebuilt whole when its layout changes. | L | M | none | n/a | Open | | | | |
| PA-008 | The earthwork fold runs on the main thread when a tool commits with pads, and when undo crosses a save. | L | M | none | same | Open | | | | |
| PA-009 | Whole-field copies on timers: the skier layer copies the whole snow depth every 2 s, traffic resets paths every 10… | M | S | none | n/a | Open | | | | |
| PA-010 | An edit landing spends its 6 ms a frame budget, then adds `SyncHeightmap` (7.4 ms), the splat, the basemap and two… | L | M | none | n/a | Open | | | | |
| PA-011 | `UpdateBuiltWork` rebuilds every lift and list in one frame and writes one long log line per lift (with a stack… | M | S | none | n/a | Open | | | | |
| PA-014 | Garbage arrives in bursts: 2.6 MB in 3 of 15,489 frames. | M | n/a | none | n/a | Open | | | | |

## B2. Saves off the main thread (phase 1, 6)

| ID | Finding | Gain | Effort | Picture | Bytes | State | PR | Before | After | Trade-off |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-004 | The whole save runs on the main thread: it waits up to 2 s for the worker, encodes the snow state, hashes it,… | L | M | none | same | In progress | | | | Autosave only: the main thread takes the copies (the worker waits for its tick boundary, as before), a task encodes, hashes and writes. Same files byte for byte. A save, load, rename, delete or quit waits for a running autosave first. Ctrl+S stays on the main thread (BB36 settles the lanes of the document it wrote; finishing late would need a Domain change): kept for a follow-up if its pause still shows. |
| PA-154 | Each save re-encodes and re-hashes every edit tile, changed or not, then finds the file already exists. | L on heavily edited resorts | S | none | same, no format change | In progress | | | | A tile keeps its file hash (weak table keyed by the immutable tile): later saves skip its encode and hash. A little memory per live tile (a 64-character string). |
| PA-155 | After writing, the save and its backup are both read back and parsed in full to list which tile files are in use. | M | S | none | same | In progress | | | | The game remembers each save.json it wrote (size and time); the sweep reads the backup only when it changed since. Keeping one file too many is the safe side. |
| PA-156 | The snow state is encoded as 23 M small numbers through a per-value switch, into a buffer copied three times. | M | S to M | none | same | In progress | | | | One tight loop per plane, room reserved once per tile: 117 to 76 ms in .NET on an 11 km field, same bytes (SnowCodecTests keeps the old writer as the reference). |
| PA-157 | The snow state is hashed with SHA-256 for its file name on top of its own state hash, on save and on load. | M | S | none | same | In progress | | | | Format kept (frozen); for the autosave it now runs on the task. A state read from a save keeps its hash, so a rename doesn't hash it again. |
| PA-158 | Renaming a save reads and rewrites the whole save. | S | S | none | same | In progress | | | | Rename still reads the save (it checks every file), but the write after it skips every tile encode and hash and the state hash. |

## B3. First-use stalls (phase 1, 2)

Also covers BB140 (one slow frame after the first gun placed): 0.3 measured about 109 ms just after the first snow gun
is placed (snowbench ticket 2959). This is the gun load in PA-006 plus the first draw of its shaders in PA-005. Start
after 0.3's fix/bb2-minor-snow merges, because that branch changes the gun-placement click.

| ID | Finding | Gain | Effort | Picture | Bytes | State | PR | Before | After | Trade-off |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-005 | Shader variants are compiled the first time a keyword mix is drawn. | L | S | none | n/a | Open | | | | |
| PA-006 | About 20 things are loaded or built the first time they are used: the building set on the first lift, the outline on… | M | S | none | n/a | Open | | | | |

## B4. Frame pacing and motion (phase 1, 16)

| ID | Finding | Gain | Effort | Picture | Bytes | State | PR | Before | After | Trade-off |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-029 | A new player runs with V-Sync off and no frame cap. | L (feel) | S | none | n/a | Open | | | | |
| PA-030 | The clock that moves chairs and skiers runs right up to the newest snapshot and stops there: there is no planned… | L (feel) | M | none | n/a | Open | | | | |
| PA-031 | A skier jumps then freezes at each state change: the newest record is drawn with an older draw tick. | M | M | none | n/a | Open | | | | |
| PA-032 | The order of the LateUpdate steps is not pinned (camera, viewer, forest). | M | S | none | n/a | Open | | | | |
| PA-033 | Right-drag pan uses raw mouse deltas. | S | S | none | n/a | Open | | | | |
| PA-034 | The camera's target and eye follow the raw ground height. | S | S | none | n/a | Open | | | | |
| PA-035 | Camera easing uses the raw unscaled frame time. | S | S | none | n/a | Open | | | | |
| PA-036 | Tree LOD switches are hard cuts: no dither, no hysteresis. | M | M | near | n/a | Open | | | | |
| PA-037 | The automatic tree detail setting steps the LOD bias during the first seconds. | S | S | none | n/a | Open | | | | |
| PA-038 | Chair LOD is a hard distance test, and the distances are fixed when the lift is built. | S | S | near | n/a | Open | | | | |
| PA-039 | During a skip the game asks for 10 frames a second, which V-Sync on ignores. | S | S | none | n/a | Open | | | | |
| PA-040 | The snow shell and the ground pick their detail level separately, so their edges can disagree. | S | M | near | n/a | Open | | | | |
| PA-041 | Map labels hop between spots. | S | S | near | n/a | Open | | | | |
| PA-042 | Skier figures turn instantly. | S | S | near | n/a | Open | | | | |
| PA-043 | The sun turns a little every frame, so the shadow maps never hold still. | S | S | near | n/a | Open | | | | |
| PA-044 | Skier jobs are scheduled and completed in the same call, and the figure job runs on the main thread. | M | M | none | n/a | Open | | | | |

## B5. The screen at speed (phase 2, 8)

| ID | Finding | Gain | Effort | Picture | Bytes | State | PR | Before | After | Trade-off |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-015 | The far shadow map is rebuilt whole in one call each time the light passes its step: one dispatch of about 1.9 M… | L | M | none | n/a | Open | | | | |
| PA-016 | Each landed snow hour marks every fine snow tile due, with no compare, and the screen copies and queues each one… | L | M | near | same | Open | | | | |
| PA-023 | Skips step single ticks while the hill is running, publish a full snapshot and skier render every 50 ms, and take… | M | S | none | same | Open | | | | |
| PA-024 | After a skip, 80 or more frames of tile uploads land under a live camera. | M | S | none | n/a | Open | | | | |
| PA-025 | An edit that lands while tile uploads are pending forces a whole-map sync. | M | S | none | n/a | Open | | | | |
| PA-026 | The skip dialog builds strings every frame, and the veil and keep variants are not warmed (PA-005). | S | S | none | n/a | Open | | | | |
| PA-027 | The sun and all lighting values are pushed every frame while the clock runs: about 25 native sets. | S | S | near | n/a | Open | | | | |
| PA-028 | The cloud map updates every third frame, the far shadow at 4 Hz, and timers at 0.1, 0.5, 1 and 2 s all line up, so… | S | S | none | n/a | Open | | | | |

## B6. The hour edge on the worker (phase 2, 9)

| ID | Finding | Gain | Effort | Picture | Bytes | State | PR | Before | After | Trade-off |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-017 | The hour roll is one unsliced tick. | L | M | none | moves (order of work in a tick) | Open | | | | |
| PA-018 | The trails' hour makes three blocking crew rounds over all fine cells. | M | M | none | same | Open | | | | |
| PA-019 | The worker blocks until the snow hour's crew finishes. | L | M | none | same | Open | | | | |
| PA-022 | A full state hash runs every hour on the tick, a byte at a time. | S now, M later | M | none | same if the function is kept | Open | | | | |
| PA-100 | The grooming preview and the 24-hour outlook are rebuilt inside the publish after every game hour, reading every… | M to L | M | none | same | Open | | | | |
| PA-118 | The snowmaking pipe solve runs inside the tick every game hour and after any network edit. | L | M | none | same if it lands before its first reader | Open | | | | |
| PA-119 | Collecting runoff walks every snow cell on one thread at the landing tick, 24 times a game day, frozen or not. | M | S | none | same | Open | | | | |
| PA-120 | Grooming makes two or three passes over every trail cell each hour on the tick. | S to M | M | none | same | Open | | | | |
| PA-121 | A command that touches snow terrain mid-hour blocks the worker until the snow hour ends. | M to L | M | none | may move (if the golden script sends such commands mid-hour) | Open | | | | |

## B7. Snow hour and grading maths (phase 2, 18)

| ID | Finding | Gain | Effort | Picture | Bytes | State | PR | Before | After | Trade-off |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-020 | The snow hour's main pass redoes per cell what depends only on weather or only on terrain. | L | M | none | same | Open | | | | |
| PA-021 | The crew takes one global lock and wakes every thread per unit; the shed walk is serial; whole-field clears; pile… | M | M | none | same | Open | | | | |
| PA-122 | Staging writes four planes a cell at a time. | S to M | M | none | same | Open | | | | |
| PA-123 | Every cell writes into a per-unit ledger, and two per-band flag arrays sit side by side in memory. | S to M | S | none | same | Open | | | | |
| PA-124 | The rounding divide used in the innermost loops costs one 64-bit division and a branch a call; reading a cell's… | M to L | M | none | same if exact (must be proven) | Open | | | | |
| PA-125 | Constants for the hour and small pure functions are recomputed per cell. | M | S | none | same | Open | | | | |
| PA-126 | The first pass clears five scratch planes a cell at a time and computes a value the main pass computes again. | S to M | S | none | same | Open | | | | |
| PA-127 | Wet hours: pile caps for the whole field, a one-thread scan of every cell to scatter sheds, and up to 1,024 kernel… | M to L on storms | M | none | same if the order is kept | Open | | | | |
| PA-128 | The fine-cell hour loops each block 6 to 8 times, and its roll-up counts types 16 times over. | M | M | none | same | Open | | | | |
| PA-129 | The grader locates every span point in each segment's box before it knows which points are claimed (painted and not… | M to L | S | none | same (the probe checks byte equality) | Open | | | | |
| PA-130 | A "count trailing zeros" helper is a bit-by-bit loop, called once per set bit when laying earthwork. | L | S | none | same | Open | | | | |
| PA-131 | Each opened tile scans every remembered piece and all 4,096 points, and each fresh tile is laid with every earlier… | M to L | M | none | same | Open | | | | |
| PA-132 | Every height sample over edited ground does four binary searches over all edit tiles. | M | S | none | same | Open | | | | |
| PA-133 | A regrade allocates about 150 bytes per grid point, plus 17 KB per opened tile. | M | M | none | same | Open | | | | |
| PA-134 | Three scans of the run's whole bounding box per grade (about 3 M cells for 40 k painted). | M | S | none | same | Open | | | | |
| PA-135 | The "is this point fixed" test is a callback per point: a dictionary lookup and every lift round. | S to M | S | none | same | Open | | | | |
| PA-136 | Tiles are compared point by point and then again by word. | S | S | none | same | Open | | | | |
| PA-137 | The structural limit: a run is regraded whole for any change in its blocks. | L | L | none | same if exact | Open | | | | |

## B8. Real play on the main thread (phase 3, 15)

| ID | Finding | Gain | Effort | Picture | Bytes | State | PR | Before | After | Trade-off |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-012 | Tree wells re-splat every tree on the site (0.6 to 3 M) when the camera's focus crosses a 32 m step. | S | S | none | n/a | Open | | | | |
| PA-013 | Once a second the main thread scans every fourth cell of the snow field. | S | S | none | n/a | Open | | | | |
| PA-083 | One "where is the ground" question on off-trail snow deep enough for the smoothing costs up to 18 native terrain… | L (it multiplies the next three rows) | M | none | n/a | Open | | | | |
| PA-084 | Up to four separate pointer ray marches run every frame for hovers (lift, then trail, then building, then water:… | L | S to M | none | n/a | Open | | | | |
| PA-085 | Snow gun pins: every pin is re-grounded once a second and up to 64 sight checks (15 ground samples each) run a frame… | L with many guns | M | near | n/a | Open | | | | |
| PA-086 | World labels are projected and their styles rewritten every frame with a still camera. | M | S | none | n/a | Open | | | | |
| PA-087 | The camera samples the snow three times a frame and writes the near plane every frame. | S | S | none | n/a | Open | | | | |
| PA-088 | The Analysis lists rebuild every row up to twice a second even when the panel is closed, once the player has visited… | M | S | none | n/a | Open | | | | |
| PA-089 | The skier card rebuilds its rows four times a second. | S to M | S | none | n/a | Open | | | | |
| PA-090 | Live figures are polled for hidden tabs (trails, grooming, snowmaking), twice a second. | S | S | none | n/a | Open | | | | |
| PA-091 | The viewer itself gained an `OnGUI` on 2026-12-06 (for a caption used in one review run). | S | S | none | n/a | Open | | | | |
| PA-092 | "Is the pointer over a panel" is asked 6 to 8 times a frame, each a full pick. | S | S | none | n/a | Open | | | | |
| PA-093 | The camera component is looked up 15 to 20 times a frame, and five render callbacks look up their camera data each… | S | S | none | n/a | Open | | | | |
| PA-094 | Three timers walk every icon, shown or hidden, 12 times a second to re-tint it. | S | S | none | n/a | Open | | | | |
| PA-095 | Small writes that happen every frame without need: landmark line widths, about 25 key tests each redoing the… | S | S | none | n/a | Open | | | | |

## B9. Shadows and geometry (phase 3, 18)

| ID | Finding | Gain | Effort | Picture | Bytes | State | PR | Before | After | Trade-off |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-065 | Every near tree (LOD 0 and 1) is drawn again in all four shadow cascades. | L in forest | M | none to near | n/a | Open | | | | |
| PA-066 | Trees just outside the view cast no shadow into it, because the shadow passes reuse the camera's list. | S | with PA-065 | look (fixes it) | n/a | Open | | | | |
| PA-067 | About 480 forest draws are submitted even when they are certainly empty (camera high above the trees). | S to M | S | none | n/a | Open | | | | |
| PA-068 | Each forest draw has its own material: 168 draws a pass, none batch. | S to M | M | none | n/a | Open | | | | |
| PA-069 | The snow shell's shadow pass runs the full snow-edge code per vertex (up to 17 height reads) and per shadow texel,… | M | S | near | n/a | Open | | | | |
| PA-070 | Ground and shell both cast into every cascade; neither sets its casting mode. | S to M | S | near to look | n/a | Open | | | | |
| PA-071 | From a high camera the four cascades are still drawn and sampled although nothing within 150 m is on screen. | M to L in overview | S | none (by construction) | n/a | Open | | | | |
| PA-072 | A lift terminal is up to 106 separate renderers at full detail and 13 to 14 at its farthest. | M now, L at 40 lifts | M | none | n/a | Open | | | | |
| PA-073 | A tower mast is one object, one LOD group and one draw per metre. | M | M | none | n/a | Open | | | | |
| PA-074 | Every chair of every lift is posed on the CPU each frame before any distance or view test, even when paused or off… | M | S to M | none | n/a | Open | | | | |
| PA-075 | Skier figures are skinned again in all four cascades with their full meshes. | S to M | S | near | n/a | Open | | | | |
| PA-076 | The forest cull reads every tree on the site every frame (19 to 96 MB of buffer), with no coarse test by tile. | S to M | S to M | none | n/a | Open | | | | |
| PA-077 | Sky visibility is built at open in one dispatch of about 1.2 billion samples. | S | S | none | n/a | Open | | | | |
| PA-078 | Two Terrain components a tile: 242 for Unity to walk each frame. | M | S to M | none | n/a | Open | | | | |
| PA-079 | Padding the shell's culling boxes for snow also loosens the ground's culling, because they share data. | S | n/a | none | n/a | Open | | | | |
| PA-080 | The snowcat's tracks and beacons use property blocks, which take its 37 renderers out of batching. | S | S | none | n/a | Open | | | | |
| PA-081 | Unity's GPU Resident Drawer is off, and the lift shader has no path for it. | M | M to L | none | n/a | Open | | | | |
| PA-082 | Why the worst views are slow. |  |  |  |  | Open | | | | |

## B10. Per pixel (phase 3, 20)

| ID | Finding | Gain | Effort | Picture | Bytes | State | PR | Before | After | Trade-off |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-045 | Lit terrain, near-tree and lift pixels ask for the sun's shadow with no distance test of our own, at High's top… | M | S | none | n/a | Open | | | | |
| PA-046 | The mogul code is switched on by one global keyword, so every terrain pixel pays it when any trail has moguls. | M | M | none | n/a | Open | | | | |
| PA-047 | Snow shells draw on every tile whenever the Snow layer is on, even tiles with no snow. | L off-season, M in winter | S to M | none (near for the far switch) | n/a | Open | | | | |
| PA-048 | A shell pixel that is clipped away still runs its snow maths first, and shells are still drawn (then clipped… | M | S | none | n/a | Open | | | | |
| PA-049 | The shell pays for inputs only the ground uses (ragged edges, crease reads, ground layers). | M | S | none | n/a | Open | | | | |
| PA-050 | Ambient occlusion runs over the full screen, but only lifts and skiers write the normals it reads. | S | S | near | n/a | Open | | | | |
| PA-051 | Bloom is above zero through winter afternoons. | S | S | n/a | n/a | Open | | | | |
| PA-052 | The weather pass smooths 5×5 twice and repeats its depth work. | L | M | near | n/a | Open | | | | |
| PA-053 | Lifts, skiers and cables draw last, on top of terrain already shaded. | M | S | none | n/a | Open | | | | |
| PA-054 | Lift and skier pixels run pipeline features the game has no use for (extra lights, cookies, light layers). | S | S | none | n/a | Open | | | | |
| PA-055 | Tree card pixels that are clipped still run full lighting first. | M | S | none | n/a | Open | | | | |
| PA-056 | Anisotropic filtering is forced on for every texture. | S | S | near | n/a | Open | | | | |
| PA-057 | The same maps are read more than once in a pixel. | S | S | none | n/a | Open | | | | |
| PA-058 | Edge, warp and mottle noise runs at any distance, including where it is under a pixel. | M | S | none (by construction) | n/a | Open | | | | |
| PA-059 | Code for idle features is compiled in and guarded by run-time tests. | S | M | none | n/a | Open | | | | |
| PA-060 | The ground's vertex stage runs the full snow body function. | S | S | none | n/a | Open | | | | |
| PA-061 | Precipitation always draws 18,000 instances. | S | S | near | n/a | Open | | | | |
| PA-062 | Upscaling is not available as the renderer stands: MSAA blocks depth priming, temporal anti-aliasing and STP. | L (headroom) | L | look | n/a | Open | | | | |
| PA-063 | Whether the shell's "draw before the ground" queue is honoured by Unity's terrain is not proven. | M if false | S | none | n/a | Open | | | | |
| PA-064 | Terrain is rendered into the shadow cascades twice (ground and shell). |  |  |  |  | Open | | | | |

## B11. Simulation steady state and growth (phase 4, 23)

| ID | Finding | Gain | Effort | Picture | Bytes | State | PR | Before | After | Trade-off |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-096 | Every publish rewrites the whole snapshot (every lift, trail, guest figure, traffic, grooming, lakes, snowmaking),… | M (L past 10,000 guests) | M | none | same | Open | | | | |
| PA-097 | Two scans over the guest cap (3,000 slots, live or not) in every publish, plus a third while a skier is selected. | S now, M later | M | none | same | Open | | | | |
| PA-098 | Day-level guest figures (lift and terrain capacity, four route searches) are recomputed every publish. | S to M | S | none | same | Open | | | | |
| PA-099 | Traffic sums 12 buckets per edge on every publish. | S | S | none | same | Open | | | | |
| PA-101 | Small loops in the grooming snapshot that grow as lanes × pieces, every publish. | S | S | none | same | Open | | | | |
| PA-102 | The host sorts 256 step times on every publish. | S | S | none | n/a | Open | | | | |
| PA-103 | The wind check hashes and divides per lift per tick to find a moment that is fixed per lift. | S | S | none | same | Open | | | | |
| PA-104 | Per lift per tick: an 80-byte input struct copied twice, 4 to 6 64-bit divisions, and a walk of all lifts for the… | S | S | none | same (golden test) | Open | | | | |
| PA-105 | Guests copy the whole edge-occupancy array every tick, even with no guests. | S | S | none | same | Open | | | | |
| PA-106 | Arrivals recompute the cumulative weight per guest type per tick. | S | S | none | same | Open | | | | |
| PA-107 | Popularity is recomputed on every tick with traffic and again in every publish; only the snapshot reads it. | S | S | none | same if not hashed (Unconf.) | Open | | | | |
| PA-108 | Each guest choice does 4 to 5 64-bit divisions per out-edge, and each wake several more. | S now, M at 10,000 | M | none | same | Open | | | | |
| PA-109 | The guests' timing wheel inserts in sorted order, so a burst on one tick costs the square of its size. | M at scale | M | none | same if the order key is kept | Open | | | | |
| PA-110 | Leaving a lift line walks the whole line, so a mass give-up costs the square of the line. | S now, M later | S | none | same | Open | | | | |
| PA-111 | Routes are rebuilt (4 guest bands × a full search, plus a lifts-squared pass) on every design message and every… | M | M | none | same | Open | | | | |
| PA-112 | A change to the network's shape remaps every skier by linear search. | M | S | none | same | Open | | | | |
| PA-113 | The command log grows for the whole session and keeps every design message alive. | S a frame, real for memory | S | none | same | Open | | | | |
| PA-114 | Each design fold allocates about 45 arrays on the worker. | S | S | none | same | Open | | | | |
| PA-115 | Snowmaking publishes new objects per solve and per hour. | S | S | none | same | Open | | | | |
| PA-116 | The 8 m snow field is about 86 bytes a cell against the rules' 31 (about 162 MB at the largest site against 64 MB). | M (memory) | M | none | same | Open | | | | |
| PA-117 | Guest state is about 37 separate arrays; one wake touches 10 or more of them. | S now, M at 10,000 with deeper state | M to L | none | same if hash and save order are kept | Open | | | | |
| PA-138 | The guest cap and the day record's length are pinned in the save format: a save with other values is refused. | n/a | M | none | moves | Open | | | | |
| PA-139 | Fixed widths and table sizes: skier slot and node numbers are 16-bit (65,535), edge codes 15-bit; 256 lifts, 1,024… | n/a | M | none | moves | Open | | | | |

## B12. Open, load, memory and settings (phase 4, 32)

| ID | Finding | Gain | Effort | Picture | Bytes | State | PR | Before | After | Trade-off |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-140 | Launch opens a whole mountain behind the title. | L | M | none (look for the still) | n/a | Open | | | | |
| PA-141 | The terrain, cliff and splat stages do 4 tiles then give up the frame, whatever the tiles cost. | M | S | none | n/a | Open | | | | |
| PA-142 | All 121 snow shells are created in one frame. | S | S | none | n/a | Open | | | | |
| PA-143 | Every open re-hashes the whole terrain cache (about 390 MB) with SHA-256, after copying each array first. | M | S | none | n/a | Open | | | | |
| PA-144 | Decoding makes four or five copies of each tile: about 1.2 GB of short-lived arrays per open. | M | M | none | n/a | Open | | | | |
| PA-145 | All decoded heights (206 MB) and splat texels (about 250 MB) stay alive until the snowpack is built, though Unity… | M | M | none | same (check the golden hash) | Open | | | | |
| PA-146 | Forest instances are flattened with a generic one-by-one copy (about 190 MB of passing copies), then uploaded in one… | M | S | none | n/a | Open | | | | |
| PA-147 | Building the snowpack is one thread and about ten whole-grid arrays. | S to M | S to M | none | same (must be kept) | Open | | | | |
| PA-148 | Opening a save reads the save, every edit tile and the snow state on the main thread, with the window frozen and no… | L | M | none | same | Open | | | | |
| PA-149 | Loading live snow builds a full snow field, throws it away, and refreshes every tile three times. | S to M | S | none | same (check the fixture) | Open | | | | |
| PA-150 | The cache check makes 484 file-exists calls, and the manifests are parsed two or three times. | S | S | none | n/a | Open | | | | |
| PA-151 | Each showing of the title re-scans the library and parses every save file of the site in full to read five fields. | M | S to M | none | n/a | Open | | | | |
| PA-152 | The site picker's screen is built at boot. | S | S | none | n/a | Open | | | | |
| PA-153 | First open of a new site: three download loops read one window after another, and the cache is compressed at the… | S to M | S | none | n/a | Open | | | | |
| PA-159 | After the first save the worker keeps a spare full snow field for ever (72 MB), including a plane it never copies. | S | S | none | same | Open | | | | |
| PA-160 | Snow depth lives in seven or eight places: worker, two staging planes, the screen's field, two textures each with a… | M (memory) | M | none | n/a | Open | | | | |
| PA-161 | Textures made by script keep a CPU mirror that the code itself calls stale. | M (memory) | M | none | n/a | Open | | | | |
| PA-162 | Depth and lift maps are 32-bit float on the graphics card though the source is whole millimetres in 16 bits. | S | S to M | near | n/a | Open | | | | |
| PA-163 | The screen's snow state holds several whole-grid planes that could be bytes. | S | S to M | near | n/a | Open | | | | |
| PA-164 | The resort keeps three or four whole-grid seed arrays for the session; the worker has its own clones. | S | S to M | none | same | Open | | | | |
| PA-165 | The forest's visible list is sized for every tree in all four LODs, though a tree is in one. | M | S for the list, L for packing | none | n/a | Open | | | | |
| PA-166 | A 26 MB scratch buffer for the crown map is kept for redraws. | S | S to M | none | n/a | Open | | | | |
| PA-167 | Tree models are imported readable, with a rig, animation and blend shapes. | S | S | none | n/a | Open | | | | |
| PA-168 | Terrain is about 460 MB for heights and splat maps by design. | M if they exist | M | none | n/a | Open | | | | |
| PA-169 | A stack trace is captured for every plain log line. | M | S | none | n/a | Open | | | | |
| PA-170 | Physics and 2D physics simulate 50 times a second with nothing to simulate. | S | S | none | n/a | Open | | | | |
| PA-171 | The audio engine runs with no audio in the game. | S | S | none | n/a | Open | | | | |
| PA-172 | The pipeline keeps light features on that the game has no lights for: extra lights and their shadows, cookies, light… | S | S | none expected | n/a | Open | | | | |
| PA-173 | Graphics jobs are off, so culling and draw set-up use two threads of twelve. | S now | S to try | none | n/a | Open | | | | |
| PA-174 | Unused packages and engine modules ship in the build (navigation, timeline, cloth, vehicles, tilemap, video, VR, 2D… | S | S to M | none | n/a | Open | | | | |
| PA-175 | A template input-actions asset is preloaded and enabled; no code uses it. | S | S | none | n/a | Open | | | | |
| PA-176 | Smaller settings: frame timing queries are on in every release frame for the benchmark's sake; unused mesh channels… | S | S | none | n/a | Open | | | | |

## B13. Guard rails closed (phase 4, 3)

| ID | Finding | Gain | Effort | Picture | Bytes | State | PR | Before | After | Trade-off |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| PA-177 | CI has no speed gate. | — | M | none | n/a | Open | | | | |
| PA-178 | The budgets are far looser than today's numbers: High p95 may be 20 ms against 11.1 measured. | — | S | none | n/a | Open | | | | |
| PA-182 | The garbage check already fails in all six runs pinned on 2026-12-04 (heap +0.2 to +19.9 MB). | — | M | none | n/a | Open | | | | |
