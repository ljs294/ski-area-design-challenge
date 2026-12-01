using System;
using MountainPlanner.Simulation;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace MountainPlanner.App
{
    /// <summary>
    /// Task 4.34, part C (owner 2026-11-30: build it, dev-only): <c>-previewsnow MM-DD</c>. It shows winter at once for work
    /// that isn't about the weather.
    /// <list type="bullet">
    /// <item>The opening's static snowpack (the <c>-snowseed</c> picture) is scaled to a typical season's depth for the date and
    /// stamped straight away. No hour is simulated.</item>
    /// <item>It is flagged everywhere: a red PREVIEW SNOW banner stays up, the clock stays stopped, and Save, the autosave,
    /// <c>-simto</c> and <c>-savequit</c> are refused.</item>
    /// <item>It can never become a save or the start of a snow or weather test (the BB29 trap: snow that didn't come from the
    /// real simulation). The flag lives only on the command line, so nothing reaches a file.</item>
    /// </list>
    /// </summary>
    public sealed partial class MountainViewer
    {
        static bool _previewParsed;
        static int _previewMonth, _previewDay;

        /// <summary>The run is a preview: its snow is stamped, not simulated.</summary>
        internal static bool PreviewSnowWanted { get { ParsePreview(); return _previewMonth > 0; } }

        static void ParsePreview()
        {
            if (_previewParsed) return;
            _previewParsed = true;
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-previewsnow");
            if (i < 0) return;
            var parts = i + 1 < args.Length ? args[i + 1].Split('-') : new string[0];
            if (parts.Length == 2 && int.TryParse(parts[0], out int m) && int.TryParse(parts[1], out int d) && m >= 1 && m <= 12 && d >= 1 && d <= 31)
            {
                _previewMonth = m;
                _previewDay = d;
            }
            else
            {
                Debug.LogWarning("[PreviewSnow] -previewsnow needs a month-day (MM-DD), e.g. 02-15; February 15 it is");
                _previewMonth = 2;
                _previewDay = 15;
            }
        }

        /// <summary>
        /// A typical season's natural snow against the static snowpack's mid-winter depth: none on October 1, building through
        /// December, full from mid-February to mid-March, gone by June. A preview's look, not the simulation's numbers.
        /// </summary>
        internal static float PreviewShare(int month, int day)
        {
            // Days from October 1 (a year without February 29).
            var date = new DateTime(month >= 10 ? 2025 : 2026, month, Math.Min(day, DateTime.DaysInMonth(month >= 10 ? 2025 : 2026, month)));
            float t = (float)(date - new DateTime(2025, 10, 1)).TotalDays;
            float[] at = { 0, 45, 75, 106, 137, 165, 196, 226, 243 };   // Oct 1, Nov 15, Dec 15, Jan 15, Feb 15, Mar 15, Apr 15, May 15, Jun 1
            float[] share = { 0, 0.15f, 0.5f, 0.8f, 1, 1, 0.6f, 0.15f, 0 };
            if (t <= at[0]) return 0;
            for (int k = 1; k < at.Length; k++)
                if (t <= at[k]) return Mathf.Lerp(share[k - 1], share[k], (t - at[k - 1]) / (at[k] - at[k - 1]));
            return 0;
        }

        /// <summary>The snowpack a preview stamps: the static one scaled for the date.</summary>
        static float[] PreviewScaled(float[] metres)
        {
            float share = PreviewShare(_previewMonth, _previewDay);
            var scaled = (float[])metres.Clone();
            for (int c = 0; c < scaled.Length; c++) scaled[c] *= share;
            return scaled;
        }

        bool _previewSaid, _previewStopSaid;

        /// <summary>Once a frame from <see cref="RunClock"/>: the banner, and the clock kept still (a preview is never simulated on).</summary>
        void KeepPreviewStill(SimSnapshot s)
        {
            if (!PreviewSnowWanted) return;
            string when = System.Globalization.CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(_previewMonth) + " " + _previewDay;
            Hud?.ShowBanner($"PREVIEW SNOW, NOT SIMULATED · a typical {when} ({PreviewShare(_previewMonth, _previewDay) * 100:F0}% of mid-winter) · "
                            + "the clock stays stopped and this game can't be saved");
            if (!_previewSaid)
            {
                _previewSaid = true;
                Debug.Log($"[PreviewSnow] a typical {when}: the opening's snowpack at {PreviewShare(_previewMonth, _previewDay) * 100:F0}%, stamped, not simulated; " +
                          "no save, no clock");
            }
            if (s.Paused && s.Skip == SkipKind.None) return;
            if (s.Skip != SkipKind.None) SendSim(SimCommandKind.CancelSkip);
            SendSim(SimCommandKind.Pause);
            if (!_previewStopSaid && Hud != null) { _previewStopSaid = true; Hud.Toast("Preview snow: the clock stays stopped (it isn't simulated)"); }
        }
    }
}
