using System;
using System.Collections.Generic;
using System.Linq;
using MountainPlanner.Domain.Design;
using NUnit.Framework;
using static MountainPlanner.Tests.DesignTestKit;

namespace MountainPlanner.Tests
{
    /// <summary>
    /// Bug Bash 2, BB126, step 1 of the trail-editing plan (owner 2026-12-17): a saved trail's links are read again after
    /// every edit, not only Edit sections (<see cref="TrailLines.Relink"/> through <see cref="DesignHistory.MendTrails"/>),
    /// and a removal leaves no sliver of a run. The geometry here moves with the runs: straight runs, a junction wherever
    /// two cross or one's end lies on another.
    /// </summary>
    public sealed class TrailEditPropertyTests
    {
        /// <summary>Straight runs, head to tail; every crossing and every end on another run is a junction.</summary>
        sealed class MovingGeometry : ITrailGeometry, IStagedTrailGeometry
        {
            public int CentrelineLengthMm(Trail t) => (int)Math.Round(Math.Sqrt(t.Head.Value.DistanceSquared(t.Tail.Value)));
            public void FindJunctions(DesignDocument doc, List<TrailJunction> into) => FindJunctions(doc, WorkStage.Built, into);
            public void FindJunctions(DesignDocument doc, WorkStage stage, List<TrailJunction> into)
            {
                var runs = doc.Trails.Where(t => t.Stage == stage && t.HasEnds).ToList();   // ID order
                for (int i = 0; i < runs.Count; i++)
                    for (int j = i + 1; j < runs.Count; j++)
                        if (Cross(runs[i], runs[j], out double ta, out double tb, out var at))
                            into.Add(new TrailJunction(runs[i].Id, Along(runs[i], ta), runs[j].Id, Along(runs[j], tb), at));
            }
            public void FindPaths(DesignDocument doc, List<TrailPath> into) { }
            public int AlongOf(Trail t, PointMm p)
            {
                double hx = t.Head.Value.X, hy = t.Head.Value.Y, dx = t.Tail.Value.X - hx, dy = t.Tail.Value.Y - hy, l2 = dx * dx + dy * dy;
                double f = Math.Max(0, Math.Min(1, ((p.X - hx) * dx + (p.Y - hy) * dy) / l2));
                return Along(t, f);
            }

            // An end is exactly the run's length or 0, so the network names it a landing (DesignNetwork: Lands).
            int Along(Trail t, double f)
            {
                int length = CentrelineLengthMm(t);
                return f >= 1 - 1e-9 ? length : f <= 1e-9 ? 0 : (int)Math.Round(f * length);
            }

            static bool Cross(Trail a, Trail b, out double ta, out double tb, out PointMm at)
            {
                ta = tb = 0;
                at = default;
                double ax = a.Head.Value.X, ay = a.Head.Value.Y, rx = a.Tail.Value.X - ax, ry = a.Tail.Value.Y - ay;
                double bx = b.Head.Value.X, by = b.Head.Value.Y, sx = b.Tail.Value.X - bx, sy = b.Tail.Value.Y - by;
                double den = rx * sy - ry * sx;
                if (Math.Abs(den) < 1e-6) return false;
                ta = ((bx - ax) * sy - (by - ay) * sx) / den;
                tb = ((bx - ax) * ry - (by - ay) * rx) / den;
                const double e = 1e-9;
                if (ta < -e || ta > 1 + e || tb < -e || tb > 1 + e) return false;
                ta = Math.Max(0, Math.Min(1, ta));
                tb = Math.Max(0, Math.Min(1, tb));
                at = new PointMm((int)Math.Round(ax + rx * ta), (int)Math.Round(ay + ry * ta));
                return true;
            }
        }

        static readonly MovingGeometry Geo = new MovingGeometry();

        static TrailSections Sections(DesignDocument doc) => TrailSections.Build(doc, Geo);

        static DesignHistory Mended(DesignDocument doc)
        {
            var h = new DesignHistory(doc);
            h.MendTrails = d => TrailLines.Relink(d, Sections(d));
            return h;
        }

        static void Submit(DesignHistory h, DesignCommand cmd)
        {
            Assert.That(cmd, Is.Not.Null);
            var r = h.Submit(cmd);
            Assert.That(r.Accepted, Is.True, r.ToString());
        }

        static EditTrail MoveEnds(DesignHistory h, TrailId id, PointMm head, PointMm tail)
        {
            var t = h.Document.FindTrail(id);
            return new EditTrail(h.Revision, id, t.Name, Straight(head, tail), head, tail, t.Settings, t.Stage);
        }

        static string Held(TrailSections ts, TrailLineId id)
        {
            var t = ts.Find(id);
            return t == null ? "(none)" : string.Join(" ", t.Segments.Select(s => $"{s.StartMm / 304.8:F0}-{s.EndMm / 304.8:F0}"));
        }

        // Ridge runs straight down 3,000 ft. Notch crosses it 500 ft down, Larry's tail lands on it 1,000 ft down and Cat
        // Track crosses it 1,200 ft down. The saved trail "Upper Ridge" holds Ridge from its head to Larry's landing.
        static (DesignHistory h, TrailId ridge, TrailId larrys, TrailLineId upper) Ridge(bool mend)
        {
            var h = new DesignHistory(DesignDocument.Empty(0x5EED_2026));
            var ridge = AddTrail(h, "Ridge", P(0, 3000), P(0, 0));
            AddTrail(h, "Notch", P(-300, 2500), P(300, 2500));
            var larrys = AddTrail(h, "Larry's", P(600, 2600), P(0, 2000));
            AddTrail(h, "Cat Track", P(-300, 1800), P(300, 1800));
            var ts = Sections(h.Document);
            var segs = ts.SegmentsOf(ridge).Take(2).ToList();
            var spans = TrailSectionsEdit.SpansOf(ts, segs);
            Assert.That(spans.Last().To, Is.EqualTo(Anchor.Lands(larrys, false)), "saved as ending where Larry's tail lands");
            var id = TrailLines.FreshId(h.Document, ridge);
            Submit(h, new ShapeTrails(h.Revision, new[] { new TrailLine(id, "Upper Ridge", spans) }));
            if (mend) h.MendTrails = d => TrailLines.Relink(d, Sections(d));
            return (h, ridge, larrys, id);
        }

        /// <summary>
        /// The owner's Larry's case: the landing a saved trail ends at moves away, and the trail falls back to a saved
        /// distance; a later reshape of its run then reads that distance on other ground. Read again after the first edit,
        /// the trail ends at the node it reaches now, and the reshape keeps it there.
        /// </summary>
        [Test]
        public void ATrailWhoseEndingMovedAwayKeepsItsEndThroughTheNextEdit()
        {
            var (h, ridge, larrys, upper) = Ridge(mend: true);
            Assert.That(Held(Sections(h.Document), upper), Is.EqualTo("0-500 500-1000"));

            Submit(h, MoveEnds(h, larrys, P(600, 2600), P(900, 2000)));   // Larry's no longer reaches Ridge
            var ts = Sections(h.Document);
            Assert.That(Held(ts, upper), Is.EqualTo("0-500 500-1200"), "the stretch on to the next node comes with it, as before");
            var span = h.Document.FindLine(upper).Spans.Last();
            Assert.That(span.To.Kind, Is.EqualTo(AnchorKind.Crosses), "named by the node it ends at now");
            Assert.That(span.ToMm, Is.EqualTo(Ft(1200)));

            Submit(h, MoveEnds(h, ridge, P(0, 2700), P(0, 0)));   // Ridge's head 300 ft lower
            Assert.That(Held(Sections(h.Document), upper), Is.EqualTo("0-200 200-900"), "still ends at Cat Track");

            // Without the reading again (the bug): the saved 1,000 ft, from the new head, swallows the rest of Ridge.
            var (old, oldRidge, oldLarrys, oldUpper) = Ridge(mend: false);
            Submit(old, MoveEnds(old, oldLarrys, P(600, 2600), P(900, 2000)));
            Submit(old, MoveEnds(old, oldRidge, P(0, 2700), P(0, 0)));
            Assert.That(Held(Sections(old.Document), oldUpper), Is.EqualTo("0-200 200-900 900-2700"));
        }

        /// <summary>The reading again is part of the edit's one undo step; undo puts back the design before the edit.</summary>
        [Test]
        public void ReadingAgainIsPartOfTheEditsUndoStep()
        {
            var (h, _, larrys, upper) = Ridge(mend: true);
            var before = h.Document;
            int steps = h.UndoCount;
            Submit(h, MoveEnds(h, larrys, P(600, 2600), P(900, 2000)));
            Assert.That(h.UndoCount, Is.EqualTo(steps + 1));
            Assert.That(h.Document.FindLine(upper).Spans.Last().To.Kind, Is.EqualTo(AnchorKind.Crosses));
            h.Undo();
            Assert.That(h.Document, Is.SameAs(before));
        }

        /// <summary>Repair on open: a save read again in place, with no undo step, only while the design hasn't moved on.</summary>
        [Test]
        public void AnOpenedSaveIsReadAgainInPlace()
        {
            var (h, _, larrys, upper) = Ridge(mend: false);
            Submit(h, MoveEnds(h, larrys, P(600, 2600), P(900, 2000)));
            var doc = h.Document;
            var read = TrailLines.Relink(doc, Sections(doc));
            Assert.That(read, Is.Not.SameAs(doc), "Larry's landing moved away: Upper Ridge is named by it no more");
            Assert.That(h.Amend(h.Revision - 1, read), Is.False, "not on a design that moved on");
            int steps = h.UndoCount;
            Assert.That(h.Amend(h.Revision, read), Is.True);
            Assert.That(h.UndoCount, Is.EqualTo(steps), "no undo step");
            Assert.That(Seen(Sections(h.Document)), Is.EqualTo(Seen(Sections(doc))), "nothing the player sees changes");
        }

        [Test]
        public void ADesignThatReadsRightIsTheSameDocument()
        {
            var (h, _, _, _) = Ridge(mend: true);
            Assert.That(TrailLines.Relink(h.Document, Sections(h.Document)), Is.SameAs(h.Document));
        }

        /// <summary>
        /// A saved trail that holds only Ridge's stretch from Notch to Larry's landing: both move off Ridge, so the stretch
        /// is no segment's top any more. Read again, the trail goes and Ridge takes its grooming (as when a trail is removed).
        /// </summary>
        [Test]
        public void ASavedTrailThatHoldsNothingGoesAndHandsItsSettingsDown()
        {
            var h = Mended(DesignDocument.Empty(0x5EED_2026));
            var ridge = AddTrail(h, "Ridge", P(0, 3000), P(0, 0));
            var notch = AddTrail(h, "Notch", P(-300, 2500), P(300, 2500));
            var larrys = AddTrail(h, "Larry's", P(600, 2600), P(0, 2000));
            AddTrail(h, "Cat Track", P(-300, 1800), P(300, 1800));
            var ts = Sections(h.Document);
            var middle = ts.SegmentsOf(ridge)[1];
            var id = TrailLines.FreshId(h.Document, ridge);
            var line = new TrailLine(id, "Middle Ridge", TrailSectionsEdit.SpansOf(ts, new List<Segment> { middle }), null, TrailSwitch.Auto,
                                     new TrailGrooming(GroomSetting.EveryNight, GroomPriority.High));
            Submit(h, new ShapeTrails(h.Revision, new[] { line }));
            Assert.That(Held(Sections(h.Document), id), Is.EqualTo("500-1000"));
            Submit(h, MoveEnds(h, notch, P(1000, 2500), P(1600, 2500)));
            Submit(h, MoveEnds(h, larrys, P(600, 2600), P(900, 2000)));
            Assert.That(h.Document.FindLine(id), Is.Null, "it held nothing, so it went");
            Assert.That(h.Document.FindTrail(ridge).Grooming.Setting, Is.EqualTo(GroomSetting.EveryNight), "Ridge took its grooming");
        }

        /// <summary>
        /// The player's own edits at random (move an end, add a run, route a trail on, take a segment out, cut, undo, redo).
        /// After each: every saved span names the nodes it holds as they are (reading it again changes nothing), every
        /// saved trail holds something, and the reading again never changes what the player sees.
        /// </summary>
        [Test]
        public void RandomPlayerEditsKeepEveryTrailReadingTrue([Range(1, 12)] int seed)
        {
            var rng = new TestRng((ulong)seed);
            var h = Mended(DesignDocument.Empty(0x5EED_0000UL + (ulong)seed));
            for (int i = 0; i < 5; i++)
                AddTrail(h, "Run " + (i + 1), P(rng.Range(-1500, 1500), rng.Range(2500, 4000)), P(rng.Range(-1500, 1500), rng.Range(-500, 1000)));
            for (int i = 0; i < 4; i++)
                AddTrail(h, "Cross " + (i + 1), P(-2000, rng.Range(0, 3000)), P(2000, rng.Range(0, 3000)));
            int done = 0;
            for (int step = 0; step < 60; step++)
            {
                var doc = h.Document;
                var ts = Sections(doc);
                DesignCommand cmd = null;
                switch (rng.Int(7))
                {
                    case 0:
                    case 1:
                    {
                        var t = rng.Pick(doc.Trails);
                        var head = t.Head.Value;
                        var tail = t.Tail.Value;
                        var moved = new PointMm(head.X + Ft(rng.Range(-250, 250)), head.Y + Ft(rng.Range(-250, 250)));
                        cmd = rng.Chance(50) ? MoveEnds(h, t.Id, moved, tail)
                            : MoveEnds(h, t.Id, head, new PointMm(tail.X + Ft(rng.Range(-250, 250)), tail.Y + Ft(rng.Range(-250, 250))));
                        break;
                    }
                    case 2:
                    {
                        var trail = rng.Pick(ts.Trails);
                        var target = rng.Pick(ts.Segments);
                        var route = TrailSectionsEdit.Route(ts, trail, target);
                        if (route != null && route.Count > 0) cmd = TrailSectionsEdit.Add(doc, h.Revision, ts, trail, route);
                        break;
                    }
                    case 3:
                    {
                        var trail = rng.Pick(ts.Trails);
                        if (trail.Segments.Count > 1) cmd = TrailSectionsEdit.TakeOut(doc, h.Revision, ts, trail, rng.Pick(trail.Segments));
                        break;
                    }
                    case 4:
                    {
                        var s = rng.Pick(ts.Segments);
                        var run = doc.FindTrail(s.Piece);
                        int along = (s.StartMm + s.EndMm) / 2, length = Geo.CentrelineLengthMm(run);
                        double f = (double)along / length;
                        var at = new PointMm((int)Math.Round(run.Head.Value.X + (run.Tail.Value.X - run.Head.Value.X) * f),
                                             (int)Math.Round(run.Head.Value.Y + (run.Tail.Value.Y - run.Head.Value.Y) * f));
                        cmd = TrailSectionsEdit.Cut(h.Revision, s.Piece, at);
                        break;
                    }
                    case 5: if (h.CanUndo) { h.Undo(); done++; } break;
                    default: if (h.CanRedo) { h.Redo(); done++; } break;
                }
                if (cmd != null)
                {
                    var raw = cmd.Apply(doc);
                    if (!raw.Accepted) continue;
                    Submit(h, cmd);
                    done++;
                    Assert.That(Seen(Sections(h.Document)), Is.EqualTo(Seen(Sections(raw.Document))), $"step {step}: reading again moved a trail");
                }
                var now = Sections(h.Document);
                foreach (var line in h.Document.Lines)
                {
                    Assert.That(now.Find(line.Id), Is.Not.Null, $"step {step}: {line.Name} holds nothing");
                    foreach (var sp in line.Spans)
                    {
                        Assert.That(now.Relinked(sp, out var again), Is.True, $"step {step}: a span of {line.Name} holds nothing");
                        Assert.That(again, Is.EqualTo(sp), $"step {step}: a span of {line.Name} doesn't name its nodes as they are");
                    }
                }
            }
            Assert.That(done, Is.GreaterThan(20), "the walk did enough");
        }

        // What the player sees: every trail's name and segments, in a fixed order.
        static string Seen(TrailSections ts) =>
            string.Join("\n", ts.Trails.Select(t => t.Name + ": " + string.Join(" ", t.Segments.Select(s => s.ToString()))).OrderBy(x => x, StringComparer.Ordinal));
    }
}
