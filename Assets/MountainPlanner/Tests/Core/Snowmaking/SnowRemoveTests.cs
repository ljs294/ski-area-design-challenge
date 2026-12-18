using System.Collections.Generic;
using System.Linq;
using MountainPlanner.Domain.Design;
using NUnit.Framework;

namespace MountainPlanner.Tests.Snowmaking
{
    /// <summary>
    /// Bug Bash 2 BB105 (owner 2026-12-15: nothing in the snowmaking network could be taken out, and a double click stood
    /// two guns on one spot): removing a water line with or without the guns on its hydrants, each one undo step, and the
    /// rule that a new gun stands 6 ft clear of every other gun.
    /// </summary>
    public sealed class SnowRemoveTests
    {
        static DesignDocument Lay(int spacingMm)
        {
            var route = new[] { SnowNet.Ft(0, 0), SnowNet.Ft(1000, 0) };
            var r = new AddSnowPipe(0, "Line", 8, route, SnowEnd.Free(SnowNet.Ft(0, 0)), SnowEnd.Free(SnowNet.Ft(1000, 0)), spacingMm).Apply(DesignDocument.Empty(1));
            Assert.That(r.Accepted, Is.True, r.Reason);
            return r.Document;
        }

        static DesignDocument Filled(out SnowPipe pipe)
        {
            var doc = Lay(30_480);
            pipe = doc.Snow.Pipes.Single();
            var points = new List<PointMm>();
            var aims = new List<int>();
            AddSnowGuns.FillPoints(doc.Snow, pipe.Id, 3_048, points, aims);
            var r = new AddSnowGuns(0, GunModel.Stick20, points, aims).Apply(doc);
            Assert.That(r.Accepted, Is.True, r.Reason);
            Assert.That(r.Document.Snow.Guns.All(g => !g.Hydrant.IsNone), Is.True, "every gun hooked, the end hydrants' too");
            return r.Document;
        }

        [Test]
        public void ALineGoesAndItsGunsStayUnhooked()
        {
            var doc = Filled(out var pipe);
            int guns = doc.Snow.Guns.Count;
            Assert.That(guns, Is.GreaterThan(5));
            var r = new RemoveSnow(0, new[] { pipe.Id }).Apply(doc);
            Assert.That(r.Accepted, Is.True, r.Reason);
            var net = r.Document.Snow;
            Assert.That(net.Pipes, Is.Empty);
            Assert.That(net.Nodes, Is.Empty, "its hydrants went with it, the ones at its ends too");
            Assert.That(net.Guns.Count, Is.EqualTo(guns), "the guns stay where they stand");
            Assert.That(net.Guns.All(g => g.Hydrant.IsNone), Is.True, "every one unhooked");
            Assert.That(SnowRules.NetworkProblem(net), Is.Null);
        }

        [Test]
        public void ALineGoesWithItsGunsInOneCommand()
        {
            var doc = Filled(out var pipe);
            var ids = doc.Snow.Guns.Select(g => g.Id).Append(pipe.Id).ToList();
            var r = new RemoveSnow(0, ids).Apply(doc);
            Assert.That(r.Accepted, Is.True, r.Reason);
            Assert.That(r.Document.Snow.IsEmpty, Is.True, "nothing left");
        }

        [Test]
        public void AHydrantGoesAndItsGunStaysUnhooked()
        {
            var doc = Filled(out var pipe);
            var tap = doc.Snow.TapsOn(pipe.Id).First(t => t.Kind == SnowNodeKind.Hydrant);
            var gun = doc.Snow.GunOn(tap.Id);
            Assert.That(gun, Is.Not.Null);
            var r = new RemoveSnow(0, new[] { tap.Id }).Apply(doc);
            Assert.That(r.Accepted, Is.True, r.Reason);
            Assert.That(r.Document.Snow.FindNode(tap.Id), Is.Null);
            Assert.That(r.Document.Snow.FindGun(gun.Id).Hydrant.IsNone, Is.True);
            var end = new RemoveSnow(0, new[] { pipe.From }).Apply(doc);
            Assert.That(end.Accepted, Is.False, "a line's end goes with its line");
        }

        [Test]
        public void ANewGunStandsClearOfEveryOtherGun()
        {
            var doc = Lay(30_480);
            var at = SnowNet.Ft(500, 10);
            var first = new AddSnowGuns(0, GunModel.Stick20, new[] { at }).Apply(doc);
            Assert.That(first.Accepted, Is.True, first.Reason);
            var again = new AddSnowGuns(0, GunModel.Stick20, new[] { at }).Apply(first.Document);
            Assert.That(again.Accepted, Is.False, "the double click's second gun");
            Assert.That(again.Reason, Is.EqualTo(SnowRules.GunTooCloseText));
            Assert.That(new AddSnowGuns(0, GunModel.Stick20, new[] { SnowNet.Ft(505, 10) }).Apply(first.Document).Accepted, Is.False, "5 ft away");
            Assert.That(new AddSnowGuns(0, GunModel.Stick20, new[] { SnowNet.Ft(507, 10) }).Apply(first.Document).Accepted, Is.True, "7 ft away");
            Assert.That(new AddSnowGuns(0, GunModel.Stick20, new[] { SnowNet.Ft(300, 10), SnowNet.Ft(301, 10) }).Apply(doc).Accepted, Is.False,
                        "nor two of one command on one spot");
        }

        [Test]
        public void FillLeavesAHydrantFreeWhereAGunAlreadyStands()
        {
            // A gun placed before its hydrant: it stands unhooked 10 ft off the line, where Fill would stand that hydrant's gun.
            var doc = Lay(0);
            var pipe = doc.Snow.Pipes.Single();
            var gun = new AddSnowGuns(0, GunModel.Stick20, new[] { SnowNet.Ft(500, 10) }).Apply(doc);
            Assert.That(gun.Accepted, Is.True, gun.Reason);
            var tap = new AddSnowTap(0, SnowNodeKind.Hydrant, pipe.Id, SnowNet.Ft(500, 0)).Apply(gun.Document);
            Assert.That(tap.Accepted, Is.True, tap.Reason);
            var far = new AddSnowTap(0, SnowNodeKind.Hydrant, pipe.Id, SnowNet.Ft(700, 0)).Apply(tap.Document);
            Assert.That(far.Accepted, Is.True, far.Reason);
            var points = new List<PointMm>();
            AddSnowGuns.FillPoints(far.Document.Snow, pipe.Id, 3_048, points, new List<int>());
            Assert.That(points.Count, Is.EqualTo(1), "the hydrant under the standing gun is left; the other gets its gun");
            Assert.That(new AddSnowGuns(0, GunModel.Stick20, points).Apply(far.Document).Accepted, Is.True);
        }
    }
}
