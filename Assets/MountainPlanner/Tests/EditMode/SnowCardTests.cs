using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Tests.Snowmaking;
using MountainPlanner.UI;
using MountainPlanner.UI.Tools;
using NUnit.Framework;

namespace MountainPlanner.Tests
{
    /// <summary>
    /// Task 4.15's cards (<see cref="SnowCards"/>) from a solved network, no scene: a pump house at the bottom of a 50%
    /// slope feeding an 8 in line 3,000 ft up it, a hydrant every 500 ft with a gun On. The house holds 600 psi
    /// (1,386 ft of head), so the top hydrant at 1,450 ft stands too high and its gun is short of pressure.
    /// </summary>
    public sealed class SnowCardTests
    {
        const ulong Pond = 0x77;
        SnowNet _n;
        SnowNode _house, _top;
        SnowPipe _line;
        SnowSolution _sol;

        [SetUp]
        public void SetUp()
        {
            _n = new SnowNet { GroundFt = (x, y) => 0.5 * x };
            _n.Water(Pond, 0);
            _house = _n.House(0, 0, Pond, PumpSpec.House);
            var end = _n.Node(SnowNodeKind.Junction, 3000, 0);
            _line = _n.Pipe(_house, end, 8);
            for (int ft = 500; ft <= 2500; ft += 500) _n.Gun(_n.Tap(SnowNodeKind.Hydrant, _line, ft, 0));
            _top = _n.Tap(SnowNodeKind.Hydrant, _line, 2900, 0);
            _n.Gun(_top);
            var g = _n.Compile();
            var s = new SnowSolve(g);
            s.Run(SnowNet.Asks(g, 200), _n.Level, cold: true);
            _sol = new SnowSolution(s, -1, false);
            Assert.That(_sol.Solved, Is.True);
        }

        static string Row(WaterCardModel m, string k) => m.Rows.FirstOrDefault(r => r.K == k).V;
        static bool Has(WaterCardModel m, string id) => m.Actions.Any(a => a.Id == id);

        [Test]
        public void BB105_EveryCardHasRemoveAndALineOffersItsGuns()
        {
            var net = _n.Network();
            var line = SnowCards.For(net, _sol, _line.Id, 0, null, false).Value;
            Assert.That(Has(line, SnowCards.RemoveAction), Is.True);
            Assert.That(Has(line, SnowCards.RemoveWithGunsAction), Is.True, "its hydrants carry guns");
            StringAssert.Contains("6 hydrants", line.Hint);
            var keep = SnowCards.Action(net, 0, _line.Id, SnowCards.RemoveAction, out string kept) as RemoveSnow;
            Assert.That(keep.Ids.Single(), Is.EqualTo(_line.Id));
            StringAssert.Contains("6 guns are unhooked", kept);
            var all = SnowCards.Action(net, 0, _line.Id, SnowCards.RemoveWithGunsAction, out string took) as RemoveSnow;
            Assert.That(all.Ids.Count, Is.EqualTo(7), "the six guns, then the line");
            Assert.That(all.Ids.Last(), Is.EqualTo(_line.Id));
            StringAssert.Contains("with 6 hydrants and 6 guns", took);

            var gun = net.Guns.First();
            var gunCard = SnowCards.For(net, _sol, gun.Id, 0, null, false).Value;
            Assert.That(Has(gunCard, SnowCards.RemoveAction), Is.True);
            Assert.That(Has(gunCard, SnowCards.RemoveWithGunsAction), Is.False);
            Assert.That(Has(gunCard, SnowCards.MoveAction), Is.True, "a gun moves from its card, as a building does");
            Assert.That(Has(line, SnowCards.MoveAction) || Has(SnowCards.For(net, _sol, _top.Id, 0, null, false).Value, SnowCards.MoveAction), Is.False, "water lines and hydrants are removed, never moved");

            var hydrant = SnowCards.For(net, _sol, _top.Id, 0, null, false).Value;
            Assert.That(Has(hydrant, SnowCards.RemoveAction) && Has(hydrant, SnowCards.RemoveWithGunsAction), Is.True, "a hydrant with a gun on it");

            var house = SnowCards.For(net, _sol, net.Houses.Single().Id, 0, s => "Pond 1", false).Value;
            Assert.That(Has(house, SnowCards.RemoveAction), Is.True);

            var end = SnowCards.For(net, _sol, _line.To, 0, null, false).Value;
            Assert.That(Has(end, SnowCards.RemoveAction), Is.False, "a line's end goes with its line");
            StringAssert.Contains("remove the line", end.Hint);
            Assert.That(SnowCards.Action(net, 0, _line.To, SnowCards.RemoveAction, out _), Is.Null);
        }

        [Test]
        public void TheKeyRoundTrips()
        {
            Assert.That(SnowCards.TryParse(SnowCards.Key(_line.Id), out var id), Is.True);
            Assert.That(id, Is.EqualTo(_line.Id));
            Assert.That(SnowCards.TryParse("pond:0000000000000077", out _), Is.False);
        }

        [Test]
        public void APipeCardReadsTheStretchUnderTheClickAndTheClassMargin()
        {
            var m = SnowCards.For(_n.Network(), _sol, _line.Id, 750 * 304.8, null, false).Value;
            Assert.That(m.Kind, Is.EqualTo("Water line"));
            Assert.That(Row(m, "Diameter"), Is.EqualTo("8 in"));
            StringAssert.Contains("climbs", Row(m, "Length"));
            Assert.That(Row(m, "Hydrants"), Is.EqualTo("6 · 6 guns"));
            var hydrants = _n.Nodes.Where(x => x.Kind == SnowNodeKind.Hydrant).OrderBy(x => x.At.X).ToList();
            Assert.That(Row(m, "Here"), Is.EqualTo($"H{hydrants[0].Label}–H{hydrants[1].Label}"), "750 ft up: between the first two hydrants");
            StringAssert.Contains("uphill", Row(m, "Flow"));
            StringAssert.Contains("→", Row(m, "Pressure"));
            StringAssert.StartsWith("1,000 psi · ", Row(m, "Pipe limit"));
            StringAssert.EndsWith(" spare", Row(m, "Pipe limit"));
            Assert.That(Row(m, "Air"), Is.EqualTo("laid alongside · from House"), "one pipe: the air runs beside the water");
            Assert.That(Has(m, "upsize") && Has(m, "downsize"), Is.True);
            var cmd = SnowCards.Action(_n.Network(), 0, _line.Id, "upsize", out string done) as EditSnowPipe;
            Assert.That(cmd, Is.Not.Null);
            Assert.That(cmd.DiameterIn, Is.EqualTo(10));
            StringAssert.Contains("10 in", done);
        }

        [Test]
        public void AShortGunSaysWhatItLacksAndOffersTheUpsize()
        {
            var gun = _n.Guns.Single(g => g.Hydrant == _top.Id);
            int gi = _sol.GunIndex(gun.Id);
            Assert.That(_sol.GunStates[gi], Is.EqualTo(GunState.ShortOfPressure), "1,450 ft up on a 600 psi house");
            var m = SnowCards.For(_n.Network(), _sol, gun.Id, 0, null, false).Value;
            Assert.That(Row(m, "Now"), Is.EqualTo("short of pressure"));
            StringAssert.StartsWith("Needs 200 psi, has ", m.Hint);
            Assert.That(Has(m, "gunupsize"), Is.True);
            Assert.That(m.Actions.Single(a => a.Id == "on").On, Is.True, "the mode buttons show the gun's override");
            var running = _n.Guns.First();
            var ok = SnowCards.For(_n.Network(), _sol, running.Id, 0, null, false).Value;
            Assert.That(Row(ok, "Now"), Is.EqualTo("making snow"));
            Assert.That(Has(ok, "gunupsize"), Is.False);
        }

        [Test]
        public void APumpHouseCardShowsItsPumpAirAndSourceAndRenames()
        {
            var house = _n.Houses.Single();
            var m = SnowCards.For(_n.Network(), _sol, house.Id, 0, s => s == Pond ? "Pond 1" : null, false).Value;
            Assert.That(m.Kind, Is.EqualTo("Pump house"));
            Assert.That(Row(m, "Source"), Is.EqualTo("Pond 1"));
            StringAssert.Contains("cfm", Row(m, "Air"));
            StringAssert.Contains("gpm", Row(m, "Pumped out"));
            Assert.That(Row(m, "Pumped in"), Is.EqualTo("none"));
            // Its discharge node opens the same card.
            Assert.That(SnowCards.For(_n.Network(), _sol, _house.Id, 0, null, false).Value.Key, Is.EqualTo(SnowCards.Key(house.Id)));

            var doc = DesignDocument.Empty(1).WithSnow(_n.Network());
            var history = new DesignHistory(doc);
            Assert.That(history.Submit(SnowCards.Rename(history.Document.Snow, history.Revision, house.Id, "Base Pump House"), null).Accepted, Is.True);
            Assert.That(history.Document.Snow.FindHouse(house.Id).Name, Is.EqualTo("Base Pump House"));
            var up = SnowCards.Action(history.Document.Snow, history.Revision, house.Id, "setup", out _) as EditSnowPump;
            Assert.That(up.Pump.BoostPsi, Is.EqualTo(625));
        }

        [Test]
        public void AHydrantCardReadsItsPressureAndGun()
        {
            var m = SnowCards.For(_n.Network(), _sol, _top.Id, 0, null, false).Value;
            Assert.That(m.Kind, Is.EqualTo("Hydrant"));
            Assert.That(m.Name, Is.EqualTo("H" + _top.Label));
            StringAssert.Contains("psi", Row(m, "Pressure"));
            StringAssert.StartsWith("On · SLE stick 20 ft", Row(m, "Gun"));
        }

        [Test]
        public void AboveAWrongWayPumpNothingReadsAPressure()
        {
            // A booster at 1,250 ft facing the house: its check valve cuts off everything above it (HY-09 4 and 7).
            var n = new SnowNet { GroundFt = (x, y) => 0.1 * x };
            n.Water(Pond, 0);
            var house = n.House(0, 0, Pond, PumpSpec.House);
            var line = n.Pipe(house, n.Node(SnowNodeKind.Junction, 3000, 0), 8);
            var below = n.Tap(SnowNodeKind.Hydrant, line, 500, 0);
            var pump = n.Tap(SnowNodeKind.Pump, line, 1250, 0, forward: false, PumpSpec.Booster);
            var above = n.Tap(SnowNodeKind.Hydrant, line, 2000, 0);
            n.Gun(below);
            var cut = n.Gun(above);
            var g = n.Compile();
            var s = new SnowSolve(g);
            s.Run(SnowNet.Asks(g, 200), n.Level, cold: true);
            var sol = new SnowSolution(s, -1, false);
            Assert.That(sol.Known[g.NodeOf(below.Id)], Is.True);
            Assert.That(sol.Known[g.NodeOf(above.Id)], Is.False, "behind the check valve: no water, so no pressure");
            Assert.That(float.IsNaN(sol.GunPsi[sol.GunIndex(cut.Id)]), Is.True);
            var gun = SnowCards.For(n.Network(), sol, cut.Id, 0, null, false).Value;
            Assert.That(Row(gun, "Now"), Is.EqualTo("no water reaches its hydrant"));
            Assert.That(Row(gun, "Pressure"), Is.Null, "a cut-off gun shows no pressure");
            Assert.That(Row(gun, "Step"), Is.Null);
            StringAssert.StartsWith("step ", Row(gun, "Would run at"));
            var card = SnowCards.For(n.Network(), sol, pump.Id, 0, null, false).Value;
            Assert.That(Row(card, "Status"), Is.EqualTo("faces away from the water: flip it"));
            Assert.That(Row(SnowCards.For(n.Network(), sol, above.Id, 0, null, false).Value, "Pressure"), Is.EqualTo("no water reaches it"));
        }

        /// <summary>
        /// BB118 (the boosters' loop, 2026-12-15): a booster whose water runs round a loop back to its own inlet says so on
        /// its card, and its button closes the one valve that ends the loop; after that the row and the button are gone.
        /// Since BB131 the compile places one-way valves, so this is the card of a pump no valve could be placed for: the
        /// network is compiled here with the valves off.
        /// </summary>
        [Test]
        public void BB118_APumpOnALoopSaysSoAndItsButtonClosesTheValve()
        {
            var n = new SnowNet().Water(Pond, 0);
            var house = n.House(0, 0, Pond, PumpSpec.House);
            var j1 = n.Node(SnowNodeKind.Junction, 1000, 0);
            var j2 = n.Node(SnowNodeKind.Junction, 2000, 0);
            n.Pipe(house, j1, 12);
            var direct = n.Pipe(j1, j2, 8);
            var round = n.Pipe(j1, j2, 8, (1500, 500));
            var booster = n.Tap(SnowNodeKind.Pump, direct, 1500, 0, forward: true, pump: PumpSpec.Booster);

            SnowSolution Solve()
            {
                var g = n.Compile(oneWay: OneWayRule.Off);
                var s = new SnowSolve(g);
                s.Run(SnowNet.Asks(g, 200), n.Level, cold: true);
                return new SnowSolution(s, -1, false);
            }

            var net = n.Network();
            var card = SnowCards.For(net, Solve(), booster.Id, 0, null, false).Value;
            Assert.That(card.Rows.Any(r => r.K == "One-way valves"), Is.False);
            StringAssert.Contains("back to its inlet", Row(card, "Loop"));
            Assert.That(Row(card, "Status"), Is.EqualTo("at its power limit"));
            var close = card.Actions.Single(a => a.Id.StartsWith("closeloop-"));
            StringAssert.StartsWith("Close valve on", close.Label);
            var cmd = SnowCards.Action(net, 0, booster.Id, close.Id, out string done) as EditSnowPipe;
            Assert.That(cmd, Is.Not.Null);
            Assert.That(cmd.Id, Is.EqualTo(round.Id), "the line beside the pump's own: closing the pump's line would leave it no inlet");
            Assert.That(cmd.FromClosed ^ cmd.ToClosed, Is.True, "one valve");
            StringAssert.Contains("valve closed on", done);

            n.Pipes[n.Pipes.IndexOf(round)] = round.WithValves(cmd.FromClosed, cmd.ToClosed);
            net = n.Network();
            card = SnowCards.For(net, Solve(), booster.Id, 0, null, false).Value;
            Assert.That(card.Rows.Any(r => r.K == "Loop"), Is.False);
            Assert.That(card.Actions.Any(a => a.Id.StartsWith("closeloop-")), Is.False);
            Assert.That(Row(card, "Adds"), Is.EqualTo("+" + SnowSnap.Psi(PumpSpec.Booster.BoostPsi)));
            Assert.That(SnowCards.Action(net, 0, booster.Id, close.Id, out _), Is.Null, "already closed: a second press changes nothing");
            Assert.That(CheckNetworkTool.Title(24), Is.EqualTo("Pump on a loop"));
        }

        /// <summary>
        /// BB131 (HY-06 v3): the same booster on a loop, compiled as the game compiles it: its card lists the line that
        /// carries its one-way valve, it adds its whole setpoint, and there is no Loop row and no valve to close by hand.
        /// </summary>
        [Test]
        public void BB131_ABoosterOnALoopListsItsOneWayValves()
        {
            var n = new SnowNet().Water(Pond, 0);
            var house = n.House(0, 0, Pond, PumpSpec.House);
            var j1 = n.Node(SnowNodeKind.Junction, 1000, 0);
            var j2 = n.Node(SnowNodeKind.Junction, 2000, 0);
            n.Pipe(house, j1, 12);
            var direct = n.Pipe(j1, j2, 8);
            var round = n.Pipe(j1, j2, 8, (1500, 500));
            var booster = n.Tap(SnowNodeKind.Pump, direct, 1500, 0, forward: true, pump: PumpSpec.Booster);
            var g = n.Compile();
            var s = new SnowSolve(g);
            s.Run(SnowNet.Asks(g, 200), n.Level, cold: true);
            var net = n.Network();
            var card = SnowCards.For(net, new SnowSolution(s, -1, false), booster.Id, 0, null, false).Value;
            Assert.That(Row(card, "One-way valves"), Is.EqualTo(SnowSnap.Name(net.FindPipe(round.Id))));
            Assert.That(card.Rows.Any(r => r.K == "Loop"), Is.False);
            Assert.That(card.Actions.Any(a => a.Id.StartsWith("closeloop-")), Is.False);
            Assert.That(Row(card, "Adds"), Is.EqualTo("+" + SnowSnap.Psi(PumpSpec.Booster.BoostPsi)));
            StringAssert.Contains("One-way valves", card.Hint);

            // Switched off it has no valve and the row goes.
            n.Nodes[n.Nodes.IndexOf(booster)] = booster.WithPump(PumpSpec.Booster.WithOn(false));
            g = n.Compile();
            s = new SnowSolve(g);
            s.Run(SnowNet.Asks(g, 200), n.Level, cold: true);
            net = n.Network();
            card = SnowCards.For(net, new SnowSolution(s, -1, false), booster.Id, 0, null, false).Value;
            Assert.That(card.Rows.Any(r => r.K == "One-way valves"), Is.False);
        }

        /// <summary>
        /// BB132: a booster the pipe limit holds says of how much on its card ("+200 psi of 350 psi"), and the booster
        /// tool's line for a spot says what a booster there adds and what holds it back.
        /// </summary>
        [Test]
        public void BB132_ABoosterUnderItsSetpointSaysOfHowMuch()
        {
            var n = new SnowNet().Water(Pond, 0);
            n.GroundFt = (x, y) => x * 0.46;   // 462 ft of climb to the booster = 200 psi
            var house = n.House(0, 0, Pond, new PumpSpec(1000, 850, 1100, true));
            var end = n.Node(SnowNodeKind.Hydrant, 2000, 0);
            var line = n.Pipe(house, end, 8);
            var booster = n.Tap(SnowNodeKind.Pump, line, 1004.35, 0, forward: true, pump: new PumpSpec(250, 850, 350, true));
            n.Gun(end, GunOverride.Off);
            var g = n.Compile();
            var s = new SnowSolve(g);
            s.Run(SnowNet.Asks(g, 200), n.Level, cold: true);
            var sol = new SnowSolution(s, -1, false);
            var card = SnowCards.For(n.Network(), sol, booster.Id, 0, null, false).Value;
            Assert.That(Row(card, "Status"), Is.EqualTo("held to the pipe limit"));
            StringAssert.EndsWith(" of " + SnowSnap.Psi(350), Row(card, "Adds"));
            StringAssert.StartsWith("+", Row(card, "Adds"));

            var r = SnowPumps.Read(sol, SnowPumps.LinkOf(g, booster.Id));
            StringAssert.StartsWith("Adds only ", InlinePumpTool.Gives(r, sol.PipeLimitPsi, false));
            StringAssert.Contains("the pipe limit is 1,000 psi", InlinePumpTool.Gives(r, sol.PipeLimitPsi, false));
            Assert.That(InlinePumpTool.Gives(new PumpReading(true, 500, 800, 0, 300, PumpHeld.Nothing), 1000, false), Is.EqualTo("Adds 300 psi here: 500 psi in, 800 psi out."));
            StringAssert.Contains("power limit", InlinePumpTool.Gives(new PumpReading(true, 500, 620, 1500, 300, PumpHeld.Power), 1000, false));
            StringAssert.Contains("round a loop", InlinePumpTool.Gives(new PumpReading(true, 500, 610, 3000, 300, PumpHeld.Power), 1000, true));
            StringAssert.Contains("No water", InlinePumpTool.Gives(new PumpReading(false, 0, 0, 0, 300, PumpHeld.NoWater), 1000, false));
            Assert.That(InlinePumpTool.Gives(default, 1000, false), Is.Null);
        }

        /// <summary>
        /// BB121 (owner 2026-12-16): a booster's horsepower is a choice on its card, 250 hp a press between 250 and 2,000,
        /// and the card says how much water that size holds its setpoint for. A pump house's pump is sized the same way.
        /// </summary>
        [Test]
        public void BB121_ABoostersCardSetsItsHorsepower()
        {
            var n = new SnowNet().Water(Pond, 0);
            var house = n.House(0, 0, Pond, PumpSpec.House);
            var end = n.Node(SnowNodeKind.Hydrant, 2000, 0);
            var line = n.Pipe(house, end, 8);
            var booster = n.Tap(SnowNodeKind.Pump, line, 1000, 0, forward: true, pump: PumpSpec.Booster);
            var net = n.Network();
            var card = SnowCards.For(net, null, booster.Id, 0, null, false).Value;
            Assert.That(card.Actions.Any(a => a.Id == "hpdown"), Is.False, "250 hp is the smallest");
            Assert.That(card.Actions.Single(a => a.Id == "hpup").Label, Is.EqualTo("+250 hp"));
            Assert.That(Row(card, "Holds it to"), Is.EqualTo(ToolFormat.Gpm(SnowPumps.HoldsGpm(PumpSpec.Booster))));
            Assert.That(SnowPumps.HoldsGpm(PumpSpec.Booster), Is.EqualTo(1214).Within(1));

            var up = SnowCards.Action(net, 0, booster.Id, "hpup", out string done) as EditSnowPump;
            Assert.That(up, Is.Not.Null);
            Assert.That(up.Pump, Is.EqualTo(new PumpSpec(500, 850, 300, true)), "only the horsepower changes");
            StringAssert.Contains("500 hp", done);
            Assert.That(SnowCards.Action(net, 0, booster.Id, "hpdown", out _), Is.Null, "nothing under the smallest");

            n.Nodes[n.Nodes.IndexOf(booster)] = booster.WithPump(new PumpSpec(SnowRules.MaxBoosterHp, 850, 300, true));
            net = n.Network();
            card = SnowCards.For(net, null, booster.Id, 0, null, false).Value;
            Assert.That(card.Actions.Any(a => a.Id == "hpup"), Is.False, "2,000 hp is the largest");
            Assert.That(card.Actions.Single(a => a.Id == "hpdown").Label, Is.EqualTo("−250 hp"));
            Assert.That(SnowCards.Action(net, 0, booster.Id, "hpup", out _), Is.Null);
            Assert.That((SnowCards.Action(net, 0, booster.Id, "hpdown", out _) as EditSnowPump).Pump.Hp, Is.EqualTo(1750));

            // Owner 2026-12-16: the pump house's pump is sized the same way, 250 hp a press up to 5,000, on the same floor rule.
            var houseCard = SnowCards.For(net, null, n.Houses[0].Id, 0, null, false).Value;
            Assert.That(houseCard.Actions.Single(a => a.Id == "hpup").Label, Is.EqualTo("+250 hp"));
            Assert.That(Row(houseCard, "Holds it to"), Is.EqualTo(ToolFormat.Gpm(SnowPumps.HoldsGpm(PumpSpec.House))));
            var bigger = SnowCards.Action(net, 0, n.Houses[0].Id, "hpup", out string said) as EditSnowPump;
            Assert.That(bigger.Pump, Is.EqualTo(new PumpSpec(1250, 850, 600, true)));
            StringAssert.Contains("1,250 hp", said);
            Assert.That((SnowCards.Action(net, 0, n.Houses[0].Id, "hpdown", out _) as EditSnowPump).Pump.Hp, Is.EqualTo(750));
        }

        /// <summary>The test hill for the readout: the same 50% slope the network was compiled on.</summary>
        sealed class Slope : IGroundHeights
        {
            public bool TryHeightMm(PointMm p, out int heightMm) { heightMm = (int)System.Math.Round(0.5 * p.X); return true; }
        }

        /// <summary>
        /// Bug Bash 2 BB123 (owner 2026-12-16: "hover on the pipe map and it tells the user in the display readout the water
        /// flow and pressure in any pipe at any location"): the readout's line for a spot on a water line gives the flow past
        /// that spot and the pressure of that spot itself, which falls as the pointer climbs; where nothing moves it says so;
        /// a hydrant reads its card's pressure; with no solve it says solving.
        /// </summary>
        [Test]
        public void BB123_TheReadoutGivesFlowAndPressureAtTheSpotUnderThePointer()
        {
            var net = _n.Network();
            var hill = new Slope();
            double at = 1250 * 304.8;   // halfway between the hydrants at 1,000 and 1,500 ft
            Assert.That(SnowCards.Readout(net, _sol, _line.Id, at, hill, false, out string name, out string figures, out float psi), Is.True);
            StringAssert.StartsWith(SnowSnap.Name(_line), name);
            StringAssert.EndsWith("8 in", name);
            var st = SnowProfile.Stretches(_sol, _line).First(s => at >= s.FromMm && at <= s.ToMm);
            Assert.That(psi, Is.LessThan(st.FromPsi).And.GreaterThan(st.ToPsi), "the spot's own pressure, between its stretch's ends");
            Assert.That(psi, Is.EqualTo((st.FromPsi + st.ToPsi) / 2).Within(1.0), "halfway up an even climb");
            // BB123 part 2: short facts in the maps' words: "421 psi · Optimal · 406 gpm uphill · 12 psi lost per 1,000 ft · Low".
            StringAssert.StartsWith(SnowSnap.Psi(psi) + " · " + Presentation.Snowmaking.SnowMapColours.PressureWord(psi) + " · ", figures);
            StringAssert.Contains(ToolFormat.Gpm(System.Math.Abs(st.Gpm)) + " uphill", figures);
            StringAssert.Contains("lost per 1,000 ft · ", figures);
            Assert.That(SnowCards.Readout(net, _sol, _line.Id, at, hill, false, out _, out _, out _, out float gpm, out float loss), Is.True);
            Assert.That(gpm, Is.EqualTo((float)st.Gpm), "the flow along the line, for the Water flow map's chip");
            Assert.That(loss, Is.EqualTo(Presentation.Snowmaking.SnowMapColours.Loss((float)(st.FrictionPsi / st.LengthFt * 1000), (float)st.VelocityFtS)).Within(1e-3));

            Assert.That(SnowCards.Readout(net, _sol, _line.Id, at + 100 * 304.8, hill, false, out _, out string further, out float higher), Is.True);
            Assert.That(higher, Is.LessThan(psi - 15), "100 ft further along climbs 50 ft: about 22 psi less");
            Assert.That(further, Is.Not.EqualTo(figures));

            // Past the top hydrant (its gun is short and off) nothing moves, and the pressure still reads.
            Assert.That(SnowCards.Readout(net, _sol, _line.Id, 2950 * 304.8, hill, false, out _, out string still, out float top), Is.True);
            StringAssert.EndsWith(" · No water flow", still);
            Assert.That(float.IsNaN(top), Is.False);

            // With no ground to read, between the stretch's ends by how far along.
            Assert.That(SnowCards.Readout(net, _sol, _line.Id, at, null, false, out _, out _, out float flat), Is.True);
            Assert.That(flat, Is.EqualTo(psi).Within(1.0));

            // A hydrant: its card's pressure. A solve on its way: the last figures, marked.
            int node = _sol.Graph.NodeOf(_top.Id);
            Assert.That(SnowCards.Readout(net, _sol, _top.Id, 0, hill, true, out string hydrant, out string reads, out float hp), Is.True);
            Assert.That(hp, Is.EqualTo(_sol.GradePsi[node]));
            StringAssert.Contains(SnowSnap.Psi(_sol.GradePsi[node]), reads);
            StringAssert.EndsWith("updating", reads);
            Assert.That(string.IsNullOrEmpty(hydrant), Is.False);

            Assert.That(SnowCards.Readout(net, null, _line.Id, at, hill, true, out _, out string none, out float unknown), Is.True);
            Assert.That(none, Is.EqualTo("solving…"));
            Assert.That(float.IsNaN(unknown), Is.True);
            Assert.That(SnowCards.Readout(net, _sol, new SnowId(0xdead), 0, hill, false, out _, out _, out _), Is.False, "no such part: no line");
        }

        /// <summary>Bug Bash 2 BB123 part 2: each map's figure beside the names: a line's water, loss and where its pressure
        /// ends, a pump house's water out and pressure, a hydrant's pressure when it is under what every gun needs.</summary>
        [Test]
        public void BB123_TheMapsPutTheirFiguresBesideTheNames()
        {
            var net = _n.Network();
            StringAssert.EndsWith("gpm", SnowCards.MapFigure(net, _sol, _line.Id, Presentation.Snowmaking.SnowMap.Flow));
            double lost = SnowProfile.Stretches(_sol, _line).Sum(st => st.FrictionPsi);
            string friction = SnowCards.MapFigure(net, _sol, _line.Id, Presentation.Snowmaking.SnowMap.Friction);
            if (lost >= 0.5) Assert.That(friction, Is.EqualTo("−" + SnowSnap.Psi(lost)), "the line's loss end to end");
            else Assert.That(friction, Is.Null, "under half a psi lost: no figure");
            StringAssert.StartsWith("→ ", SnowCards.MapFigure(net, _sol, _line.Id, Presentation.Snowmaking.SnowMap.Pressure));
            var house = _n.Houses.Single();
            StringAssert.EndsWith("gpm", SnowCards.MapFigure(net, _sol, house.Id, Presentation.Snowmaking.SnowMap.Flow));
            StringAssert.StartsWith("out ", SnowCards.MapFigure(net, _sol, house.Id, Presentation.Snowmaking.SnowMap.Pressure));
            Assert.That(SnowCards.MapFigure(net, _sol, _top.Id, Presentation.Snowmaking.SnowMap.Pressure), Is.Not.Null, "the top hydrant is under 200 psi");
            Assert.That(SnowCards.MapFigure(net, _sol, _top.Id, Presentation.Snowmaking.SnowMap.Flow), Is.Null);
            Assert.That(SnowCards.MapFigure(net, _sol, _line.Id, Presentation.Snowmaking.SnowMap.None), Is.Null, "no map, no figures");
            Assert.That(SnowCards.MapFigure(net, null, _line.Id, Presentation.Snowmaking.SnowMap.Flow), Is.Null, "no answer yet");
            // A trail's figure: its guns (here every gun on one run) and the water the running ones draw.
            var runs = new System.Collections.Generic.HashSet<ulong> { 77 };
            string trail = SnowCards.TrailFigure(net, _sol, runs, gun => 77);
            StringAssert.StartsWith($"{net.Guns.Count} gun", trail);
            if (trail.Contains("·")) StringAssert.EndsWith("gpm", trail);   // the water only when its guns draw some
            else Assert.That(trail, Does.Not.Contain("gpm"), "an idle trail shows its guns alone");
            Assert.That(SnowCards.TrailFigure(net, _sol, runs, gun => 0), Is.Null, "no gun on the trail");
            Assert.That(SnowCards.TrailFigure(net, null, runs, gun => 77), Is.Null, "no answer yet");
        }

        /// <summary>
        /// Bug Bash 2 BB123: a hydrant's and a gun's card add their pressure up from the pump house (what it holds, the
        /// climb, the friction), offer Show path, and the path is the line; a card with no solve has neither.
        /// </summary>
        [Test]
        public void BB123_ACardSaysWhyItsPressureIsWhatItIsAndOffersThePath()
        {
            var net = _n.Network();
            var hydrant = SnowCards.For(net, _sol, _top.Id, 0, null, false).Value;
            StringAssert.StartsWith("from ", Row(hydrant, SnowCards.WhyRow));
            StringAssert.StartsWith("+", hydrant.Rows.SkipWhile(r => r.K != SnowCards.WhyRow).ElementAt(1).V, "the pump house's own row comes first");
            StringAssert.Contains("−", Row(hydrant, "Climb"));
            var way = SnowTrace.To(_sol, _sol.Graph.NodeOf(_top.Id));
            Assert.That(way.FrictionPsi, Is.GreaterThan(0.005), "five guns are drawing through the line");
            StringAssert.StartsWith(way.FrictionPsi < 0.5 ? "under 1 psi" : "−" + SnowSnap.Psi(way.FrictionPsi), Row(hydrant, "Friction to here"));
            Assert.That(Has(hydrant, SnowCards.PathAction), Is.True);
            Assert.That(SnowCards.Path(net, _sol, _top.Id, 0), Is.EqualTo(new[] { _line.Id }));

            var gun = net.Guns.First(x => x.Hydrant == _top.Id);
            var gunCard = SnowCards.For(net, _sol, gun.Id, 0, null, false).Value;
            Assert.That(Row(gunCard, "Climb"), Is.EqualTo(Row(hydrant, "Climb")), "a gun reads its hydrant's way");
            Assert.That(Has(gunCard, SnowCards.PathAction), Is.True);
            Assert.That(SnowCards.Path(net, _sol, gun.Id, 0), Is.EqualTo(new[] { _line.Id }));

            var line = SnowCards.For(net, _sol, _line.Id, 1250 * 304.8, null, false).Value;
            Assert.That(Has(line, SnowCards.PathAction), Is.True);
            Assert.That(SnowCards.Path(net, _sol, _line.Id, 1250 * 304.8), Is.EqualTo(new[] { _line.Id }));
            // Show path is the game's own button: no design command stands behind it.
            Assert.That(SnowCards.Action(net, 0, _top.Id, SnowCards.PathAction, out _), Is.Null);

            var none = SnowCards.For(net, null, _top.Id, 0, null, true).Value;
            Assert.That(none.Rows.Any(r => r.K == SnowCards.WhyRow), Is.False);
            Assert.That(Has(none, SnowCards.PathAction), Is.False);
            Assert.That(SnowCards.Path(net, null, _top.Id, 0), Is.Empty);
        }

        [Test]
        public void WithNoSolveTheCardSaysSolving()
        {
            var m = SnowCards.For(_n.Network(), null, _line.Id, 0, null, true).Value;
            Assert.That(Row(m, "Water"), Is.EqualTo("solving…"));
            StringAssert.StartsWith("Updating", m.Hint);
        }
    }
}
