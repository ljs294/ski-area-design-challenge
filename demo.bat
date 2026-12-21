@echo off
rem Hands-on demo launcher. Double-click it, or run it from a terminal.
rem Each phase adds its demos here; the Unity game gets a "Play" entry once it builds.
setlocal EnableExtensions
rem The tools print UTF-8 (arrows, degree signs); switch the console only while they run, because
rem set /p misreads input under code page 65001.
for /f "tokens=2 delims=:." %%c in ('chcp ^<nul') do set "OLDCP=%%c"
set "OLDCP=%OLDCP: =%"
set "EMPTY=0"
title Ski Area Design Challenge - demos
set "SPIKE=%~dp0tools\data-spike"
set "OUT=%SPIKE%\results\local"
set "PACKAGES=%LOCALAPPDATA%\SkiAreaDesignChallenge\Resorts"
rem Task 4.07 PR A2: a new game starts on bare October ground; -snowseed starts it with the old mid-winter snowpack, so
rem the hands-on demos look as they did (demo 111 starts bare; a save keeps its own snow either way).
set "GAME=%~dp0Builds\Windows\SkiAreaDesignChallenge.exe"
set "GAMEDEV=%~dp0Builds\WindowsDev\SkiAreaDesignChallenge.exe"
set "BENCH=%~dp0test-results\benchmark"
rem Benchmarks and captures run in a 1920x1080 window for that run only (-benchres); never pass -screen-*,
rem which Unity saves as the player's window mode.
set "SCREEN=-benchres 1920x1080"
rem Benchmarks take the GPU alone (measure lane); screenshot and UI captures share it (render lane, 2 at once).
rem tools\gpu\gpu.ps1 waits for a free slot, so these never collide with a thread's run; Ctrl+C cancels the wait.
set "GPURUN=powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\gpu\gpu.ps1" run -Name owner"
set "MEASURE=%GPURUN% -Lane measure --"
set "RENDER=%GPURUN% -Lane render --"
set "LIFTLAB=%~dp0Builds\LiftLab\LiftLab.exe"
set "PICKER=%~dp0Builds\PickerLab\PickerLab.exe"
set "PICKED=%LOCALAPPDATA%\SkiAreaDesignChallenge\picked-site.args"
set "SCRATCH=%LOCALAPPDATA%\SkiAreaDesignChallenge-scratch"
set "FORMATS=%LOCALAPPDATA%\SkiAreaDesignChallenge-formats"
set "LIBDEMO=%LOCALAPPDATA%\SkiAreaDesignChallenge-library"
set "FIRSTRUN=%LOCALAPPDATA%\SkiAreaDesignChallenge-firstrun"
set "UNITY=C:\Program Files\Unity\Hub\Editor\6000.3.25f1\Editor\Unity.exe"
rem Task P2-10: the company is Alpine Labs; Unity keeps the player's prefs and Player.log under it.
set "PLAYERLOG=%USERPROFILE%\AppData\LocalLow\Alpine Labs\Ski Area Design Challenge\Player.log"

where dotnet >nul 2>nul
if errorlevel 1 (
  echo The .NET SDK is not installed. Get the free .NET 10 SDK from https://dotnet.microsoft.com/download
  pause
  exit /b 1
)

:menu
cls
echo =====================================================echo   Ski Area Design Challenge - demos
echo ============================================================
echo.
echo   Phase 1, task 01: terrain data spike
echo     1  Offline tests (no internet, about 10 seconds)
echo     2  Jackson Hole, 2 km (test terrain, about 1 minute)
echo     3  Jackson Hole, 5 km (demo mountain, about 2 minutes)
echo     4  Crystal Mountain, 5 km (fallback terrain, about 2 minutes)
echo     5  Any site: enter a name, latitude, longitude and size
echo     6  Count the S1M 1 m lidar tiles available today
echo     7  Open the results folder
echo.
echo   Phase 1, task 02: code modules
echo     8  Engine-free tests in plain .NET (no Unity, a few seconds)
echo     9  Repository checks, including the banned-API guard
echo     10 Unity tests, EditMode and PlayMode (close the Unity editor first; a few minutes; PlayMode waits for the GPU alone)
echo.
echo   Phase 1, tasks 04-05: download a mountain into your library
echo     11 Jackson Hole, 2 km (S1M lidar; about 10 seconds the first time)
echo     12 Jackson Hole, 5 km (the demo mountain; about a minute)
echo     13 Crystal Mountain, 2 km (fallback terrain from 3DEP; about 20 seconds)
echo     14 Any site: enter a name, latitude, longitude and size
echo     15 Open your library folder
echo     16 List your mountains (names, both quality scores, disk use)
echo        Tip: press Ctrl+C during a download, then choose it again - it resumes.
echo.
echo   Phase 1, task 06: the mountain in Unity
echo     17 Fly over your mountain in the game (builds the game the first time: about 2 minutes)
echo     18 Rebuild the game (after pulling new code; close the Unity editor first)
echo        Tip: re-run 12 once to add OpenStreetMap water and roads to an older Jackson Hole download.
echo     19 Rebuild the trees from tools\assets\trees and import them (Blender 5.2; close the Unity editor), then 18
echo.
echo   Phase 1, tree realism review
echo     20 Tree lineup: every species at every LOD, trunks, and a stand from 300 m to 3 km (screenshots, about 15 seconds)
echo     21 Benchmark at High: the fixed camera path over Jackson Hole, frame and GPU times per leg, screenshots (about 4 minutes; needs 12)
echo.
echo   Lift assets: Sessellift FGQ-4 chairlift and SLE snow guns
echo     22 Rebuild the lifts, chairs and snow guns in Blender, import them into Unity and build the Lift Lab (about 4 minutes)
echo     23 Open the Lift Lab: terminals, chair, towers (6), snow guns (7, 8), Monta (9), chairs (0), six-pack (X),
echo        fixed-grip terminals (M) and their heads (V), LODs, snow, benchmark (B)
echo.
echo   Phase 1, task 09: forest at scale
echo     24 Crystal Mountain, 5 km: download it into your library (Cascades species; about 3 minutes)
echo     25 Fly over Crystal Mountain in the game (needs 24)
echo     26 Benchmark on Crystal Mountain: a path through its own views, GPU times, draw calls (about 3 minutes; needs 24)
echo     27 Forest report for every mountain you have: trees, species, treeline (a few seconds each)
echo     28 Species survey: tree species at every US ski area, then the model priority report (about 3 hours; resumes)
echo.
echo   Phase 1, task 09 phase 2: New England tree species
echo     29 Sugarloaf, Maine, 5 km: download it into your library (spruce-fir, krummholz, northern hardwoods; about 3 minutes)
echo     30 Fly over Sugarloaf in the game (needs 29)
echo     31 Benchmark on Sugarloaf: a path through its own views, GPU times, draw calls (about 3 minutes; needs 29)
echo.
echo   Game UI design (mockups, not the game yet)
echo     32 Open the HUD layout mockup in your browser: status bar, Toolbox, Analysis, menu and Settings
echo.
echo   Forest structure (NE8)
echo     33 Stand in a Sugarloaf spruce-fir stand: understory and clumps (needs 29)
echo     34 Add roads to mountains downloaded before roads (one-time map refresh; needs the internet)
echo.
echo   Phase 1, task 13: site picker
echo     35 Pick a site on the map, then download it into your library (builds the Picker Lab the first time)
echo     36 The picker with no network: the offline panel
echo     37 Rebuild the Picker Lab (after pulling new code; close the Unity editor first)
echo.
echo   Phase 1, task 14: title, download, quality card and library (a scratch library, not yours)
echo     38 Play from the title: New Area, download with progress, quality card, Load Area, Manage Areas
echo     39 The same scratch library with the network off: Load Area, then open an area
echo     40 Empty the scratch library
echo        Tip: in 38, close the game mid-download, start 38 again, then Manage Areas - Resume.
echo.
echo   Phase 1, task 15: benchmark and budgets (needs 12; close the Unity editor first)
echo     41 Full benchmark: High and Medium against their budgets, garbage and memory, compared with the baseline (about 25 minutes)
echo     42 Benchmark one quality preset: Low, Medium, High or Ultra (about 4 minutes)
echo     43 Rebuild the Development game (exact garbage and memory counters for 41)
echo.
echo   Phase 2, task 08: formats frozen (a scratch library, not yours)
echo     44 Phase 1 files open as before, beside an area from a newer game: greyed in Load Area, deletable in Manage Areas
echo     45 A library folder from a newer game: Load Area lists nothing and says why
echo     46 Format tests: the Phase 1 fixtures, newer files refused, migrations (a few seconds)
echo.
echo   Phase 2, task 01: UI foundation (needs a downloaded area; close the Unity editor first)
echo     47 Capture every screen at 1920x1080, 2560x1080, 3440x1440 and 5120x1440, dark and light, 50-150%% (about 15 minutes)
echo        Then try it by hand: Settings - Theme (Dark, Light, Auto) and Interface scale; Tab, the arrows, Enter and Esc on every screen.
echo.
echo   Phase 2, task 02: the HUD (needs a downloaded area; close the Unity editor first)
echo     48 The HUD next to the mockup: every HUD state captured and measured against ui-layout.html (about 10 minutes)
echo        Then play it: Space and 1-4 run the sun, T Toolbox, Tab Analysis, the top-right buttons; Esc steps back.
echo.
echo   Phase 2, task 04: library and cache housekeeping (a scratch library, not yours)
echo     49 Manage Areas: Rename (F2), disk use per area and in total, sort, Free space for an older version's cache, Delete
echo.
echo   Fix: the window mode
echo     50 Reset the game's saved window mode to borderless full screen (once, if earlier benchmarks left it windowed)
echo.
echo   Phase 2, task 09: forest look (needs Jackson Hole 5 km, 12; close the Unity editor first)
echo     51 Far trees from straight overhead (LOD0, LOD2, impostors), fir undersides and winter leaves captured, then the game
echo        opens looking down on the forest: Shift+1 turns the snow off to see the forest floor, the wheel zooms out to the ring.
echo.
echo   Phase 2, task 03: the title over the built-in demo (needs 12 once, for the build; close the Unity editor first)
echo     52 A fresh install, offline: no library, the title over Jackson Hole drifting in the afternoon sun, then Open the demo
echo.
echo   Phase 2, task 05: settings (needs a downloaded area; close the Unity editor first)
echo     53 Capture every Settings page at 1920x1080, 2560x1080 and 3440x1440, dark and light, 50-150%% (about 5 minutes)
echo        Then play it: Settings from the title or the in-game menu. Graphics changes show at once; Display asks to keep
echo        a new mode or resolution; Controls - click a key, press the new one; Data - Offline mode, Free space.
echo.
echo   Phase 2, task 06: background downloads, dialogs and offline (needs the network; close the Unity editor first)
echo     54 Kill the game mid-download and start it again: the download resumes by itself from the stage it reached
echo        Then play it with 38: start a download, Minimise, open an area - the pill is in the HUD bar; pull the
echo        network cable - it waits and goes on by itself; Settings - Data - Offline mode on, then New Area.
echo.
echo   Phase 2, task 07: photo mode and credits (needs a downloaded area; close the Unity editor first)
echo     55 Capture the photo bar (Off, Natural, Miniature, golden hour, Postcard 2x) and Credits in both themes, time five
echo        2x saves for the hitch check, then play it: P opens photo mode; Space saves to Pictures; the menu has Credits.
echo.
echo   Phase 2, task 03.1: the loading screen and the brand (needs 12 once, for the build; close the Unity editor first)
echo     56 A fresh install with loading details on: the Twin Peaks logos on the loading box, the stage list ticking off,
echo        then the title's name plate (the game's logo, Alpine Labs below). Details stays on next launch until you hide it.
echo     57 Re-capture the loading screen's picture of the title view (7680x2160) after the title's look changes
echo.
echo   Phase 2, task 10: build and release (close the Unity editor first; needs the Jackson Hole 5 km from 12)
echo     58 Build the release zip (checks, EditMode tests, build, smoke test, zip; about 15 minutes), then start the
echo        unzipped game with a forced error: the version is bottom left, "A log was saved" opens the Logs folder.
echo.
echo   Phase 2 and 3, task 12: tester build (the newest zip from 58, or D:\skiAreaDesignChallenge\releases)
echo     59 Tester kit: unzip the release and play it as a first-time player (an empty library, your settings kept),
echo        with the tester sheet open; when the game closes, the Logs, Player.log and Pictures folders open to collect.
echo.
echo   Phase 3, task 01: carry-over polish (rebuilds the game if needed; on the desktop, not over remote desktop)
echo     60 The display check (Windowed, Keep, a resolution left to go back after 15 s, Borderless, Go back, Fullscreen;
echo        about a minute, the screen changes), then the game to try by hand: the title's signs, the elevation readout
echo        off the terrain in both units (U), photo mode's Tab and Esc, the title drift and the far trees.
echo.
echo   Phase 3, task 03: the design document, commands and undo (no Unity needed)
echo     61 Run the design document tests, then print a walkthrough: a lift and a trail, split, join, undo, redo,
echo        a stale and a bad command rejected, the derived network and the document bytes.
echo.
echo   Phase 3, task 04: the save file (rebuilds the game if needed; a scratch library, the network off)
echo     62 The save tests, then the game: F1 Add sample design, Ctrl+S names a save, Exit asks to save, Continue
echo        reopens it, Load Area lists the saves; then a second run kills the game mid-save to show the last good save.
echo   Phase 3, task 06: the Toolbox and placement (rebuilds the game, about 2 minutes; close the Unity editor first)
echo     64 The game with the Toolbox's New lift and New trail: T, N on Lifts or Trails, click the mountain, the
echo        tool window's steps and review, Break ground, Ctrl+Z / Ctrl+Y, and every key in Settings ^> Controls.
echo.
echo   Phase 3, task 05: terrain edits (rebuilds the game if needed; on the desktop, not over remote desktop)
echo     63 The game with the test edit keys: point at a slope, F6 previews a 300 m (1,000 ft) bench down the fall line
echo        in yellow, F7 breaks ground (graded, trees cleared, snow fills in), F8 cancels; Ctrl+Z / Ctrl+Y undo, redo.
echo     63b The edit timing run: 50 benches at High (preview, commit, undo p95 against 100 / 250 ms), then the
echo        Development game for idle garbage; prints both reports.
echo.
echo   Phase 3, task 07: the style tile, one trail and one lift (rebuilds the game if needed; on the desktop)
echo     65 The game with the style tile: a graded, groomed trail and a Sessellift FGQ-4 on Jackson Hole, built by command;
echo        Space runs the clock (the chairs move), Shift+1 snow off, R/F tilt, C free-fly.
echo     65s The same in summer: the snow off, a mid-July sun, a mown bench and earth faces.
echo     65c The style tile's captures: the benchmark and close views, summer and winter, day and night (render lane).
echo     65b The benchmark with the style tile shown (High and Medium), compared with the baselines (measure lane).
echo.
echo   Phase 3, task 08: trails (rebuilds the game, about 2 minutes; close the Unity editor first; on the desktop)
echo     67 The game with the trail tools: T, Trails tab. New (N): paint, Shift-drag erases, [ ] brush; Enter; click
echo        the head and the tail; Natural or Graded (yellow contours, red too steep, the profile strip); Break ground.
echo        Edit (M) and Remove (X): click a trail. Shift+4 the Trails layer; Tab, Trails: the list, its filters and cards.
echo     67b The trail timing run: 1,000 ft and 1 km trails at 10 spots (preview, commit, edit, undo against 100 / 250 ms).
echo     67c The trail captures on Jackson Hole 2 km: a sidehill and a ridge, each step of the tool, and the paint check (render lane).
echo   Phase 3, task 09: lifts (rebuilds the game; on the desktop)
echo     68 Lifts in the game: New (type menu, terminals, towers by hand), hover glow and map lines, Edit and Remove
echo.
echo   Lift models 2: the Sessellift D6 six-pack (rebuilds the Lift Lab, a few minutes; close the Unity editor first)
echo     69 The Lift Lab's six-pack: the D6 terminals, its six-seat chair and its six tower heads on full towers.
echo        X six-pack, L LOD, N snow, C colour, T turntable, mouse/WASD camera, H help, Esc quit.
echo     69f Drive at either end: every fixed-grip terminal (Sessellift quad, triple, double; Monta 4, 3, 2; Stern) in the Lift
echo        Lab, a model to a row. V steps every terminal through its heads: its own, bottom, top with 4, 6 and 8 sheaves
echo        (a terminal without that head keeps its own); the overlay names the shown head and its triangles.
echo     69q The Sessellift D4 detachable quad in the Lift Lab: bottom terminal with its first tower, top terminal,
echo        the quad chair on the detachable grip and its five tower heads on full towers. J back to this view.
echo     69t The Monta T-bar in the Lift Lab: bottom drive and operator hut, the three heads on leaning towers,
echo        the top station, T bars on both ropes and a J bar beside the drive. U back to this view.
echo     69s The Sessellift Stern in the Lift Lab: its quad, triple and double, return and drive facing up the
echo        line with a chair between each pair (bottom drive only). V steps the returns' top rows. K back to this view.
echo     69c The Glidepath magic carpets in the Lift Lab: the uncovered single with side rails, the covered single
echo        with an exit bay and the covered double, on their snow approaches. I accent (the gallery glass's tint),
echo        C colour, N snow, L LOD. Y back to this view.
echo.
echo   Phase 3, task 10: the ski network (rebuilds the game, about 2 minutes; close the Unity editor first)
echo     70 The Network view on the style tile and a second lift: Tab, then Network (or click the bar's lift or trail count).
echo        Click a stretch of trail, a lift or a node to light what you can ski to from it; hover lights a stretch; Esc clears.
echo     70c The Network view captures, dark and light (render lane), into test-results\p3-10-network.
echo     70k Your own areas: this build at the title; Continue or Load Area (Kearsarge Mountain), then Tab, Network.
echo     70s Trails made of sections: your own areas; Toolbox ^> Trails ^> Edit, click a trail, Edit sections. Left-click
echo        adds sections through a junction, right-click takes one out, Cut adds a node; Ctrl+Z, Enter Done, Esc asks.
echo     70sc The Edit sections captures on a copy of Kearsarge (render lane), into test-results\p3-10-sections.
echo     70sf The sections findings 1-6 fixes captured on a copy of Kearsarge, into test-results\p3-10-findings-fixes.
echo     70sv Finding 7 (save v8): a v7 Kearsarge copy opened (its one-time regrade), Edit trail and Repaint, into test-results\p3-10-shape.
echo.
echo   Phase 3, task 14: problem reports and Send feedback (rebuilds the game, about 2 minutes; close the Unity editor first)
echo     71 The game with a forced error: "A log was saved" shows with Send logs. Try it, the menu's Send feedback and
echo        Settings ^> Data ^> Logs ^> Send logs: Problem or Suggestion, untick parts, Save and open GitHub (a zip in
echo        %%LOCALAPPDATA%%\SkiAreaDesignChallenge\Reports, Explorer, a pre-filled issue; don't submit it).
echo     71o Open a problem report: the newest one, a zip or a GitHub issue number; its area, save and settings in a
echo        scratch library (your own settings stay as they are).
echo     71c The Send feedback captures, both themes, 50-150%% (render lane), into test-results\report-captures.
echo.
echo   Phase 3, task 11: benchmark with a drawn resort (rebuilds the game, about 2 minutes; close the Unity editor first)
echo     72 The game with the drawn resort on Jackson Hole 5 km: six lifts and twenty trails, built by command as you open it
echo        (about 10 seconds after the mountain). Fly round; Tab, Network shows them joined. Nothing is saved.
echo     72b The frame benchmark with the drawn resort, High and Medium, and the same path over the bare mountain (measure
echo        lane, about 20 minutes), then compare.mjs against docs\perf, into test-results\p3-11.
echo     72c The edit timing with the drawn resort loaded: new trails, grading a run, removing one, a new lift (measure lane).
echo.
echo   Phase 3, task 15: the terrain brush (rebuilds the game, about 2 minutes; close the Unity editor first)
echo     73 The game: Toolbox ^> Terrain (B Raise/Lower, L Flatten, O Smooth, G Slope). Left paints, right lowers or takes
echo        the target, [ ] diameter, , . strength, PgUp/PgDn target. What you paint is the edit: Confirm (Enter) puts
echo        the session in, Revert puts it back, Ctrl+Z undoes one press; Esc with ground not confirmed asks Confirm /
echo        Revert / Keep painting. Contours come on while a brush is armed; zoom in and they go down to 10 ft. Try it
echo        beside a lift's terminal and under its line: the brush stops at the pad, the chairs' clearance and a tower's
echo        limits. The pane's cut and fill count up while you drag. BR22: paint through trees and they sink, rise and come
echo        out as the ground moves; untick Clear trees and they ride the new ground instead. Paint under a lift and its
echo        towers grow or shorten as you go; Confirm then changes nothing, and Revert or Ctrl+Z brings it all back.
echo     73b The brush bench: live ground with a 60 ft and a 400 ft brush, and the confirm (measure lane).
echo     73m The brush tour on Jackson Hole 2 km: a quad, then each brush beside and under it, with screenshots and a movie
echo        (render lane; the movie is encoded after), into test-results\p3-15\tour.
echo     73c Close-up contours at 3,500 m, 800 m and 150 m (render lane), into test-results\p3-15\contours.
echo.
echo   Brush speed (perf/brush-drag, round 4 perf/brush-smooth; rebuilds the game and the Development game, close the Unity editor first)
echo     75 The brush drag timing: a 60 ft and a 400 ft drag, each frame in its parts (dabs, preview, upload, bill,
echo        GC), the frames after letting go, Revert and Confirm (after a pause and on the let-go, with its parts:
echo        fold, queue, apply); Jackson Hole, a second spot (-brushat -500,700), -force-gfx-mt, and the Development
echo        game for exact garbage (measure lane), into test-results\brush-perf. PASS = the 400 ft drag at 12 ms p95
echo        with no frame over a 60 Hz refresh (16.7 ms), and none after letting go, Confirm or Revert (round 4,
echo        owner: a brush like Cities Skylines 2's); the garbage figures print beside it.
echo        Round 6 adds three presses confirmed on the last let-go (each fold seeded with the one before).
echo.
echo   Phase 3, bug bash (v0.3.1; rebuilds the game, close the Unity editor first; needs the network)
echo     76 A new-area download with OpenStreetMap down: Jackson Hole 2 km into an empty library, with the map
echo        features server pointed at an address that never answers. After about 30 s the step reads "map features
echo        unavailable - skipped", the download finishes, and the quality card says land cover stands in for water and roads.
echo.
echo   Phase 3, bug bash (v0.3.2; rebuilds the game, close the Unity editor first)
echo     77 The quit crash (BB7): the 40-lift benchmark at High (measure lane, about 3 minutes), then the game quits by
echo        itself. It used to crash in D3D12Core.dll here; now it prints "exit 0" and no new crash dump.
echo     78 Get water and roads later (BB6; needs the network; run 76 first): the game opens on 76's library, where
echo        Jackson Hole has no water and roads. Manage Areas shows "No water and roads" and a Get water and roads
echo        button; it runs on the row, then the toast says it's done. Open the area: lakes and roads are back.
echo.
echo   Lift overhaul B2: drive at either end and the Sessellift Stern (rebuilds the game; close the Unity editor first)
echo     79 New lift and Edit lift with the Drive row (Top / Bottom) on every fixed grip, the top's 4, 6 or 8-sheave row
echo        picked from the summit, and the Sessellift Stern Q-4, T-3 and D-2 in the Model menu (bottom drive only).
echo.
echo   Lift costs (2025 dollars from Vermont Act 250 filings; rebuilds the game, close the Unity editor first)
echo     80 The cost tests and the price table (each family, three typical lines), then the game: draw a lift and
echo        watch the Cost row in New lift change as you move the top terminal; Edit lift shows it too.
echo.
echo   Surface lifts: the Monta T-bar and J-bar in the game (rebuilds the game; close the Unity editor first)
echo     81 The tow tests, then the game: New lift, Surface lift, T-bar or J-bar; low towers leaning over the track,
echo        bars every 15 m, the rope kept 17-33 ft over the track, and no trail path across the line.
echo     82 The carpet tests, then the game: New lift, Surface lift, Carpet; single or double, open or covered, the
echo        bed of 2 m modules with the belt 18 in over the ground, filled under, never cut; Edit lift.
echo.
echo   Phase 4 task 01: site works in the cost (rebuilds the game; close the Unity editor first)
echo     83 The cost and site-works tests and the price table (surface lifts, grading and clearing rates), then the
echo        game: Grading and Clearing in every lift's Cost row, T-bars and carpets priced, a Cost row for trails, and
echo        the Guests Analysis tab's own tooltip.
echo   4.01 small fixes (rebuilds the game; close the Unity editor first)
echo     84 The T-bar and J-bar ends match their models (tests), the GPU queue's -Priority ticket (tests), the
echo        timing tests that took a median under load, then the game: a T-bar reads TW-01 v2 OK.
echo   4.01 grader (rebuilds the game; close the Unity editor first)
echo     85 The fold tests (a run sharing a tile but no block isn't graded again), then the drawn resort's edit
echo        bench in the GPU's measure lane (about 15 min), then the game: grade a run and watch the preview.
echo   4.01 trail window (rebuilds the game; close the Unity editor first)
echo     86 The trail look's tests (the pages match the old rule, a run 2.9 km long), then the drawn resort's count of
echo        built trails drawn, then the game: a trail painted far out, past the old 2048 m window, looks like the rest.
echo   4.01 D3D11 (rebuilds the game; close the Unity editor first)
echo     87 The game on Direct3D 11: ten style-tile screenshot runs that each quit by themselves (the D3D12 quit crash
echo        was about 2 in 15), then the game to play and quit as usual.
echo   4.21 trail rating v2 (rebuilds the game; close the Unity editor first)
echo     88 The rating and posting tests, then the game with the dev switch -truerating: post a trail before you
echo        build it, a cliff band rates it, Edit trail and Edit sections keep or change the sign, older saves keep colour.
echo   4.03 simulation core, PR A (rebuilds the game; close the Unity editor first)
echo     89 The simulation tests and the golden season in the player, then the game: the clock runs from October 1,
echo        Open / Closed, Day 1, chairs in the resort's hours, the day report at closing, skips, 1x-8x.
echo   4.03 simulation core, PR B (rebuilds the game; close the Unity editor first)
echo     90 The save and snow tests, then the game: a save keeps the clock (day, time, seed, chairs) and opens where it
echo        left off; the snow comes from the simulation, an edit's snow too.
echo   4.11 lift operations, PR A (rebuilds the game; close the Unity editor first)
echo     91 The lift operations tests, then the game: lines, waits ("300 in line - 7:30"), Status words for lifts and
echo        trails, Peak days only, last chair and the stop, wind holds (F1 gust), the day report's rides.
echo   4.11 lift operations, PR B (rebuilds the game; close the Unity editor first)
echo     92 The save and plate tests, then the game: ride a lift from its card (every type), lift plates (save v13),
echo        the card's Wind hold, Today, Runs and Hours.
echo   4.12 guests v1 (rebuilds the game; close the Unity editor first)
echo     96 The guest tests and the scale run, then the game: a crowd arrives through the morning, queues, rides, skis
echo        and goes home; Popularity fills in; F1 shows the demand stack, the reputations and one skier's day.
echo   4.05 weather engine v0.1 (no Unity, no game build)
echo     93 Weather report (4.05 weather engine v0.1, no Unity): all seven sites' fidelity checks against the
echo        record's own noise, the hold-out on unseen winters, and the shared-bias table, one line per check;
echo        then (PR A3) the SNOTEL pillow check: each western pillow's own snowfall, Oct 1 to Apr 1, by phase;
echo        then (PR C) the forecast report: its skill at every site at the week lean 0.85 (and 0.65 before), the named
echo        events a winter, and the crowd's weather mornings, as charts in your browser.
echo     97 Weather Lab (4.05, no Unity): every site's sample seasons week by week (snow, rain, base depth,
echo        temperatures), against 200 seasons and the real winters, opened in your browser; later runs show the
echo        first run as the baseline ("before"). Builds in about a minute.
echo   4.05 weather PR A2: every area gets its own weather (rebuilds the game; close the Unity editor first)
echo     95 Get weather: a scratch library with Jackson Hole 2 km from before the weather. Manage Areas reads "No weather
echo        yet"; Get weather opens the download card (fetching, then calibrating, with Cancel), then a toast; Credits
echo        lists Daymet and NASA POWER. Then the game reopens offline and the area plays as before, and the tool prints
echo        the area's weather report.
echo   4.05 weather PR B1 and B2: the weather in the game and over the map (rebuilds the game; close the Unity editor first)
echo     94 Weather in game: your own Mount Katahdin save (copied; yours is untouched) plays the typical eastern
echo        weather, every face hour, with a readout on the right: sky, base, mid and summit, each lifts top gust
echo        against the gust that holds it, and (B2) the weather of the 8 m cell under your mouse. Skip days and watch
echo        storms; exposed lifts go ON HOLD. Then Jackson Hole 2 km, then the wind-hold report with your Jackson Hole
echo        5 km and the drawn resort's six lifts on their own ground. PR C: the weather line under the clock, the
echo        evening sheet in the readout, alert and event toasts, powder mornings' crowds, "Holds likely" from the forecast.
echo   Guests Engine v0.1 (4.13 guests on screen, PR B; rebuilds the game; close the Unity editor first)
echo     98 The guest tests, then the game: every skier as a dot (green, blue, black, red) that skis the slope by its
echo        ability, lines at the lifts as wide as the chair that grow as long as they need (round trees, through
echo        gaps, never a pile), click a dot for its card (the click lands on the dot), Follow, Next, pause.
echo     99 Traffic (4.13 PR C): Shift+5 over a busy day: runs coloured by how crowded they are, lifts by how full
echo        their chairs run, a circle at each lift's bottom that grows with its line ("42 - 1:45"), Last hour or Today.
echo    100 Guest benchmark (4.13 PR C2): the frame with 3,000 skiers at High and Medium, click and pause timing,
echo        11,000 dots of headroom, and the skier-model proof (grey stand-in figures near the camera, never shipped).
echo   4.09 lakes freeze and thaw, PR A (rebuilds the game; close the Unity editor first)
echo    101 The lakes report: the lake tests, then one year of ice and snow on four test lakes (Jackson Hole and New
echo        Hampshire weather) and on every lake and pond of your Mount Katahdin map (read only), as charts.
echo   4.09 lakes on screen, PR B (rebuilds the game; close the Unity editor first)
echo    102 Each lake in its own state: a new game on a scratch copy of your Mount Katahdin map, from October 1, with
echo        the Snow depth layer on over its ponds. Watch the shallow ponds freeze first and the deep lake last.
echo   4.22 skiers in the game (rebuilds the game; close the Unity editor first)
echo     105 The guests as people: skiers and snowboarders that ski by their ability, stand in the lift lines,
echo        ride the chairs up and turn into dots far away. Open any mountain with lifts and trails.
echo     106 The crowd benchmark: the drawn resort with 3,000 guests at High and Medium, as dots and as figures
echo        (measure lane, about 35 minutes), then the Development game for garbage, against the stored baselines.
echo   4.22 skier models (Blender 5.2 only: no Unity, no game build; render lane, about 4 minutes)
echo     107 The skier and the snowboarder as pictures: the poses from three sides, both on the FGQ-4 chair, the
echo        six LODs side by side, ten random outfits, close-ups, each turn as eight frames, and a slope from 12
echo        to 120 m with every figure at the LOD the game would draw. The folder opens when they are done.
echo   4.06 weather on screen
echo     108 The weather on screen (PR A, the look): builds the game, then plays a real storm on a pinned season
echo        seed at 4x, Building, Storm, Clearing, the powder morning, with the HUD's forecast and toasts agreeing.
echo        Look for the deck over the summits, cloud shadows drifting, valley fog, snow near the camera, the light
echo        going flat in the storm, and the trees leaning with the wind. Pick a tool or a layer: the fog thins.
echo        In a gale: spindrift off the ridges and gusts over the far forest; on a bluebird morning the snow sparkles.
echo        Comparing the looks: F9 steps how the air is drawn (today's look, god rays, volumetric clouds and rays),
echo        F10 pins the next weather (bluebird, building, clearing, inversion, cold snap, storm, big storm, gale).
echo        Quit the game: the Lift Lab opens on the 500-gun field with the plumes (O steps their wind).
echo     110 The Weather tab, mockup first (WX-46 v2; opens in Edge, no game build): Tonight's gun window by
echo        height and tomorrow's lifts at risk, then Forecast (hourly at three heights, the week), Season so far
echo        and Climate. Click the three views; the menu switches Dark/Light and Metric/Imperial.
echo   4.07 hotfix: a save's clock after Load (finding B2c-5; rebuilds the game if there is none)
echo     136 Your newest save with a simulation, copied into a scratch folder (yours is only read), opened twice
echo        through the title's Continue: first as before the fix (the clock starts over, "couldn't be read"),
echo        then with it (the clock waits a few seconds for the trail network, then comes back as saved).
echo   4.23 auto updater (friends download one small exe once; every start checks for a new version)
echo     114 Install an older release: the launcher installs v0.3.1 from GitHub into a scratch folder
echo        (%%LOCALAPPDATA%%\SkiAreaDesignChallenge-updater, never your real install) and ends on its Launch
echo        screen, then shows that none of its files carries a download mark. About 400 MB from GitHub.
echo     115 Update to the newest: start this branch's game as if it were 0.3.1; it hands over to the 114
echo        launcher, which asks, installs the newest and ends on "Launch ... v0.3.2". Then a start with no
echo        update (no launcher window), offline, and the version list. Rebuilds the game; close the editor first.
echo   4.14 ponds, dams, water
echo     116 The Snowmaking tab, mockup first (opens in Edge, no game build): Pond, Dam, Lake, Edit and Remove.
echo        Pond: click the shoreline, Enter, then the pool and the dig; Dam: click a bank of Twin Creek, the far
echo        bank snaps to the same height; Lake: click Moose Lake to use it. It lists ten more states when it opens.
echo     117 Ponds and dams on the ground (PR A): the dam preview, the guardrails, water cards and names, pumped
echo        ponds; save, reopen. Your Doublehead (D) or Kearsarge (K), or the demo mountain, as a scratch copy;
echo        rebuilds the game, close the editor first.
echo     118 Water over the season (PR B): the water tests, then a report in your browser (a year of four sources on a
echo        test mountain: levels, water in and out, the ledger), then the game on a scratch copy: build a pond that
echo        starts empty and watch it fill, set a Test draw on its card, save and reopen. Rebuilds the game.
echo   4.07 snow model PR A2: the snow in the game (a few minutes without Unity, then the game, then a time-lapse)
echo     111 Part 1: the live snow's tests, then a report in your browser: a season from bare October 1 on Jackson
echo        Hole and (from your downloads, read only) Olympic Valley: depth at the base, mid and summit, the deepest
echo        cell against the mean, where the water went, depth and conditions maps on five dates, the budgets.
echo        Part 2: the game for your hands-on check. Part 3: the time-lapse, October into February on Jackson
echo        Hole (about 5 minutes), added to the report. Rebuilds the game; close the editor first.
echo        Part 4 (PR A3, the snow as its own layer): the gun whale's tests, then the game mid-winter with a 3-night
echo        gun whale: the snow lies on the ground that never moves, the skiers and the camera stand on it, lifts and
echo        trees stand in it; Shift+1 hides and shows the snow at once. Part 5: the season to February 1 without the
echo        drawing (a few minutes), then the game paused there to check the snow. Type 4 or 5 at the start to
echo        go straight to the game (no tests, report or time-lapse; it builds only if there is no game yet).
echo   4.26 bug bash BB26: each lift line is one winding ribbon (builds the game if there is none)
echo     161 The drawn resort on January 15, busy: every lift line leaves its loader in square rows, then winds
echo        back in one chair-wide ribbon, folding close to the lift and curving round trees with no jumps; rows
echo        1.8 m apart, each guest a little off their mark; guests step straight forward in their own lane.
echo   4.29 trail grass PR B: each trail's grass on the ground, and the card's Grass line
echo     156 The tests, then mid-July on a scratch copy of your Gilford save (or the drawn resort), three times:
echo        every trail mown as before, then as the simulation grows it, then short, long and brush in turn.
echo     157 The trail card pictures (each card's Grass line in the log), then the game
echo        on that save for your hands-on check. Both rebuild the game; close the editor first.
echo   4.50 buildings: the pump house, the booster, the lift huts, the unload ramps and the groomer garage (Blender only; no Unity, no game build)
echo     158 Pick a building (1 pump house, 2 booster, 3 lift huts, 4 unload ramps, 5 groomer garage), build it with its checks (budgets,
echo        footprint, sockets, lights, same mesh twice), then its Gate 1 drawings and clay views (about 30 seconds;
echo        the ramps also on each review site, in gate1\cases; the garage beside a
echo        groomer and a pickup to scale); opens the pictures.
echo     159 Pick a building, then its Gate 2 pictures in Cycles: day, close-ups, dusk with its lights on, and
echo        snow (a few minutes on the GPU; waits for a free GPU slot); opens the pictures. The ramps: the quad, triple
echo        and double, each at another maker's terminal, by day and in snow.
echo     160 The pump house and the groomer garage in the game: builds both in Blender, imports them into Unity,
echo        rebuilds the game (close the editor first), then takes five pictures on the Jackson Hole test
echo        mountain (summer and snow, by the doors; waits for a free GPU slot) and opens the game there, both
echo        standing at the garage (dev only: -buildings, never saved); the pump house is 1.9 km east.
echo     162 Every lift terminal's operator hut, and at a fixed grip's top its stop gate, pedestal and (raised 5 ft
echo        or more, now with no earth pad) the timber unload ramp: builds them in Blender, imports them, rebuilds the
echo        game (close the editor first), then three pictures on the style tile (a Sessellift and a Monta top drive
echo        raised 8 ft, the Monta's on its wide ramp, by day; the Sessellift's in snow; waits for a free GPU slot)
echo        and opens the game there. Every lift's card shows its Huts and Unload ramp lines.
echo     163 The buildings' lights at night: from dusk the lamps light the snow, ground and walls round them
echo        and their lenses bloom softly (a small dot from afar); a hut's windows and downlights while its lift
echo        runs (after closing only the door sconce). Rebuilds the game (close the editor first), then eight
echo        pictures on the style tile and the test mountain (winter dusk and night, a closed lift at night,
echo        summer night, from afar, the garage at night close and from 220 m, and by day: no glow; waits for
echo        a free GPU slot) and opens the game at winter dusk: drag photo mode's Sun slider through it.
echo     165 The base art style T3 in the game: every building and the lift chairs re-imported (cream walls,
echo        green metal roofs, honey wood ramps; one black seat pad and a taller back on the chairs) plus the
echo        booster and the ski patrol hut. Rebuilds the game (close the editor first), then four pictures (the
echo        buildings by day and in snow, the patrol hut, a fixed quad's top with its chairs; waits for a free
echo        GPU slot) and opens the game on the test mountain with the five buildings placed (-buildings, dev).
echo   4.33 the CSE Super Lynx fan gun and the Skogkatt groomer in the Lift Lab (builds the Lab; close the editor first)
echo     174 The fan gun on its carriage close up, with a row of four at 0, 10, 20 and 30 degrees and the SLE
echo        guns behind it for scale. [ and ] tilt it 5 degrees a press (Shift 1) between 0 and 30: the tilt
echo        spring follows the head. O steps the plumes' wind: the plume blows along the barrel (the
echo        propeller stands still). L steps the detail levels (the overlay counts the whole gun), Shift+8 shows
echo        the 60-gun field, Shift+7 comes back, T turntable, H help.
echo     180 The fan gun on its platform tower close up at park, in the middle of its swing, a row of four
echo        across its stop and the carriage gun for scale; the basket is on the gun's left. , and . swivel it
echo        5 degrees a press (Shift 1) inside its 150-degree stop, either way from park, [ ] tilt it 0-30: the blue water hose bends to follow, from its clip on the mast to the
echo        barrel's own hose. / sweeps it slowly through the whole stop and tilt (press again to stop).
echo        Shift+0 shows the 60-tower field, Shift+9 comes back, L LOD, O plumes, H help.
echo     190 The Skogkatt 800 W groomer close up, a plain 800 parked beside it in its travel pose and a fan
echo        gun for scale. ; and ' pick a part, [ and ] move it 5 degrees a press, Shift 1, inside its stops: the
echo        blade's lift, angle, tilt and two wings, the tiller's lift, roll and two finishers, the winch's
echo        turn and its boom; the rams follow. \ drives it on the spot: forward, reverse, turning, stop; the
echo        bars travel round the tracks and the wheels turn. / shows every part off in turn. Enter is night:
echo        the lamps and tail lamps glow and the beacons flash. L detail levels, N snow, C colour, T
echo        turntable, Shift+2 the field of 32, Shift+1 comes back, H help.
echo     191 The groomers as their machines on the mountain: the drawn resort at 8 PM on January 4 with eight
echo        free Skogkatt 800 W groomers, paused. Press play and zoom in on one: it drives its passes, turns
echo        on the spot at each end, raises its blade and tiller to drive and lowers them to work, and parks
echo        in the depot's row in the morning. From far off each is still its amber dot.
echo     192 The groomers' floodlights and strobes: the same night with the machines' lamps lighting the snow,
echo        a long pool ahead and a short one over the tiller, and amber beacons flashing (task 4.33 Gate 4)
echo   4.32 building placement: place buildings CS2-style (rebuilds the game)
echo     166 Rebuilds the game (close the editor first) and opens the test mountain in summer by the open
echo        grass. Toolbox, Infrastructure: Garage or Patrol hut rides the pointer, green or red with its
echo        price beside it; Ctrl+wheel turns it 15 degrees, Ctrl+Shift+wheel 1 degree, and the plain wheel
echo        still zooms. Page Up/Down raise or lower it a foot. Click places it on a level pad (the tool stays armed; Esc closes it, Ctrl+Z
echo        takes one back). Snowmaking, Pump house: the same feel, one click, always a level pad. New lift:
echo        the bottom terminal turns with Ctrl+wheel too. Save and reopen to see them kept.
echo   4.34 season fast-forward: skips run headless, benchmark saves, preview snow (rebuild the game with 166 or 170)
echo     170 Benchmark saves: builds the shelf of mid-season saves of the test mountain (the drawn resort,
echo        mountain open) on January 5, February 15 and March 25, with no game window, and prints each one's
echo        real time. Rebuild it whenever the simulation changes (171 also notices and rebuilds by itself).
echo     171 Opens the game on a benchmark save (refreshed first when it's out of date), or with preview snow
echo        at a date: stamped at once, a red banner, the clock stopped and no saving (dev, not simulated).
echo     172 Headless skip: any date, no window; writes a save and a short report (snow, trails, lifts, guests,
echo        real time) and prints the report. In the game, every skip now freezes the world behind a dialog.
echo        With no tool armed, click a placed building: its card shows its size, level and pad. Move
echo        picks it up at its turn and level (click where it goes); Remove takes it and its pad away.
echo     168 Rebuilds the game (close the editor first) and opens the test mountain by the open grass.
echo        Toolbox, Lifts, New: a fixed grip's bottom terminal rides the pointer with its operator hut;
echo        click, and the top follows with its mini hut, stop gate and pedestal. Page Up 5 ft or more and
echo        its unload ramp appears with the hut in the ramp's bay, just as the built lift will stand.
echo   4.29 trail grass PR A: grass grows on a trail, a skied winter kills it, mowing keeps it short (.NET only)
echo     155 The grass and save tests, then two label years on the test mountain from bare ground (a few
echo        minutes): two natural twins, the first mown every autumn; each one's grass every October 1 and April,
echo        and the first day each winter it is Covered. The mown one needs less snow and opens no later.
echo   4.27 deciduous trees: forest-grown broadleaf crowns, eastern heights and density (rebuilds the game)
echo     150 The forest tests, then your Jackson NH map in mid-July and in winter: narrower hardwood
echo        crowns in the stands, low-branched trees along trails and edges, eastern trees no taller than the lidar.
echo   4.28 ground grass: wet hollows, dry ridges and the season (rebuilds the game; close the editor first)
echo     154 The moisture and season tests, then the game four times in mid-July on your Jackson NH map (or the
echo        demo mountain), a scratch copy: the old plain grass, the new grass, early October (gold), and the
echo        moisture map (blue wet, cream dry). Close each window to open the next.
echo   4.08 snow look PR A: the trails' fine snow on screen, machine made snow, a whale by command
echo     119 The fine snow and paint tests (.NET, then Unity's EditMode; close Unity first), then the drawn resort
echo        on January 15 with a 26 ft machine made whale painted on a run, the view on it from the side. Rebuilds
echo        the game.
echo     120 The snow look tests (.NET, then Unity's EditMode; close Unity first), then the drawn resort on
echo        January 13 with six groomers: the snow's colour by family and corduroy that reads from far away.
echo        Rebuilds the game.
echo   4.08 snow look B2a: moguls the season grows (rebuilds the game; close the editor first)
echo     164 The mogul tests (.NET, then Unity's EditMode), then the drawn resort to March 14 with two runs
echo        never groomed: Easy Street a full field, Hidden Bowl a young one, the groomed runs smooth.
echo   4.08 snow look C-a: snow edges and deep snow smoothing (rebuilds the game; close the editor first)
echo     173 The snow edge tests (Unity's EditMode), then the drawn resort in late April (thin snow in patches
echo        with ragged edges, wet ground at their feet) and mid-March (rocks buried smooth), each with the
echo        edges on, then off to compare.
echo   4.08 snow look C-b: tree wells (rebuilds the game; close the editor first)
echo     176 The tree well tests (Unity's EditMode), then the drawn resort in late February (deep snow: a bowl
echo        round every tree's trunk, in a cool shade) with the wells on, then off, and mid-March (shallower).
echo   4.31 trail snow on reopen (BB29, BB37; rebuilds the game; close the editor first)
echo     177 The reopen tests (Unity's EditMode), then the February 15 benchmark save reopened with no window as
echo        a capture opens it (all its trail squares come back), then in the game: look at the groomed runs,
echo        save, close, and the save opens again with the same corduroy and moguls.
echo   4.10 style tile: a winter week on the test mountain (builds the game if there is none)
echo     178 Hands-on: the drawn resort on the eve of the week (January 4, 4 pm), mountain open, six groomers,
echo        a whale painted on a run. Press play and speed up: the big storm, the powder morning, bluebird, a
echo        cold snap, then the thaw and refreeze (face days 34 to 41). Takes about 8 minutes before it opens.
echo     179 The review set: the season scan, the week's pictures, the lake freezing, the movie (over an hour,
echo        no input needed), into test-results\p4-10.
echo   4.26 bug bash PR E: trail hover and a groomer's path (builds the game if there is none)
echo     145 The hover and map tests, then the drawn resort on January 15 with two groomers: hover trails, then
echo        Analysis, Grooming, Equipment and a groomer's card (only its path lit).
echo   4.26 bug bash PR M: no garbage per frame again (builds the Development game)
echo     149 The Development benchmark at High (about 4 minutes): 0 bytes of garbage; it was 88 bytes every frame.
echo   4.26 bug bash PR K: lift terminals clear of snow (builds the game if there is none)
echo     147 The drawn resort on February 1, deep snow: every chair and tow terminal stands on clear ground.
echo   4.26 bug bash PR H: weather tests and EditMode tests before a push
echo     146 The weather tests (steady allocation counts; the batch and snow reads back in budget, .NET and
echo        Unity), then the EditMode fixtures the pre-push hook would run for this branch
echo   4.26 bug bash PR C: tower placement and tower drags (builds the game if there is none)
echo     144 The tower test over 32 real lines (a tower before a terminal no taller than its neighbours), then the
echo        drawn resort: build a lift over a crest, and drag towers in Edit lift.
echo   4.26 bug bash PR A: no crash notice after a normal start (builds the game if there is none)
echo     142 The crash marker's tests, then two copies of the game open at once in a scratch folder: close both,
echo        and the next start asks nothing. Then one copy is ended as a crash would end it: the next start asks once.
echo   4.26 bug bash PR B: names, plates and typing (builds the game if there is none)
echo     143 The typing check: the game renames trails and lifts by itself and lists what passed. Then the drawn
echo        resort for your hands-on check: rename in New trail, Edit trail and the cards, a blank #, Ctrl + wheel brushes.
echo   4.07 snow model B2: the trail card's snow and its Open/Closed/Auto switch (builds the game if there is none)
echo     140 The new tests, then the drawn resort on Jackson Hole to December 15 in a scratch folder (a few minutes,
echo        your saves aren't touched), then pictures of Analysis, Trails and three trail cards. Then the game on
echo        that save: the list's Conditions and Status, a Bare card, a Covered card switched Closed, Ctrl+Z, a save.
echo   4.07 snow model B1 part 2: the snow on the trails, open and closed, saved (rebuilds the game if there is none)
echo     113 The trail snow's tests (grooming keeps the water, the switch, the save), then two charts: a groomed and an
echo        ungroomed run through a thaw, and one night's grooming across a run. Then the save check: the drawn resort
echo        on Jackson Hole simulated to December 15 and saved, then reopened; the two runs' trail boards should match.
echo        Then the game on that save: Snow conditions shows the groomed runs; a trail's card has Auto, Open, Closed.
echo   4.07 snow model PR A1: the snow energy, on paper (no Unity, no game build; about six minutes)
echo     112 The snow's rule tests (south against north, shade, clear and cloudy nights, a cold pack, humid wind, the
echo        game's clock against the hour, the energy balance), then six western snow pillows played for 20 winters
echo        through the new snow energy, as charts in your browser: the pass marks, each pillow's median winter
echo        against what it measured and 4.05's old model, and where the melt's energy comes from. The fix round (the
echo        afternoon dew, the 32-37 °F rain line, the snow gates at seven sites) is the report's first section.
echo   0.5 GPU queue fixes (no Unity, no build)
echo    125 The GPU queue's tests (about three minutes, no GPU), then the last 7 days of its new history with any
echo        overlaps, then a live check: the game starts outside the queue and a 5-second measure run waits for it;
echo        quit the game and the run goes. Your own play never waits; only queued measure runs do.
echo   4.24 Sessellift G8 gondola (the D6's terminals and wide heads with an eight-seat cabin; close the editor first)
echo    126 Guests ride the gondola both ways (PR B, rebuilds the game): the drawn resort with Base Six built as a G8.
echo        F1, open the mountain and Skip to morning; riders sit in the cabins going down too, a line stands at the
echo        top, and the lift card shows "At the top". New lift, Detachable gondola, 8 person builds your own.
echo    127 The G8 in the Lift Lab: the D6 terminals, a cabin between them and the six tower heads with cabins on the
echo        ropes. Z this view, L LOD, N snow, C colour, T turntable, H help, Esc quit.
echo    128 Rebuild the G8 cabin in Blender with its checks (budgets, pivots, sockets; no Unity, no render).
echo    129 Riding down: the Core tests, then a headless day each way (lift 303 a gondola, then a chair): rides up and
echo        down per lift, the top line's peak, nobody stranded (rebuilds the game; no GPU).
echo    130 Snowmaking solver (4.15 PR A): the hand-checked networks, the 20 diagnostics, the water moved between
echo        ponds, then 500 guns solved in the game against the 20 ms budget (rebuilds the game; no GPU, no window).
echo    131 Snowmaking network, hands on (4.15 PR B): build a pump house, a water line, a booster and guns in the game
echo        and read the pressure live; Check lists the problems with fixes (a scratch copy of the demo mountain).
echo    132 The snowmaking tools' tests, then the review pictures: the tools, cards and map names driven by script
echo        in the game, nineteen pictures in test-results\p4-15\shots (rebuilds the game; about 5 minutes).
echo    133 Grooming operations (4.25 PR A): the grooming tests (shifts, model speeds, crews, Never and Skip, a save
echo        mid-night), then the game on the demo mountain with three dev groomers, groomed nightly (a scratch copy).
echo    134 The Grooming tab mockup (4.25): Trails (the night strip, each trail's setting, what needs you) and Equipment
echo        (groomers, crews, Buy), last night, a resort with no groomers, a trail card (opens in Edge, nothing to build).
echo    135 The Grooming tab in the game (4.25 PR B): buy groomers, set each trail's grooming, let a night run, see
echo        last night and the corduroy on the drawn test resort (a scratch copy; rebuilds the game).
echo   4.16 making snow, commit 1: the pump house's water rules (rebuilds the game; close the editor first)
echo    137 The water rule tests (.NET), then the game on the demo mountain: a house beside a pond, a pipe-fed
echo        booster away from it fed into its inlet, a pump-only house, and the 2,000 sq ft floor (a scratch copy).
echo   4.16 making snow, commits 2 and 3: guns making snow, and trails making their own (rebuilds the game)
echo    138 The yield report and the gun tests (.NET and editor), then the game: guns on the map, plumes while they
echo        run, each gun's live figures on its card, the whales in the Snow depth layer, each trail's Make snow,
echo        priority and target running its Auto guns, and the guns' status pins (a scratch copy).
echo   4.16 making snow, commit 4: the Snowmaking dashboard and No target (rebuilds the game)
echo    139 The tests (.NET and editor), then the game: Analysis, Snowmaking with its Trails, Water and pumps and
echo        Problems pages, a trail switched off from the list and undone, No target, and rows that light the
echo        map and open cards (a scratch copy).
echo   4.37 grooming overhaul: Groom or Push per trail, three push levels, the next 24 hours of the crews (rebuilds the game)
echo    183 The push and grooming tests (.NET), then the game: the drawn resort in mid November with two groomers and a
echo        row of gun whales on one run. Analysis, Grooming: the Next 24 h bar and strip, Groom or Push on each row,
echo        a push level with its hours, the trail closed until the push is done (a scratch copy).
echo   Bug Bash 2, Major batch: BB33 trail centreline, BB34 groomer crew boxes (rebuilds the game)
echo    185 The centreline and crew tests (.NET), then the game on a copy of your newest save: a trail wide in one
echo        place and narrow at a bend gets a smooth centreline, and the Swing and Night boxes change while paused.
echo   Bug Bash 2, BB36: remove one trail, built ground stays once saved (save v21; rebuilds the game)
echo    186 The stretch and saved-ground tests (.NET), then the game on a copy of your newest save: Remove takes out
echo        only the trail you pick, and saved grading and clearing stay when a trail, lift or pond goes.
echo   Bug Bash 2, grooming batch: BB41 BB42 BB54 BB55 BB57 BB58 BB102 (rebuilds the game)
echo    187 The grooming tests (.NET), then the game on a copy of your newest save: the "piles keep this run closed"
echo        warning under any order, no second push for a Light push's rise, the nightly till keeps 12 in, and a
echo        trail made with Edit run grooms and pushes every run it holds part of.
echo   Bug Bash 2, Grooming tab batch + the skip crash: BB65 BB66 BB71 BB73 BB99 BB103 (rebuilds the game)
echo    188 The tests (.NET), then the game on copies of all your saves: the tab keeps the next 24 hours on a busy
echo        night, the map's key says what the tab shows, and a skip with Auto guns in a thaw no longer crashes.
echo   Bug Bash 2, snowmaking speed: BB104 (rebuilds the game)
echo    189 The tests (.NET), then the game on copies of all your saves: placing snow guns, hydrants and water
echo        lines no longer stutters on every click, on any resort.
echo   Bug Bash 2, taking snowmaking apart: BB105 (rebuilds the game; includes 189's speed work)
echo    193 The tests (.NET), then the game on copies of all your saves: every snowmaking card has Remove, the
echo        Remove tool (X) takes guns, hydrants, lines and pump houses, and a double click places one gun.
echo   Bug Bash 2, snappy menus, settings and pinned cards: BB109-BB113 (rebuilds the game; includes 189, 193)
echo    196 The tests (.NET), then the game on copies of all your saves: drop-down menus stay open while the clock
echo        runs, a grooming or snowmaking setting no longer freezes the game, and pump changes no longer hang.
echo   Bug Bash 2, a snowmaking network you can read: BB123 and BB127 (rebuilds the game; includes 189, 193, 196)
echo    197 The tests (.NET), then the game on copies of all your saves: Analysis, Snowmaking with its three maps
echo        (Water flow, Water pressure, Friction loss), gun patches, flow and pressure under the pointer, why a
echo        hydrant or gun has its pressure, snow guns as dots, and the Lifts row that hides only the map lines.
echo   Bug Bash 2, boosters that lift: BB131 and BB132 (rebuilds the game; includes 197)
echo    202 Snowmaking menus on copies of your saves: the tray holds all ten tools, the gun tool's choices fit
echo    198 The tests (.NET), then the game on copies of all your saves: a booster on a loop no longer circles
echo        water (its one-way valves place themselves), a booster adds what the pipe limit leaves it, and the
echo        booster tool says what a spot adds before you click.
echo   Bug Bash 2, grooming per trail: BB126 (rebuilds the game; includes 189, 193, 196, 197)
echo    199 The tests (.NET), then the game on copies of all your saves: grooming, Push, tonight's orders, the snow
echo        plan and mowing work per trail as you named it, not per painted run. A split-off trail can be pushed;
echo        a trail joined from two runs is pushed top to bottom. Trail edits keep your trails where they are,
echo        a removal leaves no sliver, and a save whose trails point at moved runs opens clean.
echo   Bug Bash 2, faster gun placement (rebuilds the game; includes 189 to 199)
echo    194 The tests (.NET), then the game on copies of all your saves: a gun can bring its own hydrant, a drag
echo        sweeps guns onto hydrants, Fill follows the pointer's side, a hydrant can bring a gun, and guns move.
echo   Bug Bash 2, trails take turns for water: BB122 (rebuilds the game)
echo    205 The tests (.NET), then the game on copies of all your saves: short of water, whole trails wait their turn
echo        instead of guns dropping one by one; a gun waiting its turn isn't a problem; the Water line tool sizes
echo        a line for its own guns; the tab says how many guns can run at once.
echo   Bug Bash 2, snowmaking odds and ends: BB94, BB39, BB106 (rebuilds the game)
echo    206 The game on copies of all your saves: the gun menu lights the gun you picked, the Snow pipes row
echo        says why it can't switch off while a tool or the tab shows the pipes, and the first gun lands at once.
echo   Task 4.38, the shaded Grooming map: BB134 Gate 1 (rebuilds the game; includes 199)
echo    200 The tests, then the game on copies of all your saves: Analysis, Grooming shades each trail's whole area
echo        in its colour; the Map menu switches to a Last groomed heat map; where trails cross or merge one owns the
echo        shared ground and a groomed edge eases into the other (no ledge); a hovered row lights.
echo   Bug Bash 2, faster snowmaking drawing: BB137 (rebuilds the game; includes 197)
echo    204 The game on copies of all your saves: the Snow pipes layer and Analysis, Snowmaking stay smooth while
echo        you move the camera; pipes, marks, names and the maps' arrows look as before; hover reads at once.
echo.
echo     Q  Quit
echo.
set "CHOICE="
set /p "CHOICE=Choose: "
if defined CHOICE goto chosen
rem Three empty answers in a row (or the end of redirected input) quits instead of looping forever.
set /a EMPTY+=1
if %EMPTY% geq 3 exit /b 0
goto menu
:chosen
set "EMPTY=0"
if /i "%CHOICE%"=="1" goto tests
if /i "%CHOICE%"=="2" call :site "Jackson Hole" 43.593 -110.848 2 & goto done
if /i "%CHOICE%"=="3" call :site "Jackson Hole" 43.593 -110.848 5 & goto done
if /i "%CHOICE%"=="4" call :site "Crystal Mountain" 46.93 -121.49 5 & goto done
if /i "%CHOICE%"=="5" goto custom
if /i "%CHOICE%"=="6" goto coverage
if /i "%CHOICE%"=="7" (
  if not exist "%OUT%" mkdir "%OUT%"
  start "" "%OUT%"
  goto menu
)
if /i "%CHOICE%"=="8" goto coretests
if /i "%CHOICE%"=="9" goto repochecks
if /i "%CHOICE%"=="10" goto unitytests
if /i "%CHOICE%"=="11" call :acquire "Jackson Hole" 43.593 -110.848 2 & goto done
if /i "%CHOICE%"=="12" call :acquire "Jackson Hole" 43.593 -110.848 5 & goto done
if /i "%CHOICE%"=="13" call :acquire "Crystal Mountain" 46.93 -121.49 2 & goto done
if /i "%CHOICE%"=="14" goto acquirecustom
if /i "%CHOICE%"=="16" goto library
if /i "%CHOICE%"=="17" goto play
if /i "%CHOICE%"=="18" goto buildgame
if /i "%CHOICE%"=="19" goto trees
if /i "%CHOICE%"=="20" goto lineup
if /i "%CHOICE%"=="21" goto benchmark
if /i "%CHOICE%"=="22" goto lifts
if /i "%CHOICE%"=="23" goto liftlab
if /i "%CHOICE%"=="24" call :acquire "Crystal Mountain" 46.93 -121.49 5 & goto done
if /i "%CHOICE%"=="25" goto playcrystal
if /i "%CHOICE%"=="26" goto benchcrystal
if /i "%CHOICE%"=="27" goto forestinfo
if /i "%CHOICE%"=="28" goto survey
if /i "%CHOICE%"=="29" call :acquire "Sugarloaf" 45.047 -70.316 5 & goto done
if /i "%CHOICE%"=="30" goto playsugarloaf
if /i "%CHOICE%"=="31" goto benchsugarloaf
if /i "%CHOICE%"=="33" goto standsugarloaf
if /i "%CHOICE%"=="34" goto refreshroads
if /i "%CHOICE%"=="32" (
  start "" "%~dp0docs\plans\prototypes\ui-layout.html"
  goto menu
)
if /i "%CHOICE%"=="35" goto picker
if /i "%CHOICE%"=="36" goto pickeroffline
if /i "%CHOICE%"=="37" goto rebuildpicker
if /i "%CHOICE%"=="38" goto flow
if /i "%CHOICE%"=="39" goto flowoffline
if /i "%CHOICE%"=="40" goto flowclean
if /i "%CHOICE%"=="41" goto benchfull
if /i "%CHOICE%"=="42" goto benchpreset
if /i "%CHOICE%"=="43" call :builddev & goto done
if /i "%CHOICE%"=="44" goto formats
if /i "%CHOICE%"=="45" goto formatsnewer
if /i "%CHOICE%"=="46" goto formattests
if /i "%CHOICE%"=="47" goto uicapture
if /i "%CHOICE%"=="53" goto settingscapture
if /i "%CHOICE%"=="48" goto hudparity
if /i "%CHOICE%"=="49" goto housekeeping
if /i "%CHOICE%"=="50" goto windowreset
if /i "%CHOICE%"=="51" goto forestlook
if /i "%CHOICE%"=="52" goto firstrun
if /i "%CHOICE%"=="54" goto killresume
if /i "%CHOICE%"=="55" goto photocredits
if /i "%CHOICE%"=="56" goto loadingdetails
if /i "%CHOICE%"=="57" goto titlestill
if /i "%CHOICE%"=="58" goto release
if /i "%CHOICE%"=="59" goto testerkit
if /i "%CHOICE%"=="60" goto carryover
if /i "%CHOICE%"=="61" goto designdoc
if /i "%CHOICE%"=="62" goto savefile
if /i "%CHOICE%"=="63" goto terrainedits
if /i "%CHOICE%"=="63b" goto editbench
if /i "%CHOICE%"=="64" goto toolbox
if /i "%CHOICE%"=="68" goto placelift
if /i "%CHOICE%"=="65" goto styletile
if /i "%CHOICE%"=="65s" goto styletilesummer
if /i "%CHOICE%"=="67" goto trails
if /i "%CHOICE%"=="67b" goto trailbench
if /i "%CHOICE%"=="67c" goto trailcaptures
if /i "%CHOICE%"=="69" goto sixpack
if /i "%CHOICE%"=="69f" goto fixedgrip
if /i "%CHOICE%"=="69q" goto quaddetach
if /i "%CHOICE%"=="69t" goto tbar
if /i "%CHOICE%"=="69s" goto stern
if /i "%CHOICE%"=="69c" goto carpet
if /i "%CHOICE%"=="70" goto network
if /i "%CHOICE%"=="70c" goto networkcaptures
if /i "%CHOICE%"=="70k" goto networkown
if /i "%CHOICE%"=="70s" goto sectionsown
if /i "%CHOICE%"=="70sc" goto sectionscaptures
if /i "%CHOICE%"=="70sf" goto sectionsfindings
if /i "%CHOICE%"=="70sv" goto sectionsshape
if /i "%CHOICE%"=="71" goto reports
if /i "%CHOICE%"=="71o" goto openreport
if /i "%CHOICE%"=="71c" goto reportcaptures
if /i "%CHOICE%"=="72" goto drawnresort
if /i "%CHOICE%"=="72b" goto drawnbench
if /i "%CHOICE%"=="72c" goto drawnedits
if /i "%CHOICE%"=="73" goto brush
if /i "%CHOICE%"=="73b" goto brushbench
if /i "%CHOICE%"=="73m" goto brushtour
if /i "%CHOICE%"=="73c" goto contourcaptures
if /i "%CHOICE%"=="75" goto brushperf
if /i "%CHOICE%"=="76" goto overpassskip
if /i "%CHOICE%"=="77" goto quitcrash
if /i "%CHOICE%"=="78" goto waterroads
if /i "%CHOICE%"=="79" goto driveend
if /i "%CHOICE%"=="80" goto liftcosts
if /i "%CHOICE%"=="81" goto surfacetows
if /i "%CHOICE%"=="82" goto carpets
if /i "%CHOICE%"=="83" goto sitecosts
if /i "%CHOICE%"=="84" goto smallfixes
if /i "%CHOICE%"=="85" goto grader
if /i "%CHOICE%"=="86" goto trailwindow
if /i "%CHOICE%"=="87" goto d3d11
if /i "%CHOICE%"=="88" goto trailrating
if /i "%CHOICE%"=="89" goto simcore
if /i "%CHOICE%"=="90" goto simsave
if /i "%CHOICE%"=="91" goto liftops
if /i "%CHOICE%"=="92" goto ridelift
if /i "%CHOICE%"=="94" goto weatheringame
if /i "%CHOICE%"=="95" goto getweather
if /i "%CHOICE%"=="96" goto guests
if /i "%CHOICE%"=="93" goto weatherreport
if /i "%CHOICE%"=="97" goto weatherlab
if /i "%CHOICE%"=="98" goto guestsonscreen
if /i "%CHOICE%"=="99" goto traffic
if /i "%CHOICE%"=="100" goto guestbench
if /i "%CHOICE%"=="101" goto lakereport
if /i "%CHOICE%"=="102" goto lakescreen
if /i "%CHOICE%"=="105" goto skiersingame
if /i "%CHOICE%"=="106" goto skiersbench
if /i "%CHOICE%"=="107" goto skiermodels
if /i "%CHOICE%"=="108" goto weatherlook
if /i "%CHOICE%"=="110" goto weathertabmock
if /i "%CHOICE%"=="116" goto watermock
if /i "%CHOICE%"=="117" goto waterground
if /i "%CHOICE%"=="118" goto waterclock
if /i "%CHOICE%"=="114" goto updaterinstall
if /i "%CHOICE%"=="115" goto updaterupdate
if /i "%CHOICE%"=="112" goto snowpillows
if /i "%CHOICE%"=="113" goto trailsnow
if /i "%CHOICE%"=="144" goto towers426
if /i "%CHOICE%"=="145" goto hover426
if /i "%CHOICE%"=="146" goto tests426
if /i "%CHOICE%"=="147" goto pads426
if /i "%CHOICE%"=="161" goto lines426
if /i "%CHOICE%"=="149" goto garbage426
if /i "%CHOICE%"=="150" goto trees427
if /i "%CHOICE%"=="154" goto grass428
if /i "%CHOICE%"=="119" goto snowlook408a
if /i "%CHOICE%"=="120" goto snowlook408b
if /i "%CHOICE%"=="164" goto moguls408
if /i "%CHOICE%"=="173" goto edges408
if /i "%CHOICE%"=="176" goto wells408
if /i "%CHOICE%"=="177" goto reopen431
if /i "%CHOICE%"=="178" goto week410
if /i "%CHOICE%"=="179" goto weekset410
if /i "%CHOICE%"=="155" goto grass429
if /i "%CHOICE%"=="156" goto grassb429
if /i "%CHOICE%"=="157" goto cardb429
if /i "%CHOICE%"=="158" goto pumphouse450
if /i "%CHOICE%"=="159" goto pumphouse450photos
if /i "%CHOICE%"=="160" goto buildings450game
if /i "%CHOICE%"=="162" goto liftextras450
if /i "%CHOICE%"=="163" goto lights450
if /i "%CHOICE%"=="165" goto t3import450
if /i "%CHOICE%"=="166" goto place432
if /i "%CHOICE%"=="170" goto shelf434
if /i "%CHOICE%"=="171" goto shelfopen434
if /i "%CHOICE%"=="172" goto headless434
if /i "%CHOICE%"=="168" goto place432
if /i "%CHOICE%"=="174" goto fangunlab433
if /i "%CHOICE%"=="180" goto fantowerlab433
if /i "%CHOICE%"=="190" goto snowcatlab433
if /i "%CHOICE%"=="191" goto groomers433
if /i "%CHOICE%"=="192" goto groomlights433
if /i "%CHOICE%"=="142" goto crashnotice
if /i "%CHOICE%"=="143" goto typing
if /i "%CHOICE%"=="140" goto trailcards
if /i "%CHOICE%"=="111" goto snowlive
if /i "%CHOICE%"=="125" goto gpuqueue
if /i "%CHOICE%"=="126" goto gondolagame
if /i "%CHOICE%"=="127" goto gondolalab
if /i "%CHOICE%"=="128" goto gondolamodel
if /i "%CHOICE%"=="129" goto ridedown
if /i "%CHOICE%"=="130" goto snowsolver
if /i "%CHOICE%"=="131" goto snownet
if /i "%CHOICE%"=="132" goto snowshots
if /i "%CHOICE%"=="133" goto groomsim
if /i "%CHOICE%"=="134" goto groommock
if /i "%CHOICE%"=="135" goto groomtab
if /i "%CHOICE%"=="136" goto reopenclock
if /i "%CHOICE%"=="137" goto water416
if /i "%CHOICE%"=="138" goto guns416
if /i "%CHOICE%"=="139" goto snowtab416
if /i "%CHOICE%"=="183" goto push437
if /i "%CHOICE%"=="185" goto bb2major
if /i "%CHOICE%"=="186" goto bb36ground
if /i "%CHOICE%"=="187" goto bb2groom
if /i "%CHOICE%"=="188" goto bb2groomtab
if /i "%CHOICE%"=="189" goto bb2snowspeed
if /i "%CHOICE%"=="193" goto bb2snowedit
if /i "%CHOICE%"=="196" goto bb2menus
if /i "%CHOICE%"=="197" goto bb2readable
if /i "%CHOICE%"=="202" goto snowmenus
if /i "%CHOICE%"=="198" goto bb2boosters
if /i "%CHOICE%"=="199" goto bb2pertrail
if /i "%CHOICE%"=="194" goto bb2snowplace
if /i "%CHOICE%"=="200" goto groomareas438
if /i "%CHOICE%"=="204" goto bb137snowdraw
if /i "%CHOICE%"=="205" goto bb122turns
if /i "%CHOICE%"=="206" goto bb2minorsnow
if /i "%CHOICE%"=="65c" goto styletilecaptures
if /i "%CHOICE%"=="65b" goto styletilebench
if /i "%CHOICE%"=="15" (
  if not exist "%PACKAGES%" mkdir "%PACKAGES%"
  start "" "%PACKAGES%"
  goto menu
)
if /i "%CHOICE%"=="Q" exit /b 0
goto menu

:tests
chcp 65001 >nul
dotnet test "%SPIKE%\tests\DataSpike.Tests" <nul
goto done

:coretests
chcp 65001 >nul
dotnet test "%~dp0tools\domain-tests\Tests" <nul
goto done

:repochecks
where node >nul 2>nul
if errorlevel 1 (
  echo Node.js is not installed. Get the free LTS from https://nodejs.org
  goto done
)
chcp 65001 >nul
node "%~dp0tools\repo-checks\check.mjs" "%~dp0." <nul
goto done

:unitytests
if not exist "%UNITY%" (
  echo Unity 6000.3.25f1 was not found at "%UNITY%".
  goto done
)
rem Only an editor with this project open gets in the way, not Unity Hub (it runs "unity.exe serve").
call :projectfree || goto done
if not exist "%~dp0test-results" mkdir "%~dp0test-results"
set "UNITYGPU="
call :unityrun EditMode
rem PlayMode times the demo mountain's open against a player's 10 s budget, so it has the GPU alone (measure lane).
set "UNITYGPU=%MEASURE% "
call :unityrun PlayMode
set "UNITYGPU="
goto done

:unityrun
echo Running %1 tests...
%UNITYGPU%"%UNITY%" -batchmode -projectPath "%~dp0." -runTests -testPlatform %1 -testResults "%~dp0test-results\%1.xml" -logFile "%~dp0test-results\%1.log" <nul
if errorlevel 1 (
  echo   %1: FAILED - see test-results\%1.xml
) else (
  echo   %1: passed
)
exit /b 0

:play
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
echo Starting the game on the title screen ^(your own library^). In a mountain: WASD or arrows pan, Q/E rotate, R/F tilt, wheel or +/- zoom, Home resets the view, C free-fly (PgUp/PgDn rise and sink), map layers Shift+1 snow and Shift+3 trees, info layers Shift+6 contours, Shift+7 slope angle, Shift+8 slope exposure, Shift+9 snow depth (Shift+0 snow conditions comes later), U feet or metres, H hide the UI, P photo mode (F12 saves a picture), F1 every key plus the developer panel (wind, tree snow, cover map, light and time of day, haze, lakes, distant shadows, Corbet's), Esc menu (Quit is there).
start "" "%GAME%" -snowseed
goto menu

:flow
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
call :seedscratch
echo Starting the game on the title screen with the scratch library %SCRATCH%.
echo   New Area opens the site picker. Crystal Mountain (search it; 2 km) uses 3DEP fallback terrain, which the
echo   quality card reports. Minimise (Esc or -) keeps the download going as a pill.
echo   Load Area: Enter opens. Manage Areas: Delete removes, Resume continues a paused download. Esc backs out one step.
start "" "%GAME%" -snowseed -data "%SCRATCH%"
goto menu

:flowoffline
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
call :seedscratch
echo Starting the game with the network off ^(-offline^): Load Area, then open any area. New Area says why it can't go on.
start "" "%GAME%" -snowseed -data "%SCRATCH%" -offline
goto menu

:overpassskip
rem Task P3-16 BB1: when no OpenStreetMap (Overpass) mirror answers and the other map services do, the step is skipped.
rem -overpass swaps the mirrors for one unroutable address: about 21 s to fail to connect, up to 10 s to ask the others.
rem The build is fresh so it has the fix.
call :buildplayer
if not exist "%GAME%" goto done
set "OVERPASSRUN=%LOCALAPPDATA%\SkiAreaDesignChallenge-overpass"
if exist "%OVERPASSRUN%" rmdir /s /q "%OVERPASSRUN%"
echo Starting the game with an empty library %OVERPASSRUN%: Jackson Hole 2 km starts downloading by itself.
echo   It waits on "OpenStreetMap (Overpass)" for about 30 s, then shows "map features unavailable - skipped" and goes on.
echo   When it finishes, the quality card reads: "Water and roads: OpenStreetMap was unavailable, so satellite land
echo   cover stands in for them." Open the area to check it, then quit the game.
start "" /wait "%GAME%" -data "%OVERPASSRUN%" -download "Jackson Hole" 43.593 -110.848 2 -overpass http://10.255.255.1/api/interpreter
findstr /i /c:"overpass" /c:"map features" "%PLAYERLOG%"
goto done

:driveend
rem Lift overhaul B2 (LD9, save v10): the drive end per fixed-grip lift and the Sessellift Stern. Always rebuilt.
call :buildplayer
if not exist "%GAME%" goto done
echo.
echo Open Jackson Hole, then T for the Toolbox, the Lifts tab, N for New lift:
echo   1 Chair, Fixed-grip quad, Model Sessellift FGQ-4: the Drive row reads Top. Place a line up a gentle slope: the
echo     big drive house stands at the top, the bottom is the return with its hold-down sheaves.
echo   2 Drive Bottom: the drive house moves to the bottom terminal (its own hold-down head) and the return stands
echo     at the top. Build it.
echo   3 A line whose top comes in steep (the top of a steep pitch onto a flat summit): the top terminal's sheave row
echo     grows from 4 to 6 or 8 a side as the rope arrives steeper; the ghost shows the row it will get. Lines that
echo     were red for a steep top arrival now build.
echo   4 Model Monta FG4: Drive reads Bottom; pick Top and the Monta drive stands at the top with its own rows.
echo   5 Model Sessellift Stern Q-4 (also T-3 and D-2 for the triple and double): no Drive row, it drives at the
echo     bottom only; its return at the top picks its row the same way.
echo   6 Edit lift (M), click a lift, change Drive: one step, "Change drive end"; Ctrl+Z puts it back.
echo   7 Save, quit, open the save again: every lift keeps its drive end. An older save opens with the Sessellift
echo     driven at the top and the Monta at the bottom, as before.
start "" "%GAME%" -snowseed
goto done

:waterroads
rem Task P3-16 BB6: Manage Areas gets the water and roads of an area downloaded without them. 76 makes one; this opens
rem the game on the same library (a fresh build, so it has the button).
set "OVERPASSRUN=%LOCALAPPDATA%\SkiAreaDesignChallenge-overpass"
if not exist "%OVERPASSRUN%\Resorts" (echo   Run 76 first: it downloads Jackson Hole without water and roads into %OVERPASSRUN%. & goto done)
call :buildplayer
if not exist "%GAME%" goto done
echo Starting the game on %OVERPASSRUN%. Choose Manage Areas: Jackson Hole reads "No water and roads".
echo   Press Get water and roads: the row counts up, then the toast says it's done and the button goes away.
echo   Open Jackson Hole: its terrain is prepared again, and lakes and roads are on the map. Quit the game when done.
start "" /wait "%GAME%" -data "%OVERPASSRUN%"
findstr /i /c:"water and roads" "%PLAYERLOG%"
goto done

:liftcosts
rem Lift costs: Terminals + a x slope length + b x rise, fitted to Act 250 filings in 2025 dollars by CPI.
chcp 65001 >nul
dotnet test "%~dp0tools\domain-tests\Tests" --filter "FullyQualifiedName~LiftCostTests" <nul
if errorlevel 1 goto done
dotnet test "%~dp0tools\domain-tests\Tests" --no-build --filter "FullyQualifiedName~LiftCostTable" --logger "console;verbosity=normal" <nul | findstr /v /c:"Test run for" /c:"A total" /c:"NUnit" /c:"Running selected"
call :buildplayer
if not exist "%GAME%" goto done
echo.
echo Open an area, then T for the Toolbox, the Lifts tab, N for New lift:
echo   Place the bottom terminal, then move the top one: the panel's Cost row follows (about $3.1M for a fixed quad
echo     4,000 ft long and 1,000 ft up). Hover the row for its parts: terminals, length and rise.
echo   Change the type: a detachable quad or six costs more; gondolas and trams read "no price yet".
echo   Build it, then Edit lift: the Cost row shows there too. Quit the game when done.
start "" "%GAME%" -snowseed
goto menu

:sitecosts
rem Phase 4 task 01: Grading (cut and fill) and Clearing (forest newly cleared) as cost lines, surface lift prices, trail costs.
chcp 65001 >nul
dotnet test "%~dp0tools\domain-tests\Tests" --filter "FullyQualifiedName~LiftCostTests|FullyQualifiedName~SiteWorksTests" <nul
if errorlevel 1 goto done
dotnet test "%~dp0tools\domain-tests\Tests" --no-build --filter "FullyQualifiedName~LiftCostTable" --logger "console;verbosity=normal" <nul | findstr /v /c:"Test run for" /c:"A total" /c:"NUnit" /c:"Running selected"
call :buildplayer
if not exist "%GAME%" goto done
echo.
echo Open an area, then T for the Toolbox:
echo   1 Lifts tab, N: draw a fixed quad up through forest. The Cost row now includes Grading and Clearing; hover it for
echo     the parts: terminals, length, rise, grading (cut and fill yd3) and clearing (acres of forest).
echo   2 Draw the same quad across open ground (a meadow or above the trees): the clearing is about $0.
echo   3 Surface lift: a T-bar, a J-bar and a carpet each show a price now, not "no price yet".
echo   4 Build a lift, then Edit lift (M): its Cost row still counts its own clearing.
echo   5 Trails tab: paint a trail through trees. The review has a Cost row (Clearing, and Grading if graded) and
echo     "Trees cleared" is the forest it clears. A trail across a lift's line doesn't pay for the cleared corridor again.
echo   6 Tab for Analysis: hover the greyed Guests tab. It reads "Guests come with the simulation in Phase 4."
echo   The price table printed above is yours to change: say any number and it's one line.
start "" "%GAME%" -snowseed
goto menu

:surfacetows
rem Surface lifts PR A: the Monta T-bar and J-bar built through the game's own lift path (towers, rope, bars).
chcp 65001 >nul
dotnet test "%~dp0tools\domain-tests\Tests" --filter "FullyQualifiedName~SurfaceTowTests|FullyQualifiedName~G1_|FullyQualifiedName~RopeOverSheaves" <nul
if errorlevel 1 goto done
call :buildplayer
if not exist "%GAME%" goto done
echo.
echo Open an area (or one of your saves), then T for the Toolbox, the Lifts tab, N for New lift:
echo   Type: Surface lift. Carrier: T-bar (two riders a bar, 1,200 an hour) or J-bar (one rider, 600 an hour);
echo     Carpet is demo 82. The name reads "T-bar 1" and Towers stays Plumb.
echo   Place the bottom terminal on a gentle slope and the top 1,000-2,000 ft up: Automatic towers stand 15-30 ft
echo     masts leaning over the track; the review row "Rope over track" shows the band (17 ft up to 33 ft).
echo   Build it and fly along: springboxes with their bars every 15 m on both sides, the drive hut at the bottom.
echo   Each tower one straight diagonal: pier, red pad, mast and head sleeve in line, the number plate facing down
echo     the line. The rope runs in the sheaves' grooves at the towers and under the drive's rows (no gap). The
echo     J-bar is the T with one side cut off, no hooked tip. Chairlifts too: each model's own sheave size, so a
echo     Sessellift terminal's entry row (smaller wheels) carries its rope on the wheels, not 3 cm off them.
echo   Fly up close to a tower head (any lift): every sheave the rope touches turns with it, the right way and at
echo     rope speed; a sheave the rope leaves stands still.
echo   Paint a trail either side of it: no automatic path crosses the line. Save, quit and reload: it comes back.
echo   Cost reads "no price yet". Quit the game when done.
start "" "%GAME%" -snowseed
goto menu

:smallfixes
rem 4.01 PR 2: tow ends from the models, gpu.ps1 -Priority for the release smoke test, fastest-of-runs timing tests.
chcp 65001 >nul
dotnet test "%~dp0tools\domain-tests\Tests" --filter "FullyQualifiedName~TW10_|FullyQualifiedName~TW12_|FullyQualifiedName~SurfaceTowTests" <nul
if errorlevel 1 goto done
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\gpu\test-gpu.ps1"
if errorlevel 1 goto done
call :buildplayer
if not exist "%GAME%" goto done
echo.
echo The GPU tests above include "A -Priority ticket goes to the front": the release smoke test now jumps the
echo   queue (never stopping a running job) and waits up to 30 minutes, with its own "timed out" message.
echo Open an area, then T for the Toolbox, the Lifts tab, N for New lift: Surface lift, T-bar.
echo   Place a line 1,000-2,000 ft up and build it. Edit lift on it: the row reads "Rope over track" (17-33 ft),
echo   as New lift does. The game's Player.log says "TW-01 v2 OK (rope over the track ...)".
echo   Do the same with a J-bar. Fly close to a tower head: its sheaves still turn with the rope (they only turn
echo   within 300 m of the eye, now measured cheaply; v0.3.2's 40-lift frame went 9.40 to 8.69 ms). Quit when done.
start "" "%GAME%" -snowseed
goto menu

:grader
rem 4.01 PR 3: trails regrade by 8 m block, the grader reads only the ground it keeps, shapes kept with their trails.
chcp 65001 >nul
dotnet test "%~dp0tools\domain-tests\Tests" --filter "FullyQualifiedName~EarthworkFollowTests|FullyQualifiedName~DrawnResortTests|FullyQualifiedName~TrailGradingTests" <nul
if errorlevel 1 goto done
call :buildplayer
if not exist "%GAME%" goto done
if not exist "%~dp0test-results\p4-01" mkdir "%~dp0test-results\p4-01"
%MEASURE% "%GAME%" %SCREEN% -quality high -drawnresort -designbench "%~dp0test-results\p4-01\designbench.json" -benchrounds 5 -logFile "%~dp0test-results\p4-01\designbench.log" <nul
findstr /c:"[DesignBench] with" "%~dp0test-results\p4-01\designbench.log"
echo Before (v0.3.2): grade a run 1005 ms, remove a run 946, new lift 1424. docs\perf\edit-timing.md has the rest.
echo Open the demo area, T for the Toolbox, Trails: pick a natural run, Edit, set Graded: the preview comes faster
echo   than v0.3.2 (a new lift's preview most of all); the ground and the cost read as before. Quit when done.
start "" "%GAME%" -snowseed
goto menu

:trailwindow
rem 4.01 PR 6 (TL24): the trail look in 64 m pages wherever the trails are; no 2048 m window.
chcp 65001 >nul
dotnet test "%~dp0tools\domain-tests\Tests" --filter "FullyQualifiedName~TrailSurfaceTests" <nul
if errorlevel 1 goto done
call :buildplayer
if not exist "%GAME%" goto done
if not exist "%~dp0test-results\p4-01" mkdir "%~dp0test-results\p4-01"
%MEASURE% "%GAME%" %SCREEN% -quality high -drawnresort -designbench "%~dp0test-results\p4-01\designbench-trails.json" -benchrounds 1 -logFile "%~dp0test-results\p4-01\designbench-trails.log" <nul
findstr /c:"built trails drawn" "%~dp0test-results\p4-01\designbench-trails.log"
echo Every built trail should be drawn at both ends ("N of N built trails drawn").
echo Open the Jackson Hole demo area, T for the Toolbox, Trails: paint a trail near the area's far west or east edge,
echo   well away from your other trails, and build it graded. It shows corduroy, earth faces and the groomed bench like
echo   a trail near the middle (before, a trail more than 2 km from the others' north-west corner showed bare ground).
echo   Repaint it and Ctrl+Z: the look follows. Quit when done.
start "" "%GAME%" -snowseed
goto menu

:d3d11
rem 4.01: Direct3D 11 first in the Windows list (D3D12 second, for -force-d3d12): D3D12 crashed as the game quit
rem (0xC0000005 in D3D12Core.dll, about 2 in 15 quits); D3D11 quit 30 of 30 clean and is no slower.
call :buildplayer
if not exist "%GAME%" goto done
if not exist "%~dp0test-results\p4-01\d3d11-demo" mkdir "%~dp0test-results\p4-01\d3d11-demo"
set "DUMPS=%LOCALAPPDATA%\CrashDumps"
set "DUMPSBEFORE=0"
for /f %%n in ('dir /b "%DUMPS%\SkiAreaDesignChallenge*" 2^>nul ^| find /c /v ""') do set "DUMPSBEFORE=%%n"
echo Ten style-tile screenshots, each a game that opens, shoots and quits (about 10 minutes)...
for /l %%i in (1,1,10) do call :d3d11run %%i
findstr /c:"Direct3D" "%~dp0test-results\p4-01\d3d11-demo\run-1.log"
set "DUMPSAFTER=0"
for /f %%n in ('dir /b "%DUMPS%\SkiAreaDesignChallenge*" 2^>nul ^| find /c /v ""') do set "DUMPSAFTER=%%n"
echo   Crash dumps in %DUMPS%: %DUMPSBEFORE% before, %DUMPSAFTER% after (the same number is clean).
echo Every run should exit 0, and the log line reads "Direct3D 11". Then play as usual: open an area, build
echo   a lift and a trail, look round, quit from the menu. It should look as it did and quit cleanly.
start "" "%GAME%" -snowseed
goto menu

:trailrating
rem 4.21: TD-02 v2 (the steepest sustained 150 ft over a trail's own segments), TD-06 v2, TD-07 (the posted sign).
chcp 65001 >nul
dotnet test "%~dp0tools\domain-tests\Tests" --filter "FullyQualifiedName~TrailRatingTests|FullyQualifiedName~TrailFixtureTests|FullyQualifiedName~TrailGradingTests|FullyQualifiedName~SaveFileTests|FullyQualifiedName~NetworkReportTests" <nul
if errorlevel 1 goto done
call :buildplayer
if not exist "%GAME%" goto done
echo.
echo 1. Open the Jackson Hole demo area, T for the Toolbox, Trails, New trail. Paint a gentle trail that crosses a short
echo    steep band, set its head and tail. The window's Posted row has none of its four signs picked, and the review
echo    shows "Pick its posted rating" with Break ground greyed. The review's "Game rates it" row is the dev switch.
echo 2. Pick the green circle: Break ground lights. Build it: its map line and label are green. Its card (Analysis, Trails)
echo    reads "Trail" under its name, then Posted: Easiest, Length, Vertical, Average grade and Status: Closed. There's no
echo    Grading row and no "Game rates it" (that's only in Edit trail). Edit trail, click it: the review's "Game rates it"
echo    gives the band of its steepest 150 ft and whether the sign is easier.
echo    Demo findings: Analysis, Trails has the columns Trail, Length, Vertical, Conditions (a dash until snow comes),
echo    Popularity (0-100; a dash until guests come; Analysis, Lifts has it too) and
echo    Status (Closed when built, Planned for a plan; the Status filter lists Open, Scheduled, On hold, Closed, Planned).
echo    With a dozen trails or more, the list's scroll bar is a faint thin line that firms up under the pointer. Every
echo    scroll bar in the game now looks like it: open Settings, Credits and Load Area to compare. In Analysis, Lifts
echo    click a column title (Length, Popularity, Status...) for its sort and filter menu; Clear filters (greyed until
echo    something is sorted or filtered) puts every row back in its first order.
echo    Build a lift: its card reads its type under the name (e.g. "Detachable Six Pack", "T-Bar", "Magic Carpet"),
echo    Status: Closed, and a long Towers line wraps under itself instead of running into its label. Analysis, Lifts
echo    has the same Status words.
echo 3. Edit trail, click it, pick the black diamond, Apply: one undo step, no regrade. Ctrl+Z puts the circle back.
echo 4. Edit trail, Edit sections: take out a middle section so it becomes Upper and Lower. Both keep the sign; the
echo    Posted row in the session changes it for the whole trail before Done. Each card rates its own stretch.
echo 5. Save (Ctrl+S), quit, reopen: the signs are kept. Then Load Area and open a save from v0.3 (any from before this
echo    build): every built trail keeps the colour it had, and the save symbol stays clean until you change something.
echo 6. Quit, then run the game without the dev switch (demo 1, or the exe): no "Game rates it", no steepest number, no
echo    shaded box in the profile, no estimate while painting; only your signs.
echo 7. Repeat 1 and 2 on Crystal Mountain (or any second area).
echo The game's log (Player.log) has a "[TrueRating]" line for each built trail: its sign and the game's rating.
start "" "%GAME%" -snowseed -truerating
:simcore
rem 4.03 PR A: the simulation runs on its own thread; the bar's clock, the season, the chairs and the skips read it.
chcp 65001 >nul
dotnet test "%~dp0tools\domain-tests\Tests" --filter "FullyQualifiedName~SimWorldTests|FullyQualifiedName~SimulationHostTests|FullyQualifiedName~SaveFileTests|FullyQualifiedName~DesignDocumentTests" <nul
if errorlevel 1 goto done
call :buildplayer
if not exist "%GAME%" goto done
if not exist "%~dp0test-results\p4-03" mkdir "%~dp0test-results\p4-03"
echo The golden season (two label years, every face hour hashed) in the player, no window...
"%GAME%" -batchmode -nographics -simgolden "%~dp0test-results\p4-03\simgolden.txt" -logFile "%~dp0test-results\p4-03\simgolden.log" <nul
type "%~dp0test-results\p4-03\simgolden.txt"
echo It should read PASS, the same fold as the .NET tests.
echo.
echo Then the game. Open the Jackson Hole demo area (or a save with a built lift and a built trail):
echo   1. The bar reads 08:30, Pre-season, early-Oct, paused. F1 has a Simulation row: Mountain: closed.
echo   2. Build a lift and a trail if there are none. F1, click Mountain: closed (now open), then Space: Day 1 begins,
echo      the chairs run. 1 to 4 are 1x, 2x, 4x and 8x (hover the bar's arrows). At 8x an hour takes about 11 s.
echo   3. At 4:30 a line says the day closed and how long the lifts ran; the clock runs on (no pause) and the chairs stop.
echo      The night runs six times faster. F1, Skip to morning: it lands at 7:30 the next day, still at your speed.
echo   4. Pause, move F1's Time slider: the sun moves. Space again: the sun snaps back to the clock.
echo   5. F1, Mountain: open (now closed): the season is over, Summer. Next month and Next third skip (any time, TM-14 v2).
echo   6. Photo mode (P) pauses; leaving it plays again if it was playing. Quit when done.
start "" "%GAME%" -snowseed
goto menu

:simsave
rem 4.03 PR B: the simulation's state in every save (sim/<sha256>.sim) and the snow owned by the simulation (SI-12 v2, SI-17).
chcp 65001 >nul
dotnet test "%~dp0tools\domain-tests\Tests" --filter "FullyQualifiedName~SimSaveTests|FullyQualifiedName~SimWorldTests|FullyQualifiedName~SaveFileTests" <nul
if errorlevel 1 goto done
call :buildplayer
if not exist "%GAME%" goto done
echo.
echo Open the Jackson Hole demo area (or a save with a built lift and a built trail):
echo   1. The snow looks as it always has: it now comes from the simulation (the log says "snow from the worker's
echo      staging ring"). Paint the ground with the Terrain brush: the snow follows the new ground, paused or running.
echo   2. Build a lift and a trail if there are none. F1, Mountain: closed (now open), then Space and 4 for 8x. Let it
echo      run to Day 2 or 3 with the chairs going. As the clock moves the bar's save symbol turns white (unsaved).
echo   3. Pause. Note the bar's day, date and time, F1's seed, and where a chair is. Ctrl+S and give it a name.
echo   4. Esc, Quit to title, Load Area, open that save: the same day, date and time, the same seed, the chairs where
echo      they were, still paused. Space: the day carries on.
echo   5. Let it run a little, then quit to the title without saving: it asks, because the clock moved.
echo   6. An older save (made before this build) opens at October 1 as before; so does a new design.
start "" "%GAME%" -snowseed
goto menu

:weatherreport
rem 4.05 weather engine v0.1: the frozen rows of seven sites played over 300 seeds against their 20-winter records.
chcp 65001 >nul
echo Builds and runs the weather fidelity and hold-out tests (about 10 minutes). Each line reads
echo   statistic: game^|record (the record's 95 %% range), miss, z in [allowed]
echo where z is the miss in the record's own noise (1.96 = its 95 %% edge). "outside 99 %%" is allowed a few times by
echo chance; "FAIL" is not. The hold-out lines compare rows built from half the winters with the other half.
dotnet test "%~dp0tools\domain-tests\Tests" --filter "FullyQualifiedName~WeatherFidelityTests" --logger "console;verbosity=normal" <nul | findstr /v /c:"Test run for" /c:"A total" /c:"NUnit" /c:"Running selected"
echo.
echo The SNOTEL pillows (WX-03 v3): the gauge's own precipitation that falls as snow should reach what the pillow
echo holds on April 1. Jackson Hole and Winter Park can't: their gauges catch less in total than the pillow holds.
dotnet test "%~dp0tools\domain-tests\Tests" --no-build --filter "FullyQualifiedName~WeatherPillowTests.WriteThePillowCheck" --logger "console;verbosity=normal" <nul | findstr /c:"[pillow]" /c:"Failed"
echo.
echo The forecast (PR C): 50 seasons of evening sheets a site at the week lean 0.85 (the game) and 0.65 (before), then three
echo whole winters a site for the named events and the crowd's weather mornings, as charts in your browser (several
echo minutes). One line a site and lean prints as it goes.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~WeatherForecastReportTests" --logger "console;verbosity=normal" <nul | findstr /c:"[skill]" /c:"[events]" /c:"Failed" /c:"error"
node "%~dp0tools\weather-forecast\report.mjs" "%~dp0test-results\weather-forecast\data.json"
start "" "%~dp0test-results\weather-forecast\report.html"
pause
goto menu

:getweather
rem 4.05 PR A2: Get weather on an area downloaded before the weather (WeatherBackfill), then the same area offline.
chcp 65001 >nul
set "WX95=%LOCALAPPDATA%\SkiAreaDesignChallenge-weather95"
set "WX95PKG=%WX95%\Resorts\jackson-hole-2km-test"
call :buildplayer
if not exist "%GAME%" goto done
rem A fresh copy each run, so the area has no weather yet.
if exist "%WX95%" rmdir /s /q "%WX95%"
robocopy "%~dp0TestData\jackson-hole-2km" "%WX95PKG%" /e /njh /njs /nfl /ndl >nul
echo.
echo Where should the weather come from?
echo   L  live: Daymet, NASA POWER and SNOTEL over the internet (about 80 requests, 1 to 3 minutes)
echo   R  the recording in TestData\weather (no network needed; the same answers the tests use)
choice /c LR /n /m "L or R? "
set "WXREC="
if errorlevel 2 set "WXREC=-weatherrecording "%~dp0TestData\weather\jackson-hole-2km""
echo.
echo   1. Choose Manage Areas: Jackson Hole reads "No weather yet", with a Get weather button.
echo   2. Press Get weather: the download card opens, "Getting weather for Jackson Hole", with its Weather stage, the
echo      MB and speed, and the detail line: "Fetching weather history", then "Calibrating the weather" (about 15 s),
echo      the bar moving all the way. Try Cancel once: a toast says nothing was changed, and the row still reads
echo      "No weather yet". Press Get weather again and let it finish: the card closes, the toast "Weather added for
echo      Jackson Hole", and the button goes away. Minimise sends it to the pill and the pill brings it back.
echo   3. Credits (from the title): the Weather history and Weather hours lines.
echo   (Or open the area instead of step 2: it opens at once and the weather comes in behind it as the HUD's pill.)
echo   Quit the game when done.
start "" /wait "%GAME%" -data "%WX95%" %WXREC%
findstr /i /c:"[AppFlow] Weather" "%PLAYERLOG%"
echo.
echo   4. Now the game opens offline on the same library: open Jackson Hole; it plays as before (nothing in the game
echo      reads the weather until PR B). Quit the game when done.
pause
start "" /wait "%GAME%" -data "%WX95%" -offline
echo.
echo   5. The area's weather report:
dotnet run --project "%~dp0tools\acquire" -- weather-info --package "%WX95PKG%" <nul
pause
goto menu

:weatheringame
rem 4.05 PR B1: the weather in the world (SimWorld.Weather), on a copy of the owner's own save and on the 2 km test area.
chcp 65001 >nul
set "WX94=%LOCALAPPDATA%\SkiAreaDesignChallenge-weather94"
set "WX94KAT=27aeb2b792ce331f"
set "WX94SRC=%LOCALAPPDATA%\SkiAreaDesignChallenge"
call :buildplayer
if not exist "%GAME%" goto done
rem A fresh copy each run: your library and saves are never opened by this demo.
if exist "%WX94%" rmdir /s /q "%WX94%"
if not exist "%WX94SRC%\Resorts\%WX94KAT%\manifest.json" (echo   Mount Katahdin isn't in your library; part 1 is skipped. & goto weatheringame2)
robocopy "%WX94SRC%\Resorts\%WX94KAT%" "%WX94%\Resorts\%WX94KAT%" /e /njh /njs /nfl /ndl >nul
robocopy "%WX94SRC%\Saves\%WX94KAT%\save-002" "%WX94%\Saves\%WX94KAT%\save-002" /e /njh /njs /nfl /ndl >nul
echo.
echo   Part 1: Mount Katahdin, your save-002 (Nov 10, saved before the weather), offline so it keeps the typical weather.
echo   1. On the title, Continue opens Mount Katahdin's save-002 (or Load Area, Mount Katahdin, then save-002 and Open).
echo      The readout on the right says "Typical eastern weather: this area has no weather history yet", then the
echo      winter, face hour, state and pattern; the sky; summit, mid and base (feet from your area's own heights, the
echo      summit colder and windier); and each lift's top gust against the gust that holds it ("34/46 mph").
echo   2. Your save is already in its season, so the clock moves a day at a time: press 4 (8x, a day in about two
echo      minutes), and after each day closes, F1 ^> Skip to morning. The face hours run on; storms come with snow or
echo      rain at each height, and clear. When a lift's top gust passes its limit it reads ON HOLD (its card says Wind
echo      hold), and it opens again when the wind drops. The summit lifts hold far more often than Turtle Quad low down.
echo   3. New in round 2 (PR B2): the readout's last lines, "At the cursor", are the weather of the 8 m cell under your
echo      mouse: its height, how far it sits above the valley floor, its exposure (deep valley up to summit), the air,
echo      wet bulb and humidity, snow or rain (or FREEZING RAIN) and its rate, the wind, gusts and direction, and the
echo      sun. Move over a valley floor and a ridge: the ridge is windier; on a clear calm night the floor is colder
echo      (the cold pool); in a storm the snow line shows as rain low and snow high. Each lift's top gust is now its
echo      top station's own cell, so a lift on a ridge holds more than one tucked under a higher peak.
echo   4. Save (Ctrl+S), quit and run this part again: as soon as the map shows, press Space or F1 ^> Skip to morning.
echo      The clock waits (a note says "Preparing the weather") until the weather's map is ready, then does what you
echo      asked, so the save reloads to the same weather however fast you are.
echo   5. New in PR C (the forecast). Watch a week at 4 (8x), skipping each night:
echo      a. Under the clock, the weather line: "21° · 9°" (base · summit now), and "· +4 in" when the forecast has snow
echo         at mid in the next 24 hours; hover it for the words. U switches it to metric.
echo      b. At 4:30 the evening sheet appears at the bottom of the readout: tonight's gun window by band, tonight's and
echo         tomorrow's snow, then seven day cards ("snow likely 90%%", high and low ranges that narrow as the day
echo         nears, the snow range, the snow line, the summit gust, "from the southwest" once a storm is firm, the
echo         events it expects) and a pattern line. At 7:30 it refreshes: the same days, a little sharper.
echo      c. Toasts: an amber "Big storm coming tomorrow" (or Rain, Thaw, Cold snap, High wind, naming the lifts that may
echo         hold) a day or two ahead; then "It's snowing on the mountain", "A big storm is arriving", "Powder day:
echo         9 in overnight", "A bluebird day", "A thaw..."; and now "(lift) is on wind hold: gusts 47 mph" and
echo         "...is running again" when lifts hold.
echo      d. A powder morning: the readout's last line shows the crowd's weather lines, "powder x1.40", and the day
echo         fills up; a day forecast to rain at the base in the ski day reads "forecast x0.50" and the mountain is quiet.
echo      e. Click a summit lift before a wind event: its card's Today row says Holds likely, from tomorrow's forecast
echo         gust at its top against its hold line.
echo      f. Save at night after the sheet, quit and reopen: the same sheet comes back, figure for figure.
echo   Quit the game when done.
start "" /wait "%GAME%" -data "%WX94%" -offline -weatherreadout
findstr /i /c:"[Weather]" /c:"[Simulation] restored" "%PLAYERLOG%"
:weatheringame2
set "WX94JH=%WX94%\Resorts\jackson-hole-2km-test"
robocopy "%~dp0TestData\jackson-hole-2km" "%WX94JH%" /e /njh /njs /nfl /ndl >nul
echo.
echo   Part 2: Jackson Hole 2 km, from before the weather (its weather comes from the recording, no network needed).
echo   6. The readout says "Typical western weather" with base and summit at this area's heights. Within a minute the
echo      HUD's pill gets the area's own weather (Get weather on open); then the readout adds "its own weather plays
echo      from next October 1": this winter keeps the weather it started with. F1 ^> Next month until October to see
echo      "Jackson Hole's own weather" take over (optional).
echo   Quit the game when done.
pause
start "" /wait "%GAME%" -data "%WX94%" -package "%WX94JH%" -weatherrecording "%~dp0TestData\weather\jackson-hole-2km" -weatherreadout
findstr /i /c:"[Weather]" /c:"[AppFlow] Weather" "%PLAYERLOG%"
echo.
echo   Part 3: the wind-hold report: every site's weather for five winters at WindScale 1.00, 0.85 and 0.70, and (B2)
echo   the drawn resort's six lifts on your Jackson Hole 5 km, each top station on its own ground, as charts in your
echo   browser (about three minutes; your Jackson Hole package is only read).
choice /c YN /n /m "Build the report? Y or N "
if errorlevel 2 goto menu
set "MP_JH5_PACKAGE="
for /d %%D in ("%WX94SRC%\Resorts\*") do (
  findstr /c:"Jackson Hole" "%%D\manifest.json" >nul 2>&1 && findstr /r /c:"SizeMetres.: 5000" "%%D\manifest.json" >nul 2>&1 && set "MP_JH5_PACKAGE=%%D"
)
if not defined MP_JH5_PACKAGE echo   Jackson Hole 5 km isn't in your library (demo 12 downloads it); the report skips its B2 part.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~WeatherHoldReportTests" --logger "console;verbosity=normal" <nul | findstr /c:"held hours" /c:"steered" /c:"height rule" /c:"Passed" /c:"Failed" /c:"Skipped" /c:"error"
node "%~dp0tools\weather-holds\report.mjs" "%~dp0test-results\weather-holds\data.json"
start "" "%~dp0test-results\weather-holds\report.html"
pause
goto menu

:snowlive
rem 4.07 PR A2 (docs/plans/p4-02-sim-rules.md section 4): the live snow's tests and season report, the game, the time-lapse.
chcp 65001 >nul
echo.
echo   Press Enter for every part (tests, report, time-lapse, then the game), or type 4 to go straight to the game
echo   (Part 4, then Part 5), or 5 for Part 5 only.
set "SNOWPART="
set /p "SNOWPART=Start at part: "
if "%SNOWPART%"=="4" goto snowlive4
if "%SNOWPART%"=="5" goto snowlive5
echo.
echo   Part 1: the live snow's tests (a bare start, the daily ledger, one thread against four, saves mid-hour, the
echo   golden weeks on Jackson Hole), then the season report (about half a minute).
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~SnowFieldTests|FullyQualifiedName~SnowTerrainTests|FullyQualifiedName~SnowGoldenWeekTests|FullyQualifiedName~SimSaveTests" <nul | findstr /l /c:"Passed!" /c:"Failed" /c:"error"
set "MP_SNOW_SECOND=Olympic Valley|olympic-valley-4km"
set "MP_SNOW_AREAS=%LOCALAPPDATA%\SkiAreaDesignChallenge\Resorts"
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~SnowA2ReportTests" --logger "console;verbosity=normal" <nul | findstr /l /c:"[snow-a2]" /c:"error"
set "MP_SNOW_SECOND="
set "MP_SNOW_AREAS="
node "%~dp0tools\snow-a2\report.mjs" "%~dp0test-results\snow-a2\report.json" "%~dp0test-results\snow-a2\lapse"
start "" "%~dp0test-results\snow-a2\report.html"
echo.
echo   Part 2: the game.
call :buildplayer
if not exist "%GAME%" goto done
echo   1. Start a new game on Jackson Hole (the demo). It is October 1: brown ground, green trees, bare rock ledges.
echo   2. F1, Skip to morning a few times (or 4 for 8x). A storm whitens the summit first; a warm day melts it back.
echo      Trees and lifts turn white only as the ground around them does.
echo   3. Shift+0, Snow conditions: blue is fresh snow, violet a crust or ice, amber spring snow, brown bare ground.
echo      Point at the ground: the bar reads the type, depth, water, quality and age, for example
echo      "Powder 14 in · 1.4 in water · Good · 2 days old".
echo   4. Shift+9, Snow depth: smooth, no squares or stripes; the figure under the pointer matches the colour.
echo   5. Toolbox, Terrain: dig through snowy ground. The snow stays where it lay (before, an edit redrew it).
echo   6. Look under the big cliffs: the snow that slides off lands as a fan below them, not as one tall spike.
echo   7. Open one of your older saves: it keeps the snow it had, and from there the snow lives.
echo   8. Do 1-4 on a second mountain (Olympic Valley, Katahdin): nothing here is tuned to Jackson Hole.
echo   (Lakes still show snow on ice in October here: 4.09 B's lake drawing is on main and comes in when this
echo   branch merges main, after your demo.)
start "" "%GAME%"
echo.
echo   Part 3: the time-lapse, one still a face day from bare October 1 into February, in a scratch folder (your
echo   saves are not touched). It waits for a free GPU slot, then takes about 5 minutes. Press a key to start it,
echo   or close this window to skip it.
pause
if not exist "%~dp0test-results\snow-a2\lapse" mkdir "%~dp0test-results\snow-a2\lapse"
%RENDER% "%GAME%" -benchres 1920x1080 -data "%LOCALAPPDATA%\SkiAreaDesignChallenge-snowlapse" -notitle -offline -snowlapse "%~dp0test-results\snow-a2\lapse" -snowdays 45 -logFile "%~dp0test-results\snow-a2\lapse\run.log" <nul
findstr /l /c:"[SnowLapse]" "%~dp0test-results\snow-a2\lapse\run.log"
echo   Joining the stills into a movie (lapse.mp4, 0.4 s a day)...
"%UNITY%" -batchmode -nographics -projectPath "%~dp0." -executeMethod MountainPlanner.Editor.PickerLabSetup.EncodeStills -stills "%~dp0test-results\snow-a2\lapse" -pattern "snow-*.png" -hold 400 -out "%~dp0test-results\snow-a2\lapse\lapse.mp4" -quit -logFile "%~dp0test-results\snow-a2\lapse\encode.log" <nul
if exist "%~dp0test-results\snow-a2\lapse\lapse.mp4" start "" "%~dp0test-results\snow-a2\lapse\lapse.mp4"
node "%~dp0tools\snow-a2\report.mjs" "%~dp0test-results\snow-a2\report.json" "%~dp0test-results\snow-a2\lapse"
start "" "%~dp0test-results\snow-a2\report.html"
:snowlive4
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
echo.
echo   Part 4 (PR A3): the snow as its own layer on the ground. The gun whale's tests (a 20 ft stick gun's water to the cm3, the
echo   26 ft cap, its 8 m squares, three nights' whale melting in the live snow), then the game in a scratch folder
echo   (your saves are not touched), mid-winter on the opening's snow with a 3-night gun whale near the base.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~GunWhaleTests" --logger "console;verbosity=normal" <nul | findstr /l /c:"[gun whale]" /c:"Passed!" /c:"Failed" /c:"error"
echo   1. The snow is a layer on the ground: deep snow at the top and the piles under the cliffs stand up and shade as
echo      piles; snow thinner than 2 in is painted on the ground. The ground itself never moves. Contour lines (Shift+6)
echo      are the earth's: they show on the snow where the bare earth's are, and their labels stand on the snow over
echo      them; the Elev. readout is the earth's (the depth has its own line).
echo   2. F1, Skip to morning a few times: the snow settles. Lakes and ponds stay flat.
echo   3. The gun whale: the game opens looking at it from the side, on the lowest flat, open, treeless ground in
echo      the area. It is a rounded mound about 16 ft tall and 40 ft wide (the gun's model is a 26 ft ridge; the snow
echo      lives on 8 m squares, so it draws lower and broader until the fine trail grid). It is the same white as the
echo      snow round it, so look for its outline and shading. The log's [GunWhale] lines give the spot and the heights.
echo   4. Skiers and dots walk on top of the snow, not inside it; tow riders ride on it; carpet and chair riders stay
echo      on their lift. Lift towers and terminals stand on the earth with the snow piled round their bases.
echo   5. Labels, lift lines and trail lines sit on the snow; the camera never dips into it.
echo   6. Shift+1 (the Snow layer) off: the snow is gone at once and the bare earth shows; nothing moves, every tree
echo      and tower shows to its base, the skiers walk on the earth. On again: the snow is back at once.
echo   7b. Paint a new run across a cliff band (Toolbox, Trails, New): the fill reads as one band over rock and snow.
echo   7. Krummholz on deep snow near the summit: with the Snow layer on, mats (3 ft) and cushions (5 ft) are under
echo      6 ft of snow and a flag tree (10.5 ft) shows its top; with it off, all three show whole.
start "" /wait "%GAME%" -data "%LOCALAPPDATA%\SkiAreaDesignChallenge-snowlift" -notitle -snowseed -gunwhale 3 -whaleview
:snowlive5
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
echo.
echo   Part 5 (PR A3): the season to mid-winter without the drawing. Jackson Hole from bare October 1 (no seed) to
echo   February 1 in a scratch folder (your saves are not touched). The screen shows one line with the date and the
echo   progress (End cancels); then the drawing comes back, paused on February 1. Fly round, switch Shift+1, Shift+9
echo   (Snow depth) and Shift+0 (Snow conditions), and point at the ground to read the depth. Close the game when done;
echo   the log's [SimTo] lines (the real time it took, the base, the summit, the deepest cell) print here.
if not exist "%~dp0test-results\snow-a3" mkdir "%~dp0test-results\snow-a3"
start "" /wait "%GAME%" -data "%LOCALAPPDATA%\SkiAreaDesignChallenge-simto" -notitle -offline -simto 02-01 -logFile "%~dp0test-results\snow-a3\simto.log"
findstr /l /c:"[SimTo]" "%~dp0test-results\snow-a3\simto.log"
pause
goto menu

:hover426
rem 4.26 PR E (BB3, BB2; BB1 explained): a trail hover reads no ground; a groomer's card lights only its path.
chcp 65001 >nul
echo.
echo   Part 1: the hover test (no ground read, 0 bytes) and the map test, in the editor's test runner (about 2 minutes;
echo   close Unity first).
"%UNITY%" -batchmode -projectPath "%~dp0." -runTests -testPlatform EditMode -testFilter "TrailHoverTests|NetworkViewTests" -testResults "%~dp0test-results\hover426.xml" -logFile "%~dp0test-results\hover426.log"
findstr /r /c:"testcasecount=.* result=" "%~dp0test-results\hover426.xml"
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
set "HV=%LOCALAPPDATA%\SkiAreaDesignChallenge-hover426"
if exist "%HV%" rmdir /s /q "%HV%"
echo.
echo   Part 2: the drawn resort on January 15 with two groomers, in a scratch folder (your saves aren't touched). Try:
echo     - Move the pointer over the trails: each lights with its white casing at once, with no hitch.
echo     - Analysis (A), Grooming, Equipment: click a groomer. Its runs are green and its drives blue; every other
echo       run turns plain grey. Close the card: all runs take tonight's colours again.
pause
start "" "%GAME%" -data "%HV%" -notitle -offline -drawnresort -simto 01-15 -groomers 2
pause
goto menu

:garbage426
rem 4.26 PR M (BB22): two per-frame methods made a closure at every call (88 B a frame); the benchmark's garbage is 0 again.
chcp 65001 >nul
call :builddev
if not exist "%GAMEDEV%" goto done
if not exist "%BENCH%" mkdir "%BENCH%"
echo.
echo   The Development game flies the benchmark path once at High (about 4 minutes; keep the PC quiet). The line to
echo   read is "garbage": 0 B in 0 frames passes (before the fix: about 1,150,000 B in every frame).
%MEASURE% "%GAMEDEV%" %SCREEN% -quality high -laps 1 -benchmark "%BENCH%\high-dev.json" -logFile "%BENCH%\high-dev.log" <nul
findstr /l /c:" at 1920x1080" "%BENCH%\high-dev.log"
node "%~dp0tools\perf\compare.mjs" "%~dp0docs\perf\jackson-hole-5km-high-dev.json" "%BENCH%\high-dev.json"
pause
goto menu

:lines426
rem 4.26 PR N (BB4): guests keep their lane (owner 2026-11-23, option A); BB26 (2026-11-24): one winding ribbon.
chcp 65001 >nul
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
set "PD=%LOCALAPPDATA%\SkiAreaDesignChallenge-lines426"
if exist "%PD%" rmdir /s /q "%PD%"
echo.
echo   The drawn resort on January 15 in a scratch folder (your saves aren't touched). Let the clock run to about
echo   10:00, then fly low over a lift's bottom terminal: two square rows, then one ribbon as wide as the chair
echo   that eases into a curve and winds back and forth, round trees, never breaking or jumping; in a tight gap it
echo   narrows to single file and widens again. Watch a chair load with fewer than a row: the others step up their lane.
pause
start "" "%GAME%" -data "%PD%" -notitle -offline -drawnresort -simto 01-15
pause
goto menu

:pads426
rem 4.26 PR K (BB15): chair and tow terminals dug out of the snow again (owner 2026-11-22).
chcp 65001 >nul
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
set "PD=%LOCALAPPDATA%\SkiAreaDesignChallenge-pads426"
if exist "%PD%" rmdir /s /q "%PD%"
echo.
echo   The drawn resort on February 1 in a scratch folder (your saves aren't touched). Fly to any lift: its bottom
echo   and top terminals stand on clear ground, the snow rising again a few metres out; a carpet stays clear end to end.
pause
start "" "%GAME%" -data "%PD%" -notitle -offline -drawnresort -simto 02-01
pause
goto menu

:grass429
rem 4.29 PR A: trail grass (SN-35..SN-37). The rule only; PR B draws it.
chcp 65001 >nul
echo.
echo   Part 1 (.NET, about a minute): new trails, growth, winter kill, cover depth, mowing, the save.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~GrassTests|FullyQualifiedName~SaveFileTests|FullyQualifiedName~TheVersionFifteenSidecar" <nul | findstr /l /c:"Passed" /c:"Failed" /c:"error"
echo.
echo   Part 2 (.NET, a few minutes): two years, mown beside unmown.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "Name=SN37_TwoYearsMownBesideUnmown" --logger "console;verbosity=normal" <nul | findstr /l /c:"[two years]" /c:"Passed" /c:"Failed"
goto menu

:grassb429
rem 4.29 PR B: the trails' grass on the ground (SN-35), summer look only (owner 2026-11-23).
chcp 65001 >nul
echo.
echo   Part 1 (.NET, about a minute): each 8 m cell draws as the trail that owns most of it.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~TrailSnowLayoutTests" <nul | findstr /l /c:"Passed" /c:"Failed" /c:"error"
call :grassb429setup
if not exist "%GAME%" goto done
echo.
echo   1 of 3, before: mid-July, every trail the even mown stripe it always was. Close the game for the next.
pause
"%GAME%" -data "%GB%" -notitle -offline %GBARG% -season summer -plaingrass <nul
echo   2 of 3, after: each trail as the simulation has it. A trail built this year is long grass (half height):
echo   its stripe fades into the meadow beside it. Graded trails start bare and mown-short.
pause
"%GAME%" -data "%GB%" -notitle -offline %GBARG% -season summer <nul
echo   3 of 3: the trails short, long and brush in turn (the look only; nothing is saved). Short is the fresh,
echo   even stripe; long and brush turn back into the meadow beside them, like ground that was never a trail.
pause
"%GAME%" -data "%GB%" -notitle -offline %GBARG% -season summer -trailgrass 10,50,100 <nul
goto menu

:cardb429
rem 4.29 PR B: the trail card's Grass line (SN-36); Mowing is off the card (owner 2026-11-23).
chcp 65001 >nul
call :grassb429setup
if not exist "%GAME%" goto done
set "GBOUT=%~dp0test-results\p4-29b\cards"
if exist "%GBOUT%" rmdir /s /q "%GBOUT%"
echo.
echo   Part 1: the card pictures on December 15 (the list, a Covered, a Bare and a Marginal card); the log lists
echo   each card's Grass line.
start "" /wait "%GAME%" -data "%GB%" -notitle -offline %GBARG% -simto 12-15 -trailcardshots "%GBOUT%" -logFile "%~dp0test-results\p4-29b\cards.log"
findstr /l /c:"[TrailCards]" "%~dp0test-results\p4-29b\cards.log"
if exist "%GBOUT%" start "" "%GBOUT%"
echo.
echo   Part 2: the game for your hands-on check. Open a trail's card: Grass, Short, Long or Brush and the snow it
echo   needs to be Covered.
pause
"%GAME%" -data "%GB%" -notitle -offline %GBARG% <nul
goto menu

:grassb429setup
call :buildplayer
if not exist "%GAME%" exit /b 0
set "GB=%LOCALAPPDATA%\SkiAreaDesignChallenge-grass429b"
if exist "%GB%" rmdir /s /q "%GB%"
mkdir "%GB%"
set "GBPKG=%LOCALAPPDATA%\SkiAreaDesignChallenge\Resorts\920664685ffa7122"
set "GBSAVE=%LOCALAPPDATA%\SkiAreaDesignChallenge\Saves\920664685ffa7122\autosave"
set "GBARG=-drawnresort"
if exist "%GBPKG%\manifest.json" if exist "%GBSAVE%\save.json" (
    echo   Copying your Gilford map and its autosave into a scratch folder (yours are only read^)...
    robocopy "%GBPKG%" "%GB%\Gilford" /e /nfl /ndl /njh /njs /np >nul
    robocopy "%GBSAVE%" "%GB%\Saves\920664685ffa7122\autosave" /e /nfl /ndl /njh /njs /np >nul
    set "GBARG=-package "%GB%\Gilford" -opensave "%GB%\Saves\920664685ffa7122\autosave""
)
if "%GBARG%"=="-drawnresort" echo   Your Gilford save isn't here; the drawn resort opens instead.
exit /b 0

:trees427
rem 4.27: forest-grown broadleaf trees (owner 2026-11-22: narrow crowns 0.30-0.45 x height, edge trees low-branched,
rem eastern heights x1.26 with density x1.15, the same tree count as before). Terrain cache v13 rebuilds on first open.
chcp 65001 >nul
echo.
echo   Part 1 (.NET, about a minute): the forest tests (each broadleaf crown matches the tree library, crowns spaced by
echo   their own size, the same trees every time, the old conifer-crown forest kept exactly when the table is empty).
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~ForestTests" <nul | findstr /l /c:"Passed" /c:"Failed" /c:"error"
echo.
echo   Part 2: the game (rebuilding it first, a few minutes).
call :buildplayer
if not exist "%GAME%" goto done
set "TR427=%LOCALAPPDATA%\SkiAreaDesignChallenge-trees427"
if exist "%TR427%" rmdir /s /q "%TR427%"
mkdir "%TR427%"
set "TR427PKG=%LOCALAPPDATA%\SkiAreaDesignChallenge\Resorts\0cf7b7bd1e05e710"
set "TR427ARG="
if exist "%TR427PKG%\manifest.json" (
    echo   Copying your Jackson NH map into the scratch folder (yours is only read^)...
    robocopy "%TR427PKG%" "%TR427%\JacksonNH" /e /nfl /ndl /njh /njs /np >nul
    set "TR427ARG=-package "%TR427%\JacksonNH""
) else (
    echo   Your Jackson NH map isn't in the library; the demo mountain opens instead.
)
echo.
echo   1 of 3, mid-July: the hardwoods stand close with narrow crowns; trees beside the trails and the forest's edge
echo   keep their low limbs. Their crowns are still bare in every season (leaves in the game come later, Part 4). The first open rebuilds the map's tiles (cache v13), a minute or two. Close the game for the next.
pause
"%GAME%" -data "%TR427%" -notitle -offline %TR427ARG% -season summer <nul
echo   2 of 3, the same day, low over a stand: fly along a trail to see the edge trees.
pause
"%GAME%" -data "%TR427%" -notitle -offline %TR427ARG% -season summer -view -150,250,160,330,14 <nul
echo   3 of 3, the opening winter day: the bare hardwoods among the conifers.
pause
"%GAME%" -data "%TR427%" -notitle -offline %TR427ARG% <nul
goto menu

:grass428
rem 4.28: terrain-driven grass (owner 2026-11-22: "the grass is a bit too plain"; terrain driven only, no photo).
chcp 65001 >nul
echo.
echo   Part 1 (.NET, about a minute): the moisture map (a valley wetter than its ridges, the shaded side wetter, a
echo   pond's margin and a dug hollow wet, the same bytes every time) and the grass's colour by date and latitude.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~GroundMoistureTests|FullyQualifiedName~GrassSeasonTests" <nul | findstr /l /c:"Passed" /c:"Failed" /c:"error"
echo.
echo   Part 2: the game (rebuilding it first, a few minutes).
call :buildplayer
if not exist "%GAME%" goto done
set "GR428=%LOCALAPPDATA%\SkiAreaDesignChallenge-grass428"
if exist "%GR428%" rmdir /s /q "%GR428%"
mkdir "%GR428%"
set "GR428PKG=%LOCALAPPDATA%\SkiAreaDesignChallenge\Resorts\0cf7b7bd1e05e710"
set "GR428ARG="
if exist "%GR428PKG%\manifest.json" (
    echo   Copying your Jackson NH map into the scratch folder (yours is only read^)...
    robocopy "%GR428PKG%" "%GR428%\JacksonNH" /e /nfl /ndl /njh /njs /np >nul
    set "GR428ARG=-package "%GR428%\JacksonNH""
) else (
    echo   Your Jackson NH map isn't in the library; the demo mountain opens instead.
)
echo.
echo   1 of 4, before: mid-July with the old grass, one straw-green all over. Close the game for the next.
pause
"%GAME%" -data "%GR428%" -notitle -offline %GR428ARG% -season summer -plaingrass <nul
echo   2 of 4, after: the same day. Deeper green in the draws, hollows and beside water; paler, yellower patches on
echo   ridges and dry sun-facing slopes, ragged at the edges. Try a pond or dig a hollow: the grass around it greens
echo   up a second or so after the ground settles.
pause
"%GAME%" -data "%GR428%" -notitle -offline %GR428ARG% -season summer <nul
echo   3 of 4, early October: the grass turns gold, the high ground first.
pause
"%GAME%" -data "%GR428%" -notitle -offline %GR428ARG% -season summer -day 280 <nul
echo   4 of 4, the moisture map with the trees hidden: blue wet (streams, draws, valley floors, ponds), cream dry.
pause
"%GAME%" -data "%GR428%" -notitle -offline %GR428ARG% -season summer -moisturemap -noforest <nul
goto menu

:snowlook408a
rem 4.08 PR A: the fine trail snow reaches the screen (atlas and page table), Machine Made, PaintSnow whales.
chcp 65001 >nul
echo.
echo   Part 1 (.NET, about a minute): the fine tiles reach the screen's ring as the field holds them; a paint builds a
echo   machine made whale up to 26 ft and keeps the water; grooming fresh snow leaves packed powder until the third
echo   night; machine made snow thaws to wet powder; the frozen saves still open.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~SnowLookSimTests|FullyQualifiedName~SimSaveTests" --logger "console;verbosity=normal" <nul | findstr /l /c:"[paint]" /c:"[ring]" /c:"[SN-14 v4]" /c:"Passed" /c:"Failed" /c:"error"
echo.
echo   Part 2 (Unity's EditMode, a few minutes; close Unity first): the shader's lift against its CPU twin over the
echo   whale, the page table, and the skiers standing on the same surface.
"%UNITY%" -batchmode -projectPath "%~dp0." -runTests -testPlatform EditMode -testFilter "FineSnowAtlasTests|SnowLiftTests" -testResults "%~dp0test-results\snowlook408a.xml" -logFile "%~dp0test-results\snowlook408a.log"
findstr /r /c:"testcasecount=.* result=" "%~dp0test-results\snowlook408a.xml"
findstr /l /c:"[fine lift]" /c:"[skiers]" "%~dp0test-results\snowlook408a.log"
echo.
echo   Part 3: the game (rebuilding it first, a few minutes).
call :buildplayer
if not exist "%GAME%" goto done
set "SL408=%LOCALAPPDATA%\SkiAreaDesignChallenge-snowlook408"
if exist "%SL408%" rmdir /s /q "%SL408%"
echo.
echo   The drawn resort on January 15 in a scratch folder (your saves aren't touched), with a 26 ft whale of machine
echo   made snow painted on a run; the view opens on it from the side. Try:
echo     - Fly round the whale: it stands its full height on the run (it drew as a lower, broader mound before).
echo     - The Snow conditions info layer: the whale is Machine made (light blue); a run groomed once or twice is
echo       Packed powder with corduroy, Machine groomed only after the third night in a row.
echo     - Skiers and groomers on the run stand on the snow they're drawn on, the whale's slopes too.
pause
start "" "%GAME%" -data "%SL408%" -notitle -offline -drawnresort -simto 01-15 -paintwhale 26 -whaleview
pause
goto menu

:snowlook408b
rem 4.08 PR B: the snow's colour by family (C1) and corduroy that reads from far away (G1).
chcp 65001 >nul
echo.
echo   Part 1 (.NET, about a minute): fresh snow clears the corduroy, grooming makes packed powder then Machine
echo   groomed, and a save made while tonight's grooming is planned opens again (BB28).
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~SnowLookSimTests|FullyQualifiedName~GroomingTests" --logger "console;verbosity=normal" <nul | findstr /l /c:"Passed" /c:"Failed" /c:"error"
echo.
echo   Part 2 (Unity's EditMode, a few minutes; close Unity first): the corduroy's light against its C# twin (darker
echo   toward the sun, faint under a closed deck, no line between passes) and each snow type's colour step.
"%UNITY%" -batchmode -projectPath "%~dp0." -runTests -testPlatform EditMode -testFilter "CorduroyLightTests|SnowLitTests|SnowLooksTests" -testResults "%~dp0test-results\snowlook408b.xml" -logFile "%~dp0test-results\snowlook408b.log"
findstr /r /c:"testcasecount=.* result=" "%~dp0test-results\snowlook408b.xml"
findstr /l /c:"[cord]" "%~dp0test-results\snowlook408b.log"
echo.
echo   Part 3: the game (rebuilding it first, a few minutes).
call :buildplayer
if not exist "%GAME%" goto done
set "SL408B=%LOCALAPPDATA%\SkiAreaDesignChallenge-snowlook408b"
if exist "%SL408B%" rmdir /s /q "%SL408B%"
echo.
echo   The drawn resort run to January 13, the morning after a clear night's grooming, in a scratch folder (your
echo   saves aren't touched). The run takes about five minutes before the view opens. Try:
echo     - Fly to a groomed run (Snow conditions layer: Machine groomed) and look down it toward the sun from a lift's
echo       height: the corduroy shows as a darker, finer-striped ribbon, even from 150 m.
echo     - Turn so the sun is behind you: it goes almost as light as the snow beside it, as in photos.
echo     - Close up: ridges 1 1/4 in apart, the same across the whole run, no lines where two passes meet.
echo     - The snow types (packed, hard pack, icy, spring) differ by a faint colour and their shine, not textures.
pause
start "" "%GAME%" -data "%SL408B%" -notitle -offline -drawnresort -groomers 6 -simto 01-13
pause
goto menu

:moguls408
rem 4.08 B2a: moguls grown by the season (SN-17 v3) and drawn on the snow.
chcp 65001 >nul
echo.
echo   Part 1 (.NET, about a minute): moguls grow faster on steeper, softer and busier snow, slower on a groomed
echo   finish and on a wide run, fresh snow fills them (6 in halves, 12 in buries) and grooming clears every cell
echo   it works; the trail ribbon's rows run on round a bend and stay square across a traverse, and past the
echo   painted edge, each point knowing how far the edge is; the ribbon is a small table of its own (every second
echo   metre), and the moguls' directions come from its four points round a spot.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~SnowLookSimTests|FullyQualifiedName~TrailSurfaceTests" --logger "console;verbosity=normal" <nul | findstr /l /c:"Passed" /c:"Failed" /c:"error"
echo.
echo   Part 2 (Unity's EditMode, a few minutes; close Unity first): the mogul tile wraps, holds 128 round moguls
echo   staggered by the skiers' turns with soft saddles, its shadows match a brute-force march, the C# twin matches
echo   the shader, each texel knows its mogul's centre, a mogul is kept whole only where it fits, and the ribbon's
echo   points reach the GPU.
"%UNITY%" -batchmode -projectPath "%~dp0." -runTests -testPlatform EditMode -testFilter "MogulReliefTests|TrailSurfaceMapTests" -testResults "%~dp0test-results\moguls408.xml" -logFile "%~dp0test-results\moguls408.log"
findstr /r /c:"testcasecount=.* result=" "%~dp0test-results\moguls408.xml"
echo.
echo   Part 3: the game (rebuilding it first, a few minutes).
call :buildplayer
if not exist "%GAME%" goto done
set "MG408=%LOCALAPPDATA%\SkiAreaDesignChallenge-moguls408"
if exist "%MG408%" rmdir /s /q "%MG408%"
echo.
echo   The drawn resort from a new game to March 14 with the mountain open and six groomers, in a scratch folder
echo   (your saves aren't touched). Easy Street and Hidden Bowl are never groomed (a dev switch, not saved). The run
echo   takes about ten minutes before the view opens. Try:
echo     - Easy Street (its trail card says Moguls): your prototype look at real size, round soft moguls about
echo       5.75 m apart on a 45 %% pitch (closer and taller where steeper), staggered by the skiers' turns, each a
echo       little its own size, the rows bending gently; no trough shade. Fly up to a lift's height and out to 400 m.
echo     - Easy Street's edges, ends and its junctions: whole moguls, the last ones lower, then about a metre of
echo       smooth snow into the ground beside it; no mogul cut part-way and no square pattern in the field.
echo     - Pan and orbit over the field, close and from a lift's height: the moguls stay put with the snow, their
echo       shine breaks over each one, and crests and troughs move against each other as real ones do.
echo     - Hidden Bowl beside it: a younger, softer field. The groomed runs: smooth corduroy.
echo     - Wait for tonight's grooming on a run you set to Nightly: its moguls are gone in the morning.
echo     - Under a storm deck the field goes flat, as in life.
pause
start "" "%GAME%" -data "%MG408%" -notitle -offline -drawnresort -groomers 6 -groomnever "Easy Street,Hidden Bowl" -simopen -simto 03-14
pause
goto menu

:edges408
rem 4.08 C-a: snow edges (SE) and deep snow smoothing, on and off (-snowedges off, a dev switch).
chcp 65001 >nul
echo.
echo   Part 1 (Unity's EditMode, a few minutes; close Unity first): the shader's numbers match the C# twin, a deep
echo   edge sits low on the taper with a bank about as wide as the snow is deep, thin snow (2 cm and more) is a
echo   7 cm layer on the trails too, and deep snow fills a hollow while a rock taller than the snow pokes through.
"%UNITY%" -batchmode -projectPath "%~dp0." -runTests -testPlatform EditMode -testFilter "SnowEdgeTests|FineSnowAtlasTests" -testResults "%~dp0test-results\edges408.xml" -logFile "%~dp0test-results\edges408.log"
findstr /r /c:"testcasecount=.* result=" "%~dp0test-results\edges408.xml"
echo.
echo   Part 2: the game (rebuilding it first, a few minutes).
call :buildplayer
if not exist "%GAME%" goto done
set "SE408=%LOCALAPPDATA%\SkiAreaDesignChallenge-edges408demo"
echo.
echo   Four openings of the drawn resort at 1 pm in a scratch folder (your saves aren't touched); each takes a few
echo   minutes to run the season before the view opens. Close the game to go on to the next.
echo     1. Late April, edges on: the melt-out. Snow lies in patches with ragged edges and a short lip; the ground
echo        just past an edge is darker and wet; the trails break up the same way, with no straight lines or steps.
echo        Fly low over the patches and up to a lift's height; look at the lift terminal's pad by the road.
echo     2. Late April, edges off: today's look, a white wash painted on the grass.
echo     3. Mid-March, edges on: deep snow. Rocks and bumps under it are buried smooth; one taller than the snow
echo        still pokes through bare. Snowfields end with a rounded bank, not a long fade.
echo     4. Mid-March, edges off: the snow follows every bump of the ground.
pause
if exist "%SE408%" rmdir /s /q "%SE408%"
start "" /wait "%GAME%" -data "%SE408%" -notitle -offline -drawnresort -simopen -simhour 13 -simto 04-25 -view 560,480,20,60,22
if exist "%SE408%" rmdir /s /q "%SE408%"
start "" /wait "%GAME%" -data "%SE408%" -notitle -offline -drawnresort -simopen -simhour 13 -simto 04-25 -view 560,480,20,60,22 -snowedges off
if exist "%SE408%" rmdir /s /q "%SE408%"
start "" /wait "%GAME%" -data "%SE408%" -notitle -offline -drawnresort -simopen -simhour 13 -simto 03-14 -view 380,-130,30,30,30
if exist "%SE408%" rmdir /s /q "%SE408%"
start "" /wait "%GAME%" -data "%SE408%" -notitle -offline -drawnresort -simopen -simhour 13 -simto 03-14 -view 380,-130,30,30,30 -snowedges off
pause
goto menu

rem 4.31: a reopened save keeps its 1 m trail snow (BB29, BB37). A capture switch wanted the static snowpack as a seed,
rem and the save's terrain edits went to the worker as seed rectangles, which dropped the trail snow.
:reopen431
chcp 65001 >nul
echo.
echo   Part 1 (Unity's EditMode, a few minutes; close Unity first): a save's live snow is never seeded, a capture run's
echo   reopen takes every trail square back, and the old seed is shown to be what lost them.
"%UNITY%" -batchmode -projectPath "%~dp0." -runTests -testPlatform EditMode -testFilter "TrailSnowReopenTests|TS20_|TS21_" -testResults "%~dp0test-results\reopen431.xml" -logFile "%~dp0test-results\reopen431.log"
findstr /r /c:"testcasecount=.* result=" "%~dp0test-results\reopen431.xml"
echo.
echo   Part 2: the game (rebuilding it first, a few minutes).
call :buildplayer
if not exist "%GAME%" goto done
call :shelfvars
set "SDATE=02-15"
set "SNAME=jh-0215"
set "SROOT=%SHELF%\%SNAME%"
start "" /wait "%GAME%" -batchmode -nographics -shelfkey "%SHELF%\build.key" -logFile "%SHELF%\shelfkey.log"
set "STALE="
if not exist "%SROOT%\FastForward\%SNAME%.key" set "STALE=1"
if not defined STALE findstr /v /x /g:"%SROOT%\FastForward\%SNAME%.key" "%SHELF%\build.key" >nul && set "STALE=1"
if defined STALE (
  echo   The February 15 benchmark save is missing or out of date: building it first ^(several minutes^).
  call :shelfbuild %SDATE%
)
set "R431=%LOCALAPPDATA%\SkiAreaDesignChallenge-reopen431"
if exist "%R431%" rmdir /s /q "%R431%"
robocopy "%SROOT%\Saves" "%R431%\Saves" /e /njh /njs /nfl /ndl >nul
set "SSAVE="
for /d %%s in ("%R431%\Saves\*") do for /d %%t in ("%%s\*") do set "SSAVE=%%t"
if not defined SSAVE (echo   No save in %SROOT%& pause& goto menu)
echo.
echo   The save reopened with no window, as a capture opens it (-shelfcheck): this is where it lost every square.
echo   About a minute; the line should say every square came back as saved, 0 seeded again, 0 new.
powershell -NoProfile -ExecutionPolicy Bypass -Command "$p = Start-Process -FilePath '%GAME%' -ArgumentList @('-batchmode','-nographics','-data','\"%R431%\"','-notitle','-offline','-opensave','\"%SSAVE%\"','-shelfcheck','\"%SROOT%\FastForward\%SNAME%.key\"','-logFile','\"%R431%\headless.log\"') -PassThru; for ($i = 0; $i -lt 60; $i++) { Start-Sleep 3; if ((Test-Path '%R431%\headless.log') -and (Select-String -Path '%R431%\headless.log' -Pattern 'came back|didn''t come in|out of date' -Quiet)) { break } }; Start-Sleep 2; if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force }"
findstr /c:"trail snow came back" /c:"doesn't seed it" /c:"out of date" "%R431%\headless.log"
echo.
echo   Part 3: the same save in the game (a copy; the benchmark save isn't touched). It opens paused on February 15.
echo   Switch on the Snow layers and fly low over a groomed run (corduroy) and a mogul run. Then Ctrl+S and close.
pause
start "" /wait "%GAME%" -data "%R431%" -notitle -offline -opensave "%SSAVE%" -logFile "%R431%\open1.log"
findstr /c:"trail snow came back" "%R431%\open1.log"
echo.
echo   Part 4: your save again, opened with -snowseed (another switch that used to wipe it): the same corduroy
echo   and moguls where you left them. Close the game when you're done.
pause
start "" /wait "%GAME%" -data "%R431%" -notitle -offline -opensave "%SSAVE%" -snowseed -logFile "%R431%\open2.log"
findstr /c:"trail snow came back" /c:"doesn't seed it" "%R431%\open2.log"
pause
goto menu

:week410
rem 4.10: the style tile's winter week, hands-on: the eve, then the owner plays the week at a fast clock.
chcp 65001 >nul
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
set "WW410=%LOCALAPPDATA%\SkiAreaDesignChallenge-week410demo"
echo.
echo   The drawn resort from a new game to January 4 at 4 pm, the eve of the winter week, in a scratch folder (your
echo   saves aren't touched). It runs the season first, about 8 minutes, then opens paused. Six groomers work the
echo   runs; Easy Street and Hidden Bowl are never groomed (moguls); a 26 ft whale is painted on a run.
echo   Press play, then the fastest speed. Face days ahead: 34 big storm, 35 powder day, 36 bluebird, 37 storm,
echo   38 cold snap, 39 clear and cold, 40 thaw with rain then a refreeze, 41 the refrozen morning.
echo   Try Shift+0 (Snow conditions) each morning, the trail list's ratings, a night's grooming, the lift lines.
pause
if exist "%WW410%" rmdir /s /q "%WW410%"
start "" /wait "%GAME%" -data "%WW410%" -notitle -offline -drawnresort -groomers 6 -groomnever "Easy Street,Hidden Bowl" -simopen -paintwhale 26 -simhour 16 -simto 01-04 -view -500,-500,3400,320,32
pause
goto menu

:weekset410
rem 4.10: the review set. Each pass is one run (no save and reopen between: BB29), the week's own weather.
chcp 65001 >nul
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
set "WWR=%~dp0test-results\p4-10"
set "WWD=%LOCALAPPDATA%\SkiAreaDesignChallenge-week410"
set "WWFLAGS=-notitle -offline -nohud -quality high %SCREEN% -drawnresort -groomers 6 -groomnever "Easy Street,Hidden Bowl" -simopen -viewearth"
if not exist "%WWR%" mkdir "%WWR%"
echo.
echo   1/4 The season scan (no window, seconds): %WWR%\scan\days.csv
if exist "%WWD%" rmdir /s /q "%WWD%"
"%GAME%" -batchmode -nographics -data "%WWD%" -notitle -offline -drawnresort -weekscan "%WWR%\scan" -logFile "%WWR%\scan.log" <nul
echo   2/4 The week's pictures (about 45 minutes): %WWR%\shots
if exist "%WWD%" rmdir /s /q "%WWD%"
%RENDER% "%GAME%" -data "%WWD%" %WWFLAGS% -paintwhale 26 -simto 01-04 -winterweek "%~dp0tools\style-tile\winter-week.txt" "%WWR%\shots" -logFile "%WWR%\shots.log" <nul
echo   3/4 The lake freezing (about 15 minutes): %WWR%\lake
if exist "%WWD%" rmdir /s /q "%WWD%"
%RENDER% "%GAME%" -data "%WWD%" %WWFLAGS% -simto 11-28 -winterweek "%~dp0tools\style-tile\winter-week-lake.txt" "%WWR%\lake" -logFile "%WWR%\lake.log" <nul
echo   4/4 The movie (about 45 minutes, then encoded): %WWR%\movie\week.mp4
if exist "%WWD%" rmdir /s /q "%WWD%"
%MEASURE% "%GAME%" -data "%WWD%" %WWFLAGS% -paintwhale 26 -simto 01-04 -winterweek "%~dp0tools\style-tile\winter-week.txt" "%WWR%\movie" -weekmovie -logFile "%WWR%\movie.log" <nul
"%UNITY%" -batchmode -nographics -projectPath "%~dp0." -executeMethod MountainPlanner.Editor.PickerLabSetup.EncodeMovies -movies "%WWR%\movie" -quit -logFile "%WWR%\movie\encode.log" <nul
if exist "%WWD%" rmdir /s /q "%WWD%"
start "" "%WWR%"
goto done

:wells408
rem 4.08 C-b: tree wells (TW), on and off (-treewells off, a dev switch).
chcp 65001 >nul
echo.
echo   Part 1 (Unity's EditMode, a few minutes; close Unity first): the shader's numbers match the C# twin, a well
echo   is a flat floor out to 30 %% of the crown with walls to its edge, at least 40 cm deep and at most 1.5 m, its
echo   floor keeping 10 cm of snow, and the near-camera window moves in 32 m steps.
"%UNITY%" -batchmode -projectPath "%~dp0." -runTests -testPlatform EditMode -testFilter "TreeWellsTests|SnowEdgeTests" -testResults "%~dp0test-results\wells408.xml" -logFile "%~dp0test-results\wells408.log"
findstr /r /c:"testcasecount=.* result=" "%~dp0test-results\wells408.xml"
echo.
echo   Part 2: the game (rebuilding it first, a few minutes).
call :buildplayer
if not exist "%GAME%" goto done
set "TW408=%LOCALAPPDATA%\SkiAreaDesignChallenge-wells408demo"
echo.
echo   Three openings of the drawn resort at 1 pm in a scratch folder (your saves aren't touched); each takes a few
echo   minutes to run the season before the view opens. Close the game to go on to the next.
echo     1. February 20, wells on: deep snow. Each tree stands in a bowl, its floor in a cool blue shade; fly
echo        low round a few trunks, then up to a lift's height. Wells show within about 150 m of the camera.
echo     2. February 20, wells off: the snow runs flat up to every trunk.
echo     3. Mid-March, wells on: shallower snow under the trees, shallower wells, never down to bare earth.
pause
if exist "%TW408%" rmdir /s /q "%TW408%"
start "" /wait "%GAME%" -data "%TW408%" -notitle -offline -drawnresort -simopen -simhour 13 -simto 02-20 -view 640,470,30,30,30
if exist "%TW408%" rmdir /s /q "%TW408%"
start "" /wait "%GAME%" -data "%TW408%" -notitle -offline -drawnresort -simopen -simhour 13 -simto 02-20 -view 640,470,30,30,30 -treewells off
if exist "%TW408%" rmdir /s /q "%TW408%"
start "" /wait "%GAME%" -data "%TW408%" -notitle -offline -drawnresort -simopen -simhour 13 -simto 03-14 -view 380,-130,30,30,30
pause
goto menu

:tests426
rem 4.26 PR H (BB8, BB9, BB10): steady weather allocation tests, faster orographic reads, EditMode tests before a push.
chcp 65001 >nul
echo.
echo   Part 1 (.NET, about a minute): the weather allocation tests (least of three runs: 6152 B with and without the
echo   weather), the batch read under 250 ms and the snow's read under 350 ms, and the fast orographic factor equal to
echo   the 64-bit rule at every cell.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~TheWeatherAllocatesNothing|FullyQualifiedName~TheWeatherOverTheMapAllocatesNothing|FullyQualifiedName~TheStaticInputsFitTheirBudgets|FullyQualifiedName~TheFastOrographicFactorIsTheRulesNumber" --logger "console;verbosity=normal" <nul | findstr /l /c:"four face days" /c:"read of" /c:"Passed" /c:"Failed" /c:"error"
echo.
echo   Part 2 (Unity's Mono, about a minute; close Unity first): the same budget test where it was 288-300 ms.
"%UNITY%" -batchmode -projectPath "%~dp0." -runTests -testPlatform EditMode -testFilter "TheStaticInputsFitTheirBudgets|TheWeatherAllocatesNothing" -testResults "%~dp0test-results\tests426.xml" -logFile "%~dp0test-results\tests426.log"
findstr /r /c:"testcasecount=.* result=" "%~dp0test-results\tests426.xml"
echo.
echo   Part 3: which EditMode and Core fixtures the pre-push hook would run for this branch (list only; opt in to the
echo   hook with: git config core.hooksPath tools/git-hooks).
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\release\editmode-affected.ps1" -ListOnly
pause
goto menu

:towers426
rem 4.26 PR C (BB16, BB18): towers planned in line with the rest; a tower drag in Edit lift.
chcp 65001 >nul
echo.
echo   Part 1: the tower test over the Jackson Hole fan of 32 lines (FGQ-4 and D6): each line's tower heights, how far
echo   a tower beside a station tower stands above its neighbours (34 ft at worst, was 60), and the 80 ft towers.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~TowerApproachTests" --logger "console;verbosity=normal" <nul | findstr /l /c:"lines:" /c:"Passed" /c:"Failed" /c:"error"
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
set "TW=%LOCALAPPDATA%\SkiAreaDesignChallenge-towers426"
if exist "%TW%" rmdir /s /q "%TW%"
echo.
echo   Part 2: the drawn resort in a scratch folder (your saves aren't touched). Try:
echo     - New lift over a crest down to a lower top, or up a steep start: the towers near each terminal stand about
echo       as tall as the rest, with an extra tower where one tall one used to be.
echo     - Edit lift on a built lift, then drag a tower along the line: it follows the mouse at once; the rope and
echo       the chairs catch up a moment later.
pause
start "" "%GAME%" -data "%TW%" -notitle -offline -drawnresort
pause
goto menu

:crashnotice
rem 4.26 PR A (BB20): one crash marker per session, so a second copy or a tool run is never taken for a crash.
chcp 65001 >nul
echo.
echo   Part 1: the crash marker's tests (a second copy at the same time, a reused process id, the old marker).
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~ProblemReportTests" --logger "console;verbosity=normal" <nul | findstr /l /c:"Passed" /c:"Failed" /c:"error"
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
set "CN=%LOCALAPPDATA%\SkiAreaDesignChallenge-crashnotice"
if exist "%CN%" rmdir /s /q "%CN%"
echo.
echo   Part 2: two copies of the game open now, in a scratch folder (your saves aren't touched). Close both with
echo   the window's close box, then press a key: the game opens again and should NOT ask about a crash.
start "" "%GAME%" -data "%CN%" -offline
start "" "%GAME%" -data "%CN%" -offline
pause
start "" /wait "%GAME%" -data "%CN%" -offline
echo.
echo   Part 3: one copy opens and is ended in 20 seconds as a crash would end it. The next start asks once
echo   whether to send a report; the start after that asks nothing.
powershell -NoProfile -Command "$p = Start-Process -FilePath $env:GAME -ArgumentList '-data',('\"' + $env:CN + '\"'),'-offline' -PassThru; Start-Sleep 20; Stop-Process -Id $p.Id -Force"
start "" /wait "%GAME%" -data "%CN%" -offline
start "" "%GAME%" -data "%CN%" -offline
pause
goto menu

:typing
rem 4.26 PR B (BB12, BB13, BB14, BB5, BB6): typing in every name field, the New and Edit trail names, a blank plate.
chcp 65001 >nul
echo.
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
set "TY=%LOCALAPPDATA%\SkiAreaDesignChallenge-typing"
set "TYOUT=%~dp0test-results\typing"
if exist "%TY%" rmdir /s /q "%TY%"
if not exist "%TYOUT%" mkdir "%TYOUT%"
echo   Part 1: the game renames the New trail window, a trail card, Edit trail, a lift card and its # by itself,
echo   checking each field opens on a click, takes the typing, keeps the camera and tools still, and closes on Enter.
start "" /wait "%GAME%" -data "%TY%" -notitle -offline -drawnresort -typecheck "%TYOUT%\typing.txt" -logFile "%TYOUT%\typing.log"
type "%TYOUT%\typing.txt"
echo.
echo   Part 2: the drawn resort for your hands-on check (scratch folder). Try:
echo     - Toolbox, Trail: click the name in the window's title and type a new one; Enter keeps it.
echo     - Open a trail's card, click its name, rename it. Then Edit: rename it in the Edit trail window too.
echo     - Open a lift's card, click #, press Enter with it blank: the # stays. Type 7: it reads 7.
echo     - Type names with W, A, S, D, Q, E and Shift in them: the camera and the tools stay still.
echo     - Hover the Ride button (Ride this lift) and the greyed Analysis tabs (in player words).
echo     - New lift: the towers start Leaned. Trail or a terrain brush: hold Ctrl and turn the wheel to size it.
pause
start "" "%GAME%" -data "%TY%" -notitle -offline -drawnresort
pause
goto menu

:trailcards
rem 4.07 B2: the trail card's snow and switch.
chcp 65001 >nul
echo.
echo   Part 1: the new tests (the snapshot's per-trail snow byte, the switch's reason).
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~TrailSnowWorldTests.B2_" --logger "console;verbosity=normal" <nul | findstr /l /c:"Passed" /c:"Failed" /c:"error"
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
set "TC=%LOCALAPPDATA%\SkiAreaDesignChallenge-trailcards"
set "TCOUT=%~dp0test-results\snow-b2"
if not exist "%TCOUT%" mkdir "%TCOUT%"
echo.
echo   Part 2: the drawn resort to December 15 in a fresh scratch folder, saved as "Trail cards", then it quits.
if exist "%TC%" rmdir /s /q "%TC%"
start "" /wait "%GAME%" -data "%TC%" -notitle -offline -drawnresort -simto 12-15 -savequit "Trail cards" -logFile "%TCOUT%\save.log"
set "TCSAVE="
for /d %%D in ("%TC%\Saves\*") do for /d %%E in ("%%D\save-*") do set "TCSAVE=%%E"
if not defined TCSAVE echo   The save wasn't written; see test-results\snow-b2\save.log
if not defined TCSAVE goto trailcardsend
echo   Part 3: that save reopened for the pictures: the list, a Covered, a Bare and a Marginal card, one closed by you.
if exist "%TCOUT%\cards" rmdir /s /q "%TCOUT%\cards"
start "" /wait "%GAME%" -data "%TC%" -notitle -offline -opensave "%TCSAVE%" -simto 12-15 -trailcardshots "%TCOUT%\cards" -logFile "%TCOUT%\cards.log"
findstr /l /c:"[TrailCards]" "%TCOUT%\cards.log"
if exist "%TCOUT%\cards" start "" "%TCOUT%\cards"
echo.
echo   Part 4: the game on that save (paused at December 15). Try:
echo     - Analysis (Tab), Trails: Conditions reads Covered, Marginal or Bare with the rating; filter it by Marginal.
echo       Status says why a trail is closed: no snow, by you, not ready, or no lift.
echo     - Open a Bare trail's card: Closed, no snow. Pick Open: it stays closed, Bare closes it.
echo     - Open a Covered trail's card and pick Closed: Closed by you at once, and the guests leave it. Ctrl+Z
echo       takes it back to Auto.
echo     - Pick Open on a Marginal trail that isn't open yet. Ctrl+S, quit: the game opens the save again.
echo     - Clouds: open Analysis or the Toolbox and they fade away; Analysis, Weather keeps them, closing brings them back.
pause
start "" /wait "%GAME%" -data "%TC%" -notitle -offline -opensave "%TCSAVE%"
echo   Reopening the save: the switches you set should be as you left them.
start "" "%GAME%" -data "%TC%" -notitle -offline -opensave "%TCSAVE%"
:trailcardsend
pause
goto menu

:trailsnow
rem 4.07 B1 part 2: the trails' fine snow (2a), readiness (2b), the switch and the save (2c).
chcp 65001 >nul
echo.
echo   Part 1: the trail snow's tests (the snow, the switch, the codec and the save).
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~TrailSnowWorldTests|FullyQualifiedName~FineSnowTests|FullyQualifiedName~TrailSnowLayoutTests|FullyQualifiedName~FineSnowCodecTests|FullyQualifiedName~TrailSwitchTests|FullyQualifiedName~SimSaveTests" --logger "console;verbosity=normal" <nul | findstr /l /c:"[" /c:"Passed" /c:"Failed" /c:"error"
echo.
echo   Part 2: the charts' numbers (TS90), then the charts.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~TS90_WriteTheReportData" <nul | findstr /l /c:"Passed" /c:"Failed" /c:"error"
python "%~dp0tools\snow-trails\charts.py" "%~dp0test-results\snow-b2a"
start "" "%~dp0test-results\snow-b2a\demo\1-thaw.png"
start "" "%~dp0test-results\snow-b2a\demo\2-one-night.png"
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
set "TS=%LOCALAPPDATA%\SkiAreaDesignChallenge-trailsave"
echo.
echo   Part 3: the save check in a fresh scratch data folder (your saves aren't touched). Run 1: the drawn resort to
echo   December 15 (a few minutes, no drawing), saved as "Trail snow check", then it quits.
if exist "%TS%" rmdir /s /q "%TS%"
start "" /wait "%GAME%" -data "%TS%" -notitle -offline -drawnresort -simto 12-15 -savequit "Trail snow check" -logFile "%~dp0test-results\snow-b2a\save-1.log"
set "TSAVE="
for /d %%D in ("%TS%\Saves\*") do for /d %%E in ("%%D\save-*") do set "TSAVE=%%E"
if not defined TSAVE echo   The save wasn't written; see test-results\snow-b2a\save-1.log
if not defined TSAVE goto trailsnowend
echo   Run 2: that save reopened (the clock waits for the trail layout, then the board is logged again).
start "" /wait "%GAME%" -data "%TS%" -notitle -offline -opensave "%TSAVE%" -simto 12-15 -logFile "%~dp0test-results\snow-b2a\save-2.log"
echo.
echo   Run 1, saved:
findstr /l /c:"[SimTo] saved" /c:"[TrailBoard]" "%~dp0test-results\snow-b2a\save-1.log"
echo   Run 2, reopened: "restored the save's state" and "trail snow came back", never "couldn't be read":
findstr /l /c:"[Simulation] restored" /c:"couldn't be read" /c:"didn't read" /c:"trail snow came back" /c:"[TrailBoard]" "%~dp0test-results\snow-b2a\save-2.log"
powershell -NoProfile -Command "$b = { param($f) $l = Get-Content $f; $i = ($l | Select-String -SimpleMatch '[TrailBoard]' | Select-Object -Last 1).LineNumber; if (-not $i) { return @() }; $o = @($l[$i - 1]); for ($k = $i; $k -lt $l.Count -and $l[$k].StartsWith('  '); $k++) { $o += $l[$k] }; $o }; $a = & $b '%~dp0test-results\snow-b2a\save-1.log'; $c = & $b '%~dp0test-results\snow-b2a\save-2.log'; if ($a.Count -gt 1 -and -not (Compare-Object $a $c)) { '  The two trail boards match, line for line (' + ($a.Count - 1) + ' trails).' } else { '  The trail boards DIFFER (or one is missing): compare save-1.log and save-2.log.' }"
echo.
echo   Part 4: the game on that save (paused at December 15). Try:
echo     - I (info layers), Snow conditions: the groomed runs are still there.
echo     - Click a trail on the map: its card's Open row has Auto, Open, Closed. Closed shuts it at once; Open opens
echo       a Marginal trail, never a Bare one. Ctrl+Z takes it back.
echo     - Ctrl+S, then quit: the game opens the save again, and the switches you set are as you left them.
pause
start "" /wait "%GAME%" -data "%TS%" -notitle -offline -opensave "%TSAVE%"
echo   Reopening the save: check the switches came back (each trail's card, on the trails you set).
start "" "%GAME%" -data "%TS%" -notitle -offline -opensave "%TSAVE%"
:trailsnowend
pause
goto menu

:snowpillows
rem 4.07 PR A1 (tools/snow-pillows/README.md): the snow energy's rule tests, then the pillow check and its report.
chcp 65001 >nul
echo.
echo   Part 1: the snow energy's rule tests.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~SnowEnergyTests" --logger "console;verbosity=normal" <nul | findstr /l /c:"[" /c:"Passed" /c:"Failed" /c:"error"
echo   SN-15 ran above ([powder] lines): your powder-by-aspect table stays the game's rule; the physics keeps its pattern
echo   (warmest powder day falls north to south down both sides, the spread within 3 °F of yours).
echo.
echo   Part 2: six snow pillows, 20 winters each (about five minutes). A missed pass mark is listed, not hidden.
set "MP_SNOW_SITE="
set "MP_SNOW_TAG=run"
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~SnowPillowTests" --logger "console;verbosity=normal" <nul | findstr /l /c:"[snow]" /c:"error"
set "MP_SNOW_TAG="
echo.
echo   Part 3: natural snow through the season at all seven sites, 20 seasons each (about two minutes).
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~SnowSeasonReportTests" --logger "console;verbosity=normal" <nul | findstr /l /c:"[season]" /c:"error"
node "%~dp0tools\snow-pillows\report.mjs" "%~dp0test-results\snow-pillows\run.json"
start "" "%~dp0test-results\snow-pillows\run.html"
pause
goto menu

:weatherlab
rem 4.05 Weather Lab (tools/weather-lab/README.md): sample seasons of every site from the frozen rows, as a web page.
chcp 65001 >nul
echo Builds the lab's data (every site's 20 sample seasons, 200 for the range, the real winters), then the page.
dotnet test "%~dp0tools\domain-tests\Tests" --filter "FullyQualifiedName~WeatherLabTests" --logger "console;verbosity=normal" <nul | findstr /c:"done" /c:"Weather Lab" /c:"Passed" /c:"Failed" /c:"error"
node "%~dp0tools\weather-lab\build.mjs"
if exist "%~dp0test-results\weather-lab\index.html" start "" "%~dp0test-results\weather-lab\index.html"
echo To compare a later change against this run, keep test-results\weather-lab\baseline.json; to re-pin it, run
echo   node tools\weather-lab\build.mjs --pin
pause
goto menu

:liftops
rem 4.11 PR A: lift operations (p4-02 LO-01..LO-13): lines, boarding, waits, hours, schedules, the way down, wind holds.
chcp 65001 >nul
dotnet test "%~dp0tools\domain-tests\Tests" --filter "FullyQualifiedName~LiftOpsTests|FullyQualifiedName~SimSaveTests|FullyQualifiedName~SimWorldTests" <nul
if errorlevel 1 goto done
call :buildplayer
if not exist "%GAME%" goto done
echo.
echo Open the Jackson Hole demo area or a save with two built lifts and a trail down from each (Tab: Analysis, Lifts):
echo   1. Before Day 1 every built lift reads Closed in Status and Wait reads "-". F1, Mountain: closed (now open), then
echo      Skip to morning: the next morning the lifts read Scheduled until 8:30, then Open; built trails an open lift
echo      reaches read Open too (Analysis, Trails). A lift whose top has no trail down stays Closed.
echo   2. F1, "+300 in line": the first lift's Wait reads "300 - 7:30" at 1x (its card: "300 in line - 7:30").
echo      Press 2, 3, 4 (2x, 4x, 8x): the wait in real time halves each time. Space: it counts down as chairs load.
echo   3. F1, Feeder: 40/min (the quad's rated 2,400 an hour): the line stays short all day.
echo   4. F1, Gust: 40 mph: within the hour a detachable goes On hold and its chairs stop; a fixed grip keeps running.
echo      Gust: 60 mph holds the fixed grips too. Gust: weather (calm): each runs again after a full calm hour.
echo   5. F1, Daily (the first lift's schedule) to Peak days only: on a weekday it reads Closed and its chairs stay
echo      parked; on a weekend day it opens. Ctrl+Z puts it back.
echo   6. At 4:15 (last chair) no one joins a line; the line keeps boarding until 4:30, when the ropes stop, every lift
echo      reads Closed and whoever is still in line goes home. The closing toast and F1 show the day's rides.
echo   7. Save and reopen mid-day: the line, the hold and the wait come back as they were. An older save opens with no lines.
start "" "%GAME%" -snowseed
goto menu

:guests
rem 4.12: guests v1 (p4-02 GU-01..GU-18): a crowd that arrives, chooses, queues, rides, skis and goes home.
chcp 65001 >nul
dotnet test "%~dp0tools\domain-tests\Tests" --filter "FullyQualifiedName~GuestsTests|FullyQualifiedName~GuestScaleTests|FullyQualifiedName~LiftOpsTests|FullyQualifiedName~SimSaveTests" <nul
if errorlevel 1 goto done
call :buildplayer
if not exist "%GAME%" goto done
rem The headless day: the demand stack, the ledger, the reasons, the reputations and the tick's cost.
"%GAME%" -batchmode -nographics -simguests "%~dp0test-results\p4-12\guests-day.txt" <nul
if exist "%~dp0test-results\p4-12\guests-day.txt" type "%~dp0test-results\p4-12\guests-day.txt"
echo.
echo The game opens on the title: Continue or Load Area opens ANY mountain and ANY save of your own - Mount Katahdin,
echo Kearsarge, Gilford, the Jackson Hole demo - as long as it has a built lift with a trail down from it. Nothing
echo below is tuned to one site. Then Tab for Analysis; F1 opens the developer panel, the stand-in until 4.17's tab.
echo   1. F1, Mountain: closed (now open), then Skip to morning. From 8:30 the crowd arrives: F1's Guests rows count
echo      them by state (on the way, deciding, in line, riding, skiing) and the Lifts list's Wait fills in on its own.
echo   2. Analysis, Trails: Popularity reads "-" until the first skier, then fills with each trail's share of the
echo      busiest (0-100); the Lifts list's Popularity does the same for boardings. Sort and filter by it.
echo   3. F1's Demand line: the day's crowd archetype by archetype, with every factor that made it (reputation, day
echo      type, snow, powder, forecast) and the lift and terrain capacity beside it. Powder and forecast move with
echo      the weather (4.05 PR C): above 1.00 on a powder morning, below on a forecast rain day.
echo   4. F1, "+25 beginner": twenty-five beginners appear at a base. Watch them: they take the green runs and never a
echo      black, and they never ride a lift whose top has no green way down.
echo   5. F1, "Watch a skier": its band, ability, party, laps, wait and satisfaction, the factors behind its last
echo      choice, and the last few segments of its day. "Stop watching" lets it go. Selecting changes nothing.
echo   6. Draw over a trail with skiers on it and delete it (Ctrl+Z puts it back): nobody vanishes; those on it finish
echo      on the ground and choose again. F1's arrived / left / went home always add up.
echo   7. At 4:15 (last chair) nobody joins a line; by 4:30 the hill is clear and the day report counts the day.
echo      Skip to morning: the reputations have moved and tomorrow's demand with them.
echo   8. If nobody skis, F1's Network row says why in words: how many places there are to arrive at (every built
echo      lift's bottom), and for each colour how much of the mountain it can ski home from. A colour with nothing it
echo      may ski is turned away at the gate - that is GU-05, not a bug.
echo   9. Do 1-3 again on a second mountain (another of your saves), to see none of it is tuned to one site.
start "" "%GAME%" -snowseed
goto menu

:guestsonscreen
rem Guests Engine v0.1 (4.13 PR B): the guests on screen (dots, lift lines, the skier card, Follow, steepness by ability).
chcp 65001 >nul
dotnet test "%~dp0tools\domain-tests\Tests" --filter "FullyQualifiedName~GuestsOnScreenTests|FullyQualifiedName~GuestsTests" <nul
if errorlevel 1 goto done
call :buildplayer
if not exist "%GAME%" goto done
echo.
echo Open any mountain or save of your own with a built lift and a trail down from it (Katahdin, Kearsarge, the demo).
echo   1. F1, Mountain: closed (now open), then Skip to morning, then 4 for 8x. From 8:30 the crowd arrives as dots:
echo      green, blue, black, and red for experts. They ski down the runs in their lanes and stand on the snow.
echo   2. Zoom to a lift's bottom. Its line is as wide as the chair (a double two, a quad four, a carpet one) and
echo      folds back and forth behind the terminal. It grows as skiers join and steps forward a row as each chair
echo      leaves. It keeps to open snow where there is some, and never stands on a run, under a lift or in a
echo      terminal. F1, "+25 beginner" a few times makes a long line quickly. However long it gets, everyone stands
echo      in it (demo findings 1-2): a fold that meets a tree turns round it, a line boxed in by forest strings out
echo      single file through a gap and folds again beyond, and with no open snow near it folds on over the trees
echo      at its lift (partly hidden by them). A skier joining the back gets there in a second or two; nobody
echo      stands in a loose pile or drifts across the snow. Click a far dot in a long line: its card says
echo      its place (say 151st) and it stands in a row. At the end of the day the Turtle T-bar's line stands in rows. Chair riders are hidden (the chairs ride empty); T-bar and carpet riders show.
echo   3. An expert on a green zooms past; a beginner on a blue goes a bit slower (confidence, Pacing v4).
echo      Steepness by ability (GU-10 v3): on the steepest blue, follow a blue dot, then a black or red one. The blue
echo      one slows and zig-zags across the headwall; the black and red ones speed up. On the flat runout below
echo      everyone coasts alike. A green dot on a steep stretch of a green snowploughs and traverses the same way.
echo   4. Hover a dot: it grows. Click it, zoomed right in too: the click lands on the dot (finding 3); a drag
echo      still moves the camera. The skier card opens where the lift card
echo      does - Now ("In line at Summit Quad - 12th - ~1:45", "Skiing Moose Run", "Riding ... (time compressed)"),
echo      Today (lap, wait), Mood, Why, and its last runs. The selected dot has a white ring.
echo   5. Follow: the camera keeps the skier in the middle. Orbit (middle drag, Q/E) and zoom still work and keep
echo      following; a pan (right drag or WASD) lets go. On a chair the camera glides up the line with it.
echo   6. Next skier picks another; Next in this line (only while in a line) steps back one place. Esc or the X closes.
echo   7. Space pauses: every dot stops at once, and you can still click and read cards. Space again goes on.
echo   8. When a followed skier goes home the card says so and the camera stays where it was.
echo   9. Do 1-2 on a second mountain, to see none of it is tuned to one site.
start "" "%GAME%" -snowseed
goto menu

:guestbench
rem Guests Engine v0.1 (4.13 PR C2): task 4.13's exit (3,000 dots within the frame budget; pause and selection p95 at
rem most 100 ms) as a run anyone can repeat, the dots' headroom, and the skier-model proof (owner 2026-11-09: a proof only).
chcp 65001 >nul
set "GB=%~dp0test-results\p4-13\bench"
set "PERF=%~dp0docs\perf\jackson-hole-5km"
set "GBCHOICE="
echo.
echo   1  Everything, hands-off (about 55 minutes; the game builds first if it needs to)
echo   2  The guest benchmark and click/pause timing only (about 20 minutes)
echo   3  The skier-model proof only (about 25 minutes)
echo   4  Look at the stand-in figures yourself (the drawn resort with -skierproof)
set /p "GBCHOICE=Choose: "
if "%GBCHOICE%"=="4" goto guestbenchlook
call :buildplayer
if not exist "%GAME%" goto done
if not exist "%GB%" mkdir "%GB%"
if "%GBCHOICE%"=="3" goto guestbenchproof
call :builddev
if not exist "%GAMEDEV%" goto done
for %%Q in (high medium) do (
  echo Benchmark at %%Q with 3,000 skiers on the drawn resort ^(about 6 minutes^)...
  %MEASURE% "%GAME%" %SCREEN% -quality %%Q -drawnresort -guests 3000 -benchmark "%GB%\%%Q.json" -logFile "%GB%\%%Q.log" <nul
)
echo Benchmark at high with 3,000 skiers, the Development game: exact garbage and memory ^(about 4 minutes^)...
%MEASURE% "%GAMEDEV%" %SCREEN% -quality high -laps 1 -drawnresort -guests 3000 -benchmark "%GB%\high-dev.json" -logFile "%GB%\high-dev.log" <nul
echo Click and pause timing: 200 clicks on dots, 50 pauses ^(about 4 minutes^)...
%MEASURE% "%GAME%" %SCREEN% -quality high -drawnresort -pickbench "%GB%\pick.json" -logFile "%GB%\pick.log" <nul
echo.
for %%R in (high medium high-dev) do findstr /l /c:" at 1920x1080" "%GB%\%%R.log"
findstr /l /c:"[PickBench]" "%GB%\pick.log"
findstr /l /c:"[Traffic] bench end" "%GB%\high.log"
node "%~dp0tools\perf\compare.mjs" "%PERF%-high-drawn-guests.json" "%GB%\high.json"
node "%~dp0tools\perf\compare.mjs" "%PERF%-medium-drawn-guests.json" "%GB%\medium.json"
node "%~dp0tools\perf\compare.mjs" "%PERF%-high-dev-drawn-guests.json" "%GB%\high-dev.json"
if "%GBCHOICE%"=="2" goto guestbenchend
:guestbenchproof
if not exist "%GB%\high.json" (
  echo The dots-only run at high first, to compare the proof with ^(about 6 minutes^)...
  %MEASURE% "%GAME%" %SCREEN% -quality high -drawnresort -guests 3000 -benchmark "%GB%\high.json" -logFile "%GB%\high.log" <nul
)
echo Headroom: 11,000 dots at high ^(copies of the skiers on runs, render only; about 6 minutes^)...
%MEASURE% "%GAME%" %SCREEN% -quality high -drawnresort -guests 3000 -dotstress 11000 -benchmark "%GB%\dots-11000.json" -logFile "%GB%\dots-11000.log" <nul
echo The skier-model proof at 3,000: stand-ins by distance ^(1,500 / 400 / 80 triangles^)...
%MEASURE% "%GAME%" %SCREEN% -quality high -drawnresort -guests 3000 -skierproof lod -benchmark "%GB%\proof-lod-3000.json" -logFile "%GB%\proof-lod-3000.log" <nul
echo The skier-model proof at 3,000, the worst case: every stand-in at 1,500 triangles...
%MEASURE% "%GAME%" %SCREEN% -quality high -drawnresort -guests 3000 -skierproof lod0 -benchmark "%GB%\proof-lod0-3000.json" -logFile "%GB%\proof-lod0-3000.log" <nul
echo The skier-model proof at 11,000: stand-ins by distance...
%MEASURE% "%GAME%" %SCREEN% -quality high -drawnresort -guests 3000 -dotstress 11000 -skierproof lod -benchmark "%GB%\proof-lod-11000.json" -logFile "%GB%\proof-lod-11000.log" <nul
echo The crowd close up: the camera parks over the busiest line at 25, 60 and 150 m, 15 s each, dots then stand-ins...
for %%P in (dots lod lod0) do (
  if "%%P"=="dots" (
    %MEASURE% "%GAME%" %SCREEN% -quality high -drawnresort -guests 3000 -proofhold "%GB%\hold-%%P.json" -logFile "%GB%\hold-%%P.log" <nul
  ) else (
    %MEASURE% "%GAME%" %SCREEN% -quality high -drawnresort -guests 3000 -skierproof %%P -proofhold "%GB%\hold-%%P.json" -logFile "%GB%\hold-%%P.log" <nul
  )
)
echo.
for %%R in (high dots-11000 proof-lod-3000 proof-lod0-3000 proof-lod-11000) do findstr /l /c:" at 1920x1080" "%GB%\%%R.log"
for %%P in (dots lod lod0) do findstr /l /c:"[ProofHold]" "%GB%\hold-%%P.log"
for %%R in (proof-lod-3000 proof-lod0-3000 proof-lod-11000) do findstr /l /c:"[SkierProof]" "%GB%\%%R.log"
echo Against the dots-only run at 3,000 (the same session):
for %%R in (dots-11000 proof-lod-3000 proof-lod0-3000 proof-lod-11000) do node "%~dp0tools\perf\compare.mjs" "%GB%\high.json" "%GB%\%%R.json"
:guestbenchend
echo.
echo Every run's numbers, log and leg pictures are in %GB%. The frame budget is 20 ms at p95.
start "" "%GB%"
goto done

:guestbenchlook
call :buildplayer
if not exist "%GAME%" goto done
echo.
echo The drawn resort opens with -skierproof: every skier within 250 m of the camera is a grey stand-in figure
echo (a placeholder to measure the cost, not art; the jacket shows its ability colour), dots beyond.
echo   1. F1, Mountain: closed (now open), Skip to morning, then 4 for 8x until about 10, then 1 for 1x.
echo   2. Fly down to a busy run and a lift base: figures face the way they ski, stand in the lines, and become dots
echo      past 250 m. Up close (under 30 m) they are 1,500 triangles, to 100 m 400, to 250 m 80.
echo   3. Close the game when you've seen enough.
start "" "%GAME%" -snowseed -notitle -drawnresort -skierproof lod
goto menu

:traffic
rem Guests Engine v0.1 (4.13 PR C): SN-31, the Traffic info layer - where the guests skied and where they waited.
chcp 65001 >nul
dotnet test "%~dp0tools\domain-tests\Tests" --filter "FullyQualifiedName~SN31" <nul
if errorlevel 1 goto done
call :buildplayer
if not exist "%GAME%" goto done
echo.
echo Open any mountain or save of your own with built lifts and trails (Katahdin, Kearsarge, the demo).
echo   1. F1, Mountain: closed (now open), then Skip to morning, then 4 for 8x. Let the crowd come in until about 11.
echo   2. Shift+5 (or Layers, Traffic). The ground goes dark, as in the Network view, and every run is coloured by
echo      how crowded it is: skiers an hour per 100 ft of its width, Quiet blue to Packed red. Walking paths are thin
echo      and grey. The dots fade back so the colours read; a selected or hovered dot stays bright.
echo   3. Lifts are coloured by how full their chairs ran in the last hour. A circle at each lift's bottom grows with its
echo      line, and "42 - 1:45" beside it is the line and the wait. F1, "+25 beginner" a few times: a beginner lift's
echo      circle swells and its colour goes hot.
echo   4. Point at a run: the bar under the elevation names it with "3 on it - 84 in the last hour - 412 today".
echo      Point at a lift or its circle: "42 in line - 1:45 - 76%% full".
echo   5. The legend (beside Layers) shows every step with its real figures. Its switch reads Last hour or Today
echo      (today's average hour). Past the stop the layer reads Today by itself, so the day can be read back.
echo   6. "Dots by" in the legend colours the dots by Ability, State (skiing, in line, riding, going home) or Happiness.
echo   7. Shift+7 (Slope angle) takes Traffic's turn; Shift+6 Contours go with it. Analysis, Network still works.
echo   8. Do 2-4 on a second mountain, to see none of it is tuned to one site.
start "" "%GAME%" -snowseed
goto menu

:ridelift
rem 4.11 PR B: Ride a lift (owner 2026-11-08, the approved mockup's #demo=ride), lift plates (save v13), the card's controls.
chcp 65001 >nul
dotnet test "%~dp0tools\domain-tests\Tests" --filter "FullyQualifiedName~SaveFileTests|FullyQualifiedName~LiftOpsTests|FullyQualifiedName~DesignDocumentTests" <nul
if errorlevel 1 goto done
call :buildplayer
if not exist "%GAME%" goto done
echo.
echo Open a save with built lifts of several types (a fixed grip, a detachable, a T-bar, a carpet), then Tab, Lifts:
echo   1. Plates are optional: an older save's lifts and a new lift have none, and the card shows a faint "#" chip.
echo      Click it (or Shift+F2), type A, Enter: the row, card and map label read A, and the list's names stay lined up.
echo      Clear the field and Enter: the plate goes. A plate another lift has is refused with a toast. Ctrl+Z undoes it.
echo   2. The card: Wind hold reads one figure ("46 mph"; "Never" for a tow or carpet) and Today "No holds expected".
echo      F1, Gust: 40 mph: Today reads "Holds likely" on the lifts it holds; once one stops, "On hold now".
echo   3. Runs: Daily / Peak days, and Hours: The resort's / Its own. Its own shows Opens, Last chair and Stops in
echo      quarter hours, kept inside the resort's day. Each change is one Ctrl+Z.
echo   4. The video camera on the card: Ride. You sit on the next chair to leave the bottom; the HUD goes, a thin bar
echo      shows the plate, name, Status, "Top in m:ss" and progress. Move the mouse to look about (no button; the pointer hides); Space pauses (the
echo      chair stops, you can still look); 2-4 speed it up. H hides the bar. Esc leaves to the view you had.
echo   5. Let a ride reach the top: you get off by yourself, framed on the top station, the lift's card open.
echo   6. Ride a detachable (slows through the stations), a T-bar (standing on the snow), and a carpet (on the belt).
echo      Put a lift on hold (F1 gust) mid-ride: the chair stops and the bar reads "On hold - wind over N mph".
echo   7. The chair you ride stays sharp close up (no pop, no clipping at arm's length); every chair rides empty.
start "" "%GAME%" -snowseed
goto menu

:d3d11run
%RENDER% "%GAME%" %SCREEN% -notitle -styletile -nohud -screenshot "%~dp0test-results\p4-01\d3d11-demo\run-%1.png" -logFile "%~dp0test-results\p4-01\d3d11-demo\run-%1.log" <nul
echo   run %1 exit %ERRORLEVEL%
exit /b 0

:carpets
rem Surface lifts PR B: the Glidepath magic carpets built through the game's own lift path (the bed, no rope or towers).
chcp 65001 >nul
dotnet test "%~dp0tools\domain-tests\Tests" --filter "FullyQualifiedName~CarpetBedTests|FullyQualifiedName~LiftCostTests" <nul
if errorlevel 1 goto done
call :buildplayer
if not exist "%GAME%" goto done
echo.
echo Open an area (or one of your saves), then T for the Toolbox, the Lifts tab, N for New lift:
echo   Type: Surface lift. Carrier: Carpet. Model: Glidepath single (1,500 an hour) or double (3,000);
echo     Cover: Open or Covered. The name reads "Carpet 1"; Towers is greyed (a carpet has none).
echo   Place the bottom station on a gentle beginner slope, the top 100-400 ft up the hill (30 ft at least, 1,000 at most).
echo   The review: Bed (modules and the 1 m filler), Grade (amber past 23 %%, red past 25 %%), Stations (level or
echo     pitched up to 8 %%), Over the ground (the belt 18 in up, the fill under it, no cut).
echo     Too steep or too short for its rise is red, with the reason.
echo   Build it and fly along: the deck follows the ground, its belt 18 in up, bending at most 1 degree a joint, its grey
echo     skirt running down to the ground; low ground filled up under it, nothing cut; the approaches filled to the
echo     plates less the snow room. Covered: the gallery with exit bays and a portal at each end.
echo   Edit lift: click a station, drag it, or Page Up / Page Down its level; the bed lays again. Apply.
echo   Save, quit and reload: it comes back on the same ground. Cost reads "no price yet". The belt doesn't move yet.
echo   Quit the game when done.
start "" "%GAME%" -snowseed
goto menu

:quitcrash
rem Task P3-16 BB7: the lift shader's accent colour in the middle of its material block crashed the bundled D3D12
rem runtime as Unity tore the device down on quit after a lifts benchmark. The build is fresh so it has the fix.
call :buildplayer
if not exist "%GAME%" goto done
if not exist "%~dp0test-results\p3-16" mkdir "%~dp0test-results\p3-16"
set "DUMPS=%LOCALAPPDATA%\CrashDumps"
set "DUMPSBEFORE=0"
for /f %%n in ('dir /b "%DUMPS%\SkiAreaDesignChallenge*" 2^>nul ^| find /c /v ""') do set "DUMPSBEFORE=%%n"
echo Running the 40-lift benchmark at High with one lap; the game quits by itself when it finishes.
%MEASURE% "%GAME%" -notitle -quality high -liftbench 40 -laps 1 %SCREEN% -benchmark "%~dp0test-results\p3-16\quitcrash.json" -logFile "%~dp0test-results\p3-16\quitcrash.log" <nul
echo   The game exited with code %ERRORLEVEL% (0 is clean; -1073741819 was the crash).
set "DUMPSAFTER=0"
for /f %%n in ('dir /b "%DUMPS%\SkiAreaDesignChallenge*" 2^>nul ^| find /c /v ""') do set "DUMPSAFTER=%%n"
echo   Crash dumps in %DUMPS%: %DUMPSBEFORE% before, %DUMPSAFTER% after.
goto done

:firstrun
rem A build without the bundled demo (older, or built before 12 was downloaded) is rebuilt first.
if not exist "%~dp0Builds\Windows\SkiAreaDesignChallenge_Data\StreamingAssets\Demo" call :buildplayer
if not exist "%GAME%" goto done
if not exist "%~dp0Builds\Windows\SkiAreaDesignChallenge_Data\StreamingAssets\Demo" (echo   This build has no demo: download 12 first, then run 52 again. & goto done)
if exist "%FIRSTRUN%" rmdir /s /q "%FIRSTRUN%"
echo Starting the game as a fresh install: an empty library %FIRSTRUN%, with the network off.
echo   The title opens over Jackson Hole, built into the game, at 3:30 pm; the camera drifts through four views.
echo   "Open the demo" is focused: Enter opens it. Load Area lists it as Built in; Manage Areas has no Rename or Delete for it.
echo   Quit the game to see how long the title took to come in.
start "" /wait "%GAME%" -data "%FIRSTRUN%" -offline
findstr /c:"[AppFlow] The title's mountain is in" "%PLAYERLOG%"
goto done

:loadingdetails
rem Task P2-03.1: the fresh install of 52 with the Details list shown (and remembered, so it stays on until hidden).
if not exist "%~dp0Builds\Windows\SkiAreaDesignChallenge_Data\StreamingAssets\Demo" call :buildplayer
if not exist "%GAME%" goto done
if exist "%FIRSTRUN%" rmdir /s /q "%FIRSTRUN%"
echo Starting the game as a fresh install, offline, with loading details on.
echo   The loading box shows the game's logo, "Opening Jackson Hole", the bar, each stage as it finishes, and Alpine Labs.
echo   On the title, the name plate carries the game's logo and name with the studio's name below.
start "" "%GAME%" -snowseed -data "%FIRSTRUN%" -offline -loadingdetails on
goto menu

:titlestill
rem Task P2-03.1: the loading screen's background is a picture of the title view; any change to the title's look
rem (lighting, snow, forest, the camera's first view) makes it stale. This writes a new one into the game's resources.
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
if exist "%FIRSTRUN%" rmdir /s /q "%FIRSTRUN%"
%RENDER% "%GAME%" -data "%FIRSTRUN%" -offline -quality high -titlestill "%~dp0Assets\MountainPlanner\Art\UI\Flow\Resources\MountainPlannerFlow\TitleStill.jpg"
echo   Wrote Assets\MountainPlanner\Art\UI\Flow\Resources\MountainPlannerFlow\TitleStill.jpg: rebuild (11) to see it, and commit it.
goto done

:killresume
rem Task P2-06: a scratch library of its own, emptied first; the second game stays open to watch the pill (the render
rem slot ends with the script, once that game has started).
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
%RENDER% powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\demo\kill-resume.ps1" -Game "%GAME%" -Data "%LOCALAPPDATA%\SkiAreaDesignChallenge-killresume" -Seed "%~dp0TestData\jackson-hole-2km" -LogFolder "%~dp0test-results\p2-06"
goto done

:flowclean
if exist "%SCRATCH%" rmdir /s /q "%SCRATCH%"
echo Emptied %SCRATCH%.
goto done

:formats
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
call :seedformats
if exist "%FORMATS%\library.json" del /q "%FORMATS%\library.json"
echo Starting the game with the scratch library %FORMATS%.
echo   Continue reads a Phase 1 recent.json: Jackson Hole, last opened Oct 3. Open it: the Phase 1 package opens as before.
echo   Load Area: Crystal Mountain is greyed, "Made by a newer version of Mountain Planner", and won't open.
echo   Manage Areas: Delete removes it. Run 44 again to bring it back.
start "" "%GAME%" -snowseed -data "%FORMATS%"
goto menu

:formatsnewer
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
call :seedformats
copy /y "%~dp0TestData\formats\demo\library.json" "%FORMATS%\library.json" >nul
echo Starting the game with the same scratch library, marked as laid out by a newer game ^(library.json version 99^).
echo   The title briefly shows "This library was saved by a newer version...". Load Area lists nothing and says the same. 44 puts it back.
start "" "%GAME%" -snowseed -data "%FORMATS%"
goto menu

:housekeeping
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
rem The 2 km test terrain, plus a 120 MB cache "left by an older version" (cache-v1) for Free space to find.
if not exist "%LIBDEMO%\Resorts\jackson-hole-2km-test\roads.json" robocopy "%~dp0TestData\jackson-hole-2km" "%LIBDEMO%\Resorts\jackson-hole-2km-test" /e /njh /njs /nfl /ndl >nul
if not exist "%LIBDEMO%\Resorts\jackson-hole-2km-test\cache-v1" mkdir "%LIBDEMO%\Resorts\jackson-hole-2km-test\cache-v1"
if not exist "%LIBDEMO%\Resorts\jackson-hole-2km-test\cache-v1\t0_0.h16" fsutil file createnew "%LIBDEMO%\Resorts\jackson-hole-2km-test\cache-v1\t0_0.h16" 120000000 >nul
echo Starting the game with the scratch library %LIBDEMO%.
echo   Manage Areas: each row's disk use (hover it for the parts), the total at the top, and "Free 120 MB".
echo   F2 or Rename: type a new name, Enter. Quit and start 49 again: the new name, and the sort you chose, are kept.
echo   Free 120 MB: asks first, then removes the older cache; the area still opens at once.
echo   Delete: asks, naming the space it frees. Run 49 again to bring the area back.
start "" "%GAME%" -snowseed -data "%LIBDEMO%"
goto menu

:designdoc
chcp 65001 >nul
dotnet test "%~dp0tools\domain-tests\Tests" --filter "FullyQualifiedName~MountainPlanner.Tests.Design&FullyQualifiedName!~DesignDemoTests" <nul
if errorlevel 1 goto done
dotnet test "%~dp0tools\domain-tests\Tests" --no-build --filter "FullyQualifiedName~DesignDemoTests" --logger "console;verbosity=normal" <nul | findstr /v /c:"Test run for" /c:"A total" /c:"NUnit" /c:"Running selected"
goto done

:savefile
rem Task P3-04: the engine-free save tests, then the game on its own scratch library (saves in SAVES\Saves).
chcp 65001 >nul
dotnet test "%~dp0tools\domain-tests\Tests" --filter "FullyQualifiedName~SaveFileTests|FullyQualifiedName~OpenDesignTests" <nul
chcp %OLDCP% >nul
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
set "SAVES=%LOCALAPPDATA%\SkiAreaDesignChallenge-saves"
if exist "%SAVES%" rmdir /s /q "%SAVES%"
echo.
echo First run: open the demo (Enter). F1 shows the developer panel: Add sample design adds a lift and a planned trail;
echo the bar's save symbol turns white. Ctrl+S asks for a name; type one and press Enter ("Saved ..." at the top).
echo Add another sample, then the menu's Exit to title: "Save before leaving?" - Save and leave. Continue now names the
echo save; Enter reopens it with both lifts. Back on the title, Load Area: the area says "1 save"; the right arrow lists it
echo with New design; F2 renames it, Delete asks before removing it. Settings ^> Gameplay has Autosave (every 10 min).
echo Quit when done.
start "" /wait "%GAME%" -data "%SAVES%" -offline
echo.
echo Second run, the crash: Continue, F1 Add sample design, then Ctrl+S. The game is killed part way into the save.
start "" /wait "%GAME%" -data "%SAVES%" -offline -crashsave
echo Third run: Continue opens the last good save (without the lift added before the crash), and Load Area still lists it.
start "" /wait "%GAME%" -data "%SAVES%" -offline
dir /b /s "%SAVES%\Saves"
goto done

:formattests
chcp 65001 >nul
dotnet test "%~dp0tools\domain-tests\Tests" --filter "FullyQualifiedName~FormatFreezeTests|FullyQualifiedName~VersionedJsonTests" <nul
goto done

:seedformats
rem The Phase 1 test terrain (opens as before), the Phase 1 recently opened list, and an area from a future format.
if not exist "%FORMATS%\Resorts\jackson-hole-2km-test\roads.json" robocopy "%~dp0TestData\jackson-hole-2km" "%FORMATS%\Resorts\jackson-hole-2km-test" /e /njh /njs /nfl /ndl >nul
if not exist "%FORMATS%\Resorts\newer-area" mkdir "%FORMATS%\Resorts\newer-area"
copy /y "%~dp0TestData\formats\demo\newer-area\manifest.json" "%FORMATS%\Resorts\newer-area\manifest.json" >nul
copy /y "%~dp0TestData\formats\v1-library\recent.json" "%FORMATS%\recent.json" >nul
exit /b 0

:seedscratch
rem The title needs a mountain behind it: seed the scratch library with the committed 2 km test terrain once.
if exist "%SCRATCH%\Resorts\jackson-hole-2km-test\roads.json" exit /b 0
robocopy "%~dp0TestData\jackson-hole-2km" "%SCRATCH%\Resorts\jackson-hole-2km-test" /e /njh /njs /nfl /ndl >nul
exit /b 0

:playcrystal
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
echo Starting the game on Crystal Mountain (download it first with 24). The keys are the same as in 17.
start "" "%GAME%" -snowseed -site "Crystal Mountain"
goto menu

:benchcrystal
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
if not exist "%~dp0test-results\benchmark" mkdir "%~dp0test-results\benchmark"
echo Running the forest benchmark on Crystal Mountain (the game flies 5 views, then closes by itself)...
%MEASURE% "%GAME%" %SCREEN% -site "Crystal Mountain" -benchmark "%~dp0test-results\benchmark\crystal.json" -logFile "%~dp0test-results\benchmark\crystal.log" <nul
findstr /l /c:"[Benchmark]" "%~dp0test-results\benchmark\crystal.log"
start "" "%~dp0test-results\benchmark"
goto done

:standsugarloaf
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
echo Starting the game in a dense spruce-fir stand on Sugarloaf (download it first with 29): mixed heights, small trees under big ones, clumps and gaps. The keys are the same as in 17.
start "" "%GAME%" -snowseed -site "Sugarloaf" -view 1500,-1550,250,200,25
goto menu

:playsugarloaf
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
echo Starting the game on Sugarloaf (download it first with 29). The keys are the same as in 17.
start "" "%GAME%" -snowseed -site "Sugarloaf"
goto menu

:refreshroads
echo Adding roads (paved and unpaved, from OpenStreetMap) to every downloaded mountain that has none yet, then preparing each again...
dotnet run --project "%~dp0tools\acquire" -- refresh-osm <nul
goto done

:benchsugarloaf
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
if not exist "%~dp0test-results\benchmark" mkdir "%~dp0test-results\benchmark"
echo Running the forest benchmark on Sugarloaf (the game flies its views, then closes by itself)...
%MEASURE% "%GAME%" %SCREEN% -site "Sugarloaf" -benchmark "%~dp0test-results\benchmark\sugarloaf.json" -logFile "%~dp0test-results\benchmark\sugarloaf.log" <nul
findstr /l /c:"[Benchmark]" "%~dp0test-results\benchmark\sugarloaf.log"
start "" "%~dp0test-results\benchmark"
goto done

:forestinfo
chcp 65001 >nul
dotnet run --project "%~dp0tools\acquire" -- forest-info <nul
goto done

:survey
if not exist "%OUT%" mkdir "%OUT%"
if not exist "%OUT%\ski_areas.geojson" (
  echo Downloading the ski-area list from OpenSkiMap: about 5 MB, data from OpenStreetMap contributors ^(ODbL^)...
  curl -s -o "%OUT%\ski_areas.geojson.gz" https://tiles.openskimap.org/geojson/ski_areas.geojson.gz
  powershell -NoProfile -Command "$i=[IO.File]::OpenRead('%OUT%\ski_areas.geojson.gz'); $o=[IO.File]::Create('%OUT%\ski_areas.geojson'); $g=New-Object IO.Compression.GZipStream($i,[IO.Compression.CompressionMode]::Decompress); $g.CopyTo($o); $g.Close(); $o.Close(); $i.Close()"
)
chcp 65001 >nul
echo Surveying tree species at every operating US ski area. Ctrl+C stops it; choose 28 again to resume.
dotnet run --project "%~dp0tools\acquire" -- species-survey --areas "%OUT%\ski_areas.geojson" --out "%OUT%\species-survey.jsonl"
dotnet run --project "%~dp0tools\acquire" -- species-report --survey "%OUT%\species-survey.jsonl" --out "%OUT%\species-priority.md" <nul
goto done

:trees
set "BLENDER=C:\Program Files\Blender Foundation\Blender 5.2\blender.exe"
if not exist "%BLENDER%" (echo Blender 5.2 was not found at "%BLENDER%". & goto done)
echo Building the tree library in Blender (about 10 seconds)...
"%BLENDER%" -b --factory-startup --python "%~dp0tools\assets\trees\build_trees.py" -- --out "%~dp0tools\assets\trees\out" <nul
if errorlevel 1 (echo   The tree build failed. & goto done)
echo Importing the trees into Unity (about 2 minutes)...
"%UNITY%" -batchmode -projectPath "%~dp0." -executeMethod MountainPlanner.Editor.TreeImport.Import -quit -logFile "%~dp0test-results\trees.log" <nul
if errorlevel 1 (echo   The import failed - see test-results\trees.log) else (echo   Trees imported. Choose 18 to rebuild the game.)
goto done

rem Task P2-09: the far impostors from overhead next to the meshes they replace, then the game over the forest. No -screen-*
rem flags: the game keeps your window mode.
:forestlook
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
if not exist "%~dp0test-results\forest-look" mkdir "%~dp0test-results\forest-look"
echo Capturing the overhead lineup (the game window opens and closes by itself, about a minute)...
%RENDER% "%GAME%" -quality high -lineup "%~dp0test-results\forest-look\l" -lineupset top -logFile "%~dp0test-results\forest-look\lineup.log" <nul
start "" "%~dp0test-results\forest-look"
echo Starting the game above the Jackson Hole forest. Shift+1: snow off and on; wheel: zoom; drag: orbit.
start "" "%GAME%" -snowseed -quality high -view 350,-150,600,200,80
goto menu

:lineup
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
if not exist "%~dp0test-results\lineup" mkdir "%~dp0test-results\lineup"
echo Capturing the tree lineup (the game window opens and closes by itself)...
%RENDER% "%GAME%" %SCREEN% -lineup "%~dp0test-results\lineup\lineup" -logFile "%~dp0test-results\lineup\lineup.log" <nul
start "" "%~dp0test-results\lineup"
goto done

:benchmark
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
if not exist "%BENCH%" mkdir "%BENCH%"
echo Running the benchmark at High (the game flies the path once to warm up, twice to measure, then closes by itself)...
%MEASURE% "%GAME%" %SCREEN% -quality high -benchmark "%BENCH%\bench.json" -logFile "%BENCH%\bench.log" <nul
findstr /l /c:"[Benchmark]" "%BENCH%\bench.log"
start "" "%BENCH%"
goto done

rem Task 15: the frame times of record come from the release game; the Development game adds exact garbage per
rem frame and graphics memory (counters a release game doesn't record). Each run is compared with the stored baseline.
:benchfull
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
if not exist "%GAMEDEV%" call :builddev
if not exist "%GAMEDEV%" goto done
if not exist "%BENCH%" mkdir "%BENCH%"
for %%Q in (high medium) do (
  echo Benchmark at %%Q, the release game ^(about 5 minutes^)...
  %MEASURE% "%GAME%" %SCREEN% -quality %%Q -benchmark "%BENCH%\%%Q.json" -logFile "%BENCH%\%%Q.log" <nul
  echo Benchmark at %%Q, the Development game: garbage and memory ^(about 3 minutes^)...
  %MEASURE% "%GAMEDEV%" %SCREEN% -quality %%Q -laps 1 -benchmark "%BENCH%\%%Q-dev.json" -logFile "%BENCH%\%%Q-dev.log" <nul
)
echo Benchmark at high with the HUD on, the Development game ^(about 3 minutes^)...
%MEASURE% "%GAMEDEV%" %SCREEN% -quality high -laps 1 -withhud -benchmark "%BENCH%\high-dev-hud.json" -logFile "%BENCH%\high-dev-hud.log" <nul
echo.
for %%R in (high high-dev high-dev-hud medium medium-dev) do findstr /l /c:" at 1920x1080" "%BENCH%\%%R.log"
echo.
node "%~dp0tools\perf\compare.mjs" "%~dp0docs\perf\jackson-hole-5km-high.json" "%BENCH%\high.json"
node "%~dp0tools\perf\compare.mjs" "%~dp0docs\perf\jackson-hole-5km-medium.json" "%BENCH%\medium.json"
for %%R in (high-dev medium-dev high-dev-hud) do node "%~dp0tools\perf\compare.mjs" "%~dp0docs\perf\jackson-hole-5km-%%R.json" "%BENCH%\%%R.json"
start "" "%BENCH%"
goto done

:benchpreset
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
if not exist "%BENCH%" mkdir "%BENCH%"
set "QUALITY=high"
set /p "QUALITY=Quality preset (low, medium, high or ultra; Enter for high): "
echo Benchmark at %QUALITY% (about 4 minutes)...
%MEASURE% "%GAME%" %SCREEN% -quality %QUALITY% -benchmark "%BENCH%\%QUALITY%.json" -logFile "%BENCH%\%QUALITY%.log" <nul
findstr /l /c:"[Benchmark]" "%BENCH%\%QUALITY%.log"
start "" "%BENCH%"
goto done

:uicapture
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
set "UICAP=%~dp0test-results\ui-captures"
if exist "%UICAP%" rmdir /s /q "%UICAP%"
echo Capturing every screen (about 15 minutes; the window shows the title while it works)...
%RENDER% "%GAME%" -uicapture "%UICAP%" -logFile "%~dp0test-results\ui-captures.log" <nul
type "%UICAP%\report.txt"
start "" "%UICAP%"
goto done

:settingscapture
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
set "UICAP=%~dp0test-results\settings-captures"
if exist "%UICAP%" rmdir /s /q "%UICAP%"
echo Capturing every Settings page (the window shows the title while it works)...
%RENDER% "%GAME%" -uicapture "%UICAP%" -uionly s8-settings,s8-settings-units,s8-settings-graphics,s8-settings-display,s8-settings-controls,s8-settings-data,s8-settings-game -uisizes 1920x1080,2560x1080,3440x1440 -logFile "%~dp0test-results\settings-captures.log" <nul
type "%UICAP%\report.txt"
start "" "%UICAP%"
goto done

:photocredits
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
set "UICAP=%~dp0test-results\photo-captures"
if exist "%UICAP%" rmdir /s /q "%UICAP%"
echo Capturing photo mode and Credits at 1920x1080 and 2560x1080, dark and light, 85%% (the window shows the title while it works)...
%RENDER% "%GAME%" -uicapture "%UICAP%" -uionly s9-credits,s9-credits-licences,s10-photo,s10-photo-natural,s10-photo-mini,s10-photo-mini-golden,s10-photo-postcard-2x -uisizes 1920x1080,2560x1080 -uibase 85 -logFile "%~dp0test-results\photo-captures.log" <nul
type "%UICAP%\report.txt"
echo Saving five 2x photos of Jackson Hole into test-results\photo-hitch to time the hitch...
if exist "%~dp0test-results\photo-hitch" rmdir /s /q "%~dp0test-results\photo-hitch"
%MEASURE% "%GAME%" -site "Jackson Hole" -photo off -photoscale 2 -photoshot 5 -photofolder "%~dp0test-results\photo-hitch" -logFile "%~dp0test-results\photo-hitch.log" <nul
findstr /c:"Photo run" /c:"Photo hitch" /c:"Photo saved" "%~dp0test-results\photo-hitch.log"
start "" "%UICAP%"
echo Starting the game: open an area, press P. Drag Time, step Date, try Focus and Size, Space saves; Esc puts it all back.
echo   Menu ^> Credits lists every area's sources; Licence texts shows the OFL.
start "" "%GAME%" -snowseed
goto done

:release
rem Task P2-10: the one-command release (tools\release\release.ps1, also release.bat); a preview when HEAD isn't tagged vX.Y.Z.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\release\release.ps1" -AllowDirty <nul
if errorlevel 1 goto done
set "RELZIP="
for %%Z in ("%~dp0Builds\Release\SkiAreaDesignChallenge-*-win64.zip") do set "RELZIP=%%~fZ"
if not defined RELZIP goto done
set "RELTRY=%~dp0test-results\release\unzipped"
if exist "%RELTRY%" rmdir /s /q "%RELTRY%"
mkdir "%RELTRY%"
"%SystemRoot%\System32\tar.exe" -x -f "%RELZIP%" -C "%RELTRY%"
for /d %%D in ("%RELTRY%\SkiAreaDesignChallenge-*") do set "RELGAME=%%~fD\SkiAreaDesignChallenge.exe"
echo Starting the unzipped game with a forced error (-crashtest), as a tester would see it:
echo   the title shows the version bottom left; once it's in, "Something went wrong. A log was saved" appears - Open folder
echo   shows %LOCALAPPDATA%\SkiAreaDesignChallenge\Logs. Settings - Data - Logs has Open and Copy report; Credits shows the version.
%RENDER% "%RELGAME%" -crashtest <nul
start "" "%~dp0Builds\Release"
goto done

:testerkit
rem Task P2-12: the tester kit. Unzips the newest release zip into test-results\tester and starts it on an empty data
rem folder (-data), so the library, recent list and download cache start empty like a fresh install. Settings and the
rem error logs stay in their usual places. The tester sheet is docs\plans\p3-12-tester-sheet.md (v0.3.0, task P3-12).
set "TKZIP="
for %%Z in ("%~dp0..\releases\SkiAreaDesignChallenge-*-win64.zip") do set "TKZIP=%%~fZ"
for %%Z in ("%~dp0Builds\Release\SkiAreaDesignChallenge-*-win64.zip") do set "TKZIP=%%~fZ"
if not defined TKZIP (
  echo No release zip found in Builds\Release or ..\releases. Build one with 58 first.
  goto done
)
set "TK=%~dp0test-results\tester"
if exist "%TK%" rmdir /s /q "%TK%"
mkdir "%TK%\game" "%TK%\data"
echo Unzipping %TKZIP%...
"%SystemRoot%\System32\tar.exe" -x -f "%TKZIP%" -C "%TK%\game"
set "TKGAME="
for /d %%D in ("%TK%\game\SkiAreaDesignChallenge-*") do set "TKGAME=%%~fD\SkiAreaDesignChallenge.exe"
if not defined TKGAME goto done
start "" "%~dp0docs\plans\p3-12-tester-sheet.md"
echo Playing as a first-time player. Follow the tester sheet; close the game when you are done.
"%TKGAME%" -data "%TK%\data" <nul
if not exist "%LOCALAPPDATA%\SkiAreaDesignChallenge\Logs" mkdir "%LOCALAPPDATA%\SkiAreaDesignChallenge\Logs"
start "" "%LOCALAPPDATA%\SkiAreaDesignChallenge\Logs"
start "" "%USERPROFILE%\AppData\LocalLow\Alpine Labs\Ski Area Design Challenge"
if exist "%USERPROFILE%\Pictures\Ski Area Design Challenge" start "" "%USERPROFILE%\Pictures\Ski Area Design Challenge"
goto done

:carryover
rem Task P3-01: -displaycheck works Settings > Display's own buttons in the real game and writes report.txt (PASS or
rem FAIL per check), then puts the window back as it started. Then the game, for the hands-on checks.
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
set "DCHECK=%~dp0test-results\display-check"
if exist "%DCHECK%" rmdir /s /q "%DCHECK%"
echo The display check: the window switches modes and sizes by itself for about a minute. Leave it alone...
%RENDER% "%GAME%" -displaycheck "%DCHECK%" -logFile "%DCHECK%.log" <nul
type "%DCHECK%\report.txt"
echo.
echo Now the game. Try: hover each of the title's signs (Tab or the arrows show the focus ring instead of a slide);
echo watch the title's drift (no bob) and the far trees (no blinking); in a mountain, point at the sky: "- - - ft",
echo then U for "- - - m"; P for photo mode, Tab, then the arrows move in the bar while the camera stays; Esc gives
echo the keys back, and Esc again leaves photo mode.
"%GAME%" <nul
goto done

:placelift
rem Task P3-09: placing, editing and removing lifts. Always rebuilt, so the lift tools on this branch are the ones you try.
call :buildplayer
if not exist "%GAME%" goto done
echo.
echo Open an area, then T for the Toolbox, the Lifts tab, N for New lift:
echo   Pick the type in the menu (Type, Chair or Cabin, Model), Towers Automatic or By hand, Plumb or Leaned.
echo   Detachable chair is the Sessellift D6 six-pack: black and white, chairs 120 ft apart that slow round each
echo     station's rail to load and unload, then speed back onto the rope. Types greyed in the menu come later.
echo   Click the name in the window's title (or F2) to name the lift.
echo   1 The bottom terminal follows the pointer: Ctrl+wheel or , . turn it, Page Up/Down its level; click to place.
echo     It stands where you put it; its pad is levelled with cut and fill (no automatic raise any more).
echo   2 The top terminal follows the pointer up the hill, with its level; click to fix the line.
echo   3 The line is drawn in 3D as it grows. Automatic: the towers appear; Edit towers opens them by hand.
echo     By hand: the tower in hand is its own see-through model on the line (the game picks its head), green
echo     where it fits; , and . slide it, Page Up/Down its height; click or Enter places it. Click a placed tower to
echo     change it (Page Up/Down, , ., drag, Delete); click the line or press Insert to add one between others;
echo     Fill the rest finishes the line, Revert to auto places them all again. Enter (or Review) for the review.
echo   4 Review: if it says "raise it N ft", click that terminal and press Page Up N times. Every tower stays
echo     editable. Break ground (Ctrl+Enter): towers, pads, trench and clearing; the chairs run. Ctrl+Z takes it back.
echo   Try a Monta FG4 too: no extra hold-down tower after its drive, and its sheaves sit on the rope.
echo   Hover a built lift: it glows; click it for its card (rename by clicking its name, Edit, Remove).
echo   Zoom far out: lifts show as red trail-map lines. Shift+2 hides the lifts.
echo   Findings D1/D2: with Labels on, the view stays smooth far out and facing the flats (the clock keeps time);
echo     a long D6 review shows in about a second, its "raise it N ft" levels a few seconds later.
echo   Second review E1-E7: a D6 line after a steep rise gets a few tall towers, not a run 50 ft apart; the rope is
echo     level into both D6 terminals; a D6 pad stops at the hood's middle; chairs bunch round the bullwheels;
echo     clicking a tower selects it; K turns a selected tower's kind (Auto, support, hold-down, combination).
echo     Lifts already built keep their towers: Edit lift, Revert to auto places them again.
echo   M for Edit lift: click a lift; its draft shows in 3D in its place. Click a tower or terminal (or [ and ]);
echo     the same tower keys, Insert adds one, drag a terminal, change the type or the name, Revert to auto;
echo     Ctrl+Z undoes inside the tool; Apply (Ctrl+Enter) or Cancel.
echo   X for Remove lift: click a lift, click it again (or Enter) to remove it with its pads and clearing.
echo   Tab for Analysis, Lifts tab: the list; hover a row to light its lift, click it for its card.
start "" "%GAME%" -snowseed
goto menu

:styletile
rem Task P3-07: the style tile by command (-styletile): the trail graded and cleared, the lift with its towers, rope and chairs.
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
echo Once the mountain is in, the trail and the lift are built (a few seconds). Space runs the clock and the chairs.
"%GAME%" -notitle -styletile <nul
goto done

:styletilesummer
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
"%GAME%" -notitle -styletile -season summer <nul
goto done

:styletilecaptures
rem Task P3-07: every view in four conditions, one player per picture (render lane), into test-results\style-tile.
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\style-tile\captures.ps1" -Game "%GAME%" -Out "%~dp0test-results\style-tile" -Owner owner
start "" "%~dp0test-results\style-tile"
goto done

:styletilebench
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
if not exist "%BENCH%" mkdir "%BENCH%"
for %%Q in (high medium) do (
  echo Benchmark at %%Q with the style tile ^(about 5 minutes^)...
  %MEASURE% "%GAME%" %SCREEN% -quality %%Q -styletile -benchmark "%BENCH%\styletile-%%Q.json" -logFile "%BENCH%\styletile-%%Q.log" <nul
  node "%~dp0tools\perf\compare.mjs" "%~dp0docs\perf\jackson-hole-5km-%%Q.json" "%BENCH%\styletile-%%Q.json"
)
start "" "%BENCH%"
goto done

:terrainedits
rem Task P3-05: the test edit by keys (-testedit). The HUD elevation reads the edited heights; Shift+6 shows contours.
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
echo Once the mountain is in, point at a slope and press F6: the yellow lines are the bench's new contours.
echo F7 builds it (the ground levels, its trees go and the snow fills in); Ctrl+Z puts everything back; Ctrl+Y again.
"%GAME%" -testedit <nul
goto done

:editbench
rem Task P3-05 (CF-09): -editbench grades the 300 m test bench at 10 spots, 5 rounds, timing preview, commit and undo,
rem and checks undo leaves byte-identical heights; the Development game adds the idle-garbage check.
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
set "EDITS=%~dp0test-results\edit-bench"
if not exist "%EDITS%" mkdir "%EDITS%"
%MEASURE% "%GAME%" %SCREEN% -quality high -editbench "%EDITS%\high.json" -logFile "%EDITS%\high.log" <nul
if exist "%GAMEDEV%" %MEASURE% "%GAMEDEV%" %SCREEN% -quality high -editbench "%EDITS%\high-dev.json" -logFile "%EDITS%\high-dev.log" <nul
findstr /c:"[EditBenchmark]" "%EDITS%\high.log"
if exist "%EDITS%\high-dev.log" findstr /c:"[EditBenchmark]" "%EDITS%\high-dev.log"
goto done

:trails
rem Task P3-08: the trail tools in the real game. Always rebuilt, so the tools on this branch are the ones you try.
call :buildplayer
if not exist "%GAME%" goto done
"%GAME%" <nul
goto done

:drawnresort
call :buildplayer
if not exist "%GAME%" goto done
"%GAME%" -notitle -drawnresort
goto done

:drawnbench
call :buildplayer
if not exist "%GAME%" goto done
call :builddev
if not exist "%GAMEDEV%" goto done
set "DRAWN=%~dp0test-results\p3-11"
if not exist "%DRAWN%" mkdir "%DRAWN%"
for %%Q in (high medium) do (
  echo The drawn resort at %%Q, the release game ^(about 5 minutes^)...
  %MEASURE% "%GAME%" %SCREEN% -quality %%Q -drawnresort -benchmark "%DRAWN%\%%Q-drawn.json" -logFile "%DRAWN%\%%Q-drawn.log" <nul
  echo The same path over the bare mountain at %%Q ^(about 5 minutes^)...
  %MEASURE% "%GAME%" %SCREEN% -quality %%Q -drawnpathonly -benchmark "%DRAWN%\%%Q-bare.json" -logFile "%DRAWN%\%%Q-bare.log" <nul
)
echo The drawn resort at high, the Development game: garbage and memory ^(about 3 minutes^)...
%MEASURE% "%GAMEDEV%" %SCREEN% -quality high -laps 1 -drawnresort -benchmark "%DRAWN%\high-dev-drawn.json" -logFile "%DRAWN%\high-dev-drawn.log" <nul
echo.
findstr /c:"[DrawnResort]" "%DRAWN%\high-drawn.log"
for %%R in (high-drawn high-bare medium-drawn medium-bare high-dev-drawn) do findstr /l /c:" at 1920x1080" "%DRAWN%\%%R.log"
echo.
for %%R in (high medium) do node "%~dp0tools\perf\compare.mjs" "%~dp0docs\perf\jackson-hole-5km-%%R-drawn.json" "%DRAWN%\%%R-drawn.json"
node "%~dp0tools\perf\compare.mjs" "%~dp0docs\perf\jackson-hole-5km-high-dev-drawn.json" "%DRAWN%\high-dev-drawn.json"
start "" "%DRAWN%"
goto done

:drawnedits
call :buildplayer
if not exist "%GAME%" goto done
if not exist "%~dp0test-results\p3-11" mkdir "%~dp0test-results\p3-11"
%MEASURE% "%GAME%" %SCREEN% -quality high -drawnresort -designbench "%~dp0test-results\p3-11\designbench.json" -logFile "%~dp0test-results\p3-11\designbench.log" <nul
findstr /c:"[DrawnResort]" /c:"[DesignBench]" "%~dp0test-results\p3-11\designbench.log"
goto done

:trailbench
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
if not exist "%~dp0test-results\p3-08" mkdir "%~dp0test-results\p3-08"
%MEASURE% "%GAME%" -notitle -quality high -trailbench "%~dp0test-results\p3-08\trailbench.json" -logFile "%~dp0test-results\p3-08\trailbench.log" <nul
findstr /c:"[TrailBench]" "%~dp0test-results\p3-08\trailbench.log"
goto done

:trailcaptures
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
set "JH2=%LOCALAPPDATA%\SkiAreaDesignChallenge-p308\jh2km"
if not exist "%JH2%\manifest.json" robocopy "%~dp0TestData\jackson-hole-2km" "%JH2%" /e /njh /njs /nfl /ndl >nul
%RENDER% "%GAME%" -package "%JH2%" -notitle -view 230,-545,420,250,42 -trailshots "%~dp0test-results\p3-08\sidehill" -trailspot sidehill <nul
%RENDER% "%GAME%" -package "%JH2%" -notitle -view 280,720,330,200,45 -trailshots "%~dp0test-results\p3-08\ridge" -trailspot ridge <nul
rem The paint check (findings 2026-10-20): three areas painted far apart, the GPU paint compared with the CPU paint every frame.
%RENDER% "%GAME%" -package "%JH2%" -notitle -paintcheck "%~dp0test-results\p3-08\paintcheck.txt" <nul
type "%~dp0test-results\p3-08\paintcheck.txt"
start "" "%~dp0test-results\p3-08"
goto done

:toolbox
rem Task P3-06: the Toolbox's tools in the real game. Always rebuilt, so the tools on this branch are the ones you try.
call :buildplayer
if not exist "%GAME%" goto done
echo.
echo The Toolbox (T opens it; while it's open the letters are the tools', so the camera keeps the arrows, + and -,
echo Home and the mouse):
echo   New lift: Lifts tab, N. The bottom terminal follows the pointer, green where it can sit. Click it, then click
echo     higher up the mountain (300 ft away at least). Towers: Automatic or By hand (By hand: Page Up / Page Down
echo     change the tower in hand; the camera's zoom waits). Enter for the review, then Break ground (Ctrl+Enter) or
echo     Save plan (orange on the map).
echo   New trail: Trails tab, N. Drag to paint, Shift-drag erases, [ and ] for the brush, Ctrl+Z undoes a stroke; a
echo     separate patch blocks Next. Enter, then click the head and the tail (near a lift's end they snap), Enter, Break ground.
echo   Esc backs out one step; at the first step it asks before throwing work away. Another tool, T or Analysis cancels
echo   the tool with a note. Tab gives the tool window the keyboard (arrows, Enter); Esc gives it back.
echo   With no tool armed, Ctrl+Z / Ctrl+Y undo and redo. Settings ^> Controls has every key under Toolbox and Building.
echo   Try it at 50%% and 150%% interface scale too (Settings ^> Interface).
"%GAME%" <nul
goto done

:hudparity
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
set "UICAP=%~dp0test-results\hud-captures"
if exist "%UICAP%" rmdir /s /q "%UICAP%"
set "HUDSTATES=s6-hud,s6-float,s6-menu,s6-layers,s6-slope,s6-exposure,s6-depth,s6-contours,s6-slope-contours,s6-tray-lifts,s6-tray-trails,s6-tray-snow,s6-tray-infra,s6-tool-lift,s6-tool-trail,s6-tool-lift-review,s6-tool-trail-review,s6-analysis,s6-analysis-lifts,s6-analysis-weather,s6-analysis-finances,s6-rstats"
echo Capturing the HUD's states at 1920x1080, 2560x1440 and 3440x1440 (the window shows the title while it works)...
%RENDER% "%GAME%" -uicapture "%UICAP%" -uionly %HUDSTATES% -uisizes 1920x1080,2560x1440,3440x1440 -hudopacity 100 -logFile "%~dp0test-results\hud-captures.log" <nul
type "%UICAP%\report.txt"
echo Measuring the game against the mockup in headless Edge...
chcp 65001 >nul
node "%~dp0tools\ui-parity\parity.mjs" --unity "%UICAP%" --out "%~dp0test-results\ui-parity"
chcp %OLDCP% >nul
start "" "%~dp0test-results\ui-parity\sheets"
goto done

:windowreset
rem Older benchmark entries passed -screen-*, which Unity saved as the player's window mode. Deleting the saved
rem Screenmanager values (this product's key only) brings back the build's default: borderless full screen.
rem Both keys: the old company's (builds before task P2-10) and Alpine Labs'.
rem The game and both labs share this key, and each saves its window when it quits.
for %%E in (SkiAreaDesignChallenge.exe PickerLab.exe LiftLab.exe) do (
  tasklist /fi "imagename eq %%E" | find /i "%%E" >nul && (echo   Close %%E first: it saves its window mode when it quits. & goto done)
)
powershell -NoProfile -Command "$c=0; foreach ($co in 'Ski Area Design Challenge','Alpine Labs') { $k='Registry::HKCU\Software\'+$co+'\Ski Area Design Challenge'; if (Test-Path $k) { $n=(Get-Item $k).Property | Where-Object { $_ -like 'Screenmanager *' }; $n | ForEach-Object { Remove-ItemProperty -Path $k -Name $_ }; $c+=@($n).Count } }; Write-Host ('  Removed ' + $c + ' saved window values; the game opens borderless full screen next time.')"
goto done

:lifts
set "BLENDER=C:\Program Files\Blender Foundation\Blender 5.2\blender.exe"
if not exist "%BLENDER%" (echo Blender 5.2 was not found at "%BLENDER%". & goto done)
call :projectfree || goto done
if not exist "%~dp0test-results" mkdir "%~dp0test-results"
echo Building the lift models in Blender (about 15 seconds)...
"%BLENDER%" -b --factory-startup --python-exit-code 1 --python "%~dp0tools\assets\lifts\build_lifts.py" -- --out "%~dp0tools\assets\lifts\out" <nul
if errorlevel 1 (echo   The lift build failed. & goto done)
echo Importing the lifts into Unity (about 30 seconds)...
"%UNITY%" -batchmode -projectPath "%~dp0." -executeMethod MountainPlanner.Editor.LiftImport.Import -quit -logFile "%~dp0test-results\lifts.log" <nul
if errorlevel 1 (echo   The import failed - see test-results\lifts.log & goto done)
call :buildliftlab
goto done

:brush
rem Task P3-15: the terrain brush in the real game. Always rebuilt, so the brushes on this branch are the ones you try.
call :buildplayer
if not exist "%GAME%" goto done
echo.
echo Open an area ^(Jackson Hole, the demo, is fine^), then T for the Toolbox and the Terrain tab:
echo   B Raise/Lower: hold left to raise, right to lower; the ground moves as you hold, and the pane's Cut and fill
echo     count up while you drag. [ ] diameter, , . strength.
echo   L Flatten: right-click takes the target elevation under the pointer; left paints toward it ^(PgUp/PgDn +-1 ft^).
echo   O Smooth: left smooths under the brush.
echo   G Slope: right-click sets the target point; drag with left from the start: the ground ramps evenly between the two.
echo     The pane shows the ramp's length and grade. Going over it again keeps the same ramp.
echo   Switching brushes keeps your pending strokes. Ctrl+Z takes back the last stroke. Enter opens Break ground: cut, fill, trees, towers re-heighted, held places;
echo     Enter again confirms ^(one undo step^). Esc with strokes pending asks, then puts the ground back.
echo   Contours come on while a brush is armed: zoom in close for 20 ft and 10 ft lines.
echo   Near a lift ^(build one on the Lifts tab first^): the brush stops at the pad, the chairs' clearance and a tower's limits.
start "" "%GAME%" -snowseed
goto done

:brushbench
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
set "JH2=%LOCALAPPDATA%\SkiAreaDesignChallenge-p308\jh2km"
if not exist "%JH2%\manifest.json" robocopy "%~dp0TestData\jackson-hole-2km" "%JH2%" /e /njh /njs /nfl /ndl >nul
if not exist "%~dp0test-results\p3-15" mkdir "%~dp0test-results\p3-15"
%MEASURE% "%GAME%" -package "%JH2%" -notitle -quality high %SCREEN% -brushbench "%~dp0test-results\p3-15\brushbench.json" -logFile "%~dp0test-results\p3-15\brushbench.log" <nul
findstr /c:"[BrushBench]" "%~dp0test-results\p3-15\brushbench.log"
goto done

:brushperf
call :buildplayer
if not exist "%GAME%" goto done
call :builddev
set "JH2=%LOCALAPPDATA%\SkiAreaDesignChallenge-p308\jh2km"
if not exist "%JH2%\manifest.json" robocopy "%~dp0TestData\jackson-hole-2km" "%JH2%" /e /njh /njs /nfl /ndl >nul
set "BP=%~dp0test-results\brush-perf"
if not exist "%BP%" mkdir "%BP%"
%MEASURE% "%GAME%" -package "%JH2%" -notitle -quality high %SCREEN% -brushbench "%BP%\release.json" -logFile "%BP%\release.log" <nul
%MEASURE% "%GAME%" -package "%JH2%" -notitle -quality high %SCREEN% -brushat -500,700 -brushbench "%BP%\release-site2.json" -logFile "%BP%\release-site2.log" <nul
%MEASURE% "%GAME%" -package "%JH2%" -notitle -quality high %SCREEN% -force-gfx-mt -brushbench "%BP%\release-gfxmt.json" -logFile "%BP%\release-gfxmt.log" <nul
if exist "%GAMEDEV%" %MEASURE% "%GAMEDEV%" -package "%JH2%" -notitle -quality high %SCREEN% -brushbench "%BP%\dev.json" -logFile "%BP%\dev.log" <nul
for %%L in (release release-site2 release-gfxmt dev) do (
  echo   %%L:
  findstr /c:"[BrushBench]" "%BP%\%%L.log"
)
goto done

:brushtour
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
set "JH2=%LOCALAPPDATA%\SkiAreaDesignChallenge-p308\jh2km"
if not exist "%JH2%\manifest.json" robocopy "%~dp0TestData\jackson-hole-2km" "%JH2%" /e /njh /njs /nfl /ndl >nul
if not exist "%~dp0test-results\p3-15\tour" mkdir "%~dp0test-results\p3-15\tour"
%RENDER% "%GAME%" -package "%JH2%" -notitle -quality high %SCREEN% -brushtour "%~dp0test-results\p3-15\tour" -brushmovie -logFile "%~dp0test-results\p3-15\tour\tour.log" <nul
"%UNITY%" -batchmode -nographics -projectPath "%~dp0." -executeMethod MountainPlanner.Editor.PickerLabSetup.EncodeMovies -movies "%~dp0test-results\p3-15\tour" -quit -logFile "%~dp0test-results\p3-15\tour\encode.log" <nul
start "" "%~dp0test-results\p3-15\tour"
goto done

:contourcaptures
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
set "JH2=%LOCALAPPDATA%\SkiAreaDesignChallenge-p308\jh2km"
if not exist "%JH2%\manifest.json" robocopy "%~dp0TestData\jackson-hole-2km" "%JH2%" /e /njh /njs /nfl /ndl >nul
if not exist "%~dp0test-results\p3-15\contours" mkdir "%~dp0test-results\p3-15\contours"
for %%D in (3500 800 150) do (
  %RENDER% "%GAME%" -package "%JH2%" -notitle -quality high %SCREEN% -contours -view 230,-545,%%D,250,42 -screenshot "%~dp0test-results\p3-15\contours\z%%D.png" <nul
)
start "" "%~dp0test-results\p3-15\contours"
goto done

:reports
rem Task P3-14: Send feedback in the real game. -crashtest forces one exception once the title is in, so the notice shows.
call :buildplayer
if not exist "%GAME%" goto done
"%GAME%" -crashtest <nul
goto done

:openreport
set "REPORTARG="
set /p "REPORTARG=A report zip, an issue number, or Enter for your newest report: "
if not defined REPORTARG (
  powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\reports\open-report.ps1"
) else (
  echo %REPORTARG%| findstr /r "^[0-9][0-9]*$" >nul && (
    powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\reports\open-report.ps1" -Issue %REPORTARG%
  ) || (
    powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\reports\open-report.ps1" -Report "%REPORTARG:"=%"
  )
)
goto done

:reportcaptures
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
set "REPCAP=%~dp0test-results\report-captures"
%RENDER% "%GAME%" -uicapture "%REPCAP%" -uionly s12-feedback,s12-feedback-saved,s12-feedback-suggestion,s12-feedback-crash,s12-error-notice,s12-crash-offer,s8-settings-data -uisizes 1920x1080,2560x1080 -uibase 85 -logFile "%~dp0test-results\report-captures.log" <nul
start "" "%REPCAP%"
goto done

:network
rem Task P3-10: the style tile's trail and lift, and a second lift with no trail yet (No way down), in the Network view.
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
echo Once the mountain is in, press Tab and choose Network (or click the lift or trail count in the bar).
"%GAME%" -notitle -styletile -extralift -150,-900,450 -networkdemo <nul
goto done

:networkcaptures
rem Task P3-10: the Network view, a segment, a lift and a node picked, and a hover, in both themes (render lane).
call :buildplayer
if not exist "%GAME%" goto done
for %%T in (dark light) do (
  if not exist "%~dp0test-results\p3-10-network\%%T" mkdir "%~dp0test-results\p3-10-network\%%T"
  %RENDER% "%GAME%" -benchres 1920x1080 -notitle -styletile -extralift -150,-900,450 -networkdemo -view 150,-560,1700,200,40 -theme %%T -networkshots "%~dp0test-results\p3-10-network\%%T" -logFile "%~dp0test-results\p3-10-network\%%T.log" <nul
)
start "" "%~dp0test-results\p3-10-network"
goto done

:networkown
rem Task P3-10, game finding 3: your own saved areas (Kearsarge from the 68 play test) in this build: the title, no flags.
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
echo At the title, Continue (your latest save) or Load Area, Kearsarge Mountain. Then Tab and choose Network.
"%GAME%" <nul
goto done

:sectionsown
rem Task P3-10 B2 (NT43-NT46): Edit sections on your own areas, from the title, no flags.
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
echo At the title, Continue or Load Area, Kearsarge Mountain. Toolbox, Trails, Edit; click a trail; Edit sections.
"%GAME%" <nul
goto done

:sectionscaptures
rem Task P3-10 B2: Edit sections scripted over a copy of the Kearsarge save (every click undone after), both themes.
set "KS=D:\skiAreaDesignChallenge\p310-ks"
if not exist "%KS%\save\save.json" echo No Kearsarge copy at %KS% & goto done
call :buildplayer
if not exist "%GAME%" goto done
for %%T in (dark light) do (
  if not exist "%~dp0test-results\p3-10-sections\%%T" mkdir "%~dp0test-results\p3-10-sections\%%T"
  %RENDER% "%GAME%" -benchres 1920x1080 -data "%KS%" -package "%KS%\Resorts\bbc9f6d2e978b8bc" -opensave "%KS%\save" -view 614,9,2700,200,52 -theme %%T -sectionshots "%~dp0test-results\p3-10-sections\%%T" -logFile "%~dp0test-results\p3-10-sections\%%T.log" <nul
)
start "" "%~dp0test-results\p3-10-sections"
goto done

:sectionsfindings
rem Task P3-10 sections findings 1-6: lines by trail, the pick, Graded, rename, trails from the map; nothing changed.
set "KS=D:\skiAreaDesignChallenge\p310-ks"
if not exist "%KS%\save\save.json" echo No Kearsarge copy at %KS% & goto done
call :buildplayer
if not exist "%GAME%" goto done
for %%T in (dark light) do (
  if not exist "%~dp0test-results\p3-10-findings-fixes\%%T" mkdir "%~dp0test-results\p3-10-findings-fixes\%%T"
  %RENDER% "%GAME%" -benchres 1920x1080 -data "%KS%" -package "%KS%\Resorts\bbc9f6d2e978b8bc" -opensave "%KS%\save" -view 614,9,2700,200,52 -theme %%T -sectionshots "%~dp0test-results\p3-10-findings-fixes\%%T" -findingshots -logFile "%~dp0test-results\p3-10-findings-fixes\%%T.log" <nul
)
start "" "%~dp0test-results\p3-10-findings-fixes"
goto done

:sectionsshape
rem Task P3-10 sections finding 7: trails keep their clearing's shape (save v8). Opening never writes the save.
set "KS=D:\skiAreaDesignChallenge\p310-ks"
if not exist "%KS%\save\save.json" echo No Kearsarge copy at %KS% & goto done
call :buildplayer
if not exist "%GAME%" goto done
for %%T in (dark light) do (
  if not exist "%~dp0test-results\p3-10-shape\%%T" mkdir "%~dp0test-results\p3-10-shape\%%T"
  %RENDER% "%GAME%" -benchres 1920x1080 -data "%KS%" -package "%KS%\Resorts\bbc9f6d2e978b8bc" -opensave "%KS%\save" -view 614,9,2700,200,52 -theme %%T -sectionshots "%~dp0test-results\p3-10-shape\%%T" -shapeshots -logFile "%~dp0test-results\p3-10-shape\%%T.log" <nul
)
start "" "%~dp0test-results\p3-10-shape"
goto done

:sixpack
call :projectfree && call :buildliftlab
if not exist "%LIFTLAB%" goto done
echo Starting the Lift Lab on the Sessellift D6 six-pack. X six-pack, L LOD, N snow, C colour, T turntable, H help, Esc quit.
start "" "%LIFTLAB%" -mode sixpack
goto menu

:fixedgrip
call :projectfree && call :buildliftlab
if not exist "%LIFTLAB%" goto done
echo Starting the Lift Lab on the fixed-grip terminals. V next head, M back to this view, L LOD, N snow, C colour, H help, Esc quit.
start "" "%LIFTLAB%" -mode fixedgrip
goto menu

:gondolagame
rem Task 4.24 PR B: always rebuilt, so the gondola on this branch is the one you see. A capture-style run: the drawn
rem resort never goes into one of your saves.
call :projectfree || goto done
call :buildplayer
if not exist "%GAME%" goto done
echo Starting the drawn resort with Base Six as a Sessellift G8.
echo   1. F1, Mountain: open, then Skip to morning. Guests arrive from 8:30.
echo   2. Fly to Base Six's top station: a short line stands beside it, and cabins leave it with riders seated.
echo      Beginners ride up to look and ride back down; anyone ending the day there rides down.
echo   3. Click Base Six: the card's "At the top" row reads how many wait there, the wait, and the rides down today.
echo   4. Click a guest in the top line: "In line at the top of Base Six"; in a cabin going down, "Riding Base Six down".
echo   5. Remove a chair's only trail down mid-day: the chair downloads, and everyone it brings up rides it back down.
start "" "%GAME%" -snowseed -drawnresort -drawngondola
goto menu

:ridedown
rem Task 4.24 PR B: the ride-down rules (RD-1..RD-5, LO-10 v2) under .NET, then the same day headless in the game.
chcp 65001 >nul
dotnet test "%~dp0tools\domain-tests\Tests" --filter "FullyQualifiedName~RideDownTests|FullyQualifiedName~LiftOpsTests|FullyQualifiedName~SimSaveTests" <nul
if errorlevel 1 goto done
call :projectfree || goto done
call :buildplayer
if not exist "%GAME%" goto done
"%GAME%" -batchmode -nographics -simridedown "%~dp0test-results\p4-24\ridedown-day.txt" <nul
if exist "%~dp0test-results\p4-24\ridedown-day.txt" type "%~dp0test-results\p4-24\ridedown-day.txt"
goto done

:snowsolver
rem Task 4.15 PR A: the hydraulic solver (HY-01..HY-10, SG-01..SG-07, WS-11) under .NET, then BG-03's bench in the game.
chcp 65001 >nul
dotnet test "%~dp0tools\domain-tests\Tests" --filter "FullyQualifiedName~Snowmaking|FullyQualifiedName~SaveFileTests" --logger "console;verbosity=normal" <nul
if errorlevel 1 goto done
call :projectfree || goto done
call :buildplayer
if not exist "%GAME%" goto done
if not exist "%~dp0test-results\p4-15" mkdir "%~dp0test-results\p4-15"
"%GAME%" -batchmode -nographics -solvebench "%~dp0test-results\p4-15\solvebench.txt" -logFile "%~dp0test-results\p4-15\solvebench.log" <nul
if exist "%~dp0test-results\p4-15\solvebench.txt" type "%~dp0test-results\p4-15\solvebench.txt"
echo It should read PASS: 500 guns cold well under 20 ms.
goto done

:snownet
rem Task 4.15 PR B: the snowmaking network's tools (HY-01..HY-10, SG-01..SG-07), hands on. A scratch data root.
call :buildplayer
if not exist "%GAME%" goto done
set "SN131=%LOCALAPPDATA%\SkiAreaDesignChallenge-snow131"
if exist "%SN131%" rmdir /s /q "%SN131%"
mkdir "%SN131%"
echo   The game opens on the demo mountain and first skips the season to the morning of January 15 (a line shows the
echo   progress), so the guns run cold; then it pauses. A scratch copy: your saves stay untouched. Try:
echo   1. Toolbox (T), Snowmaking tab. Pond (O): draw a pond on gentle ground and Build it (it starts full).
echo   2. Pump house (P): click beside the pond (within 300 ft), click again to turn it, Break ground.
echo   3. Water line (N): click on the pump house, then up the hill; the window reads the length, the climb, the psi at
echo      the end and the guns that would be short. [ and ] change the diameter. Enter ends it; review the hydrants
echo      (every 100 ft, by count or none) and Break ground. Ending a line in a pond makes it fill that pond.
echo   4. Snow gun (G): click beside a hydrant (a dashed hose; a red ring when none is within 50 ft), or Do: Fill
echo      hydrants and click the line. Do: Hydrant adds a hydrant anywhere on a line (a line's free end has one
echo      already; pipe past the last hydrant is ignored). Do: Select, drag round guns, then Auto, On or Off.
echo   5. Layers: Pipe pressure colours the lines (red under 200 psi, blue above, amber over 800, red over 1,000).
echo   6. Inline pump (I): hover the line (the arrow points away from the pump house; Enter flips it), click to add a
echo      booster. The pressure past it rises about 300 psi.
echo   7. Check (K): the problems by number, with Show me and a fix (Flip pump, Upsize, Open valve). Guns: Every gun
echo      running shows whether the network could feed them all.
echo   8. Close the Toolbox and click any part (a line, hydrant, gun, pump or pump house): its card shows the live
echo      flow and pressure, why a gun is short with a fix, and buttons (Upsize, valves, Flip, Auto/On/Off, setpoint).
echo      Click a line's or pump house's name to rename it. Names (P1, J2, H12) sit on the map with the Labels layer.
echo   9. Undo (Ctrl Z) takes each step back; save, quit and reopen: the network is kept.
start "" "%GAME%" -snowseed -simto 01-15 -data "%SN131%" -notitle
goto done

:water416
rem Task 4.16 commit 1 (HY-11): a pump house's water. Reach 300 ft, inlet or discharge, pump only, the floor. A scratch data root.
chcp 65001 >nul
echo.
echo   Part 1 (.NET, about a minute): reach from the house's centre (300 ft in, 301 ft out), a house out of reach
echo   draws nothing, only a pump house has an inlet, two houses in series boost a far lake, a house with no water
echo   says so, a pump-only house feeds no air, the floor caps pumps and compressors, and older saves open with
echo   every pipe end on a discharge (an old compressor over the floor trimmed, its pumps kept).
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~PumpHouseWaterTests|FullyQualifiedName~HY11_|FullyQualifiedName~TheVersionTwentyFixture" --logger "console;verbosity=normal" <nul | findstr /l /c:"Passed " /c:"Failed " /c:"Total tests" /c:"error"
echo.
echo   Part 2: the game (rebuilding it first, a few minutes).
call :buildplayer
if not exist "%GAME%" goto done
set "WR416=%LOCALAPPDATA%\SkiAreaDesignChallenge-water416"
if exist "%WR416%" rmdir /s /q "%WR416%"
mkdir "%WR416%"
echo   The game opens on the demo mountain on the morning of January 15, paused. A scratch copy: your saves stay
echo   untouched. Toolbox (T), Snowmaking tab, then try:
echo   1. Pond (O): draw a pond on gentle ground and Build it. Pump house (P): click within 300 ft of it. The
echo      review reads the pond and the distance to the water; the Compressor slider runs down to 0, "Pump only".
echo   2. Pump house again, well up the hill, away from any water: it is not refused. The review reads "Pipe-fed:
echo      bring a pipe to its inlet". Break ground.
echo   3. Check (K): the far house says "This pump house has no water: no source in reach and no inlet pipe."
echo   4. Water line (N): start on the first house (its far gable, the discharge), go up the hill and end on the
echo      far house's water side: the snap reads "... inlet". Break ground. Check is clear of that problem.
echo   5. A line from the far house's discharge, hydrants and a gun: the gun runs on the water the main brings, the
echo      far house lifting it. Turn the far house's pump off on its card: the gun goes short of pressure.
echo   6. Click the far house: Source reads "Fed by pipe from ...", and a Floor row "1,050 of 2,000 sq ft". Air +
echo      stops at 12,000 cfm beside 1,000 hp; Air - stops at 0, "pump only".
echo   7. Click the main: a row for each end at a house with "Feed its inlet" / "Join its discharge" to switch it.
echo   8. Undo (Ctrl Z) takes each step back; save, quit and reopen: the sides are kept.
pause
start "" "%GAME%" -snowseed -simto 01-15 -data "%WR416%" -notitle
goto done

:guns416
rem Task 4.16 commit 2 (SG-01 v2, SG-03 v3, SG-05 v2, SM-03 v2, SM-06, SN-27 v3, SN-23 v5): every gun its own steps, guns making snow. A scratch data root.
chcp 65001 >nul
echo.
echo   Part 1 (.NET, about a minute): the yield report (every model, every step: water drawn and landed in a face
echo   hour, snow made, and what a 16 h night puts over a 100 x 100 ft spacing), then the tests: the yield rule by
echo   hand, gallons for an acre-foot (the industry's 160-180k), each gun's fixed landing patch (nothing in the first
echo   quarter of the throw, the most at 0.7 of it, the same in any wind), a night of guns slumping to 35 degree sides
echo   and a flat top at 26 ft, a push spreading a 15 ft whale to an even depth, a save mid-night opening to the same
echo   guns, and the guns stopping over the wind limit. Round 3: a branch line compiling whichever line's ID sorts
echo   first, and whales melting through the spring with no cell lighter than powder or over the cap; a push laying
echo   a ribbon the whole length then widening from the pile, cut short and carried on, and collecting snow past the
echo   edge; a line one groomer pass wide opening a run; the day shift working a closed run and stopping when it
echo   opens; and a pile on a groomed run keeping no cliff. Commit 3: Auto guns starting 1 F under their model's
echo   start and running until above it, the target stopping them (and restarting them under 65 per cent), a gun
echo   belonging to the trail its patch lands on, a trail's Make snow resetting all its guns in one step (off: Off,
echo   on: Auto) while a gun set by hand keeps that until the next switch, an Auto gun on no trail running by the
echo   weather alone, each gun asking at its trail's priority, a bare run with 20 Auto guns opening while its twin
echo   without guns stays shut (SM-07), the trail commands, and older saves opening with every trail making snow.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~SnowPlanTests|FullyQualifiedName~TrailSnowmakingTests|FullyQualifiedName~SM02_Older|FullyQualifiedName~GunSnowTests|FullyQualifiedName~GunStencilTests|FullyQualifiedName~TS31_|FullyQualifiedName~TheVersionSeventeenSidecar|FullyQualifiedName~ABranch|FullyQualifiedName~BranchesLaid|FullyQualifiedName~TP0|FullyQualifiedName~GP01|FullyQualifiedName~GD0|FullyQualifiedName~F1_|FullyQualifiedName~TR03" --logger "console;verbosity=normal" <nul | findstr /v /r /c:"^ *$" | findstr /v /l /c:"warning" /c:"Build started" /c:"Determining" /c:"Restored" /c:"->"
echo.
echo   Part 1b (the editor's test runner, a few minutes; close Unity first): each gun's status row by row (green
echo   making snow, yellow waiting, "!" short of pressure, air or water, red Off, red "!" no hydrant), each pin its own
echo   cell of the baked atlas, pins gone within 200 ft and whole from 500 ft, dots far out, the pin under the pointer,
echo   the gun card's trail and "Set by hand" lines, the Snow guns and Snow pipes switches, and a new gun on a trail
echo   with Make snow off starting Off.
set "GN416T=%~dp0test-results\p4-16"
if not exist "%GN416T%" mkdir "%GN416T%"
"%UNITY%" -batchmode -projectPath "%~dp0." -runTests -testPlatform EditMode -testFilter "SnowGunIconTests|MapLayersTests|SnowToolTests|SnowCardTests|TrailCardModelTests" -testResults "%GN416T%\editmode-icons.xml" -logFile "%GN416T%\editmode-icons.log" <nul
findstr /r /c:"testcasecount=.* result=" "%GN416T%\editmode-icons.xml"
echo.
pause
echo   Part 2: the game (rebuilding it first, a few minutes).
call :buildplayer
if not exist "%GAME%" goto done
set "GN416=%LOCALAPPDATA%\SkiAreaDesignChallenge-guns416"
if exist "%GN416%" rmdir /s /q "%GN416%"
mkdir "%GN416%"
echo   The game opens on the demo mountain on November 5, paused, on bare ground with cold nights (the pre-season
echo   your findings came from), and builds a test line by itself: a pond, a pump
echo   house, a water line up the hill and 12 guns on it (two each of the 10, 20 and 30 ft sticks, the ground gun, and
echo   the CSE fan gun on its carriage and on its tower), all On. Round 3 adds a run under the guns (Gun Run), a quad
echo   beside it (Gun Quad), two groomers, and two branch lines with guns: one from the middle of the line, one from a
echo   hydrant (the branches' guns are on Auto, commit 3). A scratch copy: your saves stay untouched. Then try:
echo   1. Play into the night (under 28 F wet bulb): each running gun throws a plume from its nozzle that falls on its
echo      patch, out in front of it. The wind only ruffles it. Over 25 mph the guns stop.
echo   2. Layers: Snow depth. Each whale grows in front of its gun, clear of it, and its sides slump to about 35
echo      degrees; at 26 ft the top flattens and the pile grows wider instead. On bare ground it is drawn as finely as
echo      on a trail.
echo   3. The pipes: Layers, Map now has Snow guns (on) and Snow pipes (off). With Snow pipes off, the pipes,
echo      hydrants, junctions and their names show only with a snowmaking tool in hand (Water line, Pump house,
echo      Inline pump, Snow gun, Check) or Layers: Pipe pressure; opening the Snow tab alone no longer shows them.
echo      Turn Snow pipes on: they stay. The guns stay clickable either way.
echo   4. Click a gun: its card, and its landing patch outlined on the ground.
echo   5. Snow gun (G), Place: the gun follows the pointer as a see-through model, turned to its aim, with its patch
echo      outlined (green: it hooks to a hydrant; red: none in reach). Fill hydrants shows every gun it would add.
echo      Model now offers Fan and Fan tower: the fan gun throws 150 ft, starts at 30 F and needs no hill air.
echo      Ctrl+wheel turns the gun in hand 15 degrees (Ctrl+Shift+wheel 1), as a building turns; Fill hydrants turns
echo      every gun it adds the same way.
echo   6. Check network (K): "Running" says why each gun isn't running (e.g. "9 on Auto (waiting)"); a line of
echo      hydrants on a pump house's inlet is flagged with a "Join its discharge" fix; a new line from a house always
echo      leaves its discharge; a gun short of pressure isn't also listed as too warm.
echo   7. Grooming: a push spreads a whale out to an even depth along the run (Analysis, Grooming: give a run with a
echo      whale a Push, with a groomer from the dev menu).
echo   8. Play on a few nights: when the pond reaches its minimum pool the guns stop, and a gun's card and Check say
echo      the source is at its floor (not a closed valve).
echo   9. Save, quit and reopen: the figures carry on where they were.
echo   Round 3, your findings of December 2:
echo   10. F7 branch lines: both branches' guns make snow. Water line (N): start a new line on the middle of a line,
echo       between two hydrants, or on a hydrant, and end it anywhere: it joins and Break ground lays it. Check (K) is
echo       clear of it. A click between two hydrants now joins the pipe there; within 10 ft of a hydrant, the hydrant.
echo   11. F8 tall whales: play through warm days and cold nights. A melting pile's edge no longer shoots up as a
echo       spire, and a pile left for weeks spreads past its fine snow instead of climbing over 26 ft.
echo   12. F2 menus: Analysis, Grooming, with the window small or the row low: the Grooming and Priority menus open
echo       upward when there is no room below. The trail card's and the lift tools' menus are the same control.
echo   13. F3 trail lines: click Gun Run. Its line and highlight keep to the run's snow and pass under the guns'
echo       piles instead of climbing them.
echo   14. F6 the push: Gun Run starts too thin to ski, with fresh piles under the guns. Play into the evening. The
echo       crews push the piles at once (Analysis, Grooming: the row reads Push, with its hours and, when it is longer
echo       than the night, its nights). The snow is laid as a ribbon one groomer pass wide down the whole run first,
echo       then wider out from the piles. Snow just past the painted edge is collected too.
echo   15. F4 opening: when the ribbon is down the run's card reads Covered and Auto opens it, with its Cover figure
echo       well under 90 per cent.
echo   16. F5 the day shift: with a run closed in the morning, Analysis, Grooming, Equipment shows a Day column
echo       (8:30 AM to 4 PM); Auto crews it for the closed run's work, the tab shows Today's plan, and the groomers
echo       stop on a run the hour it opens. Give a closed run a push by day: it starts that day.
echo   17. F1 lumps: a pile on a run groomed every night keeps its natural slope down to the groomed snow; the
echo       grooming no longer leaves it standing as a cliff.
echo   Commit 3, trails make their own snow:
echo   18. Click Gun Run, More details: a Snow guns row under Grooming with Make snow, a priority (1 first, 5
echo       last) and a target (12 to 48 in), and a live line: its guns, how many run, and the share at the target
echo       (it stops at 75 per cent). Each choice is one Ctrl+Z.
echo   19. Click the branch gun at H2 (on Auto, its snow lands on Gun Run): its card shows its side profile in
echo       the status colour, a Trail row (Gun Run), Mode "Auto: by the weather, until Gun Run's target", and why it
echo       waits, e.g. "waiting for 27 F wet bulb" or "Gun Run's target is met". A gun whose snow lands on no trail
echo       reads "Trail: none" and "Auto: by the weather (on no trail, no target)": it runs when it's cold too.
echo   20. Play into a cold night: the Auto guns start by themselves 1 F under their model's start (27 F for a stick,
echo       29 F for the fan gun) and stop above it, on a trail or not. The main line's guns are On and run whatever.
echo   21. Gun Run's card, More details: under the Snow guns row it warns "Changing Make snow resets all N guns",
echo       with how many were set by hand. Set Make snow off: every gun on Gun Run goes Off at once, the On ones
echo       too (red pins, no plumes). Ctrl+Z puts them all back. Set it on again: they all go to Auto.
echo   22. With Make snow off, set one of its guns to Auto on its card: it keeps that (it runs when it's cold), its
echo       card says "Set by hand: Gun Run has Make snow off", and the trail card counts 1 set by hand. Changing the
echo       priority or target resets nothing; the next Make snow switch does.
echo   23. Set a low target (12 in): once three quarters of the run hold it, its Auto guns stop and the card says so.
echo   24. Snow gun (G): New guns defaults to Auto, but a gun placed so its snow lands on a trail with Make snow off
echo       starts Off, and the tool says so (Fill hydrants counts them).
echo   Your pins of December 6 (the symbols and the white pin you picked on the sheets):
echo   25. Each gun has a white pin over it, 30 px across, with the gun in side profile: a stick (every height), the
echo       ground gun on its tripod, the fan gun on its carriage, or the fan gun on its tower. The ring is its
echo       status. Green: making snow. Yellow: on Auto or On but waiting (too warm, target met) or forced On while
echo       too warm. Yellow with a "!" badge: wanted but short of pressure, air or water (close a valve on a cold
echo       night). Red: Off. Red with "!": no hydrant in reach. The colours are the same by day and by night.
echo   26. Hover a pin: it grows and gets a white casing, as a lift line does; click it for the gun's card.
echo   27. Zoom in: the pins fade from 500 ft and are gone within 200 ft, where the model shows the gun. Zoom far
echo       out: they turn to small dots in their colours.
echo   28. Layers, Map, Snow guns off: the pins go (the gun models stay).
echo   29. Fly low behind a ridge: the pipes, pins and names behind it hide. Pipes under deep snow still show.
echo       Only the ground hides them: a pin is whole or gone, and a tree in front never cuts a piece out of it.
echo   30. Plumes only on a green gun: a waiting Auto gun and an Off gun show none and a fan gun's propeller stands
echo       still; a gun forced On while too warm keeps its thin mist.
echo   31. The trail card's Snow guns row has the new snowflake symbol, and a gun's card its profile (the tower
echo       fan gun and the carriage fan gun differ).
echo   32. Your throws of December 6: the ground gun now throws 60 ft (was 30) and the fan gun 150 ft (was 225).
echo       On a cold night the ground gun's plume and whale land clear of it, and the fan gun's no longer land far
echo       across the run. Each gun's card and the Snow gun tool read the new throw.
pause
start "" "%GAME%" -simto 11-05 -gunline -data "%GN416%" -notitle
goto done

:push437
rem Task 4.37 (GO-14 v5 and v6, SN-22 v7, SN-23 v9): Groom or Push, the push levels, the next 24 hours. A scratch data root.
chcp 65001 >nul
echo.
echo   Part 1 (.NET, about a minute): a push moves only the piles and keeps the floor, a High push on a thin run is
echo   refused, a push saved part done carries on the same, the nightly groom evens pushed snow, and the next 24
echo   hours of the crews change nothing in the game and allocate nothing.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~PushJobTests|FullyQualifiedName~GroomingTests" <nul | findstr /l /c:"Passed" /c:"Failed" /c:"error"
echo.
pause
echo   Part 2: the game (rebuilding it first, a few minutes).
call :buildplayer
if not exist "%GAME%" goto done
set "PU437=%LOCALAPPDATA%\SkiAreaDesignChallenge-push437"
if exist "%PU437%" rmdir /s /q "%PU437%"
mkdir "%PU437%"
echo   The game opens on the drawn resort in mid November with two groomers and a row of 13 ft gun whales on the
echo   upper half of one run. A scratch copy: your saves stay untouched. Then try:
echo   1. Analysis (Tab), Grooming. The bar reads Next 24 h with the hours of work and the hours that fit; the strip
echo      runs from Now through each shift with its crews, and says No crew where a groomer has none.
echo   2. Needs you names the run with the whales. On its row click Push: the menu lists Light, Medium and High
echo      with the hours each takes and what it leaves. Choose one.
echo   3. The row reads Closed and its level; its trail card says the same. The bar now counts the push, and the
echo      part the 24 hours leave over reads as pushing that carries on.
echo   4. Run the clock: the groomers work the push shift after shift. When it is done the trail goes back to Groom
echo      and opens by its usual rule. Click Groom on a pushed row to cancel a push.
echo   5. Equipment: set a shift's crews to 0 and see No crew on the strip and fewer hours fitting.
pause
start "" "%GAME%" -data "%PU437%" -notitle -offline -drawnresort -groomers 2 -simopen -paintwhale 13 -whalerow 150 -whaleupper -simto 11-15
pause
goto menu

:bb2major
rem Bug Bash 2 Major batch: BB33 (the centreline smoothing) and BB34 (crew pins shown at once while paused).
chcp 65001 >nul
echo.
echo   Part 1 (.NET, about a minute): centrelines over wide-then-narrow bends, an S through a narrow neck and a
echo   right angle never turn back on themselves or leave the paint; a crew pin set while paused shows at once at
echo   noon, in the evening, at 11 PM and at 3 AM.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~BB33|FullyQualifiedName~BB34|FullyQualifiedName~TR03" <nul | findstr /l /c:"Passed" /c:"Failed" /c:"error"
echo.
pause
echo   Part 2: the game (rebuilding it first, a few minutes).
call :buildplayer
if not exist "%GAME%" goto done
set "BB2M=%LOCALAPPDATA%\SkiAreaDesignChallenge-bb2major"
if exist "%BB2M%" rmdir /s /q "%BB2M%"
mkdir "%BB2M%"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\saves\copy-newest-save.ps1" -Scratch "%BB2M%"
set /p PICK=<"%BB2M%\pick.txt"
if "%PICK%"=="none" echo   None of your saves has a simulation yet: save a game once the clock has run, then try again.
if "%PICK%"=="none" goto bb2majorend
echo.
echo   A scratch copy of %PICK%: your own saves stay untouched. Then try:
echo   BB33 1. Trails: paint a wide top (200 ft) and carry on down with a narrow brush (30-40 ft) round a bend or
echo           an S. Grade it. The centreline follows the middle smoothly: no right-angle jogs, no hairpin.
echo        2. Edit an existing trail where the line went crazy: it should come out smooth now.
echo   BB34 3. Pause the clock. Analysis (Tab), Grooming, Equipment: tick and untick the Swing and Night boxes.
echo           Each box changes at once, without running the clock. Try by day and again after midnight.
pause
start "" "%GAME%" -data "%BB2M%" -offline -continue
:bb2majorend
pause
goto menu

:bb36ground
rem Bug Bash 2 BB36: Remove takes out one shaped trail's stretch; built ground and clearing are permanent at the player's save.
chcp 65001 >nul
echo.
echo   Part 1 (.NET, about a minute): a split-off trail removed leaves the trail it came from, and the other way
echo   round; a middle stretch removed leaves a run above and below; a saved trail's ground and trees stay when it
echo   goes, work since the save still rolls back, undo past a save leaves the ground; save v21 reads and writes.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~BB36|FullyQualifiedName~TrailStretchCutTests|FullyQualifiedName~TwentyOne" <nul | findstr /l /c:"Passed" /c:"Failed" /c:"error"
echo.
pause
echo   Part 2: the game (rebuilding it first, a few minutes).
call :buildplayer
if not exist "%GAME%" goto done
set "BB36G=%LOCALAPPDATA%\SkiAreaDesignChallenge-bb36ground"
if exist "%BB36G%" rmdir /s /q "%BB36G%"
mkdir "%BB36G%"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\saves\copy-newest-save.ps1" -Scratch "%BB36G%"
set /p PICK=<"%BB36G%\pick.txt"
if "%PICK%"=="none" echo   None of your saves has a simulation yet: save a game once the clock has run, then try again.
if "%PICK%"=="none" goto bb36groundend
echo.
echo   A scratch copy of %PICK%: your own saves stay untouched. Then try:
echo   1. Trails, Edit: pick a built trail, Edit sections. Set Click to Cut and click partway down it, then back
echo      to Choose sections and right-click the lower section: it becomes a trail of its own. Done.
echo   2. Trails, Remove: hover each part. Only the one under the pointer lights. Click the split-off one, Remove.
echo      The trail it came from stays, with its grading and its paint above the cut.
echo   3. Remove a trail, a lift or a pond built before this save: its graded ground and cleared trees stay.
echo   4. Build something new, then remove it without saving: its ground and trees go back. Ctrl+Z brings it back.
echo   5. Build something, save the game, then remove it and undo past the save: it comes back, its ground stays.
pause
start "" "%GAME%" -data "%BB36G%" -offline -continue
:bb36groundend
pause
goto menu

:bb2groom
rem Bug Bash 2 grooming batch: BB54 warning from the trail's state, BB42 two pushes at once, BB55 worked snow is no pile, BB58 the till's floor.
chcp 65001 >nul
echo.
echo   Part 1 (.NET, a few minutes): the piles warning under every order but Push; two trails pushed at once end
echo   exactly as each pushed alone; a Light push's rise offers no second push; a till never leaves the snow it
echo   works under 12 in; the narrowing run and the round end stay pinned.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~BB54|FullyQualifiedName~BB42|FullyQualifiedName~BB55|FullyQualifiedName~BB58|FullyQualifiedName~BB102" <nul | findstr /l /c:"Passed" /c:"Failed" /c:"error"
echo.
pause
echo   Part 2: the game (rebuilding it first, a few minutes).
call :buildplayer
if not exist "%GAME%" goto done
set "BB2GR=%LOCALAPPDATA%\SkiAreaDesignChallenge-bb2groom"
if exist "%BB2GR%" rmdir /s /q "%BB2GR%"
mkdir "%BB2GR%"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\saves\copy-newest-save.ps1" -Scratch "%BB2GR%"
set /p PICK=<"%BB2GR%\pick.txt"
if "%PICK%"=="none" echo   None of your saves has a simulation yet: save a game once the clock has run, then try again.
if "%PICK%"=="none" goto bb2groomend
echo.
echo   A scratch copy of %PICK%: your own saves stay untouched. Then try:
echo   1. Snowmaking: make a big pile on a thin closed trail. Grooming tab: set that trail to Skip, then Till.
echo      Either way it still warns that deep snow keeps the run closed. Close a covered trail yourself: no warning.
echo   2. Push that trail at Light and let it finish. The gentle rise it leaves no longer reads as deep snow and
echo      offers no second push. A new pile up the run still does.
echo   3. Push two trails side by side at the same time: both finish and neither undoes the other.
echo   4. Let a few nights run on a groomed trail with fresh powder beside older snow: no groomed cell drops
echo      under 12 in (the snow card's depth).
echo   5. BB102: a trail you built with Edit run out of parts of other runs. Grooming tab: set it to Every night,
echo      or Push it. Every run it holds part of is groomed or pushed, the parts you added included (whole runs:
echo      a run another trail also holds is worked all the way down).
pause
start "" "%GAME%" -data "%BB2GR%" -offline -continue
:bb2groomend
pause
goto menu

:bb2groomtab
rem Bug Bash 2 Grooming tab batch: BB66/BB71 the next 24 hours on a busy resort, BB65 the key's words, BB99 GQ05's hang, BB73 BG02.
rem BB103: v0.3.5's skip crash (the Auto guns read the trail snow while the hour's snow was still writing it).
chcp 65001 >nul
echo.
echo   Part 1 (.NET, a few minutes): a busy resort keeps its next 24 hours on the tab (24 runs, 16 groomers); the
echo   view still fits its 24 KB; the snow's hour allocates nothing, counted on the snow's own threads; GQ05 with
echo   the other grooming tests (BB99 was never a hang: the hour-long TP11 beside it tripped the hang guard); the
echo   Auto guns read the trail snow only once the hour's snow is done (BB103), and the snowmaking tests.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "(FullyQualifiedName~BB66|FullyQualifiedName~BB73|FullyQualifiedName~BG02|FullyQualifiedName~GO24|FullyQualifiedName~GO08|FullyQualifiedName~GroomingTests|FullyQualifiedName~SnowPlanTests)&TestCategory!=Heavy" <nul | findstr /l /c:"Passed" /c:"Failed" /c:"error"
echo.
pause
echo   Part 2: the game (rebuilding it first, a few minutes).
call :buildplayer
if not exist "%GAME%" goto done
rem Copies of all your saves in a demo folder that lasts: games you save in a demo stay for the next one.
set "BB2GT=%LOCALAPPDATA%\SkiAreaDesignChallenge-demo"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\saves\copy-my-saves.ps1" -Demo "%BB2GT%"
set /p PICK=<"%BB2GT%\pick.txt"
if "%PICK%"=="none" echo   None of your saves can open here (no save, or its area left the library).
if "%PICK%"=="none" goto bb2groomtabend
echo.
echo   The game opens at the title with copies of your %PICK%: pick any save under your area, and Save game
echo   as you like. Your own saves stay untouched; what you save here stays for later demos. Then try:
echo   0. BB103: on a game with Auto snow guns, skip ahead (a few days, through a warm spell). It no longer crashes.
echo   1. Analysis, Grooming. The strip says "Next 24 h" and runs from now through tomorrow: tonight's swing and
echo      night, and the day shift, with every groomer's work on its lane.
echo   2. The map's key reads "Grooming · next 24 h", "Groomed in the next 24 h" and "Nothing in the next 24 h".
echo      Switch to Last night: the key says last night.
echo   3. Make it busy: buy a few groomers, Push three or four trails. The tab still shows the next 24 hours. If
echo      ever it can't, the budget line says "the next 24 h are too full to draw" instead of switching quietly.
echo   4. Hover the budget line: if the drives between runs were too many to draw, it says so (gaps on the lanes).
pause
start "" "%GAME%" -data "%BB2GT%" -offline
:bb2groomtabend
pause
goto menu

:bb2snowspeed
rem Bug Bash 2 BB104: placing snow guns lagged on every click (each one was treated as a change to the whole resort).
chcp 65001 >nul
echo.
echo   Part 1 (.NET, about a minute): a snowmaking edit leaves every other part of the design the very same; the
echo   quick checks give the whole checks' answers; one gun among 400 on a 500-hydrant network is placed in a
echo   fraction of a millisecond; and the snowmaking tests.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "(FullyQualifiedName~SnowEditSpeed|FullyQualifiedName~SnowHydrant|FullyQualifiedName~SnowRoutes|FullyQualifiedName~SnowPlanTests|FullyQualifiedName~SimSnowmaking)&TestCategory!=Heavy" <nul | findstr /l /c:"Passed" /c:"Failed" /c:"error"
echo.
pause
echo   Part 2: the game (rebuilding it first, a few minutes).
call :buildplayer
if not exist "%GAME%" goto done
rem Copies of all your saves in the demo folder that lasts (as 188): games you save in a demo stay for the next one.
set "BB2SS=%LOCALAPPDATA%\SkiAreaDesignChallenge-demo"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\saves\copy-my-saves.ps1" -Demo "%BB2SS%"
set /p PICK=<"%BB2SS%\pick.txt"
if "%PICK%"=="none" echo   None of your saves can open here (no save, or its area left the library).
if "%PICK%"=="none" goto bb2snowspeedend
echo.
echo   The game opens at the title with copies of your %PICK%: load the one with your snowmaking. Your own saves
echo   stay untouched; what you save here stays for later demos. Then try:
echo   1. Snowmaking, Snow gun, Do: Place. Click guns onto free hydrants as fast as you like, twenty or thirty
echo      in a row. Each gun stands at once and the game keeps moving: no pause on the click, the skiers and the
echo      trail names never blink, and the trails' snow keeps its detail. The very first gun after the game opens
echo      still pauses a quarter second: that one is logged as BB106.
echo   2. Do: Hydrant. Add hydrants along a water line the same way. Then Do: Fill hydrants and click the line.
echo   3. Water line tool: lay a short line off an existing one. It takes the same quick path, but the timing
echo      run only clicks hydrants and guns: say so if a line still pauses.
echo   4. The numbers still follow: pick the Pipe pressure layer (or open a gun's card) and the pressures settle
echo      about a second after your last click (it was two).
echo   Measured on a copy of your newest save: the slowest frame after a gun click was 1,073 ms, now 14 ms
echo   typical. The worst clicks are 20 to 22 ms, just over the 20 ms target (a still frame there is 9 ms):
echo   say whether that reads as smooth to you.
echo   Not in this one: taking parts out. That is demo 193 (BB105).
pause
start "" "%GAME%" -data "%BB2SS%" -offline
:bb2snowspeedend
pause
goto menu

:bb2snowedit
rem Bug Bash 2 BB105: nothing in the snowmaking network could be taken out, and a double click stood two guns on one spot.
chcp 65001 >nul
echo.
echo   Part 1 (.NET, about a minute): a water line goes with or without its guns, a hydrant goes and its gun
echo   stays unhooked, a line's end doesn't go alone, a new gun stands 6 ft clear of every other gun, and the
echo   snowmaking tests.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "(FullyQualifiedName~SnowRemove|FullyQualifiedName~SnowEditSpeed|FullyQualifiedName~SnowHydrant|FullyQualifiedName~SnowRoutes)&TestCategory!=Heavy" <nul | findstr /l /c:"Passed" /c:"Failed" /c:"error"
echo.
pause
echo   Part 2: the game (rebuilding it first, a few minutes).
call :buildplayer
if not exist "%GAME%" goto done
rem Copies of all your saves in the demo folder that lasts (as 188): games you save in a demo stay for the next one.
set "BB2SE=%LOCALAPPDATA%\SkiAreaDesignChallenge-demo"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\saves\copy-my-saves.ps1" -Demo "%BB2SE%"
set /p PICK=<"%BB2SE%\pick.txt"
if "%PICK%"=="none" echo   None of your saves can open here (no save, or its area left the library).
if "%PICK%"=="none" goto bb2snoweditend
echo.
echo   The game opens at the title with copies of your %PICK%: load the one with your snowmaking. Your own saves
echo   stay untouched; what you save here stays for later demos. Then try:
echo   1. A misclick. Snowmaking, Snow gun, Do: Place. Double-click beside a hydrant: one gun stands, and the
echo      gun in hand shows red over it. Then press X (the Remove tool) and click that gun: it goes at once.
echo   2. The Remove tool on other parts. Whatever is under the pointer lights red. A hydrant or an inline pump
echo      goes on the click. A water line or a pump house is selected first: the window says what goes with
echo      it, a second click or Enter removes it, Esc keeps it. "Guns too" (ticked) takes a line's guns with
echo      it; unticked, they stay where they stand, unhooked. Ponds and dams work as before.
echo   3. Close the tool (Esc) and press Ctrl+Z: the line comes back with its hydrants and guns, in one step.
echo   4. The cards. With no tool, click a gun, a hydrant, a water line or a pump house: each card has Remove.
echo      A line with guns has two buttons: "Remove, keep guns" and "Remove with N guns". Delete on the
echo      keyboard does the first. A hydrant at a line's end has no Remove: its card says to remove the line.
echo   5. Many guns at once. Snow gun, Do: Select, drag round some guns, then Remove.
echo   Not in this one: moving a gun or a pump house, the hydrant-and-gun in one click, and Fill on the
echo   pointer's side. Those come next (demo 194). Water lines and hydrants are removed, never moved.
pause
start "" "%GAME%" -data "%BB2SE%" -offline
:bb2snoweditend
pause
goto menu

:bb2snowplace
rem Bug Bash 2, faster gun placement (owner 2026-12-15): Add hydrant, the drag sweep, Fill's side, a hydrant's gun, Move.
chcp 65001 >nul
echo.
echo   Part 1 (.NET, about a minute): a hydrant brings its gun in one step, the spot a new hydrant takes beside a
echo   gun, Fill on either side of a line, the hydrants a drag passes, a gun moves and hooks again, and the
echo   snowmaking tests.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "(FullyQualifiedName~SnowPlace|FullyQualifiedName~SnowRemove|FullyQualifiedName~SnowEditSpeed|FullyQualifiedName~SnowHydrant|FullyQualifiedName~SnowRoutes)&TestCategory!=Heavy" <nul | findstr /l /c:"Passed" /c:"Failed" /c:"error"
echo.
pause
echo   Part 2: the game (rebuilding it first, a few minutes).
call :buildplayer
if not exist "%GAME%" goto done
rem Copies of all your saves in the demo folder that lasts (as 188): games you save in a demo stay for the next one.
set "BB2SP=%LOCALAPPDATA%\SkiAreaDesignChallenge-demo"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\saves\copy-my-saves.ps1" -Demo "%BB2SP%"
set /p PICK=<"%BB2SP%\pick.txt"
if "%PICK%"=="none" echo   None of your saves can open here (no save, or its area left the library).
if "%PICK%"=="none" goto bb2snowplaceend
echo.
echo   The game opens at the title with copies of your %PICK%: load the one with your snowmaking. Your own saves
echo   stay untouched; what you save here stays for later demos. Then try, all in Snowmaking, Snow gun:
echo   1. Sweep. Do: Place. Hold the button beside a water line and drag along it past a few free hydrants: a
echo      gun shows beside each as you pass it, on your side of the line. Let go: they are all built, one undo
echo      step. A plain click still places one gun (now when the button comes up).
echo   2. Add hydrant. Tick "Add hydrant" under Do. Click beside a stretch of water line with no free hydrant
echo      near: the gun stands where you clicked and a new hydrant appears on the line for it, one undo step.
echo   3. Fill hydrants. Hover a line from one side, then the other: the guns in hand swap sides with the
echo      pointer, and each aims away from the line (they used to aim back across it). Click to place them.
echo   4. Do: Hydrant. Pick a model under "Gun" (it says None), then click a water line: the hydrant comes with
echo      that gun beside it, on the pointer's side. Ctrl+wheel turns it before the click.
echo   5. Move. Close the tool, click a gun, press Move on its card: the gun rides the pointer. Click near
echo      another free hydrant: it stands there and hooks to it. Ctrl+Z puts it back.
echo   6. Water line. Draw a new line and press Enter. In "Hydrants and review" pick a model under "Gun" (it
echo      says None): a dot shows beside every hydrant. "Guns on" swaps them to the other side of the line.
echo      Break ground: the line, its hydrants and a gun on each are built, and one Ctrl+Z takes them all.
echo   Not in this one: moving a pump house. Water lines and hydrants are removed, never moved (demo 193).
pause
start "" "%GAME%" -data "%BB2SP%" -offline
:bb2snowplaceend
pause
goto menu

:bb2menus
rem Bug Bash 2 BB109 BB110 BB112 BB113 (owner, demoing 189 and 193 on 2026-12-15): menus closed by themselves while
rem the clock ran, a grooming or snowmaking setting froze the game, and the water answer hung after a pump change.
chcp 65001 >nul
echo.
echo   Part 1 (.NET, about a minute): the same snowmaking network sent again takes its answer with it (the card
echo   waited on "solving" for good), a grooming or snowmaking setting is known as one (nothing built or skied
echo   is redone), the snowmaking tests, and the boosters: a pump on a loop is named with the valve that ends
echo   it, only the guns that must stop are stopped, and only the pump over the pipe limit holds back.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "(FullyQualifiedName~SimSnowmakingTests|FullyQualifiedName~SnowEditSpeed|FullyQualifiedName~SnowRemove|FullyQualifiedName~SnowSolveTests)&TestCategory!=Heavy" <nul | findstr /l /c:"Passed" /c:"Failed" /c:"error"
echo.
pause
echo   Part 2: the game (rebuilding it first, a few minutes).
call :buildplayer
if not exist "%GAME%" goto done
rem Copies of all your saves in the demo folder that lasts (as 188): games you save in a demo stay for the next one.
set "BB2MN=%LOCALAPPDATA%\SkiAreaDesignChallenge-demo"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\saves\copy-my-saves.ps1" -Demo "%BB2MN%"
set /p PICK=<"%BB2MN%\pick.txt"
if "%PICK%"=="none" echo   None of your saves can open here (no save, or its area left the library).
if "%PICK%"=="none" goto bb2menusend
echo.
echo   The game opens at the title with copies of your %PICK%: load the one with your snowmaking. Your own saves
echo   stay untouched; what you save here stays for later demos. Then try:
echo   1. Menus with the clock running (any speed). Click a built trail, More details: open Grooming, the
echo      grooming priority, Make snow, the snow priority and the target, and leave each open for a few
echo      seconds. Each stays open until you pick or click away. The figures on the card keep moving behind it.
echo   2. The same in Analysis (Tab): Grooming and Snowmaking rows' menus, and a list's column menu.
echo   3. Settings feel. On the card and in both tabs, change a grooming setting, a priority, a snow target and
echo      Make snow a few times, paused and running. The game no longer freezes on the click (it was about a
echo      second each time on your resort).
echo   4. Pumps. With no tool, click an inline pump, Remove; then Ctrl+Z. Do the same with a pump house, and add
echo      an inline pump with its tool. The cards' Water line reads "solving" for about two seconds, then the
echo      answer; the lines get their colours back. It no longer stays on "solving".
echo   5. Leaving. After one of the changes above, close the game with the window's X without saving: it must
echo      still ask "Save before leaving?" (test runs now end without that question; the game you play never does).
echo   6. One card at a time. Click a trail, then a lift: the trail's card closes (they used to stack). Open a
echo      trail's card and click Pin in its head: it moves left of the column and stays while you click other
echo      trails, lifts, guns or skiers. Pin a second one. A pinned card closes with its own X, with Esc while
echo      the pointer is on it, or unpinned (Pinned) when the next card opens. Its menus and settings keep working.
echo   7. Boosters. Click a booster that sits on a loop of lines (yours on Line 2 read "at its power limit"
echo      with every gun off). Its card has a new Loop row naming the lines its water runs round, and a button
echo      "Close valve on ..." for the one valve that ends the loop and cuts nothing off. Press it: Status goes
echo      to "nothing past it is running" or "holding its setpoint" and Adds reads its full +300 psi. Ctrl+Z
echo      opens the valve again. Check network lists the same as "Pump on a loop" with the same button, and
echo      the Inline pump tool says so before you place a booster on a loop.
echo   8. Guns short of pressure. Turn many guns on at once: only the guns that must stop are stopped (half of
echo      the short ones went each round before, far more than needed), guns on a branch no pump can reach no
echo      longer take other lines' guns with them, and a stopped gun says what it would have had with every
echo      gun running. A pump over the pipe limit now holds back alone; the other pumps keep their pressure.
echo   Not in this one: a pin on the other cards (snowmaking parts, ponds, buildings, skiers, groomers; they
echo   close when another card opens, as before), moving guns and pump houses and the hydrant-and-gun in one
echo   click (demo 194).
pause
start "" "%GAME%" -data "%BB2MN%" -offline
:bb2menusend
pause
goto menu

:bb137snowdraw
rem Bug Bash 2 BB137 (snowmaking drawing is slow): on a resort with 277 guns the Snow pipes layer cost about 8 ms a
rem frame and the Snowmaking tab about 13 ms, because the pipes were laid out again every frame the camera moved and
rem hundreds of names were checked against each other. Now the pipes are laid out once per change and the graphics card
rem keeps their widths; names are checked only against their neighbours; the pointer is read again only when something moved.
rem Round 2 (owner 2026-12-20): hydrant and junction names only near the camera, names placed only when something moved,
rem and the hover's highlight is its own small drawing (it used to lay the whole network out again).
chcp 65001 >nul
echo.
echo   The game (rebuilding it first, a few minutes).
call :buildplayer
if not exist "%GAME%" goto done
set "BB137D=%LOCALAPPDATA%\SkiAreaDesignChallenge-demo"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\saves\copy-my-saves.ps1" -Demo "%BB137D%"
set /p PICK=<"%BB137D%\pick.txt"
if "%PICK%"=="none" echo   None of your saves can open here (no save, or its area left the library).
if "%PICK%"=="none" goto bb137snowdrawend
echo.
echo   The game opens at the title with copies of your %PICK%: load the one with the most snow guns. Your own
echo   saves stay untouched. Then try:
echo   1. Layers, Snow pipes on. Glide, turn and zoom the camera: it should stay smooth. The pipes keep the same
echo      width on screen, hydrants and junctions stay round, and a pipe behind a ridge still hides.
echo   2. Open Analysis, Snowmaking: guns' patches, pins and names, as before, and still smooth while you move.
echo   3. Maps: Water flow. The white arrows move along the pipes the way the water goes. Look three ways:
echo      from low over a pipe, straight down from overhead, and with only part of the network on screen. Near
echo      pipes show their arrows a little wider apart and far ones a little closer, as perspective does.
echo   4. Maps: Water pressure (red and white stripes over the pipe limit, grey dashes where no water reaches) and
echo      Friction loss (arrows again): the same patterns as before.
echo   5. Hover: move the pointer along a pipe. The readout at the bottom changes at once. Hold the pointer still
echo      and glide the camera: the lit part may take a blink to catch up.
echo   6. The names (pumps, hydrants, lines) never overlap. Hydrant and junction names show only within about
echo      600 m of the camera: zoom out and they go, zoom in and they come back. Pump and line names always show.
echo   7. Hover a pipe with the camera gliding: the highlight follows with no stutter.
pause
start "" "%GAME%" -data "%BB137D%" -offline
:bb137snowdrawend
pause
goto menu

:bb122turns
rem Bug Bash 2 BB122 (snowmaking analysis assumes every gun runs at once), owner 2026-12-20 on all four defaults: short
rem of water, whole trails wait in SG-07 v3's order (priority, a trail running tonight keeps its turn, then by trail);
rem a gun off for its turn is Waiting, not a problem; the Water line tool sizes for the line's own guns; the tab and a
rem pump house's card say how many guns can run at once.
chcp 65001 >nul
echo.
echo   Part 1 (.NET, under a minute): trails take turns, a running trail keeps its turn, a hopeless gun stays a problem.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~SnowSolveTests" <nul | findstr /l /c:"Passed" /c:"Failed" /c:"error"
echo.
pause
echo   Part 2: the game (rebuilding it first, a few minutes).
call :buildplayer
if not exist "%GAME%" goto done
set "BB122D=%LOCALAPPDATA%\SkiAreaDesignChallenge-demo"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\saves\copy-my-saves.ps1" -Demo "%BB122D%"
set /p PICK=<"%BB122D%\pick.txt"
if "%PICK%"=="none" echo   None of your saves can open here (no save, or its area left the library).
if "%PICK%"=="none" goto bb122turnsend
echo.
echo   The game opens at the title with copies of your %PICK%: load the one with the most snow guns. Your own
echo   saves stay untouched. Then try:
echo   1. Analysis, Snowmaking, Guns: All Guns. The summary reads "can run about N at once". The Problems count
echo      lists only guns that can't run even alone, not every gun waiting.
echo   2. The Trails page: a trail waiting for water reads "Waiting for water" (no warning). Running trails run
echo      most of their guns together, not a few on every trail.
echo   3. Click a waiting gun: its card reads "waiting for water, next in line" and says why.
echo   4. Set one trail to priority 1: on a cold night it runs first, and the low-priority trails wait.
echo   5. Check network (K) with Guns: every gun: the line reads "N waiting their turn for water".
echo   6. Draw a new Water line: Guns on it is for the line's own guns; Every gun on says how many would wait.
echo   7. A pump house's card with All Guns on: At once, "can run about N of M guns".
pause
start "" "%GAME%" -data "%BB122D%" -offline
:bb122turnsend
pause
goto menu

:bb2minorsnow
rem Bug Bash 2 Minor batch (owner 2026-12-20): BB94 (gun picker menu stays on the old choice): a switch lights the
rem choice clicked, in every tool; BB39 (snow pipes stuck on screen): while a snowmaking tool or Analysis, Snowmaking
rem shows the pipes, the Snow pipes row reads on, greyed, and says why; BB106 (first gun placed pauses the game): the
rem first click no longer builds every trail's footprint.
chcp 65001 >nul
echo.
echo   The game (rebuilding it first, a few minutes).
call :buildplayer
if not exist "%GAME%" goto done
set "MINORD=%LOCALAPPDATA%\SkiAreaDesignChallenge-demo"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\saves\copy-my-saves.ps1" -Demo "%MINORD%"
set /p PICK=<"%MINORD%\pick.txt"
if "%PICK%"=="none" echo   None of your saves can open here (no save, or its area left the library).
if "%PICK%"=="none" goto bb2minorsnowend
echo.
echo   The game opens at the title with copies of your %PICK%. Your own saves stay untouched. Then try:
echo   1. BB94: Snow gun tool. Click 10 ft, Fan, Fan tower in turn: the lit choice follows each click, and the
echo      gun in hand matches it. New guns: Auto / On lights too. The booster's Pushes and the pond's Fills as well.
echo   2. BB39: open the map layers (top right) with the Snow gun tool in hand: Snow pipes reads on, greyed, and
echo      its tooltip says why. Put the tool away: the row is yours again. The same with Analysis, Snowmaking.
echo   3. BB106: load the game and place one snow gun first thing: it lands with no pause.
pause
start "" "%GAME%" -data "%MINORD%" -offline
:bb2minorsnowend
pause
goto menu

:bb2readable
rem Bug Bash 2 BB123 (owner 2026-12-16): "very hard to see in game where water resources are actually going", "hover on
rem the pipe map and it tells the user in the display readout the water flow and pressure in any pipe at any location",
rem and a setting for snow gun icons as dots. Part 2 (the owner's mockup, gate passed 2026-12-16): Analysis, Snowmaking
rem behaves like Network, with a Maps menu (Water flow, Water pressure, Friction loss), the Guns dropdown and the guns'
rem patches. BB127 rides along: the Lifts row hides only the lifts' map lines and names.
chcp 65001 >nul
echo.
echo   Part 1 (.NET, under a minute): the way water takes to a hydrant, and that the pump house, the boosters,
echo   the climb and the friction on that way add up to the pressure there, with guns running and with none.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "(FullyQualifiedName~SnowTraceTests|FullyQualifiedName~SnowSolveTests)&TestCategory!=Heavy" <nul | findstr /l /c:"Passed" /c:"Failed" /c:"error"
echo.
pause
echo   Part 2: the game (rebuilding it first, a few minutes).
call :buildplayer
if not exist "%GAME%" goto done
rem Copies of all your saves in the demo folder that lasts (as 188): games you save in a demo stay for the next one.
set "BB2RD=%LOCALAPPDATA%\SkiAreaDesignChallenge-demo"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\saves\copy-my-saves.ps1" -Demo "%BB2RD%"
set /p PICK=<"%BB2RD%\pick.txt"
if "%PICK%"=="none" echo   None of your saves can open here (no save, or its area left the library).
if "%PICK%"=="none" goto bb2readableend
echo.
echo   The game opens at the title with copies of your %PICK%: load the one with your snowmaking. Your own saves
echo   stay untouched; what you save here stays for later demos. Then try:
echo   1. Open Analysis, Snowmaking. The ground turns to Snow depth, the weather clears, every pipe and gun shows,
echo      and each gun's patch lies on the ground as a dotted, shaded shape. In Layers the info rows and the Snow
echo      guns and Snow pipes rows are greyed while the tab is open; Pipe pressure is gone from the list.
echo   2. Maps, at the top of the tab: Water flow. Pipes shade from pale aqua to deep blue by how much water moves,
echo      their width is the pipe size, and white arrows move the way the water goes. The legend shows the scale.
echo      Each trail's name adds its guns and water ("7 guns - 406 gpm"), and lines and pumps add their gpm.
echo   3. Maps: Water pressure. Light to dark blue is enough for every gun, yellow-orange only for fan guns, deep
echo      orange for none, red and white stripes over the 1,000 psi pipe limit, grey dashes where no water reaches.
echo   4. Maps: Friction loss. Pale lavender to deep plum by psi lost per 1,000 ft, Low, Medium, High, with the
echo      arrows. Pick the map that is on again to turn it off.
echo   5. Guns, in the legend: All Guns shows every gun running; Current Plan the guns as you set them. The Check
echo      tool's switch is the same choice. With no gun running the legend says to try All Guns.
echo   6. Under the pointer: move along a pipe without clicking. The line at the bottom reads that spot in short
echo      words, for example 421 psi, Optimal, 406 gpm uphill, 12 psi lost per 1,000 ft, Medium; its colour chip
echo      is the map's colour there. Hydrants, guns, boosters and pump houses read their own figures.
echo   7. Click a gun high on the hill: Pressure and Gun needs, how many psi spare or short. Why this pressure adds it
echo      up from the pump house; Show path lights the lines its water takes. A gun over the pipe limit has a "!".
echo   8. Only snowmaking parts can be clicked while the tab is open. Close Analysis: your layers and weather are back.
echo   9. Layers, Lifts off: the lifts' map lines and names go, the lifts, chairs and riders stay.
echo  10. Gun dots: Esc, Settings, Interface, Snow gun icons: Dots or Pins, no restart.
pause
start "" "%GAME%" -data "%BB2RD%" -offline
:bb2readableend
pause
goto menu

:bb2boosters
rem Bug Bash 2 BB131, BB132 (owner 2026-12-16): "boosters appear to pump in loops without any source of water" and "I
rem cannot get water to the top of my mountain no matter what I do". Built in task 4.16's thread: one-way valves placed
rem by the compile (HY-06 v3, the owner's rule: where the way back comes down past the booster's own height), the
rem throttle from the water outward (HY-07 v3), and the booster tool's "Adds N psi here" (HY-05 v3).
chcp 65001 >nul
echo.
echo   Part 1 (.NET, under a minute): a booster on a loop circles nothing, hydrants on the way back keep their
echo   water, a pump house and a booster share the pipe limit from the water outward, and 500 guns with three
echo   boosters solve inside the budget.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "(FullyQualifiedName~SnowSolveTests|FullyQualifiedName~SnowTraceTests|FullyQualifiedName~SolveBenchTests)&TestCategory!=Heavy" <nul | findstr /l /c:"Passed" /c:"Failed" /c:"error"
echo.
pause
echo   Part 2: the game (rebuilding it first, a few minutes).
call :buildplayer
if not exist "%GAME%" goto done
rem Copies of all your saves in the demo folder that lasts (as 188): games you save in a demo stay for the next one.
set "BB2BO=%LOCALAPPDATA%\SkiAreaDesignChallenge-demo"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\saves\copy-my-saves.ps1" -Demo "%BB2BO%"
set /p PICK=<"%BB2BO%\pick.txt"
if "%PICK%"=="none" echo   None of your saves can open here (no save, or its area left the library).
if "%PICK%"=="none" goto bb2boostersend
echo.
echo   The game opens at the title with copies of your %PICK%: load the one with your boosters. Your own saves
echo   stay untouched; what you save here stays for later demos. Then try:
echo   1. Analysis, Snowmaking, Maps: Water flow, Guns: Current Plan, with no gun running. No line carries water
echo      round a loop any more, and nearly every gun has the pressure it needs (Maps: Water pressure). In the
echo      three-booster game the highest gun reads about 185 psi and needs 200.
echo   2. Small arrow marks sit on the lines that lead back to a booster's inlet: its one-way valves, placed by
echo      the game. Click one: its booster's card opens, with a One-way valves row that names the lines.
echo   3. The booster's card: In, out and Adds. A booster the pipe limit holds reads like "+200 psi of 350 psi",
echo      with Status "held to the pipe limit". "Pump on a loop" and its Close valve button are gone.
echo   4. Click the highest gun: Pressure, and Why this pressure adds it up through the booster.
echo   5. Toolbox, Snow, Inline pump (I): move along a line without clicking. The message says what a booster
echo      would add at that spot, for example "Adds 300 psi here: 611 psi in, 911 psi out", or low on the hill
echo      "Adds only 200 psi here: the line already carries 800 psi and the pipe limit is 1,000 psi". Click to
echo      place it: on a loop its valves place themselves. Watch for any stutter while the pointer moves.
echo      Before clicking, set Horsepower (250 to 2,000) and Pushes (Away from the house, Towards it; Enter flips
echo      too) in the tool's window: the booster is placed with both.
echo   6a. The flip fault you reported: place a booster the wrong way (Pushes: Towards it), then Flip on its card.
echo      It should read the same as one placed the right way. If it does not, tell me the line and the steps.
echo   6. Turn a booster off on its card: its valve marks go. Turn it on: they come back.
echo   7. Booster size (BB121): the booster's card has -250 hp and +250 hp, from 250 to 2,000 hp, and a row
echo      "Holds it to 1,214 gpm" that grows with the horsepower. Set Guns: All Guns, then raise a booster that
echo      reads "at its power limit": it adds more. The pump house has the same: -250 hp and +250 hp on its
echo      card (250 to 5,000 hp, as its floor allows), and a Pump slider in the Pump house tool before placing.
echo   8. Line end not joined: Toolbox, Snow, Check network. Your Line 21 should be listed: "Line 21 ends 32 ft
echo      from Line 11 and is not joined to it". Extend its end onto Line 11 and the problem goes.
echo   9. Water flow map, the legend's Show: "10 gpm and up" (the default) draws any line carrying less water
echo      than one gun draws as no flow; "All water" shows every trickle as before.
pause
start "" "%GAME%" -data "%BB2BO%" -offline
:bb2boostersend
pause
goto menu

:snowmenus
rem Owner 2026-12-17: "fix all snowmaking menus. the snowguns overlap, the background isn't big enough". Task 4.16's thread.
chcp 65001 >nul
echo.
echo   The game is rebuilt first (a few minutes), then opens on copies of your saves.
call :buildplayer
if not exist "%GAME%" goto done
set "SNM=%LOCALAPPDATA%\SkiAreaDesignChallenge-demo"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\saves\copy-my-saves.ps1" -Demo "%SNM%"
echo.
echo   What to look at (open a game, then Toolbox, Snowmaking):
echo   1. The tray: its background now holds all ten tools, and the Infrastructure tab is not cut.
echo   2. Snow gun: Model is three choices to a row; Do's four choices each fit their words.
echo   3. Inline pump: the slider's label reads Power and is not cut.
echo   4. Click the pump house: its card's buttons sit in pairs (psi, cfm, hp), Remove on its own row.
echo   5. Any other tool's window with a switch (a lift, a trail): its choices should still look right.
pause
start "" "%GAME%" -data "%SNM%" -offline
pause
goto menu

:bb2pertrail
rem Bug Bash 2 BB126 (owner 2026-12-16): "GROOMING SHOULD BE PER TRAIL, NOT PER ORIGINAL PAINTED RUN PLEASE". The
rem simulation's trail is the player's trail (rule SN-38): network, snow layout, grooming, Push, orders, snow plan, mowing.
chcp 65001 >nul
echo.
echo   Part 1 (.NET, about a minute): a resort of whole runs behaves byte for byte as before; a trail joined from two
echo   runs is one trail from top to bottom; a trail keeps its state when an edit gives it a new id; and a trail split
echo   off the bottom of a run takes a Push alone while the upper trail is left as it is. Then trail edits: random
echo   edits a player can make (move ends, route, take out, cut, undo, redo) leave every trail holding what it
echo   held and naming its ends as they are; a trail whose end moved away stays put through the next reshape.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~TrailUnitTests|FullyQualifiedName~TrailLineTests|FullyQualifiedName~TrailStretchCutTests|FullyQualifiedName~TrailEditPropertyTests" <nul | findstr /l /c:"Passed" /c:"Failed" /c:"error"
echo.
pause
echo   Part 2: the game (rebuilding it first, a few minutes).
call :buildplayer
if not exist "%GAME%" goto done
rem Copies of all your saves in the demo folder that lasts (as 188): games you save in a demo stay for the next one.
set "BB2PT=%LOCALAPPDATA%\SkiAreaDesignChallenge-demo"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\saves\copy-my-saves.ps1" -Demo "%BB2PT%"
set /p PICK=<"%BB2PT%\pick.txt"
if "%PICK%"=="none" echo   None of your saves can open here (no save, or its area left the library).
if "%PICK%"=="none" goto bb2pertrailend
echo.
echo   The game opens at the title with copies of your %PICK%: load the one with your split and joined trails. Your
echo   own saves stay untouched; what you save here stays for later demos. Then try:
echo   1. Analysis, Grooming. One row per trail as you named it. A trail split off another (an Upper or a Lower)
echo      has its own row with its own times; none of them reads "nothing in the next 24 h" just for being split.
echo   2. Click a split-off trail, More details: Push is not greyed out. Choose Push, Medium. Only that trail closes
echo      and goes into Push; the trail above or below it on the same painted run stays in Groom.
echo   3. A trail joined from two painted runs: choose Push, High. It is accepted or refused once, for the whole
echo      trail, and when it runs the snow is levelled from its top to its bottom, the middle too.
echo   4. Set two trails that share a painted run to different grooming (one Every night, one Never). Next morning
echo      the first is groomed and the second is not.
echo   5. Edit sections: add a stretch to a trail in Push, or cut one in two. The trail that keeps its top keeps
echo      its order, its Push and its settings; a trail the edit made new starts in Groom.
echo   6. Snowmaking tab: each trail's guns, Make snow, Prio and Target are that trail's; a gun counts for the trail
echo      it stands on, not for the whole painted run.
echo   7. Hover a groomer at night: it names the trail it works, and it drives that trail from its top to its
echo      bottom across the join.
echo   Trail edits (BB126):
echo   8. Your Larry's and OMotM: they look as before. Now Move ends or Repaint the run under one of them (Run 2
echo      for Larry's): the trail keeps the stretch it had and ends where it ended; nothing runs on down the hill.
echo   9. Pick a trail that uses part of a run and Remove it, leaving less than 100 ft of the run above or below:
echo      that little piece goes too. The piece below, if longer, is "Lower" and the run's name.
echo  10. Undo both: each comes back in one step, the trails as they were.
pause
start "" "%GAME%" -data "%BB2PT%" -offline
:bb2pertrailend
pause
goto menu

:groomareas438
rem Task 4.38 Gate 1 (BB134, owner 2026-12-17): Analysis, Grooming shades each trail's whole area by status or by the
rem hours since its last groom, instead of coloured centre lines.
chcp 65001 >nul
echo.
echo   Part 1 (Unity, a few minutes): the snow keeps each square's trail only while the map is open, every square
echo   holds its own trail, the colours upload only when one changes, and the terrain's own shader fills a run in
echo   its colour, leaves the ground beside it as it is and draws a dark line round its edge. Where trails meet,
echo   the easier one owns a crossing and the one that carries on owns a merge; a groomed edge eases into the
echo   other trail and never moves its snow.
call :projectfree || goto groomareas438end
"%UNITY%" -batchmode -force-gfx-mt -projectPath "%~dp0." -runTests -testPlatform EditMode -testFilter "MountainPlanner.Tests.GroomAreaMapTests;MountainPlanner.Tests.SeamTests;MountainPlanner.Tests.TrailSnowLayoutTests" -testResults "%~dp0test-results\groomareas438.xml" -logFile "%~dp0test-results\groomareas438.log" <nul
if errorlevel 1 (echo   A test failed: see test-results\groomareas438.xml) else (echo   The tests passed.)
echo.
pause
echo   Part 2: the game (rebuilding it first, a few minutes).
call :buildplayer
if not exist "%GAME%" goto groomareas438end
set "GA438=%LOCALAPPDATA%\SkiAreaDesignChallenge-demo"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\saves\copy-my-saves.ps1" -Demo "%GA438%"
set /p PICK=<"%GA438%\pick.txt"
if "%PICK%"=="none" echo   None of your saves can open here (no save, or its area left the library).
if "%PICK%"=="none" goto groomareas438end
echo.
echo   The game opens at the title with copies of your %PICK%. Your own saves stay untouched. Load one, then:
echo   1. Analysis, Grooming. Each trail is filled edge to edge in its colour for tonight, with a thin dark line
echo      between trails. No coloured centre lines. Off the trails the ground looks as it always does.
echo   2. Hover a row in the table, or a block on the night strip: that trail's area turns lighter and the
echo      other trails fade back until you move off it.
echo   3. Put a trail in Push (its row's Groom menu): its area turns light blue, Being pushed in the key.
echo      Trails groomed tonight are light green.
echo   4. In the key on the right, Map: pick Last groomed. A heat map: green for just groomed, then yellow,
echo      orange and red the longer since; a trail never groomed, or snowed over since, is dark brown.
echo      Pick Status to go back.
echo   5. Open a groomer's card on Equipment: its trails tonight are green and its drives show as blue lines.
echo   6. Close Analysis: the info layer you had (slope, snow depth...) comes back.
echo   7. Where trails cross (Run 13 over Runs 10 to 12), the map fills the easier trail unbroken across the
echo      harder one. Where one trail merges into another, the one that carries on owns the joined part.
echo   8. Let a night pass (or skip to morning) and look at a crossing with the map off: no ledge at the line
echo      where a groomed trail meets the other; its depth slopes into the other over about 2 m.
echo   9. Change a trail's rating: the map changes owner at once, the snow does not. After that trail's next
echo      groom the snow follows.
pause
start "" "%GAME%" -data "%GA438%" -offline
:groomareas438end
pause
goto menu

:snowtab416
rem Task 4.16 commit 4 (SM-08 v2, SM-02 v6): Analysis, Snowmaking and No target. A scratch data root.
chcp 65001 >nul
echo.
echo   Part 1 (.NET, about a minute): a trail with no target never stops for depth while its twin under the same
echo   snow with a 12 in target stops at once; No target is a choice like any depth, one undo step, kept by the
echo   design bytes; the worker's mean depth and share at target for every trail with a gun.
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~SnowPlanTests|FullyQualifiedName~TrailSnowmakingTests" <nul | findstr /l /c:"Passed" /c:"Failed" /c:"error"
echo.
echo   Part 1b (the editor's test runner, a few minutes; close Unity first): the tab's model from a solved network
echo   (no network, rows and order, usable water and runtime left, No target, the pumps, the problems, the same
echo   snapshot giving the same model) and the HUD's check that the tab fills.
set "ST416T=%~dp0test-results\p4-16"
if not exist "%ST416T%" mkdir "%ST416T%"
"%UNITY%" -batchmode -projectPath "%~dp0." -runTests -testPlatform EditMode -testFilter "SnowTabModelTests|HudTests|TrailCardModelTests" -testResults "%ST416T%\editmode-snowtab.xml" -logFile "%ST416T%\editmode-snowtab.log" <nul
findstr /r /c:"testcasecount=.* result=" "%ST416T%\editmode-snowtab.xml"
echo.
pause
echo   Part 2: the game (rebuilding it first, a few minutes).
call :buildplayer
if not exist "%GAME%" goto done
set "ST416=%LOCALAPPDATA%\SkiAreaDesignChallenge-snowtab416"
if exist "%ST416%" rmdir /s /q "%ST416%"
mkdir "%ST416%"
echo   The game opens on the demo mountain on November 5, paused, and builds the test line by itself: a pond, a pump
echo   house, a water line with 12 guns On, a run under them (Gun Run), a quad, two groomers and two branch lines
echo   with guns on Auto. A scratch copy: your saves stay untouched. Then try:
echo   1. Before anything runs: Analysis (Tab), Snowmaking. The summary reads the guns making snow of all, the wet
echo      bulb at the base and the summit, Water flow, Pumping and Compressors.
echo   2. Play into the night (under 28 F wet bulb). Trails: each trail with guns has its Make snow tick, Prio, Target,
echo      the guns running of all (or why none run: Too warm, Target met, Too windy, No snowmaking), its average
echo      depth now, the share at its target, and the gpm and cfm its guns draw now. Not on a trail is the last row.
echo      The filters: All, Making snow, Waiting, Off.
echo   3. Untick Gun Run's Make snow: every gun on it goes Off (red pins) and the row reads No snowmaking. Ctrl+Z
echo      puts them all back in one step. Hover the tick first: it says how many guns were set by hand.
echo   4. Gun Run's Target menu: pick No target, keep making snow. The button reads None, At target shows a dash,
echo      and its Auto guns never stop for depth. Its card (More details, Snow guns) offers the same choice and its
echo      live line says so. Pick 12 in: once three quarters of the run hold it the row reads Target met.
echo   5. Prio: pick 1 or 5; the list sorts by priority. Each choice is one Ctrl+Z. A menu left open holds the list
echo      still until it closes.
echo   6. Hover a trail's row: the trail lights on the map. Click the row (not a button): its card opens.
echo   7. Water and pumps. Water sources: the pond's Usable water bar and Left count only the water above its
echo      minimum pool; In and Out are the flow now; Runtime left is how long that lasts (amber under 48 h, a dash
echo      when it is not falling). Pumps: the pump house's gpm, the head it adds (hover for psi), its Pump load, its
echo      Air and its Status. Hover the pond's row: its shore lights. Click it: its card. Hover and click the pump
echo      house's row the same way (turn Layers, Snow pipes on to see its light).
echo   8. Problems: close a valve on the water line's card, or let the pond run down. The Problems tab gets a dot
echo      (red when a problem stops guns), the line on the right counts them, and each has Show me, which lights
echo      the parts and flies there. It is Check network's list (K), with a pump at its power limit and a source
echo      under 48 h added.
echo   9. A new resort with no snowmaking (Esc, Exit to title, any map): the tab says how to begin.
pause
start "" "%GAME%" -simto 11-05 -gunline -data "%ST416%" -notitle
goto done

:reopenclock
rem 4.07 hotfix (finding B2c-5): a save's simulation is read once the design's network is in, not before.
chcp 65001 >nul
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
set "RC=%LOCALAPPDATA%\SkiAreaDesignChallenge-reopenclock"
if exist "%RC%" rmdir /s /q "%RC%"
mkdir "%RC%"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\saves\copy-newest-save.ps1" -Scratch "%RC%"
set /p PICK=<"%RC%\pick.txt"
if "%PICK%"=="none" echo   None of your saves has a simulation yet: save a game once the clock has run, then try again.
if "%PICK%"=="none" goto reopenclockend
echo.
echo   The scratch copy: %PICK%
echo   Run 1, as before the fix: the game opens the save; watch for "The save's clock couldn't be read, so it starts
echo   over" and the date back at October 1. Quit the game (no need to save).
pause
start "" /wait "%GAME%" -data "%RC%" -offline -continue -simnowait -logFile "%RC%\before.log"
echo   Run 2, with the fix: the clock waits a few seconds for the trail network, then the date and the snow are as
echo   you saved them, with no toast. Quit the game.
pause
start "" /wait "%GAME%" -data "%RC%" -offline -continue -logFile "%RC%\after.log"
echo.
echo   Before the fix:
findstr /l /c:"[Saves] Opened" /c:"restored the save" /c:"didn't read" "%RC%\before.log"
echo   With the fix:
findstr /l /c:"[Saves] Opened" /c:"waits for its network" /c:"the network came" /c:"didn't come" /c:"restored the save" /c:"didn't read" "%RC%\after.log"
:reopenclockend
pause
goto menu

:snowshots
rem Task 4.15 PR B: the tool tests (no Unity window), then the scripted pictures in the release game.
chcp 65001 >nul
call :projectfree || goto done
set "SNT=%~dp0test-results\p4-15"
if not exist "%SNT%" mkdir "%SNT%"
echo The Snowmaking tools' tests (EditMode, a few minutes):
"%UNITY%" -batchmode -projectPath "%~dp0." -runTests -testPlatform EditMode -testFilter "SnowToolTests|SnowCardTests|WaterToolTests" -testResults "%SNT%\editmode-snowtools.xml" -logFile "%SNT%\editmode-snowtools.log" <nul
if errorlevel 1 (echo   A test failed: see test-results\p4-15\editmode-snowtools.xml & goto done)
echo   Passed.
call :buildplayer
if not exist "%GAME%" goto done
set "SN132=%LOCALAPPDATA%\SkiAreaDesignChallenge-snow132"
if exist "%SN132%" rmdir /s /q "%SN132%"
mkdir "%SN132%"
if exist "%SNT%\shots" rmdir /s /q "%SNT%\shots"
echo The pictures (the game drives the tools by itself; about 3 minutes, then it quits):
"%GAME%" -snowseed -simto 01-15 -data "%SN132%" -notitle -snowshots "%SNT%\shots" -logFile "%SNT%\snowshots.log" <nul
findstr /c:"[SnowShots]" "%SNT%\snowshots.log"
start "" "%SNT%\shots"
goto done

:gondolalab
call :projectfree && call :buildliftlab
if not exist "%LIFTLAB%" goto done
echo Starting the Lift Lab on the Sessellift G8 gondola. Z this view, L LOD, N snow, C colour, T turntable, H help, Esc quit.
start "" "%LIFTLAB%" -mode gondola
goto menu

:fangunlab433
rem Task 4.33 Gate 3: the CSE Super Lynx (head on its carriage) in the Lift Lab. Always rebuilt, so the Lab is this branch's.
call :projectfree && call :buildliftlab
if not exist "%LIFTLAB%" goto done
echo Starting the Lift Lab on the CSE Super Lynx fan gun. [ ] tilt, O plumes and fan, L LOD, Shift+8 the field, H help, Esc quit.
start "" "%LIFTLAB%" -mode fangun
goto menu

:fantowerlab433
rem Task 4.33 Gate 3 (build 3): the CSE Super Lynx on its platform tower in the Lift Lab. Always rebuilt, so the Lab is this branch's.
call :projectfree && call :buildliftlab
if not exist "%LIFTLAB%" goto done
echo Starting the Lift Lab on the fan gun tower. , . swivel, [ ] tilt, / sweep, O plumes, L LOD, Shift+0 the field, H help, Esc quit.
start "" "%LIFTLAB%" -mode fantower
goto menu

:snowcatlab433
rem Task 4.33 Gate 3 (build 4): the Skogkatt 800 W groomer in the Lift Lab. Always rebuilt, so the Lab is this branch's.
call :projectfree && call :buildliftlab
if not exist "%LIFTLAB%" goto done
echo Starting the Lift Lab on the groomer. ; ' pick a part, [ ] move it, \ drive, / show off, Enter night, L LOD, Shift+2 the field, H help, Esc quit.
start "" "%LIFTLAB%" -mode snowcat
goto menu

:groomers433
rem Task 4.33 Gate 4 PR A (GO-13 v2): the groomers as their machines on the mountain. A scratch data root.
chcp 65001 >nul
call :buildplayer
if not exist "%GAME%" goto done
rem The built-in Jackson Hole demo: without -package -notitle opens your own library's newest Jackson Hole, or its first area.
set "DEMOPKG="
for /d %%P in ("%~dp0Builds\Windows\SkiAreaDesignChallenge_Data\StreamingAssets\Demo\*") do set "DEMOPKG=%%P"
if not defined DEMOPKG (echo   This build has no Jackson Hole demo inside it. & goto done)
set "GM191=%LOCALAPPDATA%\SkiAreaDesignChallenge-groomers191"
if exist "%GM191%" rmdir /s /q "%GM191%"
mkdir "%GM191%"
echo.
echo   The game opens on the drawn test resort (a scratch copy: your saves stay untouched) with eight free Skogkatt
echo   800 W groomers from the dev tool. It skips to January 4 and runs that day on to 8 PM, then pauses (about
echo   five minutes; in November its runs are too bare to groom). Then try:
echo   1. Zoomed out, each groomer is its amber dot. Zoom in on one: the dot gives way to the machine.
echo   2. Press play at 1x. A working machine drives down its pass, tiller down and turning, turns on the spot at
echo      the end and comes back up the next pass. Its tracks roll with the ground it covers.
echo   3. A machine between runs drives with its blade and tiller raised and its wings folded.
echo   4. The night runs far faster than a machine drives, so a machine shows its run and its job, not how far
echo      the sim has got: when its job moves to a far run it is put there.
echo   5. Hover a machine: its label names the groomer, its model and its job, as the dot's did.
echo   6. Skip to morning (or wait): the machines stand in the depot's row at the foot of the lowest lift, each in
echo      its own place, facing down the run, lamps off.
echo   The floodlight pools on the snow and the flashing beacons are demo 192.
pause
start "" "%GAME%" -data "%GM191%" -notitle -package "%DEMOPKG%" -offline -drawnresort -groomers 8 -simopen -simto 01-04 -simhour 20
pause
goto menu

:groomlights433
rem Task 4.33 Gate 4 PR B (GO-13 v2): the groomers' floodlights and strobes. A scratch data root.
chcp 65001 >nul
call :buildplayer
if not exist "%GAME%" goto done
rem The built-in Jackson Hole demo: without -package -notitle opens your own library's newest Jackson Hole, or its first area.
set "DEMOPKG="
for /d %%P in ("%~dp0Builds\Windows\SkiAreaDesignChallenge_Data\StreamingAssets\Demo\*") do set "DEMOPKG=%%P"
if not defined DEMOPKG (echo   This build has no Jackson Hole demo inside it. & goto done)
set "GM192=%LOCALAPPDATA%\SkiAreaDesignChallenge-groomers192"
if exist "%GM192%" rmdir /s /q "%GM192%"
mkdir "%GM192%"
echo.
echo   The game opens on the drawn test resort (a scratch copy: your saves stay untouched) with eight free Skogkatt
echo   800 W groomers from the dev tool. It skips to January 4 and runs that day on to 8 PM, then pauses (about
echo   five minutes). Press play at 1x and wait for the swing shift to drive out. Then look for:
echo   1. Each working machine throws a long white pool of light up the run ahead of it and a short one behind,
echo      over its tiller. The light lies on the snow, the moguls, the trees and the lift steel, and follows the slope.
echo   2. The amber beacons on the cab roof flash twice a second, each machine on its own beat, and each flash
echo      washes the roof and the snow around the machine in amber.
echo   3. The machine's own blade and hood are lit by its lamps.
echo   4. Zoom far out: a working fleet reads as moving lights on the hill, each with a small glare.
echo   5. A parked machine is dark. A machine put on a far run has its lamps dip for a blink.
echo   6. Building lamps look as they did (the base area's pools).
echo   Not in this one: shadows from the floodlights, and light on skiers, snow gun plumes and falling snow.
pause
start "" "%GAME%" -data "%GM192%" -notitle -package "%DEMOPKG%" -offline -drawnresort -groomers 8 -simopen -simto 01-04 -simhour 20
pause
goto menu

:pumphouse450
call :building450pick
if not defined B450 goto done
set "BLENDER=C:\Program Files\Blender Foundation\Blender 5.2\blender.exe"
if not exist "%BLENDER%" (echo Blender 5.2 was not found at "%BLENDER%". & goto done)
if not exist "%~dp0test-results\buildings" mkdir "%~dp0test-results\buildings"
echo Building the %B450NAME% in Blender and drawing the Gate 1 pictures (about 30 seconds)...
"%BLENDER%" -b --factory-startup --python-exit-code 1 --python "%~dp0tools\assets\buildings\build_buildings.py" -- --assets %B450% --out "%~dp0test-results\buildings" --render "%~dp0test-results\buildings\gate1" %B450EXTRA% <nul | findstr /r /c:"tris per" /c:"Checks" /c:"PROBLEMS" /c:"Error" /c:"Traceback"
if not exist "%~dp0test-results\buildings\gate1\bldg_%B450ID%_clay_yard.png" (echo   The build failed. & goto done)
echo   Built and checked: test-results\buildings\bldg_*.fbx
start "" "%~dp0test-results\buildings\gate1"
if defined B450EXTRA start "" "%~dp0test-results\buildings\gate1\cases"
goto done

:pumphouse450photos
call :building450pick
if not defined B450 goto done
set "B450SHOT=bldg_%B450ID%_photo_dusk.png"
if "%B450%"=="unloadramp" set "B450SHOT=ramp_photo_quad_2m_hero.png"
set "BLENDER=C:\Program Files\Blender Foundation\Blender 5.2\blender.exe"
if not exist "%BLENDER%" (echo Blender 5.2 was not found at "%BLENDER%". & goto done)
if not exist "%~dp0test-results\buildings" mkdir "%~dp0test-results\buildings"
echo Building the %B450NAME% and rendering the Gate 2 pictures in Cycles (a few minutes once the GPU is free)...
%RENDER% "%BLENDER%" -b --factory-startup --python-exit-code 1 --python "%~dp0tools\assets\buildings\build_buildings.py" -- --assets %B450% --out "%~dp0test-results\buildings" --photos "%~dp0test-results\buildings\gate2" <nul | findstr /r /c:"tris per" /c:"Checks" /c:"PROBLEMS" /c:"Cycles on" /c:"ramp photos:" /c:"Error" /c:"Traceback"
if not exist "%~dp0test-results\buildings\gate2\%B450SHOT%" (echo   The render failed. & goto done)
start "" "%~dp0test-results\buildings\gate2"
goto done

:building450pick
set "B450="
set "B450NAME="
set "B450ID="
set "B450PICK="
set "B450EXTRA="
set /p "B450PICK=Which building? 1 pump house, 2 booster, 3 lift huts, 4 unload ramps, 5 groomer garage: "
if "%B450PICK%"=="1" (set "B450=pumphouse" & set "B450NAME=pump house" & set "B450ID=pumphouse")
if "%B450PICK%"=="2" (set "B450=booster" & set "B450NAME=booster" & set "B450ID=booster")
if "%B450PICK%"=="3" (set "B450=lifthut" & set "B450NAME=lift huts" & set "B450ID=hut_mini")
if "%B450PICK%"=="4" (set "B450=unloadramp" & set "B450NAME=unload ramps" & set "B450ID=ramp_quad" & set B450EXTRA=--cases "%~dp0test-results\buildings\gate1\cases")
if "%B450PICK%"=="5" (set "B450=garages" & set "B450NAME=groomer garage" & set "B450ID=garage")
if not defined B450 echo   No building picked.
exit /b 0

:gondolamodel
set "BLENDER=C:\Program Files\Blender Foundation\Blender 5.2\blender.exe"
if not exist "%BLENDER%" (echo Blender 5.2 was not found at "%BLENDER%". & goto done)
if not exist "%~dp0test-results\g8" mkdir "%~dp0test-results\g8"
echo Building the G8 cabin in Blender (about 20 seconds)...
"%BLENDER%" -b --factory-startup --python-exit-code 1 --python "%~dp0tools\assets\lifts\build_lifts.py" -- --assets g8_cabin --out "%~dp0test-results\g8" <nul
if errorlevel 1 (echo   The build failed. & goto done)
"%BLENDER%" -b --factory-startup --python-exit-code 1 --python "%~dp0tools\assets\lifts\audit_lifts.py" -- --out "%~dp0test-results\g8" --assets sessellift_g8_cabin <nul
if errorlevel 1 (echo   The checks failed. & goto done)
echo   Built and checked: test-results\g8\sessellift_g8_cabin.fbx
goto done

:quaddetach
call :projectfree && call :buildliftlab
if not exist "%LIFTLAB%" goto done
echo Starting the Lift Lab on the Sessellift D4 detachable quad. J this view, L LOD, N snow, C colour, T turntable, H help, Esc quit.
start "" "%LIFTLAB%" -mode d4
goto menu

:tbar
call :projectfree && call :buildliftlab
if not exist "%LIFTLAB%" goto done
echo Starting the Lift Lab on the Monta T-bar. U this view, L LOD, N snow, T turntable, H help, Esc quit.
start "" "%LIFTLAB%" -mode tbar
goto menu

:carpet
call :projectfree && call :buildliftlab
if not exist "%LIFTLAB%" goto done
echo Starting the Lift Lab on the Glidepath carpets. Y this view, I accent, C colour, L LOD, N snow, H help, Esc quit.
start "" "%LIFTLAB%" -mode carpet
goto menu

:stern
call :projectfree && call :buildliftlab
if not exist "%LIFTLAB%" goto done
echo Starting the Lift Lab on the Sessellift Stern. K this view, V top rows, L LOD, N snow, C colour, T turntable, H help, Esc quit.
start "" "%LIFTLAB%" -mode stern
goto menu

:liftlab
if not exist "%LIFTLAB%" call :projectfree && call :buildliftlab
if not exist "%LIFTLAB%" goto done
echo Starting the Lift Lab. 1-8 drive/return/chair/line-up/stress/towers/snow guns/gun field, M fixed-grip, V head, Tab next, L LOD, N snow, C colour, T turntable, B benchmark, H help, Esc quit.
start "" "%LIFTLAB%"
goto menu

:picker
if not exist "%PICKER%" call :projectfree && call :buildpicker
if not exist "%PICKER%" goto done
if exist "%PICKED%" del "%PICKED%"
echo Opening the site picker: search (Enter), click the map to place the square, set the size and name, then Download.
start "" /wait "%PICKER%"
if not exist "%PICKED%" (echo   No site chosen. & goto done)
set /p ARGS=<"%PICKED%"
echo.
echo Downloading the chosen site into your library: %ARGS%
echo.
chcp 65001 >nul
rem No "<nul" here, so Ctrl+C reaches the tool and it stops cleanly (then resumes next time).
dotnet run --project "%~dp0tools\acquire" -- %ARGS%
goto done

:pickeroffline
if not exist "%PICKER%" call :projectfree && call :buildpicker
if not exist "%PICKER%" goto done
echo Opening the site picker with the network switched off; close it with Esc.
start "" /wait "%PICKER%" -offline
goto menu

:rebuildpicker
call :projectfree && call :buildpicker
goto done

:buildpicker
if not exist "%~dp0test-results" mkdir "%~dp0test-results"
echo Building the Picker Lab (about a minute)...
"%UNITY%" -batchmode -projectPath "%~dp0." -executeMethod MountainPlanner.Editor.PickerLabSetup.BuildPlayer -quit -logFile "%~dp0test-results\picker-build.log" <nul
if errorlevel 1 (echo   The build failed - see test-results\picker-build.log) else (echo   Built %PICKER%)
exit /b 0

:buildliftlab
if not exist "%~dp0test-results" mkdir "%~dp0test-results"
echo Building the Lift Lab (about a minute)...
"%UNITY%" -batchmode -projectPath "%~dp0." -executeMethod MountainPlanner.Editor.LiftLabSetup.BuildPlayer -quit -logFile "%~dp0test-results\liftlab-build.log" <nul
if errorlevel 1 (echo   The build failed - see test-results\liftlab-build.log) else (echo   Built %LIFTLAB%)
exit /b 0

:projectfree
rem Only an editor with this project open gets in the way (it holds Temp\UnityLockfile open);
rem editors on other projects are fine.
if not exist "%UNITY%" (echo Unity 6000.3.25f1 was not found at "%UNITY%". & exit /b 1)
if exist "%~dp0Temp\UnityLockfile" (
  2>nul (>>"%~dp0Temp\UnityLockfile" (call )) || (echo The Unity editor has this project open. Close it first, then try again. & exit /b 1)
)
exit /b 0

:buildings450game
set "BLENDER=C:\Program Files\Blender Foundation\Blender 5.2\blender.exe"
if not exist "%BLENDER%" (echo Blender 5.2 was not found at "%BLENDER%". & goto done)
if not exist "%UNITY%" (echo Unity 6000.3.25f1 was not found at "%UNITY%". & goto done)
call :projectfree || goto done
set "B450OUT=%~dp0test-results\p4-50\game"
if not exist "%B450OUT%" mkdir "%B450OUT%"
set "JH2=%LOCALAPPDATA%\SkiAreaDesignChallenge-p308\jh2km"
if not exist "%JH2%\manifest.json" robocopy "%~dp0TestData\jackson-hole-2km" "%JH2%" /e /njh /njs /nfl /ndl >nul
echo Building the pump house and the groomer garage in Blender (about 20 seconds)...
"%BLENDER%" -b --factory-startup --python-exit-code 1 --python "%~dp0tools\assets\buildings\build_buildings.py" -- --assets pumphouse,garages --out "%~dp0tools\assets\buildings\out" <nul | findstr /r /c:"tris per" /c:"Checks" /c:"PROBLEMS" /c:"Error" /c:"Traceback"
if not exist "%~dp0tools\assets\buildings\out\bldg_garage.fbx" (echo   The build failed. & goto done)
echo Importing them into Unity (a minute or two)...
"%UNITY%" -batchmode -projectPath "%~dp0." -executeMethod MountainPlanner.Editor.BuildingImport.Import -quit -logFile "%B450OUT%\import.log" <nul
if errorlevel 1 (echo   The import failed - see test-results\p4-50\game\import.log & goto done)
findstr /c:"[BuildingImport]" "%B450OUT%\import.log"
call :buildplayer
if not exist "%GAME%" goto done
rem Both on open ground clear of the trees and the tracks: the garage on the flat pad at 2,523 m (its doors east),
rem the pump house beside the east track at 2,326 m. x,z in metres from the site's centre, as -view; then yaw.
set "B450AT=garage@-590,-330,0;pumphouse@780,390,0"
set "B450RUN=%RENDER% "%GAME%" -package "%JH2%" -notitle -nohud -quality high %SCREEN% -buildings %B450AT%"
echo Taking five pictures (about a minute each; waits for a free GPU slot)...
%B450RUN% -season summer -time 11:00 -view -590,-325,55,300,14 -screenshot "%B450OUT%\1-garage-summer.png" -logFile "%B450OUT%\1-garage-summer.log" <nul
%B450RUN% -season summer -time 16:30 -view -590,-322,30,215,10 -screenshot "%B450OUT%\2-garage-yard.png" -logFile "%B450OUT%\2-garage-yard.log" <nul
%B450RUN% -snowseed -day 40 -time 11:00 -view -590,-325,60,300,18 -screenshot "%B450OUT%\3-garage-snow.png" -logFile "%B450OUT%\3-garage-snow.log" <nul
%B450RUN% -season summer -time 11:00 -view 781,390,45,300,14 -screenshot "%B450OUT%\4-pumphouse-summer.png" -logFile "%B450OUT%\4-pumphouse-summer.log" <nul
%B450RUN% -snowseed -day 40 -time 11:00 -view 781,390,50,300,18 -screenshot "%B450OUT%\5-pumphouse-snow.png" -logFile "%B450OUT%\5-pumphouse-snow.log" <nul
findstr /c:"[Buildings]" "%B450OUT%\1-garage-summer.log"
start "" "%B450OUT%"
echo Opening the game at the garage, both buildings standing (not saved)...
start "" "%GAME%" -package "%JH2%" -notitle -snowseed -buildings %B450AT% -view -590,-325,120,300,25
goto done
:liftextras450
set "BLENDER=C:\Program Files\Blender Foundation\Blender 5.2\blender.exe"
if not exist "%BLENDER%" (echo Blender 5.2 was not found at "%BLENDER%". & goto done)
if not exist "%UNITY%" (echo Unity 6000.3.25f1 was not found at "%UNITY%". & goto done)
call :projectfree || goto done
set "LX450OUT=%~dp0test-results\p4-50\lift-extras"
if not exist "%LX450OUT%" mkdir "%LX450OUT%"
echo Building the buildings in Blender: huts, ramps, stop gates, pedestal (about a minute)...
"%BLENDER%" -b --factory-startup --python-exit-code 1 --python "%~dp0tools\assets\buildings\build_buildings.py" -- --assets pumphouse,garages,lifthut,unloadramp --out "%~dp0tools\assets\buildings\out" <nul | findstr /r /c:"tris per" /c:"Checks" /c:"PROBLEMS" /c:"Error" /c:"Traceback"
if not exist "%~dp0tools\assets\buildings\out\bldg_ramp_quad_wide.fbx" (echo   The build failed. & goto done)
echo Importing them into Unity (a minute or two)...
"%UNITY%" -batchmode -projectPath "%~dp0." -executeMethod MountainPlanner.Editor.BuildingImport.Import -quit -logFile "%LX450OUT%\import.log" <nul
if errorlevel 1 (echo   The import failed - see test-results\p4-50\lift-extras\import.log & goto done)
findstr /c:"[BuildingImport]" "%LX450OUT%\import.log"
call :buildplayer
if not exist "%GAME%" goto done
rem A second fixed quad on the style tile, its top drive raised 8 ft; its top stands at -508,-627.
set "LX450LIFT=-styletile -extralift -150,-900,450 -extradrive top -extratopraise 8"
set "LX450RUN=%RENDER% "%GAME%" -notitle -nohud -quality high %SCREEN% %LX450LIFT%"
echo Taking three pictures (about a minute each; waits for a free GPU slot)...
%LX450RUN% -extratype sessellift-fgq4 -season summer -view -505,-625,32,222,45 -screenshot "%LX450OUT%\1-sessellift-drive.png" -logFile "%LX450OUT%\1-sessellift-drive.log" <nul
%LX450RUN% -extratype monta-fg4 -season summer -view -505,-625,32,222,45 -screenshot "%LX450OUT%\2-monta-drive.png" -logFile "%LX450OUT%\2-monta-drive.log" <nul
%LX450RUN% -extratype sessellift-fgq4 -snowseed -day 40 -view -505,-625,32,222,45 -screenshot "%LX450OUT%\3-sessellift-snow.png" -logFile "%LX450OUT%\3-sessellift-snow.log" <nul
findstr /c:"[StyleTile] extra" "%LX450OUT%\1-sessellift-drive.log"
start "" "%LX450OUT%"
echo Opening the game on the style tile, the Sessellift top drive raised 8 ft...
start "" "%GAME%" -notitle %LX450LIFT% -extratype sessellift-fgq4 -season summer -view -505,-625,60,222,30
goto done
:lights450
call :buildplayer
if not exist "%GAME%" goto done
set "LT450OUT=%~dp0test-results\p4-50\lights"
if not exist "%LT450OUT%" mkdir "%LT450OUT%"
set "JH2=%LOCALAPPDATA%\SkiAreaDesignChallenge-p308\jh2km"
if not exist "%JH2%\manifest.json" robocopy "%~dp0TestData\jackson-hole-2km" "%JH2%" /e /njh /njs /nfl /ndl >nul
rem 162's raised Sessellift on the style tile, by its bottom hut (the top's sits under the drive); -hutslit keeps every hut in use (the lifts close before dark).
set "LT450LIFT=-styletile -extralift -150,-900,450 -extradrive top -extratopraise 8 -extratype sessellift-fgq4"
set "LT450RUN=%RENDER% "%GAME%" -notitle -nohud -quality high %SCREEN%"
echo Taking eight pictures (about a minute each; waits for a free GPU slot)...
%LT450RUN% %LT450LIFT% -snowseed -day 40 -time 18:00 -hutslit -view -148,-894,14,82,8 -screenshot "%LT450OUT%\1-winter-dusk.png" -logFile "%LT450OUT%\1-winter-dusk.log" <nul
%LT450RUN% %LT450LIFT% -snowseed -day 40 -time 21:30 -hutslit -view -148,-894,14,82,8 -screenshot "%LT450OUT%\2-winter-night.png" -logFile "%LT450OUT%\2-winter-night.log" <nul
%LT450RUN% %LT450LIFT% -snowseed -day 40 -time 21:30 -view -148,-894,14,82,8 -screenshot "%LT450OUT%\3-winter-night-closed.png" -logFile "%LT450OUT%\3-winter-night-closed.log" <nul
%LT450RUN% %LT450LIFT% -season summer -time 22:00 -hutslit -view -148,-894,14,82,8 -screenshot "%LT450OUT%\4-summer-night.png" -logFile "%LT450OUT%\4-summer-night.log" <nul
%LT450RUN% %LT450LIFT% -snowseed -day 40 -time 21:30 -hutslit -view 100,-700,800,12,30 -screenshot "%LT450OUT%\5-wide-night.png" -logFile "%LT450OUT%\5-wide-night.log" <nul
%LT450RUN% -package "%JH2%" -snowseed -day 40 -time 21:30 -buildings "garage@-590,-330,0;pumphouse@780,390,0" -view -590,-322,30,215,10 -screenshot "%LT450OUT%\6-garage-night.png" -logFile "%LT450OUT%\6-garage-night.log" <nul
%LT450RUN% %LT450LIFT% -season summer -view -505,-625,32,222,45 -screenshot "%LT450OUT%\7-day.png" -logFile "%LT450OUT%\7-day.log" <nul
%LT450RUN% -package "%JH2%" -snowseed -day 40 -time 21:30 -buildings "garage@-590,-330,0;pumphouse@780,390,0" -view -590,-322,220,215,12 -screenshot "%LT450OUT%\8-garage-far.png" -logFile "%LT450OUT%\8-garage-far.log" <nul
findstr /c:"[Lights]" "%LT450OUT%\2-winter-night.log" "%LT450OUT%\3-winter-night-closed.log" "%LT450OUT%\7-day.log"
start "" "%LT450OUT%"
echo Opening the game on the style tile at winter dusk, every hut in use...
start "" "%GAME%" -notitle %LT450LIFT% -snowseed -day 40 -time 17:30 -hutslit -view -148,-894,30,82,12
goto done
:t3import450
call :buildplayer
if not exist "%GAME%" goto done
set "T3OUT=%~dp0test-results\p4-50\t3"
if not exist "%T3OUT%" mkdir "%T3OUT%"
set "JH2=%LOCALAPPDATA%\SkiAreaDesignChallenge-p308\jh2km"
if not exist "%JH2%\manifest.json" robocopy "%~dp0TestData\jackson-hole-2km" "%JH2%" /e /njh /njs /nfl /ndl >nul
rem The garage with the booster on the open grass beside it and the patrol hut behind, the pump house by the east track (dev placement).
set "T3AT=garage@-590,-330,0;booster@-573,-310,0;patrol_hut@-622,-300,0;pumphouse@780,390,0"
set "T3RUN=%RENDER% "%GAME%" -notitle -nohud -quality high %SCREEN%"
set "T3LIFT=-styletile -extralift -150,-900,450 -extradrive top -extratopraise 8 -extratype sessellift-fgq4"
echo Taking four pictures (about a minute each; waits for a free GPU slot)...
%T3RUN% -package "%JH2%" -buildings "%T3AT%" -season summer -time 11:00 -view -590,-330,95,300,22 -screenshot "%T3OUT%\1-buildings-summer.png" -logFile "%T3OUT%\1-buildings-summer.log" <nul
%T3RUN% -package "%JH2%" -buildings "%T3AT%" -snowseed -day 40 -time 11:00 -view -590,-330,95,300,22 -screenshot "%T3OUT%\2-buildings-snow.png" -logFile "%T3OUT%\2-buildings-snow.log" <nul
%T3RUN% -package "%JH2%" -buildings "%T3AT%" -season summer -time 16:00 -view -622,-300,40,300,25 -screenshot "%T3OUT%\3-patrol-hut.png" -logFile "%T3OUT%\3-patrol-hut.log" <nul
%T3RUN% %T3LIFT% -season summer -view -489,-637,14,222,30 -screenshot "%T3OUT%\4-lift-top.png" -logFile "%T3OUT%\4-lift-top.log" <nul
start "" "%T3OUT%"
echo Opening the game on the test mountain with the buildings placed...
start "" "%GAME%" -package "%JH2%" -notitle -buildings "%T3AT%" -season summer -view -590,-330,120,300,25
goto done
:place432
call :buildplayer
if not exist "%GAME%" goto done
set "JH2=%LOCALAPPDATA%\SkiAreaDesignChallenge-p308\jh2km"
if not exist "%JH2%\manifest.json" robocopy "%~dp0TestData\jackson-hole-2km" "%JH2%" /e /njh /njs /nfl /ndl >nul
echo Opening the game on the test mountain by the open grass: Toolbox, Infrastructure...
start "" "%GAME%" -package "%JH2%" -notitle -season summer -view -590,-330,160,300,30
goto done
:buildgame
call :buildplayer
goto done

:builddev
if not exist "%UNITY%" (
  echo Unity 6000.3.25f1 was not found at "%UNITY%".
  exit /b 1
)
rem Only an editor with this project open gets in the way, not Unity Hub (it runs "unity.exe serve").
call :projectfree || exit /b 1
if not exist "%~dp0test-results" mkdir "%~dp0test-results"
echo Building the Development game (about 2 minutes)...
"%UNITY%" -batchmode -projectPath "%~dp0." -executeMethod MountainPlanner.Editor.ViewerSetup.BuildWindowsDev -logFile "%~dp0test-results\build-dev.log" <nul
if errorlevel 1 (echo   The build failed - see test-results\build-dev.log) else (echo   Built %GAMEDEV%)
exit /b 0

rem ---------- task 4.34: the season fast-forward ----------
:shelf434
rem 4.34: the benchmark shelf, one data root per date (a rebuild replaces just that save); never in Git or LFS.
call :shelfvars
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
echo.
echo   Building the benchmark saves with no game window (the real simulation, every hour of it). Each prints the
echo   real time it took; the reports are in %SHELF%\jh-MMDD\FastForward\.
for %%d in (01-05 02-15 03-25) do call :shelfbuild %%d
pause
goto menu

:shelfvars
set "SHELF=%LOCALAPPDATA%\SkiAreaDesignChallenge-shelf"
exit /b 0

:shelfbuild
rem %1 = MM-DD
set "SDATE=%~1"
set "SNAME=jh-%SDATE:-=%"
set "SROOT=%SHELF%\%SNAME%"
if exist "%SROOT%" rmdir /s /q "%SROOT%"
mkdir "%SROOT%"
echo.
echo   %SNAME%: the test mountain to %SDATE%, mountain open...
start "" /wait "%GAME%" -batchmode -nographics -data "%SROOT%" -notitle -offline -drawnresort -simto %SDATE% -simopen -savequit %SNAME% -logFile "%SROOT%\build.log"
if not exist "%SROOT%\FastForward\%SNAME%.key" (echo     It didn't finish - see %SROOT%\build.log& exit /b 1)
findstr /c:"Real time:" "%SROOT%\FastForward\%SNAME%.md"
exit /b 0

:shelfopen434
rem 4.34: a benchmark save, checked against this build first (171 rebuilds a stale one), opened in a copy so the
rem shelf's own save stays as built; or preview snow (dev only, never saved).
call :shelfvars
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
echo.
echo   1  January 5      2  February 15      3  March 25      4  Preview snow at a date (not simulated)
set "SCH="
set /p "SCH=Which: "
if "%SCH%"=="1" set "SDATE=01-05"
if "%SCH%"=="2" set "SDATE=02-15"
if "%SCH%"=="3" set "SDATE=03-25"
if "%SCH%"=="4" goto preview434
if not defined SDATE goto menu
set "SNAME=jh-%SDATE:-=%"
set "SROOT=%SHELF%\%SNAME%"
start "" /wait "%GAME%" -batchmode -nographics -shelfkey "%SHELF%\build.key" -logFile "%SHELF%\shelfkey.log"
set "STALE="
if not exist "%SROOT%\FastForward\%SNAME%.key" set "STALE=1"
if not defined STALE findstr /v /x /g:"%SROOT%\FastForward\%SNAME%.key" "%SHELF%\build.key" >nul && set "STALE=1"
if defined STALE (
  echo   %SNAME% is missing or was built by another version of the simulation: building it again first.
  call :shelfbuild %SDATE%
)
:shelfopenagain
set "SSAVE="
for /d %%s in ("%SROOT%\Saves\*") do for /d %%t in ("%%s\*") do set "SSAVE=%%t"
if not defined SSAVE (echo   No save in %SROOT% - see %SROOT%\build.log& pause& goto menu)
set "SPLAY=%SHELF%\play"
if exist "%SPLAY%" rmdir /s /q "%SPLAY%"
robocopy "%SROOT%\Saves" "%SPLAY%\Saves" /e /njh /njs /nfl /ndl >nul
for /d %%s in ("%SPLAY%\Saves\*") do for /d %%t in ("%%s\*") do set "SSAVE=%%t"
echo.
echo   Opening %SNAME% (a copy in %SPLAY%; the shelf's save is only read). It opens paused on its date: fly round,
echo   switch the Snow layers, open the trail and lift cards. If its inputs moved since it was built (the design's
echo   network, the trails' snow layout, the weather...), the game quits at once and it is built again.
start "" /wait "%GAME%" -data "%SPLAY%" -notitle -offline -opensave "%SSAVE%" -shelfcheck "%SROOT%\FastForward\%SNAME%.key"
if errorlevel 3 if not errorlevel 4 (
  echo   The save was out of date with this build's inputs: building it again, then opening it.
  call :shelfbuild %SDATE%
  goto shelfopenagain
)
goto menu

:preview434
echo.
set "PDATE="
set /p "PDATE=Preview date (MM-DD, e.g. 02-15): "
if not defined PDATE set "PDATE=02-15"
echo   Preview snow on %PDATE%: the opening's snowpack scaled to a typical %PDATE%, stamped at once. A red banner stays
echo   up, the clock won't start, and Save is refused. For looking at buildings, lifts and scenery in winter only.
start "" "%GAME%" -data "%SHELF%\preview" -notitle -offline -drawnresort -previewsnow %PDATE%
goto menu

:headless434
rem 4.34: a headless skip to any date: the real simulation with no window, a normal save and a short report.
if not exist "%GAME%" call :buildplayer
if not exist "%GAME%" goto done
echo.
set "HDATE="
set /p "HDATE=Skip the test mountain to (MM-DD, e.g. 01-20): "
if not defined HDATE goto menu
set "HOPEN="
set /p "HOPEN=Mountain open (guests ski)? y/n [y]: "
set "HSWITCH=-simopen"
if /i "%HOPEN%"=="n" set "HSWITCH="
set "HNAME=ff-%HDATE:-=%"
set "HROOT=%LOCALAPPDATA%\SkiAreaDesignChallenge-headless\%HNAME%"
if exist "%HROOT%" rmdir /s /q "%HROOT%"
mkdir "%HROOT%"
echo   Running with no window (the log is %HROOT%\run.log)...
start "" /wait "%GAME%" -batchmode -nographics -data "%HROOT%" -notitle -offline -drawnresort -simto %HDATE% %HSWITCH% -savequit %HNAME% -logFile "%HROOT%\run.log"
if not exist "%HROOT%\FastForward\%HNAME%.md" (echo   It didn't finish - see %HROOT%\run.log& pause& goto menu)
chcp 65001 >nul
type "%HROOT%\FastForward\%HNAME%.md"
chcp %OLDCP% >nul
echo.
echo   The save is in %HROOT%\Saves. To look at it in the game:
echo     "%GAME%" -data "%HROOT%" -notitle -offline -opensave ^<that save's folder^>
pause
goto menu

:buildplayer
if not exist "%UNITY%" (
  echo Unity 6000.3.25f1 was not found at "%UNITY%".
  exit /b 1
)
rem Only an editor with this project open gets in the way, not Unity Hub (it runs "unity.exe serve").
call :projectfree || exit /b 1
echo Building the game player (about 2 minutes; it also bundles the Jackson Hole demo from 12)...
"%UNITY%" -batchmode -projectPath "%~dp0." -executeMethod MountainPlanner.Editor.ViewerSetup.BuildWindows -logFile "%~dp0test-results\build.log" <nul
if errorlevel 1 (echo   The build failed - see test-results\build.log) else (echo   Built %GAME%)
exit /b 0

:library
chcp 65001 >nul
dotnet run --project "%~dp0tools\acquire" -- library <nul
goto done

:acquirecustom
set "NAME=My site"
set /p "NAME=Site name: "
set /p "LAT=Latitude (for example 43.593): "
set /p "LON=Longitude (for example -110.848, west is negative): "
set "KM=2"
set /p "KM=Size in km, 2 to 5 in 0.1 steps [2]: "
call :acquire "%NAME%" %LAT% %LON% %KM%
goto done

:acquire
set "FILE=%~1"
set "FILE=%FILE: =-%"
echo.
echo Downloading %~1 (%~4 km) into your library (%PACKAGES%)
echo.
chcp 65001 >nul
rem No "<nul" here, so Ctrl+C reaches the tool and it stops cleanly (then resumes next time).
dotnet run --project "%~dp0tools\acquire" -- --name "%~1" --lat %2 --lon %3 --km %4
exit /b 0

:custom
set "NAME=My site"
set /p "NAME=Site name: "
set /p "LAT=Latitude (for example 43.593): "
set /p "LON=Longitude (for example -110.848, west is negative): "
set "KM=2"
set /p "KM=Size in km, 2 to 5 [2]: "
call :site "%NAME%" %LAT% %LON% %KM%
goto done

:coverage
if not exist "%OUT%" mkdir "%OUT%"
chcp 65001 >nul
dotnet run --project "%SPIKE%\src\DataSpike.Cli" -- coverage --out "%OUT%\s1m-coverage.json" <nul
goto done

:site
if not exist "%OUT%" mkdir "%OUT%"
set "FILE=%~1"
set "FILE=%FILE: =-%"
echo.
echo Downloading live data for %~1 (%~4 km). Nothing is saved except a small report.
echo.
chcp 65001 >nul
dotnet run --project "%SPIKE%\src\DataSpike.Cli" -- site --name "%~1" --lat %2 --lon %3 --km %4 --out "%OUT%\%FILE%-%~4km.json" <nul
exit /b 0

:buildlauncher
rem Task 4.23: the launcher from tools\launcher (a small .NET Framework 4.8 exe), built as 0.0.0 for the demos.
set "LAUNCHERBUILD=%~dp0test-results\launcher\Launcher.exe"
echo Building the launcher (a few seconds)...
dotnet build "%~dp0tools\launcher\Launcher.csproj" -c Release -nologo -v q -p:Version=0.0.0 -o "%~dp0test-results\launcher" <nul
if not exist "%LAUNCHERBUILD%" (echo   The launcher did not build. & exit /b 1)
exit /b 0

:updaterinstall
rem Task 4.23: what a friend does once. The scratch root keeps this away from a real install in
rem %LOCALAPPDATA%\Programs\SkiAreaDesignChallenge; --version picks the older release so 115 has something to update.
set "UPROOT=%LOCALAPPDATA%\SkiAreaDesignChallenge-updater"
call :buildlauncher || goto done
if exist "%UPROOT%" rmdir /s /q "%UPROOT%"
echo.
echo Worktree: %~dp0
echo The installer window opens, as a friend sees it after SmartScreen's "Run anyway" (none here: you built it).
echo   1. It names version 0.3.1 and the folder; the desktop-shortcut box is hidden for this scratch install.
echo   2. Install: about 400 MB from GitHub, then it checks the SHA-256 and unzips into versions\0.3.1.
echo   3. It ends on "0.3.1 is installed" with Launch Ski Area Design Challenge v0.3.1. The Version list has
echo      0.3.1 (installed) and GitHub's other releases, with 0.3.2 marked new. Launch it and look at its
echo      title, then quit it; or just Close.
"%LAUNCHERBUILD%" --installroot "%UPROOT%" --version 0.3.1 --no-shortcuts
echo.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\launcher\demo-check.ps1" -Root "%UPROOT%" -Label "After the install (%UPROOT%):"
echo   The launcher's log: %UPROOT%\launcher.log
pause
goto menu

:updaterupdate
rem Task 4.23 R1-R4: a start of the game exe goes through the launcher's quick check. -asversion makes this preview
rem build compare as that release (a release build ignores it); -launcher points it at the 114 install.
set "UPROOT=%LOCALAPPDATA%\SkiAreaDesignChallenge-updater"
if not exist "%UPROOT%\Launcher.exe" (echo Run 114 first: it installs the older release this updates. & pause & goto menu)
call :buildlauncher || goto done
copy /y "%LAUNCHERBUILD%" "%UPROOT%\Launcher.exe" >nul
call :buildplayer
if not exist "%GAME%" goto done
echo.
echo Worktree: %~dp0
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\launcher\demo-check.ps1" -Root "%UPROOT%" -Label "Before the update:"
echo.
echo A. The game, started as if it were 0.3.1. Its window flashes and closes, and the launcher asks: "0.3.2 is out",
echo    with Update, Play 0.3.1, What's new and Other versions. Choose Update: it downloads, checks and unzips,
echo    then ends on "0.3.2 is installed" with Launch Ski Area Design Challenge v0.3.2. In the Version list,
echo    0.3.2 and 0.3.1 are installed and 0.3.0 can be downloaded; Check for updates says you have the newest.
echo    Launch it, look at its title (v0.3.2), then quit it.
start "" /wait "%GAME%" -asversion 0.3.1 -launcher "%UPROOT%\Launcher.exe"
echo.
echo When you have quit 0.3.2, press a key.
pause >nul
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\launcher\demo-check.ps1" -Root "%UPROOT%" -Label "After the update:"
echo.
echo B. No update: the same game as if it were 0.3.2. Its window flashes, then the game starts again by itself
echo    with no launcher window (this is the branch's preview build, so its title says preview). Quit it.
start "" /wait "%GAME%" -asversion 0.3.2 -launcher "%UPROOT%\Launcher.exe"
echo When you have quit it, press a key.
pause >nul
echo.
echo C. Offline: as 0.3.1 with -offline. No hand-over and no notice: the game starts at once. Quit it.
start "" /wait "%GAME%" -asversion 0.3.1 -offline -launcher "%UPROOT%\Launcher.exe"
echo.
echo D. The version list: the launcher with --choose (or hold Shift as it starts). Pick 0.3.1, then
echo    Launch Ski Area Design Challenge v0.3.1: the older release starts; quit it. Picking 0.3.0 says what it
echo    downloads and that 0.3.1 makes room; Cancel there unless you want another 400 MB.
"%UPROOT%\Launcher.exe" --choose
echo.
echo The launcher's log: %UPROOT%\launcher.log
echo To remove the scratch install, delete %UPROOT%.
pause
goto menu

:skiersingame
rem Task 4.22: the guests drawn as the skier and snowboarder figures (dots stay far away; -dotsonly keeps the old look).
chcp 65001 >nul
call :buildplayer
if not exist "%GAME%" goto done
echo.
echo Open any mountain or save of your own with built lifts and trails (Katahdin, Kearsarge, the demo, or 72's drawn resort).
echo   1. F1, Mountain: closed (now open), then Skip to morning, then 4 for 8x. Zoom in on a run: near the camera every
echo      guest is a person now, a skier or (about one in four) a snowboarder, in a random outfit.
echo   2. Ability shows in how they ski: green wedges slowly, blue makes skidded turns, black short quick turns, experts
echo      long carves; snowboarders carve heel and toe. Their turns follow the track: they swing across the run and
echo      lean down the hill. On a steep stretch a cautious skier traverses, as the dots did.
echo   3. A lift line: rows the width of the chair, everyone facing the front, the front rows under the chairs they
echo      board. Each chair that leaves moves the line up a row;
echo      skiers shuffle and snowboarders push with one foot. Waiting guests stand, lean on their poles or rest.
echo   4. The chairs go up loaded and come down empty (a gondola's cabins carry riders down too, 4.24). Rides are time-compressed, so a guest is skiing again long
echo      before its chair reaches the top: the riders you see on a chair wear their own outfits, so nobody has a twin.
echo      Gondola riders sit on the cabin's two benches, facing each other ^(4.24^). On a T-bar the riders stand on the
echo      snow, on a carpet on the belt.
echo   5. Zoom out: the figures get simpler with distance and become dots past about 250 m (closer in a small window).
echo   6. Hover and click still pick a guest; the selected one keeps its ring. Follow a skier from close up.
echo   7. Ride a lift (4.11): the other chairs around you have riders; yours does not.
echo   8. Do 1-4 on a second mountain, to see none of it is tuned to one site.
echo   (To compare with the dots: start the game with -dotsonly.)
start "" "%GAME%" -snowseed
goto menu

:skiersbench
rem Task 4.22: the frame with 3,000 guests drawn as dots (-dotsonly, as before) and as figures, on the benchmark path.
call :buildplayer
if not exist "%GAME%" goto done
call :builddev
if not exist "%GAMEDEV%" goto done
set "CROWD=%~dp0test-results\p4-22\bench"
if not exist "%CROWD%" mkdir "%CROWD%"
for %%Q in (high medium) do (
  echo 3,000 guests as dots at %%Q ^(about 8 minutes^)...
  %MEASURE% "%GAME%" %SCREEN% -quality %%Q -drawnresort -guests 3000 -dotsonly -benchmark "%CROWD%\%%Q-dots.json" -logFile "%CROWD%\%%Q-dots.log" <nul
  echo 3,000 guests as figures at %%Q ^(about 8 minutes^)...
  %MEASURE% "%GAME%" %SCREEN% -quality %%Q -drawnresort -guests 3000 -benchmark "%CROWD%\%%Q-figures.json" -logFile "%CROWD%\%%Q-figures.log" <nul
)
echo 3,000 guests as figures at high, the Development game: garbage and memory ^(about 4 minutes^)...
%MEASURE% "%GAMEDEV%" %SCREEN% -quality high -laps 1 -drawnresort -guests 3000 -benchmark "%CROWD%\high-dev-figures.json" -logFile "%CROWD%\high-dev-figures.log" <nul
echo.
for %%R in (high-dots high-figures medium-dots medium-figures high-dev-figures) do (
  findstr /l /c:"[SkierBench] crowd" "%CROWD%\%%R.log"
  findstr /l /c:" at 1920x1080" "%CROWD%\%%R.log"
)
echo.
echo Figures against dots, then each against the drawn resort's stored baseline:
for %%R in (high medium) do node "%~dp0tools\perf\compare.mjs" "%CROWD%\%%R-dots.json" "%CROWD%\%%R-figures.json"
for %%R in (high medium) do node "%~dp0tools\perf\compare.mjs" "%~dp0docs\perf\jackson-hole-5km-%%R-drawn.json" "%CROWD%\%%R-figures.json"
start "" "%CROWD%"
goto menu

:lakereport
rem 4.09 PR A: the water-body map (LK-01 v2) and each body's ice and snow (LK-03 v2..LK-08 v2), as a chart report.
chcp 65001 >nul
set "LAKES=%~dp0test-results\lakes"
set "LK101=%LOCALAPPDATA%\SkiAreaDesignChallenge-lakes101"
set "LK101KAT=27aeb2b792ce331f"
set "LK101SRC=%LOCALAPPDATA%\SkiAreaDesignChallenge"
if exist "%LAKES%" rmdir /s /q "%LAKES%"
mkdir "%LAKES%"
echo The lake tests (the map, the ice rules, saves and the pinned winter):
dotnet test "%~dp0tools\domain-tests\Tests" --filter "FullyQualifiedName~LakeTests|FullyQualifiedName~SimSaveTests" <nul
if errorlevel 1 goto done
echo The four test lakes over a year of Jackson Hole and of Jackson, New Hampshire weather:
dotnet test "%~dp0tools\domain-tests\Tests" --no-build --filter "Name=LK_WriteTheReportData" <nul >nul
if errorlevel 1 (echo   The report data failed. & goto done)
if not exist "%LK101SRC%\Resorts\%LK101KAT%\manifest.json" (echo   Mount Katahdin isn't in your library; the map part is skipped. & goto lakereportdraw)
call :buildplayer
if not exist "%GAME%" goto done
rem A scratch data root: the game reads your Katahdin package and writes nothing into your library.
if exist "%LK101%" rmdir /s /q "%LK101%"
mkdir "%LK101%"
echo Your Mount Katahdin map: building its water bodies and playing a year over them (a minute or two)...
%RENDER% "%GAME%" -data "%LK101%" -package "%LK101SRC%\Resorts\%LK101KAT%" -offline -lakereport "%LAKES%\katahdin" <nul
findstr /i /c:"[Lakes]" /c:"water bodies:" "%PLAYERLOG%"
:lakereportdraw
python "%~dp0tools\lakes\report.py" "%LAKES%"
if errorlevel 1 (echo   The report needs Python 3 on the PATH. & goto done)
echo.
echo The report opens in your browser (test-results\lakes\report.html):
echo   1. Four test lakes, all at 6,500 ft so only depth tells them apart: the streams (1 ft), a 6 ft pond, a 30 ft
echo      lake and a 120 ft lake. Blue is the ice, grey the snow on it, the dashed lines the ice-on and ice-out dates.
echo      Shallow water freezes first (the streams in October, the 120 ft lake about December 1) and opens first in
echo      spring; snow on the ice slows its growth; a thin skim under an inch counts as open water.
echo   2. The same four lakes in New Hampshire's weather (later ice, earlier thaw).
echo   3. Mount Katahdin: the map of its water bodies (a colour per lake, the streams blue-grey), every body's frozen
echo      days as a bar from shallow to deep, and ice-on and ice-out against each lake's estimated depth.
echo   Nothing in the game looks different yet: PR B draws each lake in its own state.
start "" "%LAKES%\report.html"
goto done

:lakescreen
rem 4.09 PR B: each water body drawn in its own state (LK-08 v2), on a scratch data root over your Katahdin package.
chcp 65001 >nul
set "LK102=%LOCALAPPDATA%\SkiAreaDesignChallenge-lakes102"
set "LK102KAT=27aeb2b792ce331f"
set "LK102SRC=%LOCALAPPDATA%\SkiAreaDesignChallenge"
if not exist "%LK102SRC%\Resorts\%LK102KAT%\manifest.json" (echo   Mount Katahdin isn't in your library: open it once in the game first. & goto done)
call :buildplayer
if not exist "%GAME%" goto done
rem A scratch data root: a new game (October 1) that reads your Katahdin package and writes nothing into your library.
if exist "%LK102%" rmdir /s /q "%LK102%"
mkdir "%LK102%"
echo.
echo Starting a new game on Mount Katahdin (a scratch copy) on October 1, the Snow depth layer on, over the lakes east of the summit.
echo   1. The lakes start as open water: dark, glassy, the sky in them at a low angle. Hover a pond: the readout under
echo      the elevation says "Pond . open water . not frozen yet" (or "Lake ...").
echo   2. Space starts the clock. F1, "Next third" a few times (or 4 for 8x and wait): the shallow ponds ice over first (mid-October), then
echo      snow covers their ice; the deep lake in the middle (about 17 ft) stays open into November.
echo      Each lake changes on its own day; where a frozen lake meets open water the edge is a soft band, not 8 m steps.
echo   3. Hover a frozen pond: "Pond . 4 in ice . 2 in snow . froze Oct 20". U switches feet and metres.
echo   4. F1, "Next month" through the winter into April and May: the ponds open again, shallow ones first.
echo   5. F1, Lakes: "Snow on ice", "Bare ice", "Open water" put one look on every lake and hold it; "From the sim"
echo      gives each lake its own state back.
echo   Quit the game when done (the scratch copy is deleted next time).
start "" "%GAME%" -data "%LK102%" -package "%LK102SRC%\Resorts\%LK102KAT%" -offline -info depth -view 1350,2000,900,90,35 -lakesim
goto done

:skiermodels
rem Task 4.22: the skier and snowboarder models as review pictures, in Blender only (demo 105 shows them in the game).
set "BLENDER=C:\Program Files\Blender Foundation\Blender 5.2\blender.exe"
if not exist "%BLENDER%" (echo Blender 5.2 was not found at "%BLENDER%". & goto done)
set "SKIERPICS=%~dp0test-results\p4-22"
if not exist "%SKIERPICS%" mkdir "%SKIERPICS%"
rem The chair pictures seat the riders on the FGQ-4 chair, which is a build output of the lift pipeline.
if exist "%~dp0tools\assets\lifts\out\sessellift_fgq4_chair.fbx" goto skierrender
echo Building the lift models in Blender for the chair pictures (about 15 seconds)...
"%BLENDER%" -b --factory-startup --python-exit-code 1 --python "%~dp0tools\assets\lifts\build_lifts.py" -- --out "%~dp0tools\assets\lifts\out" <nul >nul
if errorlevel 1 (echo   The lift build failed. & goto done)
:skierrender
echo Rendering the skier and the snowboarder in Blender (about 4 minutes, once a GPU slot is free)...
%RENDER% "%BLENDER%" -b --factory-startup --python-exit-code 1 --python "%~dp0tools\assets\skiers\render_review.py" -- --out "%SKIERPICS%" --shots sheet,chair,lods,colours,closeups,idles,strips,tycoon <nul
if errorlevel 1 (echo   The render failed. & goto done)
echo.
echo The pictures are in test-results\p4-22:
echo   sheet_*    standing and carving, from the front, three-quarter and back
echo   chair_*    both riders on the FGQ-4 chair
echo   lods*      the six LODs side by side, standing and carving; the triangle counts are in lods.json
echo   colours    ten guests in random outfits
echo   idles      the ways of waiting in a lift line
echo   close_*    what a close camera sees, from 1 to 4 m
echo   strip_*    each turn as eight frames, left to right in time: green, blue, black, expert, snowboard
echo   tycoon_*   a slope from 12, 25, 60 and 120 m, every figure at the LOD the game would draw
start "" "%SKIERPICS%"
goto done

:done
chcp %OLDCP% >nul
echo.
echo Reports are in %OUT%
pause
goto menu

:weathertabmock
rem 4.06: the Weather tab mockup (WX-46 v2) in the HUD mockup, opened on its state: Phase 2's HUD with lifts, the evening
set "MOCK=%~dp0docs\plans\prototypes\ui-layout.html"
start "" msedge "file:///%MOCK:\=/%#solo&demo=p2,net,wx46,aweather"
echo   The Weather tab opened in Edge. Other states: add ,wxseason or ,wxclimate or ,wxlimited or ,light to the address (Climate: ,wxweekly or ,wxseasonal).
goto menu

:watermock
rem 4.14 Gate 0: the Snowmaking tab mockup (ponds, dams, lakes as sources) in the HUD mockup, opened on its tray.
set "MOCK=%~dp0docs\plans\prototypes\ui-layout.html"
start "" msedge "file:///%MOCK:\=/%#solo&demo=watertray"
echo   The Snowmaking tab opened in Edge. Other states: change watertray in the address to pondshore, pondpool, pondberm,
echo   damfirst, damreview, damedge, watersource, pondedit, damedit or waterremove.
goto menu

:groomsim
rem 4.25 PR A: grooming as an operation (GO-01..GO-12). The tests first, then the game with dev groomers.
chcp 65001 >nul
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~GroomingTests" --logger "console;verbosity=normal" <nul | findstr /l /c:"[none]" /c:"[night]" /c:"[crews]" /c:"[speed]" /c:"[skip]" /c:"[view]" /c:"[alloc]" /c:"Passed!" /c:"Failed"
echo.
echo   Above: no groomer grooms nothing; the night shift grooms the run once; one night crew is enough; each
echo   Skogkatt model's minutes on the run; a skipped trail waits a night; the view's size; 0 bytes a day.
echo.
call :buildplayer
if not exist "%GAME%" goto done
set "GR133=%LOCALAPPDATA%\SkiAreaDesignChallenge-groom133"
if exist "%GR133%" rmdir /s /q "%GR133%"
mkdir "%GR133%"
echo   The game opens on the drawn test resort on the demo mountain (your saves stay untouched) with three free Skogkatt
echo   800 W groomers from the dev tool (-groomers 3; a new resort has none). It skips to the morning of January 15.
echo   1. Layers: Snow conditions. Groomed trails read Groomed in the morning; the Grooming tab comes in PR B.
echo   2. Let a night run (fast clock): the runs are groomed in the swing and night shifts, never while open.
echo      The groomers are amber dots: they sweep their trail at work, drive to and from a depot by the lowest
echo      lift, carry a headlight glow at night, and hovering one names it and its job.
echo   3. The log (%PLAYERLOG%) has a [Grooming] line.
start "" "%GAME%" -drawnresort -simto 01-15 -groomers 3 -data "%GR133%" -notitle
goto done

:groomtab
rem 4.25 PR B: the Grooming tab, the trail card's Grooming row and corduroy that follows the snow (GO-14).
chcp 65001 >nul
dotnet test "%~dp0tools\domain-tests\Tests" -c Release --filter "FullyQualifiedName~GroomingTests.GO14" --logger "console;verbosity=normal" <nul | findstr /l /c:"[last night]" /c:"Passed!" /c:"Failed"
echo.
call :buildplayer
if not exist "%GAME%" goto done
set "GR135=%LOCALAPPDATA%\SkiAreaDesignChallenge-groom135"
if exist "%GR135%" rmdir /s /q "%GR135%"
mkdir "%GR135%"
echo   The game opens on the drawn test resort on the demo mountain (your saves stay untouched), on January 15, with
echo   no groomers: a new resort has none.
echo   1. Analysis (A), Grooming: the tab has an amber dot; Equipment shows only the catalogue, "Buy your first groomer".
echo      Pick the 800 W, choose a drive and Buy; buy a 400 too. Ctrl+Z takes a buy back, one step each.
echo   2. Trails: the night strip has a lane per groomer with tonight's work; hover a block for its trail and times.
echo      The rows first list what needs you, with Show me, a fix and an X. Change a trail's Grooming and Priority menus.
echo      Filters: Tonight, Needs you, All, Never. With the tab open the trails on the map take tonight's colours.
echo   3. Equipment: click a groomer for its card (Fit wider tiller, Sell); click a shift cell to bench or staff it.
echo   4. Open a trail's card: its Grooming row, the "Groomed ... tonight on Groomer N" line, Skip tonight and Push tonight.
echo   5. Skip to the morning: a toast names any trails not groomed; Tonight / Last night shows what happened.
echo      Fly down close to a groomed run: corduroy stripes; from far away faint even passes. Snow conditions'
echo      key has Machine groomed; by afternoon skied trails read Hard packed and the stripes fade.
echo   6. F1, Simulation: Add groomers adds free dev groomers.
start "" "%GAME%" -drawnresort -simto 01-15 -data "%GR135%" -notitle
goto done

:groommock
rem 4.25: the Grooming tab mockup (Analysis, Grooming) in the HUD mockup, opened on Trails at 4:45 PM.
set "MOCK=%~dp0docs\plans\prototypes\ui-layout.html"
start "" msedge "file:///%MOCK:\=/%#solo&demo=agrooming"
echo   The Grooming tab opened in Edge. Other states: change agrooming in the address to groomsuggest, groomfleet,
echo   groombuy, groomlast, groomnone, groomcard, groommenu or groompin. Tabs, menus, crew checks and Buy work by click.
goto menu

:waterground
rem 4.14 PR A: ponds, dams and lakes as sources on the ground, on a scratch data root (your saves stay untouched).
chcp 65001 >nul
call :buildplayer
if not exist "%GAME%" goto done
set "WG117=%LOCALAPPDATA%\SkiAreaDesignChallenge-water117"
if exist "%WG117%" rmdir /s /q "%WG117%"
mkdir "%WG117%"
echo.
echo The game opens on a scratch copy (your saves stay untouched). Toolbox (T), the Snowmaking tab:
echo   1. Dam (B): the area's streams show in blue. Hover beside one: the hint gives full pool there; away from a stream
echo      the dot turns red and a click is refused (PD-12). Click a bank: a yellow line rings it at full pool, where the
echo      far bank can land. Click near the far bank: it snaps. The review shows the graded embankment on the mountain,
echo      the reservoir as water at full pool with its shore in blue, a blue dot at the spillway; rows for Over the
echo      stream (PD-13), Embankment and Water per fill (PD-14). PgUp/PgDn move the pool, [ and ] the stream's width.
echo   2. The guardrails: try a dam where full pool stands under 5 ft over the stream (a red dot on the bed, PD-13), a
echo      long low line on a gentle slope (refused: it moves 10x or more earth than it holds water, PD-11; amber under
echo      1:1), and the edge of a drop (refused, "a cliff edge", PD-10). Esc steps back; the ground goes back too.
echo   3. Pond (O): click a shoreline, Enter; the review shows the berm and the dig on the ground and the water. Fills:
echo      switch it to Pumped only, Starts: Empty. Break ground. Its card says it fills only from a pump house.
echo   4. Close the Toolbox and click things: a lake, a stream, your pond, your dam. Each opens a card on the right.
echo      Lake: name it by clicking the name or F2 (Restore brings OpenStreetMap's back), Snowmaking source, depth.
echo      Stream: rename it, Narrower and Wider; a dam on it follows the width. Pond and dam: rename, Edit, Remove.
echo      Named lakes, ponds and dams appear on the Labels layer. Hover outlines what a click would open.
echo   5. Edit (M) your dam, move its pool: the review water replaces the built water. Remove (X): the ground goes
echo      back exactly; Ctrl+Z brings it back.
echo   6. Esc, Save; back to the title and open that save: the names, widths, pond options and dams come back.
echo   Quit the game when done.
echo.
rem The owner's Doublehead and Kearsarge maps have good dam sites: a scratch copy of the package, library and saves untouched.
set "WG117D="
set "WG117K="
for /d %%D in ("%LOCALAPPDATA%\SkiAreaDesignChallenge\Resorts\*") do (
    if not defined WG117D findstr /i /c:"doublehead" "%%D\manifest.json" >nul 2>nul && set "WG117D=%%D"
    if not defined WG117K findstr /i /c:"kearsarge" "%%D\manifest.json" >nul 2>nul && set "WG117K=%%D"
)
set "WG117MAP="
set /p "WG117MAP=Open your Doublehead map (D), Kearsarge (K), or Enter for the demo mountain: "
set "WG117PKG="
set "WG117NAME="
if /i "%WG117MAP%"=="D" if defined WG117D set "WG117PKG=%WG117D%" & set "WG117NAME=Doublehead"
if /i "%WG117MAP%"=="K" if defined WG117K set "WG117PKG=%WG117K%" & set "WG117NAME=Kearsarge"
if /i not "%WG117MAP%"=="" if not defined WG117PKG echo That map is not in your library; opening the demo mountain.
if defined WG117PKG (
    echo Copying %WG117NAME% into the scratch folder...
    robocopy "%WG117PKG%" "%WG117%\%WG117NAME%" /e /nfl /ndl /njh /njs /np >nul
    start "" "%GAME%" -snowseed -data "%WG117%" -package "%WG117%\%WG117NAME%" -notitle
) else (
    start "" "%GAME%" -snowseed -data "%WG117%" -notitle
)
goto done

:waterclock
rem 4.14 PR B: the water each source holds, hour by hour (WS-02..WS-11, SI-10): a report, then the game.
chcp 65001 >nul
set "WATER=%~dp0test-results\water"
if exist "%WATER%" rmdir /s /q "%WATER%"
mkdir "%WATER%"
echo The water tests (the curve, catchments, inflow, limits, spill, evaporation, transfers, the ledger, saves):
dotnet test "%~dp0tools\domain-tests\Tests" --filter "FullyQualifiedName~WaterSourceTests|FullyQualifiedName~SimSaveTests" <nul
if errorlevel 1 goto done
echo A year of water on the test mountain (half a minute):
dotnet test "%~dp0tools\domain-tests\Tests" --no-build --filter "Name=WS_WriteTheReportData" <nul >nul
if errorlevel 1 (echo   The report data failed. & goto done)
node "%~dp0tools\water\report.mjs" "%WATER%"
if errorlevel 1 (echo   The report needs Node on the PATH. & goto done)
echo.
echo The report opens in your browser (test-results\water\report.html):
echo   1. How full each source is over the year: the lake drawn to its 3 ft limit in December, refilled by the melt;
echo      the empty natural pond filled by the first storm; the pumped-only pond filled from the lake in November and
echo      only losing to evaporation after; the reservoir drawn to its 10%% minimum pool and refilled in April.
echo   2. Water in and out each face day: rain and snowmelt into the catchments, the stream by the month, the draws.
echo   3. The year's ledger: every term per source, and the resort's balance checked every hour (0 gal off).
start "" "%WATER%\report.html"
echo.
set "WC118="
set /p "WC118=Open the game for the hands-on part? (Y, or Enter to stop here) "
if /i not "%WC118%"=="Y" goto done
call :buildplayer
if not exist "%GAME%" goto done
set "WG118=%LOCALAPPDATA%\SkiAreaDesignChallenge-water118"
if exist "%WG118%" rmdir /s /q "%WG118%"
mkdir "%WG118%"
echo   The game opens on the demo mountain (a scratch copy; your saves stay untouched). Try:
echo   1. Snowmaking tab, Pond: draw a pond, set Starts: Empty, Build. It isn't drawn while empty; play at 4x and it
echo      rises with the rain and the melt (its card: Water level, Percent full, In, Out).
echo   2. Click it with no tool armed: Test draw +250 a few times. Out goes up, Making left counts the days and the date.
echo   3. A Pumped only pond stays empty (In 0 gpm) until 4.15's pump house.
echo   4. Save, quit, reopen the save: the water and the test draw are kept.
start "" "%GAME%" -snowseed -data "%WG118%" -notitle
goto done

:weatherlook
rem 4.06 PR A: the weather on screen. A scratch data root, so your own saves and settings stay untouched.
call :buildplayer
if not exist "%GAME%" goto done
set "WX108=%LOCALAPPDATA%\SkiAreaDesignChallenge-wx108"
if not exist "%WX108%" mkdir "%WX108%"
echo   The game opens on the demo mountain, finds a big storm in this season's forecast (skipping mornings), and
echo   plays it at 4x. Fly around: the overview (zoomed out) should stay readable, a close look gets the full storm.
echo   F9 steps how the air is drawn: this quality's own way, today's look, god rays, volumetric clouds and rays.
echo   F10 pins the next weather to compare them on (after the last, the game's own weather again).
echo   God rays show best under broken cloud or at a low sun, looking toward the sun from under the clouds.
echo   The findings round (F1-F8): fly into and out of a cloud, above the deck, and look far off at dusk and at night.
echo   A fast clock (keys 3 and 4) should slide the shadows and the weather, never step them; try a sunset at 8x.
echo   Esc, Settings, Weather: Weather on screen Off shows a clear day (the weather itself still runs); the rows below turn
echo   each part on or off: clouds 3D/Flat/Off, Cloud ceiling (clouds 1,000 ft over the summit), the fog slider, valley fog,
echo   rays, snow and rain, spindrift, cloud shadows, storm light, tree sway, sparkle. Try them in the storm.
echo   Quit the game when done.
start "" /wait "%GAME%" -data "%WX108%" -notitle -wxdemo -snowseed
rem Then the snow guns' plumes in the Lift Lab (the API 4.16's guns will use): rebuilt, so the plumes are this branch's.
call :projectfree && call :buildliftlab
if not exist "%LIFTLAB%" goto menu
echo   The Lift Lab's gun field: 500 guns, each with its plume. O steps the wind (off, calm, breeze, strong); 7 the guns
echo   up close. Esc quits.
start "" "%LIFTLAB%" -mode gunfield
goto menu

:gpuqueue
rem 0.5: the GPU queue's history, time limit and wait for play outside the queue (tools\gpu\README.md).
set "GPUPS=powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\gpu\gpu.ps1""
echo   1/3 The tests: a scratch queue with dummy commands; nothing here touches the real queue or the GPU.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\gpu\test-gpu.ps1"
echo.
echo   2/3 The real queue's history for the last 7 days (it starts empty: runs from before this change aren't in it).
%GPUPS% history -Since 7d
echo.
if not exist "%GAME%" (
  echo   3/3 skipped: no game build at %GAME% ^(choose 1 to build it^).
  pause
  goto menu
)
echo   3/3 The game opens outside the queue, as your own play does. Back here, a 5-second measure run then waits for it:
echo   "waiting: GPU process(es) outside the queue: SkiAreaDesignChallenge". Quit the game and the run goes (if a thread
echo   holds the GPU, it also waits for that, and says so). Ctrl+C here cancels the wait.
pause
start "" "%GAME%"
timeout /t 5 /nobreak >nul
%GPUPS% run -Lane measure -Name owner-demo -- ping -n 6 127.0.0.1
echo.
%GPUPS% history -Since 1h -Name owner-demo
pause
goto menu
