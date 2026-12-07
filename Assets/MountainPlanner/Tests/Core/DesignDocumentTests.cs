using System;
using System.Linq;
using System.Reflection;
using MountainPlanner.Domain.Design;
using NUnit.Framework;
using static MountainPlanner.Tests.DesignTestKit;

namespace MountainPlanner.Tests
{
    // The design document's shape, IDs and canonical bytes (task P3-03; rules SH-04, SH-05, TW-15, TR-06).
    public sealed class DesignDocumentTests
    {
        /// <summary>
        /// The golden: the scripted design's canonical bytes. A change here is a behaviour change to the document or
        /// its commands, and needs the owner's approval (AGENTS.md determinism rules). Re-pinned for shape 2 (task 09, the
        /// lifts' terminal levels; owner, LT3), from a82d1aa8… at shape 1.
        /// </summary>
        // Shape 3 (LT44): each tower's kind; the scripted design's towers are all Auto.
        // Shape 4 (task 15, BR12, owner OK with the plan 2026-10-26): the terrain strokes, none here; from 224681ef….
        // Shape 5 (task P3-10, NW-15, Master Planner ruling 2026-10-26): the named Areas, none here; from 0642d8d8….
        // Shape 6 (task P3-10, NT24, owner 2026-10-27): the trails of several sections, none here; from 4f6a0657….
        // Shape 7 (task P3-10, NT43–NT46, owner signed off 2026-10-27): spans with anchors and cut points, none here; from fedff97f….
        // Shape 8 (task P3-10, sections finding 7): the trails' clearing outlines; from 315f1a24… (its last pin).
        // Shape 9 (task 15 round 4, owner BR22 2026-10-29; save v9 reserved by the Master Planner): each stroke's clearing depth,
        // none here, so only the shape number moved; from 315f1a24….
        // Shape 10 (lift overhaul B2, owner LD9; save v10 cleared by the Master Planner): each lift's drive end; from f455bf99….
        // Shape 11 (task 4.21, TD-07): each trail's and shaped trail's posted byte, the scripted trails posted ■; from b4e85694….
        // Shape 12 (task 4.03, owner 2026-11-08: LO-07 v2, LO-09): the resort's hours and each lift's schedule and own hours,
        // all at their defaults here; from 9992c612….
        // Shape 13 (task 4.11 PR B, owner 2026-11-08; save v13 cleared by the coordinator): each lift's plate, the scripted
        // lifts taking 1, 2 … as they're built; from be70d92a….
        // Shape 14 (task 4.14, PD-08; save v14 cleared by the coordinator): ponds, dams and lake sources, none here, so the
        // shape number and three empty counts; from a4b01100….
        // Shape 15 (task 4.15, HY-01; save v15 cleared by the coordinator): the snowmaking network, none here, so the shape
        // number and four empty counts; from 759a5fab…, owner OK 2026-11-18.
        // Shape 16 (task 4.07 B1 part 2c, SN-20 v4; save v16 cleared by the coordinator): each trail's and shaped trail's
        // switch, all Auto here; from a851fe55…, owner OK pending.
        // Shape 17 (task 4.25): each trail's grooming and the fleet; from e36f3806….
        const string GoldenSha = "1ef4ec4406faa8d836781865f6eb6347657234c988e64ccc65d666fbcbcb2f3e";   // shape 20 (task 4.16): HY-11 the shape number, then SM-02 each trail's snowmaking (Make snow, priority, target); from d448f30b…, owner OK pending. Before HY-11: 9236aad8…. Shape 19 (task 4.32, BP-01): no placed buildings here; from c7f51f7f…, owner OK pending. Shape 18 (task 4.29, SN-37): each trail's and shaped trail's mowing, all Off here; from ba2d2fd7…, owner OK 2026-11-23

        [Test]
        public void SH04_SameCommandsInTheSameOrderGiveTheSameBytes()
        {
            var a = Bytes(Scripted());
            var b = Bytes(Scripted());
            Assert.That(DesignBytes.Same(a, b), Is.True);
            Assert.That(Sha(a), Is.EqualTo(GoldenSha), "golden design bytes");
        }

        [Test]
        public void SH04_IdsAreKeyedHashesOfTheSeedAndOrdinal()
        {
            var h = new DesignHistory(DesignDocument.Empty(42));
            var trail = AddTrail(h, "Run 1", P(0, 1000), P(0, 0));
            var lift = AddLift(h, "Chair 1", P(100, 0), P(100, 1000));
            Assert.That(trail, Is.EqualTo(TrailId.Make(42, 1)));
            Assert.That(lift, Is.EqualTo(LiftId.Make(42, 2)));
            Assert.That(h.Document.NextOrdinal, Is.EqualTo(3));

            var other = new DesignHistory(DesignDocument.Empty(43));
            Assert.That(AddTrail(other, "Run 1", P(0, 1000), P(0, 0)), Is.Not.EqualTo(trail), "a different seed keys different IDs");
        }

        [Test]
        public void SH04_CollectionsStayInIdOrder()
        {
            var h = new DesignHistory(DesignDocument.Empty(7));
            for (int i = 0; i < 20; i++) AddTrail(h, $"Run {i}", P(i * 200, 1000), P(i * 200, 0));
            for (int i = 0; i < 5; i++) AddLift(h, $"Chair {i}", P(i * 300, -500), P(i * 300 + 100, 1500));
            var trails = h.Document.Trails.Select(t => t.Id.Value).ToArray();
            var lifts = h.Document.Lifts.Select(l => l.Id.Value).ToArray();
            Assert.That(trails, Is.Ordered);
            Assert.That(lifts, Is.Ordered);
        }

        [Test]
        public void SH05_DocumentHoldsOnlyAuthoredData()
        {
            // The authored shape, property by property (SH-05, NW-06, TW-15). A new property is a format change for
            // task 04 (bump ShapeVersion, migrate, fixture) and must never be derived data.
            AssertProperties(typeof(DesignDocument), "Seed", "NextOrdinal", "Trails", "Lifts", "Strokes", "Areas", "Lines", "Cuts", "Hours", "Ponds", "Dams", "Lakes", "Streams", "Snow", "Grooming", "Buildings");
            AssertProperties(typeof(PlacedBuilding), "Id", "Kind", "Name", "Centre", "BearingCentideg", "LevelOffsetMm", "Spec");   // BP-01 (task 4.32): Spec is the catalog's, by kind; BF2 the level
            AssertProperties(typeof(TrailLine), "Id", "Name", "Spans", "Posted", "Switch", "Grooming", "Mowing", "Snowmaking");   // NT43: a shaped trail, spans of runs top first; TD-07 its sign; SN-20 v4 its switch; SN-22 v4 its grooming; SN-37 its mowing; SM-02 its snowmaking
            AssertFields(typeof(Span), "Piece", "From", "To", "FromMm", "ToMm");
            AssertFields(typeof(Anchor), "Kind", "Other", "End", "K", "At");
            AssertFields(typeof(TrailCut), "Piece", "At");
            AssertProperties(typeof(AreaRecord), "Id", "Name", "Ends");   // NW-15 (task P3-10): the player's names, not the hubs
            AssertFields(typeof(AreaEnd), "Lift", "Bottom");
            AssertProperties(typeof(Trail), "Id", "Name", "Stage", "Settings", "Shape", "Head", "Tail", "HasEnds", "Posted", "Switch", "Grooming", "Mowing", "Snowmaking");
            AssertProperties(typeof(FootprintPart), "Strokes", "Cuts");
            AssertProperties(typeof(Stroke), "WidthMm", "Erase", "Points");
            AssertProperties(typeof(Lift), "Id", "Name", "Stage", "CatalogId", "Bottom", "Top", "TowerMode", "Stance", "Towers",
                "Levels", "Drive", "Schedule", "Hours", "Plate", "LengthSquaredMm", "LengthMetres");
            AssertFields(typeof(LiftLevels), "BottomMm", "TopMm");
            AssertFields(typeof(DayHours), "OpenSecond", "LastChairSecond", "StopSecond");   // shape 11 (LO-07 v2, LO-09)
            AssertFields(typeof(Tower), "Id", "AlongMm", "HeightMm", "Kind");
            AssertFields(typeof(TrailSettings), "Grading", "Kind", "Clearing");
            AssertFields(typeof(Cut), "At", "DirX", "DirY", "KeepAhead");
            AssertProperties(typeof(TerrainStroke), "Id", "Settings", "Dabs");
            AssertFields(typeof(BrushSettings), "Kind", "RadiusMm", "FalloffPermille", "StepMm", "StrengthPermille", "TargetMm", "StartMm", "StartAt", "TargetAt", "LimitMm", "ClearMm");
            AssertFields(typeof(BrushDab), "At", "WeightPermille");
            AssertProperties(typeof(Pond), "Id", "Name", "Ring", "FullPoolMm", "ExcavationMm", "SpringGpm", "Fill", "StartsEmpty");                           // shape 14 (4.14)
            AssertProperties(typeof(Dam), "Id", "Name", "BankA", "BankB", "FullPoolMm", "UpstreamLeft", "Spill", "StreamWay", "StartsEmpty");
            AssertFields(typeof(LakeRecord), "Lake", "Name", "DepthTenthsFt", "Source");
            AssertFields(typeof(StreamRecord), "Way", "Name", "WidthCm");
            AssertProperties(typeof(SnowNetwork), "Nodes", "Pipes", "Houses", "Guns", "IsEmpty");                                  // shape 15 (4.15)
            AssertProperties(typeof(SnowNode), "Id", "Kind", "At", "Label", "Source", "Pump", "Host", "Forward", "House", "IsPump", "IsTap");
            AssertFields(typeof(PumpSpec), "Hp", "EfficiencyPermille", "BoostPsi", "On");
            AssertProperties(typeof(SnowPipe), "Id", "Name", "DiameterIn", "Route", "From", "To", "FromClosed", "ToClosed", "FromSide", "ToSide", "Closed");
            AssertProperties(typeof(PumpHouse), "Id", "Name", "Centre", "BearingCentideg", "LengthMm", "WidthMm", "Source", "CompressorCfm", "Foundation", "LevelOffsetMm");
            AssertProperties(typeof(SnowGun), "Id", "Model", "At", "Hydrant", "AimCentideg", "Override");
            Assert.That(DesignDocument.ShapeVersion, Is.EqualTo(20));   // 20: pipe sides (4.16); 19: placed buildings (4.32); 18: mowing (4.29); 17: grooming (4.25); 11: TD-07, posted ratings (4.21); 12: the hours (4.03); 13: lift plates (4.11); 14: water (4.14); 15: snowmaking (4.15); 16: trail switches (4.07)
        }

        static void AssertProperties(Type type, params string[] names)
        {
            var found = type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal);
            Assert.That(found, Is.EqualTo(names.OrderBy(n => n, StringComparer.Ordinal)), type.Name);
        }

        static void AssertFields(Type type, params string[] names)
        {
            var found = type.GetFields(BindingFlags.Public | BindingFlags.Instance).Select(f => f.Name).OrderBy(n => n, StringComparer.Ordinal);
            Assert.That(found, Is.EqualTo(names.OrderBy(n => n, StringComparer.Ordinal)), type.Name);
        }

        [Test]
        public void TW15_TowerPositionHeightAndStanceAreStored()
        {
            var h = new DesignHistory(DesignDocument.Empty(1));
            var lift = AddLift(h, "Chair 1", P(0, 0), P(0, 3000), WorkStage.Built, Tower(500, 30), Tower(1200, 85));
            Assert.That(h.Submit(new SetTowerStance(h.Revision, lift, TowerStance.Leaned)).Accepted, Is.True);
            Assert.That(h.Submit(new SetTowerMode(h.Revision, lift, TowerMode.ByHand)).Accepted, Is.True);

            var back = DesignBytes.Decode(Bytes(h)).FindLift(lift);
            Assert.That(back.Stance, Is.EqualTo(TowerStance.Leaned));
            Assert.That(back.TowerMode, Is.EqualTo(TowerMode.ByHand));
            Assert.That(back.Towers.Select(t => (t.AlongMm, t.HeightMm)), Is.EqualTo(new[] { (Ft(500), Ft(30)), (Ft(1200), Ft(85)) }));
            Assert.That(back.Towers.Select(t => t.Id), Is.EqualTo(h.Document.FindLift(lift).Towers.Select(t => t.Id)));
        }

        [Test]
        public void TW02_TowerHeightsAre25To100FtIn5FtSteps()
        {
            Assert.That(DesignRules.TowerHeightProblem(Ft(25)), Is.Null);
            Assert.That(DesignRules.TowerHeightProblem(Ft(100)), Is.Null);
            Assert.That(DesignRules.TowerHeightProblem(Ft(20)), Is.Not.Null);
            Assert.That(DesignRules.TowerHeightProblem(Ft(105)), Is.Not.Null);
            Assert.That(DesignRules.TowerHeightProblem(Ft(30) + 1), Is.Not.Null, "between steps");
        }

        [Test]
        public void TR01_BrushIs25To400FtIn5FtSteps()
        {
            Assert.That(DesignRules.BrushWidthProblem(Ft(25)), Is.Null);
            Assert.That(DesignRules.BrushWidthProblem(Ft(400)), Is.Null);
            Assert.That(DesignRules.BrushWidthProblem(Ft(405)), Is.Not.Null);
            Assert.That(DesignRules.BrushWidthProblem(Ft(102)), Is.Not.Null);
        }

        [Test]
        public void NT47_GradingIsPermanentOnceBuilt()
        {
            var h = new DesignHistory(DesignDocument.Empty(1));
            var plan = AddTrail(h, "Run 1", P(0, 1000), P(0, 0), WorkStage.Plan);
            Assert.That(h.Submit(new SetTrailSettings(h.Revision, plan, TrailSettings.NaturalRun)).Accepted, Is.True, "a plan switches freely");
            Assert.That(h.Submit(new SetTrailSettings(h.Revision, plan, TrailSettings.GradedRun)).Accepted, Is.True, "and back");
            var built = AddTrail(h, "Run 2", P(500, 1000), P(500, 0));
            var back = h.Submit(new SetTrailSettings(h.Revision, built, TrailSettings.NaturalRun));
            Assert.That(back.Accepted, Is.False);
            Assert.That(back.ToString(), Does.Contain("permanent"));
            var t = h.Document.FindTrail(built);
            var edit = h.Submit(new EditTrail(h.Revision, built, t.Name, t.Shape, t.Head.Value, t.Tail.Value, TrailSettings.NaturalRun, WorkStage.Built));
            Assert.That(edit.Accepted, Is.False, "Edit trail can't ungrade a built trail either");
            var natural = h.Submit(new AddTrail(h.Revision, "Run 3", TrailSettings.NaturalRun, Straight(P(900, 1000), P(900, 0)), P(900, 1000), P(900, 0), WorkStage.Built, Sign));
            var id = new TrailId(natural.Created[0]);
            Assert.That(h.Submit(new SetTrailSettings(h.Revision, id, TrailSettings.GradedRun)).Accepted, Is.True, "a built natural trail can be graded later");
        }

        [Test]
        public void TR06_SettingsAreHeldButOnlyPhase3OnesCanBeChosen()
        {
            var h = new DesignHistory(DesignDocument.Empty(1));
            var run = AddTrail(h, "Run 1", P(0, 1000), P(0, 0), WorkStage.Plan);
            Assert.That(h.Submit(new SetTrailSettings(h.Revision, run, TrailSettings.NaturalRun)).Accepted, Is.True);
            var glade = h.Submit(new SetTrailSettings(h.Revision, run, new TrailSettings(TrailGrading.Natural, TrailKind.Glade)));
            Assert.That(glade.Code, Is.EqualTo(RejectionCode.NotAvailable));
            var thin = h.Submit(new SetTrailSettings(h.Revision, run, new TrailSettings(TrailGrading.Graded, TrailKind.Run, TrailClearing.Thin)));
            Assert.That(thin.Code, Is.EqualTo(RejectionCode.NotAvailable));

            // A later phase's file may hold a glade: the document reads it.
            var trail = h.Document.FindTrail(run);
            var later = DesignDocument.From(1, 9, new[] { trail.WithSettings(new TrailSettings(TrailGrading.Natural, TrailKind.Zone, TrailClearing.None)) }, null);
            Assert.That(DesignBytes.Decode(DesignBytes.Encode(later)).FindTrail(run).Settings.Kind, Is.EqualTo(TrailKind.Zone));
        }

        [Test]
        public void EncodeDecodeEncodeGivesTheSameBytes()
        {
            var bytes = Bytes(Scripted());
            Assert.That(DesignBytes.Same(DesignBytes.Encode(DesignBytes.Decode(bytes)), bytes), Is.True);
        }

        [Test]
        public void DecodeRefusesBadBytes()
        {
            var bytes = Bytes(Scripted());
            Assert.Throws<FormatException>(() => DesignBytes.Decode(bytes.Take(bytes.Length - 3).ToArray()), "truncated");
            Assert.Throws<FormatException>(() => DesignBytes.Decode(bytes.Concat(new byte[] { 0 }).ToArray()), "trailing");
            var future = (byte[])bytes.Clone();
            future[4] = (byte)(DesignDocument.ShapeVersion + 1);
            Assert.Throws<FormatException>(() => DesignBytes.Decode(future), "a newer shape");
            var magic = (byte[])bytes.Clone();
            magic[0] = (byte)'X';
            Assert.Throws<FormatException>(() => DesignBytes.Decode(magic), "not a design");
        }

        [Test]
        public void FromRefusesDuplicateIds()
        {
            var h = new DesignHistory(DesignDocument.Empty(1));
            AddTrail(h, "Run 1", P(0, 1000), P(0, 0));
            var t = h.Document.Trails[0];
            Assert.Throws<FormatException>(() => DesignDocument.From(1, 5, new[] { t, t }, null));
        }

        [Test]
        public void UnitsAreExactInMillimetres()
        {
            Assert.That(Ft(5), Is.EqualTo(1524));
            Assert.That(DesignUnits.SnapMm, Is.EqualTo(9144));
            Assert.That(DesignUnits.TowerMinMm, Is.EqualTo(7620));
            Assert.That(DesignUnits.BrushMaxMm, Is.EqualTo(121920));
        }
    }
}
