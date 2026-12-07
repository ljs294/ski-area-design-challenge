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
    public sealed partial class SimWorld
    {
        /// <summary>A push lays snow this much over the floor, ‰ (a constant beside the rule, as the angle of repose is).</summary>
        public const int PushDepthPermille = 1100;

        // The layout's rows for the push (PushShapes): every row's first position in _rowCells, trail by trail; each trail's
        // first row; each row's cells centre-out (positions parallel to _rowCells); how many of those make the ribbon.
        int[] _pushRowAt = Array.Empty<int>(), _pushRow0 = Array.Empty<int>(), _pushOut = Array.Empty<int>(), _pushRibbon = Array.Empty<int>();
        // The gun snow beside each row (Owner −1 fine cells within a pass of the trail's edge), row by row, and each row's first.
        int[] _pushApron = Array.Empty<int>(), _pushApron0 = Array.Empty<int>();
        // A run's scratch, a slot a row of the longest trail.
        long[] _pushSurplus = Array.Empty<long>(), _pushNeed = Array.Empty<long>();

        /// <summary>The floor a push fills up to, µm of depth: the groomer's (SN-23 v4) or the trail's cover need (SN-20).</summary>
        long PushFloorUm(int t) => Math.Max((long)Pacing.GroomMinDepthMm * 1000, CoverUm(t));

        /// <summary>A trail's push floor, µm (tests).</summary>
        internal long PushFloorUmOf(int t) => PushFloorUm(t);

        /// <summary>The depth a push lays, µm: a tenth over the floor.</summary>
        long PushDepthUm(int t) => PushFloorUm(t) * PushDepthPermille / 1000;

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
            _pushNeed = new long[longest];
            var lat = layout.LateralMm;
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
                    // The ribbon: the centre-most cells until they span a groomer pass (or the row's own width, SN-20 v5).
                    int lo = int.MaxValue, hi = int.MinValue, m = 0;
                    while (m < j - i)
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

        /// <summary>The water (µm) a cell keeps when a push takes what stands over the push depth: that depth at its own
        /// density, or at the groomed density if it is lighter (the push packs what it works).</summary>
        long PushKeep(int f, long depthUm)
        {
            long rho = Math.Max(_fine.Density[f], (long)Pacing.GroomedDensity * FineSnow.DensityOne);
            return depthUm * rho / (1000L * FineSnow.DensityOne);
        }

        /// <summary>
        /// One push over trail <paramref name="t"/>, to <paramref name="budgetMl"/> of work (mL of snow × (100 ft + its
        /// haul) ÷ 100 ft: the rate a groomer's yd³ an hour holds for); with <paramref name="apply"/> false nothing moves and
        /// <paramref name="costMl"/> is the whole job's work. <paramref name="ribbon"/>: the job would lay a new ribbon the
        /// whole length (SM-05 v2: it would open the trail). <paramref name="uncured"/>: snow it takes is still curing.
        /// Returns whether any snow moved (or would).
        /// </summary>
        internal bool PushRun(int t, int maxGrade, long budgetMl, bool apply, out long costMl, out bool ribbon, out bool uncured)
        {
            costMl = 0; ribbon = false; uncured = false;
            var L = _trailLayout;
            var fine = _fine;
            if (fine == null || t < 0 || t >= L.Trails || _pushRow0.Length <= t + 1) return false;
            int r0 = _pushRow0[t], rows = _pushRow0[t + 1] - r0;
            if (rows <= 0) return false;
            int bc = fine.BlockCells, s = L.FineMetres * 1000;
            long floorUm = PushFloorUm(t), layUm = PushDepthUm(t);
            long layW = layUm * Pacing.GroomedDensity / 1000;   // µm of water in a cell laid at the push depth
            long cellM2 = (long)L.FineMetres * L.FineMetres;
            long refMm = Pacing.GroomReachMm / 2;
            bool Steep(int f) => maxGrade > 0 && GradeAt(L.BlockCell[f / bc]) > maxGrade;
            long Surplus(int f) => Steep(f) ? 0 : Math.Max(0, fine.Swe[f] - PushKeep(f, layUm));
            long Deficit(int f) => Steep(f) || fine.Swe[f] >= layW || fine.DepthUm(f) >= floorUm ? 0 : layW - fine.Swe[f];

            // What every row has to give (its own cells and the gun snow beside it), and the biggest pile.
            long give = 0;
            int anchor = 0;
            for (int r = 0; r < rows; r++)
            {
                long sum = 0;
                for (int x = _pushRowAt[r0 + r]; x < _pushRowAt[r0 + r + 1]; x++)
                {
                    long v = Surplus(_rowCells[x]);
                    if (v > 0 && fine.Age[_rowCells[x]] < Pacing.GroomCureHours) uncured = true;
                    sum += v;
                }
                for (int x = _pushApron0[r0 + r]; x < _pushApron0[r0 + r + 1]; x++)
                {
                    long v = Surplus(_pushApron[x]);
                    if (v > 0 && fine.Age[_pushApron[x]] < Pacing.GroomCureHours) uncured = true;
                    sum += v;
                }
                _pushSurplus[r] = sum;
                give += sum;
                if (sum > _pushSurplus[anchor]) anchor = r;
            }
            if (give <= 0) return false;
            // The marks: a cell the push takes from (by its place in the row across) and one it lays snow on (centre-out).
            if (apply) for (int x = _pushRowAt[r0]; x < _pushRowAt[r0 + rows]; x++) { _groomTarget[x] = 0; _groomCount[x] = 0; }

            bool moved = false, out0 = false;
            long spent = 0;
            for (int phase = 0; phase < 2 && !out0; phase++)
            {
                long want = 0;
                for (int r = 0; r < rows; r++)
                {
                    long sum = 0;
                    int i = _pushRowAt[r0 + r], j = _pushRowAt[r0 + r + 1], m = _pushRibbon[r0 + r];
                    for (int x = phase == 0 ? i : i + m; x < (phase == 0 ? i + m : j); x++) sum += Deficit(_pushOut[x]);
                    _pushNeed[r] = sum;
                    want += sum;
                }
                if (phase == 0) ribbon = want > 0 && want <= give;
                // Receiving rows outward from the pile (the lower row first at the same distance), each from its nearest givers.
                for (int d = 0; d < rows && give > 0 && want > 0 && !out0; d++)
                    for (int side = 0; side < (d == 0 ? 1 : 2) && give > 0 && !out0; side++)
                    {
                        int rr = side == 0 ? anchor - d : anchor + d;
                        if (rr < 0 || rr >= rows) continue;
                        for (int e = 0; e < rows && _pushNeed[rr] > 0 && give > 0 && !out0; e++)
                            for (int es = 0; es < (e == 0 ? 1 : 2) && _pushNeed[rr] > 0; es++)
                            {
                                int dr = es == 0 ? rr - e : rr + e;
                                if (dr < 0 || dr >= rows || _pushSurplus[dr] <= 0) continue;
                                long amount = Math.Min(_pushSurplus[dr], _pushNeed[rr]);
                                // mL of snow at the groomed density, and the work of hauling it e rows.
                                long vol = amount * cellM2 * 1000 / Pacing.GroomedDensity;
                                long work = vol + vol * ((long)e * s) / refMm;
                                if (work > budgetMl - spent)
                                {
                                    // What the budget still affords of it: the water that volume is, less for the haul.
                                    long afford = (budgetMl - spent) * Pacing.GroomedDensity / (cellM2 * 1000);
                                    amount = Math.Min(amount, afford * refMm / (refMm + (long)e * s));
                                    out0 = true;
                                    if (amount <= 0) break;
                                    vol = amount * cellM2 * 1000 / Pacing.GroomedDensity;
                                    work = Math.Min(budgetMl - spent, vol + vol * ((long)e * s) / refMm);
                                }
                                spent += work;
                                _pushSurplus[dr] -= amount; _pushNeed[rr] -= amount; give -= amount; want -= amount;
                                moved = true;
                                if (apply) PushMove(r0 + dr, r0 + rr, phase, amount, layUm, layW, floorUm, maxGrade);
                                if (out0) break;
                            }
                    }
            }
            costMl = spent;
            if (apply && moved)
                for (int x = _pushRowAt[r0]; x < _pushRowAt[r0 + rows]; x++)
                {
                    if (_groomCount[x] != 0) PushFinish(_pushOut[x], true);
                    if (_groomTarget[x] != 0) PushFinish(_rowCells[x], false);
                }
            return moved;
        }

        /// <summary>
        /// The push's other half, as the work goes: the piles standing over the trail's mean depth by more than
        /// <see cref="Pacing.WhaleRiseMm"/> are evened where they stand (SN-23 v5's pass, the snow at or over the floor,
        /// 100 ft each way from the tallest cell), to <paramref name="budgetMl"/> of work (the mL of snow in the stretch's
        /// piles). A budget short of a stretch's work blends it part way, so every hour of pushing lowers a pile. (The
        /// evening came only when the whole push was finished, and a push longer than a night never was: three nights of
        /// "Push" left the piles standing, review pictures 2026-12-03.) Returns whether any snow moved.
        /// </summary>
        internal bool EvenPiles(int t, int maxGrade, long budgetMl)
        {
            var L = _trailLayout;
            var fine = _fine;
            if (fine == null || t < 0 || t >= L.Trails) return false;
            int a = _trailStart[t], z = _trailStart[t + 1];
            if (z <= a) return false;
            long rise = Pacing.WhaleRiseMm * 1000L, cellM2 = (long)L.FineMetres * L.FineMetres;
            int reach = Pacing.GroomReachMm / 2;
            bool any = false;
            for (int guard = 0; guard < 4 && budgetMl > 0; guard++)
            {
                long depth = 0, peak = 0;
                int peakAt = a;
                for (int i = a; i < z; i++)
                {
                    long d = fine.DepthUm(_trailOrder[i]);
                    depth += d;
                    if (d > peak) { peak = d; peakAt = i; }
                }
                long mean = depth / (z - a);
                if (peak <= mean + rise) break;
                // The stretch is centred on the tallest pile's nearer edge (the first cell along that isn't pile): a pile
                // is worked down from its edges, where there is lower snow to push it onto. (Centred on its top, a pile
                // longer than the reach had only pile inside the stretch, and evening it changed nothing.)
                int peakAlong = L.AlongMm[_trailOrder[peakAt]], lo = int.MinValue, hi = int.MaxValue;
                for (int i = peakAt - 1; i >= a; i--) if (fine.DepthUm(_trailOrder[i]) <= mean + rise) { lo = L.AlongMm[_trailOrder[i]]; break; }
                for (int i = peakAt + 1; i < z; i++) if (fine.DepthUm(_trailOrder[i]) <= mean + rise) { hi = L.AlongMm[_trailOrder[i]]; break; }
                int centre = lo == int.MinValue && hi == int.MaxValue ? peakAlong
                           : hi == int.MaxValue || (lo != int.MinValue && peakAlong - lo <= hi - peakAlong) ? lo : hi;
                int from = StationEdge(t, AlongIndex(t, centre - reach)), upTo = StationEdge(t, AlongIndex(t, centre + reach + 1));
                if (upTo <= from) break;
                long work = 0;
                for (int i = from; i < upTo; i++)
                {
                    long over = fine.DepthUm(_trailOrder[i]) - mean - rise;
                    if (over > 0) work += over * cellM2;   // µm × m² = mL
                }
                if (work <= 0) break;
                int share = (int)Math.Min(1000, budgetMl * 1000 / work);
                if (share <= 0) break;
                var s = new GroomStrength(Pacing.GroomReachMm, Pacing.GroomBlend * share / 1000, Pacing.GroomPack, true, maxGrade);
                if (!GroomTrail(t, s, from, upTo)) break;
                any = true;
                budgetMl -= work * share / 1000;
                if (share < 1000) break;
            }
            return any;
        }

        /// <summary>Moves <paramref name="amount"/> µm of water (summed over cells) from a row and the gun snow beside it
        /// to another row's ribbon (phase 0) or the rest of it (phase 1), centre-out.</summary>
        void PushMove(int from, int to, int phase, long amount, long layUm, long layW, long floorUm, int maxGrade)
        {
            var L = _trailLayout;
            var fine = _fine;
            int bc = fine.BlockCells;
            bool Steep(int f) => maxGrade > 0 && GradeAt(L.BlockCell[f / bc]) > maxGrade;
            long left = amount;
            // The gun snow past the edge first (it is no use where it lies), then the row, left to right.
            for (int x = _pushApron0[from]; x < _pushApron0[from + 1] && left > 0; x++)
            {
                int f = _pushApron[x];
                if (Steep(f)) continue;
                long take = Math.Min(left, Math.Max(0, fine.Swe[f] - PushKeep(f, layUm)));
                if (take <= 0) continue;
                fine.Swe[f] -= (int)take; left -= take;
                _blockTouched[f / bc] = true;
            }
            for (int x = _pushRowAt[from]; x < _pushRowAt[from + 1] && left > 0; x++)
            {
                int f = _rowCells[x];
                if (Steep(f)) continue;
                long take = Math.Min(left, Math.Max(0, fine.Swe[f] - PushKeep(f, layUm)));
                if (take <= 0) continue;
                fine.Swe[f] -= (int)take; left -= take;
                if (_groomTarget[x] == 0) _groomTarget[x] = 1;
            }
            long put = amount - left;   // what the row really gave (all of it, the sums being the cells')
            int i = _pushRowAt[to], j = _pushRowAt[to + 1], m = _pushRibbon[to];
            ushort groomed = (ushort)(Pacing.GroomedDensity * FineSnow.DensityOne);
            for (int x = phase == 0 ? i : i + m; x < (phase == 0 ? i + m : j) && put > 0; x++)
            {
                int f = _pushOut[x];
                if (Steep(f) || fine.Swe[f] >= layW) continue;
                if (_groomCount[x] == 0)
                {
                    if (fine.DepthUm(f) >= floorUm) continue;
                    // The first snow laid on it: what lay there is packed in with it, so its depth is its water's from here.
                    _groomCount[x] = 1;
                    if (fine.Swe[f] > 0) fine.Density[f] = groomed;
                }
                long add = Math.Min(put, layW - fine.Swe[f]);
                fine.Swe[f] += (int)add; put -= add;
            }
            // A remainder the cells couldn't take (none while the sums hold) goes back where it came from.
            for (int x = _pushRowAt[from]; x < _pushRowAt[from + 1] && put > 0; x++)
            {
                int f = _rowCells[x];
                if (Steep(f)) continue;
                long room = int.MaxValue - (long)fine.Swe[f];
                long add = Math.Min(put, room);
                fine.Swe[f] += (int)add; put -= add;
            }
        }

        /// <summary>A cell's position in its row's across order (the marks' index).</summary>
        int PositionOf(int row, int f)
        {
            for (int x = _pushRowAt[row]; x < _pushRowAt[row + 1]; x++) if (_rowCells[x] == f) return x;
            return _pushRowAt[row];
        }

        /// <summary>A cell the push took from or laid snow on: worked as a grooming works it (SN-14 v4), the laid snow at the
        /// groomed density (so it stands at the push depth).</summary>
        void PushFinish(int f, bool laid)
        {
            var fine = _fine;
            GroomTouch(f);
            if (fine.Swe[f] == 0) { ClearFine(f); return; }
            long want = (long)Pacing.GroomedDensity * FineSnow.DensityOne;
            if (laid) fine.Density[f] = (ushort)want;
            else if (fine.Density[f] < want) fine.Density[f] = (ushort)(fine.Density[f] + (want - fine.Density[f]) * Pacing.GroomPack / 1000);
            GroomMark(f, true);
        }
    }
}
