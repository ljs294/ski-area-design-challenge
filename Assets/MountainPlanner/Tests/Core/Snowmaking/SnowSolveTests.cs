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
            int running = s.GunStates.Count(x => x == GunState.Running), shed = s.GunStates.Count(x => x == GunState.ShortOfPressure);
            Assert.That(running, Is.GreaterThan(0));
            Assert.That(shed, Is.GreaterThan(0));
            Assert.That(s.Resolves, Is.LessThanOrEqualTo(SnowSolve.DefaultMaxResolves));
            for (int i = 0; i < s.GunStates.Length; i++)
                if (s.GunStates[i] == GunState.Running) Assert.That(s.GunPsi[i], Is.GreaterThanOrEqualTo(GunCatalog.Spec(GunModel.Stick20).MinPsi - 1e-6));
            // The guns shed are the far ones: every running gun is nearer the house than every shed one.
            var g = s.Graph;
            double nearestShed = Enumerable.Range(0, g.Guns.Length).Where(i => s.GunStates[i] == GunState.ShortOfPressure).Min(i => g.FromWaterFt[g.GunNode[i]]);
            double furthestRun = Enumerable.Range(0, g.Guns.Length).Where(i => s.GunStates[i] == GunState.Running).Max(i => g.FromWaterFt[g.GunNode[i]]);
            Assert.That(furthestRun, Is.LessThan(nearestShed));
            Assert.That(Has(s, 12), Is.True);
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
        public void D12_ShortOfPressure() => Assert.That(Has(RunShort(), 12), Is.True);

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
        static (SnowNet n, SnowNode booster, SnowPipe direct, SnowPipe round, SnowNode far) Looped(bool boosterOn = true)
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
            n.Gun(far, GunOverride.Off);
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
            var (n, booster, direct, round, _) = Looped();
            var g = n.Compile();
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
            g = n.Compile();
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
            var shed = Enumerable.Range(0, g.Guns.Length).Where(i => s.GunStates[i] == GunState.ShortOfPressure).ToList();
            Assert.That(shed, Is.Not.Empty);
            Assert.That(s.Resolves, Is.LessThanOrEqualTo(SnowSolve.DefaultMaxResolves));
            int nearest = shed.OrderBy(i => g.FromWaterFt[g.GunNode[i]]).First();

            var without = SnowNet.Asks(g, 50);
            foreach (int i in shed) without[i].Wanted = without[i].Forced = false;
            var t = new SnowSolve(g);
            Assert.That(t.Run(without, n.Level), Is.True);
            Assert.That(t.GunStates.Count(x => x == GunState.ShortOfPressure), Is.EqualTo(0));
            Assert.That(t.GunStates.Count(x => x == GunState.Running), Is.EqualTo(g.Guns.Length - shed.Count));

            var oneBack = SnowNet.Asks(g, 50);
            foreach (int i in shed) if (i != nearest) oneBack[i].Wanted = oneBack[i].Forced = false;
            var u = new SnowSolve(g);
            Assert.That(u.Run(oneBack, n.Level), Is.True);
            Assert.That(u.GunStates.Count(x => x == GunState.ShortOfPressure), Is.GreaterThan(0), "one more gun was one too many");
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

        sealed class NoGround : IGroundHeights
        {
            public bool TryHeightMm(PointMm p, out int heightMm) { heightMm = 0; return false; }
        }
    }
}
