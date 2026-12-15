using System;
using System.Globalization;
using System.Threading;
using MountainPlanner.Simulation;
using NUnit.Framework;

namespace MountainPlanner.Tests
{
    /// <summary>
    /// Task 4.37, review round 1, finding P1: the push's rounding-remainder loop went round the pile's first rows for ever
    /// when they could not cover the remainder. Every push run here is tried on its own thread, so a run that never comes
    /// back fails the test instead of hanging the suite.
    /// </summary>
    public sealed class PushLoopTests
    {
        static SimWorld Make()
        {
            var w = TrailSnowWorldTests.World(60, TrailSnowWorldTests.Layout(TrailSnowWorldTests.Run(11, 150_000, neverGroom: false)));
            w.JoinSnow();
            return w;
        }

        /// <summary>Whether a push run of trail 0 came back within <paramref name="ms"/>; its result in <paramref name="moved"/>.</summary>
        static bool Returns(SimWorld w, bool apply, int reachMm, int ms, out bool moved)
        {
            bool back = false, any = false; Exception err = null;
            var thread = new Thread(() =>
            {
                try { any = w.PushRun(0, 0, long.MaxValue, apply, out _, out _, out _, out _, reachMm); } catch (Exception e) { err = e; }
                back = true;
            }) { IsBackground = true };
            thread.Start();
            bool joined = thread.Join(ms);
            moved = any;
            if (err != null) Assert.Fail("the push run threw " + err.GetType().Name + ": " + err.Message);
            return joined && back;
        }

        static long Water(SimWorld w)
        {
            long sum = 0;
            var fine = w.FineSnow;
            for (int f = 0; f < fine.Cells; f++) sum += fine.Swe[f];
            return sum;
        }

        // The piles' rows: each a cell standing 400 mm over the run, plus these µm of water (so the shares never divide
        // evenly), and how many cells of one row lie nearly bare (one: less than the piles hold, so each row gives a
        // share and the rounding leaves a remainder; many: more than they hold, so every row gives all it has).
        [TestCase(new[] { 5, 4, 4 }, 1)]
        [TestCase(new[] { 4, 5, 4, 4 }, 2)]
        [TestCase(new[] { 7, 7, 7, 7, 7 }, 3)]
        [TestCase(new[] { 1, 1, 1, 1, 1, 1 }, 1)]
        [TestCase(new[] { 9, 1, 1, 1 }, 6)]
        public void TP10_TheRemainderIsHandedOutAndTheRunEnds(int[] over, int thin)
        {
            foreach (bool apply in new[] { false, true })
            {
                var w = Make();
                var fine = w.FineSnow; var L = fine.Layout;
                long lay = w.PushFloorUmOf(0) * SimWorld.PushDepthPermille / 1000;
                int layW = (int)(lay * w.Pacing.GroomedDensity / 1000);
                // A pile is snow standing more than Pacing.PushPileRiseMm over the run's own (SN-23 v9): 400 mm here.
                int pileW = (int)(400_000L * w.Pacing.GroomedDensity / 1000);
                Assert.That(400, Is.GreaterThan(Pacing.Default.PushPileRiseMm));
                for (int f = 0; f < fine.Cells; f++)
                    if (L.Owner[f] == 0) { fine.Swe[f] = layW; fine.Density[f] = (ushort)(w.Pacing.GroomedDensity * FineSnow.DensityOne); }
                // A row's cells, the nearest the centre line first.
                int[] Row(int row)
                {
                    var list = new System.Collections.Generic.List<int>();
                    for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0 && L.AlongMm[f] / 1000 == row) list.Add(f);
                    list.Sort((a, b) => { int c = Math.Abs(L.LateralMm[a]).CompareTo(Math.Abs(L.LateralMm[b])); return c != 0 ? c : a.CompareTo(b); });
                    return list.ToArray();
                }
                const int R = 300;
                int[] low = Row(R);
                Assert.That(low.Length, Is.GreaterThanOrEqualTo(thin));
                for (int c = 0; c < thin; c++) fine.Swe[low[c]] = 1;
                long piles = 0, need = (long)thin * (layW - 1);
                for (int i = 0; i < over.Length; i++) { fine.Swe[Row(R + 1 + i)[0]] = layW + pileW + over[i]; piles += pileW + over[i]; }
                long before = Water(w);
                Assert.That(Returns(w, apply, 0, 10_000, out bool moved), Is.True, $"the push run (apply {apply}) never came back");
                Assert.That(moved, Is.True, "there were piles and cells short of snow");
                Assert.That(Water(w), Is.EqualTo(before), "a push moves water, it makes none");
                if (!apply) continue;
                Assert.That(w.PushLeft, Is.False, "the whole job was done");
                long got = 0;
                for (int c = 0; c < thin; c++) got += fine.Swe[low[c]] - 1;
                if (piles >= need) for (int c = 0; c < thin; c++) Assert.That(fine.Swe[low[c]], Is.GreaterThanOrEqualTo(layW), "every short cell got all it needed, remainder included");
                else Assert.That(got, Is.EqualTo(piles), "the piles gave all they had, to the last µm");
                for (int i = 0; i < over.Length; i++)
                    Assert.That(fine.Swe[Row(R + 1 + i)[0]], Is.GreaterThanOrEqualTo(layW), "no pile gave more than it stood over the run");
            }
        }

        /// <summary>The review's random run (the same generator, so the four states that hung are among them: numbers 23,687,
        /// 32,799, 98,604 and 116,512): every made-up run's dry push comes back.
        /// Bug Bash 2, BB99: 120,000 runs take about ten minutes on CI (Release) and over an hour in a local Debug build, with
        /// no test finishing meanwhile, so a local filter that takes in this fixture trips `--blame-hang` and names whatever
        /// else is in flight (GQ05 on Dec 9: it was never hung). Locally, add `&amp;TestCategory!=Heavy` as CI's fast tier
        /// does, or set P1_TRIALS; the progress line every 10,000 runs shows it is working.</summary>
        [Test, Category("Heavy")]
        public void TP11_EveryMadeUpRunsPushComesBack()
        {
            var w = Make();
            ulong seed = 0x9E3779B97F4A7C15UL;
            ulong Next() { seed ^= seed << 13; seed ^= seed >> 7; seed ^= seed << 17; return seed; }
            int Below(int n) => (int)(Next() % (ulong)Math.Max(1, n));
            var levels = new[] { PushLevel.Light, PushLevel.Medium, PushLevel.High };
            int limit = int.Parse(Environment.GetEnvironmentVariable("P1_TRIALS") ?? "120000", CultureInfo.InvariantCulture);
            int movedRuns = 0;
            for (int trial = 0; trial < limit; trial++)
            {
                var fine = w.FineSnow; var L = fine.Layout;
                long lay = w.PushFloorUmOf(0) * SimWorld.PushDepthPermille / 1000;
                int layW = (int)(lay * w.Pacing.GroomedDensity / 1000);
                ushort groomed = (ushort)(w.Pacing.GroomedDensity * FineSnow.DensityOne);
                // 0: a thin run, any depth under the push depth; 1: just under the push depth, crumbs; 2: just over it, crumbs; 3: nearly bare.
                int kind = Below(4);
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
                if (!Returns(w, false, reach, 5000, out bool moved))
                    Assert.Fail($"made-up run {trial}: the dry push never came back (kind {kind}, {piles} piles, reach {reach} mm)");
                if (moved) movedRuns++;
                if ((trial + 1) % 10_000 == 0) TestContext.Progress.WriteLine($"[TP11] {trial + 1:N0} of {limit:N0} made-up runs came back");
            }
            Assert.That(movedRuns, Is.GreaterThan(limit / 4), "the made-up runs are mostly ones with snow to move");
        }
    }
}
