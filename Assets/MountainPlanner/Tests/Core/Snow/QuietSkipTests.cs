using System;
using MountainPlanner.Simulation;
using NUnit.Framework;

namespace MountainPlanner.Tests
{
    /// <summary>
    /// Task 4.34, the season fast-forward: a quiet skip (no tiles for the screen while it runs, every tile once at its end) and
    /// a skip's snow on more threads leave the simulation's bytes exactly as a plain skip does. The rings are the screen's,
    /// not the state (SI-17), and the snow hour's units never read what another writes (BG-02 v4).
    /// </summary>
    public sealed class QuietSkipTests
    {
        static void Say(string line) { TestContext.Progress.WriteLine(line); TestContext.Out.WriteLine(line); }

        /// <summary>Real time that moves 2 ms a read: a skip takes many 50 ms batches, as in the game.</summary>
        sealed class MovingTime : IRealTime { long _t; public long Microseconds => _t += 2000; }

        static SimWorld World() =>
            TrailSnowWorldTests.World(600, TrailSnowWorldTests.Layout(TrailSnowWorldTests.Run(11, 150_000, neverGroom: false)));

        static void Drain(SimulationHost host)
        {
            host.Staging.Release(host.Staging.Written);
            host.FineStaging.Release(host.FineStaging.Written);
        }

        static long Written(SimulationHost host) => host.Staging.Written + host.FineStaging.Written;

        /// <summary>One Next third skip through the host, the screen's rings drained as the game does; the sidecar bytes after.</summary>
        static byte[] Skip(bool quiet, int threads, out long stagedDuring, out long stagedAtEnd, out int batches)
        {
            var w = World();
            w.JoinSnow();
            var host = new SimulationHost(w, new MovingTime(), threaded: false) { QuietSkips = quiet, SkipSnowThreads = threads };
            // What the opening stages first is not the skip's.
            for (int k = 0; k < 2000 && host.Service() >= 0; k++) Drain(host);
            Drain(host);
            host.Send(SimCommandKind.SkipToNextThird);
            stagedDuring = 0;
            batches = 0;
            long landedFrom = 0;
            for (int k = 0; k < 100_000; k++)
            {
                long before = Written(host);
                host.Service();
                var s = host.Latest;
                if (s.Skip == SkipKind.None && s.Tick > 0) { landedFrom = before; break; }
                batches++;
                stagedDuring += Written(host) - before;
                Drain(host);
            }
            Assert.That(host.Latest.Skip, Is.EqualTo(SkipKind.None), "the skip lands");
            for (int k = 0; k < 2000 && host.Service() >= 0; k++) Drain(host);
            stagedAtEnd = Written(host) - landedFrom;
            var bytes = w.SaveState();
            host.Dispose();
            return bytes;
        }

        [Test]
        public void QS01_AQuietSkipGivesTheSameBytesAndUpdatesTheScreenOnceAtTheEnd()
        {
            var plain = Skip(quiet: false, threads: 0, out long plainDuring, out _, out int batches);
            var quiet = Skip(quiet: true, threads: 0, out long quietDuring, out long quietAfter, out _);
            Say($"[quiet skip] {plain.Length} sidecar bytes, {batches} batches; tiles staged during the skip: plain {plainDuring}, quiet {quietDuring}; " +
                $"when the quiet one lands {quietAfter}");
            Assert.That(batches, Is.GreaterThan(1), "the skip runs in several batches");
            Assert.That(quiet, Is.EqualTo(plain), "the same simulation, byte for byte");
            Assert.That(plainDuring, Is.GreaterThan(0), "a plain skip feeds the screen as it goes");
            Assert.That(quietDuring, Is.Zero, "a quiet skip stages nothing while it runs");
            Assert.That(quietAfter, Is.GreaterThan(0), "and the whole field once when it lands");
        }

        [Test]
        public void QS02_ASkipsSnowOnAnyNumberOfThreadsGivesTheSameBytes()
        {
            var four = Skip(quiet: true, threads: 0, out _, out _, out _);
            foreach (int threads in new[] { 1, 2, Math.Max(3, Environment.ProcessorCount), 16 })
            {
                var other = Skip(quiet: true, threads: threads, out _, out _, out _);
                Assert.That(other, Is.EqualTo(four), $"{threads} snow threads against Pacing's {Pacing.Default.SnowThreads}");
            }
        }
    }
}
