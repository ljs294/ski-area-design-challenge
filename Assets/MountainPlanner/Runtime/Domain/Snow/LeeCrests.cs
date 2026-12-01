using System;
using System.Collections.Generic;

namespace MountainPlanner.Domain.Snow
{
    /// <summary>
    /// Task 4.08 PR C-c (wind lips and cornices): the lee crests, where the site's loading winds round the snow over a break
    /// into a lip and, on the best of them, a cornice hanging out over the drop. Found once at open from the natural
    /// ground on a <see cref="Spacing"/> grid (the caller's local metres, x east, z north):
    /// - <b>The break:</b> the line where the ground steepens past <see cref="BreakDegrees"/> (marching squares over the slope,
    ///   from central differences over 8 m), its outward direction downhill.
    /// - <b>The score</b> (0-1) of each point on it, the product of: the lee's alignment with the loading winds (the site's
    ///   storm and clearing winds); gentle ground just behind (a crest's top, not the foot of a slope); a tall drop ahead;
    ///   nothing much higher upwind (open fetch, not a bench under a summit); and no forest.
    /// - <b>Lines</b> shorter than <see cref="MinLineMetres"/> are dropped and the score is smoothed along each line.
    /// - <b>The lip map:</b> per texel the signed distance to the nearest scored crest (+ toward the lee, within
    ///   <see cref="Reach"/>) and that crest's score, which the snow shell's lip and the cornices read on the GPU.
    /// The same ground and winds give the same crests (no randomness, a stable order).
    /// </summary>
    public sealed class LeeCrests
    {
        public const double Spacing = 2;
        /// <summary>Where the lee steepens past this the lip sits (degrees).</summary>
        public const double BreakDegrees = 32;
        /// <summary>The slope's baseline: central differences this many grid steps either side (8 m).</summary>
        public const int SlopeSteps = 2;
        /// <summary>The lee's share of the strongest lee (the winds' rose) where a crest starts to score, and scores fully.</summary>
        public const double AlignLeast = 0.35, AlignFull = 0.75;
        /// <summary>The ground behind the break (<see cref="BehindMetres"/> back): gentle under the first slope, not at all past the second (degrees).</summary>
        public const double BehindMetres = 6, BehindGentle = 20, BehindSteep = 30;
        /// <summary>The drop <see cref="DropMetres"/> out over the lee: a lip needs a real wall below it (metres of fall).</summary>
        public const double DropMetres = 16, DropLeast = 6, DropFull = 12;
        /// <summary>A sharp break: the ground falls this much (m, least to full) in the first SharpMetres of the lee, so a
        /// rounded roll on an open slope (no real cornice) doesn't score.</summary>
        public const double SharpMetres = 6, SharpLeast = 3.5, SharpFull = 5.5;
        /// <summary>Upwind fetch: ground higher than the break by these (metres) within <see cref="FetchMetres"/> takes the score away.</summary>
        public const double FetchMetres = 150, FetchStep = 10, RiseLeast = 2, RiseMost = 10;
        /// <summary>Ground rising upwind no steeper than this (degrees) is the wind's own ramp, not shelter (a summit's dome
        /// loads the crest just past it): the rise counts only above this grade.</summary>
        public const double FetchGrade = 25;
        /// <summary>A cornice needs a real face below it: the fall <see cref="DropTallMetres"/> out, least to full (metres).</summary>
        public const double WallLeast = 20, WallFull = 40;
        /// <summary>And a steep top to that face: the fall <see cref="SharpMetres"/> out, least to full (metres; about 37° to 49°),
        /// so a roll over an open slope, however long, keeps a lip only.</summary>
        public const double SteepLeast = 4.5, SteepFull = 7;
        /// <summary>Forest cover (0-1) at and behind the break: none below the first, no crest past the second.</summary>
        public const double CanopyLeast = 0.15, CanopyMost = 0.40;
        /// <summary>Points scoring under this aren't a crest; lines of scored points shorter than <see cref="MinLineMetres"/> are dropped.</summary>
        public const double ScoreLeast = 0.15, MinLineMetres = 20;
        /// <summary>The lip map's reach either side of a crest (metres).</summary>
        public const double Reach = 12;
        /// <summary>How many passes of [1 2 1] smooth the score along each line.</summary>
        public const int SmoothPasses = 3;
        /// <summary>
        /// The cornices go to the site's best crests (owner, 2026-12-01: about the top 10-20 %): a point's cornice share rises
        /// from 0 to 1 as its score's rank among the site's scored crest length goes from the first share to the second.
        /// </summary>
        public const double CorniceRankStart = 0.84, CorniceRankFull = 0.94;
        /// <summary>The wall's height past <see cref="DropFull"/> ranks a crest higher, up to this fall (m) in <see cref="DropTallMetres"/>.</summary>
        public const double DropTall = 60, DropTallMetres = 64;

        /// <summary>A point on a break line: where (local metres), the ground's height there, the outward (downhill) direction and its score.</summary>
        public struct Point
        {
            public double X, Z, Height, OutX, OutZ, Score;
            /// <summary>How much of a steep face lies below it (0-1, <see cref="WallLeast"/>, <see cref="SteepLeast"/>): only a crest over one carries a cornice.</summary>
            public double Wall;
            /// <summary>Its cornice's share (0-1): the best crests' (<see cref="CorniceRankStart"/>).</summary>
            public double Cornice;
        }

        public readonly double West, South;
        /// <summary>The lip map's size in texels (<see cref="Spacing"/> each, texel (i, j)'s centre at West + (i + 0.5) Spacing).</summary>
        public readonly int Width, Depth;
        /// <summary>The break lines' points and segments (pairs of point indices); points under <see cref="ScoreLeast"/> score 0.</summary>
        public readonly List<Point> Points = new List<Point>();
        public readonly List<(int A, int B)> Segments = new List<(int, int)>();
        /// <summary>The lip map, row j's texel i at [j × Width + i]: signed metres to the nearest crest (+ lee), its score (0 none) and its cornice share.</summary>
        public readonly float[] Distance, Score, Cornice;
        /// <summary>The texels any crest reaches: [I0, I1) × [J0, J1), empty when there's none.</summary>
        public int I0, J0, I1, J1;

        LeeCrests(double west, double south, int width, int depth)
        {
            West = west;
            South = south;
            Width = width;
            Depth = depth;
            Distance = new float[width * depth];
            Score = new float[width * depth];
            Cornice = new float[width * depth];
            for (int k = 0; k < Distance.Length; k++) Distance[k] = (float)Reach;
        }

        /// <summary>
        /// The lee strength of a downhill direction (unit x east, z north) under the winds: the rose's weights (8, the octant
        /// the wind comes FROM, grid north first, clockwise) times how squarely the direction faces downwind, as a share of
        /// the strongest direction's.
        /// </summary>
        public sealed class Rose
        {
            const int Steps = 72;
            readonly double[] _lee = new double[Steps];

            /// <param name="turnDegrees">Added to each octant's direction: a true-north rose on a grid turned by the convergence.</param>
            public Rose(IReadOnlyList<double> fromOctants, double turnDegrees = 0)
            {
                if (fromOctants.Count != 8) throw new ArgumentException("eight octants", nameof(fromOctants));
                double most = 0;
                for (int s = 0; s < Steps; s++)
                {
                    double a = s * (2 * Math.PI / Steps), ox = Math.Sin(a), oz = Math.Cos(a);
                    double sum = 0;
                    for (int o = 0; o < 8; o++)
                    {
                        double toward = (o * 45 + turnDegrees) * (Math.PI / 180) + Math.PI;   // the wind from octant o blows toward its opposite
                        sum += fromOctants[o] * Math.Max(0, ox * Math.Sin(toward) + oz * Math.Cos(toward));
                    }
                    _lee[s] = sum;
                    most = Math.Max(most, sum);
                }
                for (int s = 0; s < Steps; s++) _lee[s] = most > 0 ? _lee[s] / most : 0;
            }

            /// <summary>0-1: 1 the most loaded lee.</summary>
            public double Lee(double outX, double outZ)
            {
                double a = Math.Atan2(outX, outZ);   // clockwise from north
                if (a < 0) a += 2 * Math.PI;
                double f = a / (2 * Math.PI) * Steps;
                int s0 = (int)Math.Floor(f) % Steps, s1 = (s0 + 1) % Steps;
                double t = f - Math.Floor(f);
                return _lee[s0] * (1 - t) + _lee[s1] * t;
            }
        }

        /// <summary>
        /// Finds the crests over the box (local metres; <paramref name="height"/> and <paramref name="canopy"/> take x east,
        /// z north and may be asked a little past it). Blocks of the grid are worked one at a time, so a large site needs
        /// little memory.
        /// </summary>
        public static LeeCrests Find(Func<double, double, double> height, Func<double, double, double> canopy, Rose winds,
                                     double west, double south, double width, double depth)
        {
            int nx = Math.Max(1, (int)Math.Round(width / Spacing)), nz = Math.Max(1, (int)Math.Round(depth / Spacing));
            var crests = new LeeCrests(west, south, nx, nz);
            var points = new Dictionary<long, int>();
            double breakTan = Math.Tan(BreakDegrees * Math.PI / 180);
            const int Block = 128, Pad = SlopeSteps;
            // Node (i, j) at (west + i Spacing, south + j Spacing), i in [0, nx], j in [0, nz]; cell (i, j) spans nodes i..i+1, j..j+1.
            for (int bj = 0; bj < nz; bj += Block)
                for (int bi = 0; bi < nx; bi += Block)
                {
                    int ci1 = Math.Min(nx, bi + Block), cj1 = Math.Min(nz, bj + Block);
                    int hw = ci1 - bi + 1 + 2 * Pad, hd = cj1 - bj + 1 + 2 * Pad;
                    var h = new double[hw * hd];
                    for (int j = 0; j < hd; j++)
                        for (int i = 0; i < hw; i++)
                            h[j * hw + i] = height(west + (bi + i - Pad) * Spacing, south + (bj + j - Pad) * Spacing);
                    int gw = ci1 - bi + 1, gd = cj1 - bj + 1;
                    var gx = new double[gw * gd];
                    var gz = new double[gw * gd];
                    var f = new double[gw * gd];
                    for (int j = 0; j < gd; j++)
                        for (int i = 0; i < gw; i++)
                        {
                            int c = (j + Pad) * hw + i + Pad;
                            double dx = (h[c + SlopeSteps] - h[c - SlopeSteps]) / (2 * SlopeSteps * Spacing);
                            double dz = (h[c + SlopeSteps * hw] - h[c - SlopeSteps * hw]) / (2 * SlopeSteps * Spacing);
                            gx[j * gw + i] = dx;
                            gz[j * gw + i] = dz;
                            f[j * gw + i] = Math.Sqrt(dx * dx + dz * dz) - breakTan;
                        }

                    int Edge(int i, int j, bool north) // a node's edge east (false) or north (true), by global node
                    {
                        long id = (((long)(bj + j) * (nx + 1) + bi + i) << 1) | (north ? 1L : 0L);
                        if (points.TryGetValue(id, out int k)) return k;
                        int a = j * gw + i, b = north ? a + gw : a + 1;
                        double t = f[a] / (f[a] - f[b]);
                        double x = west + (bi + i + (north ? 0 : t)) * Spacing, z = south + (bj + j + (north ? t : 0)) * Spacing;
                        double ex = gx[a] + (gx[b] - gx[a]) * t, ez = gz[a] + (gz[b] - gz[a]) * t;
                        double len = Math.Sqrt(ex * ex + ez * ez);
                        double ux = len > 0 ? -ex / len : 0, uz = len > 0 ? -ez / len : 1;
                        var p = new Point { X = x, Z = z, Height = height(x, z), OutX = ux, OutZ = uz };
                        p.Score = ScoreAt(height, canopy, winds, p);
                        p.Wall = p.Score > 0
                            ? SmoothStep(WallLeast, WallFull, p.Height - height(x + ux * DropTallMetres, z + uz * DropTallMetres))
                              * SmoothStep(SteepLeast, SteepFull, p.Height - height(x + ux * SharpMetres, z + uz * SharpMetres))
                            : 0;
                        k = crests.Points.Count;
                        crests.Points.Add(p);
                        points[id] = k;
                        return k;
                    }

                    for (int j = 0; j < gd - 1; j++)
                        for (int i = 0; i < gw - 1; i++)
                        {
                            double f00 = f[j * gw + i], f10 = f[j * gw + i + 1], f01 = f[(j + 1) * gw + i], f11 = f[(j + 1) * gw + i + 1];
                            int mask = (f00 > 0 ? 1 : 0) | (f10 > 0 ? 2 : 0) | (f11 > 0 ? 4 : 0) | (f01 > 0 ? 8 : 0);
                            if (mask == 0 || mask == 15) continue;
                            // The cell's crossed edges: south (i,j east), east (i+1,j north), north (i,j+1 east), west (i,j north).
                            int S() => Edge(i, j, false);
                            int E() => Edge(i + 1, j, true);
                            int N() => Edge(i, j + 1, false);
                            int W() => Edge(i, j, true);
                            switch (mask)
                            {
                                case 1: case 14: crests.Segments.Add((W(), S())); break;
                                case 2: case 13: crests.Segments.Add((S(), E())); break;
                                case 3: case 12: crests.Segments.Add((W(), E())); break;
                                case 4: case 11: crests.Segments.Add((E(), N())); break;
                                case 6: case 9: crests.Segments.Add((S(), N())); break;
                                case 7: case 8: crests.Segments.Add((W(), N())); break;
                                case 5: case 10:
                                    // A saddle: the mean of the corners picks which pairs join.
                                    bool high = (f00 + f10 + f01 + f11) > 0;
                                    if ((mask == 5) == high) { crests.Segments.Add((W(), N())); crests.Segments.Add((S(), E())); }
                                    else { crests.Segments.Add((W(), S())); crests.Segments.Add((E(), N())); }
                                    break;
                            }
                        }
                }
            crests.Smooth();
            crests.DropShortLines();
            crests.RankCornices();
            crests.Raster();
            return crests;
        }

        static double SmoothStep(double a, double b, double x)
        {
            double t = Math.Max(0, Math.Min(1, (x - a) / (b - a)));
            return t * t * (3 - 2 * t);
        }

        /// <summary>The score of a break point (0-1), the product of the five tests (class summary).</summary>
        public static double ScoreAt(Func<double, double, double> height, Func<double, double, double> canopy, Rose winds, Point p)
            => ScoreParts(height, canopy, winds, p, null);

        /// <summary>
        /// The score's parts at a break point, for the review's log: align, gentle, drop (with its sharp and tall parts), open
        /// and clear, then the raw numbers they come from (the lee's strength, the ground's slope behind, the falls 6, 16 and
        /// 64 m out, the rise over the fetch's grade, the canopy).
        /// </summary>
        public static string Explain(Func<double, double, double> height, Func<double, double, double> canopy, Rose winds, Point p)
        {
            var parts = new double[11];
            double score = ScoreParts(height, canopy, winds, p, parts);
            return FormattableString.Invariant(
                $"score {score:F2} = align {parts[0]:F2} x gentle {parts[1]:F2} x drop {parts[2]:F2} x open {parts[3]:F2} x clear {parts[4]:F2} (lee {parts[5]:F2}, {parts[6]:F0} deg behind, falls {parts[7]:F1}/{parts[8]:F1}/{parts[9]:F1} m at 6/16/64 m, rise {parts[10]:F1} m)");
        }

        // parts null: the score alone, stopping at the first part that's 0. Otherwise every part is worked and kept (Explain).
        static double ScoreParts(Func<double, double, double> height, Func<double, double, double> canopy, Rose winds, Point p, double[] parts)
        {
            bool all = parts != null;
            double lee = winds.Lee(p.OutX, p.OutZ);
            double align = SmoothStep(AlignLeast, AlignFull, lee) * (0.6 + 0.4 * lee);   // a squarer lee ranks higher
            if (align <= 0 && !all) return 0;
            double bx = p.X - p.OutX * BehindMetres, bz = p.Z - p.OutZ * BehindMetres;
            double sx = (height(bx + Spacing, bz) - height(bx - Spacing, bz)) / (2 * Spacing);
            double sz = (height(bx, bz + Spacing) - height(bx, bz - Spacing)) / (2 * Spacing);
            double behind = Math.Atan(Math.Sqrt(sx * sx + sz * sz)) * (180 / Math.PI);
            double gentle = 1 - SmoothStep(BehindGentle, BehindSteep, behind);
            if (gentle <= 0 && !all) return 0;
            double fall16 = p.Height - height(p.X + p.OutX * DropMetres, p.Z + p.OutZ * DropMetres);
            double drop = SmoothStep(DropLeast, DropFull, fall16);
            if (drop <= 0 && !all) return 0;
            double fall6 = p.Height - height(p.X + p.OutX * SharpMetres, p.Z + p.OutZ * SharpMetres);
            drop *= SmoothStep(SharpLeast, SharpFull, fall6);
            if (drop <= 0 && !all) return 0;
            double fall64 = p.Height - height(p.X + p.OutX * DropTallMetres, p.Z + p.OutZ * DropTallMetres);
            drop *= 0.6 + 0.4 * SmoothStep(DropFull, DropTall, fall64);   // a taller wall ranks higher
            double rise = 0, grade = Math.Tan(FetchGrade * Math.PI / 180);
            for (double t = FetchStep; t <= FetchMetres; t += FetchStep)
                rise = Math.Max(rise, height(p.X - p.OutX * t, p.Z - p.OutZ * t) - p.Height - grade * t);
            double open = 1 - SmoothStep(RiseLeast, RiseMost, rise);
            double trees = Math.Max(canopy(p.X, p.Z), canopy(bx, bz));
            double clear = 1 - SmoothStep(CanopyLeast, CanopyMost, trees);
            double score = align * gentle * drop * open * clear;
            if (all)
            {
                parts[0] = align; parts[1] = gentle; parts[2] = drop; parts[3] = open; parts[4] = clear;
                parts[5] = lee; parts[6] = behind; parts[7] = fall6; parts[8] = fall16; parts[9] = fall64; parts[10] = rise;
            }
            return score < ScoreLeast ? 0 : score;
        }

        /// <summary>The score smoothed along each line ([1 2 1] over its neighbours), so a cornice doesn't flicker in size.</summary>
        void Smooth()
        {
            int n = Points.Count;
            var neighbours = new List<int>[n];
            foreach (var (a, b) in Segments)
            {
                (neighbours[a] ??= new List<int>(2)).Add(b);
                (neighbours[b] ??= new List<int>(2)).Add(a);
            }
            var s = new double[n];
            for (int k = 0; k < n; k++) s[k] = Points[k].Score;
            var next = new double[n];
            for (int pass = 0; pass < SmoothPasses; pass++)
            {
                for (int k = 0; k < n; k++)
                {
                    double sum = 2 * s[k], weight = 2;
                    if (neighbours[k] != null) foreach (int m in neighbours[k]) { sum += s[m]; weight += 1; }
                    next[k] = s[k] > 0 ? sum / weight : 0;   // a point that isn't a crest stays one that isn't
                }
                (s, next) = (next, s);
            }
            for (int k = 0; k < n; k++)
            {
                var p = Points[k];
                p.Score = s[k] < ScoreLeast ? 0 : s[k];
                Points[k] = p;
            }
        }

        /// <summary>Lines of scored segments shorter than <see cref="MinLineMetres"/> lose their score.</summary>
        void DropShortLines()
        {
            int n = Points.Count;
            var parent = new int[n];
            for (int k = 0; k < n; k++) parent[k] = k;
            int Root(int k) { while (parent[k] != k) k = parent[k] = parent[parent[k]]; return k; }
            foreach (var (a, b) in Segments)
                if (Points[a].Score > 0 && Points[b].Score > 0)
                {
                    int ra = Root(a), rb = Root(b);
                    if (ra != rb) parent[Math.Max(ra, rb)] = Math.Min(ra, rb);
                }
            var length = new double[n];
            foreach (var (a, b) in Segments)
                if (Points[a].Score > 0 && Points[b].Score > 0)
                    length[Root(a)] += Math.Sqrt(Sq(Points[a].X - Points[b].X) + Sq(Points[a].Z - Points[b].Z));
            for (int k = 0; k < n; k++)
                if (Points[k].Score > 0 && length[Root(k)] < MinLineMetres)
                {
                    var p = Points[k];
                    p.Score = 0;
                    Points[k] = p;
                }
        }

        static double Sq(double v) => v * v;

        /// <summary>Each scored point's cornice share from its score's rank in the site's scored crest length (ties by order found).</summary>
        void RankCornices()
        {
            var lengths = new List<(double Score, double Metres)>();
            double total = 0;
            foreach (var (a, b) in Segments)
            {
                var pa = Points[a];
                var pb = Points[b];
                if (pa.Score <= 0 || pb.Score <= 0) continue;
                double l = Math.Sqrt(Sq(pa.X - pb.X) + Sq(pa.Z - pb.Z));
                lengths.Add((Math.Round((pa.Score * pa.Wall + pb.Score * pb.Wall) / 2, 3), l));   // scores a thousandth apart tie
                total += l;
            }
            if (total <= 0) return;
            var sorted = lengths.ToArray();
            Array.Sort(sorted, (x, y) => x.Score.CompareTo(y.Score));
            var scores = new double[sorted.Length];
            var below = new double[sorted.Length];   // the length scoring under each entry
            double run = 0;
            for (int k = 0; k < sorted.Length; k++) { scores[k] = sorted[k].Score; below[k] = run; run += sorted[k].Metres; }
            for (int k = 0; k < Points.Count; k++)
            {
                var p = Points[k];
                if (p.Score <= 0) continue;
                // The share of the length scoring at most this (ties count as below: a site of one even crest is all corniced).
                double s = Math.Round(p.Score * p.Wall, 3);
                if (s <= 0) continue;   // no steep face below: a lip only
                int at = Array.BinarySearch(scores, s);
                if (at < 0) at = ~at - 1;   // the last entry scoring under it
                else while (at + 1 < scores.Length && scores[at + 1] == s) at++;
                double rank = at < 0 ? 0 : (below[at] + sorted[at].Metres) / total;
                p.Cornice = SmoothStep(CorniceRankStart, CorniceRankFull, rank);
                Points[k] = p;
            }
        }

        /// <summary>The lip map: each texel within <see cref="Reach"/> of a scored segment takes the nearest one's signed distance and score.</summary>
        void Raster()
        {
            var best = new float[Width * Depth];
            for (int k = 0; k < best.Length; k++) best[k] = float.MaxValue;
            I0 = Width; J0 = Depth; I1 = 0; J1 = 0;
            foreach (var (a, b) in Segments)
            {
                var pa = Points[a];
                var pb = Points[b];
                if (pa.Score <= 0 || pb.Score <= 0) continue;
                double ox = pa.OutX + pb.OutX, oz = pa.OutZ + pb.OutZ, ol = Math.Sqrt(ox * ox + oz * oz);
                if (ol < 1e-9) continue;
                ox /= ol; oz /= ol;
                double sx = pb.X - pa.X, sz = pb.Z - pa.Z, sl2 = sx * sx + sz * sz;
                int i0 = Math.Max(0, (int)Math.Floor((Math.Min(pa.X, pb.X) - Reach - West) / Spacing));
                int i1 = Math.Min(Width, (int)Math.Ceiling((Math.Max(pa.X, pb.X) + Reach - West) / Spacing));
                int j0 = Math.Max(0, (int)Math.Floor((Math.Min(pa.Z, pb.Z) - Reach - South) / Spacing));
                int j1 = Math.Min(Depth, (int)Math.Ceiling((Math.Max(pa.Z, pb.Z) + Reach - South) / Spacing));
                for (int j = j0; j < j1; j++)
                    for (int i = i0; i < i1; i++)
                    {
                        double x = West + (i + 0.5) * Spacing, z = South + (j + 0.5) * Spacing;
                        double t = sl2 > 0 ? Math.Max(0, Math.Min(1, ((x - pa.X) * sx + (z - pa.Z) * sz) / sl2)) : 0;
                        double cx = pa.X + sx * t, cz = pa.Z + sz * t;
                        double d = Math.Sqrt(Sq(x - cx) + Sq(z - cz));
                        if (d > Reach) continue;
                        int k = j * Width + i;
                        if (d >= best[k]) continue;
                        best[k] = (float)d;
                        double side = (x - cx) * ox + (z - cz) * oz;
                        Distance[k] = (float)(side >= 0 ? d : -d);
                        Score[k] = (float)(pa.Score + (pb.Score - pa.Score) * t);
                        Cornice[k] = (float)(pa.Cornice + (pb.Cornice - pa.Cornice) * t);
                        I0 = Math.Min(I0, i); J0 = Math.Min(J0, j); I1 = Math.Max(I1, i + 1); J1 = Math.Max(J1, j + 1);
                    }
            }
            if (I1 <= I0) { I0 = J0 = I1 = J1 = 0; }
        }

        /// <summary>The length of scored break line (metres) and the share of it with a cornice (any share).</summary>
        public (double Metres, double Share) Lines()
        {
            double all = 0, over = 0;
            foreach (var (a, b) in Segments)
            {
                var pa = Points[a];
                var pb = Points[b];
                if (pa.Score <= 0 || pb.Score <= 0) continue;
                double l = Math.Sqrt(Sq(pa.X - pb.X) + Sq(pa.Z - pb.Z));
                all += l;
                if (pa.Cornice > 0 && pb.Cornice > 0) over += l;
            }
            return (all, all > 0 ? over / all : 0);
        }
    }
}
