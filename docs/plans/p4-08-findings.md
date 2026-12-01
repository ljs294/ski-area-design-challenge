# Phase 4 · 08 Snow Look (PR B, the type looks, moguls and tracks): findings

**Audience:** the project owner and coding agents.

**Status:** the owner asked for a full revamp from these findings (2026-11-24, plan v5 approved). Round 2 is in progress,
uncommitted; a row's status changes when the owner has seen its fix in stills. See "Round 2 progress" at the end.
The owner rejected step B1b's surfaces on 2026-11-25; see "Round 3" at the end. Step G1 (corduroy from far away) is "Round 4".

**Build reviewed:** `feature/p4-08-snow-look` (uncommitted PR B work, player built 2026-11-23), the look round 1 stills:
14 raw stills in `test-results/shots408d`, 7 labelled ones sent to the owner in `test-results/review408b`. One save
(PR A's clear Jan 15 save on the drawn resort), one site.

**How the review was done:** two independent reviewers who had not written the code, one on the stills (measuring
pixels) and one on the shader and simulation code. I then checked each main claim against the code or an enlarged crop.
"Checked" in a row means I confirmed it myself; "from the code" means it follows from the code but no still shows it.

## The owner's findings (2026-11-24)

| # | Finding | Where | Fix idea | Status |
|---|---|---|---|---|
| O1 | "The color shifts are a bit too extreme." | The type gallery stills 01–03 | See R1–R3: carry the types by gloss, grain and finish, with much smaller colour steps | Recorded |
| O2 | "We also need to focus on making the game look beautiful while also implementing these changes." | The whole look | Beauty is a gate for every look change, not a later pass | Recorded |
| O3 | "The moguls also came out horribly. They're too small and hardly noticeable." | Stills 05 and 06 | See R5–R8 | Recorded |
| O4 | "I want ice to have a reflective texture to show a sheen." | Icy | See R11 | Recorded |
| O5 | "Corn should have a sparkly look about it but not reflective." | Corn | See R12 | Recorded |
| O6 | "In general, I want the user to feel immersed in the snow conditions." | The whole look | The types should read as snow you could ski, not as a colour-coded map | Recorded |

## The review's findings about the look

| # | Finding | Where | Fix idea | Status |
|---|---|---|---|---|
| R1 | Three types read as coloured stains, and corn reads ivory. In full sun, against plain snow (237 241 248): Wet granular is a flat grey 12.7 colour steps away (Lab ΔE; under 2 the eye cannot tell), Icy a baby blue 11.5 away (17 % saturated against snow's 4 %), Frozen granular a paler blue 8.7 away, Corn ivory 4.9 away. Real piste ice is grey-white with gloss; real corn is white and coarse. Checked (my own samples agree). Picture 1 | Stills 01, 01b, 33; the tint column of the look table (`Snow.hlsl` `SnowLookA`, `SnowLooks.cs`) | Cut the tints to a fraction and keep them inside real snow's range; tell types apart by light response and texture | Recorded |
| R2 | The tint about doubles when the snow is not in full sun. Icy is 11.5 steps from plain snow in sun, about 19 on a level trail at 11:00 (158 188 219), and about 20 in the storm frame. My round 1 change made this worse: I raised the tints 2.5 times because sunlit snow sits near white, where a darker tint barely shows; anywhere off that bright end the full tint shows. Checked. Not shown in any still: the grey types under cloud | Stills 12, 01; the storm frame behind still 07; `MountainTerrain.shader` 827 | The same visible step in sun and shade: tint by how lit the pixel is, or drop albedo as the main channel | Recorded |
| R3 | Four types show no difference from plain snow in sun (Powder 1.0, Packed powder 1.3, Groomed 1.5, Loose granular 1.9) and four are faint (Wet powder 2.1, Machine made 2.9, Hard packed 4.5, Corn 4.9). Powder and Packed powder are 0.6 apart; Icy and Frozen granular are two blues 3.2 apart. The grain does not help: it is under 1.5 grey levels for every type but corn and fades within tens of metres. Picture 1 | Stills 01, 10, 11, 13 | As R1; each type needs one cue that survives at play height | Recorded |
| R4 | Type borders look laid on. On a trail a border is 1–2 m wide with a dead flat fill, like a tarp; off the trail the same border is a 7 m blur; where a stripe leaves the trail the edge turns into right-angle steps. The gallery's stripes are artificial, but the game's real type changes follow the same cells. Checked in crops | Stills 33, 30, 32, 12; `Snow.hlsl` `SnowSurfaceAt` (fine cells against the 8 m map) | Feather the type over a few cells with an uneven edge; one border style on and off the trail | Recorded |
| R5 | Moguls are stripes on gentle trails. The bump rows are spaced by 1.5 m of height lost, so a bump's length runs with the slope: 18 m at 5 %, 9 m at 10 %, 3.6 m at 25 %, 2.25 m at 40 %; every bump is 2.4 m wide. Real moguls are 3–5 m both ways. The mogul still shows about 8 parallel dark bands, each about 29 m long, with shadow-dark cores. Checked (code and crop). Picture 2 | Stills 20–22 (labelled 05, 06); `MountainTerrain.shader` 892 `MogulField(u / 4.0, i.earthY / 1.5)` | Space bumps by distance along the trail, which needs a real along-trail coordinate; no moguls on gentle trails | Recorded |
| R6 | Moguls are too faint to read, as the owner saw. Three causes. (1) Shading only: at 11:00 the bumps vary by about ±6 % in brightness and cast no shadow. (2) A bump's slope down the trail is scaled by the trail's grade, so on gentle and medium trails it is lit from the sides only, as a ridge. (3) In play the amount is small: 300 passes give a mogul amount of 0.15 of full (the stills used 0.86), and the fade starts at about 0.3 m a pixel, not the metre the comment says. From the code, except the ±6 % (measured) | Stills 20, 21; `MountainTerrain.shader` 887–896; `SimWorld.Trails.cs` | Real bumps in the snow surface (the plan's decision 2 said "real bumps only if the stills look flat"; they do), with their own shadows; sized and spaced like real moguls | Recorded |
| R7 | A row of small square tiles with dark arcs runs down the mogul trail's edge, about 1 m each. Absent without moguls. Cause not confirmed; R17's derivative branch at the trail's edge is the likely one. Checked in the crop. Picture 2 | Stills 20–22, left edge of the trail | Fade the moguls to nothing over the trail's edge cells; fix the derivatives (R17) | Recorded |
| R8 | Worn-in tracks never read as ski turns. On a nearly level trail they are eight straight parallel lines, like tyre marks, because the turns are spaced by height lost as well. On a slope they are one neat squiggle a lane, never crossing, with a bright rim that makes them look engraved, and the same lines on every type. 400 real passes leave a scraped, braided surface. Checked in crops. Picture 4 | Stills 10, 13, 32; `MountainTerrain.shader` `SkiTracks` | Turn length by distance; lines that cross lanes and vary; at high pass counts a scraped surface, not lines | Recorded |
| R9 | On a trail that runs across the hill (a traverse or a catwalk) height changes across the trail, so the mogul lattice shears into diagonal bands and the track lines tilt and break up. Height cannot stand in for "distance along the trail". From the code; the diagonal bands in picture 2 fit it | `MountainTerrain.shader` 892, 906 | The along-trail distance from the trail's own data | Recorded |
| R10 | In a real game a track line will switch on and off along a trail. Whether a lane draws its line is decided from the passes of the cells under each pixel, which differ cell to cell; passes are stored in fours, so 1–3 read as none; cells that are not the trail's own add none. From the code; the stills used an even 400 passes, so they could not show it | `MountainTerrain.shader` 901–904; `Snow.hlsl` 405 | Decide a line's presence per lane over a longer stretch, not per pixel | Recorded |
| R11 | Tracks cannot be seen from play height: from 70 m further back powder's lines are 2–4 % hairlines. From far away they are replaced by an even darkening that is about 2.4 times too dark for the lines it stands for and changes with the direction the trail faces the camera. The order by type does hold close up (powder 10–28 %, machine made 6–19 %, packed 2–4.5 %, icy under 3 %) | Stills 14, 10–13; `MountainTerrain.shader` 907–908 | A far look that matches the near one in brightness and does not depend on view direction | Recorded |
| R12 | Ice has a hot spot, not a sheen (O4). Its highlight is 2.5° wide and very bright, so it shows only at the exact mirror angle: one burnt-out patch at the camera's feet with a rippled, water-like texture, and torn white patches that follow the ground's facets at mid distance. Everywhere else ice is flat pale blue. Nothing reflects the sky and nothing strengthens at a low angle, which is where real ice shines. Summed over all angles ice reflects about 5 times less highlight than packed powder; Hard packed shows more sheen than Icy in still 21. Checked (code and crop). Picture 3 | Stills 12, 21, 01; `MountainTerrain.shader` 968 | A wide soft sheen that grows at low angles and picks up the sky's colour, plus a small bright core, on smoothed normals | Recorded |
| R13 | Corn has no sparkle (O5), and nothing sparkles in any still, powder included. Corn's sparkle is 0 in the look table, as the approved plan's table had it; the owner's ask changes that. The sparkle itself only exists in bluebird weather near the camera, and it is switched off by dark snow, so the dark tints (Icy, Frozen granular, Wet granular) cancel their own sparkle. Corn's grain draws as a lattice of soft grey pits, like styrofoam. Checked (code and crop). Picture 3 | Stills 30–32, 10; `Snow.hlsl` `SnowLookB`; `Weather.hlsl` 371–393 | Sparse bright points on corn that come and go as the view moves, with no mirror highlight; a grain that is not a lattice | Recorded |
| R14 | The grain's size is blended across a type border, so between fine and coarse types the pattern is squeezed and stretched and will swim as the blend changes. From the code | `MountainTerrain.shader` 829–835 | Blend two grains by weight, not one grain's size | Recorded |
| R15 | Snow can be brighter than white before lighting: powder's tint is 1.05–1.06, machine made's blue 1.075, and groomed machine made reaches about 1.15 with the corduroy's own brightening. From the code | `Snow.hlsl` `SnowLookA`; `MountainTerrain.shader` 881–882 | Keep every tint at or under 1 | Recorded |

## The review's findings about the code, the simulation and the tests

| # | Finding | Where | Fix idea | Status |
|---|---|---|---|---|
| R16 | Every snow pixel now does more work: 4 reads of the 8 m map even where the trail's own cells answer everything, the fine cells read twice (once for the look, once for the corduroy), two noise lookups for the grain, and the mogul and track patterns. No before-and-after speed numbers exist yet; the measure runs were still to come | `Snow.hlsl` `SnowSurfaceAt`, `FineCorduroyOf` | Read once; skip the 8 m reads when not needed; measure before and after | Recorded |
| R17 | The screen derivatives the corduroy, moguls and tracks all need are taken inside a per-pixel branch on the snow's weight, which the comment above it says must not happen. At snow edges and trail edges the across-trail direction is undefined, giving speckles there (see R7). The pattern was there before PR B for the corduroy; it now feeds three effects | `MountainTerrain.shader` 848–857 | Take the derivatives before the branch | Recorded |
| R18 | The powder reset now zeroes a cell's passes (owner's decision 1), and the same count also drives the type changes (powder to packed, packed to hard) and the corduroy's wear, so those restart too. The reset only fires when the 8 m block's type changes to Powder or Wet powder, so a block already rated powder keeps its skied lane's old passes under new snow. The season golden value has not been re-run on this change | `SnowHour.cs` 644–654; `SimWorld.Trails.cs` 258–261 | Decide whether those restarts are wanted; reset by the cell's own new snow; run the golden check (a re-pin needs the owner's OK) | Recorded |
| R19 | Passes that build up while a cell is groomed, or on ground too gentle for moguls, never count toward moguls later. Before PR B a cell that lost its groomed finish jumped straight to moguls for all its passes. This follows from decision 1 but was not spelled out | `SimWorld.Trails.cs` 250–255 | Confirm with the owner as the intended rule | Recorded |
| R20 | The tests prove the numbers match, not that the snow looks right. They check that the shader's table equals the C# copy and that some numbers are in order. The "ice has the brightest, tightest highlight" test passes while the lit result is the opposite of a sheen (R12). The probe's fifth pass (corduroy, moguls, passes) is never drawn by any test. Nothing tests the mogul or track sizes, the lit picture, or the sparkle. Checked | `SnowLooksTests.cs`; `FineSnowAtlasTests.cs`; `SnowProbe.shader` | Tests on the lit result: sizes on the ground at several slopes, the colour step from plain snow in sun and shade, a sheen at a low angle | Recorded |
| R21 | The type gallery is never cleared: each new gallery leaves the earlier ones' stripes on the ground (see V2). A bad line in a shot list stops the run without quitting. Capture runs only; a normal game is not affected. Checked | `SurfaceStates.cs` `ShowTypeGallery`; `MountainViewer.SnowTypes.cs` `RunLookShots` | Restore the cells outside the new window; quit on a bad line | Recorded |

## Findings about my round 1 stills (what they did not prove)

| # | Finding | Where | Fix idea | Status |
|---|---|---|---|---|
| V1 | Still 03's title was wrong. "The stripes looking toward the sun" was shot with the sun behind the camera: the trees' shadows fall away from the camera in it. The same is true of the three icy shots from that side, so the sheen was never tested from the sun's side. My mistake in the camera's heading | Stills 30–33 (labelled 03) | Shoot toward the sun (heading about 200 at 14:00) and check the shadows before sending | Recorded |
| V2 | Stripes from earlier shots stayed on the ground (R21), so later stills carry unexplained blue, cream and grey blocks: the blue wedge in stills 10, 32 and 33 and the block beside the tracks in labelled 07. No still after 01b shows the save's real snow outside its window | Stills 10–33; labelled 03, 07 | One gallery at a time; a clean frame of the real save | Recorded |
| V3 | The mogul stills framed the wrong thing. The mogul patch is about 3 % of the frame, 55–80 m away, on a nearly level stretch. The foreground is not trail; its dark blotches at 15:00 are not moguls (their source is not confirmed) and invite the reading "small moguls" | Labelled 05, 06 | Moguls on a real pitch (20–25°) with the camera on the trail, at 11:00 and 15:00 | Recorded |
| V4 | Still 04's title said "the brightest, tightest glints"; the glint in it is one patch at least 860 pixels wide. Labelled 07 came from an earlier run in a storm, not from the clear-day set | Labelled 04, 07 | Titles state only what was measured | Recorded |
| V5 | Label dots sit on trees for Powder and Packed powder (stills 01, 02) and Icy (03), and the labels alternate ends, so neighbours are hard to compare. The labels are on the right stripes | Labelled 01–03 | Dots on open snow; labels in stripe order along one side | Recorded |
| V6 | I reported "tracks don't show on the open slope and I haven't found out why". That slope is not trail. Tracks do draw on a trail on a slope (still 32's corner) | My round 1 report | Closed by this review | Recorded |
| V7 | Not shown by any still: the types under cloud, in shade or at dusk (only Powder, Packed powder and Groomed appear in shade); moguls on a real pitch; tracks or moguls from a normal play height; groomed corduroy beside packed and hard packed close up; the corduroy before-and-after pair | The round 1 set | The next round's shot list | Recorded |

## Pictures

### 1. How far each type's colour moved from plain snow (still 01, full sun, 11:00)
![Colour step of each snow type from plain snow](images/p4-08-findings/01-colour-steps.webp)

### 2. Mogul length by the trail's slope, and the mogul still enlarged
![Mogul length by slope and the enlarged still](images/p4-08-findings/02-mogul-size.webp)

### 3. Ice and corn close up
![Ice's highlight and corn's grain](images/p4-08-findings/03-ice-and-corn.webp)

### 4. Tracks on a level trail and on a slope
![Tracks as straight lines and as squiggles](images/p4-08-findings/04-tracks.webp)

## Round 2 progress (2026-11-24, uncommitted)

Step B0 (foundations) and step B1a (shine and sparkle) are built and with the owner as stills (`test-results/review408r2a`).

- **In the build, awaiting the owner's look:** R1, R2, R15 (tints within a few percent of plain snow, none above white;
  lit test: every type within 3 colour steps of plain snow in sun and shade, ice's glassy patches within 6.5);
  R12 (ice: mirrored sky that grows at low angles, a broad rippled glare toward the sun, none under a closed deck);
  R13 (sparkle of its own in any direct sun, by type; corn sparkles and never shines).
- **Fixed in code and tests:** R16 (each fine cell read once; no 8 m reads inside a trail), R17 (the trail offset and its
  derivatives outside every branch; the snow's light takes none), R18 (the reset is the cell's own new snow; test SL10),
  R20 (tests on the lit result, `SnowLitTests`), R21, V1, V2 (the gallery puts back what it overwrote; `sun=` headings
  checked against the sun; a bad shot line stops the run), V5 (labels on the clearest spot of each stripe).
- **Removed until their steps:** round 1's moguls and tracks (R5 to R11) and its lattice grain (R14).
- **New finding R22:** sun-facing snow draws at 253 to 255 of 255, so sparkle and glare added on top of it cannot show
  there; they show on snow the sun rakes or that faces away. From play height in full sun only ice's glare shows. A
  small cut in the snow's brightness would open room for both; the owner's call.

## Round 3: the B1b surfaces (2026-11-25)

The owner rejected step B1b's surfaces and asked for an adversarial review and research. Nothing below is fixed; every row
is Recorded until the owner says how to go on.

**What was reviewed:** the 10 B1b stills sent to the owner (`test-results/review408r2b`) and the uncommitted B1b code
(`SnowReliefTextures.cs`, the `SnowLookRelief` table in `Snow.hlsl`, `SnowRelief` in `SnowLighting.hlsl`).

**How:** one independent reviewer who had not written the code read the generator and the shader and looked at stills
2, 3, 4 and 10. Two research passes read published sources: one on what each snow type really looks like, one on how
games and papers draw snow. I checked every code claim against the files and looked at the four stills again. I did not
reopen the research pages myself; where the researcher marked a point as its own reading, the row says "inferred".

### The owner's findings (2026-11-25)

| # | Finding | Where | Fix idea | Status |
|---|---|---|---|---|
| O7 | "I do not like the assigned textures." | All B1b surfaces | See R25: choose each type's surface from what a skier sees, before building | Recorded |
| O8 | "Corn looks like a salt field and instead it should look like a bunch of perfectly circular granules." | Still 2 (corn close) | See R23 | Recorded |
| O9 | "Powder with stripes is weird, it should just be a smooth surface without much texture." | Still 4 (new powder close) | See R24 | Recorded |
| O10 | "If texture is too hard to show, we can also align on color and reflectivity alone." (said after reading this round) | All types | Carry the types by colour and reflectivity; keep texture only where it is a real, large feature. To settle in the next plan | Recorded |

### The review's findings about the surfaces

| # | Finding | Where | Fix idea | Status |
|---|---|---|---|---|
| R23 | **Corn is drawn as a net of ridged cells.** The texture is a cell pattern with a raised rim on every cell border, so the eye sees polygons, not grains. It is laid twice, with cells 0.35 m and 0.73 m across, and at one of the highest strengths in the table (0.25). Real corn grains are 2 to 3 mm. Checked. | `SnowReliefTextures.cs` (Cups), `SnowLighting.hlsl` (3.5 m and 7.3 m tiles), still 2 | Separate round beads with gaps and no rims. How large to draw them is the owner's choice (see the open questions) | Recorded |
| R24 | **Powder's stripes are one regular wave.** The texture is a single sine with 10 crests a tile, laid twice in nearly the same direction (20 and 27 degrees), so the crests sit 0.4 m and 0.9 m apart and read as stripes. New powder keeps 40 % of it, about as much texture as machine groomed snow. Checked. | `SnowReliefTextures.cs` (Ripple), `SnowLighting.hlsl`, `Snow.hlsl` (0.18, fresh factor 0.6), still 4 | No relief on powder. Carry it by softness, soft shadows and fine sparkle | Recorded |
| R25 | **A rare feature was presented as each type's everyday look.** Sun cups belong to late-season high snowfields, not to a ski run. Wind ripples form only while snow is blowing. Wet powder got ripples too, though heavy wet snow does not form them. The cause is the plan's own look table, which I wrote without researching real snow first. Checked. | Plan v5's look table; `SnowLookRelief` | Rewrite the surface column from the research below, and have the owner agree it before any build | Recorded |
| R26 | **The granular types are drawn as pebbles 2.5 cm and 9 cm across.** Real granules are 1 to 5 mm ("similar to rock salt"). Still 3 reads as curd or an orange peel, not as loose grains. Checked. | `SnowReliefTextures.cs` (Pebble, 28 cells on a 0.7 m tile), still 3 | Same as R23: decide the drawn size on purpose | Recorded |
| R27 | **Frozen, loose and wet granular share one texture.** Frozen and loose have the same strength (0.30); wet is the same pattern, weaker (0.22). Nothing on the surface says frozen, loose or wet. Checked. | `Snow.hlsl` (`SnowLookRelief` rows 7 to 9) | Tell them apart by what differs in reality: welded and dull (frozen), dry and loose (loose), dark and glistening (wet) | Recorded |
| R28 | **Packed powder, machine made and machine groomed share one texture**, at strengths 0.10, 0.08 and 0.06. Powder and wet powder share another. Only corn has a texture of its own. Checked. | `SnowLookRelief` rows 1 to 3, 10, 11 | The research says machine made looks like packed snow to the eye, so some sharing may be right; decide it per type | Recorded |
| R29 | **Hard pack and ice have almost no surface of their own** (strengths 0.035 and 0.02). I lowered them in run 7 because the stronger scrape looked like sand ripples. They now rest on shine alone. From the code. | `SnowLookRelief` rows 4, 5; still 5 | Research: hard pack is chalk white and matt, ice is translucent and glazed; that difference is shine and tone, not relief | Recorded |
| R30 | **The surfaces exist only close up.** They are at full strength within 15 m and gone by 60 m. At play height (still 10, 420 m) step B1b adds nothing: only the glassy stripes show. Checked. | `SnowLighting.hlsl` (`SnowRelief`, 0.03 to 0.12 m a pixel), still 10 | Research: beyond a few metres every type reads by tone, sheen and features of centimetres to metres (tracks, corduroy, chop, moguls), not by grain | Recorded |
| R31 | **The relief only bends the light.** Rims and grains cast no shadow on each other and have no depth, so at a low sun the rims read as drawn lines. Checked. | `SnowLighting.hlsl` (`SnowLit`) | A baked shadow or hollow-darkening channel in the texture | Recorded |
| R32 | **Two sizes of one pattern laid over each other.** Corn shows two nets at once; powder's two sets of crests beat against each other. Checked on stills 2 and 4. | `SnowLighting.hlsl` (`SnowRelief`) | One size, with a method that hides the repeat | Recorded |
| R33 | **Corn's sparkle is 3 cm glints, the brightest in the table.** With the rims they read as salt crystals. Real glints are pin-points, each a tiny image of the sun, rare, brighter than white, and swapping as the view moves. This may be part of why the owner found the sparkle "kinda weird" in B1a. From the code and the research; not tested. | `Snow.hlsl` (`SnowLookSparkle` row 6: 1.30, grain 0.030 m) | Smaller, rarer, brighter points; the owner's wish for sparkly corn (O5) stands | Recorded |
| R34 | **Shimmer under a moving camera was never measured.** The texture's smaller copies are plain averages and no clip was taken. Not checked. | `SnowReliefTextures.cs` (`Halve`) | A short moving clip before the next gate | Recorded |

### Findings about my B1b tests and stills

| # | Finding | Where | Fix idea | Status |
|---|---|---|---|---|
| V8 | **The tests check structure, not likeness.** They prove no seam, no lattice, the right direction, equal slope and a contrast number. None compares a feature's size with the real one or a type with its real look, so all 24 passed on surfaces the owner rejected. Checked. | `SnowReliefTests.cs`, `SnowLitTests.cs` (`EachTypeShowsItsOwnSurface`) | A size check against the agreed table; the look itself can only be judged against a written description | Recorded |
| V9 | **Every close-up was taken at 6 m**, the distance where the relief is strongest. No still sits between 20 m and 400 m, where the game is mostly played. Checked. | `lookshots408r2f.txt`, `lookshots408r2g.txt` | Each type at three set distances | Recorded |
| V10 | **The captions named what I meant to draw** ("Soft sun cups", "Wind ripples"), which leads the viewer, and no still had the real look described beside it. Checked. | `test-results/review408r2b` titles | Captions state the type and the distance; the real look goes beside it | Recorded |
| V11 | **I built before researching.** The surfaces came from my own idea of each type, and I sent stills without checking them against any reference. | The B1b step | Research and an agreed table first (R25) | Recorded |

### What each type really looks like (research)

Sources are listed at the end. "Inferred" means the researcher's reading of the sources, not a quoted line.

| Type | Official wording | To the eye |
|---|---|---|
| Powder | New, dry, fluffy snow | A smooth, unmarked bed of whole flakes, under 0.5 mm; matt, soft shadows, the type that sparkles most. Ripples appear only once wind works it |
| Packed powder | Powder pressed by grooming or skiers; not fluffy, not hard | Smooth, even, matt white; grains too fine to see; ski tracks (inferred) |
| Machine groomed | Freshly groomed by a snowcat | Evenly spaced corduroy ridges; from far off, sheen stripes along each pass (inferred) |
| Machine made | Not a separate surface code in the glossaries read | Tiny round ice grains, dense; to the naked eye much like natural packed snow |
| Hard pack | Dense, harder than packed powder, softer than ice; never melted | Smooth, opaque, chalk white and matt, with scraped lanes (inferred) |
| Icy | A hard glazed surface; breaks into chunks, not granules | Translucent, shiny, grey-blue; no grains to see; a glitter path like sun on water |
| Frozen granular | Wet granular snow refrozen solid; a pole still sticks in | Opaque, off-white, rough welded granules, a dull sheen without glaze (inferred) |
| Loose granular | "Loose granules similar to rock salt" | Dry, loose, sugary granules that roll and gather in piles (inferred). This is the real salt look |
| Corn | "Large ice-like granules", loose when warm, frozen together when cold | Rounded grains of 2 to 3 mm, named for corn kernels. Frozen hard in the morning; ripe at midday it is smooth and velvety, a moist beaded layer at your feet and a slightly glistening sheet beyond a few metres (inferred) |
| Wet granular | Granular snow gone wet and soft | Darker and greyer, a wet glisten, pushed-up piles and ruts (inferred) |
| Wet powder | Snow wet when it falls, or powder wetted by warmth or rain | Still smooth and white, but heavy and clumpy; no sparkle (inferred) |

Other points from the research:

- **Sun cups** are hollows 20 to 80 cm apart on late-season snowfields. My size was right; the feature was wrong for a ski run.
- **Wind ripples** are 10 to 25 cm apart and 0.5 to 2 cm high, and form only while snow is blowing. Wind also breaks the
  flakes and kills the sparkle.
- **Sparkle** comes from flat crystal faces acting as tiny mirrors. It is strongest on new, dry snow in calm weather for a
  day or two, and weak on old, wind-broken or melted snow. By that, real corn sparkles little (inferred); the owner
  asked for sparkly corn (O5), and that stands.
- **No real grain can be seen in the game.** One pixel covers about 12 mm from 6 m away and 120 mm from 60 m. A 3 mm grain
  is below one pixel at every camera distance, so any visible granule is drawn larger than life on purpose.

### How games and papers draw it (research)

- **Round grains:** a plain cell pattern leaves a crease on every cell border, which is what draws the polygon net. A disc
  inside each cell gives separate round shapes instead.
- **Journey's sand** models no grains at all: a random fine texture tilts the light, and three highlights do the work (a
  rim, a broad sheet highlight, and rare glitter set brighter than white so the bloom spreads it).
- **Soft snow** in shipped games is mostly light, not relief: light that wraps past the shadow line, shade tinted with
  the sky's colour, and very low relief.
- **Sparkle that looks wrong** is usually too dense, too even in size, or pops as the camera moves. The published fixes
  anchor the points in the world, blend between sizes by distance, and keep the points rare and very bright. The most
  exact published methods cost 0.2 to 1.1 ms a frame, more than this step's whole 0.15 ms.
- **Far away, relief should turn into dullness**, not vanish: a rough surface seen from afar is a less shiny one.
- **Hiding a texture's repeat** has two published methods (three samples each).
- **Not found:** any written account of how the named ski and snow games shade their snow, or any game that shows snow
  conditions from a strategy camera.

### Open questions for the next plan

1. **How large are corn's granules drawn, and from how far should they show?** Real ones are invisible at any game
   distance, so this is a look choice.
2. **Which types need a close-up surface of their own at all?** The research says most types differ by tone, sheen,
   softness and sparkle, and by larger features such as corduroy, tracks and chop, not by grain.
3. **Should loose granular be the type with visible loose granules**, since its official wording is the rock-salt one,
   and how should it then differ from corn?

### Round 3 progress (2026-11-25, uncommitted)

The owner chose colour and reflectivity alone (O10), dropped every surface texture including corn's granules, and set the
colour at about a third of round 1's strength. Plan v6 step C1 is built and with the owner as stills
(`test-results/review408c1-final`).

- **In the build, awaiting the owner's look:** O8, O9, R23 to R29, R31, R32 (no type has a texture: the relief textures,
  their table and their tests are deleted; the surface is smooth for every type). O10 (four families by colour: fresh,
  packed and groomed, hard and icy, spring and wet; shine and sparkle, unchanged from B1a, tell the types apart inside a
  family).
- **Measured on the stills** (colour step from the powder stripe, flat ground from above, 11:00 sun): packed powder 2.1,
  groomed 1.2, hard packed 5.0, icy 6.0, frozen granular 5.7, corn 3.9, loose granular 4.0, wet granular 4.6, wet powder
  3.5. Round 1's strongest was 12.7. The numbers move with the view: from a lower eye the glassy types mirror more sky
  and read stronger (icy 7.5 at 150 m), and under a closed deck the glassy types show clearly while the tinted spring
  types are faint.
- **Not changed:** R33 (the sparkle is as the owner accepted it in B1a). R30 (nothing type-specific shows close up
  now; from play height the families are faint in full sun).
- **New finding R35:** the lit test's picture of the game was wrong. It used an ACES curve; the game uses URP's Neutral
  tone map with contrast, so the test read colour steps about 2.5 times too small. The test now models the game's own
  grade, and the built game still shows about 1.35 times its step for tinted types. Fixed in `SnowLitTests.Lab`.
- **New finding R36:** how softly the sun wraps a type ("soft") is also a brightness difference on ground the low sun
  rakes: with no tint at all, hard pack already sat about 4 steps from powder and ice about 9. Hard packed, frozen
  granular, icy and wet granular now wrap a little more (0.10, 0.08, 0.05, 0.10), so the family's colour comes from its
  tint and stays the same on every slope.
- **New finding V12:** the "building" weather look is broken cloud that drifts, so a still asked for under cloud came out
  in sun on one run. Cloud stills now use the closed "storm" deck. From 270 m above the valley floor that deck hides the
  ground, so the cloud still is the 150 m one.
- **Not done:** the short moving clip for shimmer (R34). Its cause, the relief texture, is gone; a clip needs a measure
  run, which is not yet asked for.

### Pictures (round 3)

#### 5. Corn: the ridged cells, and round granules as an illustration
![Corn's ridged cells beside separate round granules](images/p4-08-findings/05-corn-salt-flat.webp)

#### 6. Powder: where the stripes come from
![Powder's stripes and the wave that makes them](images/p4-08-findings/06-powder-stripes.webp)

#### 7. Feature sizes: real snow against what was drawn
![Real and drawn feature sizes on one scale](images/p4-08-findings/07-feature-sizes.webp)

#### 8. Eleven types, five textures
![Which snow types share a texture](images/p4-08-findings/08-types-share-textures.webp)

### Sources (read 2026-11-25 by the research passes)

- Surface condition wording: <https://www.iskiny.com/surface-conditions-codes>,
  <https://www.missionridge.com/surface-conditions-descriptions>,
  <https://www.skisoutheast.com/surface-conditions-101-what-is-corn/>
- Grain shapes and sizes: the International Classification for Seasonal Snow on the Ground,
  <https://cryosphericsciences.org/wp-content/uploads/2019/02/snowclass_2009-11-23-tagged-highres.pdf>
- Corn: <https://avalanche.org/avalanche-encyclopedia/corn-snow/>,
  <https://www.outsidebozeman.com/departments/sizing-spring-corn>
- Sun cups: <https://en.wikipedia.org/wiki/Suncup_(snow)>, <https://snowbrains.com/what-are-suncups-and-how-do-they-form>
- Wind-worked snow: <https://tc.copernicus.org/articles/13/1267/2019/>, <https://avalanche.org/avalanche-encyclopedia/sastrugi/>
- Sparkle: <https://www.montana.edu/jshaw/documents/Snow%20sparkles%20-%20VollmerShaw%20-%20Phys%20Ed%202013.pdf>,
  <https://wxguys.ssec.wisc.edu/2020/02/17/snow-sparkle/>, <https://northernwoodlands.org/outside_story/article/sparkle-snow>
- Cell patterns: <https://iquilezles.org/articles/voronoilines/>,
  <https://docs.blender.org/manual/en/4.2/render/shader_nodes/textures/voronoi.html>
- Journey's sand: <https://www.alanzucconi.com/2019/10/08/journey-sand-shader-3/> (and parts 2, 4 and 5)
- Snow in shipped games: <https://www.slideshare.net/colinbb/gdc2014-deformable-snow-rendering-in-batman-arkham-origins>,
  <https://80.lv/articles/santa-monica-s-senior-programmer-on-how-god-of-war-ragnar-k-s-snow-system-was-made>
- Sparkle methods and their cost: <https://arxiv.org/abs/2306.05051>, <https://advances.realtimerendering.com/s2015/>
- Relief seen from afar: <https://realtimerendering.com/advances/s2018/MaterialAdvancesInWWII-course_notes.pdf>
- Hiding a repeat: <https://jcgt.org/published/0011/03/05/paper-lowres.pdf>, <https://eheitzresearch.wordpress.com/722-2/>

## Round 4: corduroy from far away (step G1, 2026-11-25)

The owner asked (2026-11-25): "Can we make the groomed texture more noticeable from further away?", with photos of
grooming and groomed trails. Plan v7 step G1 answers it. The owner kept my three guesses: 5.5 m lanes from
`Pacing.GroomPassMm` (SK3 v2), the real amount of contrast tuned on stills, and under a closed deck faint with the joins
still showing.

### What the photos show (free-licence photos on Wikimedia Commons, credited as Commons lists them)

| Distance | What reads | Photo |
|---|---|---|
| Close (under 10 m) | Ridges about 2–3 cm apart; the grooves deep blue in a low sun | Lenzerheide (Maciupiciu68, CC BY-SA 4.0) |
| Where two passes meet | A rough strip 10–50 cm wide where the ridges break; sometimes a small step | Kronplatz (Zefram, CC BY 2.0 de) |
| Mid (50–300 m) | The ridges blur into a fine streak; the joins show as thin lines along the run's curves, and neighbouring passes as bands of slightly different tone | Seceda, morning (Wolfgang Moroder, CC BY-SA 3.0) |
| Far (from the air) | Smooth, even ribbons with faint streaks down the run and crisp edges | Courchevel (Nikgrech, CC BY-SA 3.0); Bristol Mountain (meg colombo, CC BY 2.0) |
| Light | Strongest with the sun low across the ridges or the eye toward the sun; weak with the sun behind; almost gone under a closed overcast | All of the above; Northeast Slopes drone, overcast (Redjar, CC BY-SA 4.0) |
| Afternoon | Skied away; ski tracks replace it | Les Arcs, Val-Cenis chairlift views (Florian Pépellin, CC BY-SA 4.0) |

The PistenBully 600 Polar datasheet lists a 5.48 m finisher; the game's groomers already work 5.5 m passes (GO-16 v2).

### The owner's findings on the G1 stills (2026-11-25)

| # | Finding | Where | Fix idea | Status |
|---|---|---|---|---|
| O-G1-1 | "These lines are too prominent" (circled on the game half of still 05) | West Cat Track toward the sun, the foreground: a join between two passes and the close ridges beside it | Measured on still 05: the join is a smooth band about 15 grey levels brighter than the passes beside it (it gets flat snow's full sun while the passes are shaded), where real joins are broken ridges of about the passes' tone; the close ridges swing about 19% of their mean against about 12% in the Seceda photo. Give the join the passes' tone with a broken edge, so it reads as a faint line, and soften the close ridges. Owner 2026-11-25: "The big white lines that break up the corduroy" (the joins). Fixed: at a join the ridges carry on, CordJoinLift (0.3) shallower and half a ridge out of step, and its groove light keeps 70% of the passes' (CorduroyJoinSun); the close ridges are unchanged. Re-shot (stills 11, 12): no white band; 150 m toward the sun still 8.7, across 6.4. Owner on stills 11–12: "No remove the line entirely please": the join strip is gone (no CordJoinMetres, CordStripCover or CorduroyJoinSun); passes still differ by depth and turn. Re-shot (stills 13, 14): no seam; 150 m toward the sun 8.7, across 6.7 | Fixed v2, with the owner |
| O-G1-2 | "I don't like the color difference between the passes, please make them the same" (circled on still 13: a darker diagonal pass) | Still 13, West Cat Track | Each pass had its own ridge depth (±25%) and turn (±4°) from a hash (G1-F2's fix). Removed: every pass is the same, so the passes aren't drawn at all (no `_TrailParams.w`, no `TrailSurfaceMap.PassMetres`). Re-shot (still 15): one even tone; 150 m toward the sun 9.3, across 9.2 | Fixed, with the owner |
| O-G1-3 | "Can we make the texture size a tad bigger? Are the corduroy line sizes accurate?" | The ridges | No groomer maker publishes the finisher's ridge pitch that we found; close-up photos (Lenzerheide) show about 2–3 cm. The game had 1 in (25 mm), accurate but at the fine end. Now 1¼ in (32 mm) apart and 10 mm deep, the same slope, so the far-away tone is unchanged. Re-shot (stills 16–18): 150 m toward the sun 9.3, 60 m 5.6, 6 m close-up 8.7 | Fixed, with the owner |

### The review's findings about the old corduroy

| # | Finding | Where | Fix | Status |
|---|---|---|---|---|
| G1-F1 | Ridges under 2 pixels averaged the light on their two faces with no shadow and no view, so a low sun across them made the snow slightly brighter; real corduroy goes darker and bluer, most toward the sun | `MountainTerrain.shader`, the far corduroy | A V-groove model with shadowing and masking (`CorduroyLight`); it scales the sun only, so shaded grooves keep the blue sky; the close ridges use the same shadow so near and far match | In the build |
| G1-F2 | Neighbouring passes differed by at most ±2%, invisible on sunlit snow at 253–255 | The pass shade | Each pass has its own depth (±25%) and turn (±4°) from a hash: bands in the sun, alike under cloud | Replaced by O-G1-2: every pass the same |
| G1-F3 | The joins were 6 cm, 7% darker, lost past about 100 m | The joins | A 0.3 m strip with no ridges, box-filtered by its share of the pixel: no shimmer | Replaced by O-G1-1: no join line at all |
| G1-F4 | A flat +3–5% brightening of groomed snow sat above white in the sun | The groomed tint | Removed | In the build |
| G1-F5 | The lanes were SK3's 15 ft; the groomers work 5.5 m | `TrailSurfaceMap` | `_TrailParams.w` from `Pacing.GroomPassMm` | Replaced by O-G1-2: no lanes drawn (SK3 v2) |
| G1-F6 | Under the storm deck the groove light still darkened groomed snow by about 8 L; real corduroy all but vanishes | The gate's storm still (09) | `CorduroyUnderCloud`: the groove sun light fades over cloud cover 0.5–0.9, as the sun disc does | In the build; re-shot: the groove light now adds nothing under the deck (12.7 on, 12.4 off) |

### Measured on the stills (CIE Lab, groomed against the snow beside it, same row band; West Cat Track, Jan 13)

| View | Groove light on | Groove light off | Target |
|---|---|---|---|
| Toward the sun, 150 m | 8.7 | 2.3 | 6 or more |
| Across the sun, 150 m | 6.7 | 3.0 | 6 or more |
| Raking sun 3 PM, 150 m | 7.8 | | 6 or more |
| Sun behind, 150 m | 0.9 | 0.7 | 3 or less |
| 60 m toward the sun | 4.8 | | |
| Close-up 6 m, across | 8.3 | | |
| Close-up 6 m, toward | 0.7 | | |
| Storm deck, 150 m, before the cloud fade | 21.1 | 12.6 | 2 or less |
| Storm deck, 150 m, with the cloud fade | 12.7 | 12.4 | 2 or less (the 12.4 left is G1-F8) |

### Other findings from G1

| # | Finding | Status |
|---|---|---|
| G1-F7 | No still since PR A showed any corduroy at all, and nothing caught it. `-lookshots` now logs how many groomed squares each shot shows and where, so a still with none can't pass unnoticed (V7) | In the build |
| G1-F8 | Even with the groove light off, groomed snow under the storm deck sits about 12.6 from the powder beside it: C1's colour step for the packed family reads stronger under a closed deck than in sun | Recorded for C1's gate (0.0 noted it) |
| G1-F9 | Partial grooming shows 8 m stair-steps on screen: the grooming sim marks whole 8 m squares | Recorded; 0.0's backlog (task 4.25's sim) |
| G1-F10 | BB28 (main since 4.25 PR A): a save made while tonight's plan holds pieces of work does not reopen ("a piece's lane holds 2049"): the lane is written as a byte and read as 4 | Hotfix branch `fix/p4-26-groom-lane-read`, test GO09; waits for the owner's OK |
| G1-F11 | BB29: a reopened save's trail snow logs "0 squares as saved ... 18321 new" although the layout hash matches, so groomed snow is lost on reopening | Recorded; chip 4.31 |
| G1-F12 | `-simto MM-DD` goes to the first face day whose label is on or after the date; Jan 14 and 15 land on Jan 16, which was snowed over. Stills use Jan 13 (the morning after a clear groomed night) | Recorded (dev only) |
| G1-F13 | The 600 m still had no groomed snow in frame | Recorded; no far still yet |

## Round 5: moguls (step B2a, 2026-11-26)

Plan v8 (owner approved 2026-11-26): SN-17 v3 in the simulation, each trail's ribbon (`TrailSurface`: moguls counted down a
smoothed, mitred centreline), and the look (`MogulRelief`, `MogulLight`, `Moguls.hlsl`). Round 1's findings R5, R6, R7, R9,
R17, R19 and V3 are answered by the plan's steps; these are the ones found while building it.

| # | Finding | Status |
|---|---|---|
| M-F1 | No drawn-resort run had any skier traffic: a new game starts with the mountain closed (TM-11 v2), so there is no season, no guests and no wear until the player opens it. PR B's corduroy stills logged mean wear 0.00 for this reason. `-simopen` (dev) opens it for a `-simto` run | In the build (dev only) |
| M-F2 | With the mountain open the game's traffic is light: the drawn resort's busiest run takes about 17 passes a cell a day, most runs 0–4, about 60–320 guests a day in all. At `MogulsPerKPasses` 128 no run passed 0.06 of a field by mid-March | Owner, option A: 6500 with the width share (M-F7), so a busy run left ungroomed is a full field after about 3 dry days and quiet runs stay smooth |
| M-F3 | The other traffic thresholds were set for more traffic too: at 17 passes a day, `PackedPasses` 200 takes about 12 days and `HardPasses` 800 longer still | Recorded for 0.0 (one guest as many skiers for all wear would be its own task) |
| M-F4 | The owner's note on M-F2: guests will in time avoid runs in bad shape (moguls) and seek other routes | Recorded for the guests' trail choice (0.0) |
| M-F5 | At 15:00 on a clear March day 11 of the drawn resort's 20 trails were closed and 253 arrivals were turned away | Recorded; not looked into |
| M-F7 | The owner: a run's width should count, "more space for same amount of skiers means less skiers per cell". Each lane took every skier's pass on all its cells, however wide; now a pass counts a 4 m track over the lane's width, at most 1 | In the build (SL14) |
| M-F6 | 4.50's night bloom: the twinkle could have overlapped it at twilight, so it now fades out by a quarter of the night weight (`WeatherView.GlintNightFade`). 4.50 measured that the bloom never touches the snow, so this is a safeguard | In the build |
| M-F8 | Gate run 3 (March 14, Easy Street a full field, mean 0.66–0.77 in view): under the 11:00 sun the field all but vanished close up (local brightness spread 0.7 of 255, m01) and from 150 m and 400 m; it read well at 15:00 (1.8 close; clear rounded bumps) and from 60 m (spread 7–21 where its own shade falls). A contrast-stretched still showed every mogul drawn: sunlit snow sits at 236–248, near white, so the slopes' light alone moves it only a few grey levels, and the troughs (7 % darker, 20 % less sky) were too faint to carry it | Troughs scraped harder: tint 0.86/0.89/0.95 (about 14 % darker, a little bluer), sky loss 0.35; re-shot in run 4 |
| M-F9 | The `-lookshots` gallery field (a mogul amount on a fixed slope) didn't draw in a `-simto` run: the three amount stills were one picture | Dropped from the gate; the amounts are covered by MogulReliefTests |
| M-F10 | Run 4's darker troughs moved the 11:00 close-up by about 2 grey levels (15 % of its pixels, mean 5 over three channels). A CPU check (`-simto` log) found Easy Street's ribbon holding (mean 0.91, spacing 4.8 m, amount 0.85), and a `-mogulsdebug` still showed the GPU drawing it right: about 0.7 m tall, staggered, troughs on about 20 % of the ground. So the field is there, and sunlit snow sits so near white that a 14 % change in its colour shows as about 2 grey levels: only shade (the low sun's own shadows, the view from a lift) carries the moguls | Owner question: lower the snow's exposure a little (R22 again; every detail on sunlit snow reads), or keep it and give the moguls' troughs their own shade on the sun |


## Round 6: mogul realism (adversarial review, 2026-11-26)

The owner (2026-11-26): "conduct an adversarial mogul realism review: make sure the moguls spacing and look is realistic and
mimics real life mogul field development", and "make sure the size (diameter and height) of the moguls make sense for any
given run. Remember that the shallower the slope of the run, the less likely moguls are, but we should validate this
relationship". Two reviewers worked apart: one on sources for real natural fields, one on the code against them. Their
claims were checked against the code, and the drawn resort was measured by pitch (`-simto 03-14 -simopen -groomnever
"Easy Street,Hidden Bowl"`, the new `by pitch` log line: the run's pitch at ±2 m on the edited ground).

### What real fields do (sources)

- Measured data is thin: nearly all of it is one study, Bahr, Pfeffer and Browning, [Physics Today
  2009](https://physicstoday.aip.org/quick-study/the-surprising-motion-of-ski-moguls) ([PBS
  summary](https://www.pbs.org/newshour/science/how-skiers-move-moguls-uphill)). On a black run at Winter Park the moguls
  were about 5.7 m apart down the fall line, about 200 in 100 m. They form at about 0.1 m after some hundreds of skiers,
  sit in a staggered checkerboard ("once a bump gets in line, it never gets out of line"), are scraped on the downhill face
  and built up on the uphill one, and creep uphill about 8 cm a day. Spacing grows with the skiers' speed (longer near the
  bottom of a run).
- Mature fields are "tens of centimetres" ([Physics
  World](https://physicsworld.com/a/gravity-defying-ski-moguls-and-snowmaking-in-warmish-weather/)), old big ones "several
  feet"; size runs from a basketball to a car with steepness. Built FIS courses are about 3.5 m apart on 26-28°, more regular
  than any natural field.
- Fields often cover one side or a gully of a run (where the traffic turns and the groomers leave it), not the full width.
- No measured cut-off grade exists. A braking model (snow moved per turn ∝ sinθ − 0.05 cosθ, skiers needed ∝ 1/a²) puts
  formation about 5× slower at 15 % than at 60 % and needing about 20× the skiers: in practice few moguls under about 20-25 %
  (11-14°), faint and wide where they do form.

The reviewer's estimate of a mature natural field by pitch (derived from the above; low to medium confidence):

| Pitch | Down the fall line | Across | Height (crest to trough) |
|---|---|---|---|
| 15 % | none or faint, 8-12 m | - | under 0.1 m |
| 25 % | 7-9 m | 4-6 m | 0.15-0.3 m |
| 35 % | 6-7 m | 3.5-5 m | 0.3-0.5 m |
| 45 % | 5-6.5 m | 3-4.5 m | 0.5-0.8 m |
| 60 % | 4.5-6 m | 3-4 m | 0.7-1.1 m |
| 80 % | 4-5 m | 2.5-3.5 m | 0.9-1.4 m |
| 100 % | 3.5-5 m, less regular | 2.5-3.5 m | 1-1.5 m |

### What the game does, by pitch

The rules: spacing 5 m at 30 % to 3.5 m from 80 % (`TrailSurface.MogulSpacing`); a full field 0.6 m tall at 30 % and below to
1 m from 80 % (`MogulLight.HeightMetres`, √ the amount); growth 0 under 30 %, 1× at 50 %, 1.5× from 80 % (SN-17 v3). Measured
on March 14 (moguls on = the share of that pitch's points with any; then the mean amount, drawn height and spacing there):

| Run | 20-30 % | 30-50 % | 50-80 % | 80 %+ |
|---|---|---|---|---|
| Easy Street (never groomed, 17 passes a day) | 11 %, 0.46, 0.38 m, 5.0 m | 85 %, 0.79, 0.59 m, 4.8 m | 93 %, 0.97, 0.86 m, 4.9 m | 100 %, 0.98, 0.99 m, 4.9 m |
| Hidden Bowl (never groomed) | 20 %, 0.05, 0.12 m | 87 %, 0.10, 0.21 m | 82 %, 0.23, 0.39 m | 85 %, 0.32, 0.50 m, 4.5 m |
| Big Meadow (ungroomed) | 25 %, 0.05, 0.13 m | 82 %, 0.05, 0.15 m | 95 %, 0.08, 0.24 m | 99 %, 0.09, 0.28 m |

So the likelier-on-steeper rule holds on every run with traffic (the share climbs from a quarter or less at 20-30 % to nearly
all at 80 %+), and the height follows the pitch. But moguls do grow under 30 %, and the spacing stays about 4.8 m whatever
the pitch.

### Findings

| # | Finding | Matters | Status |
|---|---|---|---|
| MR1 | **Gentle ground is drawn too big.** The pitch sets how fast a field grows, not how big it ends: any run over 30 % reaches a full field in time, drawn 0.6 m tall at 30 % (real 0.3-0.5 m at 35 %, 0.15-0.3 m at 25 %), and the height has a floor of 0.6 m for any pitch under 30 % (`MogulLight.HeightMetres`), so a flat pixel in a mogul cell (a bench, a runout) gets 0.6 m bumps. Easy Street's 20-30 % ground: 0.38 m | Major | Plan v9 |
| MR2 | **Three grades drive one field.** Growth reads the 8 m cell's natural fall-line grade (SN-17), spacing the trail centreline's drop over ±15 m, height each pixel's mesh normal. So moguls grow under 30 % where the 8 m cell is steeper (11-25 % of the 20-30 % ground on the busy runs above), a traverse or cat track cut across a steep face grows them at the face's rate (real traverses don't mogul: skiers don't turn there), and a graded bench bumps at the natural slope's rate | Major | Plan v9 |
| MR3 | **Spacing doesn't follow the pitch.** About 4.8 m on every pitch band of every run (the centreline drop smoothed over ±15 m and four passes); real: 7-9 m at 25 %, 4-5 m at 80 %. A 10 m pitch at 80 % inside a 30 % run reads 47 % | Major | Plan v9 |
| MR4 | **The tile repeats.** One 8 × 8 tile, the same on every trail at the same offset, repeats every 8 rows (28-40 m); the near look holds to about 600 m, so a view from a lift shows 10-30 copies. Jitter (0.15 place, ±20 % size, ±25 % height) is too small to hide it | Major | Plan v9 |
| MR5 | **A mature field is an egg crate.** Near-round domes on an almost perfect staggered grid. Real: staggered but irregular, bumps longer across the slope, the trough curling round each one's uphill side, diagonal and fall-line zipper troughs, merged pairs and gaps | Major | Plan v9 |
| MR6 | **A young field is a mature one scaled down** (√ the amount). Real: scattered low piles at turn points that line up into the staggered rows as they grow | Major | Plan v9 |
| MR7 | **Snow buries less than SN-17 says.** The fill runs each hour on the hour's snow, so it compounds: 12 in at 1 in an hour leaves 35 % of the field (the rule: buried), 6 in leaves 59 % (the rule: half). A trace never lowers a small amount (rounding) | Major (sim) | Plan v9 |
| MR8 | **Columns fan where the spacing changes**: across is offset ÷ spacing, not integrated, so where it goes from 5 to 3.5 m a column 15 m off the centre swings about 1.3 moguls | Minor | Plan v9 |
| MR9 | **Moguls grow evenly across the width.** Real fields follow the traffic: biggest in the pitch's fall line and below merges, often one side | Minor | Plan v9 (the guests' lanes) |
| MR10 | **Every trough is shaded alike.** Real scraping is on each mogul's downhill face; loose snow collects on the uphill face and the trough floor | Minor | Plan v9 |
| MR11 | **Fields never move.** Real ones creep uphill about 8 cm a day; here a field regrows in exactly the same places after every grooming | Minor | Recorded |
| MR12 | **Growth steps at the 8 m cells' edges** (one grade a cell) | Minor | Plan v9 (MR2) |

Already realistic (kept): growth from passes × pitch × softness × finish (soft 2×, hard ½, corduroy ¼); grooming clears the
field and the winch's limit keeps the rest; a wide run bumps slower; staggered rows; a steeper scraped downhill face;
spacing tightening and H:S on steep pitches within the real range; rows integrated down the trail, faded at junctions and
bends; a far tone that keeps the field's shade.

### The owner's findings while building plan v9 (2026-11-26)

| # | Finding | Status |
|---|---|---|
| O-MR1 | The tile's bump shape: "Not necessarily one or the other, I want a balance please", between tile A (bumps 0.62 S down, 1.3 times longer across: packed, no floor between) and tile B (0.5 S, round: bumps on a flat floor). | Built: 0.56 S down, 1.15 times longer across (`MogulRelief.Radius`, `Stretch`); distinct bumps with a little floor between. Picture: `test-results/mogul-tile-balance.png` |
| O-MR2 | At the gate (2026-11-27, gate run 5 stills): "I think this looks worse than the [last] pass imo. The ask was to make them more realistically sized. Moguls have a pattern to them based on skiers turns. This looks like a fractal pattern that is uneven and unnatural." | Built (O-MR3): plan v9's sizes, slope and growth kept; the loose tile replaced. Prototypes (a CPU renderer, `test-results/mogul-pattern-try4.png`): A plan v8's even rows of domes, B and C carved by skiers' turns (lanes 1.0 and 0.8 of the turn spacing) |
| O-MR3 | On the prototypes: "Somewhere between B and C. Also want a bit of variability to prevent it from being too perfect looking. Spacing and size of moguls should vary based on slope. B and C look solid, but they should be more rounded in shape like in A rather than pointy" | Built: each lane's skiers turn once a row, neighbours in opposite phase; a round dome (A's shape, radius 0.86 S, 1.12 × across) in each opening, every second row of each lane, staggered lane by lane; the lines carved lightly between; lanes 0.9 × the down spacing (between B and C). Variation: place 0.07, size 8 %, height 12 %, each line's phase and swing (the closest two windows differ by 0.05, plan v9's tile 0.21). Spacing down and the drawn height follow the pitch (plan v9); the lanes across now follow it too (the down spacing smoothed over ±20 m × 0.9), so the moguls stay round on every pitch. Picture: `test-results/mogul-pattern-round2.png` |
| O-MR4 | On the turns tile with its lines carved: "This is getting worse. The uneven is mogul to mogul, they should be different sizes, but relatively the same shape. Also the new in between b and c I requested is for size, not shape. My main concern with b and c was the shape." Then, after an adversarial review (realism R1-R7; speed and near/far P1-P12) and five CPU prototype batches: batch 1 "the deep troughs look strange, they look like buttes instead of soft pillows"; batch 2 real size; batch 3 option 3; batch 4 approved; batch 5 "These look kinda dark, but the no shade one looks good" | Built (plan v10): B/C's stagger at real size (the table is the nearest moguls' distance, a turn every 0.743 of it), A's round dome 1.1 : 1, soft saddles from the domes alone (18 % of the median crest in the game's tile), heights ±10 % + ±10 % in patches, widths ±6 %, nudges ±5 %, a gentle bend; lanes 0.9 × the rows, both smoothed over ±10 m (P5); no trough shade (MG15). Speed and near/far: near and far read only what they use (P4), far ratios to 0.42 (P1), the shade edge softening with distance (P3), the lanes' rates from the tile's own derivatives (P6), births checked toward the sun (P7), parallax within 15 m in 4-10 steps (P10), textures packed on the worker (P9). Pictures: `test-results/mogul-v10-batch1.png` ... `batch5.png` |

Built differently from plan v9 (for the owner's review at the gate):

- **No across flips (decision 4).** Mirroring every second repeat across makes a seam line down each repeat's edge,
  and a trail's tile is wider (16 × 0.65 S, 50-85 m) than most trails, so flips would rarely show anyway. The 16 × 16
  tile and each trail's own starting place stay.
- **The bake runs on a worker thread.** The bigger tile's arrays take about 0.7 s in the editor (heights 0.1 s,
  horizons 0.25 s, far table 0.3 s; about 0.8 s in the game). The moguls switch on at the first frame after it
  finishes; the main thread spends about 27 ms making the textures.
- **Births crowd toward the start (decision 5).** Gate run 1 spread births evenly to 0.7, so a field at 4 % (Hidden
  Bowl) drew nothing: births are now 0.6 × a hash squared, so 10 % of a field shows about a sixth of its moguls. Gate run
  3's close young field showed flat plates where a young mogul met a grown one (births blended by the heights' maximum,
  over a ramp of 0.08): births now blend by each bump's smooth footprint, over 0.15. Gate run 4 still showed hard-edged
  bright plates in half-grown fields: the floor between bumps, outside every footprint, fell back to the last birth and
  lost the shade cast on it. Each birth now reaches twice its bump's radius, fading smoothly to nothing, so every texel
  blends its neighbours' births (the largest step between texels 0.06, pinned under 0.08).

## Round 7: the moguls on the lift clip (plan v11, 2026-11-27)

The owner's findings on the lift clip (Easy Street, never groomed, March 14):

| # | Finding | Status |
|---|---|---|
| O-MR5 | "Looks great. Some findings: 1. The moguls end abruptly at the edges of a painted trail. We should clip every mogul that isn't able to fully fit so provide a more normal looking smoothing into surround terrain. 2. In the attached photo, there appears to be some rectangular artifacting going on. 3. In the video, the moguls appear to shift differently as the camera pans. I want to make sure moguls are integral to the snow map and not their own layer on top." With an adversarial review | Plan v11 (approved): MG17, MG18; the review's findings below |

The adversarial review (two fresh reviewers, rendering and the edges and snow map; each claim checked in the code):

| # | Finding | Status |
|---|---|---|
| R1 | **The snow cells cut the moguls** (Blocker): each pixel grew by its own 1-4 m fine cells' amount, which steps by the 8 wear lanes, the trail's segments and grooming, so cell lines ran through moguls (O-MR5 2); unowned cells added 0, so a field's edge ramped down on a cell staircase | Fixed: each mogul reads the amount at its centre, the owned cells' own; the amount smoothed for the screen by a 5 × 5 tent over owned cells (`FineSnowAtlas.SmoothMoguls`) |
| R2 | **The edge was a per-pixel ramp on a 1 m staircase** (Blocker): the hold × clearance ÷ 2 m sliced through moguls 4-6 m wide (O-MR5 1) | Fixed: MG17, the edge distance a lattice number (`TrailSurface.Chunk.Edge`), read at each mogul's centre (`TrailEdgeHoldAt`) |
| R3 | **Zeros just past the paint** (Blocker): the lattice's rows, lanes, spacing and seed were 0 outside the footprint, so the last cell's blend dragged rows to 0 and the tile's derivatives blew up in 1 m squares along the edge | Fixed: the ribbon's numbers run past the paint (no hold, no edge); TS7 |
| R4 | **The tile's start jumped at half-cells** (Major): the seed was the nearest point's | Fixed: the corner the ribbon holds most at |
| R5 | **Height and frame followed the mesh's level of detail** (Major): from the terrain mesh's normal | Fixed: the heightmap's slope and the ribbon's smoothed pitch (`Chunk.Pitch`) |
| R6 | **The shine ignored the moguls** (Major): the sheen glided over them | Fixed: the snow's mirror normal takes their slopes |
| R7 | **No parallax past 15 m, a sliding band at 10-15 m** (Major) | Fixed: parallax by its shift on screen (0.5-1.5 px); `-noparallaxfar` keeps the old for an A/B |
| R8 | **The clip's own compression**: JPEG 85, then H.264 | Fixed: `-moviepng` frames, lossless stills of key frames |
| R9 | Minor: the pitch's flip guard, the far tone ignoring the edge, an unsent lattice page reading as zeros, the extra reads, no tests across a cell, an edge or a seed change | Far tone takes the fit; tests TS7, `EachTexelKnowsItsMogulsCentre`, `AMogulIsKeptWholeOnlyWhereItFits` |

Found while building plan v11:

- **Judging the edge from the pixel's own cell disagreed by metres.** Extrapolating the edge distance from the pixel's
  1 m lattice cell to its mogul's centre (no extra reads, as planned) made one mogul's pixels disagree by up to 2.5 m: the
  raster's steps. The shader now reads the edge distance and the hold at the centre (4 more reads).
- **The births' weights missed the centre by half a spacing.** The step to each mogul's centre, blended by the births'
  wide weights, missed by 0.2 S at the crests and 0.45 S on the dome; a soft minimum of the footprints (exp(−12 q))
  misses by 0.005 S.
- **The edge distance comes from the 1 m raster** (`TrailFootprint.PointClearance`, smoothed 3 × 3): short of the true
  edge by 0.26 m on average on a straight trail and 0.40 m on a diagonal, at most about 1 m, so a mogul is dropped a
  little early, never cut.

Measured at the gate (M0 before, M6 after; the lift clip from PNG frames, 1920 × 1080, High):

| What | Before (v10) | After (v11) | After, no parallax at a lift's height |
|---|---|---|---|
| The mogul field's blocks moving against their neighbours a frame, median | 0.37 px | 0.27 px | 0.27 px |
| The same, worst tenth | 1.99 px | 1.06 px | 1.19 px |
| Debug view 1 at 6.6 s (growth) | blotches by fine cell and lane, the edge a staircase | one value a mogul, edge moguls dropped whole | – |

The plan's target was under 1 px; 1.06 px is close, not under it. Pictures: `test-results/v11-gate/cmp-66.png`,
`cmp-dbg1.png`, `cmp-edge-20.png`, `cmp-z04.png`.

| # | Speed (M6, measure lane, 2026-11-27) | Status |
|---|---|---|
| SP5 | **The mogul views against v10b** (frame p95, 15 / 60 / 100 / 400 m): 5.15 → 5.41, 6.44 → 6.32, 8.14 → 8.34, 6.68 → 6.70 ms, so +0.26, −0.12, +0.20, +0.02, inside the +0.3 ms target | Met |
| SP6 | **Parallax at a lift's height** (v11 against `-noparallaxfar`, frame p95): +0.09, +0.09, +0.09, −0.10 ms, about 0.1 ms | Recorded: the owner's call |
| SP7 | **Demo 41 against main #209**, 2 runs interleaved: frame p95 8.34 → 8.85 and 8.37 → 8.84 ms (+0.47-0.51), the same as SP2's +0.48; per view +0.40-0.85 ms. Not the global SNOW_MOGULS: it never switched on in these runs. The "main" build was main before #209, so this is #209's own cost (Round 8, W1) | Explained (W1) |

## Round 8: is the mogul design too heavy? (adversarial review, 2026-11-28)

The owner: "I think we are probably being waaaay too heavy about this. Can we not just grab slope about the centerline
rather than complex derivatives? Make sure we aren't being waay to harsh on our budgets just to have moguls in game."
A fresh reviewer read the code; each claim below was then checked against the code and the M6 logs. Recorded only.

| # | Finding | Checked | Status |
|---|---|---|---|
| W1 | **The +0.5 ms on every view is not the moguls': it is the snow look PR #209's, already merged.** In both M6 benchmark runs of the branch `[Moguls] terrain code on` never appears (SNOW_MOGULS stayed off), yet every view was 0.5 ms over "main". The "main" build (`Builds/Main209`) was not main at #209: its `version.txt` is `0.3.4+dev.51.334910d`, the #207 merge, built 2026-11-26 as #209's own "before" build (`bench408e.sh`) and reused under the wrong name for plan v10 L4 and plan v11 M6. Against that same build, demo 41: #209's branch (c8537993, 2026-11-26) frame p95 8.37 → 8.87 and 8.38 → 8.91 ms, GPU p50 5.07 → 5.66 and 5.68; the mogul branch (2026-11-27) 8.34 → 8.85 and 8.37 → 8.84 ms, GPU p50 5.00 → 5.59. So the mogul branch over #209 is about 0 ms on a view with no moguls (within 0.05 ms, on different days), as SP4's compiled code said. SP1's 0.7 ms was this 0.5 and about 0.2 of idle mogul code; SP2's and SP7's 0.48-0.51 are #209's | Logs, `version.txt`, `test-results/bench408b/ab` | Explained (plan v12): confirmed in one session against a true main at the gate |
| W2 | **The branch uses about 235 MB more memory** (total memory max 2,270 → 2,509 and 2,269 → 2,500 MB, demo 41, against the build before #209; #209 itself read 55 MB under it two days earlier, and the same build read 60 MB apart between the days). By arithmetic about 160 MB is the lattice: the drawn resort's 20 trails reach 928 blocks, 3,801,088 points, 1.17 km² of them trail; each point gained 26 bytes on the CPU (`TrailSurface.Chunk`: Rows, Spacing, Valid, MogulAcross, Edge, Pitch, Seed, 99 MB) and 16 on the GPU (the 28-byte point, 928 pages of 4,225, 63 MB) | Benchmark JSON, the `[Built]` line | Plan v12 N1: the ribbon in its own table at 2 m, about 32 MB |
| W3 | **The ribbon's directions come from screen derivatives per pixel** (`MountainTerrain.shader` 731-745: six derivative pairs, two 2 × 2 inverses). They feed the tile's frame, the rates, the step to a mogul's centre, its slopes, the parallax's direction and the sun's angle in the tile. Derivatives can't sit inside a branch, so every terrain pixel pays them while the code is on, and they were the source of R3, R4 and R9's guards. The pitch already comes from the lattice (plan v11). The directions and rates could too (the owner's idea): one more uint or two a point, set when the trail is painted; all the mogul work then sits inside the on-trail branch. It saves little time by itself (about 20 operations) but removes code and a class of edge bugs. At a junction the four corners can be two trails', as the seed already has to handle | Code | Recorded |
| W4 | **Each near pixel makes 8 more loads to find its mogul's amount and edge** (`TrailEdgeHoldAt`, `FineMogulsAt`), after the tile's own read. A small table a trail, one entry a mogul, filled on the CPU when the snow changes, would be one read | Code | Recorded |
| W5 | **Parallax is up to 11 reads a pixel** (4-10 steps and one), 0.1 ms measured (SP6). The owner hasn't yet judged it on against off | Code, SP6 | Recorded: the owner's call |
| W6 | **The mogul's own shade takes 3 reads** (two horizon textures and the caster's birth) for a look the owner approved without trough shade | Code | Recorded |
| W7 | **`HeightGradient` (4 heightmap reads) is called in four places** (763, 820, 960, 1130); a mogul pixel can run it more than once | Code | Recorded |
| W8 | **Size outside the shader:** the branch changes 30 files by 2,054 lines and adds 1,140 lines in four new files (`MogulRelief` 470, `MogulReliefTests` 426, `Moguls.hlsl` 141, `MogulLight` 103, the shader's C# twins for the tests) | `git diff --stat` | Recorded |
| W9 | **The trail look takes 75 % longer to build** (the `[Built]` line, the drawn resort's 20 trails, both runs each: fields 1,388 and 1,403 → 2,437 and 2,407 ms, pack and send 116 and 120 → 259 and 264 ms; the whole build 1.93 → 3.09 s). At load, and for the blocks an edit reaches. The ribbon's two sweeps run over every 1 m point of a block and allocate eight arrays a trail a block | `test-results/v11-measure/*.log` | Plan v12 N1: the sweep at 2 m into reused buffers |

Not too heavy (checked): the frame takes 8.85 ms of the 20 ms budget; where moguls fill the view they cost 0.25-0.5 ms
(SP3, SP5); past a few pixels a mogul the far path is one read; the simulation keeps one amount a fine cell; the 16-mogul
tile is one cheap texture.

## Round 9: the lighter moguls (plan v12 N7, 2026-11-28)

Demo 41, High, 1920 x 1080, RTX 3060 Ti, one session, main and new interleaved: true main d11c00ca (`0.3.4+dev.56.d11c00c`,
clean) against the plan v12 build, two runs each; then the new build with `-mogulcode on` twice; then the four mogul views
v11 against v12. Pictures from one render run (lift clip, debug view 1, seven stills, new against v11). Recorded only.

| # | Finding | Measured | Status |
|---|---|---|---|
| R9-1 | **Moguls cost a view with none nothing.** Total frame p95 8.85 → 8.86 and 8.88 → 8.84 ms, GPU p95 8.81 → 8.81 and 8.84 → 8.80 ms; every view within 0.05 ms (main against main differs by up to 0.10 ms). W1 is confirmed: main is 8.85 ms itself | Demo 41 | Met (target 0.1 ms) |
| R9-2 | **Once any trail has moguls, every view pays about 0.25 ms** (`-mogulcode on`: total p95 +0.25 and +0.25 ms, views +0.04 to +0.34 ms). Over the 0.15 ms target, so the owner's decision 3 (drop the per-tile switch) does not hold as written | Demo 41 | Missed; the owner accepted it for now (2026-11-28), no per-tile switch |
| R9-3 | **The mogul views are a little faster than v11** (p95 at 15 / 60 / 100 / 400 m: 5.42 → 5.37, 6.35 → 6.30, 8.33 → 8.26, 6.89 → 6.71 ms) | Mogul views | Met |
| R9-4 | **Memory is back to main's** (total memory max 2,336 → 2,375 and 2,328 → 2,318 MB; v11 → v12 on the mogul views 2,480 → 2,362 MB). The `[Built]` line: 143 MB the trails' points (main's), 36 MB the mogul ribbon | Demo 41, `[Built]` | Met (W2) |
| R9-5 | **Building the trail look takes 32 % longer than main's** (trail look 1,547 and 1,580 → 2,050 and 2,064 ms; fields 1,415 and 1,444 → 1,916 and 1,933 ms; v11 was 2,704 ms, +72 %) | `[Built]` | Close (target +25 %, W9) |
| R9-6 | **The moguls stay where they were**: the seven stills new against v11 match on the snow (junction, both trail ends, the tightest bend, the edge, 60 m, 100 m); the differences are trees swaying between runs | Stills, clip | Met |
| R9-7 | **Motion is unchanged**: median relative drift 0.25 px (v11 0.27), p90 1.11 px (v11 1.06), 142 blocks | Clip frames | Met |
| R9-8 | **The dotted line at the junction is gone**: v11 drew a row of dots beside the crossing (seen in the old "before" crops); v12 draws none. It was a mogul blended across two trails, which the ribbon's breaks now stop | Junction still | Fixed |
| R9-9 | **The stills came out at 8:30, not 11:00**: flat light, moguls faint; fine for new against old, weak as review pictures | Stills | Recorded |

## Speed (plan v10 L4, 2026-11-27)

Measured in the release game, 1920 × 1080, High (measure lane): demo 41's drawn-resort benchmark against "main #209"
(in truth main before #209, 334910d5: Round 8, W1, so SP1's and SP2's every-view costs include #209's 0.5 ms and SP4's
last sentence is wrong), 2 runs each interleaved, and the mogul views over Easy Street (never groomed, March 14; 15, 100 and 400 m).

| # | Finding | Status |
|---|---|---|
| SP1 | **The branch cost every view about 0.7 ms** (frame p95 8.36 → 9.04 ms, GPU p95 +0.65 ms; +0.5-1.0 ms per view, views with no trails too); main against itself 0.01 ms. Moguls on against off on the same views cost nothing (0.05 ms): the terrain's mogul code costs every pixel compiled in, drawn or not | Fixed in part: SNOW_MOGULS (FineSnowAtlas: on while any fine slot holds moguls) |
| SP2 | **With SNOW_MOGULS, still +0.48 ms** (frame p95 8.36 → 8.84, GPU p95 +0.44-0.48; per view +0.4-0.9, e.g. corbet's GPU 5.66 → 6.61 with no trail in view). Not the mogul block, and the branch's only shader change is MountainTerrain.shader; whether the benchmark's resort switches SNOW_MOGULS on isn't logged. Under the 20 ms budget | Recorded: 0.0's profiling item (with C1's +0.5 ms); the owner's call at review |
| SP3 | **Where moguls are drawn, their code costs about 0.25 ms** (GPU p95, the code on against `-nomogulcode`: 15 m 4.72 → 5.04, 100 m 7.81 → 8.08, 400 m 6.62 → 6.70). SNOW_MOGULS is global, so once any trail has moguls every terrain pixel pays it; a per-tile or masked branch could keep it to the mogul tiles | Recorded |
| SP4 | **The keyword-off variant is main's** (0.0's checks, compiled D3D11 forward fragment, shell + cascade + soft shadows + sparkle): 3,911 instructions against main's 3,902, 25 temps against 24, the same 101 samples, 58 loads, 23 resources, 11 samplers; on, 4,287 instructions, 26 temps, 109 samples, 28 resources, 13 samplers. So SP2's +0.48 ms is most likely the keyword on in the benchmark (the drawn resort's 20 runs, no groomers: skiers grow moguls during the lap), the whole screen paying SP3's cost. A per-tile switch (a third terrain material, the shell with SNOW_MOGULS, only on tiles over slots with moguls) would keep it to the mogul tiles. `[Moguls] terrain code on/off` now logs each switch | Recorded: per-tile switch is the owner's call |

## Round 11: tree wells (PR C-b, 2026-11-30)

Stills on the render lane, the drawn resort at 1 pm (bluebird), wells on against `-treewells off` in one build: gates 1-8 in
`test-results/cb-gate*`. Decisions TW1-TW5.

| # | Finding | Status |
|---|---|---|
| W1 | Gate 1: no wells to see. The debug showed the map right, but at a lift's height the shell's vertices stand metres apart, too coarse for a 1-4 m bowl | Fixed: the walls' slope per pixel (TW3) |
| W2 | Gates 3-5: still faint. Mid-March snow under these trees is 25-50 cm, so the wells were 15-30 cm; the slope was also taken from the already lowered snow | Owner 2026-11-30 ("Looks good to me" to a bolder tycoon look plus a deep-snow view): at least 40 cm and a cool shade (TW2, TW3); the slope from the snow before the well |
| W3 | Gate 6: the first shade (0.70, 0.76, 0.88) darkened bright snow only about 10 % after tone mapping | Fixed: (0.50, 0.58, 0.78) (gate 7) |
| W4 | Gate 7: in shallow March snow under aspens the 40 cm minimum dug to the earth: black pits | Fixed: the floor keeps 10 cm (TW2) |
| W6 | A3-2 (krummholz above 6 ft of snow): a well round it would dig it out further | Krummholz takes no well (TW1). Its burial itself (trees stand on the earth, the shell covers their base) is A3-2's own check, not C-b |
| W5 | Deep snow for review: February 20 has about 1.5 m and more on the drawn resort, mid-March much less (the gate 6 debug scout) | Demo 176 shows February 20 |
| W7 | **Garbage:** the Development benchmark (demo 41 High) caught 40 B on every well re-splat (`ComputeShader.SetInts`' params array), 71 KB in 1,781 of 23,813 frames; main 3b7ba9de 0 B | Fixed: a cached array; 0 B with the wells on and off |
| W8 | The owner's demo 176 | Approved 2026-11-30: "Looks good, speed test please" |
| W9 | **Speed:** demo 41 High, 1920 × 1080, RTX 3060 Ti. Development game: main 3b7ba9de 8.36 ms frame p95, the branch 8.55 ms with the wells on and 8.40 ms with `-treewells off`, so about +0.15-0.19 ms (GPU p95 +0.13-0.15 ms). The release game, four interleaved runs on against off: +0.24 and +0.18 ms. The February 20 tree views (`-lookbench`, 600 frames each): +0.2 to +0.4 ms p95. Zero garbage, every run inside the 20 ms budget. About the 0.15 ms target | Measured 2026-11-30 |

## Round 10: snow edges and deep snow smoothing (PR C-a, 2026-11-29)

Stills on the render lane, the drawn resort at 1 pm (bluebird), edges on against `-snowedges off` in one build: gates 1-7 in
`test-results/ca-gate*`, the owner's pairs from gate 7 (`test-results/ca-gate7/p_*.png`). Decisions SE1-SE8.

| # | Finding | Status |
|---|---|---|
| C1 | Gate 1: thin spring snow spread in blocks once the ground's cover took the drawn lift's | Fixed: the cover is only ever lowered (SE4) |
| C2 | Gate 3: a bare ring round a top terminal's kept-off disc | Fixed: the edge holds only where the lift is the snow's own (SE4) |
| C3 | Gate 4: speckled dots along the clip, the lift's slope taken from screen derivatives | Fixed: the vertex stage's slope, interpolated |
| C4 | Gate 5, the owner: "the images don't really show any difference": spring snow under 5 cm is painted on the ground and the deep edge never touched it | Fixed: thin snow is a layer (SE3) |
| C5 | Gate 6: straight lines and steps along the trails' sides in April (the trails kept the painted dusting beside the new layer) | Fixed: thin snow is a layer on the trails too (SE3, gate 7) |
| C6 | Gate 6: blocky white rectangles and rows of white dots on the trails in spring, the same with the edges off (fine-cell trail snow, whale remnants) | Recorded: before C-a, not part of it |
| C7 | From far off the April patches read speckled (gate 7, a run at 180 m) | Recorded: asked the owner whether to soften them with distance; no answer, kept as is |
| C8 | The owner's demo 173 | Approved 2026-11-29: "Looks good, commit" |
| C9 | **Speed:** demo 41 High, 1920 × 1080, RTX 3060 Ti, edges on against `-snowedges off` in one build (33a9b383), four interleaved pairs: frame p95 +0.01, +0.59, +0.52, +0.44 ms (the first pair's off run slow); about +0.5 ms, every view +0.2 to +1.2 ms (cliffs most); GPU p95 +0.4-0.55 ms; zero garbage; every run passes the 20 ms budget. Over the 0.15 ms target, like the shelved tracks | Accepted by the owner 2026-11-30 ("Accept, open PR"); slimming (no smoothing taps in the shadow passes or thin snow, no edge detail far off) left as an option |
