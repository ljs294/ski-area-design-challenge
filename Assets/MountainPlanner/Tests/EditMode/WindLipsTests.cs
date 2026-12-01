using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using MountainPlanner.Domain.Snow;
using MountainPlanner.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace MountainPlanner.Tests.EditMode
{
    /// <summary>Task 4.08 PR C-c: the wind lips and cornices (WindLips.hlsl, Cornice.shader) against their C# twins.</summary>
    public sealed class WindLipsTests
    {
        static string Asset(string path) => File.ReadAllText(Path.Combine(Application.dataPath, "MountainPlanner", path));

        static float Number(string text, string name)
        {
            var m = Regex.Match(text, @"\b" + name + @"\s*=\s*(-?\d+(?:\.\d+)?)");
            Assert.That(m.Success, Is.True, name + " in the shader");
            return float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        }

        [Test]
        public void TheShaderNumbersAreTheTwins()
        {
            string s = Asset("Art/Shaders/WindLips.hlsl");
            void Same(string name, float twin) => Assert.That(Number(s, name), Is.EqualTo(twin).Within(1e-6f), name);
            Same("LipReach", WindLips.Reach);
            Same("LipShare", WindLips.Share);
            Same("LipMost", WindLips.Most);
            Same("LipLeast", WindLips.Least);
            Same("LipFull", WindLips.Full);
            Same("LipScoreFull", WindLips.ScoreFull);
            Same("LipBack", WindLips.Back);
            Same("LipBackLeast", WindLips.BackLeast);
            Same("LipOut", WindLips.Out);
            Same("LipOutLeast", WindLips.OutLeast);
            Same("LipStep", WindLips.Step);
            Same("CorniceShare", WindLips.CorniceShare);
            Same("CorniceMost", WindLips.CorniceMost);
            Same("CorniceThick", WindLips.CorniceThick);
            Same("CorniceThickMost", WindLips.CorniceThickMost);
            Same("CorniceLeast", WindLips.CorniceLeast);
            Same("CrackBack", WindLips.CrackBack);
            Same("CrackWidth", WindLips.CrackWidth);
            Same("CrackShade", WindLips.CrackShade);
            Same("LoadStep", WindLips.LoadStep);
            Same("LoadNear", WindLips.LoadNear);
            Same("LoadFar", WindLips.LoadFar);
            Same("ScoopIn", WindLips.ScoopIn);
            Same("ScoopReach", WindLips.ScoopReach);
            Same("ScoopLeave", WindLips.ScoopLeave);
            Assert.That(WindLips.Reach, Is.EqualTo((float)LeeCrests.Reach), "the map's reach is the finder's");
        }

        [Test]
        public void TheShellAndTheCornicesReadTheLips()
        {
            StringAssert.Contains("#include \"WindLips.hlsl\"", Asset("Art/Shaders/SnowEdge.hlsl"));
            StringAssert.Contains("b.lift += WindLipLift(positionWS.xz, b.lift);", Asset("Art/Shaders/SnowEdge.hlsl"));
            string terrain = Asset("Art/Shaders/MountainTerrain.shader");
            StringAssert.Contains("WindLipSlope(i.positionWS.xz, edgeLift)", terrain);
            StringAssert.Contains("WindLipCrack(", terrain);
            string cornice = Asset("Art/Shaders/Cornice.shader");
            StringAssert.Contains("#include \"SnowEdge.hlsl\"", cornice);
            StringAssert.Contains("CorniceSize(load, lip.z)", cornice);
        }

        [Test]
        public void TheLipRisesWithTheSnowAndStopsAtItsCap()
        {
            Assert.That(WindLips.Height(0.3f), Is.EqualTo(0), "no lip on a dusting");
            Assert.That(WindLips.Height(2), Is.EqualTo(1).Within(1e-5f), "2 m of snow: a 1 m lip");
            Assert.That(WindLips.Height(6), Is.EqualTo(2).Within(1e-5f), "at most 2 m");
            Assert.That(WindLips.Lift(0, 1, 2), Is.EqualTo(1).Within(1e-5f), "highest over the break");
            Assert.That(WindLips.Lift(0, 0.25f, 2), Is.EqualTo(0.5f).Within(1e-5f), "a weak crest, half the lip");
            Assert.That(WindLips.Lift(-2.5f, 1, 2), Is.EqualTo(0).Within(1e-5f), "gone 2.5 m back (1 m lip)");
            Assert.That(WindLips.Lift(-1.25f, 1, 2), Is.EqualTo(0.5625f).Within(1e-5f), "(1 - t²)² halfway back");
            Assert.That(WindLips.Lift(1, 1, 2), Is.EqualTo(0).Within(1e-5f), "steep on the lee: gone within a metre");
            Assert.That(WindLips.Lift(-4.5f, 1, 6), Is.GreaterThan(0), "a 2 m lip reaches 5 m back");
            // The scoop under a cornice (3 m of snow: 6 m reach, so it ends 7.8 m out).
            Assert.That(WindLips.Scoop(-1, 1, 3, 3), Is.EqualTo(0), "none behind the break");
            Assert.That(WindLips.Scoop(3, 1, 3, 3), Is.EqualTo(2.85f).Within(1e-4f), "all but 15 cm under the curl");
            Assert.That(WindLips.Scoop(8, 1, 3, 3), Is.EqualTo(0), "none past the curl");
            Assert.That(WindLips.Scoop(3, 0, 3, 3), Is.EqualTo(0), "no cornice, no scoop");
        }

        [Test]
        public void CornicesOnlyOnTheBestCrests()
        {
            Assert.That(WindLips.CorniceSize(3, 0), Is.EqualTo(Vector2.zero), "a crest outside the site's best: lips only");
            var full = WindLips.CorniceSize(3, 1);
            Assert.That(full.x, Is.EqualTo(6).Within(1e-5f), "3 m of snow: 6 m out (its cap)");
            Assert.That(full.y, Is.EqualTo(3).Within(1e-5f), "and 3 m thick (its cap)");
            var mid = WindLips.CorniceSize(2, 1);
            Assert.That(mid.x, Is.EqualTo(4.4f).Within(1e-4f));
            Assert.That(mid.y, Is.EqualTo(2.2f).Within(1e-4f));
            Assert.That(WindLips.CorniceSize(0.5f, 1), Is.EqualTo(Vector2.zero), "too little snow for one");
            Assert.That(WindLips.CorniceSize(3, 0.5f).x, Is.EqualTo(3).Within(1e-5f), "half a share, half the reach");
        }

        [Test]
        public void TheCurlHangsOutAndItsNormalsFaceOut()
        {
            var p = Cornices.Profile;
            var n = Cornices.ProfileNormals();
            float most = float.MinValue;
            foreach (var v in p) most = Mathf.Max(most, v.x);
            Assert.That(most, Is.EqualTo(1).Within(1e-6f), "the nose reaches the full reach");
            Assert.That(n[2].y, Is.GreaterThan(0.9f), "the top faces up");
            Assert.That(n[7].x, Is.GreaterThan(0.9f), "the nose faces out");
            Assert.That(n[10].y, Is.LessThan(-0.5f), "the underside faces down");
            Assert.That(p[p.Length - 1].x, Is.LessThan(0), "its root goes back into the wall under the break");
        }

        [Test]
        public void TheEarthFillTwinsTheShellsBox()
        {
            // A plane: the box's mean is the point's own height.
            Assert.That(Cornices.EarthFill((x, z) => 3 * x + z, 2, 5, 11, 1), Is.EqualTo(0).Within(1e-9));
            // A break at x = 0 dropping 1:1 to the east: the box is lower than the crest point.
            Assert.That(Cornices.EarthFill((x, z) => x < 0 ? 0 : -x, 0, 0, 0, 1), Is.EqualTo(-0.75).Within(1e-9));
        }
    }
}
