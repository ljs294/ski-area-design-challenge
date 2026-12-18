using MountainPlanner.Domain.Snow;
using MountainPlanner.Presentation;
using MountainPlanner.Presentation.Design;
using MountainPlanner.UI;
using MountainPlanner.UI.Hud;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace MountainPlanner.Tests
{
    /// <summary>
    /// Task 4.38 (BB134, owner 2026-12-17): Analysis › Grooming's shaded trail areas. The fine snow atlas keeps each fine
    /// cell's trail only while the view wants it, in the snow's own places; the palette holds a colour per trail and
    /// uploads only when one changes; the key's colours (status with Being pushed, the Last groomed bands); the view's
    /// shader number; and the real Snow.hlsl, through the probe, fills the run in its colour, leaves the ground beside it,
    /// and draws a dark line at its edge.
    /// </summary>
    public sealed class GroomAreaMapTests
    {
        static void Say(string line) { TestContext.Progress.WriteLine(line); TestContext.Out.WriteLine(line); }

        /// <summary>The layout's own owner of a fine cell of the whole grid (+1, 0 none), as the owner texture should hold it.</summary>
        static int LayoutOwner(TrailSnowLayout layout, int x, int y)
        {
            int per = layout.PerSide, ci = x / per, cj = y / per;
            if (ci >= layout.GridWidth || cj >= layout.GridHeight) return 0;
            int b = layout.BlockOf(cj * layout.GridWidth + ci);
            if (b < 0) return 0;
            return layout.Owner[b * per * per + (y - cj * per) * per + (x - ci * per)] + 1;
        }

        [Test]
        public void TheOwnersAreMadeOnlyWhileWantedAndHoldEachCellsTrail()
        {
            var layout = TrailSnowWorldTests.Layout(
                TrailSnowWorldTests.Run(11, -60_000, neverGroom: false, width: 40_000),
                TrailSnowWorldTests.Run(12, -20_000, neverGroom: false, width: 40_000));   // two runs that overlap
            var ring = new Rect(TrailSnowWorldTests.Origin / 1000f, TrailSnowWorldTests.Origin / 1000f,
                                TrailSnowWorldTests.W * SurfaceStates.CellMetres, TrailSnowWorldTests.D * SurfaceStates.CellMetres);
            var states = new SurfaceStates(ring);
            try
            {
                var fine = states.Fine;
                Assert.That(fine.Bind(layout), Is.True);
                Assert.That(fine.OwnersReady, Is.False, "nothing is made until the view wants it");
                fine.OwnersWanted = true;
                Assert.That(fine.OwnersReady, Is.True, "made at once for the bound layout");
                int fx = layout.GridWidth * layout.PerSide, fy = layout.GridHeight * layout.PerSide;
                int checkedCells = 0, owned = 0, wrong = 0;
                var seen = new System.Collections.Generic.HashSet<int>();
                for (int y = 0; y < fy; y += 3)
                    for (int x = 0; x < fx; x += 3)
                    {
                        int got = fine.OwnerTexelAt(x, y);
                        if (got < 0) continue;   // a tile with no place
                        checkedCells++;
                        int want = LayoutOwner(layout, x, y);
                        if (want > 0) { owned++; seen.Add(want); }
                        if (got != want) wrong++;
                    }
                Say($"[owners] {layout.FineMetres} m cells: {checkedCells} checked, {owned} on a trail, trails seen {string.Join(",", seen)}, {wrong} wrong");
                Assert.That(owned, Is.GreaterThan(100), "the runs' cells are there");
                Assert.That(seen.Count, Is.EqualTo(2), "both runs");
                Assert.That(wrong, Is.Zero, "every cell holds its trail as the layout has it");
                fine.OwnersWanted = false;
                Assert.That(fine.OwnersReady, Is.False, "dropped when the view closes");
            }
            finally { states.Dispose(); }
        }

        [Test]
        public void ThePaletteUploadsOnlyWhenAColourChanges()
        {
            var map = new GroomAreaMap();
            try
            {
                Color? Of(int t) => t == 1 ? (Color?)null : t == 0 ? Color.red : Color.blue;
                Assert.That(map.Fill(3, Of, _ => false), Is.True);
                Assert.That(map.Fill(3, Of, _ => false), Is.False, "the same colours upload nothing");
                Assert.That(map.EntryAt(1).a, Is.Zero, "a trail with no row isn't shaded");
                Assert.That(map.EntryAt(0).a, Is.EqualTo((byte)Mathf.RoundToInt(GroomAreaMap.Cover * 255)));
                Assert.That(map.Fill(3, Of, t => t == 2), Is.True, "lighting a trail uploads");
                Assert.That(map.EntryAt(2).a, Is.EqualTo((byte)Mathf.RoundToInt(GroomAreaMap.LitCover * 255)), "a lit trail covers more");
                Assert.That(map.EntryAt(2).r, Is.GreaterThan(Mathf.RoundToInt(Color.blue.r * 255)), "and is lighter");
                Assert.That(map.EntryAt(0).a, Is.EqualTo((byte)Mathf.RoundToInt(GroomAreaMap.DimCover * 255)), "the others fade back while one is lit");
                Assert.That(map.Uploads, Is.EqualTo(2));
                Assert.That(map.Palette.isDataSRGB, Is.True, "the key's colours are sRGB: a linear palette washes them out on the map");
                Assert.That(map.Fill(300, Of, _ => false), Is.True, "past 256 trails the palette takes a second row");
                Assert.That(map.EntryAt(299).b, Is.EqualTo(255));
            }
            finally { map.Dispose(); }
        }

        [Test]
        public void TheKeysColoursShowPushAndTheLastGroomedBands()
        {
            var pushed = new GroomingTabModel.Row { InPush = true, What = "Groomed tonight", Tonight = true };
            Assert.That(MountainHud.GroomMapColour(pushed), Is.EqualTo(MountainHud.GroomMapPushing), "a trail in Push only shows that it is");
            Assert.That(InfoLegend.GroomAgeBand(0), Is.EqualTo(0));
            Assert.That(InfoLegend.GroomAgeBand(11), Is.EqualTo(0));
            Assert.That(InfoLegend.GroomAgeBand(12), Is.EqualTo(1));
            Assert.That(InfoLegend.GroomAgeBand(30), Is.EqualTo(2));
            Assert.That(InfoLegend.GroomAgeBand(60), Is.EqualTo(3));
            Assert.That(InfoLegend.GroomAgeBand(126), Is.EqualTo(4), "longer");
            Assert.That(InfoLegend.GroomAgeBand(-1), Is.EqualTo(5), "never, or snowed over");
            Assert.That(InfoLegend.GroomAge.Length, Is.EqualTo(InfoLegend.GroomAgeColours.Length), "a key row per band");
            for (int b = 1; b + 1 < InfoLegend.GroomAgeColours.Length; b++)
            {
                Color.RGBToHSV(InfoLegend.GroomAgeColours[b - 1], out float h0, out _, out _);
                Color.RGBToHSV(InfoLegend.GroomAgeColours[b], out float h1, out _, out _);
                Assert.That(h1, Is.LessThan(h0), "a heat map: green through yellow to red as the groom gets older");
            }
            Assert.That(MountainHud.GroomMapPlanned.g, Is.GreaterThan(MountainHud.GroomMapPlanned.r).And.GreaterThan(MountainHud.GroomMapPlanned.b), "groomed tonight is green");
            Assert.That(MountainHud.GroomMapPushing.b, Is.GreaterThan(MountainHud.GroomMapPushing.r).And.GreaterThan(MountainHud.GroomMapPushing.g), "being pushed is blue");
        }

        [Test]
        public void TheGroomViewOverridesTheInfoLayerWithoutChangingIt()
        {
            var layers = new MapLayers();
            Assert.That(layers.Set(MapLayers.SlopeAngle, true), Is.True);
            layers.SetGroomView(true);
            Assert.That(Shader.GetGlobalFloat("_MP_InfoView"), Is.EqualTo(11f), "the shaders' Grooming view");
            Assert.That(layers.IsShown(MapLayers.SlopeAngle), Is.False, "the info row shows off while the areas show");
            Assert.That(layers.Info, Is.EqualTo(MapLayers.InfoView.SlopeAngle), "the player's layer is kept");
            layers.SetGroomView(false);
            Assert.That(Shader.GetGlobalFloat("_MP_InfoView"), Is.EqualTo((float)MapLayers.InfoView.SlopeAngle), "and comes back");
            layers.Set(MapLayers.SlopeAngle, false);
        }

        [Test]
        public void TheShaderFillsTheRunLeavesTheGroundAndDrawsItsEdge()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("needs a graphics device (not -nographics)");
            var states = FineSnowAtlasTests.Painted(out _, out var layout);
            var map = new GroomAreaMap();
            try
            {
                states.Fine.OwnersWanted = true;
                map.Fill(layout.Trails, _ => Color.red, _ => false);
                map.Visible = true;
                // the run: 30 m wide down x = 150 m; the window 80 m across it
                const float West = 110, South = -40, Metres = 80;
                var px = FineSnowAtlasTests.Draw(6, West, South, Metres);
                int size = (int)Mathf.Sqrt(px.Length), row = size / 2;
                Color At(float x) => px[row * size + Mathf.Clamp(Mathf.RoundToInt((x - West) / Metres * size - 0.5f), 0, size - 1)];
                var inside = At(150);
                var outside = At(115);
                // the darkest red anywhere on the row: the line round the run is darker than both the ground and the fill
                float darkest = 1;
                var rowText = new System.Text.StringBuilder();
                for (int i = 0; i < size; i++) { float r = px[row * size + i].r; darkest = Mathf.Min(darkest, r); if (i % 4 == 0) rowText.Append(r.ToString("F2")).Append(' '); }
                Say($"[groom tint] the row west to east, every 4th pixel: {rowText}");
                Say($"[groom tint] inside {inside}, outside {outside}, darkest red on the row {darkest:F3}");
                Assert.That(inside.r, Is.GreaterThan(0.85f), "the run is filled in its colour");
                Assert.That(inside.g, Is.LessThan(0.15f));
                Assert.That(outside.r, Is.EqualTo(0.5f).Within(0.01f), "the ground beside it is left as it is");
                Assert.That(outside.g, Is.EqualTo(0.5f).Within(0.01f));
                Assert.That(darkest, Is.LessThan(0.4f), "a dark line runs round the run's edge");
                map.Visible = false;
                var off = FineSnowAtlasTests.Draw(6, West, South, Metres);
                Assert.That(off[row * size + size / 2].r, Is.EqualTo(0.5f).Within(0.01f), "off, nothing is drawn");
            }
            finally { map.Dispose(); states.Dispose(); }
        }
    }
}
