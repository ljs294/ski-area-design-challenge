using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Design;

namespace MountainPlanner.Domain.Snow
{
    /// <summary>
    /// One trail as the fine snow field needs it (task 4.07 PR B1, SN-03 v3): its 250 mm mask, its centreline and mean
    /// width in design mm, and where along the centreline each of its network segments starts.
    /// </summary>
    public sealed class TrailSnowInput
    {
        /// <summary>The painted footprint (design frame, 250 mm cells).</summary>
        public TrailMask Mask;
        /// <summary>The centreline, head first, design mm from the site's centre (x east, y north).</summary>
        public int[] LineXMm, LineYMm;
        /// <summary>The trail's mean width, mm (its footprint area over its length, as the guest network has it).</summary>
        public int WidthMm;
        /// <summary>Where each network segment starts, mm along the centreline from the head, ascending.</summary>
        public int[] SegmentStartMm;
        /// <summary>Each segment's edge in the simulation's network (one per entry of <see cref="SegmentStartMm"/>).</summary>
        public int[] SegmentEdge;
        /// <summary>SN-22 v3: a glade or zone, never groomed (runs are groomed nightly until 4.25's grooming settings).</summary>
        public bool NeverGroom;
        /// <summary>The trail's stable id (the simulation's trails are matched to the network's by it).</summary>
        public ulong Id;
        /// <summary>SN-20 v3 (task 4.07 B1 part 2b): a graded trail is covered at 6 in, a natural one at 12 in.</summary>
        public bool Graded;
        /// <summary>Task 4.38 (SN-39): the last tie-break where masks overlap, lower first (the caller's order: the wider,
        /// the longer, the lower id). Equal ranks share by the nearer centreline, as before.</summary>
        public int OverlapRank;
        /// <summary>SN-39: the join rules apply between two trails only when both are ranked; all false (the default) gives
        /// the same layout byte for byte.</summary>
        public bool Ranked;
        /// <summary>SN-39: the posted rating, lower easier (0 green … 3 double black, 4 not posted).</summary>
        public int RatingRank;
        /// <summary>SN-39: how steeply the trail falls over its first and last stretch, ‰ of the distance along (0 not known).
        /// Where both trails end in the shared ground, the one falling more steeply there runs straighter down the fall line.</summary>
        public int HeadFallPermille, TailFallPermille;
    }

    /// <summary>
    /// SN-03 v3's fine field layout (task 4.07 PR B1): every 8 m snow cell a trail's mask touches is split into a block
    /// of fine cells, one size per resort (1, 2 or 4 m, the finest that fits the cap). Each fine cell belongs to one
    /// trail, the one SN-39 picks where masks overlap (see <see cref="Joins"/>; then the nearest centreline) (or none: a block keeps its off-trail cells so the block's water
    /// is the 8 m cell's), and carries its distance along that centreline (grooming, SN-23) and its lane, 0–7 across the
    /// width (wear, SN-24), and the network edge of the segment it lies on. Engine-free and integer only: the same
    /// trails give the same bytes. Built off the worker (it allocates); the worker only reads it.
    /// </summary>
    public sealed class TrailSnowLayout
    {
        /// <summary>Lanes across a trail's width (SN-24 v3; the guests' WearBands).</summary>
        public const int Lanes = 8;
        const int CellMm = SurfaceGrid.CellMetres * 1000;
        // Half a block's diagonal, mm, rounded up, with a margin for the floored distances: a segment can only be the
        // nearest for some point in a block if its distance to the block's centre is within twice this of the best.
        const long HalfDiagonalMm = 5658 + 2;

        /// <summary>The fine cell's side, metres: 1, 2 or 4.</summary>
        public int FineMetres { get; private set; }
        /// <summary>Fine cells along a block's side (8 ÷ <see cref="FineMetres"/>).</summary>
        public int PerSide { get; private set; }
        /// <summary>Fine cells in a block.</summary>
        public int BlockCells => PerSide * PerSide;
        /// <summary>The 8 m grid this layout was made for.</summary>
        public int GridWidth { get; private set; }
        public int GridHeight { get; private set; }
        public long OriginXMm { get; private set; }
        public long OriginYMm { get; private set; }
        /// <summary>Even 4 m cells didn't fit the cap (the layout is 4 m anyway).</summary>
        public bool OverCap { get; private set; }
        /// <summary>The network the segments were taken from (the caller's shape hash), so the worker can refuse a stale layout.</summary>
        public ulong NetworkHash { get; private set; }
        /// <summary>The trails' count, in the input's order.</summary>
        public int Trails { get; private set; }

        /// <summary>Each block's 8 m cell index (j × width + i), ascending.</summary>
        public int[] BlockCell { get; private set; }
        /// <summary>Per fine cell (block, then rows south to north, then west to east): the owning trail, or −1.</summary>
        public short[] Owner { get; private set; }
        /// <summary>Per fine cell: mm along the owner's centreline from its head (0 off-trail).</summary>
        public int[] AlongMm { get; private set; }
        /// <summary>Per fine cell: its lane, 0 at the left edge looking downhill from the head, to 7 (0 off-trail).</summary>
        public byte[] Lane { get; private set; }
        /// <summary>Per fine cell: the network edge of the owner's segment there, or −1.</summary>
        public int[] Edge { get; private set; }
        /// <summary>Per fine cell: its signed offset from the owner's centreline, mm, positive to the left looking downhill
        /// (SN-20 v3's skiable line reads each row across the trail by it; 0 off-trail).</summary>
        public int[] LateralMm { get; private set; }
        /// <summary>Fine cells each trail owns.</summary>
        public int[] TrailCells { get; private set; }
        /// <summary>Per trail: groomed nightly (SN-22 v3's default for a run; false for a glade or zone).</summary>
        public bool[] TrailGroomed { get; private set; }
        /// <summary>Per trail: its stable id (<see cref="TrailSnowInput.Id"/>).</summary>
        public ulong[] TrailId { get; private set; }
        /// <summary>BB126: per trail, the painted run that makes up most of it (its own id for a whole run). Not in
        /// <see cref="Hash"/>. A trail that changed its id through an edit, or a night saved before trails had their own
        /// ids, is matched to its old state by this.</summary>
        public ulong[] TrailMainRun { get; private set; }
        /// <summary>BB126: per trail, the painted run it starts on (its own id for a whole run). Not in <see cref="Hash"/>.</summary>
        public ulong[] TrailHeadRun { get; private set; }
        /// <summary>Per trail: graded (<see cref="TrailSnowInput.Graded"/>).</summary>
        public bool[] TrailGraded { get; private set; }
        /// <summary>Per trail: its mean width, mm (<see cref="TrailSnowInput.WidthMm"/>; task 4.08 B2a, SN-17 v3's width share).
        /// Not in <see cref="Hash"/>: the lanes it sets already are.</summary>
        public int[] TrailWidthMm { get; private set; }
        /// <summary>Per fine cell: the owner's downhill direction there (its centreline from DirectionReachMm before to as far
        /// after), a unit vector in thousandths (task 4.08 plan v9, SN-17 v4: moguls grow by the pitch along the trail, so a
        /// traverse stays smooth; 0, 0 off-trail). Not in <see cref="Hash"/>: the centreline it comes from already is.</summary>
        public short[] DirX { get; private set; }
        public short[] DirY { get; private set; }
        /// <summary>How far before and after a cell its direction is read along the centreline, mm.</summary>
        public const int DirectionReachMm = 10_000;

        public int Blocks => BlockCell.Length;
        public int FineCells => Owner.Length;

        /// <summary>The block on an 8 m cell, or −1.</summary>
        public int BlockOf(int cell)
        {
            int b = Array.BinarySearch(BlockCell, cell);
            return b >= 0 ? b : -1;
        }

        /// <summary>The fine cell's centre, design mm.</summary>
        public void CentreMm(int fine, out long x, out long y)
        {
            int b = fine / BlockCells, k = fine - b * BlockCells;
            int cell = BlockCell[b], ci = cell % GridWidth, cj = cell / GridWidth;
            int fi = k % PerSide, fj = k / PerSide;
            long s = FineMetres * 1000L;
            x = OriginXMm + (long)ci * CellMm + fi * s + s / 2;
            y = OriginYMm + (long)cj * CellMm + fj * s + s / 2;
        }

        ulong _hash;

        /// <summary>A hash of everything the worker reads (the same trails, the same hash). Worked out once: a layout never
        /// changes after it's built (a race between threads works out the same number).</summary>
        public ulong Hash()
        {
            if (_hash != 0) return _hash;
            ulong h = 14695981039346656037UL;
            void Mix(long v) { unchecked { for (int i = 0; i < 8; i++) { h ^= (byte)(v >> (8 * i)); h *= 1099511628211UL; } } }
            Mix(FineMetres); Mix(GridWidth); Mix(GridHeight); Mix(OriginXMm); Mix(OriginYMm); Mix((long)NetworkHash);
            foreach (int c in BlockCell) Mix(c);
            foreach (bool g in TrailGroomed) Mix(g ? 1 : 0);
            foreach (ulong id in TrailId) Mix((long)id);
            foreach (bool g in TrailGraded) Mix(g ? 1 : 0);
            for (int i = 0; i < Owner.Length; i++) { Mix(Owner[i]); Mix(AlongMm[i]); Mix(Lane[i]); Mix(Edge[i]); Mix(LateralMm[i]); }
            if (h == 0) h = 1;
            _hash = h;
            return h;
        }

        /// <summary>
        /// Lays the fine field over <paramref name="trails"/> on the 8 m grid (<paramref name="gridWidth"/> ×
        /// <paramref name="gridHeight"/> cells from the south-west corner at the origin, design mm). The fine size is
        /// the finest of 1, 2 and 4 m whose cells fit <paramref name="fineCellCap"/>. <paramref name="extraCells"/> (task 4.16,
        /// the guns' aprons): more 8 m cells to split, owned by no trail; none gives the same layout byte for byte.
        /// </summary>
        public static TrailSnowLayout Build(int gridWidth, int gridHeight, long originXMm, long originYMm,
            IReadOnlyList<TrailSnowInput> trails, int fineCellCap, ulong networkHash = 0, IReadOnlyList<int> extraCells = null)
        {
            if (gridWidth <= 0 || gridHeight <= 0) throw new ArgumentException("An empty grid.");
            int n = trails?.Count ?? 0;
            if (n > short.MaxValue) throw new ArgumentException("Too many trails.");
            var L = new TrailSnowLayout
            {
                GridWidth = gridWidth, GridHeight = gridHeight, OriginXMm = originXMm, OriginYMm = originYMm,
                NetworkHash = networkHash, Trails = n,
            };

            // 1. The 8 m cells each trail's mask touches (by its cells' centres), as (cell, trail) pairs.
            var stamp = new int[gridWidth * gridHeight];
            for (int i = 0; i < stamp.Length; i++) stamp[i] = -1;
            var pairs = new List<long>();
            for (int t = 0; t < n; t++)
            {
                var m = trails[t].Mask;
                if (m == null || m.IsEmpty) continue;
                for (int j = m.Row0; j < m.RowEnd; j++)
                {
                    long cj = FloorDiv((long)j * TrailMask.CellMm - originYMm, CellMm);
                    if (cj < 0 || cj >= gridHeight) continue;
                    var r = m.Row(j);
                    for (int k = 0; k < r.Count; k += 2)
                    {
                        long ci0 = Math.Max(0, FloorDiv((long)r[k] * TrailMask.CellMm - originXMm, CellMm));
                        long ci1 = Math.Min(gridWidth - 1, FloorDiv((long)(r[k + 1] - 1) * TrailMask.CellMm - originXMm, CellMm));
                        for (long ci = ci0; ci <= ci1; ci++)
                        {
                            int cell = (int)(cj * gridWidth + ci);
                            if (stamp[cell] == t) continue;
                            stamp[cell] = t;
                            pairs.Add(((long)cell << 16) | (uint)t);
                        }
                    }
                }
            }
            pairs.Sort();
            var blocks = new List<int>();
            foreach (long p in pairs) { int c = (int)(p >> 16); if (blocks.Count == 0 || blocks[blocks.Count - 1] != c) blocks.Add(c); }
            if (extraCells != null && extraCells.Count > 0)
            {
                // Task 4.16: the aprons join the trails' cells, sorted, each once (a cell with no trail gets no owner below).
                foreach (int c in extraCells) if (c >= 0 && c < gridWidth * gridHeight) blocks.Add(c);
                blocks.Sort();
                int m = 0;
                for (int k = 0; k < blocks.Count; k++) if (m == 0 || blocks[m - 1] != blocks[k]) blocks[m++] = blocks[k];
                blocks.RemoveRange(m, blocks.Count - m);
            }
            L.BlockCell = blocks.ToArray();

            // 2. One fine size for the whole resort.
            L.FineMetres = 4; L.OverCap = true;
            foreach (int s in new[] { 1, 2, 4 })
            {
                long cells = (long)blocks.Count * (8 / s) * (8 / s);
                if (cells <= fineCellCap) { L.FineMetres = s; L.OverCap = false; break; }
            }
            L.PerSide = 8 / L.FineMetres;
            int per = L.PerSide, bc = per * per, total = blocks.Count * bc;
            L.Owner = new short[total]; L.AlongMm = new int[total]; L.Lane = new byte[total]; L.Edge = new int[total];
            L.LateralMm = new int[total];
            L.DirX = new short[total]; L.DirY = new short[total];
            L.TrailCells = new int[n];
            L.TrailGroomed = new bool[n];
            L.TrailId = new ulong[n];
            L.TrailGraded = new bool[n];
            L.TrailWidthMm = new int[n];
            for (int t = 0; t < n; t++)
            {
                L.TrailGroomed[t] = !trails[t].NeverGroom; L.TrailId[t] = trails[t].Id; L.TrailGraded[t] = trails[t].Graded;
                L.TrailWidthMm[t] = trails[t].WidthMm;
            }
            L.TrailMainRun = L.TrailId; L.TrailHeadRun = L.TrailId;
            for (int i = 0; i < total; i++) { L.Owner[i] = -1; L.Edge[i] = -1; }

            // 3. Each trail's segments: lengths and where each starts along the line.
            var lines = new Line[n];
            for (int t = 0; t < n; t++) lines[t] = new Line(trails[t]);

            // 4. Per block: the trails on it and the segments of each that can be nearest; then every fine cell.
            var joins = new Joins(trails, lines);
            var cand = new List<int>();
            var candStart = new List<int>();
            var onBlock = new List<int>();
            long fs = L.FineMetres * 1000L;
            int pi = 0;
            for (int b = 0; b < blocks.Count; b++)
            {
                int cell = blocks[b], ci = cell % gridWidth, cj = cell / gridWidth;
                long bx = originXMm + (long)ci * CellMm, by = originYMm + (long)cj * CellMm;
                onBlock.Clear(); cand.Clear(); candStart.Clear();
                while (pi < pairs.Count && (int)(pairs[pi] >> 16) == cell)
                {
                    int t = (int)(pairs[pi] & 0xFFFF);
                    onBlock.Add(t);
                    candStart.Add(cand.Count);
                    lines[t].Candidates(bx + CellMm / 2, by + CellMm / 2, cand);
                    pi++;
                }
                candStart.Add(cand.Count);
                for (int k = 0; k < bc; k++)
                {
                    int fi = k % per, fj = k / per;
                    long x = bx + fi * fs + fs / 2, y = by + fj * fs + fs / 2;
                    int best = -1; long bestD = long.MaxValue, bestAlong = 0, bestLat = 0;
                    for (int o = 0; o < onBlock.Count; o++)
                    {
                        int t = onBlock[o];
                        if (!ContainsMm(trails[t].Mask, x, y)) continue;
                        // Task 4.38 (SN-39): which of two trails owns the ground they share; a tie, the nearer centreline.
                        int c = best < 0 ? -1 : joins.Contest(t, best);
                        if (c > 0) continue;
                        lines[t].Nearest(x, y, cand, candStart[o], candStart[o + 1], out long d, out long along, out long lat);
                        if (c < 0 || d < bestD) { bestD = d; best = t; bestAlong = along; bestLat = lat; }
                    }
                    if (best < 0) continue;
                    int f = b * bc + k;
                    L.Owner[f] = (short)best;
                    L.AlongMm[f] = (int)Math.Min(int.MaxValue, bestAlong);
                    L.Lane[f] = LaneOf(bestLat, trails[best].WidthMm);
                    L.LateralMm[f] = (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, bestLat));
                    L.Edge[f] = lines[best].EdgeAt(bestAlong);
                    lines[best].DirectionAt(bestAlong, out short dx, out short dy);
                    L.DirX[f] = dx; L.DirY[f] = dy;
                    L.TrailCells[best]++;
                }
            }
            return L;
        }

        /// <summary>
        /// BB126 (grooming per trail): the same field with its cells handed to the player's trails. This layout was built
        /// over the painted runs; each cell goes to the trail its network edge belongs to (<paramref name="edgeUnit"/>,
        /// an index into the new trails, −1 for none) and its distance along becomes the trail's, by
        /// <paramref name="edgeShiftMm"/> (where the edge starts along the trail less where it starts along the run).
        /// The geometry (blocks, lanes, offsets, directions, edges) is shared, not copied.
        /// </summary>
        public TrailSnowLayout ByUnits(ulong[] unitId, ulong[] mainRun, ulong[] headRun, bool[] neverGroom, bool[] graded, int[] widthMm,
                                       int[] edgeUnit, int[] edgeShiftMm, ulong networkHash)
        {
            int n = unitId.Length;
            if (n > short.MaxValue) throw new ArgumentException("Too many trails.");
            var L = new TrailSnowLayout
            {
                GridWidth = GridWidth, GridHeight = GridHeight, OriginXMm = OriginXMm, OriginYMm = OriginYMm,
                NetworkHash = networkHash, Trails = n, FineMetres = FineMetres, PerSide = PerSide, OverCap = OverCap,
                BlockCell = BlockCell, Lane = Lane, Edge = Edge, LateralMm = LateralMm, DirX = DirX, DirY = DirY,
                Owner = new short[Owner.Length], AlongMm = new int[Owner.Length],
                TrailCells = new int[n], TrailGroomed = new bool[n], TrailId = (ulong[])unitId.Clone(), TrailMainRun = (ulong[])mainRun.Clone(), TrailHeadRun = (ulong[])headRun.Clone(),
                TrailGraded = (bool[])graded.Clone(), TrailWidthMm = (int[])widthMm.Clone(),
            };
            for (int t = 0; t < n; t++) L.TrailGroomed[t] = !neverGroom[t];
            for (int f = 0; f < Owner.Length; f++)
            {
                int e = Edge[f];
                int u = Owner[f] >= 0 && e >= 0 && e < edgeUnit.Length ? edgeUnit[e] : -1;
                if (u < 0) { L.Owner[f] = -1; continue; }
                L.Owner[f] = (short)u;
                L.AlongMm[f] = (int)Math.Max(0, Math.Min(int.MaxValue, (long)AlongMm[f] + edgeShiftMm[e]));
                L.TrailCells[u]++;
            }
            return L;
        }

        /// <summary>
        /// BB126: where each old per-trail row goes in this layout (−1: its trail is gone). By id first. A row left over
        /// then goes to a trail left over that starts on the same painted run, then to one mostly made of the same run,
        /// so an edit that gives a trail a new id (a join, a trail shaped or unshaped) keeps its state. The old rows'
        /// runs may be null or stale (a saved night): the old ids then stand in, which is right for a night saved when
        /// runs were the trails.
        /// </summary>
        public int[] RowsFrom(ulong[] oldIds, ulong[] oldHead, ulong[] oldMain)
        {
            var map = new int[oldIds.Length];
            var taken = new bool[Trails];
            for (int o = 0; o < oldIds.Length; o++)
            {
                map[o] = Array.IndexOf(TrailId, oldIds[o]);
                if (map[o] >= 0) taken[map[o]] = true;
            }
            for (int pass = 0; pass < 2; pass++)
            {
                var was = pass == 0 ? oldHead : oldMain;
                var now = pass == 0 ? TrailHeadRun : TrailMainRun;
                for (int o = 0; o < oldIds.Length; o++)
                {
                    if (map[o] >= 0) continue;
                    ulong run = was != null && was.Length == oldIds.Length ? was[o] : oldIds[o];
                    for (int t = 0; t < Trails; t++)
                        if (!taken[t] && (now[t] == run || now[t] == oldIds[o])) { map[o] = t; taken[t] = true; break; }
                }
            }
            return map;
        }

        /// <summary>The lane of a signed offset from the centreline (mm, positive to the left): 0 at the left edge, 7 at the right.</summary>
        public static byte LaneOf(long lateralMm, int widthMm)
        {
            long half = Math.Max(1, widthMm / 2);
            long lane = FloorDiv((half - lateralMm) * Lanes, 2 * half);
            return (byte)Math.Max(0, Math.Min(Lanes - 1, lane));
        }

        static bool ContainsMm(TrailMask m, long x, long y)
            => m.Contains((int)FloorDiv(x + TrailMask.CellMm / 2, TrailMask.CellMm), (int)FloorDiv(y + TrailMask.CellMm / 2, TrailMask.CellMm));

        static long FloorDiv(long a, long b) { long q = a / b; return (a % b != 0 && (a < 0) != (b < 0)) ? q - 1 : q; }

        /// <summary>The integer square root (floor).</summary>
        public static long ISqrt(long v)
        {
            if (v <= 0) return 0;
            long r = (long)Math.Sqrt(v);
            while (r * r > v) r--;
            while ((r + 1) * (r + 1) <= v) r++;
            return r;
        }

        /// <summary>How far in from each end a trail's line is read for "ends in the other trail" (SN-39): its width, and
        /// never under this.</summary>
        public const int JoinEndReachMinMm = 8_000;
        const int JoinEndStepMm = 2_000;

        /// <summary>
        /// Task 4.38, SN-39 (owner 2026-12-17): which of two overlapping trails owns the ground they share.
        /// 1. A glade or zone (never groomed) gives way to a run.
        /// 2. At a merge, a split or a T-junction (one trail ends in the other, the other carries on), the trail that
        ///    carries on owns it ("the trail parallel to the camera should own the swatch ... not the merging trail").
        /// 3. Where both end there (two trails leaving one lift top), the one falling more steeply at that end: it runs
        ///    straighter down the fall line.
        /// 4. Where both cross straight through, and after 3, the easier posted rating ("a green cat track should be
        ///    groomed across a black diamond").
        /// 5. Then <see cref="TrailSnowInput.OverlapRank"/>; a tie goes to the nearer centreline, cell by cell.
        /// A trail ends in another where its line, within its width (and at least <see cref="JoinEndReachMinMm"/>) of
        /// either end, enters the other's mask. Worked out once a pair, in a fixed order.
        /// </summary>
        sealed class Joins
        {
            readonly IReadOnlyList<TrailSnowInput> _t;
            readonly Line[] _lines;
            readonly Dictionary<long, int> _ends = new Dictionary<long, int>();

            public Joins(IReadOnlyList<TrailSnowInput> trails, Line[] lines) { _t = trails; _lines = lines; }

            /// <summary>−1: <paramref name="a"/> owns the shared ground; 1: <paramref name="b"/> does; 0: a tie.</summary>
            public int Contest(int a, int b)
            {
                TrailSnowInput A = _t[a], B = _t[b];
                if (A.Ranked && B.Ranked)
                {
                    if (A.NeverGroom != B.NeverGroom) return A.NeverGroom ? 1 : -1;
                    int ea = EndsIn(a, b), eb = EndsIn(b, a);
                    if ((ea != 0) != (eb != 0)) return ea != 0 ? 1 : -1;
                    if (ea != 0)
                    {
                        int fa = Fall(A, ea), fb = Fall(B, eb);
                        if (fa != fb) return fa > fb ? -1 : 1;
                    }
                    if (A.RatingRank != B.RatingRank) return A.RatingRank < B.RatingRank ? -1 : 1;
                }
                if (A.OverlapRank != B.OverlapRank) return A.OverlapRank < B.OverlapRank ? -1 : 1;
                return 0;
            }

            static int Fall(TrailSnowInput t, int ends) =>
                Math.Max((ends & 1) != 0 ? t.HeadFallPermille : int.MinValue, (ends & 2) != 0 ? t.TailFallPermille : int.MinValue);

            /// <summary>Bit 0: <paramref name="a"/>'s head end lies in <paramref name="b"/>'s mask; bit 1: its tail end.</summary>
            public int EndsIn(int a, int b)
            {
                long key = (long)a << 20 | (uint)b;
                if (_ends.TryGetValue(key, out int v)) return v;
                var line = _lines[a];
                var mask = _t[b].Mask;
                long len = line.Length, reach = Math.Min(len, Math.Max(JoinEndReachMinMm, (long)_t[a].WidthMm));
                v = 0;
                for (long s = 0; s <= reach && (v & 1) == 0; s += JoinEndStepMm)
                {
                    line.PointAt(s, out long x, out long y);
                    if (mask != null && ContainsMm(mask, x, y)) v |= 1;
                }
                for (long s = 0; s <= reach && (v & 2) == 0; s += JoinEndStepMm)
                {
                    line.PointAt(len - s, out long x, out long y);
                    if (mask != null && ContainsMm(mask, x, y)) v |= 2;
                }
                _ends[key] = v;
                return v;
            }
        }

        /// <summary>A trail's centreline as integer segments.</summary>
        sealed class Line
        {
            readonly long[] _x, _y, _len, _len2, _start;
            readonly int[] _segStart, _segEdge;
            readonly int _count;   // segments (at least one; a lone point is a segment of length 0)

            public Line(TrailSnowInput t)
            {
                int pts = Math.Min(t.LineXMm?.Length ?? 0, t.LineYMm?.Length ?? 0);
                if (pts == 0) { _x = new long[] { 0, 0 }; _y = new long[] { 0, 0 }; }
                else if (pts == 1) { _x = new long[] { t.LineXMm[0], t.LineXMm[0] }; _y = new long[] { t.LineYMm[0], t.LineYMm[0] }; }
                else { _x = new long[pts]; _y = new long[pts]; for (int i = 0; i < pts; i++) { _x[i] = t.LineXMm[i]; _y[i] = t.LineYMm[i]; } }
                _count = _x.Length - 1;
                _len = new long[_count]; _len2 = new long[_count]; _start = new long[_count];
                long run = 0;
                for (int k = 0; k < _count; k++)
                {
                    long dx = _x[k + 1] - _x[k], dy = _y[k + 1] - _y[k];
                    _len2[k] = dx * dx + dy * dy; _len[k] = ISqrt(_len2[k]); _start[k] = run; run += _len[k];
                }
                _segStart = t.SegmentStartMm ?? Array.Empty<int>();
                _segEdge = t.SegmentEdge ?? Array.Empty<int>();
            }

            /// <summary>Adds the segments that can be nearest to some point of the block centred here.</summary>
            public void Candidates(long cx, long cy, List<int> into)
            {
                long min = long.MaxValue;
                for (int k = 0; k < _count; k++) { Distance(k, cx, cy, out long d, out _, out _); if (d < min) min = d; }
                long reach = min + 2 * HalfDiagonalMm;
                for (int k = 0; k < _count; k++) { Distance(k, cx, cy, out long d, out _, out _); if (d <= reach) into.Add(k); }
            }

            /// <summary>The nearest point among the candidate segments: its distance, along (from the head) and signed offset (left +).</summary>
            public void Nearest(long px, long py, List<int> cand, int from, int to, out long dist, out long along, out long lateral)
            {
                dist = long.MaxValue; along = 0; lateral = 0;
                for (int c = from; c < to; c++)
                {
                    int k = cand[c];
                    Distance(k, px, py, out long d, out long a, out long l);
                    if (d < dist) { dist = d; along = _start[k] + a; lateral = l; }
                }
            }

            void Distance(int k, long px, long py, out long dist, out long along, out long lateral)
            {
                long ax = _x[k], ay = _y[k], dx = _x[k + 1] - ax, dy = _y[k + 1] - ay;
                long wx = px - ax, wy = py - ay, len2 = _len2[k], len = _len[k];
                if (len2 == 0) { dist = ISqrt(wx * wx + wy * wy); along = 0; lateral = 0; return; }
                long dot = wx * dx + wy * dy, cross = dx * wy - dy * wx;
                lateral = cross / len;
                if (dot <= 0) { dist = ISqrt(wx * wx + wy * wy); along = 0; }
                else if (dot >= len2) { long ex = px - _x[k + 1], ey = py - _y[k + 1]; dist = ISqrt(ex * ex + ey * ey); along = len; }
                else { dist = Math.Abs(cross) / len; along = dot / len; }
            }

            /// <summary>The line's length, mm.</summary>
            public long Length => _start[_count - 1] + _len[_count - 1];

            /// <summary>The point <paramref name="along"/> mm from the head (clamped to the line), mm.</summary>
            public void PointAt(long along, out long x, out long y)
            {
                long total = _start[_count - 1] + _len[_count - 1];
                along = Math.Max(0, Math.Min(total, along));
                int lo = 0, hi = _count - 1;
                while (lo < hi) { int mid = (lo + hi + 1) / 2; if (_start[mid] <= along) lo = mid; else hi = mid - 1; }
                long l = _len[lo], t = along - _start[lo];
                x = l > 0 ? _x[lo] + (_x[lo + 1] - _x[lo]) * t / l : _x[lo];
                y = l > 0 ? _y[lo] + (_y[lo + 1] - _y[lo]) * t / l : _y[lo];
            }

            /// <summary>The line's direction at <paramref name="along"/>: from DirectionReachMm before to as far after, a unit
            /// vector in thousandths (0, 0 for a line of no length).</summary>
            public void DirectionAt(long along, out short dx, out short dy)
            {
                PointAt(along - DirectionReachMm, out long x0, out long y0);
                PointAt(along + DirectionReachMm, out long x1, out long y1);
                long vx = x1 - x0, vy = y1 - y0, len = ISqrt(vx * vx + vy * vy);
                if (len <= 0) { dx = 0; dy = 0; return; }
                dx = (short)(vx * 1000 / len); dy = (short)(vy * 1000 / len);
            }

            /// <summary>The network edge of the segment at this distance along the line (the first before its start), or −1.</summary>
            public int EdgeAt(long along)
            {
                int n = Math.Min(_segStart.Length, _segEdge.Length);
                if (n == 0) return -1;
                int lo = 0, hi = n - 1;
                while (lo < hi) { int mid = (lo + hi + 1) / 2; if (_segStart[mid] <= along) lo = mid; else hi = mid - 1; }
                return _segEdge[lo];
            }
        }
    }
}
