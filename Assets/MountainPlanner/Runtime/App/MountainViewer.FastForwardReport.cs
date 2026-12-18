using System;
using System.Globalization;
using System.IO;
using System.Text;
using MountainPlanner.Simulation;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace MountainPlanner.App
{
    /// <summary>
    /// Task 4.34, part B: a fast-forward run's report and the benchmark shelf's key.
    /// <list type="bullet">
    /// <item><c>-simto MM-DD -savequit &lt;name&gt;</c> writes <c>&lt;data&gt;/FastForward/&lt;name&gt;.md</c>, a short readable report
    /// (the snow at the base and the summit, each trail's conditions, the guests, each lift's state, the real time).</item>
    /// <item>The same run writes <c>&lt;name&gt;.key</c> beside the report. The key holds the simulation's build (the sidecar
    /// version, the pacing's hash, the Simulation and Domain assemblies) and the hash of every input the run gave the worker.</item>
    /// <item><c>-ffreport &lt;folder&gt;</c> puts both somewhere else.</item>
    /// <item><c>-shelfcheck &lt;key&gt;</c> opens a shelf save only if the game would build the same key. Otherwise it quits
    /// with exit code 3 (the demo then rebuilds the save), so a stale snapshot is never played.</item>
    /// <item><c>-shelfkey &lt;out&gt;</c> (AppFlow.ShelfKey) writes the build's half of the key without opening an area.</item>
    /// </list>
    /// </summary>
    public sealed partial class MountainViewer
    {
        /// <summary>The Simulation's state hash of the snow's inputs as last sent (the clone's; patches follow it).</summary>
        ulong _simSnowTerrainHash;
        /// <summary>The design revision last sent to the worker, by hash.</summary>
        /// <summary>The design last sent to the worker; its hash is the shelf's key (read when asked: BB104).</summary>
        SimDesign _simSentDesign;
        ulong _simSentRevisionHash => _simSentDesign?.RevisionHash ?? 0;
        ulong _simResortSeed;

        /// <summary>The build's half of the key: what the simulation is (its code, its numbers and its saved shape).</summary>
        internal static string BuildKeyText()
        {
            var t = new StringBuilder();
            t.Append("sidecar=").Append(SimSidecar.Version).Append('\n');
            t.Append("pacing=").Append(Pacing.Default.ContentsHash.ToString("X16")).Append('\n');
            t.Append("simulation=").Append(typeof(SimWorld).Assembly.ManifestModule.ModuleVersionId.ToString("N")).Append('\n');
            t.Append("domain=").Append(typeof(Domain.Design.DesignDocument).Assembly.ManifestModule.ModuleVersionId.ToString("N")).Append('\n');
            return t.ToString();
        }

        /// <summary>The run's half: every input the worker was given, by hash, and the run's own switches.</summary>
        string InputKeyText(string flagsAsSaved = null)
        {
            var t = new StringBuilder();
            void Line(string k, string v) => t.Append(k).Append('=').Append(v).Append('\n');
            Line("design", _simSentRevisionHash.ToString("X16"));
            Line("seed", _simResortSeed.ToString("X16"));
            Line("weather", _simWeather == null ? "none" : $"{_simWeather.RowsHash:X16} {(_simWeather.Generic ? "typical" : "own")} {_simWeather.BaseFeet}/{_simWeather.SummitFeet}");
            Line("weather-terrain", (_resort?.WeatherTerrain?.Hash ?? 0).ToString("X16"));
            Line("water-bodies", (_resort?.WaterBodies?.Hash ?? 0).ToString("X16"));
            Line("water-sources", (_waterSources?.Hash ?? 0).ToString("X16"));
            Line("snow-terrain", _simSnowTerrainHash.ToString("X16"));
            Line("trail-snow", _trailSnowSentHash.ToString("X16"));
            Line("snowmaking", (_snowNetBuilt?.Hash ?? 0).ToString("X16"));
            var args = Environment.GetCommandLineArgs();
            var flags = new StringBuilder();
            foreach (string f in new[] { "-simopen", "-snowseed", "-groomnever", "-groomers" })
            {
                int i = Array.IndexOf(args, f);
                if (i < 0) continue;
                flags.Append(f);
                if ((f == "-groomnever" || f == "-groomers") && i + 1 < args.Length) flags.Append(' ').Append(args[i + 1]);
                flags.Append(' ');
            }
            // A shelf save opens without the switches it was built with: the check keeps the saved ones.
            Line("flags", flagsAsSaved ?? flags.ToString().Trim());
            return t.ToString();
        }

        string KeyText(string date, string flagsAsSaved = null) => "date=" + date + "\n" + BuildKeyText() + InputKeyText(flagsAsSaved);

        static string FastForwardFolder(string[] args)
        {
            int i = Array.IndexOf(args, "-ffreport");
            if (i >= 0 && i + 1 < args.Length) return args[i + 1];
            return Path.Combine(Flow.AppFlow.DataRootFrom(args), "FastForward");
        }

        /// <summary>At the end of a <c>-simto</c> run: the report (and the key) under the save's name, or the date's.</summary>
        void WriteFastForwardReport(string when, string date, double seconds, int skips, int faceDays, bool cancelled)
        {
            var args = Environment.GetCommandLineArgs();
            if (_saveQuitName == null && Array.IndexOf(args, "-ffreport") < 0) return;
            string name = _saveQuitName ?? ("simto-" + date);
            string folder = FastForwardFolder(args);
            var s = _simNow;
            var r = new StringBuilder();
            r.Append("# Fast-forward: ").Append(_resort?.Manifest?.Site?.Name ?? "area").Append(" to ").Append(when).Append("\n\n");
            r.Append($"- **Real time:** {seconds:F0} s for {faceDays} game days ({skips} skips{(cancelled ? ", cancelled" : "")}); " +
                     $"{(PlainSkips ? "plain skips (-plainskips)" : $"quiet skips, the snow on {SkipThreads} threads")}\n");
            r.Append($"- **Game time:** {_simClock.Now} · {(s.Open ? "mountain open" : "mountain closed")} · {s.Phase}{(s.Phase == SeasonPhase.Season ? " day " + s.SeasonDay : "")}\n");
            r.Append($"- **Snow:** {BaseAndSummit()}; {SnowSummary()}\n");
            if (s.TrailFineCells > 0)
                r.Append($"- **Trail snow:** mean {s.TrailDepthMm / 25.4:F0} in, {s.TrailPackedPermille / 10}% packed; {s.TrailsCovered} covered, {s.TrailsMarginal} marginal, " +
                         $"{s.TrailsBare} bare, {s.TrailsReady} open{(s.LateSeason ? ", late season" : "")}; {s.TrailsGroomedToday} groomed today\n");
            var g = s.Guests;
            if (g != null)
            {
                int demand = 0, arrived = 0;
                for (int k = 0; k < g.Demand.Length; k++) { demand += g.Demand[k]; arrived += g.Arrived[k]; }
                r.Append($"- **Guests:** {g.SkierCount} skiing now; today's demand {demand}, arrived {arrived}, went home {g.WentHome}, left {g.Left}, stranded {g.Stranded}\n");
            }
            var doc = Design?.Current.Document;
            if (s.TrailCount > 0)
            {
                r.Append("\n## Trails\n\n| Trail | Conditions | Covered | Snow rating | Status |\n| --- | --- | --- | --- | --- |\n");
                for (int k = 0; k < s.TrailCount; k++)
                {
                    string tn = "?";
                    if (doc != null) tn = SimTrailName(s.TrailIds[k]) ?? tn;
                    var label = s.TrailLabelAt(k);
                    r.Append($"| {tn} | {(label == TrailSnowLabel.None ? "no snow squares" : label.ToString())}{(s.TrailWalkFtAt(k) > 0 ? $" (walk {s.TrailWalkFtAt(k)} ft)" : "")} " +
                             $"| {s.TrailCoverPct[k]}% | {RatingWords[s.TrailRatingAt(k)]} | {s.TrailStatus[k]} |\n");
                }
            }
            if (s.LiftCount > 0)
            {
                r.Append("\n## Lifts\n\n| Lift | Status | Running |\n| --- | --- | --- |\n");
                for (int k = 0; k < s.LiftCount; k++)
                {
                    string ln = "?";
                    if (doc != null) foreach (var l in doc.Lifts) if (l.Id.Value == s.LiftIds[k]) { ln = l.Name; break; }
                    r.Append($"| {ln} | {s.LiftStatus[k]} | {s.LiftStates[k]} |\n");
                }
            }
            string key = KeyText(date);
            r.Append("\n## Key\n\nA shelf save opens only while the game builds this key (`-shelfcheck`).\n\n```\n").Append(key).Append("```\n");
            try
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, name + ".md"), r.ToString());
                File.WriteAllText(Path.Combine(folder, name + ".key"), key);
                Debug.Log($"[FastForward] the report and key went to {Path.Combine(folder, name)}.md/.key");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("[FastForward] the report wasn't written: " + e.Message);
            }
        }

        // ---------- -shelfcheck: a stale snapshot is never played ----------

        string _shelfKeyPath;
        bool _shelfChecked;

        void NoteShelfCheck(string[] args)
        {
            int i = Array.IndexOf(args, "-shelfcheck");
            if (i >= 0 && i + 1 < args.Length) _shelfKeyPath = args[i + 1];
        }

        /// <summary>Once the clock is released (every input sent): the shelf save's key against the one the game builds now.</summary>
        void CheckShelf()
        {
            if (_shelfKeyPath == null || _shelfChecked || !_simHoldReleased || _simNow == null || _simNow.Held) return;
            _shelfChecked = true;
            string saved;
            try { saved = File.ReadAllText(_shelfKeyPath).Replace("\r\n", "\n"); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { saved = null; }
            string date = null, flags = "";
            if (saved != null)
                foreach (string line in saved.Split('\n'))
                {
                    if (line.StartsWith("date=")) date = line.Substring(5);
                    else if (line.StartsWith("flags=")) flags = line.Substring(6);
                }
            string now = date != null ? KeyText(date, flags) : null;
            if (saved != null && saved == now)
            {
                Debug.Log($"[Shelf] the save's key matches this build and its inputs: it opens ({_shelfKeyPath})");
                return;
            }
            var diff = new StringBuilder();
            if (saved == null) diff.Append("no key at " + _shelfKeyPath);
            else
            {
                var a = saved.Split('\n');
                var b = (now ?? "").Split('\n');
                for (int k = 0; k < Math.Max(a.Length, b.Length); k++)
                {
                    string x = k < a.Length ? a[k] : "", y = k < b.Length ? b[k] : "";
                    if (x != y) diff.Append($" [{x} → {y}]");
                }
            }
            Debug.LogError("[Shelf] this benchmark save is out of date, so it doesn't open:" + diff);
            SendSim(SimCommandKind.Pause);
            Application.Quit(3);
        }
    }
}
