using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Presentation;
using MountainPlanner.Presentation.Lifts;
using MountainPlanner.Simulation;
using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>
    /// -groomshots &lt;folder&gt; (task 4.25 PR A review), with -drawnresort -simto and, for the groomed set, -groomers N: once
    /// the season has skipped to its morning, the resort and its two longest runs from far to close on the snow surface,
    /// each with and without the Snow conditions layer, then Analysis › Trails and the longest run's card. Run once with
    /// groomers and once without, the same views show what the night's grooming did. Every number in the log comes from
    /// the worker's snapshot.
    /// </summary>
    public sealed partial class MountainViewer
    {
        void StartGroomShots(string[] args)
        {
            int i = Array.IndexOf(args, "-groomshots");
            if (i >= 0 && i + 1 < args.Length) StartCoroutine(GroomShots(args[i + 1]));
            int d = Array.IndexOf(args, "-groomdots");
            if (d >= 0 && d + 1 < args.Length) StartCoroutine(GroomDots(args[d + 1]));
            int gl = Array.IndexOf(args, "-groomlights");   // task 4.33 Gate 4 PR B
            if (gl >= 0 && gl + 1 < args.Length) StartCoroutine(GroomLightShots(args[gl + 1]));
            int gc = Array.IndexOf(args, "-groomlightcost");
            if (gc >= 0 && gc + 1 < args.Length)
            {
                GroomerLightsOff = true;   // no lamp until the check's first lights-on round, at full speed: the log's first-light trace (the warm-up at load)
                StartCoroutine(GroomLightCost(args[gc + 1]));
            }
            int gm = Array.IndexOf(args, "-groommovie");   // task 4.33 Gate 4
            if (gm >= 0 && gm + 1 < args.Length) StartCoroutine(GroomMovie(args[gm + 1]));
            int gt = Array.IndexOf(args, "-groomtab");   // task 4.25 PR B
            if (gt >= 0 && gt + 1 < args.Length) StartCoroutine(GroomTab(args[gt + 1]));
        }

        /// <summary>The capture's groomer to show hovered (−1: the pointer's, as in play).</summary>
        int _groomerForceHover = -1;

        /// <summary>
        /// -groomdots &lt;folder&gt; (GO-13 review), with -drawnresort -simto -groomers N: the clock runs at 8× from the season
        /// skip until a groomer works in the dark, then pauses for the dots: the resort, the working groomer from far to close
        /// (with and without its hover label), then on to the morning for the groomers parked at the depot. Task 4.33 Gate 4:
        /// the groomers are their machines now, so the closest views show the machine at work and the row at the depot.
        /// </summary>
        IEnumerator GroomDots(string dir)
        {
            Directory.CreateDirectory(dir);
            StartCoroutine(QuitAfter(1500));
            while (_resort == null || !_resort.CoverReady.IsCompleted || WorkBusy || _tools == null) yield return null;
            float give = Time.unscaledTime + 120;
            while (!_simToRunning && Time.unscaledTime < give) yield return null;
            while (_simToRunning) yield return null;
            if (_simNow == null || _netGeometry == null) { Debug.LogError("[GroomDots] no world"); Application.Quit(1); yield break; }
            if (Camera != null) Camera.InputEnabled = false;
            _scriptedRun = true;
            SendSim(SimCommandKind.Resume);
            SendSim(SimCommandKind.SetSpeed, 4);
            int working = -1;
            float until = Time.unscaledTime + 900;
            while (Time.unscaledTime < until)
            {
                var g = _simNow.Grooming;
                working = -1;
                int at = 0;
                for (int i = 0; i < g.GroomerCount; i++)
                    if (g.AtJob[i] != GroomJob.None && g.AtTrailA[i] >= 0) { if (working < 0) working = i; at++; }
                // two at work in the full night (any one at work, late on)
                if (working >= 0 && Lighting != null && Lighting.CurrentLight.SunElevation < -12 && (at >= Math.Min(2, g.GroomerCount) || Time.unscaledTime > until - 300)) break;
                yield return null;
            }
            // task 4.33 Gate 4: a few seconds on at 1×, so the machines are out on their passes when the clock stops
            SendSim(SimCommandKind.SetSpeed, 1);
            for (float on = Time.unscaledTime + 8; Time.unscaledTime < on;) yield return null;
            SendSim(SimCommandKind.Pause);
            for (int i = 0; i < 90; i++) yield return null;
            var v = _simNow.Grooming;
            working = -1;
            for (int i = 0; i < v.GroomerCount; i++) if (v.AtJob[i] != GroomJob.None && v.AtTrailA[i] >= 0) { working = i; break; }
            int busy = 0;
            for (int i = 0; i < v.GroomerCount; i++) if (v.AtJob[i] != GroomJob.None) busy++;
            Debug.Log($"[GroomDots] {(working >= 0 ? "working" : "no groomer working")} at face day {_simNow.FaceMs / SimWorld.DayMs}, " +
                      $"{_simNow.FaceMs % SimWorld.DayMs / 60000 / 60:D2}:{_simNow.FaceMs % SimWorld.DayMs / 60000 % 60:D2}; {busy} of {v.GroomerCount} at work");
            for (int i = 0; i < v.GroomerCount; i++)
                Debug.Log($"[GroomDots] groomer {v.Number[i]}: A {v.AtTrailA[i]} {v.AtPpmA[i]} at {v.AtMinA[i]}, B {v.AtTrailB[i]} {v.AtPpmB[i]} at {v.AtMinB[i]}, {v.AtJob[i]}; " +
                          $"drawn at ({_groomerShown[i].x:F0}, {_groomerShown[i].y:F0}, {_groomerShown[i].z:F0})");
            var core = _resort.Core;
            float span = Mathf.Max(core.width, core.height);
            LookAt(core.center, span * 0.75f, 0, 55);
            yield return Shot(dir, "01-night-resort");
            if (working >= 0)
            {
                var at = new Vector2(_groomerShown[working].x, _groomerShown[working].z);
                // task 4.33 Gate 4: the last two are the machine itself, from above and from beside it
                foreach (var (dist, pitch, tag) in new[] { (400f, 45f, "far"), (150f, 32f, "near"), (60f, 45f, "close"), (28f, 24f, "machine"), (16f, 12f, "machine-side") })
                {
                    LookAt(at, dist, 30, pitch);
                    yield return Shot(dir, $"02-night-{tag}");
                }
                _groomerForceHover = working;
                LookAt(at, 150f, 30, 32);
                yield return Shot(dir, "03-night-hover");
                _groomerForceHover = -1;
            }
            // on to the morning: every groomer parked at the depot
            long before = _simNow.Tick;
            SendSim(SimCommandKind.Resume);
            SendSim(SimCommandKind.SkipToMorning);
            while (_simNow.Tick == before || _simNow.Skip != SkipKind.None) yield return null;
            SendSim(SimCommandKind.Pause);
            for (int i = 0; i < 120; i++) yield return null;
            LookAt(_depotAt, 120f, 30, 35);
            yield return Shot(dir, "04-morning-depot");
            _groomerForceHover = 0;
            yield return Shot(dir, "05-morning-depot-hover");
            _groomerForceHover = -1;
            LookAt(_depotAt, 42f, 205, 20);   // task 4.33 Gate 4: the row of machines
            yield return Shot(dir, "06-morning-depot-row");
            LookAt(DepotPoint(0), 17f, 150, 10);
            yield return Shot(dir, "07-morning-depot-machine");
            Debug.Log("[GroomDots] done");
            Application.Quit(0);
        }

        /// <summary>
        /// -groommovie &lt;folder&gt; (task 4.33 Gate 4 review), with -drawnresort -simto -groomers N: the clock runs at 8× from
        /// the season skip until groomers work in the dark, then at 1× while the camera follows a working machine: from
        /// above, from far and from beside its tracks. Each clip's frames go to their own folder, named by their
        /// milliseconds (<see cref="Picker.FrameRecorder"/>), for PickerLabSetup.EncodeMovies.
        /// </summary>
        IEnumerator GroomMovie(string dir)
        {
            Directory.CreateDirectory(dir);
            StartCoroutine(QuitAfter(1500));
            yield return NightWork("[GroomMovie]", 2, 4);
            var recorder = gameObject.AddComponent<Picker.FrameRecorder>();
            int followed = -1;
            foreach (var (seconds, dist, yaw, pitch, tag) in new[] { (30f, 40f, 30f, 24f, "1-above"), (25f, 170f, 30f, 36f, "2-far"), (25f, 20f, 100f, 11f, "3-beside") })
            {
                recorder.Folder = Path.Combine(dir, tag);
                recorder.Begin();
                for (float end = Time.unscaledTime + seconds; Time.unscaledTime < end;)
                {
                    // the machine it follows: the same one while it works, else the first at work
                    var g = _simNow.Grooming;
                    if (followed < 0 || followed >= g.GroomerCount || g.AtJob[followed] == GroomJob.None)
                        for (int i = 0; i < g.GroomerCount; i++) if (g.AtJob[i] != GroomJob.None && g.AtTrailA[i] >= 0) { followed = i; break; }
                    if (followed >= 0) LookAt(new Vector2(_groomerShown[followed].x, _groomerShown[followed].z), dist, yaw, pitch);
                    yield return null;
                }
                recorder.End();
                yield return null;
                yield return null;
                Debug.Log($"[GroomMovie] {tag}: followed groomer {(followed >= 0 ? _simNow.Grooming.Number[followed] : 0)}");
            }
            Debug.Log("[GroomMovie] done");
            Application.Quit(0);
        }

        /// <summary>The scripted runs' way to a working night: after the season skip, the clock at 4× until
        /// <paramref name="want"/> groomers (or all) work in full dark, then <paramref name="on"/> seconds more at 1×, so
        /// the machines are out on their passes. Quits the game if there is no world.</summary>
        IEnumerator NightWork(string tag, int want, float on)
        {
            while (_resort == null || !_resort.CoverReady.IsCompleted || WorkBusy || _tools == null) yield return null;
            float give = Time.unscaledTime + 120;
            while (!_simToRunning && Time.unscaledTime < give) yield return null;
            while (_simToRunning) yield return null;
            if (_simNow == null || _netGeometry == null) { Debug.LogError(tag + " no world"); Application.Quit(1); yield break; }
            if (Camera != null) Camera.InputEnabled = false;
            _scriptedRun = true;
            SendSim(SimCommandKind.Resume);
            SendSim(SimCommandKind.SetSpeed, 4);
            // seven minutes at most (a game day and a half at 4×): a run that never finds its night must not hold the GPU
            float until = Time.unscaledTime + 420;
            bool found = false;
            while (!found && Time.unscaledTime < until)
            {
                var g = _simNow.Grooming;
                int at = 0;
                for (int i = 0; i < g.GroomerCount; i++) if (g.AtJob[i] != GroomJob.None && g.AtTrailA[i] >= 0) at++;
                found = at >= Math.Min(want, g.GroomerCount) && Lighting != null && Lighting.CurrentLight.SunElevation < -12;
                if (!found) yield return null;
            }
            if (!found)
            {
                Debug.LogError(tag + " no groomers at work in the dark within 7 minutes: giving up");
                Application.Quit(3);
                while (true) yield return null;
            }
            SendSim(SimCommandKind.SetSpeed, 1);
            for (float end = Time.unscaledTime + on; Time.unscaledTime < end;) yield return null;
        }

        /// <summary>The first groomer at work whose machine has its lamps on, or −1.</summary>
        int LitWorkingGroomer()
        {
            var g = _simNow.Grooming;
            for (int i = 0; i < g.GroomerCount; i++)
                if (g.AtJob[i] != GroomJob.None && g.AtTrailA[i] >= 0 && _groomerView != null && _groomerView.Lit(i)) return i;
            return -1;
        }

        /// <summary>
        /// -groomlights &lt;folder&gt; (task 4.33 Gate 4 PR B review), with -drawnresort -simto -groomers N: a working night,
        /// the clock stopped, then one machine's lamps from above with its light off and on (the same view), its pool from
        /// behind and beside, the fleet from far, and the whole resort. The log says what each picture should show.
        /// </summary>
        IEnumerator GroomLightShots(string dir)
        {
            Directory.CreateDirectory(dir);
            StartCoroutine(QuitAfter(1500));
            yield return NightWork("[GroomLights]", 2, 8);
            SendSim(SimCommandKind.Pause);
            for (int i = 0; i < 90; i++) yield return null;
            int w = LitWorkingGroomer();
            if (w < 0) { Debug.LogError("[GroomLights] no lit machine at work"); Application.Quit(1); yield break; }
            var motion = _groomerView.Motion(w);
            var at = new Vector2(_groomerShown[w].x, _groomerShown[w].z);
            float yaw = motion.Yaw;
            var ahead = new Vector2(Mathf.Sin(yaw * Mathf.Deg2Rad), Mathf.Cos(yaw * Mathf.Deg2Rad));
            Debug.Log($"[GroomLights] groomer {_simNow.Grooming.Number[w]} ({_groomerView.WorkOf(w)}) at {at.x:F0},{at.y:F0}, heading {yaw:F0}°; " +
                      $"{GroomerLightsLit} machines lit; sun {Lighting.CurrentLight.SunElevation:F0}°");
            GroomerLightsOff = true;
            LookAt(at + ahead * 14f, 75f, yaw + 150f, 34f);
            yield return Shot(dir, "01-lights-off");
            GroomerLightsOff = false;
            yield return Shot(dir, "01-lights-on");
            LookAt(at + ahead * 16f, 42f, yaw, 20f);
            yield return Shot(dir, "02-pool-from-behind");
            LookAt(at + ahead * 6f, 30f, yaw + 100f, 12f);
            yield return Shot(dir, "03-pool-beside");
            LookAt(at + ahead * 4f, 38f, yaw + 205f, 26f);
            yield return Shot(dir, "04-facing-the-lamps");
            LookAt(at, 420f, yaw + 150f, 38f);
            yield return Shot(dir, "05-fleet-far");
            var core = _resort.Core;
            LookAt(core.center, Mathf.Max(core.width, core.height) * 0.75f, 0, 55);
            yield return Shot(dir, "06-resort");
            Debug.Log(BuildingLightsReport());
            Debug.Log("[GroomLights] done");
            Application.Quit(0);
        }

        /// <summary>
        /// -groomlightcost &lt;file.json&gt; (task 4.33 Gate 4 PR B), with -drawnresort -simto -groomers N -benchres: what the
        /// machines' light costs a frame with 32 lit machines (the working ones, the rest stand-ins,
        /// <see cref="GroomerLightStandIns"/>), laid out two ways: spread along the runs (a big night) and in a 150 m
        /// cluster (the worst case), all at places fixed by the resort so every run sees the same (pinned). A working night, the clock stopped; for each layout, at
        /// three views (beside a machine, the run from above, the whole resort) the light is switched off and on four
        /// times, 240 frames each with vsync off, and the frame times of each state are pooled. Measure lane.
        /// </summary>
        IEnumerator GroomLightCost(string file)
        {
            StartCoroutine(QuitAfter(1500));
            yield return NightWork("[GroomLightCost]", 2, 10);
            SendSim(SimCommandKind.Pause);
            GroomerLightStandIns = GroomerLights.Cap;
            GroomerStandInsOnly = true;   // pinned: every lamp at a place fixed by the resort, the views on the first one
            for (int i = 0; i < 90; i++) yield return null;
            var places = StandInPlaces();
            if (places.Length == 0) { Debug.LogError("[GroomLightCost] no built run for the lamps"); Application.Quit(1); yield break; }
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var at = new Vector2(places[0].at.x, places[0].at.z);
            float yaw = places[0].turn.eulerAngles.y;
            Debug.Log($"[GroomLightCost] pinned on the first stand-in place {at.x:F1},{at.y:F1}, heading {yaw:F1}");
            var core = _resort.Core;
            var views = new (string name, Vector2 at, float dist, float yaw, float pitch)[]
            {
                ("beside a machine", at, 30f, yaw + 100f, 12f),
                ("the run from above", at, 260f, yaw + 150f, 38f),
                ("the whole resort", core.center, Mathf.Max(core.width, core.height) * 0.75f, 0f, 55f),
            };
            var off = new List<float>(1024);
            var on = new List<float>(1024);
            var json = new System.Text.StringBuilder();
            json.Append($"{{\n  \"width\": {Screen.width}, \"height\": {Screen.height}, \"quality\": \"{QualitySettings.names[QualitySettings.GetQualityLevel()]}\", " +
                        $"\"groomers\": {_simNow.Grooming.GroomerCount}, \"lit\": {GroomerLightsLit},\n  \"views\": [");
            int rows = 0;
            foreach (bool clustered in new[] { false, true })
            for (int v = 0; v < views.Length; v++)
            {
                GroomerStandInsClustered = clustered;
                LookAt(views[v].at, views[v].dist, views[v].yaw, views[v].pitch);
                for (int i = 0; i < 60; i++) yield return null;
                off.Clear(); on.Clear();
                for (int round = 0; round < 8; round++)
                {
                    GroomerLightsOff = round % 2 == 0;
                    for (int i = 0; i < 30; i++) yield return null;
                    for (int i = 0; i < 240; i++)
                    {
                        yield return null;
                        (GroomerLightsOff ? off : on).Add(Time.unscaledDeltaTime * 1000f);
                    }
                }
                GroomerLightsOff = false;
                off.Sort(); on.Sort();
                float Mean(List<float> a) { double s = 0; foreach (float x in a) s += x; return (float)(s / a.Count); }
                float P(List<float> a, float p) => a[Mathf.Min(a.Count - 1, (int)(a.Count * p))];
                string row = $"{{ \"layout\": \"{(clustered ? "cluster" : "spread")}\", \"lit\": {GroomerLightsLit}, \"view\": \"{views[v].name}\", \"offMeanMs\": {Mean(off):F3}, \"onMeanMs\": {Mean(on):F3}, \"offMedianMs\": {P(off, 0.5f):F3}, " +
                             $"\"onMedianMs\": {P(on, 0.5f):F3}, \"offP95Ms\": {P(off, 0.95f):F3}, \"onP95Ms\": {P(on, 0.95f):F3} }}";
                Debug.Log("[GroomLightCost] " + row);
                json.Append((rows++ > 0 ? "," : "") + "\n    " + row);
            }
            json.Append("\n  ]\n}\n");
            File.WriteAllText(file, json.ToString());
            Debug.Log("[GroomLightCost] done");
            Application.Quit(0);
        }

        IEnumerator GroomShots(string dir)
        {
            Directory.CreateDirectory(dir);
            StartCoroutine(QuitAfter(1500));   // -simto first takes minutes; never hold the GPU past 25
            while (_resort == null || !_resort.CoverReady.IsCompleted || WorkBusy || _tools == null) yield return null;
            float give = Time.unscaledTime + 120;
            while (!_simToRunning && Time.unscaledTime < give) yield return null;
            while (_simToRunning) yield return null;
            var snap = _simNow;
            if (snap == null || snap.TrailFineCells == 0 || _netGeometry == null) { Debug.LogError("[GroomShots] no trail snow"); Application.Quit(1); yield break; }
            // A night's grooming shows only on a morning it didn't snow on after the groom (an inch turns the surface back to
            // powder, SN-18 v2): skip to the next morning until a quarter of the trail squares read groomed (12 at most), or
            // exactly -groomskips N mornings, so the run without groomers lands on the same morning.
            var args = Environment.GetCommandLineArgs();
            int fi = Array.IndexOf(args, "-groomskips"), forced = -1;
            if (fi >= 0 && fi + 1 < args.Length) int.TryParse(args[fi + 1], out forced);
            int skips = 0;
            for (int tries = 0; tries < 12; tries++)
            {
                var s = _simNow;
                bool good = forced >= 0 ? skips >= forced : s.TrailBlocks > 0 && s.TrailBlocksGroomed * 4 >= s.TrailBlocks;
                Debug.Log($"[GroomShots] morning {s.FaceMs / SimWorld.DayMs}: {s.TrailBlocksGroomed} of {s.TrailBlocks} trail squares groomed, {s.TrailBlocksPowder} powder");
                if (good) break;
                long before = s.Tick;
                SendSim(SimCommandKind.Resume);
                SendSim(SimCommandKind.SkipToMorning);
                skips++;
                while (_simNow.Tick == before || _simNow.Skip != SkipKind.None) yield return null;
                SendSim(SimCommandKind.Pause);
                for (int i = 0; i < 30; i++) yield return null;
            }
            Debug.Log($"[GroomShots] {skips} skips to morning (pass -groomskips {skips} for the same morning)");
            for (int i = 0; i < 60; i++) yield return null;
            snap = _simNow;
            if (Camera != null) Camera.InputEnabled = false;
            for (int i = 0; i < 60; i++) yield return null;
            snap = _simNow;
            var g = snap.Grooming;
            int done = 0, notReached = 0, never = 0, tooBare = 0;
            for (int t = 0; t < g.LastState.Length; t++)
            {
                var s = g.LastState[t];
                if (s == GroomRowState.Done) done++;
                else if (s == GroomRowState.NotReached) notReached++;
                else if (s == GroomRowState.Never) never++;
                else if (s == GroomRowState.TooBare) tooBare++;
            }
            Debug.Log($"[GroomShots] {g.GroomerCount} groomers; last night: {done} groomed, {notReached} not reached, {tooBare} too bare, " +
                      $"{never} never; work {g.LastWorkMinutes} min, short {g.LastShortMinutes} min, ≈ ${g.LastCostUsd}; " +
                      $"tonight crews swing {g.CrewsSwing} night {g.CrewsNight}, want {g.WantMinutes} min");
            Debug.Log($"[GroomShots] {snap.TrailBlocks} trail squares, {snap.TrailBlocksGroomed} machine groomed, {snap.TrailBlocksPowder} powder; " +
                      $"last night's passes worked {snap.TrailBlocksLastGroom} on {snap.TrailsLastGroom} trails; mean depth {snap.TrailDepthMm / 25.4:F0} in");

            var core = _resort.Core;
            float span = Mathf.Max(core.width, core.height);
            var runs = Design.Document.Trails.Where(t => t.Stage == WorkStage.Built && t.Settings.Kind == TrailKind.Run)
                             .OrderByDescending(t => _netGeometry.CentrelineLengthMm(t)).Take(2).ToArray();

            SetLayerForCapture(MapLayers.SnowConditions, true);
            LookAt(core.center, span * 0.75f, 0, 55);
            yield return Shot(dir, "01-resort-conditions");
            SetLayerForCapture(MapLayers.SnowConditions, false);
            yield return Shot(dir, "02-resort-snow");

            int n = 3;
            foreach (var run in runs)
            {
                int length = Math.Max(1, _netGeometry.CentrelineLengthMm(run));
                var head = _netGeometry.PointAlong(run, 0);
                var tail = _netGeometry.PointAlong(run, length);
                var mid = _netGeometry.PointAlong(run, length / 2);
                var at = new Vector2((float)mid.XMetres, (float)mid.YMetres);
                var down = new Vector2((float)(tail.XMetres - head.XMetres), (float)(tail.YMetres - head.YMetres));
                float yaw = down.sqrMagnitude > 1 ? Yaw(-down.normalized) : 0;   // looking up the run from below
                float far = Mathf.Clamp(length / 1000f * 0.6f, 250, 900);
                string slug = new string((run.Name ?? "run").ToLowerInvariant().Select(ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray()).Trim('-');
                Debug.Log($"[GroomShots] run {run.Name}: {length / 1000} m, middle ({at.x:F0}, {at.y:F0})");
                foreach (var (dist, pitch, tag) in new[] { (far, 45f, "far"), (120f, 28f, "near"), (40f, 18f, "surface") })
                {
                    SetLayerForCapture(MapLayers.SnowConditions, true);
                    LookAt(at, dist, yaw, pitch);
                    yield return Shot(dir, $"{n++:D2}-{slug}-{tag}-conditions");
                    SetLayerForCapture(MapLayers.SnowConditions, false);
                    yield return Shot(dir, $"{n++:D2}-{slug}-{tag}-snow");
                }
            }

            // The UI that shows grooming today (the Grooming tab is PR B): Analysis › Trails' Conditions column and a card.
            SetLayerForCapture(MapLayers.SnowConditions, true);
            LookAt(core.center, span * 0.75f, 0, 55);
            Hud.SetAnalysis(true);
            Hud.SetAnalysisTab("trails");
            yield return Shot(dir, $"{n++:D2}-analysis-trails");
            if (runs.Length > 0)
            {
                Hud.OpenTrailCardFor(TrailRowOf(runs[0].Id.Value, 0));
                yield return Shot(dir, $"{n++:D2}-trail-card");
                Hud.CloseTrailCardIfOpen();
            }
            Hud.SetAnalysis(false);
            Debug.Log("[GroomShots] done");
            Application.Quit(0);
        }
    }
}
