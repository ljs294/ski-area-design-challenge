using System;

namespace MountainPlanner.App
{
    /// <summary>
    /// One benchmark run's results (task 15), written as JSON by -benchmark and committed as the baseline under
    /// docs/perf/. tools/perf/compare.mjs reads it, so keep field names stable and bump <see cref="schema"/> on change.
    /// </summary>
    [Serializable]
    public sealed class BenchmarkReport
    {
        public string schema = "mountain-planner-benchmark/1";
        public string commit, builtUtc, measuredUtc;
        public bool commitDirty;
        public string gpu, cpu, unity;
        public int gpuMemoryMB, systemMemoryMB;
        public bool development;
        public string quality;
        public int width, height;
        public float renderScale, shadowDistance, lodBias;
        public int msaa;
        public string terrainDetail;
        public bool instancedTerrain, terrainShading, hud;
        public string site;
        public float siteSizeKm;
        public int trees;
        public int laps;
        public float lapSeconds;
        public FrameStats.Summary total;
        public Leg[] legs;
        /// <summary>The main thread's time in each step of the viewer's frame (FrameSteps; task 4.36). Empty from a release
        /// player and missing from files written before it; compare.mjs doesn't read it.</summary>
        public FrameSteps.StepTime[] steps;
        /// <summary>How this run was set up, and what it measured beside the frames (task 4.36 B0). Files written before it
        /// read the defaults.</summary>
        public Run run = new Run();
        public Budget budget;
        public Result result;

        [Serializable]
        public sealed class Leg
        {
            public string name;
            public FrameStats.Summary stats;
        }

        /// <summary>
        /// The performance programme's legs (task 4.36 B0; ledger PA-181, PA-184 to PA-186). Defaults: a warm-up lap, the
        /// clock at speed 1, no pointer, no save, 0 for what wasn't recorded.
        /// </summary>
        [Serializable]
        public sealed class Run
        {
            /// <summary>False with -nowarmup: the measured laps start cold, so first-use stalls land in them (PA-181).</summary>
            public bool warmup = true;
            /// <summary>The clock's speed through the laps, 1 to 4 (the bar's buttons): -benchspeed (PA-184).</summary>
            public int speed = 1;
            /// <summary>The game time the laps began at (HH:MM); -benchuntil waits for a time first (PA-184).</summary>
            public string startedAt = "";
            /// <summary>-benchpointer: the pointer sweeps the screen and every hover runs, as in play (PA-185).</summary>
            public bool pointer;
            /// <summary>The area's open time (s), the resort's own stopwatch (PA-186).</summary>
            public float openSeconds;
            /// <summary>The worker's tick over the measured laps (µs): the mean of the snapshots' means, and the median and
            /// worst of the snapshots' p99 (PA-186). 0 without a simulation.</summary>
            public int tickMeanMicros, tickP99MicrosP50, tickP99MicrosMax;
            /// <summary>Game hours the clock crossed in the measured laps.</summary>
            public int hoursCrossed;
            /// <summary>-benchsave N: each save's time on the main thread (ms), written to a scratch folder beside the
            /// report, never the save library (PA-186, PA-004).</summary>
            public float[] saveMs = Array.Empty<float>();
            /// <summary>Each save from its start to its files written, the task included (task 4.36 B2; 0 before B2, when
            /// the whole save was on the main thread and saveMs was all of it).</summary>
            public float[] saveTotalMs = Array.Empty<float>();
            /// <summary>The last save read back and written again: "same" when byte for byte (task 4.36 B2).</summary>
            public string saveReopen = "";
        }

        [Serializable]
        public sealed class Budget
        {
            public bool isChecked;
            public float p95Ms, p99Ms, percentOver50Ms, gfxMemoryMB;
            public long gcBytes;
        }

        /// <summary>
        /// Pass or fail against the budget; a check whose counter the player doesn't record counts as not measured.
        /// Garbage passes with under a byte per frame on average, no garbage collection and no recurring allocation
        /// (at most one frame in 10,000 allocating), the "0 bytes per frame in steady state" of 0.3 §8.
        /// </summary>
        [Serializable]
        public sealed class Result
        {
            public bool frameTime, garbage, memory, all;
            public bool garbageMeasured, memoryMeasured;
            public string summary;
        }
    }
}
