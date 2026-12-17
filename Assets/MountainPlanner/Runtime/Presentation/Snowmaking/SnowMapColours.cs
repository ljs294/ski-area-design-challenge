using System;
using MountainPlanner.Domain.Snowmaking;
using UnityEngine;

namespace MountainPlanner.Presentation.Snowmaking
{
    /// <summary>The map Analysis › Snowmaking shows on its pipes (Bug Bash 2 BB123 part 2): none (the pipes' own blue) or one of three.</summary>
    public enum SnowMap : byte { None, Flow, Pressure, Friction }

    /// <summary>A pressure's band on the Water pressure map, its legend's rows.</summary>
    public enum PressureBand : byte { NoWater, Low, Marginal, Optimal, Over }

    /// <summary>
    /// Bug Bash 2 BB123 part 2 (the owner's approved mockup, 2026-12-16): every colour and break of the three snowmaking maps,
    /// one meaning per colour, so the lines, the legends, the readout's chip and the tests agree.
    /// - Water flow: how much water, a smooth gradient on a log scale, 20 gpm pale aqua to 4,000+ gpm deep blue.
    /// - Water pressure (the owner's version B): over the pipe limit red and white hatching; from the most any gun needs to the
    ///   limit light to dark blue; from the least any gun needs to the most yellow-orange (only some guns run); under that deep
    ///   orange (no gun runs); grey and dashed where no water reaches.
    /// - Friction loss: psi lost per 1,000 ft, pale lavender to deep plum; water faster than 15 ft/s counts as High.
    /// Every gradient runs light to dark and "too high" is a pattern, so the maps read for red-green colour-blind players.
    /// </summary>
    public static class SnowMapColours
    {
        /// <summary>The pipe limit (the pipe class), psi.</summary>
        public const float LimitPsi = (float)SnowSolve.DefaultPipeClassPsi;
        /// <summary>Over this the readout and cards say "Near pipe limit".</summary>
        public const float NearLimitPsi = 800;
        /// <summary>The most any gun needs (every gun can run from here) and the least (some can).</summary>
        public static readonly float OptimalPsi = MostMinPsi(), MarginalPsi = GunCatalog.LeastMinPsi;

        public static readonly Color Blue = Hex(0x4f9be0), NoWater = Hex(0x8a949c);
        public static readonly Color OverRed = Hex(0xd7263d), Light = Hex(0xa9d6f5), Dark = Hex(0x0f3a8a);
        public static readonly Color PaleOrange = Hex(0xf4b000), Orange = Hex(0xd9480f);

        /// <summary>Water flow's stops, evenly spaced on log(gpm) from <see cref="FlowLowGpm"/> to <see cref="FlowHighGpm"/>.</summary>
        public static readonly Color[] FlowStops = { Hex(0xc8f0ec), Hex(0x4fc3c9), Hex(0x1f7fc4), Hex(0x0d2f78) };
        public const float FlowLowGpm = 20, FlowHighGpm = 4000, NoFlowGpm = 0.5f;

        /// <summary>Friction loss's stops: psi lost per 1,000 ft, and their colours.</summary>
        public static readonly float[] FrictionAt = { 0, 10, 30, 60 };
        public static readonly Color[] FrictionStops = { Hex(0xddd6f3), Hex(0x9d84e0), Hex(0xc2188f), Hex(0x5a0a45) };
        /// <summary>Low under 10, Medium 10 to 30, High over 30 psi lost per 1,000 ft.</summary>
        public const float MediumLoss = 10, HighLoss = 30;
        /// <summary>Water faster than this (ft/s) counts as High whatever its loss (the card's speed warning).</summary>
        public const float FastFtS = 15;

        static float MostMinPsi()
        {
            int most = 0;
            foreach (var spec in GunCatalog.Models) most = Math.Max(most, spec.MinPsi);
            return most;
        }

        // ---------- Water pressure ----------

        public static PressureBand Band(float psi) =>
            float.IsNaN(psi) ? PressureBand.NoWater : psi > LimitPsi ? PressureBand.Over : psi >= OptimalPsi ? PressureBand.Optimal
            : psi >= MarginalPsi ? PressureBand.Marginal : PressureBand.Low;

        /// <summary>The line's colour at a pressure (over the limit: the hatching's red; the shader adds the white stripes).</summary>
        public static Color Pressure(float psi) => Band(psi) switch
        {
            PressureBand.NoWater => NoWater,
            PressureBand.Over => OverRed,
            PressureBand.Optimal => Color.Lerp(Light, Dark, Mathf.Clamp01((psi - OptimalPsi) / (LimitPsi - OptimalPsi))),
            PressureBand.Marginal => PaleOrange,
            _ => Orange,
        };

        /// <summary>The legend's words for a band.</summary>
        public static string BandWord(PressureBand b) => b switch
        {
            PressureBand.Over => "Pipe over pressured",
            PressureBand.Optimal => "Optimal Pressure",
            PressureBand.Marginal => "Marginal Pressure",
            PressureBand.Low => "Low/No Pressure",
            _ => "No Water",
        };

        /// <summary>The readout's and cards' short word for a pressure: Optimal, Near pipe limit, Marginal, Low, Over pipe limit.</summary>
        public static string PressureWord(float psi) => Band(psi) switch
        {
            PressureBand.Over => "Over pipe limit",
            PressureBand.Optimal => psi > NearLimitPsi ? "Near pipe limit" : "Optimal",
            PressureBand.Marginal => "Marginal",
            PressureBand.Low => "Low",
            _ => "No water",
        };

        // ---------- Water flow ----------

        /// <summary>The share (0 to 1) of the flow gradient a flow sits at: log scale, 20 gpm at 0, 4,000 at 1.</summary>
        public static float FlowShare(float gpm) =>
            Mathf.Clamp01((Mathf.Log10(Mathf.Max(gpm, 1e-3f)) - Mathf.Log10(FlowLowGpm)) / (Mathf.Log10(FlowHighGpm) - Mathf.Log10(FlowLowGpm)));

        /// <param name="floorGpm">Owner 2026-12-16: flows under this draw as no flow (the legend's Show choice).</param>
        public static Color Flow(float gpm, float floorGpm = NoFlowGpm)
        {
            if (float.IsNaN(gpm) || Mathf.Abs(gpm) < Mathf.Max(NoFlowGpm, floorGpm)) return NoWater;
            return Along(FlowStops, FlowShare(Mathf.Abs(gpm)));
        }

        // ---------- Friction loss ----------

        /// <summary>The loss a stretch counts as, psi per 1,000 ft: its own, or at least High's floor when the water runs faster than 15 ft/s.</summary>
        public static float Loss(float perThousandFt, float velocityFtS) => velocityFtS > FastFtS ? Mathf.Max(perThousandFt, HighLoss) : perThousandFt;

        /// <summary>0 Low, 1 Medium, 2 High (of a loss already through <see cref="Loss"/>).</summary>
        public static int LossStep(float loss) => loss > HighLoss ? 2 : loss >= MediumLoss ? 1 : 0;

        public static readonly string[] LossWords = { "Low", "Medium", "High" };

        public static Color Friction(float loss)
        {
            if (float.IsNaN(loss)) return NoWater;
            for (int i = 1; i < FrictionAt.Length; i++)
                if (loss <= FrictionAt[i]) return Color.Lerp(FrictionStops[i - 1], FrictionStops[i], Mathf.Clamp01((loss - FrictionAt[i - 1]) / (FrictionAt[i] - FrictionAt[i - 1])));
            return FrictionStops[FrictionStops.Length - 1];
        }

        static Color Along(Color[] stops, float t)
        {
            float x = Mathf.Clamp01(t) * (stops.Length - 1);
            int i = Mathf.Min(stops.Length - 2, Mathf.FloorToInt(x));
            return Color.Lerp(stops[i], stops[i + 1], x - i);
        }

        static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1);
    }
}
