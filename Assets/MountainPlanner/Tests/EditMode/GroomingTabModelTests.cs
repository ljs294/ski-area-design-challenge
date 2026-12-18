using System.Collections.Generic;
using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Simulation;
using MountainPlanner.UI.Hud;
using NUnit.Framework;

namespace MountainPlanner.Tests
{
    /// <summary>Task 4.25 PR B: Analysis › Grooming's view model from a hand-filled <see cref="GroomView"/>.</summary>
    public sealed class GroomingTabModelTests
    {
        // Tonight: swing 5 PM–10 PM, night to 7:30 AM; two Skogkatt 800 W groomers (1 and 2), both crewed swing and night.
        const int Day = 3, Zero = Day * 1440 + 17 * 60;

        static readonly string[] Names = { "Alpha", "Bravo", "Charlie", "Delta", "Echo", "Fox" };

        static List<GroomTrailInfo> Trails() => Names.Select((n, i) => new GroomTrailInfo
        {
            Id = (ulong)(100 + i), Name = n, Symbol = "●", Priority = GroomPriority.Normal,
            Setting = n == "Delta" ? GroomSetting.Never : GroomSetting.Autopilot,
        }).ToList();

        static readonly List<int> RowOfK = new List<int> { 0, 1, 2, 3, 4, 5 };

        static GroomView Night(int groomers = 2)
        {
            var v = new GroomView(8)
            {
                Live = true, NightDay = Day, SwingStartAbsMin = Zero, SwingEndAbsMin = Zero + 300, NightEndAbsMin = Zero + 870,
                CrewsSwing = groomers, CrewsNight = groomers, CostUsd = 1234, ShortMinutes = 210, WantMinutes = 600, GroomerCount = groomers,
            };
            for (int g = 0; g < groomers; g++)
            {
                v.Number[g] = g + 1; v.Model[g] = GroomerModel.S800W; v.Drive[g] = GroomerDrive.Diesel; v.Shifts[g] = 3; v.SeasonMinutes[g] = 600;
            }
            for (int k = 0; k < 6; k++) { v.StartMin[k] = -1; v.EndMin[k] = -1; v.Lane[k] = GroomView.PackLane(-1, 0, 0, -1); }
            // Alpha: tilled on Groomer 2 from 5 PM for two hours.
            Set(v, 0, GroomRowState.Planned, GroomJob.Till, 2, 0, 120, 120);
            // Bravo: not reached (90 minutes no one has).
            Set(v, 1, GroomRowState.NotReached, GroomJob.Till, 0, -1, -1, 90);
            // Charlie: Groomer 1 starts it late and runs out of hours 50 minutes short.
            Set(v, 2, GroomRowState.Partial, GroomJob.Till, 1, 800, -1, 120);
            Set(v, 3, GroomRowState.Never, GroomJob.None, 0, -1, -1, 0);
            Set(v, 4, GroomRowState.TooBare, GroomJob.None, 0, -1, -1, 0);
            Set(v, 5, GroomRowState.PowderHeld, GroomJob.None, 0, -1, -1, 0);
            v.WarningCount = 2;
            v.WarningKind[0] = GroomWarningKind.TooBare; v.WarningTrail[0] = 4;
            v.WarningKind[1] = GroomWarningKind.PowderHeld; v.WarningTrail[1] = 5;
            return v;
        }

        static void Set(GroomView v, int k, GroomRowState s, GroomJob job, int groomer, int start, int end, int need)
        {
            v.State[k] = s; v.Job[k] = job; v.Groomer[k] = (byte)groomer; v.StartMin[k] = (short)start; v.EndMin[k] = (short)end; v.NeedMin[k] = (short)need;
        }

        static GroomingTabModel Build(GroomView v, ICollection<string> dismissed = null, bool lastNight = false) =>
            GroomingTabModel.Build(v, 6, Trails(), RowOfK, GroomCrews.AllAuto, dismissed ?? new HashSet<string>(), lastNight, 18 * 3600);

        static void Offer(GroomView v, int k, PushLevel level, int minutes, int line)
        {
            v.PushTime[k * 3 + (int)level] = GroomView.PackPushMinutes(minutes);
            v.PushLine[k * 3 + (int)level] = (byte)line;
        }

        [Test]
        public void ATrailWithDeepSnowOffersThreeLevelsAndHighWaitsForSnow()
        {
            // Task 4.37 (SN-22 v7): Light and Medium are taken on a thin run and say what they leave; High needs more snow.
            var v = Night();
            Set(v, 5, GroomRowState.None, GroomJob.None, 0, -1, -1, 0);
            v.WarningCount = 1;   // Echo's "too bare" stays
            foreach (int k in new[] { 4, 5 })
            {
                Offer(v, k, PushLevel.Light, 150, 45);
                Offer(v, k, PushLevel.Medium, 240, 55);
                Offer(v, k, PushLevel.High, 570, 55);
            }
            var m = Build(v);
            var fox = m.RowOf(105);
            Assert.That(fox.CanPush, Is.True);
            Assert.That(fox.InPush, Is.False);
            Assert.That(fox.PushRefused(PushLevel.Light), Is.False);
            Assert.That(fox.PushRefused(PushLevel.High), Is.True);
            Assert.That(fox.PushSide(PushLevel.Light), Is.EqualTo("~2.5 h"));
            Assert.That(fox.PushSide(PushLevel.Medium), Is.EqualTo("~4 h"));
            Assert.That(fox.PushSide(PushLevel.High), Is.EqualTo("needs more snow"));
            Assert.That(fox.PushNote(PushLevel.Light), Is.EqualTo("Smooths the piles where they are. Leaves a line down 45 % of the run: the rest stays as it is."));
            Assert.That(fox.PushNote(PushLevel.High), Is.EqualTo("Hauls snow the length of the run"));
            Assert.That(fox.What, Is.EqualTo("Deep snow · 2.5–4 h"));
            Assert.That(fox.CardLine, Does.EndWith("It has deep snow in piles: a push takes 2.5 to 4 h by level; the trail is closed until it is done."));
            var need = m.Needs.Single(x => x.Row == 104);
            Assert.That(need.Fix, Is.EqualTo(GroomFix.ChoosePush));
            Assert.That(need.FixLabel, Is.EqualTo("Choose a push"));
            Assert.That(need.Why, Is.EqualTo("Too thin to till. A push takes 2.5 to 4 h by level; the trail is closed until it is done."));
            // With enough snow for a line down the whole run, High is offered and says so.
            Offer(v, 5, PushLevel.High, 540, 100);
            fox = Build(v).RowOf(105);
            Assert.That(fox.PushSide(PushLevel.High), Is.EqualTo("~9 h"));
            Assert.That(fox.PushNote(PushLevel.High), Is.EqualTo("Hauls snow the length of the run. Leaves the whole run at an even depth."));
            Assert.That(fox.What, Is.EqualTo("Deep snow · 2.5–9 h"));
        }

        [Test]
        public void ATrailInPushReadsClosedWithItsLevelAndWhatItLeaves()
        {
            var v = Night();
            long before = GroomingTabModel.Signature(v, 6);
            v.Push[0] = GroomView.PackPush(true, PushLevel.Medium, false);
            Offer(v, 0, PushLevel.Medium, 270, 60);
            Assert.That(GroomingTabModel.Signature(v, 6), Is.Not.EqualTo(before));   // the tab redraws when a push starts
            var m = Build(v);
            var alpha = m.RowOf(100);
            Assert.That(alpha.InPush, Is.True);
            Assert.That(alpha.Level, Is.EqualTo(PushLevel.Medium));
            Assert.That(alpha.PushCell, Is.EqualTo("Closed · Medium"));
            Assert.That(alpha.PushRefused(PushLevel.Medium), Is.False);
            Assert.That(alpha.CardLine, Is.EqualTo("Closed to guests while it is pushed. Medium push: about 4.5 h left, leaves a line down 60 % of the run: the rest stays as it is. Then it goes back to Auto."));
            Assert.That(m.Needs.Any(x => x.Row == 100), Is.False);
        }

        [Test]
        public void APushNobodyCanWorkIsFirstInNeedsYou()
        {
            // Review round 2, R2-G2: closed and waiting with no crew must say so.
            var v = Night();
            v.Push[5] = GroomView.PackPush(true, PushLevel.High, false, true);
            Offer(v, 5, PushLevel.High, 720, 100);
            var m = Build(v);
            Assert.That(m.Needs[0].Row, Is.EqualTo(105UL));
            Assert.That(m.Needs[0].Severity, Is.EqualTo(GroomSeverity.Bad));
            Assert.That(m.Needs[0].Why, Is.EqualTo("In Push and closed, but nobody can work it: no crew is set on any shift."));
            Assert.That(m.Needs[0].Fix, Is.EqualTo(GroomFix.Equip));
            Assert.That(m.RowOf(105).What, Is.EqualTo("No crew"));
            Assert.That(m.RowOf(105).WhatSeverity, Is.EqualTo(GroomSeverity.Bad));
        }

        [Test]
        public void LastNightListsWhatTheNightGroomedNotTonightsPlan()
        {
            var v = Night();
            for (int k = 0; k < 6; k++) { v.State[k] = GroomRowState.None; v.Job[k] = GroomJob.None; }
            v.WarningCount = 0;
            v.LastState[3] = GroomRowState.Done;   // Delta was groomed last night; nothing is planned tonight
            var m = Build(v, lastNight: true);
            Assert.That(m.RowsFor(GroomFilter.Tonight).Select(r => r.Name), Is.EqualTo(new[] { "Delta" }));
            Assert.That(Build(v).RowsFor(GroomFilter.Tonight), Is.Empty);
        }

        [Test]
        public void ARunWorkedInTwoPiecesIsTwoBlocksAndItsHoursAddUp()
        {
            // owner 2026-11-21 capture: Village Way on the swing and the night with Sunny Side between showed 19.8 h on a 14.5 h night
            var v = Night();
            Set(v, 0, GroomRowState.Partial, GroomJob.Till, 2, 0, 800, 300);   // Alpha: first piece 0..180, second 620..740
            Set(v, 2, GroomRowState.Planned, GroomJob.Till, 2, 180, 600, 420); // Charlie between them
            v.TransitCount = 3;
            v.TransitLane[0] = 1; v.TransitTrail[0] = 0; v.TransitFrom[0] = 0; v.TransitTo[0] = 180;
            v.TransitLane[1] = 1; v.TransitTrail[1] = 2; v.TransitFrom[1] = 180; v.TransitTo[1] = 600;
            v.TransitLane[2] = 1; v.TransitTrail[2] = 0; v.TransitFrom[2] = 620; v.TransitTo[2] = 740;
            var lane = Build(v).Lanes[1];
            Assert.That(lane.Blocks.Count(b => b.Name == "Alpha"), Is.EqualTo(2));
            Assert.That(lane.Hours, Is.EqualTo(GroomingTabModel.H(180 + 420 + 120) + " of 14.5 h"));   // its work of its own hours
        }

        [Test]
        public void NeedsYouComeWorstFirst()
        {
            var m = Build(Night());
            Assert.That(m.Needs.Select(n => n.Name), Is.EqualTo(new[] { "Bravo", "Charlie", "Echo", "Fox" }));
            Assert.That(m.Needs[0].Severity, Is.EqualTo(GroomSeverity.Bad));
            Assert.That(m.Needs[0].Fix, Is.EqualTo(GroomFix.Buy));
            Assert.That(m.Needs[0].Dismissable, Is.False);
            Assert.That(m.Needs[2].FixLabel, Is.Null);   // task 4.37: too thin and no deep snow to push: it needs more snow
            Assert.That(m.Needs[2].Why, Is.EqualTo("Too thin to till, and no deep snow to push: it needs more snow."));
            Assert.That(m.Needs[3].FixLabel, Is.EqualTo("Groom it tonight"));
            Assert.That(m.Needs.Select(n => n.Number), Is.EqualTo(new[] { 1, 2, 3, 4 }));
            Assert.That(m.Lead, Is.EqualTo("4 need you"));
        }

        [Test]
        public void DismissedWarningsStayAwayForTheSession()
        {
            var first = Build(Night());
            var fox = first.Needs.Single(n => n.Name == "Fox");
            var m = Build(Night(), new HashSet<string> { fox.Key });
            Assert.That(m.Needs.Select(n => n.Name), Is.EqualTo(new[] { "Bravo", "Charlie", "Echo" }));
            Assert.That(m.Lead, Is.EqualTo("3 need you"));
        }

        [Test]
        public void FiltersAndRowOrder()
        {
            var m = Build(Night());
            Assert.That(m.Rows.Select(r => r.Name), Is.EqualTo(new[] { "Bravo", "Charlie", "Echo", "Fox", "Alpha", "Delta" }));
            Assert.That(m.RowsFor(GroomFilter.Tonight).Select(r => r.Name), Is.EqualTo(new[] { "Bravo", "Charlie", "Echo", "Fox", "Alpha" }));
            Assert.That(m.RowsFor(GroomFilter.Needs).Count, Is.EqualTo(4));
            Assert.That(m.RowsFor(GroomFilter.Never).Select(r => r.Name), Is.EqualTo(new[] { "Delta" }));
            Assert.That(m.RowsFor(GroomFilter.All).Count, Is.EqualTo(6));
            Assert.That(m.CountFor(GroomFilter.Tonight), Is.EqualTo(5));
            Assert.That(m.CountFor(GroomFilter.Never), Is.EqualTo(1));
        }

        [Test]
        public void HeaderAndRowWords()
        {
            var m = Build(Night());
            Assert.That(m.Header, Is.EqualTo("Tonight · 5 PM–7:30 AM · 2 groomers out"));
            Assert.That(m.HeaderShort, Is.EqualTo(""));   // round 3: the hours and the cost are on the budget line
            var alpha = m.RowOf(100);
            Assert.That(alpha.What, Is.EqualTo("Till · G2 swing"));
            Assert.That(alpha.Hours, Is.EqualTo("2.0"));
            Assert.That(alpha.CardLine, Is.EqualTo("Not groomed yet · tonight on Groomer 2"));
            Assert.That(m.RowOf(101).What, Is.EqualTo("No equipment available"));   // owner 2026-11-21: generic
            Assert.That(m.RowOf(101).WhatSeverity, Is.EqualTo(GroomSeverity.Bad));
            Assert.That(m.RowOf(102).What, Is.EqualTo("Short by 0.8 h"));
            Assert.That(m.RowOf(103).What, Is.EqualTo("Never groomed"));
            Assert.That(m.RowOf(104).CanPush, Is.False);   // task 4.37: no deep snow read, so nothing to push
            Assert.That(m.EquipLead, Is.EqualTo("Maker: Skogkatt · 2 groomers"));
            Assert.That(m.Fleet[0].Model, Is.EqualTo("Skogkatt 800 W, diesel"));
            Assert.That(m.TotalCost, Is.EqualTo("$1,230"));
        }

        [Test]
        public void TheBudgetLineIsThePlansHoursWithDrivingOfTheCrews()
        {
            // owner 2026-11-21: you pick a plan and clearly see the budget; the hours count driving
            var v = Night();
            v.PlanMin[3] = 120; v.TransitMin[3] = 30; v.PlanMin[1] = 70;   // G2 swing grooms 2 h and drives 0.5 h, G1 night 70 min
            var m = Build(v);
            Assert.That(m.BudgetShown, Is.True);
            Assert.That((m.UsedMin, m.GroomMin, m.DriveMin, m.CrewedMin), Is.EqualTo((220, 190, 30, 2 * (300 + 570))));
            Assert.That((m.WorkMin, m.ShortMin), Is.EqualTo((430, 210)));   // the work counts driving and what won't fit
            Assert.That(m.Budget, Is.EqualTo("Tonight's plan · 7.2 h of work · 3.7 h fits"));
            Assert.That((m.BudgetRest, m.BudgetWarn), Is.EqualTo(("3.5 h won't", true)));
            Assert.That(m.BudgetCost, Is.EqualTo("≈ $1,230"));
            Assert.That(m.BudgetFill, Is.EqualTo(220f / 430f).Within(1e-4f));

            v.ShortMinutes = 0; v.Preview = true;   // by day: tonight's preview, with hours to spare
            m = Build(v);
            Assert.That(m.Budget, Is.EqualTo("Tonight's plan (preview) · 3.7 h of work · 3.7 h fits"));
            Assert.That((m.BudgetRest, m.BudgetWarn), Is.EqualTo(("all of it", false)));
            Assert.That(m.Header, Does.StartWith("Tonight (preview) · "));
            Assert.That(Build(Night(0)).BudgetShown, Is.False);
        }

        [Test]
        public void TheEquipmentTableIsOneRowAGroomerAndOneCrewsLine()
        {
            // owner 2026-11-21: "way too complicated": the maker once, a short model, no Day column unless used, Auto or set by you
            var v = Night();
            v.PlanMin[0] = 60; v.TransitMin[0] = 12;
            var m = Build(v);
            Assert.That(m.FleetHeader, Is.EqualTo("Skogkatt · 2 groomers"));
            Assert.That(m.Fleet.Select(f => f.Short), Is.EqualTo(new[] { "800 W", "800 W" }));
            Assert.That((m.Fleet[0].UsedOn(0), m.Fleet[0].UsedTotal), Is.EqualTo((72, 72)));
            Assert.That((m.Fleet[0].TonightText, m.Fleet[1].TonightText), Is.EqualTo(("1.2 of 14.5 h", "Idle")));
            Assert.That(m.DayColumn, Is.False);
            Assert.That((m.CrewsPinned, m.CrewsLine), Is.EqualTo((false, "Crews: Auto staffs just enough")));
            Assert.That(m.Fleet[0].Season, Is.EqualTo("10 h"));   // on the groomer card now, not in the table

            v.CrewsDay = 1; v.Shifts[0] = 7;
            m = GroomingTabModel.Build(v, 6, Trails(), RowOfK, new GroomCrews(GroomCrews.Auto, 2, 1), new HashSet<string>(), false, 18 * 3600);
            Assert.That(m.DayColumn, Is.True);
            Assert.That((m.CrewsPinned, m.CrewsLine), Is.EqualTo((true, "Crews: set by you")));

            // GO-03 v3 (owner 2026-12-02, finding F5): a closed trail is the day shift's work, so the column shows for it.
            var closed = Night();
            closed.AnyClosed = true;
            Assert.That(Build(closed).DayColumn, Is.True);
        }

        [Test]
        public void NoSnapshotYetBuildsAnEmptyTab()
        {
            // the HUD's first fill, before any snapshot (the drawn-resort capture logged a NullReferenceException here)
            var m = GroomingTabModel.Build(null, 0, null, null, GroomCrews.AllAuto, null, false, 0);
            Assert.That(m.Empty, Is.True);
            Assert.That(GroomingTabModel.Build(null, 0, null, null, GroomCrews.AllAuto, null, true, 0).Empty, Is.True);
        }

        [Test]
        public void StripBlocksFollowTheNight()
        {
            var m = Build(Night());
            Assert.That(m.SwingLabel, Is.EqualTo("Swing 5 PM–10 PM"));
            Assert.That(m.NightLabel, Is.EqualTo("Night 10 PM–7:30 AM"));
            Assert.That(m.Lanes.Select(l => l.Label), Is.EqualTo(new[] { "Groomer 1", "Groomer 2" }));
            var alpha = m.Lanes[1].Blocks.Single();
            Assert.That((alpha.Name, alpha.Start, alpha.End, alpha.Kind, alpha.Over), Is.EqualTo(("Alpha", 0, 120, GroomBlockKind.Till, false)));
            Assert.That(alpha.Tip, Is.EqualTo("Alpha · Till · 2.0 h · 5 PM–7 PM"));
            var lane1 = m.Lanes[0].Blocks;
            var bravo = lane1.Single(b => b.Name == "Bravo");
            Assert.That((bravo.Kind, bravo.Over, bravo.Start, bravo.End - bravo.Start), Is.EqualTo((GroomBlockKind.Bad, true, m.NightEnd, 90)));
            var charlie = lane1.Where(b => b.Name == "Charlie").ToList();
            Assert.That(charlie.Count, Is.EqualTo(2));
            Assert.That((charlie[0].Start, charlie[0].End, charlie[0].Kind), Is.EqualTo((800, 870, GroomBlockKind.Till)));
            Assert.That((charlie[1].End - charlie[1].Start, charlie[1].Kind, charlie[1].Over), Is.EqualTo((50, GroomBlockKind.Warn, true)));
            Assert.That(m.Lanes[1].Hours, Is.EqualTo("2.0 of 14.5 h"));
        }

        [Test]
        public void EmptyFleet()
        {
            var v = Night(0);
            var m = Build(v);
            Assert.That(m.Empty, Is.True);
            Assert.That(m.Lead, Is.EqualTo("No groomers"));
            Assert.That(m.Header, Is.EqualTo("Tonight · 10.0 h of work · no groomers"));
            Assert.That(m.StripNote, Is.EqualTo("No groomers: none of tonight's 10.0 h can be done"));
            Assert.That(m.Needs, Is.Empty);
            Assert.That(m.Lanes, Is.Empty);
            Assert.That(m.Fleet, Is.Empty);
            Assert.That(m.FleetHeader, Is.EqualTo("none yet"));
            Assert.That(m.TotalCost, Is.EqualTo("—"));
            Assert.That(m.RowOf(101).What, Is.EqualTo("No groomer"));
        }

        [Test]
        public void GroomedWords()
        {
            Assert.That(GroomingTabModel.GroomedText(-1, 0), Is.EqualTo("Not groomed yet"));
            Assert.That(GroomingTabModel.GroomedText(6, 9 * 3600), Is.EqualTo("Groomed 3 AM"));
            Assert.That(GroomingTabModel.GroomedText(126, 0), Is.EqualTo("Groomed more than 5 days ago"));
            Assert.That(GroomingTabModel.Hour(16 * 60 + 30), Is.EqualTo("4:30 PM"));
        }

        /// <summary>The view's next 24 hours from 1 PM: the day shift's last 3 h, swing, night, and tomorrow's day shift.</summary>
        static GroomView Next24()
        {
            var v = Night();
            v.OutOn = true; v.OutZeroAbsMin = Day * 1440 + 13 * 60;
            (int shift, int from, int to, int crews, uint lanes)[] segs = { (2, 0, 180, 1, 1u), (0, 210, 690, 2, 3u), (1, 690, 1170, 1, 1u), (2, 1170, 1440, 0, 0u) };
            v.OutSegCount = segs.Length;
            for (int s = 0; s < segs.Length; s++)
            {
                v.OutSegShift[s] = (byte)segs[s].shift; v.OutSegFrom[s] = (short)segs[s].from; v.OutSegTo[s] = (short)segs[s].to;
                v.OutSegCrews[s] = (byte)segs[s].crews; v.OutSegLanes[s] = segs[s].lanes;
            }
            // Alpha: a push on Groomer 1 through day, swing and night, 300 min left over. Bravo: tilled by Groomer 2 on swing.
            // Charlie: a till 60 min short. Echo: a push with no hours. One 6-minute drive.
            (int lane, int trail, int from, int to, int flags, int left)[] pieces =
            {
                (0, 0, 0, 180, 1, 0), (0, 0, 210, 690, 1, 0), (0, 0, 690, 1170, 1, 300),
                (1, 1, 216, 306, 0, 0), (1, 2, 306, 366, 0, 60), (255, 4, 0, 0, 1, 240), (1, -1, 210, 216, 0, 0),
            };
            v.OutCount = pieces.Length;
            for (int i = 0; i < pieces.Length; i++)
            {
                v.OutLane[i] = (byte)pieces[i].lane; v.OutTrail[i] = (short)pieces[i].trail; v.OutFrom[i] = (short)pieces[i].from; v.OutTo[i] = (short)pieces[i].to;
                v.OutFlags[i] = (byte)pieces[i].flags; v.OutLeft[i] = (short)pieces[i].left;
            }
            v.OutFitMin = 180 + 480 + 480 + 90 + 60; v.OutTillShortMin = 60; v.OutPushCarryMin = 540; v.OutWantMin = v.OutFitMin + 600; v.OutCostUsd = 2468;
            return v;
        }

        [Test]
        public void TheNext24HoursShowTheShiftsTheCrewsAndWhatCarriesOn()
        {
            // GO-14 v6 (R7; owner 2026-12-06: "the budget graphic should show the crews you have chosen over the next 24 hours")
            var v = Next24();
            long before = GroomingTabModel.Signature(v, 6);
            var m = Build(v);
            Assert.That(m.Outlook, Is.True);
            Assert.That(m.StripEnd, Is.EqualTo(1440));
            Assert.That(m.Segs.Select(s => s.Label), Is.EqualTo(new[] { "Day", "Swing 2 crews", "Night 1 crew", "Day 0 crews" }));
            Assert.That(m.Ticks[0], Is.EqualTo((0, "Now")));
            Assert.That(m.Opens, Is.EqualTo(1170 + Pacing.Default.GroomNightEndsBeforeOpenMinutes));
            Assert.That(m.OpensLabel, Is.EqualTo("Opens"));
            // 21.5 h of work fits and 0.1 h of driving; 1 h of tilling won't; 9 h of pushing carries on
            Assert.That(m.Budget, Is.EqualTo("Next 24 h · 31.6 h of work · 21.6 h fits"));
            Assert.That(m.BudgetRest, Is.EqualTo("1.0 h of tilling won't · 9.0 h of pushing carries on"));
            Assert.That(m.BudgetWarn, Is.True);
            Assert.That(m.BudgetCost, Is.EqualTo("≈ $2,470"));
            Assert.That(m.Header, Is.EqualTo("Next 24 h · from 1 PM · 2 groomers out"));
            // the lanes: Groomer 1 has a crew in the first three shifts, Groomer 2 on swing only
            Assert.That(m.Lanes[0].Blocks.Count(b => b.Kind == GroomBlockKind.Push), Is.EqualTo(3));
            Assert.That(m.Lanes[0].Hours, Is.EqualTo("19.0 of 19.0 h"));
            Assert.That(m.Lanes[1].Hours, Is.EqualTo("2.6 of 8.0 h"));
            Assert.That(m.Lanes[1].Blocks.Count(b => b.Kind == GroomBlockKind.Transit), Is.EqualTo(1));
            Assert.That(m.Segs[2].Lanes & 2, Is.Zero, "Groomer 2: no crew on the night shift");
            // the rows
            Assert.That(m.RowOf(100).What, Is.EqualTo("G1 · 5.0 h carries on"));
            Assert.That(m.RowOf(100).Hours, Is.EqualTo("24.0"));
            Assert.That(m.RowOf(101).What, Is.EqualTo("G2 · by 6:06 PM"));
            Assert.That(m.RowOf(102).What, Is.EqualTo("Short by 1.0 h"));
            Assert.That(m.RowOf(101).CardLine, Does.EndWith(" · next 24 h: G2 by 6:06 PM"));
            Assert.That(m.RowOf(102).CardLine, Does.EndWith(" · next 24 h: G2, short by 1.0 h"));
            Assert.That(m.RowOf(101).CardLine, Does.Not.Contain("tonight"));
            Assert.That(m.RowOf(102).WhatSeverity, Is.EqualTo(GroomSeverity.Warn));
            Assert.That(m.RowOf(104).What, Is.EqualTo("No hours yet"));
            Assert.That(m.RowOf(104).WhatSeverity, Is.EqualTo(GroomSeverity.Warn));
            // the tab redraws when the 24 hours change
            v.OutPushCarryMin = 500;
            Assert.That(GroomingTabModel.Signature(v, 6), Is.Not.EqualTo(before));
        }

        [Test]
        public void LastNightAndAViewWithoutThe24HoursKeepTheirOwnStrip()
        {
            var v = Next24();
            Assert.That(Build(v, lastNight: true).Outlook, Is.False);
            v.OutMore = true;   // more pieces than the view holds: tonight's plan, as before
            var m = Build(v);
            Assert.That(m.Outlook, Is.False);
            Assert.That(m.Budget, Does.StartWith("Tonight's plan"));
        }

        /// <summary>
        /// Bug Bash 2 BB126: the worker grooms painted runs, and a player's trail can hold only part of one (a trail cut
        /// in two, a stretch given to another trail). Every trail holding part of a run is told what the run got, its
        /// hours shared out by length; before, only the trail on the run's middle was.
        /// </summary>
        [Test]
        public void BB126_ARunCountsForEveryTrailThatHoldsPartOfIt()
        {
            var v = Night();
            Set(v, 5, GroomRowState.None, GroomJob.None, 0, -1, -1, 0);   // Foxtrot has no run of its own tonight
            v.WarningCount = 1;
            // Alpha's run (k 0, tilled 5 PM to 7 PM, 120 min) is cut: Alpha keeps the upper 3/4, Foxtrot holds the lower 1/4.
            var shares = new List<GroomShare[]> { GroomShare.Of(new[] { (0, 3000L), (5, 1000L) }), null, null, null, null, null };
            var before = Build(v);
            Assert.That(before.RowOf(105).Tonight, Is.False, "the fault: the part off the run's middle was told nothing");
            var m = GroomingTabModel.Build(v, 6, Trails(), RowOfK, GroomCrews.AllAuto, new HashSet<string>(), false, 18 * 3600, null, shares);
            var alpha = m.RowOf(100);
            var fox = m.RowOf(105);
            Assert.That(fox.Tonight, Is.True, "the cut-off part is groomed with its run");
            Assert.That(fox.What, Is.EqualTo(alpha.What).And.Not.Empty, "and says what its run says");
            Assert.That(fox.Hours, Is.Not.Empty);
            Assert.That(m.RowOf(101).What, Is.EqualTo(before.RowOf(101).What), "a trail with no share list is as before");
            // One block on the strip, as before: the task is the run's, drawn once.
            Assert.That(m.Lanes.Sum(l => l.Blocks.Count(b => b.Row == 100 || b.Row == 105)), Is.EqualTo(before.Lanes.Sum(l => l.Blocks.Count(b => b.Row == 100))));

            // The shares of a run add to the whole, one a trail, however its segments are listed.
            var of = GroomShare.Of(new[] { (2, 1000L), (7, 1000L), (2, 1000L) });
            Assert.That(of.Length, Is.EqualTo(2));
            Assert.That(of.Sum(x => x.Permille), Is.EqualTo(1000));
            Assert.That(of.Single(x => x.Row == 2).Permille, Is.EqualTo(667));
            Assert.That(GroomShare.Of(new (int, long)[0]), Is.Null);
        }
    }
}
