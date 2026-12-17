using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Simulation;
using NUnit.Framework;

namespace MountainPlanner.Tests.Snowmaking
{
    /// <summary>
    /// Task 4.15 on the worker (HY-08, WS-11): the solve's fixed latency, "Check network", a pump house filling a pond with
    /// both ledgers balanced, and a reloaded game moving the same water. The sources are 4.14's test pond (6,500 ft full
    /// pool, here starting empty) and reservoir (6,510 ft).
    /// </summary>
    public sealed class SimSnowmakingTests
    {
        static readonly Pacing P = Pacing.Default;
        const long Day = SimWorld.DayMs, Hour = SimWorld.HourMs;
        const ulong PondId = 0x40, DamId = 0x50;

        static SimWorld World(bool weather = false) =>
            WaterSourceTests.World(WaterSourceTests.Sources(WaterSourceTests.Table(), pondEmpty: true), weather ? SimWeatherTests.Golden() : null);

        /// <summary>A pump house on the reservoir and a line 1,000 ft to an outlet in the pond, on ground at 6,499 ft.</summary>
        static SimSnowNetwork Fill(PumpSpec? pump = null, int diameterIn = 6)
        {
            var n = new SnowNet { GroundFt = (x, y) => 6499 }.Water(DamId, 6510).Water(PondId, 6500);
            var house = n.House(0, 0, DamId, pump ?? PumpSpec.House);
            var outlet = n.Node(SnowNodeKind.Outlet, 1000, 0, PondId);
            n.Pipe(house, outlet, diameterIn);
            return new SimSnowNetwork(n.Compile(MountainPlanner.Domain.Design.SnowRules.BuryMm));
        }

        /// <summary>The same house feeding one hydrant and its gun, no outlet.</summary>
        static SimSnowNetwork OneGun(GunOverride over)
        {
            var n = new SnowNet { GroundFt = (x, y) => 6499 }.Water(DamId, 6510);
            var house = n.House(0, 0, DamId, PumpSpec.House);
            var h = n.Node(SnowNodeKind.Hydrant, 500, 0);
            n.Pipe(house, h, 8);
            n.Gun(h, over);
            return new SimSnowNetwork(n.Compile(MountainPlanner.Domain.Design.SnowRules.BuryMm));
        }

        static void Ticks(SimWorld w, int n)
        {
            long until = w.Tick + n;
            while (w.Tick < until) w.Step(1);
        }

        static void Send(SimWorld w, SimSnowNetwork net) => w.ApplyNow(SimCommand.Of(SimCommandKind.SetSnowNetwork, 0, net));

        /// <summary>The house, a line 2,000 ft up a hill to a hydrant and its gun, and a booster half way, facing as told.</summary>
        static SimSnowNetwork Boosted(bool forward, int hp = 250)
        {
            var n = new SnowNet { GroundFt = (x, y) => 6499 + 0.5 * x }.Water(DamId, 6510);
            var house = n.House(0, 0, DamId, PumpSpec.House);
            var h = n.Node(SnowNodeKind.Hydrant, 2000, 0);
            var line = n.Pipe(house, h, 8);
            n.Tap(SnowNodeKind.Pump, line, 1000, 0, forward: forward, pump: new PumpSpec(hp, 850, 300, true));
            n.Gun(h, GunOverride.On);
            return new SimSnowNetwork(n.Compile(MountainPlanner.Domain.Design.SnowRules.BuryMm));
        }

        /// <summary>
        /// Owner 2026-12-16: "if they start the wrong way then flip they don't work". A booster placed facing the water
        /// holds it back; flipped in the running game it must work exactly like one placed the right way, and a change
        /// of its horsepower (BB121) must reach the solve too.
        /// </summary>
        [Test]
        public void ABoosterFlippedInTheRunningGameWorksLikeOnePlacedRight()
        {
            var w = World();
            var wrong = Boosted(forward: false);
            Send(w, wrong);
            Ticks(w, P.SolveLatencyTicks);
            float psiWrong = w.SnowSolution.GunPsi[0];
            var flipped = Boosted(forward: true);
            Assert.That(flipped.Hash, Is.Not.EqualTo(wrong.Hash), "a flip is another network to the clock");
            Send(w, flipped);
            Ticks(w, P.SolveLatencyTicks);
            Assert.That(w.SnowSolution.Graph, Is.SameAs(flipped.Graph), "the answer is for the flipped network");
            float psiFlipped = w.SnowSolution.GunPsi[0];

            var right = World();
            Send(right, Boosted(forward: true));
            Ticks(right, P.SolveLatencyTicks);
            Assert.That(psiFlipped, Is.EqualTo(right.SnowSolution.GunPsi[0]), "flipped = placed the right way");
            Assert.That(float.IsNaN(psiWrong) || psiFlipped > psiWrong + 100, Is.True, $"facing the water it gave {psiWrong}, flipped {psiFlipped}");
            Assert.That(w.SnowSolution.GunStates[0], Is.EqualTo(right.SnowSolution.GunStates[0]));

            Assert.That(Boosted(true, 500).Hash, Is.Not.EqualTo(flipped.Hash), "a new horsepower is another network too");
        }

        [Test]
        public void HY08_ASolveLandsItsFixedLatencyAfterTheAsk()
        {
            var w = World();
            Send(w, OneGun(GunOverride.On));
            long asked = w.Tick;
            while (w.Tick < asked + P.SolveLatencyTicks - 1)
            {
                w.Step(1);
                Assert.That(w.SnowSolution, Is.Null, $"tick {w.Tick}: not yet");
            }
            w.Step(1);
            var s = w.SnowSolution;
            Assert.That(s, Is.Not.Null);
            Assert.That(s.Tick, Is.EqualTo(asked + P.SolveLatencyTicks));
            Assert.That(s.Solved, Is.True);
            // No weather yet: too warm to make snow, so the gun set On runs at the forced stage (HY-09 20).
            Assert.That(s.GunStates, Is.EqualTo(new[] { GunState.RunningWarm }));
            Assert.That(s.GunPsi[0], Is.GreaterThan(GunCatalog.Spec(GunModel.Stick20).MinPsi));
        }

        [Test]
        public void HY08_WhilePausedTheSolveLandsAtOnce()
        {
            // The host calls SolveSnowNow while paused: no tick passes, the screen still gets its answer, and only once.
            var w = World();
            Send(w, OneGun(GunOverride.On));
            long at = w.Tick;
            Assert.That(w.SolveSnowNow(), Is.True);
            Assert.That(w.SnowSolution, Is.Not.Null);
            Assert.That(w.SnowSolution.Tick, Is.EqualTo(at));
            Assert.That(w.Tick, Is.EqualTo(at), "time didn't move");
            Assert.That(w.SolveSnowNow(), Is.False, "nothing more was asked for");
        }

        [Test]
        public void Q4_CheckNetworkSolvesAsIfEveryGunRan()
        {
            var w = World();
            Send(w, OneGun(GunOverride.Auto));
            Ticks(w, P.SolveLatencyTicks);
            Assert.That(w.SnowSolution.GunStates, Is.EqualTo(new[] { GunState.Idle }), "Auto waits for 4.16's schedules");
            Assert.That(w.SnowCheckSolution, Is.Null);
            w.ApplyNow(SimCommand.Of(SimCommandKind.CheckNetwork, 1));
            Ticks(w, P.SolveLatencyTicks);
            Assert.That(w.SnowCheckSolution.WhatIf, Is.True);
            Assert.That(w.SnowCheckSolution.GunStates, Is.EqualTo(new[] { GunState.RunningWarm }));
            Assert.That(w.SnowSolution.GunStates, Is.EqualTo(new[] { GunState.Idle }), "the guns as set are unchanged");
            w.ApplyNow(SimCommand.Of(SimCommandKind.CheckNetwork, 0));
            Assert.That(w.SnowCheckSolution, Is.Null);
        }

        [Test]
        public void WS11_APumpHouseFillsAPondAndBothLedgersBalance()
        {
            var w = World();
            int pond = w.Sources.IndexOf(PondId), dam = w.Sources.IndexOf(DamId);
            Assert.That(w.HeldMilliOf(pond), Is.Zero);
            long damBefore = w.HeldMilliOf(dam);
            Send(w, Fill());
            SeasonRunner.Run(w, null, w.FaceMs + 3 * Hour, null);

            var s = w.SnowSolution;
            Assert.That(s.Solved, Is.True);
            int outlet = Enumerable.Range(0, s.Graph.LinkCount).Single(k => s.Graph.LinkKind[k] == HLinkKind.Outlet);
            Assert.That(s.LinkGpm[outlet], Is.GreaterThan(100), "the house pushes water into the pond");
            var pin = w.SourceLedgerOf(pond);
            var pout = w.SourceLedgerOf(dam);
            Assert.That(pin.PumpedIn, Is.GreaterThan(0));
            Assert.That(pin.PumpedIn, Is.EqualTo(pout.PumpedOut), "what left the reservoir is what reached the pond");
            Assert.That(w.ResortWaterLedger.PumpedIn, Is.EqualTo(w.ResortWaterLedger.PumpedOut));
            Assert.That(w.HeldMilliOf(pond), Is.GreaterThan(0));
            Assert.That(w.HeldMilliOf(dam), Is.LessThan(damBefore + pout.Inflow + pout.Spring));
            for (int i = 0; i < w.SourceCount; i++)
                Assert.That(w.SourceLedgerOf(i).Held, Is.EqualTo(w.HeldMilliOf(i)), $"source {i}'s ledger balances");
        }

        /// <summary>
        /// The hour's transfer is one hour's flow, in whole gallons (the solve's flow × calendar seconds). A 20 hp, 50 psi
        /// house on 4 in moves about 400 gpm, under what the test pond (about 200,000 gal) has room for in an hour.
        /// </summary>
        [Test]
        public void WS11_AnHourMovesAnHoursFlow()
        {
            var w = World();
            int pond = w.Sources.IndexOf(PondId);
            Send(w, Fill(new PumpSpec(20, 850, 50, true), 4));
            SeasonRunner.Run(w, null, (w.FaceMs / Hour + 1) * Hour, null);   // to the next face hour
            long before = w.SourceLedgerOf(pond).PumpedIn;
            var s = w.SnowSolution;
            int outlet = Enumerable.Range(0, s.Graph.LinkCount).Single(k => s.Graph.LinkKind[k] == HLinkKind.Outlet);
            float gpm = s.LinkGpm[outlet];
            SeasonRunner.Run(w, null, w.FaceMs + Hour, null);
            long moved = (w.SourceLedgerOf(pond).PumpedIn - before) / SimWorld.MilliPerGallon;
            long seconds = P.SeasonCalendarDays * 3600L / P.SeasonDays;
            Assert.That(moved, Is.EqualTo(gpm * seconds / 60.0).Within(gpm * seconds / 60.0 * 0.001 + 2));
        }

        [Test]
        public void SI22_AReloadedGameMovesTheSameWater()
        {
            var a = World(weather: true);
            Send(a, Fill());
            SeasonRunner.Run(a, null, 20 * Day + 5 * Hour, null);
            var b = SimSidecar.Read(a.SaveState(), P, a.Design, SimSite.None, out _, SimWeatherTests.Golden());
            b.ApplyNow(SimCommand.Of(SimCommandKind.SetWaterBodies, 0, WaterSourceTests.Table()));
            b.ApplyNow(SimCommand.Of(SimCommandKind.SetWaterSources, 0, WaterSourceTests.Sources(WaterSourceTests.Table(), pondEmpty: true)));
            Send(b, Fill());
            Assert.That(b.Hash(), Is.EqualTo(a.Hash()), "the network is an input, not state");
            SeasonRunner.Run(a, null, 25 * Day, null);
            SeasonRunner.Run(b, null, 25 * Day, null);
            Assert.That(b.Hash(), Is.EqualTo(a.Hash()), "the same water moved");
            Assert.That(a.ResortWaterLedger.PumpedIn, Is.GreaterThan(0));
        }

        /// <summary>
        /// Bug Bash 2 BB112: the screen compiles the network again whenever the ground or the water moves, and that often
        /// comes out the same network. The worker rightly changes nothing for it, but the screen waits for an answer on the
        /// network it sent (it matches answers to networks by object): the answer has to move onto the one sent last, or
        /// every card says "solving…" until the next real change.
        /// </summary>
        [Test]
        public void BB112_TheSameNetworkSentAgainTakesTheAnswerWithIt()
        {
            var w = World();
            w.ApplyNow(SimCommand.Of(SimCommandKind.CheckNetwork, 1));
            var first = OneGun(GunOverride.On);
            Send(w, first);
            Ticks(w, P.SolveLatencyTicks);
            var before = w.SnowSolution;
            Assert.That(before, Is.Not.Null);
            Assert.That(before.Graph, Is.SameAs(first.Graph));
            ulong state = w.Hash();

            var again = OneGun(GunOverride.On);   // compiled again: another object, the same network
            Assert.That(again.Hash, Is.EqualTo(first.Hash));
            Assert.That(again.Graph, Is.Not.SameAs(first.Graph));
            Send(w, again);
            var after = w.SnowSolution;
            Assert.That(after, Is.Not.Null, "the answer stays");
            Assert.That(after.Graph, Is.SameAs(again.Graph), "on the network sent last");
            Assert.That(w.SnowCheckSolution.Graph, Is.SameAs(again.Graph), "the Check network answer too");
            Assert.That((after.Tick, after.GunPsi[0], after.GunStates[0]), Is.EqualTo((before.Tick, before.GunPsi[0], before.GunStates[0])), "the same answer, not a new solve");
            Assert.That(w.Hash(), Is.EqualTo(state), "and nothing the clock keeps has moved");
            var snap = new SimSnapshot(P);
            w.Write(snap);
            Assert.That(snap.SnowSolvePending, Is.False, "no solve is asked for");
            Assert.That(snap.Snowmaking.Graph, Is.SameAs(again.Graph));

            // The next solves answer on it too: the screen's, and the hour's.
            w.ApplyNow(SimCommand.Of(SimCommandKind.CheckNetwork, 0));
            w.ApplyNow(SimCommand.Of(SimCommandKind.CheckNetwork, 1));
            Ticks(w, P.SolveLatencyTicks);
            Assert.That(w.SnowSolution.Graph, Is.SameAs(again.Graph));
            Assert.That(w.SnowSolution.Tick, Is.GreaterThan(before.Tick));
            long screen = w.SnowSolution.Tick;
            SeasonRunner.Run(w, null, (w.FaceMs / Hour + 1) * Hour, null);   // to the next face hour: its solve, or its ask for one
            Ticks(w, P.SolveLatencyTicks);
            Assert.That(w.SnowSolution.Tick, Is.GreaterThan(screen));
            Assert.That(w.SnowSolution.Graph, Is.SameAs(again.Graph), "the hour step's answer");
        }

        /// <summary>
        /// BB112, the order a pump's removal gives (found by the scripted run: the first fix stopped the simulation here):
        /// a new network arrives, and the same one compiled again arrives before the first has been solved. The answer on
        /// screen is still the old network's and stays that; the solve then lands on the network sent last.
        /// </summary>
        [Test]
        public void BB112_TheSameNetworkSentAgainBeforeItsSolveLandsOnTheLastOne()
        {
            var w = World();
            var old = OneGun(GunOverride.On);
            Send(w, old);
            Ticks(w, P.SolveLatencyTicks);
            Assert.That(w.SnowSolution.Graph, Is.SameAs(old.Graph));

            var next = Fill();                 // another network: more nodes, no gun
            Assert.That(next.Hash, Is.Not.EqualTo(old.Hash));
            Send(w, next);
            var again = Fill();                // and the same one compiled again, before its solve
            Assert.That(again.Hash, Is.EqualTo(next.Hash));
            Assert.DoesNotThrow(() => Send(w, again));
            Assert.That(w.SnowSolution.Graph, Is.SameAs(old.Graph), "the last answer shows until the solve lands");
            var snap = new SimSnapshot(P);
            w.Write(snap);
            Assert.That(snap.SnowSolvePending, Is.True, "the solve asked for is still on its way");
            Ticks(w, P.SolveLatencyTicks);
            Assert.That(w.SnowSolution.Graph, Is.SameAs(again.Graph), "and it lands on the network sent last");
            Assert.That(w.SnowSolution.Solved, Is.True);

            // Paused, the host solves at once: the same there.
            var third = Fill();
            Send(w, OneGun(GunOverride.Auto));
            Send(w, next);
            Send(w, third);
            Assert.That(w.SolveSnowNow(), Is.True);
            Assert.That(w.SnowSolution.Graph, Is.SameAs(third.Graph));
        }

        [Test]
        public void ClearingTheNetworkStopsTheSolves()
        {
            var w = World();
            Send(w, OneGun(GunOverride.On));
            Ticks(w, P.SolveLatencyTicks);
            Assert.That(w.SnowSolution, Is.Not.Null);
            Send(w, null);
            Assert.That(w.SnowSolution, Is.Null);
            Assert.That(w.SnowNet, Is.Null);
        }
    }
}
