using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using MountainPlanner.Domain.Water;
using MountainPlanner.Simulation;
using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>
    /// Task 4.10, the style tile's winter week. <c>-weekscan &lt;folder&gt;</c>: once the area's weather and water bodies are
    /// in, replays this game's own season (its season seed, its weather rows, its label year: the weather reads nothing
    /// else, WX-33/35) on a scratch world with no lifts, and writes <c>days.csv</c>, one row per face day: the label date,
    /// the weather events that began, each band's high and low, new snow and liquid at mid, the summit's top gust, the
    /// cloud through the ski day, and each lake's ice. It plays the game's own season seed (not <c>-lakereport</c>'s seed 0),
    /// so the days it names are the days the game plays. Nothing is saved; then it quits. Picks the week (plan step 1).
    /// </summary>
    public sealed partial class MountainViewer
    {
        internal void StartWeekScan(string[] args)
        {
            int i = Array.IndexOf(args, "-weekscan");
            if (i >= 0 && i + 1 < args.Length) StartCoroutine(WeekScan(Path.GetFullPath(args[i + 1])));
        }

        System.Collections.IEnumerator WeekScan(string folder)
        {
            float give = Time.unscaledTime + 10 * 60;
            while ((_resort == null || _resort.CoverReady == null || !_resort.CoverReady.IsCompleted || _simNow == null || _simNow.SeasonSeed == 0)
                   && Time.unscaledTime < give) yield return null;
            // A design with another resort seed (-drawnresort's, a save's) draws the season's seed again as it folds in
            // (SI-15): the seed is read only once the design is in and a later snapshot carries it.
            while ((WorkBusy || _drawnResortBuilding) && Time.unscaledTime < give) yield return null;
            for (int f = 0; f < 30; f++) yield return null;
            Directory.CreateDirectory(folder);
            if (_simNow == null || _simNow.SeasonSeed == 0) { Debug.LogError("[WeekScan] no simulation snapshot: nothing to scan"); Application.Quit(1); yield break; }
            var table = _resort.WaterBodies;
            var weather = _simWeather;
            var terrain = _resort.WeatherTerrain;
            ulong seed = _simNow.SeasonSeed;
            int year = _simNow.LabelYear;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var run = Task.Run(() => ScanSeason(table, weather, terrain, seed, year));
            while (!run.IsCompleted) yield return null;
            if (run.IsFaulted) { Debug.LogError($"[WeekScan] the season failed: {run.Exception}"); Application.Quit(1); yield break; }
            File.WriteAllText(Path.Combine(folder, "days.csv"), run.Result);
            File.WriteAllText(Path.Combine(folder, "site.txt"),
                $"area {_resort.Manifest?.PackageId}\nweather {(weather == null ? "none (stand-in hour)" : weather.Generic ? "typical mountain rows" : "the area's own rows")}\n" +
                $"season seed {seed:X16} (the game's, season {_simNow.SeasonNumber}, read at {_simClock.Now})\nlabel year {year}\nbands base {weather?.BaseFeet} ft, mid {weather?.MidFeet} ft, summit {weather?.SummitFeet} ft\n" +
                $"bodies {table?.Count ?? 0}\n");
            Debug.Log($"[WeekScan] season {seed:X16} scanned in {clock.Elapsed.TotalSeconds:F1} s: {folder}");
            Application.Quit();
        }

        /// <summary>The season, day by day, as CSV (temperatures °F, snow in, liquid in, gust mph, cloud ‰, ice in).</summary>
        internal static string ScanSeason(WaterBodyTable table, SimWeather weather, Domain.Weather.WeatherTerrain terrain, ulong seed, int labelYear)
        {
            var p = Pacing.Default;
            var w = new SimWorld(p, SimDesign.Empty(0), SimSite.None, labelYear, pinnedSeed: seed, weather: weather);
            if (terrain != null) w.ApplyNow(SimCommand.Of(SimCommandKind.SetWeatherTerrain, 0, terrain));
            if (table != null) w.ApplyNow(SimCommand.Of(SimCommandKind.SetWaterBodies, 0, table));
            var cal = new LabelCalendar(p);
            int days = cal.YearFaceDays;
            int bodies = table?.Count ?? 0;
            var inv = CultureInfo.InvariantCulture;
            var csv = new StringBuilder("day,month,dom,events,base_hi,base_lo,mid_hi,mid_lo,summit_hi,summit_lo,mid_snow_in,mid_liquid_in,summit_gust_mph,ski_cloud_permille");
            for (int b = 0; b < bodies; b++) csv.Append(",ice_").Append(b);
            csv.Append('\n');

            var s = new SimSnapshot(p);
            int[] hi = new int[3], lo = new int[3];
            int snow = 0, liquid = 0, gust = 0, cloudSum = 0, cloudHours = 0;
            var events = new StringBuilder();
            long seen = w.Events.Count;
            void Reset()
            {
                for (int k = 0; k < 3; k++) { hi[k] = int.MinValue; lo[k] = int.MaxValue; }
                snow = liquid = gust = cloudSum = cloudHours = 0;
                events.Clear();
            }
            Reset();
            SeasonRunner.Run(w, null, days * SimWorld.DayMs - SimWorld.HourMs, (i, x) =>
            {
                w.Write(s);
                Band(0, s.WeatherBase.Temp); Band(1, s.WeatherMid.Temp); Band(2, s.WeatherSummit.Temp);
                snow += s.WeatherMid.SnowTenthsIn;
                liquid += s.WeatherMid.Liquid;
                gust = Math.Max(gust, s.WeatherSummit.Gust);
                var h = w.WeatherNow;
                if (h.HourOfDay >= 9 && h.HourOfDay < 16) { cloudSum += h.Cloud; cloudHours++; }
                for (; seen < w.Events.Count; seen++)
                    if (w.Events.TryGet(seen, out var e) && e.Type == SimEventType.WeatherEventBegan)
                        events.Append(events.Length > 0 ? " " : "").Append((WeatherEventKind)e.Detail);
                if ((i + 1) % 24 != 0) return;
                int d = (int)(i / 24);
                csv.Append(d).Append(',').Append(cal.Month(d)).Append(',').Append(cal.Day(d)).Append(',').Append(events);
                for (int k = 0; k < 3; k++) csv.Append(',').Append((hi[k] / 10.0).ToString("0.0", inv)).Append(',').Append((lo[k] / 10.0).ToString("0.0", inv));
                csv.Append(',').Append((snow / 10.0).ToString("0.0", inv)).Append(',').Append((liquid / 100.0).ToString("0.00", inv))
                   .Append(',').Append((gust / 10.0).ToString("0", inv)).Append(',').Append(cloudHours > 0 ? cloudSum / cloudHours : -1);
                for (int b = 0; b < bodies; b++) csv.Append(',').Append((w.IceOf(b) / 100.0).ToString("0.00", inv));
                csv.Append('\n');
                Reset();
            });
            return csv.ToString();

            void Band(int k, int t) { if (t > hi[k]) hi[k] = t; if (t < lo[k]) lo[k] = t; }
        }
    }
}
