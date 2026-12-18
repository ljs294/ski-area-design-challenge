using System;
using System.Collections.Generic;

namespace MountainPlanner.Domain.Design
{
    /// <summary>
    /// BB36 (owner, 2026-12-09: Remove takes out only the chosen stretch): cuts one stretch out of a run's paint. A short
    /// cross-cut at each end of the stretch, as wide as the paint is there, walls it off; the cells reached from the
    /// stretch's own centreline without crossing a cross-cut go, and what is left falls into the part above (it keeps the
    /// run) and the part below (a new run). Where the paint joins round a cross-cut, so the stretch can't be walled off,
    /// nothing is cut and a reason is given. Plain integer cell work in a fixed order: the same run always cuts the same.
    /// </summary>
    public static class TrailStretchCut
    {
        /// <summary>One part left of the run: its paint and its ends.</summary>
        public readonly struct Part
        {
            public readonly TrailShape Shape;
            public readonly PointMm Head, Tail;
            public Part(TrailShape shape, PointMm head, PointMm tail) { Shape = shape; Head = head; Tail = tail; }
            public bool IsEmpty => Shape == null || Shape.IsEmpty;
        }

        /// <summary>How far a cross-cut reaches either side of the centreline at most: 1,000 ft.</summary>
        const double ReachMetres = 304.8;
        /// <summary>BB126: the shortest part of a run a removal leaves, metres: 100 ft, the distance nodes merge within (NT42),
        /// so no leftover is a sliver no trail can tell apart from its neighbour's node.</summary>
        public const double LeftoverMinMetres = 100 * 0.3048;
        /// <summary>A cross-cut ends this far past the last painted cell.</summary>
        const int PastCells = 3;
        /// <summary>The centreline sampled this often when checking that the cut holds.</summary>
        const double SampleMetres = 2.0;

        /// <summary>
        /// Cuts the stretch from <paramref name="fromMm"/> to <paramref name="toMm"/> along <paramref name="run"/>'s
        /// centreline (<paramref name="centreline"/>: x, y pairs in the lattice's frame, head first) out of its paint.
        /// <paramref name="upper"/> is the part from the head (empty when the stretch starts at the head), and
        /// <paramref name="lower"/> the part to the tail (empty when it ends at the tail). Returns null, or why it can't.
        /// </summary>
        public static string Cut(Trail run, IReadOnlyList<double> centreline, EarthworkSite site, int fromMm, int toMm, out Part upper, out Part lower)
        {
            upper = lower = default;
            if (run == null || !run.HasEnds) return "That run has no head and tail.";
            var line = Local(centreline, site);
            double length = Length(line);
            double from = Math.Max(0, fromMm / 1000.0), to = Math.Min(length, toMm / 1000.0);
            if (line.Count < 4 || to - from < 0.5) return "That stretch is too short to take out.";
            var mask = run.Shape.Mask;
            // BB126 (clean leftovers): a part above or below shorter than a node merge (NT42, 100 ft) goes with the stretch.
            bool keepsTop = from > LeftoverMinMetres, keepsBottom = to < length - LeftoverMinMetres;

            // The cells walled off: the paint less both cross-cuts.
            var walled = new TrailMask.Builder(mask.Row0, mask.RowEnd);
            walled.Or(mask);
            if (keepsTop) Wall(walled, mask, line, from);
            if (keepsBottom) Wall(walled, mask, line, to);
            var open = walled.ToMask();

            // The stretch: what its centreline reaches without crossing a wall.
            var seeds = Cells(open, line, from + (to - from) * 0.25, from + (to - from) * 0.75);
            if (seeds.Count == 0) return "The stretch's centreline isn't on its paint.";
            var gone = Reach(open, seeds);
            if (keepsTop) foreach (var c in Cells(mask, line, 0, Math.Max(0, from - 1.0)))
                if (gone.Contains(c.Item1, c.Item2)) return "The paint joins round the cut above the stretch, so it can't be taken out alone.";
            if (keepsBottom) foreach (var c in Cells(mask, line, Math.Min(length, to + 1.0), length))
                if (gone.Contains(c.Item1, c.Item2)) return "The paint joins round the cut below the stretch, so it can't be taken out alone.";

            // What's left: the part the head's centreline reaches, the part the tail's reaches, and any patch apart with the
            // part above (it keeps the run), or below when nothing is left above.
            var rest = Minus(mask, gone);
            var top = keepsTop ? Reach(rest, Cells(rest, line, 0, from)) : TrailMask.Empty;
            var bottom = keepsBottom ? Reach(rest, Cells(rest, line, to, length)) : TrailMask.Empty;
            if (!top.IsEmpty && !bottom.IsEmpty && Overlaps(top, bottom)) return "The paint above and below the stretch joins, so it can't be taken out alone.";
            var apart = Minus(Minus(rest, top), bottom);
            if (!apart.IsEmpty)
            {
                if (!top.IsEmpty) top = top.Union(apart);
                else if (!bottom.IsEmpty) bottom = bottom.Union(apart);
            }
            if (!top.IsEmpty) upper = new Part(TrailShape.Of(top), run.Head.Value, PointAt(line, from));
            if (!bottom.IsEmpty) lower = new Part(TrailShape.Of(bottom), PointAt(line, to), run.Tail.Value);
            return null;
        }

        /// <summary>
        /// BB36: the command that removes one shaped trail (<paramref name="trail"/>, as <paramref name="sections"/> worked
        /// it out): each run it holds every segment of goes whole, each it holds part of is cut at the ends of its stretch.
        /// Null, with the reason, when a stretch can't be cut out alone.
        /// </summary>
        public static RemoveTrailStretches Remove(long revision, DesignDocument doc, ResolvedTrail trail, TrailSections sections,
                                                  TrailNetworkGeometry geometry, EarthworkSite site, out string problem)
        {
            problem = null;
            var byRun = new SortedDictionary<TrailId, (int from, int to, int count)>();
            foreach (var s in trail.Segments)
            {
                byRun.TryGetValue(s.Piece, out var r);
                byRun[s.Piece] = r.count == 0 ? (s.StartMm, s.EndMm, 1) : (Math.Min(r.from, s.StartMm), Math.Max(r.to, s.EndMm), r.count + 1);
            }
            var runs = new List<RemoveTrailStretches.RunCut>();
            foreach (var kv in byRun)
            {
                var run = doc.FindTrail(kv.Key);
                if (run == null) continue;
                bool whole = true;
                foreach (var s in sections.SegmentsOf(kv.Key))
                    if (sections.TrailOf(s) != trail) { whole = false; break; }
                if (whole) { runs.Add(RemoveTrailStretches.RunCut.All(run.Id)); continue; }
                problem = Cut(run, geometry.CentrelineOf(run), site, kv.Value.from, kv.Value.to, out var upper, out var lower);
                if (problem != null) return null;
                runs.Add(upper.IsEmpty && lower.IsEmpty
                    ? RemoveTrailStretches.RunCut.All(run.Id)
                    : RemoveTrailStretches.RunCut.Stretch(run.Id, upper, lower, kv.Value.to));
            }
            if (runs.Count == 0) { problem = "That trail holds no runs."; return null; }
            return new RemoveTrailStretches(revision, trail.Saved ? trail.Line.Id : (TrailLineId?)null, runs);
        }

        // ---------- the centreline, in design-frame metres ----------

        static List<double> Local(IReadOnlyList<double> lattice, EarthworkSite site)
        {
            var list = new List<double>(lattice?.Count ?? 0);
            if (lattice == null) return list;
            for (int i = 0; i + 1 < lattice.Count; i += 2) { list.Add(lattice[i] - site.OriginX); list.Add(lattice[i + 1] - site.OriginY); }
            return list;
        }

        static double Length(List<double> line)
        {
            double sum = 0;
            for (int i = 2; i + 1 < line.Count; i += 2) sum += Math.Sqrt(Sq(line[i] - line[i - 2]) + Sq(line[i + 1] - line[i - 1]));
            return sum;
        }

        static double Sq(double v) => v * v;

        // The point s metres along, and the unit direction there.
        static void At(List<double> line, double s, out double x, out double y, out double dx, out double dy)
        {
            double walked = 0;
            for (int i = 2; i + 1 < line.Count; i += 2)
            {
                double ax = line[i - 2], ay = line[i - 1], bx = line[i], by = line[i + 1];
                double seg = Math.Sqrt(Sq(bx - ax) + Sq(by - ay));
                if (seg <= 0) continue;
                if (walked + seg >= s || i + 2 >= line.Count)
                {
                    double t = Math.Max(0, Math.Min(1, (s - walked) / seg));
                    x = ax + (bx - ax) * t;
                    y = ay + (by - ay) * t;
                    dx = (bx - ax) / seg;
                    dy = (by - ay) / seg;
                    return;
                }
                walked += seg;
            }
            x = line[0]; y = line[1]; dx = 0; dy = -1;
        }

        static PointMm PointAt(List<double> line, double s)
        {
            At(line, s, out double x, out double y, out _, out _);
            return PointMm.FromMetres(x, y);
        }

        static (int, int) CellOf(double x, double y) =>
            ((int)Math.Floor(x * (1000.0 / TrailMask.CellMm) + 0.5), (int)Math.Floor(y * (1000.0 / TrailMask.CellMm) + 0.5));

        // The painted cells under the centreline from s0 to s1 metres, in order along it, each once.
        static List<(int, int)> Cells(TrailMask mask, List<double> line, double s0, double s1)
        {
            var list = new List<(int, int)>();
            var seen = new HashSet<(int, int)>();
            for (double s = s0; s <= s1 + 1e-9; s += SampleMetres / 4)
            {
                At(line, s, out double x, out double y, out _, out _);
                var c = CellOf(x, y);
                if (mask.Contains(c.Item1, c.Item2) && seen.Add(c)) list.Add(c);
            }
            return list;
        }

        // A cross-cut at s metres: the cells across the centreline, out to a few cells past the paint on either side, taken
        // out of the builder. Half-cell steps make an 8-connected wall, which a 4-connected fill never crosses.
        static void Wall(TrailMask.Builder into, TrailMask paint, List<double> line, double s)
        {
            At(line, s, out double x, out double y, out double dx, out double dy);
            double nx = -dy, ny = dx, step = TrailMask.CellMm / 2000.0;
            foreach (int side in new[] { 1, -1 })
            {
                int past = 0;
                for (double r = 0; r <= ReachMetres && past <= PastCells * 2; r += step)
                {
                    var c = CellOf(x + side * nx * r, y + side * ny * r);
                    if (paint.Contains(c.Item1, c.Item2)) { past = 0; into.Set(c.Item2, c.Item1, c.Item1 + 1, false); }
                    else past++;
                }
            }
        }

        // The cells of mask reached from seeds through 4-connected cells, worked by runs of a row.
        static TrailMask Reach(TrailMask mask, List<(int, int)> seeds)
        {
            if (mask.IsEmpty || seeds.Count == 0) return TrailMask.Empty;
            var b = new TrailMask.Builder(mask.Row0, mask.RowEnd);
            var done = new HashSet<(int j, int from)>();
            var queue = new Queue<(int j, int from, int to)>();
            void Push(int j, int i)
            {
                var row = mask.Row(j);
                for (int k = 0; k < row.Count; k += 2)
                    if (i >= row[k] && i < row[k + 1] && done.Add((j, row[k]))) { queue.Enqueue((j, row[k], row[k + 1])); return; }
            }
            foreach (var (i, j) in seeds) Push(j, i);
            while (queue.Count > 0)
            {
                var (j, from, to) = queue.Dequeue();
                b.Set(j, from, to, true);
                foreach (int nj in new[] { j - 1, j + 1 })
                {
                    var row = mask.Row(nj);
                    for (int k = 0; k < row.Count; k += 2)
                        if (row[k] < to && from < row[k + 1] && done.Add((nj, row[k]))) queue.Enqueue((nj, row[k], row[k + 1]));
                }
            }
            return b.ToMask();
        }

        static TrailMask Minus(TrailMask a, TrailMask b)
        {
            if (a.IsEmpty || b.IsEmpty) return a;
            var r = new TrailMask.Builder(a.Row0, a.RowEnd);
            r.Or(a);
            for (int j = Math.Max(a.Row0, b.Row0); j < Math.Min(a.RowEnd, b.RowEnd); j++)
            {
                var row = b.Row(j);
                for (int k = 0; k < row.Count; k += 2) r.Set(j, row[k], row[k + 1], false);
            }
            return r.ToMask();
        }

        static bool Overlaps(TrailMask a, TrailMask b)
        {
            for (int j = Math.Max(a.Row0, b.Row0); j < Math.Min(a.RowEnd, b.RowEnd); j++)
            {
                var ra = a.Row(j);
                var rb = b.Row(j);
                for (int x = 0; x < ra.Count; x += 2)
                    for (int y = 0; y < rb.Count; y += 2)
                        if (ra[x] < rb[y + 1] && rb[y] < ra[x + 1]) return true;
            }
            return false;
        }
    }
}
