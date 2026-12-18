using System;
using MountainPlanner.Domain.Snow;

namespace MountainPlanner.Simulation
{
    /// <summary>
    /// Task 4.38, SN-39's seam (owner 2026-12-17: "Grooming of either run should ensure that there is a nice smooth and
    /// realistic looking interface between them"; and "Every time a groomer passes through the area is when this change
    /// should be made"). Where a trail's snow meets another trail's (a crossing, a merge, a junction), a groom or push of
    /// the trail eases its last <see cref="Pacing.PushFeatherMm"/> into the other's surface when its task ends: each of its
    /// cells there that the night worked moves its depth toward the depth of the other trail's nearest cell, by
    /// (F + 1 − d) ÷ (F + 1) at d cells in (F the feather's cells), so the step becomes a slope. The other trail's snow is
    /// never moved (it eases the same way on its own night). The water comes from, or goes to, the same trail's cells the
    /// night worked within half the light groom's reach along it, so the trail's total stays exact; a cell is never taken
    /// under the groomer's floor. Only the end of a task does this, never a change of layout: a re-drawn or re-ranked trail
    /// keeps every cell's snow until a groomer comes. Whole numbers and a fixed order (SI-06); nothing allocated here once
    /// the layout is in.
    /// </summary>
    public sealed partial class SimWorld
    {
        // Per trail, its seam cells (cells within the feather of another trail's), in along order: the cell, the other
        // trail's cell it eases toward, how many cells in it lies (1 next to the line) and its place in _trailOrder.
        int[] _seam0 = Array.Empty<int>(), _seamCell = Array.Empty<int>(), _seamFrom = Array.Empty<int>(), _seamK = Array.Empty<int>();
        byte[] _seamDist = Array.Empty<byte>();
        // A run's scratch: what each seam cell gains (µm of water; parallel to _seamCell), and a mark per fine cell.
        long[] _seamGain = Array.Empty<long>();
        bool[] _seamMark = Array.Empty<bool>();

        /// <summary>Seam cells a trail has (tests).</summary>
        internal int SeamCellsOf(int t) => t >= 0 && t + 1 < _seam0.Length ? _seam0[t + 1] - _seam0[t] : 0;

        /// <summary>The seams for a new layout (allocates: a layout arrives as a command). After the trails' cell order.</summary>
        void SeamShapes(TrailSnowLayout L)
        {
            int n = L.FineCells, trails = L.Trails, w = L.GridWidth, h = L.GridHeight, p = L.PerSide, bc = L.BlockCells;
            int feather = PushFeatherCells;
            var dist = new byte[n];
            var from = new int[n];
            var posK = new int[n];
            for (int t = 0; t < trails; t++) for (int k = _trailStart[t]; k < _trailStart[t + 1]; k++) posK[_trailOrder[k]] = k;
            var cells = new System.Collections.Generic.List<int>();
            var froms = new System.Collections.Generic.List<int>();
            var dists = new System.Collections.Generic.List<byte>();
            var ks = new System.Collections.Generic.List<int>();
            _seam0 = new int[trails + 1];
            var queue = new System.Collections.Generic.List<int>();
            for (int t = 0; t < trails; t++)
            {
                _seam0[t] = cells.Count;
                queue.Clear();
                // Ring 1: the trail's cells with another trail's cell beside them (in along order; the first such
                // neighbour, east, north, west, south).
                for (int k = _trailStart[t]; k < _trailStart[t + 1]; k++)
                {
                    int f = _trailOrder[k];
                    Grid(L, f, out int ci, out int cj, out int fi, out int fj);
                    for (int dir = 0; dir < 4; dir++)
                    {
                        int g = FineNeighbour(L, w, h, ci, cj, fi, fj, dir);
                        if (g < 0 || L.Owner[g] < 0 || L.Owner[g] == t) continue;
                        dist[f] = 1; from[f] = g; queue.Add(f);
                        break;
                    }
                }
                // Inward, ring by ring, each cell easing toward the cell its nearest ring-1 cell eases toward.
                for (int q = 0; q < queue.Count; q++)
                {
                    int f = queue[q];
                    if (dist[f] >= feather) continue;
                    Grid(L, f, out int ci, out int cj, out int fi, out int fj);
                    for (int dir = 0; dir < 4; dir++)
                    {
                        int g = FineNeighbour(L, w, h, ci, cj, fi, fj, dir);
                        if (g < 0 || L.Owner[g] != t || dist[g] != 0) continue;
                        dist[g] = (byte)(dist[f] + 1); from[g] = from[f]; queue.Add(g);
                    }
                }
                // Kept in along order (the order the night's work reads them in).
                for (int k = _trailStart[t]; k < _trailStart[t + 1]; k++)
                {
                    int f = _trailOrder[k];
                    if (dist[f] == 0) continue;
                    cells.Add(f); froms.Add(from[f]); dists.Add(dist[f]); ks.Add(posK[f]);
                }
                foreach (int f in queue) dist[f] = 0;
            }
            _seam0[trails] = cells.Count;
            _seamCell = cells.ToArray(); _seamFrom = froms.ToArray(); _seamDist = dists.ToArray(); _seamK = ks.ToArray();
            _seamGain = new long[_seamCell.Length];
            _seamMark = new bool[n];

            void Grid(TrailSnowLayout lay, int f, out int ci, out int cj, out int fi, out int fj)
            {
                int b = f / bc, k = f - b * bc, cell = lay.BlockCell[b];
                fi = k % p; fj = k / p; ci = cell % w; cj = cell / w;
            }
        }

        /// <summary>A cell the night worked: groomed (or pushed) within the last day.</summary>
        bool WorkedTonight(int f) => (_fine.Flags[f] & FineSnow.GroomMask) != 0 && _fine.Age[f] < PushSameNightHours;

        /// <summary>
        /// SN-39's seam for trail <paramref name="t"/> at its task's end (see the class's summary); pitches steeper than
        /// <paramref name="maxGrade"/> (%) are left alone. Returns whether any snow moved.
        /// </summary>
        internal bool SeamEase(int t, int maxGrade)
        {
            var L = _trailLayout;
            var fine = _fine;
            if (fine == null || t < 0 || t + 1 >= _seam0.Length) return false;
            int s0 = _seam0[t], s1 = _seam0[t + 1], a = _trailStart[t], z = _trailStart[t + 1];
            if (s1 <= s0 || z <= a) return false;
            int bc = fine.BlockCells, feather = PushFeatherCells;
            long floorUm = Pacing.GroomMinDepthMm * 1000L, reach = Pacing.GroomLightReachMm / 2;
            bool Flat(int f) => maxGrade <= 0 || GradeAt(L.BlockCell[f / bc]) <= maxGrade;
            // What each seam cell would gain, read from the snow as it lies (so the order doesn't matter).
            bool any = false;
            for (int i = s0; i < s1; i++)
            {
                int f = _seamCell[i];
                _seamMark[f] = true;
                _seamGain[i] = 0;
                if (!WorkedTonight(f) || !Flat(f) || fine.Density[f] == 0) continue;
                long own = fine.DepthUm(f), other = fine.DepthUm(_seamFrom[i]);
                if (own < floorUm) continue;
                long want = own + (other - own) * (feather + 1 - _seamDist[i]) / (feather + 1);
                if (want < floorUm) want = floorUm;
                long water = want * fine.Density[f] / (1000L * FineSnow.DensityOne);
                _seamGain[i] = water - fine.Swe[f];
                any |= _seamGain[i] != 0;
            }
            if (!any) { for (int i = s0; i < s1; i++) _seamMark[_seamCell[i]] = false; return false; }
            // The cells that give or take the difference: worked tonight, not on the seam, workable, flat enough.
            _groomCount[a] = 0;
            for (int k = a; k < z; k++)
            {
                int f = _trailOrder[k];
                bool give = !_seamMark[f] && WorkedTonight(f) && Workable(f) && Flat(f);
                _groomCount[k + 1] = _groomCount[k] + (give ? 1 : 0);
            }
            Array.Clear(_groomSpread, a, z - a + 1);
            bool moved = false;
            for (int i = s0, lo = a, hi = a; i < s1; i++)
            {
                if (_seamGain[i] == 0) continue;
                int k = _seamK[i];
                long al = L.AlongMm[_seamCell[i]];
                while (lo < z && L.AlongMm[_trailOrder[lo]] < al - reach) lo++;
                if (hi < lo) hi = lo;
                while (hi < z && L.AlongMm[_trailOrder[hi]] <= al + reach) hi++;
                int cnt = _groomCount[hi] - _groomCount[lo];
                // Whole µm a giving cell, so what the seam cell gains is exactly what the others give.
                long each = cnt <= 0 ? 0 : _seamGain[i] / cnt;
                _seamGain[i] = each * cnt;
                if (each == 0) continue;
                _groomSpread[lo] -= each; _groomSpread[hi] += each;
                moved = true;
            }
            if (moved)
            {
                long run = 0;
                for (int k = a; k < z; k++)
                {
                    run += _groomSpread[k];
                    int f = _trailOrder[k];
                    bool give = _groomCount[k + 1] != _groomCount[k];
                    if (!give || run == 0) continue;
                    // (A giving cell is workable, at least the floor deep: what it gives is a few µm a seam cell.)
                    fine.Swe[f] = (int)Math.Max(0, Math.Min(int.MaxValue, fine.Swe[f] + run));
                    _blockTouched[f / bc] = true;
                }
                for (int i = s0; i < s1; i++)
                {
                    if (_seamGain[i] == 0) continue;
                    int f = _seamCell[i];
                    fine.Swe[f] = (int)Math.Max(0, Math.Min(int.MaxValue, fine.Swe[f] + _seamGain[i]));
                    _blockTouched[f / bc] = true;
                }
            }
            for (int i = s0; i < s1; i++) _seamMark[_seamCell[i]] = false;
            return moved;
        }
    }
}
