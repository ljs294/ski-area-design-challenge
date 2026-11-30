using System;
using System.Linq;
using MountainPlanner.Domain.Costs;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Edits;
using NUnit.Framework;

namespace MountainPlanner.Tests
{
    /// <summary>
    /// Task 4.32's placed buildings (BP-01…08): the record and its commands, the level pad under each building (placed,
    /// pump house and booster alike), the placement refusals and the price, on a plain 10 % slope rising to the north.
    /// </summary>
    public sealed class BuildingTests
    {
        const double West = 500_000.25, North = 4_200_000.75;
        static readonly EditLattice Lattice = new EditLattice(West, North);
        static readonly EarthworkSite Site = new EarthworkSite(Lattice, West + 1500, North - 1500);

        /// <summary>Local (TE5) metres: 2,000 m at the origin, rising 10 % to the north.</summary>
        sealed class Slope : IHeightSource
        {
            public double At(double x, double y) => 2000 + 0.10 * (y - Site.OriginY);
        }

        /// <summary>A cliff: 100 % to the north.</summary>
        sealed class Cliff : IHeightSource
        {
            public double At(double x, double y) => 2000 + 1.0 * (y - Site.OriginY);
        }

        static readonly IHeightSource Ground = new Slope();
        static PointMm M(double x, double y) => PointMm.FromMetres(x, y);
        static EditedHeights Bare => new EditedHeights(Ground, Lattice, TerrainEdits.Empty);
        static double Height(EditedHeights g, double x, double y) => g.At(Site.OriginX + x, Site.OriginY + y);

        static DesignDocument Placed(BuildingKind kind, PointMm at, int bearing, DesignDocument doc = null)
        {
            var r = new AddBuilding(0, kind, at, bearing).Apply(doc ?? DesignDocument.Empty(77));
            Assert.That(r.Accepted, Is.True, r.Reason);
            return r.Document;
        }

        [Test]
        public void BP01_PlaceMoveAndRemoveEachMakeANewDocumentAndRoundTripTheBytes()
        {
            var empty = DesignDocument.Empty(77);
            var one = Placed(BuildingKind.PatrolHut, M(100, 100), 9000, empty);
            Assert.That(empty.Buildings, Is.Empty, "the old document is untouched: undo is a pointer swap");
            var b = one.Buildings.Single();
            Assert.That(b.Kind, Is.EqualTo(BuildingKind.PatrolHut));
            Assert.That(b.Name, Is.EqualTo("Ski patrol hut"));
            Assert.That(b.BearingCentideg, Is.EqualTo(9000));
            Assert.That(b.Id, Is.EqualTo(new BuildingId(DesignKey.Hash(77, DesignKey.BuildingTag, 1))));

            var moved = new MoveBuilding(0, b.Id, M(140, 120), -4500).Apply(one);
            Assert.That(moved.Accepted, Is.True, moved.Reason);
            Assert.That(moved.Document.FindBuilding(b.Id).Centre, Is.EqualTo(M(140, 120)));
            Assert.That(moved.Document.FindBuilding(b.Id).BearingCentideg, Is.EqualTo(31500), "a bearing wraps into [0, 360°)");

            var back = DesignBytes.Decode(DesignBytes.Encode(moved.Document));
            Assert.That(DesignBytes.Encode(back), Is.EqualTo(DesignBytes.Encode(moved.Document)));
            Assert.That(back.FindBuilding(b.Id).BearingCentideg, Is.EqualTo(31500));

            var gone = new RemoveBuilding(0, b.Id).Apply(moved.Document);
            Assert.That(gone.Accepted, Is.True);
            Assert.That(gone.Document.Buildings, Is.Empty);
            Assert.That(new RemoveBuilding(0, b.Id).Apply(gone.Document).Accepted, Is.False);
        }

        [Test]
        public void BP01_SnowBuildingsAreNotPlacedFromTheBuildingsTab()
        {
            var r = new AddBuilding(0, BuildingKind.PumpHouse, M(0, 0), 0).Apply(DesignDocument.Empty(77));
            Assert.That(r.Accepted, Is.False);
            Assert.That(BuildingCatalog.All.Where(s => s.Placeable).Select(s => s.Kind),
                Is.EqualTo(new[] { BuildingKind.Garage, BuildingKind.PatrolHut }));
            foreach (var s in BuildingCatalog.All) Assert.That(BuildingCatalog.FromWord(s.Word), Is.EqualTo(s.Kind));
        }

        [Test]
        public void BP05_TheGarageStandsOnALevelPadAtTheMeanGroundWithOneToOneFaces()
        {
            // On a uniform slope the pad's mean is the ground at the pad's centre (BF1: the whole model's plan, which reaches
            // further north than south: the fuel pad past the +u gable), 2000 + 0.1 × (200 + its offset).
            var spec = BuildingCatalog.Of(BuildingKind.Garage);
            double cu = (spec.PadUMinMm + spec.PadUMaxMm) / 2000.0;
            double level = 2000 + 0.1 * (200 + cu);
            var pad = BuildingEarthwork.Analyse(BuildingKind.Garage, M(0, 200), 0, Bare, Site);
            Assert.That(pad.LevelMetres, Is.EqualTo(level).Within(0.002));
            Assert.That(pad.ModelMetres, Is.EqualTo(pad.LevelMetres), "the garage's origin is at grade");
            Assert.That(pad.CutCubicMetres, Is.GreaterThan(10));
            Assert.That(pad.FillCubicMetres, Is.GreaterThan(10));
            Assert.That(pad.CutCubicMetres / pad.FillCubicMetres, Is.EqualTo(1).Within(0.2), "the mean level balances cut and fill");
            Assert.That(BuildingRules.SiteProblem(pad), Is.Null);

            var graded = new EditedHeights(Ground, Lattice, DesignEarthwork.Regrade(Ground, Site, Placed(BuildingKind.Garage, M(0, 200), 0)));
            // The whole model's pad (long side north–south) plus 5 ft is level: the body, the door aprons on the yard side
            // (east at bearing 0) and the fuel pad north of it (BF1)...
            double north = spec.PadUMaxMm / 1000.0, east = spec.PadVMaxMm / 1000.0, west = spec.PadVMinMm / 1000.0;
            foreach (var (x, y) in new[] { (0.0, 200.0), (5.0, 190.0), (-5.0, 209.0), (east - 0.5, 200.0), (west + 0.5, 195.0), (0, 200 + north - 0.5) })
                Assert.That(Height(graded, x, y), Is.EqualTo(level).Within(0.01), $"({x}, {y}) on the pad");
            // ...and the faces run out at 1:1 to meet the slope: past the pad's north edge the face climbs a metre a metre.
            double edge = north + TerminalPad.MarginMetres;
            Assert.That(Height(graded, 0, 200 + edge + 1), Is.EqualTo(level + 1).Within(0.1), "a 1:1 cut face north of the pad (read between lattice posts)");
            Assert.That(Height(graded, 0, 200 + 60), Is.EqualTo(2026).Within(0.01), "natural ground past the face");
        }

        [Test]
        public void BP05_PumpHousesOnAFlattenedPadAndBoostersOnTheirPipeGetPadsToo()
        {
            CommandResult Ok(CommandResult r, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0) { Assert.That(r.Accepted, Is.True, $"line {line}: {r.Reason}"); return r; }
            var doc = DesignDocument.Empty(77);
            doc = Ok(new AddPond(0, "Test Pond", new[] { M(-20, 20), M(20, 20), M(20, 60), M(-20, 60) }, 2_008_000, 3_048).Apply(doc)).Document;
            ulong pond = doc.Ponds[0].Id.Value;
            doc = Ok(new AddPumpHouse(0, "House", M(0, 100), 0, pond).Apply(doc)).Document;
            var house = doc.Snow.Nodes.Single(n => n.Kind == SnowNodeKind.House);
            var route = new[] { house.At, M(0, 300), M(200, 300) };
            doc = Ok(new AddSnowPipe(0, "Main", 8, route, SnowEnd.OnNode(house), SnowEnd.Free(route[2]), 30_480).Apply(doc)).Document;
            var main = doc.Snow.Pipes.Single();
            doc = Ok(new AddSnowTap(0, SnowNodeKind.Pump, main.Id, M(100, 300), true, PumpSpec.Booster).Apply(doc)).Document;
            var pump = doc.Snow.Nodes.Single(n => n.Kind == SnowNodeKind.Pump);
            Assert.That(BuildingEarthwork.BoosterBearing(doc.Snow, pump), Is.EqualTo(9000), "along the pipe, west to east");
            Assert.That(BuildingEarthwork.BoosterBearing(doc.Snow, pump.WithForward(false)), Is.EqualTo(27000));

            var graded = new EditedHeights(Ground, Lattice, DesignEarthwork.Regrade(Ground, Site, doc));
            double h = Height(graded, 0, 100);
            foreach (var (x, y) in new[] { (4.0, 106.0), (-4.0, 94.0), (5.0, 108.0) })
                Assert.That(Height(graded, x, y), Is.EqualTo(h).Within(0.01), $"({x}, {y}) on the pump house's level pad");
            Assert.That(Height(graded, 100, 300), Is.EqualTo(2030).Within(0.01), "the booster's pad, at the mean ground");
            Assert.That(Height(graded, 103, 302), Is.EqualTo(2030).Within(0.01), "the booster's pad is level");
        }

        [Test]
        public void BF2_PageUpAndDownSetThePadsLevelAFootAtATimeWithinTheLiftsRange()
        {
            Assert.That(BuildingLevel.FromFeet(1), Is.EqualTo(305));
            Assert.That(BuildingLevel.FromFeet(-10), Is.EqualTo(BuildingLevel.MinMm));
            Assert.That(BuildingLevel.FromFeet(30), Is.EqualTo(BuildingLevel.MaxMm));
            Assert.That(BuildingLevel.FromFeet(99), Is.EqualTo(BuildingLevel.MaxMm), "clamped in the Domain, not only the tool");
            Assert.That(new AddBuilding(0, BuildingKind.Garage, M(0, 200), 0, levelOffsetMm: 50_000).LevelOffsetMm, Is.EqualTo(BuildingLevel.MaxMm));

            var flat = BuildingEarthwork.Analyse(BuildingKind.PatrolHut, M(0, 200), 0, Bare, Site);
            var up = BuildingEarthwork.Analyse(BuildingKind.PatrolHut, M(0, 200), 0, Bare, Site, BuildingLevel.FromFeet(3));
            Assert.That(up.LevelMetres - flat.LevelMetres, Is.EqualTo(0.914).Within(0.001), "3 ft up");
            Assert.That(up.FillCubicMetres, Is.GreaterThan(flat.FillCubicMetres), "raised: more fill");

            var doc = new AddBuilding(0, BuildingKind.PatrolHut, M(0, 200), 0, levelOffsetMm: BuildingLevel.FromFeet(-2)).Apply(DesignDocument.Empty(77)).Document;
            var b = doc.Buildings.Single();
            Assert.That(b.LevelOffsetMm, Is.EqualTo(-610));
            Assert.That(DesignBytes.Decode(DesignBytes.Encode(doc)).Buildings.Single().LevelOffsetMm, Is.EqualTo(-610));
            var graded = new EditedHeights(Ground, Lattice, DesignEarthwork.Regrade(Ground, Site, doc));
            Assert.That(Height(graded, 0, 200), Is.EqualTo(flat.LevelMetres - 0.61).Within(0.01), "the fold lays the offset");
            var moved = new MoveBuilding(0, b.Id, M(0, 200), 0).Apply(doc).Document;
            Assert.That(moved.Buildings.Single().LevelOffsetMm, Is.EqualTo(-610), "a move keeps the level unless given one");
        }

        [Test]
        public void BF6_ThePatrolHutsFloorStandsTwoFeetOverItsPadAndThePadTakesItsDeck()
        {
            var spec = BuildingCatalog.Of(BuildingKind.PatrolHut);
            var pad = BuildingEarthwork.Analyse(BuildingKind.PatrolHut, M(0, 200), 0, Bare, Site);
            Assert.That(pad.ModelMetres - pad.LevelMetres, Is.EqualTo(0.61).Within(1e-9), "patrolhut.json floor.grade: the floor 610 mm over grade");
            Assert.That(spec.PadVMaxMm, Is.GreaterThan(spec.WidthMm / 2 + 2_000), "the deck on the yard side is on the pad");
            var graded = new EditedHeights(Ground, Lattice, DesignEarthwork.Regrade(Ground, Site, Placed(BuildingKind.PatrolHut, M(0, 200), 0)));
            double deck = spec.PadVMaxMm / 1000.0 - 0.3;
            Assert.That(Height(graded, deck, 200), Is.EqualTo(pad.LevelMetres).Within(0.01), "level under the deck's outer edge");
        }

        [Test]
        public void BF7_PadsDifferWheneverAPadBearingPieceComesGoesOrMoves()
        {
            var empty = DesignDocument.Empty(77);
            Assert.That(BuildingEarthwork.PadsDiffer(empty, empty), Is.False);
            var one = Placed(BuildingKind.PatrolHut, M(0, 200), 0, empty);
            Assert.That(BuildingEarthwork.PadsDiffer(empty, one), Is.True, "placed");
            var b = one.Buildings.Single();
            Assert.That(BuildingEarthwork.PadsDiffer(one, new MoveBuilding(0, b.Id, M(0, 200), 0, 305).Apply(one).Document), Is.True, "raised");
            Assert.That(BuildingEarthwork.PadsDiffer(one, one.WithOrdinal(one.NextOrdinal)), Is.False, "nothing laid moved");

            var doc = new AddPond(0, "Test Pond", new[] { M(-20, 20), M(20, 20), M(20, 60), M(-20, 60) }, 2_008_000, 3_048).Apply(empty).Document;
            var house = new AddPumpHouse(0, "House", M(0, 100), 0, doc.Ponds[0].Id.Value).Apply(doc).Document;
            Assert.That(BuildingEarthwork.PadsDiffer(doc, house), Is.True, "a pump house brings its pad");
            var slab = new AddPumpHouse(0, "House", M(0, 100), 0, doc.Ponds[0].Id.Value, HouseFoundation.Slab).Apply(doc).Document;
            Assert.That(BuildingEarthwork.PadsDiffer(doc, slab), Is.False, "a slab lays none");
        }

        [Test]
        public void BP09_MoveRegradesBothPlacesAndRemoveGivesTheGroundBack()
        {
            var doc = Placed(BuildingKind.PatrolHut, M(0, 200), 0);
            var hut = doc.Buildings.Single();
            double natural = Height(Bare, 3, 203);
            var before = new EditedHeights(Ground, Lattice, DesignEarthwork.Regrade(Ground, Site, doc));
            Assert.That(System.Math.Abs(Height(before, 3, 203) - natural), Is.GreaterThan(0.05), "on the slope its pad is cut and filled");

            // A move keeps its level and turn unless given them, never stands in its own way, and the fold follows it.
            var moved = new MoveBuilding(0, hut.Id, M(0, 320), 0).Apply(doc);
            Assert.That(moved.Accepted, Is.True, moved.Reason);
            var after = new EditedHeights(Ground, Lattice, DesignEarthwork.Regrade(Ground, Site, moved.Document));
            Assert.That(Height(after, 3, 203), Is.EqualTo(Height(Bare, 3, 203)).Within(0.001), "the old pad is natural ground again");
            var pad = BuildingEarthwork.Analyse(BuildingKind.PatrolHut, M(0, 320), 0, Bare, Site);
            Assert.That(Height(after, 0, 320), Is.EqualTo(pad.LevelMetres).Within(0.01), "the new pad is level");
            Assert.That(new MoveBuilding(0, hut.Id, M(2, 201), 0).Apply(doc).Accepted, Is.True, "a small nudge isn't refused by its own old place");
            Assert.That(BuildingRules.OverlapProblem(doc, BuildingKind.PatrolHut, M(2, 201), 0, hut.Id), Is.Null);
            Assert.That(BuildingRules.OverlapProblem(doc, BuildingKind.PatrolHut, M(2, 201), 0), Is.Not.Null, "anyone else would be too close");

            var removed = new RemoveBuilding(0, hut.Id).Apply(doc);
            Assert.That(removed.Accepted, Is.True);
            Assert.That(removed.Document.Buildings, Is.Empty);
            var bare = new EditedHeights(Ground, Lattice, DesignEarthwork.Regrade(Ground, Site, removed.Document));
            Assert.That(Height(bare, 3, 203), Is.EqualTo(Height(Bare, 3, 203)).Within(0.001), "removed: its pad is natural ground again");
            Assert.That(new RemoveBuilding(0, hut.Id).Apply(removed.Document).Accepted, Is.False, "gone already");
        }

        [Test]
        public void BP06_ABuildingCantStandOnAnotherOrOnTooSteepAPlace()
        {
            var one = Placed(BuildingKind.Garage, M(0, 200), 0);
            var r = new AddBuilding(0, BuildingKind.PatrolHut, M(5, 205), 0).Apply(one);
            Assert.That(r.Accepted, Is.False);
            Assert.That(r.Reason, Does.StartWith("Too close to"));
            Assert.That(new AddBuilding(0, BuildingKind.PatrolHut, M(40, 200), 0).Apply(one).Accepted, Is.True, "clear of the garage");

            var cliff = new EditedHeights(new Cliff(), Lattice, TerrainEdits.Empty);
            var pad = BuildingEarthwork.Analyse(BuildingKind.Garage, M(0, 200), 0, cliff, Site);
            Assert.That(BuildingRules.SiteProblem(pad), Is.EqualTo("Too steep here: the pad can't meet the ground."));
        }

        [Test]
        public void BP08_TheCostCardIsTheBuildingPlusItsPadsGradingAndClearing()
        {
            var pad = BuildingEarthwork.Analyse(BuildingKind.PatrolHut, M(0, 200), 0, Bare, Site);
            var works = BuildingCost.OfPad(pad, Bare, null);
            var cost = BuildingCost.Of(BuildingKind.PatrolHut, works);
            Assert.That(cost.Lines.Select(l => l.Name), Is.EqualTo(new[] { BuildingCost.Building, SiteCost.Grading, SiteCost.Clearing }));
            Assert.That(cost.Lines[0].Usd, Is.EqualTo(BuildingCatalog.Of(BuildingKind.PatrolHut).PriceUsd));
            Assert.That(cost.Lines[1].Usd, Is.GreaterThan(0));
            Assert.That(cost.Lines[2].Usd, Is.EqualTo(0), "no forest cover given");
        }
    }
}
