using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snow;
using MountainPlanner.Domain.Snowmaking;

namespace MountainPlanner.Simulation
{
    /// <summary>
    /// Task 4.07 B1 part 2a: the fine layout for the worker's <see cref="SimCommandKind.SetTrailSnow"/>, from the built trails
    /// and the network the worker skis on (SN-03 v3). Each trail in the network's <see cref="SimNetwork.TrailIds"/> order
    /// gives its painted mask, its centreline sampled every few metres (design mm), the network's width for it, and its
    /// segments (the network's edges along it, by where they start). Off the worker: it allocates.
    /// </summary>
    public static class TrailSnowInputs
    {
        /// <summary>How finely the centreline is sampled for the layout's along and lanes (mm).</summary>
        public const int SampleMm = 4000;

        /// <param name="lengthMm">The trail's centreline length (the network's measure).</param>
        /// <param name="pointAlong">The point that far along the trail's centreline from its head, design mm.</param>
        /// <param name="groundMm">Task 4.38 (SN-39): the ground's height at a point, mm (int.MinValue or null: not known).</param>
        public static TrailSnowLayout Build(DesignDocument doc, SimNetwork net, Func<Trail, int> lengthMm, Func<Trail, int, PointMm> pointAlong,
                                            int gridWidth, int gridHeight, long originXMm, long originYMm, int fineCellCap,
                                            Func<PointMm, int> groundMm = null)
        {
            if (doc == null) return null;
            var aprons = GunApronCells(doc.Snow.Guns, gridWidth, gridHeight, originXMm, originYMm);
            if (net == null)
            {
                // Task 4.16: guns on a resort with no built trail still get their aprons; with a trail, wait for its network.
                if (aprons.Count == 0) return null;
                foreach (var t in doc.Trails) if (t.Stage == WorkStage.Built) return null;
                return TrailSnowLayout.Build(gridWidth, gridHeight, originXMm, originYMm, Array.Empty<TrailSnowInput>(), fineCellCap, 0, aprons);
            }
            var byId = new Dictionary<ulong, Trail>();
            foreach (var t in doc.Trails) if (t.Stage == WorkStage.Built) byId[t.Id.Value] = t;
            // Each trail's edges, by where they start along it.
            // BB126: the geometry is laid per painted run; the cells are then handed to the player's trails (below).
            var edges = new List<(int start, int edge)>[net.RunIds.Length];
            for (int e = 0; e < net.EdgeRun.Length; e++)
            {
                int ti = net.EdgeRun[e];
                if (ti < 0 || ti >= edges.Length) continue;
                (edges[ti] ??= new List<(int, int)>()).Add((e < net.EdgeStartMm.Length ? net.EdgeStartMm[e] : 0, e));
            }
            var inputs = new List<TrailSnowInput>();
            var keys = new List<OverlapKey>();
            for (int ti = 0; ti < net.RunIds.Length; ti++)
            {
                if (!byId.TryGetValue(net.RunIds[ti], out var trail) || trail.Shape.IsEmpty || edges[ti] == null) continue;
                int length = Math.Max(1, lengthMm(trail));
                int samples = length / SampleMm + 2;
                var xs = new int[samples]; var ys = new int[samples];
                for (int k = 0; k < samples; k++)
                {
                    var p = pointAlong(trail, Math.Min(length, k * SampleMm));
                    xs[k] = p.X; ys[k] = p.Y;
                }
                var list = edges[ti];
                list.Sort((a, b) => a.start != b.start ? a.start.CompareTo(b.start) : a.edge.CompareTo(b.edge));
                var starts = new List<int>(); var segs = new List<int>();
                foreach (var (start, edge) in list)
                {
                    if (starts.Count > 0 && start <= starts[starts.Count - 1]) continue;
                    starts.Add(starts.Count == 0 ? 0 : start); segs.Add(edge);
                }
                int widthCm = net.EdgeWidthCm.Length > list[0].edge ? net.EdgeWidthCm[list[0].edge] : 0;
                inputs.Add(new TrailSnowInput
                {
                    Mask = trail.Shape.Mask, LineXMm = xs, LineYMm = ys, WidthMm = widthCm > 0 ? widthCm * 10 : 30_480,
                    SegmentStartMm = starts.ToArray(), SegmentEdge = segs.ToArray(),
                    NeverGroom = trail.Settings.Kind != TrailKind.Run, Id = trail.Id.Value,
                    Graded = trail.Settings.Grading == TrailGrading.Graded,
                    // Task 4.38 (SN-39): who owns the ground where this run meets another
                    Ranked = true, RatingRank = trail.Posted.HasValue ? (int)trail.Posted.Value : 4,
                    HeadFallPermille = FallPermille(trail, 0, length, pointAlong, groundMm),
                    TailFallPermille = FallPermille(trail, length, length, pointAlong, groundMm),
                });
                keys.Add(new OverlapKey(inputs[inputs.Count - 1].WidthMm, length, trail.Id.Value));
            }
            var ranks = OverlapRanks(keys);
            for (int k = 0; k < inputs.Count; k++) inputs[k].OverlapRank = ranks[k];
            var byRun = TrailSnowLayout.Build(gridWidth, gridHeight, originXMm, originYMm, inputs, fineCellCap, net.TrailHash, aprons);
            if (net.TrailHash == net.ShapeHash) return byRun;     // every run is its own trail: as it always was

            // The player's trails, in the network's order: each takes its main run's kind, grading and width.
            var unitIndex = new int[net.TrailIds.Length];
            var ids = new List<ulong>(); var mains = new List<ulong>(); var heads = new List<ulong>(); var never = new List<bool>(); var graded = new List<bool>(); var widths = new List<int>();
            var firstEdge = new int[net.TrailIds.Length];
            for (int u = 0; u < firstEdge.Length; u++) firstEdge[u] = -1;
            for (int e = 0; e < net.EdgeTrail.Length; e++)
            {
                int u = net.EdgeTrail[e];
                if (u >= 0 && (firstEdge[u] < 0 || net.EdgeTrailStartMm[e] < net.EdgeTrailStartMm[firstEdge[u]])) firstEdge[u] = e;
            }
            for (int u = 0; u < net.TrailIds.Length; u++)
            {
                unitIndex[u] = -1;
                if (firstEdge[u] < 0 || !byId.TryGetValue(net.TrailMainRun[u], out var main) || main.Shape.IsEmpty) continue;
                unitIndex[u] = ids.Count;
                ids.Add(net.TrailIds[u]); mains.Add(net.TrailMainRun[u]); heads.Add(net.TrailHeadRun[u]);
                never.Add(main.Settings.Kind != TrailKind.Run);
                graded.Add(main.Settings.Grading == TrailGrading.Graded);
                int widthCm = net.EdgeWidthCm[firstEdge[u]];
                widths.Add(widthCm > 0 ? widthCm * 10 : 30_480);
            }
            var edgeUnit = new int[net.EdgeTrail.Length]; var shift = new int[net.EdgeTrail.Length];
            for (int e = 0; e < edgeUnit.Length; e++)
            {
                int u = net.EdgeTrail[e];
                edgeUnit[e] = u < 0 ? -1 : unitIndex[u];
                shift[e] = u < 0 ? 0 : net.EdgeTrailStartMm[e] - net.EdgeStartMm[e];
            }
            return byRun.ByUnits(ids.ToArray(), mains.ToArray(), heads.ToArray(), never.ToArray(), graded.ToArray(), widths.ToArray(), edgeUnit, shift, net.TrailHash);
        }

        /// <summary>How far in from an end a run's fall is read (SN-39's fall line), mm.</summary>
        public const int FallReachMm = 30_000;

        /// <summary>
        /// Task 4.38 (SN-39): how steeply run <paramref name="trail"/> falls over its first (<paramref name="at"/> 0) or last
        /// <see cref="FallReachMm"/>, ‰ of the distance along, downhill from its head; 0 with no ground.
        /// </summary>
        static int FallPermille(Trail trail, int at, int length, Func<Trail, int, PointMm> pointAlong, Func<PointMm, int> groundMm)
        {
            if (groundMm == null) return 0;
            int span = Math.Min(length, FallReachMm);
            if (span <= 0) return 0;
            int a = at == 0 ? 0 : length - span, b = a + span;
            int za = groundMm(pointAlong(trail, a)), zb = groundMm(pointAlong(trail, b));
            if (za == int.MinValue || zb == int.MinValue) return 0;
            return (int)Math.Max(-1_000_000, Math.Min(1_000_000, (long)(za - zb) * 1000 / span));
        }

        /// <summary>SN-39's last tie-break between two runs (task 4.38).</summary>
        public readonly struct OverlapKey
        {
            public readonly int WidthMm, LengthMm; public readonly ulong Id;
            public OverlapKey(int widthMm, int lengthMm, ulong id) { WidthMm = widthMm; LengthMm = lengthMm; Id = id; }
        }

        /// <summary>
        /// Task 4.38 (SN-39): each run's <see cref="TrailSnowInput.OverlapRank"/>, the last tie-break where two runs share
        /// ground (after the join rules of <see cref="TrailSnowLayout"/>): the wider, then the longer, then the lower id.
        /// Every rank differs.
        /// </summary>
        public static int[] OverlapRanks(IReadOnlyList<OverlapKey> keys)
        {
            var order = new int[keys.Count];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            Array.Sort(order, (a, b) =>
            {
                OverlapKey x = keys[a], y = keys[b];
                if (x.WidthMm != y.WidthMm) return y.WidthMm.CompareTo(x.WidthMm);
                if (x.LengthMm != y.LengthMm) return y.LengthMm.CompareTo(x.LengthMm);
                return x.Id != y.Id ? x.Id.CompareTo(y.Id) : a.CompareTo(b);
            });
            var rank = new int[order.Length];
            for (int r = 0; r < order.Length; r++) rank[order[r]] = r;
            return rank;
        }

        /// <summary>8 m cells of margin the aprons keep round each gun's landing patch: as far as a whale may slump (SN-27 v3).</summary>
        public const int ApronMarginCells = 2;

        /// <summary>
        /// Task 4.16 (SG-03 v3): the 8 m cells under every gun's fixed landing patch (<see cref="GunStencil"/>, as the worker
        /// lands it: 1 m cells from the gun's own) and <see cref="ApronMarginCells"/> round them, sorted, each once. The
        /// fine field splits them, so a whale is drawn at 1 to 4 m on a trail or off one.
        /// </summary>
        public static List<int> GunApronCells(IReadOnlyList<SnowGun> guns, int gridWidth, int gridHeight, long originXMm, long originYMm)
        {
            var cells = new List<int>();
            if (guns == null || guns.Count == 0) return cells;
            const long CellMm = SurfaceGrid.CellMetres * 1000L;
            var core = new HashSet<int>();
            var stencils = new Dictionary<long, GunStencil>();
            var mark = new bool[gridWidth * gridHeight];
            foreach (var gun in guns)
            {
                var spec = GunCatalog.Spec(gun.Model);
                long key = GunStencil.Key(spec, gun.AimCentideg);
                if (!stencils.TryGetValue(key, out var st)) stencils[key] = st = GunStencil.Build(spec, gun.AimCentideg);
                long gx = FloorDiv(gun.At.X, 1000) * 1000, gy = FloorDiv(gun.At.Y, 1000) * 1000;
                core.Clear();
                for (int c = 0; c < st.Count; c++)
                {
                    long x = gx + st.Dx[c] * 1000L + 500, y = gy + st.Dy[c] * 1000L + 500;
                    long ci = FloorDiv(x - originXMm, CellMm), cj = FloorDiv(y - originYMm, CellMm);
                    if (ci < -ApronMarginCells || cj < -ApronMarginCells || ci >= gridWidth + ApronMarginCells || cj >= gridHeight + ApronMarginCells) continue;
                    core.Add((int)((cj + ApronMarginCells) * (gridWidth + 2 * ApronMarginCells) + ci + ApronMarginCells));
                }
                foreach (int k in core)
                {
                    int ci = k % (gridWidth + 2 * ApronMarginCells) - ApronMarginCells, cj = k / (gridWidth + 2 * ApronMarginCells) - ApronMarginCells;
                    for (int dj = -ApronMarginCells; dj <= ApronMarginCells; dj++)
                        for (int di = -ApronMarginCells; di <= ApronMarginCells; di++)
                        {
                            int i = ci + di, j = cj + dj;
                            if (i < 0 || j < 0 || i >= gridWidth || j >= gridHeight) continue;
                            int cell = j * gridWidth + i;
                            if (mark[cell]) continue;
                            mark[cell] = true;
                            cells.Add(cell);
                        }
                }
            }
            cells.Sort();
            return cells;
        }

        static long FloorDiv(long a, long b) { long q = a / b; return (a % b != 0 && (a < 0) != (b < 0)) ? q - 1 : q; }
    }
}
