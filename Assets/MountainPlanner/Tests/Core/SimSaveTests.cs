using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Water;
using MountainPlanner.Persistence.Saves;
using MountainPlanner.Simulation;
using NUnit.Framework;

namespace MountainPlanner.Tests
{
    // Engine-free: these sources also build and run under plain .NET (tools/domain-tests). Task 4.03 PR B: the sidecar
    // (SI-12 v2), the worker's snow and its staging ring (SI-17). Each test names its p4-02 rule.
    public sealed class SimSaveTests
    {
        static readonly Pacing P = Pacing.Default;
        const long Day = SimWorld.DayMs;

        /// <summary>A small field, so the tests stay quick: 150 × 90 cells is 3 × 2 tiles, the last ones partial.</summary>
        const int FieldW = 150, FieldH = 90;

        static SimSnowpack Snowpack(int seed, int x = 0, int y = 0, int w = FieldW, int h = FieldH)
        {
            var mm = new ushort[w * h];
            for (int i = 0; i < mm.Length; i++) mm[i] = (ushort)((i * 37 + seed * 101) % 2000);
            return new SimSnowpack(FieldW, FieldH, x, y, w, h, mm);
        }

        /// <summary>The golden script's world part way through its first season, with snow and a mid-run design change.</summary>
        static SimWorld Played(long untilFaceMs, out List<SeasonRunner.Scripted> rest)
        {
            var w = new SimWorld(P, SeasonRunner.GoldenDesign(1, false), SimSite.None, 2026);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetSnowpack, 0, Snowpack(1)));
            var script = SeasonRunner.GoldenScript(P);
            SeasonRunner.Run(w, script, untilFaceMs, null);
            rest = script.FindAll(c => c.Tick > w.Tick);
            return w;
        }

        static List<ulong> Hours(SimWorld w, List<SeasonRunner.Scripted> script, long untilFaceMs)
        {
            var hashes = new List<ulong>();
            SeasonRunner.Run(w, script, untilFaceMs, (i, x) => hashes.Add(x));
            return hashes;
        }

        [Test]
        public void SI12_ARestoredSaveHasTheSameFutureAsNotSaving()
        {
            // Saved at 1:00 on Day 8 with the ropes running and the seed pinned; the future holds the third lift, the seed's
            // release, the closing in March, summer and the next October.
            long saveAt = 7 * Day + 13 * SimWorld.HourMs + 1_234_000;
            var a = Played(saveAt, out var rest);
            byte[] bytes = a.SaveState();
            var b = SimSidecar.Read(bytes, P, a.Design, SimSite.None, out var header);
            Assert.That(b.Hash(), Is.EqualTo(a.Hash()), "the restored state is the saved one");
            Assert.That(header.Tick, Is.EqualTo(a.Tick));
            // Snow mid-way (as an edit sends it) in both, then the rest of the script.
            var snow = SimCommand.Of(SimCommandKind.SetSnowpack, 0, Snowpack(2, 70, 10, 40, 30));
            a.ApplyNow(snow);
            b.ApplyNow(snow);
            long until = 140 * Day;
            Assert.That(Hours(b, rest, until), Is.EqualTo(Hours(a, rest, until)), "hour for hour, the same future");
            Assert.That(b.Hash(), Is.EqualTo(a.Hash()));
        }

        [Test]
        public void SI12_TheSidecarReadsBackToTheSameBytes()
        {
            var a = Played(30 * Day, out _);
            byte[] bytes = a.SaveState();
            var b = SimSidecar.Read(bytes, P, a.Design, SimSite.None, out _);
            Assert.That(b.SaveState(), Is.EqualTo(bytes));
            Assert.That(SimSidecar.VersionOf(bytes), Is.EqualTo(SimSidecar.Version));
        }

        /// <summary>
        /// Task 4.14 hotfix: a save with a dam's reservoir (kind 3) and a pond in its water table reads back. The reader
        /// refused kind 3, so a game saved with a dam lost its clock on reopen.
        /// </summary>
        [Test]
        public void LK_ASaveWithAPondAndAReservoirReadsBack()
        {
            var a = Played(10 * Day, out _);
            var t = LakeTests.FourBodies();
            t = t.WithPond(0x40, new[] { 200, 201, 216, 217 }, 80, 6500, WaterBodyKind.Pond);
            t = t.WithPond(0x50, new[] { 230, 231, 246, 247 }, 150, 6510, WaterBodyKind.Reservoir);
            a.ApplyNow(SimCommand.Of(SimCommandKind.SetWaterBodies, 0, t));
            byte[] bytes = a.SaveState();
            var b = SimSidecar.Read(bytes, P, a.Design, SimSite.None, out _);
            Assert.That(b.SaveState(), Is.EqualTo(bytes));
            Assert.That(b.Hash(), Is.EqualTo(a.Hash()));
            Assert.That(t.Ponds, Is.EqualTo(2));
            Assert.That(WaterBodyTable.Of(t.Width, t.Depth, t.OriginXMm, t.OriginYMm, t.Mask, Bodies(t), t.MaxPonds).Ponds, Is.EqualTo(2),
                        "Of counts a reservoir as WithPond does");
        }

        static WaterBody[] Bodies(WaterBodyTable t)
        {
            var bodies = new WaterBody[t.Count];
            for (int i = 0; i < t.Count; i++) bodies[i] = t[i];
            return bodies;
        }

        [Test]
        public void SI12_StagedCommandsAreInTheSave()
        {
            // A command staged for the next tick (the host's, while running) is saved as applied: it would apply first anyway.
            var a = Played(10 * Day, out _);
            var b = SimSidecar.Read(a.SaveState(), P, a.Design, SimSite.None, out _);
            a.Stage(SimCommand.Of(SimCommandKind.SetMountainOpen, 0));
            byte[] withStaged = a.SaveState();
            b.ApplyNow(SimCommand.Of(SimCommandKind.SetMountainOpen, 0));
            Assert.That(SimSidecar.Read(withStaged, P, a.Design, SimSite.None, out _).Hash(), Is.EqualTo(b.Hash()));
        }

        [Test]
        public void SI12_ADamagedSidecarIsRefusedAndANewerOneSaysSo()
        {
            var a = Played(5 * Day, out _);
            byte[] bytes = a.SaveState();
            var flipped = (byte[])bytes.Clone();
            flipped[60] ^= 0x10;   // inside the state
            Assert.Throws<InvalidDataException>(() => SimSidecar.Read(flipped, P, a.Design, SimSite.None, out _));
            Assert.Throws<InvalidDataException>(() => SimSidecar.Read(bytes.AsSpan(0, bytes.Length - 9).ToArray(), P, a.Design, SimSite.None, out _));
            var newer = (byte[])bytes.Clone();
            newer[4] = (byte)(SimSidecar.Version + 1);
            var e = Assert.Throws<NotSupportedException>(() => SimSidecar.Read(newer, P, a.Design, SimSite.None, out _));
            Assert.That(e.Message, Does.Contain("newer"));
            Assert.Throws<InvalidDataException>(() => SimSidecar.Read(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 }, P, a.Design, SimSite.None, out _));
        }

        [Test]
        public void SI20_ASaveOverAnotherDesignKeepsEachLiftsRopeByID()
        {
            // The save's design isn't the one the state ran with (an edit after the state was taken): lifts keep their ropes.
            var a = Played(70 * Day, out _);
            long rope = a.RunMsOf(101);
            Assert.That(rope, Is.GreaterThan(0));
            var b = SimSidecar.Read(a.SaveState(), P, SeasonRunner.GoldenDesign(9, false), SimSite.None, out _);
            Assert.That(b.RunMsOf(101), Is.EqualTo(rope));
            Assert.That(b.RunMsOf(303), Is.EqualTo(-1), "the third lift isn't in that design");
        }

        [Test]
        public void SI17_TheWorkersSnowIsWholeMillimetresInTheHash()
        {
            var w = new SimWorld(P, SeasonRunner.GoldenDesign(1, false), SimSite.None, 2026);
            ulong bare = w.Hash();
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetSnowpack, 0, Snowpack(1)));
            Assert.That(w.Snow.Set, Is.True);
            ulong snowy = w.Hash();
            Assert.That(snowy, Is.Not.EqualTo(bare));
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetSnowpack, 0, new SimSnowpack(FieldW, FieldH, 149, 89, 1, 1, new ushort[] { 7 })));
            Assert.That(w.Snow[149, 89], Is.EqualTo(7));
            Assert.That(w.Hash(), Is.Not.EqualTo(snowy), "one cell of the last partial tile changes the hash");
            Assert.That(SimSnowpack.ToMillimetres(0.3048f), Is.EqualTo(305));
            Assert.That(SimSnowpack.ToMillimetres(-1), Is.EqualTo(0));
            Assert.That(SimSnowpack.ToMillimetres(float.NaN), Is.EqualTo(0));
            Assert.That(SimSnowpack.ToMillimetres(1e9f), Is.EqualTo(ushort.MaxValue));
        }

        [Test]
        public void SI17_ARectangleOutsideTheFieldIsRefused()
        {
            var w = new SimWorld(P, SeasonRunner.GoldenDesign(1, false), SimSite.None, 2026);
            long before = w.Events.Count;
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetSnowpack, 0, new SimSnowpack(FieldW, FieldH, 140, 0, 20, 1, new ushort[20])));
            Assert.That(w.Events.TryGet(before, out var e) && e.Type == SimEventType.CommandRejected, Is.True);
        }

        [Test]
        public void SI17_TilesReachTheRingRoundRobinAndWaitWhileItsFull()
        {
            var w = new SimWorld(P, SeasonRunner.GoldenDesign(1, false), SimSite.None, 2026);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetSnowpack, 0, Snowpack(1)));
            Assert.That(w.Snow.TilesDue, Is.EqualTo(6));
            var ring = new TileStagingRing(4);
            Assert.That(w.StageSnow(ring, paused: true), Is.EqualTo(4), "four slots, then the ring is full");
            Assert.That(w.Snow.TilesDue, Is.EqualTo(2));
            Assert.That(w.StageSnow(ring, paused: true), Is.Zero);
            // The reader copies the slots out and hands them back; every cell matches the field.
            var seen = new HashSet<(int, int)>();
            void Drain()
            {
                for (long n = ring.Released; n < ring.Written; n++)
                {
                    ring.Read(n, out int x, out int y, out int tw, out int th, out int offset, out ushort[] cells);
                    seen.Add((x, y));
                    for (int j = 0; j < th; j++)
                        for (int i = 0; i < tw; i++)
                            Assert.That(cells[offset + j * tw + i], Is.EqualTo(w.Snow[x + i, y + j]));
                }
                ring.Release(ring.Written);
            }
            Drain();
            Assert.That(w.StageSnow(ring, paused: true), Is.EqualTo(2));
            Drain();
            Assert.That(seen, Has.Count.EqualTo(6));
            Assert.That(seen, Does.Contain((128, 64)), "the partial corner tile");
            Assert.That(w.Snow.TilesDue, Is.Zero);
            Assert.Throws<ArgumentOutOfRangeException>(() => ring.Release(ring.Written + 1));
        }

        [Test]
        public void SI17_WhileRunningATileStagesAtMostOnceEveryFlush()
        {
            var w = new SimWorld(P, SeasonRunner.GoldenDesign(1, false), SimSite.None, 2026);
            var ring = new TileStagingRing(64);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetSnowpack, 0, Snowpack(1)));
            Assert.That(w.StageSnow(ring, paused: false), Is.EqualTo(6));
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetSnowpack, 0, Snowpack(2, 0, 0, 10, 10)));
            Assert.That(w.StageSnow(ring, paused: false), Is.Zero, "staged this tick already");
            while (w.Tick < P.TileFlushTicks) w.Step(1);
            Assert.That(w.StageSnow(ring, paused: false), Is.EqualTo(1));
        }

        [Test]
        public void SI17_StagingNeverChangesTheState()
        {
            var a = new SimWorld(P, SeasonRunner.GoldenDesign(1, false), SimSite.None, 2026);
            var b = new SimWorld(P, SeasonRunner.GoldenDesign(1, false), SimSite.None, 2026);
            foreach (var w in new[] { a, b }) w.ApplyNow(SimCommand.Of(SimCommandKind.SetSnowpack, 0, Snowpack(3)));
            a.StageSnow(new TileStagingRing(2), paused: true);
            Assert.That(a.Hash(), Is.EqualTo(b.Hash()));
            Assert.That(a.SaveState(), Is.EqualTo(b.SaveState()));
        }

        [Test]
        public void SI17_TheScreensFieldTakesAStagedTileInMetres()
        {
            var field = new Domain.Snow.SnowDepthField(FieldW, FieldH, 8);
            field.TakeDirty();
            var cells = new ushort[] { 0, 0, 305, 1000, 1, 65535 };
            field.CopyMillimetres(cells, 2, 148, 88, 2, 2);
            Assert.That(field[148, 88], Is.EqualTo(0.305f).Within(1e-6f));
            Assert.That(field[149, 88], Is.EqualTo(1f).Within(1e-6f));
            Assert.That(field[148, 89], Is.EqualTo(0.001f).Within(1e-7f));
            Assert.That(field[149, 89], Is.EqualTo(65.535f).Within(1e-4f));
            Assert.That(field.TakeDirty(), Is.EqualTo((148, 88, 2, 2)));
            Assert.Throws<ArgumentOutOfRangeException>(() => field.CopyMillimetres(cells, 2, 149, 88, 2, 2));
        }

        [Test]
        public void SI08_AWorldWithoutSnowHashesAsBefore()
        {
            // The golden fold predates the snow field: a world that never had snow must not move it.
            Assert.That(SeasonRunner.GoldenFold(P, 20, weather: SimWeatherTests.Golden()), Is.EqualTo(SeasonRunner.GoldenFold(P, 20, 1, weather: SimWeatherTests.Golden())));
            var w = new SimWorld(P, SeasonRunner.GoldenDesign(1, false), SimSite.None, 2026);
            Assert.That(w.Snow.Width, Is.Zero);
        }

        // ---------- the host ----------

        sealed class FakeTime : IRealTime
        {
            public long Microseconds { get; set; }
        }

        [Test]
        public void SI12_TheHostHandsOverItsStateAtATickBoundary()
        {
            var t = new FakeTime();
            var w = new SimWorld(P, SeasonRunner.GoldenDesign(1, false), SimSite.None, 2026);
            var h = new SimulationHost(w, t, threaded: false);
            h.Send(SimCommandKind.SetSpeed, 3);
            h.Send(SimCommandKind.SetMountainOpen, 1);
            t.Microseconds += 3_000_000;
            h.Service();
            var request = new SimStateRequest();
            h.Send(SimCommandKind.SaveState, 0, request);
            h.Service();
            Assert.That(request.Wait(0), Is.True);
            var back = SimSidecar.Read(request.Bytes, P, w.Design, SimSite.None, out var header);
            Assert.That(header.Tick, Is.EqualTo(w.Tick));
            Assert.That(back.Hash(), Is.EqualTo(w.Hash()));
            Assert.That(back.Open, Is.True, "the open command before it is in the state");
        }

        [Test]
        public void SI17_TheHostStagesSnowWhilePausedAndSaysHowManyInTheSnapshot()
        {
            var t = new FakeTime();
            var w = new SimWorld(P, SeasonRunner.GoldenDesign(1, false), SimSite.None, 2026);
            var h = new SimulationHost(w, t, threaded: false);
            Assert.That(h.Latest.SnowSet, Is.False);
            h.Send(SimCommandKind.SetSnowpack, 0, Snowpack(1));
            int wait = h.Service();
            Assert.That(h.Latest.SnowSet, Is.True);
            Assert.That(h.Latest.StagedTiles, Is.EqualTo(6));
            Assert.That(h.Latest.Tick, Is.Zero, "paused: the snow showed without time passing");
            Assert.That(wait, Is.EqualTo(-1), "nothing due: the worker sleeps until a command");
        }

        // ---------- the save folder ----------

        string _root;

        [SetUp]
        public void SetUp() => _root = Path.Combine(Path.GetTempPath(), "mp-sim-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, true);
        }

        static SaveFile SaveWith(byte[] sim) => new SaveFile
        {
            Name = "Sim", SavedUtc = "2026-11-08T12:00:00Z", GameVersion = "test", PackageId = "pkg", HeightsSha256 = "",
            Design = DesignDocument.Empty(5), SimState = sim == null ? null : new SimSidecarBytes(sim, SimSidecar.Version),
        };

        [Test]
        public void SI12_TheSaveKeepsItsSidecarUnderItsHashAndSweepsTheOldOne()
        {
            var a = Played(3 * Day, out _);
            byte[] first = a.SaveState();
            string folder = Path.Combine(_root, "save-001");
            Assert.That(SaveStore.Write(folder, SaveWith(first)), Is.True);
            var back = SaveStore.Read(folder);
            Assert.That(back.SimState.Bytes, Is.EqualTo(first));
            Assert.That(back.Sim?.Sha256, Is.EqualTo(SaveTileFile.Hash(first)));
            Assert.That(back.Recovered, Is.Empty);
            // Two saves later the first sidecar is neither save.json's nor the backup's, so it goes.
            SeasonRunner.Run(a, null, 4 * Day, null);
            byte[] second = a.SaveState();
            SaveStore.Write(folder, SaveWith(second));
            SaveStore.Write(folder, SaveWith(second));
            Assert.That(Directory.GetFiles(Path.Combine(folder, SaveStore.SimFolder)), Has.Length.EqualTo(1));
            Assert.That(SaveStore.Read(folder).SimState.Bytes, Is.EqualTo(second));
        }

        [Test]
        public void SI12_ALostOrDamagedSidecarOpensTheDesignWithoutItsClock()
        {
            var a = Played(3 * Day, out _);
            string folder = Path.Combine(_root, "save-001");
            SaveStore.Write(folder, SaveWith(a.SaveState()));
            string file = Directory.GetFiles(Path.Combine(folder, SaveStore.SimFolder))[0];
            byte[] bytes = File.ReadAllBytes(file);
            bytes[20] ^= 1;
            File.WriteAllBytes(file, bytes);
            var damaged = SaveStore.Read(folder);
            Assert.That((damaged.SimState, damaged.Sim), Is.EqualTo(((SimSidecarBytes)null, (SimSidecarRef?)null)));
            Assert.That(damaged.Recovered, Does.Contain("damaged"));
            File.Delete(file);
            var lost = SaveStore.Read(folder);
            Assert.That(lost.SimState, Is.Null);
            Assert.That(lost.Recovered, Does.Contain("missing"));
            Assert.That(lost.Design.Seed, Is.EqualTo(5UL), "the design still opens");
        }

        [Test]
        public void SI12_ASaveWithoutASimulationWritesNull()
        {
            string folder = Path.Combine(_root, "save-001");
            SaveStore.Write(folder, SaveWith(null));
            Assert.That(File.ReadAllText(Path.Combine(folder, SaveFile.FileName)), Does.Contain("\"Sim\": null"));
            Assert.That(Directory.Exists(Path.Combine(folder, SaveStore.SimFolder)), Is.False);
            Assert.That(SaveStore.Read(folder).SimState, Is.Null);
        }

        [Test]
        public void SI12_OpenDesignAsksTheSimulationAtEachSaveAndHandsTheLoadedOneBack()
        {
            var a = Played(3 * Day, out _);
            byte[] state = a.SaveState();
            var open = OpenDesign.New(_root, "pkg", "");
            int asked = 0;
            open.Simulation = () => { asked++; return new SimSidecarBytes(state, SimSidecar.Version); };
            Assert.That(open.SaveAs("Mine", "2026-11-08T12:00:00Z", "test"), Is.True);
            Assert.That(asked, Is.EqualTo(1));
            var again = OpenDesign.Load(_root, open.SaveFolder, "pkg", "");
            Assert.That(again.LoadedSimulation.Bytes, Is.EqualTo(state));
            Assert.That(OpenDesign.New(_root, "pkg", "").LoadedSimulation, Is.Null);
        }

        // ---------- the frozen format (0.3 §5) ----------

        /// <summary>The fixtures' world: the golden script to 10:00 on Day 4 of its first season, with a small snow field.</summary>
        static byte[] FixtureState()
        {
            var w = Played(3 * Day + 10 * SimWorld.HourMs, out _);
            return w.SaveState();
        }

        /// <summary>v2's world adds lift operations (task 4.11): a line on the first lift, a feeder, a hold on the second.</summary>
        static byte[] FixtureTwo()
        {
            var w = Played(3 * Day + 9 * SimWorld.HourMs, out _);
            w.ApplyNow(SimCommand.Of(SimCommandKind.FeedLine, 0, new LiftFeed(101, 120, 20)));
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetGust, 60));
            while (w.FaceMs < 3 * Day + 10 * SimWorld.HourMs) w.Step(1);
            return w.SaveState();
        }

        static string FixtureFile(int version) => Path.Combine(TestData.Folder(Path.Combine("formats", $"v{version}-sim")), "golden.sim");

        /// <summary>v1 (task 4.03) still opens: the v1 → v2 step leaves the lines and chairs empty and keeps the holds.</summary>
        [Test]
        public void TheVersionOneSidecarStillOpens()
        {
            byte[] fixture = File.ReadAllBytes(FixtureFile(1));
            Assert.That(SimSidecar.VersionOf(fixture), Is.EqualTo(1));
            var w = SimSidecar.Read(fixture, P, SeasonRunner.GoldenDesign(1, false), SimSite.None, out var header);
            Assert.That(header.SidecarVersion, Is.EqualTo(1));
            Assert.That((w.Phase, w.SeasonDay, w.Snow.Width, w.Snow.Height), Is.EqualTo((SeasonPhase.Season, 4, FieldW, FieldH)));
            Assert.That(w.RunMsOf(101), Is.GreaterThan(0), "the ropes have run");
            Assert.That((w.LineOf(101), w.LedgerOf(101).riding), Is.EqualTo((0, 0)), "v1 had no lines");
            for (int i = 0; i < 1000; i++) w.Step(1);
            Assert.That(w.StatusOf(101), Is.EqualTo(LiftOpStatus.Open), "and it plays on");
        }

        /// <summary>
        /// v2 (task 4.11) still opens. Its bytes are untouched, so it carries the Pacing table of its own day and the
        /// line layout of its own day: from v4 a line is a chain over skier slots, so v2's queued skiers and riders are
        /// read and let go (counted as having left the line), exactly as v1's absent lines were when v2 added them.
        /// Everything else comes back: the holds, the carriers, the day's lift ledger, the way down.
        /// </summary>
        [Test]
        public void TheVersionTwoSidecarStillOpens()
        {
            byte[] fixture = File.ReadAllBytes(FixtureFile(2));
            Assert.That(SimSidecar.VersionOf(fixture), Is.EqualTo(2));
            var w = SimSidecar.Read(fixture, P, SeasonRunner.GoldenDesign(1, false), SimSite.None, out var header);
            Assert.That(header.SidecarVersion, Is.EqualTo(2));
            Assert.That((w.Phase, w.SeasonDay), Is.EqualTo((SeasonPhase.Season, 4)));
            Assert.That(w.HeldNow(202), Is.True, "the hold came back");
            Assert.That(w.LineOf(101), Is.Zero, "v2's line is read and let go at the v4 step");
            Assert.That(w.LedgerOf(101).leftInLine, Is.GreaterThan(0), "and those skiers are counted as having left it");
            Assert.That(w.SkierCount, Is.Zero, "a save from before the guests opens on an empty hill");
            Assert.That(w.ReputationOf(0), Is.EqualTo(P.StartRep), "with every reputation at its start (GU-18)");
            for (int i = 0; i < 1000; i++) w.Step(1);
            Assert.That(w.Phase, Is.EqualTo(SeasonPhase.Season), "and it plays on");
        }

        /// <summary>
        /// v4 (task 4.12) still opens. Its bytes are untouched (made under Pacing v3); from v5 the reader turns its whole-mph
        /// top-station gusts into tenths and starts the weather (task 4.05) from October 1 of its year.
        /// </summary>
        [Test]
        public void TheVersionFourSidecarStillOpens()
        {
            byte[] fixture = File.ReadAllBytes(FixtureFile(4));
            Assert.That(SimSidecar.VersionOf(fixture), Is.EqualTo(4));
            var w = SimSidecar.Read(fixture, P, SeasonRunner.GoldenDesign(1, false), SimSite.None, out var header);
            Assert.That(header.SidecarVersion, Is.EqualTo(4));
            Assert.That(header.PacingVersion, Is.EqualTo(3), "the fixture was made with Pacing v3 and stays unedited");
            Assert.That((w.Phase, w.SeasonDay), Is.EqualTo((SeasonPhase.Season, 4)));
            Assert.That(w.LineOf(101), Is.GreaterThan(0));
            Assert.That(w.HeldNow(202), Is.True);
            Assert.That(w.Weather, Is.Null, "no weather given: the stand-in hour");
            Assert.That(SimSidecar.VersionOf(w.SaveState()), Is.EqualTo(SimSidecar.Version), "it saves as the newest version");
        }

        /// <summary>
        /// v5 (task 4.05 PR B) still opens, its bytes untouched: from v6 the reader starts the named events, alerts and the
        /// crowd's weather lines empty and issues the forecast at once (WX-32: the sheet is never saved, only made).
        /// </summary>
        [Test]
        public void TheVersionFiveSidecarStillOpens()
        {
            byte[] fixture = File.ReadAllBytes(FixtureFile(5));
            var w = SimSidecar.Read(fixture, P, SeasonRunner.GoldenDesign(1, false), SimSite.None, out var header);
            Assert.That(header.SidecarVersion, Is.EqualTo(5));
            Assert.That((w.Phase, w.SeasonDay), Is.EqualTo((SeasonPhase.Season, 4)));
            Assert.That(w.HeldNow(202), Is.True);
            Assert.That(w.Weather, Is.Not.Null);
            Assert.That(w.WeatherNext, Is.Not.Null, "the eastern rows wait for October 1");
            Assert.That(w.WeatherKnown);
            Assert.That(w.WeatherEventsNow, Is.EqualTo(0), "no events carried from before v6");
            Assert.That(SimSidecar.VersionOf(w.SaveState()), Is.EqualTo(SimSidecar.Version), "it saves as the newest version");
            for (int i = 0; i < 1000; i++) w.Step(1);
            Assert.That(w.Phase, Is.EqualTo(SeasonPhase.Season), "and it plays on");
        }

        /// <summary>v6's world adds the forecast's issue, the named events and the alerts (task 4.05 PR C): v5's, past an evening sheet.</summary>
        /// <summary>
        /// The v6 fixture still opens (task 4.09, v7; task 4.07 PR A1, v8): everything as saved, and no lake records, so every
        /// body starts as open water when the table arrives. Its weather rows read as rows format 1, the dew point following
        /// the air (κ = 0), and hash as they did, so the state adds up to the hash it was saved with; it saves as the newest
        /// version, the rows grown by the empty DewDiurnal.
        /// </summary>
        [Test]
        public void TheVersionSixSidecarStillOpens()
        {
            byte[] fixture = File.ReadAllBytes(FixtureFile(6));
            var w = SimSidecar.Read(fixture, P, SeasonRunner.GoldenDesign(1, false), SimSite.None, out var header);
            Assert.That(header.SidecarVersion, Is.EqualTo(6));
            foreach (int k in w.Weather.Rows.DewDiurnal) Assert.That(k, Is.Zero, "rows format 1 read with κ = 0");
            byte[] again = w.SaveState();
            Assert.That(SimSidecar.VersionOf(again), Is.EqualTo(SimSidecar.Version), "it saves as the newest version");
            var back = SimSidecar.Read(again, P, SeasonRunner.GoldenDesign(1, false), SimSite.None, out _);
            Assert.That(back.Hash(), Is.EqualTo(w.Hash()), "and reads back to the same state");
            Assert.That((w.Phase, w.SeasonDay), Is.EqualTo((SeasonPhase.Season, 4)));
            Assert.That(w.HeldNow(202), Is.True);
            Assert.That(w.Weather, Is.Not.Null);
            Assert.That(w.Forecast.Known && w.Forecast.Evening, Is.True, "the evening sheet is made again from its issue");
            Assert.That(w.LakeCount, Is.Zero, "a v6 save has no lakes");
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetWaterBodies, 0, LakeTests.FourBodies()));
            Assert.That(w.LakeCount, Is.EqualTo(4));
            for (int b = 0; b < 4; b++) Assert.That(w.FrozenOf(b), Is.False);
        }

        static byte[] FixtureLakes()
        {
            var w = new SimWorld(P, SeasonRunner.GoldenDesign(1, false), SimSite.None, 2026, weather: SimWeatherTests.Golden());
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetSnowpack, 0, Snowpack(1)));
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetWaterBodies, 0, LakeTests.FourBodies()));
            // Into December, so the streams and the shallow pond carry ice and snow. The mountain opens, and the design stays
            // revision 1 (the golden script's later revision would make the reader refold).
            var cal = new LabelCalendar(P);
            var open = new System.Collections.Generic.List<SeasonRunner.Scripted> { new SeasonRunner.Scripted(0, SimCommand.Of(SimCommandKind.SetMountainOpen, 1)) };
            SeasonRunner.Run(w, open, (cal.December1FaceDay + 6) * Day + 9 * SimWorld.HourMs, null);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SpawnSkiers, 0, new SkierSpawn(1, 40)));
            while (w.FaceMs < (cal.December1FaceDay + 6) * Day + 22 * SimWorld.HourMs) w.Step(1);
            return w.SaveState();
        }

        /// <summary>
        /// v7 (task 4.09) still opens, its bytes untouched (task 4.07 PR A1, v8): the lakes come back as saved, before the table
        /// does, and the same table changes nothing; its weather rows read as rows format 1 (κ = 0) and hash as they did, so
        /// it saves as the newest version and reads back to the same state.
        /// </summary>
        [Test]
        public void TheVersionSevenSidecarStillOpens()
        {
            byte[] fixture = File.ReadAllBytes(FixtureFile(7));
            var w = SimSidecar.Read(fixture, P, SeasonRunner.GoldenDesign(1, false), SimSite.None, out var header);
            Assert.That(header.SidecarVersion, Is.EqualTo(7));
            foreach (int k in w.Weather.Rows.DewDiurnal) Assert.That(k, Is.Zero, "rows format 1 read with κ = 0");
            Assert.That(w.LakeCount, Is.EqualTo(4));
            Assert.That(w.FrozenOf(0), Is.True, "the streams have frozen by mid-December");
            ulong before = w.Hash();
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetWaterBodies, 0, LakeTests.FourBodies()));
            Assert.That(w.Hash(), Is.EqualTo(before), "the same table changes nothing");
            Assert.That(w.LakeTableChanged, Is.False);
            byte[] again = w.SaveState();
            Assert.That(SimSidecar.VersionOf(again), Is.EqualTo(SimSidecar.Version), "it saves as the newest version");
            var back = SimSidecar.Read(again, P, SeasonRunner.GoldenDesign(1, false), SimSite.None, out _);
            Assert.That(back.Hash(), Is.EqualTo(w.Hash()), "and reads back to the same state");
        }

        /// <summary>
        /// v8 (task 4.07 PR A1) still opens, its bytes untouched (PR A2, v9): its snow block reads as static depths and hashes
        /// as it did, the lakes as before; it saves as the newest version and reads back to the same state. When the snow's
        /// inputs arrive the depths become the seed (packed powder), the water they hold in the day's ledger.
        /// </summary>
        [Test]
        public void TheVersionEightSidecarStillOpens()
        {
            byte[] fixture = File.ReadAllBytes(FixtureFile(8));
            var w = SimSidecar.Read(fixture, P, SeasonRunner.GoldenDesign(1, false), SimSite.None, out var header);
            Assert.That(header.SidecarVersion, Is.EqualTo(8));
            Assert.That(w.Snow.Set && !w.Snow.Live, Is.True, "static depths");
            Assert.That(w.LakeCount, Is.EqualTo(4));
            Assert.That(w.FrozenOf(0), Is.True, "the streams have frozen by mid-December");
            ulong before = w.Hash();
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetWaterBodies, 0, LakeTests.FourBodies()));
            Assert.That(w.Hash(), Is.EqualTo(before), "the same table changes nothing");
            Assert.That(w.LakeTableChanged, Is.False);
            byte[] again = w.SaveState();
            Assert.That(SimSidecar.VersionOf(again), Is.EqualTo(SimSidecar.Version), "it saves as the newest version");
            var back = SimSidecar.Read(again, P, SeasonRunner.GoldenDesign(1, false), SimSite.None, out _);
            Assert.That(back.Hash(), Is.EqualTo(w.Hash()), "and reads back to the same state");
            int depth = w.Snow[149, 89];
            var mountain = SnowFieldTests.Build(P, w.Snow.Width, w.Snow.Height);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetWeatherTerrain, 0, mountain.Weather));
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetSnowTerrain, 0, mountain.Snow));
            Assert.That(w.Snow.Live, Is.True);
            Assert.That(w.Snow[149, 89], Is.EqualTo(depth), "the seed keeps the depth");
            Assert.That(w.Snow.TypeAt(149, 89), Is.EqualTo(depth > 0 ? SnowType.PP : SnowType.None));
            Assert.That(w.SnowToday.Balance, Is.Zero);
        }

        /// <summary>
        /// v9 (task 4.07 PR A2) still opens, its bytes untouched (task 4.14 PR B, v10): the live snow and its hour in flight
        /// as saved, no sources (they start full when they arrive); it saves as the newest version and reads back the same (task 4.24 PR B, v11:
        /// no top lines, nobody riding down).
        /// </summary>
        [Test]
        public void TheVersionNineSidecarStillOpens()
        {
            byte[] fixture = File.ReadAllBytes(FixtureFile(9));
            var w = SimSidecar.Read(fixture, P, SeasonRunner.GoldenDesign(1, false), SnowFieldTests.Site, out var header, SimWeatherTests.Golden());
            Assert.That(header.SidecarVersion, Is.EqualTo(9));
            Assert.That(w.Snow.Live && w.SnowInFlight, Is.True, "live, an hour in flight");
            Assert.That(w.SourceCount, Is.Zero, "a v9 save has no sources");
            byte[] again = w.SaveState();
            Assert.That(SimSidecar.VersionOf(again), Is.EqualTo(SimSidecar.Version), "it saves as the newest version");
            var back = SimSidecar.Read(again, P, SeasonRunner.GoldenDesign(1, false), SnowFieldTests.Site, out _, SimWeatherTests.Golden());
            Assert.That(back.Hash(), Is.EqualTo(w.Hash()), "and reads back to the same state");
        }

        /// <summary>v11's world (task 4.24 PR B): the ride-down resort at 11:00 on its first day, the gondola's top line
        /// standing and cabins on the way down.</summary>
        internal static byte[] FixtureRideDown()
        {
            var w = new SimWorld(P, SeasonRunner.RideDownDesign(true), SimSite.None, 2026, 4242UL);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetMountainOpen, 1));
            while (w.FaceMs < Day + 11 * SimWorld.HourMs) w.Step(1);
            return w.SaveState();
        }

        /// <summary>
        /// v11 (task 4.24 PR B) still opens, its bytes untouched (task 4.07 B1 part 2c, v12): the top line and the riders on
        /// the way down as saved, no trail snow (it seeds when a layout arrives); it saves as the newest version and reads
        /// back the same.
        /// </summary>
        [Test]
        public void TheVersionElevenSidecarStillOpens()
        {
            byte[] fixture = File.ReadAllBytes(FixtureFile(11));
            var w = SimSidecar.Read(fixture, P, SeasonRunner.RideDownDesign(true), SimSite.None, out var header);
            Assert.That(header.SidecarVersion, Is.EqualTo(11));
            var down = w.DownLedgerOf(303);
            Assert.That(down.topLine + down.ridingDown, Is.GreaterThan(0), "someone waits at the top or rides down");
            byte[] again = w.SaveState();
            Assert.That(SimSidecar.VersionOf(again), Is.EqualTo(SimSidecar.Version), "it saves as the newest version");
            var back = SimSidecar.Read(again, P, SeasonRunner.RideDownDesign(true), SimSite.None, out _);
            Assert.That(back.Hash(), Is.EqualTo(w.Hash()), "and reads back to the same state");
        }

        /// <summary>
        /// v12 (task 4.07 B1 part 2c) still opens, its bytes untouched (task 4.25, v13): its groomed trail snow and board as
        /// saved and no fleet (the design's arrives with the first SetGrooming); it saves as the newest version and reads
        /// back the same, and its layout still finds every saved block.
        /// </summary>
        [Test]
        public void TheVersionTwelveSidecarStillOpens()
        {
            byte[] fixture = File.ReadAllBytes(FixtureFile(12));
            var w = TrailSnowWorldTests.Reopen(fixture);
            Assert.That(SimSidecar.ReadHeader(fixture).SidecarVersion, Is.EqualTo(12));
            Assert.That(w.TrailSnowWaiting && w.LateSeason, Is.True, "trail snow waiting for its layout, the late season on");
            Assert.That(w.GroomerCount, Is.Zero, "no fleet before v13");
            byte[] again = w.SaveState();
            Assert.That(SimSidecar.VersionOf(again), Is.EqualTo(SimSidecar.Version), "it saves as the newest version");
            var back = TrailSnowWorldTests.Reopen(again);
            Assert.That(back.Hash(), Is.EqualTo(w.Hash()), "and reads back to the same state");
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, TrailSnowWorldTests.GroomedLayout(w)));
            Assert.That(w.TrailSnowWaiting, Is.False);
            Assert.That(w.TrailBlocksReseeded, Is.Zero, "every saved block adds up");
        }

        /// <summary>
        /// v13 (task 4.25 PR A) still opens, its bytes untouched (task 4.25 PR B, v14): its two groomers part way through the
        /// night as saved, every share read from the trail's head and no drives; it saves as the newest version and reads
        /// back the same, and with its layout it keeps its fleet and goes on grooming.
        /// </summary>
        [Test]
        public void TheVersionThirteenSidecarStillOpens()
        {
            byte[] fixture = File.ReadAllBytes(FixtureFile(13));
            var w = TrailSnowWorldTests.Reopen(fixture);
            Assert.That(SimSidecar.ReadHeader(fixture).SidecarVersion, Is.EqualTo(13));
            Assert.That(w.TrailSnowWaiting, Is.True, "trail snow waiting for its layout");
            Assert.That(w.GroomerCount, Is.EqualTo(2), "the fleet as saved");
            byte[] again = w.SaveState();
            Assert.That(SimSidecar.VersionOf(again), Is.EqualTo(SimSidecar.Version), "it saves as the newest version");
            var back = TrailSnowWorldTests.Reopen(again);
            Assert.That(back.Hash(), Is.EqualTo(w.Hash()), "and reads back to the same state");
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, TrailSnowWorldTests.GroomedLayout(w)));
            Assert.That(w.TrailSnowWaiting, Is.False);
            Assert.That(w.TrailBlocksReseeded, Is.Zero, "every saved block adds up");
            Assert.That(w.GroomerCount, Is.EqualTo(2));
        }

        /// <summary>
        /// v14 (task 4.25 PR B) still opens, its bytes untouched (task 4.29, v15): its two groomers as saved; it saves as
        /// the newest version and reads back the same; with its layout its run starts as a new natural trail (SN-35).
        /// </summary>
        [Test]
        public void TheVersionFourteenSidecarStillOpens()
        {
            byte[] fixture = File.ReadAllBytes(FixtureFile(14));
            var w = TrailSnowWorldTests.Reopen(fixture);
            Assert.That(SimSidecar.ReadHeader(fixture).SidecarVersion, Is.EqualTo(14));
            Assert.That(w.TrailSnowWaiting, Is.True, "trail snow waiting for its layout");
            Assert.That(w.GroomerCount, Is.EqualTo(2), "the fleet as saved");
            byte[] again = w.SaveState();
            Assert.That(SimSidecar.VersionOf(again), Is.EqualTo(SimSidecar.Version), "it saves as the newest version");
            var back = TrailSnowWorldTests.Reopen(again);
            Assert.That(back.Hash(), Is.EqualTo(w.Hash()), "and reads back to the same state");
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, TrailSnowWorldTests.GroomedLayout(w)));
            Assert.That(w.TrailSnowWaiting, Is.False);
            Assert.That(w.TrailBlocksReseeded, Is.Zero, "every saved block adds up");
            Assert.That(w.GroomerCount, Is.EqualTo(2));
            Assert.That(w.GrassPermilleOf(0), Is.EqualTo(Pacing.Default.GrassNewNaturalPermille), "no grass block: a new trail's");
        }

        /// <summary>
        /// The v15 layout is frozen (0.3 §5): the fixture (task 4.29: v14's groomed run, mown every autumn, its grass and
        /// packed days after three groomed nights) read and written again before its layout arrives gives back its own
        /// bytes, all but the header's Pacing hash and the closing state hash (SI-22); with its layout it keeps its grass.
        /// </summary>
        [Test]
        public void TheVersionFifteenSidecarIsFrozen()
        {
            byte[] fixture = File.ReadAllBytes(FixtureFile(15));
            var w = TrailSnowWorldTests.Reopen(fixture);
            Assert.That(SimSidecar.ReadHeader(fixture).SidecarVersion, Is.EqualTo(15));
            Assert.That(w.TrailSnowWaiting, Is.True, "trail snow waiting for its layout");
            byte[] again = w.SaveState();
            Assert.That(SimSidecar.VersionOf(again), Is.EqualTo(SimSidecar.Version), "it saves as the newest version");
            var back = TrailSnowWorldTests.Reopen(again);
            Assert.That(back.Hash(), Is.EqualTo(w.Hash()), "upgraded v15 round-trips to the exact same state");
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, TrailSnowWorldTests.GroomedLayout(w)));
            Assert.That(w.TrailBlocksReseeded, Is.Zero, "every saved block adds up");
            Assert.That(w.GroomerCount, Is.EqualTo(2));
            Assert.That(w.GrassMowsOf(0), Is.True, "mown every autumn, as saved");
            Assert.That(w.GrassPackedDaysOf(0), Is.GreaterThan(0), "the groomed nights packed it");
        }

        /// <summary>
        /// v16 still opens, its bytes untouched: with its layout the whale is still machine made, and it upgrades cleanly to the newest version.
        /// </summary>
        [Test]
        public void TheVersionSixteenSidecarIsFrozen()
        {
            byte[] fixture = File.ReadAllBytes(FixtureFile(16));
            var w = TrailSnowWorldTests.Reopen(fixture);
            Assert.That(SimSidecar.ReadHeader(fixture).SidecarVersion, Is.EqualTo(16));
            Assert.That(w.TrailSnowWaiting, Is.True, "trail snow waiting for its layout");
            int mm = 0;
            for (int c = 0; c < w.Snow.Field.Type.Length; c++) if (w.Snow.Field.Type[c] == (byte)SnowType.MM) mm++;
            Assert.That(mm, Is.GreaterThan(0), "the whale's 8 m cells are machine made");
            byte[] again = w.SaveState();
            Assert.That(SimSidecar.VersionOf(again), Is.EqualTo(SimSidecar.Version), "it saves as the newest version");
            var back = TrailSnowWorldTests.Reopen(again);
            Assert.That(back.Hash(), Is.EqualTo(w.Hash()), "upgraded v16 round-trips to the exact same state");
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, TrailSnowWorldTests.GroomedLayout(w)));
            Assert.That(w.TrailSnowWaiting, Is.False);
            Assert.That(w.TrailBlocksReseeded, Is.Zero, "every saved block adds up");
            int fineMm = 0;
            for (int f = 0; f < w.FineSnow.Cells; f++) if (w.FineSnow.Type[f] == (byte)SnowType.MM) fineMm++;
            Assert.That(fineMm, Is.GreaterThan(0), "and its fine cells too");
        }

        /// <summary>
        /// v17 still opens, its bytes untouched: the guns' figures and ledger come back, it upgrades cleanly to the newest version, and the night carries on balanced.
        /// </summary>
        [Test]
        public void TheVersionSeventeenSidecarIsFrozen()
        {
            byte[] fixture = File.ReadAllBytes(FixtureFile(17));
            Assert.That(SimSidecar.ReadHeader(fixture).SidecarVersion, Is.EqualTo(17));
            var w = Snowmaking.GunSnowTests.Reopen(fixture);
            Assert.That(w.GunWater.Waiting, Is.GreaterThan(0), "the guns' water in flight, as saved");
            Assert.That(w.GunWater.Balance, Is.Zero);
            byte[] again = w.SaveState();
            Assert.That(SimSidecar.VersionOf(again), Is.EqualTo(SimSidecar.Version), "it saves as the newest version");
            var back = Snowmaking.GunSnowTests.Reopen(again);
            Assert.That(back.Hash(), Is.EqualTo(w.Hash()), "upgraded v17 round-trips to the exact same state");
            Snowmaking.GunSnowTests.Send(w, Snowmaking.GunSnowTests.Line(GunModel.Stick20, GunModel.Stick30));
            long until = w.FaceMs + 2 * SimWorld.HourMs;
            while (w.FaceMs < until) w.Step(P.IdleTickFactor);
            Assert.That(w.GunWater.Balance, Is.Zero, "SM-06 across the reload");
            Assert.That(w.GunFigures.SeasonFt3.All(x => x > 0), Is.True);
        }

        [Test, Explicit("Writes the frozen v17 sidecar fixture (task 4.16; once)")]
        public void WriteTheVersionSeventeenSidecarFixture()
        {
            string folder = Path.Combine(TestData.Folder("formats"), "v17-sim");
            Assert.That(Directory.Exists(folder), Is.False, "the v17 fixture is frozen");
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "golden.sim"), Snowmaking.GunSnowTests.SaveWorld().SaveState());
        }

        /// <summary>The v18 fixture's world (task 4.37): a groomed run with one groomer and a whale, five hours into a Medium
        /// push chosen at 6 PM.</summary>
        static SimWorld PushSaveWorld()
        {
            var w = PushPictureDump.NetRun(600, groomers: 1);
            PushPictureDump.ToHour(w, 12);
            TrailSnowWorldTests.Whale(w, 300_000, 330_000, 4);
            PushPictureDump.ToHour(w, 18);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetGrooming, 1, new SimGroomOrder(w.FineSnow.Layout.TrailId[0], GroomOrder.Push, PushLevel.Medium)));
            for (int h = 0; h < 5; h++) PushPictureDump.StepHour(w);
            return w;
        }

        /// <summary>
        /// v18 (task 4.37) still opens, its bytes untouched: the Medium push five hours in comes back with its figures
        /// and pile marks, saves as the newest version, and carries on to its end once the layout arrives.
        /// </summary>
        [Test]
        public void TheVersionEighteenSidecarStillOpens()
        {
            byte[] fixture = File.ReadAllBytes(FixtureFile(18));
            Assert.That(SimSidecar.ReadHeader(fixture).SidecarVersion, Is.EqualTo(18));
            var w = TrailSnowWorldTests.Reopen(fixture);
            Assert.That(w.TrailSnowWaiting, Is.True, "trail snow waiting for its layout");
            byte[] again = w.SaveState();
            Assert.That(SimSidecar.VersionOf(again), Is.EqualTo(SimSidecar.Version), "it saves as the newest version");
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetTrailSnow, 0, TrailSnowWorldTests.GroomedLayout(w)));
            w.JoinSnow();
            Assert.That(w.TrailBlocksReseeded, Is.Zero, "every saved block adds up");
            Assert.That(w.TrailPushed(0), Is.True, "in Push as saved");
            var fine = w.FineSnow;
            int figures = 0, piles = 0;
            for (int f = 0; f < fine.Cells; f++)
            {
                if ((fine.Machine[f * 3] | fine.Machine[f * 3 + 1] | fine.Machine[f * 3 + 2]) != 0) figures++;
                if ((fine.Flags[f] & FineSnow.PushPile) != 0) piles++;
            }
            Assert.That(figures, Is.GreaterThan(0), "the job's figures came back with the trail snow");
            Assert.That(piles, Is.GreaterThan(0), "and its piles' marks");
            var snap = new SimSnapshot(w.Pacing);
            w.Write(snap);
            Assert.That(snap.Grooming.PushMinutes(0), Is.GreaterThan(0), "the hours left are told at once");
            int hours = 0;
            while (w.TrailPushed(0) && hours < 100) { PushPictureDump.StepHour(w); hours++; }
            Assert.That(w.TrailPushed(0), Is.False, "the push carries on to its end");
            Assert.That(hours, Is.GreaterThan(1));
        }

        /// <summary>
        /// v19 (Option 1a Milestone 1) still opens under Pacing v22 (SkierCap 3000 -> 12000), saves as v20, and round-trips.
        /// </summary>
        [Test]
        public void TheVersionNineteenSidecarStillOpens()
        {
            byte[] fixture = File.ReadAllBytes(FixtureFile(19));
            Assert.That(SimSidecar.ReadHeader(fixture).SidecarVersion, Is.EqualTo(19));
            var w = TrailSnowWorldTests.Reopen(fixture);
            Assert.That(w.TrailSnowWaiting, Is.True, "trail snow waiting for its layout");
            byte[] again = w.SaveState();
            Assert.That(SimSidecar.VersionOf(again), Is.EqualTo(SimSidecar.Version), "it saves as the newest version");
            var back = TrailSnowWorldTests.Reopen(again);
            Assert.That(back.Hash(), Is.EqualTo(w.Hash()), "and reads back to the same state");
        }

        /// <summary>
        /// The v20 layout is frozen (0.3 §5, Option 1a Milestone 2): unedited bytes open cleanly and upgrade to v21.
        /// </summary>
        [Test]
        public void TheVersionTwentySidecarStillOpens()
        {
            byte[] fixture = File.ReadAllBytes(FixtureFile(20));
            Assert.That(SimSidecar.ReadHeader(fixture).SidecarVersion, Is.EqualTo(20));
            var w = TrailSnowWorldTests.Reopen(fixture);
            Assert.That(w.TrailSnowWaiting, Is.True, "trail snow waiting for its layout");
            byte[] again = w.SaveState();
            Assert.That(SimSidecar.VersionOf(again), Is.EqualTo(SimSidecar.Version), "it saves as the newest version");
            var back = TrailSnowWorldTests.Reopen(again);
            Assert.That(back.Hash(), Is.EqualTo(w.Hash()), "and reads back to the same state");
        }

        /// <summary>
        /// The v21 layout is frozen (0.3 §5, GU-07 v3 / GU-08 v3, Pacing v24): guest trail target/avoid memory and live-wait cache.
        /// </summary>
        [Test]
        public void TheVersionTwentyOneSidecarIsFrozen()
        {
            byte[] fixture = File.ReadAllBytes(FixtureFile(21));
            Assert.That(SimSidecar.ReadHeader(fixture).SidecarVersion, Is.EqualTo(21));
            var w = TrailSnowWorldTests.Reopen(fixture);
            Assert.That(w.TrailSnowWaiting, Is.True, "trail snow waiting for its layout");
            byte[] again = w.SaveState();
            Assert.That(again.Length, Is.EqualTo(fixture.Length), "the sidecar v21 is frozen: a change bumps SimSidecar.Version (0.3 §5)");
            for (int i = 0; i < 8; i++) Assert.That(again[i], Is.EqualTo(fixture[i]), "magic");
            for (int i = 20; i < fixture.Length - 8; i++)
                if (again[i] != fixture[i]) Assert.Fail($"the sidecar v21 is frozen: byte {i} changed on a round trip (0.3 §5)");
        }

        [Test]
        public void SI12_SidecarV18MigratesToV19V20AndV21()
        {
            // Frozen v18, v19, and v20 fixtures all open cleanly under current v21 + Pacing v24 and upgrade to v21.
            foreach (int oldVer in new[] { 18, 19, 20 })
            {
                byte[] oldBytes = File.ReadAllBytes(FixtureFile(oldVer));
                Assert.That(SimSidecar.ReadHeader(oldBytes).SidecarVersion, Is.EqualTo(oldVer));
                var w = TrailSnowWorldTests.Reopen(oldBytes);
                byte[] upgraded = w.SaveState();
                Assert.That(SimSidecar.VersionOf(upgraded), Is.EqualTo(SimSidecar.Version));
                var roundTrip = TrailSnowWorldTests.Reopen(upgraded);
                Assert.That(roundTrip.Hash(), Is.EqualTo(w.Hash()));
            }
        }

        [Test]
        public void SI12_SidecarV21PreservesTrailTargetAndAvoidMemory()
        {
            // Mid-interval save on a live resort day with skiers actively pursuing targets and live-wait cache populated.
            var w = new SimWorld(P, GuestFixture.Resort(1), SimSite.None, 2026, 4242UL);
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetMountainOpen, 1));
            long midDay = Day + (DayHours.Default.OpenSecond + 3600 + 17) * 1000L; // deliberately off 30s refresh boundary
            while (w.FaceMs < midDay) w.Step(1);
            Assert.That(w.SkierCount, Is.GreaterThan(0), "skiers are active mid-day");
            byte[] saved = w.SaveState();
            Assert.That(SimSidecar.VersionOf(saved), Is.EqualTo(SimSidecar.Version));
            var restored = SimSidecar.Read(saved, P, w.Design, SimSite.None, out _);
            Assert.That(restored.Hash(), Is.EqualTo(w.Hash()), "mid-interval state hash matches exactly");
            for (int i = 0; i < 4000; i++) { w.Step(1); restored.Step(1); }
            Assert.That(restored.Hash(), Is.EqualTo(w.Hash()), "restored world keeps identical future past live-route refreshes");
        }

        [Test, Explicit("Writes the frozen v21 sidecar fixture (GU-07 v3 / Pacing v24; once)")]
        public void WriteTheVersionTwentyOneSidecarFixture()
        {
            string folder = Path.Combine(TestData.Folder("formats"), "v21-sim");
            Assert.That(Directory.Exists(folder), Is.False, "the v21 fixture is frozen");
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "golden.sim"), PushSaveWorld().SaveState());
        }

        [Test, Explicit("Writes the frozen v19 sidecar fixture (Option 1a Milestone 1; once)")]
        public void WriteTheVersionNineteenSidecarFixture()
        {
            string folder = Path.Combine(TestData.Folder("formats"), "v19-sim");
            Assert.That(Directory.Exists(folder), Is.False, "the v19 fixture is frozen");
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "golden.sim"), PushSaveWorld().SaveState());
        }

        [Test, Explicit("Writes the frozen v20 sidecar fixture (Option 1a Milestone 2; once)")]
        public void WriteTheVersionTwentySidecarFixture()
        {
            string folder = Path.Combine(TestData.Folder("formats"), "v20-sim");
            Assert.That(Directory.Exists(folder), Is.False, "the v20 fixture is frozen");
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "golden.sim"), PushSaveWorld().SaveState());
        }

        [Test, Explicit("Writes the frozen v18 sidecar fixture (task 4.37; once)")]
        public void WriteTheVersionEighteenSidecarFixture()
        {
            string folder = Path.Combine(TestData.Folder("formats"), "v18-sim");
            Assert.That(Directory.Exists(folder), Is.False, "the v18 fixture is frozen");
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "golden.sim"), PushSaveWorld().SaveState());
        }

        [Test]
        public void AMachineMadeTypeInAnOlderSidecarIsRefused()
        {
            byte[] bytes = File.ReadAllBytes(FixtureFile(16));
            Assert.That(SimSidecar.ReadHeader(bytes).SidecarVersion, Is.EqualTo(16));
            // The same bytes claiming v15 (the same layout): type 11 didn't exist then, so the reader says so rather than load it.
            bytes[4] = 15; bytes[5] = 0;
            Assert.That(() => TrailSnowWorldTests.Reopen(bytes), Throws.Exception.With.Message.Contains("type"));
        }

        static byte[] FixtureWater()
        {
            // Task 4.14 PR B: a pond, a reservoir on its stream and a lake as sources, into December with test draws on two.
            var w = WaterSourceTests.World(null, SimWeatherTests.Golden());
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetTestDraw, 0, new TestDraw(0x50, 1500)));
            w.ApplyNow(SimCommand.Of(SimCommandKind.SetTestDraw, 0, new TestDraw(0x20, 2500)));
            var cal = new LabelCalendar(P);
            SeasonRunner.Run(w, null, (cal.December1FaceDay + 9) * Day + 13 * SimWorld.HourMs, null);
            return w.SaveState();
        }

        /// <summary>
        /// v10 (task 4.14 PR B) still opens, its bytes untouched (task 4.24 PR B, v11): its three sources and their ledgers
        /// as saved, no top lines and nobody riding down; it saves as the newest version and reads back the same.
        /// </summary>
        [Test]
        public void TheVersionTenSidecarStillOpens()
        {
            byte[] fixture = File.ReadAllBytes(FixtureFile(10));
            var design = WaterSourceTests.World().Design;
            var w = SimSidecar.Read(fixture, P, design, SimSite.None, out var header, SimWeatherTests.Golden());
            Assert.That(header.SidecarVersion, Is.EqualTo(10));
            Assert.That(w.SourceCount, Is.EqualTo(3));
            byte[] again = w.SaveState();
            Assert.That(SimSidecar.VersionOf(again), Is.EqualTo(SimSidecar.Version), "it saves as the newest version");
            var back = SimSidecar.Read(again, P, design, SimSite.None, out _, SimWeatherTests.Golden());
            Assert.That(back.Hash(), Is.EqualTo(w.Hash()), "and reads back to the same state");
        }

        [Test, Explicit("Writes the frozen v10 sidecar fixture (once; v9's stays as PR A2 recorded it)")]
        public void WriteTheVersionTenSidecarFixture()
        {
            string folder = Path.Combine(TestData.Folder("formats"), "v10-sim");
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "golden.sim"), FixtureWater());
        }

        [Test, Explicit("Writes the frozen v12 sidecar fixture (task 4.07 B1 part 2c; once)")]
        public void WriteTheVersionTwelveSidecarFixture()
        {
            string folder = Path.Combine(TestData.Folder("formats"), "v12-sim");
            Assert.That(Directory.Exists(folder), Is.False, "the v12 fixture is frozen");
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "golden.sim"), TrailSnowWorldTests.TrailSaveWorld().SaveState());
        }

        [Test, Explicit("Writes the frozen v13 sidecar fixture (task 4.25; once)")]
        public void WriteTheVersionThirteenSidecarFixture()
        {
            string folder = Path.Combine(TestData.Folder("formats"), "v13-sim");
            Assert.That(Directory.Exists(folder), Is.False, "the v13 fixture is frozen");
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "golden.sim"), TrailSnowWorldTests.GroomSaveWorld().SaveState());
        }

        [Test, Explicit("Writes the frozen v14 sidecar fixture (task 4.25 PR B; once)")]
        public void WriteTheVersionFourteenSidecarFixture()
        {
            string folder = Path.Combine(TestData.Folder("formats"), "v14-sim");
            Assert.That(Directory.Exists(folder), Is.False, "the v14 fixture is frozen");
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "golden.sim"), TrailSnowWorldTests.GroomSaveWorld().SaveState());
        }

        [Test, Explicit("Writes the frozen v16 sidecar fixture (task 4.08; once)")]
        public void WriteTheVersionSixteenSidecarFixture()
        {
            string folder = Path.Combine(TestData.Folder("formats"), "v16-sim");
            Assert.That(Directory.Exists(folder), Is.False, "the v16 fixture is frozen");
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "golden.sim"), SnowLookSimTests.PaintSaveWorld().SaveState());
        }

        [Test, Explicit("Writes the frozen v15 sidecar fixture (task 4.29; once)")]
        public void WriteTheVersionFifteenSidecarFixture()
        {
            string folder = Path.Combine(TestData.Folder("formats"), "v15-sim");
            Assert.That(Directory.Exists(folder), Is.False, "the v15 fixture is frozen");
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "golden.sim"), GrassTests.GrassSaveWorld().SaveState());
        }

        [Test, Explicit("Regenerates the frozen v11 sidecar fixture (task 4.24 PR B; v9's stays as PR A2 recorded it)")]
        public void WriteTheVersionElevenSidecarFixture()
        {
            string folder = Path.Combine(TestData.Folder("formats"), "v11-sim");
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "golden.sim"), FixtureRideDown());
        }

    }
}
