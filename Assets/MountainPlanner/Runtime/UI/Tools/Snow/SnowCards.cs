using System;
using System.Collections.Generic;
using System.Globalization;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Simulation;

namespace MountainPlanner.UI.Tools
{
    /// <summary>
    /// Task 4.15's cards (the approved mockup's snowpipecard and snowgunshort): a click on a snowmaking part with no tool armed
    /// opens its card in the water card's panel. A water line shows its size, length and climb, then the stretch under the
    /// click (flow and its way, pressure at either end, friction, velocity), the whole line's friction and its pressure class
    /// margin; a hydrant its pressure and gun; a gun its mode, state, stage and, when short, what it lacks and a fix; an inline
    /// pump its state, flow and head; a pump house its pump, air and what it pumps out of and into its source. Built from
    /// the design and the last solve only, so the same answer gives the same card; every button is one undoable command.
    /// </summary>
    public static class SnowCards
    {
        public const string KeyPrefix = "snow:";
        const double PipeClassPsi = 1000, ClassWarnPsi = 800, FastFtS = 15;

        public static string Key(SnowId id) => KeyPrefix + id.Value.ToString("x16", CultureInfo.InvariantCulture);

        public static bool TryParse(string key, out SnowId id)
        {
            id = SnowId.None;
            if (key == null || !key.StartsWith(KeyPrefix, StringComparison.Ordinal)) return false;
            if (!ulong.TryParse(key.Substring(KeyPrefix.Length), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong v)) return false;
            id = new SnowId(v);
            return true;
        }

        /// <summary>
        /// The card for <paramref name="id"/>, or null when the design has no such part. <paramref name="atMm"/> is where along
        /// a water line the click landed (its route's chainage), for the "Here" rows; <paramref name="sourceName"/> names a
        /// source by its id.
        /// </summary>
        public static WaterCardModel? For(SnowNetwork net, SnowSolution sol, SnowId id, double atMm, Func<ulong, string> sourceName, bool pending,
                                          SimGunFigures figures = null, Func<ulong, string> trailName = null, SimGunTrails trails = null,
                                          Func<ulong, bool?> trailMake = null)
        {
            if (net == null) return null;
            // The solve must be of this network: one of another (an edit on its way) shows no figures.
            if (sol != null && !sol.Solved) sol = null;
            string key = Key(id);
            var rows = new List<(string, string)>();
            var acts = new List<(string, string, bool)>();
            string hint = pending ? "Updating: these figures are the last answer." : null;
            if (net.FindPipe(id) is SnowPipe pipe) return Pipe(net, sol, pipe, atMm, key, rows, acts, hint);
            if (net.FindGun(id) is SnowGun gun) return Gun(net, sol, gun, key, rows, acts, hint, figures, trailName, trails, trailMake);
            if (net.FindHouse(id) is PumpHouse house) return House(net, sol, house, key, rows, acts, hint, sourceName);
            if (net.FindNode(id) is SnowNode node)
            {
                if (node.Kind == SnowNodeKind.House && net.FindHouse(node.House) is PumpHouse h) return House(net, sol, h, Key(h.Id), rows, acts, hint, sourceName);
                if (node.Kind == SnowNodeKind.Pump) return Pump(net, sol, node, key, rows, acts, hint);
                return Node(net, sol, node, key, rows, acts, hint, sourceName);
            }
            return null;
        }

        // ---------------- why this pressure (Bug Bash 2 BB123) ----------------

        /// <summary>The card button that lights the way a part's water comes on the map (the game's, not a design command).</summary>
        public const string PathAction = "showpath";
        /// <summary>The first of the rows <see cref="Why"/> adds.</summary>
        public const string WhyRow = "Why this pressure";

        /// <summary>
        /// The rows that add a place's pressure up from its pump house (<see cref="SnowTrace"/>): what the house holds, what
        /// each booster on the way adds, what the climb takes and what friction takes (and on which line most of it), so
        /// the "Pressure" row above them is their sum. With them, the Show path button.
        /// </summary>
        static void Why(SnowNetwork net, SnowSolution sol, int node, List<(string, string)> rows, List<(string, string, bool)> acts)
        {
            if (sol == null || node < 0) return;
            var t = SnowTrace.To(sol, node);
            if (!t.Reached) return;
            rows.Add((WhyRow, "from " + PartName(net, t.Source) + " to here"));
            rows.Add((PartName(net, t.Source), "+" + SnowSnap.Psi(t.SourcePsi)));
            // A booster that adds nothing (off, or its water runs round a loop) reads "+0 psi", never "−0".
            foreach (var p in t.Pumps) rows.Add((PartName(net, p.Pump), (Math.Round(p.Psi) < 0 ? "−" : "+") + SnowSnap.Psi(Math.Abs(p.Psi))));
            if (Math.Abs(t.ClimbFt) >= 1)
                rows.Add((t.ClimbFt >= 0 ? "Climb" : "Drop", $"{ToolFormat.Length(Math.Abs(t.ClimbFt) * 0.3048)} · {(t.ClimbFt >= 0 ? "−" : "+")}{SnowSnap.Psi(Math.Abs(t.ClimbPsi))}"));
            if (t.FrictionPsi < 0.005) rows.Add(("Friction to here", "none: no water is moving on the way"));
            else if (t.FrictionPsi < 0.5) rows.Add(("Friction to here", "under 1 psi"));
            else
            {
                var most = t.Friction[0];
                foreach (var f in t.Friction) if (f.Psi > most.Psi) most = f;
                var line = net.FindPipe(most.Pipe);
                rows.Add(("Friction to here", "−" + SnowSnap.Psi(t.FrictionPsi)
                    + (t.Friction.Count > 1 && line != null ? $" · most on {SnowSnap.Name(line)} ({SnowSnap.Inches(line.DiameterIn)}) −{SnowSnap.Psi(most.Psi)}" : "")));
            }
            acts.Add((PathAction, "Show path", false));
        }

        /// <summary>The lines water takes to a part (a hydrant, a gun, a junction, or the spot of a line a card is for), source first; empty when none.</summary>
        public static List<SnowId> Path(SnowNetwork net, SnowSolution sol, SnowId id, double atMm)
        {
            var none = new List<SnowId>();
            if (net == null || sol == null || !sol.Solved) return none;
            int node = WhyNode(net, sol, id, atMm);
            if (node < 0) return none;
            var t = SnowTrace.To(sol, node);
            if (!t.Reached) return none;
            // A line's card: the line itself is on the way too.
            if (net.FindPipe(id) != null && !t.Pipes.Contains(id)) t.Pipes.Add(id);
            return t.Pipes;
        }

        /// <summary>The graph node a part's "Why" rows are for: its own, a gun's hydrant's, or the upstream end of a line's stretch at <paramref name="atMm"/>.</summary>
        static int WhyNode(SnowNetwork net, SnowSolution sol, SnowId id, double atMm)
        {
            var g = sol.Graph;
            if (net.FindGun(id) is SnowGun gun) { int gi = sol.GunIndex(gun.Id); return gi >= 0 ? g.GunNode[gi] : -1; }
            if (net.FindPipe(id) is SnowPipe p)
            {
                var stretches = SnowProfile.Stretches(sol, p);
                if (stretches.Count == 0) return -1;
                var here = atMm > stretches[stretches.Count - 1].ToMm ? stretches[stretches.Count - 1] : stretches[0];
                foreach (var s in stretches) if (atMm >= s.FromMm && atMm <= s.ToMm) { here = s; break; }
                int a = g.A[here.Link], b = g.B[here.Link];
                if (!sol.Known[a] || !sol.Known[b]) return sol.Known[a] ? a : sol.Known[b] ? b : -1;
                // The end the water comes from stands at the higher head.
                double ha = g.GradeFt[a] + sol.GradePsi[a] * HydraulicGraph.FtPerPsi, hb = g.GradeFt[b] + sol.GradePsi[b] * HydraulicGraph.FtPerPsi;
                return ha >= hb ? a : b;
            }
            return g.NodeOf(id);
        }

        /// <summary>A pump house's or a node's name for a row.</summary>
        static string PartName(SnowNetwork net, SnowId id)
        {
            if (net.FindHouse(id) is PumpHouse h) return string.IsNullOrEmpty(h.Name) ? "Pump house" : h.Name;
            if (net.FindNode(id) is SnowNode n)
            {
                if (n.Kind == SnowNodeKind.House && net.FindHouse(n.House) is PumpHouse of) return string.IsNullOrEmpty(of.Name) ? "Pump house" : of.Name;
                return SnowSnap.Label(net, n);
            }
            return "Source";
        }

        // ---------------- the readout under the pointer (Bug Bash 2 BB123) ----------------

        static readonly double[] ReadAt = new double[1];
        static readonly float[] ReadPsi = new float[1];
        /// <summary>The rows of a part's card that its readout line gives, in this order.</summary>
        static readonly string[] ReadRows = { "Now", "Status", "Flow", "Pressure", "In · out", "Adds", "Rate" };

        /// <summary>
        /// Bug Bash 2 BB123 (owner 2026-12-16: "hover on the pipe map and it tells the user in the display readout the water
        /// flow and pressure in any pipe at any location"): one line for the part under the pointer, no click. Part 2 (owner:
        /// "trim the language. Need conciseness and clarity for laymen everywhere"): short facts in the maps' own words.
        /// - A water line: its name and size, then the pressure at that spot itself and its band ("421 psi · Optimal": the head
        ///   there over the ground there, <see cref="SnowProfile.PressureAlong"/>, not the stretch's ends), the flow past it
        ///   ("406 gpm uphill") and the friction ("12 psi lost per 1,000 ft · Medium", per 100 m in metric).
        /// - Anything else (hydrant, gun, pump, pump house, intake): the figures its card leads with, in the card's words.
        /// <paramref name="psi"/> is the pressure there, <paramref name="gpm"/> the flow along the line and
        /// <paramref name="loss"/> the friction loss per 1,000 ft as the map counts it (NaN when none), for the map's colour.
        /// False when the design has no such part. Made only when the caller's key changes (it allocates).
        /// </summary>
        public static bool Readout(SnowNetwork net, SnowSolution sol, SnowId id, double atMm, IGroundHeights ground, bool pending,
                                   out string name, out string figures, out float psi) =>
            Readout(net, sol, id, atMm, ground, pending, out name, out figures, out psi, out _, out _);

        public static bool Readout(SnowNetwork net, SnowSolution sol, SnowId id, double atMm, IGroundHeights ground, bool pending,
                                   out string name, out string figures, out float psi, out float gpm, out float loss)
        {
            name = figures = null;
            psi = gpm = loss = float.NaN;
            if (net == null) return false;
            if (sol != null && !sol.Solved) sol = null;
            string tail = pending && sol != null ? " · updating" : "";
            if (net.FindPipe(id) is SnowPipe p)
            {
                name = SnowSnap.Name(p) + " · " + SnowSnap.Inches(p.DiameterIn);
                if (sol == null) { figures = "solving…"; return true; }
                var stretches = SnowProfile.Stretches(sol, p);
                if (stretches.Count == 0) { figures = "No water reaches this line"; return true; }
                var here = atMm > stretches[stretches.Count - 1].ToMm ? stretches[stretches.Count - 1] : stretches[0];
                foreach (var s in stretches) if (atMm >= s.FromMm && atMm <= s.ToMm) { here = s; break; }
                if (ground != null)
                {
                    ReadAt[0] = atMm;
                    SnowProfile.PressureAlong(sol, p, ground, ReadAt, ReadPsi);
                    psi = ReadPsi[0];
                }
                if (float.IsNaN(psi))
                {
                    // No ground to read (or off its edge): between the stretch's ends, by how far along.
                    if (double.IsNaN(here.FromPsi) || double.IsNaN(here.ToPsi)) { figures = "No water reaches here"; return true; }
                    double t = here.ToMm > here.FromMm ? Math.Min(1, Math.Max(0, (atMm - here.FromMm) / (here.ToMm - here.FromMm))) : 0;
                    psi = (float)(here.FromPsi + (here.ToPsi - here.FromPsi) * t);
                }
                double q = Math.Abs(here.Gpm);
                string at = SnowSnap.Psi(psi) + " · " + Presentation.Snowmaking.SnowMapColours.PressureWord(psi);
                gpm = (float)here.Gpm;
                if (q < 0.5) { loss = 0; figures = at + " · No water flow" + tail; return true; }
                // Which way: the stretch's end the water runs to against the end it comes from, by their ground.
                var g = sol.Graph;
                int la = g.A[here.Link], lb = g.B[here.Link];
                double ca = SnowGeometry.Project(p.Route, g.At[la]).ChainageMm, cb = SnowGeometry.Project(p.Route, g.At[lb]).ChainageMm;
                int first = ca <= cb ? la : lb, last = ca <= cb ? lb : la;
                int from = here.Gpm >= 0 ? first : last, to = here.Gpm >= 0 ? last : first;
                string way = g.GradeFt[to] > g.GradeFt[from] + 1 ? " uphill" : g.GradeFt[to] < g.GradeFt[from] - 1 ? " downhill" : "";
                bool imperial = Presentation.DisplayUnits.Current == Domain.Measure.UnitSystem.Imperial;
                double per = here.LengthFt > 0 ? here.FrictionPsi / here.LengthFt * 1000 : 0;
                loss = Presentation.Snowmaking.SnowMapColours.Loss((float)per, (float)here.VelocityFtS);
                string step = Presentation.Snowmaking.SnowMapColours.LossWords[Presentation.Snowmaking.SnowMapColours.LossStep(loss)];
                string friction = (imperial ? $"{SnowSnap.Psi(per)} lost per 1,000 ft" : $"{SnowSnap.Psi(per / 3.048)} lost per 100 m") + " · " + step
                                  + (here.VelocityFtS > FastFtS ? " (fast water)" : "");
                figures = at + " · " + ToolFormat.Gpm(q) + way + " · " + friction + tail;
                return true;
            }
            var card = For(net, sol, id, atMm, _ => null, pending);
            if (card == null) return false;
            var m = card.Value;
            name = string.IsNullOrEmpty(m.Name) ? m.Kind : m.Name;
            var parts = new List<string>(4);
            foreach (string want in ReadRows)
                foreach (var row in m.Rows)
                    if (row.K == want && !string.IsNullOrEmpty(row.V)) { parts.Add(want == "Flow" || want == "Pressure" || want == "Now" || want == "Status" ? row.V : want + " " + row.V); break; }
            figures = string.Join(" · ", parts) + tail;
            if (sol != null)
            {
                if (net.FindGun(id) != null) { int gi = sol.GunIndex(id); if (gi >= 0) psi = sol.GunPsi[gi]; }
                else { int n = sol.Graph.NodeOf(id); if (n >= 0 && sol.Known[n]) psi = sol.GradePsi[n]; }
            }
            return true;
        }

        // ---------------- a water line ----------------

        static WaterCardModel Pipe(SnowNetwork net, SnowSolution sol, SnowPipe p, double atMm, string key, List<(string, string)> rows, List<(string, string, bool)> acts, string hint)
        {
            double lengthM = SnowGeometry.Length(p.Route) / 1000.0;
            var g = sol?.Graph;
            double climbFt = double.NaN;
            if (g != null)
            {
                int a = g.NodeOf(p.From), b = g.NodeOf(p.To);
                if (a >= 0 && b >= 0) climbFt = g.GradeFt[b] - g.GradeFt[a];
            }
            int hydrants = 0, guns = 0;
            foreach (var t in net.HydrantsOn(p.Id))
            {
                hydrants++;
                if (net.GunOn(t.Id) != null) guns++;
            }
            rows.Add(("Diameter", SnowSnap.Inches(p.DiameterIn)));
            rows.Add(("Length", ToolFormat.Length(lengthM) + (double.IsNaN(climbFt) ? "" : $" · {(climbFt >= 0 ? "climbs" : "drops")} {ToolFormat.Length(Math.Abs(climbFt) * 0.3048)}")));
            rows.Add(("Hydrants", $"{hydrants} · {SnowSnap.Count(guns, "gun")}"));
            var stretches = SnowProfile.Stretches(sol, p);
            if (stretches.Count == 0)
                rows.Add(("Water", sol == null ? "solving…" : "none reaches this line"));
            else
            {
                var here = stretches[0];
                foreach (var s in stretches) if (atMm >= s.FromMm && atMm <= s.ToMm) { here = s; break; }
                int la = g.A[here.Link], lb = g.B[here.Link];
                string ends = NodeName(net, g, la) + "–" + NodeName(net, g, lb);
                if (!double.IsNaN(here.FromPsi) || !double.IsNaN(here.ToPsi))
                {
                    double q = Math.Abs(here.Gpm);
                    // Downstream is where the flow goes: the stretch's far end when it runs with the route.
                    bool withRoute = here.Gpm >= 0;
                    double upPsi = withRoute ? here.FromPsi : here.ToPsi, downPsi = withRoute ? here.ToPsi : here.FromPsi;
                    rows.Add(("Here", ends));
                    if (q < 0.5) rows.Add(("Flow", "none: nothing past here is running"));
                    else
                    {
                        string way = "";
                        int to = withRoute ? (here.ToMm >= here.FromMm ? lb : la) : la;
                        int from = to == lb ? la : lb;
                        if (g.GradeFt[to] > g.GradeFt[from] + 1) way = " · uphill";
                        else if (g.GradeFt[to] < g.GradeFt[from] - 1) way = " · downhill";
                        rows.Add(("Flow", ToolFormat.Gpm(q) + way));
                    }
                    rows.Add(("Pressure", $"{SnowSnap.Psi(upPsi)} → {SnowSnap.Psi(downPsi)}"));
                    rows.Add(("Friction", $"{SnowSnap.Psi(here.FrictionPsi)} in {ToolFormat.Length(here.LengthFt * 0.3048)}"));
                    rows.Add(("Velocity", SnowSnap.Speed(here.VelocityFtS) + (here.VelocityFtS > FastFtS ? " · over 15 ft/s" : "")));
                }
                else rows.Add(("Water", "none reaches here"));
                double friction = 0, hi = double.NaN;
                foreach (var s in stretches)
                {
                    friction += s.FrictionPsi;
                    foreach (int n in new[] { g.A[s.Link], g.B[s.Link] })
                        if (sol.Known[n] && (double.IsNaN(hi) || sol.PipePsi[n] > hi)) hi = sol.PipePsi[n];
                }
                rows.Add(("Friction, whole line", SnowSnap.Psi(friction)));
                if (!double.IsNaN(hi)) rows.Add(("Pipe limit", Limit(hi)));
            }
            if (sol != null) Why(net, sol, WhyNode(net, sol, p.Id, atMm), rows, acts);   // BB123: to the stretch under the click
            rows.Add(("Valves", Valves(p)));
            // SG-06 (owner 2026-11-19: one pipe): the air line runs in the same trench; its compressors are the houses this
            // line's water connects to.
            var houses = new List<string>();
            int comp = g != null && g.NodeOf(p.From) is int f && f >= 0 ? g.Component[f] : -1;
            if (comp >= 0)
                foreach (var h in net.Houses)
                {
                    var hn = SnowRules.NodeOfHouse(net, h.Id);
                    int hi2 = hn != null ? g.NodeOf(hn.Id) : -1;
                    if (hi2 >= 0 && g.Component[hi2] == comp) houses.Add(h.Name);
                }
            rows.Add(("Air", "laid alongside" + (houses.Count > 0 ? " · from " + string.Join(", ", houses) : "")));
            int i = Array.IndexOf(SnowRules.Diameters, p.DiameterIn);
            if (i >= 0 && i + 1 < SnowRules.Diameters.Length) acts.Add(("upsize", $"Upsize to {SnowRules.Diameters[i + 1]} in", false));
            if (i > 0) acts.Add(("downsize", $"Down to {SnowRules.Diameters[i - 1]} in", false));
            acts.Add(("valvefrom", p.FromClosed ? "Open start valve" : "Close start valve", p.FromClosed));
            acts.Add(("valveto", p.ToClosed ? "Open end valve" : "Close end valve", p.ToClosed));
            // HY-11: an end at a pump house joins its inlet or its discharge; the card swaps it.
            foreach (var (end, side, act) in new[] { (p.From, p.FromSide, "sidefrom"), (p.To, p.ToSide, "sideto") })
            {
                var n = net.FindNode(end);
                if (n == null || n.Kind != SnowNodeKind.House) continue;
                string house = net.FindHouse(n.House)?.Name ?? "Pump house";
                rows.Add((house, side == PipeSide.Inlet ? "into its inlet (it pumps this water)" : "from its discharge"));
                acts.Add((act, side == PipeSide.Inlet ? "Join its discharge" : "Feed its inlet", false));
            }
            string takes = AddRemove(net, p.Id, rows, acts);
            return new WaterCardModel
            {
                Key = key, Kind = "Water line", Name = SnowSnap.Name(p), Renamable = true, Rows = rows.ToArray(), Actions = acts.ToArray(),
                Hint = Join(Join(hint, "Click the name to rename it. Pressure at ground level; the pipe limit is read where the pipe is buried."), takes),
            };
        }

        /// <summary>BB123 part 2: the pipe limit against the highest pressure in the pipe ("1,000 psi · 103 spare", or "· over by 103").</summary>
        static string Limit(double hi) =>
            SnowSnap.Psi(PipeClassPsi) + " · " + (hi > PipeClassPsi ? $"over by {SnowSnap.Psi(hi - PipeClassPsi)}" : $"{SnowSnap.Psi(PipeClassPsi - hi)} spare");

        static string Valves(SnowPipe p)
        {
            if (p.FromClosed && p.ToClosed) return "both ends closed";
            if (p.FromClosed) return "start closed · end open";
            if (p.ToClosed) return "start open · end closed";
            return "open";
        }

        // ---------------- a gun ----------------

        static WaterCardModel Gun(SnowNetwork net, SnowSolution sol, SnowGun gun, string key, List<(string, string)> rows, List<(string, string, bool)> acts, string hint,
                                  SimGunFigures figures, Func<ulong, string> trailName, SimGunTrails trails, Func<ulong, bool?> trailMake)
        {
            var spec = GunCatalog.Spec(gun.Model);
            var hydrant = gun.Hydrant.IsNone ? null : net.FindNode(gun.Hydrant);
            int gi = sol != null ? sol.GunIndex(gun.Id) : -1;
            var state = gi >= 0 ? sol.GunStates[gi] : GunState.Idle;
            float psi = gi >= 0 ? sol.GunPsi[gi] : float.NaN;
            int stage = gi >= 0 ? sol.GunStage[gi] : 0;
            // Commit 3 (SM-01 v2, SM-02 v5): the trail it belongs to (the worker's map as of its last solve, else the hour's
            // figures), whether it was set by hand against its trail's switch and, on Auto, why it waits.
            int fi = figures?.IndexOf(gun.Id.Value) ?? -1;
            bool mapped = trails != null ? Array.BinarySearch(trails.GunIds, gun.Id.Value) >= 0 : fi >= 0;
            ulong trail = trails != null ? trails.TrailOf(gun.Id.Value) : fi >= 0 ? figures.Trail[fi] : 0;
            string trailText = trail != 0 ? trailName?.Invoke(trail) ?? "its trail" : null;
            rows.Add(("Mode", gun.Override == GunOverride.On ? "On" : gun.Override == GunOverride.Off ? "Off"
                              : trailText != null ? $"Auto · by the weather, until {trailText}'s target" : mapped ? "Auto · by the weather (on no trail, no target)" : "Auto"));
            if (mapped) rows.Add(("Trail", trailText ?? "none: its snow lands on no trail"));
            if (trail != 0 && trailMake?.Invoke(trail) is bool make && gun.Override != (make ? GunOverride.Auto : GunOverride.Off))
                rows.Add(("Set by hand", make ? $"{trailText} is making snow" : $"{trailText} has Make snow off"));
            string now = sol == null ? "solving…" : hydrant == null ? "not on a hydrant" : Now(state, gun.Override);
            // An Auto gun's reason comes from the worker's hour (the figures), so it shows while the screen's solve is pending
            // (a paused clock) too.
            if (hydrant != null && gun.Override == GunOverride.Auto && (sol == null || state == GunState.Idle) && fi >= 0)
                now = AutoNow(spec, (SimWorld.AutoWhy)figures.AutoWhy[fi], trailText) ?? now;
            rows.Add(("Now", now));
            if (stage > 0)
            {
                var st = spec.Steps[Math.Min(stage, spec.StepCount) - 1];
                bool runs = state == GunState.Running || state == GunState.RunningWarm;
                rows.Add((runs ? "Step" : "Would run at", $"{spec.StepText(stage)} · {st.Conditions} · {st.WaterGpm} gpm" + (spec.HillAir ? $" · {st.AirCfm} cfm" : "")));
            }
            if (hydrant != null)
            {
                double hose = Math.Sqrt(gun.At.DistanceSquared(hydrant.At)) / 1000.0;
                rows.Add(("Hydrant", $"{SnowSnap.Label(net, hydrant)} · {ToolFormat.Length(hose)} hose"));
            }
            if (!float.IsNaN(psi))
            {
                // BB123 part 2: in the maps' words, then what the gun needs and what is left over.
                rows.Add(("Pressure", SnowSnap.Psi(psi) + " · " + Presentation.Snowmaking.SnowMapColours.PressureWord(psi)));
                double spare = Math.Round(psi) - spec.MinPsi;
                rows.Add(("Gun needs", SnowSnap.Psi(spec.MinPsi) + " · " + (spare >= 0 ? $"{SnowSnap.Psi(spare)} spare" : $"short by {SnowSnap.Psi(-spare)}")));
            }
            if (Presentation.Snowmaking.GunStatus.OverLimit(sol, gun, out double pipePsi)) rows.Add(("Pipe limit", Limit(pipePsi)));
            if (gi >= 0) Why(net, sol, sol.Graph.GunNode[gi], rows, acts);   // BB123
            rows.Add(("Model", ModelLine(spec)));
            GunFigureRows(spec, figures, gun.Id.Value, rows);
            string advice = null;
            if (state == GunState.ShortOfPressure && hydrant != null && !float.IsNaN(psi))
            {
                var line = net.FindPipe(hydrant.Host);
                int i = line != null ? Array.IndexOf(SnowRules.Diameters, line.DiameterIn) : -1;
                bool canUp = i >= 0 && i + 1 < SnowRules.Diameters.Length;
                advice = $"Needs {spec.MinPsi} psi, has {Math.Max(0, Math.Round(psi)):0}: "
                         + (canUp ? $"upsize {SnowSnap.Name(line)} to {SnowRules.Diameters[i + 1]} in, or add an inline pump below it." : "add an inline pump below it.");
                if (canUp) acts.Add(("gunupsize", $"Upsize {SnowSnap.Name(line)}", false));
            }
            else if (state == GunState.Waiting)
                advice = "The pumps can't feed every gun asked at once, so trails take turns (higher priority first, and a trail "
                       + "already running keeps its turn). It starts when water frees up; a bigger pipe or more pumping runs more at once.";
            else if (state == GunState.ShortOfAir) advice = "Its pump house's compressor is full: add air on the pump house's card, or turn other guns off.";
            else if (state == GunState.NoWater) advice = "No water reaches its hydrant: check for a closed valve, a pump facing the wrong way, or a missing pump house.";
            else if (state == GunState.SourceLow) advice = "Its water source is at its floor (a pond's minimum pool, a lake's drawdown limit), so the intake is shut. "
                                                         + "It starts again as the source refills; a bigger pond or a second source keeps more guns running.";
            else if (state == GunState.RunningWarm) advice = $"It's forced on above {spec.StartTenthsF / 10.0:0.#}°F wet bulb: it draws water and makes no snow.";
            acts.Insert(0, ("auto", "Auto", gun.Override == GunOverride.Auto));
            acts.Insert(1, ("on", "On", gun.Override == GunOverride.On));
            acts.Insert(2, ("off", "Off", gun.Override == GunOverride.Off));
            acts.Add((MoveAction, "Move", false));
            AddRemove(net, gun.Id, rows, acts);
            // Task 4.16 commit 3 (owner 2026-12-06): the gun's type symbol in its status light (the map pin's ring colour).
            var status = Presentation.Snowmaking.GunStatus.Of(gun.Override, hydrant != null, fi >= 0 && figures.SnowNowFt3[fi] > 0, state,
                                                              Presentation.Snowmaking.GunStatus.OverLimit(sol, gun, out _));
            return new WaterCardModel
            {
                Key = key, Kind = "Snow gun", Name = "Gun" + (hydrant != null ? " at " + SnowSnap.Label(net, hydrant) : ""), Renamable = false,
                Rows = rows.ToArray(), Actions = acts.ToArray(), Hint = Join(advice, hint),
                Icon = GunIcon(gun.Model), IconColour = Presentation.Snowmaking.SnowGunIconsView.ColourOf(status.Light),
            };
        }

        /// <summary>The HUD symbol for a gun model (task 4.16 commit 3): stick, ground gun, or the fan gun on its carriage or
        /// its tower (the same profiles as the map's pins, owner 2026-12-06).</summary>
        public static string GunIcon(GunModel m) => m == GunModel.Ground ? "s-gun-ground"
            : m == GunModel.SuperLynx ? "s-gun-fan" : m == GunModel.SuperLynxTower ? "s-gun-fan-tower" : "s-gun-stick";

        /// <summary>Why an Auto gun waits (SM-02 v5), or null.</summary>
        static string AutoNow(GunSpec spec, SimWorld.AutoWhy why, string trail)
        {
            switch (why)
            {
                case SimWorld.AutoWhy.TooWarm:
                    return $"waiting for {(spec.StartTenthsF - Pacing.Default.AutoStartUnderTenthsF) / 10.0:0.#}°F wet bulb";
                case SimWorld.AutoWhy.TargetMet: return $"{trail ?? "its trail"}'s target is met";
                default: return null;
            }
        }

        static string Now(GunState s, GunOverride o)
        {
            switch (s)
            {
                case GunState.Running: return "making snow";
                case GunState.RunningWarm: return "running, too warm for snow";
                case GunState.ShortOfPressure: return "short of pressure";
                case GunState.Waiting: return "waiting for water, next in line";
                case GunState.ShortOfAir: return "short of air";
                case GunState.NoWater: return "no water reaches its hydrant";
                case GunState.SourceLow: return "its source is at its floor";
                case GunState.TooWarm: return "too warm to start";
                default: return o == GunOverride.Off ? "off" : "waiting";
            }
        }

        // ---------------- an inline pump ----------------

        static WaterCardModel Pump(SnowNetwork net, SnowSolution sol, SnowNode n, string key, List<(string, string)> rows, List<(string, string, bool)> acts, string hint)
        {
            var line = net.FindPipe(n.Host);
            rows.Add(("On", line != null ? SnowSnap.Name(line) : "—"));
            int k = PumpLink(sol, n.Id);
            if (sol == null) rows.Add(("Status", "solving…"));
            else if (k < 0) rows.Add(("Status", "not in the solve"));
            else
            {
                var g = sol.Graph;
                rows.Add(("Status", PumpStatus(sol.PumpStates[k], n.Pump.On, sol, g, k)));
                double q = sol.LinkGpm[k];
                rows.Add(("Flow", ToolFormat.Gpm(Math.Max(0, q))));
                bool known = sol.Known[g.A[k]] && sol.Known[g.B[k]];
                if (known)
                {
                    double pin = sol.GradePsi[g.A[k]], pout = sol.GradePsi[g.B[k]];
                    rows.Add(("In · out", $"{SnowSnap.Psi(pin)} → {SnowSnap.Psi(pout)}"));
                    // BB132: under its setpoint (the pipe limit or its power holds it), it says of how much.
                    rows.Add(("Adds", "+" + SnowSnap.Psi(Math.Max(0, pout - pin)) + (SnowPumps.Read(sol, k).Short ? " of " + SnowSnap.Psi(n.Pump.BoostPsi) : "")));
                }
            }
            rows.Add(("Setpoint", $"+{SnowSnap.Psi(n.Pump.BoostPsi)} · {n.Pump.Hp:N0} hp at {n.Pump.EfficiencyPermille / 10}%"));
            // BB121 (owner 2026-12-16): its size is a choice here; this is what the size buys.
            rows.Add(("Holds it to", ToolFormat.Gpm(SnowPumps.HoldsGpm(n.Pump))));
            // BB131 (HY-06 v3): the one-way valves that keep its water from running back to its inlet, by their lines.
            if (sol != null && OneWayLines(net, sol.Graph, n.Id) is string valves)
            {
                rows.Add(("One-way valves", valves));
                hint = Join(hint, "One-way valves on those lines keep its water from running back to its inlet; water can still go up them.");
            }
            // Bug Bash 2 (the boosters' loop): a pump whose water finds a way round to its own inlet says so, with the valve that ends it.
            if (Loop(sol, n.Id) is SnowDiagnostic loop)
            {
                rows.Add(("Loop", LoopText(loop.Text)));
                var shut = net.FindPipe(loop.Other);
                if (shut != null) acts.Add((LoopKey(shut.Id, loop.OtherFrom), "Close valve on " + SnowSnap.Name(shut), false));
                hint = Join(hint, "Its water runs round a loop of lines back to its own inlet, so most of its boost is spent pushing water round: a closed valve on the loop makes it a one-way run.");
            }
            acts.Add(("flip", "Flip", false));
            acts.Add(("pumpon", n.Pump.On ? "Turn off" : "Turn on", n.Pump.On));
            acts.Add(("boostdown", "−25 psi", false));
            acts.Add(("boostup", "+25 psi", false));
            if (n.Pump.Hp > SnowRules.MinBoosterHp) acts.Add(("hpdown", $"−{SnowRules.BoosterHpStep} hp", false));
            if (n.Pump.Hp < SnowRules.MaxBoosterHp) acts.Add(("hpup", $"+{SnowRules.BoosterHpStep} hp", false));
            AddRemove(net, n.Id, rows, acts);
            return new WaterCardModel
            {
                Key = key, Kind = "Inline pump", Name = SnowSnap.Label(net, n), Renamable = false, Rows = rows.ToArray(), Actions = acts.ToArray(),
                Hint = Join(hint, "It holds its setpoint while its power lasts: more horsepower holds it for more water. Off, it passes water forward only."),
            };
        }

        static string PumpStatus(PumpState s, bool on, SnowSolution sol, HydraulicGraph g, int k)
        {
            if (!on) return "off: passes water forward only";
            bool sucWet = sol.Known[g.A[k]], disWet = sol.Known[g.B[k]];
            if (!sucWet && disWet) return "faces away from the water: flip it";
            if (!sucWet) return "no water reaches it";
            switch (s)
            {
                case PumpState.PowerLimited: return "at its power limit";
                case PumpState.Throttled: return "held to the pipe limit";
                case PumpState.NoForwardFlow: return "can't push: the water past it stands higher";
                default: return sol.LinkGpm[k] < 0.5 ? "nothing past it is running" : "holding its setpoint";
            }
        }

        /// <summary>The lines that carry this pump's one-way valves ("Line 7, Line 11"), or null when it has none.</summary>
        static string OneWayLines(SnowNetwork net, HydraulicGraph g, SnowId pump)
        {
            string lines = null;
            SnowId last = SnowId.None;
            foreach (var v in SnowPumps.OneWays(net, g, pump))
            {
                if (v.Pipe == last) continue;   // two stretches of one line: named once
                last = v.Pipe;
                var p = net.FindPipe(v.Pipe);
                if (p != null) lines = lines == null ? SnowSnap.Name(p) : lines + ", " + SnowSnap.Name(p);
            }
            return lines;
        }

        /// <summary>HY-09's diagnostic 24 for this pump, when its water runs round a loop back to its own inlet.</summary>
        static SnowDiagnostic? Loop(SnowSolution sol, SnowId pump)
        {
            if (sol == null) return null;
            foreach (var d in sol.Graph.Diagnostics) if (d.Code == 24 && d.On == pump) return d;
            return null;
        }

        /// <summary>The card's Loop row: the lines the water runs round, from the diagnostic's sentence.</summary>
        static string LoopText(string text)
        {
            int a = text.IndexOf('('), b = text.IndexOf(')');
            return a >= 0 && b > a ? "water runs back to its inlet " + text.Substring(a + 1, b - a - 1) : "water runs back to its inlet";
        }

        const string LoopAction = "closeloop-";
        static string LoopKey(SnowId pipe, bool from) => LoopAction + pipe.Value.ToString("x16") + (from ? "-f" : "-t");

        static int PumpLink(SnowSolution sol, SnowId node)
        {
            if (sol == null) return -1;
            var g = sol.Graph;
            for (int k = 0; k < g.LinkCount; k++) if (g.LinkKind[k] == HLinkKind.Pump && g.LinkDesign[k] == node) return k;
            return -1;
        }

        // ---------------- the numbers on the map (Bug Bash 2 BB123 part 2) ----------------

        /// <summary>
        /// The figure beside a part's name on the map that is on (null: none): on Water flow a line's most water, a pump
        /// house's water out and a booster's "+450 psi · 638 gpm"; on Water pressure the psi where a line's water ends, a pump
        /// house's out and a booster's "208 → 658 psi", and a hydrant's when it is under what every gun needs; on Friction
        /// loss a line's loss end to end ("−41 psi"). Made only when the map, the network or the answer changes.
        /// </summary>
        public static string MapFigure(SnowNetwork net, SnowSolution sol, SnowId id, Presentation.Snowmaking.SnowMap map)
        {
            if (net == null || sol == null || !sol.Solved || map == Presentation.Snowmaking.SnowMap.None) return null;
            var g = sol.Graph;
            if (net.FindPipe(id) is SnowPipe p)
            {
                var stretches = SnowProfile.Stretches(sol, p);
                if (stretches.Count == 0) return null;
                double most = 0, friction = 0, net0 = 0;
                foreach (var s in stretches)
                {
                    most = Math.Max(most, Math.Abs(s.Gpm));
                    friction += s.FrictionPsi;
                    net0 += s.Gpm;
                }
                switch (map)
                {
                    case Presentation.Snowmaking.SnowMap.Flow: return most < 0.5 ? null : ToolFormat.Gpm(most);
                    case Presentation.Snowmaking.SnowMap.Friction: return friction < 0.5 ? null : "−" + SnowSnap.Psi(friction);
                    default:
                        // Where the water ends: the far end the way it flows (the route's end with nothing moving).
                        double end = net0 >= 0 ? stretches[stretches.Count - 1].ToPsi : stretches[0].FromPsi;
                        return double.IsNaN(end) ? null : "→ " + SnowSnap.Psi(end);
                }
            }
            SnowNode node = net.FindHouse(id) is PumpHouse h ? SnowRules.NodeOfHouse(net, h.Id) : net.FindNode(id);
            if (node == null) return null;
            if (node.Kind == SnowNodeKind.Hydrant)
            {
                if (map != Presentation.Snowmaking.SnowMap.Pressure) return null;
                int n = g.NodeOf(node.Id);
                return n >= 0 && sol.Known[n] && sol.GradePsi[n] < Presentation.Snowmaking.SnowMapColours.OptimalPsi ? SnowSnap.Psi(sol.GradePsi[n]) : null;
            }
            if (node.Kind != SnowNodeKind.House && node.Kind != SnowNodeKind.Pump) return null;
            int k = PumpLink(sol, node.Id);
            if (k < 0) return null;
            double q = Math.Max(0, sol.LinkGpm[k]);
            bool known = sol.Known[g.A[k]] && sol.Known[g.B[k]];
            double pin = known ? sol.GradePsi[g.A[k]] : double.NaN, pout = sol.Known[g.B[k]] ? sol.GradePsi[g.B[k]] : double.NaN;
            bool house = node.Kind == SnowNodeKind.House;
            switch (map)
            {
                case Presentation.Snowmaking.SnowMap.Flow:
                    return house || !known ? ToolFormat.Gpm(q) : "+" + SnowSnap.Psi(Math.Max(0, pout - pin)) + " · " + ToolFormat.Gpm(q);
                case Presentation.Snowmaking.SnowMap.Pressure:
                    if (double.IsNaN(pout)) return null;
                    return house || !known ? "out " + SnowSnap.Psi(pout) : $"{Math.Round(pin):#,0} → {SnowSnap.Psi(pout)}";
                default: return null;
            }
        }

        /// <summary>
        /// Bug Bash 2 BB123 part 2: a trail's figure on the Water flow map, "7 guns · 406 gpm": the guns on its runs and the
        /// water those running draw in <paramref name="sol"/> ("7 guns" alone when none draws; null: no gun on it, or no
        /// answer yet).
        /// </summary>
        public static string TrailFigure(SnowNetwork net, SnowSolution sol, ICollection<ulong> runs, Func<ulong, ulong> trailOf)
        {
            if (net == null || sol == null || runs == null || runs.Count == 0 || trailOf == null) return null;
            int guns = 0;
            long gpm = 0;
            foreach (var gun in net.Guns)
            {
                if (!runs.Contains(trailOf(gun.Id.Value))) continue;
                guns++;
                int gi = sol.GunIndex(gun.Id);
                if (gi < 0) continue;
                var state = sol.GunStates[gi];
                int stage = sol.GunStage[gi];
                if ((state != GunState.Running && state != GunState.RunningWarm) || stage <= 0) continue;
                var spec = GunCatalog.Spec(gun.Model);
                gpm += spec.Steps[Math.Min(stage, spec.StepCount) - 1].WaterGpm;
            }
            if (guns == 0) return null;
            string count = guns == 1 ? "1 gun" : $"{guns:N0} guns";
            return gpm > 0 ? count + " · " + ToolFormat.Gpm(gpm) : count;   // owner 2026-12-16: no "0 gpm" on an idle trail
        }

        // ---------------- a pump house ----------------

        static WaterCardModel House(SnowNetwork net, SnowSolution sol, PumpHouse h, string key, List<(string, string)> rows, List<(string, string, bool)> acts, string hint, Func<ulong, string> sourceName)
        {
            var node = SnowRules.NodeOfHouse(net, h.Id);
            var spec = node?.Pump ?? PumpSpec.House;
            rows.Add(("Pump", $"{spec.Hp:N0} hp at {spec.EfficiencyPermille / 10}% · holds {SnowSnap.Psi(spec.BoostPsi)}"));
            rows.Add(("Holds it to", ToolFormat.Gpm(SnowPumps.HoldsGpm(spec))));
            double q = 0;
            int k = node != null ? PumpLink(sol, node.Id) : -1;
            if (sol == null) rows.Add(("Now", "solving…"));
            else if (k >= 0)
            {
                var g = sol.Graph;
                q = Math.Max(0, sol.LinkGpm[k]);
                rows.Add(("Now", (sol.Known[g.B[k]] ? SnowSnap.Psi(sol.GradePsi[g.B[k]]) + " · " : "") + ToolFormat.Gpm(q)));
                rows.Add(("Status", PumpStatus(sol.PumpStates[k], spec.On, sol, g, k)));
                int c = g.Component[g.B[k]];
                if (c >= 0 && c < sol.AirDrawn.Length) rows.Add(("Air", $"{sol.AirDrawn[c]:N0} of {h.CompressorCfm:N0} cfm"));
                if (sol.WhatIf && c >= 0)
                {
                    // BB122: with every gun asked, how many on this house's network run at once (trails take turns).
                    int asked = 0, runs = 0;
                    for (int i = 0; i < g.Guns.Length; i++)
                    {
                        if (g.GunNode[i] < 0 || g.Component[g.GunNode[i]] != c || sol.GunStates[i] == GunState.Idle) continue;
                        asked++;
                        if (sol.GunStates[i] == GunState.Running || sol.GunStates[i] == GunState.RunningWarm) runs++;
                    }
                    if (asked > 0) rows.Add(("At once", $"can run about {runs:N0} of {asked:N0} guns"));
                }
            }
            if (k < 0 || sol == null) rows.Add(("Air", h.CompressorCfm == 0 ? "pump only" : $"{h.CompressorCfm:N0} cfm"));
            // HY-11: its water is its source in reach, a pipe at its inlet, both, or neither.
            string src = h.Source != 0 ? sourceName?.Invoke(h.Source) : null;
            var feeds = new List<string>();
            if (node != null)
                foreach (var p in net.PipesAt(node.Id)) if (p.SideAt(node.Id) == PipeSide.Inlet) feeds.Add(SnowSnap.Name(p));
            bool far = false;
            if (sol != null && node != null) foreach (var d in sol.Graph.Diagnostics) far |= d.Code == 21 && d.On == node.Id;
            string water = !string.IsNullOrEmpty(src) && !far ? src : null;
            if (far) water = (src ?? "Its source") + " · too far (over 300 ft)";
            if (feeds.Count > 0) water = (water != null && !far ? water + " · and " : "") + "Fed by pipe from " + string.Join(", ", feeds);
            rows.Add(("Source", water ?? "No water"));
            long used = SnowRules.FloorUsed(spec.Hp, h.CompressorCfm);
            rows.Add(("Floor", $"{used / 100:N0} of {SnowRules.FloorHundredths / 100:N0} sq ft"));
            // SI-10: what it draws from its source, and how much of that fills a pond through an outlet.
            double fill = 0, into = 0;
            var intoFrom = new List<string>();
            if (sol != null)
            {
                var g = sol.Graph;
                for (int j = 0; j < g.LinkCount; j++)
                {
                    if (g.LinkKind[j] != HLinkKind.Outlet) continue;
                    double f = Math.Max(0, sol.LinkGpm[j]);
                    if (f < 0.5) continue;
                    var outlet = net.FindNode(g.LinkDesign[j]);
                    if (outlet == null) continue;
                    if (k >= 0 && g.Component[g.A[j]] == g.Component[g.B[k]]) fill += f;
                    if (outlet.Source == h.Source && h.Source != 0) into += f;
                }
                foreach (var other in net.Houses)
                {
                    if (other.Id == h.Id) continue;
                    // A house feeding an outlet in this house's source names itself in Pumped in.
                    var on = SnowRules.NodeOfHouse(net, other.Id);
                    int ok = on != null ? PumpLink(sol, on.Id) : -1;
                    if (ok < 0) continue;
                    for (int j = 0; j < g.LinkCount; j++)
                        if (g.LinkKind[j] == HLinkKind.Outlet && sol.LinkGpm[j] > 0.5 && g.Component[g.A[j]] == g.Component[g.B[ok]]
                            && net.FindNode(g.LinkDesign[j])?.Source == h.Source) { intoFrom.Add(other.Name); break; }
                }
            }
            rows.Add(("Pumped out", ToolFormat.Gpm(q) + (fill > 0.5 ? $" · {ToolFormat.Gpm(fill)} of it to fill a pond" : "")));
            rows.Add(("Pumped in", into > 0.5 ? ToolFormat.Gpm(into) + (intoFrom.Count > 0 ? " from " + string.Join(", ", intoFrom) : "") : "none"));
            acts.Add(("setdown", "−25 psi", false));
            acts.Add(("setup", "+25 psi", false));
            acts.Add(("airdown", "−500 cfm", false));
            acts.Add(("airup", "+500 cfm", false));
            if (spec.Hp > SnowRules.MinHouseHp) acts.Add(("hpdown", $"−{SnowRules.HouseHpStep} hp", false));
            if (spec.Hp < SnowRules.MaxHouseHp) acts.Add(("hpup", $"+{SnowRules.HouseHpStep} hp", false));
            AddRemove(net, h.Id, rows, acts);
            return new WaterCardModel
            {
                Key = key, Kind = "Pump house", Name = h.Name, Renamable = true, Rows = rows.ToArray(), Actions = acts.ToArray(),
                Hint = Join(hint, "Click the name to rename it. The pump holds its setpoint while its power lasts. Remove leaves a junction where its lines met."),
            };
        }

        // ---------------- a hydrant, junction, intake or outlet ----------------

        /// <summary>
        /// Task 4.16: the gun's live figures from the worker's last face hour (SG-05 v2): its snow per game hour now, tonight's
        /// and the season's snow, the water it drew and its hours; nothing before its network has run an hour.
        /// </summary>
        static void GunFigureRows(GunSpec spec, SimGunFigures f, ulong id, List<(string, string)> rows)
        {
            int i = f?.IndexOf(id) ?? -1;
            if (i < 0) return;
            if (f.Why[i] == (byte)SimWorld.GunWhy.Wind) rows.Add(("Snow now", $"stopped: wind over the limit ({f.WindMph} mph)"));
            else if (f.Why[i] == (byte)SimWorld.GunWhy.NoSource) rows.Add(("Snow now", "none: its source gave no water"));
            else if (f.SnowNowFt3[i] > 0) rows.Add(("Snow now", $"{f.SnowNowFt3[i]:#,0} ft³ a game hour · {f.GpmNow[i]} gpm"));
            rows.Add(("Tonight", $"{Ft3(f.TonightFt3[i])} of snow since noon"));
            rows.Add(("Season", $"{Ft3(f.SeasonFt3[i])} of snow · {f.SeasonGallons[i]:#,0} gal · {f.RunHours[i]:#,0} h run"));
        }

        static string Ft3(float ft3) => ft3 >= 43_560f ? $"{ft3 / 43_560f:0.00} acre-ft" : $"{ft3:#,0} ft³";

        /// <summary>SG-03 v2: a model's throw, its steps' water range and what it starts at.</summary>
        public static string ModelLine(GunSpec spec) =>
            $"{spec.Name} · throws {spec.ThrowFt} ft · {spec.StepCount} steps, {spec.Steps[0].WaterGpm}–{spec.Top.WaterGpm} gpm · starts at {spec.StartTenthsF / 10.0:0.#}°F";

        static WaterCardModel Node(SnowNetwork net, SnowSolution sol, SnowNode n, string key, List<(string, string)> rows, List<(string, string, bool)> acts, string hint, Func<ulong, string> sourceName)
        {
            var g = sol?.Graph;
            int i = g != null ? g.NodeOf(n.Id) : -1;
            var line = n.IsTap ? net.FindPipe(n.Host) : net.PipesAt(n.Id) is var at && at.Count > 0 ? at[0] : null;
            if (line != null) rows.Add(("Line", SnowSnap.Name(line)));
            if (sol == null) rows.Add(("Pressure", "solving…"));
            else if (i >= 0 && sol.Known[i]) rows.Add(("Pressure", SnowSnap.Psi(sol.GradePsi[i]) + (n.Kind == SnowNodeKind.Hydrant && sol.GradePsi[i] < GunCatalog.LeastMinPsi ? $" · under a gun's {GunCatalog.LeastMinPsi}" : "")));
            else rows.Add(("Pressure", "no water reaches it"));
            if (i >= 0) rows.Add(("Elevation", ToolFormat.Elevation(g.GradeFt[i] * 0.3048)));
            if (i >= 0 && n.Kind != SnowNodeKind.Intake && n.Kind != SnowNodeKind.Outlet) Why(net, sol, i, rows, acts);   // BB123
            string kind = "Junction";
            switch (n.Kind)
            {
                case SnowNodeKind.Hydrant:
                {
                    kind = "Hydrant";
                    SnowGun on = null;
                    foreach (var gun in net.Guns) if (gun.Hydrant == n.Id) { on = gun; break; }
                    rows.Add(("Gun", on == null ? "free" : (on.Override == GunOverride.On ? "On" : on.Override == GunOverride.Off ? "Off" : "Auto") + " · " + GunCatalog.Spec(on.Model).Name));
                    break;
                }
                case SnowNodeKind.Outlet:
                {
                    kind = "Outlet";
                    string s = n.Source != 0 ? sourceName?.Invoke(n.Source) : null;
                    rows.Add(("Fills", string.IsNullOrEmpty(s) ? "—" : s));
                    double f = 0;
                    if (g != null)
                        for (int k = 0; k < g.LinkCount; k++)
                            if (g.LinkKind[k] == HLinkKind.Outlet && g.LinkDesign[k] == n.Id) f = Math.Max(0, sol.LinkGpm[k]);
                    rows.Add(("Rate", ToolFormat.Gpm(f)));
                    break;
                }
                case SnowNodeKind.Intake:
                {
                    kind = "Intake";
                    string s = n.Source != 0 ? sourceName?.Invoke(n.Source) : null;
                    rows.Add(("Draws from", string.IsNullOrEmpty(s) ? "—" : s));
                    break;
                }
            }
            string takes = AddRemove(net, n.Id, rows, acts);
            return new WaterCardModel
            {
                Key = key, Kind = kind, Name = SnowSnap.Label(net, n), Renamable = false, Rows = rows.ToArray(), Actions = acts.ToArray(), Hint = Join(hint, takes),
            };
        }

        static string NodeName(SnowNetwork net, HydraulicGraph g, int node)
        {
            var d = g.Design[node];
            var n = d.IsNone ? null : net.FindNode(d);
            if (n != null) return SnowSnap.Label(net, n);
            return g.Kind[node] == HNodeKind.HighPoint ? "high point" : "the line";
        }

        static PipeSide Flip(PipeSide s) => s == PipeSide.Inlet ? PipeSide.Discharge : PipeSide.Inlet;

        static string Join(string a, string b) => string.IsNullOrEmpty(a) ? b : string.IsNullOrEmpty(b) ? a : a + " " + b;

        // ---------------- the buttons ----------------

        /// <summary>The Remove button's actions: the part alone, and the part with the guns on what goes with it.</summary>
        public const string RemoveAction = "remove", RemoveWithGunsAction = "removeguns";
        /// <summary>A gun's Move (Bug Bash 2, owner 2026-12-15: "guns moveable along with buildings"): no command of its own,
        /// the app hands the gun to the Snow gun tool (<see cref="SnowGunTool.Move"/>).</summary>
        public const string MoveAction = "move";

        /// <summary>
        /// Bug Bash 2 BB105: every snowmaking card's Remove (one undo step, as the building card's). A part whose hydrants
        /// carry guns gets two buttons: the guns stay, unhooked, or go with it. A part that can't go alone (a line's end, a
        /// junction lines end on) gets none; the sentence handed back says why, or what goes with it, for the card's hint.
        /// </summary>
        static string AddRemove(SnowNetwork net, SnowId id, List<(string, string)> rows, List<(string, string, bool)> acts)
        {
            var r = SnowRemoval.Of(net, id);
            if (!r.Any) return null;
            if (!r.Allowed) return r.Problem;
            int guns = r.Guns.Count;
            if (guns == 0) { acts.Add((RemoveAction, "Remove", false)); return r.Hydrants + r.Pumps > 0 ? "Remove " + r.Takes(false) + "." : null; }
            bool line = r.Kind == "Water line";
            acts.Add((RemoveAction, line ? "Remove, keep guns" : "Remove, keep gun", false));
            acts.Add((RemoveWithGunsAction, guns == 1 ? "Remove with its gun" : $"Remove with {guns:N0} guns", false));
            return line ? "Remove " + r.Takes(false) + ", or go with it." : "Its gun stays, unhooked, or goes with it.";
        }

        /// <summary>The command a card button makes, or null (nothing to do); <paramref name="done"/> is its toast.</summary>
        public static DesignCommand Action(SnowNetwork net, long revision, SnowId id, string action, out string done)
        {
            done = null;
            if (net == null) return null;
            if (action == RemoveAction || action == RemoveWithGunsAction)
            {
                var r = SnowRemoval.Of(net, id);
                bool withGuns = action == RemoveWithGunsAction;
                var cmd = r.Command(revision, withGuns);
                done = cmd != null ? r.Done(withGuns) : r.Problem;
                return cmd;
            }
            if (net.FindPipe(id) is SnowPipe p)
            {
                int i = Array.IndexOf(SnowRules.Diameters, p.DiameterIn);
                switch (action)
                {
                    case "upsize" when i >= 0 && i + 1 < SnowRules.Diameters.Length:
                        done = $"{SnowSnap.Name(p)} upsized to {SnowRules.Diameters[i + 1]} in";
                        return new EditSnowPipe(revision, p.Id, p.Name, SnowRules.Diameters[i + 1], p.FromClosed, p.ToClosed);
                    case "sidefrom":
                        done = $"{SnowSnap.Name(p)}: start end swapped";
                        return new EditSnowPipe(revision, p.Id, p.Name, p.DiameterIn, p.FromClosed, p.ToClosed, Flip(p.FromSide), p.ToSide);
                    case "sideto":
                        done = $"{SnowSnap.Name(p)}: far end swapped";
                        return new EditSnowPipe(revision, p.Id, p.Name, p.DiameterIn, p.FromClosed, p.ToClosed, p.FromSide, Flip(p.ToSide));
                    case "downsize" when i > 0:
                        done = $"{SnowSnap.Name(p)} down to {SnowRules.Diameters[i - 1]} in";
                        return new EditSnowPipe(revision, p.Id, p.Name, SnowRules.Diameters[i - 1], p.FromClosed, p.ToClosed);
                    case "valvefrom": return new EditSnowPipe(revision, p.Id, p.Name, p.DiameterIn, !p.FromClosed, p.ToClosed);
                    case "valveto": return new EditSnowPipe(revision, p.Id, p.Name, p.DiameterIn, p.FromClosed, !p.ToClosed);
                }
                return null;
            }
            if (net.FindGun(id) is SnowGun gun)
            {
                switch (action)
                {
                    case "auto": return new SetGunOverride(revision, new[] { gun.Id }, GunOverride.Auto);
                    case "on": return new SetGunOverride(revision, new[] { gun.Id }, GunOverride.On);
                    case "off": return new SetGunOverride(revision, new[] { gun.Id }, GunOverride.Off);
                    case "gunupsize":
                        var h = gun.Hydrant.IsNone ? null : net.FindNode(gun.Hydrant);
                        var line = h != null ? net.FindPipe(h.Host) : null;
                        return line != null ? Action(net, revision, line.Id, "upsize", out done) : null;
                }
                return null;
            }
            var house = net.FindHouse(id);
            var node = house != null ? SnowRules.NodeOfHouse(net, house.Id) : net.FindNode(id);
            if (node == null || !node.IsPump) return null;
            var s = node.Pump;
            if (action.StartsWith(LoopAction, StringComparison.Ordinal))
            {
                // The valve the card named (the pump's loop, diagnostic 24): closed, never opened, so a second press changes nothing.
                string[] part = action.Split('-');
                if (part.Length != 3 || !ulong.TryParse(part[1], System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out ulong raw)) return null;
                var shut = net.FindPipe(new SnowId(raw));
                if (shut == null) return null;
                bool from = part[2] == "f";
                if (from ? shut.FromClosed : shut.ToClosed) return null;
                done = $"{(from ? "Start" : "End")} valve closed on {SnowSnap.Name(shut)}";
                return new EditSnowPipe(revision, shut.Id, shut.Name, shut.DiameterIn, shut.FromClosed || from, shut.ToClosed || !from);
            }
            switch (action)
            {
                case "flip": done = SnowSnap.Label(net, node) + " flipped"; return new EditSnowPump(revision, node.Id, s, !node.Forward);
                case "pumpon": return new EditSnowPump(revision, node.Id, s.WithOn(!s.On), node.Forward);
                case "boostdown":
                case "setdown": return new EditSnowPump(revision, node.Id, new PumpSpec(s.Hp, s.EfficiencyPermille, Math.Max(25, s.BoostPsi - 25), s.On), node.Forward);
                case "boostup":
                case "setup": return new EditSnowPump(revision, node.Id, new PumpSpec(s.Hp, s.EfficiencyPermille, s.BoostPsi + 25, s.On), node.Forward);
                // BB121: a pump's size, a step at a time between its ends. A pump house's floor (HY-11) refuses a size its
                // compressor leaves no room for, in the command's own words.
                case "hpdown":
                case "hpup":
                {
                    int step = house != null ? SnowRules.HouseHpStep : SnowRules.BoosterHpStep;
                    int min = house != null ? SnowRules.MinHouseHp : SnowRules.MinBoosterHp, max = house != null ? SnowRules.MaxHouseHp : SnowRules.MaxBoosterHp;
                    int hp = Math.Max(min, Math.Min(max, s.Hp + (action == "hpup" ? step : -step)));
                    if (hp == s.Hp) return null;
                    done = $"{(house != null ? house.Name : SnowSnap.Label(net, node))} is now {hp:N0} hp";
                    return new EditSnowPump(revision, node.Id, new PumpSpec(hp, s.EfficiencyPermille, s.BoostPsi, s.On), node.Forward);
                }
                case "airdown" when house != null: return new EditSnowPump(revision, node.Id, s, node.Forward, Math.Max(SnowRules.MinCompressorCfm, house.CompressorCfm - 500));
                case "airup" when house != null: return new EditSnowPump(revision, node.Id, s, node.Forward, Math.Min(SnowRules.MaxCfmFor(s.Hp), house.CompressorCfm + 500));
            }
            return null;
        }

        /// <summary>The rename a card's name makes: a water line's or a pump house's.</summary>
        public static DesignCommand Rename(SnowNetwork net, long revision, SnowId id, string name)
        {
            if (net?.FindPipe(id) is SnowPipe p) return new EditSnowPipe(revision, p.Id, name, p.DiameterIn, p.FromClosed, p.ToClosed);
            if (net?.FindHouse(id) is PumpHouse h) return new RenamePumpHouse(revision, h.Id, name);
            return null;
        }
    }
}
