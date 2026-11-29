using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Edits;

namespace MountainPlanner.Domain.Design
{
    /// <summary>
    /// The numbers behind the look of built trails (task 07, SK3; the terrain shader's trail map), per lattice point
    /// round the built trails: the footprint's cover, the height change (edited minus natural), graded or not, the offset
    /// across the nearest trail and the edited ground's slope across it. Display data, never stored and never read by a rule.
    /// Task P3-11: it keeps its fields between updates and works out again only the points an update can have changed
    /// (the trails that changed, old place and new, and the ground that moved), each point exactly as a whole redraw
    /// would; each trail is located only over its own reach.
    /// Task 4.01 (TL24): the fields are kept in <see cref="Chunk"/>s, one per 64 m lattice tile a trail reaches, wherever the
    /// trails are, so a resort of any size has all its trails drawn (the old single window stopped 2048 points from its
    /// north-west corner). A point outside every chunk is zero: no trail reaches it.
    /// Task 4.08 B2a (p4-08-findings R5, R9; plan v12): the ribbon the moguls are laid on, a table of its own on the lattice's
    /// even points (<see cref="RibbonStep"/> m apart: every number in it is smooth over metres, and at 1 m with the trail's
    /// own points it cost 160 MB for 20 trails, findings W2). Per point, the moguls counted down the nearest trail from its
    /// head (<see cref="Chunk.Rows"/>, continuous round every bend: within a stretch of the centreline the share along it runs
    /// between the two ends' bisectors, so the rows meet where two stretches do), at a spacing set by the natural ground's
    /// pitch along the centreline (a row a skier's turn, <see cref="MogulRowShare"/> × <see cref="MogulSpacing"/>, the table's
    /// nearest neighbours' distance, plan v9 decision 2, 8 m at 25 % closing to 4.25 m at 100 %, the pitch over ±5 m; plan v10,
    /// owner 2026-11-27: "real size"), smoothed over ±<see cref="MogulSmoothReach"/> and integrated down the trail, so the
    /// spacing follows each pitch and the rows never shear; the skiers' lanes counted across the trail
    /// (<see cref="Chunk.Lanes"/>: the offset over <see cref="MogulAcrossShare"/> × the rows' spacing, O-MR3, so every mogul
    /// keeps its shape on every pitch, plan v10 review P5); the trail's own seed for the tile (<see cref="Chunk.Seed"/>, MR4;
    /// 0 where no ribbon is laid); and, packed (<see cref="Chunk.Packed"/>, <see cref="PackRibbon"/>): how far the ribbon
    /// holds (0 where two trails' ground meets, inside a bend tighter than the point's offset, past the trail's ends and
    /// wherever the rows or lanes aren't continuous over the cells round the point, rising to 1 over about 3 m), the distance
    /// to the painted edge (m; owner 2026-11-27: "clip every mogul that isn't able to fully fit": the shader keeps or drops
    /// each mogul whole by it at the mogul's centre), the rows' spacing (m) and the pitch the ribbon smooths. The ribbon's
    /// numbers also run past the painted edge, as far as the trail is located, with no hold, so the shader's blend of a cell
    /// never mixes a trail's rows with zeros (review R3). The trail's own points (footprint, offset, change, slope) are as
    /// they were before the moguls.
    /// </summary>
    public sealed class TrailSurface
    {
        /// <summary>Points a chunk side (one lattice tile).</summary>
        public const int Side = EditTileKey.Side;
        /// <summary>The ribbon's lattice: every <see cref="RibbonStep"/>th point each way, <see cref="RibbonSide"/> a chunk side.</summary>
        public const int RibbonStep = 2, RibbonSide = Side / RibbonStep;

        /// <summary>A built trail as the look draws it: its automatic centreline (x, y pairs), reach, footprint and grading.</summary>
        public readonly struct Shape
        {
            public readonly Trail Trail;
            public readonly double[] Line;
            public readonly TrailFootprint Footprint;
            public readonly bool Graded;
            public double Half => Footprint.MaxClearance * 1.5 + 3;

            public Shape(Trail trail, double[] line, TrailFootprint footprint, bool graded)
            {
                Trail = trail;
                Line = line;
                Footprint = footprint;
                Graded = graded;
            }
        }

        /// <summary>A block of lattice points, inclusive (columns east, rows south).</summary>
        public readonly struct Block
        {
            public readonly int I0, J0, I1, J1;
            public Block(int i0, int j0, int i1, int j1) { I0 = i0; J0 = j0; I1 = i1; J1 = j1; }
            public bool IsEmpty => I1 < I0 || J1 < J0;
            public Block Grown(int by) => new Block(I0 - by, J0 - by, I1 + by, J1 + by);
            public Block Meet(Block o) => new Block(Math.Max(I0, o.I0), Math.Max(J0, o.J0), Math.Min(I1, o.I1), Math.Min(J1, o.J1));
            public Block Join(Block o) => IsEmpty ? o : o.IsEmpty ? this : new Block(Math.Min(I0, o.I0), Math.Min(J0, o.J0), Math.Max(I1, o.I1), Math.Max(J1, o.J1));
            public static Block Of(EditTileKey key) => new Block(key.FirstColumn, key.FirstRow, key.FirstColumn + Side - 1, key.FirstRow + Side - 1);
            public override string ToString() => $"[{I0}..{I1}] x [{J0}..{J1}]";
        }

        /// <summary>One lattice tile's fields, <see cref="Side"/> × <see cref="Side"/>, rows from the north.</summary>
        public sealed class Chunk
        {
            public readonly EditTileKey Key;
            public readonly float[] Foot = new float[Side * Side], Change = new float[Side * Side], Graded = new float[Side * Side],
                                    Offset = new float[Side * Side], Across = new float[Side * Side];
            /// <summary>Task 4.08 B2a (plan v12): the mogul ribbon on the chunk's even points, <see cref="RibbonSide"/> ×
            /// <see cref="RibbonSide"/>, rows from the north: the moguls counted down the nearest trail and the lanes counted
            /// across it (full floats: the moguls' places), the hold, edge distance, rows' spacing and pitch packed
            /// (<see cref="PackRibbon"/>), and the trail's seed for the mogul tile (0 where no ribbon is laid).</summary>
            public readonly float[] Rows = new float[RibbonSide * RibbonSide], Lanes = new float[RibbonSide * RibbonSide];
            public readonly uint[] Packed = new uint[RibbonSide * RibbonSide];
            public readonly ushort[] Seed = new ushort[RibbonSide * RibbonSide];
            // Whether a trail located the point (its nearest distance is set): the slope is worked out there too.
            internal readonly bool[] Near = new bool[Side * Side];
            public Chunk(EditTileKey key) => Key = key;
        }

        /// <summary>The chunks, by tile.</summary>
        public IReadOnlyDictionary<EditTileKey, Chunk> Chunks => _chunks;
        public int Count => _shapes.Count;

        /// <summary>The blocks of lattice points the last update worked out again, each inside one chunk.</summary>
        public IReadOnlyList<Block> Redrawn => _redrawn;
        /// <summary>Whether the last update added or removed chunks.</summary>
        public bool ChunksChanged { get; private set; }
        /// <summary>Lattice points the last update worked out again.</summary>
        public long PointsRedrawn { get; private set; }

        readonly Dictionary<EditTileKey, Chunk> _chunks = new Dictionary<EditTileKey, Chunk>();
        readonly List<Shape> _shapes = new List<Shape>();
        readonly List<Block> _redrawn = new List<Block>();
        // The nearest trail's distance while a block is located, and the next trail's (one chunk's points; not kept).
        readonly double[] _nearest = new double[Side * Side], _second = new double[Side * Side];
        // The ribbon while a block is located (one chunk's ribbon points; not kept): the nearest trail's distance at a point
        // outside every footprint (its numbers carried past the edge), and the hold, spacing and pitch before they're packed.
        readonly double[] _outside = new double[RibbonSide * RibbonSide];
        readonly float[] _hold = new float[RibbonSide * RibbonSide], _spacing = new float[RibbonSide * RibbonSide], _pitch = new float[RibbonSide * RibbonSide];
        // The trail whose paint holds each ribbon point (its place in _shapes; the edge distance is to its paint's edge).
        readonly int[] _owner = new int[RibbonSide * RibbonSide];
        // One trail's ribbon over a block (reused: findings W9, no arrays a trail a block).
        readonly Ribbon.Located _swept = new Ribbon.Located();
        // Whether each ribbon point of a block, and of the ring round it, breaks the ribbon (Hold; not kept).
        readonly bool[] _broken = new bool[(RibbonSide + 2) * (RibbonSide + 2)];
        TerrainEdits _drawnOver;

        /// <summary>The point's fields: false (and zeros) away from every chunk.</summary>
        public bool TryAt(int column, int row, out Chunk chunk, out int index)
        {
            index = 0;
            if (!_chunks.TryGetValue(EditTileKey.Of(column, row), out chunk)) return false;
            index = (row - chunk.Key.FirstRow) * Side + column - chunk.Key.FirstColumn;
            return true;
        }

        /// <summary>The ribbon point at an even lattice column and row: false away from every chunk.</summary>
        public bool TryRibbon(int column, int row, out Chunk chunk, out int index)
        {
            index = 0;
            if (!_chunks.TryGetValue(EditTileKey.Of(column, row), out chunk)) return false;
            index = RibbonIndex(column - chunk.Key.FirstColumn, row - chunk.Key.FirstRow);
            return true;
        }

        // A chunk's ribbon point from its even column and row inside the chunk.
        static int RibbonIndex(int column, int row) => row / RibbonStep * RibbonSide + column / RibbonStep;

        /// <summary>The packed ribbon numbers' steps: the hold in 255ths, the edge distance in eighths of a metre (to 31.9 m),
        /// the rows' spacing from <see cref="RibbonSpacingFrom"/> m in 32nds (to 9.97 m) and the pitch in 200ths (to 1.275).
        /// The shader's twin: MountainTerrain.shader, TrailRibbonUnpack.</summary>
        public const float RibbonEdgeUnit = 0.125f, RibbonSpacingFrom = 2, RibbonSpacingUnit = 1f / 32, RibbonPitchUnit = 1f / 200;

        /// <summary>A ribbon point's hold (0-1), edge distance (m), rows' spacing (m) and pitch (a fraction), a byte each.</summary>
        public static uint PackRibbon(double hold, double edge, double spacing, double pitch) =>
            Byte(hold * 255) | Byte(edge / RibbonEdgeUnit) << 8 | Byte((spacing - RibbonSpacingFrom) / RibbonSpacingUnit) << 16 | Byte(pitch / RibbonPitchUnit) << 24;

        static uint Byte(double v) => v <= 0 ? 0u : v >= 255 ? 255u : (uint)(v + 0.5);

        public static float RibbonHold(uint packed) => (packed & 255) / 255f;
        public static float RibbonEdge(uint packed) => (packed >> 8 & 255) * RibbonEdgeUnit;
        public static float RibbonSpacing(uint packed) => RibbonSpacingFrom + (packed >> 16 & 255) * RibbonSpacingUnit;
        public static float RibbonPitch(uint packed) => (packed >> 24) * RibbonPitchUnit;

        /// <summary>The ribbon as the terrain shader reads it at a point: the blend of the cell's four ribbon points, the seed
        /// of the corner the ribbon holds most at, and the rows' and lanes' slopes over the cell (a metre east, a metre north),
        /// which give the moguls' directions and sizes on the ground with no screen derivatives (plan v12, the owner's
        /// "grab slope about the centerline").</summary>
        public struct RibbonRead
        {
            public float Rows, Lanes, Hold, Edge, Spacing, Pitch;
            public float RowsEast, RowsNorth, LanesEast, LanesNorth;
            public ushort Seed;
            /// <summary>Whether the cell is one ribbon carried on: the same trail's at all four points, its rows and lanes no
            /// more than <see cref="RibbonBreak"/> from the first's. Where it isn't, no mogul is drawn.</summary>
            public bool Whole;
        }

        /// <summary>The ribbon at a lattice column (east) and row (south), fractions between points; false where none of the
        /// cell's four points has a ribbon.</summary>
        public bool RibbonAt(double column, double row, out RibbonRead read)
        {
            read = default;
            int c = (int)Math.Floor(column / RibbonStep) * RibbonStep, r = (int)Math.Floor(row / RibbonStep) * RibbonStep;
            float fx = (float)((column - c) / RibbonStep), fy = (float)((row - r) / RibbonStep);
            Corner(c, r, out float ra, out float la, out uint pa, out ushort sa);
            Corner(c + RibbonStep, r, out float rb, out float lb, out uint pb, out ushort sb);
            Corner(c, r + RibbonStep, out float rc, out float lc, out uint pc, out ushort sc);
            Corner(c + RibbonStep, r + RibbonStep, out float rd, out float ld, out uint pd, out ushort sd);
            if ((sa | sb | sc | sd) == 0) return false;
            float Mix(float a, float b, float cc, float d) => (a + (b - a) * fx) * (1 - fy) + (cc + (d - cc) * fx) * fy;
            read.Rows = Mix(ra, rb, rc, rd);
            read.Lanes = Mix(la, lb, lc, ld);
            read.Hold = Mix(RibbonHold(pa), RibbonHold(pb), RibbonHold(pc), RibbonHold(pd));
            read.Edge = Mix(RibbonEdge(pa), RibbonEdge(pb), RibbonEdge(pc), RibbonEdge(pd));
            read.Spacing = Mix(RibbonSpacing(pa), RibbonSpacing(pb), RibbonSpacing(pc), RibbonSpacing(pd));
            read.Pitch = Mix(RibbonPitch(pa), RibbonPitch(pb), RibbonPitch(pc), RibbonPitch(pd));
            read.RowsEast = ((rb - ra) * (1 - fy) + (rd - rc) * fy) / RibbonStep;
            read.RowsNorth = -((rc - ra) * (1 - fx) + (rd - rb) * fx) / RibbonStep;   // rows run south
            read.LanesEast = ((lb - la) * (1 - fy) + (ld - lc) * fy) / RibbonStep;
            read.LanesNorth = -((lc - la) * (1 - fx) + (ld - lb) * fx) / RibbonStep;
            float ha = RibbonHold(pa) + 1e-3f * (1 - fx) * (1 - fy), hb = RibbonHold(pb) + 1e-3f * fx * (1 - fy);
            float hc = RibbonHold(pc) + 1e-3f * (1 - fx) * fy, hd = RibbonHold(pd) + 1e-3f * fx * fy;
            read.Seed = ha >= Math.Max(hb, Math.Max(hc, hd)) ? sa : hb >= Math.Max(hc, hd) ? sb : hc >= hd ? sc : sd;
            read.Whole = sa != 0 && sb == sa && sc == sa && sd == sa
                         && Math.Max(Math.Max(Math.Abs(rb - ra), Math.Abs(rc - ra)), Math.Abs(rd - ra)) <= RibbonBreak
                         && Math.Max(Math.Max(Math.Abs(lb - la), Math.Abs(lc - la)), Math.Abs(ld - la)) <= RibbonBreak;
            return true;
        }

        void Corner(int column, int row, out float rows, out float lanes, out uint packed, out ushort seed)
        {
            rows = 0; lanes = 0; packed = 0; seed = 0;
            if (!TryRibbon(column, row, out var chunk, out int at)) return;
            rows = chunk.Rows[at]; lanes = chunk.Lanes[at]; packed = chunk.Packed[at]; seed = chunk.Seed[at];
        }

        /// <summary>
        /// Updates the fields for <paramref name="shapes"/> (the built trails with a centreline, in the design's order)
        /// over <paramref name="edited"/>. Returns false when there's nothing to show.
        /// </summary>
        public bool Update(IReadOnlyList<Shape> shapes, EditedHeights edited)
        {
            _redrawn.Clear();
            PointsRedrawn = 0;
            ChunksChanged = false;
            var lattice = edited.Lattice;
            if (shapes.Count == 0)
            {
                ChunksChanged = _chunks.Count != 0;
                _chunks.Clear();
                _shapes.Clear();
                _reach.Clear();
                _along.Clear();
                _ribbons.Clear();
                _drawnOver = edited.Edits;
                return false;
            }
            bool fresh = _drawnOver == null || _chunks.Count == 0 || !SameOrder(shapes);
            // Where the trails that changed reach, where they were and where they are, by lattice tile.
            var tiles = new HashSet<EditTileKey>();
            if (!fresh)
            {
                var before = new Dictionary<TrailId, Shape>(_shapes.Count);
                foreach (var s in _shapes) before[s.Trail.Id] = s;
                foreach (var s in shapes)
                {
                    if (before.TryGetValue(s.Trail.Id, out var was))
                    {
                        before.Remove(s.Trail.Id);
                        if (Same(was, s)) continue;
                        Reach(was, lattice, tiles);
                    }
                    Reach(s, lattice, tiles);
                }
                foreach (var gone in before.Values) Reach(gone, lattice, tiles);
                // And the ground that moved (a trail's, a lift's or a stroke's).
                foreach (var key in TerrainEdits.Changed(_drawnOver, edited.Edits)) tiles.Add(key);
            }
            // The chunks: every tile a trail reaches.
            var want = new HashSet<EditTileKey>();
            foreach (var s in shapes) want.UnionWith(ReachOf(s, lattice));
            var dirty = new Dictionary<EditTileKey, Block>();
            var stale = new List<EditTileKey>();
            foreach (var key in _chunks.Keys) if (!want.Contains(key)) stale.Add(key);
            foreach (var key in stale) _chunks.Remove(key);
            foreach (var key in want)
            {
                if (_chunks.ContainsKey(key)) continue;
                _chunks.Add(key, new Chunk(key));
                if (!fresh) dirty[key] = Block.Of(key);
            }
            ChunksChanged = stale.Count > 0 || dirty.Count > 0 || fresh;
            _shapes.Clear();
            _shapes.AddRange(shapes);
            _drawnOver = edited.Edits;
            Prune(shapes);
            if (fresh) foreach (var key in _chunks.Keys) dirty[key] = Block.Of(key);
            else
            {
                // Each tile 3 points round for the slope's ±2 m reads, and one more: the slope across a point reads the
                // offsets either side of it.
                foreach (var key in tiles)
                {
                    var b = Block.Of(key).Grown(4);
                    var a = EditTileKey.Of(b.I0, b.J0);
                    var z = EditTileKey.Of(b.I1, b.J1);
                    for (int r = a.Row; r <= z.Row; r++)
                        for (int c = a.Column; c <= z.Column; c++)
                        {
                            var k = new EditTileKey(c, r);
                            if (!_chunks.ContainsKey(k)) continue;
                            var part = b.Meet(Block.Of(k));
                            dirty[k] = dirty.TryGetValue(k, out var had) ? had.Join(part) : part;
                        }
                }
            }
            // Every block's trails first, then every block's ribbon hold (which reads the neighbours' rows and lanes) and
            // its change and slope (which read the neighbours' offsets).
            var order = new List<EditTileKey>(dirty.Keys);
            order.Sort();
            foreach (var key in order) Locate(_chunks[key], dirty[key], lattice, edited.Source);
            foreach (var key in order)
            {
                var b = dirty[key];
                Hold(_chunks[key], b);
                Shade(_chunks[key], b, edited);
                _redrawn.Add(b);
                PointsRedrawn += (long)(b.I1 - b.I0 + 1) * (b.J1 - b.J0 + 1);
            }
            return true;
        }

        void Prune(IReadOnlyList<Shape> shapes)
        {
            if (_reach.Count == 0) return;
            var now = new HashSet<double[]>();
            foreach (var s in shapes) now.Add(s.Line);
            var old = new List<double[]>();
            foreach (var k in _reach.Keys) if (!now.Contains(k)) old.Add(k);
            foreach (var k in old) { _reach.Remove(k); _along.Remove(k); _ribbons.Remove(k); }
        }

        // The lattice tiles a trail's look reaches: each centreline segment's box, widened by the reach it's located over.
        void Reach(Shape s, EditLattice lattice, HashSet<EditTileKey> into)
        {
            foreach (var key in ReachOf(s, lattice)) into.Add(key);
        }

        readonly Dictionary<double[], HashSet<EditTileKey>> _reach = new Dictionary<double[], HashSet<EditTileKey>>();
        readonly Dictionary<double[], double[]> _along = new Dictionary<double[], double[]>();

        HashSet<EditTileKey> ReachOf(Shape s, EditLattice lattice)
        {
            if (_reach.TryGetValue(s.Line, out var tiles)) return tiles;
            tiles = new HashSet<EditTileKey>();
            double reach = s.Half + 3;
            var line = s.Line;
            int n = line.Length / 2;
            for (int k = 0; k < n; k++)
            {
                int e = Math.Min(k + 1, n - 1);
                double ax = line[2 * k], ay = line[2 * k + 1], bx = line[2 * e], by = line[2 * e + 1];
                var box = new PointRect((int)Math.Floor(Math.Min(ax, bx) - reach - lattice.West), (int)Math.Floor(lattice.North - (Math.Max(ay, by) + reach)),
                                        (int)Math.Ceiling(Math.Max(ax, bx) + reach - lattice.West), (int)Math.Ceiling(lattice.North - (Math.Min(ay, by) - reach)));
                foreach (var key in box.TileKeys()) tiles.Add(key);
            }
            _reach[s.Line] = tiles;
            return tiles;
        }

        double[] AlongOf(Shape s)
        {
            if (_along.TryGetValue(s.Line, out var along)) return along;
            var line = s.Line;
            along = new double[line.Length / 2];
            for (int k = 1; k < along.Length; k++)
                along[k] = along[k - 1] + Math.Sqrt(Sq(line[2 * k] - line[2 * k - 2]) + Sq(line[2 * k + 1] - line[2 * k - 1]));
            _along[s.Line] = along;
            return along;
        }

        /// <summary>Whether a point (the lattice's coordinates, metres) is under the map: a trail reaches its tile.</summary>
        public bool Covers(EditLattice lattice, double x, double y) =>
            _chunks.ContainsKey(EditTileKey.Of((int)Math.Floor(x - lattice.West), (int)Math.Floor(lattice.North - y)));

        // The surviving trails keep their order (the nearest trail's tie goes to the first in the design's order).
        bool SameOrder(IReadOnlyList<Shape> shapes)
        {
            var now = new Dictionary<TrailId, int>(shapes.Count);
            for (int i = 0; i < shapes.Count; i++) now[shapes[i].Trail.Id] = i;
            int last = -1;
            foreach (var s in _shapes)
            {
                if (!now.TryGetValue(s.Trail.Id, out int at)) continue;
                if (at < last) return false;
                last = at;
            }
            return true;
        }

        static bool Same(Shape a, Shape b)
        {
            if (a.Graded != b.Graded || a.Footprint.MaxClearance != b.Footprint.MaxClearance) return false;
            if (!ReferenceEquals(a.Footprint, b.Footprint) && !a.Trail.Shape.Equals(b.Trail.Shape)) return false;
            if (ReferenceEquals(a.Line, b.Line)) return true;
            if (a.Line.Length != b.Line.Length) return false;
            for (int i = 0; i < a.Line.Length; i++) if (a.Line[i] != b.Line[i]) return false;
            return true;
        }

        // A trail's reach in lattice points: its centreline's box widened by the reach it's located over.
        static Block BoxOf(Shape s, EditLattice lattice)
        {
            double reach = s.Half + 2;
            double minX = double.MaxValue, maxX = double.MinValue, minY = double.MaxValue, maxY = double.MinValue;
            for (int i = 0; i < s.Line.Length; i += 2)
            {
                minX = Math.Min(minX, s.Line[i]); maxX = Math.Max(maxX, s.Line[i]);
                minY = Math.Min(minY, s.Line[i + 1]); maxY = Math.Max(maxY, s.Line[i + 1]);
            }
            return new Block((int)Math.Floor(minX - reach - 1 - lattice.West), (int)Math.Floor(lattice.North - (maxY + reach + 1)),
                             (int)Math.Ceiling(maxX + reach + 1 - lattice.West), (int)Math.Ceiling(lattice.North - (minY - reach - 1)));
        }

        // Every point of the block from scratch: each trail that reaches its chunk, in order. The trail's own fields at every
        // point; the ribbon's at the even ones.
        void Locate(Chunk chunk, Block b, EditLattice lattice, IHeightSource ground)
        {
            int fc = chunk.Key.FirstColumn, fr = chunk.Key.FirstRow;
            for (int r = b.J0; r <= b.J1; r++)
            {
                int row = (r - fr) * Side - fc;
                for (int c = b.I0; c <= b.I1; c++)
                {
                    int at = row + c;
                    chunk.Foot[at] = 0; chunk.Graded[at] = 0; chunk.Change[at] = 0; chunk.Offset[at] = 0; chunk.Across[at] = 0;
                    chunk.Near[at] = false;
                    _nearest[at] = double.MaxValue;
                    _second[at] = double.MaxValue;
                    if (((c | r) & 1) != 0) continue;
                    int at2 = RibbonIndex(c - fc, r - fr);
                    chunk.Rows[at2] = 0; chunk.Lanes[at2] = 0; chunk.Packed[at2] = 0; chunk.Seed[at2] = 0;
                    _outside[at2] = double.MaxValue;
                    _hold[at2] = 0; _spacing[at2] = 0; _pitch[at2] = 0;
                }
            }
            for (int si = 0; si < _shapes.Count; si++)
            {
                var s = _shapes[si];
                if (!ReachOf(s, lattice).Contains(chunk.Key)) continue;
                var part = b.Meet(BoxOf(s, lattice));
                if (part.IsEmpty) continue;
                var line = s.Line;
                double half = s.Half;
                var fp = s.Footprint;
                int lw = part.I1 - part.I0 + 1, lh = part.J1 - part.J0 + 1;
                var located = TrailGrader.Locate(line, AlongOf(s), lattice, part.I0, part.J0, lw, lh, 0, 0, half + 2);
                // The ribbon over the part's even points.
                int ec = part.I0 + (part.I0 & 1), er = part.J0 + (part.J0 & 1);
                int ew = ec > part.I1 ? 0 : (part.I1 - ec) / RibbonStep + 1, eh = er > part.J1 ? 0 : (part.J1 - er) / RibbonStep + 1;
                var ribbon = ew > 0 && eh > 0 ? RibbonOf(s, ground).Locate(lattice, ec, er, ew, eh, RibbonStep, half + 2, _swept) : null;
                ushort seed = SeedOf(s.Trail.Id);
                for (int lj = 0; lj < lh; lj++)
                    for (int li = 0; li < lw; li++)
                    {
                        int ri = lj * lw + li;
                        double d = located.Dist[ri];
                        if (d > half + 2) continue;
                        int pc = part.I0 + li, pr = part.J0 + lj, at = (pr - fr) * Side + pc - fc;
                        bool even = ((pc | pr) & 1) == 0;
                        int at2 = even ? RibbonIndex(pc - fc, pr - fr) : 0, rk = even ? (pr - er) / RibbonStep * ew + (pc - ec) / RibbonStep : 0;
                        bool laid = even && ribbon.Dist[rk] != double.MaxValue;
                        if (!fp.Contains(pc, pr) && !fp.Contains(pc - 1, pr - 1))
                        {
                            // Review R3: past the painted edge the nearest trail's ribbon runs on, with no hold and no edge
                            // distance, unless a trail's paint covers the point.
                            if (!laid || chunk.Near[at] || d >= _outside[at2]) continue;
                            _outside[at2] = d;
                            Lay(chunk, at2, ribbon, rk, located.Offset[ri], seed, 0);
                            continue;
                        }
                        // The painted footprint (islands included), fading over its last metre: the most any trail covers the
                        // point, so a later trail's paint edge never cuts a line through an earlier one (the review, 2026-10-20).
                        float cover = (float)Math.Max(0, Math.Min(1, fp.PointClearance(pc, pr)));
                        if (cover > chunk.Foot[at]) chunk.Foot[at] = cover;
                        if (s.Graded && cover > chunk.Graded[at]) chunk.Graded[at] = cover;
                        if (d >= _nearest[at]) { _second[at] = Math.Min(_second[at], d); continue; }
                        _second[at] = Math.Min(_second[at], _nearest[at]);
                        _nearest[at] = d;
                        chunk.Near[at] = true;
                        chunk.Offset[at] = (float)located.Offset[ri];
                        if (!even) continue;
                        _owner[at2] = si;
                        // The hold without the painted edge: the edge is a distance, each mogul kept or dropped whole by it at
                        // its own centre (the shader, MogulLight.Fit).
                        if (laid) Lay(chunk, at2, ribbon, rk, located.Offset[ri], seed, ribbon.Valid[rk]);
                        else { chunk.Rows[at2] = 0; chunk.Lanes[at2] = 0; chunk.Seed[at2] = 0; _hold[at2] = 0; _spacing[at2] = 0; _pitch[at2] = 0; }
                    }
            }
            for (int r = b.J0 + (b.J0 & 1); r <= b.J1; r += RibbonStep)
                for (int c = b.I0 + (b.I0 & 1); c <= b.I1; c += RibbonStep)
                {
                    int at = (r - fr) * Side + c - fc, at2 = RibbonIndex(c - fc, r - fr);
                    float hold = _hold[at2], edge = 0;
                    if (chunk.Near[at])
                    {
                        // Where two trails' ground meets, the rows of each fade out before the other's begin (R9: never sheared).
                        if (_second[at] != double.MaxValue)
                            hold *= (float)Clamp01((_second[at] - _nearest[at] - RibbonMeetMetres) / (2 * RibbonFadeMetres - RibbonMeetMetres));
                        // The distance to the edge of the paint that holds the point, the mean over the 3 × 3 lattice points round,
                        // so the 1 m raster's steps along a diagonal edge don't decide which moguls fit; outside the paint it
                        // stays 0. (Straight from the footprint, so a block's rim reads the same as its middle.)
                        var paint = _shapes[_owner[at2]].Footprint;
                        double sum = 0;
                        for (int dr = -1; dr <= 1; dr++)
                            for (int dc = -1; dc <= 1; dc++)
                                sum += paint.PointClearance(c + dc, r + dr);
                        edge = (float)(sum / 9);
                    }
                    chunk.Packed[at2] = PackRibbon(hold, edge, _spacing[at2], _pitch[at2]);
                }
        }

        // A trail's ribbon at a ribbon point: its rows, its lanes (the offset in lanes) and its seed; the rest waits to be packed.
        void Lay(Chunk chunk, int at2, Ribbon.Located ribbon, int rk, double offset, ushort seed, double hold)
        {
            chunk.Rows[at2] = (float)ribbon.Rows[rk];
            chunk.Lanes[at2] = (float)(offset / (MogulAcrossShare * ribbon.Spacing[rk]));
            chunk.Seed[at2] = seed;
            _hold[at2] = (float)hold;
            _spacing[at2] = (float)ribbon.Spacing[rk];
            _pitch[at2] = (float)ribbon.Pitch[rk];
        }

        /// <summary>Two ribbon points next to each other are one ribbon when they are the same trail's and their rows and lanes
        /// each differ by no more than this (a 2 m cell's diagonal crosses about one row and one lane of the closest spacing).</summary>
        public const float RibbonBreak = 1.75f;

        // Plan v12: the ribbon holds only where its rows and lanes are continuous over the cells round a point. The shader
        // blends each cell's four points, and a blend across two trails, across a hairpin's two legs or over the ribbon's rim
        // means nothing. A point with such a neighbour breaks the ribbon; it and the points next to it hold nothing, so every
        // such cell has no hold at any corner and the hold rises again over the next cell (no mogul is drawn across one).
        void Hold(Chunk chunk, Block b)
        {
            int fc = chunk.Key.FirstColumn, fr = chunk.Key.FirstRow;
            int c0 = b.I0 + (b.I0 & 1), r0 = b.J0 + (b.J0 & 1);
            if (c0 > b.I1 || r0 > b.J1) return;
            int w = (b.I1 - c0) / RibbonStep + 1, h = (b.J1 - r0) / RibbonStep + 1, bw = w + 2;
            bool any = false;
            for (int j = 0; j < h && !any; j++)
                for (int i = 0; i < w; i++)
                    if ((chunk.Packed[RibbonIndex(c0 + i * RibbonStep - fc, r0 + j * RibbonStep - fr)] & 255) != 0) { any = true; break; }
            if (!any) return;
            for (int j = -1; j <= h; j++)
                for (int i = -1; i <= w; i++)
                    _broken[(j + 1) * bw + i + 1] = Breaks(chunk, c0 + i * RibbonStep, r0 + j * RibbonStep);
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                {
                    int at2 = RibbonIndex(c0 + i * RibbonStep - fc, r0 + j * RibbonStep - fr);
                    if ((chunk.Packed[at2] & 255) == 0) continue;
                    bool broken = false;
                    for (int dj = 0; dj <= 2 && !broken; dj++)
                        for (int di = 0; di <= 2; di++)
                            if (_broken[(j + dj) * bw + i + di]) { broken = true; break; }
                    if (broken) chunk.Packed[at2] &= ~255u;
                }
        }

        // Whether the ribbon point at an even column and row has a neighbour that isn't the same ribbon carried on.
        bool Breaks(Chunk near, int c, int r)
        {
            if (!RibbonPoint(near, c, r, out float rows, out float lanes, out ushort seed) || seed == 0) return false;
            for (int dr = -RibbonStep; dr <= RibbonStep; dr += RibbonStep)
                for (int dc = -RibbonStep; dc <= RibbonStep; dc += RibbonStep)
                {
                    if (dc == 0 && dr == 0) continue;
                    if (!RibbonPoint(near, c + dc, r + dr, out float orows, out float olanes, out ushort oseed) || oseed != seed) return true;
                    if (Math.Abs(orows - rows) > RibbonBreak || Math.Abs(olanes - lanes) > RibbonBreak) return true;
                }
            return false;
        }

        // A ribbon point's rows, lanes and seed: straight from `near` when it is that chunk's, else from its own chunk.
        bool RibbonPoint(Chunk near, int c, int r, out float rows, out float lanes, out ushort seed)
        {
            int dc = c - near.Key.FirstColumn, dr = r - near.Key.FirstRow, at;
            var chunk = near;
            if (dc >= 0 && dc < Side && dr >= 0 && dr < Side) at = RibbonIndex(dc, dr);
            else if (!TryRibbon(c, r, out chunk, out at)) { rows = 0; lanes = 0; seed = 0; return false; }
            rows = chunk.Rows[at]; lanes = chunk.Lanes[at]; seed = chunk.Seed[at];
            return true;
        }

        /// <summary>Task 4.08 B2a (plan v9 decision 2, p4-08-findings MR3): a mature natural field's spacing down the trail (m)
        /// at each pitch (a fraction along the trail), between them in a line and held past the ends: 8 m at 25 % to 4.25 m at
        /// 100 % (real fields: 7-9 m at 25 %, 4-5 m at 80 %).</summary>
        public static readonly double[] MogulPitches = { 0.25, 0.35, 0.45, 0.60, 0.80, 1.00 };
        public static readonly double[] MogulSpacings = { 8.0, 6.5, 5.75, 5.25, 4.5, 4.25 };
        /// <summary>The skiers' lanes across the trail over the rows down it (owner 2026-11-27, O-MR3: between prototypes B,
        /// 1.0, and C, 0.8): a mogul sits in every second row of each lane, staggered lane by lane (MogulRelief).</summary>
        public const double MogulAcrossShare = 0.9;
        /// <summary>A row (a skier's turn) over the table's spacing (plan v10, "real size"): the table is the nearest moguls'
        /// distance, diagonal neighbours a lane across and a row down, so a row is 1 ÷ √(1 + 0.9²) of it.</summary>
        public const double MogulRowShare = 0.743;
        /// <summary>The rows and lanes follow the pitch smoothed this far either side (m; plan v10 review P5: alike, so a
        /// mogul's footprint never stretches where the pitch changes).</summary>
        public const double MogulSmoothReach = 10;
        /// <summary>The pitch along the centreline is taken over this far either side (m), so a steep pitch inside a gentle
        /// run gets its own spacing (MR3) and the lidar's metre steps don't.</summary>
        public const double MogulGradeReach = 5;
        /// <summary>The ribbon fades in over this far (m) from where it can't hold; within RibbonMeetMetres of the even split
        /// between two trails (in distance difference, about half of it on each side) it is 0.</summary>
        public const double RibbonFadeMetres = 3, RibbonMeetMetres = 1.5;

        /// <summary>The nearest moguls' distance (m) in a mature field at a pitch along the trail (a fraction).</summary>
        public static double MogulSpacing(double grade) => Table(MogulPitches, MogulSpacings, grade);
        /// <summary>The rows' spacing down the trail (m): a skier's turn, <see cref="MogulRowShare"/> of the table's.</summary>
        public static double MogulRowSpacing(double grade) => MogulRowShare * MogulSpacing(grade);

        /// <summary>A table's value at x, in a line between its points and held past its ends.</summary>
        public static double Table(double[] xs, double[] ys, double x)
        {
            if (x <= xs[0]) return ys[0];
            for (int i = 1; i < xs.Length; i++)
                if (x < xs[i]) return ys[i - 1] + (ys[i] - ys[i - 1]) * (x - xs[i - 1]) / (xs[i] - xs[i - 1]);
            return ys[ys.Length - 1];
        }

        /// <summary>A trail's seed for the mogul tile (MR4: each trail starts the tile at its own place): from its id, never 0.</summary>
        public static ushort SeedOf(TrailId id)
        {
            ulong h = id.Value * 0x9E3779B97F4A7C15UL;
            ushort s = (ushort)(h >> 48);
            return s == 0 ? (ushort)1 : s;
        }

        static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;

        readonly Dictionary<double[], Ribbon> _ribbons = new Dictionary<double[], Ribbon>();

        Ribbon RibbonOf(Shape s, IHeightSource ground)
        {
            if (_ribbons.TryGetValue(s.Line, out var ribbon)) return ribbon;
            ribbon = new Ribbon(s.Line, AlongOf(s), ground);
            _ribbons[s.Line] = ribbon;
            return ribbon;
        }

        /// <summary>The ribbon's line: the centreline resampled this often (m) and rounded this many times (a 1-2-1 pass each),
        /// so the simplified centreline's corners don't kink the rows (its bends spread over about ±10 m).</summary>
        public const double RibbonStepMetres = 4;
        public const int RibbonRoundPasses = 4;

        /// <summary>A trail's ribbon by point of its line (the centreline resampled and rounded): the length along, the moguls
        /// counted, their spacing, and each point's bisector (the unit normal between its two stretches' left normals).</summary>
        internal sealed class Ribbon
        {
            public readonly double[] Line, Along, Rows, Spacing, MitreX, MitreY;
            /// <summary>Plan v11: the pitch along the trail by point (a fraction), smoothed as the spacing is, for the moguls' height.</summary>
            public readonly double[] Pitch;
            public readonly double Length;

            public Ribbon(double[] centreline, double[] centreAlong, IHeightSource ground)
            {
                double total = centreAlong[centreAlong.Length - 1];
                int n = Math.Max(2, (int)Math.Ceiling(total / RibbonStepMetres) + 1);
                var line = new double[2 * n];
                for (int i = 0, seg = 0; i < n; i++)
                {
                    double a = total * i / (n - 1);
                    while (seg + 2 < centreAlong.Length && centreAlong[seg + 1] < a) seg++;
                    double span = centreAlong[seg + 1] - centreAlong[seg], f = span > 0 ? Math.Min(1, Math.Max(0, (a - centreAlong[seg]) / span)) : 0;
                    line[2 * i] = centreline[2 * seg] + (centreline[2 * seg + 2] - centreline[2 * seg]) * f;
                    line[2 * i + 1] = centreline[2 * seg + 1] + (centreline[2 * seg + 3] - centreline[2 * seg + 1]) * f;
                }
                var next = new double[line.Length];
                for (int pass = 0; pass < RibbonRoundPasses; pass++)
                {
                    next[0] = line[0]; next[1] = line[1]; next[2 * n - 2] = line[2 * n - 2]; next[2 * n - 1] = line[2 * n - 1];
                    for (int i = 1; i + 1 < n; i++)
                        for (int d = 0; d < 2; d++)
                            next[2 * i + d] = (line[2 * i - 2 + d] + 2 * line[2 * i + d] + line[2 * i + 2 + d]) / 4;
                    (line, next) = (next, line);
                }
                Line = line;
                var along = new double[n];
                for (int k = 1; k < n; k++) along[k] = along[k - 1] + Math.Sqrt(Sq(line[2 * k] - line[2 * k - 2]) + Sq(line[2 * k + 1] - line[2 * k - 1]));
                Along = along;
                Length = along[n - 1];
                var z = new double[n];
                for (int k = 0; k < n; k++) z[k] = ground.At(line[2 * k], line[2 * k + 1]);
                double HeightAt(double a)
                {
                    if (a <= 0) return z[0];
                    if (a >= Length) return z[n - 1];
                    int i = Array.BinarySearch(along, a);
                    if (i >= 0) return z[i];
                    i = ~i;   // along[i - 1] < a < along[i]
                    double span = along[i] - along[i - 1];
                    return span > 0 ? z[i - 1] + (z[i] - z[i - 1]) * (a - along[i - 1]) / span : z[i];
                }
                var bare = new double[n];
                var bareGrade = new double[n];
                for (int k = 0; k < n; k++)
                {
                    double a0 = Math.Max(0, along[k] - MogulGradeReach), a1 = Math.Min(Length, along[k] + MogulGradeReach);
                    double grade = a1 - a0 > 1e-6 ? Math.Abs(HeightAt(a1) - HeightAt(a0)) / (a1 - a0) : 0;
                    bare[k] = MogulRowSpacing(grade);
                    bareGrade[k] = grade;
                }
                Spacing = new double[n];
                Pitch = new double[n];
                for (int k = 0, lo = 0, hi = 0; k < n; k++)
                {
                    // A running window of the points within MogulSmoothReach (the line is evenly resampled): its mean, the
                    // rows' and the lanes' alike (P5: the lanes are MogulAcrossShare × the rows').
                    while (along[lo] < along[k] - MogulSmoothReach) lo++;
                    while (hi + 1 < n && along[hi + 1] <= along[k] + MogulSmoothReach) hi++;
                    double sum = 0, sumGrade = 0;
                    for (int q = lo; q <= hi; q++) { sum += bare[q]; sumGrade += bareGrade[q]; }
                    Spacing[k] = sum / (hi - lo + 1);
                    Pitch[k] = sumGrade / (hi - lo + 1);
                }
                Rows = new double[n];
                for (int k = 1; k < n; k++) Rows[k] = Rows[k - 1] + (along[k] - along[k - 1]) * 0.5 * (1 / Spacing[k - 1] + 1 / Spacing[k]);
                // Each stretch's left normal (a stretch of no length takes its neighbour's), then each point's bisector.
                var nx = new double[Math.Max(1, n - 1)];
                var ny = new double[nx.Length];
                for (int k = 0; k + 1 < n; k++)
                {
                    double sx = line[2 * k + 2] - line[2 * k], sy = line[2 * k + 3] - line[2 * k + 1], len = Math.Sqrt(sx * sx + sy * sy);
                    if (len > 1e-9) { nx[k] = -sy / len; ny[k] = sx / len; }
                    else if (k > 0) { nx[k] = nx[k - 1]; ny[k] = ny[k - 1]; }
                    else { nx[k] = 1; ny[k] = 0; }
                }
                MitreX = new double[n];
                MitreY = new double[n];
                for (int k = 0; k < n; k++)
                {
                    int a = Math.Max(0, k - 1), b = Math.Min(nx.Length - 1, k);
                    double mx = nx[a] + nx[b], my = ny[a] + ny[b], len = Math.Sqrt(mx * mx + my * my);
                    if (len < 1e-6) { mx = nx[b]; my = ny[b]; len = 1; }   // a full turn back: the later stretch's normal
                    MitreX[k] = mx / len;
                    MitreY[k] = my / len;
                }
            }

            /// <summary>
            /// The ribbon over w × h lattice points from (c0, r0), <paramref name="step"/> apart, within <paramref name="reach"/>
            /// of the centreline, into <paramref name="o"/> (reused): first each point's nearest strip, then the nearest strip from
            /// another part of the trail (more than <see cref="SelfMeetAlong"/> along from it, as a hairpin's other leg), which
            /// fades the ribbon as a second trail would.
            /// </summary>
            public Located Locate(EditLattice lattice, int c0, int r0, int w, int h, int step, double reach, Located o)
            {
                int n = w * h;
                o.Reset(n);
                Sweep(Line, lattice, c0, r0, w, h, step, reach, o, false);
                Sweep(Line, lattice, c0, r0, w, h, step, reach, o, true);
                for (int at = 0; at < n; at++)
                    if (o.Dist[at] != double.MaxValue && o.Other[at] != double.MaxValue)
                        o.Valid[at] *= Clamp01((o.Other[at] - o.Dist[at] - RibbonMeetMetres) / (2 * RibbonFadeMetres - RibbonMeetMetres));
                return o;
            }

            /// <summary>How far along (m) another strip must be to count as another part of the trail.</summary>
            public const double SelfMeetAlong = 10;

            void Sweep(double[] line, EditLattice lattice, int c0, int r0, int w, int h, int step, double reach, Located o, bool other)
            {
                int count = line.Length / 2;
                for (int k = 0; k + 1 < count; k++)
                {
                    double ax = line[2 * k], ay = line[2 * k + 1], bx = line[2 * k + 2], by = line[2 * k + 3];
                    double sx = bx - ax, sy = by - ay, len = Math.Sqrt(sx * sx + sy * sy);
                    if (len <= 1e-9) continue;
                    double dx = sx / len, dy = sy / len, nX = -dy, nY = dx;
                    // Where the ends' bisectors cross the line at offset u: xA(u) = u × qa and len + u × qb along the stretch.
                    double ca = MitreX[k] * nX + MitreY[k] * nY, cb = MitreX[k + 1] * nX + MitreY[k + 1] * nY;
                    if (ca < 0.05 || cb < 0.05) continue;   // a turn of near 180°: no strip holds
                    double qa = (MitreX[k] * dx + MitreY[k] * dy) / ca, qb = (MitreX[k + 1] * dx + MitreY[k + 1] * dy) / cb;
                    bool first = k == 0, last = k + 2 == count;
                    double grow = reach * (Math.Abs(qa) + Math.Abs(qb)) + reach;
                    int ci0 = Math.Max(0, (int)Math.Floor((Math.Min(ax, bx) - grow - 1 - lattice.West - c0) / step));
                    int ci1 = Math.Min(w - 1, (int)Math.Ceiling((Math.Max(ax, bx) + grow + 1 - lattice.West - c0) / step));
                    int rj0 = Math.Max(0, (int)Math.Floor((lattice.North - (Math.Max(ay, by) + grow + 1) - r0) / step));
                    int rj1 = Math.Min(h - 1, (int)Math.Ceiling((lattice.North - (Math.Min(ay, by) - grow - 1) - r0) / step));
                    for (int j = rj0; j <= rj1; j++)
                        for (int i = ci0; i <= ci1; i++)
                        {
                            double rx = lattice.X(c0 + i * step) - ax, ry = lattice.Y(r0 + j * step) - ay;
                            double u = rx * nX + ry * nY, x = rx * dx + ry * dy;
                            if (Math.Abs(u) > reach) continue;
                            double xa = u * qa, xb = len + u * qb, width = xb - xa;
                            if (width <= 1e-6) continue;   // past where the bisectors cross: folded
                            if ((!first && x < xa - 1e-9) || (!last && x > xb + 1e-9)) continue;
                            double tt = (x - xa) / width;
                            double over = tt < 0 ? -tt * width : tt > 1 ? (tt - 1) * width : 0;
                            double dist = Math.Sqrt(u * u + over * over);
                            int at = j * w + i;
                            double along = Along[k] + tt * (Along[k + 1] - Along[k]);
                            if (other)
                            {
                                if (o.Dist[at] != double.MaxValue && Math.Abs(along - o.Along[at]) > SelfMeetAlong && dist < o.Other[at]) o.Other[at] = dist;
                                continue;
                            }
                            if (dist >= o.Dist[at]) continue;
                            double tc = tt < 0 ? 0 : tt > 1 ? 1 : tt;
                            double ratio = width / len;
                            // Squeezed inside a tight bend or stretched round the outside of one, the rows don't hold;
                            // nor past the trail's ends.
                            double bend = Smooth(0.25, 0.6, ratio) * (1 - Smooth(2.0, 3.0, ratio));
                            double ends = Clamp01(Math.Min(along, Length - along) / RibbonFadeMetres);
                            o.Dist[at] = dist;
                            o.Along[at] = along;
                            o.Rows[at] = Rows[k] + tt * (Rows[k + 1] - Rows[k]);
                            o.Spacing[at] = Spacing[k] + tc * (Spacing[k + 1] - Spacing[k]);
                            o.Pitch[at] = Pitch[k] + tc * (Pitch[k + 1] - Pitch[k]);
                            o.Valid[at] = bend * ends;
                        }
                }
            }

            static double Smooth(double e0, double e1, double v)
            {
                double s = Clamp01((v - e0) / (e1 - e0));
                return s * s * (3 - 2 * s);
            }

            /// <summary>A trail's ribbon over a block's points; one is kept and reused (findings W9).</summary>
            internal sealed class Located
            {
                public double[] Dist = Array.Empty<double>(), Along = Array.Empty<double>(), Rows = Array.Empty<double>(), Spacing = Array.Empty<double>(),
                                Valid = Array.Empty<double>(), Other = Array.Empty<double>(), Pitch = Array.Empty<double>();

                /// <summary>Room for n points, none located yet.</summary>
                public void Reset(int n)
                {
                    if (Dist.Length < n)
                    {
                        Dist = new double[n]; Along = new double[n]; Rows = new double[n]; Spacing = new double[n]; Valid = new double[n];
                        Other = new double[n]; Pitch = new double[n];
                    }
                    for (int i = 0; i < n; i++) { Dist[i] = double.MaxValue; Other[i] = double.MaxValue; }
                }
            }
        }

        // The offset at any point: zero where no trail reaches.
        float OffsetAt(Chunk chunk, int c, int r)
        {
            int fc = chunk.Key.FirstColumn, fr = chunk.Key.FirstRow;
            if (c >= fc && c < fc + Side && r >= fr && r < fr + Side) return chunk.Offset[(r - fr) * Side + c - fc];
            return TryAt(c, r, out var other, out int at) ? other.Offset[at] : 0;
        }

        // The edited ground's change and its slope across the trail (along the gradient of the offset).
        void Shade(Chunk chunk, Block b, EditedHeights edited)
        {
            var lattice = edited.Lattice;
            int fc = chunk.Key.FirstColumn, fr = chunk.Key.FirstRow;
            for (int r = b.J0; r <= b.J1; r++)
                for (int c = b.I0; c <= b.I1; c++)
                {
                    int at = (r - fr) * Side + c - fc;
                    if (chunk.Foot[at] <= 0 && !chunk.Near[at]) continue;
                    double x = lattice.X(c), y = lattice.Y(r);
                    chunk.Change[at] = (float)(edited.AtPoint(c, r) - edited.Source.At(x, y));
                    double ux = (OffsetAt(chunk, c + 1, r) - OffsetAt(chunk, c - 1, r)) / 2, uy = (OffsetAt(chunk, c, r - 1) - OffsetAt(chunk, c, r + 1)) / 2;   // rows run south
                    double len = Math.Sqrt(ux * ux + uy * uy);
                    if (len < 1e-6) continue;
                    ux /= len;
                    uy /= len;
                    // Over ±2 m, so the snow/earth boundary that reads it follows the face, not the 1 m lattice's steps.
                    double slope = (edited.At(x + 2 * ux, y + 2 * uy) - edited.At(x - 2 * ux, y - 2 * uy)) / 4;
                    chunk.Across[at] = (float)Math.Abs(slope);
                }
        }

        static double Sq(double v) => v * v;
    }
}
