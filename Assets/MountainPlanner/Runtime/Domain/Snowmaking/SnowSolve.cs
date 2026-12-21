using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Design;

namespace MountainPlanner.Domain.Snowmaking
{
    /// <summary>What the caller asks of one gun for a solve (by <see cref="HydraulicGraph.Guns"/> index).</summary>
    public struct GunAsk
    {
        /// <summary>The gun should run: forced On, or Auto with its trail making snow (4.16), or every gun in a network check.</summary>
        public bool Wanted;
        /// <summary>Forced On by its override (SM-02): it runs even when too warm, drawing stage 1 and making no snow.</summary>
        public bool Forced;
        /// <summary>The wet bulb at the gun's cell, tenths of a degree F (WX-02 plus the hydrant's keyed jitter).</summary>
        public int WetBulbTenthsF;
        /// <summary>SG-07: its trail's priority, 1 (high) – 5 (low); 3 until 4.16 sets one.</summary>
        public int Priority;
        /// <summary>SG-07 v2 (BB122): its trail, a stable key (0: on no trail). Short of water, the guns of one trail run or
        /// wait together.</summary>
        public int Trail;
        /// <summary>SG-07 v2 (BB122): some gun on its trail has made snow tonight (since noon): that trail keeps its turn.</summary>
        public bool TrailRanTonight;
    }

    /// <summary>A source's state for a solve (WS-05).</summary>
    public readonly struct SourceLevel
    {
        public readonly int LevelMm;
        /// <summary>Above its floor (MinPool, or a lake's drawdown limit): it supplies.</summary>
        public readonly bool Supplying;
        /// <summary>At full pool: an outlet into it stops.</summary>
        public readonly bool Full;
        public readonly bool IsLake;
        public SourceLevel(int levelMm, bool supplying, bool full, bool isLake)
        {
            LevelMm = levelMm;
            Supplying = supplying;
            Full = full;
            IsLake = isLake;
        }
    }

    public enum GunState : byte
    {
        /// <summary>Not asked to run (Off, or Auto with nothing calling for snow).</summary>
        Idle,
        /// <summary>Asked to run but too warm (Auto above 28 °F wet bulb).</summary>
        TooWarm,
        Running,
        /// <summary>Forced on above 28 °F: draws water, makes no snow (HY-09 20).</summary>
        RunningWarm,
        /// <summary>Shut off for pressure (HY-09 12).</summary>
        ShortOfPressure,
        /// <summary>Dropped for air (HY-09 18).</summary>
        ShortOfAir,
        /// <summary>No water reaches it (no hydrant, no route, a closed valve).</summary>
        NoWater,
        /// <summary>Task 4.16 round 2: every source its line draws on is at its floor (a pond's minimum pool, a lake's
        /// drawdown limit), so its intakes are shut; it runs again when one refills.</summary>
        SourceLow,
        /// <summary>SG-07 v2 (BB122): off for its turn. The pumps can't feed every gun asked at once, so whole trails wait in
        /// SG-07's order; this gun would run with the others off, so it isn't a problem: it runs when the water frees up.</summary>
        Waiting,
    }

    public enum PumpState : byte { Off, Boosting, PowerLimited, Throttled, NoForwardFlow }

    /// <summary>
    /// HY-07 and HY-08's job around the Newton solve, and SG-06/SG-07's limits: one instance per compiled network, kept
    /// between solves so each starts warm from the last (plan v2: snappy). <see cref="Run"/> sets the water, sheds guns for
    /// air, solves, throttles pumps over the pipe class, sheds guns short of pressure in SG-07's order and re-solves (at
    /// most <see cref="MaxResolves"/> times), then reads every pressure, flow and diagnostic into its result arrays. The tools'
    /// live preview and the simulation's job both run it; it touches no other state.
    /// <para>
    /// **Which guns go (Bug Bash 2, the boosters' loop, 2026-12-15).** Shutting a gun off only ever raises the pressure
    /// everywhere, so the guns short with every asked gun running are the only ones that can need to go, and "the first m
    /// of them in SG-07's order" is enough for the rest from some m on: that m is found by halving, a solve a step, and no
    /// gun goes that the rest could have carried. (It shed half of the short guns a round and never looked back: on the
    /// owner's 240-gun network 204 went and the 36 left stood at 438 psi and more, needing 100.) Where the guns differ in
    /// priority, the ones short even with every other gun off go first, whatever their priority: no other gun's going helps them.
    /// </para>
    /// </summary>
    public sealed class SnowSolve
    {
        /// <summary>p4-02's defaults (HY-07, HY-08); the simulation passes its Pacing's (MaxResolves, PipeClass).</summary>
        public const int DefaultMaxResolves = 10;
        public const double DefaultPipeClassPsi = 1000;
        /// <summary>The re-solves allowed and the pipe class (psi) this solve uses: warn above 80 % of the class.</summary>
        public readonly int MaxResolves;
        public readonly double ClassPsi, ClassWarnPsi;
        /// <summary>HY-07: the pipe class, its warning band and the velocity warning.</summary>
        public const double VelocityWarnFtS = 15;

        public readonly HydraulicGraph Graph;
        public readonly HydraulicSolver Solver;

        // Results, reused.
        public readonly GunState[] GunStates;
        public readonly GunStage[] GunStages;
        /// <summary>Each gun's pressure at its hydrant (grade), psi; NaN without a solution.</summary>
        public readonly double[] GunPsi;
        public readonly PumpState[] PumpStates;   // per link (pumps only)
        public readonly List<SnowDiagnostic> Diagnostics = new List<SnowDiagnostic>();
        public bool Solved { get; private set; }
        public int Resolves { get; private set; }
        public int TotalIterations { get; private set; }
        public double DemandGpm { get; private set; }
        /// <summary>Air drawn and available per component, cfm.</summary>
        public readonly int[] AirDrawn;

        readonly bool[] _active;
        readonly List<int> _short = new List<int>();
        readonly int[] _order;
        /// <summary>Each gun's pressure with every asked gun running (the first solve), psi: what it is shed on.</summary>
        readonly double[] _askedPsi;
        readonly bool[] _hopeless, _isShort, _net;
        readonly List<int> _stops = new List<int>();
        int _solves, _count;

        public SnowSolve(HydraulicGraph g, int maxResolves = DefaultMaxResolves, double pipeClassPsi = DefaultPipeClassPsi)
        {
            if (maxResolves < 0) throw new ArgumentOutOfRangeException(nameof(maxResolves));
            if (!(pipeClassPsi > 0)) throw new ArgumentOutOfRangeException(nameof(pipeClassPsi));
            MaxResolves = maxResolves;
            ClassPsi = pipeClassPsi;
            ClassWarnPsi = pipeClassPsi * 0.8;
            Graph = g;
            Solver = new HydraulicSolver(g);
            int guns = g.Guns.Length;
            GunStates = new GunState[guns];
            GunStages = new GunStage[guns];
            GunPsi = new double[guns];
            PumpStates = new PumpState[g.LinkCount];
            AirDrawn = new int[g.ComponentCfm.Length];
            _active = new bool[guns];
            _order = new int[guns];
            _askedPsi = new double[guns];
            _hopeless = new bool[guns];
            _isShort = new bool[guns];
            _net = new bool[Math.Max(1, g.ComponentHasWater.Length)];
        }

        /// <summary>Runs the solve. <paramref name="asks"/> is indexed like <see cref="HydraulicGraph.Guns"/>.</summary>
        /// <param name="cold">Start from nothing, not the last answer: the simulation's state solves are cold, so what they move
        /// is a function of the inputs alone and a reloaded game moves the same water (SI-22).</param>
        public bool Run(GunAsk[] asks, Func<ulong, SourceLevel> source, bool cold = false)
        {
            var g = Graph;
            var s = Solver;
            Diagnostics.Clear();
            Diagnostics.AddRange(g.Diagnostics);
            Resolves = 0;
            TotalIterations = 0;
            var blockedGun = new HashSet<SnowId>();
            foreach (var d in g.Diagnostics) if (d.Code == 2 || d.Code == 4 || d.Code == 19) blockedGun.Add(d.On);

            // The water: heads at each source's surface; intakes on sources at their floor shut, outlets into full ponds shut.
            var wetComponent = new bool[g.ComponentHasWater.Length];
            var lowComponent = new bool[g.ComponentHasWater.Length];
            var noted = new HashSet<ulong>();
            for (int k = 0; k < g.LinkCount; k++)
            {
                var kind = g.LinkKind[k];
                if (kind != HLinkKind.Intake && kind != HLinkKind.Outlet) continue;
                int water = kind == HLinkKind.Intake ? g.A[k] : g.B[k];
                ulong src = g.Source[water];
                var lv = src == 0 ? new SourceLevel(0, false, true, false) : source(src);
                s.SetWater(water, lv.LevelMm * HydraulicGraph.FtPerMm);
                bool shut = kind == HLinkKind.Intake ? !lv.Supplying : lv.Full;
                s.ForceShut(k, shut);
                if (kind == HLinkKind.Intake && !shut) wetComponent[g.Component[water]] = true;
                if (kind == HLinkKind.Intake && shut && src != 0) lowComponent[g.Component[water]] = true;
                if (kind == HLinkKind.Intake && shut && src != 0 && noted.Add(src))
                    Diagnostics.Add(lv.IsLake
                        ? new SnowDiagnostic(17, g.LinkDesign[k], "The lake is at its drawdown limit: its intake is shut.")
                        : new SnowDiagnostic(16, g.LinkDesign[k], "The source is at its minimum pool: its intake is shut."));
            }

            // Stages and who wants to run.
            for (int i = 0; i < g.Guns.Length; i++)
            {
                var a = asks[i];
                _active[i] = false;
                GunPsi[i] = double.NaN;
                GunStages[i] = default;
                if (!a.Wanted) { GunStates[i] = GunState.Idle; continue; }
                var spec = GunCatalog.Spec(g.Guns[i].Model);
                var stage = spec.StepAt(a.WetBulbTenthsF);
                bool warm = stage.IsNone;
                if (warm && !a.Forced) { GunStates[i] = GunState.TooWarm; continue; }
                GunStages[i] = warm ? spec.Forced : stage;
                int node = g.GunNode[i];
                if (node < 0 || blockedGun.Contains(g.Guns[i].Id) || !wetComponent[g.Component[node]])
                {
                    GunStates[i] = node >= 0 && !blockedGun.Contains(g.Guns[i].Id) && lowComponent[g.Component[node]] ? GunState.SourceLow : GunState.NoWater;
                    continue;
                }
                GunStates[i] = warm ? GunState.RunningWarm : GunState.Running;
                _active[i] = true;
            }

            // SG-06: each component's compressors feed its guns; over the supply, guns drop in SG-07's order.
            Array.Clear(AirDrawn, 0, AirDrawn.Length);
            for (int i = 0; i < g.Guns.Length; i++) if (_active[i]) AirDrawn[g.Component[g.GunNode[i]]] += GunStages[i].AirCfm;
            for (int c = 0; c < AirDrawn.Length; c++)
            {
                if (AirDrawn[c] <= g.ComponentCfm[c]) continue;
                int count = DropOrder(asks, i => _active[i] && g.Component[g.GunNode[i]] == c);
                for (int j = 0; j < count && AirDrawn[c] > g.ComponentCfm[c]; j++)
                {
                    int i = _order[j];
                    _active[i] = false;
                    AirDrawn[c] -= GunStages[i].AirCfm;
                    GunStates[i] = GunState.ShortOfAir;
                    Diagnostics.Add(new SnowDiagnostic(18, g.Guns[i].Id, g.ComponentCfm[c] == 0
                        ? "No compressor feeds this gun: a pump house on its network supplies air."
                        : "Short of air: the compressors on this network are full."));
                }
            }

            bool warmStart = !cold && s.HasSolution;
            Solved = false;
            _solves = 0;
            for (int i = 0; i < g.Guns.Length; i++) _askedPsi[i] = double.NaN;
            // Every gun that may run.
            if (!Settle(ref warmStart, 1)) return NotConverged();
            if (FindShort(record: true) > 0)
            {
                // SG-07 v2 (BB122, owner 2026-12-20): the guns that may go are the short ones and, where the short ones stand on
                // trails, every running gun of a trail on their networks: short of water, whole trails wait from the lowest
                // in SG-07's order up, and a trail's guns run together. (Only the short guns went, one by one, so the guns
                // left running were scattered over many trails and every one off was a problem.) Shutting guns off only
                // raises the pressure everywhere, so with all of these off nothing but the hopeless is short.
                Array.Clear(_net, 0, _net.Length);
                bool trails = false;
                for (int i = 0; i < g.Guns.Length; i++)
                    if (_isShort[i] && asks[i].Trail != 0) { _net[g.Component[g.GunNode[i]]] = true; trails = true; }
                int count = DropOrder(asks, i => _isShort[i] || trails && _active[i] && asks[i].Trail != 0 && _net[g.Component[g.GunNode[i]]]);
                _count = count;
                bool[] hopeless = _hopeless;
                Array.Clear(hopeless, 0, hopeless.Length);
                int pinned = 0;
                bool allOffKnown = false;
                if (_solves < MaxResolves)
                {
                    // With none of them running: a gun short even so is short whatever else goes, so those go first (each a
                    // problem), and a dead branch's guns don't take with them the trails that some going would have saved.
                    Drop(count);
                    if (!Settle(ref warmStart, 1)) return NotConverged();
                    allOffKnown = true;
                    for (int j = 0; j < count; j++)
                    {
                        int i = _order[j];
                        hopeless[i] = _isShort[i] && s.GradePsi(g.GunNode[i]) < MinPsiOf(i) - 1e-6;
                        if (hopeless[i]) pinned++;
                    }
                    if (pinned > 0)
                        Array.Sort(_order, 0, count, Comparer<int>.Create((x, y) =>
                            hopeless[x] != hopeless[y] ? (hopeless[x] ? -1 : 1) : Rank(asks, x, y)));
                }
                // The places the search may stop: after the hopeless, and at the end of each trail's guns (a gun on no trail
                // is a trail of its own). Stopping at 0 is never enough (a gun is short), stopping at `count` always is.
                _stops.Clear();
                _stops.Add(0);
                if (pinned > 0) _stops.Add(pinned);
                for (int j = pinned; j < count; j++)
                    if (j + 1 == count || !SameTrail(asks, _order[j], _order[j + 1])) _stops.Add(j + 1);
                // The first stops[lo] going isn't enough; the first stops[hi] going is; `at` of them stand off in the solver
                // now. Every solve but the last leaves one re-solve for it, so the answer read is the one for the guns left on.
                int lo = 0, hi = _stops.Count - 1, at = allOffKnown ? count : 0;
                while (hi - lo > 1 && _solves < MaxResolves)
                {
                    int mid = (lo + hi) / 2;
                    Drop(_stops[mid]);
                    at = _stops[mid];
                    if (!Settle(ref warmStart, 1)) return NotConverged();
                    if (FindShort(record: false) > 0) lo = mid; else hi = mid;
                }
                // The last trail to go, gun by gun (lowest pressure first): what it can run beside the trails left on still
                // runs, so a trail too big for the water alone isn't kept off every night.
                int lo2 = _stops[lo], hi2 = _stops[hi];
                while (hi2 - lo2 > 1 && _solves < MaxResolves)
                {
                    int mid = (lo2 + hi2) / 2;
                    Drop(mid);
                    at = mid;
                    if (!Settle(ref warmStart, 1)) return NotConverged();
                    if (FindShort(record: false) > 0) lo2 = mid; else hi2 = mid;
                }
                int off = hi2;
                Drop(off);
                if (at != off && !Settle(ref warmStart, 0)) return NotConverged();
                // A gun short even with the others off is a problem; one off for its turn waits (SG-07 v2).
                for (int j = 0; j < off; j++) GunStates[_order[j]] = hopeless[_order[j]] || !allOffKnown && _isShort[_order[j]] ? GunState.ShortOfPressure : GunState.Waiting;
            }
            Resolves = Math.Max(0, _solves - 1);
            Solved = true;
            Read();
            return true;
        }

        bool NotConverged()
        {
            Resolves = Math.Max(0, _solves - 1);
            Diagnostics.Add(new SnowDiagnostic(10, SnowId.None, "The hydraulic equations did not converge: the last good solution stands."));
            return false;
        }

        /// <summary>The first <paramref name="m"/> guns of the drop order stand off, the rest of it run.</summary>
        void Drop(int m)
        {
            for (int j = 0; j < _count; j++) _active[_order[j]] = j >= m;
        }

        // SG-07 v2: one trail's guns (a gun on no trail is a trail of its own).
        static bool SameTrail(GunAsk[] asks, int x, int y) => asks[x].Trail != 0 && asks[x].Trail == asks[y].Trail;

        /// <summary>
        /// Solves for the guns running now, the pumps throttled to the pipe class for this set of guns alone (HY-07): a
        /// throttle found with fewer guns running is not kept for more. It stops throttling when only <paramref name="reserve"/>
        /// re-solves are left of HY-08's ten. False when the equations don't converge.
        /// </summary>
        bool Settle(ref bool warmStart, int reserve)
        {
            var g = Graph;
            var s = Solver;
            for (int k = 0; k < g.LinkCount; k++) s.BoostPsi[k] = 0;
            for (;;)
            {
                s.ClearDemands();
                DemandGpm = 0;
                for (int i = 0; i < g.Guns.Length; i++)
                    if (_active[i]) { s.AddDemand(g.GunNode[i], GunStages[i].WaterGpm); DemandGpm += GunStages[i].WaterGpm; }
                bool ok = s.Solve(warmStart);
                TotalIterations += s.Iterations;
                _solves++;
                if (!ok) return false;
                warmStart = true;
                if (_solves + reserve > MaxResolves || !Throttle()) return true;
            }
        }

        /// <summary>The running guns under their least pressure, into <see cref="_short"/> (and, the first time, every running
        /// gun's pressure for the drop order and the diagnostics).</summary>
        int FindShort(bool record)
        {
            var g = Graph;
            var s = Solver;
            if (record) { _short.Clear(); Array.Clear(_isShort, 0, _isShort.Length); }
            int n = 0;
            for (int i = 0; i < g.Guns.Length; i++)
            {
                if (!_active[i]) continue;
                double psi = s.GradePsi(g.GunNode[i]);
                if (record) { GunPsi[i] = psi; _askedPsi[i] = psi; }
                if (psi >= MinPsiOf(i) - 1e-6) continue;
                n++;
                if (record) { _short.Add(i); _isShort[i] = true; }
            }
            return n;
        }

        // SG-07 v2 (BB122): low priority first (5 before 1); then a trail that hasn't run tonight before one that has (it keeps
        // its turn); then by trail, the highest key first, so a trail's guns lie together; then, inside a trail (and between
        // guns on no trail), the lowest pressure, then the furthest from the water, then by ID.
        int DropOrder(GunAsk[] asks, Func<int, bool> pick)
        {
            var g = Graph;
            int n = 0;
            for (int i = 0; i < g.Guns.Length; i++) if (pick(i)) _order[n++] = i;
            Array.Sort(_order, 0, n, Comparer<int>.Create((x, y) => Rank(asks, x, y)));
            return n;
        }

        int Rank(GunAsk[] asks, int x, int y)
        {
            var g = Graph;
            int c = asks[y].Priority.CompareTo(asks[x].Priority);
            if (c != 0) return c;
            c = asks[x].TrailRanTonight.CompareTo(asks[y].TrailRanTonight);
            if (c != 0) return c;
            c = asks[y].Trail.CompareTo(asks[x].Trail);
            if (c != 0) return c;
            double px = double.IsNaN(GunPsi[x]) ? 0 : GunPsi[x], py = double.IsNaN(GunPsi[y]) ? 0 : GunPsi[y];
            c = px.CompareTo(py);
            if (c != 0) return c;
            c = g.FromWaterFt[g.GunNode[y]].CompareTo(g.FromWaterFt[g.GunNode[x]]);
            return c != 0 ? c : g.Guns[x].Id.CompareTo(g.Guns[y].Id);
        }

        List<int>[] _adj;
        bool[] _zone;
        readonly Stack<int> _walk = new Stack<int>();

        /// <summary>
        /// HY-07: where a pipe stands over its class, the pumps that push that stretch give way, and only those (Bug Bash 2,
        /// the boosters' loop: every operating pump on the network gave way by the same amount, so a booster high on the
        /// mountain cut the pump house's pressure for lines it never fed, and two pumps in a row gave way twice over). The
        /// worst node of each network is found; the stretch it stands in is everything joined to it by pipes, reaching back
        /// through a pump that is off or already throttled to nothing; the operating pumps that discharge into that stretch
        /// throttle by the excess. One stretch a network a round: the next solve shows what is still over.
        /// <para>
        /// **From the water outward (HY-07 v3, BB132).** Of the stretches over the limit, the one with the fewest pushing
        /// pumps between it and the water goes first, and a stretch further out waits for the next round: a booster is cut
        /// only by what is still over once the pumps below it are held. (It took the worst node of the network wherever it
        /// stood: a 350 psi booster behind a house set to 1,100 was cut by 250 while the house still stood at 1,100, then
        /// the house was cut by 100 and the booster stayed cut, adding 100 where the limit left it 200.)
        /// </para>
        /// </summary>
        bool Throttle()
        {
            var g = Graph;
            var s = Solver;
            int comps = g.ComponentHasWater.Length;
            _worst ??= new double[comps];
            _worstAt ??= new int[comps];
            _worstRank ??= new int[comps];
            var worst = _worst;
            var worstAt = _worstAt;
            for (int c = 0; c < comps; c++) worstAt[c] = -1;
            bool ranked = false;
            for (int i = 0; i < g.NodeCount; i++)
            {
                if (g.Unknown[i] < 0) continue;
                double psi = s.Psi(i);
                if (psi - ClassPsi <= 0.5) continue;
                if (!ranked) { RankFromWater(); ranked = true; }
                int c = g.Component[i], r = _rank[i];
                if (worstAt[c] < 0 || r < _worstRank[c] || r == _worstRank[c] && psi > worst[c]) { worst[c] = psi; worstAt[c] = i; _worstRank[c] = r; }
            }
            if (!ranked) return false;
            bool any = false;
            for (int c = 0; c < comps; c++)
            {
                if (worstAt[c] < 0) continue;
                double over = worst[c] - ClassPsi;
                if (over <= 0.5) continue;
                _adj ??= g.Adjacency();
                _zone ??= new bool[g.NodeCount];
                Array.Clear(_zone, 0, _zone.Length);
                _walk.Clear();
                _zone[worstAt[c]] = true;
                _walk.Push(worstAt[c]);
                while (_walk.Count > 0)
                {
                    int x = _walk.Pop();
                    foreach (int k in _adj[x])
                    {
                        if (g.ValveClosed[k] || s.Shut[k]) continue;
                        int y;
                        if (g.LinkKind[k] == HLinkKind.Pipe) y = g.A[k] == x ? g.B[k] : g.A[k];
                        else if (g.LinkKind[k] == HLinkKind.Pump && g.B[k] == x)
                        {
                            // Upstream through a pump: one that pushes gives way here; one that adds nothing is a pipe.
                            bool pushes = g.Pump[k].On && !(s.BoostPsi[k] > 0 && s.BoostPsi[k] <= 1);
                            if (pushes)
                            {
                                // From what it adds now: at its power limit that is less than its setpoint.
                                double set = s.BoostPsi[k] > 0 ? s.BoostPsi[k] : g.Pump[k].BoostPsi;
                                double adds = (s.H[g.B[k]] - s.H[g.A[k]]) / HydraulicGraph.FtPerPsi;
                                double boost = Math.Min(set, Math.Max(adds, 0)) - over;
                                s.BoostPsi[k] = Math.Max(1, boost);
                                any = true;
                                continue;
                            }
                            y = g.A[k];
                        }
                        else continue;
                        if (_zone[y]) continue;
                        _zone[y] = true;
                        _walk.Push(y);
                    }
                }
            }
            return any;
        }

        double[] _worst;
        int[] _worstAt, _worstRank, _rank;
        readonly Stack<int> _level = new Stack<int>(), _nextLevel = new Stack<int>();

        /// <summary>Each node's count of pushing pumps on the way from the water with the fewest (HY-07 v3): pipes, valves
        /// and pumps that add nothing count none; a shut link passes nothing; int.MaxValue where no water comes.</summary>
        void RankFromWater()
        {
            var g = Graph;
            var s = Solver;
            _adj ??= g.Adjacency();
            _rank ??= new int[g.NodeCount];
            for (int i = 0; i < _rank.Length; i++) _rank[i] = int.MaxValue;
            _level.Clear();
            _nextLevel.Clear();
            for (int i = 0; i < g.NodeCount; i++) if (g.Kind[i] == HNodeKind.Water) { _rank[i] = 0; _level.Push(i); }
            for (int level = 0; _level.Count > 0; level++)
            {
                while (_level.Count > 0)
                {
                    int x = _level.Pop();
                    if (_rank[x] != level) continue;
                    foreach (int k in _adj[x])
                    {
                        if (g.ValveClosed[k] || s.Shut[k]) continue;
                        bool pipe = g.LinkKind[k] == HLinkKind.Pipe;
                        if (!pipe && g.A[k] != x) continue;
                        int y = g.A[k] == x ? g.B[k] : g.A[k];
                        bool pushes = g.LinkKind[k] == HLinkKind.Pump && g.Pump[k].On && !(s.BoostPsi[k] > 0 && s.BoostPsi[k] <= 1);
                        int r = level + (pushes ? 1 : 0);
                        if (_rank[y] <= r) continue;
                        _rank[y] = r;
                        (pushes ? _nextLevel : _level).Push(y);
                    }
                }
                while (_nextLevel.Count > 0) _level.Push(_nextLevel.Pop());
            }
        }

        void Read()
        {
            var g = Graph;
            var s = Solver;
            for (int i = 0; i < g.Guns.Length; i++)
            {
                if (g.GunNode[i] >= 0) GunPsi[i] = s.GradePsi(g.GunNode[i]);
                if (GunStates[i] == GunState.ShortOfPressure)
                {
                    // Off, its hydrant reads what the running guns leave it: short even with the others off (SG-07 v2: a gun
                    // that would run then waits instead, and isn't listed).
                    double asked = double.IsNaN(_askedPsi[i]) ? GunPsi[i] : _askedPsi[i];
                    Diagnostics.Add(new SnowDiagnostic(12, g.Guns[i].Id, GunPsi[i] < MinPsiOf(i) - 1e-6
                        ? $"Short of pressure: needs {MinPsiOf(i)} psi, has {Math.Max(0, GunPsi[i]):0}."
                        : $"Short of pressure: needs {MinPsiOf(i)} psi and would have {Math.Max(0, asked):0} with every gun running."));
                }
                // Task 4.16 (owner's first test, 2026-12-01): one reason a gun: "too warm" only for a forced gun still running
                // after the air and the pressure (a gun short of either is listed for that alone).
                else if (GunStates[i] == GunState.RunningWarm)
                    Diagnostics.Add(new SnowDiagnostic(20, g.Guns[i].Id, "Forced on while too warm: it draws water and makes no snow."));
            }
            for (int k = 0; k < g.LinkCount; k++)
            {
                PumpStates[k] = PumpState.Off;
                if (g.LinkKind[k] != HLinkKind.Pump || !g.Pump[k].On) continue;
                if (s.Shut[k])
                {
                    PumpStates[k] = PumpState.NoForwardFlow;
                    Diagnostics.Add(new SnowDiagnostic(11, g.LinkDesign[k], "This pump has no forward flow: the water downstream stands higher than it can push."));
                }
                else if (s.BoostPsi[k] > 0) PumpStates[k] = PumpState.Throttled;
                else PumpStates[k] = s.Q[k] > s.PowerLimitGpm(k) ? PumpState.PowerLimited : PumpState.Boosting;
            }
            var over = new HashSet<SnowId>();
            var fast = new HashSet<SnowId>();
            for (int k = 0; k < g.LinkCount; k++)
            {
                if (g.LinkKind[k] != HLinkKind.Pipe) continue;
                if (VelocityFt(k) > VelocityWarnFtS && fast.Add(g.LinkDesign[k]))
                    Diagnostics.Add(new SnowDiagnostic(14, g.LinkDesign[k], $"Water runs at {VelocityFt(k):0.0} ft/s here (over 15): a bigger pipe loses less."));
                double psi = Math.Max(s.Unknown(g.A[k]) ? s.Psi(g.A[k]) : 0, s.Unknown(g.B[k]) ? s.Psi(g.B[k]) : 0);
                if (psi > ClassWarnPsi && over.Add(g.LinkDesign[k]))
                    Diagnostics.Add(new SnowDiagnostic(13, g.LinkDesign[k], psi > ClassPsi + 0.5
                        ? $"{psi:#,0} psi, over the {ClassPsi:#,0} psi pipe limit: the pumps hold back."
                        : $"{psi:#,0} psi, near the {ClassPsi:#,0} psi pipe limit."));
            }
            for (int i = 0; i < g.NodeCount; i++)
            {
                if (g.Kind[i] != HNodeKind.HighPoint || g.Unknown[i] < 0) continue;
                if (s.Psi(i) < 0)
                {
                    var pipe = SnowId.None;
                    for (int k = 0; k < g.LinkCount; k++) if (g.A[k] == i || g.B[k] == i) { pipe = g.LinkDesign[k]; break; }
                    Diagnostics.Add(new SnowDiagnostic(15, pipe, "Air lock: the pipe's highest point can't stay full of water."));
                }
            }
        }

        /// <summary>SG-02 v2: gun <paramref name="i"/>'s least pressure, by its model.</summary>
        public int MinPsiOf(int i) => GunCatalog.Spec(Graph.Guns[i].Model).MinPsi;

        public double VelocityFt(int link) => HydraulicGraph.VelocityFtS(Solver.Q[link], Graph.DiameterIn[link]);
    }

    static class SolverExt
    {
        public static bool Unknown(this HydraulicSolver s, int node) => s.Graph.Unknown[node] >= 0;
    }
}
