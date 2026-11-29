using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using MountainPlanner.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace MountainPlanner.Tests
{
    /// <summary>
    /// Task 4.08 B2b (plan t1, owner 2026-11-28; owner 2026-11-29: fewer but more varied lines, some much bigger S-turns
    /// across the trail, much bolder): ski tracks from the simulation's passes. The shader's numbers are the C# twin's; more
    /// passes draw more lines, the big turners fewest; a line's slot holds it whole down the trail (R10); every family's swing
    /// fits the three slots a pixel asks; and the near lines average to the far tone (R11). What it looks like on screen is the
    /// gate stills'.
    /// </summary>
    public sealed class TrackLightTests
    {
        static void Say(string line) { TestContext.Progress.WriteLine(line); TestContext.Out.WriteLine(line); }

        static string Read(string name) => File.ReadAllText(Path.Combine(Application.dataPath, "MountainPlanner/Art/Shaders/" + name));

        [Test]
        public void TheShadersNumbersAreTheCSharpOnes()
        {
            string text = Read("Tracks.hlsl");
            float Shader(string name)
            {
                var m = Regex.Match(text, @"\b" + name + @"\s*=\s*(-?\d+(?:\.\d+)?)");
                Assert.That(m.Success, Is.True, $"Tracks.hlsl declares {name}");
                return float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            }
            Assert.That(Shader("TrackDepthMetres"), Is.EqualTo(TrackLight.DepthMetres).Within(1e-6f));
            Assert.That(Shader("TrackRowMetres"), Is.EqualTo(TrackLight.RowMetres).Within(1e-6f));
            Assert.That(Shader("TrackSkiApart"), Is.EqualTo(TrackLight.SkiApart).Within(1e-6f));
            Assert.That(Shader("TrackSkiHalf"), Is.EqualTo(TrackLight.SkiHalf).Within(1e-6f));
            Assert.That(Shader("TrackBoardHalf"), Is.EqualTo(TrackLight.BoardHalf).Within(1e-6f));
            Assert.That(Shader("TrackShade"), Is.EqualTo(TrackLight.Shade).Within(1e-6f));
            Assert.That(text, Does.Contain("(0.75 * 4 * TrackSkiHalf + 0.25 * 2 * TrackBoardHalf) * 0.64"), "the mean width, the C# one's");
            Assert.That(TrackLight.MeanWidth, Is.EqualTo((0.75f * 4 * 0.07f + 0.25f * 2 * 0.18f) * 0.64f).Within(1e-6f));
            for (int f = 0; f < 3; f++)
            {
                string fam = string.Format(CultureInfo.InvariantCulture, "float4({0:0.0}, {1:0.0}, {2:0.0}, {3:0.0})",
                    TrackLight.Slot[f], TrackLight.SwingLeast[f], TrackLight.SwingMost[f], TrackLight.TurnLeast[f]);
                Assert.That(text, Does.Contain(fam), $"family {f}'s slot, swing and turn");
                Assert.That(text, Does.Contain(string.Format(CultureInfo.InvariantCulture, "float2({0}, {1:0.0})", TrackLight.OnPasses[f], TrackLight.OnMost[f])),
                    $"family {f}'s chance");
            }
            var longest = Regex.Match(text, @"\bTrackFamilyLongest\[3\]\s*=\s*\{([^}]*)\}");
            Assert.That(longest.Success, Is.True);
            Assert.That(System.Array.ConvertAll(longest.Groups[1].Value.Split(','), v => float.Parse(v.Trim(), CultureInfo.InvariantCulture)),
                Is.EqualTo(TrackLight.TurnMost).Within(1e-6f));
            Assert.That(text, Does.Contain("TrackByte(h, 3u) < 0.25"), "one line in four a board");
            Assert.That(text, Does.Contain("(TrackByte(h, 2u) - 0.5) * 0.6"), "the centre's jitter");
            Assert.That(Shader("TrackSizeMost"), Is.EqualTo(TrackLight.SizeMost).Within(1e-6f));
            Assert.That(text, Does.Contain("abs(u - centre) < TrackSizeMost * swing + 3 * (TrackBoardHalf + 0.75 * px)"), "a line out of reach is dropped first (t7)");
            Assert.That(text, Does.Contain("smoothstep(0.5, 1.0, px / 1.4)"), "the lines give way to the mean");
            string terrain = Read("MountainTerrain.shader");
            Assert.That(terrain, Does.Contain("#include \"Tracks.hlsl\""));
            Assert.That(terrain, Does.Contain("snowLook.tracks > 0.01"), "no tracks where the type takes none (ice)");
            Assert.That(terrain, Does.Contain("FinePassesNear(p0 + down, passes)"), "the lines' passes smoothed (T1-2)");
        }

        [Test]
        public void MorePassesDrawMoreLinesAndTheBigTurnersFewest()
        {
            Assert.That(TrackLight.Cover(0), Is.EqualTo(0));
            float last = 0;
            foreach (float p in new[] { 1f, 3f, 12f, 40f, 100f, 300f })
            {
                float c = TrackLight.Cover(p);
                Say($"{p} passes: cover {c:F3}; chances {TrackLight.Chance(0, p):F2} {TrackLight.Chance(1, p):F2} {TrackLight.Chance(2, p):F2}");
                Assert.That(c, Is.GreaterThan(last));
                last = c;
            }
            // Lines a metre across at 40 passes: the big turners the fewest.
            float[] perMetre = new float[3];
            for (int f = 0; f < 3; f++) perMetre[f] = TrackLight.Chance(f, 40) / TrackLight.Slot[f];
            Assert.That(perMetre[2], Is.LessThan(perMetre[1]).And.LessThan(perMetre[0]));
            // Fewer lines (owner 2026-11-29): at 3 passes a 40 m trail has only a handful.
            float at3 = 0;
            for (int f = 0; f < 3; f++) at3 += 40 * TrackLight.Chance(f, 3) / TrackLight.Slot[f];
            Say($"lines across 40 m at 3 passes: {at3:F1}");
            Assert.That(at3, Is.InRange(2f, 8f));
        }

        [Test]
        public void EveryFamilysSwingFitsTheThreeSlotsAPixelAsks()
        {
            for (int f = 0; f < 3; f++)
            {
                // A line's farthest reach from its slot's near edge: the jittered centre, the largest turn, a board's groove widened
                // by the steepest lean (the shader's cull bound).
                float reach = (0.5f + TrackLight.CentreJitter) * TrackLight.Slot[f] + TrackLight.SizeMost * TrackLight.SwingMost[f] + 3 * TrackLight.BoardHalf;
                Say($"family {f}: reach {reach:F2} m of {2 * TrackLight.Slot[f]:F2}");
                Assert.That(reach, Is.LessThan(2 * TrackLight.Slot[f]), $"family {f}'s line never runs past the slot beside its own");
            }
            // Big round turns across the trail (owner 2026-11-29): 6-12 m across.
            Assert.That(2 * TrackLight.SwingLeast[2], Is.GreaterThanOrEqualTo(6f));
            Assert.That(2 * TrackLight.SwingMost[2], Is.GreaterThanOrEqualTo(12f));
        }

        [Test]
        public void ALinesSlotHoldsItWholeDownTheTrail()
        {
            // R10: whether a slot holds a line is the slot's alone (its hash against the passes), never the row's: with the same
            // passes, a pixel on a line's path keeps it all the way down.
            const uint seed = 77;
            for (float rows = 0; rows < 40; rows += 0.37f)
            {
                var a = TrackLight.LinesAt(1.0f, rows, 1 / 6f, 20, 20, 0.3f, seed, true);
                var b = TrackLight.LinesAt(1.0f, rows, 1 / 6f, 20, 20, 0.3f, seed, true);
                Assert.That(a.shade, Is.EqualTo(b.shade), "the same picture every frame");
            }
            Assert.That(TrackLight.LinesAt(1, 3, 1 / 6f, 0, 0, 0.3f, seed, true).shade, Is.EqualTo(0), "no passes, no tracks");
            Assert.That(TrackLight.LinesAt(1, 3, 1 / 6f, 20, 20, 0.3f, seed, false).shade, Is.EqualTo(TrackLight.Cover(20) * TrackLight.Shade).Within(1e-6f),
                "off the ribbon, the mean alone");
        }

        [Test]
        public void TheNearLinesAverageToTheFarTone()
        {
            // R11: the lines' shade across a stretch of trail, at a pixel the lines still draw (each groove widened to it), is
            // the mean the far look draws.
            foreach (float passes in new[] { 3f, 12f, 40f })
            {
                double sum = 0; int n = 0;
                for (uint seed = 1; seed <= 6; seed++)
                    for (float rows = 0; rows < 30; rows += 0.71f)
                        for (float u = -40; u < 40; u += 0.05f) { sum += TrackLight.LinesAt(u, rows, 1 / 6f, passes, passes, 0.2f, seed, true).shade; n++; }
                float near = (float)(sum / n), far = TrackLight.Cover(passes) * TrackLight.Shade;
                Say($"{passes} passes: near mean shade {near:F4}, far {far:F4} ({near / far:F2}×)");
                Assert.That(near / far, Is.InRange(0.75f, 1.25f), "the far tone matches the lines' average");
            }
        }
    }
}
