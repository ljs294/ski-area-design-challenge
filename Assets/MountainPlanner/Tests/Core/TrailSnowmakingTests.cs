using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Measure;
using NUnit.Framework;
using MountainPlanner.Domain.Snowmaking;
using static MountainPlanner.Tests.DesignTestKit;

namespace MountainPlanner.Tests
{
    // Task 4.16 commit 3 (SM-02 v4): every trail and shaped trail has a snowmaking schedule (Make snow, priority 1-5, target
    // 12-48 in). A new trail makes snow at priority 3 to 24 in; the shaped trail's wins; one undoable command sets any part
    // on many; split, join and Edit sections carry it; the design bytes keep it.
    public sealed class TrailSnowmakingTests
    {
        static DesignHistory New() => new DesignHistory(DesignDocument.Empty(0x4_16));

        static TrailId Add(DesignHistory h, string name, int x = 0)
        {
            var r = h.Submit(new AddTrail(h.Revision, name, TrailSettings.GradedRun, Straight(P(x, 3000), P(x, 1000)), P(x, 3000), P(x, 1000),
                                          WorkStage.Built, SlopeBands.Band.Blue));
            Assert.That(r.Accepted, Is.True, r.ToString());
            return new TrailId(r.Created[0]);
        }

        /// <summary>Two runs, "A" above and "B" below it, shaped into one trail.</summary>
        static (DesignHistory h, TrailId a, TrailId b) Shaped()
        {
            var h = New();
            var a = Add(h, "A");
            var rb = h.Submit(new AddTrail(h.Revision, "B", TrailSettings.GradedRun, Straight(P(0, 1000), P(0, 0)), P(0, 1000), P(0, 0), WorkStage.Built,
                                           SlopeBands.Band.Blue));
            Assert.That(rb.Accepted, Is.True, rb.ToString());
            var b = new TrailId(rb.Created[0]);
            var ts = Sections(h.Document);
            var route = TrailSectionsEdit.Route(ts, ts.TrailOf(a), ts.SegmentsOf(b)[0]);
            Assert.That(h.Submit(TrailSectionsEdit.Add(h.Document, h.Revision, ts, ts.TrailOf(a), route)).Accepted, Is.True);
            return (h, a, b);
        }

        [Test]
        public void SM02_ANewTrailMakesSnowAndOneCommandSetsManyAsOneUndoStep()
        {
            var h = New();
            var a = Add(h, "A");
            var b = Add(h, "B", 500);
            Assert.That(h.Document.FindTrail(a).Snowmaking, Is.EqualTo(new TrailSnowmaking(true, 3, 24)), "owner 2026-12-04: on, 3, 24 in");
            Assert.That(h.Document.FindTrail(a).Snowmaking.IsDefault, Is.True);
            var off = h.Submit(new SetTrailSnowmaking(h.Revision, new[] { a, b }, null, make: false));
            Assert.That(off.Accepted, Is.True, off.ToString());
            Assert.That(h.Document.Trails.All(t => !t.Snowmaking.Make), Is.True);
            Assert.That(h.Document.Trails.All(t => t.Snowmaking.Priority == 3 && t.Snowmaking.TargetIn == 24), Is.True, "null parts keep theirs");
            Assert.That(h.Document.FindTrail(a).Settings, Is.EqualTo(TrailSettings.GradedRun), "the schedule never touches the settings");
            var more = h.Submit(new SetTrailSnowmaking(h.Revision, new[] { a }, null, priority: 1, targetIn: 48));
            Assert.That(more.Accepted, Is.True, more.ToString());
            Assert.That(h.Document.FindTrail(a).Snowmaking, Is.EqualTo(new TrailSnowmaking(false, 1, 48)));
            Assert.That(h.Undo(), Is.True);
            Assert.That(h.Undo(), Is.True);
            Assert.That(h.Document.Trails.All(t => t.Snowmaking.IsDefault), Is.True, "one undo step for both trails");
            Assert.That(new SetTrailSnowmaking(0, null, null, make: false).Label, Is.EqualTo("Stop making snow"));
            Assert.That(new SetTrailSnowmaking(0, null, null, make: true).Label, Is.EqualTo("Make snow"));
            Assert.That(new SetTrailSnowmaking(0, null, null, priority: 2).Label, Is.EqualTo("Snowmaking priority 2"));
            Assert.That(new SetTrailSnowmaking(0, null, null, targetIn: 36).Label, Is.EqualTo("Snowmaking target 36 in"));
        }

        [Test]
        public void SM02_TheShapedTrailsScheduleWins()
        {
            var (h, a, b) = Shaped();
            Assert.That(h.Submit(new SetTrailSnowmaking(h.Revision, new[] { a, b }, null, make: false)).Accepted, Is.True);
            Assert.That(h.Document.Lines.Single().Snowmaking.Make, Is.True, "the runs' own schedules don't touch the shaped trail's");
            var pri = h.Submit(SetTrailSnowmaking.For(h.Revision, Sections(h.Document).TrailOf(a), priority: 5));
            Assert.That(pri.Accepted, Is.True, pri.ToString());
            Assert.That(h.Document.Lines.Single().Snowmaking, Is.EqualTo(new TrailSnowmaking(true, 5, 24)));
            Assert.That(h.Document.FindTrail(a).Snowmaking.Priority, Is.EqualTo(3), "For goes to the shaped trail, not the run");
        }

        [Test]
        public void SM02_EditSectionsSplitAndJoinCarryTheSchedule()
        {
            var (h, a, b) = Shaped();
            Assert.That(h.Submit(SetTrailSnowmaking.For(h.Revision, Sections(h.Document).TrailOf(a), false, 2, 36)).Accepted, Is.True);
            var ts = Sections(h.Document);
            Assert.That(h.Submit(TrailSectionsEdit.Rename(h.Document, h.Revision, ts, ts.TrailOf(a), "Renamed")).Accepted, Is.True);
            ts = Sections(h.Document);
            var takeOut = h.Submit(TrailSectionsEdit.TakeOut(h.Document, h.Revision, ts, ts.TrailOf(a), ts.SegmentsOf(b)[0]));
            Assert.That(takeOut.Accepted, Is.True, takeOut.ToString());
            Assert.That(h.Document.FindLine(Sections(h.Document).TrailOf(a).Line.Id).Snowmaking, Is.EqualTo(new TrailSnowmaking(false, 2, 36)),
                        "rename and take-out keep it on the trail that shrinks");

            var g = New();
            var run = Add(g, "Solo");
            Assert.That(g.Submit(new SetTrailSnowmaking(g.Revision, new[] { run }, null, false, 4, 12)).Accepted, Is.True);
            var split = g.Submit(new SplitTrail(g.Revision, run, P(0, 2000), 0, -1000));
            Assert.That(split.Accepted, Is.True, split.ToString());
            var lower = new TrailId(split.Created[0]);
            Assert.That(g.Document.FindTrail(lower).Snowmaking, Is.EqualTo(new TrailSnowmaking(false, 4, 12)), "the lower part comes along");
            Assert.That(g.Submit(new JoinTrails(g.Revision, run, lower)).Accepted, Is.True);
            Assert.That(g.Document.FindTrail(run).Snowmaking, Is.EqualTo(new TrailSnowmaking(false, 4, 12)));
            var gs = Sections(g.Document);
            Assert.That(g.Submit(TrailSectionsEdit.Rename(g.Document, g.Revision, gs, gs.TrailOf(run), "Named")).Accepted, Is.True);
            Assert.That(g.Document.Lines.Single().Snowmaking, Is.EqualTo(new TrailSnowmaking(false, 4, 12)),
                        "a run's own trail renamed into a shaped one keeps the run's schedule");
        }

        [Test]
        public void SM02_TheDesignBytesKeepTheSchedule()
        {
            var (h, a, b) = Shaped();
            Assert.That(h.Submit(new SetTrailSnowmaking(h.Revision, new[] { b }, null, false, 1, 18)).Accepted, Is.True);
            Assert.That(h.Submit(SetTrailSnowmaking.For(h.Revision, Sections(h.Document).TrailOf(a), true, 5, 48)).Accepted, Is.True);
            var back = DesignBytes.Decode(DesignBytes.Encode(h.Document));
            Assert.That(back.FindTrail(b).Snowmaking, Is.EqualTo(new TrailSnowmaking(false, 1, 18)));
            Assert.That(back.FindTrail(a).Snowmaking.IsDefault, Is.True);
            Assert.That(back.Lines.Single().Snowmaking, Is.EqualTo(new TrailSnowmaking(true, 5, 48)));
            Assert.That(DesignBytes.Same(DesignBytes.Encode(back), DesignBytes.Encode(h.Document)), Is.True);
        }

        /// <summary>A design with one run "A" and four guns (Auto, On, Off, Auto) on a line from a pump house.</summary>
        static (DesignHistory h, TrailId a, SnowId[] guns) WithGuns()
        {
            var n = new Snowmaking.SnowNet();
            var house = n.House(0, -500, 0, PumpSpec.House);
            var pipe = n.Pipe(house, n.Node(SnowNodeKind.Junction, 0, 500), 10);
            var overs = new[] { GunOverride.Auto, GunOverride.On, GunOverride.Off, GunOverride.Auto };
            var guns = overs.Select((o, i) => n.Gun(n.Tap(SnowNodeKind.Hydrant, pipe, 0, -300 + i * 200), o).Id).ToArray();
            var h = new DesignHistory(DesignDocument.Empty(0x4_16).WithSnow(n.Network()));
            return (h, Add(h, "A"), guns);
        }

        static GunOverride[] Overrides(DesignHistory h, SnowId[] guns) => guns.Select(g => h.Document.Snow.FindGun(g).Override).ToArray();

        [Test]
        public void SM02_TheTrailsSwitchResetsItsGunsAndHandChangesStickUntilTheNext()
        {
            var (h, a, guns) = WithGuns();
            var off = h.Submit(new SetTrailSnowmaking(h.Revision, new[] { a }, null, make: false, guns: guns));
            Assert.That(off.Accepted, Is.True, off.ToString());
            Assert.That(Overrides(h, guns), Is.All.EqualTo(GunOverride.Off), "Make snow off: every gun on the trail Off, On included");

            Assert.That(h.Submit(new SetGunOverride(h.Revision, new[] { guns[1] }, GunOverride.Auto)).Accepted, Is.True);
            Assert.That(h.Document.Snow.FindGun(guns[1]).Override, Is.EqualTo(GunOverride.Auto), "a hand change on an off trail sticks");
            Assert.That(h.Submit(new SetTrailSnowmaking(h.Revision, new[] { a }, null, priority: 5, targetIn: 36, guns: guns)).Accepted, Is.True);
            Assert.That(h.Document.Snow.FindGun(guns[1]).Override, Is.EqualTo(GunOverride.Auto), "priority and target reset nothing");
            h.Submit(new SetTrailSnowmaking(h.Revision, new[] { a }, null, make: false, guns: guns));
            Assert.That(h.Document.Snow.FindGun(guns[1]).Override, Is.EqualTo(GunOverride.Auto), "Make snow already off: nothing is reset");

            var on = h.Submit(new SetTrailSnowmaking(h.Revision, new[] { a }, null, make: true, guns: guns));
            Assert.That(on.Accepted, Is.True, on.ToString());
            Assert.That(Overrides(h, guns), Is.All.EqualTo(GunOverride.Auto), "Make snow on: every gun Auto");
            Assert.That(h.Undo(), Is.True);
            Assert.That(Overrides(h, guns), Is.EqualTo(new[] { GunOverride.Off, GunOverride.Auto, GunOverride.Off, GunOverride.Off }),
                        "the switch and its guns are one undo step");
        }

        [Test]
        public void SM02v6_NoTargetIsAChoiceLikeAnyDepth()
        {
            Assert.That(TrailSnowmaking.NoTarget, Is.EqualTo(0));
            Assert.That(TrailSnowmaking.Targets, Is.EqualTo(new byte[] { 12, 18, 24, 36, 48, TrailSnowmaking.NoTarget }), "the depths, then no target");
            Assert.That(TrailSnowmaking.Default.TargetIn, Is.EqualTo(24), "a new trail still aims for 24 in");
            Assert.That(TrailSnowmaking.Default.HasTarget, Is.True);
            var h = New();
            var a = Add(h, "A");
            var cmd = new SetTrailSnowmaking(h.Revision, new[] { a }, null, targetIn: TrailSnowmaking.NoTarget);
            Assert.That(cmd.Label, Is.EqualTo("No snowmaking target"));
            Assert.That(h.Submit(cmd).Accepted, Is.True);
            var s = h.Document.FindTrail(a).Snowmaking;
            Assert.That(s.HasTarget, Is.False);
            Assert.That(s, Is.EqualTo(new TrailSnowmaking(true, 3, TrailSnowmaking.NoTarget)), "nothing else moved");
            Assert.That(DesignRules.SnowmakingProblem(s), Is.Null);
            StringAssert.Contains("no target", s.ToString());
            var back = DesignBytes.Decode(DesignBytes.Encode(h.Document));
            Assert.That(back.FindTrail(a).Snowmaking, Is.EqualTo(s), "the design bytes keep it (shape 20, no new shape)");
            Assert.That(h.Undo(), Is.True);
            Assert.That(h.Document.FindTrail(a).Snowmaking.IsDefault, Is.True, "one undo step");
        }

        [Test]
        public void SM02_UnknownTrailsAndBadValuesAreRefused()
        {
            var h = New();
            var a = Add(h, "A");
            Assert.That(h.Submit(new SetTrailSnowmaking(h.Revision, new[] { new TrailId(a.Value + 99) }, null, make: false)).Accepted, Is.False);
            Assert.That(h.Submit(new SetTrailSnowmaking(h.Revision, new[] { a }, null, priority: 0)).Accepted, Is.False);
            Assert.That(h.Submit(new SetTrailSnowmaking(h.Revision, new[] { a }, null, priority: 6)).Accepted, Is.False);
            Assert.That(h.Submit(new SetTrailSnowmaking(h.Revision, new[] { a }, null, targetIn: 30)).Accepted, Is.False);
            Assert.That(h.Submit(new SetTrailSnowmaking(h.Revision, new[] { a }, null)).Accepted, Is.False, "nothing to change");
            Assert.That(DesignRules.SnowmakingProblem(new TrailSnowmaking(true, 0, 24)), Is.Not.Null);
            Assert.That(DesignRules.SnowmakingProblem(TrailSnowmaking.Default), Is.Null);
            Assert.That(h.Document.FindTrail(a).Snowmaking.IsDefault, Is.True, "nothing changed");
        }
    }
}
