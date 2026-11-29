# Base art style: grounded realism from a tycoon camera, bold tycoon colour

**Audience:** the project owner and coding agents. **Status:**
- agreed 2026-11-27 (decisions AS1–AS7 in [phase0-decisions.md](phase0-decisions.md#base-art-style-decided-2026-11-27));
- round 2 decided 2026-11-28: the tycoon level T3, with AS1, AS3 and AS5 at v2 and the new AS8 and AS9 (§5);
- round 3 decided 2026-11-28: T3 on every 4.50 building and every lift, infrastructure in scheme A (AS10–AS13, §6).

It replaces 0.5's A5 ("model-railway / Parkitect diorama, not photoreal"); the rest of
[0.5](phase0-0.5-art-direction.md) stands, including A1's diorama edge. The patrol hut (task 4.50) is the pilot. The
owner's reference board (photos of real huts) and the level overlays are kept outside the repo.

## 1. Why

The owner called the patrol hut's close-up "a little kitschy" and asked for a look that is "realistic while also being
fit for a tycoon game". The hut's shape came from real huts; its surface didn't:
- every material was one flat, clean colour;
- the trim was bright white;
- the props were cozy décor (curtains, mugs, flag-coloured skis);
- it was reviewed in a flat preview render.

Real summit huts are faded, dirty at the base, snow-loaded and full of work gear. The owner's earlier approvals had
already leaned this way: photo ground textures, lights judged for realism, cliffs with real volume.

The weathered round-1 pilot then looked "better", but the owner wanted it to "pop a bit more": it was "missing the
tycoon friendliness". §5 is that second round.

## 2. The rules

| # | Rule | In practice |
|---|---|---|
| AS1 v2 | **Real materials, kept up** | Wood, paint, metal and concrete read as the real material: lap boards, grain, board-to-board tone, ribbed metal. They are kept up, not weathered: no baked grime or fade on the colours (T3, §5). Nothing is a wreck. Ageing over the seasons is a later idea. Round 1 had stain fading on the sunny side, grime and drips at the base and worn paint; that bake is kept in the tools at strength 0 |
| AS2 | **Read from the tycoon camera** | Under 20 m: boards, props and the snow on rails (the close level). From 20 to 120 m: colour blocks, the roof, doors, windows and signs. Beyond 120 m: the silhouette and the roof colour, and each building kind keeps a roof you can tell apart. Clutter never pokes out of the silhouette; nothing flickers or sparkles from afar |
| AS3 v2 | **Warm, clear colour; function colour strongest** | Natural materials are warm and clearly coloured, not grey: chestnut walls, honey wood, a strong roof colour. Patrol red and the cross, safety orange (bamboo, fencing), trail signs, lift paint and the open and closed lights stay the strongest colours. Trim is a bright white, broad enough to read (T3). Replaces "90% muted" and "a weathered off-white" |
| AS4 | **Gear, not décor** | Props are what the building is used for: bamboo and closure poles, rescue toboggans, signs, fencing, later vehicles. No curtains, mugs or decorative flags; colourful gear (the ski rack) is mostly dark, never flag colours |
| AS5 v2 | **Weather sits on everything, pillowy** | Snow sits as full, rounded caps on roofs, rails, sills, treads and tables, with a soft edge and a lip at the eave; metal roofs hold less and shed it. It follows the simulation's snow |
| AS6 | **Light does the mood** | 0.5 §4 stands: the real sun, calm effects, bloom only where earned |
| AS7 | **Judged in a real render** | Workbench previews judge shape only. A style is judged in Cycles with the game's own textures and grade (AS9), beside real photos, and finally in game |
| AS8 | **Tycoon shape: a touch bolder than real** | Real proportions pushed for the camera: eaves about 1.8× deeper, a steeper roof (8:12 on the hut), fascia 1.3×, casings and corner boards 1.5×, rail caps 1.4×, a white ridge cap on the roof, signs 1.5× where the wall allows, and a 4 cm light-catching bevel on every edge |
| AS9 | **Reviewed in the game's grade** | Review stills carry the game's Bluebird look (`Presentation/LookStyle.cs`), so a review shows what the player sees |

## 3. How assets meet it

- **Colour:** start from measured colour. Sample real photos of the thing for lightness and hue, then lift the
  saturation and warmth to AS3 v2's level and set the brightness in Cycles under the game's grade. Shade and camera
  white balance skew a photo's hue, so hue is not taken from photos alone.
- **Tone within a material:** the detail atlas's brightness channel carries board-to-board tone and grain. A building
  detail atlas (`bldg_trim.png`, same layout and slots as `lift_trim.png`) holds the building versions, so the lifts'
  atlas never changes for a building.
- **Wear:** baked per corner, next to the AO, from the model itself:
  - grime from the height above grade and the occlusion;
  - fade from how much the face sees the sky.

  The strength is set per asset (`look.grimeK`, `look.fadeK`); at T3 both are 0. Wear is off unless an asset turns it
  on, so assets made before it don't change.
- **Edges and snow:** `look.bevelMm` sets the light-catching bevel and `look.snowCap` sets how full the snow caps are
  (T3: 40 mm, 1.0). The snow edge is broken by a world-space noise rather than drawn as a straight line.
- **Shape:** AS8's factors are applied in the asset's JSON (eave, rake, pitch, fascia, casing, rail cap, sign sizes,
  ridge cap). A sign grows only as far as it clears the windows' casings.
- **Props:** each building lists its working gear in its JSON, and every prop is placed by a rule there.
- **Distance:** decide which level carries each detail. Detail that can't survive 20 m goes in the close level only.

## 4. Rollout

1. **Pilot:** the patrol hut, in Blender and Cycles first. It is done: T3 was picked on 2026-11-28.
2. **The other families:** the 4.50 buildings and the lifts are done in the tools (round 3, §6). Skiers, trees and
   terrain are still to audit against these rules; 0.0 schedules them, and each change needs the owner's OK.
3. **Unity carry-over, through 0.0:**
   - the structure shader reads the wear channels (off for lifts until audited);
   - the building importer binds `bldg_trim.png`;
   - the soft, full snow cap;
   - the edge highlight (AS8's bevel);
   - the review grade matches the game's look (AS9 is the other way round, so this needs nothing);
   - **done 2026-11-29 (demo 165, owner approved):** re-importing the round-3 buildings (their meshes and colours
     changed) and the chairs (AS13: the Sessellift and Chairworks chairs, their doubles and triples and the D4's; the
     other lift exports did not change), plus the booster and the ski patrol hut for 4.32's placement. Only
     `lift_trim.png`'s tile 14 changed; `lift_palette.png` is byte-identical;
   - **done 2026-11-29:** measuring the chairs' new budget (AS13: LOD0 2,200 and LOD1 350 triangles) before and after,
     on the drawn resort and the 40-lift bench (demo 41's path is the bare mountain). Frame p95 at 1080p: drawn resort
     High 9.45 → 9.49 ms, Medium 6.61 → 6.65 ms, 40 lifts High 9.28 → 8.71 ms (noise); 0 B garbage;
   - level pads under placed buildings (the owner, 2026-11-29: they stand on the highest ground today): task 4.32;
   - real chamfered edges on the lifts' LOD0 if the edge highlight alone falls short (the owner allows extra LOD0
     triangles where they make a model look nicer);
   - the building card's colour chooser (AS11) and player-set tower colours (AS12);
   - benchmarked with demo 41.

## 5. Round 2: three tycoon levels (2026-11-27 to 11-28)

The owner asked for three versions of the hut at rising tycoon levels, with the revised pilot as the base:

| | T1 Grounded | T2 Friendly | **T3 Bold tycoon (picked)** |
| --- | --- | --- | --- |
| **Walls / roof** | #5A4436 / #A23A30 | #6B4A35 / #B8382B | **#7A4E30 / #C8342A, white ridge cap** |
| **Trim / fascia** | #E6E2D8 / #3F302A | #F0EDE6 / #4A3426 | **#F6F4EE / #553826** |
| **Deck / posts** | #9A9288 / #766C62 | #A89A86 / #84786A | **#B39572 / #8E7457** |
| **Wear (grime, fade)** | 0.375, 0.2 | 0.19, 0.09 | **0, 0** |
| **Bevel, snow cap** | 15 mm, 0 | 25 mm, 0.5 | **40 mm, 1.0** |
| **Shape** | as built | eaves 1.5×, signs 1.25× | **eaves 1.8×, pitch 8:12, fascia 1.3×, casings 1.5×, rail cap 1.4×, signs 1.5×** |

- All three were reviewed in Cycles under the Bluebird grade (AS9), by day, from the high camera, on the deck, and in
  snow.
- A fourth study, T4, put T3's colours on T1's build. It was reviewed beside T1 and T3, which is how the owner picked
  T3's build as well as its colours.
- **Midwinter:** the review also showed 60 cm of snow on the roof with cornices. That deep roof load exists only in the
  review renders (`review.deepSnow`, the `deep_snow` mode). The game's roof snow is colour only, so a deep load would be
  its own feature later.
- From the high camera, deep snow turns every roof white, so the roof colour no longer tells buildings apart. In deep
  winter the walls, signs and emblems have to carry that (AS2).

## 6. Round 3: T3 on every building and lift (2026-11-28)

The owner asked for T3 on everything made in task 4.50 and on the lifts before the PR, with good stills of each and
heavy snow on the roofs. Infrastructure (the pump house, booster and garage) was to share one metal roof colour, "maybe
a green metal", chosen from several tycoon-friendly options.

**Infrastructure colour (AS10):** five schemes on the pump house, each with white trim:

| | Walls | Roof | Doors |
| --- | --- | --- | --- |
| **A (picked)** | **#E2D5B4 warm cream** | **#2E6A46 forest green metal** | **#2B4F3A dark green** |
| B | warm tan | deep blue metal | |
| C | barn red | charcoal | |
| D | chestnut (the patrol hut's wood tone) | green metal | |
| E (also liked) | #B7C6D0 pale grey-blue | #C8342A bright red | |

E's red roof is close to the patrol hut's, which is one reason A is the default. The owner also wants players to pick
the colours (AS11).

**What T3 changed on each family:**

| Family | Colour | Shape | Snow |
| --- | --- | --- | --- |
| **Pump house, booster, garage** | scheme A | eave and rake 1.8× (`roof.overhang`, `roof.rake`), roof 1.3× thicker, ridge cap 1.3×, corner trim 1.5×, door and window frames 1.5× (`trimScale`) | full caps; deep-snow stills |
| **Lift huts** (large, small, mini) | the lift's livery bands and light grey panels stay; scheme A's green roof | canopy 1.5×, parapet 1.5× wide and 1.3× deep, frames 1.5×. The fascia stays as built: at 1.3× it ran into the windows | full caps; deep-snow stills |
| **Unload ramps, stop gates, pedestal** | honey deck #B39572, darker posts #8E7457 (the patrol hut's wood) | rail cap and mid rail 1.4×, lip 1.4×, posts 1.2×; every clearance check still passes | caps on rails and deck edges |
| **Lifts** (every family) | **L1:** the fixed colours as they were; the livery stays the player's | no size changes: rope, grip and clearance fits depend on them. The chairs are the exception (AS13, below) | full caps; deep-snow stills on request |

- **Lifts, L1 (owner's pick):** three options were shown on the Sessellift FGQ-4: L1 (today's fixed colours with T3's
  edges, snow and grade), L2 (light steel, navy seats) and L3 (green steel matched to the buildings). L1 keeps the
  lifts as they are in the game; T3 comes from the edges, the snow caps and the grade. `tools/assets/lifts/look_t3.json`
  holds it and `build_lifts.py` renders with it unless `--look plain`; `--deep on` adds the midwinter stills. The lift
  exports are unchanged.
- **Chairs (AS13):** the owner asked for both chair designs in the same style, then for "rounder chunkier cushions"
  with more triangles allowed on the whole chair. Studies went from thicker flat pads (C1), through bolder frames (C2)
  and a rounded cushion per rider in black or navy (C3), to the pick: **one rounded black pad across the seat and one
  across the back**, the back pad thicker and 110 mm taller ("beef up the back rest"). The pads sit on a thin steel pan;
  the frame tubes are 1.25× (75, 65 and 34 mm from 60, 52 and 27); the tubes and bends are rounder up close.
  - The seat's top stays on the drawn seat line, so the seat height the ramps and riders use is unchanged, and every
    fit and clearance check passes.
  - `liftkit/cushion.py` builds the pads from a `cushions` block in `sessellift_fgq4.json` (chair) and
    `chairworks_chair.json`; without that block a chair builds as before. The doubles and triples and the D4's chair
    take it from their quad. The D6 chair has its own body and keeps the old tubes (`sessellift_d6.json` chair.tubes),
    so its export is unchanged.
  - The chair budget rises from 1,600 to 2,200 triangles at LOD0 and from 250 to 350 at LOD1 (the Sessellift chair
    is 1,566 and 330, the Chairworks detachable 2,096 and 328); LOD2 and LOD3 are unchanged. Only chairs near the
    camera use LOD0, but chairs are the most numerous lift part, so the carry-over measures it (§4).
- **Heavy snow on any model:** `liftkit/deep_snow.py` lays the review-only midwinter blanket on whatever a model marks
  as holding snow (its snow-capacity faces), on gable roofs, flat hut roofs, terminal hoods, decks and rails, over flat
  ground or a hill. It closes the small holes roof fixtures leave. Curved glass (the carpet's galleries) holds none.
- **In the game (2026-11-29):** the buildings' new meshes and colours and the new chairs are imported (§4, demo 165);
  the shader items of the carry-over are still to do.
