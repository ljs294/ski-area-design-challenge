using System.Collections.Generic;
using System.Linq;
using MountainPlanner.Domain.Design;
using NUnit.Framework;

namespace MountainPlanner.Tests.Snowmaking
{
    /// <summary>
    /// Bug Bash 2, faster gun placement (owner 2026-12-15): a hydrant that brings its gun in one step, the spot a new
    /// hydrant can take beside a gun, Fill hydrants on either side of a line, the hydrants a dragged pointer passes, and
    /// moving a gun.
    /// </summary>
    public sealed class SnowPlaceTests
    {
        const int Offset = 3_048;   // 10 ft, the tool's

        /// <summary>A 1,000 ft line along x, a hydrant every 100 ft (0 for none), its ends included.</summary>
        static DesignDocument Lay(int spacingMm, out SnowPipe pipe)
        {
            var route = new[] { SnowNet.Ft(0, 0), SnowNet.Ft(1000, 0) };
            var r = new AddSnowPipe(0, "Line", 8, route, SnowEnd.Free(SnowNet.Ft(0, 0)), SnowEnd.Free(SnowNet.Ft(1000, 0)), spacingMm).Apply(DesignDocument.Empty(1));
            Assert.That(r.Accepted, Is.True, r.Reason);
            pipe = r.Document.Snow.Pipes.Single();
            return r.Document;
        }

        static SnowNode HydrantAt(SnowNetwork net, int ft) =>
            net.Nodes.Single(n => n.Kind == SnowNodeKind.Hydrant && n.At.Within(SnowNet.Ft(ft, 0), 10));

        [Test]
        public void AHydrantBringsItsGunInOneStep()
        {
            var doc = Lay(0, out var pipe);
            int hydrants = doc.Snow.Nodes.Count(n => n.Kind == SnowNodeKind.Hydrant);
            var r = new AddSnowTap(0, SnowNodeKind.Hydrant, pipe.Id, SnowNet.Ft(500, 0), gun: new NewGun(GunModel.Stick30, SnowNet.Ft(500, 10), 9_000, GunOverride.On)).Apply(doc);
            Assert.That(r.Accepted, Is.True, r.Reason);
            var net = r.Document.Snow;
            Assert.That(net.Nodes.Count(n => n.Kind == SnowNodeKind.Hydrant), Is.EqualTo(hydrants + 1));
            var gun = net.Guns.Single();
            Assert.That(gun.Hydrant, Is.EqualTo(HydrantAt(net, 500).Id), "hooked to the hydrant it came with");
            Assert.That((gun.Model, gun.AimCentideg, gun.Override), Is.EqualTo((GunModel.Stick30, 9_000, GunOverride.On)));
            Assert.That(SnowRules.NetworkProblem(net), Is.Null);

            Assert.That(new AddSnowTap(0, SnowNodeKind.Hydrant, pipe.Id, SnowNet.Ft(300, 0), gun: new NewGun(GunModel.Stick20, SnowNet.Ft(300, 60), 0)).Apply(doc).Accepted,
                        Is.False, "a gun past its 50 ft hose");
            Assert.That(new AddSnowTap(0, SnowNodeKind.Hydrant, pipe.Id, SnowNet.Ft(520, 0), gun: new NewGun(GunModel.Stick20, SnowNet.Ft(502, 10), 0)).Apply(r.Document).Accepted,
                        Is.False, "a gun on another gun's spot");
            Assert.That(new AddSnowTap(0, SnowNodeKind.Pump, pipe.Id, SnowNet.Ft(300, 0), gun: new NewGun(GunModel.Stick20, SnowNet.Ft(300, 10), 0)).Apply(doc).Accepted,
                        Is.False, "a pump takes no gun");
        }

        [Test]
        public void ANewHydrantsSpotIsTheNearestAllowedOneInReach()
        {
            var doc = Lay(30_480, out var pipe);
            var net = doc.Snow;
            // Opposite open pipe: straight across.
            Assert.That(SnowEdit.NearestTapSpot(net, SnowNet.Ft(450, 20), SnowRules.HoseMm, out var on, out var spot), Is.True);
            Assert.That(on, Is.EqualTo(pipe.Id));
            Assert.That(spot.Within(SnowNet.Ft(450, 0), 5), Is.True, "straight across from the gun");
            // Opposite a hydrant: 10 ft along from it (the lower chainage of the two equal ones).
            Assert.That(SnowEdit.NearestTapSpot(net, SnowNet.Ft(500, 20), SnowRules.HoseMm, out on, out spot), Is.True);
            Assert.That(spot.Within(SnowNet.Ft(490, 0), 5), Is.True, "10 ft from the hydrant at 500 ft");
            var r = new AddSnowTap(0, SnowNodeKind.Hydrant, on, spot, gun: new NewGun(GunModel.Stick20, SnowNet.Ft(500, 20), 0)).Apply(doc);
            Assert.That(r.Accepted, Is.True, r.Reason);
            Assert.That(r.Document.Snow.Guns.Single().Hydrant, Is.EqualTo(r.Document.Snow.Nodes.Single(n => n.At == spot).Id));
            // By the line's end: 10 ft in.
            Assert.That(SnowEdit.NearestTapSpot(net, SnowNet.Ft(2, 5), SnowRules.HoseMm, out on, out spot), Is.True);
            Assert.That(spot.Within(SnowNet.Ft(10, 0), 5), Is.True, "10 ft in from the end");
            Assert.That(new AddSnowTap(0, SnowNodeKind.Hydrant, on, spot).Apply(doc).Accepted, Is.True, "the command takes the spot");
            // Out of the hose's reach: none.
            Assert.That(SnowEdit.NearestTapSpot(net, SnowNet.Ft(500, 80), SnowRules.HoseMm, out on, out spot), Is.False);
            Assert.That(on.IsNone, Is.True);
        }

        [Test]
        public void ALineBringsAGunForEveryHydrantInOneStep()
        {
            // Owner 2026-12-15: the Water line tool's "Gun" list. A 1,000 ft line along x with a hydrant every 100 ft.
            var empty = DesignDocument.Empty(1);
            var route = new[] { SnowNet.Ft(0, 0), SnowNet.Ft(1000, 0) };
            var line = new AddSnowPipe(0, "Line", 8, route, SnowEnd.Free(SnowNet.Ft(0, 0)), SnowEnd.Free(SnowNet.Ft(1000, 0)), 30_480);
            var points = new List<PointMm>(); var aims = new List<int>();
            AddSnowPipe.FillGuns(empty, line, Offset, right: true, points, aims);
            Assert.That(points.Count, Is.EqualTo(11), "one for each hydrant, the two ends' included");
            var guns = points.Select((p, i) => new NewGun(GunModel.Stick20, p, aims[i])).ToList();
            var r = line.WithGuns(guns).Apply(empty);
            Assert.That(r.Accepted, Is.True, r.Reason);
            var net = r.Document.Snow;
            Assert.That(net.Guns.Count, Is.EqualTo(11));
            foreach (var gun in net.Guns)
            {
                var h = net.FindNode(gun.Hydrant);
                Assert.That(h != null && h.Kind == SnowNodeKind.Hydrant, Is.True, "hooked to a hydrant");
                Assert.That((gun.At.X, gun.At.Y), Is.EqualTo((h.At.X, -Offset)), "beside its own hydrant, on the right of a line running east");
                Assert.That(gun.AimCentideg, Is.EqualTo(18_000), "aimed away from the line");
            }
            Assert.That(net.Guns.Select(g => g.Hydrant).Distinct().Count(), Is.EqualTo(11), "one gun a hydrant");
            // The same line with no guns asked for lays none; with no hydrant run there is nothing to stand a gun beside.
            Assert.That(line.Apply(empty).Document.Snow.Guns.Count, Is.EqualTo(0));
            points.Clear(); aims.Clear();
            AddSnowPipe.FillGuns(empty, new AddSnowPipe(0, "Line", 8, route, SnowEnd.Free(route[0]), SnowEnd.Free(route[1])), Offset, false, points, aims);
            Assert.That(points.Count, Is.EqualTo(0));
        }

        [Test]
        public void FillStandsItsGunsOnEitherSide()
        {
            var doc = Lay(30_480, out var pipe);
            var left = new List<PointMm>(); var leftAims = new List<int>();
            var right = new List<PointMm>(); var rightAims = new List<int>();
            AddSnowGuns.FillPoints(doc.Snow, pipe.Id, Offset, left, leftAims);
            AddSnowGuns.FillPoints(doc.Snow, pipe.Id, Offset, right, rightAims, right: true);
            Assert.That(right.Count, Is.EqualTo(left.Count));
            Assert.That(left.Count, Is.GreaterThan(5));
            for (int i = 0; i < left.Count; i++)
            {
                Assert.That(left[i].Y, Is.EqualTo(Offset), "the left of a line running east is north");
                Assert.That((right[i].X, right[i].Y), Is.EqualTo((left[i].X, -Offset)), "the same hydrant, the other side");
                // Owner 2026-12-15: every placed gun aims away from its line, so the snow lands on the side pointed at.
                Assert.That(leftAims[i], Is.EqualTo(0), "on the north side, aimed north: away from the line");
                Assert.That(rightAims[i], Is.EqualTo(18_000), "on the south side, aimed south");
            }
            Assert.That(new AddSnowGuns(0, GunModel.Stick20, right, rightAims).Apply(doc).Accepted, Is.True);
        }

        [Test]
        public void ADragSweepsTheHydrantsItPasses()
        {
            var doc = Lay(30_480, out _);
            var net = doc.Snow;
            var taken = new HashSet<SnowId>();
            var points = new List<PointMm>(); var aims = new List<int>();

            SnowEdit.Passed(net, SnowNet.Ft(150, 20), SnowNet.Ft(152, 21), Offset, taken, points, aims);
            Assert.That(points, Is.Empty, "a wobble passes no hydrant");
            SnowEdit.Passed(net, SnowNet.Ft(150, 60), SnowNet.Ft(350, 60), Offset, taken, points, aims);
            Assert.That(points, Is.Empty, "past the hose's reach");

            SnowEdit.Passed(net, SnowNet.Ft(150, 20), SnowNet.Ft(350, 20), Offset, taken, points, aims);
            Assert.That(points.Count, Is.EqualTo(2), "the hydrants at 200 and 300 ft");
            Assert.That(points.All(p => p.Y == Offset), Is.True, "on the side the pointer passed");
            Assert.That(points.Select(p => p.X).OrderBy(x => x), Is.EqualTo(new[] { SnowNet.Ft(200, 0).X, SnowNet.Ft(300, 0).X }));
            Assert.That(aims, Is.All.EqualTo(0), "aimed straight away from the line: north");

            SnowEdit.Passed(net, SnowNet.Ft(350, 20), SnowNet.Ft(150, 20), Offset, taken, points, aims);
            Assert.That(points.Count, Is.EqualTo(2), "a hydrant is swept once");

            SnowEdit.Passed(net, SnowNet.Ft(350, -20), SnowNet.Ft(450, -20), Offset, taken, points, aims);
            Assert.That(points.Count, Is.EqualTo(3));
            Assert.That((points[2].Y, aims[2]), Is.EqualTo((-Offset, 18_000)), "the other side, aimed south");

            var r = new AddSnowGuns(0, GunModel.Stick20, points, aims).Apply(doc);
            Assert.That(r.Accepted, Is.True, r.Reason);
            Assert.That(r.Document.Snow.Guns.Select(g => g.Hydrant).Distinct().Count(), Is.EqualTo(3), "each on its own hydrant");

            // A hydrant that has its gun is passed by.
            var again = new List<PointMm>();
            SnowEdit.Passed(r.Document.Snow, SnowNet.Ft(150, 20), SnowNet.Ft(350, 20), Offset, new HashSet<SnowId>(), again, new List<int>());
            Assert.That(again, Is.Empty);

            // The hydrants at a line's ends count: they sit on no line, so the line that ends on them gives the side.
            var ends = new List<PointMm>();
            SnowEdit.Passed(net, SnowNet.Ft(-20, 15), SnowNet.Ft(20, 15), Offset, new HashSet<SnowId>(), ends, new List<int>());
            Assert.That(ends.Count, Is.EqualTo(1));
            Assert.That(ends[0].Within(SnowNet.Ft(0, 10), 5), Is.True);
        }

        [Test]
        public void AGunMovesAndHooksAgain()
        {
            var doc = Lay(30_480, out _);
            var r = new AddSnowGuns(0, GunModel.SuperLynx, new[] { SnowNet.Ft(200, 10), SnowNet.Ft(300, 10) }, new[] { 0, 0 }, GunOverride.On).Apply(doc);
            Assert.That(r.Accepted, Is.True, r.Reason);
            doc = r.Document;
            var gun = doc.Snow.Guns.Single(g => g.Hydrant == HydrantAt(doc.Snow, 200).Id);

            r = new MoveSnowGun(0, gun.Id, SnowNet.Ft(205, 15), 4_500).Apply(doc);
            Assert.That(r.Accepted, Is.True, r.Reason);
            var moved = r.Document.Snow.FindGun(gun.Id);
            Assert.That((moved.At, moved.AimCentideg), Is.EqualTo((SnowNet.Ft(205, 15), 4_500)));
            Assert.That(moved.Hydrant, Is.EqualTo(gun.Hydrant), "its own hydrant takes it back");
            Assert.That((moved.Model, moved.Override), Is.EqualTo((GunModel.SuperLynx, GunOverride.On)), "its model and setting stay");

            r = new MoveSnowGun(0, gun.Id, SnowNet.Ft(400, 10), 0).Apply(doc);
            Assert.That(r.Accepted, Is.True, r.Reason);
            Assert.That(r.Document.Snow.FindGun(gun.Id).Hydrant, Is.EqualTo(HydrantAt(doc.Snow, 400).Id), "the nearest free hydrant where it now stands");
            Assert.That(r.Document.Snow.GunOn(gun.Hydrant), Is.Null, "the hydrant it left is free");

            r = new MoveSnowGun(0, gun.Id, SnowNet.Ft(450, 300), 0).Apply(doc);
            Assert.That(r.Accepted, Is.True, r.Reason);
            Assert.That(r.Document.Snow.FindGun(gun.Id).Hydrant.IsNone, Is.True, "no hydrant in reach: unhooked");

            Assert.That(new MoveSnowGun(0, gun.Id, SnowNet.Ft(301, 10), 0).Apply(doc).Accepted, Is.False, "not onto another gun");
            Assert.That(new MoveSnowGun(0, gun.Id, SnowNet.Ft(201, 10), 0).Apply(doc).Accepted, Is.True, "a small move by its own spot is fine");
            Assert.That(new MoveSnowGun(0, new SnowId(999_999), SnowNet.Ft(0, 0), 0).Apply(doc).Accepted, Is.False);
        }
    }
}
