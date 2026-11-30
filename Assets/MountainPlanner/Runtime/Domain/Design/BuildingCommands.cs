using System;

namespace MountainPlanner.Domain.Design
{
    /// <summary>Task 4.32's Place (BP-01, BP-07): one building of a kind the Buildings tab offers, at a centre and bearing.</summary>
    public sealed class AddBuilding : DesignCommand
    {
        public BuildingKind Kind { get; }
        public PointMm Centre { get; }
        public int BearingCentideg { get; }
        public string Name { get; }
        /// <summary>The pad's level against the ground's mean (BF2), clamped into <see cref="BuildingLevel"/>.</summary>
        public int LevelOffsetMm { get; }

        public AddBuilding(long baseRevision, BuildingKind kind, PointMm centre, int bearingCentideg, string name = null, int levelOffsetMm = 0) : base(baseRevision)
        {
            Kind = kind;
            Centre = centre;
            BearingCentideg = bearingCentideg;
            Name = name;
            LevelOffsetMm = BuildingLevel.Clamp(levelOffsetMm);
        }

        public override string Label => "Place a building";

        protected override CommandResult Run(DesignDocument doc)
        {
            if (!Enum.IsDefined(typeof(BuildingKind), Kind) || !BuildingCatalog.Of(Kind).Placeable)
                return Invalid(doc, "That building is placed with the snowmaking tools.");
            if (doc.Buildings.Count >= BuildingRules.MaxBuildings) return Invalid(doc, $"The design holds at most {BuildingRules.MaxBuildings} buildings.");
            int bearing = BuildingFootprint.Wrap(BearingCentideg);
            if (BuildingRules.OverlapProblem(doc, Kind, Centre, bearing) is string o) return Invalid(doc, o);
            var mint = new IdMint(doc);
            var b = new PlacedBuilding(mint.Building(), Kind, Name ?? BuildingCatalog.Of(Kind).Name, Centre, bearing, LevelOffsetMm);
            return CommandResult.Accept(doc.PutBuilding(b).WithOrdinal(mint.NextOrdinal), b.Id.Value);
        }
    }

    /// <summary>Task 4.32's Move (BP-09, CS2-style relocate): a placed building to a new centre and bearing, one undo step.</summary>
    public sealed class MoveBuilding : DesignCommand
    {
        public BuildingId Id { get; }
        public PointMm Centre { get; }
        public int BearingCentideg { get; }
        /// <summary>The new level against the ground's mean (BF2), or null to keep the building's own.</summary>
        public int? LevelOffsetMm { get; }

        public MoveBuilding(long baseRevision, BuildingId id, PointMm centre, int bearingCentideg, int? levelOffsetMm = null) : base(baseRevision)
        {
            Id = id;
            Centre = centre;
            BearingCentideg = bearingCentideg;
            LevelOffsetMm = levelOffsetMm.HasValue ? BuildingLevel.Clamp(levelOffsetMm.Value) : (int?)null;
        }

        public override string Label => "Move a building";

        protected override CommandResult Run(DesignDocument doc)
        {
            var b = doc.FindBuilding(Id);
            if (b == null) return Invalid(doc, "That building is gone.");
            int bearing = BuildingFootprint.Wrap(BearingCentideg);
            if (BuildingRules.OverlapProblem(doc, b.Kind, Centre, bearing, Id) is string o) return Invalid(doc, o);
            return CommandResult.Accept(doc.PutBuilding(b.MovedTo(Centre, bearing, LevelOffsetMm ?? b.LevelOffsetMm)));
        }
    }

    /// <summary>Task 4.32's Remove (BP-09): a placed building and its pad (the ground goes back as the fold lays it).</summary>
    public sealed class RemoveBuilding : DesignCommand
    {
        public BuildingId Id { get; }

        public RemoveBuilding(long baseRevision, BuildingId id) : base(baseRevision) { Id = id; }

        public override string Label => "Remove a building";

        protected override CommandResult Run(DesignDocument doc)
        {
            if (doc.FindBuilding(Id) == null) return Invalid(doc, "That building is gone.");
            return CommandResult.Accept(doc.RemoveBuilding(Id));
        }
    }
}
