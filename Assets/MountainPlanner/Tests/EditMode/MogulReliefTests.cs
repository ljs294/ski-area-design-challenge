using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using MountainPlanner.Domain.Design;
using MountainPlanner.Presentation;
using MountainPlanner.Presentation.Design;
using NUnit.Framework;
using UnityEngine;

namespace MountainPlanner.Tests
{
    /// <summary>
    /// Task 4.08 B2a (owner 2026-11-26; plan v9, the realism review MR1-MR6; plan v10, the owner's prototype batches
    /// 2026-11-27): the mogul tile and its light. The shader's numbers are the C# twin's; the tile wraps, holds 16 lanes × 8
    /// round moguls staggered by the skiers' turns, each a little its own (not a loose field), soft saddles between (never
    /// carved), each with its own birth (MR6); the sizes on the ground follow the pitch (MR1, MR3: p4-08-findings R20, sizes
    /// on the ground, not only numbers); its horizons are a true march's, and a field takes the light as mogul fields do
    /// (more of it shaded as the sun lowers, never above flat snow in a high one), with no other shade on its troughs. What
    /// it looks like on screen is the gate stills'.
    /// </summary>
    public sealed class MogulReliefTests
    {
        static void Say(string line) { TestContext.Progress.WriteLine(line); TestContext.Out.WriteLine(line); }

        [Test]
        public void TheShadersNumbersAreTheCSharpOnes()
        {
            string text = File.ReadAllText(Path.Combine(Application.dataPath, "MountainPlanner/Art/Shaders/Moguls.hlsl"));
            float Shader(string name)
            {
                var m = Regex.Match(text, @"\b" + name + @"\s*=\s*(-?\d+(?:\.\d+)?)");
                Assert.That(m.Success, Is.True, $"Moguls.hlsl declares {name}");
                return float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            }
            float[] Table(string name)
            {
                var m = Regex.Match(text, @"\b" + name + @"\[\d+\]\s*=\s*\{([^}]*)\}");
                Assert.That(m.Success, Is.True, $"Moguls.hlsl declares {name}");
                return System.Array.ConvertAll(m.Groups[1].Value.Split(','), v => float.Parse(v.Trim(), CultureInfo.InvariantCulture));
            }
            Assert.That(Shader("MogulTileMoguls"), Is.EqualTo(MogulRelief.Moguls));
            Assert.That(Shader("MogulHorizonScale"), Is.EqualTo(MogulRelief.HorizonScale));
            Assert.That(Table("MogulHeightPitches"), Is.EqualTo(MogulLight.HeightPitches).Within(1e-6f));
            Assert.That(Table("MogulHeights"), Is.EqualTo(MogulLight.Heights).Within(1e-6f));
            Assert.That(Shader("MogulBirthLast"), Is.EqualTo(MogulLight.BirthLast).Within(1e-6f));
            Assert.That(Shader("MogulBirthRamp"), Is.EqualTo(MogulLight.BirthRamp).Within(1e-6f));
            Assert.That(Shader("MogulShadowSoft"), Is.EqualTo(MogulLight.ShadowSoft).Within(1e-6f));
            Assert.That(Shader("MogulFarFrom"), Is.EqualTo(MogulLight.FarFrom).Within(1e-6f));
            Assert.That(Shader("MogulFarTo"), Is.EqualTo(MogulLight.FarTo).Within(1e-6f));
            Assert.That(Shader("MogulAspect"), Is.EqualTo(MogulRelief.Aspect).Within(1e-6f));
            Assert.That(text, Does.Not.Contain("MogulParallaxFrom").And.Not.Contain("MogulParallaxTo"), "one parallax rule (owner 2026-11-28)");
            Assert.That(Shader("MogulParallaxStepsMin"), Is.EqualTo(MogulLight.ParallaxStepsMin));
            Assert.That(Shader("MogulParallaxStepsMax"), Is.EqualTo(MogulLight.ParallaxStepsMax));
            Assert.That(Shader("MogulNeighbour"), Is.EqualTo(MogulRelief.Neighbour).Within(1e-4f));
            // Plan v11: the edge rule and the parallax's reach.
            Assert.That(Shader("MogulParallaxPixels"), Is.EqualTo(MogulLight.ParallaxPixels).Within(1e-6f));
            Assert.That(Shader("MogulEdgeStrip"), Is.EqualTo(MogulLight.EdgeStrip).Within(1e-6f));
            Assert.That(Shader("MogulEdgeLow"), Is.EqualTo(MogulLight.EdgeLow).Within(1e-6f));
            Assert.That(Shader("MogulFitSoft"), Is.EqualTo(MogulLight.FitSoft).Within(1e-6f));
            var across = Regex.Match(text, @"\bMogulFitAcross\s*=\s*([0-9.\s*]+);");
            Assert.That(across.Success, Is.True, "Moguls.hlsl declares MogulFitAcross");
            float product = 1;
            foreach (var v in across.Groups[1].Value.Split('*')) product *= float.Parse(v.Trim(), CultureInfo.InvariantCulture);
            Assert.That(product * 5, Is.EqualTo(MogulLight.FitRadius(5, 1)).Within(1e-3f), "a mogul's footprint across, the C# one's");
            Assert.That(text, Does.Contain($"float4(0.04, 0.10, 0.20, 0.42)"), "the far ratios");
            Assert.That(MogulRelief.FarRatios, Is.EqualTo(new[] { 0.04f, 0.10f, 0.20f, 0.42f }));
            // P1: the steepest field's ratio (rows a turn apart) stays inside the far table.
            Assert.That(MogulLight.FullHeight(1f) / (float)TrailSurface.MogulRowSpacing(1.0), Is.LessThanOrEqualTo(MogulRelief.FarRatios[3]));
            Assert.That(text, Does.Contain("TEXTURE2D(_MogulBirth)"), "the births");
            string terrain = File.ReadAllText(Path.Combine(Application.dataPath, "MountainPlanner/Art/Shaders/MountainTerrain.shader"));
            Assert.That(terrain, Does.Contain("#include \"Moguls.hlsl\""));
            Assert.That(terrain, Does.Contain("[branch] if (nearW > 0.001)").And.Contain("[branch] if (nearW < 0.999)"), "near and far read only what they use (P4)");
            Assert.That(terrain, Does.Contain("MogulShadowSoftAt(shadeRatio, perPixel)"), "the shade edge softens with distance (P3)");
            Assert.That(terrain, Does.Contain("#pragma multi_compile_fragment _ SNOW_MOGULS").And.Contain("#if defined(SNOW_MOGULS)"), "the moguls compiled in only while there are moguls (plan v10 L4)");
            Assert.That(terrain + text, Does.Not.Contain("MogulTrough"), "no other shade on the troughs (owner 2026-11-27, batch 5)");
            Assert.That(terrain, Does.Contain("MogulBorn(amountAtCentre, own.r)"), "each mogul grows from its birth (MR6), by the amount at its centre (plan v11)");
            Assert.That(terrain, Does.Contain("MogulHeightMetres(amountAtCentre, ribbon.pitch)"), "the height by the ribbon's pitch along the trail (MR2, plan v11 R5)");
            // Plan v11 (owner 2026-11-27): each mogul whole, from the snow map at its own centre, kept or dropped whole by its
            // centre's distance to the painted edge; nothing of it follows the camera.
            Assert.That(terrain, Does.Contain("FineMogulsAt(i.positionWS.xz + toCentre"), "the amount at the mogul's centre (R1)");
            Assert.That(terrain, Does.Contain("TrailRibbonHoldEdgeAt(i.positionWS.xz + toCentre)"), "the edge and the hold read at its centre (R2)");
            Assert.That(terrain, Does.Contain("MogulFit(edgeAtCentre, S, own.a)"), "kept only where it fits (R2)");
            Assert.That(terrain, Does.Contain("snowLook.moguls / max(snowLook.owned"), "the owned cells' own amount, not darkened at a field's edge (R1)");
            Assert.That(terrain, Does.Contain("mogulWide = HeightGradient(i.uv);").And.Contain("float3 nWide = normalize("), "the frame from the heightmap, not the mesh's level of detail (R5)");
            Assert.That(terrain, Does.Contain("normalSmooth = normalize(snowIn.normalSmooth - mogulTilt)"), "the shine breaks over the moguls (R6)");
            Assert.That(terrain, Does.Contain("smoothstep(0.5, MogulParallaxPixels, shiftPixels)"), "parallax by its shift on screen, not the eye's distance (R7)");
            Assert.That(terrain, Does.Contain("float2(ribbon.lanes, ribbon.rows) / MogulTileMoguls"), "the ribbon's lanes and rows lay the tile (MR8)");
            Assert.That(terrain, Does.Contain("+ ribbon.tileShift"), "each trail starts the tile at its own place (MR4)");
            // Plan v12 (owner 2026-11-28: "we are probably being waaaay too heavy ... can we not just grab slope about the
            // centerline rather than complex derivatives?"): the directions come from the ribbon's own four points, all of it
            // inside the branch; the ribbon is its own table and the trails' points are as they were before the moguls.
            Assert.That(terrain, Does.Contain("TrailRibbonAt(i.positionWS.xz, ribbon)").And.Contain("[branch] if (laid && ribbon.whole > 0.5)"), "the ribbon read inside the branch");
            Assert.That(terrain, Does.Not.Contain("ddx(mogulUV)").And.Not.Contain("ddx(trailRows)").And.Not.Contain("TrailEdgeHoldAt"), "no screen derivatives of the ribbon (W3)");
            Assert.That(terrain, Does.Contain("struct TrailPoint { uint footChange; uint gradedAcross; float offset; };"), "the trails' own points, 12 bytes (W2)");
            Assert.That(terrain, Does.Contain("struct TrailRibbonPoint { float rows; float lanes; uint packed; uint seed; };"), "the ribbon's points, 16 bytes");
            Assert.That(terrain, Does.Contain("float4 TrailAt(float2 xz, out float offset)"), "the trail's read as before the moguls");
            Assert.That(terrain, Does.Contain($"at = slot * {TrailSurfaceMap.RibbonPageSide * TrailSurfaceMap.RibbonPageSide} + i.y * {TrailSurfaceMap.RibbonPageSide} + i.x;"), "the ribbon's page");
            Assert.That(terrain, Does.Contain("return float4((v & 255u) / 255.0, ((v >> 8) & 255u) * 0.125, 2 + ((v >> 16) & 255u) / 32.0, (v >> 24) / 200.0);"), "the ribbon's packed numbers");
            Assert.That(TrailSurface.RibbonEdgeUnit, Is.EqualTo(0.125f));
            Assert.That(TrailSurface.RibbonSpacingFrom, Is.EqualTo(2f));
            Assert.That(TrailSurface.RibbonSpacingUnit, Is.EqualTo(1 / 32f));
            Assert.That(TrailSurface.RibbonPitchUnit, Is.EqualTo(1 / 200f));
            Assert.That(terrain, Does.Contain("<= 1.75 && max(max(lanesOff.x, lanesOff.y), lanesOff.z) <= 1.75"), "one ribbon over a cell");
            Assert.That(TrailSurface.RibbonBreak, Is.EqualTo(1.75f));
            Assert.That(terrain, Does.Contain("tanSun - _MogulParams.w * ratioBorn < MogulShadowSoftAt(ratioBorn, perPixel)"), "the shade's reads only where a mogul can cast any (W6)");
            Assert.That(terrain, Does.Contain("[branch] if (mogulHasWide) gWide = mogulWide; else"), "the wide slope looked up once (W7)");
            Assert.That(terrain, Does.Contain("cordSun * mogulSun"), "the moguls' shade is on the direct sun");
            Assert.That(terrain, Does.Contain("mogulSun = CorduroyUnderCloud(mogulSun"), "and goes under a closed deck (flat light)");
            Assert.That(terrain, Does.Contain("float mogulsPerPixel").Or.Contain("footprint / S"), "the far tone by moguls a pixel");
            // The C# height table read as the shader's loop does.
            for (float p = 0; p < 1.3f; p += 0.01f)
            {
                float want = MogulLight.FullHeight(p), h = MogulLight.Heights[6];
                for (int i = 6; i >= 1; i--)
                    if (p < MogulLight.HeightPitches[i])
                        h = Mathf.Lerp(MogulLight.Heights[i - 1], MogulLight.Heights[i], Mathf.Clamp01((p - MogulLight.HeightPitches[i - 1]) / (MogulLight.HeightPitches[i] - MogulLight.HeightPitches[i - 1])));
                Assert.That(h, Is.EqualTo(want).Within(1e-5f), $"the shader's height at {p:F2}");
            }
        }

        [Test]
        public void EachTexelKnowsItsMogulsCentre()
        {
            // Plan v11 M2 (owner 2026-11-27: the moguls "integral to the snow map"): each texel holds the step to its mogul's
            // centre, so a pixel reads the amount, the edge and the hold there and every pixel of one mogul agrees. Steps wrap
            // across the tile.
            int n = MogulRelief.ReliefSize;
            var h = MogulRelief.Bake(n, out var births, out var centres);
            var moguls = MogulRelief.Layout();
            float perUnit = n / (float)MogulRelief.Moguls;
            float Wrap(float d) => d - MogulRelief.Moguls * Mathf.Round(d / MogulRelief.Moguls);
            float crestWorst = 0, innerWorst = 0, innerSum = 0;
            int inner = 0, wrapped = 0;
            foreach (var g in moguls)
            {
                float rd = MogulRelief.Radius * MogulRelief.Neighbour * g.Size;
                int ci = Mathf.FloorToInt(g.A * perUnit), cj = Mathf.FloorToInt(g.B * perUnit);
                int reach = Mathf.CeilToInt(rd * perUnit / MogulRelief.Aspect) + 1;
                for (int dj = -reach; dj <= reach; dj++)
                    for (int di = -reach; di <= reach; di++)
                    {
                        int i = ((ci + di) % n + n) % n, j = ((cj + dj) % n + n) % n;
                        float a = Wrap((ci + di + 0.5f) / perUnit - g.A), b = Wrap((cj + dj + 0.5f) / perUnit - g.B);
                        float u = a * MogulRelief.Aspect, v = b * (b > 0 ? MogulRelief.Downhill : MogulRelief.Uphill);
                        float q = u * u / (rd * rd * MogulRelief.Stretch * MogulRelief.Stretch) + v * v / (rd * rd);
                        if (q >= 0.25f) continue;   // the inner half of the bump: where its own pixels are
                        int p = j * n + i;
                        // The error on the ground, in rows (S): across, lanes are Aspect rows.
                        float ea = (a + centres[3 * p]) * MogulRelief.Aspect, eb = b + centres[3 * p + 1];
                        float err = Mathf.Sqrt(ea * ea + eb * eb);
                        if (q < 0.01f) crestWorst = Mathf.Max(crestWorst, err);
                        innerWorst = Mathf.Max(innerWorst, err); innerSum += err; inner++;
                        if (ci + di < 0 || ci + di >= n || cj + dj < 0 || cj + dj >= n) wrapped++;
                    }
            }
            Say($"[centres] the step to the centre misses it by at most {crestWorst:F3} S at the crests and {innerWorst:F3} S " +
                $"(mean {innerSum / inner:F3}) over the bumps' inner halves ({inner} texels, {wrapped} across the tile's wrap)");
            Assert.That(wrapped, Is.GreaterThan(0), "moguls across the wrap are checked");
            Assert.That(crestWorst, Is.LessThan(0.02f), "at the crest, its own centre");
            // Measured 2026-11-27: 0.005 S (the births' wide weights, first used, missed by 0.45 S). S is 3.5-6 m, so 0.02 S is
            // well inside the 0.25 m TrailSurfaceTests.TS7 takes for one mogul's pixels.
            Assert.That(innerWorst, Is.LessThan(0.02f), "over its inner half, its own centre");
            foreach (float s in centres) Assert.That(float.IsNaN(s), Is.False);
            for (int p = 0; p < n * n; p++) Assert.That(centres[3 * p + 2], Is.InRange(1 - MogulRelief.JitterWidth, 1 + MogulRelief.JitterWidth), "the width");
            Assert.That(MogulRelief.Bake(n, out _, out var again), Is.EqualTo(h));
            Assert.That(again, Is.EqualTo(centres), "the same every time");
        }

        [Test]
        public void AMogulIsKeptWholeOnlyWhereItFits()
        {
            // Plan v11 (owner 2026-11-27: "clip every mogul that isn't able to fully fit"): none where its footprint and the
            // 1 m strip don't fit, at least EdgeLow (60 %) once they do, full a spacing further in, and never back down.
            foreach (float S in new[] { 3.5f, 4.5f, 6f })
                foreach (float size in new[] { 0.94f, 1f, 1.06f })
                {
                    float need = MogulLight.FitRadius(S, size) + MogulLight.EdgeStrip;
                    Assert.That(MogulLight.Fit(need - MogulLight.FitSoft, S, size), Is.EqualTo(0f), $"S {S}: it doesn't fit");
                    Assert.That(MogulLight.Fit(0, S, size), Is.EqualTo(0f));
                    Assert.That(MogulLight.Fit(need + MogulLight.FitSoft, S, size), Is.GreaterThanOrEqualTo(MogulLight.EdgeLow), $"S {S}: it fits");
                    Assert.That(MogulLight.Fit(need + MogulLight.FitSoft, S, size), Is.LessThan(0.75f), "the last ones low");
                    Assert.That(MogulLight.Fit(need + MogulRelief.Neighbour * S + 0.01f, S, size), Is.EqualTo(1f).Within(1e-5f), "full a spacing in");
                    float last = 0;
                    for (float e = 0; e < 20; e += 0.05f)
                    {
                        float f = MogulLight.Fit(e, S, size);
                        Assert.That(f, Is.GreaterThanOrEqualTo(last - 1e-6f), "never back down");
                        last = f;
                    }
                    Assert.That(need, Is.InRange(2.5f, 6f), $"S {S}: the footprint and strip (m)");
                }
            Say($"[fit] a mogul needs {MogulLight.FitRadius(3.5f, 1) + MogulLight.EdgeStrip:F2}-{MogulLight.FitRadius(6f, 1) + MogulLight.EdgeStrip:F2} m to the edge at its centre (S 3.5-6 m)");
        }

        [Test]
        public void TheTileWrapsAndIsTheSameEveryTime()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var h = MogulRelief.BakeHeights(MogulRelief.ReliefSize);
            double heights = clock.Elapsed.TotalMilliseconds;
            var hz = MogulRelief.BakeHorizons(h, MogulRelief.ReliefSize, MogulRelief.HorizonSize);
            double horizons = clock.Elapsed.TotalMilliseconds - heights;
            MogulRelief.BakeFar(h, MogulRelief.ReliefSize, hz, MogulRelief.HorizonSize);
            double far = clock.Elapsed.TotalMilliseconds - heights - horizons;
            Say($"[moguls] the bake: heights {heights:F0} ms, horizons {horizons:F0} ms, far table {far:F0} ms");
            Assert.That(MogulRelief.BakeHeights(MogulRelief.ReliefSize), Is.EqualTo(h), "baked the same every time");
            // The horizons and the far table bake on worker threads (each writes only its own rows): the same bytes every start.
            var hz2 = MogulRelief.BakeHorizons(h, MogulRelief.ReliefSize, MogulRelief.HorizonSize);
            Assert.That(hz2, Is.EqualTo(hz), "the horizons the same every time");
            Assert.That(MogulRelief.BakeFar(h, MogulRelief.ReliefSize, hz2, MogulRelief.HorizonSize),
                        Is.EqualTo(MogulRelief.BakeFar(h, MogulRelief.ReliefSize, hz, MogulRelief.HorizonSize)), "the far table the same every time");
            int n = MogulRelief.ReliefSize;
            float inside = 0, seam = 0;
            for (int j = 0; j < n; j++)
                for (int i = 0; i + 1 < n; i++)
                {
                    inside = Mathf.Max(inside, Mathf.Abs(h[j * n + i + 1] - h[j * n + i]), Mathf.Abs(h[(i + 1) * n + j] - h[i * n + j]));
                }
            for (int k = 0; k < n; k++)
                seam = Mathf.Max(seam, Mathf.Abs(h[k * n] - h[k * n + n - 1]), Mathf.Abs(h[k] - h[(n - 1) * n + k]));
            Say($"[moguls] the largest step between texels: inside {inside:F4}, across the tile's seams {seam:F4}");
            Assert.That(seam, Is.LessThanOrEqualTo(inside), "no seam where the tile wraps");
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var v in h) { lo = Mathf.Min(lo, v); hi = Mathf.Max(hi, v); }
            Say($"[moguls] heights {lo:F3}-{hi:F3} (1 the median crest)");
            Assert.That(lo, Is.EqualTo(0f).Within(1e-6f));
            Assert.That(hi, Is.InRange(1.05f, 1.5f), "the tallest a little above the median crest");
        }

        [Test]
        public void ThereAreAMogulEverySecondRowOfEachLaneAtTheirSizeForThePitch()
        {
            // R20: sizes on the ground. The crests (each the highest point within 0.4 of a lane, above a quarter of the
            // tile's range) number 16 lanes × 8 (a mogul every second row of each lane, O-MR3); on the ground, plan v9 decision 2.
            var h = MogulRelief.Heights;
            int n = MogulRelief.ReliefSize, reach = (int)(0.4f * n / MogulRelief.Moguls);
            int crests = 0;
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    float v = h[j * n + i];
                    if (v < 0.25f) continue;
                    bool top = true;
                    for (int dj = -reach; dj <= reach && top; dj++)
                        for (int di = -reach; di <= reach && top; di++)
                        {
                            if ((di == 0 && dj == 0) || di * di + dj * dj > reach * reach) continue;
                            float o = h[((j + dj) % n + n) % n * n + ((i + di) % n + n) % n];
                            if (o > v || (o == v && (dj < 0 || (dj == 0 && di < 0)))) top = false;
                        }
                    if (top) crests++;
                }
            string Size(float p) => $"{p:P0}: {TrailSurface.MogulSpacing(p):F2} m apart, a turn every {TrailSurface.MogulRowSpacing(p):F2} m, {MogulLight.FullHeight(p):F2} m tall";
            Say($"[moguls] {crests} crests in the tile; on the ground {Size(0.2f)}; {Size(0.25f)}; {Size(0.35f)}; {Size(0.45f)}; {Size(0.6f)}; {Size(0.8f)}; {Size(1f)}");
            Assert.That(crests, Is.EqualTo(MogulRelief.Moguls * MogulRelief.Moguls / 2), "16 lanes x 8 moguls, none merged or missing");
            Assert.That(MogulLight.FullHeight(0.1f), Is.Zero, "no moguls drawn on gentle ground (MR1)");
            Assert.That(MogulLight.FullHeight(0.2f), Is.Zero);
            Assert.That(MogulLight.FullHeight(0.25f), Is.EqualTo(0.2f).Within(1e-6f), "0.2 m at 25 %");
            Assert.That(MogulLight.FullHeight(0.45f), Is.EqualTo(0.65f).Within(1e-6f));
            Assert.That(MogulLight.FullHeight(0.8f), Is.EqualTo(1.15f).Within(1e-6f));
            Assert.That(MogulLight.FullHeight(1.5f), Is.EqualTo(1.25f).Within(1e-6f));
            for (float p = 0; p < 1.5f; p += 0.01f) Assert.That(MogulLight.FullHeight(p + 0.01f), Is.GreaterThanOrEqualTo(MogulLight.FullHeight(p)), "taller as it steepens");
            Assert.That(MogulLight.HeightMetres(0.1f, 0.5f) / MogulLight.HeightMetres(1, 0.5f), Is.GreaterThan(0.3f), "a young field shows");
        }

        [Test]
        public void TheTileIsRegularWithALittleVariationAndTheMogulsRound()
        {
            // O-MR2, O-MR3 (owner 2026-11-27: a pattern from the skiers' turns, "a bit of variability to prevent it from being
            // too perfect looking"): every 8 × 8 window (every second lane and row, so the stagger lines up) against every
            // other: the mean height difference is a little above none (each mogul its own, plan v10 batch 3's option 3 with
            // its patches and bend: 0.10) and well under plan v9's loose tile (0.21, which the owner found "fractal").
            var h = MogulRelief.Heights;
            int n = MogulRelief.ReliefSize, per = n / MogulRelief.Moguls, step = per / 4, side = 8 * per;
            float Diff(int a0, int b0, int a1, int b1)
            {
                double s = 0;
                int c = 0;
                for (int j = 0; j < side; j += step)
                    for (int i = 0; i < side; i += step)
                    {
                        s += Mathf.Abs(h[(b0 + j) % n * n + (a0 + i) % n] - h[(b1 + j) % n * n + (a1 + i) % n]);
                        c++;
                    }
                return (float)(s / c);
            }
            float least = float.MaxValue;
            for (int b0 = 0; b0 < MogulRelief.Moguls; b0 += 2)
                for (int a0 = 0; a0 < MogulRelief.Moguls; a0 += 2)
                    for (int b1 = 0; b1 < MogulRelief.Moguls; b1 += 2)
                        for (int a1 = 0; a1 < MogulRelief.Moguls; a1 += 2)
                        {
                            if (a0 == a1 && b0 == b1) continue;
                            least = Mathf.Min(least, Diff(a0 * per, b0 * per, a1 * per, b1 * per));
                        }
            // The moguls' slopes on the ground: round (about as steep across as down; a little longer across).
            double across = 0, down = 0;
            for (int j = 0; j < n; j += 2)
                for (int i = 0; i < n; i += 2)
                {
                    across += Mathf.Abs(h[j * n + (i + 1) % n] - h[j * n + (i + n - 1) % n]) * per / 2 / MogulRelief.Aspect;
                    down += Mathf.Abs(h[(j + 1) % n * n + i] - h[(j + n - 1) % n * n + i]) * per / 2;
                }
            Say($"[moguls] the closest two 8 x 8 windows differ by {least:F3} on average; slopes on the ground across {across / down:F2} of down");
            Assert.That(least, Is.InRange(0.01f, 0.15f), "a little variation, not a loose field");
            Assert.That(across / down, Is.InRange(0.7, 1.05), "round");
        }

        [Test]
        public void TheSaddlesAreSoftPillowsNeverButtes()
        {
            // Plan v10 batch 1 (owner 2026-11-27: the deep troughs "look like buttes instead of soft pillows"): between each mogul
            // and its diagonal neighbour a lane across and a row down, the saddle (their midpoint) stands about a quarter of the
            // median crest above the deepest trough, from the domes alone; and the heights vary mogul to mogul (batch 3).
            var h = MogulRelief.Heights;
            var moguls = MogulRelief.Layout();
            int n = MogulRelief.ReliefSize, lanes = MogulRelief.Moguls, per = lanes / 2;
            var saddles = new float[moguls.Length];
            var crests = new float[moguls.Length];
            for (int k = 0; k < lanes; k++)
                for (int m = 0; m < per; m++)
                {
                    var g = moguls[k * per + m];
                    // lane k + 1's mogul one row down: odd lanes sit at rows 0.5 + 2m, even at 1.5 + 2m
                    int k1 = (k + 1) % lanes, m1 = (k & 1) == 0 ? (m + 1) % per : m;
                    var o = moguls[k1 * per + m1];
                    float da = o.A - g.A, db = o.B - g.B;
                    da -= lanes * Mathf.Round(da / lanes); db -= lanes * Mathf.Round(db / lanes);
                    saddles[k * per + m] = MogulRelief.HeightAt(h, n, g.A + da / 2, g.B + db / 2);
                    crests[k * per + m] = MogulRelief.HeightAt(h, n, g.A, g.B);
                }
            System.Array.Sort(saddles); System.Array.Sort(crests);
            float saddle = saddles[saddles.Length / 2], low = crests[crests.Length / 20], high = crests[crests.Length - 1 - crests.Length / 20];
            Say($"[moguls] the saddles between diagonal neighbours: median {saddle:P0} of the median crest ({saddles[0]:F2}-{saddles[saddles.Length - 1]:F2}); crests 5-95 % {low:F2}-{high:F2}");
            Assert.That(saddle, Is.InRange(0.15f, 0.35f), "soft saddles, neither carved nor merged");
            Assert.That(high - low, Is.InRange(0.15f, 0.6f), "different sizes mogul to mogul");
        }

        [Test]
        public void EachMogulHasItsBirthAndAYoungFieldIsAFew()
        {
            // MR6: births spread from 0 to BirthLast, so a young field is its first-born moguls and a grown one all of them.
            var moguls = MogulRelief.Layout();
            float lo = 1, hi = 0, sum = 0;
            foreach (var g in moguls) { lo = Mathf.Min(lo, g.Birth); hi = Mathf.Max(hi, g.Birth); sum += g.Birth; }
            int Grown(float amount) { int c = 0; foreach (var g in moguls) if (MogulLight.Born(amount, g.Birth) > 0.5f) c++; return c; }
            Say($"[moguls] births {lo:F2}-{hi:F2} (mean {sum / moguls.Length:F2}); grown at amounts 0.05, 0.1, 0.2, 0.5, 0.9: " +
                $"{Grown(0.05f)}, {Grown(0.1f)}, {Grown(0.2f)}, {Grown(0.5f)}, {Grown(0.9f)} of {moguls.Length}; born share {MogulLight.BornShare(0.1f):F2}, {MogulLight.BornShare(0.2f):F2}, {MogulLight.BornShare(0.5f):F2}, {MogulLight.BornShare(0.9f):F2}");
            Assert.That(lo, Is.LessThan(0.01f));
            Assert.That(hi, Is.InRange(0.5f, MogulLight.BirthLast));
            Assert.That(Grown(0.1f), Is.InRange(1, moguls.Length / 4), "a young field: a few scattered piles");
            Assert.That(Grown(0.2f), Is.GreaterThan(Grown(0.1f)).And.LessThan(moguls.Length), "filling in");
            Assert.That(Grown(0.9f), Is.EqualTo(moguls.Length), "a grown one: all");
            foreach (var b in MogulRelief.Births) Assert.That(b, Is.InRange(0f, MogulLight.BirthLast));
            // Smooth everywhere, the floor between bumps and a missing mogul's place too (gate run 4: plates where it jumped).
            var births = MogulRelief.Births; int side = (int)Mathf.Sqrt(births.Length); float step = 0;
            for (int j = 0; j < side; j++)
                for (int i = 0; i < side; i++)
                    step = Mathf.Max(step, Mathf.Max(Mathf.Abs(births[j * side + i] - births[j * side + (i + 1) % side]),
                                                     Mathf.Abs(births[j * side + i] - births[(j + 1) % side * side + i])));
            Say($"[moguls] the largest step in births between texels: {step:F3}");
            Assert.That(step, Is.LessThan(0.08f), "births change smoothly");   // 0.06: a mogul fades in over about half a metre
            foreach (float a in new[] { 0.1f, 0.2f, 0.5f })
                Assert.That(Mathf.Abs(MogulLight.BornShare(a) - Grown(a) / (float)moguls.Length), Is.LessThan(0.1f), $"the far look's share is the tile's at {a}");
        }

        [Test]
        public void TheHorizonsAreATrueMarchs()
        {
            var h = MogulRelief.Heights;
            var hz = MogulRelief.Horizons;
            int n = MogulRelief.ReliefSize, m = MogulRelief.HorizonSize;
            float worst = 0;
            for (int s = 0; s < 200; s++)
            {
                int texel = (s * 7919) % (m * m), d = s % MogulRelief.Directions;
                float a = (texel % m + 0.5f) * MogulRelief.Moguls / m, b = (texel / m + 0.5f) * MogulRelief.Moguls / m;
                float h0 = MogulRelief.HeightAt(h, n, a, b), best = 0;
                var dir = MogulRelief.ToTile(MogulRelief.Direction(d));
                for (int k = 1; k <= 300; k++)
                {
                    float t = MogulRelief.HorizonReach * k / 300;
                    best = Mathf.Max(best, (MogulRelief.HeightAt(h, n, a + dir.x * t, b + dir.y * t) - h0) / t);
                }
                worst = Mathf.Max(worst, Mathf.Abs(best - hz[texel * MogulRelief.Directions + d]));
            }
            // In the shader the tangent is this × H ÷ S (at most about 0.3): 0.1 is under 2° of sun.
            Say($"[moguls] the baked horizons against a fine march: within {worst:F3} (unit height)");
            Assert.That(worst, Is.LessThan(0.1f));
        }

        [Test]
        public void AFieldShowsMoreLightAndShadeAsTheSunLowers()
        {
            // A full field on a steep pitch (1.15 m tall, a turn every 3.34 m), the sun down the fall line. What reads in mogul photos
            // is the light and shade between faces, not a darker tone: the share of the field under half of flat snow's sun
            // light (faces turned away and the bumps' own shade) grows as the sun lowers, and the field's mean stays near
            // flat snow's (a Lambert surface's mean light is about the flat's while little of it is in shade).
            var h = MogulRelief.Heights;
            var hz = MogulRelief.Horizons;
            int n = MogulRelief.ReliefSize, m = MogulRelief.HorizonSize;
            float ratio = MogulLight.FullHeight(0.8f) / (float)TrailSurface.MogulRowSpacing(0.8), down = Mathf.PI / 2;
            (float dark, float cast, float mean) Field(float elevationDeg)
            {
                float e = elevationDeg * Mathf.Deg2Rad, tanE = Mathf.Tan(e);
                var L = new Vector3(Mathf.Cos(e) * Mathf.Cos(down), Mathf.Cos(e) * Mathf.Sin(down), Mathf.Sin(e));
                float dark = 0, cast = 0, sum = 0;
                int count = 0;
                for (int j = 0; j < m; j += 2)
                    for (int i = 0; i < m; i += 2)
                    {
                        int x = i * n / m, y = j * n / m;
                        float perUnit = n / (float)MogulRelief.Moguls;
                        float ha = (h[y * n + (x + 1) % n] - h[y * n + (x + n - 1) % n]) * perUnit / 2;
                        float hb = (h[(y + 1) % n * n + x] - h[(y + n - 1) % n * n + x]) * perUnit / 2;
                        var nrm = MogulRelief.Normal(ha, hb, ratio);
                        float shade = MogulLight.SunShadow(tanE, MogulRelief.HorizonToward(hz, j * m + i, down), ratio);
                        float lit = Mathf.Max(0, Vector3.Dot(nrm, L)) * shade / Mathf.Sin(e);
                        if (lit < 0.5f) dark++;
                        if (shade < 0.5f) cast++;
                        sum += lit;
                        count++;
                    }
                return (dark / count, cast / count, sum / count);
            }
            var f10 = Field(10); var f25 = Field(25); var f50 = Field(50);
            Say($"[moguls] a full steep field under half of flat snow's sun: 10° {f10.dark:P0} (cast shade {f10.cast:P0}), 25° {f25.dark:P0} ({f25.cast:P0}), 50° {f50.dark:P0} ({f50.cast:P0}); mean light {f10.mean:F2}, {f25.mean:F2}, {f50.mean:F2}");
            Assert.That(f10.dark, Is.GreaterThan(f25.dark), "more of it dark in a lower sun");
            Assert.That(f25.dark, Is.GreaterThan(f50.dark));
            Assert.That(f25.dark, Is.GreaterThan(0.1f), "a 25° sun leaves a clear share of it in shade");
            Assert.That(f10.cast, Is.GreaterThan(f25.cast), "the bumps cast more shade in a lower sun");
            Assert.That(f50.mean, Is.InRange(0.88f, 1.02f), "its mean light near flat snow's in a high sun");
            // The far table is that mean (at the baked ratios): never above a face square to the sun, and not far above flat
            // snow's once the sun is 10° up (under a grazing sun flat snow gets almost nothing and a steep field's sunward
            // faces several times that: 1.9 at 1.4° and the steepest ratio, plan v10 P1).
            var far = MogulRelief.Far;
            for (int k = 0; k < far.Length; k++)
            {
                float el = ((k / 4) % MogulRelief.FarElevations + 0.5f) / MogulRelief.FarElevations * 90f;
                Assert.That(far[k] * Mathf.Sin(el * Mathf.Deg2Rad), Is.InRange(0f, 1f), "far table entry " + k);
                if (el >= 10) Assert.That(far[k], Is.LessThanOrEqualTo(1.6f), "far table entry " + k);
            }
        }
    }
}
