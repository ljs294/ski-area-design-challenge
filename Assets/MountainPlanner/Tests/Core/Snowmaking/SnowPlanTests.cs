using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snow;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Simulation;
using NUnit.Framework;

namespace MountainPlanner.Tests.Snowmaking
{
    /// <summary>
    /// Task 4.16 commit 3 (SM-01 v2, SM-02 v5, SG-07 v2, SM-07): Auto guns run by the weather and their trail's target. A gun
    /// belongs to the trail its patch lands on; it starts 1 °F under its model's start and runs until above it or until the
    /// trail's target is met (restarting under 65 %); a gun on no trail has no target; the trail's Make snow is no gate on the
    /// worker (the design sets the trail's guns instead); every gun asks at its trail's priority; and a night of guns opens a
    /// bare trail its twin without guns can't (SM-07).
    /// </summary>
    public sealed class SnowPlanTests
    {
        static readonly Pacing P = TrailSnowWorldTests.Steep;
        const long Hour = SimWorld.HourMs;
        const ulong DamId = WaterSourceTests.DamId;

        static void Say(string line) { TestContext.Progress.WriteLine(line); TestContext.Out.WriteLine(line); }

        // ---------------- the latch, by hand ----------------

        [TestCase(GunModel.Stick20)]
        [TestCase(GunModel.Ground)]
        [TestCase(GunModel.SuperLynx)]
        public void SM02_AGunStartsUnderItsModelsStartAndRunsUntilAboveIt(GunModel model)
        {
            var d = Pacing.Default;
            int start = GunCatalog.Spec(model).StartTenthsF;   // 280 for a stick, 300 for the fan gun
            Assert.That(d.AutoStartUnderTenthsF, Is.EqualTo(10));
            const byte idle = 0, running = 1;
            Assert.That(SimWorld.NextLatch(idle, start, start, 0, d), Is.EqualTo(idle), "at its start: not yet");
            Assert.That(SimWorld.NextLatch(idle, start - 9, start, 0, d), Is.EqualTo(idle), "0.9 °F under: not yet");
            Assert.That(SimWorld.NextLatch(idle, start - 10, start, 0, d), Is.EqualTo(running), "1 °F under: starts");
            Assert.That(SimWorld.NextLatch(running, start, start, 0, d), Is.EqualTo(running), "holds at its start");
            Assert.That(SimWorld.NextLatch(running, start - 1, start, 0, d), Is.EqualTo(running));
            Assert.That(SimWorld.NextLatch(running, start + 1, start, 0, d), Is.EqualTo(idle), "stops above it");
        }

        [Test]
        public void SM02_TheTargetStopsTheGunsAndTheyRestartUnder65Percent()
        {
            var d = Pacing.Default;
            const int start = 280, cold = 150;
            const byte idle = 0, running = 1, met = 2;
            Assert.That(d.TargetSharePermille, Is.EqualTo(750));
            Assert.That(d.TargetRestartPermille, Is.EqualTo(650));
            Assert.That(SimWorld.NextLatch(running, cold, start, 749, d), Is.EqualTo(running));
            Assert.That(SimWorld.NextLatch(running, cold, start, 750, d), Is.EqualTo(met), "75 % at the target: met");
            Assert.That(SimWorld.NextLatch(idle, cold, start, 800, d), Is.EqualTo(met), "a cold gun on a trail already met stays off");
            Assert.That(SimWorld.NextLatch(met, cold, start, 700, d), Is.EqualTo(met), "no flicker between 65 and 75 %");
            Assert.That(SimWorld.NextLatch(met, cold, start, 650, d), Is.EqualTo(met));
            Assert.That(SimWorld.NextLatch(met, cold, start, 649, d), Is.EqualTo(running), "under 65 %: cold enough, it starts again");
            Assert.That(SimWorld.NextLatch(met, start, start, 649, d), Is.EqualTo(idle), "under 65 % but too warm: idle");
        }

        // ---------------- on the worker ----------------

        /// <summary>The runs' ids: West at x −150 m, East at +150 m.</summary>
        const ulong West = 11, East = 12;

        /// <summary>
        /// The small mountain at a January midnight on bare ground: two groomed runs 30 m wide (West at x −150 m, East at
        /// +150 m, 2,500 ft long), the reservoir as the source, two dev groomers.
        /// </summary>
        static SimWorld Bare(out TrailSnowLayout layout) => Bare(out layout, 0);

        /// <summary>The same mountain under <paramref name="mm"/> of snow everywhere (0: bare).</summary>
        static SimWorld Bare(out TrailSnowLayout layout, ushort mm)
        {
            var w = TrailSnowWorldTests.World(0, null);
            var t = WaterSourceTests.Table();
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetWaterBodies, 0, t));
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetWaterSources, 0, WaterSourceTests.Sources(t)));
            SnowFieldTests.RunTo(w, 1, 15, P.IdleTickFactor);
            const int W = TrailSnowWorldTests.W, D = TrailSnowWorldTests.D;
            var pack = new ushort[W * D];
            if (mm > 0) for (int i = 0; i < pack.Length; i++) pack[i] = mm;
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetSnowpack, 0, new SimSnowpack(W, D, 0, 0, W, D, pack)));
            layout = TrailSnowWorldTests.Layout(TrailSnowWorldTests.Run(West, -150_000, neverGroom: false),
                                                TrailSnowWorldTests.Run(East, 150_000, neverGroom: false));
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, layout));
            TrailSnowWorldTests.Groomers(w, layout);
            return w;
        }

        /// <summary>The layout index of a run.</summary>
        static int TrailIndex(TrailSnowLayout layout, ulong id) => Array.IndexOf(layout.TrailId, id);

        /// <summary>A saved world reopened as the game does: the inputs, the sources, the layout, the network and the plan.</summary>
        static SimWorld Reopen(byte[] bytes, TrailSnowLayout layout, SimSnowNetwork net, KeyValuePair<ulong, TrailSnowmaking>[] plan)
        {
            var b = SimSidecar.Read(bytes, P, SeasonRunner.GoldenDesign(1, false), SnowFieldTests.Site, out _, SimWeatherTests.Golden());
            SnowFieldTests.SendInputs(b, TrailSnowWorldTests.Small);
            var t = WaterSourceTests.Table();
            b.ApplyNow(SimCommand.Of(SimCommandKind.SetWaterBodies, 0, t));
            b.ApplyNow(SimCommand.Of(SimCommandKind.SetWaterSources, 0, WaterSourceTests.Sources(t)));
            b.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, layout));
            TrailSnowWorldTests.Groomers(b, layout);
            GunSnowTests.Send(b, net);
            Plan(b, plan);
            return b;
        }

        /// <summary>The run at x +150 m spans 443 to 541 ft; a 20 ft stick at 420 ft aimed east lands 440 to 512 ft, on it.</summary>
        const double EastGunFt = 420, WestGunFt = -560;

        /// <summary>A pump house on the reservoir at (0, −1,150 ft), a 10 in line up each column of guns, a hydrant and a gun at each.</summary>
        static SimSnowNetwork Net(out ulong[] ids, params (double x, double y, int aim, GunOverride over)[] guns)
        {
            var n = new SnowNet { GroundFt = (x, y) => 6499 }.Water(DamId, 6510);
            var house = n.House(0, -1150, DamId, PumpSpec.House);
            var lines = new Dictionary<double, SnowPipe>();
            var list = new List<ulong>();
            foreach (var g in guns)
            {
                if (!lines.TryGetValue(g.x, out var pipe))
                    lines[g.x] = pipe = n.Pipe(house, n.Node(SnowNodeKind.Junction, g.x, 1100), 10, (g.x, -1150));
                list.Add(n.Gun(n.Tap(SnowNodeKind.Hydrant, pipe, g.x, g.y), g.over, GunModel.Stick20, g.aim).Id.Value);
            }
            ids = list.ToArray();
            return new SimSnowNetwork(n.Compile(Domain.Design.SnowRules.BuryMm));
        }

        static void Plan(SimWorld w, params KeyValuePair<ulong, TrailSnowmaking>[] runs) =>
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnowmaking, 0, SimSnowPlan.From(runs)));

        static KeyValuePair<ulong, TrailSnowmaking> Run(ulong id, TrailSnowmaking s) => new KeyValuePair<ulong, TrailSnowmaking>(id, s);

        static void Hours(SimWorld w, int hours)
        {
            long until = w.FaceMs + hours * Hour;
            while (w.FaceMs < until) w.Step(P.IdleTickFactor);
        }

        [Test]
        public void SM01_AGunBelongsToTheTrailItsPatchLandsOn()
        {
            var w = Bare(out var layout);
            var net = Net(out var ids, (EastGunFt, 0, 9_000, GunOverride.Auto),      // onto the east run
                                       (EastGunFt, 200, 27_000, GunOverride.Auto),   // aimed west, between the runs: none
                                       (WestGunFt, 0, 9_000, GunOverride.Auto));     // onto the west run
            GunSnowTests.Send(w, net);
            Hours(w, 1);
            Assert.That(w.GunTrailOf(ids[0]), Is.EqualTo(TrailIndex(layout, East)));
            Assert.That(w.GunTrailOf(ids[1]), Is.EqualTo(-1), "its snow lands on no trail");
            Assert.That(w.GunTrailOf(ids[2]), Is.EqualTo(TrailIndex(layout, West)));
            var f = w.GunFigures;
            Assert.That(f.Trail[f.IndexOf(ids[0])], Is.EqualTo(East), "the card names the trail");
            Assert.That(f.Trail[f.IndexOf(ids[1])], Is.EqualTo(0UL));
            Assert.That(f.RunHours[f.IndexOf(ids[1])], Is.GreaterThan(0), "SM-02 v5: an Auto gun on no trail runs by the weather alone");
            var map = w.GunTrails;
            Assert.That(map.TrailOf(ids[0]), Is.EqualTo(East), "the screen's map");
            Assert.That(map.TrailOf(ids[1]), Is.EqualTo(0UL));
            Assert.That(map.TrailOf(ids[2]), Is.EqualTo(West));
        }

        [Test]
        public void SM02_TheGunTrailMapIsPublishedWithEverySolveNotOnlyTheHour()
        {
            var w = Bare(out _);
            var net = Net(out var ids, (EastGunFt, 0, 9_000, GunOverride.Off));
            GunSnowTests.Send(w, net);
            long hour = w.FaceMs / Hour;
            for (int k = 0; k < 60 && w.GunTrails.GunIds.Length == 0; k++) w.Step(1);   // the screen's solve, within the hour
            Assert.That(w.FaceMs / Hour, Is.EqualTo(hour), "still the same hour");
            Assert.That(w.GunTrails.TrailOf(ids[0]), Is.EqualTo(East), "a gun placed a moment ago is counted at once");
        }

        [Test]
        public void SM02_MakeSnowIsNoGateOnTheWorkerAGunSetByHandRuns()
        {
            // SM-02 v5: the trail's switch sets its guns in the design (SetTrailSnowmaking); a gun the player set back to Auto
            // (or On) by hand on a trail with Make snow off runs, and an Off gun never does.
            var w = Bare(out _);
            var net = Net(out var ids, (EastGunFt, -100, 9_000, GunOverride.Auto), (EastGunFt, 0, 9_000, GunOverride.Off),
                                       (EastGunFt, 100, 9_000, GunOverride.On));
            GunSnowTests.Send(w, net);
            Plan(w, Run(West, TrailSnowmaking.Default), Run(East, TrailSnowmaking.Default.WithMake(false)));
            Hours(w, 6);
            var f = w.GunFigures;
            Assert.That(f.RunHours[f.IndexOf(ids[0])], Is.GreaterThan(0), "Auto by hand on an off trail: by the weather");
            Assert.That(f.RunHours[f.IndexOf(ids[1])], Is.Zero, "Off");
            Assert.That(f.RunHours[f.IndexOf(ids[2])], Is.GreaterThan(0), "On");
            var live = w.TrailSnowmaking;
            int i = live.IndexOf(East);
            Assert.That(i, Is.GreaterThanOrEqualTo(0));
            Assert.That(live.Guns[i], Is.EqualTo(3));
            Assert.That(live.AutoRunning[i], Is.EqualTo(1));
        }

        /// <summary>
        /// SM-02 v6 (owner 2026-12-06): a trail with no target is never "at target", so its Auto guns run by the weather
        /// alone however deep its snow; its twin under the same 5 ft of snow with a 12 in target stops at once. The
        /// dashboard's figures (SM-08 v2): each trail's mean depth, and the share at target of every trail with guns.
        /// </summary>
        [Test]
        public void SM02v6_ATrailWithNoTargetNeverStopsForDepth()
        {
            var w = Bare(out _, 1524);   // 60 in everywhere
            var net = Net(out var ids, (EastGunFt, 0, 9_000, GunOverride.Auto), (WestGunFt, 0, 9_000, GunOverride.Auto));
            GunSnowTests.Send(w, net);
            Plan(w, Run(West, TrailSnowmaking.Default.WithTarget(12)), Run(East, TrailSnowmaking.Default.WithTarget(TrailSnowmaking.NoTarget)));
            Hours(w, 4);
            var live = w.TrailSnowmaking;
            int east = live.IndexOf(East), west = live.IndexOf(West);
            Assert.That(east, Is.GreaterThanOrEqualTo(0));
            Assert.That(west, Is.GreaterThanOrEqualTo(0));
            Say($"east (no target): {live.AutoRunning[east]} running, {live.AtTargetPermille[east] / 10} % at target, mean {live.MeanDepthTenthsIn[east] / 10.0:0.0} in; " +
                $"west (12 in): {live.AutoRunning[west]} running, {live.AtTargetPermille[west] / 10} % at target, mean {live.MeanDepthTenthsIn[west] / 10.0:0.0} in");
            Assert.That(live.TargetIn[east], Is.EqualTo(TrailSnowmaking.NoTarget));
            Assert.That(live.AtTargetPermille[east], Is.Zero, "no target: never at it");
            Assert.That(live.AutoRunning[east], Is.EqualTo(1), "it keeps making snow");
            Assert.That(live.AtTargetPermille[west], Is.GreaterThanOrEqualTo(Pacing.Default.TargetSharePermille), "5 ft is well over 12 in");
            Assert.That(live.AutoRunning[west], Is.Zero, "its target is met");
            var f = w.GunFigures;
            Assert.That(f.RunHours[f.IndexOf(ids[0])], Is.GreaterThan(0), "the east gun ran");
            Assert.That(f.RunHours[f.IndexOf(ids[1])], Is.Zero, "the west gun never started");
            Assert.That(f.AutoWhy[f.IndexOf(ids[1])], Is.EqualTo((byte)SimWorld.AutoWhy.TargetMet));
            Assert.That(f.AutoWhy[f.IndexOf(ids[0])], Is.EqualTo((byte)SimWorld.AutoWhy.None));
            Assert.That(live.MeanDepthTenthsIn[east], Is.GreaterThan(480), "the mean depth over its painted cells, 0.1 in");
            Assert.That(live.MeanDepthTenthsIn[west], Is.InRange(480, 620));
            // A trail whose only gun is Off is still measured for the dashboard (Measured stays the latch's: an Auto gun).
            var w2 = Bare(out _, 1524);
            GunSnowTests.Send(w2, Net(out _, (EastGunFt, 0, 9_000, GunOverride.Off)));
            Hours(w2, 1);
            var off = w2.TrailSnowmaking;
            int e2 = off.IndexOf(East);
            Assert.That(off.Measured[e2], Is.False);
            Assert.That(off.AtTargetPermille[e2], Is.GreaterThanOrEqualTo(Pacing.Default.TargetSharePermille), "60 in against the default 24");
            Assert.That(off.MeanDepthTenthsIn[e2], Is.GreaterThan(480));
        }

        /// <summary>
        /// BB103 (v0.3.5, a time skip crashed in a thaw): the hour step launches the hour's snow on the crew's threads and then
        /// moves the Auto latches, which read every trail cell's depth. They read it only once the snow is done, so the
        /// figures are exactly the hour's snow (before, they read cells mid-write, and a cell melting out between DepthUm's
        /// check and its divide threw).
        /// </summary>
        [Test]
        public void BB103_TheAutoLatchesReadTheTrailSnowOnlyOnceTheHoursSnowIsDone()
        {
            var w = Bare(out var layout, 600);
            GunSnowTests.Send(w, Net(out _, (EastGunFt, 0, 9_000, GunOverride.Auto)));
            Plan(w, Run(East, TrailSnowmaking.Default.WithTarget(36)));
            int east = TrailIndex(layout, East);
            Assert.That(P.SnowLandFaceMs, Is.GreaterThan(0), "the hour's snow lands later in the hour, so its job runs beside the hour step");
            for (int h = 0; h < 12; h++)
            {
                long hour = w.HourIndex;
                while (w.HourIndex == hour) w.Step(1);
                Assert.That(w.SnowJobRunning, Is.False, $"hour {w.HourIndex}: the latches waited for the hour's snow");
                var fine = w.FineSnow;
                var L = fine.Layout;
                long sum = 0;
                int n = 0;
                for (int f = 0; f < L.FineCells; f++) if (L.Owner[f] == east) { sum += fine.DepthUm(f); n++; }
                var live = w.TrailSnowmaking;
                Assert.That(n, Is.GreaterThan(0));
                Assert.That(live.MeanDepthTenthsIn[live.IndexOf(East)], Is.EqualTo((int)(sum / n / 2_540)),
                            $"hour {w.HourIndex}: the figures are the hour's snow, read whole");
            }
        }

        [Test]
        public void SG07_EveryGunAsksAtItsTrailsPriority()
        {
            var w = Bare(out _);
            var net = Net(out var ids, (EastGunFt, 0, 9_000, GunOverride.Auto), (EastGunFt, 200, 27_000, GunOverride.On),
                                       (WestGunFt, 0, 9_000, GunOverride.On));
            GunSnowTests.Send(w, net);
            Plan(w, Run(West, TrailSnowmaking.Default.WithPriority(1)), Run(East, TrailSnowmaking.Default.WithPriority(5)));
            Hours(w, 1);
            var asks = w.SnowAsksNow;
            Assert.That(asks[0].Priority, Is.EqualTo(5), "the east run's gun");
            Assert.That(asks[1].Priority, Is.EqualTo(3), "a gun on no trail asks at 3");
            Assert.That(asks[2].Priority, Is.EqualTo(1), "the west run's gun, forced On, still at its trail's priority");
        }

        /// <summary>
        /// SM-07: a bare 2,500 ft run with 25 Auto 20 ft sticks every 100 ft along its edge, end to end, is Covered the
        /// next day after a January midnight, once the owner puts it in Push from 6 AM (SN-22 v5, task 4.37: only the owner
        /// starts a push; until then the guns' piles lie where they fell and the run reads Bare); its twin without guns
        /// never opens. The water still balances (SM-06).
        /// A push lays the snow that was there when it was chosen (SN-23 v9), so with the guns still running the owner
        /// chooses Push again when the first is done: here the first lays a thin line by early afternoon, the thaw takes
        /// its edge, and the second, of the day's new snow, opens the run.
        /// (On the golden weather the next afternoon's thaw takes the thin ribbon at the run's top end and it reads Bare for a
        /// few hours until the guns start again: printed, not asserted; thaw is SN-14's.)
        /// </summary>
        [Test]
        public void SM07_ANightOfGunsOpensATrailItsTwinWithoutGunsCant()
        {
            var w = Bare(out var layout);
            var guns = new (double, double, int, GunOverride)[25];
            for (int i = 0; i < guns.Length; i++) guns[i] = (EastGunFt, -1200 + 100 * i, 9_000, GunOverride.Auto);
            GunSnowTests.Send(w, Net(out var ids, guns));
            int withGuns = TrailIndex(layout, East), twin = TrailIndex(layout, West);
            long opened = -1, start = w.FaceMs;
            int bareAfter = 0;
            bool pushed = false;
            int pushes = 0;
            long end = w.FaceMs + 2 * SimWorld.DayMs;
            while (w.FaceMs < end)
            {
                Hours(w, 1);
                var label = w.TrailLabelOf(withGuns);
                var live = w.TrailSnowmaking;
                int i = live?.IndexOf(East) ?? -1;
                Say($"face hour {w.FaceMs / Hour}: with guns {label} ({w.TrailCoverPermilleOf(withGuns) / 10} % covered), " +
                    $"{(i >= 0 ? live.AutoRunning[i] : 0)} running, {(i >= 0 ? live.AtTargetPermille[i] / 10 : 0)} % at target; " +
                    $"twin {w.TrailLabelOf(twin)}");
                if (!pushed) Assert.That(label, Is.Not.EqualTo(TrailSnowLabel.Covered), "piles alone are no surface: nobody pushes them unasked");
                // SN-23 v9 (owner 2026-12-07: a push is set from the start; snow made after it lies on top): from 6 AM the
                // owner chooses Push whenever the game takes it (it is refused while the last one is in hand, while the
                // guns have made too little for a line, and when there is nothing to move), so each push lays what the
                // guns had made by then.
                if (w.FaceMs - start >= 6 * Hour && label != TrailSnowLabel.Covered)
                {
                    long before = w.Events.Count;
                    w.ApplyNow(SimCommand.Of(SimCommandKind.SetGrooming, 1, new SimGroomOrder(East, GroomOrder.Push)));
                    bool taken = true;
                    for (long q = before; q < w.Events.Count; q++) if (w.Events.TryGet(q, out var e) && e.Type == SimEventType.CommandRejected) taken = false;
                    if (taken) { pushes++; Say($"face hour {w.FaceMs / Hour}: Push chosen ({pushes})"); }
                    pushed |= taken;
                }
                if (label == TrailSnowLabel.Covered && opened < 0) opened = w.FaceMs;
                if (opened >= 0 && label == TrailSnowLabel.Bare) bareAfter++;
                Assert.That(w.TrailLabelOf(twin), Is.Not.EqualTo(TrailSnowLabel.Covered), "the twin without guns stays shut");
            }
            Assert.That(opened, Is.GreaterThanOrEqualTo(0), "the trail with guns opened");
            Assert.That(opened - start, Is.LessThanOrEqualTo(SimWorld.DayMs), "by the next day");
            Say($"hours Bare after it opened: {bareAfter}");
            Assert.That(w.GunWater.Balance, Is.Zero, "SM-06");
            var f = w.GunFigures;
            int ran = 0;
            foreach (var id in ids) if (f.RunHours[f.IndexOf(id)] > 0) ran++;
            Assert.That(ran, Is.EqualTo(ids.Length), "every Auto gun ran");
        }

        /// <summary>
        /// SM-02 v7 (task 4.37, review round 1, D7): Auto guns on a bare run nobody pushes stop when the snow for the target
        /// is made, standing in piles, and say why (a push is wanted, not more snow). Before, they stopped only with 75 %
        /// of the trail's cells at target depth, which piles under the guns never reach, so they ran every cold hour.
        /// </summary>
        [Test]
        public void SM02v7_AutoGunsStopWhenTheSnowForTheTargetStandsInPiles()
        {
            var w = Bare(out var layout);
            var guns = new (double, double, int, GunOverride)[25];
            for (int i = 0; i < guns.Length; i++) guns[i] = (EastGunFt, -1200 + 100 * i, 9_000, GunOverride.Auto);
            GunSnowTests.Send(w, Net(out var ids, guns));
            Plan(w, Run(West, TrailSnowmaking.Default), Run(East, TrailSnowmaking.Default.WithTarget(12)));
            int east = TrailIndex(layout, East);
            var fine = w.FineSnow;
            long want = 12L * 25_400 * w.Pacing.GroomedDensity / 1000;
            int cells = 0;
            for (int f = 0; f < fine.Cells; f++) if (layout.Owner[f] == east) cells++;
            int stoppedAt = -1, share = 0;
            long water = 0;
            for (int hour = 1; hour <= 120 && stoppedAt < 0; hour++)
            {
                Hours(w, 1);
                var live = w.TrailSnowmaking;
                int i = live.IndexOf(East);
                var fig = w.GunFigures;
                int made = 0;
                foreach (var id in ids) if (fig.AutoWhy[fig.IndexOf(id)] == (byte)SimWorld.AutoWhy.TargetMade) made++;
                if (made == ids.Length && live.AutoRunning[i] == 0) { stoppedAt = hour; share = live.AtTargetPermille[i]; }
            }
            for (int f = 0; f < fine.Cells; f++) if (layout.Owner[f] == east) water += fine.Swe[f];
            Say($"[auto] 25 Auto guns, a 12 in target, nobody pushing: every gun stopped at hour {stoppedAt} with {share / 10} % of the cells at target; " +
                $"the run holds {water * 100 / (want * cells)} % of the water its whole width needs at 12 in");
            Assert.That(stoppedAt, Is.GreaterThan(0), "the guns stopped by themselves");
            Assert.That(share, Is.LessThan(Pacing.Default.TargetRestartPermille), "though the piles are not 75 % of the cells");
            Assert.That(water, Is.LessThan(want * cells * 3 / 2), "with about the snow the target needs, not several times it");
            Assert.That(water, Is.GreaterThan(want * cells / 2));
        }

        /// <summary>A save mid-night keeps each gun's latch: the reopened world plays on to the same bytes.</summary>
        [Test]
        public void SI_ASaveMidNightKeepsTheAutoLatches()
        {
            var a = Bare(out var layout);
            var guns = new (double, double, int, GunOverride)[4];
            for (int i = 0; i < guns.Length; i++) guns[i] = (EastGunFt, -150 + 100 * i, 9_000, GunOverride.Auto);
            var net = Net(out var ids, guns);
            GunSnowTests.Send(a, net);
            var plan = new[] { Run(West, TrailSnowmaking.Default), Run(East, TrailSnowmaking.Default.WithTarget(48)) };
            Plan(a, plan);
            Hours(a, 3);
            long half = a.FaceMs + Hour / 2;
            while (a.FaceMs < half) a.Step(1);
            Say($"latches at the save: {string.Join(", ", Array.ConvertAll(ids, id => a.GunAutoOf(id)))}");
            var b = Reopen(a.SaveState(), layout, net, plan);
            foreach (var id in ids) Assert.That(b.GunAutoOf(id), Is.EqualTo(a.GunAutoOf(id)), "the latch comes back");
            Assert.That(b.Hash(), Is.EqualTo(a.Hash()), "the same state");
            long end = a.FaceMs + 4 * Hour;
            while (a.FaceMs < end) a.Step(P.IdleTickFactor);
            while (b.FaceMs < end) b.Step(P.IdleTickFactor);
            Assert.That(b.Hash(), Is.EqualTo(a.Hash()), "and the same night after");
            Assert.That(b.SaveState(), Is.EqualTo(a.SaveState()), "the same bytes");
        }
    }
}
