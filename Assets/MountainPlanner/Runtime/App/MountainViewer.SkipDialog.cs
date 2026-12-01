using System;
using System.Collections;
using System.Globalization;
using MountainPlanner.Simulation;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace MountainPlanner.App
{
    /// <summary>
    /// Task 4.34, the season fast-forward. Every skip (the player's, <c>-simto</c>'s) runs headless:
    /// <list type="bullet">
    /// <item>The worker stages nothing for the screen (<see cref="SimulationHost.QuietSkips"/>).</item>
    /// <item>Its snow hours run on the machine's cores (<see cref="SimulationHost.SkipSnowThreads"/>).</item>
    /// <item>The screen freezes on a still of the last frame: the camera is off and the frame rate is 10.</item>
    /// <item>A dialog shows where it is going and how far it has come.</item>
    /// </list>
    /// When the skip lands, the world takes the whole field once and draws again. <c>-plainskips</c> keeps the skips as they
    /// were before the task (the before-and-after numbers). The simulation's bytes are the same either way (QuietSkipTests).
    /// </summary>
    public sealed partial class MountainViewer
    {
        static bool? _plainSkips;
        /// <summary>-plainskips: skips feed the screen as they go and the snow keeps Pacing's threads (dev, for comparison).</summary>
        internal static bool PlainSkips => _plainSkips ??= Array.IndexOf(Environment.GetCommandLineArgs(), "-plainskips") >= 0;

        /// <summary>A skip's snow threads: the cores less one for the main thread, never fewer than play's, at most 16.</summary>
        static int SkipThreads => Math.Min(16, Math.Max(Pacing.Default.SnowThreads, Environment.ProcessorCount - 1));

        /// <summary>From <see cref="StartSimulation"/>: the new host's skips.</summary>
        void ConfigureSkips()
        {
            if (_sim == null) return;
            _sim.QuietSkips = !PlainSkips;
            _sim.SkipSnowThreads = PlainSkips ? 0 : SkipThreads;
            _sim.ProfileSkips = Array.IndexOf(Environment.GetCommandLineArgs(), "-skipprofile") >= 0;
        }

        // ---- a run of skips held as one (-simto holds it across its chain of skips) ----
        /// <summary>Set by <c>-simto</c> while it chains skips: the dialog stays up between them and names the run's goal.</summary>
        internal bool FastForwardHeld;
        internal string FastForwardGoal;
        internal long FastForwardFromMs = -1, FastForwardToMs = -1;
        /// <summary>The dialog's Cancel was chosen during a held run (<c>-simto</c> stops its chain).</summary>
        internal bool FastForwardCancelled;

        long _skipToMs = -1, _skipFromMs = -1;
        bool _ffOn, _ffFrozen, _ffCamWas, _ffWired;
        int _ffRateWas;
        float _ffFrom;
        Texture2D _ffStill;
        UnityEngine.Camera _ffCam;

        /// <summary>From <see cref="OnSimEvent"/>'s caller, before anything else: where a skip goes.</summary>
        void NoteSkipEvent(in SimEvent e)
        {
            if (e.Type == SimEventType.SkipStarted) { _skipToMs = e.Value; _skipFromMs = _simNow?.FaceMs ?? -1; }
            // -skipprofile (dev): where the skip's real time went, from the worker's report.
            if (e.Type == SimEventType.SkipFinished && _sim?.LastSkipProfile is string report)
                Debug.Log(report + $"{Environment.NewLine}  ({(PlainSkips ? "plain" : "quiet")} skip, {(PlainSkips ? Pacing.Default.SnowThreads : SkipThreads)} snow threads, {Environment.ProcessorCount} cores)");
        }

        static bool Headless => Application.isBatchMode || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null;

        /// <summary>
        /// Once a frame from <see cref="RunClock"/>: opens, updates or closes the dialog. True while a skip runs quietly, so the
        /// caller leaves the screen's per-frame work (the tiles, the lakes, the grass) until the skip lands.
        /// </summary>
        bool UpdateFastForward(SimSnapshot s)
        {
            if (PlainSkips) return false;
            bool active = s.Skip != SkipKind.None || FastForwardHeld;
            if (active && !_ffOn) BeginFastForward();
            else if (!active && _ffOn) EndFastForward();
            if (!_ffOn) return false;
            ShowFastForward(s);
            // Between a held run's skips too (-simdaily reads each morning's tiles, so it takes them as it goes).
            return s.Skip != SkipKind.None || (FastForwardHeld && !_simDaily);
        }

        void BeginFastForward()
        {
            _ffOn = true;
            _ffFrom = Time.unscaledTime;
            FastForwardCancelled = false;
            _ffRateWas = Application.targetFrameRate;
            Application.targetFrameRate = 10;   // headless or not: the main thread leaves the cores to the snow
            if (!_ffWired && Hud != null)
            {
                _ffWired = true;
                Hud.SkipCancelChosen += CancelFastForward;
            }
            if (!Headless) StartCoroutine(FreezeAtEndOfFrame());
        }

        /// <summary>A still of the frame just drawn, then the camera off: the world stands still under the dialog.</summary>
        IEnumerator FreezeAtEndOfFrame()
        {
            yield return new WaitForEndOfFrame();
            if (!_ffOn || _ffFrozen) yield break;
            try { _ffStill = ScreenCapture.CaptureScreenshotAsTexture(); }
            catch (Exception e) { Debug.LogWarning("[Skip] no still of the world: " + e.Message); _ffStill = null; }
            _ffCam = UnityEngine.Camera.main;
            _ffCamWas = _ffCam != null && _ffCam.enabled;
            if (_ffCam != null) _ffCam.enabled = false;
            _ffFrozen = true;
            if (_simNow != null) ShowFastForward(_simNow);
        }

        void EndFastForward()
        {
            _ffOn = false;
            FastForwardCancelled = false;
            Application.targetFrameRate = _ffRateWas;
            if (_ffFrozen && _ffCam != null) _ffCam.enabled = _ffCamWas;
            _ffFrozen = false;
            _ffCam = null;
            Hud?.HideSkip();
            if (_ffStill != null) { Destroy(_ffStill); _ffStill = null; }
            Debug.Log($"[Skip] the world draws again after {Time.unscaledTime - _ffFrom:F1} s");
        }

        void CancelFastForward()
        {
            if (!_ffOn) return;
            if (FastForwardHeld) FastForwardCancelled = true;
            if (_simNow != null && _simNow.Skip != SkipKind.None) SendSim(SimCommandKind.CancelSkip);
        }

        void ShowFastForward(SimSnapshot s)
        {
            if (Hud == null || !_ffFrozen && !Headless) return;   // the dialog opens with the still (the next end of frame)
            long from = FastForwardHeld && FastForwardFromMs >= 0 ? FastForwardFromMs : _skipFromMs;
            long to = FastForwardHeld && FastForwardToMs >= 0 ? FastForwardToMs : _skipToMs;
            float progress = to > from && from >= 0 ? (float)Math.Min(1, Math.Max(0, (double)(s.FaceMs - from) / (to - from)))
                                                    : s.SkipPermille / 1000f;
            string goal = FastForwardHeld && FastForwardGoal != null ? FastForwardGoal : to >= 0 ? SkipLabel(to) : "the next stop";
            float elapsed = Time.unscaledTime - _ffFrom;
            string left = progress > 0.02f && progress < 1 ? $" · about {Duration(elapsed * (1 - progress) / progress)} left" : "";
            string time = $"{(int)Math.Round(progress * 100)}% · {Duration(elapsed)} so far{left}";
            double days = from >= 0 ? (s.FaceMs - from) / (double)SimWorld.DayMs : 0;
            string pace = elapsed > 1 && days > 0 ? $"{days * 60 / elapsed:F0} game days a minute · " : "";
            string snow = s.TrailFineCells > 0 ? $"trail snow {s.TrailDepthMm / 25.4:F0} in on average · " : "";
            string open = s.Open ? "mountain open" : "mountain closed";
            string note = $"{pace}{snow}{open}. The world is frozen while the season is worked out; it draws once the skip lands.";
            Hud.ShowSkip($"Skipping to {goal}", "Now " + SkipLabel(s.FaceMs), progress, time, note, _ffStill);
            SkipShot(elapsed);
        }

        static string _skipShotPath;
        static bool _skipShotParsed, _skipShotTaken;

        /// <summary>-skipshot &lt;png&gt; (dev, the review picture): the dialog as the player sees it, once, 10 s into the skip.</summary>
        static void SkipShot(float elapsed)
        {
            if (!_skipShotParsed)
            {
                _skipShotParsed = true;
                var args = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(args, "-skipshot");
                if (i >= 0 && i + 1 < args.Length) _skipShotPath = System.IO.Path.GetFullPath(args[i + 1]);
            }
            if (_skipShotPath == null || _skipShotTaken || elapsed < 10) return;
            _skipShotTaken = true;
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_skipShotPath));
            ScreenCapture.CaptureScreenshot(_skipShotPath);
            Debug.Log("[Skip] the dialog's picture went to " + _skipShotPath);
        }

        static string Duration(float seconds)
        {
            if (seconds < 60) return $"{Math.Max(1, (int)Math.Round(seconds))} s";
            int m = (int)(seconds / 60), r = (int)(seconds % 60);
            return m < 60 ? $"{m} min {r:D2} s" : $"{m / 60} h {m % 60:D2} min";
        }
    }
}
