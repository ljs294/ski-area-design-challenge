using System;
using System.Linq;
using System.Text;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Simulation;

using NUnit.Framework;

namespace MountainPlanner.Tests.Snowmaking
{
    /// <summary>
    /// Task 4.16 (SG-01 v2…SG-05 v2, WS-05, SM-06): every gun its own numbers (owner 2026-12-01), the yield rule worked by
    /// hand, and guns on the worker drawing a source's water and landing it as machine made snow, the water balanced to the mL.
    /// <see cref="YieldReport"/> is demo 138's printed table.
    /// </summary>
    public sealed class GunSnowTests
    {
        static readonly Pacing P = Pacing.Default;
        const long Hour = SimWorld.HourMs;
        static int Seconds => (int)Domain.Weather.WeatherMath.DivRound(P.SeasonCalendarDays * 3600L, P.SeasonDays);

        static void Say(string line) { TestContext.Progress.WriteLine(line); TestContext.Out.WriteLine(line); }

        // ---------------- the catalog ----------------

        [Test]
        public void EveryModelHasItsOwnSteps()
        {
            var s10 = GunCatalog.Spec(GunModel.Stick10);
            var s20 = GunCatalog.Spec(GunModel.Stick20);
            var s30 = GunCatalog.Spec(GunModel.Stick30);
            var ground = GunCatalog.Spec(GunModel.Ground);
            var fan = GunCatalog.Spec(GunModel.SuperLynx);
            var fanTower = GunCatalog.Spec(GunModel.SuperLynxTower);
            Assert.That(new[] { s10.StepCount, s20.StepCount, s30.StepCount, ground.StepCount, fan.StepCount, fanTower.StepCount },
                Is.EqualTo(new[] { 6, 6, 6, 4, 5, 5 }));
            Assert.That(fanTower.Steps.Select(x => x.WaterGpm), Is.EqualTo(fan.Steps.Select(x => x.WaterGpm)), "the same gun on a tower");
            Assert.That((fan.AssetId, fanTower.AssetId), Is.EqualTo(("cse_super_lynx_carriage", "cse_super_lynx_tower")), "4.33's mounts");
            Assert.That(s20.Steps.Select(x => x.WaterGpm), Is.EqualTo(new[] { 12, 22, 34, 46, 58, 70 }));
            Assert.That(s30.Top.WaterGpm, Is.EqualTo(85), "the tall tower takes the high-flow nozzles");
            Assert.That(s10.Steps.All(x => x.AirCfm == 8), Is.True, "a low-air stick: 8 cfm at every step");
            Assert.That(fan.HillAir, Is.False);
            Assert.That(fan.Steps.All(x => x.AirCfm == 0), Is.True, "the fan gun carries its own compressor");
            Assert.That(fan.StartTenthsF, Is.EqualTo(300), "a fan gun starts warmer, at 30 °F");
            Assert.That(s20.StartTenthsF, Is.EqualTo(280));
            Assert.That(fan.MinPsi, Is.EqualTo(100));
            Assert.That(fan.Placeable && fanTower.Placeable, Is.True, "placeable since 4.33's models merged (#218, #222)");
            Assert.That(GunCatalog.TooWarmTenthsF, Is.EqualTo(300));
            Assert.That(GunCatalog.Models.Where(m => m.Placeable).Select(m => m.Model),
                Is.EqualTo(new[] { GunModel.Stick10, GunModel.Stick20, GunModel.Stick30, GunModel.Ground, GunModel.SuperLynx, GunModel.SuperLynxTower }));
        }

        [Test]
        public void TheStepFollowsTheWetBulb()
        {
            var s20 = GunCatalog.Spec(GunModel.Stick20);
            var fan = GunCatalog.Spec(GunModel.SuperLynx);
            Assert.That(s20.StepAt(285).IsNone, Is.True, "28.5 °F: too warm for a stick");
            Assert.That(fan.StepAt(285).Number, Is.EqualTo(1), "but not for the fan gun");
            Assert.That(s20.StepAt(280).Number, Is.EqualTo(1));
            Assert.That(s20.StepAt(180).Number, Is.EqualTo(4));
            Assert.That(s20.StepAt(-100).Number, Is.EqualTo(6));
            Assert.That(s20.StepText(4), Is.EqualTo("step 4 of 6"));
        }

        // ---------------- the yield rule (SG-05 v2) ----------------

        /// <summary>The plan's worked example, by hand: a 20 ft stick at step 4 for one face hour.</summary>
        [Test]
        public void TheYieldRuleWorkedByHand()
        {
            var s20 = GunCatalog.Spec(GunModel.Stick20);
            Assert.That(Seconds, Is.EqualTo(10_371), "a face hour is 121 ÷ 42 real hours of water");
            long drawn = GunYield.DrawnMilliGallons(46, Seconds);
            Assert.That(drawn / 1000.0, Is.EqualTo(46 * 10_371 / 60.0).Within(0.001), "7,951 gal");
            long landed = GunYield.LandedMilliGallons(s20, drawn);
            Assert.That(landed, Is.EqualTo(drawn * 800 / 1000), "20 % lost to drift and evaporation");
            double ft3 = GunYield.SnowFt3PerFaceHour(s20, s20.Steps[3], Seconds, P.GunSnowDensityKg);
            // 6,361 gal × 3.785 L = 24.08 m³ of water, ÷ 0.4 = 60.2 m³ of snow.
            Assert.That(ft3, Is.EqualTo(2_126).Within(2));
        }

        /// <summary>The industry's check: 160,000–180,000 gallons for an acre-foot of snow; lances in it, the fan gun better.</summary>
        [Test]
        public void GallonsForAnAcreFootLandWhereTheFieldStudiesDo()
        {
            int rho = P.GunSnowDensityKg;
            Assert.That(GunYield.GallonsPerAcreFoot(GunCatalog.Spec(GunModel.Stick10), rho), Is.EqualTo(172_000).Within(3_000));
            Assert.That(GunYield.GallonsPerAcreFoot(GunCatalog.Spec(GunModel.Stick20), rho), Is.EqualTo(161_000).Within(3_000));
            Assert.That(GunYield.GallonsPerAcreFoot(GunCatalog.Spec(GunModel.Stick30), rho), Is.EqualTo(152_000).Within(3_000));
            Assert.That(GunYield.GallonsPerAcreFoot(GunCatalog.Spec(GunModel.SuperLynx), rho), Is.EqualTo(143_000).Within(3_000));
        }

        [Test]
        public void MillilitresCarryTheirFraction()
        {
            long r = 0, sum = 0;
            for (int i = 0; i < 1000; i++) sum += GunYield.Millilitres(1, ref r);   // 3.785 mL a thousandth of a gallon
            Assert.That(sum, Is.EqualTo(3_785), "1,000 thousandths of a gallon are 3,785.41 mL, the fraction carried");
            Assert.That(r, Is.EqualTo(411_784_000));
        }

        /// <summary>
        /// Demo 138's yield report: every model, every step, one face hour: water drawn and landed, snow made, and the snow
        /// on a 100 × 100 ft gun spacing after a 16-hour face night (before a groomer spreads the whale).
        /// </summary>
        [Test]
        public void YieldReport()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Gun yield (SG-05 v2): one face hour = {Seconds:N0} s of water (121 ÷ 42 real hours); snow at {P.GunSnowDensityKg} kg/m³.");
            foreach (var spec in GunCatalog.Models)
            {
                sb.AppendLine();
                sb.AppendLine($"{spec.Name}{(spec.Placeable ? "" : " (data only)")}: throws {spec.ThrowFt} ft, needs {spec.MinPsi} psi, " +
                              $"loses {spec.LossPermille / 10} %, {(spec.HillAir ? $"{spec.Steps[0].AirCfm} cfm of hill air" : $"its own air ({spec.PowerW / 1000} kW)")}; " +
                              $"{GunYield.GallonsPerAcreFoot(spec, P.GunSnowDensityKg):N0} gal for an acre-ft of snow");
                sb.AppendLine("  step  wet bulb   gpm   drawn gal/h  landed gal/h  snow ft³/h  16 h night over 100×100 ft");
                foreach (var st in spec.Steps)
                {
                    long drawn = GunYield.DrawnMilliGallons(st.WaterGpm, Seconds);
                    long landed = GunYield.LandedMilliGallons(spec, drawn);
                    double ft3 = GunYield.SnowFt3PerFaceHour(spec, st, Seconds, P.GunSnowDensityKg);
                    sb.AppendLine($"  {st.Number,4}  {st.WetBulbTenthsF / 10.0,5:0.0} °F  {st.WaterGpm,4}  {drawn / 1000,11:N0}  {landed / 1000,12:N0}  {ft3,10:N0}  {ft3 * 16 / 10_000 * 12,8:0.0} in");
                }
            }
            Say(sb.ToString());
            Assert.That(sb.ToString(), Does.Contain("SLE stick 20 ft"));
        }

        // ---------------- on the worker ----------------

        const ulong DamId = WaterSourceTests.DamId;

        /// <summary>A pump house on the reservoir, a line east, a hydrant with a gun every 200 ft (one per model).</summary>
        internal static SimSnowNetwork Line(params GunModel[] models)
        {
            var n = new SnowNet { GroundFt = (x, y) => 6499 }.Water(DamId, 6510);
            var house = n.House(0, 0, DamId, PumpSpec.House);
            var end = n.Node(SnowNodeKind.Junction, 200 * (models.Length + 1), 0);
            var line = n.Pipe(house, end, 8);
            for (int i = 0; i < models.Length; i++) n.Gun(n.Tap(SnowNodeKind.Hydrant, line, 200 * (i + 1), 0), GunOverride.On, models[i], 0);
            return new SimSnowNetwork(n.Compile(Domain.Design.SnowRules.BuryMm));
        }

        internal static void Send(SimWorld w, SimSnowNetwork net) => w.ApplyNow(SimCommand.Of(SimCommandKind.SetSnowNetwork, 0, net));

        /// <summary>WS-05: a gun's water leaves the reservoir as the draw, gallon for gallon, and the guns' ledger balances.</summary>
        [Test]
        public void WS05_TheGunsDrawTheirSourceAndTheWaterBalances()
        {
            var w = WaterSourceTests.World(weather: SimWeatherTests.Golden());
            int dam = w.Sources.IndexOf(DamId);
            Send(w, Line(GunModel.Stick20, GunModel.Stick30));
            long before = w.SourceLedgerOf(dam).Draw;
            SeasonRunner.Run(w, null, w.FaceMs + 6 * Hour, null);
            var f = w.GunFigures;
            Assert.That(f, Is.Not.Null);
            long drawnMilli = w.SourceLedgerOf(dam).Draw - before;
            Assert.That(drawnMilli, Is.GreaterThan(0), "the guns drew the reservoir");
            Assert.That(f.SeasonGallons.Sum(), Is.EqualTo(drawnMilli / 1000).Within(2), "the figures are the source's draw");
            var l = w.GunWater;
            Assert.That(l.Drawn, Is.GreaterThan(0));
            Assert.That(l.Balance, Is.Zero, "SM-06: every mL drawn is accounted for");
            Assert.That(f.RunHours.All(h => h > 0), Is.True);
        }

        /// <summary>
        /// SG-05 v2 end to end on a January night: guns of every placeable model run on the mountain, their water lands as
        /// machine made snow around them, and the field's ledger misses only the resort's term, which holds the guns' water.
        /// </summary>
        [Test]
        public void ANightOfGunsLandsMachineMadeSnow()
        {
            var w = SnowFieldTests.World(P);
            var t = WaterSourceTests.Table();
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetWaterBodies, 0, t));
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetWaterSources, 0, WaterSourceTests.Sources(t)));
            SnowFieldTests.RunTo(w, 1, 15, P.IdleTickFactor);
            Send(w, Line(GunModel.Stick10, GunModel.Stick20, GunModel.Stick30, GunModel.Ground));
            long removedBefore = w.TrailRemovedTotal;
            long until = w.FaceMs + 8 * Hour;
            while (w.FaceMs < until) w.Step(P.IdleTickFactor);
            var l = w.GunWater;
            Say($"guns' water: drawn {l.Drawn / 1e6:N1} m³, lost {l.Lost / 1e6:N1}, landed {l.Landed / 1e6:N1}, spilled {l.Spilled / 1e6:N3}, " +
                $"off the map {l.OffMap / 1e6:N3}, waiting {l.Waiting / 1e6:N1}");
            Assert.That(l.Balance, Is.Zero, "SM-06");
            Assert.That(l.Landed, Is.GreaterThan(0), "snow landed");
            long field = (removedBefore - w.TrailRemovedTotal) * 64;   // 8 m µm a cell → mL
            Assert.That(field, Is.EqualTo(l.Landed).Within(l.Landed / 1000 + 64 * 10), "the field holds what the guns landed");
            int mm = 0;
            for (int c = 0; c < w.Snow.Field.Type.Length; c++) if (w.Snow.Field.Type[c] == (byte)SnowType.MM) mm++;
            Assert.That(mm, Is.GreaterThan(4), "machine made cells around the guns");
            var f = w.GunFigures;
            Assert.That(f.TonightFt3.All(x => x > 0), Is.True, "every gun made snow tonight");
        }
            /// <summary>The snow field world with 4.14's sources, at a January midnight, the guns sent.</summary>
        internal static SimWorld Night(Pacing p, params GunModel[] models)
        {
            var w = SnowFieldTests.World(p);
            var t = WaterSourceTests.Table();
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetWaterBodies, 0, t));
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetWaterSources, 0, WaterSourceTests.Sources(t)));
            SnowFieldTests.RunTo(w, 1, 15, p.IdleTickFactor);
            Send(w, Line(models));
            return w;
        }

        /// <summary>Sidecar v17's fixture: two guns three hours into a January night, the hour's snow and water in flight.</summary>
        internal static SimWorld SaveWorld()
        {
            var w = Night(P, GunModel.Stick20, GunModel.Stick30);
            long until = w.FaceMs + 3 * Hour;
            while (w.FaceMs < until) w.Step(P.IdleTickFactor);
            SnowFieldTests.IntoFlight(w);
            return w;
        }

        /// <summary>Opens a saved snow field world with its inputs and the sources, but not the network (an input sent later).</summary>
        internal static SimWorld Reopen(byte[] bytes)
        {
            var b = SimSidecar.Read(bytes, P, SeasonRunner.GoldenDesign(1, false), SnowFieldTests.Site, out _, SimWeatherTests.Golden());
            SnowFieldTests.SendInputs(b, SnowFieldTests.Shared);
            var t = WaterSourceTests.Table();
            b.ApplyNow(SimCommand.Of(SimCommandKind.SetWaterBodies, 0, t));
            b.ApplyNow(SimCommand.Of(SimCommandKind.SetWaterSources, 0, WaterSourceTests.Sources(t)));
            return b;
        }

        /// <summary>A save mid-night (water still waiting to land) opens to the same guns, the same figures and the same snow.</summary>
        [Test]
        public void SI_ASaveMidNightOpensToTheSameGuns()
        {
            var a = SaveWorld();
            Assert.That(a.GunWater.Waiting, Is.GreaterThan(0), "water in flight at the save");
            var b = Reopen(a.SaveState());
            Send(b, Line(GunModel.Stick20, GunModel.Stick30));
            Assert.That(b.Hash(), Is.EqualTo(a.Hash()), "the same state");
            Assert.That(b.GunWater.Waiting, Is.EqualTo(a.GunWater.Waiting));
            long end = a.FaceMs + 6 * Hour;
            while (a.FaceMs < end) a.Step(P.IdleTickFactor);
            while (b.FaceMs < end) b.Step(P.IdleTickFactor);
            Assert.That(b.Hash(), Is.EqualTo(a.Hash()), "and the same night after");
            Assert.That(b.GunFigures.SeasonFt3, Is.EqualTo(a.GunFigures.SeasonFt3));
            Assert.That(b.SaveState(), Is.EqualTo(a.SaveState()), "the same bytes");
        }

        const int GridW = 256, GridD = 256;
        const long GridOrigin = -GridW / 2 * 8000L;

        /// <summary>Task 4.16 round 2: a gun's apron holds every 8 m cell its patch lands in, and none means the same layout.</summary>
        [Test]
        public void AGunsApronCoversItsPatch()
        {
            var spec = GunCatalog.Spec(GunModel.Stick30);
            var gun = new SnowGun(new SnowId(1), GunModel.Stick30, new PointMm(1_234, -5_678), SnowId.None, 9_000, GunOverride.On);
            var cells = TrailSnowInputs.GunApronCells(new[] { gun }, GridW, GridD, GridOrigin, GridOrigin);
            Assert.That(cells, Is.Ordered.And.Unique);
            var st = GunStencil.Build(spec, 9_000);
            long gx = 1_000, gy = -6_000;   // the gun's 1 m cell
            for (int k = 0; k < st.Count; k++)
            {
                long x = gx + st.Dx[k] * 1000L + 500, y = gy + st.Dy[k] * 1000L + 500;
                int cell = (int)(Math.Floor((y - GridOrigin) / 8000.0) * GridW + Math.Floor((x - GridOrigin) / 8000.0));
                Assert.That(cells, Does.Contain(cell), $"stencil cell {k}");
            }
            Assert.That(TrailSnowInputs.GunApronCells(Array.Empty<SnowGun>(), GridW, GridD, GridOrigin, GridOrigin), Is.Empty);
            var none = Domain.Snow.TrailSnowLayout.Build(GridW, GridD, GridOrigin, GridOrigin, Array.Empty<Domain.Snow.TrailSnowInput>(), P.FineCellCap);
            var empty = Domain.Snow.TrailSnowLayout.Build(GridW, GridD, GridOrigin, GridOrigin, Array.Empty<Domain.Snow.TrailSnowInput>(), P.FineCellCap,
                                                          0, Array.Empty<int>());
            Assert.That(empty.Hash(), Is.EqualTo(none.Hash()), "no guns: the same layout");
            var apron = Domain.Snow.TrailSnowLayout.Build(GridW, GridD, GridOrigin, GridOrigin, Array.Empty<Domain.Snow.TrailSnowInput>(), P.FineCellCap,
                                                          0, cells);
            Assert.That(apron.Blocks, Is.EqualTo(cells.Count));
            Assert.That(apron.Owner.All(o => o < 0), Is.True, "an apron belongs to no trail");
        }

        /// <summary>
        /// SN-27 v3: a night of short-throw guns over their aprons builds whales whose sides stand no steeper than the angle of
        /// repose and no taller than the cap, and the water still balances with nothing thrown away.
        /// </summary>
        [Test]
        public void SN27_WhalesSlumpToTheirAngleOfRepose()
        {
            var w = SnowFieldTests.World(P);
            var t = WaterSourceTests.Table();
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetWaterBodies, 0, t));
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetWaterSources, 0, WaterSourceTests.Sources(t)));
            SnowFieldTests.RunTo(w, 1, 15, P.IdleTickFactor);
            var net = Line(GunModel.Stick10, GunModel.Ground, GunModel.Stick20);
            var aprons = TrailSnowInputs.GunApronCells(net.Graph.Guns, GridW, GridD, GridOrigin, GridOrigin);
            var layout = Domain.Snow.TrailSnowLayout.Build(GridW, GridD, GridOrigin, GridOrigin, Array.Empty<Domain.Snow.TrailSnowInput>(),
                                                           P.FineCellCap, 0, aprons);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, layout));
            Send(w, net);
            long until = w.FaceMs + 16 * Hour;
            while (w.FaceMs < until) w.Step(P.IdleTickFactor);
            var fine = w.FineSnow;
            Assert.That(fine, Is.Not.Null, "the aprons' fine field");
            var L = fine.Layout;
            long maxStep = (long)L.FineMetres * 1_000_000 * SimWorld.ReposeRisePermille / 1000;
            long cap = (long)P.WhaleMaxMm * 1000, deepest = 0, steepest = 0;
            int mm = 0, per = L.PerSide;
            for (int b = 0; b < L.Blocks; b++)
            {
                int cell = L.BlockCell[b], ci = cell % L.GridWidth, cj = cell / L.GridWidth;
                for (int k = 0; k < L.BlockCells; k++)
                {
                    int f = b * L.BlockCells + k;
                    if (fine.Type[f] != (byte)SnowType.MM) continue;
                    mm++;
                    long d = fine.DepthUm(f);
                    deepest = Math.Max(deepest, d);
                    int fi = k % per, fj = k / per;
                    // East and north neighbours inside the field (the walk sees every pair once).
                    foreach (var (di, dj) in new[] { (1, 0), (0, 1) })
                    {
                        int ni = fi + di, nj = fj + dj, nci = ci, ncj = cj;
                        if (ni >= per) { ni -= per; nci++; }
                        if (nj >= per) { nj -= per; ncj++; }
                        int nb = L.BlockOf(ncj * L.GridWidth + nci);
                        if (nb < 0) continue;
                        int n = nb * L.BlockCells + nj * per + ni;
                        steepest = Math.Max(steepest, Math.Abs(d - fine.DepthUm(n)));
                    }
                }
            }
            var l = w.GunWater;
            Say($"{mm} machine made fine cells at {L.FineMetres} m; deepest {deepest / 304_800.0:N1} ft, steepest step " +
                $"{steepest / 1000} mm (repose {maxStep / 1000} mm); landed {l.Landed / 1e6:N1} m³, spilled {l.Spilled / 1e6:N4} m³");
            Assert.That(mm, Is.GreaterThan(20), "whales on the aprons");
            Assert.That(deepest, Is.LessThanOrEqualTo(cap + 50_000), "no square over the cap (a plateau settles within 2 in of it)");
            Assert.That(steepest, Is.LessThanOrEqualTo(maxStep + maxStep / 10 + 10_000), "no side steeper than 35°");
            Assert.That(l.Balance, Is.Zero, "SM-06");
            Assert.That(l.Spilled, Is.LessThan(l.Landed / 1000 + 1), "nothing thrown away but dustings");
        }

        /// <summary>
        /// Finding F8 (owner 2026-12-02: "sometimes whales glitch and are really tall for no reason"): gun snow on bare
        /// ground melting off through the spring. No fine cell ever stands over the cap, and no snow is lighter than powder
        /// (the hour a square's 8 m snow melted out, settling took its density of 0 as a ratio of 0 and left every cell
        /// still holding water at 1/64 kg/m³: a mm of water stood 64 m deep).
        /// </summary>
        [Test]
        public void F8_MeltingWhalesNeverStandTallerThanTheCap()
        {
            var w = SnowFieldTests.World(P);
            var t = WaterSourceTests.Table();
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetWaterBodies, 0, t));
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetWaterSources, 0, WaterSourceTests.Sources(t)));
            SnowFieldTests.RunTo(w, 1, 15, P.IdleTickFactor);
            var net = Line(GunModel.Stick10, GunModel.Ground, GunModel.Stick20);
            var aprons = TrailSnowInputs.GunApronCells(net.Graph.Guns, GridW, GridD, GridOrigin, GridOrigin);
            var layout = Domain.Snow.TrailSnowLayout.Build(GridW, GridD, GridOrigin, GridOrigin, Array.Empty<Domain.Snow.TrailSnowInput>(),
                                                           P.FineCellCap, 0, aprons);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, layout));
            Send(w, net);
            var fine = w.FineSnow;
            long cap = (long)P.WhaleMaxMm * 1000, worstGuns = 0, worstAfter = 0;
            int lightest = int.MaxValue, light = 0, overGuns = 0, overAfter = 0, snowy = 0;
            const int GunDays = 20;
            for (int day = 0; day < 150; day++)
            {
                if (day == GunDays) Send(w, Line());   // three weeks of guns, then the piles are left to the spring
                long until = w.FaceMs + 24 * Hour;
                while (w.FaceMs < until) w.Step(P.IdleTickFactor);
                w.JoinSnow();
                snowy = 0;
                for (int f = 0; f < fine.Cells; f++)
                {
                    if (fine.Swe[f] <= 0) continue;
                    snowy++;
                    long d = fine.DepthUm(f);
                    lightest = Math.Min(lightest, fine.Density[f]);
                    if (fine.Density[f] < 20 * FineSnow.DensityOne) light++;
                    // New snow falls on a whale too, so a cell at the cap may stand a storm's depth over it.
                    if (day < GunDays) { worstGuns = Math.Max(worstGuns, d); if (d > cap + 600_000) overGuns++; }
                    else { worstAfter = Math.Max(worstAfter, d); if (d > cap + 600_000) overAfter++; }
                }
            }
            Say($"[F8] {GunDays} days of guns, then {150 - GunDays} without: tallest fine cell {worstGuns / 304_800.0:N1} ft with the guns on, " +
                $"{worstAfter / 304_800.0:N1} ft after (cap {cap / 304_800.0:N1} ft); lightest snow {lightest / (double)FineSnow.DensityOne:F1} kg/m³; " +
                $"{light} cell-days lighter than 20 kg/m³, {overGuns} + {overAfter} over the cap by 2 ft; {snowy} of {fine.Cells} fine cells still hold snow");
            Assert.That(light, Is.Zero, "no snow lighter than 20 kg/m³");
            Assert.That(overGuns + overAfter, Is.Zero, "no fine cell stands over the cap by more than a storm's new snow");
        }

        /// <summary>Over the wind limit a gun draws nothing and says why (SG-04).</summary>
        [Test]
        public void SG04_OverTheWindLimitTheGunsStop()
        {
            var calm = Night(P, GunModel.Stick20);
            var windy = Night(Pacing.Parse("GunWindLimitMph = 1"), GunModel.Stick20);
            long until = calm.FaceMs + 8 * Hour;
            bool sawWind = false;
            while (calm.FaceMs < until) calm.Step(P.IdleTickFactor);
            while (windy.FaceMs < until)
            {
                windy.Step(P.IdleTickFactor);
                var f = windy.GunFigures;
                if (f != null && f.Why[0] == (byte)SimWorld.GunWhy.Wind) { sawWind = true; Assert.That(f.GpmNow[0], Is.Zero); }
            }
            Assert.That(sawWind, Is.True, "the night had wind over 1 mph");
            Assert.That(windy.GunWater.Drawn, Is.LessThan(calm.GunWater.Drawn));
            Assert.That(windy.GunWater.Balance, Is.Zero);
        }
    }
}
