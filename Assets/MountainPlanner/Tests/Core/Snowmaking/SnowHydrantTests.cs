using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using NUnit.Framework;

namespace MountainPlanner.Tests.Snowmaking
{
    /// <summary>
    /// Task 4.15's hydrant rule (owner 2026-11-19): a line laid with hydrants spaced along it also gets one at each free end, so a
    /// dead end is never bare; a player may add a hydrant anywhere else on a line; pipe past the last hydrant is ignored.
    /// </summary>
    public sealed class SnowHydrantTests
    {
        static DesignDocument Lay(SnowEnd from, SnowEnd to, int spacingMm, DesignDocument doc = null)
        {
            doc ??= DesignDocument.Empty(1);
            var route = new[] { SnowNet.Ft(0, 0), SnowNet.Ft(1000, 0) };
            var r = new AddSnowPipe(0, "Line", 8, route, from, to, spacingMm).Apply(doc);
            Assert.That(r.Accepted, Is.True, r.Reason);
            return r.Document;
        }

        [Test]
        public void ASpacedLineGetsAHydrantAtEachFreeEnd()
        {
            var doc = Lay(SnowEnd.Free(SnowNet.Ft(0, 0)), SnowEnd.Free(SnowNet.Ft(1000, 0)), 30_480);
            var net = doc.Snow;
            var pipe = net.Pipes.Single();
            var hydrants = net.HydrantsOn(pipe.Id);
            Assert.That(net.FindNode(pipe.From).Kind, Is.EqualTo(SnowNodeKind.Hydrant), "the start is free");
            Assert.That(net.FindNode(pipe.To).Kind, Is.EqualTo(SnowNodeKind.Hydrant), "the end is free");
            Assert.That(hydrants, Has.Member(net.FindNode(pipe.From)).And.Member(net.FindNode(pipe.To)));
            Assert.That(hydrants.Select(h => h.Label).Distinct().Count(), Is.EqualTo(hydrants.Count), "every hydrant has its own label");
            Assert.That(net.FindNode(pipe.To).Label, Is.EqualTo(hydrants.Max(h => h.Label)), "the far end is numbered last");
            Assert.That(net.TapsOn(pipe.Id).Count, Is.EqualTo(hydrants.Count - 2), "the ends are pipe ends, not taps");
        }

        [Test]
        public void AnUnspacedLineLeavesItsEndsAsTheyAre()
        {
            var net = Lay(SnowEnd.Free(SnowNet.Ft(0, 0)), SnowEnd.Free(SnowNet.Ft(1000, 0)), 0).Snow;
            var pipe = net.Pipes.Single();
            Assert.That(net.HydrantsOn(pipe.Id), Is.Empty);
            Assert.That(net.FindNode(pipe.To).Kind, Is.Not.EqualTo(SnowNodeKind.Hydrant));
        }

        [Test]
        public void FillHydrantsCoversTheEndHydrant()
        {
            var doc = Lay(SnowEnd.Free(SnowNet.Ft(0, 0)), SnowEnd.Free(SnowNet.Ft(1000, 0)), 30_480);
            var pipe = doc.Snow.Pipes.Single();
            var points = new System.Collections.Generic.List<PointMm>();
            AddSnowGuns.FillPoints(doc.Snow, pipe.Id, 3_048, points, new System.Collections.Generic.List<int>());
            Assert.That(points.Count, Is.EqualTo(doc.Snow.HydrantsOn(pipe.Id).Count), "one gun per hydrant, the ends included");
        }

        /// <summary>
        /// Finding F7 (owner 2026-12-02): branches laid by the command itself, mid-line and at a hydrant, compile for every
        /// document seed (the seed decides which line's ID sorts first), and water reaches their far ends.
        /// </summary>
        [Test]
        public void BranchesLaidOnALineCompileForEverySeed()
        {
            for (int seed = 1; seed <= 12; seed++)
            {
                var doc = Lay(SnowEnd.Free(SnowNet.Ft(0, 0)), SnowEnd.Free(SnowNet.Ft(1000, 0)), 30_480, DesignDocument.Empty((ulong)seed));
                var host = doc.Snow.Pipes.Single();
                var hydrant = doc.Snow.TapsOn(host.Id).First(t => t.Kind == SnowNodeKind.Hydrant);
                var mid = new AddSnowPipe(0, "Mid", 6, new[] { SnowNet.Ft(450, 0), SnowNet.Ft(450, 400) },
                                          SnowEnd.OnPipe(host.Id, SnowNet.Ft(450, 0)), SnowEnd.Free(SnowNet.Ft(450, 400)), 0).Apply(doc);
                Assert.That(mid.Accepted, Is.True, mid.Reason);
                var far = new PointMm(hydrant.At.X, hydrant.At.Y + 120_000);
                var atHydrant = new AddSnowPipe(0, "Hyd", 6, new[] { far, hydrant.At }, SnowEnd.Free(far), SnowEnd.OnNode(hydrant), 0).Apply(mid.Document);
                Assert.That(atHydrant.Accepted, Is.True, atHydrant.Reason);
                var net = atHydrant.Document.Snow;
                HydraulicGraph g = null;
                Assert.DoesNotThrow(() => g = HydraulicGraph.Compile(net, new Flat(), 0, 25_000, s => 0), $"seed {seed}");
                Assert.That(g.Diagnostics.Select(d => d.Code), Has.None.EqualTo(23), $"seed {seed}");
                Assert.That(g.LinkCount, Is.GreaterThanOrEqualTo(net.TapsOn(host.Id).Count + 3), $"seed {seed}: the host split at its taps, and both branches");
            }
        }

        /// <summary>
        /// Finding F7: a line whose hydrant carries a branch and a gun can be removed. The hydrant stays where it stood, a
        /// hydrant still, with its gun (as a junction its gun hung on "a hydrant that isn't there" and the removal was refused).
        /// </summary>
        [Test]
        public void RemovingALineKeepsAHydrantABranchEndsOnWithItsGun()
        {
            var doc = Lay(SnowEnd.Free(SnowNet.Ft(0, 0)), SnowEnd.Free(SnowNet.Ft(1000, 0)), 30_480);
            var host = doc.Snow.Pipes.Single();
            var hydrant = doc.Snow.TapsOn(host.Id).First(t => t.Kind == SnowNodeKind.Hydrant);
            var far = new PointMm(hydrant.At.X, hydrant.At.Y + 120_000);
            var r = new AddSnowPipe(0, "Branch", 6, new[] { hydrant.At, far }, SnowEnd.OnNode(hydrant), SnowEnd.Free(far), 0).Apply(doc);
            Assert.That(r.Accepted, Is.True, r.Reason);
            var guns = new AddSnowGuns(0, GunModel.Stick20, new[] { new PointMm(hydrant.At.X + 2_000, hydrant.At.Y - 2_000) }, new[] { 0 }).Apply(r.Document);
            Assert.That(guns.Accepted, Is.True, guns.Reason);
            Assert.That(guns.Document.Snow.Guns.Single().Hydrant, Is.EqualTo(hydrant.Id));
            var gone = new RemoveSnow(0, new[] { host.Id }).Apply(guns.Document);
            Assert.That(gone.Accepted, Is.True, gone.Reason);
            var left = gone.Document.Snow.FindNode(hydrant.Id);
            Assert.That(left, Is.Not.Null);
            Assert.That(left.Kind, Is.EqualTo(SnowNodeKind.Hydrant));
            Assert.That(left.IsTap, Is.False, "a free node now: its host line is gone");
            Assert.That(gone.Document.Snow.Guns.Single().Hydrant, Is.EqualTo(hydrant.Id), "the gun stays hooked up");
        }

        sealed class Flat : IGroundHeights
        {
            public bool TryHeightMm(PointMm p, out int heightMm) { heightMm = 0; return true; }
        }

        [Test]
        public void AHydrantCanBeAddedAnywhereOnALine()
        {
            var doc = Lay(SnowEnd.Free(SnowNet.Ft(0, 0)), SnowEnd.Free(SnowNet.Ft(1000, 0)), 0);
            var pipe = doc.Snow.Pipes.Single();
            var r = new AddSnowTap(0, SnowNodeKind.Hydrant, pipe.Id, SnowNet.Ft(437, 0)).Apply(doc);
            Assert.That(r.Accepted, Is.True, r.Reason);
            Assert.That(r.Document.Snow.HydrantsOn(pipe.Id).Single().At, Is.EqualTo(SnowNet.Ft(437, 0)));
        }
    }
}
