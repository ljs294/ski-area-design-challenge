using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using MountainPlanner.Domain.Design;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MountainPlanner.Persistence.Saves
{
    /// <summary>
    /// save.json, version 8 (task P3-04, v1; task P3-09, v2: each lift's terminal levels; v3: each tower's kind, LT44;
    /// task P3-15, v4: the terrain brush strokes; frozen, 0.3 §5). Written by hand in a fixed order, so the same save always gives
    /// the same bytes (SH-04): two-space indents, "\n" line ends, integers only, IDs and the seed as 16-digit hex,
    /// points as [x, y] in whole millimetres from the site's centre on the package grid's axes (TE5; never absolute
    /// EPSG:6350), and every enum as a fixed word that never follows a C# rename. A lift's "Levels" (v2, SK14) are the
    /// terminals' base elevations: <b>absolute</b> elevation in whole millimetres in the package's height datum, unlike
    /// the site-centred points; null where unknown (a lift from a v1 save). A tower's "Kind" (v3) is the head's kind the
    /// player chose: "auto" (the game's choice; every tower of a v1 or v2 save), "support", "hold-down" or "combination".
    /// The design's "Strokes" (v4, TB-14) are the confirmed terrain brush strokes, in ID order. "Kind" is "raise",
    /// "lower", "flatten", "smooth" or "slope"; "RadiusMm", "StepMm" and "LimitMm" are whole millimetres;
    /// "FalloffPermille" and "StrengthPermille" are thousandths; "TargetMm" and "StartMm" are <b>absolute</b> elevations
    /// in whole millimetres in the package's height datum, like the terminal levels; "StartAt" and "TargetAt" are a
    /// slope's two ends as site-centred points; fields a kind doesn't use are 0 (or [0, 0]). "ClearMm" (v9, TB-10 v2) is how
    /// far a cell must move to lose its trees: 305 (1 ft, the pane's Clear trees; every stroke of a v4–v8 save) or 0 (none). "Dabs" is [x0, y0, w0, dx1, dy1, w1, …] on one line: the first dab's point in whole mm from
    /// the site's centre (TE5) and each later one's as the change from the one before, each with its weight in thousandths.
    /// The design's "Areas" (v5, NW-15) are the Areas the player has named: each its ID, name and the lift ends it held
    /// ("End" is "bottom" or "top"); empty in a v1–v4 save.
    /// The design's "TrailLines" (v7, owner NT43) are the trails the player shaped: each its ID, name and spans of runs, top
    /// first. A span is a run ("Piece") between two nodes, each by its anchor ("Kind" "head", "tail", "lands" on "Other"'s
    /// "End" head or tail, the "K"-th crossing with "Other" as "crosses", a "station" by "Other" lift's "End" bottom or
    /// top, or a "cut" "At" a point), with "FromMm" and "ToMm" along the run as saved. A v6 save's sections are whole runs.
    /// The design's "Cuts" (v7, NT45) are the points the player cut on runs, by run then point.
    /// A trail's "Outline" (v8, sections finding 7) replaces its "Parts" (the strokes it was painted with): its clearing's
    /// rings, each [x0, y0, dx1, dy1, …] on one line, the first point in whole mm from the site's centre (TE5) and each
    /// later one as the change from the one before. The design's "Hours" (v12, task 4.03, LO-07 v2) are the resort's opening,
    /// last chair and stop as whole seconds after local midnight on the face clock (whole minutes; 30600, 58500 and 59400 for
    /// 8:30, 4:15 and 4:30, every v1–v11 save's). A lift's "Schedule" (v12, LO-09) is "daily" or "peak-days" and its "Hours"
    /// the same three numbers, or null for the resort's (every v1–v11 lift: daily, null). A lift's "Plate" (v13, task 4.11) is
    /// the one to three letters or digits shown beside its name, or "" for none (every v1–v12 lift: none). "Sim" (v12, SI-12 v2) names the
    /// simulation's sidecar, { "SidecarVersion", "Sha256" } of sim/&lt;sha256&gt;.sim beside tiles/, or null: no simulation
    /// saved (every v1–v10 save, which opens at the clock's start). A lift's "Drive" (v10, LD9) is the end that drives, "top" or "bottom":
    /// the player's choice on a fixed grip with a head for each end, else the type's own end (a v1–v9 lift: the Sessellift's
    /// top, the Monta's bottom). A trail's and a shaped trail's "Posted" (v11, TD-07) is the rating the player posted,
    /// "green", "blue", "black" or "double-black", or null until posted (every trail of a v1–v10 save: the game posts an
    /// older save's built trails once when it opens, as v0.3 showed them). A 250 mm cell of the design's frame (cell (i, j) from 250·i to
    /// 250·(i + 1) mm) is cleared when its centre lies inside the rings by the even-odd rule. Outer rings run
    /// anticlockwise and holes clockwise, each from its lowest point; the writer straightens the cells' outline wherever
    /// that keeps every cell, so the same clearing always gives the same rings.
    /// <code>
    /// { "Version": 18, "Name", "Autosave", "SavedUtc", "GameVersion", "PackageId", "HeightsSha256",
    ///   "Design": { "Shape": 19, "Seed", "NextOrdinal",
    ///               "Trails": [ { "Id", "Name", "Stage", "Grading", "Kind", "Clearing", "Head", "Tail", "Posted", "Switch", "Groom", "GroomPriority", "Mowing", "MakeSnow", "SnowPriority", "SnowTargetIn", "Outline": [ [...] ] } ],
    ///               "Lifts": [ { ..., "Towers": [ { "Id", "AlongMm", "HeightMm", "Kind" } ],
    ///                            "Levels": { "BottomMm", "TopMm" } or null, "Drive", "Schedule", "Hours": {...} or null, "Plate" } ],
    ///               "Strokes": [ { "Id", "Kind", "RadiusMm", "FalloffPermille", "StepMm", "StrengthPermille", "TargetMm",
    ///                              "StartMm", "StartAt", "TargetAt", "LimitMm", "ClearMm", "Dabs": [...] } ],
    ///               "Areas": [ { "Id", "Name", "Ends": [ { "Lift", "End" } ] } ],
    ///               "TrailLines": [ { "Id", "Name", "Posted", "Switch", "Groom", "GroomPriority", "Mowing", "MakeSnow", "SnowPriority", "SnowTargetIn", "Spans": [ { "Piece", "From": {...}, "To": {...}, "FromMm", "ToMm" } ] } ],
    ///               "Cuts": [ { "Piece", "At" } ],
    ///               "Hours": { "OpenSecond", "LastChairSecond", "StopSecond" },
    ///               "Ponds", "Dams", "Lakes", "Streams" (v14), "Snowmaking" (v15),
    ///               "Grooming": { "Groomers": [ { "Number", "Model", "Drive", "WideTiller" } ], "Crews": { "Swing", "Night", "Day" } } (v17),
    ///               "Buildings": [ { "Id", "Kind", "Name", "Centre", "BearingCentideg", "LevelOffsetMm" } ] (v19) },
    ///   "Edits": { "TileMetres": 64, "Tiles": [ { "Column", "Row", "Sha256" } ] },
    ///   "Settled": { "TileMetres": 64, "Tiles": [...] } or null (v21, BB36: null when it's the same as "Edits"),
    ///   "SettledLanes": [ { "Bottom": [x, y], "Top": [x, y], "HalfMm" } ] or null (v21, BB36: null for every built lift's),
    ///   "Sim": { "SidecarVersion", "Sha256" } or null }
    /// </code>
    /// </summary>
    public static partial class SaveJson
    {
        /// <summary>A terrain edit tile's place (its <c>EditTileKey</c>) and file, as save.json lists it.</summary>
        public readonly struct TileRef
        {
            public readonly int Column, Row;
            public readonly string Sha256;
            public TileRef(int column, int row, string sha256) { Column = column; Row = row; Sha256 = sha256; }
        }

        // ---------- writing ----------

        public static string Write(SaveFile save, IReadOnlyList<TileRef> edits, IReadOnlyList<TileRef> settled = null)
        {
            var sw = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
            using (var w = new JsonTextWriter(sw) { Formatting = Formatting.Indented, Indentation = 2, IndentChar = ' ', Culture = CultureInfo.InvariantCulture })
            {
                w.WriteStartObject();
                w.WritePropertyName("Version"); w.WriteValue(SaveFile.CurrentVersion);
                w.WritePropertyName("Name"); w.WriteValue(save.Name ?? "");
                w.WritePropertyName("Autosave"); w.WriteValue(save.Autosave);
                w.WritePropertyName("SavedUtc"); w.WriteValue(save.SavedUtc ?? "");
                w.WritePropertyName("GameVersion"); w.WriteValue(save.GameVersion ?? "");
                w.WritePropertyName("PackageId"); w.WriteValue(save.PackageId ?? "");
                w.WritePropertyName("HeightsSha256"); w.WriteValue(save.HeightsSha256 ?? "");
                w.WritePropertyName("Design"); WriteDesign(w, save.Design);
                w.WritePropertyName("Edits"); WriteTiles(w, edits);
                w.WritePropertyName("Settled");   // v21 (BB36)
                if (settled != null) WriteTiles(w, settled);
                else w.WriteNull();
                w.WritePropertyName("SettledLanes");   // v21 (BB36)
                if (save.SettledLanes != null)
                {
                    w.WriteStartArray();
                    foreach (var lane in save.SettledLanes)
                    {
                        w.WriteStartObject();
                        w.WritePropertyName("Bottom"); WritePoint(w, lane.Bottom);
                        w.WritePropertyName("Top"); WritePoint(w, lane.Top);
                        w.WritePropertyName("HalfMm"); w.WriteValue(lane.HalfMm);
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                }
                else w.WriteNull();
                w.WritePropertyName("Sim");   // v12 (SI-12 v2)
                if (save.Sim is SimSidecarRef sim)
                {
                    w.WriteStartObject();
                    w.WritePropertyName("SidecarVersion"); w.WriteValue(sim.SidecarVersion);
                    w.WritePropertyName("Sha256"); w.WriteValue(sim.Sha256);
                    w.WriteEndObject();
                }
                else w.WriteNull();
                w.WriteEndObject();
            }
            return sw.ToString() + "\n";
        }

        static void WriteDesign(JsonWriter w, DesignDocument d)
        {
            w.WriteStartObject();
            w.WritePropertyName("Shape"); w.WriteValue(DesignDocument.ShapeVersion);
            w.WritePropertyName("Seed"); w.WriteValue(Hex(d.Seed));
            w.WritePropertyName("NextOrdinal"); w.WriteValue(d.NextOrdinal);
            w.WritePropertyName("Trails");
            w.WriteStartArray();
            foreach (var t in d.Trails) WriteTrail(w, t);
            w.WriteEndArray();
            w.WritePropertyName("Lifts");
            w.WriteStartArray();
            foreach (var l in d.Lifts) WriteLift(w, l);
            w.WriteEndArray();
            w.WritePropertyName("Strokes");
            w.WriteStartArray();
            foreach (var k in d.Strokes) WriteStroke(w, k);
            w.WriteEndArray();
            w.WritePropertyName("Areas");
            w.WriteStartArray();
            foreach (var a in d.Areas)
            {
                w.WriteStartObject();
                w.WritePropertyName("Id"); w.WriteValue(Hex(a.Id.Value));
                w.WritePropertyName("Name"); w.WriteValue(a.Name);
                w.WritePropertyName("Ends");
                w.WriteStartArray();
                foreach (var e in a.Ends)
                {
                    w.WriteStartObject();
                    w.WritePropertyName("Lift"); w.WriteValue(Hex(e.Lift.Value));
                    w.WritePropertyName("End"); w.WriteValue(e.Bottom ? "bottom" : "top");
                    w.WriteEndObject();
                }
                w.WriteEndArray();
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WritePropertyName("TrailLines");
            w.WriteStartArray();
            foreach (var line in d.Lines)
            {
                w.WriteStartObject();
                w.WritePropertyName("Id"); w.WriteValue(Hex(line.Id.Value));
                w.WritePropertyName("Name"); w.WriteValue(line.Name);
                w.WritePropertyName("Posted"); WritePosted(w, line.Posted);   // v11 (TD-07)
                w.WritePropertyName("Switch"); w.WriteValue(Words.Switch(line.Switch));   // v16 (SN-20 v4)
                WriteGrooming(w, line.Grooming);                                          // v17 (SN-22 v4)
                w.WritePropertyName("Mowing"); w.WriteValue(Words.Mowing(line.Mowing));   // v18 (SN-37)
                WriteSnowmaking(w, line.Snowmaking);                                      // v20 (SM-02 v4)
                w.WritePropertyName("Spans");
                w.WriteStartArray();
                foreach (var sp in line.Spans)
                {
                    w.WriteStartObject();
                    w.WritePropertyName("Piece"); w.WriteValue(Hex(sp.Piece.Value));
                    w.WritePropertyName("From"); WriteAnchor(w, sp.From);
                    w.WritePropertyName("To"); WriteAnchor(w, sp.To);
                    w.WritePropertyName("FromMm"); w.WriteValue(sp.FromMm);
                    w.WritePropertyName("ToMm"); w.WriteValue(sp.ToMm);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WritePropertyName("Cuts");
            w.WriteStartArray();
            foreach (var c in d.Cuts)
            {
                w.WriteStartObject();
                w.WritePropertyName("Piece"); w.WriteValue(Hex(c.Piece.Value));
                w.WritePropertyName("At"); WritePoint(w, c.At);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WritePropertyName("Hours"); WriteHours(w, d.Hours);   // v12 (LO-07 v2)
            WriteWater(w, d);                                          // v14 (task 4.14)
            WriteSnow(w, d.Snow);                                      // v15 (task 4.15)
            WriteFleet(w, d.Grooming);                                 // v17 (task 4.25)
            WriteBuildings(w, d);                                      // v19 (task 4.32)
            w.WriteEndObject();
        }

        // v19 (task 4.32, BP-01): "Buildings", each placed building's ID, kind word, name, centre, bearing and level offset
        // (BF2), in ID order; each pump house gains "LevelOffsetMm" too (SaveJson.Snow).
        static void WriteBuildings(JsonWriter w, DesignDocument d)
        {
            w.WritePropertyName("Buildings");
            w.WriteStartArray();
            foreach (var b in d.Buildings)
            {
                w.WriteStartObject();
                w.WritePropertyName("Id"); w.WriteValue(Hex(b.Id.Value));
                w.WritePropertyName("Kind"); w.WriteValue(BuildingCatalog.Word(b.Kind));
                w.WritePropertyName("Name"); w.WriteValue(b.Name);
                w.WritePropertyName("Centre"); WritePoint(w, b.Centre);
                w.WritePropertyName("BearingCentideg"); w.WriteValue(b.BearingCentideg);
                w.WritePropertyName("LevelOffsetMm"); w.WriteValue(b.LevelOffsetMm);
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }

        static List<PlacedBuilding> ReadBuildings(JObject d)
        {
            var list = new List<PlacedBuilding>();
            foreach (var t in Arr(d, "Buildings"))
            {
                var o = AsObj(t);
                int bearing = Int(o, "BearingCentideg");
                if (bearing < 0 || bearing >= 36000) throw new FormatException("a building's bearing is out of range");
                int offset = Int(o, "LevelOffsetMm");
                if (offset < BuildingLevel.MinMm || offset > BuildingLevel.MaxMm) throw new FormatException("a building's level is out of range");
                list.Add(new PlacedBuilding(new BuildingId(HexValue(Str(o, "Id"))), BuildingCatalog.FromWord(Str(o, "Kind")), Str(o, "Name"), Point(o, "Centre"), bearing, offset));
            }
            return list;
        }

        // v17 (SN-22 v4): a trail's "Groom" setting and "GroomPriority".
        static void WriteGrooming(JsonWriter w, TrailGrooming g)
        {
            w.WritePropertyName("Groom"); w.WriteValue(Words.Groom(g.Setting));
            w.WritePropertyName("GroomPriority"); w.WriteValue(Words.Priority(g.Priority));
        }

        static TrailGrooming ReadGrooming(JObject o) => new TrailGrooming(Words.Groom(Str(o, "Groom")), Words.Priority(Str(o, "GroomPriority")));

        // v20 (SM-02 v4): a trail's "MakeSnow" (on / off), "SnowPriority" (1-5) and "SnowTargetIn" (inches).
        static void WriteSnowmaking(JsonWriter w, TrailSnowmaking s)
        {
            w.WritePropertyName("MakeSnow"); w.WriteValue(s.Make ? "on" : "off");
            w.WritePropertyName("SnowPriority"); w.WriteValue((int)s.Priority);
            w.WritePropertyName("SnowTargetIn"); w.WriteValue((int)s.TargetIn);
        }

        static TrailSnowmaking ReadSnowmaking(JObject o)
        {
            string make = Str(o, "MakeSnow");
            if (make != "on" && make != "off") throw new FormatException($"A trail's MakeSnow is \"{make}\", not on or off.");
            int p = Int(o, "SnowPriority"), t = Int(o, "SnowTargetIn");
            var s = new TrailSnowmaking(make == "on", (byte)Math.Clamp(p, 0, 255), (byte)Math.Clamp(t, 0, 255));
            if (p != s.Priority || t != s.TargetIn || DesignRules.SnowmakingProblem(s) != null) throw new FormatException("A trail's snowmaking isn't one this build knows.");
            return s;
        }

        // v17 (GO-01, GO-05): the groomers in number order and the crew pins (-1 Autopilot).
        static void WriteFleet(JsonWriter w, GroomFleet f)
        {
            w.WritePropertyName("Grooming");
            w.WriteStartObject();
            w.WritePropertyName("Groomers");
            w.WriteStartArray();
            foreach (var g in f.Groomers)
            {
                w.WriteStartObject();
                w.WritePropertyName("Number"); w.WriteValue(g.Number);
                w.WritePropertyName("Model"); w.WriteValue(Words.Model(g.Model));
                w.WritePropertyName("Drive"); w.WriteValue(Words.GroomDrive(g.Drive));
                w.WritePropertyName("WideTiller"); w.WriteValue(g.WideTiller);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WritePropertyName("Crews");
            w.WriteStartObject();
            w.WritePropertyName("Swing"); w.WriteValue(f.Crews.Swing);
            w.WritePropertyName("Night"); w.WriteValue(f.Crews.Night);
            w.WritePropertyName("Day"); w.WriteValue(f.Crews.Day);
            w.WriteEndObject();
            w.WriteEndObject();
        }

        static GroomFleet ReadFleet(JObject d)
        {
            var o = Obj(d, "Grooming");
            var list = new List<Groomer>();
            foreach (var t in Arr(o, "Groomers"))
            {
                var g = AsObj(t);
                list.Add(new Groomer(Int(g, "Number"), Words.Model(Str(g, "Model")), Words.GroomDrive(Str(g, "Drive")), Bool(g, "WideTiller")));
            }
            var c = Obj(o, "Crews");
            return GroomFleet.From(list, new GroomCrews(Int(c, "Swing"), Int(c, "Night"), Int(c, "Day")));
        }

        // v14 (task 4.14, PD-08, WS-01, LK-10): "Ponds", "Dams", "Lakes" and "Streams", in ID order.
        static void WriteWater(JsonWriter w, DesignDocument d)
        {
            w.WritePropertyName("Ponds");
            w.WriteStartArray();
            foreach (var p in d.Ponds)
            {
                w.WriteStartObject();
                w.WritePropertyName("Id"); w.WriteValue(Hex(p.Id.Value));
                w.WritePropertyName("Name"); w.WriteValue(p.Name);
                w.WritePropertyName("Ring");
                w.WriteStartArray();
                foreach (var q in p.Ring) WritePoint(w, q);
                w.WriteEndArray();
                w.WritePropertyName("FullPoolMm"); w.WriteValue(p.FullPoolMm);
                w.WritePropertyName("ExcavationMm"); w.WriteValue(p.ExcavationMm);
                w.WritePropertyName("SpringGpm"); w.WriteValue(p.SpringGpm);
                w.WritePropertyName("Fill"); w.WriteValue(p.Fill == PondFill.Pumped ? "pumped" : "natural");
                w.WritePropertyName("StartsEmpty"); w.WriteValue(p.StartsEmpty);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WritePropertyName("Dams");
            w.WriteStartArray();
            foreach (var m in d.Dams)
            {
                w.WriteStartObject();
                w.WritePropertyName("Id"); w.WriteValue(Hex(m.Id.Value));
                w.WritePropertyName("Name"); w.WriteValue(m.Name);
                w.WritePropertyName("BankA"); WritePoint(w, m.BankA);
                w.WritePropertyName("BankB"); WritePoint(w, m.BankB);
                w.WritePropertyName("FullPoolMm"); w.WriteValue(m.FullPoolMm);
                w.WritePropertyName("Water"); w.WriteValue(m.UpstreamLeft ? "left" : "right");
                w.WritePropertyName("Spillway"); w.WriteValue(m.Spill == SpillBank.First ? "first" : "far");
                w.WritePropertyName("StreamWay"); w.WriteValue(Hex(m.StreamWay));
                w.WritePropertyName("StartsEmpty"); w.WriteValue(m.StartsEmpty);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WritePropertyName("Lakes");
            w.WriteStartArray();
            foreach (var k in d.Lakes)
            {
                w.WriteStartObject();
                w.WritePropertyName("Lake"); w.WriteValue(Hex(k.Lake));
                w.WritePropertyName("Name"); w.WriteValue(k.Name);
                w.WritePropertyName("DepthTenthsFt"); w.WriteValue(k.DepthTenthsFt);
                w.WritePropertyName("Source"); w.WriteValue(k.Source);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WritePropertyName("Streams");
            w.WriteStartArray();
            foreach (var k in d.Streams)
            {
                w.WriteStartObject();
                w.WritePropertyName("Way"); w.WriteValue(Hex(k.Way));
                w.WritePropertyName("Name"); w.WriteValue(k.Name);
                w.WritePropertyName("WidthCm"); w.WriteValue(k.WidthCm);
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }

        static void ReadWater(JObject d, out List<Pond> ponds, out List<Dam> dams, out List<LakeRecord> lakes, out List<StreamRecord> streams)
        {
            ponds = new List<Pond>();
            foreach (var t in Arr(d, "Ponds"))
            {
                var o = AsObj(t);
                var ring = new List<PointMm>();
                foreach (var q in Arr(o, "Ring")) { if (!(q is JArray xy) || xy.Count != 2) throw new FormatException("A shoreline point isn't a point"); ring.Add(new PointMm(IntOf(xy[0]), IntOf(xy[1]))); }
                string fill = Str(o, "Fill");
                if (fill != "natural" && fill != "pumped") throw new FormatException($"'{fill}' isn't a pond's fill");
                ponds.Add(new Pond(new PondId(HexValue(Str(o, "Id"))), Str(o, "Name"), ring, Int(o, "FullPoolMm"), Int(o, "ExcavationMm"), Int(o, "SpringGpm"),
                                   fill == "pumped" ? PondFill.Pumped : PondFill.Natural, Bool(o, "StartsEmpty")));
            }
            dams = new List<Dam>();
            foreach (var t in Arr(d, "Dams"))
            {
                var o = AsObj(t);
                string water = Str(o, "Water"), spill = Str(o, "Spillway");
                if (water != "left" && water != "right") throw new FormatException($"'{water}' isn't a dam's water side");
                if (spill != "first" && spill != "far") throw new FormatException($"'{spill}' isn't a spillway bank");
                dams.Add(new Dam(new DamId(HexValue(Str(o, "Id"))), Str(o, "Name"), Point(o, "BankA"), Point(o, "BankB"), Int(o, "FullPoolMm"),
                                 water == "left", spill == "first" ? SpillBank.First : SpillBank.Far, HexValue(Str(o, "StreamWay")), Bool(o, "StartsEmpty")));
            }
            lakes = new List<LakeRecord>();
            foreach (var t in Arr(d, "Lakes"))
            {
                var o = AsObj(t);
                lakes.Add(new LakeRecord(HexValue(Str(o, "Lake")), Str(o, "Name"), Int(o, "DepthTenthsFt"), Bool(o, "Source")));
            }
            streams = new List<StreamRecord>();
            foreach (var t in Arr(d, "Streams"))
            {
                var o = AsObj(t);
                streams.Add(new StreamRecord(HexValue(Str(o, "Way")), Str(o, "Name"), Int(o, "WidthCm")));
            }
        }

        static void WriteHours(JsonWriter w, DayHours h)
        {
            w.WriteStartObject();
            w.WritePropertyName("OpenSecond"); w.WriteValue(h.OpenSecond);
            w.WritePropertyName("LastChairSecond"); w.WriteValue(h.LastChairSecond);
            w.WritePropertyName("StopSecond"); w.WriteValue(h.StopSecond);
            w.WriteEndObject();
        }

        static DayHours ReadHours(JObject h) => new DayHours(Int(h, "OpenSecond"), Int(h, "LastChairSecond"), Int(h, "StopSecond"));

        // An anchor writes only what its kind uses (NT43).
        static void WriteAnchor(JsonWriter w, Anchor a)
        {
            w.WriteStartObject();
            w.WritePropertyName("Kind"); w.WriteValue(AnchorWord(a.Kind));
            if (a.Kind == AnchorKind.Lands || a.Kind == AnchorKind.Crosses || a.Kind == AnchorKind.Station) { w.WritePropertyName("Other"); w.WriteValue(Hex(a.Other)); }
            if (a.Kind == AnchorKind.Lands) { w.WritePropertyName("End"); w.WriteValue(a.End ? "head" : "tail"); }
            if (a.Kind == AnchorKind.Station) { w.WritePropertyName("End"); w.WriteValue(a.End ? "bottom" : "top"); }
            if (a.Kind == AnchorKind.Crosses) { w.WritePropertyName("K"); w.WriteValue(a.K); }
            if (a.Kind == AnchorKind.Cut) { w.WritePropertyName("At"); WritePoint(w, a.At); }
            w.WriteEndObject();
        }

        static string AnchorWord(AnchorKind k) => k switch
        {
            AnchorKind.Head => "head", AnchorKind.Tail => "tail", AnchorKind.Lands => "lands",
            AnchorKind.Crosses => "crosses", AnchorKind.Station => "station", AnchorKind.Cut => "cut",
            _ => throw new FormatException("an anchor isn't one this build knows"),
        };

        static Anchor ReadAnchor(JObject o)
        {
            string kind = Str(o, "Kind");
            switch (kind)
            {
                case "head": return Anchor.Head;
                case "tail": return Anchor.Tail;
                case "lands":
                {
                    string end = Str(o, "End");
                    if (end != "head" && end != "tail") throw new FormatException($"'{end}' isn't a run's end");
                    return Anchor.Lands(new TrailId(HexValue(Str(o, "Other"))), end == "head");
                }
                case "crosses": return Anchor.Crosses(new TrailId(HexValue(Str(o, "Other"))), Int(o, "K"));
                case "station":
                {
                    string end = Str(o, "End");
                    if (end != "bottom" && end != "top") throw new FormatException($"'{end}' isn't a lift end");
                    return Anchor.Station(new LiftId(HexValue(Str(o, "Other"))), end == "bottom");
                }
                case "cut": return Anchor.Cut(Point(o, "At"));
                default: throw new FormatException($"'{kind}' isn't an anchor");
            }
        }

        static void WriteStroke(JsonWriter w, TerrainStroke k)
        {
            var s = k.Settings;
            w.WriteStartObject();
            w.WritePropertyName("Id"); w.WriteValue(Hex(k.Id.Value));
            w.WritePropertyName("Kind"); w.WriteValue(Words.Brush(s.Kind));
            w.WritePropertyName("RadiusMm"); w.WriteValue(s.RadiusMm);
            w.WritePropertyName("FalloffPermille"); w.WriteValue(s.FalloffPermille);
            w.WritePropertyName("StepMm"); w.WriteValue(s.StepMm);
            w.WritePropertyName("StrengthPermille"); w.WriteValue(s.StrengthPermille);
            w.WritePropertyName("TargetMm"); w.WriteValue(s.TargetMm);
            w.WritePropertyName("StartMm"); w.WriteValue(s.StartMm);
            w.WritePropertyName("StartAt"); WritePoint(w, s.StartAt);
            w.WritePropertyName("TargetAt"); WritePoint(w, s.TargetAt);
            w.WritePropertyName("LimitMm"); w.WriteValue(s.LimitMm);
            w.WritePropertyName("ClearMm"); w.WriteValue(s.ClearMm);
            // [x0, y0, w0, dx1, dy1, w1, …] on one line: the first point absolute, the rest as changes (a stroke holds
            // hundreds of dabs a few metres apart).
            var sb = new StringBuilder("[");
            PointMm last = default;
            for (int i = 0; i < k.Dabs.Count; i++)
            {
                var d = k.Dabs[i];
                long x = i == 0 ? d.At.X : (long)d.At.X - last.X, y = i == 0 ? d.At.Y : (long)d.At.Y - last.Y;
                if (i > 0) sb.Append(", ");
                sb.Append(x.ToString(CultureInfo.InvariantCulture)).Append(", ").Append(y.ToString(CultureInfo.InvariantCulture))
                  .Append(", ").Append(d.WeightPermille.ToString(CultureInfo.InvariantCulture));
                last = d.At;
            }
            w.WritePropertyName("Dabs"); w.WriteRawValue(sb.Append(']').ToString());
            w.WriteEndObject();
        }

        static void WriteTrail(JsonWriter w, Trail t)
        {
            w.WriteStartObject();
            w.WritePropertyName("Id"); w.WriteValue(Hex(t.Id.Value));
            w.WritePropertyName("Name"); w.WriteValue(t.Name ?? "");
            w.WritePropertyName("Stage"); w.WriteValue(Words.Stage(t.Stage));
            w.WritePropertyName("Grading"); w.WriteValue(Words.Grading(t.Settings.Grading));
            w.WritePropertyName("Kind"); w.WriteValue(Words.Kind(t.Settings.Kind));
            w.WritePropertyName("Clearing"); w.WriteValue(Words.Clearing(t.Settings.Clearing));
            w.WritePropertyName("Head"); WriteOptPoint(w, t.Head);
            w.WritePropertyName("Tail"); WriteOptPoint(w, t.Tail);
            w.WritePropertyName("Posted"); WritePosted(w, t.Posted);   // v11 (TD-07)
            w.WritePropertyName("Switch"); w.WriteValue(Words.Switch(t.Switch));   // v16 (SN-20 v4)
            WriteGrooming(w, t.Grooming);                                          // v17 (SN-22 v4)
            w.WritePropertyName("Mowing"); w.WriteValue(Words.Mowing(t.Mowing));   // v18 (SN-37)
            WriteSnowmaking(w, t.Snowmaking);                                      // v20 (SM-02 v4)
            // v8 (sections finding 7): the clearing's rings, each [x0, y0, dx1, dy1, …] on one line, deltas from the point before.
            w.WritePropertyName("Outline");
            w.WriteStartArray();
            foreach (var ring in t.Shape.Rings) w.WriteRawValue(RingText(ring));
            w.WriteEndArray();
            w.WriteEndObject();
        }

        static void WritePosted(JsonWriter w, Domain.Measure.SlopeBands.Band? posted)
        {
            if (posted.HasValue) w.WriteValue(Words.Posted(posted.Value));
            else w.WriteNull();
        }

        static Domain.Measure.SlopeBands.Band? Posted(JObject o)
        {
            var t = Field(o, "Posted");
            if (t.Type == JTokenType.Null) return null;
            if (t.Type != JTokenType.String) throw new FormatException("'Posted' isn't text");
            return Words.Posted((string)t);
        }

        static string RingText(PointMm[] ring)
        {
            var sb = new StringBuilder("[");
            long x = 0, y = 0;
            for (int i = 0; i < ring.Length; i++)
            {
                if (i > 0) sb.Append(", ");
                long dx = ring[i].X - x, dy = ring[i].Y - y;
                sb.Append(dx.ToString(CultureInfo.InvariantCulture)).Append(", ").Append(dy.ToString(CultureInfo.InvariantCulture));
                x = ring[i].X;
                y = ring[i].Y;
            }
            return sb.Append(']').ToString();
        }

        /// <summary>A clearing as v8 writes it, for the v7 → v8 step.</summary>
        internal static JArray OutlineJson(TrailShape shape)
        {
            var rings = new JArray();
            foreach (var ring in shape.Rings) rings.Add(JArray.Parse(RingText(ring)));
            return rings;
        }

        static void WriteLift(JsonWriter w, Lift l)
        {
            w.WriteStartObject();
            w.WritePropertyName("Id"); w.WriteValue(Hex(l.Id.Value));
            w.WritePropertyName("Name"); w.WriteValue(l.Name ?? "");
            w.WritePropertyName("Stage"); w.WriteValue(Words.Stage(l.Stage));
            w.WritePropertyName("Catalog"); w.WriteValue(l.CatalogId ?? "");
            w.WritePropertyName("Bottom"); WritePoint(w, l.Bottom);
            w.WritePropertyName("Top"); WritePoint(w, l.Top);
            w.WritePropertyName("TowerMode"); w.WriteValue(Words.Mode(l.TowerMode));
            w.WritePropertyName("Stance"); w.WriteValue(Words.Stance(l.Stance));
            w.WritePropertyName("Towers");
            w.WriteStartArray();
            foreach (var t in l.Towers)
            {
                w.WriteStartObject();
                w.WritePropertyName("Id"); w.WriteValue(Hex(t.Id.Value));
                w.WritePropertyName("AlongMm"); w.WriteValue(t.AlongMm);
                w.WritePropertyName("HeightMm"); w.WriteValue(t.HeightMm);
                w.WritePropertyName("Kind"); w.WriteValue(Words.Kind(t.Kind));
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WritePropertyName("Levels");
            if (l.Levels is LiftLevels v)
            {
                w.WriteStartObject();
                w.WritePropertyName("BottomMm"); w.WriteValue(v.BottomMm);
                w.WritePropertyName("TopMm"); w.WriteValue(v.TopMm);
                w.WriteEndObject();
            }
            else w.WriteNull();
            w.WritePropertyName("Drive"); w.WriteValue(Words.Drive(l.Drive));   // v10 (LD9)
            w.WritePropertyName("Schedule"); w.WriteValue(Words.Schedule(l.Schedule));   // v12 (LO-09)
            w.WritePropertyName("Hours");   // v12 (LO-07 v2): the lift's own, or null for the resort's
            if (l.Hours is DayHours own) WriteHours(w, own);
            else w.WriteNull();
            w.WritePropertyName("Plate"); w.WriteValue(l.Plate);   // v13 (task 4.11 PR B)
            w.WriteEndObject();
        }

        static void WriteTiles(JsonWriter w, IReadOnlyList<TileRef> tiles)
        {
            w.WriteStartObject();
            w.WritePropertyName("TileMetres"); w.WriteValue(SaveFile.TileMetres);
            w.WritePropertyName("Tiles");
            w.WriteStartArray();
            foreach (var t in tiles)
            {
                w.WriteStartObject();
                w.WritePropertyName("Column"); w.WriteValue(t.Column);
                w.WritePropertyName("Row"); w.WriteValue(t.Row);
                w.WritePropertyName("Sha256"); w.WriteValue(t.Sha256);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }

        static void WritePoint(JsonWriter w, PointMm p) => w.WriteRawValue(Pair(p.X, p.Y));

        static void WriteOptPoint(JsonWriter w, PointMm? p)
        {
            if (p.HasValue) WritePoint(w, p.Value);
            else w.WriteNull();
        }

        static string Pair(int a, int b) => "[" + a.ToString(CultureInfo.InvariantCulture) + ", " + b.ToString(CultureInfo.InvariantCulture) + "]";
        static string Hex(ulong v) => v.ToString("x16", CultureInfo.InvariantCulture);

        // ---------- reading ----------

        /// <summary>
        /// Reads save.json's text: the version first (newer → <see cref="FormatTooNewException"/>), then everything but the
        /// tile bytes. Anything malformed throws <see cref="InvalidDataException"/>; nothing half-reads.
        /// </summary>
        public static SaveFile Read(string json, out List<TileRef> edits) => Read(json, out edits, out _);

        /// <summary>As <see cref="Read(string, out List{TileRef})"/>, with the settled ground's tiles (v21, BB36), or null when it's the edits'.</summary>
        public static SaveFile Read(string json, out List<TileRef> edits, out List<TileRef> settled)
        {
            JObject o;
            int from;
            try { o = SaveFile.Migrations.Upgrade(VersionedJson.Parse(json), out from); }
            catch (JsonException e) { throw new InvalidDataException("The save isn't readable JSON: " + e.Message, e); }
            catch (Exception e) when (e is FormatException || e is ArgumentException || e is InvalidCastException || e is OverflowException)
            {
                throw new InvalidDataException("The save is damaged: " + e.Message, e);
            }
            try
            {
                var save = new SaveFile
                {
                    MigratedFrom = from,
                    Name = Str(o, "Name"), Autosave = Bool(o, "Autosave"), SavedUtc = Str(o, "SavedUtc"),
                    GameVersion = Str(o, "GameVersion"), PackageId = Str(o, "PackageId"), HeightsSha256 = Str(o, "HeightsSha256"),
                    Design = ReadDesign(Obj(o, "Design")),
                    Sim = ReadSim(Field(o, "Sim")),
                };
                edits = ReadTiles(Obj(o, "Edits"));
                var s = Field(o, "Settled");
                settled = s.Type == JTokenType.Null ? null : ReadTiles(AsObj(s));
                save.SettledLanes = ReadLanes(Field(o, "SettledLanes"));
                return save;
            }
            catch (Exception e) when (e is FormatException || e is ArgumentException || e is InvalidCastException || e is OverflowException || e is JsonException)
            {
                throw new InvalidDataException("The save is damaged: " + e.Message, e);
            }
        }

        /// <summary>Load Area's line for a save, without decoding the design: name, autosave, time and counts.</summary>
        public static SaveSummary Summary(string json)
        {
            JObject o;
            // Up to v7 only: the counts need no v8 outline, and converting every trail's strokes would slow the list.
            try { o = SaveFile.Migrations.Upgrade(VersionedJson.Parse(json), out _, 7); }
            catch (JsonException e) { throw new InvalidDataException("The save isn't readable JSON: " + e.Message, e); }
            try
            {
                var d = Obj(o, "Design");
                return new SaveSummary
                {
                    Name = Str(o, "Name"), Autosave = Bool(o, "Autosave"), SavedUtc = Str(o, "SavedUtc"),
                    Trails = TrailCount(d), Lifts = Arr(d, "Lifts").Count,
                };
            }
            catch (Exception e) when (e is FormatException || e is InvalidCastException || e is JsonException)
            {
                throw new InvalidDataException("The save is damaged: " + e.Message, e);
            }
        }

        /// <summary>
        /// Trails as Load Area counts them (NT43): the shaped trails, plus every run in none of them (the leftovers of a run
        /// partly in one are counted with it; the game's own count comes from the nodes).
        /// </summary>
        static int TrailCount(JObject d)
        {
            var shaped = new HashSet<string>();
            int lines = 0;
            foreach (var line in Arr(d, "TrailLines"))
            {
                lines++;
                foreach (var sp in Arr(AsObj(line), "Spans")) shaped.Add(Str(AsObj(sp), "Piece"));
            }
            int n = lines;
            foreach (var t in Arr(d, "Trails")) if (!shaped.Contains(Str(AsObj(t), "Id"))) n++;
            return n;
        }

        static DesignDocument ReadDesign(JObject d)
        {
            int shape = Int(d, "Shape");
            if (shape != DesignDocument.ShapeVersion) throw new FormatException($"design shape {shape} isn't readable here");
            ulong seed = HexValue(Str(d, "Seed"));
            long next = Long(d, "NextOrdinal");
            var trails = new List<Trail>();
            foreach (var t in Arr(d, "Trails")) trails.Add(ReadTrail(AsObj(t)));
            var lifts = new List<Lift>();
            foreach (var l in Arr(d, "Lifts")) lifts.Add(ReadLift(AsObj(l)));
            var areas = new List<AreaRecord>();
            foreach (var a in Arr(d, "Areas"))
            {
                var ao = AsObj(a);
                var ends = new List<AreaEnd>();
                foreach (var e in Arr(ao, "Ends"))
                {
                    var eo = AsObj(e);
                    string end = Str(eo, "End");
                    if (end != "bottom" && end != "top") throw new FormatException($"'{end}' isn't a lift end");
                    ends.Add(new AreaEnd(new LiftId(HexValue(Str(eo, "Lift"))), end == "bottom"));
                }
                areas.Add(new AreaRecord(new AreaId(HexValue(Str(ao, "Id"))), Str(ao, "Name"), ends));
            }
            var strokes = new List<TerrainStroke>();
            foreach (var k in Arr(d, "Strokes")) strokes.Add(ReadStroke(AsObj(k)));
            var lines = new List<TrailLine>();
            foreach (var l in Arr(d, "TrailLines"))
            {
                var lo = AsObj(l);
                var spans = new List<Span>();
                foreach (var s in Arr(lo, "Spans"))
                {
                    var so = AsObj(s);
                    spans.Add(new Span(new TrailId(HexValue(Str(so, "Piece"))), ReadAnchor(Obj(so, "From")), ReadAnchor(Obj(so, "To")), Int(so, "FromMm"), Int(so, "ToMm")));
                }
                lines.Add(new TrailLine(new TrailLineId(HexValue(Str(lo, "Id"))), Str(lo, "Name"), spans, Posted(lo), Words.Switch(Str(lo, "Switch")), ReadGrooming(lo), Words.Mowing(Str(lo, "Mowing")), ReadSnowmaking(lo)));
            }
            var cuts = new List<TrailCut>();
            foreach (var c in Arr(d, "Cuts")) { var co = AsObj(c); cuts.Add(new TrailCut(new TrailId(HexValue(Str(co, "Piece"))), Point(co, "At"))); }
            ReadWater(d, out var ponds, out var dams, out var lakes, out var streams);   // v14 (task 4.14)
            return DesignDocument.From(seed, next, trails, lifts, strokes, areas, lines, cuts, ReadHours(Obj(d, "Hours")), ponds, dams, lakes, streams,
                ReadSnow(d), ReadFleet(d), ReadBuildings(d));   // v15 (task 4.15), v17 (task 4.25), v19 (task 4.32)
        }

        static SimSidecarRef? ReadSim(JToken t)
        {
            if (t.Type == JTokenType.Null) return null;
            var o = AsObj(t);
            int version = Int(o, "SidecarVersion");
            string sha = Str(o, "Sha256");
            if (version < 1) throw new FormatException("the simulation sidecar's version isn't valid");
            if (sha.Length != 64) throw new FormatException("the simulation sidecar's hash isn't a SHA-256");
            foreach (char c in sha) if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f')) throw new FormatException("the simulation sidecar's hash isn't lowercase hex");
            return new SimSidecarRef(version, sha);
        }

        static TerrainStroke ReadStroke(JObject k)
        {
            var settings = new BrushSettings(Words.Brush(Str(k, "Kind")), Int(k, "RadiusMm"), Int(k, "FalloffPermille"), Int(k, "StepMm"),
                Int(k, "StrengthPermille"), Int(k, "TargetMm"), Int(k, "StartMm"), Point(k, "StartAt"), Point(k, "TargetAt"), Int(k, "LimitMm"), Int(k, "ClearMm"));
            var flat = Arr(k, "Dabs");
            if (flat.Count % 3 != 0) throw new FormatException("a stroke's dabs aren't triples");
            if (flat.Count / 3 > DesignRules.MaxDabsPerStroke) throw new FormatException("a stroke has too many dabs");
            var dabs = new BrushDab[flat.Count / 3];
            long x = 0, y = 0;
            for (int i = 0; i < dabs.Length; i++)
            {
                x = i == 0 ? IntOf(flat[0]) : checked(x + IntOf(flat[3 * i]));
                y = i == 0 ? IntOf(flat[1]) : checked(y + IntOf(flat[3 * i + 1]));
                dabs[i] = new BrushDab(new PointMm(checked((int)x), checked((int)y)), IntOf(flat[3 * i + 2]));
            }
            return new TerrainStroke(new TerrainStrokeId(HexValue(Str(k, "Id"))), settings, dabs);
        }

        static Trail ReadTrail(JObject t)
        {
            var rings = new List<PointMm[]>();
            foreach (var r in Arr(t, "Outline"))
            {
                if (!(r is JArray flat)) throw new FormatException("a ring isn't a list of numbers");
                if (flat.Count % 2 != 0) throw new FormatException("a ring has an odd number of coordinates");
                if (flat.Count / 2 > DesignRules.MaxShapePoints || rings.Count >= DesignRules.MaxShapeRings) throw new FormatException("a trail's outline is too detailed");
                var ring = new PointMm[flat.Count / 2];
                long x = 0, y = 0;
                for (int i = 0; i < ring.Length; i++)
                {
                    x = checked(x + IntOf(flat[2 * i]));
                    y = checked(y + IntOf(flat[2 * i + 1]));
                    ring[i] = new PointMm(checked((int)x), checked((int)y));
                }
                rings.Add(ring);
            }
            var settings = new TrailSettings(Words.Grading(Str(t, "Grading")), Words.Kind(Str(t, "Kind")), Words.Clearing(Str(t, "Clearing")));
            return new Trail(new TrailId(HexValue(Str(t, "Id"))), Str(t, "Name"), Words.Stage(Str(t, "Stage")), settings, TrailShape.FromRings(rings),
                OptPoint(t, "Head"), OptPoint(t, "Tail"), Posted(t), Words.Switch(Str(t, "Switch")), ReadGrooming(t), Words.Mowing(Str(t, "Mowing")), ReadSnowmaking(t));
        }

        /// <summary>A v7 trail's "Parts" (strokes and cuts), read once by the v7 → v8 step.</summary>
        internal static List<FootprintPart> ReadParts(JObject t)
        {
            var parts = new List<FootprintPart>();
            foreach (var p in Arr(t, "Parts"))
            {
                var po = AsObj(p);
                var strokes = new List<Stroke>();
                foreach (var s in Arr(po, "Strokes"))
                {
                    var so = AsObj(s);
                    var flat = Arr(so, "Points");
                    if (flat.Count % 2 != 0) throw new FormatException("a stroke has an odd number of coordinates");
                    var points = new PointMm[flat.Count / 2];
                    for (int i = 0; i < points.Length; i++) points[i] = new PointMm(IntOf(flat[2 * i]), IntOf(flat[2 * i + 1]));
                    strokes.Add(new Stroke(Int(so, "WidthMm"), Bool(so, "Erase"), points));
                }
                var cuts = new List<Cut>();
                foreach (var c in Arr(po, "Cuts"))
                {
                    var co = AsObj(c);
                    var dir = Arr(co, "Dir");
                    if (dir.Count != 2) throw new FormatException("a cut's direction isn't two numbers");
                    cuts.Add(new Cut(Point(co, "At"), IntOf(dir[0]), IntOf(dir[1]), Bool(co, "KeepAhead")));
                }
                parts.Add(new FootprintPart(strokes, cuts));
            }
            return parts;
        }

        static Lift ReadLift(JObject l)
        {
            var towers = new List<Tower>();
            foreach (var x in Arr(l, "Towers"))
            {
                var to = AsObj(x);
                towers.Add(new Tower(new TowerId(HexValue(Str(to, "Id"))), Int(to, "AlongMm"), Int(to, "HeightMm"), Words.TowerKind(Str(to, "Kind"))));
            }
            return new Lift(new LiftId(HexValue(Str(l, "Id"))), Str(l, "Name"), Words.Stage(Str(l, "Stage")), Str(l, "Catalog"),
                Point(l, "Bottom"), Point(l, "Top"), Words.Mode(Str(l, "TowerMode")), Words.Stance(Str(l, "Stance")), towers, Levels(l),
                Words.Drive(Str(l, "Drive")), Words.Schedule(Str(l, "Schedule")), OwnHours(l), Str(l, "Plate"));
        }

        static DayHours? OwnHours(JObject l)
        {
            var t = Field(l, "Hours");
            return t.Type == JTokenType.Null ? (DayHours?)null : ReadHours(AsObj(t));
        }

        static LiftLevels? Levels(JObject l)
        {
            var t = Field(l, "Levels");
            if (t.Type == JTokenType.Null) return null;
            var o = AsObj(t);
            return new LiftLevels(Int(o, "BottomMm"), Int(o, "TopMm"));
        }

        static List<SettledLane> ReadLanes(JToken t)
        {
            if (t.Type == JTokenType.Null) return null;
            var list = new List<SettledLane>();
            foreach (var l in t as JArray ?? throw new FormatException("'SettledLanes' isn't a list"))
            {
                var lo = AsObj(l);
                int half = Int(lo, "HalfMm");
                if (half <= 0) throw new FormatException("a settled lane has no width");
                list.Add(new SettledLane(Point(lo, "Bottom"), Point(lo, "Top"), half));
            }
            return list;
        }

        static List<TileRef> ReadTiles(JObject o)
        {
            int size = Int(o, "TileMetres");
            if (size != SaveFile.TileMetres) throw new FormatException($"tiles of {size} m aren't readable here");
            var list = new List<TileRef>();
            var seen = new HashSet<long>();
            foreach (var t in Arr(o, "Tiles"))
            {
                var to = AsObj(t);
                var r = new TileRef(Int(to, "Column"), Int(to, "Row"), Str(to, "Sha256"));
                if (!SaveTileFile.IsHash(r.Sha256)) throw new FormatException("a tile's hash isn't 64 hex digits");
                if (!seen.Add(((long)r.Row << 32) | (uint)r.Column)) throw new FormatException("a tile is listed twice");
                list.Add(r);
            }
            return list;
        }

        // Strict accessors: a missing or mistyped field is damage, never a default.

        static JToken Field(JObject o, string name) => o[name] ?? throw new FormatException($"'{name}' is missing");
        static JObject Obj(JObject o, string name) => AsObj(Field(o, name));
        static JObject AsObj(JToken t) => t as JObject ?? throw new FormatException("an object was expected");
        static JArray Arr(JObject o, string name) => Field(o, name) as JArray ?? throw new FormatException($"'{name}' isn't a list");

        static string Str(JObject o, string name)
        {
            var t = Field(o, name);
            if (t.Type != JTokenType.String) throw new FormatException($"'{name}' isn't text");
            return (string)t;
        }

        static bool Bool(JObject o, string name)
        {
            var t = Field(o, name);
            if (t.Type != JTokenType.Boolean) throw new FormatException($"'{name}' isn't true or false");
            return (bool)t;
        }

        static long Long(JObject o, string name)
        {
            var t = Field(o, name);
            if (t.Type != JTokenType.Integer) throw new FormatException($"'{name}' isn't a whole number");
            return (long)t;
        }

        static int Int(JObject o, string name) => checked((int)Long(o, name));

        static int IntOf(JToken t)
        {
            if (t.Type != JTokenType.Integer) throw new FormatException("a coordinate isn't a whole number");
            return checked((int)(long)t);
        }

        static PointMm Point(JObject o, string name)
        {
            var a = Arr(o, name);
            if (a.Count != 2) throw new FormatException($"'{name}' isn't a point");
            return new PointMm(IntOf(a[0]), IntOf(a[1]));
        }

        static PointMm? OptPoint(JObject o, string name) => Field(o, name).Type == JTokenType.Null ? (PointMm?)null : Point(o, name);

        static ulong HexValue(string s)
        {
            if (s.Length != 16) throw new FormatException($"'{s}' isn't a 16-digit hex id");
            foreach (char c in s) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) throw new FormatException($"'{s}' isn't a 16-digit hex id");
            return ulong.Parse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        }

        /// <summary>The frozen words for each enum, both ways.</summary>
        static class Words
        {
            // v18 (SN-37): a trail's mowing.
            public static string Mowing(TrailMowing v) => v == TrailMowing.Off ? "off" : v == TrailMowing.EveryAutumn ? "every-autumn" : throw Bad(v);
            public static TrailMowing Mowing(string s) => s == "off" ? TrailMowing.Off : s == "every-autumn" ? TrailMowing.EveryAutumn : throw Unknown(s);
            // v17 (SN-22 v4, GO-01): a trail's grooming setting and priority; a groomer's model and drive.
            public static string Groom(GroomSetting v) => v switch
            {
                GroomSetting.Default => "default", GroomSetting.Autopilot => "autopilot", GroomSetting.EveryNight => "every-night",
                GroomSetting.UnlessSnowing => "unless-snowing", GroomSetting.WhenOrdered => "when-ordered", GroomSetting.Never => "never", _ => throw Bad(v),
            };
            public static GroomSetting Groom(string s) => s switch
            {
                "default" => GroomSetting.Default, "autopilot" => GroomSetting.Autopilot, "every-night" => GroomSetting.EveryNight,
                "unless-snowing" => GroomSetting.UnlessSnowing, "when-ordered" => GroomSetting.WhenOrdered, "never" => GroomSetting.Never, _ => throw Unknown(s),
            };
            public static string Priority(GroomPriority v) => v == GroomPriority.Normal ? "normal" : v == GroomPriority.High ? "high" : v == GroomPriority.Low ? "low" : throw Bad(v);
            public static GroomPriority Priority(string s) => s == "normal" ? GroomPriority.Normal : s == "high" ? GroomPriority.High : s == "low" ? GroomPriority.Low : throw Unknown(s);
            public static string Model(GroomerModel v) => v switch
            {
                GroomerModel.S400 => "400", GroomerModel.S400W => "400w", GroomerModel.S800 => "800", GroomerModel.S800W => "800w", _ => throw Bad(v),
            };
            public static GroomerModel Model(string s) => s switch
            {
                "400" => GroomerModel.S400, "400w" => GroomerModel.S400W, "800" => GroomerModel.S800, "800w" => GroomerModel.S800W, _ => throw Unknown(s),
            };
            public static string GroomDrive(GroomerDrive v) => v == GroomerDrive.Diesel ? "diesel" : v == GroomerDrive.Hybrid ? "hybrid" : v == GroomerDrive.Electric ? "electric" : throw Bad(v);
            public static GroomerDrive GroomDrive(string s) => s == "diesel" ? GroomerDrive.Diesel : s == "hybrid" ? GroomerDrive.Hybrid : s == "electric" ? GroomerDrive.Electric : throw Unknown(s);
            // v16 (SN-20 v4): a trail's Open / Closed / Auto switch.
            public static string Switch(TrailSwitch v) => v == TrailSwitch.Auto ? "auto" : v == TrailSwitch.Open ? "open" : v == TrailSwitch.Closed ? "closed" : throw Bad(v);
            public static TrailSwitch Switch(string s) => s == "auto" ? TrailSwitch.Auto : s == "open" ? TrailSwitch.Open : s == "closed" ? TrailSwitch.Closed : throw Unknown(s);
            public static string Stage(WorkStage v) => v == WorkStage.Plan ? "plan" : v == WorkStage.Built ? "built" : throw Bad(v);
            public static WorkStage Stage(string s) => s == "plan" ? WorkStage.Plan : s == "built" ? WorkStage.Built : throw Unknown(s);
            public static string Grading(TrailGrading v) => v == TrailGrading.Graded ? "graded" : v == TrailGrading.Natural ? "natural" : throw Bad(v);
            public static TrailGrading Grading(string s) => s == "graded" ? TrailGrading.Graded : s == "natural" ? TrailGrading.Natural : throw Unknown(s);

            public static string Kind(TrailKind v) => v switch { TrailKind.Run => "run", TrailKind.Glade => "glade", TrailKind.Zone => "zone", _ => throw Bad(v) };
            public static TrailKind Kind(string s) => s switch { "run" => TrailKind.Run, "glade" => TrailKind.Glade, "zone" => TrailKind.Zone, _ => throw Unknown(s) };

            public static string Posted(Domain.Measure.SlopeBands.Band v) => v switch
            {
                Domain.Measure.SlopeBands.Band.Green => "green", Domain.Measure.SlopeBands.Band.Blue => "blue",
                Domain.Measure.SlopeBands.Band.Black => "black", Domain.Measure.SlopeBands.Band.DoubleBlack => "double-black", _ => throw Bad(v),
            };
            public static Domain.Measure.SlopeBands.Band Posted(string s) => s switch
            {
                "green" => Domain.Measure.SlopeBands.Band.Green, "blue" => Domain.Measure.SlopeBands.Band.Blue,
                "black" => Domain.Measure.SlopeBands.Band.Black, "double-black" => Domain.Measure.SlopeBands.Band.DoubleBlack, _ => throw Unknown(s),
            };

            public static string Clearing(TrailClearing v) => v switch { TrailClearing.Clear => "clear", TrailClearing.Thin => "thin", TrailClearing.None => "none", _ => throw Bad(v) };
            public static TrailClearing Clearing(string s) => s switch { "clear" => TrailClearing.Clear, "thin" => TrailClearing.Thin, "none" => TrailClearing.None, _ => throw Unknown(s) };

            public static string Mode(TowerMode v) => v == TowerMode.Automatic ? "automatic" : v == TowerMode.ByHand ? "by-hand" : throw Bad(v);
            public static TowerMode Mode(string s) => s == "automatic" ? TowerMode.Automatic : s == "by-hand" ? TowerMode.ByHand : throw Unknown(s);
            public static string Drive(LiftDrive v) => v == LiftDrive.Top ? "top" : v == LiftDrive.Bottom ? "bottom" : throw Bad(v);
            public static LiftDrive Drive(string s) => s == "top" ? LiftDrive.Top : s == "bottom" ? LiftDrive.Bottom : throw Unknown(s);
            public static string Schedule(LiftSchedule v) => v == LiftSchedule.Daily ? "daily" : v == LiftSchedule.PeakDays ? "peak-days" : throw Bad(v);
            public static LiftSchedule Schedule(string s) => s == "daily" ? LiftSchedule.Daily : s == "peak-days" ? LiftSchedule.PeakDays : throw Unknown(s);
            public static string Stance(TowerStance v) => v == TowerStance.Plumb ? "plumb" : v == TowerStance.Leaned ? "leaned" : throw Bad(v);
            public static TowerStance Stance(string s) => s == "plumb" ? TowerStance.Plumb : s == "leaned" ? TowerStance.Leaned : throw Unknown(s);
            public static string Kind(TowerKind v) => v switch
            {
                Domain.Design.TowerKind.Auto => "auto", Domain.Design.TowerKind.Support => "support",
                Domain.Design.TowerKind.HoldDown => "hold-down", Domain.Design.TowerKind.Combination => "combination", _ => throw Bad(v),
            };
            public static TowerKind TowerKind(string s) => s switch
            {
                "auto" => Domain.Design.TowerKind.Auto, "support" => Domain.Design.TowerKind.Support,
                "hold-down" => Domain.Design.TowerKind.HoldDown, "combination" => Domain.Design.TowerKind.Combination, _ => throw Unknown(s),
            };

            public static string Brush(BrushKind v) => v switch
            {
                BrushKind.Raise => "raise", BrushKind.Lower => "lower", BrushKind.Flatten => "flatten", BrushKind.Smooth => "smooth",
                BrushKind.Slope => "slope", _ => throw Bad(v),
            };
            public static BrushKind Brush(string s) => s switch
            {
                "raise" => BrushKind.Raise, "lower" => BrushKind.Lower, "flatten" => BrushKind.Flatten, "smooth" => BrushKind.Smooth,
                "slope" => BrushKind.Slope, _ => throw Unknown(s),
            };

            static Exception Bad(object v) => new ArgumentException($"{v.GetType().Name} {v} has no saved word.");
            static Exception Unknown(string s) => new FormatException($"'{s}' isn't a known value");
        }
    }
}
