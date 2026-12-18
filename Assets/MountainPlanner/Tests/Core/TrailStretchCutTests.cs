using System.Collections.Generic;
using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Edits;
using NUnit.Framework;
using static MountainPlanner.Tests.DesignTestKit;

namespace MountainPlanner.Tests
{
    // BB36 (owner, 2026-12-09): Remove takes out the shaped trail picked, its stretch of the run and nothing else.
    public sealed class TrailStretchCutTests
    {
        static readonly EarthworkSite Site = new EarthworkSite(new EditLattice(-5000, 5000), 0, 0);

        static TrailId Painted(DesignHistory h, string name, int widthFt, params PointMm[] through)
        {
            var shape = TrailShape.FromStrokes(null, new[] { new Stroke(Ft(widthFt), false, through) });
            var r = h.Submit(new AddTrail(h.Revision, name, TrailSettings.GradedRun, shape, through[0], through[through.Length - 1], WorkStage.Built, Sign));
            Assert.That(r.Accepted, Is.True, r.ToString());
            return new TrailId(r.Created[0]);
        }

        static void Submit(DesignHistory h, DesignCommand cmd)
        {
            Assert.That(cmd, Is.Not.Null, "a command");
            var r = h.Submit(cmd);
            Assert.That(r.Accepted, Is.True, r.ToString());
        }

        static TrailSections Sections(DesignHistory h) => TrailSections.Build(h.Document, new TrailNetworkGeometry(Site));

        // Main runs straight down 3,000 ft, 100 ft wide, cut at the given points (ft up from the bottom).
        static (DesignHistory h, TrailId main) MainRun(params int[] cutsFt)
        {
            var h = new DesignHistory(DesignDocument.Empty(0x5EED_BB36));
            var main = Painted(h, "Main", 100, P(0, 3000), P(0, 0));
            foreach (int y in cutsFt) Submit(h, TrailSectionsEdit.Cut(h.Revision, main, P(0, y)));
            return (h, main);
        }

        static ResolvedTrail Named(TrailSections ts, string name) => ts.Trails.Single(t => t.Name == name);

        static RemoveTrailStretches Remove(DesignHistory h, ResolvedTrail trail)
        {
            var ts = Sections(h);
            var cmd = TrailStretchCut.Remove(h.Revision, h.Document, ts.Trails.Single(t => t.Name == trail.Name), ts, new TrailNetworkGeometry(Site), Site, out string problem);
            Assert.That(problem, Is.Null);
            return cmd;
        }

        [Test]
        public void BB36_RemovingASplitOffTrailLeavesTheTrailItCameFrom()
        {
            var (h, main) = MainRun(1500);
            var ts = Sections(h);
            var whole = ts.TrailOf(main);
            var lower = whole.Segments.OrderByDescending(s => s.StartMm).First();
            Submit(h, TrailSectionsEdit.TakeOut(h.Document, h.Revision, ts, whole, lower, "Split"));
            ts = Sections(h);
            Assert.That(ts.Trails.Select(t => t.Name), Is.EquivalentTo(new[] { "Main", "Split" }), "the owner's case: two trails on one run");
            var before = h.Document.FindTrail(main).Shape.Mask;

            Submit(h, Remove(h, Named(ts, "Split")));
            var run = h.Document.FindTrail(main);
            Assert.That(run, Is.Not.Null, "Main's run stays");
            Assert.That(h.Document.Trails.Count, Is.EqualTo(1), "no new run: nothing is left below the stretch");
            Assert.That(run.Shape.Mask.ContainsAt(0, DesignUnits.FeetToMm(2500) / 1000.0), Is.True, "Main's paint above the cut stays");
            Assert.That(run.Shape.Mask.ContainsAt(0, DesignUnits.FeetToMm(500) / 1000.0), Is.False, "Split's paint goes");
            Assert.That(run.Shape.Mask.Cells, Is.LessThan(before.Cells * 0.6).And.GreaterThan(before.Cells * 0.4));
            Assert.That(run.Tail.Value.Y, Is.EqualTo(Ft(1500)).Within(Ft(5)), "Main now ends at the cut");
            ts = Sections(h);
            Assert.That(ts.Trails.Select(t => t.Name), Is.EqualTo(new[] { "Main" }), "Main is still a trail");
        }

        [Test]
        public void BB36_RemovingTheTrailAboveLeavesTheSplitOffOne()
        {
            var (h, main) = MainRun(1500);
            var ts = Sections(h);
            var whole = ts.TrailOf(main);
            var lower = whole.Segments.OrderByDescending(s => s.StartMm).First();
            Submit(h, TrailSectionsEdit.TakeOut(h.Document, h.Revision, ts, whole, lower, "Split"));
            Submit(h, Remove(h, Named(Sections(h), "Main")));

            var run = h.Document.Trails.Single();
            Assert.That(run.Shape.Mask.ContainsAt(0, DesignUnits.FeetToMm(500) / 1000.0), Is.True, "Split's paint stays");
            Assert.That(run.Shape.Mask.ContainsAt(0, DesignUnits.FeetToMm(2500) / 1000.0), Is.False, "Main's goes");
            Assert.That(run.Head.Value.Y, Is.EqualTo(Ft(1500)).Within(Ft(5)), "the run now starts at the cut");
            Assert.That(Sections(h).Trails.Select(t => t.Name), Is.EqualTo(new[] { "Split" }));
        }

        // BB126: a shaped trail that goes hands its grooming down to the run it leaves on its own; one that stays doesn't.
        [Test]
        public void BB126_AShapedTrailThatGoesHandsItsSettingsDown()
        {
            var (h, main) = MainRun();
            var ts = Sections(h);
            Submit(h, TrailSectionsEdit.Rename(h.Document, h.Revision, ts, ts.TrailOf(main), "Shaped"));
            ts = Sections(h);
            Submit(h, SetTrailGrooming.For(h.Revision, Named(ts, "Shaped"), GroomSetting.EveryNight, GroomPriority.High));
            var doc = h.Document;
            Assert.That(doc.Lines.Count, Is.EqualTo(1), "Main is a shaped trail now");
            Assert.That(doc.FindTrail(main).Grooming.Setting, Is.EqualTo(GroomSetting.Default), "the run's own copy is untouched while the trail holds it");
            Assert.That(TrailLines.HandDown(doc, doc), Is.SameAs(doc));

            var gone = TrailLines.HandDown(doc, doc.WithLines(new List<TrailLine>()));
            Assert.That(gone.FindTrail(main).Grooming.Setting, Is.EqualTo(GroomSetting.EveryNight), "the run carries on as the trail was set");
            Assert.That(gone.FindTrail(main).Grooming.Priority, Is.EqualTo(GroomPriority.High));
        }

        [Test]
        public void BB36_RemovingAMiddleStretchLeavesARunAboveAndBelow()
        {
            var (h, main) = MainRun(1000, 2000);
            var ts = Sections(h);
            var whole = ts.TrailOf(main);
            var middle = whole.Segments.OrderBy(s => s.StartMm).ElementAt(1);
            Submit(h, TrailSectionsEdit.TakeOut(h.Document, h.Revision, ts, whole, middle, "Middle"));
            ts = Sections(h);
            var others = ts.Trails.Where(t => t.Name != "Middle").Select(t => (t.Name, t.Segments.Count)).ToList();

            var cmd = Remove(h, Named(ts, "Middle"));
            var r = h.Submit(cmd);
            Assert.That(r.Accepted, Is.True, r.ToString());
            Assert.That(r.Created.Count, Is.EqualTo(1), "the part below is a run of its own");
            var upper = h.Document.FindTrail(main);
            var lowerRun = h.Document.FindTrail(new TrailId(r.Created[0]));
            Assert.That(upper.Shape.Mask.ContainsAt(0, DesignUnits.FeetToMm(2500) / 1000.0), Is.True);
            Assert.That(lowerRun.Shape.Mask.ContainsAt(0, DesignUnits.FeetToMm(500) / 1000.0), Is.True);
            foreach (var y in new[] { 1300, 1500, 1700 })
            {
                Assert.That(upper.Shape.Mask.ContainsAt(0, DesignUnits.FeetToMm(y) / 1000.0), Is.False, $"{y} ft is gone");
                Assert.That(lowerRun.Shape.Mask.ContainsAt(0, DesignUnits.FeetToMm(y) / 1000.0), Is.False);
            }
            Assert.That(lowerRun.Stage, Is.EqualTo(WorkStage.Built));
            ts = Sections(h);
            Assert.That(ts.Trails.Select(t => (t.Name, t.Segments.Count)), Is.EquivalentTo(others), "every other trail keeps its stretches");

            h.Undo();
            Assert.That(h.Document.Trails.Count, Is.EqualTo(1), "undo brings the run back whole");
        }

        /// <summary>BB126 (clean leftovers): a part shorter than 100 ft above or below the stretch goes with it, never left
        /// as a sliver of a run.</summary>
        [Test]
        public void BB126_ARemovalLeavesNoSliver()
        {
            var (h, main) = MainRun();
            var run = h.Document.FindTrail(main);
            var line = new TrailNetworkGeometry(Site).CentrelineOf(run);
            Assert.That(TrailStretchCut.Cut(run, line, Site, Ft(60), Ft(1500), out var upper, out var lower), Is.Null);
            Assert.That(upper.IsEmpty, Is.True, "60 ft above the stretch goes with it");
            Assert.That(lower.IsEmpty, Is.False);
            Assert.That(TrailStretchCut.Cut(run, line, Site, Ft(1500), Ft(2940), out upper, out lower), Is.Null);
            Assert.That(lower.IsEmpty, Is.True, "60 ft below goes too");
            Assert.That(TrailStretchCut.Cut(run, line, Site, Ft(150), Ft(1500), out upper, out _), Is.Null);
            Assert.That(upper.IsEmpty, Is.False, "150 ft is a run's part");
        }

        [Test]
        public void BB36_ARunsOwnTrailStillGoesWhole()
        {
            var (h, main) = MainRun();
            Submit(h, Remove(h, Sections(h).TrailOf(main)));
            Assert.That(h.Document.Trails, Is.Empty);
        }
    }
}
