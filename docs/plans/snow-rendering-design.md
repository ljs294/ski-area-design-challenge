# Snow rendering: depth, piles, grooming and conditions

**Audience:** the project owner and coding agents. **Status:** direction endorsed by the owner, 2026-10-02, with the decisions in §8. Nothing here is built yet beyond what §1 lists. **Date:** 2026-10-02. **Applies to:** snowmaking and grooming (Phase 3) and the snow simulation (Phase 4, [0.6](phase0-0.6-milestones.md)). It builds on task 10's seams ([0.3 §4.6](phase0-0.3-technical-architecture.md)) and task 12b's snowpack.

**In one line:** snow becomes a real layer of the world. Its depth lifts the surface you see and stand on, and snow guns pile whales that groomers push out into runs. **The snow conditions map** (the data behind the Snow conditions info layer, reserved since task 12b) says what kind of snow is where. It drives the snow's look, gives every trail a conditions rating, and guests use that rating to choose where to ski (owner, 2026-10-02).

## 1. Where we are

| Piece | Today | Where |
|---|---|---|
| Snow cover | A splat weight per texel; the shader lays snow over the land share and thin snow lets the ground show | `SplatTexels`, `MountainTerrain.shader` |
| Snow depth | `SnowDepthField`: metres per 8 m cell over the ring, filled at open by the natural snowpack (elevation, sun, wind, canopy, shedding) | `Domain/Snow`, task 12b |
| Upload | Dirty rows into an RFloat texture, once a frame at most | `SurfaceStates.Sync` |
| What depth does | Coverage only: from 0 to 15 cm the ground shows through. **Snow has no thickness**: the surface is the bare-earth lidar | |
| Info layers | Snow depth (live), Snow conditions (reserved) | `MapLayers`, `InfoLayers.hlsl` |
| Snow on things | Trees, lift structures and cliff ledges have a 0–1 snow load | Tree and lift shaders |

The lidar was flown without snow, so a 2 m mid-winter snowpack, a 6 m whale and a groomed run all sit on ground that renders as if they weren't there. Everything below fixes that without a new terrain system.

## 2. Goals

1. **Snow has thickness.** What you see, what the camera and skiers stand on, and where lift towers meet the ground all include the snow.
2. **Snowmaking shows.** Guns build whales (long mounds 2–8 m high) over nights, visible on the mountain and in the Snow depth layer.
3. **Grooming shows.** Groomers push whales across the run and leave corduroy; skier traffic wears it into chop and, on steep pitches, moguls.
4. **Conditions are one map with three readers.** It says what kind of snow is where: powder, packed, groomed, ice, crud, spring or wind-board.
   - The **Snow conditions info layer** shows it to the player.
   - The **snow's look** reads it.
   - **Trail conditions ratings** summarise it per trail, and guests choose by those ratings (§5.1).
5. **Cheap and incremental.** Only changed areas re-upload (dirty rectangles), and nothing allocates per frame (AGENTS.md).
6. **Deterministic.** The simulation owns the fields: snapshots out, commands in. The same inputs give the same snow.

## 3. Data: two depth fields and the snow conditions map

| Field | Cells | Covers | Written by | What it's for |
|---|---|---|---|---|
| **Natural depth** (exists) | 8 m | The whole ring | Snowpack v0 now; weather (Phase 4) later | Big-scale snowpack: elevation, aspect, wind, canopy |
| **Managed depth** (new) | 1 m, in 64 m sparse tiles | Only where snow is made, groomed or skied (runs and their edges) | Snowmaking, grooming, skier wear | **Snow shape only:** whales, berms and run edges need metre detail. 1 m over a 10 km ring would be 100 M cells, but runs are a few percent of that |
| **Snow conditions map** (the reserved info layer, new) | 8 m, the same grid as natural depth | The whole ring | Weather, sun, grooming, skier traffic | **What kind of snow is where:** the one map behind the Snow conditions info layer, the snow's look and trail ratings |

**Total depth = natural + managed.** Managed depth can be negative where a groomer pulls snow away; it never takes the total below zero.

**Snow conditions map, per 8 m cell (about 4 bytes, a `SnowConditionsField` beside `SnowDepthField` in Domain):**
- type: powder, packed, groomed, ice, crud, spring or wind-board;
- quality: 0–1, how good it skis, falling with age, traffic, ice and thaw;
- moguls: 0–1;
- age: hours since new snow or grooming.

There is no separate 1 m conditions layer (owner, 2026-10-02). Finer surface detail such as corduroy lines and mogul bumps is procedural in the shader, driven by the 8 m conditions and by each trail's groom direction (a trail attribute, not a field).

**Sparse tiles (managed depth only):**
- A tile exists only once something writes to it. A drawn run allocates tiles along its corridor.
- Memory: a 64 m tile at 1 m is 4,096 cells × 2 bytes, 8 KB. A big resort's runs, say 60 km at 60 m wide, come to about 1,000 tiles, or 8 MB.
- On the GPU, the tiles live in a **tile atlas** (an R16 texture array) with a page table. Changed tiles re-upload by dirty rectangle. The conditions map uploads like the depth field, as one 8 m texture with dirty rows.

## 4. Rendering

### 4.1 Snow with thickness: displacement

The terrain's vertex shader lifts each vertex by the total depth there: natural from the 8 m texture, managed from the atlas through the page table.
- **Unity Terrain** draws its own mesh, but our custom terrain shader controls the vertex stage, so this works with today's tiles. Near the camera, tiles are 1 m, matching the managed field. At distance, the coarser LOD averages the depth naturally.
- **Seams:** neighbouring tiles read the same depth texture at the same world positions, so their edges stay matched, as the heights already do.
- **Shadows, depth and picking** use the same displaced position, so the ShadowCaster and DepthOnly passes include it.
- **Gameplay heights (as built, task 4.07 PR A3; names per the Coordinator, 2026-11-13):** `ITerrainSurface.HeightAt` keeps meaning the earth: lift towers, terminals, carpets, trees, cliff shells, water, the diorama walls, tools' placement and the Elev. readout stand on it. `SurfaceAt` (an extension: `HeightAt` + `LiftAt`) is the top of the snow: the camera's floor and target, picking and the brush cursor, skiers (tow riders too; carpet and chair riders stay on their lift), labels, map lines and previews.
- **The lift (A3):** the natural depth × a keep that is 0 on lakes and ponds, within 16 m of a built lift's stations (dug out on screen until PR B's managed aprons) and on the ring's outer 3 cells, rising to 1 at 64 m. It goes to the GPU as its own `_SnowLiftMap` with the depth's dirty tiles and switches on once the live snow's tiles have all come in. The normal tilts by the lift's exact B-spline slope; contours keep the earth's height.

### 4.2 The look of the surface

- The **snow layer** in the terrain shader picks its albedo, normal and roughness from the snow conditions map:
  - groomed: corduroy ridges 1¼ in (32 mm) apart along the trail's groom direction, fading with age and traffic. Task 4.08 G1 (SK3 v2, SK20 v2): the ridges are a V-groove light model (`CorduroyLight` in `SnowLighting.hlsl`, C# twin `Presentation/CorduroyLight.cs`) with shadowing and masking; it scales the direct sun only, so shaded grooves keep the blue sky, and it fades under cloud cover 0.5–0.9 as the sun disc does. Every groomer pass looks the same and no line is drawn where two meet (owner, O-G1-1 and O-G1-2);
  - powder: soft and bright with sparkle;
  - packed and crud: rougher, with tracks;
  - ice: smoother, greyer and specular;
  - spring: wetter and darker, with sun cups;
  - wind-board: flat with sastrugi ridges.
- **Moguls:** a procedural bump field (moguls about 3–5 m apart, offset by the fall line) adds both normal and a little displacement, scaled by the conditions map's mogul value.
  As built (task 4.08 B2a, owner 2026-11-26; plan v9 after the realism review, then plan v10's prototype batches, each
  chosen by the owner, MG9-MG16): one baked, wrapping tile (`MogulRelief`) made by skiers' turns: 16 lanes, a mogul every
  second turn of each, staggered lane by lane; each a round dome 1.1 × wider across, its downhill face a little steeper,
  the saddles between from the domes alone (never carved), heights and widths a little their own, the rows bending
  gently; laid on each trail's ribbon (`TrailSurface`: rows a turn apart, 0.743 × the slope table's nearest-mogul
  distance, 8 m at 25 % closing to 4.25 m at 100 %, the pitch along a smoothed, mitred centreline over ±5 m; lanes across
  0.9 × the rows, both smoothed over ±10 m; each trail starts the tile at its own place). Each mogul is kept or dropped
  whole by the distance to the painted edge at its own centre (its footprint and a 1 m strip must fit; the last ones 60 %
  high, MG17) and faded at junctions, tight bends and the ends by the ribbon's hold there. No shade of their own on the troughs (MG15); near the camera each mogul's slopes and its own
  shade (the shade edge softening with distance, the caster's birth checked toward the sun), parallax wherever it moves the
  picture more than about half a pixel, in 4-10 steps (plan v11); past a few pixels a mogul, the tile's mean light, a far pixel reading only that table. A full field's
  height (its median crest) follows the pitch along the trail (0 at 20 %, 0.2 m at 25 % to 1.25 m at 100 %) × √ the
  simulation's amount at the mogul's own centre (smoothed for the screen over about two moguls, so no snow cell or wear
  lane cuts one: MG18; each texel of the tile holds the step to its mogul's centre), and each mogul grows in from its own birth, so a young field is scattered low piles. Near the
  camera each mogul bends the snow's normal and casts its own shade from 8 baked horizon directions on the ground (the
  direct sun only, gone under a closed deck), with parallax at High; past a few pixels a mogul, a baked mean-light table
  takes over for the share grown, so a field still reads from far away. The moguls' frame and light come from the
  heightmap's slope (the same at any level of detail), and the snow's shine takes their slopes, so nothing of them follows
  the camera (MG18). The ribbon is a table of its own on a 2 m lattice (`_TrailRibbon`, 16 bytes a point, a page of
  33 × 33 a 64 m tile at the trail pages' slots), read only where moguls are drawn; the down-trail and across-trail
  directions and sizes on the ground are the slopes of the blend of its four points round the pixel, with no screen
  derivatives (MG19, plan v12). The tile and its textures' bytes bake on a
  worker thread at start (about 0.6 s); the main thread only uploads them, and the moguls switch on at the frame after. No displacement yet (B3, only if the close stills look flat).
- **Ski tracks** (task 4.08 B2b, TK1-TK4): `Tracks.hlsl` (C# twin `Presentation/TrackLight.cs`) inside the trail branch,
  on the ribbon's rows down the trail and the offset across it, so lines follow bends and traverses. The passes are the
  fine cells' (`_FineStateAtlas.B`, ÷ 4); three families of skier each cut the trail across into slots of their own width
  (3, 4.4 and 9 m), wide enough for their swing that a pixel asks only the three slots round it (nine lines at most); a
  slot holds a line by its hash against the chance from the passes, smoothed over 14 m down the trail and 2.5 m across by
  four single reads (`FinePassesNear`). Close up each groove tilts the normal and shades its floor; further off it widens
  to a pixel with its strength cut to match; past 0.7-1.4 m a pixel only the mean cover's shade on the sun and sky, and
  fewer crystals. Strength by type (`SnowLookTracks`), a fifth where moguls stand; past 100 passes a chop of value noise
  1.6 m across takes over. Dev switch `-tracks off`.
- **Whales:** displacement alone shows them. A lighter tone in fresh machine snow fades as it ages.
- **Run edges:** where managed depth meets natural depth, a soft berm forms by itself from the 1 m field.

### 4.3 Info layers

- **Snow depth** (exists) reads total depth: natural and managed together.
- **Snow conditions** (reserved since 12b) shows the snow conditions map. Each type has a colour, its quality appears as brightness, and there's a legend (powder, packed, groomed, ice, crud, spring, wind-board). The cursor readout reads *Groomed 3 h ago · Good* or *Powder · Excellent*.

## 5. Simulation (Phase 3–4, for scale)

- **Snowmaking:** each gun deposits snow in a footprint downwind of its head. The footprint is an elongated Gaussian about 30–60 m long, shaped by the wind direction and the gun's throw, at a rate set by water flow, temperature and humidity (the old game's hydraulics are reference). Overnight that builds whales several metres high. Writes go into managed depth (1 m), dirty-rectangle.
- **Grooming:** a groomer drives a path. Its blade pushes snow toward lower spots in a 5–6 m swath, flattening along its track (a transport step plus a diffusion step), then stamps that swath as groomed with its direction and age 0.
- **Skier traffic:** packs powder to packed, turns groomed into crud as the day goes on, builds moguls on ungroomed steep pitches, and scrapes ice on busy steep spots. Traffic comes from the guest simulation.
- **Weather:** snowfall adds to natural depth and marks new powder; sun and warmth turn snow to spring or ice; wind scours ridges and loads lee slopes, as the snowpack v0 does but over time.
- Everything runs in Simulation with keyed randomness and a stable order. The renderer only copies dirty tiles.

### 5.1 Trail conditions ratings and guest choice

Each trail gets a **conditions rating** summarised from the snow conditions map along its footprint:
- the share of each snow type;
- mean quality;
- ice;
- moguls;
- coverage, from depth.

Guests weigh that rating against the trail's **steepness** (its band in %, [SlopeBands](../../Assets/MountainPlanner/Runtime/Domain/Measure/SlopeBands.cs)) and **width**, by their **ability**. The archived game's condition-aware route scoring is the reference ([0.1](phase0-0.1-reference-inventory.md)).

| Guest | Prefers | Avoids |
|---|---|---|
| Beginner | Wide, gentle, freshly groomed, good quality | Ice, moguls, anything steep |
| Intermediate | **A wide groomer with nice snow** | Steep chutes, deep powder, heavy moguls, ice |
| Advanced | Groomed or packed blues and blacks, some moguls | Ice, crud late in the day |
| Expert | **A steep chute with powder**, moguls, ungroomed terrain | Flat, crowded groomers |

The rating shows in the trail's window, and "Run 7 is icy" can come up as a warning. The Snow conditions info layer lets the player see why guests choose as they do.

## 6. Performance budgets

| Item | Budget |
|---|---|
| Vertex displacement | Two texture reads per vertex (natural, managed via the page table). Under 0.1 ms at 1080p |
| Surface look | Only on snow pixels. Corduroy and moguls are procedural, so no new textures beyond a small atlas (about 16 MB) |
| Uploads | Dirty tiles only. A gun or groomer touches a few tiles per simulated hour; budget 0.2 ms a frame |
| Memory | About 8 MB of managed depth for a big resort's runs, plus the GPU atlas; the 8 m conditions map is about 8 MB over a 12 km ring |

## 7. Phasing

| Step | What | When |
|---|---|---|
| S1 | Displacement from natural depth; `SurfaceAt` is the snow's top, `HeightAt` the earth for footings | Task 4.07 PR A3 |
| S2 | Managed depth (sparse 1 m tiles, atlas and page table) with a debug brush to paint whales | With the snowmaking tools |
| S3 | Snowmaking deposits whales | Snowmaking (Phase 3) |
| S4 | The snow conditions map; groomed corduroy; the Snow conditions info layer goes live; trail conditions ratings | Grooming (Phase 3) |
| S4b | Guests choose trails by rating, steepness, width and ability (§5.1) | Guest simulation |
| S5 | Traffic wear, moguls and ice; weather over time | Simulation (Phase 4) |

## 8. Decisions (owner, 2026-10-02)

1. **Whales grow up to 8 m.**
2. **Grooming will eventually be animated** (you watch the groomer push a whale); that's future game scope. Until then it happens overnight.
3. **Moguls form by themselves** on ungroomed steep runs.
4. **One snow conditions map** (the reserved info layer) says what kind of snow is where, at 8 m. There's no separate 1 m conditions layer. It drives the look, trail conditions ratings and guests' choices (§5.1).

## Appendix: 12d handoff scope, ground types from OpenStreetMap

12d is queued in the task 12 thread after tasks 13 and 14 merge, because it changes the download and cache code.
- **New ground types** from OpenStreetMap, by tag:
  - paved road (`highway` on asphalt or concrete surfaces, or the major classes);
  - gravel or dirt track (`highway=track`, or an unpaved `surface`);
  - building (`building=*`);
  - parking (`amenity=parking`);
  - **ski run** (`piste:type=downhill`): mown meadow in summer, groomed snow in winter.
- **Data path:**
  - the OSM download and rasterising (Acquisition);
  - new cover bands;
  - the splat's two free channels plus a third splat texture;
  - **TerrainCache v11** (a rebuild; golden hashes re-pinned with the owner's approval).
- **Look:** asphalt and gravel already exist (12c). Buildings get a roof-grey, and ski runs a mown-grass texture (one more CC0 asset).
- **Info layers:** the F1 cover map gains the new types.
