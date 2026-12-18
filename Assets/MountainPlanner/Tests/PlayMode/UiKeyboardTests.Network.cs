using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MountainPlanner.Acquisition.IO;
using MountainPlanner.App;
using MountainPlanner.App.Flow;
using MountainPlanner.UI;
using NUnit.Framework;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace MountainPlanner.Tests
{
    /// <summary>
    /// Task P3-10 in the real game (NW-04, NW-13; owner NT4, NT5, NT12): the bar's lift and trail counts are live and open
    /// Analysis › Network, which turns the Network view on with its key; a lift's or trail's card stacks under the
    /// legend in the right-hand column, the legend folded to its title while the card is open.
    /// </summary>
    public sealed partial class UiKeyboardTests
    {
        /// <summary>
        /// Bug Bash 2 BB111 (owner 2026-12-15): opening a card closes every card that isn't pinned; a pinned trail or lift
        /// card stays on its trail or lift beside the column while another opens; it closes with its own ✕, with Esc while
        /// the pointer is on it, unpinned when another card opens, and when its trail or lift is removed.
        /// </summary>
        IEnumerator BB111_OneCardAtATimeUnlessPinned(MountainHud hud, VisualElement root)
        {
            TrailRow T(ulong id, string name) => new TrailRow { Id = id, Name = name, RatingPercent = 30, LengthMetres = 500, VerticalMetres = 150, Built = true, Status = OperatingStatus.Closed };
            LiftRow L(ulong id, string name) => new LiftRow { Id = id, Name = name, Built = true, Plate = "", HoldMph = 46 };
            List<string> Names(string label) => root.Query<Label>(label).Where(l => !Hidden(l)).ToList().Select(l => l.text).ToList();
            bool Hidden(VisualElement e) { for (; e != null; e = e.parent) if (e.ClassListContains("hidden")) return true; return false; }
            hud.SetTrails(new[] { T(7, "Test Run"), T(8, "Second Run"), T(9, "Third Run") });
            hud.SetLifts(new[] { L(7, "Bench Chair"), L(8, "Second Chair") });

            // One card at a time: a lift's card closes the trail's and a trail's the lift's (they used to stack).
            hud.OpenTrailCardFor(7);
            hud.OpenLiftCardFor(7);
            yield return Frames(2);
            Assert.That(hud.OpenTrailCardCount, Is.EqualTo(0), "the lift's card closed the trail's");
            Assert.That(hud.OpenLiftCardCount, Is.EqualTo(1));
            hud.OpenTrailCardFor(7);
            yield return Frames(2);
            Assert.That(hud.OpenLiftCardCount, Is.EqualTo(0), "the trail's card closed the lift's");
            Assert.That(hud.OpenTrailCardCount, Is.EqualTo(1));
            Assert.That(root.Q<Button>("trail-card-pin").text, Is.EqualTo("Pin"));

            // Pinned, the card leaves the column for the pinned row and stays on its trail; the next trail opens a second card.
            Assert.That(hud.ClickTrailCardPin(7), Is.True);
            yield return Frames(2);
            Assert.That(hud.TrailCardPinned(7), Is.True);
            Assert.That(root.Q("pinned-cards").childCount, Is.EqualTo(1));
            Assert.That(root.Q("pinned-cards").Q<Button>("trail-card-pin").text, Is.EqualTo("Pinned"));
            hud.OpenTrailCardFor(8);
            yield return Frames(2);
            Assert.That(hud.OpenTrailCardCount, Is.EqualTo(2), "a pinned card stays while another trail's opens");
            Assert.That(hud.TrailCardShown(7) && hud.TrailCardShown(8), Is.True);
            Assert.That(hud.TrailCardPinned(8), Is.False);
            Assert.That(hud.TrailCardInHand, Is.EqualTo(8UL), "the card just opened is the one in hand");
            Assert.That(Names("trail-card-name"), Is.EquivalentTo(new[] { "Test Run", "Second Run" }));
            Assert.That(root.Q("rcol").Query("trail-card").Where(c => !c.ClassListContains("hidden")).ToList().Count, Is.EqualTo(1), "the card that isn't pinned is in the column");

            // The card that isn't pinned moves to the next trail; the pinned one doesn't.
            hud.OpenTrailCardFor(9);
            yield return Frames(2);
            Assert.That(hud.OpenTrailCardCount, Is.EqualTo(2));
            Assert.That(hud.TrailCardShown(8), Is.False);
            Assert.That(hud.TrailCardShown(7) && hud.TrailCardShown(9), Is.True);

            // A change reaches every open card, and each card's own buttons act on its own trail.
            hud.SetTrails(new[] { T(7, "Test Run 2"), T(8, "Second Run"), T(9, "Third Run 2") });
            yield return Frames(2);
            Assert.That(Names("trail-card-name"), Is.EquivalentTo(new[] { "Test Run 2", "Third Run 2" }));
            // (More details unfolds one card and leaves the other as it was.)
            var pinnedSnow = root.Q("pinned-cards").Q("trail-card-snow");
            var columnSnow = root.Q("rcol").Query("trail-card").Where(c => !c.ClassListContains("hidden")).First().Q("trail-card-snow");
            bool pinnedWas = pinnedSnow.ClassListContains("hidden"), columnWas = columnSnow.ClassListContains("hidden");
            var more = root.Q("pinned-cards").Q<Button>("trail-card-more");
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = more; more.SendEvent(e); }
            yield return Frames(2);
            Assert.That(pinnedSnow.ClassListContains("hidden"), Is.EqualTo(!pinnedWas), "the pinned card's More details unfolds the pinned card");
            Assert.That(columnSnow.ClassListContains("hidden"), Is.EqualTo(columnWas), "and not the card last opened");
            Assert.That(hud.TrailCardInHand, Is.EqualTo(7UL), "a press in a card puts it in hand");
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = more; more.SendEvent(e); }
            yield return Frames(2);
            Assert.That(hud.ClickTrailCardClose(7), Is.True);
            yield return Frames(2);
            Assert.That(hud.TrailCardShown(7), Is.False);
            Assert.That(hud.TrailCardShown(9), Is.True, "the pinned card's ✕ leaves the other open");
            Assert.That(hud.TrailCardInHand, Is.EqualTo(9UL));

            // Another kind of card closes the one that isn't pinned and leaves the pinned one.
            hud.OpenTrailCardFor(7);
            yield return Frames(2);
            Assert.That(hud.TrailCardShown(9), Is.False, "7 opened in the one card that isn't pinned");
            hud.ClickTrailCardPin(7);
            hud.OpenTrailCardFor(9);
            hud.OpenLiftCardFor(7);
            yield return Frames(2);
            Assert.That(hud.OpenTrailCardCount, Is.EqualTo(1));
            Assert.That(hud.TrailCardPinned(7), Is.True);
            Assert.That(hud.OpenLiftCardCount, Is.EqualTo(1));

            // Esc (and whatever else closes cards) leaves a pinned card; Esc with the pointer on it closes it.
            Assert.That(hud.CloseLiftCardIfOpen(), Is.True);
            Assert.That(hud.CloseTrailCardIfOpen(), Is.False, "the pinned card stays");
            Assert.That(hud.ClosePinnedCardUnderPointer(), Is.False, "the pointer isn't on it");
            hud.PointAtTrailCardForTest(7);
            Assert.That(hud.ClosePinnedCardUnderPointer(), Is.True);
            yield return Frames(2);
            Assert.That(hud.OpenTrailCardCount, Is.EqualTo(0));
            Assert.That(root.Q("pinned-cards").Query("trail-card").Where(c => !c.ClassListContains("hidden")).ToList().Count, Is.EqualTo(0));

            // Unpinned, a card is the one card: the other closes. Its ✕ closes only it.
            hud.OpenTrailCardFor(7);
            hud.ClickTrailCardPin(7);
            hud.OpenTrailCardFor(8);
            yield return Frames(2);
            hud.ClickTrailCardPin(7);
            yield return Frames(2);
            Assert.That(hud.TrailCardShown(8), Is.False, "unpinning makes it the one card");
            Assert.That(hud.TrailCardShown(7) && !hud.TrailCardPinned(7), Is.True);
            Assert.That(root.Q("rcol").Query("trail-card").Where(c => !c.ClassListContains("hidden")).ToList().Count, Is.EqualTo(1), "back in the column");
            hud.ClickTrailCardPin(7);
            hud.OpenTrailCardFor(8);
            yield return Frames(2);
            Assert.That(hud.ClickTrailCardClose(7), Is.True);
            yield return Frames(2);
            Assert.That(hud.TrailCardShown(7), Is.False);
            Assert.That(hud.TrailCardShown(8), Is.True, "the ✕ of one card leaves the other");

            // A pinned card goes with its trail.
            hud.ClickTrailCardPin(8);
            hud.SetTrails(new[] { T(7, "Test Run"), T(9, "Third Run") });
            yield return Frames(2);
            Assert.That(hud.OpenTrailCardCount, Is.EqualTo(0), "its trail was removed");

            // Lifts the same: a pinned lift card stays while another lift's opens.
            hud.OpenLiftCardFor(7);
            Assert.That(hud.ClickLiftCardPin(7), Is.True);
            hud.OpenLiftCardFor(8);
            yield return Frames(2);
            Assert.That(hud.OpenLiftCardCount, Is.EqualTo(2));
            Assert.That(Names("lift-card-name"), Is.EquivalentTo(new[] { "Bench Chair", "Second Chair" }));
            hud.SetLiftLive(7, new MountainHud.LiftLive(OperatingStatus.Open, 12, 90));
            hud.SetLiftLive(8, new MountainHud.LiftLive(OperatingStatus.Open, 3, 20));
            hud.FlushLive();
            yield return Frames(2);
            var lines = root.Query<Label>(className: "tw-kv__k").Where(l => l.text == "Line" && !Hidden(l)).ToList().Select(l => l.parent.Q<Label>(className: "tw-kv__v").text).ToList();
            Assert.That(lines.Count, Is.EqualTo(2));
            Assert.That(lines.Exists(s => s.StartsWith("12 in line")) && lines.Exists(s => s.StartsWith("3 in line")), Is.True, "a live update reaches both lift cards");
            Assert.That(hud.ClickLiftCardClose(7), Is.True);
            Assert.That(hud.CloseLiftCardIfOpen(), Is.True);
            yield return Frames(2);
            Assert.That(hud.OpenLiftCardCount, Is.EqualTo(0));
            hud.SetLiftLive(7, new MountainHud.LiftLive(OperatingStatus.Closed, 0, 0));
            hud.SetLiftLive(8, new MountainHud.LiftLive(OperatingStatus.Closed, 0, 0));
            hud.FlushLive();
        }

        [UnityTest]
        public IEnumerator NW13_TheNetworkTabCountsAndStackedCards()
        {
            Http.NetworkDisabled = true;
            UiPreferences.SetChoice(UiThemeChoice.Dark, remember: false);
            UiPreferences.SetScale(100, remember: false);
            if (AppFlow.Instance != null) Object.DestroyImmediate(AppFlow.Instance.gameObject);
            var flow = AppFlow.Create(_root, new NoDownloads());
            yield return SceneManager.LoadSceneAsync(ViewerScene);
            yield return WaitForMountain(120);
            yield return Frames(3);
            var ui = flow.Screens.Document.rootVisualElement;
            yield return TabTo(ui, "title-continue");
            yield return Submit(ui);
            yield return WaitForMountain(120, inGame: true);
            yield return Frames(10);
            var viewer = Object.FindAnyObjectByType<MountainViewer>();
            var hud = viewer.Hud;
            var root = hud.Document.rootVisualElement;

            // NT5: the counts are live, amber with a warning, and their tooltip says what.
            hud.SetNetworkCounts(2, 1, 3, 0);
            var lifts = root.Q<Button>("bar-lifts");
            var trails = root.Q<Button>("bar-trails");
            Assert.That(lifts.Q<Label>(className: "count").text, Is.EqualTo("2"));
            Assert.That(lifts.ClassListContains("stat--warn"), Is.True, "a lift with no way down turns the count amber");
            Assert.That(lifts.ClassListContains("stat--dis"), Is.False);
            Assert.That(lifts.tooltip, Does.Contain("1 has no way down"));
            Assert.That(trails.ClassListContains("stat--warn"), Is.False);

            // A click on the count opens Analysis › Network; the Network view and its key come on (NT4).
            using (var e = NavigationSubmitEvent.GetPooled())
            {
                e.target = lifts;
                lifts.SendEvent(e);
            }
            yield return Frames(2);
            Assert.That(hud.AnalysisTab, Is.EqualTo("network"));
            Assert.That(hud.NetworkViewOn, Is.True);
            Assert.That(root.Q<Label>("legend-title").text, Is.EqualTo("Network"));
            Assert.That(root.Q("legend").ClassListContains("hidden"), Is.False, "the key shows in the Network view");

            // Game finding 1: the key's last row is "Reachable", its swatch four touching squares (green, blue, black, red).
            var reachable = root.Q("legend-body").Query<Label>(className: "lr__word").Where(l => l.text == "Reachable").First();
            Assert.That(reachable, Is.Not.Null);
            Assert.That(reachable.parent.Q(className: "lr__sw--stripes").Query(className: "lr__part").ToList().Count, Is.EqualTo(4));

            // Game finding 2: the key's ✕ closes it; opening the Network view again brings it back.
            using (var e = NavigationSubmitEvent.GetPooled())
            {
                var x = root.Q<Button>("legend-x");
                e.target = x;
                x.SendEvent(e);
            }
            yield return Frames(2);
            Assert.That(root.Q("legend").ClassListContains("hidden"), Is.True, "the ✕ closes the Network key");
            hud.SetAnalysis(false);
            hud.SetAnalysis(true);
            yield return Frames(2);
            Assert.That(hud.NetworkViewOn, Is.True);
            Assert.That(root.Q("legend").ClassListContains("hidden"), Is.False, "the key is back when the view reopens");

            // NT12: a card stacks under the legend, and the legend folds while it's open.
            hud.SetTrails(new[] { new TrailRow { Id = 7, Name = "Test Run", RatingPercent = 30, LengthMetres = 500, VerticalMetres = 150, Built = true, Status = OperatingStatus.Closed } });
            hud.OpenTrailCardFor(7);
            yield return Frames(2);
            Assert.That(root.Q("trail-card").parent.name, Is.EqualTo("rcol"));
            // 4.21 findings F3–F5: the kind under the name; Status in words; no Grading or game rating on the card.
            Assert.That(root.Q<Label>("trail-card-kind").text, Is.EqualTo("Trail"));
            var cardKeys = root.Q("trail-card").Query<Label>(className: "tw-kv__k").ToList().Select(l => l.text).ToList();
            Assert.That(cardKeys, Does.Not.Contain("Grading").And.Not.Contain("Game rates it"));
            var status = root.Q("trail-card").Query<Label>(className: "tw-kv__k").Where(l => l.text == "Status").First();
            Assert.That(status.parent.Q<Label>(className: "tw-kv__v").text, Is.EqualTo("Closed"));
            // Owner 2026-11-23: the card opens short, Conditions among its figures; More details unfolds the grade, the snow and
            // grass (task 4.29 PR B) and grooming, and stays unfolded for the next card.
            var shortKeys = root.Q("trail-card").Q(className: "tw-kv").Query<Label>(className: "tw-kv__k").ToList().Select(l => l.text).ToList();
            Assert.That(shortKeys, Is.EqualTo(new[] { "Posted", "Length", "Vertical", "Status", "Conditions" }));
            Assert.That(root.Q("trail-card-snow").ClassListContains("hidden"), Is.True, "the details are folded");
            Assert.That(root.Q<Button>("trail-card-more").Q<Label>(className: "trail-card__more-t").text, Is.EqualTo("More details"));
            hud.SetTrailCardMoreForTest(true);
            yield return Frames(2);
            Assert.That(hud.TrailCardMoreOpen, Is.True);
            Assert.That(root.Q("trail-card-snow").ClassListContains("hidden"), Is.False, "More details unfolds them");
            Assert.That(root.Q<Button>("trail-card-more").Q<Label>(className: "trail-card__more-t").text, Is.EqualTo("Fewer details"));
            // Task 4.07 B2: the snow rows read "—" before the snow; wired, the switch is Auto | Open | Closed, one click one choice,
            // and Status says why.
            var snowKeys = root.Q("trail-card-snow").Query<Label>(className: "tw-kv__k").ToList().Select(l => l.text).ToList();
            Assert.That(snowKeys, Is.EqualTo(new[] { "Average grade", "Cover", "Snow rating", "Snow", "Grass" }));
            Assert.That(root.Q("trail-card-switch").ClassListContains("hidden"), Is.True, "no switch until the app wires it");
            var sw = MountainPlanner.Domain.Design.TrailSwitch.Auto;
            MountainPlanner.Domain.Design.TrailSwitch? chosen = null;
            hud.TrailSwitchOf = id => sw;
            hud.TrailSwitchChosen = (id, v) => { chosen = v; sw = v; return null; };
            var snow = new MountainPlanner.UI.Tools.TrailCardModel();
            snow.Add(MountainPlanner.Simulation.TrailSnowLabel.Covered, 0, 97, 2,
                     (byte)((int)MountainPlanner.Simulation.SnowType.PP | MountainPlanner.Simulation.SimSnapshot.TrailSnowOpen), OperatingStatus.Open, 1000);
            hud.SetTrailLive(7, OperatingStatus.Closed, "Closed by you", snow);
            hud.FlushLive();
            yield return Frames(2);
            Assert.That(hud.TrailCardSwitchForTest(), Is.EqualTo(new[] { ("Auto", true), ("Open", false), ("Closed", false) }));
            hud.ChooseTrailSwitchForTest("Closed");
            yield return Frames(2);
            Assert.That(chosen, Is.EqualTo(MountainPlanner.Domain.Design.TrailSwitch.Closed));
            Assert.That(hud.TrailCardSwitchForTest()[2].On, Is.True, "the card shows the new switch at once");
            var snowValues = root.Q("trail-card-snow").Query<Label>(className: "tw-kv__v").ToList().Select(l => l.text).ToList();
            Assert.That(snowValues, Is.EqualTo(new[] { "0%", "97%", "Good", "Packed powder", "—" }), "no grass known yet: —");
            var conditions = root.Q("trail-card").Query<Label>(className: "tw-kv__k").Where(l => l.text == "Conditions").First();
            Assert.That(conditions.parent.Q<Label>(className: "tw-kv__v").text, Is.EqualTo("Covered"));
            status = root.Q("trail-card").Query<Label>(className: "tw-kv__k").Where(l => l.text == "Status").First();
            Assert.That(status.parent.Q<Label>(className: "tw-kv__v").text, Is.EqualTo("Closed by you"));
            hud.SetTrailCardMoreForTest(false);
            yield return Frames(2);
            Assert.That(root.Q("trail-card-snow").ClassListContains("hidden"), Is.True, "Fewer details folds them again");
            // Bug Bash 2 BB110 (owner 2026-12-15: "drop down menus go away after a tick ... when the clock is running"): the
            // open card is looked over twice a second. That sets text; the switch and the menus stay the same elements, and a
            // menu the player has open stays open. What an open menu's card should show is built when the menu closes.
            var groomOf = hud.TrailGroomingOf;
            var snowmakingOf = hud.TrailSnowmakingOf;
            var snowmakingLine = hud.TrailSnowmakingLine;
            var making = new MountainPlanner.Domain.Design.TrailSnowmaking(true, 3, 24);
            string gunsLine = "2 guns running";
            hud.TrailGroomingOf = id => (MountainPlanner.Domain.Design.GroomSetting.Default, MountainPlanner.Domain.Design.GroomPriority.Normal);
            hud.TrailSnowmakingOf = id => making;
            hud.TrailSnowmakingLine = id => gunsLine;
            try
            {
                hud.SetTrailCardMoreForTest(true);
                hud.OpenTrailCardFor(7);
                yield return Frames(2);
                var seg = root.Q("trail-card-switch-seg");
                Assert.That(seg, Is.Not.Null);
                string StatusNow() => root.Q("trail-card").Query<Label>(className: "tw-kv__k").Where(l => l.text == "Status").First().parent.Q<Label>(className: "tw-kv__v").text;
                int beat = 0;
                foreach (string menuName in new[] { "trail-card-snow-make", "trail-card-snow-prio", "trail-card-snow-target", "trail-card-grooming-set", "trail-card-grooming-prio" })
                {
                    var button = root.Q<Button>("toolwin-dd-" + menuName);
                    Assert.That(button, Is.Not.Null, menuName);
                    using (var e = NavigationSubmitEvent.GetPooled()) { e.target = button; button.SendEvent(e); }
                    yield return Frames(2);
                    var openMenu = root.Q("toolwin-dd-" + menuName + "-menu");
                    Assert.That(openMenu, Is.Not.Null, menuName + " opens");
                    // The clock runs: this trail's word and snow move, its guns' line moves, and so does a lift's line.
                    beat++;
                    gunsLine = $"{beat + 2} guns running";
                    var moved = new MountainPlanner.UI.Tools.TrailCardModel();
                    moved.Add(MountainPlanner.Simulation.TrailSnowLabel.Covered, 0, 90 + beat, 2,
                              (byte)((int)MountainPlanner.Simulation.SnowType.PP | MountainPlanner.Simulation.SimSnapshot.TrailSnowOpen), OperatingStatus.Open, 1000);
                    hud.SetTrailLive(7, OperatingStatus.Open, "Open · " + beat, moved);
                    hud.SetLiftLive(3, new MountainHud.LiftLive(OperatingStatus.Open, 40 + beat, 90));
                    hud.FlushLive();
                    yield return Frames(2);
                    Assert.That(root.Q("toolwin-dd-" + menuName + "-menu"), Is.SameAs(openMenu), menuName + " stays open through a live update");
                    Assert.That(root.Q<Button>("toolwin-dd-" + menuName), Is.SameAs(button), "its button was not made again");
                    Assert.That(root.Q<Label>("trail-card-snowmaking-line").text, Is.EqualTo(gunsLine), "while the text beside it moves");
                    Assert.That(StatusNow(), Is.EqualTo("Open · " + beat));
                    using (var e = NavigationSubmitEvent.GetPooled()) { e.target = button; button.SendEvent(e); }
                    yield return Frames(2);
                    Assert.That(root.Q("toolwin-dd-" + menuName + "-menu"), Is.Null, "its button closes it");
                }
                Assert.That(root.Q("trail-card-switch-seg"), Is.SameAs(seg), "the switch's buttons were not made again either");

                // A setting that changes under an open menu (another screen set it; the worker's answer) waits for the menu.
                var prio = root.Q<Button>("toolwin-dd-trail-card-snow-prio");
                string was = root.Q<Label>("toolwin-dd-trail-card-snow-prio-value").text;
                using (var e = NavigationSubmitEvent.GetPooled()) { e.target = prio; prio.SendEvent(e); }
                yield return Frames(2);
                making = new MountainPlanner.Domain.Design.TrailSnowmaking(true, 1, 24);
                hud.FlushLive();
                yield return Frames(2);
                Assert.That(root.Q("toolwin-dd-trail-card-snow-prio-menu"), Is.Not.Null, "the menu stays open");
                Assert.That(root.Q<Button>("toolwin-dd-trail-card-snow-prio"), Is.SameAs(prio));
                using (var e = NavigationSubmitEvent.GetPooled()) { e.target = prio; prio.SendEvent(e); }
                yield return Frames(3);
                Assert.That(root.Q("toolwin-dd-trail-card-snow-prio-menu"), Is.Null);
                Assert.That(root.Q<Label>("toolwin-dd-trail-card-snow-prio-value").text, Is.Not.EqualTo(was), "what waited is built when the menu closes");
            }
            finally
            {
                hud.TrailGroomingOf = groomOf;
                hud.TrailSnowmakingOf = snowmakingOf;
                hud.TrailSnowmakingLine = snowmakingLine;
                hud.SetTrailCardMoreForTest(false);
            }
            hud.TrailSwitchOf = null;
            hud.TrailSwitchChosen = null;
            hud.ClearLive();
            hud.FlushLive();
            // 4.21 (owner): a column's title opens its menu; Clear filters is greyed until something is sorted or filtered.
            var clear = root.Q<Button>("an-clear-trails");
            Assert.That(clear.enabledSelf, Is.False, "nothing to clear yet");
            Assert.That(root.Q<Button>("an-filter-trails"), Is.Null, "no Filter toggle");
            var lengthTitle = root.Q<Button>("an-head-trails-1");
            Assert.That(lengthTitle.text, Is.EqualTo("Length"));
            using (var e = NavigationSubmitEvent.GetPooled())
            {
                e.target = lengthTitle;
                lengthTitle.SendEvent(e);
            }
            yield return Frames(2);
            var menu = root.Q("an-menu-trails");
            Assert.That(menu.ClassListContains("hidden"), Is.False, "the title opened its menu");
            var sortUp = menu.Query<Button>(className: "an-mi").Where(b => b.text == "Sort smallest to largest").First();
            using (var e = NavigationSubmitEvent.GetPooled())
            {
                e.target = sortUp;
                sortUp.SendEvent(e);
            }
            yield return Frames(2);
            Assert.That(root.Q<Button>("an-head-trails-1").text, Is.EqualTo("Length ↑"));
            Assert.That(clear.enabledSelf, Is.True, "a sort can be cleared");
            using (var e = NavigationSubmitEvent.GetPooled())
            {
                e.target = clear;
                clear.SendEvent(e);
            }
            yield return Frames(2);
            Assert.That(root.Q<Button>("an-head-trails-1").text, Is.EqualTo("Length"), "Clear filters puts the first order back");
            Assert.That(clear.enabledSelf, Is.False);
            var heads = root.Q("an-list-trails")?.Query<TextElement>(className: "an-head").ToList().Select(l => l.text).ToList();   // titles are buttons where they open a menu
            if (heads != null && heads.Count > 0)
                Assert.That(heads, Does.Contain("Conditions").And.Contain("Status").And.Not.Contain("Grading"));
            Assert.That(root.Q("legend").ClassListContains("legend--folded"), Is.True);
            hud.CloseTrailCardIfOpen();
            yield return Frames(2);
            Assert.That(root.Q("legend").ClassListContains("legend--folded"), Is.False);

            // NW-15 (NT19): the Areas table, and an Area's card in the right-hand column renaming it (click or F2).
            var area = new NetworkAreaRow { Id = 99, Name = "Chair 1 & Chair 2 base", Lifts = new[] { "Chair 1 loads", "Chair 2 loads" }, TrailsHere = 2, TrailsReached = 5, LiftsReached = 2 };
            hud.SetNetwork(new[] { new NetworkLiftRow { Id = 1, Name = "Chair 1", Reached = 3, Connected = true } }, new NetworkTrailRow[0], 3, 0, 0, new[] { area });
            yield return Frames(2);
            Assert.That(root.Q("an-list-network-areas").ClassListContains("hidden"), Is.False, "the Areas table shows with an Area");
            Assert.That(root.Q<Label>("network-tools").text, Does.Contain("1 area"));
            var renamed = hud.AreaRenamed;
            string typed = null;
            hud.AreaRenamed = (id, name) => { typed = id + ":" + name; return null; };
            try
            {
                hud.OpenAreaCardFor(99);
                yield return Frames(2);
                var card = root.Q("network-area-card");
                Assert.That(card.parent.name, Is.EqualTo("rcol"));
                Assert.That(card.ClassListContains("hidden"), Is.False);
                Assert.That(root.Q<Label>("network-area-card-name").text, Is.EqualTo("Chair 1 & Chair 2 base"));
                Assert.That(card.Query<Label>(className: "tw-hint").First().text, Does.Contain("Click the name to name it"));
                Assert.That(root.Q("legend").ClassListContains("legend--folded"), Is.True);
                hud.RenameAreaCardForTest("Village");
                Assert.That(typed, Is.EqualTo("99:Village"), "the rename goes to the app, one undoable RenameArea");
                Assert.That(root.Q<Label>("network-area-card-name").text, Is.EqualTo("Village"));
                Assert.That(hud.CloseAreaCardIfOpen(), Is.True);
                Assert.That(card.ClassListContains("hidden"), Is.True);
            }
            finally { hud.AreaRenamed = renamed; }

            // Task 4.14 (LK-10, finding F1): a lake's card in the right-hand column, renamed with a click or F2, its buttons
            // given back to the app with the card's key; one card at a time.
            var waterRenamed = hud.WaterRenamed;
            string waterTyped = null, pressed = null;
            System.Action<string, string> press = (key, id) => pressed = key + ":" + id;
            hud.WaterRenamed = (key, name) => { waterTyped = key + ":" + name; return null; };
            hud.WaterCardAction += press;
            try
            {
                hud.ShowWaterCard(new WaterCardModel
                {
                    Key = "lake:00000000000000aa", Kind = "Lake", Name = "Moose Pond", Renamable = true,
                    Rows = new[] { ("Area", "4.2 acres"), ("Depth", "12 ft · estimate (LK-02)") },
                    Actions = new[] { ("source", "Use for snowmaking", false), ("deeper", "Depth +1 ft", false) },
                    Hint = "Click the name to rename it.",
                });
                yield return Frames(2);
                var card = root.Q("water-card");
                Assert.That(card.parent.name, Is.EqualTo("rcol"));
                Assert.That(card.ClassListContains("hidden"), Is.False);
                Assert.That(hud.WaterCardTextForTest(), Is.EqualTo("Moose Pond | Lake | Area | 4.2 acres | Depth | 12 ft · estimate (LK-02) | [Use for snowmaking] | [Depth +1 ft] | Click the name to rename it."));
                Assert.That(root.Q("legend").ClassListContains("legend--folded"), Is.True);
                hud.RenameWaterCardForTest("Moose Lake");
                Assert.That(waterTyped, Is.EqualTo("lake:00000000000000aa:Moose Lake"));
                hud.PressWaterCardForTest("source");
                Assert.That(pressed, Is.EqualTo("lake:00000000000000aa:source"));
                hud.OpenAreaCardFor(99);   // another card closes it
                yield return Frames(2);
                Assert.That(hud.WaterCardKey, Is.Null);
                Assert.That(card.ClassListContains("hidden"), Is.True);
                hud.CloseAreaCardIfOpen();
            }
            finally
            {
                hud.WaterRenamed = waterRenamed;
                hud.WaterCardAction -= press;
            }

            // Task 4.11 PR B (owner 2026-11-08): plates are optional. A lift without one shows a faint "#" chip on its card;
            // typing one adds it, and an empty field removes it (each one undoable SetLiftPlate in the app).
            var plateChanged = hud.LiftPlateChanged;
            string plateSent = null;
            hud.LiftPlateChanged = (id, plate) => { plateSent = id + ":" + plate; return null; };
            try
            {
                hud.SetLifts(new[] { new LiftRow { Id = 7, Name = "Bench Chair", Built = true, Plate = "", HoldMph = 46 } });
                hud.OpenLiftCardFor(7);
                yield return Frames(2);
                var chip = root.Q<Label>("lift-card-plate");
                Assert.That(chip.text, Is.EqualTo("#"));
                Assert.That(chip.ClassListContains("mp-plate--empty"), Is.True, "no plate: the add chip");
                Assert.That(chip.tooltip, Does.StartWith("Add a plate"));
                // Task 4.26 BB14: opening the field and leaving it blank hid the "#" chip for good.
                hud.SetLiftCardPlateForTest("");
                Assert.That(plateSent, Is.Null, "nothing changed, nothing sent");
                Assert.That(chip.ClassListContains("hidden"), Is.False, "a plate left blank keeps its # chip");
                Assert.That(root.Q<TextField>("lift-card-plate-field"), Is.Null, "the field is gone");
                hud.SetLiftCardPlateForTest("b2");
                Assert.That(chip.ClassListContains("hidden"), Is.False, "a typed plate shows on the chip");
                Assert.That(plateSent, Is.EqualTo("7:B2"), "typed plates are upper-cased");
                Assert.That(chip.text, Is.EqualTo("B2"));
                Assert.That(chip.ClassListContains("mp-plate--empty"), Is.False);
                hud.SetLiftCardPlateForTest("");
                Assert.That(plateSent, Is.EqualTo("7:"), "an empty field removes the plate");
                Assert.That(chip.text, Is.EqualTo("#"));
                Assert.That(chip.ClassListContains("hidden"), Is.False, "a removed plate shows the # chip again");
                // Bug Bash 2 BB110: a live update sets the Line's text and leaves the schedule's buttons alone (they used to
                // be made again under the pointer twice a second).
                var scheduleChanged = hud.LiftScheduleChanged;
                hud.LiftScheduleChanged = (id, peak, hours) => null;
                hud.SetLifts(new[] { new LiftRow { Id = 7, Name = "Bench Chair", Built = true, Plate = "", HoldMph = 46 } });
                yield return Frames(2);
                var runs = root.Q("lift-card-runs");
                Assert.That(runs, Is.Not.Null, "the schedule's Runs buttons");
                hud.SetLiftLive(7, new MountainHud.LiftLive(OperatingStatus.Open, 12, 90));
                hud.FlushLive();
                yield return Frames(2);
                Assert.That(root.Q("lift-card-runs"), Is.SameAs(runs), "the same buttons after a live update");
                var lineKey = root.Q("lift-card").Query<Label>(className: "tw-kv__k").Where(l => l.text == "Line").First();
                Assert.That(lineKey.parent.Q<Label>(className: "tw-kv__v").text, Does.StartWith("12 in line"));
                hud.LiftScheduleChanged = scheduleChanged;
                hud.SetLiftLive(7, new MountainHud.LiftLive(OperatingStatus.Closed, 0, 0));
                hud.FlushLive();
                hud.CloseLiftCardIfOpen();
            }
            finally { hud.LiftPlateChanged = plateChanged; }

            yield return BB111_OneCardAtATimeUnlessPinned(hud, root);

            // Leaving the tab turns the view off and gives the legend back.
            hud.SetAnalysis(false);
            yield return Frames(2);
            Assert.That(hud.NetworkViewOn, Is.False);

            yield return NT7_NamesOnTheMapNeverOverlap(hud);
            SceneManager.SetActiveScene(SceneManager.CreateScene("UiKeyboardTests empty"));
            yield return SceneManager.UnloadSceneAsync(viewer.gameObject.scene);
            yield return UnityEngine.Resources.UnloadUnusedAssets();
        }

        /// <summary>
        /// NT7 (owner, 2026-10-26) in the HUD's real panel: a lift's name always shows, slanted along its line; an Area's
        /// name on the same spot moves to a nudge; a run's name blocked at its middle takes its next spot; a name with nowhere
        /// free hides; a still camera places them again without allocating.
        /// </summary>
        static IEnumerator NT7_NamesOnTheMapNeverOverlap(MountainHud hud)
        {
            var go = new UnityEngine.GameObject("NT7 label camera");
            var placement = new LabelPlacement();
            try
            {
                var camera = go.AddComponent<UnityEngine.Camera>();
                camera.enabled = false;
                go.transform.SetPositionAndRotation(new UnityEngine.Vector3(0, 1500, 0), UnityEngine.Quaternion.Euler(90, 0, 0));
                UnityEngine.Vector3 p = UnityEngine.Vector3.zero, q = new UnityEngine.Vector3(300, 0, 0);
                var lifts = new LandmarkLabelOverlay(hud.ContourLabelLayer, placement, LabelPlacement.Lifts, yields: false);
                var areas = new LandmarkLabelOverlay(hud.ContourLabelLayer, placement, LabelPlacement.Areas,
                                                     nudges: new[] { UnityEngine.Vector2.zero, new UnityEngine.Vector2(0, -24), new UnityEngine.Vector2(0, 24) });
                var trails = new LandmarkLabelOverlay(hud.ContourLabelLayer, placement, LabelPlacement.Trails);
                lifts.SetLabels(new[] { ("NT7 Lift", new[] { new MountainPlanner.Presentation.Design.MapLabelSpot(p, new UnityEngine.Vector3(-100, 0, -30), new UnityEngine.Vector3(100, 0, 30)) }) });
                areas.SetLandmarks(new[] { ("NT7 Area", p) });
                trails.SetLabels(new[]
                {
                    ("NT7 Long run", new[] { Flat(p), Flat(q) }),
                    ("NT7 Boxed in", new[] { Flat(p) }),
                });
                for (int f = 0; f < 3; f++)
                {
                    lifts.Update(camera, null, true);
                    areas.Update(camera, null, true);
                    trails.Update(camera, null, true);
                    placement.Place();
                    yield return Frames(1);
                }
                var root = hud.Document.rootVisualElement;
                Label Named(string text) => root.Query<Label>(className: "landmark-label").Where(l => l.text == text).First();
                bool Shown(string text) => Named(text).style.display == DisplayStyle.Flex;
                Assert.That(placement.Placed, Is.EqualTo(3), "the lift, the Area and the long run");
                Assert.That(Shown("NT7 Lift") && Shown("NT7 Area") && Shown("NT7 Long run"), Is.True);
                Assert.That(Shown("NT7 Boxed in"), Is.False, "nowhere free: hidden");
                float slant = Named("NT7 Lift").style.rotate.value.angle.value;
                Assert.That(UnityEngine.Mathf.Abs(slant), Is.EqualTo(16.7f).Within(1f), "slanted along the lift's line, reading left to right");
                Assert.That(Named("NT7 Area").style.translate.value.y.value, Is.Not.EqualTo(Named("NT7 Lift").style.translate.value.y.value).Within(1f),
                            "the Area's name moved off the lift's");
                Assert.That(Named("NT7 Long run").style.translate.value.x.value, Is.GreaterThan(Named("NT7 Lift").style.translate.value.x.value + 50),
                            "the run's name took its second spot");
                Assert.That((TestDelegate)placement.Place, new NUnit.Framework.Constraints.NotConstraint(new UnityEngine.TestTools.Constraints.AllocatingGCMemoryConstraint()));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                foreach (var layer in hud.Document.rootVisualElement.Query("landmark-labels").ToList())
                    if (layer.Q<Label>(className: "landmark-label")?.text.StartsWith("NT7 ") == true) layer.RemoveFromHierarchy();
            }
        }

        static MountainPlanner.Presentation.Design.MapLabelSpot Flat(UnityEngine.Vector3 at) =>
            new MountainPlanner.Presentation.Design.MapLabelSpot(at, at - new UnityEngine.Vector3(20, 0, 0), at + new UnityEngine.Vector3(20, 0, 0));
    }
}
