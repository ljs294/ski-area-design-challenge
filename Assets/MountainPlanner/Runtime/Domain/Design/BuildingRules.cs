using System;
using System.Collections.Generic;

namespace MountainPlanner.Domain.Design
{
    /// <summary>
    /// Where a building may stand (task 4.32, BP-06): never on a trail, a lift's terminal, a pond, a dam or another
    /// building, and never where its pad's faces can't meet the ground within 50 ft. The command checks what the design
    /// alone says (<see cref="OverlapProblem"/>); the tool also checks the ground (<see cref="SiteProblem"/>), so the ghost
    /// turns red with the same words.
    /// </summary>
    public static class BuildingRules
    {
        /// <summary>The most buildings one design holds.</summary>
        public const int MaxBuildings = 200;
        /// <summary>BP-06: a pad whose faces leave a step over 3 ft at 50 ft is too steep a site.</summary>
        public const double MaxClippedStepMetres = 0.9144;
        /// <summary>Kept clear round a footprint, so pads and paths don't crowd (5 ft, the pad's margin).</summary>
        public const int ClearMm = 1_524;

        /// <summary>The design's own reasons a building can't stand here, or null.</summary>
        public static string OverlapProblem(DesignDocument doc, BuildingKind kind, PointMm centre, int bearingCentideg, BuildingId except = default)
        {
            // The whole model's pad (BF1: aprons, yards and decks too), kept 5 ft from any other building's pad.
            var spec = BuildingCatalog.Of(kind);
            var mine = RingDistance.Of(BuildingFootprint.PadCorners(centre, bearingCentideg, spec, ClearMm));
            var body = BuildingFootprint.PadCorners(centre, bearingCentideg, spec);
            var houseSpec = BuildingCatalog.Of(BuildingKind.PumpHouse);
            foreach (var other in doc.Buildings)
            {
                if (other.Id == except) continue;
                if (mine.Overlaps(RingDistance.Of(other.PadCorners()))) return $"Too close to {Named(other.Name, other.Spec.Name)}.";
            }
            foreach (var h in doc.Snow.Houses)
                if (mine.Overlaps(RingDistance.Of(BuildingFootprint.PadCorners(h.Centre, h.BearingCentideg, houseSpec)))) return $"Too close to {Named(h.Name, "a pump house")}.";
            foreach (var lift in doc.Lifts)
            {
                var type = LiftType.Of(lift);
                if (mine.Overlaps(TerminalRing(lift.Bottom, lift.Top, type.Bottom))) return $"On {Named(lift.Name, "a lift")}'s bottom terminal.";
                if (mine.Overlaps(TerminalRing(lift.Top, lift.Bottom, type.Top))) return $"On {Named(lift.Name, "a lift")}'s top terminal.";
            }
            foreach (var p in doc.Ponds)
                if (mine.Overlaps(RingDistance.Of(p.Ring))) return $"In {Named(p.Name, "a pond")}.";
            foreach (var d in doc.Dams)
                if (mine.Crosses(d.BankA.XMetres, d.BankA.YMetres, d.BankB.XMetres, d.BankB.YMetres)) return $"On {Named(d.Name, "a dam")}.";
            foreach (var t in doc.Trails)
                if (OnMask(t.Shape.Mask, body)) return $"On {Named(t.Name, "a trail")}.";
            return null;
        }

        /// <summary>The ground's reason (BP-06), from the pad the tool or the fold graded, or null.</summary>
        public static string SiteProblem(BuildingPad pad)
        {
            if (pad == null) return null;
            if (pad.ClippedStepMetres > MaxClippedStepMetres) return "Too steep here: the pad can't meet the ground.";
            return null;
        }

        static string Named(string name, string fallback) => string.IsNullOrEmpty(name) ? fallback : name;

        /// <summary>A terminal's footprint (behind and ahead of the bullwheel along the line, its half width across).</summary>
        static RingDistance TerminalRing(PointMm at, PointMm toward, TerminalEnd end)
        {
            double dx = toward.XMetres - at.XMetres, dy = toward.YMetres - at.YMetres, len = Math.Sqrt(dx * dx + dy * dy);
            double ux = len > 0 ? dx / len : 0, uy = len > 0 ? dy / len : 1;
            double x = at.XMetres, y = at.YMetres, b = end.Behind, a = end.Ahead, w = end.HalfWidth;
            var xs = new[] { x - ux * b - uy * w, x + ux * a - uy * w, x + ux * a + uy * w, x - ux * b + uy * w };
            var ys = new[] { y - uy * b + ux * w, y + uy * a + ux * w, y + uy * a - ux * w, y - uy * b - ux * w };
            return new RingDistance(xs, ys);
        }

        /// <summary>Whether the footprint covers any of the trail's cells (sampled every cell across the footprint's box).</summary>
        static bool OnMask(TrailMask mask, PointMm[] body)
        {
            if (mask == null || mask.IsEmpty) return false;
            var ring = RingDistance.Of(body);
            double step = TrailMask.CellMm / 1000.0;
            for (double y = ring.MinY; y <= ring.MaxY; y += step)
                for (double x = ring.MinX; x <= ring.MaxX; x += step)
                    if (ring.Inside(x, y) && mask.ContainsAt(x, y)) return true;
            return false;
        }
    }
}
