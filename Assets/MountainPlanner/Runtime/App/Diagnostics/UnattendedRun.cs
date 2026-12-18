using System;
using UnityEngine;

namespace MountainPlanner.App.Diagnostics
{
    /// <summary>
    /// Task 4.26 BB23: a run nobody watches quits with an error code when its setup fails, instead of waiting on an error
    /// screen until something kills it. A capture run given a bad <c>-opensave</c> threw in the viewer's start, which
    /// skipped every capture switch after it, so the player never quit and held the render lane for 2 hours (4.08,
    /// 2026-11-23). The rule doesn't depend on which capture switch was asked for: a run is unattended in batch mode, or
    /// as a job in a GPU lane (<c>tools/gpu/gpu.ps1</c> sets <c>MP_GPU_LANE</c> for every command it runs). The game
    /// played by hand keeps its error screen, and so does the editor (tests check their own errors; it can't quit).
    /// <para>BB25 (4.27's card capture, 2026-11-23): the same holds once the run has started. Its simulation's worker threw,
    /// the clock stopped, and the player waited for a day that never came until the lane's 120-minute limit.</para>
    /// </summary>
    public static class UnattendedRun
    {
        /// <summary>The exit code of an unattended run whose setup failed.</summary>
        public const int SetupFailedExitCode = 1;

        /// <summary>The exit code of an unattended run whose work stopped after its setup (BB25): the same.</summary>
        public const int StoppedExitCode = SetupFailedExitCode;

        /// <summary>The variable gpu.ps1 sets to the lane (measure or render) of every command it runs.</summary>
        public const string LaneVariable = "MP_GPU_LANE";

        /// <summary>Whether this run is unattended: batch mode, or a GPU lane's job.</summary>
        public static bool Active => IsUnattended(Application.isEditor, Application.isBatchMode, Environment.GetEnvironmentVariable(LaneVariable));

        /// <summary>The rule itself: a player (not the editor) in batch mode, or with any lane named.</summary>
        public static bool IsUnattended(bool editor, bool batchMode, string lane) => !editor && (batchMode || !string.IsNullOrWhiteSpace(lane));

        /// <summary>
        /// A setup step failed (<paramref name="what"/>, and the exception if there is one, which is logged here): an
        /// unattended run logs why and quits with <see cref="SetupFailedExitCode"/>. Returns whether it is quitting
        /// (false when someone is at the screen, which then shows the error as before).
        /// </summary>
        public static bool FailSetup(string what, Exception e = null) => Fail("setup failed", what, e, SetupFailedExitCode);

        /// <summary>
        /// The run's work stopped for good after its setup (<paramref name="what"/>: its simulation's worker threw, BB25),
        /// as <see cref="FailSetup"/>: an unattended run logs why and quits with <see cref="StoppedExitCode"/>.
        /// </summary>
        public static bool FailRun(string what, Exception e = null) => Fail("run stopped", what, e, StoppedExitCode);

        /// <summary>
        /// Whether this run is ending itself because it failed with nobody at the screen (<see cref="FailSetup"/>,
        /// <see cref="FailRun"/>): the one quit of an unattended run that isn't asked "save before leaving?", as nobody
        /// would answer (Bug Bash 2 BB112's runs). A quit somebody asks for (the menu, Alt+F4, the close box) never sets
        /// it, whatever the run's surroundings, so the game played by hand always asks.
        /// </summary>
        public static bool Quitting { get; private set; }

        static bool Fail(string kind, string what, Exception e, int code)
        {
            if (e != null) Debug.LogException(e);
            if (!Active) return false;
            Debug.LogError($"[Unattended] {kind} ({what}): quitting with exit code {code}");
            Quitting = true;
            Application.Quit(code);
            return true;
        }
    }
}
