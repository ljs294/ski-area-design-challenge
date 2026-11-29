using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Edits;

namespace MountainPlanner.Domain.Costs
{
    /// <summary>
    /// A building's price (task 4.32, BP-08): the building itself (<see cref="BuildingSpec.PriceUsd"/>) plus its pad's
    /// Grading and Clearing, priced as every other piece of site work is (<see cref="SiteCost"/>). The ghost shows this
    /// at the cursor before the click.
    /// </summary>
    public static class BuildingCost
    {
        public const string Building = "Building";

        /// <summary>The pad's site works over <paramref name="ground"/> (the ground without the building).</summary>
        public static SiteWorks OfPad(BuildingPad pad, EditedHeights ground, ITreeCover trees)
        {
            if (pad?.Grade == null) return default;
            double forest = ground == null ? 0 : SiteWorks.NewForest(ground.Edits, pad.Grade.Edits, ground.Lattice, trees);
            return new SiteWorks(pad.CutCubicMetres, pad.FillCubicMetres, forest);
        }

        /// <summary>The cost card's lines: Building, Grading, Clearing.</summary>
        public static CostBreakdown Of(BuildingKind kind, in SiteWorks works) =>
            new CostBreakdown(new[] { new CostLine(Building, BuildingCatalog.Of(kind).PriceUsd) })
                .With(SiteCost.Grading, SiteCost.GradingUsd(works))
                .With(SiteCost.Clearing, SiteCost.ClearingUsd(works));
    }
}
