using System;
using System.Collections.Generic;
using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using NUnit.Framework;

namespace MountainPlanner.Tests.Snowmaking
{
    /// <summary>
    /// Task 4.15: the job around the solve (HY-07, HY-08, SG-06, SG-07) and HY-09's diagnostics, one test each (1–20). Wet
    /// bulbs are tenths of a degree F: 100 is 10 °F (stage 4, 48 gpm, 16 cfm), 200 is 20 °F (stage 2, 28 gpm, 56 cfm).
    /// </summary>
    public sealed class SnowSolveTests
    {
        const ulong Pond = 0x40, Lake = 0x20;
        const int Cold = 100, Mild = 200, Warm = 320;

        /// <summary>A pump house on a pond at 0 ft feeding a straight 8 in line with <paramref name="hydrants"/> hydrants 100 ft apart.</summary>
        static (SnowNet n, SnowNode house, SnowPipe line, List<SnowNode> hydrants) Line(int hydrants, int diameter = 8, PumpSpec? pump = null, int cfm = SnowRules.DefaultCompressorCfm)
        {
            var n = new SnowNet().Water(Pond, 0);
            var house = n.House(0, 0, Pond, pump ?? PumpSpec.House, cfm);
            var end = n.Node(SnowNodeKind.Junction, 100 * (hydrants + 1), 0);
            var line = n.Pipe(house, end, diameter);
            var hs = new List<SnowNode>();
            for (int i = 1; i <= hydrants; i++) hs.Add(n.Tap(SnowNodeKind.Hydrant, line, 100 * i, 0));
            foreach (var h in hs) n.Gun(h);
            return (n, house, line, hs);
        }

        static SnowSolve Run(SnowNet n, int wetBulb, out bool ok)
        {
            var g = n.Compile();
            var s = new SnowSolve(g);
            ok = s.Run(SnowNet.Asks(g, wetBulb), n.Level);
            return s;
        }

        static bool Has(SnowSolve s, int code) => s.Diagnostics.Any(d => d.Code == code);

        [Test]
        public void TwentyGunsRunOnOneHouse()
        {
            var (n, _, _, _) = Line(20);
            var s = Run(n, Cold, out bool ok);
            Assert.That(ok, Is.True);
            Assert.That(s.GunStates, Is.All.EqualTo(GunState.Running));
            Assert.That(s.DemandGpm, Is.EqualTo(20 * 58), "step 5 of the 20 ft stick's six at 10 °F");
            Assert.That(s.GunPsi.Min(), Is.GreaterThan(GunCatalog.Spec(GunModel.Stick20).MinPsi));
            Assert.That(s.AirDrawn[0], Is.EqualTo(20 * 8), "8 cfm at every step");
        }

        /// <summary>
        /// SG-07 / HY-08: a 4 in line 2,100 ft long can't hold 200 psi for twenty stage-5 guns. Guns shed, the furthest (lowest
        /// pressure) first, in at most ten re-solves, until every gun still running has 200 psi.
        /// </summary>
        [Test]
        public void ShortGunsShedFurthestFirst()
        {
            var (n, _, _, hs) = Line(20, diameter: 4, pump: new PumpSpec(1000, 850, 300, true));
            var s = Run(n, 50, out bool ok);
            Assert.That(ok, Is.True);
            int running = s.GunStates.Count(x => x == GunState.Running), shed = s.GunStates.Count(x => x == GunState.Waiting);
            Assert.That(running, Is.GreaterThan(0));
            Assert.That(shed, Is.GreaterThan(0));
            Assert.That(s.Resolves, Is.LessThanOrEqualTo(SnowSolve.DefaultMaxResolves));
            for (int i = 0; i < s.GunStates.Length; i++)
                if (s.GunStates[i] == GunState.Running) Assert.That(s.GunPsi[i], Is.GreaterThanOrEqualTo(GunCatalog.Spec(GunModel.Stick20).MinPsi - 1e-6));
            // The guns shed are the far ones: every running gun is nearer the house than every shed one.
            var g = s.Graph;
            double nearestShed = Enumerable.Range(0, g.Guns.Length).Where(i => s.GunStates[i] == GunState.Waiting).Min(i => g.FromWaterFt[g.GunNode[i]]);
            double furthestRun = Enumerable.Range(0, g.Guns.Length).Where(i => s.GunStates[i] == GunState.Running).Max(i => g.FromWaterFt[g.GunNode[i]]);
            Assert.That(furthestRun, Is.LessThan(nearestShed));
            Assert.That(Has(s, 12), Is.False, "SG-07 v2 (BB122): each would run alone, so they wait; none is a problem");
        }

        /// <summary>SG-06 v2: a 100 cfm compressor runs twelve guns at 8 cfm (SG-01 v2); the rest drop for air (HY-09 18).</summary>
        [Test]
        public void AirLimitsTheGuns()
        {
            var (n, _, _, _) = Line(20, cfm: 100);
            var s = Run(n, Mild, out bool ok);
            Assert.That(ok, Is.True);
            Assert.That(s.GunStates.Count(x => x == GunState.Running), Is.EqualTo(12));
            Assert.That(s.GunStates.Count(x => x == GunState.ShortOfAir), Is.EqualTo(8));
            Assert.That(s.AirDrawn[0], Is.EqualTo(12 * 8));
            Assert.That(Has(s, 18), Is.True);
        }

        /// <summary>HY-07: a pump that would push the line over its 1,000 psi class throttles to it.</summary>
        [Test]
        public void PumpThrottlesAtTheClass()
        {
            var (n, _, _, _) = Line(2, pump: new PumpSpec(2000, 850, 1400, true));
            var s = Run(n, Cold, out bool ok);
            Assert.That(ok, Is.True);
            var g = s.Graph;
            for (int i = 0; i < g.NodeCount; i++)
                if (g.Unknown[i] >= 0) Assert.That(s.Solver.Psi(i), Is.LessThanOrEqualTo(SnowSolve.DefaultPipeClassPsi + 1));
            Assert.That(s.PumpStates.Contains(PumpState.Throttled), Is.True);
            Assert.That(Has(s, 13), Is.True);
        }

        // ---------------- HY-09, one test per diagnostic ----------------

        [Test]
        public void D01_NoSource()
        {
            var n = new SnowNet();
            var intake = n.Node(SnowNodeKind.Intake, 0, 0, 0x99);   // a pond the design no longer has
            var h = n.Node(SnowNodeKind.Hydrant, 100, 0);
            n.Pipe(intake, h, 8);
            n.Gun(h);
            Assert.That(n.Compile().Diagnostics.Any(d => d.Code == 1), Is.True);
        }

        [Test]
        public void D02_GunNotOnAHydrant()
        {
            var (n, _, _, _) = Line(1);
            n.Guns.Add(new SnowGun(n.Id(), GunModel.Ground, SnowNet.Ft(500, 500), SnowId.None, 0, GunOverride.On));
            var s = Run(n, Cold, out _);
            Assert.That(Has(s, 2), Is.True);
            Assert.That(s.GunStates.Last(), Is.EqualTo(GunState.NoWater));
        }

        [Test]
        public void D03_HydrantOnNoPipe()
        {
            var (n, _, _, _) = Line(1);
            var lone = n.Node(SnowNodeKind.Hydrant, 900, 900);
            n.Gun(lone);
            Assert.That(n.Compile().Diagnostics.Any(d => d.Code == 3), Is.True);
        }

        [Test]
        public void D04_NoRoute()
        {
            var (n, _, _, _) = Line(1);
            var a = n.Node(SnowNodeKind.Junction, 0, 900);
            var b = n.Node(SnowNodeKind.Hydrant, 300, 900);
            n.Pipe(a, b, 8);
            n.Gun(b);
            var s = Run(n, Cold, out _);
            Assert.That(Has(s, 4), Is.True);
            Assert.That(s.GunStates.Last(), Is.EqualTo(GunState.NoWater));
        }

        /// <summary>HY-09 5 and 6 (a pump end with no direction; a pump without an inlet and an outlet) are made impossible: a pump is
        /// a tap on one pipe, so it always has two sides and a direction, and nothing else may end on it.</summary>
        [Test]
        public void D05_D06_PumpsAlwaysHaveTwoSidesAndADirection()
        {
            var doc = DesignDocument.Empty(1);
            var line = new AddSnowPipe(0, "", 8, new[] { SnowNet.Ft(0, 0), SnowNet.Ft(1000, 0) }, SnowEnd.Free(SnowNet.Ft(0, 0)), SnowEnd.Free(SnowNet.Ft(1000, 0)));
            doc = line.Apply(doc).Document;
            var pipe = doc.Snow.Pipes[0];
            doc = new AddSnowTap(0, SnowNodeKind.Pump, pipe.Id, SnowNet.Ft(500, 0)).Apply(doc).Document;
            var pump = doc.Snow.Nodes.Single(x => x.Kind == SnowNodeKind.Pump);
            var onPump = new AddSnowPipe(0, "", 8, new[] { pump.At, SnowNet.Ft(500, 500) }, SnowEnd.OnNode(pump), SnowEnd.Free(SnowNet.Ft(500, 500))).Apply(doc);
            Assert.That(onPump.Accepted, Is.False);
            Assert.That(onPump.Reason, Does.Contain("not to a pump"));
        }

        [Test]
        public void D07_PumpFacesAway()
        {
            var n = new SnowNet().Water(Pond, 0);
            var intake = n.Node(SnowNodeKind.Intake, 0, 0, Pond);
            var h = n.Node(SnowNodeKind.Hydrant, 1000, 0);
            var line = n.Pipe(intake, h, 8);
            n.Tap(SnowNodeKind.Pump, line, 500, 0, forward: false, pump: PumpSpec.Booster);
            n.Gun(h);
            var g = n.Compile();
            Assert.That(g.Diagnostics.Any(d => d.Code == 7), Is.True);
        }

        [Test]
        public void D08_UnresolvedElevation()
        {
            var (n, _, _, _) = Line(1);
            var g = HydraulicGraph.Compile(n.Network(), new NoGround(), 0, 25_000, s => 0);
            Assert.That(g.Diagnostics.Any(d => d.Code == 8), Is.True);
        }

        [Test]
        public void D09_BadPumpRefused()
        {
            Assert.That(SnowRules.PumpProblem(new PumpSpec(0, 850, 300, true)), Is.Not.Null);
            Assert.That(SnowRules.PumpProblem(new PumpSpec(100, 0, 300, true)), Is.Not.Null);
            Assert.That(SnowRules.PumpProblem(new PumpSpec(100, 1200, 300, true)), Is.Not.Null);
            Assert.That(SnowRules.PumpProblem(PumpSpec.House), Is.Null);
        }

        /// <summary>HY-09 10: a network no solution satisfies (a gun's demand behind a closed valve, held at full) fails and says so,
        /// without throwing. Here forced by a demand far beyond any pipe: the line search stalls.</summary>
        [Test]
        public void D10_NotConverged()
        {
            var n = new SnowNet().Water(Pond, 0);
            var intake = n.Node(SnowNodeKind.Intake, 0, 0, Pond);
            var h = n.Node(SnowNodeKind.Hydrant, 1000, 0);
            n.Pipe(intake, h, 4);
            var g = n.Compile();
            var s = n.Solver(g);
            s.AddDemand(g.NodeOf(h.Id), 1e12);
            Assert.That(s.Solve(false), Is.False);
        }

        [Test]
        public void D11_PumpNoForwardFlow()
        {
            // A booster pushing toward a pond that stands far above what it can add: its check valve shuts.
            const ulong High = 0x41;
            var n = new SnowNet().Water(Pond, 0).Water(High, 2000);
            var house = n.House(0, 0, Pond, PumpSpec.House);
            var h = n.Node(SnowNodeKind.Hydrant, 500, 0);
            var outlet = n.Node(SnowNodeKind.Outlet, 1500, 0, High);
            n.Pipe(house, h, 8);
            var up = n.Pipe(h, outlet, 8);
            n.Tap(SnowNodeKind.Pump, up, 1000, 0, forward: true, pump: new PumpSpec(50, 850, 50, true));
            n.Gun(h);
            var s = Run(n, Cold, out bool ok);
            Assert.That(ok, Is.True);
            Assert.That(Has(s, 11), Is.True);
        }

        [Test]
        public void D12_ShortOfPressure()
        {
            // SG-07 v2 (BB122): a gun short even with every other gun off is a problem; guns off for their turn aren't.
            Assert.That(Has(RunShort(), 12), Is.False, "the 4 in line's far guns wait their turn");
            var n = new SnowNet().Water(Pond, 0);
            var house = n.House(0, 0, Pond, new PumpSpec(1000, 850, 300, true));
            var h = n.Node(SnowNodeKind.Hydrant, 2000, 0);
            n.Pipe(house, h, 8);
            n.Gun(h);
            n.GroundFt = (x, y) => x > 1500 ? 900 : 0;   // the hydrant stands above what the house can push to
            var s = Run(n, 50, out _);
            Assert.That(s.GunStates[0], Is.EqualTo(GunState.ShortOfPressure));
            Assert.That(Has(s, 12), Is.True);
        }

        /// <summary>
        /// SG-07 v2 (BB122, owner 2026-12-20): short of water, trails take turns. Twenty guns on a 4 in line, the near ten on
        /// trail 1 and the far ten on trail 2, can't all run. At the same priority the higher trail waits and trail 1 runs
        /// whole; when trail 2 has run tonight it keeps its turn and trail 1 waits instead. Every gun off is Waiting (each
        /// could run with the others off), so nothing is listed as a problem.
        /// </summary>
        [Test]
        public void BB122_TrailsTakeTurnsAndARunningTrailKeepsItsTurn()
        {
            var (n, _, _, _) = Line(20, diameter: 4, pump: new PumpSpec(1000, 850, 300, true));
            var g = n.Compile();
            GunAsk[] Asks(bool farRanTonight)
            {
                var a = SnowNet.Asks(g, 50);
                for (int i = 0; i < a.Length; i++)
                {
                    bool far = g.FromWaterFt[g.GunNode[i]] > 1050;
                    a[i].Trail = far ? 2 : 1;
                    a[i].TrailRanTonight = far && farRanTonight;
                }
                return a;
            }
            int Count(SnowSolve s, GunAsk[] a, int trail, GunState state) =>
                Enumerable.Range(0, g.Guns.Length).Count(i => a[i].Trail == trail && s.GunStates[i] == state);

            var asks = Asks(false);
            var s1 = new SnowSolve(g);
            Assert.That(s1.Run(asks, n.Level), Is.True);
            Assert.That(Count(s1, asks, 1, GunState.Running), Is.EqualTo(10), "trail 1 runs whole");
            Assert.That(Count(s1, asks, 2, GunState.Waiting), Is.GreaterThan(0), "trail 2 waits its turn");
            Assert.That(s1.GunStates.Count(x => x == GunState.ShortOfPressure), Is.EqualTo(0));
            Assert.That(Has(s1, 12), Is.False);
            for (int i = 0; i < g.Guns.Length; i++)
                if (s1.GunStates[i] == GunState.Running) Assert.That(s1.GunPsi[i], Is.GreaterThanOrEqualTo(s1.MinPsiOf(i) - 1e-6));

            var kept = Asks(true);
            var s2 = new SnowSolve(g);
            Assert.That(s2.Run(kept, n.Level), Is.True);
            Assert.That(Count(s2, kept, 2, GunState.Running), Is.GreaterThan(Count(s1, asks, 2, GunState.Running)), "trail 2 keeps its turn");
            Assert.That(Count(s2, kept, 1, GunState.Waiting), Is.GreaterThan(0), "trail 1 waits for it");
            Assert.That(s2.GunStates.Count(x => x == GunState.ShortOfPressure), Is.EqualTo(0));
            for (int i = 0; i < g.Guns.Length; i++)
                if (s2.GunStates[i] == GunState.Running) Assert.That(s2.GunPsi[i], Is.GreaterThanOrEqualTo(s2.MinPsiOf(i) - 1e-6));
            TestContext.Out.WriteLine($"trail 1 running {Count(s1, asks, 1, GunState.Running)}/{Count(s2, kept, 1, GunState.Running)}, trail 2 running {Count(s1, asks, 2, GunState.Running)}/{Count(s2, kept, 2, GunState.Running)}");
        }

        static SnowSolve RunShort()
        {
            var (n, _, _, _) = Line(20, diameter: 4, pump: new PumpSpec(1000, 850, 300, true));
            return Run(n, 50, out _);
        }

        [Test]
        public void D13_OverClass()
        {
            var (n, _, _, _) = Line(2, pump: new PumpSpec(2000, 850, 1400, true));
            Assert.That(Has(Run(n, Cold, out _), 13), Is.True);
        }

        [Test]
        public void D14_VelocityHigh()
        {
            // Twenty stage-5 guns (1,160 gpm) down a 4 in line run at about 30 ft/s near the house.
            var (n, _, _, _) = Line(20, diameter: 4);
            var s = Run(n, 50, out _);
            Assert.That(Has(s, 14), Is.True);
        }

        [Test]
        public void D15_AirLock()
        {
            // A 300 psi house (693 ft of head) pushing over a 900 ft ridge 1,000 ft out to a hydrant back at 0 ft beyond it: the
            // ridge's high point stands above the hydraulic grade, so the pipe there would be below atmospheric pressure.
            var n = new SnowNet().Water(Pond, 0);
            var house = n.House(0, 0, Pond, new PumpSpec(1000, 850, 300, true));
            var h = n.Node(SnowNodeKind.Hydrant, 2000, 0);
            n.Pipe(house, h, 8);
            n.Gun(h);
            n.GroundFt = (x, y) => Math.Max(0, 900 - Math.Abs(x - 1000) * 1.5);
            var s = Run(n, Cold, out _);
            Assert.That(Has(s, 15), Is.True);
        }

        [Test]
        public void D16_SourceAtMinimumPool()
        {
            var (n, _, _, _) = Line(2);
            n.Floors[Pond] = true;
            var s = Run(n, Cold, out _);
            Assert.That(Has(s, 16), Is.True);
            Assert.That(s.GunStates, Is.All.EqualTo(GunState.SourceLow), "task 4.16: a dry source is its own reason, not a closed valve");
        }

        [Test]
        public void D17_LakeAtDrawdownLimit()
        {
            var n = new SnowNet().Water(Lake, 0);
            var house = n.House(0, 0, Lake, PumpSpec.House);
            var h = n.Node(SnowNodeKind.Hydrant, 200, 0);
            n.Pipe(house, h, 8);
            n.Gun(h);
            var g = n.Compile();
            var s = new SnowSolve(g);
            s.Run(SnowNet.Asks(g, Cold), src => new SourceLevel(0, false, false, true));
            Assert.That(s.Diagnostics.Any(d => d.Code == 17), Is.True);
            Assert.That(s.GunStates, Is.All.EqualTo(GunState.SourceLow));
        }

        [Test]
        public void D18_ShortOfAir() => Assert.That(Has(Run(Line(20, cfm: 100).n, Mild, out _), 18), Is.True);

        [Test]
        public void D19_ValveIsolates()
        {
            var (n, _, line, _) = Line(2);
            int i = n.Pipes.IndexOf(line);
            n.Pipes[i] = line.WithValves(true, false);
            var s = Run(n, Cold, out _);
            Assert.That(Has(s, 19), Is.True);
            Assert.That(s.GunStates, Is.All.EqualTo(GunState.NoWater));
        }

        [Test]
        public void D20_ForcedOnWhileTooWarm()
        {
            var (n, _, _, _) = Line(2);
            var s = Run(n, Warm, out _);
            Assert.That(Has(s, 20), Is.True);
            Assert.That(s.GunStates, Is.All.EqualTo(GunState.RunningWarm));
            Assert.That(s.DemandGpm, Is.EqualTo(2 * 12), "the 20 ft stick's first step");
        }

        /// <summary>SG-01: Auto guns above 28 °F wet bulb take nothing (only forced ones run warm).</summary>
        [Test]
        public void AutoGunsWaitWhenTooWarm()
        {
            var (n, _, _, _) = Line(2);
            for (int i = 0; i < n.Guns.Count; i++) n.Guns[i] = n.Guns[i].WithOverride(GunOverride.Auto);
            var g = n.Compile();
            var asks = SnowNet.Asks(g, Warm);
            for (int i = 0; i < asks.Length; i++) asks[i].Wanted = true;
            var s = new SnowSolve(g);
            s.Run(asks, n.Level);
            Assert.That(s.GunStates, Is.All.EqualTo(GunState.TooWarm));
            Assert.That(s.DemandGpm, Is.Zero);
        }

        /// <summary>
        /// Finding F7 (owner 2026-12-02: "Making a branch snowmaking water line is impossible"): a branch joins another
        /// line's junction or hydrant, and lines compile in ID order (a keyed hash), so the branch comes before its host
        /// about half the time. The compile used to throw then; a tap's node is now made by whichever line needs it first.
        /// </summary>
        [TestCase(true)]
        [TestCase(false)]
        public void ABranchCompilesWhicheverLineComesFirst(bool branchesFirst)
        {
            var n = new SnowNet().Water(Pond, 0);
            SnowId early1 = n.Id(), early2 = n.Id();   // IDs below every later one
            var house = n.House(0, 0, Pond, PumpSpec.House);
            var end = n.Node(SnowNodeKind.Junction, 600, 0);
            var host = n.Pipe(house, end, 8);
            var tee = n.Tap(SnowNodeKind.Junction, host, 200, 0);
            var hydrant = n.Tap(SnowNodeKind.Hydrant, host, 400, 0);
            var a = n.Node(SnowNodeKind.Hydrant, 200, 300);
            var b = n.Node(SnowNodeKind.Hydrant, 400, 300);
            // One branch leaves the mid-line junction; the other ends on the hydrant.
            n.Pipes.Add(new SnowPipe(branchesFirst ? early1 : n.Id(), "", 6, new List<PointMm> { tee.At, a.At }, tee.Id, a.Id));
            n.Pipes.Add(new SnowPipe(branchesFirst ? early2 : n.Id(), "", 6, new List<PointMm> { b.At, hydrant.At }, b.Id, hydrant.Id));
            n.Gun(a); n.Gun(b); n.Gun(hydrant);
            Assert.That(n.Network().Pipes[0].Id == host.Id, Is.EqualTo(!branchesFirst), "the order under test");
            var s = Run(n, Cold, out bool ok);
            Assert.That(ok, Is.True);
            Assert.That(Has(s, 23) || Has(s, 4), Is.False, "no line left unjoined, no gun without a route");
            Assert.That(s.GunStates, Is.All.EqualTo(GunState.Running), "water reaches both branches' guns");
        }

        /// <summary>The same network gives the same pressures whichever way its IDs sort (F7).</summary>
        [Test]
        public void ABranchSolvesTheSameInEitherOrder()
        {
            double[] Psi(bool first)
            {
                var n = new SnowNet().Water(Pond, 0);
                SnowId early = n.Id();
                var house = n.House(0, 0, Pond, PumpSpec.House);
                var end = n.Node(SnowNodeKind.Junction, 600, 0);
                var host = n.Pipe(house, end, 8);
                var tee = n.Tap(SnowNodeKind.Junction, host, 200, 0);
                var a = n.Node(SnowNodeKind.Hydrant, 200, 300);
                n.Pipes.Add(new SnowPipe(first ? early : n.Id(), "", 6, new List<PointMm> { tee.At, a.At }, tee.Id, a.Id));
                n.Gun(a);
                var s = Run(n, Cold, out bool ok);
                Assert.That(ok, Is.True);
                return s.GunPsi.Select(p => Math.Round(p, 3)).ToArray();
            }
            Assert.That(Psi(true), Is.EqualTo(Psi(false)));
        }

        // ---------------- Bug Bash 2, the boosters' loop (2026-12-15) ----------------

        /// <summary>
        /// A pump house, a trunk to a junction, and two lines from that junction to a second one: "Direct" with a booster
        /// on it and "Round" beside it. The booster's water can run down Round back to its own inlet.
        /// </summary>
        static (SnowNet n, SnowNode booster, SnowPipe direct, SnowPipe round, SnowNode far) Looped(bool boosterOn = true, bool farOn = false)
        {
            var n = new SnowNet().Water(Pond, 0);
            var house = n.House(0, 0, Pond, PumpSpec.House);
            var j1 = n.Node(SnowNodeKind.Junction, 1000, 0);
            var j2 = n.Node(SnowNodeKind.Junction, 2000, 0);
            var far = n.Node(SnowNodeKind.Hydrant, 3000, 0);
            n.Pipes.Add(n.Pipe(house, j1, 12).WithName("Trunk")); n.Pipes.RemoveAt(n.Pipes.Count - 2);
            n.Pipes.Add(n.Pipe(j1, j2, 8).WithName("Direct")); n.Pipes.RemoveAt(n.Pipes.Count - 2);
            var direct = n.Pipes[n.Pipes.Count - 1];
            n.Pipes.Add(n.Pipe(j1, j2, 8, (1500, 500)).WithName("Round")); n.Pipes.RemoveAt(n.Pipes.Count - 2);
            var round = n.Pipes[n.Pipes.Count - 1];
            n.Pipes.Add(n.Pipe(j2, far, 8).WithName("Top")); n.Pipes.RemoveAt(n.Pipes.Count - 2);
            var booster = n.Tap(SnowNodeKind.Pump, direct, 1500, 0, forward: true, pump: PumpSpec.Booster.WithOn(boosterOn));
            n.Gun(far, farOn ? GunOverride.On : GunOverride.Off);
            return (n, booster, direct, round, far);
        }

        static int PumpLinkOf(HydraulicGraph g, SnowId node)
        {
            for (int k = 0; k < g.LinkCount; k++) if (g.LinkKind[k] == HLinkKind.Pump && g.LinkDesign[k] == node) return k;
            return -1;
        }

        /// <summary>HY-09 24: a pump whose water runs round a loop to its own inlet is named, with the lines and a valve that ends it.</summary>
        [Test]
        public void D24_PumpOnALoop()
        {
            // With no one-way valves (the solve before HY-06 v3): what the valves are for.
            var (n, booster, direct, round, _) = Looped();
            var g = n.Compile(oneWay: OneWayRule.Off);
            var d = g.Diagnostics.Single(x => x.Code == 24);
            Assert.That(d.On, Is.EqualTo(booster.Id));
            Assert.That(d.IsWarning, Is.True);
            Assert.That(d.Text, Does.Contain("Direct").And.Contain("Round"));
            Assert.That(d.Text, Does.Not.Contain("Trunk").And.Not.Contain("Top"), "only the lines of the loop");
            Assert.That(d.Other, Is.EqualTo(round.Id), "Direct's first end would leave the pump no inlet");

            // Round the loop it is at its power limit with every gun off and adds a fraction of its 300 psi.
            var s = new SnowSolve(g);
            Assert.That(s.Run(SnowNet.Asks(g, Cold), n.Level), Is.True);
            int k = PumpLinkOf(g, booster.Id);
            double adds = (s.Solver.H[g.B[k]] - s.Solver.H[g.A[k]]) / HydraulicGraph.FtPerPsi;
            Assert.That(s.PumpStates[k], Is.EqualTo(PumpState.PowerLimited));
            Assert.That(adds, Is.LessThan(PumpSpec.Booster.BoostPsi * 0.75));

            // The valve it names, closed: no loop, nothing cut off, and the pump holds its setpoint.
            int at = n.Pipes.IndexOf(round);
            n.Pipes[at] = round.WithValves(round.FromClosed || d.OtherFrom, round.ToClosed || !d.OtherFrom);
            g = n.Compile(oneWay: OneWayRule.Off);
            Assert.That(g.Diagnostics.Any(x => x.Code == 24 || x.Code == 19 || x.Code == 7), Is.False);
            s = new SnowSolve(g);
            Assert.That(s.Run(SnowNet.Asks(g, Cold), n.Level), Is.True);
            k = PumpLinkOf(g, booster.Id);
            adds = (s.Solver.H[g.B[k]] - s.Solver.H[g.A[k]]) / HydraulicGraph.FtPerPsi;
            Assert.That(adds, Is.EqualTo(PumpSpec.Booster.BoostPsi).Within(1.0));
        }

        /// <summary>HY-09 24 is only for a pump that pushes: a pump on a dead-end line, or switched off on a loop, has none.</summary>
        [Test]
        public void D24_NotOnADeadEndNorWhenOff()
        {
            var (line, _, pipe, _) = Line(4);
            line.Tap(SnowNodeKind.Pump, pipe, 250, 0, forward: true, pump: PumpSpec.Booster);
            Assert.That(line.Compile().Diagnostics.Any(x => x.Code == 24), Is.False);
            var (off, _, _, _, _) = Looped(boosterOn: false);
            Assert.That(off.Compile().Diagnostics.Any(x => x.Code == 24), Is.False);
        }

        /// <summary>
        /// SG-07 / HY-08: no gun goes that the rest could have carried. Of the guns shed on a 4 in line, the last in the
        /// drop-out order (the nearest) is short again when it alone is asked back, and with the shed guns left out nothing sheds.
        /// </summary>
        [Test]
        public void NoGunGoesThatTheRestCouldCarry()
        {
            var (n, _, _, _) = Line(20, diameter: 4, pump: new PumpSpec(1000, 850, 300, true));
            var g = n.Compile();
            var s = new SnowSolve(g);
            Assert.That(s.Run(SnowNet.Asks(g, 50), n.Level), Is.True);
            var shed = Enumerable.Range(0, g.Guns.Length).Where(i => s.GunStates[i] == GunState.Waiting).ToList();
            Assert.That(shed, Is.Not.Empty);
            Assert.That(s.Resolves, Is.LessThanOrEqualTo(SnowSolve.DefaultMaxResolves));
            int nearest = shed.OrderBy(i => g.FromWaterFt[g.GunNode[i]]).First();

            var without = SnowNet.Asks(g, 50);
            foreach (int i in shed) without[i].Wanted = without[i].Forced = false;
            var t = new SnowSolve(g);
            Assert.That(t.Run(without, n.Level), Is.True);
            Assert.That(t.GunStates.Count(x => x == GunState.ShortOfPressure || x == GunState.Waiting), Is.EqualTo(0));
            Assert.That(t.GunStates.Count(x => x == GunState.Running), Is.EqualTo(g.Guns.Length - shed.Count));

            var oneBack = SnowNet.Asks(g, 50);
            foreach (int i in shed) if (i != nearest) oneBack[i].Wanted = oneBack[i].Forced = false;
            var u = new SnowSolve(g);
            Assert.That(u.Run(oneBack, n.Level), Is.True);
            Assert.That(u.GunStates.Count(x => x == GunState.Waiting), Is.GreaterThan(0), "one more gun was one too many");
        }

        /// <summary>
        /// A branch no pump can reach (its hydrants stand 600 ft up, past a 300 psi house) loses its guns and takes none of
        /// another branch's with them: that branch runs the guns it runs when the high branch has none asked.
        /// </summary>
        [Test]
        public void ADeadBranchTakesNoOtherGunsWithIt()
        {
            (SnowSolve s, HydraulicGraph g, List<SnowNode> low, List<SnowNode> high) Build(bool askHigh)
            {
                var n = new SnowNet().Water(Pond, 0);
                n.GroundFt = (x, y) => y > 100 ? Math.Min(600, (y - 100) * 2) : 0;
                var house = n.House(0, 0, Pond, new PumpSpec(1000, 850, 300, true));
                var tee = n.Node(SnowNodeKind.Junction, 200, 0);
                n.Pipe(house, tee, 12);
                var lowEnd = n.Node(SnowNodeKind.Junction, 200 + 100 * 21, 0);
                var lowLine = n.Pipe(tee, lowEnd, 4);
                var highEnd = n.Node(SnowNodeKind.Junction, 200, 1000);
                var highLine = n.Pipe(tee, highEnd, 8);
                var low = new List<SnowNode>();
                var high = new List<SnowNode>();
                for (int i = 1; i <= 20; i++) low.Add(n.Tap(SnowNodeKind.Hydrant, lowLine, 200 + 100 * i, 0));
                for (int i = 0; i < 6; i++) high.Add(n.Tap(SnowNodeKind.Hydrant, highLine, 200, 500 + 80 * i));
                foreach (var h in low) n.Gun(h);
                foreach (var h in high) n.Gun(h, askHigh ? GunOverride.On : GunOverride.Off);
                var g = n.Compile();
                var s = new SnowSolve(g);
                Assert.That(s.Run(SnowNet.Asks(g, 50), n.Level), Is.True);
                return (s, g, low, high);
            }
            int Running(SnowSolve s, HydraulicGraph g, List<SnowNode> on) =>
                Enumerable.Range(0, g.Guns.Length).Count(i => s.GunStates[i] == GunState.Running && on.Any(h => h.Id == g.Guns[i].Hydrant));

            var (alone, ga, lowA, _) = Build(askHigh: false);
            var (both, gb, lowB, highB) = Build(askHigh: true);
            Assert.That(Running(both, gb, highB), Is.EqualTo(0));
            Assert.That(Running(alone, ga, lowA), Is.GreaterThan(0).And.LessThan(20), "the 4 in line sheds some of its own");
            Assert.That(Running(both, gb, lowB), Is.EqualTo(Running(alone, ga, lowA)));
        }

        /// <summary>
        /// HY-07: only the pump that pushes a stretch over its class gives way. A booster set to 600 psi behind a 600 psi
        /// house throttles to the class; the house keeps its 600 psi for the branch beside it.
        /// </summary>
        [Test]
        public void OnlyThePumpOverItsClassGivesWay()
        {
            var n = new SnowNet().Water(Pond, 0);
            var house = n.House(0, 0, Pond, PumpSpec.House);
            var tee = n.Node(SnowNodeKind.Junction, 500, 0);
            n.Pipe(house, tee, 12);
            var sideEnd = n.Node(SnowNodeKind.Hydrant, 500, 800);
            n.Pipe(tee, sideEnd, 8);
            var upEnd = n.Node(SnowNodeKind.Hydrant, 2000, 0);
            var up = n.Pipe(tee, upEnd, 8);
            var booster = n.Tap(SnowNodeKind.Pump, up, 1000, 0, forward: true, pump: new PumpSpec(250, 850, 600, true));
            n.Gun(sideEnd);
            n.Gun(upEnd);
            var s = Run(n, Cold, out bool ok);
            Assert.That(ok, Is.True);
            var g = s.Graph;
            int kb = PumpLinkOf(g, booster.Id);
            int kh = Enumerable.Range(0, g.LinkCount).Single(k => g.LinkKind[k] == HLinkKind.Pump && k != kb);
            Assert.That(s.PumpStates[kb], Is.EqualTo(PumpState.Throttled));
            Assert.That(s.PumpStates[kh], Is.Not.EqualTo(PumpState.Throttled));
            double highest = Enumerable.Range(0, g.NodeCount).Where(i => g.Unknown[i] >= 0).Max(i => s.Solver.Psi(i));
            Assert.That(highest, Is.LessThanOrEqualTo(SnowSolve.DefaultPipeClassPsi + 1));
            Assert.That(highest, Is.GreaterThan(SnowSolve.DefaultPipeClassPsi - 25), "throttled to the class, not twice over");
            int side = Array.FindIndex(g.Guns, x => x.Hydrant == sideEnd.Id);
            Assert.That(s.GunPsi[side], Is.GreaterThan(PumpSpec.House.BoostPsi - 40), "the house's branch keeps the house's pressure");
        }

        /// <summary>
        /// HY-07: a booster that is off hides nothing. A 900 psi house feeding a line that drops 400 ft past an off booster
        /// is over the class at the bottom; the house gives way.
        /// </summary>
        [Test]
        public void TheHouseGivesWayPastAnOffBooster()
        {
            var n = new SnowNet().Water(Pond, 0);
            n.GroundFt = (x, y) => x > 1000 ? -Math.Min(400, (x - 1000) * 0.5) : 0;
            var house = n.House(0, 0, Pond, new PumpSpec(1000, 850, 900, true));
            var end = n.Node(SnowNodeKind.Hydrant, 2500, 0);
            var line = n.Pipe(house, end, 8);
            var booster = n.Tap(SnowNodeKind.Pump, line, 600, 0, forward: true, pump: PumpSpec.Booster.WithOn(false));
            n.Gun(end, GunOverride.Off);
            var s = Run(n, Cold, out bool ok);
            Assert.That(ok, Is.True);
            var g = s.Graph;
            int kb = PumpLinkOf(g, booster.Id);
            int kh = Enumerable.Range(0, g.LinkCount).Single(k => g.LinkKind[k] == HLinkKind.Pump && k != kb);
            Assert.That(s.PumpStates[kh], Is.EqualTo(PumpState.Throttled));
            Assert.That(s.PumpStates[kb], Is.EqualTo(PumpState.Off));
            double highest = Enumerable.Range(0, g.NodeCount).Where(i => g.Unknown[i] >= 0).Max(i => s.Solver.Psi(i));
            Assert.That(highest, Is.LessThanOrEqualTo(SnowSolve.DefaultPipeClassPsi + 1));
            Assert.That(highest, Is.GreaterThan(SnowSolve.DefaultPipeClassPsi - 25));
        }

        static double Adds(SnowSolve s, int k) => (s.Solver.H[s.Graph.B[k]] - s.Solver.H[s.Graph.A[k]]) / HydraulicGraph.FtPerPsi;

        static double SourceGpm(SnowSolve s)
        {
            var g = s.Graph;
            double q = 0;
            for (int k = 0; k < g.LinkCount; k++) if (g.LinkKind[k] == HLinkKind.Intake) q += s.Solver.Q[k];
            return q;
        }

        /// <summary>
        /// HY-06 v3 (BB131): a booster on a loop gets a one-way valve on the way back, by itself. With every gun off no
        /// water moves: none through the booster, none from the pond, and the booster holds its whole 300 psi. (It moved
        /// thousands of gallons a minute round the loop and added a fraction.) No warning is left to read.
        /// </summary>
        [Test]
        public void ABoosterOnALoopCirclesNothing()
        {
            var (n, booster, _, round, _) = Looped();
            var g = n.Compile();
            Assert.That(g.OneWayCount, Is.EqualTo(1));
            int v = Enumerable.Range(0, g.LinkCount).Single(k => g.OneWay[k] != 0);
            Assert.That(g.LinkDesign[v], Is.EqualTo(round.Id), "on the way back, not on the booster's own feed");
            Assert.That(g.OneWayPump[v], Is.EqualTo(PumpLinkOf(g, booster.Id)));
            Assert.That(g.Diagnostics.Any(x => x.Code == 24 || x.Code == 19 || x.Code == 4), Is.False);
            var s = new SnowSolve(g);
            Assert.That(s.Run(SnowNet.Asks(g, Cold), n.Level, cold: true), Is.True);
            int kb = PumpLinkOf(g, booster.Id);
            Assert.That(Math.Abs(s.Solver.Q[kb]), Is.LessThan(0.1), "gpm through the booster");
            Assert.That(Math.Abs(SourceGpm(s)), Is.LessThan(0.1), "gpm from the pond");
            Assert.That(Adds(s, kb), Is.EqualTo(PumpSpec.Booster.BoostPsi).Within(1.0));
            Assert.That(s.PumpStates[kb], Is.EqualTo(PumpState.Boosting));
            Assert.That(s.Solver.Shut[v], Is.True);
        }

        /// <summary>HY-06 v3: with a gun running past the loop the booster adds its whole setting and passes just the gun's water.</summary>
        [Test]
        public void ABoosterOnALoopLiftsTheGunPastIt()
        {
            var (n, booster, _, _, far) = Looped(farOn: true);
            var g = n.Compile();
            var s = new SnowSolve(g);
            Assert.That(s.Run(SnowNet.Asks(g, Cold), n.Level, cold: true), Is.True);
            int kb = PumpLinkOf(g, booster.Id), gun = Array.FindIndex(g.Guns, x => x.Hydrant == far.Id);
            Assert.That(s.GunStates[gun], Is.EqualTo(GunState.Running));
            Assert.That(s.Solver.Q[kb], Is.EqualTo(s.DemandGpm).Within(0.1), "all of the gun's water, and no more, through the booster");
            Assert.That(SourceGpm(s), Is.EqualTo(s.DemandGpm).Within(0.1));
            Assert.That(Adds(s, kb), Is.GreaterThan(PumpSpec.Booster.BoostPsi * 0.97));
            Assert.That(s.GunPsi[gun], Is.GreaterThan(PumpSpec.House.BoostPsi + PumpSpec.Booster.BoostPsi - 20));
        }

        /// <summary>
        /// HY-06 v3, rule R1: on a slope the valve sits where the way back comes down through the booster's height. A
        /// hydrant on the way back above the booster gets the boosted pressure; one below it keeps the pump house's, and
        /// both run (a closed valve there cut the upper one off from the boosted side).
        /// </summary>
        [Test]
        public void HydrantsOnTheWayBackKeepTheirWater()
        {
            var (n, booster, _, round, _) = Looped();
            n.GroundFt = (x, y) => x * 0.2;   // the booster at 300 ft
            var above = n.Tap(SnowNodeKind.Hydrant, round, 1800, 200);
            var below = n.Tap(SnowNodeKind.Hydrant, round, 1200, 200);
            n.Gun(above);
            n.Gun(below);
            var g = n.Compile();
            Assert.That(g.OneWayCount, Is.EqualTo(1));
            int v = Enumerable.Range(0, g.LinkCount).Single(k => g.OneWay[k] != 0);
            Assert.That(new[] { g.A[v], g.B[v] }, Is.EquivalentTo(new[] { g.NodeOf(above.Id), g.NodeOf(below.Id) }), "between the two hydrants");
            var s = new SnowSolve(g);
            Assert.That(s.Run(SnowNet.Asks(g, Cold), n.Level, cold: true), Is.True);
            int ia = Array.FindIndex(g.Guns, x => x.Hydrant == above.Id), ib = Array.FindIndex(g.Guns, x => x.Hydrant == below.Id);
            Assert.That(s.GunStates[ia], Is.EqualTo(GunState.Running));
            Assert.That(s.GunStates[ib], Is.EqualTo(GunState.Running));
            // House 600 psi at 0 ft; the booster's inlet at 300 ft has 470, its outlet 770; 60 ft more to the upper hydrant.
            Assert.That(s.GunPsi[ia], Is.EqualTo(744).Within(8), "boosted");
            Assert.That(s.GunPsi[ib], Is.EqualTo(496).Within(8), "the pump house's pressure");
            int kb = PumpLinkOf(g, booster.Id);
            Assert.That(s.Solver.Q[kb], Is.EqualTo(GunCatalog.Spec(GunModel.Stick20).StepAt(Cold).WaterGpm).Within(0.1), "only the upper gun's water");
        }

        /// <summary>HY-06 v3: a booster switched off has no valve, and the network solves as it did.</summary>
        [Test]
        public void ABoosterThatIsOffHasNoValve()
        {
            var (n, _, _, _, _) = Looped(boosterOn: false, farOn: true);
            var g = n.Compile();
            Assert.That(g.OneWayCount, Is.EqualTo(0));
            var before = n.Compile(oneWay: OneWayRule.Off);
            var s = new SnowSolve(g);
            var t = new SnowSolve(before);
            Assert.That(s.Run(SnowNet.Asks(g, Cold), n.Level, cold: true), Is.True);
            Assert.That(t.Run(SnowNet.Asks(before, Cold), n.Level, cold: true), Is.True);
            Assert.That(s.Solver.H, Is.EqualTo(t.Solver.H));
            Assert.That(s.Solver.Q, Is.EqualTo(t.Solver.Q));
        }

        /// <summary>HY-06 v3: two boosters side by side are each other's edge (a pump passes water one way): no valve.</summary>
        [Test]
        public void TwoBoostersSideBySideNeedNoValve()
        {
            var (n, _, _, round, _) = Looped(farOn: true);
            n.Tap(SnowNodeKind.Pump, round, 1500, 500, forward: true, pump: PumpSpec.Booster);
            var g = n.Compile();
            Assert.That(g.OneWayCount, Is.EqualTo(0));
            Assert.That(g.Diagnostics.Any(x => x.Code == 24), Is.False);
            var s = new SnowSolve(g);
            Assert.That(s.Run(SnowNet.Asks(g, Cold), n.Level, cold: true), Is.True);
            Assert.That(SourceGpm(s), Is.EqualTo(s.DemandGpm).Within(0.1));
        }

        /// <summary>
        /// HY-07 v3 (BB132): pumps give way from the water outward. A house set to 1,100 psi with a 350 psi booster 460 ft
        /// up its line: the house is held to the pipe limit first, and the booster is cut only by what is still over once
        /// the house is held, so it adds 200 psi (its inlet stands at 800). It added 96: cut by the excess while the house
        /// still stood at 1,100, and never given back.
        /// </summary>
        [Test]
        public void PumpsGiveWayFromTheWaterOutward()
        {
            var n = new SnowNet().Water(Pond, 0);
            n.GroundFt = (x, y) => x * 0.46;   // 462 ft of climb to the booster = 200 psi
            var house = n.House(0, 0, Pond, new PumpSpec(1000, 850, 1100, true));
            var end = n.Node(SnowNodeKind.Hydrant, 2000, 0);
            var line = n.Pipe(house, end, 8);
            var booster = n.Tap(SnowNodeKind.Pump, line, 1004.35, 0, forward: true, pump: new PumpSpec(250, 850, 350, true));
            n.Gun(end, GunOverride.Off);
            var s = Run(n, Cold, out bool ok);
            Assert.That(ok, Is.True);
            var g = s.Graph;
            int kb = PumpLinkOf(g, booster.Id);
            int kh = Enumerable.Range(0, g.LinkCount).Single(k => g.LinkKind[k] == HLinkKind.Pump && k != kb);
            Assert.That(Adds(s, kh), Is.EqualTo(1000).Within(2), "the house, held to the pipe limit");
            Assert.That(s.Solver.Psi(g.A[kb]), Is.EqualTo(800).Within(3), "the booster's inlet");
            Assert.That(Adds(s, kb), Is.EqualTo(200).Within(3), "the booster adds all the pipe limit leaves it");
            double highest = Enumerable.Range(0, g.NodeCount).Where(i => g.Unknown[i] >= 0).Max(i => s.Solver.Psi(i));
            Assert.That(highest, Is.LessThanOrEqualTo(SnowSolve.DefaultPipeClassPsi + 1));
        }

        /// <summary>BB132: what a pump's card and the booster tool read: in, out, what it adds and what holds it back.</summary>
        [Test]
        public void APumpsReadingSaysWhatHoldsIt()
        {
            var n = new SnowNet().Water(Pond, 0);
            n.GroundFt = (x, y) => x * 0.46;
            var house = n.House(0, 0, Pond, new PumpSpec(1000, 850, 1100, true));
            var end = n.Node(SnowNodeKind.Hydrant, 2000, 0);
            var line = n.Pipe(house, end, 8);
            var booster = n.Tap(SnowNodeKind.Pump, line, 1004.35, 0, forward: true, pump: new PumpSpec(250, 850, 350, true));
            n.Gun(end, GunOverride.Off);
            var s = Run(n, Cold, out bool ok);
            Assert.That(ok, Is.True);
            var sol = new SnowSolution(s, -1, false);
            Assert.That(sol.PipeLimitPsi, Is.EqualTo(SnowSolve.DefaultPipeClassPsi));
            var r = SnowPumps.Read(sol, SnowPumps.LinkOf(sol.Graph, booster.Id));
            Assert.That(r.Known, Is.True);
            Assert.That(r.Held, Is.EqualTo(PumpHeld.PipeLimit));
            Assert.That(r.InPsi, Is.EqualTo(800).Within(3));
            Assert.That(r.AddsPsi, Is.EqualTo(200).Within(3));
            Assert.That(r.SetPsi, Is.EqualTo(350));
            Assert.That(r.Short, Is.True);
            Assert.That(SnowPumps.Read(sol, -1).Known, Is.False);

            // On flat ground the same booster adds all of its setpoint; switched off it adds nothing and says so.
            var (flat, b2, _, _, _) = Looped();
            var s2 = Run(flat, Cold, out ok);
            var r2 = SnowPumps.Read(new SnowSolution(s2, -1, false), SnowPumps.LinkOf(s2.Graph, b2.Id));
            Assert.That(r2.Held, Is.EqualTo(PumpHeld.Nothing));
            Assert.That(r2.AddsPsi, Is.EqualTo(PumpSpec.Booster.BoostPsi).Within(1));
            Assert.That(r2.Short, Is.False);
            var (off, b3, _, _, _) = Looped(boosterOn: false);
            var s3 = Run(off, Cold, out ok);
            var r3 = SnowPumps.Read(new SnowSolution(s3, -1, false), SnowPumps.LinkOf(s3.Graph, b3.Id));
            Assert.That(r3.Held, Is.EqualTo(PumpHeld.Off));
            Assert.That(r3.AddsPsi, Is.EqualTo(0).Within(1));
        }

        /// <summary>
        /// BB121: more horsepower holds the same setpoint for more water. Eight stick guns above a booster draw more than
        /// 250 hp can lift by 300 psi (it adds less, at its power limit); at 500 hp it adds all of it.
        /// </summary>
        [Test]
        public void ABiggerBoosterHoldsItsSetpointForMoreWater()
        {
            double Adds(int hp, out PumpHeld held)
            {
                var n = new SnowNet().Water(Pond, 0);
                var house = n.House(0, 0, Pond, new PumpSpec(4000, 850, 600, true));
                var top = n.Node(SnowNodeKind.Junction, 3000, 0);
                var line = n.Pipe(house, top, 16);
                var booster = n.Tap(SnowNodeKind.Pump, line, 500, 0, forward: true, pump: new PumpSpec(hp, 850, 300, true));
                for (int i = 0; i < 30; i++) n.Gun(n.Tap(SnowNodeKind.Hydrant, line, 1000 + i * 60, 0), GunOverride.On);
                var s = Run(n, Cold, out bool ok);
                Assert.That(ok, Is.True);
                var r = SnowPumps.Read(new SnowSolution(s, -1, false), SnowPumps.LinkOf(s.Graph, booster.Id));
                Assert.That(r.Gpm, Is.GreaterThan(SnowPumps.HoldsGpm(PumpSpec.Booster)), "more water than 250 hp holds 300 psi for");
                held = r.Held;
                return r.AddsPsi;
            }
            double small = Adds(250, out var heldSmall), big = Adds(SnowRules.MaxBoosterHp, out var heldBig);
            Assert.That(heldSmall, Is.EqualTo(PumpHeld.Power));
            Assert.That(small, Is.LessThan(290));
            Assert.That(heldBig, Is.EqualTo(PumpHeld.Nothing));
            Assert.That(big, Is.EqualTo(300).Within(3), "all of its setpoint, less the little a pump gives up as its flow rises");
            Assert.That(SnowPumps.HoldsGpm(new PumpSpec(500, 850, 300, true)), Is.EqualTo(2 * SnowPumps.HoldsGpm(PumpSpec.Booster)).Within(0.001));
        }

        /// <summary>
        /// HY-09 25 (owner 2026-12-16): a branch whose loose end stops 30 ft from another line is flagged, by both lines'
        /// names; joined, or 80 ft away, or a short stub beside the main it branches from, it is not. It is a warning:
        /// the network still runs.
        /// </summary>
        [Test]
        public void D25_ALineEndJustShortOfAnotherLineIsFlagged()
        {
            SnowNet Net(double endY, bool join)
            {
                var n = new SnowNet().Water(Pond, 0);
                var house = n.House(0, 0, Pond, PumpSpec.House);
                var far = n.Node(SnowNodeKind.Hydrant, 600, 0);
                var main = n.Pipe(house, far, 12);                         // along y = 0
                var top = n.Node(SnowNodeKind.Hydrant, 600, 300);
                var side = n.Pipe(far, top, 8);                            // up x = 600
                var tee = n.Tap(SnowNodeKind.Junction, side, 600, 200);
                var end = join ? n.Tap(SnowNodeKind.Junction, main, 300, 0) : n.Node(SnowNodeKind.Hydrant, 300, endY);
                n.Pipe(tee, end, 8);                                       // back down towards the main
                return n;
            }
            var g = Net(30, false).Compile();
            var d = g.Diagnostics.Single(x => x.Code == 25);
            Assert.That(d.IsWarning, Is.True);
            StringAssert.Contains("ends 30 ft from", d.Text);
            StringAssert.Contains("is not joined", d.Text);
            Assert.That(Net(80, false).Compile().Diagnostics.Any(x => x.Code == 25), Is.False, "80 ft away: its own line");
            Assert.That(Net(0, true).Compile().Diagnostics.Any(x => x.Code == 25), Is.False, "joined");

            // A 20 ft stub off the main, with a hydrant at its end: near the main by design.
            var s = new SnowNet().Water(Pond, 0);
            var h = s.House(0, 0, Pond, PumpSpec.House);
            var line = s.Pipe(h, s.Node(SnowNodeKind.Hydrant, 600, 0), 12);
            s.Pipe(s.Tap(SnowNodeKind.Junction, line, 300, 0), s.Node(SnowNodeKind.Hydrant, 300, 20), 6);
            Assert.That(s.Compile().Diagnostics.Any(x => x.Code == 25), Is.False);
        }

        /// <summary>HY-06 v3: a booster's one-way valves, as the map and its card list them: on the way back, pointing up it.</summary>
        [Test]
        public void ABoostersValvesAreListedOnTheirPipes()
        {
            var (n, booster, direct, round, _) = Looped();
            var net = n.Network();
            var g = n.Compile();
            var valves = SnowPumps.OneWays(net, g);
            Assert.That(valves.Count, Is.EqualTo(g.OneWayCount));
            Assert.That(valves.Count, Is.EqualTo(1));
            var v = valves[0];
            Assert.That(v.Pipe, Is.EqualTo(round.Id));
            Assert.That(v.Pump, Is.EqualTo(booster.Id));
            // On Round's own route (not the straight line between its ends), and letting water from the house's side up it.
            Assert.That(SnowGeometry.Project(round.Route, v.At).DistanceMm, Is.LessThan(5));
            Assert.That(SnowGeometry.Project(round.Route, v.Toward).ChainageMm, Is.GreaterThan(SnowGeometry.Project(round.Route, v.At).ChainageMm));
            Assert.That(SnowPumps.OneWays(net, g, booster.Id).Count, Is.EqualTo(1));
            Assert.That(SnowPumps.OneWays(net, g, new SnowId(0x7777)).Count, Is.EqualTo(0));
            Assert.That(SnowPumps.OneWays(net, n.Compile(oneWay: OneWayRule.Off)).Count, Is.EqualTo(0));
        }

        sealed class NoGround : IGroundHeights
        {
            public bool TryHeightMm(PointMm p, out int heightMm) { heightMm = 0; return false; }
        }
    }
}
