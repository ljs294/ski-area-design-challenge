using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using MountainPlanner.App;
using MountainPlanner.App.Diagnostics;
using MountainPlanner.Persistence;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace MountainPlanner.Tests
{
    /// <summary>
    /// Task P2-10: errors from the main thread and from workers reach the session's log, headed by the version and the
    /// machine; the session's first error is announced once; the old company's prefs are copied to Alpine Labs once.
    /// </summary>
    public sealed class ErrorReporterTests
    {
        string _folder;

        [SetUp]
        public void Install()
        {
            _folder = Path.Combine(Path.GetTempPath(), "mp-reporter-" + Guid.NewGuid().ToString("N"));
            ErrorReporter.Install(_folder);
        }

        [TearDown]
        public void Uninstall()
        {
            ErrorReporter.Uninstall();
            LogAssert.ignoreFailingMessages = false;
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        [Test]
        public void ACleanSessionWritesNothing()
        {
            Debug.Log("an ordinary line");
            Debug.LogWarning("a warning");
            Assert.IsNull(ErrorReporter.LogPath);
            Assert.IsFalse(Directory.Exists(_folder));
        }

        [Test]
        public void ExceptionsAndErrorsFromAnyThreadReachTheLog()
        {
            LogAssert.ignoreFailingMessages = true;   // set in the test: the runner resets it after SetUp
            Debug.LogException(new InvalidOperationException("main-thread boom"));
            Task.Run(() => Debug.LogError("worker-thread error")).Wait();
            Debug.LogAssertion("an assert");
            string path = ErrorReporter.LogPath;
            Assert.IsNotNull(path);
            Assert.AreEqual(3, ErrorReporter.Count);
            ErrorReporter.Uninstall();
            string text = File.ReadAllText(path);
            StringAssert.StartsWith(Application.productName + " " + BuildInfo.Current.DisplayVersion, text);
            StringAssert.Contains("GPU         " + SystemInfo.graphicsDeviceName, text);
            StringAssert.Contains("Display     ", text);
            StringAssert.Contains("Exception: InvalidOperationException: main-thread boom", text);
            StringAssert.Contains(nameof(ExceptionsAndErrorsFromAnyThreadReachTheLog), text, "with its stack trace");
            StringAssert.Contains("Error: worker-thread error", text);
            StringAssert.Contains("Assert: an assert", text);
        }

        [Test]
        public void TheUsersFolderStaysOutOfTheLog()
        {
            LogAssert.ignoreFailingMessages = true;
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            Debug.LogError($@"Could not find {profile}\Pictures\a.png or {profile.Replace('\\', '/')}/b.png");
            string path = ErrorReporter.LogPath;
            ErrorReporter.Uninstall();
            string text = File.ReadAllText(path);
            StringAssert.DoesNotContain(profile, text);
            StringAssert.Contains(@"%USERPROFILE%\Pictures\a.png", text);
            StringAssert.Contains("%USERPROFILE%/b.png", text);
        }

        [Test]
        public void TheFirstErrorIsAnnouncedOnce()
        {
            LogAssert.ignoreFailingMessages = true;
            var pump = ErrorReporter.CreatePump();
            int announced = 0;
            Action<string> heard = _ => announced++;
            ErrorReporter.FirstError += heard;
            try
            {
                Debug.LogError("first");
                Debug.LogError("second");
                pump.SendMessage("Update");
                pump.SendMessage("Update");
                Assert.AreEqual(1, announced);
            }
            finally
            {
                ErrorReporter.FirstError -= heard;
                UnityEngine.Object.DestroyImmediate(pump.gameObject);
            }
        }
    }

    public sealed class PrefsMigrationTests
    {
        const int Dword = 4, Binary = 3;
        string _root;

        [SetUp]
        public void Key() => _root = @"Software\MountainPlannerTests-" + Guid.NewGuid().ToString("N");

        [TearDown]
        public void Clean() => PrefsMigration.DeleteTree(_root);

        string Old => _root + @"\Ski Area Design Challenge\Ski Area Design Challenge";
        string New => _root + @"\Alpine Labs\Ski Area Design Challenge";

        [Test]
        public void EveryOldValueIsCopiedOnceAsItIs()
        {
            byte[] folder = Encoding.UTF8.GetBytes(@"D:\Areas" + "\0");
            PrefsMigration.WriteValue(Old, "MountainPlanner.Data.LibraryFolder_h123", Binary, folder);
            PrefsMigration.WriteValue(Old, "MountainPlanner.Theme_h456", Dword, BitConverter.GetBytes(2));
            PrefsMigration.WriteValue(Old, "Screenmanager Fullscreen mode_h789", Dword, BitConverter.GetBytes(3));
            PrefsMigration.WriteValue(New, "Screenmanager Fullscreen mode_h789", Dword, BitConverter.GetBytes(1));   // already chosen here

            Assert.AreEqual(2, PrefsMigration.Copy(Old, New));
            Assert.IsTrue(PrefsMigration.ReadValue(New, "MountainPlanner.Data.LibraryFolder_h123", out int type, out byte[] data));
            Assert.AreEqual(Binary, type);
            CollectionAssert.AreEqual(folder, data);
            Assert.IsTrue(PrefsMigration.ReadValue(New, "MountainPlanner.Theme_h456", out type, out data));
            Assert.AreEqual(Dword, type);
            Assert.AreEqual(2, BitConverter.ToInt32(data, 0));
            PrefsMigration.ReadValue(New, "Screenmanager Fullscreen mode_h789", out _, out data);
            Assert.AreEqual(1, BitConverter.ToInt32(data, 0), "a value the new key has stays");
            Assert.IsTrue(PrefsMigration.ReadValue(Old, "MountainPlanner.Theme_h456", out _, out _), "the old key stays for older builds");

            PrefsMigration.WriteValue(Old, "MountainPlanner.Units_h1", Dword, BitConverter.GetBytes(1));
            Assert.AreEqual(-1, PrefsMigration.Copy(Old, New), "the marker stops a second copy");
            Assert.IsFalse(PrefsMigration.ReadValue(New, "MountainPlanner.Units_h1", out _, out _));
        }

        [Test]
        public void NothingToCopyWithoutTheOldKey()
        {
            Assert.AreEqual(-1, PrefsMigration.Copy(Old, New));
            Assert.IsFalse(PrefsMigration.ReadValue(New, PrefsMigration.Marker, out _, out _));
        }
    }

    /// <summary>
    /// Task 4.26 BB23: a run nobody watches (a player in batch mode, or a GPU lane's job) quits with an error code when its
    /// setup fails; a bad -opensave held the render lane for 2 hours. The game played by hand, and the editor, keep the
    /// error on screen.
    /// </summary>
    public sealed class UnattendedRunTests
    {
        [Test]
        public void BatchModeAndGpuLaneJobsAreUnattendedThePlayedGameAndTheEditorAreNot()
        {
            Assert.IsTrue(UnattendedRun.IsUnattended(editor: false, batchMode: true, lane: null), "a player in batch mode");
            Assert.IsTrue(UnattendedRun.IsUnattended(editor: false, batchMode: false, lane: "render"), "a render lane's job");
            Assert.IsTrue(UnattendedRun.IsUnattended(editor: false, batchMode: false, lane: "measure"), "a measure lane's job");
            Assert.IsFalse(UnattendedRun.IsUnattended(editor: false, batchMode: false, lane: null), "the game played by hand");
            Assert.IsFalse(UnattendedRun.IsUnattended(editor: false, batchMode: false, lane: " "), "a blank lane is no lane");
            Assert.IsFalse(UnattendedRun.IsUnattended(editor: true, batchMode: true, lane: "render"), "the editor never quits");
            Assert.AreEqual("MP_GPU_LANE", UnattendedRun.LaneVariable, "the variable tools/gpu/gpu.ps1 sets");
            Assert.AreNotEqual(0, UnattendedRun.SetupFailedExitCode);
            Assert.AreNotEqual(0, UnattendedRun.StoppedExitCode, "a run whose simulation died (BB25)");
        }

        [Test]
        public void InTheEditorAFailedSetupIsLoggedButNeverQuits()
        {
            LogAssert.Expect(LogType.Exception, "InvalidOperationException: no such save");
            Assert.IsFalse(UnattendedRun.FailSetup("a test", new InvalidOperationException("no such save")));
        }

        [Test]
        public void InTheEditorAStoppedRunIsLoggedButNeverQuits()
        {
            // BB25: a run whose simulation died after its setup
            LogAssert.Expect(LogType.Exception, "DivideByZeroException: Attempted to divide by zero.");
            Assert.IsFalse(UnattendedRun.FailRun("a test", new DivideByZeroException()));
            Assert.IsFalse(UnattendedRun.FailRun("a test, already logged"));
            Assert.IsFalse(UnattendedRun.Quitting, "a run that isn't unattended never marks itself as quitting");
        }

        [Test]
        public void OnlyAQuitTheGameItselfMakesSkipsTheSaveQuestion()
        {
            // Bug Bash 2 (0.0's check): where the game runs (a GPU lane's variable) is not among the reasons, so a player
            // with changes is always asked.
            Assert.IsFalse(MountainPlanner.App.Flow.AppFlow.LeavesWithoutAsking(confirmed: false, batchMode: false, unattendedStop: false), "a quit somebody asks for");
            Assert.IsTrue(MountainPlanner.App.Flow.AppFlow.LeavesWithoutAsking(confirmed: true, batchMode: false, unattendedStop: false), "answered, or a script's own end");
            Assert.IsTrue(MountainPlanner.App.Flow.AppFlow.LeavesWithoutAsking(confirmed: false, batchMode: true, unattendedStop: false), "-batchmode has no window to ask in");
            Assert.IsTrue(MountainPlanner.App.Flow.AppFlow.LeavesWithoutAsking(confirmed: false, batchMode: false, unattendedStop: true), "an unattended run that failed");
            var p = typeof(MountainPlanner.App.Flow.AppFlow).GetMethod("LeavesWithoutAsking", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).GetParameters();
            Assert.AreEqual(3, p.Length, "three reasons and no more");
        }

        /// <summary>
        /// Bug Bash 2 BB114: a run on a scratch data folder keeps its error logs there, so it can't fill the player's
        /// own Logs folder or push the player's logs out of it; -errorlogs still names any folder.
        /// </summary>
        [Test]
        public void BB114_ARunOnItsOwnDataFolderKeepsItsLogsThere()
        {
            string own = Path.Combine(Path.GetTempPath(), "players-data");
            string scratch = Path.Combine(Path.GetTempPath(), "scratch-data");
            Assert.AreEqual(ErrorLog.FolderIn(own), ErrorReporter.FolderFor(new[] { "game.exe" }, own), "a player's session: the data root");
            Assert.AreEqual(ErrorLog.FolderIn(Path.GetFullPath(scratch)), ErrorReporter.FolderFor(new[] { "game.exe", "-data", scratch, "-continue" }, own));
            Assert.AreEqual("elsewhere", ErrorReporter.FolderFor(new[] { "game.exe", "-data", scratch, "-errorlogs", "elsewhere" }, own), "-errorlogs wins");
            Assert.AreEqual(ErrorLog.FolderIn(own), ErrorReporter.FolderFor(new[] { "game.exe", "-data" }, own), "-data with no folder changes nothing");
        }
    }
}
