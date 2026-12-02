using System.Collections.Generic;
using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using NUnit.Framework;

namespace MountainPlanner.Tests.Snowmaking
{
    /// <summary>
    /// Task 4.16 HY-11, the pump house's water rules (owner 2026-11-23): a 300 ft reach to its water, checked by the rules;
    /// a pipe end at a house joins its inlet or its discharge, so houses run in series as boosters for a far lake;
    /// pump-only houses (0 cfm); and the floor cap 0.40·hp + 0.13·cfm ≤ 2,000 sq ft.
    /// </summary>
    public sealed class PumpHouseWaterTests
    {
        const ulong Lake = 0x20;
        const int Cold = 100;

        /// <summary>Shores that put the lake a fixed distance away (−1: no such source).</summary>
        sealed class Shores : ISourceShores
        {
            readonly long _mm;
            public Shores(long mm) { _mm = mm; }
            public long DistanceMm(ulong source, PointMm at) => source == Lake ? _mm : -1;
        }

        static SnowSolve Run(SnowNet n, out bool ok, ISourceShores shores = null)
        {
            var g = n.Compile(shores: shores);
            var s = new SnowSolve(g);
            ok = s.Run(SnowNet.Asks(g, Cold), n.Level);
            return s;
        }

        // ---------------- reach ----------------

        [Test]
        public void ReachIsARuleWhenTheShoresAreKnown()
        {
            var n = new SnowNet().Water(Lake, 0);
            n.House(0, 0, Lake, PumpSpec.House);
            var net = n.Network();
            Assert.That(SnowRules.NetworkProblem(net), Is.Null, "no shores, no reach check");
            Assert.That(SnowRules.NetworkProblem(net, new Shores(SnowRules.HouseReachMm)), Is.Null, "300 ft is in reach");
            Assert.That(SnowRules.NetworkProblem(net, new Shores(SnowRules.HouseReachMm + 305)), Does.Contain("within 300 ft").And.Contain("301 ft"));
            Assert.That(SnowRules.NetworkProblem(net, new Shores(-1)), Does.Contain("water is gone"));
        }

        [Test]
        public void AHouseOutOfReachIsFlaggedAndDrawsNothing()
        {
            SnowNet Build()
            {
                var n = new SnowNet().Water(Lake, 0);
                var house = n.House(0, 0, Lake, PumpSpec.House);
                var end = n.Node(SnowNodeKind.Junction, 300, 0);
                var line = n.Pipe(house, end, 8);
                n.Gun(n.Tap(SnowNodeKind.Hydrant, line, 100, 0));
                return n;
            }
            var near = Run(Build(), out _, new Shores(30_000));
            Assert.That(near.GunStates, Is.All.EqualTo(GunState.Running));
            var far = Run(Build(), out _, new Shores(120_000));
            Assert.That(far.Graph.Diagnostics.Any(d => d.Code == 21 && d.Text.Contains("394 ft")), Is.True);
            Assert.That(Enumerable.Range(0, far.Graph.LinkCount).Any(k => far.Graph.LinkKind[k] == HLinkKind.Intake), Is.False);
            Assert.That(far.GunStates, Is.All.Not.EqualTo(GunState.Running));
        }

        // ---------------- inlet and discharge ----------------

        [Test]
        public void OnlyAPumpHouseHasAnInlet()
        {
            var n = new SnowNet().Water(Lake, 0);
            var a = n.Node(SnowNodeKind.Intake, 0, 0, Lake);
            var b = n.Node(SnowNodeKind.Junction, 200, 0);
            n.PipeIntoInlet(a, b, 8);
            Assert.That(SnowRules.NetworkProblem(n.Network()), Is.EqualTo("Only a pump house has an inlet."));
        }

        /// <summary>
        /// HY-11's booster: house A at a far lake pumps a 2,000 ft main at 150 psi into house B's inlet; B lifts it to its
        /// 600 psi setpoint for a gun. With B's pump off the gun is short; B draws no water of its own.
        /// </summary>
        [Test]
        public void HousesInSeriesBoostAFarLake()
        {
            SnowNet Build(bool boost)
            {
                var n = new SnowNet().Water(Lake, 0);
                var a = n.House(0, 0, Lake, new PumpSpec(500, 850, 150, true));
                var b = n.House(2_000, 0, 0, new PumpSpec(1000, 850, 600, boost));
                n.PipeIntoInlet(a, b, 12);
                var end = n.Node(SnowNodeKind.Junction, 2_400, 0);
                var line = n.Pipe(b, end, 8);
                n.Gun(n.Tap(SnowNodeKind.Hydrant, line, 2_200, 0));
                return n;
            }
            var on = Run(Build(true), out bool ok);
            Assert.That(ok, Is.True);
            Assert.That(on.GunStates, Is.All.EqualTo(GunState.Running));
            Assert.That(on.GunPsi[0], Is.GreaterThan(GunCatalog.Spec(GunModel.Stick20).MinPsi));
            var g = on.Graph;
            Assert.That(Enumerable.Range(0, g.LinkCount).Count(k => g.LinkKind[k] == HLinkKind.Intake), Is.EqualTo(1), "only the lake house draws");
            Assert.That(g.Diagnostics.Any(d => d.Code == 1), Is.False, "a pipe-fed house has water");

            var off = Run(Build(false), out _);
            Assert.That(off.GunStates[0], Is.EqualTo(GunState.ShortOfPressure));
        }

        [Test]
        public void AHouseWithNoWaterAndNoInletSaysSo()
        {
            var n = new SnowNet().Water(Lake, 0);
            var house = n.House(0, 0, 0, PumpSpec.House);
            var end = n.Node(SnowNodeKind.Junction, 300, 0);
            n.Pipe(house, end, 8);
            var g = n.Compile();
            Assert.That(g.Diagnostics.Any(d => d.Code == 1 && d.Text.Contains("no inlet pipe")), Is.True);
        }

        [Test]
        public void APipeDrawnToAHouseKeepsItsSide()
        {
            var doc = DesignDocument.Empty(1);
            var r = new AddPumpHouse(0, "Booster", new PointMm(0, 0), 0, 0).Apply(doc);
            Assert.That(r.Accepted, Is.True, r.Reason);
            doc = r.Document;
            var node = SnowRules.NodeOfHouse(doc.Snow, doc.Snow.Houses[0].Id);
            var route = new List<PointMm> { new PointMm(-200_000, 0), node.At };
            r = new AddSnowPipe(0, "Main", 12, route, SnowEnd.Free(route[0]), SnowEnd.OnNode(node, PipeSide.Inlet)).Apply(doc);
            Assert.That(r.Accepted, Is.True, r.Reason);
            var pipe = r.Document.Snow.Pipes[0];
            Assert.That(pipe.ToSide, Is.EqualTo(PipeSide.Inlet));
            Assert.That(pipe.FromSide, Is.EqualTo(PipeSide.Discharge));

            // Removing the house leaves a junction, and the pipe's end there a plain end.
            var gone = new RemoveSnow(0, new[] { r.Document.Snow.Houses[0].Id }).Apply(r.Document);
            Assert.That(gone.Accepted, Is.True, gone.Reason);
            Assert.That(gone.Document.Snow.Pipes[0].ToSide, Is.EqualTo(PipeSide.Discharge));
        }

        [Test]
        public void TheSocketNearerThePointerPicksTheSide()
        {
            var h = new PumpHouse(new SnowId(1), "H", new PointMm(0, 0), 0, SnowRules.HouseLengthMm, SnowRules.HouseWidthMm, 0, 0, HouseFoundation.Flatten);
            // Bearing 0: u is north, +v east. The inlet is on the west (water) side, the discharge on the north gable.
            Assert.That(h.SideNear(new PointMm(-6_000, -2_000)), Is.EqualTo(PipeSide.Inlet));
            Assert.That(h.SideNear(new PointMm(0, 9_000)), Is.EqualTo(PipeSide.Discharge));
        }

        // ---------------- pump only, and the floor ----------------

        [Test]
        public void APumpOnlyHouseFeedsNoAir()
        {
            var n = new SnowNet().Water(Lake, 0);
            var house = n.House(0, 0, Lake, PumpSpec.House, cfm: 0);
            var end = n.Node(SnowNodeKind.Junction, 300, 0);
            var line = n.Pipe(house, end, 8);
            n.Gun(n.Tap(SnowNodeKind.Hydrant, line, 100, 0));
            Assert.That(SnowRules.NetworkProblem(n.Network()), Is.Null, "0 cfm is a house");
            var s = Run(n, out _);
            Assert.That(s.GunStates[0], Is.EqualTo(GunState.ShortOfAir));
        }

        [Test]
        public void TheFloorCapsPumpsAndCompressors()
        {
            Assert.That(SnowRules.FloorProblem(1_000, 5_000), Is.Null, "the default house: 1,050 sq ft");
            Assert.That(SnowRules.FloorProblem(5_000, 0), Is.Null, "every pump and no air: 2,000 sq ft");
            Assert.That(SnowRules.FloorProblem(5_000, 5_000), Does.Contain("2,650 sq ft"));
            Assert.That(SnowRules.FloorProblem(0, 15_500), Does.Contain("between 0 and 15,000 cfm"));
            Assert.That(SnowRules.MaxCfmFor(1_000), Is.EqualTo(12_000), "12,307 rounded down to the card's 500");
            Assert.That(SnowRules.MaxCfmFor(0), Is.EqualTo(SnowRules.MaxCompressorCfm));
            Assert.That(SnowRules.MaxCfmFor(5_000), Is.EqualTo(0));

            var n = new SnowNet().Water(Lake, 0);
            n.House(0, 0, Lake, new PumpSpec(5_000, 850, 600, true), cfm: 5_000);
            Assert.That(SnowRules.NetworkProblem(n.Network()), Does.Contain("a pump house holds 2,000"));
        }
    }
}
