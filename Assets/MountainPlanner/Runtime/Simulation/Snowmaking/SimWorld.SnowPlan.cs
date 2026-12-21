using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;

namespace MountainPlanner.Simulation
{
    /// <summary>
    /// SM-02 v4 (task 4.16 commit 3): each built trail's snowmaking schedule, by trail id (sorted), as the app resolves it
    /// for each run (its shaped trail's, else its own). A view command: sent again after every load (like the mowing).
    /// </summary>
    public sealed class SimSnowPlan
    {
        public readonly ulong[] TrailIds;
        public readonly bool[] Make;
        public readonly byte[] Priority, TargetIn;

        public SimSnowPlan(ulong[] trailIds, bool[] make, byte[] priority, byte[] targetIn)
        {
            TrailIds = trailIds ?? Array.Empty<ulong>();
            Make = make ?? Array.Empty<bool>();
            Priority = priority ?? Array.Empty<byte>();
            TargetIn = targetIn ?? Array.Empty<byte>();
        }

        /// <summary>The payload for <paramref name="runs"/> (trail id, schedule), sorted by id.</summary>
        public static SimSnowPlan From(IReadOnlyList<KeyValuePair<ulong, TrailSnowmaking>> runs)
        {
            int n = runs?.Count ?? 0;
            var ids = new ulong[n];
            var order = new int[n];
            for (int i = 0; i < n; i++) { ids[i] = runs[i].Key; order[i] = i; }
            Array.Sort(ids, order);
            var make = new bool[n]; var pri = new byte[n]; var target = new byte[n];
            for (int i = 0; i < n; i++)
            {
                var s = runs[order[i]].Value;
                make[i] = s.Make; pri[i] = s.Priority; target[i] = s.TargetIn;
            }
            return new SimSnowPlan(ids, make, pri, target);
        }

        public string Problem()
        {
            int n = TrailIds.Length;
            if (Make.Length != n || Priority.Length != n || TargetIn.Length != n) return "the trails don't line up";
            for (int i = 1; i < n; i++) if (TrailIds[i] <= TrailIds[i - 1]) return "the trails aren't in id order";
            for (int i = 0; i < n; i++)
                if (!TrailSnowmaking.ValidPriority(Priority[i]) || !TrailSnowmaking.ValidTarget(TargetIn[i])) return "a trail's schedule is out of range";
            return null;
        }

        public bool SameAs(SimSnowPlan o)
        {
            if (o == null || o.TrailIds.Length != TrailIds.Length) return false;
            for (int i = 0; i < TrailIds.Length; i++)
                if (o.TrailIds[i] != TrailIds[i] || o.Make[i] != Make[i] || o.Priority[i] != Priority[i] || o.TargetIn[i] != TargetIn[i]) return false;
            return true;
        }

        /// <summary>The schedule for <paramref name="trailId"/>: its own, or the default for a trail the plan doesn't name.</summary>
        public TrailSnowmaking For(ulong trailId)
        {
            int i = Array.BinarySearch(TrailIds, trailId);
            return i >= 0 ? new TrailSnowmaking(Make[i], Priority[i], TargetIn[i]) : TrailSnowmaking.Default;
        }

        public static readonly SimSnowPlan None = new SimSnowPlan(null, null, null, null);
    }

    /// <summary>
    /// Task 4.16 commit 3 (SM-01 v2, SM-02 v4, SG-07 v2): Auto guns run by their trail's schedule.
    /// - **Which trail (SM-01 v2).** A gun belongs to the trail its fixed patch lands on most: its stencil's weight summed
    ///   per owner over the fine cells; ties to the lower trail; a patch on no trail's cells belongs to none. Worked out
    ///   again whenever the guns or the trail layout change; never saved.
    /// - **When (SM-02 v5).** An Auto gun starts once its hydrant's wet bulb (± a keyed jitter per hydrant) is
    ///   <see cref="Pacing.AutoStartUnderTenthsF"/> under its model's start and its trail's target isn't met (a gun on no
    ///   trail has no target); it then runs until the wet bulb is above the start or the target is met. A trail's Make snow
    ///   is not a gate here: changing it sets the trail's guns Auto or Off in the design (<see cref="SetTrailSnowmaking"/>),
    ///   and a gun the player sets by hand afterwards keeps its own setting. Met: <see cref="Pacing.TargetSharePermille"/>
    ///   of the trail's painted cells hold the target depth; its guns start again under <see cref="Pacing.TargetRestartPermille"/>.
    ///   The latch is one byte a gun, saved (sidecar v17's gun block). On and Off override it all.
    /// - **Priority (SG-07 v2).** Each gun asks at its trail's priority (3 with no trail), so the solve drops a priority 5
    ///   trail's guns first.
    /// </summary>
    public sealed partial class SimWorld
    {
        /// <summary>An Auto gun's latch: idle, running, or stopped at its trail's target (waits for the restart share).</summary>
        internal const byte AutoIdle = 0, AutoRunning = 1, AutoMet = 2;

        /// <summary>Why an Auto gun isn't running (the gun card; beside its solve state).</summary>
        public enum AutoWhy : byte
        {
            None = 0, TargetMet = 3, TooWarm = 4,
            /// <summary>SM-02 v7 (task 4.37, review round 1, D7): the snow for the target is made and stands in piles: the
            /// trail needs a push, not more snow.</summary>
            TargetMade = 5,
        }

        SimSnowPlan _snowPlan = SimSnowPlan.None;
        /// <summary>Per gun (graph order): its latch, the layout trail it belongs to (−1: none) and why it waits.</summary>
        byte[] _gunAuto = Array.Empty<byte>(), _gunAutoWhy = Array.Empty<byte>();
        int[] _gunTrail = Array.Empty<int>();
        ulong _gunTrailKey;
        // Per layout trail: its schedule (from the plan), cells and cells at target this hour (pooled).
        int[] _spCells = Array.Empty<int>(), _spAtTarget = Array.Empty<int>(), _spGuns = Array.Empty<int>(), _spRunning = Array.Empty<int>();
        /// <summary>Commit 4 (SM-08 v2), for the dashboard only (never saved, never hashed): each trail with guns, its painted
        /// cells and their depths' sum (µm).</summary>
        int[] _spAllCells = Array.Empty<int>();
        long[] _spDepthUm = Array.Empty<long>();
        // SM-02 v7: per layout trail, the water its cells at target hold over the target's (the piles) and the water its
        // other cells lack of it, µm summed, and how many those are.
        long[] _spOver = Array.Empty<long>(), _spLack = Array.Empty<long>();
        int[] _spUnder = Array.Empty<int>();
        long[] _spWeight = Array.Empty<long>();
        TrailSnowmaking[] _spPlan = Array.Empty<TrailSnowmaking>();
        bool[] _spNeed = Array.Empty<bool>();
        SimTrailSnowmaking _trailSnowmaking;
        SimGunTrails _gunTrails = SimGunTrails.None;

        /// <summary>Each gun's trail as of the last solve (any solve, not only the hour's): the screen's trail card and tools.</summary>
        public SimGunTrails GunTrails => _gunTrails;

        /// <summary>The plan playing now (tests).</summary>
        internal SimSnowPlan SnowPlan => _snowPlan;
        /// <summary>Each built trail's snowmaking as of the last face hour (the trail card), or null without guns.</summary>
        public SimTrailSnowmaking TrailSnowmaking => _trailSnowmaking;

        /// <summary>The <see cref="SimCommandKind.SetTrailSnowmaking"/> command: null clears the plan (every trail on its default).</summary>
        bool ApplySnowPlan(object payload)
        {
            var plan = payload == null ? SimSnowPlan.None : payload as SimSnowPlan;
            if (plan == null || plan.Problem() != null) return false;
            if (plan.SameAs(_snowPlan)) return true;
            _snowPlan = plan;
            _gunTrailKey = 0;   // the schedules come with the trails: map again
            RequestSnowSolve();
            return true;
        }

        /// <summary>Keeps the gun → trail map and the per-trail schedules current (the guns, the layout or the plan changed).</summary>
        void MapGunTrails(HydraulicGraph g)
        {
            var L = _trailLayout;
            ulong key = (_snowNet?.Hash ?? 0) * 31 + (L != null ? L.Hash() : 0) + 1;
            int n = g.Guns.Length;
            if (key == _gunTrailKey && _gunTrail.Length == n) return;
            _gunTrailKey = key;
            if (_gunTrail.Length != n) _gunTrail = new int[n];
            int trails = L?.Trails ?? 0;
            if (_spPlan.Length != trails)
            {
                _spPlan = new TrailSnowmaking[trails];
                _spCells = new int[trails]; _spAtTarget = new int[trails]; _spGuns = new int[trails]; _spRunning = new int[trails];
                _spAllCells = new int[trails]; _spDepthUm = new long[trails];
                _spOver = new long[trails]; _spLack = new long[trails]; _spUnder = new int[trails];
                _spWeight = new long[trails]; _spNeed = new bool[trails];
            }
            for (int t = 0; t < trails; t++) _spPlan[t] = _snowPlan.For(L.TrailId[t]);
            bool fineOk = L != null && _wxTerrain != null && L.GridWidth == _wxTerrain.Width && L.GridHeight == _wxTerrain.Depth;
            const int cellMm = Domain.Snow.SurfaceGrid.CellMetres * 1000;
            for (int k = 0; k < n; k++)
            {
                _gunTrail[k] = -1;
                if (!fineOk) continue;
                var gun = g.Guns[k];
                var spec = GunCatalog.Spec(gun.Model);
                long sk = GunStencil.Key(spec, gun.AimCentideg);
                if (!_stencils.TryGetValue(sk, out var st)) _stencils[sk] = st = GunStencil.Build(spec, gun.AimCentideg);
                long gx = Math.DivRem(gun.At.X, 1000, out long rx) * 1000, gy = Math.DivRem(gun.At.Y, 1000, out long ry) * 1000;
                if (rx < 0) gx -= 1000;
                if (ry < 0) gy -= 1000;
                long ox = _wxTerrain.OriginXMm, oy = _wxTerrain.OriginYMm;
                int fineMm = L.FineMetres * 1000;
                int best = -1;
                long bestW = 0;
                for (int c = 0; c < st.Count; c++)
                {
                    long x = gx + st.Dx[c] * 1000L + 500, y = gy + st.Dy[c] * 1000L + 500;
                    long ci = FloorDiv(x - ox, cellMm), cj = FloorDiv(y - oy, cellMm);
                    if (ci < 0 || cj < 0 || ci >= L.GridWidth || cj >= L.GridHeight) continue;
                    int b = L.BlockOf((int)(cj * L.GridWidth + ci));
                    if (b < 0) continue;
                    int fi = (int)((x - ox - ci * cellMm) / fineMm), fj = (int)((y - oy - cj * cellMm) / fineMm);
                    int o = L.Owner[b * L.BlockCells + fj * L.PerSide + fi];
                    if (o < 0) continue;
                    long w = _spWeight[o] += st.Weight[c];
                    if (w > bestW || (w == bestW && o < best)) { bestW = w; best = o; }
                }
                // Clear only what this gun touched (the weights are per gun).
                for (int c = 0; c < st.Count && best >= 0; c++)
                {
                    long x = gx + st.Dx[c] * 1000L + 500, y = gy + st.Dy[c] * 1000L + 500;
                    long ci = FloorDiv(x - ox, cellMm), cj = FloorDiv(y - oy, cellMm);
                    if (ci < 0 || cj < 0 || ci >= L.GridWidth || cj >= L.GridHeight) continue;
                    int b = L.BlockOf((int)(cj * L.GridWidth + ci));
                    if (b < 0) continue;
                    int fi = (int)((x - ox - ci * cellMm) / fineMm), fj = (int)((y - oy - cj * cellMm) / fineMm);
                    int o = L.Owner[b * L.BlockCells + fj * L.PerSide + fi];
                    if (o >= 0) _spWeight[o] = 0;
                }
                _gunTrail[k] = best;
            }
            var ids = new ulong[n];
            var trailOf = new ulong[n];
            for (int k = 0; k < n; k++)
            {
                ids[k] = g.Guns[k].Id.Value;
                trailOf[k] = _gunTrail[k] >= 0 ? L.TrailId[_gunTrail[k]] : 0;
            }
            Array.Sort(ids, trailOf);
            _gunTrails = new SimGunTrails(ids, trailOf);
        }

        /// <summary>The hydrant's keyed wet bulb jitter, tenths of a °F, in [−J, +J].</summary>
        int WetBulbJitter(SnowGun gun)
        {
            int j = Pacing.WetBulbJitterTenthsF;
            if (j <= 0) return 0;
            ulong key = gun.Hydrant.IsNone ? gun.Id.Value : gun.Hydrant.Value;
            return (int)(DesignKey.Hash(key, DesignKey.GunJitterTag, 0) % (ulong)(2 * j + 1)) - j;
        }

        /// <summary>
        /// The guns' asks by their trails' schedules (after <see cref="SnowAsks.Fill"/>): Auto guns follow their latch, and
        /// every gun asks at its trail's priority. <paramref name="decide"/> (the hour step only) moves the latches first, by
        /// the hour's wet bulbs and the trails' snow; the screen's solve reads them as they stand.
        /// </summary>
        void AutoAsks(GunAsk[] asks, bool decide)
        {
            var g = _snowNet.Graph;
            int n = g.Guns.Length;
            if (n == 0) return;
            // Only the hour step lines the per-gun arrays up (a state change); the screen's solve between hours reads the
            // latches only while they still match the graph, else its Auto guns wait.
            if (decide) AlignGuns(g);
            bool aligned = _gunIds.Length == n && _gunAuto.Length == n;
            for (int i = 0; aligned && i < n; i++) aligned = _gunIds[i] == g.Guns[i].Id.Value;
            MapGunTrails(g);
            if (decide) DecideAuto(g, asks);
            // SG-07 v2 (BB122): each gun's trail, and whether some gun of that trail has made snow tonight (the saved ledger,
            // so a reloaded game takes the same turns as an unbroken one).
            if (_spRanTonight.Length != _spPlan.Length) _spRanTonight = new bool[_spPlan.Length];
            Array.Clear(_spRanTonight, 0, _spRanTonight.Length);
            bool ledger = _gunTonightMl.Length == n && aligned;
            for (int i = 0; ledger && i < n; i++)
                if (_gunTrail[i] >= 0 && _gunTonightMl[i] > 0) _spRanTonight[_gunTrail[i]] = true;
            for (int i = 0; i < n; i++)
            {
                int t = _gunTrail[i];
                asks[i].Priority = t >= 0 ? _spPlan[t].Priority : Domain.Design.TrailSnowmaking.DefaultPriority;
                asks[i].Trail = t + 1;   // the plan's trails are in id order: a stable key (0: on no trail)
                asks[i].TrailRanTonight = t >= 0 && _spRanTonight[t];
                if (g.Guns[i].Override == GunOverride.Auto && !asks[i].Forced) asks[i].Wanted = aligned && _gunAuto[i] == AutoRunning;
            }
        }

        bool[] _spRanTonight = Array.Empty<bool>();

        /// <summary>SM-02 v4's latches for the hour (see the class summary), and each trail's figures for the card.</summary>
        void DecideAuto(HydraulicGraph g, GunAsk[] asks)
        {
            int n = g.Guns.Length;
            int trails = _spPlan.Length;
            // The trails' shares at target and mean depths, read for every trail with a gun (the latch reads only those of
            // trails with an Auto gun, as before; the others are for the dashboard, SM-08 v2).
            Array.Clear(_spNeed, 0, trails); Array.Clear(_spCells, 0, trails); Array.Clear(_spAtTarget, 0, trails);
            Array.Clear(_spGuns, 0, trails); Array.Clear(_spRunning, 0, trails);
            Array.Clear(_spAllCells, 0, trails); Array.Clear(_spDepthUm, 0, trails);
            Array.Clear(_spOver, 0, trails); Array.Clear(_spLack, 0, trails); Array.Clear(_spUnder, 0, trails);
            bool anyGun = false;
            for (int i = 0; i < n; i++)
            {
                int t = _gunTrail[i];
                if (t < 0) continue;
                _spGuns[t]++;
                anyGun = true;
                if (g.Guns[i].Override == GunOverride.Auto) _spNeed[t] = true;
            }
            var L = _trailLayout;
            if (anyGun && L != null && _fine != null && _fine.Cells == L.FineCells)
            {
                // BB103: the hour step launched this hour's snow a moment ago, and its job writes these fine cells on the snow
                // crew's threads (a cell that melts out drops to density 0 between DepthUm's check and its divide). Read them
                // once it is done, as grooming and painting do; it keeps its landing tick.
                JoinSnow();
                for (int f = 0; f < L.FineCells; f++)
                {
                    int o = L.Owner[f];
                    if (o < 0 || _spGuns[o] == 0) continue;
                    long depth = _fine.DepthUm(f);
                    _spAllCells[o]++;
                    _spDepthUm[o] += depth;
                    _spCells[o]++;
                    // SM-02 v6: a trail with no target is never at it, so its guns never stop for depth.
                    int target = _spPlan[o].TargetIn;
                    if (target == Domain.Design.TrailSnowmaking.NoTarget) continue;
                    // SM-02 v7: the target depth's water once groomed, and what this cell holds over it or lacks of it.
                    long want = (long)target * 25_400 * Pacing.GroomedDensity / 1000, has = _fine.Swe[f];
                    if (depth >= (long)target * 25_400) { _spAtTarget[o]++; if (has > want) _spOver[o] += has - want; }
                    else { _spUnder[o]++; if (has < want) _spLack[o] += want - has; }
                }
            }
            for (int i = 0; i < n; i++)
            {
                var gun = g.Guns[i];
                int t = _gunTrail[i];
                byte latch = _gunAuto[i];
                AutoWhy why = AutoWhy.None;
                if (gun.Override != GunOverride.Auto) latch = AutoIdle;
                else
                {
                    // On no trail: no target (the share stays 0), so it runs by the weather alone.
                    int share = t >= 0 && _spCells[t] > 0 ? (int)((long)_spAtTarget[t] * 1000 / _spCells[t]) : 0;
                    // SM-02 v7 (task 4.37, review round 1, D7: with only the owner starting pushes, an Auto gun ran every
                    // cold hour until 75 % of the trail's cells stood at target, which piles never reach: several times
                    // the snow needed). The snow already made counts: the piles' water over the target fills the cells
                    // under it, and the share is the cells that would then be at target. A push spreads it.
                    int made = share;
                    if (t >= 0 && _spCells[t] > 0 && _spLack[t] > 0)
                        made = (int)((_spAtTarget[t] + _spUnder[t] * Math.Min(_spOver[t], _spLack[t]) / _spLack[t]) * 1000 / _spCells[t]);
                    latch = NextLatch(latch, asks[i].WetBulbTenthsF + WetBulbJitter(gun), GunCatalog.Spec(gun.Model).StartTenthsF, Math.Max(share, made), Pacing);
                    why = latch == AutoMet ? (share >= Pacing.TargetRestartPermille ? AutoWhy.TargetMet : AutoWhy.TargetMade) : latch == AutoIdle ? AutoWhy.TooWarm : AutoWhy.None;
                }
                _gunAuto[i] = latch;
                _gunAutoWhy[i] = (byte)why;
                if (t >= 0 && latch == AutoRunning) _spRunning[t]++;
            }
            PublishTrailSnowmaking();
        }

        /// <summary>
        /// SM-02 v4's latch for one hour: an idle gun starts at <paramref name="start"/> − AutoStartUnder or colder; a running
        /// one stops above <paramref name="start"/>; either stops at the target share, and a met one waits for the restart share.
        /// </summary>
        internal static byte NextLatch(byte latch, int wetBulbTenthsF, int start, int sharePermille, Pacing p)
        {
            if (latch == AutoMet && sharePermille < p.TargetRestartPermille) latch = AutoIdle;
            if (latch == AutoMet) return AutoMet;
            if (sharePermille >= p.TargetSharePermille) return AutoMet;
            if (latch == AutoRunning) return wetBulbTenthsF > start ? AutoIdle : AutoRunning;
            return wetBulbTenthsF <= start - p.AutoStartUnderTenthsF ? AutoRunning : AutoIdle;
        }

        /// <summary>The worker's asks as of the last solve (tests: the priority each gun asked at).</summary>
        internal GunAsk[] SnowAsksNow => _snowAsks;

        void PublishTrailSnowmaking()
        {
            var L = _trailLayout;
            int trails = _spPlan.Length;
            int count = 0;
            for (int t = 0; t < trails; t++) if (_spGuns[t] > 0) count++;
            var s = new SimTrailSnowmaking(count, FaceMs / HourMs);
            int k = 0;
            for (int t = 0; t < trails; t++)
            {
                if (_spGuns[t] == 0) continue;
                s.TrailIds[k] = L.TrailId[t];
                s.Guns[k] = _spGuns[t];
                s.AutoRunning[k] = _spRunning[t];
                s.Measured[k] = _spNeed[t];
                s.AtTargetPermille[k] = _spCells[t] > 0 ? (int)((long)_spAtTarget[t] * 1000 / _spCells[t]) : 0;
                s.TargetIn[k] = _spPlan[t].TargetIn;
                s.MeanDepthTenthsIn[k] = _spAllCells[t] > 0 ? (int)(_spDepthUm[t] / _spAllCells[t] / 2_540) : -1;
                k++;
            }
            _trailSnowmaking = s.Sorted();   // filled in layout order
        }

        /// <summary>The layout trail a gun belongs to as of the last hour (−1: none; tests).</summary>
        internal int GunTrailOf(ulong gunId)
        {
            int i = Array.BinarySearch(_gunIds, gunId);
            return i >= 0 && i < _gunTrail.Length ? _gunTrail[i] : -1;
        }

        /// <summary>A gun's latch (tests).</summary>
        internal byte GunAutoOf(ulong gunId)
        {
            int i = Array.BinarySearch(_gunIds, gunId);
            return i >= 0 && i < _gunAuto.Length ? _gunAuto[i] : AutoIdle;
        }
    }

    /// <summary>
    /// Task 4.16 commit 3 (SM-02 v5): each gun's trail (0: none), by gun id, as the worker last mapped them. Immutable once
    /// published; a new one only when the guns, the trails or the schedules change.
    /// </summary>
    public sealed class SimGunTrails
    {
        public readonly ulong[] GunIds, TrailIds;

        public SimGunTrails(ulong[] gunIds, ulong[] trailIds)
        {
            GunIds = gunIds ?? Array.Empty<ulong>();
            TrailIds = trailIds ?? Array.Empty<ulong>();
        }

        /// <summary>The gun's trail id, 0 for none or an unknown gun.</summary>
        public ulong TrailOf(ulong gunId)
        {
            int i = Array.BinarySearch(GunIds, gunId);
            return i >= 0 ? TrailIds[i] : 0;
        }

        public static readonly SimGunTrails None = new SimGunTrails(null, null);
    }

    /// <summary>
    /// Task 4.16 commit 3: each built trail with guns, as of the last face hour: its guns, how many of its Auto guns run,
    /// and the share (‰) of its painted cells at its target (when it was measured). Immutable once published; by trail id.
    /// </summary>
    public sealed class SimTrailSnowmaking
    {
        public readonly long FaceHour;
        public readonly ulong[] TrailIds;
        public readonly int[] Guns, AutoRunning, AtTargetPermille;
        /// <summary>Commit 4 (SM-08 v2): the mean snow depth over the trail's painted cells, 0.1 in; −1 when not read.</summary>
        public readonly int[] MeanDepthTenthsIn;
        public readonly byte[] TargetIn;
        public readonly bool[] Measured;

        public SimTrailSnowmaking(int n, long faceHour)
        {
            FaceHour = faceHour;
            TrailIds = new ulong[n]; Guns = new int[n]; AutoRunning = new int[n]; AtTargetPermille = new int[n];
            MeanDepthTenthsIn = new int[n];
            TargetIn = new byte[n]; Measured = new bool[n];
        }

        /// <summary>A copy sorted by trail id (the worker fills it in layout order).</summary>
        internal SimTrailSnowmaking Sorted()
        {
            int n = TrailIds.Length;
            var order = new int[n];
            for (int i = 0; i < n; i++) order[i] = i;
            var ids = (ulong[])TrailIds.Clone();
            Array.Sort(ids, order);
            var s = new SimTrailSnowmaking(n, FaceHour);
            for (int i = 0; i < n; i++)
            {
                int o = order[i];
                s.TrailIds[i] = TrailIds[o]; s.Guns[i] = Guns[o]; s.AutoRunning[i] = AutoRunning[o];
                s.AtTargetPermille[i] = AtTargetPermille[o]; s.TargetIn[i] = TargetIn[o]; s.Measured[i] = Measured[o];
                s.MeanDepthTenthsIn[i] = MeanDepthTenthsIn[o];
            }
            return s;
        }

        /// <summary>The trail's index, or −1.</summary>
        public int IndexOf(ulong trailId)
        {
            int i = Array.BinarySearch(TrailIds, trailId);
            return i >= 0 ? i : -1;
        }
    }
}
