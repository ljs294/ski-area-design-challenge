using System;
using MountainPlanner.Domain.Snow;

namespace MountainPlanner.Simulation
{
    /// <summary>
    /// SN-23 v6, the push (task 4.16 round 3; owner 2026-12-02, finding F6: "A push should flatten snow across a trail as
    /// wide as possible down to a minimum viable depth for snow grooming. It is ok if a push takes many many hours ... If
    /// pushing only gets a single groomer pass at an acceptable depth, then so be it.").
    ///
    /// A push takes the snow standing above the push depth (the groomer's floor or the trail's cover need, whichever is
    /// deeper, and a tenth over it so the first thaw doesn't put it under) and lays it at that depth on the cells under the
    /// floor: first a ribbon one groomer pass wide on the centre line, outward along the trail from the biggest pile, then
    /// the rest of each row centre-out, outward from the pile again, until the snow runs out. Each receiving row takes
    /// from the nearest rows that have snow to give. Cells it doesn't reach are untouched and every µm of water stays.
    ///
    /// One routine gives the estimate (no snow moved) and does the work, so the hours shown are the hours worked. The work
    /// goes by a budget (mL of snow × how far it travels), so a push cut short has done the nearest part; the next slice
    /// reads the snow again and carries on, never undoing a cell (a filled cell is at the push depth: neither over it nor
    /// under the floor). Whole numbers and a fixed order (SI-06); nothing allocated once the layout is in.
    /// </summary>
    /// <summary>How hard a push works (SN-23 v8, owner 2026-12-07): how far along the run it takes the snow.</summary>
    public enum PushLevel : byte
    {
        /// <summary>The whole run: one even strip, or the whole width at one depth.</summary>
        High = 0,
        /// <summary>Three times Light's reach: the piles fill in the stretches beside them.</summary>
        Medium = 1,
        /// <summary>The heavy pass's reach (200 ft): a pile becomes a gentle rise where it stands.</summary>
        Light = 2,
    }

    public sealed partial class SimWorld
    {
        /// <summary>A push lays snow this much over the floor, ‰ (a constant beside the rule, as the angle of repose is).</summary>
        public const int PushDepthPermille = 1100;

        /// <summary>A level's reach along the run, mm; 0 the whole run.</summary>
        public int PushReachMm(PushLevel level) =>
            level == PushLevel.Light ? Pacing.GroomReachMm : level == PushLevel.Medium ? Pacing.GroomReachMm * Pacing.PushMediumReaches : 0;

        /// <summary>The fine cells on each side of a strip that ease its edge off (SN-23 v8).</summary>
        internal int PushFeatherCells => Math.Max(1, Pacing.PushFeatherMm / (_trailLayout.FineMetres * 1000));

        // The layout's rows for the push (PushShapes): every row's first position in _rowCells, trail by trail; each trail's
        // first row; each row's cells centre-out (positions parallel to _rowCells); how many of those make the ribbon.
        int[] _pushRowAt = Array.Empty<int>(), _pushRow0 = Array.Empty<int>(), _pushOut = Array.Empty<int>(), _pushRibbon = Array.Empty<int>();
        // The gun snow beside each row (Owner −1 fine cells within a pass of the trail's edge), row by row, and each row's first.
        int[] _pushApron = Array.Empty<int>(), _pushApron0 = Array.Empty<int>();
        // A run's scratch, a slot a row of the longest trail.
        long[] _pushSurplus = Array.Empty<long>(), _pushNeed = Array.Empty<long>();
        // SN-23 v8: each row's distance from the nearest snow to give (‰ of the reach; -1 past it), the stretch of rows
        // it shares that snow with, and the cells of its strip.
        int[] _pushU = Array.Empty<int>(), _pushCl = Array.Empty<int>(), _pushK = Array.Empty<int>();

        /// <summary>The floor a push fills up to, µm of depth: the groomer's (SN-23 v4) or the trail's cover need (SN-20).</summary>
        long PushFloorUm(int t) => Math.Max((long)Pacing.GroomMinDepthMm * 1000, CoverUm(t));

        /// <summary>A trail's push floor, µm (tests).</summary>
        internal long PushFloorUmOf(int t) => PushFloorUm(t);

        /// <summary>The depth a push lays, µm: a tenth over the floor.</summary>
        long PushDepthUm(int t) => PushFloorUm(t) * PushDepthPermille / 1000;

        /// <summary>A trail's push rows (tests).</summary>
        internal int PushRowsOf(int t) => _pushRow0[t + 1] - _pushRow0[t];

        /// <summary>One push row's cells, centre-out, and how many a strip of that share takes in (tests).</summary>
        internal int[] PushRowOf(int t, int row, int strip, out int stripCells)
        {
            int r = _pushRow0[t] + row, i = _pushRowAt[r], n = _pushRowAt[r + 1] - i;
            var cells = new int[n];
            Array.Copy(_pushOut, i, cells, 0, n);
            stripCells = PushStripCells(r, strip);
            return cells;
        }

        // SN-23 v7: what each share of the width (‰, 0 the ribbon alone) adds to the snow a push must lay; a run's scratch.
        long[] _pushShareNeed = Array.Empty<long>();

        /// <summary>
        /// How many of a row's cells, centre-out, a strip of <paramref name="strip"/> ‰ of its width takes in: that share
        /// of the row rounded up, and never fewer than its ribbon (a groomer pass, SN-20 v5).
        /// </summary>
        int PushStripCells(int row, int strip)
        {
            int n = _pushRowAt[row + 1] - _pushRowAt[row];
            return Math.Max(_pushRibbon[row], Math.Min(n, (n * strip + 999) / 1000));
        }

        /// <summary>The rows' shapes for a new layout (allocates: a layout arrives as a command). After the shape pass.</summary>
        void PushShapes(TrailSnowLayout layout)
        {
            int trails = layout.Trails, total = _trailOrder.Length, s = layout.FineMetres * 1000;
            int rows = 0, longest = 0;
            for (int t = 0; t < trails; t++)
            {
                int n = 0;
                for (int i = _trailStart[t]; i < _trailStart[t + 1]; i = _rowEnd[i]) n++;
                rows += n;
                longest = Math.Max(longest, n);
            }
            _pushRowAt = new int[rows + 1];
            _pushRow0 = new int[trails + 1];
            _pushOut = new int[total];
            _pushRibbon = new int[rows];
            _pushSurplus = new long[longest];
            _pushShareNeed = new long[Pacing.PushReachTopPermille + 1];
            _pushNeed = new long[longest];
            _pushU = new int[longest]; _pushCl = new int[longest]; _pushK = new int[longest];
            int widest = 0;
            for (int i = 0; i < total; i = _rowEnd[i]) widest = Math.Max(widest, _rowEnd[i] - i);
            _pushPlan = new int[layout.FineCells];
            _pushLayer = new long[longest]; _pushNat = new long[longest];
            _pushSort = new long[Math.Max(PushNaturalRows * widest, longest) + 1];
            _pushOrder = new int[longest]; _pushCount = new int[longest + 3];
            var lat = layout.LateralMm;
            var rest = new int[widest];
            int r = 0;
            for (int t = 0; t < trails; t++)
            {
                _pushRow0[t] = r;
                for (int i = _trailStart[t]; i < _trailStart[t + 1]; i = _rowEnd[i], r++)
                {
                    int j = _rowEnd[i];
                    _pushRowAt[r] = i;
                    // Centre-out: by distance from the centre line, then left before right, then by cell (stable bytes).
                    for (int x = i; x < j; x++) _pushOut[x] = _rowCells[x];
                    for (int x = i + 1; x < j; x++)
                    {
                        int v = _pushOut[x], y = x - 1;
                        while (y >= i && Outer(lat, _pushOut[y], v)) { _pushOut[y + 1] = _pushOut[y]; y--; }
                        _pushOut[y + 1] = v;
                    }
                    // The row's unbroken stretch at the centre line goes first (review round 1, P13: on a row another
                    // trail's cells split in two the ribbon was laid in two halves, and the rating wants one unbroken
                    // stretch a pass wide). A row in one piece keeps its order.
                    int whole = RibbonStretch(lat, _pushOut, i, j, PushRowGapCells * s, rest);
                    // The ribbon: the centre-most cells until they span a groomer pass (or the row's own width, SN-20 v5).
                    int lo = int.MaxValue, hi = int.MinValue, m = 0;
                    while (m < whole)
                    {
                        int l = lat[_pushOut[i + m]];
                        lo = Math.Min(lo, l); hi = Math.Max(hi, l);
                        m++;
                        if ((long)hi - lo + s >= _rowPassMm[i]) break;
                    }
                    _pushRibbon[r] = m;
                }
            }
            _pushRow0[trails] = r;
            _pushRowAt[rows] = total;
            PushAprons(layout, rows);
        }

        /// <summary>Cells of a row farther apart across than this many fine cells are not one stretch (another trail's
        /// cells lie between them).</summary>
        const int PushRowGapCells = 4;

        /// <summary>
        /// Puts the unbroken stretch that holds a row's centre-most cell first in <paramref name="cells"/>[i..j) (they are
        /// in centre-out order, and each part keeps that order), and returns how many cells it has. Unbroken: no step
        /// across wider than <paramref name="gapMm"/>.
        /// </summary>
        internal static int RibbonStretch(int[] lat, int[] cells, int i, int j, int gapMm, int[] rest)
        {
            if (j <= i) return 0;
            int lo = lat[cells[i]], hi = lo, kept = i + 1, left = 0;
            for (int x = i + 1; x < j; x++)
            {
                int v = cells[x], l = lat[v];
                // Centre-out, each side's cells come nearest first, so a cell past a gap ends its side.
                if (l >= lo - gapMm && l <= hi + gapMm) { lo = Math.Min(lo, l); hi = Math.Max(hi, l); cells[kept++] = v; }
                else rest[left++] = v;
            }
            for (int x = 0; x < left; x++) cells[kept + x] = rest[x];
            return kept - i;
        }

        static bool Outer(int[] lat, int a, int b)
        {
            int da = Math.Abs(lat[a]), db = Math.Abs(lat[b]);
            if (da != db) return da > db;
            if (lat[a] != lat[b]) return lat[a] > lat[b];
            return a > b;
        }

        /// <summary>
        /// The fine cells no trail owns within a groomer pass of a trail's edge, each given to the row of the trail cell it
        /// was reached from (trail by trail, row by row: the first to reach a cell has it). A push collects what stands
        /// over the push depth there: a gun's snow that landed just past the painted edge.
        /// </summary>
        void PushAprons(TrailSnowLayout layout, int rows)
        {
            int n = layout.FineCells, p = layout.PerSide, bc = layout.BlockCells, w = layout.GridWidth, h = layout.GridHeight;
            int steps = (Pacing.GroomPassMm + layout.FineMetres * 1000 - 1) / (layout.FineMetres * 1000);
            var rowOf = new int[n];
            for (int f = 0; f < n; f++) rowOf[f] = -1;
            var queue = new System.Collections.Generic.List<int>();
            var depth = new byte[n];
            for (int r = 0; r < rows; r++)
                for (int x = _pushRowAt[r]; x < _pushRowAt[r + 1]; x++)
                {
                    int f = _rowCells[x];
                    Reach(layout, f, r, 1, rowOf, depth, queue, p, bc, w, h);
                }
            for (int q = 0; q < queue.Count; q++)
            {
                int f = queue[q];
                if (depth[f] < steps) Reach(layout, f, rowOf[f], depth[f] + 1, rowOf, depth, queue, p, bc, w, h);
            }
            // Counted, then placed: row by row, in the order reached.
            _pushApron0 = new int[rows + 1];
            foreach (int f in queue) _pushApron0[rowOf[f] + 1]++;
            for (int r = 0; r < rows; r++) _pushApron0[r + 1] += _pushApron0[r];
            _pushApron = new int[queue.Count];
            var at = new int[rows];
            foreach (int f in queue) { int r = rowOf[f]; _pushApron[_pushApron0[r] + at[r]++] = f; }
        }

        static void Reach(TrailSnowLayout layout, int f, int row, int d, int[] rowOf, byte[] depth, System.Collections.Generic.List<int> queue,
                          int p, int bc, int w, int h)
        {
            int b = f / bc, k = f - b * bc, fi = k % p, fj = k / p, cell = layout.BlockCell[b], ci = cell % w, cj = cell / w;
            for (int dir = 0; dir < 4; dir++)
            {
                int nb = FineNeighbour(layout, w, h, ci, cj, fi, fj, dir);
                if (nb < 0 || layout.Owner[nb] >= 0 || rowOf[nb] >= 0) continue;
                rowOf[nb] = row;
                depth[nb] = (byte)d;
                queue.Add(nb);
            }
        }

        /// <summary>The water (µm) a cell keeps when a push takes what stands over a depth: that depth at its own
        /// density, or at the groomed density if it is lighter (the push packs what it works).</summary>
        long PushKeep(int f, long depthUm)
        {
            long rho = Math.Max(_fine.Density[f], (long)Pacing.GroomedDensity * FineSnow.DensityOne);
            return depthUm * rho / (1000L * FineSnow.DensityOne);
        }

        /// <summary>The depth (µm) <paramref name="water"/> µm of water stands at on a cell once packed: at its own density,
        /// or at the groomed density if it is lighter.</summary>
        long PushPacked(int f, long water)
        {
            long rho = Math.Max(_fine.Density[f], (long)Pacing.GroomedDensity * FineSnow.DensityOne);
            return water * 1000L * FineSnow.DensityOne / rho;
        }

        // ================= SN-23 v9 (task 4.37, review round 1): the push is a job fixed when it is chosen =================
        //
        // Owner, 2026-12-07: "The push should be set from the start. Any snow that falls or snow that is made after the push
        // in that area should be added on top of the original pushes finished product." And: High "keeps the natural trend
        // (evens only what guns and piles added)".
        //
        // PushPlan reads the snow once and writes the job: for every fine cell of the trail (and the gun snow beside it) the
        // water it gives (−) or gets (+). PushWork does the job to a budget, hour by hour, from those figures alone, so the
        // same push worked in one go or in slices ends the same, snow that arrives later is never moved, and the hours told
        // are the hours of exactly that job. A push in hand keeps its figures in the cells' three machine bytes (saved with
        // the trail snow) and its piles' cells marked (FineSnow.PushPile).

        /// <summary>The run's own snow level at a spot is read this far each way along the run, in heavy-pass reaches.</summary>
        public const int PushNaturalReaches = 2;
        /// <summary>The run's own snow level is read once for this many rows.</summary>
        const int PushNaturalRows = 8;
        /// <summary>The most water a cell's figure holds, µm (three bytes, signed).</summary>
        const int PushPlanMax = 0x7FFFFF;

        // The job in hand: µm of water each fine cell still gets (+) or gives (−). One trail's at a time.
        int[] _pushPlan = Array.Empty<int>();
        // A run's scratch: a slot a row of the longest trail (the layer's targets; each row's own snow level, µm), the rows
        // in the order they are worked and the counts that order is made with, and the cells a level is read from.
        long[] _pushLayer = Array.Empty<long>(), _pushNat = Array.Empty<long>(), _pushSort = Array.Empty<long>();
        int[] _pushOrder = Array.Empty<int>(), _pushCount = Array.Empty<int>();

        // The run's own level is already read for the trail in hand (the three levels' estimates share it).
        bool _pushNatHeld;

        /// <summary>Whether the last <see cref="PushWork"/> stopped at its budget with work still to do.</summary>
        internal bool PushLeft { get; private set; }
        /// <summary>After <see cref="PushPlan"/>: whether the job leaves a line a groomer pass wide at the floor the whole
        /// length (the run can open on it, SN-20 v5), and the share of the run's rows whose line is at the floor, ‰.</summary>
        internal bool PushLeavesLine { get; private set; }
        internal int PushLeavesLinePermille { get; private set; }

        /// <summary>The value that would stand at <paramref name="k"/> were the first <paramref name="n"/> of
        /// <paramref name="a"/> sorted (they are reordered): a selection, not a sort (review round 1, P12: the sorts were
        /// most of an estimate's time). The same value whatever the order, so the same bytes.</summary>
        static long Nth(long[] a, int n, int k)
        {
            int lo = 0, hi = n - 1;
            while (lo < hi)
            {
                long pivot = a[lo + (hi - lo) / 2];
                int i = lo, j = hi;
                while (i <= j)
                {
                    while (a[i] < pivot) i++;
                    while (a[j] > pivot) j--;
                    if (i <= j) { long x = a[i]; a[i] = a[j]; a[j] = x; i++; j--; }
                }
                if (k <= j) hi = j; else if (k >= i) lo = i; else break;
            }
            return a[k];
        }

        /// <summary>Each row's own snow level for trail <paramref name="t"/> (µm of packed depth): the lower quartile of the
        /// depths of the run's own cells about it, across the run and then along it. A pile (snow the guns put there)
        /// stands over it, even where the guns have covered three quarters of the width or of the stretch, and the run's
        /// natural trend, more snow higher up, is the level itself. Gun snow no groomer or push has worked is never the
        /// run's own (review round 2, R2-P3: a long unbroken bank was read as the level, so only its ends gave): its
        /// cells are left out, a station of nothing else takes the level of the nearest that has one, and a run of
        /// nothing else has none (0).</summary>
        void PushNatural(int t)
        {
            var fine = _fine;
            int r0 = _pushRow0[t], rows = _pushRow0[t + 1] - r0, s = _trailLayout.FineMetres * 1000;
            int step = PushNaturalRows, stations = (rows + step - 1) / step;
            // Each station's level across its rows.
            for (int st = 0; st < stations; st++)
            {
                int a = _pushRowAt[r0 + st * step], z = _pushRowAt[r0 + Math.Min(rows, st * step + step)], n = 0;
                for (int x = a; x < z; x++)
                {
                    int f = _rowCells[x];
                    if (fine.Swe[f] > 0 && fine.Type[f] == (byte)SnowType.MM && (fine.Flags[f] & (FineSnow.Packed | FineSnow.Pushed)) == 0) continue;
                    _pushSort[n++] = PushPacked(f, fine.Swe[f]);
                }
                _pushLayer[st] = n > 0 ? Nth(_pushSort, n, n / 4) : -1;
            }
            // Along the run: the lower quartile of the stations within the reach each way.
            int reach = Math.Max(1, PushNaturalReaches * Pacing.GroomReachMm / (s * step));
            for (int st = 0; st < stations; st++)
            {
                int lo = Math.Max(0, st - reach), hi = Math.Min(stations - 1, st + reach), n = 0;
                for (int q = lo; q <= hi; q++) if (_pushLayer[q] >= 0) _pushSort[n++] = _pushLayer[q];
                long level = 0;
                if (n > 0) level = Nth(_pushSort, n, n / 4);
                else
                    for (int d = reach + 1; d < stations; d++)
                    {
                        if (st - d >= 0 && _pushLayer[st - d] >= 0) { level = _pushLayer[st - d]; break; }
                        if (st + d < stations && _pushLayer[st + d] >= 0) { level = _pushLayer[st + d]; break; }
                    }
                for (int r = st * step; r < rows && r < st * step + step; r++) _pushNat[r] = level;
            }
        }

        /// <summary>
        /// One push over trail <paramref name="t"/> (tests and the estimate): with <paramref name="apply"/> false the job is
        /// read from the snow as it lies and <paramref name="costMl"/> is its whole work (mL of snow × (100 ft + its haul) ÷
        /// 100 ft: the rate a groomer's yd³ an hour holds for), nothing moved. With <paramref name="apply"/> the trail's job
        /// in hand (or a new one, read now) is worked to <paramref name="budgetMl"/>. <paramref name="ribbon"/>: the job
        /// would lay a new ribbon the whole length. <paramref name="uncured"/>: snow it takes is still curing.
        /// <paramref name="reachMm"/>: how far along the run the snow goes (SN-23 v8), 0 the whole run. Returns whether any
        /// snow moved (or would).
        /// </summary>
        internal bool PushRun(int t, int maxGrade, long budgetMl, bool apply, out long costMl, out bool ribbon, out bool uncured, int reachMm = 0) =>
            PushRun(t, maxGrade, budgetMl, apply, out costMl, out ribbon, out uncured, out _, reachMm);

        /// <summary>As above, and <paramref name="stripPermille"/>: the share of each row's width the push fills at the
        /// biggest pile (SN-23 v7): 1000 the whole width, 0 the ribbon alone.</summary>
        internal bool PushRun(int t, int maxGrade, long budgetMl, bool apply, out long costMl, out bool ribbon, out bool uncured, out int stripPermille, int reachMm = 0)
        {
            costMl = 0; ribbon = false; uncured = false; stripPermille = 1000;
            if (_fine == null || t < 0 || t >= _trailLayout.Trails || _pushRow0.Length <= t + 1) return false;
            if (!apply)
            {
                bool any = PushPlan(t, maxGrade, reachMm, out ribbon, out uncured, out stripPermille);
                if (any) PushWork(t, maxGrade, long.MaxValue, false, out costMl);
                return any;
            }
            if (!PushLoad(t))
            {
                if (!PushPlan(t, maxGrade, reachMm, out ribbon, out uncured, out stripPermille)) return false;
                PushStore(t, true);
            }
            bool moved = PushWork(t, maxGrade, budgetMl, true, out costMl);
            if (PushLeft) PushStore(t, false); else PushClear(t);
            return moved;
        }

        /// <summary>
        /// Reads trail <paramref name="t"/>'s push from the snow as it lies into the job in hand (nothing moved, nothing
        /// kept: <see cref="PushStore"/> keeps it). Returns whether there is anything to move.
        ///
        /// What gives: a pile, the snow standing more than <see cref="Pacing.PushPileRiseMm"/> over the run's own level at its row
        /// (<see cref="PushNatural"/>) and over the push depth, down to that level or the push depth, whichever is higher.
        /// The run's own snow never gives (owner 2026-12-07: the natural trend stays).
        ///
        /// SN-23 v7, the strip (owner 2026-12-06): the cells under the floor are filled to the push depth, first a ribbon a
        /// groomer pass wide the whole length, then each row across a share of its own width, centred, the largest the
        /// stretch's snow reaches. SN-23 v8, the reach (owner 2026-12-07): with a reach a row takes snow only from rows
        /// within twice the reach and its strip narrows with its distance from the nearest pile; the strip's edge eases off
        /// across the run (<see cref="Pacing.PushFeatherMm"/>).
        ///
        /// SN-23 v9, the last pass: what is then left of the piles is spread as an even layer on top of the snow that is
        /// there, on the cells the push laid and the cells at the floor or over: over the whole run with no reach; with a
        /// reach, each row's snow over the reach about it and then over half of it (so a pile's shoulders are rounded: "a
        /// gentle rise", owner 2026-12-07). Every row's snow stays within its own reach, and every µm of water stays.
        /// </summary>
        internal bool PushPlan(int t, int maxGrade, int reachMm, out bool ribbon, out bool uncured, out int stripPermille)
        {
            ribbon = false; uncured = false; stripPermille = 1000;
            PushLeavesLine = false; PushLeavesLinePermille = 0;
            var L = _trailLayout;
            var fine = _fine;
            if (fine == null || t < 0 || t >= L.Trails || _pushRow0.Length <= t + 1) return false;
            int r0 = _pushRow0[t], rows = _pushRow0[t + 1] - r0;
            if (rows <= 0) return false;
            var plan = _pushPlan;
            for (int x = _pushRowAt[r0]; x < _pushRowAt[r0 + rows]; x++) plan[_rowCells[x]] = 0;
            for (int x = _pushApron0[r0]; x < _pushApron0[r0 + rows]; x++) plan[_pushApron[x]] = 0;
            int bc = fine.BlockCells, s = L.FineMetres * 1000, rings = PushFeatherCells;
            long floorUm = PushFloorUm(t), layUm = PushDepthUm(t), riseUm = Pacing.PushPileRiseMm * 1000L;
            long cellM2 = (long)L.FineMetres * L.FineMetres;
            long refMm = Pacing.GroomReachMm / 2;
            bool whole = reachMm <= 0;
            int reachRows = whole ? rows : Math.Max(1, reachMm / s), haulRows = whole ? rows : 2 * reachRows;
            // SN-23 v8: under a reach the strip is the whole width out to half the reach and narrows to a groomer pass at
            // its end, so the share falls twice as fast as the distance grows (it was still half the width at the reach's
            // end: review round 1, P7).
            int top = 1000, slope = whole ? 1 : 2, pileRows = Math.Max(1, Pacing.GroomReachMm / s);
            if (!_pushNatHeld) PushNatural(t);
            var nat = _pushNat;
            bool Steep(int f) => maxGrade > 0 && GradeAt(L.BlockCell[f / bc]) > maxGrade;
            bool worked = (t >= _gPushLevel.Length || _gPushLevel[t] == 0) && !PushHeld(t);   // no push in hand: what one worked is no pile
            // A cell's water and depth as the job so far leaves them (a cell laid on is packed in with what lay there).
            long Water(int f) => (long)fine.Swe[f] + plan[f];
            long Depth(int f) => plan[f] > 0 ? PushPacked(f, Water(f)) : fine.DepthUm(f);
            // A pile's cell (read from the snow as it lies, so it gives all it has over its level), and what it has left to give.
            long Surplus(int f, int r)
            {
                // Snow a push has worked is no pile once that push is over (Bug Bash 2, BB55: the gentle rise a Light push
                // leaves offered a second push; the nightly groom evens it, SN-23 v9). Gun snow landing on it clears the
                // mark. A push in hand changing level reads its own worked snow as it lies.
                if (Steep(f) || worked && (fine.Flags[f] & FineSnow.Pushed) != 0 || PushPacked(f, fine.Swe[f]) <= Math.Max(layUm, nat[r] + riseUm)) return 0;
                return Math.Max(0, Water(f) - PushKeep(f, Math.Max(layUm, nat[r])));
            }
            // What a cell under the floor lacks of a share of the push depth (at its own density if it is denser than groomed
            // snow: review round 1, P9).
            long Short(int f, long num, long den)
            {
                if (Steep(f)) return 0;
                long want = PushKeep(f, layUm) * num / den, have = Water(f);
                return have >= want || Depth(f) >= floorUm ? 0 : want - have;
            }

            // What every row has to give (its own cells and the gun snow beside it), and the biggest pile.
            long give = 0;
            int anchor = 0;
            for (int r = 0; r < rows; r++)
            {
                long sum = 0;
                for (int x = _pushRowAt[r0 + r]; x < _pushRowAt[r0 + r + 1]; x++)
                {
                    long v = Surplus(_rowCells[x], r);
                    if (v > 0 && fine.Age[_rowCells[x]] < Pacing.GroomCureHours) uncured = true;
                    sum += v;
                }
                for (int x = _pushApron0[r0 + r]; x < _pushApron0[r0 + r + 1]; x++)
                {
                    long v = Surplus(_pushApron[x], r);
                    if (v > 0 && fine.Age[_pushApron[x]] < Pacing.GroomCureHours) uncured = true;
                    sum += v;
                }
                _pushSurplus[r] = sum;
                give += sum;
                if (sum > _pushSurplus[anchor]) anchor = r;
            }
            if (give <= 0)
            {
                // Nothing to give: the line and its share are the snow's as it lies.
                PushReadLine(t, r0, rows, maxGrade, floorUm, CoverUm(t));
                return false;
            }
            // SN-23 v8: every row's distance from the nearest pile row, as a share of the reach (‰), and the stretch it
            // belongs to: rows no farther than the reach from that snow, an unbroken run of them one stretch.
            if (whole) for (int r = 0; r < rows; r++) { _pushU[r] = 0; _pushCl[r] = 0; }
            else
            {
                int last = -1;
                for (int r = 0; r < rows; r++) { if (_pushSurplus[r] > 0) last = r; _pushU[r] = last < 0 ? int.MaxValue : r - last; }
                last = -1;
                for (int r = rows - 1; r >= 0; r--) { if (_pushSurplus[r] > 0) last = r; if (last >= 0) _pushU[r] = Math.Min(_pushU[r], last - r); }
                int cl = -1;
                bool inside = false;
                for (int r = 0; r < rows; r++)
                {
                    int d = _pushU[r];
                    if (d > reachRows) { _pushU[r] = -1; _pushCl[r] = -1; inside = false; continue; }
                    if (!inside) { cl++; inside = true; }
                    _pushU[r] = (int)((long)d * 1000 / reachRows);
                    _pushCl[r] = cl;
                }
            }
            // The strip: a cell's place centre-out says the smallest share that takes it in (and, a little sooner, the
            // shares whose eased edge reaches it), so one pass over a stretch's cells sums what every figure from the
            // ribbon alone (0) up would need.
            long ribbonAll = 0, ribbonMet = 0;
            for (int a = 0; a < rows;)
            {
                if (_pushCl[a] < 0)
                {
                    // Past every reach: nothing is laid here, and a thin ribbon here is a line the push does not finish.
                    int i = _pushRowAt[r0 + a], m = _pushRibbon[r0 + a];
                    for (int c = 0; c < m; c++) ribbonAll += Short(_pushOut[i + c], 1, 1);
                    _pushK[a] = 0;
                    a++;
                    continue;
                }
                int b = a;
                long pool = 0;
                while (b < rows && _pushCl[b] == _pushCl[a]) pool += _pushSurplus[b++];
                Array.Clear(_pushShareNeed, 0, top + 1);
                for (int r = a; r < b; r++)
                {
                    int i = _pushRowAt[r0 + r], n = _pushRowAt[r0 + r + 1] - i, m = _pushRibbon[r0 + r], u = _pushU[r];
                    for (int c = 0; c < n; c++)
                    {
                        int f = _pushOut[i + c];
                        if (Steep(f) || fine.DepthUm(f) >= floorUm) continue;
                        long have = fine.Swe[f], full = PushKeep(f, layUm);
                        // The eased edge: a strip of k cells lays the next pairs of cells out at steps down from the push depth.
                        for (int ring = rings; ring >= 1; ring--)
                        {
                            long want = full * (rings + 1 - ring) / (rings + 1);
                            if (want <= have) continue;
                            int k = c - 2 * ring + 1, at = u + (k <= m ? 0 : ((k - 1) * 1000 / n + slope) / slope);
                            if (at <= top) _pushShareNeed[at] += want - have;
                            have = want;
                        }
                        if (full > have)
                        {
                            int at = u + (c < m ? 0 : (c * 1000 / n + slope) / slope);
                            if (at <= top) _pushShareNeed[at] += full - have;
                        }
                    }
                }
                int fig = 0;
                long upTo = _pushShareNeed[0];
                while (fig < top && upTo + _pushShareNeed[fig + 1] <= pool) upTo += _pushShareNeed[++fig];
                long ribbonHere = 0;
                for (int r = a; r < b; r++)
                {
                    int i = _pushRowAt[r0 + r], m = _pushRibbon[r0 + r], u = _pushU[r];
                    long need = 0;
                    for (int c = 0; c < m; c++) need += Short(_pushOut[i + c], 1, 1);
                    ribbonAll += need;
                    if (u <= fig) { ribbonHere += need; _pushK[r] = PushStripCells(r0 + r, Math.Min(1000, (fig - u) * slope)); }
                    else _pushK[r] = 0;
                }
                if (ribbonHere <= pool) ribbonMet += ribbonHere;
                if (anchor >= a && anchor < b) stripPermille = Math.Min(1000, fig * slope);
                a = b;
            }
            ribbon = ribbonAll > 0 && ribbonMet == ribbonAll;

            // The laying: the ribbon first, the whole length (it opens the trail, SN-20 v5), then the rest of the strip and
            // its edge.
            for (int phase = 0; phase < 2; phase++)
            {
                long want = 0;
                for (int r = 0; r < rows; r++)
                {
                    long sum = 0;
                    int i = _pushRowAt[r0 + r], n = _pushRowAt[r0 + r + 1] - i, m = _pushRibbon[r0 + r], k = _pushK[r];
                    if (k > 0 && phase == 0) for (int x = i; x < i + m; x++) sum += Short(_pushOut[x], 1, 1);
                    else if (k > 0)
                    {
                        for (int x = i + m; x < i + k; x++) sum += Short(_pushOut[x], 1, 1);
                        for (int c = k; c < n && c < k + 2 * rings; c++) sum += Short(_pushOut[i + c], rings - (c - k) / 2, rings + 1);
                    }
                    _pushNeed[r] = sum;
                    want += sum;
                }
                // Receiving rows outward from the biggest pile (the lower row first at the same distance), each from its
                // nearest pile (of its own stretch, and under a reach no farther than twice it): the unbroken run of giving
                // rows about the nearest one, every row of it giving its share.
                for (int d = 0; d < rows && give > 0 && want > 0; d++)
                    for (int side = 0; side < (d == 0 ? 1 : 2) && give > 0; side++)
                    {
                        int rr = side == 0 ? anchor - d : anchor + d;
                        if (rr < 0 || rr >= rows) continue;
                        int lo = Math.Max(0, rr - haulRows), hi = Math.Min(rows - 1, rr + haulRows), cl = _pushCl[rr];
                        for (int e = 0; e <= haulRows && e < rows && _pushNeed[rr] > 0 && give > 0; e++)
                            for (int es = 0; es < (e == 0 ? 1 : 2) && _pushNeed[rr] > 0; es++)
                            {
                                int dr = es == 0 ? rr - e : rr + e;
                                if (dr < 0 || dr >= rows || _pushSurplus[dr] <= 0 || _pushCl[dr] != cl) continue;
                                // (No more of a long pile than the heavy pass's reach from its near end: a groomer works a
                                // long bank from the end it is at.)
                                int g0 = dr, g1 = dr, most = dr;
                                while (g0 > lo && g0 > dr - pileRows && _pushSurplus[g0 - 1] > 0 && _pushCl[g0 - 1] == cl) g0--;
                                while (g1 < hi && g1 < dr + pileRows && _pushSurplus[g1 + 1] > 0 && _pushCl[g1 + 1] == cl) g1++;
                                long pile = 0;
                                for (int j = g0; j <= g1; j++)
                                {
                                    pile += _pushSurplus[j];
                                    if (_pushSurplus[j] > _pushSurplus[most]) most = j;
                                }
                                long amount = Math.Min(pile, _pushNeed[rr]);
                                long left = amount;
                                for (int j = g0; j <= g1 && left > 0; j++)
                                {
                                    long part = amount == pile ? _pushSurplus[j] : Math.Min(left, amount * _pushSurplus[j] / pile);
                                    if (part <= 0) continue;
                                    PlanMove(r0, j, rr, phase, _pushK[rr], rings, part, _pushSurplus[j], layUm, floorUm, riseUm, maxGrade);
                                    _pushSurplus[j] -= part; left -= part;
                                }
                                // The rounding's remainder, from the pile's biggest row and then along it: each row of the
                                // group once, so the loop ends (the group still holds at least what is left). (It went back to
                                // the group's first row after the biggest and never past it: an endless loop when those rows
                                // could not cover the remainder, review round 1's P1.)
                                for (int n = 0; n <= g1 - g0 + 1 && left > 0; n++)
                                {
                                    int j = n == 0 ? most : g0 + n - 1;
                                    if (n > 0 && j == most) continue;
                                    long part = Math.Min(left, _pushSurplus[j]);
                                    if (part <= 0) continue;
                                    PlanMove(r0, j, rr, phase, _pushK[rr], rings, part, _pushSurplus[j], layUm, floorUm, riseUm, maxGrade);
                                    _pushSurplus[j] -= part; left -= part;
                                }
                                amount -= left;
                                _pushNeed[rr] -= amount; give -= amount; want -= amount;
                            }
                    }
            }

            // SN-23 v9, the last pass: what is left of the piles, an even layer on the cells the push laid and the cells at
            // the floor or over. Each row's snow goes to the cells of the rows within half the reach of it (the whole run
            // with no reach), the same on every cell, and with a reach once more over half that far.
            long leftAll = 0, cellsAll = 0;
            for (int r = 0; r < rows; r++)
            {
                int i = _pushRowAt[r0 + r], n = _pushRowAt[r0 + r + 1] - i, k = _pushK[r], e = 0;
                for (int c = 0; c < n; c++)
                {
                    int f = _pushOut[i + c];
                    if (!Steep(f) && (c < k || Depth(f) >= floorUm)) e++;
                }
                _pushU[r] = e;   // (the distances are done with: the row's cells the last pass works)
                _pushLayer[r] = 0;
                leftAll += _pushSurplus[r];
                cellsAll += e;
            }
            if (leftAll > 0 && cellsAll > 0)
            {
                if (whole) PushSpread(_pushSurplus, _pushLayer, rows, rows);
                else
                {
                    int half = Math.Max(1, reachRows / 2);
                    PushSpread(_pushSurplus, _pushNeed, rows, half);
                    PushSpread(_pushNeed, _pushLayer, rows, Math.Max(1, half / 2));
                }
                // (_pushSurplus now holds what each row keeps: snow with no cell to go to within its reach.)
                for (int r = 0; r < rows; r++)
                {
                    int i = _pushRowAt[r0 + r], n = _pushRowAt[r0 + r + 1] - i, k = _pushK[r], e = _pushU[r];
                    long keep = _pushSurplus[r];
                    // What the row keeps stays on its own cells first, then beside the run.
                    long each = e > 0 ? _pushLayer[r] / e : 0, odd = e > 0 ? _pushLayer[r] % e : 0;
                    for (int c = 0; c < n; c++)
                    {
                        int f = _pushOut[i + c];
                        long has = Surplus(f, r), stays = Math.Min(keep, has);
                        keep -= stays;
                        long delta = stays - has;
                        if (!Steep(f) && (c < k || Depth(f) >= floorUm)) { delta += each + (odd > 0 ? 1 : 0); if (odd > 0) odd--; }
                        plan[f] = (int)Math.Max(-PushPlanMax, Math.Min(PushPlanMax, plan[f] + delta));
                    }
                    for (int x = _pushApron0[r0 + r]; x < _pushApron0[r0 + r + 1]; x++)
                    {
                        int f = _pushApron[x];
                        long has = Surplus(f, r), stays = Math.Min(keep, has);
                        keep -= stays;
                        plan[f] = (int)Math.Max(-PushPlanMax, Math.Min(PushPlanMax, plan[f] + stays - has));
                    }
                }
            }
            bool any = false;
            for (int x = _pushRowAt[r0]; x < _pushRowAt[r0 + rows] && !any; x++) any = plan[_rowCells[x]] != 0;
            for (int x = _pushApron0[r0]; x < _pushApron0[r0 + rows] && !any; x++) any = plan[_pushApron[x]] != 0;
            PushReadLine(t, r0, rows, maxGrade, floorUm, CoverUm(t));
            return any;
        }

        /// <summary>Spreads each row's water in <paramref name="from"/> over the worked cells (<c>_pushU</c>) of the rows
        /// within <paramref name="half"/> rows of it, the same on every cell, into <paramref name="to"/> (a row's total).
        /// A row with no worked cell in its reach keeps its water in <paramref name="from"/>; the rest of it is zeroed.
        /// Every µm stays (it took the trail's averages, which do not add up where the worked width changes, and made up the
        /// difference from every cell of the trail: review round 1, P8).</summary>
        void PushSpread(long[] from, long[] to, int rows, int half)
        {
            for (int r = 0; r < rows; r++) to[r] = 0;
            if (half >= rows)
            {
                long all = 0, cells = 0;
                for (int r = 0; r < rows; r++) { all += from[r]; cells += _pushU[r]; }
                if (cells == 0) return;
                for (int r = 0; r < rows; r++) from[r] = 0;
                long each = all / cells, odd = all % cells;
                for (int r = 0; r < rows; r++)
                {
                    long extra = Math.Min(odd, _pushU[r]);
                    to[r] = each * _pushU[r] + extra;
                    odd -= extra;
                }
                return;
            }
            // The worked cells in each row's reach, by a running sum.
            long sum = 0;
            for (int r = 0, lo = 0, hi = 0; r < rows; r++)
            {
                while (hi < rows && hi <= r + half) sum += _pushU[hi++];
                while (lo < r - half) sum -= _pushU[lo++];
                long water = from[r];
                if (water <= 0 || sum <= 0) continue;
                from[r] = 0;
                long each = water / sum, odd = water % sum;
                for (int q = lo; q < hi; q++)
                {
                    long extra = Math.Min(odd, _pushU[q]);
                    to[q] += each * _pushU[q] + extra;
                    odd -= extra;
                }
            }
        }

        /// <summary>The line down trail rows <paramref name="r0"/> on, as the job in hand leaves it: whether every row's
        /// groomer pass on the centre line is at the floor (steep cells apart), and the share of rows where it is.</summary>
        void PushReadLine(int t, int r0, int rows, int maxGrade, long floorUm, long coverUm)
        {
            var L = _trailLayout;
            var fine = _fine;
            var plan = _pushPlan;
            int bc = fine.BlockCells, met = 0, worse = 0;
            for (int r = 0; r < rows; r++)
            {
                int i = _pushRowAt[r0 + r], m = _pushRibbon[r0 + r];
                bool ok = true, was = true;
                for (int c = 0; c < m && (ok || was); c++)
                {
                    int f = _pushOut[i + c];
                    if (maxGrade > 0 && GradeAt(L.BlockCell[f / bc]) > maxGrade) continue;
                    // A cell is judged as the push's finish leaves it (PushFinish: packed part of the way, and never to
                    // under the floor when it stood at it), against the depth the game calls covered (SN-36). It was
                    // judged fully packed against the floor, which refused every push on a run under 4 ft of powder
                    // (found in the game, task 4.37).
                    long depth = fine.DepthUm(f);
                    if (depth < coverUm) was = false;
                    if (plan[f] > 0)
                    {
                        long water = (long)fine.Swe[f] + plan[f], want = (long)Pacing.GroomedDensity * FineSnow.DensityOne;
                        long rho = fine.Swe[f] > 0 ? fine.Density[f] : want;
                        long loose = water * 1000L * FineSnow.DensityOne / Math.Max(1, rho);
                        if (loose >= floorUm) depth = floorUm;
                        else
                        {
                            long packed = rho < want ? rho + (want - rho) * Pacing.GroomPack / 1000 : rho;
                            depth = water * 1000L * FineSnow.DensityOne / Math.Max(1, packed);
                        }
                    }
                    if (depth < coverUm) ok = false;
                }
                if (ok) met++;
                else if (was) worse++;
            }
            // Too thin (owner 2026-12-07): the push must leave a line down the whole run. A run the game already calls
            // skiable top to bottom (SN-20: its own line, wherever across the width it runs) is not refused for a thin
            // spot on its centre line that the push never touches, as long as the push makes no row worse (found in the
            // game, task 4.37: a 13 in spot at the foot of a run under 24 to 57 in refused a Light push 600 m above it).
            var label = TrailLabelOf(t);
            PushLeavesLine = met == rows || (worse == 0 && (label == TrailSnowLabel.Covered || label == TrailSnowLabel.Marginal) && _trailWalkMm[t] == 0);
            PushLeavesLinePermille = rows > 0 ? met * 1000 / rows : 0;
        }

        /// <summary>The job's figures: <paramref name="amount"/> µm of water (summed over cells) from a row's pile and the
        /// gun snow beside it to another row's ribbon (phase 0) or the rest of its strip (phase 1), centre-out.</summary>
        void PlanMove(int r0, int from, int to, int phase, int k, int rings, long amount, long has, long layUm, long floorUm, long riseUm, int maxGrade)
        {
            var L = _trailLayout;
            var fine = _fine;
            var plan = _pushPlan;
            var nat = _pushNat;
            int bc = fine.BlockCells;
            bool Steep(int f) => maxGrade > 0 && GradeAt(L.BlockCell[f / bc]) > maxGrade;
            long Surplus(int f)
            {
                if (Steep(f) || PushPacked(f, fine.Swe[f]) <= Math.Max(layUm, nat[from] + riseUm)) return 0;
                return Math.Max(0, (long)fine.Swe[f] + plan[f] - PushKeep(f, Math.Max(layUm, nat[from])));
            }
            long left = amount;
            int a0 = _pushApron0[r0 + from], a1 = _pushApron0[r0 + from + 1], c0 = _pushRowAt[r0 + from], c1 = _pushRowAt[r0 + from + 1];
            // SN-23 v8: every cell gives its share of what the row gives (<paramref name="has"/>: what the row had), so a
            // pile comes down evenly across the run too.
            if (has > amount)
            {
                for (int x = a0; x < a1 && left > 0; x++)
                {
                    long take = Math.Min(left, Surplus(_pushApron[x]) * amount / has);
                    if (take <= 0) continue;
                    plan[_pushApron[x]] -= (int)take; left -= take;
                }
                for (int x = c0; x < c1 && left > 0; x++)
                {
                    long take = Math.Min(left, Surplus(_rowCells[x]) * amount / has);
                    if (take <= 0) continue;
                    plan[_rowCells[x]] -= (int)take; left -= take;
                }
            }
            // The rest (all of it when the row gives all it has): the gun snow past the edge first (it is no use where it
            // lies), then the row, left to right.
            for (int x = a0; x < a1 && left > 0; x++)
            {
                long take = Math.Min(left, Surplus(_pushApron[x]));
                if (take <= 0) continue;
                plan[_pushApron[x]] -= (int)take; left -= take;
            }
            for (int x = c0; x < c1 && left > 0; x++)
            {
                long take = Math.Min(left, Surplus(_rowCells[x]));
                if (take <= 0) continue;
                plan[_rowCells[x]] -= (int)take; left -= take;
            }
            long put = amount - left;   // what the row really gave (all of it, the sums being the cells')
            int i = _pushRowAt[r0 + to], n = _pushRowAt[r0 + to + 1] - i, m = _pushRibbon[r0 + to];
            // Phase 0 the ribbon; phase 1 the rest of the strip, then its eased edge (SN-23 v8: steps down from the push depth).
            int upTo = phase == 0 ? i + m : Math.Min(i + n, i + k + 2 * rings);
            for (int x = phase == 0 ? i : i + m; x < upTo && put > 0; x++)
            {
                int f = _pushOut[x];
                if (Steep(f)) continue;
                long full = PushKeep(f, layUm);
                long want = x < i + k ? full : full * (rings - (x - i - k) / 2) / (rings + 1), have = (long)fine.Swe[f] + plan[f];
                if (have >= want) continue;
                // The first snow laid on it: only a cell under the floor is laid on; what lay there is packed in with it.
                if (plan[f] <= 0 && fine.DepthUm(f) >= floorUm) continue;
                long add = Math.Min(put, want - have);
                plan[f] += (int)add; put -= add;
            }
            // A remainder the cells couldn't take (none while the sums hold) goes back where it came from.
            for (int x = c0; x < c1 && put > 0; x++)
            {
                int f = _rowCells[x];
                if (plan[f] >= 0) continue;
                long add = Math.Min(put, -(long)plan[f]);
                plan[f] += (int)add; put -= add;
            }
            for (int x = a0; x < a1 && put > 0; x++)
            {
                int f = _pushApron[x];
                if (plan[f] >= 0) continue;
                long add = Math.Min(put, -(long)plan[f]);
                plan[f] += (int)add; put -= add;
            }
        }

        /// <summary>
        /// Works the job in hand on trail <paramref name="t"/> to <paramref name="budgetMl"/> of work (mL of snow × (100 ft +
        /// its haul) ÷ 100 ft); with <paramref name="apply"/> false nothing moves and <paramref name="spentMl"/> is the work
        /// the budget would do (the whole job's with no budget). The ribbon's cells first, then the rest; the rows nearest
        /// the push's piles first, each from the nearest row with snow still to give. A cell gives no more than its figure
        /// and never under the push depth; a cell gets no more than its figure. <see cref="PushLeft"/> says whether it
        /// stopped at the budget. Returns whether any snow moved (or would).
        /// </summary>
        internal bool PushWork(int t, int maxGrade, long budgetMl, bool apply, out long spentMl)
        {
            spentMl = 0; PushLeft = false;
            var L = _trailLayout;
            var fine = _fine;
            if (fine == null || t < 0 || t >= L.Trails || _pushRow0.Length <= t + 1 || budgetMl <= 0) return false;
            int r0 = _pushRow0[t], rows = _pushRow0[t + 1] - r0;
            if (rows <= 0) return false;
            var plan = _pushPlan;
            int bc = fine.BlockCells, s = L.FineMetres * 1000;
            long layUm = PushDepthUm(t), floorUm = PushFloorUm(t), cellM2 = (long)L.FineMetres * L.FineMetres, refMm = Pacing.GroomReachMm / 2;
            int pileRows = Math.Max(1, Pacing.GroomReachMm / s);
            bool Steep(int f) => maxGrade > 0 && GradeAt(L.BlockCell[f / bc]) > maxGrade;
            long Avail(int f)
            {
                int p = plan[f];
                if (p >= 0 || Steep(f)) return 0;
                return Math.Min(-(long)p, Math.Max(0, fine.Swe[f] - PushKeep(f, layUm)));
            }
            // What every row can still give and still gets (its ribbon; the rest), and the push's pile rows.
            long give = 0, want = 0;
            int last = -1, far = 0;
            for (int r = 0; r < rows; r++)
            {
                long g = 0, n0 = 0, n1 = 0;
                bool pile = false;
                int i = _pushRowAt[r0 + r], n = _pushRowAt[r0 + r + 1] - i, m = _pushRibbon[r0 + r];
                for (int c = 0; c < n; c++)
                {
                    int f = _pushOut[i + c], p = plan[f];
                    pile |= p < 0 || (fine.Flags[f] & FineSnow.PushPile) != 0;
                    if (p < 0) g += Avail(f);
                    else if (p > 0 && !Steep(f)) { if (c < m) n0 += p; else n1 += p; }
                }
                for (int x = _pushApron0[r0 + r]; x < _pushApron0[r0 + r + 1]; x++)
                {
                    int f = _pushApron[x];
                    pile |= plan[f] < 0 || (fine.Flags[f] & FineSnow.PushPile) != 0;
                    g += Avail(f);
                }
                _pushSurplus[r] = g; _pushNeed[r] = n0; _pushLayer[r] = n1;
                give += g; want += n0 + n1;
                if (pile) last = r;
                _pushU[r] = last < 0 ? rows : r - last;
            }
            if (give <= 0 || want <= 0) return false;
            last = -1;
            for (int r = rows - 1; r >= 0; r--)
            {
                if (_pushU[r] == 0) last = r;
                if (last >= 0) _pushU[r] = Math.Min(_pushU[r], last - r);
                far = Math.Max(far, _pushU[r]);
            }
            // The rows in the order they are worked: by their distance from the push's piles, the lower row first.
            for (int d = 0; d <= far + 1; d++) _pushCount[d] = 0;
            for (int r = 0; r < rows; r++) _pushCount[_pushU[r] + 1]++;
            for (int d = 0; d < far; d++) _pushCount[d + 1] += _pushCount[d];
            for (int r = 0; r < rows; r++) _pushOrder[_pushCount[_pushU[r]]++] = r;
            if (apply) for (int x = _pushRowAt[r0]; x < _pushRowAt[r0 + rows]; x++) { _groomTarget[x] = 0; _groomCount[x] = 0; }

            bool moved = false, cut = false;
            long spent = 0;
            for (int phase = 0; phase < 2 && !cut && give > 0; phase++)
            {
                var need = phase == 0 ? _pushNeed : _pushLayer;
                for (int o = 0; o < rows && !cut && give > 0; o++)
                {
                    int rr = _pushOrder[o];
                    for (int e = 0; e < rows && need[rr] > 0 && give > 0 && !cut; e++)
                        for (int es = 0; es < (e == 0 ? 1 : 2) && need[rr] > 0 && !cut; es++)
                        {
                            int dr = es == 0 ? rr - e : rr + e;
                            if (dr < 0 || dr >= rows || _pushSurplus[dr] <= 0) continue;
                            // The pile there: the unbroken run of giving rows about it (no more of a long bank than the heavy
                            // pass's reach from its near end: a groomer works a long bank from the end it is at). Every row
                            // of it gives its share (SN-23 v8), so a pile comes down evenly, hour by hour.
                            int g0 = dr, g1 = dr, most = dr;
                            while (g0 > 0 && g0 > dr - pileRows && _pushSurplus[g0 - 1] > 0) g0--;
                            while (g1 < rows - 1 && g1 < dr + pileRows && _pushSurplus[g1 + 1] > 0) g1++;
                            long pile = 0, lever = 0;
                            for (int j = g0; j <= g1; j++)
                            {
                                pile += _pushSurplus[j];
                                lever += _pushSurplus[j] * Math.Abs(j - rr);
                                if (_pushSurplus[j] > _pushSurplus[most]) most = j;
                            }
                            long amount = Math.Min(pile, need[rr]);
                            // mL of snow at the groomed density, and the work of hauling it from where the pile's snow lies.
                            long haulMm = lever / pile * s + lever % pile * s / pile;
                            long vol = amount * cellM2 * 1000 / Pacing.GroomedDensity;
                            long work = vol + vol * haulMm / refMm;
                            if (work > budgetMl - spent)
                            {
                                // What the budget still affords of it: the water that volume is, less for the haul.
                                long afford = (budgetMl - spent) * Pacing.GroomedDensity / (cellM2 * 1000);
                                amount = Math.Min(amount, afford * refMm / (refMm + haulMm));
                                cut = true;
                                if (amount <= 0) break;
                                vol = amount * cellM2 * 1000 / Pacing.GroomedDensity;
                                work = Math.Min(budgetMl - spent, vol + vol * haulMm / refMm);
                            }
                            spent += work;
                            long left = amount, went = 0;
                            // Each row of the pile its share, then the rounding's remainder from the biggest row and along
                            // the pile, each row once (so the loop ends: review round 1, P1).
                            for (int pass = 0; pass < 2 && left > 0; pass++)
                                for (int n = 0; n <= g1 - g0 + (pass == 0 ? 0 : 1) && left > 0; n++)
                                {
                                    int j = pass == 0 ? g0 + n : n == 0 ? most : g0 + n - 1;
                                    if (pass == 1 && n > 0 && j == most) continue;
                                    long part = pass == 1 ? Math.Min(left, _pushSurplus[j])
                                              : amount == pile ? _pushSurplus[j] : Math.Min(left, amount * _pushSurplus[j] / pile);
                                    if (part <= 0) continue;
                                    long got = apply ? PushMove(r0 + j, r0 + rr, phase, part, _pushSurplus[j], layUm, floorUm, maxGrade) : part;
                                    // (A row that gave less than asked has no more a groomer can take: none while the sums hold.)
                                    if (got < part) { give -= _pushSurplus[j] - got; _pushSurplus[j] = got; }
                                    _pushSurplus[j] -= got; left -= part; went += got;
                                }
                            need[rr] -= went; give -= went;
                            moved |= went > 0;
                            if (went <= 0) need[rr] = 0;   // (a row that could take nothing takes no more this run)
                        }
                }
            }
            spentMl = spent;
            PushLeft = cut;
            if (apply && moved)
                for (int x = _pushRowAt[r0]; x < _pushRowAt[r0 + rows]; x++)
                {
                    if (_groomCount[x] != 0) PushFinish(_pushOut[x], floorUm);
                    if (_groomTarget[x] != 0) PushFinish(_rowCells[x], floorUm);
                }
            return moved;
        }

        /// <summary>Moves up to <paramref name="amount"/> µm of water (summed over cells) from a row's giving cells and the
        /// gun snow beside it to another row's cells that still get snow: its ribbon (phase 0) or the rest (phase 1),
        /// centre-out. Each cell's figure comes down by what it gave or got. Returns what moved.</summary>
        long PushMove(int from, int to, int phase, long amount, long has, long layUm, long floorUm, int maxGrade)
        {
            var L = _trailLayout;
            var fine = _fine;
            var plan = _pushPlan;
            int bc = fine.BlockCells;
            bool Steep(int f) => maxGrade > 0 && GradeAt(L.BlockCell[f / bc]) > maxGrade;
            long left = amount;
            // SN-23 v8: every cell gives its share of what the row gives (<paramref name="has"/>: what the row has to give),
            // so a pile comes down evenly across the run too; then the rest, as below.
            if (has > amount)
            {
                for (int x = _pushApron0[from]; x < _pushApron0[from + 1] && left > 0; x++)
                {
                    int f = _pushApron[x], p = plan[f];
                    if (p >= 0 || Steep(f)) continue;
                    long take = Math.Min(left, Math.Min(-(long)p, Math.Max(0, fine.Swe[f] - PushKeep(f, layUm))) * amount / has);
                    if (take <= 0) continue;
                    fine.Swe[f] -= (int)take; plan[f] = p + (int)take; left -= take;
                    _blockTouched[f / bc] = true;
                }
                for (int x = _pushRowAt[from]; x < _pushRowAt[from + 1] && left > 0; x++)
                {
                    int f = _rowCells[x], p = plan[f];
                    if (p >= 0 || Steep(f)) continue;
                    long take = Math.Min(left, Math.Min(-(long)p, Math.Max(0, fine.Swe[f] - PushKeep(f, layUm))) * amount / has);
                    if (take <= 0) continue;
                    fine.Swe[f] -= (int)take; plan[f] = p + (int)take; left -= take;
                    if (_groomTarget[x] == 0) _groomTarget[x] = 1;
                }
            }
            // The gun snow past the edge first (it is no use where it lies), then the row, left to right.
            for (int x = _pushApron0[from]; x < _pushApron0[from + 1] && left > 0; x++)
            {
                int f = _pushApron[x], p = plan[f];
                if (p >= 0 || Steep(f)) continue;
                long take = Math.Min(left, Math.Min(-(long)p, Math.Max(0, fine.Swe[f] - PushKeep(f, layUm))));
                if (take <= 0) continue;
                fine.Swe[f] -= (int)take; plan[f] = p + (int)take; left -= take;
                _blockTouched[f / bc] = true;
            }
            for (int x = _pushRowAt[from]; x < _pushRowAt[from + 1] && left > 0; x++)
            {
                int f = _rowCells[x], p = plan[f];
                if (p >= 0 || Steep(f)) continue;
                long take = Math.Min(left, Math.Min(-(long)p, Math.Max(0, fine.Swe[f] - PushKeep(f, layUm))));
                if (take <= 0) continue;
                fine.Swe[f] -= (int)take; plan[f] = p + (int)take; left -= take;
                if (_groomTarget[x] == 0) _groomTarget[x] = 1;
            }
            long put = amount - left;
            int i = _pushRowAt[to], n = _pushRowAt[to + 1] - i, m = _pushRibbon[to];
            long groomed = (long)Pacing.GroomedDensity * FineSnow.DensityOne;
            for (int x = phase == 0 ? i : i + m; x < (phase == 0 ? i + m : i + n) && put > 0; x++)
            {
                int f = _pushOut[x], p = plan[f];
                if (p <= 0 || Steep(f)) continue;
                long add = Math.Min(put, p), depth = fine.DepthUm(f);
                if (depth < floorUm)
                {
                    // Laid on a cell under the floor: what lay there is packed in with it, so its depth is its water's from
                    // here (a cell denser than groomed snow keeps its density: review round 1, P9).
                    if (fine.Density[f] < groomed) fine.Density[f] = (ushort)groomed;
                }
                else
                {
                    // A layer on snow at the floor or over: its depth is added, at the groomed density.
                    long after = depth + add * 1000 / Pacing.GroomedDensity;
                    fine.Density[f] = (ushort)Math.Max(1, Math.Min(ushort.MaxValue, (fine.Swe[f] + add) * 1000L * FineSnow.DensityOne / Math.Max(1, after)));
                }
                fine.Swe[f] += (int)add; plan[f] = p - (int)add; put -= add;
                _groomCount[x] = 1;
            }
            // A remainder the cells couldn't take (none while the sums hold) goes back where it came from.
            long back = put;
            for (int x = _pushRowAt[from]; x < _pushRowAt[from + 1] && put > 0; x++)
            {
                int f = _rowCells[x];
                if (_groomTarget[x] == 0 || Steep(f)) continue;
                long add = Math.Min(put, int.MaxValue - (long)fine.Swe[f]);
                fine.Swe[f] += (int)add; plan[f] = (int)Math.Max(-PushPlanMax, plan[f] - add); put -= add;
            }
            for (int x = _pushApron0[from]; x < _pushApron0[from + 1] && put > 0; x++)
            {
                int f = _pushApron[x];
                if (Steep(f)) continue;
                long add = Math.Min(put, int.MaxValue - (long)fine.Swe[f]);
                fine.Swe[f] += (int)add; plan[f] = (int)Math.Max(-PushPlanMax, plan[f] - add); put -= add;
            }
            return amount - left - back;
        }

        /// <summary>Whether trail <paramref name="t"/> has a job kept in its cells; the job in hand is then that one.</summary>
        internal bool PushLoad(int t)
        {
            var fine = _fine;
            if (fine == null || t < 0 || _pushRow0.Length <= t + 1) return false;
            int r0 = _pushRow0[t], r1 = _pushRow0[t + 1];
            var m = fine.Machine;
            bool any = false;
            for (int x = _pushRowAt[r0]; x < _pushRowAt[r1]; x++) any |= (_pushPlan[_rowCells[x]] = Figure(m, _rowCells[x])) != 0;
            for (int x = _pushApron0[r0]; x < _pushApron0[r1]; x++) any |= (_pushPlan[_pushApron[x]] = Figure(m, _pushApron[x])) != 0;
            return any;
        }

        /// <summary>Whether trail <paramref name="t"/> has a job kept in its cells (as <see cref="PushLoad"/>, nothing read
        /// into the job in hand).</summary>
        bool PushHeld(int t)
        {
            var fine = _fine;
            if (fine == null || t < 0 || _pushRow0.Length <= t + 1) return false;
            int r0 = _pushRow0[t], r1 = _pushRow0[t + 1];
            var m = fine.Machine;
            for (int x = _pushRowAt[r0]; x < _pushRowAt[r1]; x++) if (Figure(m, _rowCells[x]) != 0) return true;
            for (int x = _pushApron0[r0]; x < _pushApron0[r1]; x++) if (Figure(m, _pushApron[x]) != 0) return true;
            return false;
        }

        static int Figure(byte[] m, int f)
        {
            int v = m[f * 3] | m[f * 3 + 1] << 8 | m[f * 3 + 2] << 16;
            return (v & 0x800000) != 0 ? v - 0x1000000 : v;
        }

        /// <summary>Keeps the job in hand in trail <paramref name="t"/>'s cells; with <paramref name="mark"/> (a new job)
        /// its giving cells are marked as the push's piles.</summary>
        internal void PushStore(int t, bool mark)
        {
            var fine = _fine;
            int r0 = _pushRow0[t], r1 = _pushRow0[t + 1];
            for (int x = _pushRowAt[r0]; x < _pushRowAt[r1]; x++) Keep(fine, _rowCells[x], _pushPlan[_rowCells[x]], mark);
            for (int x = _pushApron0[r0]; x < _pushApron0[r1]; x++) Keep(fine, _pushApron[x], _pushPlan[_pushApron[x]], mark);
        }

        static void Keep(FineSnow fine, int f, int v, bool mark)
        {
            v = Math.Max(-PushPlanMax, Math.Min(PushPlanMax, v));
            fine.Machine[f * 3] = (byte)v; fine.Machine[f * 3 + 1] = (byte)(v >> 8); fine.Machine[f * 3 + 2] = (byte)(v >> 16);
            if (mark) fine.Flags[f] = (byte)(v < 0 ? fine.Flags[f] | FineSnow.PushPile : fine.Flags[f] & ~FineSnow.PushPile);
        }

        /// <summary>Bug Bash 2, BB42 (review round 2, G5), for tests: how many fine cells more than one trail's job holds (its
        /// rows' cells and its apron). A push keeps its figures and marks in its own cells only, so two trails pushed at
        /// once can't write over each other's job while this is 0: a cell has one owner, and an apron cell no owner and
        /// one row.</summary>
        internal int PushCellsHeldTwice()
        {
            var fine = _fine;
            if (fine == null) return 0;
            var seen = new byte[fine.Cells];
            int twice = 0;
            for (int t = 0; t + 1 < _pushRow0.Length; t++)
            {
                int r0 = _pushRow0[t], r1 = _pushRow0[t + 1];
                for (int x = _pushRowAt[r0]; x < _pushRowAt[r1]; x++) if (seen[_rowCells[x]]++ > 0) twice++;
                for (int x = _pushApron0[r0]; x < _pushApron0[r1]; x++) if (seen[_pushApron[x]]++ > 0) twice++;
            }
            return twice;
        }

        /// <summary>Drops trail <paramref name="t"/>'s job (done, or the order taken back): its figures and its piles' marks.</summary>
        internal void PushClear(int t)
        {
            var fine = _fine;
            if (fine == null || t < 0 || _pushRow0.Length <= t + 1) return;
            int r0 = _pushRow0[t], r1 = _pushRow0[t + 1];
            for (int x = _pushRowAt[r0]; x < _pushRowAt[r1]; x++) { _pushPlan[_rowCells[x]] = 0; Keep(fine, _rowCells[x], 0, true); }
            for (int x = _pushApron0[r0]; x < _pushApron0[r1]; x++) { _pushPlan[_pushApron[x]] = 0; Keep(fine, _pushApron[x], 0, true); }
        }

        /// <summary>A cell the push took from or laid snow on: worked as a grooming works it (SN-14 v4) and marked as pushed
        /// snow. A light cell is packed toward the groomed density as a grooming packs it, but never to under the floor if
        /// it stood at it (so a push leaves no cell it worked too thin to groom: review round 1, D4).</summary>
        void PushFinish(int f, long floorUm)
        {
            var fine = _fine;
            GroomTouch(f);
            if (fine.Swe[f] == 0) { ClearFine(f); return; }
            long want = (long)Pacing.GroomedDensity * FineSnow.DensityOne, rho = fine.Density[f];
            if (rho < want)
            {
                long packed = rho + (want - rho) * Pacing.GroomPack / 1000;
                if (fine.DepthUm(f) >= floorUm) packed = Math.Min(packed, Math.Max(rho, (long)fine.Swe[f] * 1000 * FineSnow.DensityOne / floorUm));
                fine.Density[f] = (ushort)packed;
            }
            fine.Flags[f] = (byte)(fine.Flags[f] | FineSnow.Pushed);
            GroomMark(f, true);
        }
    }
}
