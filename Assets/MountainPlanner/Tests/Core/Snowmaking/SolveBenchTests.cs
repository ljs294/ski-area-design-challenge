using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using NUnit.Framework;

namespace MountainPlanner.Tests.Snowmaking
{
    /// <summary>BG-03: <see cref="SolveBench"/>'s 500 guns on about 200 pipes solve in 20 ms or less, the SG-07 re-solves included.</summary>
    public sealed class SolveBenchTests
    {
        [Test]
        public void FiveHundredGunsSolveWithinBudget()
        {
            SolveBench.Build();   // JIT
            var compileWatch = Stopwatch.StartNew();
            var b = SolveBench.Build();
            compileWatch.Stop();
            var g = b.Graph;
            Assert.That(g.Guns.Length, Is.EqualTo(SolveBench.Guns));
            Assert.That(b.Network.Pipes.Count, Is.GreaterThanOrEqualTo(200));
            var asks = b.Asks();

            // Warm-up, then the median of seven cold solves (a fresh solver each: ordering, factor, stages).
            new SnowSolve(g).Run(asks, b.Level);
            var cold = new List<double>();
            SnowSolve s = null;
            for (int run = 0; run < 7; run++)
            {
                var w = Stopwatch.StartNew();
                s = new SnowSolve(g);
                bool ok = s.Run(asks, b.Level);
                w.Stop();
                Assert.That(ok, Is.True);
                cold.Add(w.Elapsed.TotalMilliseconds);
            }
            int coldResolves = s.Resolves, coldSteps = s.TotalIterations, coldRunning = s.GunStates.Count(x => x == GunState.Running);

            // Warm: a gun switched off, solved again from the last answer (the tools' live preview).
            var warm = new List<double>();
            for (int run = 0; run < 7; run++)
            {
                asks[run].Wanted = false;
                var w = Stopwatch.StartNew();
                bool ok = s.Run(asks, b.Level);
                w.Stop();
                Assert.That(ok, Is.True);
                warm.Add(w.Elapsed.TotalMilliseconds);
            }
            double coldMs = Median(cold), warmMs = Median(warm);
            TestContext.Progress.WriteLine(
                $"BENCH snow solve: {g.NodeCount} nodes, {g.LinkCount} links, {b.Network.Pipes.Count} pipes, {SolveBench.Guns} guns; cold {coldRunning} running, " +
                $"{coldResolves} re-solves, {coldSteps} Newton steps; warm {s.Resolves} re-solves, {s.TotalIterations} steps: build {compileWatch.Elapsed.TotalMilliseconds:F1} ms, " +
                $"cold {coldMs:F2} ms, warm {warmMs:F2} ms");
            Assert.That(coldResolves, Is.GreaterThan(0), "the bench should exercise SG-07's re-solves");
            Assert.That(coldMs, Is.LessThanOrEqualTo(SolveBench.BudgetMs), "BG-03: 500 guns cold within 20 ms");
        }

        /// <summary>
        /// BG-03 with boosters (BB131): three boosters half way up the looped grid. The compile places the one-way valves
        /// across the grid at their height; no water circles (the ponds send what the guns draw); and a cold solve is
        /// still inside the budget. The same network without the valves is solved beside it for the record.
        /// </summary>
        [Test, Parallelizable(ParallelScope.None)]
        public void BoostersOnTheLoopedGridSolveInsideTheBudget()
        {
            SolveBench.Build(boosters: true);   // JIT
            var watch = Stopwatch.StartNew();
            var b = SolveBench.Build(boosters: true);
            watch.Stop();
            var g = b.Graph;
            var asks = b.Asks();
            Assert.That(g.OneWayCount, Is.EqualTo(SolveBench.Columns - SolveBench.BoosterColumns.Length), "a valve on every other main at the boosters' height");
            Assert.That(g.Diagnostics.Any(d => d.Code == 24), Is.False);

            (double ms, SnowSolve s) Cold(HydraulicGraph graph)
            {
                new SnowSolve(graph).Run(asks, b.Level);
                var times = new List<double>();
                SnowSolve last = null;
                for (int run = 0; run < 7; run++)
                {
                    var w = Stopwatch.StartNew();
                    last = new SnowSolve(graph);
                    bool ok = last.Run(asks, b.Level);
                    w.Stop();
                    Assert.That(ok, Is.True);
                    times.Add(w.Elapsed.TotalMilliseconds);
                }
                return (Median(times), last);
            }
            double Drawn(SnowSolve s)
            {
                double q = 0;
                for (int k = 0; k < s.Graph.LinkCount; k++) if (s.Graph.LinkKind[k] == HLinkKind.Intake) q += s.Solver.Q[k];
                return q;
            }
            double Through(SnowSolve s)
            {
                double q = 0;
                for (int k = 0; k < s.Graph.LinkCount; k++) if (s.Graph.LinkKind[k] == HLinkKind.Pump && s.Graph.Pump[k].Hp == PumpSpec.Booster.Hp) q += s.Solver.Q[k];
                return q;
            }
            var (ms, with) = Cold(g);
            var open = SolveBench.Build(boosters: true, oneWay: OneWayRule.Off).Graph;
            var (msOpen, without) = Cold(open);
            int Running(SnowSolve s) => s.GunStates.Count(x => x == GunState.Running);
            TestContext.Progress.WriteLine(
                $"BENCH snow solve, boosters: {g.NodeCount} nodes, {g.LinkCount} links, {g.OneWayCount} one-way valves, build {watch.Elapsed.TotalMilliseconds:F1} ms; " +
                $"with valves: cold {ms:F2} ms, {with.Resolves} re-solves, {with.TotalIterations} Newton steps, {Running(with)} running, {Through(with):F0} gpm through the boosters of {with.DemandGpm:F0} asked; " +
                $"without: cold {msOpen:F2} ms, {without.Resolves} re-solves, {without.TotalIterations} steps, {Running(without)} running, {Through(without):F0} gpm through the boosters of {without.DemandGpm:F0} asked");
            Assert.That(Drawn(with), Is.EqualTo(with.DemandGpm).Within(0.5), "the ponds send what the guns draw");
            Assert.That(Through(with), Is.LessThanOrEqualTo(with.DemandGpm + 0.5), "no water goes round through a booster twice");
            Assert.That(Running(with), Is.GreaterThanOrEqualTo(Running(without)), "the valves cost no gun");
            Assert.That(ms, Is.LessThanOrEqualTo(SolveBench.BudgetMs), "BG-03: 500 guns and three boosters cold within 20 ms");
        }

        static double Median(List<double> xs)
        {
            var a = xs.OrderBy(x => x).ToArray();
            return a[a.Length / 2];
        }
    }
}
