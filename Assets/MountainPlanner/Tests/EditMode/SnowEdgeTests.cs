using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using MountainPlanner.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace MountainPlanner.Tests
{
    /// <summary>
    /// Task 4.08 PR C-a (plan C1, A3-1): the snow's edge and body. The shader's numbers are the C# twin's; the edge cuts the
    /// taper's thin end, the bank rises to the taper's depth within about the snow's depth, even snow and trail snow are left
    /// alone, and deep snow fills a hollow and lets a tall bump through. What it looks like is the gate stills'.
    /// </summary>
    public sealed class SnowEdgeTests
    {
        static void Say(string line) { TestContext.Progress.WriteLine(line); TestContext.Out.WriteLine(line); }

        [Test]
        public void TheShadersNumbersAreTheCSharpOnes()
        {
            string text = File.ReadAllText(Path.Combine(Application.dataPath, "MountainPlanner/Art/Shaders/SnowEdge.hlsl"));
            float Shader(string name)
            {
                var m = Regex.Match(text, @"\b" + name + @"\s*=\s*(-?\d+(?:\.\d+)?)");
                Assert.That(m.Success, name);
                return float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            }
            Assert.That(Shader("EdgeAheadMetres"), Is.EqualTo(SnowEdge.AheadMetres));
            Assert.That(Shader("EdgeEvenFrom"), Is.EqualTo(SnowEdge.EvenFrom).Within(1e-6f));
            Assert.That(Shader("EdgeDepthLeast"), Is.EqualTo(SnowEdge.DepthLeast).Within(1e-6f));
            Assert.That(Shader("EdgeDepthFull"), Is.EqualTo(SnowEdge.DepthFull).Within(1e-6f));
            Assert.That(Shader("EdgeThinAt"), Is.EqualTo(SnowEdge.ThinAt).Within(1e-6f));
            Assert.That(Shader("EdgeThinWander"), Is.EqualTo(SnowEdge.ThinWander).Within(1e-6f));
            Assert.That(Shader("EdgeThinLayer"), Is.EqualTo(SnowEdge.ThinLayer).Within(1e-6f));
            Assert.That(Shader("EdgeAt"), Is.EqualTo(SnowEdge.At).Within(1e-6f));
            Assert.That(Shader("EdgeWander"), Is.EqualTo(SnowEdge.Wander).Within(1e-6f));
            Assert.That(Shader("EdgeBankPerDepth"), Is.EqualTo(SnowEdge.BankPerDepth).Within(1e-6f));
            Assert.That(Shader("EdgeBankLeast"), Is.EqualTo(SnowEdge.BankLeast).Within(1e-6f));
            Assert.That(Shader("EdgeBankMost"), Is.EqualTo(SnowEdge.BankMost).Within(1e-6f));
            Assert.That(Shader("EdgeLipMetres"), Is.EqualTo(SnowEdge.LipMetres).Within(1e-6f));
            Assert.That(Shader("EdgeNoiseCoarse"), Is.EqualTo(SnowEdge.NoiseCoarse).Within(1e-6f));
            Assert.That(Shader("EdgeNoiseMid"), Is.EqualTo(SnowEdge.NoiseMid).Within(1e-6f));
            Assert.That(Shader("FillLeast"), Is.EqualTo(SnowEdge.FillLeast).Within(1e-6f));
            Assert.That(Shader("FillFull"), Is.EqualTo(SnowEdge.FillFull).Within(1e-6f));
            Assert.That(Shader("FillMost"), Is.EqualTo(SnowEdge.FillMost).Within(1e-6f));
            Assert.That(Shader("FillTapNear"), Is.EqualTo(SnowEdge.FillTapNear).Within(1e-6f));
            Assert.That(Shader("FillTapFar"), Is.EqualTo(SnowEdge.FillTapFar).Within(1e-6f));
            Assert.That(text, Does.Contain("^ 0x5BD1E995u"), "the noise's hash is the twin's");
            Assert.That(text, Does.Contain("xz / EdgeNoiseMid + 17.3"), "the noise's second octave is the twin's");
            string terrain = File.ReadAllText(Path.Combine(Application.dataPath, "MountainPlanner/Art/Shaders/MountainTerrain.shader"));
            Assert.That(terrain, Does.Contain("#include \"SnowEdge.hlsl\""));
            Assert.That(Regex.Matches(terrain, @"SnowShownPixel\(").Count, Is.EqualTo(4), "the shell's clip in all three passes, and the ground's cover");
        }

        // The 8 m curve over a step from bare cells to cells <paramref name="depth"/> deep (the step at 0, metres).
        static float Step(float depth, float s)
        {
            float x = s / 8, sum = 0;
            for (int k = -5; k <= 5; k++)
            {
                float t = Mathf.Abs(x - (k + 0.5f));
                float b = t < 1 ? (4 - 6 * t * t + 3 * t * t * t) / 6 : t < 2 ? (2 - t) * (2 - t) * (2 - t) / 6 : 0;
                if (k + 0.5f > 0) sum += depth * b;
            }
            return sum;
        }

        [Test]
        public void TheEdgeCutsTheTapersThinEndAndBanksUp()
        {
            foreach (float depth in new[] { 0.3f, 1.0f, 2.0f })
            {
                float edgeAt = float.NaN, fullAt = float.NaN, most = 0;
                for (float s = -16; s <= 16; s += 0.05f)
                {
                    float lift = Step(depth, s), slope = (Step(depth, s + 0.01f) - Step(depth, s - 0.01f)) / 0.02f;
                    float shown = SnowEdge.Shown(lift, slope, Step(depth, s + SnowEdge.AheadMetres), 0, 0, out _);
                    if (float.IsNaN(edgeAt) && shown > 0) edgeAt = s;
                    if (float.IsNaN(fullAt) && shown >= 0.95f * depth) fullAt = s;
                    most = Mathf.Max(most, shown);
                }
                Say($"a step to {depth:F1} m: the edge {edgeAt:F1} m from the cells' border, full {fullAt - edgeAt:F2} m inside, highest {most:F2} m");
                Assert.That(edgeAt, Is.InRange(-8f, -3f), "the edge sits on the taper's thin end");
                Assert.That(fullAt - edgeAt, Is.InRange(0.3f, 2.5f), "the bank is about as wide as the snow is deep");
                Assert.That(most, Is.LessThanOrEqualTo(depth * 1.001f), "no ridge above the snow");
            }
            // The wander moves the line a metre or two.
            float l = Step(1, -4), g = (Step(1, -3.99f) - Step(1, -4.01f)) / 0.02f, p = Step(1, -4 + SnowEdge.AheadMetres);
            SnowEdge.Shown(l, g, p, -0.5f, 0, out float inLow);
            SnowEdge.Shown(l, g, p, 0.5f, 0, out float inHigh);
            Say($"the wander: {inLow - inHigh:F2} m across");
            Assert.That(inLow - inHigh, Is.InRange(1f, 4f));
        }

        [Test]
        public void EvenSnowAndTrailSnowStandAsTheyAre()
        {
            Assert.That(SnowEdge.Shown(0.8f, 0, 0.8f, 0.3f, 0, out _), Is.EqualTo(0.8f).Within(1e-5f), "even snow");
            Assert.That(SnowEdge.Shown(0.03f, 0, 0.03f, 0, 0, out _), Is.EqualTo(SnowEdge.ThinLayer).Within(1e-5f), "3 cm of even thin snow is a layer");
            Assert.That(SnowEdge.Shown(0.1f, 0.06f, 0.6f, 0, 1, out _), Is.EqualTo(0.1f).Within(1e-5f), "a trail's fine snow sets its own sides");
            Assert.That(SnowEdge.Shown(0.03f, 0, 0.03f, 0, 1, out _), Is.EqualTo(SnowEdge.ThinLayer).Within(1e-5f), "thin trail snow is a layer too (gate 6)");
            Assert.That(SnowEdge.Shown(0.01f, 0.004f, 0.01f, 0, 1, out _), Is.EqualTo(0), "and ends with the natural snow's");
            Assert.That(SnowEdge.Shown(0.01f, 0.004f, 0.01f, 0, 0, out float thinInto), Is.EqualTo(0), "1 cm is past the layer's edge");
            Assert.That(thinInto, Is.InRange(-5f, 0f), "a couple of metres out (bare ground and the foot)");
            Assert.That(SnowEdge.Shown(0.03f, 0.004f, 0.03f, 0, 0, out float layerInto), Is.EqualTo(SnowEdge.ThinLayer).Within(1e-5f), "a layer from 2 cm");
            Assert.That(layerInto, Is.GreaterThan(SnowEdge.LipMetres));
        }

        [Test]
        public void DeepSnowFillsAHollowAndLetsATallBumpThrough()
        {
            // A 1 m hollow 3 m across on flat ground, and a 2 m rock.
            float Hollow(float x, float z) => x * x + z * z < 1.6f * 1.6f ? -1 : 0;
            float Rock(float x, float z) => x * x + z * z < 1.6f * 1.6f ? 2 : 0;
            float fillDeep = SnowEdge.Fill(Hollow, 0, 0, 1.5f, 0);
            float fillThin = SnowEdge.Fill(Hollow, 0, 0, 0.08f, 0);
            float rock = SnowEdge.Fill(Rock, 0, 0, 1.0f, 0);
            Say($"hollow under 1.5 m: +{fillDeep:F2} m; under 8 cm: +{fillThin:F2} m; a 2 m rock under 1 m: {rock:F2} m");
            Assert.That(fillDeep, Is.GreaterThan(0.5f), "deep snow fills the hollow");
            Assert.That(fillThin, Is.EqualTo(0), "thin snow lies in it");
            Assert.That(1.0f + rock, Is.EqualTo(0).Within(1e-5f), "the rock pokes through bare");
            Assert.That(SnowEdge.Fill(Hollow, 0, 0, 1.5f, 1), Is.EqualTo(0), "not on the trails");
        }
    }
}
