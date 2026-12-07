using System;
using MountainPlanner.Domain.Design;

namespace MountainPlanner.Domain.Water
{
    /// <summary>
    /// Task 4.16 HY-11: how far a point stands from a source's water, by the water-body table's 8 m cells (a cell's point
    /// nearest the query, 0 inside it). The pump-house tool's snap (<see cref="Nearest"/>) and the reach rule
    /// (<see cref="DistanceMm"/>) share this one walk, so a house the tool placed always passes the rule.
    /// </summary>
    public sealed class WaterShores : ISourceShores
    {
        /// <summary>How far the walk looks: beyond this a source reads as this far (the rule only asks about 300 ft).</summary>
        public const int SearchMm = 2 * SnowRules.HouseReachMm;

        readonly WaterBodyTable _table;
        readonly WaterSources _sources;

        public WaterShores(WaterBodyTable table, WaterSources sources)
        {
            _table = table;
            _sources = sources;
        }

        public long DistanceMm(ulong source, PointMm at)
        {
            if (_table == null || _sources == null || _sources.IndexOf(source) < 0) return -1;
            int body = _table.IndexOf(source);
            if (body < 0) return -1;
            double d = Walk(_table, at, SearchMm, b => b == body, out _, out _);
            return double.IsPositiveInfinity(d) ? SearchMm : (long)Math.Round(d);
        }

        /// <summary>
        /// The used source (a pond, a dam or a lake in <paramref name="sources"/>) whose water is nearest <paramref name="p"/>
        /// within <paramref name="reachMm"/>: its body index, the nearest water point and the distance (mm); false if none.
        /// Ties go to the lower body index.
        /// </summary>
        public static bool Nearest(WaterBodyTable table, WaterSources sources, PointMm p, int reachMm, out int body, out PointMm at, out double distanceMm)
        {
            body = -1; at = p; distanceMm = double.PositiveInfinity;
            if (table == null || sources == null || sources.Count == 0) return false;
            distanceMm = Walk(table, p, reachMm, b => b > WaterBodyTable.Streams && sources.IndexOf(table[b].Id) >= 0, out body, out at);
            return body >= 0 && distanceMm <= reachMm;
        }

        static double Walk(WaterBodyTable t, PointMm p, int reachMm, Func<int, bool> wanted, out int bestBody, out PointMm bestAt)
        {
            const long CellMm = WaterBodyTable.CellMetres * 1000L;
            int n = (int)Math.Ceiling(reachMm / (double)CellMm) + 1;
            long ci = FloorDiv(p.X - (long)t.OriginXMm, CellMm), cj = FloorDiv(p.Y - (long)t.OriginYMm, CellMm);
            double best = double.PositiveInfinity;
            bestBody = -1;
            bestAt = p;
            for (long j = cj - n; j <= cj + n; j++)
                for (long i = ci - n; i <= ci + n; i++)
                {
                    if (i < 0 || j < 0 || i >= t.Width || j >= t.Depth) continue;
                    int body = t.BodyAt((int)(j * t.Width + i));
                    if (body < 0 || !wanted(body)) continue;
                    double x0 = t.OriginXMm + i * (double)CellMm, y0 = t.OriginYMm + j * (double)CellMm;
                    double qx = Math.Max(x0, Math.Min(x0 + CellMm, p.X)), qy = Math.Max(y0, Math.Min(y0 + CellMm, p.Y));
                    double d = Math.Sqrt((qx - p.X) * (qx - p.X) + (qy - p.Y) * (qy - p.Y));
                    if (d < best || d == best && body < bestBody)
                    {
                        best = d; bestBody = body;
                        bestAt = new PointMm((int)Math.Round(qx), (int)Math.Round(qy));
                    }
                }
            return best;
        }

        static long FloorDiv(long a, long b) => a >= 0 ? a / b : -((-a + b - 1) / b);
    }
}
