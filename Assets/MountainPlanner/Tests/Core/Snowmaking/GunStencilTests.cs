using System;
using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using NUnit.Framework;

namespace MountainPlanner.Tests.Snowmaking
{
    /// <summary>
    /// SG-03 v3 (task 4.16 round 2): a fixed gun's landing patch on 1 m cells, out from the gun, the same in any wind.
    /// A 20 ft stick throws 80 ft (24.4 m); a 30 ft stick 125 ft (38.1 m).
    /// </summary>
    public sealed class GunStencilTests
    {
        static readonly GunSpec Stick20 = GunCatalog.Spec(GunModel.Stick20), Stick30 = GunCatalog.Spec(GunModel.Stick30);
        const double FtPerCell = 1000 / 304.8;

        /// <summary>Each cell's distance down the aim and across it, ft.</summary>
        static (double along, double across) At(GunStencil s, int k, int aimCentideg)
        {
            double a = aimCentideg / 18_000.0 * Math.PI, ax = Math.Sin(a), ay = Math.Cos(a);
            double x = s.Dx[k] * FtPerCell, y = s.Dy[k] * FtPerCell;
            return (x * ax + y * ay, x * ay - y * ax);
        }

        [Test]
        public void WeightsSumToExactlyOne()
        {
            foreach (var spec in GunCatalog.Models)
                foreach (int aim in new[] { 0, 4_500, 13_300, 27_000 })
                {
                    var s = GunStencil.Build(spec, aim);
                    Assert.That(s.Weight.Sum(), Is.EqualTo(GunStencil.Total), $"{spec.Name} aim {aim}");
                    Assert.That(s.Weight.All(w => w > 0), Is.True, "no empty cells kept");
                }
        }

        /// <summary>Owner 2026-12-01: "the gun should have the centre of its whale further away": nothing near the gun.</summary>
        [Test]
        public void NothingLandsNearTheGun()
        {
            foreach (var spec in GunCatalog.Models)
            {
                var s = GunStencil.Build(spec, 0);
                double nearest = Enumerable.Range(0, s.Count).Min(k => At(s, k, 0).along);
                double clear = (GunStencil.StartShare - GunStencil.SkirtReach) * spec.ThrowFt - FtPerCell;
                Assert.That(nearest, Is.GreaterThan(clear), $"{spec.Name}: the first snow is {nearest:0} ft out");
                Assert.That(s.Weight.Where((w, k) => s.Dx[k] == 0 && s.Dy[k] == 0).Sum(), Is.Zero, "none on the gun's own cell");
            }
        }

        [Test]
        public void TheMostLandsAtSevenTenthsOfTheThrow()
        {
            var s = GunStencil.Build(Stick30, 0);
            var bands = new double[12];
            for (int k = 0; k < s.Count; k++)
            {
                int band = (int)(At(s, k, 0).along / Stick30.ThrowFt * 10);
                if (band >= 0 && band < bands.Length) bands[band] += s.Weight[k];
            }
            int peak = Array.IndexOf(bands, bands.Max());
            Assert.That(peak, Is.EqualTo(6).Or.EqualTo(7), $"the heaviest tenth of the throw: {peak}");
            double far = Enumerable.Range(0, s.Count).Max(k => At(s, k, 0).along);
            Assert.That(far, Is.LessThanOrEqualTo((GunStencil.EndShare + GunStencil.SkirtReach) * Stick30.ThrowFt + FtPerCell));
        }

        [Test]
        public void ATeardropWiderAtTheFarEnd()
        {
            var s = GunStencil.Build(Stick30, 0);
            double Width(double from, double to)
            {
                double w = 0;
                for (int k = 0; k < s.Count; k++)
                {
                    var (a, c) = At(s, k, 0);
                    if (a >= from && a < to) w = Math.Max(w, Math.Abs(c));
                }
                return w;
            }
            double t = Stick30.ThrowFt;
            Assert.That(Width(0.95 * t, 1.05 * t), Is.GreaterThan(1.4 * Width(0.30 * t, 0.40 * t)));
        }

        [Test]
        public void TheGroundGunIsNarrower()
        {
            var ground = GunCatalog.Spec(GunModel.Ground);
            var stick = GunCatalog.Spec(GunModel.Stick20);   // the nearest throw (80 ft against its 60, owner 2026-12-06)
            Assert.That(ground.ThrowFt, Is.EqualTo(60), "owner 2026-12-06: 30 ft landed too close to it");
            Assert.That(GunCatalog.Spec(GunModel.SuperLynx).ThrowFt, Is.EqualTo(150), "and the fan gun's 225 ft was too far");
            Assert.That(GunCatalog.Spec(GunModel.SuperLynxTower).ThrowFt, Is.EqualTo(150));
            double Width(GunStencil s) => Enumerable.Range(0, s.Count).Max(k => Math.Abs(At(s, k, 0).across));
            // Narrower for its throw: a fifth of it, where a stick's patch is a third of its throw.
            Assert.That(Width(GunStencil.Build(ground, 0)) / ground.ThrowFt, Is.LessThan(Width(GunStencil.Build(stick, 0)) / stick.ThrowFt));
        }

        [Test]
        public void TheAimTurnsIt()
        {
            var north = GunStencil.Build(Stick20, 0);
            var east = GunStencil.Build(Stick20, 9_000);
            double ny = 0, ex = 0;
            for (int k = 0; k < north.Count; k++) ny += north.Dy[k] * (double)north.Weight[k];
            for (int k = 0; k < east.Count; k++) ex += east.Dx[k] * (double)east.Weight[k];
            Assert.That(ny / GunStencil.Total * FtPerCell, Is.EqualTo(ex / GunStencil.Total * FtPerCell).Within(1.5), "the same patch, turned");
            Assert.That(ny / GunStencil.Total * FtPerCell, Is.GreaterThan(0.6 * Stick20.ThrowFt).And.LessThan(0.8 * Stick20.ThrowFt));
        }

        [Test]
        public void TheKeyIsTheModelAndTheAim()
        {
            Assert.That(GunStencil.Key(Stick30, 100), Is.Not.EqualTo(GunStencil.Key(Stick30, 0)));
            Assert.That(GunStencil.Key(Stick30, 36_100), Is.EqualTo(GunStencil.Key(Stick30, 100)));
            Assert.That(GunStencil.Key(GunCatalog.Spec(GunModel.Ground), 0), Is.Not.EqualTo(GunStencil.Key(Stick30, 0)));
            var a = GunStencil.Build(Stick30, 4_500);
            var b = GunStencil.Build(Stick30, 4_500);
            Assert.That(a.Weight, Is.EqualTo(b.Weight));
            Assert.That(a.Dx, Is.EqualTo(b.Dx));
        }

        [Test]
        public void TheOutlineBoundsThePatch()
        {
            var o = GunStencil.Outline(Stick20, 0);
            Assert.That(o.Min(p => p.y), Is.GreaterThan(0.2 * Stick20.ThrowFt));
            Assert.That(o.Max(p => p.y), Is.LessThanOrEqualTo(GunStencil.EndShare * Stick20.ThrowFt + 0.01));
        }
    }
}
