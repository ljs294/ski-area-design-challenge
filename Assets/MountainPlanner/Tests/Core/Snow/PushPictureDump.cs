using System;
using System.Globalization;
using System.IO;
using System.Text;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snow;
using MountainPlanner.Simulation;
using NUnit.Framework;

namespace MountainPlanner.Tests
{
    /// <summary>
    /// Task 4.37, gate 2: the push's result as numbers for the review pictures (tools/reports draws them). A run that is
    /// 60 m wide in its upper half and 24 m in its lower, 2.4 in of snow on it, and a whale: pushed whole, each cell's depth
    /// before and after goes to <c>test-results/p4-37/push/&lt;label&gt;-&lt;case&gt;.csv</c> (PUSH_LABEL names the build).
    /// Run by name only.
    /// </summary>
    public sealed class PushPictureDump
    {
        internal static TrailSnowInput TaperedRun(ulong id)
        {
            const int x = 150_000;
            var upper = new Stroke(60_000, false, new[] { new PointMm(x, 380_000), new PointMm(x, 0) });
            var lower = new Stroke(24_000, false, new[] { new PointMm(x, 0), new PointMm(x, -380_000) });
            int row0 = int.MaxValue, rowEnd = int.MinValue;
            TrailMask.Builder.RowsOf(upper, ref row0, ref rowEnd);
            TrailMask.Builder.RowsOf(lower, ref row0, ref rowEnd);
            var b = new TrailMask.Builder(row0, rowEnd);
            b.Stamp(upper);
            b.Stamp(lower);
            return new TrailSnowInput
            {
                Mask = b.ToMask(), LineXMm = new[] { x, x }, LineYMm = new[] { 380_000, -380_000 }, WidthMm = 60_000,
                SegmentStartMm = new[] { 0 }, SegmentEdge = new[] { 0 }, NeverGroom = false, Id = id,
            };
        }

        static void Dump(string name, PushLevel level, int from, int to, int metres, int every = 0, int piles = 1, int seedMm = 60)
        {
            var w = TrailSnowWorldTests.World(seedMm, TrailSnowWorldTests.Layout(TaperedRun(11)));
            w.JoinSnow();
            for (int k = 0; k < piles; k++) TrailSnowWorldTests.Whale(w, from + k * every, to + k * every, metres);
            var fine = w.FineSnow; var L = fine.Layout;
            var before = new long[fine.Cells];
            for (int f = 0; f < fine.Cells; f++) before[f] = fine.DepthUm(f);
            // The snow standing over the push depth, as it lies (mL): the piles' own volume, the least a push works.
            long lay = w.PushFloorUmOf(0) * SimWorld.PushDepthPermille / 1000, pile = 0;
            for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0 && before[f] > lay) pile += (before[f] - lay) * L.FineMetres * L.FineMetres;
            int reach = w.PushReachMm(level);
            // As the game does it (SN-23 v9): the job is read once, when Push is chosen (and refused if it would leave no
            // line down the run: SN-22 v6), then worked an hour's snow at a time until it is done.
            bool any = w.PushRun(0, 0, long.MaxValue, false, out long cost, out bool ribbon, out _, out int strip, reach);
            bool taken = any && w.PushLeavesLine;
            int line = w.PushLeavesLinePermille, slices = 0;
            long even = 0L;
            const long hourMl = 841_000_000;   // one 1,100 yd3/h groomer
            do { w.PushRun(0, 0, hourMl, true, out _, out _, out _, out _, reach); slices++; } while (w.PushLeft && slices < 1000);
            string label = level.ToString().ToLowerInvariant();
            string folder = Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", "..", "..", "test-results", "p4-37", "push");
            folder = Environment.GetEnvironmentVariable("PUSH_OUT") ?? Path.GetFullPath(folder);
            Directory.CreateDirectory(folder);
            var sb = new StringBuilder("along_mm,lateral_mm,before_um,after_um\n");
            for (int f = 0; f < fine.Cells; f++)
            {
                if (L.Owner[f] != 0) continue;
                sb.Append(L.AlongMm[f].ToString(CultureInfo.InvariantCulture)).Append(',').Append(L.LateralMm[f].ToString(CultureInfo.InvariantCulture)).Append(',')
                  .Append(before[f].ToString(CultureInfo.InvariantCulture)).Append(',').Append(fine.DepthUm(f).ToString(CultureInfo.InvariantCulture)).Append('\n');
            }
            string path = Path.Combine(folder, $"{label}-{name}.csv");
            File.WriteAllText(path, sb.ToString());
            File.WriteAllText(Path.Combine(folder, $"{label}-{name}.txt"),
                string.Format(CultureInfo.InvariantCulture, "floor_um={0}\ncost_ml={1}\nribbon={2}\nfine_m={3}\nstrip={4}\npile_ml={5}\nreach_mm={6}\neven_ml={7}\ntaken={8}\nline={9}\nslices={10}\n",
                    w.PushFloorUmOf(0), cost, ribbon, L.FineMetres, strip, pile, reach, even, taken, line, slices));
            TestContext.Progress.WriteLine($"[push picture] {path}");
        }

        /// <summary>
        /// Task 4.37, the nightly groom's reach (owner 2026-12-07: a rise a Light push leaves should even out over about two
        /// weeks of daily grooming). A covered run (18 in once packed), a whale or a line of gun piles, a Light push, then a nightly
        /// groom at each candidate reach and blend: the depth along the run (each row's mean) after 0, 1, 3, 7, 14 and 28
        /// nights goes to <c>test-results/p4-37/till/&lt;case&gt;-&lt;reach ft&gt;-&lt;blend&gt;.csv</c>.
        /// </summary>
        static void Till(string name, int reachMm, int blend, int from, int to, int metres, int every = 0, int piles = 1, bool push = true,
                         int bands = 1, int seedMm = 600)
        {
            var w = TrailSnowWorldTests.World(seedMm, TrailSnowWorldTests.Layout(TaperedRun(11)));
            w.JoinSnow();
            for (int k = 0; k < piles; k++) TrailSnowWorldTests.Whale(w, from + k * every, to + k * every, metres);
            var fine = w.FineSnow; var L = fine.Layout;
            int rows = 0;
            for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0) rows = Math.Max(rows, L.AlongMm[f] / 1000 + 1);
            var sb = new StringBuilder("night,row,depth_um,max_um\n");
            void Row(int night)
            {
                var sum = new long[rows]; var n = new int[rows]; var max = new long[rows];
                for (int f = 0; f < fine.Cells; f++)
                    if (L.Owner[f] == 0) { int r = L.AlongMm[f] / 1000; long d = fine.DepthUm(f); sum[r] += d; n[r]++; if (d > max[r]) max[r] = d; }
                for (int r = 0; r < rows; r++)
                    if (n[r] > 0) sb.Append(night).Append(',').Append(r).Append(',').Append((sum[r] / n[r]).ToString(CultureInfo.InvariantCulture))
                                    .Append(',').Append(max[r].ToString(CultureInfo.InvariantCulture)).Append('\n');
            }
            int Piles()
            {
                long depth = 0; int cells = 0, over = 0;
                for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0) { depth += fine.DepthUm(f); cells++; }
                long limit = depth / Math.Max(1, cells) + w.Pacing.WhaleRiseMm * 1000L;
                for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0 && fine.DepthUm(f) > limit) over++;
                return over;
            }
            Row(-1);   // as the guns left it
            int light = w.PushReachMm(PushLevel.Light);
            if (push)
            {
                w.PushRun(0, 0, long.MaxValue, true, out _, out _, out _, out _, light);
            }
            Row(0);
            int pilesAfterPush = Piles(), clearNight = pilesAfterPush == 0 ? 0 : -1, deepAfterPush = 0;
            for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0 && fine.DepthUm(f) > w.Pacing.GroomMaxDepthMm * 1000L) deepAfterPush++;
            var nightly = new GroomStrength(reachMm, blend, w.Pacing.GroomPack, false);
            for (int night = 1; night <= 28; night++)
            {
                // The game's own night is full-length passes side by side (GO-16 v2): each band of the width evened by itself.
                if (bands <= 1) w.GroomTrail(0, nightly);
                else for (int b = 0; b < bands; b++) w.GroomTrail(0, nightly, -1, -1, b * (1_000_000 / bands), b == bands - 1 ? int.MaxValue : (b + 1) * (1_000_000 / bands));
                if (night == 1 || night == 3 || night == 7 || night == 14 || night == 28) Row(night);
                if (clearNight < 0 && Piles() == 0) clearNight = night;
            }
            string folder = Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", "..", "..", "test-results", "p4-37", "till");
            folder = Environment.GetEnvironmentVariable("PUSH_OUT") ?? Path.GetFullPath(folder);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, $"{name}-{reachMm * 10 / 3048}-{blend}.csv"), sb.ToString());
            // The night the planner stops counting a pile on the trail (-1: it still does after 28), and what the push left.
            File.WriteAllText(Path.Combine(folder, $"{name}-{reachMm * 10 / 3048}-{blend}.txt"),
                string.Format(CultureInfo.InvariantCulture, "pile_cells_after_push={0} clear_night={1} cells_over_groom_limit={2} pile_cells_after_28={3}",
                    pilesAfterPush, clearNight, deepAfterPush, Piles()));
        }

        [Test, Explicit("Writes the nightly groom's numbers (task 4.37): run it by name"), Category("Report")]
        public void NightlyGroomNumbers()
        {
            foreach (var (reach, blend) in new[] { (4572, 300), (30480, 300), (60960, 300), (91440, 300), (121920, 300), (60960, 500), (60960, 1000),
                                                   (91440, 150), (121920, 150), (182880, 100), (182880, 150), (182880, 200), (243840, 100),
                                                   (182880, 300), (243840, 150), (304800, 100), (304800, 150) })
            {
                Till("whale", reach, blend, 300_000, 330_000, 4);
                Till("guns", reach, blend, 100_000, 106_000, 3, 30_000, 8);
                // The same piles with no push at all (6.5 ft, so a nightly groom may work them: its limit is 10 ft deep).
                Till("raw", reach, blend, 100_000, 106_000, 2, 30_000, 8, push: false);
                Till("rawone", reach, blend, 300_000, 306_000, 2, push: false);
            }
            // Checks at the candidates worth a closer look: the night as the game works it (eight passes side by side), a
            // whale twice as tall (what a Light push leaves of it may stand over the nightly groom's 10 ft limit), and the
            // same whale on a thin run (2.4 in: a nightly groom works no snow under 12 in).
            foreach (var (reach, blend) in new[] { (4572, 300), (91440, 300), (182880, 150), (182880, 200) })
            {
                Till("whalebands", reach, blend, 300_000, 330_000, 4, bands: 8);
                Till("gunsbands", reach, blend, 100_000, 106_000, 3, 30_000, 8, bands: 8);
                Till("bigwhale", reach, blend, 300_000, 330_000, 8);
                Till("thin", reach, blend, 300_000, 330_000, 4, seedMm: 60);
            }
        }

        /// <summary>
        /// Task 4.37, review round 1 (the note on <see cref="Till"/>: its 28 "nights" are 28 passes at one instant, with no
        /// weather, settling, guests or planner). The same question in the game's own nights: the one-double resort from
        /// 1 December on the golden weather, its run tapered as above on <paramref name="seedMm"/> of snow, two groomers and
        /// the run on Every night; a whale, a Light push at noon, then the days go by. Each morning at 9 (the night shift
        /// ended at 8:30) each row's mean and deepest cell go to
        /// <c>test-results/p4-37/nights/&lt;case&gt;-&lt;reach ft&gt;-&lt;blend&gt;.csv</c> (every morning), and
        /// a line a morning to the .txt: the planner's pile cells, the label, open or closed, the grooms since the last.
        /// </summary>
        static void Nights(string name, int reachMm, int blend, int from, int to, int metres, int every = 0, int piles = 1, bool push = true,
                           int seedMm = 600, int days = 28, bool guests = true, int month = 12, int day = 1)
        {
            const int W = TrailSnowWorldTests.W, D = TrailSnowWorldTests.D;
            // NIGHTS_PUSHED: the pair is the groom's reach and blend on pushed snow (SN-23 v9), the local groom the default's.
            bool pushedSet = Environment.GetEnvironmentVariable("NIGHTS_PUSHED") != null;
            if (Environment.GetEnvironmentVariable("NIGHTS_DAYS") is string nd) days = int.Parse(nd, CultureInfo.InvariantCulture);
            var pacing = Pacing.Parse("GroomWinchMaxGrade = 1000\n" + (pushedSet ? "GroomPushedReachMm = " : "GroomLightReachMm = ") + reachMm.ToString(CultureInfo.InvariantCulture)
                                      + "\n" + (pushedSet ? "GroomPushedBlend = " : "GroomLightBlend = ") + blend.ToString(CultureInfo.InvariantCulture));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var w = new SimWorld(pacing, GuestFixture.OneDouble(), SnowFieldTests.Site, 2026, weather: SimWeatherTests.Golden());
            SnowFieldTests.SendInputs(w, TrailSnowWorldTests.Small);
            SnowFieldTests.RunTo(w, month, day, pacing.IdleTickFactor);
            w.JoinSnow();
            var mm = new ushort[W * D];
            for (int c = 0; c < mm.Length; c++) mm[c] = (ushort)seedMm;
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetSnowpack, 0, new SimSnowpack(W, D, 0, 0, W, D, mm)));
            var net = w.Design.Network;
            int edge = -1;
            for (int e = 0; e < net.EdgeTrail.Length && edge < 0; e++) if (net.EdgeTrail[e] == 0) edge = e;
            var run = TaperedRun(net.TrailIds[0]);
            run.SegmentEdge = new[] { Math.Max(0, edge) };
            var layout = TrailSnowLayout.Build(W, D, TrailSnowWorldTests.Origin, TrailSnowWorldTests.Origin, new[] { run }, Pacing.Default.FineCellCap, net.ShapeHash);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, layout));
            TrailSnowWorldTests.Groomers(w, layout, 2, GroomerModel.S800W, GroomSetting.EveryNight);
            if (guests && !w.Open) w.ApplyNow(SimCommand.Of(SimCommandKind.SetMountainOpen, 1));
            w.JoinSnow();
            long seq = w.Events.Count;
            void To(int hour)
            {
                do { long h0 = w.HourIndex; while (w.HourIndex == h0) w.Step(1); } while (w.HourIndex % 24 != hour);
                w.JoinSnow();
            }
            To(12);
            var fine = w.FineSnow; var L = fine.Layout;
            for (int k = 0; k < piles; k++) TrailSnowWorldTests.Whale(w, from + k * every, to + k * every, metres);
            int rows = 0;
            for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0) rows = Math.Max(rows, L.AlongMm[f] / 1000 + 1);
            var sb = new StringBuilder("night,row,depth_um,max_um\n");
            var log = new StringBuilder("morning,pile_cells,label,open,grooms,mean_um,deepest_um,over_groom_limit,face_day\n");
            void Row(int night)
            {
                var sum = new long[rows]; var n = new int[rows]; var max = new long[rows];
                for (int f = 0; f < fine.Cells; f++)
                    if (L.Owner[f] == 0) { int r = L.AlongMm[f] / 1000; long d = fine.DepthUm(f); sum[r] += d; n[r]++; if (d > max[r]) max[r] = d; }
                for (int r = 0; r < rows; r++)
                    if (n[r] > 0) sb.Append(night).Append(',').Append(r).Append(',').Append((sum[r] / n[r]).ToString(CultureInfo.InvariantCulture))
                                    .Append(',').Append(max[r].ToString(CultureInfo.InvariantCulture)).Append('\n');
            }
            int clearMorning = -1;
            void Line(int morning)
            {
                long depth = 0, deepest = 0; int cells = 0, over = 0, deep = 0, grooms = 0;
                for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0) { long d = fine.DepthUm(f); depth += d; cells++; if (d > deepest) deepest = d; }
                long mean = depth / Math.Max(1, cells), limit = mean + w.Pacing.WhaleRiseMm * 1000L;
                for (int f = 0; f < fine.Cells; f++)
                    if (L.Owner[f] == 0) { long d = fine.DepthUm(f); if (d > limit) over++; if (d > w.Pacing.GroomMaxDepthMm * 1000L) deep++; }
                for (long q = seq; q < w.Events.Count; q++) if (w.Events.TryGet(q, out var e) && e.Type == SimEventType.TrailGroomed) grooms++;
                seq = w.Events.Count;
                if (clearMorning < 0 && over == 0) clearMorning = morning;
                if (Environment.GetEnvironmentVariable("NIGHTS_NORATE") == null) w.RateTrailsNow();   // (review: the rating inside the measured run)
                log.Append(morning).Append(',').Append(over).Append(',').Append(w.TrailLabelOf(0)).Append(',').Append(w.TrailReady(0) ? 1 : 0).Append(',')
                   .Append(grooms).Append(',').Append(mean.ToString(CultureInfo.InvariantCulture)).Append(',').Append(deepest.ToString(CultureInfo.InvariantCulture))
                   .Append(',').Append(deep).Append(',').Append((w.FaceMs / SimWorld.DayMs).ToString(CultureInfo.InvariantCulture)).Append('\n');
            }
            Row(-1);   // as the guns left it
            if (push)
            {
                int light = w.PushReachMm(PushLevel.Light);
                w.PushRun(0, 0, long.MaxValue, true, out _, out _, out _, out _, light);
            }
            Row(0);
            Line(0);
            for (int morning = 1; morning <= days; morning++)
            {
                To(9);
                Row(morning);
                Line(morning);
            }
            string folder = Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", "..", "..", "test-results", "p4-37", "nights");
            folder = Environment.GetEnvironmentVariable("PUSH_OUT") ?? Path.GetFullPath(folder);
            Directory.CreateDirectory(folder);
            string stem = Path.Combine(folder, $"{name}-{reachMm * 10 / 3048}-{blend}");
            File.WriteAllText(stem + ".csv", sb.ToString());
            File.WriteAllText(stem + ".txt", log.ToString() + "clear_morning=" + clearMorning.ToString(CultureInfo.InvariantCulture) + "\n");
            TestContext.Progress.WriteLine($"[nights] {name} {reachMm * 10 / 3048} ft {blend / 10} %: pile gone by morning {clearMorning}; {clock.Elapsed.TotalSeconds:F0} s");
        }

        [Test, Explicit("Writes the nightly groom's numbers in the game's own nights (task 4.37): run it by name"), Category("Report")]
        public void NightlyGroomNights()
        {
            string only = Environment.GetEnvironmentVariable("NIGHTS_ONLY");   // "whale", "guns", ... to run one case
            // 14 game nights are 40 days of the game's calendar (a face day is about 2.9 calendar days, TM-07): the last three are
            // the settings that do in five nights (two weeks of the calendar) what the first ones do in fourteen.
            foreach (var (reach, blend) in new[] { (4572, 300), (182880, 150), (182880, 100), (182880, 200), (91440, 300),
                                                   (182880, 300), (182880, 400), (182880, 500), (182880, 600), (182880, 800), (121920, 600) })
            {
                string set = Environment.GetEnvironmentVariable("NIGHTS_SET");   // "182880,150": that setting only
                if (set != null && set != reach.ToString(CultureInfo.InvariantCulture) + "," + blend.ToString(CultureInfo.InvariantCulture)) continue;
                // The same run and weather with no pile: what the weather and the guests alone do to its depth, taken off the others.
                if (only == null || only == "none") Nights("none", reach, blend, 0, 0, 0, piles: 0, push: false);
                if (only == null || only == "whale") Nights("whale", reach, blend, 300_000, 330_000, 4);
                if (only == null || only == "guns") Nights("guns", reach, blend, 100_000, 106_000, 3, 30_000, 8);
                if (only == null || only == "rawone") Nights("rawone", reach, blend, 300_000, 306_000, 2, push: false);
                if (only == "quick") { Nights("quick", reach, blend, 300_000, 330_000, 4, days: 3); break; }
                // The two limits found with Till, in the game's nights: a whale twice as tall, and the whale on a thin run (2.4 in),
                // each with its own no-pile run.
                // Finding M5: does the wider groom move a run's last day? The run with no pile from 1 March on 32 in of snow, 45 days.
                if (only == "spring" && (blend == 150 || reach == 4572 || blend == 400))
                    Nights("spring", reach, blend, 0, 0, 0, piles: 0, push: false, seedMm: 800, days: 45, month: 3, day: 1);
                if (only == "limits" && (blend == 150 || reach == 4572 || blend == 400))
                {
                    Nights("bigwhale", reach, blend, 300_000, 330_000, 8);
                    Nights("thin", reach, blend, 300_000, 330_000, 4, seedMm: 60);
                    Nights("nonethin", reach, blend, 0, 0, 0, piles: 0, push: false, seedMm: 60);
                }
            }
        }

        /// <summary>Task 4.37, findings M12 and G14: what one dry push run costs (the planner reads one a plan for every run with
        /// a pile or in Push; three levels would be three), on the tapered run with eight gun piles, and a night's groom.</summary>
        [Test, Explicit("Times a dry push run (task 4.37 findings): run it by name"), Category("Report")]
        public void PushDryRunCost()
        {
            var w = TrailSnowWorldTests.World(600, TrailSnowWorldTests.Layout(TaperedRun(11)));
            w.JoinSnow();
            for (int k = 0; k < 8; k++) TrailSnowWorldTests.Whale(w, 100_000 + k * 30_000, 106_000 + k * 30_000, 3);
            var L = w.FineSnow.Layout;
            int cells = 0;
            for (int f = 0; f < w.FineSnow.Cells; f++) if (L.Owner[f] == 0) cells++;
            const int N = 300;
            foreach (PushLevel level in new[] { PushLevel.Light, PushLevel.Medium, PushLevel.High })
            {
                int reach = w.PushReachMm(level);
                for (int i = 0; i < 20; i++) w.PushRun(0, 0, long.MaxValue, false, out _, out _, out _, out _, reach);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < N; i++) w.PushRun(0, 0, long.MaxValue, false, out _, out _, out _, out _, reach);
                sw.Stop();
                TestContext.Progress.WriteLine($"[dry push] {level}: {sw.Elapsed.TotalMilliseconds / N:F3} ms a run on {cells} cells");
            }
            foreach (int reach in new[] { 4572, 182880 })
            {
                var nightly = new GroomStrength(reach, 1, w.Pacing.GroomPack, false);   // blend 1: the snow barely moves, the cost is the pass's
                for (int i = 0; i < 20; i++) w.GroomTrail(0, nightly);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < N; i++) w.GroomTrail(0, nightly);
                sw.Stop();
                TestContext.Progress.WriteLine($"[groom] reach {reach * 10 / 3048} ft: {sw.Elapsed.TotalMilliseconds / N:F3} ms a whole-trail pass on {cells} cells");
            }
        }

        /// <summary>
        /// Task 4.37 review round 1, finding P1 (a check, not a fix): the push's rounding-remainder loop. A run at exactly the
        /// push depth everywhere; three rows next to each other hold 5, 4 and 4 over it; the row below them is 12 short. The
        /// dry run is tried on its own thread: whether it comes back within ten seconds is written down.
        /// </summary>
        [Test, Explicit("Checks review finding P1 (task 4.37): run it by name"), Category("Report")]
        public void ReviewP1_TheRemainderLoop()
        {
            var w = TrailSnowWorldTests.World(60, TrailSnowWorldTests.Layout(TrailSnowWorldTests.Run(11, 150_000, neverGroom: false)));
            w.JoinSnow();
            var fine = w.FineSnow; var L = fine.Layout;
            long lay = w.PushFloorUmOf(0) * SimWorld.PushDepthPermille / 1000;
            int layW = (int)(lay * w.Pacing.GroomedDensity / 1000);
            for (int f = 0; f < fine.Cells; f++)
                if (L.Owner[f] == 0) { fine.Swe[f] = layW; fine.Density[f] = (ushort)(w.Pacing.GroomedDensity * FineSnow.DensityOne); }
            int Cell(int row) { for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0 && L.AlongMm[f] / 1000 == row && Math.Abs(L.LateralMm[f]) < 1000) return f; return -1; }
            const int R = 300;
            int low = Cell(R), a = Cell(R + 1), b = Cell(R + 2), c = Cell(R + 3);
            fine.Density[low] = (ushort)(500 * FineSnow.DensityOne);   // denser, so it lies under the floor with nearly the push depth's water
            fine.Swe[low] = layW - 12;
            fine.Swe[a] = layW + 5; fine.Swe[b] = layW + 4; fine.Swe[c] = layW + 4;
            TestContext.Progress.WriteLine($"[P1] push depth {lay} um, its water {layW} um; the short cell lies {fine.DepthUm(low)} um deep (floor {w.PushFloorUmOf(0)})");
            bool back = false; long cost = -1; bool moved = false;
            var thread = new System.Threading.Thread(() => { moved = w.PushRun(0, 0, long.MaxValue, false, out cost, out _, out _); back = true; }) { IsBackground = true };
            var sw = System.Diagnostics.Stopwatch.StartNew();
            thread.Start();
            bool joined = thread.Join(10_000);
            TestContext.Progress.WriteLine(joined && back
                ? $"[P1] the dry run came back in {sw.ElapsedMilliseconds} ms: moved {moved}, cost {cost} mL"
                : $"[P1] the dry run did NOT come back in {sw.ElapsedMilliseconds} ms: the loop spins (finding P1 confirmed)");
        }

        // ================= Task 4.37, review round 1: measures of the reviewers' findings (checks, not fixes) =================

        static double Yd3(long ml) => ml / 1e6 * 1.308;
        static double In(long um) => um / 25400.0;
        static readonly object ReviewLock = new object();

        /// <summary>One measure on its own thread (finding P1: a push run may never come back), its lines printed and kept.</summary>
        static void Measure(string name, Action<Action<string>> body, StringBuilder all, int seconds = 900)
        {
            var lines = new System.Collections.Generic.List<string>();
            void Say(string line) { lock (ReviewLock) lines.Add("[" + name + "] " + line); }
            Exception err = null;
            var thread = new System.Threading.Thread(() => { try { body(Say); } catch (Exception e) { err = e; } }) { IsBackground = true };
            var sw = System.Diagnostics.Stopwatch.StartNew();
            thread.Start();
            bool back = thread.Join(seconds * 1000);
            lock (ReviewLock)
            {
                if (!back) lines.Add("[" + name + "] did NOT come back in " + seconds + " s");
                if (err != null) lines.Add("[" + name + "] threw " + err.GetType().Name + ": " + err.Message + " " + err.StackTrace);
                lines.Add("[" + name + "] took " + sw.Elapsed.TotalSeconds.ToString("F0", CultureInfo.InvariantCulture) + " s");
                foreach (string l in lines) { TestContext.Progress.WriteLine(l); all.Append(l).Append('\n'); }
            }
        }

        /// <summary>The one-double resort's first trail as a run the board can map, on an even seed of settled snow (or
        /// <paramref name="seed"/>, mm a cell), with <paramref name="groomers"/> 800 Ws when asked (then the run is groomed).</summary>
        internal static SimWorld NetRun(int seedMm, bool graded = false, int groomers = 0, GroomSetting setting = GroomSetting.Autopilot, ushort[] seed = null)
        {
            var w = TrailSnowWorldTests.World(seedMm, null, null, GuestFixture.OneDouble());
            if (seed != null)
                w.ApplyNow(SimCommand.Of(SimCommandKind.SetSnowpack, 0,
                    new SimSnowpack(TrailSnowWorldTests.W, TrailSnowWorldTests.D, 0, 0, TrailSnowWorldTests.W, TrailSnowWorldTests.D, seed)));
            var layout = groomers > 0 ? TrailSnowWorldTests.GroomedLayout(w) : TrailSnowWorldTests.NetLayout(w, graded);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, layout));
            if (groomers > 0) TrailSnowWorldTests.Groomers(w, layout, groomers, GroomerModel.S800W, setting);
            w.JoinSnow();
            return w;
        }

        /// <summary>
        /// The game's own winter nights (the nightly groom's tests): the one-double resort on the golden weather, stepped
        /// to 1 December, its run on 600 mm of snow, <paramref name="groomers"/> groomers and the run on Every night, the
        /// mountain open.
        /// </summary>
        internal static SimWorld DecemberRun(int groomers)
        {
            const int W = TrailSnowWorldTests.W, D = TrailSnowWorldTests.D;
            var pacing = Pacing.Parse("GroomWinchMaxGrade = 1000");
            var w = new SimWorld(pacing, GuestFixture.OneDouble(), SnowFieldTests.Site, 2026, weather: SimWeatherTests.Golden());
            SnowFieldTests.SendInputs(w, TrailSnowWorldTests.Small);
            SnowFieldTests.RunTo(w, 12, 1, pacing.IdleTickFactor);
            w.JoinSnow();
            var mm = new ushort[W * D];
            for (int c = 0; c < mm.Length; c++) mm[c] = 600;
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetSnowpack, 0, new SimSnowpack(W, D, 0, 0, W, D, mm)));
            var layout = TrailSnowWorldTests.GroomedLayout(w);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, layout));
            TrailSnowWorldTests.Groomers(w, layout, groomers, GroomerModel.S800W, GroomSetting.EveryNight);
            if (!w.Open) w.ApplyNow(SimCommand.Of(SimCommandKind.SetMountainOpen, 1));
            w.JoinSnow();
            return w;
        }

        /// <summary>A seed that goes evenly from one depth (mm) at the run's along 0 to another at its far end.</summary>
        internal static ushort[] Gradient(int fromMm, int toMm)
        {
            const int W = TrailSnowWorldTests.W, D = TrailSnowWorldTests.D;
            var mm = new ushort[W * D];
            for (int j = 0; j < D; j++)
            {
                long y = TrailSnowWorldTests.Origin + j * 8000L + 4000;
                long along = Math.Max(0, Math.Min(760_000, 380_000 - y));
                int depth = (int)(fromMm + (toMm - fromMm) * along / 760_000);
                for (int i = 0; i < W; i++) mm[j * W + i] = (ushort)depth;
            }
            return mm;
        }

        /// <summary>Task 4.37, found in the game (2026-12-08): a High push of whales on a bare run's upper half laid a line
        /// that read thin. The same job here, with no weather: the centre line's depth on the lower half hour by hour.</summary>
        [Test, Explicit("a probe: run alone by name")]
        public void ThinLineProbe()
        {
            var w = NetRun(0, groomers: 2);
            ToHour(w, 10);
            for (int a = 20_000; a < 380_000; a += 46_000) TrailSnowWorldTests.Whale(w, a, a + 8_000, 3);
            string Line(string when)
            {
                var fine = w.FineSnow; var L = fine.Layout;
                var o = new System.Text.StringBuilder(when + ": centre line (within 2.5 m), per 95 m along: mean in / least in / density:");
                for (int a = 0; a < 760_000; a += 95_000)
                {
                    long sum = 0, least = long.MaxValue, rho = 0; int n = 0;
                    for (int f = 0; f < fine.Cells; f++)
                    {
                        if (L.Owner[f] != 0 || L.AlongMm[f] < a || L.AlongMm[f] >= a + 95_000 || Math.Abs(L.LateralMm[f]) > 2500) continue;
                        long d = fine.DepthUm(f); sum += d; n++; if (d < least) least = d; rho += fine.Density[f] / FineSnow.DensityOne;
                    }
                    o.Append(FormattableString.Invariant($" [{sum / Math.Max(1, n) / 25400.0:F1}/{(n > 0 ? least : 0) / 25400.0:F1}/{rho / Math.Max(1, n)}]"));
                }
                return o.ToString();
            }
            TestContext.Progress.WriteLine(Line("before"));
            OrderPush(w);
            TestContext.Progress.WriteLine($"pushed {w.TrailPushed(0)}");
            int h = 0;
            while (w.TrailPushed(0) && h < 300) { StepHour(w); h++; if (h % 8 == 0) TestContext.Progress.WriteLine(Line($"hour {h}")); }
            TestContext.Progress.WriteLine(Line($"finished after {h} h"));
            for (int k = 1; k <= 24; k++) { StepHour(w); if (k == 1 || k == 12 || k == 24) TestContext.Progress.WriteLine(Line($"finished + {k} h")); }
        }

        internal static void StepHour(SimWorld w) { long h0 = w.HourIndex; while (w.HourIndex == h0) w.Step(1); w.JoinSnow(); }

        internal static void ToHour(SimWorld w, int hour)
        {
            do { long h0 = w.HourIndex; while (w.HourIndex == h0) w.Step(1); } while (w.HourIndex % 24 != hour);
            w.JoinSnow();
        }

        static void OrderPush(SimWorld w) =>
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetGrooming, 1, new SimGroomOrder(w.FineSnow.Layout.TrailId[0], GroomOrder.Push)));

        /// <summary>The run's cells from one along to another: how many, how many under a depth, their mean and least depth (µm).</summary>
        static (int n, int under, long mean, long least) Depths(SimWorld w, int from, int to, long barUm)
        {
            var fine = w.FineSnow; var L = fine.Layout;
            int n = 0, under = 0; long sum = 0, least = long.MaxValue;
            for (int f = 0; f < fine.Cells; f++)
            {
                if (L.Owner[f] != 0 || L.AlongMm[f] < from || L.AlongMm[f] >= to) continue;
                long d = fine.DepthUm(f);
                n++; sum += d;
                if (d < barUm) under++;
                if (d < least) least = d;
            }
            return (n, under, n > 0 ? sum / n : 0, n > 0 ? least : 0);
        }

        static long DensityOf(SimWorld w, int from, int to)
        {
            var fine = w.FineSnow; var L = fine.Layout; long sum = 0; int n = 0;
            for (int f = 0; f < fine.Cells; f++)
                if (L.Owner[f] == 0 && L.AlongMm[f] >= from && L.AlongMm[f] < to && fine.Swe[f] > 0) { sum += fine.Density[f] / FineSnow.DensityOne; n++; }
            return n > 0 ? sum / n : 0;
        }

        static long[] RowMeans(SimWorld w)
        {
            var fine = w.FineSnow; var L = fine.Layout; int rows = 0;
            for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0) rows = Math.Max(rows, L.AlongMm[f] / 1000 + 1);
            var sum = new long[rows]; var n = new int[rows];
            for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0) { int r = L.AlongMm[f] / 1000; sum[r] += fine.DepthUm(f); n[r]++; }
            for (int r = 0; r < rows; r++) sum[r] = n[r] > 0 ? sum[r] / n[r] : 0;
            return sum;
        }

        static long Range(long[] a)
        {
            long lo = long.MaxValue, hi = long.MinValue;
            foreach (long v in a) { if (v < lo) lo = v; if (v > hi) hi = v; }
            return a.Length > 0 ? hi - lo : 0;
        }

        /// <summary>The planner's pile test on the run's own cells: those over its mean depth by more than the whale rise.</summary>
        static int PileCells(SimWorld w, out long peak)
        {
            var fine = w.FineSnow; var L = fine.Layout; long sum = 0; int n = 0, over = 0; peak = 0;
            for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0) { long d = fine.DepthUm(f); sum += d; n++; if (d > peak) peak = d; }
            long bar = sum / Math.Max(1, n) + w.Pacing.WhaleRiseMm * 1000L;
            for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0 && fine.DepthUm(f) > bar) over++;
            return over;
        }

        static void Levels(SimWorld w, Action<string> say, string what)
        {
            foreach (PushLevel level in new[] { PushLevel.Light, PushLevel.Medium, PushLevel.High })
            {
                int reach = w.PushReachMm(level);
                bool moves = w.PushRun(0, 0, long.MaxValue, false, out long cost, out _, out _, out int strip, reach);
                long even = 0L;
                say($"  {what}, {level}: laying {Yd3(cost):N0} yd3-haul + last pass {Yd3(even):N0} yd3-haul = {(Yd3(cost) + Yd3(even)) / 1100.0:F1} h of an 800 W's pushing (moves {moves}, strip {strip})");
            }
        }

        /// <summary>D4 and P6: natural snow at or over the floor on the upper 60 % of the run (17 % over it, at the seed's
        /// density), the lower 40 % bare, a whale on the natural part. High lays the lower part; then its last pass.</summary>
        static void MeasureDrain(Action<string> say, bool graded, int whaleRows)
        {
            var w = NetRun(356, graded);
            var fine = w.FineSnow; var L = fine.Layout;
            const int cut = 456_000;
            long floor = w.PushFloorUmOf(0), lay = floor * SimWorld.PushDepthPermille / 1000, till = w.Pacing.GroomMinDepthMm * 1000L;
            long natural = floor * 1170 / 1000;
            for (int f = 0; f < fine.Cells; f++)
                if (L.Owner[f] == 0 && L.AlongMm[f] < cut) fine.Swe[f] = (int)(natural * fine.Density[f] / (1000L * FineSnow.DensityOne));
            TrailSnowWorldTests.Strip(w, (along, lateral) => along >= cut);
            TrailSnowWorldTests.Whale(w, 300_000, 300_000 + whaleRows * 1000, 5);
            long water = 0;
            for (int f = 0; f < fine.Cells; f++) water += fine.Swe[f];
            var up0 = Depths(w, 0, 300_000, floor);
            say($"{(graded ? "graded" : "ungraded")} run, a whale {whaleRows} m long and 5 m deep: floor {In(floor):F1} in, push depth {In(lay):F1} in; natural part {In(up0.mean):F1} in at {DensityOf(w, 0, 300_000)} kg/m3, lower 40 % bare");
            bool dry = w.PushRun(0, 0, long.MaxValue, false, out long cost, out _, out _, out int strip);
            long even = 0L;
            say($"  dry run: moves {dry}, strip {strip} permille, laying {Yd3(cost):N0} yd3-haul, last pass {Yd3(even):N0} yd3-haul");
            w.PushRun(0, 0, long.MaxValue, true, out _, out _, out _, out _);
            var wasLaid = new bool[fine.Cells];
            int laidN = 0, lowN = 0;
            for (int f = 0; f < fine.Cells; f++)
            {
                if (L.Owner[f] != 0 || L.AlongMm[f] < cut) continue;
                lowN++;
                if (fine.DepthUm(f) >= floor) { wasLaid[f] = true; laidN++; }
            }
            say($"  after the laying: {laidN} of the lower part's {lowN} cells stand at the floor or over");
            int underFloor = 0, underTill = 0; long laidSum = 0, laidLeast = long.MaxValue;
            for (int f = 0; f < fine.Cells; f++)
            {
                if (!wasLaid[f]) continue;
                long d = fine.DepthUm(f);
                laidSum += d;
                if (d < floor) underFloor++;
                if (d < till) underTill++;
                if (d < laidLeast) laidLeast = d;
            }
            var up2 = Depths(w, 0, cut, floor); var upT = Depths(w, 0, cut, till);
            say($"  after the last pass: the {laidN} laid cells stand {In(laidSum / Math.Max(1, laidN)):F2} in on average (least {In(laidN > 0 ? laidLeast : 0):F2} in); {underFloor} of them under the floor, {underTill} under the groomer's 12 in; " +
                $"natural part {In(up2.mean):F2} in, {up2.under} of {up2.n} cells under the floor, {upT.under} under 12 in");
            long water2 = 0;
            for (int f = 0; f < fine.Cells; f++) water2 += fine.Swe[f];
            w.RateTrailsNow();
            say($"  label {w.TrailLabelOf(0)}, cover {w.TrailCoverPermilleOf(0)} permille; water {(water2 == water ? "unchanged" : "CHANGED by " + (water2 - water))}");
            bool again = w.PushRun(0, 0, long.MaxValue, false, out long cost2, out _, out _, out int strip2);
            say($"  a second push now: moves {again}, laying {Yd3(cost2):N0} yd3-haul, strip {strip2}, last pass {Yd3(0L):N0} yd3-haul");
        }

        /// <summary>P3 (a), D5, P2: a covered, open run with one whale: what High is told to cost, each level's two parts, the
        /// same with the snow beside the run taken away, and the push hour by hour.</summary>
        static void MeasureCovered(Action<string> say)
        {
            var w = NetRun(600, groomers: 1);
            var snap = new SimSnapshot(w.Pacing);
            ToHour(w, 12);
            TrailSnowWorldTests.Whale(w, 300_000, 330_000, 4);
            ToHour(w, 13);
            w.Write(snap);
            int told = snap.Grooming.PushMinutes(0);
            var d0 = Depths(w, 0, 760_000, 0);
            say($"a covered run ({In(d0.mean):F0} in on average at {DensityOf(w, 0, 250_000)} kg/m3), one whale 30 m long and 4 m deep, one 800 W: told {told / 60.0:F1} h before choosing, strip {snap.Grooming.PushLinePercent(0, PushLevel.High)} %");
            Levels(w, say, "as the snow lies");
            {
                var w2 = NetRun(600, groomers: 1);
                ToHour(w2, 12);
                TrailSnowWorldTests.Whale(w2, 300_000, 330_000, 4);
                ToHour(w2, 13);
                var f2 = w2.FineSnow; int beside = 0;
                for (int f = 0; f < f2.Cells; f++) if (f2.Layout.Owner[f] < 0 && f2.Swe[f] > 0) { f2.Swe[f] = 0; beside++; }
                Levels(w2, say, $"with the snow beside the run taken away ({beside} cells)");
            }
            OrderPush(w);
            w.Write(snap);
            int season0 = snap.Grooming.SeasonMinutes[0], lastSeason = season0;
            var prev = RowMeans(w);
            int hours = 0, workedHours = 0, idleWorked = 0, pilesGoneAt = -1, firstWork = -1;
            long lastChange = 0, rangeBeforeLast = Range(prev);
            var trace = new StringBuilder(); var ranges = new StringBuilder();
            while (w.TrailPushed(0) && hours < 400)
            {
                long rangeBefore = Range(prev);
                StepHour(w); hours++;
                var cur = RowMeans(w);
                long change = 0;
                for (int r = 0; r < cur.Length; r++) change += Math.Abs(cur[r] - prev[r]);
                change /= Math.Max(1, cur.Length);
                w.Write(snap);
                int season = snap.Grooming.SeasonMinutes[0];
                bool worked = season > lastSeason;
                if (worked) { workedHours++; if (firstWork < 0) firstWork = hours; if (change < 500) idleWorked++; }
                if (pilesGoneAt < 0 && PileCells(w, out _) == 0) pilesGoneAt = hours;
                trace.Append(worked ? "" : "(").Append((change / 25400.0).ToString("F2", CultureInfo.InvariantCulture)).Append(worked ? " " : ") ");
                ranges.Append(In(Range(cur)).ToString("F0", CultureInfo.InvariantCulture)).Append(' ');
                lastChange = change; rangeBeforeLast = rangeBefore;
                lastSeason = season; prev = cur;
            }
            say($"  ordered at 1 PM: in Push for {hours} h of clock (still in Push: {w.TrailPushed(0)}), the groomer worked {(lastSeason - season0) / 60.0:F1} h (first in hour {firstWork}); no pile left after hour {pilesGoneAt}; " +
                $"in {idleWorked} of {workedHours} worked hours the run's rows changed by under 0.02 in; the last hour moved a row by {In(lastChange):F2} in on average (the rows ranged over {In(rangeBeforeLast):F1} in before it, {In(Range(prev)):F1} in after)");
            say($"  each hour's mean change of a row's depth, in (in brackets: no groomer on it): {trace}");
            say($"  the rows' range (deepest row less shallowest, in) after each hour: {ranges}");
        }

        /// <summary>D11 and P3 (b): a natural run deeper at one end than the other, one small gun pile: what each level would cost.</summary>
        static void MeasureGradient(Action<string> say)
        {
            var w = NetRun(600, groomers: 1, seed: Gradient(1500, 500));
            var snap = new SimSnapshot(w.Pacing);
            ToHour(w, 12);
            TrailSnowWorldTests.Whale(w, 300_000, 306_000, 2);
            ToHour(w, 13);
            w.Write(snap);
            var a = Depths(w, 0, 60_000, 0); var z = Depths(w, 700_000, 760_000, 0);
            say($"a natural run {In(a.mean):F0} in deep at one end and {In(z.mean):F0} in at the other ({DensityOf(w, 0, 760_000)} kg/m3), one gun pile 6 m long and 2 m deep, one 800 W: " +
                $"told {snap.Grooming.PushMinutes(0) / 60.0:F1} h, strip {snap.Grooming.PushLinePercent(0, PushLevel.High)} % (the caps: 1,000,000 yd3 and 500 h)");
            Levels(w, say, "as the snow lies");
        }

        /// <summary>P3 (c): a natural run with no pile, nothing short and nothing over the push depth, put in Push.</summary>
        static void MeasureNothingOver(Action<string> say)
        {
            long floor = NetRun(600, groomers: 1).PushFloorUmOf(0);
            int top = (int)(floor * 14 / 10 / 1000), foot = (int)(floor * 105 / 100 / 1000);
            var w = NetRun(400, groomers: 1, seed: Gradient(top, foot));
            var snap = new SimSnapshot(w.Pacing);
            var fine = w.FineSnow; var L = fine.Layout;
            long till = w.Pacing.GroomMinDepthMm * 1000L;
            ToHour(w, 12);
            ToHour(w, 13);
            var a0 = Depths(w, 0, 100_000, floor); var z0 = Depths(w, 660_000, 760_000, floor); var all0 = Depths(w, 0, 760_000, floor);
            bool dry = w.PushRun(0, 0, long.MaxValue, false, out long cost, out _, out _, out int strip);
            say($"a natural run with no pile (floor {In(floor):F1} in): {In(a0.mean):F1} in at one end, {In(z0.mean):F1} in at the other, at {DensityOf(w, 0, 760_000)} kg/m3; {all0.under} of {all0.n} cells under the floor");
            say($"  dry run: moves {dry}, laying {Yd3(cost):N0} yd3-haul, last pass priced {Yd3(0L):N0} yd3-haul, strip {strip}");
            var before = new int[fine.Cells];
            Array.Copy(fine.Swe, before, fine.Cells);
            w.Write(snap);
            int toldBefore = snap.Grooming.PushMinutes(0);
            OrderPush(w);
            w.Write(snap);
            var v = snap.Grooming;
            say($"  before choosing told {toldBefore} min; in Push: job {v.Job[0]}, told {v.PushMinutes(0)} min, need {v.NeedMin[0]} min, strip {v.PushLinePercent(0, PushLevel.High)} %, open {w.TrailReady(0)}");
            int season0 = v.SeasonMinutes[0], clock = 0;
            while (w.TrailPushed(0) && clock < 200) { StepHour(w); clock++; }
            w.Write(snap);
            long crossed = 0;
            for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0 && L.AlongMm[f] < 380_000) crossed += fine.Swe[f] - before[f];
            var a1 = Depths(w, 0, 100_000, floor); var z1 = Depths(w, 660_000, 760_000, floor); var all1 = Depths(w, 0, 760_000, floor); var allT = Depths(w, 0, 760_000, till);
            w.RateTrailsNow();
            say($"  the push took {clock} h of clock and {snap.Grooming.SeasonMinutes[0] - season0} min of the groomer (still in Push: {w.TrailPushed(0)}); now {In(a1.mean):F1} in at one end, {In(z1.mean):F1} in at the other; " +
                $"{Math.Abs(crossed) / 1e6 * L.FineMetres * L.FineMetres * 1000 / w.Pacing.GroomedDensity * 1.308:N0} yd3 of snow crossed the run's middle; {all1.under} of {all1.n} cells under the floor, {allT.under} under the groomer's 12 in; " +
                $"label {w.TrailLabelOf(0)}, open {w.TrailReady(0)}");
        }

        /// <summary>P4: a Light and a Medium push of one whale beside a thin stretch, on a thin mountain (only the whale stands
        /// over the push depth) and on a snowy one (19 in of natural snow everywhere but the thin stretch).</summary>
        static void MeasureReach(Action<string> say)
        {
            foreach (bool snowy in new[] { false, true })
                foreach (PushLevel level in new[] { PushLevel.Light, PushLevel.Medium })
                {
                    var w = NetRun(snowy ? 480 : 60, graded: true);
                    var fine = w.FineSnow; var L = fine.Layout;
                    if (snowy)
                        for (int f = 0; f < fine.Cells; f++)
                            if (L.Owner[f] == 0 && L.AlongMm[f] >= 330_000) fine.Swe[f] = (int)(60_000L * fine.Density[f] / (1000L * FineSnow.DensityOne));
                    TrailSnowWorldTests.Whale(w, 300_000, 330_000, 4);
                    long floor = w.PushFloorUmOf(0);
                    int reach = w.PushReachMm(level);
                    var thin0 = Depths(w, 330_000, 760_000, floor);
                    w.PushRun(0, 0, long.MaxValue, true, out long cost, out bool ribbon, out _, out int strip, reach);
                    var bands = new StringBuilder();
                    for (int a = 330_000; a < 630_000; a += 30_000)
                    {
                        var d = Depths(w, a, a + 30_000, floor);
                        bands.Append(d.n - d.under).Append(' ');
                    }
                    var far = Depths(w, 630_000, 760_000, floor);
                    say($"{(snowy ? "snowy mountain (19 in beside and above the thin stretch)" : "thin mountain (2.4 in everywhere)")}, {level} (reach {reach / 304.8:F0} ft), floor {In(floor):F1} in: strip {strip}, ribbon {ribbon}, {Yd3(cost):N0} yd3-haul; " +
                        $"cells at the floor in each 100 ft of the thin stretch from the whale on (of 900): {bands}; past 1,000 ft {far.n - far.under} of {far.n} (before the push {thin0.n - thin0.under} of {thin0.n} in the whole stretch)");
                }
        }

        /// <summary>P5: eight gun piles pushed in one go, and in slices of an 800 W's hour each reading the snow as it lies.</summary>
        static void MeasureSlices(Action<string> say)
        {
            foreach (PushLevel level in new[] { PushLevel.Light, PushLevel.Medium, PushLevel.High })
            {
                SimWorld Make()
                {
                    var x = TrailSnowWorldTests.World(60, TrailSnowWorldTests.Layout(TaperedRun(11)));
                    x.JoinSnow();
                    for (int k = 0; k < 8; k++) TrailSnowWorldTests.Whale(x, 100_000 + k * 30_000, 106_000 + k * 30_000, 3);
                    return x;
                }
                var one = Make(); var cut = Make();
                int reach = one.PushReachMm(level);
                long floor = one.PushFloorUmOf(0);
                one.PushRun(0, 0, long.MaxValue, true, out long cost, out _, out _, out _, reach);
                long hour = 1100L * 1_000_000 / 1308 * 1000;   // an 800 W's hour of pushing in mL, as the planner's slices turn yd3 back
                int slices = 0; long worked = 0;
                // (One job, hour by hour: when it is done a further call would plan a new push of what is left.)
                do { cut.PushRun(0, 0, hour, true, out long spent, out _, out _, out _, reach); slices++; worked += spent; } while (cut.PushLeft && slices < 400);
                var a = one.FineSnow; var b = cut.FineSnow; var L = a.Layout;
                int ca = 0, cb = 0, differ = 0, n = 0, off = 0; long worst = 0;
                for (int f = 0; f < a.Cells; f++)
                {
                    if (L.Owner[f] != 0) continue;
                    n++;
                    long da = a.DepthUm(f), db = b.DepthUm(f);
                    bool xa = da >= floor, xb = db >= floor;
                    if (xa) ca++;
                    if (xb) cb++;
                    if (xa != xb) differ++;
                    if (Math.Abs(da - db) > 25_400) off++;
                    worst = Math.Max(worst, Math.Abs(da - db));
                }
                say($"{level}: in one go {ca} cells at the floor for {Yd3(cost):N0} yd3-haul; in {slices} hour slices {cb} cells for {Yd3(worked):N0}; {differ} cells at the floor in one and not the other, {off} of {n} cells differ by over 1 in (most {In(worst):F1} in)");
            }
        }

        /// <summary>P12: a dry push run with a grade limit to test (the game always passes one) against none.</summary>
        static void MeasureGradeCost(Action<string> say)
        {
            var w = TrailSnowWorldTests.World(600, TrailSnowWorldTests.Layout(TaperedRun(11)));
            w.JoinSnow();
            for (int k = 0; k < 8; k++) TrailSnowWorldTests.Whale(w, 100_000 + k * 30_000, 106_000 + k * 30_000, 3);
            const int N = 300;
            foreach (int grade in new[] { 0, 1000 })
                foreach (PushLevel level in new[] { PushLevel.Light, PushLevel.Medium, PushLevel.High })
                {
                    int reach = w.PushReachMm(level);
                    for (int i = 0; i < 20; i++) w.PushRun(0, grade, long.MaxValue, false, out _, out _, out _, out _, reach);
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    for (int i = 0; i < N; i++) w.PushRun(0, grade, long.MaxValue, false, out _, out _, out _, out _, reach);
                    sw.Stop();
                    say($"dry run, {level}, grade limit {grade}: {sw.Elapsed.TotalMilliseconds / N:F3} ms");
                }
        }

        /// <summary>D6: a gun pile just past the edge of a fully covered run, and a push ordered for it.</summary>
        static void MeasureApronPile(Action<string> say)
        {
            var w = NetRun(600, groomers: 1);
            var snap = new SimSnapshot(w.Pacing);
            var fine = w.FineSnow; var L = fine.Layout;
            ToHour(w, 12);
            // TP04's cells: the fine cells no trail owns next to the run's cells at 300 to 330 m along.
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
            TrailSnowWorldTests.Whale(w, 0, 0, 5, f => near.Contains(f));
            long Pile() { long s = 0; foreach (int f in near) s += fine.Swe[f]; return s; }
            long pile0 = Pile();
            ToHour(w, 13);
            w.Write(snap);
            int told0 = snap.Grooming.PushMinutes(0);
            OrderPush(w);
            w.Write(snap);
            int season0 = snap.Grooming.SeasonMinutes[0], clock = 0;
            while (w.TrailPushed(0) && clock < 400) { StepHour(w); clock++; }
            w.Write(snap);
            int worked = snap.Grooming.SeasonMinutes[0] - season0;
            long pile1 = Pile();
            ToHour(w, 13);
            w.Write(snap);
            int told1 = snap.Grooming.PushMinutes(0);
            ToHour(w, 13);
            w.Write(snap);
            int told2 = snap.Grooming.PushMinutes(0);
            say($"a 5 m gun pile on the {near.Count} cells just past the edge of a covered run: told {told0 / 60.0:F1} h; pushed in {clock} h of clock, {worked / 60.0:F1} h of the groomer (still in Push: {w.TrailPushed(0)}); " +
                $"the pile's water {pile0 / 1e6:N1} -> {pile1 / 1e6:N1} m-cells; told at the next 1 PM {told1 / 60.0:F1} h, the 1 PM after {told2 / 60.0:F1} h");
        }

        /// <summary>D1 and M16: a push's price is fixed once it has begun, and its finish lays what is there by then. A small pile
        /// is put in Push; after the groomer's first 45 minutes a big one appears (the guns ran). Against both there from the start.</summary>
        static void MeasureFree(Action<string> say, int orderHour)
        {
            int Go(bool late, out double told, out int covered, out int clock)
            {
                var w = NetRun(60, groomers: 1);
                var snap = new SimSnapshot(w.Pacing);
                var fine = w.FineSnow; var L = fine.Layout;
                ToHour(w, 12);
                TrailSnowWorldTests.Whale(w, 300_000, 310_000, 3);
                if (!late) TrailSnowWorldTests.Whale(w, 500_000, 530_000, 4);
                ToHour(w, orderHour);
                w.Write(snap);
                told = snap.Grooming.PushMinutes(0) / 60.0;
                OrderPush(w);
                int season0 = snap.Grooming.SeasonMinutes[0], season = season0;
                clock = 0;
                bool added = !late;
                while (w.TrailPushed(0) && clock < 400)
                {
                    StepHour(w); clock++;
                    w.Write(snap);
                    season = snap.Grooming.SeasonMinutes[0];
                    if (!added && season - season0 >= 45) { TrailSnowWorldTests.Whale(w, 500_000, 530_000, 4); added = true; }
                }
                long floor = w.PushFloorUmOf(0);
                var d = Depths(w, 0, 760_000, floor);
                covered = d.n - d.under;
                return season - season0;
            }
            int honest = Go(false, out double toldBoth, out int coveredBoth, out int clockBoth);
            int late0 = Go(true, out double toldSmall, out int coveredLate, out int clockLate);
            say($"Push chosen at {orderHour}:00 on a thin, closed run. Both piles there when it is chosen: told {toldBoth:F1} h, the groomer worked {honest / 60.0:F1} h over {clockBoth} h of clock, {coveredBoth} cells at the floor at the end");
            say($"the big pile arriving after the push has begun: told {toldSmall:F1} h, the groomer worked {late0 / 60.0:F1} h over {clockLate} h of clock, {coveredLate} cells at the floor at the end");
        }

        /// <summary>D2, G2, G4: Push chosen for an open run at an hour of the day; when the first work on it comes.</summary>
        static void MeasureOrderAt(Action<string> say, int orderHour)
        {
            var w = NetRun(600, groomers: 1, setting: GroomSetting.EveryNight);
            var snap = new SimSnapshot(w.Pacing);
            ToHour(w, 12);
            ToHour(w, orderHour);
            w.Write(snap);
            var state = snap.Grooming.State[0]; var last = snap.Grooming.LastState[0];
            TrailSnowWorldTests.Whale(w, 300_000, 330_000, 4);
            bool openBefore = w.TrailReady(0);
            OrderPush(w);
            w.Write(snap);
            var v = snap.Grooming;
            say($"Push chosen at {orderHour}:00 for an open run groomed every night (its row: {state}, last night {last}): open before {openBefore}, after {w.TrailReady(0)}; job {v.Job[0]}, told {v.PushMinutes(0) / 60.0:F1} h, strip {v.PushLinePercent(0, PushLevel.High)} %, preview {v.Preview}");
            int season = v.SeasonMinutes[0], firstWork = -1, firstLower = -1, hours = 0;
            PileCells(w, out long peak0);
            var trace = new StringBuilder();
            while (hours < 72 && w.TrailPushed(0))
            {
                StepHour(w); hours++;
                w.Write(snap);
                int now = snap.Grooming.SeasonMinutes[0];
                PileCells(w, out long peak);
                if (firstWork < 0 && now > season) firstWork = hours;
                if (firstLower < 0 && peak < peak0 - 25_400) firstLower = hours;
                trace.Append(w.HourIndex % 24).Append("h:").Append(snap.Grooming.Job[0]).Append('/').Append(snap.Grooming.State[0]).Append('/').Append(now - season).Append("m ");
                season = now;
            }
            say($"  the groomer's first minutes came in hour {firstWork} after the order, the whale first stood lower in hour {firstLower}; after {hours} h still in Push: {w.TrailPushed(0)}, open {w.TrailReady(0)}");
            say($"  hour of day: job / row state / groomer minutes that hour: {trace}");
        }

        /// <summary>D2 (b), G7: Push chosen for a run after tonight's grooming of it is done.</summary>
        static void MeasureOrderAfterTill(Action<string> say)
        {
            var w = NetRun(600, groomers: 1, setting: GroomSetting.EveryNight);
            var snap = new SimSnapshot(w.Pacing);
            ToHour(w, 12);
            int guard = 0;
            do { StepHour(w); w.Write(snap); guard++; } while (snap.Grooming.State[0] != GroomRowState.Done && guard < 30);
            int at = (int)(w.HourIndex % 24);
            var state = snap.Grooming.State[0];
            TrailSnowWorldTests.Whale(w, 300_000, 330_000, 4);
            bool openBefore = w.TrailReady(0);
            OrderPush(w);
            w.Write(snap);
            var v = snap.Grooming;
            say($"Push chosen at {at}:00, after tonight's grooming of the run (its row: {state}): open before {openBefore}, after {w.TrailReady(0)}; job {v.Job[0]}, row {v.State[0]}, told {v.PushMinutes(0) / 60.0:F1} h, strip {v.PushLinePercent(0, PushLevel.High)} %, need {v.NeedMin[0]} min");
            int season = v.SeasonMinutes[0], firstWork = -1, hours = 0;
            var trace = new StringBuilder();
            while (hours < 72 && w.TrailPushed(0))
            {
                StepHour(w); hours++;
                w.Write(snap);
                int now = snap.Grooming.SeasonMinutes[0];
                if (firstWork < 0 && now > season) firstWork = hours;
                trace.Append(w.HourIndex % 24).Append("h:").Append(snap.Grooming.Job[0]).Append('/').Append(snap.Grooming.State[0]).Append('/').Append(now - season).Append("m/told ")
                     .Append((snap.Grooming.PushMinutes(0) / 60.0).ToString("F1", CultureInfo.InvariantCulture)).Append(' ');
                season = now;
            }
            say($"  the groomer's first minutes on it came in hour {firstWork} after the order; after {hours} h still in Push: {w.TrailPushed(0)}, open {w.TrailReady(0)}");
            say($"  hour of day: job / row state / groomer minutes that hour / hours told: {trace}");
        }

        /// <summary>D8: whether a pile that had cured when Push was chosen ends as pushed-green hardpack.</summary>
        static void MeasureGreen(Action<string> say, bool cured, int groomers, int metresLong, int metresDeep, int orderHour)
        {
            var w = NetRun(60, groomers: groomers);
            var fine = w.FineSnow; var L = fine.Layout;
            ToHour(w, 12);
            if (orderHour != 13) ToHour(w, orderHour - 1);
            TrailSnowWorldTests.Whale(w, 300_000, 300_000 + metresLong * 1000, metresDeep);
            if (cured)
                for (int f = 0; f < fine.Cells; f++)
                    if (L.Owner[f] == 0 && L.AlongMm[f] >= 300_000 && L.AlongMm[f] < 300_000 + metresLong * 1000) fine.Age[f] = 48;
            w.PushRun(0, 0, long.MaxValue, false, out _, out _, out bool uncured);
            ToHour(w, orderHour);
            OrderPush(w);
            int clock = 0;
            while (w.TrailPushed(0) && clock < 400) { StepHour(w); clock++; }
            int green = 0, hard = 0, worked = 0;
            for (int f = 0; f < fine.Cells; f++)
            {
                if (L.Owner[f] != 0) continue;
                if ((fine.Flags[f] & FineSnow.PushedGreen) != 0) green++;
                if (fine.Type[f] == (byte)SnowType.HP) hard++;
                if ((fine.Flags[f] & FineSnow.GroomMask) != 0) worked++;
            }
            say($"a {(cured ? "cured (48 h old)" : "fresh")} whale {metresLong} m long and {metresDeep} m deep, {groomers} groomer(s), Push chosen at {orderHour}:00: the dry run says uncured {uncured}; " +
                $"done after {clock} h of clock (still in Push: {w.TrailPushed(0)}); {green} cells flagged pushed green and {hard} hardpack, of {worked} worked");
        }

        /// <summary>P1's size: many made-up runs (a base near, under or over the push depth with a few µm of crumbs, one to eight
        /// piles of any size), each read by a dry push run on its own thread; how many never come back.</summary>
        static void MeasureP1Frequency(Action<string> say)
        {
            SimWorld Make()
            {
                var x = TrailSnowWorldTests.World(60, TrailSnowWorldTests.Layout(TrailSnowWorldTests.Run(11, 150_000, neverGroom: false)));
                x.JoinSnow();
                return x;
            }
            var w = Make();
            ulong seed = 0x9E3779B97F4A7C15UL;
            ulong Next() { seed ^= seed << 13; seed ^= seed >> 7; seed ^= seed << 17; return seed; }
            int Below(int n) => (int)(Next() % (ulong)Math.Max(1, n));
            int trials = 0, hangs = 0, threw = 0, moved = 0;
            int limit = int.Parse(Environment.GetEnvironmentVariable("P1_TRIALS") ?? "20000", CultureInfo.InvariantCulture);
            var hangKinds = new int[4]; var kinds = new int[4];
            var levels = new[] { PushLevel.Light, PushLevel.Medium, PushLevel.High };
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (trials < limit && hangs < 4)
            {
                var fine = w.FineSnow; var L = fine.Layout;
                long lay = w.PushFloorUmOf(0) * SimWorld.PushDepthPermille / 1000;
                int layW = (int)(lay * w.Pacing.GroomedDensity / 1000);
                ushort groomed = (ushort)(w.Pacing.GroomedDensity * FineSnow.DensityOne);
                // 0: a thin run, any depth under the push depth; 1: just under the push depth, crumbs; 2: just over it, crumbs; 3: nearly bare.
                int kind = Below(4);
                kinds[kind]++;
                int baseW = kind == 0 ? Below(layW) : kind == 1 ? layW - 13 - Below(40) : kind == 2 ? layW + 13 + Below(40) : Below(layW / 4);
                for (int f = 0; f < fine.Cells; f++)
                {
                    if (L.Owner[f] != 0) continue;
                    int v = baseW + (kind == 1 || kind == 2 ? Below(25) - 12 : 0);
                    fine.Swe[f] = Math.Max(1, v); fine.Density[f] = groomed;
                }
                int piles = 1 + Below(8);
                for (int p = 0; p < piles; p++)
                {
                    int from = Below(740) * 1000, len = (2 + Below(40)) * 1000, extra = 1 + Below(2_000_000);
                    for (int f = 0; f < fine.Cells; f++)
                        if (L.Owner[f] == 0 && L.AlongMm[f] >= from && L.AlongMm[f] < from + len) fine.Swe[f] += extra;
                }
                int reach = w.PushReachMm(levels[Below(3)]);
                bool back = false, any = false; Exception err = null;
                var world = w;
                var thread = new System.Threading.Thread(() =>
                {
                    try { any = world.PushRun(0, 0, long.MaxValue, false, out _, out _, out _, out _, reach); } catch (Exception e) { err = e; }
                    back = true;
                }) { IsBackground = true };
                thread.Start();
                if (!thread.Join(5000) || !back)
                {
                    hangs++; hangKinds[kind]++;
                    say($"trial {trials}: the dry run did not come back (kind {kind}, {piles} piles, reach {reach} mm)");
                    w = Make();
                }
                else if (err != null) { threw++; if (threw <= 3) say($"trial {trials}: threw {err.GetType().Name}: {err.Message}"); }
                else if (any) moved++;
                trials++;
            }
            say($"{trials} made-up runs in {sw.Elapsed.TotalSeconds:F0} s: {hangs} dry runs never came back, {threw} threw, {moved} had snow to move; " +
                $"by kind (thin, just under the push depth, just over it, nearly bare): tried {kinds[0]}/{kinds[1]}/{kinds[2]}/{kinds[3]}, never back {hangKinds[0]}/{hangKinds[1]}/{hangKinds[2]}/{hangKinds[3]}");
        }

        /// <summary>Found while measuring (M22): Push chosen at 1 PM, three days running, for a closed run with a whale.</summary>
        static void MeasureDayOrder(Action<string> say, int seedMm)
        {
            var w = NetRun(seedMm, groomers: 1);
            var snap = new SimSnapshot(w.Pacing);
            ToHour(w, 12);
            TrailSnowWorldTests.Whale(w, 300_000, 330_000, 4);
            for (int day = 1; day <= 3; day++)
            {
                ToHour(w, 13);
                w.Write(snap);
                var v = snap.Grooming;
                long seq = w.Events.Count;
                say($"day {day}, 1 PM, a run seeded with {seedMm} mm: label {w.TrailLabelOf(0)}, open {w.TrailReady(0)}; the view: preview {v.Preview}, job {v.Job[0]}, row {v.State[0]}, last night {v.LastState[0]}, day crews {v.CrewsDay}, told {v.PushMinutes(0) / 60.0:F1} h");
                OrderPush(w);
                bool at0 = w.TrailPushed(0);
                int hours = 0;
                while (hours < 4 && w.TrailPushed(0)) { StepHour(w); hours++; }
                string ev = "";
                for (long q = seq; q < w.Events.Count; q++)
                    if (w.Events.TryGet(q, out var e) && e.Type == SimEventType.PushFinished) ev += $" [push finished: entity {e.Entity}, value {e.Value}]";
                w.Write(snap);
                say($"  Push chosen: in Push at once {at0}; after {hours} h in Push {w.TrailPushed(0)}; job {snap.Grooming.Job[0]}, row {snap.Grooming.State[0]};{(ev.Length > 0 ? ev : " no push-finished event")}");
                if (w.TrailPushed(0)) w.ApplyNow(SimCommand.Of(SimCommandKind.SetGrooming, 1, new SimGroomOrder(w.FineSnow.Layout.TrailId[0], GroomOrder.None)));
            }
        }

        /// <summary>P3 (c) without the weather: a natural run deeper at one end, no pile, nothing over the push depth's water;
        /// what a push's finish (the laying, then the last pass) does to it, as the planner's FinishTask calls them.</summary>
        static void MeasureNothingDirect(Action<string> say)
        {
            long floor = NetRun(600).PushFloorUmOf(0);
            int top = (int)(floor * 14 / 10 / 1000), foot = (int)(floor * 105 / 100 / 1000);
            var w = NetRun(400, seed: Gradient(top, foot));
            var fine = w.FineSnow; var L = fine.Layout;
            long till = w.Pacing.GroomMinDepthMm * 1000L;
            var a0 = Depths(w, 0, 100_000, floor); var z0 = Depths(w, 660_000, 760_000, floor); var all0 = Depths(w, 0, 760_000, floor);
            bool dry = w.PushRun(0, 0, long.MaxValue, false, out long cost, out _, out _, out int strip);
            say($"a natural run with no pile (floor {In(floor):F1} in, push depth {In(floor * SimWorld.PushDepthPermille / 1000):F1} in): {In(a0.mean):F1} in at one end, {In(z0.mean):F1} in at the other, at {DensityOf(w, 0, 760_000)} kg/m3; " +
                $"{all0.under} of {all0.n} cells under the floor; dry run: moves {dry}, laying {Yd3(cost):N0} yd3-haul, last pass priced {Yd3(0L):N0} yd3-haul, strip {strip}");
            var before = new int[fine.Cells];
            Array.Copy(fine.Swe, before, fine.Cells);
            bool moved = w.PushRun(0, 0, long.MaxValue, true, out _, out _, out _, out _);
            bool evened = false;   // SN-23 v9: the last pass is part of the push's job
            long crossed = 0, water = 0, water0 = 0;
            for (int f = 0; f < fine.Cells; f++)
            {
                water += fine.Swe[f]; water0 += before[f];
                if (L.Owner[f] == 0 && L.AlongMm[f] < 380_000) crossed += fine.Swe[f] - before[f];
            }
            var a1 = Depths(w, 0, 100_000, floor); var z1 = Depths(w, 660_000, 760_000, floor); var all1 = Depths(w, 0, 760_000, floor); var allT = Depths(w, 0, 760_000, till);
            w.RateTrailsNow();
            say($"  the finish: the laying moved snow {moved}, the last pass worked {evened}; now {In(a1.mean):F1} in at one end, {In(z1.mean):F1} in at the other; " +
                $"{Math.Abs(crossed) / 1e6 * L.FineMetres * L.FineMetres * 1000 / w.Pacing.GroomedDensity * 1.308:N0} yd3 of snow crossed the run's middle (the water {(water == water0 ? "unchanged" : "CHANGED")}); " +
                $"{all1.under} of {all1.n} cells under the floor, {allT.under} under the groomer's 12 in; label {w.TrailLabelOf(0)}, cover {w.TrailCoverPermilleOf(0)} permille");
        }

        [Test, Explicit("Measures review round 1's findings (task 4.37): run it by name"), Category("Report")]
        public void ReviewRound1_Measures()
        {
            string only = Environment.GetEnvironmentVariable("REVIEW_ONLY");   // one measure's name, or all
            bool On(string name) => only == null || only == name;
            var all = new StringBuilder();
            if (On("drain"))
            {
                foreach (int rows in new[] { 18, 22, 40 }) Measure("D4/P6 drain", say => MeasureDrain(say, true, rows), all);
                foreach (int rows in new[] { 22, 30, 40 }) Measure("D4/P6 drain", say => MeasureDrain(say, false, rows), all);
            }
            if (On("covered")) Measure("P3a/D5/P2 covered", MeasureCovered, all);
            if (On("gradient")) Measure("D11/P3b gradient", MeasureGradient, all);
            if (On("nothing")) Measure("P3c nothing over", MeasureNothingOver, all);
            if (On("reach")) Measure("P4 reach", MeasureReach, all);
            if (On("slices")) Measure("P5 slices", MeasureSlices, all);
            if (On("grade")) Measure("P12 grade", MeasureGradeCost, all);
            if (On("apron")) Measure("D6 apron pile", MeasureApronPile, all);
            if (On("free")) Measure("D1/M16 free", say => MeasureFree(say, 18), all);
            if (On("order"))
            {
                Measure("D2 order", say => MeasureOrderAt(say, 10), all);
                Measure("D2 order", say => MeasureOrderAt(say, 23), all);
                Measure("D2 order", MeasureOrderAfterTill, all);
            }
            if (On("green"))
            {
                Measure("D8 green", say => MeasureGreen(say, true, 4, 10, 3, 18), all);
                Measure("D8 green", say => MeasureGreen(say, true, 1, 30, 4, 18), all);
                Measure("D8 green", say => MeasureGreen(say, false, 1, 30, 4, 18), all);
                Measure("D8 green", say => MeasureGreen(say, false, 4, 10, 3, 18), all);
                Measure("D8 green", say => MeasureGreen(say, true, 1, 10, 3, 23), all);
                Measure("D8 green", say => MeasureGreen(say, true, 1, 30, 4, 23), all);
            }
            if (On("dayorder"))
            {
                Measure("M22 day order", say => MeasureDayOrder(say, 60), all);
                Measure("M22 day order", say => MeasureDayOrder(say, 200), all);
            }
            if (On("nothing2")) Measure("P3c nothing over, no weather", MeasureNothingDirect, all);
            if (On("p1")) Measure("P1 frequency", MeasureP1Frequency, all, 1800);
            string folder = Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", "..", "..", "test-results", "p4-37", "review");
            folder = Environment.GetEnvironmentVariable("PUSH_OUT") ?? Path.GetFullPath(folder);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "measures-" + (only ?? "all") + ".txt"), all.ToString());
        }

        [Test, Explicit("Writes the push pictures' numbers (task 4.37 gate 2): run it by name"), Category("Report")]
        public void PushPictureNumbers()
        {
            foreach (PushLevel level in new[] { PushLevel.Light, PushLevel.Medium, PushLevel.High })
            {
                Dump("short", level, 300_000, 330_000, 4);      // too little snow for the whole width
                Dump("enough", level, 20_000, 26_000, 3, 30_000, 25);   // a gun pile every 100 ft: snow for the whole width and more
                Dump("small", level, 300_000, 306_000, 2);      // not enough for a pass the whole length
                Dump("guns", level, 100_000, 106_000, 3, 30_000, 8);   // eight gun piles on one stretch of the run
                // The same on a snowy mountain (review round 1, P4: the first pictures held only for a thin one).
                Dump("snowy-short", level, 300_000, 330_000, 4, seedMm: 600);
                Dump("snowy-guns", level, 100_000, 106_000, 3, 30_000, 8, seedMm: 600);
            }
        }
    }
}
