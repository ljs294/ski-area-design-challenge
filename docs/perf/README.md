# Performance baselines

The stored benchmark runs that every rendering PR is compared with (0.3 §8.1; task 15). Each file is a game's own
`-benchmark` report (schema `mountain-planner-benchmark/1`) over the fixed camera path on the Jackson Hole 5 km demo,
on the reference PC (RTX 3060 Ti, Ryzen 5 5600X) at 1920×1080. `tools/perf/compare.mjs` fails a run that misses its
budget, or that is slower than its baseline by more than 10% and 0.5 ms (run-to-run noise).

```
node tools/perf/compare.mjs docs/perf/jackson-hole-5km-high.json <run.json>
```

**The performance programme (task 4.36, from 2026-12-20).** [performance-audit.md](performance-audit.md) lists 186
findings (PA-001 to PA-186) from a read-only audit of 8bf36e30; [performance-ledger.md](performance-ledger.md) tracks
each one's batch, state and before-and-after numbers against a fixed v0.3.6 reference (`node tools/perf/ledger.mjs
--check`).

**The programme's legs (B0, from v0.3.6).** Switches beside `-benchmark`, all off by default so the files below are
measured as before:

| Switch | What it measures | Ledger |
| --- | --- | --- |
| `-nowarmup` | No warm-up lap: first-use loads and shader compiles land in the measured laps | PA-181 |
| `-benchspeed 1..4` | The clock at that speed through the laps (4 is the top speed) | PA-184 |
| `-benchuntil HH:MM` | Runs the clock to that game time first (at speed 4), e.g. `21:00` for night | PA-184 |
| `-benchpointer` | The pointer sweeps a figure eight over the screen and every hover runs, as in play | PA-185 |
| `-benchsave N` | After the laps, N timed saves through the autosave's path into `<report>_saves/` (deleted after), never the library | PA-186 |
| `-featureab [a,b]` | Each look feature's GPU cost, switched in interleaved blocks (writes `<report>_featureab.json`) | PA-183 |

Every report now also holds hitches (`framesOver16_7Ms`, `framesOver33_3Ms`, per leg and total), the main and
render thread p50/p95 (`cpuMain*`, `cpuRender*`), each frame step's mean and worst time in a Development player
(`steps`), and under `run`: the open time, the worker's tick (mean, p99 median and worst), the game hours crossed and
the save times. `compare.mjs --reference <file>` adds a column for the fixed v0.3.6 reference, and fails a run whose
frames over 33.3 ms grow by half and by at least 5. `tools/perf/pictures.mjs` compares two runs' leg screenshots.

## Files

| File | Player | Command (all with `-benchres 1920x1080`) | Frame p95 | GPU p95 |
| --- | --- | --- | --- | --- |
| `jackson-hole-5km-high.json` | Release | `-quality high` | 8.46 ms | 8.38 ms |
| `jackson-hole-5km-medium.json` | Release | `-quality medium` | 5.41 ms | 5.16 ms |
| `jackson-hole-5km-low.json` | Release | `-quality low` | 2.87 ms | 2.05 ms |
| `jackson-hole-5km-ultra.json` | Release | `-quality ultra` (no budget: reported, not checked) | 11.32 ms | 11.15 ms |
| `jackson-hole-5km-high-noinstancing.json` | Release | `-quality high -noinstancing` | 8.01 ms | 7.77 ms |
| `jackson-hole-5km-high-dev.json` | Development | `-quality high -laps 1` (exact garbage and memory) | 8.36 ms | 8.40 ms |
| `jackson-hole-5km-medium-dev.json` | Development | `-quality medium -laps 1` | 5.09 ms | 4.92 ms |
| `jackson-hole-5km-high-dev-hud.json` | Development | `-quality high -laps 1 -withhud` | 8.37 ms | 8.42 ms |
| `jackson-hole-5km-high-lifts40.json` | Release | `-quality high -liftbench 40` (40 built lifts: 14 Sessellift FGQ-4, 13 D6, 13 Monta FG4; the log's `[Chairs]` line gives their main-thread cost, 0.81 ms) | 8.34 ms | 8.38 ms |

`demo.bat` 41 runs High and Medium (Release and Development) and High with the HUD, and compares each with its file;
`demo.bat` 42 runs one preset. Run every benchmark through the GPU's measure lane (`tools/gpu/gpu.ps1 run -Lane
measure`), on the desktop itself (remote desktop reports 640×480), with nothing else busy on the machine.

**Low is CPU-bound and noisy.** Its frame time (about 2 ms of GPU work) moves with whatever else the CPU is doing:
four runs on the same machine, two of main and two of P3-01's branch, gave p95 3.10, 3.91, 3.37 and 3.31 ms with GPU
p95 2.05–2.13 ms throughout. The pinned 2.87 ms is from the fast end, so a Low failure in `compare.mjs` isn't a
regression until an A/B on the same machine, run back to back, says so. High, Medium and Ultra are GPU-bound and
steady (High p95 within 4% across runs).

## The drawn resort (Phase 3 task 11)

The same path with a resort built on it (`-drawnresort`: 20 trails, 2 cat tracks, 6 lifts, built by command as it
opens), and the same path, with its extra legs, over the bare mountain (`-drawnpathonly`), so the design's own cost
is the difference. These aren't baselines for `compare.mjs` against the eight above (the path has three more legs);
they're the reference for later drawn runs. Built at 0b6a5bf3, clean, one run after another under one measure slot.

| File | Player | Command | Frame p95 | GPU p95 |
| --- | --- | --- | --- | --- |
| `jackson-hole-5km-high-drawn.json` | Release | `-quality high -drawnresort` | 8.76 ms | 8.65 ms |
| `jackson-hole-5km-high-drawnpath.json` | Release | `-quality high -drawnpathonly` | 8.56 ms | 8.40 ms |
| `jackson-hole-5km-medium-drawn.json` | Release | `-quality medium -drawnresort` | 5.17 ms | 5.08 ms |
| `jackson-hole-5km-medium-drawnpath.json` | Release | `-quality medium -drawnpathonly` | 5.05 ms | 4.90 ms |
| `jackson-hole-5km-high-dev-drawn.json` | Development | `-quality high -laps 1 -drawnresort` (0 B garbage, 1,627 MB graphics memory) | 8.90 ms | 8.93 ms |

The resort costs +0.20 ms at High and +0.12 ms at Medium. `jackson-hole-5km-design-edits.json` is the edit timing
with the resort loaded (`-designbench`, five rounds); [edit-timing.md](edit-timing.md) has its tables, what changed
and what still misses. `demo.bat` 72 opens the resort, 72b runs the frame benchmark, 72c the edit timing; each writes
under `test-results\p3-11\` beside `demo.bat` itself, whichever folder it is started from.

## The drawn resort with 3,000 guests (Phase 4 task 13)

The drawn resort's path with a crowd (`-guests 3000`: the mountain opens, the morning starts and the crowd is topped
up to 3,000 every 4 s), so a later change that slows the guests shows up against these. Re-pinned by task 4.06 at
1d303e82 (the weather on screen: the season's own weather at 10:30, and a pinned big storm), clean, on the measure lane. `demo.bat` 100 runs them with the click and pause timing, 11,000 dots of
headroom and the skier-model proof, under `test-results\p4-13\bench\`.

| File | Player | Command | Frame p95 | GPU p95 |
| --- | --- | --- | --- | --- |
| `jackson-hole-5km-high-drawn-guests.json` | Release | `-quality high -drawnresort -guests 3000` | 11.11 ms | 11.06 ms |
| `jackson-hole-5km-medium-drawn-guests.json` | Release | `-quality medium -drawnresort -guests 3000` | 7.86 ms | 7.70 ms |
| `jackson-hole-5km-high-dev-drawn-guests.json` | Development | `-quality high -laps 1 -drawnresort -guests 3000` (48 B in 1 of 19,403 frames, 1,372 MB graphics memory) | 10.61 ms | 10.74 ms |
| `jackson-hole-5km-high-drawn-guests-bigstorm.json` | Release | `-quality high -drawnresort -guests 3000 -wxlook bigstorm` | 8.21 ms | 7.96 ms |
| `jackson-hole-5km-medium-drawn-guests-bigstorm.json` | Release | `-quality medium -drawnresort -guests 3000 -wxlook bigstorm` | 6.59 ms | 6.35 ms |

4.13's first pins (49e4827f, dots) read High 9.43 ms, a slow run (the same code also read 8.49 and 8.69 ms); High varies by
about 0.7 ms from run to run, and the one-lap Development run's single spots by about 0.6 ms (a first 4.22 run read
drawn-top 5.27 ms, the repeat 4.82 ms).

## History

- **2026-10-05, task 15** (commit 19d5e37): the first baselines, lit by the scene's default lighting preset (the clock didn't run yet).
- **2026-10-16, Phase 3 task 01** (commit 6e803d3, `unity-m2`; decision E10): all eight re-pinned. Since P2-02 (#68)
  the view's clock runs the sun and a benchmark opens at **10:30**, so the old files were measured under a different
  light and no longer described main. Since then P2-01's HUD theme, P2-09's forest look (+6.8% at High) and P2-05's
  settings have also landed. The new files were measured from clean players built at 6e803d3, one run after another
  under one measure slot; a second High and Medium run passed `compare.mjs` against them (both 4% faster at p95:
  High 7.63 ms, Medium 4.49 ms). Low was measured again on its own, because the first Low run shared the CPU with
  other work.

## Re-pinning

Re-pin only when a change is meant to cost or save frame time, or when the benchmark itself changes (its path, its
light, its site), and say why here. Build both players from a clean commit (the report records the SHA and whether the
tree was dirty), run all eight in a row under one measure slot, confirm with a second High and Medium run, and replace
the files in the same PR as the change.
- **2026-10-20, Phase 3 task 09** (commit after a314b7c): `jackson-hole-5km-high-lifts40.json` added. 40 lifts built by `-liftbench 40` (a grid of fixed-grip quads 600 m up the fall line, the game's own build path) cost +0.38 ms p95 at High against the same build with none (7.42 ms); chairs are 0.44 ms a frame of main-thread work with 0 B garbage, so the planned Burst chair job waits (LT29).
- **2026-10-29, Phase 3 task 11** (commit 0b6a5bf3): the drawn resort's five reports and its edit timing added (section above); the eight baselines are unchanged (DB5).
- **2026-11-03, Phase 3 task 16 BB8** (commit 92ac93f4, clean): `jackson-hole-5km-high-lifts40.json` re-pinned. Since P3-09 PR C (#97) `-liftbench 40` builds every third lift as each type, 14 Sessellift FGQ-4, 13 D6 and 13 Monta FG4, not 40 quads; the planned re-pin was never done, so main measured 8.74 / 8.60 ms p95 frame / GPU on 2026-11-01 against the pinned 7.80 / 7.57. New: 8.34 / 8.38 ms; two confirming runs in the same measure session passed `compare.mjs` (8.27 / 8.36, 8.24 / 8.35). The BB7 quit-crash fix in the same PR (the lift shader's accent colour moved to the end of its material block) costs nothing: main as it was (34a11eb8, crashing on quit both times) measured 9.10 / 8.48 and 8.24 / 8.37 in the same session, and main with the pre-LT41 shader 8.26 / 8.36 and 8.17 / 8.34.
- **2026-11-07, Phase 4 task 01** (v0.3.2 release zip, then branch `feature/p4-01-small-fixes`): v0.3.2 against the baselines, on an idle GPU (a first run on 2026-11-06 shared the GPU with another game and was discarded). High 7.77 / 7.58 ms p95 frame / GPU (pass, −2.2%); Medium 5.02 / 4.77 (+7.5%; valley +14%, inforest +12% by spot); 40 lifts 9.40 / 9.23 (+12.7%, fail), its `[Chairs]` line 2.45 ms a frame against 0.81. The cause: the rope sheaves that turn with the rope (#134) read every pivot's world position each frame to test its distance. The fix tests the contact cached at the pose and skips a lift whose sheaves are all past 300 m: 40 lifts 8.69 / 8.50 (+4.2%), `[Chairs]` 0.86 ms. Corbet, valley and slope stay 11–15% over by spot (+0.6–0.9 ms, CPU, GPU +1.5%), as Medium's valley does with no lifts; recorded, not chased. Baselines unchanged.
- **2026-11-07, Phase 4 task 01, the trail window** (branch `feature/p4-01-trail-window`, TL24): the trail look moves from one 2048 m texture to 65 x 65-point pages in a structured buffer, one per 64 m tile a trail reaches, found through a page table. Main against the branch, release games, same session (p95 frame ms): drawn resort High graded 12.57 / 12.75, liftline 7.00 / 7.08, cattrack 5.14 / 5.20, top 4.74 / 4.74; Medium graded 6.83 / 6.91, liftline 4.29 / 4.38, cattrack 4.28 / 4.24, top 4.05 / 3.97; Jackson Hole High forest 6.81 / 6.82, inforest 7.35 / 7.34, cliffs 5.55 / 5.82, ringforest 11.19 / 11.20. Every run passes its baseline; the trail views cost up to about 0.2 ms (four buffer reads per value, filtered by hand, in place of one bilinear sample). The design bench draws 20 of 20 built trails at both ends. Ten trail shots match main within 5 of 255 once built (the hand filtering), and exactly before. Baselines unchanged.
- **2026-11-07, Phase 4 task 01, Direct3D 11** (branch `feature/p4-01-d3d11`, owner's choice): the Windows player now starts on D3D11 (D3D12 stays second in the list, for `-force-d3d12`). D3D12 crashed as the game quit, an access violation in `D3D12Core.dll` as Unity tore the device down (v0.3.1 and v0.3.2 each 2 of 15 style-tile quits); D3D11 quit 30 of 30 clean. Against the baselines (p95 frame / GPU ms, baseline then D3D11): High 7.94 / 7.76 to 7.12 / 7.05; Medium 4.67 / 4.43 to 4.12 / 4.02; Low 2.87 / 2.05 to 2.30 / 2.14; Ultra 11.32 / 11.15 to 10.82 / 10.70; 40 lifts 8.34 / 8.38 to 7.72 / 7.63; drawn resort High 8.76 / 8.65 to 8.30 / 8.43, Medium 5.17 / 5.08 to 4.56 / 4.52. Every run passes. The style tile matches D3D12 within 26 of 255 on 0.17% of pixels; the 2 km trail shots differ on about 1% of pixels, single pixels at tree crowns' edges, not visible side by side. The baselines stay as they are (the switch isn't meant to change frame time; they are D3D12's, and D3D11 runs pass them).
- **2026-11-13, Phase 4 task 13 PR C2** (commit 49e4827f, clean): the three 3,000-guest drawn baselines added (section above); the others are unchanged.
- **2026-11-13, Phase 4 task 22** (commit 4c4cc309, clean, PR #160): the guests near the camera drawn as skier and snowboarder figures; the three 3,000-guest drawn baselines re-pinned (High 9.43 to 8.51 ms p95 frame, Medium 5.37 to 4.86, Development 8.58 to 8.62, 1,326 MB graphics memory). Every view of the High and Medium runs passes the C2 pins; the others are unchanged.
- **2026-11-16, Phase 4 task 06** (commit 1d303e82, clean, after PR #166): the weather on screen (volumetric clouds and rays, fog, cloud shadows, falling snow) costs every view, so the three 3,000-guest drawn baselines are re-pinned (High 8.51 to 9.86 ms p95 frame, Medium 4.86 to 5.46, Development 8.62 to 9.89, 0 B a frame, 1,355 MB graphics memory) and two big-storm ones added (`-wxlook bigstorm`: High 5.85, Medium 4.70; a storm turns the sun's shadow passes off, so it costs less than a clear day). Interleaved with the old pins' own build (4c4cc309) on a quiet machine, two rounds: High +0.98 ms, Medium +0.22 ms, inside 4.06's budget (2.0 and 0.8). A second High and Medium run passes against the new files (9.66, 5.44). A first pinning slot was void: other threads' builds and tests ran beside it (High read 10.98 ms, its confirm 10.23, single views apart by up to 2.1 ms), so the pinning runs checked before each run that no Unity, dotnet or compiler server was busy. The other baselines are not re-pinned and read slower by the weather's cost. Measured before 4.07's #168 merged; if it moves demo 41 beyond noise, 4.07 re-pins.
- **2026-11-17, Phase 4 task 07 A3** (commits 1ce125b6 and 0e3cce7a, PR #173, owner-approved re-pin): the snow is drawn as its own shell, a second set of terrain patches over the earth, which costs every view (more draws even where there is no snow). The benchmark itself changed twice: it waits for the live snow (the shell standing on it) before its laps, and it is a scripted run, so the real pointer left over the window no longer lights a trail mid-lap (that hover allocated 33 MB in the drawn-resort leg, finding A3-13). Ten baselines are re-pinned, each from runs one after another under a measure slot with the other threads held: the five without the drawn resort from the build with the wait, the five 3,000-guest ones from the build with both changes. high 7.94 to 8.27; medium 4.67 to 4.86; high-dev 8.19 to 8.36; medium-dev 4.83 to 5.09; high-dev-hud 8.02 to 8.37; high-drawn-guests 9.86 to 10.53; medium-drawn-guests 5.46 to 6.56; high-dev-drawn-guests 9.89 to 10.61; high-drawn-guests-bigstorm 5.85 to 6.57; medium-drawn-guests-bigstorm 4.70 to 5.22 ms p95 frame. The Development runs allocate 0 B a frame (the drawn-guests one 48 B once, as before). A second High run (8.28 ms) and a second Medium run pass `compare.mjs` against the new files. The others (Low, Ultra, no instancing, 40 lifts, the drawn resort without guests) are not re-pinned and read slower by the shell's cost.
- **2026-12-04, Phase 4 task 10** (commit bcd9adf1 with task 10's uncommitted App-only switches, which are off in the benchmark; owner-approved re-pin "for now", 2026-12-06, decision WW1): the snow look's work since the last pins (moguls #211, snow edges #217, tree wells #219, the snow look #209, ground grass #196) costs every view, and main alone no longer passed them (task 10 finding WF11). Six release baselines are re-pinned from one run each, one after another under a measure slot with the other threads held: high 8.27 to 8.46; medium 4.86 to 5.41; high-drawn-guests 10.53 to 11.11; medium-drawn-guests 6.56 to 7.86; high-drawn-guests-bigstorm 6.57 to 8.21; medium-drawn-guests-bigstorm 5.22 to 6.59 ms p95 frame (p50: 4.80 to 5.58; 3.48 to 4.19; 5.69 to 7.79; 4.56 to 6.10; 4.75 to 6.28; 3.91 to 5.12). Draw calls, batches and triangles are as before: the cost is the graphics card's work per pixel. Two departures from the rule above, to put right at the next re-pin: the tree was dirty, and there was no confirming second High and Medium run. **The garbage check fails in all six** (the old pins: 0 B): the release heap grew by 0.2 to 19.9 MB over a run (it counts every thread), so a run compared with these files still reads FAIL on garbage until that is fixed. The Development baselines are not re-pinned and read slower by the same cost. Task 4.36 (the game audit, on hold after its step 0) measured each feature apart: `game-audit.md` on its branch.
