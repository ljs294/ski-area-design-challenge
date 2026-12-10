using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Measure;

namespace MountainPlanner.Domain.Design
{
    /// <summary>Adds a painted trail (TF-05's Break ground or Save plan, CF-06). Its ID is minted from the document.</summary>
    public sealed class AddTrail : DesignCommand
    {
        public string Name { get; }
        public TrailSettings Settings { get; }
        public TrailShape Shape { get; }
        public PointMm? Head { get; }
        public PointMm? Tail { get; }
        public WorkStage Stage { get; }
        /// <summary>TD-07: the rating the player posted in the review; a built trail must carry one (owner R1).</summary>
        public SlopeBands.Band? Posted { get; }

        public AddTrail(long baseRevision, string name, TrailSettings settings, TrailShape shape, PointMm? head, PointMm? tail, WorkStage stage,
                        SlopeBands.Band? posted = null)
            : base(baseRevision)
        {
            Name = name;
            Settings = settings;
            Shape = shape;
            Head = head;
            Tail = tail;
            Stage = stage;
            Posted = posted;
        }

        public override string Label => "Add trail";

        protected override CommandResult Run(DesignDocument doc)
        {
            string problem = DesignRules.NameProblem(Name) ?? DesignRules.StageProblem(Stage) ?? DesignRules.ShapeProblem(Shape)
                ?? DesignRules.EndsProblem(Head, Tail) ?? DesignRules.PostedProblem(Posted);
            if (problem != null) return Invalid(doc, problem);
            if (DesignRules.SettingsProblem(Settings) is string s) return CommandResult.Reject(doc, RejectionCode.NotAvailable, s);
            if (Stage == WorkStage.Built && !(Head.HasValue && Tail.HasValue)) return Invalid(doc, "A trail needs a head and a tail before it can be built.");
            if (Stage == WorkStage.Built && !Posted.HasValue) return Invalid(doc, DesignRules.UnpostedProblem(Name));

            var mint = new IdMint(doc);
            var id = mint.Trail();
            var trail = new Trail(id, Name, Stage, Settings, Shape, Head, Tail, Posted);
            return CommandResult.Accept(doc.WithOrdinal(mint.NextOrdinal).PutTrail(trail), id.Value);
        }
    }

    /// <summary>Replaces a trail's clearing (TF-07's repaint and islands). The tool sends the whole new shape.</summary>
    public sealed class RepaintTrail : DesignCommand
    {
        public TrailId Trail { get; }
        public TrailShape Shape { get; }

        public RepaintTrail(long baseRevision, TrailId trail, TrailShape shape) : base(baseRevision)
        {
            Trail = trail;
            Shape = shape;
        }

        public override string Label => "Repaint trail";

        protected override CommandResult Run(DesignDocument doc)
        {
            var t = doc.FindTrail(Trail);
            if (t == null) return Missing(doc, "That trail");
            if (DesignRules.ShapeProblem(Shape) is string p) return Invalid(doc, p);
            if (t.Shape.Equals(Shape)) return Invalid(doc, "Nothing changes.");
            return CommandResult.Accept(doc.PutTrail(t.WithShape(Shape)));
        }
    }

    /// <summary>Sets or moves a trail's head and tail (TF-03, TF-07), as points (owner ruling P3-03 Q3).</summary>
    public sealed class SetTrailEnds : DesignCommand
    {
        public TrailId Trail { get; }
        public PointMm? Head { get; }
        public PointMm? Tail { get; }

        public SetTrailEnds(long baseRevision, TrailId trail, PointMm? head, PointMm? tail) : base(baseRevision)
        {
            Trail = trail;
            Head = head;
            Tail = tail;
        }

        public override string Label => "Move trail ends";

        protected override CommandResult Run(DesignDocument doc)
        {
            var t = doc.FindTrail(Trail);
            if (t == null) return Missing(doc, "That trail");
            if (DesignRules.EndsProblem(Head, Tail) is string p) return Invalid(doc, p);
            if (t.Stage == WorkStage.Built && !Head.HasValue) return Invalid(doc, "A built trail keeps its head and tail.");
            return CommandResult.Accept(doc.PutTrail(t.WithEnds(Head, Tail)));
        }
    }

    public sealed class RenameTrail : DesignCommand
    {
        public TrailId Trail { get; }
        public string Name { get; }

        public RenameTrail(long baseRevision, TrailId trail, string name) : base(baseRevision)
        {
            Trail = trail;
            Name = name;
        }

        public override string Label => "Rename trail";

        protected override CommandResult Run(DesignDocument doc)
        {
            var t = doc.FindTrail(Trail);
            if (t == null) return Missing(doc, "That trail");
            if (DesignRules.NameProblem(Name) is string p) return Invalid(doc, p);
            if (t.Name == Name) return Invalid(doc, "That's already its name.");
            return CommandResult.Accept(doc.PutTrail(t.WithName(Name)));   // the run's own name (a shaped trail renames by ShapeTrails)
        }
    }

    /// <summary>TR-06 / TF-01: Graded or Natural (kind and clearing wait for later phases).</summary>
    public sealed class SetTrailSettings : DesignCommand
    {
        public TrailId Trail { get; }
        public TrailSettings Settings { get; }

        public SetTrailSettings(long baseRevision, TrailId trail, TrailSettings settings) : base(baseRevision)
        {
            Trail = trail;
            Settings = settings;
        }

        public override string Label => "Change trail settings";

        protected override CommandResult Run(DesignDocument doc)
        {
            var t = doc.FindTrail(Trail);
            if (t == null) return Missing(doc, "That trail");
            if (DesignRules.SettingsProblem(Settings) is string p) return CommandResult.Reject(doc, RejectionCode.NotAvailable, p);
            if (t.Settings.Equals(Settings)) return Invalid(doc, "Nothing changes.");
            if (DesignRules.GradingProblem(t, Settings, t.Stage) is string g) return Invalid(doc, g);
            return CommandResult.Accept(doc.PutTrail(t.WithSettings(Settings)));
        }
    }

    /// <summary>
    /// SN-20 v4 (task 4.07 B1 part 2c): the Open / Closed / Auto switch on runs' own trails and shaped trails, many in one
    /// undo step. A shaped trail's switch wins over its runs' (as the posted sign does).
    /// </summary>
    public sealed class SetTrailSwitch : DesignCommand
    {
        public IReadOnlyList<TrailId> Runs { get; }
        public IReadOnlyList<TrailLineId> Lines { get; }
        public TrailSwitch Switch { get; }

        public SetTrailSwitch(long baseRevision, IReadOnlyList<TrailId> runs, IReadOnlyList<TrailLineId> lines, TrailSwitch sw) : base(baseRevision)
        {
            Runs = runs ?? Array.Empty<TrailId>();
            Lines = lines ?? Array.Empty<TrailLineId>();
            Switch = sw;
        }

        /// <summary>The switch for one trail as the player sees it: its shaped trail's, else its run's own.</summary>
        public static SetTrailSwitch For(long baseRevision, ResolvedTrail trail, TrailSwitch sw) =>
            trail.Line != null
                ? new SetTrailSwitch(baseRevision, null, new[] { trail.Line.Id }, sw)
                : new SetTrailSwitch(baseRevision, new[] { trail.Segments[0].Piece }, null, sw);

        public override string Label => Switch == TrailSwitch.Open ? "Open trails" : Switch == TrailSwitch.Closed ? "Close trails" : "Set trails to Auto";

        /// <summary>
        /// Whether <paramref name="b"/> is <paramref name="a"/> with only trail and shaped-trail switches changed (and at
        /// least one): the game then sends it to the simulation at once, on the network it already built (SN-20 v4).
        /// </summary>
        public static bool OnlySwitchesDiffer(DesignDocument a, DesignDocument b)
        {
            if (a == null || b == null || ReferenceEquals(a, b)) return false;
            if (a.Trails.Count != b.Trails.Count || a.Lines.Count != b.Lines.Count) return false;
            var x = a;
            bool any = false;
            foreach (var t in b.Trails)
            {
                var o = x.FindTrail(t.Id);
                if (o == null) return false;
                if (o.Switch != t.Switch) { x = x.PutTrail(o.WithSwitch(t.Switch)); any = true; }
            }
            foreach (var l in b.Lines)
            {
                var o = x.FindLine(l.Id);
                if (o == null) return false;
                if (o.Switch != l.Switch) { x = x.PutLine(o.WithSwitch(l.Switch)); any = true; }
            }
            return any && DesignBytes.Same(DesignBytes.Encode(x), DesignBytes.Encode(b));
        }

        protected override CommandResult Run(DesignDocument doc)
        {
            if (Switch > TrailSwitch.Closed) return Invalid(doc, "That isn't a trail switch.");
            var next = doc;
            foreach (var id in Runs)
            {
                var t = next.FindTrail(id);
                if (t == null) return Missing(doc, "That trail");
                if (t.Switch != Switch) next = next.PutTrail(t.WithSwitch(Switch));
            }
            foreach (var id in Lines)
            {
                var l = next.FindLine(id);
                if (l == null) return Missing(doc, "That trail");
                if (l.Switch != Switch) next = next.PutLine(l.WithSwitch(Switch));
            }
            return CommandResult.Accept(next);
        }
    }

    /// <summary>
    /// SN-37 (task 4.29): the mowing on runs' own trails and shaped trails, many in one undo step. A shaped trail's mowing
    /// wins over its runs' (as the switch does).
    /// </summary>
    public sealed class SetTrailMowing : DesignCommand
    {
        public IReadOnlyList<TrailId> Runs { get; }
        public IReadOnlyList<TrailLineId> Lines { get; }
        public TrailMowing Mowing { get; }

        public SetTrailMowing(long baseRevision, IReadOnlyList<TrailId> runs, IReadOnlyList<TrailLineId> lines, TrailMowing mowing) : base(baseRevision)
        {
            Runs = runs ?? Array.Empty<TrailId>();
            Lines = lines ?? Array.Empty<TrailLineId>();
            Mowing = mowing;
        }

        /// <summary>The mowing for one trail as the player sees it: its shaped trail's, else its run's own.</summary>
        public static SetTrailMowing For(long baseRevision, ResolvedTrail trail, TrailMowing mowing) =>
            trail.Line != null
                ? new SetTrailMowing(baseRevision, null, new[] { trail.Line.Id }, mowing)
                : new SetTrailMowing(baseRevision, new[] { trail.Segments[0].Piece }, null, mowing);

        public override string Label => Mowing == TrailMowing.EveryAutumn ? "Mow every autumn" : "Stop mowing";

        protected override CommandResult Run(DesignDocument doc)
        {
            if (DesignRules.MowingProblem(Mowing) is string p) return Invalid(doc, p);
            var next = doc;
            foreach (var id in Runs)
            {
                var t = next.FindTrail(id);
                if (t == null) return Missing(doc, "That trail");
                if (t.Mowing != Mowing) next = next.PutTrail(t.WithMowing(Mowing));
            }
            foreach (var id in Lines)
            {
                var l = next.FindLine(id);
                if (l == null) return Missing(doc, "That trail");
                if (l.Mowing != Mowing) next = next.PutLine(l.WithMowing(Mowing));
            }
            return CommandResult.Accept(next);
        }
    }

    /// <summary>
    /// SM-02 v4 (task 4.16): a trail's snowmaking schedule on runs' own trails and shaped trails, many in one undo step.
    /// Each part left null keeps what each trail has (as <see cref="SetTrailGrooming"/>). A shaped trail's wins over its runs'.
    /// </summary>
    public sealed class SetTrailSnowmaking : DesignCommand
    {
        public IReadOnlyList<TrailId> Runs { get; }
        public IReadOnlyList<TrailLineId> Lines { get; }
        public bool? Make { get; }
        public byte? Priority { get; }
        public byte? TargetIn { get; }
        /// <summary>
        /// SM-02 v5 (owner 2026-12-06): the trails' snow guns. When <see cref="Make"/> changes a trail's switch, every one of
        /// them is set to match in the same step (on: Auto, off: Off); a gun changed by hand afterwards keeps its setting
        /// until the switch changes again. The screen lists them (the worker's gun → trail map).
        /// </summary>
        public IReadOnlyList<SnowId> Guns { get; }

        public SetTrailSnowmaking(long baseRevision, IReadOnlyList<TrailId> runs, IReadOnlyList<TrailLineId> lines,
                                  bool? make = null, byte? priority = null, byte? targetIn = null, IReadOnlyList<SnowId> guns = null) : base(baseRevision)
        {
            Runs = runs ?? Array.Empty<TrailId>();
            Lines = lines ?? Array.Empty<TrailLineId>();
            Make = make;
            Priority = priority;
            TargetIn = targetIn;
            Guns = guns ?? Array.Empty<SnowId>();
        }

        /// <summary>The schedule for one trail as the player sees it: its shaped trail's, else its run's own.</summary>
        public static SetTrailSnowmaking For(long baseRevision, ResolvedTrail trail, bool? make = null, byte? priority = null, byte? targetIn = null,
                                             IReadOnlyList<SnowId> guns = null) =>
            trail.Line != null
                ? new SetTrailSnowmaking(baseRevision, null, new[] { trail.Line.Id }, make, priority, targetIn, guns)
                : new SetTrailSnowmaking(baseRevision, new[] { trail.Segments[0].Piece }, null, make, priority, targetIn, guns);

        public override string Label =>
            Make.HasValue && !Priority.HasValue && !TargetIn.HasValue ? (Make.Value ? "Make snow" : "Stop making snow")
            : Priority.HasValue && !Make.HasValue && !TargetIn.HasValue ? $"Snowmaking priority {Priority.Value}"
            : TargetIn.HasValue && !Make.HasValue && !Priority.HasValue ? (TargetIn.Value == TrailSnowmaking.NoTarget ? "No snowmaking target" : $"Snowmaking target {TargetIn.Value} in")
            : "Change snowmaking";

        TrailSnowmaking Apply(TrailSnowmaking s) => new TrailSnowmaking(Make ?? s.Make, Priority ?? s.Priority, TargetIn ?? s.TargetIn);

        protected override CommandResult Run(DesignDocument doc)
        {
            if (!Make.HasValue && !Priority.HasValue && !TargetIn.HasValue) return Invalid(doc, "Nothing changes.");
            if (Priority.HasValue && !TrailSnowmaking.ValidPriority(Priority.Value)) return Invalid(doc, "A trail's snowmaking priority is 1 to 5.");
            if (TargetIn.HasValue && !TrailSnowmaking.ValidTarget(TargetIn.Value)) return Invalid(doc, "A trail's snowmaking target is 12, 18, 24, 36 or 48 in, or none.");
            var next = doc;
            bool switched = false;
            foreach (var id in Runs)
            {
                var t = next.FindTrail(id);
                if (t == null) return Missing(doc, "That trail");
                var s = Apply(t.Snowmaking);
                switched |= s.Make != t.Snowmaking.Make;
                if (!s.Equals(t.Snowmaking)) next = next.PutTrail(t.WithSnowmaking(s));
            }
            foreach (var id in Lines)
            {
                var l = next.FindLine(id);
                if (l == null) return Missing(doc, "That trail");
                var s = Apply(l.Snowmaking);
                switched |= s.Make != l.Snowmaking.Make;
                if (!s.Equals(l.Snowmaking)) next = next.PutLine(l.WithSnowmaking(s));
            }
            if (switched && Guns.Count > 0)
            {
                // SM-02 v5: the switch resets the trail's guns, hand settings included.
                var want = Make.Value ? GunOverride.Auto : GunOverride.Off;
                var net = next.Snow;
                foreach (var id in Guns)
                {
                    var g = net.FindGun(id);
                    if (g == null) return Missing(doc, "That gun");
                    if (g.Override != want) net = net.Put(g.WithOverride(want));
                }
                if (!ReferenceEquals(net, next.Snow)) next = next.WithSnow(net);
            }
            return CommandResult.Accept(next);
        }
    }

    public sealed class DeleteTrail : DesignCommand
    {
        public TrailId Trail { get; }

        public DeleteTrail(long baseRevision, TrailId trail) : base(baseRevision) { Trail = trail; }

        public override string Label => "Delete trail";

        protected override CommandResult Run(DesignDocument doc)
        {
            if (doc.FindTrail(Trail) == null) return Missing(doc, "That trail");
            // The run goes; its spans in shaped trails go with it (TrailLines.Normalise). Remove trail (NT33) lists every
            // run wholly in the trail, with a ShapeTrails for the rest.
            return CommandResult.Accept(doc.RemoveTrail(Trail));
        }
    }

    /// <summary>
    /// BB36 (owner, 2026-12-09): Remove takes out one trail, the stretches it holds and nothing else. A run it holds whole
    /// goes; a run it holds only part of keeps the rest of its paint (cut by <see cref="TrailStretchCut"/> in the tool):
    /// the part above the stretch keeps the run, and the part below becomes a run of its own ("… lower"), with the other
    /// trails' spans, cut points and landings below the stretch moved onto it. The trail itself goes (a shaped one is
    /// dropped). Ground and trees are the earthwork's (permanent once saved).
    /// </summary>
    public sealed class RemoveTrailStretches : DesignCommand
    {
        /// <summary>What happens to one run.</summary>
        public readonly struct RunCut
        {
            public readonly TrailId Run;
            /// <summary>The run goes whole.</summary>
            public readonly bool Whole;
            /// <summary>The part above the stretch, then the part below (either empty), from <see cref="TrailStretchCut"/>.</summary>
            public readonly TrailStretchCut.Part Upper, Lower;
            /// <summary>Where the part below starts along the run (mm from the head): spans past it move onto the new run.</summary>
            public readonly int LowerFromMm;

            RunCut(TrailId run, bool whole, TrailStretchCut.Part upper, TrailStretchCut.Part lower, int lowerFromMm)
            {
                Run = run; Whole = whole; Upper = upper; Lower = lower; LowerFromMm = lowerFromMm;
            }

            public static RunCut All(TrailId run) => new RunCut(run, true, default, default, 0);
            public static RunCut Stretch(TrailId run, TrailStretchCut.Part upper, TrailStretchCut.Part lower, int lowerFromMm) =>
                new RunCut(run, false, upper, lower, lowerFromMm);
        }

        public TrailLineId? Line { get; }
        public IReadOnlyList<RunCut> Runs { get; }

        public RemoveTrailStretches(long baseRevision, TrailLineId? line, IReadOnlyList<RunCut> runs) : base(baseRevision)
        {
            Line = line;
            var list = new List<RunCut>(runs ?? Array.Empty<RunCut>());
            list.Sort((a, b) => a.Run.CompareTo(b.Run));
            Runs = list;
        }

        public override string Label => "Delete trail";

        protected override CommandResult Run(DesignDocument doc)
        {
            if (Runs.Count == 0) return Invalid(doc, "That trail holds no runs.");
            var next = doc;
            var lines = new List<TrailLine>();
            foreach (var l in doc.Lines) if (!(Line is TrailLineId id && l.Id == id)) lines.Add(l);
            var cuts = new List<TrailCut>(doc.Cuts);
            var mint = new IdMint(doc);
            var created = new List<ulong>();
            foreach (var rc in Runs)
            {
                var t = next.FindTrail(rc.Run);
                if (t == null) return Missing(doc, "That trail");
                if (rc.Whole || (rc.Upper.IsEmpty && rc.Lower.IsEmpty)) { next = next.RemoveTrail(t.Id); continue; }
                if (!t.HasEnds) return Invalid(doc, "A trail needs a head and a tail to be cut.");
                if (rc.Upper.IsEmpty)
                {
                    // Nothing left above: the run is the part below, from the stretch's end.
                    next = next.PutTrail(t.WithShape(rc.Lower.Shape).WithEnds(rc.Lower.Head, t.Tail));
                    Shift(lines, t.Id, t.Id, rc.LowerFromMm, keepAbove: false);
                    continue;
                }
                next = next.PutTrail(t.WithShape(rc.Upper.Shape).WithEnds(t.Head, rc.Upper.Tail));
                if (rc.Lower.IsEmpty)
                {
                    DropPast(lines, t.Id, rc.LowerFromMm);
                    continue;
                }
                var lowerId = mint.Trail();
                created.Add(lowerId.Value);
                next = next.PutTrail(new Trail(lowerId, SplitTrail.DefaultLowerName(t.Name), t.Stage, t.Settings, rc.Lower.Shape, rc.Lower.Head, t.Tail,
                                               null, t.Switch, t.Grooming, t.Mowing, t.Snowmaking));
                Shift(lines, t.Id, lowerId, rc.LowerFromMm, keepAbove: true);
                for (int i = 0; i < cuts.Count; i++)
                    if (cuts[i].Piece == t.Id && rc.Lower.Shape.Mask.ContainsAt(cuts[i].At.XMetres, cuts[i].At.YMetres))
                        cuts[i] = new TrailCut(lowerId, cuts[i].At);
            }
            next = next.WithOrdinal(mint.NextOrdinal).WithLines(lines).WithCuts(cuts);
            return CommandResult.Accept(next, created.ToArray());
        }

        // Spans on run `from` that start at or past `alongMm` move to run `to`, measured from there; their landings follow.
        // keepAbove false: the run itself now starts there, so every span on it is measured again.
        static void Shift(List<TrailLine> lines, TrailId from, TrailId to, int alongMm, bool keepAbove)
        {
            for (int i = 0; i < lines.Count; i++)
            {
                var spans = new List<Span>(lines[i].Spans.Count);
                bool changed = false;
                foreach (var sp in lines[i].Spans)
                {
                    if (sp.Piece == from && (!keepAbove || sp.FromMm >= alongMm))
                    {
                        spans.Add(new Span(to, sp.From, sp.To, Math.Max(0, sp.FromMm - alongMm), Math.Max(0, sp.ToMm - alongMm)));
                        changed = true;
                    }
                    else if (keepAbove && !from.Equals(to) && Lands(sp, from))
                    {
                        // Where the cut run's tail landed on another run, the new run's tail lands now.
                        spans.Add(new Span(sp.Piece, Moved(sp.From, from, to), Moved(sp.To, from, to), sp.FromMm, sp.ToMm));
                        changed = true;
                    }
                    else spans.Add(sp);
                }
                if (changed) lines[i] = lines[i].WithSpans(spans);
            }
        }

        // The part below is gone: spans on the run past the stretch go with it.
        static void DropPast(List<TrailLine> lines, TrailId run, int alongMm)
        {
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                var spans = new List<Span>(lines[i].Spans.Count);
                foreach (var sp in lines[i].Spans) if (!(sp.Piece == run && sp.FromMm >= alongMm)) spans.Add(sp);
                if (spans.Count == lines[i].Spans.Count) continue;
                if (spans.Count == 0) lines.RemoveAt(i);
                else lines[i] = lines[i].WithSpans(spans);
            }
        }

        static bool Lands(Span sp, TrailId run) => IsTailLanding(sp.From, run) || IsTailLanding(sp.To, run);
        static bool IsTailLanding(Anchor a, TrailId run) => a.Kind == AnchorKind.Lands && a.Other == run.Value && !a.End;
        static Anchor Moved(Anchor a, TrailId from, TrailId to) => IsTailLanding(a, from) ? Anchor.Lands(to, false) : a;
    }

    /// <summary>
    /// NW-10's Split, by a stored cut line (owner ruling P3-03 Q2). The trail keeps its ID, name and head and becomes
    /// the upper part, ending at the split; a new trail ("… lower") takes the part ahead, from the split to the old
    /// tail. Both keep every stroke, clipped by the cut, so <see cref="JoinTrails"/> can restore the trail exactly.
    /// The tool supplies the point and the centreline's direction there (head towards tail).
    /// </summary>
    public sealed class SplitTrail : DesignCommand
    {
        public TrailId Trail { get; }
        public PointMm At { get; }
        public int DirX { get; }
        public int DirY { get; }
        /// <summary>The lower part's name, or null for "&lt;name&gt; lower".</summary>
        public string LowerName { get; }

        public SplitTrail(long baseRevision, TrailId trail, PointMm at, int dirX, int dirY, string lowerName = null) : base(baseRevision)
        {
            Trail = trail;
            At = at;
            DirX = dirX;
            DirY = dirY;
            LowerName = lowerName;
        }

        public override string Label => "Split trail";

        public static string DefaultLowerName(string upper)
        {
            const string suffix = " lower";
            string baseName = upper.Length + suffix.Length > DesignRules.NameMaxLength
                ? upper.Substring(0, DesignRules.NameMaxLength - suffix.Length).TrimEnd()
                : upper;
            return baseName + suffix;
        }

        protected override CommandResult Run(DesignDocument doc)
        {
            var t = doc.FindTrail(Trail);
            if (t == null) return Missing(doc, "That trail");
            if (!t.HasEnds) return Invalid(doc, "A trail needs a head and a tail to be split.");
            if (DesignRules.CutProblem(At, DirX, DirY) is string c) return Invalid(doc, c);
            var behind = new Cut(At, DirX, DirY, false);
            if (behind.Side(t.Head.Value) >= 0 || behind.Side(t.Tail.Value) <= 0)
                return Invalid(doc, "Split between the head and the tail.");
            string lowerName = LowerName ?? DefaultLowerName(t.Name);
            if (DesignRules.NameProblem(lowerName) is string n) return Invalid(doc, n);
            // Shape 8: the clearing's cells go to one side or the other of the line, so the two sides make the whole.
            var upperShape = t.Shape.Clip(behind);
            var lowerShape = t.Shape.Clip(behind.Opposite);
            if (upperShape.IsEmpty || lowerShape.IsEmpty) return Invalid(doc, "Split where the trail is painted on both sides.");
            var mint = new IdMint(doc);
            var lowerId = mint.Trail();
            var upper = t.WithShape(upperShape).WithEnds(t.Head, At);
            var lower = new Trail(lowerId, lowerName, t.Stage, t.Settings, lowerShape, At, t.Tail, null, t.Switch, t.Grooming, t.Mowing, t.Snowmaking);   // SN-20 v4, SN-22 v4, SN-37, SM-02 v4: the switch, grooming, mowing and snowmaking come along
            return CommandResult.Accept(doc.WithOrdinal(mint.NextOrdinal).PutTrail(upper).PutTrail(lower), lowerId.Value);
        }
    }

    /// <summary>
    /// NW-10's Join: where the upper trail's tail meets the lower trail's head (within 30 ft, TR-05), the two become
    /// one. It keeps the upper trail's ID, name and settings, its head and the lower trail's tail; its clearing is both
    /// clearings together (Shape 8), so the two sides of a split join back to the whole.
    /// </summary>
    public sealed class JoinTrails : DesignCommand
    {
        public TrailId Upper { get; }
        public TrailId Lower { get; }

        public JoinTrails(long baseRevision, TrailId upper, TrailId lower) : base(baseRevision)
        {
            Upper = upper;
            Lower = lower;
        }

        public override string Label => "Join trails";

        protected override CommandResult Run(DesignDocument doc)
        {
            var up = doc.FindTrail(Upper);
            var low = doc.FindTrail(Lower);
            if (up == null || low == null) return Missing(doc, "That trail");
            if (Upper == Lower) return Invalid(doc, "A trail can't join itself.");
            if (!up.HasEnds || !low.HasEnds) return Invalid(doc, "Both trails need a head and a tail.");
            if (up.Stage != low.Stage) return Invalid(doc, "A plan and a built trail can't be joined.");
            if (!up.Tail.Value.Within(low.Head.Value, DesignUnits.SnapMm))
                return Invalid(doc, $"{up.Name}'s tail must meet {low.Name}'s head.");
            if (up.Head.Value == low.Tail.Value) return Invalid(doc, "The joined trail would start where it ends.");

            var joined = up.WithShape(up.Shape.Union(low.Shape)).WithEnds(up.Head, low.Tail);
            if (DesignRules.ShapeProblem(joined.Shape) is string p) return Invalid(doc, p);
            return CommandResult.Accept(doc.RemoveTrail(Lower).PutTrail(joined));
        }
    }
}
