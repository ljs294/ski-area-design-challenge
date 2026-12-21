using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Presentation.Snowmaking;
using MountainPlanner.Simulation;
using MountainPlanner.Tests.Snowmaking;
using MountainPlanner.UI;
using MountainPlanner.UI.Tools;
using NUnit.Framework;
using UnityEngine;

namespace MountainPlanner.Tests
{
    /// <summary>
    /// Task 4.16 commit 3 (owner 2026-12-06): each snow gun's status (<see cref="GunStatus"/>) on its map pin
    /// (<see cref="SnowGunIconsView"/>) and its card: green making snow, yellow waiting (with "!" when short of pressure, air
    /// or water), red Off (with "!" with no hydrant); every pin is one cell of the baked atlas; pins fade close in, turn to
    /// dots far out, and pick under the pointer; pins and pipes behind the ground aren't drawn; the gun card names its
    /// trail and says when it was set by hand against its
    /// trail's switch.
    /// </summary>
    public sealed class SnowGunIconTests
    {
        static readonly (GunOverride over, bool hooked, bool making, GunState state, GunLight light, bool alert, string why)[] Table =
        {
            (GunOverride.Auto, true, true, GunState.Running, GunLight.Green, false, "making snow"),
            (GunOverride.On, true, true, GunState.Running, GunLight.Green, false, "On, making snow"),
            (GunOverride.Auto, true, false, GunState.Idle, GunLight.Yellow, false, "Auto waiting on the weather or the target"),
            (GunOverride.Auto, true, false, GunState.ShortOfPressure, GunLight.Yellow, true, "wanted, short of pressure"),
            (GunOverride.Auto, true, false, GunState.ShortOfAir, GunLight.Yellow, true, "wanted, short of air"),
            (GunOverride.Auto, true, false, GunState.NoWater, GunLight.Yellow, true, "wanted, no water reaches it"),
            (GunOverride.Auto, true, false, GunState.SourceLow, GunLight.Yellow, true, "wanted, its source at its floor"),
            (GunOverride.On, true, false, GunState.RunningWarm, GunLight.Yellow, false, "forced On while too warm"),
            (GunOverride.On, true, false, GunState.ShortOfPressure, GunLight.Yellow, true, "On, short of pressure"),
            (GunOverride.Off, true, false, GunState.Idle, GunLight.Red, false, "Off"),
            (GunOverride.Off, false, false, GunState.Idle, GunLight.Red, true, "Off and no hydrant"),
            (GunOverride.Auto, false, false, GunState.NoWater, GunLight.Red, true, "no hydrant in reach"),
        };

        [Test]
        public void TheStatusFollowsTheOwnersTableRowByRow()
        {
            foreach (var r in Table)
            {
                var s = GunStatus.Of(r.over, r.hooked, r.making, r.state);
                Assert.That(s.Light, Is.EqualTo(r.light), r.why);
                Assert.That(s.Alert, Is.EqualTo(r.alert), r.why);
            }
            Assert.That(SnowGunIconsView.ColourOf(GunLight.Green), Is.Not.EqualTo(SnowGunIconsView.ColourOf(GunLight.Yellow)));
            Assert.That(SnowGunIconsView.SymbolOf(GunModel.Stick10), Is.EqualTo(SnowGunIconsView.Symbol.Stick), "one symbol for every stick height");
            Assert.That(SnowGunIconsView.SymbolOf(GunModel.Stick30), Is.EqualTo(SnowGunIconsView.Symbol.Stick));
            Assert.That(SnowGunIconsView.SymbolOf(GunModel.Ground), Is.EqualTo(SnowGunIconsView.Symbol.Ground));
            Assert.That(SnowGunIconsView.SymbolOf(GunModel.SuperLynx), Is.EqualTo(SnowGunIconsView.Symbol.Fan), "the fan gun on its carriage");
            Assert.That(SnowGunIconsView.SymbolOf(GunModel.SuperLynxTower), Is.EqualTo(SnowGunIconsView.Symbol.FanTower), "and on its tower (owner 2026-12-06)");
            Assert.That(SnowCards.GunIcon(GunModel.Ground), Is.EqualTo("s-gun-ground"), "the card uses the same profiles");
            Assert.That(SnowCards.GunIcon(GunModel.SuperLynx), Is.EqualTo("s-gun-fan"));
            Assert.That(SnowCards.GunIcon(GunModel.SuperLynxTower), Is.EqualTo("s-gun-fan-tower"));
            foreach (var id in new[] { "s-gun-stick", "s-gun-ground", "s-gun-fan", "s-gun-fan-tower", "s-snowflake" })
                Assert.That(MountainPlanner.UI.Hud.HudIconLayers.All.ContainsKey(id), id + " is in the HUD's symbols");
        }

        [Test]
        public void EveryPinHasItsOwnCellInTheBakedAtlas()
        {
            // gun-icons.mjs bakes them in this order: symbol + 4 * light + 12 * alert + 24 * hovered, then the three dots.
            var seen = new System.Collections.Generic.HashSet<int>();
            foreach (SnowGunIconsView.Symbol s in System.Enum.GetValues(typeof(SnowGunIconsView.Symbol)))
                foreach (GunLight l in System.Enum.GetValues(typeof(GunLight)))
                    foreach (bool alert in new[] { false, true })
                        foreach (bool hovered in new[] { false, true })
                        {
                            int cell = SnowGunIconsView.CellOf(s, l, alert, hovered);
                            Assert.That(cell, Is.InRange(0, SnowGunIconsView.DotCells - 1));
                            Assert.That(seen.Add(cell), $"{s} {l} alert {alert} hovered {hovered} shares cell {cell}");
                        }
            Assert.That(seen.Count, Is.EqualTo(SnowGunIconsView.DotCells), "48 pins fill the cells before the dots");
            Assert.That(SnowGunIconsView.CellOf(SnowGunIconsView.Symbol.Stick, GunLight.Green, false, false), Is.Zero);
            Assert.That(SnowGunIconsView.CellOf(SnowGunIconsView.Symbol.FanTower, GunLight.Red, true, true), Is.EqualTo(47));
            Assert.That(SnowGunIconsView.DotCellOf(GunLight.Red), Is.EqualTo(50));
            Assert.That(SnowGunIconsView.DotCellOf(GunLight.Red), Is.LessThan(SnowGunIconsView.Columns * SnowGunIconsView.Rows));
            var atlas = Resources.Load<Texture2D>(SnowGunIconsView.AtlasResource);
            Assert.That(atlas, Is.Not.Null, "the atlas is in Resources");
            // Two texels to a screen pixel: 8 by 7 cells of 48 screen pixels.
            Assert.That(atlas.width, Is.EqualTo(SnowGunIconsView.Columns * (int)SnowGunIconsView.CellPixels * 2));
            Assert.That(atlas.height, Is.EqualTo(SnowGunIconsView.Rows * (int)SnowGunIconsView.CellPixels * 2));
            Assert.That(Resources.Load<Shader>(SnowGunIconsView.ShaderResource), Is.Not.Null, "the pin shader is in Resources");
        }

        GameObject _camGo;
        Camera _cam;
        SnowGunIconsView _view;

        [SetUp]
        public void SetUp()
        {
            _camGo = new GameObject("Icon test camera");
            _cam = _camGo.AddComponent<Camera>();
            _cam.fieldOfView = 40;
            _cam.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);   // looking along +z
            _view = new SnowGunIconsView { Visible = true };
        }

        [TearDown]
        public void TearDown()
        {
            _view.Dispose();
            Object.DestroyImmediate(_camGo);
        }

        static SnowGunIconsView.Icon At(ulong key, float z, GunStatus status) =>
            new SnowGunIconsView.Icon { Key = key, Model = GunModel.Stick20, Top = new Vector3(0, -3f, z), Status = status };

        void Build()
        {
            _cam.transform.position += Vector3.up * 1e-4f;   // the camera moved: the view rebuilds
            _view.Follow(_cam);
        }

        [Test]
        public void IconsFadeCloseInTurnToDotsFarOutAndShowTheAlert()
        {
            Assert.That(SnowGunIconsView.Fade(SnowGunIconsView.GoneBy), Is.EqualTo(0f), "gone within 200 ft");
            Assert.That(SnowGunIconsView.Fade(SnowGunIconsView.ShownFrom), Is.EqualTo(1f), "whole from 500 ft");
            Assert.That(SnowGunIconsView.GoneBy, Is.EqualTo(200 * 0.3048f).Within(0.01f));
            Assert.That(SnowGunIconsView.ShownFrom, Is.EqualTo(500 * 0.3048f).Within(0.01f));
            var ok = new GunStatus(GunLight.Green, false);
            _view.Set(new[] { At(1, 40, ok) });
            Build();
            Assert.That(_view.Quads, Is.Zero, "close in the model shows the gun");
            _view.Set(new[] { At(1, 400, ok) });
            Build();
            Assert.That(_view.Quads, Is.EqualTo(1));
            Assert.That(_view.CellAt(0), Is.EqualTo(SnowGunIconsView.CellOf(SnowGunIconsView.Symbol.Stick, GunLight.Green, false, false)));
            _view.Set(new[] { At(1, 400, new GunStatus(GunLight.Yellow, true)) });
            Build();
            Assert.That(_view.Quads, Is.EqualTo(1), "one pin, its \"!\" badge baked in");
            Assert.That(_view.CellAt(0), Is.EqualTo(SnowGunIconsView.CellOf(SnowGunIconsView.Symbol.Stick, GunLight.Yellow, true, false)));
            _view.Set(new[] { At(1, 2000, new GunStatus(GunLight.Yellow, true)) });
            Build();
            Assert.That(_view.Quads, Is.EqualTo(1), "far out: one dot, no \"!\"");
            Assert.That(_view.CellAt(0), Is.EqualTo(SnowGunIconsView.DotCellOf(GunLight.Yellow)));
        }

        [Test]
        public void BB123_WithDotsEveryGunIsADotAndTheHoveredOneItsPin()
        {
            var ok = new GunStatus(GunLight.Green, false);
            var shortOf = new GunStatus(GunLight.Yellow, true);
            _view.Set(new[] { At(1, 400, ok) });
            Build();
            int pin = SnowGunIconsView.CellOf(SnowGunIconsView.Symbol.Stick, GunLight.Green, false, false);
            Assert.That(_view.CellAt(0), Is.EqualTo(pin), "Pins: the look as it was");
            _view.Dots = true;
            Build();
            Assert.That(_view.Quads, Is.EqualTo(1));
            Assert.That(_view.CellAt(0), Is.EqualTo(SnowGunIconsView.DotCellOf(GunLight.Green)), "Dots: a dot up close too");
            _view.Hover(1);
            Build();
            Assert.That(_view.CellAt(0), Is.EqualTo(SnowGunIconsView.CellOf(SnowGunIconsView.Symbol.Stick, GunLight.Green, false, true)), "the gun under the pointer is its whole pin");
            _view.Hover(0);
            _view.Set(new[] { At(1, 400, shortOf) });
            Build();
            Assert.That(_view.CellAt(0), Is.EqualTo(SnowGunIconsView.AlertDotCellOf(GunLight.Yellow)), "a supply problem keeps its \"!\" on the dot");
            Assert.That(SnowGunIconsView.AlertDotCellOf(GunLight.Red), Is.LessThan(SnowGunIconsView.Columns * SnowGunIconsView.Rows), "the three \"!\" dots fit the atlas");
            Assert.That(SnowGunIconsView.AlertDotCellOf(GunLight.Green), Is.GreaterThan(SnowGunIconsView.DotCellOf(GunLight.Red)));
            _view.Set(new[] { At(1, 40, ok) });
            Build();
            Assert.That(_view.Quads, Is.Zero, "close in the model still takes over");
            // The pointer's reach is the pin's, so a 7 px dot is no harder to hit.
            _view.Set(new[] { At(7, 400, ok) });
            Build();
            var centre = new Vector2(_cam.pixelWidth / 2f, _cam.pixelHeight / 2f);
            var s = _cam.WorldToScreenPoint(new Vector3(0, 0, 400));
            Assert.That(_view.IconAt(_cam, new Vector2(s.x + SnowGunIconsView.PinPixels * 0.5f - 1, s.y), 0), Is.EqualTo(7UL));
            _view.Dots = false;
            Build();
            Assert.That(_view.CellAt(0), Is.EqualTo(pin), "back to Pins at once");
        }

        [Test]
        public void TheIconUnderThePointerPicksAndAHoveredOneStaysMarkedCloseIn()
        {
            var ok = new GunStatus(GunLight.Green, false);
            _view.Set(new[] { At(7, 400, ok), At(8, 40, ok) });
            Build();
            var centre = new Vector2(_cam.pixelWidth / 2f, _cam.pixelHeight / 2f);
            Assert.That(_view.IconAt(_cam, centre, 4), Is.EqualTo(7UL), "the faded near one doesn't pick: the far one does");
            Assert.That(_view.IconAt(_cam, centre + new Vector2(200, 0), 4), Is.Zero);
            _view.Hover(8);
            Build();
            Assert.That(_view.Quads, Is.EqualTo(2), "the hovered gun stays marked close in");
            Assert.That(_view.CellAt(1), Is.EqualTo(SnowGunIconsView.CellOf(SnowGunIconsView.Symbol.Stick, GunLight.Green, false, true)),
                "the hovered pin is drawn last, from its grown, cased cell");
        }

        [Test]
        public void APinTheGroundHidesIsLeftOutWholeAndDoesNotPick()
        {
            var ok = new GunStatus(GunLight.Green, false);
            _view.Set(new[] { At(7, 400, ok), At(8, 500, ok) });
            // The game gives the map names' sight test; here the ground hides everything past 450 m.
            _view.Sight = (eye, at) => at.z > 450;
            Build();
            Assert.That(_view.Quads, Is.EqualTo(1), "the hidden pin isn't drawn at all (no part of it)");
            var centre = new Vector2(_cam.pixelWidth / 2f, _cam.pixelHeight / 2f);
            Assert.That(_view.IconAt(_cam, centre, 4), Is.EqualTo(7UL));
            _view.Sight = (eye, at) => true;
            Build();
            Assert.That(_view.Quads, Is.Zero);
            Assert.That(_view.IconAt(_cam, centre, 4), Is.Zero, "a hidden pin doesn't pick");
            _view.Occlude = false;
            Build();
            Assert.That(_view.Quads, Is.EqualTo(2), "the capture's comparison: nothing hidden");
        }

        [Test]
        public void APipeTheGroundHidesIsNotDrawn()
        {
            var net = new SnowNetworkView(null) { Visible = true };
            try
            {
                var pipe = new SnowNetworkView.Pipe
                {
                    Id = 1, DiameterIn = 8,
                    Points = new[] { new Vector3(0, -3, 300), new Vector3(0, -3, 400), new Vector3(0, -3, 500), new Vector3(0, -3, 600) },
                };
                var marks = new[] { new SnowNetworkView.Mark { Id = 2, Kind = SnowNetworkView.MarkKind.Hydrant, At = new Vector3(0, -3, 600) } };
                net.Set(new[] { pipe }, marks);
                void Draw()
                {
                    _cam.transform.position += Vector3.up * 1e-4f;   // the camera moved: the view rebuilds
                    net.Follow(_cam);
                }
                Draw();
                int whole = net.VertexCount;
                Assert.That(whole, Is.GreaterThan(0));
                // The game gives the map names' sight test; here the ground hides everything past 450 m.
                net.Sight = (eye, at) => at.z > 450;
                Draw();
                Assert.That(net.VisibleVertexCount, Is.GreaterThan(0).And.LessThan(whole), "the near end shows, the far end and its hydrant don't");
                net.Sight = (eye, at) => true;
                Draw();
                Assert.That(net.VisibleVertexCount, Is.Zero, "all of it behind the ground: nothing drawn");
                net.Occlude = false;
                Draw();
                Assert.That(net.VisibleVertexCount, Is.EqualTo(whole), "the capture's comparison: nothing hidden");
            }
            finally { net.Dispose(); }
        }

        /// <summary>
        /// Bug Bash 2 BB137 (snowmaking drawing is slow): moving the camera lays the network's mesh out no more (the shader
        /// keeps its sizes in pixels, and the ground's hiding is a texture it reads); a change to the network or its look does.
        /// </summary>
        [Test]
        public void BB137_ACameraMoveLaysTheNetworkOutNoMore()
        {
            var net = new SnowNetworkView(null) { Visible = true };
            try
            {
                var pipe = new SnowNetworkView.Pipe
                {
                    Id = 1, DiameterIn = 8,
                    Points = new[] { new Vector3(0, -3, 300), new Vector3(0, -3, 400), new Vector3(0, -3, 500), new Vector3(0, -3, 600) },
                };
                net.Set(new[] { pipe }, new[] { new SnowNetworkView.Mark { Id = 2, Kind = SnowNetworkView.MarkKind.Hydrant, At = new Vector3(0, -3, 600) } });
                net.Follow(_cam);
                int builds = net.Builds, vertices = net.VertexCount;
                Assert.That(builds, Is.EqualTo(1));
                net.Sight = (eye, at) => at.z > 450;
                for (int i = 0; i < 30; i++)
                {
                    _cam.transform.position += new Vector3(3, 1, -2);
                    _cam.transform.Rotate(0, 2, 0);
                    net.Follow(_cam);
                }
                Assert.That(net.Builds, Is.EqualTo(builds), "thirty camera moves, and the ground hiding part of it: no layout");
                Assert.That(net.VertexCount, Is.EqualTo(vertices));
                Assert.That(net.VisibleVertexCount, Is.LessThan(vertices), "the far end is hidden all the same");
                // BB137 round 2: lighting a part (the hover) lays out only the lit parts' small mesh.
                int lits = net.LitBuilds;
                net.Light(new[] { new SnowId(1), new SnowId(2) });
                net.Follow(_cam);
                Assert.That(net.Builds, Is.EqualTo(builds), "lighting the pipe and the hydrant: the network isn't laid out");
                Assert.That(net.LitBuilds, Is.EqualTo(lits + 1));
                Assert.That(net.LitVertexCount, Is.GreaterThan(0).And.LessThan(vertices), "the glow and the disc alone");
                Assert.That(net.VertexCount, Is.EqualTo(vertices), "the network's own mesh is untouched");
                net.Light(null);
                net.Follow(_cam);
                Assert.That(net.LitVertexCount, Is.EqualTo(0));
                net.Map = SnowMap.Flow;
                net.Follow(_cam);
                Assert.That(net.Builds, Is.EqualTo(builds + 1), "a map switched on lays it out once");
            }
            finally { net.Dispose(); }
        }

        /// <summary>
        /// BB137: the patterns' scale (chevrons, dashes) is metres a pixel where the camera looks at the network, as the
        /// lines' own widths are worked out (the before-and-after pictures caught chevrons packed far too tight).
        /// </summary>
        [Test]
        public void BB137_ThePatternsScaleIsMetresAPixelWhereTheCameraLooks()
        {
            var net = new SnowNetworkView(null) { Visible = true };
            try
            {
                var pipe = new SnowNetworkView.Pipe { Id = 1, DiameterIn = 8, Points = Enumerable.Range(0, 41).Select(k => new Vector3(-200 + 10 * k, 0, 600)).ToArray() };
                net.Set(new[] { pipe }, new SnowNetworkView.Mark[0]);
                _cam.transform.position = new Vector3(0, 100, 500);
                _cam.transform.LookAt(new Vector3(0, 0, 600));
                net.Follow(_cam);
                float perPixel = 2 * Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / _cam.pixelHeight;
                // The pipe's middle is straight ahead, 141 m off; the points in view lie from there to a little further.
                Assert.That(net.RefPxNow, Is.InRange(perPixel * 141f, perPixel * 180f));
                // The camera just over the pipe's height, looking along it: the scale is still the pipe's distance, not
                // where the view meets a level plane a few metres ahead (the pictures' chevrons packed tight).
                _cam.transform.position = new Vector3(0, 2, 450);
                _cam.transform.LookAt(new Vector3(0, 0, 600));
                net.Follow(_cam);
                Assert.That(net.RefPxNow, Is.GreaterThan(perPixel * 140f));
            }
            finally { net.Dispose(); }
        }

        /// <summary>
        /// Bug Bash 2 BB104: a gun placed (a new set of pins, the camera still) tests only its own pin against the ground,
        /// and the pins that were there keep their answers; the same pins again, or one whose top the snow lifted a little,
        /// test nothing. Before, every set tested every pin again (each click, each solve, and once a second).
        /// </summary>
        [Test]
        public void BB104_ANewSetOfPinsTestsOnlyTheNewOnesAgainstTheGround()
        {
            var ok = new GunStatus(GunLight.Green, false);
            _view.Sight = (eye, at) => at.z > 450;
            _view.Set(new[] { At(7, 400, ok), At(8, 500, ok) });
            Build();
            Assert.That(_view.SightTests, Is.EqualTo(2), "the camera moved: both pins");
            Assert.That(_view.Quads, Is.EqualTo(1));

            _view.Set(new[] { At(7, 400, ok), At(8, 500, ok), At(9, 420, ok), At(10, 600, ok) });
            _view.Follow(_cam);
            Assert.That(_view.SightTests, Is.EqualTo(4), "two new pins, two tests");
            Assert.That(_view.Quads, Is.EqualTo(2), "the near new pin shows, the far one and the old hidden one don't");

            _view.Set(new[] { At(7, 400, ok), At(8, 500, ok), At(9, 420, ok), At(10, 600, ok) });
            _view.Follow(_cam);
            var lifted = At(9, 420, ok);
            lifted.Top += Vector3.up * 0.1f;   // 4 in of new snow under the gun
            _view.Set(new[] { At(7, 400, ok), At(8, 500, ok), lifted, At(10, 600, ok) });
            _view.Follow(_cam);
            Assert.That(_view.SightTests, Is.EqualTo(4), "the same pins, and one the snow lifted a little: nothing tested");

            _view.Set(new[] { At(7, 400, ok), At(8, 500, ok), At(9, 480, ok), At(10, 600, ok) });   // a gun moved 60 m
            _view.Follow(_cam);
            Assert.That(_view.SightTests, Is.EqualTo(5), "a pin that moved is tested where it stands now");
            Assert.That(_view.Quads, Is.EqualTo(1), "and it went behind the ground");

            _view.Set(new[] { At(8, 500, ok), At(9, 480, ok) });   // two guns removed
            _view.Follow(_cam);
            Assert.That(_view.SightTests, Is.EqualTo(5), "pins removed: the rest keep their answers");
            Assert.That(_view.Quads, Is.Zero);
            Build();
            Assert.That(_view.SightTests, Is.EqualTo(7), "the camera moved: every pin again");
        }

        /// <summary>BB104: the same for the pipe map: a hydrant added tests its own mark, a new solve of the same network
        /// (the same points again) nothing.</summary>
        [Test]
        public void BB104_ANewNetworkTestsOnlyItsNewSitesAgainstTheGround()
        {
            var net = new SnowNetworkView(null) { Visible = true };
            try
            {
                SnowNetworkView.Pipe Pipe() => new SnowNetworkView.Pipe
                {
                    Id = 1, DiameterIn = 8,
                    Points = new[] { new Vector3(0, -3, 300), new Vector3(0, -3, 400), new Vector3(0, -3, 500), new Vector3(0, -3, 600) },
                };
                SnowNetworkView.Mark Hydrant(ulong id, float z) => new SnowNetworkView.Mark { Id = id, Kind = SnowNetworkView.MarkKind.Hydrant, At = new Vector3(5, -3, z) };
                net.Sight = (eye, at) => at.z > 450;
                net.Set(new[] { Pipe() }, new[] { Hydrant(2, 350) });
                _cam.transform.position += Vector3.up * 1e-4f;
                net.Follow(_cam);
                Assert.That(net.SightTests, Is.EqualTo(5), "the camera moved: the pipe's four sites and the hydrant");
                int before = net.VisibleVertexCount;

                net.Set(new[] { Pipe() }, new[] { Hydrant(2, 350), Hydrant(3, 380), Hydrant(4, 550) });
                net.Follow(_cam);
                Assert.That(net.SightTests, Is.EqualTo(7), "two hydrants added, two tests");
                int withNear = net.VisibleVertexCount;
                Assert.That(withNear, Is.GreaterThan(before), "the near one shows");

                net.Set(new[] { Pipe() }, new[] { Hydrant(2, 350), Hydrant(3, 380), Hydrant(4, 550) });   // a new solve
                net.Follow(_cam);
                Assert.That(net.SightTests, Is.EqualTo(7), "the same network again: nothing tested");
                Assert.That(net.VisibleVertexCount, Is.EqualTo(withNear), "and the far hydrant and the pipe's far end stay hidden");

                net.Light(new[] { new SnowId(2) });
                net.Follow(_cam);
                Assert.That(net.SightTests, Is.EqualTo(7), "lighting a part tests nothing");
            }
            finally { net.Dispose(); }
        }

        // ---------------- the gun card ----------------

        static string Row(WaterCardModel m, string k) => m.Rows.FirstOrDefault(r => r.K == k).V;

        [Test]
        public void TheGunCardNamesItsTrailAndSaysWhenItWasSetByHand()
        {
            var n = new SnowNet { GroundFt = (x, y) => 0 };
            n.Water(0x77, 0);
            var house = n.House(0, 0, 0x77, PumpSpec.House);
            var line = n.Pipe(house, n.Node(SnowNodeKind.Junction, 1000, 0), 8);
            var onTrail = n.Gun(n.Tap(SnowNodeKind.Hydrant, line, 300, 0), GunOverride.On);
            var loose = n.Gun(n.Tap(SnowNodeKind.Hydrant, line, 600, 0), GunOverride.Auto, GunModel.Ground);
            var net = n.Network();
            const ulong Run = 42;
            var ids = new[] { onTrail.Id.Value, loose.Id.Value };
            var trails = new SimGunTrails(ids, new[] { Run, 0UL });
            string Name(ulong id) => id == Run ? "Gun Run" : null;

            var off = SnowCards.For(net, null, onTrail.Id, 0, null, false, null, Name, trails, id => id == Run ? false : (bool?)null).Value;
            Assert.That(Row(off, "Trail"), Is.EqualTo("Gun Run"));
            Assert.That(Row(off, "Set by hand"), Is.EqualTo("Gun Run has Make snow off"), "On by hand on an off trail");
            Assert.That(off.Icon, Is.EqualTo("s-gun-stick"));
            var on = SnowCards.For(net, null, onTrail.Id, 0, null, false, null, Name, trails, id => id == Run ? true : (bool?)null).Value;
            Assert.That(Row(on, "Set by hand"), Is.EqualTo("Gun Run is making snow"), "On is a hand setting on an on trail too (the switch gives Auto)");

            var free = SnowCards.For(net, null, loose.Id, 0, null, false, null, Name, trails, _ => null).Value;
            Assert.That(Row(free, "Trail"), Is.EqualTo("none: its snow lands on no trail"));
            Assert.That(Row(free, "Mode"), Is.EqualTo("Auto · by the weather (on no trail, no target)"));
            Assert.That(Row(free, "Set by hand"), Is.Null);
            Assert.That(free.Icon, Is.EqualTo("s-gun-ground"));
            Assert.That(free.IconColour, Is.EqualTo(SnowGunIconsView.ColourOf(GunLight.Yellow)), "Auto, not making snow: yellow");
        }
    }
}
