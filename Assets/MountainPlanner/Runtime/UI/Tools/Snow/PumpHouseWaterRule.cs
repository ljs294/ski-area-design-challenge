using System;
using MountainPlanner.Domain.Design;

namespace MountainPlanner.UI.Tools
{
    /// <summary>
    /// Task 4.16 HY-11, the pump house's water rule as a 4.32 <see cref="IPlacementRule"/>: a house stands on dry ground, and
    /// takes the source nearest its centre within <see cref="SnowRules.HouseReachMm"/> (300 ft) as its water. Away from
    /// every source it is still allowed: a pipe-fed house, pumping what a pipe brings to its inlet.
    /// </summary>
    public sealed class PumpHouseWaterRule : IPlacementRule
    {
        readonly Func<PointMm, int, SourceNear?> _near;

        public PumpHouseWaterRule(Func<PointMm, int, SourceNear?> near) { _near = near; }

        /// <summary>The source a house at <paramref name="centre"/> draws from, or null (pipe-fed).</summary>
        public SourceNear? SourceAt(PointMm centre) => _near?.Invoke(centre, SnowRules.HouseReachMm);

        public string Problem(DesignDocument doc, BuildingKind kind, PointMm centre, int bearingCentideg)
        {
            if (kind != BuildingKind.PumpHouse) return null;
            if (SourceAt(centre) is SourceNear s && s.DistanceMetres <= 0.01) return "Stand it on the shore, not in the water.";
            return null;
        }
    }
}
