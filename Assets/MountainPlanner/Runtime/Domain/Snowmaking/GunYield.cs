using System;

namespace MountainPlanner.Domain.Snowmaking
{
    /// <summary>
    /// SG-05 v2, the yield rule (task 4.16, owner 2026-12-01: "a way to determine how much snow they actually spawn"): how
    /// much water a gun draws in a face hour, how much lands, and how much snow that makes. Integer arithmetic only, so the
    /// worker, the tools and the yield report give the same numbers.
    /// 1. **Step:** the model's step at the gun's wet bulb (<see cref="GunSpec.StepAt"/>), if it runs at all.
    /// 2. **Drawn** in a face hour = the step's gpm × the face hour's water seconds ÷ 60 (the weather's compression, WX-22:
    ///    a face hour is 121 ÷ 42 ≈ 2.88 real hours of water, as the storms and the sources have it).
    /// 3. **Landed** = drawn × (1 − the model's loss); the rest is drift and evaporation.
    /// 4. **Where:** spread by <see cref="GunStencil"/> on 1 m cells.
    /// 5. **Depth:** a cell's water becomes machine made snow at the gun snow density (400 kg/m³): 1 mL on 1 m² is 1 µm of
    ///    water, 2.5 µm of snow.
    /// </summary>
    public static class GunYield
    {
        /// <summary>mL in a thousandth of a US gallon, ×10⁹ (1 gal = 3.785411784 L).</summary>
        const long MlPerMilliGallonE9 = 3_785_411_784L;
        const double Ft3PerM3 = 35.3146667;

        /// <summary>Thousandths of a gallon a step draws in one face hour of <paramref name="waterSeconds"/>.</summary>
        public static long DrawnMilliGallons(int gpm, int waterSeconds) => (long)gpm * waterSeconds * 1000 / 60;

        /// <summary>The landed share of a draw, thousandths of a gallon (the model's loss taken off, rounded down).</summary>
        public static long LandedMilliGallons(GunSpec spec, long drawnMilliGallons) => drawnMilliGallons * (1000 - spec.LossPermille) / 1000;

        /// <summary>Thousandths of a gallon as mL, rounded down; <paramref name="remainderE9"/> carries the fraction (×10⁹).</summary>
        public static long Millilitres(long milliGallons, ref long remainderE9)
        {
            long e9 = milliGallons * MlPerMilliGallonE9 + remainderE9;
            long ml = e9 / 1_000_000_000L;
            remainderE9 = e9 - ml * 1_000_000_000L;
            return ml;
        }

        /// <summary>Snow made from <paramref name="landedMl"/> of water at <paramref name="densityKg"/>, cubic feet.</summary>
        public static double SnowFt3(long landedMl, int densityKg) => landedMl / 1e6 * 1000.0 / densityKg * Ft3PerM3;

        /// <summary>A step's snow in a face hour, ft³ (the tools' and the report's figure).</summary>
        public static double SnowFt3PerFaceHour(GunSpec spec, GunStage step, int waterSeconds, int densityKg)
        {
            if (step.IsNone) return 0;
            long r = 0;
            return SnowFt3(Millilitres(LandedMilliGallons(spec, DrawnMilliGallons(step.WaterGpm, waterSeconds)), ref r), densityKg);
        }

        /// <summary>Gallons of water for an acre-foot of snow (43,560 ft³), drawn, for a model (the industry's check: 160–180k).</summary>
        public static double GallonsPerAcreFoot(GunSpec spec, int densityKg)
        {
            // Per gallon drawn: (1 − loss) × 3.785 L of water → ×1000/ρ m³ of snow per m³ of water.
            double ft3PerGallon = (1000 - spec.LossPermille) / 1000.0 * 0.003785411784 * 1000.0 / densityKg * Ft3PerM3;
            return 43_560 / ft3PerGallon;
        }
    }
}
