using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using MountainPlanner.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace MountainPlanner.Tests
{
    /// <summary>
    /// Task 4.08 PR C-b (plan C3, A3-1): tree wells. The shader's and the compute's numbers are the C# twin's; a well is
    /// deepest at the trunk and gone at the crown's edge, a broadleaf tree's half as strong; a full well takes 40 % of deep
    /// snow, at most 1.2 m, and none of a dusting; the window moves in whole steps. What it looks like is the gate stills'.
    /// </summary>
    public sealed class TreeWellsTests
    {
        static float Number(string text, string name)
        {
            var m = Regex.Match(text, @"\b" + name + @"\s*=\s*(-?\d+(?:\.\d+)?)");
            Assert.That(m.Success, name);
            return float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        }

        static string Asset(string path) => File.ReadAllText(Path.Combine(Application.dataPath, "MountainPlanner/Art/Shaders", path));

        [Test]
        public void TheShadersNumbersAreTheCSharpOnes()
        {
            string wells = Asset("TreeWells.hlsl"), cull = Asset("ForestCull.compute");
            Assert.That(Number(wells, "TreeWellShare"), Is.EqualTo(TreeWells.Share).Within(1e-6f));
            Assert.That(Number(wells, "TreeWellMost"), Is.EqualTo(TreeWells.Most).Within(1e-6f));
            Assert.That(Number(wells, "TreeWellLeast"), Is.EqualTo(TreeWells.Least).Within(1e-6f));
            Assert.That(Number(wells, "TreeWellFull"), Is.EqualTo(TreeWells.Full).Within(1e-6f));
            Assert.That(Number(wells, "TreeWellFade"), Is.EqualTo(TreeWells.Fade).Within(1e-6f));
            Assert.That(Number(wells, "TreeWellShade"), Is.EqualTo(TreeWells.Shade).Within(1e-6f));
            Assert.That(Number(wells, "TreeWellStep"), Is.EqualTo(TreeWells.Step).Within(1e-6f));
            Assert.That(Number(wells, "TreeWellLeastDepth"), Is.EqualTo(TreeWells.LeastDepth).Within(1e-6f));
            Assert.That(Number(wells, "TreeWellKeep"), Is.EqualTo(TreeWells.Keep).Within(1e-6f));
            Assert.That(wells, Does.Contain($"TreeWellTint = float3({TreeWells.Tint.x:0.00}, {TreeWells.Tint.y:0.00}, {TreeWells.Tint.z:0.00});"));
            Assert.That(Number(cull, "WellRadiusLeast"), Is.EqualTo(TreeWells.RadiusLeast).Within(1e-6f));
            Assert.That(Number(cull, "WellRadiusMost"), Is.EqualTo(TreeWells.RadiusMost).Within(1e-6f));
            Assert.That(Number(cull, "WellFloor"), Is.EqualTo(TreeWells.Floor).Within(1e-6f));
            Assert.That(TreeWells.Texels * TreeWells.TexelMetres, Is.EqualTo(TreeWells.WindowMetres), "the map covers the window");
            StringAssert.Contains("#include \"TreeWells.hlsl\"", Asset("SnowEdge.hlsl"));
            StringAssert.Contains("#pragma kernel WellSplat", cull);
        }

        [Test]
        public void AWellIsABowlRoundTheTrunk()
        {
            Assert.That(TreeWells.Profile(0, 3, 1), Is.EqualTo(1).Within(1e-6f), "deepest at the trunk");
            Assert.That(TreeWells.Profile(3, 3, 1), Is.EqualTo(0), "gone at the crown's edge");
            Assert.That(TreeWells.Profile(0.8f, 3, 1), Is.EqualTo(1).Within(1e-6f), "a flat floor out to 30 % of the crown");
            Assert.That(TreeWells.Profile(1.95f, 3, 1), Is.EqualTo(0.5f).Within(1e-5f), "the wall halfway between floor and rim");
            Assert.That(TreeWells.Profile(0, 3, TreeWells.BroadleafStrength), Is.EqualTo(0.5f).Within(1e-6f), "a broadleaf tree's is half");
            Assert.That(TreeWells.Profile(0.8f, 0.1f, 1), Is.EqualTo(0), "a tiny crown still makes a 0.8 m well");
            Assert.That(TreeWells.Profile(0.7f, 0.1f, 1), Is.GreaterThan(0));
            Assert.That(TreeWells.Profile(5, 20, 1), Is.EqualTo(0), "a huge crown's well stops at 4.5 m");
            Assert.That(TreeWells.Strength("quaking_aspen_young"), Is.EqualTo(TreeWells.BroadleafStrength));
            Assert.That(TreeWells.Strength("engelmann_spruce_mature"), Is.EqualTo(1));
        }

        [Test]
        public void AWellTakesPartOfDeepSnowAndNoneOfADusting()
        {
            Assert.That(TreeWells.Lowered(2, 1), Is.EqualTo(0.8f).Within(1e-5f), "2 m of snow: 60 % (1.2 m) at the trunk");
            Assert.That(TreeWells.Lowered(4, 1), Is.EqualTo(2.5f).Within(1e-5f), "4 m: at most 1.5 m");
            Assert.That(TreeWells.Lowered(0.08f, 1), Is.EqualTo(0.08f).Within(1e-6f), "a dusting has no well");
            Assert.That(TreeWells.Lowered(2, 0), Is.EqualTo(2), "no well, no change");
            Assert.That(TreeWells.Lowered(0, 1), Is.EqualTo(0));
            Assert.That(TreeWells.Lowered(0.5f, 1), Is.EqualTo(0.1f).Within(1e-5f), "50 cm: at least 40 cm (the tycoon read)");
            Assert.That(TreeWells.Lowered(0.3f, 1), Is.EqualTo(0.1f).Within(1e-5f), "30 cm: the floor keeps 10 cm, no bare pit");
            Assert.That(TreeWells.Strength("krummholz_v0"), Is.EqualTo(0), "krummholz lies under the snow: no well");
            Assert.That(TreeWells.Strength("krummholz_v1"), Is.EqualTo(0));
        }

        [Test]
        public void TheWindowMovesInWholeSteps()
        {
            var a = TreeWells.WindowWest(new Vector2(1024, 2048));
            Assert.That(a, Is.EqualTo(new Vector2(1024 - 128, 2048 - 128)));
            Assert.That(TreeWells.WindowWest(new Vector2(1039, 2033)), Is.EqualTo(a), "under half a step: the same map");
            Assert.That(TreeWells.WindowWest(new Vector2(1041, 2048)).x, Is.EqualTo(a.x + 32));
        }
    }
}
