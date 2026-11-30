using System;
using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Presentation;
using MountainPlanner.Presentation.Design;
using MountainPlanner.UI.Tools;
using MountainPlanner.World;
using NUnit.Framework;
using UnityEngine;

namespace MountainPlanner.Tests
{
    /// <summary>
    /// Task 4.32's placement tool without a scene (BP-03, BP-06, BP-07, BP-11): the Infrastructure tiles, the contour start,
    /// the wheel's 15° and Shift's 1°, click to place with the tool staying armed, the last turn kept, a refusal, and
    /// 4.16's extra rules. The pad's grading and price are Core's BuildingTests.
    /// </summary>
    public sealed class BuildingToolTests
    {
        const string TestPrefix = "MountainPlannerTest.P4-32.";

        sealed class Slope : ITerrainSurface
        {
            public Rect Footprint => new Rect(-2000, -2000, 4000, 4000);
            public float HeightAt(float x, float z) => Footprint.Contains(new Vector2(x, z)) ? 2000 + 0.10f * z : float.NaN;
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

        sealed class NoWestRule : IPlacementRule
        {
            public string Problem(DesignDocument doc, BuildingKind kind, PointMm centre, int bearing) =>
                centre.X < 0 ? "Not west of the road." : null;
        }

        DesignHistory _design;
        ToolHost _host;

        [SetUp]
        public void SetUp()
        {
            SettingsStore.Prefix = TestPrefix;
            KeyBindings.Reload();
            KeyBindings.ClearClaims();
            PlaceBuildingTool.ForgetTurn();
            _design = new DesignHistory(DesignDocument.Empty(0x5EED_0432));
            _host = new ToolHost(_ => new ToolContext(_design, new NullPreview(), new Slope(), new Rect(-1500, -1500, 3000, 3000)), _ => { });
        }

        [TearDown]
        public void TearDown()
        {
            _host.Close();
            KeyBindings.ClearClaims();
            PlaceBuildingTool.ForgetTurn();
            SettingsStore.Prefix = SettingsStore.DefaultPrefix;
            KeyBindings.Reload();
        }

        static ToolInput At(float x, float z, bool click = false)
        {
            var g = new Vector3(x, 2000 + 0.10f * z, z);
            return new ToolInput { HasGround = true, Ground = g, Point = DesignFrame.ToDesign(g), InCore = true, Click = click, MetresPerPixel = 0.5f };
        }

        PlaceBuildingTool Tool => (PlaceBuildingTool)_host.Active;

        /// <summary>Ticks at a point until the tool's check and any placing are done, or fails after 10 s.</summary>
        void Settle(float x, float z)
        {
            var until = DateTime.UtcNow.AddSeconds(10);
            do
            {
                _host.Tick(At(x, z));
                if (!Tool.Busy) { _host.Tick(At(x, z)); if (!Tool.Busy) return; }
                System.Threading.Thread.Sleep(5);
            } while (DateTime.UtcNow < until);
            Assert.Fail("the tool never settled");
        }

        void Place(float x, float z)
        {
            Settle(x, z);
            _host.Tick(At(x, z, click: true));
            Settle(x, z);
        }

        [Test]
        public void BP02_TheInfrastructureTabPlacesTheGarageAndThePatrolHut()
        {
            Assert.That(ToolCatalog.IsLive(PlaceBuildingTool.GarageId), Is.True);
            Assert.That(ToolCatalog.IsLive(PlaceBuildingTool.PatrolHutId), Is.True);
            Assert.That(PlaceBuildingTool.ToolIdOf(BuildingKind.Garage), Is.EqualTo(PlaceBuildingTool.GarageId));
            Assert.That(PlaceBuildingTool.ToolIdOf(BuildingKind.PatrolHut), Is.EqualTo(PlaceBuildingTool.PatrolHutId));
        }

        [Test]
        public void BP03_ItStartsAlongTheContourAndTheWheelTurnsIt15DegreesOrShift1()
        {
            Assert.That(_host.Choose(PlaceBuildingTool.GarageId), Is.True);
            Assert.That(KeyBindings.IsClaimed(GameAction.TerminalTurnLeft), Is.True, "the wheel turns it instead of zooming");
            _host.Tick(At(0, 100));
            Assert.That(Tool.Bearing, Is.EqualTo(9000), "uphill is north: the long side lies east–west, the yard downhill");
            Assert.That(PlaceBuildingTool.ContourBearing(1, 0), Is.EqualTo(18000), "uphill east: the long side north–south, the yard west (downhill)");

            var turn = At(0, 100);
            turn.TurnNotches = 1;
            _host.Tick(turn);
            Assert.That(Tool.Bearing, Is.EqualTo(7500), "a notch up turns it 15° anticlockwise");
            Assert.That(Tool.Turned, Is.True);
            turn.Shift = true;
            turn.TurnNotches = -2;
            _host.Tick(turn);
            Assert.That(Tool.Bearing, Is.EqualTo(7700), "Shift: 1° a notch");
            _host.Tick(At(300, 300));
            Assert.That(Tool.Bearing, Is.EqualTo(7700), "once turned, it no longer follows the contour");
            var key = At(0, 100);
            key.Keys = ToolKeys.TurnRight;
            _host.Tick(key);
            Assert.That(Tool.Bearing, Is.EqualTo(8200), "the turn key: 5°");
        }

        [Test]
        public void BP07_AClickPlacesItTheToolStaysArmedAndTheNextKeepsTheTurn()
        {
            Assert.That(_host.Choose(PlaceBuildingTool.PatrolHutId), Is.True);
            var turn = At(0, 100);
            turn.TurnNotches = 2;
            _host.Tick(turn);
            Place(0, 100);
            var hut = _design.Document.Buildings.Single();
            Assert.That(hut.Kind, Is.EqualTo(BuildingKind.PatrolHut));
            Assert.That(hut.Centre, Is.EqualTo(PointMm.FromMetres(0, 100)));
            Assert.That(hut.BearingCentideg, Is.EqualTo(6000));
            Assert.That(_host.Active, Is.Not.Null, "still armed for the next one");

            Place(0, 60);
            Assert.That(_design.Document.Buildings.Count, Is.EqualTo(2));
            Assert.That(_design.Document.Buildings.All(b => b.BearingCentideg == 6000), Is.True);

            _host.Tick(At(2, 101));
            Settle(2, 101);
            _host.Tick(At(2, 101, click: true));
            Settle(2, 101);
            Assert.That(_design.Document.Buildings.Count, Is.EqualTo(2), "on the first hut: refused");

            _host.Close();
            Assert.That(_host.Choose(PlaceBuildingTool.GarageId), Is.True);
            Assert.That(Tool.Bearing, Is.EqualTo(6000), "a new pick keeps the last turn");
            Assert.That(_design.Undo(), Is.True);
            Assert.That(_design.Document.Buildings.Count, Is.EqualTo(1), "each placement is one undo step");
        }

        [Test]
        public void BF2_PageUpAndDownRaiseAndLowerItAFootWithinTheLiftsRangeAndEachPlacementStartsLevel()
        {
            Assert.That(_host.Choose(PlaceBuildingTool.GarageId), Is.True);
            Assert.That(KeyBindings.IsClaimed(GameAction.TerminalLevelUp), Is.True, "Page Up is the building's, not the camera's");
            var up = At(0, 100);
            up.Keys = ToolKeys.LevelUp;
            for (int i = 0; i < 3; i++) _host.Tick(up);
            Assert.That(Tool.LevelFeet, Is.EqualTo(3));
            for (int i = 0; i < 40; i++) _host.Tick(up);
            Assert.That(Tool.LevelFeet, Is.EqualTo(BuildingLevel.MaxFeet), "+30 ft at most, like a lift terminal");
            var down = At(0, 100);
            down.Keys = ToolKeys.LevelDown;
            for (int i = 0; i < 50; i++) _host.Tick(down);
            Assert.That(Tool.LevelFeet, Is.EqualTo(BuildingLevel.MinFeet), "−10 ft at least");
            for (int i = 0; i < 8; i++) _host.Tick(up);
            Assert.That(Tool.LevelFeet, Is.EqualTo(-2));

            Place(0, 100);
            Assert.That(_design.Document.Buildings.Single().LevelOffsetMm, Is.EqualTo(BuildingLevel.FromFeet(-2)), "placed 2 ft down");
            Assert.That(Tool.LevelFeet, Is.EqualTo(0), "the next one starts at the ground's mean");
        }

        [Test]
        public void BP09_MovePicksTheBuildingUpAtItsTurnAndLevelAndOneClickMovesIt()
        {
            Assert.That(_host.Choose(PlaceBuildingTool.GarageId), Is.True);
            var turn = At(0, 100);
            turn.TurnNotches = 1;
            _host.Tick(turn);
            var up = At(0, 100);
            up.Keys = ToolKeys.LevelUp;
            _host.Tick(up);
            _host.Tick(up);
            Place(0, 100);
            var garage = _design.Document.Buildings.Single();
            Assert.That(garage.LevelOffsetMm, Is.EqualTo(BuildingLevel.FromFeet(2)));
            _host.Close();

            // The card's Move: the building's own tool, at its turn and level, the placed model hidden while it's in hand.
            Assert.That(_host.Choose(PlaceBuildingTool.GarageId), Is.True);
            Tool.Choose(garage);
            Assert.That(Tool.Bearing, Is.EqualTo(garage.BearingCentideg));
            Assert.That(Tool.LevelFeet, Is.EqualTo(2));
            Assert.That(Tool.MovingKey, Is.EqualTo(garage.Id.Value));
            _host.Tick(up);
            Assert.That(Tool.LevelFeet, Is.EqualTo(3), "Page Up raises it while moving");

            int steps = _design.UndoCount;
            Place(0, 140);
            var moved = _design.Document.Buildings.Single();
            Assert.That(moved.Id, Is.EqualTo(garage.Id), "the same building, moved, not a second one");
            Assert.That(moved.Centre, Is.EqualTo(PointMm.FromMetres(0, 140)));
            Assert.That(moved.BearingCentideg, Is.EqualTo(garage.BearingCentideg));
            Assert.That(moved.LevelOffsetMm, Is.EqualTo(BuildingLevel.FromFeet(3)));
            Assert.That(_design.UndoCount, Is.EqualTo(steps + 1), "one undo step");
            Assert.That(Tool.MoveDone, Is.True, "done: the app closes the tool");
            Assert.That(Tool.MovingKey, Is.EqualTo(0UL));
            _host.Tick(At(0, 200, click: true));
            Assert.That(_design.Document.Buildings.Single().Centre, Is.EqualTo(PointMm.FromMetres(0, 140)), "a click after the move places nothing");

            _host.Close();
            Assert.That(_design.Undo(), Is.True);
            Assert.That(_design.Document.Buildings.Single().Centre, Is.EqualTo(PointMm.FromMetres(0, 100)), "Ctrl+Z puts it back");

            // Esc before the click leaves it where it was.
            Assert.That(_host.Choose(PlaceBuildingTool.GarageId), Is.True);
            Tool.Choose(_design.Document.Buildings.Single());
            Settle(0, 300);
            Assert.That(_host.Escape(), Is.True);
            Assert.That(_host.Active, Is.Null);
            Assert.That(_design.Document.Buildings.Single().Centre, Is.EqualTo(PointMm.FromMetres(0, 100)));
        }

        [Test]
        public void BP11_ExtraRulesRefuseWhereTheySay()
        {
            var tool = PlaceBuildingTool.Begin(BuildingKind.PatrolHut, new IPlacementRule[] { new NoWestRule() });
            using (ToolCatalog.Register("test-hut", "s-lodge", null, () => tool))
            {
                Assert.That(_host.Choose("test-hut"), Is.True);
                Place(-100, 100);
                Assert.That(_design.Document.Buildings, Is.Empty);
                Place(100, 100);
                Assert.That(_design.Document.Buildings.Count, Is.EqualTo(1));
            }
        }
    }
}
