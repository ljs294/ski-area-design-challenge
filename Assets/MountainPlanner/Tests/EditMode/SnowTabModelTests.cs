using System;
using System.Collections.Generic;
using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Simulation;
using MountainPlanner.Tests.Snowmaking;
using MountainPlanner.UI.Hud;
using NUnit.Framework;

namespace MountainPlanner.Tests
{
    /// <summary>
    /// Task 4.16 commit 4 (SM-08 v2): Analysis › Snowmaking's view model (<see cref="SnowTabModel"/>) from a solved network,
    /// no scene. The network is <see cref="SnowCardTests"/>': a pump house at the bottom of a 50% slope feeding an 8 in line
    /// 3,000 ft up it, six hydrants each with a gun On; the lower three run and the upper three stand too high (short of
    /// pressure). The first two guns land on run 11 (Alpha), the third on run 12 (Bravo), the next two on run 13
    /// (Charlie), the top one on no trail; Delta has no guns.
    /// </summary>
    public sealed class SnowTabModelTests
    {
        const ulong Pond = 0x77, RunA = 11, RunB = 12, RunC = 13, RunD = 14;
        SnowNet _n;
        SnowNode _top;
        SnowSolution _sol;
        List<SnowGun> _guns;

        [SetUp]
        public void SetUp()
        {
            _n = new SnowNet { GroundFt = (x, y) => 0.5 * x };
            _n.Water(Pond, 0);
            var house = _n.House(0, 0, Pond, PumpSpec.House);
            var end = _n.Node(SnowNodeKind.Junction, 3000, 0);
            var line = _n.Pipe(house, end, 8);
            for (int ft = 500; ft <= 2500; ft += 500) _n.Gun(_n.Tap(SnowNodeKind.Hydrant, line, ft, 0));
            _top = _n.Tap(SnowNodeKind.Hydrant, line, 2900, 0);
            _n.Gun(_top);
            var g = _n.Compile();
            var s = new SnowSolve(g);
            s.Run(SnowNet.Asks(g, 200), _n.Level, cold: true);
            _sol = new SnowSolution(s, -1, false);
            Assert.That(_sol.Solved, Is.True);
            _guns = _n.Guns.OrderBy(x => x.At.X).ToList();
            var states = _guns.Select(x => _sol.GunStates[_sol.GunIndex(x.Id)]).ToArray();
            Assert.That(states.Take(3), Is.All.EqualTo(GunState.Running), "the lower three run");
            Assert.That(states.Skip(3), Is.All.EqualTo(GunState.ShortOfPressure), "the upper three stand too high for a 600 psi house");
        }

        SimGunTrails Map()
        {
            var pairs = _guns.Select((g, i) => (Id: g.Id.Value, Trail: i < 2 ? RunA : i == 2 ? RunB : i < 5 ? RunC : 0UL)).OrderBy(p => p.Id).ToList();
            return new SimGunTrails(pairs.Select(p => p.Id).ToArray(), pairs.Select(p => p.Trail).ToArray());
        }

        static SnowTrailInfo Trail(ulong id, string name, ulong run, TrailSnowmaking plan) =>
            new SnowTrailInfo { Id = id, Name = name, Symbol = "■", Runs = new[] { run }, Plan = plan };

        SnowTabInput Input(TrailSnowmaking? alpha = null, TrailSnowmaking? bravo = null) => new SnowTabInput
        {
            Net = _n.Network(), Sol = _sol, GunTrails = Map(), Weather = true, WetBulbBaseTenthsF = 190, WetBulbSummitTenthsF = 121,
            Trails = new List<SnowTrailInfo>
            {
                Trail(101, "Alpha", RunA, alpha ?? TrailSnowmaking.Default),
                Trail(102, "Bravo", RunB, bravo ?? TrailSnowmaking.Default.WithPriority(1)),
                Trail(103, "Charlie", RunC, TrailSnowmaking.Default),
                Trail(104, "Delta", RunD, TrailSnowmaking.Default),
            },
            Sources = new List<SnowSourceInfo>(),
        };

        int Gpm(SnowGun g)
        {
            int gi = _sol.GunIndex(g.Id);
            var spec = GunCatalog.Spec(g.Model);
            return spec.Steps[Math.Min(_sol.GunStage[gi], spec.StepCount) - 1].WaterGpm;
        }

        [Test]
        public void NoSnapshotOrNoNetworkIsTheEmptyPage()
        {
            Assert.That(SnowTabModel.Build(null).Empty, Is.True);
            Assert.That(SnowTabModel.Build(new SnowTabInput()).Empty, Is.True, "no design yet");
            var none = SnowTabModel.Build(new SnowTabInput { Net = new SnowNet().Network() });
            Assert.That(none.Empty, Is.True, "nothing built");
            Assert.That(none.Trails, Is.Empty);
            StringAssert.StartsWith("No snowmaking yet.", SnowTabModel.EmptyLine);
            // The network with no answer yet still lists its guns.
            var i = Input();
            i.Sol = null;
            var pending = SnowTabModel.Build(i);
            Assert.That(pending.Empty, Is.False);
            Assert.That(pending.Guns, Is.EqualTo(6));
            Assert.That(pending.GunsRunning, Is.Zero);
            Assert.That(pending.Pumps.Single().Status, Is.EqualTo("Solving…"));
        }

        [Test]
        public void TheTrailsWithGunsByPriorityThenTheGunsOnNone()
        {
            var m = SnowTabModel.Build(Input());
            Assert.That(m.Trails.Select(t => t.Name), Is.EqualTo(new[] { "Bravo", "Alpha", "Charlie" }), "priority 1 first, then by name; Delta has no guns");
            var alpha = m.Trails[1];
            Assert.That(alpha.Id, Is.EqualTo(101UL));
            Assert.That((alpha.Guns, alpha.Running), Is.EqualTo((2, 2)));
            Assert.That(alpha.Now, Is.EqualTo("2 of 2"));
            Assert.That(alpha.State, Is.EqualTo(SnowTrailState.Running));
            Assert.That(alpha.Lamp, Is.EqualTo(SnowLamp.Good));
            Assert.That(alpha.Gpm, Is.EqualTo(_guns.Take(2).Sum(Gpm).ToString("N0", System.Globalization.CultureInfo.InvariantCulture)), "the water its guns draw now");
            Assert.That(alpha.Cfm, Is.Not.EqualTo("—"), "stick guns draw hill air");
            Assert.That(alpha.Depth, Is.EqualTo("—"), "no hour's figures yet");
            var charlie = m.Trails[2];
            Assert.That((charlie.Guns, charlie.Running), Is.EqualTo((2, 0)));
            Assert.That(charlie.State, Is.EqualTo(SnowTrailState.Waiting));
            Assert.That(charlie.Now, Is.EqualTo("Low pressure"));
            Assert.That(charlie.Lamp, Is.EqualTo(SnowLamp.Warn));
            Assert.That((charlie.Gpm, charlie.Cfm), Is.EqualTo(("—", "—")));
            Assert.That(m.Loose, Is.Not.Null);
            Assert.That((m.Loose.Guns, m.Loose.Running), Is.EqualTo((1, 0)));
            Assert.That(m.Loose.Now, Is.EqualTo("Low pressure"), "the top gun, 1,450 ft up on a 600 psi house");
            Assert.That(m.Loose.State, Is.EqualTo(SnowTrailState.Waiting));
            Assert.That((m.GunsRunning, m.Guns), Is.EqualTo((3, 6)));
            Assert.That(m.WaterFlow, Is.EqualTo(_guns.Take(3).Sum(Gpm).ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " gpm"), "the rows add up to the headline");
            Assert.That((m.WetBulbBase, m.WetBulbSummit), Is.EqualTo(("19°F", "12°F")));
            // the filters
            Assert.That(m.CountFor(SnowFilter.All), Is.EqualTo(3));
            Assert.That(m.CountFor(SnowFilter.Running), Is.EqualTo(2));
            Assert.That(m.CountFor(SnowFilter.Waiting), Is.EqualTo(1));
            Assert.That(m.CountFor(SnowFilter.Off), Is.Zero);
            Assert.That(m.RowsFor(SnowFilter.All).Last().Loose, Is.True, "Not on a trail comes last");
            Assert.That(m.RowsFor(SnowFilter.Running).Any(r => r.Loose), Is.False, "its one gun isn't running");
            Assert.That(m.RowsFor(SnowFilter.Waiting).Single().Name, Is.EqualTo("Charlie"));
        }

        [Test]
        public void MakeSnowOffAndGunsSetByHand()
        {
            // Alpha's switch is off but its two guns are On by hand: they run, and the tick warns what a switch resets.
            var m = SnowTabModel.Build(Input(alpha: TrailSnowmaking.Default.WithMake(false)));
            var alpha = m.Trails.Single(t => t.Name == "Alpha");
            Assert.That(alpha.Make, Is.False);
            Assert.That(alpha.State, Is.EqualTo(SnowTrailState.Running));
            StringAssert.StartsWith("2 of its guns are set by hand", alpha.MakeTip);
            // With no answer and nothing running, an off trail reads No snowmaking.
            var i = Input(alpha: TrailSnowmaking.Default.WithMake(false));
            i.Sol = null;
            var off = SnowTabModel.Build(i).Trails.Single(t => t.Name == "Alpha");
            Assert.That(off.State, Is.EqualTo(SnowTrailState.Off));
            Assert.That(off.Now, Is.EqualTo("No snowmaking"));
            Assert.That((off.Gpm, off.Cfm), Is.EqualTo(("—", "—")));
        }

        [Test]
        public void DepthAndShareAtTargetComeFromTheHourAndNoTargetShowsADash()
        {
            var live = new SimTrailSnowmaking(2, 5);
            live.TrailIds[0] = RunA; live.MeanDepthTenthsIn[0] = 214; live.AtTargetPermille[0] = 624; live.TargetIn[0] = 24;
            live.TrailIds[1] = RunB; live.MeanDepthTenthsIn[1] = 188; live.AtTargetPermille[1] = 0; live.TargetIn[1] = 0;
            var i = Input(bravo: TrailSnowmaking.Default.WithTarget(TrailSnowmaking.NoTarget));
            i.Live = live;
            var m = SnowTabModel.Build(i);
            var alpha = m.Trails.Single(t => t.Name == "Alpha");
            var bravo = m.Trails.Single(t => t.Name == "Bravo");
            Assert.That(alpha.Depth, Is.EqualTo("21 in"));
            Assert.That(alpha.AtTargetPercent, Is.EqualTo(62));
            Assert.That(bravo.Depth, Is.EqualTo("19 in"));
            Assert.That(bravo.TargetIn, Is.EqualTo(TrailSnowmaking.NoTarget));
            Assert.That(bravo.AtTargetPercent, Is.EqualTo(-1), "no target: a dash, the guns keep making snow");
            Assert.That(SnowTabModel.TargetShort(bravo.TargetIn), Is.EqualTo("None"));
            Assert.That(SnowTabModel.TargetShort(24), Is.EqualTo("24 in"));
            var names = SnowTabModel.TargetNames();
            Assert.That(names.Length, Is.EqualTo(TrailSnowmaking.Targets.Length));
            Assert.That(names.Last(), Is.EqualTo("No target · keep making snow"));
            Assert.That(names[2], Is.EqualTo("Target 24 in"));
            i.Metric = true;
            Assert.That(SnowTabModel.Build(i).Trails.Single(t => t.Name == "Alpha").Depth, Is.EqualTo("54 cm"));
        }

        [Test]
        public void UsableWaterIsAboveTheMinimumPoolAndRuntimeLeftIsAtTheFlowNow()
        {
            var i = Input();
            i.Sources = new List<SnowSourceInfo>
            {
                new SnowSourceInfo { Id = 3, Name = "Lake Meridian", Kind = "Lake", Lake = true, BelowFullMicrons = 127_000, OutGpm = 900 },
                new SnowSourceInfo { Id = 1, Name = "Summit Pond", Kind = "Pond", HeldGallons = 8_600_000, CapacityGallons = 12_400_000, FloorGallons = 1_200_000, InGpm = 420, OutGpm = 3_180 },
                new SnowSourceInfo { Id = 2, Name = "Mill Creek Dam", Kind = "Dam", HeldGallons = 21_300_000, CapacityGallons = 26_000_000, FloorGallons = 5_000_000, InGpm = 1_650, OutGpm = 2_750 },
                new SnowSourceInfo { Id = 4, Name = "Top Pond", Kind = "Pond", HeldGallons = 900_000, CapacityGallons = 1_000_000, FloorGallons = 100_000, InGpm = 50, OutGpm = 0 },
            };
            var m = SnowTabModel.Build(i);
            Assert.That(m.Sources.Select(s => s.Name), Is.EqualTo(new[] { "Mill Creek Dam", "Summit Pond", "Top Pond", "Lake Meridian" }), "by name, lakes last");
            var pond = m.Sources[1];
            Assert.That(pond.UsablePercent, Is.EqualTo(66), "7.4M of the 11.2M above its minimum pool, not 8.6M of 12.4M");
            Assert.That(pond.Left, Is.EqualTo("7.4M gal"));
            Assert.That((pond.In, pond.Out), Is.EqualTo(("420", "3,180")));
            Assert.That(pond.Runtime, Is.EqualTo("45 h"), "7.4M gal at 2,760 gpm net");
            Assert.That(pond.Low, Is.True, "under 48 h");
            StringAssert.Contains("1.2M gal", pond.UsableTip);
            var dam = m.Sources[0];
            Assert.That((dam.UsablePercent, dam.Left, dam.Runtime, dam.Low), Is.EqualTo((78, "16.3M gal", "247 h", false)));
            var filling = m.Sources[2];
            Assert.That(filling.Runtime, Is.EqualTo("—"), "not falling");
            Assert.That(filling.UsablePercent, Is.EqualTo(89));
            var lake = m.Sources[3];
            Assert.That(lake.UsablePercent, Is.EqualTo(-1));
            Assert.That(lake.Note, Is.EqualTo("5 in below full"));
            Assert.That((lake.Left, lake.Runtime, lake.Out), Is.EqualTo(("—", "—", "900")));
            // the pond's two days are a warning on Problems
            var warn = m.Problems.Single(p => p.Source == 1);
            Assert.That(warn.Error, Is.False);
            Assert.That(warn.Text, Is.EqualTo("Summit Pond reaches its minimum pool in about 45 h"));
        }

        [Test]
        public void ThePumpRowsAndTheHeadline()
        {
            var m = SnowTabModel.Build(Input());
            var p = m.Pumps.Single();
            var house = _n.Houses.Single();
            Assert.That(p.Id, Is.EqualTo(house.Id.Value), "its row opens the pump house's card");
            Assert.That(p.Name, Is.EqualTo("House"));
            int k = SnowTabModel.PumpLink(_sol, Domain.Design.SnowRules.NodeOfHouse(_n.Network(), house.Id).Id);
            Assert.That(k, Is.GreaterThanOrEqualTo(0));
            double q = _sol.LinkGpm[k], psi = _sol.GradePsi[_sol.Graph.B[k]] - _sol.GradePsi[_sol.Graph.A[k]];
            Assert.That(p.Gpm, Is.EqualTo(Math.Round(q).ToString("N0", System.Globalization.CultureInfo.InvariantCulture)));
            Assert.That(p.Adds, Is.EqualTo(Math.Round(psi / 0.4335).ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " ft"));
            StringAssert.EndsWith(Math.Round(psi).ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " psi", p.AddsTip);
            int load = (int)Math.Round(100 * Math.Min(1000, q * psi / 1714 / 0.85) / 1000);
            Assert.That(p.LoadPercent, Is.EqualTo(load), "flow × pressure ÷ 1,714 ÷ 85 % of its 1,000 hp");
            Assert.That(p.LoadPercent, Is.InRange(1, 100));
            Assert.That(p.Status, Is.EqualTo("Boosting"));
            Assert.That(m.Pumping, Is.EqualTo(load + "%"), "one pump: the headline is its load");
            int air = _sol.AirDrawn.Sum();
            Assert.That(air, Is.GreaterThan(0));
            Assert.That(m.Compressors, Is.EqualTo((int)Math.Round(100.0 * air / house.CompressorCfm) + "%"));
            Assert.That(p.Air, Is.EqualTo(m.Compressors));
        }

        [Test]
        public void TheProblemsAreTheCheckToolsList()
        {
            var m = SnowTabModel.Build(Input());
            var gun = _n.Guns.Single(g => g.Hydrant == _top.Id);
            Assert.That(_sol.GunStates[_sol.GunIndex(gun.Id)], Is.EqualTo(GunState.ShortOfPressure));
            var short12 = m.Problems.Single(p => p.Text.StartsWith("Short of pressure"));
            Assert.That(short12.Error, Is.True, "it stops a gun");
            Assert.That(short12.Parts, Does.Contain(gun.Id.Value), "Show me lights it");
            Assert.That(m.Problems.Count, Is.EqualTo(_sol.Diagnostics.Select(d => d.Code).Distinct().Count()), "one row per number, as Check network");
            Assert.That(m.Lead, Is.EqualTo(m.Problems.Count == 1 ? "1 problem" : m.Problems.Count + " problems"));
            Assert.That((m.LeadWarn, m.ProblemDot, m.ProblemDotBad), Is.EqualTo((true, true, true)));
        }

        [Test]
        public void TheSameSnapshotIsTheSameSignature()
        {
            var a = Input();
            var b = Input();
            b.Net = a.Net; b.GunTrails = a.GunTrails;   // the same objects, as one snapshot seen twice
            long sig = SnowTabModel.Signature(a);
            Assert.That(SnowTabModel.Signature(b), Is.EqualTo(sig), "nothing moved: no rebuild");
            b.WetBulbBaseTenthsF = 193;
            Assert.That(SnowTabModel.Signature(b), Is.EqualTo(sig), "19.3 °F still reads 19°F");
            b.WetBulbBaseTenthsF = 206;
            Assert.That(SnowTabModel.Signature(b), Is.Not.EqualTo(sig), "a degree colder or warmer");
            b.WetBulbBaseTenthsF = 190;
            var src = new SnowSourceInfo { Id = 1, Name = "Summit Pond", Kind = "Pond", HeldGallons = 8_650_000, CapacityGallons = 12_400_000, FloorGallons = 1_200_000, InGpm = 420, OutGpm = 3_180 };
            a.Sources = new List<SnowSourceInfo> { src };
            b.Sources = new List<SnowSourceInfo> { src };
            sig = SnowTabModel.Signature(a);
            Assert.That(SnowTabModel.Signature(b), Is.EqualTo(sig));
            src.HeldGallons -= 500;   // a tick's draw: no figure on the row moves
            b.Sources = new List<SnowSourceInfo> { src };
            Assert.That(SnowTabModel.Signature(b), Is.EqualTo(sig));
            src.HeldGallons -= 400_000;
            b.Sources = new List<SnowSourceInfo> { src };
            Assert.That(SnowTabModel.Signature(b), Is.Not.EqualTo(sig), "0.4M gal less left");
            b.Sources = a.Sources;
            b.Trails = new List<SnowTrailInfo> { Trail(101, "Alpha", RunA, TrailSnowmaking.Default.WithTarget(TrailSnowmaking.NoTarget)) };
            Assert.That(SnowTabModel.Signature(b), Is.Not.EqualTo(sig), "a trail's schedule changed");
            b.Trails = a.Trails;
            b.Sol = null;
            Assert.That(SnowTabModel.Signature(b), Is.Not.EqualTo(sig), "another answer");
        }

        [Test]
        public void TheMockupsFixtureFillsEveryPage()
        {
            var m = SnowTabModel.Fixture(false);
            Assert.That(m.Empty, Is.False);
            Assert.That((m.GunsRunning, m.Guns), Is.EqualTo((67, 112)));
            Assert.That(m.Trails.Count, Is.EqualTo(8));
            Assert.That(m.Trails.Sum(t => t.Guns) + m.Loose.Guns, Is.EqualTo(m.Guns));
            Assert.That(m.Trails.Sum(t => t.Running) + m.Loose.Running, Is.EqualTo(m.GunsRunning));
            Assert.That(m.Trails[0].AtTargetPercent, Is.EqualTo(-1), "Bighorn has no target");
            Assert.That((m.CountFor(SnowFilter.Running), m.CountFor(SnowFilter.Waiting), m.CountFor(SnowFilter.Off)), Is.EqualTo((5, 2, 1)));
            Assert.That(m.Sources.Count, Is.EqualTo(3));
            Assert.That(m.Pumps.Count, Is.EqualTo(4));
            Assert.That(m.Problems.Count, Is.EqualTo(3));
            Assert.That(SnowTabModel.Fixture(true).Empty, Is.True);
        }
    }
}
