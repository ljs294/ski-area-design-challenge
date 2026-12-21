using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Simulation;
using MountainPlanner.UI.Tools;

namespace MountainPlanner.UI.Hud
{
    /// <summary>A player's trail for the Snowmaking tab: its name and sign, the built runs it is made of, and its schedule.</summary>
    public struct SnowTrailInfo
    {
        public ulong Id;
        public string Name;
        /// <summary>The posted sign's symbol ("●", "■", "◆", "◆◆"), or "" before one is posted.</summary>
        public string Symbol;
        public ulong[] Runs;
        public TrailSnowmaking Plan;
    }

    /// <summary>A water source for the tab: its name and kind from the design, its water from the snapshot.</summary>
    public struct SnowSourceInfo
    {
        public ulong Id;
        public string Name;
        /// <summary>"Pond", "Dam" or "Lake".</summary>
        public string Kind;
        public bool Lake;
        public long HeldGallons, CapacityGallons, FloorGallons;
        public int BelowFullMicrons, InGpm, OutGpm;
    }

    public enum SnowTrailState : byte { Running, Waiting, Off }
    public enum SnowFilter : byte { All, Running, Waiting, Off }
    public enum SnowLamp : byte { None, Good, Warn, Quiet, Bad }
    /// <summary>What a row of the tab is: the app lights it on the map and opens its card.</summary>
    public enum SnowRowKind : byte { None, Trail, Source, Part }

    /// <summary>Everything <see cref="SnowTabModel.Build"/> reads: the design's network and trails, and the snapshot's parts.</summary>
    public sealed class SnowTabInput
    {
        public SnowNetwork Net;
        /// <summary>The worker's last answer for <see cref="Net"/>, or null while a new one is on its way.</summary>
        public SnowSolution Sol;
        public SimGunFigures Figures;
        public SimGunTrails GunTrails;
        public SimTrailSnowmaking Live;
        /// <summary>BB122: the every-gun answer (every gun asked at once, trails taking turns), or null while it isn't asked.</summary>
        public SnowSolution Check;
        /// <summary>The wet bulb at the base and the summit, 0.1 °F; <see cref="Weather"/> false before the first snapshot.</summary>
        public int WetBulbBaseTenthsF, WetBulbSummitTenthsF;
        public bool Weather, Metric;
        public IReadOnlyList<SnowTrailInfo> Trails;
        public IReadOnlyList<SnowSourceInfo> Sources;
    }

    /// <summary>
    /// Task 4.16 commit 4 (SM-08 v2): Analysis › Snowmaking as the approved mockup's snowTab (round 3). A summary (guns
    /// making snow, the wet bulb at the base and the summit, the water flow, pump power and compressor air in use), then
    /// three pages: the trails with guns (Make snow, priority, target, guns, average depth, share at target, the water and
    /// hill air they draw), the water sources (usable water above the minimum pool, flow in and out, runtime left) with
    /// the pumps (flow, head added, load, air, status), and the network's problems. Pure: built from the design and the
    /// newest snapshot, only when <see cref="Signature"/> moves.
    /// </summary>
    public sealed class SnowTabModel
    {
        public sealed class TrailRow
        {
            public ulong Id;
            public string Name = "", Symbol = "";
            /// <summary>The last row, "Not on a trail": the guns whose snow lands on none.</summary>
            public bool Loose;
            public bool Make;
            public byte Priority, TargetIn;
            public int Guns, Running;
            public SnowTrailState State;
            public SnowLamp Lamp;
            /// <summary>The Guns cell ("14 of 14", "Target met", "No snowmaking") and its amber tail ("5 low psi").</summary>
            public string Now = "", NowTail = "";
            public string MakeTip = "";
            public string Depth = "—", Gpm = "—", Cfm = "—";
            /// <summary>The share of the trail at its target, or −1 for a dash (no target, or not read yet).</summary>
            public int AtTargetPercent = -1;
        }

        public sealed class SourceRow
        {
            public ulong Id;
            public string Name = "", Kind = "";
            public bool Lake;
            /// <summary>A lake's line in the bar's place ("5 in below full").</summary>
            public string Note = "";
            /// <summary>Usable water (above the minimum pool) of what it can hold above it, or −1.</summary>
            public int UsablePercent = -1;
            public bool Low;
            public string UsableTip = "", Left = "—", In = "—", Out = "—", Runtime = "—";
        }

        public sealed class PumpRow
        {
            /// <summary>The card it opens: its pump house's id, or the inline pump's node.</summary>
            public ulong Id;
            public string Name = "", Kind = "";
            public bool Off;
            public string Gpm = "—", Adds = "—", AddsTip = "";
            public int LoadPercent = -1;
            public bool LoadFull;
            public string LoadTip = "", Air = "—", AirTip = "", Status = "";
            public SnowLamp Lamp;
        }

        public sealed class Problem
        {
            /// <summary>It stops guns (a red dot), or a warning (amber).</summary>
            public bool Error;
            public string Text = "", Sub = "";
            /// <summary>Show me: the snowmaking parts to light, or the source whose card to open.</summary>
            public ulong[] Parts = Array.Empty<ulong>();
            public ulong Source;
        }

        /// <summary>No pump house, line or gun yet: the tab says how to begin.</summary>
        public bool Empty = true;
        public const string EmptyLine = "No snowmaking yet. Build a pump house on a pond, dam or lake, run water lines from it, and stand snow guns on the lines' hydrants: Toolbox › Snowmaking. This tab then shows every trail's guns, the water and the pumps.";
        public const string TrailsFoot = "gpm and cfm: the water and hill air a trail's guns draw now. They change with the wet bulb and the pressure at each gun.";
        public const string SourcesFoot = "Usable water is what the pumps can still take: the water above each source's minimum pool.";
        public const string PumpsFoot = "Pump load: the power a pump is using of what is installed. Air: the hill air a pump house's compressor makes of what it can.";
        public const string ProblemsFoot = "The same list as Toolbox › Snowmaking › Check network, where each problem's fix is one click.";
        public const string NoProblems = "No problems: every gun that is asked to run has water, air and pressure.";

        public string Lead = "No problems";
        public bool LeadWarn, ProblemDot, ProblemDotBad;
        public int GunsRunning, Guns;
        /// <summary>BB122: how many guns the network can run at once, from the every-gun answer (-1: not known).</summary>
        public int CanRunAtOnce = -1;
        public string WetBulbBase = "—", WetBulbSummit = "—";
        public string WaterFlow = "—", Pumping = "—", PumpingTip = "", Compressors = "—", CompressorsTip = "";
        public readonly List<TrailRow> Trails = new List<TrailRow>();
        /// <summary>The guns on no trail, or null.</summary>
        public TrailRow Loose;
        public readonly List<SourceRow> Sources = new List<SourceRow>();
        public readonly List<PumpRow> Pumps = new List<PumpRow>();
        public readonly List<Problem> Problems = new List<Problem>();

        public int CountFor(SnowFilter f)
        {
            if (f == SnowFilter.All) return Trails.Count;
            int n = 0;
            foreach (var t in Trails) if (Matches(t, f)) n++;
            return n;
        }

        /// <summary>The page's rows (by priority, then name), with "Not on a trail" last where it belongs.</summary>
        public List<TrailRow> RowsFor(SnowFilter f)
        {
            var list = new List<TrailRow>();
            foreach (var t in Trails) if (Matches(t, f)) list.Add(t);
            if (Loose != null && (f == SnowFilter.All || (f == SnowFilter.Running && Loose.Running > 0))) list.Add(Loose);
            return list;
        }

        static bool Matches(TrailRow t, SnowFilter f) =>
            f == SnowFilter.All || (f == SnowFilter.Running && t.State == SnowTrailState.Running)
            || (f == SnowFilter.Waiting && t.State == SnowTrailState.Waiting) || (f == SnowFilter.Off && t.State == SnowTrailState.Off);

        // ---------- the menus' words ----------

        internal static readonly string[] PriorityNames = { "Priority 1 · first", "Priority 2", "Priority 3", "Priority 4", "Priority 5 · last" };

        /// <summary>The target menu's lines, in <see cref="TrailSnowmaking.Targets"/>' order.</summary>
        public static string[] TargetNames()
        {
            var t = TrailSnowmaking.Targets;
            var names = new string[t.Length];
            for (int i = 0; i < t.Length; i++) names[i] = t[i] == TrailSnowmaking.NoTarget ? "No target · keep making snow" : $"Target {t[i]} in";
            return names;
        }

        /// <summary>The target as the row's button says it: "24 in", or "None".</summary>
        public static string TargetShort(byte targetIn) => targetIn == TrailSnowmaking.NoTarget ? "None" : targetIn + " in";

        // ---------- the signature ----------

        /// <summary>
        /// Moves when anything the tab shows may have: the network, its answer, the hour's figures (each made once and handed
        /// over by reference), the wet bulbs to the degree, and every source's figures as the rows round them.
        /// </summary>
        public static long Signature(SnowTabInput i)
        {
            if (i == null) return 0;
            unchecked
            {
                long h = 1469598103934665603L;
                void Mix(long x) { h = (h ^ x) * 1099511628211L; }
                Mix(i.Net != null ? RuntimeHelpers.GetHashCode(i.Net) : 0);
                Mix(i.Sol != null ? RuntimeHelpers.GetHashCode(i.Sol) : 0);
                Mix(i.Figures != null ? RuntimeHelpers.GetHashCode(i.Figures) : 0);
                Mix(i.GunTrails != null ? RuntimeHelpers.GetHashCode(i.GunTrails) : 0);
                Mix(i.Live != null ? RuntimeHelpers.GetHashCode(i.Live) : 0);
                Mix(i.Check != null ? RuntimeHelpers.GetHashCode(i.Check) : 0);
                Mix(i.Weather ? 1 : 0); Mix(i.Metric ? 1 : 0);
                Mix(HudText.WholeDegrees(i.WetBulbBaseTenthsF, i.Metric)); Mix(HudText.WholeDegrees(i.WetBulbSummitTenthsF, i.Metric));
                if (i.Sources != null)
                    foreach (var s in i.Sources)
                    {
                        Mix((long)s.Id); Mix(s.Name != null ? s.Name.GetHashCode() : 0);
                        Mix(UsablePercent(s)); Mix(Math.Max(0, s.HeldGallons - s.FloorGallons) / 100_000);
                        Mix(s.InGpm); Mix(s.OutGpm); Mix(s.BelowFullMicrons / 25_400);
                    }
                if (i.Trails != null)
                    foreach (var t in i.Trails)
                    {
                        Mix((long)t.Id); Mix(t.Name != null ? t.Name.GetHashCode() : 0); Mix(t.Symbol != null ? t.Symbol.GetHashCode() : 0);
                        Mix((t.Plan.Make ? 1 : 0) | (t.Plan.Priority << 8) | (t.Plan.TargetIn << 16));
                        if (t.Runs != null) foreach (ulong r in t.Runs) Mix((long)r);
                    }
                return h;
            }
        }

        // ---------- the build ----------

        public static SnowTabModel Build(SnowTabInput input)
        {
            var m = new SnowTabModel();
            var net = input?.Net;
            if (net == null || net.IsEmpty) return m;
            m.Empty = false;
            var sol = input.Sol;
            if (input.Weather)
            {
                m.WetBulbBase = Degrees(input.WetBulbBaseTenthsF, input.Metric);
                m.WetBulbSummit = Degrees(input.WetBulbSummitTenthsF, input.Metric);
            }
            FillTrails(m, input);
            FillSources(m, input);
            if (input.Check != null && input.Check.Solved && ReferenceEquals(input.Check.Graph, sol?.Graph ?? input.Check.Graph))
            {
                m.CanRunAtOnce = 0;
                foreach (var st in input.Check.GunStates)
                    if (st == GunState.Running || st == GunState.RunningWarm) m.CanRunAtOnce++;
            }
            FillPumps(m, net, sol);
            FillProblems(m, net, sol);
            m.Lead = m.Problems.Count == 0 ? "No problems" : m.Problems.Count == 1 ? "1 problem" : $"{m.Problems.Count} problems";
            m.LeadWarn = m.ProblemDot = m.Problems.Count > 0;
            foreach (var p in m.Problems) m.ProblemDotBad |= p.Error;
            return m;
        }

        sealed class Tally
        {
            public int Guns, Running, Hand, LowPsi, ShortAir, Wind, Met, Warm, NoWater, SourceLow, AutoGuns, OffGuns, Turn;
            public long Gpm, Cfm;
        }

        static void FillTrails(SnowTabModel m, SnowTabInput input)
        {
            var net = input.Net;
            var sol = input.Sol;
            var figures = input.Figures;
            var trails = input.Trails ?? Array.Empty<SnowTrailInfo>();
            var rowOfRun = new Dictionary<ulong, int>();
            for (int t = 0; t < trails.Count; t++)
                if (trails[t].Runs != null) foreach (ulong r in trails[t].Runs) rowOfRun[r] = t;
            var tallies = new Tally[trails.Count];
            var loose = new Tally();
            long gpmAll = 0;
            foreach (var gun in net.Guns)
            {
                ulong id = gun.Id.Value;
                int fi = figures?.IndexOf(id) ?? -1;
                ulong run = input.GunTrails != null ? input.GunTrails.TrailOf(id) : fi >= 0 ? figures.Trail[fi] : 0;
                Tally y = loose;
                TrailSnowmaking? plan = null;
                if (run != 0 && rowOfRun.TryGetValue(run, out int row))
                {
                    y = tallies[row] ?? (tallies[row] = new Tally());
                    plan = trails[row].Plan;
                }
                y.Guns++;
                if (plan.HasValue && gun.Override != (plan.Value.Make ? GunOverride.Auto : GunOverride.Off)) y.Hand++;
                if (gun.Override == GunOverride.Auto) y.AutoGuns++;
                if (gun.Override == GunOverride.Off) y.OffGuns++;
                var spec = GunCatalog.Spec(gun.Model);
                int gi = sol != null ? sol.GunIndex(gun.Id) : -1;
                var why = fi >= 0 ? (SimWorld.GunWhy)figures.Why[fi] : SimWorld.GunWhy.None;
                var autoWhy = fi >= 0 && gun.Override == GunOverride.Auto ? (SimWorld.AutoWhy)figures.AutoWhy[fi] : SimWorld.AutoWhy.None;
                bool draws, makes;
                int stage;
                if (gi >= 0)
                {
                    var state = sol.GunStates[gi];
                    draws = state == GunState.Running || state == GunState.RunningWarm;
                    makes = state == GunState.Running && why == SimWorld.GunWhy.None;
                    stage = sol.GunStage[gi];
                    if (state == GunState.ShortOfPressure) y.LowPsi++;
                    else if (state == GunState.Waiting) y.Turn++;   // BB122: off for its turn, not a problem
                    else if (state == GunState.ShortOfAir) y.ShortAir++;
                    else if (state == GunState.NoWater) y.NoWater++;
                    else if (state == GunState.SourceLow) y.SourceLow++;
                    else if (state == GunState.TooWarm) y.Warm++;
                }
                else
                {
                    stage = fi >= 0 ? figures.Step[fi] : 0;
                    draws = makes = stage > 0;
                }
                if (why == SimWorld.GunWhy.Wind) y.Wind++;
                if (why == SimWorld.GunWhy.NoSource) y.SourceLow++;
                if (!draws && autoWhy == SimWorld.AutoWhy.TargetMet) y.Met++;
                if (!draws && autoWhy == SimWorld.AutoWhy.TooWarm) y.Warm++;
                if (makes) y.Running++;
                if (draws && stage > 0)
                {
                    var st = spec.Steps[Math.Min(stage, spec.StepCount) - 1];
                    y.Gpm += st.WaterGpm;
                    y.Cfm += st.AirCfm;
                    gpmAll += st.WaterGpm;
                }
            }

            for (int t = 0; t < trails.Count; t++)
            {
                var y = tallies[t];
                if (y == null) continue;   // only the trails with guns
                var info = trails[t];
                var r = new TrailRow
                {
                    Id = info.Id, Name = info.Name ?? "", Symbol = info.Symbol ?? "", Make = info.Plan.Make,
                    Priority = info.Plan.Priority, TargetIn = info.Plan.TargetIn, Guns = y.Guns, Running = y.Running,
                    MakeTip = y.Hand > 0 ? $"{y.Hand} of its guns {(y.Hand == 1 ? "is" : "are")} set by hand: switching Make snow resets them (one undo step)" : "Make snow on this trail",
                };
                Now(r, y);
                // the worker's hour: the runs' mean depth and share at target
                long depth = 0, share = 0;
                int read = 0;
                if (input.Live != null && info.Runs != null)
                    foreach (ulong run in info.Runs)
                    {
                        int i = input.Live.IndexOf(run);
                        if (i < 0 || input.Live.MeanDepthTenthsIn[i] < 0) continue;
                        depth += input.Live.MeanDepthTenthsIn[i];
                        share += input.Live.AtTargetPermille[i];
                        read++;
                    }
                if (read > 0)
                {
                    r.Depth = Snow((int)(depth / read), input.Metric);
                    if (info.Plan.HasTarget) r.AtTargetPercent = (int)Math.Min(100, (share / read + 5) / 10);
                }
                m.Trails.Add(r);
                m.Guns += y.Guns;
                m.GunsRunning += y.Running;
            }
            m.Trails.Sort((a, b) => a.Priority != b.Priority ? a.Priority.CompareTo(b.Priority)
                : string.CompareOrdinal(a.Name, b.Name) != 0 ? string.CompareOrdinal(a.Name, b.Name) : a.Id.CompareTo(b.Id));
            if (loose.Guns > 0)
            {
                var r = new TrailRow { Name = "Not on a trail", Loose = true, Make = true, Guns = loose.Guns, Running = loose.Running };
                Now(r, loose);
                m.Loose = r;
                m.Guns += loose.Guns;
                m.GunsRunning += loose.Running;
            }
            m.WaterFlow = N(gpmAll) + " gpm";
        }

        /// <summary>A row's Guns cell and state from its guns' tally.</summary>
        static void Now(TrailRow r, Tally y)
        {
            if (y.Running > 0)
            {
                r.State = SnowTrailState.Running;
                r.Lamp = SnowLamp.Good;
                r.Now = $"{y.Running} of {y.Guns}";
                r.NowTail = y.LowPsi > 0 ? $"{y.LowPsi} low psi" : y.ShortAir > 0 ? $"{y.ShortAir} short of air" : y.Wind > 0 ? $"{y.Wind} too windy"
                          : y.Turn > 0 ? $"{y.Turn} waiting for water" : "";
                r.Gpm = y.Gpm > 0 ? N(y.Gpm) : "—";
                r.Cfm = y.Cfm > 0 ? N(y.Cfm) : "—";
                return;
            }
            if (y.Gpm > 0) { r.Gpm = N(y.Gpm); r.Cfm = y.Cfm > 0 ? N(y.Cfm) : "—"; }   // forced on above freezing: water, no snow
            if (!r.Make && !r.Loose) { r.State = SnowTrailState.Off; r.Now = "No snowmaking"; return; }
            r.State = SnowTrailState.Waiting;
            r.Lamp = SnowLamp.Warn;
            if (y.Wind > 0) r.Now = "Too windy";
            else if (y.Met > 0) { r.Now = "Target met"; r.Lamp = SnowLamp.Quiet; }
            else if (y.Turn > 0) { r.Now = "Waiting for water"; r.Lamp = SnowLamp.Quiet; }   // BB122: next in line, not a problem
            else if (y.LowPsi > 0) r.Now = "Low pressure";
            else if (y.ShortAir > 0) r.Now = "Short of air";
            else if (y.NoWater > 0) r.Now = "No water";
            else if (y.SourceLow > 0) r.Now = "Source at minimum";
            else if (y.Warm > 0) r.Now = "Too warm";
            else if (y.OffGuns == y.Guns) { r.Now = "Guns off"; r.Lamp = SnowLamp.Quiet; }
            else r.Now = "Waiting";
        }

        static int UsablePercent(in SnowSourceInfo s)
        {
            long span = s.CapacityGallons - s.FloorGallons;
            if (s.Lake || span <= 0) return -1;
            return (int)Math.Max(0, Math.Min(100, Math.Round(100.0 * (s.HeldGallons - s.FloorGallons) / span)));
        }

        /// <summary>Hours of usable water at the flow in and out now, or −1 when it isn't falling.</summary>
        static double RuntimeHours(in SnowSourceInfo s)
        {
            int net = s.OutGpm - s.InGpm;
            if (s.Lake || net <= 0) return -1;
            return Math.Max(0, s.HeldGallons - s.FloorGallons) / (double)net / 60.0;
        }

        /// <summary>Under two days of water left: the row and the bar go amber, and Problems says so.</summary>
        public const int LowHours = 48;

        static void FillSources(SnowTabModel m, SnowTabInput input)
        {
            if (input.Sources == null) return;
            foreach (var s in input.Sources)
            {
                var r = new SourceRow { Id = s.Id, Name = s.Name ?? "", Kind = s.Kind ?? "", Lake = s.Lake };
                if (s.InGpm > 0) r.In = N(s.InGpm);
                if (s.OutGpm > 0) r.Out = N(s.OutGpm);
                if (s.Lake)
                {
                    r.Note = Snow((int)Math.Round(s.BelowFullMicrons / 2_540.0), input.Metric) + " below full";
                    m.Sources.Add(r);
                    continue;
                }
                if (!s.Lake) { r.In = N(s.InGpm); r.Out = N(s.OutGpm); }
                r.UsablePercent = UsablePercent(s);
                long usable = Math.Max(0, s.HeldGallons - s.FloorGallons);
                r.Left = Gallons(usable);
                r.UsableTip = $"Usable water: above the minimum pool, which keeps {Gallons(s.FloorGallons)} in";
                double h = RuntimeHours(s);
                if (h >= 0)
                {
                    r.Runtime = h >= 1000 ? "1,000+ h" : N((long)Math.Round(h)) + " h";
                    r.Low = h < LowHours;
                }
                m.Sources.Add(r);
            }
            m.Sources.Sort((a, b) => a.Lake != b.Lake ? (a.Lake ? 1 : -1) : string.CompareOrdinal(a.Name, b.Name) != 0 ? string.CompareOrdinal(a.Name, b.Name) : a.Id.CompareTo(b.Id));
        }

        internal static int PumpLink(SnowSolution sol, SnowId node)
        {
            if (sol == null) return -1;
            var g = sol.Graph;
            for (int k = 0; k < g.LinkCount; k++) if (g.LinkKind[k] == HLinkKind.Pump && g.LinkDesign[k] == node) return k;
            return -1;
        }

        /// <summary>Feet of head in a psi of water.</summary>
        const double FtPerPsi = 1 / 0.4335;

        static void FillPumps(SnowTabModel m, SnowNetwork net, SnowSolution sol)
        {
            double hpUse = 0, hpAll = 0;
            long cfmAll = 0, airAll = 0;
            void Add(SnowNode node, PumpSpec spec, ulong card, string name, string kind, PumpHouse house)
            {
                var r = new PumpRow { Id = card, Name = name, Kind = kind, Off = !spec.On };
                hpAll += spec.Hp;
                int k = node != null ? PumpLink(sol, node.Id) : -1;
                if (!spec.On) { r.Status = "Off"; r.Lamp = SnowLamp.Quiet; }
                else if (sol == null) { r.Status = "Solving…"; r.Lamp = SnowLamp.Quiet; }
                else if (k < 0) { r.Status = "Not connected"; r.Lamp = SnowLamp.Quiet; }
                if (k >= 0)
                {
                    var g = sol.Graph;
                    double q = Math.Max(0, sol.LinkGpm[k]);
                    bool known = sol.Known[g.A[k]] && sol.Known[g.B[k]];
                    double psi = known ? Math.Max(0, sol.GradePsi[g.B[k]] - sol.GradePsi[g.A[k]]) : 0;
                    var state = sol.PumpStates[k];
                    if (q >= 0.5) r.Gpm = N((long)Math.Round(q));
                    if (spec.On && q >= 0.5 && psi > 0)
                    {
                        double ft = psi * FtPerPsi;
                        r.Adds = N((long)Math.Round(ft)) + " ft";
                        r.AddsTip = $"{N((long)Math.Round(ft))} ft · {N((long)Math.Round(psi))} psi";
                        // water power = flow × pressure ÷ 1,714; the motor's = that ÷ its efficiency
                        double use = state == PumpState.PowerLimited ? spec.Hp
                            : Math.Min(spec.Hp, q * psi / 1714.0 / Math.Max(0.01, spec.EfficiencyPermille / 1000.0));
                        hpUse += use;
                        r.LoadPercent = spec.Hp > 0 ? (int)Math.Round(100 * use / spec.Hp) : -1;
                        r.LoadFull = r.LoadPercent >= 100;
                        r.LoadTip = $"{N((long)Math.Round(use))} of {N(spec.Hp)} hp";
                    }
                    if (spec.On)
                    {
                        switch (state)
                        {
                            case PumpState.PowerLimited: r.Status = "Power limited"; r.Lamp = SnowLamp.Warn; break;
                            case PumpState.Throttled: r.Status = "Throttled"; r.Lamp = SnowLamp.Warn; break;
                            case PumpState.NoForwardFlow: r.Status = "No flow"; r.Lamp = SnowLamp.Bad; break;
                            default:
                                if (!sol.Known[g.A[k]]) { r.Status = "No water"; r.Lamp = SnowLamp.Bad; }
                                else if (q < 0.5) { r.Status = "Idle"; r.Lamp = SnowLamp.Quiet; }
                                else { r.Status = "Boosting"; r.Lamp = SnowLamp.Good; }
                                break;
                        }
                    }
                    if (house != null && house.CompressorCfm > 0)
                    {
                        // the compressors on one joined network share its air: the share of what they can all make
                        int c = g.Component[g.B[k]];
                        if (c >= 0 && c < sol.AirDrawn.Length && c < g.ComponentCfm.Length && g.ComponentCfm[c] > 0)
                        {
                            r.Air = (int)Math.Round(100.0 * sol.AirDrawn[c] / g.ComponentCfm[c]) + "%";
                            r.AirTip = $"Hill air made of what its compressor can make: {N(sol.AirDrawn[c])} of {N(g.ComponentCfm[c])} cfm";
                        }
                    }
                }
                m.Pumps.Add(r);
            }
            var houses = new List<PumpHouse>(net.Houses);
            houses.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name) != 0 ? string.CompareOrdinal(a.Name, b.Name) : a.Id.CompareTo(b.Id));
            foreach (var h in houses)
            {
                var node = SnowRules.NodeOfHouse(net, h.Id);
                Add(node, node?.Pump ?? PumpSpec.House, h.Id.Value, string.IsNullOrEmpty(h.Name) ? "Pump house" : h.Name, "", h);
                cfmAll += h.CompressorCfm;
            }
            var inline = new List<SnowNode>();
            foreach (var n in net.Nodes) if (n.Kind == SnowNodeKind.Pump) inline.Add(n);
            inline.Sort((a, b) => a.Label != b.Label ? a.Label.CompareTo(b.Label) : a.Id.CompareTo(b.Id));
            foreach (var n in inline) Add(n, n.Pump, n.Id.Value, SnowSnap.Label(net, n), "Inline pump", null);
            if (sol != null) foreach (int a in sol.AirDrawn) airAll += a;
            if (hpAll > 0 && sol != null)
            {
                m.Pumping = (int)Math.Round(100 * hpUse / hpAll) + "%";
                m.PumpingTip = $"Pump power in use of the power installed: {N((long)Math.Round(hpUse))} of {N((long)hpAll)} hp";
            }
            if (cfmAll > 0 && sol != null)
            {
                m.Compressors = (int)Math.Round(100.0 * airAll / cfmAll) + "%";
                m.CompressorsTip = $"Hill air made of what the compressors can make: {N(airAll)} of {N(cfmAll)} cfm";
            }
        }

        /// <summary>The most rows of problems (as the Check tool's list).</summary>
        const int MaxProblems = 40;

        static void FillProblems(SnowTabModel m, SnowNetwork net, SnowSolution sol)
        {
            if (sol != null)
            {
                var list = new List<SnowDiagnostic>(sol.Diagnostics);
                // Errors first, then by number, then by the part: the Check tool's order, one row per number.
                list.Sort((a, b) => a.IsWarning != b.IsWarning ? (a.IsWarning ? 1 : -1) : a.Code != b.Code ? a.Code.CompareTo(b.Code) : a.On.CompareTo(b.On));
                for (int i = 0; i < list.Count && m.Problems.Count < MaxProblems;)
                {
                    int j = i;
                    var ids = new List<ulong>();
                    bool same = true;
                    while (j < list.Count && list[j].Code == list[i].Code)
                    {
                        if (!list[j].On.IsNone) ids.Add(list[j].On.Value);
                        same &= list[j].Text == list[i].Text;
                        j++;
                    }
                    var d = list[i];
                    int count = j - i;
                    m.Problems.Add(new Problem
                    {
                        Error = !d.IsWarning,
                        Text = count > 1 ? $"{CheckNetworkTool.Title(d.Code)} · {count} {CheckNetworkTool.Kinds(net, list, i, j)}" : CheckNetworkTool.Title(d.Code),
                        Sub = count == 1 ? CheckNetworkTool.Where(net, d) + d.Text : same ? d.Text : CheckNetworkTool.Where(net, d) + d.Text + $" (and {count - 1} more like it)",
                        Parts = ids.ToArray(),
                    });
                    i = j;
                }
            }
            // What the tab alone knows: a pump at its power limit, a source with under two days of water.
            foreach (var p in m.Pumps)
                if (p.Status == "Power limited")
                    m.Problems.Add(new Problem
                    {
                        Text = $"{p.Name} is at its power limit",
                        Sub = $"It pumps {p.Gpm} gpm with all its power. Lower-priority trails drop out first.",
                        Parts = new[] { p.Id },
                    });
            foreach (var s in m.Sources)
                if (s.Low)
                    m.Problems.Add(new Problem
                    {
                        Text = $"{s.Name} reaches its minimum pool in about {s.Runtime}",
                        Sub = "At the flow in and out now. The guns on it stop there.",
                        Source = s.Id,
                    });
        }

        // ---------- the mockup's fixture (ui-parity captures, the HUD's test) ----------

        /// <summary>The approved mockup's tab at 11 PM (its SNT_* fixtures), or its empty state.</summary>
        public static SnowTabModel Fixture(bool empty)
        {
            var m = new SnowTabModel();
            if (empty) return m;
            m.Empty = false;
            m.GunsRunning = 67; m.Guns = 112;
            m.WetBulbBase = "19°F"; m.WetBulbSummit = "12°F";
            m.WaterFlow = "5,930 gpm";
            m.Pumping = "77%"; m.PumpingTip = "Pump power in use of the power installed: 2,584 of 3,350 hp";
            m.Compressors = "36%"; m.CompressorsTip = "Hill air made of what the compressors can make: 536 of 1,500 cfm";
            ulong id = 1;
            void T(string name, string symbol, int guns, int run, int at, byte prio, byte target, int depth, int gpm, int cfm, string why, bool make = true, int lowPsi = 0)
            {
                var r = new TrailRow
                {
                    Id = id++, Name = name, Symbol = symbol, Make = make, Priority = prio, TargetIn = target, Guns = guns, Running = run,
                    Depth = depth + " in", AtTargetPercent = target == TrailSnowmaking.NoTarget ? -1 : at, MakeTip = "Make snow on this trail",
                };
                if (!make) { r.State = SnowTrailState.Off; r.Now = "No snowmaking"; }
                else if (run > 0)
                {
                    r.State = SnowTrailState.Running; r.Lamp = SnowLamp.Good; r.Now = $"{run} of {guns}";
                    r.NowTail = lowPsi > 0 ? $"{lowPsi} low psi" : "";
                    r.Gpm = N(gpm); r.Cfm = N(cfm);
                }
                else { r.State = SnowTrailState.Waiting; r.Now = why; r.Lamp = why == "Target met" ? SnowLamp.Quiet : SnowLamp.Warn; }
                m.Trails.Add(r);
            }
            T("Bighorn", "■", 14, 14, 62, 1, TrailSnowmaking.NoTarget, 21, 1400, 112, null);
            T("Lower Ridge", "■", 22, 20, 48, 2, 24, 19, 1820, 160, null);
            T("Moose Run", "●", 12, 12, 81, 2, 18, 17, 960, 96, null);
            T("Elk Meadow", "●", 9, 9, 35, 3, 24, 14, 810, 72, null);
            T("Timberline", "■", 16, 11, 54, 3, 24, 20, 880, 88, null, true, 5);
            T("Sundance", "■", 18, 0, 100, 3, 36, 37, 0, 0, "Target met");
            T("Catwalk", "●", 8, 0, 22, 4, 12, 6, 0, 0, "Too windy");
            T("Headwall", "◆", 10, 0, 12, 5, 24, 4, 0, 0, null, false);
            m.Trails[1].MakeTip = "2 of its guns are set by hand: switching Make snow resets them (one undo step)";
            m.Loose = new TrailRow { Name = "Not on a trail", Loose = true, Make = true, Guns = 3, Running = 1, State = SnowTrailState.Running, Lamp = SnowLamp.Good, Now = "1 of 3", Gpm = "60", Cfm = "8" };
            m.Sources.Add(new SourceRow { Id = 101, Name = "Summit Pond", Kind = "Pond", UsablePercent = 66, Low = true, Left = "7.4M gal", In = "420", Out = "3,180", Runtime = "45 h", UsableTip = "Usable water: above the minimum pool, which keeps 1.2M gal in" });
            m.Sources.Add(new SourceRow { Id = 102, Name = "Mill Creek Dam", Kind = "Dam", UsablePercent = 78, Left = "16.3M gal", In = "1,650", Out = "2,750", Runtime = "247 h", UsableTip = "Usable water: above the minimum pool, which keeps 5.0M gal in" });
            m.Sources.Add(new SourceRow { Id = 103, Name = "Lake Meridian", Kind = "Lake", Lake = true, Note = "0 in below full" });
            m.Pumps.Add(new PumpRow { Id = 201, Name = "Summit Pump House", Gpm = "3,180", Adds = "1,385 ft", AddsTip = "1,385 ft · 600 psi", LoadPercent = 87, LoadTip = "1,308 of 1,500 hp", Air = "38%", AirTip = "Hill air made of what its compressor can make: 384 of 1,000 cfm", Status = "Boosting", Lamp = SnowLamp.Good });
            m.Pumps.Add(new PumpRow { Id = 202, Name = "Mill Creek Pump House", Gpm = "2,750", Adds = "1,290 ft", AddsTip = "1,290 ft · 559 psi", LoadPercent = 100, LoadFull = true, LoadTip = "1,050 of 1,050 hp", Air = "30%", AirTip = "Hill air made of what its compressor can make: 152 of 500 cfm", Status = "Power limited", Lamp = SnowLamp.Warn });
            m.Pumps.Add(new PumpRow { Id = 203, Name = "Booster 1", Gpm = "1,460", Adds = "520 ft", AddsTip = "520 ft · 225 psi", LoadPercent = 57, LoadTip = "226 of 400 hp", Status = "Boosting", Lamp = SnowLamp.Good });
            m.Pumps.Add(new PumpRow { Id = 204, Name = "Booster 2", Off = true, Status = "Off", Lamp = SnowLamp.Quiet });
            m.Problems.Add(new Problem { Error = true, Text = "5 guns on Timberline are short of pressure", Sub = "They need 250 psi and get 180 to 230. A booster pump or a larger line would lift it.", Parts = new ulong[] { 1 } });
            m.Problems.Add(new Problem { Text = "Mill Creek Pump House is at its power limit", Sub = "It pumps 2,750 gpm of the 3,100 its guns ask for. Lower-priority trails drop out first.", Parts = new ulong[] { 202 } });
            m.Problems.Add(new Problem { Text = "Summit Pond reaches its minimum pool in about 45 h", Sub = "At tonight's draw. The guns on it stop there.", Source = 101 });
            m.Lead = "3 problems";
            m.LeadWarn = m.ProblemDot = m.ProblemDotBad = true;
            return m;
        }

        // ---------- words ----------

        static string N(long v) => v.ToString("N0", CultureInfo.InvariantCulture);

        static string Degrees(int tenthsF, bool metric)
        {
            int d = HudText.WholeDegrees(tenthsF, metric);
            return (d < 0 ? "−" + (-d).ToString(CultureInfo.InvariantCulture) : d.ToString(CultureInfo.InvariantCulture)) + (metric ? "°C" : "°F");
        }

        /// <summary>A snow depth from 0.1 in: "21 in" (or "53 cm").</summary>
        static string Snow(int tenthsIn, bool metric) => HudText.WholeSnow(tenthsIn, metric).ToString(CultureInfo.InvariantCulture) + (metric ? " cm" : " in");

        static string Gallons(long g) =>
            g >= 1_000_000 ? (g / 1e6).ToString("N1", CultureInfo.InvariantCulture) + "M gal" : N(g) + " gal";
    }
}
