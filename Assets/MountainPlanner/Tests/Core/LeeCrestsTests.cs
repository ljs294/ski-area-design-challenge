using System;
using System.Linq;
using MountainPlanner.Domain.Snow;
using NUnit.Framework;

namespace MountainPlanner.Tests
{
    /// <summary>Task 4.08 PR C-c: the lee crests the wind lips and cornices stand on (<see cref="LeeCrests"/>). Engine-free.</summary>
    public sealed class LeeCrestsTests
    {
        // A ridge running north-south: gentle ground rising east to a break at x = 0, then a 45° wall down 40 m, then flat.
        static double Ridge(double x, double z) => x < 0 ? 100 + 0.1 * x : x < 40 ? 100 - x : 60;
        static double None(double x, double z) => 0;
        static readonly double[] FromWest = { 0, 0, 0, 0, 0, 0, 1, 0 }, FromEast = { 0, 0, 1, 0, 0, 0, 0, 0 };

        static LeeCrests Find(Func<double, double, double> h, double[] from, Func<double, double, double> canopy = null) =>
            LeeCrests.Find(h, canopy ?? None, new LeeCrests.Rose(from), -100, -100, 200, 200);

        static LeeCrests.Point[] Scored(LeeCrests c) => c.Points.Where(p => p.Score > 0).ToArray();

        [Test]
        public void TheRoseFacesDownwind()
        {
            var rose = new LeeCrests.Rose(FromWest);
            Assert.That(rose.Lee(1, 0), Is.EqualTo(1).Within(1e-9), "a west wind's lee faces east");
            Assert.That(rose.Lee(-1, 0), Is.EqualTo(0).Within(1e-9));
            Assert.That(rose.Lee(0, 1), Is.EqualTo(0).Within(1e-9));
            Assert.That(rose.Lee(Math.Sqrt(0.5), Math.Sqrt(0.5)), Is.EqualTo(Math.Sqrt(0.5)).Within(1e-6));
        }

        [Test]
        public void TheBreakOverTheLeeScores()
        {
            var c = Find(Ridge, FromWest);
            var scored = Scored(c);
            Assert.That(scored.Length, Is.GreaterThan(50));
            foreach (var p in scored)
            {
                Assert.That(p.X, Is.InRange(-4.0, 4.0), "on the break, not the wall's foot at 40 m");
                Assert.That(p.OutX, Is.GreaterThan(0.95), "facing out over the drop");
            }
            Assert.That(scored.Count(p => p.Score > 0.8), Is.GreaterThan(scored.Length / 2), "a clean lee crest scores high");
            var (metres, _) = c.Lines();
            Assert.That(metres, Is.InRange(180.0, 210.0), "the whole 200 m ridge");
        }

        [Test]
        public void CornicesGoToTheBestCrests()
        {
            // The wall grows from 14 m at the south end to 54 m at the north: the tallest stretch ranks highest.
            double Growing(double x, double z)
            {
                double wall = 14 + 0.2 * (z + 100);
                return x < 0 ? 100 + 0.1 * x : 100 - Math.Min(x, wall);
            }
            var c = Find(Growing, FromWest);
            var (_, share) = c.Lines();
            Assert.That(share, Is.InRange(0.08, 0.22), "about the top 10-20 % of the crest");
            var corniced = Scored(c).Where(p => p.Cornice > 0).ToArray();
            Assert.That(corniced.Min(p => p.Z), Is.GreaterThan(30), "at the tall end");
            Assert.That(Scored(Find(Ridge, FromWest)).All(p => p.Cornice > 0.99), "one even crest: all of it is the best");
        }

        [Test]
        public void ARollOverAnOpenSlopeHasNoCornice()
        {
            // Gentle ground breaking onto a long 35° open slope: steep enough for a break and a fall, but no steep face.
            double Roll(double x, double z) => x < 0 ? 100 + 0.1 * x : 100 - 0.7 * x;
            Assert.That(Find(Roll, FromWest).Points.Where(p => p.Cornice > 0), Is.Empty, "a lip at most: no cornice over an open slope");
        }

        [Test]
        public void TheWindwardSideDoesNotScore()
        {
            Assert.That(Scored(Find(Ridge, FromEast)), Is.Empty, "with the wind from the east the wall is windward");
        }

        [Test]
        public void ForestTakesTheCrestAway()
        {
            Assert.That(Scored(Find(Ridge, FromWest, (x, z) => 1)), Is.Empty);
        }

        [Test]
        public void ABenchUnderASummitIsNotACrest()
        {
            // 40 m of ground rising behind the break, from 20 m back to 60 m back.
            double Bench(double x, double z) => x < 0 ? 100 + Math.Min(40, Math.Max(0, -x - 20)) : Ridge(x, z);
            var scored = Scored(Find(Bench, FromWest));
            Assert.That(scored.Where(p => p.X > -30), Is.Empty, "the bench's own break, under the summit");
            Assert.That(scored.Where(p => p.X < -50), Is.Not.Empty, "the summit's east wall is a lee crest of its own");
        }

        [Test]
        public void ShortLinesAreDropped()
        {
            // A notch 8 m wide: its end wall faces the lee, but is far shorter than a line must be.
            double Notch(double x, double z) => Math.Abs(z) < 4 && x >= 0 ? Ridge(x, z) : 100 + 0.1 * Math.Min(x, 0);
            Assert.That(Scored(Find(Notch, FromWest)), Is.Empty);
        }

        [Test]
        public void TheLipMapIsSignedTowardTheLee()
        {
            var c = Find(Ridge, FromWest);
            Assert.That(c.I1, Is.GreaterThan(c.I0));
            int j = c.Depth / 2;
            float At(double x, out float score)
            {
                int i = (int)Math.Floor((x - c.West) / LeeCrests.Spacing);
                score = c.Score[j * c.Width + i];
                return c.Distance[j * c.Width + i];
            }
            var breakX = Scored(c).Average(p => p.X);
            Assert.That(At(-7, out float sBehind), Is.EqualTo(-7 - breakX).Within(1.5), "behind the crest: negative");
            Assert.That(At(5, out float sOut), Is.EqualTo(5 - breakX).Within(1.5), "out over the lee: positive");
            Assert.That(sBehind, Is.GreaterThan(0.5));
            Assert.That(sOut, Is.GreaterThan(0.5));
            At(-60, out float sFar);
            Assert.That(sFar, Is.EqualTo(0), "past the reach: no crest");
        }

        [Test]
        public void TheSameGroundGivesTheSameCrests()
        {
            var a = Find(Ridge, FromWest);
            var b = Find(Ridge, FromWest);
            Assert.That(b.Points.Count, Is.EqualTo(a.Points.Count));
            Assert.That(b.Distance, Is.EqualTo(a.Distance));
            Assert.That(b.Score, Is.EqualTo(a.Score));
        }
    }
}
