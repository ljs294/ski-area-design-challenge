using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Edits;
using Newtonsoft.Json.Linq;

namespace MountainPlanner.Persistence.Saves
{
    /// <summary>
    /// One save (task P3-04, 0.3 §5): the design document plus the sparse 64 m terrain edit tiles (heights and
    /// clearing) over the immutable package (GR-09, TE1). Only authored data is kept (SH-05); plans are saved with the design (CF-06). On disk
    /// it is <c>&lt;data&gt;/Saves/&lt;packageId&gt;/&lt;saveId&gt;/save.json</c> plus <c>tiles/</c> (<see cref="SaveStore"/>).
    /// </summary>
    public sealed class SaveFile
    {
        /// <summary>The frozen save format. A change bumps this, adds a step and a TestData/formats fixture.</summary>
        public const int CurrentVersion = 21;
        public const string FileName = "save.json";
        public const string BackupName = "save.json.bak";
        /// <summary>The edge of a terrain or clearing tile, in metres of the 1 m core grid (GR-09).</summary>
        public const int TileMetres = 64;

        public static readonly VersionedJson Migrations = new VersionedJson("save", "Version", CurrentVersion, UpToTwo, UpToThree, UpToFour, UpToFive, UpToSix, UpToSeven, UpToEight, UpToNine, UpToTen, UpToEleven, UpToTwelve, UpToThirteen, UpToFourteen, UpToFifteen, UpToSixteen, UpToSeventeen, UpToEighteen, UpToNineteen, UpToTwenty, UpToTwentyOne);

        /// <summary>
        /// v1 → v2 (task P3-09): the design's shape 1 → 2, where each lift gains its terminal levels (SK14). A v1 lift's
        /// levels aren't known (they lived in memory only), so they're null and derived from the ground when it opens, as v1 did.
        /// </summary>
        static void UpToTwo(JObject o)
        {
            if (!(o["Design"] is JObject design)) return;
            design["Shape"] = 2;
            if (design["Lifts"] is JArray lifts)
                foreach (var l in lifts)
                    if (l is JObject lift && lift["Levels"] == null) lift["Levels"] = JValue.CreateNull();
        }

        /// <summary>
        /// v2 → v3 (task P3-09, LT44): the design's shape 2 → 3, where each tower gains the kind of head the player chose. A v2
        /// tower's head was always the game's choice, so it's "auto".
        /// </summary>
        static void UpToThree(JObject o)
        {
            if (!(o["Design"] is JObject design)) return;
            design["Shape"] = 3;
            if (design["Lifts"] is JArray lifts)
                foreach (var l in lifts)
                    if (l is JObject lift && lift["Towers"] is JArray towers)
                        foreach (var t in towers)
                            if (t is JObject tower && tower["Kind"] == null) tower["Kind"] = "auto";
        }

        /// <summary>
        /// v3 → v4 (task P3-15, TB-14): the design's shape 3 → 4, which adds the confirmed terrain brush strokes. A v3 design
        /// had none.
        /// </summary>
        static void UpToFour(JObject o)
        {
            if (!(o["Design"] is JObject design)) return;
            design["Shape"] = 4;
            if (design["Strokes"] == null) design["Strokes"] = new JArray();
        }

        /// <summary>
        /// v4 → v5 (task P3-10, NW-15): the design's shape 4 → 5, which holds the Areas the player has named. A v4 save has
        /// named none: its hubs go by their default names, as they did.
        /// </summary>
        static void UpToFive(JObject o)
        {
            if (!(o["Design"] is JObject design)) return;
            design["Shape"] = 5;
            if (design["Areas"] == null) design["Areas"] = new JArray();
        }

        /// <summary>
        /// v5 → v6 (task P3-10, owner NT24): the design's shape 5 → 6, which holds the trails made of two or more sections.
        /// A v5 save has none: every trail is one section, a trail on its own, exactly as it was.
        /// </summary>
        static void UpToSix(JObject o)
        {
            if (!(o["Design"] is JObject design)) return;
            design["Shape"] = 6;
            if (design["TrailLines"] == null) design["TrailLines"] = new JArray();
        }

        /// <summary>
        /// v6 → v7 (task P3-10, owner NT43–NT46): the design's shape 6 → 7, where a shaped trail holds spans of runs between
        /// nodes, and the player's cut points are kept. A v6 trail's sections were whole runs, so each becomes the span from
        /// its head to its tail; there were no cut points.
        /// </summary>
        static void UpToSeven(JObject o)
        {
            if (!(o["Design"] is JObject design)) return;
            design["Shape"] = 7;
            if (design["TrailLines"] is JArray lines)
                foreach (var l in lines)
                {
                    if (!(l is JObject line) || !(line["Sections"] is JArray sections)) continue;
                    var spans = new JArray();
                    foreach (var s in sections)
                        spans.Add(new JObject
                        {
                            ["Piece"] = s.DeepClone(),
                            ["From"] = new JObject { ["Kind"] = "head" },
                            ["To"] = new JObject { ["Kind"] = "tail" },
                            ["FromMm"] = 0,
                            ["ToMm"] = 0,
                        });
                    line.Remove("Sections");
                    line["Spans"] = spans;
                }
            if (design["Cuts"] == null) design["Cuts"] = new JArray();
        }

        /// <summary>
        /// v7 → v8 (task P3-10, sections finding 7): the design's shape 7 → 8, where a trail keeps its clearing's outline
        /// instead of the strokes it was painted with. Each trail's parts are read as v7 did (damage refuses the save),
        /// rasterised once to the clearing's 250 mm cells (<see cref="TrailShape.FromParts"/>) and written as rings; the
        /// conversion is frozen with the format (a pinned hash in the tests).
        /// </summary>
        static void UpToEight(JObject o)
        {
            if (!(o["Design"] is JObject design)) return;
            design["Shape"] = 8;
            if (!(design["Trails"] is JArray trails)) return;
            foreach (var t in trails)
            {
                if (!(t is JObject trail) || trail["Outline"] != null) continue;
                var parts = SaveJson.ReadParts(trail);
                if (DesignRules.PartsProblem(parts) is string problem) throw new FormatException(problem);
                trail["Outline"] = SaveJson.OutlineJson(TrailShape.FromParts(parts));
                trail.Remove("Parts");
            }
        }

        /// <summary>
        /// v8 → v9 (task 15 round 4, owner BR22): the design's shape 8 → 9, where each stroke keeps whether it clears trees
        /// (TB-10 v2, the pane's Clear trees). Every stroke before v9 cleared the cells it moved 1 ft or more, so each gets
        /// 1 ft (305 mm): it replays with exactly the trees it had.
        /// </summary>
        static void UpToNine(JObject o)
        {
            if (!(o["Design"] is JObject design)) return;
            design["Shape"] = 9;
            if (design["Strokes"] is JArray strokes)
                foreach (var k in strokes)
                    if (k is JObject stroke && stroke["ClearMm"] == null) stroke["ClearMm"] = TerrainBrush.ClearMm;
        }

        /// <summary>
        /// v9 → v10 (lift overhaul B2, owner LD9): the design's shape 9 → 10, where each lift keeps the end that drives. Before
        /// v10 that was always the type's own end, the Sessellift's top and the Monta's bottom (<see cref="LiftCatalogIds.DefaultDrive"/>),
        /// so every lift opens exactly as it stood.
        /// </summary>
        static void UpToTen(JObject o)
        {
            if (!(o["Design"] is JObject design)) return;
            design["Shape"] = 10;
            if (design["Lifts"] is JArray lifts)
                foreach (var l in lifts)
                    if (l is JObject lift && lift["Drive"] == null)
                        lift["Drive"] = LiftCatalogIds.DefaultDrive((string)lift["Catalog"] ?? "") == LiftDrive.Bottom ? "bottom" : "top";
        }

        /// <summary>
        /// v10 → v11 (task 4.21, TD-07): the design's shape 10 → 11, where each trail and each shaped trail carries the rating
        /// the player posted. Nothing was posted before v11, so every one opens unposted (null); the game then posts an older
        /// save's built trails once, as v0.3 rated them (TD-02 v1), so none changes colour (the JSON has no ground to rate on).
        /// </summary>
        static void UpToEleven(JObject o)
        {
            if (!(o["Design"] is JObject design)) return;
            design["Shape"] = 11;
            foreach (string list in new[] { "Trails", "TrailLines" })
                if (design[list] is JArray items)
                    foreach (var item in items)
                        if (item is JObject x && x["Posted"] == null) x["Posted"] = JValue.CreateNull();
        }

        /// <summary>
        /// v11 → v12 (task 4.03, owner 2026-11-08: LO-07 v2, LO-09, SI-12 v2): the design's shape 11 → 12, where the resort keeps
        /// its hours and each lift its schedule and own hours, and the save names its simulation sidecar. Before v12 the hours
        /// were always 8:30, 4:15 and 4:30, every lift ran daily on them, and no simulation was saved, so an older save opens
        /// as it stood, at the clock's start (TM-11).
        /// </summary>
        static void UpToTwelve(JObject o)
        {
            if (o["Sim"] == null) o["Sim"] = JValue.CreateNull();
            if (!(o["Design"] is JObject design)) return;
            design["Shape"] = 12;
            if (design["Hours"] == null)
                design["Hours"] = new JObject
                {
                    ["OpenSecond"] = DayHours.Default.OpenSecond,
                    ["LastChairSecond"] = DayHours.Default.LastChairSecond,
                    ["StopSecond"] = DayHours.Default.StopSecond,
                };
            if (design["Lifts"] is JArray lifts)
                foreach (var l in lifts)
                    if (l is JObject lift)
                    {
                        if (lift["Schedule"] == null) lift["Schedule"] = "daily";
                        if (lift["Hours"] == null) lift["Hours"] = JValue.CreateNull();
                    }
        }

        /// <summary>
        /// v12 → v13 (task 4.11 PR B, owner 2026-11-08): the design's shape 12 → 13, where each lift may wear a plate beside its
        /// name. Plates are optional and an older save's lifts had none, so each gets "" (no plate).
        /// </summary>
        static void UpToThirteen(JObject o)
        {
            if (!(o["Design"] is JObject design)) return;
            design["Shape"] = 13;
            if (!(design["Lifts"] is JArray lifts)) return;
            foreach (var l in lifts)
                if (l is JObject lift && lift["Plate"] == null) lift["Plate"] = "";   // no plate: plates are optional
        }

        /// <summary>
        /// v13 → v14 (task 4.14, PD-08, WS-01): the design's shape 13 → 14, which holds ponds, dams and what the player set on
        /// lakes and streams (names, depths, widths, sources). An older save had none of them.
        /// </summary>
        static void UpToFourteen(JObject o)
        {
            if (!(o["Design"] is JObject design)) return;
            design["Shape"] = 14;
            if (design["Ponds"] == null) design["Ponds"] = new JArray();
            if (design["Dams"] == null) design["Dams"] = new JArray();
            if (design["Lakes"] == null) design["Lakes"] = new JArray();
            if (design["Streams"] == null) design["Streams"] = new JArray();
        }

        /// <summary>
        /// v14 → v15 (task 4.15, HY-01): the design's shape 14 → 15, where the snowmaking network arrives. A v14 design has
        /// none, so it gains an empty one.
        /// </summary>
        static void UpToFifteen(JObject o)
        {
            if (!(o["Design"] is JObject design)) return;
            design["Shape"] = 15;
            if (design["Snowmaking"] == null) design["Snowmaking"] = new JObject
            {
                ["Nodes"] = new JArray(), ["Pipes"] = new JArray(), ["PumpHouses"] = new JArray(), ["Guns"] = new JArray(),
            };
        }

        /// <summary>
        /// v15 → v16 (task 4.07 B1 part 2c, SN-20 v4): the design's shape 15 → 16, where each trail and each shaped trail
        /// carries the player's Open / Closed / Auto switch. Before v16 every trail was on Auto, so every one opens on Auto.
        /// </summary>
        static void UpToSixteen(JObject o)
        {
            if (!(o["Design"] is JObject design)) return;
            design["Shape"] = 16;
            foreach (string list in new[] { "Trails", "TrailLines" })
                if (design[list] is JArray items)
                    foreach (var item in items)
                        if (item is JObject x && x["Switch"] == null) x["Switch"] = "auto";
        }

        /// <summary>
        /// v16 → v17 (task 4.25, SN-22 v4, GO-01, owner round 2): the design's shape 16 → 17, where each trail and shaped trail
        /// carries its grooming setting and priority, and the resort its groomers and crew pins. Before v17 runs were groomed
        /// every night and glades and zones never, which is what "default" means. A resort that had built runs was groomed for
        /// free, so it is given a fleet of diesel 400s sized to its usual night (<see cref="GrantedGroomers"/>), crews on
        /// Autopilot; one with no built run gets none.
        /// </summary>
        static void UpToSeventeen(JObject o)
        {
            if (!(o["Design"] is JObject design)) return;
            design["Shape"] = 17;
            foreach (string list in new[] { "Trails", "TrailLines" })
                if (design[list] is JArray items)
                    foreach (var item in items)
                        if (item is JObject x)
                        {
                            if (x["Groom"] == null) x["Groom"] = "default";
                            if (x["GroomPriority"] == null) x["GroomPriority"] = "normal";
                        }
            if (design["Grooming"] != null) return;
            long areaMm2 = 0;
            if (design["Trails"] is JArray trails)
                foreach (var item in trails)
                    if (item is JObject t && (string)t["Stage"] == "built" && (string)t["Kind"] == "run" && t["Outline"] is JArray rings)
                        areaMm2 += SignedAreaMm2(rings);
            var groomers = new JArray();
            int n = GrantedGroomers(areaMm2);
            for (int i = 1; i <= n; i++)
                groomers.Add(new JObject { ["Number"] = i, ["Model"] = "400", ["Drive"] = "diesel", ["WideTiller"] = false });
            design["Grooming"] = new JObject
            {
                ["Groomers"] = groomers,
                ["Crews"] = new JObject { ["Swing"] = -1, ["Night"] = -1, ["Day"] = -1 },
            };
        }

        /// <summary>
        /// v17 → v18 (task 4.29, SN-37): the design's shape 17 → 18, where each trail and shaped trail carries its mowing.
        /// Before v18 nothing was mown, so every one opens on Off.
        /// </summary>
        static void UpToEighteen(JObject o)
        {
            if (!(o["Design"] is JObject design)) return;
            design["Shape"] = 18;
            foreach (string list in new[] { "Trails", "TrailLines" })
                if (design[list] is JArray items)
                    foreach (var item in items)
                        if (item is JObject x && x["Mowing"] == null) x["Mowing"] = "off";
        }

        /// <summary>
        /// v18 → v19 (task 4.32, BP-01): the design's shape 18 → 19, which gains the placed buildings; none before. From v19 a
        /// pump house on Flatten stands on a graded level pad (BP-05); an older save's pump houses keep their ground (owner
        /// 2026-11-29: "Only new ones"), so they open on Slab, at the ground's mean (BF2's LevelOffsetMm 0).
        /// </summary>
        static void UpToNineteen(JObject o)
        {
            if (!(o["Design"] is JObject design)) return;
            design["Shape"] = 19;
            if (design["Buildings"] == null) design["Buildings"] = new JArray();
            if (design["Snowmaking"] is JObject snow && snow["PumpHouses"] is JArray houses)
                foreach (var h in houses)
                    if (h is JObject house)
                    {
                        house["Foundation"] = "slab";
                        house["LevelOffsetMm"] = 0;   // BF2: at the ground's mean
                    }
        }

        /// <summary>
        /// v19 → v20 (task 4.16, HY-11, owner 2026-11-23): the design's shape 19 → 20, where a pipe's end at a pump house joins
        /// its inlet or its discharge; before v20 every end joined the discharge, so every end says so. The same rules cap a
        /// house's plant at 2,000 sq ft (0.40 a hp, 0.13 a cfm, at most 15,000 cfm): an older house over it keeps its pumps
        /// and its compressor is cut, to the 500 cfm below, until it fits (plan Q6). SM-02 v4 (commit 3): every trail and shaped
        /// trail gains its snowmaking schedule, on, at priority 3, to 24 in.
        /// </summary>
        static void UpToTwenty(JObject o)
        {
            if (!(o["Design"] is JObject design)) return;
            design["Shape"] = 20;
            // SM-02 v4: every trail and shaped trail makes snow, at priority 3, to 24 in.
            foreach (string list in new[] { "Trails", "TrailLines" })
                if (design[list] is JArray items)
                    foreach (var item in items)
                        if (item is JObject x && x["MakeSnow"] == null)
                        {
                            x["MakeSnow"] = "on";
                            x["SnowPriority"] = (int)TrailSnowmaking.DefaultPriority;
                            x["SnowTargetIn"] = (int)TrailSnowmaking.DefaultTargetIn;
                        }
            if (!(design["Snowmaking"] is JObject snow)) return;
            if (snow["Pipes"] is JArray pipes)
                foreach (var p in pipes)
                    if (p is JObject pipe)
                    {
                        pipe["FromSide"] = "discharge";
                        pipe["ToSide"] = "discharge";
                    }
            if (!(snow["PumpHouses"] is JArray houses)) return;
            var hp = new Dictionary<string, int>(StringComparer.Ordinal);
            if (snow["Nodes"] is JArray nodes)
                foreach (var n in nodes)
                    if (n is JObject node && (string)node["Kind"] == "house" && node["House"] != null && node["Hp"] != null)
                        hp[(string)node["House"]] = (int)node["Hp"];
            foreach (var h in houses)
            {
                if (!(h is JObject house) || house["CompressorCfm"] == null) continue;
                int cfm = (int)house["CompressorCfm"];
                int max = SnowRules.MaxCfmFor(hp.TryGetValue((string)house["Id"] ?? "", out int p) ? p : PumpSpec.House.Hp);
                if (cfm > max) house["CompressorCfm"] = max;
            }
        }

        /// <summary>
        /// v20 → v21 (BB36, owner 2026-12-09/10): built ground is permanent once the player saves. "Settled" is the ground
        /// taking work away leaves (null: the same as "Edits", as every save the player made holds) and "SettledLanes" the lift
        /// lanes whose trees stay cut (null: every built lift's). An older save holds only what the player saved, so both are
        /// null: its ground and its lifts' lanes become permanent when it opens. The design's shape is unchanged.
        /// </summary>
        static void UpToTwentyOne(JObject o)
        {
            if (o["Settled"] == null) o["Settled"] = null;
            if (o["SettledLanes"] == null) o["SettledLanes"] = null;
        }

        /// <summary>
        /// The v17 grant (GO-01): a 400 tills 7 acres an hour, and one groomer crewed swing and night works 12.5 hours, so
        /// the usual night (every built run tilled once) needs <c>⌈acres / 87.5⌉</c> of them; at least one when there is any
        /// run, at most <see cref="GroomFleet.MaxGroomers"/>.
        /// </summary>
        internal static int GrantedGroomers(long runAreaMm2)
        {
            if (runAreaMm2 <= 0) return 0;
            const long PerGroomerMm2 = 4_046_856_422L * 875 / 10;   // 87.5 acres in mm²
            long n = (runAreaMm2 + PerGroomerMm2 - 1) / PerGroomerMm2;
            return (int)Math.Max(1, Math.Min(GroomFleet.MaxGroomers, n));
        }

        // A v8+ outline's rings ([x0, y0, dx1, dy1, …]; outer rings anticlockwise, holes clockwise): the shoelace sum is the
        // clearing's area.
        static long SignedAreaMm2(JArray rings)
        {
            long twice = 0;
            foreach (var r in rings)
            {
                if (!(r is JArray flat) || flat.Count < 6) continue;
                long x0 = 0, y0 = 0, px = 0, py = 0;
                for (int i = 0; i + 1 < flat.Count; i += 2)
                {
                    long x = px + (long)flat[i], y = py + (long)flat[i + 1];
                    if (i == 0) { x0 = x; y0 = y; }
                    else twice += px * y - x * py;
                    px = x; py = y;
                }
                twice += px * y0 - x0 * py;
            }
            return Math.Abs(twice) / 2;
        }

        /// <summary>The player's name for it ("Autosave" for the autosave slot).</summary>
        public string Name { get; set; } = "";
        /// <summary>The area's one autosave slot (SV1); it never replaces a named save.</summary>
        public bool Autosave { get; set; }
        /// <summary>When it was saved, ISO 8601 UTC, from the caller: Persistence never reads the clock.</summary>
        public string SavedUtc { get; set; } = "";
        /// <summary>The game that wrote it, for error reports only.</summary>
        public string GameVersion { get; set; } = "";
        /// <summary>The package the tiles sit over; a save never opens on another area.</summary>
        public string PackageId { get; set; } = "";
        /// <summary>The package's core heights hash (its manifest layer), so the deltas never land on other terrain.</summary>
        public string HeightsSha256 { get; set; } = "";
        public DesignDocument Design { get; set; } = DesignDocument.Empty(0);
        /// <summary>The committed terrain edits over the package (task 05's 64 m tiles, TE1): heights and clearing.</summary>
        public TerrainEdits Edits { get; set; } = TerrainEdits.Empty;
        /// <summary>
        /// BB36 (v21): the settled ground, which taking work away never goes below; null when it's <see cref="Edits"/> (a
        /// save the player made, or any older save). Only an autosave writes one of its own.
        /// </summary>
        public TerrainEdits Settled { get; set; }
        /// <summary>BB36 (v21): the lift lanes settled with it, whose trees stay cut; null for every built lift's.</summary>
        public IReadOnlyList<SettledLane> SettledLanes { get; set; }
        /// <summary>
        /// SI-12 v2 (save v12): the simulation's sidecar file, sim/&lt;sha256&gt;.sim beside tiles/, or null when no simulation
        /// was saved. Persistence stores and checks the file but never reads it: the sidecar's reader lives in Simulation,
        /// which Persistence may not reference (0.3 §2). <see cref="SaveStore.Write"/> sets it from <see cref="SimState"/>.
        /// </summary>
        public SimSidecarRef? Sim { get; set; }

        /// <summary>
        /// The sidecar's bytes and format version (from Simulation's writer), or null: what <see cref="SaveStore.Write"/> stores
        /// as sim/&lt;sha256&gt;.sim and <see cref="SaveStore.Read"/> brings back, checked against <see cref="Sim"/>'s hash.
        /// Never in save.json itself.
        /// </summary>
        public SimSidecarBytes SimState { get; set; }

        /// <summary>
        /// The format version the file had when read (<see cref="CurrentVersion"/> for a new save). Never written. An older
        /// save's built trails are graded once more when it opens (save v8, sections finding 7).
        /// </summary>
        public int MigratedFrom { get; internal set; } = CurrentVersion;
        /// <summary>Set by a read that had to use save.json.bak: why save.json couldn't be read. Never written.</summary>
        public string Recovered { get; internal set; } = "";
    }

    /// <summary>save.json's "Sim" (v12): the simulation sidecar's format version and content hash (lowercase hex SHA-256).</summary>
    public readonly struct SimSidecarRef : IEquatable<SimSidecarRef>
    {
        public readonly int SidecarVersion;
        public readonly string Sha256;
        public SimSidecarRef(int sidecarVersion, string sha256) { SidecarVersion = sidecarVersion; Sha256 = sha256; }
        public bool Equals(SimSidecarRef o) => SidecarVersion == o.SidecarVersion && Sha256 == o.Sha256;
        public override bool Equals(object obj) => obj is SimSidecarRef o && Equals(o);
        public override int GetHashCode() => SidecarVersion * 397 ^ (Sha256?.GetHashCode() ?? 0);
    }

    /// <summary>A simulation sidecar as Persistence holds it: opaque bytes and the format version its writer gave them.</summary>
    public sealed class SimSidecarBytes
    {
        public readonly byte[] Bytes;
        public readonly int SidecarVersion;

        public SimSidecarBytes(byte[] bytes, int sidecarVersion)
        {
            if (bytes == null || bytes.Length == 0) throw new ArgumentException("A sidecar has bytes.", nameof(bytes));
            if (sidecarVersion < 1) throw new ArgumentOutOfRangeException(nameof(sidecarVersion));
            Bytes = bytes;
            SidecarVersion = sidecarVersion;
        }
    }

    /// <summary>What Load Area shows for a save, read from save.json without its tiles.</summary>
    public sealed class SaveSummary
    {
        public string Folder { get; set; } = "";
        public string Name { get; set; } = "";
        public bool Autosave { get; set; }
        public string SavedUtc { get; set; } = "";
        public int Trails { get; set; }
        public int Lifts { get; set; }
        /// <summary>Why it can't be opened (a newer version wrote it), or empty when it can.</summary>
        public string Refusal { get; set; } = "";
        /// <summary>True when save.json was unreadable and these come from save.json.bak.</summary>
        public bool FromBackup { get; set; }
    }
}
