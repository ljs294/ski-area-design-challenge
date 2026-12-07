using System.IO;
using System.Linq;
using MountainPlanner.App;
using NUnit.Framework;

namespace MountainPlanner.Tests
{
    /// <summary>Task 4.10: the style tile's week scripts read, and a script that can't be played is refused with its line.</summary>
    public sealed class WinterWeekTests
    {
        static string Script(string name) => Path.GetFullPath(Path.Combine("tools", "style-tile", name));

        [TestCase("winter-week.txt", 33, 41)]
        [TestCase("winter-week-lake.txt", 21, 26)]
        public void TheScriptsRead(string name, int firstDay, int lastDay)
        {
            Assert.That(WinterWeek.TryParse(File.ReadAllLines(Script(name)), out var week, out string error), Is.True, error);
            var stops = week.Steps.Where(s => s.Kind == WinterWeek.Kind.At).ToArray();
            Assert.That(stops.First().FaceDay, Is.EqualTo(firstDay));
            Assert.That(stops.Last().FaceDay, Is.EqualTo(lastDay));
            Assert.That(week.Steps.Count(s => s.Kind == WinterWeek.Kind.Shot), Is.GreaterThan(0));
            // Every picture has its own name: the files would overwrite each other.
            var names = week.Steps.Where(s => s.Kind == WinterWeek.Kind.Shot).Select(s => s.Name).ToArray();
            Assert.That(names.Distinct().Count(), Is.EqualTo(names.Length));
        }

        [Test]
        public void TheWeekStripIsOneViewEveryMorning()
        {
            Assert.That(WinterWeek.TryParse(File.ReadAllLines(Script("winter-week.txt")), out var week, out string error), Is.True, error);
            var strip = week.Steps.Where(s => s.Kind == WinterWeek.Kind.Shot && s.Name.StartsWith("strip-")).ToArray();
            Assert.That(strip.Length, Is.EqualTo(8));
            Assert.That(strip.Select(s => (s.Pose.X, s.Pose.Z, s.Pose.Distance, s.Pose.Yaw, s.Pose.Pitch)).Distinct().Count(), Is.EqualTo(1));
        }

        [TestCase("at 34", "line 1")]
        [TestCase("at 34 25:00", "line 1")]
        [TestCase("at 34 10:00\nat 34 09:00", "line 2")]
        [TestCase("shot a 1,2,3,4", "line 1")]
        [TestCase("shot a 1,2,3,4,5 snow", "line 1")]
        [TestCase("at 34 10:00\nshot a 1,2,3,4,5 near=snow", "line 2")]
        [TestCase("at 34 10:00\nshot a whale,whale,3,4,5 near=trail", "line 2")]
        [TestCase("at 34 10:00\nshot a 1,2,3,4,5 near=trail near=moguls", "line 2")]
        [TestCase("fly 1,2,3,4,5", "no command")]
        [TestCase("crowd 300", "no 'at'")]
        public void ABadScriptIsRefused(string text, string said)
        {
            Assert.That(WinterWeek.TryParse(text.Split('\n'), out _, out string error), Is.False);
            Assert.That(error, Does.Contain(said));
        }

        [Test]
        public void ACloseShotAimsNearItsKind()
        {
            Assert.That(WinterWeek.TryParse(new[] { "at 34 10:00", "shot c 130,-620,45,330,26 conditions near=groomed" }, out var week, out string error), Is.True, error);
            var shot = week.Steps[1];
            Assert.That(shot.Near, Is.EqualTo("groomed"));
            Assert.That(shot.Conditions, Is.True);
            Assert.That(WinterWeek.TryParse(new[] { "at 34 10:00", "shot c 130,-620,45,330,26" }, out week, out error), Is.True, error);
            Assert.That(week.Steps[1].Near, Is.Null);
        }

        [Test]
        public void TheWhaleIsAPose()
        {
            Assert.That(WinterWeek.TryParse(new[] { "at 36 11:00", "shot whale whale,whale,70,270,14 # the painted whale" }, out var week, out string error), Is.True, error);
            var shot = week.Steps[1];
            Assert.That(shot.Pose.AtWhale, Is.True);
            Assert.That(shot.Pose.Distance, Is.EqualTo(70));
        }
    }
}
