using System;
using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using MountainPlanner.Persistence.Saves;
using MountainPlanner.Simulation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Debug = UnityEngine.Debug;

namespace MountainPlanner.App
{
    /// <summary>
    /// The performance programme's benchmark legs (task 4.36 B0; ledger PA-181, PA-184 to PA-186), each a switch beside
    /// <c>-benchmark</c>, all off by default so the stored baselines' runs are unchanged:
    /// <list type="bullet">
    /// <item><c>-nowarmup</c>: no warm-up lap, so first-use loads and shader compiles land in the measured laps (PA-181).</item>
    /// <item><c>-benchspeed 1..4</c>: the clock's speed through the laps (the bar's buttons; 4 is the top speed) (PA-184).</item>
    /// <item><c>-benchuntil HH:MM</c>: run the clock to that game time before the laps, at speed 4 (PA-184: night).</item>
    /// <item><c>-benchpointer</c>: the pointer sweeps a figure eight over the screen and every hover runs, as in play;
    /// the camera's own input stays off (PA-185). Keys are no longer ignored, so nothing else may type into the machine.</item>
    /// <item><c>-benchsave N</c>: after the laps, N saves through the autosave's whole path, each timed on the main thread,
    /// into <c>&lt;report&gt;_saves/</c> beside the report, never the save library (PA-186, PA-004).</item>
    /// </list>
    /// The worker's tick (mean and p99 from each snapshot), the hours the clock crossed and the area's open time are
    /// recorded in every run.
    /// </summary>
    public sealed partial class MountainViewer
    {
        const float BenchPointerLoopSeconds = 24f;
        int[] _benchTickMean, _benchTickP99;
        int _benchTickCount, _benchLastHour = -1, _benchHours;

        BenchmarkReport.Run ReadBenchLegs(string[] args)
        {
            var run = new BenchmarkReport.Run
            {
                warmup = Array.IndexOf(args, "-nowarmup") < 0,
                pointer = Array.IndexOf(args, "-benchpointer") >= 0,
                openSeconds = _resort != null ? (float)_resort.Seconds : 0,
            };
            int i = Array.IndexOf(args, "-benchspeed");
            if (i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out int speed)) run.speed = Mathf.Clamp(speed, 1, 4);
            return run;
        }

        /// <summary>Before the laps: -benchuntil runs the clock to its time at the top speed, then the clock takes -benchspeed.</summary>
        IEnumerator SetUpBenchLegs(string[] args, BenchmarkReport.Run run)
        {
            if (_sim == null) yield break;
            int i = Array.IndexOf(args, "-benchuntil");
            if (i >= 0 && i + 1 < args.Length && TimeSpan.TryParse(args[i + 1], CultureInfo.InvariantCulture, out var until))
            {
                SendSim(SimCommandKind.SetSpeed, 4);
                yield return WaitUntilFaceSecondOfDay((int)until.TotalSeconds);
            }
            SendSim(SimCommandKind.SetSpeed, run.speed);
            for (int k = 0; k < 60; k++) yield return null;   // the new speed reaches a snapshot before the laps
            int second = _simNow?.SecondOfDay ?? 0;
            run.startedAt = $"{second / 3600:D2}:{second / 60 % 60:D2}";
            Debug.Log($"[Benchmark] laps at speed {run.speed} from {run.startedAt}{(run.warmup ? "" : ", cold (no warm-up lap)")}" +
                      $"{(run.pointer ? ", the pointer sweeping the screen" : "")}");
        }

        /// <summary>The swept pointer, each frame of the laps (-benchpointer): a figure eight over the middle of the screen.</summary>
        void BenchPointerFrame(BenchmarkReport.Run run, float seconds)
        {
            if (!run.pointer) return;
            var mouse = Mouse.current;
            if (mouse == null) return;
            float a = seconds * (2f * Mathf.PI / BenchPointerLoopSeconds);
            var at = new Vector2(Screen.width * (0.5f + 0.32f * Mathf.Sin(a)), Screen.height * (0.5f + 0.22f * Mathf.Sin(2f * a)));
            InputState.Change(mouse.position, at);
        }

        void StartBenchSim()
        {
            _benchTickMean ??= new int[1 << 17];
            _benchTickP99 ??= new int[1 << 17];
            _benchTickCount = 0;
            _benchHours = 0;
            _benchLastHour = _simNow != null ? _simNow.SecondOfDay / 3600 : -1;
        }

        /// <summary>Once a measured frame: the newest snapshot's tick numbers (no allocation).</summary>
        void SampleBenchSim()
        {
            var s = _simNow;
            if (s == null) return;
            if (_benchTickCount < _benchTickMean.Length && s.TickMeanMicros > 0)
            {
                _benchTickMean[_benchTickCount] = s.TickMeanMicros;
                _benchTickP99[_benchTickCount++] = s.TickP99Micros;
            }
            int hour = s.SecondOfDay / 3600;
            if (_benchLastHour >= 0 && hour != _benchLastHour) _benchHours++;
            _benchLastHour = hour;
        }

        void FinishBenchSim(BenchmarkReport.Run run)
        {
            run.hoursCrossed = _benchHours;
            int n = _benchTickCount;
            if (n == 0) return;
            long sum = 0;
            int most = 0;
            for (int k = 0; k < n; k++)
            {
                sum += _benchTickMean[k];
                if (_benchTickP99[k] > most) most = _benchTickP99[k];
            }
            var p99 = new int[n];
            Array.Copy(_benchTickP99, p99, n);
            Array.Sort(p99);
            run.tickMeanMicros = (int)(sum / n);
            run.tickP99MicrosP50 = p99[n / 2];
            run.tickP99MicrosMax = most;
        }

        /// <summary>-benchsave N, after the laps: N timed saves into a scratch folder beside the report.</summary>
        IEnumerator BenchSaves(string[] args, BenchmarkReport.Run run, string prefix)
        {
            int i = Array.IndexOf(args, "-benchsave");
            if (i < 0 || i + 1 >= args.Length || !int.TryParse(args[i + 1], out int count) || count <= 0) yield break;
            var open = OpenDesign.Current;
            if (open == null) { Debug.LogWarning("[Benchmark] -benchsave: no open design, nothing to save"); yield break; }
            string folder = prefix + "_saves";
            var times = new float[count];
            var totals = new float[count];
            for (int k = 0; k < count; k++)
            {
                for (int f = 0; f < 120; f++) yield return null;   // the clock moves between saves, as between autosaves
                open.MarkChanged();   // an autosave writes only a changed design; the clock's move is the change
                // Task 4.36 B2: the autosave as the game makes it. The main thread's part is the freeze (saveMs); the rest
                // runs on a task while frames go on (saveTotalMs).
                var watch = Stopwatch.StartNew();
                var pending = open.BeginAutosave(DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture), Application.version, folder);
                times[k] = (float)watch.Elapsed.TotalMilliseconds;
                if (pending == null) { Debug.LogWarning("[Benchmark] -benchsave: nothing to save"); continue; }
                var task = System.Threading.Tasks.Task.Run(pending.Run);
                while (!task.IsCompleted) yield return null;
                bool ok = !task.IsFaulted && task.Result;
                if (ok) open.FinishAutosave(pending);
                totals[k] = (float)watch.Elapsed.TotalMilliseconds;
                Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Benchmark] save {0} of {1}: {2:F1} ms on the main thread, {3:F1} ms in all{4}",
                                        k + 1, count, times[k], totals[k], ok ? "" : " (failed: " + task.Exception?.GetBaseException().Message + ")"));
            }
            run.saveMs = times;
            run.saveTotalMs = totals;
            run.saveReopen = ReopenCheck(folder);
            Debug.Log("[Benchmark] the last save, read back and written again: " + run.saveReopen);
            foreach (string scratch in new[] { folder, folder + "_reopen" })
            {
                try { if (Directory.Exists(scratch)) Directory.Delete(scratch, true); }
                catch (IOException e) { Debug.LogWarning($"[Benchmark] couldn't remove {scratch}: {e.Message}"); }
            }
        }

        /// <summary>
        /// Task 4.36 B2: the last autosave, written mid-play on the task, read back as a load would and written again to a
        /// second scratch folder: "same" when every file (save.json, the .sim sidecar, each tile) matches byte for byte.
        /// </summary>
        static string ReopenCheck(string folder)
        {
            string again = folder + "_reopen";
            try
            {
                var save = SaveStore.Read(folder);
                if (save.Recovered.Length > 0) return "recovered from the backup: " + save.Recovered;
                if (save.SimState == null) return "no simulation state in the save";
                if (Directory.Exists(again)) Directory.Delete(again, true);
                if (!SaveStore.Write(again, save)) return "refused";
                string[] Files(string root) => Directory.GetFiles(root, "*", SearchOption.AllDirectories)
                    .Select(f => f.Substring(root.Length)).Where(f => !f.EndsWith(SaveFile.BackupName, StringComparison.Ordinal))
                    .OrderBy(f => f, StringComparer.Ordinal).ToArray();
                var a = Files(folder);
                var b = Files(again);
                if (!a.SequenceEqual(b)) return $"different files ({a.Length} and {b.Length})";
                foreach (string f in a)
                    if (!File.ReadAllBytes(folder + f).AsSpan().SequenceEqual(File.ReadAllBytes(again + f))) return "differs: " + f;
                return $"same ({a.Length} files, sidecar {save.SimState.Bytes.Length / 1e6:F1} MB)";
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is UnauthorizedAccessException)
            {
                return "failed: " + e.Message;
            }
        }
    }
}
