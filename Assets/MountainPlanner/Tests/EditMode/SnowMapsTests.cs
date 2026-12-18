using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Measure;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Presentation;
using MountainPlanner.Presentation.Snowmaking;
using NUnit.Framework;
using UnityEngine;

namespace MountainPlanner.Tests
{
    /// <summary>
    /// Bug Bash 2 BB123 part 2 (owner 2026-12-16, the approved mockup): Analysis › Snowmaking's three maps. Each colour has one
    /// meaning and each break is where the mockup put it; the legends use the same palette; the tab locks the ground at Snow
    /// depth and the snow layers on without changing the player's own layers; a gun over the pipe limit gets the "!" on any
    /// light; the pipes carry the map's pattern and the guns' patches lie under them.
    /// </summary>
    public sealed class SnowMapsTests
    {
        [Test]
        public void PressureBandsBreakAtTheGunsNeedsAndThePipeLimit()
        {
            Assert.That(SnowMapColours.MarginalPsi, Is.EqualTo(100), "the fan guns need 100 psi");
            Assert.That(SnowMapColours.OptimalPsi, Is.EqualTo(200), "the sticks and ground guns need 200");
            Assert.That(SnowMapColours.LimitPsi, Is.EqualTo(1000));
            Assert.That(SnowMapColours.Band(float.NaN), Is.EqualTo(PressureBand.NoWater));
            Assert.That(SnowMapColours.Band(99), Is.EqualTo(PressureBand.Low));
            Assert.That(SnowMapColours.Band(100), Is.EqualTo(PressureBand.Marginal));
            Assert.That(SnowMapColours.Band(199), Is.EqualTo(PressureBand.Marginal));
            Assert.That(SnowMapColours.Band(200), Is.EqualTo(PressureBand.Optimal));
            Assert.That(SnowMapColours.Band(1000), Is.EqualTo(PressureBand.Optimal));
            Assert.That(SnowMapColours.Band(1001), Is.EqualTo(PressureBand.Over));
            Assert.That(SnowMapColours.Pressure(200), Is.EqualTo(SnowMapColours.Light), "light blue at 200");
            Assert.That(SnowMapColours.Pressure(1000), Is.EqualTo(SnowMapColours.Dark), "dark blue at the limit");
            Assert.That(SnowMapColours.Pressure(150), Is.EqualTo(SnowMapColours.PaleOrange));
            Assert.That(SnowMapColours.Pressure(50), Is.EqualTo(SnowMapColours.Orange));
            Assert.That(SnowMapColours.Pressure(1100), Is.EqualTo(SnowMapColours.OverRed), "the hatching's red (the shader adds the white)");
            Assert.That(SnowMapColours.Pressure(float.NaN), Is.EqualTo(SnowMapColours.NoWater));
            Assert.That(SnowMapColours.PressureWord(421), Is.EqualTo("Optimal"));
            Assert.That(SnowMapColours.PressureWord(900), Is.EqualTo("Near pipe limit"));
            Assert.That(SnowMapColours.PressureWord(150), Is.EqualTo("Marginal"));
            Assert.That(SnowMapColours.PressureWord(1001), Is.EqualTo("Over pipe limit"));
        }

        [Test]
        public void FlowAndFrictionShadeLightToDarkAtTheirBreaks()
        {
            Assert.That(SnowMapColours.FlowShare(20), Is.EqualTo(0).Within(1e-5));
            Assert.That(SnowMapColours.FlowShare(4000), Is.EqualTo(1).Within(1e-5));
            Assert.That(SnowMapColours.FlowShare(200), Is.EqualTo(Mathf.Log10(10) / Mathf.Log10(200)).Within(1e-4), "a log scale");
            Assert.That(SnowMapColours.Flow(20), Is.EqualTo(SnowMapColours.FlowStops[0]));
            Assert.That(SnowMapColours.Flow(-4000), Is.EqualTo(SnowMapColours.FlowStops[3]), "either way along the line");
            Assert.That(SnowMapColours.Flow(0.2f), Is.EqualTo(SnowMapColours.NoWater), "no flow is grey");

            Assert.That(SnowMapColours.LossStep(9.9f), Is.EqualTo(0));
            Assert.That(SnowMapColours.LossStep(10), Is.EqualTo(1));
            Assert.That(SnowMapColours.LossStep(30), Is.EqualTo(1));
            Assert.That(SnowMapColours.LossStep(30.1f), Is.EqualTo(2));
            Assert.That(SnowMapColours.Loss(5, 15.1f), Is.EqualTo(30), "water over 15 ft/s counts as High");
            Assert.That(SnowMapColours.Loss(5, 14), Is.EqualTo(5));
            Assert.That(SnowMapColours.Friction(0), Is.EqualTo(SnowMapColours.FrictionStops[0]));
            Assert.That(SnowMapColours.Friction(30), Is.EqualTo(SnowMapColours.FrictionStops[2]));
            Assert.That(SnowMapColours.Friction(90), Is.EqualTo(SnowMapColours.FrictionStops[3]));
            // Light to dark on every map: each step's lightness falls.
            static float L(Color c) => 0.3f * c.r + 0.59f * c.g + 0.11f * c.b;
            for (int i = 1; i < SnowMapColours.FlowStops.Length; i++) Assert.That(L(SnowMapColours.FlowStops[i]), Is.LessThan(L(SnowMapColours.FlowStops[i - 1])));
            for (int i = 1; i < SnowMapColours.FrictionStops.Length; i++) Assert.That(L(SnowMapColours.FrictionStops[i]), Is.LessThan(L(SnowMapColours.FrictionStops[i - 1])));
            Assert.That(L(SnowMapColours.Dark), Is.LessThan(L(SnowMapColours.Light)));
        }

        [Test]
        public void TheLegendsReadThePaletteInTheOwnersWords()
        {
            var p = InfoLegend.Pressure;
            Assert.That(p.Select(e => e.Label), Is.EqualTo(new[] { "Pipe over pressured", "Optimal Pressure", "Marginal Pressure", "Low/No Pressure", "No Water" }));
            Assert.That(p[0].Hatched && p[0].Colour == SnowMapColours.OverRed, Is.True);
            Assert.That(p[1].Gradient && p[1].Colour == SnowMapColours.Dark && p[1].To == SnowMapColours.Light, Is.True);
            Assert.That(p[1].Figure, Is.EqualTo("1,000 to 200"));
            Assert.That(p[2].Figure, Is.EqualTo("100 to 200"));
            Assert.That(p[3].Figure, Is.EqualTo("under 100"));
            Assert.That(p[4].Dashed, Is.True);
            StringAssert.StartsWith("Marginal: Only snowmakers with lower pressure requirements can run.", InfoLegend.PressureNote);

            var f = InfoLegend.Friction(UnitSystem.Imperial);
            Assert.That(f.Select(e => e.Label), Is.EqualTo(new[] { "Low", "Medium", "High", "No Water Flow" }));
            Assert.That(f.Take(3).Select(e => e.Figure), Is.EqualTo(new[] { "under 10", "10 to 30", "over 30" }));
            Assert.That(InfoLegend.Friction(UnitSystem.Metric).Take(3).Select(e => e.Figure), Is.EqualTo(new[] { "under 3.3", "3.3 to 9.8", "over 9.8" }), "per 100 m");
            Assert.That(InfoLegend.FlowMarks.Select(m => m.Word), Is.EqualTo(new[] { "20 gpm", "200", "4,000+" }));
            Assert.That(InfoLegend.FlowNote, Is.EqualTo("Diameter of pipe is represented by width of line. Water flows direction of arrows."));
            Assert.That(InfoLegend.GunsChoices, Is.EqualTo(new[] { "Current Plan", "All Guns" }));
        }

        [Test]
        public void TheTabLocksSnowDepthAndTheSnowLayersAndPutsThePlayersBack()
        {
            var layers = new MapLayers();
            Assert.That(layers.Set(MapLayers.Exposure, true), Is.True);
            layers.SetSnowView(true);
            Assert.That(layers.Shown, Is.EqualTo(MapLayers.InfoView.SnowDepth));
            Assert.That(layers.Info, Is.EqualTo(MapLayers.InfoView.Exposure), "the player's own layer is left alone");
            Assert.That(layers.ShownLayerId, Is.EqualTo(MapLayers.SnowDepth));
            Assert.That(layers.IsShown(MapLayers.SnowDepth) && !layers.IsShown(MapLayers.Exposure), Is.True, "the rows show what the tab locks");
            Assert.That(layers.SnowPipesShown && layers.SnowGunsShown && !layers.SnowPipesOn, Is.True);
            Assert.That(layers.IsShown(MapLayers.SnowPipes), Is.True);
            layers.SetSnowView(false);
            Assert.That(layers.Shown, Is.EqualTo(MapLayers.InfoView.Exposure), "closing the tab puts it back");
            Assert.That(layers.SnowPipesShown, Is.False);

            Assert.That(layers.Set(MapLayers.Traffic, true), Is.True);
            Assert.That(layers.ReliefOn, Is.True);
            layers.SetSnowView(true);
            Assert.That(layers.ReliefOn, Is.False, "Snow depth, not Traffic's dark relief, under the tab");
            layers.SetSnowView(false);
            Assert.That(layers.ReliefOn, Is.True);
        }

        [Test]
        public void AGunOverThePipeLimitHasTheAlertOnAnyLight()
        {
            Assert.That(GunStatus.Of(GunOverride.Auto, true, true, GunState.Running, overLimit: true).Alert, Is.True, "green");
            Assert.That(GunStatus.Of(GunOverride.Auto, true, false, GunState.Idle, overLimit: true).Alert, Is.True, "yellow");
            Assert.That(GunStatus.Of(GunOverride.Off, true, false, GunState.Idle, overLimit: true).Alert, Is.True, "red");
            Assert.That(GunStatus.Of(GunOverride.Auto, true, true, GunState.Running).Alert, Is.False);
            Assert.That(GunStatus.Of(GunOverride.Auto, true, true, GunState.Running, overLimit: true).Light, Is.EqualTo(GunLight.Green), "the light stays");
        }

        [Test]
        public void ThePipesCarryTheMapAndThePatchesLieUnderThem()
        {
            var camGo = new GameObject("Snow maps test camera");
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 40;
            cam.transform.SetPositionAndRotation(new Vector3(0, 300, -200), Quaternion.Euler(50, 0, 0));
            var view = new SnowNetworkView(null) { Visible = true };
            try
            {
                var pts = Enumerable.Range(0, 6).Select(i => new Vector3(0, 0, i * 20f)).ToArray();
                var pipe = new SnowNetworkView.Pipe
                {
                    Id = 1, Points = pts, DiameterIn = 8,
                    Gpm = new[] { 400f, 400, 400, float.NaN, float.NaN, float.NaN },
                    Psi = new[] { 500f, 600, 1100, float.NaN, float.NaN, float.NaN },
                };
                view.Set(new[] { pipe }, new SnowNetworkView.Mark[0]);
                void Build() { cam.transform.position += Vector3.up * 1e-3f; view.Follow(cam); }
                Build();
                int plain = view.VertexCount;
                view.Map = SnowMap.Flow;
                Build();
                Assert.That(view.VertexCount, Is.GreaterThan(0));
                view.SetPlumes(new[] { new[] { new Vector3(-10, 0, 10), new Vector3(10, 0, 10), new Vector3(10, 0, 40), new Vector3(-10, 0, 40) } });
                Build();
                int without = view.VertexCount;
                view.PlumesOn = true;
                Build();
                Assert.That(view.PlumeCount, Is.EqualTo(1));
                Assert.That(view.VertexCount, Is.GreaterThan(without), "the patch: its shading and dotted edge");
                view.Map = SnowMap.Pressure;
                Build();
                Assert.That(view.Map, Is.EqualTo(SnowMap.Pressure));
                Assert.That(plain, Is.GreaterThan(0));
            }
            finally
            {
                view.Dispose();
                Object.DestroyImmediate(camGo);
            }
        }
    }
}
