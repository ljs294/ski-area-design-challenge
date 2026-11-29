using System;
using System.Collections.Generic;
using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Edits;
using NUnit.Framework;

namespace MountainPlanner.Tests
{
    /// <summary>
    /// The trail look's numbers (task P3-11): updating only what a change reaches gives exactly what a whole redraw
    /// gives, through trails added, repainted and removed, ground moved by a stroke and a lift, undo, and the window
    /// growing; and a whole redraw is exactly the old one (every trail located over the whole window). Task 4.01 (TL24):
    /// the fields are kept by 64 m tile wherever the trails are, so a resort wider than the old 2048 m window has every
    /// trail drawn.
    /// </summary>
    public sealed class TrailSurfaceTests
    {
        const double West = 500_000.25, North = 4_200_000.75;
        static readonly EditLattice Lattice = new EditLattice(West, North);
        static readonly EarthworkSite Site = new EarthworkSite(Lattice, West + 2000, North - 2000);
        static readonly LiftType Quad = LiftType.Of(LiftCatalogIds.SesselliftFgq4);

        sealed class Rolling : IHeightSource
        {
            public double At(double x, double y)
            {
                double s = North - y;
                return 2600 - 0.3 * s + 0.2 * (x - West) + 3 * Math.Sin(s * 0.02) + 0.6 * Math.Sin(x * 0.09) * Math.Cos(y * 0.05);
            }
        }

        static readonly IHeightSource Ground = new Rolling();

        static PointMm M(double x, double y) => PointMm.FromMetres(x, y);

        static TrailShape Strip(int widthFt, params (double x, double y)[] pts) =>
            TrailShape.FromStrokes(null, new[] { new Stroke(DesignUnits.FeetToMm(widthFt), false, pts.Select(p => M(p.x, p.y)).ToArray()) });

        static void Commit(DesignHistory h, DesignEarthwork work, DesignCommand cmd)
        {
            var after = cmd.Apply(h.Document);
            Assert.That(after.Accepted, Is.True, after.ToString());
            var rebuilt = work.Rebuild(after.Document, h.Terrain);
            Assert.That(h.Submit(cmd, rebuilt.Edits).Accepted, Is.True);
            work.Accept(rebuilt);
        }

        static TrailId Add(DesignHistory h, DesignEarthwork work, TrailShape shape, PointMm head, PointMm tail, bool graded = true)
        {
            Commit(h, work, new AddTrail(h.Revision, "Run " + (h.Document.Trails.Count + 1), graded ? TrailSettings.GradedRun : TrailSettings.NaturalRun,
                                         shape, head, tail, WorkStage.Built, DesignTestKit.Sign));
            return h.Document.Trails.First(t => t.Shape.Equals(shape)).Id;
        }

        // The built trails as the map draws them: the earthwork's own footprint and centreline, else their own.
        static List<TrailSurface.Shape> Shapes(DesignDocument doc, DesignEarthwork work)
        {
            var list = new List<TrailSurface.Shape>();
            foreach (var t in doc.Trails)
            {
                if (t.Stage != WorkStage.Built || !t.HasEnds) continue;
                var b = work.DetailOf(t.Id.Value) as TrailBuild;
                var own = b?.OwnLineFor(t);
                TrailFootprint fp;
                double[] line;
                if (own != null && own.Found) { fp = b.Footprint; line = own.Points; }
                else
                {
                    fp = b != null && b.IsFor(t) ? b.Footprint : TrailFootprint.Build(t.Shape, Lattice, Site.OriginX, Site.OriginY);
                    var c = TrailCentreline.Find(fp, Site.OriginX + t.Head.Value.XMetres, Site.OriginY + t.Head.Value.YMetres,
                                                 Site.OriginX + t.Tail.Value.XMetres, Site.OriginY + t.Tail.Value.YMetres);
                    line = c.Found ? c.Points : null;
                }
                if (line != null) list.Add(new TrailSurface.Shape(t, line, fp, t.Settings.Grading == TrailGrading.Graded));
            }
            return list;
        }

        static void AssertSame(TrailSurface a, TrailSurface b, string when)
        {
            Assert.That(a.Chunks.Keys.OrderBy(k => k), Is.EqualTo(b.Chunks.Keys.OrderBy(k => k)), when + ": the tiles");
            foreach (var pair in a.Chunks)
            {
                var x = pair.Value;
                var y = b.Chunks[pair.Key];
                string at = $"{when}, tile {pair.Key}";
                Assert.That(x.Foot, Is.EqualTo(y.Foot), at + ": the footprint");
                Assert.That(x.Change, Is.EqualTo(y.Change), at + ": the change");
                Assert.That(x.Graded, Is.EqualTo(y.Graded), at + ": graded");
                Assert.That(x.Offset, Is.EqualTo(y.Offset), at + ": the offset");
                Assert.That(x.Across, Is.EqualTo(y.Across), at + ": the slope across");
                Assert.That(x.Rows, Is.EqualTo(y.Rows), at + ": the mogul rows");
                Assert.That(x.Lanes, Is.EqualTo(y.Lanes), at + ": the mogul lanes");
                Assert.That(x.Packed, Is.EqualTo(y.Packed), at + ": the ribbon's hold, edge, spacing and pitch");
                Assert.That(x.Seed, Is.EqualTo(y.Seed), at + ": the trail's seed");
            }
        }

        static long Points(TrailSurface s) => (long)s.Chunks.Count * TrailSurface.Side * TrailSurface.Side;

        [Test]
        public void TS1_UpdatingWhatChangedEqualsAWholeRedraw()
        {
            var h = new DesignHistory(DesignDocument.Empty(5));
            var work = new DesignEarthwork(Ground, Site);
            work.Prime(h.Document, h.Terrain);
            h.Changed += s => work.Follow(s.Document, s.Terrain);
            var kept = new TrailSurface();
            int step = 0;
            void Check(string when)
            {
                var edited = new EditedHeights(Ground, Lattice, h.Terrain);
                var shapes = Shapes(h.Document, work);
                kept.Update(shapes, edited);
                var fresh = new TrailSurface();
                fresh.Update(shapes, edited);
                AssertSame(kept, fresh, $"step {++step}, {when}");
                if (step > 1)
                    Assert.That(kept.PointsRedrawn, Is.LessThan(Points(kept)), when + ": only part of it is worked out again");
            }
            var a = Add(h, work, Strip(100, (0, 0), (0, -300)), M(0, 0), M(0, -300));
            var b = Add(h, work, Strip(80, (-120, -80), (140, -220)), M(-120, -80), M(140, -220), graded: false);   // crosses a: ties
            var island = TrailShape.FromStrokes(null, new[]
            {
                new Stroke(DesignUnits.FeetToMm(150), false, new[] { M(300, 0), M(320, -400) }),
                new Stroke(DesignUnits.FeetToMm(40), true, new[] { M(310, -200) }),
            });
            Add(h, work, island, M(300, 0), M(320, -400), graded: false);
            Check("three trails, one with an island");
            Commit(h, work, new RepaintTrail(h.Revision, a, Strip(140, (0, 0), (15, -300))));
            Check("a repaint");
            var dabs = Enumerable.Range(0, 20).Select(i => new BrushDab(M(-60 + i * 6, -150), 1000)).ToList();
            Commit(h, work, new AddTerrainStrokes(h.Revision, new[] { new StrokePainting(BrushSettings.RaiseOrLower(true, 6096, 40), dabs) }));
            Check("a stroke across two trails (ground only)");
            var g = new EditedHeights(Ground, Lattice, h.Terrain);
            var lift = LiftBuild.Build(Quad, g, Site.OriginX + 310, Site.OriginY - 450, Site.OriginX + 310, Site.OriginY + 150, TowerStance.Plumb);
            Commit(h, work, new AddLift(h.Revision, "Chair", Quad.CatalogId, M(310, -450), M(310, 150), TowerMode.Automatic, TowerStance.Plumb,
                                        lift.Towers, WorkStage.Built, lift.Levels));
            Check("a lift up the island trail (ground only)");
            Commit(h, work, new DeleteTrail(h.Revision, b));
            Check("a trail removed");
            h.Undo();
            h.Undo();
            Check("two undone");
            h.Redo();
            Check("one redone");
            // A long run from far to the west: past where the old 2048 m window stopped, every point of it drawn.
            Add(h, work, Strip(100, (-2700, 300), (-1000, 200), (200, 100)), M(-2700, 300), M(200, 100), graded: false);
            Check("a run 2.9 km long");
            Assert.That(kept.Covers(Lattice, Site.OriginX - 2690, Site.OriginY + 300), Is.True, "the far end is drawn");
            Assert.That(kept.TryAt((int)Math.Round(Site.OriginX - 2690 - West), (int)Math.Round(North - (Site.OriginY + 300)), out var far, out int i), Is.True);
            Assert.That(far.Foot[i], Is.GreaterThan(0.5f), "on the far end's footprint");
            Commit(h, work, new RepaintTrail(h.Revision, a, Strip(100, (0, 0), (0, -300))));
            Check("a repaint with the long run there");
        }

        [Test]
        public void TS2_AWholeRedrawIsTheOldWholeWindowOne()
        {
            var h = new DesignHistory(DesignDocument.Empty(5));
            var work = new DesignEarthwork(Ground, Site);
            work.Prime(h.Document, h.Terrain);
            Add(h, work, Strip(100, (0, 0), (0, -300)), M(0, 0), M(0, -300));
            Add(h, work, Strip(80, (-120, -80), (140, -220)), M(-120, -80), M(140, -220), graded: false);
            Add(h, work, Strip(120, (200, 50), (260, -350)), M(200, 50), M(260, -350));
            // And one 2.5 km away, past the old window.
            Add(h, work, Strip(90, (-2500, -100), (-2450, -400)), M(-2500, -100), M(-2450, -400));
            var edited = new EditedHeights(Ground, Lattice, h.Terrain);
            var shapes = Shapes(h.Document, work);
            var now = new TrailSurface();
            now.Update(shapes, edited);
            // Each tile against the old rule over a window 2 points round it (the old window's own edges have no slope).
            const int n = TrailSurface.Side;
            foreach (var pair in now.Chunks)
            {
                var k = pair.Key;
                int w = n + 4;
                var (foot, change, graded, offset, across) = Old(shapes, edited, k.FirstColumn - 2, k.FirstRow - 2, w, w);
                var chunk = pair.Value;
                for (int j = 0; j < n; j++)
                    for (int i = 0; i < n; i++)
                    {
                        int at = j * n + i, old = (j + 2) * w + i + 2;
                        string where = $"tile {k} point ({i}, {j})";
                        Assert.That(chunk.Foot[at], Is.EqualTo(foot[old]), where + ": the footprint");
                        Assert.That(chunk.Change[at], Is.EqualTo(change[old]), where + ": the change");
                        Assert.That(chunk.Graded[at], Is.EqualTo(graded[old]), where + ": graded");
                        // Plan v11 (review R3): past the painted edge the ribbon's numbers, the offset among them, now run on as far
                        // as the trail is located (the old rule had 0 there), so the rule holds on the paint.
                        if (foot[old] > 0) Assert.That(chunk.Offset[at], Is.EqualTo(offset[old]), where + ": the offset");
                        Assert.That(chunk.Across[at], Is.EqualTo(across[old]), where + ": the slope across");
                    }
            }
            // The trail 2.5 km to the west has its tiles.
            Assert.That(now.Chunks.Keys.Any(k => k.FirstColumn < (int)(Site.OriginX - 2400 - West)), Is.True, "the far trail's tiles");
        }

        static void Say(string line) { TestContext.Progress.WriteLine(line); TestContext.Out.WriteLine(line); }

        // The surface over one design's built trails.
        static TrailSurface Surface(params (TrailShape shape, PointMm head, PointMm tail)[] trails)
        {
            var h = new DesignHistory(DesignDocument.Empty(5));
            var work = new DesignEarthwork(Ground, Site);
            work.Prime(h.Document, h.Terrain);
            foreach (var (shape, head, tail) in trails) Add(h, work, shape, head, tail, graded: false);
            var s = new TrailSurface();
            s.Update(Shapes(h.Document, work), new EditedHeights(Ground, Lattice, h.Terrain));
            return s;
        }

        static int Col(double x) => (int)Math.Round(Site.OriginX + x - West);
        static int Row(double y) => (int)Math.Round(North - (Site.OriginY + y));

        const int Step = TrailSurface.RibbonStep;
        static int Even(int v) => v & ~1;

        // The ribbon as the shader reads it at a lattice column and row (TrailSurface.RibbonAt); zeros where there is none.
        static TrailSurface.RibbonRead Read(TrailSurface s, double column, double row) => s.RibbonAt(column, row, out var read) ? read : default;

        // The largest bend in the rows a metre (their second difference over three neighbouring ribbon points in a line, each
        // holding over half, ÷ the step squared): a smooth field bends little, a step bends a lot.
        static (double step, int triples) RowSteps(TrailSurface s)
        {
            double worst = 0;
            int triples = 0;
            foreach (var pair in s.Chunks)
            {
                var k = pair.Key;
                var a = pair.Value;
                for (int j = 0; j < TrailSurface.RibbonSide; j++)
                    for (int i = 0; i < TrailSurface.RibbonSide; i++)
                    {
                        int c = k.FirstColumn + i * Step, r = k.FirstRow + j * Step, at = j * TrailSurface.RibbonSide + i;
                        if (TrailSurface.RibbonHold(a.Packed[at]) < 0.5f || a.Foot[j * Step * TrailSurface.Side + i * Step] < 1) continue;
                        foreach (var (dc, dr) in new[] { (Step, 0), (0, Step) })
                        {
                            if (!s.TryRibbon(c + dc, r + dr, out var b, out int bt) || TrailSurface.RibbonHold(b.Packed[bt]) < 0.5f) continue;
                            if (!s.TryRibbon(c - dc, r - dr, out var z, out int zt) || TrailSurface.RibbonHold(z.Packed[zt]) < 0.5f) continue;
                            worst = Math.Max(worst, Math.Abs(b.Rows[bt] - 2 * a.Rows[at] + z.Rows[zt]) / (Step * Step));
                            triples++;
                        }
                    }
            }
            return (worst, triples);
        }

        [Test]
        public void TS3_TheMogulRowsRunOnRoundABendWithoutAStep()
        {
            // Task 4.08 B2a (R5, R9): the rows are counted along the trail, continuous round its bends: they change by about a
            // quarter of a mogul a metre (3.5-5 m apart) and smoothly, so three neighbours in a line bend by little (a step of
            // a metre's along, as round a bend before, would bend them by 0.2 or more).
            var s = Surface((Strip(100, (0, 0), (0, -150), (120, -260), (100, -420)), M(0, 0), M(100, -420)));
            var (step, triples) = RowSteps(s);
            Say($"[ribbon] a trail with two bends: the rows' largest bend a metre {step:F4} over {triples} triples");
            Assert.That(triples, Is.GreaterThan(2_500));
            Assert.That(step, Is.LessThan(0.05), "no step round the bends");
        }

        [Test]
        public void TS4_OnATraverseTheRowsRunDownTheTrailNotTheHill()
        {
            // R9: a trail across the hill (the ground falls 0.3 to the south, rises 0.2 to the east) has rows straight across
            // it: at one station every point across the trail is in the same row.
            var s = Surface((Strip(100, (-150, -100), (250, -100)), M(-150, -100), M(250, -100)));
            double worst = 0;
            int columns = 0;
            for (double x = -100; x <= 200; x += 7)
            {
                double lo = double.MaxValue, hi = double.MinValue;
                for (int r = Even(Row(-90)); r <= Row(-110); r += Step)
                {
                    if (!s.TryRibbon(Even(Col(x)), r, out var ch, out int at) || TrailSurface.RibbonHold(ch.Packed[at]) < 0.9f) continue;
                    lo = Math.Min(lo, ch.Rows[at]); hi = Math.Max(hi, ch.Rows[at]);
                }
                if (lo == double.MaxValue) continue;
                worst = Math.Max(worst, hi - lo);
                columns++;
            }
            Say($"[ribbon] a traverse: rows across the trail differ by at most {worst:F3} over {columns} stations");
            Assert.That(columns, Is.GreaterThan(30));
            Assert.That(worst, Is.LessThan(0.05), "no shear across a traverse");
        }

        // Plan v12: no cell of the ribbon's lattice blends two trails, a hairpin's two legs or the ribbon's rim into a mogul:
        // where a cell's four points aren't one ribbon carried on, none of them holds. Returns the cells looked at and the broken ones.
        static (int cells, int broken) NoMogulAcrossABreak(TrailSurface s)
        {
            int cells = 0, broken = 0;
            foreach (var pair in s.Chunks)
                for (int j = 0; j < TrailSurface.RibbonSide; j++)
                    for (int i = 0; i < TrailSurface.RibbonSide; i++)
                    {
                        int c = pair.Key.FirstColumn + i * Step, r = pair.Key.FirstRow + j * Step;
                        var rows = new float[4]; var lanes = new float[4]; var hold = new float[4]; var seed = new ushort[4];
                        for (int q = 0; q < 4; q++)
                            if (s.TryRibbon(c + (q & 1) * Step, r + (q >> 1) * Step, out var ch, out int at))
                            { rows[q] = ch.Rows[at]; lanes[q] = ch.Lanes[at]; hold[q] = TrailSurface.RibbonHold(ch.Packed[at]); seed[q] = ch.Seed[at]; }
                        cells++;
                        bool one = true;
                        for (int q = 1; q < 4; q++)
                            one &= seed[q] == seed[0] && seed[0] != 0 && Math.Abs(rows[q] - rows[0]) <= TrailSurface.RibbonBreak && Math.Abs(lanes[q] - lanes[0]) <= TrailSurface.RibbonBreak;
                        Assert.That(Read(s, c + 1, r + 1).Whole, Is.EqualTo(one), $"the cell at ({c}, {r}) as the shader judges it");
                        if (one) continue;
                        broken++;
                        Assert.That(hold.Max(), Is.Zero, $"the cell at ({c}, {r}) isn't one ribbon (seeds {string.Join(" ", seed)}, rows {string.Join(" ", rows)}), so none of it holds");
                    }
            return (cells, broken);
        }

        [Test]
        public void TS5_TheSpacingFollowsThePitchAndTheRibbonFadesAtJunctionsAndHairpins()
        {
            // Plan v9 decision 2 (MR3): a mature natural field's spacing down the trail by the pitch along it.
            Assert.That(TrailSurface.MogulSpacing(0.1), Is.EqualTo(8.0));
            Assert.That(TrailSurface.MogulSpacing(0.25), Is.EqualTo(8.0));
            Assert.That(TrailSurface.MogulSpacing(0.3), Is.EqualTo(7.25).Within(1e-9));
            Assert.That(TrailSurface.MogulSpacing(0.35), Is.EqualTo(6.5).Within(1e-9));
            Assert.That(TrailSurface.MogulSpacing(0.45), Is.EqualTo(5.75).Within(1e-9));
            Assert.That(TrailSurface.MogulSpacing(0.6), Is.EqualTo(5.25).Within(1e-9));
            Assert.That(TrailSurface.MogulSpacing(0.8), Is.EqualTo(4.5).Within(1e-9));
            Assert.That(TrailSurface.MogulSpacing(1.0), Is.EqualTo(4.25));
            Assert.That(TrailSurface.MogulSpacing(1.5), Is.EqualTo(4.25));
            for (double g = 0; g < 1.5; g += 0.01)
                Assert.That(TrailSurface.MogulSpacing(g + 0.01), Is.LessThanOrEqualTo(TrailSurface.MogulSpacing(g)), "closer as it steepens");
            // Plan v10 ("real size"): the table is the nearest moguls' distance, diagonal neighbours a lane and a row apart.
            Assert.That(TrailSurface.MogulRowShare * Math.Sqrt(1 + TrailSurface.MogulAcrossShare * TrailSurface.MogulAcrossShare), Is.EqualTo(1).Within(0.001));
            Assert.That(TrailSurface.MogulRowSpacing(0.45), Is.EqualTo(0.743 * 5.75).Within(1e-9), "a turn every 4.27 m at 45 %");

            // Two trails crossing: no rows where their ground meets, every row on open trail.
            var s = Surface((Strip(100, (0, 0), (0, -300)), M(0, 0), M(0, -300)),
                            (Strip(80, (-120, -80), (140, -220)), M(-120, -80), M(140, -220)));
            var c = Read(s, Col(0), Row(-145));
            Say($"[ribbon] where the two cross: hold {c.Hold:F2}; spacing down the first {c.Spacing:F2} m");
            Assert.That(c.Hold, Is.LessThan(0.05f), "faded where two trails meet");
            c = Read(s, Col(0), Row(-30));
            Assert.That(c.Hold, Is.EqualTo(1f), "open trail holds");
            Assert.That(c.Spacing, Is.InRange(0.743f * 4.25f, 0.743f * 8f));
            Assert.That(Read(s, Col(0), Row(-2)).Hold, Is.LessThan(0.75f), "faded at the head");
            var (cells, broken) = NoMogulAcrossABreak(s);
            Say($"[ribbon] two trails crossing: {broken} of {cells} cells aren't one ribbon, and none of them holds");
            Assert.That(broken, Is.GreaterThan(20), "the crossing has cells of two trails");

            // A switchback (its legs 24 m apart, 60 ft wide): round the tight turn the rows squeeze on the inside and stretch
            // on the outside but never break, and they fade where they can't hold.
            var u = Surface((Strip(60, (0, 0), (0, -150), (12, -162), (24, -150), (24, 0)), M(0, 0), M(24, 0)));
            var (bend, triples) = RowSteps(u);
            c = Read(u, Col(12), Row(-150));
            Say($"[ribbon] a switchback: the rows' largest bend a metre {bend:F4} over {triples} triples; inside the turn hold {c.Hold:F2}");
            Assert.That(triples, Is.GreaterThan(700));
            // Round a turn of about 12 m radius the rows truly bend (about (R / spacing) / r² ≈ 0.07 at 6 m from its centre);
            // a break would bend them 0.2 or more.
            Assert.That(bend, Is.LessThan(0.12), "no break round the turn");
            Assert.That(c.Hold, Is.LessThan(1f), "squeezed inside the turn, it fades");
            (cells, broken) = NoMogulAcrossABreak(u);
            Say($"[ribbon] a switchback: {broken} of {cells} cells aren't one ribbon, and none of them holds");
        }

        [Test]
        public void TS7_TheRibbonRunsPastThePaintAndKnowsHowFarItsEdgeIs()
        {
            // Plan v11 (owner 2026-11-27: the moguls "end abruptly at the edges of a painted trail ... clip every mogul that
            // isn't able to fully fit"; review R3): past the painted edge the ribbon's rows, lanes, spacing and seed run on, with
            // no hold and no edge, so the shader's blend of a cell never mixes a trail's rows with zeros; on the paint each
            // point knows its distance to the edge (m), which keeps or drops each mogul whole, and the trail's smoothed pitch.
            // Plan v12: read as the shader reads it, the blend of the 2 m ribbon lattice's cell.
            var s = Surface((Strip(100, (0, 0), (0, -300)), M(0, 0), M(0, -300)));
            double half = DesignUnits.FeetToMm(100) / 2000.0;
            ushort seed = 0;
            int painted = 0, past = 0;
            double biasS = 0, biasD = 0; int nS = 0;
            double worstEdge = 0, worstRows = 0, pitchLo = double.MaxValue, pitchHi = 0, laneLo = double.MaxValue, laneHi = 0;
            for (double y = -60; y >= -240; y -= 15)
            {
                float prevRows = -1, prevLanes = 0;
                for (double x = -half - 4.5; x <= half + 4.5; x += 1)
                {
                    Assert.That(s.TryAt(Col(x), Row(y), out var c, out int at), Is.True, $"({x:F1}, {y}) is under the map");
                    var e = Read(s, Col(x), Row(y));
                    Assert.That(e.Rows, Is.GreaterThan(1f), $"({x:F1}, {y}): the rows run on");
                    if (seed == 0) seed = e.Seed;
                    Assert.That(e.Seed, Is.EqualTo(seed), "the trail's own seed, on the paint and past it");
                    if (prevRows >= 0)
                    {
                        worstRows = Math.Max(worstRows, Math.Abs(e.Rows - prevRows));
                        laneLo = Math.Min(laneLo, Math.Abs(e.Lanes - prevLanes)); laneHi = Math.Max(laneHi, Math.Abs(e.Lanes - prevLanes));
                    }
                    prevRows = e.Rows; prevLanes = e.Lanes;
                    double px = Col(x) + West - Site.OriginX;   // the lattice point's own place
                    if (c.Foot[at] > 0)
                    {
                        painted++;
                        if (c.Foot[at] >= 1 && Math.Abs(px) < half - 2) { worstEdge = Math.Max(worstEdge, Math.Abs(e.Edge - (half - Math.Abs(px)))); biasS += e.Edge - (half - Math.Abs(px)); nS++; }
                        pitchLo = Math.Min(pitchLo, e.Pitch); pitchHi = Math.Max(pitchHi, e.Pitch);
                    }
                    else
                    {
                        past++;
                        // The first ribbon point past the paint may share a cell with the paint; beyond it, no hold and no edge.
                        if (Math.Abs(px) > half + Step)
                        {
                            Assert.That(e.Hold, Is.EqualTo(0f), "no hold past the paint");
                            Assert.That(e.Edge, Is.EqualTo(0f), "no edge distance past the paint");
                        }
                        Assert.That(e.Spacing, Is.GreaterThan(3f), "the spacing runs on");
                    }
                }
            }
            // A diagonal trail: the raster's steps along its edge don't reach the edge distance.
            var d = Surface((Strip(100, (0, 0), (200, -200)), M(0, 0), M(200, -200)));
            double worstDiagonal = 0, worstMiddle = 0, mostOver = double.MinValue;
            int diagonal = 0;
            for (double a = 40; a <= 160; a += 3)
                for (double u = -half + 2.5; u <= half - 2.5; u += 0.7)
                {
                    double x = a + u * Math.Sqrt(0.5), y = -a + u * Math.Sqrt(0.5);
                    int c0 = Col(x), r0 = Row(y);
                    double px = c0 + West - Site.OriginX, py = North - r0 - Site.OriginY;   // the lattice point's own place
                    double off = (px + py) * Math.Sqrt(0.5);   // across the line x = -y
                    if (!d.TryAt(c0, r0, out var c, out int at) || c.Foot[at] < 1) continue;
                    float edge = Read(d, c0, r0).Edge;
                    double truth = half - Math.Abs(off), err = edge - truth;
                    // A mogul is kept or dropped within about 6 m of the edge (MogulLight.FitRadius at the widest spacing, and
                    // its strip); farther in the distance only brings the last rows up to full height.
                    if (truth < 8) worstDiagonal = Math.Max(worstDiagonal, Math.Abs(err)); else worstMiddle = Math.Max(worstMiddle, Math.Abs(err));
                    mostOver = Math.Max(mostOver, err);
                    biasD += err;
                    diagonal++;
                }
            // The shader's judgement (MountainTerrain.shader, the ribbon at the mogul's centre): each pixel reads the edge distance
            // at its mogul's centre as it finds it, so one mogul's pixels disagree by their centres' error (MogulReliefTests)
            // times the field's slope, which must stay near the true distance's 1 m a metre. (Extrapolating from the pixel's own
            // cell, as first built, disagreed by 2.5 m: the 1 m raster's steps.)
            double Judged(double x, double y) => Read(d, Site.OriginX + x - West, North - Site.OriginY - y).Edge;
            const double CentreError = 0.25;
            double worstSpread = 0;
            var spreadBy = new double[6];
            int judged = 0;
            for (double a = 50; a <= 150; a += 7.3)
                for (double u = -half + 4; u <= half - 4; u += 1.7)
                {
                    double cx = a + u * Math.Sqrt(0.5), cy = -a + u * Math.Sqrt(0.5), lo = double.MaxValue, hi = double.MinValue;
                    for (int k = 0; k < 24; k++)
                        foreach (double r in new[] { 0.1, CentreError })
                        {
                            double e = Judged(cx + r * Math.Cos(k * Math.PI / 12), cy + r * Math.Sin(k * Math.PI / 12));
                            lo = Math.Min(lo, e); hi = Math.Max(hi, e);
                        }
                    double toEdge = half - Math.Abs(u);
                    int band = Math.Min(5, (int)(toEdge / 2));
                    spreadBy[band] = Math.Max(spreadBy[band], hi - lo);
                    if (toEdge < 9) worstSpread = Math.Max(worstSpread, hi - lo);
                    judged++;
                }
            Say($"[edge] one mogul's pixels, its centre found within {CentreError} m, judge its edge distance within {worstSpread:F2} m ({judged} moguls on the diagonal); by 2 m from the edge: {string.Join(", ", spreadBy.Select(v => v.ToString("F2")))}");
            // Within the fit's soft step (MogulLight.FitSoft, 0.3 m either side): a mogul is kept or dropped nearly whole.
            Assert.That(worstSpread / (2 * CentreError), Is.LessThan(1.25), "the edge distance's slope near the true one's");
            Say($"[edge] {painted} painted and {past} past the paint; rows step at most {worstRows:F3} across, lanes {laneLo:F3}-{laneHi:F3} a metre; edge distance off by at most " +
                $"{worstEdge:F2} m straight, {worstDiagonal:F2} m diagonal within 8 m of the edge ({worstMiddle:F2} m farther in, nowhere over by more than {mostOver:F2} m; {diagonal} points), mean {biasS / Math.Max(1, nS):F2} and {biasD / Math.Max(1, diagonal):F2} m; pitch {pitchLo:F3}-{pitchHi:F3}");
            Assert.That(past, Is.GreaterThan(60), "points past the paint");
            Assert.That(worstRows, Is.LessThan(0.05), "the rows run straight across the edge");
            // The lanes count on evenly across the paint and past it: a lane every 0.9 × the rows' spacing (2.8-5.4 m).
            Assert.That(laneLo, Is.GreaterThan(1 / 5.5), "the lanes run on past the paint");
            Assert.That(laneHi, Is.LessThan(1 / 2.7));
            // The distance comes from the 1 m raster (TrailFootprint.PointClearance), so it errs by up to a cell, and short of the
            // true edge (measured 2026-11-27: mean -0.26 m straight, -0.40 m diagonal; worst 0.91 and 1.01 m): a mogul is dropped
            // a little early, never cut.
            Assert.That(worstEdge, Is.LessThan(1.1), "the edge distance on a straight trail");
            Assert.That(biasS / nS, Is.InRange(-0.5, 0.1), "short of the edge, not past it, on a straight trail");
            Assert.That(diagonal, Is.GreaterThan(300));
            Assert.That(worstDiagonal, Is.LessThan(1.2), "the edge distance on a diagonal trail");
            // Plan v12: toward the trail's middle the 2 m lattice's blend rounds the distance's ridge off a little more (measured
            // 2026-11-28: 1.37 m short at 15 m); it is never long, so a mogul is dropped early or stands a little low, never cut.
            Assert.That(worstMiddle, Is.LessThan(1.6), "the edge distance toward the middle of a diagonal trail");
            Assert.That(mostOver, Is.LessThan(0.1), "never past the true distance");
            Assert.That(biasD / diagonal, Is.InRange(-0.6, 0.1), "short of the edge, not past it, on a diagonal trail");
            Assert.That(pitchLo, Is.GreaterThan(0.2), "the pitch down a 0.3 fall");
            Assert.That(pitchHi, Is.LessThan(0.4));
        }

        [Test]
        public void TS6_TheLanesFollowThePitchGentlyAndEachTrailHasItsOwnSeed()
        {
            // O-MR3 (owner 2026-11-27: "spacing and size of moguls should vary based on slope"): the skiers' lanes across the
            // trail are 0.9 × the rows, both smoothed over ±10 m (plan v10 review P5), so a mogul keeps its shape on every
            // pitch and the columns drift gently, never fan (MR8); and each trail starts the tile at its own place (MR4).
            // Plan v12: the lanes are counted at each ribbon point, the offset over 0.9 × the rows' spacing.
            var s = Surface((Strip(100, (0, 0), (0, -300)), M(0, 0), M(0, -300)),
                            (Strip(80, (300, 0), (420, -300)), M(300, 0), M(420, -300)));
            var seeds = new HashSet<ushort>[2] { new HashSet<ushort>(), new HashSet<ushort>() };
            float downLo = float.MaxValue, downHi = 0;
            double worstLane = 0;
            int held = 0;
            foreach (var pair in s.Chunks)
            {
                var c = pair.Value;
                for (int at = 0; at < c.Packed.Length; at++)
                {
                    if (TrailSurface.RibbonHold(c.Packed[at]) < 0.5f) continue;
                    int i = at % TrailSurface.RibbonSide, j = at / TrailSurface.RibbonSide;
                    int k = pair.Key.FirstColumn + i * Step < Col(150) ? 0 : 1;
                    seeds[k].Add(c.Seed[at]);
                    float down = TrailSurface.RibbonSpacing(c.Packed[at]);
                    downLo = Math.Min(downLo, down); downHi = Math.Max(downHi, down);
                    // The lanes are the offset in lanes of 0.9 × the rows' spacing (the packed spacing is within a 64th of a metre).
                    double offset = c.Offset[j * Step * TrailSurface.Side + i * Step];
                    worstLane = Math.Max(worstLane, Math.Abs(c.Lanes[at] * 0.9 * down - offset) - 0.9 / 64 * Math.Abs(c.Lanes[at]));
                    held++;
                }
            }
            // Down the first trail's middle, a metre at a time: the spacing changes, but gently.
            float step = 0, prev = -1;
            for (int y = -20; y >= -280; y--)
            {
                float across = 0.9f * Read(s, Col(0), Row(y)).Spacing;
                if (prev >= 0) step = Math.Max(step, Math.Abs(across - prev));
                prev = across;
            }
            Say($"[ribbon] rows down {downLo:F2}-{downHi:F2} m, the lanes 0.9 of them (the lanes' count off the offset by at most {worstLane:F3} m over {held} points); " +
                $"the lanes' largest change a metre {step:F3} m; seeds {string.Join(", ", seeds[0])} and {string.Join(", ", seeds[1])}");
            Assert.That(TrailSurface.MogulAcrossShare, Is.EqualTo(0.9));
            Assert.That(held, Is.GreaterThan(2_000));
            Assert.That(downLo, Is.GreaterThanOrEqualTo(0.743f * 4.25f - 1 / 64f));
            Assert.That(downHi, Is.LessThanOrEqualTo(0.743f * 8f + 1 / 64f));
            Assert.That(worstLane, Is.LessThan(0.01), "every mogul its shape: a lane is 0.9 of a row (P5)");
            Assert.That(downHi - downLo, Is.GreaterThan(0.1f), "the spacing follows the pitch");
            Assert.That(step, Is.LessThan(0.05f), "gently: the columns drift, never fan");
            for (int k = 0; k < 2; k++)
            {
                Assert.That(seeds[k], Has.Count.EqualTo(1), $"trail {k + 1}: one seed");
                Assert.That(seeds[k].First(), Is.Not.Zero);
            }
            Assert.That(seeds[0].First(), Is.Not.EqualTo(seeds[1].First()), "each trail its own seed");
            Assert.That(TrailSurface.SeedOf(new TrailId(12345)), Is.EqualTo(TrailSurface.SeedOf(new TrailId(12345))), "the same every time");
        }

        [Test]
        public void TS8_TheRibbonIsASmallTableOfItsOwnAndItsPackedNumbersComeBack()
        {
            // Plan v12 (findings W2): the ribbon sits on every second lattice point each way, a quarter of the points, with its
            // hold, edge distance, spacing and pitch a byte each; the trail's own fields are as they were before the moguls.
            Assert.That(TrailSurface.RibbonStep, Is.EqualTo(2));
            Assert.That(TrailSurface.RibbonSide * TrailSurface.RibbonStep, Is.EqualTo(TrailSurface.Side));
            var chunk = new TrailSurface.Chunk(new EditTileKey(0, 0));
            Assert.That(chunk.Rows.Length, Is.EqualTo(chunk.Foot.Length / 4));
            Assert.That(chunk.Lanes.Length + chunk.Packed.Length + chunk.Seed.Length, Is.EqualTo(3 * chunk.Rows.Length));
            for (double hold = 0; hold <= 1; hold += 0.013)
                Assert.That(TrailSurface.RibbonHold(TrailSurface.PackRibbon(hold, 3, 4, 0.3)), Is.EqualTo(hold).Within(0.5 / 255 + 1e-6));
            for (double edge = 0; edge <= 31.8; edge += 0.07)
                Assert.That(TrailSurface.RibbonEdge(TrailSurface.PackRibbon(1, edge, 4, 0.3)), Is.EqualTo(edge).Within(TrailSurface.RibbonEdgeUnit / 2 + 1e-6));
            for (double spacing = 0.743 * 4.25; spacing <= 0.743 * 8; spacing += 0.011)
                Assert.That(TrailSurface.RibbonSpacing(TrailSurface.PackRibbon(1, 3, spacing, 0.3)), Is.EqualTo(spacing).Within(TrailSurface.RibbonSpacingUnit / 2 + 1e-6));
            for (double pitch = 0; pitch <= 1.27; pitch += 0.003)
                Assert.That(TrailSurface.RibbonPitch(TrailSurface.PackRibbon(1, 3, 4, pitch)), Is.EqualTo(pitch).Within(TrailSurface.RibbonPitchUnit / 2 + 1e-6));
            // Past its range each holds at its end, and nothing spills into its neighbour.
            uint most = TrailSurface.PackRibbon(2, 500, 50, 9), least = TrailSurface.PackRibbon(-1, -1, 0, -1);
            Assert.That(most, Is.EqualTo(0xFFFFFFFFu));
            Assert.That(least, Is.Zero);
            Assert.That(TrailSurface.RibbonHold(most), Is.EqualTo(1f));
        }

        [Test]
        public void TS9_TheMogulsDirectionsComeFromTheRibbonsFourPoints()
        {
            // Plan v12 (owner 2026-11-28: "can we not just grab slope about the centerline rather than complex derivatives?"):
            // the down-trail and across-trail directions and the moguls' sizes on the ground are the slopes of the cell's blend
            // of its four ribbon points (TrailSurface.RibbonAt, the shader's twin), no screen derivatives. On a straight trail
            // down the line x = -y they are the trail's own: the rows count 1 ÷ their spacing a metre down it, the lanes
            // 1 ÷ (0.9 × the spacing) a metre across it, square to each other.
            var d = Surface((Strip(100, (0, 0), (200, -200)), M(0, 0), M(200, -200)));
            double half = DesignUnits.FeetToMm(100) / 2000.0, worstDown = 0, worstAcross = 0, worstRate = 0, worstLaneRate = 0;
            int read = 0;
            for (double a = 40; a <= 160; a += 2.3)
                for (double u = -half + 3; u <= half - 3; u += 1.1)
                {
                    double x = a + u * Math.Sqrt(0.5), y = -a + u * Math.Sqrt(0.5);
                    var e = Read(d, Site.OriginX + x - West, North - Site.OriginY - y);
                    if (e.Hold < 0.99f) continue;
                    double down = Math.Atan2(e.RowsNorth, e.RowsEast) * 180 / Math.PI, across = Math.Atan2(e.LanesNorth, e.LanesEast) * 180 / Math.PI;
                    worstDown = Math.Max(worstDown, Math.Abs(down - -45));
                    worstAcross = Math.Max(worstAcross, Math.Min(Math.Abs(across - 45), Math.Abs(across - -135)));
                    double rate = Math.Sqrt(e.RowsEast * e.RowsEast + e.RowsNorth * e.RowsNorth), laneRate = Math.Sqrt(e.LanesEast * e.LanesEast + e.LanesNorth * e.LanesNorth);
                    worstRate = Math.Max(worstRate, Math.Abs(rate * e.Spacing - 1));
                    worstLaneRate = Math.Max(worstLaneRate, Math.Abs(laneRate * 0.9 * e.Spacing - 1));
                    read++;
                }
            Say($"[direction] a straight diagonal trail, {read} points: down the trail within {worstDown:F2}°, across within {worstAcross:F2}°; " +
                $"the rows' rate × spacing within {worstRate:F3} of 1, the lanes' within {worstLaneRate:F3}");
            Assert.That(read, Is.GreaterThan(1_000));
            Assert.That(worstDown, Is.LessThan(2), "down the trail");
            Assert.That(worstAcross, Is.LessThan(2), "across the trail");
            Assert.That(worstRate, Is.LessThan(0.05), "a row a spacing");
            Assert.That(worstLaneRate, Is.LessThan(0.05), "a lane 0.9 of a spacing");

            // Round two bends the direction turns with the trail, a little a cell: no jump between neighbouring cells.
            var s = Surface((Strip(100, (0, 0), (0, -150), (120, -260), (100, -420)), M(0, 0), M(100, -420)));
            double worstTurn = 0, rateLo = double.MaxValue, rateHi = 0;
            int pairs = 0;
            foreach (var pair in s.Chunks)
                for (int j = 0; j < TrailSurface.RibbonSide; j++)
                    for (int i = 0; i < TrailSurface.RibbonSide; i++)
                    {
                        double c = pair.Key.FirstColumn + i * Step + 1, r = pair.Key.FirstRow + j * Step + 1;   // a cell's middle
                        var e = Read(s, c, r);
                        if (e.Hold < 0.99f) continue;
                        double rate = Math.Sqrt(e.RowsEast * e.RowsEast + e.RowsNorth * e.RowsNorth) * e.Spacing;
                        rateLo = Math.Min(rateLo, rate); rateHi = Math.Max(rateHi, rate);
                        foreach (var (dc, dr) in new[] { (Step, 0), (0, Step) })
                        {
                            var n = Read(s, c + dc, r + dr);
                            if (n.Hold < 0.99f) continue;
                            double dot = (e.RowsEast * n.RowsEast + e.RowsNorth * n.RowsNorth) /
                                         Math.Sqrt((e.RowsEast * e.RowsEast + e.RowsNorth * e.RowsNorth) * (n.RowsEast * n.RowsEast + n.RowsNorth * n.RowsNorth));
                            worstTurn = Math.Max(worstTurn, Math.Acos(Math.Min(1, dot)) * 180 / Math.PI);
                            pairs++;
                        }
                    }
            Say($"[direction] round two bends, {pairs} neighbouring cells: the direction turns at most {worstTurn:F2}° a cell; the rows' rate × spacing {rateLo:F2}-{rateHi:F2}");
            Assert.That(pairs, Is.GreaterThan(2_000));
            Assert.That(worstTurn, Is.LessThan(8), "the direction turns a little a cell, never jumps");
            Assert.That(rateLo, Is.GreaterThan(0.5), "squeezed or stretched round a bend by less than two");
            Assert.That(rateHi, Is.LessThan(2.0));
        }

        // The trail map's fields as task 07 worked them out before task P3-11: each trail located over the whole window.
        static (float[], float[], float[], float[], float[]) Old(List<TrailSurface.Shape> shapes, EditedHeights edited, int c0, int r0, int w, int h)
        {
            var lattice = edited.Lattice;
            var foot = new float[w * h];
            var graded = new float[w * h];
            var change = new float[w * h];
            var offset = new float[w * h];
            var across = new float[w * h];
            var nearest = new double[w * h];
            for (int i = 0; i < nearest.Length; i++) nearest[i] = double.MaxValue;
            foreach (var s in shapes)
            {
                var line = s.Line;
                double half = s.Half;
                var fp = s.Footprint;
                var along = new double[line.Length / 2];
                for (int k = 1; k < along.Length; k++)
                    along[k] = along[k - 1] + Math.Sqrt(Math.Pow(line[2 * k] - line[2 * k - 2], 2) + Math.Pow(line[2 * k + 1] - line[2 * k - 1], 2));
                var located = TrailGrader.Locate(line, along, lattice, c0, r0, w, h, 0, 0, half + 2);
                for (int i = 0; i < w * h; i++)
                {
                    double d = located.Dist[i];
                    if (d > half + 2) continue;
                    int pc = c0 + i % w, pr = r0 + i / w;
                    if (!fp.Contains(pc, pr) && !fp.Contains(pc - 1, pr - 1)) continue;
                    float cover = Math.Max(0f, Math.Min(1f, (float)fp.PointClearance(pc, pr)));
                    if (cover > foot[i]) foot[i] = cover;
                    if (s.Graded && cover > graded[i]) graded[i] = cover;
                    if (d >= nearest[i]) continue;
                    nearest[i] = d;
                    offset[i] = (float)located.Offset[i];
                }
            }
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                {
                    int at = j * w + i;
                    if (foot[at] <= 0 && nearest[at] > 1e9) continue;
                    int c = c0 + i, r = r0 + j;
                    double x = lattice.X(c), y = lattice.Y(r);
                    change[at] = (float)(edited.AtPoint(c, r) - edited.Source.At(x, y));
                    if (i == 0 || j == 0 || i == w - 1 || j == h - 1) continue;
                    double ux = (offset[at + 1] - offset[at - 1]) / 2, uy = (offset[at - w] - offset[at + w]) / 2;
                    double len = Math.Sqrt(ux * ux + uy * uy);
                    if (len < 1e-6) continue;
                    ux /= len;
                    uy /= len;
                    double slope = (edited.At(x + 2 * ux, y + 2 * uy) - edited.At(x - 2 * ux, y - 2 * uy)) / 4;
                    across[at] = (float)Math.Abs(slope);
                }
            return (foot, change, graded, offset, across);
        }
    }
}
