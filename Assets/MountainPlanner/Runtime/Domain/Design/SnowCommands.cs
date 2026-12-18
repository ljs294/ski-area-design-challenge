using System;
using System.Collections.Generic;

namespace MountainPlanner.Domain.Design
{
    /// <summary>How a new pipe's end meets the network (HY-02: connections are explicit, crossings never connect).</summary>
    public enum SnowEndKind : byte
    {
        /// <summary>A free end: a new junction (a dead end until something meets it).</summary>
        Free = 0,
        /// <summary>On an existing node: a pipe end, a tap or a pump house.</summary>
        Node = 1,
        /// <summary>On an existing pipe's route: a new junction tapped onto it.</summary>
        Pipe = 2,
        /// <summary>In a source's water: a new gravity intake drawing from it.</summary>
        Intake = 3,
        /// <summary>In a pond's or dam's water: a new outlet filling it (WS-11).</summary>
        Outlet = 4,
    }

    /// <summary>One end of a pipe being drawn: what the tool snapped it to.</summary>
    public readonly struct SnowEnd
    {
        public readonly SnowEndKind Kind;
        public readonly PointMm At;
        /// <summary>The node (<see cref="SnowEndKind.Node"/>) or the pipe (<see cref="SnowEndKind.Pipe"/>) it snapped to.</summary>
        public readonly SnowId Target;
        /// <summary>The source an intake draws from or an outlet fills.</summary>
        public readonly ulong Source;
        /// <summary>Task 4.16 HY-11: on a pump house, the side the end joins (its inlet or its discharge).</summary>
        public readonly PipeSide Side;

        public SnowEnd(SnowEndKind kind, PointMm at, SnowId target = default, ulong source = 0, PipeSide side = PipeSide.Discharge)
        {
            Side = side;
            Kind = kind;
            At = at;
            Target = target;
            Source = source;
        }

        public static SnowEnd Free(PointMm at) => new SnowEnd(SnowEndKind.Free, at);
        public static SnowEnd OnNode(SnowNode n, PipeSide side = PipeSide.Discharge) =>
            new SnowEnd(SnowEndKind.Node, n.At, n.Id, 0, n.Kind == SnowNodeKind.House ? side : PipeSide.Discharge);
        public static SnowEnd OnPipe(SnowId pipe, PointMm at) => new SnowEnd(SnowEndKind.Pipe, at, pipe);
        public static SnowEnd Intake(PointMm at, ulong source) => new SnowEnd(SnowEndKind.Intake, at, default, source);
        public static SnowEnd Outlet(PointMm at, ulong source) => new SnowEnd(SnowEndKind.Outlet, at, default, source);
    }

    /// <summary>Shared steps of the snowmaking commands.</summary>
    static class SnowEdit
    {
        /// <summary>Resolves a pipe end to a node, adding it (or a tap) to the network when it is new.</summary>
        public static string End(ref SnowNetwork net, ref IdMint mint, SnowEnd end, out SnowNode node, List<ulong> created)
        {
            node = null;
            switch (end.Kind)
            {
                case SnowEndKind.Node:
                    node = net.FindNode(end.Target);
                    if (node == null) return "That connection is no longer there.";
                    if (node.Kind == SnowNodeKind.Pump) return "Connect pipes at a junction, not to a pump.";
                    return null;
                case SnowEndKind.Pipe:
                {
                    var host = net.FindPipe(end.Target);
                    if (host == null) return "That pipe is no longer there.";
                    var on = SnowGeometry.Project(host.Route, end.At);
                    if (on.DistanceMm > SnowRules.HoseMm) return "Snap the end onto the pipe.";
                    if (TapProblem(net, host, on.ChainageMm, null) is string t) return t;
                    node = new SnowNode(mint.SnowNode(), SnowNodeKind.Junction, on.Point, net.NextLabel(SnowNodeKind.Junction), host: host.Id);
                    break;
                }
                case SnowEndKind.Intake:
                    if (end.Source == 0) return "An intake needs a water source.";
                    node = new SnowNode(mint.SnowNode(), SnowNodeKind.Intake, end.At, net.NextLabel(SnowNodeKind.Intake), end.Source);
                    break;
                case SnowEndKind.Outlet:
                    if (end.Source == 0) return "An outlet needs a pond or dam to fill.";
                    node = new SnowNode(mint.SnowNode(), SnowNodeKind.Outlet, end.At, net.NextLabel(SnowNodeKind.Outlet), end.Source);
                    break;
                default:
                    node = new SnowNode(mint.SnowNode(), SnowNodeKind.Junction, end.At, net.NextLabel(SnowNodeKind.Junction));
                    break;
            }
            net = net.Put(node);
            created.Add(node.Id.Value);
            return null;
        }

        /// <summary>Whether a new tap at a chainage keeps clear of the pipe's ends and its other taps.</summary>
        public static string TapProblem(SnowNetwork net, SnowPipe host, double chainageMm, SnowNode except)
        {
            double len = SnowGeometry.Length(host.Route);
            if (chainageMm < SnowRules.TapGapMm || chainageMm > len - SnowRules.TapGapMm) return "Too close to the pipe's end: connect to the end instead.";
            foreach (var t in net.TapsOn(host.Id))
            {
                if (except != null && t.Id == except.Id) continue;
                if (Math.Abs(SnowGeometry.Project(host.Route, t.At).ChainageMm - chainageMm) < SnowRules.TapGapMm)
                    return "Another hydrant, pump or junction is within 10 ft.";
            }
            return null;
        }

        /// <summary>
        /// Places a hydrant run on a pipe: positions already within 10 ft of a tap or the pipe's ends are skipped (MapLibre's
        /// "skipped occupied", kept). Returns how many were placed.
        /// </summary>
        public static int Run(ref SnowNetwork net, ref IdMint mint, SnowPipe pipe, List<double> chainages, List<ulong> created)
        {
            int placed = 0;
            foreach (var c in chainages)
            {
                if (TapProblem(net, pipe, c, null) != null) continue;
                var h = new SnowNode(mint.SnowNode(), SnowNodeKind.Hydrant, SnowGeometry.At(pipe.Route, c), net.NextLabel(SnowNodeKind.Hydrant), host: pipe.Id);
                net = net.Put(h);
                created.Add(h.Id.Value);
                placed++;
            }
            return placed;
        }

        /// <summary>The free hydrant nearest a point within the hose, ties by ID; none if there is none.</summary>
        public static SnowId NearestFreeHydrant(SnowNetwork net, PointMm at, HashSet<SnowId> taken)
        {
            SnowId best = SnowId.None;
            long bestD = long.MaxValue;
            long reach = (long)SnowRules.HoseMm * SnowRules.HoseMm;
            foreach (var n in net.Nodes)
            {
                if (n.Kind != SnowNodeKind.Hydrant) continue;
                long d = n.At.DistanceSquared(at);
                if (d > reach || d >= bestD) continue;   // the distance first: it rules out nearly every hydrant
                if (taken.Contains(n.Id) || net.GunOn(n.Id) != null) continue;
                bestD = d;
                best = n.Id;
            }
            return best;
        }

        /// <summary>
        /// Bug Bash 2 (owner 2026-12-15, "a check box under add gun"): where a new hydrant can go for a gun at
        /// <paramref name="at"/>: the allowed spot (10 ft clear of the line's ends and its other taps) nearest the gun on any
        /// water line, within <paramref name="reachMm"/> of it. Ties go to the lower chainage, then the lower line ID.
        /// </summary>
        public static bool NearestTapSpot(SnowNetwork net, PointMm at, int reachMm, out SnowId pipe, out PointMm spot)
        {
            var bestPipe = SnowId.None;
            PointMm bestSpot = default;
            long best = (long)reachMm * reachMm + 1;
            const int Clear = SnowRules.TapGapMm + 2;   // the spot is rounded to whole mm and projected again by the command
            foreach (var p in net.Pipes)
            {
                if (p.Route.Count < 2) continue;
                var on = SnowGeometry.Project(p.Route, at);
                if (on.DistanceMm > reachMm) continue;   // the route's nearest point is out of reach: so is every other
                double len = SnowGeometry.Length(p.Route);
                if (len < 2.0 * Clear) continue;
                var taps = net.TapsOn(p.Id);
                Try(Math.Min(Math.Max(on.ChainageMm, Clear), len - Clear));
                foreach (var t in taps)
                {
                    double c = SnowGeometry.Project(p.Route, t.At).ChainageMm;
                    Try(c - Clear);
                    Try(c + Clear);
                }
                void Try(double chainage)
                {
                    if (chainage < Clear || chainage > len - Clear) return;
                    foreach (var t in taps)
                        if (Math.Abs(SnowGeometry.Project(p.Route, t.At).ChainageMm - chainage) < Clear) return;
                    var here = SnowGeometry.At(p.Route, chainage);
                    long d = here.DistanceSquared(at);
                    if (d >= best) return;   // lines in ID order, the chainages tried nearest first: the first of equals stays
                    best = d;
                    bestPipe = p.Id;
                    bestSpot = here;
                }
            }
            pipe = bestPipe;
            spot = bestSpot;
            return !pipe.IsNone;
        }

        /// <summary>
        /// Where a gun stands beside a spot on a water line, and how it aims (Bug Bash 2, owner 2026-12-15: "place guns
        /// generically"): <paramref name="offsetMm"/> off the line on the side of <paramref name="toward"/> (the left, looking
        /// along the route, when that is on the line itself), aimed straight away from the line, as a gun placed by a click is.
        /// False when the line has no length there.
        /// </summary>
        public static bool Beside(SnowPipe pipe, PointMm onLine, PointMm toward, int offsetMm, out PointMm at, out int aimCentideg)
        {
            at = onLine;
            aimCentideg = 0;
            if (pipe == null || pipe.Route.Count < 2) return false;
            var on = SnowGeometry.Project(pipe.Route, onLine);
            int seg = Math.Min(on.Segment, pipe.Route.Count - 2);
            var a = pipe.Route[seg];
            var b = pipe.Route[seg + 1];
            double dx = b.X - a.X, dy = b.Y - a.Y, len = Math.Sqrt(dx * dx + dy * dy);
            if (len <= 0) return false;
            double nx = -dy / len, ny = dx / len;   // the left
            if (nx * ((double)toward.X - onLine.X) + ny * ((double)toward.Y - onLine.Y) < 0) { nx = -nx; ny = -ny; }
            at = new PointMm((int)Math.Round(onLine.X + nx * offsetMm), (int)Math.Round(onLine.Y + ny * offsetMm));
            double deg = Math.Atan2(nx, ny) * 180.0 / Math.PI;
            aimCentideg = ((int)Math.Round(deg * 100) % 36000 + 36000) % 36000;
            return true;
        }

        /// <summary>
        /// The free hydrants a pointer moving from <paramref name="a"/> to <paramref name="b"/> passes (dragging in the Snow
        /// gun tool's Place sweeps a gun onto each): those whose line across their water line the move crosses within the
        /// hose's reach. Each gets a gun <paramref name="offsetMm"/> off the line on the side the pointer passed
        /// (<see cref="Beside"/>), unless one would stand on another gun. <paramref name="taken"/> holds the hydrants
        /// already swept, and takes the new ones.
        /// </summary>
        public static void Passed(SnowNetwork net, PointMm a, PointMm b, int offsetMm, HashSet<SnowId> taken, List<PointMm> points, List<int> aims)
        {
            double mx = (double)b.X - a.X, my = (double)b.Y - a.Y;
            double move = Math.Sqrt(mx * mx + my * my);
            if (move <= 0) return;
            double far = SnowRules.HoseMm + move;
            long spacing = (long)SnowRules.GunSpacingMm * SnowRules.GunSpacingMm;
            foreach (var h in net.Nodes)
            {
                if (h.Kind != SnowNodeKind.Hydrant) continue;
                double ax = (double)a.X - h.At.X, ay = (double)a.Y - h.At.Y;
                if (ax * ax + ay * ay > far * far) continue;   // the distance first: it rules out nearly every hydrant
                if (taken.Contains(h.Id) || net.GunOn(h.Id) != null) continue;
                var pipe = net.FindPipe(h.Host);
                if (pipe == null) { var ends = net.PipesAt(h.Id); if (ends.Count > 0) pipe = ends[0]; }
                if (pipe == null || pipe.Route.Count < 2) continue;
                var on = SnowGeometry.Project(pipe.Route, h.At);
                int seg = Math.Min(on.Segment, pipe.Route.Count - 2);
                double ux = (double)pipe.Route[seg + 1].X - pipe.Route[seg].X, uy = (double)pipe.Route[seg + 1].Y - pipe.Route[seg].Y;
                double ulen = Math.Sqrt(ux * ux + uy * uy);
                if (ulen <= 0) continue;
                ux /= ulen; uy /= ulen;
                double sa = ax * ux + ay * uy, sb = ((double)b.X - h.At.X) * ux + ((double)b.Y - h.At.Y) * uy;
                if (sa == sb || sa > 0 && sb > 0 || sa < 0 && sb < 0) continue;   // it didn't pass the hydrant
                double t = sa / (sa - sb);
                double cx = a.X + mx * t, cy = a.Y + my * t;
                double off = (cx - h.At.X) * -uy + (cy - h.At.Y) * ux;   // how far to the left it passed
                if (Math.Abs(off) > SnowRules.HoseMm) continue;
                var crossed = new PointMm((int)Math.Round(cx), (int)Math.Round(cy));
                if (!Beside(pipe, h.At, crossed, offsetMm, out var at, out int aim)) continue;
                if (SnowRules.GunTooClose(net, at)) continue;
                bool crowded = false;
                for (int k = 0; k < points.Count && !crowded; k++) crowded = points[k].DistanceSquared(at) < spacing;
                if (crowded) continue;
                taken.Add(h.Id);
                points.Add(at);
                aims.Add(aim);
            }
        }

        public static CommandResult Finish(DesignDocument doc, SnowNetwork net, IdMint mint, List<ulong> created, Func<DesignDocument, string, CommandResult> invalid)
        {
            // BB104: the document's own network holds the rules already, so only what this command changed is checked.
            if (SnowRules.NetworkProblem(net, null, doc.Snow) is string p) return invalid(doc, p);
            return CommandResult.Accept(doc.WithSnow(net).WithOrdinal(mint.NextOrdinal), created);
        }
    }

    /// <summary>
    /// Lay a pipe (HY-01, HY-02): a route between two ends, each a node, a tap onto another pipe, a free junction, an intake
    /// or an outlet; optionally a hydrant run along it (every <see cref="SpacingMm"/>, both ends of the run included), and
    /// the guns for those hydrants (<see cref="Guns"/>; owner 2026-12-15: the Water line tool's "Gun" list). One command, one
    /// undo step.
    /// </summary>
    public sealed class AddSnowPipe : DesignCommand
    {
        public string Name { get; }
        public int DiameterIn { get; }
        public IReadOnlyList<PointMm> Route { get; }
        public SnowEnd From { get; }
        public SnowEnd To { get; }
        /// <summary>The hydrant spacing, or 0 for none.</summary>
        public int SpacingMm { get; }
        /// <summary>The guns laid with the line, each hooked to the nearest free hydrant its hose reaches (<see cref="FillGuns"/>
        /// gives one beside every hydrant of the run).</summary>
        public IReadOnlyList<NewGun> Guns { get; }

        public AddSnowPipe(long baseRevision, string name, int diameterIn, IReadOnlyList<PointMm> route, SnowEnd from, SnowEnd to, int spacingMm = 0,
                           IReadOnlyList<NewGun> guns = null)
            : base(baseRevision)
        {
            Guns = guns ?? Array.Empty<NewGun>();
            Name = name;
            DiameterIn = diameterIn;
            Route = route ?? Array.Empty<PointMm>();
            From = from;
            To = to;
            SpacingMm = spacingMm;
        }

        public override string Label => Guns.Count > 0 ? "Lay a water line and its guns" : "Lay a water line";

        /// <summary>The same line with these guns (null: none).</summary>
        public AddSnowPipe WithGuns(IReadOnlyList<NewGun> guns) => new AddSnowPipe(BaseRevision, Name, DiameterIn, Route, From, To, SpacingMm, guns);

        /// <summary>
        /// Where a gun stands beside every hydrant <paramref name="line"/> would lay on <paramref name="doc"/>, and its aim:
        /// <paramref name="offsetMm"/> off the line on its left looking along the route (its right with <paramref name="right"/>),
        /// aimed away from the line, as Fill hydrants does on a laid line (<see cref="AddSnowGuns.FillPoints"/>). Nothing when
        /// the line can't be laid.
        /// </summary>
        public static void FillGuns(DesignDocument doc, AddSnowPipe line, int offsetMm, bool right, List<PointMm> points, List<int> aims)
        {
            var laid = (line.Guns.Count == 0 ? line : line.WithGuns(null)).Apply(doc);
            if (!laid.Accepted) return;
            foreach (var p in laid.Document.Snow.Pipes)
            {
                if (doc.Snow.FindPipe(p.Id) != null) continue;
                AddSnowGuns.FillPoints(laid.Document.Snow, p.Id, offsetMm, points, aims, right);
                return;
            }
        }

        static PipeSide SideOf(SnowEnd end, SnowNode node) =>
            end.Kind == SnowEndKind.Node && node.Kind == SnowNodeKind.House ? end.Side : PipeSide.Discharge;

        protected override CommandResult Run(DesignDocument doc)
        {
            if (Route.Count < 2) return Invalid(doc, "Add at least two pipe points.");
            if (!SnowRules.ValidDiameter(DiameterIn)) return Invalid(doc, "Choose a pipe size.");
            var net = doc.Snow;
            var mint = new IdMint(doc);
            var created = new List<ulong>();
            if (SnowEdit.End(ref net, ref mint, From, out var a, created) is string ea) return Invalid(doc, ea);
            if (SnowEdit.End(ref net, ref mint, To, out var b, created) is string eb) return Invalid(doc, eb);
            if (a.Id == b.Id) return Invalid(doc, "A pipe can't end where it starts.");
            var route = new List<PointMm>(Route);
            route[0] = a.At;
            route[route.Count - 1] = b.At;
            string name = string.IsNullOrWhiteSpace(Name) ? $"Line {doc.Snow.Pipes.Count + 1}" : Name.Trim();
            var pipe = new SnowPipe(mint.SnowPipe(), name, DiameterIn, route, a.Id, b.Id, false, false, SideOf(From, a), SideOf(To, b));
            net = net.Put(pipe);
            created.Add(pipe.Id.Value);
            if (SpacingMm > 0)
            {
                double len = SnowGeometry.Length(route);
                var run = SnowGeometry.RunBySpacing(0, len, SpacingMm);
                if (run.Count == 0) return Invalid(doc, $"That spacing makes more than {SnowRules.MaxRun} hydrants.");
                // Owner 2026-11-19: a free end (a dead end) is a hydrant, so the line's last gun stands at its end. Labelled
                // in route order: a free start before the run, a free end after it.
                if (From.Kind == SnowEndKind.Free) net = net.Put(a.WithKind(SnowNodeKind.Hydrant, net.NextLabel(SnowNodeKind.Hydrant)));
                SnowEdit.Run(ref net, ref mint, pipe, run, created);
                if (To.Kind == SnowEndKind.Free) net = net.Put(b.WithKind(SnowNodeKind.Hydrant, net.NextLabel(SnowNodeKind.Hydrant)));
            }
            if (Guns.Count > 0)
            {
                var taken = new HashSet<SnowId>();
                foreach (var g in Guns)
                {
                    if (!g.Any) continue;
                    if (SnowRules.GunTooClose(net, g.At)) return Invalid(doc, SnowRules.GunTooCloseText);
                    var h = SnowEdit.NearestFreeHydrant(net, g.At, taken);
                    if (!h.IsNone) taken.Add(h);
                    var gun = new SnowGun(mint.SnowGun(), g.Model, g.At, h, g.AimCentideg, g.Override);
                    net = net.Put(gun);
                    created.Add(gun.Id.Value);
                }
            }
            return SnowEdit.Finish(doc, net, mint, created, Invalid);
        }
    }

    /// <summary>
    /// A hydrant run on a laid pipe (MapLibre's, re-specified): between two points of its route, by spacing or by count,
    /// both ends included; positions already taken are skipped.
    /// </summary>
    public sealed class AddHydrantRun : DesignCommand
    {
        public SnowId Pipe { get; }
        public PointMm Start { get; }
        public PointMm End { get; }
        public int SpacingMm { get; }
        public int Count { get; }

        public AddHydrantRun(long baseRevision, SnowId pipe, PointMm start, PointMm end, int spacingMm, int count) : base(baseRevision)
        {
            Pipe = pipe;
            Start = start;
            End = end;
            SpacingMm = spacingMm;
            Count = count;
        }

        public override string Label => "Place hydrants";

        protected override CommandResult Run(DesignDocument doc)
        {
            var pipe = doc.Snow.FindPipe(Pipe);
            if (pipe == null) return Missing(doc, "That pipe");
            double a = SnowGeometry.Project(pipe.Route, Start).ChainageMm, b = SnowGeometry.Project(pipe.Route, End).ChainageMm;
            if (Math.Abs(b - a) < 1) return Invalid(doc, "Choose two distinct points on the pipe.");
            var run = Count > 0 ? SnowGeometry.RunByCount(a, b, Count) : SnowGeometry.RunBySpacing(a, b, SpacingMm);
            if (run.Count == 0) return Invalid(doc, Count > 0 ? $"Enter between 2 and {SnowRules.MaxRun} hydrants." : $"That spacing makes more than {SnowRules.MaxRun} hydrants.");
            var net = doc.Snow;
            var mint = new IdMint(doc);
            var created = new List<ulong>();
            if (SnowEdit.Run(ref net, ref mint, pipe, run, created) == 0) return Invalid(doc, "Every position is already taken.");
            return SnowEdit.Finish(doc, net, mint, created, Invalid);
        }
    }

    /// <summary>The gun a new hydrant gets in the same step (Bug Bash 2, owner 2026-12-15): its model, where it stands, its
    /// aim (hundredths of a degree) and its SM-02 setting. <c>default</c> is no gun.</summary>
    public readonly struct NewGun
    {
        public readonly bool Any;
        public readonly GunModel Model;
        public readonly PointMm At;
        public readonly int AimCentideg;
        public readonly GunOverride Override;

        public NewGun(GunModel model, PointMm at, int aimCentideg, GunOverride over = GunOverride.Auto)
        {
            Any = true;
            Model = model;
            At = at;
            AimCentideg = ((aimCentideg % 36000) + 36000) % 36000;
            Override = over;
        }
    }

    /// <summary>One hydrant or inline pump on a pipe (HY-01, HY-05). A pump pushes along its host's route when <see cref="Forward"/>.
    /// A hydrant can bring its gun (<see cref="Gun"/>), hooked to it, in the same undo step.</summary>
    public sealed class AddSnowTap : DesignCommand
    {
        public SnowNodeKind Kind { get; }
        public SnowId Pipe { get; }
        public PointMm At { get; }
        public bool Forward { get; }
        public PumpSpec Pump { get; }
        public NewGun Gun { get; }

        public AddSnowTap(long baseRevision, SnowNodeKind kind, SnowId pipe, PointMm at, bool forward = true, PumpSpec pump = default,
                          NewGun gun = default) : base(baseRevision)
        {
            Kind = kind;
            Pipe = pipe;
            At = at;
            Forward = forward;
            Pump = kind == SnowNodeKind.Pump && pump.Hp == 0 ? PumpSpec.Booster : pump;
            Gun = gun;
        }

        public override string Label => Kind == SnowNodeKind.Pump ? "Place a pump" : Gun.Any ? "Place a hydrant and its gun" : "Place a hydrant";

        /// <summary>Where a new hydrant can go for a gun at <paramref name="at"/>: the allowed spot nearest it on any water
        /// line, within <paramref name="reachMm"/> (the Snow gun tool's "Add hydrant").</summary>
        public static bool NearestSpot(SnowNetwork net, PointMm at, int reachMm, out SnowId pipe, out PointMm spot) =>
            SnowEdit.NearestTapSpot(net, at, reachMm, out pipe, out spot);

        protected override CommandResult Run(DesignDocument doc)
        {
            if (Kind != SnowNodeKind.Hydrant && Kind != SnowNodeKind.Pump) return Invalid(doc, "Only hydrants and pumps sit on a pipe.");
            var pipe = doc.Snow.FindPipe(Pipe);
            if (pipe == null) return Missing(doc, "That pipe");
            var on = SnowGeometry.Project(pipe.Route, At);
            if (on.DistanceMm > SnowRules.HoseMm) return Invalid(doc, "Place it on the pipe.");
            if (SnowEdit.TapProblem(doc.Snow, pipe, on.ChainageMm, null) is string t) return Invalid(doc, t);
            var mint = new IdMint(doc);
            var node = new SnowNode(mint.SnowNode(), Kind, on.Point, doc.Snow.NextLabel(Kind), 0,
                                    Kind == SnowNodeKind.Pump ? Pump : default, pipe.Id, Forward);
            var created = new List<ulong> { node.Id.Value };
            var net = doc.Snow.Put(node);
            if (Gun.Any)
            {
                if (Kind != SnowNodeKind.Hydrant) return Invalid(doc, "Only a hydrant takes a gun.");
                if (SnowRules.GunTooClose(net, Gun.At)) return Invalid(doc, SnowRules.GunTooCloseText);
                if (!node.At.Within(Gun.At, SnowRules.HoseMm)) return Invalid(doc, "A gun's hose reaches 50 ft.");
                var gun = new SnowGun(mint.SnowGun(), Gun.Model, Gun.At, node.Id, Gun.AimCentideg, Gun.Override);
                net = net.Put(gun);
                created.Add(gun.Id.Value);
            }
            return SnowEdit.Finish(doc, net, mint, created, Invalid);
        }
    }

    /// <summary>
    /// Build a pump house (HY-01, SG-06, HY-11): a 60 × 40 ft building, its discharge node at its centre where pipes
    /// connect. Task 4.16 HY-11: with a source it draws that water (the reach check is the tool's, which knows the shores);
    /// with none it is pipe-fed, taking what a pipe brings to its inlet.
    /// </summary>
    public sealed class AddPumpHouse : DesignCommand
    {
        public string Name { get; }
        public PointMm Centre { get; }
        public int BearingCentideg { get; }
        public ulong Source { get; }
        public HouseFoundation Foundation { get; }
        public int CompressorCfm { get; }
        /// <summary>Task 4.32 BF2: the pad's level against the ground's mean, clamped into <see cref="BuildingLevel"/>.</summary>
        public int LevelOffsetMm { get; }
        /// <summary>Its pump's horsepower (owner 2026-12-16: chosen before placing), or 0 for the standard 1,000 hp.</summary>
        public int PumpHp { get; }

        public AddPumpHouse(long baseRevision, string name, PointMm centre, int bearingCentideg, ulong source,
                            HouseFoundation foundation = HouseFoundation.Flatten, int compressorCfm = SnowRules.DefaultCompressorCfm,
                            int levelOffsetMm = 0, int pumpHp = 0) : base(baseRevision)
        {
            PumpHp = pumpHp;
            LevelOffsetMm = BuildingLevel.Clamp(levelOffsetMm);
            Name = name;
            Centre = centre;
            BearingCentideg = ((bearingCentideg % 36000) + 36000) % 36000;
            Source = source;
            Foundation = foundation;
            CompressorCfm = compressorCfm;
        }

        public override string Label => "Build a pump house";

        protected override CommandResult Run(DesignDocument doc)
        {
            var net = doc.Snow;
            var mint = new IdMint(doc);
            string name = string.IsNullOrWhiteSpace(Name) ? $"Pump house {net.Houses.Count + 1}" : Name.Trim();
            var house = new PumpHouse(mint.PumpHouse(), name, Centre, BearingCentideg, SnowRules.HouseLengthMm, SnowRules.HouseWidthMm,
                                      Source, CompressorCfm, Foundation, LevelOffsetMm);
            if (HouseOverlap(net, house) is string o) return Invalid(doc, o);
            var node = new SnowNode(mint.SnowNode(), SnowNodeKind.House, Centre, net.Houses.Count + 1, Source,
                                    PumpHp > 0 ? new PumpSpec(PumpHp, PumpSpec.House.EfficiencyPermille, PumpSpec.House.BoostPsi, true) : PumpSpec.House, house: house.Id);
            net = net.Put(house).Put(node);
            return SnowEdit.Finish(doc, net, mint, new List<ulong> { house.Id.Value, node.Id.Value }, Invalid);
        }

        /// <summary>Pump houses may touch but not overlap (MapLibre's rule, kept), checked on their footprints' corners and edges.</summary>
        internal static string HouseOverlap(SnowNetwork net, PumpHouse h)
        {
            var a = h.Corners();
            foreach (var o in net.Houses)
            {
                if (o.Id == h.Id) continue;
                var b = o.Corners();
                if (Overlaps(a, b)) return $"It overlaps {o.Name}.";
            }
            return null;
        }

        // Separating-axis test on two convex quads; touching edges are not an overlap.
        static bool Overlaps(PointMm[] a, PointMm[] b)
        {
            return !Separated(a, b) && !Separated(b, a);
            static bool Separated(PointMm[] p, PointMm[] q)
            {
                for (int i = 0; i < 4; i++)
                {
                    var e0 = p[i];
                    var e1 = p[(i + 1) % 4];
                    double nx = e1.Y - e0.Y, ny = -(e1.X - e0.X);
                    double minP = double.MaxValue, maxP = double.MinValue, minQ = double.MaxValue, maxQ = double.MinValue;
                    foreach (var v in p) { double d = nx * v.X + ny * v.Y; minP = Math.Min(minP, d); maxP = Math.Max(maxP, d); }
                    foreach (var v in q) { double d = nx * v.X + ny * v.Y; minQ = Math.Min(minQ, d); maxQ = Math.Max(maxQ, d); }
                    if (maxP <= minQ || maxQ <= minP) return true;
                }
                return false;
            }
        }
    }

    /// <summary>
    /// Install guns (SG-04, MapLibre's flow re-specified): each point hooks to the nearest free hydrant within the 50 ft hose,
    /// in the order given; a point with none in reach is built disconnected.
    /// </summary>
    public sealed class AddSnowGuns : DesignCommand
    {
        public GunModel Model { get; }
        public IReadOnlyList<PointMm> Points { get; }
        /// <summary>The yaw of each new gun, hundredths of a degree (the tool aims it across its trail).</summary>
        public IReadOnlyList<int> Aims { get; }
        /// <summary>The new guns' SM-02 setting (task 4.15 PR B: the Snow gun tool's "New guns"; Auto by default).</summary>
        public GunOverride Override { get; }
        /// <summary>Task 4.16 commit 3 (SM-02 v5): each new gun's own setting (a gun on a trail with Make snow off starts Off),
        /// or null for <see cref="Override"/> on every one.</summary>
        public IReadOnlyList<GunOverride> Overrides { get; }

        public AddSnowGuns(long baseRevision, GunModel model, IReadOnlyList<PointMm> points, IReadOnlyList<int> aims = null,
                           GunOverride over = GunOverride.Auto, IReadOnlyList<GunOverride> overrides = null) : base(baseRevision)
        {
            Model = model;
            Points = points ?? Array.Empty<PointMm>();
            Aims = aims;
            Override = over;
            Overrides = overrides;
        }

        public override string Label => Points.Count == 1 ? "Install a gun" : "Install guns";

        /// <summary>Where a gun stands beside a spot on a water line, <paramref name="offsetMm"/> off it on the side of
        /// <paramref name="toward"/>, and its aim straight away from the line.</summary>
        public static bool Beside(SnowPipe pipe, PointMm onLine, PointMm toward, int offsetMm, out PointMm at, out int aimCentideg) =>
            SnowEdit.Beside(pipe, onLine, toward, offsetMm, out at, out aimCentideg);

        /// <summary>The free hydrants a pointer moving from <paramref name="a"/> to <paramref name="b"/> passes, each with
        /// the gun it gets on the side the pointer passed (the Snow gun tool's drag in Place).</summary>
        public static void Passed(SnowNetwork net, PointMm a, PointMm b, int offsetMm, HashSet<SnowId> taken, List<PointMm> points, List<int> aims) =>
            SnowEdit.Passed(net, a, b, offsetMm, taken, points, aims);

        protected override CommandResult Run(DesignDocument doc)
        {
            if (Points.Count == 0) return Invalid(doc, "Place at least one gun.");
            var net = doc.Snow;
            var mint = new IdMint(doc);
            var created = new List<ulong>();
            var taken = new HashSet<SnowId>();
            for (int i = 0; i < Points.Count; i++)
            {
                // BB105: never two on one spot (the network as it grows, so the new guns keep off one another too).
                if (SnowRules.GunTooClose(net, Points[i])) return Invalid(doc, SnowRules.GunTooCloseText);
                var h = SnowEdit.NearestFreeHydrant(net, Points[i], taken);
                if (!h.IsNone) taken.Add(h);
                int aim = Aims != null && i < Aims.Count ? ((Aims[i] % 36000) + 36000) % 36000 : 0;
                var g = new SnowGun(mint.SnowGun(), Model, Points[i], h, aim, Overrides != null && i < Overrides.Count ? Overrides[i] : Override);
                net = net.Put(g);
                created.Add(g.Id.Value);
            }
            return SnowEdit.Finish(doc, net, mint, created, Invalid);
        }

        /// <summary>
        /// "Fill hydrants": a gun beside every free hydrant on a pipe, set off the pipe by <paramref name="offsetMm"/> on its
        /// left (looking along the route; its right with <paramref name="right"/>: the tool gives the pointer's side), aimed
        /// straight away from the line, as every placed gun is (owner 2026-12-15: the snow lands on the side you point at; it
        /// used to aim back across the line). The points for <see cref="AddSnowGuns"/>. A hydrant whose gun would stand on another gun (BB105: one
        /// already there, or its neighbour's on a tight bend) is left free.
        /// </summary>
        public static void FillPoints(SnowNetwork net, SnowId pipe, int offsetMm, List<PointMm> points, List<int> aims, bool right = false)
        {
            var p = net.FindPipe(pipe);
            if (p == null) return;
            foreach (var t in net.HydrantsOn(pipe))
            {
                if (net.GunOn(t.Id) != null) continue;
                var on = SnowGeometry.Project(p.Route, t.At);
                int seg = Math.Min(on.Segment, p.Route.Count - 2);
                var a = p.Route[seg];
                var b = p.Route[seg + 1];
                double dx = b.X - a.X, dy = b.Y - a.Y, len = Math.Sqrt(dx * dx + dy * dy);
                if (len <= 0) continue;
                double lx = -dy / len, ly = dx / len;
                if (right) { lx = -lx; ly = -ly; }
                var at = new PointMm((int)Math.Round(t.At.X + lx * offsetMm), (int)Math.Round(t.At.Y + ly * offsetMm));
                if (SnowRules.GunTooClose(net, at)) continue;
                bool crowded = false;
                long reach = (long)SnowRules.GunSpacingMm * SnowRules.GunSpacingMm;
                for (int k = 0; k < points.Count && !crowded; k++) crowded = points[k].DistanceSquared(at) < reach;
                if (crowded) continue;
                points.Add(at);
                double yaw = Math.Atan2(lx, ly) * 180.0 / Math.PI;   // facing away from the pipe, on its own side
                aims.Add((int)Math.Round(((yaw % 360) + 360) % 360 * 100) % 36000);
            }
        }
    }

    /// <summary>
    /// Move a gun (Bug Bash 2, owner 2026-12-15: "guns moveable along with buildings"): it stands at <see cref="At"/>
    /// aimed <see cref="AimCentideg"/>, and hooks again to the nearest free hydrant within its hose (its own counts as
    /// free); with none in reach it stands unhooked. Its model and its SM-02 setting stay. One undo step.
    /// </summary>
    public sealed class MoveSnowGun : DesignCommand
    {
        public SnowId Gun { get; }
        public PointMm At { get; }
        public int AimCentideg { get; }

        public MoveSnowGun(long baseRevision, SnowId gun, PointMm at, int aimCentideg) : base(baseRevision)
        {
            Gun = gun;
            At = at;
            AimCentideg = ((aimCentideg % 36000) + 36000) % 36000;
        }

        public override string Label => "Move a gun";

        protected override CommandResult Run(DesignDocument doc)
        {
            var gun = doc.Snow.FindGun(Gun);
            if (gun == null) return Missing(doc, "That gun");
            if (SnowRules.GunTooClose(doc.Snow, At, Gun)) return Invalid(doc, SnowRules.GunTooCloseText);
            // Unhooked first, so its own hydrant is free to take it back.
            var net = doc.Snow.Put(gun.WithHydrant(SnowId.None));
            var h = SnowEdit.NearestFreeHydrant(net, At, new HashSet<SnowId>());
            net = net.Put(new SnowGun(gun.Id, gun.Model, At, h, AimCentideg, gun.Override));
            if (SnowRules.NetworkProblem(net, null, doc.Snow) is string p) return Invalid(doc, p);
            return CommandResult.Accept(doc.WithSnow(net));
        }
    }

    /// <summary>SM-02's per-gun override, on one gun or many (the lasso). One undo step.</summary>
    public sealed class SetGunOverride : DesignCommand
    {
        public IReadOnlyList<SnowId> Guns { get; }
        public GunOverride Override { get; }

        public SetGunOverride(long baseRevision, IReadOnlyList<SnowId> guns, GunOverride over) : base(baseRevision)
        {
            Guns = guns ?? Array.Empty<SnowId>();
            Override = over;
        }

        public override string Label => Override == GunOverride.On ? "Turn guns on" : Override == GunOverride.Off ? "Turn guns off" : "Set guns to Auto";

        protected override CommandResult Run(DesignDocument doc)
        {
            var net = doc.Snow;
            foreach (var id in Guns)
            {
                var g = net.FindGun(id);
                if (g == null) return Missing(doc, "That gun");
                if (g.Override != Override) net = net.Put(g.WithOverride(Override));
            }
            return ReferenceEquals(net, doc.Snow) ? CommandResult.Accept(doc) : CommandResult.Accept(doc.WithSnow(net));
        }
    }

    /// <summary>A pipe's name, size, valves and, at a pump house, which side each end joins (HY-01, HY-11; the pipe card).</summary>
    public sealed class EditSnowPipe : DesignCommand
    {
        public SnowId Id { get; }
        public string Name { get; }
        public int DiameterIn { get; }
        public bool FromClosed { get; }
        public bool ToClosed { get; }
        /// <summary>Task 4.16 HY-11: the ends' sides, or null to keep them.</summary>
        public PipeSide? FromSide { get; }
        public PipeSide? ToSide { get; }

        public EditSnowPipe(long baseRevision, SnowId id, string name, int diameterIn, bool fromClosed, bool toClosed,
                            PipeSide? fromSide = null, PipeSide? toSide = null) : base(baseRevision)
        {
            FromSide = fromSide;
            ToSide = toSide;
            Id = id;
            Name = name;
            DiameterIn = diameterIn;
            FromClosed = fromClosed;
            ToClosed = toClosed;
        }

        public override string Label => "Edit a water line";

        protected override CommandResult Run(DesignDocument doc)
        {
            var p = doc.Snow.FindPipe(Id);
            if (p == null) return Missing(doc, "That pipe");
            if (!SnowRules.ValidDiameter(DiameterIn)) return Invalid(doc, "Choose a pipe size.");
            var q = new SnowPipe(p.Id, string.IsNullOrWhiteSpace(Name) ? p.Name : Name.Trim(), DiameterIn, p.Route, p.From, p.To, FromClosed, ToClosed,
                                 FromSide ?? p.FromSide, ToSide ?? p.ToSide);
            var net = doc.Snow.Put(q);
            if (SnowRules.NetworkProblem(net) is string e) return Invalid(doc, e);
            return CommandResult.Accept(doc.WithSnow(net));
        }
    }

    /// <summary>A pump's settings and direction (HY-05 v2; the pump and pump-house cards), and a house's compressor.</summary>
    public sealed class EditSnowPump : DesignCommand
    {
        public SnowId Node { get; }
        public PumpSpec Pump { get; }
        public bool Forward { get; }
        /// <summary>The pump house's compressor (0: pump only, task 4.16 HY-11), or null to leave it.</summary>
        public int? CompressorCfm { get; }

        public EditSnowPump(long baseRevision, SnowId node, PumpSpec pump, bool forward, int? compressorCfm = null) : base(baseRevision)
        {
            Node = node;
            Pump = pump;
            Forward = forward;
            CompressorCfm = compressorCfm;
        }

        public override string Label => "Edit a pump";

        protected override CommandResult Run(DesignDocument doc)
        {
            var n = doc.Snow.FindNode(Node);
            if (n == null || !n.IsPump) return Missing(doc, "That pump");
            if (SnowRules.PumpProblem(Pump) is string pp) return Invalid(doc, pp);
            var net = doc.Snow.Put(n.WithPump(Pump).WithForward(Forward));
            if (CompressorCfm is int cfm && n.Kind == SnowNodeKind.House)
            {
                var h = net.FindHouse(n.House);
                if (h != null) net = net.Put(h.WithCompressor(cfm));
            }
            if (SnowRules.NetworkProblem(net) is string e) return Invalid(doc, e);
            return CommandResult.Accept(doc.WithSnow(net));
        }
    }

    /// <summary>A pump house's name (its card).</summary>
    public sealed class RenamePumpHouse : DesignCommand
    {
        public SnowId Id { get; }
        public string Name { get; }

        public RenamePumpHouse(long baseRevision, SnowId id, string name) : base(baseRevision)
        {
            Id = id;
            Name = name;
        }

        public override string Label => "Rename a pump house";

        protected override CommandResult Run(DesignDocument doc)
        {
            var h = doc.Snow.FindHouse(Id);
            if (h == null) return Missing(doc, "That pump house");
            string name = Name?.Trim() ?? "";
            if (DesignRules.NameProblem(name) is string p) return Invalid(doc, p);
            return name == h.Name ? CommandResult.Accept(doc) : CommandResult.Accept(doc.WithSnow(doc.Snow.Put(h.WithName(name))));
        }
    }

    /// <summary>
    /// Remove pipes, nodes, pump houses or guns (one undo step). A pipe takes its taps with it, and its end nodes when
    /// nothing else meets them; a gun on a removed hydrant stays, disconnected (MapLibre's guard, re-specified: the tool
    /// asks first). A pump house leaves a junction where its pipes met it. A node at a pipe's end can't go alone.
    /// </summary>
    public sealed class RemoveSnow : DesignCommand
    {
        public IReadOnlyList<SnowId> Ids { get; }

        public RemoveSnow(long baseRevision, IReadOnlyList<SnowId> ids) : base(baseRevision) { Ids = ids ?? Array.Empty<SnowId>(); }

        public override string Label => "Remove snowmaking";

        protected override CommandResult Run(DesignDocument doc)
        {
            var net = doc.Snow;
            foreach (var id in Ids)
            {
                if (net.FindGun(id) is SnowGun) { net = net.Without(id); continue; }
                if (net.FindPipe(id) is SnowPipe pipe) { net = RemovePipe(net, pipe); continue; }
                if (net.FindHouse(id) is PumpHouse house) { net = RemoveHouse(net, house); continue; }
                if (net.FindNode(id) is SnowNode node)
                {
                    if (node.Kind == SnowNodeKind.House) { var h = net.FindHouse(node.House); if (h != null) net = RemoveHouse(net, h); continue; }
                    if (!node.IsTap) return Invalid(doc, "That node is a pipe's end: remove the pipe instead.");
                    if (net.PipesAt(id).Count > 0) return Invalid(doc, "Pipes end on that junction: remove them first.");
                    net = Disconnect(net, id).Without(id);
                    continue;
                }
                if (doc.Snow.Contains(id.Value)) continue;   // already gone with an earlier one
                return Missing(doc, "That snowmaking part");
            }
            if (SnowRules.NetworkProblem(net) is string e) return Invalid(doc, e);
            return CommandResult.Accept(doc.WithSnow(net));
        }

        static SnowNetwork RemovePipe(SnowNetwork net, SnowPipe pipe)
        {
            foreach (var t in net.TapsOn(pipe.Id))
            {
                if (net.PipesAt(t.Id).Count > 0)
                {
                    // A junction other pipes end on stays, as a free node where it stood; a hydrant a branch ends on stays a
                    // hydrant, with its gun (finding F7: as a junction its gun hung on "a hydrant that isn't there" and
                    // the removal was refused).
                    net = net.Put(new SnowNode(t.Id, t.Kind == SnowNodeKind.Hydrant ? SnowNodeKind.Hydrant : SnowNodeKind.Junction, t.At, t.Label));
                    continue;
                }
                net = Disconnect(net, t.Id).Without(t.Id);
            }
            net = net.Without(pipe.Id);
            foreach (var end in new[] { pipe.From, pipe.To })
            {
                var n = net.FindNode(end);
                if (n == null || n.IsTap || n.Kind == SnowNodeKind.House || net.PipesAt(end).Count > 0) continue;
                // BB105: a hydrant at the line's free end lets its gun go first (the removal was refused: the gun hung on
                // "a hydrant that isn't there").
                net = Disconnect(net, end).Without(end);
            }
            return net;
        }

        static SnowNetwork RemoveHouse(SnowNetwork net, PumpHouse house)
        {
            var node = SnowRules.NodeOfHouse(net, house.Id);
            net = net.Without(house.Id);
            if (node == null) return net;
            var pipes = net.PipesAt(node.Id);
            if (pipes.Count == 0) return net.Without(node.Id);
            // The node stays as a junction where it stood; ends that fed the house's inlet join it as plain ends (HY-11).
            foreach (var p in pipes)
                if (p.SideAt(node.Id) == PipeSide.Inlet)
                    net = net.Put(p.WithSides(p.From == node.Id ? PipeSide.Discharge : p.FromSide, p.To == node.Id ? PipeSide.Discharge : p.ToSide));
            return net.Put(new SnowNode(node.Id, SnowNodeKind.Junction, node.At, net.NextLabel(SnowNodeKind.Junction)));
        }

        static SnowNetwork Disconnect(SnowNetwork net, SnowId hydrant)
        {
            var g = net.GunOn(hydrant);
            return g == null ? net : net.Put(g.WithHydrant(SnowId.None));
        }
    }
}
