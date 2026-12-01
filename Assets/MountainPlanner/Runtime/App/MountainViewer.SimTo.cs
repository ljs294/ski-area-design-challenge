using System;
using System.Collections;
using System.Globalization;

using MountainPlanner.Domain.Design;
using MountainPlanner.Simulation;
using UnityEngine;
using UnityEngine.InputSystem;
using Debug = UnityEngine.Debug;

namespace MountainPlanner.App
{
    /// <summary>
    /// Task 4.07 PR A3: <c>-simto &lt;MM-DD&gt;</c>, the season without the drawing (owner, 2026-11-17: sim to mid-season, then
    /// look). The resort opens as usual; once the worker's snow is live the view stops drawing (the camera off, 10 frames a
    /// second, a plain line with the progress; End cancels) and the worker skips by Next month and Next third, then Skip to
    /// morning, until the date's morning. Then the drawing comes back, paused, to fly round and switch the Snow layer. It logs
    /// the real time it took and the snow (the base, the summit and the deepest cell). No seed: the snow the weather built
    /// from the bare October ground, unless the run also passes <c>-snowseed</c>.
    /// </summary>
    public sealed partial class MountainViewer
    {
        internal void StartSimTo(string[] args)
        {
            int i = Array.IndexOf(args, "-simto");
            if (i < 0 || i + 1 >= args.Length) return;
            if (PreviewSnowWanted)
            {
                Debug.LogWarning("[SimTo] -simto (and -savequit) don't run with -previewsnow: a preview's snow isn't simulated, so nothing runs on from it");
                return;
            }
            var parts = args[i + 1].Split('-');
            if (parts.Length != 2 || !int.TryParse(parts[0], out int month) || !int.TryParse(parts[1], out int day) || month < 1 || month > 12 || day < 1 || day > 31)
            {
                Debug.LogWarning($"[SimTo] '{args[i + 1]}' isn't a month-day (MM-DD, e.g. 02-01)");
                return;
            }
            // Task 4.07 B1 part 2c: -savequit <name> saves under that name at the date and quits (the save-and-reopen check).
            // Only with -data: a test run never writes into the player's own saves.
            int q = Array.IndexOf(args, "-savequit");
            if (q >= 0)
            {
                if (q + 1 >= args.Length || args[q + 1].StartsWith("-")) Debug.LogWarning("[SimTo] -savequit needs a save name");
                else if (Array.IndexOf(args, "-data") < 0) Debug.LogWarning("[SimTo] -savequit only runs with -data <scratch folder> (it never writes into your own saves)");
                else _saveQuitName = args[q + 1];
            }
            NoteTrailCardShots(args);   // task 4.07 B2: the trail cards' review pictures at the date
            // Task 4.08 B2a, dev only: -simdaily steps a morning at a time and logs each morning's trail snow and the
            // -groomnever runs' moguls (the mogul tuning: which mornings follow clear days).
            _simDaily = Array.IndexOf(args, "-simdaily") >= 0;
            _simToRunning = true;
            StartCoroutine(SimTo(month, day));
        }

        string _saveQuitName;

        /// <summary>-savequit: saves the design and its simulation under the name, logs the sizes, and quits.</summary>
        void SaveAndQuit(string when)
        {
            var open = Persistence.Saves.OpenDesign.Current;
            if (open == null && Design != null && _resort != null)
            {
                // A capture run's design (-drawnresort) lives in the session's own history: save that, as Save would.
                var m = _resort.Manifest;
                string heights = System.Linq.Enumerable.FirstOrDefault(m.Layers, l => l.Id == "heights-core")?.Sha256 ?? "";
                open = new Persistence.Saves.OpenDesign(Flow.AppFlow.DataRootFrom(Environment.GetCommandLineArgs()), m.PackageId, heights, Design.Document, Design.Terrain);
                open.Simulation = SimStateForSave;
            }
            bool ok = false;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                ok = open != null && open.SaveAs(_saveQuitName, Flow.DownloadService.UtcStamp(DateTime.UtcNow), BuildInfo.Current.version ?? "");
            }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning($"[SimTo] -savequit couldn't save: {e.Message}");
            }
            if (ok)
            {
                long folderBytes = 0;
                foreach (var f in new System.IO.DirectoryInfo(open.SaveFolder).GetFiles("*", System.IO.SearchOption.AllDirectories)) folderBytes += f.Length;
                Debug.Log($"[SimTo] saved \"{_saveQuitName}\" at {when} to {open.SaveFolder} in {clock.ElapsedMilliseconds} ms: {folderBytes / 1e6:F2} MB in all, " +
                          $"the simulation {LastSaveBytes / 1e6:F2} MB ({LastSaveBlocks}; the worker's copy {LastSaveWaitMs:F0} ms, encoded {LastSaveEncodeMs:F0} ms) " +
                          $"with {_simNow.TrailFineCells} trail snow cells ({_simNow.TrailBlocks} squares)");
            }
            else Debug.LogWarning($"[SimTo] -savequit: \"{_saveQuitName}\" wasn't saved");
            Application.Quit(ok ? 0 : 1);
        }

        /// <summary>A <c>-simto</c> run hasn't reached its date yet (a capture or <c>-shellcheck</c> waits for it).</summary>
        bool _simToRunning;

        IEnumerator SimTo(int month, int day)
        {
            while (_resort == null || !_resort.CoverReady.IsCompleted || WorkBusy || _sim == null || _simNow == null) yield return null;
            float give = Time.unscaledTime + 120;
            while ((_simNow.Held || !_simNow.SnowLive) && Time.unscaledTime < give) yield return null;
            var calendar = new LabelCalendar(Pacing.Default);
            int target = -1;
            for (int j = 0; j < calendar.YearFaceDays && target < 0; j++)
                if (calendar.Month(j) == month && calendar.Day(j) >= day) target = j;
            for (int j = 0; j < calendar.YearFaceDays && target < 0; j++)
                if (calendar.Month(j) == month) target = j;   // past the month's last label day: its last
            if (target < 0)
            {
                Debug.LogWarning($"[SimTo] {MonthName(month)} isn't in the label year");
                _simToRunning = false;
                yield break;
            }
            string goal = $"{MonthName(month)} {calendar.Day(target)}";
            int Now() => (int)(_simNow.FaceMs / SimWorld.DayMs % calendar.YearFaceDays);
            int start = Now();
            Debug.Log($"[SimTo] from {Label(calendar, start)} (face day {start}) to {goal} (face day {target}), snow {(_simNow.SnowLive ? "live" : "not live")}");

            // Task 4.34: the skip dialog freezes the world for the whole run (one dialog across the chain of skips);
            // -plainskips keeps the run as it was (the camera off, a line of progress) for the before-and-after numbers.
            var cam = UnityEngine.Camera.main;
            bool camWas = cam != null && cam.enabled;
            int rateWas = Application.targetFrameRate;
            if (PlainSkips)
            {
                if (cam != null) cam.enabled = false;
                Application.targetFrameRate = 10;
            }
            else
            {
                FastForwardGoal = goal;
                FastForwardFromMs = _simNow.FaceMs;
                FastForwardToMs = (long)target * SimWorld.DayMs + (_simNow.FaceMs / SimWorld.DayMs / calendar.YearFaceDays) * calendar.YearFaceDays * SimWorld.DayMs;
                FastForwardHeld = true;
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int skips = 0;
            bool cancelled = false;
            // Task 4.08 B2a, dev only: -simopen opens the mountain first (a new game starts closed: no season, no guests and
            // no traffic until the player opens it, TM-11 v2), so a run to a date shows the skiers' wear and moguls.
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-simopen") >= 0 && !_simNow.Open)
            {
                SendSim(SimCommandKind.SetMountainOpen, 1);
                Debug.Log("[SimTo] -simopen: the mountain opens (dev)");
            }
            SendSim(SimCommandKind.Resume);
            while (!cancelled)
            {
                int now = Now();
                if (now >= target) break;
                var kind = _simDaily ? SimCommandKind.SkipToMorning
                         : calendar.NextMonthStart(now) <= target ? SimCommandKind.SkipToNextMonth
                         : calendar.NextThirdStart(now) <= target ? SimCommandKind.SkipToNextThird
                         : SimCommandKind.SkipToMorning;
                long before = _simNow.Tick;
                SendSim(kind);
                skips++;
                while (_simNow.Tick == before || _simNow.Skip != SkipKind.None)
                {
                    int done = Math.Max(0, Now() - start), all = Math.Max(1, target - start);
                    if (PlainSkips)
                    {
                        _toast = $"Simulating to {goal} · now {Label(calendar, Now())} · {100 * done / all} % · {clock.Elapsed.TotalSeconds:F0} s · End cancels";
                        _toastUntil = Time.unscaledTime + 1;
                    }
                    var keys = Keyboard.current;
                    if (FastForwardCancelled) cancelled = true;   // the dialog's Cancel (it has sent the cancel itself)
                    else if (keys != null && keys.endKey.wasPressedThisFrame)
                    {
                        SendSim(SimCommandKind.CancelSkip);
                        cancelled = true;
                    }
                    yield return null;
                }
                if (_simDaily && !cancelled)
                {
                    for (int f = 0; f < 10 || (_resort.States.TilesWaiting > 0 && f < 300); f++) yield return null;   // the morning's tiles on screen
                    LogMorning(Label(calendar, Now()));
                }
            }
            SendSim(SimCommandKind.Pause);
            if (PlainSkips)
            {
                if (cam != null) cam.enabled = camWas;
                Application.targetFrameRate = rateWas;
            }
            FastForwardHeld = false;   // the dialog closes and the world draws again
            // The worker stages every changed tile while paused; give the screen a moment to take them all. Task 4.34: a quiet
            // skip stages the whole field when it lands, so wait until the worker owes the screen nothing (the report and the
            // save read the screen's snow).
            for (int f = 0; f < 30 || ((_resort.States.TilesWaiting > 0 || (_sim?.ScreenOwed ?? 0) > 0) && f < 3000); f++) yield return null;
            Debug.Log($"[SimTo] {(cancelled ? "cancelled at" : "reached")} {Label(calendar, Now())} ({_simClock.Now}) in {clock.Elapsed.TotalSeconds:F0} s real time, {skips} skips, "
                      + $"{Math.Max(0, Now() - start)} face days; {SnowSummary()}; {BaseAndSummit()}");
            if (_simNow.TrailFineCells > 0)
                Debug.Log($"[TrailSnow] at {Label(calendar, Now())}: {_simNow.TrailBlocks} trail squares, {_simNow.TrailBlocksGroomed} machine groomed and {_simNow.TrailBlocksPowder} powder in the " +
                          $"Snow conditions layer; mean depth {_simNow.TrailDepthMm / 25.4:F0} in, {_simNow.TrailPackedPermille / 10}% packed, " +
                          $"{_simNow.TrailsGroomedToday} trails groomed today; the last night's pass worked {_simNow.TrailBlocksLastGroom} squares on {_simNow.TrailsLastGroom} trails");
            if (_simNow.TrailFineCells > 0) LogTrailBoard(Label(calendar, Now()));
            if (_simNow.TrailFineCells > 0) LogTrailMoguls(Label(calendar, Now()));
            // Task 4.08 B2a, dev only: -simhour HH runs the day on at the top speed to that hour and logs the guests and the
            // trails' traffic and moguls there (the mornings are before the lifts open).
            int hourAt = Array.IndexOf(Environment.GetCommandLineArgs(), "-simhour");
            if (hourAt >= 0 && !cancelled && hourAt + 1 < Environment.GetCommandLineArgs().Length
                && int.TryParse(Environment.GetCommandLineArgs()[hourAt + 1], out int hour) && hour > 0 && hour < 24)
            {
                int dayNow = _simClock.Now.DayOfYear;
                SendSim(SimCommandKind.Resume);
                SendSim(SimCommandKind.SetSpeed, 4);
                float until = Time.unscaledTime + 900;
                while (_simClock.Now.DayOfYear == dayNow && _simClock.Now.SecondOfDay < hour * 3600 && Time.unscaledTime < until) yield return null;
                SendSim(SimCommandKind.Pause);
                for (int f = 0; f < 30 || (_resort.States.TilesWaiting > 0 && f < 600); f++) yield return null;
                var g = _simNow.Guests;
                int demand = 0, arrived = 0;
                if (g != null) for (int k = 0; k < g.Demand.Length; k++) { demand += g.Demand[k]; arrived += g.Arrived[k]; }
                Debug.Log($"[SimHour] {_simClock.Now}: guests demand {demand}, arrived {arrived}, skiers {g?.SkierCount}, lift capacity {g?.LiftCapacity}, " +
                          $"terrain {g?.TerrainCapacity}, closed {g?.ArrivedClosed}, home {g?.WentHome}, stranded {g?.Stranded}, left {g?.Left}");
                var lifts = new System.Text.StringBuilder("[SimHour] lifts:");
                for (int k = 0; k < _simNow.LiftCount; k++) lifts.Append($" {_simNow.LiftStatus[k]}/{_simNow.LiftOpen[k]}/{_simNow.LiftStates[k]}");
                lifts.Append("; trails:");
                for (int k = 0; k < _simNow.TrailCount; k++) lifts.Append($" {_simNow.TrailStatus[k]}");
                Debug.Log(lifts.ToString());
                LogTrailMoguls($"{Label(calendar, Now())} {_simClock.Now}");
                if (_saveQuitName == null && _cardShotsDir == null && Application.isBatchMode) { Application.Quit(); yield break; }
            }
            // Task 4.34: the run's report and the shelf's key (with -savequit, or -ffreport).
            WriteFastForwardReport(Label(calendar, Now()), $"{month:D2}-{day:D2}", clock.Elapsed.TotalSeconds, skips, Math.Max(0, Now() - start), cancelled);
            Toast(cancelled ? $"Stopped at {Label(calendar, Now())}" : $"{goal}: paused");
            _simToRunning = false;
            if (_saveQuitName != null && !cancelled) SaveAndQuit(Label(calendar, Now()));
            else if (_cardShotsDir != null && !cancelled) StartCoroutine(TrailCardShots(_cardShotsDir));
        }

        static string MonthName(int month) => CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(month);

        static string Label(LabelCalendar calendar, int faceDay) => $"{MonthName(calendar.Month(faceDay))} {calendar.Day(faceDay)}";

        /// <summary>The snow at the core's lowest and highest ground (the base and the summit), in inches.</summary>
        string BaseAndSummit()
        {
            var field = _resort?.States?.Snow;
            if (field == null) return "";
            var ring = _resort.Ring;
            var core = _resort.Core;
            float low = float.MaxValue, high = float.MinValue, lowDepth = 0, highDepth = 0;
            for (int j = 0; j < field.Height; j++)
            {
                float z = ring.yMin + (j + 0.5f) * field.CellMetres;
                if (z < core.yMin || z > core.yMax) continue;
                for (int i = 0; i < field.Width; i++)
                {
                    float x = ring.xMin + (i + 0.5f) * field.CellMetres;
                    if (x < core.xMin || x > core.xMax) continue;
                    float h = _resort.Surface.HeightAt(x, z);
                    if (h < low) { low = h; lowDepth = field[i, j]; }
                    if (h > high) { high = h; highDepth = field[i, j]; }
                }
            }
            return $"the base ({low / 0.3048f:F0} ft) {lowDepth / 0.0254f:F0} in, the summit ({high / 0.3048f:F0} ft) {highDepth / 0.0254f:F0} in";
        }

        /// <summary>
        /// Task 4.07 B1 part 2b: each trail's board at the end of the run, by name: its SN-20 v3 label, its walk (late season),
        /// its covered share and its snow rating, and whether it's open. Once per run, so the strings don't matter.
        /// </summary>
        static readonly string[] RatingWords = { "Poor", "Fair", "Good", "Excellent" };

        void LogTrailBoard(string when)
        {
            var s = _simNow;
            var doc = Design?.Current.Document;
            var line = new System.Text.StringBuilder();
            line.Append($"[TrailBoard] at {when}: {s.TrailsCovered} covered, {s.TrailsMarginal} marginal, {s.TrailsBare} bare, " +
                        $"{s.TrailsReady} open{(s.LateSeason ? ", late season" : "")}");
            for (int k = 0; k < s.TrailCount; k++)
            {
                string name = "?";
                if (doc != null)
                    foreach (var t in doc.Trails)
                        if (t.Id.Value == s.TrailIds[k]) { name = t.Name; break; }
                var label = s.TrailLabelAt(k);
                line.Append(System.Environment.NewLine).Append("  ").Append(name).Append(": ").Append(label == TrailSnowLabel.None ? "no snow squares" : label.ToString());
                if (s.TrailWalkFtAt(k) > 0) line.Append($" · walk {s.TrailWalkFtAt(k)} ft");
                line.Append($" · {s.TrailCoverPct[k]}% covered · {RatingWords[s.TrailRatingAt(k)]} · {s.TrailStatus[k]}");
            }
            Debug.Log(line.ToString());
        }

        /// <summary>
        /// Task 4.08 B2a (the SN-17 v3 tuning, MogulsPerKPasses): each built trail's moguls and traffic at the end of the run,
        /// read from the screen's fine snow over its painted footprint, a point a metre: the share of its points the screen
        /// holds, the share groomed, the mean passes, and on its pitches of 30 % and steeper (where moguls form) their share
        /// and the mean and largest amount (0-1). Once per run.
        /// </summary>
        void LogTrailMoguls(string when)
        {
            var doc = Design?.Current.Document;
            if (doc == null || _resort?.States?.Fine == null || _resort?.Surface == null) { Debug.Log($"[Moguls] at {when}: no fine snow to read"); return; }
            var line = new System.Text.StringBuilder();
            line.Append($"[Moguls] at {when}, MogulsPerKPasses {Pacing.Default.MogulsPerKPasses}:");
            foreach (var t in doc.Trails)
            {
                string s = TrailMogulStats(t);
                if (s != null) line.Append(System.Environment.NewLine).Append("  ").Append(t.Name ?? "?").Append(": ").Append(s);
                string bands = s != null ? TrailPitchBands(t) : null;
                if (bands != null) line.Append(System.Environment.NewLine).Append("    by pitch: ").Append(bands);
            }
            Debug.Log(line.ToString());
        }

        bool _simDaily;

        /// <summary>Task 4.08 B2a, -simdaily: a morning's line: the trail snow (Snow conditions squares) and the moguls on
        /// each -groomnever run.</summary>
        void LogMorning(string when)
        {
            var s = _simNow;
            var line = new System.Text.StringBuilder();
            line.Append($"[Morning] {when} ({_simClock.Now}): {s.TrailBlocksPowder} of {s.TrailBlocks} trail squares powder, {s.TrailBlocksGroomed} groomed, " +
                        $"{s.TrailPackedPermille / 10}% packed, mean depth {s.TrailDepthMm / 25.4:F0} in");
            var g = s.Guests;
            if (g != null)
            {
                int demand = 0, arrived = 0;
                for (int k = 0; k < g.Demand.Length; k++) { demand += g.Demand[k]; arrived += g.Arrived[k]; }
                line.Append($"; guests: demand {demand}, arrived {arrived}, skiers {g.SkierCount}, lift capacity {g.LiftCapacity}, terrain {g.TerrainCapacity}, bases {g.Bases}, closed {g.ArrivedClosed}, home {g.WentHome}");
            }
            var doc = Design?.Current.Document;
            var never = DevGroomNever;
            if (doc != null && never.Count > 0 && _resort?.States?.Fine != null && _resort?.Surface != null)
                foreach (var t in doc.Trails)
                    if (t.Name != null && never.Contains(t.Name)) line.Append("; ").Append(t.Name).Append(": ").Append(TrailMogulStats(t) ?? "none");
            Debug.Log(line.ToString());
        }

        /// <summary>A built trail's moguls and traffic, read from the screen's fine snow over its painted footprint, a point a
        /// metre (null for no footprint).</summary>
        /// <summary>Owner 2026-11-26 (size by run, likelier on steeper ground): a trail's moguls by its local pitch (under 20 %,
        /// 20-30, 30-50, 50-80, 80 %+, plan v9: the pitch along the trail, the direction its ribbon's rows count, over ±2 m of
        /// the edited ground), its share of the trail, the share with moguls, their mean amount, and the drawn size (the
        /// height MogulLight gives the amount on that pitch, and the ribbon's spacing down and across). Null for no footprint.</summary>
        string TrailPitchBands(Trail t)
        {
            var fine = _resort.States.Fine;
            var ground = _resort.Surface;
            if (t.Stage != WorkStage.Built || t.Shape == null || t.Shape.Mask.IsEmpty) return null;
            const int Step = 4;
            var mask = t.Shape.Mask;
            float[] edge = { 0.2f, 0.3f, 0.5f, 0.8f };
            string[] name = { "<20", "20-30", "30-50", "50-80", "80+" };
            var pts = new int[5]; var mog = new int[5]; var amt = new float[5]; var hgt = new float[5]; var spc = new float[5]; var acr = new float[5]; var spn = new int[5];
            int all = 0;
            for (int j = mask.Row0; j < mask.RowEnd; j += Step)
            {
                var row = mask.Row(j);
                for (int s = 0; s < row.Count; s += 2)
                    for (int i = row[s] + ((Step - (row[s] % Step)) % Step); i < row[s + 1]; i += Step)
                    {
                        float x = TrailMask.CentreMm(i) / 1000f, z = TrailMask.CentreMm(j) / 1000f;
                        var st = fine.StateAt(x, z);
                        if (st.Type < 0) continue;
                        float gx = (ground.HeightAt(x + 2, z) - ground.HeightAt(x - 2, z)) / 4, gz = (ground.HeightAt(x, z + 2) - ground.HeightAt(x, z - 2)) / 4;
                        float g = Mathf.Sqrt(gx * gx + gz * gz), spacing = 0, across = 0;
                        if (_trailMap != null && _trailMap.RibbonAt(x, z, out var ribbon) && ribbon.Seed != 0)
                        {
                            spacing = ribbon.Spacing;
                            across = (float)Domain.Design.TrailSurface.MogulAcrossShare * spacing;
                            float down = Mathf.Sqrt(ribbon.RowsEast * ribbon.RowsEast + ribbon.RowsNorth * ribbon.RowsNorth);
                            if (down > 1e-6f) g = Mathf.Abs(gx * ribbon.RowsEast + gz * ribbon.RowsNorth) / down;   // along the trail
                        }
                        int k = 0;
                        while (k < 4 && g >= edge[k]) k++;
                        all++; pts[k]++;
                        if (st.Moguls < 3) continue;
                        mog[k]++;
                        float a = st.Moguls / 255f;
                        amt[k] += a;
                        hgt[k] += MountainPlanner.Presentation.MogulLight.HeightMetres(a, g);
                        if (spacing > 0) { spc[k] += spacing; acr[k] += across; spn[k]++; }
                    }
            }
            if (all == 0) return null;
            var o = new System.Text.StringBuilder();
            for (int k = 0; k < 5; k++)
            {
                if (pts[k] == 0) continue;
                if (o.Length > 0) o.Append("; ");
                o.Append(FormattableString.Invariant($"{name[k]} % pitch {100f * pts[k] / all:F0} % of it, moguls on {100f * mog[k] / pts[k]:F0} %"));
                if (mog[k] > 0)
                    o.Append(FormattableString.Invariant($" (mean {amt[k] / mog[k]:F2}, {hgt[k] / mog[k]:F2} m tall, {(spn[k] > 0 ? spc[k] / spn[k] : 0):F1} m apart down, {(spn[k] > 0 ? acr[k] / spn[k] : 0):F1} across)"));
            }
            return o.ToString();
        }

        string TrailMogulStats(Trail t)
        {
            var fine = _resort.States.Fine;
            var ground = _resort.Surface;
            if (t.Stage != WorkStage.Built || t.Shape == null || t.Shape.Mask.IsEmpty) return null;
            const int Step = 4;   // mask cells (¼ m): a point a metre, the fine cell
            var mask = t.Shape.Mask;
            int points = 0, held = 0, groomed = 0, steep = 0, mogul = 0, top = 0;
            long passes = 0;
            float sum = 0, validSum = 0, spacingSum = 0;
            int ribbon = 0, weak = 0;
            for (int j = mask.Row0; j < mask.RowEnd; j += Step)
            {
                var row = mask.Row(j);
                for (int s = 0; s < row.Count; s += 2)
                    for (int i = row[s] + ((Step - (row[s] % Step)) % Step); i < row[s + 1]; i += Step)
                    {
                        points++;
                        float x = TrailMask.CentreMm(i) / 1000f, z = TrailMask.CentreMm(j) / 1000f;
                        var st = fine.StateAt(x, z);
                        if (st.Type < 0) continue;
                        held++;
                        if (st.Groomed) groomed++;
                        passes += st.Passes;
                        float gx = (ground.HeightAt(x + 2, z) - ground.HeightAt(x - 2, z)) / 4, gz = (ground.HeightAt(x, z + 2) - ground.HeightAt(x, z - 2)) / 4;
                        if (gx * gx + gz * gz < 0.09f) continue;
                        steep++;
                        if (st.Moguls < 3) continue;
                        mogul++;
                        sum += st.Moguls / 255f;
                        // the ribbon the shader lays them on: its hold fades their height, shade and troughs
                        if (_trailMap != null && _trailMap.RibbonAt(x, z, out var read))
                        {
                            ribbon++; validSum += read.Hold; spacingSum += read.Spacing;
                            if (read.Hold < 0.5f) weak++;
                        }
                        top = Math.Max(top, st.Moguls);
                    }
            }
            if (points == 0) return null;
            return FormattableString.Invariant(
                $"{points} points, {100f * held / points:F0} % held, {(held > 0 ? 100f * groomed / held : 0):F0} % groomed, mean passes {(held > 0 ? (float)passes / held : 0):F0}; ") +
                FormattableString.Invariant($"{(held > 0 ? 100f * steep / held : 0):F0} % at 30 %+, of which {(steep > 0 ? 100f * mogul / steep : 0):F0} % moguls, mean {(mogul > 0 ? sum / mogul : 0):F2}, largest {top / 255f:F2}") +
                FormattableString.Invariant($"; ribbon on {(mogul > 0 ? 100f * ribbon / mogul : 0):F0} %, hold mean {(ribbon > 0 ? validSum / ribbon : 0):F2} ({(ribbon > 0 ? 100f * weak / ribbon : 0):F0} % under 0.5), spacing {(ribbon > 0 ? spacingSum / ribbon : 0):F1} m");
        }
    }
}
