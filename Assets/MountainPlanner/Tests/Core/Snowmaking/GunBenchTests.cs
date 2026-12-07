using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Domain.Water;
using MountainPlanner.Simulation;
using MountainPlanner.Domain.Snow;
using NUnit.Framework;

namespace MountainPlanner.Tests.Snowmaking
{
    /// <summary>
    /// BG-04's bench (task 4.16 commit 4): 500 guns making snow in a real <see cref="SimWorld"/>, the guns' hour timed in
    /// parts. It reports; the budget's wording waits for the owner, so it asserts only that the guns ran and snow landed.
    /// The small mountain (1 km) with ten groomed runs 2,500 ft long, a pump house on the lake under each, a 12 in line
    /// up each run and 50 twenty-foot sticks along it every 50 ft, set On and aimed onto the run.
    /// </summary>
    public sealed class GunBenchTests
    {
        const int Runs = 10, GunsARun = 50, Guns = Runs * GunsARun;
        const long Hour = SimWorld.HourMs;
        static readonly Pacing P = Pacing.Default;
        const ulong LakeId = WaterSourceTests.LakeId;

        static void Say(string line) { TestContext.Progress.WriteLine(line); TestContext.Out.WriteLine(line); }

        /// <summary>Run r's centre line, mm east of the middle: −405 m to +405 m, 90 m apart.</summary>
        static int RunX(int r) => -405_000 + r * 90_000;

        static SimSnowNetwork Net()
        {
            var n = new SnowNet { GroundFt = (x, y) => 6499 }.Water(LakeId, 6500);
            for (int r = 0; r < Runs; r++)
            {
                // The line runs 60 ft west of the run's centre (the run is 98 ft wide): a stick aimed east lands on it.
                double x = RunX(r) / 304.8 - 60;
                var house = n.House(x, -1320, LakeId, new PumpSpec(SolveBench.BenchHp, 850, 600, true), SolveBench.BenchCfm);
                var line = n.Pipe(house, n.Node(SnowNodeKind.Junction, x, 1260), 12);
                for (int k = 0; k < GunsARun; k++)
                    n.Gun(n.Tap(SnowNodeKind.Hydrant, line, x, -1225 + k * 50), GunOverride.On, GunModel.Stick20, 9_000);
            }
            return new SimSnowNetwork(n.Compile(Domain.Design.SnowRules.BuryMm));
        }

        [Test, Explicit("A timing run (BG-04), about a minute: run it by name"), Category("Report")]
        public void FiveHundredGunsMakeSnow_Timed()
        {
            var w = TrailSnowWorldTests.World(0, null);
            var t = WaterSourceTests.Table();
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetWaterBodies, 0, t));
            // One source that never runs low in the night: the lake, 2,000 times its area (500 guns draw about 1.4M gal an hour).
            int lake = t.IndexOf(LakeId);
            var big = new WaterSource(LakeId, WaterBodyKind.Lake, lake, 1_981_200, StageCurve.Prism(t[lake].AreaSquareMetres * 2000L, 30L * 304_800), 0, 0, true, false);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetWaterSources, 0, new WaterSources(new[] { big }, t.Width, t.Depth, null)));
            SnowFieldTests.RunTo(w, 1, 15, P.IdleTickFactor);
            const int W = TrailSnowWorldTests.W, D = TrailSnowWorldTests.D;
            var mm = new ushort[W * D];
            for (int c = 0; c < mm.Length; c++) mm[c] = 300;   // snowy ground: a foot of settled snow
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetSnowpack, 0, new SimSnowpack(W, D, 0, 0, W, D, mm)));
            var runs = new TrailSnowInput[Runs];
            for (int r = 0; r < Runs; r++) runs[r] = TrailSnowWorldTests.Run((ulong)(11 + r), RunX(r), neverGroom: false);
            var layout = TrailSnowWorldTests.Layout(runs);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, layout));
            TrailSnowWorldTests.Groomers(w, layout);
            var net = Net();
            Assert.That(net.Graph.Guns.Length, Is.EqualTo(Guns));
            GunSnowTests.Send(w, net);

            // The marks: each part's time is the gap that ends at its mark.
            var parts = new Dictionary<int, List<double>>();
            long last = 0; int lastMark = -1, marksThisTick = 0;
            double TicksToMs(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
            w.GunBenchMark = id =>
            {
                long now = Stopwatch.GetTimestamp();
                marksThisTick++;
                bool start = id == 0 || id == 10;
                if (!start && lastMark >= 0)
                {
                    if (!parts.TryGetValue(id, out var list)) parts[id] = list = new List<double>();
                    list.Add(TicksToMs(now - last));
                }
                last = now; lastMark = id;
            };

            // Fourteen face hours of a January night, a tick at a time: the first two hours are the warm-up.
            var plain = new List<double>(); var landTick = new List<double>(); var drawTick = new List<double>();
            var landWhole = new List<double>(); var drawWhole = new List<double>();
            var running = new List<int>(); var fineCells = new List<int>(); var cells = new List<int>();
            long begin = w.FaceMs, until = begin + 14 * Hour, landedBefore = w.GunWater.Landed;
            long landStart = 0, drawStart = 0;
            var inner = w.GunBenchMark;
            w.GunBenchMark = id =>
            {
                if (id == 0) landStart = Stopwatch.GetTimestamp();
                if (id == 10) drawStart = Stopwatch.GetTimestamp();
                inner(id);
                if (id == 8 && w.FaceMs - begin >= 2 * Hour) landWhole.Add(TicksToMs(Stopwatch.GetTimestamp() - landStart));
                if (id == 13 && w.FaceMs - begin >= 2 * Hour) drawWhole.Add(TicksToMs(Stopwatch.GetTimestamp() - drawStart));
            };
            int hoursAll500 = 0;
            while (w.FaceMs < until)
            {
                marksThisTick = 0;
                long t0 = Stopwatch.GetTimestamp();
                w.Step(1);
                double ms = TicksToMs(Stopwatch.GetTimestamp() - t0);
                bool warm = w.FaceMs - begin >= 2 * Hour;
                if (marksThisTick == 0) { if (warm) plain.Add(ms); continue; }
                if (lastMark == 13)
                {
                    int run = w.SnowSolution.GunStates.Count(x => x == GunState.Running);
                    running.Add(run);
                    if (run == Guns) hoursAll500++;
                    if (warm) drawTick.Add(ms);
                }
                else if (lastMark == 8 || lastMark == 1)
                {
                    fineCells.Add(w.GunLandFineCells); cells.Add(w.GunLandCells);
                    if (warm) landTick.Add(ms);
                }
            }
            w.GunBenchMark = null;
            long landed = w.GunWater.Landed - landedBefore;
            var st = GunStencil.Build(GunCatalog.Spec(GunModel.Stick20), 9_000);

            Say($"BENCH gun snow: {Guns} guns on {Runs} runs, {layout.FineCells:N0} fine cells in the layout; a stencil is {st.Count} cells; " +
                $"running each hour {string.Join(" ", running)}; a landing touches {Med(fineCells)} fine and {Med(cells)} 8 m cells; " +
                $"landed {landed / 1e6:N0} m3 of water in 14 h; CPU count {Environment.ProcessorCount}");
            Say($"BENCH gun snow, the hour's draw (MakeSnow): whole {Line(drawWhole)}; asks {Line(parts, 11)}; DrawForGuns {Line(parts, 12)}; ledger and figures {Line(parts, 13)}");
            Say($"BENCH gun snow, the landing (LandGunSnow): whole {Line(landWhole)}; laying the stencils {Line(parts, 1)}; fine density {Line(parts, 2)}; " +
                $"fine slump and roll-up {Line(parts, 3)}; 8 m density {Line(parts, 4)}; 8 m slump {Line(parts, 5)}; refresh {Line(parts, 7)}; fine due {Line(parts, 8)}");
            Say($"BENCH gun snow, whole ticks: the tick with the hour's solve and draw {Line(drawTick)}; the tick with the landing {Line(landTick)}; " +
                $"an ordinary tick between them: mean {(plain.Count > 0 ? plain.Average() : 0):F4} ms, median {Med(plain):F4} ms, max {(plain.Count > 0 ? plain.Max() : 0):F3} ms over {plain.Count:N0} ticks");

            if (parts.TryGetValue(3, out var slump)) Say($"BENCH gun snow, the fine slump hour by hour (ms): {string.Join(" ", slump.Select(x => x.ToString("F0")))}");
            if (parts.TryGetValue(1, out var lay)) Say($"BENCH gun snow, laying the stencils hour by hour (ms): {string.Join(" ", lay.Select(x => x.ToString("F2")))}");
            Assert.That(running.Max(), Is.GreaterThanOrEqualTo(Guns * 9 / 10), "the bench should have (nearly) every gun running");
            Assert.That(landed, Is.GreaterThan(0), "snow landed");
            Assert.That(w.GunWater.Balance, Is.Zero, "SM-06");
            Say($"BENCH gun snow: hours with all {Guns} running: {hoursAll500} of {running.Count}");
        }

        static string Line(Dictionary<int, List<double>> parts, int id) => parts.TryGetValue(id, out var l) ? Line(Warm(l)) : "not reached";
        /// <summary>Drops the first two (warm-up) samples of a part.</summary>
        static List<double> Warm(List<double> l) => l.Count > 4 ? l.Skip(2).ToList() : l;
        static string Line(List<double> l) => l.Count == 0 ? "none" : $"median {Med(l):F3} ms, max {l.Max():F3} ms (n {l.Count})";
        static double Med(List<double> xs) { if (xs.Count == 0) return 0; var a = xs.OrderBy(x => x).ToArray(); return a[a.Length / 2]; }
        static int Med(List<int> xs) { if (xs.Count == 0) return 0; var a = xs.OrderBy(x => x).ToArray(); return a[a.Length / 2]; }
    }
}
