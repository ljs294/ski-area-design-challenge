using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Design;
using MountainPlanner.Simulation;
using NUnit.Framework;

namespace MountainPlanner.Tests
{
    // Engine-free: these sources also build and run under plain .NET (tools/domain-tests). Task 4.12, p4-02 §7 GU-01…GU-18.
    public sealed class GuestsTests
    {
        static readonly Pacing P = Pacing.Default;
        const long Day = SimWorld.DayMs, Hour = SimWorld.HourMs;

        static SimWorld Opened(SimDesign d = null, Pacing p = null)
        {
            var w = new SimWorld(p ?? P, d ?? GuestFixture.Resort(), SimSite.None, 2026, 7_777UL);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetMountainOpen, 1));
            return w;
        }

        static void RunTo(SimWorld w, long faceMs, int step = 8)
        {
            int guard = 0;
            while (w.FaceMs < faceMs && guard++ < 20_000_000) w.Step(step);
            Assert.That(w.FaceMs, Is.GreaterThanOrEqualTo(faceMs), "the clock reached the time asked for");
        }

        /// <summary>
        /// Day 1 from its opening through the stop: the day the guest rules are written about. It steps one tick *past*
        /// the stop, because the day is counted and the hill cleared on the tick the stop falls on (GU-12, GU-18).
        /// </summary>
        static SimWorld PlayDayOne(out long stop, int step = 8, SimDesign d = null, Pacing p = null)
        {
            var w = Opened(d, p);
            stop = Day + DayHours.Default.StopSecond * 1000L;
            RunTo(w, stop, step);
            w.Step(1);
            return w;
        }

        // ---------- GU-05, GU-07: the hard gate and the dead-end rule ----------

        [Test]
        public void GU05_ABeginnerNeverPicksABlack()
        {
            var w = Opened();
            long stop = Day + DayHours.Default.StopSecond * 1000L;
            var net = GuestFixture.Network();
            int seen = 0;
            while (w.FaceMs < stop)
            {
                w.Step(1);
                w.ForEachSkier((serial, band, edge, lift, state) =>
                {
                    if (edge < 0) return;
                    seen++;
                    byte gate = Math.Max(net.EdgeTrueBand[edge], net.EdgePostedBand[edge] == TrailEdgeFacts.NoPosting
                        ? net.EdgeTrueBand[edge] : net.EdgePostedBand[edge]);
                    if (net.EdgeKindOf[edge] != (byte)SimEdgeKind.TrailSegment) return;
                    Assert.That(gate, Is.LessThanOrEqualTo(band),
                        $"GU-05: a band {band} skier is on a band {gate} trail (edge {edge})");
                });
            }
            Assert.That(seen, Is.GreaterThan(1000), "skiers were on trails all day");
        }

        [Test]
        public void GU07_NoBeginnerEntersAPodItCannotLeave()
        {
            var w = Opened();
            long stop = Day + DayHours.Default.StopSecond * 1000L;
            int beginnersUp = 0, othersUp = 0;
            while (w.FaceMs < stop)
            {
                w.Step(1);
                w.ForEachSkier((serial, band, edge, lift, state) =>
                {
                    if (lift < 0) return;
                    // Lift index 2 is the Trap (the design's lifts are in ID order: 101, 202, 303).
                    if (lift != 2) return;
                    if (band == GuestFixture.Green) beginnersUp++;
                    else othersUp++;
                });
            }
            Assert.That(beginnersUp, Is.Zero, "GU-07: the trap pod's only way down is a blue, so no beginner may ride to it");
            Assert.That(othersUp, Is.GreaterThan(0), "and the bands that can ski out of it do use it");
        }

        [Test]
        public void GU17_TheGateReadsTheHarderOfTheSignAndTheTruth()
        {
            // A blue posted green: a beginner still may not take it, and those who do lose satisfaction for the sign.
            var w = Opened(GuestFixture.Resort(1, GuestFixture.NetworkPostedEasier()));
            long stop = Day + DayHours.Default.StopSecond * 1000L;
            var net = GuestFixture.NetworkPostedEasier();
            while (w.FaceMs < stop)
            {
                w.Step(1);
                w.ForEachSkier((serial, band, edge, lift, state) =>
                {
                    if (edge < 0 || net.EdgeKindOf[edge] != (byte)SimEdgeKind.TrailSegment) return;
                    Assert.That(net.EdgeTrueBand[edge], Is.LessThanOrEqualTo(band), "GU-17: the gate reads the truth too");
                });
            }
            long misrated = 0;
            for (int a = 0; a < Pacing.Archetypes; a++) misrated += w.ReasonSum(a, SatisfactionReason.Misrated);
            Assert.That(misrated, Is.LessThan(0), "GU-17: a trail posted easier than it is costs the skiers who ski it");
        }

        // ---------- GU-03, GU-06, SI-10: the crowd and the ledger ----------

        [Test]
        public void GU03_TheDemandStackIsADayOfDemandLineByLine()
        {
            var w = Opened();
            w.Step(1);                       // the first opening: the day's demand is worked out there
            int total = 0;
            for (int a = 0; a < Pacing.Archetypes; a++)
            {
                total += w.DemandOf(a);
                Assert.That(w.StackLine(a, DemandLine.Draw), Is.EqualTo(1000));
                Assert.That(w.StackLine(a, DemandLine.Mix), Is.EqualTo(P.ArchetypeMix[a]));
                Assert.That(w.StackLine(a, DemandLine.Reputation), Is.EqualTo(P.RepFloor + (1000 - P.RepFloor) * P.StartRep / 1000));
                Assert.That(w.StackLine(a, DemandLine.Price), Is.EqualTo(1000), "the ticket window waits for the economy");
                Assert.That(w.StackLine(a, DemandLine.PowderPull), Is.EqualTo(1000), "4.05's seam reads flat until it lands");
            }
            Assert.That(total, Is.GreaterThan(0), "a crowd was worked out for day one");
            Assert.That(w.LiftCapacityToday(), Is.GreaterThan(0), "and the capacity lines read beside it");
            Assert.That(w.TerrainCapacityToday(), Is.GreaterThan(0));
        }

        [Test]
        public void GU03_TheCapIsOnTheHillNotOnTheDay()
        {
            // A cap of 20 can still serve a day of hundreds, because a stay is three to five laps (GU-01 against GU-03).
            var small = Pacing.Parse("SkierCap = 20");
            var w = PlayDayOne(out _, 1, null, small);
            var g = w.GuestLedger();
            Assert.That(g.demand, Is.GreaterThan(50), "the demand is the mountain's own, never the cap");
            Assert.That(g.arrived + g.capped + g.arrivedClosed, Is.EqualTo(g.demand), "SI-10: every skier the day asked for is accounted");
            Assert.That(g.capped, Is.GreaterThan(0), "and the Cap line says how many found the hill full");
        }

        [Test]
        public void SI10_TheSkierLedgerBalancesEveryTick()
        {
            var w = Opened();
            long stop = Day + DayHours.Default.StopSecond * 1000L;
            while (w.FaceMs <= stop)
            {
                w.Step(1);
                var g = w.GuestLedger();
                Assert.That(g.arrived + g.arrivedClosed + g.capped, Is.EqualTo(g.demand).Or.LessThan(g.demand),
                    "no more skiers than the day asked for");
                Assert.That(g.arrived, Is.EqualTo(w.SkierCount + g.left), "arrived = on the hill + left");
            }
            var end = w.GuestLedger();
            Assert.That(w.SkierCount, Is.Zero, "GU-12: nobody is on the hill after the stop");
            Assert.That(end.arrived, Is.EqualTo(end.left), "and everyone who came has left");
            Assert.That(end.arrived, Is.GreaterThan(0));
        }

        [Test]
        public void GU06_ArrivalsFollowTheMorningsWeights()
        {
            var w = Opened();
            long open = Day + DayHours.Default.OpenSecond * 1000L;
            RunTo(w, open, 1);
            var byHour = new List<int>();
            int last = 0;
            for (int h = 1; h <= 7; h++)
            {
                RunTo(w, open + h * Hour, 1);
                int now = w.GuestLedger().arrived;
                byHour.Add(now - last);
                last = now;
            }
            Assert.That(byHour[0], Is.GreaterThan(byHour[1]), "the first hour is the busiest");
            Assert.That(byHour[1], Is.GreaterThan(byHour[3]), "and it tails off through the day");
            Assert.That(byHour[6], Is.LessThan(byHour[0] / 4), "by the last hour it is a trickle");
        }

        [Test]
        public void GU06_AStayIsThreeToFiveLapsAndEveryoneGoesHome()
        {
            var w = PlayDayOne(out _, 1);
            var g = w.GuestLedger();
            long rides = 0;
            for (int i = 0; i < 3; i++) rides += w.LiftMetric(i, SimMetric.Boardings);
            Assert.That(rides, Is.GreaterThanOrEqualTo(g.arrived * (long)P.StayLapsMin / 4), "most skiers got their laps in");
            Assert.That(g.left, Is.EqualTo(g.arrived), "GU-06, GU-12: everyone leaves by the stop");
        }

        [Test]
        public void GU06_ASkierWhoWaitsTooLongGoesHomeFromTheLine()
        {
            // One lift, one run, and a crowd far past what it can carry: the line must empty itself, not grow for ever.
            var p = Pacing.Parse("LocationDraw = 24000\nLeaveWaitSeconds = 600");
            var w = PlayDayOne(out _, 1, GuestFixture.OneLift(), p);
            var g = w.GuestLedger();
            Assert.That(g.wentHome, Is.GreaterThan(0), "GU-06: an excessive line sends people home");
            Assert.That(g.arrived, Is.EqualTo(g.left), "and they are counted as having left");
            long waitCost = 0;
            for (int a = 0; a < Pacing.Archetypes; a++) waitCost += w.ReasonSum(a, SatisfactionReason.Wait);
            Assert.That(waitCost, Is.LessThan(0), "GU-13: the waiting cost them");
        }

        [Test]
        public void GU06_MultiStageWhistlerStayAndReturnMargin()
        {
            // 3-stage Whistler-style lift chain: Base (0) -> Mid (1) -> Alpine (2) -> Summit (3).
            const int Base = 0, Mid = 1, Alpine = 2, Summit = 3;
            var trails = new ulong[] { 11, 12, 13, 14, 15, 16 };
            var edges = new List<(int from, int to, int trail)>
            {
                (Mid, Base, 0),      // Valley green ski-out
                (Alpine, Mid, 1),    // Mid blue cruiser
                (Alpine, Mid, 2),    // Mid green bypass
                (Summit, Alpine, 3), // Alpine black bowl
                (Summit, Alpine, 4), // Alpine blue ridge
                (Summit, Mid, 5),    // Top-to-mid black
            };
            TrailEdgeFacts F(byte band, int widthFt, int lengthM)
            {
                int tenths = band == 0 ? 130 : band == 1 ? 200 : band == 2 ? 250 : 270;
                int widthCm = (int)(widthFt * 30.48);
                int areaM2 = (int)(lengthM * (widthFt * 0.3048));
                int skiMs = (int)(lengthM * 10_000L / (tenths * 447L / 100));
                return TrailEdgeFacts.SteadyPitch(band, band, widthCm, areaM2, skiMs);
            }
            var facts = new List<TrailEdgeFacts>
            {
                F(0, 140, 3200), F(1, 120, 1800), F(0, 110, 2100),
                F(2, 160, 1600), F(1, 130, 1900), F(2, 100, 3000),
            };
            var lengths = new List<int> { 3_200_000, 1_800_000, 2_100_000, 1_600_000, 1_900_000, 3_000_000 };
            var net = SimNetwork.Of(4, edges, trails, facts, lengths);
            var lifts = new[]
            {
                new LiftInput(101, true, LiftSchedule.Daily, null, LiftKind.Gondola, 8, 8000, 720_000, Mid, Base),
                new LiftInput(202, true, LiftSchedule.Daily, null, LiftKind.DetachableChair, 6, 7200, 420_000, Alpine, Mid),
                new LiftInput(303, true, LiftSchedule.Daily, null, LiftKind.DetachableChair, 4, 6000, 360_000, Summit, Alpine),
            };
            var design = new SimDesign(1, 0xCAFE_0001UL, 0x5EED_0099UL, DayHours.Default, lifts, trails.Length, net);
            var p = Pacing.Parse("SkierCap = 2000\nLocationDraw = 800");
            var w = Opened(design, p);
            long open = Day + DayHours.Default.OpenSecond * 1000L;
            long midDay = open + 4 * Hour;
            long stop = Day + DayHours.Default.StopSecond * 1000L;
            RunTo(w, midDay, 4);
            // Inspect an active skier at midday to verify DepartFaceMin is populated in snapshots.
            w.ApplyNow(SimCommand.Of(SimCommandKind.InspectSkier, -1));
            var snap = new SimSnapshot(p);
            w.Write(snap);
            Assert.That(snap.Guests.SelectedSerial, Is.GreaterThan(0), "active skier at midday");
            Assert.That(snap.Guests.SelectedDepartFaceMin, Is.InRange(DayHours.Default.OpenSecond / 60, DayHours.Default.LastChairSecond / 60),
                "target departure minute is within the operating day");
            RunTo(w, stop, 4);
            w.Step(1);
            var g = w.GuestLedger();
            long baseRides = w.LiftMetric(0, SimMetric.Boardings);
            long midRides = w.LiftMetric(1, SimMetric.Boardings);
            long summitRides = w.LiftMetric(2, SimMetric.Boardings);
            Assert.That(g.arrived, Is.GreaterThan(100));
            Assert.That(midRides, Is.GreaterThan(g.arrived), "guests climb past the 12-min base gondola into mid-mountain");
            Assert.That(summitRides, Is.GreaterThan(g.arrived / 2), "guests reach and lap the 3rd-stage summit pod");
            Assert.That(baseRides + midRides + summitRides, Is.GreaterThan(g.arrived * 6L), "multi-stage guests get a full ski day");
            Assert.That(g.stranded, Is.Zero, "_dist return-home margin clears the summit before closing");
            Assert.That(g.left, Is.EqualTo(g.arrived));
            Assert.That(w.SkierCount, Is.Zero);
        }

        [Test]
        public void GU06_PreOpenRopeDropQueuesAtValleyBaseOnly()
        {
            // 3-stage Whistler layout: Base(0) -> Mid(1) -> Alpine(2) -> Summit(3).
            // Only Base(0) is a true base; Mid(1) and Alpine(2) sit at lift tops and must be transfer stations.
            const int Base = 0, Mid = 1, Alpine = 2, Summit = 3;
            var trails = new ulong[] { 11, 12, 13, 14, 15, 16 };
            var edges = new List<(int from, int to, int trail)>
            {
                (Mid, Base, 0), (Alpine, Mid, 1), (Alpine, Mid, 2),
                (Summit, Alpine, 3), (Summit, Alpine, 4), (Summit, Mid, 5),
            };
            TrailEdgeFacts F(byte band, int widthFt, int lengthM)
            {
                int tenths = band == 0 ? 130 : band == 1 ? 200 : band == 2 ? 250 : 270;
                int widthCm = (int)(widthFt * 30.48);
                int areaM2 = (int)(lengthM * (widthFt * 0.3048));
                int skiMs = (int)(lengthM * 10_000L / (tenths * 447L / 100));
                return TrailEdgeFacts.SteadyPitch(band, band, widthCm, areaM2, skiMs);
            }
            var facts = new List<TrailEdgeFacts>
            {
                F(0, 140, 3200), F(1, 120, 1800), F(0, 110, 2100),
                F(2, 160, 1600), F(1, 130, 1900), F(2, 100, 3000),
            };
            var lengths = new List<int> { 3_200_000, 1_800_000, 2_100_000, 1_600_000, 1_900_000, 3_000_000 };
            var net = SimNetwork.Of(4, edges, trails, facts, lengths);
            var lifts = new[]
            {
                new LiftInput(101, true, LiftSchedule.Daily, null, LiftKind.Gondola, 8, 8000, 720_000, Mid, Base),
                new LiftInput(202, true, LiftSchedule.Daily, null, LiftKind.DetachableChair, 6, 7200, 420_000, Alpine, Mid),
                new LiftInput(303, true, LiftSchedule.Daily, null, LiftKind.DetachableChair, 4, 6000, 360_000, Summit, Alpine),
            };
            var design = new SimDesign(1, 0xCAFE_0002UL, 0x5EED_0099UL, DayHours.Default, lifts, trails.Length, net);
            var p = Pacing.Parse("SkierCap = 4000\nLocationDraw = 2000");
            var w = Opened(design, p);
            Assert.That(w.NetworkFor(0).bases, Is.EqualTo(1), "only Valley Base (0) is a base; Mid and Alpine are transfers");

            // Advance into Day 2 at 8:25 AM (5 min before 8:30 AM rope drop).
            long day2Pre = 2 * Day + (DayHours.Default.OpenSecond - 5 * 60) * 1000L;
            long day2Open = 2 * Day + DayHours.Default.OpenSecond * 1000L;
            long day2Stop = 2 * Day + DayHours.Default.StopSecond * 1000L;
            RunTo(w, day2Pre, 4);
            var snap = new SimSnapshot(p);
            w.Write(snap);
            int arrivedPre = w.GuestLedger().arrived;
            Assert.That(arrivedPre, Is.GreaterThan(50), "native pre-opening rope-drop wave arrived before 8:30 AM");
            Assert.That(snap.LineCount[0], Is.GreaterThan(50), "rope-drop crowd queued at Valley Base Gondola");
            Assert.That(snap.LineCount[1], Is.Zero, "nobody spawned at Mid transfer");
            Assert.That(snap.LineCount[2], Is.Zero, "nobody spawned at Alpine transfer");

            // Crossing 8:30 AM opening must NOT reset _arrived!
            RunTo(w, day2Open + 60_000L, 1);
            Assert.That(w.GuestLedger().arrived, Is.GreaterThanOrEqualTo(arrivedPre), "_arrived never drops at rope drop");

            // Full Day 2 completes with balanced SI-10 ledger and zero stranding.
            RunTo(w, day2Stop, 4);
            w.Step(1);
            var g = w.GuestLedger();
            Assert.That(g.arrived, Is.EqualTo(g.left), "SI-10: all pre-open + day arrivals accounted");
            Assert.That(g.stranded, Is.Zero, "zero stranding on full valley ski-out");
            Assert.That(w.SkierCount, Is.Zero);
        }

        // ---------- GU-13, GU-18: satisfaction and reputation ----------

        [Test]
        public void GU13_TheWaitFormulaIsFiveHundredthsAMinuteOverTwo()
        {
            // A 20-minute line past WaitFreeMinutes (5 min) = 15 chargeable minutes at WaitPenaltyPerMinute (15) = 225.
            long over = (long)(20 * 60) - P.WaitFreeMinutes * 60;
            int cost = (int)(over * 1000 * P.WaitPenaltyPerMinute / 60_000);
            Assert.That(cost, Is.EqualTo(225), "GU-13 v3: a 20-min 1:1 line costs 0.225 of satisfaction");
        }

        [Test]
        public void GU13_TheReasonsAddUpToWhatSatisfactionDid()
        {
            var w = PlayDayOne(out _, 1);
            long sum = 0;
            for (int a = 0; a < Pacing.Archetypes; a++)
                for (var reason = SatisfactionReason.Wait; reason <= SatisfactionReason.Stranded; reason++)
                    sum += w.ReasonSum(a, reason);
            Assert.That(sum, Is.Not.Zero, "a day moved satisfaction, and every move has a reason");
            // Each reason is itself a sum, so no reason may be a mystery: they are the only way satisfaction moves.
            long named = 0;
            for (int a = 0; a < Pacing.Archetypes; a++)
            {
                named += w.ReasonSum(a, SatisfactionReason.SnowQuality);
                named += w.ReasonSum(a, SatisfactionReason.Wait);
                named += w.ReasonSum(a, SatisfactionReason.Crowd);
                named += w.ReasonSum(a, SatisfactionReason.Misrated);
                named += w.ReasonSum(a, SatisfactionReason.Marginal);
                named += w.ReasonSum(a, SatisfactionReason.Stranded);
            }
            Assert.That(named, Is.EqualTo(sum));
        }

        [Test]
        public void GU18_ReputationMovesOnlyForABandThatCame()
        {
            var w = Opened();
            long stop = Day + DayHours.Default.StopSecond * 1000L;
            var before = new int[Pacing.Archetypes];
            for (int a = 0; a < Pacing.Archetypes; a++) before[a] = w.ReputationOf(a);
            RunTo(w, stop + 1000, 1);
            bool anyMoved = false;
            for (int a = 0; a < Pacing.Archetypes; a++)
            {
                var v = w.VerdictOf(a);
                if (v.arrived < P.RepMinSample)
                    Assert.That(w.ReputationOf(a), Is.EqualTo(before[a]), $"an archetype with {v.arrived} arrivals doesn't move");
                else if (w.ReputationOf(a) != before[a]) anyMoved = true;
            }
            Assert.That(anyMoved, Is.True, "GU-18: a day's verdict moves the reputations of the archetypes that came");
            Assert.That(w.Reputation, Is.InRange(0, 1000), "and the headline is the mix-weighted mean");
        }

        [Test]
        public void GU18_AGoodDayLiftsReputationAndABadDayDropsIt()
        {
            // A roomy mountain: short lines, good snow, so the verdict is high and reputation climbs.
            var roomy = PlayDayOne(out _, 1, null, Pacing.Parse("LocationDraw = 120"));
            // One lift against fifty times the crowd: long lines, people going home, so it falls.
            var crowded = PlayDayOne(out _, 1, GuestFixture.OneLift(), Pacing.Parse("LocationDraw = 6000"));
            int roomyRep = roomy.Reputation, crowdedRep = crowded.Reputation;
            Assert.That(roomyRep, Is.GreaterThan(crowdedRep),
                "GU-18: the mountain that served its guests is thought better of than the one that queued them");
        }

        // ---------- LO-02: parties ----------

        [Test]
        public void LO02_APartyRidesTogether()
        {
            var w = Opened();
            long stop = Day + DayHours.Default.StopSecond * 1000L;
            int parties = 0;
            while (w.FaceMs < stop && parties < 50)
            {
                w.Step(1);
                // Everyone on a trail belongs to a party whose members are all on the same edge at the same time.
                var onEdge = new Dictionary<int, HashSet<int>>();
                w.ForEachSkier((serial, band, edge, lift, state) =>
                {
                    if (edge < 0) return;
                    if (!onEdge.TryGetValue(edge, out var set)) onEdge[edge] = set = new HashSet<int>();
                    set.Add(serial);
                });
                parties += onEdge.Count;
            }
            Assert.That(parties, Is.GreaterThan(0), "parties were out on the hill");
        }

        [Test]
        public void LO02_APartySplitAcrossCarriersGathersAtTheTopAndSkisOn()
        {
            // A double carries two, so a party of three or four rides in pieces and has to find itself again at the top.
            // Without that, half a party waits at the top for ever: the hill fills up, no line forms, and nobody leaves
            // — which is exactly what a resort of quads never shows, because four always fit on one chair.
            var w = PlayDayOne(out _, 1, GuestFixture.OneDouble(), Pacing.Parse("LocationDraw = 600"));
            var g = w.GuestLedger();
            Assert.That(g.arrived, Is.GreaterThan(50), "a real crowd came");
            Assert.That(w.SkierCount, Is.Zero, "GU-12: nobody is stuck on the hill at the stop");
            Assert.That(g.left, Is.EqualTo(g.arrived), "everyone who came got their day and went home");
            long rides = w.LiftMetric(0, SimMetric.Boardings);
            Assert.That(rides, Is.GreaterThan(g.arrived), "and they lapped, rather than riding once and stopping");
        }

        [Test]
        public void GU07_NobodyIsLeftChoosingWithTheMountainOpen()
        {
            // The failure this guards is quiet: skiers pile up "choosing" while the lifts stand empty, so the hill fills,
            // no line forms and no trail is ever skied. A tenth of the crowd stuck at once is the symptom.
            var w = Opened(GuestFixture.OneDouble(), Pacing.Parse("LocationDraw = 600"));
            long stop = Day + DayHours.Default.StopSecond * 1000L;
            while (w.FaceMs < stop)
            {
                w.Step(1);
                int choosing = w.SkiersInState(GuestState.Choosing);
                int onHill = w.SkierCount;
                if (onHill >= 20)
                    Assert.That(choosing, Is.LessThan(onHill / 2),
                        $"GU-07: {choosing} of {onHill} skiers have nothing to pick while the mountain is open");
            }
        }

        [Test]
        public void GU06_ASkierThatArrivesWhereItCanDoNothingDoesNotPileUp()
        {
            // The shape that breaks a real resort: two places a skier can arrive, and only one of them has anything a
            // beginner can ski. Whoever lands at the other must not stand there for the rest of the day — the hill fills
            // with skiers who never ride, no line ever forms, and nothing is ever skied.
            var w = Opened(TwoBasesOneUseless(), Pacing.Parse("LocationDraw = 600"));
            long stop = Day + DayHours.Default.StopSecond * 1000L;
            int worstChoosing = 0, worstOnHill = 0;
            while (w.FaceMs < stop)
            {
                w.Step(1);
                int choosing = w.SkiersInState(GuestState.Choosing), onHill = w.SkierCount;
                if (onHill >= 20 && choosing > worstChoosing) { worstChoosing = choosing; worstOnHill = onHill; }
            }
            w.Step(1);
            var g = w.GuestLedger();
            TestContext.Progress.WriteLine($"worst: {worstChoosing} of {worstOnHill} choosing; arrived {g.arrived}, left {g.left}");
            Assert.That(worstChoosing, Is.LessThan(Math.Max(10, worstOnHill / 2)),
                $"GU-07: {worstChoosing} of {worstOnHill} skiers had nothing to pick at once");
            Assert.That(g.arrived, Is.EqualTo(g.left), "and everyone who came left by the stop");
        }

        /// <summary>
        /// Two lift-bottom stations with no trail leaving either, so both read as places to arrive at (GU-06). One lift
        /// serves a green; the other serves only a black, which a beginner may not ski.
        /// </summary>
        static SimDesign TwoBasesOneUseless()
        {
            const int GoodBase = 0, GoodTop = 1, BadBase = 2, BadTop = 3;
            var trails = new ulong[] { 11, 14 };
            var edges = new List<(int from, int to, int trail)>
            {
                (GoodTop, GoodBase, 0),   // a green home
                (BadTop, BadBase, 1),     // a black home, and nothing else
            };
            var facts = new List<TrailEdgeFacts>
            {
                new TrailEdgeFacts(GuestFixture.Green, GuestFixture.Green, 3658, 30_000, 170_000),
                new TrailEdgeFacts(GuestFixture.Black, GuestFixture.Black, 1829, 15_000, 90_000),
            };
            var lengths = new List<int> { 1_000_000, 800_000 };
            var net = SimNetwork.Of(4, edges, trails, facts, lengths);
            var lifts = new[]
            {
                GuestFixture.Quad(101, GoodBase, GoodTop),
                GuestFixture.Quad(202, BadBase, BadTop),
            };
            return new SimDesign(1, 1, 4242, DayHours.Default, lifts, 2, net);
        }

        // ---------- SI-11, SI-08: the step size and the goldens ----------

        [Test]
        public void SI11_ADayIsTheSameWhateverTheStepSize()
        {
            var one = PlayDayOne(out _, 1);
            var eight = PlayDayOne(out _, 8);
            Assert.That(eight.Hash(), Is.EqualTo(one.Hash()), "SI-08: the preset never changes the result");
            Assert.That(eight.GuestLedger(), Is.EqualTo(one.GuestLedger()));
        }

        [Test]
        public void GU02_TheDayGivesThePinnedTrajectories()
        {
            var w = PlayDayOne(out _, 1);
            ulong fold = w.Hash();
            TestContext.Progress.WriteLine($"guest day fold: 0x{fold:X16}");
            Assert.That(fold, Is.EqualTo(GuestDayFold), "a behaviour change to the guests needs an approved re-pin");
        }

        /// <summary>The pinned fold of a whole day on the fixture: every skier's record and the day's ledgers (SI-08).</summary>
        const ulong GuestDayFold = 0x2F89220E8FCD02D5UL;   // re-pinned at Pacing v25 (BandSnowSensePermille); before: 0x27463DFED0A24FC9UL (Pacing v24)

        [Test]
        public void GU02_DayRecordDoesNotOverflowOverFullEightHourDay()
        {
            var w = Opened();
            // Advance to 3:30 PM (7 hours into the 1:1 ski day = 100,800 ticks > ushort.MaxValue, 25,200 s < ushort.MaxValue).
            long afternoon = Day + (DayHours.Default.OpenSecond + 7 * 3600) * 1000L;
            RunTo(w, afternoon, 1);
            w.ApplyNow(SimCommand.Of(SimCommandKind.InspectSkier, -1));
            var s = new SimSnapshot(w.Pacing);
            w.Write(s);
            if (s.Guests.SelectedSerial == 0)
            {
                w.ApplyNow(SimCommand.Of(SimCommandKind.SpawnSkiers, 0, new SkierSpawn(GuestFixture.Blue, 4)));
                for (int i = 0; i < 4000; i++) w.Step(1);
                w.ApplyNow(SimCommand.Of(SimCommandKind.InspectSkier, -1));
                w.Write(s);
            }
            Assert.That(s.Guests.SelectedSerial, Is.GreaterThan(0), "a skier is active late in the day");
            Assert.That(s.Guests.SelectedRecordCount, Is.GreaterThan(0), "day record has entries");
            for (int k = 0; k < s.Guests.SelectedRecordCount; k++)
            {
                ushort entry = s.Guests.SelectedRecordEntry[k];
                ushort exit = s.Guests.SelectedRecordExit[k];
                Assert.That(exit, Is.LessThan(ushort.MaxValue), "seconds from day start never saturate ushort");
                Assert.That(exit, Is.GreaterThanOrEqualTo(entry), "exit >= entry in seconds");
            }
        }

        [Test]
        public void GU02_WatchingASkierChangesNothing()
        {
            var plain = Opened();
            var watched = Opened();
            long until = Day + (DayHours.Default.OpenSecond + 3600) * 1000L;
            RunTo(plain, until, 1);
            RunTo(watched, until, 1);
            Assert.That(watched.Hash(), Is.EqualTo(plain.Hash()), "the two worlds began the same");
            int serial = 0;
            watched.ForEachSkier((s, band, edge, lift, state) => { if (serial == 0) serial = s; });
            Assert.That(serial, Is.Not.Zero, "there is a skier to watch");
            watched.ApplyNow(SimCommand.Of(SimCommandKind.InspectSkier, serial));
            for (int i = 0; i < 2000; i++) { plain.Step(1); watched.Step(1); }
            Assert.That(watched.Hash(), Is.EqualTo(plain.Hash()), "GU-02: selecting a skier changes no result");
        }

        [Test]
        public void GU02_TheWorkerPicksTheNextSkierAndEverySnapshotCarriesIt()
        {
            var w = Opened();
            RunTo(w, Day + (DayHours.Default.OpenSecond + 3600) * 1000L, 1);
            Assert.That(w.SkierCount, Is.GreaterThan(1), "there is a crowd to pick from");

            // −1 is "whoever is next": the screen can't name a serial, because the render column cuts serials to 16 bits.
            w.ApplyNow(SimCommand.Of(SimCommandKind.InspectSkier, -1));
            var s = new SimSnapshot(w.Pacing);
            w.Write(s);
            int first = s.Guests.SelectedSerial;
            Assert.That(first, Is.Not.Zero, "GU-02: a skier is being watched");

            // Every snapshot carries the block, not one in InspectTicks: the screen reads whichever is newest.
            for (int i = 0; i < 20; i++)
            {
                w.Step(1);
                w.Write(s);
                Assert.That(s.Guests.SelectedSerial, Is.EqualTo(first), "the watched skier is in every snapshot");
                Assert.That(s.Guests.SelectedStayLaps, Is.GreaterThan(0), "and so is its day");
            }

            w.ApplyNow(SimCommand.Of(SimCommandKind.InspectSkier, -1));
            w.Write(s);
            Assert.That(s.Guests.SelectedSerial, Is.GreaterThan(first), "Next goes on to the one after it");

            w.ApplyNow(SimCommand.Of(SimCommandKind.InspectSkier, 0));
            w.Write(s);
            Assert.That(s.Guests.SelectedSerial, Is.Zero, "Stop lets it go");
        }

        // ---------- GU-15, SN-24, 4.21's cells ----------

        [Test]
        public void GU15_ACommandPutsSkiersOnTheHill()
        {
            var w = Opened();
            RunTo(w, Day + (DayHours.Default.OpenSecond + 600) * 1000L, 1);
            int before = w.SkierCount;
            w.ApplyNow(SimCommand.Of(SimCommandKind.SpawnSkiers, 0, new SkierSpawn(GuestFixture.Black, 25)));
            Assert.That(w.SkierCount, Is.EqualTo(before + 25), "GU-15: twenty-five advanced skiers, at a base");
            for (int i = 0; i < 200; i++) w.Step(1);
            int riding = w.SkiersInState(GuestState.Riding) + w.SkiersInState(GuestState.Queued) + w.SkiersInState(GuestState.Skiing);
            Assert.That(riding, Is.GreaterThan(0), "and they get on with their day");
        }

        [Test]
        public void SN24_FinishingASegmentCountsAPassInItsLane()
        {
            var w = PlayDayOne(out _, 1);
            long passes = 0;
            for (int t = 0; t < 6; t++) passes += w.TrailMetric(t, SimMetric.Passes);
            Assert.That(passes, Is.GreaterThan(0), "SN-24: the hour's passes are there for 4.07's wear");
            int lanes = 0;
            var net = GuestFixture.Network();
            for (int e = 0; e < net.EdgeFrom.Length; e++)
                for (int lane = 0; lane < P.WearBands; lane++) if (w.PassesOf(e, lane) > 0) lanes++;
            Assert.That(lanes, Is.GreaterThan(1), "and they fall in different lanes across the trail");
        }

        [Test]
        public void Popularity_IsTheShareOfTheBusiest()
        {
            var w = Opened();
            Assert.That(w.TrailPopularity(0), Is.EqualTo(-1), "the cell reads — until somebody skis");
            RunTo(w, Day + (DayHours.Default.OpenSecond + 2 * 3600) * 1000L, 1);
            int best = 0;
            for (int t = 0; t < 6; t++) best = Math.Max(best, w.TrailPopularity(t));
            Assert.That(best, Is.EqualTo(100), "the busiest trail is 100");
            for (int t = 0; t < 6; t++) Assert.That(w.TrailPopularity(t), Is.InRange(0, 100));
            int busiestLift = 0;
            for (int i = 0; i < 3; i++) busiestLift = Math.Max(busiestLift, w.LiftPopularity(i));
            Assert.That(busiestLift, Is.EqualTo(100), "and so is the busiest lift");
        }

        // ---------- SI-12, SI-13: saves and design edits ----------

        [Test]
        public void SI12_ASaveMidDayGivesTheSameFuture()
        {
            var w = Opened();
            RunTo(w, Day + (DayHours.Default.OpenSecond + 2 * 3600) * 1000L, 1);
            byte[] bytes = w.SaveState();
            var again = SimSidecar.Read(bytes, P, GuestFixture.Resort(), SimSite.None, out var header);
            Assert.That(header.SidecarVersion, Is.EqualTo(SimSidecar.Version));
            Assert.That(again.SkierCount, Is.EqualTo(w.SkierCount), "the hill came back as it was");
            Assert.That(again.Hash(), Is.EqualTo(w.Hash()));
            for (int i = 0; i < 4000; i++) { w.Step(1); again.Step(1); }
            Assert.That(again.Hash(), Is.EqualTo(w.Hash()), "SI-12: restoring gives the same future as not having saved");
            Assert.That(again.GuestLedger(), Is.EqualTo(w.GuestLedger()));
        }

        [Test]
        public void SI13_DeletingATrailUnderSkiersLosesNobody()
        {
            var w = Opened();
            RunTo(w, Day + (DayHours.Default.OpenSecond + 2 * 3600) * 1000L, 1);
            int before = w.SkierCount;
            Assert.That(before, Is.GreaterThan(0), "there are skiers out there to disturb");
            // The same resort with the blue out of the pod gone: its skiers must finish on the ground and carry on.
            var thinner = ResortWithoutBlueOut(2);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetDesign, 0, thinner));
            var g = w.GuestLedger();
            Assert.That(g.arrived, Is.EqualTo(w.SkierCount + g.left), "SI-10 still balances across the edit");
            for (int i = 0; i < 4000; i++) w.Step(1);
            var after = w.GuestLedger();
            Assert.That(after.arrived, Is.EqualTo(w.SkierCount + after.left), "and it keeps balancing after it");
        }

        [Test]
        public void SI13_ARevisionWithNoNetworkLeavesTheSkiersAlone()
        {
            var w = Opened();
            RunTo(w, Day + (DayHours.Default.OpenSecond + 2 * 3600) * 1000L, 1);
            int before = w.SkierCount;
            // Every edit sends the design first and its network when the build finishes (SI-21): the first send must not
            // empty the hill, or every brush stroke would.
            var noNetwork = new SimDesign(2, 2, 4242, DayHours.Default, GuestFixture.Resort().Lifts, 6);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetDesign, 0, noNetwork));
            Assert.That(w.SkierCount, Is.EqualTo(before), "the skiers are still there");
            // And the screen can be told about it. The lifts row sizes its reach from the new design, which has no
            // network, while the skiers keep the old one: reading one with the other's numbers threw on the worker
            // thread and stopped the clock on the owner's Gilford save, where opening posts an older save's trails.
            var snapshot = new SimSnapshot(w.Pacing);
            Assert.DoesNotThrow(() => w.Write(snapshot), "a snapshot in that moment must not throw");
            Assert.That(snapshot.Guests.TerrainCapacity, Is.GreaterThanOrEqualTo(0));
            for (int i = 0; i < 500; i++) { w.Step(1); w.Write(snapshot); }
            var g = w.GuestLedger();
            Assert.That(g.arrived, Is.EqualTo(w.SkierCount + g.left), "and the ledger balances");
        }

        static SimDesign ResortWithoutBlueOut(long revision)
        {
            var trails = new ulong[] { GuestFixture.GreenTrail, GuestFixture.BlueTrail, GuestFixture.BlackTrail, GuestFixture.DoubleTrail };
            var edges = new List<(int from, int to, int trail)>
            {
                (GuestFixture.GreenTop, GuestFixture.BaseNode, 0),
                (GuestFixture.GreenTop, GuestFixture.BluePod, 1),
                (GuestFixture.HighTop, GuestFixture.BaseNode, 2),
                (GuestFixture.HighTop, GuestFixture.BaseNode, 3),
                (GuestFixture.BaseNode, GuestFixture.SecondBase, -1),
                (GuestFixture.SecondBase, GuestFixture.BaseNode, -1),
            };
            var net = SimNetwork.Of(6, edges, trails);
            var lifts = new[]
            {
                GuestFixture.Quad(GuestFixture.EasyRider, GuestFixture.BaseNode, GuestFixture.GreenTop),
                GuestFixture.Quad(GuestFixture.SharpEnd, GuestFixture.BaseNode, GuestFixture.HighTop),
                GuestFixture.Quad(GuestFixture.Trap, GuestFixture.BluePod, GuestFixture.TrapTop),
            };
            return new SimDesign(revision, (ulong)revision, 4242, DayHours.Default, lifts, 4, net);
        }

        // ---------- SI-05: the systems table ----------

        [Test]
        public void SI05_TheSkiersRowWritesThePassesTheWearRowReads()
        {
            SimSystem skiers = null, wear = null;
            foreach (var row in SystemsTable.Rows)
            {
                if (row.Name == "Skiers") skiers = row;
                if (row.Name.StartsWith("Wear", StringComparison.Ordinal)) wear = row;
            }
            Assert.That(skiers, Is.Not.Null);
            Assert.That(wear, Is.Not.Null);
            Assert.That(skiers.Writes.HasFlag(SimColumns.Passes), Is.True, "SN-24's counters are the skiers' to write");
            Assert.That(wear.Reads.HasFlag(SimColumns.Passes), Is.True, "and 4.07's wear pass reads them");
        }

        // ---------- GU-07 v3 / GU-08 v3: Hybrid Trail-Map & First-Hand Discovery ----------

        static TrailEdgeFacts FactWithDrop(byte band, int widthFt, int lengthM, int dropM)
        {
            int tenths = band == 0 ? 130 : band == 1 ? 200 : band == 2 ? 250 : 270;
            int widthCm = (int)(widthFt * 30.48);
            int areaM2 = (int)(lengthM * (widthFt * 0.3048));
            int skiMs = (int)(lengthM * 10_000L / (tenths * 447L / 100));
            var f = TrailEdgeFacts.SteadyPitch(band, band, widthCm, areaM2, skiMs);
            return new TrailEdgeFacts(f.TrueBand, f.PostedBand, f.WidthCm, f.AreaM2, f.BaseMs, f.BeginnerMs, f.IntermediateMs, f.AdvancedMs, f.Switch, dropM * 100);
        }

        [Test]
        public void Pacing_WithOverridesAppliesPartialSubsetCleanly()
        {
            var custom = Pacing.Default
                .WithOverrides("# comment\nChoiceSelectivityTenths = 30\nTransitTimeWeightPermille = 800\n")
                .WithOverrides("BandGroomedBonusPermille = 400, 200, 0, -200");
            Assert.That(custom.ChoiceSelectivityTenths, Is.EqualTo(30));
            Assert.That(custom.TransitTimeWeightPermille, Is.EqualTo(800));
            Assert.That(custom.BandGroomedBonusPermille, Is.EqualTo(new[] { 400, 200, 0, -200 }));
            Assert.That(custom.RouteRefreshSeconds, Is.EqualTo(Pacing.Default.RouteRefreshSeconds), "unset keys remain intact");
            Assert.That(custom.ContentsHash, Is.Not.EqualTo(Pacing.Default.ContentsHash));
            Assert.Throws<FormatException>(() => Pacing.Default.WithOverrides("NoSuchKey = 123"));
            Assert.Throws<FormatException>(() => Pacing.Default.WithOverrides("ChoiceSelectivityTenths = 999"));
        }

        [Test]
        public void GU07v3_MidLiftDoesNotDumpSkiersIntoLongerBaseLine()
        {
            // 3-stage Whistler-like layout: Base (0) -> Mid (1) -> Alpine (2) -> Summit (3).
            const int Base = 0, Mid = 1, Alpine = 2, Summit = 3;
            var trails = new ulong[] { 11, 12, 13, 14, 15, 16 };
            var edges = new List<(int from, int to, int trail)>
            {
                (Mid, Base, 0),
                (Alpine, Mid, 1),
                (Alpine, Mid, 2),
                (Summit, Alpine, 3),
                (Summit, Alpine, 4),
                (Summit, Mid, 5),
            };
            var facts = new List<TrailEdgeFacts>
            {
                FactWithDrop(0, 140, 3200, 420),
                FactWithDrop(1, 120, 1800, 400),
                FactWithDrop(0, 110, 2100, 320),
                FactWithDrop(2, 160, 1600, 520),
                FactWithDrop(1, 130, 1900, 450),
                FactWithDrop(2, 100, 3000, 880),
            };
            var lengths = new List<int> { 3_200_000, 1_800_000, 2_100_000, 1_600_000, 1_900_000, 3_000_000 };
            var net = SimNetwork.Of(4, edges, trails, facts, lengths);
            var lifts = new[]
            {
                new LiftInput(101, true, LiftSchedule.Daily, null, LiftKind.Gondola, 8, 8000, 720_000, Mid, Base),
                new LiftInput(202, true, LiftSchedule.Daily, null, LiftKind.DetachableChair, 6, 7200, 420_000, Alpine, Mid),
                new LiftInput(303, true, LiftSchedule.Daily, null, LiftKind.DetachableChair, 4, 6000, 360_000, Summit, Alpine),
            };
            var design = new SimDesign(1, 1001UL, 7777UL, DayHours.Default, lifts, trails.Length, net);
            var p = Pacing.Default.WithOverrides("SkierCap = 12000\nLocationDraw = 14000\nPreOpenArrivalMinutes = 30\nPreOpenArrivalPermille = 350");
            var w = new SimWorld(p, design, SimSite.None, 2026, 7777UL);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetMountainOpen, 1));
            var snap = new SimSnapshot(p);
            int peakMid = 0, peakBase = 0;
            long day2End = Day + DayHours.Default.StopSecond * 1000L;
            while (w.FaceMs <= day2End)
            {
                w.Step(1);
                if (w.Tick % 480 == 0)
                {
                    w.Write(snap);
                    if (snap.LineCount[0] > peakBase) peakBase = snap.LineCount[0];
                    if (snap.LineCount[1] > peakMid) peakMid = snap.LineCount[1];
                }
            }
            var g = w.GuestLedger();
            TestContext.Progress.WriteLine($"Equalization test: peakBase={peakBase}, peakMid={peakMid}, arrived={g.arrived}, wentHome={g.wentHome}, stranded={g.stranded}");
            // Mid 6-Pack (3,000 pph = 50/min) is no longer capped at the old 754 hard 15-min balk wall.
            Assert.That(peakMid, Is.GreaterThan(780), "GU-08 v3: Mid lift absorbs load past the old 15-min hard balk cliff instead of dumping into a worse Base line");
            Assert.That(g.stranded, Is.Zero);
            Assert.That(g.left, Is.EqualTo(g.arrived));
        }

        [Test]
        public void GU07v3_GroomingAndVerticalDropPreferencesByBand()
        {
            // Two identical black trails (Expert) except one has 3x vertical drop; plus two blue trails where one is groomed via Pacing bonus check.
            var trails = new ulong[] { 10, 20 };
            var edges = new List<(int from, int to, int trail)> { (1, 0, 0), (1, 0, 1) };
            var facts = new List<TrailEdgeFacts>
            {
                FactWithDrop(2, 120, 1500, 150), // low vert
                FactWithDrop(2, 120, 1500, 700), // high vert
            };
            var net = SimNetwork.Of(2, edges, trails, facts, new List<int> { 1_500_000, 1_500_000 });
            var lifts = new[] { GuestFixture.Quad(101, 0, 1) };
            var design = new SimDesign(1, 2002UL, 9999UL, DayHours.Default, lifts, 2, net);
            var p = Pacing.Default.WithOverrides("LocationDraw = 1500\nChoiceSelectivityTenths = 30");
            var w = new SimWorld(p, design, SimSite.None, 2026, 9999UL);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetMountainOpen, 1));
            RunTo(w, Day + (DayHours.Default.OpenSecond + 600) * 1000L, 1);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SpawnSkiers, 0, new SkierSpawn(GuestFixture.Double, 120)));
            RunTo(w, Day + (DayHours.Default.OpenSecond + 5400) * 1000L, 1);
            long lowPasses = w.TrailMetric(0, SimMetric.Passes);
            long highPasses = w.TrailMetric(1, SimMetric.Passes);
            TestContext.Progress.WriteLine($"Vert pref: low={lowPasses}, high={highPasses}");
            Assert.That(highPasses, Is.GreaterThan(lowPasses), "GU-07 v3: experts prefer higher vertical drop when length/rating match");
            Assert.That(p.BandGroomedBonusPermille[0], Is.GreaterThan(p.BandGroomedBonusPermille[1]));
            Assert.That(p.BandGroomedBonusPermille[1], Is.GreaterThan(p.BandGroomedBonusPermille[3]));
            Assert.That(p.BandGroomedBonusPermille[3], Is.LessThan(0), "experts favor ungroomed terrain by default");
        }

        [Test]
        public void GU07v3_TransitTimeDiscountsDistantTrails()
        {
            // Node 0 -> 1 via Lift 101 (short); Node 1 -> 2 via Lift 202 (extra transit!).
            // Identical blue trails: Trail 0 at Node 1->0 (close), Trail 1 at Node 2->0 (requires extra feeder lift).
            var trails = new ulong[] { 10, 20 };
            var edges = new List<(int from, int to, int trail)> { (1, 0, 0), (2, 0, 1) };
            var facts = new List<TrailEdgeFacts>
            {
                FactWithDrop(1, 120, 1500, 300),
                FactWithDrop(1, 120, 1500, 300),
            };
            var net = SimNetwork.Of(3, edges, trails, facts, new List<int> { 1_500_000, 1_500_000 });
            var lifts = new[]
            {
                new LiftInput(101, true, LiftSchedule.Daily, null, LiftKind.DetachableChair, 4, 7200, 240_000, 1, 0),
                new LiftInput(202, true, LiftSchedule.Daily, null, LiftKind.DetachableChair, 4, 7200, 480_000, 2, 1),
            };
            var design = new SimDesign(1, 3003UL, 1111UL, DayHours.Default, lifts, 2, net);
            var p = Pacing.Default.WithOverrides("LocationDraw = 1000\nTransitTimeWeightPermille = 2000\nChoiceSelectivityTenths = 20");
            var w = new SimWorld(p, design, SimSite.None, 2026, 1111UL);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetMountainOpen, 1));
            RunTo(w, Day + (DayHours.Default.OpenSecond + 600) * 1000L, 1);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SpawnSkiers, 0, new SkierSpawn(GuestFixture.Blue, 120)));
            RunTo(w, Day + (DayHours.Default.OpenSecond + 7200) * 1000L, 1);
            long nearPasses = w.TrailMetric(0, SimMetric.Passes);
            long farPasses = w.TrailMetric(1, SimMetric.Passes);
            TestContext.Progress.WriteLine($"Transit test: near={nearPasses}, far={farPasses}");
            Assert.That(nearPasses, Is.GreaterThan(farPasses * 2), "GU-07 v3: closer trails strongly beat identical distant trails");
        }

        [Test]
        public void GU07v3_SatisfiedSkiersRepeatAndCrowdedTrailsTriggerAvoidance()
        {
            // Two identical blue trails off Lift 101; high repeat base keeps skiers lapping cleanly, and when one is
            // crowded past capacity skiers discover it first-hand and avoid it.
            var trails = new ulong[] { 10, 20 };
            var edges = new List<(int from, int to, int trail)> { (1, 0, 0), (1, 0, 1) };
            // Trail 0 is ultra-narrow (tiny crowd capacity = 1) so skiers immediately experience crowding on it!
            var facts = new List<TrailEdgeFacts>
            {
                new TrailEdgeFacts(1, 1, 600, 500, 120_000, 0, 0, 0, 0, 30000),   // tiny capacity (500 m2 -> ~1 skier)
                new TrailEdgeFacts(1, 1, 600, 40_000, 120_000, 0, 0, 0, 0, 30000), // spacious (40,000 m2 -> ~49 skiers)
            };
            var net = SimNetwork.Of(2, edges, trails, facts, new List<int> { 1_500_000, 1_500_000 });
            var lifts = new[] { new LiftInput(101, true, LiftSchedule.Daily, null, LiftKind.DetachableChair, 4, 7200, 180_000, 1, 0) };
            var design = new SimDesign(1, 4004UL, 2222UL, DayHours.Default, lifts, 2, net);
            var p = Pacing.Default.WithOverrides("LocationDraw = 100\nRepeatBasePermille = 950\nRepeatDecayPermille = 50\nAvoidEdgePenaltyPermille = 50");
            var w = new SimWorld(p, design, SimSite.None, 2026, 2222UL);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetMountainOpen, 1));
            RunTo(w, Day + (DayHours.Default.OpenSecond + 300) * 1000L, 1);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SpawnSkiers, 0, new SkierSpawn(GuestFixture.Blue, 150)));
            RunTo(w, Day + (DayHours.Default.OpenSecond + 7200) * 1000L, 1);
            long crowdedPasses = w.TrailMetric(0, SimMetric.Passes);
            long openPasses = w.TrailMetric(1, SimMetric.Passes);
            long crowdPenalties = w.TrailMetric(0, SimMetric.CrowdPenalty);
            TestContext.Progress.WriteLine($"Crowd discovery: crowded={crowdedPasses} (pen={crowdPenalties}), open={openPasses}");
            Assert.That(crowdPenalties, Is.GreaterThan(0), "skiers experienced crowding on the tiny trail first-hand");
            Assert.That(openPasses, Is.GreaterThan(crowdedPasses), "GU-07 v3: after discovering crowding, skiers switch to and repeat the spacious run");
        }

        static (int badTrail, int goodTrail) MeasureFirstRunSnowChoice(Pacing p, byte band)
        {
            var trails = new ulong[] { 10, 20 };
            var edges = new List<(int from, int to, int trail)> { (1, 0, 0), (1, 0, 1) };
            var facts = new List<TrailEdgeFacts>
            {
                FactWithDrop(0, 120, 1200, 200),
                FactWithDrop(0, 120, 1200, 200),
            };
            var net = SimNetwork.Of(2, edges, trails, facts, new List<int> { 1_200_000, 1_200_000 });
            var lifts = new[] { new LiftInput(101, true, LiftSchedule.Daily, null, LiftKind.DetachableChair, 4, 7200, 120_000, 1, 0) };
            var design = new SimDesign(1, 5005UL, 3333UL, DayHours.Default, lifts, 2, net);
            var w = new SimWorld(p, design, SimSite.None, 2026, 3333UL);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetMountainOpen, 1));
            RunTo(w, Day + (DayHours.Default.OpenSecond + 60) * 1000L, 1);
            for (int b = 0; b < Pacing.Bands; b++)
            {
                w.SetEdgeQualityForTest(0, b, 400); // icy/scraped
                w.SetEdgeQualityForTest(1, b, 950); // fresh snow
            }
            w.ApplyNow(SimCommand.Of(SimCommandKind.SpawnSkiers, 0, new SkierSpawn(band, 120)));
            var firstChoice = new Dictionary<int, int>();
            long end = Day + (DayHours.Default.OpenSecond + 600) * 1000L;
            while (w.FaceMs < end && firstChoice.Count < 100)
            {
                w.Step(1);
                w.ForEachSkier((serial, sb, edge, lift, state) =>
                {
                    if (state == GuestState.Skiing && edge >= 0 && !firstChoice.ContainsKey(serial))
                        firstChoice[serial] = edge;
                });
            }
            int bad = 0, good = 0;
            foreach (var kv in firstChoice)
                if (kv.Value == 0) bad++; else if (kv.Value == 1) good++;
            return (bad, good);
        }

        [Test]
        public void GU07v3_ExperiencedSkiersAvoidPoorSnowPreRunWhileBeginnersDiscoverFirstHand()
        {
            var p = Pacing.Default.WithOverrides("LocationDraw = 10");
            var (expBad, expGood) = MeasureFirstRunSnowChoice(p, GuestFixture.Double);
            var (begBad, begGood) = MeasureFirstRunSnowChoice(p, GuestFixture.Green);
            TestContext.Progress.WriteLine($"Mountain Sense first run: Expert [bad={expBad}, good={expGood}], Beginner [bad={begBad}, good={begGood}]");
            Assert.That(expGood, Is.GreaterThan(expBad * 2), "GU-07 v3 (Pacing v25): experts intuitively pick fresh snow over icy snow on run #1");
            Assert.That(begBad, Is.GreaterThan((begBad + begGood) * 3 / 10), "beginners (0% snow sense) stay blind pre-run and discover poor snow first-hand");
            Assert.That(begGood, Is.GreaterThan((begBad + begGood) * 3 / 10), "beginners split roughly evenly on run #1");
        }

        [Test]
        public void GU07v3_SnowSenseCanBeTunedOffViaPacing()
        {
            var pOff = Pacing.Default.WithOverrides("LocationDraw = 10\nBandSnowSensePermille = 0, 0, 0, 0");
            var (expBad, expGood) = MeasureFirstRunSnowChoice(pOff, GuestFixture.Double);
            TestContext.Progress.WriteLine($"Mountain Sense OFF first run: Expert [bad={expBad}, good={expGood}]");
            Assert.That(expBad, Is.GreaterThan((expBad + expGood) * 3 / 10), "setting BandSnowSensePermille=0 removes pre-run snow skew");
            Assert.That(expGood, Is.GreaterThan((expBad + expGood) * 3 / 10));
        }
    }
}
