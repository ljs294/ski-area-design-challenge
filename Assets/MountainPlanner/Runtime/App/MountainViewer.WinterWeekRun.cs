using System;
using System.Collections;
using System.Globalization;
using System.IO;
using MountainPlanner.Domain.Snow;
using MountainPlanner.Presentation;
using MountainPlanner.Simulation;
using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>
    /// Task 4.10: <c>-winterweek &lt;script&gt; &lt;folder&gt;</c> plays the style tile's week (<see cref="WinterWeek"/>) in one run,
    /// after <c>-simto</c> has reached its eve: the clock runs at speed 4 between the script's stops, so the weather, the
    /// snow, the grooming, the lakes and the sun are the simulation's own (no save and reopen between, BB29). The pictures
    /// pass takes each <c>shot</c> on the paused world and logs what it shows (snow types, corduroy and moguls on screen,
    /// the weather at mid, the guests on the hill and drawn); with <c>-weekmovie</c> it records the movie instead: frames
    /// from the <c>view</c> camera while the week plays (every 8 face minutes by day, 40 by night), the <c>cut</c>s at 1×,
    /// the <c>caption</c> line drawn on each frame, all on one 15 fps timeline under <c>folder/week/f_&lt;ms&gt;.jpg</c>
    /// (Editor/PickerLabSetup.EncodeMovies turns it into week.mp4). Then it quits.
    /// </summary>
    public sealed partial class MountainViewer
    {
        string _weekCaption;
        int _weekCrowd;
        GUIStyle _weekCaptionStyle;

        internal void StartWinterWeek(string[] args)
        {
            int i = Array.IndexOf(args, "-winterweek");
            if (i < 0) return;
            if (i + 2 >= args.Length) { Debug.LogError("[WinterWeek] -winterweek <script> <folder>"); return; }
            if (Array.IndexOf(args, "-simto") < 0) { Debug.LogError("[WinterWeek] needs -simto <MM-DD> to reach the eve first"); return; }
            if (!WinterWeek.TryParse(File.ReadAllLines(Path.GetFullPath(args[i + 1])), out var week, out string error))
            {
                Debug.LogError("[WinterWeek] " + error);
                Application.Quit(1);
                return;
            }
            StartCoroutine(PlayWinterWeek(week, Path.GetFullPath(args[i + 2]), Array.IndexOf(args, "-weekmovie") >= 0));
        }

        IEnumerator PlayWinterWeek(WinterWeek week, string folder, bool movie)
        {
            yield return WaitForCaptureReady();
            float give = Time.unscaledTime + 120;
            while (!_simToRunning && Time.unscaledTime < give) yield return null;
            while (_simToRunning) yield return null;
            while (!PaintWhaleSettled) yield return null;   // -paintwhale goes on at the eve
            Directory.CreateDirectory(folder);
            string frames = Path.Combine(folder, "week");
            if (movie) Directory.CreateDirectory(frames);
            if (Camera != null) Camera.InputEnabled = false;
            Debug.Log($"[WinterWeek] the eve: {_simClock.Now}, face day {_simNow.FaceDay}, season {_simNow.SeasonNumber} seed {_simNow.SeasonSeed:X16}; {(movie ? "the movie" : "the pictures")} into {folder}");
            int eveDay = _simNow.FaceDay;
            StartCoroutine(HoldWeekCrowd());
            var view = default(WinterWeek.Pose);
            bool haveView = false;
            int frame = 0, shots = 0;
            foreach (var step in week.Steps)
            {
                switch (step.Kind)
                {
                    case WinterWeek.Kind.Crowd:
                        _weekCrowd = step.Count;
                        break;
                    case WinterWeek.Kind.Caption:
                        _weekCaption = step.Text.Length > 0 ? step.Text : null;
                        ShowWeekCaption(_weekCaption != null);
                        break;
                    case WinterWeek.Kind.Push:
                        WeekPush(step.Text);
                        for (int f = 0; f < 30; f++) yield return null;
                        LogWeekPush("after the order");
                        break;
                    case WinterWeek.Kind.View:
                        view = step.Pose;
                        haveView = true;
                        if (movie) PlaceWeekCamera(view);
                        break;
                    case WinterWeek.Kind.At:
                    {
                        long target = (step.Relative ? eveDay + step.FaceDay : step.FaceDay) * (long)SimWorld.DayMs + step.SecondOfDay * 1000L;
                        if (_simNow.FaceMs >= target) { Debug.LogWarning($"[WinterWeek] line {step.Line}: already past face day {step.FaceDay} {step.SecondOfDay / 3600:D2}:{step.SecondOfDay / 60 % 60:D2}"); break; }
                        SendSim(SimCommandKind.Resume);
                        SendSim(SimCommandKind.SetSpeed, 4);
                        long nextFrame = _simNow.FaceMs;
                        float until = Time.unscaledTime + 3600;
                        while (_simNow.FaceMs < target && Time.unscaledTime < until && _sim?.Failure == null)
                        {
                            if (movie && haveView && _simNow.FaceMs >= nextFrame)
                            {
                                yield return new WaitForEndOfFrame();
                                SaveWeekFrame(frames, frame++);
                                int sod = _simNow.SecondOfDay;
                                nextFrame = _simNow.FaceMs + (sod >= 7 * 3600 && sod < 18 * 3600 ? 8 : 40) * 60_000L;
                            }
                            yield return null;
                        }
                        SendSim(SimCommandKind.Pause);
                        for (int f = 0; f < 30 || (_resort.States.TilesWaiting > 0 && f < 600); f++) yield return null;
                        var m = _simNow.WeatherMid;
                        LogWeekPush("at the stop"); LogWeekTrailProfile();
                        Debug.Log(FormattableString.Invariant($"[WinterWeek] at {_simClock.Now} (face day {_simNow.FaceDay}): mid {m.Temp / 10.0:F1} °F, snow {m.SnowTenthsIn / 10.0:F1} in this hour, ") + FormattableString.Invariant($"gust {m.Gust / 10.0:F0} mph; trails {_simNow.TrailBlocksPowder} of {_simNow.TrailBlocks} squares powder, {_simNow.TrailBlocksGroomed} groomed, ") + FormattableString.Invariant($"{_simNow.TrailPackedPermille / 10}% packed, depth {_simNow.TrailDepthMm / 25.4:F0} in; skiers {_simNow.Guests?.SkierCount ?? 0}, {_skiers?.Drawn ?? 0} drawn"));
                        break;
                    }
                    case WinterWeek.Kind.Shot when !movie:
                    {
                        var pose = step.Pose;
                        if (step.Near != null)
                        {
                            if (!FindNear(step.Near, pose.X, pose.Z, out float nx, out float nz, out string found))
                            { Debug.LogError($"[WinterWeek] line {step.Line}: {step.Name}: no {step.Near} trail snow within 400 m of ({pose.X:F0}, {pose.Z:F0}); not taken"); break; }
                            Debug.Log($"[WinterWeek] {step.Name} aims at ({nx:F0}, {nz:F0}): {found}");
                            pose.X = nx;
                            pose.Z = nz;
                        }
                        if (!PlaceWeekCamera(pose)) { Debug.LogError($"[WinterWeek] line {step.Line}: {step.Name} aims at the whale, but none was painted"); break; }
                        if (step.Conditions) SetLayerForCapture(MapLayers.SnowConditions, true);
                        if (step.Depth) SetLayerForCapture(MapLayers.SnowDepth, true);
                        for (int f = 0; f < 90 || (_resort.States.TilesWaiting > 0 && f < 600); f++) yield return null;
                        LogSnowTypesOnScreen(step.Name);
                        LogCorduroyOnScreen(step.Name);
                        LogMogulsOnScreen(step.Name);
                        LogTypesOnScreen(step.Name);
                        var aim = Camera.Target;
                        if (LakeUnder(aim.x, aim.z, out _, out int lake))
                            Debug.Log($"[WinterWeek] {step.Name} lake: {_simNow.WaterStates[lake]}, ice {_simNow.IceHundredthsIn[lake] / 100.0:F2} in, " +
                                      $"snow on it {_simNow.IceSnowTenthsIn[lake] / 10.0:F1} in");
                        string path = Path.Combine(folder, step.Name + ".png");
                        ScreenCapture.CaptureScreenshot(path);
                        yield return null;
                        yield return null;
                        Debug.Log(FormattableString.Invariant($"[WinterWeek] {step.Name}: {_simClock.Now}, camera {Camera.transform.position}, target {Camera.Target}, ") + FormattableString.Invariant($"skiers {_simNow.Guests?.SkierCount ?? 0}, {_skiers?.Drawn ?? 0} drawn, saved {path}"));
                        if (step.Conditions) SetLayerForCapture(MapLayers.SnowConditions, false);
                        if (step.Depth) SetLayerForCapture(MapLayers.SnowDepth, false);
                        shots++;
                        break;
                    }
                    case WinterWeek.Kind.Cut when movie:
                    {
                        PlaceWeekCamera(step.Pose);
                        for (int f = 0; f < 60; f++) yield return null;
                        SendSim(SimCommandKind.Resume);
                        SendSim(SimCommandKind.SetSpeed, 1);
                        int count = Mathf.CeilToInt(step.Seconds * 15);
                        for (int k = 0; k < count; k++)
                        {
                            yield return new WaitForEndOfFrame();
                            SaveWeekFrame(frames, frame++);
                            yield return null;
                        }
                        SendSim(SimCommandKind.Pause);
                        if (haveView) PlaceWeekCamera(view);
                        for (int f = 0; f < 30; f++) yield return null;
                        break;
                    }
                }
            }
            Debug.Log(movie ? $"[WinterWeek] {frame} movie frames in {frames}" : $"[WinterWeek] {shots} pictures in {folder}");
            Application.Quit();
        }

        /// <summary>
        /// <c>near=</c>: the point within 400 m of (x, z), on a 4 m lattice, whose 20 m square of drawn trail snow shows the
        /// kind best (groomed: the most groomed points; moguls: the largest summed amount; trail: the nearest point with trail
        /// snow all round it). False when nothing there has it.
        /// </summary>
        bool FindNear(string kind, float x, float z, out float bx, out float bz, out string found)
        {
            bx = x; bz = z; found = null;
            var fine = _resort?.States?.Fine;
            if (fine == null) return false;
            float best = 0, bestDistance = float.MaxValue;
            for (float dz = -400; dz <= 400; dz += 4)
                for (float dx = -400; dx <= 400; dx += 4)
                {
                    float d2 = dx * dx + dz * dz;
                    if (d2 > 400 * 400) continue;
                    float score = 0;
                    int trail = 0;
                    for (int j = -2; j <= 2; j++)
                        for (int i = -2; i <= 2; i++)
                        {
                            var st = fine.StateAt(x + dx + i * 4, z + dz + j * 4);
                            if (st.Type < 0) continue;
                            trail++;
                            if (kind == "groomed" && st.Groomed) score++;
                            else if (kind == "moguls") score += st.Moguls / 255f;
                        }
                    if (kind == "trail")
                    {
                        if (trail == 25 && d2 < bestDistance) { bestDistance = d2; bx = x + dx; bz = z + dz; best = 1; }
                    }
                    else if (score > best || (score == best && score > 0 && d2 < bestDistance)) { best = score; bestDistance = d2; bx = x + dx; bz = z + dz; }
                }
            found = kind == "groomed" ? $"{best:F0} of 25 points groomed" : kind == "moguls" ? $"mogul amount {best / 25:F2} a point" : "trail snow all round";
            return best > 0;
        }

        /// <summary>The drawn trail snow's types under a 32 x 18 grid of the screen (off-trail ground is the 8 m snow's, not read here).</summary>
        void LogTypesOnScreen(string tag)
        {
            var cam = Camera != null ? Camera.GetComponent<UnityEngine.Camera>() : null;
            var fine = _resort?.States?.Fine;
            if (cam == null || fine == null) return;
            var count = new int[32];
            int ground = 0;
            for (int j = 0; j < 18; j++)
                for (int i = 0; i < 32; i++)
                {
                    var ray = cam.ScreenPointToRay(new Vector3((i + 0.5f) / 32 * Screen.width, (1 - (j + 0.5f) / 18) * Screen.height, 0));
                    float along = Camera.GroundAlong(ray, 30000);
                    if (float.IsNaN(along)) continue;
                    var g = ray.GetPoint(along);
                    ground++;
                    var st = fine.StateAt(g.x, g.z);
                    if (st.Type >= 0 && st.Type < count.Length) count[st.Type]++;
                }
            var line = new System.Text.StringBuilder($"[WinterWeek] {tag} trail snow on screen ({ground} ground points):");
            for (int t = 0; t < count.Length; t++)
                if (count[t] > 0) line.Append(' ').Append((SnowType)t).Append(' ').Append(count[t]);
            Debug.Log(line.ToString());
        }

        /// <summary>Task 4.37: the trail the painted whale lies on (its id; 0: none).</summary>
        ulong WeekWhaleTrail()
        {
            var layout = _trailSnowSent;
            if (layout == null || !WhaleCentre.HasValue) return 0;
            const float cell = SurfaceGrid.CellMetres;
            int i = Mathf.FloorToInt((WhaleCentre.Value.x - layout.OriginXMm / 1000f) / cell), j = Mathf.FloorToInt((WhaleCentre.Value.y - layout.OriginYMm / 1000f) / cell);
            if (i < 0 || j < 0 || i >= layout.GridWidth || j >= layout.GridHeight) return 0;
            int block = layout.BlockOf(j * layout.GridWidth + i);
            if (block < 0) return 0;
            int per = layout.BlockCells, mid = per / 2;
            for (int d = 0; d < per; d++)
            {
                int owner = layout.Owner[block * per + (mid + d) % per];
                if (owner >= 0) return layout.TrailId[owner];
            }
            return 0;
        }

        int WeekWhaleRow()
        {
            ulong id = WeekWhaleTrail();
            var s = _simNow;
            if (id == 0 || s == null || !s.TrailsKnown) return -1;
            for (int k = 0; k < s.TrailCount; k++) if (s.TrailIds[k] == id) return k;
            return -1;
        }

        /// <summary><c>push &lt;level&gt;</c>: the player's Push on the whale's trail (SN-22 v6), sent as the Grooming tab would.</summary>
        void WeekPush(string word)
        {
            ulong id = WeekWhaleTrail();
            if (id == 0 || _sim == null) { Debug.LogError("[WinterWeek] push: no trail under the painted whale"); return; }
            var level = word == "light" ? PushLevel.Light : word == "medium" ? PushLevel.Medium : PushLevel.High;
            LogWeekPush("before the order");
            LogWeekTrailProfile();
            bool sent = _sim.Send(SimCommand.Of(SimCommandKind.SetGrooming, 1, new SimGroomOrder(id, GroomOrder.Push, level)));
            Debug.Log($"[WinterWeek] push {word} on {TrailNameAt(WeekWhaleRow())} ({id}): {(sent ? "sent" : "NOT sent")} at {_simClock.Now}");
        }

        /// <summary>The whale's trail as the Grooming view tells it, and the drawn snow's peak over the ground about the whale.</summary>
        void LogWeekPush(string when)
        {
            int k = WeekWhaleRow();
            var g = _simNow?.Grooming;
            if (k < 0 || g == null || !WhaleCentre.HasValue) return;
            var states = _resort?.States;
            float peak = 0, sum = 0;
            int n = 0;
            var c = WhaleCentre.Value;
            if (states != null)
                for (float dz = -60; dz <= 60; dz += 2)
                    for (float dx = -60; dx <= 60; dx += 2)
                    {
                        float h = states.LiftAt(c.x + dx, c.y + dz);
                        if (h > peak) peak = h;
                        sum += h; n++;
                    }
            string Level(PushLevel l) => FormattableString.Invariant($"{l} {g.PushMinutes(k, l) / 60.0:F1} h line {g.PushLinePercent(k, l)}% {g.PushRefusal(k, l)}");
            Debug.Log(FormattableString.Invariant($"[WinterWeek] push {when}: {_simClock.Now}; snow {_simNow.TrailLabelAt(k)}, walk {_simNow.TrailWalkFtAt(k)} ft, cover {_simNow.TrailCoverPct[k]}%; in push {g.InPush(k)} (level {g.PushLevelOf(k)}, left {g.PushMinutes(k) / 60.0:F1} h, stuck {g.PushStuck(k)}); ")
                      + $"{Level(PushLevel.Light)}; {Level(PushLevel.Medium)}; {Level(PushLevel.High)}; "
                      + FormattableString.Invariant($"drawn snow within 60 m of the whale: peak {peak / 0.0254f:F0} in, mean {(n > 0 ? sum / n : 0) / 0.0254f:F0} in"));
        }

        /// <summary>Task 4.37: the drawn snow down the middle of the whale's trail, a line each 25 m along it: the mean and
        /// the least depth of the cells within 3 m of the centre line, and how many of them are which snow type.</summary>
        void LogWeekTrailProfile()
        {
            var layout = _trailSnowSent;
            var states = _resort?.States;
            ulong id = WeekWhaleTrail();
            if (layout == null || states?.Fine == null || id == 0) return;
            int t = Array.IndexOf(layout.TrailId, id);
            if (t < 0) return;
            const int step = 25_000;
            var sum = new System.Collections.Generic.SortedDictionary<int, (float Sum, float Min, int N, int Powder, int Machine)>();
            for (int f = 0; f < layout.FineCells; f++)
            {
                if (layout.Owner[f] != t || Math.Abs(layout.LateralMm[f]) > 3000) continue;
                layout.CentreMm(f, out long xm, out long ym);
                float x = xm / 1000f, z = ym / 1000f, d = states.LiftAt(x, z) / 0.0254f;
                var st = states.Fine.StateAt(x, z);
                int key = layout.AlongMm[f] / step;
                sum.TryGetValue(key, out var a);
                if (a.N == 0) a.Min = float.MaxValue;
                a.Sum += d; a.Min = Mathf.Min(a.Min, d); a.N++;
                if (st.Type == (int)SnowType.P) a.Powder++;
                if (st.Type == (int)SnowType.MM) a.Machine++;
                sum[key] = a;
            }
            var line = new System.Text.StringBuilder($"[WinterWeek] profile of {TrailNameAt(WeekWhaleRow())} (graded {layout.TrailGraded[t]}, width {layout.TrailWidthMm[t] / 1000} m), per 25 m along: mean in / least in / cells / powder / machine:");
            foreach (var kv in sum)
                line.Append(FormattableString.Invariant($" [{kv.Key * 25}m {kv.Value.Sum / kv.Value.N:F0}/{kv.Value.Min:F0}/{kv.Value.N}/{kv.Value.Powder}/{kv.Value.Machine}]"));
            Debug.Log(line.ToString());
        }

        bool PlaceWeekCamera(WinterWeek.Pose p)
        {
            float x = p.X, z = p.Z;
            if (p.AtWhale)
            {
                if (!WhaleCentre.HasValue) return false;
                x = WhaleCentre.Value.x;
                z = WhaleCentre.Value.y;
            }
            Camera.Frame(new Vector3(x, _resort.Surface.HeightAt(x, z), z), p.Distance);
            Camera.SetAngles(p.Yaw, p.Pitch);
            return true;
        }

        void SaveWeekFrame(string folder, int k)
        {
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, $"f_{k * 1000 / 15:D7}.jpg"), shot.EncodeToJPG(90));
            Destroy(shot);
        }

        /// <summary>The script's crowd through the lifts' hours: every few seconds the shortfall is spawned again.</summary>
        IEnumerator HoldWeekCrowd()
        {
            var wait = new WaitForSecondsRealtime(3f);
            while (this != null && _sim != null)
            {
                yield return wait;
                int sod = _simNow?.SecondOfDay ?? 0;
                if (_weekCrowd > 0 && sod >= 9 * 3600 && sod < 15 * 3600 + 1800 && _simNow?.Paused == false) TopUpCrowd(_weekCrowd);
            }
        }

        WeekCaptionOverlay _weekCaptionOverlay;

        /// <summary>BB139: the caption's OnGUI lives on its own component, enabled only while a caption shows (an enabled
        /// OnGUI allocates every frame even when it draws nothing).</summary>
        void ShowWeekCaption(bool on)
        {
            if (_weekCaptionOverlay == null)
            {
                if (!on) return;
                _weekCaptionOverlay = gameObject.AddComponent<WeekCaptionOverlay>();
                _weekCaptionOverlay.Viewer = this;
            }
            _weekCaptionOverlay.enabled = on;
        }

        /// <summary>The caption bar's drawing (<see cref="WeekCaptionOverlay"/> calls it from OnGUI).</summary>
        internal void DrawWeekCaption()
        {
            if (_weekCaption == null) return;
            _weekCaptionStyle ??= new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(18, Screen.height / 36), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            float h = _weekCaptionStyle.fontSize * 2.2f;
            var bar = new Rect(0, 0, Screen.width, h);
            GUI.color = new Color(0, 0, 0, 0.55f);
            GUI.DrawTexture(bar, Texture2D.whiteTexture);
            GUI.color = Color.white;
            var now = _simClock.Now;
            string date = now.IsValid ? new DateTime(now.Year, 1, 1).AddDays(now.DayOfYear - 1).AddSeconds(now.SecondOfDay).ToString("MMM d, h:mm tt", CultureInfo.InvariantCulture) + "   " : "";
            GUI.Label(new Rect(h * 0.4f, 0, Screen.width - h * 0.8f, h), date + _weekCaption, _weekCaptionStyle);
        }
    }
}
