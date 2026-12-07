using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Measure;

namespace MountainPlanner.Domain.Design
{
    /// <summary>
    /// The document's own invariants, shared by every command and by <see cref="DesignDocument.From"/>. Each returns
    /// null when fine, or the reason in the player's words. Rules that need terrain or geometry (siting, clearance,
    /// spacing, a connected footprint) are task 08's and 09's analyses, not document invariants.
    /// </summary>
    public static class DesignRules
    {
        public const int NameMaxLength = 64;
        public const int MaxPointsPerStroke = 100_000;
        public const int MaxStrokesPerPart = 10_000;
        public const int MaxPartsPerTrail = 256;
        public const int MaxCutsPerPart = 256;
        /// <summary>Shape 8's clearing: at most this many rings and points (a 600 m run takes about a thousand).</summary>
        public const int MaxShapeRings = 100_000;
        public const int MaxShapePoints = 2_000_000;
        public const int MaxTowersPerLift = 400;
        /// <summary>TB-14: a stroke holds at most 4,096 dabs (about 2 minutes held); a longer drag carries on as a new stroke.</summary>
        public const int MaxDabsPerStroke = 4096;
        /// <summary>A design holds at most this many strokes (about 3 MB of save.json at full length).</summary>
        public const int MaxStrokes = 50_000;

        /// <summary>Task 4.11 PR B (shape 13): a lift's plate is one to three letters or digits.</summary>
        public const int PlateMaxLength = 3;

        /// <summary>A plate as the player typed it: none (empty), or one to three ASCII letters or digits, no spaces.</summary>
        public static string PlateProblem(string plate)
        {
            if (plate == null) return "A plate can't be missing.";
            if (plate.Length == 0) return null;   // no plate (owner 2026-11-08: plates are optional)
            if (plate.Length > PlateMaxLength) return $"A plate can be at most {PlateMaxLength} letters or digits.";
            foreach (char c in plate)
                if (!(c >= '0' && c <= '9' || c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z')) return "A plate holds only letters and digits.";
            return null;
        }

        public static string NameProblem(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "A name can't be empty.";
            if (name.Length > NameMaxLength) return $"A name can be at most {NameMaxLength} characters.";
            if (name.Trim() != name) return "A name can't start or end with a space.";
            foreach (char c in name) if (char.IsControl(c)) return "A name can't hold control characters.";
            return null;
        }

        /// <summary>TR-01: 25–400 ft in 5 ft steps.</summary>
        public static string BrushWidthProblem(int widthMm)
        {
            if (widthMm < DesignUnits.BrushMinMm || widthMm > DesignUnits.BrushMaxMm || widthMm % DesignUnits.FiveFeetMm != 0)
                return "A brush is 25–400 ft wide, in 5 ft steps.";
            return null;
        }

        /// <summary>TW-02: 25–100 ft in 5 ft steps; v2, a station tower (within 100 ft of a bullwheel) from 15 ft.</summary>
        public static string TowerHeightProblem(int heightMm, bool station = false, int maxMm = DesignUnits.TowerMaxMm, string catalogId = null)
        {
            // A surface tow's towers are lower (its rope runs low over the snow): 10 ft by a terminal, 15 ft on the line.
            int min = station ? LiftCatalogIds.StationTowerMinMm(catalogId) : LiftCatalogIds.TowerMinMm(catalogId);
            if (heightMm < min || heightMm > maxMm || heightMm % DesignUnits.FiveFeetMm != 0)
            {
                int top = maxMm / DesignUnits.FiveFeetMm * 5, low = min / DesignUnits.FiveFeetMm * 5;
                return station ? $"A tower by a terminal is {low}–{top} ft tall, in 5 ft steps." : $"A tower is {low}–{top} ft tall, in 5 ft steps.";
            }
            return null;
        }

        /// <summary>TW-02 v2: whether a tower stands in a station zone, within 100 ft of either bullwheel.</summary>
        public static bool InStationZone(long lineLengthSquaredMm, int alongMm)
        {
            double length = Math.Sqrt(lineLengthSquaredMm);
            return alongMm <= DesignUnits.StationZoneMm || length - alongMm <= DesignUnits.StationZoneMm;
        }

        /// <summary>Shape 8: a trail's clearing (sections finding 7).</summary>
        public static string ShapeProblem(TrailShape shape)
        {
            if (shape == null || shape.IsEmpty) return "A trail needs a painted footprint.";
            if (shape.Rings.Count > MaxShapeRings || shape.Points > MaxShapePoints) return "A trail's clearing is too detailed.";
            shape.Bounds(out int x0, out int y0, out int x1, out int y1);
            if (!new PointMm(x0, y0).InRange || !new PointMm(x1, y1).InRange) return "A trail is outside the area.";
            return null;
        }

        /// <summary>A legacy footprint's parts (saves before v8, read once to convert them).</summary>
        public static string PartsProblem(IReadOnlyList<FootprintPart> parts)
        {
            if (parts == null || parts.Count == 0) return "A trail needs a painted footprint.";
            if (parts.Count > MaxPartsPerTrail) return "A trail has too many parts.";
            bool painted = false;
            foreach (var part in parts)
            {
                if (part == null || part.Strokes.Count == 0) return "Each part of a footprint needs a stroke.";
                if (part.Strokes.Count > MaxStrokesPerPart) return "A footprint has too many strokes.";
                if (part.Cuts.Count > MaxCutsPerPart) return "A footprint has too many splits.";
                if (part.Strokes[0].Erase) return "A footprint starts with paint, not an erase.";
                foreach (var stroke in part.Strokes)
                {
                    if (stroke == null || stroke.Points.Count == 0) return "A stroke needs a point.";
                    if (stroke.Points.Count > MaxPointsPerStroke) return "A stroke has too many points.";
                    string w = BrushWidthProblem(stroke.WidthMm);
                    if (w != null) return w;
                    foreach (var p in stroke.Points) if (!p.InRange) return "A stroke is outside the area.";
                    painted |= !stroke.Erase;
                }
                foreach (var cut in part.Cuts)
                {
                    string c = CutProblem(cut.At, cut.DirX, cut.DirY);
                    if (c != null) return c;
                }
            }
            return painted ? null : "A trail needs a painted footprint.";
        }

        public static string CutProblem(PointMm at, int dirX, int dirY)
        {
            if (!at.InRange) return "The split is outside the area.";
            if (dirX == 0 && dirY == 0) return "A split needs a direction.";
            if (System.Math.Abs((long)dirX) > DesignUnits.DirectionLimitMm || System.Math.Abs((long)dirY) > DesignUnits.DirectionLimitMm)
                return "A split's direction is too long.";
            return null;
        }

        /// <summary>TR-03: the head and tail are both set or both unset, and differ.</summary>
        public static string EndsProblem(PointMm? head, PointMm? tail)
        {
            if (head.HasValue != tail.HasValue) return "A trail needs both a head and a tail, or neither.";
            if (head.HasValue && (!head.Value.InRange || !tail.Value.InRange)) return "A trail's end is outside the area.";
            if (head.HasValue && head.Value == tail.Value) return "The head and tail can't be the same point.";
            return null;
        }

        public static string SettingsProblem(TrailSettings settings)
        {
            if (!settings.Defined) return "Unknown trail settings.";
            if (!settings.AvailableNow) return "Glades, zones and thinning come later; Phase 3 builds cleared runs.";
            return null;
        }

        /// <summary>NT47 (finding 2): grading is permanent once built. A built graded trail stays graded; a natural one may be
        /// graded later, and a plan may switch either way.</summary>
        public static string GradingProblem(Trail trail, TrailSettings next, WorkStage nextStage) =>
            trail.Stage == WorkStage.Built && trail.Settings.Grading == TrailGrading.Graded && nextStage == WorkStage.Built
            && next.Grading != TrailGrading.Graded ? "Grading is permanent once built." : null;

        public static string StageProblem(WorkStage stage) =>
            stage == WorkStage.Plan || stage == WorkStage.Built ? null : "Unknown stage.";

        /// <summary>TD-07: a posted rating is one of the four bands, or none yet.</summary>
        public static string PostedProblem(SlopeBands.Band? posted) =>
            !posted.HasValue || (posted.Value >= SlopeBands.Band.Green && posted.Value <= SlopeBands.Band.DoubleBlack) ? null : "Unknown posted rating.";

        /// <summary>TD-07 (owner R1, 2026-11-08): a trail is posted before it is built.</summary>
        public static string UnpostedProblem(string name) => $"Post a rating for {name} before building it.";

        /// <summary>
        /// TD-07 for a save from before v11, where nothing was posted: each built run without a sign takes the band v0.3
        /// showed it as (<paramref name="legacyPercent"/>, TD-02 v1; NaN for one not rated, which stays unposted), and each
        /// unposted shaped trail holding a built run takes the hardest of its runs' (NT34 v1, as v0.3 drew it). Plans stay
        /// unposted. Returns <paramref name="doc"/> itself when nothing is posted.
        /// </summary>
        public static DesignDocument PostOlderSave(DesignDocument doc, Func<TrailId, double> legacyPercent)
        {
            if (doc == null) throw new ArgumentNullException(nameof(doc));
            if (legacyPercent == null) throw new ArgumentNullException(nameof(legacyPercent));
            var band = new Dictionary<TrailId, SlopeBands.Band>();
            foreach (var t in doc.Trails)
            {
                if (t.Stage != WorkStage.Built) continue;
                double p = legacyPercent(t.Id);
                if (!double.IsNaN(p)) band[t.Id] = SlopeBands.Of(p);
            }
            var next = doc;
            foreach (var t in doc.Trails)
                if (t.Posted == null && band.TryGetValue(t.Id, out var b)) next = next.PutTrail(t.WithPosted(b));
            foreach (var l in doc.Lines)
            {
                if (l.Posted != null) continue;
                SlopeBands.Band? hardest = null;
                foreach (var span in l.Spans)
                    if (band.TryGetValue(span.Piece, out var b) && (!hardest.HasValue || b > hardest.Value)) hardest = b;
                if (hardest.HasValue) next = next.PutLine(l.WithPosted(hardest));
            }
            return next;
        }

        /// <summary>
        /// TD-07 (owner R1): before <paramref name="built"/> (runs going from plan to built in one command) are built, every
        /// one of them and every shaped trail holding one carries a sign. One without takes <paramref name="sign"/> (the
        /// rating the player picked in the review), else a posted shaped trail's that holds it, in ID order; with neither,
        /// the build is refused. Returns the document with those signs, or null with <paramref name="problem"/>.
        /// </summary>
        internal static DesignDocument PostForBuild(DesignDocument doc, ICollection<TrailId> built, SlopeBands.Band? sign, out string problem)
        {
            problem = null;
            var next = doc;
            foreach (var line in doc.Lines)
            {
                bool holds = false;
                foreach (var sp in line.Spans) if (built.Contains(sp.Piece)) { holds = true; break; }
                if (!holds || line.Posted.HasValue) continue;
                if (!sign.HasValue) { problem = UnpostedProblem(line.Name); return null; }
                next = next.PutLine(line.WithPosted(sign));
            }
            foreach (var id in built)
            {
                var t = next.FindTrail(id);
                if (t == null || t.Posted.HasValue) continue;
                SlopeBands.Band? take = sign;
                if (!take.HasValue)
                    foreach (var line in next.Lines)
                    {
                        if (!line.Posted.HasValue) continue;
                        foreach (var sp in line.Spans) if (sp.Piece == id) { take = line.Posted; break; }
                        if (take.HasValue) break;
                    }
                if (!take.HasValue) { problem = UnpostedProblem(t.Name); return null; }
                next = next.PutTrail(t.WithPosted(take));
            }
            return next;
        }

        /// <summary>LT41: only types with their own models can be added (the rest are in the menu as placeholders). A design
        /// that already holds one (an older save) still loads.</summary>
        public static string BuildableProblem(string catalogId) =>
            LiftCatalogIds.Buildable(catalogId) ? null : "That lift type can't be built yet: its models are still to come.";

        public static string LiftLineProblem(string catalogId, PointMm bottom, PointMm top, TowerMode mode, TowerStance stance)
        {
            if (!LiftCatalogIds.Known(catalogId)) return "Unknown lift type.";
            if (!bottom.InRange || !top.InRange) return "A terminal is outside the area.";
            if (bottom == top) return "A lift needs two different terminals.";
            if (mode != TowerMode.Automatic && mode != TowerMode.ByHand) return "Unknown tower mode.";
            if (stance != TowerStance.Plumb && stance != TowerStance.Leaned) return "Unknown tower stance.";
            return null;
        }

        /// <summary>A tower stands strictly between the terminals' origins (TW-15); TW-03's spacing is task 09's.</summary>
        public static string TowerAlongProblem(long lineLengthSquaredMm, int alongMm)
        {
            if (alongMm <= 0 || (long)alongMm * alongMm >= lineLengthSquaredMm) return "A tower stands between the terminals.";
            return null;
        }

        public static string TowersProblem(long lineLengthSquaredMm, IReadOnlyList<Tower> towers, string catalogId = null)
        {
            if (towers.Count > MaxTowersPerLift) return "A lift has too many towers.";
            for (int i = 0; i < towers.Count; i++)
            {
                string p = TowerAlongProblem(lineLengthSquaredMm, towers[i].AlongMm)
                           ?? TowerHeightProblem(towers[i].HeightMm, InStationZone(lineLengthSquaredMm, towers[i].AlongMm), LiftCatalogIds.TowerMaxMm(catalogId), catalogId);
                if (p != null) return p;
                if (towers[i].Id.IsNone) return "A tower needs an ID.";
                if (i > 0 && towers[i].AlongMm == towers[i - 1].AlongMm) return "Two towers can't stand in the same place.";
            }
            return null;
        }

        /// <summary>SN-20 v4: Auto, Open or Closed.</summary>
        internal static string SwitchProblem(TrailSwitch sw) => sw <= TrailSwitch.Closed ? null : "A trail's switch is Auto, Open or Closed.";
        /// <summary>SN-37 (task 4.29): Off or Every autumn.</summary>
        public static string MowingProblem(TrailMowing m) => m <= TrailMowing.EveryAutumn ? null : "A trail's mowing is Off or Every autumn.";
        public static string SnowmakingProblem(TrailSnowmaking s) =>
            !TrailSnowmaking.ValidPriority(s.Priority) ? "A trail's snowmaking priority is 1 to 5."
            : !TrailSnowmaking.ValidTarget(s.TargetIn) ? "A trail's snowmaking target is 12, 18, 24, 36 or 48 in, or none." : null;

        internal static string TrailProblem(Trail t, bool settingsMustBeAvailable)
        {
            if (t.Id.IsNone) return "A trail needs an ID.";
            return NameProblem(t.Name) ?? StageProblem(t.Stage) ?? ShapeProblem(t.Shape) ?? EndsProblem(t.Head, t.Tail) ?? PostedProblem(t.Posted) ?? SwitchProblem(t.Switch) ?? MowingProblem(t.Mowing) ?? SnowmakingProblem(t.Snowmaking)
                ?? (settingsMustBeAvailable ? SettingsProblem(t.Settings) : (t.Settings.Defined ? null : "Unknown trail settings."));
        }

        internal static string LiftProblem(Lift l)
        {
            if (l.Id.IsNone) return "A lift needs an ID.";
            return NameProblem(l.Name) ?? (l.Plate.Length == 0 ? null : PlateProblem(l.Plate)) ?? StageProblem(l.Stage) ?? LiftLineProblem(l.CatalogId, l.Bottom, l.Top, l.TowerMode, l.Stance)
                ?? TowersProblem(l.LengthSquaredMm, l.Towers, l.CatalogId);
        }

        /// <summary>A whole document, as read back: every entity valid, IDs unique across kinds.</summary>
        /// <summary>
        /// TB-02 to TB-10: a stroke's numbers are in range and only the ones its kind uses are set. Elevations stay within
        /// ±10 km of the datum, a diameter is 10–400 ft in 5 ft steps, the limit at most TB-10's 40 ft.
        /// </summary>
        public static string StrokeProblem(BrushSettings s, IReadOnlyList<BrushDab> dabs)
        {
            const int elevation = 10_000_000;
            if (s.Kind < BrushKind.Raise || s.Kind > BrushKind.Slope) return "A stroke's brush isn't one this build knows.";
            if (s.RadiusMm < TerrainBrush.RadiusMinMm || s.RadiusMm > TerrainBrush.RadiusMaxMm || s.RadiusMm % (DesignUnits.FiveFeetMm / 2) != 0)
                return "A brush is 10–400 ft across, in 5 ft steps.";
            if (s.FalloffPermille < 0 || s.FalloffPermille > 1000) return "A brush's soft edge is out of range.";
            if (s.LimitMm < 1 || s.LimitMm > TerrainBrush.LimitMm) return "A stroke's depth limit is out of range.";
            if (s.ClearMm != 0 && s.ClearMm != TerrainBrush.ClearMm) return "A stroke clears trees at 1 ft or not at all.";   // TB-10 v2
            bool raise = s.Kind == BrushKind.Raise || s.Kind == BrushKind.Lower;
            if (raise ? s.StepMm < 1 || s.StepMm > TerrainBrush.StepMaxMm : s.StepMm != 0) return "A stroke's step is out of range.";
            if (raise ? s.StrengthPermille != 0 : s.StrengthPermille < 1 || s.StrengthPermille > 1000) return "A stroke's strength is out of range.";
            bool target = s.Kind == BrushKind.Flatten || s.Kind == BrushKind.Slope;
            if (target ? s.TargetMm < -elevation || s.TargetMm > elevation : s.TargetMm != 0) return "A stroke's target elevation is out of range.";
            bool slope = s.Kind == BrushKind.Slope;
            if (slope ? s.StartMm < -elevation || s.StartMm > elevation : s.StartMm != 0) return "A stroke's start elevation is out of range.";
            if (slope ? OutOfRange(s.StartAt) || OutOfRange(s.TargetAt) : !s.StartAt.Equals(default(PointMm)) || !s.TargetAt.Equals(default(PointMm)))
                return "A stroke's start or target point is out of range.";
            if (dabs == null || dabs.Count == 0) return "A stroke needs at least one dab.";
            if (dabs.Count > MaxDabsPerStroke) return $"A stroke holds at most {MaxDabsPerStroke} dabs.";
            foreach (var d in dabs)
            {
                if (Math.Abs((long)d.At.X) > DesignUnits.CoordinateLimitMm || Math.Abs((long)d.At.Y) > DesignUnits.CoordinateLimitMm)
                    return "A dab is out of range.";
                if (d.WeightPermille < 1 || d.WeightPermille > 1000) return "A dab's weight is out of range.";
            }
            return null;
        }

        static bool OutOfRange(PointMm p) =>
            Math.Abs((long)p.X) > DesignUnits.CoordinateLimitMm || Math.Abs((long)p.Y) > DesignUnits.CoordinateLimitMm;

        internal static string DocumentProblem(DesignDocument doc)
        {
            if (doc.NextOrdinal < 1) return "The ID counter is invalid.";
            if (doc.Hours.Problem is string hours) return "The resort's hours: " + hours + ".";   // LO-07 v2, shape 12
            var seen = new HashSet<ulong>();
            for (int i = 0; i < doc.Trails.Count; i++)
            {
                // A saved file may hold settings a later phase allows; only commands gate availability.
                string p = TrailProblem(doc.Trails[i], false);
                if (p != null) return p;
                if (!seen.Add(doc.Trails[i].Id.Value)) return "Two entities share an ID.";
            }
            for (int i = 0; i < doc.Lifts.Count; i++)
            {
                string p = LiftProblem(doc.Lifts[i]);
                if (p != null) return p;
                if (doc.Lifts[i].Schedule != LiftSchedule.Daily && doc.Lifts[i].Schedule != LiftSchedule.PeakDays) return "A lift's schedule isn't one this build knows.";
                if (doc.Lifts[i].Hours is DayHours own && own.Problem is string lh) return "A lift's hours: " + lh + ".";
                if (!seen.Add(doc.Lifts[i].Id.Value)) return "Two entities share an ID.";
                foreach (var tower in doc.Lifts[i].Towers) if (!seen.Add(tower.Id.Value)) return "Two entities share an ID.";
            }
            if (doc.Strokes.Count > MaxStrokes) return "The design holds too many terrain strokes.";
            for (int i = 0; i < doc.Strokes.Count; i++)
            {
                var k = doc.Strokes[i];
                if (k.Id.IsNone) return "A terrain stroke has no ID.";
                string p = StrokeProblem(k.Settings, k.Dabs);
                if (p != null) return p;
                if (!seen.Add(k.Id.Value)) return "Two entities share an ID.";
            }
            foreach (var area in doc.Areas)
            {
                if (NameProblem(area.Name) is string p) return p;
                if (area.Ends.Count == 0) return "An area holds no lift ends.";
                foreach (var e in area.Ends) if (doc.FindLift(e.Lift) == null) return "An area holds a lift that isn't in the design.";
                if (!seen.Add(area.Id.Value)) return "Two entities share an ID.";
            }
            // NT43: a shaped trail is named and holds spans of runs in the design; a cut point is on a run in the design.
            // Which segments the spans hold, and their order, are the nodes' business (TrailSections).
            foreach (var line in doc.Lines)
            {
                if (LineProblem(doc, line) is string p) return p;
                if (!seen.Add(line.Id.Value)) return "Two entities share an ID.";
            }
            foreach (var c in doc.Cuts)
            {
                if (doc.FindTrail(c.Piece) == null) return "A cut is on a run that isn't in the design.";
                if (PointProblem(c.At) is string p) return p;
            }
            // Task 4.14 (PD-08, WS-01, shape 14): ponds, dams and lake sources.
            if (doc.Ponds.Count + doc.Dams.Count > PondRules.MaxWater) return $"The design holds at most {PondRules.MaxWater} ponds and dams.";
            foreach (var pond in doc.Ponds)
            {
                if (PondRules.PondProblem(pond) is string p) return p;
                if (!seen.Add(pond.Id.Value)) return "Two entities share an ID.";
            }
            foreach (var dam in doc.Dams)
            {
                if (PondRules.DamProblem(dam) is string p) return p;
                if (!seen.Add(dam.Id.Value)) return "Two entities share an ID.";
            }
            var lakes = new HashSet<ulong>();
            foreach (var s in doc.Lakes)
            {
                if (s.IsEmpty) return "A lake record holds nothing.";
                if (PondRules.LakeProblem(s) is string p) return p;
                if (!lakes.Add(s.Lake)) return "A lake is recorded twice.";
            }
            var streams = new HashSet<ulong>();
            foreach (var s in doc.Streams)
            {
                if (s.IsEmpty) return "A stream record holds nothing.";
                if (PondRules.StreamProblem(s) is string p) return p;
                if (!streams.Add(s.Way)) return "A stream is recorded twice.";
            }
            if (SnowProblem(doc, seen) is string snow) return snow;   // task 4.15 (shape 15)
            return null;
        }

        /// <summary>Task 4.15 (HY-01, shape 15): the snowmaking network's own rules, and its IDs unique across the design.</summary>
        static string SnowProblem(DesignDocument doc, HashSet<ulong> seen)
        {
            var net = doc.Snow;
            if (SnowRules.NetworkProblem(net) is string p) return p;
            foreach (var n in net.Nodes) if (!seen.Add(n.Id.Value)) return "Two entities share an ID.";
            foreach (var x in net.Pipes) if (!seen.Add(x.Id.Value)) return "Two entities share an ID.";
            foreach (var x in net.Houses) if (!seen.Add(x.Id.Value)) return "Two entities share an ID.";
            foreach (var x in net.Guns) if (!seen.Add(x.Id.Value)) return "Two entities share an ID.";
            return null;
        }

        /// <summary>NT43: a shaped trail's name and spans: at least one, each on a run in the design, its anchors well formed.</summary>
        public static string LineProblem(DesignDocument doc, TrailLine line)
        {
            if (line.Id.IsNone) return "A trail needs an ID.";
            if (NameProblem(line.Name) is string p) return p;
            if (PostedProblem(line.Posted) is string q) return q;
            if (SwitchProblem(line.Switch) is string w) return w;
            if (MowingProblem(line.Mowing) is string m) return m;
            if (SnowmakingProblem(line.Snowmaking) is string sm) return sm;
            if (line.Spans.Count == 0) return "A trail holds at least one section.";
            if (line.Spans.Count > 4096) return "A trail holds too many sections.";
            foreach (var sp in line.Spans)
            {
                if (doc.FindTrail(sp.Piece) == null) return "A trail holds a run that isn't in the design.";
                if ((AnchorProblem(sp.From) ?? AnchorProblem(sp.To)) is string a) return a;
                if (sp.FromMm < 0 || sp.ToMm < 0) return "A section's place along its run is out of range.";
            }
            return null;
        }

        static string AnchorProblem(Anchor a)
        {
            switch (a.Kind)
            {
                case AnchorKind.Head: case AnchorKind.Tail:
                    return a.Other == 0 && !a.End && a.K == 0 && a.At.Equals(default(PointMm)) ? null : "A section's end is malformed.";
                case AnchorKind.Lands: case AnchorKind.Station:
                    return a.Other != 0 && a.K == 0 && a.At.Equals(default(PointMm)) ? null : "A section's end is malformed.";
                case AnchorKind.Crosses:
                    return a.Other != 0 && !a.End && a.K >= 0 && a.K < 1024 && a.At.Equals(default(PointMm)) ? null : "A section's end is malformed.";
                case AnchorKind.Cut:
                    return a.Other == 0 && !a.End && a.K == 0 ? PointProblem(a.At) : "A section's end is malformed.";
                default:
                    return "A section's end isn't one this build knows.";
            }
        }

        /// <summary>A site-centred point within the design's range.</summary>
        public static string PointProblem(PointMm p) => OutOfRange(p) ? "A point is out of range." : null;
    }
}
