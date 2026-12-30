using System;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snow;
using MountainPlanner.Simulation;
using NUnit.Framework;

namespace MountainPlanner.Tests
{
    /// <summary>
    /// Task 4.07 B1 part 2a: the trails' fine snow in a whole world (SN-03 v3, SN-14 v3, SN-17, SN-23 v3, SN-24 v3,
    /// SN-30 v2). A trail no one grooms or skis leaves the 8 m snow byte for byte; every block's water stays its 8 m cell's;
    /// a groomed trail keeps more water through a thaw, and the ledger with the trails' term balances; grooming keeps a
    /// trail's water exactly, packs it, runs once a night at the trail's hour and skips snow too thin to work; wear lands
    /// on its lane, packs and hardens the snow and takes its water.
    /// </summary>
    public sealed class TrailSnowWorldTests
    {
        internal const int W = 128, D = 128;
        internal const long Origin = -W / 2 * 8000L;

        static void Say(string line) { TestContext.Progress.WriteLine(line); TestContext.Out.WriteLine(line); }

        static SnowFieldTests.Mountain _small;
        internal static SnowFieldTests.Mountain Small => _small ??= SnowFieldTests.Build(Pacing.Default, W, D);

        /// <summary>A straight run down the mountain's east flank, 30 m wide, one segment on edge 0.</summary>
        internal static TrailSnowInput Run(ulong id, int x, bool neverGroom, int width = 30_000, int dx = 0)
        {
            var stroke = new Stroke(width, false, new[] { new PointMm(x - dx, 380_000), new PointMm(x + dx, -380_000) });
            int row0 = int.MaxValue, rowEnd = int.MinValue;
            TrailMask.Builder.RowsOf(stroke, ref row0, ref rowEnd);
            var b = new TrailMask.Builder(row0, rowEnd);
            b.Stamp(stroke);
            return new TrailSnowInput
            {
                Mask = b.ToMask(), LineXMm = new[] { x - dx, x + dx }, LineYMm = new[] { 380_000, -380_000 }, WidthMm = width,
                SegmentStartMm = new[] { 0 }, SegmentEdge = new[] { 0 }, NeverGroom = neverGroom, Id = id,
            };
        }

        internal static TrailSnowLayout Layout(params TrailSnowInput[] trails) =>
            TrailSnowLayout.Build(W, D, Origin, Origin, trails, Pacing.Default.FineCellCap);

        /// <summary>
        /// The small mountain's east flank is steeper than any groomed run (its trails average about 160 %), so these
        /// worlds let a winch groomer work any grade (task 4.25, GO-04): 4.07's snow tests groom their trails whole, as before.
        /// </summary>
        internal static readonly Pacing Steep = Pacing.Parse("GroomWinchMaxGrade = 1000");

        /// <summary>A world on the small mountain with an even seed of settled snow (mm) and, if given, the trails.</summary>
        internal static SimWorld World(int seedMm, TrailSnowLayout layout, Pacing pacing = null, SimDesign design = null)
        {
            var w = new SimWorld(pacing ?? Steep, design ?? SeasonRunner.GoldenDesign(1, false), SnowFieldTests.Site, 2026, weather: SimWeatherTests.Golden());
            SnowFieldTests.SendInputs(w, Small);
            var mm = new ushort[W * D];
            for (int c = 0; c < mm.Length; c++) mm[c] = (ushort)seedMm;
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetSnowpack, 0, new SimSnowpack(W, D, 0, 0, W, D, mm)));
            if (layout != null) w.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, layout));
            if (layout != null) Groomers(w, layout);
            return w;
        }

        /// <summary>
        /// Task 4.25: a resort starts with no groomers, so these worlds get the dev tool's fleet (two 800 Ws, crews on
        /// Autopilot) and every run the layout grooms set to Every night: 4.07's nightly pass, now worked in the shifts.
        /// </summary>
        internal static void Groomers(SimWorld w, TrailSnowLayout layout, int count = 2, GroomerModel model = GroomerModel.S800W,
                                      GroomSetting setting = GroomSetting.EveryNight)
        {
            var nums = new int[count]; var models = new GroomerModel[count]; var drives = new GroomerDrive[count]; var tillers = new bool[count];
            for (int i = 0; i < count; i++) { nums[i] = i + 1; models[i] = model; drives[i] = GroomerDrive.Diesel; }
            var ids = new System.Collections.Generic.List<ulong>();
            for (int t = 0; t < layout.Trails; t++) if (layout.TrailGroomed[t]) ids.Add(layout.TrailId[t]);
            ids.Sort();
            var set = new GroomSetting[ids.Count]; var pri = new GroomPriority[ids.Count];
            for (int i = 0; i < set.Length; i++) set[i] = setting;
            var g = new SimGrooming(nums, models, drives, tillers, -1, -1, -1, ids.ToArray(), set, pri);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetGrooming, 0, g));
        }

        internal static void RunDays(SimWorld w, int days)
        {
            long end = w.FaceMs + days * SimWorld.DayMs;
            while (w.FaceMs < end) w.Step(Pacing.Default.IdleTickFactor);
            w.JoinSnow();
        }

        /// <summary>Every block's water is its 8 m cell's: <c>sum = bc × Swe8 + r</c>, <c>0 ≤ r &lt; bc</c>.</summary>
        internal static int BlocksOff(SimWorld w)
        {
            var fine = w.FineSnow;
            int off = 0, bc = fine.BlockCells;
            for (int b = 0; b < fine.Layout.Blocks; b++)
            {
                long sum = fine.BlockSum(b), swe = w.Snow.Field.Pack[fine.Layout.BlockCell[b]].Swe;
                if (sum < bc * swe || sum >= bc * (swe + 1)) off++;
            }
            return off;
        }

        static long TrailWater(SimWorld w, int trail)
        {
            var fine = w.FineSnow;
            long s = 0;
            for (int f = 0; f < fine.Cells; f++) if (fine.Layout.Owner[f] == trail) s += fine.Swe[f];
            return s;
        }

        [Test]
        public void TS01_ATrailNoOneGroomsOrSkisLeavesTheSnowAsItWas()
        {
            var layout = Layout(Run(11, 150_000, neverGroom: true));
            var with = World(600, layout);
            var without = World(600, null);
            Assert.That(with.FineSnow, Is.Not.Null, "the layout makes the fine field");
            Assert.That(with.FineSnow.Layout.Blocks, Is.GreaterThan(100));
            RunDays(with, 3);
            RunDays(without, 3);
            int differ = 0;
            for (int c = 0; c < W * D; c++)
            {
                var a = with.Snow.Field.Pack[c]; var b = without.Snow.Field.Pack[c];
                if (a.Swe != b.Swe || a.Density != b.Density || a.Liquid != b.Liquid || with.Snow.Field.Type[c] != without.Snow.Field.Type[c]) differ++;
            }
            Say($"[untouched] {layout.Blocks} blocks at {layout.FineMetres} m; {differ} of {W * D} cells differ; blocks off {BlocksOff(with)}");
            Assert.That(differ, Is.Zero, "loose fine cells follow the 8 m snow exactly");
            Assert.That(BlocksOff(with), Is.Zero, "every block's water is its 8 m cell's");
            // 2b hashes the trails' board (their labels and open state), so the world hashes differ; the snow doesn't.
        }

        /// <summary>
        /// Finding F8 (owner 2026-12-02: "sometimes whales glitch and are really tall for no reason"): the hour a square's
        /// 8 m snow melts out its density goes to 0, and the fine cells' settling took that as a ratio of 0: every unpacked
        /// cell still holding water got a density of 1/64 kg/m³, so a µm of water stood 64 mm deep and a mm stood 64 m.
        /// A thin cover on a groomed run melting out: no fine cell's snow is ever lighter than new powder.
        /// </summary>
        [Test]
        public void TS40_AMeltedOutSquareLeavesNoFakeDepth()
        {
            var w = World(120, Layout(Run(11, 150_000, neverGroom: false)));
            var fine = w.FineSnow;
            long worstDepth = 0; int lightest = int.MaxValue, bad = 0, bare = 0;
            for (int day = 0; day < 12; day++)
            {
                RunDays(w, 1);
                for (int f = 0; f < fine.Cells; f++)
                {
                    if (fine.Swe[f] <= 0) continue;
                    worstDepth = Math.Max(worstDepth, fine.DepthUm(f));
                    lightest = Math.Min(lightest, fine.Density[f]);
                    if (fine.Density[f] < 20 * FineSnow.DensityOne) bad++;
                }
            }
            for (int b = 0; b < fine.Layout.Blocks; b++) if (w.Snow.Field.Pack[fine.Layout.BlockCell[b]].Swe == 0) bare++;
            Say($"[melt-out] {bare} of {fine.Layout.Blocks} squares bare after 12 days; deepest fine cell {worstDepth / 1e6:F2} m, " +
                $"lightest {lightest / (double)FineSnow.DensityOne:F2} kg/m³, {bad} cell-days under 20 kg/m³");
            Assert.That(bare, Is.GreaterThan(0), "the test needs squares that melt out");
            Assert.That(bad, Is.Zero, "no snow lighter than 20 kg/m³");
            Assert.That(worstDepth, Is.LessThan(2_000_000), "a 120 mm cover never stands 2 m deep");
        }

        [Test]
        public void TS02_AGroomedTrailKeepsMoreWaterThroughAThawAndTheLedgerBalances()
        {
            var groomed = World(1500, Layout(Run(11, 150_000, neverGroom: false)));
            var loose = World(1500, Layout(Run(11, 150_000, neverGroom: true)));
            long balance = 0;
            int lastDay = groomed.SnowToday.Day;
            long end = groomed.FaceMs + 4 * SimWorld.DayMs;
            while (groomed.FaceMs < end)
            {
                groomed.Step(Pacing.Default.IdleTickFactor);
                if (groomed.SnowToday.Day != lastDay) { lastDay = groomed.SnowToday.Day; balance += groomed.SnowLastDay.Balance; }
            }
            groomed.JoinSnow();
            balance += groomed.SnowToday.Balance;   // the day in progress too: the trails' term lands with the next hour
            RunDays(loose, 4);
            long g = TrailWater(groomed, 0), l = TrailWater(loose, 0);
            var fine = groomed.FineSnow;
            int packed = 0, mg = 0, onTrail = 0;
            for (int f = 0; f < fine.Cells; f++)
            {
                if (fine.Layout.Owner[f] != 0) continue;
                onTrail++;
                if ((fine.Flags[f] & FineSnow.Packed) != 0) packed++;
                if (fine.Type[f] == (byte)SnowType.MG) mg++;
            }
            Say($"[thaw] after 4 days the groomed run holds {g / 1e3 / onTrail:F1} mm of water a fine cell, the loose one {l / 1e3 / onTrail:F1}; " +
                $"{packed} of {onTrail} packed, {mg} groomed; ledger {balance} µm, trail term {groomed.TrailRemovedTotal} µm");
            Assert.That(packed, Is.GreaterThan(onTrail / 2), "the groomer worked the run");
            Assert.That(g, Is.GreaterThan(l), "a packed base melts slower (SN-30 v2)");
            Assert.That(balance, Is.EqualTo(groomed.TrailRemovedTotal), "over the run, the ledger misses only the trails' term");
            Assert.That(BlocksOff(groomed), Is.Zero);
        }

        /// <summary>The hour roll's trail work at each hour of the next face day; returns the hours it groomed.</summary>
        static int[] GroomDay(SimWorld w, out long waterBefore, out long waterAfter)
        {
            waterBefore = TrailWater(w, 0);
            var fine = w.FineSnow;
            var hours = new System.Collections.Generic.List<int>();
            long day = w.FaceMs / SimWorld.DayMs + 1;
            for (int h = 12; h < 36; h++)   // noon to noon: the swing and night shifts (task 4.25)
            {
                var before = (byte[])fine.Flags.Clone();
                w.HourStepTrails(day * 24 + h);
                for (int f = 0; f < fine.Cells; f++) if (fine.Flags[f] != before[f]) { hours.Add(h % 24); break; }
            }
            waterAfter = TrailWater(w, 0);
            return hours.ToArray();
        }

        [Test]
        public void TS03_GroomingKeepsTheWaterPacksAndRunsOnceANight()
        {
            var w = World(600, Layout(Run(11, 150_000, neverGroom: false)));
            w.JoinSnow();
            var fine = w.FineSnow;
            long densityBefore = 0, densityAfter = 0;
            for (int f = 0; f < fine.Cells; f++) if (fine.Layout.Owner[f] == 0) densityBefore += fine.Density[f];
            var hours = GroomDay(w, out long before, out long after);
            int groomed = 0, onTrail = 0;
            for (int f = 0; f < fine.Cells; f++)
            {
                if (fine.Layout.Owner[f] != 0) continue;
                onTrail++;
                densityAfter += fine.Density[f];
                // GO-16: the groomer works along the run as the night goes, so the cells groomed first are an hour or two older
                bool once = ((fine.Flags[f] & FineSnow.GroomMask) >> FineSnow.GroomShift) == 1;
                // SN-14 v4 (task 4.08): the first grooming of the seed's packed snow leaves packed powder with the groomed finish
                if (fine.Type[f] == (byte)SnowType.PP && (fine.Flags[f] & FineSnow.Packed) != 0 && once && fine.Age[f] <= hours.Length) groomed++;
            }
            Say($"[groom] hours {string.Join(",", hours)}; water {before} -> {after}; {groomed} of {onTrail} cells groomed; " +
                $"density {densityBefore / onTrail / FineSnow.DensityOne} -> {densityAfter / onTrail / FineSnow.DensityOne} kg/m³");
            Assert.That(hours.Length, Is.InRange(1, 3), "once a night: the run's hours of work, along it (GO-16)");
            for (int i = 1; i < hours.Length; i++) Assert.That(hours[i], Is.EqualTo((hours[i - 1] + 1) % 24), "one stretch of work");
            Assert.That(hours[0], Is.InRange(1, Pacing.Default.GroomDayEndHour), "in a shift (task 4.25: the October run is closed, so the day shift works it)");
            Assert.That(after, Is.EqualTo(before), "grooming moves water, never makes or loses it");
            Assert.That(groomed, Is.EqualTo(onTrail), "600 mm of snow is all workable");
            Assert.That(densityAfter, Is.GreaterThan(densityBefore), "packed toward 400 kg/m³");
            Assert.That(BlocksOff(w), Is.Zero, "the roll-up wrote every touched block back");
        }

        [Test]
        public void TS10_GroomingStartsTheNewSnowCountAgain()
        {
            // SN-18 v2: 0.1 in of water since the last surface event makes powder. A groom is one, so the day's earlier
            // flakes must not count against tonight's corduroy (the game showed none left by the morning, 2026-11-19).
            var w = World(600, Layout(Run(11, 150_000, neverGroom: true)));
            w.JoinSnow();
            var field = w.Snow.Field; var L = w.FineSnow.Layout;
            for (int b = 0; b < L.Blocks; b++) field.NewSince[L.BlockCell[b]] = 900;   // 0.09 in of water so far
            Assert.That(w.GroomTrail(0, GroomStrength.Heavy(Pacing.Default)), Is.True);
            var fine = w.FineSnow;
            int bc = fine.Cells / L.Blocks, counting = 0, groomedBlocks = 0;
            for (int b = 0; b < L.Blocks; b++)
            {
                bool worked = false;
                for (int f = b * bc; f < (b + 1) * bc && !worked; f++) worked = (fine.Flags[f] & FineSnow.GroomMask) != 0;
                if (!worked) continue;   // a strip too narrow to work: the groomer never touched it
                groomedBlocks++;
                if (field.NewSince[L.BlockCell[b]] != 0) counting++;
            }
            Assert.That(groomedBlocks, Is.GreaterThan(L.Blocks / 2), "most of the run was workable");
            Assert.That(counting, Is.Zero, "every groomed square's new-snow count starts again");
        }

        // ================= 4.07 B1 part 2b: readiness (SN-20 v3), the rating (SN-16 v3), the walk (GU-07 v2) =================

        /// <summary>A run on the golden design's first network trail (its id and an edge of it), so the board can map it.</summary>
        internal static TrailSnowLayout NetLayout(SimWorld w, bool graded = false, int dx = 0, int width = 30_000)
        {
            var net = w.Design.Network;
            int edge = -1;
            for (int e = 0; e < net.EdgeTrail.Length && edge < 0; e++) if (net.EdgeTrail[e] == 0) edge = e;
            var run = Run(net.TrailIds[0], 150_000, neverGroom: true, width: width, dx: dx);
            run.SegmentEdge = new[] { Math.Max(0, edge) };
            run.Graded = graded;
            return TrailSnowLayout.Build(W, D, Origin, Origin, new[] { run }, Pacing.Default.FineCellCap, net.ShapeHash);
        }

        static SimWorld NetWorld(int seedMm, bool graded = false, int dx = 0, int width = 30_000)
        {
            var w = World(seedMm, null, design: GuestFixture.OneDouble());   // one green on a network
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, NetLayout(w, graded, dx, width)));
            w.JoinSnow();
            return w;
        }

        /// <summary>Clears the trail's fine cells where <paramref name="bare"/> says (no water, no depth).</summary>
        internal static int Strip(SimWorld w, Func<int, int, bool> bare)
        {
            var fine = w.FineSnow; var L = fine.Layout;
            int n = 0;
            for (int f = 0; f < fine.Cells; f++)
            {
                if (L.Owner[f] != 0 || !bare(L.AlongMm[f], L.LateralMm[f])) continue;
                fine.Swe[f] = 0; fine.Density[f] = 0; fine.Type[f] = 0; n++;
            }
            return n;
        }

        [Test]
        public void TR01_AFullyCoveredTrailIsCovered()
        {
            var w = NetWorld(600);
            w.RateTrailsNow();
            Say($"[ready] full: {w.TrailLabelOf(0)}, walk {w.TrailWalkMmOf(0)} mm, cover {w.TrailCoverPermilleOf(0)} ‰");
            Assert.That(w.TrailLabelOf(0), Is.EqualTo(TrailSnowLabel.Covered));
            Assert.That(w.TrailWalkMmOf(0), Is.Zero);
            Assert.That(w.TrailCoverPermilleOf(0), Is.EqualTo(1000));
        }

        [Test]
        public void TR02_ABareRowAcrossIsBareThenAWalkInTheLateSeason()
        {
            var w = NetWorld(600);
            int cleared = Strip(w, (along, lat) => along >= 370_000 && along < 373_000);   // 3 m across the whole width
            w.RateTrailsNow();
            var before = w.TrailLabelOf(0);
            int walk = w.TrailWalkMmOf(0);
            w.SetLateSeason(true, 120);
            w.RateTrailsNow();
            Say($"[ready] bare row ({cleared} cells): {before} before the late season, {w.TrailLabelOf(0)} in it; walk {walk} mm");
            Assert.That(before, Is.EqualTo(TrailSnowLabel.Bare), "a walk closes a trail before the late season");
            Assert.That(walk, Is.InRange(3000, 4000), "the walk is the gap down the trail");
            Assert.That(w.TrailLabelOf(0), Is.EqualTo(TrailSnowLabel.Marginal), "in the late season it's Marginal, with a walk");
        }

        /// <summary>
        /// SN-20 v5 (owner 2026-12-02, finding F4: "Auto opening should not require perfect wall to wall coverage"): a
        /// covered line a groomer pass (18 ft) wide all the way down is Covered, whatever share of the trail is bare
        /// beside it; a line narrower than a pass is Marginal, as before.
        /// </summary>
        [Test]
        public void TR03_ABareStripAtTheSideLeavesALine()
        {
            var w = NetWorld(600);
            Strip(w, (along, lat) => lat > 11_000);   // the left 4 m bare all the way down: 26 m of the 30 still covered
            w.RateTrailsNow();
            Say($"[ready] side strip at {w.FineSnow.Layout.FineMetres} m cells: {w.TrailLabelOf(0)}, walk {w.TrailWalkMmOf(0)} mm, cover {w.TrailCoverPermilleOf(0)} ‰");
            Assert.That(w.TrailWalkMmOf(0), Is.Zero, "a line remains");
            Assert.That(w.TrailCoverPermilleOf(0), Is.LessThan(900));
            Assert.That(w.TrailLabelOf(0), Is.EqualTo(TrailSnowLabel.Covered), "under 90 % covered, but the line is wider than a groomer pass");

            var pass = NetWorld(600);
            Strip(pass, (along, lat) => lat < 8_000);   // only the left 7 m covered: a quarter of the trail
            pass.RateTrailsNow();
            Say($"[ready] a 7 m line: {pass.TrailLabelOf(0)}, cover {pass.TrailCoverPermilleOf(0)} ‰");
            Assert.That(pass.TrailWalkMmOf(0), Is.Zero);
            Assert.That(pass.TrailLabelOf(0), Is.EqualTo(TrailSnowLabel.Covered), "one pass wide (18 ft) is enough");

            var thin = NetWorld(600);
            Strip(thin, (along, lat) => lat < 11_000);   // only the left 4 m covered: narrower than a pass
            thin.RateTrailsNow();
            Say($"[ready] a 4 m line: {thin.TrailLabelOf(0)}, cover {thin.TrailCoverPermilleOf(0)} ‰");
            Assert.That(thin.TrailWalkMmOf(0), Is.Zero, "a line, 4 ft wide at least");
            Assert.That(thin.TrailLabelOf(0), Is.EqualTo(TrailSnowLabel.Marginal), "narrower than a groomer pass: Marginal, no walk");
        }

        [Test]
        public void TR04_TwoStripsThatNeverTouchAreNotALine()
        {
            var w = NetWorld(600);
            // The middle 4 m bare all the way; the left side bare below halfway, the right side bare above it.
            Strip(w, (along, lat) => Math.Abs(lat) < 2000 || (lat > 0 && along > 380_000) || (lat < 0 && along <= 380_000));
            w.RateTrailsNow();
            Say($"[ready] two strips: {w.TrailLabelOf(0)}, walk {w.TrailWalkMmOf(0)} mm, cover {w.TrailCoverPermilleOf(0)} ‰");
            Assert.That(w.TrailWalkMmOf(0), Is.GreaterThan(0), "crossing from one strip to the other is a walk");
            Assert.That(w.TrailLabelOf(0), Is.EqualTo(TrailSnowLabel.Bare));
        }

        [Test]
        public void TR05_GradedCoversAtSixInchesNaturalAtTwelve()
        {
            var graded = NetWorld(230, graded: true);
            var natural = NetWorld(230, graded: false);
            graded.RateTrailsNow();
            natural.RateTrailsNow();
            Say($"[ready] 9 in: graded {graded.TrailLabelOf(0)}, natural {natural.TrailLabelOf(0)}");
            Assert.That(graded.TrailLabelOf(0), Is.EqualTo(TrailSnowLabel.Covered));
            Assert.That(natural.TrailLabelOf(0), Is.EqualTo(TrailSnowLabel.Bare));
        }

        [Test]
        public void TR06_BareClosesTheTrailAtTheHourRoll()
        {
            var w = NetWorld(600);
            Assert.That(w.TrailReady(0), Is.True, "Covered snow: open");
            Strip(w, (along, lat) => true);
            w.RateTrailsNow();
            Assert.That(w.TrailLabelOf(0), Is.EqualTo(TrailSnowLabel.Bare), "rated Bare at once");
            Assert.That(w.TrailReady(0), Is.True, "but the board only flips at the hour roll");
            long seq = w.Events.Count;
            long next = (w.FaceMs / SimWorld.HourMs + 1) * SimWorld.HourMs;
            while (w.FaceMs <= next) w.Step(1);
            w.JoinSnow();
            bool readiness = false;
            for (long q = seq; q < w.Events.Count; q++)
                if (w.Events.TryGet(q, out var ev) && ev.Type == SimEventType.TrailReadinessChanged && ev.Entity == 0) readiness = true;
            Say($"[ready] stripped: label {w.TrailLabelOf(0)}, ready {w.TrailReady(0)}, late season {w.LateSeason}");
            Assert.That(w.TrailLabelOf(0), Is.EqualTo(TrailSnowLabel.Bare));
            Assert.That(w.TrailReady(0), Is.False, "Bare closes the trail");
            Assert.That(readiness, Is.True, "the change is an event");
            Assert.That(w.LateSeason, Is.False, "October is never the late season");
        }

        [Test]
        public void TR07_TheWalkPullsLessTheLongerItIs()
        {
            int hops = SimWorld.WalkPullOf(20, 60), far = SimWorld.WalkPullOf(300, 60), may = SimWorld.WalkPullOf(300, 250);
            Say($"[walk] 20 ft at L 60: {hops} ‰; 300 ft at L 60: {far} ‰; 300 ft at L 250: {may} ‰");
            Assert.That(SimWorld.WalkPullOf(0, 60), Is.EqualTo(1000));
            Assert.That(hops, Is.InRange(880, 900), "two 10 ft hops in December ≈ 0.9");
            Assert.That(far, Is.Zero, "300 ft in December ≈ 0");
            Assert.That(may, Is.InRange(230, 245), "300 ft in May ≈ 0.24");
        }

        [Test]
        public void TR08_TheRatingReadsTheSnowByBand()
        {
            var w = NetWorld(600);
            w.RateTrailsNow();
            var net = w.Design.Network;
            int edge = -1;
            for (int e = 0; e < net.EdgeTrail.Length && edge < 0; e++) if (net.EdgeTrail[e] == 0) edge = e;
            int beginner = w.QualityOf(edge, 0), expert = w.QualityOf(edge, Pacing.Bands - 1);
            Say($"[rating] fresh snow on edge {edge}: beginner {beginner} ‰, expert {expert} ‰ (the stand-in was 900)");
            Assert.That(beginner, Is.GreaterThan(0));
            Assert.That(expert, Is.GreaterThanOrEqualTo(beginner), "experts like powder");
        }

        /// <summary>A run along a polyline (mm), its mask stamped from the same line, one segment on the network trail's edge.</summary>
        internal static TrailSnowInput Line(SimWorld w, int width, params PointMm[] pts)
        {
            var net = w.Design.Network;
            int edge = -1;
            for (int e = 0; e < net.EdgeTrail.Length && edge < 0; e++) if (net.EdgeTrail[e] == 0) edge = e;
            var stroke = new Stroke(width, false, pts);
            int row0 = int.MaxValue, rowEnd = int.MinValue;
            TrailMask.Builder.RowsOf(stroke, ref row0, ref rowEnd);
            var b = new TrailMask.Builder(row0, rowEnd);
            b.Stamp(stroke);
            var xs = new int[pts.Length]; var ys = new int[pts.Length];
            for (int i = 0; i < pts.Length; i++) { xs[i] = (int)pts[i].X; ys[i] = (int)pts[i].Y; }
            return new TrailSnowInput
            {
                Mask = b.ToMask(), LineXMm = xs, LineYMm = ys, WidthMm = width,
                SegmentStartMm = new[] { 0 }, SegmentEdge = new[] { Math.Max(0, edge) }, NeverGroom = true, Id = net.TrailIds[0],
            };
        }

        internal static SimWorld LineWorld(int seedMm, params TrailSnowInput[] runs)
        {
            var w = World(seedMm, null, design: GuestFixture.OneDouble());
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0,
                TrailSnowLayout.Build(W, D, Origin, Origin, runs, Pacing.Default.FineCellCap, w.Design.Network.ShapeHash)));
            w.JoinSnow();
            return w;
        }

        [Test]
        public void TR11_BendsAndCrossingsKeepAFullyCoveredRunCovered()
        {
            var probe = World(600, null, design: GuestFixture.OneDouble());
            var cases = new (string name, Func<SimWorld, TrailSnowInput[]> runs)[]
            {
                ("90° bend", w => new[] { Line(w, 30_000, new PointMm(150_000, 380_000), new PointMm(150_000, 0), new PointMm(-300_000, 0)) }),
                ("zig-zag", w => new[] { Line(w, 20_000, new PointMm(0, 380_000), new PointMm(200_000, 200_000), new PointMm(0, 0), new PointMm(200_000, -200_000), new PointMm(0, -380_000)) }),
                ("hairpin", w => new[] { Line(w, 12_000, new PointMm(0, 380_000), new PointMm(0, 0), new PointMm(60_000, 0), new PointMm(60_000, 380_000)) }),
                ("crossed", w =>
                {
                    var a = Line(w, 30_000, new PointMm(150_000, 380_000), new PointMm(150_000, -380_000));
                    var o = Line(w, 30_000, new PointMm(-300_000, 0), new PointMm(400_000, 10_000)); o.Id = 999;
                    return new[] { a, o };
                }),
                ("joined at the side", w =>
                {
                    var a = Line(w, 30_000, new PointMm(150_000, 380_000), new PointMm(150_000, -380_000));
                    var o = Line(w, 30_000, new PointMm(-300_000, 100_000), new PointMm(150_000, 0)); o.Id = 999;
                    return new[] { a, o };
                }),
            };
            int bad = 0;
            foreach (var (name, runs) in cases)
            {
                var w = LineWorld(600, runs(probe));
                w.RateTrailsNow();
                Say($"[ready] {name}: {w.TrailLabelOf(0)}, walk {w.TrailWalkMmOf(0)} mm, cover {w.TrailCoverPermilleOf(0)} ‰");
                if (w.TrailLabelOf(0) != TrailSnowLabel.Covered) bad++;
            }
            Assert.That(bad, Is.Zero);
        }

        [Test]
        public void TR10_AFullyCoveredRunAtAnyAngleIsCovered()
        {
            // The owner's drawn Jackson Hole read Bare at 100 % covered (2026-11-19): runs at an angle to the grid.
            foreach (int width in new[] { 30_000, 6_000, 2_000 })
                foreach (int dx in new[] { 0, 50_000, 100_000, 190_000, 250_000, 380_000 })
                {
                    var w = NetWorld(600, dx: dx, width: width);
                    w.RateTrailsNow();
                    Say($"[ready] {width / 1000} m wide, {Math.Atan2(2.0 * dx, 760_000) * 180 / Math.PI:F0}°: {w.TrailLabelOf(0)}, walk {w.TrailWalkMmOf(0)} mm, cover {w.TrailCoverPermilleOf(0)} ‰");
                    Assert.That(w.TrailWalkMmOf(0), Is.Zero, $"{width} mm wide, dx {dx}");
                    Assert.That(w.TrailLabelOf(0), Is.EqualTo(TrailSnowLabel.Covered), $"{width} mm wide, dx {dx}");
                }
        }

        /// <summary>Calls before an allocation count starts: past .NET's tiered-JIT threshold (30 calls), so the runtime's
        /// recompiling of a hot method isn't counted as the method's own allocation (TR09 failed once on CI, 8040 bytes,
        /// after one warm call).</summary>
        const int WarmCalls = 64;

        [Test]
        public void TR09_RatingTheTrailsAllocatesNothingOnceWarm()
        {
            var w = NetWorld(600);
            for (int i = 0; i < WarmCalls; i++) w.RateTrailsNow();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10; i++) w.RateTrailsNow();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Say($"[ready] ten ratings: {bytes} bytes");
            Assert.That(bytes, Is.Zero);
        }

        // ================= 4.07 B1 part 2c: the switch in the world (SN-20 v4) =================

        /// <summary>The world's design again with <paramref name="sw"/> on every edge of design-network trail
        /// <paramref name="trail"/> (or only on <paramref name="onlyEdge"/>), applied now, as a switch edit arrives.</summary>
        static void Switch(SimWorld w, int trail, TrailSwitch sw, int onlyEdge = -1)
        {
            var d = w.Design;
            var net = d.Network;
            var s = net.EdgeSwitch.Length == net.EdgeFrom.Length ? (byte[])net.EdgeSwitch.Clone() : new byte[net.EdgeFrom.Length];
            for (int e = 0; e < s.Length; e++)
                if (net.EdgeTrail[e] == trail && (onlyEdge < 0 || e == onlyEdge)) s[e] = (byte)sw;
            var next = new SimDesign(d.Revision + 1, d.RevisionHash ^ 0x5157_1C40UL, d.ResortSeed, d.Hours, d.Lifts, d.BuiltTrails, net.WithEdgeSwitches(s));
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetDesign, 0, next));
        }

        [Test]
        public void SW10_ClosedClosesATrailAtOnce()
        {
            var w = World(600, null, design: SeasonRunner.GuestsDesign());
            var net = w.Design.Network;
            int black = -1;
            for (int e = 0; e < net.EdgeFrom.Length; e++) if (net.EdgeTrail[e] == 3) black = e;
            Assert.That(w.TrailReady(3), Is.True);
            Assert.That(w.EdgeReadyOf(black), Is.True);
            Switch(w, 3, TrailSwitch.Closed);
            Say($"[switch] the black Closed: trail ready {w.TrailReady(3)}, its edge {w.EdgeReadyOf(black)}, the green beside it {w.TrailReady(2)}");
            Assert.That(w.TrailReady(3), Is.False, "Closed shuts the trail at once, without waiting for the hour");
            Assert.That(w.EdgeReadyOf(black), Is.False, "guests, the lifts' way down and the open count read the edge");
            Assert.That(w.TrailReady(2), Is.True, "only that trail");
            Switch(w, 3, TrailSwitch.Auto);
            Assert.That(w.TrailReady(3), Is.True, "Auto again: the stand-in board opens it");
        }

        [Test]
        public void SW11_OpenOpensAMarginalTrailButNeverABareOne()
        {
            var w = NetWorld(600);
            Strip(w, (along, lat) => along >= 370_000 && along < 373_000);   // a 3 m walk across the trail
            w.BoardTrailsNow();
            Assert.That(w.TrailLabelOf(0), Is.EqualTo(TrailSnowLabel.Bare), "a walk before the late season");
            Assert.That(w.TrailReady(0), Is.False);
            w.SetLateSeason(true, 120);
            w.BoardTrailsNow();
            Assert.That(w.TrailLabelOf(0), Is.EqualTo(TrailSnowLabel.Marginal));
            Assert.That(w.TrailReady(0), Is.False, "Auto keeps a Marginal trail as it was: closed");
            Switch(w, 0, TrailSwitch.Open);
            Assert.That(w.TrailReady(0), Is.True, "Open opens a Marginal trail, at once");
            Switch(w, 0, TrailSwitch.Auto);
            Assert.That(w.TrailReady(0), Is.False);
            Switch(w, 0, TrailSwitch.Open);
            Strip(w, (along, lat) => true);
            w.BoardTrailsNow();
            Say($"[switch] stripped and Open: {w.TrailLabelOf(0)}, ready {w.TrailReady(0)}");
            Assert.That(w.TrailLabelOf(0), Is.EqualTo(TrailSnowLabel.Bare));
            Assert.That(w.TrailReady(0), Is.False, "Bare closes a trail whatever its switch");
        }

        [Test]
        public void SW12_ThePlayersOwnCloseNeverStartsTheLateSeason()
        {
            var auto = NetWorld(600);
            auto.BoardTrailsNow();
            Strip(auto, (along, lat) => true);
            auto.BoardTrailsNow();
            var closed = NetWorld(600);
            closed.BoardTrailsNow();
            Switch(closed, 0, TrailSwitch.Closed);
            Strip(closed, (along, lat) => true);
            closed.BoardTrailsNow();
            Say($"[switch] goes Bare: on Auto closed-by-Bare {auto.LastBoardClosedByBare}, Closed by the player {closed.LastBoardClosedByBare}");
            Assert.That(auto.LastBoardClosedByBare, Is.True, "an open trail falling to Bare is what starts the late season");
            Assert.That(closed.LastBoardClosedByBare, Is.False, "a trail the player closed doesn't (owner, 2c Q3)");
        }

        [Test]
        public void SW13_ClosingPartOfARunShutsOnlyThatPiece()
        {
            // One run in two pieces, top and bottom, as a shaped trail that takes only the top would leave it.
            var trails = new ulong[] { 21 };
            var edges = new System.Collections.Generic.List<(int from, int to, int trail)> { (2, 1, 0), (1, 0, 0) };
            var net = SimNetwork.Of(3, edges, trails);
            var design = new SimDesign(1, 0x2C_0001UL, 0x5EED_0042UL, DayHours.Default, Array.Empty<LiftInput>(), 1, net);
            var w = World(600, null, design: design);
            int top = -1;
            for (int e = 0; e < net.EdgeFrom.Length; e++) if (net.EdgeFrom[e] == 2) top = e;
            Switch(w, 0, TrailSwitch.Closed, onlyEdge: top);
            Assert.That(w.EdgeReadyOf(top), Is.False, "the closed piece");
            Assert.That(w.EdgeReadyOf(1 - top), Is.True, "the rest of the run");
            Assert.That(w.TrailReady(0), Is.True, "a run is open while any piece of it is");
            Switch(w, 0, TrailSwitch.Closed);
            Assert.That(w.TrailReady(0), Is.False);
        }

        [Test]
        public void SW14_TheSwitchTableAllocatesNothingOnceWarm()
        {
            var w = NetWorld(600);
            for (int i = 0; i < WarmCalls; i++) { w.RefreshTrailRunsNow(); w.BoardTrailsNow(); }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10; i++) { w.RefreshTrailRunsNow(); w.BoardTrailsNow(); }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Say($"[switch] ten boards: {bytes} bytes");
            Assert.That(bytes, Is.Zero);
        }

        // ================= 4.07 B1 part 2c: the trail snow in the save (sidecar v12) =================

        /// <summary>
        /// The v12 fixture's world (and the save test's): one double's green (GuestFixture), groomed nightly, over three days of
        /// the golden weather from a 600 mm seed, the late season set, saved halfway through an hour.
        /// </summary>
        internal static SimWorld TrailSaveWorld()
        {
            var w = World(600, null, design: GuestFixture.OneDouble());
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, GroomedLayout(w)));
            RunDays(w, 3);
            long half = w.FaceMs + SimWorld.HourMs / 2;
            while (w.FaceMs < half) w.Step(1);
            w.SetLateSeason(true, 100);
            return w;
        }

        /// <summary>
        /// Task 4.25's sidecar fixture: <see cref="TrailSaveWorld"/>'s run with two dev groomers, saved at 2:20 AM, part way
        /// through the night shift (its plan, lanes and carry in the bytes).
        /// </summary>
        internal static SimWorld GroomSaveWorld()
        {
            var w = World(600, null, design: GuestFixture.OneDouble());
            var layout = GroomedLayout(w);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, layout));
            Groomers(w, layout);
            RunDays(w, 3);
            while (w.HourIndex < 0 || w.HourIndex % 24 != 2) w.Step(1);
            long at = w.FaceMs + SimWorld.HourMs / 3;
            while (w.FaceMs < at) w.Step(1);
            return w;
        }

        /// <summary>The first network trail as a groomed run (the fixture's layout; deterministic, the game sends the same).</summary>
        /// <summary>Task 4.25 round 3: a layout run for every network trail, side by side (the first at x −150 m, the next
        /// at +150 m), each on its trail's first segment.</summary>
        internal static TrailSnowLayout TwoRunLayout(SimWorld w)
        {
            var net = w.Design.Network;
            var runs = new TrailSnowInput[net.TrailIds.Length];
            for (int k = 0; k < runs.Length; k++)
            {
                int edge = -1;
                for (int e = 0; e < net.EdgeTrail.Length && edge < 0; e++) if (net.EdgeTrail[e] == k) edge = e;
                runs[k] = Run(net.TrailIds[k], k == 0 ? -150_000 : 150_000, neverGroom: false);
                runs[k].SegmentEdge = new[] { Math.Max(0, edge) };
            }
            return TrailSnowLayout.Build(W, D, Origin, Origin, runs, Pacing.Default.FineCellCap, net.ShapeHash);
        }

        internal static TrailSnowLayout GroomedLayout(SimWorld w, int dx = 0)
        {
            var net = w.Design.Network;
            int edge = -1;
            for (int e = 0; e < net.EdgeTrail.Length && edge < 0; e++) if (net.EdgeTrail[e] == 0) edge = e;
            var run = Run(net.TrailIds[0], 150_000, neverGroom: false, dx: dx);
            run.SegmentEdge = new[] { Math.Max(0, edge) };
            return TrailSnowLayout.Build(W, D, Origin, Origin, new[] { run }, Pacing.Default.FineCellCap, net.ShapeHash);
        }

        /// <summary>A save read back as the game reopens it: the state, then the inputs the game resends after every load.</summary>
        internal static SimWorld Reopen(byte[] bytes) => Reopen(bytes, null);

        /// <summary>The same, with what the game sends between the restore and the snow's inputs (task 4.31: a reopened save's
        /// terrain edits reach the game's snowpack send there).</summary>
        internal static SimWorld Reopen(byte[] bytes, Action<SimWorld> beforeInputs)
        {
            var back = SimSidecar.Read(bytes, Steep, GuestFixture.OneDouble(), SnowFieldTests.Site, out _, SimWeatherTests.Golden());
            beforeInputs?.Invoke(back);
            SnowFieldTests.SendInputs(back, Small);
            return back;
        }

        static int FineDiffers(FineSnow a, FineSnow b)
        {
            if (a.Cells != b.Cells) return int.MaxValue;
            int n = 0;
            for (int f = 0; f < a.Cells; f++)
                if (a.Swe[f] != b.Swe[f] || a.Density[f] != b.Density[f] || a.Passes[f] != b.Passes[f] || a.Moguls[f] != b.Moguls[f]
                    || a.Type[f] != b.Type[f] || a.Age[f] != b.Age[f] || a.Flags[f] != b.Flags[f]) n++;
            return n;
        }

        [Test]
        public void TS20_ASaveMidHourTakesItsTrailSnowBackAndPlaysOnTheSame()
        {
            var w = TrailSaveWorld();
            ulong hash = w.Hash();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            byte[] bytes = w.SaveState();
            double encodeMs = watch.Elapsed.TotalMilliseconds;
            watch.Restart();
            var back = Reopen(bytes);
            double decodeMs = watch.Elapsed.TotalMilliseconds;
            Assert.That(back.Hash(), Is.EqualTo(hash), "the reopened board is live at once: the check value matches");
            Assert.That(back.TrailSnowWaiting, Is.True, "the trail snow waits for the layout");
            Assert.That(back.LateSeason, Is.True, "the late season comes back");
            byte[] again = back.SaveState();
            Assert.That(again, Is.EqualTo(bytes), "saving again before the layout arrives writes the same bytes");
            back.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, GroomedLayout(back)));
            Assert.That(back.TrailSnowWaiting, Is.False);
            int differ = FineDiffers(w.FineSnow, back.FineSnow);
            Assert.That(differ, Is.Zero, "every square as saved");
            Assert.That(back.TrailLabelOf(0), Is.EqualTo(w.TrailLabelOf(0)));
            Assert.That(back.TrailCoverPermilleOf(0), Is.EqualTo(w.TrailCoverPermilleOf(0)));
            Assert.That(back.TrailBlocksReseeded, Is.Zero);
            Assert.That(BlocksOff(back), Is.Zero);
            Assert.That(back.Hash(), Is.EqualTo(hash), "the layout arriving changes nothing");
            RunDays(w, 3);
            RunDays(back, 3);
            Say($"[save] trail block over {w.FineSnow.Cells} fine cells: sidecar {bytes.Length} B; encode {encodeMs:F1} ms, decode {decodeMs:F1} ms; " +
                $"three days later the hashes {(w.Hash() == back.Hash() ? "match" : "DIFFER")}, {FineDiffers(w.FineSnow, back.FineSnow)} squares differ");
            Assert.That(back.Hash(), Is.EqualTo(w.Hash()), "three days on, the same future");
            Assert.That(FineDiffers(w.FineSnow, back.FineSnow), Is.Zero);
        }

        [Test]
        public void TS21_ADifferentLayoutKeepsTheSharedSquaresAndEveryBlockAddsUp()
        {
            var w = TrailSaveWorld();
            var back = Reopen(w.SaveState());
            var wider = GroomedLayout(back, dx: 40_000);   // the same trail drawn askew: some blocks shared, some new
            back.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, wider));
            var saved = w.FineSnow;
            var now = back.FineSnow;
            int shared = 0, kept = 0;
            for (int b = 0; b < now.Layout.Blocks; b++)
            {
                int ob = saved.Layout.BlockOf(now.Layout.BlockCell[b]);
                if (ob < 0) continue;
                shared++;
                bool same = true;
                for (int k = 0; k < now.BlockCells && same; k++)
                    same = now.Swe[b * now.BlockCells + k] == saved.Swe[ob * saved.BlockCells + k]
                        && now.Flags[b * now.BlockCells + k] == saved.Flags[ob * saved.BlockCells + k];
                if (same) kept++;
            }
            Say($"[save] askew layout: {shared} of {now.Layout.Blocks} blocks shared with the save, {kept} kept exactly; {back.TrailBlocksReseeded} reseeded");
            Assert.That(shared, Is.GreaterThan(0));
            Assert.That(kept, Is.EqualTo(shared), "every shared block keeps its squares");
            Assert.That(BlocksOff(back), Is.Zero, "every block adds up to its 8 m cell");
        }

        [Test]
        public void TS22_TheAfterRestoreHourAllocatesNothingOnceWarm()
        {
            var back = Reopen(TrailSaveWorld().SaveState());
            back.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, GroomedLayout(back)));
            for (int i = 0; i < WarmCalls; i++) back.BoardTrailsNow();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10; i++) back.BoardTrailsNow();
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
        }

        [Test]
        public void TS24_ASaveWithAnHourInFlightKeepsItsRunoff()
        {
            // Finding B2c-4: the runoff of the hour in flight reaches the ponds when it lands, after a reopen too.
            var w = TrailSaveWorld();
            int guard = 0;
            while (!w.SnowInFlight && guard++ < 100_000) w.Step(1);
            Assert.That(w.SnowInFlight, Is.True);
            w.JoinSnow();
            var runoff = w.Snow.Field.RunoffHour;
            for (int c = 0; c < runoff.Length; c += 7) runoff[c] = 1 + c % 900;
            byte[] bytes = w.SaveState();
            var back = Reopen(bytes);
            Assert.That(back.SnowInFlight, Is.True);
            Assert.That(back.Snow.Field.RunoffHour, Is.EqualTo(runoff), "the hour's runoff comes back");
            Assert.That(back.SaveState(), Is.EqualTo(bytes), "and saves the same bytes again");
            // Landed, nothing is in flight: an empty runoff block.
            while (w.SnowInFlight) w.Step(1);
            var landed = Reopen(w.SaveState());
            Assert.That(System.Array.TrueForAll(landed.Snow.Field.RunoffHour, v => v == 0), Is.True);
        }

        [Test]
        public void TS23_AnOlderSidecarSeedsTheTrailSnowAsBefore()
        {
            // The v11 fixture has no trail snow block: the layout seeds from the 8 m snow, as 2b did.
            byte[] v11 = System.IO.File.ReadAllBytes(System.IO.Path.Combine(TestData.Folder(System.IO.Path.Combine("formats", "v11-sim")), "golden.sim"));
            var w = SimSidecar.Read(v11, Pacing.Default, SeasonRunner.RideDownDesign(true), SimSite.None, out var header);
            Assert.That(header.SidecarVersion, Is.EqualTo(11));
            Assert.That(w.TrailSnowWaiting, Is.False, "nothing waits");
            Assert.That(w.LateSeason, Is.False);
        }

        [Test]
        public void TS09_ALightPassEvensLessThanAHeavyOne()
        {
            var light = World(1500, Layout(Run(11, 150_000, neverGroom: true)));
            var heavy = World(1500, Layout(Run(11, 150_000, neverGroom: true)));
            RunDays(light, 2);
            RunDays(heavy, 2);
            long l0 = TrailWater(light, 0);
            Assert.That(light.GroomTrail(0, GroomStrength.Light(Pacing.Default)), Is.True);
            Assert.That(heavy.GroomTrail(0, GroomStrength.Heavy(Pacing.Default)), Is.True);
            long Spread(SimWorld w)
            {
                var fine = w.FineSnow; var L = fine.Layout;
                var lo = new System.Collections.Generic.Dictionary<int, int>(); var hi = new System.Collections.Generic.Dictionary<int, int>();
                for (int f = 0; f < fine.Cells; f++)
                {
                    if (L.Owner[f] != 0) continue;
                    int a = L.AlongMm[f];
                    lo[a] = lo.TryGetValue(a, out int x) ? Math.Min(x, fine.Swe[f]) : fine.Swe[f];
                    hi[a] = hi.TryGetValue(a, out int y) ? Math.Max(y, fine.Swe[f]) : fine.Swe[f];
                }
                long sum = 0; foreach (var kv in lo) sum += hi[kv.Key] - kv.Value;
                return sum / Math.Max(1, lo.Count);
            }
            long sl = Spread(light), sh = Spread(heavy);
            Say($"[strength] spread across the run after one pass: light {sl} µm, heavy {sh} µm");
            Assert.That(TrailWater(light, 0), Is.EqualTo(l0), "a light pass keeps the water too");
            Assert.That(sh, Is.LessThan(sl), "a heavy pass evens more");
        }

        /// <summary>
        /// SN-23 v5 (task 4.16, owner 2026-12-01: "a grooming push should smooth the snow out to an even thickness"): a 13 ft
        /// whale across a 2 ft run (over the till's 10 ft limit) is pushed out along it and across its width: the peak falls
        /// to under half, every station is one depth across, the snow beside it rises, and no water is made or lost.
        /// </summary>
        [Test]
        public void TS31_APushSpreadsAWhaleToAnEvenThickness()
        {
            var w = World(600, Layout(Run(11, 150_000, neverGroom: true)));
            w.JoinSnow();
            var fine = w.FineSnow; var L = fine.Layout;
            const int From = 300_000, To = 312_000;
            for (int f = 0; f < fine.Cells; f++)
            {
                if (L.Owner[f] != 0 || L.AlongMm[f] < From || L.AlongMm[f] >= To) continue;
                long depth = fine.DepthUm(f) + 4_000_000;
                fine.Swe[f] += 4_000_000 * 400 / 1000;   // 4 m of 400 kg/m³ machine snow
                fine.Density[f] = (ushort)((long)fine.Swe[f] * 1000 * FineSnow.DensityOne / depth);
                fine.Type[f] = (byte)SnowType.MM;
            }
            long before = TrailWater(w, 0);
            long Peak() { long m = 0; for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0) m = Math.Max(m, fine.DepthUm(f)); return m; }
            long Mean(int a0, int a1)
            {
                long s = 0; int n = 0;
                for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0 && L.AlongMm[f] >= a0 && L.AlongMm[f] < a1) { s += fine.DepthUm(f); n++; }
                return s / Math.Max(1, n);
            }
            long peak0 = Peak(), beside0 = Mean(To + 10_000, To + 20_000);
            Assert.That(w.GroomTrail(0, GroomStrength.Heavy(Pacing.Default)), Is.True);
            long peak1 = Peak(), beside1 = Mean(To + 10_000, To + 20_000);
            // Across the width at each station (a fine cell of along): the spread of depths.
            var lo = new System.Collections.Generic.Dictionary<int, long>(); var hi = new System.Collections.Generic.Dictionary<int, long>();
            int st = L.FineMetres * 1000;
            for (int f = 0; f < fine.Cells; f++)
            {
                if (L.Owner[f] != 0 || (fine.Flags[f] & FineSnow.GroomMask) == 0) continue;
                int a = L.AlongMm[f] / st;
                long d = fine.DepthUm(f);
                lo[a] = lo.TryGetValue(a, out long x) ? Math.Min(x, d) : d;
                hi[a] = hi.TryGetValue(a, out long y) ? Math.Max(y, d) : d;
            }
            long across = 0; foreach (var kv in lo) across = Math.Max(across, hi[kv.Key] - kv.Value);
            Say($"[push] peak {peak0 / 1000} -> {peak1 / 1000} mm; 10-20 m past the whale {beside0 / 1000} -> {beside1 / 1000} mm; " +
                $"widest spread across a station {across / 1000} mm");
            Assert.That(TrailWater(w, 0), Is.EqualTo(before), "a push moves water, never makes or loses it");
            Assert.That(peak1, Is.LessThan(peak0 / 2), "the whale is pushed out");
            Assert.That(beside1, Is.GreaterThan(beside0 + 100_000), "onto the snow beside it");
            Assert.That(across, Is.LessThan(50_000), "one depth across the run");
        }

        // ================= SN-23 v6: the push (task 4.16 round 3, owner 2026-12-02, finding F6) =================

        /// <summary>Machine snow <paramref name="metres"/> deep on the trail's cells from <paramref name="from"/> to
        /// <paramref name="to"/> along (or on the cells <paramref name="where"/> picks), fresh (still curing).</summary>
        internal static void Whale(SimWorld w, int from, int to, int metres, Func<int, bool> where = null)
        {
            var fine = w.FineSnow; var L = fine.Layout;
            for (int f = 0; f < fine.Cells; f++)
            {
                if (where != null ? !where(f) : (L.Owner[f] != 0 || L.AlongMm[f] < from || L.AlongMm[f] >= to)) continue;
                long depth = fine.DepthUm(f) + metres * 1_000_000L;
                fine.Swe[f] += (int)(metres * 1_000_000L * 400 / 1000);
                fine.Density[f] = (ushort)((long)fine.Swe[f] * 1000 * FineSnow.DensityOne / depth);
                fine.Type[f] = (byte)SnowType.MM;
                fine.Age[f] = 0;
                // New gun snow on pushed snow takes its mark away, as a gun's landing does (SN-23 v9): a raw pile again.
                fine.Flags[f] = (byte)(fine.Flags[f] & ~FineSnow.Pushed);
            }
        }

        static long AllWater(SimWorld w) { long s = 0; var fine = w.FineSnow; for (int f = 0; f < fine.Cells; f++) s += fine.Swe[f]; return s; }

        static int CoveredAcross(SimWorld w, int from, int to, long depthUm)
        {
            var fine = w.FineSnow; var L = fine.Layout;
            int n = 0;
            for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0 && L.AlongMm[f] >= from && L.AlongMm[f] < to && fine.DepthUm(f) >= depthUm) n++;
            return n;
        }

        /// <summary>
        /// SN-23 v7 (task 4.37, owner 2026-12-06): with too little snow for the whole width, a push spreads "what is there
        /// into a width of acceptable depth ... a function of overall trail width at a given station". A whale on a run too
        /// thin to ski is laid out as one strip the whole length: the same share of every station's own width, centred,
        /// at the push depth, never narrower than a groomer pass (the run rates Covered, SN-20 v5). The cells outside the
        /// strip are untouched, and no water is made or lost.
        /// </summary>
        [Test]
        public void TP01_APushShortOfSnowLaysTheSameShareOfEveryStationsWidth()
        {
            var w = NetWorld(60);   // 2.4 in: under any cover
            Whale(w, 300_000, 330_000, 4);
            w.RateTrailsNow();
            var before = w.TrailLabelOf(0);
            long water = AllWater(w);
            var fine = w.FineSnow; var L = fine.Layout;
            long floor = w.PushFloorUmOf(0);
            Assert.That(w.PushRun(0, 0, long.MaxValue, false, out long cost, out bool ribbon, out bool uncured, out int strip), Is.True, "there is snow to lay");
            Assert.That(ribbon, Is.True, "enough for a ribbon the whole length");
            Assert.That(uncured, Is.True, "the whale is fresh");
            Assert.That(strip, Is.InRange(1, 999), "more than a groomer pass, less than the whole width");
            Assert.That(AllWater(w), Is.EqualTo(water), "the estimate moves nothing");
            Assert.That(w.PushRun(0, 0, long.MaxValue, true, out long spent, out _, out _, out int stripWorked), Is.True);
            Assert.That(spent, Is.EqualTo(cost), "the estimate is the work");
            Assert.That(stripWorked, Is.EqualTo(strip), "and the strip told is the strip laid");
            w.RateTrailsNow();
            // Row by row, centre-out: the strip's cells stand at the floor or over, the cells outside it were never touched.
            int rows = w.PushRowsOf(0), narrowest = int.MaxValue, widest = 0, checkedRows = 0;
            for (int r = 0; r < rows; r++)
            {
                int[] cells = w.PushRowOf(0, r, strip, out int k);
                if (L.AlongMm[cells[0]] >= 295_000 && L.AlongMm[cells[0]] < 335_000) continue;   // the pile's own rows keep the push depth across
                checkedRows++;
                for (int c = 0; c < cells.Length; c++)
                {
                    int f = cells[c];
                    if (c < k) Assert.That(fine.DepthUm(f), Is.GreaterThanOrEqualTo(floor), $"row {r}, cell {c} of {cells.Length}: inside the strip of {k}");
                    else
                    {
                        Assert.That(fine.DepthUm(f), Is.LessThan(floor), $"row {r}, cell {c} of {cells.Length}: outside the strip of {k}");
                        // SN-23 v8: the strip's edge eases off over the next cells (steps down from the push depth); past them
                        // nothing was touched.
                        if (c >= k + 2 * w.PushFeatherCells) Assert.That(fine.Flags[f] & FineSnow.GroomMask, Is.Zero, "and left as it was");
                        else Assert.That(fine.DepthUm(f), Is.GreaterThan(100_000), "the eased edge stands over the 2.4 in beside it");
                    }
                }
                int share = k * 1000 / cells.Length;
                narrowest = Math.Min(narrowest, share); widest = Math.Max(widest, share);
                Assert.That(k * 1000, Is.GreaterThanOrEqualTo(cells.Length * strip), "at least the share");
                Assert.That((k - 1) * 1000, Is.LessThan(cells.Length * strip).Or.Zero, "and no cell more than it needs (but a pass's worth)");
            }
            Say($"[push] {before} -> {w.TrailLabelOf(0)}, cover {w.TrailCoverPermilleOf(0)} ‰, walk {w.TrailWalkMmOf(0)} mm; the strip {strip} ‰ of the width over " +
                $"{checkedRows} rows (each row's own share {narrowest} to {widest} ‰); work {cost / 1e6 * 1.308:N0} yd³·haul");
            Assert.That(checkedRows, Is.GreaterThan(50));
            Assert.That(AllWater(w), Is.EqualTo(water), "a push moves water, never makes or loses it");
            Assert.That(before, Is.EqualTo(TrailSnowLabel.Bare));
            Assert.That(w.TrailLabelOf(0), Is.EqualTo(TrailSnowLabel.Covered), "a line at least a groomer pass wide, top to bottom");
            Assert.That(w.TrailWalkMmOf(0), Is.Zero);
            // Nothing left to lay: a second push finds no work.
            Assert.That(w.PushRun(0, 0, long.MaxValue, false, out long again, out _, out _) && again > 0, Is.False, "the push is finished");
        }

        /// <summary>SN-23 v7: with snow enough, the push fills the whole width of every station to the push depth.</summary>
        [Test]
        public void TP05_APushWithSnowEnoughFillsTheWholeWidth()
        {
            var w = NetWorld(60);
            Whale(w, 150_000, 450_000, 3);
            long water = AllWater(w);
            var fine = w.FineSnow; var L = fine.Layout;
            long floor = w.PushFloorUmOf(0);
            Assert.That(w.PushRun(0, 0, long.MaxValue, false, out long cost, out _, out _, out int strip), Is.True);
            Assert.That(strip, Is.EqualTo(1000), "the whole width");
            Assert.That(w.PushRun(0, 0, long.MaxValue, true, out long spent, out _, out _), Is.True);
            Assert.That(spent, Is.EqualTo(cost));
            int under = 0, cells = 0;
            for (int f = 0; f < fine.Cells; f++)
            {
                if (L.Owner[f] != 0) continue;
                cells++;
                if (fine.DepthUm(f) < floor) under++;
            }
            Say($"[push] snow enough: {under} of {cells} cells under the floor after the push; work {cost / 1e6 * 1.308:N0} yd³·haul");
            Assert.That(under, Is.Zero, "every cell of the trail stands at the floor or over");
            Assert.That(AllWater(w), Is.EqualTo(water));
        }

        /// <summary>SN-23 v7: never narrower than a groomer pass. A pile too small for a ribbon the whole length lays the
        /// ribbon alone, outward from the pile as far as it goes ("If pushing only gets a single groomer pass at an
        /// acceptable depth, then so be it", owner 2026-12-02).</summary>
        [Test]
        public void TP06_APileTooSmallForTheLengthLaysOnlyTheRibbonFromThePile()
        {
            var w = NetWorld(60);
            Whale(w, 300_000, 306_000, 2);
            long water = AllWater(w);
            long floor = w.PushFloorUmOf(0);
            Assert.That(w.PushRun(0, 0, long.MaxValue, false, out long cost, out bool ribbon, out _, out int strip), Is.True);
            Assert.That(ribbon, Is.False, "not enough for the whole length");
            Assert.That(strip, Is.Zero, "the ribbon alone");
            Assert.That(w.PushRun(0, 0, long.MaxValue, true, out long spent, out _, out _), Is.True);
            Assert.That(spent, Is.EqualTo(cost));
            int by = CoveredAcross(w, 280_000, 295_000, floor), far = CoveredAcross(w, 20_000, 40_000, floor);
            var fine = w.FineSnow; var L = fine.Layout;
            int widestRow = 0, rows = w.PushRowsOf(0);
            for (int r = 0; r < rows; r++)
            {
                int[] cells = w.PushRowOf(0, r, 0, out int k);
                if (L.AlongMm[cells[0]] >= 295_000 && L.AlongMm[cells[0]] < 311_000) continue;
                int covered = 0;
                for (int c = 0; c < cells.Length; c++) if (fine.DepthUm(cells[c]) >= floor) { covered++; Assert.That(c, Is.LessThan(k), "only ribbon cells are laid"); }
                widestRow = Math.Max(widestRow, covered);
            }
            Say($"[push] a small pile: covered cells in 15 m by it {by}, 260 m up the run {far}; the widest laid row {widestRow} cells");
            Assert.That(by, Is.GreaterThan(0), "the ribbon starts at the pile");
            Assert.That(far, Is.Zero, "and stops where the snow ran out");
            Assert.That(AllWater(w), Is.EqualTo(water));
        }

        /// <summary>
        /// SN-23 v8 (owner 2026-12-07: "Light should just locally smooth the whales"): a Light push lays the whale's snow
        /// no farther than its reach (200 ft) from where it lies: the whole width beside the pile, narrowing to a groomer
        /// pass at the reach's end, and nothing past it. What the reach has no use for stays by the pile as a rise.
        /// </summary>
        [Test]
        public void TP07_ALightPushStaysByThePileAndNarrowsAway()
        {
            var w = NetWorld(60);
            Whale(w, 300_000, 330_000, 4);
            long water = AllWater(w), floor = w.PushFloorUmOf(0);
            int reach = w.PushReachMm(PushLevel.Light);
            Assert.That(reach, Is.EqualTo(60_960), "200 ft");
            Assert.That(w.PushRun(0, 0, long.MaxValue, false, out long cost, out bool ribbon, out _, out int strip, reach), Is.True);
            Assert.That(ribbon, Is.False, "a Light push lays no line the whole length");
            Assert.That(strip, Is.EqualTo(1000), "the whole width at the pile");
            Assert.That(w.PushRun(0, 0, long.MaxValue, true, out long spent, out _, out _, out _, reach), Is.True);
            Assert.That(spent, Is.EqualTo(cost), "the estimate is the work");
            int by = CoveredAcross(w, 335_000, 340_000, floor), mid = CoveredAcross(w, 365_000, 370_000, floor), tip = CoveredAcross(w, 384_000, 389_000, floor);
            int past = CoveredAcross(w, 330_000 + reach + 3_000, 760_000, floor) + CoveredAcross(w, 0, 300_000 - reach - 3_000, floor);
            Say($"[push] Light: covered cells in 5 m of run just past the pile {by}, at 115 to 130 ft {mid}, at 175 to 195 ft {tip}, past the reach {past}; " +
                $"work {cost / 1e6 * 1.308:N0} yd³·haul");
            Assert.That(past, Is.Zero, "nothing past the reach");
            Assert.That(by, Is.GreaterThan(mid), "the strip narrows away from the pile");
            Assert.That(mid, Is.GreaterThan(tip));
            Assert.That(tip, Is.GreaterThan(0), "down to a groomer pass at the reach's end");
            Assert.That(AllWater(w), Is.EqualTo(water), "a push moves water, never makes or loses it");
            Assert.That(w.PushLeft, Is.False, "the push is finished: its whole job is done");
            // (The rise it leaves is still a pile: choosing Light again is a new, smaller job that takes it a reach farther.)
            w.PushRun(0, 0, long.MaxValue, false, out long again, out _, out _, out _, reach);
            Assert.That(again, Is.LessThan(cost), "a second Light push has less to do");
            // The last pass: what is left of the whale is a rise over the snow beside it, not a wall.
            long tallest = 0;
            var fine = w.FineSnow; var L = fine.Layout;
            for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0) tallest = Math.Max(tallest, fine.DepthUm(f));
            Say($"[push] Light: the whale (4 m) is a rise of {tallest / 25400.0:N0} in at its top after the last pass");
            Assert.That(tallest, Is.LessThan(2_500_000), "the 4 m whale is lowered");
            Assert.That(tallest, Is.GreaterThan(floor * 2), "and left as a rise (a Light push takes it no farther)");
            Assert.That(AllWater(w), Is.EqualTo(water));
        }

        /// <summary>SN-23 v8 (owner 2026-12-07: "users should be able to choose how aggressive their push is (and how much
        /// time and resources to put into it)"): Light, Medium and High take the same whale farther and farther, cover
        /// more of the run and cost more work.</summary>
        [Test]
        public void TP08_AHarderPushGoesFartherCoversMoreAndCostsMore()
        {
            var levels = new[] { PushLevel.Light, PushLevel.Medium, PushLevel.High };
            var cost = new long[3]; var cover = new int[3]; var at500 = new int[3]; var far = new int[3];
            for (int k = 0; k < 3; k++)
            {
                var w = NetWorld(60);
                Whale(w, 300_000, 330_000, 4);
                long water = AllWater(w), floor = w.PushFloorUmOf(0);
                int reach = w.PushReachMm(levels[k]);
                Assert.That(w.PushRun(0, 0, long.MaxValue, true, out cost[k], out _, out _, out _, reach), Is.True);
                cover[k] = CoveredAcross(w, 0, 760_000, floor);
                at500[k] = CoveredAcross(w, 150_000, 160_000, floor);   // about 500 ft up the run from the whale
                far[k] = CoveredAcross(w, 20_000, 40_000, floor);       // about 900 ft
                Assert.That(AllWater(w), Is.EqualTo(water));
            }
            Say($"[push] Light / Medium / High: cells at the floor {cover[0]} / {cover[1]} / {cover[2]}; work {cost[0] / 1e6 * 1.308:N0} / {cost[1] / 1e6 * 1.308:N0} / " +
                $"{cost[2] / 1e6 * 1.308:N0} yd³·haul; 500 ft away {at500[0]} / {at500[1]} / {at500[2]}; 900 ft away {far[0]} / {far[1]} / {far[2]}");
            Assert.That(cost[0], Is.LessThan(cost[1]));
            Assert.That(cost[1], Is.LessThan(cost[2]));
            Assert.That(cover[0], Is.LessThan(cover[1]));
            Assert.That(cover[1], Is.LessThan(cover[2]));
            Assert.That(at500[0], Is.Zero, "past Light's 200 ft");
            Assert.That(at500[1], Is.GreaterThan(0), "inside Medium's 600 ft");
            Assert.That(far[1], Is.Zero, "past Medium's 600 ft");
            Assert.That(far[2], Is.GreaterThan(0), "High lays the whole length");
        }

        /// <summary>SN-23 v9: a push with a reach worked in slices (shift by shift, each carrying on with the job fixed when
        /// the push was chosen) ends exactly where the same push done in one go ends, for the same work.</summary>
        [Test]
        public void TP09_APushWithAReachWorkedInSlicesEndsTheSame()
        {
            foreach (var level in new[] { PushLevel.Light, PushLevel.Medium })
            {
                SimWorld Make() { var x = NetWorld(60); Whale(x, 300_000, 330_000, 4); return x; }
                var one = Make(); var cut = Make();
                int reach = one.PushReachMm(level);
                long water = AllWater(one), floor = one.PushFloorUmOf(0);
                one.PushRun(0, 0, long.MaxValue, true, out long cost, out _, out _, out _, reach);
                int slices = 0;
                long worked = 0;
                do { cut.PushRun(0, 0, cost / 7, true, out long spent, out _, out _, out _, reach); slices++; worked += spent; }
                while (cut.PushLeft && slices < 60);
                int a = CoveredAcross(one, 0, 760_000, floor), b = CoveredAcross(cut, 0, 760_000, floor);
                Say($"[push] {level} in one go {a} cells at the floor for {cost / 1e6 * 1.308:N0} yd³·haul; in {slices} slices {b} cells for {worked / 1e6 * 1.308:N0}");
                Assert.That(b, Is.InRange(a * 99 / 100, a * 101 / 100));
                Assert.That(worked, Is.InRange(cost * 98 / 100, cost * 102 / 100), "and for the same work");
                Assert.That(slices, Is.InRange(7, 9));
                Assert.That(AllWater(cut), Is.EqualTo(water));
                long apart = 0;
                for (int f = 0; f < one.FineSnow.Cells; f++) apart = Math.Max(apart, Math.Abs((long)one.FineSnow.Swe[f] - cut.FineSnow.Swe[f]));
                Say($"[push] {level}: the cell farthest apart between the two differs by {apart / 1000.0:F1} mm of water");
                Assert.That(apart, Is.LessThan(30_000), "the same surface, cell by cell, within the slices' rounding");
            }
        }

        /// <summary>A push cut short has laid the nearest part; the next shifts carry on from the snow as it lies and finish
        /// the same job, and the same slices give the same bytes every run.</summary>
        [Test]
        public void TP02_APushCutShortCarriesOnAndIsTheSameEveryRun()
        {
            SimWorld Make() { var x = NetWorld(60); Whale(x, 300_000, 330_000, 4); return x; }
            var a = Make(); var b = Make();
            a.PushRun(0, 0, long.MaxValue, false, out long cost, out _, out _);
            long water = AllWater(a);
            foreach (var w in new[] { a, b })
            {
                Assert.That(w.PushRun(0, 0, cost / 4, true, out long first, out _, out _), Is.True);
                Assert.That(first, Is.LessThanOrEqualTo(cost / 4), "never over its budget");
                Assert.That(first, Is.GreaterThan(cost / 5), "and it uses it");
                w.RateTrailsNow();
                Assert.That(w.TrailLabelOf(0), Is.Not.EqualTo(TrailSnowLabel.Covered), "a quarter of the work: no line yet");
                Assert.That(AllWater(w), Is.EqualTo(water));
            }
            Assert.That(a.FineSnow.Swe, Is.EqualTo(b.FineSnow.Swe), "the same bytes");
            Assert.That(a.FineSnow.Density, Is.EqualTo(b.FineSnow.Density));
            a.PushRun(0, 0, long.MaxValue, false, out long left, out _, out _);
            Assert.That(left, Is.LessThan(cost), "less left than at the start");
            Assert.That(left, Is.GreaterThan(cost / 2), "about three quarters of it");
            int slices = 1;
            while (a.PushRun(0, 0, cost / 4, true, out long spent, out _, out _) && spent > 0 && slices < 40) slices++;
            a.RateTrailsNow();
            Say($"[push] cut in quarters: finished in {slices} slices; {a.TrailLabelOf(0)}, cover {a.TrailCoverPermilleOf(0)} ‰");
            Assert.That(a.TrailLabelOf(0), Is.EqualTo(TrailSnowLabel.Covered));
            Assert.That(slices, Is.InRange(4, 6), "about four quarters");
            Assert.That(AllWater(a), Is.EqualTo(water));
        }

        /// <summary>The work counts how far the snow travels: the same whale at the run's end costs more to lay out than in its middle.</summary>
        [Test]
        public void TP03_ALongHaulIsMoreWork()
        {
            var mid = NetWorld(60); Whale(mid, 365_000, 395_000, 4);
            var end = NetWorld(60); Whale(end, 5_000, 35_000, 4);
            mid.PushRun(0, 0, long.MaxValue, false, out long cMid, out _, out _);
            end.PushRun(0, 0, long.MaxValue, false, out long cEnd, out _, out _);
            Say($"[push] the whale in the middle {cMid / 1e6 * 1.308:N0} yd³·haul, at the end {cEnd / 1e6 * 1.308:N0}");
            Assert.That(cEnd, Is.GreaterThan(cMid * 3 / 2));
        }

        /// <summary>A gun's snow that landed just past the painted edge is collected (within a groomer pass of it); farther
        /// out it stays where the gun threw it.</summary>
        [Test]
        public void TP04_APushCollectsGunSnowJustPastTheEdge()
        {
            var w = NetWorld(60);
            var fine = w.FineSnow; var L = fine.Layout;
            // The unowned fine cells beside the trail at 300 to 330 m along (their place read off their nearest trail cell).
            var near = new System.Collections.Generic.HashSet<int>();
            int per = L.PerSide, bc = L.BlockCells, gw = L.GridWidth;
            (int x, int y) At(int f) { int b = f / bc, k = f - b * bc, cell = L.BlockCell[b]; return (cell % gw * per + k % per, cell / gw * per + k / per); }
            var owned = new System.Collections.Generic.Dictionary<(int, int), int>();
            for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0) owned[At(f)] = f;
            for (int f = 0; f < fine.Cells; f++)
            {
                if (L.Owner[f] >= 0) continue;
                var (x, y) = At(f);
                foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    if (owned.TryGetValue((x + dx, y + dy), out int t) && L.AlongMm[t] >= 300_000 && L.AlongMm[t] < 330_000) near.Add(f);
            }
            Assert.That(near.Count, Is.GreaterThan(10), "unowned fine cells along the edge");
            Whale(w, 0, 0, 5, f => near.Contains(f));
            long pile = 0; foreach (int f in near) pile += fine.Swe[f];
            long water = AllWater(w), trail0 = TrailWater(w, 0);
            Assert.That(w.PushRun(0, 0, long.MaxValue, true, out long spent, out _, out _), Is.True, "the snow past the edge is a push's to lay");
            long trail1 = TrailWater(w, 0);
            Say($"[push] {near.Count} cells past the edge held a 5 m pile: the trail's water {trail0 / 1e6:N1} -> {trail1 / 1e6:N1} m of water-cells");
            Assert.That(AllWater(w), Is.EqualTo(water));
            Assert.That(trail1 - trail0, Is.GreaterThan(pile * 8 / 10), "most of the pile is on the trail now (what stays is the push depth where it lay)");
        }

        [Test]
        public void TS04_TheGroomerSkipsSnowTooThinToWork()
        {
            var w = World(200, Layout(Run(11, 150_000, neverGroom: false)));   // 8 in: under the 12 in floor
            w.JoinSnow();
            var hours = GroomDay(w, out long before, out long after);
            Assert.That(hours, Is.Empty, "a groomer would tear 8 in of snow to mud");
            Assert.That(after, Is.EqualTo(before));
        }

        [Test]
        public void TS05_IceGoesToLooseGranularThenGroomedAndFiveNightsHarden()
        {
            var w = World(600, Layout(Run(11, 150_000, neverGroom: false)));
            w.JoinSnow();
            var fine = w.FineSnow;
            int probe = -1;
            for (int f = 0; f < fine.Cells && probe < 0; f++) if (fine.Layout.Owner[f] == 0) probe = f;
            for (int f = 0; f < fine.Cells; f++) if (fine.Layout.Owner[f] == 0) fine.Type[f] = (byte)SnowType.IS;
            var seen = new SnowType[6];
            for (int night = 0; night < 6; night++)
            {
                for (int h = 12; h < 36; h++) w.HourStepTrails((night + 1) * 24 + h);   // noon to noon: a night's shifts (task 4.25)
                seen[night] = (SnowType)fine.Type[probe];
            }
            Say($"[types] nights: {string.Join(", ", seen)}");
            Assert.That(seen[0], Is.EqualTo(SnowType.LG), "ice breaks up first");
            Assert.That(seen[1], Is.EqualTo(SnowType.MG), "then it's machine groomed");
            Assert.That(seen[4], Is.EqualTo(SnowType.HP), "five groomings in a row harden it");
        }

        [Test]
        public void TS07_TheSameBytesOnOneAndFourThreads()
        {
            var layout = Layout(Run(11, 150_000, neverGroom: false), Run(12, -150_000, neverGroom: false, width: 20_000));
            var one = World(1500, layout, Pacing.Parse("SnowThreads = 1\nGroomWinchMaxGrade = 1000"));
            var four = World(1500, layout, Pacing.Parse("SnowThreads = 4\nGroomWinchMaxGrade = 1000"));
            RunDays(one, 2);
            RunDays(four, 2);
            int differ = 0;
            for (int f = 0; f < one.FineSnow.Cells; f++)
                if (one.FineSnow.Swe[f] != four.FineSnow.Swe[f] || one.FineSnow.Density[f] != four.FineSnow.Density[f]
                    || one.FineSnow.Type[f] != four.FineSnow.Type[f] || one.FineSnow.Flags[f] != four.FineSnow.Flags[f]) differ++;
            Assert.That(differ, Is.Zero, "the fine field doesn't depend on the threads");
            Assert.That(four.Snow.TileHashes, Is.EqualTo(one.Snow.TileHashes), "the 8 m snow too (the world hash has the thread count in its table)");
            Assert.That(four.SnowToday, Is.EqualTo(one.SnowToday));
            Assert.That(one.TrailRemovedTotal, Is.EqualTo(four.TrailRemovedTotal));
        }

        /// <summary>
        /// Task 4.34: the trails rate side by side on the snow crew (a trail a unit): each trail's label, walk, cover and
        /// surface, and the surface events in the trails' order, are the same on one thread as on three.
        /// </summary>
        [Test]
        public void TS07_TheRatingsAreTheSameOnOneAndThreeThreads()
        {
            var layout = Layout(Run(11, 150_000, neverGroom: false), Run(12, -150_000, neverGroom: false, width: 20_000),
                                Run(13, 0, neverGroom: true, width: 20_000));
            var one = World(1500, layout, Pacing.Parse("SnowThreads = 1\nGroomWinchMaxGrade = 1000"));
            var three = World(1500, layout, Pacing.Parse("SnowThreads = 3\nGroomWinchMaxGrade = 1000"));
            string Ratings(SimWorld w)
            {
                var sb = new System.Text.StringBuilder();
                for (int t = 0; t < layout.Trails; t++)
                    sb.Append($"{w.TrailLabelOf(t)}/{w.TrailWalkMmOf(t)}/{w.TrailCoverPermilleOf(t)}/{w.TrailRatingOf(t)} ");
                return sb.ToString();
            }
            string EventsOf(SimWorld w, long from)
            {
                var sb = new System.Text.StringBuilder();
                for (long q = from; q < w.Events.Count; q++)
                    if (w.Events.TryGet(q, out var ev) && ev.Type == SimEventType.TrailSurfaceChanged) sb.Append($"{ev.Tick}:{ev.Entity}:{ev.Value} ");
                return sb.ToString();
            }
            int surfaces = 0;
            for (int h = 0; h < 48; h++)
            {
                long s1 = one.Events.Count, s3 = three.Events.Count;
                long next = (one.FaceMs / SimWorld.HourMs + 1) * SimWorld.HourMs;
                while (one.FaceMs < next) one.Step(Pacing.Default.IdleTickFactor);
                while (three.FaceMs < next) three.Step(Pacing.Default.IdleTickFactor);
                one.JoinSnow(); three.JoinSnow();
                string e1 = EventsOf(one, s1), e3 = EventsOf(three, s3);
                Assert.That(Ratings(three), Is.EqualTo(Ratings(one)), $"hour {h}: the trails' ratings");
                Assert.That(e3, Is.EqualTo(e1), $"hour {h}: the surface events, in order");
                if (e1.Length > 0) surfaces++;
            }
            Say($"[rate threads] {Ratings(one)}; {surfaces} hours with surface events");
            Assert.That(surfaces, Is.GreaterThan(0), "the trails' surfaces change (groomed overnight)");
            // (Not the sidecar: its header carries the Pacing hash, and the two Pacings differ in SnowThreads.)
            int differ = 0;
            for (int f = 0; f < one.FineSnow.Cells; f++)
                if (one.FineSnow.Swe[f] != three.FineSnow.Swe[f] || one.FineSnow.Type[f] != three.FineSnow.Type[f]
                    || one.FineSnow.Flags[f] != three.FineSnow.Flags[f]) differ++;
            Assert.That(differ, Is.Zero, "the fine field");
        }

        /// <summary>
        /// Task 4.34: the wear and the trails' summary run on the snow crew in runs of whole blocks; a day of uneven traffic
        /// (every lane of every segment its own count, keyed) leaves every fine cell and the summary as on one thread.
        /// </summary>
        [Test]
        public void TS07_TheWearAndSummaryAreTheSameOnOneAndFourThreads()
        {
            var layout = Layout(Run(11, 150_000, neverGroom: false), Run(12, -150_000, neverGroom: false, width: 20_000),
                                Run(13, 0, neverGroom: true, width: 20_000));
            Assume.That(layout.Blocks, Is.GreaterThanOrEqualTo(64), "enough blocks for the crew");
            var one = World(1500, layout, Pacing.Parse("SnowThreads = 1\nGroomWinchMaxGrade = 1000"));
            var four = World(1500, layout, Pacing.Parse("SnowThreads = 4\nGroomWinchMaxGrade = 1000"));
            one.JoinSnow(); four.JoinSnow();
            int lanes = Pacing.Default.WearBands, edges = 0;
            foreach (int e in layout.Edge) edges = Math.Max(edges, e + 1);
            Assume.That(edges, Is.GreaterThan(0), "the layout has segments");
            var passes = new int[edges * lanes];
            for (int h = 0; h < 24; h++)
            {
                for (int k = 0; k < passes.Length; k++) passes[k] = (int)((uint)((k + 1) * 2654435761u ^ (uint)(h * 40503)) % 60);
                one.ApplyWear(passes, edges);
                four.ApplyWear(passes, edges);
            }
            var a = one.FineSnow; var b = four.FineSnow;
            int differ = 0, worn = 0;
            for (int f = 0; f < a.Cells; f++)
            {
                if (a.Swe[f] != b.Swe[f] || a.Type[f] != b.Type[f] || a.Flags[f] != b.Flags[f] || a.Passes[f] != b.Passes[f]
                    || a.Moguls[f] != b.Moguls[f] || a.Density[f] != b.Density[f]) differ++;
                if (a.Passes[f] > 0) worn++;
            }
            Say($"[wear threads] {layout.Blocks} blocks, {edges} segments, {worn} worn cells");
            Assert.That(worn, Is.GreaterThan(0), "the traffic wears the trails");
            Assert.That(differ, Is.Zero, "the fine field");
            one.SummariseNow(); four.SummariseNow();
            var s1 = Snap(one); var s4 = Snap(four);
            Assert.That(s4.TrailDepthMm, Is.EqualTo(s1.TrailDepthMm));
            Assert.That(s4.TrailPackedPermille, Is.EqualTo(s1.TrailPackedPermille));
            Assert.That(s1.TrailPackedPermille, Is.GreaterThan(0), "the wear packed some");
            Assert.That(s4.TrailBlocksGroomed, Is.EqualTo(s1.TrailBlocksGroomed));
            Assert.That(s4.TrailBlocksPowder, Is.EqualTo(s1.TrailBlocksPowder));
        }

        /// <summary>Two weeks of December on two groomed runs (one 20 m wide) from 1.5 m of snow: each day's world hash and
        /// the fine field, folded. A behaviour change re-pins it, with the owner's OK.</summary>
        [Test]
        public void TS08_TheTrailWeeksArePinned()
        {
            var w = new SimWorld(Pacing.Default, SeasonRunner.GoldenDesign(1, false), SnowFieldTests.Site, 2026, weather: SimWeatherTests.Golden());
            SnowFieldTests.SendInputs(w, Small);
            SnowFieldTests.RunTo(w, 12, 1, Pacing.Default.IdleTickFactor);
            w.JoinSnow();
            var mm = new ushort[W * D];
            for (int c = 0; c < mm.Length; c++) mm[c] = 1500;
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetSnowpack, 0, new SimSnowpack(W, D, 0, 0, W, D, mm)));
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, Layout(Run(11, 150_000, neverGroom: false), Run(12, -150_000, neverGroom: false, width: 20_000))));
            ulong fold = 14695981039346656037UL;
            void Mix(ulong v) { for (int k = 0; k < 8; k++) { fold ^= (v >> (8 * k)) & 0xFF; fold *= 1099511628211UL; } }
            for (int day = 0; day < 14; day++)
            {
                RunDays(w, 1);
                Mix(w.Hash());
                var fine = w.FineSnow;
                for (int f = 0; f < fine.Cells; f++)
                    Mix((ulong)(uint)fine.Swe[f] | (ulong)fine.Density[f] << 32 | (ulong)fine.Type[f] << 48 | (ulong)fine.Flags[f] << 56);
                Mix((ulong)w.TrailRemovedTotal);
            }
            int cells = 0;
            for (int f = 0; f < w.FineSnow.Cells; f++) if (w.FineSnow.Layout.Owner[f] == 0) cells++;
            Say($"[weeks] trail weeks fold 0x{fold:X16}; the main run holds {TrailWater(w, 0) / 1e3 / Math.Max(1, cells):F0} mm of water a fine cell after two weeks");
            Assert.That(fold, Is.EqualTo(TrailWeeksFold), "a behaviour change to the trail snow needs an approved re-pin");
        }

        public const ulong TrailWeeksFold = 0xFA3DBA01373A56F2UL;   // re-pinned at Pacing v25 (Option 1a unified 1:1 clock + GU-07 v3 / GU-08 v3 + BandSnowSensePermille); before: 0xF54169FFA7432DB9UL (Pacing v20; task 4.37) (Pacing v20 gains SN-23 v9's GroomPushedReachMm and GroomPushedBlend and the push's four rows; owner 2026-12-07; only the table's hash moves it); before: re-pinned at 4.16 commit 3 (Pacing v19 gains SM-02 v4's four rows; no snowmaking network here, so only the table's hash moves it: without them it folds to the old value; owner OK pending at the demo 138 review, 2026-12-04), over 0x60A6F38D6898D167; re-pinned at 4.16 commit 2 (Pacing v19: GunSnowDensityKg 400, GunWindLimitMph 25, SN-23 v5 push GroomReachMm 60960 and GroomBlend 1000; no snowmaking network here, so only the table's hash moves it: with the v18 table it folds to the old value; owner OK pending at the demo 138 review, 2026-12-01), over 0x4E19A3972C67AA62; re-pinned at 4.08 B2a (Pacing v18, 2026-11-26: SN-17 v4 moguls by the pitch along the trail from 20 % (a quarter at 30 %), the per-type hardness table, a quarter on the corduroy, filled by the new snow's depth; SN-14 v4 hard pack skied IcePasses 800 more to icy, icy stays icy; MogulsPerKPasses 6500 by the owner's option A and MogulTrackMm 4000, the trail width's share; owner OK with plans v8 and v9 2026-11-26), over 0x7A453C659807B2C7; re-pinned at 4.08 PR A (SN-14 v4: fresh snow grooms to packed powder until the third night, moguls wait for the groomed finish to go; Pacing v17; owner OK 2026-11-23, on top of 4.29 PR A), over 0x62197B8D9218ADBE; re-pinned at 4.29 PR A (Pacing v16 and the trails' grass in the hash, SN-35; new natural trails in December, so no trail's cover depth moved; owner OK 2026-11-23), over 0xD00925FABA993975; re-pinned at 4.25 PR B round 4 (GO-03 v2 equal 8 h shifts, GO-04 v2 winch share, late runs on the soonest lane; owner OK 2026-11-21), over 0x87B11B92A5CD715D; re-pinned at 4.25 PR B round 2 (was 0x1474E971F2922E36: GO-16 v2 full-length passes, carry-over and passes on the way, GroomPassMm; owner OK 2026-11-21); at 4.25 PR B (was 0xA17651701A2CAF90: GO-15 drives and GO-16 partial grooming from the nearer end, the report at the opening, Pacing v15; owner OK 2026-11-21); at 4.25 (was 0x58F8E603EB371FE1: two dev groomers work the shifts, Pacing v14; owner OK 2026-11-20)

        /// <summary>Demo 113's chart data (not a check): a groomed run and its loose twin through an October thaw, hour by
        /// hour, and the run's depth across its lanes along its length before and after a night's grooming.</summary>
        [Test, Explicit, Category("SnowReport")]
        public void TS90_WriteTheReportData()
        {
            string root = System.IO.Path.GetFullPath(System.IO.Path.Combine(TestData.Folder("formats"), "..", "..", "test-results", "snow-b2a"));
            System.IO.Directory.CreateDirectory(root);
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var groomed = World(1500, Layout(Run(11, 150_000, neverGroom: false)));
            var loose = World(1500, Layout(Run(11, 150_000, neverGroom: true)));
            int cells = 0;
            for (int f = 0; f < groomed.FineSnow.Cells; f++) if (groomed.FineSnow.Layout.Owner[f] == 0) cells++;
            var sb = new System.Text.StringBuilder("hour,groomed_mm,loose_mm,groomed_depth_mm,loose_depth_mm\n");
            double Depth(SimWorld w) { long d = 0; var fn = w.FineSnow; for (int f = 0; f < fn.Cells; f++) if (fn.Layout.Owner[f] == 0) d += fn.DepthUm(f); return d / 1e3 / cells; }
            for (int h = 0; h <= 6 * 24; h++)
            {
                if (h > 0) { long end = groomed.FaceMs + SimWorld.HourMs; while (groomed.FaceMs < end) groomed.Step(Pacing.Default.IdleTickFactor); end = loose.FaceMs + SimWorld.HourMs; while (loose.FaceMs < end) loose.Step(Pacing.Default.IdleTickFactor); }
                groomed.JoinSnow(); loose.JoinSnow();
                sb.Append(h).Append(',').Append((TrailWater(groomed, 0) / 1e3 / cells).ToString("F2", inv)).Append(',')
                  .Append((TrailWater(loose, 0) / 1e3 / cells).ToString("F2", inv)).Append(',')
                  .Append(Depth(groomed).ToString("F1", inv)).Append(',').Append(Depth(loose).ToString("F1", inv)).Append('\n');
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(root, "thaw.csv"), sb.ToString());
            // Across the lanes: an ungroomed run after two days of melt, then the night's grooming.
            var w = World(1500, Layout(Run(11, 150_000, neverGroom: true)));
            RunDays(w, 2);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, Layout(Run(11, 150_000, neverGroom: false))));   // keeps the cells
            var fine = w.FineSnow; var L = fine.Layout;
            var before = new long[fine.Cells];
            var sweBefore = (int[])fine.Swe.Clone();
            for (int f = 0; f < fine.Cells; f++) before[f] = fine.DepthUm(f);
            long day = w.FaceMs / SimWorld.DayMs + 1;
            for (int h = 0; h < 24; h++) w.HourStepTrails(day * 24 + h);
            var lanes = new System.Text.StringBuilder("x_mm,y_mm,lane,along_mm,before_mm,after_mm,swe_before_um,swe_after_um\n");
            for (int f = 0; f < fine.Cells; f++)
            {
                if (L.Owner[f] != 0) continue;
                L.CentreMm(f, out long x, out long y);
                lanes.Append(x).Append(',').Append(y).Append(',').Append(L.Lane[f]).Append(',').Append(L.AlongMm[f]).Append(',')
                     .Append((before[f] / 1e3).ToString("F0", inv)).Append(',').Append((fine.DepthUm(f) / 1e3).ToString("F0", inv)).Append(',')
                     .Append(sweBefore[f]).Append(',').Append(fine.Swe[f]).Append('\n');
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(root, "groom.csv"), lanes.ToString());
            Say($"[report] wrote {root}");
        }

        [Test]
        public void TS06_WearLandsOnItsLanePacksHardensAndTakesWater()
        {
            var w = World(600, Layout(Run(11, 150_000, neverGroom: true)));
            w.JoinSnow();
            var fine = w.FineSnow;
            var L = fine.Layout;
            int lanes = Pacing.Default.WearBands;
            var passes = new int[lanes];
            passes[3] = Pacing.Default.PackedPasses;
            var swe0 = (int[])fine.Swe.Clone();
            w.ApplyWear(passes, 1);
            int onLane = 0, off = 0, pp = 0;
            long worn = 0;
            for (int f = 0; f < fine.Cells; f++)
            {
                if (L.Owner[f] != 0) continue;
                if (L.Lane[f] == 3)
                {
                    onLane++;
                    worn += swe0[f] - fine.Swe[f];
                    if (fine.Passes[f] == passes[3] && (fine.Flags[f] & FineSnow.Packed) != 0) pp += fine.Type[f] == (byte)SnowType.PP ? 1 : 0;
                }
                else if (fine.Swe[f] != swe0[f] || fine.Passes[f] != 0) off++;
            }
            Say($"[wear] {onLane} lane-3 cells, {pp} packed powder, {worn / Math.Max(1, onLane)} µm worn a cell; {off} other cells touched");
            Assert.That(onLane, Is.GreaterThan(0));
            Assert.That(off, Is.Zero, "lane 3's passes land on lane 3");
            Assert.That(worn, Is.GreaterThan((long)onLane * passes[3] * Pacing.Default.WearPerPassUm / 2), "each pass wears its water");
            Assert.That(pp, Is.EqualTo(onLane), $"{Pacing.Default.PackedPasses} passes make packed powder");
            passes[3] = Pacing.Default.HardPasses;
            w.ApplyWear(passes, 1);
            int hp = 0;
            for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0 && L.Lane[f] == 3 && fine.Type[f] == (byte)SnowType.HP) hp++;
            Assert.That(hp, Is.EqualTo(onLane), "heavy traffic hardens it");
        }

        // ================= 4.07 B2: what the trail card reads (snapshot only, never hashed) =================

        static SimSnapshot Snap(SimWorld w)
        {
            var s = new SimSnapshot(Pacing.Default);
            w.Write(s);
            return s;
        }

        [Test]
        public void B2_01_TheSnapshotTellsNoSnowFromClosedByYou()
        {
            var w = NetWorld(600);
            w.BoardTrailsNow();
            var s = Snap(w);
            int k = 0;
            Say($"[card] covered: snow byte {s.TrailSnow[k]:X2}, main {s.TrailMainTypeAt(k)}");
            Assert.That(s.TrailSnow[k] & SimSnapshot.TrailSnowOpen, Is.Not.Zero, "its snow has it open");
            Assert.That(s.TrailMainTypeAt(k), Is.Not.EqualTo(SnowType.None), "a covered trail has a main surface");
            long stamp = s.TrailSnowStamp;
            w.Write(s);
            Assert.That(s.TrailSnowStamp, Is.EqualTo(stamp), "nothing moved: no copy");
            Switch(w, 0, TrailSwitch.Closed);
            w.Write(s);
            Assert.That(w.TrailReady(0), Is.False, "closed by the player");
            Assert.That(s.TrailSnow[k] & SimSnapshot.TrailSnowOpen, Is.Not.Zero, "while its snow would have it open: closed by you, not by snow");
            Switch(w, 0, TrailSwitch.Auto);
            Strip(w, (along, lat) => true);
            w.BoardTrailsNow();
            w.Write(s);
            Assert.That(s.TrailSnowStamp, Is.Not.EqualTo(stamp), "an hour's board moves the stamp");
            Assert.That(s.TrailLabelAt(k), Is.EqualTo(TrailSnowLabel.Bare));
            Assert.That(s.TrailSnow[k] & SimSnapshot.TrailSnowOpen, Is.Zero, "no snow: closed by its snow");
            Assert.That(s.TrailMainTypeAt(k), Is.EqualTo(SnowType.None), "nothing covered, no surface");
        }

        [Test]
        public void B2_02_TheSurfaceLineSaysMogulsAndIce()
        {
            var w = NetWorld(600);
            var fine = w.FineSnow;
            var L = fine.Layout;
            int n = 0;
            for (int f = 0; f < fine.Cells; f++)
            {
                if (L.Owner[f] != 0) continue;
                fine.Type[f] = (byte)SnowType.PP;
                fine.Moguls[f] = (byte)(n % 3 == 0 ? 200 : 0);   // a third of it bumped up
                if (n % 8 == 0) fine.Type[f] = (byte)SnowType.IS;   // an eighth of it ice
                n++;
            }
            w.BoardTrailsNow();
            var s = Snap(w);
            Say($"[card] packed, a third moguls, an eighth ice: main {s.TrailMainTypeAt(0)}, moguls {s.TrailMogulsAt(0)}, ice {s.TrailIceAt(0)}");
            Assert.That(s.TrailMainTypeAt(0), Is.EqualTo(SnowType.PP));
            Assert.That(s.TrailMogulsAt(0), Is.True, "a quarter or more of it bumped up");
            Assert.That(s.TrailIceAt(0), Is.True, "a tenth or more of it ice");
            for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0) { fine.Type[f] = (byte)SnowType.IS; fine.Moguls[f] = 0; }
            w.BoardTrailsNow();
            s = Snap(w);
            Assert.That(s.TrailMainTypeAt(0), Is.EqualTo(SnowType.IS));
            Assert.That(s.TrailIceAt(0), Is.False, "ice as the main surface isn't also 'some ice'");
            Assert.That(s.TrailMogulsAt(0), Is.False);
        }

        [Test]
        public void B2_03_AReopenedSaveShowsItsSurfaceBeforeItsFirstHour()
        {
            var w = TrailSaveWorld();
            var saved = Snap(w);
            var back = Reopen(w.SaveState());
            back.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, GroomedLayout(back)));
            var s = Snap(back);
            Say($"[card] saved {saved.TrailSnow[0]:X2}, reopened {s.TrailSnow[0]:X2}");
            for (int k = 0; k < saved.TrailCount; k++)
                Assert.That(s.TrailSnow[k], Is.EqualTo(saved.TrailSnow[k]), "the card reads the same as when it was saved");
        }

        [Test]
        public void B2_04_TheCardsByteAllocatesNothingOnceWarm()
        {
            var w = NetWorld(600);
            var s = new SimSnapshot(Pacing.Default);
            for (int i = 0; i < WarmCalls; i++) { w.BoardTrailsNow(); w.Write(s); }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10; i++) { w.BoardTrailsNow(); w.Write(s); }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Say($"[card] ten boards and snapshots: {bytes} bytes");
            Assert.That(bytes, Is.Zero);
        }
    }
}
