using System;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snow;
using MountainPlanner.Simulation;
using NUnit.Framework;

namespace MountainPlanner.Tests
{
    /// <summary>
    /// Task 4.37, SN-23 v9 (review round 1; owner 2026-12-07): a push is a job fixed when it is chosen. Only piles give,
    /// the run's own snow stays, snow that arrives later is not moved, a push too thin to leave a line is refused, and the
    /// job kept in the trail snow carries on the same after a reload.
    /// </summary>
    public sealed class PushJobTests
    {
        static void Say(string line) { TestContext.Progress.WriteLine(line); TestContext.Out.WriteLine(line); }

        static long Water(SimWorld w) { long s = 0; var fine = w.FineSnow; for (int f = 0; f < fine.Cells; f++) s += fine.Swe[f]; return s; }

        static long Peak(SimWorld w, int from, int to)
        {
            var fine = w.FineSnow; var L = fine.Layout; long m = 0;
            for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0 && L.AlongMm[f] >= from && L.AlongMm[f] < to) m = Math.Max(m, fine.DepthUm(f));
            return m;
        }

        static void Order(SimWorld w, GroomOrder order, PushLevel level = PushLevel.High) =>
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetGrooming, 1, new SimGroomOrder(w.FineSnow.Layout.TrailId[0], order, level)));

        /// <summary>Why the newest command was turned away since event <paramref name="from"/>, or None.</summary>
        static SimRefusal Refused(SimWorld w, long from)
        {
            var why = SimRefusal.None;
            for (long q = from; q < w.Events.Count; q++)
                if (w.Events.TryGet(q, out var e) && e.Type == SimEventType.CommandRejected) why = (SimRefusal)e.Detail;
            return why;
        }

        static int Worked(SimWorld w, SimSnapshot snap) { w.Write(snap); return snap.Grooming.SeasonMinutes[0]; }

        /// <summary>
        /// Review round 1, D4 and P6 (High): the last pass took the snow just laid back under 12 in, and the run's own
        /// snow beside it under the floor. Now: the lower 40 % of the run is bare, the rest has natural snow a little over
        /// the floor with a whale on it; after a High push every laid cell and every cell of the run's own snow stands at
        /// the floor or over, on a graded run and an ungraded one, and there is nothing left for a second push.
        /// </summary>
        [TestCase(false)]
        [TestCase(true)]
        public void TJ01_TheSnowJustLaidAndTheRunsOwnSnowStayAtTheFloor(bool graded)
        {
            var w = PushPictureDump.NetRun(356, graded);
            var fine = w.FineSnow; var L = fine.Layout;
            const int cut = 456_000;
            long floor = w.PushFloorUmOf(0), natural = floor * 1170 / 1000;
            for (int f = 0; f < fine.Cells; f++)
                if (L.Owner[f] == 0 && L.AlongMm[f] < cut) fine.Swe[f] = (int)(natural * fine.Density[f] / (1000L * FineSnow.DensityOne));
            TrailSnowWorldTests.Strip(w, (along, lateral) => along >= cut);
            TrailSnowWorldTests.Whale(w, 300_000, 318_000, 5);
            long water = Water(w);
            var stood = new bool[fine.Cells];
            for (int f = 0; f < fine.Cells; f++) stood[f] = L.Owner[f] == 0 && fine.DepthUm(f) >= floor;
            Assert.That(w.PushRun(0, 0, long.MaxValue, true, out long spent, out _, out _, out _), Is.True);
            int laid = 0, low = 0, sunk = 0, thin = 0;
            for (int f = 0; f < fine.Cells; f++)
            {
                if (L.Owner[f] != 0) continue;
                bool now = fine.DepthUm(f) >= floor;
                if (stood[f] && !now) sunk++;
                if (L.AlongMm[f] < cut) continue;
                low++;
                if (now) laid++;
                else if (fine.Swe[f] > 0 && fine.DepthUm(f) < floor * 3 / 10) thin++;
            }
            Say($"[job] {(graded ? "graded" : "ungraded")}: {laid} of the bare part's {low} cells laid to the floor; {sunk} cells that stood at the floor are under it");
            Assert.That(sunk, Is.Zero, "no cell that stood at the floor is under it: the run's own snow never gives, and a cell worked is not packed under the floor");
            Assert.That(laid, Is.GreaterThan(low / 2), "the whale covers most of the bare part");
            Assert.That(Water(w), Is.EqualTo(water), "a push moves water, never makes or loses it");
            Assert.That(w.PushLeft, Is.False);
            Assert.That(w.PushRun(0, 0, long.MaxValue, false, out long again, out _, out _, out _), Is.False, "nothing is left for a second High push");
            Assert.That(again, Is.Zero);
        }

        /// <summary>
        /// Owner 2026-12-07 ("in general, higher elevations will have more snow than lower elevations"; High keeps the
        /// natural trend) and review round 1, D11 and P3: on a run 56 in deep at one end and 20 in at the other with one
        /// gun pile, a push of any level takes snow from the pile only. No cell outside the pile loses a µm, the run is
        /// as much deeper at its top as it was, and the price is the pile's (hours, not the days a levelling of the whole
        /// gradient was priced at).
        /// </summary>
        [TestCase(PushLevel.Light)]
        [TestCase(PushLevel.Medium)]
        [TestCase(PushLevel.High)]
        public void TJ02_OnlyThePileGivesAndTheNaturalTrendStays(PushLevel level)
        {
            var w = PushPictureDump.NetRun(0, seed: PushPictureDump.Gradient(1422, 508));
            var fine = w.FineSnow; var L = fine.Layout;
            long End(int from, int to) { long s = 0; int n = 0; for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0 && L.AlongMm[f] >= from && L.AlongMm[f] < to) { s += fine.Swe[f]; n++; } return s / Math.Max(1, n); }
            long trend0 = End(0, 60_000) - End(700_000, 760_000);
            Assert.That(w.PushRun(0, 0, long.MaxValue, false, out _, out _, out _, out _, w.PushReachMm(level)), Is.False, "no pile: the gradient is the run's own snow, not snow to push");
            TrailSnowWorldTests.Whale(w, 300_000, 306_000, 2);
            long water = Water(w), peak0 = Peak(w, 300_000, 306_000);
            var before = (int[])fine.Swe.Clone();
            Assert.That(w.PushRun(0, 0, long.MaxValue, false, out long cost, out _, out _, out _, w.PushReachMm(level)), Is.True);
            Assert.That(w.PushRun(0, 0, long.MaxValue, true, out long spent, out _, out _, out _, w.PushReachMm(level)), Is.True);
            Assert.That(spent, Is.EqualTo(cost), "the price told is the work done");
            int lost = 0, gained = 0;
            for (int f = 0; f < fine.Cells; f++)
            {
                if (L.Owner[f] != 0 || (L.AlongMm[f] >= 300_000 && L.AlongMm[f] < 306_000)) continue;
                if (fine.Swe[f] < before[f]) lost++;
                if (fine.Swe[f] > before[f]) gained++;
            }
            long trend1 = End(0, 60_000) - End(700_000, 760_000), peak1 = Peak(w, 300_000, 306_000);
            double hours = cost / 1e6 * 1.308 / 1100.0;
            Say($"[job] {level}: {hours:F1} h of an 800 W's pushing; the pile {peak0 / 25400.0:F0} in to {peak1 / 25400.0:F0} in; {gained} cells got snow, {lost} lost any; " +
                $"top end over bottom end {trend0 / 1000} mm of water before, {trend1 / 1000} after");
            Assert.That(lost, Is.Zero, "snow that was never in a pile does not give");
            Assert.That(gained, Is.GreaterThan(0), "the pile's snow is spread on the run about it");
            Assert.That(peak1, Is.LessThan(peak0), "the pile comes down");
            Assert.That(trend1, Is.InRange(trend0 * 95 / 100, trend0 * 105 / 100), "more snow higher up, as before");
            Assert.That(hours, Is.LessThan(8), "the pile's price, not the gradient's");
            Assert.That(Water(w), Is.EqualTo(water));
        }

        /// <summary>
        /// SN-22 v6, found in the game (task 4.37): a run under loose snow that would stand under the floor were it packed
        /// all the way (15 in here; 24 to 57 in of powder on the game's Tower Face) is not "too thin": a push's finish
        /// packs a cell part of the way and never to under the floor it stood at, and the line is judged so. Every level
        /// was refused there.
        /// </summary>
        [Test]
        public void TJ11_ARunUnderLooseSnowIsNotTooThin()
        {
            foreach (PushLevel level in new[] { PushLevel.Light, PushLevel.Medium, PushLevel.High })
            {
                var w = PushPictureDump.NetRun(380, groomers: 1);
                PushPictureDump.ToHour(w, 12);
                TrailSnowWorldTests.Whale(w, 300_000, 330_000, 4);
                long at = w.Events.Count;
                Order(w, GroomOrder.Push, level);
                Assert.That(Refused(w, at), Is.EqualTo(SimRefusal.None), $"{level}: taken on a covered run of loose snow");
                Assert.That(w.TrailPushed(0), Is.True);
            }
        }

        /// <summary>
        /// Owner 2026-12-07: "Don't allow pushing if it's too thin. Alert the user it needs more snow." A push whose job
        /// would not leave a line a groomer pass wide at the floor down the whole run is refused, with its reason; so is a
        /// push with nothing to move (review round 1, P10), and the same push chosen again. A change of level is a new
        /// job; Groom takes the order back and the job goes with it, what was moved staying.
        /// </summary>
        [Test]
        public void TJ03_APushTooThinForALineOrWithNothingToMoveIsRefused()
        {
            // A thin run (2.4 in) with one small pile: not enough for a line down the run, so High is refused.
            var thin = PushPictureDump.NetRun(60, groomers: 1);
            PushPictureDump.ToHour(thin, 12);
            TrailSnowWorldTests.Whale(thin, 300_000, 306_000, 2);
            long e0 = thin.Events.Count;
            Order(thin, GroomOrder.Push, PushLevel.High);
            Assert.That(Refused(thin, e0), Is.EqualTo(SimRefusal.PushNeedsSnow), "High: needs more snow");
            Assert.That(thin.TrailPushed(0), Is.False);
            // SN-22 v7 (owner 2026-12-08): Light and Medium work what they reach, though no line comes down the run.
            foreach (PushLevel level in new[] { PushLevel.Light, PushLevel.Medium })
            {
                e0 = thin.Events.Count;
                Order(thin, GroomOrder.Push, level);
                Assert.That(Refused(thin, e0), Is.EqualTo(SimRefusal.None), $"{level}: taken, it works what it reaches");
                Assert.That(thin.TrailPushed(0), Is.True);
                Order(thin, GroomOrder.None);
                Assert.That(thin.TrailPushed(0), Is.False, "Groom takes it back");
            }
            // The same run with a big pile: High has a line's worth.
            TrailSnowWorldTests.Whale(thin, 300_000, 330_000, 4);
            e0 = thin.Events.Count;
            Order(thin, GroomOrder.Push, PushLevel.High);
            Assert.That(Refused(thin, e0), Is.EqualTo(SimRefusal.None), "High lays one");
            Assert.That(thin.TrailPushed(0), Is.True);

            // A covered run: nothing to move without a pile; with one, a push, the same again, a change of level, Groom.
            var w = PushPictureDump.NetRun(600, groomers: 1);
            PushPictureDump.ToHour(w, 12);
            long e = w.Events.Count;
            Order(w, GroomOrder.Push);
            Assert.That(Refused(w, e), Is.EqualTo(SimRefusal.PushNothingToMove));
            Assert.That(w.TrailPushed(0), Is.False);
            TrailSnowWorldTests.Whale(w, 300_000, 330_000, 4);
            var snap = new SimSnapshot(w.Pacing);
            e = w.Events.Count;
            Order(w, GroomOrder.Push, PushLevel.Light);
            Assert.That(Refused(w, e), Is.EqualTo(SimRefusal.None));
            w.Write(snap);
            int light = snap.Grooming.PushMinutes(0);
            e = w.Events.Count;
            Order(w, GroomOrder.Push, PushLevel.Light);
            Assert.That(Refused(w, e), Is.EqualTo(SimRefusal.NoChange), "the same push again changes nothing");
            PushPictureDump.StepHour(w);
            long water = Water(w);
            e = w.Events.Count;
            Order(w, GroomOrder.Push, PushLevel.High);
            Assert.That(Refused(w, e), Is.EqualTo(SimRefusal.None), "another level is a new job, read from the snow as it lies");
            w.Write(snap);
            int high = snap.Grooming.PushMinutes(0);
            Say($"[job] Light told {light / 60.0:F1} h; High, chosen an hour into it, {high / 60.0:F1} h");
            Assert.That(high, Is.GreaterThan(light), "High has farther to take the snow");
            var fine = w.FineSnow;
            int figures = 0, marks = 0;
            for (int f = 0; f < fine.Cells; f++)
            {
                if ((fine.Machine[f * 3] | fine.Machine[f * 3 + 1] | fine.Machine[f * 3 + 2]) != 0) figures++;
                if ((fine.Flags[f] & FineSnow.PushPile) != 0) marks++;
            }
            Assert.That(figures, Is.GreaterThan(0), "the job is kept in the trail's cells");
            Assert.That(marks, Is.GreaterThan(0), "and its piles are marked");
            Order(w, GroomOrder.None);
            Assert.That(w.TrailPushed(0), Is.False, "Groom takes the order back");
            figures = 0; marks = 0;
            for (int f = 0; f < fine.Cells; f++)
            {
                if ((fine.Machine[f * 3] | fine.Machine[f * 3 + 1] | fine.Machine[f * 3 + 2]) != 0) figures++;
                if ((fine.Flags[f] & FineSnow.PushPile) != 0) marks++;
            }
            Assert.That(figures, Is.Zero, "and the job goes with it");
            Assert.That(marks, Is.Zero);
            Assert.That(Water(w), Is.EqualTo(water), "what was moved stays where it is");
        }

        /// <summary>
        /// Owner 2026-12-07 ("The push should be set from the start. Any snow that falls or snow that is made after the
        /// push in that area should be added on top of the original pushes finished product") and review round 1, D1 (a
        /// big pile arriving after a small push began was pushed for nothing: 6.0 h told, 37.3 h of work done): the push
        /// works the hours it was told and no more, and the pile that arrived later stands when it is done, to be offered
        /// as a push of its own.
        /// </summary>
        [Test]
        public void TJ04_SnowThatArrivesAfterAPushIsChosenIsNotMoved()
        {
            var w = PushPictureDump.NetRun(600, groomers: 1);
            var snap = new SimSnapshot(w.Pacing);
            PushPictureDump.ToHour(w, 12);
            TrailSnowWorldTests.Whale(w, 300_000, 310_000, 3);
            PushPictureDump.ToHour(w, 18);
            Order(w, GroomOrder.Push);
            w.Write(snap);
            int told = snap.Grooming.PushMinutes(0), worked0 = snap.Grooming.SeasonMinutes[0];
            Assert.That(w.TrailPushed(0), Is.True);
            PushPictureDump.StepHour(w);
            TrailSnowWorldTests.Whale(w, 500_000, 530_000, 4);
            long late0 = Peak(w, 500_000, 530_000), lateWater0 = 0;
            var fine = w.FineSnow; var L = fine.Layout;
            for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0 && L.AlongMm[f] >= 500_000 && L.AlongMm[f] < 530_000) lateWater0 += fine.Swe[f];
            int clock = 1;
            long finished = w.Events.Count;
            while (w.TrailPushed(0) && clock < 200) { PushPictureDump.StepHour(w); clock++; }
            int worked = Worked(w, snap) - worked0;
            long late1 = Peak(w, 500_000, 530_000), lateWater1 = 0;
            for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0 && L.AlongMm[f] >= 500_000 && L.AlongMm[f] < 530_000) lateWater1 += fine.Swe[f];
            Say($"[job] told {told / 60.0:F1} h, worked {worked / 60.0:F1} h over {clock} h of clock; the pile that came later {late0 / 25400.0:F0} in to {late1 / 25400.0:F0} in " +
                $"(its stretch holds {lateWater1 * 100 / lateWater0} % of the water it had); a push of it now would take {snap.Grooming.PushMinutes(0) / 60.0:F1} h");
            Assert.That(w.TrailPushed(0), Is.False, "the push finished");
            Assert.That(worked, Is.LessThanOrEqualTo(told + 30), "no more work than was told");
            Assert.That(worked, Is.GreaterThan(told / 2), "and about what was told");
            // (The pile settles and slumps a little by itself, SN-27; the push took none of it.)
            Assert.That(lateWater1, Is.GreaterThan(lateWater0 * 90 / 100), "the pile that arrived later was not pushed");
            Assert.That(snap.Grooming.PushMinutes(0), Is.GreaterThan(told), "it is offered as a push of its own");
        }

        /// <summary>
        /// Sidecar v18 (review round 1, G5 and D16): a game saved in the middle of a push and opened again carries on with
        /// the same job, hour for hour: the push's level, price, marks and share done are saved with the grooming, its
        /// figures with the trail snow.
        /// </summary>
        [Test]
        public void TJ05_APushSavedPartDoneCarriesOnTheSameAfterAReload()
        {
            var w = PushPictureDump.NetRun(600, groomers: 1);
            PushPictureDump.ToHour(w, 12);
            TrailSnowWorldTests.Whale(w, 300_000, 330_000, 4);
            PushPictureDump.ToHour(w, 18);
            Order(w, GroomOrder.Push, PushLevel.Medium);
            for (int h = 0; h < 5; h++) PushPictureDump.StepHour(w);
            Assert.That(w.TrailPushed(0), Is.True, "still pushing");
            byte[] saved = w.SaveState();
            var back = TrailSnowWorldTests.Reopen(saved);
            back.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, TrailSnowWorldTests.GroomedLayout(back)));
            back.JoinSnow();
            Assert.That(back.TrailPushed(0), Is.True);
            var a = new SimSnapshot(w.Pacing); var b = new SimSnapshot(back.Pacing);
            w.Write(a); back.Write(b);
            Assert.That(b.Grooming.PushMinutes(0), Is.EqualTo(a.Grooming.PushMinutes(0)), "the hours left are the saved push's");
            int hours = 0;
            while ((w.TrailPushed(0) || back.TrailPushed(0)) && hours < 200)
            {
                PushPictureDump.StepHour(w); PushPictureDump.StepHour(back); hours++;
                Assert.That(back.TrailPushed(0), Is.EqualTo(w.TrailPushed(0)), $"hour {hours}: both in Push or both done");
            }
            Assert.That(hours, Is.GreaterThan(1));
            var fa = w.FineSnow; var fb = back.FineSnow;
            int differ = 0;
            for (int f = 0; f < fa.Cells; f++) if (fa.Swe[f] != fb.Swe[f] || fa.Density[f] != fb.Density[f] || fa.Flags[f] != fb.Flags[f]) differ++;
            Say($"[job] a Medium push saved 5 h in: done {hours} h later in both; {differ} cells differ");
            Assert.That(differ, Is.Zero, "the same snow, cell for cell");
            Assert.That(back.Hash(), Is.EqualTo(w.Hash()), "and the same state");
        }

        /// <summary>
        /// Review round 2, R2-G3 (SN-22 v7): a Light push that leaves only part of the run with a line said "100 %" the
        /// moment it was chosen. The share it was told at is kept with the job: the view tells it while the trail is in
        /// Push, and after a reload.
        /// </summary>
        [Test]
        public void TJ14_APartialPushKeepsTheShareOfTheRunItWasToldAt()
        {
            var w = PushPictureDump.NetRun(60, groomers: 1);
            PushPictureDump.ToHour(w, 12);
            TrailSnowWorldTests.Whale(w, 300_000, 330_000, 4);
            PushPictureDump.StepHour(w);
            var snap = new SimSnapshot(w.Pacing);
            w.Write(snap);
            int told = snap.Grooming.PushLinePercent(0, PushLevel.Light);
            Assert.That(told, Is.InRange(1, 99), "Light leaves part of the thin run without a line");
            Order(w, GroomOrder.Push, PushLevel.Light);
            Assert.That(w.TrailPushed(0), Is.True);
            w.Write(snap);
            Assert.That(snap.Grooming.PushLinePercent(0, PushLevel.Light), Is.EqualTo(told), "in Push: the share it was told at, not 100");
            PushPictureDump.StepHour(w);
            var back = TrailSnowWorldTests.Reopen(w.SaveState());
            back.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, TrailSnowWorldTests.GroomedLayout(back)));
            back.JoinSnow();
            var b = new SimSnapshot(back.Pacing);
            back.Write(b);
            Assert.That(b.Grooming.InPush(0), Is.True);
            Assert.That(b.Grooming.PushLinePercent(0, PushLevel.Light), Is.EqualTo(told), "and after a reload");
            Assert.That(back.Hash(), Is.EqualTo(w.Hash()));
        }

        /// <summary>
        /// Review round 2, R2-G1: the push estimates were read only when the crews were planned, so with a night under
        /// way a pile the guns had just made read "nothing to move" until morning, and after a reload at night every
        /// trail read nothing. They are kept current between plans, and read at the first snapshot after a reload.
        /// </summary>
        [Test]
        public void TJ16_ThePushHoursAreCurrentAtNightAndAfterAReload()
        {
            var w = PushPictureDump.NetRun(600, groomers: 1);
            PushPictureDump.ToHour(w, 21);   // the night is planned and under way
            var snap = new SimSnapshot(w.Pacing);
            w.Write(snap);
            Assert.That(snap.Grooming.PushRefusal(0, PushLevel.High), Is.EqualTo(SimRefusal.PushNothingToMove), "no pile yet");
            // A painted pile (the paint goes through the 8 m field too, as the guns' snow does, so a reload keeps it).
            var L = w.FineSnow.Layout; int at = -1;
            for (int f = 0; f < w.FineSnow.Cells; f++)
                if (L.Owner[f] == 0 && (at < 0 || Math.Abs(L.AlongMm[f] - 300_000) + Math.Abs(L.LateralMm[f]) < Math.Abs(L.AlongMm[at] - 300_000) + Math.Abs(L.LateralMm[at]))) at = f;
            L.CentreMm(at, out long xm, out long ym);
            w.ApplyNow(SimCommand.Of(SimCommandKind.PaintSnow, 0, SnowLookSimTests.Pile(w, xm / 1000.0, ym / 1000.0, 10, 1.6)));
            w.JoinSnow();
            PushPictureDump.StepHour(w);
            w.Write(snap);
            int told = snap.Grooming.PushMinutes(0, PushLevel.High);
            Say($"[view] a pile made at 9 PM, read at 10 PM: a High push is told at {told / 60.0:F1} h");
            Assert.That(told, Is.GreaterThan(0), "the pile's push hours are told the same night");
            Assert.That(snap.Grooming.PushRefusal(0, PushLevel.High), Is.Not.EqualTo(SimRefusal.PushNothingToMove));
            PushPictureDump.ToHour(w, 2);
            w.Write(snap);
            Assert.That(snap.Grooming.InPush(0), Is.False);
            Assert.That(snap.Grooming.PushMinutes(0, PushLevel.High), Is.GreaterThan(0), "still a pile at 2 AM, told");
            var back = TrailSnowWorldTests.Reopen(w.SaveState());
            back.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, TrailSnowWorldTests.GroomedLayout(back)));
            back.JoinSnow();
            Assert.That(back.TrailBlocksReseeded, Is.Zero, "the pile came back with the save");
            var b = new SimSnapshot(back.Pacing);
            back.Write(b);
            Assert.That(b.Grooming.PushMinutes(0, PushLevel.High), Is.EqualTo(snap.Grooming.PushMinutes(0, PushLevel.High)), "and at once after a reload at 2 AM");
            Assert.That(b.Grooming.PushMinutes(0, PushLevel.High), Is.GreaterThan(0));
        }

        /// <summary>
        /// Review round 2, R2-P3 (suspected): the run's own snow level is a lower quartile of the depths about each
        /// spot, so a long unbroken bank of gun snow might be read as the run's own level and only its ends pushed. A
        /// bare run with one bank over the whole width of its upper half: a High push must bring the bank down and lay
        /// the lower half.
        /// </summary>
        [TestCase(1)]
        [TestCase(2)]
        public void TJ17_ALongUnbrokenBankOfGunSnowIsPushed(int metres)
        {
            var w = PushPictureDump.NetRun(0);
            TrailSnowWorldTests.Whale(w, 20_000, 380_000, metres);
            var fine = w.FineSnow; var L = fine.Layout;
            long floor = w.PushFloorUmOf(0), water = Water(w), before = Peak(w, 100_000, 300_000);
            bool pushed = w.PushRun(0, 0, long.MaxValue, true, out _, out _, out _, out _);
            int low = 0, laid = 0;
            for (int f = 0; f < fine.Cells; f++)
            {
                if (L.Owner[f] != 0 || L.AlongMm[f] < 420_000 || Math.Abs(L.LateralMm[f]) > 2500) continue;
                low++;
                if (fine.DepthUm(f) >= floor) laid++;
            }
            long after = Peak(w, 100_000, 300_000);
            Say($"[job] a {metres} m bank over the upper half of a bare run, High: pushed {pushed}; the bank's middle {before / 25400} in -> {after / 25400} in; {laid} of {low} centre-line cells of the lower half at the floor");
            Assert.That(pushed, Is.True, "there is snow to move");
            Assert.That(after, Is.LessThan(before * 3 / 4), "the middle of the bank gives, not only its ends");
            Assert.That(laid, Is.GreaterThan(low * 9 / 10), "the lower half gets its line");
            Assert.That(Water(w), Is.EqualTo(water));
        }

        /// <summary>The run's fleet and crew pins sent again (−1: Auto), its orders untouched.</summary>
        static void Fleet(SimWorld w, int groomers, int swingPin, int nightPin, int dayPin)
        {
            var nums = new int[groomers]; var models = new GroomerModel[groomers]; var drives = new GroomerDrive[groomers]; var tillers = new bool[groomers];
            for (int i = 0; i < groomers; i++) { nums[i] = i + 1; models[i] = GroomerModel.S800W; drives[i] = GroomerDrive.Diesel; }
            var ids = new[] { w.FineSnow.Layout.TrailId[0] };
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetGrooming, 0,
                new SimGrooming(nums, models, drives, tillers, swingPin, nightPin, dayPin, ids, new[] { GroomSetting.Autopilot }, new GroomPriority[1])));
        }

        /// <summary>
        /// Review round 2, R2-G2 (round 1's G8): a trail in Push that nobody can work stayed closed in silence, and the
        /// view's test read left-over crew counts. The planner tells it: stuck with every shift's crew pinned to none, or
        /// with no groomer; not stuck while one shift is on Auto, which crews itself for the push.
        /// </summary>
        [Test]
        public void TJ15_APushNobodyCanWorkIsToldAsStuck()
        {
            var w = PushPictureDump.NetRun(600, groomers: 1);
            PushPictureDump.ToHour(w, 12);
            TrailSnowWorldTests.Whale(w, 300_000, 330_000, 4);
            PushPictureDump.StepHour(w);
            Order(w, GroomOrder.Push, PushLevel.Light);
            var snap = new SimSnapshot(w.Pacing);
            bool Stuck() { PushPictureDump.StepHour(w); w.Write(snap); Assert.That(snap.Grooming.InPush(0), Is.True, "still in Push"); return snap.Grooming.PushStuck(0); }
            Assert.That(Stuck(), Is.False, "a groomer and Auto crews: it is worked");
            Fleet(w, 1, 0, 0, 0);
            Assert.That(Stuck(), Is.True, "every shift pinned to no crew");
            Fleet(w, 1, 0, 0, -1);
            Assert.That(Stuck(), Is.False, "the day shift on Auto crews itself for the push");
            Fleet(w, 0, -1, -1, -1);
            Assert.That(Stuck(), Is.True, "no groomer");
        }

        /// <summary>The rise of the run's deepest row (its mean depth across) over the run's median row, µm.</summary>
        static long Rise(SimWorld w)
        {
            var fine = w.FineSnow; var L = fine.Layout;
            int rows = 0;
            for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0) rows = Math.Max(rows, L.AlongMm[f] / 1000 + 1);
            var sum = new long[rows]; var n = new int[rows];
            for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0) { int r = L.AlongMm[f] / 1000; sum[r] += fine.DepthUm(f); n[r]++; }
            var mean = new System.Collections.Generic.List<long>();
            for (int r = 0; r < rows; r++) if (n[r] > 0) mean.Add(sum[r] / n[r]);
            mean.Sort();
            return mean[mean.Count - 1] - mean[mean.Count / 2];
        }

        static int Marked(SimWorld w)
        {
            var fine = w.FineSnow; int m = 0;
            for (int f = 0; f < fine.Cells; f++) if ((fine.Flags[f] & FineSnow.Pushed) != 0) m++;
            return m;
        }

        /// <summary>TJ01's run after its High push: natural snow a little over the floor on the upper 60 %, the bare rest laid by the push.</summary>
        static SimWorld LaidBesideNatural(out long floor)
        {
            var w = PushPictureDump.NetRun(356);
            var fine = w.FineSnow; var L = fine.Layout;
            const int cut = 456_000;
            floor = w.PushFloorUmOf(0);
            long natural = floor * 1170 / 1000;
            for (int f = 0; f < fine.Cells; f++)
                if (L.Owner[f] == 0 && L.AlongMm[f] < cut) fine.Swe[f] = (int)(natural * fine.Density[f] / (1000L * FineSnow.DensityOne));
            TrailSnowWorldTests.Strip(w, (along, lateral) => along >= cut);
            TrailSnowWorldTests.Whale(w, 300_000, 318_000, 5);
            Assert.That(w.PushRun(0, 0, long.MaxValue, true, out _, out _, out _, out _), Is.True);
            return w;
        }

        /// <summary>
        /// Review round 2, R2-P1: the wide nightly groom evened pushed snow by water with no floor check, so snow a push
        /// had laid beside lighter natural snow was pulled back under the floor the next night. A pushed cell gives only
        /// what it holds over the push's floor: after five nights' wide grooms no cell that stood at the floor is under it.
        /// </summary>
        [Test]
        public void TJ12_TheWideNightlyGroomNeverTakesPushedSnowUnderTheFloor()
        {
            var w = LaidBesideNatural(out long floor);
            var fine = w.FineSnow; var L = fine.Layout;
            long water = Water(w);
            var stood = new bool[fine.Cells];
            for (int f = 0; f < fine.Cells; f++) stood[f] = L.Owner[f] == 0 && fine.DepthUm(f) >= floor;
            int moved = 0;
            for (int night = 0; night < 5; night++) if (w.GroomPushedSpread(0, 0)) moved++;
            int sunk = 0;
            for (int f = 0; f < fine.Cells; f++) if (stood[f] && fine.DepthUm(f) < floor) sunk++;
            Say($"[pushed groom] five wide grooms after a High push beside lighter natural snow ({moved} moved snow): {sunk} cells that stood at the floor are under it");
            Assert.That(sunk, Is.Zero, "the nightly groom leaves a push's floor standing");
            Assert.That(Water(w), Is.EqualTo(water), "and moves water, never makes or loses it");
        }

        /// <summary>
        /// Review round 2, R2-P2 (owner 2026-12-07: natural snow keeps the local groom): the Pushed mark never went, so
        /// storm snow on a once-pushed run got the wide groom for the season. A marked cell the wide groom finds with
        /// nothing to give loses its mark; snow that then drifts onto the run is not spread wide.
        /// </summary>
        [Test]
        public void TJ13_ThePushedMarkWearsOffOnceTheSnowIsLevel()
        {
            var w = LaidBesideNatural(out _);
            Assert.That(Marked(w), Is.GreaterThan(0), "the push marks the snow it worked");
            for (int night = 0; night < 200 && w.GroomPushedSpread(0, 0); night++) { }
            w.GroomPushedSpread(0, 0);
            Say($"[pushed groom] marked cells once the wide groom has nothing more to even: {Marked(w)}");
            Assert.That(Marked(w), Is.Zero, "level snow is ordinary snow again");
            // A storm's drift on the same run: it keeps the local groom.
            TrailSnowWorldTests.Whale(w, 560_000, 580_000, 1);
            long peak = Peak(w, 560_000, 580_000);
            Assert.That(w.GroomPushedSpread(0, 0), Is.False, "nothing is spread wide");
            Assert.That(Peak(w, 560_000, 580_000), Is.EqualTo(peak), "the drift stands for the local groom");
        }

        /// <summary>A whale on a run groomed every night by two groomers, in December; with <paramref name="push"/> a Light push of it,
        /// chosen at 6 PM and worked to its end. Then the mornings go by: the rise at the start and after each of five nights.</summary>
        static long[] RiseOverFiveNights(int metres, bool push, out SimWorld w)
        {
            w = PushPictureDump.DecemberRun(2);
            PushPictureDump.ToHour(w, 12);
            TrailSnowWorldTests.Whale(w, 300_000, 330_000, metres);
            PushPictureDump.ToHour(w, 18);
            if (push)
            {
                Order(w, GroomOrder.Push, PushLevel.Light);
                Assert.That(w.TrailPushed(0), Is.True, "the Light push is taken");
                int clock = 0;
                while (w.TrailPushed(0) && clock < 200) { PushPictureDump.StepHour(w); clock++; }
                Assert.That(w.TrailPushed(0), Is.False, "the push finished");
            }
            var rise = new long[6];
            rise[0] = Rise(w);
            for (int night = 1; night <= 5; night++) { PushPictureDump.ToHour(w, 9); rise[night] = Rise(w); }
            return rise;
        }

        static string Inches(long[] rise)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < rise.Length; i++) sb.Append(i == 0 ? "" : ", ").Append((rise[i] / 25400.0).ToString("F0", System.Globalization.CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        /// <summary>
        /// SN-23 v9 (owner 2026-12-07: "A light push should turn a pile or whale into a gentle rise ... nightly grooming
        /// will slowly even this out"; two weeks of real life = five game nights, TM-07): the rise a Light push leaves
        /// comes down night after night under the nightly groom, to well under half by the fifth morning.
        /// </summary>
        [Test]
        public void TJ06_TheNightlyGroomEvensTheRiseALightPushLeaves()
        {
            long[] rise = RiseOverFiveNights(4, push: true, out var w);
            Say($"[pushed groom] the rise after a Light push of a 13 ft whale, then five mornings: {Inches(rise)} in");
            // (The night the push ends the run has had its job: one a trail a night, SN-22 v6. The grooms start the next.)
            Assert.That(rise[2], Is.LessThan(rise[0] * 3 / 4), "well down after the first groom");
            Assert.That(rise[3], Is.LessThan(rise[2]), "lower again after the next");
            Assert.That(rise[5], Is.LessThan(rise[3]), "and after the fifth night");
            Assert.That(rise[5], Is.LessThan(rise[0] * 2 / 5), "under two fifths of the rise by the fifth morning");
            Assert.That(Marked(w), Is.GreaterThan(0), "the pushed snow keeps its mark");
        }

        /// <summary>
        /// Bug Bash 2, BB55 (review round 1, M1; owner 2026-12-10): the gentle rise a Light push leaves is snow the push has
        /// worked, so it is no pile: the run offers no second push for it, at any level, and the nightly groom evens it
        /// (TJ06). A raw pile beside it that nobody pushed still offers its push.
        /// </summary>
        [Test]
        public void BB55_TheRiseALightPushLeavesOffersNoSecondPush()
        {
            var w = PushPictureDump.DecemberRun(2);
            PushPictureDump.ToHour(w, 12);
            TrailSnowWorldTests.Whale(w, 300_000, 330_000, 4);
            PushPictureDump.ToHour(w, 18);
            w.PushRun(0, 0, long.MaxValue, false, out long first, out _, out _);
            Order(w, GroomOrder.Push, PushLevel.Light);
            int clock = 0;
            while (w.TrailPushed(0) && clock < 200) { PushPictureDump.StepHour(w); clock++; }
            Assert.That(w.TrailPushed(0), Is.False, "the push finished");
            long rise = Rise(w);
            bool again = w.PushRun(0, 0, long.MaxValue, false, out long cost, out _, out _);
            Say($"[BB55] a Light push of a 13 ft whale ({first / 1e6:F0} m³·haul) leaves a {rise / 25400.0:F0} in rise, {Marked(w)} cells marked pushed; a second push offered {again} ({cost / 1e6:F0} m³·haul)");
            Assert.That(rise, Is.GreaterThan(w.Pacing.PushPileRiseMm * 1000L), "a rise over the pile height is left");
            // (The guns ran all the while: their new snow just past the edge is a pile of its own, a small one.)
            Assert.That(cost, Is.LessThan(first / 10), "the worked rise offers no second push: what is offered is the guns' new snow");
            // A raw pile up the run, which the Light push's reach did not touch, still does.
            TrailSnowWorldTests.Whale(w, 600_000, 620_000, 3);
            Assert.That(w.PushRun(0, 0, long.MaxValue, false, out _, out _, out _), Is.True, "a raw pile still offers its push");
        }

        /// <summary>
        /// Bug Bash 2, BB58 (review round 1, M6; owner 2026-12-10): the nightly till evens water, so where light and dense
        /// snow lie side by side at one depth the dense snow was given the mean's water and stood under the 12 in floor it
        /// was worked at. Now no cell a till works ends under the floor, every µm of water stays, and the snow still evens.
        /// </summary>
        [Test]
        public void BB58_ATillNeverTakesTheSnowItWorksUnderTheFloor()
        {
            var w = TrailSnowWorldTests.World(600, TrailSnowWorldTests.Layout(TrailSnowWorldTests.Run(11, 150_000, neverGroom: true)));
            w.JoinSnow();
            var fine = w.FineSnow; var L = fine.Layout;
            long floor = w.Pacing.GroomMinDepthMm * 1000L, depth = floor + 25_400;   // 13 in
            for (int f = 0; f < fine.Cells; f++)
            {
                if (L.Owner[f] != 0) continue;
                int kg = (L.AlongMm[f] / 10_000) % 2 == 0 ? 100 : 450;   // light and dense snow by turns, 10 m each
                fine.Density[f] = (ushort)(kg * FineSnow.DensityOne);
                fine.Swe[f] = (int)(depth * kg / 1000);
            }
            long water = Water(w);
            int under = 0, worked = 0;
            long spreadBefore = Spread(w);
            for (int night = 0; night < 5; night++)
            {
                Assert.That(w.GroomTrail(0, GroomStrength.Light(w.Pacing)), Is.True);
                for (int f = 0; f < fine.Cells; f++)
                {
                    if (L.Owner[f] != 0 || (fine.Flags[f] & FineSnow.GroomMask) == 0) continue;
                    if (night == 0) worked++;
                    if (fine.DepthUm(f) < floor) under++;
                }
            }
            Say($"[BB58] light and dense snow at 13 in: {worked} cells worked, {under} under the floor after five tills; water spread {spreadBefore} -> {Spread(w)} µm");
            Assert.That(worked, Is.GreaterThan(0));
            Assert.That(under, Is.Zero, "no worked cell under the floor");
            Assert.That(Water(w), Is.EqualTo(water), "every µm of water stays");
            Assert.That(Spread(w), Is.LessThan(spreadBefore), "and the water still evens");
        }

        static long Spread(SimWorld w)
        {
            var fine = w.FineSnow; long lo = long.MaxValue, hi = 0;
            for (int f = 0; f < fine.Cells; f++) if (fine.Layout.Owner[f] == 0 && fine.Swe[f] > 0) { lo = Math.Min(lo, fine.Swe[f]); hi = Math.Max(hi, fine.Swe[f]); }
            return hi - lo;
        }

        /// <summary>
        /// Bug Bash 2, BB58 (review round 1, M7 and M8; owner 2026-12-10: accepted, pinned so neither gets worse): a Light
        /// push on a run that narrows from 60 m to 24 m, then a week of the game's nights (passes side by side, each its
        /// own band, then the wide spread on pushed snow). Pinned: the steepest change of a row's mean depth over 100 ft
        /// (M8: review round 1 measured 12 in against 8 in for one pass the whole width; since the wide spread on pushed
        /// snow, 13.1 in either way, 2026-12-10) and the largest step a row in the run's last 100 ft (M7, round 1: about
        /// 2 in; 0.0 in on this run).
        /// </summary>
        [Test]
        public void BB58_ANarrowingRunAndItsRoundEndAfterAWeekOfNights()
        {
            long Steepest(int bands, out long endStep)
            {
                var w = TrailSnowWorldTests.World(600, TrailSnowWorldTests.Layout(PushPictureDump.TaperedRun(11)));
                w.JoinSnow();
                TrailSnowWorldTests.Whale(w, 300_000, 330_000, 4);
                w.PushRun(0, 0, long.MaxValue, true, out _, out _, out _, out _, w.PushReachMm(PushLevel.Light));
                var s = GroomStrength.Light(w.Pacing);
                for (int night = 0; night < 7; night++)
                {
                    for (int b = 0; b < bands; b++) w.GroomTrail(0, s, -1, -1, b * (1_000_000 / bands), b == bands - 1 ? int.MaxValue : (b + 1) * (1_000_000 / bands));
                    w.GroomPushedSpread(0, 0);
                }
                var fine = w.FineSnow; var L = fine.Layout;
                int rows = 0;
                for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0) rows = Math.Max(rows, L.AlongMm[f] / 1000 + 1);
                var sum = new long[rows]; var n = new int[rows];
                for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0) { int r = L.AlongMm[f] / 1000; sum[r] += fine.DepthUm(f); n[r]++; }
                var mean = new long[rows];
                for (int r = 0; r < rows; r++) mean[r] = n[r] > 0 ? sum[r] / n[r] : -1;
                long steep = 0;
                for (int r = 0; r + 30 < rows; r++) if (mean[r] >= 0 && mean[r + 30] >= 0) steep = Math.Max(steep, Math.Abs(mean[r + 30] - mean[r]));
                // M7: the largest one-row step in the last 30 m (the round end).
                endStep = 0;
                for (int r = Math.Max(1, rows - 30); r < rows; r++) if (mean[r] >= 0 && mean[r - 1] >= 0) endStep = Math.Max(endStep, Math.Abs(mean[r] - mean[r - 1]));
                return steep;
            }
            long whole = Steepest(1, out long endWhole), banded = Steepest(3, out long endBanded);
            Say($"[BB58] narrowing run after a week: steepest over 100 ft {banded / 25400.0:F1} in in three passes, {whole / 25400.0:F1} in in one; round end step {endBanded / 25400.0:F1} in ({endWhole / 25400.0:F1} in)");
            Assert.That(banded, Is.LessThanOrEqualTo(14 * 25_400), "M8: no steeper than 14 in over 100 ft");
            Assert.That(endBanded, Is.LessThanOrEqualTo(3 * 25_400), "M7: the round end's step stays under 3 in");
        }

        /// <summary>
        /// Owner 2026-12-07: the nightly groom is wide only on snow a push has worked. A raw pile nobody pushed keeps the
        /// local groom (15 ft, SN-23 v2), so it still stands after five nights and still needs its push; no cell is marked.
        /// </summary>
        [Test]
        public void TJ07_ARawPileNobodyPushedKeepsTheLocalGroom()
        {
            long[] rise = RiseOverFiveNights(2, push: false, out var w);
            Say($"[pushed groom] a raw 6.5 ft pile nobody pushed, then five mornings: {Inches(rise)} in");
            Assert.That(Marked(w), Is.Zero, "no push, no mark");
            Assert.That(rise[5], Is.GreaterThan(rise[0] * 9 / 10), "the pile still stands: it needs a push");
        }

        /// <summary>
        /// Review round 1, M2: a pushed rise deeper than the till's limit (10 ft) stood for good, because the groom would
        /// not work a cell that deep. Snow a push has worked is groomed at any depth, so that rise comes down too.
        /// </summary>
        [Test]
        public void TJ08_APushedRiseOverTheTillsLimitIsStillWorked()
        {
            long[] rise = RiseOverFiveNights(8, push: true, out var w);
            Say($"[pushed groom] the rise after a Light push of a 26 ft whale, then five mornings: {Inches(rise)} in (the till's limit is {w.Pacing.GroomMaxDepthMm / 25.4:F0} in)");
            Assert.That(rise[0], Is.GreaterThan(w.Pacing.GroomMaxDepthMm * 1000L), "the rise starts over the till's limit");
            Assert.That(rise[5], Is.LessThan(rise[0] / 2), "and still comes down, to under half");
        }

        /// <summary>
        /// GO-14 v5 (owner 2026-12-07: the hours of every level before choosing; review round 1, D3, D12, G11): the view
        /// tells, for each level, the hours a push would take and whether the game would take it, as the snow lies. A
        /// thin run with one big pile: Light is told as leaving part of the run without a line (and is taken, SN-22 v7),
        /// High is offered, as the orders then go. In
        /// Push the view tells the level and what is left; when the push is done its event says snow was moved and the
        /// minutes it was told at, and the estimates are read again.
        /// </summary>
        [Test]
        public void TJ09_TheViewTellsEveryLevelsHoursAndWhetherItWouldBeTaken()
        {
            var w = PushPictureDump.NetRun(600, groomers: 1);
            var snap = new SimSnapshot(w.Pacing);
            PushPictureDump.ToHour(w, 12);
            PushPictureDump.StepHour(w);
            w.Write(snap);
            var v = snap.Grooming;
            foreach (PushLevel level in new[] { PushLevel.High, PushLevel.Medium, PushLevel.Light })
            {
                Assert.That(v.PushMinutes(0, level), Is.Zero, $"{level}: no pile, no hours");
                Assert.That(v.PushRefusal(0, level), Is.EqualTo(SimRefusal.PushNothingToMove));
            }
            TrailSnowWorldTests.Whale(w, 300_000, 330_000, 4);
            PushPictureDump.StepHour(w);   // the hour's plan reads the snow as it lies
            w.Write(snap);
            int light = v.PushMinutes(0, PushLevel.Light), medium = v.PushMinutes(0, PushLevel.Medium), high = v.PushMinutes(0, PushLevel.High);
            Say($"[view] a 13 ft whale on a covered run: Light {light / 60.0:F1} h, Medium {medium / 60.0:F1} h, High {high / 60.0:F1} h; " +
                $"a line down {v.PushLinePercent(0, PushLevel.Light)} %, {v.PushLinePercent(0, PushLevel.Medium)} %, {v.PushLinePercent(0, PushLevel.High)} % of the run; green {v.PushGreen(0)}");
            Assert.That(light, Is.GreaterThan(0));
            Assert.That(medium, Is.GreaterThan(light), "Medium takes the snow farther than Light");
            Assert.That(high, Is.GreaterThan(medium), "and High farther still");
            foreach (PushLevel level in new[] { PushLevel.High, PushLevel.Medium, PushLevel.Light })
                Assert.That(v.PushRefusal(0, level), Is.EqualTo(SimRefusal.None), $"{level} would be taken: the run has its line");
            Assert.That(v.PushGreen(0), Is.True, "the whale is an hour old: a push now would be of snow still curing (SN-27)");
            Assert.That(v.InPush(0), Is.False);

            Order(w, GroomOrder.Push, PushLevel.Medium);
            w.Write(snap);
            Assert.That(v.InPush(0), Is.True);
            Assert.That(v.PushLevelOf(0), Is.EqualTo(PushLevel.Medium));
            Assert.That(v.PushMinutes(0), Is.EqualTo(medium).Within(15), "what it was told before choosing");
            Assert.That(v.PushRefusal(0, PushLevel.Medium), Is.EqualTo(SimRefusal.NoChange));
            Assert.That(v.PushStuck(0), Is.False, "a groomer can work it");
            long seq = w.Events.Count;
            int clock = 0, before = v.PushMinutes(0);
            while (w.TrailPushed(0) && clock < 100) { PushPictureDump.StepHour(w); clock++; }
            long value = -1;
            for (long q = seq; q < w.Events.Count; q++) if (w.Events.TryGet(q, out var e) && e.Type == SimEventType.PushFinished) value = e.Value;
            Assert.That(value & 1, Is.EqualTo(1), "the push finished and says snow was moved");
            Assert.That(value >> 1, Is.EqualTo(before).Within(15), "and the minutes it was told at");
            w.Write(snap);
            Assert.That(v.InPush(0), Is.False);
            Assert.That(v.PushMinutes(0, PushLevel.Medium), Is.LessThan(medium), "the estimates are read again from the snow as it now lies");

            // A thin run (2.4 in) with one big pile: Light's reach leaves no line down the run, High lays one.
            var thin = PushPictureDump.NetRun(60, groomers: 1);
            PushPictureDump.ToHour(thin, 12);
            TrailSnowWorldTests.Whale(thin, 300_000, 330_000, 4);
            PushPictureDump.StepHour(thin);
            var ts = new SimSnapshot(thin.Pacing);
            thin.Write(ts);
            Say($"[view] the same whale on a thin run: a line down {ts.Grooming.PushLinePercent(0, PushLevel.Light)} % (Light), " +
                $"{ts.Grooming.PushLinePercent(0, PushLevel.Medium)} % (Medium), {ts.Grooming.PushLinePercent(0, PushLevel.High)} % (High) of the run");
            Assert.That(ts.Grooming.PushRefusal(0, PushLevel.Light), Is.EqualTo(SimRefusal.None), "SN-22 v7: Light works what it reaches");
            Assert.That(ts.Grooming.PushLinePercent(0, PushLevel.Light), Is.InRange(1, 99), "and the view tells how much of the run gets a line");
            Assert.That(ts.Grooming.PushRefusal(0, PushLevel.High), Is.EqualTo(SimRefusal.None));
            long at = thin.Events.Count;
            Order(thin, GroomOrder.Push, PushLevel.Light);
            Assert.That(Refused(thin, at), Is.EqualTo(SimRefusal.None), "and the order goes as the view said");
            at = thin.Events.Count;
            Order(thin, GroomOrder.Push, PushLevel.High);
            Assert.That(Refused(thin, at), Is.EqualTo(SimRefusal.None));

            // Review round 1, P12 (not asserted: a timing): the three levels' estimates for one trail.
            var clockMs = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 50; i++) w.PushEstimates(0, w.Pacing.GroomWinchGrade);
            double withPile = clockMs.Elapsed.TotalMilliseconds / 50;
            var bare = PushPictureDump.NetRun(600, groomers: 1); PushPictureDump.ToHour(bare, 12); PushPictureDump.StepHour(bare);
            clockMs.Restart();
            for (int i = 0; i < 50; i++) bare.PushEstimates(0, bare.Pacing.GroomWinchGrade);
            Say($"[view] three levels' estimates for a run of {w.FineSnow.Cells} fine cells: {withPile:F2} ms with piles on it, {clockMs.Elapsed.TotalMilliseconds / 50:F2} ms with none");
        }

        /// <summary>
        /// Bug Bash 2, BB42 (review round 2, G5): two trails side by side, 2 m apart, pushed at the same time, might share
        /// their edge cells, so one job's kept figures could write over or clear the other's. They don't: no cell is held
        /// by both jobs (parallel, crossing and touching runs), and the two pushes worked hour slice by hour slice in turn
        /// leave the snow exactly as each worked to its end alone, one after the other.
        /// </summary>
        [Test]
        public void BB42_TwoTrailsPushedAtOnceKeepTheirOwnJobs()
        {
            var probe = TrailSnowWorldTests.World(356, null, design: GuestFixture.OneDouble());
            var cases = new (string name, Func<SimWorld, TrailSnowInput[]> runs)[]
            {
                ("side by side, 2 m apart", w =>
                {
                    var a = TrailSnowWorldTests.Line(w, 30_000, new PointMm(-16_000, 380_000), new PointMm(-16_000, -380_000));
                    var b = TrailSnowWorldTests.Line(w, 30_000, new PointMm(16_000, 380_000), new PointMm(16_000, -380_000)); b.Id = 999;
                    return new[] { a, b };
                }),
                ("touching", w =>
                {
                    var a = TrailSnowWorldTests.Line(w, 30_000, new PointMm(-15_000, 380_000), new PointMm(-15_000, -380_000));
                    var b = TrailSnowWorldTests.Line(w, 30_000, new PointMm(15_000, 380_000), new PointMm(15_000, -380_000)); b.Id = 999;
                    return new[] { a, b };
                }),
                ("crossed", w =>
                {
                    var a = TrailSnowWorldTests.Line(w, 30_000, new PointMm(0, 380_000), new PointMm(0, -380_000));
                    var b = TrailSnowWorldTests.Line(w, 30_000, new PointMm(-300_000, 0), new PointMm(300_000, 10_000)); b.Id = 999;
                    return new[] { a, b };
                }),
            };
            foreach (var (name, runs) in cases)
            {
                SimWorld Make()
                {
                    var w = TrailSnowWorldTests.LineWorld(356, runs(probe));
                    var L = w.FineSnow.Layout;
                    // A whale over both runs and the strip between them.
                    TrailSnowWorldTests.Whale(w, 0, 0, 4, f => Math.Abs(L.AlongMm[f] - 100_000) < 15_000 || L.Owner[f] < 0 && f % 7 == 0);
                    return w;
                }
                var both = Make();
                Assert.That(both.PushCellsHeldTwice(), Is.EqualTo(0), $"{name}: no cell is held by both jobs");
                var alone = Make();
                long water = Water(both);
                // At once: an hour's slice of each in turn, until neither has anything left.
                const long slice = 2_000_000_000;
                bool going = true;
                for (int i = 0; i < 500 && going; i++)
                {
                    going = false;
                    for (int t = 0; t < 2; t++) going |= both.PushRun(t, 0, slice, true, out _, out _, out _);
                }
                // One after the other, each to its end.
                for (int t = 0; t < 2; t++) alone.PushRun(t, 0, long.MaxValue, true, out _, out _, out _);
                var before = Make();
                int moved = 0, pushed0 = 0, pushed1 = 0;
                for (int f = 0; f < both.FineSnow.Cells; f++)
                {
                    if (both.FineSnow.Swe[f] != alone.FineSnow.Swe[f]) moved++;
                    if (both.FineSnow.Swe[f] == before.FineSnow.Swe[f]) continue;
                    if (both.FineSnow.Layout.Owner[f] == 0) pushed0++;
                    if (both.FineSnow.Layout.Owner[f] == 1) pushed1++;
                }
                Say($"[BB42] {name}: {both.FineSnow.Cells} cells, {pushed0} + {pushed1} pushed, {moved} differ between at-once and one-by-one");
                Assert.That(pushed0 > 0 && pushed1 > 0, Is.True, $"{name}: both pushes moved snow");
                Assert.That(Water(both), Is.EqualTo(water), $"{name}: every µm of water stays");
                Assert.That(moved, Is.EqualTo(0), $"{name}: the same snow, cell for cell, as each pushed alone");
            }
        }

        /// <summary>
        /// Review round 1, P13: a row another trail's cells split in two has its ribbon in the unbroken stretch at the
        /// centre line, not in two halves either side of the gap; a row in one piece keeps its centre-out order.
        /// </summary>
        [Test]
        public void TJ10_ASplitRowsRibbonIsOneUnbrokenStretch()
        {
            // Cells 0..9 of a row, 1 m apart across, the centre line between cells 4 and 5 ...
            var lat = new int[10];
            for (int c = 0; c < 10; c++) lat[c] = -4500 + c * 1000;
            var rest = new int[10];
            var whole = new[] { 5, 4, 6, 3, 7, 2, 8, 1, 9, 0 };   // centre-out
            var same = (int[])whole.Clone();
            Assert.That(SimWorld.RibbonStretch(lat, same, 0, 10, 4000, rest), Is.EqualTo(10), "one piece: the whole row");
            Assert.That(same, Is.EqualTo(whole), "and its order stands");
            // ... and the same row with another trail's cells where 1 to 5 were: cell 0 alone on the left, 6 to 9 on the right.
            var split = new[] { 6, 7, 8, 0, 9 };   // centre-out: 1.5 m, 2.5 m, 3.5 m, 4.5 m (left), 4.5 m (right)
            Assert.That(SimWorld.RibbonStretch(lat, split, 0, 5, 4000, rest), Is.EqualTo(4), "the right-hand stretch: four cells");
            Assert.That(split, Is.EqualTo(new[] { 6, 7, 8, 9, 0 }), "the stretch first, the cell across the gap after it");
        }
    }
}
