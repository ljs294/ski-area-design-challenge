# Snowmaking edit timing (Bug Bash 2, BB104)

How long the game stalls when a snow gun or a hydrant is placed with a whole resort loaded. The target is **no frame
over 20 ms caused by the click**, on any resort. The report is the game's own `-snowbench` run (schema
`mountain-planner-snow-edit-benchmark/1`): it opens the Snow gun tool, adds hydrants along the longest water lines until
50 are free, places 50 guns one click each, then undoes every step. For each click it records the click itself, the
slowest frame from the click until thirty frames after everything had landed (the redraw, the network, the solve and
the trail snow layout), and how long that took.

```
Builds\Windows\SkiAreaDesignChallenge.exe -benchres 1920x1080 -quality high -notitle -package <the build's own demo: ..._Data\StreamingAssets\Demo\<id>> -drawnresort -gunline -simto 11-05 -data <scratch folder> -offline -snowbench <out.json>
```

Run it through the GPU's measure lane (`tools/gpu/gpu.ps1 run -Lane measure`). `-snowbenchguns <n>` changes the 50.
`-slowlog` adds a `[Slow]` line to the player's log for every main-thread step of a frame that took 4 ms or more
(`-slowlogms <ms>` sets the 4; a release player has no profiler); leave both off for the numbers. On a save, replace
the scene flags with `-continue -data <a copy of the save folder>` (`tools/saves/copy-my-saves.ps1` makes the copy;
never the player's own folder).

## Results (release player, High, 1920×1080, RTX 3060 Ti, Ryzen 5 5600X)

The demo mountain with the drawn resort and the test gun line (21 trails, 7 lifts, 3 water lines, 19 guns to start).
A still frame is 3.9 ms. The reports are `snow-edit-demo-mountain-before.json` and `snow-edit-demo-mountain.json`.
The "after" build also carries the delete work (BB105), which adds one check to a gun click: no other gun within 6 ft.

| Slowest frame after the click, p50 / p95 | Before (1ac054f8) | After | Frames over 20 ms, before → after |
| --- | --- | --- | --- |
| A hydrant (49 clicks) | 570 / 594 ms | **6 / 7 ms** | 196 → 1 |
| A snow gun (50 clicks) | 578 / 614 ms | **9 / 15 ms** | 202 → 1 |
| Undo (99 steps) | 569 / 599 ms | **5 / 14 ms** | 406 → 0 |

Everything landed (p50): hydrant 1,211 → 15 ms, gun 1,190 → 585 ms, undo 1,190 → 561 ms. The click itself went from
3.3 to 0.5 ms. The report says PASS.

An earlier pair of these runs had no `-package`, so the game fell back to an area in the library of the machine it ran
on and laid the drawn resort over it (the same area before and after). It is kept here as a note only, and its reports
are not stored: hydrant 365 / 383 → 6 / 8 ms, gun 367 / 389 → 8 / 14 ms, undo 364 / 380 → 5 / 11 ms; a still frame
4.3 ms. Always pass `-package` with `-drawnresort -notitle`.

A player's own resort (a copy of a save: 41 trails, 7 lifts, 10 water lines, 167 guns; 1.7 million fine snow cells).
A still frame is 9.2 ms there (finding BB107), which leaves about half the room.

| Slowest frame after the click, p50 / p95 | Before | After | Frames over 20 ms, before → after |
| --- | --- | --- | --- |
| A snow gun (50 clicks) | 1,073 / 1,110 ms | **14 / 20 ms** (a second run: 16 / 22) | 665 → 8 (9) |
| Undo (50 steps) | 1,059 / 1,086 ms | **18 / 25 ms** (21 / 24) | 546 → 20 (30) |

Everything landed (p50): gun 2,130 → 943 ms, undo 2,076 → 850 ms. The click itself went from 8.0 to 1.1 ms. Two runs
of the same build differ by about 2 ms, and both still report FAIL: the gun's p95 is 20.1 and 22.2 ms against the
20 ms gate.

On both resorts one click stands apart: the first gun click of a session takes about 260 ms inside the click itself,
before and after (finding BB106, cause not pinned down). It is the one frame still over on the demo mountain.

## What a click was doing, and what it does now

Before, every design change was treated as a change to the whole resort. Over the bench's 198 edits the old game
redrew every trail and lift 210 times, rebuilt the ski network 203 times and every skier's path 404 times, sent the
design to the simulation twice a click, and (with a pond or a reservoir in the design) rebuilt the whole earthwork and
every catchment each time. Now a change that touches only the snowmaking network, on the same ground, is known as one
(`DesignDocument.SameButSnow`), and over the same edits the game does none of those: 0 redraws, 0 network builds, 0
path builds, one design a click.

The frames that were left after that, named by `-slowlog`, and what was done:

| Step | Was | Now |
| --- | --- | --- |
| The lifts' stations dug out of the snow map, every revision | 12 ms a click | only when the lifts change |
| The trail snow layout's hash, on the frame it landed | 45 ms | worked out on the layout's own thread |
| The trail snow atlas made again for a new layout, every trail back to the 8 m snow until its tiles returned | 22 ms, then coarse snow until the tiles were back | the new layout takes the atlas over: a tile both layouts list keeps its place and keeps drawing |
| The skiers' copy of the trail snow after a new layout | 25–30 ms | a few slots a frame |
| The pipe map and the gun pins tested against the ground again, every site, 64 a frame (each click, each solve; the pins once a second besides) | 5–11 ms a frame for several frames | only a new or moved site is tested; the camera moving still tests all |
| The whole design's bytes hashed for the worker on the click | 6 ms on the large resort | when the worker first reads it, on its own thread |
| The water lines laid on the ground again, twice a click | every pipe | only a pipe that changed |
| The pipe map's mesh | a colour conversion three times a stretch, sines and cosines for every joint | each colour once, the circles from a table |
| The command's own checks on a 500-hydrant network | about 1 ms | 0.2 ms |

## Still open

- On the large resort the frames still over 20 ms (by 1 to 10 ms) fall after the click, as the new trail snow layout
  and its tiles land. The step log names no one step for them: the extra time sits in a different step each time,
  which points at the garbage collector (a gun whose snow lands off its trail changes the layout, and a layout is
  built whole, 1.7 million cells of new arrays, each time). Not confirmed. Building only the squares round the gun
  would remove both the work and the garbage.
- A gun's settle time is the trail snow layout, not the pipes (finding BB108). A hydrant click has everything landed
  in 15 ms, the network compiled and solved again included. A gun click takes about 0.6 s (0.9 s on the large resort)
  because the squares its snow lands on change the trail snow layout, and the layout is built whole on its own
  thread, hashed, sent to the simulation and taken over by the screen's atlas: one for each of the 50 guns, 1.2
  million cells each time, for about 25 new squares. No frame is longer for it; the player sees the gun's trail snow
  squares appear that much after the click. The split of the time between those steps isn't measured.
- The owner has agreed the numbers may wait for a pause in the clicking (about 0.3 s); that isn't built, since a wait
  wouldn't shorten a single click's frame.
- BB107: on the large resort about 7 ms of every frame, clicking or not, goes to hover checks and the map's names.
