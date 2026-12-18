using System;
using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using NUnit.Framework;

namespace MountainPlanner.Tests.Snowmaking
{
    /// <summary>
    /// Bug Bash 2 BB123: <see cref="SnowTrace"/>, why a place has its pressure. A pump house at the bottom of a 50% slope
    /// feeds a 12 in line 1,000 ft up; an 8 in line carries on 2,000 ft with a booster 500 ft along it and a hydrant with a
    /// gun every 500 ft; a 6 in branch leaves the junction on the level with two more guns.
    /// </summary>
    public sealed class SnowTraceTests
    {
        const ulong Pond = 0x51;
        SnowNet _n;
        SnowNode _house, _booster, _top, _side;
        SnowPipe _main, _upper, _branch;

        [SetUp]
        public void SetUp()
        {
            _n = new SnowNet { GroundFt = (x, y) => 0.5 * x };
            _n.Water(Pond, 0);
            _house = _n.House(0, 0, Pond, PumpSpec.House);
            var j = _n.Node(SnowNodeKind.Junction, 1000, 0);
            var end = _n.Node(SnowNodeKind.Junction, 3000, 0);
            var far = _n.Node(SnowNodeKind.Junction, 1000, 1500);
            _main = _n.Pipe(_house, j, 12);
            _upper = _n.Pipe(j, end, 8);
            _branch = _n.Pipe(j, far, 6);
            _booster = _n.Tap(SnowNodeKind.Pump, _upper, 1500, 0, forward: true, pump: PumpSpec.Booster);
            for (int ft = 2000; ft <= 2500; ft += 500) _n.Gun(_n.Tap(SnowNodeKind.Hydrant, _upper, ft, 0));
            _top = _n.Tap(SnowNodeKind.Hydrant, _upper, 2900, 0);
            _n.Gun(_top);
            _n.Gun(_n.Tap(SnowNodeKind.Hydrant, _branch, 1000, 700));
            _side = _n.Tap(SnowNodeKind.Hydrant, _branch, 1000, 1400);
            _n.Gun(_side);
        }

        SnowSolution Solve(int wetBulbTenthsF = 200, Func<HydraulicGraph, GunAsk[]> asks = null)
        {
            var g = _n.Compile();
            var s = new SnowSolve(g);
            s.Run(asks != null ? asks(g) : SnowNet.Asks(g, wetBulbTenthsF), _n.Level, cold: true);
            var sol = new SnowSolution(s, -1, false);
            Assert.That(sol.Solved, Is.True);
            return sol;
        }

        [Test]
        public void TheSharesAddUpToThePressureThere()
        {
            var sol = Solve();
            var g = sol.Graph;
            int node = g.NodeOf(_top.Id);
            var t = SnowTrace.To(sol, node);
            Assert.That(t.Reached, Is.True);
            Assert.That(t.HerePsi, Is.EqualTo(sol.GradePsi[node]).Within(1e-6));
            Assert.That(t.SumPsi, Is.EqualTo(t.HerePsi).Within(0.01), "source + pumps − climb − friction is the pressure there");
            Assert.That(t.SourcePsi, Is.EqualTo(PumpSpec.House.BoostPsi).Within(1.0), "what the pump house holds");
            Assert.That(t.ClimbFt, Is.EqualTo(0.5 * 2900).Within(1.0));
            Assert.That(t.Pumps.Count, Is.EqualTo(1), "the booster is on the way");
            Assert.That(t.Pumps[0].Pump, Is.EqualTo(_booster.Id));
            Assert.That(t.Pumps[0].Psi, Is.GreaterThan(0));
            Assert.That(t.Pipes, Is.EqualTo(new[] { _main.Id, _upper.Id }), "the lines on the way, source first");
            Assert.That(t.Friction.Select(f => f.Pipe), Is.EqualTo(new[] { _main.Id, _upper.Id }));
            Assert.That(t.Friction.All(f => f.Psi > 0), Is.True, "water is moving on both");
            Assert.That(t.FrictionPsi, Is.EqualTo(t.Friction.Sum(f => f.Psi)).Within(1e-6));
        }

        [Test]
        public void ABranchsPathLeavesTheOtherLineOutAndHasNoBooster()
        {
            var sol = Solve();
            var t = SnowTrace.To(sol, sol.Graph.NodeOf(_side.Id));
            Assert.That(t.Reached, Is.True);
            Assert.That(t.Pipes, Is.EqualTo(new[] { _main.Id, _branch.Id }));
            Assert.That(t.Pumps, Is.Empty);
            Assert.That(t.SumPsi, Is.EqualTo(t.HerePsi).Within(0.01));
            Assert.That(t.ClimbFt, Is.EqualTo(500).Within(1.0), "the branch runs level from the junction, 500 ft over the house");
        }

        [Test]
        public void WithNothingRunningThePathStillLeadsBackToTheHouse()
        {
            // No gun asks: nothing moves, so the way is the open one nearest water, and friction takes nothing.
            var sol = Solve(asks: g => { var a = SnowNet.Asks(g, 200); for (int i = 0; i < a.Length; i++) { a[i].Wanted = false; a[i].Forced = false; } return a; });
            Assert.That(sol.DemandGpm, Is.EqualTo(0).Within(1e-6));
            var t = SnowTrace.To(sol, sol.Graph.NodeOf(_top.Id));
            Assert.That(t.Reached, Is.True);
            Assert.That(t.Pipes, Is.EqualTo(new[] { _main.Id, _upper.Id }));
            Assert.That(t.FrictionPsi, Is.EqualTo(0).Within(0.01));
            Assert.That(t.SumPsi, Is.EqualTo(t.HerePsi).Within(0.01));
        }

        [Test]
        public void WaterCirclingALoopStillLeadsBackToTheHouse()
        {
            // Bug Bash 2 BB129 (the owner's resort): a booster on a loop pushes water round it with no gun running. The walk
            // followed the most water in, went round the loop to a node it had passed, and stopped: no Why rows, no Show
            // path. It now backs up and takes the way into the loop from the house.
            var n = new SnowNet { GroundFt = (x, y) => 0.2 * x }.Water(Pond, 0);
            var house = n.House(0, 0, Pond, PumpSpec.House);
            var j = n.Node(SnowNodeKind.Junction, 1000, 0);
            var k = n.Node(SnowNodeKind.Junction, 2000, 0);
            var m = n.Node(SnowNodeKind.Junction, 2000, 800);
            var main = n.Pipe(house, j, 12);
            var jk = n.Pipe(j, k, 8);
            var km = n.Pipe(k, m, 8);
            var mj = n.Pipe(m, j, 8);
            n.Tap(SnowNodeKind.Pump, jk, 1500, 0, forward: true, pump: PumpSpec.Booster);
            var hydrant = n.Tap(SnowNodeKind.Hydrant, km, 2000, 400);
            n.Gun(hydrant);
            var g = n.Compile(oneWay: OneWayRule.Off);   // no one-way valves: the circling this walk must survive
            var solve = new SnowSolve(g);
            var asks = SnowNet.Asks(g, 200);
            for (int i = 0; i < asks.Length; i++) { asks[i].Wanted = false; asks[i].Forced = false; }
            solve.Run(asks, n.Level, cold: true);
            var sol = new SnowSolution(solve, -1, false);
            Assert.That(sol.Solved, Is.True);
            Assert.That(sol.DemandGpm, Is.EqualTo(0).Within(1e-6));
            double circling = 0;
            for (int l = 0; l < g.LinkCount; l++) if (g.LinkKind[l] == HLinkKind.Pipe) circling = Math.Max(circling, Math.Abs(sol.LinkGpm[l]));
            Assert.That(circling, Is.GreaterThan(0.5), "the booster pushes water round the loop with no gun running");
            var t = SnowTrace.To(sol, g.NodeOf(hydrant.Id));
            Assert.That(t.Reached, Is.True, "the hydrant's water still comes from the house");
            Assert.That(t.Pipes.First(), Is.EqualTo(main.Id), "into the loop from the house's line");
            Assert.That(t.SumPsi, Is.EqualTo(t.HerePsi).Within(0.01), "the rows still add up to the pressure there");
        }

        /// <summary>
        /// HY-06 v3 (BB131): past a booster's one-way valve the pressure is explained through the booster, never through
        /// the shut valve (the pressures either side of it are not one water's). The same loop on a slope: the hydrant
        /// above the booster reads house + booster − climb, and the rows add up.
        /// </summary>
        [TestCase(false)]
        [TestCase(true)]
        public void TheWayToABoostedHydrantGoesThroughTheBooster(bool running)
        {
            var n = new SnowNet { GroundFt = (x, y) => 0.2 * x }.Water(Pond, 0);
            var house = n.House(0, 0, Pond, PumpSpec.House);
            var j = n.Node(SnowNodeKind.Junction, 1000, 0);
            var k = n.Node(SnowNodeKind.Junction, 2000, 0);
            var m = n.Node(SnowNodeKind.Junction, 2000, 800);
            var main = n.Pipe(house, j, 12);
            var jk = n.Pipe(j, k, 8);
            var km = n.Pipe(k, m, 8);
            n.Pipe(m, j, 8);
            var booster = n.Tap(SnowNodeKind.Pump, jk, 1500, 0, forward: true, pump: PumpSpec.Booster);
            var hydrant = n.Tap(SnowNodeKind.Hydrant, km, 2000, 400);
            n.Gun(hydrant);
            var g = n.Compile();
            Assert.That(g.OneWayCount, Is.EqualTo(1));
            var solve = new SnowSolve(g);
            var asks = SnowNet.Asks(g, 200);
            if (!running) for (int i = 0; i < asks.Length; i++) { asks[i].Wanted = false; asks[i].Forced = false; }
            Assert.That(solve.Run(asks, n.Level, cold: true), Is.True);
            var sol = new SnowSolution(solve, -1, false);
            Assert.That(sol.LinkShut.Where((s, l) => s && g.OneWay[l] != 0).Count(), Is.EqualTo(1), "the valve is shut");
            var t = SnowTrace.To(sol, g.NodeOf(hydrant.Id));
            Assert.That(t.Reached, Is.True);
            Assert.That(t.Pumps.Select(p => p.Pump), Is.EqualTo(new[] { booster.Id }), "through the booster");
            Assert.That(t.Pumps[0].Psi, Is.EqualTo(PumpSpec.Booster.BoostPsi).Within(8));
            Assert.That(t.Pipes, Is.EqualTo(new[] { main.Id, jk.Id, km.Id }));
            Assert.That(t.FrictionPsi, Is.GreaterThanOrEqualTo(-0.01).And.LessThan(5));
            Assert.That(t.SumPsi, Is.EqualTo(t.HerePsi).Within(0.01), "the rows add up to the pressure there");
        }

        [Test]
        public void ANodeWithNoPressureHasNoPath()
        {
            var sol = Solve();
            Assert.That(SnowTrace.To(sol, -1).Reached, Is.False);
            Assert.That(SnowTrace.To(null, 0).Reached, Is.False);
            int water = Array.FindIndex(sol.Graph.Kind, k => k == HNodeKind.Water);
            Assert.That(SnowTrace.To(sol, water).Reached, Is.False, "the water itself has no pressure to explain");
        }
    }
}
