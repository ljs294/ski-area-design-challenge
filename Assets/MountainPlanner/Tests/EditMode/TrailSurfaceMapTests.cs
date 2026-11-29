using System;
using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Edits;
using MountainPlanner.Domain.Geo;
using MountainPlanner.Presentation.Design;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace MountainPlanner.Tests
{
    /// <summary>
    /// Task 4.01 (TL24): the trail look's pages on the GPU are the CPU fields, point for point (each page's own tile and its
    /// east and south neighbours' first column and row), after a whole build and after a change that sends only some
    /// pages; the page table finds every page; and the terrain shader that reads them compiles.
    /// </summary>
    public sealed class TrailSurfaceMapTests
    {
        const double West = 500_000.25, North = 4_200_000.75;
        static readonly EditLattice Lattice = new EditLattice(West, North);
        static readonly EarthworkSite Site = new EarthworkSite(Lattice, West + 3000, North - 2000);

        sealed class Rolling : IHeightSource
        {
            public double At(double x, double y)
            {
                double s = North - y;
                return 2600 - 0.3 * s + 0.2 * (x - West) + 3 * Math.Sin(s * 0.02) + 0.6 * Math.Sin(x * 0.09) * Math.Cos(y * 0.05);
            }
        }

        static readonly IHeightSource Ground = new Rolling();

        static PointMm M(double x, double y) => PointMm.FromMetres(x, y);

        static TrailShape Strip(int widthFt, params (double x, double y)[] pts) =>
            TrailShape.FromStrokes(null, new[] { new Stroke(DesignUnits.FeetToMm(widthFt), false, pts.Select(p => M(p.x, p.y)).ToArray()) });

        static void Commit(DesignHistory h, DesignEarthwork work, DesignCommand cmd)
        {
            var after = cmd.Apply(h.Document);
            Assert.That(after.Accepted, Is.True, after.ToString());
            var rebuilt = work.Rebuild(after.Document, h.Terrain);
            Assert.That(h.Submit(cmd, rebuilt.Edits).Accepted, Is.True);
            work.Accept(rebuilt);
        }

        static TrailId Add(DesignHistory h, DesignEarthwork work, TrailShape shape, PointMm head, PointMm tail, bool graded)
        {
            Commit(h, work, new AddTrail(h.Revision, "Run " + (h.Document.Trails.Count + 1), graded ? TrailSettings.GradedRun : TrailSettings.NaturalRun,
                                         shape, head, tail, WorkStage.Built, MountainPlanner.Domain.Measure.SlopeBands.Band.Blue));
            return h.Document.Trails.First(t => t.Shape.Equals(shape)).Id;
        }

        TrailSurfaceMap _map;

        [TearDown]
        public void Release() => _map?.Dispose();

        [Test]
        public void TheTerrainShaderCompiles()
        {
            var shader = Shader.Find("MountainPlanner/Terrain");
            Assert.That(shader, Is.Not.Null, "the terrain shader");
            var errors = ShaderUtil.GetShaderMessages(shader).Where(m => m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error).ToList();
            Assert.That(errors.Select(e => $"{e.message} ({e.file}:{e.line})"), Is.Empty);
            Assert.That(ShaderUtil.ShaderHasError(shader), Is.False);
        }

        /// <summary>
        /// Task 4.07 PR A3 round 3 repair: the snow shell's variant, compiled on purpose. <see cref="TheTerrainShaderCompiles"/>
        /// only reads the messages of variants the editor happened to compile, and nothing compiled this one: in the built
        /// game its fragment program failed ("Unrecognized sampler 'sampler_control0'": the shell uses no _Control0, whose
        /// sampler _Control1 borrowed), so the shell drew nothing and the snow never stood on the ground (owner, 2026-11-17).
        /// </summary>
        [Test]
        public void TheSnowShellVariantsCompile()
        {
            var shader = Shader.Find("MountainPlanner/Terrain");
            Assert.That(shader, Is.Not.Null, "the terrain shader");
            var sub = ShaderUtil.GetShaderData(shader).GetSubshader(0);
            var sets = new[]
            {
                new[] { "_SNOW_SHELL" },
                new[] { "_SNOW_SHELL", "INSTANCING_ON" },
                new[] { "_SNOW_SHELL", "INSTANCING_ON", "_MAIN_LIGHT_SHADOWS_CASCADE", "WX_AIR", "SNOW_SPARKLE" },
                new[] { "INSTANCING_ON" },
                // Task 4.08 B2a (plan v12): the moguls' variant, which only a resort with moguls compiles otherwise.
                new[] { "_SNOW_SHELL", "SNOW_MOGULS" },
                new[] { "_SNOW_SHELL", "INSTANCING_ON", "_MAIN_LIGHT_SHADOWS_CASCADE", "_SHADOWS_SOFT", "SNOW_SPARKLE", "SNOW_MOGULS" },
                new[] { "INSTANCING_ON", "SNOW_MOGULS" },
            };
            var failures = new System.Collections.Generic.List<string>();
            for (int p = 0; p < sub.PassCount; p++)
            {
                var pass = sub.GetPass(p);
                foreach (var keywords in sets)
                    foreach (var stage in new[] { UnityEditor.Rendering.ShaderType.Vertex, UnityEditor.Rendering.ShaderType.Fragment })
                    {
                        var result = pass.CompileVariant(stage, keywords, UnityEditor.Rendering.ShaderCompilerPlatform.D3D, BuildTarget.StandaloneWindows64);
                        var errors = result.Messages.Where(m => m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error).Select(m => m.message).ToList();
                        if (!result.Success || errors.Count > 0)
                            failures.Add($"{pass.Name} {stage} [{string.Join(" ", keywords)}]: {string.Join("; ", errors)}");
                    }
            }
            Assert.That(failures, Is.Empty);
        }

        [Test]
        public void ThePagesOnTheGpuAreTheFields()
        {
            var h = new DesignHistory(DesignDocument.Empty(5));
            var work = new DesignEarthwork(Ground, Site);
            work.Prime(h.Document, h.Terrain);
            h.Changed += s => work.Follow(s.Document, s.Terrain);
            var near = Add(h, work, Strip(100, (0, 0), (10, -300)), M(0, 0), M(10, -300), graded: true);
            Add(h, work, Strip(80, (-2600, 200), (-2550, -150)), M(-2600, 200), M(-2550, -150), graded: false);   // past the old 2048 m window
            var frame = new LocalFrame(new AlbersPoint(Site.OriginX, Site.OriginY));
            _map = new TrailSurfaceMap();
            TrailBuild Built(Trail t) => work.DetailOf(t.Id.Value) as TrailBuild;
            Assert.That(_map.Rebuild(h.Document, new EditedHeights(Ground, Lattice, h.Terrain), frame, Built), Is.EqualTo(2));
            Check("built");
            Assert.That(_map.Covers(-2590, 100), Is.True, "the far trail is drawn");
            int pages = _map.PageCount;
            Commit(h, work, new RepaintTrail(h.Revision, near, Strip(140, (0, 0), (25, -300))));
            _map.Rebuild(h.Document, new EditedHeights(Ground, Lattice, h.Terrain), frame, Built);
            Assert.That(_map.LastSplit, Does.Not.Contain($" {_map.PageCount} of {_map.PageCount} pages"), "only some pages sent");
            Check("a repaint");
            Assert.That(pages, Is.GreaterThan(0));
        }

        void Check(string when)
        {
            var surface = _map.Surface;
            Assert.That(_map.PageCount, Is.EqualTo(surface.Chunks.Count), when + ": a page a tile");
            // Plan v12 (findings W2, W8): the trails' own points are 12 bytes, as before the moguls; the mogul ribbon is its
            // own table of 16-byte points on the 2 m lattice, a page of 33 × 33 at each tile's slot.
            Assert.That(System.Runtime.InteropServices.Marshal.SizeOf<TrailSurfaceMap.Point>(), Is.EqualTo(12));
            Assert.That(System.Runtime.InteropServices.Marshal.SizeOf<TrailSurfaceMap.RibbonPoint>(), Is.EqualTo(16));
            Assert.That(_map.PointsBuffer.stride, Is.EqualTo(12));
            Assert.That(_map.RibbonBuffer.stride, Is.EqualTo(16));
            var points = new TrailSurfaceMap.Point[_map.PointsBuffer.count];
            _map.PointsBuffer.GetData(points);
            var ribbon = new TrailSurfaceMap.RibbonPoint[_map.RibbonBuffer.count];
            _map.RibbonBuffer.GetData(ribbon);
            const int ribbonSide = TrailSurfaceMap.RibbonPageSide;
            int laid = 0;
            var box = _map.TableBox;
            var table = new int[box.Width * box.Height];
            _map.PagesBuffer.GetData(table, 0, 0, table.Length);
            const int side = TrailSurfaceMap.PageSide;
            foreach (var key in surface.Chunks.Keys)
            {
                Assert.That(_map.TrySlot(key, out int slot), Is.True);
                Assert.That(table[(key.Row - box.Row) * box.Width + key.Column - box.Column], Is.EqualTo(slot), $"{when}: the table finds tile {key}");
                for (int j = 0; j < side; j++)
                    for (int i = 0; i < side; i++)
                    {
                        var p = points[slot * side * side + j * side + i];
                        int c = key.FirstColumn + i, r = key.FirstRow + j;
                        var want = new TrailSurfaceMap.Point();
                        if (surface.TryAt(c, r, out var chunk, out int at))
                        {
                            want.FootChange = Mathf.FloatToHalf(chunk.Foot[at]) | (uint)Mathf.FloatToHalf(chunk.Change[at]) << 16;
                            want.GradedAcross = Mathf.FloatToHalf(chunk.Graded[at]) | (uint)Mathf.FloatToHalf(chunk.Across[at]) << 16;
                            want.Offset = chunk.Offset[at];
                        }
                        if (p.FootChange != want.FootChange || p.GradedAcross != want.GradedAcross || p.Offset != want.Offset)
                            Assert.Fail($"{when}: tile {key} point ({i}, {j}) on the GPU isn't the field");
                    }
                for (int j = 0; j < ribbonSide; j++)
                    for (int i = 0; i < ribbonSide; i++)
                    {
                        var p = ribbon[slot * ribbonSide * ribbonSide + j * ribbonSide + i];
                        var want = new TrailSurfaceMap.RibbonPoint();
                        if (surface.TryRibbon(key.FirstColumn + i * TrailSurface.RibbonStep, key.FirstRow + j * TrailSurface.RibbonStep, out var chunk, out int at))
                        {
                            want.Rows = chunk.Rows[at];
                            want.Lanes = chunk.Lanes[at];
                            want.Packed = chunk.Packed[at];
                            want.Seed = chunk.Seed[at];
                        }
                        if (p.Rows != want.Rows || p.Lanes != want.Lanes || p.Packed != want.Packed || p.Seed != want.Seed)
                            Assert.Fail($"{when}: tile {key} ribbon point ({i}, {j}) on the GPU isn't the field");
                        if (p.Seed != 0) laid++;
                    }
            }
            Assert.That(laid, Is.GreaterThan(1000), when + ": the ribbon is laid");
            for (int k = 0; k < table.Length; k++)
            {
                if (table[k] >= 0) continue;
                var key = new EditTileKey(box.Column + k % box.Width, box.Row + k / box.Width);
                Assert.That(surface.Chunks.ContainsKey(key), Is.False, $"{when}: tile {key} has a page");
            }
        }
    }
}
