using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.UI.Tools;
using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>
    /// Bug Bash 2 BB104, a developer flag: <c>-snowbench &lt;out.json&gt; [-snowbenchguns N]</c> times the clicks a player
    /// makes with the snow gun tool on whatever game opens (a save with <c>-continue</c>, or <c>-drawnresort -gunline</c>):
    /// hydrants added to a water line one click each, then guns placed one click each beside the free hydrants, then
    /// every step undone. Each click goes through the tool as the pointer's does (<see cref="ClickAt"/>), and is timed
    /// three ways: the click itself, the slowest frame from the click until half a second after everything settled, and
    /// how long the settling took (the built work, the lift-and-trail network, the pipe network's solve and the trail
    /// snow layout). The game it opens is edited and put back; nothing is saved.
    /// </summary>
    public sealed partial class MountainViewer
    {
        void StartSnowBench(string[] args)
        {
            SlowLog.On = Array.IndexOf(args, "-slowlog") >= 0;
            int noteAt = Array.IndexOf(args, "-slowlogms");
            if (noteAt >= 0 && noteAt + 1 < args.Length && double.TryParse(args[noteAt + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double note) && note > 0)
            {
                SlowLog.On = true;
                SlowLog.NoteMs = note;
            }
            int i = Array.IndexOf(args, "-snowbench");
            if (i >= 0 && i + 1 < args.Length) StartCoroutine(RunSnowBench(args[i + 1], args));
        }

        /// <summary>Everything a snowmaking edit sets off has landed: the redraw, the network, the solve and the layout.</summary>
        bool SnowBenchSettled()
        {
            var net = Design?.Document?.Snow;
            if (WorkBusy || NetworkBusy || net == null) return false;
            if (_trailSnowJob != null || _trailSnowDirty || _trailSnowReady != null) return false;
            if (net.IsEmpty) return true;
            var s = _simNow;
            return _snowCompile == null && _simSnowNetSent && _snowNetBuilt != null && ReferenceEquals(_snowNetFor, net)
                && s?.Snowmaking != null && ReferenceEquals(s.Snowmaking.Graph, _snowNetBuilt.Graph) && !s.SnowSolvePending;
        }

        /// <summary>Counted for the benchmark: trail and lift redraws, designs sent to the worker, skier path and ski network builds.</summary>
        int _countBuilt, _countDesignsSent, _countSkierPaths, _countNetworks;

        IEnumerator RunSnowBench(string outPath, string[] args)
        {
            StartCoroutine(QuitAfter(1500));   // a bench that throws never holds the GPU past its slot
            while (_resort == null || !_resort.CoverReady.IsCompleted || WorkBusy || _tools == null || Design == null) yield return null;
            Ground.Start();
            float give = Time.unscaledTime + 300;
            while (!Ground.Ready && Time.unscaledTime < give) yield return null;
            if (!Ground.Ready) { Debug.LogError("[SnowBench] the ground lattice never came ready"); Application.Quit(1); yield break; }
            if (Array.IndexOf(args, "-gunline") >= 0) while (!_gunLineDone) yield return null;
            while (_simToRunning) yield return null;
            give = Time.unscaledTime + 120;
            while (!SnowBenchSettled() && Time.unscaledTime < give) yield return null;
            if (Camera != null) Camera.InputEnabled = false;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            for (int i = 0; i < 120; i++) yield return null;

            int gi = Array.IndexOf(args, "-snowbenchguns");
            int want = gi >= 0 && gi + 1 < args.Length && int.TryParse(args[gi + 1], out int asked) ? Mathf.Clamp(asked, 5, 400) : 50;
            var history = Design;
            var report = new SnowBenchReport
            {
                trails = history.Document.Trails.Count, lifts = history.Document.Lifts.Count,
                pipes = history.Document.Snow.Pipes.Count, nodes = history.Document.Snow.Nodes.Count, gunsBefore = history.Document.Snow.Guns.Count,
            };
            if (report.pipes == 0) { Debug.LogError("[SnowBench] this game has no water line (use a save with snowmaking, or -drawnresort -gunline)"); Application.Quit(1); yield break; }
            long startRevision = history.Revision;
            int steps = 0, rejected = 0;

            // One timed action: the click (or undo), then every frame until all of it settled and thirty frames more.
            var idle = new List<double>();
            IEnumerator Timed(Action act, List<double> click, List<double> worst, List<double> settle, Action<int> over)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                if (SlowLog.On) Debug.Log($"[Slow] frame {Time.frameCount}: a click");
                act();
                click.Add(watch.Elapsed.TotalMilliseconds);
                double slow = 0;
                int late = 0, after = 0;
                bool landed = false;
                float until = Time.unscaledTime + 20;
                while (after < 30 && Time.unscaledTime < until)
                {
                    yield return null;
                    double ms = Time.unscaledDeltaTime * 1000.0;
                    slow = Math.Max(slow, ms);
                    if (ms > report.frameBudgetMs) late++;
                    if (ms > report.frameBudgetMs && SlowLog.On) Debug.Log($"[Slow] frame {Time.frameCount - 1} took {ms:F1} ms in all");
                    if (!landed && SnowBenchSettled()) { landed = true; settle.Add(watch.Elapsed.TotalMilliseconds); }
                    if (landed) after++;
                }
                if (!landed) settle.Add(watch.Elapsed.TotalMilliseconds);
                worst.Add(slow);
                over(late);
            }

            // The frames with nothing going on, for comparison.
            for (int i = 0; i < 120; i++) { yield return null; idle.Add(Time.unscaledDeltaTime * 1000.0); }

            Hud.SetToolboxTab("snow");
            Hud.SetToolbox(true);
            _toolScripted = true;
            _tools.Choose(SnowGunTool.ToolId);
            var tool = (SnowGunTool)_tools.Active;

            // ---- Hydrants: one click each along the longest lines, until there are free hydrants enough for the guns.
            var hydrantClick = new List<double>(); var hydrantWorst = new List<double>(); var hydrantSettle = new List<double>();
            tool.Choose(GunModel.Stick20, 3);
            int Free()
            {
                var net = history.Document.Snow;
                int n = 0;
                foreach (var node in net.Nodes) if (node.Kind == SnowNodeKind.Hydrant && net.GunOn(node.Id) == null) n++;
                return n;
            }
            var byLength = new List<SnowPipe>(history.Document.Snow.Pipes);
            byLength.Sort((a, b) => SnowGeometry.Length(b.Route).CompareTo(SnowGeometry.Length(a.Route)));
            foreach (var line in byLength)
            {
                double len = SnowGeometry.Length(line.Route);
                for (double c = 6_000; c < len - 6_000 && Free() < want; c += 4_000)
                {
                    var pipe = history.Document.Snow.FindPipe(line.Id);
                    if (pipe == null || SnowSnap.TapProblem(history.Document.Snow, pipe, c) != null) continue;
                    var at = SnowSnap.Xz(SnowGeometry.At(pipe.Route, c));
                    long before = history.Revision;
                    yield return Timed(() => ClickAt(at), hydrantClick, hydrantWorst, hydrantSettle, late => report.hydrantFramesOver += late);
                    if (history.Revision != before) steps++; else rejected++;
                }
                if (Free() >= want) break;
            }

            // ---- Guns: one click each, 10 ft off its hydrant, as Place puts them.
            var gunClick = new List<double>(); var gunWorst = new List<double>(); var gunSettle = new List<double>();
            tool.Choose(GunModel.Stick20, 0);
            int built0 = _countBuilt, sent0 = _countDesignsSent, paths0 = _countSkierPaths, nets0 = _countNetworks;
            var points = new List<PointMm>();
            var aims = new List<int>();
            foreach (var pipe in history.Document.Snow.Pipes) AddSnowGuns.FillPoints(history.Document.Snow, pipe.Id, 3_048, points, aims);
            for (int i = 0; i < points.Count && gunClick.Count < want; i++)
            {
                var at = SnowSnap.Xz(points[i]);
                if (!_resort.Core.Contains(at)) continue;
                long before = history.Revision;
                yield return Timed(() => ClickAt(at), gunClick, gunWorst, gunSettle, late => report.gunFramesOver += late);
                if (history.Revision != before) steps++; else rejected++;
            }
            report.gunsPlaced = history.Document.Snow.Guns.Count - report.gunsBefore;
            report.gunBuiltRuns = _countBuilt - built0;
            report.gunDesignsSent = _countDesignsSent - sent0;
            report.gunSkierPathBuilds = _countSkierPaths - paths0;
            report.gunSkiNetworkBuilds = _countNetworks - nets0;
            _tools.Close();
            _toolScripted = false;
            Hud.SetToolbox(false);

            // ---- Undo: every step taken back, so the game is as it opened.
            var undoClick = new List<double>(); var undoWorst = new List<double>(); var undoSettle = new List<double>();
            for (int i = 0; i < steps && history.Revision != startRevision; i++)
                yield return Timed(() => history.Undo(), undoClick, undoWorst, undoSettle, late => report.undoFramesOver += late);

            var build = BuildInfo.Current;
            report.commit = build.commit;
            report.commitDirty = build.dirty;
            report.measuredUtc = DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture);
            report.gpu = SystemInfo.graphicsDeviceName;
            report.cpu = SystemInfo.processorType;
            report.development = Debug.isDebugBuild;
            report.site = _resort.Manifest.Site.Name;
            report.screen = $"{Screen.width}x{Screen.height}";
            report.quality = QualitySettings.names[QualitySettings.GetQualityLevel()];
            report.rejected = rejected;
            report.idleFrame = Stat.Of(idle);
            report.hydrantClick = Stat.Of(hydrantClick); report.hydrantWorstFrame = Stat.Of(hydrantWorst); report.hydrantSettled = Stat.Of(hydrantSettle);
            report.gunClick = Stat.Of(gunClick); report.gunWorstFrame = Stat.Of(gunWorst); report.gunSettled = Stat.Of(gunSettle);
            report.undoClick = Stat.Of(undoClick); report.undoWorstFrame = Stat.Of(undoWorst); report.undoSettled = Stat.Of(undoSettle);
            report.pass = report.gunsPlaced > 0 && report.gunWorstFrame.p95 <= report.frameBudgetMs && report.hydrantWorstFrame.p95 <= report.frameBudgetMs;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath)));
            File.WriteAllText(outPath, JsonUtility.ToJson(report, true));
            string Line(string what, Stat click, Stat worst, Stat settled, int over) => string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{0} x{1}: click p50 {2:F1} / p95 {3:F1} / max {4:F1} ms; slowest frame p50 {5:F1} / p95 {6:F1} / max {7:F1} ms ({8} frames over {9:F0} ms); settled p50 {10:F0} / p95 {11:F0} ms",
                what, click.count, click.p50, click.p95, click.max, worst.p50, worst.p95, worst.max, over, report.frameBudgetMs, settled.p50, settled.p95);
            Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "[SnowBench] {0}: {1} trails, {2} lifts, {3} water lines, {4} guns before; idle frame p50 {5:F1} / p95 {6:F1} ms; {7} rejected; {8}",
                report.site, report.trails, report.lifts, report.pipes, report.gunsBefore, report.idleFrame.p50, report.idleFrame.p95, rejected, report.pass ? "PASS" : "FAIL"));
            Debug.Log("[SnowBench] " + Line("hydrant", report.hydrantClick, report.hydrantWorstFrame, report.hydrantSettled, report.hydrantFramesOver));
            Debug.Log("[SnowBench] " + Line("gun", report.gunClick, report.gunWorstFrame, report.gunSettled, report.gunFramesOver));
            Debug.Log("[SnowBench] " + Line("undo", report.undoClick, report.undoWorstFrame, report.undoSettled, report.undoFramesOver));
            Debug.Log($"[SnowBench] over the {report.gunClick.count} gun clicks: {report.gunDesignsSent} designs sent to the simulation, {report.gunBuiltRuns} trail and lift redraws, " +
                      $"{report.gunSkiNetworkBuilds} ski network builds, {report.gunSkierPathBuilds} skier path builds");
            Application.Quit();
        }
    }

    /// <summary>
    /// Dev (-slowlog): names each main-thread step of a frame that took 4 ms or more, in the
    /// player's log, so a hitch says what it was (a release player has no profiler). Off, a lap is one test of a flag.
    /// </summary>
    static class SlowLog
    {
        public static bool On;
        /// <summary>A step this long is named (<c>-slowlogms</c> sets it).</summary>
        public static double NoteMs = 4;
        public static long Now => On ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        /// <summary>BB137: when set, every lap's time is added up by its name (-snowmaplap's per-step costs).</summary>
        public static System.Collections.Generic.Dictionary<string, double> Totals;
        /// <summary>BB137 round 2: when set, this frame's laps by name (-snowmaplap reads and clears it each frame).</summary>
        public static System.Collections.Generic.Dictionary<string, double> Frame;

        public static void Lap(ref long from, string what)
        {
            if (!On) return;
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            double ms = (now - from) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            from = now;
            if (Totals != null) { Totals.TryGetValue(what, out double t); Totals[what] = t + ms; }   // BB137: -snowmaplap's per-step sums
            if (Frame != null) { Frame.TryGetValue(what, out double t); Frame[what] = t + ms; }
            if (ms >= NoteMs) Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture, "[Slow] frame {0}: {1} {2:F1} ms", Time.frameCount, what, ms));
        }
    }

    /// <summary>-snowbench's report (BB104): the snow gun tool's clicks, timed on a whole game.</summary>
    [Serializable]
    public sealed class SnowBenchReport
    {
        public string schema = "mountain-planner-snow-edit-benchmark/1";
        public string commit, measuredUtc, gpu, cpu, site, screen, quality;
        public bool commitDirty, development, pass;
        public int trails, lifts, pipes, nodes, gunsBefore, gunsPlaced, rejected;
        /// <summary>The click itself (the tool's tick: the command and everything that follows it at once).</summary>
        public Stat hydrantClick, gunClick, undoClick;
        /// <summary>The slowest frame from the click until thirty frames after everything settled.</summary>
        public Stat hydrantWorstFrame, gunWorstFrame, undoWorstFrame;
        /// <summary>From the click until the redraw, the network, the solve and the trail snow layout had all landed.</summary>
        public Stat hydrantSettled, gunSettled, undoSettled;
        public Stat idleFrame;
        public int hydrantFramesOver, gunFramesOver, undoFramesOver;
        public float frameBudgetMs = 20;
        /// <summary>The work the gun clicks set off that isn't snowmaking's (none of it is a gun's to cause).</summary>
        public int gunDesignsSent, gunBuiltRuns, gunSkiNetworkBuilds, gunSkierPathBuilds;
    }
}
