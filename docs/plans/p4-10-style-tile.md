# Phase 4 task 10: style tile, a winter week

The last look gate before the tester build (task 19): one real week of the season's own weather on the test mountain
(the bundled demo, with the drawn resort), with its conditions on the trails, a lake freezing, the painted whale and
a crowd, shown the same way every morning. The owner decides whether this week is what testers should see, and what
has to change first. Decisions WW1–WW5 are in [phase0-decisions.md](phase0-decisions.md); findings, record only, are
in [p4-10-findings.md](p4-10-findings.md). Plan row 10 of [phase3-13-phase4-plan.md](phase3-13-phase4-plan.md).

## How the week is played

- **The game's own season.** No forcing command and no format change: the weather follows from the season seed, its
  rows and the face hour. `-weekscan <folder>` replays the game's season on a scratch world (about 2 s) and writes
  one row a face day (events, each band's high and low, new snow, gusts, cloud, each lake's ice). It reads the seed
  only once the design is in, since a design with another resort seed draws the season's seed again as it folds in
  (SI-15; finding WF1).
- **One run per pass.** `-winterweek <script> <folder>` (App only) skips to the eve with `-simto`, then plays the
  script: `at <face day> <HH:MM>` runs the clock at speed 4 to that hour and pauses; `crowd`, `caption`, `view`,
  `shot` and `cut` place the camera, top up the crowd and take the pictures in the same run, so nothing is saved and
  reopened between (BB29). `shot … near=groomed|moguls|trail` aims at the trail snow within 400 m that shows it best,
  as drawn at that moment. Every stop and picture logs its numbers: the hour's weather, the trail summary, the trail
  snow under a 32 × 18 screen grid, the lake under the camera.
- **Scripts.** [winter-week.txt](../../tools/style-tile/winter-week.txt) (face days 33–41, Jan 4–27) and
  [winter-week-lake.txt](../../tools/style-tile/winter-week-lake.txt) (face days 21–26, Dec 1–15).
- **Runs.** `-drawnresort -groomers 6 -groomnever "Easy Street,Hidden Bowl" -simopen`, 3,000 skiers by day and a few
  hundred at night and in the storm (WW2), the whale painted at 26 ft (`-paintwhale 26`; no guns: 4.16 wires them).
- **Demos.** `demo.bat` 178 opens the eve hands-on; 179 runs the scan, the pictures, the lake and the movie into
  `test-results\p4-10`.

## The week

The game's own hourly weather at mid-mountain (7,965 ft), as the scan and the hourly run both give it.

| Face day | Date | Weather | Trails |
| --- | --- | --- | --- |
| 33 | Jan 4 | Clear and mild (31 °F high) | 13,416 of 18,321 squares powder at 16:00 |
| 34 | Jan 7 | A dusting before dawn, then clear and cold (4 °F at 09:30) | Powder; the night's grooming |
| 35 | Jan 10 | Light snow to noon | 4,534 squares groomed at 09:30 |
| 36 | Jan 13 | Snow showers (1.7 in an hour at 09:30) | Grooming buried by noon |
| 37 | Jan 16 | The storm: about 18 in, then −14 °F overnight | All powder |
| 38 | Jan 18 | Clear and cold after the storm | 18,095 powder, 50 in on the trails |
| 39 | Jan 21 | Wind (gusts 15 mph) and light snow | All powder |
| 40 | Jan 24 | Clear morning, then the thaw: 39 °F at 14:00 | Powder from 12,201 to 3,779 squares by 14:30 |
| 41 | Jan 27 | Refrozen (11 °F at 09:00) | 213 squares powder; refrozen granular |

The valley lake (28 acres, 2.9 km south): open water on Dec 1, 1.3 in of ice on Dec 3 after a cold snap, 9.2 in on
Dec 9, snow on the ice from the storms of Dec 12–15.

## The pictures (round 3, sent to the owner)

Five sheets in `test-results\p4-10\review`, each caption a number the game logged at the picture: the week from
1.5 km every morning, the same week with the Snow conditions layer, six close-ups, the lake, and what doesn't show
yet. Three render rounds: round 1 aimed close shots off the trails; round 2 found the scan's wrong seed (WF1) and the
cloud deck (WF2); round 3 added the 1.5 km strip, `near=` aim and the lake's real days.

## Look ledger

Every Phase 4 look item, its approval and what this week shows of it.

| Item | Task | Approved | In this week |
| --- | --- | --- | --- |
| Weather on screen: snowfall, cloud, light | 4.06 | Yes | Storm and showers read well close up; from 3.4 km the cloud deck hides the resort on most mornings (WF2) |
| Snow conditions layer | 4.07 | Yes | Reads through the cloud; powder, groomed and refrozen all show |
| Snow types on the ground (powder, wet, refrozen) | 4.07, 4.08 | Yes | Wet and refrozen look alike (WF8) |
| Snow edges and tree wells | 4.08 C-a, C-b | Yes | Shown in every close-up |
| Moguls | 4.08 B2a | Yes | Only at a low angle on refrozen snow (WF5) |
| Ski tracks | 4.08 B2b | Shelved | Not used |
| Wind lips and cornices | 4.08 C-c | Shelved | Not used |
| Sparkle | 4.08 | Accepted for now | Not judged here |
| Lakes freezing | 4.09 | Yes | Open water and thick ice read; first ice looks like open water (WF9) |
| Guests and skier figures | 4.12, 4.13, 4.22 | Yes | 3,000 by day; figures near the camera |
| Grooming | 4.25 | Yes | Groomed lanes show in the conditions layer; corduroy doesn't show (WF4); no groomer at night (WF6). 4.16 changes grooming (not on main yet): these pictures are before it |
| Snow guns and plumes | 4.15, 4.16 | 4.16 open | Not in this week; the whale is painted |

## Movie

`test-results\p4-10\movie\week.mp4`: 68.8 s at 15 fps from 1,019 frames, 1920 × 1080, High. One run with the world
running from the eve (Jan 4) to the refrozen afternoon (Jan 27). The fixed view is the resort from 1.5 km
under the cloud deck. Frames are 8 face minutes apart by day and 40 at night. Two close cuts: the lift line on
Jan 7 and the storm at the base lift on Jan 16. A caption line gives the date, the hour and the day's weather. The
captions lag overnight (WF12).

## Benchmark

2026-12-04, the release game at 1920 × 1080, today's main (bcd9adf1). This branch adds only App flags, which are off in
the benchmark. Compared with `tools/perf/compare.mjs` against the 2026-11-17 pins:

| Run | Total frame p50, pin → today | Views past 10% and 0.5 ms | Garbage |
| --- | --- | --- | --- |
| High | 4.80 → 5.58 ms (+16%) | corbet +13%, cliffs +11% | +0.2 MB, 1 collection |
| Medium | 3.48 → 4.19 ms (+21%) | 5 views, +10–24% | +14.3 MB |
| High, drawn resort, 3,000 skiers | 5.69 → 7.79 ms (+37%) | 10 views, +14–36% | +15.8 MB |
| Medium, drawn resort, 3,000 skiers | — | 12 views, +10–30% | fails |
| High, the same in the big storm | — | 12 views, +12–37% | fails |
| Medium, the same in the big storm | — | 12 views, +15–32% | fails |

Main alone misses the pins: the snow-look work since 2026-11-17 (moguls, snow edges, tree wells) each added cost. The
worst p95 is 11.1 ms, inside the 20 ms budget.

**Re-pinned (owner, 2026-12-06, WW1, "for now").** These six runs are the new baselines in `docs/perf`
(history in [docs/perf/README.md](../perf/README.md)). Two things stay open: every run still fails the garbage check
against its own budget (finding WF11), and the pins come from one run each on a tree with this task's uncommitted
switches, with no confirming run. The game audit (task 4.36, on hold after its step 0) measured where the cost goes:
mogul code 0.57 ms, snow edges 0.38 ms, sparkle 0.28 ms, ambient occlusion 0.19 ms and tree wells 0.11 ms of GPU
time a frame at High with the drawn resort.

## The gate

**The owner approved the look on 2026-12-06**, from the round 3 pictures and the movie, with no hands-on demo. The
approval is of the week as the game draws it today. The findings stay as recorded and open: nothing in
[p4-10-findings.md](p4-10-findings.md) is fixed by this task except WF1, the snow-on-ice lake picture (WF10) is not
redone, and the T3 touches (WW4) are not yet picked.
