using System;
using System.Collections.Generic;
using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snow;
using MountainPlanner.Simulation;
using NUnit.Framework;
using static MountainPlanner.Tests.DesignTestKit;

namespace MountainPlanner.Tests
{
    /// <summary>
    /// Bug Bash 2, BB126 (owner 2026-12-16: "grooming should be per trail, not per original painted run"): the
    /// simulation's trails are the player's trails. The network and the snow layout are built over the player's trails,
    /// so everything keyed by trail (conditions, grooming, Push, orders, the snow plan, mowing) is per trail.
    /// </summary>
    public sealed class TrailUnitTests
    {
        sealed class Geometry : ITrailGeometry, IStagedTrailGeometry
        {
            public readonly List<TrailJunction> Junctions = new List<TrailJunction>();
            public int CentrelineLengthMm(Trail t) => (int)Math.Round(Math.Sqrt(t.Head.Value.DistanceSquared(t.Tail.Value)));
            public void FindJunctions(DesignDocument doc, List<TrailJunction> into) => FindJunctions(doc, WorkStage.Built, into);
            public void FindJunctions(DesignDocument doc, WorkStage stage, List<TrailJunction> into)
            {
                foreach (var j in Junctions)
                {
                    var a = doc.FindTrail(j.A); var b = doc.FindTrail(j.B);
                    if (a != null && b != null && a.Stage == stage && b.Stage == stage) into.Add(j);
                }
            }
            public void FindPaths(DesignDocument doc, List<TrailPath> into) { }
            public int AlongOf(Trail t, PointMm p)
            {
                double hx = t.Head.Value.X, hy = t.Head.Value.Y, dx = t.Tail.Value.X - hx, dy = t.Tail.Value.Y - hy, l2 = dx * dx + dy * dy;
                double f = Math.Max(0, Math.Min(1, ((p.X - hx) * dx + (p.Y - hy) * dy) / l2));
                return (int)Math.Round(f * Math.Sqrt(l2));
            }
            public PointMm PointAlong(Trail t, int alongMm)
            {
                double f = Math.Max(0, Math.Min(1, alongMm / (double)Math.Max(1, CentrelineLengthMm(t))));
                return new PointMm((int)Math.Round(t.Head.Value.X + (t.Tail.Value.X - t.Head.Value.X) * f),
                                   (int)Math.Round(t.Head.Value.Y + (t.Tail.Value.Y - t.Head.Value.Y) * f));
            }
        }

        /// <summary>The app's answer to the network: which of the player's trails each piece of a run is.</summary>
        sealed class Units : INetworkFacts, ITrailUnits
        {
            readonly TrailSections _sections;
            public Units(TrailSections sections) { _sections = sections; }
            public bool TrailSegment(ulong trailId, int startMm, int endMm, out TrailEdgeFacts facts) { facts = default; return false; }
            public bool UnitOf(ulong runId, int startMm, int endMm, out ulong unitId, out int unitStartMm) =>
                TrailUnits.UnitOf(_sections, new TrailId(runId), startMm, endMm, out unitId, out unitStartMm);
        }

        // Cornice runs straight down 2,000 ft; Chute's tail lands on it 600 ft down.
        static (DesignHistory h, Geometry g, TrailId cornice, TrailId chute) Hill()
        {
            var h = new DesignHistory(DesignDocument.Empty(0x5EED_2026));
            var g = new Geometry();
            var cornice = AddTrail(h, "Cornice", P(0, 1000), P(0, -1000));
            var chute = AddTrail(h, "Chute", P(400, 700), P(0, 400));
            g.Junctions.Add(new TrailJunction(cornice, Ft(600), chute, g.CentrelineLengthMm(h.Document.FindTrail(chute)), P(0, 400)));
            return (h, g, cornice, chute);
        }

        static TrailSections Sections(DesignDocument doc, Geometry g, out NetworkGraph built)
        {
            built = DesignNetwork.Build(doc, g, WorkStage.Built);
            return TrailSections.Of(doc, built, DesignNetwork.Build(doc, g, WorkStage.Plan));
        }

        static SimNetwork Net(DesignDocument doc, Geometry g, out TrailSections ts, bool units = true)
        {
            ts = Sections(doc, g, out var built);
            return SimNetwork.From(built, Array.Empty<ulong>(), out _, out _, units ? new Units(ts) : null);
        }

        static TrailSnowLayout Layout(DesignDocument doc, Geometry g, SimNetwork net) =>
            TrailSnowInputs.Build(doc, net, g.CentrelineLengthMm, g.PointAlong, TrailSnowWorldTests.W, TrailSnowWorldTests.D,
                                  TrailSnowWorldTests.Origin, TrailSnowWorldTests.Origin, Pacing.Default.FineCellCap);

        /// <summary>Chute takes Cornice below the junction: one trail over two painted runs.</summary>
        static void Join(DesignHistory h, Geometry g, TrailId cornice, TrailId chute)
        {
            var ts = Sections(h.Document, g, out _);
            var chuteTrail = ts.TrailOf(chute);
            var r = h.Submit(TrailSectionsEdit.Add(h.Document, h.Revision, ts, chuteTrail, TrailSectionsEdit.Route(ts, chuteTrail, ts.SegmentsOf(cornice)[1])));
            Assert.That(r.Accepted, Is.True, r.ToString());
        }

        [Test]
        public void WholeRunsAreTheTrailsExactlyAsBefore()
        {
            var (h, g, cornice, chute) = Hill();
            var with = Net(h.Document, g, out _);
            var without = Net(h.Document, g, out _, units: false);
            Assert.That(with.TrailIds, Is.EqualTo(without.TrailIds));
            Assert.That(with.TrailIds, Is.EquivalentTo(new[] { cornice.Value, chute.Value }));
            Assert.That(with.EdgeTrail, Is.EqualTo(without.EdgeTrail));
            Assert.That(with.EdgeKeys, Is.EqualTo(without.EdgeKeys));
            Assert.That(with.TrailHash, Is.EqualTo(with.ShapeHash), "no trail differs from its run: the layout is made for the same network");
            Assert.That(with.EdgeTrailStartMm, Is.EqualTo(with.EdgeStartMm));
            Assert.That(Layout(h.Document, g, with).Hash(), Is.EqualTo(Layout(h.Document, g, without).Hash()), "the same snow field, byte for byte");
        }

        [Test]
        public void AJoinedTrailIsOneTrailFromTopToBottom()
        {
            var (h, g, cornice, chute) = Hill();
            var before = Net(h.Document, g, out _);
            Join(h, g, cornice, chute);
            var net = Net(h.Document, g, out var ts);
            var joined = ts.TrailOf(chute);
            var top = ts.TrailOf(ts.SegmentsOf(cornice)[0]);
            Assert.That(joined.Segments.Count, Is.EqualTo(2), "Chute, then Cornice below the junction");
            Assert.That(net.TrailIds, Is.EquivalentTo(new[] { joined.UnitId, top.UnitId }), "the network's trails are the player's");
            Assert.That(net.RunIds, Is.EquivalentTo(new[] { cornice.Value, chute.Value }), "the painted runs are still known");
            Assert.That(net.ShapeHash, Is.EqualTo(before.ShapeHash), "skiers stay where they are: no node or edge moved");
            Assert.That(net.TrailHash, Is.Not.EqualTo(net.ShapeHash), "but the snow layout is made again");

            int k = Array.IndexOf(net.TrailIds, joined.UnitId);
            int chuteLength = g.CentrelineLengthMm(h.Document.FindTrail(chute));
            var edges = Enumerable.Range(0, net.EdgeTrail.Length).Where(e => net.EdgeTrail[e] == k).OrderBy(e => net.EdgeTrailStartMm[e]).ToArray();
            Assert.That(edges.Length, Is.EqualTo(2));
            Assert.That(net.EdgeTrailStartMm[edges[0]], Is.Zero);
            Assert.That(net.EdgeTrailStartMm[edges[1]], Is.EqualTo(chuteLength), "Cornice's lower part goes on where Chute ends");
            Assert.That(net.RunIds[net.EdgeRun[edges[1]]], Is.EqualTo(cornice.Value));
            Assert.That(net.EdgeStartMm[edges[1]], Is.EqualTo(Ft(600)), "and is still drawn along its own run");
            Assert.That(net.TrailHeadRun[k], Is.EqualTo(chute.Value));
            Assert.That(net.TrailMainRun[k], Is.EqualTo(cornice.Value), "most of the trail's length is Cornice's");

            var L = Layout(h.Document, g, net);
            Assert.That(L.NetworkHash, Is.EqualTo(net.TrailHash));
            Assert.That(L.TrailId, Is.EquivalentTo(net.TrailIds));
            int tj = Array.IndexOf(L.TrailId, joined.UnitId), tt = Array.IndexOf(L.TrailId, top.UnitId);
            int length = chuteLength + Ft(1400);
            int far = 0, topFar = 0, low = 0, lowJoined = 0;
            for (int f = 0; f < L.FineCells; f++)
            {
                if (L.Owner[f] < 0) continue;
                L.CentreMm(f, out _, out long y);
                if (L.Owner[f] == tj) far = Math.Max(far, L.AlongMm[f]);
                if (L.Owner[f] == tt) topFar = Math.Max(topFar, L.AlongMm[f]);
                if (y < -Ft(200)) { low++; if (L.Owner[f] == tj) lowJoined++; }
            }
            Assert.That(far, Is.EqualTo(length).Within(8_000), "its cells run on to the bottom of Cornice, counted from Chute's head");
            Assert.That(topFar, Is.LessThanOrEqualTo(Ft(600) + 8_000), "Cornice's top is its own trail, down to the junction");
            Assert.That(low, Is.GreaterThan(100));
            Assert.That(lowJoined, Is.EqualTo(low), "every cell of lower Cornice is the joined trail's");
            Assert.That(L.TrailCells[tj] + L.TrailCells[tt], Is.EqualTo(L.Owner.Count(o => o >= 0)));
        }

        [Test]
        public void ATrailKeepsItsStateWhenAnEditGivesItANewId()
        {
            var (h, g, cornice, chute) = Hill();
            var was = Layout(h.Document, g, Net(h.Document, g, out _));
            Join(h, g, cornice, chute);
            var net = Net(h.Document, g, out var ts);
            var L = Layout(h.Document, g, net);
            var joined = ts.TrailOf(chute);
            var top = ts.TrailOf(ts.SegmentsOf(cornice)[0]);
            var map = L.RowsFrom(was.TrailId, was.TrailHeadRun, was.TrailMainRun);
            Assert.That(map[Array.IndexOf(was.TrailId, chute.Value)], Is.EqualTo(Array.IndexOf(L.TrailId, joined.UnitId)),
                        "Chute, now longer and known by a new id, keeps its row: it still starts on its own run");
            Assert.That(map[Array.IndexOf(was.TrailId, cornice.Value)], Is.EqualTo(Array.IndexOf(L.TrailId, top.UnitId)), "Cornice keeps its row by id");

            // A night saved when runs were the trails knows only run ids: the same answer.
            Assert.That(L.RowsFrom(was.TrailId, null, null), Is.EqualTo(map));
            // And back: the layout by runs takes the joined trail's row for the run it started on.
            var back = was.RowsFrom(L.TrailId, L.TrailHeadRun, L.TrailMainRun);
            Assert.That(back[Array.IndexOf(L.TrailId, joined.UnitId)], Is.EqualTo(Array.IndexOf(was.TrailId, chute.Value)));
        }

        [Test]
        public void ATrailsPlaceOnItsRuns()
        {
            var (h, g, cornice, chute) = Hill();
            Join(h, g, cornice, chute);
            var ts = Sections(h.Document, g, out _);
            var joined = ts.TrailOf(chute);
            int chuteLength = g.CentrelineLengthMm(h.Document.FindTrail(chute));
            Assert.That(TrailUnits.LengthMm(joined), Is.EqualTo(chuteLength + Ft(1400)));
            Assert.That(TrailUnits.RunAt(joined, 1000), Is.EqualTo((chute, 1000)));
            Assert.That(TrailUnits.RunAt(joined, chuteLength + Ft(100)), Is.EqualTo((cornice, Ft(700))));
            Assert.That(TrailUnits.RunAt(joined, int.MaxValue), Is.EqualTo((cornice, Ft(2000))));
            Assert.That(TrailUnits.UnitOf(ts, cornice, Ft(600), Ft(2000), out ulong unit, out int at), Is.True);
            Assert.That((unit, at), Is.EqualTo((joined.UnitId, chuteLength)));
            Assert.That(TrailUnits.Find(ts, joined.UnitId), Is.SameAs(joined));
        }

        /// <summary>
        /// The owner's case (2026-12-16): a trail split off the bottom of a run "cannot accept any pushes", and a Push on
        /// one trail worked the whole painted run. The lower trail is pushed alone; the upper one is left as it is.
        /// </summary>
        [Test]
        public void ASplitOffLowerTrailIsPushedAlone()
        {
            var (h, g, cornice, chute) = Hill();
            AddLift(h, "Double", P(60, -1000), P(60, 1000));
            var ts = Sections(h.Document, g, out _);
            var r = h.Submit(TrailSectionsEdit.TakeOut(h.Document, h.Revision, ts, ts.TrailOf(cornice), ts.SegmentsOf(cornice)[1]));
            Assert.That(r.Accepted, Is.True, r.ToString());
            ts = Sections(h.Document, g, out var built);
            var upper = ts.TrailOf(ts.SegmentsOf(cornice)[0]);
            var lower = ts.TrailOf(ts.SegmentsOf(cornice)[1]);
            Assert.That(upper.UnitId, Is.Not.EqualTo(lower.UnitId));

            var design = SimDesign.From(h.Current, built, new Units(ts));
            var w = TrailSnowWorldTests.World(600, null, TrailSnowWorldTests.Steep, design);
            var L = Layout(h.Document, g, design.Network);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, L));
            TrailSnowWorldTests.Groomers(w, L);
            w.JoinSnow();
            int tUp = Array.IndexOf(L.TrailId, upper.UnitId), tLow = Array.IndexOf(L.TrailId, lower.UnitId);
            int kUp = Array.IndexOf(design.Network.TrailIds, upper.UnitId), kLow = Array.IndexOf(design.Network.TrailIds, lower.UnitId);
            Assert.That(new[] { tUp, tLow, kUp, kLow }.Min(), Is.GreaterThanOrEqualTo(0));

            void To(int hour) { do { long h0 = w.HourIndex; while (w.HourIndex == h0) w.Step(1); } while (w.HourIndex % 24 != hour); w.JoinSnow(); }
            long Peak(int t) { long m = 0; var fine = w.FineSnow; for (int f = 0; f < fine.Cells; f++) if (fine.Layout.Owner[f] == t) m = Math.Max(m, fine.DepthUm(f)); return m; }
            GroomView View() { var s = new SimSnapshot(w.Pacing); w.Write(s); return s.Grooming; }

            To(12); To(13);
            // A whale on each trail, 100 ft long, a third of the way down it.
            TrailSnowWorldTests.Whale(w, 0, 0, 6, f => L.Owner[f] == tUp && L.AlongMm[f] >= Ft(200) && L.AlongMm[f] < Ft(300));
            TrailSnowWorldTests.Whale(w, 0, 0, 6, f => L.Owner[f] == tLow && L.AlongMm[f] >= Ft(400) && L.AlongMm[f] < Ft(500));
            long upBefore = Peak(tUp), lowBefore = Peak(tLow);
            Assert.That(Math.Min(upBefore, lowBefore), Is.GreaterThan(6_000_000));

            w.ApplyNow(SimCommand.Of(SimCommandKind.SetGrooming, 1, new SimGroomOrder(lower.UnitId, GroomOrder.Push, PushLevel.Medium)));
            var v = View();
            Assert.That(v.InPush(kLow), Is.True, $"the lower trail takes the push (refusal {v.PushRefusal(kLow, PushLevel.Medium)})");
            Assert.That(v.InPush(kUp), Is.False, "the upper trail isn't in it");
            for (int day = 0; day < 3; day++) { To(8); }
            Assert.That(Peak(tLow), Is.LessThan(lowBefore * 2 / 3), "the lower trail's whale is pushed out");
            Assert.That(Peak(tUp), Is.GreaterThan(upBefore * 9 / 10), "the upper trail's whale is left where it is");
        }
    }
}
