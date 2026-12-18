using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using SimDesign = MountainPlanner.Simulation.SimDesign;
using NUnit.Framework;
using static MountainPlanner.Tests.DesignTestKit;

namespace MountainPlanner.Tests.Snowmaking
{
    /// <summary>
    /// Bug Bash 2 BB104 (placing snow guns lagged on every click): a snowmaking edit is known as one (so everything that
    /// reads only the trails and lifts stands still), and the edit itself is cheap on a big network. The shortcuts give
    /// exactly the answers the long way gives; these tests hold the two together.
    /// </summary>
    public sealed class SnowEditSpeedTests
    {
        /// <summary><see cref="SolveBench"/>'s network (500 hydrants, about 200 pipes, 4 houses) with a run and no guns.</summary>
        static DesignDocument Bench(out List<SnowGun> guns)
        {
            var net = SolveBench.Build().Network;
            guns = net.Guns.ToList();
            var doc = DesignDocument.Empty(0xBB104).WithSnow(net);
            var bare = new RemoveSnow(0, guns.Select(g => g.Id).ToList()).Apply(doc);
            Assert.That(bare.Accepted, Is.True, bare.Reason);
            var run = new AddTrail(0, "Run", TrailSettings.GradedRun, Straight(P(0, 1000), P(0, 0)), null, null, WorkStage.Plan, Sign).Apply(bare.Document);
            Assert.That(run.Accepted, Is.True, run.Reason);
            return run.Document;
        }

        [Test]
        public void BB104_ASnowmakingEditLeavesEveryOtherPartTheVerySame()
        {
            var doc = Bench(out var guns);
            var nodes = TrailNodes.Of(doc);
            var pipe = doc.Snow.Pipes[0];

            var gun = new AddSnowGuns(0, GunModel.Stick20, new[] { guns[0].At }).Apply(doc);
            Assert.That(gun.Accepted, Is.True, gun.Reason);
            Assert.That(gun.Document.SameButSnow(doc), Is.True, "a gun placed");
            Assert.That(doc.SameButSnow(gun.Document), Is.True, "and its undo");
            Assert.That(gun.Document.Trails, Is.SameAs(doc.Trails));
            Assert.That(gun.Document.Lifts, Is.SameAs(doc.Lifts));
            Assert.That(gun.Document.Snow.Nodes, Is.SameAs(doc.Snow.Nodes), "a gun moves no node");
            Assert.That(gun.Document.Snow.Pipes, Is.SameAs(doc.Snow.Pipes), "or pipe");
            Assert.That(gun.Document.Snow.Houses, Is.SameAs(doc.Snow.Houses), "or house");
            Assert.That(TrailNodes.Of(gun.Document), Is.SameAs(nodes), "the trail nodes are kept, not worked out again");
            Assert.That(BuildingEarthwork.PadsDiffer(doc, gun.Document), Is.False, "a gun lays no pad");

            var mid = SnowGeometry.At(pipe.Route, SnowGeometry.Length(pipe.Route) * 0.11);
            var tap = new AddSnowTap(0, SnowNodeKind.Hydrant, pipe.Id, mid).Apply(doc);
            Assert.That(tap.Accepted, Is.True, tap.Reason);
            Assert.That(tap.Document.SameButSnow(doc), Is.True, "a hydrant added");
            Assert.That(tap.Document.Snow.Guns, Is.SameAs(doc.Snow.Guns), "a hydrant moves no gun");

            var line = new AddSnowPipe(0, "Spur", 6, new[] { SnowNet.Ft(50, 5000), SnowNet.Ft(50, 5400) },
                                       SnowEnd.Free(SnowNet.Ft(50, 5000)), SnowEnd.Free(SnowNet.Ft(50, 5400)), SnowRules.DefaultSpacingMm).Apply(doc);
            Assert.That(line.Accepted, Is.True, line.Reason);
            Assert.That(line.Document.SameButSnow(doc), Is.True, "a water line laid");

            var gone = new RemoveSnow(0, new[] { gun.Document.Snow.Guns[0].Id }).Apply(gun.Document);
            Assert.That(gone.Accepted, Is.True, gone.Reason);
            Assert.That(gone.Document.SameButSnow(doc), Is.True, "a gun removed");

            // Anything else is a whole change.
            var trail = new AddTrail(0, "Run 2", TrailSettings.GradedRun, Straight(P(500, 1000), P(500, 0)), null, null, WorkStage.Plan, Sign).Apply(doc);
            Assert.That(trail.Accepted, Is.True, trail.Reason);
            Assert.That(trail.Document.SameButSnow(doc), Is.False, "a trail painted");
            var hours = new SetResortHours(0, new DayHours(9 * 3600, 15 * 3600 + 45 * 60, 16 * 3600)).Apply(doc);
            Assert.That(hours.Accepted, Is.True, hours.Reason);
            Assert.That(hours.Document.SameButSnow(doc), Is.False, "the hours changed");
            var groomer = new BuyGroomer(0, GroomerModel.S400, GroomerDrive.Diesel).Apply(doc);
            Assert.That(groomer.Accepted, Is.True, groomer.Reason);
            Assert.That(groomer.Document.SameButSnow(doc), Is.False, "a groomer bought");
            Assert.That(doc.SameButSnow(null), Is.False);
            Assert.That(doc.SameButSnow(DesignDocument.Empty(1)), Is.False, "another design");
        }

        [Test]
        public void BB104_TheGunOnAHydrantIsFoundAsTheScanFoundIt()
        {
            var net = SolveBench.Build().Network;
            foreach (var n in net.Nodes)
            {
                SnowGun scan = null;
                foreach (var g in net.Guns) if (g.Hydrant == n.Id) { scan = g; break; }
                Assert.That(net.GunOn(n.Id), Is.SameAs(scan), $"node {n.Id.Value:x}");
            }
            Assert.That(net.GunOn(SnowId.None), Is.Null);
            // A broken network with two guns on one hydrant gives the first in ID order, as the scan did.
            var first = net.Guns[0];
            var twin = net.Put(new SnowGun(new SnowId(0xFFFF_0000), first.Model, first.At, first.Hydrant, 0, GunOverride.Auto));
            Assert.That(twin.GunOn(first.Hydrant), Is.SameAs(first));
        }

        [Test]
        public void BB104_CheckingOnlyWhatChangedGivesTheWholeChecksAnswer()
        {
            var doc = Bench(out var guns);
            var before = doc.Snow;
            Assert.That(SnowRules.NetworkProblem(before), Is.Null, "the bench holds every rule");

            // Good edits: nothing to report either way.
            var gun = new AddSnowGuns(0, GunModel.Stick20, new[] { guns[0].At, guns[1].At }).Apply(doc).Document.Snow;
            Assert.That(SnowRules.NetworkProblem(gun, null, before), Is.EqualTo(SnowRules.NetworkProblem(gun)));
            Assert.That(SnowRules.NetworkProblem(gun, null, before), Is.Null);

            // Broken ones, of every part: the same words from both.
            var hydrant = before.Nodes.First(n => n.Kind == SnowNodeKind.Hydrant);
            var far = before.Nodes.Last(n => n.Kind == SnowNodeKind.Hydrant);
            var pipe = before.Pipes[0];
            var house = before.Houses[0];
            var broken = new (string What, SnowNetwork Net)[]
            {
                ("a hose too long", before.Put(new SnowGun(new SnowId(0xFFFF_0001), GunModel.Stick20, hydrant.At, far.Id, 0, GunOverride.Auto))),
                ("two guns on a hydrant", gun.Put(new SnowGun(new SnowId(0xFFFF_0002), GunModel.Stick20, guns[0].At, guns[0].Hydrant, 0, GunOverride.Auto))),
                ("a gun on a hydrant that isn't there", before.Put(new SnowGun(new SnowId(0xFFFF_0003), GunModel.Stick20, hydrant.At, new SnowId(0xDEAD), 0, GunOverride.Auto))),
                ("a hydrant off its pipe", before.Put(hydrant.WithHost(hydrant.Host, SnowNet.Ft(-900, -900)))),
                ("a pipe of no size", before.Put(pipe.WithDiameter(7))),
                ("a pipe's end moved off its route", before.Put(before.FindNode(pipe.From).WithHost(default, SnowNet.Ft(-900, -900)))),
                ("a house with no footprint", before.Put(new PumpHouse(house.Id, house.Name, house.Centre, house.BearingCentideg, 0, 0, house.Source, house.CompressorCfm, house.Foundation))),
                ("a house gone from under its node", before.Without(house.Id)),
                ("a hydrant gone from under its gun", gun.Without(guns[0].Hydrant)),
            };
            foreach (var (what, net) in broken)
            {
                string whole = SnowRules.NetworkProblem(net);
                Assert.That(whole, Is.Not.Null, what + ": the whole check sees it");
                Assert.That(SnowRules.NetworkProblem(net, null, before), Is.EqualTo(whole), what + " (against the bench)");
                Assert.That(SnowRules.NetworkProblem(net, null, gun), Is.EqualTo(whole), what + " (against the bench with guns)");
            }
        }

        [Test]
        public void BB104_ACommandTriedOnceIsNotRunAgain()
        {
            var doc = Bench(out var guns);
            var h = new DesignHistory(doc);
            var cmd = new AddSnowGuns(h.Revision, GunModel.Stick20, new[] { guns[0].At });
            var tried = cmd.Apply(h.Document);
            var r = h.Submit(cmd, null, h.Document, tried);
            Assert.That(r, Is.SameAs(tried), "the trial's own result is taken");
            Assert.That(h.Document, Is.SameAs(tried.Document));
            Assert.That(h.Undo(), Is.True);
            Assert.That(h.Document, Is.SameAs(doc), "one undo step, as ever");

            // A trial on another document isn't this one's: the command runs here.
            var other = new AddSnowGuns(h.Revision, GunModel.Stick20, new[] { guns[1].At });
            var stale = other.Apply(tried.Document);
            var again = h.Submit(other, null, tried.Document, stale);
            Assert.That(again.Accepted, Is.True, again.Reason);
            Assert.That(again, Is.Not.SameAs(stale));
            Assert.That(h.Document.Snow.Guns.Count, Is.EqualTo(1), "the gun of the document it ran on, not the trial's two");
        }

        /// <summary>SI-22 holds across the shortcut: the simulation's inputs made again for a snowmaking-only revision carry
        /// that revision's own number and hash, exactly as the whole builder gives, on the very same lifts.</summary>
        [Test]
        public void BB104_TheSimulationsInputsGoAgainUnderTheNewRevisionsOwnHash()
        {
            var doc = Bench(out var guns);
            var made = SimDesign.From(new DesignSnapshot(7, doc));
            var next = new AddSnowGuns(0, GunModel.Stick20, new[] { guns[0].At }).Apply(doc).Document;
            var whole = SimDesign.From(new DesignSnapshot(8, next));
            var again = made.WithRevision(new DesignSnapshot(8, next));
            Assert.That(again.Revision, Is.EqualTo(whole.Revision));
            Assert.That(again.RevisionHash, Is.EqualTo(whole.RevisionHash), "the new document's own hash");
            Assert.That(again.RevisionHash, Is.Not.EqualTo(made.RevisionHash), "a gun is in the design's bytes");
            Assert.That(again.ResortSeed, Is.EqualTo(whole.ResortSeed));
            Assert.That(again.Hours, Is.EqualTo(whole.Hours));
            Assert.That(again.Lifts, Is.SameAs(made.Lifts), "the same lifts, not built again");
            Assert.That(again.Lifts.Length, Is.EqualTo(whole.Lifts.Length));
            Assert.That(again.BuiltTrails, Is.EqualTo(whole.BuiltTrails));
            Assert.That(again.Network, Is.SameAs(made.Network));
        }

        /// <summary>
        /// Bug Bash 2 BB109 (choosing a trail's grooming or snowmaking setting froze the game for a second): such a choice
        /// is known as one, so everything built, drawn and skied stands still across it; any other change to a trail is
        /// still a whole change.
        /// </summary>
        [Test]
        public void BB109_AGroomingOrSnowmakingSettingIsKnownAsOne()
        {
            var doc = Bench(out var guns);
            var run = doc.Trails[0];
            var runs = new[] { run.Id };

            var groom = new SetTrailGrooming(0, runs, null, GroomSetting.Never, GroomPriority.High).Apply(doc);
            Assert.That(groom.Accepted, Is.True, groom.Reason);
            Assert.That(groom.Document.Trails[0].Grooming, Is.Not.EqualTo(run.Grooming));
            Assert.That(groom.Document.SameButSnow(doc), Is.False, "the trail is another object");
            Assert.That(groom.Document.SameButSnowAndUpkeep(doc), Is.True, "a grooming setting chosen");
            Assert.That(doc.SameButSnowAndUpkeep(groom.Document), Is.True, "and its undo");
            Assert.That(groom.Document.Trails[0].Shape, Is.SameAs(run.Shape), "the same shape, not a copy");
            Assert.That(groom.Document.Lifts, Is.SameAs(doc.Lifts));
            Assert.That(groom.Document.Snow, Is.SameAs(doc.Snow));

            var snow = new SetTrailSnowmaking(0, runs, null, priority: 1, targetIn: 36).Apply(doc);
            Assert.That(snow.Accepted, Is.True, snow.Reason);
            Assert.That(snow.Document.Trails[0].Snowmaking, Is.Not.EqualTo(run.Snowmaking));
            Assert.That(snow.Document.SameButSnowAndUpkeep(doc), Is.True, "a snowmaking priority and target chosen");

            // Several such steps, and the guns that follow a trail's Make snow, are still only that.
            var off = new SetTrailSnowmaking(0, runs, null, make: !run.Snowmaking.Make).Apply(groom.Document);
            Assert.That(off.Accepted, Is.True, off.Reason);
            var gun = new AddSnowGuns(0, GunModel.Stick20, new[] { guns[0].At }).Apply(off.Document);
            Assert.That(gun.Accepted, Is.True, gun.Reason);
            Assert.That(gun.Document.SameButSnowAndUpkeep(doc), Is.True, "grooming, Make snow and a gun");
            Assert.That(doc.SameButSnowAndUpkeep(doc), Is.True, "and a design is the same as itself");

            // Anything else about a trail is a whole change.
            var named = new RenameTrail(0, run.Id, "Another name").Apply(doc);
            Assert.That(named.Accepted, Is.True, named.Reason);
            Assert.That(named.Document.SameButSnowAndUpkeep(doc), Is.False, "a name is drawn");
            var closed = new SetTrailSwitch(0, runs, null, TrailSwitch.Closed).Apply(doc);
            Assert.That(closed.Accepted, Is.True, closed.Reason);
            Assert.That(closed.Document.SameButSnowAndUpkeep(doc), Is.False, "a switch is skied (it has its own quick way)");
            var mown = new SetTrailMowing(0, runs, null, TrailMowing.EveryAutumn).Apply(doc);
            Assert.That(mown.Accepted, Is.True, mown.Reason);
            Assert.That(mown.Document.SameButSnowAndUpkeep(doc), Is.False, "the mowing is drawn");
            var second = new AddTrail(0, "Second", TrailSettings.GradedRun, Straight(P(500, 1000), P(500, 0)), null, null, WorkStage.Plan, Sign).Apply(doc);
            Assert.That(second.Accepted, Is.True, second.Reason);
            Assert.That(second.Document.SameButSnowAndUpkeep(doc), Is.False, "a trail added");
            Assert.That(doc.SameButSnowAndUpkeep(second.Document), Is.False, "or taken away");
            Assert.That(doc.SameButSnowAndUpkeep(null), Is.False);

            // A shaped trail's settings win over its runs': the same for it (a copy holds a copy of its spans).
            var shaped = new ShapeTrails(0, new[] { new TrailLine(TrailLineId.Of(doc.Seed, run.Id), "Shaped", new[] { Span.Whole(run.Id) }) }).Apply(doc);
            Assert.That(shaped.Accepted, Is.True, shaped.Reason);
            Assert.That(shaped.Document.SameButSnowAndUpkeep(doc), Is.False, "a trail shaped");
            var lines = new[] { shaped.Document.Lines[0].Id };
            var lineGroom = new SetTrailGrooming(0, null, lines, GroomSetting.EveryNight, null).Apply(shaped.Document);
            Assert.That(lineGroom.Accepted, Is.True, lineGroom.Reason);
            Assert.That(lineGroom.Document.Lines[0].Grooming, Is.Not.EqualTo(shaped.Document.Lines[0].Grooming));
            Assert.That(lineGroom.Document.SameButSnowAndUpkeep(shaped.Document), Is.True, "a shaped trail's grooming chosen");
            var lineSnow = new SetTrailSnowmaking(0, null, lines, targetIn: 48).Apply(lineGroom.Document);
            Assert.That(lineSnow.Accepted, Is.True, lineSnow.Reason);
            Assert.That(lineSnow.Document.SameButSnowAndUpkeep(shaped.Document), Is.True, "and its snowmaking target");
            var lineNamed = lineSnow.Document.PutLine(lineSnow.Document.Lines[0].WithName("Another name"));
            Assert.That(lineNamed.SameButSnowAndUpkeep(lineSnow.Document), Is.False, "its name is drawn");
            var lineClosed = new SetTrailSwitch(0, null, lines, TrailSwitch.Closed).Apply(lineSnow.Document);
            Assert.That(lineClosed.Accepted, Is.True, lineClosed.Reason);
            Assert.That(lineClosed.Document.SameButSnowAndUpkeep(lineSnow.Document), Is.False, "its switch is skied");

            // The simulation's inputs go again under the new revision's own hash, as for a snowmaking edit.
            var made = SimDesign.From(new DesignSnapshot(7, doc));
            var whole = SimDesign.From(new DesignSnapshot(8, groom.Document));
            var again = made.WithRevision(new DesignSnapshot(8, groom.Document));
            Assert.That(again.RevisionHash, Is.EqualTo(whole.RevisionHash), "the new document's own hash");
            Assert.That(again.RevisionHash, Is.Not.EqualTo(made.RevisionHash), "a setting is in the design's bytes");
            Assert.That(again.BuiltTrails, Is.EqualTo(whole.BuiltTrails));
            Assert.That(again.Lifts.Length, Is.EqualTo(whole.Lifts.Length));
        }

        /// <summary>A hundred guns placed one click each on the 500-hydrant bench, as the tool submits them. The budget is a
        /// tenth of a frame a click, so the command never shows; it was about 1 ms a click before (the whole network checked,
        /// every hydrant scanned against every gun).</summary>
        [Test]
        public void BB104_AHundredGunsPlacedOnTheBigNetworkWithinBudget()
        {
            var doc = Bench(out var guns);
            var h = new DesignHistory(doc);
            // Warm: the first run compiles the code.
            new AddSnowGuns(0, GunModel.Stick20, new[] { guns[499].At }).Apply(doc);
            var watch = Stopwatch.StartNew();
            for (int i = 0; i < 400; i++)
            {
                var r = h.Submit(new AddSnowGuns(h.Revision, GunModel.Stick20, new[] { guns[i].At }));
                if (!r.Accepted) Assert.Fail($"gun {i}: {r.Reason}");
            }
            double each = watch.Elapsed.TotalMilliseconds / 400;
            Assert.That(h.Document.Snow.Guns.Count, Is.EqualTo(400));
            Assert.That(h.Document.Snow.Guns.All(g => !g.Hydrant.IsNone), Is.True, "every one hooked to its hydrant");
            Assert.That(h.Document.Snow.Guns.Select(g => g.Hydrant).Distinct().Count(), Is.EqualTo(400), "each to its own");
            Budget.AtMost(each, 2.0, "BB104: one gun placed among up to 400 on 500 hydrants");
        }
    }
}
