using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using MountainPlanner.Simulation;
using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>
    /// Bug Bash 2 BB109 (owner 2026-12-15: "Switching grooming and snowmaking information either on the trail cards or in the
    /// analysis tab is laggy"): <c>-settingsbench &lt;out.json&gt;</c> times what a player does there, on whatever game
    /// opens (a copy of a save with <c>-continue</c>, or <c>-drawnresort -gunline</c>): a trail card's grooming and
    /// snowmaking menus, the same settings in the Grooming and Snowmaking tabs' rows, moving between the two tabs and
    /// moving the card between two trails, with the clock paused and then running. Every pick goes through the menu's own
    /// pick, as a click does. For each it records the pick itself, the slowest frame from the pick until thirty frames
    /// after everything it set off had landed, and how long that took; and it counts what the picks set off. Every step
    /// is undone at the end and nothing is saved. Run it in the GPU's measure lane; <c>-slowlog</c> names the slow steps.
    /// </summary>
    public sealed partial class MountainViewer
    {
        void StartSettingsBench(string[] args)
        {
            int i = Array.IndexOf(args, "-settingsbench");
            if (i >= 0 && i + 1 < args.Length) StartCoroutine(RunSettingsBench(args[i + 1], args));
        }

        IEnumerator RunSettingsBench(string outPath, string[] args)
        {
            StartCoroutine(QuitAfter(1500));
            while (_resort == null || !_resort.CoverReady.IsCompleted || WorkBusy || _tools == null || Design == null) yield return null;
            Ground.Start();
            float give = Time.unscaledTime + 300;
            while (!Ground.Ready && Time.unscaledTime < give) yield return null;
            if (!Ground.Ready) { Debug.LogError("[SettingsBench] the ground lattice never came ready"); Application.Quit(1); yield break; }
            if (Array.IndexOf(args, "-gunline") >= 0) while (!_gunLineDone) yield return null;
            while (_simToRunning) yield return null;
            give = Time.unscaledTime + 60;
            while (!SnowBenchSettled() && Time.unscaledTime < give) yield return null;
            if (Camera != null) Camera.InputEnabled = false;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            SendSim(SimCommandKind.Pause);
            for (int i = 0; i < 120; i++) yield return null;

            // Two built trails with grooming and snowmaking settings, ones that make snow first (their card and row have
            // every menu); the first is the one whose settings change.
            var ids = new List<ulong>();
            for (int want = 0; want < 2 && ids.Count < 2; want++)
                foreach (var row in _trailRows)
                {
                    if (ids.Count == 2) break;
                    if (!row.Built || ids.Contains(row.Id) || !TrailGroomingNow(row.Id).HasValue) continue;
                    var snow = TrailSnowmakingNow(row.Id);
                    if (snow.HasValue && (snow.Value.Make || want == 1)) ids.Add(row.Id);
                }
            if (ids.Count == 0) { Debug.LogError("[SettingsBench] this game has no built trail with grooming and snowmaking settings"); Application.Quit(1); yield break; }
            ulong id = ids[0], other = ids[ids.Count - 1];
            var history = Design;
            var report = new SettingsBenchReport { trails = history.Document.Trails.Count, lifts = history.Document.Lifts.Count, guns = history.Document.Snow.Guns.Count };
            int steps = 0;

            var idle = new List<double>();
            for (int i = 0; i < 120; i++) { yield return null; idle.Add(Time.unscaledDeltaTime * 1000.0); }
            report.idleFrame = Stat.Of(idle);

            // One timed pick: the pick, then every frame until all of it settled and thirty frames more.
            IEnumerator Run(string name, string clock, int reps, Func<int, bool> pick)
            {
                var s = new SettingsBenchSeries { name = name, clock = clock };
                var click = new List<double>(); var worst = new List<double>(); var settle = new List<double>();
                int built0 = _countBuilt, sent0 = _countDesignsSent, paths0 = _countSkierPaths, nets0 = _countNetworks;
                for (int i = 0; i < reps; i++)
                {
                    long before = history.Revision;
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    if (SlowLog.On) Debug.Log($"[Slow] frame {Time.frameCount}: {name}");
                    bool did = pick(i);
                    click.Add(watch.Elapsed.TotalMilliseconds);
                    if (!did) { s.refused++; continue; }
                    if (history.Revision != before) { steps++; s.designSteps++; }
                    double slow = 0;
                    int after = 0;
                    bool landed = false;
                    float until = Time.unscaledTime + 20;
                    while (after < 30 && Time.unscaledTime < until)
                    {
                        yield return null;
                        double ms = Time.unscaledDeltaTime * 1000.0;
                        slow = Math.Max(slow, ms);
                        if (ms > report.frameBudgetMs) s.framesOver++;
                        if (ms > report.frameBudgetMs && SlowLog.On) Debug.Log($"[Slow] frame {Time.frameCount - 1} took {ms:F1} ms in all");
                        if (!landed && SnowBenchSettled()) { landed = true; settle.Add(watch.Elapsed.TotalMilliseconds); }
                        if (landed) after++;
                    }
                    if (!landed) { settle.Add(watch.Elapsed.TotalMilliseconds); s.neverSettled++; }
                    worst.Add(slow);
                }
                s.click = Stat.Of(click); s.worstFrame = Stat.Of(worst); s.settled = Stat.Of(settle);
                s.builtRuns = _countBuilt - built0; s.designsSent = _countDesignsSent - sent0;
                s.skierPathBuilds = _countSkierPaths - paths0; s.skiNetworkBuilds = _countNetworks - nets0;
                report.series.Add(s);
                Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "[SettingsBench] {0}, {1} x{2}: pick p50 {3:F1} / max {4:F1} ms; slowest frame p50 {5:F1} / p95 {6:F1} / max {7:F1} ms ({8} frames over {9:F0} ms); settled p50 {10:F0} / p95 {11:F0} ms; " +
                    "{12} design steps, {13} designs sent, {14} trail and lift redraws, {15} ski network builds, {16} skier path builds; {17} refused, {18} never settled",
                    name, clock, s.worstFrame.count, s.click.p50, s.click.max, s.worstFrame.p50, s.worstFrame.p95, s.worstFrame.max, s.framesOver, report.frameBudgetMs, s.settled.p50, s.settled.p95,
                    s.designSteps, s.designsSent, s.builtRuns, s.skiNetworkBuilds, s.skierPathBuilds, s.refused, s.neverSettled));
            }

            for (int pass = 0; pass < 2; pass++)
            {
                string clock = pass == 0 ? "paused" : "running";
                int reps = pass == 0 ? 20 : 10;
                if (pass == 1) { SendSim(SimCommandKind.SetSpeed, 3); SendSim(SimCommandKind.Resume); }
                for (int i = 0; i < 30; i++) yield return null;

                // The trail card, More details open.
                Hud.SetAnalysis(false);
                Hud.SetTrailCardMoreForTest(true);
                Hud.OpenTrailCardFor(id);
                for (int i = 0; i < 30; i++) yield return null;
                yield return Run("card: grooming priority", clock, reps, i => Hud.PickMenuForCapture("trail-card-grooming-prio", 1 - i % 2));
                yield return Run("card: grooming setting", clock, reps, i => Hud.PickMenuForCapture("trail-card-grooming-set", 1 + i % 2));
                yield return Run("card: snow priority", clock, reps, i => Hud.PickMenuForCapture("trail-card-snow-prio", i % 2));
                yield return Run("card: snow target", clock, reps, i => Hud.PickMenuForCapture("trail-card-snow-target", i % 2));
                if (pass == 0) yield return Run("card: Make snow", clock, reps, i => Hud.PickMenuForCapture("trail-card-snow-make", 1 - i % 2));
                yield return Run("card: another trail", clock, reps, i => { Hud.OpenTrailCardFor(i % 2 == 0 ? other : id); return true; });
                Hud.CloseTrailCardIfOpen();

                // The same settings in the tabs' rows, and moving between the tabs.
                Hud.SetAnalysisTab("grooming");
                Hud.SetAnalysis(true);
                for (int i = 0; i < 60; i++) yield return null;
                yield return Run("Grooming tab: a row's priority", clock, reps, i => Hud.PickMenuForCapture("grooming-prio-*", 1 - i % 2));
                Hud.SetAnalysisTab("snow");
                for (int i = 0; i < 60; i++) yield return null;
                yield return Run("Snowmaking tab: a row's target", clock, reps, i => Hud.PickMenuForCapture("snowmaking-target-*", i % 2));
                yield return Run("tabs: Grooming and Snowmaking in turn", clock, reps, i => { Hud.SetAnalysisTab(i % 2 == 0 ? "grooming" : "snow"); return true; });
                Hud.SetAnalysis(false);
            }

            // Every step taken back, so the game is as it opened.
            SendSim(SimCommandKind.Pause);
            for (int i = 0; i < steps; i++) if (!history.Undo()) break;
            {
                float until = Time.unscaledTime + 30;
                yield return null;
                while (!SnowBenchSettled() && Time.unscaledTime < until) yield return null;
            }

            var build = BuildInfo.Current;
            report.commit = build.commit;
            report.commitDirty = build.dirty;
            report.measuredUtc = DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture);
            report.gpu = SystemInfo.graphicsDeviceName;
            report.cpu = SystemInfo.processorType;
            report.development = Debug.isDebugBuild;
            report.screen = $"{Screen.width}x{Screen.height}";
            report.quality = QualitySettings.names[QualitySettings.GetQualityLevel()];
            report.pass = true;
            foreach (var s in report.series) if (s.worstFrame.count == 0 || s.worstFrame.p95 > report.frameBudgetMs) report.pass = false;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath)));
            File.WriteAllText(outPath, JsonUtility.ToJson(report, true));
            Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture, "[SettingsBench] {0} trails, {1} lifts, {2} guns; idle frame p50 {3:F1} / p95 {4:F1} ms; {5}",
                report.trails, report.lifts, report.guns, report.idleFrame.p50, report.idleFrame.p95, report.pass ? "PASS" : "FAIL"));
            if (Flow.AppFlow.Instance != null) Flow.AppFlow.Instance.QuitScripted(0);
            else Application.Quit(0);
        }
    }

    /// <summary>-settingsbench's report (BB109): grooming and snowmaking settings changed and looked at, timed on a whole game.</summary>
    [Serializable]
    public sealed class SettingsBenchReport
    {
        public string schema = "mountain-planner-settings-benchmark/1";
        public string commit, measuredUtc, gpu, cpu, screen, quality;
        public bool commitDirty, development, pass;
        public int trails, lifts, guns;
        /// <summary>The target: no frame over this after a pick (0.3 §8.1's frame budget).</summary>
        public float frameBudgetMs = 20;
        public Stat idleFrame;
        public List<SettingsBenchSeries> series = new List<SettingsBenchSeries>();
    }

    [Serializable]
    public sealed class SettingsBenchSeries
    {
        public string name, clock;
        public Stat click, worstFrame, settled;
        public int framesOver, refused, neverSettled, designSteps, designsSent, builtRuns, skiNetworkBuilds, skierPathBuilds;
    }
}
