using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MountainPlanner.UI.Hud;
using NUnit.Framework;

namespace MountainPlanner.Tests
{
    /// <summary>The Trailhead HUD's words and its names against the mockup (task P2-02).</summary>
    public sealed class HudTests
    {
        const string Mockup = "docs/plans/prototypes/ui-layout.html";
        const string Uxml = "Assets/MountainPlanner/Art/UI/Hud.uxml";
        /// <summary>The mockup's photo bar (task P2-07) and the flow's windows it shows (Credits) live in their own documents.</summary>
        static readonly string[] OtherUxml =
        {
            "Assets/MountainPlanner/Art/UI/Photo/Resources/MountainPlannerPhoto/Photo.uxml",
            "Assets/MountainPlanner/Art/UI/Flow/Resources/MountainPlannerFlow/Flow.uxml",
            "Assets/MountainPlanner/Art/UI/Photo/Resources/MountainPlannerPhoto/Ride.uxml",   // the ride bar (task 4.11 PR B)
        };

        [TestCase(0, "12:00", "AM")]
        [TestCase(5 * 3600 + 27 * 60 + 47, "05:27", "AM")]
        [TestCase(10 * 3600 + 30 * 60, "10:30", "AM")]
        [TestCase(12 * 3600, "12:00", "PM")]
        [TestCase(16 * 3600 + 30 * 60, "04:30", "PM")]
        [TestCase(23 * 3600 + 59 * 60 + 59, "11:59", "PM")]
        public void TheClockReadsAsTheMockups(int second, string hm, string ampm)
        {
            Assert.That(HudText.HoursMinutes(second), Is.EqualTo(hm));
            Assert.That(HudText.AmPm(second), Is.EqualTo(ampm));
            Assert.That(HudText.Seconds(second), Is.EqualTo(":" + (second % 60).ToString("D2")));
        }

        // 4.21 findings F1, F4: one status word for trails, lifts and later structures; placeholders until 4.07 and 4.11.
        [Test]
        public void StatusWordsCoverEveryStateAndPlansReadPlanned()
        {
            Assert.That(MountainPlanner.UI.OperatingStatusWords.All.Select(MountainPlanner.UI.OperatingStatusWords.Word),
                Is.EqualTo(new[] { "Open", "Scheduled", "On hold", "Closed", "Planned" }));
            Assert.That(MountainPlanner.UI.OperatingStatusWords.Placeholder(false), Is.EqualTo(MountainPlanner.UI.OperatingStatus.Planned));
            Assert.That(MountainPlanner.UI.OperatingStatusWords.Placeholder(true), Is.EqualTo(MountainPlanner.UI.OperatingStatus.Closed));
            Assert.That(MountainPlanner.UI.OperatingStatusWords.Bins().Select(b => b.Item2), Is.EqualTo(MountainPlanner.UI.OperatingStatusWords.All.Select(MountainPlanner.UI.OperatingStatusWords.Word)));
        }

        // 4.21 finding F5: the lift card's subtitle, the type as players say it, for every carrier the menu offers.
        [TestCase("detach-six:sessellift", "Detachable Six Pack")]
        [TestCase("detach-quad:sessellift", "Detachable Quad")]
        [TestCase("sessellift-fgq4", "Fixed-Grip Quad")]
        [TestCase("monta-fg4", "Fixed-Grip Quad")]
        [TestCase("sessellift-stern3", "Fixed-Grip Triple")]
        [TestCase("fixed-double:monta", "Fixed-Grip Double")]
        [TestCase("monta-tbar", "T-Bar")]
        [TestCase("monta-jbar", "J-Bar")]
        [TestCase("glidepath-carpet", "Magic Carpet")]
        [TestCase("glidepath-carpet-covered", "Magic Carpet")]
        [TestCase("glidepath-carpet2", "Double Magic Carpet")]
        [TestCase("gondola-8:monta", "Gondola")]
        [TestCase("tram-100:monta", "Aerial Tram")]
        [TestCase("detach-eight:monta", "Detachable Eight")]
        public void TheLiftCardNamesItsType(string catalogId, string name) =>
            Assert.That(MountainPlanner.UI.Tools.LiftTypeMenu.TypeName(catalogId), Is.EqualTo(name));

        // Owner's demo 111 (task 4.07 PR A2, 2026-11-15): a thaw's last few mm read as bare ground, as the layer draws them.
        [TestCase(9, 0.003f, true)]    // wet granular, 3 mm: bare, traces of wet granular
        [TestCase(9, 0.02f, true)]     // just under half cover (full white from 2 in since finding 2, 2026-11-15)
        [TestCase(9, 0.03f, false)]    // over half cover: wet granular
        [TestCase(1, 0.5f, false)]     // powder half a metre deep
        [TestCase(0, 0f, false)]       // bare ground is bare without traces
        public void ThinSnowReadsAsBareGround(int type, float metres, bool bare)
        {
            Assert.That(MountainPlanner.Presentation.InfoLegend.SnowReadsBare(type, metres), Is.EqualTo(bare));
            Assert.That(MountainPlanner.Presentation.InfoLegend.SnowBareBelowMetres,
                Is.EqualTo(MountainPlanner.Presentation.SurfaceStates.FullCoverMetres / 2), "half of the ground's full cover");
        }

        [Test]
        public void EveryCarrierHasATypeName()
        {
            foreach (var carrier in MountainPlanner.Domain.Design.LiftCatalogIds.Carriers)
                Assert.That(MountainPlanner.UI.Tools.LiftTypeMenu.TypeName(carrier + ":monta"), Is.Not.EqualTo("Lift"), carrier);
        }

        [Test]
        public void TwentyFourHourClock() => Assert.That(HudText.HoursMinutes(17 * 3600 + 5 * 60, twentyFour: true), Is.EqualTo("17:05"));

        [TestCase(2026, 244, 1, "Tue, Sep 1")]    // the mockup's day 1
        [TestCase(2026, 15, 137, "Thu, Jan 15")]  // the view's opening day; the mockup's p2 day 137
        [TestCase(2027, 1, 123, "Fri, Jan 1")]
        [TestCase(2028, 60, 182, "Tue, Feb 29")]  // a leap day
        [TestCase(2026, 243, 365, "Mon, Aug 31")] // the last day of the season that began 1 Sep 2025
        public void SeasonDaysAndDates(int year, int dayOfYear, int seasonDay, string date)
        {
            Assert.That(HudText.SeasonDay(year, dayOfYear), Is.EqualTo(seasonDay));
            Assert.That(HudText.Day(seasonDay), Is.EqualTo("Day " + seasonDay));
            Assert.That(HudText.Date(year, dayOfYear), Is.EqualTo(date));
        }

        [Test]
        public void TextIsMadeOnceAndKept()
        {
            Assert.That(HudText.HoursMinutes(3600), Is.SameAs(HudText.HoursMinutes(3600 + 59)));
            Assert.That(HudText.Date(2026, 15), Is.SameAs(HudText.Date(2026, 15)));
            Assert.That(HudText.Day(42), Is.SameAs(HudText.Day(42)));
        }

        [Test]
        public void TheSimulationsDayAndDateCells()
        {
            // Task 4.03 (TM-07, TM-08, TM-14): "Day 12" in the season, else the phase; the label date is a third of a month.
            Assert.That(HudText.SimDay(MountainPlanner.Simulation.SeasonPhase.Season, 12), Is.EqualTo("Day 12"));
            Assert.That(HudText.SimDay(MountainPlanner.Simulation.SeasonPhase.PreSeason, 0), Is.EqualTo("Pre-season"));
            Assert.That(HudText.SimDay(MountainPlanner.Simulation.SeasonPhase.Summer, 40), Is.EqualTo("Summer"));
            string date = HudText.SimDate(12, MountainPlanner.Simulation.MonthThird.Mid, MountainPlanner.Simulation.DayType.Weekend);
            Assert.That(date, Is.EqualTo("mid-Dec · Weekend"));
            Assert.That(HudText.SimDate(12, MountainPlanner.Simulation.MonthThird.Mid, MountainPlanner.Simulation.DayType.Weekend), Is.SameAs(date));
        }

        [Test]
        public void TheWeatherLineReadsBaseSummitAndTheSnowAhead()
        {
            Assert.That(HudText.WeatherLine(HudText.WholeDegrees(214, false), HudText.WholeDegrees(86, false), HudText.WholeSnow(38, false), false),
                        Is.EqualTo("21° · 9° · +4 in"));
            Assert.That(HudText.WeatherLine(22, 9, 0, false), Is.EqualTo("22° · 9°"), "no snow forecast: no snow part");
            Assert.That(HudText.WeatherLine(22, 9, -1, false), Is.EqualTo("22° · 9°"), "no forecast yet");
            int b = HudText.WholeDegrees(214, true), t = HudText.WholeDegrees(86, true);
            Assert.That((b, t), Is.EqualTo((-6, -13)));
            Assert.That(HudText.WholeSnow(38, true), Is.EqualTo(10));
            Assert.That(HudText.WeatherLine(b, t, 10, true), Is.EqualTo("\u22126° · \u221213° · +10 cm"), "a true minus sign");
            StringAssert.Contains("No snow forecast", HudText.WeatherTip(22, 9, 0, false));
            StringAssert.Contains("4 in of snow", HudText.WeatherTip(21, 9, 4, false));
            StringAssert.Contains("evening sheet", HudText.WeatherTip(21, 9, -1, false));
        }

        /// <summary>Every part the mockup names (data-ui) exists in the HUD with the same name, so the parity check can measure it.</summary>
        [Test]
        public void EveryMockupPartHasItsElement()
        {
            string mockup = File.ReadAllText(Mockup), uxml = File.ReadAllText(Uxml) + string.Concat(OtherUxml.Select(File.ReadAllText));
            var named = new HashSet<string>(Regex.Matches(uxml, "name=\"([^\"]+)\"").Cast<Match>().Select(m => m.Groups[1].Value));
            // Parts made in code: the HUD's tool tiles, the legend's lines and the Analysis line; the credits' hero and sections;
            // the tool window and its review (P3-06, ToolWindow); Analysis › Network's line (task P3-10); the lift card (task 4.11);
            // Analysis › Grooming's plates, the groomer cards and the trail card's grooming row (task 4.25 PR B); its More details fold (owner 2026-11-23).
            var made = new[] { "tool-", "toolwin", "review-", "analysis-empty", "credits-hero", "credits-data", "credits-picker", "credits-art", "credits-software", "network-", "lift-card", "grooming-", "groomer-", "trail-card-grooming", "trail-card-more",
                               "snowmaking-" };   // Analysis › Snowmaking's plate and tables (task 4.16 commit 4)
            var missing = Regex.Matches(mockup, "data-ui=\"([a-z0-9-]+)(?:\\$\\{[^}]*\\})?([a-z0-9-]*)\"").Cast<Match>()
                .Select(m => m.Groups[1].Value + m.Groups[2].Value)
                .Where(n => !n.EndsWith("-") && !named.Contains(n) && !made.Any(n.StartsWith))
                .Distinct().ToList();
            Assert.That(missing, Is.Empty, "mockup parts with no element of that name in Hud.uxml, Photo.uxml or Flow.uxml");
        }

        /// <summary>
        /// Task 4.16 commit 4: Analysis › Snowmaking has its own page (the placeholder line is gone), every part the mockup
        /// names for it is made by the tab's code under that name, and the mockup's fixture fills all three pages.
        /// </summary>
        [Test]
        public void TheSnowmakingTabFillsAndItsPlaceholderIsGone()
        {
            StringAssert.DoesNotContain("later update", MountainPlanner.UI.MountainHud.EmptyLine("snow"));
            string mockup = File.ReadAllText(Mockup);
            string view = File.ReadAllText("Assets/MountainPlanner/Runtime/UI/Hud/MountainHud.Snowmaking.cs");
            var parts = Regex.Matches(mockup, "data-ui=\"(snowmaking-[a-z0-9-]+)\"").Cast<Match>().Select(m => m.Groups[1].Value).Distinct().ToList();
            Assert.That(parts, Is.SupersetOf(new[] { "snowmaking-summary", "snowmaking-trails", "snowmaking-sources", "snowmaking-pumps", "snowmaking-problems", "snowmaking-empty" }));
            foreach (string part in parts) StringAssert.Contains("\"" + part + "\"", view, part + " has no element in the tab");
            foreach (string words in new[] { SnowTabModel.EmptyLine, SnowTabModel.TrailsFoot, SnowTabModel.SourcesFoot, SnowTabModel.PumpsFoot, SnowTabModel.ProblemsFoot })
                StringAssert.Contains(words.Replace("'", "\\'"), mockup.Replace("\\'", "'").Replace("'", "\\'"), "the tab's words are the mockup's");
            var m = SnowTabModel.Fixture(false);
            Assert.That(m.Empty, Is.False);
            Assert.That(m.RowsFor(SnowFilter.All).Count, Is.EqualTo(9), "eight trails and Not on a trail");
            Assert.That(m.Sources.Count + m.Pumps.Count, Is.EqualTo(7));
            Assert.That(m.Problems.Count, Is.EqualTo(3));
            Assert.That(m.Lead, Is.EqualTo("3 problems"));
        }

        [Test]
        public void EverySymbolHasItsVectorImages()
        {
            foreach (var symbol in HudIconLayers.All)
                foreach (var layer in symbol.Value)
                    Assert.That(File.Exists($"Assets/MountainPlanner/Art/UI/Icons/Resources/HudIcons/{layer.Image}.svg"), Is.True, layer.Image);
            string mockup = File.ReadAllText(Mockup);
            // The extractor leaves out the map pins' symbols (m-...): the game draws those from its own atlas.
            int symbols = Regex.Matches(mockup, "<symbol id=\"(?!m-)").Count;
            Assert.That(HudIconLayers.All.Count, Is.EqualTo(symbols), "re-run node tools/ui-parity/extract-icons.mjs after changing the mockup's symbols");
        }
    }
}
