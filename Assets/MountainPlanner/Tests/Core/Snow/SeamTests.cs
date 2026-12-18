using System;
using MountainPlanner.Domain.Snow;
using MountainPlanner.Simulation;
using NUnit.Framework;

namespace MountainPlanner.Tests
{
    /// <summary>
    /// Task 4.38, SN-39's seam (owner 2026-12-17): where a groomed trail's snow meets another trail's, its last 2 m ease
    /// into the other's surface when the groomer has been, never on a change of layout. The other trail's snow is never
    /// moved, the groomed trail keeps its water exactly, and only cells the night worked are eased.
    /// </summary>
    public sealed class SeamTests
    {
        static void Say(string line) { TestContext.Progress.WriteLine(line); TestContext.Out.WriteLine(line); }

        // Two runs side by side, centre lines 24 m apart, 30 m wide: they share a 6 m strip, split by the nearer centre line.
        static TrailSnowLayout Pair(bool ranked = false, int ratingA = 0, int ratingB = 0)
        {
            var a = TrailSnowWorldTests.Run(1, 150_000, false);
            var b = TrailSnowWorldTests.Run(2, 174_000, false);
            if (ranked) { a.Ranked = b.Ranked = true; a.RatingRank = ratingA; b.RatingRank = ratingB; }
            return TrailSnowWorldTests.Layout(a, b);
        }

        /// <summary>A world with the pair, trail B's snow made deeper by <paramref name="extraUm"/> µm of water a cell.</summary>
        static SimWorld World(TrailSnowLayout layout, int extraUm)
        {
            var w = TrailSnowWorldTests.World(600, layout);
            w.JoinSnow();
            var fine = w.FineSnow;
            for (int f = 0; f < fine.Cells; f++) if (fine.Layout.Owner[f] == 1) fine.Swe[f] += extraUm;
            w.RateTrailsNow();
            return w;
        }

        /// <summary>The fine cell holding the point (mm), or −1.</summary>
        static int FineAt(TrailSnowLayout L, long x, long y)
        {
            long s = L.FineMetres * 1000L, cellMm = s * L.PerSide;
            long ci = Math.DivRem(x - L.OriginXMm, cellMm, out long rx), cj = Math.DivRem(y - L.OriginYMm, cellMm, out long ry);
            if (rx < 0 || ry < 0 || ci < 0 || cj < 0 || ci >= L.GridWidth || cj >= L.GridHeight) return -1;
            int b = L.BlockOf((int)(cj * L.GridWidth + ci));
            return b < 0 ? -1 : b * L.BlockCells + (int)(ry / s) * L.PerSide + (int)(rx / s);
        }

        // A groom that marks every workable cell of the trail as worked tonight and moves no snow (blend 0, no packing).
        static bool MarkWorked(SimWorld w, int t) => w.GroomTrail(t, new GroomStrength(Pacing.Default.GroomLightReachMm, 0, 0, false));

        [Test]
        public void SE01_AGroomedTrailsEdgeEasesIntoTheOtherTrailAndNeverMovesIt()
        {
            var w = World(Pair(), 120_000);
            var fine = w.FineSnow;
            var L = fine.Layout;
            Assert.That(w.SeamCellsOf(0), Is.GreaterThan(100), "trail A has a seam where it meets B");
            Assert.That(MarkWorked(w, 0), Is.True);
            var before = (int[])fine.Swe.Clone();
            long waterA = 0;
            for (int f = 0; f < fine.Cells; f++) if (L.Owner[f] == 0) waterA += fine.Swe[f];
            // The step across the line before: A's last cell and B's first, on one row across mid-trail.
            int rowA = -1, rowB = -1;
            for (int f = 0; f < fine.Cells && rowA < 0; f++)
            {
                if (L.Owner[f] != 0) continue;
                L.CentreMm(f, out long x, out long y);
                if (Math.Abs(y) > 2_000 || f + 1 >= fine.Cells || L.Owner[f + 1] != 1) continue;
                L.CentreMm(f + 1, out long x1, out long y1);
                if (y1 == y && x1 > x) { rowA = f; rowB = f + 1; }
            }
            Assert.That(rowA, Is.GreaterThanOrEqualTo(0), "a place on the line, A west of B");
            long stepBefore = fine.DepthUm(rowB) - fine.DepthUm(rowA);

            L.CentreMm(rowA, out long ax, out long ay);
            string Profile()
            {
                var sb = new System.Text.StringBuilder();
                for (int d = -8; d <= 9; d++)
                {
                    int f = FineAt(L, ax + d * L.FineMetres * 1000L, ay);
                    sb.Append(' ').Append(f < 0 ? -1 : fine.DepthUm(f) / 1000);
                }
                return sb.ToString();
            }
            Say($"[seam profile] mm, A's cells -8..0 then B's 1..9 (line between 0 and 1): before{Profile()}");
            Assert.That(w.SeamEase(0, 0), Is.True, "snow moved");
            Say($"[seam profile] after{Profile()}");
            long stepAfter = fine.DepthUm(rowB) - fine.DepthUm(rowA);
            long waterAfter = 0, seamGain = 0, inner = 0;
            int changedB = 0;
            for (int f = 0; f < fine.Cells; f++)
            {
                if (L.Owner[f] == 1 && fine.Swe[f] != before[f]) changedB++;
                if (L.Owner[f] != 0) continue;
                waterAfter += fine.Swe[f];
                long d = fine.Swe[f] - before[f];
                if (d > 1_000) seamGain += d; else inner = Math.Max(inner, Math.Abs(d));
            }
            Say($"[seam] step across the line {stepBefore / 1000} mm -> {stepAfter / 1000} mm; seam cells {w.SeamCellsOf(0)}; " +
                $"seam gained {seamGain} µm of water, the most any other cell gave {inner} µm");
            Assert.That(changedB, Is.Zero, "the other trail's snow is never moved");
            Assert.That(waterAfter, Is.EqualTo(waterA), "the groomed trail keeps its water exactly");
            Assert.That(stepBefore, Is.GreaterThan(100_000), "B stood well over A");
            Assert.That(stepAfter, Is.LessThan(stepBefore / 2), "the step is eased");
            Assert.That(inner, Is.LessThan(seamGain / 50), "the water comes a little from each of many cells");
        }

        [Test]
        public void SE02_CellsTheNightDidNotWorkAreLeftAlone()
        {
            var w = World(Pair(), 120_000);
            var before = (int[])w.FineSnow.Swe.Clone();
            Assert.That(w.SeamEase(0, 0), Is.False, "no groomer has been");
            Assert.That(w.FineSnow.Swe, Is.EqualTo(before));
        }

        [Test]
        public void SE03_ANewOwnerChangesNoSnowUntilAGroomerComes()
        {
            // Owner 2026-12-17: "When the user changes trail assignments, the snow layer shouldn't change automatically."
            var first = Pair(ranked: true, ratingA: 0, ratingB: 2);
            var second = Pair(ranked: true, ratingA: 2, ratingB: 0);
            int moved = 0;
            for (int f = 0; f < first.FineCells; f++) if (first.Owner[f] != second.Owner[f]) moved++;
            Assert.That(moved, Is.GreaterThan(100), "the shared strip changes hands");
            var w = World(first, 120_000);
            var fine = w.FineSnow;
            var swe = (int[])fine.Swe.Clone(); var density = (ushort[])fine.Density.Clone(); var type = (byte[])fine.Type.Clone();
            var flags = (byte[])fine.Flags.Clone();
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, second));
            w.JoinSnow();
            var now = w.FineSnow;
            Assert.That(now.Layout, Is.SameAs(second));
            Assert.That(now.Swe, Is.EqualTo(swe), "every cell keeps its snow");
            Assert.That(now.Density, Is.EqualTo(density));
            Assert.That(now.Type, Is.EqualTo(type));
            Assert.That(now.Flags, Is.EqualTo(flags));
        }

        [Test]
        public void SE04_RunsThatMeetNoOtherHaveNoSeam()
        {
            var w = TrailSnowWorldTests.World(600, TrailSnowWorldTests.Layout(TrailSnowWorldTests.Run(1, 150_000, false)));
            w.JoinSnow();
            Assert.That(w.SeamCellsOf(0), Is.Zero);
        }
    }
}
