using System;
using System.Linq;
using System.Collections.Generic;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Edits;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Presentation;
using MountainPlanner.Presentation.Design;
using MountainPlanner.UI.Tools;
using MountainPlanner.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace MountainPlanner.Tests
{
    /// <summary>
    /// Task 4.15's Snowmaking tools without a scene (the solver's hand checks are Core's Snowmaking tests): the tray's five
    /// new tools, a pump house beside a source, a water line from it with hydrants every 100 ft, a booster pushing away from
    /// the house, guns hooked to hydrants and set On, the lasso's Auto/On/Off, and the Check tool's fixes.
    /// </summary>
    public sealed class SnowToolTests
    {
        const string TestPrefix = "MountainPlannerTest.P4-15.";
        const ulong Pond = 0x77;
        static readonly PointMm PondWater = PointMm.FromMetres(-60, 0);
        const double West = 500_000, North = 4_200_000, OriginX = West + 1500, OriginY = North - 1500;

        // BF7: the earthwork over the same slope, so the tools' commands grade their pads.
        sealed class Plane : IHeightSource
        {
            public double At(double x, double y) => 2000 + 0.15 * (y - OriginY);
        }

        sealed class Ground : IEarthworkHost
        {
            readonly DesignHistory _history;
            public Ground(DesignHistory history, DesignEarthwork earthwork) { _history = history; Earthwork = earthwork; }
            public void Start() { }
            public bool Ready => true;
            public DesignEarthwork Earthwork { get; }
            public EditedHeights Heights => new EditedHeights(new Plane(), Earthwork.Site.Lattice, _history.Terrain);
            public void ShowPending(List<double> segments) { }
            public void ClearPending() { }
            public MountainPlanner.Domain.Costs.ITreeCover Trees => null;
            public double ContourInterval => 12.192;
        }

        sealed class Slope : ITerrainSurface
        {
            public Rect Footprint => new Rect(-2000, -2000, 4000, 4000);
            public float HeightAt(float x, float z) => Footprint.Contains(new Vector2(x, z)) ? 2000 + 0.15f * z : float.NaN;
            public float LiftAt(float x, float z) => 0;
        }

        sealed class NullPreview : IToolPreview
        {
            public event Action Cleared;
            public void Line(int slot, Vector2[] xz, int count, PreviewInk ink, bool closed = false) { }
            public void Ring(int slot, Vector2 centre, float radiusMetres, PreviewInk ink) { }
            public void Dot(int slot, Vector2 at, PreviewInk ink) { }
            public void Hide(int slot) { }
            public void HideFrom(int slot) { }
            public void Clear() => Cleared?.Invoke();
        }

        /// <summary>A hill for the snow service: it climbs half a metre a metre to the east.</summary>
        sealed class Rise : IGroundHeights
        {
            public bool TryHeightMm(PointMm p, out int heightMm) { heightMm = (int)Math.Round(0.5 * p.X); return true; }
        }

        DesignHistory _design;
        ToolHost _host;
        bool _checkOn;
        MountainPlanner.UI.Hud.HudWindow _win;
        /// <summary>The snow service the tools are given (null: none, as before BB132's test).</summary>
        SnowService _snow;

        [SetUp]
        public void SetUp()
        {
            SettingsStore.Prefix = TestPrefix;
            KeyBindings.Reload();
            KeyBindings.ClearClaims();
            _design = new DesignHistory(DesignDocument.Empty(0x5EED_0415));
            _checkOn = false;
            _snow = null;
            Host(null);
        }

        void Host(IEarthworkHost ground)
        {
            _host?.Close();
            _host = new ToolHost(_ =>
            {
                var c = new ToolContext(_design, new NullPreview(), new Slope(), new Rect(-1500, -1500, 3000, 3000)) { Earthwork = ground };
                // One pond whose shore is the line x = −60 m.
                c.SourceNear = (p, reach) =>
                {
                    double d = Math.Max(0, p.X / 1000.0 + 60);
                    if (d * 1000 > reach) return null;
                    return new SourceNear(Pond, "Pond 1", new PointMm(Math.Min(p.X, PondWater.X), p.Y), d, true);
                };
                c.SetSnowCheck = on => _checkOn = on;
                c.Snow = () => _snow;
                c.SnowAllGuns = () => _checkOn;
                // SM-02 v5: a trail with Make snow off east of x = 60 m (its guns' patches land east of the gun).
                c.OffTrailUnderGun = (p, aim, model) => _offTrailEast && p.X > 60_000 ? "Gun Run" : null;
                return c;
            }, w => _win = w);
        }

        [TearDown]
        public void TearDown()
        {
            _host.Close();
            KeyBindings.ClearClaims();
            SettingsStore.Prefix = SettingsStore.DefaultPrefix;
            KeyBindings.Reload();
        }

        static ToolInput At(float x, float z, bool click = false)
        {
            var g = new Vector3(x, 2000 + 0.15f * z, z);
            return new ToolInput { HasGround = true, Ground = g, Point = DesignFrame.ToDesign(g), InCore = true, Click = click, MetresPerPixel = 0.5f };
        }

        void Click(float x, float z) { _host.Tick(At(x, z, click: true)); _host.Tick(default); }

        SnowNetwork Net => _design.Document.Snow;

        /// <summary>Ticks the host (which hands finished analyses over) until the condition holds, or fails after 10 s.</summary>
        void Settle(Func<bool> done)
        {
            var until = DateTime.UtcNow.AddSeconds(10);
            while (!done())
            {
                Assert.That(DateTime.UtcNow, Is.LessThan(until), "the analysis never came back");
                System.Threading.Thread.Sleep(5);
                _host.Tick(default);
            }
        }

        PumpHouse BuildHouse()
        {
            Assert.That(_host.Choose(PumpHouseTool.ToolId), Is.True);
            Click(-40, 0);    // 40 m from the shore: within 300 ft; one click places it (4.32 BP-03)
            var tool = (PumpHouseTool)_host.Active;
            Assert.That(tool.Reviewing, Is.True);
            Assert.That(tool.Source, Is.EqualTo(Pond));
            var r = _host.Confirm(WorkStage.Built);
            Assert.That(r != null && r.Accepted, Is.True, r?.Reason);
            return Net.Houses.Single();
        }

        SnowPipe BuildLine(bool ground = false)
        {
            Assert.That(_host.Choose(WaterLineTool.ToolId), Is.True);
            Click(-40, 0);     // on the house: snaps to it
            Click(200, 0);
            _host.Tick(new ToolInput { Keys = ToolKeys.Next });
            var line = (WaterLineTool)_host.Active;
            Assert.That(line.Reviewing, Is.True);
            Settle(() => line.Last != null && !line.Solving);   // its readout comes off the main thread (CF-03)
            if (!ground) Assert.That(line.Last.NoGround, Is.True, "no mountain here: the figures wait, the line can still be laid");
            var r = _host.Confirm(WorkStage.Built);
            Assert.That(r != null && r.Accepted, Is.True, r?.Reason);
            return Net.Pipes.Single();
        }

        [Test]
        public void TheSnowmakingTrayHasItsFiveNetworkTools()
        {
            foreach (var id in new[] { PumpHouseTool.ToolId, WaterLineTool.ToolId, InlinePumpTool.ToolId, SnowGunTool.ToolId, CheckNetworkTool.ToolId })
                Assert.That(ToolCatalog.IsLive(id), Is.True, id);
            // W stays the camera's: the Water line takes the tray's N, and every tray letter is free of the camera's keys.
            Assert.That(KeyBindings.Get(GameAction.SnowPumpHouse, 0), Is.EqualTo(new KeyChord(UnityEngine.InputSystem.Key.P)));
            Assert.That(KeyBindings.Get(GameAction.SnowInlinePump, 0), Is.EqualTo(new KeyChord(UnityEngine.InputSystem.Key.I)));
            Assert.That(KeyBindings.Get(GameAction.SnowCheck, 0), Is.EqualTo(new KeyChord(UnityEngine.InputSystem.Key.K)));
        }

        [Test]
        public void HY01_APumpHouseStandsBesideItsSourceOrIsPipeFed()
        {
            // HY-11 (task 4.16): 160 m from the shore is past the 300 ft reach, so the house is a pipe-fed booster, not refused.
            Assert.That(_host.Choose(PumpHouseTool.ToolId), Is.True);
            Click(100, 0);
            var far = (PumpHouseTool)_host.Active;
            Assert.That(far.Reviewing, Is.True);
            Assert.That(far.Source, Is.EqualTo(0UL), "no water in reach: fed by a pipe at its inlet");
            _host.Close();
            var h = BuildHouse();
            Assert.That(h.Source, Is.EqualTo(Pond));
            Assert.That(h.CompressorCfm, Is.EqualTo(SnowRules.DefaultCompressorCfm));
            Assert.That(Net.Nodes.Count(n => n.Kind == SnowNodeKind.House), Is.EqualTo(1));
        }

        [Test]
        public void AWaterLineLaysAGunBesideEveryHydrantWhenAGunIsChosen()
        {
            // Owner 2026-12-15: the hydrant run's "Gun" list (None by default: BuildLine lays no gun).
            BuildHouse();
            Assert.That(_host.Choose(WaterLineTool.ToolId), Is.True);
            Click(-40, 0);
            Click(200, 0);
            _host.Tick(new ToolInput { Keys = ToolKeys.Next });
            var line = (WaterLineTool)_host.Active;
            Assert.That(line.Reviewing, Is.True);
            Settle(() => line.Last != null && !line.Solving);
            Assert.That(line.GunsToLay, Is.EqualTo(0), "None by default");
            line.SetGuns(GunModel.Stick20);
            _host.Tick(default);
            Settle(() => line.Last != null && !line.Solving);
            Assert.That(line.GunsToLay, Is.GreaterThan(1));
            long before = _design.Revision;
            var r = _host.Confirm(WorkStage.Built);
            Assert.That(r != null && r.Accepted, Is.True, r?.Reason);
            Assert.That(_design.Revision, Is.EqualTo(before + 1), "the line, its hydrants and its guns are one step");
            int hydrants = Net.Nodes.Count(n => n.Kind == SnowNodeKind.Hydrant);
            Assert.That(Net.Guns.Count, Is.EqualTo(hydrants), "a gun for every hydrant");
            foreach (var gun in Net.Guns)
            {
                var h = Net.FindNode(gun.Hydrant);
                Assert.That(h, Is.Not.Null, "hooked up");
                Assert.That(gun.Model, Is.EqualTo(GunModel.Stick20));
                Assert.That(gun.At.Y - h.At.Y, Is.EqualTo(3_048), "on the left of a line running east: north of it");
                Assert.That(gun.AimCentideg, Is.EqualTo(0), "aimed north, away from the line");
            }
            Assert.That(_design.Undo(), Is.True);
            Assert.That(Net.Pipes.Count, Is.EqualTo(0), "one undo takes the line");
            Assert.That(Net.Guns.Count, Is.EqualTo(0), "and its guns");
        }

        [Test]
        public void HY03_AWaterLineFromTheHouseHasHydrantsEvery100Feet()
        {
            BuildHouse();
            var pipe = BuildLine();
            Assert.That(pipe.DiameterIn, Is.EqualTo(8), "8 in by default");
            var from = Net.FindNode(pipe.From);
            Assert.That(from.Kind, Is.EqualTo(SnowNodeKind.House), "it starts on the house it was clicked on");
            // About 240 m less the house's half-length: hydrants every 30.48 m, both ends included.
            int hydrants = Net.Nodes.Count(n => n.Kind == SnowNodeKind.Hydrant);
            double lengthFt = SnowGeometry.Length(pipe.Route) / 304.8;
            Assert.That(hydrants, Is.InRange((int)(lengthFt / 100) - 1, (int)(lengthFt / 100) + 2), $"{lengthFt:0} ft of line");
        }

        [Test]
        public void BF7_APumpHouseAndABoosterBringTheirPadsAsOneUndoStepEach()
        {
            var earthwork = new DesignEarthwork(new Plane(), new EarthworkSite(new EditLattice(West, North), OriginX, OriginY));
            earthwork.Prime(_design.Document, TerrainEdits.Empty);
            Host(new Ground(_design, earthwork));

            var bare = _design.Terrain;
            var house = BuildHouse();
            Assert.That(_design.Terrain, Is.Not.SameAs(bare), "the pump house's pad came with it (it was null terrain before BF7)");
            Assert.That(earthwork.DetailOf(house.Id.Value), Is.InstanceOf<BuildingPad>(), "and the fold took it");
            var withHouse = _design.Terrain;

            BuildLine(ground: true);
            var afterLine = _design.Terrain;
            Assert.That(_host.Choose(InlinePumpTool.ToolId), Is.True);
            Click(85, 0);
            var pump = Net.Nodes.SingleOrDefault(n => n.Kind == SnowNodeKind.Pump);
            if (pump == null) { Click(100, 0); pump = Net.Nodes.SingleOrDefault(n => n.Kind == SnowNodeKind.Pump); }
            Assert.That(pump, Is.Not.Null, "a booster on the line");
            Assert.That(_design.Terrain, Is.Not.SameAs(afterLine), "the inline pump's pad came with it");
            Assert.That(earthwork.DetailOf(pump.Id.Value), Is.InstanceOf<BuildingPad>());

            Assert.That(_design.Undo(), Is.True);
            Assert.That(_design.Terrain, Is.SameAs(afterLine), "Ctrl+Z takes the booster's pad back with it");
            Assert.That(_design.Undo(), Is.True);
            Assert.That(_design.Undo(), Is.True);
            Assert.That(_design.Terrain, Is.SameAs(bare), "and the house's");
            Assert.That(withHouse, Is.Not.SameAs(bare));
        }

        /// <summary>
        /// Bug Bash 2 BB132 (HY-05 v3): the Inline pump tool's message is the answer for the spot under the pointer. Up a
        /// climbing line the line's own pressure falls, so the message changes as the pointer moves, comes back when the
        /// pointer does, and hovering places nothing.
        /// </summary>
        [Test]
        public void BB132_TheBoosterToolsMessageFollowsThePointer()
        {
            BuildHouse();
            BuildLine();
            _snow = new SnowService(new Rise(), _ => -20_000);
            Assert.That(_host.Choose(InlinePumpTool.ToolId), Is.True);
            var tool = (InlinePumpTool)_host.Active;
            var said = new List<(float X, string Text)>();
            for (float x = 20; x <= 190; x += 5)
            {
                _host.Tick(At(x, 0));
                if (!string.IsNullOrEmpty(tool.Message)) said.Add((x, tool.Message));
            }
            Assert.That(said.Count, Is.GreaterThan(4), "a message at most spots along the line");
            StringAssert.StartsWith("Adds 300 psi here: ", said[0].Text);
            Assert.That(said[said.Count - 1].Text, Is.Not.EqualTo(said[0].Text), "higher up the line carries less: another answer");
            Assert.That(said.Select(s => s.Text).Distinct().Count(), Is.GreaterThan(4), "and it changes along the way");
            _host.Tick(At(said[0].X, 0));
            Assert.That(tool.Message, Is.EqualTo(said[0].Text), "back at the first spot, the first answer");
            Assert.That(Net.Nodes.Any(n => n.Kind == SnowNodeKind.Pump), Is.False, "hovering places nothing");
        }

        /// <summary>
        /// Owner 2026-12-16: "user should get to choose horsepower prior to placing" and "ensure boosters can be flipped
        /// prior to placing". The tool's horsepower and direction go into the booster the click places; the direction
        /// goes back to "away" for the next one, the horsepower stays.
        /// </summary>
        [Test]
        public void TheBoosterToolPlacesTheHorsepowerAndDirectionChosen()
        {
            BuildHouse();
            BuildLine();
            Assert.That(_host.Choose(InlinePumpTool.ToolId), Is.True);
            var tool = (InlinePumpTool)_host.Active;
            Assert.That(tool.Spec, Is.EqualTo(PumpSpec.Booster), "250 hp until another is chosen");
            tool.SetHp(750);
            _host.Tick(new ToolInput { Keys = ToolKeys.Next });   // Enter: flipped before placing
            Click(85, 0);
            var pump = Net.Nodes.SingleOrDefault(n => n.Kind == SnowNodeKind.Pump);
            if (pump == null) { Click(100, 0); pump = Net.Nodes.SingleOrDefault(n => n.Kind == SnowNodeKind.Pump); }
            Assert.That(pump, Is.Not.Null, "a booster on the line");
            Assert.That(pump.Pump, Is.EqualTo(new PumpSpec(750, 850, 300, true)));
            Assert.That(pump.Forward, Is.False, "flipped: it pushes towards the pump house");
            Assert.That(tool.Spec.Hp, Is.EqualTo(750), "the size stays for the next booster");
            tool.SetHp(99_999);
            Assert.That(tool.Spec.Hp, Is.EqualTo(SnowRules.MaxBoosterHp));
            tool.SetHp(0);
            Assert.That(tool.Spec.Hp, Is.EqualTo(SnowRules.MinBoosterHp));
        }

        /// <summary>
        /// Owner 2026-12-16: the pump house's pump is sized before placing; a bigger pump takes floor from the compressor
        /// (HY-11). And the Water flow map's floor: under the least water one gun draws, a flow draws as no flow.
        /// </summary>
        [Test]
        public void ThePumpHouseToolPlacesTheHorsepowerChosen()
        {
            Assert.That(_host.Choose(PumpHouseTool.ToolId), Is.True);
            var tool = (PumpHouseTool)_host.Active;
            Assert.That(tool.Spec, Is.EqualTo(PumpSpec.House));
            tool.SetHp(4000);
            Click(-40, 0);
            Assert.That(tool.Reviewing, Is.True);
            var r = _host.Confirm(WorkStage.Built);
            Assert.That(r != null && r.Accepted, Is.True, r?.Reason);
            var node = SnowRules.NodeOfHouse(Net, Net.Houses.Single().Id);
            Assert.That(node.Pump, Is.EqualTo(new PumpSpec(4000, 850, 600, true)));
            Assert.That(Net.Houses.Single().CompressorCfm, Is.LessThanOrEqualTo(SnowRules.MaxCfmFor(4000)), "the compressor came down to fit the floor");

            int gun = GunCatalog.LeastStageGpm;
            Assert.That(gun, Is.EqualTo(10), "the smallest gun's lowest stage");
            var none = MountainPlanner.Presentation.Snowmaking.SnowMapColours.NoWater;
            Assert.That(MountainPlanner.Presentation.Snowmaking.SnowMapColours.Flow(gun - 1, gun), Is.EqualTo(none));
            Assert.That(MountainPlanner.Presentation.Snowmaking.SnowMapColours.Flow(gun, gun), Is.Not.EqualTo(none));
            Assert.That(MountainPlanner.Presentation.Snowmaking.SnowMapColours.Flow(gun - 1), Is.Not.EqualTo(none), "All water: every flow draws");
        }

        [Test]
        public void HY05_ABoosterPushesAwayFromThePumpHouse()
        {
            BuildHouse();
            var pipe = BuildLine();
            Assert.That(_host.Choose(InlinePumpTool.ToolId), Is.True);
            Click(85, 0);   // between hydrants (they're 30.5 m apart from the house's wall)
            var pump = Net.Nodes.SingleOrDefault(n => n.Kind == SnowNodeKind.Pump);
            if (pump == null)
            {
                Click(100, 0);   // too near a hydrant: try another spot
                pump = Net.Nodes.SingleOrDefault(n => n.Kind == SnowNodeKind.Pump);
            }
            Assert.That(pump, Is.Not.Null, "a booster on the line");
            // The route runs from the house eastward, so "away from the house" is along the route.
            Assert.That(pump.Forward, Is.True);
            Assert.That(pump.Pump, Is.EqualTo(PumpSpec.Booster));
        }

        /// <summary>A switch button's own click, as the player's (the window here has no panel to route a pointer).</summary>
        static void Press(Button b) =>
            typeof(Clickable).GetMethod("Invoke", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                null, new[] { typeof(EventBase) }, null).Invoke(b.clickable, new object[] { null });

        static int Lit(VisualElement win, string option, int count)
        {
            int lit = -1, n = 0;
            for (int i = 0; i < count; i++)
                if (win.Q<Button>($"toolwin-opt-{option}-{i}").ClassListContains("mp-seg__opt--on")) { lit = i; n++; }
            return n == 1 ? lit : -1 - n;
        }

        [Test]
        public void BB94_AClickedChoiceIsTheOneLit()
        {
            Assert.That(_host.Choose(SnowGunTool.ToolId), Is.True);
            Assert.That(Lit(_win, "model", 6), Is.EqualTo((int)GunModel.Stick20), "the tool opens on the 20 ft stick");
            foreach (int pick in new[] { (int)GunModel.SuperLynx, (int)GunModel.Stick10, (int)GunModel.SuperLynxTower })
            {
                Press(_win.Q<Button>($"toolwin-opt-model-{pick}"));
                Assert.That(Lit(_win, "model", 6), Is.EqualTo(pick), $"Model: the {pick} choice is lit, and only it");
            }
            Press(_win.Q<Button>("toolwin-opt-new-1"));
            Assert.That(Lit(_win, "new", 2), Is.EqualTo(1), "New guns: On is lit");
            // Another tool's switch, through the same window code: the booster's direction.
            Assert.That(_host.Choose(InlinePumpTool.ToolId), Is.True);
            Press(_win.Q<Button>("toolwin-opt-dir-1"));
            Assert.That(Lit(_win, "dir", 2), Is.EqualTo(1), "Pushes: Towards it is lit");
        }

        [Test]
        public void SG04_GunsHookToTheNearestFreeHydrantAndStartOnAuto()
        {
            BuildHouse();
            BuildLine();
            Assert.That(_host.Choose(SnowGunTool.ToolId), Is.True);
            var hydrant = Net.Nodes.Where(n => n.Kind == SnowNodeKind.Hydrant).OrderBy(n => n.At.X).Skip(2).First();
            Click(hydrant.At.X / 1000f + 1, hydrant.At.Y / 1000f - 4);
            var gun = Net.Guns.Single();
            Assert.That(gun.Hydrant, Is.EqualTo(hydrant.Id));
            Assert.That(gun.Override, Is.EqualTo(GunOverride.Auto), "new guns run by their trail's schedule (4.16 commit 3)");
            Assert.That(gun.Model, Is.EqualTo(GunModel.Stick20));
            // Fill hydrants: a gun beside every free hydrant of the line, in one step.
            var tool = (SnowGunTool)_host.Active;
            tool.Choose(GunModel.Stick30, 1);
            Click(50, 0);
            int hydrants = Net.Nodes.Count(n => n.Kind == SnowNodeKind.Hydrant);
            Assert.That(Net.Guns.Count, Is.EqualTo(hydrants));
            Assert.That(Net.Guns.All(g => !g.Hydrant.IsNone), Is.True);
            // Select: set them all Off together, one undo step.
            tool.Choose(GunModel.Stick30, 2);
            tool.Pick(Net.Guns.Select(g => g.Id));
            long rev = _design.Revision;
            var off = new SetGunOverride(_design.Revision, Net.Guns.Select(g => g.Id).ToList(), GunOverride.Off);
            Assert.That(_design.Submit(off, null).Accepted, Is.True);
            Assert.That(Net.Guns.All(g => g.Override == GunOverride.Off), Is.True);
            Assert.That(_design.Revision, Is.EqualTo(rev + 1));
        }

        bool _offTrailEast;

        [Test]
        public void SM02_ANewGunOnATrailWithMakeSnowOffStartsOff()
        {
            BuildHouse();
            BuildLine();
            _offTrailEast = true;
            Assert.That(_host.Choose(SnowGunTool.ToolId), Is.True);
            var hydrants = Net.Nodes.Where(n => n.Kind == SnowNodeKind.Hydrant).OrderBy(n => n.At.X).ToList();
            var west = hydrants.First(h => h.At.X < 60_000);
            var east = hydrants.Last(h => h.At.X > 60_000);
            Click(west.At.X / 1000f + 1, west.At.Y / 1000f - 4);
            Click(east.At.X / 1000f + 1, east.At.Y / 1000f - 4);
            Assert.That(Net.Guns.Single(g => g.Hydrant == west.Id).Override, Is.EqualTo(GunOverride.Auto), "on no off trail: the New guns setting");
            Assert.That(Net.Guns.Single(g => g.Hydrant == east.Id).Override, Is.EqualTo(GunOverride.Off), "its trail has Make snow off: starts Off");
            // Fill hydrants: each gun by its own trail, one step.
            var tool = (SnowGunTool)_host.Active;
            tool.Choose(GunModel.Stick20, 1);
            Click(50, 0);
            Assert.That(Net.Guns.Where(g => g.At.X > 60_000).All(g => g.Override == GunOverride.Off), Is.True);
            Assert.That(Net.Guns.Where(g => g.At.X < 60_000).All(g => g.Override == GunOverride.Auto), Is.True);
            _offTrailEast = false;
        }

        [Test]
        public void TheGunInHandTurnsWithCtrlWheelLikeABuilding()
        {
            // Task 4.16 (owner 2026-12-02: "make it so I can rotate placing guns like buildings").
            BuildHouse();
            BuildLine();
            Assert.That(_host.Choose(SnowGunTool.ToolId), Is.True);
            var tool = (SnowGunTool)_host.Active;
            var hydrants = Net.Nodes.Where(n => n.Kind == SnowNodeKind.Hydrant).OrderBy(n => n.At.X).ToList();
            Click(hydrants[2].At.X / 1000f + 1, hydrants[2].At.Y / 1000f - 4);
            int across = Net.Guns.Single().AimCentideg;
            // One Ctrl+wheel notch up: 15° anticlockwise seen from above, as a building turns (BP-03).
            var turn = At(hydrants[3].At.X / 1000f + 1, hydrants[3].At.Y / 1000f - 4);
            turn.TurnNotches = 1;
            _host.Tick(turn);
            Assert.That(tool.TurnCentideg, Is.EqualTo(36_000 - PlaceBuildingTool.NotchCentideg));
            Click(hydrants[3].At.X / 1000f + 1, hydrants[3].At.Y / 1000f - 4);
            var second = Net.Guns.Single(g => g.Hydrant == hydrants[3].Id);
            Assert.That(second.AimCentideg, Is.EqualTo((across - PlaceBuildingTool.NotchCentideg + 36_000) % 36_000), "the same side, turned 15°");
            // Fill turns every gun it adds the same way.
            tool.Choose(GunModel.Stick20, 1);
            Assert.That(tool.TurnCentideg, Is.EqualTo(36_000 - PlaceBuildingTool.NotchCentideg), "the turn holds while the tool is armed");
        }

        [Test]
        public void TheLinesFreeEndGetsAHydrantAndTheGunToolAddsOneAnywhere()
        {
            BuildHouse();
            var pipe = BuildLine();
            var end = Net.FindNode(pipe.To);
            Assert.That(end.Kind, Is.EqualTo(SnowNodeKind.Hydrant), "the dead end gets a hydrant (owner 2026-11-19)");
            int before = Net.HydrantsOn(pipe.Id).Count;
            Assert.That(_host.Choose(SnowGunTool.ToolId), Is.True);
            var tool = (SnowGunTool)_host.Active;
            tool.Choose(GunModel.Stick20, 3);
            // Midway between the first two spaced hydrants, on the line.
            var spaced = Net.TapsOn(pipe.Id).OrderBy(n => n.At.X).ToList();
            float x = (spaced[0].At.X + spaced[1].At.X) / 2000f;
            Click(x, 0);
            Assert.That(Net.HydrantsOn(pipe.Id).Count, Is.EqualTo(before + 1), "a hydrant where it was clicked");
            Click(spaced[2].At.X / 1000f, 0);
            Assert.That(Net.HydrantsOn(pipe.Id).Count, Is.EqualTo(before + 1), "too near another hydrant: refused");
        }

        [Test]
        public void HY09_CheckTurnsTheEveryGunSolveOnAndOffAndFixesAPump()
        {
            BuildHouse();
            var pipe = BuildLine();
            // A booster pushing back at its pump house (diagnostic 7): Check's fix flips it.
            var tap = new AddSnowTap(_design.Revision, SnowNodeKind.Pump, pipe.Id, PointMm.FromMetres(85, 0), forward: false, PumpSpec.Booster);
            var r = _design.Submit(tap, null);
            if (!r.Accepted) r = _design.Submit(new AddSnowTap(_design.Revision, SnowNodeKind.Pump, pipe.Id, PointMm.FromMetres(100, 0), false, PumpSpec.Booster), null);
            Assert.That(r.Accepted, Is.True, r.Reason);
            Assert.That(_host.Choose(CheckNetworkTool.ToolId), Is.True);
            Assert.That(_checkOn, Is.False, "Current Plan by default");
            ((CheckNetworkTool)_host.Active).Read(true);
            Assert.That(_checkOn, Is.True);
            _host.Close();
            // Bug Bash 2 BB123 part 2: one Guns choice with Analysis › Snowmaking's maps; it holds when the tool closes (the
            // game asks for the every-gun solve only while something shows it) and the tool opens on it.
            Assert.That(_checkOn, Is.True, "the Guns choice holds");
            Assert.That(_host.Choose(CheckNetworkTool.ToolId), Is.True);
            Assert.That(_checkOn, Is.True, "the tool opens on All Guns");
            ((CheckNetworkTool)_host.Active).Read(false);
            _host.Close();
            Assert.That(_checkOn, Is.False);
            var pump = Net.Nodes.Single(n => n.Kind == SnowNodeKind.Pump);
            var flip = new EditSnowPump(_design.Revision, pump.Id, pump.Pump, !pump.Forward);
            Assert.That(_design.Submit(flip, null).Accepted, Is.True);
            Assert.That(Net.FindNode(pump.Id).Forward, Is.True);
        }

        // ---------- Bug Bash 2 BB105: taking parts out ----------

        SnowId _under;

        /// <summary>The Remove tool with the part "under the pointer" set by the test (the game picks it as the cards do).</summary>
        RemoveWaterTool RemoveTool()
        {
            Assert.That(_host.Choose(RemoveWaterTool.ToolId), Is.True);
            _host.Context.SnowUnderPointer = () => _under;
            return (RemoveWaterTool)_host.Active;
        }

        int FillGuns()
        {
            Assert.That(_host.Choose(SnowGunTool.ToolId), Is.True);
            ((SnowGunTool)_host.Active).Choose(GunModel.Stick20, 1);
            Click(50, 0);
            Assert.That(Net.Guns.Count, Is.GreaterThan(3));
            Assert.That(Net.Guns.All(g => !g.Hydrant.IsNone), Is.True);
            return Net.Guns.Count;
        }

        [Test]
        public void BB105_TheRemoveToolTakesAGunOnOneClickAndALineWithItsGunsOnTwo()
        {
            BuildHouse();
            var pipe = BuildLine();
            int guns = FillGuns();
            var tool = RemoveTool();
            _under = Net.Guns.First().Id;
            Click(300, 300);
            Assert.That(Net.Guns.Count, Is.EqualTo(guns - 1), "a gun goes on the click");
            long rev = _design.Revision;
            _under = pipe.Id;
            Click(300, 300);
            Assert.That(tool.SnowArmed, Is.EqualTo(pipe.Id), "the first click on a line selects it");
            Assert.That(Net.Pipes.Count, Is.EqualTo(1));
            Assert.That(_design.Revision, Is.EqualTo(rev));
            Click(300, 300);
            Assert.That(Net.Pipes, Is.Empty, "the second click removes it");
            Assert.That(Net.Guns, Is.Empty, "Guns too is on: its guns went with it");
            Assert.That(Net.Nodes.Any(n => n.Kind == SnowNodeKind.Hydrant), Is.False, "and its hydrants");
            Assert.That(Net.Houses.Count, Is.EqualTo(1), "the pump house stays");
            Assert.That(_design.Revision, Is.EqualTo(rev + 1), "one step");
            Assert.That(tool.SnowArmed.IsNone, Is.True);
            Assert.That(_design.Undo(), Is.True);
            Assert.That(Net.Pipes.Count, Is.EqualTo(1), "one Ctrl+Z puts the line back");
            Assert.That(Net.Guns.Count, Is.EqualTo(guns - 1), "with its guns");
            Assert.That(Net.Guns.All(g => !g.Hydrant.IsNone), Is.True, "hooked as they were");
        }

        [Test]
        public void BB105_WithGunsTooOffALinesGunsStayUnhookedAndEnterRemoves()
        {
            BuildHouse();
            var pipe = BuildLine();
            int guns = FillGuns();
            var tool = RemoveTool();
            tool.WithGuns = false;
            _under = pipe.Id;
            Click(300, 300);
            Assert.That(tool.SnowArmed, Is.EqualTo(pipe.Id));
            Assert.That(tool.Escape(), Is.EqualTo(ToolBackOut.Stepped), "Esc keeps it");
            Assert.That(tool.SnowArmed.IsNone, Is.True);
            Assert.That(Net.Pipes.Count, Is.EqualTo(1));
            Click(300, 300);
            _under = SnowId.None;
            _host.Tick(new ToolInput { Keys = ToolKeys.Next });   // Enter
            Assert.That(Net.Pipes, Is.Empty);
            Assert.That(Net.Guns.Count, Is.EqualTo(guns), "the guns stay where they stand");
            Assert.That(Net.Guns.All(g => g.Hydrant.IsNone), Is.True, "unhooked");
        }

        [Test]
        public void BB105_AHydrantGoesOnAClickAndALinesEndDoesNotGoAlone()
        {
            BuildHouse();
            var pipe = BuildLine();
            FillGuns();
            var tool = RemoveTool();
            var tap = Net.TapsOn(pipe.Id).First(t => t.Kind == SnowNodeKind.Hydrant);
            var gun = Net.GunOn(tap.Id);
            _under = tap.Id;
            Click(300, 300);
            Assert.That(Net.FindNode(tap.Id), Is.Null, "a hydrant goes on the click");
            Assert.That(Net.FindGun(gun.Id), Is.Null, "with its gun (Guns too)");
            int nodes = Net.Nodes.Count;
            _under = pipe.To;   // the free end's hydrant
            Click(300, 300);
            Assert.That(Net.Nodes.Count, Is.EqualTo(nodes));
            StringAssert.Contains("remove the line", _host.Context.Window.Message);
            // A pump house: selected first, then gone, its line left on a junction.
            var house = Net.Houses.Single();
            _under = house.Id;
            Click(300, 300);
            Assert.That(tool.SnowArmed, Is.EqualTo(house.Id));
            Click(300, 300);
            Assert.That(Net.Houses, Is.Empty);
            Assert.That(Net.Pipes.Count, Is.EqualTo(1), "its line stays");
        }

        [Test]
        public void BB105_ADoubleClickPlacesOneGunAndTheLassoRemovesGuns()
        {
            BuildHouse();
            BuildLine();
            Assert.That(_host.Choose(SnowGunTool.ToolId), Is.True);
            var tool = (SnowGunTool)_host.Active;
            var hydrant = Net.Nodes.Where(n => n.Kind == SnowNodeKind.Hydrant).OrderBy(n => n.At.X).Skip(2).First();
            float x = hydrant.At.X / 1000f + 1, z = hydrant.At.Y / 1000f - 4;
            Click(x, z);
            Click(x, z);
            Assert.That(Net.Guns.Count, Is.EqualTo(1), "the second click of a double click places nothing");
            StringAssert.Contains("already stands", _host.Context.Window.Message);
            Click(x + 0.5f, z);
            Assert.That(Net.Guns.Count, Is.EqualTo(1), "nor half a metre away");
            tool.Choose(GunModel.Stick20, 1);
            Click(50, 0);
            int guns = Net.Guns.Count;
            Assert.That(guns, Is.GreaterThan(3));
            tool.Choose(GunModel.Stick20, 2);
            tool.Pick(Net.Guns.Take(3).Select(g => g.Id).ToList());
            long rev = _design.Revision;
            tool.RemovePicked();
            Assert.That(Net.Guns.Count, Is.EqualTo(guns - 3), "the lasso's Remove takes its guns");
            Assert.That(_design.Revision, Is.EqualTo(rev + 1), "in one step");
            Assert.That(tool.Picked, Is.Empty);
            Assert.That(Net.Nodes.Count(n => n.Kind == SnowNodeKind.Hydrant && Net.GunOn(n.Id) == null), Is.GreaterThanOrEqualTo(3), "their hydrants are free again");
        }

        // ---------- Bug Bash 2, faster gun placement (owner 2026-12-15) ----------

        List<SnowNode> Hydrants() => Net.Nodes.Where(n => n.Kind == SnowNodeKind.Hydrant).OrderBy(n => n.At.X).ToList();

        static ToolInput Held(float x, float z, float screenX, bool press = false)
        {
            var i = At(x, z, press);
            i.Drag = true;
            i.Screen = new Vector2(screenX, 0);
            return i;
        }

        static ToolInput LetGo(float x, float z, float screenX)
        {
            var i = At(x, z);
            i.Release = true;
            i.Screen = new Vector2(screenX, 0);
            return i;
        }

        [Test]
        public void Placement_AddHydrantBringsAHydrantWithTheGun()
        {
            BuildHouse();
            BuildLine();
            FillGuns();   // every hydrant has its gun: none is free
            var tool = (SnowGunTool)_host.Active;
            tool.Choose(GunModel.Stick20, 0);
            var hs = Hydrants();
            int hydrants = hs.Count, guns = Net.Guns.Count;
            float between = (hs[2].At.X + hs[3].At.X) / 2000f, next = (hs[4].At.X + hs[5].At.X) / 2000f;

            Click(between, -6);
            Assert.That(Net.Guns.Count, Is.EqualTo(guns + 1));
            Assert.That(Hydrants().Count, Is.EqualTo(hydrants), "unticked: no hydrant comes with it");
            Assert.That(Net.Guns.Count(g => g.Hydrant.IsNone), Is.EqualTo(1), "so it stands unhooked");

            tool.SetAddHydrant(true);
            long rev = _design.Revision;
            Click(next, -6);
            Assert.That(Net.Guns.Count, Is.EqualTo(guns + 2));
            Assert.That(Hydrants().Count, Is.EqualTo(hydrants + 1), "ticked: a new hydrant on the line");
            Assert.That(_design.Revision, Is.EqualTo(rev + 1), "the hydrant and its gun are one step");
            var gun = Net.Guns.Single(g => !g.Hydrant.IsNone && g.At.Y < -5000);
            var hydrant = Net.FindNode(gun.Hydrant);
            Assert.That(Math.Abs(hydrant.At.X - next * 1000), Is.LessThan(50), "straight across from the gun");
            Assert.That(hydrant.At.Within(gun.At, SnowRules.HoseMm), Is.True);
            _design.Undo();
            Assert.That((Net.Guns.Count, Hydrants().Count), Is.EqualTo((guns + 1, hydrants)), "one undo takes both back");
        }

        [Test]
        public void Placement_ADragSweepsGunsOntoTheHydrantsItPasses()
        {
            BuildHouse();
            BuildLine();
            Assert.That(_host.Choose(SnowGunTool.ToolId), Is.True);
            var tool = (SnowGunTool)_host.Active;
            tool.Choose(GunModel.Stick20, 0);
            var hs = Hydrants();
            float from = hs[1].At.X / 1000f - 3, to = hs[4].At.X / 1000f + 3;

            // A held click that doesn't move: one gun, when the button comes up.
            float alone = hs[6].At.X / 1000f;
            _host.Tick(Held(alone, -6, 0, press: true));
            Assert.That(Net.Guns, Is.Empty, "nothing on the press");
            _host.Tick(Held(alone + 0.1f, -6, 1));
            _host.Tick(LetGo(alone + 0.1f, -6, 1));
            Assert.That(Net.Guns.Count, Is.EqualTo(1), "the gun in hand, on the release");
            Assert.That(Net.Guns[0].Hydrant, Is.EqualTo(hs[6].Id));

            // A drag past four hydrants, on the south side of the line.
            long rev = _design.Revision;
            _host.Tick(Held(from, -5, 0, press: true));
            for (int k = 1; k <= 20; k++) _host.Tick(Held(from + (to - from) * k / 20f, -5, k * 30));
            Assert.That(tool.Swept, Is.EqualTo(4));
            Assert.That(Net.Guns.Count, Is.EqualTo(1), "nothing built until the button comes up");
            _host.Tick(LetGo(to, -5, 600));
            Assert.That(Net.Guns.Count, Is.EqualTo(5));
            Assert.That(_design.Revision, Is.EqualTo(rev + 1), "the whole sweep is one step");
            for (int k = 1; k <= 4; k++)
            {
                var g = Net.GunOn(hs[k].Id);
                Assert.That(g, Is.Not.Null, "hydrant " + k + " has its gun");
                Assert.That(g.At.Y, Is.EqualTo(hs[k].At.Y - 3_048).Within(2), "10 ft off the line on the side the pointer passed");
            }
            Assert.That(tool.Swept, Is.Zero);
            _design.Undo();
            Assert.That(Net.Guns.Count, Is.EqualTo(1), "one undo takes the sweep back");
        }

        [Test]
        public void Placement_FillFollowsThePointersSideAndAHydrantCanBringItsGun()
        {
            BuildHouse();
            BuildLine();
            Assert.That(_host.Choose(SnowGunTool.ToolId), Is.True);
            var tool = (SnowGunTool)_host.Active;
            var hs = Hydrants();
            tool.Choose(GunModel.Stick20, 1);
            Click(50, -1);   // a metre south of the line
            Assert.That(Net.Guns.Count, Is.GreaterThan(3));
            Assert.That(Net.Guns.All(g => g.At.Y < Net.FindNode(g.Hydrant).At.Y), Is.True, "every gun on the pointer's side");

            // Do: Hydrant with a gun picked: the hydrant and its gun in one step, the gun on the pointer's side.
            float between = (hs[2].At.X + hs[3].At.X) / 2000f;
            int hydrants = hs.Count, guns = Net.Guns.Count;
            tool.SetHydrantGun(GunModel.Stick30);
            long rev = _design.Revision;
            Click(between, 1);   // a metre north
            Assert.That(Hydrants().Count, Is.EqualTo(hydrants + 1));
            Assert.That(Net.Guns.Count, Is.EqualTo(guns + 1));
            Assert.That(_design.Revision, Is.EqualTo(rev + 1), "one step");
            var added = Hydrants().Single(h => hs.All(o => o.Id != h.Id));
            var gun = Net.GunOn(added.Id);
            Assert.That(gun, Is.Not.Null, "hooked to the hydrant it came with");
            Assert.That(gun.Model, Is.EqualTo(GunModel.Stick30));
            Assert.That(gun.At.Y, Is.EqualTo(added.At.Y + 3_048).Within(2), "10 ft off the line, north");

            // None (the default): the hydrant alone.
            tool.SetHydrantGun(null);
            Click((hs[4].At.X + hs[5].At.X) / 2000f, 1);
            Assert.That(Hydrants().Count, Is.EqualTo(hydrants + 2));
            Assert.That(Net.Guns.Count, Is.EqualTo(guns + 1));
        }

        [Test]
        public void Placement_AGunMovesFromItsCard()
        {
            BuildHouse();
            BuildLine();
            Assert.That(_host.Choose(SnowGunTool.ToolId), Is.True);
            var tool = (SnowGunTool)_host.Active;
            tool.Choose(GunModel.Stick30, 0);
            var hs = Hydrants();
            Click(hs[2].At.X / 1000f, -5);
            var gun = Net.Guns.Single();
            Assert.That(gun.Hydrant, Is.EqualTo(hs[2].Id));

            tool.Move(gun.Id);
            Assert.That(tool.MovingKey, Is.EqualTo(gun.Id.Value));
            long rev = _design.Revision;
            _host.Tick(At(hs[5].At.X / 1000f, 5));
            Assert.That(Net.Guns.Single().At, Is.EqualTo(gun.At), "it stays put until the click");
            Click(hs[5].At.X / 1000f, 5);
            var moved = Net.Guns.Single();
            Assert.That(moved.Id, Is.EqualTo(gun.Id));
            Assert.That(moved.Hydrant, Is.EqualTo(hs[5].Id), "hooked where it now stands");
            Assert.That((moved.Model, moved.AimCentideg, moved.Override), Is.EqualTo((gun.Model, gun.AimCentideg, gun.Override)), "its model, aim and setting stay");
            Assert.That(_design.Revision, Is.EqualTo(rev + 1), "one step");
            Assert.That(tool.MoveDone, Is.True);
            Assert.That(tool.MovingKey, Is.Zero);
            _design.Undo();
            Assert.That(Net.Guns.Single().Hydrant, Is.EqualTo(hs[2].Id), "undo puts it back on its hydrant");
        }
    }
}
