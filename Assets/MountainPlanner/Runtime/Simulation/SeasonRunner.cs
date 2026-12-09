using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Design;

namespace MountainPlanner.Simulation
{
    /// <summary>
    /// SI-08, SI-22: runs a world headless through a script of world commands, each given at the tick it's staged for, and
    /// reports the state hash at every face hour. Steps are as long as the world allows (the idle step) but never pass a
    /// scripted command's tick, so the result is the same at any <paramref name="maxStep"/> (TM-03). The Core tests, the
    /// nightly job and the player's <c>-simgolden</c> all play the same script through here.
    /// </summary>
    public static class SeasonRunner
    {
        public readonly struct Scripted
        {
            public readonly long Tick;
            public readonly SimCommand Command;
            public Scripted(long tick, SimCommand command) { Tick = tick; Command = command; }
        }

        /// <summary>Runs until <paramref name="untilFaceMs"/>; calls <paramref name="hour"/> with each face hour's index and hash.</summary>
        public static void Run(SimWorld w, IReadOnlyList<Scripted> script, long untilFaceMs, Action<long, ulong> hour, int maxStep = int.MaxValue)
        {
            if (w == null) throw new ArgumentNullException(nameof(w));
            script ??= Array.Empty<Scripted>();
            for (int i = 1; i < script.Count; i++)
                if (script[i].Tick < script[i - 1].Tick) throw new ArgumentException("The script must be in tick order.", nameof(script));
            int next = 0;
            long lastHour = w.HourIndex;
            while (w.FaceMs < untilFaceMs)
            {
                while (next < script.Count && script[next].Tick <= w.Tick) w.Stage(script[next++].Command);
                long room = next < script.Count ? script[next].Tick - w.Tick : long.MaxValue;
                int k = (int)Math.Max(1, Math.Min(Math.Min(room, maxStep), w.Pacing.IdleTickFactor));
                w.Step(k);
                if (w.HourIndex != lastHour)
                {
                    lastHour = w.HourIndex;
                    hour?.Invoke(lastHour, w.HourHash);
                }
            }
        }

        /// <summary>
        /// The golden script (SI-08): a two-lift, one-trail resort opened in pre-season, a lift added mid-season, the seed
        /// pinned and released, the mountain closed in March and the next season begun. Its hashes are pinned in the tests.
        /// </summary>
        public static SimDesign GoldenDesign(long revision, bool thirdLift)
        {
            var lifts = thirdLift
                ? new[] { new LiftInput(101, true), new LiftInput(202, true), new LiftInput(303, true) }
                : new[] { new LiftInput(101, true), new LiftInput(202, true) };
            return new SimDesign(revision, 0x9E37_79B9_7F4A_7C15UL ^ (ulong)revision, 0x5EED_0001UL, Domain.Design.DayHours.Default, lifts, 1);
        }

        /// <summary>
        /// SI-23, task 4.12: a resort guests can actually ski, for the headless day (<c>-simguests</c>) and for anything
        /// else that needs a crowd without a package. The golden design above has no network on purpose (its hashes are
        /// pinned), and without one there are no bases to arrive at, so this is its own small mountain: a base, two tops,
        /// a quad to each, and a green and a blue home from each top — enough for GU-05's gate and GU-07's choice to
        /// matter, with a green way down from everywhere so no band is ever stranded.
        /// </summary>
        public static SimDesign GuestsDesign(long revision = 1)
        {
            const int Base = 0, LowTop = 1, HighTop = 2;
            var trails = new ulong[] { 11, 12, 13, 14 };
            var edges = new List<(int from, int to, int trail)>
            {
                (LowTop, Base, 0),    // 11: a green
                (LowTop, Base, 1),    // 12: a blue
                (HighTop, Base, 2),   // 13: a green, the long way round
                (HighTop, Base, 3),   // 14: a black
            };
            var facts = new List<TrailEdgeFacts>
            {
                Facts(0, 120, 1200), Facts(1, 80, 900), Facts(0, 100, 1800), Facts(2, 60, 1000),
            };
            var lengths = new List<int> { 1_200_000, 900_000, 1_800_000, 1_000_000 };
            var net = SimNetwork.Of(3, edges, trails, facts, lengths);
            var lifts = new[]
            {
                new LiftInput(101, true, LiftSchedule.Daily, null, LiftKind.FixedGripChair, 4, 6000, 300_000, LowTop, Base),
                new LiftInput(202, true, LiftSchedule.Daily, null, LiftKind.FixedGripChair, 4, 6000, 420_000, HighTop, Base),
            };
            return new SimDesign(revision, 0x51BE_5700_0000_0001UL ^ (ulong)revision, 0x5EED_0042UL,
                                 Domain.Design.DayHours.Default, lifts, trails.Length, net);
        }

        /// <summary>
        /// Task 4.24 PR B (RD-1..RD-5): <see cref="GuestsDesign"/>'s two chairs, plus lift 303 from the base to a third top
        /// whose only way home is a black (16). With <paramref name="gondola"/> it is a gondola, which beginners may ride up
        /// to look and ride back down (RD-4) and anyone may ride down; without, the same line as a detachable chair, which
        /// no beginner takes. The pair is the report's (and the tests') with-and-without. Without <paramref name="peakTrail"/>
        /// the black is gone (closed mid-day, say): the chair downloads (LO-10) and the gondola is the only way down.
        /// </summary>
        public static SimDesign RideDownDesign(bool gondola, long revision = 1, bool peakTrail = true)
        {
            const int Base = 0, LowTop = 1, HighTop = 2, Peak = 3;
            var trails = new ulong[] { 11, 12, 13, 14, 16 };
            var edges = new List<(int from, int to, int trail)>
            {
                (LowTop, Base, 0), (LowTop, Base, 1), (HighTop, Base, 2), (HighTop, Base, 3),
                (Peak, Base, 4),      // 16: a black, the peak's only way home
            };
            if (!peakTrail) edges.RemoveAt(4);
            var facts = new List<TrailEdgeFacts>
            {
                Facts(0, 120, 1200), Facts(1, 80, 900), Facts(0, 100, 1800), Facts(2, 60, 1000), Facts(2, 60, 1400),
            };
            var lengths = new List<int> { 1_200_000, 900_000, 1_800_000, 1_000_000, 1_400_000 };
            var net = SimNetwork.Of(4, edges, trails, facts, lengths);
            var lifts = new[]
            {
                new LiftInput(101, true, LiftSchedule.Daily, null, LiftKind.FixedGripChair, 4, 6000, 300_000, LowTop, Base),
                new LiftInput(202, true, LiftSchedule.Daily, null, LiftKind.FixedGripChair, 4, 6000, 420_000, HighTop, Base),
                new LiftInput(303, true, LiftSchedule.Daily, null, gondola ? LiftKind.Gondola : LiftKind.DetachableChair,
                              gondola ? 8 : 6, 9000, 480_000, Peak, Base),
            };
            return new SimDesign(revision, 0x51BE_5700_0000_0303UL ^ (ulong)revision ^ (gondola ? 1UL : 0UL), 0x5EED_0042UL,
                                 Domain.Design.DayHours.Default, lifts, trails.Length, net);
        }

        /// <summary>
        /// Task 4.24 PR B: the drawn resort's <c>-drawngondola</c> layout in miniature: gondola 303 from the base (node 0) to
        /// an upper station (node 1) with no run back down; Summit chair 404 from there to the summit (node 2), whose blacks
        /// and an expert run end back at the gondola's top; and beginner chair 101 at the base with its green and blue. The
        /// upper mountain's skiers can leave it only by riding the gondola down, which the review capture is meant to show.
        /// </summary>
        public static SimDesign UpperMountainDesign(long revision = 1)
        {
            const int Base = 0, GondolaTop = 1, Summit = 2, LowTop = 3;
            var trails = new ulong[] { 11, 12, 21, 22, 23 };
            var edges = new List<(int from, int to, int trail)>
            {
                (LowTop, Base, 0), (LowTop, Base, 1),
                (Summit, GondolaTop, 2), (Summit, GondolaTop, 3), (Summit, GondolaTop, 4),
            };
            var facts = new List<TrailEdgeFacts>
            {
                Facts(0, 120, 1000), Facts(1, 80, 900), Facts(2, 60, 1000), Facts(2, 80, 1100), Facts(3, 50, 900),
            };
            var lengths = new List<int> { 1_000_000, 900_000, 1_000_000, 1_100_000, 900_000 };
            var net = SimNetwork.Of(4, edges, trails, facts, lengths);
            var lifts = new[]
            {
                new LiftInput(101, true, LiftSchedule.Daily, null, LiftKind.FixedGripChair, 4, 6000, 300_000, LowTop, Base),
                new LiftInput(303, true, LiftSchedule.Daily, null, LiftKind.Gondola, 8, 9000, 480_000, GondolaTop, Base),
                new LiftInput(404, true, LiftSchedule.Daily, null, LiftKind.DetachableChair, 6, 7200, 300_000, Summit, GondolaTop),
            };
            return new SimDesign(revision, 0x51BE_5700_0000_0404UL ^ (ulong)revision, 0x5EED_0042UL,
                                 Domain.Design.DayHours.Default, lifts, trails.Length, net);
        }

        /// <summary>One trail's facts for <see cref="GuestsDesign"/>: its band, its width in feet and its length.</summary>
        static TrailEdgeFacts Facts(byte band, int widthFeet, int metres)
        {
            int tenths = band == 0 ? 130 : band == 1 ? 200 : band == 2 ? 250 : 270;
            int widthCm = (int)(widthFeet * 30.48);
            int areaM2 = (int)(metres * (widthFeet * 0.3048));
            int skiMs = (int)(metres * 10_000L / (tenths * 447L / 100));
            return TrailEdgeFacts.SteadyPitch(band, band, widthCm, areaM2, skiMs);   // GU-10 v3: every band its own time
        }

        public static List<Scripted> GoldenScript(Pacing p)
        {
            // Ticks: a pre-season face hour is 150 ticks, a season one 900 (or 150 outside the hours); the script names ticks
            // well inside the days it means, and the world says what day each one landed in (the hashes pin it all).
            return new List<Scripted>
            {
                new Scripted(0, SimCommand.Of(SimCommandKind.SetMountainOpen, 1)),
                new Scripted(40_000, SimCommand.Of(SimCommandKind.PinSeasonSeed, 0x1234_5678)),
                new Scripted(90_000, SimCommand.Of(SimCommandKind.SetDesign, 0, GoldenDesign(2, true))),
                new Scripted(120_000, SimCommand.Of(SimCommandKind.UnpinSeasonSeed)),
                new Scripted(400_000, SimCommand.Of(SimCommandKind.SetMountainOpen, 0)),
                new Scripted(400_001, SimCommand.Of(SimCommandKind.SetMountainOpen, 1)),   // refused: summer
            };
        }

        /// <summary>SI-08's pinned fold of the golden script over two label years. A behaviour change re-pins it, approved.</summary>
        public const ulong GoldenFoldValue = 0xA41C55F474DD3D56UL;   // re-pinned at task 4.37 (Pacing v20 gains SN-23 v9's GroomPushedReachMm and GroomPushedBlend and the push's four rows; owner 2026-12-07; only the table's hash moves it); before: re-pinned at 4.16 commit 3 (Pacing v19 gains SM-02 v4 AutoStartUnderTenthsF 10, WetBulbJitterTenthsF 5, TargetSharePermille 750, TargetRestartPermille 650; no snowmaking network here, so only the table's hash moves it: without the four rows it folds to the old value; owner OK pending at the demo 138 review, 2026-12-04), over 0x67ACB6111A7CA35B; re-pinned at 4.16 commit 2 (Pacing v19: GunSnowDensityKg 400, GunWindLimitMph 25, SN-23 v5 push GroomReachMm 60960 and GroomBlend 1000; no snowmaking network here, so only the table's hash moves it: with the v18 table it folds to the old value; owner OK pending at the demo 138 review, 2026-12-01), over 0x4236FD4E62779D03; re-pinned at 4.08 B2a (Pacing v18, 2026-11-26: SN-17 v4 moguls by the pitch along the trail from 20 %, the per-type hardness table, filled by the new snow's depth; SN-14 v4 hard pack skied IcePasses 800 more to icy; MogulsPerKPasses 6500 by the owner's option A and MogulTrackMm 4000; no trail layout here, so only the table's hash moves it; owner OK with plans v8 and v9 2026-11-26), over 0xB0FD081E357F21C3; re-pinned at 4.08 PR A (Pacing v17: machine made's quality, GroomsToMachine, WhaleMaxMm; no trail layout here, so only the table's hash moves it; owner OK 2026-11-23, on top of 4.29 PR A), over 0x89D5C6C1996719C4; re-pinned at 4.29 PR A (Pacing v16: the trail grass and mowing, SN-35..SN-37; no trail layout here, so only the table's hash moves it; owner OK 2026-11-23), over 0xD15D874B36BB43B6; re-pinned at 4.25 PR B round 4 (Pacing v15: GroomWinchSharePermille, GO-03 v2 equal shifts with GroomSwingEndHour retired; the golden resort has no groomers, so only the table's hash moves it; owner OK 2026-11-21), over 0x559C59D6B09F5C52; re-pinned at 4.25 PR B round 2 (Pacing v15 gains GroomPassMm, GO-16 v2; only the table's hash moves it; owner OK 2026-11-21), over 0xB1DA36C2976846DC; re-pinned at 4.25 PR B (Pacing v15: GroomTransitKmh, SkipLandsBeforeOpenMinutes 0; the golden resort has no groomers, so only the table's hash moves it; owner OK 2026-11-21), over 0xEE742786C2981C95; re-pinned at 4.25 (Pacing v14: the grooming rows; the golden resort has no groomers and no trail layout, so only the table's hash moves it; owner OK 2026-11-20), over 0xA0E0B5A431C1BD77; re-pinned at 4.07 B1 part 2b (the trails open and close by their snow, SN-20 v3; the Pacing table grew; owner OK 2026-11-19), over 0x92C3C2CB4F8EF331; re-pinned at 4.07 B1 part 2a (Pacing v13: the trail snow; no run here has a trail layout, so only the table's hash moves it; owner OK 2026-11-19), over 0x7E383B55D8670899; re-pinned at 4.15 PR A (Pacing v12: SolveLatencyTicks, MaxResolves, PipeClass; the golden design has no snowmaking network, so only the table's hash moves it: with the v11 table it folds to the old value; owner OK 2026-11-18), over 0xDC415E6B8E6522F3; re-pinned at 4.24 PR B (Pacing v11: RideDownScore; no design in these runs carries riders down, so only the table's hash moves it; chairs-only guest days identical to main; for the owner's OK before commit, 2026-11-18), over 0xDCB4B99D9DAB75B5; re-pinned at 4.14 PR B (Pacing v10: the water sources' numbers, WS-03 season factors, MinPool, the lake limit, evaporation; the golden design has no water, so only the table's hash moves it; owner OK 2026-11-18), over 0x07E5A422674F5E17; re-pinned at 4.07 PR A2 finding 2 (SN-09 v4: SnowThinUm 5 mm; owner OK 2026-11-15), over 0xBE201D66E1713767; re-pinned at 4.07 PR A2 round 2 (Pacing: SN-06 v3's ShedPileRatio; the fixture sends no snow inputs, so only the table's hash moves it; for the owner's OK at the review, 2026-11-14), over A2 0x11C61B236702619C; re-pinned at 4.07 PR A2 (Pacing v9: the natural snow's numbers, SN-06 v2's run-out fan among them; the golden season sends no snow inputs, so only the table's hash moves it; owner OK with the plan 2026-11-14), over A1 0x46763774A22C2C03; re-pinned at 4.07 PR A1 (weather rows v2: WX-26 v2's afternoon dew, WX-03 v4's 32–37 °F rain/snow ramp, the liquid correction over 600 seeds and PowderDayIn over 300, the cloud base and fog on the hour's depression; the seven sites re-recorded; owner plan OK and Coordinator clear 2026-11-13), over 4.09 A 0xEC4F3D1560DC79EB; re-pinned at 4.09 PR A (Pacing v8: the lakes' numbers; the golden design has no water, so only the table's hash moves it; owner OK with the plan 2026-11-13), over 4.05 PR C 0x0286096DBB30C488; re-pinned at 4.05 PR C (Pacing v7 with the week lean 0.85, WX-41 events, WX-42 alerts, WX-44 v2 pulls and the forecast's issue in the hash, sidecar v6; owner and Coordinator OK 2026-11-13), over A3 0x78F54C0EFBDE2342; re-pinned at 4.05 PR A3 (WX-37 v2 pressure-aware wet bulb, WX-38 v3 amount-weighted gradient: the seven sites re-recorded; owner OK 2026-11-12), over B2 0x86882E603CE5D69A; B2 (Pacing v6: the map's static-input and PR C's forecast numbers; owner OK 2026-11-11, closing plan), over B1 0xF3B0438B4C621B3D; B1 (the weather plays at WindScale 0.85, real top-station gusts, every wind check a boundary, Pacing v5; owner OK 2026-11-11), over 4.13 0x5921F6F22F4F9B46

        /// <summary>
        /// One fold of every face-hour hash of the golden run to the given face day (the pinned value). Task 4.05: the golden
        /// plays weather, the western typical mountain's rows as they ship (<c>generic-west.rows</c>, the frozen Jackson Hole
        /// rows): the Core tests read them from <c>TestData/weather</c>, the player's <c>-simgolden</c> from its StreamingAssets
        /// (the Simulation reads no files). Null plays the stand-in hour.
        /// </summary>
        public static ulong GoldenFold(Pacing p, int faceDays, int maxStep = int.MaxValue, SimSite site = default, SimWeather weather = null)
        {
            var w = new SimWorld(p, GoldenDesign(1, false), site, 2026, weather: weather);
            var h = new StateHasher();
            Run(w, GoldenScript(p), faceDays * SimWorld.DayMs, (i, x) => { h.Add(i); h.Add(x); }, maxStep);
            return h.Value;
        }
    }
}
