using System.Text;

namespace MountainPlanner.Simulation
{
    /// <summary>
    /// Task 4.34 (dev, <c>-skipprofile</c>): where a skip's real time goes. The host's clock is read at the batch, the step, the
    /// snapshot and the snow hour's phases; nothing here is the state, and nothing reads it but the log. The snow hour's phases
    /// are timed on the crew's threads (each phase end runs on one thread alone, and the worker reads after the job's join).
    /// </summary>
    public sealed class SkipProfile
    {
        readonly IRealTime _clock;
        public SkipProfile(IRealTime clock) { _clock = clock; }
        internal long Now => _clock.Microseconds;

        // ---- the worker ----
        internal long BatchUs, StepUs, PublishUs, SnowWaitUs, HourRollUs, LandUs, TrailHourUs;
        internal int Batches;
        internal long Ticks;
        // ---- the snow hour, on the crew (wall time from launch to done, and per phase) ----
        internal long HourUs, AUs, ShedUs, DriftUs, CUs, ShedCUs, CapUs;
        internal int Hours, WetHours, DriftHours, OverlapHours;
        // ---- the trails' hour's parts, and the shed walk's work ----
        internal long WearUs, GroomUs, RollUpUs, SummariseUs, GroomSinceUs, RateUs;
        /// <summary>The ratings' two parts summed over the crew (thread time), the hours they ran on the crew, the most fine cells
        /// one trail has.</summary>
        internal long RateEdgeUs, RateLineUs, RateBiggest;
        internal int RateCrewHours;
        internal long Sheds, ShedSlideSteps, ShedFans;
        /// <summary>Phase C's band work summed over the crew (each band's own time), and the longest band's in all.</summary>
        internal long CWorkUs, CLongestUs;
        internal int CThreads;
        /// <summary>Phase C's parts (every 8th cell timed, so × 8; the row read timed whole) and its cells (every 8th counted).</summary>
        internal readonly long[] CPartUs = new long[8], CCount = new long[7];

        internal void AddC(long read, long incoming, long sky, long step, long keep, long cond, long fine, long tail)
        {
            System.Threading.Interlocked.Add(ref CPartUs[0], read);
            System.Threading.Interlocked.Add(ref CPartUs[1], incoming * 8);
            System.Threading.Interlocked.Add(ref CPartUs[2], sky * 8);
            System.Threading.Interlocked.Add(ref CPartUs[3], step * 8);
            System.Threading.Interlocked.Add(ref CPartUs[4], keep * 8);
            System.Threading.Interlocked.Add(ref CPartUs[5], cond * 8);
            System.Threading.Interlocked.Add(ref CPartUs[6], fine * 8);
            System.Threading.Interlocked.Add(ref CPartUs[7], tail * 8);
        }

        internal void CountC(long cells, long land, long bare, long step, long fine, long sun, long masked)
        {
            System.Threading.Interlocked.Add(ref CCount[0], cells * 8);
            System.Threading.Interlocked.Add(ref CCount[1], land * 8);
            System.Threading.Interlocked.Add(ref CCount[2], bare * 8);
            System.Threading.Interlocked.Add(ref CCount[3], step * 8);
            System.Threading.Interlocked.Add(ref CCount[4], fine * 8);
            System.Threading.Interlocked.Add(ref CCount[5], sun * 8);
            System.Threading.Interlocked.Add(ref CCount[6], masked);
        }

        static string Ms(long us) => $"{us / 1000.0:F0} ms";
        static string Pct(long part, long whole) => whole > 0 ? $"{100.0 * part / whole:F0}%" : "-";

        /// <summary>The log's lines.</summary>
        public string Report(long faceDays)
        {
            var b = new StringBuilder();
            long other = StepUs - SnowWaitUs - HourRollUs - LandUs;
            b.Append($"[SkipProfile] {Batches} batches, {Ticks} ticks, {faceDays} face days; worker {Ms(BatchUs)}\n");
            b.Append($"  steps {Ms(StepUs)} ({Pct(StepUs, BatchUs)}): waiting for the snow hour {Ms(SnowWaitUs)} ({Pct(SnowWaitUs, BatchUs)}), " +
                     $"the hour's roll {Ms(HourRollUs)} (trails' hour {Ms(TrailHourUs)}), landing {Ms(LandUs)}, every other tick's work {Ms(other)} ({Pct(other, BatchUs)})\n");
            b.Append($"  snapshots {Ms(PublishUs)} ({Pct(PublishUs, BatchUs)}); the rest of the batch {Ms(BatchUs - StepUs - PublishUs)}\n");
            if (Hours > 0)
                b.Append($"  snow hours {Hours} ({WetHours} wet, {DriftHours} drifting): {HourUs / 1000.0 / Hours:F1} ms each on the crew; " +
                         $"A {Ms(AUs)}, pile caps {Ms(CapUs)}, shed walk {Ms(ShedUs)}, drift {Ms(DriftUs)}, C {Ms(CUs)}, the walk and C side by side " +
                         $"{Ms(ShedCUs)} ({OverlapHours} hours); in all {Ms(HourUs)}\n" +
                         $"  sheds {Sheds} ({(WetHours > 0 ? Sheds / WetHours : 0)} a wet hour): {ShedSlideSteps} slide steps, {ShedFans} fans\n" +
                         $"  C's bands: {Ms(CWorkUs)} of work in {Ms(CUs + ShedCUs)} on {CThreads} threads; " +
                         $"the longest band's hours {Ms(CLongestUs)}\n" +
                         $"  C's parts (thread time): weather row read {Ms(CPartUs[0])}, water in + bare cells {Ms(CPartUs[1])}, " +
                         $"sky and sun {Ms(CPartUs[2])}, snow energy {Ms(CPartUs[3])}, packed loss {Ms(CPartUs[4])}, conditions {Ms(CPartUs[5])}, " +
                         $"trail snow {Ms(CPartUs[6])}, planes + hash {Ms(CPartUs[7])}\n" +
                         $"  C's cells (≈): {CCount[0]:N0} visited, {CCount[1]:N0} on land, {CCount[2]:N0} bare, {CCount[3]:N0} stepped " +
                         $"({CCount[5]:N0} in sun, {CCount[4]:N0} with trail snow), {CCount[6]:N0} skipped in bare tiles\n");
            b.Append($"  trails' hour: wear {Ms(WearUs)}, grooming {Ms(GroomUs)}, roll-up {Ms(RollUpUs)}, summary {Ms(SummariseUs)}, " +
                     $"since groomed {Ms(GroomSinceUs)}, ratings {Ms(RateUs)} (thread time: surfaces {Ms(RateEdgeUs)}, lines {Ms(RateLineUs)}; " +
                     $"{RateCrewHours} hours on the crew; the biggest trail {RateBiggest:N0} fine cells)");
            return b.ToString();
        }
    }
}
