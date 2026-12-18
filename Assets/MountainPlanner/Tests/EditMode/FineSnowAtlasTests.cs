using System;
using MountainPlanner.Domain.Snow;
using MountainPlanner.Presentation;
using MountainPlanner.Presentation.Guests;
using MountainPlanner.Simulation;
using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace MountainPlanner.Tests
{
    /// <summary>
    /// Task 4.08 PR A: the fine trail snow on the screen. A world with one groomed run and a 26 ft machine made whale painted
    /// on it (<see cref="SimCommandKind.PaintSnow"/>) stages its 8 m and fine tiles as the game's host does; the screen's
    /// <see cref="FineSnowAtlas"/> takes them. The shader's lift (the real Snow.hlsl, through the probe) matches its CPU twin
    /// and stands the whale within a foot of its 26 ft; the page table and states follow the staged tiles; the skiers'
    /// placement job stands on the same surface.
    /// </summary>
    public sealed class FineSnowAtlasTests
    {
        static readonly int ProbeRect = Shader.PropertyToID("_ProbeRect");
        const int Size = 128;
        const float WhaleX = 150, WhaleZ = 0;

        static Rect Ring => new Rect(TrailSnowWorldTests.Origin / 1000f, TrailSnowWorldTests.Origin / 1000f,
                                     TrailSnowWorldTests.W * SurfaceStates.CellMetres, TrailSnowWorldTests.D * SurfaceStates.CellMetres);

        static void Say(string line) { TestContext.Progress.WriteLine(line); TestContext.Out.WriteLine(line); }

        /// <summary>The painted world's snow, staged and drained into a new <see cref="SurfaceStates"/> as the game does.</summary>
        internal static SurfaceStates Painted(out SimWorld world, out TrailSnowLayout layout)
        {
            layout = TrailSnowWorldTests.Layout(TrailSnowWorldTests.Run(11, 150_000, neverGroom: false));
            var w = TrailSnowWorldTests.World(600, layout);
            w.JoinSnow();
            w.ApplyNow(SimCommand.Of(SimCommandKind.PaintSnow, 0, SnowLookSimTests.Pile(w, WhaleX, WhaleZ, 10, 12)));
            Assert.That(w.PaintedCells, Is.GreaterThan(0), "the whale lands on the run");
            world = w;
            var states = new SurfaceStates(Ring);
            // The 8 m field: every tile the worker stages, into the screen's mirror.
            var ring = new TileStagingRing();
            for (int k = 0; k < 400; k++)
            {
                int n = w.StageSnow(ring, true);
                for (long t = ring.Released; t < ring.Written; t++)
                {
                    ring.Read(t, out int x, out int y, out int tw, out int th, out int offset, out ushort[] cells);
                    ring.ReadSurface(t, out int so, out byte[] surface);
                    states.TakeTile(x, y, tw, th, cells, offset, surface, so);
                }
                ring.Release(ring.Written);
                if (n == 0 && k > 4) break;
            }
            // The fine tiles, into the atlas bound to the layout sent.
            var fine = new FineStagingRing(w.FineTiles.Count + 1);
            int staged = 0;
            for (int k = 0; k < 1000 && staged < w.FineTiles.Count; k++) staged += w.StageFine(fine);
            Assert.That(states.Fine.Bind(layout), Is.True, "the layout is the snow map's grid");
            for (long t = 0; t < fine.Written; t++)
            {
                fine.Read(t, out int listed, out int size, out ulong hash, out int offset, out ushort[] depth, out byte[] state);
                states.Fine.Take(listed, size, hash, depth, state, offset);
            }
            fine.Release(fine.Written);
            for (int f = 0; f < 400 && (states.TilesWaiting > 0 || states.Fine.SlotsWaiting > 0); f++) states.Sync();
            states.Sync();
            Assert.That(states.LiftOn, Is.True, "the first full pass switched the lift on");
            Assert.That(states.Fine.SlotsWaiting, Is.Zero, "every fine slot went up");
            return states;
        }

        /// <summary>The probe's pass over a window (local metres: west, south, size).</summary>
        internal static Color[] Draw(int pass, float west, float south, float metres)
        {
            var shader = Shader.Find("Hidden/MountainPlanner/Tests/SnowProbe");
            Assert.That(shader, Is.Not.Null, "the probe shader");
            var material = new Material(shader);
            var rt = RenderTexture.GetTemporary(Size, Size, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var read = new Texture2D(Size, Size, TextureFormat.RGBAFloat, false, true);
            var was = RenderTexture.active;
            try
            {
                material.SetVector(ProbeRect, new Vector4(west, south, metres, metres));
                Graphics.Blit(null, rt, material, pass);
                RenderTexture.active = rt;
                read.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
                read.Apply();
                return read.GetPixels();
            }
            finally
            {
                RenderTexture.active = was;
                RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.DestroyImmediate(read);
                UnityEngine.Object.DestroyImmediate(material);
            }
        }

        [Test]
        public void TheWhaleDrawsWhereTheCursorSaysWithinAFootOfItsHeight()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("needs a graphics device (not -nographics)");
            var states = Painted(out _, out var layout);
            try
            {
                var lift = Draw(2, WhaleX - 24, WhaleZ - 24, 48);
                var where = Draw(3, WhaleX - 24, WhaleZ - 24, 48);
                float worst = 0, worstSlope = 0, top = 0, cpuTop = 0;
                int over = 0;
                var worstAt = Vector4.zero;
                for (int k = 0; k < lift.Length; k++)
                {
                    float x = where[k].r, z = where[k].g;
                    // Task 4.08 PR C-a: the probe draws Snow.hlsl's lift, before the edge and the smoothing (SnowEdgeTests' own).
                    float cpu = SnowCursor.Undrawn(states, Ring, x, z, out _);
                    float e = Mathf.Abs(lift[k].r - cpu) / (1 + cpu);
                    if (e > worst) { worst = e; worstAt = new Vector4(x, z, lift[k].r, cpu); }
                    if (e > 0.01f) over++;
                    top = Mathf.Max(top, lift[k].r);
                    cpuTop = Mathf.Max(cpuTop, cpu);
                    const float h = 0.05f;
                    float sx = (SnowCursor.Undrawn(states, Ring, x + h, z, out _) - SnowCursor.Undrawn(states, Ring, x - h, z, out _)) / (2 * h);
                    float sz = (SnowCursor.Undrawn(states, Ring, x, z + h, out _) - SnowCursor.Undrawn(states, Ring, x, z - h, out _)) / (2 * h);
                    worstSlope = Mathf.Max(worstSlope, Mathf.Max(Mathf.Abs(lift[k].g - sx), Mathf.Abs(lift[k].b - sz)));
                }
                float cap = Pacing.Default.WhaleMaxMm / 1000f;
                Say($"[fine lift] {layout.FineMetres} m cells; whale drawn to {top:F2} m ({top / 0.3048f:F1} ft), CPU {cpuTop:F2} m, cap {cap:F2} m; " +
                    $"GPU against C#: {worst * 100:F2} cm per (1 m + lift), slope {worstSlope:F4}; worst at ({worstAt.x:F2}, {worstAt.y:F2}) GPU {worstAt.z:F3} C# {worstAt.w:F3}; {over} of {lift.Length} pixels over 1 cm");
                Assert.That(top, Is.GreaterThan(cap - 0.3048f), "the 26 ft whale draws within a foot of 26 ft");
                Assert.That(top, Is.LessThanOrEqualTo(cap + 0.6f + 0.05f), "and not over it (the seed's 0.6 m under it)");
                Assert.That(worst, Is.LessThan(0.01f), "the GPU's lift is the cursor's, within 1 cm per metre");
                Assert.That(worstSlope, Is.LessThan(0.02f), "and its slope, within 2 %");
            }
            finally { states.Dispose(); }
        }

        [Test]
        public void ThePagesAndStatesFollowTheStagedTiles()
        {
            var states = Painted(out var world, out var layout);
            try
            {
                var atlas = states.Fine;
                var fine = world.FineSnow;
                Assert.That(atlas.TilesTaken, Is.EqualTo(world.FineTiles.Count), "every tile taken once");
                int per = layout.PerSide, bc = layout.BlockCells, checkedCells = 0;
                float cell = layout.FineMetres;
                for (int b = 0; b < layout.Blocks; b += 7)
                {
                    int c = layout.BlockCell[b];
                    int ci = c % layout.GridWidth, cj = c / layout.GridWidth;
                    for (int q = 0; q < bc; q += 5)
                    {
                        int f = b * bc + q;
                        float x = Ring.xMin + ci * SurfaceStates.CellMetres + (q % per + 0.5f) * cell;
                        float z = Ring.yMin + cj * SurfaceStates.CellMetres + (q / per + 0.5f) * cell;
                        var st = atlas.StateAt(x, z);
                        Assert.That(st.Type, Is.EqualTo(fine.Type[f] & FineStagingRing.TypeMask), "the type under each fine cell");
                        Assert.That(st.Moguls, Is.EqualTo(fine.Moguls[f]));
                        checkedCells++;
                    }
                }
                Assert.That(atlas.StateAt(WhaleX, WhaleZ).Type, Is.EqualTo((int)SnowType.MM), "machine made under the whale");
                // Off the run (its 30 m are round x = 150 m): no block, the 8 m snow alone.
                float offX = WhaleX - 120;
                Assert.That(atlas.StateAt(offX, WhaleZ).Type, Is.EqualTo(-1), "no fine cell off the trails");
                float l8 = 0.6f;
                Assert.That(atlas.LiftAt(offX, WhaleZ, l8, 1), Is.EqualTo(l8), "the 8 m lift unchanged there");
                Say($"[pages] {atlas.TilesTaken} tiles of {atlas.Tiles.TileFine} × {atlas.Tiles.TileFine}; {checkedCells} cells checked");
            }
            finally { states.Dispose(); }
        }

        /// <summary>
        /// Bug Bash 2 BB104: a new layout (a snow gun's landing patch adds squares) takes over the atlas. The tiles both
        /// layouts list draw on exactly as they did, with no tile staged yet (before, every tile went back to the 8 m snow
        /// until the worker had staged them all again); a tile only the new one lists draws once it comes in.
        /// </summary>
        [Test]
        public void BB104_ANewLayoutKeepsTheTilesItSharesDrawing()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("needs a graphics device (not -nographics)");
            var states = Painted(out _, out var layout);
            try
            {
                var atlas = states.Fine;
                // The same run leaning 20 m west at its north end: its own column of 64 m tiles, and a few of the column west
                // of it up north (the whale's spot, on the centre line at z = 0, is the run's as before).
                var wider = TrailSnowWorldTests.Layout(TrailSnowWorldTests.Run(11, 150_000, neverGroom: false, dx: 20_000));
                Assert.That(wider.FineMetres, Is.EqualTo(layout.FineMetres), "the test's layouts: the same fine size");
                var widerTiles = new FineTiles(wider);
                int firstCount = atlas.Tiles.Count;
                Assert.That(widerTiles.Count, Is.GreaterThan(firstCount).And.LessThanOrEqualTo(atlas.Places), "the test's layouts: a few more tiles, within the atlas's places");
                const float newX = 124, newZ = 300;   // in the west column, on the leaning run only
                Assert.That(atlas.StateAt(newX, newZ).Type, Is.EqualTo(-1), "no fine snow west of the straight run");

                var before = Draw(2, WhaleX - 24, WhaleZ - 24, 48);
                int slotsBefore = atlas.Version;
                Assert.That(atlas.Bind(wider), Is.True);
                Assert.That(atlas.LayoutHash, Is.EqualTo(wider.Hash()));
                Assert.That(atlas.SlotsWaiting, Is.Zero, "nothing staged for it yet");
                Assert.That(atlas.Version, Is.EqualTo(slotsBefore), "and nothing went up");
                var after = Draw(2, WhaleX - 24, WhaleZ - 24, 48);
                float moved = 0, top = 0;
                for (int k = 0; k < before.Length; k++)
                {
                    moved = Mathf.Max(moved, Mathf.Abs(after[k].r - before[k].r));
                    top = Mathf.Max(top, after[k].r);
                }
                Assert.That(top, Is.GreaterThan(Pacing.Default.WhaleMaxMm / 1000f - 0.3048f), "the whale still draws");
                Assert.That(moved, Is.LessThan(1e-4f), "exactly as it did");
                Assert.That(atlas.StateAt(WhaleX, WhaleZ).Type, Is.EqualTo((int)SnowType.MM), "and the cursor still reads it");
                Assert.That(atlas.StateAt(newX, newZ).Type, Is.EqualTo(-1), "the new column waits for its tiles");

                // The worker's tiles for the new layout: every one staged again, the new column with them.
                var w = TrailSnowWorldTests.World(600, wider);
                w.JoinSnow();
                var fine = new FineStagingRing(w.FineTiles.Count + 1);
                int staged = 0;
                for (int k = 0; k < 1000 && staged < w.FineTiles.Count; k++) staged += w.StageFine(fine);
                for (long t = 0; t < fine.Written; t++)
                {
                    fine.Read(t, out int listed, out int size, out ulong hash, out int offset, out ushort[] depth, out byte[] state);
                    atlas.Take(listed, size, hash, depth, state, offset);
                }
                fine.Release(fine.Written);
                for (int f = 0; f < 400 && atlas.SlotsWaiting > 0; f++) states.Sync();
                states.Sync();
                Assert.That(atlas.SlotsWaiting, Is.Zero, "every slot of the new layout went up");
                Assert.That(atlas.StateAt(newX, newZ).Type, Is.Not.EqualTo(-1), "the new column holds fine snow");
                // Across the two columns' seam up north, old tiles and new, against the cursor.
                var lift = Draw(2, newX - 24, newZ - 24, 48);
                var where = Draw(3, newX - 24, newZ - 24, 48);
                float worst = 0;
                for (int k = 0; k < lift.Length; k++)
                {
                    float cpu = SnowCursor.Undrawn(states, Ring, where[k].r, where[k].g, out _);
                    worst = Mathf.Max(worst, Mathf.Abs(lift[k].r - cpu) / (1 + cpu));
                }
                Assert.That(worst, Is.LessThan(0.01f), "the GPU's lift is the cursor's across both columns, within 1 cm per metre");
                Say($"[carry] {firstCount} tiles kept their places, {atlas.Tiles.Count - firstCount} new; the whale moved {moved * 1000:F3} mm across the bind; " +
                    $"GPU against C# after the new tiles: {worst * 100:F2} cm per (1 m + lift)");
            }
            finally { states.Dispose(); }
        }

        /// <summary>The probe's look (pass 4) at one point: tint r and b, the shine's gloss, track depth.</summary>
        static Color LookAt(float x, float z)
        {
            var px = Draw(4, x - 0.5f, z - 0.5f, 1);
            return px[(Size / 2) * Size + Size / 2];
        }

        [Test]
        public void TheLookFollowsEachCellsType()
        {
            // Task 4.08 PR B (SN-13 v2): on the run the fine cell's own type (the whale's machine made), off it the 8 m snow's.
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("needs a graphics device (not -nographics)");
            var states = Painted(out _, out _);
            try
            {
                var mm = SnowLooks.Rows[(int)SnowType.MM];
                var whale = LookAt(WhaleX, WhaleZ);
                Say($"[look] whale: tint r {whale.r:F3} b {whale.g:F3}, gloss {whale.b:F3}, tracks {whale.a:F3}");
                Assert.That(whale.b, Is.EqualTo(mm.Gloss).Within(0.01f), "machine made's gloss on the whale");
                Assert.That(whale.g / whale.r, Is.EqualTo(mm.Tint.z / mm.Tint.x).Within(0.01f), "and its touch of blue");
                Assert.That(whale.a, Is.EqualTo(mm.Tracks).Within(0.01f), "and its track depth");
                int ci = (int)((WhaleX - 120 - Ring.xMin) / SurfaceStates.CellMetres), cj = (int)((WhaleZ - Ring.yMin) / SurfaceStates.CellMetres);
                float x = Ring.xMin + (ci + 0.5f) * SurfaceStates.CellMetres, z = Ring.yMin + (cj + 0.5f) * SurfaceStates.CellMetres;
                int type = states.ConditionsAt(ci, cj).Type;
                var off = LookAt(x, z);
                var row = SnowLooks.Rows[type];
                Say($"[look] off the run: {(SnowType)type}, gloss {off.b:F3} (row {row.Gloss:F2}), tracks {off.a:F3}");
                Assert.That(type, Is.Not.EqualTo((int)SnowType.MM));
                Assert.That(off.b, Is.EqualTo(row.Gloss).Within(0.01f), "the 8 m cell's type there");
                Assert.That(off.a, Is.EqualTo(row.Tracks).Within(0.01f));
            }
            finally { states.Dispose(); }
        }

        [Test]
        public void TheTypeGalleryStripesTheScreenOnly()
        {
            // Task 4.08 PR B, -snowtypes: the eleven types in stripes on the screen's copy; the worker's snow keeps its own.
            var states = Painted(out var world, out _);
            try
            {
                var window = new Rect(WhaleX - 55, WhaleZ - 55, 110, 110);
                int oi = (int)((WhaleX - 120 - Ring.xMin) / SurfaceStates.CellMetres), oj = (int)((WhaleZ - Ring.yMin) / SurfaceStates.CellMetres);
                var outside = states.ConditionsAt(oi, oj);
                states.ShowTypeGallery(window, 400);
                for (int f = 0; f < 400 && (states.TilesWaiting > 0 || states.Fine.SlotsWaiting > 0); f++) states.Sync();
                int checkedStripes = 0;
                for (int k = 0; k < 11; k++)
                {
                    float x = window.xMin + (k + 0.5f) * window.width / 11;
                    var st = states.Fine.StateAt(x, WhaleZ + 30);
                    if (st.Type < 0) continue;   // this stripe misses the run
                    Assert.That(st.Type, Is.EqualTo(k + 1), $"stripe {k} on the run");
                    Assert.That(st.Passes, Is.EqualTo(400));
                    Assert.That(st.Groomed, Is.False);
                    checkedStripes++;
                }
                int ci = (int)((window.xMin + 2 - Ring.xMin) / SurfaceStates.CellMetres), cj = (int)((WhaleZ - Ring.yMin) / SurfaceStates.CellMetres);
                Assert.That(states.ConditionsAt(ci, cj).Type, Is.EqualTo((int)SnowType.P), "the first stripe off the run, powder");
                Assert.That(checkedStripes, Is.GreaterThan(1), "the run crosses stripes");
                Assert.That(states.ConditionsAt(oi, oj), Is.EqualTo(outside), "outside the window the snow keeps its own bytes");
                int mm = 0;
                for (int f = 0; f < world.FineSnow.Cells; f++) if (world.FineSnow.Type[f] == (byte)SnowType.MM) mm++;
                Assert.That(mm, Is.GreaterThan(0), "the worker's whale is still machine made");
                Say($"[gallery] {checkedStripes} stripes on the run checked; the worker keeps {mm} machine made cells");
            }
            finally { states.Dispose(); }
        }

        [Test]
        public void TheSkiersStandOnTheDrawnFineSnow()
        {
            var states = Painted(out _, out _);
            var atlas = states.Fine;
            var tiles = atlas.Tiles;
            int T = tiles.TileFine;
            var snow = new NativeArray<float>(states.Lift, Allocator.TempJob);
            var fineLift = new NativeArray<float>(tiles.Count * T * T, Allocator.TempJob);
            var page = new NativeArray<int>(tiles.Slot, Allocator.TempJob);
            try
            {
                for (int s = 0; s < tiles.Count; s++) atlas.CopySlotLift(s, fineLift, s * T * T);
                var job = new SkierPlaceJob
                {
                    Snow = snow, SnowScale = states.LiftScale, SnowOrigin = new float2(Ring.xMin, Ring.yMin), SnowCell = SurfaceStates.CellMetres,
                    SnowW = states.Snow.Width, SnowH = states.Snow.Height,
                    FineLift = fineLift, FinePage = page, FineT = T, FineTilesX = tiles.TilesX, FineTilesY = tiles.TilesY, FineMetres = atlas.FineMetres,
                };
                float worst = 0;
                for (float z = WhaleZ - 30; z <= WhaleZ + 30; z += 0.7f)
                    for (float x = WhaleX - 30; x <= WhaleX + 30; x += 0.7f)
                        // Task 4.08 PR C-a: skiers stand on the lift before the edge and the smoothing (the job has no earth
                        // heights; on the trails, where they ski, the two are one).
                        worst = Mathf.Max(worst, Mathf.Abs(job.GroundLift(x, z) * states.LiftScale - SnowCursor.Undrawn(states, Ring, x, z, out _)));
                Say($"[skiers] the placement job against the drawn lift: {worst * 1000:F1} mm at worst");
                Assert.That(worst, Is.LessThan(0.005f), "a skier stands on the drawn whale, within 5 mm");
            }
            finally
            {
                snow.Dispose(); fineLift.Dispose(); page.Dispose();
                states.Dispose();
            }
        }
    }
}
