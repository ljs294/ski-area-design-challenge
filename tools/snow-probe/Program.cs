using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Persistence;
using MountainPlanner.Persistence.Saves;

namespace MountainPlanner.Tools.SnowProbe
{
    /// <summary>
    /// Solves a saved game's snowmaking network with the game's own compile and solve (HydraulicGraph, SnowSolve), with no
    /// Unity: for checking a finding on the owner's own network, and a fix against it, before and after.
    /// <para>
    /// Usage: snow-probe &lt;save.json&gt; &lt;resort folder&gt; [rule off] [resolves &lt;n&gt;] [dump &lt;file&gt;] [spots &lt;line&gt;] [place &lt;feet&gt; f|b] [close]
    /// </para>
    /// <para>
    /// Limits: the ground is the resort's own heights with no trail grading; each source's water stands at the ground
    /// under its pump house; an asked gun is forced on at 20 °F wet bulb. Expect a few psi of difference from the game.
    /// Never point it at the owner's live save folder: copy the save first.
    /// </para>
    /// </summary>
    static class Program
    {
        const double FtPerMm = 1 / 304.8;
        const double TopBandFt = 300;

        sealed class Ground : IGroundHeights
        {
            public PackageHeights Heights;
            public double X0, Y0;
            public bool TryHeightMm(PointMm p, out int mm)
            {
                double m = Heights.At(X0 + p.XMetres, Y0 + p.YMetres);
                if (double.IsNaN(m)) { mm = 0; return false; }
                mm = (int)Math.Round(m * 1000);
                return true;
            }
        }

        static SnowNetwork _net;
        static Ground _ground;
        static readonly Dictionary<ulong, int> _levels = new Dictionary<ulong, int>();

        static OneWayRule _rule = OneWayRule.BoosterHeight;
        static int _resolves = SnowSolve.DefaultMaxResolves;
        static double _solveMs;
        static string _dump;

        static HydraulicGraph Compile()
        {
            HydraulicGraph One() => HydraulicGraph.Compile(_net, _ground, SnowRules.BuryMm, SnowRules.SampleMm, s => _levels.TryGetValue(s, out int v) ? v : (int?)null, null, _rule);
            One();   // warm
            var w = System.Diagnostics.Stopwatch.StartNew();
            var g = One();
            w.Stop();
            Console.WriteLine($"compile: {w.Elapsed.TotalMilliseconds:F1} ms ({g.NodeCount} nodes, {g.LinkCount} links, {g.OneWayCount} one-way valves)");
            return g;
        }

        static SourceLevel Level(ulong src) => new SourceLevel(_levels.TryGetValue(src, out int v) ? v : 0, true, false, false);

        static string Name(SnowId id)
        {
            var n = _net.Nodes.FirstOrDefault(x => x.Id == id);
            if (n != null) return (n.Kind == SnowNodeKind.Pump ? "P" : n.Kind == SnowNodeKind.Hydrant ? "H" : n.Kind.ToString().Substring(0, 1)) + n.Label;
            var h = _net.Houses.FirstOrDefault(x => x.Id == id);
            if (h != null) return h.Name;
            var p = _net.Pipes.FirstOrDefault(x => x.Id == id);
            return p != null ? p.Name : id.ToString();
        }

        static int Main(string[] a)
        {
            if (a.Length < 2)
            {
                Console.WriteLine("usage: snow-probe <save.json> <resort folder> [rule off] [resolves <n>] [dump <file>] [spots <line>] [place <feet> f|b] [close]");
                return 2;
            }
            var file = SaveJson.Read(File.ReadAllText(a[0]), out _);
            _net = file.Design.Snow;
            var manifest = ResortPackage.ReadManifest(a[1]);
            _ground = new Ground { Heights = new PackageHeights(a[1], manifest), X0 = manifest.Site.CentreX, Y0 = manifest.Site.CentreY };
            foreach (var h in _net.Houses) if (h.Source != 0 && _ground.TryHeightMm(h.Centre, out int mm)) _levels[h.Source] = mm;
            foreach (var n in _net.Nodes) if (n.Source != 0 && !_levels.ContainsKey(n.Source) && _ground.TryHeightMm(n.At, out int mm)) _levels[n.Source] = mm;

            int rule = Array.IndexOf(a, "rule");
            if (rule >= 0) _rule = a[rule + 1] == "off" ? OneWayRule.Off : OneWayRule.BoosterHeight;
            Console.WriteLine($"one-way valves: {_rule}");
            int dump = Array.IndexOf(a, "dump");
            if (dump >= 0) _dump = a[dump + 1];
            int res = Array.IndexOf(a, "resolves");
            if (res >= 0) _resolves = int.Parse(a[res + 1]);
            int spots = Array.IndexOf(a, "spots");
            if (spots >= 0) { Spots(a[spots + 1]); return 0; }
            int place = Array.IndexOf(a, "place");
            bool variant = place >= 0;
            if (variant) PlaceBooster(double.Parse(a[place + 1]), a[place + 2] == "f");
            if (Array.IndexOf(a, "close") >= 0) CloseSuggestedValves();

            var g = Compile();
            Console.WriteLine($"pipes {_net.Pipes.Count}, nodes {_net.Nodes.Count}, houses {_net.Houses.Count}, guns {g.Guns.Length}; graph nodes {g.NodeCount}, links {g.LinkCount}");
            var pumps = Enumerable.Range(0, g.LinkCount).Where(k => g.LinkKind[k] == HLinkKind.Pump).ToList();
            foreach (int k in pumps)
                Console.WriteLine($"  pump {Name(g.LinkDesign[k])}: on {g.Pump[k].On}, {g.Pump[k].Hp} hp, set {g.Pump[k].BoostPsi} psi, at {g.ElevFt[g.A[k]]:0} ft");
            foreach (var d in g.Diagnostics.Where(d => d.Code != 13)) Console.WriteLine($"  compile {d.Code}: {Name(d.On)}: {d.Text}");
            for (int k = 0; k < g.LinkCount; k++)
                if (g.OneWay[k] != 0)
                {
                    int up = g.OneWay[k] > 0 ? g.A[k] : g.B[k], down = g.OneWay[k] > 0 ? g.B[k] : g.A[k];
                    Console.WriteLine($"  one-way valve on {Name(g.LinkDesign[k])} for {Name(g.LinkDesign[g.OneWayPump[k]])}: lets water from {g.ElevFt[up]:0} ft to {g.ElevFt[down]:0} ft only");
                }

            double topFt = 0;
            for (int i = 0; i < g.Guns.Length; i++) if (g.GunNode[i] >= 0) topFt = Math.Max(topFt, g.ElevFt[g.GunNode[i]]);
            double waterFt = _levels.Count > 0 ? _levels.Values.Max() * FtPerMm : 0;
            Console.WriteLine($"highest gun {topFt:0} ft; highest water {waterFt:0} ft; climb {topFt - waterFt:0} ft = {(topFt - waterFt) / HydraulicGraph.FtPerPsi:0} psi");

            // Part D (BB121): what each pump can hold against the guns that stand above it (20 F wet bulb, every one running).
            foreach (int k in pumps)
            {
                if (!g.Pump[k].On) continue;
                double own = g.ElevFt[g.A[k]], gpm = 0;
                int above = 0;
                for (int i = 0; i < g.Guns.Length; i++)
                {
                    if (g.GunNode[i] < 0 || g.ElevFt[g.GunNode[i]] <= own) continue;
                    above++;
                    gpm += GunCatalog.Spec(g.Guns[i].Model).StepAt(200).WaterGpm;
                }
                double holds = 3960.0 * g.Pump[k].Hp * g.Pump[k].EfficiencyPermille / 1000.0 / (g.Pump[k].BoostPsi * HydraulicGraph.FtPerPsi);
                double hpNeeded = gpm * g.Pump[k].BoostPsi * HydraulicGraph.FtPerPsi / (3960.0 * g.Pump[k].EfficiencyPermille / 1000.0);
                Console.WriteLine($"  size {Name(g.LinkDesign[k])}: holds its {g.Pump[k].BoostPsi} psi up to {holds:#,0} gpm; {above} guns stand above it, {gpm:#,0} gpm all running = {hpNeeded:#,0} hp to hold it");
            }
            var houses = new HashSet<SnowId>(_net.Nodes.Where(n => n.Kind == SnowNodeKind.House).Select(n => n.Id));
            foreach (var h in _net.Houses) houses.Add(h.Id);
            var asSet = pumps.ToDictionary(k => k, k => g.Pump[k].On);
            bool AsSet(int k) => asSet[k];
            bool HouseOnly(int k) => houses.Contains(g.LinkDesign[k]) && asSet[k];
            bool None(int i) => false;
            bool All(int i) => true;
            bool Top(int i) => g.GunNode[i] >= 0 && g.ElevFt[g.GunNode[i]] >= topFt - TopBandFt;
            int topCount = Enumerable.Range(0, g.Guns.Length).Count(Top);

            int askFile = Array.IndexOf(a, "askfile");
            if (askFile >= 0)
            {
                // The guns named in a file (one ID a line, hex), pumps as set; then each line's flow at its two ends.
                var want = new HashSet<ulong>(System.IO.File.ReadAllLines(a[askFile + 1]).Where(l => l.Trim().Length > 0).Select(l => Convert.ToUInt64(l.Trim(), 16)));
                Solve(g, pumps, $"the {want.Count} guns of {a[askFile + 1]}, pumps as set", i => want.Contains(g.Guns[i].Id.Value), AsSet);
                return 0;
            }
            Solve(g, pumps, "no gun running, pumps as set", None, AsSet);
            Solve(g, pumps, $"the {topCount} guns within {TopBandFt:0} ft of the top, pumps as set", Top, AsSet);
            if (!variant)
            {
                Solve(g, pumps, "no gun running, boosters off", None, HouseOnly);
                Solve(g, pumps, "the same top guns, boosters off", Top, HouseOnly);
                Solve(g, pumps, "the same top guns, pumps as set, pipe limit lifted to 3,000 psi", Top, AsSet, 3000);
                Solve(g, pumps, "every gun on, pumps as set", All, AsSet);
            }
            return 0;
        }

        static void Solve(HydraulicGraph g, List<int> pumps, string title, Func<int, bool> ask, Func<int, bool> pumpOn, double limitPsi = SnowSolve.DefaultPipeClassPsi)
        {
            foreach (int k in pumps) g.Pump[k] = g.Pump[k].WithOn(pumpOn(k));
            var asks = new GunAsk[g.Guns.Length];
            for (int i = 0; i < asks.Length; i++) asks[i] = new GunAsk { Wanted = ask(i), Forced = ask(i), WetBulbTenthsF = 200, Priority = 3 };
            var solve = new SnowSolve(g, _resolves, limitPsi);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            bool ok = solve.Run(asks, Level, cold: true);
            watch.Stop();
            _solveMs = watch.Elapsed.TotalMilliseconds;
            var sol = new SnowSolution(solve, 0, false);
            Console.WriteLine($"\n== {title} (solved {ok}, {solve.Resolves} re-solves, {solve.TotalIterations} Newton steps, {_solveMs:F1} ms)");
            int valves = 0, shut = 0;
            double round = 0;
            for (int k = 0; k < g.LinkCount; k++)
            {
                if (g.OneWay[k] != 0) { valves++; if (sol.LinkShut[k]) shut++; }
                if (g.LinkKind[k] == HLinkKind.Pipe) round = Math.Max(round, Math.Abs(sol.LinkGpm[k]));
            }
            Console.WriteLine($"  one-way valves {valves}, shut {shut}; most water in any pipe {round:0} gpm; asked {solve.DemandGpm:0} gpm");
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "askfile") >= 0)
                foreach (var pipe in _net.Pipes.OrderBy(x => x.Name.Length).ThenBy(x => x.Name))
                {
                    var ks = Enumerable.Range(0, g.LinkCount).Where(k => g.LinkKind[k] == HLinkKind.Pipe && g.LinkDesign[k] == pipe.Id).ToList();
                    if (ks.Count == 0) continue;
                    int f = ks[0], l = ks[ks.Count - 1];
                    Console.WriteLine($"  {pipe.Name,-8} {pipe.DiameterIn,2} in: start {sol.LinkGpm[f],7:0} gpm at {g.ElevFt[g.A[f]]:0} ft, end {sol.LinkGpm[l],7:0} gpm at {g.ElevFt[g.B[l]]:0} ft; most {ks.Max(k => Math.Abs(sol.LinkGpm[k])):0} gpm; one-way {ks.Count(k => g.OneWay[k] != 0)}, shut {ks.Count(k => sol.LinkShut[k])}");
                }
            if (_dump != null)
            {
                // A map of this solve for a picture: pipes, pumps, one-way valves and every gun's pressure (tab-separated, metres).
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                using (var w = new System.IO.StreamWriter(_dump))
                {
                    for (int k = 0; k < g.LinkCount; k++)
                    {
                        if (g.LinkKind[k] != HLinkKind.Pipe) continue;
                        w.WriteLine(string.Format(inv, "pipe\t{0:F1}\t{1:F1}\t{2:F1}\t{3:F1}\t{4:F0}\t{5}", g.At[g.A[k]].XMetres, g.At[g.A[k]].YMetres, g.At[g.B[k]].XMetres, g.At[g.B[k]].YMetres, Math.Abs(sol.LinkGpm[k]), g.DiameterIn[k]));
                    }
                    foreach (var v in SnowPumps.OneWays(_net, g))
                        w.WriteLine(string.Format(inv, "valve\t{0:F1}\t{1:F1}\t{2:F1}\t{3:F1}\t{4}\t{5}", v.At.XMetres, v.At.YMetres, v.Toward.XMetres, v.Toward.YMetres, Name(v.Pump), Name(v.Pipe)));
                    foreach (int k in pumps)
                    {
                        var r = SnowPumps.Read(sol, k);
                        w.WriteLine(string.Format(inv, "pump\t{0:F1}\t{1:F1}\t{2}\t{3:F0}\t{4:F0}\t{5}\t{6:F0}", g.At[g.B[k]].XMetres, g.At[g.B[k]].YMetres, Name(g.LinkDesign[k]), r.AddsPsi, r.Gpm, g.Pump[k].On ? 1 : 0, g.ElevFt[g.A[k]]));
                    }
                    for (int i = 0; i < g.Guns.Length; i++)
                    {
                        int node = g.GunNode[i];
                        if (node < 0) continue;
                        double psi = sol.Known[node] ? sol.GradePsi[node] : double.NaN;
                        w.WriteLine(string.Format(inv, "gun\t{0:F1}\t{1:F1}\t{2:F0}\t{3:F0}\t{4}", g.At[node].XMetres, g.At[node].YMetres, psi, g.ElevFt[node], GunCatalog.Spec(g.Guns[i].Model).MinPsi));
                    }
                }
                Console.WriteLine($"  map written to {_dump}");
                _dump = null;   // the first solve only
            }
            double drawn = 0;
            for (int k = 0; k < g.LinkCount; k++) if (g.Kind[g.A[k]] == HNodeKind.Water) drawn += sol.LinkGpm[k];
            Console.WriteLine($"  water drawn from sources {drawn:0} gpm");
            foreach (int k in pumps)
                Console.WriteLine($"  {Name(g.LinkDesign[k]),-18} {sol.PumpStates[k],-13} {sol.LinkGpm[k],7:0} gpm  in {sol.GradePsi[g.A[k]],6:0} psi  out {sol.GradePsi[g.B[k]],6:0} psi  adds {sol.GradePsi[g.B[k]] - sol.GradePsi[g.A[k]],5:0}");
            var states = new SortedDictionary<GunState, int>();
            for (int i = 0; i < g.Guns.Length; i++) { states.TryGetValue(sol.GunStates[i], out int c); states[sol.GunStates[i]] = c + 1; }
            Console.WriteLine("  guns: " + string.Join(", ", states.Select(kv => kv.Key + " " + kv.Value)));
            foreach (int i in Enumerable.Range(0, g.Guns.Length).Where(i => g.GunNode[i] >= 0).OrderByDescending(i => g.ElevFt[g.GunNode[i]]).Take(6))
                Console.WriteLine($"  top gun {Name(g.Guns[i].Hydrant)} {g.ElevFt[g.GunNode[i]]:0} ft: {sol.GunPsi[i]:0} psi, {sol.GunStates[i]}");
            int over = 0;
            double most = 0;
            for (int i = 0; i < g.NodeCount; i++)
            {
                double psi = sol.GradePsi[i];
                if (double.IsNaN(psi)) continue;
                most = Math.Max(most, psi);
                if (psi > SnowSolve.DefaultPipeClassPsi) over++;
            }
            Console.WriteLine($"  highest pressure anywhere {most:0} psi ({over} nodes over 1,000)");
            foreach (var d in sol.Diagnostics.Where(d => d.Code == 24 || d.Code == 11)) Console.WriteLine($"  problem {d.Code}: {Name(d.On)}: {d.Text}");
        }

        /// <summary>
        /// What-if: the first running booster is switched off and one like it is put on the way to the top guns, at the
        /// point of that way nearest the asked height.
        /// </summary>
        static void PlaceBooster(double targetFt, bool forward)
        {
            var g = Compile();
            int top = Enumerable.Range(0, g.Guns.Length).Where(i => g.GunNode[i] >= 0).OrderByDescending(i => g.ElevFt[g.GunNode[i]]).First();
            var asks = new GunAsk[g.Guns.Length];
            for (int i = 0; i < asks.Length; i++)
                asks[i] = new GunAsk { Wanted = g.GunNode[i] >= 0 && g.ElevFt[g.GunNode[i]] >= g.ElevFt[g.GunNode[top]] - TopBandFt, Forced = true, WetBulbTenthsF = 200, Priority = 3 };
            var solve = new SnowSolve(g, SnowSolve.DefaultMaxResolves, 3000);
            solve.Run(asks, Level, cold: true);
            var trace = SnowTrace.To(new SnowSolution(solve, 0, false), g.GunNode[top]);
            Console.WriteLine($"way to the top gun: reached {trace.Reached}, " + string.Join(" > ", trace.Pipes.Select(Name)));
            SnowPipe host = null;
            PointMm at = default;
            double atFt = 0;
            foreach (var id in trace.Pipes)
            {
                var pipe = _net.Pipes.First(x => x.Id == id);
                var route = pipe.Route;
                double best = 60;
                for (int i = 0; i + 1 < route.Count; i++)
                    for (int t = 0; t <= 40; t++)
                    {
                        var q = new PointMm((int)(route[i].X + (route[i + 1].X - route[i].X) * t / 40.0), (int)(route[i].Y + (route[i + 1].Y - route[i].Y) * t / 40.0));
                        if (!_ground.TryHeightMm(q, out int mm)) continue;
                        double ft = mm * FtPerMm;
                        if (Math.Abs(ft - targetFt) < best) { best = Math.Abs(ft - targetFt); host = pipe; at = q; atFt = ft; }
                    }
                if (host != null) break;
            }
            if (host == null) { Console.WriteLine("no point at that height on the way"); return; }
            var old = _net.Nodes.First(n => n.Kind == SnowNodeKind.Pump && n.IsTap && n.Pump.On);
            _net = _net.Put(old.WithPump(old.Pump.WithOn(false)));
            _net = _net.Put(new SnowNode(new SnowId(0xB0057E5000000001UL), SnowNodeKind.Pump, at, 99, 0, old.Pump, host.Id, forward));
            Console.WriteLine($"booster P{old.Label} switched off; a {old.Pump.Hp} hp, {old.Pump.BoostPsi} psi booster (P99) placed on {host.Name} at {atFt:0} ft, forward {forward}");
        }

        /// <summary>
        /// What the Inline pump tool would say at five spots up a line (HY-05 v3): a booster is tried at each spot, the
        /// network compiled and solved with the guns off, and the new pump read. Nothing is kept.
        /// </summary>
        static void Spots(string name)
        {
            var line = _net.Pipes.FirstOrDefault(x => x.Name == name);
            if (line == null) { Console.WriteLine("no line named " + name + ": " + string.Join(", ", _net.Pipes.Select(x => x.Name))); return; }
            double len = SnowGeometry.Length(line.Route);
            var keep = _net;
            for (int s = 1; s <= 5; s++)
            {
                var at = SnowGeometry.At(line.Route, len * s / 6);
                bool forward = SnowRoutes.AwayFromSource(keep, line.Id, len * s / 6);
                var id = new SnowId(0xB0057E5000000001UL);
                _net = keep.Put(new SnowNode(id, SnowNodeKind.Pump, at, 99, 0, PumpSpec.Booster, line.Id, forward));
                var g = Compile();
                var asks = new GunAsk[g.Guns.Length];
                for (int i = 0; i < asks.Length; i++) asks[i] = new GunAsk { WetBulbTenthsF = 200, Priority = 3 };
                var solve = new SnowSolve(g, _resolves);
                solve.Run(asks, Level, cold: true);
                var sol = new SnowSolution(solve, 0, false);
                var r = SnowPumps.Read(sol, SnowPumps.LinkOf(g, id));
                _ground.TryHeightMm(at, out int mm);
                Console.WriteLine($"  {name} at {s}/6 ({len * s / 6 / 304.8:0} ft along, {mm * FtPerMm:0} ft high, forward {forward}): in {r.InPsi:0} psi, out {r.OutPsi:0} psi, adds {r.AddsPsi:0} of {r.SetPsi}, held by {r.Held}; {g.OneWayCount} one-way valves, {solve.Resolves} re-solves");
            }
            _net = keep;
        }

        /// <summary>What-if: closes the valve the game suggests for each pump on a loop (HY-09 24), until no loop is left.</summary>
        static void CloseSuggestedValves()
        {
            for (int round = 0; round < 8; round++)
            {
                var loops = Compile().Diagnostics.Where(d => d.Code == 24 && !d.Other.IsNone).ToList();
                if (loops.Count == 0) { Console.WriteLine($"no booster loop left after {round} valve(s)"); return; }
                var d0 = loops[0];
                var pipe = _net.Pipes.First(x => x.Id == d0.Other);
                _net = _net.Put(pipe.WithValves(pipe.FromClosed || d0.OtherFrom, pipe.ToClosed || !d0.OtherFrom));
                Console.WriteLine($"closed a valve on {pipe.Name} ({(d0.OtherFrom ? "from" : "to")} end), as the game suggests for {Name(d0.On)}");
            }
        }
    }
}
