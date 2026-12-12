using System;
using MountainPlanner.Domain.Snow;

namespace MountainPlanner.Simulation
{
    /// <summary>
    /// Task 4.07 B1 part 2a: the trail snow in the world (SN-03 v3, SN-14 v3, SN-17, SN-23 v3, SN-24 v3, SN-30 v2).
    /// - **The layout** (<see cref="SimCommandKind.SetTrailSnow"/>, a view-sequence command sent after the snow's terrain,
    ///   after every load and when the trails change): the fine field is made over it, keeping the fine cells of every 8 m
    ///   cell the old layout shared and seeding the rest from the 8 m snow. No layout, no fine field: today's bytes.
    /// - **The hour** (<see cref="SnowHour"/>) shares each 8 m cell's change with its block, the melt weighted by packing.
    /// - **Between hours** (at the roll, the job landed): the hour's skier passes wear the lanes, and the night's grooming
    ///   runs at each trail's keyed hour. Each touched block's roll-up is written back to its 8 m cell, and the water the
    ///   8 m cells lost that way is this file's ledger term (<see cref="TrailRemovedToday"/>; saved with the sidecar since 2c).
    /// - Saved since 2c (sidecar v12, <c>SimWorld.TrailSave</c>): a reopened game takes the fine field back when the layout
    ///   arrives. The fine cells aren't in the hash (the hour's job is still writing them when the hash is taken).
    /// </summary>
    /// <summary>A grooming pass's strength (SN-23 v4, task 4.25's light and heavy): its reach along the centreline (mm),
    /// how far it moves snow toward the reach's mean (‰) and how far it packs toward the groomed density (‰); and the
    /// steepest grade (%) it works, 0 for any (task 4.25, GO-04: without a winch a pitch past the winch grade is skipped).</summary>
    public readonly struct GroomStrength
    {
        public readonly int ReachMm, Blend, Pack, MaxGrade;
        /// <summary>A heavy push may work a Bare trail; a light groom skips one (SN-23 v4).</summary>
        public readonly bool Push;
        public GroomStrength(int reachMm, int blend, int pack, bool push, int maxGrade = 0) { ReachMm = reachMm; Blend = blend; Pack = pack; Push = push; MaxGrade = maxGrade; }
        public GroomStrength WithMaxGrade(int grade) => new GroomStrength(ReachMm, Blend, Pack, Push, grade);
        public static GroomStrength Heavy(Pacing p) => new GroomStrength(p.GroomReachMm, p.GroomBlend, p.GroomPack, true);
        public static GroomStrength Light(Pacing p) => new GroomStrength(p.GroomLightReachMm, p.GroomLightBlend, p.GroomPack, false);
    }

    public sealed partial class SimWorld
    {
        TrailSnowLayout _trailLayout;
        FineSnow _fine;
        int[] _trailWeights = Array.Empty<int>(), _trailPasses = Array.Empty<int>();
        // Per trail: its fine cells sorted by distance along (grooming's running window), and where each trail's run starts.
        int[] _trailOrder = Array.Empty<int>(), _trailStart = Array.Empty<int>();
        long[] _groomPrefix = Array.Empty<long>();
        int[] _groomCount = Array.Empty<int>();
        // SN-23 v9: what the nightly groom spreads from the snow a push has worked onto the cells about it (a running
        // difference in along order, µm of water a cell).
        long[] _groomSpread = Array.Empty<long>();
        int[] _groomTarget = Array.Empty<int>();
        // Bug Bash 2, BB58 (review round 1, M6): the water a worked cell keeps so a till leaves it at the depth floor.
        int[] _groomKeep = Array.Empty<int>();
        bool[] _blockTouched = Array.Empty<bool>();
        /// <summary>The blocks the last night's pass worked (the readout's "groomed last night"), and how many trails.</summary>
        bool[] _blockWorked = Array.Empty<bool>();
        int _trailBlocksLastGroom, _trailsLastGroom, _trailBlocksPowder;
        int _trailDay = int.MinValue;
        long _trailRemovedToday, _trailRemovedTotal;
        /// <summary>Fine µm dropped by folds and reseeds (each block's remainder, under 1 µm an 8 m cell: the 8 m snow and its
        /// ledger never held it).</summary>
        long _trailFoldRemainder;
        int _trailDepthMm, _trailPackedPermille, _trailsGroomedToday, _trailBlocksGroomed;

        /// <summary>The fine field (null without a layout or live snow): tests and the readout, between hours only.</summary>
        internal FineSnow FineSnow => _fine;
        /// <summary>Water (8 m µm summed over cells) the trails' wear and grooming took off the 8 m field this face day, and
        /// in all: the snow ledger's own term, saved since 2c (Balance + this = 0).</summary>
        public long TrailRemovedToday => _trailRemovedToday;
        public long TrailRemovedTotal => _trailRemovedTotal;

        bool ApplyTrailSnow(object payload)
        {
            if (!(payload is TrailSnowLayout layout)) return false;
            if (layout.GridWidth <= 0 || layout.GridHeight <= 0) return false;
            if (_wxTerrain != null && (layout.GridWidth != _wxTerrain.Width || layout.GridHeight != _wxTerrain.Depth
                                       || layout.OriginXMm != _wxTerrain.OriginXMm || layout.OriginYMm != _wxTerrain.OriginYMm)) return false;
            JoinSnow();
            _trailLayout = layout;
            GrassLayoutChanged();   // task 4.29: before the ratings read each trail's cover depth
            RebuildFine(keep: true);
            return true;
        }

        /// <summary>Whether the fine field came from a save's trail snow over the same layout (the log).</summary>
        internal ulong TrailLayoutHash => _trailLayout?.Hash() ?? 0;

        /// <summary>
        /// The fine field over the layout: a new <see cref="Domain.Snow.TrailSnowLayout"/>'s blocks keep the old field's
        /// cells where the 8 m cell and the fine size are the same (<paramref name="keep"/>), the rest seeded from the 8 m
        /// snow; old blocks the new layout drops fold back (their remainder, under 1 µm a cell, into the ledger term).
        /// </summary>
        void RebuildFine(bool keep)
        {
            var old = keep ? _fine : null;
            if (!keep) _trailPending = null;   // the 8 m snow was seeded again: a save's trail snow no longer belongs to it
            var saved = old == null ? _trailPending : null;   // 2c: a reopened save's trail snow, waiting for this layout
            var layout = _trailLayout;
            if (layout == null || !Snow.Live || layout.GridWidth != Snow.Width || layout.GridHeight != Snow.Height)
            {
                _fine = null;
                FineAllDue();
                return;
            }
            var fine = new FineSnow(layout);
            if (saved?.Fine != null) AdoptSavedFine(fine, saved.Fine);
            else
                for (int b = 0; b < layout.Blocks; b++)
                {
                    int ob = old != null && old.BlockCells == fine.BlockCells ? old.Layout.BlockOf(layout.BlockCell[b]) : -1;
                    if (ob >= 0) fine.CopyBlock(old, ob, b); else fine.SeedBlock(Snow.Field, b);
                }
            if (old != null)
                for (int ob = 0; ob < old.Layout.Blocks; ob++)
                    if (layout.BlockOf(old.Layout.BlockCell[ob]) < 0) _trailFoldRemainder += old.Fold(ob, Snow.Field);
            _fine = fine;
            FineAllDue();   // task 4.08: the screen's atlas takes the new field
            int bc = fine.BlockCells;
            if (_trailWeights.Length < bc) _trailWeights = new int[bc];
            _blockTouched = new bool[layout.Blocks];
            _blockWorked = new bool[layout.Blocks];
            _trailBlocksLastGroom = 0; _trailsLastGroom = 0;
            // Each trail's fine cells, sorted by (along, index): counted, then placed.
            int trails = layout.Trails, n = fine.Cells;
            _trailStart = new int[trails + 1];
            for (int f = 0; f < n; f++) if (layout.Owner[f] >= 0) _trailStart[layout.Owner[f] + 1]++;
            for (int t = 0; t < trails; t++) _trailStart[t + 1] += _trailStart[t];
            _trailOrder = new int[_trailStart[trails]];
            var at = new int[trails];
            for (int f = 0; f < n; f++) { int t = layout.Owner[f]; if (t >= 0) _trailOrder[_trailStart[t] + at[t]++] = f; }
            var along = layout.AlongMm;
            for (int t = 0; t < trails; t++)
                Array.Sort(_trailOrder, _trailStart[t], _trailStart[t + 1] - _trailStart[t],
                           Comparer.For(along));
            _groomPrefix = new long[_trailOrder.Length + 1];
            _groomTarget = new int[_trailOrder.Length];
            _groomKeep = new int[_trailOrder.Length];
            _groomCount = new int[_trailOrder.Length + 1];
            _groomSpread = new long[_trailOrder.Length + 1];
            AllocReadiness(layout);
            if (saved != null)
            {
                AdoptSavedRatings(saved);
                SurfacesNow();   // task 4.07 B2: the card's surface line from the snow just taken back
                _trailPending = null;
                _trailBoardRestored = false;   // the board is the fine snow's again
            }
            GroomLayoutChanged();   // task 4.25: the grooming's per-trail state follows the trails by id
        }

        /// <summary>Orders fine cells by their distance along, then by index (stable bytes).</summary>
        sealed class Comparer : System.Collections.Generic.IComparer<int>
        {
            readonly int[] _along;
            Comparer(int[] along) { _along = along; }
            public static Comparer For(int[] along) => new Comparer(along);
            public int Compare(int a, int b) { int c = _along[a].CompareTo(_along[b]); return c != 0 ? c : a.CompareTo(b); }
        }

        /// <summary>The hour roll's trail work (before the hour's snow starts): the last hour's wear, then the night's grooming.</summary>
        internal void HourStepTrails(long hour)
        {
            if (_fine == null) return;
            int day = (int)(hour / 24);
            if (day != _trailDay) { _trailDay = day; _trailRemovedToday = 0; _trailsGroomedToday = 0; }
            Array.Clear(_blockTouched, 0, _blockTouched.Length);
            var prof = Profile;
            long t = prof?.Now ?? 0;
            Wear();
            if (prof != null) prof.WearUs += Lap(prof, ref t);
            GroomHour(hour);   // task 4.25: the shifts, Autopilot and the fleet (GO-03…GO-09)
            SlumpGroomed();    // SN-27 v4: a pile whose skirt the groomers cut slumps onto the groomed snow
            if (prof != null) prof.GroomUs += Lap(prof, ref t);
            RollUpTouched();
            if (prof != null) prof.RollUpUs += Lap(prof, ref t);
            Summarise();
            if (prof != null) prof.SummariseUs += Lap(prof, ref t);
            GroomSince();   // task 4.25 PR B (GO-14): the hours since each trail's groom, for the screen
            if (prof != null) prof.GroomSinceUs += Lap(prof, ref t);
            RateTrails();
            if (prof != null) prof.RateUs += Lap(prof, ref t);
        }

        static long Lap(SkipProfile prof, ref long t) { long now = prof.Now, d = now - t; t = now; return d; }

        /// <summary>The readout's trail numbers, once an hour.</summary>
        void Summarise()
        {
            long depth = 0, n = 0, packed = 0, mg = 0, powder = 0;
            if (TrailCellsOnCrew(1, out int chunks))
            {
                // Task 4.34: the chunks' integer sums, added in chunk order (the same totals as one pass).
                var sums = _trailCellsJob.Sums;
                for (int k = 0; k < chunks; k++)
                {
                    depth += sums[k * 5]; n += sums[k * 5 + 1]; packed += sums[k * 5 + 2]; mg += sums[k * 5 + 3]; powder += sums[k * 5 + 4];
                }
            }
            else
            {
                var one = _summaryOne;
                SummariseBlocks(0, _trailLayout.Blocks, one, 0);
                depth = one[0]; n = one[1]; packed = one[2]; mg = one[3]; powder = one[4];
            }
            _trailDepthMm = n == 0 ? 0 : (int)(depth / n / 1000);
            _trailPackedPermille = n == 0 ? 0 : (int)(packed * 1000 / n);
            _trailBlocksGroomed = (int)mg;
            _trailBlocksPowder = (int)powder;
        }

        readonly long[] _summaryOne = new long[5];

        /// <summary>The summary's sums over blocks [b0, b1) and their fine cells, into <paramref name="sums"/> at
        /// <paramref name="at"/>: depth um, trail cells, packed cells, groomed blocks, powder blocks.</summary>
        void SummariseBlocks(int b0, int b1, long[] sums, int at)
        {
            var fine = _fine;
            long depth = 0, n = 0, packed = 0;
            int bc = fine.BlockCells;
            for (int f = b0 * bc, fEnd = Math.Min(fine.Cells, b1 * bc); f < fEnd; f++)
            {
                if (_trailLayout.Owner[f] < 0) continue;
                n++; depth += fine.DepthUm(f);
                if ((fine.Flags[f] & FineSnow.Packed) != 0 && fine.Swe[f] > 0) packed++;
            }
            int mg = 0, powder = 0;
            for (int b = b0; b < b1; b++)
            {
                int c = _trailLayout.BlockCell[b];
                if (Snow.Field.Pack[c].Swe <= 0) continue;
                var t = (SnowType)Snow.Field.Type[c];
                // SN-14 v4: a groomed block is one whose snow carries the groomed finish (PP or MG since a grooming).
                bool groomed = false;
                if (t == SnowType.MG || t == SnowType.PP)
                    for (int f = b * bc; f < b * bc + bc && !groomed; f++) groomed = fine.Swe[f] > 0 && (fine.Flags[f] & FineSnow.GroomMask) != 0;
                if (groomed) mg++;
                else if (t == SnowType.P || t == SnowType.WP || t == SnowType.MM) powder++;
            }
            sums[at] = depth; sums[at + 1] = n; sums[at + 2] = packed; sums[at + 3] = mg; sums[at + 4] = powder;
        }

        /// <summary>
        /// Task 4.34: the trails' hour's per-cell passes (the wear, then the summary) as the snow crew's units, a run of whole
        /// blocks a unit: a unit writes only its own blocks' fine cells and touched flags, and its own sums, so the bytes are
        /// one pass's on any thread count. False (run it on this thread) on one thread or a fine field not in whole blocks.
        /// </summary>
        bool TrailCellsOnCrew(int mode, out int chunks)
        {
            chunks = 0;
            var fine = _fine;
            int blocks = _trailLayout.Blocks;
            int threads = SnowThreadsNow > 0 ? SnowThreadsNow : Pacing.SnowThreads;
            if (threads <= 1 || blocks < 64 || fine.Cells != blocks * fine.BlockCells) return false;
            _trailCellsJob ??= new TrailCellsJob(this);
            var job = _trailCellsJob;
            int per = (blocks + threads * 4 - 1) / (threads * 4);
            chunks = (blocks + per - 1) / per;
            job.Per = per;
            job.Blocks = blocks;
            job.Mode = mode;
            if (job.Sums.Length < chunks * 5) job.Sums = new long[chunks * 5];
            job.Threads = Math.Min(threads, chunks);
            job.Units = chunks;
            SnowCrew.Start(job);
            job.Done.Wait();
            if (job.Error != null)
            {
                var e = job.Error;
                job.Error = null;
                throw new InvalidOperationException("The trails' hour failed.", e);
            }
            return true;
        }

        sealed class TrailCellsJob : SnowJob
        {
            readonly SimWorld _world;
            internal TrailCellsJob(SimWorld world) { _world = world; }
            internal int Mode, Per, Blocks, Edges;
            internal int[] Passes;
            internal long[] Sums = Array.Empty<long>();
            internal override void RunUnit(int unit)
            {
                int b0 = unit * Per, b1 = Math.Min(Blocks, b0 + Per);
                if (Mode == 0) _world.ApplyWearBlocks(Passes, Edges, b0, b1);
                else _world.SummariseBlocks(b0, b1, Sums, unit * 5);
            }
            internal override bool PhaseDone() => true;
        }

        TrailCellsJob _trailCellsJob;

        void WriteTrails(SimSnapshot s)
        {
            s.TrailFineMetres = _fine?.Layout.FineMetres ?? 0;
            s.TrailFineCells = _fine?.Cells ?? 0;
            s.TrailDepthMm = _fine != null ? _trailDepthMm : 0;
            s.TrailPackedPermille = _fine != null ? _trailPackedPermille : 0;
            s.TrailsGroomedToday = _trailsGroomedToday;
            s.TrailBlocks = _fine?.Layout.Blocks ?? 0;
            s.TrailBlocksGroomed = _fine != null ? _trailBlocksGroomed : 0;
            s.TrailBlocksLastGroom = _fine != null ? _trailBlocksLastGroom : 0;
            s.TrailsLastGroom = _fine != null ? _trailsLastGroom : 0;
            s.TrailBlocksPowder = _fine != null ? _trailBlocksPowder : 0;
            s.TrailRemovedTotal = _trailRemovedTotal;
            s.TrailSnowWaiting = TrailSnowWaiting;
            s.TrailBlocksRestored = _trailBlocksRestored;
            s.TrailBlocksReseeded = _trailBlocksReseeded;
            s.TrailsCovered = TrailBoardLive ? _trailsCovered : 0;
            s.TrailsMarginal = TrailBoardLive ? _trailsMarginal : 0;
            s.TrailsBare = TrailBoardLive ? _trailsBare : 0;
            s.LateSeason = TrailBoardLive && _lateSeason;
        }

        /// <summary>SN-24 v3, SN-14 v3 rule 6, SN-17: the hour's passes per segment and lane onto the lane's fine cells.</summary>
        void Wear()
        {
            var net = _guestsNetwork;
            var L = _trailLayout;
            if (net == null || L.NetworkHash != net.ShapeHash) return;
            int lanes = Pacing.WearBands;
            int need = net.EdgeFrom.Length * lanes;
            if (_trailPasses.Length < need) _trailPasses = new int[need];
            TakeHourPasses(_trailPasses);
            ApplyWear(_trailPasses, net.EdgeFrom.Length);
        }

        /// <summary>The wear of <paramref name="passes"/> (per edge × lane, <paramref name="edges"/> edges) on the fine cells.</summary>
        internal void ApplyWear(int[] passes, int edges)
        {
            var fine = _fine;
            if (fine == null) return;
            _trailCellsJob ??= new TrailCellsJob(this);
            _trailCellsJob.Passes = passes; _trailCellsJob.Edges = edges;
            bool crew = TrailCellsOnCrew(0, out _);
            _trailCellsJob.Passes = null;
            if (!crew) ApplyWearBlocks(passes, edges, 0, (fine.Cells + fine.BlockCells - 1) / fine.BlockCells);
        }

        /// <summary>The wear on blocks [b0, b1)'s fine cells (each cell its own; reads only the terrain and the layout).</summary>
        void ApplyWearBlocks(int[] passes, int edges, int b0, int b1)
        {
            var L = _trailLayout;
            int lanes = Pacing.WearBands;
            var fine = _fine;
            int bc = fine.BlockCells;
            for (int f = b0 * bc, fEnd = Math.Min(fine.Cells, b1 * bc); f < fEnd; f++)
            {
                int e = L.Edge[f];
                if (e < 0 || e >= edges || L.Lane[f] >= lanes) continue;
                int n = passes[e * lanes + L.Lane[f]];
                if (n <= 0 || fine.Swe[f] <= 0) continue;
                int cell = L.BlockCell[f / bc];
                int grade = GradeAt(cell);
                int before = fine.Passes[f];
                fine.Passes[f] = (ushort)Math.Min(ushort.MaxValue, before + n);
                fine.Flags[f] |= FineSnow.Packed;
                long factor = Math.Max(Pacing.WearFactorMin, Math.Min(Pacing.WearFactorMax, (long)grade * 1000 / Pacing.WearGradeRef));
                long worn = Math.Min(fine.Swe[f], (long)n * Pacing.WearPerPassUm * factor / 1000);
                fine.Swe[f] -= (int)worn;
                // SN-17 v3 (task 4.08 B2a, owner 2026-11-26): moguls grow by the hour's passes, faster as it steepens, on soft
                // snow and off a groomed finish (SN-14 v4: a groomed cell is PP or MG until skied hard), so they outlast a powder
                // reset, which zeroes the passes; grooming clears them (GroomTrail). At one rate the growth telescopes (floor of
                // the new total less the floor of the old), so no fraction of a mogul is lost while the rate holds.
                long rate = MogulRate(SkiedGrade(cell, L, f), fine.Type[f], fine.Flags[f]);
                if (rate > 0) rate = rate * MogulWidthPermille(L, L.Owner[f]) / 1000;
                if (rate > 0)
                {
                    long grow = fine.Passes[f] * rate / MogulRateOne - before * rate / MogulRateOne;
                    fine.Moguls[f] = (byte)Math.Min(255, fine.Moguls[f] + grow);
                }
                var type = (SnowType)fine.Type[f];
                int count = fine.Passes[f];
                if ((type == SnowType.P || type == SnowType.MM) && count >= Pacing.PackedPasses) type = SnowType.PP;
                else if ((type == SnowType.PP || type == SnowType.MG) && count >= Pacing.HardPasses) type = SnowType.HP;
                // SN-14 v4 (owner 2026-11-26): hard pack skied IcePasses more is scraped to ice, and ice stays ice under skis;
                // only a frozen crust breaks up to loose granular.
                else if (type == SnowType.HP && count >= Pacing.HardPasses + Pacing.IcePasses) type = SnowType.IS;
                else if (type == SnowType.FG && count >= Pacing.CrustPasses) type = SnowType.LG;
                fine.Type[f] = (byte)type;
                if (fine.Swe[f] == 0) ClearFine(f);
                _blockTouched[f / bc] = true;
            }
        }

        /// <summary>
        /// SN-17 v3 (owner 2026-11-26: "more space for same amount of skiers means less skiers per cell"): the share of a
        /// lane's cells one skier's turns work, ‰: a skier in the bumps works a track MogulTrackMm wide, so a lane (an eighth of
        /// the trail's width) wider than that takes that share of each pass, and a narrower one takes it all.
        /// </summary>
        internal int MogulWidthPermille(TrailSnowLayout L, int trail)
        {
            var widths = L.TrailWidthMm;
            return widths == null || trail < 0 || trail >= widths.Length ? 1000 : MogulWidthPermille(Pacing, widths[trail]);
        }

        /// <summary>The same for a trail <paramref name="widthMm"/> wide (1000 for no width).</summary>
        internal static int MogulWidthPermille(Pacing P, int widthMm)
        {
            if (widthMm <= 0) return 1000;
            long lane = Math.Max(1, (long)widthMm / P.WearBands);
            return (int)Math.Min(1000, (long)P.MogulTrackMm * 1000 / lane);
        }

        /// <summary>The unit of <see cref="MogulRate"/>: moguls (of 255) a pass at the rate.</summary>
        internal const long MogulRateOne = 1_000_000_000_000L;

        /// <summary>
        /// SN-17 v3: moguls (of 255) per pass, in <see cref="MogulRateOne"/>ths, on a cell at <paramref name="grade"/> (%) with
        /// this type and these flags: MogulsPerKPasses ÷ 1000, × the grade's share (0 under MogulGradeMin, a ramp to 1 at
        /// MogulGradeFull and on to MogulSteepPermille at MogulGradeSteep), × the snow's (soft, hard or neither), × the finish's.
        /// </summary>
        internal long MogulRate(int grade, byte type, byte flags)
        {
            var P = Pacing;
            if (grade < P.MogulGradeMin) return 0;
            long steep = grade >= P.MogulGradeSteep ? P.MogulSteepPermille
                : grade >= P.MogulGradeFull ? 1000 + (long)(P.MogulSteepPermille - 1000) * (grade - P.MogulGradeFull) / (P.MogulGradeSteep - P.MogulGradeFull)
                : grade >= P.MogulGradeSlow ? P.MogulSlowPermille + (long)(1000 - P.MogulSlowPermille) * (grade - P.MogulGradeSlow) / (P.MogulGradeFull - P.MogulGradeSlow)
                : (long)P.MogulSlowPermille * (grade - P.MogulGradeMin) / (P.MogulGradeSlow - P.MogulGradeMin);
            var t = (SnowType)type;
            long snow = MogulHardness(P, t);
            bool groomedFinish = (flags & FineSnow.GroomMask) != 0 && t != SnowType.HP;
            long finish = groomedFinish ? P.MogulGroomedPermille : 1000;
            return P.MogulsPerKPasses * steep * snow * finish;
        }

        /// <summary>SN-17 v4 (owner 2026-11-26: "the harder the snow, the slower the moguls to form"): a type's share of the
        /// mogul rate, ‰.</summary>
        internal static long MogulHardness(Pacing P, SnowType t) => t switch
        {
            SnowType.P or SnowType.WP or SnowType.CO => P.MogulPowderPermille,
            SnowType.LG or SnowType.WG => P.MogulGranularPermille,
            SnowType.MG => P.MogulMachineGroomedPermille,
            SnowType.HP => P.MogulHardPackPermille,
            SnowType.FG => P.MogulFrozenPermille,
            SnowType.IS => P.MogulIcyPermille,
            _ => P.MogulPackedPermille,
        };

        /// <summary>SN-17 v4 (task 4.08 plan v9): the pitch along the trail (%) at fine cell <paramref name="f"/> on 8 m cell
        /// <paramref name="cell"/>: the cell's slope projected on the owner's direction there, so a traverse across a steep
        /// face (where skiers don't turn) grows few moguls. The fall-line grade where the layout has no direction.</summary>
        internal int SkiedGrade(int cell, TrailSnowLayout L, int f)
        {
            var t = _snowTerrain;
            if (t == null || cell >= t.NormalX.Length) return 0;
            var dx = L.DirX; var dy = L.DirY;
            if (dx == null || f >= dx.Length || (dx[f] == 0 && dy[f] == 0)) return GradeAt(cell);
            long nx = SnowTerrain.Micro(t.NormalX[cell]), ny = SnowTerrain.Micro(t.NormalY[cell]), nz = Math.Max(1, t.NormalZMicro(cell));
            long along = Math.Abs(nx * dx[f] + ny * dy[f]) / 1000;
            return (int)Math.Min(1000, along * 100 / nz);
        }

        /// <summary>The 8 m cell's grade (%), from the snow's terrain normals (0 without them).</summary>
        internal int GradeAt(int cell)
        {
            var g = _gradeOf;
            return cell < g.Length ? g[cell] : 0;
        }

        // Every 8 m cell's grade, worked out when the terrain arrives or an edit changes it (task 4.37, review round 1,
        // P12: a square root a fine cell, at every groom and every push estimate).
        ushort[] _gradeOf = Array.Empty<ushort>();

        /// <summary>Reads the grades of the terrain's cells in a rectangle (the whole of it: a new terrain).</summary>
        void ReadGrades(int x0, int y0, int width, int height)
        {
            var t = _snowTerrain;
            if (t == null) { _gradeOf = Array.Empty<ushort>(); return; }
            if (_gradeOf.Length != t.NormalX.Length) { _gradeOf = new ushort[t.NormalX.Length]; x0 = 0; y0 = 0; width = t.Width; height = t.Depth; }
            int x1 = Math.Min(t.Width, x0 + width), y1 = Math.Min(t.Depth, y0 + height);
            for (int j = Math.Max(0, y0); j < y1; j++)
                for (int i = Math.Max(0, x0); i < x1; i++)
                {
                    int cell = j * t.Width + i;
                    long nx = SnowTerrain.Micro(t.NormalX[cell]), ny = SnowTerrain.Micro(t.NormalY[cell]), nz = Math.Max(1, t.NormalZMicro(cell));
                    _gradeOf[cell] = (ushort)Math.Min(1000, TrailSnowLayout.ISqrt(nx * nx + ny * ny) * 100 / nz);
                }
        }

        /// <summary>
        /// SN-23 v4 (a push v5, task 4.16: any depth, onto thin and bare cells too, so it leaves an even thickness), one
        /// grooming pass over a trail at <paramref name="strength"/>; false when nothing on it was
        /// workable. Cells the groomer can't work (under the depth floor, over the push limit, or a strip narrower than the
        /// floor's width at that station) are left alone. The rest: water moved toward the running mean within the reach
        /// along the centreline (the full width), the trail's total exact; packed toward the groomed density; types per
        /// SN-14 v3; age, passes and moguls reset; a green push's flag cleared (SN-27 v2). With <paramref name="from"/> and
        /// <paramref name="upTo"/> (indices into the trail's cells in along order) only that stretch is worked (GO-16: a
        /// groomer works the trail from one end, so a night cut short leaves it groomed part way).
        /// </summary>
        internal bool GroomTrail(int t, in GroomStrength strength, int from = -1, int upTo = -1, int bandLo = 0, int bandHi = int.MaxValue)
        {
            var L = _trailLayout;
            var fine = _fine;
            if (fine == null || t < 0 || t >= L.Trails) return false;
            if (!strength.Push && TrailLabelOf(t) == TrailSnowLabel.Bare) return false;   // SN-23 v4: a light groom skips Bare
            int s = L.FineMetres * 1000, bc = fine.BlockCells, maxGrade = strength.MaxGrade;
            long reach = strength.ReachMm / 2;
            // SN-23 v5 (task 4.16): a push works every cell, any depth, and spreads onto the thin and bare ones; a till keeps
            // the floor and the limit.
            bool push = strength.Push;
            // SN-23 v6 (task 4.16 round 3): the push's laying is PushRun's; here it evens the snow at or over the floor where
            // it stands (over thinner cells it would smear the ribbon it just laid back under the floor).
            long pushFloor = push ? PushFloorUm(t) : 0;
            long floorUm = Pacing.GroomMinDepthMm * 1000L;
            // SN-23 v9 (task 4.37, owner 2026-12-07): snow a push has worked is groomed however deep it stands (a pushed
            // rise over the till's 10 ft limit stood for good: review round 1, M2). Its wide spread is the night's last
            // step, over the whole width at once (GroomPushedSpread).
            bool Mark(int f) => !push && (fine.Flags[f] & FineSnow.Pushed) != 0;
            bool Can(int f) => (push ? fine.DepthUm(f) >= pushFloor : Mark(f) ? fine.DepthUm(f) >= Pacing.GroomMinDepthMm * 1000L : Workable(f))
                               && (maxGrade <= 0 || GradeAt(L.BlockCell[f / bc]) <= maxGrade);
            {
                int a = _trailStart[t], z = _trailStart[t + 1];
                if (from >= 0) { a = Math.Max(a, from); z = Math.Min(z, upTo); }
                if (z <= a) return false;
                // Which cells the groomer works (-1 not): deep enough, not too deep, on a station (one fine cell of along)
                // whose workable strip is wide enough.
                for (int i = a; i < z;)
                {
                    int station = L.AlongMm[_trailOrder[i]] / s, j = i, workable = 0;
                    while (j < z && L.AlongMm[_trailOrder[j]] / s == station) { if (Can(_trailOrder[j])) workable++; j++; }
                    bool wide = (long)workable * s >= Pacing.GroomMinWidthMm;
                    for (int k = i; k < j; k++)
                    {
                        int f = _trailOrder[k];
                        bool inBand = true;
                        if (bandLo > 0 || bandHi != int.MaxValue) { int b = LateralPpm(t, f); inBand = b >= bandLo && b < bandHi; }   // GO-16 v2
                        _groomTarget[k] = wide && inBand && Can(f) ? 0 : -1;
                    }
                    i = j;
                }
                // Running sums of the workable cells' water and count, in along order.
                _groomPrefix[a] = 0; _groomCount[a] = 0;
                for (int k = a; k < z; k++)
                {
                    bool w = _groomTarget[k] >= 0;
                    _groomPrefix[k + 1] = _groomPrefix[k] + (w ? fine.Swe[_trailOrder[k]] : 0);
                    _groomCount[k + 1] = _groomCount[k] + (w ? 1 : 0);
                }
                if (_groomCount[z] == _groomCount[a]) return false;
                // Each workable cell toward the mean of the workable cells within the reach along (the full width).
                long moved = 0;
                for (int k = a, lo = a, hi = a; k < z; k++)
                {
                    if (_groomTarget[k] < 0) continue;
                    int f = _trailOrder[k];
                    long al = L.AlongMm[f];
                    while (L.AlongMm[_trailOrder[lo]] < al - reach) lo++;
                    if (hi < k) hi = k;
                    while (hi < z && L.AlongMm[_trailOrder[hi]] <= al + reach) hi++;
                    long sum = _groomPrefix[hi] - _groomPrefix[lo];
                    int cnt = _groomCount[hi] - _groomCount[lo];
                    long next = fine.Swe[f] + (sum / cnt - fine.Swe[f]) * strength.Blend / 1000;
                    // Bug Bash 2, BB58 (review round 1, M6): the pass evens water, so a light cell given the mean's water
                    // stood shallower than its neighbours and could end under the floor it was worked at. A till never
                    // takes a cell it works under the depth floor: it keeps the water that holds the floor at its own
                    // density (and the packing below stops there too). Every worked cell stood at the floor or over, so
                    // the trail's total is always found among them. A push lays and evens by its own rules (SN-23 v6).
                    // (rounded up: a µm short reads under the floor)
                    _groomKeep[k] = push ? 0 : (int)Math.Min(fine.Swe[f], (floorUm * fine.Density[f] + 1000L * FineSnow.DensityOne - 1) / (1000L * FineSnow.DensityOne));
                    if (next < _groomKeep[k]) next = _groomKeep[k];
                    _groomTarget[k] = (int)next;
                    moved += next - fine.Swe[f];
                }
                // Back to the trail's exact total: the difference spread evenly over the groomed cells, the rest a µm each
                // in along order (a gain is always coverable: the groomed cells then hold more than it).
                while (moved != 0)
                {
                    int eligible = 0;
                    for (int k = a; k < z; k++) if (moved > 0 ? _groomTarget[k] > _groomKeep[k] : _groomTarget[k] >= 0) eligible++;
                    if (eligible == 0) break;
                    long per = moved / eligible;
                    for (int k = a; k < z && moved != 0; k++)
                    {
                        int v = _groomTarget[k];
                        if (v < 0 || (moved > 0 && v <= _groomKeep[k])) continue;
                        long take = per != 0 ? per : Math.Sign(moved);
                        if (take > v - _groomKeep[k]) take = v - _groomKeep[k];
                        _groomTarget[k] = (int)(v - take);
                        moved -= take;
                    }
                }
                for (int k = a; k < z; k++)
                {
                    if (_groomTarget[k] < 0) continue;
                    int f = _trailOrder[k];
                    GroomTouch(f);
                    long oldSwe = fine.Swe[f], oldDepth = fine.DepthUm(f);
                    fine.Swe[f] = _groomTarget[k];
                    if (fine.Swe[f] == 0) { ClearFine(f); continue; }
                    if (push && fine.Swe[f] > oldSwe)
                    {
                        // SN-23 v5: the snow a push brings in comes at the groomed density (a bare cell has none of its own).
                        long depth = oldDepth + (fine.Swe[f] - oldSwe) * 1000 / Pacing.GroomedDensity;
                        fine.Density[f] = (ushort)Math.Max(1, Math.Min(917 * FineSnow.DensityOne, (long)fine.Swe[f] * 1000 * FineSnow.DensityOne / Math.Max(1, depth)));
                    }
                    long d = fine.Density[f], want = (long)Pacing.GroomedDensity * FineSnow.DensityOne;
                    if (d < want)
                    {
                        long packed = d + (want - d) * strength.Pack / 1000;
                        // BB58: packed no further than the floor (as a push packs, review round 1, D4).
                        if (!push && oldDepth >= floorUm) packed = Math.Min(packed, Math.Max(d, (long)fine.Swe[f] * 1000 * FineSnow.DensityOne / floorUm));
                        fine.Density[f] = (ushort)packed;
                    }
                    GroomMark(f, push);
                }
            }
            return true;
        }

        /// <summary>A fine cell a groomer works: its square is touched and worked, and the new-snow count (SN-18 v2's
        /// 0.1 in) starts again from tonight, so the day's earlier flakes can't turn the corduroy back to powder.</summary>
        void GroomTouch(int f)
        {
            int b = f / _fine.BlockCells;
            _blockTouched[b] = true;
            Snow.Field.NewSince[_trailLayout.BlockCell[b]] = 0;
            _blockWorked[b] = true;
        }

        /// <summary>A cell a push worked within this many hours is the same round's work (its grooming isn't counted again).
        /// A day: a push ordered by day is worked by the day, swing and night crews in turn (GO-03 v3, GO-14 v4), so a cell
        /// laid at noon and lowered before dawn is one grooming, as it was for the two night shifts.</summary>
        const int PushSameNightHours = 24;

        /// <summary>The groomed finish on a worked cell (SN-14 v4, owner 2026-11-23): fresh and packed snow grooms to packed
        /// powder, its finish the corduroy; the third grooming in a row with no new snow, or old granular snow worked, is
        /// machine groomed. Packed, and its age, passes and moguls start again.</summary>
        void GroomMark(int f, bool push = false)
        {
            var fine = _fine;
            var type = (SnowType)fine.Type[f];
            int had = (fine.Flags[f] & FineSnow.GroomMask) >> FineSnow.GroomShift;
            // SN-23 v6: a push works a cell hour after hour (laying, then lowering the piles): one grooming a night, not one
            // an hour, or a night's push would count as seven groomings and leave hardpack.
            bool again = push && had > 0 && fine.Age[f] < PushSameNightHours && (fine.Flags[f] & FineSnow.Packed) != 0;
            int grooms = Math.Min(7, had + (again ? 0 : 1));
            if (type == SnowType.IS || type == SnowType.FG) type = SnowType.LG;
            else if (grooms >= Pacing.GroomsToHard) type = SnowType.HP;
            else if (grooms >= Pacing.GroomsToMachine) type = SnowType.MG;
            else if (type == SnowType.P || type == SnowType.WP || type == SnowType.MM || type == SnowType.PP) type = SnowType.PP;
            else type = SnowType.MG;
            fine.Type[f] = (byte)type;
            fine.Flags[f] = (byte)((fine.Flags[f] & ~(FineSnow.GroomMask | FineSnow.RainWet | FineSnow.PushedGreen)) | FineSnow.Packed | (grooms << FineSnow.GroomShift));
            fine.Age[f] = 0; fine.Passes[f] = 0; fine.Moguls[f] = 0;
        }

        /// <summary>
        /// SN-23 v9 (task 4.37, owner 2026-12-07: the nightly groom is wide only on snow a push has worked; "two weeks" of
        /// real life, five game nights), the last step of a night's groom of trail <paramref name="t"/>: every cell a push
        /// has worked gives <see cref="Pacing.GroomPushedBlend"/> ‰ of what it holds over the mean of the groomable snow
        /// within <see cref="Pacing.GroomPushedReachMm"/> about it, evenly onto that snow, so the rise a Light push leaves
        /// comes down over the nights. Over the trail's whole width at once (pass by pass each band evened only itself,
        /// and where a run narrows the outer bands could not send snow on: review round 1, M8). Snow no push has worked
        /// never gives this way; every µm of water stays. Returns whether any snow moved.
        /// Review round 2: a cell gives only what it holds over the push's floor (R2-P1: laid snow beside lighter natural
        /// snow was pulled under it), and a marked cell with nothing to give loses its mark (R2-P2: the mark never went,
        /// so storm snow on a once-pushed run was spread wide all season; level snow is ordinary snow again). A cell the
        /// spread brings snow to is marked, so a rise is worked as one until it is level.
        /// </summary>
        internal bool GroomPushedSpread(int t, int maxGrade)
        {
            var L = _trailLayout;
            var fine = _fine;
            if (fine == null || t < 0 || t >= L.Trails) return false;
            int a = _trailStart[t], z = _trailStart[t + 1], bc = fine.BlockCells;
            if (z <= a) return false;
            long reach = Pacing.GroomPushedReachMm / 2, floorUm = Pacing.GroomMinDepthMm * 1000L, pushFloorUm = PushFloorUm(t);
            int blend = Pacing.GroomPushedBlend;
            // The cells the groomer works (as the groom's: a pushed cell at any depth over the floor), their running sums,
            // and what each gives (0: none; −1: not worked).
            bool anyMark = false;
            _groomPrefix[a] = 0; _groomCount[a] = 0;
            for (int k = a; k < z; k++)
            {
                int f = _trailOrder[k];
                bool mark = (fine.Flags[f] & FineSnow.Pushed) != 0;
                bool can = (mark ? fine.DepthUm(f) >= floorUm : Workable(f)) && (maxGrade <= 0 || GradeAt(L.BlockCell[f / bc]) <= maxGrade);
                anyMark |= can && mark;
                _groomTarget[k] = can ? 0 : -1;
                _groomPrefix[k + 1] = _groomPrefix[k] + (can ? fine.Swe[f] : 0);
                _groomCount[k + 1] = _groomCount[k] + (can ? 1 : 0);
            }
            if (!anyMark)
            {
                // (Marked snow too thin to work has melted to a skin: its mark goes with it.)
                for (int k = a; k < z; k++) fine.Flags[_trailOrder[k]] = (byte)(fine.Flags[_trailOrder[k]] & ~FineSnow.Pushed);
                return false;
            }
            Array.Clear(_groomSpread, a, z - a + 1);
            bool moved = false;
            for (int k = a, lo = a, hi = a; k < z; k++)
            {
                int f = _trailOrder[k];
                if ((fine.Flags[f] & FineSnow.Pushed) == 0) continue;
                if (_groomTarget[k] < 0) { if (fine.DepthUm(f) < floorUm) fine.Flags[f] = (byte)(fine.Flags[f] & ~FineSnow.Pushed); continue; }
                long al = L.AlongMm[f];
                while (L.AlongMm[_trailOrder[lo]] < al - reach) lo++;
                if (hi < k) hi = k;
                while (hi < z && L.AlongMm[_trailOrder[hi]] <= al + reach) hi++;
                int wide = _groomCount[hi] - _groomCount[lo];
                long over = fine.Swe[f] - (_groomPrefix[hi] - _groomPrefix[lo]) / wide;
                // Never to under the push's floor: the water the cell holds over that depth at its own density.
                long spare = fine.Swe[f] - pushFloorUm * fine.Density[f] / (1000L * FineSnow.DensityOne);
                // Whole µm a cell of the reach, so what leaves this cell is exactly what the others get.
                long each = over <= 0 || spare <= 0 ? 0 : Math.Min(over * blend / 1000, spare) / wide;
                if (each <= 0) { fine.Flags[f] = (byte)(fine.Flags[f] & ~FineSnow.Pushed); continue; }
                _groomTarget[k] = (int)(each * wide);
                _groomSpread[lo] += each; _groomSpread[hi] -= each;
                moved = true;
            }
            if (!moved) return false;
            long run = 0;
            for (int k = a; k < z; k++)
            {
                run += _groomSpread[k];
                if (_groomTarget[k] < 0) continue;
                long next = fine.Swe[_trailOrder[k]] - _groomTarget[k] + run;
                if (next == fine.Swe[_trailOrder[k]]) continue;
                GroomTouch(_trailOrder[k]);
                fine.Swe[_trailOrder[k]] = (int)Math.Min(int.MaxValue, next);
                // Snow the spread brings is a push's snow still on the move: its cell is marked (again), so the rise's
                // shoulders go on giving until the whole of it is level, and then every mark goes.
                if (run > 0) fine.Flags[_trailOrder[k]] = (byte)(fine.Flags[_trailOrder[k]] | FineSnow.Pushed);
            }
            return true;
        }

        /// <summary>The groomer's floor and push limit (owner 2026-11-18): it can't work thin snow, nor push a deep pile.</summary>
        bool Workable(int f)
        {
            long depth = _fine.DepthUm(f);
            return depth >= Pacing.GroomMinDepthMm * 1000L && depth <= Pacing.GroomMaxDepthMm * 1000L;
        }

        void ClearFine(int f)
        {
            var fine = _fine;
            fine.Swe[f] = 0; fine.Density[f] = 0; fine.Type[f] = 0; fine.Flags[f] = 0; fine.Passes[f] = 0; fine.Moguls[f] = 0;
        }

        /// <summary>Each touched block's roll-up into its 8 m cell; what the 8 m cells lost is the ledger term.</summary>
        void RollUpTouched()
        {
            var fine = _fine;
            var field = Snow.Field;
            for (int b = 0; b < _blockTouched.Length; b++)
            {
                if (!_blockTouched[b]) continue;
                int c = _trailLayout.BlockCell[b];
                fine.RollUp(b, out int swe, out int density, out byte type);
                ref var p = ref field.Pack[c];
                long before = p.Swe;
                if (swe == 0) { field.Clear(c); }
                else
                {
                    p.Liquid = Math.Min(p.Liquid, swe); p.SurfaceLiquid = Math.Min(p.SurfaceLiquid, p.Liquid);
                    p.Swe = swe;
                    if (density > 0) p.Density = density;
                    field.Type[c] = type;
                }
                _trailRemovedToday += before - p.Swe;
                _trailRemovedTotal += before - p.Swe;
            }
        }
    }
}
