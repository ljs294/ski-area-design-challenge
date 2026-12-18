using System;
using MountainPlanner.Domain.Snow;

namespace MountainPlanner.Simulation
{
    /// <summary>SN-20 v3 (owner 2026-11-18): a trail's snow, as the board reads it. None until the first hour has rated it.</summary>
    public enum TrailSnowLabel : byte
    {
        None = 0,
        /// <summary>A skiable line top to bottom with no walk, and <see cref="Pacing.ReadyCover"/> of the trail covered.</summary>
        Covered = 1,
        /// <summary>Many bare patches but skiable all the way down; in the late season, also a trail with a walk.</summary>
        Marginal = 2,
        /// <summary>It can't be skied top to bottom.</summary>
        Bare = 3,
    }

    /// <summary>
    /// Task 4.07 B1 part 2b: the trails' readiness and the snow the guests ski (SN-16 v3, SN-20 v3, GU-07 v2, GU-17 v2).
    /// - **Once an hour** (the roll, after the trail work): each segment's snow rating by ability band, and each trail's
    ///   skiable line. The line walks the trail top to bottom in rows one fine cell deep; a row's covered stretches at
    ///   least <see cref="Pacing.LineWidthMm"/> wide (or the row's own width, where the trail is narrower) count, and a row
    ///   is reached when one of them overlaps a reached stretch of the row above. A row with none is walked.
    /// - **At the flip** (with the lifts; SN-20 v4): Auto opens a Covered trail and keeps a Marginal one open; Open opens
    ///   anything but Bare; Closed closes; Bare closes a trail whatever its switch. A switch acts at once, per segment (a
    ///   shaped line's switch wins over its run's). The first close by Bare of an open trail after the season's midpoint
    ///   starts the late season (the player's own close never does), when a trail with a walk is Marginal and the walk
    ///   costs time and pull (exp(−(feet ÷ L)²)).
    /// - A world without the trail snow keeps the stand-ins: every built trail ready, and the same quality everywhere.
    /// - Saved since 2c (sidecar v12): the board, the guests' snow table and the late season come back live at once, so a
    ///   reopened world hashes and routes as the one that saved.
    /// </summary>
    public sealed partial class SimWorld
    {
        /// <summary>exp(−x²) in ‰ for x = 0, 0.1, … 3.0 (the walk's pull), interpolated between.</summary>
        static readonly int[] WalkPull =
        {
            1000, 990, 961, 914, 852, 779, 698, 613, 527, 445, 368, 298, 237, 185, 141, 105,
            77, 56, 39, 27, 18, 12, 8, 5, 3, 2, 1, 1, 0, 0, 0,
        };

        // per layout trail
        TrailSnowLabel[] _trailLabel = Array.Empty<TrailSnowLabel>();
        int[] _trailWalkMm = Array.Empty<int>(), _trailCoverPermille = Array.Empty<int>(), _trailQuality = Array.Empty<int>();
        long[] _trailQSum = Array.Empty<long>();
        byte[] _trailMainType = Array.Empty<byte>();
        int[] _trailRainCells = Array.Empty<int>();
        int[] _trailNetOf = Array.Empty<int>();
        bool[] _trailGroomedNow = Array.Empty<bool>();
        int[] _typeCount = new int[16];
        /// <summary>
        /// Task 4.07 B2, per layout trail: the trail card's one-line surface (SN-21 v1's summary, short): bits 0–3 the main
        /// type, bit 4 moguls on a quarter of its covered cells, bit 5 some ice (a tenth, when ice isn't the main type).
        /// Shown, never hashed or saved: a reopened save works it out again from the snow it takes back.
        /// </summary>
        byte[] _trailSurf = Array.Empty<byte>();
        /// <summary>The same per trail of the design's network (the snapshot's <see cref="SimSnapshot.TrailSnow"/>).</summary>
        byte[] _trailSurfNet = Array.Empty<byte>();
        /// <summary>Moves whenever what the trail card reads may have (the snapshot copies <see cref="SimSnapshot.TrailSnow"/> then).</summary>
        long _trailCardStamp = 1;

        /// <summary>The surface bits from a trail's covered-cell counts.</summary>
        static byte PackSurface(int main, int ice, int bumpy, int covered)
        {
            if (covered == 0) return 0;
            int bits = main & 15;
            if (bumpy * 4 >= covered) bits |= SurfaceMoguls;
            if (main != (int)SnowType.IS && ice * 10 >= covered) bits |= SurfaceIce;
            return (byte)bits;
        }

        internal const int SurfaceMoguls = 16, SurfaceIce = 32;

        /// <summary>A layout trail's surface bits from its fine cells now (a reopened save's, before its first hour).</summary>
        byte SurfaceOf(int t)
        {
            var fine = _fine;
            long cover = CoverUm(t);
            Array.Clear(_typeCount, 0, _typeCount.Length);
            int covered = 0, ice = 0, bumpy = 0;
            for (int k = _trailStart[t]; k < _trailStart[t + 1]; k++)
            {
                int f = _trailOrder[k];
                if (!CoveredCell(f, cover)) continue;
                covered++;
                int type = fine.Type[f] & 15;
                _typeCount[type]++;
                if (type == (int)SnowType.IS) ice++;
                if (fine.Moguls[f] >= Pacing.TasteMogulMin && fine.Moguls[f] > 0) bumpy++;
            }
            int main = 0;
            for (int y = 1; y < _typeCount.Length; y++) if (_typeCount[y] > _typeCount[main]) main = y;
            return PackSurface(main, ice, bumpy, covered);
        }

        /// <summary>Every layout trail's surface again, onto the board (after a reopened save's snow comes back).</summary>
        void SurfacesNow()
        {
            if (_fine == null || _trailLayout == null) return;
            for (int t = 0; t < _trailLayout.Trails; t++)
            {
                _trailSurf[t] = SurfaceOf(t);
                int k = t < _trailNetOf.Length ? _trailNetOf[t] : -1;
                if (k >= 0 && k < _trailSurfNet.Length) _trailSurfNet[k] = _trailSurf[t];
            }
            _trailCardStamp++;
        }

        /// <summary>The trail card's bytes into <paramref name="s"/>, for its first <paramref name="trails"/> trails, when they moved.</summary>
        void WriteTrailCards(SimSnapshot s, int trails)
        {
            if (s.TrailSnowStamp == _trailCardStamp) return;
            bool live = TrailBoardLive;
            for (int k = 0; k < trails && k < s.TrailSnow.Length; k++)
            {
                int b = 0;
                if (live && k < _trailOpenNet.Length && _trailOpenNet[k] != 0) b |= SimSnapshot.TrailSnowOpen;
                if (live && k < _trailSurfNet.Length) b |= _trailSurfNet[k];
                s.TrailSnow[k] = (byte)b;
            }
            WriteTrailGrass(s, trails);   // task 4.29
            s.TrailSnowStamp = _trailCardStamp;
        }
        // a row across a trail, and the reached and current stretches (lateral mm, lo and hi cell centres)
        /// <summary>Task 4.34: each trail row's fine cells across it, left to right (then by index), in <see cref="_trailOrder"/>'s
        /// positions, sorted once when the layout arrives (the hour's lines used to sort every row every hour); and at a row's
        /// first position, where the row ends.</summary>
        int[] _rowCells = Array.Empty<int>(), _rowEnd = Array.Empty<int>();
        /// <summary>Per entry of <c>_trailOrder</c>, set at a row's first entry: the trail's own shape breaks the line there
        /// (with every cell covered), so the line restarts without a walk (see <see cref="FindShapeBreaks"/>).</summary>
        bool[] _shapeBreak = Array.Empty<bool>();
        /// <summary>
        /// Task 4.34: a trail's own scratch for the hour's rating, so the trails rate side by side on the snow crew: its type
        /// counts, its reached and current stretches (sized for its widest row), and the surface event it found (sent after
        /// every trail is rated, in the trails' order, as the one loop sent them).
        /// </summary>
        sealed class RateScratch
        {
            public readonly int[] TypeCount = new int[16];
            /// <summary>Task 4.34: the segment the run of cells is on, and its sums by band so far (written to the shared
            /// tables once per run: threads adding a cell at a time to neighbouring entries fought over their cache lines).</summary>
            public long[] EdgeSum = Array.Empty<long>();
            public int[] ReachLo, ReachHi, CurLo, CurHi;
            public bool Event;
            public int EventTrail;
            public long EventValue;
        }

        RateScratch[] _rateScratch = Array.Empty<RateScratch>();

        // per edge of the guests' network: the rating by band, and the walk on a Marginal trail
        int[] _edgeQuality = Array.Empty<int>(), _edgeQCells = Array.Empty<int>(), _edgeWalkMm = Array.Empty<int>();
        long[] _edgeQSum = Array.Empty<long>();
        SimNetwork _edgeTableNet;
        /// <summary>The shape hash of the network the guests' table was rated on (0: none). By shape, not by object
        /// (finding B2c-2: every design send made a new network and dropped the table to the stand-in), so a reopened save's
        /// table holds on the same network as soon as it arrives.</summary>
        ulong _edgeTableShape;

        // per trail of the design's network
        SimNetwork _trailMapNet;
        /// <summary>The trail ids the board's arrays are in (the mapped network's, or a reopened save's until it maps).</summary>
        ulong[] _boardIds = Array.Empty<ulong>();
        /// <summary>A reopened save's board, live before the layout and its fine snow come back (2c).</summary>
        bool _trailBoardRestored;
        byte[] _trailOpenNet = Array.Empty<byte>(), _trailLabelNet = Array.Empty<byte>();
        int[] _trailWalkFtNet = Array.Empty<int>(), _trailCoverNet = Array.Empty<int>(), _trailQualityNet = Array.Empty<int>();
        bool _lateSeason;
        int _lateDay;
        int _trailsCovered, _trailsMarginal, _trailsBare;

        /// <summary>Whether the late season has started (SN-20 v3), and on which face day of the label year.</summary>
        public bool LateSeason => _lateSeason;

        /// <summary>A layout trail's label (tests and the readout).</summary>
        internal TrailSnowLabel TrailLabelOf(int t) => t >= 0 && t < _trailLabel.Length ? _trailLabel[t] : TrailSnowLabel.None;
        internal int TrailWalkMmOf(int t) => t >= 0 && t < _trailWalkMm.Length ? _trailWalkMm[t] : 0;
        /// <summary>Tests: a trail's band-mean snow quality this hour, and its packed surface line.</summary>
        internal string TrailRatingOf(int t) => t >= 0 && t < _trailQuality.Length ? $"{_trailQuality[t]}/{_trailSurf[t]}/{_trailMainType[t]}" : "";
        internal int TrailCoverPermilleOf(int t) => t >= 0 && t < _trailCoverPermille.Length ? _trailCoverPermille[t] : 0;

        /// <summary>The readiness scratch for a new layout (allocates: a layout arrives as a command, never per hour).</summary>
        void AllocReadiness(TrailSnowLayout layout)
        {
            int n = layout.Trails;
            _trailLabel = new TrailSnowLabel[n];
            _trailWalkMm = new int[n]; _trailCoverPermille = new int[n]; _trailQuality = new int[n];
            _trailQSum = new long[n]; _trailMainType = new byte[n]; _trailRainCells = new int[n];
            _trailGroomedNow = new bool[n];
            _trailSurf = new byte[n];
            _trailNetOf = new int[n];
            for (int t = 0; t < n; t++) _trailNetOf[t] = -1;
            // The board stays (it's per trail of the design's network, not of the layout): only the layout's trails map again.
            for (int t = 0; t < n; t++)
                for (int k = 0; k < _boardIds.Length; k++)
                    if (_boardIds[k] == layout.TrailId[t]) { _trailNetOf[t] = k; break; }
            SortRows(layout);
            _rateScratch = new RateScratch[n];
            for (int t = 0; t < n; t++)
            {
                int widest = 1;   // the trail's widest row: a row has at most as many stretches as cells
                for (int i = _trailStart[t]; i < _trailStart[t + 1]; i = _rowEnd[i]) widest = Math.Max(widest, _rowEnd[i] - i);
                _rateScratch[t] = new RateScratch
                {
                    ReachLo = new int[widest], ReachHi = new int[widest], CurLo = new int[widest], CurHi = new int[widest],
                };
            }
            _edgeOwnerNet = null;
            _shapeBreak = new bool[_trailOrder.Length];
            _rowPassMm = new int[_trailOrder.Length];
            for (int t = 0; t < n; t++) RateTrail(t, shapeOnly: true);
            PushShapes(layout);   // SN-23 v6: the rows' ribbons and the gun snow beside them
            SeamShapes(layout);   // task 4.38, SN-39: where each trail's snow meets another's
            _edgeTableNet = null;
            _edgeTableShape = 0;
            _trailCardStamp++;
        }

        /// <summary>Task 4.34: the layout's rows, each sorted across (the order the lines read them in; it never changes with the snow).</summary>
        void SortRows(TrailSnowLayout layout)
        {
            int total = _trailOrder.Length, s = layout.FineMetres * 1000;
            _rowCells = new int[total];
            _rowEnd = new int[total];
            var lat = layout.LateralMm;
            var along = layout.AlongMm;
            for (int t = 0; t < layout.Trails; t++)
                for (int i = _trailStart[t], z = _trailStart[t + 1]; i < z;)
                {
                    int row = along[_trailOrder[i]] / s, j = i;
                    while (j < z && along[_trailOrder[j]] / s == row) { _rowCells[j] = _trailOrder[j]; j++; }
                    // Across the row, left to right (then by index: stable bytes).
                    for (int x = i + 1; x < j; x++)
                    {
                        int v = _rowCells[x], y = x - 1;
                        while (y >= i && (lat[_rowCells[y]] > lat[v] || (lat[_rowCells[y]] == lat[v] && _rowCells[y] > v))) { _rowCells[y + 1] = _rowCells[y]; y--; }
                        _rowCells[y + 1] = v;
                    }
                    _rowEnd[i] = j;
                    i = j;
                }
        }

        /// <summary>
        /// The hour's ratings and lines (the roll, after the wear and the grooming). Task 4.34: each trail's rating and line
        /// read only the snow and write only that trail's own numbers (and its own segments'), so they run as units on the
        /// snow crew, idle at the roll; the surface events go out after, in the trails' order. The same bytes for any thread
        /// count. A network whose segment spans two trails (none drawn so far) rates them one after another, as before.
        /// </summary>
        void RateTrails()
        {
            bool edges = RateEdgesBegin();
            int n = _trailLayout.Trails;
            int threads = Math.Min(n, SnowThreadsNow > 0 ? SnowThreadsNow : Pacing.SnowThreads);
            if (threads > 1 && EachSegmentOneTrail(edges))
            {
                if (Profile != null) Profile.RateCrewHours++;
                _rateJob ??= new TrailRateJob(this);
                _rateJob.Threads = threads;
                _rateJob.Units = n;
                SnowCrew.Start(_rateJob);
                _rateJob.Done.Wait();
                if (_rateJob.Error != null)
                {
                    var e = _rateJob.Error;
                    _rateJob.Error = null;
                    throw new InvalidOperationException("The trails' ratings failed.", e);
                }
            }
            else
                for (int t = 0; t < n; t++) RateOne(t);
            for (int t = 0; t < n; t++)
            {
                var sc = _rateScratch[t];
                if (!sc.Event) continue;
                sc.Event = false;
                Events.Add(Tick, SimEventType.TrailSurfaceChanged, sc.EventTrail, sc.EventValue);
            }
            RateEdgesEnd(edges);
            GrassPackedHour();   // task 4.29 (SN-35): a trail open or groomed this hour is packed today
            Array.Clear(_trailGroomedNow, 0, _trailGroomedNow.Length);
        }

        /// <summary>One trail's hour: its surface and band means, then its line, walk and label.</summary>
        void RateOne(int t)
        {
            var prof = Profile;
            long t0 = prof?.Now ?? 0;
            RateEdgeTrail(t, _rateScratch[t]);
            long t1 = prof?.Now ?? 0;
            RateTrail(t);
            if (prof != null)
            {
                long t2 = prof.Now;
                System.Threading.Interlocked.Add(ref prof.RateEdgeUs, t1 - t0);
                System.Threading.Interlocked.Add(ref prof.RateLineUs, t2 - t1);
                long cells = _trailStart[t + 1] - _trailStart[t];
                if (cells > prof.RateBiggest) prof.RateBiggest = cells;
            }
        }

        /// <summary>Task 4.34: the trails' ratings as the snow crew's units (one phase, a trail a unit).</summary>
        sealed class TrailRateJob : SnowJob
        {
            readonly SimWorld _world;
            internal TrailRateJob(SimWorld world) { _world = world; }
            internal override void RunUnit(int unit) => _world.RateOne(unit);
            internal override bool PhaseDone() => true;
        }

        TrailRateJob _rateJob;
        SimNetwork _edgeOwnerNet;
        TrailSnowLayout _edgeOwnerLayout;
        bool _edgeOwnerOk;
        ulong _edgeOwnerShape;

        /// <summary>Whether every segment's fine cells are one trail's (so no two trails add to one segment's sums at once).
        /// Worked out once per network and layout (allocates then only).</summary>
        bool EachSegmentOneTrail(bool edges)
        {
            if (!edges) return true;
            var net = _edgeTableNet;
            var L = _trailLayout;
            if (_edgeOwnerNet == net && _edgeOwnerLayout == L && _edgeOwnerShape == net.ShapeHash) return _edgeOwnerOk;
            var owner = new int[_edgeQCells.Length];
            for (int e = 0; e < owner.Length; e++) owner[e] = -1;
            bool ok = true;
            for (int t = 0; t < L.Trails && ok; t++)
                for (int k = _trailStart[t]; k < _trailStart[t + 1]; k++)
                {
                    int e = L.Edge[_trailOrder[k]];
                    if (e < 0 || e >= owner.Length) continue;
                    if (owner[e] < 0) owner[e] = t;
                    else if (owner[e] != t) { ok = false; break; }
                }
            _edgeOwnerNet = net; _edgeOwnerLayout = L; _edgeOwnerShape = net.ShapeHash; _edgeOwnerOk = ok;
            return ok;
        }

        long CoverUm(int t) => (long)CoverMm(t) * 1000;

        bool CoveredCell(int f, long coverUm)
        {
            // Task 4.34 (the same answer as DepthUm(f) >= coverUm, without its division): floor(a / b) >= c is a >= c × b.
            var fine = _fine;
            int swe = fine.Swe[f];
            if (swe <= 0) return false;
            int den = fine.Density[f];
            return den == 0 ? coverUm <= 0 : (long)swe * 1000 * FineSnow.DensityOne >= coverUm * den;
        }

        /// <summary>
        /// SN-16 v3 with GU-07 v2's taste: a covered fine cell's quality for a band (‰): the type's base × its age, × the
        /// passes, × the moguls for the bands below the trail's posted band; experts like powder and moguls, beginners
        /// don't like moguls or ice.
        /// </summary>
        int CellQuality(int f, int band, int posted)
        {
            var fine = _fine;
            int type = fine.Type[f];
            var qb = Pacing.QualityBase;
            if (type <= 0 || type > qb.Length) return 0;
            long q = (long)qb[type - 1] * Math.Max(Pacing.QualityAgeFloor, 1000 - Pacing.QualityAgePerHour * fine.Age[f]) / 1000;
            q = q * Math.Max(Pacing.QualityPassFloor, 1000 - (long)fine.Passes[f] * Pacing.QualityPassTenths / 10) / 1000;
            if ((fine.Flags[f] & FineSnow.PushedGreen) != 0) q = q * Pacing.GreenPushQuality / 1000;   // SN-27 v2 (task 4.25)
            int moguls = fine.Moguls[f];
            if (band < posted) q = q * (1000 - (long)Pacing.QualityMogulPermille * moguls / 255) / 1000;
            bool bumpy = moguls >= Pacing.TasteMogulMin && moguls > 0;
            if (band == Pacing.Bands - 1 && (type == (int)SnowType.P || bumpy)) q = q * Pacing.TasteExpert / 1000;
            else if (band == 0 && (type == (int)SnowType.IS || bumpy)) q = q * Pacing.TasteBeginner / 1000;
            return (int)q;
        }

        /// <summary>Each segment's rating by band (uncovered cells count 0), and each trail's band mean and main surface: the
        /// hour's sums cleared (task 4.34: then <see cref="RateEdgeTrail"/> per trail, then <see cref="RateEdgesEnd"/>).</summary>
        bool RateEdgesBegin()
        {
            var L = _trailLayout;
            var net = _guestsNetwork;
            bool edges = net != null && L.NetworkHash == net.TrailHash;
            int bands = Pacing.Bands;
            if (edges)
            {
                int n = net.EdgeFrom.Length;
                if (_edgeQCells.Length != n)
                {
                    _edgeQuality = new int[n * bands]; _edgeQSum = new long[n * bands];
                    _edgeQCells = new int[n]; _edgeWalkMm = new int[n];
                }
                Array.Clear(_edgeQSum, 0, _edgeQSum.Length);
                Array.Clear(_edgeQCells, 0, _edgeQCells.Length);
                Array.Clear(_edgeWalkMm, 0, _edgeWalkMm.Length);
                _edgeTableNet = net;
                _edgeTableShape = net.ShapeHash;
            }
            else { _edgeTableNet = null; _edgeTableShape = 0; }
            Array.Clear(_trailQSum, 0, _trailQSum.Length);
            Array.Clear(_trailRainCells, 0, _trailRainCells.Length);
            return edges;
        }

        /// <summary>One trail's part of the segments' sums, its band mean and its main surface (its event waits in its scratch).</summary>
        void RateEdgeTrail(int t, RateScratch sc)
        {
            var L = _trailLayout;
            var fine = _fine;
            bool edges = _edgeTableNet != null;
            int bands = Pacing.Bands;
            var qb = Pacing.QualityBase;
            int ageFloor = Pacing.QualityAgeFloor, agePerHour = Pacing.QualityAgePerHour, passFloor = Pacing.QualityPassFloor;
            int passTenths = Pacing.QualityPassTenths, greenPush = Pacing.GreenPushQuality, mogulPermille = Pacing.QualityMogulPermille;
            int mogulMin = Pacing.TasteMogulMin, tasteExpert = Pacing.TasteExpert, tasteBeginner = Pacing.TasteBeginner;
            long cover = CoverUm(t);
            var typeCount = sc.TypeCount;
            Array.Clear(typeCount, 0, typeCount.Length);
            int covered = 0, ice = 0, bumpy = 0, rain = 0;
            long qSum = 0;
            // The run's segment and its sums (integer sums: written once a run, the same totals).
            if (sc.EdgeSum.Length != bands) sc.EdgeSum = new long[bands];
            var edgeSum = sc.EdgeSum;
            int runEdge = -1, runCells = 0;
            var edgeQCells = _edgeQCells; var edgeQSum = _edgeQSum;
            var order = _trailOrder; var edgeOf = L.Edge;
            var swe = fine.Swe; var den = fine.Density; var types = fine.Type; var mogulsOf = fine.Moguls; var flags = fine.Flags;
            var age = fine.Age; var passes = fine.Passes;
            for (int k = _trailStart[t], kEnd = _trailStart[t + 1]; k < kEnd; k++)
            {
                int f = order[k];
                int e = edgeOf[f];
                bool onEdge = edges && e >= 0 && e < edgeQCells.Length;
                if (onEdge && e != runEdge)
                {
                    if (runEdge >= 0) FlushEdge(runEdge, runCells, edgeSum, edgeQCells, edgeQSum, bands);
                    runEdge = e; runCells = 0;
                }
                if (onEdge) runCells++;
                // CoveredCell, inline: floor(depth) >= cover without the division.
                int w0 = swe[f];
                if (w0 <= 0) continue;
                int d0 = den[f];
                if (!(d0 == 0 ? cover <= 0 : (long)w0 * 1000 * FineSnow.DensityOne >= cover * d0)) continue;
                covered++;
                int type = types[f];
                typeCount[type & 15]++;
                if ((type & 15) == (int)SnowType.IS) ice++;
                int moguls = mogulsOf[f];
                if (moguls >= mogulMin && moguls > 0) bumpy++;
                if ((flags[f] & FineSnow.RainWet) != 0) rain++;
                int posted = onEdge && e < _fitBand.Length ? _fitBand[e] : 0;
                // Task 4.34: CellQuality's steps with the cell's base worked out once for every band (it was once a band).
                if (type <= 0 || type > qb.Length) continue;   // every band 0: nothing to add
                long q0 = (long)qb[type - 1] * Math.Max(ageFloor, 1000 - agePerHour * age[f]) / 1000;
                q0 = q0 * Math.Max(passFloor, 1000 - (long)passes[f] * passTenths / 10) / 1000;
                if ((flags[f] & FineSnow.PushedGreen) != 0) q0 = q0 * greenPush / 1000;
                long qMogul = q0 * (1000 - (long)mogulPermille * moguls / 255) / 1000;
                bool bumpyCell = moguls >= mogulMin && moguls > 0;
                bool expert = type == (int)SnowType.P || bumpyCell, beginner = type == (int)SnowType.IS || bumpyCell;
                long mean = 0;
                for (int b = 0; b < bands; b++)
                {
                    long qb2 = b < posted ? qMogul : q0;
                    if (b == bands - 1 && expert) qb2 = qb2 * tasteExpert / 1000;
                    else if (b == 0 && beginner) qb2 = qb2 * tasteBeginner / 1000;
                    int q = (int)qb2;
                    mean += q;
                    if (onEdge) edgeSum[b] += q;
                }
                qSum += mean / bands;
            }
            if (runEdge >= 0) FlushEdge(runEdge, runCells, edgeSum, edgeQCells, edgeQSum, bands);
            _trailQSum[t] += qSum;
            _trailRainCells[t] += rain;
            int cells = _trailStart[t + 1] - _trailStart[t];
            _trailQuality[t] = cells == 0 ? 0 : (int)(_trailQSum[t] / cells);
            // The main surface (SN-21's majority), and a change of it with its cause (WX-52): groomed tonight, rain, else nature.
            int main = 0;
            for (int y = 1; y < typeCount.Length; y++) if (typeCount[y] > typeCount[main]) main = y;
            if (covered == 0) main = 0;
            _trailSurf[t] = PackSurface(main, ice, bumpy, covered);   // task 4.07 B2: the card's line, never hashed
            if (main != _trailMainType[t])
            {
                int cause = _trailGroomedNow[t] ? 1 : _trailRainCells[t] * 2 > covered ? 2 : 0;
                if (_trailMainType[t] != 0 || main != 0)
                {
                    // Sent by RateTrails once every trail is rated, in the trails' order.
                    sc.Event = true;
                    sc.EventTrail = NetIndexOf(t);
                    sc.EventValue = (long)main + ((long)cause << 8);
                }
                _trailMainType[t] = (byte)main;
            }
        }

        /// <summary>A run of one segment's cells into the hour's sums (then its sums cleared for the next run).</summary>
        static void FlushEdge(int e, int cells, long[] sum, int[] qCells, long[] qSum, int bands)
        {
            qCells[e] += cells;
            for (int b = 0; b < bands; b++) { qSum[e * bands + b] += sum[b]; sum[b] = 0; }
        }

        /// <summary>The segments' ratings by band from the hour's sums (after every trail).</summary>
        void RateEdgesEnd(bool edges)
        {
            if (!edges) return;
            int bands = Pacing.Bands;
            for (int e = 0; e < _edgeQCells.Length; e++)
                for (int b = 0; b < bands; b++)
                    _edgeQuality[e * bands + b] = _edgeQCells[e] == 0 ? StandInQuality : (int)(_edgeQSum[e * bands + b] / _edgeQCells[e]);
        }

        /// <summary>
        /// SN-20 v3: one trail's skiable line, its walk and its label. With <paramref name="shapeOnly"/> (once, when the layout
        /// arrives) every cell counts as covered and it marks the rows where the trail's own shape breaks the line: near a join
        /// a row one cell deep holds only the scattered cells the other trail doesn't own, or it shifts aside from the row above
        /// (the drawn Jackson Hole broke 13 of its 20 trails so, at 100 % cover, 2026-11-19). The line restarts there without a
        /// walk: only bare snow walks.
        /// </summary>
        /// <summary>
        /// SN-20 v5: at each row's first position, how wide a covered line must be there to open the trail: one groomer
        /// pass (<see cref="Pacing.GroomPassMm"/>), or the row's own widest unbroken stretch where the trail is narrower.
        /// From the layout's shape, with <see cref="_shapeBreak"/>.
        /// </summary>
        int[] _rowPassMm = Array.Empty<int>();

        void RateTrail(int t, bool shapeOnly = false)
        {
            var L = _trailLayout;
            var sc = _rateScratch[t];
            int[] reachLo = sc.ReachLo, reachHi = sc.ReachHi, curLo = sc.CurLo, curHi = sc.CurHi;
            int a = _trailStart[t], z = _trailStart[t + 1];
            if (z <= a) { if (!shapeOnly) _trailLabel[t] = TrailSnowLabel.None; return; }
            int s = L.FineMetres * 1000;
            long cover = CoverUm(t);
            var lat = L.LateralMm;
            bool edges = _edgeTableNet != null;
            int coveredCells = 0, reached = 0;
            long walk = 0;
            bool walking = true;   // from the top: rows before the line starts are walked
            bool passWide = true;  // SN-20 v5: the line is a groomer pass wide at every row it crosses
            var rb = _rowCells;
            for (int i = a; i < z;)
            {
                // The row across, left to right (sorted once with the layout: SortRows).
                int j = _rowEnd[i], n = j - i, o = i;
                long own = (long)lat[rb[o + n - 1]] - lat[rb[o + 0]] + s;
                long need = Math.Min(Pacing.LineWidthMm, own);
                // The row's covered stretches wide enough for the line (neighbours across a row lie within 1.5 cells).
                int cn = 0;
                long widest = 0;
                for (int k = 0; k < n;)
                {
                    if (!shapeOnly && !CoveredCell(rb[o + k], cover)) { k++; continue; }
                    int st = k++;
                    coveredCells++;
                    while (k < n && (shapeOnly || CoveredCell(rb[o + k], cover)) && (long)lat[rb[o + k]] - lat[rb[o + k - 1]] <= s * 3 / 2) { coveredCells++; k++; }
                    long w = (long)lat[rb[o + k - 1]] - lat[rb[o + st]] + s;
                    if (w > widest) widest = w;
                    if (w >= need) { curLo[cn] = lat[rb[o + st]]; curHi[cn] = lat[rb[o + k - 1]]; cn++; }
                }
                if (shapeOnly) _rowPassMm[i] = (int)Math.Min(Pacing.GroomPassMm, widest);
                // Reached: any stretch after a walk (the line starts again), else one overlapping a reached stretch above.
                int rn = 0;
                if (cn > 0)
                {
                    if (walking || (!shapeOnly && _shapeBreak[i])) { rn = cn; walking = false; }
                    else
                        for (int c = 0; c < cn; c++)
                            for (int p = 0; p < reached; p++)
                                if (curLo[c] <= (long)reachHi[p] + s && reachLo[p] <= (long)curHi[c] + s)
                                {
                                    curLo[rn] = curLo[c]; curHi[rn] = curHi[c]; rn++;
                                    break;
                                }
                }
                if (shapeOnly && rn == 0) { _shapeBreak[i] = true; rn = cn; walking = cn == 0; }
                if (shapeOnly) { }
                else if (rn == 0 && _shapeBreak[i]) walking = true;   // the shape's own break, with no line: no walk, restart below
                else if (rn == 0)
                {
                    walking = true;
                    walk += s;
                    int e = L.Edge[rb[o + 0]];
                    if (edges && e >= 0 && e < _edgeWalkMm.Length) _edgeWalkMm[e] += s;
                }
                if (rn > 0)
                {
                    long line = 0;   // the widest stretch of the line on this row
                    for (int c = 0; c < rn; c++) { reachLo[c] = curLo[c]; reachHi[c] = curHi[c]; line = Math.Max(line, (long)curHi[c] - curLo[c] + s); }
                    reached = rn;
                    if (!shapeOnly && line < _rowPassMm[i]) passWide = false;
                }
                i = j;
            }
            if (shapeOnly) return;
            int cells = z - a;
            int share = (int)((long)coveredCells * 1000 / cells);
            _trailCoverPermille[t] = share;
            _trailWalkMm[t] = (int)Math.Min(int.MaxValue, walk);
            TrailSnowLabel label;
            if (coveredCells == 0) label = TrailSnowLabel.Bare;
            // SN-20 v5 (owner 2026-12-02, finding F4: "Auto opening should not require perfect wall to wall coverage"):
            // Covered is the line unbroken and either 90 % of the trail's cells covered, as before, or the line a groomer
            // pass wide all the way down (what a push lays first, SN-23 v6).
            else if (walk == 0) label = share >= Pacing.ReadyCover || passWide ? TrailSnowLabel.Covered : TrailSnowLabel.Marginal;
            else label = _lateSeason && FeetOf(walk) <= 2L * WalkToleranceFt() ? TrailSnowLabel.Marginal : TrailSnowLabel.Bare;
            _trailLabel[t] = label;
        }

        static int FeetOf(long mm) => (int)Math.Min(int.MaxValue, mm * 10 / 3048);

        /// <summary>SN-20 v3: the late season's walk tolerance today, feet (its start value before the late season).</summary>
        int WalkToleranceFt()
        {
            if (!_lateSeason) return Pacing.LateWalkStartFt;
            int day = FaceDayNow % Calendar.YearFaceDays;
            int span = Math.Max(1, Calendar.April1FaceDay - _lateDay);
            int x = Math.Max(0, Math.Min(span, day - _lateDay));
            return Pacing.LateWalkStartFt + (Pacing.LateWalkEndFt - Pacing.LateWalkStartFt) * x / span;
        }

        /// <summary>The design network's index of a layout trail (−1 before the first board, or a trail it doesn't have).</summary>
        int NetIndexOf(int t) => t >= 0 && t < _trailNetOf.Length ? _trailNetOf[t] : -1;

        /// <summary>
        /// The trails' board at the hour's flip (before the lifts', so their way down reads it): Auto opens at Covered and
        /// keeps a Marginal trail open; Bare closes. A change rebuilds the guests' routes; the first close by Bare after the
        /// midpoint starts the late season.
        /// </summary>
        void BoardTrails()
        {
            if (_fine == null) return;
            var net = Design.Network;
            if (net == null) return;
            var L = _trailLayout;
            MapBoard(net);
            int day = FaceDayNow % Calendar.YearFaceDays;
            if (_lateSeason && day < _lateDay) _lateSeason = false;   // a new label year
            bool changed = false, closedByBare = false;
            _trailsCovered = _trailsMarginal = _trailsBare = 0;
            int walkL = WalkToleranceFt();
            for (int t = 0; t < L.Trails; t++)
            {
                int k = _trailNetOf[t];
                if (k < 0) continue;
                var label = _trailLabel[t];
                byte was = _trailOpenNet[k];
                byte open = label == TrailSnowLabel.Bare ? (byte)0
                          : label == TrailSnowLabel.Covered ? (byte)1
                          : label == TrailSnowLabel.Marginal ? (was == 0 ? (byte)0 : (byte)1)
                          : was;
                if ((byte)label != _trailLabelNet[k] && label != TrailSnowLabel.None)
                    Events.Add(Tick, SimEventType.TrailReadinessChanged, k, (long)label + ((long)open << 8));
                if ((open != 0) != (was != 0)) changed = true;
                // SN-20 v4: only a trail that was open to skiers (by its switch too) and goes Bare starts the late
                // season; the player's own close never does (owner, 2c Q3).
                bool runWasOpen = k < _trailRunOpen.Length ? _trailRunOpen[k] != 0 : was != 0;
                if (runWasOpen && label == TrailSnowLabel.Bare) closedByBare = true;
                _trailOpenNet[k] = open;
                _trailLabelNet[k] = (byte)label;
                _trailWalkFtNet[k] = FeetOf(_trailWalkMm[t]);   // a Bare trail shows its walk too
                _trailCoverNet[k] = _trailCoverPermille[t];
                _trailQualityNet[k] = _trailQuality[t];
                if (k < _trailSurfNet.Length && t < _trailSurf.Length) _trailSurfNet[k] = _trailSurf[t];
                if (label == TrailSnowLabel.Covered) _trailsCovered++;
                else if (label == TrailSnowLabel.Marginal) _trailsMarginal++;
                else if (label == TrailSnowLabel.Bare) _trailsBare++;
            }
            _lastClosedByBare = closedByBare;
            int mid = (Calendar.December1FaceDay + Calendar.April1FaceDay) / 2;
            if (closedByBare && !_lateSeason && Phase == SeasonPhase.Season && day >= mid)
            {
                _lateSeason = true;
                _lateDay = day;
                Events.Add(Tick, SimEventType.LateSeasonStarted, -1, day);
            }
            if (RefreshTrailRuns()) changed = true;
            if (changed) GuestBoardChanged();
            _trailCardStamp++;   // the hour's board and surfaces (task 4.07 B2's card)
        }

        /// <summary>
        /// The board's per-trail arrays for <paramref name="net"/>'s trails, by trail id: a design change keeps every trail's
        /// open state, label, walk, cover and rating (finding B2c-3: it kept only the open state, so every label fired its
        /// event again at the next hour). A new trail starts unrated and open, as the stand-in had it.
        /// </summary>
        void MapBoard(SimNetwork net)
        {
            int n = net.TrailIds.Length;
            if (_trailMapNet == net && _trailOpenNet.Length == n) return;
            var oldIds = _boardIds;
            var oldOpen = _trailOpenNet; var oldLabel = _trailLabelNet;
            var oldWalk = _trailWalkFtNet; var oldCover = _trailCoverNet; var oldQuality = _trailQualityNet;
            var oldSurf = _trailSurfNet;
            _trailOpenNet = new byte[n]; _trailLabelNet = new byte[n]; _trailSurfNet = new byte[n];
            _trailWalkFtNet = new int[n]; _trailCoverNet = new int[n]; _trailQualityNet = new int[n];
            for (int k = 0; k < n; k++)
            {
                _trailOpenNet[k] = 2;   // not yet rated: open, as the stand-in had it
                if (oldIds == null) continue;
                for (int o = 0; o < oldIds.Length && o < oldOpen.Length && o < oldLabel.Length; o++)
                    if (oldIds[o] == net.TrailIds[k])
                    {
                        _trailOpenNet[k] = oldOpen[o]; _trailLabelNet[k] = oldLabel[o];
                        _trailWalkFtNet[k] = oldWalk[o]; _trailCoverNet[k] = oldCover[o]; _trailQualityNet[k] = oldQuality[o];
                        if (o < oldSurf.Length) _trailSurfNet[k] = oldSurf[o];
                        break;
                    }
            }
            var L = _trailLayout;
            if (L != null)
                for (int t = 0; t < L.Trails && t < _trailNetOf.Length; t++)
                {
                    _trailNetOf[t] = -1;
                    for (int k = 0; k < n; k++) if (net.TrailIds[k] == L.TrailId[t]) { _trailNetOf[t] = k; break; }
                }
            _trailMapNet = net;
            _boardIds = net.TrailIds;
            _trailCardStamp++;
        }

        /// <summary>
        /// SN-20 v4: whether skiers may take an edge of <paramref name="net"/> (a path always). Closed shuts it; Bare shuts
        /// it whatever the switch; Open opens anything else; Auto follows the board (Covered opens, Marginal stays as it
        /// was). Without the trail snow the board is the stand-in, every trail ready, so only Closed shuts.
        /// </summary>
        bool EdgeReady(SimNetwork net, int edge)
        {
            int t = net.EdgeTrail[edge];
            if (t < 0) return true;
            var sws = net.EdgeSwitch;
            byte sw = edge < sws.Length ? sws[edge] : (byte)0;
            if (sw == SwitchClosed) return false;
            if (t < _trailPushNet.Length && _trailPushNet[t] != 0) return false;   // SN-20 v6: being pushed
            if (!TrailBoardLive || t >= _trailOpenNet.Length) return true;
            if (_trailLabelNet[t] == (byte)TrailSnowLabel.Bare) return false;
            return sw == SwitchOpen || _trailOpenNet[t] != 0;
        }

        const byte SwitchOpen = (byte)Domain.Design.TrailSwitch.Open, SwitchClosed = (byte)Domain.Design.TrailSwitch.Closed;

        /// <summary>Whether the trail board is live: the trail snow is in, or a reopened save brought its board (2c).</summary>
        bool TrailBoardLive => _fine != null || _trailBoardRestored;

        /// <summary>
        /// SN-20 v6 (task 4.37, owner 2026-12-06): per trail of the design's network, 1 while the trail is in Push. It is
        /// closed to skiers from the moment the owner chooses Push until the push is done, whatever its switch, so every
        /// shift may work it. Filled from the grooming orders by <see cref="RefreshTrailRuns"/>.
        /// </summary>
        byte[] _trailPushNet = Array.Empty<byte>();

        /// <summary>Whether a design-network trail is closed for its push (tests, the snapshot).</summary>
        internal bool TrailPushed(int trail) => trail >= 0 && trail < _trailPushNet.Length && _trailPushNet[trail] != 0;

        void MapPushed(int n)
        {
            if (_trailPushNet.Length != n) _trailPushNet = new byte[n]; else Array.Clear(_trailPushNet, 0, n);
            var L = _trailLayout;
            if (L == null || _gOrder.Length != L.Trails) return;
            for (int t = 0; t < L.Trails && t < _trailNetOf.Length; t++)
            {
                int k = _trailNetOf[t];
                if (k >= 0 && k < n && _gOrder[t] == (byte)GroomOrder.Push) _trailPushNet[k] = 1;
            }
        }

        /// <summary>Per trail of the design's network: open when any edge of it is (<see cref="EdgeReady"/>).</summary>
        byte[] _trailRunOpen = Array.Empty<byte>();
        byte[] _runScratch = Array.Empty<byte>();

        /// <summary>
        /// The per-trail open table, again from the edges (an hour's board, a design, a switch: at once, never waiting for
        /// the hour). True when a trail's open state changed. Allocates only when the number of trails does.
        /// </summary>
        bool RefreshTrailRuns()
        {
            var net = Design?.Network;
            if (net == null)
            {
                bool had = _trailRunOpen.Length > 0;
                _trailRunOpen = Array.Empty<byte>();
                return had;
            }
            if (TrailBoardLive) MapBoard(net);
            int n = net.TrailIds.Length;
            MapPushed(n);
            bool changed = false;
            if (_trailRunOpen.Length != n) { _trailRunOpen = new byte[n]; changed = true; }
            if (_runScratch.Length < n) _runScratch = new byte[n];
            Array.Clear(_runScratch, 0, n);
            for (int e = 0; e < net.EdgeFrom.Length; e++)
            {
                int t = net.EdgeTrail[e];
                if (t >= 0 && t < n && EdgeReady(net, e)) _runScratch[t] = 1;
            }
            for (int k = 0; k < n; k++)
                if (_trailRunOpen[k] != _runScratch[k]) { _trailRunOpen[k] = _runScratch[k]; changed = true; }
            return changed;
        }

        /// <summary>SN-20 v4's readiness of a design-network trail: any of its edges open (every trail without a network).</summary>
        internal bool TrailReady(int trail) => trail < 0 || trail >= _trailRunOpen.Length || _trailRunOpen[trail] != 0;

        /// <summary>Built trails open to skiers (the snapshot's <c>TrailsReady</c>).</summary>
        int TrailsReadyNow()
        {
            int built = Design.BuiltTrails;
            int closed = 0;
            for (int k = 0; k < _trailRunOpen.Length; k++) if (_trailRunOpen[k] == 0) closed++;
            return Math.Max(0, built - closed);
        }

        /// <summary>Whether the guests' rating table is for the network they stand on.</summary>
        bool EdgeTableLive => TrailBoardLive && _edgeTableShape != 0 && _guestsNetwork != null && _edgeTableShape == _guestsNetwork.ShapeHash
                              && _edgeQCells.Length == _guestsNetwork.EdgeFrom.Length;

        /// <summary>The label of an edge's trail on the guests' network (None without the trail snow).</summary>
        TrailSnowLabel EdgeLabel(int edge)
        {
            if (!TrailBoardLive) return TrailSnowLabel.None;
            int t = _guestsNetwork.EdgeTrail[edge];
            return t >= 0 && t < _trailLabelNet.Length ? (TrailSnowLabel)_trailLabelNet[t] : TrailSnowLabel.None;
        }

        /// <summary>GU-07 v2: the walk's pull on an edge's trail, exp(−(feet ÷ L)²) in ‰ (1000 with no walk).</summary>
        int WalkFactorOf(int edge)
        {
            if (!TrailBoardLive) return 1000;
            int t = _guestsNetwork.EdgeTrail[edge];
            if (t < 0 || t >= _trailWalkFtNet.Length || _trailWalkFtNet[t] <= 0) return 1000;
            return WalkPullOf(_trailWalkFtNet[t], WalkToleranceFt());
        }

        /// <summary>exp(−(feet ÷ L)²) in ‰, from the table (integer only: the same on every machine).</summary>
        internal static int WalkPullOf(int feet, int toleranceFt)
        {
            if (feet <= 0) return 1000;
            long x = (long)feet * 100 / Math.Max(1, toleranceFt);   // hundredths of L
            if (x >= (WalkPull.Length - 1) * 10) return 0;
            int i = (int)(x / 10), r = (int)(x % 10);
            return WalkPull[i] + (WalkPull[i + 1] - WalkPull[i]) * r / 10;
        }

        /// <summary>Tests: rate the trails now (between hours), and set the late season.</summary>
        internal void RateTrailsNow() { if (_fine != null) RateTrails(); }
        /// <summary>Tests: the readout's trail numbers now, as the hour's roll does.</summary>
        internal void SummariseNow() { if (_fine != null) Summarise(); }
        /// <summary>Tests: rate the trails and set the board now, as the hour's flip does.</summary>
        internal void BoardTrailsNow() { if (_fine != null) { RateTrails(); BoardTrails(); } }
        /// <summary>Tests: whether the last board closed an open trail by Bare (what starts the late season after the midpoint).</summary>
        internal bool LastBoardClosedByBare => _lastClosedByBare;
        bool _lastClosedByBare;
        /// <summary>Tests: <see cref="EdgeReady"/> on the design's network, and the per-trail table again.</summary>
        internal bool EdgeReadyOf(int edge) => Design?.Network != null && EdgeReady(Design.Network, edge);
        internal bool RefreshTrailRunsNow() => RefreshTrailRuns();
        internal void SetLateSeason(bool on, int day) { _lateSeason = on; _lateDay = day; }

        /// <summary>GU-09: the walk on a Marginal trail's segment, ticks (0 on any other).</summary>
        int EdgeWalkTicks(int edge)
        {
            if (!EdgeTableLive || edge >= _edgeWalkMm.Length || _edgeWalkMm[edge] <= 0 || EdgeLabel(edge) != TrailSnowLabel.Marginal) return 0;
            long ms = (long)_edgeWalkMm[edge] * 1000 / Math.Max(1, Pacing.WalkSpeedMmS);
            return MsToTicks((int)Math.Min(int.MaxValue, ms), 1000);
        }

        /// <summary>GU-04: the mean rating over the open trails' segments (the stand-in without the trail snow).</summary>
        int OpenTrailQuality()
        {
            if (!EdgeTableLive) return StandInQuality;
            var net = _guestsNetwork;
            long sum = 0; int n = 0, bands = Pacing.Bands;
            for (int e = 0; e < _edgeQCells.Length; e++)
            {
                if (_edgeQCells[e] == 0 || net.EdgeKindOf[e] != (byte)SimEdgeKind.TrailSegment || !EdgeOpen(e)) continue;
                for (int b = 0; b < bands; b++) sum += _edgeQuality[e * bands + b];
                n += bands;
            }
            return n == 0 ? StandInQuality : (int)(sum / n);
        }

        void HashTrailBoard(ref StateHasher h)
        {
            if (!TrailBoardLive) return;   // the goldens (no trail snow) hash as before
            h.Add(_lateSeason ? 1 : 0); h.Add(_lateDay);
            for (int k = 0; k < _trailOpenNet.Length; k++) { h.Add(_trailOpenNet[k]); h.Add(_trailLabelNet[k]); h.Add(_trailWalkFtNet[k]); }
        }

        void WriteTrailBoard(SimSnapshot s, int k)
        {
            bool live = TrailBoardLive && k < _trailLabelNet.Length;
            if (!live) { s.TrailBoard[k] = 0; s.TrailCoverPct[k] = 0; return; }
            int q = _trailQualityNet[k];
            int word = q >= 800 ? 3 : q >= 600 ? 2 : q >= 400 ? 1 : 0;   // SN-16's words
            s.TrailBoard[k] = (ushort)(Math.Min(0xFFF, _trailWalkFtNet[k]) | ((_trailLabelNet[k] & 3) << 12) | (word << 14));
            s.TrailCoverPct[k] = (byte)(_trailCoverNet[k] / 10);
        }
    }
}
