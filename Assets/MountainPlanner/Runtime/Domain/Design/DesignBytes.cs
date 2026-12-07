using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace MountainPlanner.Domain.Design
{
    /// <summary>
    /// The document's canonical bytes (owner ruling P3-03 Q4): a little-endian binary form of shape version
    /// <see cref="DesignDocument.ShapeVersion"/>, written in ID order. Equal documents give equal bytes, so goldens and
    /// undo checks compare these (SH-04). It is not the save file: task 04 picks that encoding and freezes it.
    /// </summary>
    public static partial class DesignBytes
    {
        static readonly byte[] Magic = { (byte)'M', (byte)'P', (byte)'D', (byte)'S' };

        public static byte[] Encode(DesignDocument doc)
        {
            var w = new Writer();
            w.Bytes(Magic);
            w.U16(DesignDocument.ShapeVersion);
            w.U64(doc.Seed);
            w.I64(doc.NextOrdinal);
            w.I32(doc.Trails.Count);
            foreach (var t in doc.Trails) WriteTrail(w, t);
            w.I32(doc.Lifts.Count);
            foreach (var l in doc.Lifts) WriteLift(w, l);
            // Shape 4 (task 15): the terrain strokes; shape 9 (BR22) adds each one's clearing depth.
            w.I32(doc.Strokes.Count);
            foreach (var k in doc.Strokes) WriteStroke(w, k);
            w.I32(doc.Areas.Count);   // shape 5 (NW-15)
            foreach (var a in doc.Areas)
            {
                w.U64(a.Id.Value);
                w.Str(a.Name);
                w.I32(a.Ends.Count);
                foreach (var e in a.Ends)
                {
                    w.U64(e.Lift.Value);
                    w.U8(e.Bottom ? (byte)1 : (byte)0);
                }
            }
            w.I32(doc.Lines.Count);   // shape 7 (NT43): the trails the player shaped, as spans of runs
            foreach (var line in doc.Lines)
            {
                w.U64(line.Id.Value);
                w.Str(line.Name);
                w.I32(line.Spans.Count);
                foreach (var sp in line.Spans)
                {
                    w.U64(sp.Piece.Value);
                    WriteAnchor(w, sp.From);
                    WriteAnchor(w, sp.To);
                    w.I32(sp.FromMm);
                    w.I32(sp.ToMm);
                }
                w.U8(PostedByte(line.Posted));   // shape 11 (TD-07)
                w.U8((byte)line.Switch);         // shape 16 (SN-20 v4)
                WriteGrooming(w, line.Grooming); // shape 17 (SN-22 v4)
                w.U8((byte)line.Mowing);         // shape 18 (SN-37)
                WriteSnowmaking(w, line.Snowmaking); // shape 20 (SM-02 v4)
            }
            w.I32(doc.Cuts.Count);    // shape 7 (NT45): the points cut on runs
            foreach (var c in doc.Cuts)
            {
                w.U64(c.Piece.Value);
                w.Point(c.At);
            }
            WriteHours(w, doc.Hours);   // shape 12 (LO-07 v2): the resort's hours
            WriteWater(w, doc);         // shape 14 (task 4.14): ponds, dams and lake sources
            WriteSnow(w, doc.Snow);     // shape 15 (task 4.15): the snowmaking network
            WriteFleet(w, doc.Grooming);   // shape 17 (task 4.25): the groomers and crew pins
            WriteBuildings(w, doc);        // shape 19 (task 4.32): the placed buildings
            return w.ToArray();
        }

        static void WriteAnchor(Writer w, Anchor a)
        {
            w.U8((byte)a.Kind);
            w.U64(a.Other);
            w.U8(a.End ? (byte)1 : (byte)0);
            w.I32(a.K);
            w.Point(a.At);
        }

        static Anchor ReadAnchor(Reader r) => Anchor.Of((AnchorKind)r.U8(), r.U64(), r.Bool(), r.I32(), r.Point());   // left to right

        /// <summary>One trail's bytes, for comparing trails (NW-10's split-then-join test).</summary>
        public static byte[] Encode(Trail trail)
        {
            var w = new Writer();
            WriteTrail(w, trail);
            return w.ToArray();
        }

        /// <summary>One lift's bytes, for comparing lifts (an edit that changes nothing).</summary>
        public static byte[] Encode(Lift lift)
        {
            var w = new Writer();
            WriteLift(w, lift);
            return w.ToArray();
        }

        public static bool Same(Lift a, Lift b) => Same(Encode(a), Encode(b));

        /// <summary>Reads <see cref="Encode(DesignDocument)"/>'s bytes back; anything malformed throws <see cref="FormatException"/>.</summary>
        public static DesignDocument Decode(byte[] bytes)
        {
            var r = new Reader(bytes);
            for (int i = 0; i < Magic.Length; i++) if (r.U8() != Magic[i]) throw new FormatException("Not a design document.");
            int version = r.U16();
            if (version != DesignDocument.ShapeVersion) throw new FormatException($"Design shape {version} isn't readable here (this build reads {DesignDocument.ShapeVersion}).");
            ulong seed = r.U64();
            long next = r.I64();
            var trails = new Trail[r.Count(1 << 20)];
            for (int i = 0; i < trails.Length; i++) trails[i] = ReadTrail(r);
            var lifts = new Lift[r.Count(1 << 20)];
            for (int i = 0; i < lifts.Length; i++) lifts[i] = ReadLift(r);
            var strokes = new TerrainStroke[r.Count(DesignRules.MaxStrokes)];
            for (int i = 0; i < strokes.Length; i++) strokes[i] = ReadStroke(r);
            var areas = new AreaRecord[r.Count(1 << 16)];
            for (int i = 0; i < areas.Length; i++)
            {
                var id = new AreaId(r.U64());
                string name = r.Str();
                var ends = new AreaEnd[r.Count(1 << 16)];
                for (int k = 0; k < ends.Length; k++) ends[k] = new AreaEnd(new LiftId(r.U64()), r.U8() != 0);
                areas[i] = new AreaRecord(id, name, ends);
            }
            var lines = new TrailLine[r.Count(1 << 20)];
            for (int i = 0; i < lines.Length; i++)
            {
                var id = new TrailLineId(r.U64());
                string name = r.Str();
                var spans = new Span[r.Count(4096)];
                for (int k = 0; k < spans.Length; k++)
                {
                    var piece = new TrailId(r.U64());
                    var from = ReadAnchor(r);
                    var to = ReadAnchor(r);
                    spans[k] = new Span(piece, from, to, r.I32(), r.I32());
                }
                var posted = ReadPosted(r);
                var sw = ReadSwitch(r);
                lines[i] = new TrailLine(id, name, spans, posted, sw, ReadGrooming(r), ReadMowing(r), ReadSnowmaking(r));
            }
            var cuts = new TrailCut[r.Count(1 << 20)];
            for (int i = 0; i < cuts.Length; i++) cuts[i] = new TrailCut(new TrailId(r.U64()), r.Point());
            var hours = ReadHours(r);   // shape 12
            ReadWater(r, out var ponds, out var dams, out var lakes, out var streams);   // shape 14
            var snow = ReadSnow(r);   // shape 15
            var fleet = ReadFleet(r);   // shape 17
            var buildings = ReadBuildings(r);   // shape 19
            if (!r.AtEnd) throw new FormatException("Trailing bytes after the design document.");
            var doc = DesignDocument.From(seed, next, trails, lifts, strokes, areas, lines, cuts, hours, ponds, dams, lakes, streams, snow, fleet, buildings);
            // Canonical means written in order: a reordered file is not this format.
            if (!Same(Encode(doc), bytes)) throw new FormatException("The design document isn't in canonical order.");
            return doc;
        }

        // Shape 14 (task 4.14): each pond's ring, pool, dig, spring, fill and start; each dam's line, pool, water side,
        // spillway, stream and start; each lake record's lake, name, depth and source; each stream record's way, name and width.
        static void WriteWater(Writer w, DesignDocument doc)
        {
            w.I32(doc.Ponds.Count);
            foreach (var p in doc.Ponds)
            {
                w.U64(p.Id.Value);
                w.Str(p.Name);
                w.I32(p.Ring.Count);
                foreach (var q in p.Ring) w.Point(q);
                w.I32(p.FullPoolMm);
                w.I32(p.ExcavationMm);
                w.I32(p.SpringGpm);
                w.U8((byte)p.Fill);
                w.U8(p.StartsEmpty ? (byte)1 : (byte)0);
            }
            w.I32(doc.Dams.Count);
            foreach (var d in doc.Dams)
            {
                w.U64(d.Id.Value);
                w.Str(d.Name);
                w.Point(d.BankA);
                w.Point(d.BankB);
                w.I32(d.FullPoolMm);
                w.U8(d.UpstreamLeft ? (byte)1 : (byte)0);
                w.U8((byte)d.Spill);
                w.U64(d.StreamWay);
                w.U8(d.StartsEmpty ? (byte)1 : (byte)0);
            }
            w.I32(doc.Lakes.Count);
            foreach (var s in doc.Lakes)
            {
                w.U64(s.Lake);
                w.Str(s.Name);
                w.I32(s.DepthTenthsFt);
                w.U8(s.Source ? (byte)1 : (byte)0);
            }
            w.I32(doc.Streams.Count);
            foreach (var s in doc.Streams)
            {
                w.U64(s.Way);
                w.Str(s.Name);
                w.I32(s.WidthCm);
            }
        }

        static void ReadWater(Reader r, out Pond[] ponds, out Dam[] dams, out LakeRecord[] lakes, out StreamRecord[] streams)
        {
            ponds = new Pond[r.Count(PondRules.MaxWater)];
            for (int i = 0; i < ponds.Length; i++)
            {
                var id = new PondId(r.U64());
                string name = r.Str();
                var ring = new PointMm[r.Count(PondRules.MaxRingPoints)];
                for (int k = 0; k < ring.Length; k++) ring[k] = r.Point();
                int pool = r.I32(), dig = r.I32(), spring = r.I32();   // left to right
                var fill = (PondFill)r.U8();
                bool empty = r.Bool();
                ponds[i] = new Pond(id, name, ring, pool, dig, spring, fill, empty);
            }
            dams = new Dam[r.Count(PondRules.MaxWater)];
            for (int i = 0; i < dams.Length; i++)
            {
                var id = new DamId(r.U64());
                string name = r.Str();
                var a = r.Point();
                var b = r.Point();
                int pool = r.I32();
                bool left = r.Bool();
                var spill = (SpillBank)r.U8();
                ulong way = r.U64();
                bool empty = r.Bool();
                dams[i] = new Dam(id, name, a, b, pool, left, spill, way, empty);
            }
            lakes = new LakeRecord[r.Count(1 << 16)];
            for (int i = 0; i < lakes.Length; i++)
            {
                ulong lake = r.U64();
                string name = r.Str();
                int depth = r.I32();
                lakes[i] = new LakeRecord(lake, name, depth, r.Bool());
            }
            streams = new StreamRecord[r.Count(1 << 16)];
            for (int i = 0; i < streams.Length; i++)
            {
                ulong way = r.U64();
                string name = r.Str();
                streams[i] = new StreamRecord(way, name, r.I32());
            }
        }

        public static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        static void WriteTrail(Writer w, Trail t)
        {
            w.U64(t.Id.Value);
            w.Str(t.Name);
            w.U8((byte)t.Stage);
            w.U8((byte)t.Settings.Grading);
            w.U8((byte)t.Settings.Kind);
            w.U8((byte)t.Settings.Clearing);
            w.OptPoint(t.Head);
            w.OptPoint(t.Tail);
            // Shape 8 (sections finding 7): the clearing's rings, each its points in order.
            w.I32(t.Shape.Rings.Count);
            foreach (var ring in t.Shape.Rings)
            {
                w.I32(ring.Length);
                foreach (var p in ring) w.Point(p);
            }
            w.U8(PostedByte(t.Posted));   // shape 11 (TD-07)
            w.U8((byte)t.Switch);         // shape 16 (SN-20 v4)
            WriteGrooming(w, t.Grooming); // shape 17 (SN-22 v4)
            w.U8((byte)t.Mowing);         // shape 18 (SN-37)
            WriteSnowmaking(w, t.Snowmaking); // shape 20 (SM-02 v4)
        }

        // TD-07: 0 not posted, else the band + 1.
        static byte PostedByte(Measure.SlopeBands.Band? posted) => posted.HasValue ? (byte)((int)posted.Value + 1) : (byte)0;

        static Measure.SlopeBands.Band? ReadPosted(Reader r)
        {
            byte b = r.U8();
            if (b > 4) throw new FormatException("A trail's posted rating isn't one this build knows.");
            return b == 0 ? (Measure.SlopeBands.Band?)null : (Measure.SlopeBands.Band)(b - 1);
        }

        // SN-20 v4 (shape 16): Auto 0, Open 1, Closed 2.
        static TrailSwitch ReadSwitch(Reader r)
        {
            byte b = r.U8();
            if (b > (byte)TrailSwitch.Closed) throw new FormatException("A trail's Open / Closed / Auto switch isn't one this build knows.");
            return (TrailSwitch)b;
        }

        // Shape 18 (SN-37): Off 0, Every autumn 1.
        static TrailMowing ReadMowing(Reader r)
        {
            var m = (TrailMowing)r.U8();
            if (DesignRules.MowingProblem(m) != null) throw new FormatException("A trail's mowing isn't one this build knows.");
            return m;
        }

        // Shape 20 (SM-02 v4): a trail's snowmaking: Make (0 off, 1 on), priority 1-5, target inches.
        static void WriteSnowmaking(Writer w, TrailSnowmaking s) { w.U8(s.Make ? (byte)1 : (byte)0); w.U8(s.Priority); w.U8(s.TargetIn); }

        static TrailSnowmaking ReadSnowmaking(Reader r)
        {
            byte make = r.U8();
            var s = new TrailSnowmaking(make == 1, r.U8(), r.U8());
            if (make > 1 || DesignRules.SnowmakingProblem(s) != null) throw new FormatException("A trail's snowmaking isn't one this build knows.");
            return s;
        }

        // Shape 17 (SN-22 v4): a trail's grooming setting, then its priority.
        static void WriteGrooming(Writer w, TrailGrooming g) { w.U8((byte)g.Setting); w.U8((byte)g.Priority); }

        static TrailGrooming ReadGrooming(Reader r)
        {
            var s = (GroomSetting)r.U8();
            var p = (GroomPriority)r.U8();
            if (!TrailGrooming.Valid(s) || !TrailGrooming.Valid(p)) throw new FormatException("A trail's grooming isn't one this build knows.");
            return new TrailGrooming(s, p);
        }

        // Shape 17 (GO-01, GO-05): the groomers in number order (number, model, drive, tiller), then the three crew pins
        // (swing, night, day; -1 Autopilot).
        // Shape 19 (task 4.32, BP-01): each placed building's ID, kind, name, centre, bearing and level offset (BF2), in ID order.
        static void WriteBuildings(Writer w, DesignDocument doc)
        {
            w.I32(doc.Buildings.Count);
            foreach (var b in doc.Buildings)
            {
                w.U64(b.Id.Value);
                w.U8((byte)b.Kind);
                w.Str(b.Name);
                w.Point(b.Centre);
                w.I32(b.BearingCentideg);
                w.I32(b.LevelOffsetMm);
            }
        }

        static PlacedBuilding[] ReadBuildings(Reader r)
        {
            var b = new PlacedBuilding[r.Count(BuildingRules.MaxBuildings)];
            for (int i = 0; i < b.Length; i++)
            {
                var id = new BuildingId(r.U64());
                byte kind = r.U8();
                if (!System.Enum.IsDefined(typeof(BuildingKind), kind)) throw new FormatException($"Building kind {kind} isn't known.");
                string name = r.Str();
                var centre = r.Point();
                int bearing = r.I32(), offset = r.I32();
                if (offset < BuildingLevel.MinMm || offset > BuildingLevel.MaxMm) throw new FormatException("A building's level is out of range.");
                b[i] = new PlacedBuilding(id, (BuildingKind)kind, name, centre, bearing, offset);
            }
            return b;
        }

        static void WriteFleet(Writer w, GroomFleet f)
        {
            w.I32(f.Groomers.Count);
            foreach (var g in f.Groomers) { w.I32(g.Number); w.U8((byte)g.Model); w.U8((byte)g.Drive); w.U8(g.WideTiller ? (byte)1 : (byte)0); }
            w.I32(f.Crews.Swing); w.I32(f.Crews.Night); w.I32(f.Crews.Day);
        }

        static GroomFleet ReadFleet(Reader r)
        {
            var g = new Groomer[r.Count(GroomFleet.MaxGroomers)];
            for (int i = 0; i < g.Length; i++)
            {
                int number = r.I32();
                var model = (GroomerModel)r.U8();
                var drive = (GroomerDrive)r.U8();
                g[i] = new Groomer(number, model, drive, r.U8() != 0);
            }
            int swing = r.I32(), night = r.I32(), day = r.I32();   // left to right
            return GroomFleet.From(g, new GroomCrews(swing, night, day));
        }

        static Trail ReadTrail(Reader r)
        {
            var id = new TrailId(r.U64());
            string name = r.Str();
            var stage = (WorkStage)r.U8();
            var settings = new TrailSettings((TrailGrading)r.U8(), (TrailKind)r.U8(), (TrailClearing)r.U8());
            PointMm? head = r.OptPoint();
            PointMm? tail = r.OptPoint();
            var rings = new PointMm[r.Count(DesignRules.MaxShapeRings)][];
            for (int i = 0; i < rings.Length; i++)
            {
                var ring = new PointMm[r.Count(DesignRules.MaxShapePoints)];
                for (int k = 0; k < ring.Length; k++) ring[k] = r.Point();
                rings[i] = ring;
            }
            var posted = ReadPosted(r);
            var tsw = ReadSwitch(r);
            return new Trail(id, name, stage, settings, TrailShape.FromRings(rings), head, tail, posted, tsw, ReadGrooming(r), ReadMowing(r), ReadSnowmaking(r));
        }

        static void WriteLift(Writer w, Lift l)
        {
            w.U64(l.Id.Value);
            w.Str(l.Name);
            w.U8((byte)l.Stage);
            w.Str(l.CatalogId);
            w.Point(l.Bottom);
            w.Point(l.Top);
            w.U8((byte)l.TowerMode);
            w.U8((byte)l.Stance);
            w.I32(l.Towers.Count);
            foreach (var t in l.Towers)
            {
                w.U64(t.Id.Value);
                w.I32(t.AlongMm);
                w.I32(t.HeightMm);
                w.U8((byte)t.Kind);   // shape 3 (LT44)
            }
            // Shape 2 (task 09): the terminal levels, absolute whole mm (SK14), or none.
            w.U8((byte)(l.Levels.HasValue ? 1 : 0));
            if (l.Levels is LiftLevels v)
            {
                w.I32(v.BottomMm);
                w.I32(v.TopMm);
            }
            w.U8((byte)l.Drive);   // shape 10 (LD9)
            w.U8((byte)l.Schedule);   // shape 12 (LO-09)
            w.U8((byte)(l.Hours.HasValue ? 1 : 0));   // shape 12 (LO-07 v2): the lift's own hours, or the resort's
            if (l.Hours is DayHours h) WriteHours(w, h);
            w.Str(l.Plate);   // shape 13 (task 4.11 PR B)
        }

        static void WriteHours(Writer w, DayHours h)
        {
            w.I32(h.OpenSecond);
            w.I32(h.LastChairSecond);
            w.I32(h.StopSecond);
        }

        static DayHours ReadHours(Reader r) => new DayHours(r.I32(), r.I32(), r.I32());   // left to right

        static Lift ReadLift(Reader r)
        {
            var id = new LiftId(r.U64());
            string name = r.Str();
            var stage = (WorkStage)r.U8();
            string catalog = r.Str();
            var bottom = r.Point();
            var top = r.Point();
            var mode = (TowerMode)r.U8();
            var stance = (TowerStance)r.U8();
            var towers = new Tower[r.Count(DesignRules.MaxTowersPerLift)];
            for (int i = 0; i < towers.Length; i++)
            {
                var towerId = new TowerId(r.U64());
                int along = r.I32(), height = r.I32();
                byte kind = r.U8();
                if (kind > (byte)TowerKind.Combination) throw new FormatException("A tower's kind isn't one this build knows.");
                towers[i] = new Tower(towerId, along, height, (TowerKind)kind);
            }
            LiftLevels? levels = null;
            byte has = r.U8();
            if (has > 1) throw new FormatException("A lift's levels flag isn't 0 or 1.");
            if (has == 1) levels = new LiftLevels(r.I32(), r.I32());
            byte drive = r.U8();
            if (drive != (byte)LiftDrive.Top && drive != (byte)LiftDrive.Bottom) throw new FormatException("A lift's drive end isn't one this build knows.");
            byte schedule = r.U8();
            if (schedule != (byte)LiftSchedule.Daily && schedule != (byte)LiftSchedule.PeakDays) throw new FormatException("A lift's schedule isn't one this build knows.");
            byte own = r.U8();
            if (own > 1) throw new FormatException("A lift's hours flag isn't 0 or 1.");
            DayHours? hours = own == 1 ? ReadHours(r) : (DayHours?)null;
            string plate = r.Str();
            return new Lift(id, name, stage, catalog, bottom, top, mode, stance, towers, levels, (LiftDrive)drive, (LiftSchedule)schedule, hours, plate);
        }

        static void WriteStroke(Writer w, TerrainStroke k)
        {
            var s = k.Settings;
            w.U64(k.Id.Value);
            w.U8((byte)s.Kind);
            w.I32(s.RadiusMm);
            w.I32(s.FalloffPermille);
            w.I32(s.StepMm);
            w.I32(s.StrengthPermille);
            w.I32(s.TargetMm);
            w.I32(s.StartMm);
            w.Point(s.StartAt);
            w.Point(s.TargetAt);
            w.I32(s.LimitMm);
            w.I32(s.ClearMm);   // shape 9 (BR22)
            w.I32(k.Dabs.Count);
            foreach (var d in k.Dabs)
            {
                w.Point(d.At);
                w.U16(d.WeightPermille);
            }
        }

        static TerrainStroke ReadStroke(Reader r)
        {
            var id = new TerrainStrokeId(r.U64());
            var kind = (BrushKind)r.U8();
            var s = new BrushSettings(kind, r.I32(), r.I32(), r.I32(), r.I32(), r.I32(), r.I32(), r.Point(), r.Point(), r.I32(), r.I32());   // left to right
            var dabs = new BrushDab[r.Count(DesignRules.MaxDabsPerStroke)];
            for (int i = 0; i < dabs.Length; i++) dabs[i] = new BrushDab(r.Point(), r.U16());
            return new TerrainStroke(id, s, dabs);
        }

        sealed class Writer
        {
            readonly MemoryStream _s = new MemoryStream();
            public void Bytes(byte[] b) => _s.Write(b, 0, b.Length);
            public void U8(byte v) => _s.WriteByte(v);
            public void U16(int v) { U8((byte)v); U8((byte)(v >> 8)); }
            public void I32(int v) { for (int i = 0; i < 4; i++) U8((byte)(v >> (8 * i))); }
            public void U64(ulong v) { for (int i = 0; i < 8; i++) U8((byte)(v >> (8 * i))); }
            public void I64(long v) => U64((ulong)v);
            public void Point(PointMm p) { I32(p.X); I32(p.Y); }

            public void OptPoint(PointMm? p)
            {
                U8(p.HasValue ? (byte)1 : (byte)0);
                if (p.HasValue) Point(p.Value);
            }

            public void Str(string s)
            {
                var b = Encoding.UTF8.GetBytes(s ?? "");
                I32(b.Length);
                Bytes(b);
            }

            public byte[] ToArray() => _s.ToArray();
        }

        sealed class Reader
        {
            readonly byte[] _b;
            int _i;
            public Reader(byte[] b) { _b = b ?? throw new FormatException("No bytes."); }
            public bool AtEnd => _i == _b.Length;

            public byte U8()
            {
                if (_i >= _b.Length) throw new FormatException("The design document ends early.");
                return _b[_i++];
            }

            public int U16() => U8() | (U8() << 8);

            public int I32()
            {
                int v = 0;
                for (int i = 0; i < 4; i++) v |= U8() << (8 * i);
                return v;
            }

            public ulong U64()
            {
                ulong v = 0;
                for (int i = 0; i < 8; i++) v |= (ulong)U8() << (8 * i);
                return v;
            }

            public long I64() => (long)U64();
            public PointMm Point() => new PointMm(I32(), I32());

            public bool Bool()
            {
                byte v = U8();
                if (v > 1) throw new FormatException("A flag isn't 0 or 1.");
                return v == 1;
            }

            public PointMm? OptPoint() => Bool() ? Point() : (PointMm?)null;

            public int Count(int max)
            {
                int n = I32();
                if (n < 0 || n > max) throw new FormatException("A count is out of range.");
                return n;
            }

            public string Str()
            {
                int n = Count(4096);
                if (_i + n > _b.Length) throw new FormatException("The design document ends early.");
                try
                {
                    var s = new UTF8Encoding(false, true).GetString(_b, _i, n);
                    _i += n;
                    return s;
                }
                catch (ArgumentException e)
                {
                    throw new FormatException("A name isn't valid UTF-8.", e);
                }
            }
        }
    }
}
