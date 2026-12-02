using System;
using System.Collections.Generic;

namespace MountainPlanner.Domain.Snowmaking
{
    /// <summary>
    /// SG-03 v3 (task 4.16 round 2, owner 2026-12-01: the guns are fixed, the wind doesn't move their snow, and the whale
    /// stands out from the gun): where a gun's snow lands, as a stencil of cell offsets and integer weights summing to
    /// exactly <see cref="Total"/>, so the tick adds water × weight with no transcendental call (SI-09).
    /// - **Along the aim**, for a throw T: nothing within <see cref="StartShare"/> of T (the gun stays clear), the most at
    ///   <see cref="PeakShare"/>, nothing past <see cref="EndShare"/>; a raised cosine up and another down.
    /// - **Across**, a teardrop: the full width (T ÷ the model's <see cref="GunSpec.WidthDivisor"/>) at the far end, half
    ///   of it nearest the gun; a raised cosine across.
    /// - **A dusting skirt**: <see cref="SkirtPermille"/> of the water falls over the same shape half as wide again and a
    ///   little longer each way, so the whale's edge fades instead of ending in a line.
    /// - **Fixed**: the stencil depends only on the model and the aim (built once a gun, cached by <see cref="Key"/>); the
    ///   wind only stops a gun, above <c>Pacing.GunWindLimitMph</c> (the worker's rule).
    /// Bearings are centidegrees clockwise from north (+Y). Offsets are cells east (+X) and north (+Y) of the gun's cell.
    /// </summary>
    public sealed class GunStencil
    {
        public const int Total = 1 << 16;
        /// <summary>Where the snow starts, peaks and ends along the aim, as shares of the throw.</summary>
        public const double StartShare = 0.25, PeakShare = 0.70, EndShare = 1.15;
        /// <summary>The dusting skirt's share of the water (per mille), how much wider it is, and how far past each end it runs (of T).</summary>
        public const int SkirtPermille = 100;
        public const double SkirtWidth = 1.5, SkirtReach = 0.10;
        const double FtPerMm = 1 / 304.8;

        public readonly int[] Dx, Dy, Weight;
        public int Count => Weight.Length;

        GunStencil(int[] dx, int[] dy, int[] w) { Dx = dx; Dy = dy; Weight = w; }

        /// <summary>The inputs a stencil depends on: equal keys give the same stencil.</summary>
        public static long Key(GunSpec spec, int aimCentideg) => (long)spec.Model * 36_000 + Norm(aimCentideg);

        /// <summary>The landing patch's weight at <paramref name="along"/>, <paramref name="across"/> ft from the gun (0 off it).</summary>
        public static double Shape(GunSpec spec, double along, double across, bool skirt)
        {
            double t = spec.ThrowFt, reach = skirt ? SkirtReach * t : 0;
            double a0 = StartShare * t - reach, peak = PeakShare * t, a1 = EndShare * t + reach;
            if (along <= a0 || along >= a1) return 0;
            double up = along < peak ? (along - a0) / (peak - a0) : (a1 - along) / (a1 - peak);
            double fAlong = 0.5 - 0.5 * Math.Cos(Math.PI * up);
            double grow = (along - StartShare * t) / ((EndShare - StartShare) * t);
            if (grow < 0) grow = 0; else if (grow > 1) grow = 1;
            double half = t / spec.WidthDivisor / 2 * (0.5 + 0.5 * grow) * (skirt ? SkirtWidth : 1);
            double v = Math.Abs(across) / half;
            if (v >= 1) return 0;
            return fAlong * (0.5 + 0.5 * Math.Cos(Math.PI * v));
        }

        /// <summary>The patch's outline (ft east and north of the gun), <paramref name="points"/> around: for the tools' ghost.</summary>
        public static (double x, double y)[] Outline(GunSpec spec, int aimCentideg, int points = 24)
        {
            double t = spec.ThrowFt, aim = Norm(aimCentideg) / 18_000.0 * Math.PI;
            double ax = Math.Sin(aim), ay = Math.Cos(aim);
            int side = Math.Max(2, points / 2);
            var o = new (double, double)[side * 2];
            for (int k = 0; k < side; k++)
            {
                double f = k / (double)(side - 1);
                double along = (StartShare + (EndShare - StartShare) * f) * t;
                double half = t / spec.WidthDivisor / 2 * (0.5 + 0.5 * f) * Math.Sin(Math.PI * Math.Max(0.08, Math.Min(0.92, f)));
                o[k] = (along * ax + half * ay, along * ay - half * ax);
                o[side * 2 - 1 - k] = (along * ax - half * ay, along * ay + half * ax);
            }
            return o;
        }

        /// <summary>Builds the stencil for a gun of <paramref name="spec"/> aimed <paramref name="aimCentideg"/>, on cells of <paramref name="cellMm"/>.</summary>
        public static GunStencil Build(GunSpec spec, int aimCentideg, int cellMm = 1000)
        {
            if (cellMm <= 0) throw new ArgumentOutOfRangeException(nameof(cellMm));
            double cellFt = cellMm * FtPerMm;
            double aim = Norm(aimCentideg) / 18_000.0 * Math.PI;
            double ax = Math.Sin(aim), ay = Math.Cos(aim);   // down the aim
            int reach = (int)Math.Ceiling((EndShare + SkirtReach) * spec.ThrowFt / cellFt) + 1;
            var dx = new List<int>(); var dy = new List<int>(); var core = new List<double>(); var skirt = new List<double>();
            double sumCore = 0, sumSkirt = 0;
            for (int j = -reach; j <= reach; j++)
                for (int i = -reach; i <= reach; i++)
                {
                    // The cell's centre from the gun's cell's centre (the gun stands in its cell).
                    double px = i * cellFt, py = j * cellFt;
                    double along = px * ax + py * ay, across = px * ay - py * ax;
                    double c = Shape(spec, along, across, false), s = Shape(spec, along, across, true);
                    if (c <= 0 && s <= 0) continue;
                    dx.Add(i); dy.Add(j); core.Add(c); skirt.Add(s); sumCore += c; sumSkirt += s;
                }
            int n = core.Count;
            if (n == 0 || sumCore <= 0)   // a throw shorter than a cell: everything one cell down the aim
                return new GunStencil(new[] { (int)Math.Round(ax) }, new[] { (int)Math.Round(ay) }, new[] { Total });
            double skirtShare = sumSkirt > 0 ? SkirtPermille / 1000.0 : 0;
            var raw = new double[n];
            for (int k = 0; k < n; k++) raw[k] = (1 - skirtShare) * core[k] / sumCore + (sumSkirt > 0 ? skirtShare * skirt[k] / sumSkirt : 0);

            // Whole weights summing to Total: floors, then the remainder to the largest fractions (ties by order).
            var weight = new int[n];
            var frac = new double[n];
            long given = 0;
            for (int k = 0; k < n; k++)
            {
                double exact = raw[k] * Total;
                weight[k] = (int)Math.Floor(exact);
                frac[k] = exact - weight[k];
                given += weight[k];
            }
            var order = new int[n];
            for (int k = 0; k < n; k++) order[k] = k;
            Array.Sort(order, (a, b) => { int c = frac[b].CompareTo(frac[a]); return c != 0 ? c : a.CompareTo(b); });
            for (int k = 0; given < Total; k = (k + 1) % n) { weight[order[k]]++; given++; }
            // Drop the cells left with nothing (the skirt's far tips), keeping the order.
            int m = 0;
            for (int k = 0; k < n; k++) if (weight[k] > 0) m++;
            var ox = new int[m]; var oy = new int[m]; var ow = new int[m];
            for (int k = 0, q = 0; k < n; k++) if (weight[k] > 0) { ox[q] = dx[k]; oy[q] = dy[k]; ow[q] = weight[k]; q++; }
            return new GunStencil(ox, oy, ow);
        }

        static int Norm(int centideg) => ((centideg % 36_000) + 36_000) % 36_000;
    }
}
